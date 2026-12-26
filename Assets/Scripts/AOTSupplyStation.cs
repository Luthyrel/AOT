using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>R-key resupply point inside the Shiganshina command hall.</summary>
public sealed class AOTSupplyStation : MonoBehaviour
{
    static readonly List<AOTSupplyStation> Stations = new List<AOTSupplyStation>();
    public float interactionRadius = 7f;
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");

    TextMesh labelText;
    int lastDisplayedSupplies = -1;

    void OnEnable()
    {
        if (!Stations.Contains(this)) Stations.Add(this);
        if (labelText == null)
        {
            Transform label = transform.Find("Resupply label");
            if (label != null) labelText = label.GetComponent<TextMesh>();
        }
        RefreshSupplyLabel(true);
    }

    void OnDisable() { Stations.Remove(this); }

    void Update()
    {
        RefreshSupplyLabel(false);
    }

    void RefreshSupplyLabel(bool force)
    {
        if (labelText == null) return;
        int remaining = AOTProgression.MissionSuppliesRemaining;
        if (!force && remaining == lastDisplayedSupplies) return;
        lastDisplayedSupplies = remaining;
        if (remaining > 0)
        {
            labelText.text = "FIELD RESUPPLY   /   PRESS R\nSUPPLIES: " + remaining;
            labelText.color = new Color(0.92f, 0.8f, 0.48f);
        }
        else
        {
            labelText.text = "FIELD RESUPPLY   /   DEPLETED\nSUPPLIES: 0";
            labelText.color = new Color(0.85f, 0.35f, 0.32f);
        }
    }

