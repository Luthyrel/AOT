using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Distinct Attack Titan Active Skill identifiers (completely separate from human AOTSkillId).
/// Extend this enum + DefaultTitanSkills array to add future Titan abilities cleanly.
/// </summary>
public enum AOTTitanSkillId
{
    None = 0,
    Roar = 1,
    Kick = 2,
    Hardening = 3,
    RevertToHuman = 4
}

[Serializable]
public sealed class AOTTitanSkillDef
{
    public AOTTitanSkillId Id;
    public string ShortLabel;
    public string DisplayName;
    public KeyCode DefaultKey;
    public float CooldownSeconds;
    public Color AccentColor;
}

/// <summary>
/// Yeager Family exclusive Attack Titan Shifter system.
/// - Works in both Solo and Multiplayer (server-validated via AOTNetworkPlayer).
/// - Uses the EXISTING player health system (100% HP on transform and 100% HP on revert).
/// - Manages Shifter charge (0-100%), continuous time-based drain, model swap,
///   Titan movement + jump, Humanoid-aware animations + anatomical rest-pose fallback,
///   3D steam/spark Transformation VFX, 3D soundwave Roar VFX, anatomical crystal Hardening VFX,
///   separate Titan Active Skill bar, and HUD Shifter gauge.
/// </summary>
public sealed class AOTAttackTitanShifter : MonoBehaviour
{
    public const string ResourcePrefabPath = "AttackTitan/ErenTitan";
    public const KeyCode TransformHotkey = KeyCode.T;

    [Header("Shifter Gauge Settings")]
    [Tooltip("Total human ODM damage required to charge Shifter gauge from 0% to 100%.")]
    [Min(1f)] public float damagePerFullCharge = 36f;
    [Tooltip("Continuous Shifter energy drain per second while in Titan form.")]
    [Min(0.1f)] public float shifterDrainPerSecond = 1.15f;
    [Tooltip("Extra Shifter energy drain per second while hardened fists are active.")]
    [Min(0f)] public float hardeningExtraDrainPerSecond = 3.25f;

    [Header("Titan Transform & Movement")]
    public float titanTargetHeight = 15.0f;
    public float titanMoveSpeed = 17.5f;
    public float titanAirControl = 0.72f;
    public float titanTurnSpeed = 10.0f;
    public float titanGravity = 58.0f;
    public float titanJumpHeight = 8.2f;
    public float titanCapsuleRadius = 2.6f;
    public float titanCapsuleHeight = 14.5f;
    [Tooltip("Vertical offset from foot/toe bone pivot to bottom of foot sole.")]
    [Range(0f, 1.0f)] public float footSoleOffset = 0.28f;
    public Vector3 titanCameraOffset = new Vector3(0f, 10.5f, -20.5f);

    [Header("Skill 1: Kükreme (Roar)")]
    public float roarRadius = 28.0f;
    public float roarDamage = 35.0f;
    [Tooltip("Small Shifter energy (%) refunded per Titan hit by Roar.")]
    [Min(0f)] public float roarShifterGainPerHit = 1.5f;
    public float roarCooldown = 12.0f;
    [Range(0.3f, 2.5f)] public float roarVfxIntensity = 1.0f;
    [Range(0.6f, 2.5f)] public float roarDuration = 1.15f;

    [Header("Skill 2: Tekme (Kick)")]
    public float kickRange = 13.5f;
    public float kickRadius = 6.0f;
    public float kickDamage = 55.0f;
    public float kickCooldown = 7.0f;
    public float kickHitDelay = 0.36f;

    [Header("Skill 3: Yumruk Sertleştirme (Hardening)")]
    public float hardeningDuration = 8.0f;
    public float hardeningCooldown = 16.0f;
    public float hardeningDamageMultiplier = 1.85f;

    [Header("Primary Melee Punch (Left Click)")]
    public float punchRange = 11.5f;
    public float punchRadius = 5.0f;
    public float punchDamage = 40.0f;
    public float punchCooldown = 0.85f;
    public float punchHitDelay = 0.22f;

    [Header("Optional Prefab Override")]
    public GameObject attackTitanPrefab;

    private static readonly AOTTitanSkillDef[] DefaultTitanSkills =
    {
        new AOTTitanSkillDef
        {
            Id = AOTTitanSkillId.Roar,
            ShortLabel = "KÜKRE",
            DisplayName = "Kükreme",
            DefaultKey = KeyCode.Alpha1,
            CooldownSeconds = 12f,
            AccentColor = new Color(0.95f, 0.56f, 0.22f, 0.96f)
        },
        new AOTTitanSkillDef
        {
            Id = AOTTitanSkillId.Kick,
            ShortLabel = "TEKME",
            DisplayName = "Tekme",
            DefaultKey = KeyCode.Alpha2,
            CooldownSeconds = 7f,
            AccentColor = new Color(0.88f, 0.30f, 0.24f, 0.96f)
        },
        new AOTTitanSkillDef
        {
            Id = AOTTitanSkillId.Hardening,
            ShortLabel = "SERTLEŞ",
            DisplayName = "Yumruk Sertleştirme",
            DefaultKey = KeyCode.Alpha3,
            CooldownSeconds = 16f,
            AccentColor = new Color(0.42f, 0.86f, 1.0f, 0.96f)
        },
        new AOTTitanSkillDef
        {
            Id = AOTTitanSkillId.RevertToHuman,
            ShortLabel = "İNSANA\nDÖN",
            DisplayName = "İnsan Formuna Dönüş",
            DefaultKey = KeyCode.Alpha4,
            CooldownSeconds = 1f,
            AccentColor = new Color(0.76f, 0.80f, 0.86f, 0.96f)
        }
    };

    public static IReadOnlyList<AOTTitanSkillDef> TitanSkills => DefaultTitanSkills;

    // Cached references
    private TitanPlayerController player;
    private TitanODMController odm;
    private TitanCombat combat;
    private CharacterController charController;
    private AOTNetworkPlayer netPlayer;

    // Saved human state
    private readonly List<Renderer> hiddenHumanRenderers = new List<Renderer>();
    private float savedCcHeight;
    private float savedCcRadius;
    private Vector3 savedCcCenter;
    private float savedCcStepOffset;
    private bool humanStateSaved;
    private bool odmWasEnabled;
    private bool combatWasEnabled;

    // Spawned Attack Titan visual & bone cache
    private GameObject titanVisualInstance;
    private Animator titanAnimator;
    private bool hasHumanoidAnimClips;

    private Transform titanHipsBone;
    private Transform titanSpineBone;
    private Transform titanChestBone;
    private Transform titanNeckBone;
    private Transform titanHeadBone;
    private Transform titanJawBone;
    private Transform titanShoulderL, titanShoulderR;
    private Transform titanUpperArmL, titanUpperArmR;
    private Transform titanForearmL, titanForearmR;
    private Transform titanHandL, titanHandR;
    private Transform titanThighL, titanThighR;
    private Transform titanShinL, titanShinR;
    private Transform titanFootL, titanFootR;
    private Transform titanToeL, titanToeR;

    private readonly List<Transform> leftFingerBones = new List<Transform>();
    private readonly List<Transform> rightFingerBones = new List<Transform>();
    private readonly Dictionary<Transform, Quaternion> restLocalRot = new Dictionary<Transform, Quaternion>();

    // Camera state
    private bool cameraSaved;
    private Vector3 savedPivotLocalPos;
    private Transform savedCamTransform;
    private Vector3 savedCamLocalPos;

    // VFX state
    private readonly List<GameObject> hardeningCrystalObjects = new List<GameObject>();
    private Material hardeningCrystalMat;
    private ParticleSystem hardeningVaporL;
    private ParticleSystem hardeningVaporR;
    private float hardeningFadeAlpha;
    private readonly List<ActiveWaveRing> activeWaveRings = new List<ActiveWaveRing>();
    private Light activeTransformLight;
    private float transformLightTimer;
    private Texture2D softParticleTex;
    private Texture2D crystalAlbedoTex;
    private Mesh crystalShardMesh;
    private bool missingPrefabWarned;

    private sealed class ActiveWaveRing
    {
        public GameObject Go;
        public LineRenderer Line;
        public Material Mat;
        public Vector3 Center;
        public Vector3 Normal;
        public float StartRadius;
        public float EndRadius;
        public float Duration;
        public float Elapsed;
        public float BaseWidth;
        public Color BaseColor;
    }

    // Local runtime state
    private bool localIsTitanForm;
    private float localShifterPercent;
    private float localHardeningRemaining;
    private readonly Dictionary<AOTTitanSkillId, float> cooldowns = new Dictionary<AOTTitanSkillId, float>();

    private float punchCooldownTimer;
    private float pendingPunchDamageTimer = -1f;
    private float pendingKickDamageTimer = -1f;
    private bool roarPeakTriggered;
    private bool nextPunchLeft = true;

    private float transformSeqTimer;
    private const float TransformSeqDuration = 2.15f;
    private bool transformAwakeningSteamFired;
    private Vector3 titanBaseScale = Vector3.one;
    private LineRenderer activeLightningBolt;
    private readonly List<LineRenderer> activeBranchBolts = new List<LineRenderer>();
    private float lightningBoltTimer;

    private bool isReverting;
    private float revertElapsed;
    private const float RevertTotalDuration = 1.65f;
    private bool humanEjectedDuringRevert;
    private float ejectLiftTimer;
    private GameObject revertingTitanRoot;
    private Vector3 revertingStartPos;
    private Vector3 revertingStartScale;
    private Vector3 revertingHipsStartLocalPos;
    private Transform revertingHips, revertingSpine, revertingHead, revertingNeck;
    private Transform revertingThighL, revertingThighR, revertingShinL, revertingShinR;
    private Transform revertingUpperArmL, revertingUpperArmR, revertingForearmL, revertingForearmR;
    private readonly Dictionary<Transform, Quaternion> revertingRestRot = new Dictionary<Transform, Quaternion>();
    private readonly List<Material> revertingFadeMaterials = new List<Material>();
    private Vector3 revertingNapeOffset = new Vector3(0f, 11.2f, -1.2f);
    private readonly List<Renderer> revertingRenderers = new List<Renderer>();

    private enum TitanJumpPhase { None, Anticipation, Takeoff, Airborne, Landing }
    private TitanJumpPhase jumpPhase;
    private float jumpPhaseTimer;
    private float landingDuration = 0.68f;
    private float jumpVisualDropY;
    private float verticalVelocity;
    private float coyoteTimer;
    private float notGroundedTimer;
    private bool isVisuallyAirborne;
    private bool wasGroundedLastFrame = true;
    private float airborneDuration;
    private float fallPeakY;
    private float jumpAnimTimer;
    private float landingTimer;
    private float titanIdlePhase;
    private float titanRunPhase;
    private bool titanIsMoving;

    private float actionTimer;
    private float actionDuration;
    private byte actionType; // 0=none, 1=roar, 2=kick, 3=punchL, 4=punchR, 5=jump
    private bool appliedVisualTitanState;
    private int lastRemoteActionCounter;

    // GUI assets
    private Texture2D darkTex, activeTex, cooldownTex, whiteEdgeTex;
    private float roarEdgeFlashAlpha;
    private int roarPulsesRemaining;
    private float roarPulseTimer;
    private GUIStyle slotNumStyle, slotLabelStyle, slotCdStyle, feedbackStyle, gaugeLabelStyle;
    private string feedbackText = string.Empty;
    private float feedbackUntil;

    // Public read-only properties
    public bool IsYeagerPlayer
    {
        get
        {
            if (AOTMultiplayer.IsConnected && netPlayer != null && netPlayer.IsSpawned)
                return netPlayer.SelectedFamily.Value == (int)AOTFamilyId.Yeager;
            return AOTFamilySystem.IsActiveFamily(AOTFamilyId.Yeager);
        }
    }

    public bool IsTitanForm
    {
        get
        {
            if (AOTMultiplayer.IsConnected && netPlayer != null && netPlayer.IsSpawned)
                return netPlayer.IsTitanShifted.Value;
            return localIsTitanForm;
        }
    }

    public float ShifterPercent
    {
        get
        {
            if (AOTMultiplayer.IsConnected && netPlayer != null && netPlayer.IsSpawned)
                return Mathf.Clamp(netPlayer.ShifterCharge.Value, 0f, 100f);
            return Mathf.Clamp(localShifterPercent, 0f, 100f);
        }
    }

    public bool IsHardeningActive
    {
        get
        {
            if (AOTMultiplayer.IsConnected && netPlayer != null && netPlayer.IsSpawned)
                return netPlayer.TitanHardeningActive.Value;
            return localHardeningRemaining > 0f;
        }
    }

    public bool IsReverting => isReverting;

    public bool CanTransform => IsYeagerPlayer && !IsTitanForm && ShifterPercent >= 99.9f && player != null && !player.isDead && !player.IsDowned;

    public static void NotifyHumanDamageDealt(TitanPlayerController sourcePlayer, float damage)
    {
        if (sourcePlayer == null || damage <= 0f) return;
        AOTAttackTitanShifter shifter = sourcePlayer.GetComponent<AOTAttackTitanShifter>();
        if (shifter == null) return;
        shifter.RegisterHumanDamage(damage);
    }

    void Awake()
    {
        CacheComponents();
        BuildTextures();
        ResetCooldowns();
    }

    void OnDestroy()
    {
        DestroyTitanVisual();
        ClearAllWaveRings();
        if (activeTransformLight != null) Destroy(activeTransformLight.gameObject);
        if (darkTex != null) Destroy(darkTex);
        if (activeTex != null) Destroy(activeTex);
        if (cooldownTex != null) Destroy(cooldownTex);
        if (softParticleTex != null) Destroy(softParticleTex);
        if (crystalAlbedoTex != null) Destroy(crystalAlbedoTex);
        if (crystalShardMesh != null) Destroy(crystalShardMesh);
        if (hardeningCrystalMat != null) Destroy(hardeningCrystalMat);
    }

    void CacheComponents()
    {
        if (player == null) player = GetComponent<TitanPlayerController>();
        if (odm == null) odm = GetComponent<TitanODMController>();
        if (combat == null) combat = GetComponent<TitanCombat>();
        if (charController == null) charController = GetComponent<CharacterController>();
        if (netPlayer == null) netPlayer = GetComponent<AOTNetworkPlayer>();
    }

    void ResetCooldowns()
    {
        cooldowns.Clear();
        for (int i = 0; i < DefaultTitanSkills.Length; i++)
            cooldowns[DefaultTitanSkills[i].Id] = 0f;
    }

    public void ResetForMission()
    {
        localShifterPercent = 0f;
        localHardeningRemaining = 0f;
        punchCooldownTimer = 0f;
        pendingPunchDamageTimer = -1f;
        ResetCooldowns();
        if (localIsTitanForm)
            ApplyRevertLocal();
    }

    public void RegisterHumanDamage(float damage)
    {
        if (damage <= 0f || !IsYeagerPlayer || IsTitanForm) return;
        if (AOTMultiplayer.IsConnected && netPlayer != null && netPlayer.IsSpawned)
        {
            if (netPlayer.IsOwner)
                netPlayer.NotifyHumanDamageForShifter(damage);
            return;
        }

        float gain = (damage / Mathf.Max(1f, damagePerFullCharge)) * 100f;
        float prev = localShifterPercent;
        localShifterPercent = Mathf.Clamp(localShifterPercent + gain, 0f, 100f);
        if (prev < 100f && localShifterPercent >= 100f)
            ShowFeedback($"SHIFTER HAZIR! [{TransformHotkey}] DÖNÜŞ");
    }

