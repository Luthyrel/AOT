using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Creates a separate, playable Shiganshina district scene. Existing game
/// systems are copied from MainScene; that scene itself is never edited.
/// </summary>
public static class ShiganshinaSceneBuilder
{
    public static bool SuppressBuildDialog { get; set; }

    const string ScenePath = "Assets/Scenes/ShiganshinaDistrict.unity";
    const string RootPath = "Assets/Shiganshina";
    const string MeshPath = RootPath + "/Meshes";
    const string MaterialPath = RootPath + "/Materials";
    const string TexturePath = RootPath + "/Textures";
    const float BlockPitch = 50f;
    const float WallRadius = 232f;

    static readonly Color[] PlasterColors =
    {
        new Color(.70f, .64f, .52f), new Color(.61f, .62f, .53f),
        new Color(.73f, .69f, .59f), new Color(.58f, .56f, .49f)
    };
    static readonly Color[] RoofColors =
    {
        new Color(.35f, .19f, .13f), new Color(.39f, .25f, .18f),
        new Color(.25f, .23f, .21f), new Color(.42f, .29f, .19f)
    };

    [MenuItem("Tools/Attack on Titan/Build Shiganshina District")]
    public static void Build()
    {
        Scene source = SceneManager.GetSceneByPath("Assets/Scenes/MainScene.unity");
        bool openedSource = false;
        if (!source.IsValid() || !source.isLoaded)
        {
            source = EditorSceneManager.OpenScene("Assets/Scenes/MainScene.unity", OpenSceneMode.Additive);
            openedSource = true;
        }

        TitanPlayerController sourcePlayer = FindInScene<TitanPlayerController>(source);
        if (sourcePlayer == null)
        {
            Debug.LogError("Shiganshina was not built: MainScene has no TitanPlayerController.");
            if (openedSource && !source.isDirty) EditorSceneManager.CloseScene(source, true);
            return;
        }

        EnsureFolder("Assets", "Shiganshina");
        EnsureFolder(RootPath, "Meshes");
        EnsureFolder(RootPath, "Materials");
        EnsureFolder(RootPath, "Textures");
        EnsureFolder("Assets/Editor", "AOT");
        AssetDatabase.SaveAssets();

        Scene target = SceneManager.GetSceneByPath(ScenePath);
        if (!target.IsValid() || !target.isLoaded)
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
            {
                target = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            }
            else
            {
                // Do not discard a user's unnamed scene just to create our first map.
                for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
                {
                    Scene candidate = SceneManager.GetSceneAt(i);
                    if (candidate.path.Length != 0) continue;
                    if (HasGeneratedDistrictRoot(candidate))
                    {
                        RemoveGeneratedRoots(candidate);
                        if (candidate.rootCount == 0) EditorSceneManager.CloseScene(candidate, true);
                        continue;
                    }
                    if (candidate.rootCount != 0)
                    {
                        Debug.LogError("Shiganshina was not built because an unsaved untitled scene is open. Save that scene first, then run the builder again.");
                        if (openedSource && !source.isDirty) EditorSceneManager.CloseScene(source, true);
                        return;
                    }
                    EditorSceneManager.CloseScene(candidate, true);
                }
                target = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                target.name = "ShiganshinaDistrict";
            }
        }

        // Reuse the named scene instead of layering another world on top of it.
        // These top-level roots are owned by this generator; other scene content is kept.
        RemoveGeneratedRoots(target);
        SceneManager.SetActiveScene(target);

        MaterialSet materials = CreateMaterials();
        MeshSet meshes = CreateMeshes();
        CreateEnvironment(target, meshes, materials);
        CopyGameSystems(source, target, sourcePlayer);

        EditorSceneManager.MarkSceneDirty(target);
        if (!EditorSceneManager.SaveScene(target, ScenePath))
        {
            Debug.LogError("Shiganshina scene could not be saved at " + ScenePath + ".");
            if (openedSource && source.IsValid() && source.isLoaded && !source.isDirty)
                EditorSceneManager.CloseScene(source, true);
            return;
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        if (source != target && !source.isDirty)
            EditorSceneManager.CloseScene(source, true);

        // A previous failed build can leave its generated world in an Untitled
        // recovery scene. Remove just those generated roots so they do not render
        // over the saved district; preserve any other objects in that scene.
        for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
        {
            Scene leftover = SceneManager.GetSceneAt(i);
            if (leftover == target || leftover == source || leftover.path.Length != 0) continue;
            if (!HasGeneratedDistrictRoot(leftover)) continue;
            RemoveGeneratedRoots(leftover);
            if (leftover.rootCount == 0) EditorSceneManager.CloseScene(leftover, true);
        }

        if (!EditorSceneManager.GetSceneByPath(ScenePath).IsValid())
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        SceneManager.SetActiveScene(SceneManager.GetSceneByPath(ScenePath));
        Debug.Log("Shiganshina District built at " + ScenePath + ". MainScene was left unchanged.");
        bool commandLineRun = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-executeMethod") >= 0;
        if (!Application.isBatchMode && !commandLineRun && !SuppressBuildDialog)
            EditorUtility.DisplayDialog("Shiganshina District ready",
                "Created Assets/Scenes/ShiganshinaDistrict.unity. The original MainScene was not modified.\n\n" +
                "The new scene contains the existing player, camera, HUD and pause menu, with no Titans.", "OK");
    }

    static void RemoveGeneratedRoots(Scene target)
    {
        List<GameObject> generated = new List<GameObject>();
        foreach (GameObject root in target.GetRootGameObjects())
            if (IsGeneratedRootName(root.name)) generated.Add(root);
        foreach (GameObject root in generated) DestroyGeneratedHierarchy(root);
    }

    static bool IsGeneratedRootName(string name)
    {
        return name == "SHIGANSHINA DISTRICT" || name == "Late-Afternoon Sun" ||
            name == "Player" || name == "Player(Clone)" ||
            name == "GameHUD" || name == "GameHUD(Clone)" ||
            name == "Surrounding Hills" || name == "Connected Cobblestone Streets" ||
            name == "Great Civic Plaza" || name == "Pocket Garden and Well" ||
            name.StartsWith("Residential Quarters |") || name.StartsWith("Shiganshina House ") ||
            name.StartsWith("Existing House Model | Outer Ward") ||
            name.StartsWith("The Great Commandery | District Landmark") ||
            name.StartsWith("Massive Maria Wall |") ||
            name == "Markets, Inns and Street Furnishings" ||
            name == "Outer Pine Groves and Hill Trees";
    }

    static void DestroyGeneratedHierarchy(GameObject root)
    {
        while (root.transform.childCount > 0)
        {
            GameObject child = root.transform.GetChild(root.transform.childCount - 1).gameObject;
            DestroyGeneratedHierarchy(child);
        }
        UnityEngine.Object.DestroyImmediate(root);
    }

    static bool HasGeneratedDistrictRoot(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
            if (IsGeneratedRootName(root.name)) return true;
        return false;
    }

