
using UnityEngine;

[RequireComponent(typeof(CharacterController))]
public class TitanAI : MonoBehaviour
{
    [Header("Detection")]
    public float detectionRange = 40f;

    [Header("Movement")]
    public float moveSpeed = 3f;
    public float attackDistance = 3f;
    public float turnSpeed = 35f;
    public float gravity = -20f;

    [Header("Attack")]
    public float attackCooldown = 2f;
    [Tooltip("Base punch strength. Damage is reduced in distance bands inside the existing attack range.")]
    public int damage = 25;
    public float attackRange = 3.5f;
    public float attackAngle = 65f;

    [Header("Punch Timing")]
    public float leftPunchHitDelay = 0.7f;
    public float rightPunchHitDelay = 0.7f;
    public float attackFailsafeTime = 3f;

    [Header("House Destruction")]
    public float houseBreakStuckTime = 0.35f;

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

    private Transform player;
    private TitanPlayerController playerController;
    private CharacterController playerCharacterController;
    private CharacterController characterController;
    private TitanHealth titanHealth;
    private AudioSource titanAudioSource;

    private float nextAttackTime;
    private float hitTime;
    private float attackEndTime;
    private float verticalVelocity;
    private float obstructedHouseTime;

    private bool attacking;
    private bool hitApplied;
    private bool leftPunch;
    private bool housePunch;
    private bool wasKnockedDown;
    private int walkingParameterHash;
    private bool hasSetWalking;
    private bool lastWalkingState;
    private float nextDistantAiTick;
    private GameObject houseHitDuringMove;
    private GameObject obstructingHouse;
    private GameObject housePunchTarget;

    public bool IsAttacking => attacking;

    public void SetNetworkAuthority(bool serverAuthority)
    {
        enabled = serverAuthority;
    }

    void Awake()
    {
        // Give the player time to circle behind a Titan while preserving its chase logic.
        turnSpeed = Mathf.Min(turnSpeed, 30f);
        characterController = GetComponent<CharacterController>();
        titanHealth = GetComponent<TitanHealth>();
        titanAudioSource = GetComponent<AudioSource>();

        if (characterController != null)
        {
            characterController.center = new Vector3(0f, 1f, 0f);
            characterController.radius = 0.12f;
            characterController.height = 2f;
            characterController.skinWidth = 0.02f;
            characterController.stepOffset = 0.3f;
            characterController.slopeLimit = 45f;
        }

        // Shrink the root CapsuleCollider to match the actual torso so players hooking in don't hit an invisible air barrier.
        CapsuleCollider bodyCollider = GetComponent<CapsuleCollider>();
        if (bodyCollider != null)
        {
            bodyCollider.radius = Mathf.Min(bodyCollider.radius, 0.12f);
        }
    }

    void Start()
    {
        FindNearestPlayer();

        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        if (animator != null)
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

        walkingParameterHash = Animator.StringToHash(walkingParameter);
        SetWalking(false);
    }

