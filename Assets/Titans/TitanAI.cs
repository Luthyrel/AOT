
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
    public int damage = 25;
    public float attackRange = 3.5f;
    public float attackAngle = 65f;

    [Header("Punch Timing")]
    public float leftPunchHitDelay = 0.7f;
    public float rightPunchHitDelay = 0.7f;
    public float attackFailsafeTime = 3f;

    [Header("Animation")]
    public Animator animator;
    public string walkingParameter = "IsWalking";
    public string leftPunchTrigger = "LeftPunch";
    public string rightPunchTrigger = "RightPunch";
    public AudioClip growlClip;

    private Transform player;
    private TitanPlayerController playerController;
    private CharacterController characterController;
    private AudioSource titanAudioSource;

    private float nextAttackTime;
    private float hitTime;
    private float attackEndTime;
    private float verticalVelocity;

    private bool attacking;
    private bool hitApplied;
    private bool leftPunch;

    void Awake()
    {
        // Give the player time to circle behind a Titan while preserving its chase logic.
        turnSpeed = Mathf.Min(turnSpeed, 30f);
        characterController = GetComponent<CharacterController>();
        titanAudioSource = GetComponent<AudioSource>();

        if (characterController != null)
        {
            characterController.center = new Vector3(0f, 1f, 0f);
            characterController.radius = 0.25f;
            characterController.height = 2f;
            characterController.skinWidth = 0.08f;
            characterController.stepOffset = 0.3f;
            characterController.slopeLimit = 45f;
        }
    }

    void Start()
    {
        GameObject playerObject = GameObject.Find("Player");

        if (playerObject != null)
        {
            player = playerObject.transform;
            playerController =
                playerObject.GetComponent<TitanPlayerController>();
        }

        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        SetWalking(false);
    }

    void Update()
    {
        if (player == null)
        {
            SetWalking(false);
            ApplyGravity();
            return;
        }

        Vector3 direction = player.position - transform.position;
        direction.y = 0f;

        float distance = direction.magnitude;

        if (distance <= detectionRange && direction.sqrMagnitude > 0.001f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(direction);

            transform.rotation = Quaternion.RotateTowards(
                transform.rotation,
                targetRotation,
                turnSpeed * Time.deltaTime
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

            characterController.Move(
                movement * Time.deltaTime
            );
        }
        else
        {
            SetWalking(false);

            if (Time.time >= nextAttackTime)
                StartPunch();

            ApplyGravity();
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
        if (animator == null)
            return;

        attacking = true;
        hitApplied = false;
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
        if (player == null || playerController == null)
            return;

        Vector3 direction = player.position - transform.position;
        direction.y = 0f;

        if (direction.magnitude > attackRange)
            return;

        if (direction.sqrMagnitude > 0.001f &&
            Vector3.Angle(transform.forward, direction) > attackAngle)
            return;

        playerController.TakeDamage(damage);
    }

    void SetWalking(bool walking)
    {
        if (animator != null)
            animator.SetBool(walkingParameter, walking);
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
