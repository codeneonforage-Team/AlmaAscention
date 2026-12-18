using UnityEngine;

[RequireComponent(typeof(DialogueUI))]
public sealed class DialogueManager : MonoBehaviour
{
    private DialogueUI view;
    private DialogueData current;
    private PlayerCharacter player;
    private int index;

    private void Awake() => view = GetComponent<DialogueUI>();

    public void StartDialogue(DialogueData data, PlayerCharacter actor)
    {
        if (current != null || data == null || data.lines == null || data.lines.Length == 0 ||
            actor == null || !actor.TryGetComponent<PlayerInteraction>(out var input) ||
            !input.BeginDialogue(this)) return;

        current = data;
        player = actor;
        player.SetMovementEnabled(false);
        index = 0;
        ShowLine();
    }

    private void ShowLine()
    {
        var line = current.lines[index];
        view.Show(line, index == current.lines.Length - 1);
    }

    public void Advance()
    {
        if (current == null || view.CompleteTyping()) return;
        if (++index < current.lines.Length) ShowLine();
        else EndDialogue();
    }

    private void OnDisable() => EndDialogue();

    public void EndDialogue()
    {
        if (current == null) return;
        current = null;
        if (view != null) view.Hide();
        if (player != null)
        {
            player.GetComponent<PlayerInteraction>().ReleaseDialogue(this);
            player.SetMovementEnabled(true);
        }
        player = null;
    }
}
