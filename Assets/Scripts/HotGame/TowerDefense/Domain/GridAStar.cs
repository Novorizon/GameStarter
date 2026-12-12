using System;
using System.Collections.Generic;

namespace Game.HotUpdate.TowerDefense.Domain
{
    /// <summary>A* with reusable search buffers. Use a separate instance for concurrent searches.</summary>
    public sealed class GridAStar
    {
        private readonly GridNavigationMap map;
        private readonly int[] visited;
        private readonly long[] distance;
        private readonly int[] parent;
        private readonly GridSearchQueue open = new GridSearchQueue();
        private int search;

        public GridAStar(GridNavigationMap map)
        {
            this.map = map ?? throw new ArgumentNullException(nameof(map));
            visited = new int[map.Count];
            distance = new long[map.Count];
            parent = new int[map.Count];
        }

        /// <summary>Writes the lowest-cost path through the goal, or leaves the list empty when unreachable.</summary>
        public bool TryGetPath((int X, int Y) start, (int X, int Y) goal, List<(int X, int Y)> path)
        {
            return Search(start, map.WalkableIndex(goal), null, path);
        }

        public bool TryGetPathToAny((int X, int Y) start, IReadOnlyList<(int X, int Y)> goals, List<(int X, int Y)> path)
        {
            return TryGetPathToAny(start, new GridNavigationGoals(map, goals), path);
        }

        internal bool TryGetPathToAny((int X, int Y) start, GridNavigationGoals goals, List<(int X, int Y)> path)
        {
            return Search(start, -1, goals, path);
        }

        private bool Search((int X, int Y) start, int goalIndex, GridNavigationGoals goals, List<(int X, int Y)> path)
        {
            path.Clear();
            int startIndex = map.WalkableIndex(start);
            if (startIndex < 0 || (goalIndex < 0 && (goals == null || goals.Indices.Length == 0)))
            {
                return false;
            }

            var goal = goalIndex >= 0 ? map.GetCell(goalIndex) : default;
            if (search == int.MaxValue)
            {
                Array.Clear(visited, 0, visited.Length);
                search = 0;
            }

            search++;
            open.Clear();
            visited[startIndex] = search;
            distance[startIndex] = 0;
            open.Push(startIndex, 0, Estimate(start, goal, goals));
            Span<int> neighbors = stackalloc int[4];
            while (open.Count != 0)
            {
                var current = open.Pop();
                if (current.Cost != distance[current.Index])
                {
                    continue;
                }

                if (current.Index == goalIndex || (goals != null && goals.Contains(current.Index)))
                {
                    for (int cell = current.Index; cell != startIndex; cell = parent[cell])
                    {
                        path.Add(map.GetCell(cell));
                    }

                    path.Add(start);
                    path.Reverse();
                    return true;
                }

                int count = map.GetNeighbors(current.Index, neighbors);
                for (int i = 0; i < count; i++)
                {
                    int next = neighbors[i];
                    long cost = current.Cost + map.GetTraversalCost(next);
                    if (visited[next] == search && distance[next] <= cost)
                    {
                        continue;
                    }

                    visited[next] = search;
                    distance[next] = cost;
                    parent[next] = current.Index;
                    open.Push(next, cost, Estimate(map.GetCell(next), goal, goals));
                }
            }

            return false;
        }

        private static int Estimate((int X, int Y) cell, (int X, int Y) goal, GridNavigationGoals goals)
        {
            return goals == null ? Math.Abs(cell.X - goal.X) + Math.Abs(cell.Y - goal.Y) : goals.Estimate(cell);
        }
    }
}
