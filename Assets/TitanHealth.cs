
using UnityEngine;
using UnityEngine.UI;

public class TitanHealth : MonoBehaviour
{
    public static readonly System.Collections.Generic.List<TitanHealth> ActiveTitans = new System.Collections.Generic.List<TitanHealth>();

    [Header("Health")]
    public int maxHealth = 3;
    public Transform napePoint;
    [Header("Nape Target")]
    [Min(0f)] public float napeBackOffset = 0.35f;
    [Min(0f)] public float napeHeadwardOffset = 0.05f;

    [Header("Health Bar")]
    public float barHeight = 3.5f;
    public float barWidth = 1.5f;
    public Vector3 barOffset = new Vector3(0f, 0.5f, 0f);

    private float currentHealth;
    private Canvas healthCanvas;
    private Image healthFill;
    private Camera mainCamera;
    [Header("Damage Flash")]
    public float flashDuration = 0.4f;

    private Renderer[] titanRenderers;
    private MaterialPropertyBlock[] originalPropertyBlocks;
    private MaterialPropertyBlock flashPropertyBlock;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private float flashTimer;
    private bool isFlashing;
    private bool deathHandled;
    private Transform neckBone;
    private Transform headBone;
    private Transform headTopBone;
    private Transform hipsBone;
    private Transform leftLegBone;
    private Transform rightLegBone;
    private Transform leftFootBone;
    private Transform rightFootBone;
    private Transform leftUpperArmBone;
    private Transform leftForeArmBone;
    private Transform leftHandBone;
    private Transform rightUpperArmBone;
    private Transform rightForeArmBone;
    private Transform rightHandBone;
    private Vector3 napeAnchorLocalPosition;
    private Vector3 initialNeckLocalPosition;
    private bool hasNapeAnchor;
    private bool networkManaged;
    private double localWeakPointMarkExpiresAt;
    private bool useNetworkWeakPointMark;
    private double networkWeakPointMarkExpiresAt;
    private double localBlindExpiresAt;
    private byte localBlindedEyeSide; // 0 = None, 1 = Left, 2 = Right
    private bool useNetworkBlindState;
    private double networkBlindExpiresAt;
    private byte networkBlindedEyeSide;
    private double localKnockdownExpiresAt;
    private byte localKnockdownLegSide; // 0 = None, 1 = Left, 2 = Right
    private bool useNetworkKnockdownState;
    private double networkKnockdownExpiresAt;
    private byte networkKnockdownLegSide;
    private double localLeftArmDisableExpiresAt;
    private double localRightArmDisableExpiresAt;
    private bool useNetworkArmDisableState;
    private double networkLeftArmDisableExpiresAt;
    private double networkRightArmDisableExpiresAt;
    private TitanAI titanAi;

    [Header("Face Blind Hitbox")]
    [Tooltip("Forward offset from head bone to the front of the face (in cranial-height units).")]
    public float faceForwardOffset = 0.42f;
    [Tooltip("Vertical offset from head bone along the head axis to the eyes (in cranial-height units).")]
    public float eyeHeightOffset = 0.44f;
    [Tooltip("Horizontal half-spacing between left and right eyes (in cranial-height units).")]
    public float eyeHalfSpacing = 0.20f;
    [Tooltip("Hit radius around each eye for triggering face blind (in cranial-height units).")]
    [Min(0.05f)] public float eyeHitRadius = 0.45f;

    [Header("Leg Knockdown Hitbox")]
    [Tooltip("Hit radius around each ankle/foot for knocking the Titan down (in cranial-height units).")]
    [Min(0.1f)] public float ankleHitRadius = 0.55f;

    [Header("Arm Disable")]
    [Tooltip("How long a hit arm stays disabled and pulled inward (seconds).")]
    [Min(1f)] public float armDisableDuration = 9f;
    [Tooltip("Legacy fallback multiplier for arm hit radius (runtime uses hook capsule proportions: 0.11x upper, 0.09x forearm torso height).")]
    [Min(0.1f)] public float armHitRadius = 0.29f;

