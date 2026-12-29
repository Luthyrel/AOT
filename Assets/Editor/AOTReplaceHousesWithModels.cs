#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using AOT.Shiganshina;

/// <summary>
/// Organic Shiganshina city house placement, real Terrain height grounding,
/// proportional scaling across the 4 imported medieval house FBX models,
/// Watch Tower preservation (scale 1.18), and automated quality-control audit.
/// </summary>
public static class AOTReplaceHousesWithModels
{
    private const string NewHousesRootName = "Shiganshina_Medieval_Houses";
    private const string WatchTowerName = "Shiganshina_WatchTower_01";
    private const string TerrainObjectName = "Shiganshina_Real_Terrain";
    private const string MaterialsDir = "Assets/Models/Houses/Materials";

    private const float WatchTowerScale = 1.18f;
    private const float MaxTerrainSlopeDelta = 0.75f;
    private const float GroundEmbedAllowance = 0.03f;
    private const float MaxHouseFootprintDim = 16.5f;
    private const int LayoutSeed = 845013;

    // Exact Shiganshina map constants (matched to ShiganshinaRealTerrainBuilder & AOTShiganshinaEnvironmentUpgrader)
    private const float CanalX = AOTShiganshinaEnvironmentUpgrader.CanalCenterX;          // 125f
    private const float CanalWaterHalfW = AOTShiganshinaEnvironmentUpgrader.CanalWaterHalfW; // 8f
    private const float CanalQuayWidth = AOTShiganshinaEnvironmentUpgrader.CanalQuayWidth;   // 3.2f
    private const float CanalHalfLen = AOTShiganshinaEnvironmentUpgrader.CanalHalfLen;       // 196f
    private static readonly float[] SavakZs = AOTShiganshinaEnvironmentUpgrader.SavakZs;     // -126, -42, 42, 126

    private const float HouseWallMargin = 17.0f;
    private const float TierEdgeSetback = 6.5f;
    private const float PlazaHalfX = 62.0f;
    private const float PlazaHalfZ = 58.0f;

    // Small open neighborhood pocket plazas (center X/Z, clear radius)
    private static readonly Vector3[] PocketPlazas =
    {
        new Vector3(-114f, -118f, 13.0f),
        new Vector3(-136f,   36f, 13.5f),
        new Vector3(  32f,  126f, 12.5f)
    };

    private static readonly string[] HouseFbxPaths =
    {
        "Assets/Models/Houses/medieval-house-1/source/House1/House1.fbx",
        "Assets/Models/Houses/medieval-house-2/source/House2/House2.fbx",
        "Assets/Models/Houses/medieval-house-3/source/House3/House3.fbx",
        "Assets/Models/Houses/medieval-house-4/source/House4/House4.fbx"
    };

    private static readonly string[] HouseBaseColorPaths =
    {
        "Assets/Models/Houses/medieval-house-1/textures/House1_M_BaseColor.png",
        "Assets/Models/Houses/medieval-house-2/textures/House2_M_BaseColor.png",
        "Assets/Models/Houses/medieval-house-3/textures/House3_BaseColor.png",
        "Assets/Models/Houses/medieval-house-4/textures/House4_M_BaseColor.png"
    };

    private static readonly string[] HouseNormalPaths =
    {
        "Assets/Models/Houses/medieval-house-1/textures/House1_M_Normal.png",
        "Assets/Models/Houses/medieval-house-2/textures/House2_M_Normal.png",
        "Assets/Models/Houses/medieval-house-3/textures/House3_Normal.png",
        "Assets/Models/Houses/medieval-house-4/textures/House4_M_Normal.png"
    };

    private static readonly string[] HouseAoPaths =
    {
        "Assets/Models/Houses/medieval-house-1/textures/House1_M_AO.png",
        "Assets/Models/Houses/medieval-house-2/textures/House2_M_AO.png",
        "Assets/Models/Houses/medieval-house-3/textures/House3_AO.png",
        "Assets/Models/Houses/medieval-house-4/textures/House4_M_AO.png"
    };

    // Target heights (meters) matched to realistic Shiganshina medieval streets
    private static readonly float[] TargetHeights = { 9.6f, 10.8f, 9.0f, 11.4f };

    private const string WatchTowerFbxPath =
        "Assets/Models/Houses/attack-on-titan-medieval-watch-tower-2/source/small aot watch tower/small aot watch tower.fbx";

    private struct ModelMetrics
    {
        public Vector3 RawSize;
        public float RawMinY;
        public float RawMaxY;
        public float BaseScale;
        public Vector2 ScaledHalfExtents; // X/Z half-size at BaseScale
        public string PivotInfo;
    }

    private struct PlacedHouseInfo
    {
        public GameObject GameObject;
        public int Variant;
        public Vector2 CenterXZ;
        public float Yaw;
        public Vector2 HalfExtents;
        public float Radius;
        public float MinTerrainY;
        public float MaxTerrainY;
        public float SlopeDelta;
        public float BaseWorldY;
        public string Zone;
    }

    private struct RampDef
    {
        public Vector2 TopEdgeCenter;
        public Vector2 OutDir;
        public float Width;
        public float Length;
    }

    private struct TierDef
    {
        public Vector2[] PolyCCW;
        public RampDef[] Ramps;
    }

    private struct CandidateSlot
    {
        public Vector2 PosXZ;
        public float Yaw;
        public string Zone;
        public float DesiredMinGap; // Edge-to-edge minimum gap (tighter inside clusters, wider across streets)
    }

    // -------------------------------------------------------------------------
    // Main Placement Menu Command
    // -------------------------------------------------------------------------