    void Update()
    {
        CacheComponents();

        // Sync visual state for ALL players (local AND remote)
        bool shouldBeTitan = IsTitanForm;
        if (shouldBeTitan != appliedVisualTitanState)
        {
            appliedVisualTitanState = shouldBeTitan;
            if (shouldBeTitan) EnterTitanVisualState();
            else ExitTitanVisualState();
        }

        float dt = Time.deltaTime;
        UpdateWaveRings(dt);
        UpdateTransformLight(dt);

        // Remote player visuals
        if (AOTMultiplayer.IsConnected && netPlayer != null && netPlayer.IsSpawned && !netPlayer.IsOwner)
        {
            int counter = netPlayer.TitanActionCounter.Value;
            if (counter != lastRemoteActionCounter)
            {
                lastRemoteActionCounter = counter;
                TriggerActionFeedback(netPlayer.TitanActionType.Value);
            }
            if (IsTitanForm)
            {
                ApplyTitanLocomotionAnimation(
                    netPlayer.TitanLocomotionX.Value,
                    netPlayer.TitanLocomotionY.Value,
                    netPlayer.TitanLocomotionActive.Value,
                    netPlayer.TitanLocomotionGrounded.Value);
            }
            UpdateHardeningVisual(IsHardeningActive, dt);
            return;
        }

        if (AOTMultiplayer.IsConnected && netPlayer != null && !netPlayer.IsOwner)
            return;

        if (AOTGameRuntime.IsMenuOpen || !AOTProgression.MissionActive || player == null)
            return;

        if (TitanPauseMenu.IsLocalPaused || dt <= 0f)
            return;

        TickCooldowns(dt);
        UpdateHardeningVisual(IsHardeningActive, dt);

        // Fade white side-edge pulse flash smoothly
        if (roarEdgeFlashAlpha > 0f)
            roarEdgeFlashAlpha = Mathf.Max(0f, roarEdgeFlashAlpha - dt * 2.8f);

        // Pulsed roar DoT ticks (4 pulses x 0.35s) — never 1-shots, flashes white side edges!
        if (roarPulsesRemaining > 0 && IsTitanForm)
        {
            roarPulseTimer -= dt;
            if (roarPulseTimer <= 0f)
            {
                roarPulseTimer = 0.35f;
                roarPulsesRemaining--;
                if (!AOTMultiplayer.IsConnected)
                    ExecuteRoarPulseLocal();
                else
                    roarEdgeFlashAlpha = 0.85f;
            }
        }

        // Smooth controlled upward arc right after ejecting from the Titan's nape
        if (ejectLiftTimer > 0f && charController != null && charController.enabled)
        {
            ejectLiftTimer -= dt;
            float liftSpeed = Mathf.Lerp(4.0f, 18.0f, Mathf.Clamp01(ejectLiftTimer / 0.42f));
            charController.Move((Vector3.up * liftSpeed + transform.forward * 4.0f) * dt);
        }

        // Delayed punch hit check synced with animation extension peak
        if (pendingPunchDamageTimer > 0f)
        {
            pendingPunchDamageTimer -= dt;
            if (pendingPunchDamageTimer <= 0f)
            {
                pendingPunchDamageTimer = -1f;
                if (IsTitanForm)
                {
                    if (!AOTMultiplayer.IsConnected)
                    {
                        ExecuteMeleeHitLocal(punchRange, punchRadius, punchDamage);
                    }
                }
            }
        }

        // Delayed kick hit check synced with leg extension peak
        if (pendingKickDamageTimer > 0f)
        {
            pendingKickDamageTimer -= dt;
            if (pendingKickDamageTimer <= 0f)
            {
                pendingKickDamageTimer = -1f;
                if (!AOTMultiplayer.IsConnected && IsTitanForm)
                {
                    int kickHits = ExecuteMeleeHitLocal(kickRange, kickRadius, kickDamage);
                    DestroyNearbyHousesAtKickContact();
                    ShowFeedback(kickHits > 0 ? $"TEKME! {kickHits} TİTAN İSABET" : "TEKME!");
                }
            }
        }

        // Solo Shifter energy drain (hardening drains significantly faster while toggled on)
        if (!AOTMultiplayer.IsConnected && localIsTitanForm)
        {
            float drain = shifterDrainPerSecond + (IsHardeningActive ? hardeningExtraDrainPerSecond : 0f);
            localShifterPercent = Mathf.Max(0f, localShifterPercent - drain * dt);
            if (localShifterPercent <= 0f)
            {
                ShowFeedback("ENERJİ BİTTİ — İNSANA DÖNÜLÜYOR");
                ApplyRevertLocal();
                return;
            }
        }

        if (player.isDead || player.IsDowned || player.IsReviving)
            return;

        if (IsYeagerPlayer && !IsTitanForm && Input.GetKeyDown(TransformHotkey))
        {
            TryTransformToTitan();
            return;
        }

        if (!IsTitanForm)
            return;

        UpdateTitanMovement(dt);
        HandleTitanSkillInput();
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (isReverting)
        {
            UpdateRevertSequence(dt);
            return;
        }

        if (!appliedVisualTitanState || titanVisualInstance == null)
            return;

        UpdateTitanPose(dt);
        EnforceTitanFeetAboveGround();
        ApplyTitanCamera();
    }

    // -------------------------------------------------------------------------
    // Transform & Revert Flow (Solo + Multiplayer)
    // -------------------------------------------------------------------------

    public void TryTransformToTitan()
    {
        if (!IsYeagerPlayer || IsTitanForm) return;
        if (ShifterPercent < 99.9f)
        {
            ShowFeedback($"SHIFTER DOLU DEĞİL: %{Mathf.FloorToInt(ShifterPercent)}");
            return;
        }

        if (AOTMultiplayer.IsConnected && netPlayer != null && netPlayer.IsSpawned)
        {
            netPlayer.RequestTitanTransform();
            return;
        }

        ApplyTransformLocal();
    }

    public void TryRevertToHuman()
    {
        if (!IsTitanForm) return;
        if (AOTMultiplayer.IsConnected && netPlayer != null && netPlayer.IsSpawned)
        {
            netPlayer.RequestTitanRevert();
            return;
        }

        ApplyRevertLocal();
    }

    void ApplyTransformLocal()
    {
        localIsTitanForm = true;
        localShifterPercent = 100f;
        localHardeningRemaining = 0f;
        if (player != null)
            player.currentHealth = player.maxHealth;
        appliedVisualTitanState = true;
        EnterTitanVisualState();
        ShowFeedback("ATTACK TITAN DÖNÜŞÜMÜ!");
    }

    void ApplyRevertLocal()
    {
        localIsTitanForm = false;
        localHardeningRemaining = 0f;
        pendingPunchDamageTimer = -1f;
        pendingKickDamageTimer = -1f;
        if (player != null)
            player.currentHealth = player.maxHealth;
        appliedVisualTitanState = false;
        ExitTitanVisualState();
        ShowFeedback("İNSAN FORMUNA DÖNÜLDÜ");
    }

    void EnterTitanVisualState()
    {
        CacheComponents();

        if (odm != null)
        {
            odmWasEnabled = odm.enabled;
            odm.ForceReleaseAllHooks();
            odm.enabled = false;
        }
        if (combat != null)
        {
            combatWasEnabled = combat.enabled;
            combat.enabled = false;
        }

        hiddenHumanRenderers.Clear();
        Renderer[] allRenderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < allRenderers.Length; i++)
        {
            Renderer r = allRenderers[i];
            if (r == null || !r.enabled) continue;
            if (titanVisualInstance != null && r.transform.IsChildOf(titanVisualInstance.transform)) continue;
            r.enabled = false;
            hiddenHumanRenderers.Add(r);
        }

        if (charController != null && !humanStateSaved)
        {
            savedCcHeight = charController.height;
            savedCcRadius = charController.radius;
            savedCcCenter = charController.center;
            savedCcStepOffset = charController.stepOffset;
            humanStateSaved = true;

            charController.height = titanCapsuleHeight;
            charController.radius = titanCapsuleRadius;
            charController.center = new Vector3(0f, titanCapsuleHeight * 0.5f, 0f);
            charController.stepOffset = 1.6f;
        }

        verticalVelocity = 0f;
        wasGroundedLastFrame = true;
        landingTimer = 0f;
        jumpAnimTimer = 0f;
        transformSeqTimer = TransformSeqDuration;
        transformAwakeningSteamFired = false;

