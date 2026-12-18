using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
static class AOTTitanPrefabInstaller
{
    const string ModelPath = "Assets/Titans/Titan1.fbx";
    const string ControllerPath = "Assets/Titans/TitanAnimator.controller";
    const string PrefabPath = "Assets/Resources/AOTBasicTitan.prefab";

    static AOTTitanPrefabInstaller()
    {
        EditorApplication.delayCall += EnsureTitanPrefab;
    }

    static void EnsureTitanPrefab()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null) return;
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
            instance.transform.localScale = Vector3.one * 150f;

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
                nape.localPosition = new Vector3(-0.0052f, 1.478f, -0.1045f);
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
            PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(instance);
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }
}
