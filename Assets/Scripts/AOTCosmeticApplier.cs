using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Applies equipped ODM Gas Trail (twin-nozzle soft feathered smoke + inner jet core + slim speed ribbons)
/// and Blade Aura/Helix (dual spiraling energy ribbons wrapping around each blade + orbiting sparks)
/// cosmetics to the local player at runtime.
/// </summary>
public sealed class AOTCosmeticApplier : MonoBehaviour
{
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

    private const int HelixPoints = 22;
    private const float HelixTurns = 1.9f;
    private const float HelixRadius = 0.068f;
    private const float HelixSpinSpeed = 7.5f;
    private const float BladeLength = 0.92f;

    private TitanODMController odm;
    private TitanCombat titanCombat;
    private AOTNetworkPlayer networkPlayer;
    private CharacterController characterController;
    private readonly Vector3[] liveBladeStarts = new Vector3[2];
    private readonly Vector3[] liveBladeTips = new Vector3[2];

    private readonly List<ParticleSystem> gasPlumeSystems = new List<ParticleSystem>();
    private readonly List<ParticleSystem> gasCoreSystems = new List<ParticleSystem>();
    private readonly List<TrailRenderer> gasRibbons = new List<TrailRenderer>();

    private readonly List<BladeAuraRig> bladeRigs = new List<BladeAuraRig>();
    private readonly List<Renderer> bladeRenderers = new List<Renderer>();
    private MaterialPropertyBlock bladePropertyBlock;

    private Texture2D softSmokeTex;
    private Texture2D softSparkTex;
    private Material gasPlumeMaterial;
    private Material gasCoreMaterial;
    private Material ribbonMaterial;
    private Material helixMaterial;

    private bool initialized;
    private float helixPhase;
    private AOTCosmeticItem currentBladeItem;

    private sealed class BladeAuraRig
    {
        public Transform handBone;
        public LineRenderer helixA;
        public LineRenderer helixB;
        public ParticleSystem motes;
    }

    void Awake()
    {
        odm = GetComponent<TitanODMController>();
        titanCombat = GetComponent<TitanCombat>();
        networkPlayer = GetComponent<AOTNetworkPlayer>();
        characterController = GetComponent<CharacterController>();
        bladePropertyBlock = new MaterialPropertyBlock();
    }

    void OnEnable()
    {
        AOTCosmetics.OnCosmeticsChanged += ApplyEquippedCosmetics;
    }

    void OnDisable()
    {
        AOTCosmetics.OnCosmeticsChanged -= ApplyEquippedCosmetics;
    }

    void Start()
    {
        InitializeVisualRig();
        ApplyEquippedCosmetics();
    }

    void OnDestroy()
    {
        if (softSmokeTex != null) Destroy(softSmokeTex);
        if (softSparkTex != null) Destroy(softSparkTex);
        if (gasPlumeMaterial != null) Destroy(gasPlumeMaterial);
        if (gasCoreMaterial != null) Destroy(gasCoreMaterial);
        if (ribbonMaterial != null) Destroy(ribbonMaterial);
        if (helixMaterial != null) Destroy(helixMaterial);
    }

    void InitializeVisualRig()
    {
        if (initialized) return;
        initialized = true;

        softSmokeTex = CreateSoftSmokeTexture(64);
        softSparkTex = CreateSoftGlowTexture(32);

        gasPlumeMaterial = CreateTransparentMaterial(softSmokeTex, false);
        gasCoreMaterial = CreateTransparentMaterial(softGlowTexFallback(), true);
        ribbonMaterial = CreateTransparentMaterial(softGlowTexFallback(), true);
        helixMaterial = CreateTransparentMaterial(softGlowTexFallback(), true);

        Animator anim = GetComponentInChildren<Animator>();
        Transform hips = FindBone(anim, HumanBodyBones.Hips, "mixamorig:Hips", "Hips");
        Transform leftHand = FindBone(anim, HumanBodyBones.LeftHand, "mixamorig:LeftHand", "LeftHand");
        Transform rightHand = FindBone(anim, HumanBodyBones.RightHand, "mixamorig:RightHand", "RightHand");

        // Twin ODM gas nozzles behind the left & right hip gear packs
        Transform gasAnchor = hips != null ? hips : transform;
        CreateGasNozzle(gasAnchor, new Vector3(-0.20f, 0.04f, -0.26f), "AOT_GasNozzle_L");
        CreateGasNozzle(gasAnchor, new Vector3(0.20f, 0.04f, -0.26f), "AOT_GasNozzle_R");

        // Find blade renderers for optional emission tint (without mutating shared material assets)
        Renderer[] allRenderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < allRenderers.Length; i++)
        {
            Renderer r = allRenderers[i];
            if (r == null) continue;
            string n = r.name.ToLowerInvariant();
            if (n.Contains("blade") || n.Contains("sword") || n.Contains("kilic"))
                bladeRenderers.Add(r);
        }

