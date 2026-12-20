using UnityEngine;
using System;

// Shared audio identifiers live beside the existing ODM controller so projects
// that refresh this established script immediately can resolve every callsite.
public enum AOTSoundEvent { SwordSwing, TitanImpact, HookFire, HookRelease, GasRelease, Boost, TitanGrowl, DistrictWind }

[RequireComponent(typeof(CharacterController))]
public class TitanODMController : MonoBehaviour
{
    [Header("References")]
    public Camera playerCamera;
    public TitanPlayerController playerController;

    [Header("ODM Settings")]
    public float hookRange = 100f;
    public float pullSpeed = 40f;
    public float stopDistance = 0.15f;
    public float acceleration = 35f;
    public float steeringStrength = 3f;
    public float momentumDamping = 20f;

    [Header("ODM Boost")]
    public float spaceBoostMultiplier = 3.5f;
    public float boostAcceleration = 70f;

    [Header("Gas")]
    [Min(0f)] public float gasDrainPerMeter = 0.035f;
    public float GasCapacity { get; private set; }
    public float CurrentGas { get; private set; }
    public float GasPercent => GasCapacity > 0f ? Mathf.Clamp01(CurrentGas / GasCapacity) : 0f;
    public float BoostGasCoefficient => AOTProgression.GetBoostGasCoefficient();
    public float EffectiveHookRange => hookRange * AOTProgression.GetHookRangeMultiplier();

    [Header("Back Jump - double tap S / mobile joystick backward")]
    public float doubleSPressWindow = 0.3f;
    public float backJumpDistance = 12f;
    public float backJumpHeight = 1.5f;
    public float backJumpDuration = 0.4f;
    public float backJumpCooldown = 1f;

    [Header("Forward Boost - double tap Space / mobile jump")]
    public float doubleSpacePressWindow = 0.3f;
    public float forwardBoostDistance = 26f;
    public float forwardBoostHeight = 0.5f;
    public float forwardBoostDuration = 0.55f;
    public float forwardBoostSpinDuration = 0.38f;
    public float forwardBoostCooldown = 1f;

    [Header("Side Jump - double tap A / D or mobile joystick")]
    public float sideJumpDistance = 8f;
    public float sideJumpHeight = 0.5f;
    public float sideJumpDuration = 0.14f;
    public float sideJumpCooldown = 1f;

    [Header("Aim")]
    public bool showCrosshair = true;
    public float crosshairSize = 8f;
    public float crosshairThickness = 2f;

    [Header("ODM Visuals")]
    public Transform leftHookOrigin;
    public Transform rightHookOrigin;
    [Min(0f)] public float hookReleaseCooldown = 0.25f;

    [Header("Cable")]
    public float cableWidth = 0.035f;

    [Header("Audio (optional clips; generated fallbacks used when empty)")]
    public AudioClip hookFireClip;
    public AudioClip hookReleaseClip;
    public AudioClip gasReleaseClip;
    public AudioClip boostClip;

    private CharacterController characterController;
    private TitanMobileControls mobileControls;

    private bool leftHookActive;
    private bool rightHookActive;
    private Transform leftHookTarget;
    private Transform rightHookTarget;
    private Vector3 leftHookPoint;
    private Vector3 rightHookPoint;
    private Vector3 leftLocalPoint;
    private Vector3 rightLocalPoint;
    private Vector3 odmVelocity;
    private float leftHookNextFireTime;
    private float rightHookNextFireTime;

    private float lastSPressTime = -1f;
    private float lastAPressTime = -1f;
    private float lastDPressTime = -1f;
    private float lastSpacePressTime = -1f;

    private float backJumpTimer;
    private float backJumpCooldownTimer;
    private Vector3 backJumpDirection;
    private float backJumpDistanceTravelled;
    private float backJumpPreviousProgress;

    private float forwardBoostTimer;
    private float forwardBoostCooldownTimer;
    private Vector3 forwardBoostDirection;
    private float forwardBoostDistanceTravelled;
    private float forwardBoostPreviousProgress;

    private float sideJumpTimer;
    private float sideJumpCooldownTimer;
    private Vector3 sideJumpDirection;
    private float sideJumpDistanceTravelled;
    private float sideJumpPreviousProgress;
    private float activeSideJumpDistance;
    private float activeSideJumpHeight;

    private LineRenderer leftCable;
    private LineRenderer rightCable;
    private Texture2D crosshairTexture;
    private readonly RaycastHit[] hookQueryHits = new RaycastHit[48];
    private bool leftHookAvailable;
    private bool rightHookAvailable;
    private float rightHookTargetDistance;
    private float nextHookQueryTime;
    private AudioSource odmAudioSource;
    private AudioSource gasFlowAudioSource;
    private AudioSource boostAudioSource;
    private AudioClip normalBoostAudioClip;
    private AudioClip doubleTapBoostAudioClip;
    private float suppressNormalBoostSoundUntil;
    private bool gasFlowRequested;
    private float gasFlowVolume;

    private bool IsMobile => Application.isMobilePlatform;

