using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AOT.Shiganshina
{
    /// <summary>
    /// Ensures every generated "Shiganshina House *" in ShiganshinaDistrict uses the
    /// project's existing House.prefab model ("Existing House Model | Outer Ward XX")
    /// instead of procedural box-houses. Runs cleanly on scene load so it works immediately
    /// even before baking replacements in the Editor.
    /// </summary>
    public static class AOTExistingHouseApplier
    {
        public const string TargetSceneName = "ShiganshinaDistrict";
        private const string ExistingHousePrefix = "Existing House Model";
        private const string GeneratedHousePrefix = "Shiganshina House ";
        private const string RuntimeCloneMarker = "ExistingHouse_Instance";

        private static bool _subscribed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            if (!_subscribed)
            {
                SceneManager.sceneLoaded += OnSceneLoaded;
                _subscribed = true;
            }

            ApplyToScene(SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ApplyToScene(scene);
        }

        public static int ApplyToScene(Scene scene)
        {
            if (!scene.IsValid() || scene.name != TargetSceneName)
                return 0;

            GameObject template = FindExistingHouseTemplate(scene);
            if (template == null)
                return 0;

            var targets = new List<GameObject>();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name.StartsWith(GeneratedHousePrefix))
                        targets.Add(t.gameObject);
                }
            }

            int replaced = 0;
            foreach (GameObject house in targets)
            {
                if (house == null) continue;

                // Clean up any previously attached procedural HeroHouse visuals
                Transform oldHero = house.transform.Find("HeroHouse_Visual");
                if (oldHero != null) Object.Destroy(oldHero.gameObject);
                Transform oldProps = house.transform.Find("HeroHouse_Props");
                if (oldProps != null) Object.Destroy(oldProps.gameObject);

                // Skip if already replaced at runtime
                if (house.transform.Find(RuntimeCloneMarker) != null)
                    continue;

                Vector3 pos = house.transform.position;
                Quaternion rot = house.transform.rotation;
                float scale = GetScaleForHouseName(house.name);

                // Disable old procedural mesh, distant LOD, and colliders so House.prefab owns both visuals & collisions
                DisableGeneratedHouseVisualsAndColliders(house);

                GameObject clone = Object.Instantiate(template, house.transform.parent);
                clone.name = ExistingHousePrefix + " | " + house.name + " (" + RuntimeCloneMarker + ")";
                clone.transform.SetPositionAndRotation(pos, rot);
                clone.transform.localScale = Vector3.one * scale;
                clone.SetActive(true);

                // Put lightweight marker inside original object so we never double-spawn
                var marker = new GameObject(RuntimeCloneMarker);
                marker.transform.SetParent(house.transform, false);
                marker.SetActive(false);

                replaced++;
            }

            if (replaced > 0)
                Debug.Log($"[AOT] Replaced {replaced} generated houses with Existing House Model.");

            return replaced;
        }

        public static GameObject FindExistingHouseTemplate(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name.StartsWith(ExistingHousePrefix) && !t.name.Contains(RuntimeCloneMarker))
                        return t.gameObject;
                }
            }
            return null;
        }

        public static float GetScaleForHouseName(string name)
        {
            if (name.EndsWith("1")) return 1.18f;
            if (name.EndsWith("2")) return 1.08f;
            if (name.EndsWith("3")) return 1.22f;
            return 1.00f;
        }

        private static void DisableGeneratedHouseVisualsAndColliders(GameObject house)
        {
            var lodGroup = house.GetComponent<LODGroup>();
            if (lodGroup != null) lodGroup.enabled = false;

            var mr = house.GetComponent<MeshRenderer>();
            if (mr != null) mr.enabled = false;

            foreach (var col in house.GetComponents<Collider>())
                col.enabled = false;

            foreach (Transform child in house.transform)
            {
                if (child.name == RuntimeCloneMarker) continue;
                child.gameObject.SetActive(false);
            }
        }
    }
}
