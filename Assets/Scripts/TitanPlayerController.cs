using UnityEngine;

[RequireComponent(typeof(CharacterController))]
public class TitanPlayerController : MonoBehaviour
{
    [Header("References")]
    public Transform cameraPivot;
    public Animator animator;
    public TitanODMController odmController;
    public TitanCombat titanCombat;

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
    [Min(0.1f)] public float manualReloadDuration = 1f;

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
    private AudioSource reloadAudioSource;
    private AudioClip stationReloadClip;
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
        if (Time.timeScale == 0f || isDead || isDowned || isReviving || (AOTMultiplayer.IsConnected && TitanPauseMenu.IsLocalPaused))
            return;

        Look();
        UpdateManualReload();
        if (UpdateStationReload())
            return;
        UpdateGroundSlideState();
        Move();
        UpdateGroundSlideState();
        HandleAttack();
        HandleManualReload();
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
        UpdateProceduralVisuals();
        LockSlideHipsInPlace();
        ApplyUpperBodyAttackAndChargePose();

        if (isAttacking && !isChargingAttack && animator != null)
        {
            const float hitWindowStart = 0.5f;
            float hitWindowEnd = Mathf.Clamp01(hitWindowStart + damageWindowHalfWidth);
            if (!damageApplied && attackNormalizedTime >= hitWindowStart && attackNormalizedTime <= hitWindowEnd)
            {
                damageApplied = titanCombat != null && titanCombat.Attack();
            }

            bool strikeWindowEnded = attackNormalizedTime > hitWindowEnd;
            if (!damageApplied && !swingSoundPlayed && strikeWindowEnded && titanCombat != null)
            {
                titanCombat.PlaySwingSound();
                swingSoundPlayed = true;
            }

            if (attackNormalizedTime >= 0.88f ||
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
        float blendDuration = IsGroundSliding ? 0.03f : Mathf.Max(0.35f, flightPoseTransitionDuration);
        flightPoseWeight = Mathf.MoveTowards(flightPoseWeight,
            wantsFlightPose ? 1f : 0f, Time.deltaTime / blendDuration);

        float lateralTarget = wantsFlightPose
            ? (networkRemoteVisualOnly ? networkFlightLateral : odmController.FlightLateralInput)
            : 0f;
        flightLateral = Mathf.SmoothDamp(flightLateral, lateralTarget,
            ref flightLateralVelocity, Mathf.Max(0.01f, flightLateralResponse));

        if (animator != null && animator.runtimeAnimatorController != null)
        {
            if (hasIsFlyingParam)
                animator.SetBool(IsFlyingHash, wantsFlightPose);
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
    public void SetNetworkRemoteVisualOnly(bool enabled, bool flying, float lateral)
    {
        bool wasRemoteVisualOnly = networkRemoteVisualOnly;
        networkRemoteVisualOnly = enabled;
        networkFlightPose = flying;
        networkFlightLateral = Mathf.Clamp(lateral, -1f, 1f);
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

        cameraPitch = Mathf.Clamp(cameraPitch, -50f, 85f);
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
            verticalVelocity = -2f;

        bool odmMovementActive = odmController != null &&
            (odmController.IsGrappling || odmController.IsBoosting || odmController.IsFlightPoseActive);
        if (grounded && jumpPressed && !odmMovementActive)
        {
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            if (animator != null && !isAttacking)
                animator.Play("Jumping", 0, 0f);
        }

        verticalVelocity += gravity * Time.deltaTime;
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
        return HasGroundBelow(feet + rightOffset, 0.18f) ||
               HasGroundBelow(feet - rightOffset, 0.18f) ||
               HasGroundBelow(feet + forwardOffset, 0.18f) ||
               HasGroundBelow(feet - forwardOffset, 0.18f);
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
        if (isAttacking && !isChargingAttack && animator != null && !isDead && !isDowned)
        {
            EnsureChargePoseCached();
            float dur = Mathf.Max(0.05f, attackDuration);
            attackNormalizedTime += Time.deltaTime / dur;

            float blendIn = attackStartNormalizedTime > 0f
                ? 1f
                : Mathf.Clamp01((Time.time - attackStartTime) / 0.06f);
            float blendOut = attackNormalizedTime > 0.78f
                ? Mathf.Clamp01((0.88f - attackNormalizedTime) / 0.10f)
                : 1f;
            float slashWeight = blendIn * blendOut;

            if (slashWeight > 0.001f && chargePoseCached && chargeUpperBones != null)
            {
                SampleUpperBodyFromSwordAttack(Mathf.Clamp01(attackNormalizedTime), sampledAttackRotations);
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

        float targetWeight = isChargingAttack && !isDead && !isDowned ? 1f : 0f;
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
        float damageMultiplier = Mathf.Lerp(1f, Mathf.Max(1f, chargeMaxDamageMultiplier), chargeRatio);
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
        if (!damageApplied && !swingSoundPlayed && titanCombat != null)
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
        manualReloadFinishTime = Time.time + reloadTime;
    }

    void UpdateManualReload()
    {
        if (!isReloading || Time.time < manualReloadFinishTime)
            return;

        isReloading = false;
        if (AOTProgression.TryUseManualReload())
            ShowCombatNotice("KILIÇLAR HAZIR", 1.2f);
        else
            ShowCombatNotice("MANUEL RELOAD HAKKI KALMADI", 2.2f);
    }

    public void TriggerInstantBladeSwap()
    {
        isReloading = false;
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

    bool UpdateStationReload()
    {
        if (!isStationReloading || Time.time < stationReloadFinishTime)
            return isStationReloading;

        isStationReloading = false;
        if (AOTSupplyStation.CompleteReload(this, odmController))
            ShowCombatNotice("İKMAL TAMAMLANDI", 1.2f);
        else
            ShowCombatNotice("İKMAL BAŞARISIZ", 2.2f);
        return true;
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
        downedPoseBlend = Mathf.MoveTowards(downedPoseBlend, isDowned ? 1f : 0f, dt * 6f);
        revivePoseBlend = Mathf.MoveTowards(revivePoseBlend, !isDowned && isReviving ? 1f : 0f, dt * 7f);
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

        if (spinTimer > 0f && !isDowned)
        {
            if (!hasSpinPivot)
            {
                // Measure torso center in unlifted parent space so flightLift is never double-added.
                float currentAppliedLift = visual.localPosition.y - visualBaseLocalPosition.y;
                Vector3 baseCenter = visualBaseLocalPosition + new Vector3(0f, 0.95f, 0f);
                if (animator != null && animator.isHuman && visual.parent != null)
                {
                    Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                    Transform chest = animator.GetBoneTransform(HumanBodyBones.Chest);
                    if (hips != null && chest != null)
                        baseCenter = visual.parent.InverseTransformPoint((hips.position + chest.position) * 0.5f) - Vector3.up * currentAppliedLift;
                    else if (hips != null)
                        baseCenter = visual.parent.InverseTransformPoint(hips.position) - Vector3.up * currentAppliedLift;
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
            rotationOffset = Quaternion.AngleAxis(82f * easedDown, Vector3.right) * rotationOffset;
            positionOffset += Vector3.down * (0.45f * easedDown);
        }
        else if (revivePoseBlend > 0.001f)
        {
            float easedRevive = revivePoseBlend * revivePoseBlend * (3f - 2f * revivePoseBlend);
            rotationOffset = Quaternion.AngleAxis(24f * easedRevive, Vector3.right) * rotationOffset;
            positionOffset += Vector3.down * (0.28f * easedRevive);
        }

        visual.localRotation = visualBaseLocalRotation * rotationOffset;
        visual.localPosition = visualBaseLocalPosition + positionOffset;
    }

    public void TakeDamage(int damage)
    {
        if (isDead || isDowned || damage <= 0)
            return;
        int actualDamage = Mathf.Min(damage, currentHealth);
        currentHealth -= damage;
        currentHealth = Mathf.Clamp(currentHealth, 0, maxHealth);
        AOTProgression.RecordPlayerDamage(actualDamage);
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
            Die();
        }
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
