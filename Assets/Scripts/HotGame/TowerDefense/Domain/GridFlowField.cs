using System;
using System.Collections.Generic;

namespace Game.HotUpdate.TowerDefense.Domain
{
    /// <summary>Read-only lowest-cost next steps toward one or more goals on the same grid.</summary>
    public sealed class GridFlowField
    {
        private readonly GridNavigationMap map;
        private readonly int[] nextSteps;

        public GridFlowField(GridNavigationMap map, (int X, int Y) goal)
            : this(map, new[] { goal })
        {
        }

        public static GridFlowField ToAny(GridNavigationMap map, IReadOnlyList<(int X, int Y)> goals)
        {
            return new GridFlowField(map, goals);
        }

        private GridFlowField(GridNavigationMap map, IReadOnlyList<(int X, int Y)> goals)
        {
            this.map = map ?? throw new ArgumentNullException(nameof(map));
            var goalIndices = new GridNavigationGoals(map, goals).Indices;
            if (goalIndices.Length == 0)
            {
                nextSteps = Array.Empty<int>();
                return;
            }

            // Store the successor index plus one so untouched cells are unreachable.
            nextSteps = new int[map.Count];
            var distance = new long[map.Count];
            var pending = new GridSearchQueue(fifoTies: true);
            foreach (int goal in goalIndices)
            {
                nextSteps[goal] = goal + 1;
                pending.Push(goal, 0);
            }

            Span<int> neighbors = stackalloc int[4];
            while (pending.Count != 0)
            {
                var current = pending.Pop();
                if (current.Cost != distance[current.Index])
                {
                    continue;
                }

                // The forward move from a predecessor enters the current cell.
                long cost = current.Cost + map.GetTraversalCost(current.Index);
                int count = map.GetNeighbors(current.Index, neighbors);
                for (int i = 0; i < count; i++)
                {
                    int next = neighbors[i];
                    if (nextSteps[next] != 0 && distance[next] <= cost)
                    {
                        continue;
                    }

                    distance[next] = cost;
                    nextSteps[next] = current.Index + 1;
                    pending.Push(next, cost);
                }
            }
        }

        /// <summary>Returns the next cell, or the current cell when it is a goal.</summary>
        public bool TryGetNextStep((int X, int Y) current, out (int X, int Y) next)
        {
            int index = ReachableIndex(current);
            if (index < 0)
            {
                next = default;
                return false;
            }

            next = map.GetCell(nextSteps[index] - 1);
            return true;
        }

        /// <summary>Writes the path through its goal, or leaves the list empty when unreachable.</summary>
        public bool TryGetPath((int X, int Y) start, List<(int X, int Y)> path)
        {
            path.Clear();
            int index = ReachableIndex(start);
            if (index < 0)
            {
                return false;
            }

            while (true)
            {
                path.Add(map.GetCell(index));
                int next = nextSteps[index] - 1;
                if (next == index)
                {
                    return true;
                }

                index = next;
            }
        }

        private int ReachableIndex((int X, int Y) cell)
        {
            int index = map.WalkableIndex(cell);
            return index >= 0 && nextSteps.Length != 0 && nextSteps[index] != 0 ? index : -1;
        }
    }
}
