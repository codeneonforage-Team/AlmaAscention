using System;
using System.Collections.Generic;
using System.Linq;

// Owns the generated map, current route choices, and visited path for one stage.
public sealed class RouteMapState
{
    private readonly List<RouteMapNode> nodes = new List<RouteMapNode>();
    private readonly List<RouteNode> choices = new List<RouteNode>();
    private readonly List<int> visitedNodeIds = new List<int>();

    public int MinNodesPerStep { get; }
    public int MaxNodesPerStep { get; }
    public int CurrentNodeId { get; private set; } = -1;
    public IReadOnlyList<RouteMapNode> Nodes => nodes;
    public IReadOnlyList<RouteNode> Choices => choices;
    public IReadOnlyList<int> VisitedNodeIds => visitedNodeIds;

    public RouteMapState(int minNodesPerStep, int maxNodesPerStep)
    {
        if (minNodesPerStep < 1 || maxNodesPerStep < minNodesPerStep || maxNodesPerStep > 5)
        {
            throw new ArgumentOutOfRangeException(nameof(maxNodesPerStep), "지도 노드 수는 1~5 범위에서 MIN ≤ MAX여야 합니다.");
        }

        MinNodesPerStep = minNodesPerStep;
        MaxNodesPerStep = maxNodesPerStep;
    }

    public void Generate(Random random, bool forceThreeNodes = false)
    {
        nodes.Clear();
        nodes.AddRange(RouteMapGenerator.Generate(random, MinNodesPerStep, MaxNodesPerStep, forceThreeNodes));
        choices.Clear();
        visitedNodeIds.Clear();
        CurrentNodeId = -1;
    }

    public void SetCurrentStep(int step)
    {
        choices.Clear();
        foreach (RouteMapNode node in nodes)
        {
            if (node.Step == step)
            {
                choices.Add(node.Encounter);
            }
        }
    }

    public RouteMapNode FindNode(int id)
    {
        foreach (RouteMapNode node in nodes)
        {
            if (node.Encounter.Id == id)
            {
                return node;
            }
        }

        throw new InvalidOperationException("지도에 없는 노드입니다.");
    }

    public bool CanChooseNode(int id)
    {
        bool isCurrentStep = false;
        foreach (RouteNode choice in choices)
        {
            if (choice.Id == id)
            {
                isCurrentStep = true;
                break;
            }
        }

        return isCurrentStep && (CurrentNodeId < 0 || Array.IndexOf(FindNode(CurrentNodeId).NextIds, id) >= 0);
    }

    public RouteNode Visit(int id)
    {
        RouteNode node = FindNode(id).Encounter;
        CurrentNodeId = id;
        visitedNodeIds.Add(id);
        return node;
    }

    public void CaptureTo(AscentCheckpoint checkpoint, bool inNode)
    {
        checkpoint.minNodesPerStep = MinNodesPerStep;
        checkpoint.maxNodesPerStep = MaxNodesPerStep;
        checkpoint.mapNodes = nodes.Select(node => new AscentCheckpoint.MapNode(node)).ToArray();
        checkpoint.currentMapNodeId = CurrentNodeId;
        checkpoint.selectedNodeId = inNode ? CurrentNodeId : -1;
        checkpoint.visitedNodeIds = visitedNodeIds.ToArray();
        checkpoint.choices = choices.Select(node => new AscentCheckpoint.Choice { type = node.Type, variant = node.Variant }).ToArray();
        checkpoint.selectedChoice = inNode ? choices.FindIndex(node => node.Id == CurrentNodeId) : -1;
    }

    public int RestoreFrom(AscentCheckpoint checkpoint, Random random)
    {
        if (checkpoint.version == 1)
        {
            // 이전 저장에는 지도 전체가 없으므로 현재 층 선택지를 보존해 경로를 재구성한다.
            Generate(random, forceThreeNodes: true);
            for (int lane = 0; lane < checkpoint.choices.Length; lane++)
            {
                int id = (checkpoint.step - 1) * 3 + lane;
                RouteMapNode generated = FindNode(id);
                nodes[id] = new RouteMapNode(new RouteNode(checkpoint.choices[lane].type, checkpoint.choices[lane].variant, id), checkpoint.step, lane, generated.NextIds);
            }
            for (int previousStep = 1; previousStep < checkpoint.step; previousStep++)
            {
                int previousNodeId = (previousStep - 1) * 3 + 1;
                if (visitedNodeIds.Count > 0)
                {
                    RouteMapGenerator.ConnectMapNodes(nodes, visitedNodeIds[visitedNodeIds.Count - 1], previousNodeId);
                }
                visitedNodeIds.Add(previousNodeId);
            }
            if (visitedNodeIds.Count > 0)
            {
                CurrentNodeId = visitedNodeIds[visitedNodeIds.Count - 1];
                for (int lane = 0; lane < checkpoint.choices.Length; lane++)
                {
                    RouteMapGenerator.ConnectMapNodes(nodes, CurrentNodeId, (checkpoint.step - 1) * 3 + lane);
                }
            }
            int selectedId = checkpoint.selectedChoice >= 0 ? (checkpoint.step - 1) * 3 + checkpoint.selectedChoice : -1;
            if (selectedId >= 0)
            {
                Visit(selectedId);
            }
            return selectedId;
        }

        nodes.Clear();
        foreach (AscentCheckpoint.MapNode node in checkpoint.mapNodes)
        {
            nodes.Add(node.ToMapNode());
        }
        visitedNodeIds.Clear();
        visitedNodeIds.AddRange(checkpoint.visitedNodeIds);
        CurrentNodeId = checkpoint.currentMapNodeId;
        return checkpoint.selectedNodeId;
    }

