using UnityEngine;

[DefaultExecutionOrder(30)]
[RequireComponent(typeof(CharacterController))]
public class TitanPlayerController : MonoBehaviour
{
    public static readonly System.Collections.Generic.List<TitanPlayerController> ActivePlayers = new System.Collections.Generic.List<TitanPlayerController>();

    [Header("References")]
    public Transform cameraPivot;
    public Animator animator;
    public TitanODMController odmController;
    public TitanCombat titanCombat;

    void OnEnable()
    {
        if (!ActivePlayers.Contains(this))
            ActivePlayers.Add(this);
    }

    void OnDisable()
    {
        ActivePlayers.Remove(this);
    }

    [Header("Movement")]
    public float moveSpeed = 7f;
    public float mouseSensitivity = 2f;
    public float gravity = -20f;
    public float jumpHeight = 1.5f;

    [Header("Sword Attack")]
    [Range(0.1f, 0.95f)]
    public float damageMoment = 0.5f;
    [Range(0.05f, 0.45f)] public float damageWindowHalfWidth = 0.25f;
    public float attackFailsafeTime = 5f;
    [Min(0.1f)] public float chargeDamageMaxTime = 2f;
    [Min(1f)] public float chargeMaxDamageMultiplier = 2f;
    [Min(0.5f)] public float chargeCancelTime = 6f;
    [Min(0.02f)] public float chargeEnterTransition = 0.16f;
    [Range(0f, 0.45f)] public float chargeHoldNormalizedTime = 0.28f;
    [Min(0.02f)] public float chargeCancelTransition = 0.18f;

    [Header("Manual Blade Reload")]
    [Min(0.1f)] public float manualReloadDuration = 2.58f;

    [Header("ODM Flight Pose")]
    [Tooltip("False = Blender ODMFlightLeft/Straight/Right Animator kliplerini kullanır. True = eski prosedürel kemik eğimini kullanır.")]
    public bool useProceduralFlightPose = false;
    [Tooltip("Blender uçuş kliplerinin ekrandaki dikey hizası (HUD üstünde doğru yükseklik için Play modunda ince ayarlanabilir).")]
    public float flightModelVerticalOffset = 1.35f;
    [Min(0.05f)] public float flightPoseTransitionDuration = 0.35f;
    [Min(0.01f)] public float flightLateralResponse = 0.14f;
    [Range(0f, 0.35f)] public float flightBankAmount = 0.18f;
    [Range(-1f, 1f)] public float flightTorsoLean = -0.42f;
    [Range(-1f, 1f)] public float flightLegTrail = 0.35f;
    [Min(0f)] public float flightForwardLeanDegrees = 8f;
    [Min(0.01f)] public float flightCameraTransition = 0.22f;
    [Range(0f, 1.2f)] public float flightCameraSideOffset = 0.85f;

    [Header("Controlled Fall & Freefall")]
    [Min(4f)] public float controlledFallMaxSpeed = 16.5f;
    [Min(2f)] public float freefallEnterHeight = 6.5f;
    [Min(1f)] public float freefallExitHeight = 4.0f;
    public float freefallEnterSpeed = -2.2f;
    [Range(0f, 95f)] public float freefallPitchDegrees = 50f;
    [Min(0f)] public float freefallEnterDelay = 0.35f;
    [Range(0f, 85f)] public float freefallEnterLookDownDegrees = 30f;
    [Range(0f, 85f)] public float freefallExitLookDownDegrees = 20f;
    [Range(1f, 1.6f)] public float freefallDiveFallSpeedMultiplier = 1.22f;
    [Range(0f, 15f)] public float freefallDiveFovBoost = 6f;
    private float freefallConditionTimer;
    private Camera cachedDiveCamera;
    private float baseCameraFov;
    private bool baseFovCaptured;

    public float CurrentVerticalVelocity => verticalVelocity;
    public void SetVerticalVelocity(float value) { verticalVelocity = value; }
    public bool IsFreefallingVisual => freefallPoseWeight > 0.25f;
    public bool IsGrabbed { get; private set; }

    public void SetGrabbedState(bool grabbed)
    {
        IsGrabbed = grabbed;
        if (grabbed)
        {
            verticalVelocity = 0f;
            isAttacking = false;
            isChargingAttack = false;
            if (odmController != null) odmController.StopAllODM();
            if (animator != null) animator.SetFloat(SpeedHash, 0f);
        }
    }

    public void ApplyExternalThrowImpulse(Vector3 velocity)
    {
        verticalVelocity = velocity.y;
        if (odmController != null)
            odmController.ApplyExternalVelocity(new Vector3(velocity.x, 0f, velocity.z));
    }

    private const float CameraZoomSpeed = 4.2f;
    private const float CameraMinDistance = 3.3f;
    private const float CameraMaxDistance = 4.9f;
    private const float CameraZoomDamping = 6.5f;

    [Header("Health")]
    public int maxHealth = 100;
    public int currentHealth = 100;
    public bool isDead = false;

    private CharacterController controller;
    private float verticalVelocity;
    private float cameraPitch;

    private bool isAttacking;
    private bool isChargingAttack;
    private float attackChargeStartTime;
    private float chargePoseWeight;
    private bool chargePoseCached;
    private float cachedChargeNormalizedTime = -1f;
    private Transform[] chargeUpperBones;
    private float[] chargeBoneWeights;
    private Quaternion[] cachedChargeRotations;
    private Quaternion[] sampledAttackRotations;
    private Quaternion[,] cachedSwordAttackFrames;
    private const int SwordAttackSampleCount = 24;
    private float cachedSwordAttackDuration = 0.85f;
    private float attackNormalizedTime;
    private float attackStartNormalizedTime;
    private bool damageApplied;
    private bool swingSoundPlayed;
    private float attackStartTime;
    private float attackUnlockTime;
    private float attackDuration;
    private bool isReloading;
    private float manualReloadFinishTime;
    private float currentManualReloadDuration = 2.58f;
    private bool networkManualReloading;
    private float networkManualReloadProgress;
    private bool reloadBonesInitialized;
    private Transform reloadLeftUpperArm;
    private Transform reloadLeftForearm;
    private Transform reloadLeftHand;
    private Transform reloadRightUpperArm;
    private Transform reloadRightForearm;
    private Transform reloadRightHand;
    private Transform reloadPelvis;
    private Transform reloadLeftScabbard;
    private Transform reloadRightScabbard;
    private Transform reloadLeftScabbardAnchor;
    private Transform reloadRightScabbardAnchor;
    private Transform reloadLeftHiltBone;
    private Transform reloadRightHiltBone;
    private Transform reloadLeftBladeBone;
    private Transform reloadRightBladeBone;
    private Vector3 reloadLeftBladeBaseLocalPos;
    private Vector3 reloadLeftBladeBaseLocalScale = Vector3.one;
    private Vector3 reloadRightBladeBaseLocalPos;
    private Vector3 reloadRightBladeBaseLocalScale = Vector3.one;
    private bool reloadBladeVisualModified;
    private AudioSource reloadAudioSource;
    private AudioClip stationReloadClip;
    private AudioSource manualBladeReloadAudioSource;
    private AudioClip manualBladeReloadClip;
    private bool isStationReloading;
    private float stationReloadFinishTime;
    private string combatNotice;
    private float combatNoticeExpiresAt;
    private readonly RaycastHit[] groundProbeHits = new RaycastHit[8];

    private bool isDowned;
    private bool isReviving;
    private bool visualBaseCaptured;
    private Vector3 visualBaseLocalPosition;
    private Quaternion visualBaseLocalRotation = Quaternion.identity;
    private float spinTimer;
    private float spinDuration = 0.36f;
    private int spinDirection = 1;
    private bool hasSpinPivot;
    private Vector3 spinPivotInParent;
    private static readonly int IsSideFlippingHash = Animator.StringToHash("IsSideFlipping");
    private static readonly int IsSlidingHash = Animator.StringToHash("IsSliding");
    private bool hasIsSlidingParam;
    private float sideFlipTimer;
    private float downedPoseBlend;
    private float revivePoseBlend;
    private float hookFacingYawOffset;
    private bool isGroundSliding;
    private bool networkGroundSliding;
    private float slideVisualLiftBlend;
    [SerializeField] private float slideVisualVerticalOffset = 0.48f;
    private const float GroundSlideEnterSpeed = 2.2f;
    private const float GroundSlideExitSpeed = 1.6f;

    public bool IsDowned => isDowned;
    public bool IsReviving => isReviving;
    public bool IsGroundSliding => networkRemoteVisualOnly ? networkGroundSliding : isGroundSliding;
    public bool IsReloading => isReloading || isStationReloading;
    public bool IsManualReloading => isReloading;
    public bool IsAttackingVisual => isAttacking && !isChargingAttack;
    public bool IsChargingAttackVisual => isChargingAttack;
    public float AttackNormalizedTimeVisual => Mathf.Clamp01(attackNormalizedTime);
    private bool networkAttacking;
    private bool networkChargingAttack;
    private float networkAttackNormalizedTime;
    private float networkAttackDuration = 0.85f;

    public void SetNetworkAttackState(bool attacking, bool charging, float normalizedTime)
    {
        bool wasAttacking = networkAttacking;
        networkAttacking = attacking;
        networkChargingAttack = charging;
        float clamped = Mathf.Clamp01(normalizedTime);
        if (attacking && !wasAttacking)
        {
            // Fresh swing started: snap cleanly to synced start progress.
            networkAttackNormalizedTime = clamped;
            float speedMul = AOTSkillSystem.GetAttackSpeedDurationMultiplier();
            networkAttackDuration = Mathf.Max(0.15f, (cachedSwordAttackDuration > 0.05f ? cachedSwordAttackDuration : 0.85f) * speedMul);
        }
        else if (attacking && clamped > networkAttackNormalizedTime + 0.14f)
        {
            // Only catch up forward if significantly behind; never jump backward on stale packets.
            networkAttackNormalizedTime = clamped;
        }
        else if (!attacking)
        {
            networkAttackNormalizedTime = 0f;
        }
    }
    public float ManualReloadNormalizedProgress
    {
        get
        {
            if (!isReloading) return 0f;
            float duration = Mathf.Max(0.1f, currentManualReloadDuration);
            return Mathf.Clamp01(1f - (manualReloadFinishTime - Time.time) / duration);
        }
    }
    public bool IsStationReloading => isStationReloading;
    public string CombatNotice
    {
        get
        {
            if (isStationReloading)
                return "İKMAL SÜRÜYOR...";
            if (isReloading)
                return "KILIÇ YENİLENİYOR...";
            return Time.unscaledTime < combatNoticeExpiresAt ? combatNotice : string.Empty;
        }
    }

    private enum FlightMuscle
    {
        SpineFrontBack,
        ChestFrontBack,
        UpperChestFrontBack,
        SpineLeftRight,
        ChestLeftRight,
        UpperChestLeftRight,
        LeftLegFrontBack,
        RightLegFrontBack,
        LeftLowerLegStretch,
        RightLowerLegStretch,
        Count
    }

    private static readonly string[] FlightMuscleNames =
    {
        "Spine Front-Back",
        "Chest Front-Back",
        "UpperChest Front-Back",
        "Spine Left-Right",
        "Chest Left-Right",
        "UpperChest Left-Right",
        "Left Upper Leg Front-Back",
        "Right Upper Leg Front-Back",
        "Left Lower Leg Stretch",
        "Right Lower Leg Stretch"
    };

    private static readonly float[] FlightMuscleTargets =
    {
        -0.2f, -0.16f, -0.1f,
        0f, 0f, 0f,
        0.2f, 0.2f,
        0.04f, 0.04f
    };

    private HumanPoseHandler flightPoseHandler;
    private HumanPose flightPose;
    private Transform flightHips;
    private Transform flightSpine;
    private Transform flightChest;
    private Transform flightUpperChest;
    private FlightSwordMesh leftFlightSword;
    private FlightSwordMesh rightFlightSword;
    private readonly int[] flightMuscleIndices = new int[(int)FlightMuscle.Count];
    private int[] flightGripMuscleIndices = new int[0];
    private float[] flightGripMuscleTargets = new float[0];
    private float flightPoseWeight;
    private float flightLateral;
    private float flightLateralVelocity;
    private float freefallPoseWeight;
    private bool networkFreefallPose;
    private readonly int[] freefallMuscleIndices = new int[15];
    private static readonly string[] FreefallMuscleNames =
    {
        "Spine Front-Back",
        "Chest Front-Back",
        "UpperChest Front-Back",
        "Left Arm Down-Up",
        "Right Arm Down-Up",
        "Left Arm Front-Back",
        "Right Arm Front-Back",
        "Left Forearm Stretch",
        "Right Forearm Stretch",
        "Left Upper Leg In-Out",
        "Right Upper Leg In-Out",
        "Left Upper Leg Front-Back",
        "Right Upper Leg Front-Back",
        "Left Lower Leg Stretch",
        "Right Lower Leg Stretch"
    };
    private static readonly float[] FreefallMuscleTargets =
    {
         0.04f,  0.03f,  0.02f, // Straight, flat horizontal torso line
        -0.36f, -0.36f,         // Arms angled closer along the torso sides (sleek swept-back arrow)
        -0.68f, -0.68f,         // Arms swept firmly back behind the shoulders
         0.45f,  0.45f,         // Elbows extended straighter back
         0.38f,  0.38f,         // Legs parted into a clean V
         0.08f,  0.08f,         // Legs aligned straight behind the horizontal body
         0.55f,  0.55f          // Knees extended straighter back
    };
    private Vector3 cameraPivotBaseLocalPosition;
    private float cameraLensBaseSideOffset;
    private bool hasCameraPivotBaseLocalPosition;
    private Transform playerCameraTransform;
    private Vector3 cameraBaseLocalPosition;
    private float cameraZoomDistance;
    private float cameraZoomVelocity;
    private bool hasCameraBaseLocalPosition;
    private float flightCameraSidePosition;
    private float flightCameraSideVelocity;
    private bool networkRemoteVisualOnly;
    private bool networkSpawnLocked;
    private bool networkFlightPose;
    private float networkFlightLateral;

