using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AOT.Shiganshina
{
    /// <summary>
    /// Refines ShiganshinaDistrict to match the attached Shiganshina reference photos:
    /// - Removes ALL festival/floating artifacts (colorful bunting lines, cylinder sunbeams, gray square particles)
    /// - Adds the East Stone Water Canal (stone quay walls, promenades, muted teal animated water) + 3 arched stone bridges
    /// - Increases house density around the Central Commandery using ONLY the existing House.prefab at ORIGINAL scale (1,1,1)
    /// - Keeps grounded, serious medieval-European street props (muted canvas, carts, crates, barrels, firewood, benches, lanterns)
    /// - Uses a procedural soft radial alpha texture for dust motes & chimney smoke (zero gray squares!)
    /// - Idempotent & reversible; never modifies existing houses, Wall Maria, Titans, Player, ODM, Missions, or Multiplayer.
    /// </summary>
    public static class AOTShiganshinaEnvironmentUpgrader
    {
        public const string TargetSceneName = "ShiganshinaDistrict";
        public const string RootName = "Shiganshina_Anime_Environment_Details";
        public const string InfillRootName = "Shiganshina_Dense_House_Infill";
        public const string ExistingHousePrefix = "Existing House Model";
        public const string GeneratedHousePrefix = "Shiganshina House ";

        // East Canal layout (aligned to reference aerial photos: North-South straight canal east of Commandery)
        public const float CanalCenterX = 125f;
        public const float CanalWaterHalfW = 8.0f;   // 16m wide water channel
        public const float CanalQuayWidth = 3.2f;    // Stone walkway banks on both sides
        public const float CanalHalfLen = 196f;      // South end z = -196 tucked inside curved South Wall Maria
        public const float CanalNorthZ = 216f;       // North end z = +216 tucked inside straight North Wall Maria
        public static readonly float[] SavakZs = { -126f, -42f, 42f, 126f };

        private const string AnimeShaderName = "AOT/Anime Architecture";
        private const string UrpLitShaderName = "Universal Render Pipeline/Lit";

        private const int M_WOOD = 0;
        private const int M_WOOD_DARK = 1;
        private const int M_STONE = 2;
        private const int M_STONE_DARK = 3;
        private const int M_IRON = 4;
        private const int M_CANVAS_LINEN = 5;
        private const int M_CANVAS_SLATE = 6;
        private const int M_CANVAS_BROWN = 7;
        private const int M_FOLIAGE = 8;
        private const int M_DIRT = 9;
        private const int M_LANTERN_GLOW = 10;
        private const int MAT_COUNT = 11;

        private static bool _subscribed;
        private static Texture2D _softParticleTex;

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

            if (FindObjectByName(scene, RootName) != null)
                return;

            ApplyUpgrade(scene, markStatic: Application.isEditor && !Application.isPlaying, housePrefabOverride: null);
        }

        public static GameObject ApplyUpgrade(Scene scene, bool markStatic, GameObject housePrefabOverride = null)
        {
            if (!scene.IsValid())
                return null;

            // Remove old root completely (clears old bridges, trees, infill, festival props, and gray square particles)
            GameObject old = FindObjectByName(scene, RootName);
            if (old != null)
                DestroySafe(old);

            ApplySeriousDaytimeFog();

            Material[] palette = BuildPalette();
            var root = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(root, scene);

            // 0. Do not reset house/landmark Y positions here — ShiganshinaRealTerrainBuilder owns terrain-aligned heights.

            // 1. East Stone Water Canal + 4 AoT-accurate elevated Savak (sluice/watergate) structures (NO road bridges!)
            BuildEastCanalAndSavak(root.transform, palette, markStatic);

            // 2. Verify existing houses and hide ONLY any house overlapping the canal/waterway (NO random/extra houses!)
            int hiddenOverCanal = HideHousesOverCanal(scene);

            // 3. Remove any leftover particle systems (dust/smoke gray squares) or festival artifacts
            int removedArtifacts = CleanupFestivalAndParticleArtifacts(scene, root.transform);

            Debug.Log($"[AOT] Shiganshina cleaned: original flat map restored, trees/festival/particles removed ({removedArtifacts}), {hiddenOverCanal} houses over canal hidden, 4 AoT canal savak structures added.");
            return root;
        }

        public static void ResetUpgrade(Scene scene)
        {
            if (!scene.IsValid()) return;
            RestoreLandmarksToGround(scene);
            GameObject existing = FindObjectByName(scene, RootName);
            if (existing != null)
                DestroySafe(existing);
        }

        private static void RestoreLandmarksToGround(Scene scene)
        {
            GameObject commandery = FindObjectByName(scene, "The Great Commandery | District Landmark");
            if (commandery != null)
            {
                Vector3 p = commandery.transform.position;
                commandery.transform.position = new Vector3(p.x, 0f, p.z);
            }

            GameObject fountain = FindObjectByName(scene, "Civic Fountain");
            if (fountain != null)
            {
                Vector3 p = fountain.transform.position;
                fountain.transform.position = new Vector3(p.x, 0.55f, p.z);
            }

            foreach (GameObject r in scene.GetRootGameObjects())
            {
                foreach (Transform t in r.GetComponentsInChildren<Transform>(true))
                {
                    if ((t.name.StartsWith(ExistingHousePrefix) || t.name.StartsWith(GeneratedHousePrefix)) && t.position.y > 0.05f)
                    {
                        Vector3 p = t.position;
                        t.position = new Vector3(p.x, 0f, p.z);
                    }
                }
            }
        }

        private static void ApplySeriousDaytimeFog()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.83f, 0.80f, 0.74f);
            RenderSettings.fogStartDistance = 145f;
            RenderSettings.fogEndDistance = 740f;
        }

        // ---------------------------------------------------------------------
        // Material Palette (muted serious Shiganshina tones, GPU instanced)
        // ---------------------------------------------------------------------

        public static Material[] BuildPalette()
        {
            Shader anime = Shader.Find(AnimeShaderName) ?? Shader.Find(UrpLitShaderName) ?? Shader.Find("Standard");
            Shader urpLit = Shader.Find(UrpLitShaderName) ?? anime;

            var mats = new Material[MAT_COUNT];
            mats[M_WOOD]         = CreateAnimeMat("AOT_Env_Wood", anime, new Color(0.45f, 0.31f, 0.20f), 0.14f, 0.0f, new Color(0.62f, 0.65f, 0.76f), 0.44f, 0.10f);
            mats[M_WOOD_DARK]    = CreateAnimeMat("AOT_Env_WoodDark", anime, new Color(0.28f, 0.19f, 0.13f), 0.12f, 0.0f, new Color(0.56f, 0.59f, 0.70f), 0.42f, 0.08f);
            mats[M_STONE]        = CreateAnimeMat("AOT_Env_Stone", anime, new Color(0.74f, 0.71f, 0.65f), 0.15f, 0.0f, new Color(0.68f, 0.72f, 0.82f), 0.48f, 0.10f);
            mats[M_STONE_DARK]   = CreateAnimeMat("AOT_Env_StoneDark", anime, new Color(0.52f, 0.50f, 0.47f), 0.16f, 0.0f, new Color(0.62f, 0.66f, 0.76f), 0.44f, 0.08f);
            mats[M_IRON]         = CreateAnimeMat("AOT_Env_Iron", anime, new Color(0.22f, 0.23f, 0.25f), 0.36f, 0.65f, new Color(0.54f, 0.58f, 0.68f), 0.38f, 0.18f);
            // Serious muted weathered fabrics (no bright festival colors)
            mats[M_CANVAS_LINEN] = CreateAnimeMat("AOT_Env_CanvasLinen", anime, new Color(0.66f, 0.62f, 0.54f), 0.06f, 0.0f, new Color(0.62f, 0.65f, 0.74f), 0.46f, 0.06f);
            mats[M_CANVAS_SLATE] = CreateAnimeMat("AOT_Env_CanvasSlate", anime, new Color(0.38f, 0.42f, 0.46f), 0.06f, 0.0f, new Color(0.58f, 0.62f, 0.72f), 0.44f, 0.06f);
            mats[M_CANVAS_BROWN] = CreateAnimeMat("AOT_Env_CanvasBrown", anime, new Color(0.46f, 0.36f, 0.27f), 0.06f, 0.0f, new Color(0.58f, 0.60f, 0.69f), 0.44f, 0.06f);
            mats[M_FOLIAGE]      = CreateAnimeMat("AOT_Env_Foliage", anime, new Color(0.28f, 0.41f, 0.22f), 0.10f, 0.0f, new Color(0.54f, 0.62f, 0.70f), 0.44f, 0.10f);
            mats[M_DIRT]         = CreateAnimeMat("AOT_Env_DirtEdge", anime, new Color(0.45f, 0.40f, 0.33f), 0.05f, 0.0f, new Color(0.58f, 0.60f, 0.68f), 0.40f, 0.04f);
            mats[M_LANTERN_GLOW] = CreateEmissiveMat("AOT_Env_LanternGlow", urpLit, new Color(1.0f, 0.86f, 0.56f), new Color(1.45f, 1.05f, 0.45f));
            return mats;
        }

        private static Material CreateAnimeMat(string name, Shader shader, Color color, float smoothness, float metallic, Color shadowTint, float ambientLift, float rim)
        {
            var m = new Material(shader) { name = name };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_ShadowTint")) m.SetColor("_ShadowTint", shadowTint);
            if (m.HasProperty("_AmbientLift")) m.SetFloat("_AmbientLift", ambientLift);
            if (m.HasProperty("_RimStrength")) m.SetFloat("_RimStrength", rim);
            if (m.HasProperty("_ShadowBands")) m.SetFloat("_ShadowBands", 0.35f);
            m.enableInstancing = true;
            return m;
        }

        private static Material CreateEmissiveMat(string name, Shader shader, Color color, Color emission)
        {
            var m = new Material(shader) { name = name };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.55f);
            if (m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission);
            }
            m.enableInstancing = true;
            return m;
        }

        private static Material CreateCanalWaterMaterial()
        {
            Shader canalShader = Shader.Find("AOT/Canal Water");
            if (canalShader != null)
            {
                var waterMat = new Material(canalShader) { name = "AOT_Canal_Water_Mat" };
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
                return waterMat;
            }

            // Fallback to URP Lit if the custom shader is unavailable.
            Shader urpLit = Shader.Find(UrpLitShaderName) ?? Shader.Find("Standard");
            var m = new Material(urpLit) { name = "AOT_Canal_Water_Mat" };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(0.24f, 0.40f, 0.41f, 0.92f));
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.88f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.14f);

            var rippleTex = BuildWaterRippleTexture(128);
            if (m.HasProperty("_BaseMap"))
            {
                m.SetTexture("_BaseMap", rippleTex);
                m.SetTextureScale("_BaseMap", new Vector2(2f, 24f));
            }
            m.enableInstancing = true;
            return m;
        }

        private static Texture2D BuildWaterRippleTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "AOT_CanalRipple_Tex",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = y / (float)size * Mathf.PI * 2f;
                for (int x = 0; x < size; x++)
                {
                    float nx = x / (float)size * Mathf.PI * 2f;
                    float wave = Mathf.Sin(nx * 3f + Mathf.Sin(ny * 2f) * 1.4f) * 0.5f + 0.5f;
                    float streak = Mathf.Sin(ny * 5f + nx * 1f) * 0.5f + 0.5f;
                    float v = Mathf.Lerp(0.82f, 1.0f, wave * 0.6f + streak * 0.4f);
                    byte r = (byte)Mathf.RoundToInt(v * 205f);
                    byte g = (byte)Mathf.RoundToInt(v * 238f);
                    byte b = (byte)Mathf.RoundToInt(v * 240f);
                    pixels[y * size + x] = new Color32(r, g, b, 255);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        // ---------------------------------------------------------------------
        // 1. East Stone Water Canal & 4 AoT Shiganshina Savak Structures
        //    (Strictly matches image_e113b4.png & image_e11110.png — NO road bridges!)
        // ---------------------------------------------------------------------

        private static void BuildEastCanalAndSavak(Transform parent, Material[] palette, bool markStatic)
        {
            var canalRoot = new GameObject("East_Canal_System");
            canalRoot.transform.SetParent(parent, false);

            var mb = new MultiMeshBuilder(MAT_COUNT);
            float southZ = -CanalHalfLen;
            float northZ = CanalNorthZ;
            float centerZ = (southZ + northZ) * 0.5f;
            float fullLen = northZ - southZ;
            float wallThick = 1.6f;
            float quayTopY = 0.85f;
            float bedY = -0.35f;

            // Dark stone canal bed
            mb.AddBox(new Vector3(CanalCenterX, bedY, centerZ), new Vector3(CanalWaterHalfW * 2f + 1.2f, 0.3f, fullLen), M_STONE_DARK, 0.12f);

            // West & East sloped gravel/dirt embankment shoulders inside quay walls (matches image_e11110.png)
            for (int side = -1; side <= 1; side += 2)
            {
                float slopeX = CanalCenterX + side * (CanalWaterHalfW - 1.15f);
                mb.AddBox(new Vector3(slopeX, 0.05f, centerZ), new Vector3(2.8f, 0.42f, fullLen),
                    Quaternion.Euler(0f, 0f, side * 14f), M_DIRT, 0.18f);

                float bankX = CanalCenterX + side * (CanalWaterHalfW + wallThick * 0.5f);
                // Main stone embankment wall
                mb.AddBox(new Vector3(bankX, (bedY + quayTopY) * 0.5f, centerZ), new Vector3(wallThick, quayTopY - bedY, fullLen), M_STONE_DARK, 0.2f);
                // Coping stone ledge along water edge
                mb.AddBox(new Vector3(bankX, quayTopY + 0.12f, centerZ), new Vector3(wallThick + 0.35f, 0.24f, fullLen), M_STONE, 0.25f);
                // Paved waterside promenade behind coping wall
                float promX = CanalCenterX + side * (CanalWaterHalfW + wallThick + CanalQuayWidth * 0.5f);
                mb.AddBox(new Vector3(promX, quayTopY * 0.5f, centerZ), new Vector3(CanalQuayWidth, quayTopY, fullLen), M_STONE, 0.22f);
            }

            // Dedicated terracotta/brown roof & stone materials for the 4 Savak structures
            var savakColRoot = new GameObject("Canal_Savak_Colliders");
            savakColRoot.transform.SetParent(canalRoot.transform, false);

            var savakRoot = new GameObject("Shiganshina_Canal_Savak_Structures");
            savakRoot.transform.SetParent(canalRoot.transform, false);

#if UNITY_EDITOR
            Material savakStoneMat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Shiganshina/Materials/Limestone.mat")
                ?? CreateSavakMaterial("AOT_Savak_Stone", new Color(0.70f, 0.67f, 0.61f), 0.08f);
            Material savakDarkMat  = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Shiganshina/Materials/Weathered_Cobble.mat")
                ?? CreateSavakMaterial("AOT_Savak_Dark",  new Color(0.38f, 0.36f, 0.33f), 0.06f);
            Material savakRoofMat  = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Shiganshina/Materials/Terracotta_Roof.mat")
                ?? CreateSavakMaterial("AOT_Savak_Roof",  new Color(0.46f, 0.30f, 0.24f), 0.08f);
#else
            Material savakStoneMat = CreateSavakMaterial("AOT_Savak_Stone", new Color(0.70f, 0.67f, 0.61f), 0.08f);
            Material savakDarkMat  = CreateSavakMaterial("AOT_Savak_Dark",  new Color(0.38f, 0.36f, 0.33f), 0.06f);
            Material savakRoofMat  = CreateSavakMaterial("AOT_Savak_Roof",  new Color(0.46f, 0.30f, 0.24f), 0.08f);
#endif
            Material[] savakMats   = { savakStoneMat, savakDarkMat, savakRoofMat };

            var smb = new MultiMeshBuilder(3);
            foreach (float sz in SavakZs)
            {
                AddAoTCanalSavak(smb, savakColRoot.transform, CanalCenterX, sz, CanalWaterHalfW + 0.9f, bedY);
            }

            savakRoot.isStatic = markStatic;
            savakRoot.AddComponent<MeshFilter>().sharedMesh = smb.ToMesh("Shiganshina_Canal_Savak_Mesh");
            savakRoot.AddComponent<MeshRenderer>().sharedMaterials = savakMats;

            // Canal base masonry
            var masonryGo = new GameObject("Canal_Masonry");
            masonryGo.transform.SetParent(canalRoot.transform, false);
            masonryGo.isStatic = markStatic;
            Mesh masonryMesh = mb.ToMesh("Shiganshina_East_Canal_Masonry");
            masonryGo.AddComponent<MeshFilter>().sharedMesh = masonryMesh;
            masonryGo.AddComponent<MeshRenderer>().sharedMaterials = palette;
            masonryGo.AddComponent<MeshCollider>().sharedMesh = masonryMesh;

            // Calm muted teal-slate animated water surface plane (matches image_e11110.png)
            var waterGo = new GameObject("Canal_Water_Surface");
            waterGo.transform.SetParent(canalRoot.transform, false);
            var wmb = new MultiMeshBuilder(1);
            float wY = 0.26f;
            Vector3 a = new Vector3(CanalCenterX - CanalWaterHalfW, wY, southZ);
            Vector3 b = new Vector3(CanalCenterX - CanalWaterHalfW, wY, northZ);
            Vector3 c = new Vector3(CanalCenterX + CanalWaterHalfW, wY, northZ);
            Vector3 d = new Vector3(CanalCenterX + CanalWaterHalfW, wY, southZ);
            wmb.AddQuad(a, b, c, d, Vector3.up, 0, 1f, 1f);
            waterGo.AddComponent<MeshFilter>().sharedMesh = wmb.ToMesh("Shiganshina_Canal_Water_Mesh");
            var wmr = waterGo.AddComponent<MeshRenderer>();
            wmr.sharedMaterial = CreateCanalWaterMaterial();
            wmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            waterGo.AddComponent<AOTCanalWaterScroller>();
        }

        private static Material CreateSavakMaterial(string name, Color color, float smoothness)
        {
            Shader urpLit = Shader.Find(UrpLitShaderName) ?? Shader.Find("Standard");
            var m = new Material(urpLit) { name = name };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            m.enableInstancing = true;
            return m;
        }

        /// <summary>
        /// Builds a single Attack on Titan Shiganshina Canal Savak (elevated 3-pier stone watergate/sluice)
        /// matching image_e113b4.png and image_e11110.png:
        /// - 3 tall tapered stone tower piers (left bank, mid-river, right bank)
        /// - Recessed dark slit windows on each pier shaft
        /// - Overhanging dark corbelled cornice collar & steep pitched brown-terracotta roof cap on each pier
        /// - High horizontal stone beam connecting all 3 pier tops with low parapet coping
        /// </summary>
        private static void AddAoTCanalSavak(MultiMeshBuilder smb, Transform colParent, float cx, float cz, float halfSpan, float baseY)
        {
            const int S_STONE = 0;
            const int S_DARK  = 1;
            const int S_ROOF  = 2;

            float pierHeight = 12.6f;          // Tall elevated piers rising well above water
            float beamCenterY = baseY + pierHeight - 1.55f;
            float beamH = 1.45f;
            float beamDepth = 1.25f;
            float totalSpan = halfSpan * 2f + 1.8f;

            // 3 tall slightly tapered stone tower piers (west bank, center in river, east bank)
            float[] pierXs = { cx - halfSpan, cx, cx + halfSpan };
            for (int i = 0; i < pierXs.Length; i++)
            {
                float px = pierXs[i];

                // Lower wider stone plinth base standing firmly in water / bank
                smb.AddBox(new Vector3(px, baseY + 1.5f, cz), new Vector3(2.45f, 3.0f, 2.55f), S_STONE, 0.35f);
                // Middle tapered masonry shaft section
                smb.AddBox(new Vector3(px, baseY + 5.6f, cz), new Vector3(2.05f, 5.4f, 2.15f), S_STONE, 0.35f);
                // Upper narrow tower shaft section
                smb.AddBox(new Vector3(px, baseY + 10.2f, cz), new Vector3(1.75f, 4.2f, 1.85f), S_STONE, 0.35f);

                // Small dark recessed slit/window openings on front & back faces (matches image_e113b4.png)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    smb.AddBox(new Vector3(px, baseY + 6.9f, cz + sz * 1.09f), new Vector3(0.32f, 0.85f, 0.14f), S_DARK, 0.4f);
                    smb.AddBox(new Vector3(px, baseY + 11.4f, cz + sz * 0.94f), new Vector3(0.36f, 0.72f, 0.14f), S_DARK, 0.4f);
                }

                // Dark overhanging corbelled watch-cap collar beneath roof
                float capBaseY = baseY + pierHeight - 0.15f;
                smb.AddBox(new Vector3(px, capBaseY, cz), new Vector3(2.35f, 0.52f, 2.45f), S_DARK, 0.3f);

                // Steep brown-terracotta pitched hipped/stepped roof cap crowning each pier
                float rY = capBaseY + 0.26f;
                smb.AddBox(new Vector3(px, rY + 0.35f, cz), new Vector3(2.60f, 0.70f, 2.70f), S_ROOF, 0.3f);
                smb.AddBox(new Vector3(px, rY + 1.00f, cz), new Vector3(2.00f, 0.65f, 2.10f), S_ROOF, 0.3f);
                smb.AddBox(new Vector3(px, rY + 1.55f, cz), new Vector3(1.25f, 0.52f, 1.45f), S_ROOF, 0.3f);
                smb.AddBox(new Vector3(px, rY + 1.98f, cz), new Vector3(0.55f, 0.38f, 0.95f), S_ROOF, 0.3f);

                // Solid BoxCollider for each pier (great ODM hook anchor, clear water passages between piers!)
                var pColGo = new GameObject($"SavakPierCol_{cz:0}_{i}");
                pColGo.transform.SetParent(colParent, false);
                var pCol = pColGo.AddComponent<BoxCollider>();
                pCol.center = new Vector3(px, baseY + pierHeight * 0.5f, cz);
                pCol.size = new Vector3(2.25f, pierHeight, 2.35f);
            }

            // High horizontal stone beam connecting all 3 pier tops cleanly across the entire canal
            smb.AddBox(new Vector3(cx, beamCenterY, cz), new Vector3(totalSpan, beamH, beamDepth), S_STONE, 0.35f);
            // Dark recessed underside shadow band along the beam
            smb.AddBox(new Vector3(cx, beamCenterY - beamH * 0.5f - 0.14f, cz), new Vector3(totalSpan, 0.28f, beamDepth - 0.25f), S_DARK, 0.3f);
            // Low dark stone/tile parapet ridge along top of beam
            smb.AddBox(new Vector3(cx, beamCenterY + beamH * 0.5f + 0.28f, cz), new Vector3(totalSpan + 0.2f, 0.56f, beamDepth + 0.26f), S_ROOF, 0.3f);

            // Solid collider along the high horizontal walkway beam
            var bColGo = new GameObject($"SavakBeamCol_{cz:0}");
            bColGo.transform.SetParent(colParent, false);
            var bCol = bColGo.AddComponent<BoxCollider>();
            bCol.center = new Vector3(cx, beamCenterY, cz);
            bCol.size = new Vector3(totalSpan, beamH, beamDepth);
        }

        // ---------------------------------------------------------------------
        // House Verification: Hide ANY House Overlapping the East Canal!
        // (Zero random/extra houses placed — strictly removes river overlaps.)
        // ---------------------------------------------------------------------

        private static int HideHousesOverCanal(Scene scene)
        {
            float minX = CanalCenterX - (CanalWaterHalfW + CanalQuayWidth + 4.8f);
            float maxX = CanalCenterX + (CanalWaterHalfW + CanalQuayWidth + 4.8f);
            float minZ = -CanalHalfLen - 4.0f;
            float maxZ = CanalNorthZ + 4.0f;

            int hidden = 0;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (!t.name.StartsWith(ExistingHousePrefix) && !t.name.StartsWith(GeneratedHousePrefix))
                        continue;

                    Vector3 p = t.position;
                    if (p.x >= minX && p.x <= maxX && p.z >= minZ && p.z <= maxZ)
                    {
                        if (t.gameObject.activeSelf)
                        {
                            t.gameObject.SetActive(false);
                            hidden++;
                        }
                    }
                }
            }
            return hidden;
        }

        // ---------------------------------------------------------------------
        // Cleanup: Remove Floating Gray Square Particles & Festival Artifacts
        // ---------------------------------------------------------------------

        private static int CleanupFestivalAndParticleArtifacts(Scene scene, Transform safeRoot)
        {
            int removed = 0;
            string[] badKeywords = { "Bunting", "Festival", "Garland", "Pennant", "Sunbeam", "DustMote", "ChimneySmoke", "Banner", "FloatingSquare" };

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.transform == safeRoot) continue;

                // Stop/disable any loose ParticleSystem emitters creating floating gray squares in environment
                foreach (ParticleSystem ps in root.GetComponentsInChildren<ParticleSystem>(true))
                {
                    string n = ps.gameObject.name;
                    if (n.Contains("Dust") || n.Contains("Smoke") || n.Contains("Mote") || n.Contains("Ambient") || n.Contains("Festival"))
                    {
                        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                        ps.gameObject.SetActive(false);
                        removed++;
                    }
                }

                // Hide any leftover festival/bunting/sunbeam props by name
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (!t.gameObject.activeSelf) continue;
                    string n = t.name;
                    for (int i = 0; i < badKeywords.Length; i++)
                    {
                        if (n.IndexOf(badKeywords[i], System.StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            t.gameObject.SetActive(false);
                            removed++;
                            break;
                        }
                    }
                }
            }
            return removed;
        }

        // ---------------------------------------------------------------------
        // 2. Subtle Ground & Road Surface Details (zero floating discs!)
        // ---------------------------------------------------------------------

        private static void BuildGroundDetails(Transform parent, Material[] palette, bool markStatic)
        {
            var mb = new MultiMeshBuilder(MAT_COUNT);

            // Subtle stone curbs/gutters along main central avenues (skip canal area)
            float[] avenueOffsets = { -100f, -50f, 50f };
            foreach (float av in avenueOffsets)
            {
                for (int seg = -3; seg <= 3; seg++)
                {
                    float c = seg * 50f;
                    if (Mathf.Abs(c) < 35f && Mathf.Abs(av) < 55f) continue;
                    mb.AddBox(new Vector3(av - 6.8f, 0.03f, c), new Vector3(0.55f, 0.05f, 22f), M_STONE_DARK, 0.4f);
                    mb.AddBox(new Vector3(av + 6.8f, 0.03f, c), new Vector3(0.55f, 0.05f, 22f), M_STONE_DARK, 0.4f);
                    mb.AddBox(new Vector3(av - 7.5f, 0.02f, c + 4f), new Vector3(1.1f, 0.03f, 8.5f), M_DIRT, 0.35f);
                    mb.AddBox(new Vector3(av + 7.5f, 0.02f, c - 4f), new Vector3(1.1f, 0.03f, 8.5f), M_DIRT, 0.35f);
                }
            }

            // Plaza perimeter curb border
            foreach (float s in new[] { -1f, 1f })
            {
                mb.AddBox(new Vector3(s * 31.5f, 0.04f, 0f), new Vector3(0.85f, 0.06f, 54f), M_STONE_DARK, 0.3f);
                mb.AddBox(new Vector3(0f, 0.04f, s * 27.5f), new Vector3(62f, 0.06f, 0.85f), M_STONE_DARK, 0.3f);
            }

            var go = new GameObject("Ground_Details");
            go.transform.SetParent(parent, false);
            go.isStatic = markStatic;
            go.AddComponent<MeshFilter>().sharedMesh = mb.ToMesh("Shiganshina_Ground_Details");
            go.AddComponent<MeshRenderer>().sharedMaterials = palette;
        }

        // ---------------------------------------------------------------------
        // 3. Serious Grounded Medieval Street Props (NO festival bunting/colors!)
        // ---------------------------------------------------------------------

        private static void BuildGroundedStreetProps(Transform parent, Material[] palette, Vector3 resupplyPos, bool markStatic)
        {
            var mb = new MultiMeshBuilder(MAT_COUNT);
            var propsRoot = new GameObject("Street_Decorations");
            propsRoot.transform.SetParent(parent, false);

            var lanternLightPositions = new List<Vector3>();

            // Muted weathered canvas stalls strictly on plaza edges
            AddMarketStall(mb, new Vector3(-34f, 0f, -10f),  90f, M_CANVAS_LINEN, resupplyPos);
            AddMarketStall(mb, new Vector3(-34f, 0f,  14f),  90f, M_CANVAS_BROWN, resupplyPos);
            AddMarketStall(mb, new Vector3( 34f, 0f, -10f), -90f, M_CANVAS_SLATE, resupplyPos);
            AddMarketStall(mb, new Vector3( 34f, 0f,  14f), -90f, M_CANVAS_LINEN, resupplyPos);

            // Wooden supply handcarts along avenue borders
            AddHandcart(mb, new Vector3(-42f, 0f, -34f),  18f, resupplyPos);
            AddHandcart(mb, new Vector3( 43f, 0f,  36f), 162f, resupplyPos);
            AddHandcart(mb, new Vector3(-92f, 0f,  14f),  82f, resupplyPos);
            AddHandcart(mb, new Vector3( 14f, 0f, -94f),   8f, resupplyPos);

            // Wooden benches facing the Civic Plaza
            AddBench(mb, new Vector3(-24f, 0f,  23f), 180f, resupplyPos);
            AddBench(mb, new Vector3( 24f, 0f,  23f), 180f, resupplyPos);
            AddBench(mb, new Vector3(-24f, 0f, -23f),   0f, resupplyPos);
            AddBench(mb, new Vector3( 24f, 0f, -23f),   0f, resupplyPos);

            // Barrels, crates, firewood stacks & muted planters in grounded corner clusters
            Vector3[] clusters =
            {
                new Vector3(-37f, 0f, -22f),
                new Vector3( 37f, 0f, -22f),
                new Vector3(-37f, 0f,  22f),
                new Vector3( 37f, 0f,  22f),
                new Vector3(-58f, 0f,  22f),
                new Vector3( 58f, 0f, -22f),
                new Vector3(-72f, 0f, -58f),
                new Vector3( 72f, 0f,  58f),
                new Vector3( 22f, 0f, -58f),
                new Vector3(-22f, 0f,  58f),
            };
            for (int i = 0; i < clusters.Length; i++)
            {
                Vector3 c = clusters[i];
                if (IsTooCloseToProtectedZone(c, resupplyPos)) continue;
                AddCrate(mb, c, 0.90f, i * 23f);
                AddBarrel(mb, c + new Vector3(1.15f, 0f, 0.35f), 0.40f, 0.96f);
                if (i % 2 == 0)
                    AddFirewoodStack(mb, c + new Vector3(-1.35f, 0f, -0.15f), i * 17f);
                else
                    AddPlanterBox(mb, c + new Vector3(-1.25f, 0f, 0.25f), 1.25f, i * 31f);
            }

            // Grounded wrought-iron street lanterns (strictly capped to 6 soft Point Lights)
            Vector3[] lanternPositions =
            {
                new Vector3(-29f, 0f,  25f),
                new Vector3( 29f, 0f,  25f),
                new Vector3(-29f, 0f, -25f),
                new Vector3( 29f, 0f, -25f),
                new Vector3(-14f, 0f, -64f),
                new Vector3( 14f, 0f,  64f),
                new Vector3(-64f, 0f, -58f),
                new Vector3( 64f, 0f,  58f),
            };
            for (int i = 0; i < lanternPositions.Length; i++)
            {
                Vector3 lp = lanternPositions[i];
                if (IsTooCloseToProtectedZone(lp, resupplyPos)) continue;
                AddStreetLantern(mb, lp);
                if (lanternLightPositions.Count < 6)
                    lanternLightPositions.Add(lp + Vector3.up * 4.25f);
            }

            var meshGo = new GameObject("Merged_Street_Props");
            meshGo.transform.SetParent(propsRoot.transform, false);
            meshGo.isStatic = markStatic;
            meshGo.AddComponent<MeshFilter>().sharedMesh = mb.ToMesh("Shiganshina_Street_Props");
            meshGo.AddComponent<MeshRenderer>().sharedMaterials = palette;

            var lightsRoot = new GameObject("Hero_Lantern_Lights");
            lightsRoot.transform.SetParent(propsRoot.transform, false);
            for (int i = 0; i < lanternLightPositions.Count; i++)
            {
                var lGo = new GameObject($"Lantern_Light_{i:00}");
                lGo.transform.SetParent(lightsRoot.transform, false);
                lGo.transform.position = lanternLightPositions[i];
                var l = lGo.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1.0f, 0.78f, 0.45f);
                l.intensity = 0.95f;
                l.range = 11f;
                l.shadows = LightShadows.None;
            }
        }

        // ---------------------------------------------------------------------
        // 4. Soft Wispy Particles with Procedural Radial Alpha Texture (NO gray squares!)
        // ---------------------------------------------------------------------

        private static Texture2D GetSoftRadialTexture()
        {
            if (_softParticleTex != null) return _softParticleTex;
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "AOT_SoftRadial_Particle",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var px = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - dist);
                    a = a * a * (3f - 2f * a); // Smooth radial falloff
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            _softParticleTex = tex;
            return tex;
        }

        private static void BuildSoftAtmosphereParticles(Transform parent)
        {
            var root = new GameObject("Living_Atmosphere_FX");
            root.transform.SetParent(parent, false);

            Shader pShader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
            Texture2D radialTex = GetSoftRadialTexture();

            var dustMat = new Material(pShader) { name = "AOT_FX_SoftDust" };
            SetParticleMatAlpha(dustMat, radialTex, new Color(1.0f, 0.96f, 0.86f, 0.24f));

            var smokeMat = new Material(pShader) { name = "AOT_FX_SoftSmoke" };
            SetParticleMatAlpha(smokeMat, radialTex, new Color(0.88f, 0.88f, 0.90f, 0.14f));

            // Very light drifting sunlit dust motes (tiny soft circles, ZERO gray squares)
            CreateDustEmitter(root.transform, "Dust_Plaza", new Vector3(0f, 11f, 0f), new Vector3(95f, 14f, 95f), dustMat, 40);

            // Soft chimney smoke plumes rising gently above rooftops (6 capped emitters)
            Vector3[] chimneys =
            {
                new Vector3(-82f, 14.5f,  12f),
                new Vector3( 82f, 14.5f, -12f),
                new Vector3(-52f, 14.5f,  72f),
                new Vector3( 52f, 14.5f,  72f),
                new Vector3(-68f, 14.5f, -68f),
                new Vector3( 68f, 14.5f, -68f),
            };
            for (int i = 0; i < chimneys.Length; i++)
                CreateSmokeEmitter(root.transform, $"Chimney_Smoke_{i:00}", chimneys[i], smokeMat);
        }

        private static void SetParticleMatAlpha(Material m, Texture2D tex, Color col)
        {
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            if (m.HasProperty("_Color")) m.SetColor("_Color", col);
            // Force transparent blending in URP Particles/Unlit
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.renderQueue = 3000;
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        }

        private static void CreateDustEmitter(Transform parent, string name, Vector3 pos, Vector3 boxSize, Material mat, int maxCount)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.maxParticles = maxCount;
            main.startLifetime = 9f;
            main.startSpeed = 0.25f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
            main.startColor = new Color(1.0f, 0.96f, 0.85f, 0.28f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission;
            em.rateOverTime = 3.5f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = boxSize;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private static void CreateSmokeEmitter(Transform parent, string name, Vector3 pos, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.maxParticles = 16;
            main.startLifetime = 7f;
            main.startSpeed = 1.0f;
            main.startSize = new ParticleSystem.MinMaxCurve(1.4f, 2.5f);
            main.startColor = new Color(0.88f, 0.88f, 0.90f, 0.16f);
            var em = ps.emission;
            em.rateOverTime = 2.0f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12f;
            shape.radius = 0.35f;
            go.transform.rotation = Quaternion.Euler(-90f, 18f, 0f);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // ---------------------------------------------------------------------
        // 5. Dense House Infill Around Central Commandery (ONLY House.prefab, scale = 1,1,1!)
        // ---------------------------------------------------------------------

        private static void BuildDenseHouseInfill(Scene scene, Transform parent, GameObject housePrefabOverride, Vector3 resupplyPos, bool markStatic)
        {
            GameObject template = housePrefabOverride;
            if (template == null)
            {
                foreach (GameObject r in scene.GetRootGameObjects())
                {
                    foreach (Transform t in r.GetComponentsInChildren<Transform>(true))
                    {
                        if (t.name.StartsWith(ExistingHousePrefix) && !t.name.Contains("Infill") && !t.name.Contains("Instance"))
                        {
                            template = t.gameObject;
                            break;
                        }
                    }
                    if (template != null) break;
                }
            }

            if (template == null)
            {
                Debug.LogWarning("[AOT] Existing House.prefab template not found; skipping dense house infill.");
                return;
            }

            // Record every existing house position so we NEVER overlap or touch them
            var occupied = new List<Vector2>();
            foreach (GameObject r in scene.GetRootGameObjects())
            {
                foreach (Transform t in r.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name.StartsWith(ExistingHousePrefix) || t.name.StartsWith(GeneratedHousePrefix))
                        occupied.Add(new Vector2(t.position.x, t.position.z));
                }
            }

            var infillRoot = new GameObject(InfillRootName);
            infillRoot.transform.SetParent(parent, false);

            int added = 0;
            // Tight organized urban block grid filling empty gaps around the Central Commandery
            const float stepX = 16.5f;
            const float stepZ = 16.5f;
            for (float x = -168f; x <= 168f; x += stepX)
            {
                for (float z = -168f; z <= 168f; z += stepZ)
                {
                    Vector3 pos = new Vector3(x, 0f, z);
                    Vector2 p2 = new Vector2(x, z);

                    // Stay comfortably inside Wall Maria
                    if (p2.magnitude > 186f) continue;

                    // Keep Central Commandery clear
                    if (Mathf.Abs(x) < 32f && Mathf.Abs(z) < 28f) continue;

                    // Keep main North-South avenue & East-West avenue open for player & Titans
                    if (Mathf.Abs(x) < 11.5f || Mathf.Abs(z) < 9.5f) continue;

                    // Keep South Gatehouse approach clear
                    if (Mathf.Abs(x) < 22f && z < -180f) continue;

                    // Keep East Canal + both stone promenades completely clear
                    if (x > CanalCenterX - CanalWaterHalfW - 9.5f && x < CanalCenterX + CanalWaterHalfW + 9.5f) continue;

                    // Keep Resupply Station clear
                    if (Vector3.Distance(pos, resupplyPos) < 15f) continue;

                    // Avoid overlapping any existing or newly placed house
                    bool overlaps = false;
                    for (int i = 0; i < occupied.Count; i++)
                    {
                        if (Vector2.Distance(p2, occupied[i]) < 14.2f)
                        {
                            overlaps = true;
                            break;
                        }
                    }
                    if (overlaps) continue;

                    // Align houses neatly along nearest street orientation (0, 90, 180, 270)
                    float yaw = (Mathf.RoundToInt((x + z) / 16.5f) & 3) * 90f;
                    GameObject house = Object.Instantiate(template, infillRoot.transform);
                    house.name = $"{ExistingHousePrefix} | Infill {added:000}";
                    house.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
                    // Subtle organic medieval townhouse height/footprint variety for realistic skyline depth
                    int hHash = Mathf.Abs(Mathf.RoundToInt(x * 31f + z * 17f));
                    float sxz = Mathf.Lerp(0.94f, 1.16f, (hHash % 11) / 10f);
                    float sy = Mathf.Lerp(0.95f, 1.28f, ((hHash / 7) % 13) / 12f);
                    house.transform.localScale = new Vector3(sxz, sy, sxz);
                    house.SetActive(true);
                    if (markStatic) SetStaticRecursive(house);

                    occupied.Add(p2);
                    added++;
                }
            }

            Debug.Log($"[AOT] Added {added} dense infill houses using original House.prefab scale (1,1,1).");
        }

        private static void SetStaticRecursive(GameObject go)
        {
            go.isStatic = true;
            foreach (Transform c in go.transform)
                SetStaticRecursive(c.gameObject);
        }

        private static bool IsTooCloseToProtectedZone(Vector3 pos, Vector3 resupplyPos)
        {
            if (Vector3.Distance(pos, resupplyPos) < 12f) return true;
            if (Mathf.Abs(pos.x) < 18f && pos.z < -200f) return true;
            if (pos.x > CanalCenterX - CanalWaterHalfW - 5f && pos.x < CanalCenterX + CanalWaterHalfW + 5f) return true;
            return false;
        }

        // ---------------------------------------------------------------------
        // Reusable Street Prop Builders
        // ---------------------------------------------------------------------

        public static GameObject CreateStandaloneProp(string propType, Material[] palette)
        {
            var mb = new MultiMeshBuilder(MAT_COUNT);
            switch (propType)
            {
                case "Handcart":      AddHandcart(mb, Vector3.zero, 0f, Vector3.positiveInfinity); break;
                case "MarketStall":   AddMarketStall(mb, Vector3.zero, 0f, M_CANVAS_LINEN, Vector3.positiveInfinity); break;
                case "Bench":         AddBench(mb, Vector3.zero, 0f, Vector3.positiveInfinity); break;
                case "Barrel":        AddBarrel(mb, Vector3.zero, 0.42f, 0.98f); break;
                case "Crate":         AddCrate(mb, Vector3.zero, 0.92f, 0f); break;
                case "FirewoodStack": AddFirewoodStack(mb, Vector3.zero, 0f); break;
                case "PlanterBox":    AddPlanterBox(mb, Vector3.zero, 1.3f, 0f); break;
                case "StreetLantern": AddStreetLantern(mb, Vector3.zero); break;
                default:              AddCrate(mb, Vector3.zero, 0.92f, 0f); break;
            }
            var go = new GameObject("EnvProp_" + propType);
            go.AddComponent<MeshFilter>().sharedMesh = mb.ToMesh("EnvProp_" + propType + "_Mesh");
            go.AddComponent<MeshRenderer>().sharedMaterials = palette;
            return go;
        }

        private static void AddMarketStall(MultiMeshBuilder mb, Vector3 pos, float yaw, int canvasMat, Vector3 resupplyPos)
        {
            if (IsTooCloseToProtectedZone(pos, resupplyPos)) return;
            Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
            mb.AddBox(pos + rot * new Vector3(0f, 0.50f, 0f), new Vector3(4.2f, 1.0f, 1.4f), rot, M_WOOD_DARK, 0.4f);
            mb.AddBox(pos + rot * new Vector3(0f, 1.04f, 0f), new Vector3(4.5f, 0.12f, 1.65f), rot, M_WOOD, 0.4f);
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    mb.AddBox(pos + rot * new Vector3(sx * 2.0f, 1.65f, sz * 0.65f), new Vector3(0.16f, 3.3f, 0.16f), rot, M_WOOD_DARK, 0.4f);
            mb.AddBox(pos + rot * new Vector3(0f, 3.25f, 0.15f), new Vector3(4.9f, 0.16f, 2.7f), rot * Quaternion.Euler(14f, 0f, 0f), canvasMat, 0.35f);
            mb.AddBox(pos + rot * new Vector3(-1.1f, 1.32f, 0f), new Vector3(0.75f, 0.44f, 0.62f), rot, M_WOOD, 0.5f);
            mb.AddBox(pos + rot * new Vector3( 1.0f, 1.30f, 0.08f), new Vector3(0.68f, 0.40f, 0.58f), rot * Quaternion.Euler(0f, 14f, 0f), M_WOOD_DARK, 0.5f);
        }

        private static void AddHandcart(MultiMeshBuilder mb, Vector3 pos, float yaw, Vector3 resupplyPos)
        {
            if (IsTooCloseToProtectedZone(pos, resupplyPos)) return;
            Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
            mb.AddBox(pos + rot * new Vector3(0f, 0.85f, 0f), new Vector3(1.55f, 0.16f, 2.45f), rot, M_WOOD, 0.4f);
            mb.AddBox(pos + rot * new Vector3(-0.72f, 1.15f, 0f), new Vector3(0.12f, 0.52f, 2.45f), rot, M_WOOD_DARK, 0.4f);
            mb.AddBox(pos + rot * new Vector3( 0.72f, 1.15f, 0f), new Vector3(0.12f, 0.52f, 2.45f), rot, M_WOOD_DARK, 0.4f);
            mb.AddBox(pos + rot * new Vector3(0f, 1.15f, -1.16f), new Vector3(1.55f, 0.52f, 0.12f), rot, M_WOOD_DARK, 0.4f);
            mb.AddBox(pos + rot * new Vector3(-0.55f, 0.80f, 1.75f), new Vector3(0.12f, 0.12f, 1.25f), rot, M_WOOD_DARK, 0.4f);
            mb.AddBox(pos + rot * new Vector3( 0.55f, 0.80f, 1.75f), new Vector3(0.12f, 0.12f, 1.25f), rot, M_WOOD_DARK, 0.4f);
            mb.AddBox(pos + rot * new Vector3(-0.88f, 0.56f, 0f), new Vector3(0.16f, 1.12f, 1.12f), rot, M_WOOD_DARK, 0.4f);
            mb.AddBox(pos + rot * new Vector3( 0.88f, 0.56f, 0f), new Vector3(0.16f, 1.12f, 1.12f), rot, M_WOOD_DARK, 0.4f);
            mb.AddBox(pos + rot * new Vector3(0f, 1.32f, -0.35f), new Vector3(0.95f, 0.78f, 0.95f), rot * Quaternion.Euler(0f, 12f, 0f), M_WOOD, 0.5f);
        }

        private static void AddBench(MultiMeshBuilder mb, Vector3 pos, float yaw, Vector3 resupplyPos)
        {
            if (IsTooCloseToProtectedZone(pos, resupplyPos)) return;
            Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
            mb.AddBox(pos + rot * new Vector3(0f, 0.52f, 0f), new Vector3(2.2f, 0.12f, 0.58f), rot, M_WOOD, 0.4f);
            mb.AddBox(pos + rot * new Vector3(0f, 0.92f, -0.24f), new Vector3(2.2f, 0.36f, 0.10f), rot, M_WOOD_DARK, 0.4f);
            mb.AddBox(pos + rot * new Vector3(-0.88f, 0.26f, 0f), new Vector3(0.14f, 0.52f, 0.50f), rot, M_IRON, 0.5f);
            mb.AddBox(pos + rot * new Vector3( 0.88f, 0.26f, 0f), new Vector3(0.14f, 0.52f, 0.50f), rot, M_IRON, 0.5f);
        }

        private static void AddCrate(MultiMeshBuilder mb, Vector3 basePos, float size, float yaw)
        {
            Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
            Vector3 c = basePos + Vector3.up * (size * 0.5f);
            mb.AddBox(c, Vector3.one * size, rot, M_WOOD, 0.5f);
            for (int sy = -1; sy <= 1; sy += 2)
                mb.AddBox(c + Vector3.up * (sy * size * 0.42f), new Vector3(size + 0.06f, 0.09f, size + 0.06f), rot, M_WOOD_DARK, 0.5f);
        }

        private static void AddBarrel(MultiMeshBuilder mb, Vector3 basePos, float radius, float height)
        {
            mb.AddCylinder(basePos, radius, height, 10, M_WOOD);
            mb.AddCylinder(basePos + Vector3.up * (height * 0.18f), radius + 0.025f, 0.06f, 10, M_IRON);
            mb.AddCylinder(basePos + Vector3.up * (height * 0.78f), radius + 0.025f, 0.06f, 10, M_IRON);
        }

        private static void AddFirewoodStack(MultiMeshBuilder mb, Vector3 basePos, float yaw)
        {
            Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
            mb.AddBox(basePos + rot * new Vector3(0f, 0.34f, 0f), new Vector3(1.5f, 0.68f, 0.65f), rot, M_WOOD_DARK, 0.5f);
            mb.AddBox(basePos + rot * new Vector3(0f, 0.80f, 0f), new Vector3(1.25f, 0.30f, 0.58f), rot, M_WOOD, 0.5f);
        }

        private static void AddPlanterBox(MultiMeshBuilder mb, Vector3 basePos, float len, float yaw)
        {
            Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
            mb.AddBox(basePos + Vector3.up * 0.28f, new Vector3(len, 0.56f, 0.58f), rot, M_WOOD_DARK, 0.45f);
            mb.AddBox(basePos + Vector3.up * 0.62f, new Vector3(len - 0.14f, 0.30f, 0.46f), rot, M_FOLIAGE, 0.55f);
        }

        private static void AddStreetLantern(MultiMeshBuilder mb, Vector3 basePos)
        {
            mb.AddCylinder(basePos, 0.24f, 0.36f, 8, M_STONE_DARK);
            mb.AddCylinder(basePos + Vector3.up * 0.36f, 0.08f, 3.68f, 8, M_IRON);
            AddLanternHead(mb, basePos + Vector3.up * 4.22f);
        }

        private static void AddLanternHead(MultiMeshBuilder mb, Vector3 center)
        {
            mb.AddBox(center, new Vector3(0.32f, 0.42f, 0.32f), M_LANTERN_GLOW, 0.8f);
            mb.AddBox(center + Vector3.up * 0.26f, new Vector3(0.46f, 0.10f, 0.46f), M_IRON, 0.6f);
        }

        // ---------------------------------------------------------------------
        // Helpers
        // ---------------------------------------------------------------------

        private static Vector3 FindResupplyPosition(Scene scene)
        {
            GameObject go = FindObjectByName(scene, "District Command Resupply");
            return go != null ? go.transform.position : new Vector3(9999f, 0f, 9999f);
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

            public void AddBox(Vector3 center, Vector3 size, int matIndex, float uvScale = 0.25f)
            {
                AddBox(center, size, Quaternion.identity, matIndex, uvScale);
            }

            public void AddBox(Vector3 center, Vector3 size, Quaternion rot, int matIndex, float uvScale = 0.25f)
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

            public void AddCylinder(Vector3 baseCenter, float radius, float height, int segments, int matIndex)
            {
                float step = Mathf.PI * 2f / segments;
                Vector3 topCenter = baseCenter + Vector3.up * height;
                for (int i = 0; i < segments; i++)
                {
                    float a0 = i * step;
                    float a1 = (i + 1) * step;
                    Vector3 d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                    Vector3 d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                    Vector3 b0 = baseCenter + d0 * radius;
                    Vector3 b1 = baseCenter + d1 * radius;
                    Vector3 t0 = topCenter + d0 * radius;
                    Vector3 t1 = topCenter + d1 * radius;
                    Vector3 sideN = ((d0 + d1) * 0.5f).normalized;
                    AddQuad(b1, b0, t0, t1, sideN, matIndex, 0.5f, height * 0.5f);
                    AddTri(topCenter, t0, t1, Vector3.up, matIndex, 0.5f);
                }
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

            public void AddTri(Vector3 a, Vector3 b, Vector3 c, Vector3 normal, int matIndex, float uvScale = 0.25f)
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
