using UnityEngine;
using Unity.Netcode;

[RequireComponent(typeof(CharacterController))]
public class TitanAI : MonoBehaviour
{
    public enum TitanAttackType : byte
    {
        None = 0,
        MouthGrab = 1,
        ArmGrab = 2,
        FootStomp = 3,
        Punch = 4,
        CartLunge = 5
    }

    public enum TitanAttackPhase : byte
    {
        None = 0,
        Telegraph = 1,
        Active = 2,
        Holding = 3,
        Recovery = 4
    }

    [Header("Detection")]
    public float detectionRange = 40f;

    [Header("Movement")]
    public float moveSpeed = 3f;
    public float attackDistance = 3f;
    public float turnSpeed = 35f;
    public float gravity = -20f;

    [Header("Attack Damage & Recovery")]
    public int damage = 25;
    public float globalAttackRecovery = 1.1f;

    [Header("1. Mouth Grab")]
    public float mouthGrabRange = 3.2f;
    public float mouthGrabDwellTime = 0.65f;
    public float mouthGrabCooldown = 7f;
    public float mouthGrabTelegraphDuration = 0.55f;
    public float mouthGrabActiveDuration = 0.25f;
    public float mouthGrabHoldDuration = 2.1f;
    public float mouthGrabRecoveryDuration = 0.45f;
    public int mouthGrabDamage = 28;
    public float mouthThrowSpeed = 32f;
    public float mouthThrowUpSpeed = 3.2f;

    [Header("2. Arm Grab & QTE")]
    public float armGrabRange = 4.2f;
    public float armGrabDwellTime = 0.45f;
    public float armGrabCooldown = 6f;
    public float armGrabTelegraphDuration = 0.55f;
    public float armGrabActiveDuration = 0.28f;
    public float armGrabQteDuration = 10f;
    public int armGrabQteRequiredPresses = 5;
    public float armGrabRecoveryDuration = 0.50f;
    public int armGrabFailDamage = 24;
    public float armThrowSpeed = 26f;
    public float armThrowUpSpeed = 10f;
    public float armEscapeHopSpeed = 11f;
    public float armEscapeHopUpSpeed = 7.5f;

    [Header("3. Foot Stomp")]
    public float stompTriggerRadius = 2.6f;
    public float stompDamageRadius = 4.2f;
    public float stompDwellTime = 0.60f;
    public float stompCooldown = 5f;
    public float stompTelegraphDuration = 0.65f;
    public float stompActiveDuration = 0.22f;
    public float stompRecoveryDuration = 0.50f;
    public int stompDamage = 20;
    public float stompKnockbackSpeed = 18f;
    public float stompKnockbackUpSpeed = 7.5f;

    [Header("4. Punch (House Smash)")]
    public float punchRange = 5.5f;
    public float punchRadius = 4.2f;
    public float punchCooldown = 3.2f;
    public float punchTelegraphDuration = 0.42f;
    public float punchActiveDuration = 0.24f;
    public float punchRecoveryDuration = 0.48f;
    public int punchDamage = 26;

    [Header("5. Cart Titan (Abnormal Lunge)")]
    [Tooltip("Enable quadruped crawler stance and dog-like forward pounce attack.")]
    public bool isCartTitan;
    [Min(10f)] public float cartLungeCooldown = 32f;
    public float cartLungeMinRange = 5.5f;
    public float cartLungeMaxRange = 20f;
    [Range(0.05f, 1f)] public float cartLungeChancePerSecond = 0.28f;
    public float cartLungeTelegraphDuration = 0.55f;
    public float cartLungeActiveDuration = 0.62f;
    public float cartLungeRecoveryDuration = 0.55f;
    public float cartLungeForwardSpeed = 24f;
    public float cartLungeJumpSpeed = 8.2f;
    public int cartLungeDamage = 26;
    public float cartLungeHitRadius = 2.6f;
    public float cartLungeKnockbackSpeed = 22f;
    public float cartLungeKnockbackUpSpeed = 9f;
    public float cartBackGrabDwellTime = 2f;

    [Header("Face Blind")]
    [Tooltip("How long (in seconds) a Titan stays stunned and covers its eye after a direct face hit.")]
    [Min(0.5f)] public float faceBlindDuration = 10f;

    [Header("Leg Knockdown")]
    [Tooltip("How long (in seconds) a Titan stays kneeling after its feet or ankles are slashed.")]
    [Min(1f)] public float legKnockdownDuration = 8f;

    [Header("Animation")]
    public Animator animator;
    public string walkingParameter = "IsWalking";
    public string leftPunchTrigger = "LeftPunch";
    public string rightPunchTrigger = "RightPunch";
    public AudioClip growlClip;

    public bool IsAttacking => currentAttackType != TitanAttackType.None;
    public TitanAttackType CurrentAttackType => currentAttackType;
    public byte CurrentAttackSide => currentAttackSide;
    public TitanAttackPhase CurrentAttackPhase => currentAttackPhase;
    public float CurrentAttackPhaseNormalized
    {
        get
        {
            if (currentPhaseDuration <= 0.001f) return 0f;
            return Mathf.Clamp01((Time.time - phaseStartTime) / currentPhaseDuration);
        }
    }
    public bool HasActiveAttackWorldTarget { get; private set; }
    public Vector3 ActiveAttackWorldTarget { get; private set; }

    private Transform player;
    private TitanPlayerController playerController;
    private CharacterController characterController;
    private TitanHealth titanHealth;
    private TitanAttackIK attackIk;
    private AOTNetworkTitan networkTitan;
    private AudioSource titanAudioSource;

    private TitanAttackType currentAttackType = TitanAttackType.None;
    private byte currentAttackSide; // 1 = Left, 2 = Right (0 = None / Mouth)
    private TitanAttackPhase currentAttackPhase = TitanAttackPhase.None;
    private float phaseStartTime;
    private float currentPhaseDuration;
    private bool phaseActionExecuted;
    private TitanPlayerController grabbedPlayer;
    private float grabHoldDeadline;

    // Separate cooldowns (never overlap)
    private float nextGlobalAttackTime;
    private float nextMouthGrabTime;
    private float nextArmGrabTime;
    private float nextStompTime;
    private float nextPunchTime;
    private float nextCartLungeTime;
    private bool nextPunchLeft = true;
    private Vector3 cartLungeDirection = Vector3.forward;
    private bool cartLungeHasHitPlayer;
    private float cartCurrentLungeHorizSpeed;

    // Dwell timers (decay cleanly when player leaves the zone)
    private float faceDwellTimer;
    private float leftArmDwellTimer;
    private float rightArmDwellTimer;
    private float footDwellTimer;
    private float cartBackDwellTimer;

    private float verticalVelocity;
    private bool wasKnockedDown;
    private int walkingParameterHash;
    private bool hasSetWalking;
    private bool lastWalkingState;
    private float nextDistantAiTick;
    private float nextShadowCullCheckTime;
    private bool shadowsDisabledByDistance;
    private SkinnedMeshRenderer[] cachedSkinnedRenderers;
    private Vector3 externalKnockbackVelocity;
    private const float ExternalKnockbackDeceleration = 28f;

    public void SetNetworkAuthority(bool serverAuthority)
    {
        enabled = serverAuthority;
    }