        SpawnTitanVisual();
        SpawnTransformVFX();
    }

    void ExitTitanVisualState()
    {
        if (netPlayer != null && netPlayer.IsOwner && netPlayer.IsSpawned)
            netPlayer.SyncTitanLocomotion(0f, 0f, false, true);

        if (titanVisualInstance != null && !isReverting)
        {
            BeginRevertSequence();
            return;
        }

        DestroyTitanVisual();

        for (int i = 0; i < hiddenHumanRenderers.Count; i++)
        {
            if (hiddenHumanRenderers[i] != null)
                hiddenHumanRenderers[i].enabled = true;
        }
        hiddenHumanRenderers.Clear();

        if (charController != null && humanStateSaved)
        {
            charController.height = savedCcHeight;
            charController.radius = savedCcRadius;
            charController.center = savedCcCenter;
            charController.stepOffset = savedCcStepOffset;
            humanStateSaved = false;
        }

        if (cameraSaved && player != null && player.cameraPivot != null)
        {
            player.cameraPivot.localPosition = savedPivotLocalPos;
            if (savedCamTransform != null)
                savedCamTransform.localPosition = savedCamLocalPos;
            cameraSaved = false;
        }

        bool canReenableControl = !AOTMultiplayer.IsConnected || (netPlayer != null && netPlayer.IsOwner);
        if (canReenableControl)
        {
            if (odm != null) odm.enabled = odmWasEnabled;
            if (combat != null) combat.enabled = combatWasEnabled;
        }
    }

    void SpawnTitanVisual()
    {
        DestroyTitanVisual();

        GameObject prefab = attackTitanPrefab != null ? attackTitanPrefab : Resources.Load<GameObject>(ResourcePrefabPath);
        if (prefab == null)
        {
            if (!missingPrefabWarned)
            {
                missingPrefabWarned = true;
                Debug.LogWarning("[AOT Shifter] 'Assets/Resources/AttackTitan/ErenTitan.prefab' bulunamadı. " +
                    "Tools -> AOT -> Yeager Shifter -> Attack Titan Prefab Kur menüsünü çalıştırın.");
            }
            return;
        }

        titanVisualInstance = Instantiate(prefab, transform);
        titanVisualInstance.name = "AttackTitan_Visual";
        titanVisualInstance.transform.localPosition = Vector3.zero;
        titanVisualInstance.transform.localRotation = Quaternion.identity;

        // Ensure all renderers are enabled and SkinnedMeshRenderers are never frustum-culled.
        Renderer[] spawnedRenderers = titanVisualInstance.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < spawnedRenderers.Length; i++)
        {
            Renderer r = spawnedRenderers[i];
            if (r == null) continue;
            r.enabled = true;
            if (r is SkinnedMeshRenderer smr)
                smr.updateWhenOffscreen = true;
        }

        titanAnimator = titanVisualInstance.GetComponentInChildren<Animator>(true);
        hasHumanoidAnimClips = false;
        if (titanAnimator != null)
        {
            // Never let Root Motion fight CharacterController
            titanAnimator.applyRootMotion = false;
            titanAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            // Only trust Animator clips if the dedicated Humanoid AttackTitanAnimator is assigned
            if (titanAnimator.isHuman && titanAnimator.runtimeAnimatorController != null)
            {
                string ctrlName = titanAnimator.runtimeAnimatorController.name;
                hasHumanoidAnimClips = ctrlName.IndexOf("AttackTitan", StringComparison.OrdinalIgnoreCase) >= 0;
                if (hasHumanoidAnimClips)
                {
                    // Evaluate Idle pose immediately on frame 0 so the Titan NEVER flashes in raw A-pose on transform!
                    titanAnimator.SetBool("IsGrounded", true);
                    titanAnimator.SetBool("IsWalking", false);
                    titanAnimator.Play("Idle", 0, 0f);
                    titanAnimator.Update(0f);
                }
            }
        }

        // Normalize Attack Titan visual height when ErenTitan.prefab uses raw unscaled AoTWA FBX units
        // (e.g. role_juren_ailun_skin.fbx at ~0.15m tall, making the shifted player effectively invisible).
        float measuredHeight = 0f;
        bool hasBounds = false;
        Bounds combinedBounds = default;
        for (int i = 0; i < spawnedRenderers.Length; i++)
        {
            if (spawnedRenderers[i] == null) continue;
            if (!hasBounds) { combinedBounds = spawnedRenderers[i].bounds; hasBounds = true; }
            else combinedBounds.Encapsulate(spawnedRenderers[i].bounds);
        }
        if (hasBounds)
            measuredHeight = combinedBounds.size.y;

        if (measuredHeight < 0.05f && titanAnimator != null && titanAnimator.isHuman)
        {
            Transform headBone = titanAnimator.GetBoneTransform(HumanBodyBones.Head);
            Transform footBone = titanAnimator.GetBoneTransform(HumanBodyBones.LeftFoot) ?? titanAnimator.GetBoneTransform(HumanBodyBones.RightFoot);
            if (headBone != null && footBone != null)
                measuredHeight = Mathf.Abs(headBone.position.y - footBone.position.y) * 1.15f;
        }

        float targetHeight = Mathf.Max(8f, titanCapsuleHeight);
        if (measuredHeight > 0.001f && (measuredHeight < targetHeight * 0.45f || measuredHeight > targetHeight * 1.8f))
        {
            float scaleFactor = targetHeight / measuredHeight;
            titanVisualInstance.transform.localScale = titanVisualInstance.transform.localScale * scaleFactor;
        }

        titanBaseScale = titanVisualInstance.transform.localScale;
        if (transformSeqTimer > 0f)
            titanVisualInstance.transform.localScale = titanBaseScale * 0.42f;

        // Fix AoTWA Bip001 sibling ForeTwist forearm deformation on Attack Titan without overriding shifter ground-snap.
        if (titanAnimator != null)
        {
            TitanTwistBoneFix twistFix = titanAnimator.GetComponent<TitanTwistBoneFix>();
            if (twistFix == null)
                twistFix = titanAnimator.gameObject.AddComponent<TitanTwistBoneFix>();
            twistFix.disableGroundSnap = true;
            twistFix.Initialize(titanAnimator);
        }

        CacheTitanBones();
        BuildHardeningFistCrystals();
        if (transformSeqTimer > 0f && hasHumanoidAnimClips)
            ApplyHumanoidSkillOverlays();
        EnforceTitanFeetAboveGround();
    }

    void CacheTitanBones()
    {
        restLocalRot.Clear();
        leftFingerBones.Clear();
        rightFingerBones.Clear();

        titanHipsBone = titanSpineBone = titanChestBone = titanNeckBone = titanHeadBone = titanJawBone = null;
        titanShoulderL = titanShoulderR = titanUpperArmL = titanUpperArmR = titanForearmL = titanForearmR = null;
        titanHandL = titanHandR = titanThighL = titanThighR = titanShinL = titanShinR = null;
        titanFootL = titanFootR = titanToeL = titanToeR = null;

        if (titanVisualInstance == null) return;

        Transform[] all = titanVisualInstance.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            Transform t = all[i];
            if (t == null) continue;
            string n = t.name;
            string nl = n.ToLowerInvariant();

            if (titanHipsBone == null && nl == "spine") titanHipsBone = t;
            else if (titanSpineBone == null && nl == "spine.001") titanSpineBone = t;
            else if (titanChestBone == null && nl == "spine.002") titanChestBone = t;
            else if (titanNeckBone == null && nl == "spine.003") titanNeckBone = t;
            else if (titanHeadBone == null && (nl == "head" || nl == "spine.004")) titanHeadBone = t;
            else if (titanJawBone == null && nl.Contains("jaw")) titanJawBone = t;
            else if (titanShoulderL == null && nl == "shoulder.l") titanShoulderL = t;
            else if (titanShoulderR == null && nl == "shoulder.r") titanShoulderR = t;
            else if (titanUpperArmL == null && nl == "upper_arm.l") titanUpperArmL = t;
            else if (titanUpperArmR == null && nl == "upper_arm.r") titanUpperArmR = t;
            else if (titanForearmL == null && nl == "forearm.l") titanForearmL = t;
            else if (titanForearmR == null && nl == "forearm.r") titanForearmR = t;
            else if (titanHandL == null && nl == "hand.l") titanHandL = t;
            else if (titanHandR == null && nl == "hand.r") titanHandR = t;
            else if (titanThighL == null && nl == "thigh.l") titanThighL = t;
            else if (titanThighR == null && nl == "thigh.r") titanThighR = t;
            else if (titanShinL == null && nl == "shin.l") titanShinL = t;
            else if (titanShinR == null && nl == "shin.r") titanShinR = t;
            else if (titanFootL == null && nl == "foot.l") titanFootL = t;
            else if (titanFootR == null && nl == "foot.r") titanFootR = t;
            else if (titanToeL == null && nl == "toe.l") titanToeL = t;
            else if (titanToeR == null && nl == "toe.r") titanToeR = t;

            // Collect finger phalanges (skip _end tip nodes)
            if (!nl.EndsWith("_end") && IsFingerBoneName(nl))
            {
                if (nl.EndsWith(".l")) leftFingerBones.Add(t);
                else if (nl.EndsWith(".r")) rightFingerBones.Add(t);
            }

            if (!restLocalRot.ContainsKey(t))
                restLocalRot[t] = t.localRotation;
        }

        // Humanoid fallback if any core bone wasn't matched by Blender name
        if (titanAnimator != null && titanAnimator.isHuman)
        {
            if (titanHeadBone == null) titanHeadBone = titanAnimator.GetBoneTransform(HumanBodyBones.Head);
            if (titanNeckBone == null) titanNeckBone = titanAnimator.GetBoneTransform(HumanBodyBones.Neck);
            if (titanChestBone == null) titanChestBone = titanAnimator.GetBoneTransform(HumanBodyBones.Chest);
            if (titanSpineBone == null) titanSpineBone = titanAnimator.GetBoneTransform(HumanBodyBones.Spine);
            if (titanHipsBone == null) titanHipsBone = titanAnimator.GetBoneTransform(HumanBodyBones.Hips);
            if (titanJawBone == null) titanJawBone = titanAnimator.GetBoneTransform(HumanBodyBones.Jaw);
            if (titanUpperArmL == null) titanUpperArmL = titanAnimator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            if (titanUpperArmR == null) titanUpperArmR = titanAnimator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            if (titanForearmL == null) titanForearmL = titanAnimator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            if (titanForearmR == null) titanForearmR = titanAnimator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            if (titanHandL == null) titanHandL = titanAnimator.GetBoneTransform(HumanBodyBones.LeftHand);
            if (titanHandR == null) titanHandR = titanAnimator.GetBoneTransform(HumanBodyBones.RightHand);
            if (titanThighL == null) titanThighL = titanAnimator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            if (titanThighR == null) titanThighR = titanAnimator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            if (titanShinL == null) titanShinL = titanAnimator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            if (titanShinR == null) titanShinR = titanAnimator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            if (titanFootL == null) titanFootL = titanAnimator.GetBoneTransform(HumanBodyBones.LeftFoot);
            if (titanFootR == null) titanFootR = titanAnimator.GetBoneTransform(HumanBodyBones.RightFoot);
            if (titanToeL == null) titanToeL = titanAnimator.GetBoneTransform(HumanBodyBones.LeftToes);
            if (titanToeR == null) titanToeR = titanAnimator.GetBoneTransform(HumanBodyBones.RightToes);
        }
    }

    static bool IsFingerBoneName(string lower)
    {
        return lower.StartsWith("thumb.") || lower.StartsWith("index.") ||
               lower.StartsWith("middle.") || lower.StartsWith("ring.") ||
               lower.StartsWith("pinkie.");
    }

    void DestroyTitanVisual()
    {
        for (int i = 0; i < hardeningCrystalObjects.Count; i++)
        {
            if (hardeningCrystalObjects[i] != null)
                Destroy(hardeningCrystalObjects[i]);
        }
        hardeningCrystalObjects.Clear();
        hardeningVaporL = null;
        hardeningVaporR = null;

        ClearLightningBolts();
        if (titanVisualInstance != null)
        {
            Destroy(titanVisualInstance);
            titanVisualInstance = null;
        }
        titanAnimator = null;
        hasHumanoidAnimClips = false;
        restLocalRot.Clear();
        leftFingerBones.Clear();
        rightFingerBones.Clear();
        titanHipsBone = titanSpineBone = titanChestBone = titanNeckBone = titanHeadBone = titanJawBone = null;
        titanShoulderL = titanShoulderR = titanUpperArmL = titanUpperArmR = titanForearmL = titanForearmR = null;
        titanHandL = titanHandR = titanThighL = titanThighR = titanShinL = titanShinR = null;
        titanFootL = titanFootR = titanToeL = titanToeR = null;
    }

    // -------------------------------------------------------------------------
    // Titan Movement + Space Jump
    // -------------------------------------------------------------------------

    void UpdateTitanMovement(float dt)
    {
        if (charController == null || !charController.enabled) return;

        float h = Input.GetAxisRaw("Horizontal");
        float v = Input.GetAxisRaw("Vertical");
        Vector3 input = new Vector3(h, 0f, v);
        bool hasInput = input.sqrMagnitude > 0.01f;
        if (hasInput) input.Normalize();
        titanIsMoving = hasInput;

        Camera cam = Camera.main;
        Vector3 moveDir = Vector3.zero;
        if (hasInput)
        {
            Vector3 fwd = cam != null ? cam.transform.forward : transform.forward;
            Vector3 right = cam != null ? cam.transform.right : transform.right;
            fwd.y = 0f; right.y = 0f;
            if (fwd.sqrMagnitude > 0.001f) fwd.Normalize();
            if (right.sqrMagnitude > 0.001f) right.Normalize();
            moveDir = (fwd * input.z + right * input.x).normalized;
        }

        bool grounded = CheckEffectivelyGrounded();
        if (grounded)
        {
            coyoteTimer = 0.14f;
            notGroundedTimer = 0f;
            if (!wasGroundedLastFrame)
            {
                float fallDistance = fallPeakY - transform.position.y;
                bool wasRealJump = jumpPhase == TitanJumpPhase.Takeoff || jumpPhase == TitanJumpPhase.Airborne;
                if (fallDistance >= 6.0f)
                {
                    // Heavy high-fall one-knee kneel (holds >= 1.2s at bottom before rising)
                    jumpPhase = TitanJumpPhase.Landing;
                    landingDuration = 1.85f;
                    landingTimer = landingDuration;
                    SpawnGroundDustBurst(transform.position, 7.2f, 18);
                }
                else if (wasRealJump || airborneDuration >= 0.45f)
                {
                    // Normal jump one-knee kneel (holds >= 1.05s at bottom before rising)
                    jumpPhase = TitanJumpPhase.Landing;
                    landingDuration = 1.65f;
                    landingTimer = landingDuration;
                    SpawnGroundDustBurst(transform.position, 5.8f, 14);
                }
                else
                {
                    jumpPhase = TitanJumpPhase.None;
                }
                jumpAnimTimer = 0f;
            }
            else if (jumpPhase == TitanJumpPhase.Landing && landingTimer <= 0f)
            {
                jumpPhase = TitanJumpPhase.None;
            }

            airborneDuration = 0f;
            fallPeakY = transform.position.y;
            if (verticalVelocity <= 0f)
                verticalVelocity = -14.0f;
        }
        else
        {
            coyoteTimer = Mathf.Max(0f, coyoteTimer - dt);
            notGroundedTimer += dt;
            airborneDuration += dt;
            if (transform.position.y > fallPeakY)
                fallPeakY = transform.position.y;
            verticalVelocity -= titanGravity * dt;

            if (jumpPhase == TitanJumpPhase.Takeoff && verticalVelocity <= 8.0f)
                jumpPhase = TitanJumpPhase.Airborne;
            else if (jumpPhase == TitanJumpPhase.None && notGroundedTimer >= 0.18f)
                jumpPhase = TitanJumpPhase.Airborne;
        }

        // Visual airborne state is debounced (0.18s) so ramps, curbs & canal edges NEVER glitch into jump pose
        isVisuallyAirborne = jumpPhase == TitanJumpPhase.Takeoff || jumpPhase == TitanJumpPhase.Airborne;

        bool movementLocked = transformSeqTimer > 0f || landingTimer > 0f || jumpPhase == TitanJumpPhase.Anticipation
            || ((actionType == 1 || actionType == 2 || actionType == 3 || actionType == 4) && actionTimer > 0f);

        // Phase 1: Space starts short heavy Anticipation crouch (0.14s) before explosive takeoff!
        if (jumpPhase == TitanJumpPhase.None && !movementLocked && Input.GetKeyDown(KeyCode.Space) && coyoteTimer > 0f)
        {
            jumpPhase = TitanJumpPhase.Anticipation;
            jumpPhaseTimer = 0f;
            coyoteTimer = 0f;
        }

        // Advance Anticipation -> Explosive Takeoff (fires Eren's real Jumping.fbx clip!)
        if (jumpPhase == TitanJumpPhase.Anticipation)
        {
            jumpPhaseTimer += dt;
            if (jumpPhaseTimer >= 0.10f)
            {
                jumpPhase = TitanJumpPhase.Takeoff;
                jumpPhaseTimer = 0f;
                verticalVelocity = Mathf.Sqrt(2f * titanGravity * Mathf.Max(1f, titanJumpHeight));
                notGroundedTimer = 0.25f;
                jumpAnimTimer = 0.22f;
                isVisuallyAirborne = true;
                grounded = false;
                SpawnGroundDustBurst(transform.position, 5.8f, 14);

                if (titanAnimator != null && titanAnimator.isActiveAndEnabled && hasHumanoidAnimClips && HasAnimatorTrigger(titanAnimator, "Jump"))
                    titanAnimator.SetTrigger("Jump");

                if (AOTMultiplayer.IsConnected && netPlayer != null && netPlayer.IsSpawned)
                    netPlayer.RequestTitanSkill(12);
            }
        }

        wasGroundedLastFrame = grounded;

        if (movementLocked)
            moveDir = Vector3.zero;

        Vector3 localMoveDirection = transform.InverseTransformDirection(moveDir);
        localMoveDirection.y = 0f;
        localMoveDirection = Vector3.ClampMagnitude(localMoveDirection, 1f);
        bool animatorWalking = hasInput && !movementLocked && grounded && jumpPhase != TitanJumpPhase.Landing;
        ApplyTitanLocomotionAnimation(localMoveDirection.x, localMoveDirection.z, animatorWalking, !isVisuallyAirborne);
        if (AOTMultiplayer.IsConnected && netPlayer != null && netPlayer.IsOwner && netPlayer.IsSpawned)
            netPlayer.SyncTitanLocomotion(localMoveDirection.x, localMoveDirection.z, animatorWalking, !isVisuallyAirborne);

        float speedMult = grounded ? 1f : titanAirControl;
        Vector3 velocity = moveDir * (titanMoveSpeed * speedMult) + Vector3.up * verticalVelocity;
        charController.Move(velocity * dt);
    }

    void ApplyTitanLocomotionAnimation(float moveX, float moveY, bool moving, bool grounded)
    {
        if (titanAnimator == null || !titanAnimator.isActiveAndEnabled || !hasHumanoidAnimClips)
            return;

        titanAnimator.SetFloat("MoveX", Mathf.Clamp(moveX, -1f, 1f));
        titanAnimator.SetFloat("MoveY", Mathf.Clamp(moveY, -1f, 1f));
        titanAnimator.SetBool("IsWalking", moving);
        titanAnimator.SetBool("IsGrounded", grounded);
    }

    bool CheckEffectivelyGrounded()
    {
        if (charController == null) return false;
        if (charController.isGrounded) return true;
        // During active upward jump, never snap back to grounded
        if (verticalVelocity > 2.5f || jumpAnimTimer > 0.05f) return false;
        // Short downward spherecast to hug ramps, stairs, curbs and canal edges smoothly
        Vector3 origin = transform.position + Vector3.up * 2.2f;
        return Physics.SphereCast(origin, 1.55f, Vector3.down, out _, 2.65f, ~0, QueryTriggerInteraction.Ignore);
    }

    // -------------------------------------------------------------------------
    // Anatomical Pose & Layered Animations (No T-Pose, No T-Rex Hands, Flat Feet)
    // -------------------------------------------------------------------------

    void UpdateTitanPose(float dt)
    {
        if (dt <= 0f) return;

        titanIdlePhase += dt * 1.9f;
        if (titanIsMoving && charController != null && charController.isGrounded)
            titanRunPhase += dt * 8.2f;

        if (actionTimer > 0f)
            actionTimer = Mathf.Max(0f, actionTimer - dt);
        else
            actionType = 0;

        if (jumpAnimTimer > 0f) jumpAnimTimer = Mathf.Max(0f, jumpAnimTimer - dt);
        if (landingTimer > 0f) landingTimer = Mathf.Max(0f, landingTimer - dt);
        if (transformSeqTimer > 0f)
        {
            transformSeqTimer = Mathf.Max(0f, transformSeqTimer - dt);
            if (titanVisualInstance != null)
            {
                float t = 1f - Mathf.Clamp01(transformSeqTimer / TransformSeqDuration);
                float scale;
                if (t < 0.22f)
                {
                    float u = 1f - Mathf.Pow(1f - (t / 0.22f), 3f);
                    scale = Mathf.Lerp(0.42f, 0.88f, u);
                }
                else if (t < 0.44f)
                {
                    float u = Mathf.SmoothStep(0f, 1f, (t - 0.22f) / 0.22f);
                    scale = Mathf.Lerp(0.88f, 1.0f, u);
                }
                else
                {
                    scale = 1.0f;
                }
                titanVisualInstance.transform.localScale = titanBaseScale * scale;
            }
        }
        else if (titanVisualInstance != null && titanVisualInstance.transform.localScale != titanBaseScale)
        {
            titanVisualInstance.transform.localScale = titanBaseScale;
        }

        // When using the real Humanoid AttackTitanAnimator, ONLY layer subtle skill overrides
        // (roar jaw/head/chest, kick leg, jump/land absorb) so we never fight the Animator!
        if (!hasHumanoidAnimClips)
        {
            ApplyFullAnatomicalProceduralPose(dt);
        }
        else
        {
            ApplyHumanoidSkillOverlays();
        }

        AlignFeetFlatToGround();
    }

    void ApplyFullAnatomicalProceduralPose(float dt)
    {
        bool moving = titanIsMoving && (charController == null || charController.isGrounded);
        bool airborne = charController != null && !charController.isGrounded;

        float breathe = Mathf.Sin(titanIdlePhase);
        float runSin = Mathf.Sin(titanRunPhase);
        float runCos = Mathf.Cos(titanRunPhase);
        float landNorm = landingTimer > 0f ? 1f - Mathf.Clamp01(landingTimer / 1.5f) : -1f;
        float landSquash = landNorm >= 0f
            ? (landNorm < 0.22f ? Mathf.SmoothStep(0f, 1f, landNorm / 0.22f) : (landNorm < 0.68f ? 1f : Mathf.SmoothStep(1f, 0f, (landNorm - 0.68f) / 0.32f)))
            : 0f;

        // 1. Torso & Spine (natural upright Attack Titan stance, forward power lean while running)
        float spinePitch = moving ? 14f + Mathf.Sin(titanRunPhase * 2f) * 3f : 2.5f + breathe * 1.2f;
        float spineYaw = moving ? runSin * 6.5f : 0f;
        spinePitch += landSquash * 28f;

        if (actionType == 1 && actionDuration > 0f)
        {
            float p = 1f - (actionTimer / actionDuration);
            // Phase 1 (0..0.38): tilt head/torso BACK to inhale; Phase 2 (0.38..1): roar peak & recover
            if (p < 0.38f)
            {
                float w = p / 0.38f;
                spinePitch += Mathf.Lerp(0f, -24f, w);
            }
            else
            {
                float rp = (p - 0.38f) / 0.62f;
                if (!roarPeakTriggered)
                {
                    roarPeakTriggered = true;
                    SpawnRoarVFX();
                    roarPulsesRemaining = 4;
                    roarPulseTimer = 0f;
                }
                spinePitch += Mathf.Lerp(-24f, 0f, rp);
            }
        }
        else if (actionType == 3 || actionType == 4)
        {
            float p = 1f - (actionTimer / Mathf.Max(0.1f, actionDuration));
            float punchTwist = Mathf.Sin(p * Mathf.PI);
            spineYaw += (actionType == 3 ? 28f : -28f) * punchTwist;
            spinePitch += 12f * punchTwist;
        }
        else if (actionType == 2 && actionDuration > 0f)
        {
            float p = 1f - (actionTimer / actionDuration);
            float leanBack = (p > 0.2f && p < 0.7f) ? Mathf.Sin((p - 0.2f) / 0.5f * Mathf.PI) : 0f;
            spinePitch -= 18f * leanBack;
        }

        SetBoneFromRest(titanSpineBone, Quaternion.Euler(spinePitch * 0.55f, spineYaw * 0.5f, 0f), dt, 10f);
        SetBoneFromRest(titanChestBone, Quaternion.Euler(spinePitch * 0.45f, spineYaw * 0.5f, 0f), dt, 10f);

        // 2. Head & Jaw (tilt head BACK first, THEN open jaw & trigger roar VFX)
        float headPitch = moving ? -6f : breathe * 1.4f;
        float jawOpen = 0f;
        if (actionType == 1 && actionDuration > 0f)
        {
            float p = 1f - (actionTimer / actionDuration);
            if (p < 0.38f)
            {
                float w = p / 0.38f;
                headPitch += Mathf.Lerp(0f, -34f, w);
                jawOpen = Mathf.Lerp(0f, 8f, w);
            }
            else
            {
                float rp = Mathf.Sin((p - 0.38f) / 0.62f * Mathf.PI);
                headPitch += -30f * rp;
                jawOpen = 38f * rp;
            }
        }
        SetBoneFromRest(titanHeadBone, Quaternion.Euler(headPitch, -spineYaw * 0.4f, 0f), dt, 11f);
        SetBoneFromRest(titanJawBone, Quaternion.Euler(jawOpen, 0f, 0f), dt, 14f);

        // 3. Arms — natural hanging Attack Titan posture (eliminates T-pose & T-Rex curled hands!)
        float armSwingL = moving ? runSin * 34f : breathe * 2.0f;
        float armSwingR = moving ? -runSin * 34f : -breathe * 2.0f;
        float elbowBendL = moving ? 42f + Mathf.Max(0f, -runSin) * 18f : 18f;
        float elbowBendR = moving ? 42f + Mathf.Max(0f, runSin) * 18f : 18f;

        if (airborne)
        {
            armSwingL = -24f; armSwingR = -24f;
            elbowBendL = 32f; elbowBendR = 32f;
        }

        // Punch wind-up -> explosive forward drive -> smooth recovery
        float punchCurlL = 0.25f;
        float punchCurlR = 0.25f;
        if (actionType == 3 && actionDuration > 0f)
        {
            float p = 1f - (actionTimer / actionDuration);
            if (p < 0.25f)
            {
                float w = p / 0.25f;
                armSwingL = Mathf.Lerp(armSwingL, 38f, w);
                elbowBendL = Mathf.Lerp(elbowBendL, 95f, w);
            }
            else
            {
                float s = Mathf.Sin((p - 0.25f) / 0.75f * Mathf.PI);
                armSwingL = Mathf.Lerp(armSwingL, -88f, s);
                elbowBendL = Mathf.Lerp(elbowBendL, 8f, s);
            }
            punchCurlL = 0.95f;
        }
        else if (actionType == 4 && actionDuration > 0f)
        {
            float p = 1f - (actionTimer / actionDuration);
            if (p < 0.25f)
            {
                float w = p / 0.25f;
                armSwingR = Mathf.Lerp(armSwingR, 38f, w);
                elbowBendR = Mathf.Lerp(elbowBendR, 95f, w);
            }
            else
            {
                float s = Mathf.Sin((p - 0.25f) / 0.75f * Mathf.PI);
                armSwingR = Mathf.Lerp(armSwingR, -88f, s);
                elbowBendR = Mathf.Lerp(elbowBendR, 8f, s);
            }
            punchCurlR = 0.95f;
        }

        if (IsHardeningActive)
        {
            punchCurlL = Mathf.Max(punchCurlL, 0.85f);
            punchCurlR = Mathf.Max(punchCurlR, 0.85f);
        }

        // Pull arms DOWN naturally from Blender T-pose (+68 / -68 roll) with slight athletic flare
        SetBoneFromRest(titanUpperArmL, Quaternion.Euler(armSwingL, 0f, -66f), dt, 12f);
        SetBoneFromRest(titanUpperArmR, Quaternion.Euler(armSwingR, 0f, 66f), dt, 12f);
        SetBoneFromRest(titanForearmL, Quaternion.Euler(-elbowBendL, 0f, 0f), dt, 13f);
        SetBoneFromRest(titanForearmR, Quaternion.Euler(-elbowBendR, 0f, 0f), dt, 13f);
        SetBoneFromRest(titanHandL, Quaternion.identity, dt, 12f);
        SetBoneFromRest(titanHandR, Quaternion.identity, dt, 12f);

        ApplyFingerCurl(leftFingerBones, punchCurlL, dt);
        ApplyFingerCurl(rightFingerBones, punchCurlR, dt);

        // 4. Legs — heavy anatomical stride, jump tuck, landing kneel-down, and 3-phase kick
        float legL = moving ? -runSin * 36f : 0f;
        float legR = moving ? runSin * 36f : 0f;
        float kneeL = moving ? Mathf.Max(0f, runCos) * 44f + 6f : 4f;
        float kneeR = moving ? Mathf.Max(0f, -runCos) * 44f + 6f : 4f;

        if (airborne)
        {
            legL = -34f; legR = 14f;
            kneeL = 52f; kneeR = 26f;
        }
        else if (landSquash > 0.01f)
        {
            legL = -58f * landSquash;
            kneeL = 78f * landSquash;
            legR = 24f * landSquash;
            kneeR = 92f * landSquash;
        }

        if (actionType == 2 && actionDuration > 0f)
        {
            float p = 1f - (actionTimer / actionDuration);
            if (p < 0.28f)
            {
                float w = p / 0.28f;
                legR = Mathf.Lerp(legR, 30f, w);
                kneeR = Mathf.Lerp(kneeR, 65f, w);
            }
            else if (p < 0.62f)
            {
                float s = Mathf.Sin((p - 0.28f) / 0.34f * Mathf.PI);
                legR = Mathf.Lerp(30f, -82f, s);
                kneeR = Mathf.Lerp(65f, 6f, s);
            }
            else
            {
                float r = (p - 0.62f) / 0.38f;
                legR = Mathf.Lerp(-82f, 0f, r);
                kneeR = Mathf.Lerp(6f, 4f, r);
            }
        }

        SetBoneFromRest(titanThighL, Quaternion.Euler(legL, 0f, 0f), dt, 12f);
        SetBoneFromRest(titanThighR, Quaternion.Euler(legR, 0f, 0f), dt, 12f);
        SetBoneFromRest(titanShinL, Quaternion.Euler(kneeL, 0f, 0f), dt, 12f);
        SetBoneFromRest(titanShinR, Quaternion.Euler(kneeR, 0f, 0f), dt, 12f);
    }

    void RotateBoneWorldPitch(Transform bone, float degrees)
    {
        if (bone == null || Mathf.Abs(degrees) < 0.01f) return;
        bone.rotation = Quaternion.AngleAxis(degrees, transform.right) * bone.rotation;
    }

    void RotateBoneWorldRoll(Transform bone, float degrees)
    {
        if (bone == null || Mathf.Abs(degrees) < 0.01f) return;
        bone.rotation = Quaternion.AngleAxis(degrees, transform.forward) * bone.rotation;
    }

    void ApplyHumanoidSkillOverlays()
    {
        // Let AttackTitanAnimator play the real Humanoid clips (including Eren's Jumping.fbx) cleanly!
        // Keep speed at 1.0 during Landing so Jumping -> Idle blends out immediately on IsGrounded.
        if (titanAnimator != null && titanAnimator.isActiveAndEnabled)
        {
            bool poseLock = (actionType == 1 || actionType == 2) && actionTimer > 0f;
            bool inJump = jumpPhase == TitanJumpPhase.Takeoff || jumpPhase == TitanJumpPhase.Airborne;
            titanAnimator.speed = poseLock ? 0.14f : (inJump ? 0.88f : 1.0f);
        }

        // Dedicated 4-stage Attack Titan transformation emergence (2.15s):
        // Stage 1 (0.00..0.22): heavy impact compression & low predator crouch
        // Stage 2 (0.22..0.44): tension hold & muscle surge right before awakening
        // Stage 3 (0.44..0.72): explosive chest-thrust skyward roar + wide brawler arms + nape/shoulder steam burst
        // Stage 4 (0.72..1.00): grounded smooth settle directly into live Idle breathing pose
        if (transformSeqTimer > 0f)
        {
            float t = 1f - Mathf.Clamp01(transformSeqTimer / TransformSeqDuration);
            float spinePitch;
            float headPitch;
            float jawOpen;
            float thighPitch;
            float shinPitch;
            float footPitch;
            float armPitch;
            float armRoll;
            float forearmPitch;

            if (t < 0.22f)
            {
                float u = Mathf.SmoothStep(0f, 1f, t / 0.22f);
                spinePitch = Mathf.Lerp(42f, 36f, u);
                headPitch = Mathf.Lerp(22f, 16f, u);
                jawOpen = Mathf.Lerp(0f, 6f, u);
                thighPitch = Mathf.Lerp(-54f, -46f, u);
                shinPitch = Mathf.Lerp(92f, 78f, u);
                footPitch = -(thighPitch + shinPitch);
                armPitch = Mathf.Lerp(26f, 22f, u);
                armRoll = Mathf.Lerp(12f, 8f, u);
                forearmPitch = Mathf.Lerp(-32f, -28f, u);
            }
            else if (t < 0.44f)
            {
                float u = Mathf.SmoothStep(0f, 1f, (t - 0.22f) / 0.22f);
                spinePitch = Mathf.Lerp(36f, 30f, u);
                headPitch = Mathf.Lerp(16f, 12f, u);
                jawOpen = Mathf.Lerp(6f, 12f, u);
                thighPitch = Mathf.Lerp(-46f, -38f, u);
                shinPitch = Mathf.Lerp(78f, 66f, u);
                footPitch = -(thighPitch + shinPitch);
                armPitch = Mathf.Lerp(22f, 26f, u);
                armRoll = Mathf.Lerp(8f, 12f, u);
                forearmPitch = Mathf.Lerp(-28f, -26f, u);
            }
            else if (t < 0.72f)
            {
                if (!transformAwakeningSteamFired)
                {
                    transformAwakeningSteamFired = true;
                    float pMult = AOTGameRuntime.IsLowParticles ? 0.40f : 1.0f;
                    Vector3 napePos = titanNeckBone != null ? titanNeckBone.position : (transform.position + Vector3.up * 11f);
                    SpawnSteamColumn(napePos, 2.8f, Mathf.Max(8, Mathf.RoundToInt(26 * pMult)), 9.5f, 1.7f);
                    SpawnWaveRing(transform.position + Vector3.up * 0.6f, Vector3.up, 2.4f, 22.0f, 0.58f, 0.75f, new Color(1.0f, 0.86f, 0.48f, 0.72f));
                    SpawnWaveRing(napePos, transform.forward, 1.4f, 14.0f, 0.48f, 0.45f, new Color(0.98f, 0.90f, 0.72f, 0.58f));
                }
                float u = Mathf.SmoothStep(0f, 1f, (t - 0.44f) / 0.28f);
                spinePitch = Mathf.Lerp(30f, -20f, u);
                headPitch = Mathf.Lerp(12f, -32f, u);
                jawOpen = Mathf.Lerp(12f, 36f, u);
                thighPitch = Mathf.Lerp(-38f, -10f, u);
                shinPitch = Mathf.Lerp(66f, 18f, u);
                footPitch = -(thighPitch + shinPitch);
                armPitch = Mathf.Lerp(26f, 18f, u);
                armRoll = Mathf.Lerp(12f, 34f, u); // fierce wide Attack Titan roar flare
                forearmPitch = Mathf.Lerp(-26f, -22f, u);
            }
            else
            {
                float u = Mathf.SmoothStep(0f, 1f, (t - 0.72f) / 0.28f);
                spinePitch = Mathf.Lerp(-20f, 0f, u);
                headPitch = Mathf.Lerp(-32f, 0f, u);
                jawOpen = Mathf.Lerp(36f, 0f, u);
                thighPitch = Mathf.Lerp(-10f, 0f, u);
                shinPitch = Mathf.Lerp(18f, 0f, u);
                footPitch = -(thighPitch + shinPitch);
                armPitch = Mathf.Lerp(18f, 0f, u);
                armRoll = Mathf.Lerp(34f, 0f, u);
                forearmPitch = Mathf.Lerp(-22f, 0f, u);
            }

            RotateBoneWorldPitch(titanSpineBone, spinePitch);
            RotateBoneWorldPitch(titanHeadBone, headPitch);
            if (titanJawBone != null) titanJawBone.localRotation *= Quaternion.Euler(jawOpen, 0f, 0f);
            RotateBoneWorldPitch(titanThighL, thighPitch);
            RotateBoneWorldPitch(titanShinL, shinPitch);
            RotateBoneWorldPitch(titanFootL, footPitch);
            RotateBoneWorldPitch(titanThighR, thighPitch);
            RotateBoneWorldPitch(titanShinR, shinPitch);
            RotateBoneWorldPitch(titanFootR, footPitch);
            RotateBoneWorldRoll(titanUpperArmL, armRoll);
            RotateBoneWorldRoll(titanUpperArmR, -armRoll);
            RotateBoneWorldPitch(titanUpperArmL, armPitch);
            RotateBoneWorldPitch(titanUpperArmR, armPitch);
            RotateBoneWorldPitch(titanForearmL, forearmPitch);
            RotateBoneWorldPitch(titanForearmR, forearmPitch);
            ApplyFingerCurl(leftFingerBones, 0.90f, Time.deltaTime);
            ApplyFingerCurl(rightFingerBones, 0.90f, Time.deltaTime);
            return;
        }

        if (jumpPhase == TitanJumpPhase.Anticipation)
        {
            // Real knee/hip launch crouch instead of sliding the whole model straight down
            float p = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(jumpPhaseTimer / 0.10f));
            jumpVisualDropY = 0f;
            RotateBoneWorldPitch(titanSpineBone, 24f * p);
            RotateBoneWorldPitch(titanHeadBone, -10f * p);
            RotateBoneWorldPitch(titanThighL, -36f * p);
            RotateBoneWorldPitch(titanShinL, 68f * p);
            RotateBoneWorldPitch(titanFootL, -32f * p);
            RotateBoneWorldPitch(titanThighR, -36f * p);
            RotateBoneWorldPitch(titanShinR, 68f * p);
            RotateBoneWorldPitch(titanFootR, -32f * p);
            RotateBoneWorldPitch(titanUpperArmL, 26f * p);
            RotateBoneWorldPitch(titanUpperArmR, 26f * p);
        }
        else if (jumpPhase == TitanJumpPhase.Takeoff || jumpPhase == TitanJumpPhase.Airborne)
        {
            // Subtle, anatomically-safe Titan weight overlay on top of HT_Jumping.fbx
            // (Avoid extreme world-Z rolls that bow-leg or twist asymmetric frames!)
            float w = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(airborneDuration / 0.14f));
            bool rising = verticalVelocity > 0f;
            float phasePitch = rising ? -4f : 10f;

            RotateBoneWorldPitch(titanSpineBone, (10f + phasePitch) * w);
            RotateBoneWorldPitch(titanHeadBone, (-8f - phasePitch * 0.3f) * w);

            // Restrained arm tuck & slight elbow bend (Unity left-handed +Z roll)
            RotateBoneWorldRoll(titanUpperArmL, 18f * w);
            RotateBoneWorldRoll(titanUpperArmR, -18f * w);
            RotateBoneWorldPitch(titanUpperArmL, -16f * w);
            RotateBoneWorldPitch(titanUpperArmR, -16f * w);
            RotateBoneWorldPitch(titanForearmL, -20f * w);
            RotateBoneWorldPitch(titanForearmR, -20f * w);

            // Gentle inward thigh tuck + natural heavy knee bend (no O-shaped bowing!)
            RotateBoneWorldRoll(titanThighL, 8f * w);
            RotateBoneWorldRoll(titanThighR, -8f * w);
            RotateBoneWorldPitch(titanShinL, 18f * w);
            RotateBoneWorldPitch(titanShinR, 18f * w);
        }

        if (actionType == 1 && actionDuration > 0f)
        {
            float p = 1f - (actionTimer / actionDuration);
            float headTilt;
            float jawOpen;
            if (p < 0.36f)
            {
                float w = Mathf.SmoothStep(0f, 1f, p / 0.36f);
                headTilt = Mathf.Lerp(0f, -58f, w);
                jawOpen = Mathf.Lerp(0f, 12f, w);
            }
            else if (p < 0.82f)
            {
                if (!roarPeakTriggered)
                {
                    roarPeakTriggered = true;
                    SpawnRoarVFX();
                    roarPulsesRemaining = 4;
                    roarPulseTimer = 0f;
                }
                headTilt = -58f;
                jawOpen = 52f;
            }
            else
            {
                float r = Mathf.SmoothStep(0f, 1f, (p - 0.82f) / 0.18f);
                headTilt = Mathf.Lerp(-58f, 0f, r);
                jawOpen = Mathf.Lerp(52f, 0f, r);
            }

            // Use world-space character axes so Bip001 (AoTWA Attack Titan) roars cleanly skyward instead of twisting on local axes.
            RotateBoneWorldPitch(titanSpineBone, headTilt * 0.45f);
            RotateBoneWorldPitch(titanHeadBone, headTilt * 0.85f);
            if (titanJawBone != null) titanJawBone.localRotation *= Quaternion.Euler(jawOpen, 0f, 0f);
            float armFlare = 18f * Mathf.Abs(headTilt) / 58f;
            RotateBoneWorldPitch(titanUpperArmL, headTilt * -0.25f);
            RotateBoneWorldPitch(titanUpperArmR, headTilt * -0.25f);
            RotateBoneWorldRoll(titanUpperArmL, armFlare);
            RotateBoneWorldRoll(titanUpperArmR, -armFlare);
        }
        else if (actionType == 2 && actionDuration > 0f)
        {
            float p = 1f - (actionTimer / actionDuration);
            // Smooth continuous EaseIn-EaseOut kick arc (chamber -> explosive snap -> fluid recovery)
            float kickAngle;
            float kneeAngle;
            if (p < 0.24f)
            {
                float u = Mathf.SmoothStep(0f, 1f, p / 0.24f);
                kickAngle = Mathf.Lerp(0f, 26f, u);
                kneeAngle = Mathf.Lerp(0f, 52f, u);
            }
            else if (p < 0.56f)
            {
                float u = Mathf.SmoothStep(0f, 1f, (p - 0.24f) / 0.32f);
                kickAngle = Mathf.Lerp(26f, -86f, u);
                kneeAngle = Mathf.Lerp(52f, 4f, u);
            }
            else
            {
                float u = Mathf.SmoothStep(0f, 1f, (p - 0.56f) / 0.44f);
                kickAngle = Mathf.Lerp(-86f, 0f, u);
                kneeAngle = Mathf.Lerp(4f, 0f, u);
            }
            float torsoCounter = Mathf.Sin(Mathf.Clamp01((p - 0.12f) / 0.72f) * Mathf.PI) * -18f;
            RotateBoneWorldPitch(titanThighR, kickAngle);
            RotateBoneWorldPitch(titanShinR, kneeAngle);
            RotateBoneWorldPitch(titanSpineBone, torsoCounter);
        }

        // One-knee Titan landing kneel (matches leg-break knockdown: front foot flat forward, back knee & foot resting flat behind)
        if (jumpPhase == TitanJumpPhase.Landing && landingTimer > 0f)
        {
            float dur = Mathf.Max(1.0f, landingDuration);
            float landNorm = 1f - Mathf.Clamp01(landingTimer / dur);
            // 0..0.16: drop into one-knee kneel -> 0.16..0.82: hold (>= 1.0s) -> 0.82..1.0: slow controlled rise
            float land = landNorm < 0.16f ? Mathf.SmoothStep(0f, 1f, landNorm / 0.16f)
                : (landNorm < 0.82f ? 1f : Mathf.SmoothStep(1f, 0f, (landNorm - 0.82f) / 0.18f));
            // Let the real foot/knee ground clamp place the Titan flush on the ground (never blind negative offset!)
            jumpVisualDropY = 0f;
            RotateBoneWorldPitch(titanSpineBone, 22f * land);
            RotateBoneWorldPitch(titanHeadBone, 12f * land);
            // Front leg (Left): bent forward with foot flat on ground
            RotateBoneWorldPitch(titanThighL, -68f * land);
            RotateBoneWorldPitch(titanShinL, 78f * land);
            RotateBoneWorldPitch(titanFootL, -10f * land);
            // Back leg (Right): thigh slightly back, shin flat along ground (+86° total, never tilting up), foot counter-rotated to 0° total so sole faces the ground
            RotateBoneWorldPitch(titanThighR, 14f * land);
            RotateBoneWorldPitch(titanShinR, 72f * land);
            RotateBoneWorldPitch(titanFootR, -86f * land);
            RotateBoneWorldPitch(titanUpperArmL, -24f * land);
            RotateBoneWorldPitch(titanUpperArmR, 12f * land);
            RotateBoneWorldPitch(titanForearmL, -22f * land);
            RotateBoneWorldPitch(titanForearmR, -18f * land);
        }
        else if (jumpPhase != TitanJumpPhase.Anticipation)
        {
            jumpVisualDropY = 0f;
        }

        float targetCurl = (IsHardeningActive || actionType == 3 || actionType == 4) ? 0.9f : 0f;
        if (targetCurl > 0.01f)
        {
            ApplyFingerCurl(leftFingerBones, actionType == 3 || IsHardeningActive ? targetCurl : 0.2f, Time.deltaTime);
            ApplyFingerCurl(rightFingerBones, actionType == 4 || IsHardeningActive ? targetCurl : 0.2f, Time.deltaTime);
        }
    }

    void ApplyFingerCurl(List<Transform> fingers, float amount01, float dt)
    {
        float deg = Mathf.Lerp(10f, 72f, Mathf.Clamp01(amount01));
        for (int i = 0; i < fingers.Count; i++)
        {
            Transform f = fingers[i];
            if (f == null || !restLocalRot.TryGetValue(f, out Quaternion rest)) continue;
            Quaternion target = rest * Quaternion.Euler(deg, 0f, 0f);
            f.localRotation = Quaternion.Slerp(f.localRotation, target, Mathf.Clamp01(dt * 14f));
        }
    }

    void SetBoneFromRest(Transform bone, Quaternion delta, float dt, float speed)
    {
        if (bone == null) return;
        if (!restLocalRot.TryGetValue(bone, out Quaternion rest)) return;
        Quaternion target = rest * delta;
        bone.localRotation = Quaternion.Slerp(bone.localRotation, target, Mathf.Clamp01(dt * speed));
    }

    void AlignFeetFlatToGround()
    {
        // When using the real Humanoid AttackTitanAnimator, let the walk/run clip drive ankles
        // cleanly so feet never twist sideways mid-stride.
        if (hasHumanoidAnimClips) return;

        Vector3 groundNormal = Vector3.up;
        Terrain t = Terrain.activeTerrain;
        if (t != null && t.terrainData != null)
        {
            Vector3 local = transform.position - t.transform.position;
            Vector3 size = t.terrainData.size;
            if (size.x > 0f && size.z > 0f)
                groundNormal = t.terrainData.GetInterpolatedNormal(local.x / size.x, local.z / size.z);
        }

        AlignSingleFootFlat(titanFootL, titanToeL, groundNormal);
        AlignSingleFootFlat(titanFootR, titanToeR, groundNormal);
    }

    void AlignSingleFootFlat(Transform foot, Transform toe, Vector3 groundNormal)
    {
        if (foot == null || toe == null) return;
        Vector3 curDir = (toe.position - foot.position);
        if (curDir.sqrMagnitude < 0.0001f) return;
        curDir.Normalize();

        Vector3 flatDir = Vector3.ProjectOnPlane(curDir, groundNormal);
        if (flatDir.sqrMagnitude < 0.0001f) return;
        flatDir.Normalize();

        // Clamp ankle twist angle so feet never snap or collide mid-stride
        float angle = Vector3.Angle(curDir, flatDir);
        if (angle > 26f || angle < 0.5f) return;

        Quaternion levelRot = Quaternion.FromToRotation(curDir, flatDir);
        foot.rotation = Quaternion.Slerp(foot.rotation, levelRot * foot.rotation, 0.22f);
    }

    void EnforceTitanFeetAboveGround()
    {
        if (titanVisualInstance == null) return;

        // While airborne or taking off, keep visual root at local Y = 0 (never floating negative below the capsule)
        if (jumpPhase == TitanJumpPhase.Takeoff || jumpPhase == TitanJumpPhase.Airborne)
        {
            jumpVisualDropY = Mathf.MoveTowards(jumpVisualDropY, 0f, Time.deltaTime * 10f);
            Vector3 airLp = titanVisualInstance.transform.localPosition;
            if (airLp.y < 0f || Mathf.Abs(airLp.y) > 0.005f)
            {
                airLp.y = Mathf.MoveTowards(airLp.y, 0f, Time.deltaTime * 12f);
                titanVisualInstance.transform.localPosition = airLp;
            }
            return;
        }

        // Smoothly apply visual squash offset directly relative to base local Y (clamped >= 0 during Landing so capsule base is never breached)
        Vector3 lp = titanVisualInstance.transform.localPosition;
        float desiredLocalY = jumpPhase == TitanJumpPhase.Landing ? Mathf.Max(0f, jumpVisualDropY) : jumpVisualDropY;
        if (Mathf.Abs(lp.y - desiredLocalY) > 0.005f)
        {
            lp.y = Mathf.Lerp(lp.y, desiredLocalY, Mathf.Clamp01(Time.deltaTime * 18f));
            titanVisualInstance.transform.localPosition = lp;
        }

        float targetBottomY = charController != null ? charController.bounds.min.y : transform.position.y;
        Terrain activeTerrain = Terrain.activeTerrain;
        if (activeTerrain != null && activeTerrain.terrainData != null)
        {
            float terrainY = activeTerrain.SampleHeight(transform.position) + activeTerrain.transform.position.y;
            if (terrainY > targetBottomY) targetBottomY = terrainY;
        }

        float lowestY = float.PositiveInfinity;
        if (titanToeL != null && titanToeL.position.y < lowestY) lowestY = titanToeL.position.y;
        if (titanToeR != null && titanToeR.position.y < lowestY) lowestY = titanToeR.position.y;
        if (titanFootL != null && titanFootL.position.y < lowestY) lowestY = titanFootL.position.y;
        if (titanFootR != null && titanFootR.position.y < lowestY) lowestY = titanFootR.position.y;

        if (float.IsInfinity(lowestY))
        {
            Renderer[] rs = titanVisualInstance.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rs.Length; i++)
            {
                if (rs[i] != null && rs[i].bounds.min.y < lowestY)
                    lowestY = rs[i].bounds.min.y;
            }
        }
        else
        {
            lowestY -= footSoleOffset;
        }

        if (!float.IsInfinity(lowestY))
        {
            float deltaY = Mathf.Clamp(targetBottomY - lowestY, -4.5f, 6.0f);
            if (Mathf.Abs(deltaY) > 0.005f)
            {
                // Instant upward snap whenever feet dip below ground; during Landing allow controlled drop so bent knees/feet actually sit flush on the street instead of floating
                float clampSpeed = deltaY > 0f ? 1.0f : (jumpPhase == TitanJumpPhase.Landing ? 0.85f : 0.35f);
                float applied = deltaY * clampSpeed;
                Vector3 nextWorldPos = new Vector3(
                    titanVisualInstance.transform.position.x,
                    titanVisualInstance.transform.position.y + applied,
                    titanVisualInstance.transform.position.z
                );
                titanVisualInstance.transform.position = nextWorldPos;
                Vector3 clampedLocal = titanVisualInstance.transform.localPosition;
                float minAllowedLocalY = jumpPhase == TitanJumpPhase.Landing ? -3.5f : 0f;
                if (clampedLocal.y < minAllowedLocalY)
                {
                    clampedLocal.y = minAllowedLocalY;
                    titanVisualInstance.transform.localPosition = clampedLocal;
                }
            }
        }
    }

    void ApplyTitanCamera()
    {
        if (AOTMultiplayer.IsConnected && netPlayer != null && !netPlayer.IsOwner)
            return;
        if (player == null || player.cameraPivot == null)
            return;

        if (!cameraSaved)
        {
            savedPivotLocalPos = player.cameraPivot.localPosition;
            Camera cam = player.cameraPivot.GetComponentInChildren<Camera>(true);
            if (cam != null)
            {
                savedCamTransform = cam.transform;
                savedCamLocalPos = cam.transform.localPosition;
            }
            cameraSaved = true;
        }

        if (transformSeqTimer > 0f)
        {
            float t = 1f - Mathf.Clamp01(transformSeqTimer / TransformSeqDuration);
            float baseY = titanCameraOffset.y;
            float baseZ = titanCameraOffset.z;

            // Cinematic Attack Titan reveal curve:
            // Impact close-up -> tension hold -> wide heroic pull-back on roar -> smooth settle to gameplay cam
            float camY;
            float camZ;
            float shakeAmp;
            if (t < 0.25f)
            {
                float u = Mathf.SmoothStep(0f, 1f, t / 0.25f);
                camY = Mathf.Lerp(baseY * 0.62f, baseY * 0.72f, u);
                camZ = Mathf.Lerp(baseZ * 0.62f, baseZ * 0.68f, u);
                shakeAmp = Mathf.Lerp(0.85f, 0.25f, u);
            }
            else if (t < 0.44f)
            {
                float u = Mathf.SmoothStep(0f, 1f, (t - 0.25f) / 0.19f);
                camY = Mathf.Lerp(baseY * 0.72f, baseY * 0.76f, u);
                camZ = Mathf.Lerp(baseZ * 0.68f, baseZ * 0.72f, u);
                shakeAmp = Mathf.Lerp(0.25f, 0.12f, u);
            }
            else if (t < 0.72f)
            {
                float u = Mathf.SmoothStep(0f, 1f, (t - 0.44f) / 0.28f);
                camY = Mathf.Lerp(baseY * 0.76f, baseY * 1.12f, u);
                camZ = Mathf.Lerp(baseZ * 0.72f, baseZ * 1.24f, u);
                shakeAmp = Mathf.Sin(u * Mathf.PI) * 0.95f;
            }
            else
            {
                float u = Mathf.SmoothStep(0f, 1f, (t - 0.72f) / 0.28f);
                camY = Mathf.Lerp(baseY * 1.12f, baseY, u);
                camZ = Mathf.Lerp(baseZ * 1.24f, baseZ, u);
                shakeAmp = Mathf.Lerp(0.18f, 0f, u);
            }

            float sx = Mathf.Sin(Time.time * 41f) * shakeAmp;
            float sy = Mathf.Cos(Time.time * 47f) * shakeAmp * 0.7f;
            player.cameraPivot.localPosition = new Vector3(sx * 0.35f, camY + sy * 0.35f, 0f);
            if (savedCamTransform != null)
                savedCamTransform.localPosition = new Vector3(sx, 2.2f + sy, camZ);
            return;
        }

        player.cameraPivot.localPosition = new Vector3(0f, titanCameraOffset.y, 0f);
        if (savedCamTransform != null)
            savedCamTransform.localPosition = new Vector3(0f, 2.2f, titanCameraOffset.z);
    }

    // -------------------------------------------------------------------------
    // Titan Active Skills & Alternating Left-Click Punch
    // -------------------------------------------------------------------------

    bool IsTitanActionLocked()
    {
        return transformSeqTimer > 0f || landingTimer > 0f || jumpPhase != TitanJumpPhase.None || isVisuallyAirborne || isReverting;
    }

    void HandleTitanSkillInput()
    {
        // Block all skills and punches while airborne, anticipating, kneeling after landing, or reverting
        if (IsTitanActionLocked())
            return;

        for (int i = 0; i < DefaultTitanSkills.Length; i++)
        {
            if (Input.GetKeyDown(DefaultTitanSkills[i].DefaultKey))
                TryActivateTitanSkill(DefaultTitanSkills[i].Id);
        }

        // Prevent breaking an in-progress punch animation
        bool isPunchActive = (actionType == 3 || actionType == 4) && actionTimer > 0.08f;
        if (Input.GetMouseButtonDown(0) && punchCooldownTimer <= 0f && !isPunchActive)
        {
            punchCooldownTimer = punchCooldown;
            byte sideAction = nextPunchLeft ? (byte)3 : (byte)4;
            nextPunchLeft = !nextPunchLeft;
            ExecutePrimaryPunch(sideAction);
        }
    }

    public void TryActivateTitanSkill(AOTTitanSkillId skillId)
    {
        if (!IsTitanForm || IsTitanActionLocked()) return;

        if (skillId == AOTTitanSkillId.RevertToHuman)
        {
            TryRevertToHuman();
            return;
        }

        if (skillId == AOTTitanSkillId.Hardening)
        {
            if (AOTMultiplayer.IsConnected && netPlayer != null && netPlayer.IsSpawned)
            {
                bool turningOn = !IsHardeningActive;
                netPlayer.RequestTitanSkill((byte)skillId);
                ShowFeedback(turningOn ? "YUMRUK SERTLEŞTİRME: AÇIK" : "YUMRUK SERTLEŞTİRME: KAPALI");
            }
            else
            {
                if (localHardeningRemaining > 0f)
                {
                    localHardeningRemaining = 0f;
                    ShowFeedback("YUMRUK SERTLEŞTİRME: KAPALI");
                }
                else
                {
                    localHardeningRemaining = 99999f;
                    ShowFeedback("YUMRUK SERTLEŞTİRME: AÇIK");
                }
            }
            return;
        }

        if (GetCooldownRemaining(skillId) > 0.01f)
        {
            ShowFeedback($"BEKLEME SÜRESİ: {Mathf.CeilToInt(GetCooldownRemaining(skillId))}s");
            return;
        }

        if (AOTMultiplayer.IsConnected && netPlayer != null && netPlayer.IsSpawned)
        {
            StartCooldown(skillId);
            netPlayer.RequestTitanSkill((byte)skillId);
            TriggerActionFeedback((byte)skillId);
            return;
        }

        switch (skillId)
        {
            case AOTTitanSkillId.Roar:
                StartCooldown(AOTTitanSkillId.Roar);
                TriggerActionFeedback(1);
                break;

            case AOTTitanSkillId.Kick:
                StartCooldown(AOTTitanSkillId.Kick);
                TriggerActionFeedback(2);
                pendingKickDamageTimer = 0.36f;
                break;
        }
    }

    void ExecutePrimaryPunch(byte sideAction)
    {
        if (AOTMultiplayer.IsConnected && netPlayer != null && netPlayer.IsSpawned)
        {
            netPlayer.RequestTitanSkill(sideAction == 3 ? (byte)10 : (byte)11);
            TriggerActionFeedback(sideAction);
            pendingPunchDamageTimer = Mathf.Clamp(punchHitDelay, 0.05f, 0.5f);
            return;
        }

        TriggerActionFeedback(sideAction);
        pendingPunchDamageTimer = Mathf.Clamp(punchHitDelay, 0.05f, 0.5f);
    }

    int ExecuteRoarPulseLocal()
    {
        int hitCount = 0;
        float radiusSqr = roarRadius * roarRadius;
        Vector3 origin = transform.position;
        var titans = TitanHealth.ActiveTitans;
        for (int i = titans.Count - 1; i >= 0; i--)
        {
            TitanHealth t = titans[i];
            if (t == null || t.IsDead) continue;
            Vector3 diff = t.transform.position - origin;
            diff.y = 0f;
            if (diff.sqrMagnitude > radiusSqr) continue;

            // Slow pulsed damage (14% max HP per pulse) — never 1-shots!
            float dmg = Mathf.Max(1f, Mathf.Max(2f, t.maxHealth) * 0.14f);
            Vector3 pushDir = diff.sqrMagnitude > 0.001f ? diff.normalized : transform.forward;
            t.TakeDamage(dmg, t.NapeWorldPosition, -pushDir, false);
            if (!t.IsDead)
            {
                CharacterController tcc = t.GetComponent<CharacterController>();
                Vector3 nudge = pushDir * 3.2f;
                if (tcc != null && tcc.enabled) tcc.Move(nudge);
                else t.transform.position += nudge;
            }
            hitCount++;
        }

        roarEdgeFlashAlpha = 0.85f;
        if (hitCount > 0 && roarShifterGainPerHit > 0f)
            localShifterPercent = Mathf.Clamp(localShifterPercent + hitCount * (roarShifterGainPerHit * 0.35f), 0f, 100f);

        return hitCount;
    }

    int ExecuteMeleeHitLocal(float range, float radius, float baseDamage)
    {
        bool isPunch = Mathf.Approximately(range, punchRange);
        Vector3 hitCenter = transform.position + transform.forward * (range * 0.55f) + Vector3.up * 5.0f;
        float rSqr = radius * radius;
        int hitCount = 0;

        var titans = TitanHealth.ActiveTitans;
        for (int i = titans.Count - 1; i >= 0; i--)
        {
            TitanHealth t = titans[i];
            if (t == null || t.IsDead) continue;
            Vector3 diff = t.transform.position - hitCenter;
            diff.y = 0f;
            if (diff.sqrMagnitude > rSqr) continue;

            // Hardened attacks 1-shot enemy Titans; unhardened punch stays 2-hit + knockback.
            float maxHp = Mathf.Max(2f, t.maxHealth);
            float dmg = IsHardeningActive
                ? Mathf.Max(1f, maxHp * 1.15f)
                : (isPunch ? Mathf.Max(1f, maxHp * 0.51f) : baseDamage);

            Vector3 knockDir = transform.forward;
            knockDir.y = 0f;
            if (knockDir.sqrMagnitude > 0.001f) knockDir.Normalize();

            t.TakeDamage(dmg, t.NapeWorldPosition, -knockDir, false);
            if (!t.IsDead && isPunch)
            {
                TitanAI titanAi = t.GetComponent<TitanAI>();
                if (titanAi != null)
                    titanAi.ApplyExternalKnockback(knockDir * 14f);
            }
            hitCount++;
        }

        if (isPunch)
            DestroyNearbyHousesOnPunch(hitCenter, radius * 1.25f);

        return hitCount;
    }

    public bool TryGetKickImpactPoint(out Vector3 impactPoint)
    {
        if (titanVisualInstance == null || (titanToeR == null && titanFootR == null))
            CacheTitanBones();

        Transform contactBone = titanToeR != null ? titanToeR : titanFootR;
        if (contactBone == null)
        {
            impactPoint = default;
            return false;
        }

        impactPoint = contactBone.position - Vector3.up * footSoleOffset;
        return true;
    }

    public int[] DestroyNearbyHousesAtKickContact()
    {
        if (!TryGetKickImpactPoint(out Vector3 impactPoint))
            return Array.Empty<int>();

        float contactRadius = Mathf.Max(0.65f, footSoleOffset + 0.35f);
        return DestroyNearbyHousesOnPunch(impactPoint, contactRadius);
    }

    public void ApplyReplicatedHouseDestruction(int[] houseSiblingIndices)
    {
        if (houseSiblingIndices == null || houseSiblingIndices.Length == 0) return;
        GameObject containerObject = GameObject.Find("Shiganshina_Medieval_Houses");
        if (containerObject == null) return;
        Transform container = containerObject.transform;

        for (int i = 0; i < houseSiblingIndices.Length; i++)
        {
            int index = houseSiblingIndices[i];
            if (index < 0 || index >= container.childCount) continue;
            GameObject houseRoot = container.GetChild(index).gameObject;
            if (houseRoot == null || !houseRoot.activeInHierarchy) continue;
            DestroyHouseRoot(houseRoot);
        }
    }

    public int[] DestroyNearbyHousesOnPunch(Vector3 hitCenter, float radius)
    {
        Collider[] cols = Physics.OverlapSphere(hitCenter, radius, ~0, QueryTriggerInteraction.Ignore);
        if (cols == null || cols.Length == 0) return Array.Empty<int>();

        var destroyedRoots = new HashSet<GameObject>();
        var destroyedSiblingIndices = new List<int>();
        for (int i = 0; i < cols.Length; i++)
        {
            Collider c = cols[i];
            if (c == null) continue;
            GameObject houseRoot = FindDestructibleMedievalHouseRoot(c.transform);
            if (houseRoot == null || !destroyedRoots.Add(houseRoot)) continue;

            if (houseRoot.transform.parent != null)
                destroyedSiblingIndices.Add(houseRoot.transform.GetSiblingIndex());
            DestroyHouseRoot(houseRoot);
        }

        return destroyedSiblingIndices.ToArray();
    }

    void DestroyHouseRoot(GameObject houseRoot)
    {
        if (houseRoot == null || !houseRoot.activeInHierarchy) return;
        houseRoot.SetActive(false);
        Destroy(houseRoot, 0.05f);
    }

    static GameObject FindDestructibleMedievalHouseRoot(Transform t)
    {
        while (t != null)
        {
            Transform parent = t.parent;
            if (parent != null && parent.name == "Shiganshina_Medieval_Houses")
                return t.gameObject;
            t = parent;
        }
        return null;
    }

    static bool HasAnimatorTrigger(Animator anim, string paramName)
    {
        if (anim == null || anim.runtimeAnimatorController == null) return false;
        AnimatorControllerParameter[] parameters = anim.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].type == AnimatorControllerParameterType.Trigger && parameters[i].name == paramName)
                return true;
        }
        return false;
    }

    public void TriggerActionFeedback(byte code)
    {
        if (code == 6)
        {
            SpawnTransformVFX();
            return;
        }
        if (code == 5)
        {
            jumpPhase = TitanJumpPhase.Takeoff;
            jumpPhaseTimer = 0f;
            jumpAnimTimer = 0.25f;
            if (titanAnimator != null && titanAnimator.isActiveAndEnabled && hasHumanoidAnimClips && HasAnimatorTrigger(titanAnimator, "Jump"))
                titanAnimator.SetTrigger("Jump");
            SpawnGroundDustBurst(transform.position, 5.8f, 14);
            return;
        }

        actionType = code;
        if (code == 1)
        {
            roarPeakTriggered = false;
            actionDuration = Mathf.Max(2.0f, roarDuration);
            actionTimer = actionDuration;
        }
        else if (code == 2)
        {
            actionDuration = 0.78f;
            actionTimer = actionDuration;
            SpawnGroundDustBurst(transform.position + transform.forward * 4.5f, 3.8f, 8);
        }
        else if (code == 3)
        {
            actionDuration = 0.58f;
            actionTimer = actionDuration;
            if (titanAnimator != null && titanAnimator.isActiveAndEnabled && hasHumanoidAnimClips)
            {
                titanAnimator.ResetTrigger("RightPunch");
                titanAnimator.SetTrigger("LeftPunch");
            }
        }
        else if (code == 4)
        {
            actionDuration = 0.58f;
            actionTimer = actionDuration;
            if (titanAnimator != null && titanAnimator.isActiveAndEnabled && hasHumanoidAnimClips)
            {
                titanAnimator.ResetTrigger("LeftPunch");
                titanAnimator.SetTrigger("RightPunch");
            }
        }
    }

    // -------------------------------------------------------------------------
    // Brand-New 3D VFX (NO Giant Yellow Spheres, NO Wrist Balls)
    // -------------------------------------------------------------------------

    void SpawnTransformVFX()
    {
        Vector3 basePos = transform.position;
        float terrainY = GetTerrainY(basePos);
        basePos.y = Mathf.Max(basePos.y, terrainY);
        float pMult = AOTGameRuntime.IsLowParticles ? 0.40f : 1.0f;

        // 1. Heavy rising white-grey steam plumes around Titan legs/body
        SpawnSteamColumn(basePos + Vector3.up * 1.5f, 4.2f, Mathf.Max(8, Mathf.RoundToInt(32 * pMult)), 13.5f, 2.4f);

        // 2. Golden-amber energy sparks bursting outward
        SpawnEnergySparks(basePos + Vector3.up * 6.5f, 3.6f, Mathf.Max(14, Mathf.RoundToInt(55 * pMult)), new Color(1.0f, 0.82f, 0.34f));

        // 3. Expanding 3D ground shockwave rings
        SpawnWaveRing(basePos + Vector3.up * 0.4f, Vector3.up, 2.2f, 26.0f, 0.72f, 1.1f, new Color(0.98f, 0.92f, 0.78f, 0.82f));
        SpawnWaveRing(basePos + Vector3.up * 1.4f, Vector3.up, 1.6f, 18.0f, 0.55f, 0.65f, new Color(1.0f, 0.80f, 0.30f, 0.90f));

        // 4. Warm high-intensity golden impact flash light
        if (activeTransformLight != null) Destroy(activeTransformLight.gameObject);
        GameObject lg = new GameObject("TitanTransformFlashLight");
        lg.transform.position = basePos + Vector3.up * 8.5f;
        activeTransformLight = lg.AddComponent<Light>();
        activeTransformLight.type = LightType.Point;
        activeTransformLight.color = new Color(1.0f, 0.86f, 0.46f);
        activeTransformLight.range = 52f;
        activeTransformLight.intensity = 16f;
        transformLightTimer = 1.15f;

        // 5. Multi-bolt golden sky-to-ground lightning strike (1 core + 2 flanking arcs)
        ClearLightningBolts();
        Shader boltShader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");

        GameObject boltGo = new GameObject("TitanTransformLightningBolt");
        activeLightningBolt = boltGo.AddComponent<LineRenderer>();
        activeLightningBolt.useWorldSpace = true;
        activeLightningBolt.positionCount = 16;
        activeLightningBolt.widthMultiplier = 1.85f;
        activeLightningBolt.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        activeLightningBolt.receiveShadows = false;
        Material coreMat = new Material(boltShader) { hideFlags = HideFlags.HideAndDontSave };
        coreMat.color = new Color(1.0f, 0.92f, 0.58f, 1.0f);
        activeLightningBolt.material = coreMat;
        for (int i = 0; i < 16; i++)
        {
            float t = i / 15f;
            float jitter = (i == 0 || i == 15) ? 0f : 2.2f;
            Vector3 p = basePos + Vector3.up * (t * 62f)
                + new Vector3(UnityEngine.Random.Range(-jitter, jitter), 0f, UnityEngine.Random.Range(-jitter, jitter));
            activeLightningBolt.SetPosition(i, p);
        }

        Vector3 right = transform.right;
        for (int b = 0; b < 2; b++)
        {
            float side = b == 0 ? -1f : 1f;
            GameObject branchGo = new GameObject("TitanTransformLightningBranch_" + b);
            LineRenderer branch = branchGo.AddComponent<LineRenderer>();
            branch.useWorldSpace = true;
            branch.positionCount = 10;
            branch.widthMultiplier = 0.65f;
            branch.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            branch.receiveShadows = false;
            Material branchMat = new Material(boltShader) { hideFlags = HideFlags.HideAndDontSave };
            branchMat.color = new Color(1.0f, 0.80f, 0.30f, 0.9f);
            branch.material = branchMat;
            Vector3 top = basePos + Vector3.up * 44f + right * (side * 4.5f);
            Vector3 bottom = basePos + Vector3.up * 0.5f + right * (side * 6.5f);
            for (int i = 0; i < 10; i++)
            {
                float t = i / 9f;
                float jitter = (i == 0 || i == 9) ? 0f : 1.6f;
                Vector3 p = Vector3.Lerp(bottom, top, t)
                    + new Vector3(UnityEngine.Random.Range(-jitter, jitter), 0f, UnityEngine.Random.Range(-jitter, jitter));
                branch.SetPosition(i, p);
            }
            activeBranchBolts.Add(branch);
        }
        lightningBoltTimer = 0.55f;
    }

    void SpawnRoarVFX()
    {
        float intensity = Mathf.Clamp(roarVfxIntensity, 0.3f, 2.5f);
        Vector3 headPos = titanHeadBone != null ? titanHeadBone.position : (transform.position + Vector3.up * 12.2f);
        Vector3 forward = transform.forward;
        Vector3 mouthPos = headPos + forward * 1.4f;

        // 1. 3 thin expanding 3D air-pressure soundwave rings projecting outward from mouth (ZERO sphere!)
        SpawnWaveRing(mouthPos, forward, 1.2f, 16.0f * intensity, 0.55f, 0.42f, new Color(0.98f, 0.88f, 0.68f, 0.65f));
        SpawnWaveRing(mouthPos + forward * 1.2f, forward, 1.6f, 24.0f * intensity, 0.75f, 0.36f, new Color(0.95f, 0.82f, 0.56f, 0.48f));
        SpawnWaveRing(transform.position + Vector3.up * 0.5f, Vector3.up, 2.2f, roarRadius * 0.9f, 0.68f, 0.65f, new Color(0.92f, 0.86f, 0.74f, 0.52f));

        // 2. Directed hot steam breath burst from mouth
        SpawnSteamCone(mouthPos, forward, Mathf.RoundToInt(22 * intensity), 14f * intensity);
    }

    void SpawnGroundDustBurst(Vector3 pos, float endRadius, int count)
    {
        pos.y = Mathf.Max(pos.y, GetTerrainY(pos)) + 0.3f;
        SpawnWaveRing(pos, Vector3.up, 1.5f, endRadius, 0.38f, 0.45f, new Color(0.84f, 0.78f, 0.66f, 0.55f));
        SpawnSteamColumn(pos, 2.2f, count, 3.5f, 0.9f);
    }

    void SpawnWaveRing(Vector3 center, Vector3 normal, float startR, float endR, float duration, float width, Color color)
    {
        GameObject go = new GameObject("TitanWaveRing");
        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.loop = true;
        lr.positionCount = 40;
        lr.widthMultiplier = width;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;

        Shader sh = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        Material mat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
        mat.color = color;
        lr.material = mat;

        activeWaveRings.Add(new ActiveWaveRing
        {
            Go = go,
            Line = lr,
            Mat = mat,
            Center = center,
            Normal = normal.normalized,
            StartRadius = startR,
            EndRadius = endR,
            Duration = Mathf.Max(0.15f, duration),
            Elapsed = 0f,
            BaseWidth = width,
            BaseColor = color
        });
    }

    void UpdateWaveRings(float dt)
    {
        for (int i = activeWaveRings.Count - 1; i >= 0; i--)
        {
            ActiveWaveRing w = activeWaveRings[i];
            if (w == null || w.Go == null)
            {
                activeWaveRings.RemoveAt(i);
                continue;
            }
            w.Elapsed += dt;
            float t = w.Elapsed / w.Duration;
            if (t >= 1f)
            {
                Destroy(w.Go);
                if (w.Mat != null) Destroy(w.Mat);
                activeWaveRings.RemoveAt(i);
                continue;
            }

            float eased = 1f - Mathf.Pow(1f - t, 2.2f);
            float r = Mathf.Lerp(w.StartRadius, w.EndRadius, eased);
            Vector3 up = Mathf.Abs(Vector3.Dot(w.Normal, Vector3.up)) > 0.95f ? Vector3.right : Vector3.up;
            Vector3 tangentA = Vector3.Cross(w.Normal, up).normalized;
            Vector3 tangentB = Vector3.Cross(w.Normal, tangentA).normalized;

            int segs = w.Line.positionCount;
            for (int s = 0; s < segs; s++)
            {
                float ang = (s / (float)segs) * Mathf.PI * 2f;
                w.Line.SetPosition(s, w.Center + (tangentA * Mathf.Cos(ang) + tangentB * Mathf.Sin(ang)) * r);
            }

            float alpha = w.BaseColor.a * (1f - t);
            w.Line.widthMultiplier = w.BaseWidth * Mathf.Lerp(1f, 0.2f, t);
            Color c = w.BaseColor;
            c.a = alpha;
            w.Mat.color = c;
        }
    }

    void ClearAllWaveRings()
    {
        for (int i = 0; i < activeWaveRings.Count; i++)
        {
            if (activeWaveRings[i]?.Go != null) Destroy(activeWaveRings[i].Go);
            if (activeWaveRings[i]?.Mat != null) Destroy(activeWaveRings[i].Mat);
        }
        activeWaveRings.Clear();
    }

    void SpawnSteamColumn(Vector3 pos, float radius, int count, float upSpeed, float life)
    {
        GameObject go = new GameObject("TitanSteamFX");
        go.transform.position = pos;
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.duration = life;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.7f, life * 1.35f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(upSpeed * 0.35f, upSpeed);
        main.startSize = new ParticleSystem.MinMaxCurve(2.2f, 5.4f);
        main.startColor = new Color(0.92f, 0.90f, 0.85f, 0.38f);
        main.gravityModifier = -0.18f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = radius;
        shape.rotation = new Vector3(-90f, 0f, 0f);

        var col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(0.96f, 0.94f, 0.88f), 0f), new GradientColorKey(new Color(0.78f, 0.76f, 0.72f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.38f, 0.2f), new GradientAlphaKey(0f, 1f) }
        );
        col.color = g;

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(1f, 1.55f)));

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(count, 4, 60)) });

        AssignSoftParticleMaterial(ps.GetComponent<ParticleSystemRenderer>());
        ps.Play();
    }

    void SpawnSteamCone(Vector3 pos, Vector3 forward, int count, float speed)
    {
        GameObject go = new GameObject("TitanRoarBreathFX");
        go.transform.position = pos;
        go.transform.rotation = Quaternion.LookRotation(forward);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.duration = 0.8f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.6f, speed);
        main.startSize = new ParticleSystem.MinMaxCurve(1.4f, 3.8f);
        main.startColor = new Color(0.96f, 0.92f, 0.84f, 0.34f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 22f;
        shape.radius = 0.8f;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(count, 6, 50)) });

        AssignSoftParticleMaterial(ps.GetComponent<ParticleSystemRenderer>());
        ps.Play();
    }

    void SpawnEnergySparks(Vector3 pos, float radius, int count, Color color)
    {
        GameObject go = new GameObject("TitanTransformSparksFX");
        go.transform.position = pos;
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.duration = 0.7f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.85f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(8f, 22f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.24f, 0.62f);
        main.startColor = color;
        main.gravityModifier = 0.45f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = radius;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(count, 10, 80)) });

        ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Stretch;
        psr.velocityScale = 0.08f;
        psr.lengthScale = 2.2f;
        AssignSoftParticleMaterial(psr);
        ps.Play();
    }

    void UpdateTransformLight(float dt)
    {
        if (activeTransformLight != null)
        {
            transformLightTimer -= dt;
            if (transformLightTimer <= 0f)
            {
                Destroy(activeTransformLight.gameObject);
                activeTransformLight = null;
            }
            else
            {
                float norm = Mathf.Clamp01(transformLightTimer / 1.15f);
                activeTransformLight.intensity = Mathf.Lerp(0f, 16f, norm * norm);
            }
        }

        if (activeLightningBolt != null || activeBranchBolts.Count > 0)
        {
            lightningBoltTimer -= dt;
            if (lightningBoltTimer <= 0f)
            {
                ClearLightningBolts();
            }
            else
            {
                float alpha = Mathf.Clamp01(lightningBoltTimer / 0.55f);
                float flicker = 0.72f + 0.28f * Mathf.Abs(Mathf.Sin(Time.time * 58f));
                if (activeLightningBolt != null)
                {
                    activeLightningBolt.widthMultiplier = Mathf.Lerp(0.10f, 1.85f, alpha) * flicker;
                    if (activeLightningBolt.material != null)
                        activeLightningBolt.material.color = new Color(1.0f, 0.90f, 0.52f, alpha * flicker);
                }
                for (int i = 0; i < activeBranchBolts.Count; i++)
                {
                    LineRenderer b = activeBranchBolts[i];
                    if (b == null) continue;
                    b.widthMultiplier = Mathf.Lerp(0.05f, 0.65f, alpha) * flicker;
                    if (b.material != null)
                        b.material.color = new Color(1.0f, 0.80f, 0.30f, alpha * 0.85f * flicker);
                }
            }
        }
    }

    void ClearLightningBolts()
    {
        if (activeLightningBolt != null)
        {
            if (activeLightningBolt.material != null) Destroy(activeLightningBolt.material);
            Destroy(activeLightningBolt.gameObject);
            activeLightningBolt = null;
        }
        for (int i = 0; i < activeBranchBolts.Count; i++)
        {
            LineRenderer b = activeBranchBolts[i];
            if (b != null)
            {
                if (b.material != null) Destroy(b.material);
                Destroy(b.gameObject);
            }
        }
        activeBranchBolts.Clear();
    }

    void AssignSoftParticleMaterial(ParticleSystemRenderer psr)
    {
        if (psr == null) return;
        if (softParticleTex == null) softParticleTex = CreateSoftCircleTexture(64);
        // Sprites/Default guarantees clean per-pixel alpha transparency in URP (never renders opaque gray squares).
        Shader sh = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        Material mat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
        mat.mainTexture = softParticleTex;
        mat.color = Color.white;
        psr.material = mat;
    }

    // -------------------------------------------------------------------------
    // Anatomical Crystalline Hardening (NO Wrist Spheres!)
    // -------------------------------------------------------------------------

    void BuildHardeningFistCrystals()
    {
        if (crystalShardMesh == null) crystalShardMesh = CreateCrystalShardMesh();
        if (crystalAlbedoTex == null) crystalAlbedoTex = CreateCrystalFacetTexture(64);

        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        hardeningCrystalMat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        if (hardeningCrystalMat.HasProperty("_BaseMap")) hardeningCrystalMat.SetTexture("_BaseMap", crystalAlbedoTex);
        if (hardeningCrystalMat.HasProperty("_BaseColor")) hardeningCrystalMat.SetColor("_BaseColor", new Color(0.32f, 0.86f, 1.0f, 0.88f));
        if (hardeningCrystalMat.HasProperty("_Smoothness")) hardeningCrystalMat.SetFloat("_Smoothness", 0.94f);
        if (hardeningCrystalMat.HasProperty("_Metallic")) hardeningCrystalMat.SetFloat("_Metallic", 0.25f);
        if (hardeningCrystalMat.HasProperty("_EmissionColor"))
        {
            hardeningCrystalMat.EnableKeyword("_EMISSION");
            hardeningCrystalMat.SetColor("_EmissionColor", new Color(0.18f, 0.95f, 1.65f));
        }

        MountCrystalPlatingOnHand(titanHandL, leftFingerBones, ref hardeningVaporL);
        MountCrystalPlatingOnHand(titanHandR, rightFingerBones, ref hardeningVaporR);
    }

    void MountCrystalPlatingOnHand(Transform handBone, List<Transform> fingers, ref ParticleSystem vaporPs)
    {
        if (handBone == null) return;

        // Dorsal knuckle crystal ridge closely hugging the hand anatomy (sized in world meters)
        for (int i = 0; i < 4; i++)
        {
            float spread = (i - 1.5f) * 0.22f;
            AttachCrystalShard(handBone, new Vector3(spread, 0.22f, 0.10f), new Vector3(12f, (i - 1.5f) * 14f, 0f), new Vector3(0.24f, 0.42f, 0.18f));
        }

        // Direct finger-bone crystal plates that close with the fist during punches
        for (int i = 0; i < fingers.Count; i++)
        {
            Transform f = fingers[i];
            if (f == null) continue;
            string nl = f.name.ToLowerInvariant();
            if (nl.Contains(".004") || nl.Contains("nub") || nl.Contains("finger22") || nl.Contains("finger32") || nl.Contains("finger42")) continue;
            AttachCrystalShard(f, new Vector3(0f, 0.08f, 0.04f), new Vector3(0f, i * 25f, 0f), new Vector3(0.14f, 0.24f, 0.12f));
        }

        // No floating blue particles around the hand — only ice/crystal plating directly on knuckles & fingers.
        vaporPs = null;
    }

    void AttachCrystalShard(Transform parent, Vector3 worldMeterPosOffset, Vector3 localEuler, Vector3 worldMeterScale)
    {
        GameObject shard = new GameObject("HardeningCrystalShard");
        shard.transform.SetParent(parent, false);

        // Compensate for huge root/model scale on AoTWA FBXs (~80-100x) so crystals stay tightly fitted to the fist!
        Vector3 ps = parent.lossyScale;
        float invX = 1f / Mathf.Max(0.0001f, Mathf.Abs(ps.x));
        float invY = 1f / Mathf.Max(0.0001f, Mathf.Abs(ps.y));
        float invZ = 1f / Mathf.Max(0.0001f, Mathf.Abs(ps.z));

        shard.transform.localPosition = new Vector3(
            worldMeterPosOffset.x * invX,
            worldMeterPosOffset.y * invY,
            worldMeterPosOffset.z * invZ
        );
        shard.transform.localEulerAngles = localEuler;
        shard.transform.localScale = new Vector3(
            worldMeterScale.x * invX,
            worldMeterScale.y * invY,
            worldMeterScale.z * invZ
        );

        MeshFilter mf = shard.AddComponent<MeshFilter>();
        mf.sharedMesh = crystalShardMesh;
        MeshRenderer mr = shard.AddComponent<MeshRenderer>();
        mr.sharedMaterial = hardeningCrystalMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        shard.SetActive(false);
        hardeningCrystalObjects.Add(shard);
    }

    void UpdateHardeningVisual(bool active, float dt)
    {
        float target = active ? 1f : 0f;
        hardeningFadeAlpha = Mathf.MoveTowards(hardeningFadeAlpha, target, dt * 4.0f);
        bool show = hardeningFadeAlpha > 0.02f;

        if (hardeningCrystalMat != null)
        {
            if (hardeningCrystalMat.HasProperty("_EmissionColor"))
                hardeningCrystalMat.SetColor("_EmissionColor", new Color(0.18f, 0.95f, 1.65f) * hardeningFadeAlpha);
        }

        for (int i = 0; i < hardeningCrystalObjects.Count; i++)
        {
            GameObject obj = hardeningCrystalObjects[i];
            if (obj != null && obj.activeSelf != show)
                obj.SetActive(show);
        }

    }

    // -------------------------------------------------------------------------
    // Cinematic Revert Sequence: Titan kneels -> Human ejects from nape -> Titan fades away
    // -------------------------------------------------------------------------

    void BeginRevertSequence()
    {
        isReverting = true;
        revertElapsed = 0f;
        humanEjectedDuringRevert = false;

        revertingTitanRoot = titanVisualInstance;
        revertingTitanRoot.transform.SetParent(null, true);
        titanVisualInstance = null;

        revertingStartPos = revertingTitanRoot.transform.position;
        revertingStartScale = revertingTitanRoot.transform.localScale;

        // Fully disable Animator so it never overwrites our procedural kneel pose!
        Animator revAnim = revertingTitanRoot.GetComponentInChildren<Animator>(true);
        if (revAnim != null) revAnim.enabled = false;

        revertingHips = titanHipsBone;
        revertingSpine = titanSpineBone;
        revertingHead = titanHeadBone;
        revertingNeck = titanNeckBone;
        revertingThighL = titanThighL;
        revertingThighR = titanThighR;
        revertingShinL = titanShinL;
        revertingShinR = titanShinR;
        revertingUpperArmL = titanUpperArmL;
        revertingUpperArmR = titanUpperArmR;
        revertingForearmL = titanForearmL;
        revertingForearmR = titanForearmR;

        revertingRestRot.Clear();
        CacheRevertBoneRest(revertingHips);
        CacheRevertBoneRest(revertingSpine);
        CacheRevertBoneRest(revertingHead);
        CacheRevertBoneRest(revertingThighL);
        CacheRevertBoneRest(revertingThighR);
        CacheRevertBoneRest(revertingShinL);
        CacheRevertBoneRest(revertingShinR);
        CacheRevertBoneRest(revertingUpperArmL);
        CacheRevertBoneRest(revertingUpperArmR);
        CacheRevertBoneRest(revertingForearmL);
        CacheRevertBoneRest(revertingForearmR);
        revertingHipsStartLocalPos = revertingHips != null ? revertingHips.localPosition : Vector3.zero;

        // NEVER swap or mutate the Titan's materials/shaders on revert!
        // Keeping the exact original URP/Lit materials guarantees the Titan NEVER turns black.
        revertingRenderers.Clear();
        revertingFadeMaterials.Clear();
        revertingRenderers.AddRange(revertingTitanRoot.GetComponentsInChildren<Renderer>(true));

        // Restore human CharacterController right away so ejected player lands cleanly
        if (charController != null && humanStateSaved)
        {
            charController.height = savedCcHeight;
            charController.radius = savedCcRadius;
            charController.center = savedCcCenter;
            charController.stepOffset = savedCcStepOffset;
            humanStateSaved = false;
        }

        SpawnSteamColumn(revertingStartPos + Vector3.up * 2.2f, 3.2f, 18, 8.5f, 1.8f);
    }

    void CacheRevertBoneRest(Transform bone)
    {
        if (bone != null && !revertingRestRot.ContainsKey(bone))
            revertingRestRot[bone] = bone.localRotation;
    }

    void SetRevertBone(Transform bone, Quaternion delta, float weight)
    {
        if (bone == null || !revertingRestRot.TryGetValue(bone, out Quaternion rest)) return;
        bone.localRotation = Quaternion.Slerp(rest, rest * delta, Mathf.Clamp01(weight));
    }

    void RotateRevertBoneWorld(Transform bone, Vector3 pitchAxis, float pitchDeg, Vector3 rollAxis = default, float rollDeg = 0f)
    {
        if (bone == null || !revertingRestRot.TryGetValue(bone, out Quaternion rest)) return;
        bone.localRotation = rest;
        if (Mathf.Abs(rollDeg) > 0.01f && rollAxis.sqrMagnitude > 0.001f)
            bone.rotation = Quaternion.AngleAxis(rollDeg, rollAxis) * bone.rotation;
        if (Mathf.Abs(pitchDeg) > 0.01f && pitchAxis.sqrMagnitude > 0.001f)
            bone.rotation = Quaternion.AngleAxis(pitchDeg, pitchAxis) * bone.rotation;
    }

    static void MakeMaterialTransparentFade(Material mat)
    {
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
        if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
    }

    void UpdateRevertSequence(float dt)
    {
        if (!isReverting || revertingTitanRoot == null) return;
        revertElapsed += dt;
        const float totalDur = 2.40f;
        float t = Mathf.Clamp01(revertElapsed / totalDur);

        // 1. Symmetrical grounded kneel over 0.00s..0.90s using world-space character axes
        //    so Bip001 (AoTWA Attack Titan) kneels cleanly without twisting on local bone axes.
        float kneel = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(revertElapsed / 0.90f));
        Vector3 rRight = revertingTitanRoot.transform.right;
        Vector3 rFwd = revertingTitanRoot.transform.forward;
        RotateRevertBoneWorld(revertingSpine, rRight, 24f * kneel);
        RotateRevertBoneWorld(revertingHead, rRight, 16f * kneel);
        RotateRevertBoneWorld(revertingThighL, rRight, -44f * kneel);
        RotateRevertBoneWorld(revertingShinL, rRight, 84f * kneel);
        RotateRevertBoneWorld(revertingThighR, rRight, -44f * kneel);
        RotateRevertBoneWorld(revertingShinR, rRight, 84f * kneel);
        RotateRevertBoneWorld(revertingUpperArmL, rRight, 18f * kneel, rFwd, 8f * kneel);
        RotateRevertBoneWorld(revertingUpperArmR, rRight, 18f * kneel, rFwd, -8f * kneel);
        RotateRevertBoneWorld(revertingForearmL, rRight, -24f * kneel);
        RotateRevertBoneWorld(revertingForearmR, rRight, -24f * kneel);

        // Physically lower the Titan root/hips so knees truly touch down on the ground
        float kneelDrop = kneel * 3.8f;
        float fadeDrop = revertElapsed > 0.95f ? Mathf.Clamp01((revertElapsed - 0.95f) / 1.45f) * 1.4f : 0f;
        revertingTitanRoot.transform.position = revertingStartPos + Vector3.down * (kneelDrop + fadeDrop);

        // 2. At 0.85s, human emerges directly from the Titan's actual nape & launches UPWARD
        if (!humanEjectedDuringRevert && revertElapsed >= 0.85f)
        {
            humanEjectedDuringRevert = true;
            Vector3 napePos;
            if (revertingNeck != null)
                napePos = revertingNeck.position - revertingTitanRoot.transform.forward * 1.15f + Vector3.up * 0.5f;
            else if (revertingHead != null)
                napePos = revertingHead.position - revertingTitanRoot.transform.forward * 1.3f - Vector3.up * 0.4f;
            else
                napePos = revertingTitanRoot.transform.TransformPoint(revertingNapeOffset);

            if (charController != null)
            {
                bool ccWas = charController.enabled;
                if (ccWas) charController.enabled = false;
                transform.position = napePos;
                if (ccWas) charController.enabled = true;
            }
            else
            {
                transform.position = napePos;
            }

            if (player != null)
                player.SetVerticalVelocity(22.0f);

            for (int i = 0; i < hiddenHumanRenderers.Count; i++)
            {
                if (hiddenHumanRenderers[i] != null)
                    hiddenHumanRenderers[i].enabled = true;
            }
            hiddenHumanRenderers.Clear();

            bool canReenableControl = !AOTMultiplayer.IsConnected || (netPlayer != null && netPlayer.IsOwner);
            if (canReenableControl)
            {
                if (odm != null) odm.enabled = odmWasEnabled;
                if (combat != null) combat.enabled = combatWasEnabled;
            }

            ejectLiftTimer = 0.48f;
            SpawnSteamColumn(napePos, 1.6f, 16, 6.5f, 1.3f);
        }

        // 3. Smoothly sink & dissolve into dense white steam (NO material swap — keeps exact normal skin color!)
        if (revertElapsed > 0.95f)
        {
            float fadeProgress = Mathf.Clamp01((revertElapsed - 0.95f) / 1.45f);
            float shrink = Mathf.Lerp(1.0f, 0.35f, Mathf.SmoothStep(0f, 1f, fadeProgress));
            revertingTitanRoot.transform.localScale = revertingStartScale * shrink;
            if (fadeProgress > 0.08f && fadeProgress < 0.14f)
                SpawnSteamColumn(revertingTitanRoot.transform.position + Vector3.up * 2.5f, 3.8f, 18, 9.0f, 1.9f);
            if (fadeProgress > 0.92f)
            {
                for (int i = 0; i < revertingRenderers.Count; i++)
                    if (revertingRenderers[i] != null) revertingRenderers[i].enabled = false;
            }
        }

        // 4. Smoothly glide camera from close/medium revert view back to human view
        if (cameraSaved && player != null && player.cameraPivot != null)
        {
            Vector3 revertPivot = new Vector3(0f, 8.8f, 0f);
            Vector3 revertCam = new Vector3(0f, 1.4f, -17.5f);
            if (revertElapsed <= 0.95f)
            {
                float settleT = Mathf.SmoothStep(0f, 1f, revertElapsed / 0.95f);
                Vector3 titanPivot = new Vector3(0f, titanCameraOffset.y, 0f);
                Vector3 titanCam = new Vector3(0f, 2.0f, titanCameraOffset.z);
                player.cameraPivot.localPosition = Vector3.Lerp(titanPivot, revertPivot, settleT);
                if (savedCamTransform != null)
                    savedCamTransform.localPosition = Vector3.Lerp(titanCam, revertCam, settleT);
            }
            else
            {
                float camT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((revertElapsed - 0.95f) / 1.45f));
                player.cameraPivot.localPosition = Vector3.Lerp(revertPivot, savedPivotLocalPos, camT);
                if (savedCamTransform != null)
                    savedCamTransform.localPosition = Vector3.Lerp(revertCam, savedCamLocalPos, camT);
            }
        }

        // 5. Final cleanup
        if (t >= 1f)
        {
            if (cameraSaved && player != null && player.cameraPivot != null)
            {
                player.cameraPivot.localPosition = savedPivotLocalPos;
                if (savedCamTransform != null)
                    savedCamTransform.localPosition = savedCamLocalPos;
                cameraSaved = false;
            }
            for (int i = 0; i < revertingFadeMaterials.Count; i++)
                if (revertingFadeMaterials[i] != null) Destroy(revertingFadeMaterials[i]);
            revertingFadeMaterials.Clear();
            revertingRestRot.Clear();

            Destroy(revertingTitanRoot);
            revertingTitanRoot = null;
            revertingRenderers.Clear();
            isReverting = false;
            DestroyTitanVisual();
        }
    }

    static Mesh CreateCrystalShardMesh()
    {
        Mesh m = new Mesh { name = "AOT_CrystalShard" };
        Vector3[] verts =
        {
            new Vector3(0f, 1.0f, 0f),     // tip
            new Vector3(0.45f, 0.1f, 0f),
            new Vector3(0.15f, 0.1f, 0.42f),
            new Vector3(-0.38f, 0.1f, 0.28f),
            new Vector3(-0.38f, 0.1f, -0.28f),
            new Vector3(0.15f, 0.1f, -0.42f),
            new Vector3(0f, -0.55f, 0f)    // base
        };
        int[] tris =
        {
            0,1,2, 0,2,3, 0,3,4, 0,4,5, 0,5,1,
            6,2,1, 6,3,2, 6,4,3, 6,5,4, 6,1,5
        };
        m.vertices = verts;
        m.triangles = tris;
        m.RecalculateNormals();
        return m;
    }

    static Texture2D CreateSoftCircleTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(half, half)) / half;
                float a = Mathf.Clamp01(1f - d);
                a = a * a;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        return tex;
    }

    static Texture2D CreateCrystalFacetTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float n = Mathf.PerlinNoise(x * 0.18f, y * 0.18f);
                float ridge = Mathf.Abs(Mathf.Sin((x + y * 0.6f) * 0.35f));
                float v = Mathf.Clamp01(0.55f + n * 0.3f + ridge * 0.2f);
                tex.SetPixel(x, y, new Color(v * 0.55f, v * 0.92f, v, 1f));
            }
        }
        tex.Apply();
        return tex;
    }

    static float GetTerrainY(Vector3 pos)
    {
        Terrain t = Terrain.activeTerrain;
        if (t != null && t.terrainData != null)
            return t.SampleHeight(pos) + t.transform.position.y;
        return pos.y;
    }

    // -------------------------------------------------------------------------
    // Cooldown Helpers
    // -------------------------------------------------------------------------

    void TickCooldowns(float dt)
    {
        if (punchCooldownTimer > 0f)
            punchCooldownTimer = Mathf.Max(0f, punchCooldownTimer - dt);

        for (int i = 0; i < DefaultTitanSkills.Length; i++)
        {
            AOTTitanSkillId id = DefaultTitanSkills[i].Id;
            if (cooldowns.TryGetValue(id, out float rem) && rem > 0f)
                cooldowns[id] = Mathf.Max(0f, rem - dt);
        }
    }

    public float GetCooldownRemaining(AOTTitanSkillId id)
    {
        return cooldowns.TryGetValue(id, out float rem) ? rem : 0f;
    }

    void StartCooldown(AOTTitanSkillId id)
    {
        for (int i = 0; i < DefaultTitanSkills.Length; i++)
        {
            if (DefaultTitanSkills[i].Id == id)
            {
                cooldowns[id] = DefaultTitanSkills[i].CooldownSeconds;
                return;
            }
        }
    }

    void ShowFeedback(string msg)
    {
        feedbackText = msg;
        feedbackUntil = Time.unscaledTime + 2.0f;
    }

    // -------------------------------------------------------------------------
    // Yeager HUD: Transform Slot (Human) + Titan Active Skill Category (Titan)
    // -------------------------------------------------------------------------

    void OnGUI()
    {
        if (!IsYeagerPlayer || AOTGameRuntime.IsMenuOpen || !AOTProgression.MissionActive || player == null || player.isDead)
            return;
        if (AOTMultiplayer.IsConnected && netPlayer != null && !netPlayer.IsOwner)
            return;

        // White side-edge flash on each roar damage pulse (never full-screen overlay)
        if (roarEdgeFlashAlpha > 0.01f && whiteEdgeTex != null)
        {
            Color prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, roarEdgeFlashAlpha);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), whiteEdgeTex);
            GUI.color = prev;
        }

        float scale = Mathf.Clamp(Mathf.Min(Screen.width / 1600f, Screen.height / 900f), 0.55f, 1.25f);
        EnsureStyles(scale);

        if (!IsTitanForm)
            DrawYeagerTransformSlot(scale);
        else
            DrawTitanActiveSkillCategory(scale);

        if (Time.unscaledTime < feedbackUntil && !string.IsNullOrEmpty(feedbackText))
        {
            float w = Mathf.Min(420f * scale, Screen.width * 0.7f);
            Rect r = new Rect((Screen.width - w) * 0.5f, Screen.height - 260f * scale, w, 28f * scale);
            GUI.DrawTexture(r, darkTex);
            GUI.Label(r, feedbackText, feedbackStyle);
        }
    }

    void DrawYeagerTransformSlot(float scale)
    {
        float slotSize = 58f * scale;
        float gap = 8f * scale;
        float normalTotalW = AOTSkillSystem.ActiveSlotCount * slotSize + (AOTSkillSystem.ActiveSlotCount - 1) * gap;
        float normalStartX = Screen.width - normalTotalW - 22f * scale;
        float normalStartY = Screen.height - slotSize - 22f * scale;

        Rect r = new Rect(normalStartX - slotSize - gap * 1.6f, normalStartY - 12f * scale, slotSize, slotSize);
        bool ready = ShifterPercent >= 99.9f;

        GUI.DrawTexture(r, ready ? activeTex : darkTex);
        DrawBorder(r, ready ? new Color(0.32f, 0.96f, 0.58f, 0.98f) : new Color(0.42f, 0.50f, 0.45f, 0.65f), Mathf.Max(1.5f, 2f * scale));

        GUI.Label(new Rect(r.x + 4f * scale, r.y + 2f * scale, 22f * scale, 16f * scale), TransformHotkey.ToString(), slotNumStyle);
        GUI.Label(new Rect(r.x + 3f * scale, r.y + 14f * scale, r.width - 6f * scale, r.height - 20f * scale),
            ready ? "TITAN\nDÖNÜŞ" : $"{Mathf.FloorToInt(ShifterPercent)}%", slotLabelStyle);
    }

    void DrawTitanActiveSkillCategory(float scale)
    {
        float slotSize = 62f * scale;
        float gap = 10f * scale;
        int count = DefaultTitanSkills.Length;
        float totalW = count * slotSize + (count - 1) * gap;
        float startX = Screen.width - totalW - 22f * scale;
        float startY = Screen.height - slotSize - 22f * scale;

        Rect header = new Rect(startX, startY - 26f * scale, totalW, 22f * scale);
        GUI.DrawTexture(header, darkTex);
        GUI.Label(header, "TITAN  •  SOL TIK: YUMRUK  •  SPACE: ZIPLA", gaugeLabelStyle);

        for (int i = 0; i < count; i++)
        {
            AOTTitanSkillDef def = DefaultTitanSkills[i];
            Rect r = new Rect(startX + i * (slotSize + gap), startY, slotSize, slotSize);
            float cd = GetCooldownRemaining(def.Id);
            bool active = def.Id == AOTTitanSkillId.Hardening && IsHardeningActive;

            GUI.DrawTexture(r, active ? activeTex : darkTex);
            DrawBorder(r, active ? new Color(0.42f, 0.90f, 1.0f, 1f) : def.AccentColor, Mathf.Max(1.5f, 1.8f * scale));

            GUI.Label(new Rect(r.x + 4f * scale, r.y + 2f * scale, 20f * scale, 16f * scale), (i + 1).ToString(), slotNumStyle);
            GUI.Label(new Rect(r.x + 3f * scale, r.y + 13f * scale, r.width - 6f * scale, r.height - 18f * scale), def.ShortLabel, slotLabelStyle);

            if (cd > 0.01f)
            {
                float maxCd = Mathf.Max(1f, def.CooldownSeconds);
                float fillH = r.height * Mathf.Clamp01(cd / maxCd);
                GUI.DrawTexture(new Rect(r.x, r.yMax - fillH, r.width, fillH), cooldownTex);
                GUI.Label(r, Mathf.CeilToInt(cd) + "s", slotCdStyle);
            }
            else if (active)
            {
                GUI.Label(new Rect(r.x, r.yMax - 18f * scale, r.width, 16f * scale),
                    "AÇIK", slotNumStyle);
            }
        }
    }

    void DrawBorder(Rect r, Color c, float t)
    {
        Color prev = GUI.color;
        GUI.color = c;
        GUI.DrawTexture(new Rect(r.x, r.y, r.width, t), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(r.x, r.yMax - t, r.width, t), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(r.x, r.y, t, r.height), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(r.xMax - t, r.y, t, r.height), Texture2D.whiteTexture);
        GUI.color = prev;
    }

    void BuildTextures()
    {
        darkTex = MakeTex(new Color(0.05f, 0.06f, 0.08f, 0.88f));
        activeTex = MakeTex(new Color(0.14f, 0.30f, 0.22f, 0.94f));
        cooldownTex = MakeTex(new Color(0.0f, 0.0f, 0.0f, 0.65f));
        whiteEdgeTex = CreateSideEdgeFlashTexture(128);
    }

    static Texture2D CreateSideEdgeFlashTexture(int width)
    {
        var t = new Texture2D(width, 4, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
        for (int x = 0; x < width; x++)
        {
            float u = x / (float)(width - 1);
            // White ONLY on far left (0..0.18) and far right (0.82..1.0); completely transparent in center!
            float left = Mathf.Clamp01(1f - u / 0.18f);
            float right = Mathf.Clamp01((u - 0.82f) / 0.18f);
            float a = Mathf.Max(left * left, right * right) * 0.85f;
            Color c = new Color(1f, 1f, 1f, a);
            for (int y = 0; y < 4; y++) t.SetPixel(x, y, c);
        }
        t.Apply();
        return t;
    }

    static Texture2D MakeTex(Color c)
    {
        var t = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        t.SetPixel(0, 0, c);
        t.Apply();
        return t;
    }

    void EnsureStyles(float scale)
    {
        if (slotNumStyle != null)
        {
            slotNumStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(11f * scale));
            slotLabelStyle.fontSize = Mathf.Max(8, Mathf.RoundToInt(10f * scale));
            slotCdStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(16f * scale));
            feedbackStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(13f * scale));
            gaugeLabelStyle.fontSize = Mathf.Max(8, Mathf.RoundToInt(10f * scale));
            return;
        }
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        slotNumStyle = new GUIStyle(GUI.skin.label) { font = font, fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperLeft, normal = { textColor = new Color(0.95f, 0.88f, 0.55f) } };
        slotLabelStyle = new GUIStyle(GUI.skin.label) { font = font, fontSize = 10, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = true, normal = { textColor = Color.white } };
        slotCdStyle = new GUIStyle(GUI.skin.label) { font = font, fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
        feedbackStyle = new GUIStyle(GUI.skin.label) { font = font, fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.82f, 1.0f, 0.88f) } };
        gaugeLabelStyle = new GUIStyle(GUI.skin.label) { font = font, fontSize = 10, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.45f, 0.96f, 0.65f) } };
    }
}
