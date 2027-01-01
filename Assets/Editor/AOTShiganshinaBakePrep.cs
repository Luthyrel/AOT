#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Safe Unity Editor helper to prepare static flags for Shiganshina Occlusion Culling
/// and Light Baking without touching map geometry, house placement, or destructible buildings.
/// </summary>
public static class AOTShiganshinaBakePrep
{
    static readonly string[] OccluderRoots =
    {
        "Shiganshina_Seamless_Anime_Wall",
        "Shiganshina_Tier_Walls_And_Ramps",
        "Shiganshina_WatchTower_01"
    };

    static readonly string[] StaticGroundAndDetailRoots =
    {
        "Shiganshina_Urban_Layout",
        "Shiganshina_Real_Terrain",
        "Shiganshina_Anime_Environment_Details"
    };

    // Destructible by Titans — MUST NOT be OccluderStatic, BatchingStatic, or ContributeGI.
    static readonly string[] ExcludedDestructibleRoots =
    {
        "Shiganshina_Medieval_Houses"
    };

    [MenuItem("Tools/AOT/Performans/Shiganshina Bake Hazırlığını Uygula")]
    public static void ApplyStaticBakeFlags()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid())
        {
            Debug.LogWarning("[AOT Bake Prep] Aktif sahne bulunamadı.");
            return;
        }

        int occluderCount = 0;
        int receiverCount = 0;
        int skippedCount = 0;
        int changedCount = 0;

        StaticEditorFlags wallFlags =
            StaticEditorFlags.OccluderStatic |
            StaticEditorFlags.OccludeeStatic |
            StaticEditorFlags.BatchingStatic |
            StaticEditorFlags.ContributeGI |
            StaticEditorFlags.ReflectionProbeStatic;

        StaticEditorFlags groundFlags =
            StaticEditorFlags.OccludeeStatic |
            StaticEditorFlags.BatchingStatic |
            StaticEditorFlags.ContributeGI |
            StaticEditorFlags.ReflectionProbeStatic;

        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            GameObject root = roots[i];
            if (root == null) continue;

            if (MatchesAny(root.name, ExcludedDestructibleRoots))
            {
                skippedCount += root.GetComponentsInChildren<Transform>(true).Length;
                continue;
            }

            bool isWallRoot = MatchesAny(root.name, OccluderRoots);
            bool isGroundRoot = MatchesAny(root.name, StaticGroundAndDetailRoots);
            if (!isWallRoot && !isGroundRoot)
                continue;

            ApplyRecursive(root.transform, isWallRoot, wallFlags, groundFlags,
                ref occluderCount, ref receiverCount, ref skippedCount, ref changedCount);
        }

        if (changedCount > 0)
            EditorSceneManager.MarkSceneDirty(scene);

        Debug.Log(
            $"[AOT Bake Prep] Tamamlandı ({scene.name}): " +
            $"Değiştirilen={changedCount}, Occluder/Wall={occluderCount}, Static Ground/Detail={receiverCount}, Atlanan (Dinamik/Yıkılabilir)={skippedCount}. " +
            (changedCount > 0
                ? "Şimdi Unity'de Occlusion Culling ve Lighting bake çalıştırabilirsiniz."
                : "Tüm flag'ler zaten güncel; sahne kirletilmedi."));
    }

    static void ApplyRecursive(
        Transform node,
        bool isWallRoot,
        StaticEditorFlags wallFlags,
        StaticEditorFlags groundFlags,
        ref int occluderCount,
        ref int receiverCount,
        ref int skippedCount,
        ref int changedCount)
    {
        GameObject go = node.gameObject;
        if (IsDynamicOrProtected(go))
        {
            skippedCount += node.GetComponentsInChildren<Transform>(true).Length;
            return;
        }

        MeshRenderer meshRenderer = go.GetComponent<MeshRenderer>();
        bool hasTerrain = go.GetComponent<Terrain>() != null;
        if (meshRenderer != null || hasTerrain)
        {
            bool allowOccluder = isWallRoot && meshRenderer != null && HasOpaqueMaterial(meshRenderer);
            StaticEditorFlags targetFlags = allowOccluder ? wallFlags : groundFlags;
            StaticEditorFlags current = GameObjectUtility.GetStaticEditorFlags(go);
            if (current != targetFlags)
            {
                Undo.RecordObject(go, "Apply Shiganshina Bake Static Flags");
                GameObjectUtility.SetStaticEditorFlags(go, targetFlags);
                EditorUtility.SetDirty(go);
                changedCount++;
            }

            if (allowOccluder) occluderCount++;
            else receiverCount++;
        }

        for (int i = 0; i < node.childCount; i++)
        {
            ApplyRecursive(node.GetChild(i), isWallRoot, wallFlags, groundFlags,
                ref occluderCount, ref receiverCount, ref skippedCount, ref changedCount);
        }
    }

    static bool HasOpaqueMaterial(MeshRenderer renderer)
    {
        Material[] mats = renderer.sharedMaterials;
        if (mats == null || mats.Length == 0) return false;
        for (int i = 0; i < mats.Length; i++)
        {
            Material mat = mats[i];
            if (mat == null) return false;
            if (mat.renderQueue >= (int)UnityEngine.Rendering.RenderQueue.Transparent)
                return false;
        }
        return true;
    }

    static bool MatchesAny(string name, string[] candidates)
    {
        for (int i = 0; i < candidates.Length; i++)
        {
            if (string.Equals(name, candidates[i], System.StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    static bool IsDynamicOrProtected(GameObject go)
    {
        if (go.GetComponent<Animator>() != null) return true;
        if (go.GetComponent<Rigidbody>() != null) return true;
        if (go.GetComponent<CharacterController>() != null) return true;
        if (go.GetComponent<ParticleSystem>() != null) return true;
        if (go.GetComponent<Light>() != null) return true;
        if (go.GetComponent<Camera>() != null) return true;
        if (go.GetComponent("Unity.Netcode.NetworkObject") != null) return true;
        return false;
    }
}
#endif