    public void ApplyNetworkAttackState(byte type, byte side, byte phase)
    {
        TitanAttackType newType = (TitanAttackType)type;
        TitanAttackPhase newPhase = (TitanAttackPhase)phase;
        if (newType != currentAttackType || newPhase != currentAttackPhase || side != currentAttackSide)
        {
            currentAttackType = newType;
            currentAttackSide = side;
            currentAttackPhase = newPhase;
            phaseStartTime = Time.time;
            currentPhaseDuration = GetDefaultPhaseDuration(newType, newPhase);
        }
    }

    float GetDefaultPhaseDuration(TitanAttackType type, TitanAttackPhase phase)
    {
        switch (type)
        {
            case TitanAttackType.MouthGrab:
                if (phase == TitanAttackPhase.Telegraph) return mouthGrabTelegraphDuration;
                if (phase == TitanAttackPhase.Active) return mouthGrabActiveDuration;
                if (phase == TitanAttackPhase.Holding) return mouthGrabHoldDuration;
                if (phase == TitanAttackPhase.Recovery) return mouthGrabRecoveryDuration;
                break;
            case TitanAttackType.ArmGrab:
                if (phase == TitanAttackPhase.Telegraph) return armGrabTelegraphDuration;
                if (phase == TitanAttackPhase.Active) return armGrabActiveDuration;
                if (phase == TitanAttackPhase.Holding) return armGrabQteDuration;
                if (phase == TitanAttackPhase.Recovery) return armGrabRecoveryDuration;
                break;
            case TitanAttackType.FootStomp:
                if (phase == TitanAttackPhase.Telegraph) return stompTelegraphDuration;
                if (phase == TitanAttackPhase.Active) return stompActiveDuration;
                if (phase == TitanAttackPhase.Recovery) return stompRecoveryDuration;
                break;
            case TitanAttackType.Punch:
                if (phase == TitanAttackPhase.Telegraph) return punchTelegraphDuration;
                if (phase == TitanAttackPhase.Active) return punchActiveDuration;
                if (phase == TitanAttackPhase.Recovery) return punchRecoveryDuration;
                break;
            case TitanAttackType.CartLunge:
                if (phase == TitanAttackPhase.Telegraph) return cartLungeTelegraphDuration;
                if (phase == TitanAttackPhase.Active) return cartLungeActiveDuration;
                if (phase == TitanAttackPhase.Recovery) return cartLungeRecoveryDuration;
                break;
        }
        return 0.25f;
    }

    void Awake()
    {
        turnSpeed = Mathf.Min(turnSpeed, 30f);
        if (armGrabQteDuration < 10f) armGrabQteDuration = 10f;
        if (mouthGrabHoldDuration < 2.0f) mouthGrabHoldDuration = 2.1f;
        if (mouthThrowUpSpeed > 5f) mouthThrowUpSpeed = 3.2f;
        characterController = GetComponent<CharacterController>();
        titanHealth = GetComponent<TitanHealth>();
        networkTitan = GetComponent<AOTNetworkTitan>();
        titanAudioSource = GetComponent<AudioSource>();

        // Legacy AOTBasicTitan uses root localScale = (5,5,5) with a 2m local capsule (=10m world).
        // New AoTWA prefabs use root localScale = (1,1,1) with world-space dimensions already baked in.
        bool isLegacyScaledTitan = Mathf.Abs(transform.localScale.y) > 2.5f;
        if (characterController != null && isLegacyScaledTitan)
        {
            characterController.center = new Vector3(0f, 1f, 0f);
            characterController.radius = 0.12f;
            characterController.height = 2f;
            characterController.skinWidth = 0.02f;
            characterController.stepOffset = 0.3f;
            characterController.slopeLimit = 45f;
        }

        CapsuleCollider bodyCollider = GetComponent<CapsuleCollider>();
        if (bodyCollider != null && isLegacyScaledTitan)
            bodyCollider.radius = Mathf.Min(bodyCollider.radius, 0.12f);
    }

    void Start()
    {
        FindNearestPlayer();

        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        if (animator != null)
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

        attackIk = GetComponentInChildren<TitanAttackIK>();
        cachedSkinnedRenderers = GetComponentsInChildren<SkinnedMeshRenderer>(true);
        walkingParameterHash = Animator.StringToHash(walkingParameter);
        SetWalking(false);
    }

    void UpdateDistantShadowCulling()
    {
        if (Time.unscaledTime < nextShadowCullCheckTime || cachedSkinnedRenderers == null || cachedSkinnedRenderers.Length == 0)
            return;
        nextShadowCullCheckTime = Time.unscaledTime + 0.5f;

        Camera cam = Camera.main;
        if (cam == null) return;

        float sqrDist = (cam.transform.position - transform.position).sqrMagnitude;
        bool shouldCastShadows = shadowsDisabledByDistance ? (sqrDist <= 90f * 90f) : (sqrDist <= 100f * 100f);
        if (shouldCastShadows != !shadowsDisabledByDistance)
        {
            shadowsDisabledByDistance = !shouldCastShadows;
            var mode = shouldCastShadows
                ? UnityEngine.Rendering.ShadowCastingMode.On
                : UnityEngine.Rendering.ShadowCastingMode.Off;
            for (int i = 0; i < cachedSkinnedRenderers.Length; i++)
            {
                if (cachedSkinnedRenderers[i] != null)
                    cachedSkinnedRenderers[i].shadowCastingMode = mode;
            }
        }
    }

    void Update()
    {
        UpdateDistantShadowCulling();
        if (AOTMultiplayer.IsConnected && !AOTMultiplayer.IsHost) return;
        if (titanHealth == null) titanHealth = GetComponent<TitanHealth>();
        if (attackIk == null) attackIk = GetComponentInChildren<TitanAttackIK>();
        ApplyExternalKnockbackMovement(Time.deltaTime);

        if (titanHealth != null && titanHealth.IsBlinded)
        {
            if (currentAttackType != TitanAttackType.None && currentAttackType != TitanAttackType.FootStomp)
                CancelCurrentAttack(true);

            faceDwellTimer = 0f;
            leftArmDwellTimer = 0f;
            rightArmDwellTimer = 0f;
            SetWalking(false);

            if (currentAttackType == TitanAttackType.FootStomp)
            {
                UpdateActiveAttack();
                ApplyGravity();
                return;
            }

            bool blindKnockedDown = titanHealth.IsKnockedDown;
            FindNearestPlayer();
            if (!blindKnockedDown && playerController != null && !playerController.IsGrabbed && !playerController.isDead)
            {
                float dt = Time.deltaTime;
                float decay = dt * 0.45f;
                bool underFeet = IsPlayerUnderFeet();
                footDwellTimer = underFeet ? footDwellTimer + dt : Mathf.Max(0f, footDwellTimer - decay);

                if (Time.time >= nextGlobalAttackTime && Time.time >= nextStompTime && footDwellTimer >= stompDwellTime)
                {
                    footDwellTimer = 0f;
                    byte footSide = Random.value < 0.5f ? (byte)1 : (byte)2;
                    StartAttack(TitanAttackType.FootStomp, footSide, stompTelegraphDuration, transform.position);
                }
            }
            else
            {
                footDwellTimer = 0f;
            }

            ApplyGravity();
            return;
        }

        bool knockedDown = titanHealth != null && titanHealth.IsKnockedDown;
        if (knockedDown && !wasKnockedDown)
        {
            CancelCurrentAttack(true);
            ResetDwellTimers();
            nextGlobalAttackTime = Mathf.Max(nextGlobalAttackTime, Time.time + 1.0f);
        }
        wasKnockedDown = knockedDown;

        // Let a strong external hit carry the Titan briefly instead of having its chase AI
        // immediately cancel the push by walking back toward the player.
        if (currentAttackType == TitanAttackType.None && externalKnockbackVelocity.sqrMagnitude > 0.25f)
        {
            SetWalking(false);
            ApplyGravity();
            return;
        }

        if (currentAttackType != TitanAttackType.None)
        {
            SetWalking(false);
            UpdateActiveAttack();
            ApplyGravity();
            return;
        }

        FindNearestPlayer();
        if (player == null)
        {
            ResetDwellTimers();
            SetWalking(false);
            ApplyGravity();
            return;
        }

        if (!knockedDown && characterController != null && characterController.isGrounded && Time.time < nextDistantAiTick)
            return;

        Vector3 direction = player.position - transform.position;
        direction.y = 0f;
        float distance = direction.magnitude;

        if (!knockedDown && characterController != null && characterController.isGrounded && distance > detectionRange * 1.25f)
        {
            nextDistantAiTick = Time.time + 0.5f;
            ResetDwellTimers();
            SetWalking(false);
            return;
        }
        nextDistantAiTick = 0f;

        float effectiveTurnSpeed = knockedDown ? turnSpeed * 0.35f : turnSpeed;
        if (distance <= detectionRange && direction.sqrMagnitude > 0.001f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(direction);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, effectiveTurnSpeed * Time.deltaTime);
        }

