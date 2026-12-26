using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Anime-style polygonal cyan energy dome spawned around a downed Tybur player.
/// Blocks Titans physically from entering while allowing teammates to move and revive freely.
/// </summary>
public sealed class AOTTyburBarrier : MonoBehaviour
{
    public const float DefaultRadius = 5.5f;

    private static readonly Dictionary<Transform, AOTTyburBarrier> ActiveBarriers =
        new Dictionary<Transform, AOTTyburBarrier>();

    private Transform trackedOwner;
    private float barrierRadius = DefaultRadius;
    private readonly List<LineRenderer> ringLines = new List<LineRenderer>();
    private readonly List<LineRenderer> strutLines = new List<LineRenderer>();
    private Material lineMaterial;
    private Material shellMaterial;
    private GameObject shellObject;
    private float pulseTime;

    public static AOTTyburBarrier EnsureForPlayer(Transform owner, float radius = DefaultRadius)
    {
        if (owner == null) return null;
        if (ActiveBarriers.TryGetValue(owner, out AOTTyburBarrier existing) && existing != null)
        {
            existing.barrierRadius = Mathf.Max(2.5f, radius);
            return existing;
        }

        GameObject root = new GameObject("Tybur_EnergyBarrier_" + owner.name);
        root.transform.position = owner.position;
        AOTTyburBarrier barrier = root.AddComponent<AOTTyburBarrier>();
        barrier.trackedOwner = owner;
        barrier.barrierRadius = Mathf.Max(2.5f, radius);
        barrier.BuildVisuals();
        ActiveBarriers[owner] = barrier;
        return barrier;
    }

    public static void RemoveForPlayer(Transform owner)
    {
        if (owner == null) return;
        if (ActiveBarriers.TryGetValue(owner, out AOTTyburBarrier barrier))
        {
            ActiveBarriers.Remove(owner);
            if (barrier != null) Destroy(barrier.gameObject);
        }
    }

    public static void ClearAll()
    {
        foreach (var kv in ActiveBarriers)
            if (kv.Value != null) Destroy(kv.Value.gameObject);
        ActiveBarriers.Clear();
    }

    void BuildVisuals()
    {
        // Sprites/Default and UI/Default are in GraphicsSettings AlwaysIncludedShaders,
        // guaranteeing zero shader-stripping or pink/missing visuals in standalone builds.
        Shader lineShader = Shader.Find("Sprites/Default");
        if (lineShader == null) lineShader = Shader.Find("UI/Default");
        if (lineShader != null)
        {
            lineMaterial = new Material(lineShader);
            lineMaterial.color = new Color(0.18f, 0.88f, 1f, 0.95f);
        }

        // Translucent energy dome shell (no collider — never blocks players)
        shellObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        shellObject.name = "BarrierShell";
        shellObject.transform.SetParent(transform, false);
        shellObject.transform.localPosition = Vector3.up * 0.2f;
        shellObject.transform.localScale = Vector3.one * (barrierRadius * 2f);
        Collider shellCol = shellObject.GetComponent<Collider>();
        if (shellCol != null) Destroy(shellCol);

        if (lineShader != null)
        {
            shellMaterial = new Material(lineShader);
            shellMaterial.color = new Color(0.12f, 0.72f, 1f, 0.11f);
            shellMaterial.renderQueue = 3000;
            Renderer r = shellObject.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = shellMaterial;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }
        else
        {
            shellObject.SetActive(false);
        }

        // Polygonal horizontal latitude rings (hex/decagonal anime energy shield)
        int[] sides = { 12, 12, 10, 8 };
        float[] elevations = { 0.08f, 0.34f, 0.62f, 0.85f };
        for (int i = 0; i < elevations.Length; i++)
        {
            LineRenderer lr = CreateLine("Ring_" + i, 0.075f, true);
            BuildPolygonRing(lr, sides[i], elevations[i]);
            ringLines.Add(lr);
        }

        // Diagonal/meridian geometric energy struts converging at apex
        int meridianCount = 6;
        for (int m = 0; m < meridianCount; m++)
        {
            float angle = (m / (float)meridianCount) * Mathf.PI * 2f;
            LineRenderer lr = CreateLine("Strut_" + m, 0.06f, false);
            int steps = 6;
            lr.positionCount = steps + 1;
            for (int s = 0; s <= steps; s++)
            {
                float t = s / (float)steps;
                float phi = Mathf.Lerp(0.06f, Mathf.PI * 0.49f, t);
                float r = Mathf.Cos(phi) * barrierRadius;
                float y = Mathf.Sin(phi) * barrierRadius * 0.82f;
                lr.SetPosition(s, new Vector3(Mathf.Cos(angle) * r, y, Mathf.Sin(angle) * r));
            }
            strutLines.Add(lr);
        }
    }