    [MenuItem("Tools/Attack on Titan/Repair Shiganshina Roof Surfaces")]
    public static void RepairRoofSurfaces()
    {
        string[] paths = {
            MeshPath + "/House_Narrow.asset", MeshPath + "/House_Merchant.asset",
            MeshPath + "/House_Timber.asset", MeshPath + "/House_Wide.asset"
        };
        float[] eaves = { 7f, 9.2f, 8f, 8.2f };
        int repaired = 0;
        for (int m = 0; m < paths.Length; m++)
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(paths[m]);
            if (mesh == null || mesh.subMeshCount < 2) continue;
            Vector3[] vertices = mesh.vertices;
            int[] triangles = mesh.GetTriangles(1);
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
                float minY = Mathf.Min(a.y, Mathf.Min(b.y, c.y));
                float maxY = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
                // Only flip the broad roof faces, leaving plinths, doors and eaves untouched.
                if (minY < eaves[m] - .015f || maxY <= eaves[m] + .35f) continue;
                Vector3 normal = Vector3.Cross(b - a, c - a);
                if (normal.y >= 0f) continue;
                int swap = triangles[i + 1]; triangles[i + 1] = triangles[i + 2]; triangles[i + 2] = swap;
                repaired++;
            }
            mesh.SetTriangles(triangles, 1, true);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
        }
        CreateLandmarkMesh();
        AssetDatabase.SaveAssets();
        Scene target = SceneManager.GetSceneByPath(ScenePath);
        if (target.IsValid() && target.isLoaded)
        {
            foreach (GameObject sceneRoot in target.GetRootGameObjects())
            foreach (MeshRenderer renderer in sceneRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.gameObject.name != "Great Commandery and Spired Bell Tower") continue;
                renderer.sharedMaterials = new[] {
                    AssetDatabase.LoadAssetAtPath<Material>(MaterialPath + "/Limestone.mat"),
                    AssetDatabase.LoadAssetAtPath<Material>(MaterialPath + "/Weathered_Cobble.mat"),
                    AssetDatabase.LoadAssetAtPath<Material>(MaterialPath + "/Muted_Blue_Glass.mat"),
                    AssetDatabase.LoadAssetAtPath<Material>(MaterialPath + "/Terracotta_Roof.mat")
                };
                ConfigureLandmarkColliders(renderer.gameObject);
                EditorUtility.SetDirty(renderer);
            }
            EditorSceneManager.MarkSceneDirty(target);
            EditorSceneManager.SaveScene(target, ScenePath);
        }
        Debug.Log("Repaired " + repaired + " Shiganshina roof triangles.");
    }

    public static void RebuildCommanderyRoofMesh()
    {
        if (!AssetDatabase.IsValidFolder(MeshPath)) return;
        CreateLandmarkMesh();
        AssetDatabase.SaveAssets();
    }

    static void EnsureFolder(string parent, string child)
    {
        string path = parent + "/" + child;
        if (!AssetDatabase.IsValidFolder(path)) AssetDatabase.CreateFolder(parent, child);
    }

    static T FindInScene<T>(Scene scene) where T : Component
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            T component = root.GetComponentInChildren<T>(true);
            if (component != null) return component;
        }
        return null;
    }

    static void CopyGameSystems(Scene source, Scene target, TitanPlayerController sourcePlayer)
    {
        GameObject playerCopy = UnityEngine.Object.Instantiate(sourcePlayer.transform.root.gameObject);
        playerCopy.name = "Player";
        SceneManager.MoveGameObjectToScene(playerCopy, target);
        // Place the player on flat ground in front of the stair approach, clear of the plinth.
        playerCopy.transform.SetPositionAndRotation(new Vector3(0, 1.05f, -50f), Quaternion.identity);
        playerCopy.transform.localScale = Vector3.one;

        Camera camera = playerCopy.GetComponentInChildren<Camera>(true);
        TitanPlayerController player = playerCopy.GetComponentInChildren<TitanPlayerController>(true);
        TitanODMController odm = playerCopy.GetComponentInChildren<TitanODMController>(true);
        TitanCombat combat = playerCopy.GetComponentInChildren<TitanCombat>(true);
        if (player != null)
        {
            if (player.animator == null) player.animator = playerCopy.GetComponentInChildren<Animator>(true);
            if (player.odmController == null) player.odmController = odm;
            if (player.titanCombat == null) player.titanCombat = combat;
        }
        if (odm != null && camera != null) odm.playerCamera = camera;
        if (combat != null && camera != null) combat.playerCamera = camera.transform;

        CopyRootContaining<TitanHUD>(source, target);
        TitanPauseMenu pauseMenu = FindInScene<TitanPauseMenu>(source);
        // MainScene keeps the pause menu on the player root, so that clone
        // already contains it. Cloning that root a second time duplicates the player.
        if (pauseMenu == null || pauseMenu.transform.root != sourcePlayer.transform.root)
            CopyRootContaining<TitanPauseMenu>(source, target);
    }

    static void CopyRootContaining<T>(Scene source, Scene target) where T : Component
    {
        T component = FindInScene<T>(source);
        if (component == null) return;
        GameObject copy = UnityEngine.Object.Instantiate(component.transform.root.gameObject);
        SceneManager.MoveGameObjectToScene(copy, target);
    }

    struct MaterialSet
    {
        public Material stone, cobble, plaster, timber, glass, roof, grass, foliage, water, warmLight;
        public Material[] plasterPalette, roofPalette;
    }

    struct MeshSet
    {
        public Mesh terrain, road, plaza, houseLod, wall, tower, gate, landmark, tree, barrel, stall;
        public Mesh[] houses;
    }

    static MaterialSet CreateMaterials()
    {
        MaterialSet m = new MaterialSet();
        Texture2D stoneTexture = MakeStoneTexture();
        Texture2D cobbleTexture = MakeCobbleTexture();
        Texture2D plasterTexture = MakePlasterTexture();
        Texture2D woodTexture = MakeWoodTexture();
        Texture2D roofTexture = MakeRoofTexture();
        m.stone = MakeMaterial("Limestone", new Color(.53f, .50f, .44f), stoneTexture);
        m.cobble = MakeMaterial("Weathered Cobble", new Color(.55f, .53f, .47f), cobbleTexture);
        m.plaster = MakeMaterial("Lime Plaster", new Color(.70f, .65f, .55f), plasterTexture);
        m.timber = MakeMaterial("Aged Oak", new Color(.27f, .19f, .13f), woodTexture);
        m.glass = MakeMaterial("Muted Blue Glass", new Color(.18f, .27f, .29f), null);
        m.roof = MakeMaterial("Terracotta Roof", new Color(.38f, .24f, .18f), roofTexture);
        m.grass = MakeMaterial("Meadow Grass", new Color(.39f, .43f, .32f), MakeGrassTexture());
        m.foliage = MakeMaterial("Pine Needles", new Color(.20f, .28f, .20f), null);
        m.water = MakeMaterial("Fountain Water", new Color(.28f, .39f, .39f), null);
        m.water.SetFloat("_Smoothness", .72f);
        m.warmLight = MakeMaterial("Lantern Glass", new Color(1f, .68f, .31f), null);
        m.warmLight.EnableKeyword("_EMISSION");
        m.warmLight.SetColor("_EmissionColor", new Color(.8f, .37f, .11f) * 1.5f);
        m.plasterPalette = new Material[PlasterColors.Length];
        m.roofPalette = new Material[RoofColors.Length];
        for (int i = 0; i < PlasterColors.Length; i++)
        {
            m.plasterPalette[i] = MakeMaterial("Plaster Variation " + (i + 1), PlasterColors[i], plasterTexture);
            m.roofPalette[i] = MakeMaterial("Roof Variation " + (i + 1), RoofColors[i], roofTexture);
        }
        return m;
    }

    static Material MakeMaterial(string name, Color color, Texture2D texture)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        string path = MaterialPath + "/" + name.Replace(' ', '_') + ".mat";
        string assetName = name.Replace(' ', '_');
        Material material = new Material(shader) { name = assetName, enableInstancing = true };
        material.SetColor(material.HasProperty("_BaseColor") ? "_BaseColor" : "_Color", color);
        if (texture != null)
        {
            string prop = material.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
            material.SetTexture(prop, texture);
            material.SetTextureScale(prop, Vector2.one);
        }
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null)
        {
            EditorUtility.CopySerialized(material, existing);
            existing.name = assetName;
            EditorUtility.SetDirty(existing);
            UnityEngine.Object.DestroyImmediate(material);
            return existing;
        }
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    static Texture2D SaveTexture(string name, Color32[] pixels)
    {
        Texture2D texture = new Texture2D(128, 128, TextureFormat.RGBA32, true, false)
        {
            name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear,
            anisoLevel = 8
        };
        texture.SetPixels32(pixels);
        texture.Apply(true, false);
        string path = TexturePath + "/" + name + ".asset";
        Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (existing != null)
        {
            EditorUtility.CopySerialized(texture, existing);
            existing.name = name;
            EditorUtility.SetDirty(existing);
            UnityEngine.Object.DestroyImmediate(texture);
            return existing;
        }
        AssetDatabase.CreateAsset(texture, path);
        return texture;
    }

    static Color32[] NoiseTexture(Color baseColor, int seed, float amount)
    {
        System.Random random = new System.Random(seed);
        Color32[] p = new Color32[128 * 128];
        for (int y = 0; y < 128; y++)
        for (int x = 0; x < 128; x++)
        {
            float n = (float)(random.NextDouble() * 2 - 1) * amount;
            Color c = baseColor * (1 + n);
            p[y * 128 + x] = c;
        }
        return p;
    }

    static Texture2D MakePlasterTexture() => SaveTexture("Plaster_Grain", NoiseTexture(new Color(.72f, .68f, .58f), 44, .055f));
    static Texture2D MakeGrassTexture() => SaveTexture("Meadow_Grain", NoiseTexture(new Color(.40f, .45f, .33f), 77, .12f));
    static Texture2D MakeWoodTexture()
    {
        Color32[] p = NoiseTexture(new Color(.32f, .23f, .16f), 9, .08f);
        for (int y = 0; y < 128; y++) for (int x = 0; x < 128; x++)
            if ((y % 17) == 0 || (y % 17) == 1) p[y * 128 + x] = new Color32(65, 48, 34, 255);
        return SaveTexture("Oak_Grain", p);
    }
    static Texture2D MakeStoneTexture()
    {
        Color32[] p = NoiseTexture(new Color(.59f, .56f, .49f), 13, .09f);
        for (int y = 0; y < 128; y++) for (int x = 0; x < 128; x++)
        {
            bool joint = y % 24 < 2 || ((x + ((y / 24) % 2) * 15) % 32 < 2);
            if (joint) p[y * 128 + x] = new Color32(92, 86, 75, 255);
        }
        return SaveTexture("Limestone_Coursed", p);
    }
    static Texture2D MakeRoofTexture()
    {
        Color32[] p = NoiseTexture(new Color(.40f, .27f, .20f), 24, .14f);
        for (int y = 0; y < 128; y++) for (int x = 0; x < 128; x++)
        {
            int row = y / 16, localY = y % 16, offset = (row % 2) * 12;
            bool seam = localY < 2 || ((x + offset) % 24 < 2);
            if (seam) p[y * 128 + x] = new Color32(69, 47, 36, 255);
            else if (localY < 5) p[y * 128 + x] = new Color32(145, 102, 72, 255);
        }
        return SaveTexture("Handmade_Roof_Tiles", p);
    }
    static Texture2D MakeCobbleTexture()
    {
        Color32[] p = NoiseTexture(new Color(.57f, .55f, .49f), 28, .1f);
        for (int y = 0; y < 128; y++) for (int x = 0; x < 128; x++)
        {
            int row = y / 18, offset = (row % 2) * 15;
            if (y % 18 < 2 || (x + offset) % 30 < 2) p[y * 128 + x] = new Color32(89, 84, 75, 255);
        }
        return SaveTexture("Set_Cobblestone", p);
    }

    sealed class MeshBuilder
    {
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<int>[] triangles = { new List<int>(), new List<int>(), new List<int>(), new List<int>() };

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int mat, Vector2 uvScale)
        {
            int i = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(0, uvScale.y));
            uv.Add(new Vector2(uvScale.x, uvScale.y)); uv.Add(new Vector2(uvScale.x, 0));
            triangles[mat].AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
        }

        public void Box(Vector3 center, Vector3 size, int mat)
        {
            Vector3 h = size * .5f;
            Vector3 lbf = center + new Vector3(-h.x, -h.y, -h.z),
                lbb = center + new Vector3(-h.x, -h.y, h.z),
                rbf = center + new Vector3(h.x, -h.y, -h.z),
                rbb = center + new Vector3(h.x, -h.y, h.z),
                ltf = center + new Vector3(-h.x, h.y, -h.z),
                ltb = center + new Vector3(-h.x, h.y, h.z),
                rtf = center + new Vector3(h.x, h.y, -h.z),
                rtb = center + new Vector3(h.x, h.y, h.z);
            Quad(rbf, rtf, rtb, rbb, mat, new Vector2(size.z, size.y));
            Quad(lbb, ltb, ltf, lbf, mat, new Vector2(size.z, size.y));
            Quad(ltf, ltb, rtb, rtf, mat, new Vector2(size.x, size.z));
            Quad(lbb, lbf, rbf, rbb, mat, new Vector2(size.x, size.z));
            Quad(rbb, rtb, ltb, lbb, mat, new Vector2(size.x, size.y));
            Quad(lbf, ltf, rtf, rbf, mat, new Vector2(size.x, size.y));
        }

        public void RoofFittedBox(Vector3 center, Vector3 size, float wallHeight, float roofHeight,
            float roofRun, float embed, int mat)
        {
            int firstVertex = vertices.Count;
            float bottom = center.y - size.y * .5f;
            Box(center, size, mat);
            for (int i = firstVertex; i < vertices.Count; i++)
            {
                Vector3 vertex = vertices[i];
                if (Mathf.Abs(vertex.y - bottom) > .0001f) continue;
                vertex.y = wallHeight + roofHeight * (1f - Mathf.Abs(vertex.x) / roofRun) - embed;
                vertices[i] = vertex;
            }
        }

        public void SlopedBox(Vector3 center, Vector3 size, float angleDegrees, int mat)
        {
            int firstVertex = vertices.Count;
            Box(center, size, mat);
            float radians = angleDegrees * Mathf.Deg2Rad;
            float cosine = Mathf.Cos(radians), sine = Mathf.Sin(radians);
            for (int i = firstVertex; i < vertices.Count; i++)
            {
                Vector3 local = vertices[i] - center;
                vertices[i] = center + new Vector3(
                    local.x * cosine - local.y * sine,
                    local.x * sine + local.y * cosine,
                    local.z);
            }
        }

        public void Triangle(Vector3 a, Vector3 b, Vector3 c, int mat)
        {
            int i = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            uv.Add(Vector2.zero); uv.Add(Vector2.up); uv.Add(Vector2.right);
            triangles[mat].AddRange(new[] { i, i + 1, i + 2 });
        }

        public void QuadSurface(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int mat, float repeatsX, float repeatsY)
        {
            Quad(a, b, c, d, mat, new Vector2(repeatsX, repeatsY));
        }

        public void TwoSidedQuadSurface(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int mat, float repeatsX, float repeatsY)
        {
            Quad(a, b, c, d, mat, new Vector2(repeatsX, repeatsY));

            // Keep separate vertices for the reverse face so recalculated normals
            // stay valid on both sides of the roof surface.
            int reverse = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(0, repeatsY));
            uv.Add(new Vector2(repeatsX, repeatsY)); uv.Add(new Vector2(repeatsX, 0));
            triangles[mat].AddRange(new[] {
                reverse, reverse + 2, reverse + 1,
                reverse, reverse + 3, reverse + 2
            });
        }

        public void Cone(Vector3 center, float radius, float height, int sides, int mat)
        {
            Vector3 top = center + Vector3.up * height;
            for (int i = 0; i < sides; i++)
            {
                float a0 = Mathf.PI * 2 * i / sides, a1 = Mathf.PI * 2 * (i + 1) / sides;
                Vector3 p0 = center + new Vector3(Mathf.Cos(a0) * radius, 0, Mathf.Sin(a0) * radius);
                Vector3 p1 = center + new Vector3(Mathf.Cos(a1) * radius, 0, Mathf.Sin(a1) * radius);
                Triangle(p0, top, p1, mat);
                Triangle(center, p0, p1, mat);
            }
        }

        public void Cylinder(Vector3 center, float radius, float height, int sides, int mat)
        {
            for (int i = 0; i < sides; i++)
            {
                float a0 = Mathf.PI * 2 * i / sides, a1 = Mathf.PI * 2 * (i + 1) / sides;
                Vector3 p0 = center + new Vector3(Mathf.Cos(a0) * radius, 0, Mathf.Sin(a0) * radius);
                Vector3 p1 = center + new Vector3(Mathf.Cos(a1) * radius, 0, Mathf.Sin(a1) * radius);
                Quad(p0, p0 + Vector3.up * height, p1 + Vector3.up * height, p1, mat, new Vector2(1, height));
                Triangle(center, p1, p0, mat);
                Triangle(center + Vector3.up * height, p0 + Vector3.up * height, p1 + Vector3.up * height, mat);
            }
        }

        public Mesh Save(string name, string path)
        {
            Mesh mesh = new Mesh { name = name, indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.subMeshCount = 4;
            for (int i = 0; i < 4; i++) mesh.SetTriangles(triangles[i], i, true);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                existing.Clear(false);
                existing.indexFormat = mesh.indexFormat;
                existing.SetVertices(vertices);
                existing.SetUVs(0, uv);
                existing.subMeshCount = 4;
                for (int i = 0; i < 4; i++) existing.SetTriangles(triangles[i], i, true);
                existing.RecalculateNormals();
                existing.RecalculateBounds();
                existing.UploadMeshData(false);
                existing.name = name;
                EditorUtility.SetDirty(existing);
                UnityEngine.Object.DestroyImmediate(mesh);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }
    }

    static MeshSet CreateMeshes()
    {
        MeshSet m = new MeshSet();
        m.houses = new[] {
            CreateHouseMesh("House_Narrow", 8.8f, 10.5f, 7f, 3.4f, true),
            CreateHouseMesh("House_Merchant", 11.5f, 12f, 9.2f, 4.3f, false),
            CreateHouseMesh("House_Timber", 10f, 10.8f, 8f, 4f, true),
            CreateHouseMesh("House_Wide", 13f, 11.2f, 8.2f, 4.1f, false)
        };
        m.houseLod = CreateHouseLod();
        m.terrain = CreateTerrainMesh();
        m.road = CreateRoadMesh();
        m.plaza = CreatePlazaMesh();
        m.wall = CreateWallMesh();
        m.tower = CreateWallTowerMesh();
        m.gate = CreateGatehouseMesh();
        m.landmark = CreateLandmarkMesh();
        m.tree = CreateTreeMesh();
        m.barrel = CreateBarrelMesh();
        m.stall = CreateStallMesh();
        return m;
    }

    static Mesh CreateHouseMesh(string name, float w, float d, float wallHeight, float roofHeight, bool timber)
    {
        MeshBuilder b = new MeshBuilder();
        float eave = wallHeight, roofW = w * 1.16f, roofD = d * 1.12f;
        b.Box(new Vector3(0, .65f, 0), new Vector3(w + .5f, 1.3f, d + .5f), 0);
        b.Box(new Vector3(0, 1.05f, 0), new Vector3(w + .3f, .35f, d + .3f), 1);
        b.Box(new Vector3(0, 1.2f + (wallHeight - 1.2f) / 2f, 0), new Vector3(w, wallHeight - 1.2f, d), 2);
        b.Box(new Vector3(0, wallHeight + .05f, 0), new Vector3(w + .7f, .34f, d + .7f), 0);

        // Two broad pitched roof planes, front and rear gables, and shaped fascia.
        float ridgeY = wallHeight + roofHeight;
        Vector3 ridgeF = new Vector3(0, ridgeY, -roofD * .5f), ridgeB = new Vector3(0, ridgeY, roofD * .5f);
        Vector3 leftF = new Vector3(-roofW * .5f, eave, -roofD * .5f), leftB = new Vector3(-roofW * .5f, eave, roofD * .5f);
        Vector3 rightF = new Vector3(roofW * .5f, eave, -roofD * .5f), rightB = new Vector3(roofW * .5f, eave, roofD * .5f);
        float slopeLength = Mathf.Sqrt(roofW * roofW * .25f + roofHeight * roofHeight);
        // Wind the rendered outside faces upward so roof surfaces shade and
        // render correctly in the URP scene without a post-import repair step.
        b.QuadSurface(leftF, leftB, ridgeB, ridgeF, 1, slopeLength, roofD);
        b.QuadSurface(ridgeF, ridgeB, rightB, rightF, 1, slopeLength, roofD);
        b.Triangle(new Vector3(-w * .5f, wallHeight, -d * .5f), new Vector3(0, ridgeY, -d * .5f), new Vector3(w * .5f, wallHeight, -d * .5f), 2);
        b.Triangle(new Vector3(w * .5f, wallHeight, d * .5f), new Vector3(0, ridgeY, d * .5f), new Vector3(-w * .5f, wallHeight, d * .5f), 2);
        b.Box(new Vector3(-roofW * .5f, eave, 0), new Vector3(.42f, .52f, roofD), 0);
        b.Box(new Vector3(roofW * .5f, eave, 0), new Vector3(.42f, .52f, roofD), 0);

        // Half timber framing and plaster reveals make each silhouette read at street distance.
        if (timber)
        {
            for (float x = -w * .44f; x <= w * .45f; x += w * .22f)
                b.Box(new Vector3(x, wallHeight * .56f, d * .5f + .06f), new Vector3(.22f, wallHeight - 1.5f, .20f), 0);
            b.Box(new Vector3(0, 3.0f, d * .5f + .07f), new Vector3(w, .22f, .22f), 0);
            b.Box(new Vector3(0, wallHeight - .45f, d * .5f + .07f), new Vector3(w, .24f, .22f), 0);
            b.Box(new Vector3(0, wallHeight * .55f, d * .5f + .07f), new Vector3(w, .22f, .22f), 0);
            b.Box(new Vector3(-w * .24f, wallHeight * .40f, d * .5f + .08f), new Vector3(.20f, wallHeight * .52f, .20f), 0);
            b.Box(new Vector3(w * .24f, wallHeight * .40f, d * .5f + .08f), new Vector3(.20f, wallHeight * .52f, .20f), 0);
        }

        // Front door, upper/lower windows, recessed glazing, mullions and lintels.
        float frontZ = d * .5f + .13f;
        b.Box(new Vector3(0, 2.25f, frontZ), new Vector3(1.65f, 3.2f, .26f), 0);
        b.Box(new Vector3(0, 2.2f, frontZ + .15f), new Vector3(1.30f, 2.75f, .08f), 1);
        b.Box(new Vector3(-.78f, 2.2f, frontZ + .22f), new Vector3(.10f, 2.8f, .16f), 0);
        b.Box(new Vector3(.78f, 2.2f, frontZ + .22f), new Vector3(.10f, 2.8f, .16f), 0);
        b.Box(new Vector3(0, 3.78f, frontZ + .20f), new Vector3(1.75f, .20f, .18f), 0);
        int floors = Mathf.Max(1, Mathf.FloorToInt((wallHeight - 2.5f) / 3.1f));
        for (int floor = 0; floor < floors; floor++)
        {
            float y = 3.35f + floor * 3.05f;
            if (y + 1.5f >= wallHeight - .2f) continue;
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * w * .29f;
                b.Box(new Vector3(x, y, frontZ + .015f), new Vector3(1.42f, 1.82f, .16f), 0);
                b.Box(new Vector3(x, y, frontZ + .11f), new Vector3(1.12f, 1.5f, .06f), 3);
                b.Box(new Vector3(x, y, frontZ + .17f), new Vector3(.12f, 1.46f, .10f), 0);
                b.Box(new Vector3(x, y, frontZ + .17f), new Vector3(1.10f, .12f, .10f), 0);
                b.Box(new Vector3(x, y - .95f, frontZ + .10f), new Vector3(1.62f, .13f, .20f), 1);
            }
        }
        for (int side = -1; side <= 1; side += 2)
        {
            float chimneyX = side * w * .30f;
            float roofRun = roofW * .5f;
            float roofSurfaceY = wallHeight + roofHeight * (1f - Mathf.Abs(chimneyX) / roofRun);
            // Start the stack at the sloping roof surface. Its base follows the
            // pitch so there is no visible gap and the stack stays embedded.
            Vector3 chimney = new Vector3(chimneyX, roofSurfaceY + .02f, d * .12f);
            b.RoofFittedBox(chimney + Vector3.up * 1.8f, new Vector3(.9f, 3.8f, .9f),
                wallHeight, roofHeight, roofRun, .08f, 0);
            b.Box(chimney + Vector3.up * 3.8f, new Vector3(1.2f, .30f, 1.2f), 0);
        }
        return b.Save(name, MeshPath + "/" + name + ".asset");
    }

    static Mesh CreateHouseLod()
    {
        MeshBuilder b = new MeshBuilder();
        b.Box(new Vector3(0, 4f, 0), new Vector3(10f, 8f, 11f), 0);
        // A broad attic roof silhouette keeps distant roofs from collapsing to flat blocks.
        b.Box(new Vector3(0, 9.6f, 0), new Vector3(12.4f, .6f, 12.8f), 1);
        return b.Save("House_Distant_LOD", MeshPath + "/House_Distant_LOD.asset");
    }

    static Mesh CreateTerrainMesh()
    {
        const int n = 145;
        const float span = 760f;
        List<Vector3> v = new List<Vector3>(n * n);
        List<Vector2> uv = new List<Vector2>(n * n);
        List<int> t = new List<int>((n - 1) * (n - 1) * 6);
        for (int z = 0; z < n; z++) for (int x = 0; x < n; x++)
        {
            float wx = -span * .5f + span * x / (n - 1), wz = -span * .5f + span * z / (n - 1);
            float dist = new Vector2(wx, wz).magnitude;
            float fade = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(235, 340, dist));
            float hills = (Mathf.PerlinNoise((wx + 470) * .0065f, (wz + 120) * .0065f) - .44f) * 80f;
            hills += (Mathf.PerlinNoise((wx - 80) * .018f, (wz + 310) * .018f) - .5f) * 16f;
            float y = Mathf.Max(0, hills) * fade;
            v.Add(new Vector3(wx, y, wz)); uv.Add(new Vector2(wx * .45f, wz * .45f));
        }
        for (int z = 0; z < n - 1; z++) for (int x = 0; x < n - 1; x++)
        {
            int a = z * n + x, b = a + 1, c = a + n + 1, d = a + n;
            t.AddRange(new[] { a, d, c, a, c, b });
        }
        return SaveMesh("Shiganshina_Terrain", v, uv, t, MeshPath + "/Shiganshina_Terrain.asset");
    }

    static Mesh SaveMesh(string name, List<Vector3> vertices, List<Vector2> uv, List<int> triangles, string path)
    {
        Mesh mesh = new Mesh { name = name, indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals(); mesh.RecalculateBounds();
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null)
        {
            EditorUtility.CopySerialized(mesh, existing);
            existing.name = name;
            EditorUtility.SetDirty(existing);
            UnityEngine.Object.DestroyImmediate(mesh);
            return existing;
        }
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    static Mesh CreateRoadMesh()
    {
        MeshBuilder b = new MeshBuilder();
        // Eight streets converge on the central plaza; secondary streets connect every block.
        for (int line = -4; line <= 4; line++)
        {
            float p = line * BlockPitch;
            float width = line == 0 ? 16f : (line % 2 == 0 ? 11f : 8f);
            if (line != 0)
            {
                b.Box(new Vector3(p, -.10f, 0), new Vector3(width, .22f, 420f), 0);
                b.Box(new Vector3(0, -.10f, p), new Vector3(420f, .22f, width), 0);
            }
            else
            {
                b.Box(new Vector3(p, -.04f, 0), new Vector3(width, .12f, 420f), 0);
                b.Box(new Vector3(0, -.04f, p), new Vector3(420f, .12f, width), 0);
            }
        }
        return b.Save("Cobblestone_Road_Network", MeshPath + "/Cobblestone_Road_Network.asset");
    }

    static Mesh CreatePlazaMesh()
    {
        MeshBuilder b = new MeshBuilder();
        b.Box(new Vector3(0, -.03f, 0), new Vector3(118f, .18f, 110f), 0);
        b.Box(new Vector3(0, .08f, 0), new Vector3(62f, .06f, 54f), 1);
        return b.Save("Central_Civic_Plaza", MeshPath + "/Central_Civic_Plaza.asset");
    }

    static Mesh CreateWallMesh()
    {
        MeshBuilder b = new MeshBuilder();
        b.Box(new Vector3(0, 12.3f, 0), new Vector3(12.4f, 24.6f, 10.7f), 0);
        b.Box(new Vector3(0, 24.9f, 0), new Vector3(13.4f, .65f, 11.8f), 1);
        for (float x = -5.6f; x <= 5.7f; x += 2.3f)
            b.Box(new Vector3(x, 26f, 0), new Vector3(1.45f, 2.5f, 11.6f), 1);
        return b.Save("Maria_Wall_Segment", MeshPath + "/Maria_Wall_Segment.asset");
    }

    static Mesh CreateWallTowerMesh()
    {
        MeshBuilder b = new MeshBuilder();
        b.Box(new Vector3(0, 15f, 0), new Vector3(14f, 30f, 14f), 0);
        b.Box(new Vector3(0, 31f, 0), new Vector3(16f, 2f, 16f), 1);
        for (int i = 0; i < 8; i++)
        {
            float a = Mathf.PI * 2 * i / 8;
            b.Box(new Vector3(Mathf.Cos(a) * 5.8f, 33f, Mathf.Sin(a) * 5.8f), new Vector3(2.2f, 3f, 2.2f), 1);
        }
        b.Box(new Vector3(0, 35.4f, 0), new Vector3(7.2f, 6.8f, 7.2f), 0);
        b.Cone(new Vector3(0, 38.8f, 0), 5.4f, 10f, 12, 1);
        return b.Save("Wall_Watchtower", MeshPath + "/Wall_Watchtower.asset");
    }

    static Mesh CreateGatehouseMesh()
    {
        MeshBuilder b = new MeshBuilder();
        b.Box(new Vector3(-19f, 14f, 0), new Vector3(13f, 28f, 16f), 0);
        b.Box(new Vector3(19f, 14f, 0), new Vector3(13f, 28f, 16f), 0);
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * 19f;
            b.Box(new Vector3(x, 29f, 0), new Vector3(15f, 2f, 18f), 1);
            b.Box(new Vector3(x, 31f, 0), new Vector3(8f, 7f, 9f), 0);
            b.Cone(new Vector3(x, 34.5f, 0), 6f, 11f, 12, 1);
        }
        b.Box(new Vector3(0, 25f, 0), new Vector3(26f, 6f, 14f), 0);
        b.Box(new Vector3(0, 19.2f, 0), new Vector3(24f, .5f, 13f), 1);
        b.Box(new Vector3(0, 10f, 0), new Vector3(2f, 20f, 1f), 1);
        return b.Save("South_Gatehouse", MeshPath + "/South_Gatehouse.asset");
    }

    internal static Mesh CreateLandmarkMesh()
    {
        MeshBuilder b = new MeshBuilder();
        // Split both plinth courses around the entrance so the raised stair
        // approach leads into a real open doorway instead of a painted one.
        b.Box(new Vector3(-20.75f, 1.4f, 0), new Vector3(24.5f, 2.8f, 44f), 0);
        b.Box(new Vector3(20.75f, 1.4f, 0), new Vector3(24.5f, 2.8f, 44f), 0);
        b.Box(new Vector3(-19.5f, 3.25f, 0), new Vector3(22f, .9f, 40f), 1);
        b.Box(new Vector3(19.5f, 3.25f, 0), new Vector3(22f, .9f, 40f), 1);
        // Close the matching central gap on the rear (+Z) terrace plinth and under the rear wall.
        b.Box(new Vector3(0f, 1.4f, 18.3f), new Vector3(17.4f, 2.8f, 7.4f), 0);
        b.Box(new Vector3(0f, 3.25f, 17.3f), new Vector3(17.4f, .9f, 5.4f), 1);
        b.Box(new Vector3(0f, 3.85f, 15.8f), new Vector3(43f, .3f, 2.2f), 0);
        // Four separate walls leave a genuine walk-through entrance and an empty hall.
        b.Box(new Vector3(0, 15f, 15.8f), new Vector3(43f, 22f, 2f), 0);
        b.Box(new Vector3(-20.5f, 15f, 0), new Vector3(2f, 22f, 32f), 0);
        b.Box(new Vector3(20.5f, 15f, 0), new Vector3(2f, 22f, 32f), 0);
        // The main portal is centered on the stair approach and remains open
        // below the stone lintel; close the spandrel wall above the doorway up to the cornice.
        b.Box(new Vector3(-15.25f, 15f, -15.8f), new Vector3(12.5f, 22f, 2f), 0);
        b.Box(new Vector3(15.25f, 15f, -15.8f), new Vector3(12.5f, 22f, 2f), 0);
        b.Box(new Vector3(0f, 22.85f, -15.8f), new Vector3(18.4f, 6.3f, 2f), 0);
        // Continuous raised floor joins the entry landing to the hall without a gap.
        b.Box(new Vector3(0, 3.85f, -3.5f), new Vector3(39f, .3f, 37f), 0);
        b.Box(new Vector3(0, 26.5f, 0), new Vector3(47f, 1.1f, 38f), 1);
        // Use two clean, continuous roof planes instead of intersecting thick
        // sloped boxes. This avoids the bright triangular seams on the far slope.
        float roofEdge = 23.5f;
        float roofEave = 26.5f;
        float roofRidge = 38f;
        float roofDepth = 20f;
        float roofUvLength = Mathf.Sqrt(roofEdge * roofEdge + (roofRidge - roofEave) * (roofRidge - roofEave));
        b.TwoSidedQuadSurface(
            new Vector3(-roofEdge, roofEave, -roofDepth),
            new Vector3(-roofEdge, roofEave, roofDepth),
            new Vector3(0, roofRidge, roofDepth),
            new Vector3(0, roofRidge, -roofDepth),
            3, roofUvLength, roofDepth * 2f);
        b.TwoSidedQuadSurface(
            new Vector3(0, roofRidge, -roofDepth),
            new Vector3(0, roofRidge, roofDepth),
            new Vector3(roofEdge, roofEave, roofDepth),
            new Vector3(roofEdge, roofEave, -roofDepth),
            3, roofUvLength, roofDepth * 2f);
        b.Box(new Vector3(0, roofRidge, 0), new Vector3(1.1f, .65f, roofDepth * 2f), 3);
        b.Box(new Vector3(-roofEdge, roofEave, 0), new Vector3(.55f, .8f, roofDepth * 2f), 3);
        b.Box(new Vector3(roofEdge, roofEave, 0), new Vector3(.55f, .8f, roofDepth * 2f), 3);
        b.Triangle(new Vector3(-23.5f, 26.5f, -20f), new Vector3(0, 38f, -20f),
            new Vector3(23.5f, 26.5f, -20f), 0);
        b.Triangle(new Vector3(-23.5f, 26.5f, 20f), new Vector3(23.5f, 26.5f, 20f),
            new Vector3(0, 38f, 20f), 0);
        for (int x = -2; x <= 2; x++)
        {
            if (x == 0) continue;
            float px = Mathf.Sign(x) * (Mathf.Abs(x) == 1 ? 10.7f : 16.7f);
            if (Mathf.Abs(x) == 2)
                b.Cylinder(new Vector3(px, 4f, -18.1f), .85f, 16f, 12, 1);
            b.Cylinder(new Vector3(px, 4f, 18.1f), .85f, 16f, 12, 1);
        }
        // Thick stone jambs and lintels form a clearly visible open portal.
        b.Box(new Vector3(-9f, 9.5f, -17.5f), new Vector3(1.8f, 19f, 2.2f), 1);
        b.Box(new Vector3(9f, 9.5f, -17.5f), new Vector3(1.8f, 19f, 2.2f), 1);
        b.Box(new Vector3(-9f, 9.5f, -15.0f), new Vector3(1.2f, 19f, 2.8f), 1);
        b.Box(new Vector3(9f, 9.5f, -15.0f), new Vector3(1.2f, 19f, 2.8f), 1);
        b.Box(new Vector3(0, 19f, -17.5f), new Vector3(20f, 1.7f, 2.2f), 1);
        b.Box(new Vector3(0, 20.5f, -17.5f), new Vector3(22f, 1.3f, 2.8f), 0);
        b.Box(new Vector3(0, 19f, -15.0f), new Vector3(19f, 1.4f, 2.8f), 1);
        for (int i = 0; i < 16; i++)
        {
            float stepTop = 0.28f + i * 0.235f;
            b.Box(new Vector3(0, stepTop * 0.5f, -42f + i * 1.30f), new Vector3(22f + i * .55f, stepTop, 1.42f), 0);
        }
        b.Box(new Vector3(0, 2.0f, -19.5f), new Vector3(17f, 4.0f, 5f), 0);
        // Four substantial corner keeps, stepped parapets and tapered copper roofs.
        for (int sx = -1; sx <= 1; sx += 2) for (int sz = -1; sz <= 1; sz += 2)
        {
            Vector3 c = new Vector3(sx * 22f, 0, sz * 17f);
            b.Box(c + Vector3.up * 22f, new Vector3(10.5f, 38f, 10.5f), 0);
            b.Box(c + Vector3.up * 41.4f, new Vector3(12.5f, 1.6f, 12.5f), 1);
            for (int k = 0; k < 4; k++)
            {
                Vector3 corner = c + new Vector3((k < 2 ? -1 : 1) * 5.4f, 43f, (k % 2 == 0 ? -1 : 1) * 5.4f);
                b.Box(corner, new Vector3(1.6f, 3f, 1.6f), 1);
            }
            // Corner cone (radius 5.6m = 11.2m diameter) sits cleanly inside the 12.5m parapet and covers the 10.6m slab.
            b.Cone(c + Vector3.up * 41.2f, 5.6f, 12.6f, 12, 3);
            b.Cone(c + Vector3.up * 52.4f, 0.95f, 5.2f, 10, 1);
            for (int floor = 0; floor < 5; floor++)
            {
                float y = 8f + floor * 7f;
                b.Box(c + new Vector3(0, y, -5.31f), new Vector3(1.65f, 2.5f, .14f), 2);
                b.Box(c + new Vector3(0, y, 5.31f), new Vector3(1.65f, 2.5f, .14f), 2);
            }
        }
        // Central bell tower rises above the hall and carries a long, visible spire.
        b.Box(new Vector3(0, 36f, 5f), new Vector3(13f, 20f, 13f), 0);
        b.Box(new Vector3(0, 47f, 5f), new Vector3(16f, 1.7f, 16f), 1);
        b.Box(new Vector3(0, 52f, 5f), new Vector3(9.5f, 8f, 9.5f), 0);
        b.Cone(new Vector3(0, 55.6f, 5f), 4.35f, 14.5f, 14, 3);
        b.Cone(new Vector3(0, 68.8f, 5f), .5f, 6.0f, 10, 1);
        // Solid stone core closes the hollow space under the raised hall; the
        // stair treads meet its top at the same 3.8 m approach height.
        b.Box(new Vector3(0, 1.9f, -3.5f), new Vector3(39f, 3.8f, 37f), 0);
        return b.Save("Central_Commandery", MeshPath + "/Central_Commandery.asset");
    }

    static Mesh CreateTreeMesh()
    {
        MeshBuilder b = new MeshBuilder();
        b.Cylinder(new Vector3(0, 0, 0), .32f, 5.5f, 10, 0);
        b.Cone(new Vector3(0, 2.3f, 0), 2.5f, 5f, 12, 1);
        b.Cone(new Vector3(0, 4.9f, 0), 2.0f, 4.6f, 12, 1);
        b.Cone(new Vector3(0, 7.3f, 0), 1.35f, 4.1f, 12, 1);
        return b.Save("Pine_Tree", MeshPath + "/Pine_Tree.asset");
    }

    static Mesh CreateBarrelMesh()
    {
        MeshBuilder b = new MeshBuilder();
        b.Cylinder(new Vector3(0, 0, 0), .52f, 1.2f, 12, 0);
        b.Cylinder(new Vector3(0, .12f, 0), .56f, .10f, 12, 1);
        b.Cylinder(new Vector3(0, 1.0f, 0), .56f, .10f, 12, 1);
        return b.Save("Oak_Barrel", MeshPath + "/Oak_Barrel.asset");
    }

    static Mesh CreateStallMesh()
    {
        MeshBuilder b = new MeshBuilder();
        b.Box(new Vector3(0, 1.6f, 0), new Vector3(5.2f, .24f, 3.5f), 0);
        for (int x = -1; x <= 1; x += 2) for (int z = -1; z <= 1; z += 2)
            b.Box(new Vector3(x * 2.4f, 3.1f, z * 1.55f), new Vector3(.20f, 3.1f, .20f), 1);
        b.Box(new Vector3(0, 4.7f, 0), new Vector3(6.2f, .25f, 4.5f), 2);
        return b.Save("Market_Stall", MeshPath + "/Market_Stall.asset");
    }

    static void CreateEnvironment(Scene scene, MeshSet meshes, MaterialSet mats)
    {
        GameObject root = new GameObject("SHIGANSHINA DISTRICT");
        SceneManager.MoveGameObjectToScene(root, scene);
        GameObject terrain = MeshObject("Surrounding Hills", meshes.terrain, root.transform, new[] { mats.grass }, true);
        GameObject roads = MeshObject("Connected Cobblestone Streets", meshes.road, root.transform, new[] { mats.cobble }, false);
        GameObject plaza = MeshObject("Great Civic Plaza", meshes.plaza, root.transform, new[] { mats.cobble, mats.stone, mats.stone }, false);
        SetStatic(roads); SetStatic(plaza);
        BuildDistrictBlocks(scene, root.transform, meshes, mats);
        BuildLandmark(root.transform, meshes, mats);
        BuildWall(root.transform, meshes, mats);
        BuildMarkets(root.transform, meshes, mats);
        BuildForests(root.transform, meshes, mats);
        CreateLighting(scene);
    }

    static GameObject MeshObject(string name, Mesh mesh, Transform parent, Material[] materials, bool collider)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        MeshFilter filter = go.AddComponent<MeshFilter>(); filter.sharedMesh = mesh;
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        if (mesh.subMeshCount == materials.Length) renderer.sharedMaterials = materials;
        else
        {
            Material[] slots = new Material[mesh.subMeshCount];
            for (int i = 0; i < slots.Length; i++) slots[i] = materials[Mathf.Min(i, materials.Length - 1)];
            renderer.sharedMaterials = slots;
        }
        foreach (Material material in materials) if (material != null) material.enableInstancing = true;
        if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
        return go;
    }

    static void SetStatic(GameObject go)
    {
        GameObjectUtility.SetStaticEditorFlags(go,
            StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
    }

    static void BuildDistrictBlocks(Scene scene, Transform parent, MeshSet meshes, MaterialSet mats)
    {
        Transform district = new GameObject("Residential Quarters | Clear Streets and Walkable Roofs").transform;
        district.SetParent(parent, false);
        System.Random random = new System.Random(4816);
        int buildings = 0;
        for (int iz = -3; iz <= 3; iz++) for (int ix = -3; ix <= 3; ix++)
        {
            float cx = ix * BlockPitch, cz = iz * BlockPitch;
            if (Mathf.Abs(cx) <= 50 && Mathf.Abs(cz) <= 50) continue;
            // One centered house on each block face leaves the corners clear.
            // The former paired corner placement put adjacent roofs almost on
            // top of each other, producing the large crossing roof planes.
            const float blockInset = 17.5f;
            for (int side = 0; side < 4; side++)
            {
                int archetype = random.Next(meshes.houses.Length);
                Vector3 pos; Quaternion rotation;
                switch (side)
                {
                    case 0: pos = new Vector3(cx, 0, cz + blockInset); rotation = Quaternion.identity; break;
                    case 1: pos = new Vector3(cx + blockInset, 0, cz); rotation = Quaternion.Euler(0, 90, 0); break;
                    case 2: pos = new Vector3(cx, 0, cz - blockInset); rotation = Quaternion.Euler(0, 180, 0); break;
                    default: pos = new Vector3(cx - blockInset, 0, cz); rotation = Quaternion.Euler(0, 270, 0); break;
                }
                if (Vector2.Distance(new Vector2(pos.x, pos.z), Vector2.zero) < 44f) continue;
                // Pull the 8 outer-corner houses inward so they do not embed in Maria Wall.
                float absX = Mathf.Abs(pos.x), absZ = Mathf.Abs(pos.z);
                if (Mathf.Abs(absX - 150f) < 0.2f && Mathf.Abs(absZ - 167.5f) < 0.2f)
                    pos.x = pos.x >= 0f ? 125f : -125f;
                else if (Mathf.Abs(absX - 167.5f) < 0.2f && Mathf.Abs(absZ - 150f) < 0.2f)
                    pos.z = pos.z >= 0f ? 125f : -125f;
                AddHouse(district, meshes, mats, pos, rotation, archetype, random.Next(mats.plasterPalette.Length));
                buildings++;
            }
            if ((ix + iz) % 3 == 0)
            {
                CreateCourtyard(district, mats, meshes, cx, cz, random);
            }
            else
            {
                // Keep residential blocks full without filling their corners.
                int archetype = random.Next(meshes.houses.Length);
                int yaw = ((ix - iz + 12) % 4) * 90;
                AddHouse(district, meshes, mats, new Vector3(cx, 0, cz), Quaternion.Euler(0, yaw, 0),
                    archetype, random.Next(mats.plasterPalette.Length));
                buildings++;
            }
        }

        // Reuse the project's existing house prefab in a smaller outer residential belt.
        GameObject existingHouse = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Buildings/House.prefab");
        if (existingHouse != null)
        {
            for (int i = 0; i < 24; i++)
            {
                float a = Mathf.PI * 2 * i / 24f;
                Vector3 p = new Vector3(Mathf.Cos(a) * 192f, 0, Mathf.Sin(a) * 192f);
                // Keep Outer Ward prefab houses clear of Shiganshina grid houses.
                switch (i + 1)
                {
                    case 3:  p = new Vector3(197.3f, 0, 71.8f); break;
                    case 4:  p = new Vector3(150f, 0, 150f); break;
                    case 5:  p = new Vector3(71.8f, 0, 197.3f); break;
                    case 9:  p = new Vector3(-71.8f, 0, 197.3f); break;
                    case 10: p = new Vector3(-150f, 0, 150f); break;
                    case 11: p = new Vector3(-197.3f, 0, 71.8f); break;
                    case 15: p = new Vector3(-197.3f, 0, -71.8f); break;
                    case 16: p = new Vector3(-150f, 0, -150f); break;
                    case 17: p = new Vector3(-71.8f, 0, -197.3f); break;
                    case 21: p = new Vector3(71.8f, 0, -197.3f); break;
                    case 22: p = new Vector3(150f, 0, -150f); break;
                    case 23: p = new Vector3(197.3f, 0, -71.8f); break;
                }
                GameObject house = (GameObject)PrefabUtility.InstantiatePrefab(existingHouse, scene);
                house.name = "Existing House Model | Outer Ward " + (i + 1).ToString("00");
                house.transform.SetParent(district, true);
                house.transform.SetPositionAndRotation(p, Quaternion.LookRotation(new Vector3(-p.x, 0, -p.z)));
                house.transform.localScale = Vector3.one * (0.82f + (i % 4) * .08f);
                SetStatic(house);
            }
        }
        Debug.Log("Shiganshina residential district contains " + buildings + " generated climbable homes and 24 reused project homes.");
    }

    static void AddHouse(Transform parent, MeshSet meshes, MaterialSet mats, Vector3 position, Quaternion rotation, int archetype, int palette)
    {
        GameObject existingHouse = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Buildings/House.prefab");
        if (existingHouse != null)
        {
            GameObject prefabHouse = (GameObject)PrefabUtility.InstantiatePrefab(existingHouse, parent.gameObject.scene);
            prefabHouse.name = "Existing House Model | Grid " + archetype;
            prefabHouse.transform.SetParent(parent, false);
            prefabHouse.transform.SetPositionAndRotation(position, rotation);
            float[] scaleByArchetype = { 1.00f, 1.18f, 1.08f, 1.22f };
            float s = scaleByArchetype[Mathf.Clamp(archetype, 0, scaleByArchetype.Length - 1)];
            prefabHouse.transform.localScale = Vector3.one * s;
            SetStatic(prefabHouse);
            return;
        }

        // Fallback if House.prefab is missing
        GameObject house = new GameObject("Shiganshina House " + archetype);
        house.transform.SetParent(parent, false);
        house.transform.SetPositionAndRotation(position, rotation);
        house.isStatic = true;
        MeshFilter filter = house.AddComponent<MeshFilter>(); filter.sharedMesh = meshes.houses[archetype];
        MeshRenderer renderer = house.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = new[] { mats.stone, mats.roofPalette[palette], mats.plasterPalette[palette], mats.glass };
        renderer.allowOcclusionWhenDynamic = true;
        BoxCollider body = house.AddComponent<BoxCollider>();
        float[] widths = { 8.8f, 11.5f, 10f, 13f }, depths = { 10.5f, 12f, 10.8f, 11.2f }, heights = { 7f, 9.2f, 8f, 8.2f }, roof = { 3.4f, 4.3f, 4f, 4.1f };
        body.center = new Vector3(0, heights[archetype] * .5f, 0);
        body.size = new Vector3(widths[archetype], heights[archetype], depths[archetype]);
        MeshCollider gableCollider = house.AddComponent<MeshCollider>();
        gableCollider.convex = false;
        gableCollider.sharedMesh = meshes.houses[archetype];
        AddHouseChimneyColliders(house.transform, widths[archetype], depths[archetype], heights[archetype], roof[archetype]);
        float roofRun = widths[archetype] * 1.16f * .5f;
        float roofDepth = depths[archetype] * 1.12f;
        float angle = Mathf.Atan2(roof[archetype], roofRun) * Mathf.Rad2Deg;
        float slope = Mathf.Sqrt(roofRun * roofRun + roof[archetype] * roof[archetype]);
        AddRoofCollider(house.transform, -1, roofRun, roofDepth, heights[archetype], roof[archetype], slope, angle);
        AddRoofCollider(house.transform, 1, roofRun, roofDepth, heights[archetype], roof[archetype], slope, angle);
        GameObject low = new GameObject("Distant House LOD");
        low.transform.SetParent(house.transform, false);
        low.transform.localPosition = Vector3.zero;
        low.AddComponent<MeshFilter>().sharedMesh = meshes.houseLod;
        MeshRenderer lowRenderer = low.AddComponent<MeshRenderer>();
        lowRenderer.sharedMaterials = new[] { mats.stone, mats.roofPalette[palette], mats.plasterPalette[palette], mats.glass };
        LODGroup group = house.AddComponent<LODGroup>();
        group.SetLODs(new[] {
            new LOD(.10f, new Renderer[] { renderer }),
            new LOD(.018f, new Renderer[] { lowRenderer })
        });
        group.RecalculateBounds();
        SetStatic(house);
    }

    static void AddRoofCollider(Transform parent, int side, float roofRun, float roofDepth, float wallHeight, float roofHeight, float slope, float angle)
    {
        GameObject roof = new GameObject("Walkable Pitched Roof"); roof.transform.SetParent(parent, false);
        roof.transform.localPosition = new Vector3(side * roofRun * .5f, wallHeight + roofHeight * .50f, 0);
        roof.transform.localRotation = Quaternion.Euler(0, 0, side < 0 ? angle : -angle);
        BoxCollider collider = roof.AddComponent<BoxCollider>();
        const float thickness = .12f;
        collider.size = new Vector3(slope, thickness, roofDepth);
        // Put the upper face on the rendered plane so the player does not float
        // above it and ODM raycasts hit the same surface the player can stand on.
        collider.center = new Vector3(0, -thickness * .5f, 0);
    }

    static void AddHouseChimneyColliders(Transform house, float width, float depth, float wallHeight, float roofHeight)
    {
        float chimneyZ = depth * .12f;
        float roofRun = width * 1.16f * .5f;
        for (int side = -1; side <= 1; side += 2)
        {
            float chimneyX = side * width * .30f;
            float roofSurfaceY = wallHeight + roofHeight * (1f - Mathf.Abs(chimneyX) / roofRun);
            float chimneyBase = roofSurfaceY + .02f;
            BoxCollider stack = house.gameObject.AddComponent<BoxCollider>();
            stack.center = new Vector3(chimneyX, chimneyBase + 1.8f, chimneyZ);
            stack.size = new Vector3(.9f, 3.8f, .9f);

            BoxCollider cap = house.gameObject.AddComponent<BoxCollider>();
            cap.center = new Vector3(chimneyX, chimneyBase + 3.8f, chimneyZ);
            cap.size = new Vector3(1.2f, .3f, 1.2f);
        }
    }

    static void CreateCourtyard(Transform parent, MaterialSet mats, MeshSet meshes, float x, float z, System.Random random)
    {
        GameObject garden = new GameObject("Pocket Garden and Well"); garden.transform.SetParent(parent, false);
        GameObject patch = GameObject.CreatePrimitive(PrimitiveType.Cube);
        patch.name = "Green Courtyard"; patch.transform.SetParent(garden.transform, false);
        patch.transform.position = new Vector3(x, -.03f, z); patch.transform.localScale = new Vector3(8f, .15f, 8f);
        patch.GetComponent<MeshRenderer>().sharedMaterial = mats.grass;
        UnityEngine.Object.DestroyImmediate(patch.GetComponent<Collider>());
        GameObject well = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        well.name = "Stone Well"; well.transform.SetParent(garden.transform, false);
        well.transform.position = new Vector3(x + (float)random.NextDouble() * 3f - 1.5f, .65f, z);
        well.transform.localScale = new Vector3(1.5f, .65f, 1.5f);
        well.GetComponent<MeshRenderer>().sharedMaterial = mats.stone;
        well.GetComponent<Collider>().enabled = true;
        SetStatic(garden.gameObject);
    }

    static void BuildLandmark(Transform parent, MeshSet meshes, MaterialSet mats)
    {
        Transform root = new GameObject("The Great Commandery | District Landmark").transform;
        root.SetParent(parent, false);
        GameObject building = MeshObject("Great Commandery and Spired Bell Tower", meshes.landmark, root,
            new[] { mats.stone, mats.cobble, mats.glass, mats.roof }, false);
        ConfigureLandmarkColliders(building);
        SetStatic(building);
        // The separate oversized forecourt slab used to cover the approach and
        // make the building look closed. The modeled stairs now lead directly
        // to the ground-level portal without that obstructing block.
        GameObject fountain = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        fountain.name = "Civic Fountain"; fountain.transform.SetParent(root, false);
        fountain.transform.localPosition = new Vector3(38f, .55f, -20f); fountain.transform.localScale = new Vector3(10f, .55f, 10f);
        fountain.GetComponent<MeshRenderer>().sharedMaterial = mats.cobble;
        UseExactPrimitiveMeshCollider(fountain);
        SetStatic(fountain);
        GameObject water = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        water.name = "Fountain Basin Water"; water.transform.SetParent(root, false);
        water.transform.localPosition = new Vector3(38f, 1.07f, -20f); water.transform.localScale = new Vector3(7.8f, .045f, 7.8f);
        water.GetComponent<MeshRenderer>().sharedMaterial = mats.water;
        UseExactPrimitiveMeshCollider(water);
        CreateLandmarkLight(root);
        SetStatic(root.gameObject);
    }

    static void UseExactPrimitiveMeshCollider(GameObject target)
    {
        Collider primitiveCollider = target.GetComponent<Collider>();
        if (primitiveCollider != null)
            UnityEngine.Object.DestroyImmediate(primitiveCollider);

        MeshFilter meshFilter = target.GetComponent<MeshFilter>();
        if (meshFilter == null || meshFilter.sharedMesh == null)
            return;

        MeshCollider meshCollider = target.AddComponent<MeshCollider>();
        meshCollider.sharedMesh = meshFilter.sharedMesh;
        meshCollider.convex = false;
    }

    static void ConfigureLandmarkColliders(GameObject building)
    {
        foreach (BoxCollider oldCollider in building.GetComponents<BoxCollider>())
            UnityEngine.Object.DestroyImmediate(oldCollider);
        List<GameObject> obsoleteRoofColliders = new List<GameObject>();
        foreach (Transform child in building.transform)
            if (child.name.StartsWith("Commandery Climbable Roof") ||
                child.name.StartsWith("Commandery Foundation Collider") ||
                child.name == "Commandery Lower Foundation Collider" ||
                child.name.StartsWith("Commandery Upper Plinth Collider") ||
                child.name.StartsWith("Commandery Stair Collider") ||
                child.name.StartsWith("Commandery Entry Landing Collider") ||
                child.name.StartsWith("Hall ") || child.name.StartsWith("Entry ") || child.name.StartsWith("Exit ") ||
                child.name == "Keep Collider" || child.name == "Bell Tower Collider")
                obsoleteRoofColliders.Add(child.gameObject);
        foreach (GameObject old in obsoleteRoofColliders) UnityEngine.Object.DestroyImmediate(old);

        // Match the masonry and solid lower core, closing the under-building
        // passage while keeping the stair approach and elevated entry walkable.
        AddBoxCollider(building.transform, "Commandery Foundation Collider Left", new Vector3(-20.75f, 1.4f, 0), new Vector3(24.5f, 2.8f, 44f), Quaternion.identity);
        AddBoxCollider(building.transform, "Commandery Foundation Collider Right", new Vector3(20.75f, 1.4f, 0), new Vector3(24.5f, 2.8f, 44f), Quaternion.identity);
        AddBoxCollider(building.transform, "Commandery Lower Foundation Collider", new Vector3(0f, 1.9f, -3.5f), new Vector3(39f, 3.8f, 37f), Quaternion.identity);
        AddBoxCollider(building.transform, "Commandery Upper Plinth Collider Left", new Vector3(-19.5f, 3.25f, 0), new Vector3(22f, .9f, 40f), Quaternion.identity);
        AddBoxCollider(building.transform, "Commandery Upper Plinth Collider Right", new Vector3(19.5f, 3.25f, 0), new Vector3(22f, .9f, 40f), Quaternion.identity);
        for (int i = 0; i < 16; i++)
            AddBoxCollider(building.transform, "Commandery Stair Collider " + (i + 1).ToString("00"),
                new Vector3(0, .14f + i * .235f, -42f + i * 1.30f), new Vector3(22f + i * .55f, .28f, 1.42f), Quaternion.identity);
        AddBoxCollider(building.transform, "Commandery Entry Landing Collider", new Vector3(0, 3.8f, -19.5f),
            new Vector3(17f, .4f, 5f), Quaternion.identity);
        AddBoxCollider(building.transform, "Hall Floor Collider", new Vector3(0, 3.85f, -3.5f), new Vector3(39f, .3f, 37f), Quaternion.identity);
        AddBoxCollider(building.transform, "Hall Back Wall Collider", new Vector3(0, 15f, 15.8f), new Vector3(43f, 22f, 2f), Quaternion.identity);
        AddBoxCollider(building.transform, "Hall Left Wall Collider", new Vector3(-20.5f, 15f, 0), new Vector3(2f, 22f, 32f), Quaternion.identity);
        AddBoxCollider(building.transform, "Hall Right Wall Collider", new Vector3(20.5f, 15f, 0), new Vector3(2f, 22f, 32f), Quaternion.identity);
        AddBoxCollider(building.transform, "Hall Front Left Wall Collider", new Vector3(-15.25f, 15f, -15.8f), new Vector3(12.5f, 22f, 2f), Quaternion.identity);
        AddBoxCollider(building.transform, "Hall Front Right Wall Collider", new Vector3(15.25f, 15f, -15.8f), new Vector3(12.5f, 22f, 2f), Quaternion.identity);
        AddBoxCollider(building.transform, "Entry Outer Left Jamb Collider", new Vector3(-9f, 9.5f, -17.5f), new Vector3(1.8f, 19f, 2.2f), Quaternion.identity);
        AddBoxCollider(building.transform, "Entry Outer Right Jamb Collider", new Vector3(9f, 9.5f, -17.5f), new Vector3(1.8f, 19f, 2.2f), Quaternion.identity);
        AddBoxCollider(building.transform, "Entry Inner Left Jamb Collider", new Vector3(-9f, 9.5f, -15.0f), new Vector3(1.2f, 19f, 2.8f), Quaternion.identity);
        AddBoxCollider(building.transform, "Entry Inner Right Jamb Collider", new Vector3(9f, 9.5f, -15.0f), new Vector3(1.2f, 19f, 2.8f), Quaternion.identity);
        AddBoxCollider(building.transform, "Entry Outer Lintel Collider", new Vector3(0, 19f, -17.5f), new Vector3(20f, 1.7f, 2.2f), Quaternion.identity);
        AddBoxCollider(building.transform, "Entry Inner Lintel Collider", new Vector3(0, 19f, -15.0f), new Vector3(19f, 1.4f, 2.8f), Quaternion.identity);
        AddBoxCollider(building.transform, "Hall Roof Ridge Collider", new Vector3(0, 26.5f, 0), new Vector3(47f, 1.1f, 38f), Quaternion.identity);
        // Exact non-convex MeshCollider below handles both sloped roof planes cleanly
        // (old Commandery Climbable Roof Left/Right boxes floated above the visual tiles).
        // Use exact non-convex MeshCollider on the Commandery mesh so the front/back triangular
        // pediments and roof slopes are 100% solid with zero invisible flat stair ledges.
        MeshFilter buildingMf = building.GetComponent<MeshFilter>();
        if (buildingMf != null && buildingMf.sharedMesh != null)
        {
            MeshCollider mc = building.GetComponent<MeshCollider>();
            if (mc == null) mc = building.AddComponent<MeshCollider>();
            mc.sharedMesh = buildingMf.sharedMesh;
            mc.convex = false;
        }
        foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
            AddBoxCollider(building.transform, "Keep Collider", new Vector3(sx * 22f, 21f, sz * 17f),
                new Vector3(10.5f, 38f, 10.5f), Quaternion.identity);
        AddBoxCollider(building.transform, "Bell Tower Collider", new Vector3(0, 36f, 5f),
            new Vector3(13f, 20f, 13f), Quaternion.identity);
    }

    static void CreateLandmarkLight(Transform parent)
    {
        for (int side = -1; side <= 1; side += 2)
        {
            GameObject lamp = new GameObject("Entry Lantern"); lamp.transform.SetParent(parent, false);
            lamp.transform.localPosition = new Vector3(side * 8.5f, 8.2f, -20f);
            Light light = lamp.AddComponent<Light>(); light.type = LightType.Point; light.color = new Color(1f, .69f, .39f); light.intensity = 1.1f; light.range = 10f;
        }
    }

    static void AddBoxCollider(Transform parent, string name, Vector3 center, Vector3 size, Quaternion rotation)
    {
        GameObject child = new GameObject(name);
        child.transform.SetParent(parent, false);
        child.transform.localPosition = center;
        child.transform.localRotation = rotation;
        child.AddComponent<BoxCollider>().size = size;
    }

    static void BuildWall(Transform parent, MeshSet meshes, MaterialSet mats)
    {
        Transform root = new GameObject("Massive Maria Wall | 26m parapet and 36m watchtowers").transform;
        root.SetParent(parent, false);
        int count = 112;
        for (int i = 0; i < count; i++)
        {
            float angle = i * Mathf.PI * 2f / count;
            float degrees = angle * Mathf.Rad2Deg;
            float fromSouth = Mathf.Abs(Mathf.DeltaAngle(degrees, -90f));
            if (fromSouth < 8.6f) continue;
            Vector3 p = new Vector3(Mathf.Cos(angle) * WallRadius, 0, Mathf.Sin(angle) * WallRadius);
            GameObject segment = MeshObject("Wall Segment " + i.ToString("000"), meshes.wall, root, new[] { mats.stone, mats.cobble, mats.stone }, false);
            segment.transform.SetPositionAndRotation(p, Quaternion.Euler(0, degrees, 0));
            BoxCollider collider = segment.AddComponent<BoxCollider>(); collider.center = new Vector3(0, 12.4f, 0); collider.size = new Vector3(12.4f, 25f, 10.8f);
            SetStatic(segment);
        }
        for (int i = 0; i < 16; i++)
        {
            float angle = i * Mathf.PI * 2 / 16f;
            if (Mathf.Abs(Mathf.DeltaAngle(angle * Mathf.Rad2Deg, -90f)) < 11) continue;
            Vector3 p = new Vector3(Mathf.Cos(angle) * WallRadius, 0, Mathf.Sin(angle) * WallRadius);
            GameObject tower = MeshObject("Wall Watchtower " + (i + 1).ToString("00"), meshes.tower, root, new[] { mats.stone, mats.cobble, mats.roof }, false);
            tower.transform.SetPositionAndRotation(p, Quaternion.Euler(0, angle * Mathf.Rad2Deg, 0));
            BoxCollider collider = tower.AddComponent<BoxCollider>(); collider.center = new Vector3(0, 17f, 0); collider.size = new Vector3(14f, 34f, 14f);
            SetStatic(tower);
        }
        GameObject gate = MeshObject("South District Gate | Open Passage", meshes.gate, root, new[] { mats.stone, mats.cobble, mats.roof }, false);
        gate.transform.SetPositionAndRotation(new Vector3(0, 0, -WallRadius), Quaternion.identity);
        BoxCollider[] gates = gate.GetComponents<BoxCollider>();
        if (gates.Length == 0)
        {
            foreach (float x in new[] { -19f, 19f })
            {
                BoxCollider collider = gate.AddComponent<BoxCollider>(); collider.center = new Vector3(x, 15f, 0); collider.size = new Vector3(13f, 30f, 16f);
            }
        }
        SetStatic(gate);
    }

    static void BuildMarkets(Transform parent, MeshSet meshes, MaterialSet mats)
    {
        Transform root = new GameObject("Markets, Inns and Street Furnishings").transform; root.SetParent(parent, false);
        Vector3[] stalls = { new Vector3(-39,-1.42f,-12), new Vector3(39,-1.42f,-12), new Vector3(-42,-1.42f,16), new Vector3(42,-1.42f,16), new Vector3(-75,-1.42f,75), new Vector3(75,-1.42f,75) };
        for (int i = 0; i < stalls.Length; i++)
        {
            GameObject stall = MeshObject("Covered Market Stall " + (i + 1), meshes.stall, root, new[] { mats.timber, mats.stone, mats.roofPalette[i % mats.roofPalette.Length] }, false);
            stall.transform.SetPositionAndRotation(stalls[i], Quaternion.Euler(0, i % 2 == 0 ? 0 : 90, 0));
            stall.AddComponent<BoxCollider>().size = new Vector3(5.2f, 4.8f, 3.5f); SetStatic(stall);
        }
        System.Random random = new System.Random(2981);
        for (int i = 0; i < 72; i++)
        {
            float angle = (float)random.NextDouble() * Mathf.PI * 2;
            float radius = random.Next(48, 184);
            Vector3 p = new Vector3(Mathf.Cos(angle) * radius, .061f, Mathf.Sin(angle) * radius);
            GameObject barrel = MeshObject("Roadside Oak Barrel", meshes.barrel, root, new[] { mats.timber, mats.cobble, mats.stone }, false);
            barrel.transform.SetPositionAndRotation(p, Quaternion.Euler(0, random.Next(0, 360), 0));
            barrel.AddComponent<CapsuleCollider>().height = 1.35f;
            SetStatic(barrel);
        }
        // Old fashioned street lanterns follow the main roads at broad intervals.
        foreach (int road in new[] { -3, 3 }) for (int along = -3; along <= 3; along++)
        {
            if (Mathf.Abs(road * BlockPitch) < 90 && Mathf.Abs(along * BlockPitch) < 65) continue;
            Vector3 p = new Vector3(road * BlockPitch + 6f, 0, along * BlockPitch + 6f);
            if (Mathf.Abs(p.x) > 204 || Mathf.Abs(p.z) > 204) continue;
            GameObject lamp = CreateStreetLamp(root, p, mats);
        }
    }

    static GameObject CreateStreetLamp(Transform parent, Vector3 position, MaterialSet mats)
    {
        GameObject root = new GameObject("Cast-Iron Street Lamp"); root.transform.SetParent(parent, false); root.transform.position = position;
        GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder); pole.transform.SetParent(root.transform, false);
        pole.transform.localPosition = new Vector3(0, 3.0f, 0); pole.transform.localScale = new Vector3(.15f, 3f, .15f);
        pole.GetComponent<MeshRenderer>().sharedMaterial = mats.timber; pole.GetComponent<Collider>().enabled = true;
        GameObject lantern = GameObject.CreatePrimitive(PrimitiveType.Cube); lantern.transform.SetParent(root.transform, false);
        lantern.transform.localPosition = new Vector3(0, 6.1f, 0); lantern.transform.localScale = new Vector3(.54f, .72f, .54f);
        lantern.GetComponent<MeshRenderer>().sharedMaterial = mats.warmLight; lantern.GetComponent<Collider>().enabled = false;
        Light point = lantern.AddComponent<Light>(); point.type = LightType.Point; point.color = new Color(1f, .66f, .36f); point.intensity = .55f; point.range = 7f;
        SetStatic(root); return root;
    }

    static void BuildForests(Transform parent, MeshSet meshes, MaterialSet mats)
    {
        Transform root = new GameObject("Outer Pine Groves and Hill Trees").transform; root.SetParent(parent, false);
        System.Random random = new System.Random(1025);
        for (int i = 0; i < 420; i++)
        {
            float angle = (float)random.NextDouble() * Mathf.PI * 2;
            float radius = 250f + (float)random.NextDouble() * 112f;
            float x = Mathf.Cos(angle) * radius, z = Mathf.Sin(angle) * radius;
            GameObject tree = MeshObject("Pine " + (i + 1).ToString("000"), meshes.tree, root, new[] { mats.timber, mats.foliage, mats.foliage }, false);
            tree.transform.position = new Vector3(x, TerrainHeight(x, z), z);
            float scale = .68f + (float)random.NextDouble() * .64f;
            tree.transform.localScale = new Vector3(scale, scale, scale);
            CapsuleCollider collider = tree.AddComponent<CapsuleCollider>(); collider.center = new Vector3(0, 2.6f, 0); collider.height = 5.4f; collider.radius = .35f;
            SetStatic(tree);
        }
    }

    static float TerrainHeight(float x, float z)
    {
        float dist = new Vector2(x, z).magnitude;
        float fade = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(235, 340, dist));
        float hills = (Mathf.PerlinNoise((x + 470) * .0065f, (z + 120) * .0065f) - .44f) * 80f;
        hills += (Mathf.PerlinNoise((x - 80) * .018f, (z + 310) * .018f) - .5f) * 16f;
        return Mathf.Max(0, hills) * fade;
    }

    static void CreateLighting(Scene scene)
    {
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(.58f, .65f, .72f);
        RenderSettings.ambientEquatorColor = new Color(.52f, .50f, .43f);
        RenderSettings.ambientGroundColor = new Color(.29f, .30f, .24f);
        RenderSettings.ambientIntensity = 1.05f;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(.62f, .67f, .70f);
        RenderSettings.fogStartDistance = 260f;
        RenderSettings.fogEndDistance = 720f;

        GameObject sun = new GameObject("Late-Afternoon Sun"); SceneManager.MoveGameObjectToScene(sun, scene);
        Light light = sun.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.22f;
        light.color = new Color(1f, .91f, .78f); light.shadows = LightShadows.Soft;
        sun.transform.rotation = Quaternion.Euler(43f, -32f, 0);
    }
}
