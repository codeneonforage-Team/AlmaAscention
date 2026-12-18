using UnityEngine;

public sealed class NPCDialogue : MonoBehaviour
{
    [SerializeField] private DialogueManager manager;
    [SerializeField] private DialogueData dialogue;

    // Bound to TerminalNpc.onInteract in the scene.
    public void StartDialogue(PlayerCharacter player)
    {
        if (isActiveAndEnabled && manager != null && manager.isActiveAndEnabled)
            manager.StartDialogue(dialogue, player);
    }
}
