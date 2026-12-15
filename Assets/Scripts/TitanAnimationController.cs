
using UnityEngine;

public class TitanAnimationController : MonoBehaviour
{
    public Animator animator;
    public CharacterController characterController;

    void Awake()
    {
        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        if (characterController == null)
            characterController = GetComponent<CharacterController>();
    }

    void Update()
    {
        if (animator == null || characterController == null)
            return;

        Vector3 velocity = characterController.velocity;
        velocity.y = 0f;

        float horizontal = Input.GetAxisRaw("Horizontal");
        float vertical = Input.GetAxisRaw("Vertical");

        animator.SetFloat("Speed", velocity.magnitude);
        animator.SetFloat("Horizontal", horizontal);
        animator.SetFloat("Vertical", vertical);
    }
}
