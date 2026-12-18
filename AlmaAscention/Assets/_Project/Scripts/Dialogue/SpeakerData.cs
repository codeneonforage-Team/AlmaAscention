using UnityEngine;

[CreateAssetMenu(menuName = "Dialogue/Speaker")]
public sealed class SpeakerData : ScriptableObject
{
    public string speakerName;
    public Sprite portrait;
    public Color nameColor = Color.white;
}
