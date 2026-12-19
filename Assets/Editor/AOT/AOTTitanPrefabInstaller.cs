using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
static class AOTTitanPrefabInstaller
{
    const string ModelPath = "Assets/Titans/Titan1.fbx";
    const string ControllerPath = "Assets/Titans/TitanAnimator.controller";
    const string PrefabPath = "Assets/Resources/AOTBasicTitan.prefab";
    const string InstalledVersionKey = "AOT.BasicTitanPrefabScaleVersion";
    const int InstalledVersion = 3;
    const long LegacyVisualTransformId = 533193074659131909L;

    static AOTTitanPrefabInstaller()
    {
        EditorApplication.delayCall += EnsureTitanPrefab;
    }

    static void EnsureTitanPrefab()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null &&
            EditorPrefs.GetInt(InstalledVersionKey, 0) >= InstalledVersion) return;
        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        if (model == null) return;

        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
            AssetDatabase.CreateFolder("Assets", "Resources");
        GameObject instance = PrefabUtility.InstantiatePrefab(model) as GameObject;
        if (instance == null) return;
        try
        {
            instance.name = "AOT Basic Titan";
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            // The legacy scene scales the Titan root by 5 and its visual rig by
            // 150. Scaling the root by 150 also multiplied its collider and AI
            // space, making every spawned Titan enormous.
            instance.transform.localScale = Vector3.one * 5f;
            ApplyLegacyVisualScale(instance);

            Animator animator = instance.GetComponent<Animator>();
            if (animator == null) animator = instance.AddComponent<Animator>();
            animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
            if (animator.runtimeAnimatorController == null) return;
            animator.applyRootMotion = false;

            TitanAI ai = instance.GetComponent<TitanAI>();
            if (ai == null) ai = instance.AddComponent<TitanAI>();
            ai.animator = animator;

            Transform nape = instance.transform.Find("NapePoint");
            if (nape == null)
            {
                GameObject point = new GameObject("NapePoint");
                nape = point.transform;
                nape.SetParent(instance.transform, false);
                // The Titan root is scaled by 5, so this small local lift moves
                // the valid strike point about 35 cm up onto the nape.
                nape.localPosition = new Vector3(-0.0052f, 1.548f, -0.1045f);
            }

            TitanHealth health = instance.GetComponent<TitanHealth>();
            if (health == null) health = instance.AddComponent<TitanHealth>();
            health.maxHealth = 3;
            health.napePoint = nape;
            health.barHeight = 10f;
            health.barWidth = 1.5f;
            health.barOffset = new Vector3(0f, 0.5f, -0.3f);

            CapsuleCollider capsule = instance.GetComponent<CapsuleCollider>();
            if (capsule == null) capsule = instance.AddComponent<CapsuleCollider>();
            capsule.radius = 0.2f;
            capsule.height = 1.8f;
            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath);
            if (savedPrefab != null)
                EditorPrefs.SetInt(InstalledVersionKey, InstalledVersion);
        }
        finally
        {
            Object.DestroyImmediate(instance);
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    static void ApplyLegacyVisualScale(GameObject instance)
    {
        string modelGuid = AssetDatabase.AssetPathToGUID(ModelPath);
        Transform[] transforms = instance.GetComponentsInChildren<Transform>(true);
        bool matchedLegacyTransform = false;
        foreach (Transform candidate in transforms)
        {
            Transform source = PrefabUtility.GetCorrespondingObjectFromSource(candidate);
            if (source == null || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out string guid, out long fileId))
                continue;
            if (guid != modelGuid || fileId != LegacyVisualTransformId) continue;
            candidate.localScale = Vector3.one * 150f;
            matchedLegacyTransform = true;
            break;
        }

        if (matchedLegacyTransform) return;

        // Fallback to the top-level visual rig on FBX revisions that assign a
        // different internal file ID while keeping the root collider at scale 5.
        foreach (SkinnedMeshRenderer renderer in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            Transform visualRoot = renderer.transform;
            while (visualRoot.parent != null && visualRoot.parent != instance.transform)
                visualRoot = visualRoot.parent;
            if (visualRoot != instance.transform)
            {
                visualRoot.localScale = Vector3.one * 150f;
                return;
            }
        }
    }
}