    private sealed class FlightSwordMesh
    {
        public SkinnedMeshRenderer renderer;
        public Transform hand;
        public Transform indexBase;
        public Mesh sourceMesh;
        public Mesh correctedMesh;
        public Mesh bakedMesh;
        public Transform[] bones;
        public Matrix4x4[] sourceBindposes;
        public Matrix4x4[] correctedBindposes;
        public Bounds sourceLocalBounds;
        public Bounds correctedLocalBounds;
        public Vector3 gripOffsetInHandSpace;
        public Vector3 tipOffsetInHandSpace;
        public bool hasGripAndTip;
    }

    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int SwordAttackHash = Animator.StringToHash("SwordAttack");
    private static readonly int IdleHash = Animator.StringToHash("Idle");
    private static readonly int ODMFlightHash = Animator.StringToHash("ODMFlight");
    private static readonly int IsFlyingHash = Animator.StringToHash("IsFlying");
    private static readonly int FlightLateralHash = Animator.StringToHash("FlightLateral");
    private bool hasIsFlyingParam;
    private bool hasFlightLateralParam;

    void Start()
    {
        TitanKeybinds.Load();
        controller = GetComponent<CharacterController>();
        currentHealth = Mathf.Clamp(currentHealth, 0, maxHealth);

        if (titanCombat == null)
            titanCombat = GetComponent<TitanCombat>();
        if (GetComponent<AOTCosmeticApplier>() == null)
            gameObject.AddComponent<AOTCosmeticApplier>();
        if (GetComponent<AOTAttackTitanShifter>() == null)
            gameObject.AddComponent<AOTAttackTitanShifter>();
        if (animator == null)
            animator = GetComponentInChildren<Animator>();
        if (animator == null)
            Debug.LogError("Animator bulunamadı!");
        else
            InitializeFlightPose();
        if (cameraPivot == null)
            Debug.LogWarning("Camera Pivot atanmamış!");
        else
        {
            cameraPivotBaseLocalPosition = cameraPivot.localPosition;
            Camera playerCamera = cameraPivot.GetComponentInChildren<Camera>(true);
            if (playerCamera != null)
            {
                cameraLensBaseSideOffset = cameraPivot.InverseTransformPoint(playerCamera.transform.position).x;
                InitializeCameraZoom(playerCamera.transform);
            }
            hasCameraPivotBaseLocalPosition = true;
        }
        if (odmController == null)
            odmController = GetComponent<TitanODMController>();

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void Update()
    {
        if (networkSpawnLocked || networkRemoteVisualOnly)
            return;
        if (Time.timeScale == 0f || isDead || isDowned || isReviving)
            return;
        if (AOTMultiplayer.IsConnected && TitanPauseMenu.IsLocalPaused)
        {
            ApplyPausedGravityOnly();
            return;
        }

        Look();
        AOTAttackTitanShifter shifter = GetComponent<AOTAttackTitanShifter>();
        if (shifter != null && shifter.IsTitanForm)
            return;
        if (IsGrabbed)
            return;
        UpdateManualReload();
        if (UpdateStationReload())
            return;
        UpdateGroundSlideState();
        Move();
        UpdateGroundSlideState();
        HandleAttack();
        HandleManualReload();
        TryAutoReloadIfEmpty();
    }

    void ApplyPausedGravityOnly()
    {
        if (controller == null || !controller.enabled)
            return;
        if (odmController != null && odmController.IsGrappling)
            return;

        if (controller.isGrounded && verticalVelocity < 0f)
            verticalVelocity = -4.5f;
        else
        {
            float diveWeight = Mathf.Clamp01(freefallPoseWeight);
            float maxFallSpeed = controlledFallMaxSpeed * Mathf.Lerp(1f, Mathf.Max(1f, freefallDiveFallSpeedMultiplier), diveWeight);
            verticalVelocity += gravity * Mathf.Lerp(1f, 1.18f, diveWeight) * Time.deltaTime;
            // Controlled air-drag fall cap so high drops remain smooth without freezing gravity.
            if (verticalVelocity < -maxFallSpeed)
                verticalVelocity = Mathf.MoveTowards(verticalVelocity, -maxFallSpeed, 18f * Time.deltaTime);
        }

        controller.Move(Vector3.up * (verticalVelocity * Time.deltaTime));
    }

    void LateUpdate()
    {
        Transform visual = animator != null && animator.transform != transform ? animator.transform : null;
        if (visual != null && visualBaseCaptured)
        {
            // Restore the neutral child transform before HumanPoseHandler reads it,
            // otherwise the previous frame's flight pitch/bank/spin compounds into the rig.
            visual.localPosition = visualBaseLocalPosition;
            visual.localRotation = visualBaseLocalRotation;
        }

        UpdateFlightPose();
        UpdateFreefallFov();
        UpdateProceduralVisuals();
        LockSlideHipsInPlace();
        ClampVisualFeetAboveCapsuleBottom();
        ApplyUpperBodyAttackAndChargePose();
        ApplyManualReloadPose();

        if (!networkRemoteVisualOnly && isAttacking && !isChargingAttack && animator != null)
        {
            const float hitWindowEnd = 0.88f;
            if (!damageApplied && attackNormalizedTime >= attackStartNormalizedTime && attackNormalizedTime <= hitWindowEnd)
            {
                damageApplied = titanCombat != null && titanCombat.Attack();
            }

            if (attackNormalizedTime >= hitWindowEnd ||
                Time.time >= attackUnlockTime ||
                Time.time - attackStartTime >= Mathf.Max(attackFailsafeTime, 1f))
            {
                FinishAttack();
            }
        }

        if (odmController != null)
            odmController.RefreshCables();
    }

    void InitializeFlightPose()
    {
        hasIsFlyingParam = false;
        hasFlightLateralParam = false;
        hasIsSlidingParam = false;
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            foreach (AnimatorControllerParameter param in animator.parameters)
            {
                if (param.type == AnimatorControllerParameterType.Bool && param.name == "IsFlying")
                    hasIsFlyingParam = true;
                else if (param.type == AnimatorControllerParameterType.Float && param.name == "FlightLateral")
                    hasFlightLateralParam = true;
                else if (param.type == AnimatorControllerParameterType.Bool && param.name == "IsSliding")
                    hasIsSlidingParam = true;
            }
        }

        if (animator == null || animator.avatar == null || !animator.avatar.isValid || !animator.isHuman)
            return;

        string[] availableMuscles = HumanTrait.MuscleName;
        int gripMuscleCount = 0;
        for (int muscle = 0; muscle < availableMuscles.Length; muscle++)
        {
            if (IsGripFingerMuscle(availableMuscles[muscle]))
                gripMuscleCount++;
        }
        flightGripMuscleIndices = new int[gripMuscleCount];
        flightGripMuscleTargets = new float[gripMuscleCount];
        int gripMuscleIndex = 0;
        for (int muscle = 0; muscle < availableMuscles.Length; muscle++)
        {
            string muscleName = availableMuscles[muscle];
            if (!IsGripFingerMuscle(muscleName))
                continue;

            flightGripMuscleIndices[gripMuscleIndex] = muscle;
            flightGripMuscleTargets[gripMuscleIndex] = muscleName.Contains("Thumb") ? -0.25f : -0.45f;
            gripMuscleIndex++;
        }

        for (int i = 0; i < flightMuscleIndices.Length; i++)
        {
            flightMuscleIndices[i] = -1;
            for (int muscle = 0; muscle < availableMuscles.Length; muscle++)
            {
                if (availableMuscles[muscle] != FlightMuscleNames[i])
                    continue;
                flightMuscleIndices[i] = muscle;
                break;
            }
        }

        for (int i = 0; i < freefallMuscleIndices.Length; i++)
        {
            freefallMuscleIndices[i] = -1;
            for (int muscle = 0; muscle < availableMuscles.Length; muscle++)
            {
                if (availableMuscles[muscle] != FreefallMuscleNames[i])
                    continue;
                freefallMuscleIndices[i] = muscle;
                break;
            }
        }

        flightPose.muscles = new float[HumanTrait.MuscleCount];
        flightPoseHandler = new HumanPoseHandler(animator.avatar, animator.transform);
        flightHips = animator.GetBoneTransform(HumanBodyBones.Hips);
        flightSpine = animator.GetBoneTransform(HumanBodyBones.Spine);
        flightChest = animator.GetBoneTransform(HumanBodyBones.Chest);
        flightUpperChest = animator.GetBoneTransform(HumanBodyBones.UpperChest);

        Transform leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        Transform rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        Transform leftIndexBase = animator.GetBoneTransform(HumanBodyBones.LeftIndexProximal);
        Transform rightIndexBase = animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
        SkinnedMeshRenderer[] characterRenderers = animator.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        for (int i = 0; i < characterRenderers.Length; i++)
        {
            SkinnedMeshRenderer candidate = characterRenderers[i];
            if (leftFlightSword == null && candidate.name.Contains("SwordL"))
                leftFlightSword = CreateFlightSwordMesh(candidate, leftHand, leftIndexBase);
            else if (rightFlightSword == null && candidate.name.Contains("SwordR"))
                rightFlightSword = CreateFlightSwordMesh(candidate, rightHand, rightIndexBase);
        }
    }

    static bool IsGripFingerMuscle(string muscleName)
    {
        if (string.IsNullOrEmpty(muscleName) || !muscleName.EndsWith("Stretched"))
            return false;

        return muscleName.Contains("Thumb") || muscleName.Contains("Index") ||
               muscleName.Contains("Middle") || muscleName.Contains("Ring") ||
               muscleName.Contains("Little");
    }

    FlightSwordMesh CreateFlightSwordMesh(SkinnedMeshRenderer swordRenderer, Transform hand, Transform indexBase)
    {
        if (swordRenderer == null || hand == null || swordRenderer.sharedMesh == null)
            return null;

        Mesh source = swordRenderer.sharedMesh;
        Matrix4x4[] bindposes = source.bindposes;
        if (bindposes == null || bindposes.Length == 0)
            return null;

        Bounds sourceBounds = swordRenderer.localBounds;
        Bounds correctedBounds = sourceBounds;
        correctedBounds.Expand(Vector3.one * sourceBounds.extents.magnitude);

        Mesh corrected = Instantiate(source);
        corrected.name = source.name + "_FlightPoseRuntime";
        corrected.hideFlags = HideFlags.DontSave;

        Mesh baked = new Mesh
        {
            name = source.name + "_FlightPoseBakeRuntime",
            hideFlags = HideFlags.DontSave
        };

        return new FlightSwordMesh
        {
            renderer = swordRenderer,
            hand = hand,
            indexBase = indexBase,
            sourceMesh = source,
            correctedMesh = corrected,
            bakedMesh = baked,
            bones = swordRenderer.bones,
            sourceBindposes = bindposes,
            correctedBindposes = new Matrix4x4[bindposes.Length],
            sourceLocalBounds = sourceBounds,
            correctedLocalBounds = correctedBounds
        };
    }

    void UpdateFlightPose()
    {
        // Keep downed and death animations fully under their own control;
        // upper-body attacks layer on top of flight without breaking it.
        if (isDead || isDowned)
        {
            flightPoseWeight = 0f;
            flightLateral = 0f;
            flightLateralVelocity = 0f;
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                if (hasIsFlyingParam)
                    animator.SetBool(IsFlyingHash, false);
                if (hasFlightLateralParam)
                    animator.SetFloat(FlightLateralHash, 0f);
            }
            RestoreFlightSwordMeshes();
            return;
        }

        bool wantsFlightPose = !IsGroundSliding && (networkRemoteVisualOnly
            ? networkFlightPose
            : odmController != null && odmController.IsFlightPoseActive);

        bool wantsFreefall = ComputeWantsFreefall(wantsFlightPose);
        float ffTransitionDur = wantsFreefall ? 0.25f : 0.20f;
        freefallPoseWeight = Mathf.MoveTowards(freefallPoseWeight, wantsFreefall ? 1f : 0f, Time.deltaTime / ffTransitionDur);

        bool effectiveIsFlying = wantsFlightPose || wantsFreefall;
        bool isBoostingSpin = (odmController != null && odmController.IsDoubleTapBoosting) || spinTimer > 0f;
        float blendDuration = IsGroundSliding ? 0.03f
            : (isBoostingSpin && effectiveIsFlying ? 0.08f : Mathf.Max(0.35f, flightPoseTransitionDuration));
        flightPoseWeight = Mathf.MoveTowards(flightPoseWeight,
            effectiveIsFlying ? 1f : 0f, Time.deltaTime / blendDuration);

        float lateralTarget = wantsFlightPose
            ? (networkRemoteVisualOnly ? networkFlightLateral : odmController.FlightLateralInput)
            : 0f;
        flightLateral = Mathf.SmoothDamp(flightLateral, lateralTarget,
            ref flightLateralVelocity, Mathf.Max(0.01f, flightLateralResponse));

        if (animator != null && animator.runtimeAnimatorController != null)
        {
            if (hasIsFlyingParam)
                animator.SetBool(IsFlyingHash, effectiveIsFlying);
            if (hasFlightLateralParam)
                animator.SetFloat(FlightLateralHash, flightLateral);
            if (hasIsSlidingParam)
                animator.SetBool(IsSlidingHash, IsGroundSliding);
        }

