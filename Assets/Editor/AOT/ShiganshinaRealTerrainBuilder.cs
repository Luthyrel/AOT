#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using AOT.Shiganshina;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AOT.Shiganshina.Editor
{
    /// <summary>
    /// Attack on Titan – Shiganshina Unified 3-Tier AoTR Builder (V4).
    ///
    /// Built directly from the user's AoTR screenshots &amp; explicit corrections:
    /// - ONE unified, centered 3-tier stepped city (NO random separate boxes!):
    ///     • Kat 3 (En Üst Kat, y = +8.4m): The Great Commandery + Civic Fountain + Great Civic Plaza
    ///       (lifts Commandery &amp; Plaza cleanly to +8.4m; restored to 0.0m on menu 4 Rollback!)
    ///     • Kat 2 (Orta Kat,   y = +4.2m): Single monumental chamfered terrace wrapping around Kat 3,
    ///       stopping cleanly west of the East Canal valley and inside the Wall Maria ODM corridor.
    ///     • Kat 1 (Alt Kat,    y =  0.0m): Wall Maria perimeter corridor, Gates, East Canal &amp; East strip.
    /// - Dead-flat elevation on EVERY tier (NO slopes inside neighborhoods; minΔ = maxΔ = 0.000m).
    /// - Solid vertical 3D stone retaining walls (Weathered_Cobble + Limestone coping curb + Collider)
    ///   around Kat 2 and Kat 3, with 4 wide seamless grass-clad ramps on each tier.
    /// - Vibrant, natural Shiganshina anime green grass across ALL 3 tiers and ramps.
    /// - Hides flat 'Connected Cobblestone Streets' reversibly (restored on menu 4).
    /// - Removes added interior EA03 trees inside Wall Maria without touching exterior hill pines.
    /// </summary>
    public static class ShiganshinaRealTerrainBuilder
    {
        public const string TerrainObjectName = "Shiganshina_Real_Terrain";
        private const string UrbanRootName = "Shiganshina_Urban_Layout";
        private const string TierGeoRootName = "Shiganshina_Tier_Walls_And_Ramps";
        private const string TreesRootName = "Courtyard_And_Perimeter_Trees";
        private const string OuterTreesRootName = "Outer Pine Groves and Hill Trees";
        private const string OldRoadsObjectName = "Connected Cobblestone Streets";
        private const string CommanderyObjectName = "The Great Commandery | District Landmark";
        private const string PlazaObjectName = "Great Civic Plaza";

        private const string TerrainFolder = "Assets/Shiganshina/Terrain";
        private const string LayersFolder = "Assets/Shiganshina/Terrain/Layers";
        private const string BakedTexFolder = "Assets/Shiganshina/Terrain/Textures";
        private const string RampMeshFolder = "Assets/Shiganshina/Terrain/Ramps";
        private const string TerrainDataPath = TerrainFolder + "/Shiganshina_TerrainData.asset";
        private const string RampGrassMatPath = TerrainFolder + "/Shiganshina_RampGrass.mat";
        private const string HousePrefabPath = "Assets/Prefabs/Buildings/House.prefab";
        private const string WallMatPath = "Assets/Shiganshina/Materials/Weathered_Cobble.mat";
        private const string CopingMatPath = "Assets/Shiganshina/Materials/Limestone.mat";

        private static readonly string[] TreePrefabPaths =
        {
            "Assets/EmaceArt/Slavic World Free/Prefabs/Nature/Tree/EA03_Nature_Tree_01b_PRE.prefab",
            "Assets/EmaceArt/Slavic World Free/Prefabs/Nature/Tree/EA03_Nature_Tree_02b_PRE.prefab",
            "Assets/EmaceArt/Slavic World Free/Prefabs/Nature/Tree/EA03_Nature_Tree_03b_PRE.prefab",
            "Assets/EmaceArt/Slavic World Free/Prefabs/Nature/Tree/EA03_Nature_Tree_05a_PRE.prefab",
        };

        private const string SourceGrassTexPath = "Assets/EmaceArt/Slavic World Free/Texture/Flower_Grass.png";
        private const string SourceGrassNormalPath = "Assets/EmaceArt/Slavic World Free/Texture/Flower_Grass_NM.png";
        private const string SourceDirtTexPath = "Assets/EmaceArt/Slavic World Free/Texture/Pobbles_Sand_Dirt.png";

        // Terrain dimensions
        private const float TerrainSizeXZ = 768f;
        private const float TerrainHeightMax = 72f;
        private const float TerrainBaseY = -4.0f;
        private const int HeightmapRes = 513;
        private const int AlphamapRes = 512;
        private const int LayerCount = 7;

        // Exact 3 dead-flat tier elevations (Commandery & Plaza sit on the VERY TOP!)
        private const float Tier1Y = 0.0f;
        private const float Tier2Y = 4.2f;
        private const float Tier3Y = 8.4f;
        private const float PlazaRecess = 0.06f;

        // Scene constants
        private const float HouseWallMargin = 17.0f;
        private const float WallEdgeSetback = 6.8f;

        private const float CanalX = AOTShiganshinaEnvironmentUpgrader.CanalCenterX;          // 125f
        private const float CanalWaterHalfW = AOTShiganshinaEnvironmentUpgrader.CanalWaterHalfW; // 8f
        private const float CanalQuayWidth = AOTShiganshinaEnvironmentUpgrader.CanalQuayWidth;   // 3.2f
        private const float CanalHalfLen = AOTShiganshinaEnvironmentUpgrader.CanalHalfLen;     // 188f
        private static readonly float[] SavakZs = AOTShiganshinaEnvironmentUpgrader.SavakZs;   // -126, -42, 42, 126

        // Great Civic Plaza exclusion bounds (118x110m + small green rim)
        private const float PlazaHalfX = 61.5f;
        private const float PlazaHalfZ = 57.5f;

        // ---------------------------------------------------------------------
        // Unified Centered 3-Tier Plateau Definitions (CCW winding)
        // ---------------------------------------------------------------------

        private struct RampDef
        {
            public string Name;
            public Vector2 TopEdgeCenter;
            public Vector2 OutDir;
            public float Width;
            public float Length;
            public float TopY;
            public float BottomY;
        }

        private class TierPlateau
        {
            public string Name;
            public float TopY;
            public float BaseY;
            public Vector2[] PolyCCW;
            public RampDef[] Ramps;
        }

        private static TierPlateau[] BuildTierDefinitions()
        {
            // Kat 2 (Orta Kat, +4.2m): Single continuous chamfered plateau wrapping around Commandery
            // West edge -182m, East edge +96m (cleanly overlooking the East Canal at x=125!),
            // South edge -164m (cleanly inside Wall Maria south arc), North edge +164m.
            var tier2 = new TierPlateau
            {
                Name = "Tier2_Middle_District",
                TopY = Tier2Y,
                BaseY = Tier1Y,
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
                    new RampDef { Name = "Ramp_T2_SWCorner", TopEdgeCenter = new Vector2( -54f, -164f), OutDir = Vector2.down,  Width = 13f, Length = 17f, TopY = Tier2Y, BottomY = Tier1Y },
                    new RampDef { Name = "Ramp_T2_SECorner", TopEdgeCenter = new Vector2(  96f, -112f), OutDir = Vector2.right, Width = 13f, Length = 16f, TopY = Tier2Y, BottomY = Tier1Y },
                    new RampDef { Name = "Ramp_T2_NECorner", TopEdgeCenter = new Vector2(  96f,  104f), OutDir = Vector2.right, Width = 13f, Length = 16f, TopY = Tier2Y, BottomY = Tier1Y },
                    new RampDef { Name = "Ramp_T2_NWCorner", TopEdgeCenter = new Vector2(-114f,  164f), OutDir = Vector2.up,    Width = 13f, Length = 17f, TopY = Tier2Y, BottomY = Tier1Y },
                }
            };

            // Kat 3 (En Üst Kat, +8.4m): Commandery + Civic Fountain + Great Civic Plaza crest!
            var tier3 = new TierPlateau
            {
                Name = "Tier3_Commandery_Citadel",
                TopY = Tier3Y,
                BaseY = Tier2Y,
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
                    new RampDef { Name = "Ramp_T3_SW",        TopEdgeCenter = new Vector2(-42f, -72f), OutDir = Vector2.down,  Width = 13f, Length = 17f, TopY = Tier3Y, BottomY = Tier2Y },
                    new RampDef { Name = "Ramp_T3_NE",        TopEdgeCenter = new Vector2( 40f,  72f), OutDir = Vector2.up,    Width = 13f, Length = 17f, TopY = Tier3Y, BottomY = Tier2Y },
                    new RampDef { Name = "Ramp_T3_EastLow",   TopEdgeCenter = new Vector2( 74f, -38f), OutDir = Vector2.right, Width = 12f, Length = 16f, TopY = Tier3Y, BottomY = Tier2Y },
                    new RampDef { Name = "Ramp_T3_WestHigh",  TopEdgeCenter = new Vector2(-78f,  36f), OutDir = Vector2.left,  Width = 13f, Length = 17f, TopY = Tier3Y, BottomY = Tier2Y },
                }
            };

            return new[] { tier2, tier3 };
        }

        // ---------------------------------------------------------------------
        // Editor Menu Actions
        // ---------------------------------------------------------------------

        [MenuItem("AOT/Shiganshina Terrain/1. Rebuild Ground & Dense Shiganshina City")]
        public static void RebuildGroundAndCity()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || scene.name != AOTShiganshinaEnvironmentUpgrader.TargetSceneName)
            {
                EditorUtility.DisplayDialog(
                    "Shiganshina Terrain & City",
                    $"Lütfen önce '{AOTShiganshinaEnvironmentUpgrader.TargetSceneName}' sahnesini açın.",
                    "Tamam");
                return;
            }

            EnsureFolder("Assets/Shiganshina", "Terrain");
            EnsureFolder(TerrainFolder, "Layers");
            EnsureFolder(TerrainFolder, "Textures");
            EnsureFolder(TerrainFolder, "Ramps");

            // 1. Hide flat 9x9 square road meshes (reversible; restored on menu 4)
            GameObject oldRoads = FindByName(scene, OldRoadsObjectName);
            if (oldRoads != null && oldRoads.activeSelf)
            {
                Undo.RecordObject(oldRoads, "Hide Flat Square Road Meshes");
                oldRoads.SetActive(false);
            }

            // 2. Lift Commandery (incl. child Civic Fountain) & Great Civic Plaza cleanly onto the TOP TIER (+8.4m)
            SetLandmarkElevation(scene, Tier3Y);

            TierPlateau[] tiers = BuildTierDefinitions();

            // Lift Player safely above its exact tier surface so it NEVER spawns under the map!
            PlacePlayerAboveTier(scene, tiers);

            // 3. Create/update genuine Unity TerrainData asset on disk
            TerrainData td = AssetDatabase.LoadAssetAtPath<TerrainData>(TerrainDataPath);
            if (td == null)
            {
                td = new TerrainData();
                AssetDatabase.CreateAsset(td, TerrainDataPath);
            }

            td.heightmapResolution = HeightmapRes;
            td.alphamapResolution = AlphamapRes;
            td.baseMapResolution = 1024;
            td.SetDetailResolution(512, 16);
            td.size = new Vector3(TerrainSizeXZ, TerrainHeightMax, TerrainSizeXZ);
            td.terrainLayers = CreateOrLoadDarkTerrainLayers();

            // 4. Build dead-flat 3-tier heightmap (0.0m / +4.2m / +8.4m)
            BuildFlatTierHeightmap(td, tiers);

            GameObject oldTerrain = FindByName(scene, TerrainObjectName);
            if (oldTerrain != null) Undo.DestroyObjectImmediate(oldTerrain);

            GameObject terrainGo = Terrain.CreateTerrainGameObject(td);
            terrainGo.name = TerrainObjectName;
            terrainGo.transform.position = new Vector3(-TerrainSizeXZ * 0.5f, TerrainBaseY, -TerrainSizeXZ * 0.5f);
            SceneManager.MoveGameObjectToScene(terrainGo, scene);

            Terrain terrain = terrainGo.GetComponent<Terrain>();
            terrain.heightmapPixelError = 2.0f;
            terrain.basemapDistance = 540f;
            terrain.drawTreesAndFoliage = false;
            terrain.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;

            Shader urpTerrainShader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if (urpTerrainShader != null)
            {
                string matPath = TerrainFolder + "/Shiganshina_Terrain_URP.mat";
                Material tMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (tMat == null)
                {
                    tMat = new Material(urpTerrainShader) { name = "Shiganshina_Terrain_URP" };
                    AssetDatabase.CreateAsset(tMat, matPath);
                }
                else if (tMat.shader != urpTerrainShader)
                {
                    tMat.shader = urpTerrainShader;
                }
                // Match ramp material's pure matte settings so Terrain never reflects sky glare as grey-brown
                tMat.SetColor("_BaseColor", Color.white);
                for (int li = 0; li < 4; li++)
                {
                    tMat.SetFloat($"_Smoothness{li}", 0.03f);
                    tMat.SetFloat($"_Metallic{li}", 0.0f);
                }
                EditorUtility.SetDirty(tMat);
                terrain.materialTemplate = tMat;
            }

            TerrainCollider tc = terrainGo.GetComponent<TerrainCollider>();
            if (tc != null)
            {
                tc.terrainData = td;
                tc.enabled = true;
            }

            Undo.RegisterCreatedObjectUndo(terrainGo, "Rebuild Shiganshina Unified 3-Tier Terrain");

            // 5. Build vertical 3D stone retaining walls & seamless grass-clad ramps matching the Terrain grass
            Material rampGrassMat = CreateOrLoadRampGrassMaterial();
            int wallCount = BuildRetainingWallsAndRamps(scene, tiers, rampGrassMat, out int rampCount);

            // 6. Place natural, asymmetric Shiganshina neighborhood houses on dead-flat Kat 1 & Kat 2
            List<HouseSlot> placedSlots = RebuildFlatTierHouseLayout(scene, tiers, out int reusedCount, out int addedCount, out int totalCount);

            // 7. Remove added EA03 trees inside Wall Maria, old 'Green Courtyard' patches, fix floating/interior pines & texture savaks
            int removedInteriorTrees = RemoveInteriorAddedTrees(scene);
            int removedCourtyards = RemoveGreenCourtyards(scene);
            FixFloatingAndInteriorPineTrees(scene, terrain, out int removedPines, out int groundedPines);
            ApplyTexturedSavakMaterials(scene);

            // 8. Paint identical matte meadow grass splatmap seamlessly across all 3 tiers
            BuildAlphamap(td, tiers, placedSlots);
            terrain.Flush();

            EditorUtility.SetDirty(td);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = terrainGo;

            Debug.Log(
                $"[AOT Shiganshina Unified 3-Tier V4] Complete! Commandery & Plaza at +{Tier3Y:F1}m. " +
                $"Retaining walls={wallCount}, Terrain ramps={rampCount}. " +
                $"Houses: total={totalCount} (reused={reusedCount}, added={addedCount}). " +
                $"Removed interior trees={removedInteriorTrees}, Green Courtyards={removedCourtyards}, " +
                $"Pines removed={removedPines}, Pines grounded={groundedPines}.");

            AuditCityGroundAndHouses();
        }

        [MenuItem("AOT/Shiganshina Terrain/2. Audit City Ground & Houses")]
        public static void AuditCityGroundAndHouses()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid()) return;

            GameObject terrainGo = FindByName(scene, TerrainObjectName);
            Terrain terrain = terrainGo != null ? terrainGo.GetComponent<Terrain>() : null;
            if (terrain == null)
            {
                Debug.LogWarning("[AOT Audit] Shiganshina_Real_Terrain not found. Run menu 1 first.");
                return;
            }

            TierPlateau[] tiers = BuildTierDefinitions();
            List<Transform> houses = CollectAllHouseTransforms(scene);
            float baseY = terrain.transform.position.y;
            float minDelta = float.MaxValue;
            float maxDelta = float.MinValue;
            float sumAbsDelta = 0f;
            int buried = 0, floating = 0, inCanal = 0, inPlaza = 0, outsideWall = 0;
            int t1Count = 0, t2Count = 0, t3Count = 0;

            foreach (Transform t in houses)
            {
                Vector3 p = t.position;
                float expectedY = GetExactTierElevation(p.x, p.z, tiers);
                if (expectedY < 1f) t1Count++;
                else if (expectedY < 6f) t2Count++;
                else t3Count++;

                float delta = expectedY - p.y;
                minDelta = Mathf.Min(minDelta, delta);
                maxDelta = Mathf.Max(maxDelta, delta);
                sumAbsDelta += Mathf.Abs(delta);
                if (delta > 0.10f) buried++;
                else if (delta < -0.10f) floating++;

                if (IsInsideCanalExclusion(p.x, p.z)) inCanal++;
                if (IsInsidePlazaExclusion(p.x, p.z)) inPlaza++;
                if (!AOTShiganshinaWallUpgrader.IsInsideDistrict(p.x, p.z, 12f)) outsideWall++;
            }

            float avgAbs = houses.Count > 0 ? sumAbsDelta / houses.Count : 0f;
            float SampleY(float x, float z) => terrain.SampleHeight(new Vector3(x, 0f, z)) + baseY;
            GameObject cmd = FindByName(scene, CommanderyObjectName);
            GameObject plaza = FindByName(scene, PlazaObjectName);
            GameObject oldRoads = FindByName(scene, OldRoadsObjectName);

            Debug.Log(
                $"[AOT Shiganshina Unified 3-Tier V4 Audit]\n" +
                $"• Commandery Y={(cmd != null ? cmd.transform.position.y : 0f):F2}m | Plaza Y={(plaza != null ? plaza.transform.position.y : 0f):F2}m (target +{Tier3Y:F2}m)\n" +
                $"• Total Houses: {houses.Count} [Kat1(0m)={t1Count}, Kat2(+4.2m)={t2Count}, Kat3(+8.4m)={t3Count}]\n" +
                $"• Flat-Tier Grounding: minΔ={minDelta:F3}m, maxΔ={maxDelta:F3}m, avg|Δ|={avgAbs:F3}m (buried={buried}, floating={floating})\n" +
                $"• Exclusions: inCanal={inCanal} | inPlaza={inPlaza} | outsideWallRing={outsideWall}\n" +
                $"• Flat '{OldRoadsObjectName}': {(oldRoads == null ? "missing" : (oldRoads.activeSelf ? "ACTIVE" : "HIDDEN"))}\n" +
                $"• Terrain Samples: Kat1(-210,0)={SampleY(-210f, 0f):F2}m | CanalBed(125,0)={SampleY(CanalX, 0f):F2}m | Kat2(-120,0)={SampleY(-120f, 0f):F2}m | Kat3(0,0)={SampleY(0f, 0f):F2}m");
        }

        [MenuItem("AOT/Shiganshina Terrain/3. Toggle Old Surrounding Hills (Test)")]
        public static void ToggleOldSurroundingHills()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid()) return;

            GameObject oldHills = FindByName(scene, "Surrounding Hills");
            if (oldHills == null) return;

            Undo.RecordObject(oldHills, "Toggle Surrounding Hills");
            bool nextState = !oldHills.activeSelf;
            oldHills.SetActive(nextState);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[AOT Terrain] 'Surrounding Hills' is now {(nextState ? "ACTIVE" : "INACTIVE (hidden for test)")}. Not deleted.");
        }

        [MenuItem("AOT/Shiganshina Terrain/4. Remove Real Terrain (Rollback)")]
        public static void RemoveRealTerrain()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid()) return;

            // Restore Commandery (incl. Civic Fountain), Great Civic Plaza & Player back to ground level
            SetLandmarkElevation(scene, 0.0f);
            GameObject player = FindByName(scene, "Player");
            if (player != null)
            {
                Undo.RecordObject(player.transform, "Restore Player Elevation");
                Vector3 pp = player.transform.position;
                player.transform.position = new Vector3(pp.x, 1.0f, pp.z);
            }

            GameObject terrainGo = FindByName(scene, TerrainObjectName);
            if (terrainGo != null) Undo.DestroyObjectImmediate(terrainGo);

            GameObject tierGeo = FindByName(scene, TierGeoRootName);
            if (tierGeo != null) Undo.DestroyObjectImmediate(tierGeo);

            GameObject oldHills = FindByName(scene, "Surrounding Hills");
            if (oldHills != null && !oldHills.activeSelf)
            {
                Undo.RecordObject(oldHills, "Restore Surrounding Hills");
                oldHills.SetActive(true);
            }

            GameObject oldRoads = FindByName(scene, OldRoadsObjectName);
            if (oldRoads != null && !oldRoads.activeSelf)
            {
                Undo.RecordObject(oldRoads, "Restore Connected Cobblestone Streets");
                oldRoads.SetActive(true);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[AOT Terrain] Rolled back: Real Terrain & 3-tier walls/ramps removed; Commandery, Plaza, Surrounding Hills & Roads restored.");
        }

        private static void PlacePlayerAboveTier(Scene scene, TierPlateau[] tiers)
        {
            GameObject player = FindByName(scene, "Player");
            if (player == null) return;
            Undo.RecordObject(player.transform, "Lift Player Above Terrain Tier");
            Vector3 pp = player.transform.position;
            float tierY = GetExactTierElevation(pp.x, pp.z, tiers);
            player.transform.position = new Vector3(pp.x, tierY + 1.05f, pp.z);
        }

        private static void SetLandmarkElevation(Scene scene, float y)
        {
            GameObject cmd = FindByName(scene, CommanderyObjectName);
            if (cmd != null)
            {
                Undo.RecordObject(cmd.transform, "Set Commandery Elevation");
                Vector3 p = cmd.transform.position;
                cmd.transform.position = new Vector3(p.x, y, p.z);
            }

            GameObject plaza = FindByName(scene, PlazaObjectName);
            if (plaza != null)
            {
                Undo.RecordObject(plaza.transform, "Set Plaza Elevation");
                Vector3 p = plaza.transform.position;
                plaza.transform.position = new Vector3(p.x, y, p.z);
            }
        }

        // ---------------------------------------------------------------------
        // Vertical 3D Stone Retaining Walls & Seamless Grass-Clad Ramps
        // ---------------------------------------------------------------------

        private static int BuildRetainingWallsAndRamps(Scene scene, TierPlateau[] tiers, Material rampGrassMat, out int rampCount)
        {
            GameObject oldGeo = FindByName(scene, TierGeoRootName);
            if (oldGeo != null) Undo.DestroyObjectImmediate(oldGeo);

            GameObject root = new GameObject(TierGeoRootName);
            SceneManager.MoveGameObjectToScene(root, scene);
            Undo.RegisterCreatedObjectUndo(root, "Build Unified 3-Tier Walls & Grass Ramps");

            Material wallMat = AssetDatabase.LoadAssetAtPath<Material>(WallMatPath);
            Material copingMat = AssetDatabase.LoadAssetAtPath<Material>(CopingMatPath);

            int wallSegments = 0;
            rampCount = 0;

            foreach (TierPlateau tp in tiers)
            {
                GameObject tpGo = new GameObject(tp.Name);
                tpGo.transform.SetParent(root.transform, false);

                Vector2[] poly = tp.PolyCCW;
                float topY = tp.TopY;
                float botY = tp.BaseY - 1.5f;

                for (int i = 0; i < poly.Length; i++)
                {
                    Vector2 a = poly[i];
                    Vector2 b = poly[(i + 1) % poly.Length];
                    Vector2 edge = b - a;
                    float edgeLen = edge.magnitude;
                    if (edgeLen < 0.1f) continue;
                    Vector2 dir = edge / edgeLen;
                    Vector2 outN = new Vector2(dir.y, -dir.x); // CCW outward normal

                    var gaps = new List<(float s0, float s1)>();
                    for (int r = 0; r < tp.Ramps.Length; r++)
                    {
                        RampDef ramp = tp.Ramps[r];
                        float proj = Vector2.Dot(ramp.TopEdgeCenter - a, dir);
                        float perp = Mathf.Abs(Vector2.Dot(ramp.TopEdgeCenter - a, outN));
                        if (perp < 1.2f && proj > -1f && proj < edgeLen + 1f)
                        {
                            float halfW = ramp.Width * 0.5f;
                            gaps.Add((Mathf.Max(0f, proj - halfW), Mathf.Min(edgeLen, proj + halfW)));
                        }
                    }
                    gaps.Sort((u, v) => u.s0.CompareTo(v.s0));

                    float cur = 0f;
                    for (int g = 0; g <= gaps.Count; g++)
                    {
                        float end = g < gaps.Count ? gaps[g].s0 : edgeLen;
                        if (end - cur > 0.5f)
                        {
                            CreateStoneWallSegment(tpGo.transform, a + dir * cur, a + dir * end, outN, botY, topY, wallMat, copingMat, $"{tp.Name}_Wall_{wallSegments + 1:00}");
                            wallSegments++;
                        }
                        if (g < gaps.Count) cur = Mathf.Max(cur, gaps[g].s1);
                    }
                }

                // Ramps are now sculpted directly into the Terrain heightmap (ApplyTerrainRampSlopes) —
                // NO separate ramp mesh objects, guaranteeing 100% identical Terrain color, shader & tiling!
                rampCount += tp.Ramps.Length;
            }

            return wallSegments;
        }

        private static void CreateStoneWallSegment(
            Transform parent,
            Vector2 p0,
            Vector2 p1,
            Vector2 outN,
            float botY,
            float topY,
            Material wallMat,
            Material copingMat,
            string name)
        {
            const float thickness = 2.0f;
            float len = Vector2.Distance(p0, p1);
            Vector2 mid = (p0 + p1) * 0.5f - outN * (thickness * 0.35f);
            float height = topY - botY;
            float yaw = Mathf.Atan2(outN.x, outN.y) * Mathf.Rad2Deg;

            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = name;
            wall.transform.SetParent(parent, false);
            wall.transform.position = new Vector3(mid.x, botY + height * 0.5f, mid.y);
            wall.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            wall.transform.localScale = new Vector3(len + 0.45f, height, thickness);
            wall.isStatic = true;
            if (wallMat != null) wall.GetComponent<MeshRenderer>().sharedMaterial = wallMat;

            GameObject coping = GameObject.CreatePrimitive(PrimitiveType.Cube);
            coping.name = name + "_Coping";
            coping.transform.SetParent(wall.transform, false);
            coping.transform.localPosition = new Vector3(0f, 0.5f + (0.45f / height) * 0.5f, 0.08f);
            coping.transform.localScale = new Vector3(1.0f, 0.45f / height, 1.18f);
            coping.isStatic = true;
            if (copingMat != null) coping.GetComponent<MeshRenderer>().sharedMaterial = copingMat;
        }

        private static void CreateGrassRamp(Transform parent, RampDef ramp, Material grassMat)
        {
            // Solid, closed, outward-wound grass embankment wedge whose planar UVs align
            // continuously with the Terrain grass tile (12x12m) — zero stone-to-grass jump!
            GameObject go = new GameObject(ramp.Name);
            go.transform.SetParent(parent, false);

            Vector2 outN = ramp.OutDir.normalized;
            float yaw = Mathf.Atan2(outN.x, outN.y) * Mathf.Rad2Deg;
            float dy = ramp.TopY - ramp.BottomY;
            float len = ramp.Length;
            float halfW = ramp.Width * 0.5f + 0.22f; // Slight overlap closes side seams against retaining walls
            const float topTuck = 0.65f;             // Tucks seamlessly into upper tier terrace
            const float bottomApron = 0.90f;         // Feathers gently onto lower tier grass
            const float baseDepth = -0.85f;          // Extends solidly beneath lower tier
            const int segs = 10;                     // Smooth S-curve ease at top & bottom lips
            const float tileMeters = 12f;

            go.transform.position = new Vector3(ramp.TopEdgeCenter.x, ramp.BottomY, ramp.TopEdgeCenter.y);
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            Transform tr = go.transform;
            var verts = new List<Vector3>(160);
            var uvs = new List<Vector2>(160);
            var tris = new List<int>(240);

            Vector2 WorldUV(Vector3 localPos)
            {
                Vector3 wp = tr.TransformPoint(localPos);
                return new Vector2((wp.x - TerrainBaseXZ()) / tileMeters, (wp.z - TerrainBaseXZ()) / tileMeters);
            }

            float RampProfileY(float zLocal)
            {
                if (zLocal <= 0f) return dy + 0.01f;
                if (zLocal >= len) return Mathf.Lerp(0.01f, -0.02f, Mathf.InverseLerp(len, len + bottomApron, zLocal));
                float t = zLocal / len;
                // Gentle eased ramp curve so top/bottom blend naturally instead of a sharp crease
                float eased = Mathf.Lerp(t, t * t * (3f - 2f * t), 0.55f);
                return Mathf.Lerp(dy + 0.01f, 0.01f, eased);
            }

            float[] zs = new float[segs + 1];
            float[] ys = new float[segs + 1];
            zs[0] = -topTuck;
            ys[0] = dy + 0.01f;
            for (int i = 1; i < segs; i++)
            {
                float t = i / (float)(segs - 1);
                zs[i] = Mathf.Lerp(0f, len, t);
                ys[i] = RampProfileY(zs[i]);
            }
            zs[segs] = len + bottomApron;
            ys[segs] = -0.02f;

            // Top grassy surface strips + left/right solid grass embankment skirts
            for (int i = 0; i < segs; i++)
            {
                float z0 = zs[i], z1 = zs[i + 1];
                float y0 = ys[i], y1 = ys[i + 1];

                Vector3 tl0 = new Vector3(-halfW, y0, z0);
                Vector3 tr0 = new Vector3( halfW, y0, z0);
                Vector3 tl1 = new Vector3(-halfW, y1, z1);
                Vector3 tr1 = new Vector3( halfW, y1, z1);

                Vector3 bl0 = new Vector3(-halfW, baseDepth, z0);
                Vector3 br0 = new Vector3( halfW, baseDepth, z0);
                Vector3 bl1 = new Vector3(-halfW, baseDepth, z1);
                Vector3 br1 = new Vector3( halfW, baseDepth, z1);

                Vector3 topNormal = Vector3.Cross(tr0 - tl0, tl1 - tl0).normalized;
                if (topNormal.y < 0f) topNormal = -topNormal;

                // Top sloped grass face
                AddQuadOutward(verts, uvs, tris, tl0, tr0, tr1, tl1, topNormal, WorldUV);
                // Left solid grassy side face
                AddQuadOutward(verts, uvs, tris, bl0, tl0, tl1, bl1, Vector3.left, p => new Vector2((p.z + topTuck) / tileMeters, (p.y - baseDepth) / tileMeters));
                // Right solid grassy side face
                AddQuadOutward(verts, uvs, tris, tr0, br0, br1, tr1, Vector3.right, p => new Vector2((p.z + topTuck) / tileMeters, (p.y - baseDepth) / tileMeters));
                // Bottom cap
                AddQuadOutward(verts, uvs, tris, bl0, bl1, br1, br0, Vector3.down, WorldUV);
            }

            // Back cap (tucked into upper tier) & front cap (tucked below lower tier)
            AddQuadOutward(
                verts, uvs, tris,
                new Vector3(-halfW, baseDepth, zs[0]),
                new Vector3( halfW, baseDepth, zs[0]),
                new Vector3( halfW, ys[0], zs[0]),
                new Vector3(-halfW, ys[0], zs[0]),
                Vector3.back,
                p => new Vector2(p.x / tileMeters, (p.y - baseDepth) / tileMeters));

            AddQuadOutward(
                verts, uvs, tris,
                new Vector3(-halfW, baseDepth, zs[segs]),
                new Vector3( halfW, baseDepth, zs[segs]),
                new Vector3( halfW, ys[segs], zs[segs]),
                new Vector3(-halfW, ys[segs], zs[segs]),
                Vector3.forward,
                p => new Vector2(p.x / tileMeters, (p.y - baseDepth) / tileMeters));

            Mesh mesh = new Mesh { name = ramp.Name + "_Mesh" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();

            // Persist mesh asset so Unity scene save/reload never loses ramp geometry
            string meshPath = $"{RampMeshFolder}/{ramp.Name}_Mesh.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing);
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(mesh);
                mesh = existing;
            }
            else
            {
                AssetDatabase.CreateAsset(mesh, meshPath);
            }

            GameObject slope = new GameObject(ramp.Name + "_Slope");
            slope.transform.SetParent(go.transform, false);
            slope.isStatic = true;

            MeshFilter mf = slope.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            MeshRenderer mr = slope.AddComponent<MeshRenderer>();
            if (grassMat != null) mr.sharedMaterial = grassMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = true;

            MeshCollider mc = slope.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
        }

        private static void AddQuadOutward(
            List<Vector3> verts,
            List<Vector2> uvs,
            List<int> tris,
            Vector3 a,
            Vector3 b,
            Vector3 c,
            Vector3 d,
            Vector3 desiredOutNormal,
            System.Func<Vector3, Vector2> uvFunc)
        {
            int idx = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            uvs.Add(uvFunc(a)); uvs.Add(uvFunc(b)); uvs.Add(uvFunc(c)); uvs.Add(uvFunc(d));

            // Unity left-handed front face winding: Cross(v1 - v0, v2 - v0) points toward viewer
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(n, desiredOutNormal) >= 0f)
            {
                tris.Add(idx + 0); tris.Add(idx + 1); tris.Add(idx + 2);
                tris.Add(idx + 0); tris.Add(idx + 2); tris.Add(idx + 3);
            }
            else
            {
                tris.Add(idx + 0); tris.Add(idx + 2); tris.Add(idx + 1);
                tris.Add(idx + 0); tris.Add(idx + 3); tris.Add(idx + 2);
            }
        }

        // ---------------------------------------------------------------------
        // Dead-Flat 3-Tier Heightmap (Commandery Plaza recessed -0.06m on Kat 3)
        // ---------------------------------------------------------------------

        private static void BuildFlatTierHeightmap(TerrainData td, TierPlateau[] tiers)
        {
            int res = td.heightmapResolution;
            float[,] heights = new float[res, res];

            for (int iz = 0; iz < res; iz++)
            {
                float wz = TerrainBaseXZ() + (iz / (float)(res - 1)) * TerrainSizeXZ;
                for (int ix = 0; ix < res; ix++)
                {
                    float wx = TerrainBaseXZ() + (ix / (float)(res - 1)) * TerrainSizeXZ;
                    float outsideDist = AOTShiganshinaWallUpgrader.DistanceOutsideMainWallAndBastion(wx, wz);

                    float worldY;
                    if (outsideDist > 2f)
                    {
                        float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2f, 82f, outsideDist));
                        float northBoost = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(120f, 340f, wz)) * 20f;
                        float ridge = (Mathf.PerlinNoise((wx + 470f) * 0.0062f, (wz + 120f) * 0.0062f) - 0.36f) * 86f;
                        ridge += (Mathf.PerlinNoise((wx - 80f) * 0.017f, (wz + 310f) * 0.017f) - 0.5f) * 18f;
                        ridge += Mathf.Abs(Mathf.PerlinNoise((wx + 190f) * 0.009f, (wz - 220f) * 0.009f) - 0.5f) * 28f;
                        // Subtle micro-ridge noise displacement strictly on outer natural hills (never inside Wall Maria).
                        if (outsideDist > 12f)
                        {
                            float microFade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(12f, 45f, outsideDist));
                            float micro = (Mathf.PerlinNoise((wx + 310f) * 0.042f, (wz - 140f) * 0.042f) - 0.5f) * 3.4f;
                            micro += (Mathf.PerlinNoise((wx - 220f) * 0.088f, (wz + 410f) * 0.088f) - 0.5f) * 1.1f;
                            ridge += micro * microFade;
                        }
                        worldY = Mathf.Max(0f, ridge + northBoost) * fade;
                    }
                    else
                    {
                        worldY = GetExactTierElevation(wx, wz, tiers);

                        // Sculpt all 8 ramps directly into the Terrain heightmap — NO separate mesh!
                        // Guarantees 100% identical shader, color, tiling & shadows with the surrounding ground.
                        worldY = ApplyTerrainRampSlopes(wx, wz, tiers, worldY);

                        // Recess slightly right underneath Great Civic Plaza on Kat 3 so plaza mesh sits cleanly on top
                        if (Mathf.Abs(wx) <= 60f && Mathf.Abs(wz) <= 56f)
                            worldY = Tier3Y - PlazaRecess;

                        // East Canal bed carve strictly on Kat 1 channel
                        worldY = ApplyOrganicEastCanalCarving(wx, wz, worldY);
                    }

                    heights[iz, ix] = Mathf.Clamp01((worldY - TerrainBaseY) / TerrainHeightMax);
                }
            }

            td.SetHeights(0, 0, heights);
        }

        private static float ApplyTerrainRampSlopes(float wx, float wz, TierPlateau[] tiers, float currentY)
        {
            Vector2 p = new Vector2(wx, wz);
            float bestWeight = 0f;
            float blendedY = currentY;

            for (int ti = 0; ti < tiers.Length; ti++)
            {
                RampDef[] ramps = tiers[ti].Ramps;
                for (int ri = 0; ri < ramps.Length; ri++)
                {
                    RampDef r = ramps[ri];
                    Vector2 outN = r.OutDir.normalized;
                    Vector2 side = new Vector2(-outN.y, outN.x);
                    Vector2 rel = p - r.TopEdgeCenter;
                    float along = Vector2.Dot(rel, outN);
                    float across = Mathf.Abs(Vector2.Dot(rel, side));

                    float halfW = r.Width * 0.5f;
                    const float sideFeather = 2.6f;
                    if (along < -1.5f || along > r.Length + 1.5f || across > halfW + sideFeather)
                        continue;

                    // Smooth S-curve along the ramp length (flat entry at top & bottom)
                    float t = Mathf.Clamp01(along / r.Length);
                    float eased = Mathf.Lerp(t, t * t * (3f - 2f * t), 0.55f);
                    float rampY = Mathf.Lerp(r.TopY, r.BottomY, eased);

                    // 1.0 across full walkable width, gently feathered into the flanking wall shoulders
                    float acrossW = (across <= halfW)
                        ? 1f
                        : 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(halfW, halfW + sideFeather, across));

                    // Smooth feather right past the top & bottom lips
                    float alongW = 1f;
                    if (along < 0f) alongW = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-1.5f, 0f, along));
                    else if (along > r.Length) alongW = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(r.Length, r.Length + 1.5f, along));

                    float w = acrossW * alongW;
                    if (w > bestWeight)
                    {
                        bestWeight = w;
                        blendedY = Mathf.Lerp(currentY, rampY, w);
                    }
                }
            }

            return blendedY;
        }

        private static float GetExactTierElevation(float x, float z, TierPlateau[] tiers)
        {
            for (int i = tiers.Length - 1; i >= 0; i--)
            {
                if (IsPointInPolygon(x, z, tiers[i].PolyCCW))
                    return tiers[i].TopY;
            }
            return Tier1Y;
        }

        private static float TerrainBaseXZ() => -TerrainSizeXZ * 0.5f;

        private static float ApplyOrganicEastCanalCarving(float wx, float wz, float currentY)
        {
            float canalLenMask = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CanalHalfLen - 16f, CanalHalfLen + 14f, Mathf.Abs(wz)));
            if (canalLenMask <= 0.001f) return currentY;

            float meander = (Mathf.PerlinNoise(wz * 0.025f, 4.7f) - 0.5f) * 2.0f;
            float localCenterX = CanalX + meander * 0.4f;
            float localHalfW = CanalWaterHalfW + 1.2f + (Mathf.PerlinNoise(wz * 0.045f, 11.3f) - 0.5f) * 1.2f;
            float dxCanal = Mathf.Abs(wx - localCenterX);
            float bankOuter = localHalfW + 9.5f;

            if (dxCanal >= bankOuter) return currentY;

            float t = Mathf.Clamp01(dxCanal / bankOuter);
            float carveProfile = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.28f, 1.0f, t));
            float targetBedY = -0.82f;
            for (int i = 0; i < SavakZs.Length; i++)
            {
                float dz = Mathf.Abs(wz - SavakZs[i]);
                if (dz < 14f) targetBedY -= 0.18f * Mathf.Pow(1f - dz / 14f, 2f);
            }
            return Mathf.Lerp(currentY, targetBedY, carveProfile * canalLenMask);
        }

        // ---------------------------------------------------------------------
        // Dense Organic Houses Placed Strictly on Dead-Flat Tiers
        // ---------------------------------------------------------------------

        private struct HouseSlot
        {
            public Vector3 Position;
            public float Yaw;
            public Vector3 Scale;
            public string Label;
            public int GroupId;
            public int MemberIndex;
        }

        private static List<HouseSlot> RebuildFlatTierHouseLayout(
            Scene scene,
            TierPlateau[] tiers,
            out int reusedCount,
            out int addedCount,
            out int totalCount)
        {
            reusedCount = 0;
            addedCount = 0;

            List<Transform> existingHouses = CollectAllHouseTransforms(scene);
            GameObject housePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HousePrefabPath);

            GameObject urbanRoot = FindByName(scene, UrbanRootName);
            if (urbanRoot == null)
            {
                urbanRoot = new GameObject(UrbanRootName);
                SceneManager.MoveGameObjectToScene(urbanRoot, scene);
                Undo.RegisterCreatedObjectUndo(urbanRoot, "Create Shiganshina Urban Layout");
            }

            List<HouseSlot> slots = GenerateTierAwareOrganicSlots(tiers);
            var placedSlots = new List<HouseSlot>(slots.Count);

            for (int i = 0; i < slots.Count; i++)
            {
                HouseSlot slot = slots[i];
                float snappedY = GetExactTierElevation(slot.Position.x, slot.Position.z, tiers);
                Vector3 finalPos = new Vector3(slot.Position.x, snappedY, slot.Position.z);

                Transform hTransform = null;
                if (i < existingHouses.Count)
                {
                    hTransform = existingHouses[i];
                    Undo.RecordObject(hTransform, "Relocate Shiganshina House");
                    Undo.RecordObject(hTransform.gameObject, "Activate Shiganshina House");
                    hTransform.gameObject.SetActive(true);
                    hTransform.SetParent(urbanRoot.transform, true);
                    reusedCount++;
                }
                else if (housePrefab != null)
                {
                    GameObject inst = PrefabUtility.InstantiatePrefab(housePrefab, scene) as GameObject;
                    if (inst != null)
                    {
                        Undo.RegisterCreatedObjectUndo(inst, "Add Shiganshina House");
                        inst.transform.SetParent(urbanRoot.transform, true);
                        hTransform = inst.transform;
                        addedCount++;
                    }
                }

                if (hTransform == null) continue;

                hTransform.position = finalPos;
                hTransform.rotation = Quaternion.Euler(0f, slot.Yaw, 0f);
                hTransform.localScale = slot.Scale;
                hTransform.name = $"{AOTShiganshinaEnvironmentUpgrader.ExistingHousePrefix} | {slot.Label}";

                slot.Position = finalPos;
                placedSlots.Add(slot);
            }

            for (int i = slots.Count; i < existingHouses.Count; i++)
            {
                if (existingHouses[i] != null)
                    Undo.DestroyObjectImmediate(existingHouses[i].gameObject);
            }

            totalCount = placedSlots.Count;
            return placedSlots;
        }

        private static List<HouseSlot> GenerateTierAwareOrganicSlots(TierPlateau[] tiers)
        {
            // Spacious, non-circular, non-grid Shiganshina district layout.
            // Zero houses packed end-to-end or in a ring around Wall Maria;
            // TryAddSlot enforces a strict >= 18.0m center-to-center spacing (>= ~6m clear gap everywhere).
            var placed = new List<HouseSlot>(280);
            int gid = 1;

            // 1. East Canal Waterfront (Kat 1): spaced quay row broken at the 4 savaks + relaxed back lanes
            PlaceStraightRow(placed, tiers, ref gid, "CanalE_Front", CanalX + 25.0f, -158f, 158f, 270f, 20.5f, true, 3, 16.0f, 8f);
            PlaceAngledLane(placed, tiers, ref gid, "CanalE_MidS",  new Vector2(CanalX + 54f, -132f), new Vector2(CanalX + 58f, -58f),  90f, 21.0f, 3, 15.0f, 41);
            PlaceAngledLane(placed, tiers, ref gid, "CanalE_MidC",  new Vector2(CanalX + 56f,  -30f), new Vector2(CanalX + 50f,  52f), 270f, 21.0f, 3, 16.0f, 57);
            PlaceAngledLane(placed, tiers, ref gid, "CanalE_MidN",  new Vector2(CanalX + 52f,   82f), new Vector2(CanalX + 56f, 156f), 270f, 21.0f, 3, 15.0f, 73);
            PlaceAngledLane(placed, tiers, ref gid, "CanalE_East",  new Vector2(CanalX + 78f,  -68f), new Vector2(CanalX + 76f, 118f), 270f, 22.0f, 2, 18.0f, 89);

            // 2. Kat 2 South Quarter: spacious fanned medieval lanes (NO outer circular ring!)
            PlaceAngledLane(placed, tiers, ref gid, "K2_South1", new Vector2(-116f, -124f), new Vector2(-48f, -142f),  16f, 20.5f, 3, 14.0f, 311);
            PlaceAngledLane(placed, tiers, ref gid, "K2_South2", new Vector2( -14f, -144f), new Vector2( 64f, -140f),   0f, 20.5f, 3, 14.0f, 329);
            PlaceAngledLane(placed, tiers, ref gid, "K2_South3", new Vector2(-124f,  -96f), new Vector2(-58f, -110f), 192f, 21.0f, 3, 14.5f, 347);
            PlaceAngledLane(placed, tiers, ref gid, "K2_South4", new Vector2( -12f, -112f), new Vector2( 66f, -108f), 182f, 20.5f, 3, 14.0f, 361);

            // 3. Kat 2 West Quarter: relaxed staggered asymmetric lanes
            PlaceAngledLane(placed, tiers, ref gid, "K2_West1", new Vector2(-160f, -46f), new Vector2(-156f,  86f),  90f, 21.0f, 3, 15.0f, 401);
            PlaceAngledLane(placed, tiers, ref gid, "K2_West2", new Vector2(-130f, -78f), new Vector2(-124f,  18f), 270f, 20.5f, 3, 14.0f, 419);
            PlaceAngledLane(placed, tiers, ref gid, "K2_West3", new Vector2(-132f,  48f), new Vector2(-138f, 134f),  86f, 20.5f, 3, 15.0f, 439);
            PlaceAngledLane(placed, tiers, ref gid, "K2_West4", new Vector2(-102f, -52f), new Vector2( -98f,  58f), 270f, 21.0f, 3, 15.0f, 457);

            // 4. Kat 2 North Quarter: spacious lanes leading toward North Gate & Ramp_T3_NE
            PlaceAngledLane(placed, tiers, ref gid, "K2_North1", new Vector2(-122f, 118f), new Vector2(-54f, 134f), 192f, 20.5f, 3, 14.5f, 521);
            PlaceAngledLane(placed, tiers, ref gid, "K2_North2", new Vector2( -32f, 142f), new Vector2( 58f, 138f), 180f, 20.5f, 3, 14.5f, 541);
            PlaceAngledLane(placed, tiers, ref gid, "K2_North3", new Vector2( -72f,  98f), new Vector2(  6f, 108f),   6f, 21.0f, 3, 15.0f, 563);
            PlaceAngledLane(placed, tiers, ref gid, "K2_North4", new Vector2(   8f, 114f), new Vector2( 66f, 110f),   0f, 21.0f, 2, 15.0f, 587);

            // 5. Kat 2 East Overlook (x: +84): sparse scenic homes overlooking the East Canal
            PlaceStraightRow(placed, tiers, ref gid, "K2_EastOverlook", 84.5f, -86f, 78f, 90f, 22.0f, false, 2, 16.0f, 8f);

            // 6. Sparse organic singles/pairs in remaining open pockets (NO ring, NO touching, NO grid!)
            for (int c = 0; c < 180; c++)
            {
                float h1 = Hash01(c * 43 + 17, 907);
                float h2 = Hash01(c * 61 + 29, 733);
                float h3 = Hash01(c * 23 + 11, 521);
                float h4 = Hash01(c * 19 + 37, 389);

                float px = Mathf.Lerp(-204f, 198f, h1);
                float pz = Mathf.Lerp(-192f, 186f, h2);
                Vector2 origin = new Vector2(px, pz);

                float headingDeg = Mathf.Round(h4 * 4f) * 90f + (h3 - 0.5f) * 28f;
                Vector2 stepDir = new Vector2(Mathf.Cos(headingDeg * Mathf.Deg2Rad), Mathf.Sin(headingDeg * Mathf.Deg2Rad));
                float yaw = Mathf.Atan2(-stepDir.y, stepDir.x) * Mathf.Rad2Deg;
                if (h3 > 0.6f) yaw += 180f;

                int clusterLen = (h4 > 0.55f) ? 2 : 1;
                int myGid = gid++;
                int addedHere = 0;
                for (int k = 0; k < clusterLen; k++)
                {
                    float hk1 = Hash01(myGid * 13 + k, 271);
                    float hk2 = Hash01(myGid * 17 + k, 419);
                    Vector2 hp = origin + stepDir * (k * 20.5f);
                    Vector3 sc = new Vector3(
                        Mathf.Lerp(0.94f, 1.05f, hk1),
                        Mathf.Lerp(0.92f, 1.38f, hk2),
                        Mathf.Lerp(0.92f, 1.04f, hk2));
                    if (TryAddSlot(placed, tiers, new Vector3(hp.x, 0f, hp.y), yaw, sc, $"Cluster_{myGid:000}_{addedHere + 1:00}", myGid, addedHere))
                        addedHere++;
                }
            }

            return placed;
        }

        private static void PlaceWallInnerArc(
            List<HouseSlot> placed,
            TierPlateau[] tiers,
            ref int nextGroupId,
            string tag,
            float rx,
            float rz,
            float startDeg,
            float endDeg,
            float targetInset,
            int blockMin,
            int blockMax,
            float gapMin,
            float gapMax,
            int seed)
        {
            float span = endDeg - startDeg;
            int samples = Mathf.Max(24, Mathf.RoundToInt(Mathf.Abs(span) * 1.4f));
            var pts = new List<(Vector2 pos, Vector2 inN)>(samples + 1);
            for (int i = 0; i <= samples; i++)
            {
                float t = i / (float)samples;
                float ang = (startDeg + span * t) * Mathf.Deg2Rad;
                float cos = Mathf.Cos(ang);
                float sin = Mathf.Sin(ang);
                float jitter = (Mathf.PerlinNoise(cos * 2.1f + seed * 0.13f, sin * 2.1f - seed * 0.09f) - 0.5f) * 4.5f;
                float lrx = rx - (targetInset - 18.0f) + jitter;
                float lrz = rz - (targetInset - 18.0f) + jitter;
                pts.Add((new Vector2(cos * lrx, sin * lrz), new Vector2(-cos / lrx, -sin / lrz).normalized));
            }

            var cum = new float[pts.Count];
            float totalLen = 0f;
            for (int i = 1; i < pts.Count; i++)
            {
                totalLen += Vector2.Distance(pts[i - 1].pos, pts[i].pos);
                cum[i] = totalLen;
            }

            float accum = Hash01(seed, 5) * 9f;
            int segIdx = 0;
            while (accum < totalLen - 10f)
            {
                segIdx++;
                int gid = nextGroupId++;
                float hBlock = Hash01(seed + segIdx * 29, 37);
                int count = blockMin + Mathf.FloorToInt(hBlock * (blockMax - blockMin + 0.99f));
                const float pitch = 9.0f;
                float blockLen = (count - 1) * pitch;

                Vector2 pStart = SamplePath(pts, cum, accum, out Vector2 nStart);
                Vector2 pEnd = SamplePath(pts, cum, Mathf.Min(totalLen, accum + blockLen), out Vector2 nEnd);
                Vector2 chordDir = pEnd - pStart;
                if (chordDir.sqrMagnitude < 1f) { accum += 10f; continue; }
                chordDir.Normalize();

                Vector2 faceN = (nStart + nEnd).normalized;
                float chordYaw = Mathf.Atan2(faceN.x, faceN.y) * Mathf.Rad2Deg;
                Vector2 chordRight = new Vector2(Mathf.Cos(chordYaw * Mathf.Deg2Rad), -Mathf.Sin(chordYaw * Mathf.Deg2Rad));
                if (Vector2.Dot(chordRight, chordDir) < 0f) chordRight = -chordRight;

                for (int k = 0; k < count; k++)
                {
                    float h1 = Hash01(seed + gid * 13, k * 7);
                    float h2 = Hash01(seed + k * 23, gid * 11);
                    Vector2 hp = pStart + chordRight * (k * pitch);
                    Vector3 sc = new Vector3(Mathf.Lerp(0.95f, 1.05f, h1), Mathf.Lerp(0.92f, 1.40f, h2), Mathf.Lerp(0.92f, 1.04f, h2));
                    TryAddSlot(placed, tiers, new Vector3(hp.x, 0f, hp.y), chordYaw, sc, $"{tag}_{segIdx:00}_{k + 1:00}", gid, k);
                }

                accum += blockLen + Mathf.Lerp(gapMin, gapMax, Hash01(seed + segIdx * 41, segIdx));
            }
        }

        private static void PlaceAngledLane(
            List<HouseSlot> placed,
            TierPlateau[] tiers,
            ref int nextGroupId,
            string tag,
            Vector2 start,
            Vector2 end,
            float facingYaw,
            float pitch,
            int breakEvery,
            float breakGap,
            int seed)
        {
            Vector2 delta = end - start;
            float totalLen = delta.magnitude;
            if (totalLen < 2f) return;
            Vector2 dir = delta / totalLen;
            Vector2 perp = new Vector2(-dir.y, dir.x);

            float d = 0f;
            int cnt = 0, seg = 1, m = 0, gid = nextGroupId++;
            while (d <= totalLen)
            {
                float h1 = Hash01(seed + gid * 19 + m * 7, Mathf.RoundToInt(d));
                float h2 = Hash01(seed + gid * 29 + m * 11, seg);
                float sideJitter = (h1 - 0.5f) * 1.1f;
                Vector2 hp = start + dir * d + perp * sideJitter;
                float yawJitter = (h2 - 0.5f) * 7.5f;
                Vector3 sc = new Vector3(
                    Mathf.Lerp(0.94f, 1.06f, h1),
                    Mathf.Lerp(0.90f, 1.44f, h2),
                    Mathf.Lerp(0.92f, 1.04f, h2));

                if (TryAddSlot(placed, tiers, new Vector3(hp.x, 0f, hp.y), facingYaw + yawJitter, sc, $"{tag}_{seg:00}_{m + 1:00}", gid, m))
                {
                    m++;
                    cnt++;
                }

                if (cnt >= breakEvery)
                {
                    d += pitch + Mathf.Lerp(breakGap * 0.75f, breakGap * 1.25f, h2);
                    gid = nextGroupId++;
                    seg++;
                    m = 0;
                    cnt = 0;
                }
                else
                {
                    d += pitch;
                }
            }
        }

        private static Vector2 SamplePath(List<(Vector2 pos, Vector2 inN)> pts, float[] cum, float d, out Vector2 normal)
        {
            if (d <= 0f) { normal = pts[0].inN; return pts[0].pos; }
            int last = pts.Count - 1;
            if (d >= cum[last]) { normal = pts[last].inN; return pts[last].pos; }
            for (int i = 1; i < pts.Count; i++)
            {
                if (cum[i] >= d)
                {
                    float t = (d - cum[i - 1]) / Mathf.Max(0.0001f, cum[i] - cum[i - 1]);
                    normal = Vector2.Lerp(pts[i - 1].inN, pts[i].inN, t).normalized;
                    return Vector2.Lerp(pts[i - 1].pos, pts[i].pos, t);
                }
            }
            normal = pts[last].inN;
            return pts[last].pos;
        }

        private static void PlaceStraightRow(
            List<HouseSlot> placed,
            TierPlateau[] tiers,
            ref int nextGroupId,
            string tag,
            float x,
            float zStart,
            float zEnd,
            float facingYaw,
            float pitch,
            bool skipSavaks,
            int breakEvery,
            float breakGap,
            float yawJitterAmp)
        {
            int cnt = 0, gid = nextGroupId++, seg = 1, m = 0;
            for (float z = zStart; z <= zEnd; )
            {
                if (skipSavaks && IsNearSavakBridge(z, 12.5f))
                {
                    if (cnt > 0) { gid = nextGroupId++; seg++; m = 0; cnt = 0; }
                    z += 4.0f;
                    continue;
                }
                float h1 = Hash01(gid * 31 + m * 7, Mathf.RoundToInt(z));
                float h2 = Hash01(gid * 17 + m * 13, Mathf.RoundToInt(x));
                float yaw = facingYaw + (h1 - 0.5f) * yawJitterAmp;
                Vector3 sc = new Vector3(Mathf.Lerp(0.95f, 1.05f, h1), Mathf.Lerp(0.90f, 1.44f, h2), Mathf.Lerp(0.92f, 1.04f, h2));
                if (TryAddSlot(placed, tiers, new Vector3(x, 0f, z), yaw, sc, $"{tag}_{seg:00}_{m + 1:00}", gid, m))
                {
                    m++; cnt++;
                }
                if (cnt >= breakEvery)
                {
                    z += pitch + breakGap;
                    gid = nextGroupId++; seg++; m = 0; cnt = 0;
                }
                else z += pitch;
            }
        }

        private static bool TryAddSlot(
            List<HouseSlot> placed,
            TierPlateau[] tiers,
            Vector3 pos,
            float yaw,
            Vector3 scale,
            string label,
            int groupId,
            int memberIndex)
        {
            float x = pos.x;
            float z = pos.z;

            if (!AOTShiganshinaWallUpgrader.IsInsideDistrict(x, z, HouseWallMargin)) return false;
            if (IsInsideCanalExclusion(x, z)) return false;
            if (IsInsidePlazaExclusion(x, z)) return false;
            if (IsSouthGateApproach(x, z)) return false;
            if (IsNorthGateApproach(x, z)) return false;
            if (IsTooCloseToTierWallOrRamp(x, z, tiers, WallEdgeSetback)) return false;

            for (int i = 0; i < placed.Count; i++)
            {
                HouseSlot o = placed[i];
                float dx = x - o.Position.x;
                float dz = z - o.Position.z;
                // Strict non-touching clearance (House.prefab max diagonal ~11.8m => always >=6m clear grass gap!)
                const float minDist = 18.0f;
                if (dx * dx + dz * dz < minDist * minDist)
                    return false;
            }

            placed.Add(new HouseSlot
            {
                Position = pos,
                Yaw = yaw,
                Scale = scale,
                Label = label,
                GroupId = groupId,
                MemberIndex = memberIndex
            });
            return true;
        }

        private static bool IsTooCloseToTierWallOrRamp(float x, float z, TierPlateau[] tiers, float margin)
        {
            Vector2 p = new Vector2(x, z);
            foreach (TierPlateau tp in tiers)
            {
                Vector2[] poly = tp.PolyCCW;
                for (int i = 0; i < poly.Length; i++)
                {
                    if (DistanceToSegment(p, poly[i], poly[(i + 1) % poly.Length]) < margin)
                        return true;
                }
                foreach (RampDef r in tp.Ramps)
                {
                    Vector2 outN = r.OutDir.normalized;
                    Vector2 side = new Vector2(-outN.y, outN.x);
                    Vector2 rel = p - r.TopEdgeCenter;
                    float along = Vector2.Dot(rel, outN);
                    float across = Mathf.Abs(Vector2.Dot(rel, side));
                    if (along >= -margin && along <= r.Length + margin && across <= r.Width * 0.5f + margin)
                        return true;
                }
            }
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

        private static bool IsPointInPolygon(float x, float z, Vector2[] poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                bool intersect = ((poly[i].y > z) != (poly[j].y > z)) &&
                                 (x < (poly[j].x - poly[i].x) * (z - poly[i].y) / (poly[j].y - poly[i].y + 0.00001f) + poly[i].x);
                if (intersect) inside = !inside;
            }
            return inside;
        }

        // ---------------------------------------------------------------------
        // Remove Added Interior Trees Inside Wall Maria (Preserve Outer Pines!)
        // ---------------------------------------------------------------------

        private static int RemoveInteriorAddedTrees(Scene scene)
        {
            int removed = 0;

            // 1. Remove the added Courtyard_And_Perimeter_Trees container inside Wall Maria
            GameObject urbanRoot = FindByName(scene, UrbanRootName);
            Transform oldTrees = urbanRoot != null ? urbanRoot.transform.Find(TreesRootName) : null;
            if (oldTrees == null)
            {
                GameObject strayRoot = FindByName(scene, TreesRootName);
                if (strayRoot != null) oldTrees = strayRoot.transform;
            }
            if (oldTrees != null)
            {
                removed += oldTrees.childCount;
                Undo.DestroyObjectImmediate(oldTrees.gameObject);
            }

            // 2. Remove any stray added EA03_Nature_Tree_* strictly inside Wall Maria
            //    (NEVER touches 'Outer Pine Groves and Hill Trees' or exterior hills!)
            var toDelete = new List<GameObject>();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t == null || !t.name.StartsWith("EA03_Nature_Tree_")) continue;
                    if (IsDescendantOf(t, OuterTreesRootName)) continue;

                    Vector3 p = t.position;
                    if (AOTShiganshinaWallUpgrader.IsInsideDistrict(p.x, p.z, 0f))
                        toDelete.Add(t.gameObject);
                }
            }

            foreach (GameObject go in toDelete)
            {
                if (go == null) continue;
                Undo.DestroyObjectImmediate(go);
                removed++;
            }

            return removed;
        }

        private static bool IsDescendantOf(Transform t, string ancestorName)
        {
            Transform cur = t;
            while (cur != null)
            {
                if (cur.name == ancestorName) return true;
                cur = cur.parent;
            }
            return false;
        }

        [MenuItem("AOT/Shiganshina Terrain/5. Remove Green Courtyards")]
        public static void RemoveGreenCourtyardsMenu()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid()) return;
            int removed = RemoveGreenCourtyards(scene);
            if (removed > 0) EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[AOT Shiganshina] Removed {removed} 'Green Courtyard' object(s).");
        }

        [MenuItem("AOT/Shiganshina Terrain/6. Fix Floating & Interior Pine Trees")]
        public static void FixPineTreesMenu()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid()) return;
            GameObject terrainGo = FindByName(scene, TerrainObjectName);
            Terrain terrain = terrainGo != null ? terrainGo.GetComponent<Terrain>() : null;
            FixFloatingAndInteriorPineTrees(scene, terrain, out int removedPines, out int groundedPines);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[AOT Shiganshina] Pine trees fixed: removed={removedPines} (inside wall / thinned), grounded={groundedPines}.");
        }

        private static void FixFloatingAndInteriorPineTrees(Scene scene, Terrain terrain, out int removedCount, out int groundedCount)
        {
            removedCount = 0;
            groundedCount = 0;

            GameObject outerRoot = FindByName(scene, OuterTreesRootName);
            if (outerRoot == null) return;

            var toDelete = new List<GameObject>();
            float baseY = terrain != null ? terrain.transform.position.y : TerrainBaseY;

            for (int i = 0; i < outerRoot.transform.childCount; i++)
            {
                Transform t = outerRoot.transform.GetChild(i);
                if (t == null) continue;
                Vector3 p = t.position;

                // 1. Delete any pine that ended up inside Wall Maria or clipping through the wall band
                if (AOTShiganshinaWallUpgrader.IsInsideDistrict(p.x, p.z, -8f))
                {
                    toDelete.Add(t.gameObject);
                    continue;
                }

                // 2. Thin out outer pines so there are fewer, cleaner groves (~50% kept deterministically)
                if (Hash01(i * 31 + 7, Mathf.RoundToInt(p.x + p.z)) < 0.50f)
                {
                    toDelete.Add(t.gameObject);
                    continue;
                }

                // 3. Snap remaining exterior pines firmly onto the Terrain surface (zero floating trees!)
                if (terrain != null)
                {
                    float groundY = terrain.SampleHeight(new Vector3(p.x, 0f, p.z)) + baseY;
                    if (Mathf.Abs(p.y - (groundY - 0.15f)) > 0.05f)
                    {
                        Undo.RecordObject(t, "Ground Pine Tree on Terrain");
                        t.position = new Vector3(p.x, groundY - 0.15f, p.z);
                        groundedCount++;
                    }
                }
            }

            foreach (GameObject go in toDelete)
            {
                if (go == null) continue;
                Undo.DestroyObjectImmediate(go);
                removedCount++;
            }
        }

        [MenuItem("AOT/Shiganshina Terrain/7. Apply Real Textures to Savaks")]
        public static void ApplyTexturedSavakMaterialsMenu()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid()) return;
            bool ok = ApplyTexturedSavakMaterials(scene);
            if (ok) EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log(ok
                ? "[AOT Shiganshina] Applied Limestone / Weathered_Cobble / Terracotta_Roof textures to 'Shiganshina_Canal_Savak_Structures'."
                : "[AOT Shiganshina] 'Shiganshina_Canal_Savak_Structures' or materials not found.");
        }

        private static bool ApplyTexturedSavakMaterials(Scene scene)
        {
            GameObject savakGo = FindByName(scene, "Shiganshina_Canal_Savak_Structures");
            if (savakGo == null) return false;
            MeshRenderer mr = savakGo.GetComponent<MeshRenderer>();
            if (mr == null) return false;

            Material stoneMat = AssetDatabase.LoadAssetAtPath<Material>(CopingMatPath); // Limestone.mat
            Material darkMat = AssetDatabase.LoadAssetAtPath<Material>(WallMatPath);    // Weathered_Cobble.mat
            Material roofMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Shiganshina/Materials/Terracotta_Roof.mat");
            if (stoneMat == null || darkMat == null || roofMat == null) return false;

            Undo.RecordObject(mr, "Apply Real Textures to Savaks");
            mr.sharedMaterials = new[] { stoneMat, darkMat, roofMat };
            EditorUtility.SetDirty(mr);
            return true;
        }

        [MenuItem("AOT/Shiganshina Terrain/8. Apply URP Visual Quality Pass")]
        public static void ApplyURPVisualQualityPassMenu()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid()) return;

            int updated = 0;

            // 1. Upgrade East Canal water material to AOT/Canal Water (no rebuild needed).
            Shader canalShader = Shader.Find("AOT/Canal Water");
            if (canalShader != null)
            {
                const string waterMatPath = "Assets/Shiganshina/Materials/Canal_Water_URP.mat";
                Material waterMat = AssetDatabase.LoadAssetAtPath<Material>(waterMatPath);
                if (waterMat == null)
                {
                    waterMat = new Material(canalShader) { name = "Canal_Water_URP" };
                    AssetDatabase.CreateAsset(waterMat, waterMatPath);
                }
                else
                {
                    waterMat.shader = canalShader;
                }
                waterMat.SetColor("_ShallowColor", new Color(0.28f, 0.52f, 0.51f, 0.72f));
                waterMat.SetColor("_DeepColor", new Color(0.11f, 0.25f, 0.30f, 0.94f));
                waterMat.SetColor("_FoamColor", new Color(0.88f, 0.93f, 0.92f, 0.62f));
                waterMat.SetFloat("_DepthRange", 2.6f);
                waterMat.SetFloat("_FoamWidth", 0.42f);
                waterMat.SetFloat("_WaveScale", 0.32f);
                waterMat.SetFloat("_WaveSpeed", 0.45f);
                waterMat.SetFloat("_WaveStrength", 0.28f);
                waterMat.SetFloat("_Refraction", 0.014f);
                waterMat.SetFloat("_Smoothness", 0.88f);
                waterMat.SetFloat("_SpecIntensity", 0.75f);
                waterMat.SetColor("_SkyTint", new Color(0.64f, 0.78f, 0.88f, 1.0f));
                waterMat.SetVector("_FlowDir", new Vector4(0f, 1f, 0f, 0f));
                waterMat.enableInstancing = true;
                EditorUtility.SetDirty(waterMat);

                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    foreach (MeshRenderer mr in root.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        if (mr == null) continue;
                        string n = mr.gameObject.name.ToLowerInvariant();
                        bool isCanalWater = n.Contains("canal") && n.Contains("water");
                        bool hasOldCanalMat = mr.sharedMaterial != null && mr.sharedMaterial.name.Contains("Canal_Water");
                        if (isCanalWater || hasOldCanalMat)
                        {
                            Undo.RecordObject(mr, "Upgrade Canal Water Shader");
                            mr.sharedMaterial = waterMat;
                            EditorUtility.SetDirty(mr);
                            updated++;
                        }
                    }
                }
            }

            // 2. Clean up old floating light shafts and keep only ultra-light drifting dust motes.
            GameObject existingAtmo = FindByName(scene, "Shiganshina_URP_Atmosphere");
            if (existingAtmo != null)
                Undo.DestroyObjectImmediate(existingAtmo);

            GameObject atmoRoot = new GameObject("Shiganshina_URP_Atmosphere");
            Undo.RegisterCreatedObjectUndo(atmoRoot, "Create URP Atmosphere");

            // Ultra-light sunlit dust particles hovering lazily over the civic plaza.
            GameObject dustGo = new GameObject("URP_Plaza_Dust");
            dustGo.transform.SetParent(atmoRoot.transform, false);
            dustGo.transform.position = new Vector3(0f, 14f, 0f);
            ParticleSystem ps = dustGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.maxParticles = 45;
            main.startLifetime = new ParticleSystem.MinMaxCurve(7f, 13f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.7f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.42f);
            main.startColor = new Color(1.0f, 0.94f, 0.80f, 0.24f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;
            emission.rateOverTime = 4.5f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(110f, 18f, 110f);
            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.94f, 0.8f), 0f), new GradientColorKey(new Color(1f, 0.94f, 0.8f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.26f, 0.25f), new GradientAlphaKey(0.26f, 0.75f), new GradientAlphaKey(0f, 1f) }
            );
            colLife.color = grad;
            var psr = dustGo.GetComponent<ParticleSystemRenderer>();
            Shader pShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (pShader != null)
            {
                const string dustMatPath = "Assets/Shiganshina/Materials/Plaza_Dust_URP.mat";
                Material dustMat = AssetDatabase.LoadAssetAtPath<Material>(dustMatPath);
                if (dustMat == null)
                {
                    dustMat = new Material(pShader) { name = "Plaza_Dust_URP" };
                    AssetDatabase.CreateAsset(dustMat, dustMatPath);
                }
                if (dustMat.HasProperty("_BaseColor"))
                    dustMat.SetColor("_BaseColor", new Color(1f, 0.95f, 0.82f, 0.28f));
                dustMat.SetFloat("_Surface", 1f);
                dustMat.renderQueue = 3000;
                EditorUtility.SetDirty(dustMat);
                psr.sharedMaterial = dustMat;
            }
            psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            psr.receiveShadows = false;
            updated++;

            updated += EnsureCanalColliders(scene);

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[AOT Shiganshina] URP Visual Quality Pass applied ({updated} items updated/created).");
        }

        [MenuItem("AOT/Shiganshina Terrain/9. Fix Canal & Riverside Colliders")]
        public static void FixCanalAndRiversideCollidersMenu()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid()) return;
            int added = EnsureCanalColliders(scene);
            if (added > 0) EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[AOT Shiganshina] Added {added} missing collider(s) on canal masonry & riverside props.");
        }

        [MenuItem("AOT/Shiganshina Terrain/10. Fix Commandery Roof & Gable Colliders")]
        public static void FixCommanderyGableCollidersMenu()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid()) return;

            GameObject building = FindByName(scene, "Great Commandery and Spired Bell Tower");
            if (building == null)
            {
                Debug.LogWarning("[AOT Shiganshina] 'Great Commandery and Spired Bell Tower' not found in active scene.");
                return;
            }

            // Remove old stepped gable colliders, oversized Climbable Roof boxes, and any prior cone floor/support/collider objects.
            var oldColliders = new List<GameObject>();
            foreach (Transform child in building.GetComponentsInChildren<Transform>(true))
            {
                if (child == building.transform) continue;
                if (child.name.StartsWith("Commandery Gable ") ||
                    child.name.StartsWith("Commandery Climbable Roof") ||
                    child.name.StartsWith("Commandery Cone Floor ") ||
                    child.name.StartsWith("Commandery Spire Support ") ||
                    child.name.StartsWith("Commandery Cone Collider "))
                    oldColliders.Add(child.gameObject);
            }
            foreach (GameObject old in oldColliders)
                Undo.DestroyObjectImmediate(old);

            // Rebuild Commandery mesh in place so corner pyramid roofs & spire tips have zero gaps from below.
            MeshFilter mf = building.GetComponent<MeshFilter>();
            if (mf != null)
            {
                Mesh rebuilt = ShiganshinaSceneBuilder.CreateLandmarkMesh();
                rebuilt.name = "Central_Commandery";
                Undo.RecordObject(mf, "Update Commandery Sealed Mesh");
                mf.sharedMesh = null;
                mf.sharedMesh = rebuilt;
                EditorUtility.SetDirty(mf);

                MeshCollider mc = building.GetComponent<MeshCollider>();
                if (mc == null) mc = Undo.AddComponent<MeshCollider>(building);
                Undo.RecordObject(mc, "Assign Commandery Exact MeshCollider");
                mc.sharedMesh = null;
                mc.sharedMesh = rebuilt;
                mc.convex = false;
                EditorUtility.SetDirty(mc);
            }

            // Add separate solid stone floor slabs slightly wider than the parapets (12.5m) so the roof base
            // is visibly closed from straight below, plus solid spire cores so the top tips never look detached.
            Material cobbleMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Shiganshina/Materials/Weathered_Cobble.mat");
            Vector3[] cornerPositions = {
                new Vector3(-22f, 41.8f, -17f),
                new Vector3(-22f, 41.8f,  17f),
                new Vector3( 22f, 41.8f, -17f),
                new Vector3( 22f, 41.8f,  17f),
                new Vector3(  0f, 56.0f,   5f)
            };
            Vector3[] cornerScales = {
                new Vector3(10.6f, 1.2f, 10.6f),
                new Vector3(10.6f, 1.2f, 10.6f),
                new Vector3(10.6f, 1.2f, 10.6f),
                new Vector3(10.6f, 1.2f, 10.6f),
                new Vector3(8.8f, 1.2f, 8.8f)
            };
            for (int i = 0; i < cornerPositions.Length; i++)
            {
                GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.name = $"Commandery Cone Floor {i + 1}";
                floor.transform.SetParent(building.transform, false);
                floor.transform.localPosition = cornerPositions[i];
                floor.transform.localScale = cornerScales[i];
                if (cobbleMat != null)
                {
                    MeshRenderer floorRenderer = floor.GetComponent<MeshRenderer>();
                    if (floorRenderer != null)
                        floorRenderer.sharedMaterial = cobbleMat;
                }
                Undo.RegisterCreatedObjectUndo(floor, "Create Commandery Cone Floor");

                // Save a persistent convex cone MeshCollider asset under Assets/Shiganshina/Meshes/
                // so Unity never drops it on Play mode or scene reload.
                GameObject coneColObj = new GameObject($"Commandery Cone Collider {i + 1}");
                coneColObj.transform.SetParent(building.transform, false);
                coneColObj.transform.localPosition = new Vector3(
                    cornerPositions[i].x,
                    i < 4 ? 41.2f : 55.6f,
                    cornerPositions[i].z);
                float colRadius = i < 4 ? 5.6f : 4.35f;
                float colHeight = i < 4 ? 12.6f : 14.5f;
                int colSides = i < 4 ? 12 : 14;
                string colAssetPath = $"Assets/Shiganshina/Meshes/Commandery_SolidCone_{i + 1}.asset";
                Mesh colMesh = CreateSolidConeMesh(colRadius, colHeight, colSides);
                colMesh.name = $"Commandery_SolidCone_{i + 1}";
                Mesh existingCol = AssetDatabase.LoadAssetAtPath<Mesh>(colAssetPath);
                if (existingCol != null)
                {
                    EditorUtility.CopySerialized(colMesh, existingCol);
                    existingCol.name = colMesh.name;
                    EditorUtility.SetDirty(existingCol);
                    UnityEngine.Object.DestroyImmediate(colMesh);
                    colMesh = existingCol;
                }
                else
                {
                    AssetDatabase.CreateAsset(colMesh, colAssetPath);
                }
                MeshCollider coneMc = coneColObj.AddComponent<MeshCollider>();
                coneMc.sharedMesh = colMesh;
                coneMc.convex = true;
                Undo.RegisterCreatedObjectUndo(coneColObj, "Create Commandery Solid Cone Collider");

                if (i < 4)
                {
                    GameObject core = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    core.name = $"Commandery Spire Support {i + 1}";
                    core.transform.SetParent(building.transform, false);
                    core.transform.localPosition = new Vector3(cornerPositions[i].x, 47.6f, cornerPositions[i].z);
                    core.transform.localScale = new Vector3(1.0f, 12.2f, 1.0f);
                    if (cobbleMat != null)
                    {
                        MeshRenderer coreRenderer = core.GetComponent<MeshRenderer>();
                        if (coreRenderer != null)
                            coreRenderer.sharedMaterial = cobbleMat;
                    }
                    Undo.RegisterCreatedObjectUndo(core, "Create Commandery Spire Support");
                }
            }

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[AOT Shiganshina] Removed {oldColliders.Count} old collider/floor object(s), rebuilt fitted cones (corner r=5.6m, h=12.6m; center r=4.35m, h=14.5m), saved 5 persistent solid convex cone colliders + 5 floors + 4 spire supports.");
        }

        private static Mesh CreateSolidConeMesh(float radius, float height, int sides)
        {
            var verts = new Vector3[sides + 2];
            verts[0] = Vector3.zero;
            verts[1] = Vector3.up * height;
            for (int i = 0; i < sides; i++)
            {
                float a = Mathf.PI * 2f * i / sides;
                verts[i + 2] = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
            }
            var tris = new int[sides * 6];
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                int v0 = i + 2;
                int v1 = next + 2;
                // Side face
                tris[i * 6 + 0] = v0;
                tris[i * 6 + 1] = 1;
                tris[i * 6 + 2] = v1;
                // Bottom cap
                tris[i * 6 + 3] = 0;
                tris[i * 6 + 4] = v0;
                tris[i * 6 + 5] = v1;
            }
            var m = new Mesh();
            m.vertices = verts;
            m.triangles = tris;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static int EnsureCanalColliders(Scene scene)
        {
            int added = 0;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf == null || mf.sharedMesh == null) continue;
                    GameObject go = mf.gameObject;
                    if (go.GetComponent<Collider>() != null) continue;

                    string name = go.name;
                    string lower = name.ToLowerInvariant();
                    // Skip water surface, light shafts, and particle helpers.
                    if (lower.Contains("water") || lower.Contains("shaft") || lower.Contains("sunbeam") || lower.Contains("dust"))
                        continue;

                    bool isCanalMasonry = lower.Contains("canal_masonry") || (lower.Contains("canal") && lower.Contains("masonry"));
                    bool isSavak = lower.Contains("savak_structures");
                    bool isRiversideProp = lower.Contains("barrel") || lower.Contains("crate") || lower.Contains("bench")
                        || lower.Contains("lantern") || lower.Contains("cart") || lower.Contains("stall") || lower.Contains("planter");

                    if (isCanalMasonry || isSavak)
                    {
                        MeshCollider mc = Undo.AddComponent<MeshCollider>(go);
                        mc.sharedMesh = mf.sharedMesh;
                        EditorUtility.SetDirty(go);
                        added++;
                    }
                    else if (isRiversideProp)
                    {
                        Undo.AddComponent<BoxCollider>(go);
                        EditorUtility.SetDirty(go);
                        added++;
                    }
                }
            }
            return added;
        }

        private static int RemoveGreenCourtyards(Scene scene)
        {
            var toDelete = new List<GameObject>();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t != null && t.name == "Green Courtyard")
                        toDelete.Add(t.gameObject);
                }
            }

            int removed = 0;
            foreach (GameObject go in toDelete)
            {
                if (go == null) continue;
                Undo.DestroyObjectImmediate(go);
                removed++;
            }
            return removed;
        }

        private static bool IsNearSavakBridge(float z, float halfClear)
        {
            for (int i = 0; i < SavakZs.Length; i++)
                if (Mathf.Abs(z - SavakZs[i]) < halfClear) return true;
            return false;
        }

        private static bool IsInsideCanalExclusion(float x, float z)
        {
            float halfBand = CanalWaterHalfW + CanalQuayWidth + 7.2f;
            return x >= CanalX - halfBand && x <= CanalX + halfBand && Mathf.Abs(z) <= CanalHalfLen + 8f;
        }

        private static bool IsInsidePlazaExclusion(float x, float z)
        {
            return Mathf.Abs(x) <= PlazaHalfX && Mathf.Abs(z) <= PlazaHalfZ;
        }

        private static bool IsSouthGateApproach(float x, float z)
        {
            return Mathf.Abs(x) <= 18f && z <= -184f;
        }

        private static bool IsNorthGateApproach(float x, float z)
        {
            return Mathf.Abs(x) <= 18f && z >= 184f;
        }

        private static List<Transform> CollectAllHouseTransforms(Scene scene)
        {
            var houses = new List<Transform>(820);
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (!t.name.StartsWith(AOTShiganshinaEnvironmentUpgrader.ExistingHousePrefix) &&
                        !t.name.StartsWith(AOTShiganshinaEnvironmentUpgrader.GeneratedHousePrefix) &&
                        t.name != "House")
                        continue;

                    if (t.parent != null &&
                        (t.parent.name.StartsWith(AOTShiganshinaEnvironmentUpgrader.ExistingHousePrefix) ||
                         t.parent.name.StartsWith(AOTShiganshinaEnvironmentUpgrader.GeneratedHousePrefix) ||
                         t.parent.name == "House"))
                        continue;

                    houses.Add(t);
                }
            }
            return houses;
        }

        // ---------------------------------------------------------------------
        // Vibrant Natural Shiganshina Grass Splatmap (Seamless Around Ramps!)
        // ---------------------------------------------------------------------

        private static void BuildAlphamap(TerrainData td, TierPlateau[] tiers, List<HouseSlot> placedSlots)
        {
            int res = td.alphamapResolution;
            float[,,] alpha = new float[res, res, LayerCount];

            const int gridRes = 128;
            float[,] houseDensity = new float[gridRes, gridRes];
            for (int i = 0; i < placedSlots.Count; i++)
            {
                Vector3 hp = placedSlots[i].Position;
                int gx = Mathf.Clamp(Mathf.RoundToInt(((hp.x + TerrainSizeXZ * 0.5f) / TerrainSizeXZ) * (gridRes - 1)), 0, gridRes - 1);
                int gz = Mathf.Clamp(Mathf.RoundToInt(((hp.z + TerrainSizeXZ * 0.5f) / TerrainSizeXZ) * (gridRes - 1)), 0, gridRes - 1);
                for (int oz = -1; oz <= 1; oz++)
                {
                    int zz = gz + oz;
                    if (zz < 0 || zz >= gridRes) continue;
                    for (int ox = -1; ox <= 1; ox++)
                    {
                        int xx = gx + ox;
                        if (xx < 0 || xx >= gridRes) continue;
                        float w = Mathf.Clamp01(1f - Mathf.Sqrt(ox * ox + oz * oz) / 1.4f);
                        if (w > houseDensity[zz, xx]) houseDensity[zz, xx] = w;
                    }
                }
            }

            for (int iz = 0; iz < res; iz++)
            {
                float nz = iz / (float)(res - 1);
                float wz = TerrainBaseXZ() + nz * TerrainSizeXZ;
                int gz = Mathf.Clamp(Mathf.RoundToInt(nz * (gridRes - 1)), 0, gridRes - 1);

                for (int ix = 0; ix < res; ix++)
                {
                    float nx = ix / (float)(res - 1);
                    float wx = TerrainBaseXZ() + nx * TerrainSizeXZ;
                    int gx = Mathf.Clamp(Mathf.RoundToInt(nx * (gridRes - 1)), 0, gridRes - 1);

                    float h = td.GetInterpolatedHeight(nx, nz) + TerrainBaseY;
                    float steepness = td.GetSteepness(nx, nz);

                    float nMacro = Mathf.PerlinNoise((wx + 310f) * 0.019f, (wz + 190f) * 0.019f);
                    float nFine = Mathf.PerlinNoise((wx - 140f) * 0.072f, (wz + 270f) * 0.072f);
                    float hDens = houseDensity[gz, gx];

                    float wMeadow = 0f, wForest = 0f, wSoil = 0f, wRock = 0f, wGravel = 0f, wOuter = 0f, wStone = 0f;

                    float sDist = AOTShiganshinaWallUpgrader.SignedDistanceToDistrictEdge(wx, wz);
                    if (sDist <= 2f)
                    {
                        // Literally 100% the exact same Terrain Layer (Layer_DarkMeadowGrass) as the ramps!
                        // Zero wForest/wSoil tint drift across flat ground inside Wall Maria.
                        wMeadow = 1.0f;
                        wForest = 0f;
                        wSoil = 0f;
                        wRock = Mathf.SmoothStep(26f, 46f, steepness) * 1.15f;

                        float dxCanal = Mathf.Abs(wx - CanalX);
                        if (Mathf.Abs(wz) <= CanalHalfLen + 12f && dxCanal < CanalWaterHalfW + 12f)
                        {
                            float bankT = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CanalWaterHalfW + 0.5f, CanalWaterHalfW + 12f, dxCanal));
                            wGravel = Mathf.Max(wGravel, bankT * 1.15f);
                            if (h < -0.25f) wRock = Mathf.Max(wRock, 0.95f);
                        }
                    }
                    else
                    {
                        wOuter = 0.82f + (nMacro - 0.5f) * 0.18f;
                        wForest = Mathf.SmoothStep(0.34f, 0.72f, nFine) * 0.28f;
                        wRock = Mathf.SmoothStep(14f, 28f, steepness) * 1.35f;
                    }

                    float sum = wMeadow + wForest + wSoil + wRock + wGravel + wOuter + wStone;
                    if (sum < 0.0001f) { wMeadow = 1f; sum = 1f; }

                    alpha[iz, ix, 0] = wMeadow / sum;
                    alpha[iz, ix, 1] = wForest / sum;
                    alpha[iz, ix, 2] = wSoil / sum;
                    alpha[iz, ix, 3] = wRock / sum;
                    alpha[iz, ix, 4] = wGravel / sum;
                    alpha[iz, ix, 5] = wOuter / sum;
                    alpha[iz, ix, 6] = wStone / sum;
                }
            }

            td.SetAlphamaps(0, 0, alpha);
        }

        // ---------------------------------------------------------------------
        // Baked Natural Olive-Meadow Matte PBR TerrainLayers & Matching Ramp Material
        // (Anchored to the original mesh ground Meadow_Grass.mat: 0.39, 0.43, 0.32)
        // ---------------------------------------------------------------------

        private static TerrainLayer[] CreateOrLoadDarkTerrainLayers()
        {
            Texture2D srcGrass = AssetDatabase.LoadAssetAtPath<Texture2D>(SourceGrassTexPath);
            Texture2D srcGrassNM = AssetDatabase.LoadAssetAtPath<Texture2D>(SourceGrassNormalPath);
            Texture2D srcDirt = AssetDatabase.LoadAssetAtPath<Texture2D>(SourceDirtTexPath);

            // Balanced natural meadow green — ~70% brighter than (57,77,36), calm and earthy (never neon!)
            Texture2D darkMeadow = BakeTintedTexture(srcGrass, "Shiganshina_DarkMeadowGrass.png", new Color(0.45f, 0.60f, 0.36f), 0.78f);
            Texture2D deepForest = BakeTintedTexture(srcGrass, "Shiganshina_DeepForestGrass.png", new Color(0.39f, 0.53f, 0.31f), 0.78f);
            Texture2D darkSoil = BakeTintedTexture(srcDirt, "Shiganshina_DarkSoil.png", new Color(0.35f, 0.30f, 0.24f), 0.86f);
            Texture2D embarkRock = BakeTintedTexture(srcDirt, "Shiganshina_EmbankmentRock.png", new Color(0.28f, 0.27f, 0.26f), 0.92f);
            Texture2D riverGravel = BakeTintedTexture(srcDirt, "Shiganshina_RiverbankGravel.png", new Color(0.32f, 0.31f, 0.29f), 0.85f);
            Texture2D outerDark = BakeTintedTexture(srcGrass, "Shiganshina_OuterDarkMeadow.png", new Color(0.42f, 0.56f, 0.33f), 0.78f);
            Texture2D subtleStone = BakeTintedTexture(srcDirt, "Shiganshina_SubtleStone.png", new Color(0.40f, 0.38f, 0.35f), 0.84f);

            return new[]
            {
                CreateOrLoadLayer("Layer_DarkMeadowGrass", darkMeadow,  srcGrassNM, new Vector2(12f, 12f), 0.03f, 0.55f),
                CreateOrLoadLayer("Layer_DeepForestGrass", deepForest,  srcGrassNM, new Vector2(14f, 14f), 0.03f, 0.60f),
                CreateOrLoadLayer("Layer_DarkSoil",        darkSoil,    null,       new Vector2(7f, 7f),   0.04f, 1.0f),
                CreateOrLoadLayer("Layer_EmbankmentRock",  embarkRock,  null,       new Vector2(9f, 9f),   0.06f, 1.0f),
                CreateOrLoadLayer("Layer_RiverbankGravel", riverGravel, null,       new Vector2(5f, 5f),   0.14f, 1.0f),
                CreateOrLoadLayer("Layer_OuterDarkMeadow", outerDark,   srcGrassNM, new Vector2(18f, 18f), 0.03f, 0.55f),
                CreateOrLoadLayer("Layer_SubtleStone",     subtleStone, null,       new Vector2(8f, 8f),   0.08f, 1.0f),
            };
        }

        private static Material CreateOrLoadRampGrassMaterial()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) urpLit = Shader.Find("Standard");
            if (urpLit == null) return null;

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(RampGrassMatPath);
            if (mat == null)
            {
                mat = new Material(urpLit) { name = "Shiganshina_RampGrass" };
                AssetDatabase.CreateAsset(mat, RampGrassMatPath);
            }
            else if (mat.shader != urpLit)
            {
                mat.shader = urpLit;
            }

            Texture2D meadowTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{BakedTexFolder}/Shiganshina_DarkMeadowGrass.png");
            Texture2D grassNM = AssetDatabase.LoadAssetAtPath<Texture2D>(SourceGrassNormalPath);

            if (meadowTex != null)
            {
                mat.SetTexture("_BaseMap", meadowTex);
                mat.SetTextureScale("_BaseMap", Vector2.one);
                mat.SetTexture("_MainTex", meadowTex);
                mat.SetTextureScale("_MainTex", Vector2.one);
            }
            if (grassNM != null)
            {
                mat.SetTexture("_BumpMap", grassNM);
                mat.SetFloat("_BumpScale", 0.55f);
                mat.EnableKeyword("_NORMALMAP");
            }

            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", 0.03f);
            mat.SetFloat("_Metallic", 0.0f);
            mat.SetFloat("_SpecularHighlights", 0.0f);
            mat.SetFloat("_EnvironmentReflections", 0.0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Texture2D BakeTintedTexture(Texture2D source, string fileName, Color tint, float contrast)
        {
            string assetPath = $"{BakedTexFolder}/{fileName}";
            if (source == null) return null;

            int size = 512;
            RenderTexture rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(source, rt);
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;

            Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, false, false);
            tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);

            Color[] pixels = tex.GetPixels();
            for (int i = 0; i < pixels.Length; i++)
            {
                Color c = pixels[i];
                float luma = c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;
                float r = Mathf.Lerp(luma, c.r, 0.48f);
                float g = Mathf.Lerp(luma, c.g, 0.48f);
                float b = Mathf.Lerp(luma, c.b, 0.48f);

                // Clean daylight lift so Terrain reads clearly as natural green grass in Linear URP
                r = (Mathf.Clamp01((r - 0.5f) * contrast + 0.5f) * 0.80f + 0.20f) * tint.r * 1.48f;
                g = (Mathf.Clamp01((g - 0.5f) * contrast + 0.5f) * 0.80f + 0.20f) * tint.g * 1.48f;
                b = (Mathf.Clamp01((b - 0.5f) * contrast + 0.5f) * 0.80f + 0.20f) * tint.b * 1.48f;

                pixels[i] = new Color(Mathf.Clamp01(r), Mathf.Clamp01(g), Mathf.Clamp01(b), 1f);
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);

            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);

            string fullPath = Path.Combine(Directory.GetCurrentDirectory(), assetPath);
            File.WriteAllBytes(fullPath, png);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

            TextureImporter ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (ti != null)
            {
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.mipmapEnabled = true;
                ti.anisoLevel = 4;
                ti.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static TerrainLayer CreateOrLoadLayer(
            string name,
            Texture2D diffuse,
            Texture2D normalMap,
            Vector2 tileSize,
            float smoothness,
            float normalScale)
        {
            string path = $"{LayersFolder}/{name}.terrainlayer";
            TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (layer == null)
            {
                layer = new TerrainLayer();
                AssetDatabase.CreateAsset(layer, path);
            }
            layer.diffuseTexture = diffuse;
            layer.normalMapTexture = normalMap;
            layer.normalScale = normalMap != null ? normalScale : 1f;
            layer.tileSize = tileSize;
            layer.tileOffset = Vector2.zero;
            layer.diffuseRemapMin = Vector4.zero;
            layer.diffuseRemapMax = Vector4.one;
            layer.smoothness = smoothness;
            layer.metallic = 0f;
            layer.specular = Color.black;

            // Force Constant smoothness (0) so RGB24 grass PNGs (implicit alpha=1.0) NEVER make Terrain shiny!
            var so = new SerializedObject(layer);
            SerializedProperty srcProp = so.FindProperty("m_SmoothnessSource");
            if (srcProp != null) srcProp.intValue = 0;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(layer);
            return layer;
        }

        private static float Hash01(int a, int b)
        {
            int n = a * 374761393 + b * 668265263;
            n = (n ^ (n >> 13)) * 1274126177;
            return ((n ^ (n >> 16)) & 0x7fffffff) / (float)0x7fffffff;
        }

        private static void EnsureFolder(string parent, string child)
        {
            string full = $"{parent}/{child}";
            if (!AssetDatabase.IsValidFolder(full))
                AssetDatabase.CreateFolder(parent, child);
        }

        private static GameObject FindByName(Scene scene, string name)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == name) return root;
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name == name) return t.gameObject;
            }
            return null;
        }
    }
}
#endif