    public int CurrentHealth => Mathf.CeilToInt(currentHealth);
    public bool IsDead => deathHandled || currentHealth <= 0;
    public bool IsWeakPointMarked
    {
        get
        {
            if (IsDead) return false;
            if (useNetworkWeakPointMark)
            {
                var nm = Unity.Netcode.NetworkManager.Singleton;
                return nm != null && nm.ServerTime.Time < networkWeakPointMarkExpiresAt;
            }
            return Time.timeAsDouble < localWeakPointMarkExpiresAt;
        }
    }
    public bool IsBlinded
    {
        get
        {
            if (IsDead) return false;
            if (useNetworkBlindState)
            {
                var nm = Unity.Netcode.NetworkManager.Singleton;
                return nm != null && nm.ServerTime.Time < networkBlindExpiresAt && networkBlindedEyeSide != 0;
            }
            return Time.timeAsDouble < localBlindExpiresAt && localBlindedEyeSide != 0;
        }
    }
    public byte BlindedEyeSide => IsBlinded ? (useNetworkBlindState ? networkBlindedEyeSide : localBlindedEyeSide) : (byte)0;
    public float FaceBlindDuration => titanAi != null ? Mathf.Max(0.5f, titanAi.faceBlindDuration) : 10f;
    public bool IsKnockedDown
    {
        get
        {
            if (IsDead) return false;
            if (useNetworkKnockdownState)
            {
                var nm = Unity.Netcode.NetworkManager.Singleton;
                return nm != null && nm.ServerTime.Time < networkKnockdownExpiresAt && networkKnockdownLegSide != 0;
            }
            return Time.timeAsDouble < localKnockdownExpiresAt && localKnockdownLegSide != 0;
        }
    }
    public byte KnockdownLegSide => IsKnockedDown ? (useNetworkKnockdownState ? networkKnockdownLegSide : localKnockdownLegSide) : (byte)0;
    public float KnockdownDuration => titanAi != null ? Mathf.Max(1f, titanAi.legKnockdownDuration) : 8f;
    public bool IsCartAbnormal => titanAi != null && titanAi.isCartTitan;
    public float AnkleHitRadius => Mathf.Max(0.25f, ankleHitRadius * HeadWorldScale);
    public bool HasLegBones => (leftFootBone != null || leftLegBone != null) && (rightFootBone != null || rightLegBone != null);
    public bool IsLeftArmDisabled => !IsDead && (useNetworkArmDisableState
        ? IsBeforeServerTime(networkLeftArmDisableExpiresAt)
        : Time.timeAsDouble < localLeftArmDisableExpiresAt);
    public bool IsRightArmDisabled => !IsDead && (useNetworkArmDisableState
        ? IsBeforeServerTime(networkRightArmDisableExpiresAt)
        : Time.timeAsDouble < localRightArmDisableExpiresAt);
    public bool IsArmDisabled(byte armSide) => armSide == 1 ? IsLeftArmDisabled : (armSide == 2 && IsRightArmDisabled);
    public float ArmDisableDuration => Mathf.Max(1f, armDisableDuration);