    public static bool IsValidCheckpoint(AscentCheckpoint checkpoint)
    {
        if (checkpoint.version == 1)
        {
            if (checkpoint.choices.Length != 3)
            {
                return false;
            }
            var variants = new HashSet<int>();
            foreach (AscentCheckpoint.Choice choice in checkpoint.choices)
            {
                if (choice.variant < 0 || choice.variant >= checkpoint.choices.Length || !variants.Add(choice.variant) || !Enum.IsDefined(typeof(RouteNodeType), choice.type) || (choice.type == RouteNodeType.Boss) != (checkpoint.step == AscentRun.StepsPerStage))
                {
                    return false;
                }
            }
            return true;
        }

        if (checkpoint.minNodesPerStep < 1 || checkpoint.maxNodesPerStep < checkpoint.minNodesPerStep || checkpoint.maxNodesPerStep > 5 || checkpoint.mapNodes == null || checkpoint.visitedNodeIds == null || checkpoint.choices.Length < checkpoint.minNodesPerStep || checkpoint.choices.Length > checkpoint.maxNodesPerStep)
        {
            return false;
        }
        var nodes = new Dictionary<int, AscentCheckpoint.MapNode>();
        var rowCounts = new int[AscentRun.StepsPerStage + 1];
        foreach (AscentCheckpoint.MapNode node in checkpoint.mapNodes)
        {
            if (node.step < 1 || node.step > AscentRun.StepsPerStage || node.lane < 0 || node.lane >= checkpoint.maxNodesPerStep || node.id != (node.step - 1) * checkpoint.maxNodesPerStep + node.lane || node.variant < 0 || node.variant > 2 || !Enum.IsDefined(typeof(RouteNodeType), node.type) || (node.type == RouteNodeType.Boss) != (node.step == AscentRun.StepsPerStage) || node.nextIds == null || !nodes.TryAdd(node.id, node))
            {
                return false;
            }
            rowCounts[node.step]++;
        }
        for (int row = 1; row <= AscentRun.StepsPerStage; row++)
        {
            if (rowCounts[row] < checkpoint.minNodesPerStep || rowCounts[row] > checkpoint.maxNodesPerStep)
            {
                return false;
            }
        }
        foreach (AscentCheckpoint.MapNode node in checkpoint.mapNodes)
        {
            if ((node.step == AscentRun.StepsPerStage) != (node.nextIds.Length == 0))
            {
                return false;
            }
            var uniqueNext = new HashSet<int>();
            foreach (int nextId in node.nextIds)
            {
                if (!uniqueNext.Add(nextId) || !nodes.TryGetValue(nextId, out AscentCheckpoint.MapNode next) || next.step != node.step + 1)
                {
                    return false;
                }
            }
        }
        var currentChoices = checkpoint.mapNodes.Where(node => node.step == checkpoint.step).OrderBy(node => node.lane).ToArray();
        if (checkpoint.choices.Length != currentChoices.Length)
        {
            return false;
        }
        for (int i = 0; i < checkpoint.choices.Length; i++)
        {
            if (checkpoint.choices[i].type != currentChoices[i].type || checkpoint.choices[i].variant != currentChoices[i].variant)
            {
                return false;
            }
        }
        if ((checkpoint.selectedNodeId < 0) != (checkpoint.selectedChoice < 0) || (checkpoint.selectedNodeId >= 0 && (checkpoint.selectedChoice >= currentChoices.Length || currentChoices[checkpoint.selectedChoice].id != checkpoint.selectedNodeId)))
        {
            return false;
        }
        if (checkpoint.visitedNodeIds.Length != checkpoint.step - 1 + (checkpoint.selectedNodeId >= 0 ? 1 : 0))
        {
            return false;
        }
        if ((checkpoint.visitedNodeIds.Length == 0 ? -1 : checkpoint.visitedNodeIds[checkpoint.visitedNodeIds.Length - 1]) != checkpoint.currentMapNodeId)
        {
            return false;
        }
        for (int i = 0; i < checkpoint.visitedNodeIds.Length; i++)
        {
            if (!nodes.TryGetValue(checkpoint.visitedNodeIds[i], out AscentCheckpoint.MapNode visited) || visited.step != i + 1 || (i > 0 && Array.IndexOf(nodes[checkpoint.visitedNodeIds[i - 1]].nextIds, checkpoint.visitedNodeIds[i]) < 0))
            {
                return false;
            }
        }
        return true;
    }
}
