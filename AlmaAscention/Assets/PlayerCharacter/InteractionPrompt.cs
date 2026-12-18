using UnityEngine;

[DisallowMultipleComponent]
public sealed class InteractionPrompt : MonoBehaviour
{
    [SerializeField] private Vector2 offset = new Vector2(.56f, 1.17f);
    private GameObject prompt;

    private void OnDisable() => SetVisible(false);

    public void SetVisible(bool visible)
    {
        visible &= isActiveAndEnabled;
        if (visible && prompt == null) prompt = CreatePrompt();
        if (prompt != null && prompt.activeSelf != visible) prompt.SetActive(visible);
    }

    private GameObject CreatePrompt()
    {
        var root = new GameObject("Interact [F]", typeof(RectTransform), typeof(Canvas));
        var rect = (RectTransform)root.transform;
        rect.SetParent(transform, false);
        // Fixed relative to the feet so walking frames and sprite flips don't move the key.
        rect.localPosition = offset;
        rect.localScale = Vector3.one * .006f;
        rect.sizeDelta = new Vector2(64, 64);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 20;

        var background = root.AddComponent<UnityEngine.UI.Image>();
        background.color = new Color32(23, 26, 39, 245);
        background.raycastTarget = false;
        var border = root.AddComponent<UnityEngine.UI.Outline>();
        border.effectColor = new Color32(255, 224, 155, 255);
        border.effectDistance = new Vector2(3, -3);

        var label = new GameObject("Key", typeof(RectTransform)).AddComponent<UnityEngine.UI.Text>();
        label.rectTransform.SetParent(rect, false);
        label.rectTransform.sizeDelta = rect.sizeDelta;
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = 48;
        label.fontStyle = FontStyle.Bold;
        label.alignment = TextAnchor.MiddleCenter;
        label.raycastTarget = false;
        label.text = "F";
        return root;
    }
}