    public bool IsGrappling => leftHookActive || rightHookActive;
    public bool IsBoosting { get; private set; }
    public int SideBoostSpinCounter { get; private set; }
    public int SideBoostSpinDirection { get; private set; }
    public float SideJumpVisualDuration => Mathf.Max(sideJumpDuration, 0.36f);
    public bool IsFlightPoseActive
    {
        get
        {
            if (characterController == null || characterController.isGrounded)
                return false;

            return IsGrappling || IsBoosting || backJumpTimer > 0f ||
                   forwardBoostTimer > 0f || sideJumpTimer > 0f || odmVelocity.sqrMagnitude > 36f;
        }
    }

    public float FlightLateralInput
    {
        get
        {
            if (sideJumpTimer > 0f && sideJumpDirection.sqrMagnitude > 0.001f)
                return Mathf.Clamp(Vector3.Dot(sideJumpDirection.normalized, transform.right), -1f, 1f);

            float lateralInput = 0f;
            if (IsMobile)
            {
                if (mobileControls == null)
                    mobileControls = TitanMobileControls.Instance;
                if (mobileControls != null)
                    lateralInput = mobileControls.MovementInput.x;
            }
            else
            {
                lateralInput = (TitanKeybinds.GetKey(TitanKeybinds.Action.Right) ? 1f : 0f) -
                               (TitanKeybinds.GetKey(TitanKeybinds.Action.Left) ? 1f : 0f);
            }

            if (Mathf.Abs(lateralInput) > 0.01f)
                return Mathf.Clamp(lateralInput, -1f, 1f);

            if (odmVelocity.sqrMagnitude > 1f)
                return Mathf.Clamp(Vector3.Dot(odmVelocity.normalized, transform.right), -1f, 1f);

            return 0f;
        }
    }

    void Awake()
    {
        characterController = GetComponent<CharacterController>();

        if (playerController == null)
            playerController = GetComponent<TitanPlayerController>();

        if (playerCamera == null)
            playerCamera = Camera.main;
        odmAudioSource = GetComponent<AudioSource>();
        if (odmAudioSource == null) odmAudioSource = gameObject.AddComponent<AudioSource>();
        odmAudioSource.playOnAwake = false;
        odmAudioSource.spatialBlend = 0f;

        normalBoostAudioClip = Resources.Load<AudioClip>("AOTAudio/ODM_BoostNormal");
        doubleTapBoostAudioClip = Resources.Load<AudioClip>("AOTAudio/ODM_BoostDoubleTap");
        GameObject boostAudioObject = new GameObject("ODM Boost Audio");
        boostAudioObject.transform.SetParent(transform, false);
        boostAudioSource = boostAudioObject.AddComponent<AudioSource>();
        boostAudioSource.playOnAwake = false;
        boostAudioSource.loop = false;
        boostAudioSource.spatialBlend = 0f;
        boostAudioSource.priority = 96;

        AudioClip gasFlowClip = Resources.Load<AudioClip>("AOTAudio/ODM_GasFlowSmoothLoop");
        if (gasFlowClip != null)
        {
            GameObject gasAudioObject = new GameObject("ODM Gas Flow Audio");
            gasAudioObject.transform.SetParent(transform, false);
            gasFlowAudioSource = gasAudioObject.AddComponent<AudioSource>();
            gasFlowAudioSource.clip = gasFlowClip;
            gasFlowAudioSource.loop = true;
            gasFlowAudioSource.playOnAwake = false;
            gasFlowAudioSource.spatialBlend = 0f;
            gasFlowAudioSource.volume = 0f;
            gasFlowAudioSource.priority = 128;
        }

        // The original scene values allowed abrupt acceleration and excessive speed.
        hookRange = Mathf.Clamp(hookRange, 40f, 120f);
        pullSpeed = Mathf.Min(pullSpeed, 24f);
        acceleration = Mathf.Min(acceleration, 18f);
        // Keep lateral steering strong enough to counter the hook pull while still
        // preserving the full velocity toward the anchor.
        steeringStrength = Mathf.Clamp(steeringStrength, 7f, 10f);
        momentumDamping = Mathf.Max(momentumDamping, 13f);
        spaceBoostMultiplier = Mathf.Clamp(spaceBoostMultiplier, 1.2f, 1.8f);
        boostAcceleration = Mathf.Min(boostAcceleration, 42f);
        sideJumpDistance = Mathf.Max(sideJumpDistance, 9f);
        sideJumpDuration = Mathf.Clamp(sideJumpDuration, 0.35f, 0.6f);
        GasCapacity = 100f * AOTProgression.GetGasCapacityMultiplier();
        CurrentGas = GasCapacity;

        if (IsMobile)
            mobileControls = TitanMobileControls.EnsureCreated();

        Transform[] children = transform.root.GetComponentsInChildren<Transform>(true);
        foreach (Transform child in children)
        {
            if (child.name == "LeftHookPoint") leftHookOrigin = child;
            if (child.name == "RightHookPoint") rightHookOrigin = child;
        }

        UpdateHookAvailability();

        CreateCable(ref leftCable, "Left ODM Cable");
        CreateCable(ref rightCable, "Right ODM Cable");
        CreateCrosshair();
    }

