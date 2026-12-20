
using UnityEngine;

public class TitanAnimationController : MonoBehaviour
{
    public Animator animator;
    public CharacterController characterController;
    private TitanODMController odmController;
    private AOTNetworkPlayer networkPlayer;

    void Awake()
    {
        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        if (characterController == null)
            characterController = GetComponent<CharacterController>();

        odmController = GetComponent<TitanODMController>();
        networkPlayer = GetComponentInParent<AOTNetworkPlayer>();
    }

    void Update()
    {
        if (animator == null || characterController == null)
            return;

        // Remote player roots are moved by NetworkTransform, not CharacterController.Move.
        // Their animation parameters are supplied by AOTNetworkPlayer; deriving them
        // from this local CharacterController would overwrite the replicated values.
        if (networkPlayer != null && networkPlayer.IsSpawned && !networkPlayer.IsOwner)
            return;

        bool odmMovementActive = odmController != null &&
            (odmController.IsFlightPoseActive || odmController.IsGrappling || odmController.IsBoosting);
        if (!characterController.isGrounded || odmMovementActive)
        {
            // Ground locomotion parameters must stay neutral in the air and during
            // ODM movement, even if A/D or the movement stick is still held.
            // This only suppresses the walk/strafe animation; movement is unchanged.
            animator.SetFloat("Speed", 0f);
            animator.SetFloat("Horizontal", 0f);
            animator.SetFloat("Vertical", 0f);
            return;
        }

        Vector3 velocity = characterController.velocity;
        velocity.y = 0f;

        float horizontal = Input.GetAxisRaw("Horizontal");
        float vertical = Input.GetAxisRaw("Vertical");

        animator.SetFloat("Speed", velocity.magnitude);
        animator.SetFloat("Horizontal", horizontal);
        animator.SetFloat("Vertical", vertical);
    }
}