    void Update()
    {
        if (AOTMultiplayer.IsConnected && !AOTMultiplayer.IsHost) return;
        if (titanHealth == null) titanHealth = GetComponent<TitanHealth>();
        if (titanHealth != null && titanHealth.IsBlinded)
        {
            if (attacking)
            {
                attacking = false;
                hitApplied = false;
                housePunch = false;
                housePunchTarget = null;
                if (animator != null)
                {
                    animator.ResetTrigger(leftPunchTrigger);
                    animator.ResetTrigger(rightPunchTrigger);
                }
            }
            ResetHouseObstruction();
            SetWalking(false);
            ApplyGravity();
            return;
        }
        FindNearestPlayer();
        if (player == null)
        {
            SetWalking(false);
            ApplyGravity();
            return;
        }

        bool knockedDown = titanHealth != null && titanHealth.IsKnockedDown;
        if (knockedDown && !wasKnockedDown)
        {
            if (attacking)
            {
                attacking = false;
                hitApplied = false;
                housePunch = false;
                housePunchTarget = null;
                if (animator != null)
                {
                    animator.ResetTrigger(leftPunchTrigger);
                    animator.ResetTrigger(rightPunchTrigger);
                }
            }
            ResetHouseObstruction();
            nextAttackTime = Mathf.Max(nextAttackTime, Time.time + 1.2f);
        }
        wasKnockedDown = knockedDown;

        // Tiered idle throttling for distant grounded Titans well outside detectionRange:
        // nearby, attacking, blinded, or knocked-down Titans always run at full frame rate.
        if (!attacking && !knockedDown && characterController != null && characterController.isGrounded &&
            Time.time < nextDistantAiTick)
        {
            return;
        }

        Vector3 direction = player.position - transform.position;
        direction.y = 0f;

        float distance = direction.magnitude;
        if (!attacking && !knockedDown && characterController != null && characterController.isGrounded &&
            distance > detectionRange * 1.25f)
        {
            nextDistantAiTick = Time.time + 0.2f;
            SetWalking(false);
            return;
        }
        nextDistantAiTick = 0f;
        float effectiveTurnSpeed = knockedDown ? turnSpeed * 0.35f : turnSpeed;

        if (distance <= detectionRange && direction.sqrMagnitude > 0.001f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(direction);

            transform.rotation = Quaternion.RotateTowards(
                transform.rotation,
                targetRotation,
                effectiveTurnSpeed * Time.deltaTime
            );
        }

        if (attacking)
        {
            SetWalking(false);

            if (!hitApplied && Time.time >= hitTime)
            {
                hitApplied = true;
                TryApplyDamage();
            }

            if (Time.time >= attackEndTime)
                attacking = false;

            ApplyGravity();
            return;
        }

        if (knockedDown)
        {
            ResetHouseObstruction();
            SetWalking(false);

            // While kneeling, the Titan cannot walk but can still swing at nearby players.
            if (distance <= attackRange && Time.time >= nextAttackTime)
                StartPunch();

            ApplyGravity();
            return;
        }

        if (distance > detectionRange)
        {
            SetWalking(false);
            ApplyGravity();
            return;
        }

        if (distance > attackDistance)
        {
            SetWalking(true);

            Vector3 movement =
                transform.forward * moveSpeed;

            movement.y = verticalVelocity;

            Vector3 previousPosition = transform.position;
            houseHitDuringMove = null;
            characterController.Move(
                movement * Time.deltaTime
            );
            TrackHouseObstruction(previousPosition);
        }
        else
        {
            SetWalking(false);

            if (Time.time >= nextAttackTime)
                StartPunch();

            ApplyGravity();
        }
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
            playerCharacterController = nearest != null ? nearest.GetComponent<CharacterController>() : null;
        }
    }

    void ApplyGravity()
    {
        if (characterController == null)
            return;

        if (characterController.isGrounded && verticalVelocity < 0f)
            verticalVelocity = -2f;
        else
            verticalVelocity += gravity * Time.deltaTime;

        characterController.Move(
            Vector3.up * verticalVelocity * Time.deltaTime
        );
    }

    void StartPunch()
    {
        StartPunch(null);
    }

    void StartPunch(GameObject houseToBreak)
    {
        if (animator == null)
            return;

        attacking = true;
        hitApplied = false;
        housePunch = houseToBreak != null;
        housePunchTarget = houseToBreak;
        PlayGrowl();

        leftPunch = Random.value < 0.5f;

        float hitDelay = leftPunch
            ? leftPunchHitDelay
            : rightPunchHitDelay;

        hitTime = Time.time + hitDelay;
        attackEndTime = Time.time + attackFailsafeTime;
        nextAttackTime = attackEndTime + attackCooldown;

        animator.SetBool(walkingParameter, false);

        animator.ResetTrigger(leftPunchTrigger);
        animator.ResetTrigger(rightPunchTrigger);

        animator.SetTrigger(
            leftPunch ? leftPunchTrigger : rightPunchTrigger
        );
    }

    void TryApplyDamage()
    {
        if (housePunch)
        {
            GameObject target = housePunchTarget;
            housePunchTarget = null;
            housePunch = false;
            if (target != null)
                Destroy(target);
            return;
        }

        if (player == null || playerController == null)
            return;

        Vector3 direction = player.position - transform.position;
        direction.y = 0f;

        if (direction.magnitude > attackRange)
            return;

        if (direction.sqrMagnitude > 0.001f &&
            Vector3.Angle(transform.forward, direction) > attackAngle)
            return;

        // Base the falloff on the gap between the characters' collider surfaces,
        // normalized against the actual maximum reachable surface distance.
        float combinedRadius = 0f;
        if (characterController != null && playerCharacterController != null)
            combinedRadius = characterController.radius + playerCharacterController.radius;
        float surfaceDistance = Mathf.Max(0f, direction.magnitude - combinedRadius);
        float maxSurfaceDistance = Mathf.Max(0.1f, attackRange - combinedRadius);

        playerController.TakeDamage(GetDamageAtDistance(surfaceDistance, maxSurfaceDistance), titanHealth);
    }

    void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if (attacking || hit.collider == null) return;
        GameObject house = FindResidentialHouse(hit.collider.transform);
        if (house != null) houseHitDuringMove = house;
    }

    void TrackHouseObstruction(Vector3 previousPosition)
    {
        if (houseHitDuringMove == null || Time.deltaTime <= 0f)
        {
            ResetHouseObstruction();
            return;
        }

        Vector3 displacement = transform.position - previousPosition;
        displacement.y = 0f;
        float forwardProgress = Vector3.Dot(displacement, transform.forward);
        if (forwardProgress >= moveSpeed * Time.deltaTime * 0.35f)
        {
            ResetHouseObstruction();
            return;
        }

        if (obstructingHouse != houseHitDuringMove)
        {
            obstructingHouse = houseHitDuringMove;
            obstructedHouseTime = 0f;
        }

        obstructedHouseTime += Time.deltaTime;
        if (obstructedHouseTime < Mathf.Max(0.05f, houseBreakStuckTime)) return;

        GameObject target = obstructingHouse;
        ResetHouseObstruction();
        StartPunch(target);
    }

    void ResetHouseObstruction()
    {
        obstructingHouse = null;
        obstructedHouseTime = 0f;
    }

    static GameObject FindResidentialHouse(Transform candidate)
    {
        for (Transform current = candidate; current != null; current = current.parent)
            if (current.name.StartsWith("Great Commandery", System.StringComparison.Ordinal))
                return null;

        for (Transform current = candidate; current != null; current = current.parent)
        {
            string objectName = current.name;
            if (objectName.StartsWith("Shiganshina House ", System.StringComparison.Ordinal) ||
                objectName.StartsWith("Existing House Model | Outer Ward ", System.StringComparison.Ordinal))
                return current.gameObject;
        }
        return null;
    }

    int GetDamageAtDistance(float distance, float maxSurfaceDistance)
    {
        if (maxSurfaceDistance <= 0f || distance > maxSurfaceDistance)
            return 0;

        int closeDamage = AOTProgression.MissionActive
            ? AOTProgression.GetTitanCloseDamage(AOTProgression.SelectedMission)
            : Mathf.Max(1, Mathf.RoundToInt(damage * 0.5f));

        // Normalize by actual max surface gap so all 3 bands are reachable while
        // standing still at attackDistance (<= 3.0m center / <= 2.25m surface) still deals full damage.
        float rangePart = distance / maxSurfaceDistance;
        float damageScale = rangePart <= 0.82f ? 1f
            : rangePart <= 0.92f ? 0.65f
            : 0.35f;

        return Mathf.Max(1, Mathf.RoundToInt(closeDamage * damageScale));
    }

    void SetWalking(bool walking)
    {
        if (animator == null)
            return;
        if (hasSetWalking && lastWalkingState == walking)
            return;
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
