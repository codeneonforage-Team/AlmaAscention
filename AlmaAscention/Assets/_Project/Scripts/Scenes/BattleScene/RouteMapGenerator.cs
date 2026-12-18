using System;
using System.Collections.Generic;

// Builds one stage's nodes and connections. Run progress and visited nodes belong to AscentRun.
public static class RouteMapGenerator
{
    public static List<RouteMapNode> Generate(Random random, int minNodesPerStep, int maxNodesPerStep, bool forceThreeNodes = false)
    {
        List<RouteMapNode> mapNodes = new List<RouteMapNode>();
        for (int step = 1; step <= AscentRun.StepsPerStage; step++)
        {
            int offset = random.Next(3);
            int stride = random.Next(2) + 1;
            int count = forceThreeNodes ? 3 : random.Next(minNodesPerStep, maxNodesPerStep + 1);
            List<int> lanes = new List<int>();
            for (int lane = 0; lane < maxNodesPerStep; lane++)
            {
                lanes.Add(lane);
            }
            while (lanes.Count > count)
            {
                lanes.RemoveAt(random.Next(lanes.Count));
            }
            lanes.Sort();

            foreach (int lane in lanes)
            {
                int id = (step - 1) * maxNodesPerStep + lane;
                RouteNodeType type = RouteNodeType.Boss;
                if (step < AscentRun.StepsPerStage)
                {
                    int battlePercent = 80 - (step - 1) * 7;
                    int roll = random.Next(200);
                    type = roll < 2 * battlePercent ? RouteNodeType.Battle : roll < 100 + battlePercent ? RouteNodeType.Rest : RouteNodeType.Shop;
                }

                mapNodes.Add(new RouteMapNode(new RouteNode(type, (offset + lane * stride) % 3, id), step, lane, Array.Empty<int>()));
            }
        }

        for (int step = 1; step < AscentRun.StepsPerStage; step++)
        {
            List<RouteMapNode> currentRow = GetMapRow(mapNodes, step);
            List<RouteMapNode> nextRow = GetMapRow(mapNodes, step + 1);
            foreach (RouteMapNode current in currentRow)
            {
                RouteMapNode nearest = FindNearestNode(nextRow, current.Lane);
                ConnectMapNodes(mapNodes, current.Encounter.Id, nearest.Encounter.Id);
                foreach (RouteMapNode next in nextRow)
                {
                    if (next.Encounter.Id != nearest.Encounter.Id && Math.Abs(next.Lane - current.Lane) == 1 && random.Next(2) == 0)
                    {
                        ConnectMapNodes(mapNodes, current.Encounter.Id, next.Encounter.Id);
                    }
                }
            }

            foreach (RouteMapNode next in nextRow)
            {
                bool hasIncoming = false;
                foreach (RouteMapNode current in currentRow)
                {
                    if (Array.IndexOf(FindMapNode(mapNodes, current.Encounter.Id).NextIds, next.Encounter.Id) >= 0)
                    {
                        hasIncoming = true;
                        break;
                    }
                }
                if (!hasIncoming)
                {
                    RouteMapNode nearest = FindNearestNode(currentRow, next.Lane);
                    ConnectMapNodes(mapNodes, nearest.Encounter.Id, next.Encounter.Id);
                }
            }
        }

        return mapNodes;
    }

    private static List<RouteMapNode> GetMapRow(List<RouteMapNode> mapNodes, int step)
    {
        List<RouteMapNode> row = new List<RouteMapNode>();
        foreach (RouteMapNode node in mapNodes)
        {
            if (node.Step == step)
            {
                row.Add(node);
            }
        }

        return row;
    }

    private static RouteMapNode FindNearestNode(List<RouteMapNode> row, int lane)
    {
        RouteMapNode nearest = row[0];
        foreach (RouteMapNode node in row)
        {
            if (Math.Abs(node.Lane - lane) < Math.Abs(nearest.Lane - lane))
            {
                nearest = node;
            }
        }

        return nearest;
    }

    private static RouteMapNode FindMapNode(List<RouteMapNode> mapNodes, int id)
    {
        foreach (RouteMapNode node in mapNodes)
        {
            if (node.Encounter.Id == id)
            {
                return node;
            }
        }

        throw new InvalidOperationException("지도에 없는 노드입니다.");
    }

    internal static void ConnectMapNodes(List<RouteMapNode> mapNodes, int fromId, int toId)
    {
        RouteMapNode from = FindMapNode(mapNodes, fromId);
        if (Array.IndexOf(from.NextIds, toId) >= 0)
        {
            return;
        }

        int[] nextIds = new int[from.NextIds.Length + 1];
        Array.Copy(from.NextIds, nextIds, from.NextIds.Length);
        nextIds[nextIds.Length - 1] = toId;
        for (int i = 0; i < mapNodes.Count; i++)
        {
            if (mapNodes[i].Encounter.Id == fromId)
            {
                mapNodes[i] = new RouteMapNode(from.Encounter, from.Step, from.Lane, nextIds);
                return;
            }
        }
    }
}
