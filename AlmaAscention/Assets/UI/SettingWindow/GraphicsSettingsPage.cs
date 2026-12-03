using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class GraphicsSettingsPage : MonoBehaviour
{
    private const float PreviewSeconds = 15;
    private static readonly int[] FrameRates = { DisplayPreferences.ProjectDefaultFrameRate, 30, 60, 120, -1 };

    [SerializeField] private Button screenMode, frameLimit, apply, cancel;
    [SerializeField] private TMP_Dropdown resolution;
    [SerializeField] private TMP_Text screenModeValue, frameLimitValue, applyLabel, status;

    private DisplayPreferences.Options before;
    private DisplayPreferences.Options draft;
    private Vector2Int[] resolutions;
    private bool previewing;
    private float expiresAt;

    private void Awake()
    {
        screenMode.onClick.AddListener(() =>
        {
            draft.Mode = draft.Mode == FullScreenMode.Windowed ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            Refresh();
        });
        resolution.onValueChanged.AddListener(index =>
        {
            if (previewing || index < 0 || index >= resolutions.Length) return;
            var next = resolutions[index];
            draft.Width = next.x;
            draft.Height = next.y;
            Refresh();
        });
        frameLimit.onClick.AddListener(() =>
        {
            int current = Array.IndexOf(FrameRates, draft.FrameRate);
            draft.FrameRate = FrameRates[(current + 1) % FrameRates.Length];
            Refresh();
        });
        apply.onClick.AddListener(ApplyOrConfirm);
        cancel.onClick.AddListener(RestorePrevious);
    }

    private void OnEnable()
    {
        before = draft = DisplayPreferences.Current();
        resolutions = Screen.resolutions.Select(mode => new Vector2Int(mode.width, mode.height))
            .Append(new Vector2Int(draft.Width, draft.Height)).Distinct()
            .OrderBy(size => size.x).ThenBy(size => size.y).ToArray();
        resolution.ClearOptions();
        resolution.AddOptions(resolutions.Select(size => $"{size.x} × {size.y}").ToList());
        status.text = "";
        Refresh();
    }

    private void OnDisable()
    {
        if (previewing) RestorePrevious();
    }

    private void Update()
    {
        if (!previewing) return;
        float remaining = expiresAt - Time.unscaledTime;
        if (remaining <= 0)
        {
            RestorePrevious();
            return;
        }
        status.text = $"화면을 유지할까요? {Mathf.CeilToInt(remaining)}초 후 이전 설정으로 돌아갑니다.";
    }

    private void ApplyOrConfirm()
    {
        if (!previewing)
        {
            DisplayPreferences.Apply(draft);
            if (!draft.SameDisplay(before))
            {
                previewing = true;
                expiresAt = Time.unscaledTime + PreviewSeconds;
                Update();
                Refresh();
                return;
            }
        }

        before = draft;
        previewing = false;
        DisplayPreferences.Save(draft);
        status.text = "그래픽 설정을 저장했습니다.";
        Refresh();
    }

    private void RestorePrevious()
    {
        previewing = false;
        draft = before;
        DisplayPreferences.Apply(before, forceDisplay: true);
        status.text = "이전 그래픽 설정으로 돌아갔습니다.";
        Refresh();
    }

    private void Refresh()
    {
        screenModeValue.text = draft.Mode == FullScreenMode.Windowed ? "창 모드" : "전체 화면";
        resolution.SetValueWithoutNotify(Array.IndexOf(resolutions, new Vector2Int(draft.Width, draft.Height)));
        frameLimitValue.text = draft.FrameRate switch
        {
            DisplayPreferences.ProjectDefaultFrameRate => "프로젝트 기본값",
            -1 => "제한 없음",
            _ => $"{draft.FrameRate} FPS"
        };
        screenMode.interactable = !previewing;
        resolution.interactable = !previewing && resolutions.Length > 1;
        frameLimit.interactable = !previewing;
        apply.interactable = previewing || !draft.SameDisplay(before) || draft.FrameRate != before.FrameRate;
        applyLabel.text = previewing ? "화면 설정 유지" : "적용";
        cancel.gameObject.SetActive(previewing);
    }
}
