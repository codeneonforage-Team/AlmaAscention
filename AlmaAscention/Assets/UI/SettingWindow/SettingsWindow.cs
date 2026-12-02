using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public sealed class SettingsWindow : MonoBehaviour
{
    [System.Serializable]
    private sealed class Tab
    {
        public Button button;
        public GameObject page;
        public GameObject selectedIndicator;
    }

    [SerializeField] private Button closeButton;
    [SerializeField] private Button saveAndReturnButton;
    [SerializeField] private TMP_Text returnButtonLabel;
    [SerializeField] private string terminalReturnText = "타이틀로 돌아가기";
    [SerializeField] private TMP_Text notice;
    [SerializeField] private Tab[] tabs;
    private string saveAndReturnText;

    public Button CloseButton => closeButton;

    public void Initialize(UnityAction close, UnityAction returnToTitle)
    {
        saveAndReturnText = returnButtonLabel.text;
        closeButton.onClick.AddListener(close);
        saveAndReturnButton.onClick.AddListener(returnToTitle);
        foreach (var tab in tabs)
            tab.button.onClick.AddListener(() => SelectTab(tab));
    }

    public void Show(bool canSaveAndReturn, bool canReturnFromTerminal)
    {
        returnButtonLabel.text = canReturnFromTerminal ? terminalReturnText : saveAndReturnText;
        saveAndReturnButton.gameObject.SetActive(canSaveAndReturn || canReturnFromTerminal);
        notice.gameObject.SetActive(false);
        SelectTab(tabs[0]);
        gameObject.SetActive(true);
    }

    private void SelectTab(Tab selected)
    {
        foreach (var tab in tabs)
        {
            bool active = tab == selected;
            tab.page.SetActive(active);
            tab.selectedIndicator.SetActive(active);
        }
    }

    public void ShowSaveFailure()
    {
        notice.gameObject.SetActive(true);
    }
}
