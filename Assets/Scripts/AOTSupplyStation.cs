using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>R-key resupply point inside the Shiganshina HQ command hall.</summary>
public sealed class AOTSupplyStation : MonoBehaviour
{
    static readonly List<AOTSupplyStation> Stations = new List<AOTSupplyStation>();
    public float interactionRadius = 7f;
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");
    static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    static readonly int MainTexId = Shader.PropertyToID("_MainTex");

    const float LabelWorldHeightOffset = 0.98f;
    const float LabelVisibleDistance = 14f;
    const int CylinderCount = 6;

    static Texture2D cachedPillTexture;
    static Texture2D cachedSteelTexture;
    static GUIStyle cachedLabelStyle;

    Transform playerTransform;

    void OnEnable()
    {
        if (!Stations.Contains(this)) Stations.Add(this);
    }

    void OnDisable()
    {
        Stations.Remove(this);
    }

    void OnGUI()
    {
        if (!AOTProgression.MissionActive) return;

        Camera cam = Camera.main;
        if (cam == null) return;

        if (playerTransform == null)
        {
            TitanPlayerController player = FindAnyObjectByType<TitanPlayerController>();
            if (player != null) playerTransform = player.transform;
        }

        Vector3 distRef = playerTransform != null ? playerTransform.position : cam.transform.position;
        if ((transform.position - distRef).sqrMagnitude > LabelVisibleDistance * LabelVisibleDistance)
            return;

        Vector3 worldAnchor = transform.position + Vector3.up * LabelWorldHeightOffset;
        Vector3 screenPos = cam.WorldToScreenPoint(worldAnchor);
        if (screenPos.z <= 0f) return;

        int remaining = AOTProgression.MissionSuppliesRemaining;
        int maxSupplies = Mathf.Max(remaining, AOTProgression.GetSupplyCount(AOTProgression.SelectedMission));
        string labelText = remaining > 0
            ? $"REFILLS: {remaining} / {maxSupplies} [R]"
            : $"REFILLS: 0 / {maxSupplies}";

        EnsureGuiAssets();

        float scale = Mathf.Clamp(Screen.height / 1080f, 0.72f, 1.35f);
        float pillW = 330f * scale;
        float pillH = 62f * scale;
        float guiX = screenPos.x - pillW * 0.5f;
        float guiY = (Screen.height - screenPos.y) - pillH * 0.5f;
        Rect pillRect = new Rect(guiX, guiY, pillW, pillH);

        GUI.DrawTexture(pillRect, cachedPillTexture, ScaleMode.StretchToFill, true);

        cachedLabelStyle.fontSize = Mathf.RoundToInt(25f * scale);
        cachedLabelStyle.normal.textColor = remaining > 0
            ? new Color(0.95f, 0.80f, 0.41f, 1f)
            : new Color(0.86f, 0.38f, 0.34f, 1f);
        GUI.Label(pillRect, labelText, cachedLabelStyle);
    }