    static bool IsBeforeServerTime(double expiryTime)
    {
        var networkManager = Unity.Netcode.NetworkManager.Singleton;
        return networkManager != null && networkManager.ServerTime.Time < expiryTime;
    }
    public float HookRefScale
    {
        get
        {
            if (hipsBone != null && headBone != null)
                return Mathf.Max(0.2f, Vector3.Distance(hipsBone.position, headBone.position));
            return HeadWorldScale / 0.38f;
        }
    }
    public float UpperArmHitRadius => Mathf.Max(0.12f, HookRefScale * 0.11f);
    public float ForeArmHitRadius => Mathf.Max(0.10f, HookRefScale * 0.09f);
    public float ArmHitRadius => UpperArmHitRadius;
    public bool HasArmBones(bool leftArm)
    {
        return leftArm
            ? (leftUpperArmBone != null && leftForeArmBone != null && leftHandBone != null)
            : (rightUpperArmBone != null && rightForeArmBone != null && rightHandBone != null);
    }
    public bool TryGetArmSegment(bool leftArm, out Vector3 upperPos, out Vector3 elbowPos, out Vector3 handPos)
    {
        Transform upper = leftArm ? leftUpperArmBone : rightUpperArmBone;
        Transform fore = leftArm ? leftForeArmBone : rightForeArmBone;
        Transform hand = leftArm ? leftHandBone : rightHandBone;
        if (upper != null && fore != null && hand != null)
        {
            upperPos = upper.position;
            elbowPos = fore.position;
            handPos = hand.position;
            return true;
        }
        upperPos = elbowPos = handPos = Vector3.zero;
        return false;
    }
    public Vector3 GetFootWorldPosition(bool leftFoot)
    {
        Transform foot = leftFoot ? leftFootBone : rightFootBone;
        Transform calf = leftFoot ? leftLegBone : rightLegBone;
        if (foot != null && calf != null)
            return Vector3.Lerp(foot.position, calf.position, 0.25f);
        if (foot != null) return foot.position;
        if (calf != null) return calf.position;
        float sideSign = leftFoot ? -1f : 1f;
        return transform.position + transform.right * (sideSign * 0.6f) + Vector3.up * 0.4f;
    }
    public Vector3 HeadAxisDirection
    {
        get
        {
            if (headBone != null && headTopBone != null && IsValidHeadTopBone(headBone, headTopBone))
            {
                Vector3 dir = headTopBone.position - headBone.position;
                if (dir.sqrMagnitude > 0.0001f) return dir.normalized;
            }
            if (neckBone != null && headBone != null)
            {
                Vector3 dir = headBone.position - neckBone.position;
                if (dir.sqrMagnitude > 0.0001f) return dir.normalized;
            }
            return transform.up;
        }
    }
    bool IsValidHeadTopBone(Transform head, Transform candidateTop)
    {
        if (head == null || candidateTop == null) return false;
        float headDist = Vector3.Distance(head.position, candidateTop.position);
        if (hipsBone != null)
        {
            float torsoHeight = Vector3.Distance(hipsBone.position, head.position);
            if (torsoHeight > 0.2f && headDist < torsoHeight * 0.22f)
                return false;
        }
        return headDist > 0.35f;
    }
    public float HeadWorldScale
    {
        get
        {
            if (headBone != null && headTopBone != null && IsValidHeadTopBone(headBone, headTopBone))
            {
                float headHeight = Vector3.Distance(headBone.position, headTopBone.position);
                if (headHeight > 0.1f) return headHeight;
            }
            if (hipsBone != null && headBone != null)
            {
                float torsoHeight = Vector3.Distance(hipsBone.position, headBone.position);
                if (torsoHeight > 0.2f) return torsoHeight * 0.38f;
            }
            if (neckBone != null && headBone != null)
            {
                float neckLen = Vector3.Distance(neckBone.position, headBone.position);
                if (neckLen > 0.05f) return neckLen * 2.5f;
            }
            return Mathf.Max(0.8f, Mathf.Abs(transform.lossyScale.y) * 0.25f);
        }
    }
    public float FaceHitRadius => Mathf.Max(0.15f, eyeHitRadius * HeadWorldScale);
    public bool HasHeadBone => headBone != null;
    public Vector3 GetEyeWorldPosition(bool leftEye)
    {
        Vector3 headPos = headBone != null ? headBone.position : (transform.position + Vector3.up * (barHeight * 0.85f));
        float scale = HeadWorldScale;
        float sideSign = leftEye ? -1f : 1f;
        return headPos
            + transform.forward * (faceForwardOffset * scale)
            + HeadAxisDirection * (eyeHeightOffset * scale)
            + transform.right * (eyeHalfSpacing * scale * sideSign);
    }
    public float WeakPointDamageMultiplier => IsWeakPointMarked ? AOTSkillSystem.WeakPointSenseDamageMultiplier : 1f;
    public Vector3 MarkerWorldPosition => headBone != null ? headBone.position + Vector3.up * 1.4f : (transform.position + Vector3.up * (barHeight + 1.2f));
    public Vector3 NapeHeadwardDirection
    {
        get
        {
            if (neckBone == null || headBone == null)
                return transform.up;

            Vector3 direction = headBone.position - neckBone.position;
            return direction.sqrMagnitude < 0.0001f ? transform.up : direction.normalized;
        }
    }

    public Vector3 NapeWorldPosition
    {
        get
        {
            if (hasNapeAnchor)
            {
                Vector3 animatedOffset = neckBone != null
                    ? transform.InverseTransformPoint(neckBone.position) - initialNeckLocalPosition
                    : Vector3.zero;
                return transform.TransformPoint(napeAnchorLocalPosition + animatedOffset);
            }

            if (neckBone != null)
                return neckBone.position + NapeHeadwardDirection * napeHeadwardOffset -
                       transform.forward * napeBackOffset;

            return napePoint != null ? napePoint.position : transform.position;
        }
    }

