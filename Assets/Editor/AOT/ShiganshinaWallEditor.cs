#if UNITY_EDITOR
using AOT.Shiganshina;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AOT.Shiganshina.Editor
{
    public static class ShiganshinaWallEditor
    {
        [MenuItem("AOT/Shiganshina Wall/Upgrade Wall System (Seamless Anime Wall)")]
        public static void UpgradeWallSystem()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || scene.name != AOTShiganshinaWallUpgrader.TargetSceneName)
            {
                EditorUtility.DisplayDialog(
                    "Shiganshina Wall",
                    $"Lütfen önce '{AOTShiganshinaWallUpgrader.TargetSceneName}' sahnesini açın.",
                    "Tamam"
                );
                return;
            }

            GameObject wall = AOTShiganshinaWallUpgrader.ApplyUpgrade(scene, true);
            if (wall != null)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                Selection.activeGameObject = wall;
            }
        }

        [MenuItem("AOT/Shiganshina Wall/Reset Original Wall")]
        public static void ResetWallSystem()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid()) return;

            AOTShiganshinaWallUpgrader.ResetToOriginal(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[AOT] Original Shiganshina wall restored.");
        }
    }
}
#endif