    static void EnsureGuiAssets()
    {
        if (cachedPillTexture == null)
            cachedPillTexture = BuildPillTexture(256, 64);

        if (cachedLabelStyle == null)
        {
            cachedLabelStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Normal,
                richText = false,
                wordWrap = false,
                clipping = TextClipping.Overflow
            };
        }
    }

    static Texture2D BuildPillTexture(int width, int height)
    {
        Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = "AOT_RefillPill_Tex",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };

        float halfH = height * 0.5f;
        float radius = halfH - 1.5f;
        float borderThickness = 3.2f;
        Color fillColor = new Color(0.06f, 0.05f, 0.04f, 0.92f);
        Color borderColor = new Color(0.90f, 0.70f, 0.31f, 1f);
        Color clearColor = new Color(0f, 0f, 0f, 0f);

        Color[] pixels = new Color[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float px = x + 0.5f;
                float py = y + 0.5f;
                float cx = Mathf.Clamp(px, halfH, width - halfH);
                float dx = px - cx;
                float dy = py - halfH;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);

                if (dist > radius + 1f)
                {
                    pixels[y * width + x] = clearColor;
                }
                else if (dist > radius)
                {
                    float aa = 1f - Mathf.Clamp01(dist - radius);
                    Color c = borderColor;
                    c.a *= aa;
                    pixels[y * width + x] = c;
                }
                else if (dist > radius - borderThickness)
                {
                    float innerBlend = Mathf.Clamp01((radius - borderThickness + 1f) - dist);
                    pixels[y * width + x] = Color.Lerp(borderColor, fillColor, innerBlend * 0.5f);
                }
                else
                {
                    pixels[y * width + x] = fillColor;
                }
            }
        }

        tex.SetPixels(pixels);
        tex.Apply(false, true);
        return tex;
    }

    static Texture2D BuildBrushedSteelTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            name = "AOT_GasCylinderSteel_Tex",
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear
        };

        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            float ny = y / (float)size;
            for (int x = 0; x < size; x++)
            {
                float nx = x / (float)size;
                // Subtle mottled weathered steel patina matching the reference tanks
                float blotchA = Mathf.PerlinNoise(nx * 5.5f + 1.3f, ny * 5.5f + 2.7f);
                float blotchB = Mathf.PerlinNoise(nx * 13f + 7.1f, ny * 11f + 4.9f);
                float brush = Mathf.PerlinNoise(nx * 40f, ny * 4f);
                float shade = Mathf.Lerp(0.76f, 1.06f, blotchA * 0.55f + blotchB * 0.30f + brush * 0.15f);

                // Cool slate-steel metallic tint
                float r = Mathf.Clamp01(0.56f * shade);
                float g = Mathf.Clamp01(0.60f * shade);
                float b = Mathf.Clamp01(0.66f * shade);
                pixels[y * size + x] = new Color(r, g, b, 1f);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply(true, true);
        return tex;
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
        root.AddComponent<AOTSupplyStation>();

        if (cachedSteelTexture == null)
            cachedSteelTexture = BuildBrushedSteelTexture(128);

        Material steelMat = MakeMaterial("Resupply Steel", Color.white, 0.76f, 0.48f, cachedSteelTexture);
        Material bandMat = MakeMaterial("Resupply Dark Band", new Color(0.14f, 0.15f, 0.17f), 0.55f, 0.38f);
        Material pipeMat = MakeMaterial("Resupply Valve Steel", new Color(0.46f, 0.49f, 0.54f), 0.80f, 0.52f);
        Material dialMat = MakeMaterial("Resupply Gauge Dial", new Color(0.86f, 0.86f, 0.84f), 0.12f, 0.60f);
        Material hoseBlackMat = MakeLineMaterial("Resupply Black Hose", new Color(0.08f, 0.08f, 0.09f));
        Material hoseBraidMat = MakeLineMaterial("Resupply Braid Hose", new Color(0.56f, 0.59f, 0.64f));

        const float spacing = 0.64f;
        const float bodyDiameter = 0.48f;
        const float bodyHeight = 1.62f; // Unity Cylinder total height = 2 * localScale.y
        const float domeCenterY = bodyHeight;
        const float bandDiameter = bodyDiameter + 0.032f;
        float[] bandHeights = { 0.22f, 0.78f, 1.40f };

        for (int i = 0; i < CylinderCount; i++)
        {
            float localX = (i - (CylinderCount - 1) * 0.5f) * spacing;
            GameObject tank = new GameObject("Gas Cylinder " + (i + 1));
            tank.transform.SetParent(root.transform, false);
            tank.transform.localPosition = new Vector3(localX, 0f, 0f);

            // Flat-bottomed steel cylinder body sitting directly on floorY
            CreateVisualPrimitive(tank.transform, PrimitiveType.Cylinder, "Body",
                new Vector3(0f, bodyHeight * 0.5f, 0f),
                new Vector3(bodyDiameter, bodyHeight * 0.5f, bodyDiameter), steelMat);

            // Smooth rounded steel dome top
            CreateVisualPrimitive(tank.transform, PrimitiveType.Sphere, "Dome",
                new Vector3(0f, domeCenterY, 0f),
                new Vector3(bodyDiameter, bodyDiameter * 1.12f, bodyDiameter), steelMat);

            // 3 dark horizontal clamping bands
            for (int b = 0; b < bandHeights.Length; b++)
            {
                CreateVisualPrimitive(tank.transform, PrimitiveType.Cylinder, "Band " + (b + 1),
                    new Vector3(0f, bandHeights[b], 0f),
                    new Vector3(bandDiameter, 0.038f, bandDiameter), bandMat);
            }

            // Valve neck rising out of the dome top
            float domeTopY = domeCenterY + bodyDiameter * 0.52f;
            CreateVisualPrimitive(tank.transform, PrimitiveType.Cylinder, "Valve Neck",
                new Vector3(0f, domeTopY + 0.09f, 0f),
                new Vector3(0.068f, 0.11f, 0.068f), pipeMat);

            // Small horizontal valve T-bar outlet extending right (+X)
            GameObject tBar = CreateVisualPrimitive(tank.transform, PrimitiveType.Cylinder, "Valve Outlet",
                new Vector3(0.055f, domeTopY + 0.17f, 0f),
                new Vector3(0.042f, 0.06f, 0.042f), pipeMat);
            tBar.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);

            // Top pressure gauge on left (-X)
            CreateVisualPrimitive(tank.transform, PrimitiveType.Cylinder, "Gauge Stem",
                new Vector3(-0.075f, domeTopY + 0.18f, -0.02f),
                new Vector3(0.026f, 0.06f, 0.026f), bandMat);

            GameObject gaugeBody = CreateVisualPrimitive(tank.transform, PrimitiveType.Cylinder, "Gauge Body",
                new Vector3(-0.075f, domeTopY + 0.255f, -0.02f),
                new Vector3(0.095f, 0.018f, 0.095f), bandMat);
            gaugeBody.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            GameObject gaugeFace = CreateVisualPrimitive(tank.transform, PrimitiveType.Cylinder, "Gauge Face",
                new Vector3(-0.075f, domeTopY + 0.255f, -0.032f),
                new Vector3(0.076f, 0.012f, 0.076f), dialMat);
            gaugeFace.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            // Side fitting attached to middle band (+X)
            CreateVisualPrimitive(tank.transform, PrimitiveType.Cube, "Side Fitting",
                new Vector3(bodyDiameter * 0.5f + 0.025f, bandHeights[1] - 0.04f, 0f),
                new Vector3(0.045f, 0.11f, 0.055f), pipeMat);

            // Thin curved black hose arcing off the top-right outlet down to the middle fitting
            AddCurvedHose(tank.transform, "Black Side Hose", new Vector3[]
            {
                new Vector3(0.11f, domeTopY + 0.17f, 0f),
                new Vector3(0.28f, domeTopY + 0.11f, 0.02f),
                new Vector3(0.35f, 1.56f, 0.02f),
                new Vector3(0.34f, 1.15f, 0.01f),
                new Vector3(bodyDiameter * 0.5f + 0.035f, bandHeights[1] - 0.02f, 0f)
            }, 0.014f, hoseBlackMat);

            // Diagonal steel-braid hose sweeping across the lower front side
            AddCurvedHose(tank.transform, "Diagonal Braided Hose", new Vector3[]
            {
                new Vector3(-0.22f, bandHeights[1] + 0.08f, -0.10f),
                new Vector3(-0.18f, 0.62f, -0.22f),
                new Vector3(-0.06f, 0.36f, -0.26f),
                new Vector3(0.08f, 0.12f, -0.25f)
            }, 0.022f, hoseBraidMat);
        }
    }

    static void AddCurvedHose(Transform parent, string objectName, Vector3[] localPoints, float width, Material mat)
    {
        GameObject hoseGo = new GameObject(objectName);
        hoseGo.transform.SetParent(parent, false);
        LineRenderer lr = hoseGo.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.positionCount = localPoints.Length;
        lr.SetPositions(localPoints);
        lr.startWidth = width;
        lr.endWidth = width;
        lr.numCapVertices = 4;
        lr.numCornerVertices = 4;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        if (mat != null) lr.sharedMaterial = mat;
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

    static GameObject CreateVisualPrimitive(Transform parent, PrimitiveType type, string objectName, Vector3 localPosition, Vector3 localScale, Material material)
    {
        GameObject instance = GameObject.CreatePrimitive(type);
        instance.name = objectName;
        instance.transform.SetParent(parent, false);
        instance.transform.localPosition = localPosition;
        instance.transform.localScale = localScale;
        Collider col = instance.GetComponent<Collider>();
        if (col != null) col.enabled = false;
        Renderer renderer = instance.GetComponent<Renderer>();
        if (renderer != null && material != null) renderer.sharedMaterial = material;
        return instance;
    }

    static Material MakeMaterial(string name, Color color, float metallic, float smoothness, Texture2D baseMap = null)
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
        if (baseMap != null)
        {
            if (material.HasProperty(BaseMapId)) material.SetTexture(BaseMapId, baseMap);
            if (material.HasProperty(MainTexId)) material.SetTexture(MainTexId, baseMap);
        }
        return material;
    }

    static Material MakeLineMaterial(string name, Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader == null) return null;
        Material material = new Material(shader) { name = name };
        if (material.HasProperty(BaseColorId)) material.SetColor(BaseColorId, color);
        if (material.HasProperty(ColorId)) material.SetColor(ColorId, color);
        return material;
    }
}