    public void ConfigureForMission(int health)
    {
        maxHealth = Mathf.Max(1, health);
        currentHealth = maxHealth;
        UpdateHealthBar();
    }

    void Awake()
    {
        currentHealth = maxHealth;
        titanAi = GetComponent<TitanAI>();
        Animator[] animators = GetComponentsInChildren<Animator>(true);
        Animator animator = null;
        for (int i = 0; i < animators.Length; i++)
        {
            Animator candidate = animators[i];
            if (candidate != null && candidate.isHuman && candidate.avatar != null && candidate.avatar.isValid)
            {
                animator = candidate;
                break;
            }
        }
        if (animator != null)
        {
            hipsBone = animator.GetBoneTransform(HumanBodyBones.Hips);
            neckBone = animator.GetBoneTransform(HumanBodyBones.Neck);
            headBone = animator.GetBoneTransform(HumanBodyBones.Head);
            leftLegBone = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            rightLegBone = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            leftFootBone = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            rightFootBone = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            leftUpperArmBone = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            leftForeArmBone = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            leftHandBone = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            rightUpperArmBone = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            rightForeArmBone = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            rightHandBone = animator.GetBoneTransform(HumanBodyBones.RightHand);
            if (headBone != null && headBone.childCount > 0)
            {
                for (int c = 0; c < headBone.childCount; c++)
                {
                    Transform child = headBone.GetChild(c);
                    if (child == null) continue;
                    if (child.name.Contains("HeadTop") || child.name.Contains("headTop"))
                    {
                        headTopBone = child;
                        break;
                    }
                }
            }
            TitanLegKnockdownIK legIk = animator.GetComponent<TitanLegKnockdownIK>();
            if (legIk == null) legIk = animator.gameObject.AddComponent<TitanLegKnockdownIK>();
            legIk.Initialize(this);
            TitanFaceBlindIK blindIk = animator.GetComponent<TitanFaceBlindIK>();
            if (blindIk == null) blindIk = animator.gameObject.AddComponent<TitanFaceBlindIK>();
            blindIk.Initialize(this);
            TitanArmDisableIK armIk = animator.GetComponent<TitanArmDisableIK>();
            if (armIk == null) armIk = animator.gameObject.AddComponent<TitanArmDisableIK>();
            armIk.Initialize(this);
            TitanAttackIK attackIk = animator.GetComponent<TitanAttackIK>();
            if (attackIk == null) attackIk = animator.gameObject.AddComponent<TitanAttackIK>();
            attackIk.Initialize(this);
            TitanTwistBoneFix twistFix = animator.GetComponent<TitanTwistBoneFix>();
            if (twistFix == null) twistFix = animator.gameObject.AddComponent<TitanTwistBoneFix>();
            twistFix.Initialize(animator);
            if (!twistFix.HasTwistBones && !twistFix.CanGroundSnap)
                twistFix.enabled = false;
            if (titanAi != null && titanAi.isCartTitan)
            {
                TitanCartCrawlerIK crawlerIk = animator.GetComponent<TitanCartCrawlerIK>();
                if (crawlerIk == null) crawlerIk = animator.gameObject.AddComponent<TitanCartCrawlerIK>();
                crawlerIk.Initialize(this);
            }
        }
        else
        {
            // Fallback for Titans whose Animator has no valid Humanoid avatar (e.g. Generic or null avatar).
            Transform[] allTransforms = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform t = allTransforms[i];
                if (t == null) continue;
                string n = t.name;
                if (hipsBone == null && (n == "mixamorig:Hips" || n == "Hips")) hipsBone = t;
                else if (neckBone == null && (n == "mixamorig:Neck" || n == "Neck")) neckBone = t;
                else if (headBone == null && (n == "mixamorig:Head" || n == "Head")) headBone = t;
                else if (headTopBone == null && (n.Contains("HeadTop") || n.Contains("headTop"))) headTopBone = t;
                else if (leftLegBone == null && (n == "mixamorig:LeftLeg" || n == "LeftLeg")) leftLegBone = t;
                else if (rightLegBone == null && (n == "mixamorig:RightLeg" || n == "RightLeg")) rightLegBone = t;
                else if (leftFootBone == null && (n == "mixamorig:LeftFoot" || n == "LeftFoot")) leftFootBone = t;
                else if (rightFootBone == null && (n == "mixamorig:RightFoot" || n == "RightFoot")) rightFootBone = t;
                else if (leftUpperArmBone == null && (n == "mixamorig:LeftArm" || n == "LeftArm")) leftUpperArmBone = t;
                else if (leftForeArmBone == null && (n == "mixamorig:LeftForeArm" || n == "LeftForeArm")) leftForeArmBone = t;
                else if (leftHandBone == null && (n == "mixamorig:LeftHand" || n == "LeftHand")) leftHandBone = t;
                else if (rightUpperArmBone == null && (n == "mixamorig:RightArm" || n == "RightArm")) rightUpperArmBone = t;
                else if (rightForeArmBone == null && (n == "mixamorig:RightForeArm" || n == "RightForeArm")) rightForeArmBone = t;
                else if (rightHandBone == null && (n == "mixamorig:RightHand" || n == "RightHand")) rightHandBone = t;
            }
            GameObject ikHost = animators.Length > 0 && animators[0] != null ? animators[0].gameObject : gameObject;
            TitanLegKnockdownIK legIk = ikHost.GetComponent<TitanLegKnockdownIK>();
            if (legIk == null) legIk = ikHost.AddComponent<TitanLegKnockdownIK>();
            legIk.Initialize(this);
            TitanFaceBlindIK blindIk = ikHost.GetComponent<TitanFaceBlindIK>();
            if (blindIk == null) blindIk = ikHost.AddComponent<TitanFaceBlindIK>();
            blindIk.Initialize(this);
            TitanArmDisableIK armIk = ikHost.GetComponent<TitanArmDisableIK>();
            if (armIk == null) armIk = ikHost.AddComponent<TitanArmDisableIK>();
            armIk.Initialize(this);
            TitanAttackIK attackIk = ikHost.GetComponent<TitanAttackIK>();
            if (attackIk == null) attackIk = ikHost.AddComponent<TitanAttackIK>();
            attackIk.Initialize(this);
        }
        if (napePoint != null)
        {
            hasNapeAnchor = true;
            napeAnchorLocalPosition = transform.InverseTransformPoint(napePoint.position);
            if (neckBone != null)
                initialNeckLocalPosition = transform.InverseTransformPoint(neckBone.position);
        }