    static float ResolveInteriorFloorY(float x, float z, float fallbackY)
    {
        // Raycast downward from below the roof/ceiling and pick the highest valid walkable floor
        // above terrain level (y >= 2f) so we never snap onto the roof or underneath the building.
        RaycastHit[] hits = Physics.RaycastAll(new Vector3(x, 18f, z), Vector3.down, 20f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float bestY = float.MinValue;
        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit h = hits[i];
            if (h.collider == null || h.normal.y < 0.7f) continue;
            if (h.point.y >= 2f && h.point.y <= 15f && h.point.y > bestY)
                bestY = h.point.y;
        }
        if (bestY > float.MinValue)
            return bestY;

        // Secondary fallback: if nothing hit in [2, 15], accept the lowest upward surface >= 0.
        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit h = hits[i];
            if (h.collider == null || h.normal.y < 0.7f) continue;
            if (h.point.y >= 0f && h.point.y > bestY)
                bestY = h.point.y;
        }
        return bestY > float.MinValue ? bestY : fallbackY;
    }

    public static void EnsureInScene()
    {
        Stations.RemoveAll(station => station == null || station.gameObject.scene != SceneManager.GetActiveScene());
        if (Stations.Count > 0) return;

        float floorY = ResolveInteriorFloorY(0f, 3.5f, 3.72f);
        GameObject root = new GameObject("District Command Resupply");
        root.transform.position = new Vector3(0f, floorY, 3.5f);
        AOTSupplyStation station = root.AddComponent<AOTSupplyStation>();

        Material iron = MakeMaterial("Resupply Iron", new Color(0.19f, 0.22f, 0.24f), 0.78f, 0.76f);
        Material glass = MakeMaterial("Resupply Signal Glass", new Color(0.18f, 0.67f, 0.76f), 0.48f, 0.9f);
        Material brass = MakeMaterial("Resupply Brass", new Color(0.62f, 0.43f, 0.2f), 0.72f, 0.68f);

        // Dais sits flush on floorY (height = 2 * 0.16 = 0.32 -> top at floorY + 0.32).
        const float daisHeight = 0.32f;
        const float capsuleHalfHeight = 1.275f; // Unity Capsule total height = 2 * localScale.y
        GameObject dais = CreatePrimitive(root.transform, PrimitiveType.Cylinder, "Circular service dais",
            new Vector3(0f, floorY + 0.16f, 3.5f), new Vector3(13.4f, 0.16f, 3.1f), iron);
        // Primitive Cylinder uses a CapsuleCollider which expands to max(scale.x, scale.z) as a huge invisible sphere.
        Collider daisCollider = dais.GetComponent<Collider>();
        if (daisCollider != null) daisCollider.enabled = false;

        float daisTopY = floorY + daisHeight;
        for (int i = 0; i < 4; i++)
        {
            float x = (i - 1.5f) * 3.5f;
            Vector3 center = new Vector3(x, daisTopY + capsuleHalfHeight, 3.5f);
            GameObject capsule = CreatePrimitive(root.transform, PrimitiveType.Capsule,
                "Sealed resupply capsule " + (i + 1), center, new Vector3(1.05f, capsuleHalfHeight, 1.05f), iron);
            Collider collider = capsule.GetComponent<Collider>();
            if (collider != null) collider.enabled = false;

            GameObject crown = CreatePrimitive(root.transform, PrimitiveType.Cylinder, "Capsule crown",
                new Vector3(x, daisTopY + capsuleHalfHeight * 2f - 0.12f, 3.5f),
                new Vector3(1.14f, 0.12f, 1.14f), brass);
            Collider crownCollider = crown.GetComponent<Collider>();
            if (crownCollider != null) crownCollider.enabled = false;
            GameObject foot = CreatePrimitive(root.transform, PrimitiveType.Cylinder, "Capsule foot",
                new Vector3(x, daisTopY + 0.12f, 3.5f),
                new Vector3(1.14f, 0.12f, 1.14f), brass);
            Collider footCollider = foot.GetComponent<Collider>();
            if (footCollider != null) footCollider.enabled = false;
            GameObject core = CreatePrimitive(root.transform, PrimitiveType.Capsule, "Visible gas and blade core",
                center, new Vector3(0.38f, 0.825f, 0.38f), glass);
            Collider coreCollider = core.GetComponent<Collider>();
            if (coreCollider != null) coreCollider.enabled = false;
            Light indicator = new GameObject("Capsule status lamp").AddComponent<Light>();
            indicator.transform.SetParent(root.transform, false);
            indicator.transform.position = new Vector3(x, daisTopY + capsuleHalfHeight * 2f + 0.28f, 3.5f);
            indicator.color = new Color(0.22f, 0.8f, 0.9f);
            indicator.intensity = 0.7f;
            indicator.range = 3f;
        }

        GameObject sign = new GameObject("Resupply label");
        sign.transform.SetParent(root.transform, false);
        sign.transform.position = new Vector3(0f, daisTopY + capsuleHalfHeight * 2f + 0.85f, 2.7f);
        TextMesh text = sign.AddComponent<TextMesh>();
        text.text = "FIELD RESUPPLY   /   PRESS R\nSUPPLIES: " + AOTProgression.MissionSuppliesRemaining;
        text.anchor = TextAnchor.MiddleCenter;
        text.alignment = TextAlignment.Center;
        text.fontSize = 64;
        text.characterSize = 0.075f;
        text.color = new Color(0.92f, 0.8f, 0.48f);
        station.labelText = text;
        station.RefreshSupplyLabel(true);
    }

    public static bool IsAnyInRange(Transform player)
    {
        return FindNearbyStation(player) != null;
    }

    public static bool CanBeginReload(TitanPlayerController player)
    {
        return player != null && AOTProgression.MissionActive &&
               AOTProgression.MissionSuppliesRemaining > 0 && FindNearbyStation(player.transform) != null;
    }

    public static bool CompleteReload(TitanPlayerController player, TitanODMController odm)
    {
        if (player == null || odm == null || !AOTProgression.MissionActive) return false;
        AOTSupplyStation station = FindNearbyStation(player.transform);
        if (station == null || !AOTProgression.RefillAtStation()) return false;
        odm.RefillGas();
        return true;
    }

    // Kept for existing call sites; station interaction now uses the timed flow above.
    public static bool TryUseNearby(TitanPlayerController player, TitanODMController odm)
    {
        if (player == null || odm == null || !AOTProgression.MissionActive) return false;
        AOTSupplyStation station = FindNearbyStation(player.transform);
        if (station == null || !AOTProgression.RefillAtStation()) return false;
        odm.RefillGas();
        return true;
    }

    static AOTSupplyStation FindNearbyStation(Transform player)
    {
        if (player == null) return null;
        for (int i = 0; i < Stations.Count; i++)
        {
            AOTSupplyStation station = Stations[i];
            if (station == null || (station.transform.position - player.transform.position).sqrMagnitude > station.interactionRadius * station.interactionRadius)
                continue;
            return station;
        }
        return null;
    }

    static GameObject CreatePrimitive(Transform parent, PrimitiveType type, string objectName, Vector3 position, Vector3 scale, Material material)
    {
        GameObject instance = GameObject.CreatePrimitive(type);
        instance.name = objectName;
        instance.transform.SetParent(parent, true);
        instance.transform.position = position;
        instance.transform.localScale = scale;
        Renderer renderer = instance.GetComponent<Renderer>();
        if (renderer != null) renderer.sharedMaterial = material;
        return instance;
    }

    static Material MakeMaterial(string name, Color color, float metallic, float smoothness)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        if (shader == null) return null;
        Material material = new Material(shader) { name = name };
        if (material.HasProperty(BaseColorId)) material.SetColor(BaseColorId, color);
        if (material.HasProperty(ColorId)) material.SetColor(ColorId, color);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
        return material;
    }
}
