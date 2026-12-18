using System;
using CNF.Data;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using Button = UnityEngine.UI.Button;
using Image = UnityEngine.UI.Image;
using Mask = UnityEngine.UI.Mask;
using ScrollRect = UnityEngine.UI.ScrollRect;

// Renders the current stage map and forwards node selection to the route flow.
public sealed class RouteMapUI : MonoBehaviour
{
    [SerializeField] private Button nodePrefab;
    [SerializeField] private Image connectionPrefab;
    [SerializeField] private Sprite battleIcon;
    [SerializeField] private Sprite restIcon;
    [SerializeField] private Sprite shopIcon;
    [SerializeField] private Sprite bossIcon;
    [SerializeField] private Color unvisitedLineColor = new Color(0.55f, 0.58f, 0.67f, 0.7f);
    [SerializeField] private Color visitedLineColor = new Color(0.45f, 0.9f, 0.65f);
    private Vector2 nodeSize = new Vector2(132f, 60f);
    private float lineThickness = 3f;
    private AscentRun run;
    private Action<int, MonsterDataSO> onNodeSelected;
    private ScrollRect mapScroll;
    private RectTransform mapContent;
    private TMP_Text descriptionText;

    public void Hide()
    {
        if (mapScroll != null)
        {
            mapScroll.gameObject.SetActive(false);
        }
    }

