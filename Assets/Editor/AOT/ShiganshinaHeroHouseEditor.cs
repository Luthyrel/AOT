#if UNITY_EDITOR
using System.Collections.Generic;
using AOT.Shiganshina;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AOT.Shiganshina.Editor
{
    public static class ShiganshinaHeroHouseEditor
    {
        private const string ExistingHousePrefabPath = "Assets/Prefabs/Buildings/House.prefab";
        private const string GeneratedHousePrefix = "Shiganshina House ";

        [MenuItem("AOT/Shiganshina Houses/Replace All With Existing House.prefab")]
        public static void ReplaceAllWithExistingHousePrefab()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || scene.name != AOTExistingHouseApplier.TargetSceneName)
            {
                EditorUtility.DisplayDialog(
                    "Shiganshina Houses",
                    $"Lütfen önce '{AOTExistingHouseApplier.TargetSceneName}' sahnesini açın.",
                    "Tamam"
                );
                return;
            }

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ExistingHousePrefabPath);
            if (prefab == null)
            {
                EditorUtility.DisplayDialog(
                    "Shiganshina Houses",
                    $"'{ExistingHousePrefabPath}' bulunamadı.",
                    "Tamam"
                );
                return;
            }

            var targets = new List<GameObject>();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name.StartsWith(GeneratedHousePrefix))
                        targets.Add(t.gameObject);
                }
            }

            if (targets.Count == 0)
            {
                EditorUtility.DisplayDialog(
                    "Shiganshina Houses",
                    "Değiştirilecek 'Shiganshina House *' objesi bulunamadı.",
                    "Tamam"
                );
                return;
            }

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Replace All Shiganshina Houses With Existing House.prefab");
            int undoGroup = Undo.GetCurrentGroup();

            int count = 0;
            foreach (GameObject oldHouse in targets)
            {
                if (oldHouse == null) continue;

                Transform parent = oldHouse.transform.parent;
                Vector3 pos = oldHouse.transform.position;
                Quaternion rot = oldHouse.transform.rotation;
                float scale = AOTExistingHouseApplier.GetScaleForHouseName(oldHouse.name);
                bool isStatic = oldHouse.isStatic;

                GameObject newHouse = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                Undo.RegisterCreatedObjectUndo(newHouse, "Create Existing House Prefab");
                newHouse.name = "Existing House Model | Grid " + count.ToString("000");
                newHouse.transform.SetParent(parent, false);
                newHouse.transform.SetPositionAndRotation(pos, rot);
                newHouse.transform.localScale = Vector3.one * scale;
                SetStaticRecursive(newHouse, isStatic);

                Undo.DestroyObjectImmediate(oldHouse);
                count++;
            }

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[AOT] Permanently replaced {count} generated houses with {ExistingHousePrefabPath}.");
        }

        private static void SetStaticRecursive(GameObject go, bool isStatic)
        {
            go.isStatic = isStatic;
            foreach (Transform child in go.transform)
                SetStaticRecursive(child.gameObject, isStatic);
        }
    }
}
#endif
