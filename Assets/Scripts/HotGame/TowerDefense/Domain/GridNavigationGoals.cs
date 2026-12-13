using System;
using System.Collections.Generic;

namespace Game.HotUpdate.TowerDefense.Domain
{
    internal sealed class GridNavigationGoals
    {
        private readonly bool[] ends;
        private readonly int minX = int.MaxValue;
        private readonly int minY = int.MaxValue;
        private readonly int maxX = int.MinValue;
        private readonly int maxY = int.MinValue;

        internal int[] Indices { get; }

        internal GridNavigationGoals(GridNavigationMap map, IReadOnlyList<(int X, int Y)> cells)
        {
            if (cells == null)
            {
                throw new ArgumentNullException(nameof(cells));
            }

            ends = new bool[map.Count];
            var indices = new List<int>(cells.Count);
            foreach (var cell in cells)
            {
                int index = map.WalkableIndex(cell);
                if (index < 0 || ends[index])
                {
                    continue;
                }

                ends[index] = true;
                indices.Add(index);
                minX = Math.Min(minX, cell.X);
                minY = Math.Min(minY, cell.Y);
                maxX = Math.Max(maxX, cell.X);
                maxY = Math.Max(maxY, cell.Y);
            }

            Indices = indices.ToArray();
        }

        internal bool Contains(int index) => ends[index];

        // Distance to the bounding rectangle is a lower bound on the distance to every goal.
        internal int Estimate((int X, int Y) cell)
        {
            return Math.Max(0, Math.Max(minX - cell.X, cell.X - maxX)) + Math.Max(0, Math.Max(minY - cell.Y, cell.Y - maxY));
        }
    }
}