    [MenuItem("Tools/AOT/Harita/Yeni Evleri ve Watch Tower'ı Yerleştir")]
    public static void ReplaceHousesAndPlaceTower()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded)
        {
            Debug.LogError("[AOT Houses] Açık ve geçerli bir sahne bulunamadı.");
            return;
        }

        Terrain terrain = FindShiganshinaTerrain(scene);
        if (terrain == null)
        {
            Debug.LogWarning("[AOT Houses] 'Shiganshina_Real_Terrain' bulunamadı; yükseklik örneklemesi için raycast/Y=0 kullanılacak.");
        }

        // Load all 4 house FBX prefabs, URP Lit materials, and measure real bounds/pivots
        var housePrefabs = new GameObject[HouseFbxPaths.Length];
        var houseMaterials = new Material[HouseFbxPaths.Length];
        var metrics = new ModelMetrics[HouseFbxPaths.Length];

        for (int i = 0; i < HouseFbxPaths.Length; i++)
        {
            housePrefabs[i] = AssetDatabase.LoadAssetAtPath<GameObject>(HouseFbxPaths[i]);
            if (housePrefabs[i] == null)
            {
                Debug.LogError($"[AOT Houses] Model bulunamadı: {HouseFbxPaths[i]}");
                return;
            }
            houseMaterials[i] = GetOrCreateHouseMaterial(i + 1, HouseBaseColorPaths[i], HouseNormalPaths[i], HouseAoPaths[i]);
            metrics[i] = MeasureModelMetrics(housePrefabs[i], TargetHeights[i]);
        }

        GameObject watchTowerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WatchTowerFbxPath);
        if (watchTowerPrefab == null)
        {
            Debug.LogError($"[AOT Houses] Watch Tower modeli bulunamadı: {WatchTowerFbxPath}");
            return;
        }

        // Find old houses and preserve existing Watch Tower position/rotation if already placed
        var oldHouses = new List<GameObject>();
        GameObject oldNewRoot = null;
        GameObject oldTower = null;
        GameObject oldInfillRoot = null;

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root == null) continue;
            if (root.name == NewHousesRootName) { oldNewRoot = root; continue; }
            if (root.name == WatchTowerName) { oldTower = root; continue; }

            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                Transform t = transforms[i];
                if (t == null) continue;

                if (t.name == AOTShiganshinaEnvironmentUpgrader.InfillRootName)
                    oldInfillRoot = t.gameObject;

                if (IsOldHouseObject(t.gameObject))
                {
                    bool isChildOfCollected = false;
                    for (int k = 0; k < oldHouses.Count; k++)
                    {
                        if (t.IsChildOf(oldHouses[k].transform))
                        {
                            isChildOfCollected = true;
                            break;
                        }
                    }
                    if (!isChildOfCollected)
                        oldHouses.Add(t.gameObject);
                }
            }
        }

        Vector3 towerSpot = new Vector3(26f, 0f, -52f);
        Quaternion towerRot = Quaternion.Euler(0f, 180f, 0f);
        if (oldTower != null)
        {
            towerSpot = new Vector3(oldTower.transform.position.x, 0f, oldTower.transform.position.z);
            towerRot = oldTower.transform.rotation;
        }

        // Destroy old houses and previous generated root (never touches HQ, walls, canal, terrain, or gates)
        if (oldNewRoot != null) Undo.DestroyObjectImmediate(oldNewRoot);
        if (oldTower != null) Undo.DestroyObjectImmediate(oldTower);
        for (int i = 0; i < oldHouses.Count; i++)
        {
            if (oldHouses[i] != null)
                Undo.DestroyObjectImmediate(oldHouses[i]);
        }
        if (oldInfillRoot != null) Undo.DestroyObjectImmediate(oldInfillRoot);

        // Place Watch Tower first (scale 1.18, position/rotation preserved, grounded to real Terrain)
        GameObject tower = (GameObject)PrefabUtility.InstantiatePrefab(watchTowerPrefab, scene);
        if (tower == null) tower = UnityEngine.Object.Instantiate(watchTowerPrefab);
        Undo.RegisterCreatedObjectUndo(tower, "Watch Tower Yerleştir");
        tower.name = WatchTowerName;
        tower.transform.localScale = Vector3.one * WatchTowerScale;
        tower.transform.rotation = towerRot;
        tower.transform.position = new Vector3(towerSpot.x, 0f, towerSpot.z);
        AddMeshCollidersAndStatic(tower);
        GroundObjectOnTerrain(tower, terrain, out _, out _, out _);

        float towerClearRadius = ComputeHorizontalRadius(tower) + 4.0f;

        // Create parent container for the new organic city
        GameObject newRoot = new GameObject(NewHousesRootName);
        SceneManager.MoveGameObjectToScene(newRoot, scene);
        Undo.RegisterCreatedObjectUndo(newRoot, "Yeni Evleri Yerleştir");

        // Build organic Shiganshina candidate slots (districts, angled streets, clusters, pocket plazas)
        TierDef[] tiers = BuildTierDefinitions();
        var rng = new System.Random(LayoutSeed);
        List<CandidateSlot> candidates = GenerateOrganicCitySlots(rng);

        var placed = new List<PlacedHouseInfo>(candidates.Count);
        var variantCounts = new int[HouseFbxPaths.Length];
        int lastVariant = -1;
        int rejectedSlope = 0;
        int rejectedOverlap = 0;
        int rejectedExclusion = 0;

        for (int i = 0; i < candidates.Count; i++)
        {
            CandidateSlot slot = candidates[i];

            if (!IsSlotAllowed(slot.PosXZ, tiers, towerSpot, towerClearRadius))
            {
                rejectedExclusion++;
                continue;
            }

            // Pick a diverse variant that balances global counts and avoids identical immediate neighbors
            int variant = PickBalancedVariant(slot.PosXZ, placed, variantCounts, lastVariant, rng);
            float scaleJitter = Mathf.Lerp(0.93f, 1.08f, (float)rng.NextDouble());
            float finalScale = metrics[variant].BaseScale * scaleJitter;
            Vector2 halfExtents = metrics[variant].ScaledHalfExtents * scaleJitter;

            // Clamp against extreme oversized footprints
            float maxDim = Mathf.Max(halfExtents.x, halfExtents.y) * 2f;
            if (maxDim > MaxHouseFootprintDim)
            {
                float clampFactor = MaxHouseFootprintDim / maxDim;
                finalScale *= clampFactor;
                halfExtents *= clampFactor;
            }

            // Sample real Terrain heights across center + 4 rotated footprint corners
            SampleFootprintTerrainHeights(terrain, slot.PosXZ, halfExtents, slot.Yaw, out float centerY, out float minTY, out float maxTY);
            float slopeDelta = maxTY - minTY;
            if (slopeDelta > MaxTerrainSlopeDelta)
            {
                rejectedSlope++;
                continue;
            }

            // Strict non-overlap OBB + clearance check against all already-placed houses
            if (HasFootprintCollision(slot.PosXZ, halfExtents, slot.Yaw, slot.DesiredMinGap, placed))
            {
                rejectedOverlap++;
                continue;
            }

            // Instantiate house and apply material + colliders + Static
            GameObject house = (GameObject)PrefabUtility.InstantiatePrefab(housePrefabs[variant], scene);
            if (house == null) house = UnityEngine.Object.Instantiate(housePrefabs[variant]);
            Undo.RegisterCreatedObjectUndo(house, "Ev Oluştur");

            house.name = $"MedievalHouse_{variant + 1}_{placed.Count:000}_{slot.Zone}";
            house.transform.SetParent(newRoot.transform, true);
            house.transform.localScale = Vector3.one * finalScale;
            house.transform.rotation = Quaternion.Euler(0f, slot.Yaw, 0f);
            house.transform.position = new Vector3(slot.PosXZ.x, centerY, slot.PosXZ.y);

            ApplyMaterialAndColliders(house, houseMaterials[variant], markStatic: true);

            // Recompute exact lowest world-space point (pivot-independent!) and seat firmly on real terrain
            GroundObjectOnTerrain(house, terrain, out float actualMinWorldY, out float finalMinTY, out float finalMaxTY);

            float actualRadius = Mathf.Sqrt(halfExtents.x * halfExtents.x + halfExtents.y * halfExtents.y);
            placed.Add(new PlacedHouseInfo
            {
                GameObject = house,
                Variant = variant,
                CenterXZ = slot.PosXZ,
                Yaw = slot.Yaw,
                HalfExtents = halfExtents,
                Radius = actualRadius,
                MinTerrainY = finalMinTY,
                MaxTerrainY = finalMaxTY,
                SlopeDelta = finalMaxTY - finalMinTY,
                BaseWorldY = actualMinWorldY,
                Zone = slot.Zone
            });

            variantCounts[variant]++;
            lastVariant = variant;
        }

        EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();

        // Print model metrics + placement summary + run automated QC audit
        var sb = new StringBuilder();
        sb.AppendLine($"[AOT Houses] === YERLEŞİM RAPORU ===");
        sb.AppendLine($"Silinen eski ev: {oldHouses.Count} | Yerleştirilen yeni ev: {placed.Count} | Watch Tower: 1 adet (scale {WatchTowerScale:F2}, konum {towerSpot.x:F1}, {towerSpot.z:F1})");
        sb.AppendLine($"Elendi -> Alan dışı/kanal/plaza/surlar: {rejectedExclusion}, Eğim > {MaxTerrainSlopeDelta:F2}m: {rejectedSlope}, Çakışma/mesafe: {rejectedOverlap}");
        sb.AppendLine("--- 4 Modelin Ölçüleri ve Dağılımı ---");
        for (int i = 0; i < HouseFbxPaths.Length; i++)
        {
            float pct = placed.Count > 0 ? (variantCounts[i] * 100f / placed.Count) : 0f;
            ModelMetrics m = metrics[i];
            sb.AppendLine($"• House{i + 1}: {variantCounts[i]} adet (%{pct:F1}) | Ham boyut: {m.RawSize.x:F2}x{m.RawSize.y:F2}x{m.RawSize.z:F2} | Pivot: {m.PivotInfo} (minY={m.RawMinY:F3}) | BaseScale: {m.BaseScale:F3} | Hedef yükseklik: ~{TargetHeights[i]:F1}m");
        }
        Debug.Log(sb.ToString());

        RunCityQualityAudit(scene, terrain);
    }

    // -------------------------------------------------------------------------
    // Automated Quality Control Audit (Standalone Menu + Auto-Run)
    // -------------------------------------------------------------------------

    [MenuItem("Tools/AOT/Harita/Ev Yerleşim Kalite Kontrolü (Audit)")]
    public static void AuditPlacedHousesMenu()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded)
        {
            Debug.LogError("[AOT Audit] Açık sahne bulunamadı.");
            return;
        }
        RunCityQualityAudit(scene, FindShiganshinaTerrain(scene));
    }

    private static void RunCityQualityAudit(Scene scene, Terrain terrain)
    {
        GameObject housesRoot = null;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root != null && root.name == NewHousesRootName)
            {
                housesRoot = root;
                break;
            }
        }

        if (housesRoot == null || housesRoot.transform.childCount == 0)
        {
            Debug.LogWarning($"[AOT Audit] Sahnede '{NewHousesRootName}' altında ev bulunamadı.");
            return;
        }

        int total = housesRoot.transform.childCount;
        var counts = new int[4];
        var list = new List<PlacedHouseInfo>(total);

        int floatingCount = 0;
        int buriedCount = 0;
        int slopeIssueCount = 0;
        int tier1Count = 0, tier2Count = 0, tier3Count = 0;
        float maxFloat = 0f, maxBuried = 0f, maxSlope = 0f;

        for (int i = 0; i < total; i++)
        {
            Transform ht = housesRoot.transform.GetChild(i);
            if (ht == null) continue;

            int variant = ParseVariantFromName(ht.name);
            if (variant >= 0 && variant < 4) counts[variant]++;

            ComputeWorldMeshBounds(ht.gameObject, out Bounds worldBounds, out float lowestVertexY);
            Vector2 centerXZ = new Vector2(ht.position.x, ht.position.z);
            Vector2 halfExtents = EstimateLocalFootprintHalfExtents(ht.gameObject);

            SampleFootprintTerrainHeights(terrain, centerXZ, halfExtents, ht.eulerAngles.y, out float centerY, out float minTY, out float maxTY);
            float slope = maxTY - minTY;
            if (slope > maxSlope) maxSlope = slope;
            if (slope > MaxTerrainSlopeDelta) slopeIssueCount++;

            if (centerY < 2.0f) tier1Count++;
            else if (centerY < 6.3f) tier2Count++;
            else tier3Count++;

            float floatGap = lowestVertexY - minTY;
            float buriedGap = minTY - lowestVertexY;
            if (floatGap > maxFloat) maxFloat = floatGap;
            if (buriedGap > maxBuried) maxBuried = buriedGap;

            if (floatGap > 0.08f) floatingCount++;
            if (buriedGap > 0.25f) buriedCount++;

            list.Add(new PlacedHouseInfo
            {
                GameObject = ht.gameObject,
                Variant = variant,
                CenterXZ = centerXZ,
                Yaw = ht.eulerAngles.y,
                HalfExtents = halfExtents,
                Radius = Mathf.Sqrt(halfExtents.x * halfExtents.x + halfExtents.y * halfExtents.y),
                MinTerrainY = minTY,
                MaxTerrainY = maxTY,
                SlopeDelta = slope,
                BaseWorldY = lowestVertexY
            });
        }

        int overlapPairs = 0;
        int tooClosePairs = 0;
        int sameNeighborPairs = 0;

        for (int i = 0; i < list.Count; i++)
        {
            for (int j = i + 1; j < list.Count; j++)
            {
                PlacedHouseInfo a = list[i];
                PlacedHouseInfo b = list[j];
                float dist = Vector2.Distance(a.CenterXZ, b.CenterXZ);
                if (dist > a.Radius + b.Radius + 24f) continue;

                if (ObbOverlap2D(a.CenterXZ, a.HalfExtents, a.Yaw, b.CenterXZ, b.HalfExtents, b.Yaw, 0.0f))
                    overlapPairs++;
                else if (ObbOverlap2D(a.CenterXZ, a.HalfExtents, a.Yaw, b.CenterXZ, b.HalfExtents, b.Yaw, 0.8f))
                    tooClosePairs++;

                if (dist < 22f && a.Variant >= 0 && a.Variant == b.Variant)
                    sameNeighborPairs++;
            }
        }

        var sb = new StringBuilder();
        sb.AppendLine("[AOT Audit] === OTOMATİK KALİTE KONTROLÜ ===");
        sb.AppendLine($"Toplam Ev: {total} [Kat1(0m)={tier1Count}, Kat2(+4.2m)={tier2Count}, Kat3(+8.4m)={tier3Count}]");
        sb.AppendLine($"Model Dağılımı: House1={counts[0]}, House2={counts[1]}, House3={counts[2]}, House4={counts[3]}");
        sb.AppendLine($"• Havada kalan ev (>0.08m): {floatingCount} (max={maxFloat:F3}m)");
        sb.AppendLine($"• Zemine gömülen ev (>0.25m): {buriedCount} (max={maxBuried:F3}m)");
        sb.AppendLine($"• Eğim sorunu (>{MaxTerrainSlopeDelta:F2}m): {slopeIssueCount} (max={maxSlope:F3}m)");
        sb.AppendLine($"• Birbiriyle çakışan çift: {overlapPairs}");
        sb.AppendLine($"• Aşırı yakın çift (<0.8m boşluk): {tooClosePairs}");
        sb.AppendLine($"• Aynı modelden yakın komşu (<22m): {sameNeighborPairs}");
        Debug.Log(sb.ToString());
    }

    // -------------------------------------------------------------------------
    // Organic Shiganshina City Layout Generator
    // -------------------------------------------------------------------------

    private static List<CandidateSlot> GenerateOrganicCitySlots(System.Random rng)
    {
        var slots = new List<CandidateSlot>(260);

        // 1. East Canal Waterfront (Kat 1, y ≈ 0m) — Quay row broken at the 4 savaks + layered back lanes
        AddStreetRow(slots, "CanalE_Quay", CanalX + 25.5f, -162f, 162f, 270f, 16.5f, 20.5f, 3, 14f, 10f, skipSavaks: true, 3.2f, rng);
        AddAngledStreet(slots, "CanalE_MidS",  new Vector2(CanalX + 54f, -140f), new Vector2(CanalX + 60f, -54f),  90f, 16.0f, 20.0f, 3, 13f, 2.8f, rng);
        AddAngledStreet(slots, "CanalE_MidC",  new Vector2(CanalX + 58f,  -28f), new Vector2(CanalX + 50f,  58f), 270f, 16.5f, 21.0f, 3, 15f, 2.8f, rng);
        AddAngledStreet(slots, "CanalE_MidN",  new Vector2(CanalX + 52f,   82f), new Vector2(CanalX + 58f, 162f), 270f, 16.0f, 20.5f, 3, 14f, 2.8f, rng);
        AddAngledStreet(slots, "CanalE_Outer", new Vector2(CanalX + 82f,  -78f), new Vector2(CanalX + 78f, 126f), 270f, 18.0f, 23.0f, 2, 16f, 3.8f, rng);

        // 2. Kat 2 South Quarter (y ≈ +4.2m) — Fanned medieval lanes with pocket alleyways
        AddAngledStreet(slots, "K2_SouthA", new Vector2(-128f, -124f), new Vector2(-46f, -144f),  16f, 15.5f, 19.5f, 3, 13f, 2.6f, rng);
        AddAngledStreet(slots, "K2_SouthB", new Vector2( -18f, -146f), new Vector2( 68f, -140f),   2f, 15.5f, 19.5f, 3, 13f, 2.6f, rng);
        AddAngledStreet(slots, "K2_SouthC", new Vector2(-132f,  -94f), new Vector2(-58f, -108f), 192f, 16.0f, 20.5f, 2, 15f, 3.0f, rng);
        AddAngledStreet(slots, "K2_SouthD", new Vector2( -14f, -110f), new Vector2( 70f, -104f), 182f, 15.5f, 20.0f, 3, 14f, 2.6f, rng);

        // 3. Kat 2 West Quarter (y ≈ +4.2m) — Staggered organic north-south lanes
        AddAngledStreet(slots, "K2_WestA", new Vector2(-162f, -52f), new Vector2(-158f,  92f),  90f, 16.0f, 20.0f, 3, 14f, 2.6f, rng);
        AddAngledStreet(slots, "K2_WestB", new Vector2(-130f, -78f), new Vector2(-124f,  20f), 270f, 15.5f, 19.5f, 3, 14f, 2.6f, rng);
        AddAngledStreet(slots, "K2_WestC", new Vector2(-130f,  52f), new Vector2(-138f, 138f),  86f, 15.5f, 20.0f, 3, 14f, 2.6f, rng);
        AddAngledStreet(slots, "K2_WestD", new Vector2(-102f, -52f), new Vector2( -98f,  60f), 270f, 16.5f, 21.0f, 3, 15f, 3.0f, rng);

        // 4. Kat 2 North Quarter (y ≈ +4.2m) — Streets leading toward North Gate & Ramp_T3_NE
        AddAngledStreet(slots, "K2_NorthA", new Vector2(-126f, 120f), new Vector2(-52f, 136f), 192f, 15.5f, 20.0f, 3, 13f, 2.6f, rng);
        AddAngledStreet(slots, "K2_NorthB", new Vector2( -32f, 144f), new Vector2( 62f, 138f), 180f, 15.5f, 20.0f, 3, 13f, 2.6f, rng);
        AddAngledStreet(slots, "K2_NorthC", new Vector2( -76f,  98f), new Vector2(  6f, 108f),   6f, 16.0f, 20.5f, 3, 14f, 3.0f, rng);
        AddAngledStreet(slots, "K2_NorthD", new Vector2(  10f, 114f), new Vector2( 68f, 110f),   0f, 16.5f, 21.0f, 2, 15f, 3.0f, rng);

        // 5. Kat 2 East Overlook (y ≈ +4.2m) — Scenic homes overlooking the East Canal
        AddStreetRow(slots, "K2_EastOverlook", 83.5f, -90f, 82f, 90f, 17.5f, 22.0f, 2, 16f, 10f, skipSavaks: false, 3.5f, rng);

        // 6. Organic asymmetric infill pockets (small 1-2 house clusters in open spaces, zero grid!)
        for (int i = 0; i < 200; i++)
        {
            float px = Mathf.Lerp(-208f, 202f, (float)rng.NextDouble());
            float pz = Mathf.Lerp(-194f, 190f, (float)rng.NextDouble());
            float heading = Mathf.Round((float)rng.NextDouble() * 4f) * 90f + ((float)rng.NextDouble() - 0.5f) * 32f;
            Vector2 dir = new Vector2(Mathf.Cos(heading * Mathf.Deg2Rad), Mathf.Sin(heading * Mathf.Deg2Rad));
            float yaw = Mathf.Atan2(-dir.y, dir.x) * Mathf.Rad2Deg + (rng.NextDouble() > 0.5 ? 180f : 0f);

            int clusterCount = rng.NextDouble() > 0.55 ? 2 : 1;
            for (int k = 0; k < clusterCount; k++)
            {
                Vector2 hp = new Vector2(px, pz) + dir * (k * 16.5f);
                slots.Add(new CandidateSlot
                {
                    PosXZ = hp,
                    Yaw = yaw + ((float)rng.NextDouble() - 0.5f) * 14f,
                    Zone = "Infill",
                    DesiredMinGap = 3.2f
                });
            }
        }

        return slots;
    }

    private static void AddAngledStreet(
        List<CandidateSlot> slots,
        string zone,
        Vector2 start,
        Vector2 end,
        float facingYaw,
        float pitchMin,
        float pitchMax,
        int breakEvery,
        float breakGap,
        float minGap,
        System.Random rng)
    {
        Vector2 delta = end - start;
        float len = delta.magnitude;
        if (len < 2f) return;
        Vector2 dir = delta / len;
        Vector2 perp = new Vector2(-dir.y, dir.x);

        float d = 0f;
        int cnt = 0;
        while (d <= len)
        {
            float sideJitter = ((float)rng.NextDouble() - 0.5f) * 2.2f;
            float yawJitter = ((float)rng.NextDouble() - 0.5f) * 14.0f;
            float flip = (rng.NextDouble() > 0.85) ? 90f : 0f; // occasional corner rotation

            slots.Add(new CandidateSlot
            {
                PosXZ = start + dir * d + perp * sideJitter,
                Yaw = facingYaw + yawJitter + flip,
                Zone = zone,
                DesiredMinGap = minGap
            });

            cnt++;
            float step = Mathf.Lerp(pitchMin, pitchMax, (float)rng.NextDouble());
            if (cnt >= breakEvery)
            {
                d += step + Mathf.Lerp(breakGap * 0.7f, breakGap * 1.3f, (float)rng.NextDouble());
                cnt = 0;
            }
            else
            {
                d += step;
            }
        }
    }

    private static void AddStreetRow(
        List<CandidateSlot> slots,
        string zone,
        float x,
        float zStart,
        float zEnd,
        float facingYaw,
        float pitchMin,
        float pitchMax,
        int breakEvery,
        float breakGap,
        float yawJitterAmp,
        bool skipSavaks,
        float minGap,
        System.Random rng)
    {
        int cnt = 0;
        for (float z = zStart; z <= zEnd;)
        {
            if (skipSavaks && IsNearSavak(z, 13.0f))
            {
                cnt = 0;
                z += 4.5f;
                continue;
            }

            float xJitter = ((float)rng.NextDouble() - 0.5f) * 1.8f;
            float yaw = facingYaw + ((float)rng.NextDouble() - 0.5f) * yawJitterAmp;
            slots.Add(new CandidateSlot
            {
                PosXZ = new Vector2(x + xJitter, z),
                Yaw = yaw,
                Zone = zone,
                DesiredMinGap = minGap
            });

            cnt++;
            float step = Mathf.Lerp(pitchMin, pitchMax, (float)rng.NextDouble());
            if (cnt >= breakEvery)
            {
                z += step + Mathf.Lerp(breakGap * 0.75f, breakGap * 1.25f, (float)rng.NextDouble());
                cnt = 0;
            }
            else
            {
                z += step;
            }
        }
    }

    private static int PickBalancedVariant(
        Vector2 posXZ,
        List<PlacedHouseInfo> placed,
        int[] counts,
        int lastVariant,
        System.Random rng)
    {
        int n = counts.Length;
        float bestScore = float.PositiveInfinity;
        int bestVariant = 0;

        for (int v = 0; v < n; v++)
        {
            // Base score encourages even distribution across all 4 models
            float score = counts[v] * 1.2f + (float)rng.NextDouble() * 1.5f;

            // Strongly avoid placing the same model consecutively
            if (v == lastVariant)
                score += 6.0f;

            // Strongly penalize matching any immediate neighbor within 28m
            for (int i = 0; i < placed.Count; i++)
            {
                if (placed[i].Variant != v) continue;
                float d = Vector2.Distance(posXZ, placed[i].CenterXZ);
                if (d < 22f) score += 20.0f;
                else if (d < 30f) score += 8.0f;
            }

            if (score < bestScore)
            {
                bestScore = score;
                bestVariant = v;
            }
        }

        return bestVariant;
    }

    // -------------------------------------------------------------------------
    // Exclusion Zones & Tier Polygons (Matches ShiganshinaRealTerrainBuilder)
    // -------------------------------------------------------------------------

    private static TierDef[] BuildTierDefinitions()
    {
        var tier2 = new TierDef
        {
            PolyCCW = new[]
            {
                new Vector2(-182f, -68f),
                new Vector2(-132f, -138f),
                new Vector2( -68f, -164f),
                new Vector2(  68f, -164f),
                new Vector2(  96f, -136f),
                new Vector2(  96f,  136f),
                new Vector2(  68f,  164f),
                new Vector2( -68f,  164f),
                new Vector2(-132f,  164f),
                new Vector2(-182f,  112f),
            },
            Ramps = new[]
            {
                new RampDef { TopEdgeCenter = new Vector2( -54f, -164f), OutDir = Vector2.down,  Width = 13f, Length = 17f },
                new RampDef { TopEdgeCenter = new Vector2(  96f, -112f), OutDir = Vector2.right, Width = 13f, Length = 16f },
                new RampDef { TopEdgeCenter = new Vector2(  96f,  104f), OutDir = Vector2.right, Width = 13f, Length = 16f },
                new RampDef { TopEdgeCenter = new Vector2(-114f,  164f), OutDir = Vector2.up,    Width = 13f, Length = 17f },
            }
        };

        var tier3 = new TierDef
        {
            PolyCCW = new[]
            {
                new Vector2(-78f, -54f),
                new Vector2(-56f, -72f),
                new Vector2( 56f, -72f),
                new Vector2( 74f, -54f),
                new Vector2( 74f,  54f),
                new Vector2( 56f,  72f),
                new Vector2(-56f,  72f),
                new Vector2(-78f,  54f),
            },
            Ramps = new[]
            {
                new RampDef { TopEdgeCenter = new Vector2(-42f, -72f), OutDir = Vector2.down,  Width = 13f, Length = 17f },
                new RampDef { TopEdgeCenter = new Vector2( 40f,  72f), OutDir = Vector2.up,    Width = 13f, Length = 17f },
                new RampDef { TopEdgeCenter = new Vector2( 74f, -38f), OutDir = Vector2.right, Width = 12f, Length = 16f },
                new RampDef { TopEdgeCenter = new Vector2(-78f,  36f), OutDir = Vector2.left,  Width = 13f, Length = 17f },
            }
        };

        return new[] { tier2, tier3 };
    }

    private static bool IsSlotAllowed(Vector2 p, TierDef[] tiers, Vector3 towerSpot, float towerClearRadius)
    {
        if (!AOTShiganshinaWallUpgrader.IsInsideDistrict(p.x, p.y, HouseWallMargin))
            return false;

        // East Canal exclusion
        float canalHalfBand = CanalWaterHalfW + CanalQuayWidth + 7.2f;
        if (p.x >= CanalX - canalHalfBand && p.x <= CanalX + canalHalfBand && Mathf.Abs(p.y) <= CanalHalfLen + 8f)
            return false;

        // HQ / Great Civic Plaza exclusion
        if (Mathf.Abs(p.x) <= PlazaHalfX && Mathf.Abs(p.y) <= PlazaHalfZ)
            return false;

        // South & North Gate approaches
        if (Mathf.Abs(p.x) <= 18f && (p.y <= -184f || p.y >= 184f))
            return false;

        // Watch Tower clearance
        if (Vector2.Distance(p, new Vector2(towerSpot.x, towerSpot.z)) < towerClearRadius)
            return false;

        // Small neighborhood pocket plazas
        for (int i = 0; i < PocketPlazas.Length; i++)
        {
            if (Vector2.Distance(p, new Vector2(PocketPlazas[i].x, PocketPlazas[i].y)) < PocketPlazas[i].z)
                return false;
        }

        // Tier retaining walls & ramps
        for (int t = 0; t < tiers.Length; t++)
        {
            Vector2[] poly = tiers[t].PolyCCW;
            for (int i = 0; i < poly.Length; i++)
            {
                if (DistanceToSegment(p, poly[i], poly[(i + 1) % poly.Length]) < TierEdgeSetback)
                    return false;
            }
            RampDef[] ramps = tiers[t].Ramps;
            for (int r = 0; r < ramps.Length; r++)
            {
                Vector2 outN = ramps[r].OutDir.normalized;
                Vector2 side = new Vector2(-outN.y, outN.x);
                Vector2 rel = p - ramps[r].TopEdgeCenter;
                float along = Vector2.Dot(rel, outN);
                float across = Mathf.Abs(Vector2.Dot(rel, side));
                if (along >= -TierEdgeSetback && along <= ramps[r].Length + TierEdgeSetback &&
                    across <= ramps[r].Width * 0.5f + TierEdgeSetback)
                    return false;
            }
        }

        return true;
    }

    private static bool IsNearSavak(float z, float halfClear)
    {
        for (int i = 0; i < SavakZs.Length; i++)
            if (Mathf.Abs(z - SavakZs[i]) < halfClear) return true;
        return false;
    }

    private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lenSq = ab.sqrMagnitude;
        if (lenSq < 0.0001f) return Vector2.Distance(p, a);
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
        return Vector2.Distance(p, a + ab * t);
    }

    // -------------------------------------------------------------------------
    // Real Terrain Height Sampling & Pivot-Independent Grounding
    // -------------------------------------------------------------------------

    private static Terrain FindShiganshinaTerrain(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root == null) continue;
            if (root.name == TerrainObjectName)
            {
                Terrain t = root.GetComponent<Terrain>();
                if (t != null) return t;
            }
            Terrain childT = root.GetComponentInChildren<Terrain>(true);
            if (childT != null && childT.name == TerrainObjectName)
                return childT;
        }
        return Terrain.activeTerrain;
    }

    private static float SampleTerrainHeight(Terrain terrain, float worldX, float worldZ)
    {
        if (terrain != null && terrain.terrainData != null)
        {
            return terrain.SampleHeight(new Vector3(worldX, 0f, worldZ)) + terrain.transform.position.y;
        }

        // Fallback raycast if Terrain component is unavailable
        RaycastHit[] hits = Physics.RaycastAll(new Vector3(worldX, 120f, worldZ), Vector3.down, 180f, ~0, QueryTriggerInteraction.Ignore);
        float bestY = 0f;
        bool found = false;
        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i].collider == null || hits[i].normal.y < 0.85f) continue;
            string n = hits[i].collider.name;
            if (n.StartsWith("MedievalHouse_") || n == WatchTowerName) continue;
            if (!found || hits[i].point.y < bestY)
            {
                bestY = hits[i].point.y;
                found = true;
            }
        }
        return found ? bestY : 0f;
    }

    private static void SampleFootprintTerrainHeights(
        Terrain terrain,
        Vector2 centerXZ,
        Vector2 halfExtents,
        float yawDeg,
        out float centerY,
        out float minY,
        out float maxY)
    {
        centerY = SampleTerrainHeight(terrain, centerXZ.x, centerXZ.y);
        minY = centerY;
        maxY = centerY;

        float rad = yawDeg * Mathf.Deg2Rad;
        float cos = Mathf.Cos(rad);
        float sin = Mathf.Sin(rad);
        Vector2 right = new Vector2(cos, -sin) * halfExtents.x;
        Vector2 fwd = new Vector2(sin, cos) * halfExtents.y;

        Vector2[] corners =
        {
            centerXZ + right + fwd,
            centerXZ - right + fwd,
            centerXZ + right - fwd,
            centerXZ - right - fwd
        };

        for (int i = 0; i < 4; i++)
        {
            float cy = SampleTerrainHeight(terrain, corners[i].x, corners[i].y);
            if (cy < minY) minY = cy;
            if (cy > maxY) maxY = cy;
        }
    }

    private static void GroundObjectOnTerrain(
        GameObject go,
        Terrain terrain,
        out float finalLowestWorldY,
        out float minTerrainY,
        out float maxTerrainY)
    {
        ComputeWorldMeshBounds(go, out Bounds worldBounds, out float lowestVertexY);
        Vector2 centerXZ = new Vector2(go.transform.position.x, go.transform.position.z);
        Vector2 halfExtents = EstimateLocalFootprintHalfExtents(go);

        SampleFootprintTerrainHeights(terrain, centerXZ, halfExtents, go.transform.eulerAngles.y, out _, out minTerrainY, out maxTerrainY);

        // Seat slightly into minTerrainY so no corner ever floats on subtle terrain differences
        float targetBaseY = minTerrainY - GroundEmbedAllowance;
        float deltaY = targetBaseY - lowestVertexY;
        go.transform.position = new Vector3(go.transform.position.x, go.transform.position.y + deltaY, go.transform.position.z);
        finalLowestWorldY = lowestVertexY + deltaY;
    }

    private static ModelMetrics MeasureModelMetrics(GameObject prefab, float targetHeight)
    {
        GameObject temp = UnityEngine.Object.Instantiate(prefab);
        temp.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        temp.transform.localScale = Vector3.one;

        ComputeWorldMeshBounds(temp, out Bounds b, out float lowestY);
        UnityEngine.Object.DestroyImmediate(temp);

        float rawH = Mathf.Max(0.01f, b.size.y);
        float baseScale = targetHeight / rawH;
        string pivotInfo = Mathf.Abs(lowestY) < 0.05f ? "taban" : (lowestY < -0.05f ? "merkez/aşağı kayık" : "yukarı kayık");

        return new ModelMetrics
        {
            RawSize = b.size,
            RawMinY = lowestY,
            RawMaxY = b.max.y,
            BaseScale = baseScale,
            ScaledHalfExtents = new Vector2(b.extents.x * baseScale, b.extents.z * baseScale),
            PivotInfo = pivotInfo
        };
    }

    private static void ComputeWorldMeshBounds(GameObject go, out Bounds bounds, out float lowestVertexY)
    {
        bounds = new Bounds(go.transform.position, Vector3.zero);
        lowestVertexY = float.PositiveInfinity;
        bool hasAny = false;

        MeshFilter[] filters = go.GetComponentsInChildren<MeshFilter>(true);
        for (int i = 0; i < filters.Length; i++)
        {
            MeshFilter mf = filters[i];
            if (mf == null || mf.sharedMesh == null) continue;

            Vector3[] verts = mf.sharedMesh.vertices;
            if (verts != null && verts.Length > 0)
            {
                Matrix4x4 l2w = mf.transform.localToWorldMatrix;
                for (int v = 0; v < verts.Length; v++)
                {
                    Vector3 wp = l2w.MultiplyPoint3x4(verts[v]);
                    if (!hasAny)
                    {
                        bounds = new Bounds(wp, Vector3.zero);
                        hasAny = true;
                    }
                    else
                    {
                        bounds.Encapsulate(wp);
                    }
                    if (wp.y < lowestVertexY) lowestVertexY = wp.y;
                }
            }
        }

        if (!hasAny)
        {
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null) continue;
                Bounds rb = renderers[i].bounds;
                if (!hasAny)
                {
                    bounds = rb;
                    hasAny = true;
                }
                else
                {
                    bounds.Encapsulate(rb);
                }
                if (rb.min.y < lowestVertexY) lowestVertexY = rb.min.y;
            }
        }

        if (float.IsPositiveInfinity(lowestVertexY))
            lowestVertexY = go.transform.position.y;
    }

    private static Vector2 EstimateLocalFootprintHalfExtents(GameObject go)
    {
        Quaternion savedRot = go.transform.rotation;
        Vector3 savedPos = go.transform.position;
        go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        ComputeWorldMeshBounds(go, out Bounds localBounds, out _);
        go.transform.SetPositionAndRotation(savedPos, savedRot);
        return new Vector2(Mathf.Max(0.5f, localBounds.extents.x), Mathf.Max(0.5f, localBounds.extents.z));
    }

    private static float ComputeHorizontalRadius(GameObject go)
    {
        ComputeWorldMeshBounds(go, out Bounds b, out _);
        return Mathf.Sqrt(b.extents.x * b.extents.x + b.extents.z * b.extents.z);
    }

    // -------------------------------------------------------------------------
    // 2D Oriented Bounding Box (OBB) Non-Overlap Check (Separating Axis Theorem)
    // -------------------------------------------------------------------------

    private static bool HasFootprintCollision(
        Vector2 pos,
        Vector2 halfExtents,
        float yawDeg,
        float minEdgeGap,
        List<PlacedHouseInfo> placed)
    {
        float rad = Mathf.Sqrt(halfExtents.x * halfExtents.x + halfExtents.y * halfExtents.y);
        for (int i = 0; i < placed.Count; i++)
        {
            PlacedHouseInfo o = placed[i];
            float quickMax = rad + o.Radius + minEdgeGap;
            if ((pos - o.CenterXZ).sqrMagnitude > quickMax * quickMax)
                continue;

            if (ObbOverlap2D(pos, halfExtents, yawDeg, o.CenterXZ, o.HalfExtents, o.Yaw, minEdgeGap))
                return true;
        }
        return false;
    }

    private static bool ObbOverlap2D(
        Vector2 cA, Vector2 hA, float yawA,
        Vector2 cB, Vector2 hB, float yawB,
        float padding)
    {
        Vector2 eA = hA + Vector2.one * (padding * 0.5f);
        Vector2 eB = hB + Vector2.one * (padding * 0.5f);

        float rA = yawA * Mathf.Deg2Rad;
        float rB = yawB * Mathf.Deg2Rad;
        Vector2 axA0 = new Vector2(Mathf.Cos(rA), -Mathf.Sin(rA));
        Vector2 axA1 = new Vector2(Mathf.Sin(rA),  Mathf.Cos(rA));
        Vector2 axB0 = new Vector2(Mathf.Cos(rB), -Mathf.Sin(rB));
        Vector2 axB1 = new Vector2(Mathf.Sin(rB),  Mathf.Cos(rB));

        Vector2 d = cB - cA;
        if (SeparatedOnAxis(d, axA0, axA0, axA1, eA, axB0, axB1, eB)) return false;
        if (SeparatedOnAxis(d, axA1, axA0, axA1, eA, axB0, axB1, eB)) return false;
        if (SeparatedOnAxis(d, axB0, axA0, axA1, eA, axB0, axB1, eB)) return false;
        if (SeparatedOnAxis(d, axB1, axA0, axA1, eA, axB0, axB1, eB)) return false;
        return true;
    }

    private static bool SeparatedOnAxis(
        Vector2 d, Vector2 axis,
        Vector2 axA0, Vector2 axA1, Vector2 eA,
        Vector2 axB0, Vector2 axB1, Vector2 eB)
    {
        float dist = Mathf.Abs(Vector2.Dot(d, axis));
        float projA = eA.x * Mathf.Abs(Vector2.Dot(axA0, axis)) + eA.y * Mathf.Abs(Vector2.Dot(axA1, axis));
        float projB = eB.x * Mathf.Abs(Vector2.Dot(axB0, axis)) + eB.y * Mathf.Abs(Vector2.Dot(axB1, axis));
        return dist > projA + projB;
    }

    // -------------------------------------------------------------------------
    // Helpers: Materials, Colliders, Name Matching
    // -------------------------------------------------------------------------

    private static bool IsOldHouseObject(GameObject go)
    {
        string n = go.name;
        return n.StartsWith(AOTShiganshinaEnvironmentUpgrader.ExistingHousePrefix) ||
               n.StartsWith(AOTShiganshinaEnvironmentUpgrader.GeneratedHousePrefix);
    }

    private static int ParseVariantFromName(string name)
    {
        if (name.StartsWith("MedievalHouse_1")) return 0;
        if (name.StartsWith("MedievalHouse_2")) return 1;
        if (name.StartsWith("MedievalHouse_3")) return 2;
        if (name.StartsWith("MedievalHouse_4")) return 3;
        return -1;
    }

    private static Material GetOrCreateHouseMaterial(int houseIndex, string baseColorPath, string normalPath, string aoPath)
    {
        if (!AssetDatabase.IsValidFolder(MaterialsDir))
        {
            System.IO.Directory.CreateDirectory(MaterialsDir);
            AssetDatabase.Refresh();
        }

        string matPath = $"{MaterialsDir}/MedievalHouse_{houseIndex}.mat";
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (existing != null)
            return existing;

        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = new Material(shader);

        Texture2D baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(baseColorPath);
        Texture2D normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
        Texture2D aoTex = AssetDatabase.LoadAssetAtPath<Texture2D>(aoPath);

        if (baseTex != null)
        {
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", baseTex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", baseTex);
        }
        if (normalTex != null)
        {
            EnsureNormalMapImporter(normalPath);
            normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
            if (mat.HasProperty("_BumpMap")) mat.SetTexture("_BumpMap", normalTex);
            mat.EnableKeyword("_NORMALMAP");
        }
        if (aoTex != null && mat.HasProperty("_OcclusionMap"))
        {
            mat.SetTexture("_OcclusionMap", aoTex);
            mat.EnableKeyword("_OCCLUSIONMAP");
        }
        if (mat.HasProperty("_Smoothness"))
            mat.SetFloat("_Smoothness", 0.16f);

        AssetDatabase.CreateAsset(mat, matPath);
        return mat;
    }

    private static void EnsureNormalMapImporter(string assetPath)
    {
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer != null && importer.textureType != TextureImporterType.NormalMap)
        {
            importer.textureType = TextureImporterType.NormalMap;
            importer.SaveAndReimport();
        }
    }

    private static void ApplyMaterialAndColliders(GameObject root, Material mat, bool markStatic)
    {
        MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
        for (int i = 0; i < filters.Length; i++)
        {
            MeshFilter mf = filters[i];
            if (mf == null || mf.sharedMesh == null) continue;

            MeshRenderer mr = mf.GetComponent<MeshRenderer>();
            if (mr != null && mat != null)
                mr.sharedMaterial = mat;

            if (mf.GetComponent<Collider>() == null)
            {
                MeshCollider mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
            }
            if (markStatic)
                mf.gameObject.isStatic = true;
        }
        if (markStatic)
            root.isStatic = true;
    }

    private static void AddMeshCollidersAndStatic(GameObject root)
    {
        MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
        for (int i = 0; i < filters.Length; i++)
        {
            MeshFilter mf = filters[i];
            if (mf == null || mf.sharedMesh == null) continue;

            if (mf.GetComponent<Collider>() == null)
            {
                MeshCollider mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
            }
            mf.gameObject.isStatic = true;
        }
        root.isStatic = true;
    }
}
#endif
