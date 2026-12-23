using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AOT.Shiganshina
{
    /// <summary>
    /// Replaces the old full-circle Shiganshina wall with an authentic, anime-accurate
    /// Attack on Titan D-shaped / U-shaped Shiganshina bastion attached to the monumental
    /// straight North main Wall Maria:
    ///   - Straight North Wall Maria at z = +216m spanning x = -384m..+384m (with open Inner Gatehouse).
    ///   - Straight West & East bastion flanks at x = ±232m running from z = +216m down to z = 0m.
    ///   - Semicircular South bastion arc (r = 232m) facing the Titans (with open Outer South Gatehouse).
    /// Zero gaps, low draw-call chunked meshes, solid gap-free colliders, bright anime limestone.
    /// </summary>
    public static class AOTShiganshinaWallUpgrader
    {
        public const string TargetSceneName = "ShiganshinaDistrict";
        public const string UpgradedRootName = "Shiganshina_Seamless_Anime_Wall";
        public const string OldWallRootName = "Massive Maria Wall | 26m parapet and 36m watchtowers";

        public const float WallRadius = 232f;          // Bastion X half-width & South semicircular radius
        public const float NorthWallZ = 216f;          // Straight main Wall Maria behind Shiganshina (+Z)
        public const float MainWallHalfSpanX = 384f;   // Main Wall Maria stretches across full terrain width
        public const float BaseY = -2.5f;              // Sunk into terrain so zero gaps under slopes
        public const float WalkwayY = 28.0f;           // Monumental rampart deck height
        public const float ParapetHeight = 2.6f;       // Solid anime parapet wall above deck
        public const float TopHalfThick = 6.2f;        // 12.4m thick at top
        public const float BaseHalfThick = 8.4f;       // 16.8m thick battered base
        public const float SouthGateHalfGapDeg = 5.6f; // ~22.6m clear gate opening around -90°
        public const float NorthGateHalfGapX = 22.0f;  // Clear opening for Inner Gatehouse at (0, 0, NorthWallZ)

        private const string AnimeShaderName = "AOT/Anime Architecture";
        private const string UrpLitShaderName = "Universal Render Pipeline/Lit";

        private const int M_STONE_MAIN = 0;
        private const int M_STONE_TRIM = 1;
        private const int M_STONE_DARK = 2;
        private const int M_WALKWAY = 3;
        private const int M_ROOF = 4;
        private const int M_IRON = 5;
        private const int M_WINDOW = 6;
        private const int MAT_COUNT = 7;

        private static bool _subscribed;

        // ---------------------------------------------------------------------
        // Single-Source-of-Truth District Boundary Helpers (AoT D-Shape / U-Shape)
        // ---------------------------------------------------------------------

        /// <summary>
        /// Signed distance to the Shiganshina district wall centerline:
        ///   &lt; 0 : strictly inside the D-shaped district
        ///   = 0 : right on the wall centerline
        ///   &gt; 0 : outside in Wall Maria outer hills
        /// </summary>
        public static float SignedDistanceToDistrictEdge(float x, float z)
        {
            if (z >= 0f)
            {
                float dx = Mathf.Abs(x) - WallRadius;
                float dz = z - NorthWallZ;
                if (dx <= 0f && dz <= 0f)
                    return Mathf.Max(dx, dz);
                float ox = Mathf.Max(0f, dx);
                float oz = Mathf.Max(0f, dz);
                return Mathf.Sqrt(ox * ox + oz * oz);
            }

            return Mathf.Sqrt(x * x + z * z) - WallRadius;
        }

        public static bool IsInsideDistrict(float x, float z, float margin = 0f)
        {
            return SignedDistanceToDistrictEdge(x, z) <= -margin;
        }

        /// <summary>
        /// Signed distance outside the combined district + straight North Main Wall Maria.
        /// Keeps hills natural strictly south of the main wall outside the bastion flanks,
        /// and avoids hills poking through the straight North wall across x = -384..+384.
        /// </summary>
        public static float DistanceOutsideMainWallAndBastion(float x, float z)
        {
            float dBastion = SignedDistanceToDistrictEdge(x, z);
            if (z >= NorthWallZ - 14f)
            {
                // Keep terrain cleanly settled right along the straight North main Wall Maria foot
                float northClear = Mathf.Abs(z - NorthWallZ);
                return Mathf.Min(dBastion, northClear);
            }
            return dBastion;
        }

        // ---------------------------------------------------------------------
        // Lifecycle Hooks
        // ---------------------------------------------------------------------

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            if (!_subscribed)
            {
                SceneManager.sceneLoaded += OnSceneLoaded;
                _subscribed = true;
            }

            TryApplyToScene(SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            TryApplyToScene(scene);
        }

        public static void TryApplyToScene(Scene scene)
        {
            if (!scene.IsValid() || scene.name != TargetSceneName)
                return;

            // Skip if already upgraded in this scene
            if (FindObjectByName(scene, UpgradedRootName) != null)
                return;

            ApplyUpgrade(scene, markStatic: Application.isEditor && !Application.isPlaying);
        }

        public static GameObject ApplyUpgrade(Scene scene, bool markStatic)
        {
            if (!scene.IsValid())
                return null;

            GameObject existing = FindObjectByName(scene, UpgradedRootName);
            if (existing != null)
                DestroySafe(existing);

            GameObject oldRoot = FindObjectByName(scene, OldWallRootName);
            Material[] srcMats = null;
            if (oldRoot != null)
            {
                var sampleMr = oldRoot.GetComponentInChildren<MeshRenderer>(true);
                if (sampleMr != null) srcMats = sampleMr.sharedMaterials;
                SetOldWallActive(oldRoot, false);
            }

            Material[] palette = BuildWallPalette(srcMats);

            var root = new GameObject(UpgradedRootName);
            SceneManager.MoveGameObjectToScene(root, scene);

            // 1. Authentic AoT D-shaped bastion + straight monumental North main Wall Maria
            BuildDistrictWallAndMainWall(root.transform, palette, markStatic);

            // 2. Integrated monumental watchtowers (bastion flanks, corners, south arc, main wall wings)
            BuildWatchtowers(root.transform, palette, markStatic);

            // 3. Grand South Outer Gatehouse at (0, 0, -WallRadius) facing Titans
            BuildGatehouse(root.transform, "South_District_Gatehouse_Anime",
                new Vector3(0f, 0f, -WallRadius), Quaternion.identity, palette, markStatic);

            // 4. Grand North Inner Gatehouse at (0, 0, +NorthWallZ) connecting to Wall Maria interior
            BuildGatehouse(root.transform, "North_Inner_Gatehouse_Anime",
                new Vector3(0f, 0f, NorthWallZ), Quaternion.Euler(0f, 180f, 0f), palette, markStatic);

            Debug.Log("[AOT] Authentic D-shaped Shiganshina bastion & straight North Wall Maria applied.");
            return root;
        }

        public static void ResetToOriginal(Scene scene)
        {
            if (!scene.IsValid()) return;

            GameObject upgraded = FindObjectByName(scene, UpgradedRootName);
            if (upgraded != null)
                DestroySafe(upgraded);

            GameObject oldRoot = FindObjectByName(scene, OldWallRootName);
            if (oldRoot != null)
                SetOldWallActive(oldRoot, true);
        }

        private static void SetOldWallActive(GameObject oldRoot, bool active)
        {
            foreach (var r in oldRoot.GetComponentsInChildren<Renderer>(true))
                r.enabled = active;
            foreach (var c in oldRoot.GetComponentsInChildren<Collider>(true))
                c.enabled = active;
        }

        private static GameObject FindObjectByName(Scene scene, string name)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == name) return root;
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == name) return t.gameObject;
                }
            }
            return null;
        }

        private static void DestroySafe(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }

        // ---------------------------------------------------------------------
        // Material Palette (bright sunlit anime limestone, zero magenta risk)
        // ---------------------------------------------------------------------

        private static Material[] BuildWallPalette(Material[] existingMats)
        {
            Shader shader = Shader.Find(AnimeShaderName);
            if (shader == null) shader = Shader.Find(UrpLitShaderName);
            if (shader == null) shader = Shader.Find("Standard");

            Texture stoneTex = null;
            Texture cobbleTex = null;
            if (existingMats != null)
            {
                foreach (var m in existingMats)
                {
                    if (m == null || !m.HasProperty("_BaseMap")) continue;
                    if (stoneTex == null && m.name.IndexOf("Lime", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        stoneTex = m.GetTexture("_BaseMap");
                    if (cobbleTex == null && m.name.IndexOf("Cobble", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        cobbleTex = m.GetTexture("_BaseMap");
                }
            }

            var mats = new Material[MAT_COUNT];
            mats[M_STONE_MAIN] = CreateMat("AOT_Wall_LimestoneMain", shader, stoneTex, new Color(0.88f, 0.85f, 0.79f), 0.14f, 0f, new Color(0.74f, 0.78f, 0.88f), 0.54f, 0.14f);
            mats[M_STONE_TRIM] = CreateMat("AOT_Wall_LimestoneTrim", shader, stoneTex, new Color(0.82f, 0.79f, 0.73f), 0.15f, 0f, new Color(0.70f, 0.75f, 0.86f), 0.52f, 0.16f);
            mats[M_STONE_DARK] = CreateMat("AOT_Wall_PlinthStone", shader, stoneTex, new Color(0.74f, 0.71f, 0.65f), 0.16f, 0f, new Color(0.68f, 0.73f, 0.84f), 0.48f, 0.12f);
            mats[M_WALKWAY]    = CreateMat("AOT_Wall_Walkway", shader, cobbleTex ?? stoneTex, new Color(0.74f, 0.71f, 0.66f), 0.18f, 0f, new Color(0.68f, 0.73f, 0.84f), 0.48f, 0.10f);
            mats[M_ROOF]       = CreateMat("AOT_Wall_TowerRoof", shader, null, new Color(0.36f, 0.39f, 0.43f), 0.22f, 0.1f, new Color(0.55f, 0.62f, 0.74f), 0.38f, 0.16f);
            mats[M_IRON]       = CreateMat("AOT_Wall_Iron", shader, null, new Color(0.22f, 0.23f, 0.25f), 0.35f, 0.65f, new Color(0.52f, 0.56f, 0.65f), 0.35f, 0.18f);
            mats[M_WINDOW]     = CreateMat("AOT_Wall_WindowRecess", shader, null, new Color(0.18f, 0.21f, 0.25f), 0.10f, 0f, new Color(0.50f, 0.55f, 0.65f), 0.25f, 0.05f);
            return mats;
        }

        private static Material CreateMat(string name, Shader shader, Texture tex, Color color, float smoothness, float metallic, Color shadowTint, float ambientLift, float rim)
        {
            var m = new Material(shader) { name = name };
            if (m.HasProperty("_BaseMap") && tex != null)
                m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_ShadowTint")) m.SetColor("_ShadowTint", shadowTint);
            if (m.HasProperty("_AmbientLift")) m.SetFloat("_AmbientLift", ambientLift);
            if (m.HasProperty("_RimStrength")) m.SetFloat("_RimStrength", rim);
            if (m.HasProperty("_ShadowThreshold")) m.SetFloat("_ShadowThreshold", 0.10f);
            if (m.HasProperty("_ShadowSoftness")) m.SetFloat("_ShadowSoftness", 0.24f);
            m.enableInstancing = true;
            return m;
        }

        // ---------------------------------------------------------------------
        // Authentic AoT D-Shaped Bastion + Straight North Main Wall Maria
        //   All bays obey strict CCW winding: outN = Cross(up, tangent).normalized
        // ---------------------------------------------------------------------

        private struct WallSeg
        {
            public Vector3 P0;
            public Vector3 P1;
            public Vector3 N0; // outward miter normal at P0
            public Vector3 N1; // outward miter normal at P1
        }

        private static void BuildDistrictWallAndMainWall(Transform parent, Material[] palette, bool markStatic)
        {
            var ringRoot = new GameObject("Seamless_Wall_Bastion");
            ringRoot.transform.SetParent(parent, false);
            var colRoot = new GameObject("Wall_Colliders");
            colRoot.transform.SetParent(ringRoot.transform, false);

            int colIdx = 0;

            // A) West straight flank: (-WallRadius, +NorthWallZ) -> (-WallRadius, 0)
            var westSegs = BuildStraightSegments(
                new Vector3(-WallRadius, 0f, NorthWallZ),
                new Vector3(-WallRadius, 0f, 0f),
                16, Vector3.left);
            colIdx = EmitWallChunk(ringRoot.transform, colRoot.transform, "Wall_West_Flank", westSegs, palette, markStatic, colIdx);

            // B) South semicircular bastion arc: 180° (-X) -> 270° (-Z South) -> 360° (+X)
            var southSegs = BuildSouthArcSegments(56);
            colIdx = EmitWallChunk(ringRoot.transform, colRoot.transform, "Wall_South_Arc", southSegs, palette, markStatic, colIdx);

            // C) East straight flank: (+WallRadius, 0) -> (+WallRadius, +NorthWallZ)
            var eastSegs = BuildStraightSegments(
                new Vector3(WallRadius, 0f, 0f),
                new Vector3(WallRadius, 0f, NorthWallZ),
                16, Vector3.right);
            colIdx = EmitWallChunk(ringRoot.transform, colRoot.transform, "Wall_East_Flank", eastSegs, palette, markStatic, colIdx);

            // D) Straight monumental North main Wall Maria: (+MainWallHalfSpanX, NorthWallZ) -> (-MainWallHalfSpanX, NorthWallZ)
            var northSegs = BuildNorthMainWallSegments(58);
            EmitWallChunk(ringRoot.transform, colRoot.transform, "Wall_North_MainMaria", northSegs, palette, markStatic, colIdx);
        }

        private static List<WallSeg> BuildStraightSegments(Vector3 start, Vector3 end, int count, Vector3 outN)
        {
            var list = new List<WallSeg>(count);
            for (int i = 0; i < count; i++)
            {
                float t0 = i / (float)count;
                float t1 = (i + 1) / (float)count;
                list.Add(new WallSeg
                {
                    P0 = Vector3.Lerp(start, end, t0),
                    P1 = Vector3.Lerp(start, end, t1),
                    N0 = outN,
                    N1 = outN
                });
            }
            return list;
        }

        private static List<WallSeg> BuildSouthArcSegments(int arcBays)
        {
            var list = new List<WallSeg>(arcBays);
            for (int i = 0; i < arcBays; i++)
            {
                float a0 = Mathf.PI + (i / (float)arcBays) * Mathf.PI;
                float a1 = Mathf.PI + ((i + 1) / (float)arcBays) * Mathf.PI;
                float midDeg = ((a0 + a1) * 0.5f) * Mathf.Rad2Deg;

                // Clean open gap for South District Gatehouse at -90° (270°)
                if (Mathf.Abs(Mathf.DeltaAngle(midDeg, -90f)) < SouthGateHalfGapDeg)
                    continue;

                Vector3 n0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                Vector3 n1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                list.Add(new WallSeg
                {
                    P0 = n0 * WallRadius,
                    P1 = n1 * WallRadius,
                    N0 = n0,
                    N1 = n1
                });
            }
            return list;
        }

        private static List<WallSeg> BuildNorthMainWallSegments(int totalBays)
        {
            var list = new List<WallSeg>(totalBays);
            Vector3 start = new Vector3(MainWallHalfSpanX, 0f, NorthWallZ);
            Vector3 end = new Vector3(-MainWallHalfSpanX, 0f, NorthWallZ);
            for (int i = 0; i < totalBays; i++)
            {
                Vector3 p0 = Vector3.Lerp(start, end, i / (float)totalBays);
                Vector3 p1 = Vector3.Lerp(start, end, (i + 1) / (float)totalBays);
                float midX = (p0.x + p1.x) * 0.5f;

                // Clean open gap for North Inner Gatehouse at (0, 0, NorthWallZ)
                if (Mathf.Abs(midX) < NorthGateHalfGapX)
                    continue;

                list.Add(new WallSeg
                {
                    P0 = p0,
                    P1 = p1,
                    N0 = Vector3.forward,
                    N1 = Vector3.forward
                });
            }
            return list;
        }

        private static int EmitWallChunk(
            Transform parent, Transform colParent, string chunkName,
            List<WallSeg> segs, Material[] palette, bool markStatic, int colStartIdx)
        {
            if (segs.Count == 0) return colStartIdx;

            var mb = new MultiMeshBuilder(MAT_COUNT);
            int idx = colStartIdx;
            for (int i = 0; i < segs.Count; i++)
            {
                AddMiteredWallBay(mb, segs[i]);
                AddWallBayCollider(colParent, segs[i], idx++);
            }

            var chunkGo = new GameObject(chunkName);
            chunkGo.transform.SetParent(parent, false);
            chunkGo.isStatic = markStatic;
            var mf = chunkGo.AddComponent<MeshFilter>();
            mf.sharedMesh = mb.ToMesh($"Shiganshina_{chunkName}");
            var mr = chunkGo.AddComponent<MeshRenderer>();
            mr.sharedMaterials = palette;
            return idx;
        }

        private static void AddMiteredWallBay(MultiMeshBuilder mb, WallSeg seg)
        {
            float plinthTopY = 5.5f;
            float beltY = 24.4f;
            float corniceTopY = WalkwayY;
            float parapetTopY = WalkwayY + ParapetHeight;

            // Main battered stone body: Base -> Plinth Top -> Belt -> Walkway Deck
            AddWallFrustum(mb, seg,
                -BaseHalfThick, BaseHalfThick, BaseY,
                -(TopHalfThick + 0.9f), TopHalfThick + 0.9f, plinthTopY,
                M_STONE_DARK, 0.08f, true, false);

            AddWallFrustum(mb, seg,
                -(TopHalfThick + 0.7f), TopHalfThick + 0.7f, plinthTopY,
                -TopHalfThick, TopHalfThick, beltY,
                M_STONE_MAIN, 0.08f, true, false);

            // Projecting upper frieze / cornice directly under the walkway
            AddWallFrustum(mb, seg,
                -(TopHalfThick + 0.45f), TopHalfThick + 0.45f, beltY,
                -(TopHalfThick + 0.75f), TopHalfThick + 0.75f, corniceTopY,
                M_STONE_TRIM, 0.10f, true, true);

            // Wide flat walkable cobblestone rampart deck cap
            AddTopWallQuad(mb, seg,
                -(TopHalfThick + 0.75f), TopHalfThick + 0.75f,
                corniceTopY, M_WALKWAY, 0.16f);

            // Outer continuous solid parapet breastwork
            AddWallFrustum(mb, seg,
                TopHalfThick - 0.65f, TopHalfThick + 0.75f, corniceTopY,
                TopHalfThick - 0.60f, TopHalfThick + 0.70f, parapetTopY,
                M_STONE_TRIM, 0.14f, true, true);

            // Inner continuous parapet safety wall
            AddWallFrustum(mb, seg,
                -(TopHalfThick + 0.75f), -(TopHalfThick - 0.55f), corniceTopY,
                -(TopHalfThick + 0.70f), -(TopHalfThick - 0.50f), parapetTopY - 0.65f,
                M_STONE_TRIM, 0.14f, true, true);

            // Iconic Attack on Titan vertical buttress ribs (outer + inner faces) at P0
            Quaternion pierRot = Quaternion.LookRotation(seg.N0, Vector3.up);
            mb.AddBox(seg.P0 + seg.N0 * (TopHalfThick + 1.05f) + Vector3.up * ((BaseY + corniceTopY) * 0.5f),
                new Vector3(2.9f, corniceTopY - BaseY, 2.2f), pierRot, M_STONE_TRIM, 0.10f);
            mb.AddBox(seg.P0 + seg.N0 * (BaseHalfThick + 0.35f) + Vector3.up * ((BaseY + plinthTopY) * 0.5f),
                new Vector3(3.4f, plinthTopY - BaseY, 2.6f), pierRot, M_STONE_DARK, 0.10f);
            mb.AddBox(seg.P0 + seg.N0 * (TopHalfThick + 0.88f) + Vector3.up * (corniceTopY + ParapetHeight * 0.5f + 0.15f),
                new Vector3(3.2f, ParapetHeight + 0.3f, 2.4f), pierRot, M_STONE_MAIN, 0.12f);

            mb.AddBox(seg.P0 - seg.N0 * (TopHalfThick + 0.90f) + Vector3.up * ((BaseY + corniceTopY) * 0.5f),
                new Vector3(2.6f, corniceTopY - BaseY, 1.9f), pierRot, M_STONE_TRIM, 0.10f);
            mb.AddBox(seg.P0 - seg.N0 * (BaseHalfThick + 0.25f) + Vector3.up * ((BaseY + plinthTopY) * 0.5f),
                new Vector3(3.1f, plinthTopY - BaseY, 2.2f), pierRot, M_STONE_DARK, 0.10f);

            // Mid-bay horizontal relief band & outer crenel cap
            Vector3 midP = (seg.P0 + seg.P1) * 0.5f;
            Vector3 midN = (seg.N0 + seg.N1).normalized;
            float chord = Vector3.Distance(seg.P0, seg.P1);
            Quaternion midRot = Quaternion.LookRotation(midN, Vector3.up);
            mb.AddBox(midP + midN * (TopHalfThick + 0.18f) + Vector3.up * 15.2f,
                new Vector3(chord * 0.92f, 0.85f, 0.55f), midRot, M_STONE_TRIM, 0.12f);
            mb.AddBox(midP - midN * (TopHalfThick + 0.18f) + Vector3.up * 15.2f,
                new Vector3(chord * 0.92f, 0.85f, 0.55f), midRot, M_STONE_TRIM, 0.12f);
            mb.AddBox(midP + midN * (TopHalfThick + 0.05f) + Vector3.up * (parapetTopY + 0.18f),
                new Vector3(chord * 0.52f, 0.36f, 1.48f), midRot, M_STONE_MAIN, 0.14f);

            // Inner walkway defense post
            mb.AddBox(seg.P0 - seg.N0 * (TopHalfThick - 0.1f) + Vector3.up * (corniceTopY + 0.55f),
                new Vector3(0.6f, 1.1f, 0.6f), pierRot, M_STONE_DARK, 0.2f);
        }

        private static void AddWallBayCollider(Transform colParent, WallSeg seg, int index)
        {
            Vector3 mid = (seg.P0 + seg.P1) * 0.5f;
            Vector3 tangent = (seg.P1 - seg.P0).normalized;
            float len = Vector3.Distance(seg.P0, seg.P1) + 2.4f;

            var go = new GameObject($"WallCol_{index:000}");
            go.transform.SetParent(colParent, false);
            go.transform.SetPositionAndRotation(mid, Quaternion.LookRotation(tangent, Vector3.up));

            var col = go.AddComponent<BoxCollider>();
            float totalH = WalkwayY - BaseY;
            col.center = new Vector3(0f, BaseY + totalH * 0.5f, 0f);
            col.size = new Vector3(BaseHalfThick * 2.42f, totalH, len);
        }

        private static void AddWallFrustum(
            MultiMeshBuilder mb, WallSeg seg,
            float inOff0, float outOff0, float y0,
            float inOff1, float outOff1, float y1,
            int matIndex, float uvScale,
            bool sideFaces, bool capTop)
        {
            Vector3 bi0 = seg.P0 + seg.N0 * inOff0 + Vector3.up * y0;
            Vector3 bi1 = seg.P1 + seg.N1 * inOff0 + Vector3.up * y0;
            Vector3 ti0 = seg.P0 + seg.N0 * inOff1 + Vector3.up * y1;
            Vector3 ti1 = seg.P1 + seg.N1 * inOff1 + Vector3.up * y1;

            Vector3 bo0 = seg.P0 + seg.N0 * outOff0 + Vector3.up * y0;
            Vector3 bo1 = seg.P1 + seg.N1 * outOff0 + Vector3.up * y0;
            Vector3 to0 = seg.P0 + seg.N0 * outOff1 + Vector3.up * y1;
            Vector3 to1 = seg.P1 + seg.N1 * outOff1 + Vector3.up * y1;

            if (sideFaces)
            {
                float uOut = Vector3.Distance(bo0, bo1) * uvScale;
                float uIn = Vector3.Distance(bi0, bi1) * uvScale;
                float vH = (y1 - y0) * uvScale;

                Vector3 outN = (seg.N0 + seg.N1).normalized;
                mb.AddQuad(bo1, bo0, to0, to1, outN, matIndex, uOut, vH);
                mb.AddQuad(bi0, bi1, ti1, ti0, -outN, matIndex, uIn, vH);
            }

            if (capTop)
            {
                float uTop = Vector3.Distance(ti0, ti1) * uvScale;
                float vTop = (outOff1 - inOff1) * uvScale;
                mb.AddQuad(ti0, ti1, to1, to0, Vector3.up, matIndex, uTop, vTop);
            }
        }

        private static void AddTopWallQuad(MultiMeshBuilder mb, WallSeg seg, float inOff, float outOff, float y, int matIndex, float uvScale)
        {
            Vector3 a = seg.P0 + seg.N0 * inOff + Vector3.up * y;
            Vector3 b = seg.P0 + seg.N0 * outOff + Vector3.up * y;
            Vector3 c = seg.P1 + seg.N1 * outOff + Vector3.up * y;
            Vector3 d = seg.P1 + seg.N1 * inOff + Vector3.up * y;
            mb.AddQuad(a, d, c, b, Vector3.up, matIndex, Vector3.Distance(a, d) * uvScale, (outOff - inOff) * uvScale);
        }

        // ---------------------------------------------------------------------
        // Integrated Monumental Watchtowers (Bastion Flanks, Corners, Arc, Main Wall)
        // ---------------------------------------------------------------------

        private static void BuildWatchtowers(Transform parent, Material[] palette, bool markStatic)
        {
            var root = new GameObject("Integrated_Watchtowers");
            root.transform.SetParent(parent, false);

            var placements = new List<(Vector3 pos, Vector3 facing)>(18);

            // Semicircular South arc watchtowers (symmetric, skipping South Gate at -90°)
            float[] southDegs = { -162f, -135f, -108f, -72f, -45f, -18f };
            foreach (float deg in southDegs)
            {
                float a = deg * Mathf.Deg2Rad;
                Vector3 n = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                placements.Add((n * WallRadius, n));
            }

            // Straight West & East flank towers + corner junction towers meeting main Wall Maria
            float[] flankZs = { 0f, 72f, 144f, NorthWallZ };
            foreach (float z in flankZs)
            {
                placements.Add((new Vector3(-WallRadius, 0f, z), Vector3.left));
                placements.Add((new Vector3( WallRadius, 0f, z), Vector3.right));
            }

            // Outer main Wall Maria wing towers
            placements.Add((new Vector3(-310f, 0f, NorthWallZ), Vector3.forward));
            placements.Add((new Vector3( 310f, 0f, NorthWallZ), Vector3.forward));

            for (int i = 0; i < placements.Count; i++)
            {
                var p = placements[i];
                var mb = new MultiMeshBuilder(MAT_COUNT);
                BuildSingleWatchtowerGeometry(mb);

                var go = new GameObject($"Watchtower_{i + 1:00}");
                go.transform.SetParent(root.transform, false);
                go.transform.SetPositionAndRotation(p.pos, Quaternion.LookRotation(p.facing, Vector3.up));
                go.isStatic = markStatic;

                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = mb.ToMesh($"Shiganshina_Watchtower_{i + 1:00}");
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = palette;

                var col = go.AddComponent<BoxCollider>();
                col.center = new Vector3(0f, (BaseY + 36.2f) * 0.5f, 0f);
                col.size = new Vector3(17.4f, 36.2f - BaseY, 20.2f);
            }
        }

        private static void BuildSingleWatchtowerGeometry(MultiMeshBuilder mb)
        {
            mb.AddBox(new Vector3(0f, (BaseY + 6.0f) * 0.5f, 0f), new Vector3(16.8f, 6.0f - BaseY, 19.2f), M_STONE_DARK, 0.08f);
            mb.AddBox(new Vector3(0f, 20.5f, 0f), new Vector3(14.8f, 29.0f, 17.4f), M_STONE_MAIN, 0.08f);

            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    mb.AddBox(new Vector3(sx * 7.2f, 17.0f, sz * 8.6f), new Vector3(2.4f, 38.0f, 2.4f), M_STONE_TRIM, 0.10f);
                }
            }

            for (int floor = 0; floor < 3; floor++)
            {
                float wy = 12f + floor * 6.5f;
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    mb.AddBox(new Vector3(-2.6f, wy, sz * 8.75f), new Vector3(0.95f, 2.7f, 0.45f), M_WINDOW, 0.2f);
                    mb.AddBox(new Vector3( 2.6f, wy, sz * 8.75f), new Vector3(0.95f, 2.7f, 0.45f), M_WINDOW, 0.2f);
                }
            }

            mb.AddBox(new Vector3(0f, 35.2f, 0f), new Vector3(17.2f, 1.4f, 19.8f), M_STONE_TRIM, 0.10f);
            mb.AddBox(new Vector3(0f, 36.6f, 0f), new Vector3(16.6f, 1.6f, 19.2f), M_STONE_MAIN, 0.12f);

            mb.AddBox(new Vector3(0f, 39.8f, 0f), new Vector3(10.8f, 6.2f, 11.4f), M_STONE_MAIN, 0.12f);
            for (int sz = -1; sz <= 1; sz += 2)
            {
                mb.AddBox(new Vector3(0f, 39.8f, sz * 5.75f), new Vector3(2.2f, 2.4f, 0.35f), M_WINDOW, 0.2f);
                mb.AddBox(new Vector3(sz * 5.45f, 39.8f, 0f), new Vector3(0.35f, 2.4f, 2.2f), M_WINDOW, 0.2f);
            }
            mb.AddPyramidRoof(new Vector3(0f, 42.9f, 0f), 13.0f, 13.6f, 8.2f, M_ROOF);
            mb.AddBox(new Vector3(0f, 51.4f, 0f), new Vector3(0.65f, 2.2f, 0.65f), M_IRON, 0.3f);
        }

        // ---------------------------------------------------------------------
        // Monumental District Gatehouse (South Outer & North Inner)
        // ---------------------------------------------------------------------

        private static void BuildGatehouse(Transform parent, string objectName, Vector3 position, Quaternion rotation, Material[] palette, bool markStatic)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, rotation);
            go.isStatic = markStatic;

            var mb = new MultiMeshBuilder(MAT_COUNT);
            float passageHalfW = 12.0f;
            float passageH = 20.5f;

            for (int side = -1; side <= 1; side += 2)
            {
                float px = side * (passageHalfW + 9.0f);
                mb.AddBox(new Vector3(px, (BaseY + 6.5f) * 0.5f, 0f), new Vector3(19.6f, 6.5f - BaseY, 22.8f), M_STONE_DARK, 0.08f);
                mb.AddBox(new Vector3(px, 21.5f, 0f), new Vector3(17.8f, 34.0f, 20.4f), M_STONE_MAIN, 0.08f);
                for (int b = -1; b <= 1; b++)
                {
                    mb.AddBox(new Vector3(px + b * 6.6f, 19.5f, -10.8f), new Vector3(2.8f, 39.0f, 2.2f), M_STONE_TRIM, 0.10f);
                    mb.AddBox(new Vector3(px + b * 6.6f, 19.5f,  10.8f), new Vector3(2.8f, 39.0f, 2.2f), M_STONE_TRIM, 0.10f);
                }
                mb.AddBox(new Vector3(px, 38.8f, 0f), new Vector3(19.8f, 1.8f, 22.6f), M_STONE_TRIM, 0.10f);
                mb.AddBox(new Vector3(px, 40.9f, 0f), new Vector3(18.8f, 2.6f, 21.4f), M_STONE_MAIN, 0.12f);

                for (int f = 0; f < 3; f++)
                {
                    float wy = 14f + f * 7.2f;
                    mb.AddBox(new Vector3(px, wy, -10.3f), new Vector3(1.5f, 3.4f, 0.5f), M_WINDOW, 0.2f);
                    mb.AddBox(new Vector3(px, wy,  10.3f), new Vector3(1.5f, 3.4f, 0.5f), M_WINDOW, 0.2f);
                }

                // Wing connector sealing transition to adjoining wall ends
                mb.AddBox(new Vector3(side * 28.5f, (BaseY + WalkwayY) * 0.5f, 1.2f), new Vector3(14.0f, WalkwayY - BaseY, 17.5f), M_STONE_MAIN, 0.08f);
                mb.AddBox(new Vector3(side * 28.5f, WalkwayY + ParapetHeight * 0.5f, -6.2f), new Vector3(14.0f, ParapetHeight, 2.0f), M_STONE_TRIM, 0.12f);
                mb.AddBox(new Vector3(side * 28.5f, WalkwayY + ParapetHeight * 0.5f,  8.6f), new Vector3(14.0f, ParapetHeight, 1.8f), M_STONE_TRIM, 0.12f);

                var pierCol = go.AddComponent<BoxCollider>();
                pierCol.center = new Vector3(px, (BaseY + 40.5f) * 0.5f, 0f);
                pierCol.size = new Vector3(20.4f, 40.5f - BaseY, 24.4f);

                var wingCol = go.AddComponent<BoxCollider>();
                wingCol.center = new Vector3(side * 28.5f, (BaseY + WalkwayY) * 0.5f, 1.2f);
                wingCol.size = new Vector3(16.0f, WalkwayY - BaseY, 20.0f);
            }

            mb.AddBox(new Vector3(0f, passageH + 7.2f, 0f), new Vector3(passageHalfW * 2f + 2f, 14.4f, 18.8f), M_STONE_MAIN, 0.08f);
            mb.AddBox(new Vector3(0f, passageH + 0.9f, 0f), new Vector3(passageHalfW * 2f + 1.5f, 1.8f, 19.6f), M_STONE_TRIM, 0.10f);
            mb.AddBox(new Vector3(0f, passageH + 14.8f, 0f), new Vector3(passageHalfW * 2f + 3.0f, 1.8f, 20.6f), M_STONE_TRIM, 0.10f);
            mb.AddBox(new Vector3(0f, passageH + 16.9f, -8.8f), new Vector3(passageHalfW * 2f + 2.5f, 2.6f, 2.2f), M_STONE_MAIN, 0.12f);
            mb.AddBox(new Vector3(0f, passageH + 16.9f,  8.8f), new Vector3(passageHalfW * 2f + 2.5f, 2.6f, 2.2f), M_STONE_MAIN, 0.12f);

            for (int sz = -1; sz <= 1; sz += 2)
            {
                float zf = sz * 9.8f;
                mb.AddBox(new Vector3(-passageHalfW - 0.6f, passageH * 0.5f, zf), new Vector3(2.2f, passageH, 1.8f), M_STONE_TRIM, 0.10f);
                mb.AddBox(new Vector3( passageHalfW + 0.6f, passageH * 0.5f, zf), new Vector3(2.2f, passageH, 1.8f), M_STONE_TRIM, 0.10f);
                for (int i = -5; i <= 5; i++)
                {
                    mb.AddBox(new Vector3(i * 2.0f, passageH - 1.2f, sz * 8.2f), new Vector3(0.28f, 2.4f, 0.28f), M_IRON, 0.3f);
                }
                mb.AddBox(new Vector3(0f, passageH - 2.1f, sz * 8.2f), new Vector3(passageHalfW * 2f, 0.34f, 0.36f), M_IRON, 0.3f);
            }

            var lintelCol = go.AddComponent<BoxCollider>();
            lintelCol.center = new Vector3(0f, passageH + 7.2f, 0f);
            lintelCol.size = new Vector3(passageHalfW * 2f + 2f, 14.4f, 18.8f);

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mb.ToMesh($"Shiganshina_{objectName}");
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = palette;
        }

        // ---------------------------------------------------------------------
        // Lightweight Multi-Material Mesh Builder
        // ---------------------------------------------------------------------

        private sealed class MultiMeshBuilder
        {
            private readonly List<Vector3> verts = new List<Vector3>();
            private readonly List<Vector3> norms = new List<Vector3>();
            private readonly List<Vector2> uvs = new List<Vector2>();
            private readonly List<int>[] subTris;

            public MultiMeshBuilder(int submeshCount)
            {
                subTris = new List<int>[submeshCount];
                for (int i = 0; i < submeshCount; i++)
                    subTris[i] = new List<int>();
            }

            public void AddBox(Vector3 center, Vector3 size, int matIndex, float uvScale = 0.1f)
            {
                AddBox(center, size, Quaternion.identity, matIndex, uvScale);
            }

            public void AddBox(Vector3 center, Vector3 size, Quaternion rot, int matIndex, float uvScale = 0.1f)
            {
                Vector3 h = size * 0.5f;
                Vector3[] c =
                {
                    center + rot * new Vector3(-h.x, -h.y, -h.z),
                    center + rot * new Vector3( h.x, -h.y, -h.z),
                    center + rot * new Vector3( h.x,  h.y, -h.z),
                    center + rot * new Vector3(-h.x,  h.y, -h.z),
                    center + rot * new Vector3(-h.x, -h.y,  h.z),
                    center + rot * new Vector3( h.x, -h.y,  h.z),
                    center + rot * new Vector3( h.x,  h.y,  h.z),
                    center + rot * new Vector3(-h.x,  h.y,  h.z),
                };

                AddQuad(c[4], c[5], c[6], c[7], rot * Vector3.forward, matIndex, size.x * uvScale, size.y * uvScale);
                AddQuad(c[1], c[0], c[3], c[2], rot * Vector3.back, matIndex, size.x * uvScale, size.y * uvScale);
                AddQuad(c[5], c[1], c[2], c[6], rot * Vector3.right, matIndex, size.z * uvScale, size.y * uvScale);
                AddQuad(c[0], c[4], c[7], c[3], rot * Vector3.left, matIndex, size.z * uvScale, size.y * uvScale);
                AddQuad(c[7], c[6], c[2], c[3], rot * Vector3.up, matIndex, size.x * uvScale, size.z * uvScale);
                AddQuad(c[0], c[1], c[5], c[4], rot * Vector3.down, matIndex, size.x * uvScale, size.z * uvScale);
            }

            public void AddPyramidRoof(Vector3 baseCenter, float width, float depth, float height, int matIndex)
            {
                float hw = width * 0.5f;
                float hd = depth * 0.5f;
                Vector3 apex = baseCenter + Vector3.up * height;
                Vector3 bl = baseCenter + new Vector3(-hw, 0f, -hd);
                Vector3 br = baseCenter + new Vector3( hw, 0f, -hd);
                Vector3 fr = baseCenter + new Vector3( hw, 0f,  hd);
                Vector3 fl = baseCenter + new Vector3(-hw, 0f,  hd);

                AddTri(fl, fr, apex, Vector3.Cross(fr - fl, apex - fl).normalized, matIndex, 0.12f);
                AddTri(fr, br, apex, Vector3.Cross(br - fr, apex - fr).normalized, matIndex, 0.12f);
                AddTri(br, bl, apex, Vector3.Cross(bl - br, apex - br).normalized, matIndex, 0.12f);
                AddTri(bl, fl, apex, Vector3.Cross(fl - bl, apex - bl).normalized, matIndex, 0.12f);
            }

            public void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, int matIndex, float uLen = 1f, float vLen = 1f)
            {
                int idx = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                Vector3 n = normal.normalized;
                norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);
                uvs.Add(new Vector2(0f, 0f));
                uvs.Add(new Vector2(uLen, 0f));
                uvs.Add(new Vector2(uLen, vLen));
                uvs.Add(new Vector2(0f, vLen));

                var tris = subTris[matIndex];
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
            }

            public void AddTri(Vector3 a, Vector3 b, Vector3 c, Vector3 normal, int matIndex, float uvScale = 0.1f)
            {
                int idx = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                Vector3 n = normal.normalized;
                norms.Add(n); norms.Add(n); norms.Add(n);
                uvs.Add(new Vector2(a.x * uvScale, a.z * uvScale));
                uvs.Add(new Vector2(b.x * uvScale, b.z * uvScale));
                uvs.Add(new Vector2(c.x * uvScale, c.z * uvScale));

                var tris = subTris[matIndex];
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
            }

            public Mesh ToMesh(string meshName)
            {
                var mesh = new Mesh { name = meshName };
                if (verts.Count > 65000)
                    mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;

                mesh.SetVertices(verts);
                mesh.SetNormals(norms);
                mesh.SetUVs(0, uvs);
                mesh.subMeshCount = subTris.Length;
                for (int i = 0; i < subTris.Length; i++)
                    mesh.SetTriangles(subTris[i], i);

                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