        if (distance > detectionRange)
        {
            ResetDwellTimers();
            SetWalking(false);
            ApplyGravity();
            return;
        }

        UpdateDwellTimersAndSelectAttack(knockedDown);

        if (currentAttackType != TitanAttackType.None)
        {
            SetWalking(false);
            ApplyGravity();
            return;
        }

        if (knockedDown)
        {
            SetWalking(false);
            ApplyGravity();
            return;
        }

        if (distance > attackDistance)
        {
            SetWalking(true);
            Vector3 separation = ComputeTitanSeparation(out float forwardScale);
            Vector3 movement = transform.forward * (moveSpeed * forwardScale) + separation;
            movement.y = verticalVelocity;
            characterController.Move(movement * Time.deltaTime);
        }
        else
        {
            SetWalking(false);
            Vector3 separation = ComputeTitanSeparation(out _);
            if (separation.sqrMagnitude > 0.01f)
            {
                separation.y = verticalVelocity;
                characterController.Move(separation * Time.deltaTime);
            }
            else
            {
                ApplyGravity();
            }
        }
    }

    Vector3 ComputeTitanSeparation(out float forwardScale)
    {
        forwardScale = 1f;
        Vector3 push = Vector3.zero;
        var titans = TitanHealth.ActiveTitans;
        if (titans == null || titans.Count <= 1) return push;

        float myRadius = isCartTitan ? 3.2f : 2.4f;
        Vector3 myPos = transform.position;
        Vector3 myFwd = transform.forward;
        myFwd.y = 0f;
        if (myFwd.sqrMagnitude > 0.0001f) myFwd.Normalize();

        int myHash = GetHashCode();
        float maxForwardBlock = 0f;
        float pushStrength = Mathf.Max(3.5f, moveSpeed * 1.6f);

        for (int i = 0; i < titans.Count; i++)
        {
            TitanHealth other = titans[i];
            if (other == null || other == titanHealth || other.IsDead) continue;

            float otherRadius = other.IsCartAbnormal ? 3.2f : 2.4f;
            float minSpacing = myRadius + otherRadius;

            Vector3 diff = myPos - other.transform.position;
            diff.y = 0f;
            float distSqr = diff.sqrMagnitude;
            if (distSqr >= minSpacing * minSpacing) continue;

            Vector3 away;
            float dist = Mathf.Sqrt(distSqr);
            if (dist > 0.01f)
            {
                away = diff / dist;
            }
            else
            {
                // Deterministic tie-breaker when two titans overlap at the exact same spot.
                float angle = ((myHash ^ other.GetHashCode()) & 255) * (Mathf.PI * 2f / 256f);
                away = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            }

            float penetration = Mathf.Clamp01((minSpacing - dist) / minSpacing);
            push += away * (penetration * pushStrength);

            // Slow forward movement if the blocking titan is directly in front of us so we fan around it.
            float frontDot = Vector3.Dot(myFwd, -away);
            if (frontDot > 0.35f)
            {
                float block = Mathf.Clamp01(penetration * 1.35f) * frontDot;
                if (block > maxForwardBlock) maxForwardBlock = block;
            }
        }

        float maxPush = Mathf.Max(5.5f, moveSpeed * 2.2f);
        if (push.sqrMagnitude > maxPush * maxPush)
            push = push.normalized * maxPush;

        forwardScale = Mathf.Clamp01(1f - maxForwardBlock * 0.85f);
        return push;
    }

    public void ApplyExternalKnockback(Vector3 velocity)
    {
        if (velocity.sqrMagnitude <= 0.001f) return;
        if (networkTitan != null && networkTitan.IsSpawned && !networkTitan.IsServer) return;

        externalKnockbackVelocity = Vector3.ClampMagnitude(externalKnockbackVelocity + velocity, 16f);
    }

    void ApplyExternalKnockbackMovement(float deltaTime)
    {
        if (externalKnockbackVelocity.sqrMagnitude <= 0.001f)
        {
            externalKnockbackVelocity = Vector3.zero;
            return;
        }
        if (deltaTime <= 0f || characterController == null || !characterController.enabled) return;

        characterController.Move(externalKnockbackVelocity * deltaTime);
        externalKnockbackVelocity = Vector3.MoveTowards(
            externalKnockbackVelocity,
            Vector3.zero,
            ExternalKnockbackDeceleration * deltaTime);
    }

    void UpdateDwellTimersAndSelectAttack(bool knockedDown)
    {
        // Never build dwell timers or start attacks on a dead, already-grabbed, or grab-immune player.
        if (playerController == null || playerController.isDead || playerController.IsGrabbed)
        {
            ResetDwellTimers();
            return;
        }

        TitanGrabController playerGrabCtrl = playerController.GetComponent<TitanGrabController>();
        if (playerGrabCtrl != null && playerGrabCtrl.IsGrabImmune)
        {
            ResetDwellTimers();
            return;
        }

        float dt = Time.deltaTime;
        float decay = dt * 0.45f;

        bool nearFace = IsPlayerNearFace();
        bool nearLeftArm = !IsArmDisabled(1) && IsPlayerNearArm(true);
        bool nearRightArm = !IsArmDisabled(2) && IsPlayerNearArm(false);
        bool underFeet = !knockedDown && IsPlayerUnderFeet();
        bool onCartBack = isCartTitan && !knockedDown && IsPlayerOnCartBack(playerController)
            && (!IsArmDisabled(1) || !IsArmDisabled(2));

        faceDwellTimer = nearFace ? faceDwellTimer + dt : Mathf.Max(0f, faceDwellTimer - decay);
        leftArmDwellTimer = nearLeftArm ? leftArmDwellTimer + dt : Mathf.Max(0f, leftArmDwellTimer - decay);
        rightArmDwellTimer = nearRightArm ? rightArmDwellTimer + dt : Mathf.Max(0f, rightArmDwellTimer - decay);
        footDwellTimer = underFeet ? footDwellTimer + dt : Mathf.Max(0f, footDwellTimer - decay);
        cartBackDwellTimer = onCartBack ? cartBackDwellTimer + dt : Mathf.Max(0f, cartBackDwellTimer - decay);

        if (Time.time < nextGlobalAttackTime)
            return;

        // 0. Cart Titan back grab: if the player stays on top of Cart Titan for > 2s, grab them off its back with an arm.
        if (isCartTitan && !knockedDown && Time.time >= nextArmGrabTime && cartBackDwellTimer >= cartBackGrabDwellTime)
        {
            Vector3 localPlayer = transform.InverseTransformPoint(playerController.transform.position);
            byte preferredSide = localPlayer.x < 0f ? (byte)1 : (byte)2;
            byte chosenSide = !IsArmDisabled(preferredSide)
                ? preferredSide
                : (!IsArmDisabled((byte)(preferredSide == 1 ? 2 : 1)) ? (byte)(preferredSide == 1 ? 2 : 1) : (byte)0);
            if (chosenSide != 0)
            {
                cartBackDwellTimer = 0f;
                StartAttack(TitanAttackType.ArmGrab, chosenSide, armGrabTelegraphDuration, playerController.transform.position);
                return;
            }
        }

        // 1. Mouth Grab (highest priority when lingering right in front of the Titan's face)
        if (Time.time >= nextMouthGrabTime && faceDwellTimer >= mouthGrabDwellTime)
        {
            faceDwellTimer = 0f;
            StartAttack(TitanAttackType.MouthGrab, 0, mouthGrabTelegraphDuration, playerController.transform.position);
            return;
        }

        // 2. Arm Grab (only uses healthy, non-disabled arms)
        if (Time.time >= nextArmGrabTime)
        {
            if (leftArmDwellTimer >= armGrabDwellTime && !IsArmDisabled(1))
            {
                leftArmDwellTimer = 0f;
                StartAttack(TitanAttackType.ArmGrab, 1, armGrabTelegraphDuration, playerController.transform.position);
                return;
            }
            if (rightArmDwellTimer >= armGrabDwellTime && !IsArmDisabled(2))
            {
                rightArmDwellTimer = 0f;
                StartAttack(TitanAttackType.ArmGrab, 2, armGrabTelegraphDuration, playerController.transform.position);
                return;
            }
        }

        // 3. Foot Stomp (cannot stomp while kneeling)
        if (!knockedDown && Time.time >= nextStompTime && footDwellTimer >= stompDwellTime)
        {
            footDwellTimer = 0f;
            byte footSide = Random.value < 0.5f ? (byte)1 : (byte)2;
            StartAttack(TitanAttackType.FootStomp, footSide, stompTelegraphDuration, transform.position);
            return;
        }

        // 4. Cart Titan Abnormal Lunge (random dog-catching-bone forward pounce, 30s+ cooldown)
        if (isCartTitan && !knockedDown && Time.time >= nextCartLungeTime && player != null)
        {
            Vector3 toPlayer = player.position - transform.position;
            float horizDist = new Vector2(toPlayer.x, toPlayer.z).magnitude;
            if (horizDist >= cartLungeMinRange && horizDist <= cartLungeMaxRange)
            {
                Vector3 flatDir = new Vector3(toPlayer.x, 0f, toPlayer.z).normalized;
                if (Vector3.Dot(transform.forward, flatDir) >= 0.45f && Random.value < cartLungeChancePerSecond * dt)
                {
                    cartLungeDirection = flatDir;
                    cartLungeHasHitPlayer = false;
                    cartCurrentLungeHorizSpeed = 0f;
                    StartAttack(TitanAttackType.CartLunge, 0, cartLungeTelegraphDuration, player.position);
                    return;
                }
            }
        }

        // 5. Punch (smash houses in front of the Titan)
        if (!knockedDown && Time.time >= nextPunchTime && (!IsArmDisabled(1) || !IsArmDisabled(2)))
        {
            GameObject house = FindNearbyDestructibleHouse();
            if (house != null)
            {
                byte punchSide = (!IsArmDisabled(1) && !IsArmDisabled(2))
                    ? (nextPunchLeft ? (byte)1 : (byte)2)
                    : (!IsArmDisabled(1) ? (byte)1 : (byte)2);
                nextPunchLeft = !nextPunchLeft;
                StartAttack(TitanAttackType.Punch, punchSide, punchTelegraphDuration, house.transform.position);
            }
        }
    }

    void StartAttack(TitanAttackType type, byte side, float telegraphDuration, Vector3 targetPos)
    {
        currentAttackType = type;
        currentAttackSide = side;
        currentAttackPhase = TitanAttackPhase.Telegraph;
        phaseStartTime = Time.time;
        currentPhaseDuration = Mathf.Max(0.1f, telegraphDuration);
        phaseActionExecuted = false;
        HasActiveAttackWorldTarget = true;
        ActiveAttackWorldTarget = targetPos;
        PlayGrowl();
        if (type == TitanAttackType.Punch && animator != null)
        {
            SetWalking(false);
            animator.ResetTrigger(leftPunchTrigger);
            animator.ResetTrigger(rightPunchTrigger);
            animator.SetTrigger(side == 1 ? leftPunchTrigger : rightPunchTrigger);
        }
        SyncAttackStateToNetwork();
    }

    void UpdateActiveAttack()
    {
        float elapsed = Time.time - phaseStartTime;

        switch (currentAttackType)
        {
            case TitanAttackType.MouthGrab:
                UpdateMouthGrab(elapsed);
                break;
            case TitanAttackType.ArmGrab:
                UpdateArmGrab(elapsed);
                break;
            case TitanAttackType.FootStomp:
                UpdateFootStomp(elapsed);
                break;
            case TitanAttackType.Punch:
                UpdatePunch(elapsed);
                break;
            case TitanAttackType.CartLunge:
                UpdateCartLunge(elapsed);
                break;
        }
    }

    void UpdatePunch(float elapsed)
    {
        if (IsArmDisabled(currentAttackSide))
        {
            CancelCurrentAttack(false);
            return;
        }

        if (currentAttackPhase == TitanAttackPhase.Telegraph)
        {
            if (elapsed >= currentPhaseDuration)
                SetAttackPhase(TitanAttackPhase.Active, punchActiveDuration);
        }
        else if (currentAttackPhase == TitanAttackPhase.Active)
        {
            if (!phaseActionExecuted && elapsed >= currentPhaseDuration * 0.45f)
            {
                phaseActionExecuted = true;
                ExecutePunchImpact();
            }
            if (elapsed >= currentPhaseDuration)
                SetAttackPhase(TitanAttackPhase.Recovery, punchRecoveryDuration);
        }
        else if (currentAttackPhase == TitanAttackPhase.Recovery && elapsed >= currentPhaseDuration)
        {
            FinishAttack(TitanAttackType.Punch);
        }
    }

    void ExecutePunchImpact()
    {
        Vector3 hitCenter = transform.position + transform.forward * (punchRange * 0.65f) + Vector3.up * 2.5f;
        DestroyNearbyHouses(hitCenter, punchRadius);
    }

    GameObject FindNearbyDestructibleHouse()
    {
        Vector3 checkCenter = transform.position + transform.forward * (punchRange * 0.65f) + Vector3.up * 2.2f;
        Collider[] cols = Physics.OverlapSphere(checkCenter, punchRadius * 0.85f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < cols.Length; i++)
        {
            if (cols[i] == null) continue;
            GameObject houseRoot = FindDestructibleMedievalHouseRoot(cols[i].transform);
            if (houseRoot != null) return houseRoot;
        }
        return null;
    }

    void DestroyNearbyHouses(Vector3 hitCenter, float radius)
    {
        Collider[] cols = Physics.OverlapSphere(hitCenter, radius, ~0, QueryTriggerInteraction.Ignore);
        var destroyed = new System.Collections.Generic.HashSet<GameObject>();
        var destroyedSiblingIndices = new System.Collections.Generic.List<int>();
        for (int i = 0; i < cols.Length; i++)
        {
            if (cols[i] == null) continue;
            GameObject houseRoot = FindDestructibleMedievalHouseRoot(cols[i].transform);
            if (houseRoot == null || !destroyed.Add(houseRoot)) continue;

            if (houseRoot.transform.parent != null)
                destroyedSiblingIndices.Add(houseRoot.transform.GetSiblingIndex());
            houseRoot.SetActive(false);
            Destroy(houseRoot, 0.05f);
        }

        if (destroyedSiblingIndices.Count > 0 && networkTitan != null && networkTitan.IsSpawned && networkTitan.IsServer)
            networkTitan.ReplicateHouseDestructionClientRpc(destroyedSiblingIndices.ToArray());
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

            houseRoot.SetActive(false);
            Destroy(houseRoot, 0.05f);
        }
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

    void UpdateMouthGrab(float elapsed)
    {
        if (currentAttackPhase == TitanAttackPhase.Telegraph)
        {
            if (player != null)
            {
                ActiveAttackWorldTarget = player.position;
                Vector3 dir = player.position - transform.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.001f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), turnSpeed * 0.6f * Time.deltaTime);
            }
            if (elapsed >= currentPhaseDuration)
                SetAttackPhase(TitanAttackPhase.Active, mouthGrabActiveDuration);
        }
        else if (currentAttackPhase == TitanAttackPhase.Active)
        {
            if (!phaseActionExecuted && elapsed >= currentPhaseDuration * 0.55f)
            {
                phaseActionExecuted = true;
                TitanPlayerController victim = FindClosestPlayerNearMouth(mouthGrabRange);
                if (victim != null && BeginPlayerGrab(victim, true, 0))
                {
                    SetAttackPhase(TitanAttackPhase.Holding, mouthGrabHoldDuration);
                    return;
                }
            }
            if (elapsed >= currentPhaseDuration)
                SetAttackPhase(TitanAttackPhase.Recovery, mouthGrabRecoveryDuration);
        }
        else if (currentAttackPhase == TitanAttackPhase.Holding)
        {
            if (grabbedPlayer == null || grabbedPlayer.isDead)
            {
                FinishAttack(TitanAttackType.MouthGrab);
                return;
            }
            if (elapsed >= currentPhaseDuration)
            {
                ThrowGrabbedPlayer(mouthThrowSpeed, mouthThrowUpSpeed, mouthGrabDamage);
                SetAttackPhase(TitanAttackPhase.Recovery, mouthGrabRecoveryDuration);
            }
        }
        else if (currentAttackPhase == TitanAttackPhase.Recovery && elapsed >= currentPhaseDuration)
        {
            FinishAttack(TitanAttackType.MouthGrab);
        }
    }

    void UpdateArmGrab(float elapsed)
    {
        if (IsArmDisabled(currentAttackSide))
        {
            CancelCurrentAttack(true);
            return;
        }

        if (currentAttackPhase == TitanAttackPhase.Telegraph)
        {
            if (player != null)
                ActiveAttackWorldTarget = player.position;
            if (elapsed >= currentPhaseDuration)
                SetAttackPhase(TitanAttackPhase.Active, armGrabActiveDuration);
        }
        else if (currentAttackPhase == TitanAttackPhase.Active)
        {
            if (player != null)
                ActiveAttackWorldTarget = player.position;

            // Check continuously across the active reach window so players zipping by on ODM hooks
            // are reliably caught when the hand reaches them (instead of a single-frame snapshot).
            if (!phaseActionExecuted && elapsed >= currentPhaseDuration * 0.25f)
            {
                TitanPlayerController victim = FindClosestPlayerNearArm(currentAttackSide == 1, armGrabRange);
                if (victim != null)
                {
                    phaseActionExecuted = true;
                    if (BeginPlayerGrab(victim, false, currentAttackSide))
                    {
                        grabHoldDeadline = Time.time + armGrabQteDuration + 0.35f;
                        SetAttackPhase(TitanAttackPhase.Holding, armGrabQteDuration);
                        return;
                    }
                    SetAttackPhase(TitanAttackPhase.Recovery, armGrabRecoveryDuration);
                    return;
                }
            }
            if (elapsed >= currentPhaseDuration)
                SetAttackPhase(TitanAttackPhase.Recovery, armGrabRecoveryDuration);
        }
        else if (currentAttackPhase == TitanAttackPhase.Holding)
        {
            if (grabbedPlayer == null || grabbedPlayer.isDead)
            {
                FinishAttack(TitanAttackType.ArmGrab);
                return;
            }
            // Server failsafe if the client QTE response never arrives
            if (Time.time >= grabHoldDeadline)
                ResolveArmGrabResult(false, currentAttackSide);
        }
        else if (currentAttackPhase == TitanAttackPhase.Recovery && elapsed >= currentPhaseDuration)
        {
            FinishAttack(TitanAttackType.ArmGrab);
        }
    }

    void UpdateFootStomp(float elapsed)
    {
        if (currentAttackPhase == TitanAttackPhase.Telegraph)
        {
            if (elapsed >= currentPhaseDuration)
                SetAttackPhase(TitanAttackPhase.Active, stompActiveDuration);
        }
        else if (currentAttackPhase == TitanAttackPhase.Active)
        {
            if (!phaseActionExecuted && elapsed >= currentPhaseDuration * 0.85f)
            {
                phaseActionExecuted = true;
                ExecuteFootStompImpact();
            }
            if (elapsed >= currentPhaseDuration)
                SetAttackPhase(TitanAttackPhase.Recovery, stompRecoveryDuration);
        }
        else if (currentAttackPhase == TitanAttackPhase.Recovery && elapsed >= currentPhaseDuration)
        {
            FinishAttack(TitanAttackType.FootStomp);
        }
    }

    void UpdateCartLunge(float elapsed)
    {
        if (currentAttackPhase == TitanAttackPhase.Telegraph)
        {
            cartCurrentLungeHorizSpeed = 0f;
            if (player != null)
            {
                Vector3 toP = player.position - transform.position;
                toP.y = 0f;
                if (toP.sqrMagnitude > 0.001f)
                {
                    cartLungeDirection = toP.normalized;
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(cartLungeDirection), turnSpeed * 3.5f * Time.deltaTime);
                    ActiveAttackWorldTarget = player.position;
                }
            }
            if (elapsed >= currentPhaseDuration)
            {
                cartLungeHasHitPlayer = false;
                verticalVelocity = Mathf.Max(verticalVelocity, cartLungeJumpSpeed);
                cartCurrentLungeHorizSpeed = cartLungeForwardSpeed;
                SetAttackPhase(TitanAttackPhase.Active, cartLungeActiveDuration);
            }
        }
        else if (currentAttackPhase == TitanAttackPhase.Active)
        {
            float norm = currentPhaseDuration > 0.001f ? Mathf.Clamp01(elapsed / currentPhaseDuration) : 1f;
            // Maintain crisp pounce momentum early, ease slightly toward landing.
            cartCurrentLungeHorizSpeed = Mathf.Lerp(cartLungeForwardSpeed, cartLungeForwardSpeed * 0.65f, norm * norm);
            if (characterController != null && characterController.enabled)
            {
                Vector3 move = cartLungeDirection * cartCurrentLungeHorizSpeed;
                characterController.Move(move * Time.deltaTime);
            }
            if (!cartLungeHasHitPlayer)
                ExecuteCartLungeHitCheck();
            if (elapsed >= currentPhaseDuration)
            {
                SetAttackPhase(TitanAttackPhase.Recovery, cartLungeRecoveryDuration);
            }
        }
        else if (currentAttackPhase == TitanAttackPhase.Recovery)
        {
            float norm = currentPhaseDuration > 0.001f ? Mathf.Clamp01(elapsed / currentPhaseDuration) : 1f;
            float slideSpeed = Mathf.Lerp(cartCurrentLungeHorizSpeed * 0.55f, 0f, norm);
            if (characterController != null && characterController.enabled && slideSpeed > 0.05f)
            {
                characterController.Move(cartLungeDirection * (slideSpeed * Time.deltaTime));
            }
            if (elapsed >= currentPhaseDuration)
            {
                cartCurrentLungeHorizSpeed = 0f;
                FinishAttack(TitanAttackType.CartLunge);
            }
        }
    }

    void ExecuteCartLungeHitCheck()
    {
        Vector3 hitCenter = transform.position + cartLungeDirection * 1.6f + Vector3.up * 1.2f;
        var players = TitanPlayerController.ActivePlayers;
        for (int i = 0; i < players.Count; i++)
        {
            TitanPlayerController p = players[i];
            if (p == null || !p.gameObject.activeInHierarchy || p.isDead || p.IsGrabbed) continue;
            Vector3 diff = p.transform.position - hitCenter;
            if (diff.sqrMagnitude > cartLungeHitRadius * cartLungeHitRadius) continue;

            cartLungeHasHitPlayer = true;
            Vector3 pushDir = (cartLungeDirection + (diff.sqrMagnitude > 0.01f ? new Vector3(diff.x, 0f, diff.z).normalized * 0.35f : Vector3.zero)).normalized;
            int dealt = AOTProgression.MissionActive
                ? Mathf.Max(1, Mathf.RoundToInt(AOTProgression.GetTitanCloseDamage(AOTProgression.SelectedMission) * 1.15f))
                : cartLungeDamage;
            Vector3 impulse = pushDir * cartLungeKnockbackSpeed + Vector3.up * cartLungeKnockbackUpSpeed;

            if (titanHealth != null)
                titanHealth.PlayLocalHitEffect(p.transform.position + Vector3.up * 1f, -pushDir);

            if (AOTMultiplayer.IsConnected && networkTitan != null && networkTitan.IsSpawned)
            {
                NetworkObject pNet = p.GetComponent<NetworkObject>();
                if (pNet != null)
                    networkTitan.NotifyStompHitClientRpc(pNet.NetworkObjectId, impulse, dealt);
            }
            else
            {
                p.TakeDamage(dealt, titanHealth);
                p.ApplyExternalThrowImpulse(impulse);
            }
            return;
        }
    }

    void ExecuteFootStompImpact()
    {
        Vector3 impactCenter = transform.position + transform.forward * 0.9f;
        if (titanHealth != null)
            titanHealth.PlayLocalHitEffect(impactCenter + Vector3.up * 0.1f, Vector3.up);

        var players = TitanPlayerController.ActivePlayers;
        for (int i = 0; i < players.Count; i++)
        {
            TitanPlayerController p = players[i];
            if (p == null || !p.gameObject.activeInHierarchy || p.isDead || p.IsGrabbed) continue;
            Vector3 diff = p.transform.position - impactCenter;
            float horizDist = new Vector2(diff.x, diff.z).magnitude;
            if (horizDist > stompDamageRadius || Mathf.Abs(diff.y) > 3.6f) continue;

            Vector3 pushDir = diff;
            pushDir.y = 0f;
            if (pushDir.sqrMagnitude < 0.001f) pushDir = transform.forward;
            pushDir.Normalize();

            int dealt = AOTProgression.MissionActive
                ? Mathf.Max(1, Mathf.RoundToInt(AOTProgression.GetTitanCloseDamage(AOTProgression.SelectedMission) * 0.75f))
                : stompDamage;
            Vector3 impulse = pushDir * stompKnockbackSpeed + Vector3.up * stompKnockbackUpSpeed;

            if (AOTMultiplayer.IsConnected && networkTitan != null && networkTitan.IsSpawned)
            {
                NetworkObject pNet = p.GetComponent<NetworkObject>();
                if (pNet != null)
                    networkTitan.NotifyStompHitClientRpc(pNet.NetworkObjectId, impulse, dealt);
            }
            else
            {
                p.TakeDamage(dealt, titanHealth);
                p.ApplyExternalThrowImpulse(impulse);
            }
        }
    }

    public void ResolveArmGrabResult(bool escaped, byte armSide)
    {
        if (currentAttackType != TitanAttackType.ArmGrab || currentAttackPhase != TitanAttackPhase.Holding)
            return;

        byte resolvedSide = (armSide == 1 || armSide == 2) ? armSide : currentAttackSide;
        if (escaped)
        {
            ReleaseGrabbedPlayerWithEscapeHop();
            // Reuse the existing Titan arm-disable system directly (no duplicate system!).
            if (titanHealth != null && (resolvedSide == 1 || resolvedSide == 2))
            {
                Vector3 hitPt = attackIk != null && attackIk.GetGrabHandTransform(resolvedSide == 1) != null
                    ? attackIk.GetGrabHandTransform(resolvedSide == 1).position
                    : transform.position + Vector3.up * 3f;
                titanHealth.TryTriggerArmDisable(resolvedSide, hitPt, transform.forward);
            }
        }
        else
        {
            ThrowGrabbedPlayer(armThrowSpeed, armThrowUpSpeed, armGrabFailDamage);
        }

        SetAttackPhase(TitanAttackPhase.Recovery, armGrabRecoveryDuration);
    }

    bool BeginPlayerGrab(TitanPlayerController victim, bool mouthGrab, byte armSide)
    {
        if (victim == null || victim.isDead || victim.IsGrabbed) return false;
        TitanGrabController existingGrab = victim.GetComponent<TitanGrabController>();
        if (existingGrab != null && existingGrab.IsGrabImmune) return false;
        grabbedPlayer = victim;

        if (AOTMultiplayer.IsConnected && networkTitan != null && networkTitan.IsSpawned)
        {
            NetworkObject vNet = victim.GetComponent<NetworkObject>();
            if (vNet != null)
            {
                networkTitan.SetGrabbedPlayerNetId(vNet.NetworkObjectId);
                networkTitan.NotifyGrabStartedClientRpc(
                    vNet.NetworkObjectId,
                    mouthGrab,
                    armSide,
                    armGrabQteRequiredPresses,
                    armGrabQteDuration);
                return true;
            }
        }

        ApplyGrabToPlayerLocal(victim, mouthGrab, armSide, true, armGrabQteRequiredPresses, armGrabQteDuration);
        return true;
    }

    public void ApplyGrabToPlayerLocal(TitanPlayerController victim, bool mouthGrab, byte armSide, bool isLocalPlayer, int requiredPresses, float duration)
    {
        if (victim == null || titanHealth == null) return;
        if (attackIk == null) attackIk = GetComponentInChildren<TitanAttackIK>();
        Transform anchor = (!mouthGrab && attackIk != null) ? attackIk.GetGrabHandTransform(armSide == 1) : null;

        TitanGrabController grabCtrl = victim.GetComponent<TitanGrabController>();
        if (grabCtrl == null) grabCtrl = victim.gameObject.AddComponent<TitanGrabController>();
        grabCtrl.BeginGrab(titanHealth, anchor, mouthGrab, armSide, isLocalPlayer, requiredPresses, duration);
    }

    void ReleaseGrabbedPlayerWithEscapeHop()
    {
        if (grabbedPlayer == null) return;
        TitanPlayerController victim = grabbedPlayer;
        grabbedPlayer = null;

        Vector3 hopDir = victim.transform.position - transform.position;
        hopDir.y = 0f;
        if (hopDir.sqrMagnitude < 0.001f) hopDir = transform.forward;
        hopDir.Normalize();
        Vector3 hopVel = hopDir * armEscapeHopSpeed + Vector3.up * armEscapeHopUpSpeed;

        if (AOTMultiplayer.IsConnected && networkTitan != null && networkTitan.IsSpawned)
        {
            NetworkObject vNet = victim.GetComponent<NetworkObject>();
            if (vNet != null)
            {
                networkTitan.SetGrabbedPlayerNetId(0);
                networkTitan.NotifyGrabEndedClientRpc(vNet.NetworkObjectId, hopVel, 0);
                return;
            }
        }

        TitanGrabController grabCtrl = victim.GetComponent<TitanGrabController>();
        if (grabCtrl != null) grabCtrl.EndGrab(hopVel);
    }

    void ThrowGrabbedPlayer(float horizSpeed, float upSpeed, int dmg)
    {
        if (grabbedPlayer == null) return;
        TitanPlayerController victim = grabbedPlayer;
        grabbedPlayer = null;

        Vector3 throwDir = transform.forward;
        throwDir.y = 0f;
        if (throwDir.sqrMagnitude < 0.001f) throwDir = Vector3.forward;
        throwDir.Normalize();
        Vector3 throwVel = throwDir * horizSpeed + Vector3.up * upSpeed;

        if (AOTMultiplayer.IsConnected && networkTitan != null && networkTitan.IsSpawned)
        {
            NetworkObject vNet = victim.GetComponent<NetworkObject>();
            if (vNet != null)
            {
                networkTitan.SetGrabbedPlayerNetId(0);
                networkTitan.NotifyGrabEndedClientRpc(vNet.NetworkObjectId, throwVel, dmg);
                return;
            }
        }

        TitanGrabController grabCtrl = victim.GetComponent<TitanGrabController>();
        if (grabCtrl != null) grabCtrl.EndGrab(throwVel);
        if (dmg > 0) victim.TakeDamage(dmg, titanHealth);
    }

    void SetAttackPhase(TitanAttackPhase nextPhase, float duration)
    {
        currentAttackPhase = nextPhase;
        phaseStartTime = Time.time;
        currentPhaseDuration = Mathf.Max(0.05f, duration);
        phaseActionExecuted = false;
        SyncAttackStateToNetwork();
    }

    void FinishAttack(TitanAttackType completedType)
    {
        float now = Time.time;
        if (completedType == TitanAttackType.MouthGrab) nextMouthGrabTime = now + mouthGrabCooldown;
        else if (completedType == TitanAttackType.ArmGrab) nextArmGrabTime = now + armGrabCooldown;
        else if (completedType == TitanAttackType.FootStomp) nextStompTime = now + stompCooldown;
        else if (completedType == TitanAttackType.Punch)
        {
            nextPunchTime = now + punchCooldown;
            if (animator != null)
            {
                animator.ResetTrigger(leftPunchTrigger);
                animator.ResetTrigger(rightPunchTrigger);
            }
        }
        else if (completedType == TitanAttackType.CartLunge) nextCartLungeTime = now + Mathf.Max(30f, cartLungeCooldown);

        nextGlobalAttackTime = now + globalAttackRecovery;
        currentAttackType = TitanAttackType.None;
        currentAttackSide = 0;
        currentAttackPhase = TitanAttackPhase.None;
        HasActiveAttackWorldTarget = false;
        SyncAttackStateToNetwork();
    }

    void CancelCurrentAttack(bool releaseHeldPlayer)
    {
        if (releaseHeldPlayer && grabbedPlayer != null)
            ReleaseGrabbedPlayerWithEscapeHop();

        if (currentAttackType != TitanAttackType.None)
        {
            if (currentAttackType == TitanAttackType.Punch && animator != null)
            {
                animator.ResetTrigger(leftPunchTrigger);
                animator.ResetTrigger(rightPunchTrigger);
            }
            currentAttackType = TitanAttackType.None;
            currentAttackSide = 0;
            currentAttackPhase = TitanAttackPhase.None;
            HasActiveAttackWorldTarget = false;
            SyncAttackStateToNetwork();
        }
    }

    public void OnArmDisabled(bool isLeftArm)
    {
        byte disabledSide = isLeftArm ? (byte)1 : (byte)2;
        if ((currentAttackType == TitanAttackType.ArmGrab || currentAttackType == TitanAttackType.Punch) && currentAttackSide == disabledSide)
            CancelCurrentAttack(true);
    }

    void SyncAttackStateToNetwork()
    {
        if (AOTMultiplayer.IsConnected && AOTMultiplayer.IsHost && networkTitan != null && networkTitan.IsSpawned)
            networkTitan.SetServerAttackState((byte)currentAttackType, currentAttackSide, (byte)currentAttackPhase);
    }

    void ResetDwellTimers()
    {
        faceDwellTimer = 0f;
        leftArmDwellTimer = 0f;
        rightArmDwellTimer = 0f;
        footDwellTimer = 0f;
        cartBackDwellTimer = 0f;
    }

    bool IsArmDisabled(byte armSide)
    {
        return titanHealth != null && titanHealth.IsArmDisabled(armSide);
    }

    bool IsPlayerNearFace()
    {
        if (playerController == null || titanHealth == null) return false;
        Vector3 pPos = playerController.transform.position;
        Vector3 facePos = attackIk != null
            ? attackIk.GetMouthAnchorWorldPosition()
            : transform.position + transform.forward * 1.4f + Vector3.up * 6.5f;

        Vector3 toPlayer = pPos - transform.position;
        toPlayer.y = 0f;
        // Narrow front cone so standing beside the shoulder/arm never triggers a mouth grab.
        if (toPlayer.sqrMagnitude > 0.001f && Vector3.Dot(transform.forward, toPlayer.normalized) < 0.65f)
            return false;

        // Require the player to actually be near mouth/head height (not down at arm/chest level).
        float maxVertDiff = Mathf.Max(1.6f, mouthGrabRange * 0.65f);
        if (Mathf.Abs(pPos.y - facePos.y) > maxVertDiff)
            return false;

        float effectiveMouthRange = Mathf.Min(mouthGrabRange, 2.4f);
        return Vector3.Distance(pPos, facePos) <= effectiveMouthRange;
    }

    bool IsPlayerNearArm(bool isLeft)
    {
        if (playerController == null || titanHealth == null) return false;
        if (!titanHealth.TryGetArmSegment(isLeft, out Vector3 upper, out Vector3 elbow, out Vector3 hand))
            return false;
        Vector3 pPos = playerController.transform.position;
        Vector3 flatToPlayer = pPos - transform.position;
        flatToPlayer.y = 0f;
        // Never trigger an arm grab when the player is behind the Titan's back/nape.
        if (flatToPlayer.sqrMagnitude > 0.001f && Vector3.Dot(transform.forward, flatToPlayer.normalized) < 0.15f)
            return false;
        float actualArmLen = Vector3.Distance(upper, elbow) + Vector3.Distance(elbow, hand);
        float maxShoulderReach = Mathf.Max(0.8f, actualArmLen * 1.15f);
        if ((pPos - upper).sqrMagnitude > maxShoulderReach * maxShoulderReach)
            return false;
        float handProx = Mathf.Max(1.2f, actualArmLen * 0.72f);
        float handProxSqr = handProx * handProx;
        Vector3 forearmMid = (elbow + hand) * 0.5f;
        return (pPos - hand).sqrMagnitude <= handProxSqr
            || (pPos - forearmMid).sqrMagnitude <= handProxSqr
            || (pPos - elbow).sqrMagnitude <= handProxSqr;
    }

    bool IsPlayerUnderFeet()
    {
        if (playerController == null) return false;
        Vector3 diff = playerController.transform.position - transform.position;
        float horiz = new Vector2(diff.x, diff.z).magnitude;
        return horiz <= stompTriggerRadius && diff.y >= -1f && diff.y <= 2.4f;
    }

    TitanPlayerController FindClosestPlayerNearMouth(float range)
    {
        Vector3 facePos = attackIk != null
            ? attackIk.GetMouthAnchorWorldPosition()
            : transform.position + transform.forward * 1.4f + Vector3.up * 6.5f;
        return FindClosestValidPlayer(facePos, range);
    }

    bool IsPlayerOnCartBack(TitanPlayerController candidate)
    {
        if (!isCartTitan || candidate == null || candidate.isDead) return false;
        Vector3 local = transform.InverseTransformPoint(candidate.transform.position);
        return Mathf.Abs(local.x) <= 2.4f
            && local.z >= -3.0f && local.z <= 4.8f
            && local.y >= 1.35f && local.y <= 5.6f;
    }

    TitanPlayerController FindClosestPlayerNearArm(bool isLeft, float range)
    {
        if (titanHealth == null || !titanHealth.TryGetArmSegment(isLeft, out Vector3 upper, out Vector3 elbow, out Vector3 hand))
            return FindClosestValidPlayer(transform.position + transform.forward * 1.5f + Vector3.up * 3f, Mathf.Min(range, 2.2f));

        float actualArmLen = Vector3.Distance(upper, elbow) + Vector3.Distance(elbow, hand);
        float maxShoulderReach = Mathf.Max(0.8f, actualArmLen * 1.15f);
        float handCatchRadius = Mathf.Max(1.05f, actualArmLen * 0.55f);
        Vector3 forearmMid = (elbow + hand) * 0.5f;

        var players = TitanPlayerController.ActivePlayers;
        TitanPlayerController best = null;
        float bestSqr = handCatchRadius * handCatchRadius;
        for (int i = 0; i < players.Count; i++)
        {
            TitanPlayerController p = players[i];
            if (p == null || !p.gameObject.activeInHierarchy || p.isDead || p.IsGrabbed) continue;
            TitanGrabController g = p.GetComponent<TitanGrabController>();
            if (g != null && g.IsGrabImmune) continue;
            bool onCartBack = isCartTitan && IsPlayerOnCartBack(p);
            Vector3 pPos = p.transform.position;
            if (onCartBack)
            {
                float backDistSqr = (pPos - transform.TransformPoint(new Vector3(0f, 2.4f, 0.8f))).sqrMagnitude;
                if (best == null || backDistSqr < bestSqr)
                {
                    bestSqr = backDistSqr;
                    best = p;
                }
                continue;
            }
            Vector3 flatToPlayer = pPos - transform.position;
            flatToPlayer.y = 0f;
            // Never catch a player standing behind the Titan's back/nape.
            if (flatToPlayer.sqrMagnitude > 0.001f && Vector3.Dot(transform.forward, flatToPlayer.normalized) < 0.15f)
                continue;
            if ((pPos - upper).sqrMagnitude > maxShoulderReach * maxShoulderReach)
                continue;
            float dSqr = Mathf.Min((pPos - hand).sqrMagnitude, (pPos - forearmMid).sqrMagnitude);
            if (dSqr <= bestSqr)
            {
                bestSqr = dSqr;
                best = p;
            }
        }
        return best;
    }

    TitanPlayerController FindClosestValidPlayer(Vector3 center, float maxDist)
    {
        var players = TitanPlayerController.ActivePlayers;
        TitanPlayerController best = null;
        float bestSqr = maxDist * maxDist;
        for (int i = 0; i < players.Count; i++)
        {
            TitanPlayerController candidate = players[i];
            if (candidate == null || !candidate.gameObject.activeInHierarchy || candidate.isDead || candidate.IsGrabbed) continue;
            TitanGrabController g = candidate.GetComponent<TitanGrabController>();
            if (g != null && g.IsGrabImmune) continue;
            float d = (candidate.transform.position - center).sqrMagnitude;
            if (d <= bestSqr)
            {
                bestSqr = d;
                best = candidate;
            }
        }
        return best;
    }

    void FindNearestPlayer()
    {
        var players = TitanPlayerController.ActivePlayers;
        TitanPlayerController nearest = null;
        float nearestDistance = float.MaxValue;
        for (int i = 0; i < players.Count; i++)
        {
            TitanPlayerController candidate = players[i];
            if (candidate == null || !candidate.gameObject.activeInHierarchy || candidate.isDead) continue;
            float distance = (candidate.transform.position - transform.position).sqrMagnitude;
            if (distance >= nearestDistance) continue;
            nearestDistance = distance;
            nearest = candidate;
        }

        if (nearest != playerController)
        {
            playerController = nearest;
            player = nearest != null ? nearest.transform : null;
        }
    }

    void ApplyGravity()
    {
        if (characterController == null) return;
        if (characterController.isGrounded && verticalVelocity < 0f)
            verticalVelocity = -2f;
        else
            verticalVelocity += gravity * Time.deltaTime;
        characterController.Move(Vector3.up * verticalVelocity * Time.deltaTime);

        // Safety net: prevent any Titan from falling into the void below Shiganshina.
        if (transform.position.y < -3f)
        {
            Vector3 probeOrigin = new Vector3(transform.position.x, 120f, transform.position.z);
            if (Physics.Raycast(probeOrigin, Vector3.down, out RaycastHit hit, 150f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                bool wasEnabled = characterController.enabled;
                if (wasEnabled) characterController.enabled = false;
                transform.position = new Vector3(transform.position.x, hit.point.y + 0.35f, transform.position.z);
                if (wasEnabled) characterController.enabled = true;
                verticalVelocity = 0f;
            }
        }
    }

    public bool IsMovingForProcedural => lastWalkingState;

    void SetWalking(bool walking)
    {
        if (animator == null) return;
        if (hasSetWalking && lastWalkingState == walking) return;
        hasSetWalking = true;
        lastWalkingState = walking;
        if (walkingParameterHash == 0)
            walkingParameterHash = Animator.StringToHash(walkingParameter);
        animator.SetBool(walkingParameterHash, walking);
    }

    void PlayGrowl()
    {
        if (titanAudioSource == null)
        {
            titanAudioSource = gameObject.AddComponent<AudioSource>();
            titanAudioSource.spatialBlend = 1f;
            titanAudioSource.minDistance = 6f;
            titanAudioSource.maxDistance = 90f;
            titanAudioSource.playOnAwake = false;
        }
        AudioClip clip = growlClip != null ? growlClip : AOTAudioSynthesis.Get(AOTSoundEvent.TitanGrowl);
        titanAudioSource.PlayOneShot(clip, 0.27f * AOTAudioSettings.EffectGain);
    }
}