        if (!useProceduralFlightPose)
        {
            RestoreFlightSwordMeshes();
            return;
        }

        if (flightPoseHandler == null)
            return;

        if (flightPoseWeight <= 0f)
        {
            if (IsGroundSliding)
            {
                ApplyFlightSwordDirection(leftFlightSword, true, 1f);
                ApplyFlightSwordDirection(rightFlightSword, false, 1f);
            }
            else
            {
                RestoreFlightSwordMeshes();
            }
            return;
        }

        flightPoseHandler.GetHumanPose(ref flightPose);
        float blend = flightPoseWeight * flightPoseWeight * (3f - 2f * flightPoseWeight);
        for (int i = 0; i < flightMuscleIndices.Length; i++)
        {
            int muscleIndex = flightMuscleIndices[i];
            if (muscleIndex < 0 || muscleIndex >= flightPose.muscles.Length)
                continue;

            float target;
            switch ((FlightMuscle)i)
            {
                case FlightMuscle.SpineLeftRight:
                case FlightMuscle.ChestLeftRight:
                case FlightMuscle.UpperChestLeftRight:
                    target = flightLateral * flightBankAmount;
                    break;
                case FlightMuscle.SpineFrontBack:
                case FlightMuscle.ChestFrontBack:
                case FlightMuscle.UpperChestFrontBack:
                    // Forward bend is applied to the torso bones below. Keep the
                    // Humanoid muscle neutral so the old backward lean cannot fight it.
                    target = 0f;
                    break;
                case FlightMuscle.LeftLegFrontBack:
                case FlightMuscle.RightLegFrontBack:
                    target = flightLegTrail;
                    break;
                default:
                    target = FlightMuscleTargets[i];
                    break;
            }

            flightPose.muscles[muscleIndex] = Mathf.Lerp(
                flightPose.muscles[muscleIndex], target, blend);
        }

        for (int i = 0; i < flightGripMuscleIndices.Length; i++)
        {
            int muscleIndex = flightGripMuscleIndices[i];
            if (muscleIndex >= 0 && muscleIndex < flightPose.muscles.Length)
            {
                flightPose.muscles[muscleIndex] = Mathf.Lerp(
                    flightPose.muscles[muscleIndex], flightGripMuscleTargets[i], blend);
            }
        }

        // Raise the rig into a streamlined, sword-out flying posture. The smoothstep
        // blend above lets the Animator's current pose transition in and out cleanly.
        // HumanPoseHandler can adjust the avatar root to match its body center.
        // This effect changes pose only, so preserve the current player/model/hip
        // positions and let the ODM controller remain the source of movement.
        Vector3 playerPosition = transform.position;
        Quaternion playerRotation = transform.rotation;
        Transform avatarRoot = animator.transform;
        Vector3 avatarRootLocalPosition = avatarRoot.localPosition;
        Quaternion avatarRootLocalRotation = avatarRoot.localRotation;
        Vector3 hipsLocalPosition = flightHips != null ? flightHips.localPosition : Vector3.zero;

        flightPoseHandler.SetHumanPose(ref flightPose);

        if (transform.position != playerPosition || transform.rotation != playerRotation)
            transform.SetPositionAndRotation(playerPosition, playerRotation);
        if (avatarRoot != transform &&
            (avatarRoot.localPosition != avatarRootLocalPosition || avatarRoot.localRotation != avatarRootLocalRotation))
        {
            avatarRoot.localPosition = avatarRootLocalPosition;
            avatarRoot.localRotation = avatarRootLocalRotation;
        }
        if (flightHips != null && flightHips.localPosition != hipsLocalPosition)
            flightHips.localPosition = hipsLocalPosition;

        ApplyForwardFlightLean(blend);