    LineRenderer CreateLine(string objName, float width, bool loop)
    {
        GameObject go = new GameObject(objName);
        go.transform.SetParent(transform, false);
        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.loop = loop;
        lr.startWidth = width;
        lr.endWidth = width;
        lr.sharedMaterial = lineMaterial;
        lr.startColor = new Color(0.22f, 0.90f, 1f, 0.95f);
        lr.endColor = new Color(0.08f, 0.56f, 1f, 0.90f);
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        return lr;
    }

    void BuildPolygonRing(LineRenderer lr, int sides, float normalizedHeight)
    {
        float phi = normalizedHeight * Mathf.PI * 0.5f;
        float r = Mathf.Cos(phi) * barrierRadius;
        float y = Mathf.Sin(phi) * barrierRadius * 0.82f;
        lr.positionCount = sides;
        for (int i = 0; i < sides; i++)
        {
            float a = (i / (float)sides) * Mathf.PI * 2f;
            lr.SetPosition(i, new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r));
        }
    }

    void LateUpdate()
    {
        if (trackedOwner == null || !AOTProgression.MissionActive)
        {
            Destroy(gameObject);
            return;
        }

        transform.position = trackedOwner.position;
        pulseTime += Time.deltaTime;
        transform.Rotate(Vector3.up, 18f * Time.deltaTime, Space.World);

        float pulse = 0.72f + Mathf.Sin(pulseTime * 3.8f) * 0.28f;
        Color c1 = new Color(0.20f, 0.92f, 1f, pulse);
        Color c2 = new Color(0.10f, 0.55f, 1f, pulse * 0.85f);
        for (int i = 0; i < ringLines.Count; i++)
        {
            if (ringLines[i] == null) continue;
            ringLines[i].startColor = c1;
            ringLines[i].endColor = c2;
        }
        for (int i = 0; i < strutLines.Count; i++)
        {
            if (strutLines[i] == null) continue;
            strutLines[i].startColor = c2;
            strutLines[i].endColor = c1;
        }

        PushTitansOutside();
    }

    /// <summary>Physically prevents Titans from entering the barrier radius without affecting players.</summary>
    void PushTitansOutside()
    {
        if (AOTMultiplayer.IsConnected && !AOTMultiplayer.IsHost) return;

        var titans = TitanHealth.ActiveTitans;
        Vector3 center = transform.position;
        float broadRadius = barrierRadius + 4f;
        float broadRadiusSqr = broadRadius * broadRadius;
        for (int i = 0; i < titans.Count; i++)
        {
            TitanHealth titan = titans[i];
            if (titan == null || titan.IsDead) continue;

            Vector3 delta = titan.transform.position - center;
            delta.y = 0f;
            if (delta.sqrMagnitude > broadRadiusSqr) continue;

            CharacterController cc = titan.GetComponent<CharacterController>();
            float titanRadius = cc != null ? cc.radius : 0.4f;
            float minDist = barrierRadius + titanRadius + 0.35f;

            float dist = delta.magnitude;
            if (dist >= minDist) continue;

            Vector3 pushDir = dist > 0.001f ? delta / dist : titan.transform.forward * -1f;
            Vector3 push = pushDir * (minDist - dist);
            if (cc != null && cc.enabled)
                cc.Move(push);
            else
                titan.transform.position += push;
        }
    }

    void OnDestroy()
    {
        if (trackedOwner != null && ActiveBarriers.TryGetValue(trackedOwner, out AOTTyburBarrier current) && current == this)
            ActiveBarriers.Remove(trackedOwner);
        if (lineMaterial != null) Destroy(lineMaterial);
        if (shellMaterial != null) Destroy(shellMaterial);
    }
}