        mainCamera = Camera.main;
        titanRenderers = GetComponentsInChildren<Renderer>();
        originalPropertyBlocks = new MaterialPropertyBlock[titanRenderers.Length];
        flashPropertyBlock = new MaterialPropertyBlock();

        for (int i = 0; i < titanRenderers.Length; i++)
        {
            originalPropertyBlocks[i] = new MaterialPropertyBlock();
            titanRenderers[i].GetPropertyBlock(originalPropertyBlocks[i]);
        }
        CreateHealthBar();
        UpdateHealthBar();
        float inheritedScale = Mathf.Max(0.0001f,
            Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Max(Mathf.Abs(transform.lossyScale.y), Mathf.Abs(transform.lossyScale.z))));
        if (healthCanvas != null)
            healthCanvas.transform.localScale = Vector3.one * (0.01f / inheritedScale);
    }

    void OnEnable()
    {
        if (!ActiveTitans.Contains(this))
            ActiveTitans.Add(this);
    }

    void OnDisable()
    {
        ActiveTitans.Remove(this);
    }

    void LateUpdate()
    {
        if (healthCanvas == null || IsDead)
            return;

        if (mainCamera == null)
            mainCamera = Camera.main;

        if (mainCamera != null)
        {
            Vector3 toTitan = transform.position - mainCamera.transform.position;
            if (toTitan.sqrMagnitude > 140f * 140f)
                return;

            healthCanvas.transform.position =
                transform.position + Vector3.up * barHeight + barOffset;
            healthCanvas.transform.rotation =
                mainCamera.transform.rotation;
        }
        else
        {
            healthCanvas.transform.position =
                transform.position + Vector3.up * barHeight + barOffset;
        }
    }

    void CreateHealthBar()
    {
        GameObject canvasObject = new GameObject("Titan Health Bar");

        canvasObject.transform.SetParent(transform);
        canvasObject.transform.localPosition = Vector3.zero;

        healthCanvas = canvasObject.AddComponent<Canvas>();
        healthCanvas.renderMode = RenderMode.WorldSpace;
        healthCanvas.sortingOrder = 10;

        CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 10f;

        RectTransform canvasRect =
            canvasObject.GetComponent<RectTransform>();

        canvasRect.sizeDelta = new Vector2(Mathf.Max(0.2f, barWidth) * 100f, 20f);
        canvasRect.localScale = Vector3.one;

        GameObject backgroundObject = new GameObject("Background");
        backgroundObject.transform.SetParent(canvasObject.transform, false);

        Image background = backgroundObject.AddComponent<Image>();
        background.color = Color.black;

        RectTransform backgroundRect =
            background.GetComponent<RectTransform>();

        backgroundRect.anchorMin = Vector2.zero;
        backgroundRect.anchorMax = Vector2.one;
        backgroundRect.offsetMin = Vector2.zero;
        backgroundRect.offsetMax = Vector2.zero;

        GameObject fillObject = new GameObject("Health Fill");
        fillObject.transform.SetParent(backgroundObject.transform, false);

        healthFill = fillObject.AddComponent<Image>();
        healthFill.color = Color.red;
        healthFill.type = Image.Type.Filled;
        healthFill.fillMethod = Image.FillMethod.Horizontal;
        healthFill.fillOrigin = (int)Image.OriginHorizontal.Left;
        healthFill.fillAmount = 1f;

        RectTransform fillRect =
            fillObject.GetComponent<RectTransform>();

        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.offsetMin = new Vector2(0.02f, 0.02f);
        fillRect.offsetMax = new Vector2(-0.02f, -0.02f);
    }

    public void TakeDamage(int damage) => TakeDamage((float)damage, NapeWorldPosition, -transform.forward);

    public void TakeDamage(float damage) => TakeDamage(damage, NapeWorldPosition, -transform.forward);

    public void TakeDamage(float damage, Vector3 hitPoint, Vector3 hitNormal, bool deadlyStrike = false)
    {
        AOTNetworkTitan networkTitan = GetComponent<AOTNetworkTitan>();
        if (networkManaged && networkTitan != null && networkTitan.IsSpawned)
        {
            networkTitan.RequestDamage(damage, hitPoint, hitNormal, deadlyStrike);
            return;
        }

        ApplyDamage(damage, false, hitPoint, hitNormal, deadlyStrike);
    }

    public void SetNetworkAuthority(bool enabled)
    {
        networkManaged = enabled;
    }

    public void SetNetworkMaximumHealth(int value)
    {
        maxHealth = Mathf.Max(1, value);
        currentHealth = Mathf.Clamp(currentHealth, 0f, maxHealth);
        UpdateHealthBar();
    }

    public void SetReplicatedHealth(float health, bool showDamageFlash = false)
    {
        currentHealth = Mathf.Clamp(health, 0f, maxHealth);
        if (currentHealth <= 0f) deathHandled = true;
        UpdateHealthBar();
    }

    public void ApplyWeakPointMarkLocal(float duration)
    {
        if (IsDead || duration <= 0f) return;
        double candidate = Time.timeAsDouble + duration;
        if (candidate > localWeakPointMarkExpiresAt)
            localWeakPointMarkExpiresAt = candidate;
    }

    public void SetNetworkWeakPointMarkExpiry(double serverExpiryTime)
    {
        useNetworkWeakPointMark = true;
        networkWeakPointMarkExpiresAt = serverExpiryTime;
    }

    public bool TryTriggerFaceBlind(byte eyeSide, Vector3 hitPoint, Vector3 hitNormal)
    {
        if (IsDead || IsBlinded || (eyeSide != 1 && eyeSide != 2))
            return false;

        AOTNetworkTitan networkTitan = GetComponent<AOTNetworkTitan>();
        if (networkManaged && networkTitan != null && networkTitan.IsSpawned)
        {
            networkTitan.RequestFaceBlind(eyeSide, hitPoint, hitNormal);
            return true;
        }

        ApplyFaceBlindLocal(eyeSide, FaceBlindDuration, hitPoint, hitNormal);
        return true;
    }

    public void ApplyFaceBlindLocal(byte eyeSide, float duration, Vector3 hitPoint, Vector3 hitNormal)
    {
        if (IsDead || IsBlinded || duration <= 0f || (eyeSide != 1 && eyeSide != 2))
            return;

        useNetworkBlindState = false;
        localBlindedEyeSide = eyeSide;
        localBlindExpiresAt = Time.timeAsDouble + duration;
        PlayLocalHitEffect(hitPoint, hitNormal);
    }

    public void SetNetworkBlindState(double serverExpiryTime, byte eyeSide)
    {
        useNetworkBlindState = true;
        networkBlindExpiresAt = serverExpiryTime;
        networkBlindedEyeSide = eyeSide;
    }

    public bool TryTriggerLegKnockdown(byte legSide, Vector3 hitPoint, Vector3 hitNormal)
    {
        if (IsDead || IsKnockedDown || (legSide != 1 && legSide != 2))
            return false;

        AOTNetworkTitan networkTitan = GetComponent<AOTNetworkTitan>();
        if (networkManaged && networkTitan != null && networkTitan.IsSpawned)
        {
            networkTitan.RequestLegKnockdown(legSide, hitPoint, hitNormal);
            return true;
        }

        ApplyLegKnockdownLocal(legSide, KnockdownDuration, hitPoint, hitNormal);
        return true;
    }

    public void ApplyLegKnockdownLocal(byte legSide, float duration, Vector3 hitPoint, Vector3 hitNormal)
    {
        if (IsDead || IsKnockedDown || duration <= 0f || (legSide != 1 && legSide != 2))
            return;

        useNetworkKnockdownState = false;
        localKnockdownLegSide = legSide;
        localKnockdownExpiresAt = Time.timeAsDouble + duration;
        PlayLocalHitEffect(hitPoint, hitNormal);
    }

    public void SetNetworkKnockdownState(double serverExpiryTime, byte legSide)
    {
        useNetworkKnockdownState = true;
        networkKnockdownExpiresAt = serverExpiryTime;
        networkKnockdownLegSide = legSide;
    }

    public bool TryTriggerArmDisable(byte armSide, Vector3 hitPoint, Vector3 hitNormal)
    {
        if (IsDead || IsBlinded || IsArmDisabled(armSide) || (armSide != 1 && armSide != 2))
            return false;

        AOTNetworkTitan networkTitan = GetComponent<AOTNetworkTitan>();
        if (networkManaged && networkTitan != null && networkTitan.IsSpawned)
        {
            networkTitan.RequestArmDisable(armSide, hitPoint, hitNormal);
            return true;
        }

        ApplyArmDisableLocal(armSide, ArmDisableDuration, hitPoint, hitNormal);
        return true;
    }

    public void ApplyArmDisableLocal(byte armSide, float duration, Vector3 hitPoint, Vector3 hitNormal)
    {
        if (IsDead || IsBlinded || duration <= 0f || (armSide != 1 && armSide != 2))
            return;

        useNetworkArmDisableState = false;
        double expiry = Time.timeAsDouble + duration;
        if (armSide == 1)
            localLeftArmDisableExpiresAt = expiry;
        else
            localRightArmDisableExpiresAt = expiry;

        if (titanAi != null)
            titanAi.OnArmDisabled(armSide == 1);

        PlayLocalHitEffect(hitPoint, hitNormal);
    }

    public void SetNetworkArmDisableState(double leftExpiryTime, double rightExpiryTime)
    {
        bool leftWasDisabled = IsLeftArmDisabled;
        bool rightWasDisabled = IsRightArmDisabled;
        useNetworkArmDisableState = true;
        networkLeftArmDisableExpiresAt = leftExpiryTime;
        networkRightArmDisableExpiresAt = rightExpiryTime;

        if (titanAi != null)
        {
            if (!leftWasDisabled && IsLeftArmDisabled) titanAi.OnArmDisabled(true);
            if (!rightWasDisabled && IsRightArmDisabled) titanAi.OnArmDisabled(false);
        }
    }

    public void ClearNetworkArmDisableState()
    {
        useNetworkArmDisableState = false;
        networkLeftArmDisableExpiresAt = 0.0;
        networkRightArmDisableExpiresAt = 0.0;
        localLeftArmDisableExpiresAt = 0.0;
        localRightArmDisableExpiresAt = 0.0;
    }

    public void ApplyNetworkDamage(float damage, bool deadlyStrike = false)
    {
        ApplyDamage(damage, true, NapeWorldPosition, -transform.forward, deadlyStrike);
    }

    /// <summary>Non-recursive reflected damage used by Leonhart passive so reflection can never loop.</summary>
    public void ApplyReflectedDamage(float damage)
    {
        if (currentHealth <= 0f || damage <= 0f) return;
        if (networkManaged)
        {
            AOTNetworkTitan networkTitan = GetComponent<AOTNetworkTitan>();
            if (networkTitan != null && networkTitan.IsSpawned)
            {
                if (networkTitan.IsServer)
                    networkTitan.ApplyReflectedDamageOnServer(damage);
                return;
            }
        }
        ApplyDamage(damage, false, NapeWorldPosition, -transform.forward, false);
    }

    public void PlayLocalHitEffect(Vector3 hitPoint, Vector3 hitNormal)
    {
        AOTTitanHitEffectPool.Spawn(hitPoint, hitNormal);
    }

    void ApplyDamage(float damage, bool networkDamage, Vector3 hitPoint, Vector3 hitNormal, bool deadlyStrike = false)
    {
        if (currentHealth <= 0 || damage <= 0)
            return;

        // Apply the strongest active skill bonus once without multiplying them together.
        float skillMultiplier = deadlyStrike
            ? Mathf.Max(WeakPointDamageMultiplier, AOTSkillSystem.DeadlyStrikeDamageMultiplier)
            : WeakPointDamageMultiplier;
        float finalDamage = damage * skillMultiplier;
        currentHealth = Mathf.Max(0f, currentHealth - finalDamage);
        if (!networkDamage)
            PlayLocalHitEffect(hitPoint, hitNormal);

        UpdateHealthBar();

        if (currentHealth <= 0)
        {
            deathHandled = true;
            localWeakPointMarkExpiresAt = 0.0;
            networkWeakPointMarkExpiresAt = 0.0;
            localBlindExpiresAt = 0.0;
            localBlindedEyeSide = 0;
            networkBlindExpiresAt = 0.0;
            networkBlindedEyeSide = 0;
            localLeftArmDisableExpiresAt = 0.0;
            localRightArmDisableExpiresAt = 0.0;
            if (networkDamage) return;
            AOTProgression.RecordTitanKilled();

            // Titan yok edilmeden önce ona bağlı kancaları bırak.
            TitanODMController.ReleaseAllHooksOnTarget(transform);

            Destroy(gameObject);
        }
    }

    void Update()
    {
        if (!isFlashing)
            return;

        flashTimer -= Time.deltaTime;

        if (flashTimer <= 0f)
        {
            for (int i = 0; i < titanRenderers.Length; i++)
            {
                if (titanRenderers[i] != null)
                    titanRenderers[i].SetPropertyBlock(originalPropertyBlocks[i]);
            }

            isFlashing = false;
        }
    }
    
    void FlashRed()
    {
        // Full-body red flash replaced by localized pooled hit VFX.
    }

    void UpdateHealthBar()
    {
        if (healthFill == null)
            return;

        float healthPercent = maxHealth > 0
            ? (float)currentHealth / maxHealth
            : 0f;

        RectTransform fillRect = healthFill.rectTransform;
        fillRect.anchorMin = new Vector2(0f, 0f);
        fillRect.anchorMax = new Vector2(0f, 1f);
        fillRect.pivot = new Vector2(0f, 0.5f);
        fillRect.offsetMin = new Vector2(0.02f, 0.02f);
        fillRect.offsetMax = new Vector2(0f, -0.02f);

        RectTransform backgroundRect =
            healthFill.transform.parent.GetComponent<RectTransform>();

        float inset = 0.04f;
        fillRect.sizeDelta = new Vector2(
            Mathf.Max(0f, (backgroundRect.rect.width - inset) * healthPercent),
            -0.04f
        );

        if (currentHealth >= 3f)
            healthFill.color = Color.green;
        else if (currentHealth > 1.5f)
            healthFill.color = Color.yellow;
        else
            healthFill.color = Color.red;
    }
}
