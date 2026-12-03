using System;
using UnityEngine;
using UnityEngine.InputSystem;

public static class KeyBindingPreferences
{
    public const string MoveAction = "Player/Move";
    public const string MenuAction = "Player/ToggleSettings";
    public static event Action Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSession() => Changed = null;

    private static string Key(InputBinding binding) => $"Input.Keyboard.{binding.id:D}";

    public static void Apply(InputAction action)
    {
        for (int i = 0; i < action.bindings.Count; i++)
        {
            var binding = action.bindings[i];
            if (!IsKeyboard(binding)) continue;
            string saved = PlayerPrefs.GetString(Key(binding));
            if (!string.IsNullOrEmpty(saved)) action.ApplyBindingOverride(i, saved);
            else if (binding.overridePath != null) action.RemoveBindingOverride(i);
        }
    }

    public static bool IsKeyboard(InputBinding binding) =>
        binding.path?.StartsWith("<Keyboard>/", StringComparison.OrdinalIgnoreCase) == true;

    public static void Set(InputBinding binding, string path)
    {
        PlayerPrefs.SetString(Key(binding), path);
        Commit();
    }

    public static void Remove(InputBinding binding) => PlayerPrefs.DeleteKey(Key(binding));

    public static void Commit()
    {
        PlayerPrefs.Save();
        Changed?.Invoke();
    }
}
