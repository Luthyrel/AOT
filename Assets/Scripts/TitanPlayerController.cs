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
    public float damageMoment = 0.75f;
    public float attackFailsafeTime = 5f;

    [Header("Health")]
    public int maxHealth = 100;
    public int currentHealth = 100;
    public bool isDead = false;

    private CharacterController controller;
    private TitanMobileControls mobileControls;
    private float verticalVelocity;
    private float cameraPitch;

    private bool isAttacking;
    private bool damageApplied;
    private float attackStartTime;
    private float attackUnlockTime;
    private float attackDuration;

    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int SwordAttackHash = Animator.StringToHash("SwordAttack");

    private bool IsMobile => Application.isMobilePlatform;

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
        if (cameraPivot == null)
            Debug.LogWarning("Camera Pivot atanmamış!");
        if (odmController == null)
            odmController = GetComponent<TitanODMController>();

        if (IsMobile)
            mobileControls = TitanMobileControls.EnsureCreated();

        // Only desktop builds capture/lock the mouse. The mobile camera uses swipes.
        if (!IsMobile)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    void Update()
    {
        if (Time.timeScale == 0f || isDead)
            return;

        Look();
        Move();
        HandleAttack();
        HandleManualReload();
    }

    void LateUpdate()
    {
        if (!isAttacking || animator == null)
            return;

        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
        if (!damageApplied && state.IsName("SwordAttack") && state.normalizedTime >= damageMoment)
        {
            damageApplied = true;
            bool hitTitan = titanCombat != null && titanCombat.Attack();
            // A hit already plays the impact clip; only misses get the swing clip.
            if (!hitTitan && titanCombat != null)
                titanCombat.PlaySwingSound();
        }

        if (Time.time >= attackUnlockTime ||
            Time.time - attackStartTime >= Mathf.Max(attackFailsafeTime, 1f))
        {
            FinishAttack();
        }
    }

    void Look()
    {
        if (cameraPivot == null)
            return;

        if (IsMobile)
        {
            if (mobileControls == null)
                mobileControls = TitanMobileControls.Instance;
            if (mobileControls == null)
                return;

            Vector2 swipe = mobileControls.ConsumeLookDelta();
            float touchSensitivity = mouseSensitivity * 0.08f;
            transform.Rotate(Vector3.up * swipe.x * touchSensitivity);
            cameraPitch -= swipe.y * touchSensitivity;
        }
        else
        {
            float mouseX = Input.GetAxis("Mouse X") * mouseSensitivity;
            float mouseY = Input.GetAxis("Mouse Y") * mouseSensitivity;
            transform.Rotate(Vector3.up * mouseX);
            cameraPitch -= mouseY;
        }

        cameraPitch = Mathf.Clamp(cameraPitch, -50f, 85f);
        cameraPivot.localRotation = Quaternion.Euler(cameraPitch, 0f, 0f);
    }

    void Move()
    {
        if (controller == null || !controller.enabled)
            return;

        if (odmController != null && odmController.IsGrappling)
        {
            // Do not leave a mobile jump tap queued while the player is being pulled.
            // The same button can be held to boost the ODM without causing a surprise jump on release.
            if (IsMobile && mobileControls != null)
                mobileControls.ConsumeJumpPressed();

            if (animator != null && !isAttacking)
                animator.SetFloat(SpeedHash, 0f);
            return;
        }

        float x;
        float z;
        bool jumpPressed;

        if (IsMobile)
        {
            if (mobileControls == null)
                mobileControls = TitanMobileControls.Instance;
            Vector2 joystick = mobileControls != null ? mobileControls.MovementInput : Vector2.zero;
            x = joystick.x;
            z = joystick.y;
            jumpPressed = mobileControls != null && mobileControls.ConsumeJumpPressed();
        }
        else
        {
            x = (Input.GetKey(TitanKeybinds.right) ? 1f : 0f) -
                (Input.GetKey(TitanKeybinds.left) ? 1f : 0f);
            z = (Input.GetKey(TitanKeybinds.forward) ? 1f : 0f) -
                (Input.GetKey(TitanKeybinds.backward) ? 1f : 0f);
            jumpPressed = TitanKeybinds.GetKeyDown(TitanKeybinds.Action.Jump);
        }

        Vector3 move = transform.right * x + transform.forward * z;
        move = Vector3.ClampMagnitude(move, 1f);

        bool grounded = controller.isGrounded;
        if (grounded && verticalVelocity < 0f)
            verticalVelocity = -2f;

        if (grounded && jumpPressed)
        {
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            if (animator != null && !isAttacking)
                animator.Play("Jumping", 0, 0f);
        }

        verticalVelocity += gravity * Time.deltaTime;
        if (animator != null && !isAttacking)
            animator.SetFloat(SpeedHash, move.magnitude);

        Vector3 horizontalMovement = move * moveSpeed * Time.deltaTime;
        Vector3 verticalMovement = Vector3.up * verticalVelocity * Time.deltaTime;
        controller.Move(horizontalMovement + verticalMovement);
    }

    void HandleAttack()
    {
        bool attackPressed;
        if (IsMobile)
        {
            if (mobileControls == null)
                mobileControls = TitanMobileControls.Instance;
            attackPressed = mobileControls != null && mobileControls.ConsumeAttackPressed();
        }
        else
        {
            attackPressed = TitanKeybinds.GetKeyDown(TitanKeybinds.Action.Attack);
        }

        if (!attackPressed || isAttacking || animator == null)
            return;

        if (titanCombat == null)
            titanCombat = GetComponent<TitanCombat>();

        isAttacking = true;
        damageApplied = false;
        attackStartTime = Time.time;
        animator.ResetTrigger("Attack");
        animator.Play(SwordAttackHash, 0, 0f);
        animator.Update(0f);

        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
        attackDuration = state.length;
        if (attackDuration <= 0f)
            attackDuration = 1f;

        float animatorSpeed = Mathf.Abs(animator.speed);
        if (animatorSpeed > 0.01f)
            attackDuration /= animatorSpeed;
        attackUnlockTime = Time.time + attackDuration;
    }

    void FinishAttack()
    {
        if (!isAttacking)
            return;
        isAttacking = false;
    }

    void HandleManualReload()
    {
        bool pressed;
        if (IsMobile)
        {
            if (mobileControls == null) mobileControls = TitanMobileControls.Instance;
            pressed = mobileControls != null && mobileControls.ConsumeReloadPressed();
        }
        else pressed = TitanKeybinds.GetKeyDown(TitanKeybinds.Action.Reload);
        if (!AOTProgression.MissionActive || !pressed) return;
        if (AOTSupplyStation.IsAnyInRange(transform))
        {
            AOTSupplyStation.TryUseNearby(this, odmController);
            return;
        }
        if (AOTProgression.MissionBladeUsesRemaining > 0) return;
        AOTProgression.TryUseManualReload();
    }

    public void StopAutomaticJump()
    {
        verticalVelocity = -2f;
    }

    public void TakeDamage(int damage)
    {
        if (isDead || damage <= 0)
            return;
        int actualDamage = Mathf.Min(damage, currentHealth);
        currentHealth -= damage;
        currentHealth = Mathf.Clamp(currentHealth, 0, maxHealth);
        AOTProgression.RecordPlayerDamage(actualDamage);
        if (currentHealth <= 0)
            Die();
    }

    public void Die()
    {
        if (isDead)
            return;
        isDead = true;
        isAttacking = false;
        if (!IsMobile)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}
