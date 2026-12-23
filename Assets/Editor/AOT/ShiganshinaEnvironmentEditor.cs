#if UNITY_EDITOR
using System.IO;
using AOT.Shiganshina;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AOT.Shiganshina.Editor
{
    public static class ShiganshinaEnvironmentEditor
    {
        private const string PrefabsFolder = "Assets/Shiganshina/Prefabs/EnvironmentProps";
        private const string ExistingHousePrefabPath = "Assets/Prefabs/Buildings/House.prefab";

        [MenuItem("AOT/Shiganshina Environment/Apply Visual Upgrade")]
        public static void ApplyVisualUpgrade()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || scene.name != AOTShiganshinaEnvironmentUpgrader.TargetSceneName)
            {
                EditorUtility.DisplayDialog(
                    "Shiganshina Environment",
                    $"Lütfen önce '{AOTShiganshinaEnvironmentUpgrader.TargetSceneName}' sahnesini açın.",
                    "Tamam"
                );
                return;
            }

            GameObject housePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ExistingHousePrefabPath);
            GameObject root = AOTShiganshinaEnvironmentUpgrader.ApplyUpgrade(scene, markStatic: true, housePrefabOverride: housePrefab);
            if (root != null)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                Selection.activeGameObject = root;
                Debug.Log("[AOT] Shiganshina reference-accurate environment upgrade baked into scene.");
            }
        }

        [MenuItem("AOT/Shiganshina Environment/Reset Visual Upgrade")]
        public static void ResetVisualUpgrade()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid()) return;

            AOTShiganshinaEnvironmentUpgrader.ResetUpgrade(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[AOT] Shiganshina environment upgrade removed.");
        }

        [MenuItem("AOT/Shiganshina Environment/Export Street Prop Prefabs")]
        public static void ExportStreetPropPrefabs()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Shiganshina/Prefabs"))
                AssetDatabase.CreateFolder("Assets/Shiganshina", "Prefabs");
            if (!AssetDatabase.IsValidFolder(PrefabsFolder))
                AssetDatabase.CreateFolder("Assets/Shiganshina/Prefabs", "EnvironmentProps");

            Material[] palette = AOTShiganshinaEnvironmentUpgrader.BuildPalette();
            string[] types =
            {
                "Handcart", "MarketStall", "Bench", "Barrel", "Crate",
                "FirewoodStack", "PlanterBox", "StreetLantern"
            };

            foreach (string t in types)
            {
                GameObject temp = AOTShiganshinaEnvironmentUpgrader.CreateStandaloneProp(t, palette);
                string prefabPath = Path.Combine(PrefabsFolder, $"EnvProp_{t}.prefab").Replace("\\", "/");
                PrefabUtility.SaveAsPrefabAsset(temp, prefabPath);
                Object.DestroyImmediate(temp);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[AOT] Exported {types.Length} reusable street prop prefabs to {PrefabsFolder}.");
        }
    }
}
#endif
