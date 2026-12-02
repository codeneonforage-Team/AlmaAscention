using UnityEngine;

// Keeps the shared window available to builds through a serialized asset reference.
public sealed class SettingsWindowReference : ScriptableObject
{
    [SerializeField] private SettingsWindow prefab;
    public SettingsWindow Prefab => prefab;
}
