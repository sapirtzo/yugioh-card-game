using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(Animator))]
public class PlayerController : MonoBehaviour
{
    [Header("Movement")]
    public float moveSpeed = 4f;

    [Header("Collision")]
    public LayerMask solidLayer;  // assign "Ground" or "Solid" layer in Inspector

    private Rigidbody2D rb;
    private Animator animator;
    private Vector2 moveInput;
    private Vector2 lastDirection = Vector2.down; // default facing

    // Animator parameter hashes — faster than string lookups
    private static readonly int HashMoveX = Animator.StringToHash("MoveX");
    private static readonly int HashMoveY = Animator.StringToHash("MoveY");
    private static readonly int HashMoving = Animator.StringToHash("IsMoving");
    private static readonly int HashLastX = Animator.StringToHash("LastX");
    private static readonly int HashLastY = Animator.StringToHash("LastY");

    // Block all input while dialogue or scene transition is playing
    public static bool InputLocked = false;

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        animator = GetComponent<Animator>();

        rb.gravityScale = 0f;   // top-down — no gravity
        rb.freezeRotation = true;
    }

    void Update()
    {
        if (InputLocked)
        {
            moveInput = Vector2.zero;
            return;
        }

        moveInput = new Vector2(
            Input.GetAxisRaw("Horizontal"),
            Input.GetAxisRaw("Vertical")
        ).normalized;

        UpdateAnimator();
    }

    void FixedUpdate()
    {
        rb.MovePosition(rb.position + moveInput * moveSpeed * Time.fixedDeltaTime);
    }

    // ── Animator ──────────────────────────────────────────────────

    private void UpdateAnimator()
    {
        bool isMoving = moveInput != Vector2.zero;
        animator.SetBool(HashMoving, isMoving);

        if (isMoving)
        {
            animator.SetFloat(HashMoveX, moveInput.x);
            animator.SetFloat(HashMoveY, moveInput.y);

            lastDirection = moveInput;
        }

        // Always keep last direction so idle faces the right way
        animator.SetFloat(HashLastX, lastDirection.x);
        animator.SetFloat(HashLastY, lastDirection.y);
    }

    // ── Camera follow helper ──────────────────────────────────────
    // Call this from a CameraFollow component instead of doing it here,
    // but exposed as a property for convenience

    public Vector2 Position => rb.position;
}