    void CreateCable(ref LineRenderer cable, string cableName)
    {
        GameObject obj = new GameObject(cableName);
        // Keep runtime-created cable renderers with the network player so they
        // follow its lifetime and are not left as unrelated scene objects.
        obj.transform.SetParent(transform, false);
        cable = obj.AddComponent<LineRenderer>();
        cable.positionCount = 2;
        cable.useWorldSpace = true;
        cable.startWidth = cableWidth;
        cable.endWidth = cableWidth;
        cable.numCapVertices = 2;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader != null)
            cable.material = new Material(shader);

        cable.startColor = Color.white;
        cable.endColor = Color.white;
        cable.enabled = false;
    }

    void CreateCrosshair()
    {
        crosshairTexture = new Texture2D(1, 1);
        crosshairTexture.SetPixel(0, 0, Color.white);
        crosshairTexture.Apply();
    }

    void OnGUI()
    {
        // Mobile players aim by swiping the screen; do not draw a desktop crosshair.
        if (IsMobile || !showCrosshair || playerCamera == null ||
            Cursor.lockState != CursorLockMode.Locked)
            return;

        float x = Screen.width * 0.5f;
        float y = Screen.height * 0.5f;
        GUI.color = Color.white;
        GUI.DrawTexture(new Rect(x - crosshairSize * 0.5f, y - crosshairThickness * 0.5f,
            crosshairSize, crosshairThickness), crosshairTexture);
        GUI.DrawTexture(new Rect(x - crosshairThickness * 0.5f, y - crosshairSize * 0.5f,
            crosshairThickness, crosshairSize), crosshairTexture);

        GUIStyle hookStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.Clamp(fontSizeForScreen(), 20, 34),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        hookStyle.normal.textColor = new Color(1f, 1f, 1f, 0.95f);
        GUI.color = leftHookAvailable ? Color.white : new Color(1f, 1f, 1f, 0.2f);
        GUI.Label(new Rect(x - 76f, y - 20f, 34f, 40f), ">", hookStyle);
        GUI.color = rightHookAvailable ? Color.white : new Color(1f, 1f, 1f, 0.2f);
        GUI.Label(new Rect(x + 42f, y - 20f, 34f, 40f), "<", hookStyle);
        hookStyle.fontSize = 11;
        GUI.color = leftHookAvailable ? Color.white : new Color(1f, 1f, 1f, 0.35f);
        GUI.Label(new Rect(x - 80f, y + 17f, 42f, 16f), TitanKeybinds.Get(TitanKeybinds.Action.LeftHook).ToString(), hookStyle);
        if (rightHookAvailable)
        {
            GUI.color = Color.white;
            GUI.Label(new Rect(x + 33f, y + 17f, 56f, 16f), TitanKeybinds.Get(TitanKeybinds.Action.RightHook).ToString(), hookStyle);
            GUI.Label(new Rect(x + 29f, y + 32f, 64f, 16f), rightHookTargetDistance.ToString("0") + " m", hookStyle);
        }
        GUI.color = Color.white;
    }

    int fontSizeForScreen() => Mathf.RoundToInt(Screen.height * 0.026f);

    void Update()
    {
        if (AOTGameRuntime.IsMenuOpen || (AOTMultiplayer.IsConnected && TitanPauseMenu.IsLocalPaused) ||
            (playerController != null && (playerController.IsDowned || playerController.IsReviving)))
        {
            gasFlowRequested = false;
            UpdateGasFlowAudio();
            return;
        }

        if (playerController != null && playerController.IsStationReloading)
        {
            SuspendForStationReload();
            UpdateCables();
            UpdateGasFlowAudio();
            return;
        }

        if (playerCamera == null)
        {
            gasFlowRequested = false;
            UpdateGasFlowAudio();
            return;
        }

        // Recomputed below from actual movement this frame, so stopped, blocked,
        // or disabled movement cannot leave the loop running.
        gasFlowRequested = false;

        if (Time.unscaledTime >= nextHookQueryTime)
        {
            UpdateHookAvailability();
            nextHookQueryTime = Time.unscaledTime + 0.08f;
        }

        if (IsMobile)
        {
            if (mobileControls == null)
                mobileControls = TitanMobileControls.Instance;

            if (mobileControls != null)
            {
                if (mobileControls.ConsumeLeftHookPressed()) FireHook(true);
                if (mobileControls.ConsumeLeftHookReleased()) ReleaseHook(true);
                if (mobileControls.ConsumeRightHookPressed()) FireHook(false);
                if (mobileControls.ConsumeRightHookReleased()) ReleaseHook(false);
            }
        }
        else
        {
            if (TitanKeybinds.GetKeyDown(TitanKeybinds.Action.LeftHook)) FireHook(true);
            if (TitanKeybinds.GetKeyUp(TitanKeybinds.Action.LeftHook)) ReleaseHook(true);
            if (TitanKeybinds.GetKeyDown(TitanKeybinds.Action.RightHook)) FireHook(false);
            if (TitanKeybinds.GetKeyUp(TitanKeybinds.Action.RightHook)) ReleaseHook(false);
        }

        backJumpCooldownTimer = Mathf.Max(0f, backJumpCooldownTimer - Time.deltaTime);
        forwardBoostCooldownTimer = Mathf.Max(0f, forwardBoostCooldownTimer - Time.deltaTime);
        sideJumpCooldownTimer = Mathf.Max(0f, sideJumpCooldownTimer - Time.deltaTime);

        HandleBackJumpInput();
        HandleForwardBoostInput();
        HandleSideJumpInput();
        PullPlayer();
        UpdateCables();
        UpdateGasFlowAudio();
    }

    void HandleBackJumpInput()
    {
        if (IsMobile)
        {
            if (mobileControls == null) mobileControls = TitanMobileControls.Instance;
            if (mobileControls == null) return;

            bool doubleTappedBackward = mobileControls.ConsumeDoubleTap(TitanMobileControls.MoveDirection.Backward);
            if (doubleTappedBackward && CanStartBackJump())
                StartBackJump();
            return;
        }

        if (!TitanKeybinds.GetKeyDown(TitanKeybinds.Action.Backward))
            return;

        if (CanStartBackJump() && lastSPressTime >= 0f && Time.time - lastSPressTime <= doubleSPressWindow)
        {
            StartBackJump();
            lastSPressTime = -1f;
        }
        else
        {
            lastSPressTime = Time.time;
        }
    }

    void HandleForwardBoostInput()
    {
        if (IsMobile)
        {
            if (mobileControls == null) mobileControls = TitanMobileControls.Instance;
            if (mobileControls != null && mobileControls.ConsumeJumpDoubleTap() && CanStartForwardBoost())
                StartForwardBoost();
            return;
        }

        if (!TitanKeybinds.GetKeyDown(TitanKeybinds.Action.Jump))
            return;

        if (CanStartForwardBoost() && lastSpacePressTime >= 0f && Time.time - lastSpacePressTime <= doubleSpacePressWindow)
        {
            StartForwardBoost();
            lastSpacePressTime = -1f;
        }
        else
        {
            lastSpacePressTime = Time.time;
        }
    }

    void HandleSideJumpInput()
    {
        if (IsMobile)
        {
            if (mobileControls == null) mobileControls = TitanMobileControls.Instance;
            if (mobileControls == null) return;

            bool doubleTappedLeft = mobileControls.ConsumeDoubleTap(TitanMobileControls.MoveDirection.Left);
            bool doubleTappedRight = mobileControls.ConsumeDoubleTap(TitanMobileControls.MoveDirection.Right);

            if (CanStartSideJump())
            {
                if (doubleTappedLeft) StartSideJump(-1);
                else if (doubleTappedRight) StartSideJump(1);
            }
            return;
        }

        if (TitanKeybinds.GetKeyDown(TitanKeybinds.Action.Left))
        {
            if (CanStartSideJump() && lastAPressTime >= 0f && Time.time - lastAPressTime <= doubleSPressWindow)
            {
                StartSideJump(-1);
                lastAPressTime = -1f;
            }
            else lastAPressTime = Time.time;
        }

        if (TitanKeybinds.GetKeyDown(TitanKeybinds.Action.Right))
        {
            if (CanStartSideJump() && lastDPressTime >= 0f && Time.time - lastDPressTime <= doubleSPressWindow)
            {
                StartSideJump(1);
                lastDPressTime = -1f;
            }
            else lastDPressTime = Time.time;
        }
    }

    bool CanStartBackJump()
    {
        return CurrentGas > 0f && backJumpTimer <= 0f && forwardBoostTimer <= 0f && sideJumpTimer <= 0f && backJumpCooldownTimer <= 0f;
    }

    bool CanStartForwardBoost()
    {
        return CurrentGas > 0f && backJumpTimer <= 0f && forwardBoostTimer <= 0f && sideJumpTimer <= 0f && forwardBoostCooldownTimer <= 0f;
    }

    bool CanStartSideJump()
    {
        return CurrentGas > 0f && IsGrappling && backJumpTimer <= 0f && forwardBoostTimer <= 0f && sideJumpTimer <= 0f && sideJumpCooldownTimer <= 0f;
    }

    void FireHook(bool isLeft)
    {
        if ((isLeft && leftHookActive) || (!isLeft && rightHookActive))
            return;
        if (Time.time < (isLeft ? leftHookNextFireTime : rightHookNextFireTime))
            return;
        if (CurrentGas <= 0f || playerCamera == null) return;
        // Only play launch/gas audio after a valid surface has actually caught the hook.
        if (!TryFindHookTarget(out RaycastHit hit)) return;

        Transform target = hit.collider.transform;
        Vector3 point = hit.point;
        Vector3 localPoint = target.InverseTransformPoint(point);
        if (isLeft)
        {
            leftHookTarget = target;
            leftLocalPoint = localPoint;
            leftHookPoint = point;
            leftHookActive = true;
        }
        else
        {
            rightHookTarget = target;
            rightLocalPoint = localPoint;
            rightHookPoint = point;
            rightHookActive = true;
        }

        PlayODMOneShot(hookFireClip, AOTSoundEvent.HookFire, 0.65f);
        PlayODMOneShot(gasReleaseClip, AOTSoundEvent.GasRelease, 0.24f);
    }

    Vector3 GetHookPosition(bool isLeft)
    {
        Transform target = isLeft ? leftHookTarget : rightHookTarget;
        if (target != null)
            return target.TransformPoint(isLeft ? leftLocalPoint : rightLocalPoint);
        return isLeft ? leftHookPoint : rightHookPoint;
    }

    public void GetNetworkCableState(out bool hasLeft, out Vector3 leftEnd, out bool hasRight, out Vector3 rightEnd)
    {
        hasLeft = leftHookActive;
        leftEnd = hasLeft ? GetHookPosition(true) : Vector3.zero;
        hasRight = rightHookActive;
        rightEnd = hasRight ? GetHookPosition(false) : Vector3.zero;
    }

    public void SetRemoteCableVisual(bool hasLeft, Vector3 leftEnd, bool hasRight, Vector3 rightEnd)
    {
        SetRemoteCable(leftCable, hasLeft, GetOrigin(true), leftEnd);
        SetRemoteCable(rightCable, hasRight, GetOrigin(false), rightEnd);
    }

    static void SetRemoteCable(LineRenderer cable, bool active, Vector3 origin, Vector3 end)
    {
        if (cable == null) return;
        cable.enabled = active;
        if (!active) return;
        cable.SetPosition(0, origin);
        cable.SetPosition(1, end);
    }

    Vector3 GetJumpAnchor()
    {
        if (leftHookActive && rightHookActive)
            return (GetHookPosition(true) + GetHookPosition(false)) * 0.5f;
        if (leftHookActive) return GetHookPosition(true);
        return GetHookPosition(false);
    }

    void ReleaseHook(bool isLeft)
    {
        bool hadHook = isLeft ? leftHookActive : rightHookActive;
        if (isLeft)
        {
            leftHookActive = false;
            leftHookTarget = null;
        }
        else
        {
            rightHookActive = false;
            rightHookTarget = null;
        }

        if (hadHook)
        {
            float nextFireTime = Time.time + Mathf.Max(0f, hookReleaseCooldown);
            if (isLeft) leftHookNextFireTime = nextFireTime;
            else rightHookNextFireTime = nextFireTime;
            PlayODMOneShot(hookReleaseClip, AOTSoundEvent.HookRelease, 0.35f);
        }

        if (!IsGrappling && backJumpTimer <= 0f && forwardBoostTimer <= 0f && sideJumpTimer <= 0f)
        {
            odmVelocity = Vector3.zero;
            if (playerController != null)
                playerController.StopAutomaticJump();
        }
    }

    void StartBackJump()
    {
        if (IsGrappling)
        {
            Vector3 awayFromAnchor = transform.position - GetJumpAnchor();
            if (awayFromAnchor.sqrMagnitude > 0.001f)
                backJumpDirection = awayFromAnchor.normalized;
            else
                backJumpDirection = -playerCamera.transform.forward.normalized;
        }
        else
        {
            backJumpDirection = -playerCamera.transform.forward.normalized;
        }

        backJumpDistanceTravelled = 0f;
        backJumpPreviousProgress = 0f;
        backJumpTimer = backJumpDuration;
        odmVelocity = Vector3.zero;
    }

    void StartForwardBoost()
    {
        forwardBoostDirection = transform.forward;
        forwardBoostDirection.y = 0f;
        if (forwardBoostDirection.sqrMagnitude < 0.001f)
            forwardBoostDirection = Vector3.forward;
        forwardBoostDirection.Normalize();

        forwardBoostDistanceTravelled = 0f;
        forwardBoostPreviousProgress = 0f;
        forwardBoostTimer = forwardBoostDuration;
        odmVelocity = Vector3.zero;
        SideBoostSpinDirection = 1;
        SideBoostSpinCounter++;
        if (playerController != null)
            playerController.TriggerSideBoostSpin(SideBoostSpinDirection, Mathf.Max(0.12f, forwardBoostSpinDuration));
        PlayBoostSound(true);
    }

    void StartSideJump(int direction)
    {
        sideJumpDirection = transform.right * direction;
        sideJumpDirection.y = 0f;
        sideJumpDirection.Normalize();
        activeSideJumpDistance = sideJumpDistance;
        activeSideJumpHeight = sideJumpHeight;
        sideJumpDistanceTravelled = 0f;
        sideJumpPreviousProgress = 0f;
        sideJumpTimer = sideJumpDuration;
        SideBoostSpinDirection = direction < 0 ? -1 : 1;
        SideBoostSpinCounter++;
        if (playerController != null)
            playerController.TriggerSideBoostSpin(SideBoostSpinDirection, SideJumpVisualDuration);
        PlayBoostSound(true);
    }

    void UpdateCables()
    {
        UpdateCable(leftCable, true);
        UpdateCable(rightCable, false);
    }

    void UpdateCable(LineRenderer cable, bool isLeft)
    {
        if (cable == null) return;
        bool active = isLeft ? leftHookActive : rightHookActive;
        cable.enabled = active;
        if (!active) return;
        cable.SetPosition(0, GetOrigin(isLeft));
        cable.SetPosition(1, GetHookPosition(isLeft));
    }

    public void RefreshCables()
    {
        UpdateCables();
    }

    Vector3 GetOrigin(bool isLeft)
    {
        if (playerController != null && playerController.animator != null && playerController.animator.isHuman)
        {
            Animator anim = playerController.animator;
            Transform hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            Transform leftThigh = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            Transform rightThigh = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            Transform modelRoot = anim.transform;
            if (hips != null && leftThigh != null && rightThigh != null)
            {
                Vector3 hipPos = isLeft ? leftThigh.position : rightThigh.position;
                Vector3 outward = hipPos - hips.position;
                outward = outward.sqrMagnitude > 0.0001f
                    ? outward.normalized
                    : (isLeft ? -modelRoot.right : modelRoot.right);
                return hipPos + outward * 0.10f + modelRoot.forward * 0.10f;
            }
            if (hips != null)
            {
                float side = isLeft ? -0.18f : 0.18f;
                return hips.position + modelRoot.right * side + modelRoot.forward * 0.10f;
            }
        }

        Transform origin = isLeft ? leftHookOrigin : rightHookOrigin;
        return origin != null ? origin.position : transform.position;
    }

    void PullPlayer()
    {
        if (characterController == null || !characterController.enabled)
            return;

        float dt = Time.deltaTime;
        if (CurrentGas <= 0f)
        {
            StopAllODM();
            return;
        }
        bool wasBoosting = IsBoosting;
        IsBoosting = false;
        if (backJumpTimer > 0f)
        {
            float nextTimer = Mathf.Max(0f, backJumpTimer - dt);
            float progress = 1f - Mathf.Clamp01(nextTimer / backJumpDuration);
            float nextDistance = backJumpDistance * progress;
            float step = nextDistance - backJumpDistanceTravelled;
            float previousHeight = JumpHeight(backJumpPreviousProgress, backJumpHeight);
            float nextHeight = JumpHeight(progress, backJumpHeight);
            Vector3 movement = backJumpDirection * step;
            movement.y += nextHeight - previousHeight;
            Vector3 before = transform.position;
            characterController.Move(movement);
            ConsumeGasForDistance(Vector3.Distance(before, transform.position), false);
            backJumpDistanceTravelled = nextDistance;
            backJumpPreviousProgress = progress;
            backJumpTimer = nextTimer;
            if (backJumpTimer <= 0f) backJumpCooldownTimer = backJumpCooldown;
            UpdateCables();
            return;
        }

        if (forwardBoostTimer > 0f)
        {
            float nextTimer = Mathf.Max(0f, forwardBoostTimer - dt);
            float progress = 1f - Mathf.Clamp01(nextTimer / forwardBoostDuration);
            float nextDistance = forwardBoostDistance * progress;
            float step = nextDistance - forwardBoostDistanceTravelled;
            float previousHeight = JumpHeight(forwardBoostPreviousProgress, forwardBoostHeight);
            float nextHeight = JumpHeight(progress, forwardBoostHeight);
            Vector3 movement = forwardBoostDirection * step;
            movement.y += nextHeight - previousHeight;
            Vector3 before = transform.position;
            IsBoosting = CurrentGas > 0f;
            characterController.Move(movement);
            ConsumeGasForDistance(Vector3.Distance(before, transform.position), true);
            forwardBoostDistanceTravelled = nextDistance;
            forwardBoostPreviousProgress = progress;
            forwardBoostTimer = nextTimer;
            if (forwardBoostTimer <= 0f)
            {
                forwardBoostCooldownTimer = forwardBoostCooldown;
                // Carry forward momentum into odmVelocity so the boost blends smoothly
                // instead of snapping dead from full speed to zero on the final frame.
                float boostSpeed = forwardBoostDistance / Mathf.Max(0.01f, forwardBoostDuration);
                float exitSpeed = Mathf.Min(boostSpeed * 0.45f, pullSpeed * 0.55f);
                odmVelocity = forwardBoostDirection * exitSpeed;
            }
            UpdateCables();
            return;
        }

        // Side boosts add a lateral displacement on top of the existing ODM pull.
        // This keeps forward travel toward the hook instead of replacing it with a
        // pure sideways dash when A/D is double-tapped.
        Vector3 sideJumpMovement = Vector3.zero;
        if (sideJumpTimer > 0f)
        {
            float nextTimer = Mathf.Max(0f, sideJumpTimer - dt);
            float progress = 1f - Mathf.Clamp01(nextTimer / sideJumpDuration);
            float nextDistance = activeSideJumpDistance * progress;
            float step = nextDistance - sideJumpDistanceTravelled;
            float previousHeight = JumpHeight(sideJumpPreviousProgress, activeSideJumpHeight);
            float nextHeight = JumpHeight(progress, activeSideJumpHeight);
            sideJumpMovement = sideJumpDirection * step;
            sideJumpMovement.y += nextHeight - previousHeight;
            sideJumpDistanceTravelled = nextDistance;
            sideJumpPreviousProgress = progress;
            sideJumpTimer = nextTimer;
            if (sideJumpTimer <= 0f) sideJumpCooldownTimer = sideJumpCooldown;
        }

        if (!IsGrappling)
        {
            odmVelocity = Vector3.MoveTowards(odmVelocity, Vector3.zero, momentumDamping * dt);
            Vector3 before = transform.position;
            characterController.Move(odmVelocity * dt + sideJumpMovement);
            ConsumeGasForDistance(Vector3.Distance(before, transform.position), false);
            UpdateCables();
            return;
        }

        Vector3 target = leftHookActive && rightHookActive
            ? (GetHookPosition(true) + GetHookPosition(false)) * 0.5f
            : GetHookPosition(leftHookActive);
        Vector3 toTarget = target - transform.position;
        float distance = toTarget.magnitude;

        bool boosting;
        float horizontalInput;
        if (IsMobile)
        {
            if (mobileControls == null) mobileControls = TitanMobileControls.Instance;
            boosting = mobileControls != null && mobileControls.IsJumpHeld;
            horizontalInput = mobileControls != null ? mobileControls.MovementInput.x : 0f;
        }
        else
        {
            boosting = TitanKeybinds.GetKey(TitanKeybinds.Action.Jump);
            horizontalInput = (Input.GetKey(TitanKeybinds.right) ? 1f : 0f) -
                              (Input.GetKey(TitanKeybinds.left) ? 1f : 0f);
        }

        IsBoosting = boosting && CurrentGas > 0f;
        if (IsBoosting && !wasBoosting)
            PlayBoostSound(false);

        // Keep the pull toward the anchor intact and add strafing beside it.
        // The additive lateral component also remains available at the end of
        // the pull, where movement previously stopped completely.
        Vector3 desiredVelocity = Vector3.zero;
        if (distance > stopDistance)
        {
            float speedFactor = Mathf.Clamp01((distance - stopDistance) / 8f);
            float targetSpeed = pullSpeed * speedFactor;
            if (IsBoosting) targetSpeed *= spaceBoostMultiplier;
            desiredVelocity = toTarget.normalized * targetSpeed;
        }

        Vector3 lateralDirection = transform.right;
        lateralDirection.y = 0f;
        if (lateralDirection.sqrMagnitude > 0.001f)
            lateralDirection.Normalize();
        float lateralMultiplier = IsBoosting ? spaceBoostMultiplier : 1f;
        desiredVelocity += lateralDirection * horizontalInput * steeringStrength * lateralMultiplier;

        float movementAcceleration = IsBoosting ? boostAcceleration : acceleration;
        if (horizontalInput != 0f)
            movementAcceleration = Mathf.Max(movementAcceleration, 32f);
        odmVelocity = Vector3.MoveTowards(odmVelocity, desiredVelocity, movementAcceleration * dt);

        Vector3 movementBefore = transform.position;
        characterController.Move(odmVelocity * dt + sideJumpMovement);
        ConsumeGasForDistance(Vector3.Distance(movementBefore, transform.position), IsBoosting);
    }

    bool TryFindHookTarget(out RaycastHit bestHit)
    {
        bestHit = default;
        if (playerCamera == null) return false;
        Ray ray = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        int count = Physics.RaycastNonAlloc(ray, hookQueryHits, EffectiveHookRange,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = hookQueryHits[i];
            if (hit.collider == null) continue;
            Transform target = hit.collider.transform;
            if (target == transform || target.IsChildOf(transform)) continue;
            if (hit.distance >= nearest) continue;
            nearest = hit.distance;
            bestHit = hit;
            found = true;
        }
        return found;
    }

    void UpdateHookAvailability()
    {
        leftHookAvailable = rightHookAvailable = false;
        rightHookTargetDistance = 0f;
        if (CurrentGas <= 0f || !TryFindHookTarget(out RaycastHit hit)) return;
        leftHookAvailable = !leftHookActive && Time.time >= leftHookNextFireTime;
        rightHookAvailable = !rightHookActive && Time.time >= rightHookNextFireTime;
        rightHookTargetDistance = hit.distance;
    }

    void ConsumeGasForDistance(float distance, bool boosted)
    {
        if (distance <= 0.0001f || CurrentGas <= 0f)
        {
            gasFlowRequested = false;
            return;
        }

        gasFlowRequested = true;
        // Gas is charged per metre. Holding boost moves farther each second, so it
        // drains faster in real time while an identical route costs the same gas.
        // The gear-scaled coefficient records the small 2%-to-1% boost share;
        // that share is taken from the same per-distance budget, never added twice.
        float boostShare = boosted ? BoostGasCoefficient : 0f;
        float distanceCost = distance * gasDrainPerMeter;
        float regularShare = distanceCost * (1f - boostShare);
        float boostCost = distanceCost * boostShare;
        CurrentGas = Mathf.Max(0f, CurrentGas - regularShare - boostCost);
        if (CurrentGas <= 0f) StopAllODM();
    }

    public void StopAllODM()
    {
        gasFlowRequested = false;
        if (leftHookActive) ReleaseHook(true);
        if (rightHookActive) ReleaseHook(false);
        backJumpTimer = forwardBoostTimer = sideJumpTimer = 0f;
        odmVelocity = Vector3.zero;
        IsBoosting = false;
    }

    public void SuspendForStationReload()
    {
        StopAllODM();
        if (mobileControls != null)
        {
            mobileControls.ConsumeLeftHookPressed();
            mobileControls.ConsumeRightHookPressed();
            mobileControls.ConsumeJumpPressed();
        }
    }

    void UpdateGasFlowAudio()
    {
        if (gasFlowAudioSource == null)
            return;

        bool shouldPlay = gasFlowRequested && CurrentGas > 0f;
        if (shouldPlay && !gasFlowAudioSource.isPlaying)
            gasFlowAudioSource.Play();

        float targetVolume = shouldPlay ? 0.40f * AOTAudioSettings.EffectGain : 0f;
        float fadeSpeed = shouldPlay ? 6f : 8f;
        gasFlowVolume = Mathf.MoveTowards(gasFlowVolume, targetVolume, fadeSpeed * Time.unscaledDeltaTime);
        gasFlowAudioSource.volume = gasFlowVolume;

        if (!shouldPlay && gasFlowVolume <= 0.001f && gasFlowAudioSource.isPlaying)
        {
            gasFlowAudioSource.Stop();
            gasFlowVolume = 0f;
        }
    }

    void OnDisable()
    {
        gasFlowRequested = false;
        gasFlowVolume = 0f;
        if (gasFlowAudioSource != null)
        {
            gasFlowAudioSource.Stop();
            gasFlowAudioSource.volume = 0f;
        }
    }

    public void RefillGas()
    {
        GasCapacity = 100f * AOTProgression.GetGasCapacityMultiplier();
        CurrentGas = GasCapacity;
    }

    public void ResetMissionGas() => RefillGas();

    void PlayODMOneShot(AudioClip assignedClip, AOTSoundEvent fallback, float volume)
    {
        if (odmAudioSource == null) return;
        AudioClip clip = assignedClip != null ? assignedClip : AOTAudioSynthesis.Get(fallback);
        if (clip != null) odmAudioSource.PlayOneShot(clip, volume * AOTAudioSettings.EffectGain);
    }

    void PlayBoostSound(bool doubleTap)
    {
        if (!doubleTap && Time.unscaledTime < suppressNormalBoostSoundUntil)
            return;

        if (boostAudioSource == null)
            return;

        AudioClip clip = doubleTap ? doubleTapBoostAudioClip : normalBoostAudioClip;
        if (clip == null) clip = boostClip;
        if (clip == null) clip = AOTAudioSynthesis.Get(AOTSoundEvent.Boost);
        if (clip == null)
            return;

        // Use a dedicated, non-looping source so normal and double-tap boost
        // sounds replace each other instead of stacking on top of each other.
        boostAudioSource.Stop();
        boostAudioSource.clip = clip;
        boostAudioSource.loop = false;
        boostAudioSource.volume = 0.40f * AOTAudioSettings.EffectGain;
        boostAudioSource.Play();

        if (doubleTap)
            suppressNormalBoostSoundUntil = Time.unscaledTime + clip.length;
    }

    float JumpHeight(float progress, float height)
    {
        float t = Mathf.Clamp01(progress);
        return height * 4f * t * (1f - t);
    }

    // These remain public so mobile UI buttons can also invoke the hooks directly if needed.
    public void MobileLeftHookDown() => FireHook(true);
    public void MobileLeftHookUp() => ReleaseHook(true);
    public void MobileRightHookDown() => FireHook(false);
    public void MobileRightHookUp() => ReleaseHook(false);

    public void ReleaseHooksOnTarget(Transform destroyedTarget)
    {
        if (destroyedTarget == null) return;

        if (leftHookTarget != null &&
            (leftHookTarget == destroyedTarget || leftHookTarget.IsChildOf(destroyedTarget)))
        {
            ReleaseHook(true);
            if (leftCable != null) leftCable.enabled = false;
        }

        if (rightHookTarget != null &&
            (rightHookTarget == destroyedTarget || rightHookTarget.IsChildOf(destroyedTarget)))
        {
            ReleaseHook(false);
            if (rightCable != null) rightCable.enabled = false;
        }
    }
}
