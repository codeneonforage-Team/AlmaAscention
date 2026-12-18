using UnityEngine;

[System.Serializable]
public sealed class DialogueLine
{
    public SpeakerData speaker;
    [TextArea(3, 6)] public string text;
}

[CreateAssetMenu(menuName = "Dialogue/Conversation")]
public sealed class DialogueData : ScriptableObject
{
    public DialogueLine[] lines;
}