        // Create dual spiraling aura helices wrapping around each blade
        CreateBladeAuraRig(leftHand, "AOT_BladeAura_L");
        CreateBladeAuraRig(rightHand, "AOT_BladeAura_R");
    }

    Texture2D softGlowTexFallback()
    {
        return softSparkTex != null ? softSparkTex : softSmokeTex;
    }

    void CreateGasNozzle(Transform parent, Vector3 localOffset, string name)
    {
        GameObject nozzle = new GameObject(name);
        nozzle.transform.SetParent(parent, false);
        nozzle.transform.localPosition = localOffset;
        nozzle.transform.localRotation = Quaternion.Euler(8f, 180f, 0f);

        // 1. Soft billowing smoke plume
        GameObject plumeObj = new GameObject("Plume");
        plumeObj.transform.SetParent(nozzle.transform, false);
        ParticleSystem plume = plumeObj.AddComponent<ParticleSystem>();
        var pm = plume.main;
        pm.loop = true;
        pm.playOnAwake = true;
        pm.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.78f);
        pm.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 3.6f);
        pm.startSize = new ParticleSystem.MinMaxCurve(0.38f, 0.68f);
        pm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        pm.gravityModifier = -0.08f;
        pm.simulationSpace = ParticleSystemSimulationSpace.World;
        pm.maxParticles = 110;

        var pEm = plume.emission;
        pEm.rateOverTime = 0f;

        var pShape = plume.shape;
        pShape.shapeType = ParticleSystemShapeType.Cone;
        pShape.angle = 16f;
        pShape.radius = 0.06f;

        var pSize = plume.sizeOverLifetime;
        pSize.enabled = true;
        pSize.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.55f, 1f, 2.4f));

        var pColor = plume.colorOverLifetime;
        pColor.enabled = true;
        Gradient plumeGrad = new Gradient();
        plumeGrad.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(0.98f, 0.98f, 1f), 0f),
                new GradientColorKey(new Color(0.86f, 0.88f, 0.91f), 0.45f),
                new GradientColorKey(new Color(0.80f, 0.83f, 0.87f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(0.90f, 0f),
                new GradientAlphaKey(0.55f, 0.45f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        pColor.color = plumeGrad;

        var pRot = plume.rotationOverLifetime;
        pRot.enabled = true;
        pRot.z = new ParticleSystem.MinMaxCurve(-2.2f, 2.2f);

        var pNoise = plume.noise;
        pNoise.enabled = true;
        pNoise.strength = 0.65f;
        pNoise.frequency = 1.3f;
        pNoise.quality = ParticleSystemNoiseQuality.Low;

        ParticleSystemRenderer pRend = plume.GetComponent<ParticleSystemRenderer>();
        pRend.material = gasPlumeMaterial;
        pRend.shadowCastingMode = ShadowCastingMode.Off;
        pRend.receiveShadows = false;
        plume.Play();
        gasPlumeSystems.Add(plume);

        // 2. Tight bright inner pressurized jet core
        GameObject coreObj = new GameObject("JetCore");
        coreObj.transform.SetParent(nozzle.transform, false);
        ParticleSystem core = coreObj.AddComponent<ParticleSystem>();
        var cm = core.main;
        cm.loop = true;
        cm.playOnAwake = true;
        cm.startLifetime = new ParticleSystem.MinMaxCurve(0.07f, 0.14f);
        cm.startSpeed = new ParticleSystem.MinMaxCurve(5.5f, 9.0f);
        cm.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.14f);
        cm.simulationSpace = ParticleSystemSimulationSpace.World;
        cm.maxParticles = 50;

        var cEm = core.emission;
        cEm.rateOverTime = 0f;

        var cShape = core.shape;
        cShape.shapeType = ParticleSystemShapeType.Cone;
        cShape.angle = 6f;
        cShape.radius = 0.025f;

        var cSize = core.sizeOverLifetime;
        cSize.enabled = true;
        cSize.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.1f));

        ParticleSystemRenderer cRend = core.GetComponent<ParticleSystemRenderer>();
        cRend.renderMode = ParticleSystemRenderMode.Stretch;
        cRend.lengthScale = 1.8f;
        cRend.velocityScale = 0.08f;
        cRend.material = gasCoreMaterial;
        cRend.shadowCastingMode = ShadowCastingMode.Off;
        cRend.receiveShadows = false;
        core.Play();
        gasCoreSystems.Add(core);

        // 3. Subtle ribbon used only on boost bursts so billowing puffs dominate
        TrailRenderer tr = nozzle.AddComponent<TrailRenderer>();
        tr.time = 0.14f;
        tr.minVertexDistance = 0.12f;
        tr.startWidth = 0.035f;
        tr.endWidth = 0.0f;
        tr.shadowCastingMode = ShadowCastingMode.Off;
        tr.receiveShadows = false;
        tr.emitting = false;
        tr.material = ribbonMaterial;
        gasRibbons.Add(tr);
    }

    void CreateBladeAuraRig(Transform hand, string name)
    {
        if (hand == null) return;

        GameObject root = new GameObject(name);
        root.transform.SetParent(hand, false);
        root.transform.localPosition = Vector3.zero;
        root.transform.localRotation = Quaternion.identity;

        LineRenderer hA = CreateHelixLine(root.transform, "HelixA");
        LineRenderer hB = CreateHelixLine(root.transform, "HelixB");

        // Tiny glowing motes hovering along the blade aura
        GameObject moteObj = new GameObject("BladeMotes");
        moteObj.transform.SetParent(root.transform, false);
        moteObj.transform.localPosition = new Vector3(0f, BladeLength * 0.5f, 0f);
        ParticleSystem motes = moteObj.AddComponent<ParticleSystem>();
        var mm = motes.main;
        mm.loop = true;
        mm.playOnAwake = true;
        mm.startLifetime = new ParticleSystem.MinMaxCurve(0.20f, 0.42f);
        mm.startSpeed = new ParticleSystem.MinMaxCurve(0.08f, 0.26f);
        mm.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.055f);
        mm.simulationSpace = ParticleSystemSimulationSpace.Local;
        mm.maxParticles = 24;

        var mEm = motes.emission;
        mEm.rateOverTime = 0f;

        var mShape = motes.shape;
        mShape.shapeType = ParticleSystemShapeType.Box;
        mShape.scale = new Vector3(0.09f, BladeLength * 0.88f, 0.09f);

        ParticleSystemRenderer mRend = motes.GetComponent<ParticleSystemRenderer>();
        mRend.material = gasCoreMaterial;
        mRend.shadowCastingMode = ShadowCastingMode.Off;
        mRend.receiveShadows = false;
        motes.Play();

        bladeRigs.Add(new BladeAuraRig
        {
            handBone = hand,
            helixA = hA,
            helixB = hB,
            motes = motes
        });
    }

    LineRenderer CreateHelixLine(Transform parent, string name)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        LineRenderer lr = obj.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.positionCount = HelixPoints;
        lr.widthCurve = new AnimationCurve(
            new Keyframe(0f, 0.008f),
            new Keyframe(0.5f, 0.026f),
            new Keyframe(1f, 0.006f)
        );
        lr.numCapVertices = 2;
        lr.numCornerVertices = 2;
        lr.shadowCastingMode = ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.material = helixMaterial;
        lr.enabled = false;
        return lr;
    }

    void LateUpdate()
    {
        if (!initialized) return;

        // 1. Update ODM Gas nozzles based on speed / boost
        float speedSqr = characterController != null ? characterController.velocity.sqrMagnitude : 0f;
        bool boosting = odm != null && odm.enabled && TitanKeybinds.GetKey(TitanKeybinds.Action.Jump);
        bool gasActive = odm != null && odm.enabled && odm.IsGrappling && (boosting || speedSqr > 28f);

        float particleRateScale = AOTGameRuntime.IsPerformanceMode ? 0.65f : 1f;
        float plumeRate = gasActive ? (boosting ? 58f : 26f) * particleRateScale : 0f;
        float coreRate = gasActive ? (boosting ? 36f : 14f) * particleRateScale : 0f;
        float minPlumeSize = boosting ? 0.42f : 0.26f;
        float maxPlumeSize = boosting ? 0.76f : 0.46f;
        for (int i = 0; i < gasPlumeSystems.Count; i++)
        {
            var pm = gasPlumeSystems[i].main;
            pm.startSize = new ParticleSystem.MinMaxCurve(minPlumeSize, maxPlumeSize);
            var em = gasPlumeSystems[i].emission;
            em.rateOverTime = plumeRate;
        }
        for (int i = 0; i < gasCoreSystems.Count; i++)
        {
            var em = gasCoreSystems[i].emission;
            em.rateOverTime = coreRate;
        }
        for (int i = 0; i < gasRibbons.Count; i++)
        {
            gasRibbons[i].emitting = gasActive && boosting;
        }

        // 2. Update spiraling energy helices wrapping directly around BOTH real animated blades
        bool showBladeAura = currentBladeItem != null && !currentBladeItem.isDefault;
        helixPhase += Time.deltaTime * HelixSpinSpeed;

        int liveBladeCount = (showBladeAura && titanCombat != null)
            ? titanCombat.GetLiveBladeSegments(liveBladeStarts, liveBladeTips)
            : 0;

        for (int r = 0; r < bladeRigs.Count; r++)
        {
            BladeAuraRig rig = bladeRigs[r];
            bool activeRig = showBladeAura && r < liveBladeCount;
            if (rig.helixA != null) rig.helixA.enabled = activeRig;
            if (rig.helixB != null) rig.helixB.enabled = activeRig;
            if (rig.motes != null)
            {
                var em = rig.motes.emission;
                em.rateOverTime = activeRig ? 18f : 0f;
            }

            if (!activeRig) continue;

            Vector3 startPos = liveBladeStarts[r];
            Vector3 tipPos = liveBladeTips[r];
            Vector3 dir = tipPos - startPos;
            float len = dir.magnitude;
            if (len < 0.05f) continue;

            Vector3 tangent = dir / len;
            Vector3 upRef = Mathf.Abs(Vector3.Dot(tangent, Vector3.up)) > 0.9f ? Vector3.right : Vector3.up;
            Vector3 orthoA = Vector3.Cross(tangent, upRef).normalized;
            Vector3 orthoB = Vector3.Cross(tangent, orthoA).normalized;

            float sidePhase = r == 0 ? 0f : Mathf.PI * 0.5f;
            UpdateWorldHelixPositions(rig.helixA, startPos, tipPos, orthoA, orthoB, helixPhase + sidePhase, 0f);
            UpdateWorldHelixPositions(rig.helixB, startPos, tipPos, orthoA, orthoB, -helixPhase * 0.85f + sidePhase + Mathf.PI, Mathf.PI);

            if (rig.motes != null)
            {
                rig.motes.transform.position = (startPos + tipPos) * 0.5f;
                rig.motes.transform.rotation = Quaternion.FromToRotation(Vector3.up, tangent);
            }
        }
    }

    static void UpdateWorldHelixPositions(LineRenderer lr, Vector3 startPos, Vector3 tipPos,
        Vector3 orthoA, Vector3 orthoB, float phase, float offsetAngle)
    {
        if (lr == null) return;
        for (int i = 0; i < HelixPoints; i++)
        {
            float t = i / (float)(HelixPoints - 1);
            Vector3 center = Vector3.Lerp(startPos, tipPos, t);
            float taper = Mathf.Sin(t * Mathf.PI);
            float wave = 0.84f + 0.22f * Mathf.Sin(phase * 1.4f + t * 5f);
            float radius = HelixRadius * (0.45f + 0.65f * taper) * wave;
            float angle = phase + offsetAngle + t * HelixTurns * Mathf.PI * 2f;
            lr.SetPosition(i, center + (orthoA * Mathf.Cos(angle) + orthoB * Mathf.Sin(angle)) * radius);
        }
    }

    public void ApplyEquippedCosmetics()
    {
        if (!initialized) return;

        AOTCosmeticItem gasItem = GetEquippedVisualItem(AOTCosmeticCategory.GasTrail);
        currentBladeItem = GetEquippedVisualItem(AOTCosmeticCategory.BladeTrail);

        // Apply ODM Gas Trail colors
        if (gasItem != null)
        {
            Color pCol = new Color(gasItem.primaryColor.r, gasItem.primaryColor.g, gasItem.primaryColor.b, 1f);
            Color sCol = gasItem.secondaryColor.a > 0.01f
                ? new Color(gasItem.secondaryColor.r, gasItem.secondaryColor.g, gasItem.secondaryColor.b, 1f)
                : Color.Lerp(pCol, gasItem.secondaryColor, 0.75f);

            Gradient plumeGrad = new Gradient();
            plumeGrad.SetKeys(
                new[] { new GradientColorKey(pCol, 0f), new GradientColorKey(sCol, 1f) },
                new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0.92f, 0.08f), new GradientAlphaKey(0.62f, 0.50f), new GradientAlphaKey(0f, 1f) }
            );
            for (int i = 0; i < gasPlumeSystems.Count; i++)
            {
                var col = gasPlumeSystems[i].colorOverLifetime;
                col.enabled = true;
                col.color = new ParticleSystem.MinMaxGradient(plumeGrad);
                var main = gasPlumeSystems[i].main;
                main.startColor = Color.white;
            }

            Gradient coreGrad = new Gradient();
            coreGrad.SetKeys(
                new[] { new GradientColorKey(Color.Lerp(pCol, Color.white, 0.45f), 0f), new GradientColorKey(pCol, 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) }
            );
            for (int i = 0; i < gasCoreSystems.Count; i++)
            {
                var col = gasCoreSystems[i].colorOverLifetime;
                col.enabled = true;
                col.color = new ParticleSystem.MinMaxGradient(coreGrad);
                var main = gasCoreSystems[i].main;
                main.startColor = Color.white;
            }

            Gradient ribbonGrad = new Gradient();
            ribbonGrad.SetKeys(
                new[] { new GradientColorKey(pCol, 0f), new GradientColorKey(sCol, 1f) },
                new[] { new GradientAlphaKey(0.75f, 0f), new GradientAlphaKey(0f, 1f) }
            );
            for (int i = 0; i < gasRibbons.Count; i++)
                gasRibbons[i].colorGradient = ribbonGrad;
        }

        // Apply Blade Aura / Helix & Emission colors
        if (currentBladeItem != null)
        {
            Color pCol = new Color(currentBladeItem.primaryColor.r, currentBladeItem.primaryColor.g, currentBladeItem.primaryColor.b, 1f);
            Color sCol = new Color(currentBladeItem.secondaryColor.r, currentBladeItem.secondaryColor.g, currentBladeItem.secondaryColor.b, 1f);
            if (currentBladeItem.secondaryColor.a <= 0.01f)
                sCol = Color.Lerp(pCol, Color.white, 0.35f);

            Color emissionColor = currentBladeItem.emissionIntensity > 0f
                ? pCol * currentBladeItem.emissionIntensity
                : Color.black;

            for (int i = 0; i < bladeRenderers.Count; i++)
            {
                Renderer r = bladeRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(bladePropertyBlock);
                bladePropertyBlock.SetColor(EmissionColorId, emissionColor);
                r.SetPropertyBlock(bladePropertyBlock);
            }

            Gradient helixGrad = new Gradient();
            helixGrad.SetKeys(
                new[]
                {
                    new GradientColorKey(sCol, 0f),
                    new GradientColorKey(Color.Lerp(pCol, Color.white, 0.35f), 0.5f),
                    new GradientColorKey(pCol, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.25f, 0f),
                    new GradientAlphaKey(0.95f, 0.5f),
                    new GradientAlphaKey(0.20f, 1f)
                }
            );

            for (int i = 0; i < bladeRigs.Count; i++)
            {
                if (bladeRigs[i].helixA != null) bladeRigs[i].helixA.colorGradient = helixGrad;
                if (bladeRigs[i].helixB != null) bladeRigs[i].helixB.colorGradient = helixGrad;
                if (bladeRigs[i].motes != null)
                {
                    var col = bladeRigs[i].motes.colorOverLifetime;
                    col.enabled = true;
                    col.color = new ParticleSystem.MinMaxGradient(helixGrad);
                    var main = bladeRigs[i].motes.main;
                    main.startColor = Color.white;
                }
            }
        }
    }

    AOTCosmeticItem GetEquippedVisualItem(AOTCosmeticCategory category)
    {
        if (networkPlayer == null) networkPlayer = GetComponent<AOTNetworkPlayer>();
        if (networkPlayer != null && networkPlayer.IsSpawned)
        {
            string id = category == AOTCosmeticCategory.GasTrail
                ? networkPlayer.EquippedGasTrailId.Value.ToString()
                : networkPlayer.EquippedBladeTrailId.Value.ToString();
            AOTCosmeticItem networkItem = AOTCosmetics.GetById(id);
            if (networkItem != null && networkItem.category == category)
                return networkItem;
        }

        return AOTCosmetics.GetEquippedItem(category);
    }

    static Material CreateTransparentMaterial(Texture2D tex, bool additive)
    {
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        Material mat = new Material(shader);
        if (tex != null)
        {
            if (mat.HasProperty(MainTexId)) mat.SetTexture(MainTexId, tex);
            if (mat.HasProperty(BaseMapId)) mat.SetTexture(BaseMapId, tex);
        }
        mat.color = Color.white;
        if (additive && mat.HasProperty("_DstBlend"))
            mat.SetInt("_DstBlend", (int)BlendMode.One);
        mat.renderQueue = 3000;
        return mat;
    }

    static Texture2D CreateSoftSmokeTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        // Multi-lobed billowing cloud puffs so each particle reads like volumetric steam
        Vector3[] lobes =
        {
            new Vector3(0.00f, 0.00f, 0.56f),
            new Vector3(-0.26f, 0.14f, 0.40f),
            new Vector3(0.28f, 0.10f, 0.42f),
            new Vector3(-0.18f, -0.22f, 0.38f),
            new Vector3(0.20f, -0.18f, 0.36f),
            new Vector3(0.02f, 0.28f, 0.34f)
        };
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float nx = (x - half) / half;
                float ny = (y - half) / half;
                float maxLobe = 0f;
                for (int i = 0; i < lobes.Length; i++)
                {
                    float dx = nx - lobes[i].x;
                    float dy = ny - lobes[i].y;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / lobes[i].z;
                    float v = Mathf.Clamp01(1f - d);
                    // Steeper core for fuller opaque cloud center, soft outer rim
                    v = Mathf.SmoothStep(0f, 1f, v);
                    if (v > maxLobe) maxLobe = v;
                }
                float edgeShade = 0.88f + 0.12f * maxLobe;
                float alpha = Mathf.Clamp01(maxLobe * 1.15f);
                tex.SetPixel(x, y, new Color(edgeShade, edgeShade, edgeShade, alpha));
            }
        }
        tex.Apply();
        return tex;
    }

    static Texture2D CreateSoftGlowTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float nx = (x - half) / half;
                float ny = (y - half) / half;
                float d = Mathf.Clamp01(Mathf.Sqrt(nx * nx + ny * ny));
                float alpha = Mathf.Pow(1f - d, 1.8f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        tex.Apply();
        return tex;
    }

    static Transform FindBone(Animator anim, HumanBodyBones humanBone, string mixamoName, string fallbackName)
    {
        if (anim != null && anim.isHuman)
        {
            Transform b = anim.GetBoneTransform(humanBone);
            if (b != null) return b;
        }
        if (anim == null) return null;
        Transform[] all = anim.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && (all[i].name == mixamoName || all[i].name == fallbackName))
                return all[i];
        }
        return null;
    }
}
