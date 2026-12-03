using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Action-based movement within the terminal plaza and entrance walkway.</summary>
public sealed class PlayerCharacterController : MonoBehaviour
{
    [SerializeField, Min(0)] private float moveSpeed = 3f;
    [SerializeField] private Transform visual;
    [SerializeField] private InputActionAsset inputActions;
    private PlayerCharacterAnimation spriteAnimation;
    private InputAction moveAction;

    private void Awake()
    {
        spriteAnimation = GetComponent<PlayerCharacterAnimation>();
        if (inputActions == null)
        {
            Debug.LogError("PlayerCharacterController requires an input actions asset.", this);
            return;
        }
        // Own the action lifecycle without enabling/disabling the shared project or UI actions.
        moveAction = inputActions.FindAction(KeyBindingPreferences.MoveAction, throwIfNotFound: true).Clone();
    }

    private void OnEnable()
    {
        KeyBindingPreferences.Changed += ApplyKeyBindings;
        ApplyKeyBindings();
        moveAction?.Enable();
    }

    private void OnDisable()
    {
        KeyBindingPreferences.Changed -= ApplyKeyBindings;
        moveAction?.Disable();
        if (spriteAnimation != null) spriteAnimation.SetMovement(Vector2.zero, 0);
    }

    private void OnDestroy() => moveAction?.Dispose();

    private void ApplyKeyBindings()
    {
        if (moveAction != null) KeyBindingPreferences.Apply(moveAction);
    }

    private void Update()
    {
        Vector2 input = Application.isFocused && moveAction != null
            ? moveAction.ReadValue<Vector2>() : Vector2.zero;
        Move(input, Time.deltaTime);
    }

    public void Move(Vector2 input, float deltaTime)
    {
        Vector2 position = transform.position;
        Vector2 previousPosition = position;
        Vector2 step = Vector2.ClampMagnitude(input, 1) * (moveSpeed * Mathf.Max(0, deltaTime));
        // Axis-separated movement slides along the edges of the painted walkway.
        var next = position + new Vector2(step.x, 0);
        if (IsWalkable(next)) position = next;
        next = position + new Vector2(0, step.y);
        if (IsWalkable(next)) position = next;
        transform.position = new Vector3(position.x, position.y, 0);
        if (spriteAnimation != null) spriteAnimation.SetMovement(position - previousPosition, deltaTime);
    }

    public static bool IsWalkable(Vector2 p)
    {
        // Coordinates are feet positions; scenery remains non-interactive.
        return (p.x >= -7.8f && p.x <= 7.8f && p.y >= -1.15f && p.y <= .1f)
            || (p.x >= -3.5f && p.x <= 3.5f && p.y >= -2.6f && p.y <= .1f)
            || (p.x >= -.85f && p.x <= .85f && p.y >= -4.25f && p.y <= -1f)
            || (p.x >= -1.35f && p.x <= 1.35f && p.y >= 0 && p.y <= 3.1f);
    }
}
