using TMPro;
using UnityEngine;

public sealed class DialogueUI : MonoBehaviour
{
    [SerializeField] private GameObject panel;
    [SerializeField] private UnityEngine.UI.Image portrait;
    [SerializeField] private TMP_Text speakerName;
    [SerializeField] private TMP_Text body;
    [SerializeField] private TMP_Text hint;
    [SerializeField, Min(1)] private float charactersPerSecond = 32;
    private int count;
    private float revealed;
    private bool last;

    public void Show(DialogueLine line, bool final)
    {
        panel.SetActive(true);
        var speaker = line.speaker;
        speakerName.text = speaker != null ? speaker.speakerName : "";
        speakerName.color = speaker != null ? speaker.nameColor : Color.white;
        portrait.sprite = speaker != null ? speaker.portrait : null;
        portrait.transform.parent.gameObject.SetActive(portrait.sprite != null);
        body.text = line.text;
        body.maxVisibleCharacters = int.MaxValue;
        body.ForceMeshUpdate();
        count = body.textInfo.characterCount;
        last = final;
        revealed = 0;
        body.maxVisibleCharacters = 0;
        hint.text = count > 0 ? " " : NextHint;
    }

    private string NextHint => last ? "종료" : "다음";

    private void Update()
    {
        if (!panel.activeSelf || SettingManager.IsOpen || revealed >= count) return;
        revealed += Time.deltaTime * charactersPerSecond;
        body.maxVisibleCharacters = Mathf.Min(count, (int)revealed);
        if (revealed >= count) hint.text = NextHint;
    }

    public bool CompleteTyping()
    {
        if (revealed >= count) return false;
        revealed = count;
        body.maxVisibleCharacters = count;
        hint.text = NextHint;
        return true;
    }

    public void Hide() => panel.SetActive(false);
}