    public void Show(AscentRun ascent, Button nodeTemplate, Action<int, MonsterDataSO> onNodeSelected)
    {
        run = ascent;
        this.onNodeSelected = onNodeSelected;
        Button template = nodePrefab != null ? nodePrefab : nodeTemplate;
        if (nodePrefab != null)
        {
            nodeSize = ((RectTransform)nodePrefab.transform).sizeDelta;
        }
        if (connectionPrefab != null)
        {
            lineThickness = ((RectTransform)connectionPrefab.transform).sizeDelta.y;
        }
        if (mapScroll == null)
        {
            GameObject scrollObject = new GameObject("RouteMap", typeof(RectTransform), typeof(ScrollRect));
            scrollObject.transform.SetParent(transform, false);
            RectTransform scrollRect = (RectTransform)scrollObject.transform;
            scrollRect.anchorMin = new Vector2(0.08f, 0.13f);
            scrollRect.anchorMax = new Vector2(0.92f, 0.79f);
            scrollRect.offsetMin = Vector2.zero;
            scrollRect.offsetMax = Vector2.zero;
            mapScroll = scrollObject.GetComponent<ScrollRect>();
            mapScroll.horizontal = true;
            mapScroll.vertical = true;
            mapScroll.scrollSensitivity = 24f;

            GameObject viewportObject = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            viewportObject.transform.SetParent(scrollObject.transform, false);
            RectTransform viewport = (RectTransform)viewportObject.transform;
            viewport.anchorMin = new Vector2(0f, 0.24f);
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = Vector2.zero;
            viewport.offsetMax = Vector2.zero;
            viewportObject.GetComponent<Image>().color = new Color(0.06f, 0.07f, 0.12f, 0.9f);
            viewportObject.GetComponent<Mask>().showMaskGraphic = true;
            mapScroll.viewport = viewport;

            GameObject contentObject = new GameObject("Nodes", typeof(RectTransform));
            contentObject.transform.SetParent(viewport, false);
            mapContent = (RectTransform)contentObject.transform;
            mapContent.anchorMin = new Vector2(0.5f, 1f);
            mapContent.anchorMax = new Vector2(0.5f, 1f);
            mapContent.pivot = new Vector2(0.5f, 1f);
            mapContent.anchoredPosition = Vector2.zero;
            mapScroll.content = mapContent;

            GameObject descriptionPanel = new GameObject("NodeDescription", typeof(RectTransform), typeof(Image));
            descriptionPanel.transform.SetParent(scrollObject.transform, false);
            RectTransform descriptionRect = (RectTransform)descriptionPanel.transform;
            descriptionRect.anchorMin = Vector2.zero;
            descriptionRect.anchorMax = new Vector2(1f, 0.24f);
            descriptionRect.offsetMin = Vector2.zero;
            descriptionRect.offsetMax = Vector2.zero;
            Image descriptionBackground = descriptionPanel.GetComponent<Image>();
            descriptionBackground.color = new Color(0.06f, 0.07f, 0.12f, 0.9f);
            descriptionBackground.raycastTarget = false;

            GameObject descriptionObject = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            descriptionObject.transform.SetParent(descriptionPanel.transform, false);
            RectTransform textRect = (RectTransform)descriptionObject.transform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(12f, 4f);
            textRect.offsetMax = new Vector2(-12f, -4f);
            descriptionText = descriptionObject.GetComponent<TMP_Text>();
            TMP_Text templateText = template.GetComponentInChildren<TMP_Text>();
            descriptionText.font = templateText.font;
            descriptionText.fontSize = 16f;
            descriptionText.enableAutoSizing = true;
            descriptionText.fontSizeMin = 11f;
            descriptionText.fontSizeMax = 16f;
            descriptionText.alignment = TextAlignmentOptions.Center;
            descriptionText.color = Color.white;
            descriptionText.raycastTarget = false;
        }

        mapScroll.gameObject.SetActive(true);
        for (int i = mapContent.childCount - 1; i >= 0; i--)
        {
            GameObject previous = mapContent.GetChild(i).gameObject;
            previous.SetActive(false);
            Destroy(previous);
        }

        const float rowSpacing = 92f;
        float viewportWidth = mapScroll.viewport.rect.width;
        float laneSpacing = run.MaxNodesPerStep <= 1 ? 0f : Mathf.Min(160f, Mathf.Max(90f, (viewportWidth - 150f) / (run.MaxNodesPerStep - 1)));
        float nodeWidth = run.MaxNodesPerStep <= 1 ? nodeSize.x : Mathf.Min(nodeSize.x, laneSpacing - 12f);
        float requiredWidth = (run.MaxNodesPerStep - 1) * laneSpacing + nodeWidth + 24f;
        mapContent.sizeDelta = new Vector2(Mathf.Max(viewportWidth, requiredWidth), AscentRun.StepsPerStage * rowSpacing + 24f);
        bool hasDefaultDescription = false;
        foreach (RouteMapNode node in run.MapNodes)
        {
            foreach (int nextId in node.NextIds)
            {
                RouteMapNode next = FindMapNode(nextId);
                Vector2 start = MapPosition(node.Step, node.Lane, rowSpacing, laneSpacing);
                Vector2 end = MapPosition(next.Step, next.Lane, rowSpacing, laneSpacing);
                DrawConnection(start, end, IsVisited(node.Encounter.Id) && IsVisited(nextId));
            }
        }

        foreach (RouteMapNode node in run.MapNodes)
        {
            Button button = Instantiate(template, mapContent);
            button.gameObject.name = "Node_" + node.Encounter.Id;
            button.gameObject.SetActive(true);
            button.transform.SetAsLastSibling();
            RectTransform rect = (RectTransform)button.transform;
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(nodeWidth, nodeSize.y);
            rect.anchoredPosition = MapPosition(node.Step, node.Lane, rowSpacing, laneSpacing);
            TMP_Text caption = button.GetComponentInChildren<TMP_Text>();
            bool available = run.CanChooseNode(node.Encounter.Id);
            bool visited = IsVisited(node.Encounter.Id);
            Sprite sprite = IconFor(node.Encounter.Type);
            Image nodeImage = button.targetGraphic as Image;
            bool showIcon = sprite != null && nodeImage != null;
            if (showIcon)
            {
                nodeImage.sprite = sprite;
                nodeImage.color = Color.white;
                nodeImage.preserveAspect = true;
            }
            if (caption != null)
            {
                caption.gameObject.SetActive(!showIcon);
                caption.text = $"{(visited ? "●" : available ? "▶" : "○")} {node.Step}층 · {NodeName(node.Encounter.Type)}";
                caption.enableAutoSizing = true;
                caption.fontSizeMin = 12f;
                caption.fontSizeMax = 18f;
            }
            button.onClick.RemoveAllListeners();
            bool isBattle = node.Encounter.Type == RouteNodeType.Battle || node.Encounter.Type == RouteNodeType.Boss;
            MonsterDataSO monster = RouteEncounter.Resolve(node.Encounter, run.Stage);
            button.interactable = available && (!isBattle || monster != null);
            string description = Describe(node.Encounter, monster);
            EventTrigger trigger = button.GetComponent<EventTrigger>();
            if (trigger == null)
            {
                trigger = button.gameObject.AddComponent<EventTrigger>();
            }
            trigger.triggers.Clear();
            EventTrigger.Entry hover = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            hover.callback.AddListener(_ => descriptionText.text = description);
            trigger.triggers.Add(hover);
            EventTrigger.Entry select = new EventTrigger.Entry { eventID = EventTriggerType.Select };
            select.callback.AddListener(_ => descriptionText.text = description);
            trigger.triggers.Add(select);
            if (available && !hasDefaultDescription)
            {
                descriptionText.text = description;
                hasDefaultDescription = true;
            }
            if (button.interactable)
            {
                int nodeId = node.Encounter.Id;
                button.onClick.AddListener(() => onNodeSelected?.Invoke(nodeId, monster));
            }
        }

        if (!hasDefaultDescription)
        {
            descriptionText.text = string.Empty;
        }

        mapScroll.horizontalNormalizedPosition = 0.5f;
        mapScroll.verticalNormalizedPosition = (run.Step - 1f) / (AscentRun.StepsPerStage - 1f);
    }

