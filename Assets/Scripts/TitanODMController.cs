using UnityEngine;
using System;
using System.Collections.Generic;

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
    public float backJumpDistance = 15f;
    public float backJumpHeight = 3.6f;
    public float backJumpDuration = 0.78f;
    public float backJumpCooldown = 0.55f;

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
    public float cableWidth = 0.013f;
    private const float EffectiveCableWidth = 0.013f;

    [Header("Audio (optional clips; generated fallbacks used when empty)")]
    public AudioClip hookFireClip;
    public AudioClip hookReleaseClip;
    public AudioClip gasReleaseClip;
    public AudioClip boostClip;

    private CharacterController characterController;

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
    private bool forwardBoostUsesCameraDirection;

    private float sideJumpTimer;
    private float sideJumpCooldownTimer;
    private Vector3 sideJumpDirection;
    private float sideJumpDistanceTravelled;
    private float sideJumpPreviousProgress;
    private float activeSideJumpDistance;
    private float activeSideJumpHeight;
    private float oppositeHookStuckTimer;

    private LineRenderer leftCable;
    private LineRenderer rightCable;
    private LineRenderer leftHookMarker;
    private LineRenderer rightHookMarker;
    private bool leftMarkerActive;
    private Vector3 leftMarkerWorldPos;
    private bool rightMarkerActive;
    private Vector3 rightMarkerWorldPos;
    private Texture2D crosshairTexture;
    private readonly RaycastHit[] hookQueryHits = new RaycastHit[48];
    [Header("Auto Nape Lock & Indicators")]
    private const float EffectiveHookIndicatorOffset = 17f;
    [Range(0.03f, 0.2f)] public float autoNapeLockViewportRadius = 0.085f;
    private bool leftHookAvailable;
    private bool rightHookAvailable;
    private bool leftHookUsesFallback;
    private bool rightHookUsesFallback;
    private Vector3 leftHookPreviewWorldPos;
    private Vector3 rightHookPreviewWorldPos;
    private float rightHookTargetDistance;
    private float nextHookQueryTime;
    private bool hasPreviewHookTarget;
    private Vector3 previewHookWorldPos;
    private bool previewHookIsAutoNape;
    private TitanHealth previewHookTitan;
    private sealed class TitanBodyCache
    {
        public TitanHealth titan;
        public Animator animator;
        public Transform hips;
        public Transform spine;
        public Transform torsoTop;
        public Transform neck;
        public Transform head;
        public Transform headTop;
        public Transform lUpperArm;
        public Transform lLowerArm;
        public Transform lHand;
        public Transform rUpperArm;
        public Transform rLowerArm;
        public Transform rHand;
        public Transform lUpperLeg;
        public Transform lLowerLeg;
        public Transform lFoot;
        public Transform rUpperLeg;
        public Transform rLowerLeg;
        public Transform rFoot;
        public float refScale;
    }
    private readonly System.Collections.Generic.List<TitanBodyCache> cachedTitanBodies = new System.Collections.Generic.List<TitanBodyCache>(16);
    private float nextTitanCacheRefreshTime;
    private const float TitanCacheRefreshInterval = 0.25f;
    private AudioSource odmAudioSource;
    private AudioSource gasFlowAudioSource;
    private AudioSource boostAudioSource;
    private AudioClip normalBoostAudioClip;
    private AudioClip doubleTapBoostAudioClip;
    private AudioClip hookLaunch3Clip;
    private float suppressNormalBoostSoundUntil;
    private bool gasFlowRequested;
    private float gasFlowVolume;

    public bool IsGrappling => leftHookActive || rightHookActive;
    public bool TryGetActiveHookFocusPoint(out Vector3 focusPoint)
    {
        if (leftHookActive && rightHookActive)
        {
            Vector3 leftPos = leftHookTarget != null ? leftHookTarget.TransformPoint(leftLocalPoint) : leftHookPoint;
            Vector3 rightPos = rightHookTarget != null ? rightHookTarget.TransformPoint(rightLocalPoint) : rightHookPoint;
            focusPoint = (leftPos + rightPos) * 0.5f;
            return true;
        }
        if (leftHookActive)
        {
            focusPoint = leftHookTarget != null ? leftHookTarget.TransformPoint(leftLocalPoint) : leftHookPoint;
            return true;
        }
        if (rightHookActive)
        {
            focusPoint = rightHookTarget != null ? rightHookTarget.TransformPoint(rightLocalPoint) : rightHookPoint;
            return true;
        }
        focusPoint = default;
        return false;
    }
    public bool IsBoosting { get; private set; }
    public bool IsDoubleTapBoosting => backJumpTimer > 0f || forwardBoostTimer > 0f || sideJumpTimer > 0f;
    public float HorizontalMomentumSpeed => new Vector2(odmVelocity.x, odmVelocity.z).magnitude;
    public float LastLandingHorizontalSpeed { get; private set; }
    public int LandingEventCounter { get; private set; }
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

            float lateralInput = (TitanKeybinds.GetKey(TitanKeybinds.Action.Right) ? 1f : 0f) -
                                 (TitanKeybinds.GetKey(TitanKeybinds.Action.Left) ? 1f : 0f);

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

        normalBoostAudioClip = Resources.Load<AudioClip>("AOTAudio/Library/Gas");
        if (normalBoostAudioClip == null)
            normalBoostAudioClip = Resources.Load<AudioClip>("AOTAudio/ODM_BoostNormal");
        doubleTapBoostAudioClip = Resources.Load<AudioClip>("AOTAudio/ODM_BoostDoubleTap");
        hookLaunch3Clip = Resources.Load<AudioClip>("AOTAudio/Library/Hook Launch 3");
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
        momentumDamping = Mathf.Clamp(momentumDamping, 4f, 6.5f);
        spaceBoostMultiplier = Mathf.Clamp(spaceBoostMultiplier, 1.2f, 1.8f);
        boostAcceleration = Mathf.Min(boostAcceleration, 42f);
        sideJumpDistance = Mathf.Max(sideJumpDistance, 9f);
        sideJumpDuration = Mathf.Clamp(sideJumpDuration, 0.35f, 0.6f);
        GasCapacity = 100f * AOTProgression.GetGasCapacityMultiplier();
        CurrentGas = GasCapacity;

        Transform[] children = transform.root.GetComponentsInChildren<Transform>(true);
        foreach (Transform child in children)
        {
            if (child.name == "LeftHookPoint") leftHookOrigin = child;
            if (child.name == "RightHookPoint") rightHookOrigin = child;
        }

        UpdateHookAvailability();

        CreateCable(ref leftCable, "Left ODM Cable");
        CreateCable(ref rightCable, "Right ODM Cable");
        CreateHookMarker(ref leftHookMarker, "Left ODM Hook Marker");
        CreateHookMarker(ref rightHookMarker, "Right ODM Hook Marker");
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
        cable.startWidth = EffectiveCableWidth;
        cable.endWidth = EffectiveCableWidth;
        cable.numCapVertices = 2;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader != null)
            cable.material = new Material(shader);

        cable.startColor = Color.black;
        cable.endColor = Color.black;
        cable.enabled = false;
    }

    void CreateHookMarker(ref LineRenderer marker, string markerName)
    {
        GameObject obj = new GameObject(markerName);
        obj.transform.SetParent(transform, false);
        marker = obj.AddComponent<LineRenderer>();
        marker.positionCount = 4;
        marker.loop = true;
        marker.useWorldSpace = true;
        marker.startWidth = 0.016f;
        marker.endWidth = 0.016f;
        marker.numCornerVertices = 0;
        marker.numCapVertices = 0;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader != null)
            marker.material = new Material(shader);

        marker.startColor = Color.white;
        marker.endColor = Color.white;
        marker.enabled = false;
    }

    void UpdateHookMarker(LineRenderer marker, bool active, Vector3 worldPos)
    {
        if (marker == leftHookMarker)
        {
            leftMarkerActive = active;
            leftMarkerWorldPos = worldPos;
        }
        else if (marker == rightHookMarker)
        {
            rightMarkerActive = active;
            rightMarkerWorldPos = worldPos;
        }

        // Rendered via OnGUI overlay so the square is never clipped by ground or walls.
        if (marker != null)
            marker.enabled = false;
    }

    void DrawHookMarkersOnGUI()
    {
        if (!leftMarkerActive && !rightMarkerActive) return;
        if (AOTGameRuntime.IsMenuOpen) return;

        Camera cam = playerCamera != null && playerCamera.enabled ? playerCamera : Camera.main;
        if (cam == null) return;

        if (crosshairTexture == null)
            CreateCrosshair();

        GUI.color = Color.white;
        if (leftMarkerActive)
            DrawSingleHookMarker(cam, leftMarkerWorldPos);
        if (rightMarkerActive)
            DrawSingleHookMarker(cam, rightMarkerWorldPos);
    }

    void DrawSingleHookMarker(Camera cam, Vector3 worldPos)
    {
        Vector3 sp = cam.WorldToScreenPoint(worldPos);
        if (sp.z <= 0f) return;
        if (sp.x < -32f || sp.x > Screen.width + 32f || sp.y < -32f || sp.y > Screen.height + 32f) return;

        float sx = sp.x;
        float sy = Screen.height - sp.y;
        float size = Mathf.Clamp(Screen.height * 0.014f, 9f, 16f);
        float half = size * 0.5f;
        float t = Mathf.Clamp(size * 0.16f, 1.5f, 2.5f);
        float gap = size * 0.14f;
        float seg = (size - gap) * 0.5f;

        Matrix4x4 prevMatrix = GUI.matrix;
        float angle = Mathf.Repeat(Time.unscaledTime * 90f, 360f);
        GUIUtility.RotateAroundPivot(angle, new Vector2(sx, sy));

        // Top edge (two symmetric segments with a subtle center gap)
        GUI.DrawTexture(new Rect(sx - half, sy - half, seg, t), crosshairTexture);
        GUI.DrawTexture(new Rect(sx + half - seg, sy - half, seg, t), crosshairTexture);
        // Bottom edge
        GUI.DrawTexture(new Rect(sx - half, sy + half - t, seg, t), crosshairTexture);
        GUI.DrawTexture(new Rect(sx + half - seg, sy + half - t, seg, t), crosshairTexture);
        // Left edge
        GUI.DrawTexture(new Rect(sx - half, sy - half, t, seg), crosshairTexture);
        GUI.DrawTexture(new Rect(sx - half, sy + half - seg, t, seg), crosshairTexture);
        // Right edge
        GUI.DrawTexture(new Rect(sx + half - t, sy - half, t, seg), crosshairTexture);
        GUI.DrawTexture(new Rect(sx + half - t, sy + half - seg, t, seg), crosshairTexture);

        GUI.matrix = prevMatrix;
    }

    void CreateCrosshair()
    {
        crosshairTexture = new Texture2D(1, 1);
        crosshairTexture.SetPixel(0, 0, Color.white);
        crosshairTexture.Apply();
    }

    void OnGUI()
    {
        DrawHookMarkersOnGUI();

        if (!showCrosshair || playerCamera == null ||
            Cursor.lockState != CursorLockMode.Locked)
            return;

        float x = Screen.width * 0.5f;
        float y = Screen.height * 0.5f;
        GUI.color = Color.white;
        const float armLength = 4f;
        const float centerOffset = 2f;
        float t = crosshairThickness;
        // 1-4-2-2 style reticle: full opacity, 4px arms, 2px thickness, 2px center offset.
        GUI.DrawTexture(new Rect(x - centerOffset - armLength, y - t * 0.5f, armLength, t), crosshairTexture);
        GUI.DrawTexture(new Rect(x + centerOffset, y - t * 0.5f, armLength, t), crosshairTexture);
        GUI.DrawTexture(new Rect(x - t * 0.5f, y - centerOffset - armLength, t, armLength), crosshairTexture);
        GUI.DrawTexture(new Rect(x - t * 0.5f, y + centerOffset, t, armLength), crosshairTexture);

        // Lock >, < and + rigidly to screen center so mouse turns produce zero lag or trailing.
        float lockScreenX = x;
        float lockScreenY = y;
        bool autoLockActive = false;
        if (hasPreviewHookTarget && previewHookIsAutoNape)
        {
            if (previewHookTitan != null && !previewHookTitan.IsDead)
                previewHookWorldPos = previewHookTitan.NapeWorldPosition;
            Vector3 sp = playerCamera.WorldToScreenPoint(previewHookWorldPos);
            if (sp.z > 0.01f)
            {
                lockScreenX = Mathf.Clamp(sp.x, 48f, Screen.width - 48f);
                lockScreenY = Mathf.Clamp(Screen.height - sp.y, 48f, Screen.height - 48f);
                autoLockActive = true;
            }
        }

        if (autoLockActive)
            DrawAutoNapeLockFrame(lockScreenX, lockScreenY, 1f);

        float gap = EffectiveHookIndicatorOffset;
        Color indicatorTint = autoLockActive ? new Color(1f, 0.88f, 0.48f, 1f) : Color.white;

        GUIStyle hookStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.Clamp(fontSizeForScreen(), 20, 34),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        hookStyle.normal.textColor = new Color(1f, 1f, 1f, 0.95f);

        // By default, '>' and '<' sit symmetrically around '+' at (x, y).
        // When '+' is out of range/unhookable, move '>' or '<' to the nearest hookable fallback point.
        float leftX = x - gap;
        float leftY = y;
        if (leftHookAvailable && leftHookUsesFallback)
        {
            Vector3 sp = playerCamera.WorldToScreenPoint(leftHookPreviewWorldPos);
            if (sp.z > 0.01f)
            {
                leftX = Mathf.Clamp(sp.x, 28f, Screen.width - 28f);
                leftY = Mathf.Clamp(Screen.height - sp.y, 28f, Screen.height - 28f);
            }
        }

        float rightX = x + gap;
        float rightY = y;
        if (rightHookAvailable && rightHookUsesFallback)
        {
            Vector3 sp = playerCamera.WorldToScreenPoint(rightHookPreviewWorldPos);
            if (sp.z > 0.01f)
            {
                rightX = Mathf.Clamp(sp.x, 28f, Screen.width - 28f);
                rightY = Mathf.Clamp(Screen.height - sp.y, 28f, Screen.height - 28f);
            }
        }

        // Keep '>' and '<' arrows (and their Q/E labels) from ever overlapping on screen.
        const float minArrowSeparation = 36f;
        float sepDx = rightX - leftX;
        float sepDy = rightY - leftY;
        if (Mathf.Abs(sepDy) < 34f && sepDx < minArrowSeparation)
        {
            float push = (minArrowSeparation - sepDx) * 0.5f;
            leftX = Mathf.Clamp(leftX - push, 28f, Screen.width - 28f);
            rightX = Mathf.Clamp(rightX + push, 28f, Screen.width - 28f);
            if (rightX - leftX < minArrowSeparation)
            {
                if (leftX <= 28f + 0.5f)
                    rightX = Mathf.Clamp(leftX + minArrowSeparation, 28f, Screen.width - 28f);
                else if (rightX >= Screen.width - 28f - 0.5f)
                    leftX = Mathf.Clamp(rightX - minArrowSeparation, 28f, Screen.width - 28f);
            }
        }

        GUI.color = leftHookAvailable ? indicatorTint : new Color(1f, 1f, 1f, 0.2f);
        GUI.Label(new Rect(leftX - 17f, leftY - 20f, 34f, 40f), ">", hookStyle);
        GUI.color = rightHookAvailable ? indicatorTint : new Color(1f, 1f, 1f, 0.2f);
        GUI.Label(new Rect(rightX - 17f, rightY - 20f, 34f, 40f), "<", hookStyle);

        hookStyle.fontSize = 11;
        GUI.color = leftHookAvailable ? indicatorTint : new Color(1f, 1f, 1f, 0.35f);
        GUI.Label(new Rect(leftX - 21f, leftY + 17f, 42f, 16f), TitanKeybinds.Get(TitanKeybinds.Action.LeftHook).ToString(), hookStyle);
        if (rightHookAvailable)
        {
            GUI.color = indicatorTint;
            GUI.Label(new Rect(rightX - 28f, rightY + 17f, 56f, 16f), TitanKeybinds.Get(TitanKeybinds.Action.RightHook).ToString(), hookStyle);
            GUI.Label(new Rect(rightX - 32f, rightY + 32f, 64f, 16f), rightHookTargetDistance.ToString("0") + " m", hookStyle);
        }
        GUI.color = Color.white;
    }

    void DrawAutoNapeLockFrame(float cx, float cy, float anim)
    {
        if (crosshairTexture == null) CreateCrosshair();
        float ease = 1f - (1f - anim) * (1f - anim);
        float half = Mathf.Lerp(26f, 16f, ease);
        float arm = Mathf.Lerp(8f, 6.5f, ease);
        float t = 1.8f;

        Color prev = GUI.color;
        GUI.color = new Color(1f, 0.86f, 0.42f, 0.92f * anim);

        // Top-left corner
        GUI.DrawTexture(new Rect(cx - half, cy - half, arm, t), crosshairTexture);
        GUI.DrawTexture(new Rect(cx - half, cy - half, t, arm), crosshairTexture);
        // Top-right corner
        GUI.DrawTexture(new Rect(cx + half - arm, cy - half, arm, t), crosshairTexture);
        GUI.DrawTexture(new Rect(cx + half - t, cy - half, t, arm), crosshairTexture);
        // Bottom-left corner
        GUI.DrawTexture(new Rect(cx - half, cy + half - t, arm, t), crosshairTexture);
        GUI.DrawTexture(new Rect(cx - half, cy + half - arm, t, arm), crosshairTexture);
        // Bottom-right corner
        GUI.DrawTexture(new Rect(cx + half - arm, cy + half - t, arm, t), crosshairTexture);
        GUI.DrawTexture(new Rect(cx + half - t, cy + half - arm, t, arm), crosshairTexture);

        // Crisp center nape dot
        float dot = 4f;
        GUI.color = new Color(1f, 0.95f, 0.72f, 0.95f * anim);
        GUI.DrawTexture(new Rect(cx - dot * 0.5f, cy - dot * 0.5f, dot, dot), crosshairTexture);

        GUI.color = prev;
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

        if (playerController != null && playerController.IsGrabbed)
        {
            gasFlowRequested = false;
            UpdateCables();
            UpdateGasFlowAudio();
            return;
        }

        if (Time.unscaledTime >= nextHookQueryTime)
        {
            UpdateHookAvailability();
            nextHookQueryTime = Time.unscaledTime + 0.016f;
        }

        if (TitanKeybinds.GetKeyDown(TitanKeybinds.Action.LeftHook)) FireHook(true);
        if (TitanKeybinds.GetKeyUp(TitanKeybinds.Action.LeftHook)) ReleaseHook(true);
        if (TitanKeybinds.GetKeyDown(TitanKeybinds.Action.RightHook)) FireHook(false);
        if (TitanKeybinds.GetKeyUp(TitanKeybinds.Action.RightHook)) ReleaseHook(false);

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
        if (CurrentGas <= 0f || backJumpTimer > 0f || forwardBoostTimer > 0f || sideJumpTimer > 0f || backJumpCooldownTimer > 0f)
            return false;

        // Second boost mid-air is only allowed after the character has peaked and started descending.
        if (characterController != null && !characterController.isGrounded && playerController != null)
        {
            if (playerController.CurrentVerticalVelocity > -0.35f)
                return false;
        }
        return true;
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
        Vector3? avoidPos = (!isLeft && leftHookUsesFallback) ? (Vector3?)leftHookPreviewWorldPos : null;
        if (!TryFindHookTarget(isLeft, out Transform target, out Vector3 point, out _, out _, out _, out _, avoidPos)) return;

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

        if (sideJumpTimer > 0f && playerController != null)
            playerController.CancelSideBoostSpin();

        PlayODMOneShot(hookLaunch3Clip != null ? hookLaunch3Clip : hookFireClip, AOTSoundEvent.HookFire, 0.65f);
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
        UpdateHookMarker(leftHookMarker, hasLeft, leftEnd);
        UpdateHookMarker(rightHookMarker, hasRight, rightEnd);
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

        // Preserve gained momentum when releasing the last hook mid-air so the player glides smoothly.
        // If already on the ground, clear residual velocity immediately to prevent sliding.
        if (!IsGrappling && backJumpTimer <= 0f && forwardBoostTimer <= 0f && sideJumpTimer <= 0f)
        {
            if (characterController != null && characterController.isGrounded)
            {
                odmVelocity = Vector3.zero;
                if (playerController != null)
                    playerController.StopAutomaticJump();
            }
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
        SideBoostSpinDirection = 2;
        SideBoostSpinCounter++;
        if (playerController != null)
        {
            playerController.SetVerticalVelocity(0f);
            // Keep the backflip crisp (~0.42s) instead of stretching it slowly across the full glide boost.
            float flipDuration = Mathf.Clamp(backJumpDuration * 0.55f, 0.36f, 0.46f);
            playerController.TriggerSideBoostSpin(SideBoostSpinDirection, flipDuration);
        }
        PlayBoostSound(true);
    }

    void StartForwardBoost()
    {
        forwardBoostUsesCameraDirection = !IsGrappling && playerCamera != null;
        if (forwardBoostUsesCameraDirection)
        {
            forwardBoostDirection = playerCamera.transform.forward;
            if (forwardBoostDirection.sqrMagnitude < 0.001f)
                forwardBoostDirection = transform.forward;
            forwardBoostDirection.Normalize();
        }
        else
        {
            forwardBoostDirection = transform.forward;
            forwardBoostDirection.y = 0f;
            if (forwardBoostDirection.sqrMagnitude < 0.001f)
                forwardBoostDirection = Vector3.forward;
            forwardBoostDirection.Normalize();
        }

        forwardBoostDistanceTravelled = 0f;
        forwardBoostPreviousProgress = 0f;
        forwardBoostTimer = forwardBoostDuration;
        odmVelocity = Vector3.zero;
        SideBoostSpinDirection = 1;
        SideBoostSpinCounter++;
        if (playerController != null)
        {
            playerController.SetVerticalVelocity(0f);
            playerController.TriggerSideBoostSpin(SideBoostSpinDirection, Mathf.Max(0.12f, forwardBoostSpinDuration));
        }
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
        SideBoostSpinDirection = direction < 0 ? -3 : 3;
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
        LineRenderer marker = isLeft ? leftHookMarker : rightHookMarker;
        if (!active)
        {
            UpdateHookMarker(marker, false, Vector3.zero);
            return;
        }
        Vector3 endPos = GetHookPosition(isLeft);
        cable.SetPosition(0, GetOrigin(isLeft));
        cable.SetPosition(1, endPos);
        UpdateHookMarker(marker, true, endPos);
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
            float progress = 1f - Mathf.Clamp01(nextTimer / Mathf.Max(0.01f, backJumpDuration));
            // Smooth ease-out horizontal travel blended with linear so launch feels responsive and tail glides naturally.
            float inv = 1f - progress;
            float easedHoriz = Mathf.Lerp(progress, 1f - inv * inv * inv, 0.70f);
            float nextDistance = backJumpDistance * easedHoriz;
            float step = nextDistance - backJumpDistanceTravelled;
            float previousHeight = BackJumpArc(backJumpPreviousProgress, backJumpHeight);
            float nextHeight = BackJumpArc(progress, backJumpHeight);
            Vector3 movement = backJumpDirection * step;
            movement.y += nextHeight - previousHeight;
            movement = ResolveBoostTitanCollision(movement, out bool hitTitanBack);
            // Prevent accumulated fall gravity from canceling out the mid-air boost arc.
            if (playerController != null)
                playerController.SetVerticalVelocity(0f);
            Vector3 before = transform.position;
            characterController.Move(movement);
            ConsumeGasForDistance(Vector3.Distance(before, transform.position), false);
            backJumpDistanceTravelled = nextDistance;
            backJumpPreviousProgress = progress;
            backJumpTimer = hitTitanBack ? 0f : nextTimer;
            if (backJumpTimer <= 0f)
            {
                RestoreGhostTitanCollisions();
                backJumpCooldownTimer = backJumpCooldown;
                if (hitTitanBack)
                {
                    odmVelocity = Vector3.zero;
                }
                else
                {
                    float avgSpeed = backJumpDistance / Mathf.Max(0.01f, backJumpDuration);
                    odmVelocity = backJumpDirection * (avgSpeed * 0.32f);
                }
                if (playerController != null)
                    playerController.SetVerticalVelocity(-1.4f);
            }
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
            movement = ResolveBoostTitanCollision(movement, out bool hitTitan);

            Vector3 before = transform.position;
            IsBoosting = CurrentGas > 0f;
            characterController.Move(movement);
            ConsumeGasForDistance(Vector3.Distance(before, transform.position), true);
            forwardBoostDistanceTravelled = nextDistance;
            forwardBoostPreviousProgress = progress;
            forwardBoostTimer = hitTitan ? 0f : nextTimer;
            if (forwardBoostTimer <= 0f)
            {
                RestoreGhostTitanCollisions();
                forwardBoostCooldownTimer = forwardBoostCooldown;
                if (hitTitan)
                {
                    odmVelocity = Vector3.zero;
                }
                else
                {
                    // Carry forward momentum into odmVelocity so the boost blends smoothly
                    // instead of snapping dead from full speed to zero on the final frame.
                    float boostSpeed = forwardBoostDistance / Mathf.Max(0.01f, forwardBoostDuration);
                    float exitSpeed = Mathf.Min(boostSpeed * 0.45f, pullSpeed * 0.55f);
                    odmVelocity = forwardBoostDirection * exitSpeed;
                }
            }
            UpdateCables();
            return;
        }

        // Side boosts add a lateral displacement on top of the existing ODM pull.
        // This keeps forward travel toward the hook instead of replacing it with a
        // pure sideways dash when A/D is double-tapped.
        Vector3 sideJumpMovement = Vector3.zero;
        bool wasSideJumping = sideJumpTimer > 0f;
        if (wasSideJumping)
        {
            float nextTimer = Mathf.Max(0f, sideJumpTimer - dt);
            float progress = 1f - Mathf.Clamp01(nextTimer / sideJumpDuration);
            float nextDistance = activeSideJumpDistance * progress;
            float step = nextDistance - sideJumpDistanceTravelled;
            float previousHeight = JumpHeight(sideJumpPreviousProgress, activeSideJumpHeight);
            float nextHeight = JumpHeight(progress, activeSideJumpHeight);
            sideJumpMovement = sideJumpDirection * step;
            sideJumpMovement.y += nextHeight - previousHeight;
            sideJumpMovement = ResolveBoostTitanCollision(sideJumpMovement, out bool hitTitanSide);
            sideJumpDistanceTravelled = nextDistance;
            sideJumpPreviousProgress = progress;
            sideJumpTimer = hitTitanSide ? 0f : nextTimer;
            if (sideJumpTimer <= 0f)
            {
                sideJumpCooldownTimer = sideJumpCooldown;
                if (!AOTSkillSystem.HasGhost)
                    RestoreGhostTitanCollisions();
            }
        }
        else if (ghostIgnoredColliders.Count > 0)
        {
            RestoreGhostTitanCollisions();
        }

        if (!IsGrappling)
        {
            bool sideBoostActive = sideJumpTimer > 0f;
            if (characterController.isGrounded && !sideBoostActive)
            {
                Vector3 groundHoriz = new Vector3(odmVelocity.x, 0f, odmVelocity.z);
                float groundSpeed = groundHoriz.magnitude;
                if (groundSpeed > 1.6f)
                {
                    RecordLandingMomentum();
                    odmVelocity = Vector3.MoveTowards(groundHoriz, Vector3.zero, 20f * dt);
                    // Use a stronger downward stick vector so CollisionFlags.Below stays solid even at 300+ FPS
                    // without changing gravity or horizontal slide speed.
                    characterController.Move((odmVelocity + Vector3.down * 5f) * dt + sideJumpMovement);
                }
                else
                {
                    odmVelocity = Vector3.zero;
                }
                UpdateCables();
                return;
            }

            // Realistic speed-dependent aerodynamic drag: strong at high release speeds,
            // gentle coasting at low speeds (no fixed stopping duration).
            float airSpeed = odmVelocity.magnitude;
            if (airSpeed > 0.01f)
            {
                float dragDecel = airSpeed * 0.35f + airSpeed * airSpeed * 0.022f;
                odmVelocity = Vector3.MoveTowards(odmVelocity, Vector3.zero, dragDecel * dt);
            }
            else
            {
                odmVelocity = Vector3.zero;
            }
            bool touchingGround = characterController.isGrounded ||
                (playerController != null && playerController.IsGroundSliding);
            float glideLateral = touchingGround ? 0f :
                ((Input.GetKey(TitanKeybinds.right) ? 1f : 0f) - (Input.GetKey(TitanKeybinds.left) ? 1f : 0f));
            if (Mathf.Abs(glideLateral) > 0.01f && odmVelocity.sqrMagnitude > 4f)
            {
                Vector3 horiz = new Vector3(odmVelocity.x, 0f, odmVelocity.z);
                float hSpeed = horiz.magnitude;
                if (hSpeed > 0.1f)
                {
                    Vector3 right = transform.right;
                    right.y = 0f;
                    if (right.sqrMagnitude > 0.001f)
                    {
                        Vector3 steered = (horiz.normalized + right.normalized * (glideLateral * 1.4f * dt)).normalized * hSpeed;
                        odmVelocity.x = steered.x;
                        odmVelocity.z = steered.z;
                    }
                }
            }
            Vector3 glideStep = odmVelocity * dt + sideJumpMovement;
            if (!AOTSkillSystem.HasGhost || !sideBoostActive)
            {
                glideStep = ResolveGrappleTitanCollision(glideStep, out bool hitTitanGlide);
                if (hitTitanGlide)
                    odmVelocity = Vector3.zero;
            }
            Vector3 before = transform.position;
            CollisionFlags moveFlags = characterController.Move(glideStep);
            if (!sideBoostActive && ((moveFlags & CollisionFlags.Below) != 0 || characterController.isGrounded))
            {
                Vector3 landingHoriz = new Vector3(odmVelocity.x, 0f, odmVelocity.z);
                if (landingHoriz.magnitude > 1.6f)
                {
                    RecordLandingMomentum();
                    odmVelocity = landingHoriz;
                    // Keep downward ground contact locked immediately on the landing frame too.
                    characterController.Move(Vector3.down * (5f * dt));
                }
                else
                {
                    odmVelocity = Vector3.zero;
                }
            }
            // Only drain gas and play the gas-flow loop during an active boost.
            // Free air gliding after hook release stays silent and stops cleanly on landing.
            if (sideBoostActive)
                ConsumeGasForDistance(Vector3.Distance(before, transform.position), false);
            UpdateCables();
            return;
        }

        Vector3 target = leftHookActive && rightHookActive
            ? (GetHookPosition(true) + GetHookPosition(false)) * 0.5f
            : GetHookPosition(leftHookActive);
        Vector3 toTarget = target - transform.position;
        float distance = toTarget.magnitude;

        if (leftHookActive && rightHookActive)
        {
            Vector3 toLeft = GetHookPosition(true) - transform.position;
            Vector3 toRight = GetHookPosition(false) - transform.position;
            bool areOpposite = toLeft.sqrMagnitude > 0.25f && toRight.sqrMagnitude > 0.25f &&
                               Vector3.Dot(toLeft.normalized, toRight.normalized) <= -0.5f;
            bool stuckInMiddle = distance <= stopDistance + 1.5f || odmVelocity.sqrMagnitude < 4f;
            if (areOpposite && stuckInMiddle)
            {
                oppositeHookStuckTimer += dt;
                if (oppositeHookStuckTimer >= 1f)
                {
                    oppositeHookStuckTimer = 0f;
                    ReleaseHook(true);
                    ReleaseHook(false);
                    UpdateCables();
                    return;
                }
            }
            else
            {
                oppositeHookStuckTimer = 0f;
            }
        }
        else
        {
            oppositeHookStuckTimer = 0f;
        }

        bool boosting = TitanKeybinds.GetKey(TitanKeybinds.Action.Jump);
        float horizontalInput = (Input.GetKey(TitanKeybinds.right) ? 1f : 0f) -
                                (Input.GetKey(TitanKeybinds.left) ? 1f : 0f);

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
            float targetSpeed = pullSpeed * speedFactor * AOTSkillSystem.GetMovementSpeedMultiplier();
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

        Vector3 grappleStep = odmVelocity * dt + sideJumpMovement;
        if (!AOTSkillSystem.HasGhost || !wasSideJumping)
        {
            grappleStep = ResolveGrappleTitanCollision(grappleStep, out bool hitTitanGrapple);
            if (hitTitanGrapple)
            {
                // Kill only the inward velocity component so the player can still slide sideways around the Titan.
                odmVelocity = Vector3.zero;
            }
        }
        Vector3 movementBefore = transform.position;
        characterController.Move(grappleStep);
        ConsumeGasForDistance(Vector3.Distance(movementBefore, transform.position), IsBoosting);
    }

    Vector3 ResolveGrappleTitanCollision(Vector3 movement, out bool hitTitan)
    {
        hitTitan = false;
        float moveDist = movement.magnitude;
        if (moveDist <= 0.001f || characterController == null) return movement;

        Vector3 castDir = movement / moveDist;
        Vector3 castOrigin = transform.TransformPoint(characterController.center);
        float castRadius = Mathf.Max(0.15f, characterController.radius * Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.z)));
        float halfHeight = Mathf.Max(0f, characterController.height * Mathf.Abs(transform.lossyScale.y) * 0.5f - castRadius);
        Vector3 p1 = castOrigin + Vector3.up * halfHeight;
        Vector3 p2 = castOrigin - Vector3.up * halfHeight;
        RaycastHit[] hits = Physics.CapsuleCastAll(p1, p2, castRadius, castDir, moveDist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float closestTitanDist = float.MaxValue;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || col.transform == transform || col.transform.IsChildOf(transform)) continue;
            TitanHealth titan = col.GetComponentInParent<TitanHealth>();
            if (titan == null || titan.IsDead) continue;
            if (hits[i].distance < closestTitanDist)
            {
                closestTitanDist = hits[i].distance;
                hitTitan = true;
            }
        }
        if (hitTitan)
        {
            float allowed = Mathf.Max(0f, closestTitanDist - 0.05f);
            return castDir * allowed;
        }
        // Fallback depenetration if the player is already overlapping a Cart Titan body collider
        // (CapsuleCastAll does not report distance for colliders that already overlap the start pose).
        var titans = TitanHealth.ActiveTitans;
        for (int i = 0; i < titans.Count; i++)
        {
            TitanHealth titan = titans[i];
            if (titan == null || titan.IsDead || !titan.IsCartAbnormal) continue;
            string[] cartColNames = { "CartBodyCollider", "CartHeadCollider" };
            for (int c = 0; c < cartColNames.Length; c++)
            {
                Transform colTf = titan.transform.Find(cartColNames[c]);
                Collider col = colTf != null ? colTf.GetComponent<Collider>() : null;
                if (col == null || !col.enabled) continue;
                if (Physics.ComputePenetration(
                    characterController, transform.position + movement, transform.rotation,
                    col, col.transform.position, col.transform.rotation,
                    out Vector3 depenDir, out float depenDist) && depenDist > 0.001f)
                {
                    hitTitan = true;
                    movement += depenDir * (depenDist + 0.05f);
                }
            }
        }
        return movement;
    }

    Ray GetCenterCrosshairRay(out Vector2 viewportCenter)
    {
        float screenW = Mathf.Max(1f, Screen.width);
        float screenH = Mathf.Max(1f, Screen.height);
        float screenX = screenW * 0.5f;
        float screenY = screenH * 0.5f;
        viewportCenter = new Vector2(0.5f, 0.5f);
        return playerCamera.ScreenPointToRay(new Vector3(screenX, screenY, 0f));
    }

    bool TryFindHookTarget(bool isLeft, out Transform hitTransform, out Vector3 hitPoint, out float hitDistance,
        out bool isAutoNapeTarget, out TitanHealth autoNapeTitan)
    {
        return TryFindHookTarget(isLeft, out hitTransform, out hitPoint, out hitDistance,
            out isAutoNapeTarget, out autoNapeTitan, out _, null);
    }

    bool TryFindHookTarget(bool isLeft, out Transform hitTransform, out Vector3 hitPoint, out float hitDistance,
        out bool isAutoNapeTarget, out TitanHealth autoNapeTitan, out bool usedFallback, Vector3? avoidWorldPos = null)
    {
        hitTransform = null;
        hitPoint = Vector3.zero;
        hitDistance = 0f;
        isAutoNapeTarget = false;
        autoNapeTitan = null;
        usedFallback = false;
        if (playerCamera == null) return false;

        Ray centerRay = GetCenterCrosshairRay(out Vector2 viewportCenter);
        float maxRange = EffectiveHookRange;

        // 1) Automatic nape lock-on when Passive skill is unlocked and aiming near a living Titan's head/nape.
        if (TryFindAutoNapeTarget(centerRay, viewportCenter, maxRange, out hitTransform, out hitPoint, out hitDistance, out autoNapeTitan))
        {
            isAutoNapeTarget = true;
            return true;
        }

        // 2) Standard hook raycast directly at the center '+' crosshair.
        bool centerHit = RaycastHookSurface(centerRay, maxRange, out Transform centerTransform, out Vector3 centerPoint, out float centerDist);
        bool centerHitIsTitan = centerHit && centerTransform != null && centerTransform.GetComponentInParent<TitanHealth>() != null;

        // 2.5) Close-aim Titan snap for whichever arrow ('>' left / '<' right) is closer to the Titan.
        // Reduces misses when aiming just inches outside the Titan's silhouette against a distant wall.
        if (!centerHitIsTitan &&
            TryFindNearbyTitanForHookSide(isLeft, centerRay, viewportCenter, maxRange, centerHit ? centerDist : maxRange,
                out hitTransform, out hitPoint, out hitDistance))
        {
            usedFallback = true;
            return true;
        }

        if (centerHit)
        {
            hitTransform = centerTransform;
            hitPoint = centerPoint;
            hitDistance = centerDist;
            return true;
        }

        // 3) Fallback when '+' is out of range / misses: find the nearest hookable point on screen,
        // preferring the left half for '>' (left hook) and the right half for '<' (right hook),
        // and keeping '>' and '<' distinct when possible.
        if (TryFindNearestHookableFallback(isLeft, maxRange, avoidWorldPos, out hitTransform, out hitPoint, out hitDistance))
        {
            usedFallback = true;
            return true;
        }

        return false;
    }

    bool RaycastHookSurface(Ray ray, float maxRange, out Transform hitTransform, out Vector3 hitPoint, out float hitDistance)
    {
        hitTransform = null;
        hitPoint = Vector3.zero;
        hitDistance = 0f;

        int count = Physics.RaycastNonAlloc(ray, hookQueryHits, maxRange,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = hookQueryHits[i];
            if (hit.collider == null) continue;
            Transform target = hit.collider.transform;
            if (target == transform || target.IsChildOf(transform)) continue;

            TitanHealth titan = target.GetComponentInParent<TitanHealth>();
            if (titan != null)
                continue;

            if (hit.distance >= nearest) continue;
            nearest = hit.distance;
            hitTransform = target;
            hitPoint = hit.point;
            hitDistance = hit.distance;
            found = true;
        }

        // Check cached living Titan bone capsules/head sphere directly so the face and upper head
        // remain valid hook targets even when the ray misses the root capsule collider,
        // without calling FindObjectsByType or GetComponentInChildren per raycast.
        EnsureTitanBodyCache();
        for (int i = 0; i < cachedTitanBodies.Count; i++)
        {
            TitanBodyCache cache = cachedTitanBodies[i];
            if (cache == null || cache.titan == null || cache.titan.IsDead || !cache.titan.gameObject.activeInHierarchy)
                continue;

            if (TryIntersectTitanBody(ray, cache, Mathf.Min(maxRange, nearest), out Transform bone, out Vector3 bodyPoint, out float bodyDist) &&
                bodyDist < nearest)
            {
                nearest = bodyDist;
                hitTransform = bone;
                hitPoint = bodyPoint;
                hitDistance = bodyDist;
                found = true;
            }
        }
        return found;
    }

    void EnsureTitanBodyCache()
    {
        if (Time.time < nextTitanCacheRefreshTime && cachedTitanBodies.Count > 0)
            return;

        nextTitanCacheRefreshTime = Time.time + TitanCacheRefreshInterval;
        cachedTitanBodies.Clear();

        var titans = TitanHealth.ActiveTitans;
        for (int i = 0; i < titans.Count; i++)
        {
            TitanHealth titan = titans[i];
            if (titan == null || titan.IsDead || !titan.gameObject.activeInHierarchy)
                continue;

            Animator anim = titan.GetComponentInChildren<Animator>();
            Transform[] allBones = (anim != null && anim.isHuman)
                ? System.Array.Empty<Transform>()
                : titan.GetComponentsInChildren<Transform>(false);

            Transform hips = FindTitanBone(anim, allBones, HumanBodyBones.Hips, "mixamorig:Hips");
            Transform head = FindTitanBone(anim, allBones, HumanBodyBones.Head, "mixamorig:Head");
            if (hips == null && head == null)
                continue;

            Transform chest = FindTitanBone(anim, allBones, HumanBodyBones.Chest, "mixamorig:Spine1");
            Transform upperChest = FindTitanBone(anim, allBones, HumanBodyBones.UpperChest, "mixamorig:Spine2");
            Transform neck = FindTitanBone(anim, allBones, HumanBodyBones.Neck, "mixamorig:Neck");
            Transform headTop = null;
            if (head != null && head.childCount > 0)
            {
                for (int c = 0; c < head.childCount; c++)
                {
                    Transform child = head.GetChild(c);
                    if (child == null) continue;
                    if (child.name.Contains("HeadTop") || child.name.Contains("headTop"))
                    {
                        headTop = child;
                        break;
                    }
                }
                if (headTop == null)
                    headTop = head.GetChild(0);
            }

            float refScale = (hips != null && head != null)
                ? Mathf.Max(0.2f, Vector3.Distance(hips.position, head.position))
                : 1f;

            cachedTitanBodies.Add(new TitanBodyCache
            {
                titan = titan,
                animator = anim,
                hips = hips,
                spine = FindTitanBone(anim, allBones, HumanBodyBones.Spine, "mixamorig:Spine"),
                torsoTop = upperChest != null ? upperChest : (chest != null ? chest : neck),
                neck = neck,
                head = head,
                headTop = headTop,
                lUpperArm = FindTitanBone(anim, allBones, HumanBodyBones.LeftUpperArm, "mixamorig:LeftArm"),
                lLowerArm = FindTitanBone(anim, allBones, HumanBodyBones.LeftLowerArm, "mixamorig:LeftForeArm"),
                lHand = FindTitanBone(anim, allBones, HumanBodyBones.LeftHand, "mixamorig:LeftHand"),
                rUpperArm = FindTitanBone(anim, allBones, HumanBodyBones.RightUpperArm, "mixamorig:RightArm"),
                rLowerArm = FindTitanBone(anim, allBones, HumanBodyBones.RightLowerArm, "mixamorig:RightForeArm"),
                rHand = FindTitanBone(anim, allBones, HumanBodyBones.RightHand, "mixamorig:RightHand"),
                lUpperLeg = FindTitanBone(anim, allBones, HumanBodyBones.LeftUpperLeg, "mixamorig:LeftUpLeg"),
                lLowerLeg = FindTitanBone(anim, allBones, HumanBodyBones.LeftLowerLeg, "mixamorig:LeftLeg"),
                lFoot = FindTitanBone(anim, allBones, HumanBodyBones.LeftFoot, "mixamorig:LeftFoot"),
                rUpperLeg = FindTitanBone(anim, allBones, HumanBodyBones.RightUpperLeg, "mixamorig:RightUpLeg"),
                rLowerLeg = FindTitanBone(anim, allBones, HumanBodyBones.RightLowerLeg, "mixamorig:RightLeg"),
                rFoot = FindTitanBone(anim, allBones, HumanBodyBones.RightFoot, "mixamorig:RightFoot"),
                refScale = refScale
            });
        }
    }

    static readonly float[] FallbackRings = { 0.06f, 0.12f, 0.20f, 0.30f, 0.42f, 0.55f };
    const int FallbackRingSamples = 16;

    bool TryFindNearestHookableFallback(bool isLeft, float maxRange, Vector3? avoidWorldPos, out Transform bestTransform, out Vector3 bestPoint, out float bestDistance)
    {
        bestTransform = null;
        bestPoint = Vector3.zero;
        bestDistance = 0f;

        float screenW = Mathf.Max(1f, Screen.width);
        float screenH = Mathf.Max(1f, Screen.height);
        float aspect = screenW / screenH;
        Vector2 center = new Vector2(screenW * 0.5f, screenH * 0.5f);

        // Strictly split the screen down the middle:
        // '>' (left hook) searches ONLY the left half; '<' (right hook) searches ONLY the right half.
        // This guarantees the two indicators never cross over or land on the same point.
        bool found = false;
        float bestScreenDistSqr = float.MaxValue;

        for (int r = 0; r < FallbackRings.Length; r++)
        {
            float radPx = FallbackRings[r] * screenH;
            for (int s = 0; s < FallbackRingSamples; s++)
            {
                float angle = (s / (float)FallbackRingSamples) * Mathf.PI * 2f;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);

                float sx = center.x + cos * radPx * Mathf.Min(aspect, 1.35f);
                float sy = center.y + sin * radPx;

                if (isLeft && sx >= center.x - 1f) continue;
                if (!isLeft && sx <= center.x + 1f) continue;

                if (sx < screenW * 0.04f || sx > screenW * 0.96f ||
                    sy < screenH * 0.06f || sy > screenH * 0.94f)
                    continue;

                Ray ray = playerCamera.ScreenPointToRay(new Vector3(sx, sy, 0f));
                if (!RaycastHookSurface(ray, maxRange, out Transform hitT, out Vector3 hitP, out float hitD))
                    continue;

                float dx = sx - center.x;
                float dy = sy - center.y;
                float scoreSqr = dx * dx + dy * dy + hitD * 0.01f;
                if (scoreSqr < bestScreenDistSqr)
                {
                    bestScreenDistSqr = scoreSqr;
                    bestTransform = hitT;
                    bestPoint = hitP;
                    bestDistance = hitD;
                    found = true;
                }
            }

            // Stop at the closest ring that yielded a valid hookable surface on this half.
            if (found)
                return true;
        }

        return false;
    }

    bool TryFindAutoNapeTarget(Ray ray, Vector2 viewportCenter, float maxRange, out Transform attachTransform,
        out Vector3 napeWorldPos, out float hitDistance, out TitanHealth bestTitan)
    {
        attachTransform = null;
        napeWorldPos = Vector3.zero;
        hitDistance = 0f;
        bestTitan = null;

        if (!AOTSkillSystem.IsAutoNapeLockActive)
            return false;

        float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 16f / 9f;
        float radiusSqr = autoNapeLockViewportRadius * autoNapeLockViewportRadius;
        float bestScore = float.MaxValue;

        EnsureTitanBodyCache();
        for (int i = 0; i < cachedTitanBodies.Count; i++)
        {
            TitanBodyCache cache = cachedTitanBodies[i];
            if (cache == null || cache.titan == null || cache.titan.IsDead || !cache.titan.gameObject.activeInHierarchy) continue;
            TitanHealth titan = cache.titan;

            Vector3 napePos = titan.NapeWorldPosition;
            float distToNape = Vector3.Distance(ray.origin, napePos);
            if (distToNape > maxRange || distToNape < 0.5f) continue;

            Transform headBone = cache.head;
            Transform neckBone = cache.neck;

            Vector3 headPos = headBone != null ? headBone.position : (napePos + titan.NapeHeadwardDirection * 0.45f);

            float headScore = GetReticleViewportDistSqr(headPos, aspect, viewportCenter);
            float napeScore = GetReticleViewportDistSqr(napePos, aspect, viewportCenter);
            float score = Mathf.Min(headScore, napeScore);
            if (score > radiusSqr) continue;

            // Ensure no solid world wall blocks line of sight to the Titan's nape.
            if (Physics.Linecast(ray.origin, napePos, out RaycastHit occluder,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                Transform occT = occluder.transform;
                if (occT != null && occT != titan.transform && !occT.IsChildOf(titan.transform) &&
                    occT != transform && !occT.IsChildOf(transform))
                    continue;
            }

            // Slight distance tie-break when two Titan heads overlap near the reticle.
            float weightedScore = score + (distToNape / Mathf.Max(1f, maxRange)) * 0.0005f;
            if (weightedScore < bestScore)
            {
                bestScore = weightedScore;
                bestTitan = titan;
                napeWorldPos = napePos;
                hitDistance = distToNape;
                attachTransform = neckBone != null ? neckBone
                    : (headBone != null ? headBone
                    : (titan.napePoint != null ? titan.napePoint : titan.transform));
            }
        }

        return bestTitan != null;
    }

    const float CloseTitanSnapViewportRadius = 0.095f;

    bool TryFindNearbyTitanForHookSide(bool isLeft, Ray centerRay, Vector2 viewportCenter, float maxRange,
        float maxAllowedDist, out Transform bestBone, out Vector3 bestPoint, out float bestDist)
    {
        bestBone = null;
        bestPoint = Vector3.zero;
        bestDist = 0f;
        if (playerCamera == null) return false;

        float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 16f / 9f;
        float radiusSqr = CloseTitanSnapViewportRadius * CloseTitanSnapViewportRadius;
        float bestScore = float.MaxValue;

        EnsureTitanBodyCache();
        for (int i = 0; i < cachedTitanBodies.Count; i++)
        {
            TitanBodyCache cache = cachedTitanBodies[i];
            if (cache == null || cache.titan == null || cache.titan.IsDead || !cache.titan.gameObject.activeInHierarchy)
                continue;

            TestCloseTitanBone(cache.titan, cache.hips, isLeft, centerRay, viewportCenter, aspect, maxRange, maxAllowedDist, radiusSqr, ref bestScore, ref bestBone, ref bestPoint, ref bestDist);
            TestCloseTitanBone(cache.titan, cache.spine, isLeft, centerRay, viewportCenter, aspect, maxRange, maxAllowedDist, radiusSqr, ref bestScore, ref bestBone, ref bestPoint, ref bestDist);
            TestCloseTitanBone(cache.titan, cache.torsoTop, isLeft, centerRay, viewportCenter, aspect, maxRange, maxAllowedDist, radiusSqr, ref bestScore, ref bestBone, ref bestPoint, ref bestDist);
            TestCloseTitanBone(cache.titan, cache.neck, isLeft, centerRay, viewportCenter, aspect, maxRange, maxAllowedDist, radiusSqr, ref bestScore, ref bestBone, ref bestPoint, ref bestDist);
            TestCloseTitanBone(cache.titan, cache.head, isLeft, centerRay, viewportCenter, aspect, maxRange, maxAllowedDist, radiusSqr, ref bestScore, ref bestBone, ref bestPoint, ref bestDist);
            TestCloseTitanBone(cache.titan, cache.lUpperArm, isLeft, centerRay, viewportCenter, aspect, maxRange, maxAllowedDist, radiusSqr, ref bestScore, ref bestBone, ref bestPoint, ref bestDist);
            TestCloseTitanBone(cache.titan, cache.lLowerArm, isLeft, centerRay, viewportCenter, aspect, maxRange, maxAllowedDist, radiusSqr, ref bestScore, ref bestBone, ref bestPoint, ref bestDist);
            TestCloseTitanBone(cache.titan, cache.lHand, isLeft, centerRay, viewportCenter, aspect, maxRange, maxAllowedDist, radiusSqr, ref bestScore, ref bestBone, ref bestPoint, ref bestDist);
            TestCloseTitanBone(cache.titan, cache.rUpperArm, isLeft, centerRay, viewportCenter, aspect, maxRange, maxAllowedDist, radiusSqr, ref bestScore, ref bestBone, ref bestPoint, ref bestDist);
            TestCloseTitanBone(cache.titan, cache.rLowerArm, isLeft, centerRay, viewportCenter, aspect, maxRange, maxAllowedDist, radiusSqr, ref bestScore, ref bestBone, ref bestPoint, ref bestDist);
            TestCloseTitanBone(cache.titan, cache.rHand, isLeft, centerRay, viewportCenter, aspect, maxRange, maxAllowedDist, radiusSqr, ref bestScore, ref bestBone, ref bestPoint, ref bestDist);
            TestCloseTitanBone(cache.titan, cache.lUpperLeg, isLeft, centerRay, viewportCenter, aspect, maxRange, maxAllowedDist, radiusSqr, ref bestScore, ref bestBone, ref bestPoint, ref bestDist);
            TestCloseTitanBone(cache.titan, cache.lLowerLeg, isLeft, centerRay, viewportCenter, aspect, maxRange, maxAllowedDist, radiusSqr, ref bestScore, ref bestBone, ref bestPoint, ref bestDist);
            TestCloseTitanBone(cache.titan, cache.rUpperLeg, isLeft, centerRay, viewportCenter, aspect, maxRange, maxAllowedDist, radiusSqr, ref bestScore, ref bestBone, ref bestPoint, ref bestDist);
            TestCloseTitanBone(cache.titan, cache.rLowerLeg, isLeft, centerRay, viewportCenter, aspect, maxRange, maxAllowedDist, radiusSqr, ref bestScore, ref bestBone, ref bestPoint, ref bestDist);
        }

        return bestBone != null;
    }

    void TestCloseTitanBone(TitanHealth titan, Transform bone, bool isLeft, Ray centerRay, Vector2 viewportCenter,
        float aspect, float maxRange, float maxAllowedDist, float radiusSqr,
        ref float bestScore, ref Transform bestBone, ref Vector3 bestPoint, ref float bestDist)
    {
        if (bone == null || titan == null) return;
        Vector3 worldPos = bone.position;
        float dist = Vector3.Distance(centerRay.origin, worldPos);
        if (dist > maxRange || dist < 0.5f || dist > maxAllowedDist + 0.5f) return;

        Vector3 vp = playerCamera.WorldToViewportPoint(worldPos);
        if (vp.z <= 0.5f) return;

        // Only snap the side arrow ('>' left or '<' right) that is on the same side as the Titan.
        if (isLeft && vp.x > viewportCenter.x + 0.01f) return;
        if (!isLeft && vp.x < viewportCenter.x - 0.01f) return;

        float dx = (vp.x - viewportCenter.x) * aspect;
        float dy = vp.y - viewportCenter.y;
        float distSqr = dx * dx + dy * dy;
        if (distSqr > radiusSqr) return;

        float weightedScore = distSqr + (dist / Mathf.Max(1f, maxRange)) * 0.0005f;
        if (weightedScore >= bestScore) return;

        if (Physics.Linecast(centerRay.origin, worldPos, out RaycastHit occluder,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            Transform occT = occluder.transform;
            if (occT != null && occT != titan.transform && !occT.IsChildOf(titan.transform) &&
                occT != transform && !occT.IsChildOf(transform))
                return;
        }

        bestScore = weightedScore;
        bestBone = bone;
        bestPoint = worldPos;
        bestDist = dist;
    }

    float GetReticleViewportDistSqr(Vector3 worldPos, float aspect, Vector2 viewportCenter)
    {
        Vector3 vp = playerCamera.WorldToViewportPoint(worldPos);
        if (vp.z <= 0.5f) return float.MaxValue;
        float dx = (vp.x - viewportCenter.x) * aspect;
        float dy = vp.y - viewportCenter.y;
        return dx * dx + dy * dy;
    }

    static Transform FindTitanBone(Animator anim, Transform[] allBones, HumanBodyBones humanBone, string mixamoName)
    {
        if (anim != null && anim.isHuman)
        {
            Transform t = anim.GetBoneTransform(humanBone);
            if (t != null) return t;
        }
        for (int i = 0; i < allBones.Length; i++)
        {
            Transform t = allBones[i];
            if (t != null && t.name == mixamoName)
                return t;
        }
        return null;
    }

    static bool RayIntersectsBroadSphere(Ray ray, Vector3 center, float radius, float maxRange)
    {
        Vector3 oc = ray.origin - center;
        float b = Vector3.Dot(oc, ray.direction);
        float c = Vector3.Dot(oc, oc) - radius * radius;
        if (c > 0f && b > 0f) return false;
        float disc = b * b - c;
        if (disc < 0f) return false;
        float tNear = Mathf.Max(0f, -b - Mathf.Sqrt(disc));
        return tNear <= maxRange;
    }

    bool TryIntersectTitanBody(Ray ray, TitanBodyCache cache, float maxRange,
        out Transform bestBone, out Vector3 bestPoint, out float bestDist)
    {
        bestBone = null;
        bestPoint = Vector3.zero;
        bestDist = float.MaxValue;
        if (cache == null || (cache.hips == null && cache.head == null))
            return false;

        float refScale = cache.refScale;
        Vector3 hipsPos = cache.hips != null ? cache.hips.position : cache.head.position;
        Vector3 headPos = cache.head != null ? cache.head.position : hipsPos;

        // Cheap broad-phase bounding sphere rejection before testing all 13 bone capsules/spheres.
        Vector3 broadCenter = (hipsPos + headPos) * 0.5f;
        float broadRadius = refScale * 1.45f;
        if (!RayIntersectsBroadSphere(ray, broadCenter, broadRadius, maxRange))
            return false;

        // Torso & head
        TestBoneCapsule(ray, maxRange, cache.hips, cache.spine, refScale * 0.24f, ref bestBone, ref bestPoint, ref bestDist);
        TestBoneCapsule(ray, maxRange, cache.spine, cache.torsoTop, refScale * 0.26f, ref bestBone, ref bestPoint, ref bestDist);
        TestBoneCapsule(ray, maxRange, cache.torsoTop, cache.neck, refScale * 0.22f, ref bestBone, ref bestPoint, ref bestDist);
        TestBoneCapsule(ray, maxRange, cache.neck, cache.head, refScale * 0.14f, ref bestBone, ref bestPoint, ref bestDist);
        if (cache.head != null)
        {
            Vector3 headAxis;
            if (cache.headTop != null && (cache.headTop.position - headPos).sqrMagnitude > 0.0001f)
            {
                headAxis = cache.headTop.position - headPos;
            }
            else
            {
                Vector3 upDir = (cache.neck != null && (headPos - cache.neck.position).sqrMagnitude > 0.0001f)
                    ? (headPos - cache.neck.position).normalized
                    : cache.titan.transform.up;
                headAxis = upDir * (refScale * 0.38f);
            }

            if (headAxis.magnitude < refScale * 0.30f)
                headAxis = headAxis.normalized * (refScale * 0.38f);

            Vector3 headTopPos = headPos + headAxis;

            // Vertical cranial capsule from jaw/mouth hinge (Head bone) up to crown (HeadTop_End)
            TestBoneCapsulePoints(ray, maxRange, cache.head, headPos, headTopPos, refScale * 0.20f, ref bestBone, ref bestPoint, ref bestDist);

            // Forward upper-face sphere covering nose, eyes, brow, and forehead
            Vector3 faceCenter = headPos + headAxis * 0.55f + cache.titan.transform.forward * (refScale * 0.10f);
            TestBoneSphere(ray, maxRange, cache.head, faceCenter, refScale * 0.19f, ref bestBone, ref bestPoint, ref bestDist);
        }

        // Arms
        TestBoneCapsule(ray, maxRange, cache.lUpperArm, cache.lLowerArm, refScale * 0.11f, ref bestBone, ref bestPoint, ref bestDist);
        TestBoneCapsule(ray, maxRange, cache.lLowerArm, cache.lHand, refScale * 0.09f, ref bestBone, ref bestPoint, ref bestDist);
        TestBoneCapsule(ray, maxRange, cache.rUpperArm, cache.rLowerArm, refScale * 0.11f, ref bestBone, ref bestPoint, ref bestDist);
        TestBoneCapsule(ray, maxRange, cache.rLowerArm, cache.rHand, refScale * 0.09f, ref bestBone, ref bestPoint, ref bestDist);

        // Legs
        TestBoneCapsule(ray, maxRange, cache.lUpperLeg, cache.lLowerLeg, refScale * 0.14f, ref bestBone, ref bestPoint, ref bestDist);
        TestBoneCapsule(ray, maxRange, cache.lLowerLeg, cache.lFoot, refScale * 0.11f, ref bestBone, ref bestPoint, ref bestDist);
        TestBoneCapsule(ray, maxRange, cache.rUpperLeg, cache.rLowerLeg, refScale * 0.14f, ref bestBone, ref bestPoint, ref bestDist);
        TestBoneCapsule(ray, maxRange, cache.rLowerLeg, cache.rFoot, refScale * 0.11f, ref bestBone, ref bestPoint, ref bestDist);

        return bestBone != null;
    }

    static void TestBoneSphere(Ray ray, float maxRange, Transform bone, Vector3 center, float radius,
        ref Transform bestBone, ref Vector3 bestPoint, ref float bestDist)
    {
        Vector3 oc = ray.origin - center;
        float b = Vector3.Dot(oc, ray.direction);
        float c = Vector3.Dot(oc, oc) - radius * radius;
        float disc = b * b - c;
        if (disc < 0f) return;
        float t = -b - Mathf.Sqrt(disc);
        if (t < 0f || t > maxRange || t >= bestDist) return;
        bestDist = t;
        bestBone = bone;
        bestPoint = ray.origin + ray.direction * t;
    }

    static void TestBoneCapsule(Ray ray, float maxRange, Transform a, Transform b, float radius,
        ref Transform bestBone, ref Vector3 bestPoint, ref float bestDist)
    {
        if (a == null || b == null) return;
        TestBoneCapsulePoints(ray, maxRange, a, b, a.position, b.position, radius, ref bestBone, ref bestPoint, ref bestDist);
    }

    static void TestBoneCapsulePoints(Ray ray, float maxRange, Transform bone, Vector3 pa, Vector3 pb, float radius,
        ref Transform bestBone, ref Vector3 bestPoint, ref float bestDist)
    {
        TestBoneCapsulePoints(ray, maxRange, bone, bone, pa, pb, radius, ref bestBone, ref bestPoint, ref bestDist);
    }

    static void TestBoneCapsulePoints(Ray ray, float maxRange, Transform boneA, Transform boneB, Vector3 pa, Vector3 pb, float radius,
        ref Transform bestBone, ref Vector3 bestPoint, ref float bestDist)
    {
        Vector3 ab = pb - pa;
        float abLenSq = ab.sqrMagnitude;
        if (abLenSq < 0.0001f)
        {
            TestBoneSphere(ray, maxRange, boneA, pa, radius, ref bestBone, ref bestPoint, ref bestDist);
            return;
        }

        // Approximate capsule surface by finding closest approach between ray and segment AB,
        // then refining the exact sphere surface entry point along the ray.
        Vector3 ao = ray.origin - pa;
        float dDotAb = Vector3.Dot(ray.direction, ab);
        float dDotAo = Vector3.Dot(ray.direction, ao);
        float abDotAo = Vector3.Dot(ab, ao);
        float denom = abLenSq - dDotAb * dDotAb;

        float tRay;
        float sSeg;
        if (Mathf.Abs(denom) > 0.00001f)
        {
            sSeg = Mathf.Clamp01((abDotAo - dDotAb * dDotAo) / denom);
            tRay = sSeg * dDotAb - dDotAo;
        }
        else
        {
            tRay = Mathf.Max(0f, -dDotAo);
            sSeg = Mathf.Clamp01(Vector3.Dot(ray.origin + ray.direction * tRay - pa, ab) / abLenSq);
        }

        if (tRay < 0f || tRay > maxRange) return;
        Vector3 closestOnSeg = pa + ab * sSeg;
        Vector3 closestOnRay = ray.origin + ray.direction * tRay;
        float distSq = (closestOnRay - closestOnSeg).sqrMagnitude;
        float rSq = radius * radius;
        if (distSq > rSq) return;

        float backOff = Mathf.Sqrt(Mathf.Max(0f, rSq - distSq));
        float hitT = Mathf.Max(0f, tRay - backOff);
        if (hitT > maxRange || hitT >= bestDist) return;

        bestDist = hitT;
        bestBone = sSeg > 0.5f ? boneB : boneA;
        bestPoint = ray.origin + ray.direction * hitT;
    }

    float nextFallbackPreviewTime;
    bool cachedLeftFallbackHit;
    Vector3 cachedLeftFallbackPoint;
    float cachedLeftFallbackDist;
    bool cachedRightFallbackHit;
    Vector3 cachedRightFallbackPoint;
    float cachedRightFallbackDist;

    void UpdateHookAvailability()
    {
        leftHookAvailable = rightHookAvailable = false;
        leftHookUsesFallback = rightHookUsesFallback = false;
        leftHookPreviewWorldPos = rightHookPreviewWorldPos = Vector3.zero;
        hasPreviewHookTarget = false;
        previewHookIsAutoNape = false;
        previewHookTitan = null;
        rightHookTargetDistance = 0f;
        if (CurrentGas <= 0f || playerCamera == null) return;

        // Compute the shared center crosshair target ONCE per frame (instead of twice for left and right).
        Ray centerRay = GetCenterCrosshairRay(out Vector2 viewportCenter);
        float maxRange = EffectiveHookRange;

        bool leftHit = false;
        bool rightHit = false;
        bool leftAuto = false;
        bool rightAuto = false;
        bool leftFallback = false;
        bool rightFallback = false;
        Vector3 leftPoint = Vector3.zero;
        Vector3 rightPoint = Vector3.zero;
        float rightDistance = 0f;
        TitanHealth leftTitan = null;
        TitanHealth rightTitan = null;

        if (TryFindAutoNapeTarget(centerRay, viewportCenter, maxRange, out _, out Vector3 autoPoint, out float autoDist, out TitanHealth autoTitan))
        {
            leftHit = rightHit = true;
            leftAuto = rightAuto = true;
            leftPoint = rightPoint = autoPoint;
            rightDistance = autoDist;
            leftTitan = rightTitan = autoTitan;
        }
        else if (RaycastHookSurface(centerRay, maxRange, out Transform centerTransform, out Vector3 centerPoint, out float centerDist))
        {
            bool centerIsTitan = centerTransform != null && centerTransform.GetComponentInParent<TitanHealth>() != null;
            leftHit = rightHit = true;
            leftPoint = rightPoint = centerPoint;
            rightDistance = centerDist;

            if (!centerIsTitan)
            {
                bool leftSnap = TryFindNearbyTitanForHookSide(true, centerRay, viewportCenter, maxRange, centerDist,
                    out _, out Vector3 leftSnapPoint, out float leftSnapDist);
                bool rightSnap = TryFindNearbyTitanForHookSide(false, centerRay, viewportCenter, maxRange, centerDist,
                    out _, out Vector3 rightSnapPoint, out float rightSnapDist);

                if (leftSnap)
                {
                    leftFallback = true;
                    leftPoint = leftSnapPoint;
                    rightDistance = leftSnapDist;
                }
                if (rightSnap)
                {
                    rightFallback = true;
                    rightPoint = rightSnapPoint;
                    rightDistance = rightSnapDist;
                }
            }
        }
        else
        {
            // Throttle only the expensive 96-ray fallback ring preview scan (~30 Hz).
            // FireHook() still executes an immediate live check on button press.
            bool leftSnap = TryFindNearbyTitanForHookSide(true, centerRay, viewportCenter, maxRange, maxRange,
                out _, out Vector3 leftSnapPoint, out float leftSnapDist);
            bool rightSnap = TryFindNearbyTitanForHookSide(false, centerRay, viewportCenter, maxRange, maxRange,
                out _, out Vector3 rightSnapPoint, out float rightSnapDist);

            if (Time.unscaledTime >= nextFallbackPreviewTime)
            {
                nextFallbackPreviewTime = Time.unscaledTime + 0.033f;
                cachedLeftFallbackHit = !leftSnap && TryFindNearestHookableFallback(true, maxRange, null, out _, out cachedLeftFallbackPoint, out cachedLeftFallbackDist);
                cachedRightFallbackHit = !rightSnap && TryFindNearestHookableFallback(false, maxRange, null, out _, out cachedRightFallbackPoint, out cachedRightFallbackDist);
            }
            if (leftSnap)
            {
                leftHit = true;
                leftFallback = true;
                leftPoint = leftSnapPoint;
                rightDistance = leftSnapDist;
            }
            else if (cachedLeftFallbackHit)
            {
                leftHit = true;
                leftFallback = true;
                leftPoint = cachedLeftFallbackPoint;
            }
            if (rightSnap)
            {
                rightHit = true;
                rightFallback = true;
                rightPoint = rightSnapPoint;
                rightDistance = rightSnapDist;
            }
            else if (cachedRightFallbackHit)
            {
                rightHit = true;
                rightFallback = true;
                rightPoint = cachedRightFallbackPoint;
                rightDistance = cachedRightFallbackDist;
            }
        }

        leftHookAvailable = leftHit && !leftHookActive && Time.time >= leftHookNextFireTime;
        rightHookAvailable = rightHit && !rightHookActive && Time.time >= rightHookNextFireTime;
        leftHookUsesFallback = leftHit && leftFallback;
        rightHookUsesFallback = rightHit && rightFallback;
        leftHookPreviewWorldPos = leftPoint;
        rightHookPreviewWorldPos = rightPoint;
        if (rightHit) rightHookTargetDistance = rightDistance;

        if (leftHit && leftAuto)
        {
            hasPreviewHookTarget = true;
            previewHookWorldPos = leftPoint;
            previewHookIsAutoNape = true;
            previewHookTitan = leftTitan;
        }
        else if (rightHit && rightAuto)
        {
            hasPreviewHookTarget = true;
            previewHookWorldPos = rightPoint;
            previewHookIsAutoNape = true;
            previewHookTitan = rightTitan;
        }
        else if (rightHit)
        {
            hasPreviewHookTarget = true;
            previewHookWorldPos = rightPoint;
        }
        else if (leftHit)
        {
            hasPreviewHookTarget = true;
            previewHookWorldPos = leftPoint;
        }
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
        float distanceCost = distance * gasDrainPerMeter * AOTSkillSystem.GetGasConsumptionMultiplier();
        float regularShare = distanceCost * (1f - boostShare);
        float boostCost = distanceCost * boostShare;
        float previousGas = CurrentGas;
        CurrentGas = Mathf.Max(0f, CurrentGas - regularShare - boostCost);
        if (previousGas > 0f && CurrentGas <= 0f && AOTProgression.MissionActive &&
            !AOTFamilySystem.SpringerUsedThisMission && AOTFamilySystem.IsActiveFamily(AOTFamilyId.Springer))
        {
            AOTFamilySystem.MarkSpringerUsed();
            RestoreGasPercent(0.50f);
        }
        if (CurrentGas <= 0f) StopAllODM();
    }

    void RecordLandingMomentum()
    {
        float horizSpeed = HorizontalMomentumSpeed;
        if (horizSpeed >= 3.2f)
        {
            LastLandingHorizontalSpeed = horizSpeed;
            LandingEventCounter++;
        }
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
    }

    public void ApplyExternalVelocity(Vector3 horizontalVelocity)
    {
        horizontalVelocity.y = 0f;
        odmVelocity = horizontalVelocity;
        IsBoosting = false;
        backJumpTimer = forwardBoostTimer = sideJumpTimer = 0f;
    }

    void UpdateGasFlowAudio()
    {
        if (gasFlowAudioSource == null)
            return;

        bool shouldPlay = gasFlowRequested && CurrentGas > 0f;
        if (shouldPlay && !gasFlowAudioSource.isPlaying)
            gasFlowAudioSource.Play();

        float targetVolume = shouldPlay ? 0.10f * AOTAudioSettings.EffectGain : 0f;
        float fadeSpeed = shouldPlay ? 6f : 8f;
        gasFlowVolume = Mathf.MoveTowards(gasFlowVolume, targetVolume, fadeSpeed * Time.unscaledDeltaTime);
        gasFlowAudioSource.volume = gasFlowVolume;

        if (!shouldPlay && gasFlowVolume <= 0.001f && gasFlowAudioSource.isPlaying)
        {
            gasFlowAudioSource.Stop();
            gasFlowVolume = 0f;
        }
    }

    static readonly System.Collections.Generic.List<TitanODMController> activeControllers =
        new System.Collections.Generic.List<TitanODMController>();

    void OnEnable()
    {
        if (!activeControllers.Contains(this))
            activeControllers.Add(this);
    }

    public static void RefreshHooksForTitan(Transform titanRoot)
    {
        if (titanRoot == null) return;
        for (int i = 0; i < activeControllers.Count; i++)
        {
            TitanODMController ctrl = activeControllers[i];
            if (ctrl == null) continue;
            bool leftOnTitan = ctrl.leftHookActive && ctrl.leftHookTarget != null &&
                (ctrl.leftHookTarget == titanRoot || ctrl.leftHookTarget.IsChildOf(titanRoot));
            bool rightOnTitan = ctrl.rightHookActive && ctrl.rightHookTarget != null &&
                (ctrl.rightHookTarget == titanRoot || ctrl.rightHookTarget.IsChildOf(titanRoot));
            if (leftOnTitan || rightOnTitan)
                ctrl.UpdateCables();
        }
    }

    public static void ReleaseAllHooksOnTarget(Transform target)
    {
        if (target == null) return;
        for (int i = 0; i < activeControllers.Count; i++)
        {
            TitanODMController ctrl = activeControllers[i];
            if (ctrl != null)
                ctrl.ReleaseHooksOnTarget(target);
        }
    }

    private readonly List<Collider> ghostIgnoredColliders = new List<Collider>(16);

    Vector3 ResolveBoostTitanCollision(Vector3 movement, out bool hitTitan)
    {
        hitTitan = false;
        if (AOTSkillSystem.HasGhost)
        {
            EnableGhostTitanPassThrough();
            return movement;
        }

        float moveDist = movement.magnitude;
        if (moveDist <= 0.001f || characterController == null) return movement;

        Vector3 castDir = movement / moveDist;
        Vector3 castOrigin = transform.TransformPoint(characterController.center);
        float castRadius = Mathf.Max(0.15f, characterController.radius * Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.z)));
        float halfHeight = Mathf.Max(0f, characterController.height * Mathf.Abs(transform.lossyScale.y) * 0.5f - castRadius);
        Vector3 p1 = castOrigin + Vector3.up * halfHeight;
        Vector3 p2 = castOrigin - Vector3.up * halfHeight;
        RaycastHit[] hits = Physics.CapsuleCastAll(p1, p2, castRadius, castDir, moveDist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float closestTitanDist = float.MaxValue;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || col.transform == transform || col.transform.IsChildOf(transform)) continue;
            TitanHealth titan = col.GetComponentInParent<TitanHealth>();
            if (titan == null || titan.IsDead) continue;
            if (hits[i].distance < closestTitanDist)
            {
                closestTitanDist = hits[i].distance;
                hitTitan = true;
            }
        }
        if (hitTitan)
        {
            float allowed = Mathf.Max(0f, closestTitanDist - 0.05f);
            return castDir * allowed;
        }
        return movement;
    }

    void EnableGhostTitanPassThrough()
    {
        if (characterController == null || ghostIgnoredColliders.Count > 0) return;
        var titans = TitanHealth.ActiveTitans;
        for (int i = 0; i < titans.Count; i++)
        {
            TitanHealth titan = titans[i];
            if (titan == null || titan.IsDead) continue;
            Collider[] cols = titan.GetComponents<Collider>();
            for (int c = 0; c < cols.Length; c++)
            {
                Collider col = cols[c];
                if (col == null || !col.enabled) continue;
                Physics.IgnoreCollision(characterController, col, true);
                ghostIgnoredColliders.Add(col);
            }
        }
    }

    void RestoreGhostTitanCollisions()
    {
        if (ghostIgnoredColliders.Count == 0) return;
        if (characterController != null)
        {
            for (int i = 0; i < ghostIgnoredColliders.Count; i++)
            {
                Collider col = ghostIgnoredColliders[i];
                if (col != null)
                    Physics.IgnoreCollision(characterController, col, false);
            }
        }
        ghostIgnoredColliders.Clear();
    }

    void OnDisable()
    {
        RestoreGhostTitanCollisions();
        activeControllers.Remove(this);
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

    public void RestoreGasPercent(float percent)
    {
        if (GasCapacity <= 0f || percent <= 0f) return;
        CurrentGas = Mathf.Clamp(CurrentGas + GasCapacity * percent, 0f, GasCapacity);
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

    float BackJumpArc(float progress, float height)
    {
        float t = Mathf.Clamp01(progress);
        // Smooth upward boost that peaks high and retains ~68% net altitude gain at the end,
        // so chaining double-S boosts after starting to descend actually climbs higher.
        float arch = height * 4f * t * (1f - t) * 0.42f;
        float lift = height * (1f - (1f - t) * (1f - t)) * 0.68f;
        return arch + lift;
    }


    public void ForceReleaseAllHooks()
    {
        ReleaseHook(true);
        ReleaseHook(false);
        if (leftCable != null) leftCable.enabled = false;
        if (rightCable != null) rightCable.enabled = false;
        if (leftHookMarker != null) leftHookMarker.enabled = false;
        if (rightHookMarker != null) rightHookMarker.enabled = false;
        leftMarkerActive = false;
        rightMarkerActive = false;
    }

    public void ReleaseHooksOnTarget(Transform destroyedTarget)
    {
        if (destroyedTarget == null) return;

        if (leftHookTarget != null &&
            (leftHookTarget == destroyedTarget || leftHookTarget.IsChildOf(destroyedTarget)))
        {
            ReleaseHook(true);
            if (leftCable != null) leftCable.enabled = false;
            if (leftHookMarker != null) leftHookMarker.enabled = false;
            leftMarkerActive = false;
        }

        if (rightHookTarget != null &&
            (rightHookTarget == destroyedTarget || rightHookTarget.IsChildOf(destroyedTarget)))
        {
            ReleaseHook(false);
            if (rightCable != null) rightCable.enabled = false;
            if (rightHookMarker != null) rightHookMarker.enabled = false;
            rightMarkerActive = false;
        }
    }
}
