using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

public sealed class KeySettingsPage : MonoBehaviour
{
    [Serializable]
    private sealed class BindingRow
    {
        public string direction;
        public Button button;
        public TMP_Text keyLabel;
        [NonSerialized] public InputAction action;
        [NonSerialized] public int index;
    }

    [SerializeField] private BindingRow[] rows;
    [SerializeField] private Button restoreDefaults;
    [SerializeField] private TMP_Text status;
    private InputAction move;
    private InputAction menu;
    private BindingRow editing;
    private InputActionRebindingExtensions.RebindingOperation rebind;
    private static int ignoreShortcutFrame = -1;
    private static bool isRebinding;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSession()
    {
        isRebinding = false;
        ignoreShortcutFrame = -1;
    }

    public static bool SuppressMenuShortcut => isRebinding || ignoreShortcutFrame == Time.frameCount;

    private void Awake()
    {
        move = InputSystem.actions?.FindAction(KeyBindingPreferences.MoveAction)?.Clone();
        menu = InputSystem.actions?.FindAction(KeyBindingPreferences.MenuAction)?.Clone();
        foreach (var row in rows)
        {
            row.action = string.IsNullOrEmpty(row.direction) ? menu : move;
            row.index = FindKeyboardBinding(row.action, row.direction);
            row.button.onClick.AddListener(() => BeginOrCancel(row));
        }
        restoreDefaults.onClick.AddListener(ResetBindings);
    }

    private void OnEnable()
    {
        status.text = "";
        Refresh();
    }

    private void OnDisable() => rebind?.Cancel();

    private void OnDestroy()
    {
        rebind?.Dispose();
        move?.Dispose();
        menu?.Dispose();
    }

    private static int FindKeyboardBinding(InputAction action, string direction)
    {
        if (action == null) return -1;
        for (int i = 0; i < action.bindings.Count; i++)
        {
            var binding = action.bindings[i];
            if (KeyBindingPreferences.IsKeyboard(binding) && (binding.name ?? "") == direction) return i;
        }
        return -1;
    }

    private void BeginOrCancel(BindingRow row)
    {
        if (row.index < 0) return;
        bool cancel = editing == row;
        rebind?.Cancel();
        if (cancel) return;

        editing = row;
        isRebinding = true;
        row.keyLabel.text = "취소";
        status.text = "새 키를 누르세요.";
        rebind = row.action.PerformInteractiveRebinding(row.index)
            .WithExpectedControlType<KeyControl>()
            .WithControlsHavingToMatchPath("<Keyboard>")
            .WithMatchingEventsBeingSuppressed()
            .OnApplyBinding((_, path) =>
            {
                if (UsesKey(move, row, path) || UsesKey(menu, row, path))
                    status.text = "이미 다른 키설정에 사용 중입니다.";
                else
                {
                    KeyBindingPreferences.Set(row.action.bindings[row.index], path);
                    status.text = "키설정을 저장했습니다.";
                }
            })
            .OnComplete(Finish)
            .OnCancel(operation =>
            {
                status.text = "";
                Finish(operation);
            });
        rebind.Start();
    }

    private static bool UsesKey(InputAction action, BindingRow row, string path)
    {
        if (action == null) return false;
        for (int i = 0; i < action.bindings.Count; i++)
        {
            if (action == row.action && i == row.index) continue;
            if (KeyBindingPreferences.IsKeyboard(action.bindings[i]) &&
                string.Equals(action.bindings[i].effectivePath, path, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private void Finish(InputActionRebindingExtensions.RebindingOperation operation)
    {
        rebind = null;
        editing = null;
        isRebinding = false;
        ignoreShortcutFrame = Time.frameCount;
        operation.Dispose();
        Refresh();
    }

    private void ResetBindings()
    {
        rebind?.Cancel();
        foreach (var row in rows)
            if (row.index >= 0) KeyBindingPreferences.Remove(row.action.bindings[row.index]);
        KeyBindingPreferences.Commit();
        status.text = "기본 키로 복원했습니다.";
        Refresh();
    }

    private void Refresh()
    {
        if (move != null) KeyBindingPreferences.Apply(move);
        if (menu != null) KeyBindingPreferences.Apply(menu);
        foreach (var row in rows)
        {
            row.button.interactable = row.index >= 0;
            row.keyLabel.text = row.index >= 0 ? row.action.GetBindingDisplayString(row.index) : "미연결";
        }
    }
}
