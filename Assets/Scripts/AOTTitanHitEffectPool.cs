using System.Collections.Generic;
using UnityEngine;

/// <summary>Pooled localized slash/impact VFX for Titan sword hits.</summary>
public sealed class AOTTitanHitEffectPool : MonoBehaviour
{
    private const int InitialPoolSize = 10;
    private const int MaxPoolSize = 32;
    private const float EffectLifetime = 0.42f;

    private static AOTTitanHitEffectPool instance;

    private sealed class EffectInstance
    {
        public GameObject root;
        public ParticleSystem particles;
        public Transform slashQuad;
        public MeshRenderer slashRenderer;
        public float elapsed;
        public bool active;
    }

    private readonly List<EffectInstance> pool = new List<EffectInstance>(InitialPoolSize);
    private readonly List<EffectInstance> activeEffects = new List<EffectInstance>(InitialPoolSize);
    private Material particleMaterial;
    private Material slashMaterial;

    public static void Spawn(Vector3 worldPosition, Vector3 worldNormal)
    {
        EnsureInstance();
        if (instance == null) return;
        instance.SpawnInternal(worldPosition, worldNormal);
    }

    private static void EnsureInstance()
    {
        if (instance != null) return;
        GameObject host = new GameObject("AOT Titan Hit Effect Pool");
        DontDestroyOnLoad(host);
        instance = host.AddComponent<AOTTitanHitEffectPool>();
        instance.InitializePool();
    }

    private void InitializePool()
    {
        Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (particleShader == null) particleShader = Shader.Find("Particles/Standard Unlit");
        if (particleShader == null) particleShader = Shader.Find("Sprites/Default");

        particleMaterial = new Material(particleShader);
        SetMaterialColor(particleMaterial, new Color(0.95f, 0.16f, 0.14f, 0.95f));

        slashMaterial = new Material(particleShader);
        SetMaterialColor(slashMaterial, new Color(1f, 0.85f, 0.62f, 0.95f));

        for (int i = 0; i < InitialPoolSize; i++)
            pool.Add(CreateEffect());
    }

    private static void SetMaterialColor(Material mat, Color color)
    {
        if (mat == null) return;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
    }

    private EffectInstance CreateEffect()
    {
        GameObject root = new GameObject("TitanHitEffect");
        root.transform.SetParent(transform, false);
        root.SetActive(false);

        ParticleSystem ps = root.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 0.25f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.36f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 7.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.18f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.92f, 0.12f, 0.10f, 1f),
            new Color(1f, 0.42f, 0.18f, 1f));
        main.gravityModifier = 0.65f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 18;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 14) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 42f;
        shape.radius = 0.08f;

        var colorOverLifetime = ps.colorOverLifetime;
        colorOverLifetime.enabled = true;
        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.6f, 0.35f), 0f), new GradientColorKey(new Color(0.65f, 0.05f, 0.05f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        colorOverLifetime.color = gradient;

        var sizeOverLifetime = ps.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.15f));

        ParticleSystemRenderer psRenderer = ps.GetComponent<ParticleSystemRenderer>();
        psRenderer.sharedMaterial = particleMaterial;
        psRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        psRenderer.receiveShadows = false;

        GameObject slash = GameObject.CreatePrimitive(PrimitiveType.Quad);
        slash.name = "SlashMark";
        Collider slashCollider = slash.GetComponent<Collider>();
        if (slashCollider != null) Destroy(slashCollider);
        slash.transform.SetParent(root.transform, false);
        slash.transform.localScale = new Vector3(1.1f, 0.16f, 1f);
        slash.transform.localRotation = Quaternion.Euler(0f, 0f, 35f);
        MeshRenderer slashRenderer = slash.GetComponent<MeshRenderer>();
        slashRenderer.sharedMaterial = slashMaterial;
        slashRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        slashRenderer.receiveShadows = false;

        return new EffectInstance
        {
            root = root,
            particles = ps,
            slashQuad = slash.transform,
            slashRenderer = slashRenderer
        };
    }

    private void SpawnInternal(Vector3 worldPosition, Vector3 worldNormal)
    {
        EffectInstance effect = null;
        for (int i = 0; i < pool.Count; i++)
        {
            if (!pool[i].active)
            {
                effect = pool[i];
                break;
            }
        }

        if (effect == null)
        {
            if (pool.Count < MaxPoolSize)
            {
                effect = CreateEffect();
                pool.Add(effect);
            }
            else if (activeEffects.Count > 0)
            {
                effect = activeEffects[0];
                activeEffects.RemoveAt(0);
            }
        }

        if (effect == null) return;

        Vector3 safeNormal = worldNormal.sqrMagnitude > 0.001f ? worldNormal.normalized : Vector3.up;
        effect.root.transform.SetPositionAndRotation(worldPosition, Quaternion.LookRotation(safeNormal));
        effect.slashQuad.localRotation = Quaternion.Euler(0f, 0f, Random.Range(-55f, 55f));
        effect.slashQuad.localScale = new Vector3(1.15f, 0.18f, 1f);
        if (effect.slashRenderer != null) effect.slashRenderer.enabled = true;
        var emission = effect.particles.emission;
        short burstCount = AOTGameRuntime.IsLowParticles ? (short)5 : (short)14;
        emission.SetBurst(0, new ParticleSystem.Burst(0f, burstCount));
        effect.elapsed = 0f;
        effect.active = true;
        effect.root.SetActive(true);
        effect.particles.Clear();
        effect.particles.Play();
        activeEffects.Add(effect);
    }

    private void Update()
    {
        if (activeEffects.Count == 0) return;

        float dt = Time.deltaTime;
        for (int i = activeEffects.Count - 1; i >= 0; i--)
        {
            EffectInstance effect = activeEffects[i];
            effect.elapsed += dt;
            float slashProgress = Mathf.Clamp01(effect.elapsed / 0.16f);
            if (effect.slashQuad != null)
            {
                float width = Mathf.Lerp(1.35f, 0.2f, slashProgress);
                float height = Mathf.Lerp(0.22f, 0.02f, slashProgress);
                effect.slashQuad.localScale = new Vector3(width, height, 1f);
            }
            if (effect.slashRenderer != null && slashProgress >= 1f)
                effect.slashRenderer.enabled = false;

            if (effect.elapsed >= EffectLifetime)
            {
                effect.active = false;
                effect.root.SetActive(false);
                activeEffects.RemoveAt(i);
            }
        }
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        if (particleMaterial != null) Destroy(particleMaterial);
        if (slashMaterial != null) Destroy(slashMaterial);
    }
}
