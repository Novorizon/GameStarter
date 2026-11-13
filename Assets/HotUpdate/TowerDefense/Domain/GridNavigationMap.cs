using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Game.HotUpdate.TowerDefense.Domain
{
    public sealed class GridNavigationMap
    {
        private readonly int[] costs;
        private Position2[] movementPoints;
        private int[][] roadPeers;

        public int Width { get; }
        public int Height { get; }
        public int CellSize { get; }
        public Position2 Origin { get; }
        public Position2 TargetCenter { get; }
        public int TargetRadius { get; }
        public IReadOnlyList<(int X, int Y)> TargetBoundary { get; }
        internal int Count => costs.Length;

        public GridNavigationMap(int width, int height, int cellSize, Position2 origin, Func<int, int, bool> isWalkable)
            : this(width, height, cellSize, origin,
                isWalkable == null ? throw new ArgumentNullException(nameof(isWalkable)) : (x, y) => isWalkable(x, y) ? 1 : 0, default, 0)
        {
        }

        private GridNavigationMap(int width, int height, int cellSize, Position2 origin, Func<int, int, int> getCost, Position2 targetCenter, int targetRadius)
        {
            if (width <= 0 || height <= 0 || cellSize <= 0)
            {
                throw new ArgumentException("Grid dimensions and cell size must be positive.");
            }

            Width = width;
            Height = height;
            CellSize = cellSize;
            Origin = origin;
            TargetCenter = targetCenter;
            TargetRadius = targetRadius;
            costs = new int[checked(width * height)];
            var boundary = new List<(int X, int Y)>();
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int cost = getCost(x, y);
                    if (cost == 0 || IntersectsTarget((x, y)))
                    {
                        continue;
                    }

                    costs[y * width + x] = cost;
                    if (TargetRadius > 0 && (IntersectsTarget((x - 1, y)) || IntersectsTarget((x + 1, y))
                        || IntersectsTarget((x, y - 1)) || IntersectsTarget((x, y + 1))))
                    {
                        boundary.Add((x, y));
                    }
                }
            }

            TargetBoundary = boundary.AsReadOnly();
        }

        public static GridNavigationMap Parse(string source, int grassCost = 3)
        {
            if (grassCost < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(grassCost));
            }

            using var reader = new StringReader(source);
            string line;
            do
            {
                line = reader.ReadLine();
            }
            while (line != null && (line.Length == 0 || line.StartsWith(";", StringComparison.Ordinal)));

            if (line != "NAVGRID 1")
            {
                throw new FormatException("Expected NAVGRID 1.");
            }

            var size = ReadSetting(reader, "size", 2);
            int cellSize = ReadSetting(reader, "cell", 1)[0];
            var origin = ReadSetting(reader, "origin", 2);
            var target = ReadSetting(reader, "target", 3);
            if (size[0] <= 0 || size[1] <= 0 || cellSize <= 0 || target[2] < 0 || reader.ReadLine() != "rows north-to-south")
            {
                throw new FormatException("Invalid grid dimensions or row order.");
            }

            var rows = new string[size[1]];
            for (int y = rows.Length - 1; y >= 0; y--)
            {
                rows[y] = reader.ReadLine();
                if (rows[y] == null || rows[y].Length != size[0])
                {
                    throw new FormatException("Grid row does not match the declared width.");
                }
            }

            while ((line = reader.ReadLine()) != null)
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    throw new FormatException("Unexpected data after the grid rows.");
                }
            }

            int ReadCost(int x, int y) => rows[y][x] switch
            {
                '.' or 'S' => 1,
                'g' or '+' or 'a' => grassCost,
                '#' or '~' or '^' or '*' or 'B' => 0,
                char symbol => throw new FormatException($"Unknown grid terrain '{symbol}' at ({x}, {y}).")
            };
            var targetCenter = new Position2(target[0], target[1]);
            return new GridNavigationMap(size[0], size[1], cellSize, new Position2(origin[0], origin[1]), ReadCost, targetCenter, target[2]);
        }

        public bool IsWalkable((int X, int Y) cell) => WalkableIndex(cell) >= 0;

        internal GridNavigationMap WithBlockedCells(IReadOnlyCollection<(int X, int Y)> blocked)
        {
            var closed = new HashSet<(int X, int Y)>(blocked);
            var updated = new GridNavigationMap(Width, Height, CellSize, Origin,
                (x, y) => closed.Contains((x, y)) ? 0 : costs[y * Width + x], TargetCenter, TargetRadius);
            updated.movementPoints = movementPoints;
            updated.roadPeers = roadPeers;
            return updated;
        }

        internal GridNavigationMap ForFootprint(int footprint)
        {
            if (footprint < 1 || footprint > Math.Min(Width, Height))
            {
                throw new ArgumentOutOfRangeException(nameof(footprint));
            }

            if (footprint == 1)
            {
                return this;
            }

            int Cost(int left, int bottom)
            {
                if (left > Width - footprint || bottom > Height - footprint)
                {
                    return 0;
                }

                int cost = 0;
                for (int y = 0; y < footprint; y++)
                {
                    for (int x = 0; x < footprint; x++)
                    {
                        int covered = costs[(bottom + y) * Width + left + x];
                        if (covered == 0)
                        {
                            return 0;
                        }

                        cost = Math.Max(cost, covered);
                    }
                }

                return cost;
            }

            return new GridNavigationMap(Width, Height, CellSize, Origin, Cost, default, 0);
        }

        internal GridNavigationMap WithRoadCenterline(IReadOnlyList<Position2> line)
        {
            var layout = (GridNavigationMap)MemberwiseClone();
            layout.movementPoints = new Position2[Count];
            layout.roadPeers = new int[Count][];
            var groups = new Dictionary<Position2, List<int>>();
            for (int index = 0; index < Count; index++)
            {
                var center = GetCellCenter(GetCell(index));
                layout.movementPoints[index] = center;
                if (costs[index] != 1)
                {
                    continue;
                }

                long best = long.MaxValue;
                for (int leg = 1; leg < line.Count; leg++)
                {
                    var from = line[leg - 1];
                    var to = line[leg];
                    if (from.X != to.X && from.Y != to.Y)
                    {
                        throw new ArgumentException("The road centerline requires horizontal or vertical segments.", nameof(line));
                    }

                    int x = Math.Clamp(center.X, Math.Min(from.X, to.X), Math.Max(from.X, to.X));
                    int y = Math.Clamp(center.Y, Math.Min(from.Y, to.Y), Math.Max(from.Y, to.Y));
                    long dx = (long)x - center.X;
                    long dy = (long)y - center.Y;
                    if (2 * Math.Abs(dx) > CellSize || 2 * Math.Abs(dy) > CellSize || dx * dx + dy * dy >= best)
                    {
                        continue;
                    }

                    best = dx * dx + dy * dy;
                    layout.movementPoints[index] = new Position2(x, y);
                }

                var point = layout.movementPoints[index];
                if (!groups.TryGetValue(point, out var cells))
                {
                    cells = new List<int>();
                    groups.Add(point, cells);
                }

                cells.Add(index);
            }

            foreach (var group in groups.Values)
            {
                if (group.Count > 1)
                {
                    var peers = group.ToArray();
                    foreach (int index in peers)
                    {
                        layout.roadPeers[index] = peers;
                    }
                }
            }

            return layout;
        }

        internal Position2 GetMovementPoint((int X, int Y) cell, int footprint)
        {
            if (footprint == 1 && movementPoints != null)
            {
                return movementPoints[cell.Y * Width + cell.X];
            }

            var center = GetCellCenter(cell);
            int shift = (footprint - 1) * CellSize / 2;
            return new Position2(center.X + shift, center.Y + shift);
        }

        internal bool HasOccupiedRoadPeer<T>(int index, T[] occupied, T owner) where T : class
        {
            var peers = roadPeers?[index];
            if (peers != null)
            {
                foreach (int peer in peers)
                {
                    if (occupied[peer] != null && occupied[peer] != owner)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Returns the cost of entering a cell, or zero when it is blocked.</summary>
        public int GetTraversalCost((int X, int Y) cell) => Contains(cell) ? costs[cell.Y * Width + cell.X] : 0;

        public bool IntersectsTarget((int X, int Y) cell)
        {
            if (TargetRadius == 0 || !Contains(cell))
            {
                return false;
            }

            long left = Origin.X + (long)cell.X * CellSize;
            long bottom = Origin.Y + (long)cell.Y * CellSize;
            long dx = Math.Max(0, Math.Max(left - TargetCenter.X, TargetCenter.X - (left + CellSize)));
            long dy = Math.Max(0, Math.Max(bottom - TargetCenter.Y, TargetCenter.Y - (bottom + CellSize)));
            return dx < TargetRadius && dy < TargetRadius && dx * dx + dy * dy < (long)TargetRadius * TargetRadius;
        }

        public bool TryGetCell(Position2 position, out (int X, int Y) cell)
        {
            long offsetX = (long)position.X - Origin.X;
            long offsetY = (long)position.Y - Origin.Y;
            if (offsetX < 0 || offsetY < 0 || offsetX / CellSize >= Width || offsetY / CellSize >= Height)
            {
                cell = default;
                return false;
            }

            cell = ((int)(offsetX / CellSize), (int)(offsetY / CellSize));
            return true;
        }

        public Position2 GetCellCenter((int X, int Y) cell)
        {
            if (!Contains(cell))
            {
                throw new ArgumentOutOfRangeException(nameof(cell));
            }

            return new Position2(
                checked((int)(Origin.X + (long)cell.X * CellSize + CellSize / 2)),
                checked((int)(Origin.Y + (long)cell.Y * CellSize + CellSize / 2)));
        }

        internal int WalkableIndex((int X, int Y) cell)
        {
            if (!Contains(cell))
            {
                return -1;
            }

            int index = cell.Y * Width + cell.X;
            return costs[index] > 0 ? index : -1;
        }

        internal (int X, int Y) GetCell(int index) => (index % Width, index / Width);
        internal int GetTraversalCost(int index) => costs[index];

        internal int GetNeighbors(int index, Span<int> neighbors)
        {
            int x = index % Width;
            int count = 0;
            if (x > 0 && costs[index - 1] > 0)
            {
                neighbors[count++] = index - 1;
            }

            if (x < Width - 1 && costs[index + 1] > 0)
            {
                neighbors[count++] = index + 1;
            }

            if (index >= Width && costs[index - Width] > 0)
            {
                neighbors[count++] = index - Width;
            }

            if (index < Count - Width && costs[index + Width] > 0)
            {
                neighbors[count++] = index + Width;
            }

            return count;
        }

        private bool Contains((int X, int Y) cell) => (uint)cell.X < (uint)Width && (uint)cell.Y < (uint)Height;

        private static int[] ReadSetting(StringReader reader, string name, int count)
        {
            var parts = reader.ReadLine()?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts == null || parts.Length != count + 1 || parts[0] != name)
            {
                throw new FormatException($"Invalid grid setting '{name}'.");
            }

            var values = new int[count];
            for (int i = 0; i < count; i++)
            {
                values[i] = int.Parse(parts[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture);
            }

            return values;
        }
    }
}