        // Aim the sword meshes themselves; blade direction is not driven by wrist
        // angle. Each tip points down and outward so the blades do not cross.
        ApplyFlightSwordDirection(leftFlightSword, true, blend);
        ApplyFlightSwordDirection(rightFlightSword, false, blend);
    }

    /// <summary>Locks network movement while a party player waits for its mission spawn.</summary>
    public void SetNetworkSpawnLocked(bool locked)
    {
        networkSpawnLocked = locked;
        if (locked)
        {
            verticalVelocity = 0f;
            if (animator != null && !isAttacking)
                animator.SetFloat(SpeedHash, 0f);
        }
    }

    /// <summary>Leaves LateUpdate flight posing active while remote input/movement stays disabled.</summary>
    public void SetNetworkRemoteVisualOnly(bool enabled, bool flying, float lateral, bool freefall = false)
    {
        bool wasRemoteVisualOnly = networkRemoteVisualOnly;
        networkRemoteVisualOnly = enabled;
        networkFlightPose = flying;
        networkFlightLateral = Mathf.Clamp(lateral, -1f, 1f);
        networkFreefallPose = freefall;
        // This method is refreshed every frame by AOTNetworkPlayer. Reset the
        // locomotion parameter only on entry, otherwise it overwrites the
        // replicated Speed value before the Animator can enter Walking.
        if (enabled && !wasRemoteVisualOnly && animator != null)
            animator.SetFloat(SpeedHash, 0f);
    }

    public void SetNetworkGroundSliding(bool sliding)
    {
        networkGroundSliding = sliding;
    }

    bool ComputeWantsFreefall(bool wantsFlightPose)
    {
        if (isDead || isDowned || isReviving || IsGroundSliding)
        {
            freefallConditionTimer = 0f;
            return false;
        }

        if (networkRemoteVisualOnly)
            return networkFreefallPose;

        if (controller == null || !controller.enabled || IsGroundedForJump())
        {
            freefallConditionTimer = 0f;
            return false;
        }

        // Only block freefall while actively grappling or boosting — NOT while gliding
        // after releasing a hook high in the air (odmVelocity > 6 m/s keeps wantsFlightPose true).
        if (odmController != null && (odmController.IsGrappling || odmController.IsDoubleTapBoosting))
        {
            freefallConditionTimer = 0f;
            return false;
        }

        float clearance = GetGroundClearance(freefallEnterHeight + 6f);
        float heightThreshold = freefallPoseWeight > 0.25f ? freefallExitHeight : freefallEnterHeight;

        // Require looking downward below the horizon (with hysteresis) so looking straight ahead never triggers a dive.
        bool alreadyFreefalling = freefallPoseWeight > 0.25f;
        float pitchThreshold = alreadyFreefalling ? freefallExitLookDownDegrees : freefallEnterLookDownDegrees;
        Transform lookTransform = cameraPivot != null ? cameraPivot : (Camera.main != null ? Camera.main.transform : null);
        float lookDownDeg = 0f;
        if (lookTransform != null)
            lookDownDeg = Mathf.Asin(Mathf.Clamp(-lookTransform.forward.y, -1f, 1f)) * Mathf.Rad2Deg;

        bool meetsConditions = clearance >= heightThreshold
            && verticalVelocity <= freefallEnterSpeed
            && lookDownDeg >= pitchThreshold;

        if (!meetsConditions)
        {
            freefallConditionTimer = 0f;
            return false;
        }

        if (alreadyFreefalling)
            return true;

        freefallConditionTimer += Time.deltaTime;
        return freefallConditionTimer >= freefallEnterDelay;
    }

    void UpdateFreefallFov()
    {
        if (networkRemoteVisualOnly) return;
        if (cachedDiveCamera == null)
        {
            cachedDiveCamera = cameraPivot != null ? cameraPivot.GetComponentInChildren<Camera>(true) : Camera.main;
            if (cachedDiveCamera != null && !baseFovCaptured)
            {
                baseCameraFov = cachedDiveCamera.fieldOfView;
                baseFovCaptured = true;
            }
        }
        if (cachedDiveCamera == null || !baseFovCaptured) return;

        float ffBlend = freefallPoseWeight * freefallPoseWeight * (3f - 2f * freefallPoseWeight);
        float targetFov = baseCameraFov + freefallDiveFovBoost * ffBlend;
        cachedDiveCamera.fieldOfView = Mathf.MoveTowards(cachedDiveCamera.fieldOfView, targetFov, 28f * Time.deltaTime);
    }

    float GetGroundClearance(float maxCheckDistance)
    {
        if (controller == null) return 0f;
        Vector3 feet = transform.TransformPoint(controller.center - Vector3.up * (controller.height * 0.5f) + Vector3.up * 0.1f);
        int count = Physics.RaycastNonAlloc(feet, Vector3.down, groundProbeHits, maxCheckDistance,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float nearest = maxCheckDistance;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = groundProbeHits[i];
            if (hit.collider == null || hit.normal.y < 0.35f) continue;
            Transform ht = hit.collider.transform;
            if (ht == transform || ht.IsChildOf(transform)) continue;
            if (hit.distance < nearest) nearest = hit.distance;
        }
        return nearest;
    }

    void ApplyForwardFlightLean(float blend)
    {
        // Add the bend to the torso bones after the Animator evaluates its pose.
        // Local X is the humanoid rig's forward/back bend axis; this never changes
        // the player root or the character's world position.
        float totalLean = Mathf.Clamp(flightForwardLeanDegrees, 0f, 10f) * blend;
        ApplyBonePitch(flightSpine, totalLean * 0.34f);
        ApplyBonePitch(flightChest, totalLean * 0.38f);
        ApplyBonePitch(flightUpperChest, totalLean * 0.28f);
    }

    static void ApplyBonePitch(Transform bone, float degrees)
    {
        if (bone != null && Mathf.Abs(degrees) > 0.001f)
            bone.localRotation = bone.localRotation * Quaternion.AngleAxis(degrees, Vector3.right);
    }

    void ApplyFlightSwordDirection(FlightSwordMesh sword, bool isLeft, float blend)
    {
        if (sword == null || sword.renderer == null || sword.hand == null ||
            sword.sourceMesh == null || sword.correctedMesh == null)
            return;

        if (!sword.hasGripAndTip)
        {
            sword.renderer.sharedMesh = sword.sourceMesh;
            sword.renderer.BakeMesh(sword.bakedMesh);

            Vector3[] vertices = sword.bakedMesh.vertices;
            float nearestSqrDistance = float.PositiveInfinity;
            float farthestSqrDistance = 0f;
            Vector3 gripWorld = sword.hand.position;
            Vector3 tipWorld = sword.hand.position;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 vertexWorld = sword.renderer.transform.TransformPoint(vertices[i]);
                float distance = (vertexWorld - sword.hand.position).sqrMagnitude;
                if (distance < nearestSqrDistance)
                {
                    nearestSqrDistance = distance;
                    gripWorld = vertexWorld;
                }
                if (distance <= farthestSqrDistance)
                    continue;

                farthestSqrDistance = distance;
                tipWorld = vertexWorld;
            }

            if (farthestSqrDistance < 0.0001f || nearestSqrDistance > 0.1225f)
                return;

            Quaternion handWorldToLocal = Quaternion.Inverse(sword.hand.rotation);
            sword.gripOffsetInHandSpace = handWorldToLocal * (gripWorld - sword.hand.position);
            sword.tipOffsetInHandSpace = handWorldToLocal * (tipWorld - sword.hand.position);
            sword.hasGripAndTip = true;
        }

        Vector3 originalGrip = sword.hand.position + sword.hand.rotation * sword.gripOffsetInHandSpace;
        Vector3 originalTip = sword.hand.position + sword.hand.rotation * sword.tipOffsetInHandSpace;
        Vector3 originalTipDirection = (originalTip - originalGrip).normalized;
        Vector3 outward = isLeft ? -transform.right : transform.right;
        Vector3 desiredTipDirection = (outward * 0.5f - transform.up * 0.8660254f).normalized;
        Quaternion fullRotation = Quaternion.FromToRotation(originalTipDirection, desiredTipDirection);
        Quaternion blendedRotation = Quaternion.Slerp(Quaternion.identity, fullRotation, blend);
        Vector3 desiredGrip = sword.hand.position;
        if (sword.indexBase != null)
        {
            Vector3 palmDirection = sword.indexBase.position - sword.hand.position;
            if (palmDirection.sqrMagnitude > 0.0001f)
                desiredGrip += palmDirection.normalized * Mathf.Min(palmDirection.magnitude * 0.5f, 0.045f);
        }
        Vector3 blendedGrip = Vector3.Lerp(originalGrip, desiredGrip, blend);
        Matrix4x4 worldCorrection = Matrix4x4.TRS(blendedGrip, blendedRotation, Vector3.one) *
                                    Matrix4x4.Translate(-originalGrip);

        int boneCount = sword.bones != null ? sword.bones.Length : 0;
        int bindposeCount = Mathf.Min(sword.sourceBindposes.Length, boneCount);
        for (int i = 0; i < sword.sourceBindposes.Length; i++)
        {
            if (i >= bindposeCount || sword.bones[i] == null)
            {
                sword.correctedBindposes[i] = sword.sourceBindposes[i];
                continue;
            }

            Transform bone = sword.bones[i];
            sword.correctedBindposes[i] = bone.worldToLocalMatrix * worldCorrection *
                                           bone.localToWorldMatrix * sword.sourceBindposes[i];
        }

        sword.correctedMesh.bindposes = sword.correctedBindposes;
        sword.renderer.sharedMesh = sword.correctedMesh;
        sword.renderer.localBounds = sword.correctedLocalBounds;
    }

    void RestoreFlightSwordMeshes()
    {
        RestoreFlightSwordMesh(leftFlightSword);
        RestoreFlightSwordMesh(rightFlightSword);
    }

    static void RestoreFlightSwordMesh(FlightSwordMesh sword)
    {
        if (sword != null && sword.renderer != null && sword.sourceMesh != null &&
            sword.renderer.sharedMesh != sword.sourceMesh)
        {
            sword.renderer.sharedMesh = sword.sourceMesh;
            sword.renderer.localBounds = sword.sourceLocalBounds;
        }
    }

    void OnDestroy()
    {
        RestoreFlightSwordMeshes();
        DestroyFlightSwordMesh(leftFlightSword);
        DestroyFlightSwordMesh(rightFlightSword);

        if (flightPoseHandler == null)
            return;

        flightPoseHandler.Dispose();
        flightPoseHandler = null;
    }

    static void DestroyFlightSwordMesh(FlightSwordMesh sword)
    {
        if (sword == null)
            return;

        if (sword.correctedMesh != null)
            UnityEngine.Object.Destroy(sword.correctedMesh);
        if (sword.bakedMesh != null)
            UnityEngine.Object.Destroy(sword.bakedMesh);
    }

    void Look()
    {
        if (cameraPivot == null)
            return;

        float mouseX = Input.GetAxis("Mouse X") * mouseSensitivity;
        float mouseY = Input.GetAxis("Mouse Y") * mouseSensitivity;
        transform.Rotate(Vector3.up * mouseX);
        cameraPitch -= mouseY;

        cameraPitch = Mathf.Clamp(cameraPitch, -85f, 85f);
        bool flightActive = odmController != null && odmController.IsFlightPoseActive;
        float lateralInput = flightActive
            ? Mathf.Clamp(odmController.FlightLateralInput, -1f, 1f)
            : 0f;
        float desiredCameraSide = -lateralInput * Mathf.Clamp(flightCameraSideOffset, 0f, 1.2f);
        float sideBlend = Mathf.Abs(lateralInput);
        float targetCameraPivotOffset = Mathf.Lerp(
            0f, desiredCameraSide - cameraLensBaseSideOffset, sideBlend);
        flightCameraSidePosition = Mathf.SmoothDamp(flightCameraSidePosition,
            targetCameraPivotOffset, ref flightCameraSideVelocity,
            Mathf.Max(0.01f, flightCameraTransition));

        if (!hasCameraPivotBaseLocalPosition)
        {
            cameraPivotBaseLocalPosition = cameraPivot.localPosition;
            hasCameraPivotBaseLocalPosition = true;
        }

        // Let AOTAttackTitanShifter own camera distance/height while in Attack Titan form,
        // while keeping vertical mouse look (pitch) responsive.
        AOTAttackTitanShifter activeShifter = GetComponent<AOTAttackTitanShifter>();
        if (activeShifter != null && (activeShifter.IsTitanForm || activeShifter.IsReverting))
        {
            cameraPivot.localRotation = Quaternion.Euler(cameraPitch, 0f, 0f);
            return;
        }

        // Translate the camera rig sideways for a side view while keeping its yaw
        // fixed. The reticle and the camera's forward viewing direction stay put.
        cameraPivot.localPosition = cameraPivotBaseLocalPosition +
                                    Vector3.right * flightCameraSidePosition;
        cameraPivot.localRotation = Quaternion.Euler(cameraPitch, 0f, 0f);
        UpdateCameraZoom();
    }

    void InitializeCameraZoom(Transform camTransform)
    {
        if (camTransform == null)
            return;
        playerCameraTransform = camTransform;
        cameraBaseLocalPosition = camTransform.localPosition;
        cameraZoomDistance = Mathf.Clamp(-cameraBaseLocalPosition.z, CameraMinDistance, CameraMaxDistance);
        cameraZoomVelocity = 0f;
        hasCameraBaseLocalPosition = true;
    }

    void UpdateCameraZoom()
    {
        if (cameraPivot == null)
            return;
        if (!hasCameraBaseLocalPosition)
        {
            Camera playerCamera = cameraPivot.GetComponentInChildren<Camera>(true);
            if (playerCamera == null)
                return;
            InitializeCameraZoom(playerCamera.transform);
        }

        float scroll = Mathf.Clamp(Input.mouseScrollDelta.y, -3f, 3f);
        if (Mathf.Abs(scroll) > 0.001f)
            cameraZoomVelocity -= scroll * CameraZoomSpeed;

        cameraZoomDistance += cameraZoomVelocity * Time.deltaTime;
        if (cameraZoomDistance <= CameraMinDistance)
        {
            cameraZoomDistance = CameraMinDistance;
            if (cameraZoomVelocity < 0f) cameraZoomVelocity = 0f;
        }
        else if (cameraZoomDistance >= CameraMaxDistance)
        {
            cameraZoomDistance = CameraMaxDistance;
            if (cameraZoomVelocity > 0f) cameraZoomVelocity = 0f;
        }

        cameraZoomVelocity *= Mathf.Exp(-CameraZoomDamping * Time.deltaTime);

        Vector3 localPos = cameraBaseLocalPosition;
        localPos.z = -cameraZoomDistance;

        Vector3 pivotWorldPos = cameraPivot.position;
        Vector3 desiredWorldPos = cameraPivot.TransformPoint(localPos);
        Vector3 toCamera = desiredWorldPos - pivotWorldPos;
        float desiredDist = toCamera.magnitude;
        if (desiredDist > 0.05f)
        {
            Vector3 dir = toCamera / desiredDist;
            float bestDist = desiredDist;
            int hitCount = Physics.SphereCastNonAlloc(
                pivotWorldPos, 0.2f, dir, groundProbeHits, desiredDist,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = groundProbeHits[i];
                if (hit.collider == null || hit.collider.isTrigger)
                    continue;
                Transform hitTransform = hit.collider.transform;
                if (hitTransform == transform || hitTransform.IsChildOf(transform))
                    continue;
                float clamped = Mathf.Max(0.4f, hit.distance - 0.15f);
                if (clamped < bestDist)
                    bestDist = clamped;
            }
            if (bestDist < desiredDist)
            {
                Vector3 adjustedWorldPos = pivotWorldPos + dir * bestDist;
                localPos = cameraPivot.InverseTransformPoint(adjustedWorldPos);
            }
        }

        playerCameraTransform.localPosition = localPos;
    }

    void Move()
    {
        if (isStationReloading)
        {
            if (animator != null && !isAttacking)
                animator.SetFloat(SpeedHash, 0f);
            return;
        }

        if (controller == null || !controller.enabled)
            return;

        if (odmController != null && odmController.IsGrappling)
        {
            if (animator != null && !isAttacking)
                animator.SetFloat(SpeedHash, 0f);
            return;
        }

        float x = (Input.GetKey(TitanKeybinds.right) ? 1f : 0f) -
                  (Input.GetKey(TitanKeybinds.left) ? 1f : 0f);
        float z = (Input.GetKey(TitanKeybinds.forward) ? 1f : 0f) -
                  (Input.GetKey(TitanKeybinds.backward) ? 1f : 0f);
        bool jumpPressed = TitanKeybinds.GetKeyDown(TitanKeybinds.Action.Jump);

        Vector3 move = transform.right * x + transform.forward * z;
        move = Vector3.ClampMagnitude(move, 1f);

        bool grounded = IsGroundedForJump();
        if (grounded && verticalVelocity < 0f)
            verticalVelocity = -4.5f;

        bool odmMovementActive = odmController != null &&
            (odmController.IsGrappling || odmController.IsBoosting || odmController.IsFlightPoseActive);
        if (grounded && jumpPressed && !odmMovementActive)
        {
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            if (animator != null && !isAttacking)
                animator.Play("Jumping", 0, 0f);
        }

        float diveWeight = Mathf.Clamp01(freefallPoseWeight);
        float maxFallSpeed = controlledFallMaxSpeed * Mathf.Lerp(1f, Mathf.Max(1f, freefallDiveFallSpeedMultiplier), diveWeight);
        verticalVelocity += gravity * Mathf.Lerp(1f, 1.18f, diveWeight) * Time.deltaTime;
        if (!grounded && verticalVelocity < -maxFallSpeed && !odmMovementActive)
            verticalVelocity = Mathf.MoveTowards(verticalVelocity, -maxFallSpeed, 18f * Time.deltaTime);
        if (animator != null && !isAttacking)
        {
            bool suppressGroundLocomotion = !grounded || isGroundSliding ||
                (odmController != null && (odmController.IsFlightPoseActive || odmController.IsBoosting));
            animator.SetFloat(SpeedHash, suppressGroundLocomotion ? 0f : move.magnitude);
        }

        Vector3 horizontalMovement = isGroundSliding ? Vector3.zero : (move * (moveSpeed * AOTSkillSystem.GetMovementSpeedMultiplier()) * Time.deltaTime);
        Vector3 verticalMovement = Vector3.up * verticalVelocity * Time.deltaTime;
        controller.Move(horizontalMovement + verticalMovement);
    }

    void UpdateGroundSlideState()
    {
        if (controller == null || !controller.enabled || isDead || isDowned || isReviving || odmController == null)
        {
            isGroundSliding = false;
            return;
        }

        bool grounded = IsGroundedForJump();
        bool odmActiveOrBoost = odmController.IsGrappling || odmController.IsDoubleTapBoosting;
        if (odmActiveOrBoost || !grounded)
        {
            isGroundSliding = false;
            return;
        }

        float horizontalSpeed = odmController.HorizontalMomentumSpeed;
        float threshold = isGroundSliding ? GroundSlideExitSpeed : GroundSlideEnterSpeed;
        bool wasSliding = isGroundSliding;
        isGroundSliding = horizontalSpeed >= threshold;
        // Push IsSliding to the Animator inside Update (before Animator evaluates this frame)
        // to eliminate the 1-frame LateUpdate delay on ground contact.
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            if (hasIsSlidingParam)
                animator.SetBool(IsSlidingHash, isGroundSliding);
            if (isGroundSliding && !wasSliding && hasIsFlyingParam)
                animator.SetBool(IsFlyingHash, false);
        }
    }

    bool IsInRunningSlideVisualState()
    {
        if ((odmController != null && odmController.IsDoubleTapBoosting) || spinTimer > 0f)
            return false;
        if (IsGroundSliding)
            return true;
        if (animator == null || animator.runtimeAnimatorController == null)
            return false;
        AnimatorStateInfo curr = animator.GetCurrentAnimatorStateInfo(0);
        if (curr.IsName("RunningSlide"))
            return true;
        return animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).IsName("RunningSlide");
    }

    void LockSlideHipsInPlace()
    {
        if (animator == null || flightHips == null)
            return;

        if (!IsInRunningSlideVisualState())
            return;

        // Keep the hips centered horizontally on the CharacterController (preserve vertical Y & all limb animation).
        // Prevents Mixamo's baked forward hip travel from pulling the mesh ahead and snapping back on exit.
        Vector3 hipLocal = transform.InverseTransformPoint(flightHips.position);
        hipLocal.x = 0f;
        hipLocal.z = 0f;
        flightHips.position = transform.TransformPoint(hipLocal);
    }

    private Transform cachedVisualLeftFoot;
    private Transform cachedVisualRightFoot;
    private bool visualFootBonesLookedUp;

    void ClampVisualFeetAboveCapsuleBottom()
    {
        if (networkRemoteVisualOnly || isDead || IsGrabbed || controller == null || !controller.enabled || animator == null)
            return;
        if (spinTimer > 0f || (odmController != null && odmController.enabled && !IsGroundedForJump() && !IsInJumpVisualState()))
            return;

        if (!visualFootBonesLookedUp)
        {
            visualFootBonesLookedUp = true;
            if (animator.isHuman)
            {
                cachedVisualLeftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                cachedVisualRightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            }
            if (cachedVisualLeftFoot == null || cachedVisualRightFoot == null)
            {
                Transform[] bones = animator.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < bones.Length; i++)
                {
                    if (bones[i] == null) continue;
                    if (cachedVisualLeftFoot == null && bones[i].name == "mixamorig:LeftFoot")
                        cachedVisualLeftFoot = bones[i];
                    else if (cachedVisualRightFoot == null && bones[i].name == "mixamorig:RightFoot")
                        cachedVisualRightFoot = bones[i];
                }
            }
        }

        if (cachedVisualLeftFoot == null && cachedVisualRightFoot == null)
            return;

        float lowestAnkleY = float.MaxValue;
        if (cachedVisualLeftFoot != null) lowestAnkleY = Mathf.Min(lowestAnkleY, cachedVisualLeftFoot.position.y);
        if (cachedVisualRightFoot != null) lowestAnkleY = Mathf.Min(lowestAnkleY, cachedVisualRightFoot.position.y);

        float minAllowedAnkleY = controller.bounds.min.y + 0.04f;
        if (lowestAnkleY < minAllowedAnkleY)
        {
            float lift = Mathf.Min(minAllowedAnkleY - lowestAnkleY, 0.55f);
            animator.transform.position += Vector3.up * lift;
        }
    }

    bool IsInJumpVisualState()
    {
        if (animator == null || animator.runtimeAnimatorController == null)
            return false;
        AnimatorStateInfo curr = animator.GetCurrentAnimatorStateInfo(0);
        if (curr.IsName("Jumping"))
            return true;
        return animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).IsName("Jumping");
    }

    bool IsGroundedForJump()
    {
        if (controller == null || !controller.enabled)
            return false;
        if (controller.isGrounded)
            return true;

        float radius = Mathf.Max(0.1f, controller.radius * 0.75f);
        Vector3 feet = transform.TransformPoint(controller.center -
            Vector3.up * (controller.height * 0.5f) + Vector3.up * 0.075f);
        Vector3 rightOffset = transform.right * radius;
        Vector3 forwardOffset = transform.forward * radius;
        return HasGroundBelow(feet + rightOffset, 0.55f) ||
               HasGroundBelow(feet - rightOffset, 0.55f) ||
               HasGroundBelow(feet + forwardOffset, 0.55f) ||
               HasGroundBelow(feet - forwardOffset, 0.55f);
    }

    bool HasGroundBelow(Vector3 origin, float distance)
    {
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, groundProbeHits, distance,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = groundProbeHits[i];
            if (hit.collider == null || hit.normal.y < 0.35f)
                continue;
            Transform hitTransform = hit.collider.transform;
            if (hitTransform == transform || hitTransform.IsChildOf(transform))
                continue;
            return true;
        }
        return false;
    }

    bool IsAttackBlockedByBoost =>
        (odmController != null && odmController.IsDoubleTapBoosting) || spinTimer > 0f || isGroundSliding;
    bool IsChargeBlockedByBoost =>
        (odmController != null && odmController.IsDoubleTapBoosting) || spinTimer > 0f;

    void EnsureChargePoseCached()
    {
        if (animator == null || !animator.isHuman)
            return;
        if (chargePoseCached && Mathf.Approximately(cachedChargeNormalizedTime, chargeHoldNormalizedTime))
            return;

        if (!chargePoseCached || cachedSwordAttackFrames == null || chargeUpperBones == null)
        {
            // Exclude Neck and Head so the character doesn't pitch the head downward
            // when holding or slashing during ODM flight.
            HumanBodyBones[] upperBoneIds =
            {
                HumanBodyBones.Spine,
                HumanBodyBones.Chest,
                HumanBodyBones.UpperChest,
                HumanBodyBones.LeftShoulder,
                HumanBodyBones.LeftUpperArm,
                HumanBodyBones.LeftLowerArm,
                HumanBodyBones.LeftHand,
                HumanBodyBones.RightShoulder,
                HumanBodyBones.RightUpperArm,
                HumanBodyBones.RightLowerArm,
                HumanBodyBones.RightHand
            };
            float[] upperWeights =
            {
                0.35f, // Spine (subtle twist without doubling flight forward pitch)
                0.60f, // Chest
                0.70f, // UpperChest
                1f, 1f, 1f, 1f, // Left arm
                1f, 1f, 1f, 1f  // Right arm
            };

            var upperList = new System.Collections.Generic.List<Transform>(upperBoneIds.Length);
            var weightList = new System.Collections.Generic.List<float>(upperBoneIds.Length);
            for (int i = 0; i < upperBoneIds.Length; i++)
            {
                Transform b = animator.GetBoneTransform(upperBoneIds[i]);
                if (b != null)
                {
                    upperList.Add(b);
                    weightList.Add(upperWeights[i]);
                }
            }
            if (upperList.Count == 0)
                return;

            chargeUpperBones = upperList.ToArray();
            chargeBoneWeights = weightList.ToArray();
            cachedChargeRotations = new Quaternion[chargeUpperBones.Length];
            sampledAttackRotations = new Quaternion[chargeUpperBones.Length];
            BakeSwordAttackUpperBodyFrames();
        }

        if (cachedSwordAttackFrames != null)
            EvaluateSwordAttackUpperBody(chargeHoldNormalizedTime, cachedChargeRotations);

        cachedChargeNormalizedTime = chargeHoldNormalizedTime;
        chargePoseCached = cachedSwordAttackFrames != null;
    }

    void BakeSwordAttackUpperBodyFrames()
    {
        if (animator == null || chargeUpperBones == null)
            return;

        AnimationClip attackClip = null;
        if (animator.runtimeAnimatorController != null)
        {
            AnimationClip[] clips = animator.runtimeAnimatorController.animationClips;
            for (int i = 0; i < clips.Length; i++)
            {
                AnimationClip c = clips[i];
                if (c != null && c.name.IndexOf("SwordAttack", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    attackClip = c;
                    break;
                }
            }
        }

        Transform[] allTransforms = animator.GetComponentsInChildren<Transform>(true);
        Quaternion[] savedLocalRotations = new Quaternion[allTransforms.Length];
        Vector3[] savedLocalPositions = new Vector3[allTransforms.Length];
        for (int i = 0; i < allTransforms.Length; i++)
        {
            savedLocalRotations[i] = allTransforms[i].localRotation;
            savedLocalPositions[i] = allTransforms[i].localPosition;
        }

        cachedSwordAttackFrames = new Quaternion[SwordAttackSampleCount, chargeUpperBones.Length];

        if (attackClip != null)
        {
            // SwordAttack state in ErenAnimator.controller runs at m_Speed: 2.
            cachedSwordAttackDuration = Mathf.Max(0.1f, attackClip.length * 0.5f);
            for (int f = 0; f < SwordAttackSampleCount; f++)
            {
                float t = (f / (float)(SwordAttackSampleCount - 1)) * attackClip.length;
                attackClip.SampleAnimation(animator.gameObject, t);
                for (int b = 0; b < chargeUpperBones.Length; b++)
                    cachedSwordAttackFrames[f, b] = chargeUpperBones[b].localRotation;
            }
        }
        else
        {
            AnimatorStateInfo prevState = animator.GetCurrentAnimatorStateInfo(0);
            float prevNormalized = prevState.normalizedTime;
            int prevHash = prevState.fullPathHash;

            for (int f = 0; f < SwordAttackSampleCount; f++)
            {
                float n = f / (float)(SwordAttackSampleCount - 1);
                animator.Play(SwordAttackHash, 0, n);
                animator.Update(0f);
                if (f == 0)
                {
                    AnimatorStateInfo st = animator.GetCurrentAnimatorStateInfo(0);
                    if (st.IsName("SwordAttack") && st.length > 0f)
                        cachedSwordAttackDuration = st.length;
                }
                for (int b = 0; b < chargeUpperBones.Length; b++)
                    cachedSwordAttackFrames[f, b] = chargeUpperBones[b].localRotation;
            }

            animator.Play(prevHash, 0, prevNormalized);
            animator.Update(0f);
        }

        for (int i = 0; i < allTransforms.Length; i++)
        {
            allTransforms[i].localRotation = savedLocalRotations[i];
            allTransforms[i].localPosition = savedLocalPositions[i];
        }
    }

    void EvaluateSwordAttackUpperBody(float normalizedTime, Quaternion[] destination)
    {
        if (cachedSwordAttackFrames == null || chargeUpperBones == null || destination == null)
            return;

        float scaled = Mathf.Clamp01(normalizedTime) * (SwordAttackSampleCount - 1);
        int i0 = Mathf.FloorToInt(scaled);
        int i1 = Mathf.Min(i0 + 1, SwordAttackSampleCount - 1);
        float frac = scaled - i0;

        for (int b = 0; b < chargeUpperBones.Length; b++)
            destination[b] = Quaternion.Slerp(cachedSwordAttackFrames[i0, b], cachedSwordAttackFrames[i1, b], frac);
    }

    void SampleUpperBodyFromSwordAttack(float normalizedTime, Quaternion[] destination)
    {
        EvaluateSwordAttackUpperBody(normalizedTime, destination);
    }

    void ApplyUpperBodyAttackAndChargePose()
    {
        bool visualAttacking = networkRemoteVisualOnly ? networkAttacking : (isAttacking && !isChargingAttack);
        bool visualCharging = networkRemoteVisualOnly ? networkChargingAttack : isChargingAttack;

        if (visualAttacking && animator != null && !isDead && !isDowned)
        {
            EnsureChargePoseCached();
            float t;
            float blendIn;
            float blendOut;

            if (networkRemoteVisualOnly)
            {
                float remoteDur = Mathf.Max(0.15f, networkAttackDuration);
                networkAttackNormalizedTime = Mathf.Min(1f, networkAttackNormalizedTime + Time.deltaTime / remoteDur);
                t = Mathf.Clamp01(networkAttackNormalizedTime);
                blendIn = Mathf.Clamp01(t / 0.08f);
                blendOut = t > 0.78f ? Mathf.Clamp01((0.96f - t) / 0.18f) : 1f;
            }
            else
            {
                float dur = Mathf.Max(0.05f, attackDuration);
                attackNormalizedTime += Time.deltaTime / dur;
                t = Mathf.Clamp01(attackNormalizedTime);
                blendIn = attackStartNormalizedTime > 0f
                    ? 1f
                    : Mathf.Clamp01((Time.time - attackStartTime) / 0.06f);
                blendOut = attackNormalizedTime > 0.78f
                    ? Mathf.Clamp01((0.88f - attackNormalizedTime) / 0.10f)
                    : 1f;
            }

            float slashWeight = blendIn * blendOut;
            if (slashWeight > 0.001f && chargePoseCached && chargeUpperBones != null)
            {
                SampleUpperBodyFromSwordAttack(t, sampledAttackRotations);
                for (int i = 0; i < chargeUpperBones.Length; i++)
                {
                    Transform bone = chargeUpperBones[i];
                    if (bone != null)
                        bone.localRotation = Quaternion.Slerp(
                            bone.localRotation,
                            sampledAttackRotations[i],
                            slashWeight * chargeBoneWeights[i]);
                }
            }
            return;
        }

        float targetWeight = visualCharging && !isDead && !isDowned ? 1f : 0f;
        float speedMul = AOTSkillSystem.GetAttackSpeedDurationMultiplier();
        float blendDuration = (targetWeight > chargePoseWeight
            ? Mathf.Max(0.02f, chargeEnterTransition)
            : Mathf.Max(0.02f, chargeCancelTransition)) * speedMul;
        chargePoseWeight = Mathf.MoveTowards(chargePoseWeight, targetWeight, Time.deltaTime / blendDuration);

        if (chargePoseWeight <= 0.001f || !chargePoseCached || chargeUpperBones == null)
            return;

        for (int i = 0; i < chargeUpperBones.Length; i++)
        {
            Transform bone = chargeUpperBones[i];
            if (bone != null)
                bone.localRotation = Quaternion.Slerp(
                    bone.localRotation,
                    cachedChargeRotations[i],
                    chargePoseWeight * chargeBoneWeights[i]);
        }
    }

    void HandleAttack()
    {
        if (isChargingAttack)
        {
            if (IsReloading || animator == null || IsChargeBlockedByBoost)
            {
                CancelChargeAttack(false);
                return;
            }

            float heldTime = Time.time - attackChargeStartTime;
            if (heldTime >= chargeCancelTime)
            {
                CancelChargeAttack(true);
                return;
            }

            if (!TitanKeybinds.GetKey(TitanKeybinds.Action.Attack))
            {
                ReleaseChargeAttack(heldTime);
            }
            return;
        }

        if (!TitanKeybinds.GetKeyDown(TitanKeybinds.Action.Attack))
            return;

        if (IsReloading || IsAttackBlockedByBoost)
            return;

        if (AOTProgression.MissionActive && AOTProgression.MissionBladeUsesRemaining <= 0)
        {
            string reloadPrompt = TitanKeybinds.Get(TitanKeybinds.Action.Reload) + " İLE YENİLE";
            if (AOTProgression.MissionReloadsRemaining <= 0)
                reloadPrompt = AOTSupplyStation.IsAnyInRange(transform)
                    ? "YAKIN İKMAL NOKTASINI KULLAN"
                    : "MANUEL RELOAD HAKKI KALMADI";
            ShowCombatNotice("KILIÇ BİTTİ  •  " + reloadPrompt, 2.2f);
            return;
        }

        if (isAttacking || animator == null)
            return;

        if (titanCombat == null)
            titanCombat = GetComponent<TitanCombat>();

        isChargingAttack = true;
        attackChargeStartTime = Time.time;
        EnsureChargePoseCached();
    }

    void ReleaseChargeAttack(float heldTime)
    {
        isChargingAttack = false;
        chargePoseWeight = 0f;

        float chargeRatio = Mathf.Clamp01(heldTime / Mathf.Max(0.1f, chargeDamageMaxTime));
        // Strong Preparation passive gates bonus damage; animation/timing stay identical for everyone.
        float damageMultiplier = AOTSkillSystem.GetChargeDamageMultiplier(chargeRatio);
        float startOffset = heldTime >= chargeEnterTransition ? chargeHoldNormalizedTime : 0f;
        StartAttackSwing(damageMultiplier, startOffset);
    }

    void CancelChargeAttack(bool showNotice)
    {
        isChargingAttack = false;
        if (!showNotice)
            chargePoseWeight = 0f;
        if (showNotice)
            ShowCombatNotice("VURUŞ İPTAL EDİLDİ", 1.2f);
    }

    void StartAttackSwing(float chargeMultiplier, float startNormalizedTime)
    {
        isAttacking = true;
        damageApplied = false;
        swingSoundPlayed = false;
        attackStartTime = Time.time;
        attackStartNormalizedTime = Mathf.Clamp01(startNormalizedTime);
        attackNormalizedTime = attackStartNormalizedTime;
        titanCombat?.BeginSwing();
        titanCombat?.SetChargeMultiplier(chargeMultiplier);
        if (titanCombat != null)
        {
            titanCombat.PlaySwingSound();
            swingSoundPlayed = true;
        }

        EnsureChargePoseCached();
        float speedMul = AOTSkillSystem.GetAttackSpeedDurationMultiplier();
        attackDuration = (cachedSwordAttackDuration > 0.05f ? cachedSwordAttackDuration : 0.85f) * speedMul;
        float remainingNormalized = Mathf.Clamp01(0.88f - attackNormalizedTime);
        attackUnlockTime = Time.time + attackDuration * remainingNormalized;
    }

    void FinishAttack()
    {
        if (!isAttacking)
            return;
        if (!swingSoundPlayed && titanCombat != null)
        {
            titanCombat.PlaySwingSound();
            swingSoundPlayed = true;
        }
        isAttacking = false;
    }

    void HandleManualReload()
    {
        bool pressed = TitanKeybinds.GetKeyDown(TitanKeybinds.Action.Reload);
        if (!AOTProgression.MissionActive || !pressed || IsReloading) return;
        if (AOTSupplyStation.IsAnyInRange(transform))
        {
            if (isStationReloading)
                return;
            if (AOTProgression.MissionSuppliesRemaining <= 0)
            {
                ShowCombatNotice("İKMAL HAKKI KALMADI", 2.2f);
                return;
            }
            if (!AOTSupplyStation.CanBeginReload(this) || odmController == null)
            {
                ShowCombatNotice("İKMAL İSTASYONUNA YAKLAŞ", 2.2f);
                return;
            }

            isStationReloading = true;
            stationReloadFinishTime = Time.time + 2f;
            combatNotice = string.Empty;
            odmController.SuspendForStationReload();
            PlayStationReloadSound();
            return;
        }
        int bladeCapacity = AOTProgression.GetBladeDurability();
        if (AOTProgression.MissionBladeUsesRemaining >= bladeCapacity)
        {
            ShowCombatNotice("KILIÇLAR ZATEN DOLU", 1.5f);
            return;
        }
        if (AOTProgression.MissionReloadsRemaining <= 0)
        {
            ShowCombatNotice("MANUEL RELOAD HAKKI KALMADI", 2.2f);
            return;
        }

        isReloading = true;
        combatNotice = string.Empty;
        float reloadTime = Mathf.Max(0.1f, manualReloadDuration * AOTSkillSystem.GetReloadDurationMultiplier());
        currentManualReloadDuration = reloadTime;
        manualReloadFinishTime = Time.time + reloadTime;
        PlayManualBladeReloadSound();
    }

    void UpdateManualReload()
    {
        if (!isReloading || Time.time < manualReloadFinishTime)
            return;

        isReloading = false;
        StopManualBladeReloadSound();
        if (AOTProgression.TryUseManualReload())
            ShowCombatNotice("KILIÇLAR HAZIR", 1.2f);
        else
            ShowCombatNotice("MANUEL RELOAD HAKKI KALMADI", 2.2f);
    }

    void TryAutoReloadIfEmpty()
    {
        if (!AOTSkillSystem.HasAutoReload || !AOTProgression.MissionActive)
            return;
        if (IsReloading || isAttacking || isChargingAttack || isDowned || isDead || isReviving)
            return;
        if (AOTProgression.MissionBladeUsesRemaining > 0 || AOTProgression.MissionReloadsRemaining <= 0)
            return;
        if (AOTSupplyStation.IsAnyInRange(transform))
            return;

        isReloading = true;
        combatNotice = string.Empty;
        float reloadTime = Mathf.Max(0.1f, manualReloadDuration * AOTSkillSystem.GetReloadDurationMultiplier());
        currentManualReloadDuration = reloadTime;
        manualReloadFinishTime = Time.time + reloadTime;
        PlayManualBladeReloadSound();
    }

    public void TriggerInstantBladeSwap()
    {
        isReloading = false;
        StopManualBladeReloadSound();
        AOTProgression.RefillBladesInstant();
        ShowCombatNotice("ACİL BIÇAK DEĞİŞİMİ", 1.4f);
    }

    void PlayStationReloadSound()
    {
        if (stationReloadClip == null)
            stationReloadClip = Resources.Load<AudioClip>("AOTAudio/Library/Anti-Personal Control Gear (Reloading)");
        if (stationReloadClip == null)
            return;

        if (reloadAudioSource == null)
        {
            reloadAudioSource = gameObject.AddComponent<AudioSource>();
            reloadAudioSource.playOnAwake = false;
            reloadAudioSource.loop = false;
            reloadAudioSource.spatialBlend = 0f;
        }

        reloadAudioSource.PlayOneShot(stationReloadClip, 0.7f);
    }

    void PlayManualBladeReloadSound()
    {
        if (manualBladeReloadClip == null)
            manualBladeReloadClip = Resources.Load<AudioClip>("AOTAudio/Library/BladeReloadCustom");
        if (manualBladeReloadClip == null)
            return;

        if (manualBladeReloadAudioSource == null)
        {
            manualBladeReloadAudioSource = gameObject.AddComponent<AudioSource>();
            manualBladeReloadAudioSource.playOnAwake = false;
            manualBladeReloadAudioSource.loop = false;
            manualBladeReloadAudioSource.spatialBlend = 0f;
        }

        manualBladeReloadAudioSource.Stop();
        manualBladeReloadAudioSource.clip = manualBladeReloadClip;
        manualBladeReloadAudioSource.volume = 0.7f;
        manualBladeReloadAudioSource.pitch = 1f;
        manualBladeReloadAudioSource.Play();
    }

    void StopManualBladeReloadSound()
    {
        if (manualBladeReloadAudioSource != null && manualBladeReloadAudioSource.isPlaying)
            manualBladeReloadAudioSource.Stop();
    }

    public void SetNetworkManualReloadState(bool reloading, float progress)
    {
        networkManualReloading = reloading;
        networkManualReloadProgress = Mathf.Clamp01(progress);
    }

    void InitializeReloadBones()
    {
        if (reloadBonesInitialized || animator == null)
            return;

        reloadBonesInitialized = true;
        reloadLeftUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        reloadLeftForearm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        reloadLeftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        reloadRightUpperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        reloadRightForearm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
        reloadRightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        reloadPelvis = animator.GetBoneTransform(HumanBodyBones.Hips);

        Transform[] allTransforms = animator.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < allTransforms.Length; i++)
        {
            Transform t = allTransforms[i];
            if (t == null) continue;
            string n = t.name;
            if (reloadLeftScabbard == null && n == "Point006")
                reloadLeftScabbard = t;
            else if (reloadRightScabbard == null && n == "Point002")
                reloadRightScabbard = t;
            else if (reloadLeftHiltBone == null && n == "L1")
                reloadLeftHiltBone = t;
            else if (reloadRightHiltBone == null && n == "R1")
                reloadRightHiltBone = t;
            else if (reloadLeftBladeBone == null && n == "L2")
                reloadLeftBladeBone = t;
            else if (reloadRightBladeBone == null && n == "R2")
                reloadRightBladeBone = t;
        }

        if (reloadLeftBladeBone != null)
        {
            reloadLeftBladeBaseLocalPos = reloadLeftBladeBone.localPosition;
            reloadLeftBladeBaseLocalScale = reloadLeftBladeBone.localScale;
        }
        if (reloadRightBladeBone != null)
        {
            reloadRightBladeBaseLocalPos = reloadRightBladeBone.localPosition;
            reloadRightBladeBaseLocalScale = reloadRightBladeBone.localScale;
        }

        reloadLeftScabbardAnchor = EnsureScabbardAnchor(reloadLeftScabbard, "ReloadScabbardAnchor_L");
        reloadRightScabbardAnchor = EnsureScabbardAnchor(reloadRightScabbard, "ReloadScabbardAnchor_R");
    }

    static Transform EnsureScabbardAnchor(Transform scabbardBone, string anchorName)
    {
        if (scabbardBone == null)
            return null;

        Transform existing = scabbardBone.Find(anchorName);
        if (existing != null)
            return existing;

        GameObject anchorObj = new GameObject(anchorName);
        Transform anchor = anchorObj.transform;
        anchor.SetParent(scabbardBone, false);
        anchor.localPosition = Vector3.zero;
        anchor.localRotation = Quaternion.identity;
        anchor.localScale = Vector3.one;
        return anchor;
    }

    void RestoreReloadBladeBones()
    {
        if (!reloadBladeVisualModified)
            return;

        if (reloadLeftBladeBone != null)
        {
            reloadLeftBladeBone.localPosition = reloadLeftBladeBaseLocalPos;
            reloadLeftBladeBone.localScale = reloadLeftBladeBaseLocalScale;
        }
        if (reloadRightBladeBone != null)
        {
            reloadRightBladeBone.localPosition = reloadRightBladeBaseLocalPos;
            reloadRightBladeBone.localScale = reloadRightBladeBaseLocalScale;
        }
        reloadBladeVisualModified = false;
    }

    static float Smooth01(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    void ApplyManualReloadPose()
    {
        bool active = !isDead && !isDowned && (networkRemoteVisualOnly ? networkManualReloading : isReloading);
        if (!active)
        {
            RestoreReloadBladeBones();
            return;
        }

        InitializeReloadBones();
        if (reloadLeftUpperArm == null && reloadRightUpperArm == null)
            return;

        float p = networkRemoteVisualOnly ? Mathf.Clamp01(networkManualReloadProgress) : ManualReloadNormalizedProgress;

        // Verified geometry from AoTWAErenYeager.blend (5_-ODM_1.0_0_0.007, 5_-SwordL/R_1.0_0_0.006):
        // - Hilts: L1 (990 verts) / R1 (997 verts) stay locked inside the hands at all times.
        // - Blades: L2 (15 verts) / R2 (15 verts), 0.835m long along L1->L2 / R1->R2.
        // - Scabbard boxes (0.853m long, outside thighs):
        //   Left  (Point006): mouth - boneHead = (0.0118, 0.0370, 0.2719), insertDir = (-0.0518, -0.1921, -0.9800)
        //   Right (Point002): mouth - boneHead = (-0.0093, 0.0370, 0.2719), insertDir = (0.0506, -0.1935, -0.9798)
        float armBlend;
        if (p < 0.18f)
            armBlend = Smooth01(p / 0.18f);
        else if (p > 0.82f)
            armBlend = 1f - Smooth01((p - 0.82f) / 0.18f);
        else
            armBlend = 1f;

        float wristAlignBlend;
        if (p < 0.10f)
            wristAlignBlend = 0f;
        else if (p < 0.26f)
            wristAlignBlend = Smooth01((p - 0.10f) / 0.16f);
        else if (p < 0.80f)
            wristAlignBlend = 1f;
        else
            wristAlignBlend = 1f - Smooth01((p - 0.80f) / 0.20f);

        // Build an orthonormal torso frame directly from the animated bones so
        // the upper body reloads cleanly while lower body continues Idle/Walk/Run/Slide/Flight.
        Transform root = animator != null ? animator.transform : transform;
        Vector3 pelvisPos = reloadPelvis != null ? reloadPelvis.position : root.position + root.up * 0.9408f;
        Vector3 shoulderMid = (reloadLeftUpperArm != null && reloadRightUpperArm != null)
            ? (reloadLeftUpperArm.position + reloadRightUpperArm.position) * 0.5f
            : pelvisPos + root.up * 0.4312f;

        Vector3 torsoRight = (reloadLeftUpperArm != null && reloadRightUpperArm != null)
            ? (reloadRightUpperArm.position - reloadLeftUpperArm.position)
            : root.right;
        if (torsoRight.sqrMagnitude < 0.0001f)
            torsoRight = root.right;
        torsoRight.Normalize();

        Vector3 torsoUp = shoulderMid - pelvisPos;
        if (torsoUp.sqrMagnitude < 0.0001f)
            torsoUp = root.up;
        torsoUp.Normalize();

        Vector3 torsoFwd = Vector3.Cross(torsoRight, torsoUp);
        if (torsoFwd.sqrMagnitude < 0.0001f)
            torsoFwd = root.forward;
        torsoFwd.Normalize();
        torsoUp = Vector3.Cross(torsoFwd, torsoRight).normalized;

        // Exact scabbard mouth anchors and insertion axes from 5_-ODM_1.0_0_0.007 mesh geometry:
        // - Front opening plate (Y = -0.30..-0.20): X = ±0.146..±0.224 (center X = ±0.185m),
        //   Z = 0.795..0.897 (center Z = 0.846m, i.e. -0.095m below pelvis at 0.941m), front mouth ~+0.250m.
        // Update the explicit child anchors (ReloadScabbardAnchor_L/R) so the mouth position and
        // insertion axis (+forward) are directly inspectable in the Hierarchy.
        Vector3 leftInsertDir = (-torsoRight * 0.052f - torsoUp * 0.192f - torsoFwd * 0.980f).normalized;
        Vector3 rightInsertDir = (torsoRight * 0.051f - torsoUp * 0.194f - torsoFwd * 0.980f).normalized;

        Vector3 leftMouthPelvis = pelvisPos - torsoRight * 0.185f - torsoUp * 0.095f + torsoFwd * 0.250f;
        Vector3 rightMouthPelvis = pelvisPos + torsoRight * 0.185f - torsoUp * 0.095f + torsoFwd * 0.250f;
        Vector3 leftMouth = reloadLeftScabbard != null
            ? Vector3.Lerp(leftMouthPelvis, reloadLeftScabbard.position + torsoRight * 0.0118f + torsoUp * 0.0370f + torsoFwd * 0.2719f, 0.5f)
            : leftMouthPelvis;
        Vector3 rightMouth = reloadRightScabbard != null
            ? Vector3.Lerp(rightMouthPelvis, reloadRightScabbard.position - torsoRight * 0.0093f + torsoUp * 0.0370f + torsoFwd * 0.2719f, 0.5f)
            : rightMouthPelvis;

        if (reloadLeftScabbardAnchor != null)
        {
            reloadLeftScabbardAnchor.position = leftMouth;
            reloadLeftScabbardAnchor.rotation = Quaternion.LookRotation(leftInsertDir, torsoUp);
        }
        if (reloadRightScabbardAnchor != null)
        {
            reloadRightScabbardAnchor.position = rightMouth;
            reloadRightScabbardAnchor.rotation = Quaternion.LookRotation(rightInsertDir, torsoUp);
        }

        // Exact mirror-symmetric 2.58s timeline driven by a single scalar insertDepth (0 = at mouth lead, 1 = fully inside).
        // 0.00 - 0.18: Approach mouth anchor along its axis (bladeScale = 1).
        // 0.18 - 0.26: Hold squarely aligned with insertDir right in front of the mouth (bladeScale = 1).
        // 0.26 - 0.46: Insert straight along +insertDir (insertDepth: 0 -> 1); blade disappears cleanly before d = 1.
        // 0.46 - 0.58: Fully hidden inside scabbard (insertDepth = 1, bladeScale = 0). No lateral or vertical jump.
        // 0.58 - 0.80: Draw straight back along -insertDir (insertDepth: 1 -> 0) — exact mirror inverse of insert.
        // 0.80 - 1.00: Release IK and return to combat-ready stance (bladeScale = 1).
        float insertDepth;
        if (p < 0.26f)
            insertDepth = 0f;
        else if (p < 0.46f)
            insertDepth = Smooth01((p - 0.26f) / 0.20f);
        else if (p < 0.58f)
            insertDepth = 1f;
        else if (p < 0.80f)
            insertDepth = 1f - Smooth01((p - 0.58f) / 0.22f);
        else
            insertDepth = 0f;

        // Distance of the blade base (L2/R2) in front of the scabbard mouth along -insertDir.
        // Reaches 0 exactly at full insertion (insertDepth = 1).
        float bladeBaseLead = Mathf.Lerp(0.18f, 0f, insertDepth);

        // Keep the blade completely hidden (scale 0) for the entire time the hands are back near/behind
        // the scabbard (0.12 - 0.86) so it never clips through the torso or pokes out the back.
        float bladeScale;
        if (p < 0.12f)
            bladeScale = 1f - Smooth01(p / 0.12f);
        else if (p <= 0.86f)
            bladeScale = 0f;
        else
            bladeScale = Smooth01((p - 0.86f) / 0.14f);

        // Solve IK FROM the blade base (L2/R2) back to the wrist so rotating the wrist never swings the blade off-axis.
        if (reloadLeftUpperArm != null && reloadLeftForearm != null && reloadLeftHand != null)
        {
            Vector3 leftBladeTarget = leftMouth - leftInsertDir * bladeBaseLead;
            Vector3 leftPole = reloadLeftUpperArm.position - torsoRight * 0.28f - torsoFwd * 0.24f - torsoUp * 0.18f;
            SolveArmForBladeBaseAndAxis(
                reloadLeftUpperArm, reloadLeftForearm, reloadLeftHand,
                reloadLeftHiltBone, reloadLeftBladeBone,
                leftBladeTarget, leftInsertDir, leftPole, torsoUp,
                armBlend, wristAlignBlend);
        }

        if (reloadRightUpperArm != null && reloadRightForearm != null && reloadRightHand != null)
        {
            Vector3 rightBladeTarget = rightMouth - rightInsertDir * bladeBaseLead;
            Vector3 rightPole = reloadRightUpperArm.position + torsoRight * 0.28f - torsoFwd * 0.24f - torsoUp * 0.18f;
            SolveArmForBladeBaseAndAxis(
                reloadRightUpperArm, reloadRightForearm, reloadRightHand,
                reloadRightHiltBone, reloadRightBladeBone,
                rightBladeTarget, rightInsertDir, rightPole, torsoUp,
                armBlend, wristAlignBlend);
        }

        // Keep blade base pinned to hilt socket (localPosition unchanged) and scale proportionally to 0 inside the scabbard.
        ApplyBladeOnlyReloadTransform(reloadLeftBladeBone, reloadLeftBladeBaseLocalPos, reloadLeftBladeBaseLocalScale, bladeScale);
        ApplyBladeOnlyReloadTransform(reloadRightBladeBone, reloadRightBladeBaseLocalPos, reloadRightBladeBaseLocalScale, bladeScale);
        reloadBladeVisualModified = true;
    }

    static void SolveArmForBladeBaseAndAxis(
        Transform upper, Transform fore, Transform hand,
        Transform hiltBone, Transform bladeBone,
        Vector3 targetBladeBaseWorld, Vector3 targetBladeDir,
        Vector3 poleWorld, Vector3 fallbackUp,
        float armWeight, float wristWeight)
    {
        if (upper == null || fore == null || hand == null || armWeight <= 0.001f)
            return;

        if (hiltBone == null || bladeBone == null)
        {
            SolveTwoBoneArmIK(upper, fore, hand, targetBladeBaseWorld, poleWorld, fallbackUp, armWeight);
            return;
        }

        // Two iterations eliminate the ~21.8cm wrist->L1->L2 arc offset caused by rotating the hand after IK.
        for (int iter = 0; iter < 2; iter++)
        {
            Quaternion origHandRot = hand.rotation;
            Vector3 curBladeDir = bladeBone.position - hiltBone.position;
            Quaternion desiredHandRot = origHandRot;
            if (curBladeDir.sqrMagnitude > 0.00001f)
            {
                curBladeDir.Normalize();
                Quaternion alignDelta = Quaternion.FromToRotation(curBladeDir, targetBladeDir);
                desiredHandRot = Quaternion.Slerp(origHandRot, alignDelta * origHandRot, wristWeight);
            }

            Vector3 localHandToBlade = Quaternion.Inverse(origHandRot) * (bladeBone.position - hand.position);
            Vector3 wristTarget = targetBladeBaseWorld - (desiredHandRot * localHandToBlade);
            SolveTwoBoneArmIK(upper, fore, hand, wristTarget, poleWorld, fallbackUp, armWeight);

            if (wristWeight > 0.001f)
            {
                Vector3 postBladeDir = bladeBone.position - hiltBone.position;
                if (postBladeDir.sqrMagnitude > 0.00001f)
                {
                    postBladeDir.Normalize();
                    Quaternion alignDelta = Quaternion.FromToRotation(postBladeDir, targetBladeDir);
                    hand.rotation = Quaternion.Slerp(hand.rotation, alignDelta * hand.rotation, wristWeight);
                }
            }
        }
    }

    static void ApplyBladeOnlyReloadTransform(Transform bladeBone, Vector3 baseLocalPos,
        Vector3 baseLocalScale, float scaleFactor)
    {
        if (bladeBone == null)
            return;

        bladeBone.localPosition = baseLocalPos;
        float clamped = Mathf.Clamp01(scaleFactor);
        bladeBone.localScale = baseLocalScale * clamped;
    }

    static void SolveTwoBoneArmIK(Transform upper, Transform fore, Transform hand,
        Vector3 targetWorld, Vector3 poleWorld, Vector3 fallbackUp, float weight)
    {
        if (upper == null || fore == null || hand == null || weight <= 0.001f)
            return;

        Vector3 upperPos = upper.position;
        Vector3 forePos = fore.position;
        Vector3 handPos = hand.position;

        float len1 = Vector3.Distance(upperPos, forePos);
        float len2 = Vector3.Distance(forePos, handPos);
        if (len1 < 0.001f || len2 < 0.001f)
            return;

        Vector3 toTarget = targetWorld - upperPos;
        float maxReach = Mathf.Max(0.05f, (len1 + len2) - 0.005f);
        float minReach = Mathf.Max(0.04f, Mathf.Abs(len1 - len2) + 0.005f);
        float dist = Mathf.Clamp(toTarget.magnitude, minReach, maxReach);
        Vector3 dir = toTarget.sqrMagnitude > 0.00001f ? toTarget.normalized : (handPos - upperPos).normalized;

        Vector3 poleDir = poleWorld - upperPos;
        Vector3 bendNormal = Vector3.Cross(dir, poleDir);
        if (bendNormal.sqrMagnitude < 0.00001f)
            bendNormal = Vector3.Cross(dir, fallbackUp);
        if (bendNormal.sqrMagnitude < 0.00001f)
            return;
        bendNormal.Normalize();

        float cosAngle = Mathf.Clamp((len1 * len1 + dist * dist - len2 * len2) / (2f * len1 * dist), -1f, 1f);
        float angle = Mathf.Acos(cosAngle) * Mathf.Rad2Deg;
        Vector3 desiredUpperDir = Quaternion.AngleAxis(angle, bendNormal) * dir;
        Vector3 desiredElbowPos = upperPos + desiredUpperDir * len1;
        Vector3 desiredForeDir = (upperPos + dir * dist - desiredElbowPos).normalized;

        Quaternion origUpperRot = upper.rotation;
        Vector3 curUpperDir = (forePos - upperPos).normalized;
        Quaternion targetUpperRot = Quaternion.FromToRotation(curUpperDir, desiredUpperDir) * origUpperRot;
        upper.rotation = Quaternion.Slerp(origUpperRot, targetUpperRot, weight);

        Vector3 updatedForePos = fore.position;
        Vector3 updatedHandPos = hand.position;
        Vector3 curForeDir = (updatedHandPos - updatedForePos).normalized;
        Quaternion postUpperForeRot = fore.rotation;
        Quaternion targetForeRot = Quaternion.FromToRotation(curForeDir, desiredForeDir) * postUpperForeRot;
        fore.rotation = Quaternion.Slerp(postUpperForeRot, targetForeRot, weight);
    }

    bool UpdateStationReload()
    {
        if (!isStationReloading || Time.time < stationReloadFinishTime)
            return isStationReloading;

        isStationReloading = false;
        if (AOTSupplyStation.CompleteReload(this, odmController))
        {
            ApplyStationReloadHealing();
            ShowCombatNotice("İKMAL TAMAMLANDI", 1.2f);
        }
        else
        {
            ShowCombatNotice("İKMAL BAŞARISIZ", 2.2f);
        }
        return true;
    }

    void ApplyStationReloadHealing()
    {
        if (AOTMultiplayer.IsConnected)
        {
            AOTNetworkPlayer netPlayer = GetComponent<AOTNetworkPlayer>();
            if (netPlayer != null && netPlayer.IsSpawned && netPlayer.IsOwner)
                netPlayer.NotifyStationReloadCompleted(AOTSkillSystem.HasSupplyHeal);
            return;
        }

        // Solo: Blouse (+50%) and SupplyHeal (+25%) stack cleanly up to 75% max HP.
        float healPct = 0f;
        if (AOTFamilySystem.IsActiveFamily(AOTFamilyId.Blouse)) healPct += 0.50f;
        if (AOTSkillSystem.HasSupplyHeal) healPct += AOTSkillSystem.SupplyHealPercent;
        if (healPct > 0f)
            Heal(Mathf.Max(1, Mathf.RoundToInt(maxHealth * healPct)));
    }

    void ShowCombatNotice(string message, float duration)
    {
        combatNotice = message;
        combatNoticeExpiresAt = Time.unscaledTime + Mathf.Max(0.1f, duration);
    }

    public void StopAutomaticJump()
    {
        verticalVelocity = -2f;
    }

    public void SetDownedState(bool downed)
    {
        isDowned = downed;
        if (downed)
        {
            CancelChargeAttack(false);
            isAttacking = false;
            isReloading = false;
            isStationReloading = false;
            verticalVelocity = 0f;
            if (odmController != null) odmController.StopAllODM();
            if (animator != null) animator.SetFloat(SpeedHash, 0f);
        }
    }

    public void SetRevivingState(bool reviving)
    {
        isReviving = reviving;
        if (reviving)
        {
            CancelChargeAttack(false);
            isAttacking = false;
            isReloading = false;
            isStationReloading = false;
            verticalVelocity = 0f;
            if (odmController != null) odmController.StopAllODM();
            if (animator != null) animator.SetFloat(SpeedHash, 0f);
        }
    }

    public void ReviveFromDowned(int restoredHealth)
    {
        isDowned = false;
        isDead = false;
        currentHealth = Mathf.Clamp(restoredHealth, 1, maxHealth);
        verticalVelocity = 0f;
    }

    public void TriggerSideBoostSpin(int direction, float duration)
    {
        // -3 = A left AOTR inverted diagonal flip, +3 = D right AOTR inverted diagonal flip
        // -1 = left side flip, 1 = right/forward barrel roll, 2 = backward backflip
        // All spins use the exact same working ODMFlight animation and torso-center pivot
        // (no separate Animator state switch, no Humanoid root jump).
        if (direction == -3 || direction == 3 || direction == 2)
            spinDirection = direction;
        else
            spinDirection = direction < 0 ? -1 : 1;

        spinDuration = Mathf.Max(0.2f, duration);
        spinTimer = spinDuration;
        hasSpinPivot = false;
        flightPoseWeight = 1f;
        freefallPoseWeight = 0f;

        // Force every boost spin to enter the exact same ODMFlight pose quickly so
        // boosts started from Jumping, RunningSlide, Idle, or Run match the airborne look.
        // Force every boost spin straight into ODMFlight immediately (no blend from Jumping)
        // and evaluate it right away so LateUpdate reads clean ODMFlight bones for the spin pivot.
        if (animator != null && animator.runtimeAnimatorController != null && !isAttacking)
        {
            AnimatorStateInfo curr = animator.GetCurrentAnimatorStateInfo(0);
            bool alreadyInFlight = curr.IsName("ODMFlight") &&
                (!animator.IsInTransition(0) || animator.GetNextAnimatorStateInfo(0).IsName("ODMFlight"));
            if (!alreadyInFlight)
            {
                animator.Play(ODMFlightHash, 0, 0f);
                animator.Update(0f);
            }
        }
    }

    public void CancelSideBoostSpin()
    {
        spinTimer = 0f;
        hasSpinPivot = false;
        sideFlipTimer = 0f;
    }

    void UpdateProceduralVisuals()
    {
        Transform visual = animator != null && animator.transform != transform ? animator.transform : null;
        if (visual == null) return;

        if (!visualBaseCaptured)
        {
            visualBaseLocalPosition = visual.localPosition;
            visualBaseLocalRotation = visual.localRotation;
            visualBaseCaptured = true;
        }

        float dt = Time.deltaTime;
        if (sideFlipTimer > 0f)
        {
            sideFlipTimer = Mathf.Max(0f, sideFlipTimer - dt);
            if (sideFlipTimer <= 0f && animator != null)
                animator.SetBool(IsSideFlippingHash, false);
        }
        bool lyingDown = isDowned || isDead;
        downedPoseBlend = Mathf.MoveTowards(downedPoseBlend, lyingDown ? 1f : 0f, dt * 6f);
        revivePoseBlend = Mathf.MoveTowards(revivePoseBlend, !lyingDown && isReviving ? 1f : 0f, dt * 7f);
        bool slideLiftActive = !isDowned && !isReviving && !isDead && IsInRunningSlideVisualState();
        slideVisualLiftBlend = Mathf.MoveTowards(slideVisualLiftBlend, slideLiftActive ? 1f : 0f, dt * (slideLiftActive ? 30f : 9f));

        Quaternion rotationOffset = Quaternion.identity;
        Vector3 positionOffset = Vector3.zero;
        if (slideVisualLiftBlend > 0.001f)
        {
            float easedSlideLift = slideVisualLiftBlend * slideVisualLiftBlend * (3f - 2f * slideVisualLiftBlend);
            positionOffset += Vector3.up * (slideVisualVerticalOffset * easedSlideLift);
        }

        // Steady AOTR-style horizontal flight posture (straight, banked right, banked left)
        // combined with any active flip around the character's fixed local center of mass.
        Quaternion centerRot = Quaternion.identity;
        bool applyCenterPivot = false;

        float rawFlightBlend = (!isDowned && !isReviving && !isDead)
            ? flightPoseWeight * flightPoseWeight * (3f - 2f * flightPoseWeight)
            : 0f;
        float flightLift = 0f;
        if (rawFlightBlend > 0.001f && !useProceduralFlightPose && Mathf.Abs(flightModelVerticalOffset) > 0.001f)
        {
            flightLift = flightModelVerticalOffset * rawFlightBlend;
            positionOffset += Vector3.up * flightLift;
        }

        float flightBlend = useProceduralFlightPose ? rawFlightBlend : 0f;
        if (flightBlend > 0.001f)
        {
            float flightPitch = 40f * flightBlend;
            float flightRoll = -18f * flightLateral * flightBlend;
            float flightYaw = 8f * flightLateral * flightBlend;
            Quaternion flightRot = Quaternion.AngleAxis(flightYaw, Vector3.up) *
                                   Quaternion.AngleAxis(flightRoll, Vector3.forward) *
                                   Quaternion.AngleAxis(flightPitch, Vector3.right);
            centerRot = flightRot * centerRot;
            applyCenterPivot = true;
        }
        else if (freefallPoseWeight > 0.001f && !isDowned && !isReviving && !isDead)
        {
            float ffBlend = freefallPoseWeight * freefallPoseWeight * (3f - 2f * freefallPoseWeight);
            float ffPitch = freefallPitchDegrees * ffBlend;
            centerRot = Quaternion.AngleAxis(ffPitch, Vector3.right) * centerRot;
            applyCenterPivot = true;
        }

        if (spinTimer > 0f && !isDowned)
        {
            if (!hasSpinPivot)
            {
                // Measure torso center in clean, unrotated, unlifted visual base space so a previous frame's
                // freefall pitch, hook yaw, slide offset, or spin never shifts the measured bone pivot.
                visual.localPosition = visualBaseLocalPosition;
                visual.localRotation = visualBaseLocalRotation;

                Vector3 baseCenter = visualBaseLocalPosition + new Vector3(0f, 0.95f, 0f);
                if (animator != null && animator.isHuman && visual.parent != null)
                {
                    Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                    Transform chest = animator.GetBoneTransform(HumanBodyBones.Chest);
                    if (hips != null && chest != null)
                        baseCenter = visual.parent.InverseTransformPoint((hips.position + chest.position) * 0.5f);
                    else if (hips != null)
                        baseCenter = visual.parent.InverseTransformPoint(hips.position);
                }
                spinPivotInParent = baseCenter;
                hasSpinPivot = true;
            }

            spinTimer = Mathf.Max(0f, spinTimer - dt);
            float progress = 1f - Mathf.Clamp01(spinTimer / Mathf.Max(0.01f, spinDuration));
            float eased = progress * progress * (3f - 2f * progress);
            Quaternion spinRot;
            if (spinDirection == -3 || spinDirection == 3)
            {
                // AOTR diagonal inverted 360 flip (head straight down, feet straight UP at 50%;
                // strong X+Z mix so it is clearly distinct from Space's Z-only roll and S's X-only backflip)
                float s = spinDirection > 0 ? 1f : -1f;
                Vector3 diagAxis = new Vector3(0.68f, 0.0f, -0.73f * s).normalized;
                spinRot = Quaternion.AngleAxis(eased * 360f, diagAxis);
            }
            else if (spinDirection == 2)
            {
                // S double-tap backward 360 backflip around parent X (untouched)
                spinRot = Quaternion.AngleAxis(-eased * 360f, Vector3.right);
            }
            else
            {
                // Space forward boost / legacy barrel roll around parent Z (untouched)
                spinRot = Quaternion.AngleAxis(eased * 360f * (-spinDirection), Vector3.forward);
            }
            centerRot = spinRot * centerRot;
            applyCenterPivot = true;
        }
        else
        {
            hasSpinPivot = false;
        }

        if (applyCenterPivot)
        {
            Vector3 liftedBasePos = visualBaseLocalPosition + Vector3.up * flightLift;
            Vector3 pivotInParent = (hasSpinPivot ? spinPivotInParent : visualBaseLocalPosition + new Vector3(0f, 0.95f, 0f)) +
                                    Vector3.up * flightLift;
            Vector3 offsetFromPivot = liftedBasePos - pivotInParent;
            rotationOffset = Quaternion.Inverse(visualBaseLocalRotation) * centerRot * visualBaseLocalRotation * rotationOffset;
            positionOffset = (pivotInParent + centerRot * offsetFromPivot) - visualBaseLocalPosition;
        }

        if (downedPoseBlend > 0.001f)
        {
            float easedDown = downedPoseBlend * downedPoseBlend * (3f - 2f * downedPoseBlend);
            // Lay supine (-88 deg around X = face up) and lift slightly so the back and limbs
            // rest on top of the ground instead of sinking into the floor.
            rotationOffset = Quaternion.AngleAxis(-88f * easedDown, Vector3.right) * rotationOffset;
            positionOffset += Vector3.up * (0.14f * easedDown);
        }
        else if (revivePoseBlend > 0.001f)
        {
            float easedRevive = revivePoseBlend * revivePoseBlend * (3f - 2f * revivePoseBlend);
            rotationOffset = Quaternion.AngleAxis(24f * easedRevive, Vector3.right) * rotationOffset;
            positionOffset += Vector3.down * (0.28f * easedRevive);
        }

        float targetHookYaw = 0f;
        if (odmController != null && odmController.IsGrappling && !isDowned && !isReviving && !isDead &&
            odmController.TryGetActiveHookFocusPoint(out Vector3 hookFocusPoint))
        {
            Vector3 flatToHook = hookFocusPoint - transform.position;
            flatToHook.y = 0f;
            Vector3 flatForward = transform.forward;
            flatForward.y = 0f;
            if (flatToHook.sqrMagnitude > 0.1225f && flatForward.sqrMagnitude > 0.0001f)
                targetHookYaw = Vector3.SignedAngle(flatForward, flatToHook, Vector3.up);
        }
        float yawSpeed = Mathf.Abs(targetHookYaw) > 0.1f ? 420f : 360f;
        hookFacingYawOffset = Mathf.MoveTowardsAngle(hookFacingYawOffset, targetHookYaw, dt * yawSpeed);
        if (Mathf.Abs(hookFacingYawOffset) > 0.05f)
        {
            Quaternion hookYawRot = Quaternion.AngleAxis(hookFacingYawOffset, Vector3.up);
            rotationOffset = Quaternion.Inverse(visualBaseLocalRotation) * hookYawRot * visualBaseLocalRotation * rotationOffset;
        }

        visual.localRotation = visualBaseLocalRotation * rotationOffset;
        visual.localPosition = visualBaseLocalPosition + positionOffset;
    }

    AOTFamilyId GetEffectiveFamily()
    {
        if (AOTMultiplayer.IsConnected)
        {
            AOTNetworkPlayer netPlayer = GetComponent<AOTNetworkPlayer>();
            if (netPlayer != null && netPlayer.IsSpawned)
                return (AOTFamilyId)netPlayer.SelectedFamily.Value;
        }
        return AOTFamilySystem.SelectedFamily;
    }

    public void TakeDamage(int damage)
    {
        TakeDamage(damage, null);
    }

    public void TakeDamage(int damage, TitanHealth attackerTitan)
    {
        if (isDead || isDowned || damage <= 0)
            return;

        AOTFamilyId family = GetEffectiveFamily();
        int finalDamage = damage;

        // Reiss passive: -50% incoming damage while HP is between 30% and 50% inclusive.
        if (family == AOTFamilyId.Reiss && maxHealth > 0)
        {
            float hpRatio = currentHealth / (float)maxHealth;
            if (hpRatio >= 0.30f && hpRatio <= 0.50f)
                finalDamage = Mathf.Max(1, Mathf.RoundToInt(damage * 0.5f));
        }

        int actualDamage = Mathf.Min(finalDamage, currentHealth);
        currentHealth = Mathf.Clamp(currentHealth - finalDamage, 0, maxHealth);
        if (actualDamage > 0 && !networkRemoteVisualOnly)
        {
            AOTDamageScreenFX dmgFx = GetComponent<AOTDamageScreenFX>();
            if (dmgFx == null) dmgFx = gameObject.AddComponent<AOTDamageScreenFX>();
            dmgFx.Initialize(this, true);
            dmgFx.TriggerHitFlash(actualDamage, maxHealth);
        }
        AOTProgression.RecordPlayerDamage(actualDamage);
        if (actualDamage > 0 && AOTMultiplayer.IsConnected)
        {
            AOTNetworkPlayer dmgNetPlayer = GetComponent<AOTNetworkPlayer>();
            if (dmgNetPlayer != null && dmgNetPlayer.IsSpawned)
                dmgNetPlayer.NotifyDamageTakenForObjectives();
        }

        // Leonhart passive: reflect 5% of incoming Titan damage back to the attacker (non-recursive).
        if (family == AOTFamilyId.Leonhart && attackerTitan != null && actualDamage > 0)
        {
            float reflected = Mathf.Max(0.1f, actualDamage * 0.05f);
            attackerTitan.ApplyReflectedDamage(reflected);
        }

        if (currentHealth <= 0)
        {
            if (AOTMultiplayer.IsConnected)
            {
                AOTNetworkPlayer netPlayer = GetComponent<AOTNetworkPlayer>();
                if (netPlayer != null && netPlayer.IsSpawned)
                {
                    netPlayer.NotifyDownedFromDamage();
                    return;
                }
            }

            // Solo Braun passive: prevent lethal damage once per mission, keep 50% HP without going down.
            if (family == AOTFamilyId.Braun && !AOTFamilySystem.BraunUsedThisMission)
            {
                AOTFamilySystem.MarkBraunUsed();
                currentHealth = Mathf.Clamp(Mathf.RoundToInt(maxHealth * 0.50f), 1, maxHealth);
                ShowCombatNotice("BRAUN: SON DİRENİŞ!", 2.2f);
                return;
            }

            // Solo Yeager passive: auto-revive once per mission with 100% HP, gas, and blades.
            if (family == AOTFamilyId.Yeager && !AOTFamilySystem.YeagerUsedThisMission)
            {
                AOTFamilySystem.MarkYeagerUsed();
                ReviveFromDowned(maxHealth);
                if (odmController != null) odmController.RefillGas();
                AOTProgression.RefillBladesInstant();
                ShowCombatNotice("YEAGER: OTOMATİK DİRİLİŞ!", 2.4f);
                return;
            }

            // Solo Smith passive: once per mission, save from mission failure with 50% HP.
            if (family == AOTFamilyId.Smith && !AOTFamilySystem.SmithUsedThisMission)
            {
                AOTFamilySystem.MarkSmithUsed();
                ReviveFromDowned(Mathf.Max(1, Mathf.RoundToInt(maxHealth * 0.50f)));
                ShowCombatNotice("SMITH: SON UMUT!", 2.4f);
                return;
            }

            Die();
        }
    }

    public int Heal(int amount)
    {
        if (isDead || isDowned || amount <= 0 || currentHealth >= maxHealth)
            return 0;

        int previousHealth = currentHealth;
        currentHealth = Mathf.Clamp(currentHealth + amount, 0, maxHealth);
        return currentHealth - previousHealth;
    }

    public void Die()
    {
        if (isDead)
            return;
        isDead = true;
        isDowned = false;
        isReviving = false;
        AOTProgression.RecordPlayerDeath();
        CancelChargeAttack(false);
        isAttacking = false;
        isReloading = false;
        isStationReloading = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }
}
