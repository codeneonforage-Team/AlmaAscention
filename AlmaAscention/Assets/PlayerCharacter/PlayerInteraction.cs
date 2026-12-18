using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerCharacter), typeof(InteractionPrompt))]
public sealed class PlayerInteraction : MonoBehaviour
{
    [SerializeField] private InputActionAsset inputActions;
    private InputAction interact;
    private PlayerCharacter player;
    private PlayerCharacterController movement;
    private InteractionPrompt prompt;
    private DialogueManager dialogue;

    public bool BeginDialogue(DialogueManager manager)
    {
        if (dialogue != null || !isActiveAndEnabled || !CanInteract) return false;
        dialogue = manager;
        prompt.SetVisible(false);
        return true;
    }

    public void ReleaseDialogue(DialogueManager manager)
    {
        if (dialogue == manager) dialogue = null;
    }

    private void Awake()
    {
        player = GetComponent<PlayerCharacter>();
        movement = GetComponent<PlayerCharacterController>();
        prompt = GetComponent<InteractionPrompt>();
        interact = inputActions.FindAction("Player/Interact", throwIfNotFound: true).Clone();
    }

    private void OnEnable() => interact.Enable();

    private void OnDisable()
    {
        interact?.Disable();
        if (dialogue != null) dialogue.EndDialogue();
        if (prompt != null) prompt.SetVisible(false);
    }

    private void OnDestroy() => interact?.Dispose();

    private bool CanInteract => movement.isActiveAndEnabled && Application.isFocused
        && !SettingManager.IsOpen && !SceneFadeTransition.IsTransitioning;

    // Resolve once after movement so the prompt and input use the same target.
    private void LateUpdate()
    {
        // Consume each press once, including the press that closes the conversation.
        if (dialogue != null)
        {
            if (Application.isFocused && !SettingManager.IsOpen &&
                !SceneFadeTransition.IsTransitioning && interact.WasPressedThisFrame())
                dialogue.Advance();
            return;
        }

        var target = CanInteract ? Interactable.FindNearest(transform.position) : null;
        if (target != null && interact.WasPressedThisFrame())
        {
            target.Interact(player);
            if (!isActiveAndEnabled) return;
            target = CanInteract ? Interactable.FindNearest(transform.position) : null;
        }
        prompt.SetVisible(target != null);
    }
}
