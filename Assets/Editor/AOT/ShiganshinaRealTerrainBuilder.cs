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
    ///   around Kat 2 and Kat 3, with 4 wide walkable stone ramps on each tier (South, North, East, West).
    /// - Pure deep dark-green grass across ALL 3 tiers (NO grid roads, NO bright tan blocks).
    /// - Hides flat 'Connected Cobblestone Streets' reversibly (restored on menu 4).
    /// </summary>
    public static class ShiganshinaRealTerrainBuilder
    {
        public const string TerrainObjectName = "Shiganshina_Real_Terrain";
        private const string UrbanRootName = "Shiganshina_Urban_Layout";
        private const string TierGeoRootName = "Shiganshina_Tier_Walls_And_Ramps";
        private const string TreesRootName = "Courtyard_And_Perimeter_Trees";
        private const string OldRoadsObjectName = "Connected Cobblestone Streets";
        private const string CommanderyObjectName = "The Great Commandery | District Landmark";
        private const string PlazaObjectName = "Great Civic Plaza";

        private const string TerrainFolder = "Assets/Shiganshina/Terrain";
        private const string LayersFolder = "Assets/Shiganshina/Terrain/Layers";
        private const string BakedTexFolder = "Assets/Shiganshina/Terrain/Textures";
        private const string TerrainDataPath = TerrainFolder + "/Shiganshina_TerrainData.asset";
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
        private const float HouseWallMargin = 20f;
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
                terrain.materialTemplate = tMat;
            }

            TerrainCollider tc = terrainGo.GetComponent<TerrainCollider>();
            if (tc != null)
            {
                tc.terrainData = td;
                tc.enabled = true;
            }

            Undo.RegisterCreatedObjectUndo(terrainGo, "Rebuild Shiganshina Unified 3-Tier Terrain");

            // 5. Build vertical 3D stone retaining walls & wide walkable stone ramps
            int wallCount = BuildRetainingWallsAndRamps(scene, tiers, out int rampCount);

            // 6. Place organic house blocks around the Commandery crest on dead-flat Kat 1 & Kat 2
            List<HouseSlot> placedSlots = RebuildFlatTierHouseLayout(scene, tiers, out int reusedCount, out int addedCount, out int totalCount);

            // 7. Scatter grounded pine/nature trees inside courtyards & along Wall Maria corridor
            int treeCount = RebuildCourtyardTrees(scene, tiers, placedSlots);

            // 8. Paint rich dark-green grass splatmap (NO grid roads, NO tan blocks)
            BuildAlphamap(td, placedSlots);

            EditorUtility.SetDirty(td);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = terrainGo;

            Debug.Log(
                $"[AOT Shiganshina Unified 3-Tier V4] Complete! Commandery & Plaza lifted to TOP TIER (+{Tier3Y:F1}m). " +
                $"Retaining wall segments={wallCount}, Ramps={rampCount}. " +
                $"Houses: total={totalCount} (reused={reusedCount}, added={addedCount}), Trees={treeCount}. " +
                $"Pure dark grass, flat '{OldRoadsObjectName}' hidden. Rollback (menu 4) restores everything to 0m.");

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
        // Vertical 3D Stone Retaining Walls &amp; Walkable Stone Ramps
        // ---------------------------------------------------------------------

        private static int BuildRetainingWallsAndRamps(Scene scene, TierPlateau[] tiers, out int rampCount)
        {
            GameObject oldGeo = FindByName(scene, TierGeoRootName);
            if (oldGeo != null) Undo.DestroyObjectImmediate(oldGeo);

            GameObject root = new GameObject(TierGeoRootName);
            SceneManager.MoveGameObjectToScene(root, scene);
            Undo.RegisterCreatedObjectUndo(root, "Build Unified 3-Tier Walls & Ramps");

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

                for (int r = 0; r < tp.Ramps.Length; r++)
                {
                    CreateStoneRamp(tpGo.transform, tp.Ramps[r], wallMat, copingMat);
                    rampCount++;
                }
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

        private static void CreateStoneRamp(Transform parent, RampDef ramp, Material deckMat, Material parapetMat)
        {
            // Solid, visibly rendered tilted stone ramp slab (NO floating side rails, zero backface culling!)
            GameObject go = new GameObject(ramp.Name);
            go.transform.SetParent(parent, false);

            Vector2 outN = ramp.OutDir.normalized;
            float yaw = Mathf.Atan2(outN.x, outN.y) * Mathf.Rad2Deg;
            float dy = ramp.TopY - ramp.BottomY;
            float len = ramp.Length;
            float slopeLen = Mathf.Sqrt(len * len + dy * dy);
            float pitchRad = Mathf.Atan2(dy, len);
            float pitchDeg = pitchRad * Mathf.Rad2Deg;
            const float slabThickness = 2.6f;

            go.transform.position = new Vector3(ramp.TopEdgeCenter.x, ramp.BottomY, ramp.TopEdgeCenter.y);
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            // Top surface passes cleanly from (0, dy, 0) down to (0, 0, len)
            Vector3 localUp = new Vector3(0f, Mathf.Cos(pitchRad), Mathf.Sin(pitchRad));
            Vector3 slabCenter = new Vector3(0f, dy * 0.5f, len * 0.5f) - localUp * (slabThickness * 0.5f);

            GameObject slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slab.name = ramp.Name + "_Slope";
            slab.transform.SetParent(go.transform, false);
            slab.transform.localPosition = slabCenter;
            slab.transform.localRotation = Quaternion.Euler(pitchDeg, 0f, 0f);
            slab.transform.localScale = new Vector3(ramp.Width, slabThickness, slopeLen + 0.6f);
            slab.isStatic = true;
            if (deckMat != null) slab.GetComponent<MeshRenderer>().sharedMaterial = deckMat;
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
                        worldY = Mathf.Max(0f, ridge + northBoost) * fade;
                    }
                    else
                    {
                        worldY = GetExactTierElevation(wx, wz, tiers);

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
            var placed = new List<HouseSlot>(760);
            int gid = 1;

            // 1. East Canal parallel straight rows (Kat 1, frame_04 / frame_05 / frame_06)
            PlaceStraightRow(placed, tiers, ref gid, "CanalE1", CanalX + 24.5f, -158f, 158f, 270f, 9.2f, true, 6, 11f);
            PlaceStraightRow(placed, tiers, ref gid, "CanalE2", CanalX + 51.5f, -130f, 166f, 270f, 9.3f, false, 5, 12f);
            PlaceStraightRow(placed, tiers, ref gid, "CanalE3", CanalX + 74.0f,  -84f, 152f, 270f, 9.4f, false, 4, 13f);

            // 2. Kat 2 (+4.2m) organic concentric courtyard ring wrapping around Commandery Citadel!
            float[] rxBands = { 150f, 126f, 102f };
            for (int b = 0; b < rxBands.Length; b++)
            {
                PlaceWarpedChordBand(
                    placed, tiers, ref gid, $"T2Ring{b + 1}",
                    rx: rxBands[b],
                    rz: rxBands[b] * 0.94f,
                    wobbleAmp: 4.5f,
                    blockMin: 3, blockMax: 6,
                    gapMin: 10f, gapMax: 16f,
                    seed: 100 + b * 47);
            }

            // 3. Organic courtyard pockets across Kat 2 & outer Kat 1 (strictly away from walls, ramps & plaza)
            for (float gz = -196f; gz <= 192f; gz += 15.5f)
            {
                for (float gx = -208f; gx <= 196f; gx += 15.5f)
                {
                    float h1 = Hash01(Mathf.RoundToInt(gx * 3.1f), Mathf.RoundToInt(gz * 3.7f));
                    float h2 = Hash01(Mathf.RoundToInt(gz * 2.9f), Mathf.RoundToInt(gx * 4.1f));
                    if (h1 < 0.25f) continue;

                    float px = gx + (h1 - 0.5f) * 5.0f;
                    float pz = gz + (h2 - 0.5f) * 5.0f;

                    float yaw = (Mathf.RoundToInt(h2 * 4f) * 90f) + (h1 - 0.5f) * 10f;
                    int myGid = gid++;
                    Vector3 scale = new Vector3(
                        Mathf.Lerp(0.95f, 1.05f, h1),
                        Mathf.Lerp(0.90f, 1.44f, h2),
                        Mathf.Lerp(0.92f, 1.04f, h2));

                    TryAddSlot(placed, tiers, new Vector3(px, 0f, pz), yaw, scale, $"Plot_{myGid:000}", myGid, 0);
                }
            }

            return placed;
        }

        private static void PlaceWarpedChordBand(
            List<HouseSlot> placed,
            TierPlateau[] tiers,
            ref int nextGroupId,
            string tag,
            float rx,
            float rz,
            float wobbleAmp,
            int blockMin,
            int blockMax,
            float gapMin,
            float gapMax,
            int seed)
        {
            var pts = new List<(Vector2 pos, Vector2 inN)>(192);
            const int samples = 192;
            float phase = seed * 0.17f;
            for (int i = 0; i <= samples; i++)
            {
                float ang = (i / (float)samples) * Mathf.PI * 2f;
                float cos = Mathf.Cos(ang);
                float sin = Mathf.Sin(ang);
                float wobble = (Mathf.PerlinNoise(cos * 1.9f + phase, sin * 1.9f - phase) - 0.5f) * 2f * wobbleAmp;
                float lrx = rx + wobble;
                float lrz = rz + wobble * 0.9f;
                pts.Add((new Vector2(cos * lrx, sin * lrz), new Vector2(-cos / lrx, -sin / lrz).normalized));
            }

            var cum = new float[pts.Count];
            float totalLen = 0f;
            for (int i = 1; i < pts.Count; i++)
            {
                totalLen += Vector2.Distance(pts[i - 1].pos, pts[i].pos);
                cum[i] = totalLen;
            }

            float accum = Hash01(seed, 7) * 20f;
            int segIdx = 0;
            while (accum < totalLen - 12f)
            {
                segIdx++;
                int gid = nextGroupId++;
                float hBlock = Hash01(seed + segIdx * 29, 43);
                float hFlip = Hash01(seed + segIdx * 17, 91);
                int count = blockMin + Mathf.FloorToInt(hBlock * (blockMax - blockMin + 0.99f));
                const float pitch = 9.0f;
                float blockLen = (count - 1) * pitch;

                Vector2 pStart = SamplePath(pts, cum, accum, out Vector2 nStart);
                Vector2 pEnd = SamplePath(pts, cum, Mathf.Min(totalLen, accum + blockLen), out Vector2 nEnd);
                Vector2 chordDir = pEnd - pStart;
                if (chordDir.sqrMagnitude < 1f) { accum += 14f; continue; }
                chordDir.Normalize();

                Vector2 faceN = (hFlip > 0.45f) ? (nStart + nEnd).normalized : -(nStart + nEnd).normalized;
                float chordYaw = Mathf.Atan2(faceN.x, faceN.y) * Mathf.Rad2Deg;
                Vector2 chordRight = new Vector2(Mathf.Cos(chordYaw * Mathf.Deg2Rad), -Mathf.Sin(chordYaw * Mathf.Deg2Rad));
                if (Vector2.Dot(chordRight, chordDir) < 0f) chordRight = -chordRight;

                for (int k = 0; k < count; k++)
                {
                    float h1 = Hash01(seed + gid * 13, k * 7);
                    float h2 = Hash01(seed + k * 23, gid * 11);
                    Vector2 hp = pStart + chordRight * (k * pitch);
                    Vector3 sc = new Vector3(Mathf.Lerp(0.95f, 1.05f, h1), Mathf.Lerp(0.90f, 1.44f, h2), Mathf.Lerp(0.92f, 1.04f, h2));
                    TryAddSlot(placed, tiers, new Vector3(hp.x, 0f, hp.y), chordYaw, sc, $"{tag}_{segIdx:00}_{k + 1:00}", gid, k);
                }

                accum += blockLen + Mathf.Lerp(gapMin, gapMax, Hash01(seed + segIdx * 41, segIdx));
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
            float breakGap)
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
                Vector3 sc = new Vector3(Mathf.Lerp(0.95f, 1.05f, h1), Mathf.Lerp(0.90f, 1.44f, h2), Mathf.Lerp(0.92f, 1.04f, h2));
                if (TryAddSlot(placed, tiers, new Vector3(x, 0f, z), facingYaw, sc, $"{tag}_{seg:00}_{m + 1:00}", gid, m))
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
                float minDist = (o.GroupId == groupId) ? 8.3f : 10.6f;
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
        // Grounded Existing Project Trees (Flat Tier Elevations!)
        // ---------------------------------------------------------------------

        private static int RebuildCourtyardTrees(Scene scene, TierPlateau[] tiers, List<HouseSlot> placedHouses)
        {
            var prefabs = new List<GameObject>();
            for (int i = 0; i < TreePrefabPaths.Length; i++)
            {
                GameObject p = AssetDatabase.LoadAssetAtPath<GameObject>(TreePrefabPaths[i]);
                if (p != null) prefabs.Add(p);
            }
            if (prefabs.Count == 0) return 0;

            GameObject urbanRoot = FindByName(scene, UrbanRootName);
            Transform oldTrees = urbanRoot != null ? urbanRoot.transform.Find(TreesRootName) : null;
            if (oldTrees != null) Undo.DestroyObjectImmediate(oldTrees.gameObject);

            GameObject treesRoot = new GameObject(TreesRootName);
            if (urbanRoot != null) treesRoot.transform.SetParent(urbanRoot.transform, false);
            else SceneManager.MoveGameObjectToScene(treesRoot, scene);
            Undo.RegisterCreatedObjectUndo(treesRoot, "Create Shiganshina Trees");

            int count = 0;
            var treePositions = new List<Vector2>(120);

            for (int i = 0; i < 420 && count < 95; i++)
            {
                float h1 = Hash01(i * 37 + 13, 911);
                float h2 = Hash01(i * 53 + 29, 617);
                float h3 = Hash01(i * 19 + 47, 353);

                float x = Mathf.Lerp(-216f, 214f, h1);
                float z = Mathf.Lerp(-212f, 200f, h2);

                if (!AOTShiganshinaWallUpgrader.IsInsideDistrict(x, z, 8f)) continue;
                if (IsInsideCanalExclusion(x, z)) continue;
                if (IsInsidePlazaExclusion(x, z)) continue;
                if (IsSouthGateApproach(x, z)) continue;
                if (IsNorthGateApproach(x, z)) continue;
                if (IsTooCloseToTierWallOrRamp(x, z, tiers, 4.5f)) continue;

                bool tooClose = false;
                for (int h = 0; h < placedHouses.Count; h++)
                {
                    float dx = x - placedHouses[h].Position.x;
                    float dz = z - placedHouses[h].Position.z;
                    if (dx * dx + dz * dz < 8.5f * 8.5f) { tooClose = true; break; }
                }
                if (tooClose) continue;

                for (int t = 0; t < treePositions.Count; t++)
                {
                    float dx = x - treePositions[t].x;
                    float dz = z - treePositions[t].y;
                    if (dx * dx + dz * dz < 11.5f * 11.5f) { tooClose = true; break; }
                }
                if (tooClose) continue;

                GameObject prefab = prefabs[i % prefabs.Count];
                GameObject inst = PrefabUtility.InstantiatePrefab(prefab, scene) as GameObject;
                if (inst == null) continue;

                float y = GetExactTierElevation(x, z, tiers);
                inst.transform.SetParent(treesRoot.transform, true);
                inst.transform.position = new Vector3(x, y - 0.08f, z);
                inst.transform.rotation = Quaternion.Euler(0f, h3 * 360f, 0f);
                inst.transform.localScale = Vector3.one * Mathf.Lerp(0.85f, 1.32f, h3);

                treePositions.Add(new Vector2(x, z));
                count++;
            }

            return count;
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
        // Deep Dark-Grass Splatmap (Pure Grass Across All 3 Tiers, NO Roads!)
        // ---------------------------------------------------------------------

        private static void BuildAlphamap(TerrainData td, List<HouseSlot> placedSlots)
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
                        wMeadow = 0.68f + (nMacro - 0.5f) * 0.24f;
                        wForest = Mathf.SmoothStep(0.26f, 0.68f, nMacro) * 0.66f + (nFine - 0.5f) * 0.14f;
                        wSoil = Mathf.SmoothStep(0.32f, 0.94f, hDens + (nFine - 0.5f) * 0.16f) * 0.36f;
                        wRock = Mathf.SmoothStep(18f, 38f, steepness) * 1.4f;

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
                        wOuter = 0.74f + (nMacro - 0.5f) * 0.22f;
                        wForest = Mathf.SmoothStep(0.32f, 0.72f, nFine) * 0.45f;
                        wRock = Mathf.SmoothStep(11f, 26f, steepness) * 1.45f;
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
        // Baked Deep Dark Matte PBR TerrainLayers
        // ---------------------------------------------------------------------

        private static TerrainLayer[] CreateOrLoadDarkTerrainLayers()
        {
            Texture2D srcGrass = AssetDatabase.LoadAssetAtPath<Texture2D>(SourceGrassTexPath);
            Texture2D srcGrassNM = AssetDatabase.LoadAssetAtPath<Texture2D>(SourceGrassNormalPath);
            Texture2D srcDirt = AssetDatabase.LoadAssetAtPath<Texture2D>(SourceDirtTexPath);

            Texture2D darkMeadow = BakeTintedTexture(srcGrass, "Shiganshina_DarkMeadowGrass.png", new Color(0.26f, 0.58f, 0.22f), 0.82f);
            Texture2D deepForest = BakeTintedTexture(srcGrass, "Shiganshina_DeepForestGrass.png", new Color(0.17f, 0.44f, 0.16f), 0.80f);
            Texture2D darkSoil = BakeTintedTexture(srcDirt, "Shiganshina_DarkSoil.png", new Color(0.29f, 0.24f, 0.20f), 0.86f);
            Texture2D embarkRock = BakeTintedTexture(srcDirt, "Shiganshina_EmbankmentRock.png", new Color(0.22f, 0.21f, 0.21f), 0.92f);
            Texture2D riverGravel = BakeTintedTexture(srcDirt, "Shiganshina_RiverbankGravel.png", new Color(0.26f, 0.25f, 0.24f), 0.85f);
            Texture2D outerDark = BakeTintedTexture(srcGrass, "Shiganshina_OuterDarkMeadow.png", new Color(0.22f, 0.49f, 0.19f), 0.82f);
            Texture2D subtleStone = BakeTintedTexture(srcDirt, "Shiganshina_SubtleStone.png", new Color(0.36f, 0.34f, 0.31f), 0.84f);

            return new[]
            {
                CreateOrLoadLayer("Layer_DarkMeadowGrass", darkMeadow,  srcGrassNM, new Vector2(12f, 12f), 0.03f, 0.55f),
                CreateOrLoadLayer("Layer_DeepForestGrass", deepForest,  srcGrassNM, new Vector2(14f, 14f), 0.03f, 0.65f),
                CreateOrLoadLayer("Layer_DarkSoil",        darkSoil,    null,       new Vector2(7f, 7f),   0.04f, 1.0f),
                CreateOrLoadLayer("Layer_EmbankmentRock",  embarkRock,  null,       new Vector2(9f, 9f),   0.06f, 1.0f),
                CreateOrLoadLayer("Layer_RiverbankGravel", riverGravel, null,       new Vector2(5f, 5f),   0.14f, 1.0f),
                CreateOrLoadLayer("Layer_OuterDarkMeadow", outerDark,   srcGrassNM, new Vector2(18f, 18f), 0.03f, 0.55f),
                CreateOrLoadLayer("Layer_SubtleStone",     subtleStone, null,       new Vector2(8f, 8f),   0.08f, 1.0f),
            };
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
                float r = Mathf.Lerp(luma, c.r, 0.62f);
                float g = Mathf.Lerp(luma, c.g, 0.62f);
                float b = Mathf.Lerp(luma, c.b, 0.62f);

                r = Mathf.Clamp01((r - 0.5f) * contrast + 0.5f) * tint.r * 1.40f;
                g = Mathf.Clamp01((g - 0.5f) * contrast + 0.5f) * tint.g * 1.40f;
                b = Mathf.Clamp01((b - 0.5f) * contrast + 0.5f) * tint.b * 1.40f;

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
            layer.smoothness = smoothness;
            layer.metallic = 0f;
            layer.specular = Color.black;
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