    private RouteMapNode FindMapNode(int id)
    {
        foreach (RouteMapNode node in run.MapNodes)
        {
            if (node.Encounter.Id == id)
            {
                return node;
            }
        }

        throw new InvalidOperationException("지도 연결 대상이 없습니다.");
    }

    private bool IsVisited(int id)
    {
        foreach (int visitedId in run.VisitedNodeIds)
        {
            if (visitedId == id)
            {
                return true;
            }
        }

        return false;
    }

    private void DrawConnection(Vector2 start, Vector2 end, bool visited)
    {
        float trim = nodeSize.y * 0.5f + 2f;
        start.y += trim;
        end.y -= trim;
        Vector2 delta = end - start;
        Image image;
        if (connectionPrefab != null)
        {
            image = Instantiate(connectionPrefab, mapContent);
            image.gameObject.SetActive(true);
        }
        else
        {
            GameObject lineObject = new GameObject("Connection", typeof(RectTransform), typeof(Image));
            lineObject.transform.SetParent(mapContent, false);
            image = lineObject.GetComponent<Image>();
        }

        RectTransform line = (RectTransform)image.transform;
        line.anchorMin = new Vector2(0.5f, 1f);
        line.anchorMax = new Vector2(0.5f, 1f);
        line.pivot = new Vector2(0.5f, 0.5f);
        line.sizeDelta = new Vector2(delta.magnitude, lineThickness);
        line.anchoredPosition = (start + end) * 0.5f;
        line.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
        image.color = visited ? visitedLineColor : unvisitedLineColor;
        image.raycastTarget = false;
    }

    private Sprite IconFor(RouteNodeType type)
    {
        switch (type)
        {
            case RouteNodeType.Battle: return battleIcon;
            case RouteNodeType.Rest: return restIcon;
            case RouteNodeType.Shop: return shopIcon;
            case RouteNodeType.Boss: return bossIcon;
            default: return null;
        }
    }

    private Vector2 MapPosition(int step, int lane, float rowSpacing, float laneSpacing)
    {
        return new Vector2((lane - (run.MaxNodesPerStep - 1f) * 0.5f) * laneSpacing, -56f - (AscentRun.StepsPerStage - step) * rowSpacing);
    }

    private static string NodeName(RouteNodeType type)
    {
        switch (type)
        {
            case RouteNodeType.Rest: return "휴식";
            case RouteNodeType.Shop: return "상점";
            case RouteNodeType.Boss: return "보스";
            default: return "전투";
        }
    }

    private static string Describe(RouteNode node, MonsterDataSO monster)
    {
        switch (node.Type)
        {
            case RouteNodeType.Rest:
                return $"휴식 구역\n체력 +{node.RestHealing}" + (node.RestGold > 0 ? $" · 골드 +{node.RestGold}" : "") + " 또는 카드 강화";
            case RouteNodeType.Shop:
                return $"상점\n랜덤 카드 진열 · {AscentRun.CardPrice} 골드~";
            default:
                string type = node.Type == RouteNodeType.Boss ? "보스 전투" : "일반 전투";
                if (monster == null)
                {
                    return $"{type}\n몬스터 데이터 없음";
                }
                return $"{type}\n{RouteEncounter.Preview(monster)}\n승리 보상 {node.VictoryGold} 골드";
        }
    }

}
