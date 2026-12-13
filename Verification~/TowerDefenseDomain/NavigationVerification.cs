using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Game.HotUpdate.TowerDefense.Domain;

internal static class NavigationVerification
{
    private static readonly (int X, int Y) Spawn = (2, 25);
    private static readonly (int X, int Y) Goal = (36, 10);

    internal static void CheckPaths()
    {
        var map = LoadMap(grassCost: 1);
        var aStar = new GridAStar(map);
        var field = new GridFlowField(map, Goal);
        var aStarPath = new List<(int X, int Y)>();
        var fieldPath = new List<(int X, int Y)>();

        Require(map.Width == 44 && map.Height == 30 && map.CellSize == 500, "Map dimensions");
        var spawnCenter = map.GetCellCenter(Spawn);
        Require(spawnCenter.X == -9750 && spawnCenter.Y == 5190 && map.TryGetCell(spawnCenter, out var spawnCell) && spawnCell == Spawn, "Map orientation");
        Require(!map.TryGetCell(new Position2(-11001, -7560), out _), "Outside west boundary");
        Require(map.IsWalkable((1, 1)) && map.IsWalkable((42, 12)) && map.IsWalkable(Goal), "Three types of grass");
        Require(!map.IsWalkable((0, 1)) && !map.IsWalkable((19, 21)) && !map.IsWalkable((7, 25)), "Boundary, water, cliff");
        Require(!map.IsWalkable((2, 28)) && !map.IsWalkable((37, 6)), "Solid trees and rocks, base footprint");

        var acrossGrass = new GridFlowField(map, (1, 22));
        Require(acrossGrass.TryGetPath((1, 25), fieldPath) && fieldPath.Count == 4, "Flow field crosses grass directly");
        Require(aStar.TryGetPath((1, 25), (1, 22), aStarPath) && aStarPath.Count == 4, "A* crosses grass directly");

        // Check the algorithms from every start on the real map against the same walkability rules.
        for (int y = 0; y < map.Height; y++)
        {
            for (int x = 0; x < map.Width; x++)
            {
                var start = (x, y);
                bool found = field.TryGetPath(start, fieldPath);
                Require(aStar.TryGetPath(start, Goal, aStarPath) == found && aStarPath.Count == fieldPath.Count, $"Path length from {start}");
                if (found)
                {
                    CheckPath(map, start, Goal, aStarPath);
                    CheckPath(map, start, Goal, fieldPath);
                    var expectedNext = fieldPath.Count == 1 ? start : fieldPath[1];
                    Require(field.TryGetNextStep(start, out var next) && next == expectedNext, $"Next step from {start}");
                }
                else
                {
                    Require(!field.TryGetNextStep(start, out _), $"No next step from {start}");
                }
            }
        }

        var detour = new GridNavigationMap(5, 3, 1, default, (x, y) => x != 2 || y == 2);
        var detourAStar = new GridAStar(detour);
        var detourField = new GridFlowField(detour, (4, 0));
        Require(detourAStar.TryGetPath((0, 0), (4, 0), aStarPath) && aStarPath.Count == 9, "A* detours around a wall");
        Require(detourField.TryGetPath((0, 0), fieldPath) && fieldPath.Count == 9, "Flow field detours around a wall");
        var divided = new GridNavigationMap(5, 3, 1, default, (x, y) => x != 2);
        var dividedAStar = new GridAStar(divided);
        var dividedField = new GridFlowField(divided, (4, 0));
        Require(!dividedAStar.TryGetPath((0, 0), (4, 0), aStarPath) && aStarPath.Count == 0, "A* reports a disconnected start");
        Require(!dividedField.TryGetPath((0, 0), fieldPath) && fieldPath.Count == 0, "Flow field reports a disconnected start");
        Require(!dividedAStar.TryGetPath((4, 0), (2, 0), aStarPath), "A* rejects a blocked goal");
        Require(!new GridFlowField(divided, (2, 0)).TryGetPath((4, 0), fieldPath), "Flow field rejects a blocked goal");
    }

    internal static void CheckWeightedTarget()
    {
        const string roadDetour = "NAVGRID 1\nsize 7 3\ncell 1\norigin 0 0\ntarget 0 0 0\nrows north-to-south\n.......\nSggggg.\n#######\n";
        var roadMap = GridNavigationMap.Parse(roadDetour);
        var aPath = new List<(int X, int Y)>();
        var fPath = new List<(int X, int Y)>();
        Require(roadMap.GetTraversalCost((1, 1)) == 3 && roadMap.GetTraversalCost((1, 2)) == 1, "Grass costs three times the road");
        Require(new GridAStar(roadMap).TryGetPath((0, 1), (6, 1), aPath) && aPath.Count == 9 && PathCost(roadMap, aPath) == 8, "A* prefers the longer road");
        Require(new GridFlowField(roadMap, (6, 1)).TryGetPath((0, 1), fPath) && fPath.Count == 9 && PathCost(roadMap, fPath) == 8, "Flow prefers the longer road");

        var map = LoadMap();
        Require(map.TargetCenter.X == 8350 && map.TargetCenter.Y == -4560 && map.TargetRadius == 1100, "Authored target circle");
        Require(map.TryGetCell(map.TargetCenter, out var center) && map.IntersectsTarget(center) && !map.IsWalkable(center), "The circle is reserved");
        var boundary = new HashSet<(int X, int Y)>(map.TargetBoundary);
        Require(boundary.Count > 4, "Target can be reached from multiple sides");
        var aStar = new GridAStar(map);
        var flow = GridFlowField.ToAny(map, map.TargetBoundary);
        var reference = ReferenceCosts(map);
        for (int y = 0; y < map.Height; y++)
        {
            for (int x = 0; x < map.Width; x++)
            {
                var start = (x, y);
                bool expected = reference.TryGetValue(start, out long expectedCost);
                Require(aStar.TryGetPathToAny(start, map.TargetBoundary, aPath) == expected, $"A* area reachability from {start}");
                Require(flow.TryGetPath(start, fPath) == expected, $"Flow area reachability from {start}");
                if (expected)
                {
                    Require(boundary.Contains(aPath[^1]) && boundary.Contains(fPath[^1]), $"Paths end at the circle boundary from {start}");
                    Require(PathCost(map, aPath) == expectedCost && PathCost(map, fPath) == expectedCost, $"Lowest weighted cost from {start}");
                    CheckPath(map, start, aPath[^1], aPath);
                    CheckPath(map, start, fPath[^1], fPath);
                }
            }
        }

        foreach (var method in new[] { GridPathfinding.AStar, GridPathfinding.FlowField })
        {
            var crowd = new GridCrowd(map, method);
            int spawned = 0;
            for (int tick = 0; tick < 600; tick++)
            {
                if (spawned < 64 && crowd.TryAdd(spawned, Spawn))
                {
                    spawned++;
                }

                if (crowd.Step() == 0 && !crowd.HasPendingSearch && spawned == 64)
                {
                    break;
                }
            }

            var occupied = new HashSet<(int X, int Y)>();
            int arrived = 0;
            for (int id = 0; id < spawned; id++)
            {
                Require(crowd.TryGetPosition(id, out var cell) && map.IsWalkable(cell) && occupied.Add(cell), "Valid, distinct positions at the target");
                arrived += boundary.Contains(cell) ? 1 : 0;
            }

            Require(spawned == 64 && crowd.Step() == 0 && arrived > 4, $"{method} fills several parts of the circle and settles");
        }
    }

    private static Dictionary<(int X, int Y), long> ReferenceCosts(GridNavigationMap map)
    {
        var costs = new Dictionary<(int X, int Y), long>();
        var queue = new PriorityQueue<(int X, int Y), long>();
        foreach (var goal in map.TargetBoundary)
        {
            costs.Add(goal, 0);
            queue.Enqueue(goal, 0);
        }

        var offsets = new[] { (0, -1), (0, 1), (1, 0), (-1, 0) };
        while (queue.TryDequeue(out var cell, out long cost))
        {
            if (cost != costs[cell])
            {
                continue;
            }

            long nextCost = cost + map.GetTraversalCost(cell);
            foreach (var (dx, dy) in offsets)
            {
                var neighbor = (cell.X + dx, cell.Y + dy);
                if (map.IsWalkable(neighbor) && (!costs.TryGetValue(neighbor, out long known) || known > nextCost))
                {
                    costs[neighbor] = nextCost;
                    queue.Enqueue(neighbor, nextCost);
                }
            }
        }

        return costs;
    }

    private static long PathCost(GridNavigationMap map, List<(int X, int Y)> path)
    {
        long cost = 0;
        for (int i = 1; i < path.Count; i++)
        {
            cost += map.GetTraversalCost(path[i]);
        }

        return cost;
    }

    internal static void Benchmark()
    {
        CheckPaths();
        var map = LoadMap(grassCost: 1);
        var aStar = new GridAStar(map);
        var cachedField = new GridFlowField(map, Goal);
        var reachable = new List<(int X, int Y)>();
        for (int y = 0; y < map.Height; y++)
        {
            for (int x = 0; x < map.Width; x++)
            {
                if ((x, y) != Goal && cachedField.TryGetNextStep((x, y), out _))
                {
                    reachable.Add((x, y));
                }
            }
        }

        var random = new Random(713);
        var starts = new (int X, int Y)[256];
        starts[0] = Spawn;
        for (int i = 1; i < starts.Length; i++)
        {
            starts[i] = reachable[random.Next(reachable.Count)];
        }

        var path = new List<(int X, int Y)>(map.Count);
        Console.WriteLine($"Forest Outpost {map.Width}x{map.Height}, shared goal {Goal}, 7 sample median per batch");
        Console.WriteLine("    NPCs   A* full paths   Flow build + full paths   Cached flow full paths");
        var batches = new[] { ("1 near", new[] { (35, 10) }), ("1 far", starts[..1]), ("32", starts[..32]), ("256", starts) };
        foreach (var (name, batch) in batches)
        {
            int AStarPaths()
            {
                int total = 0;
                foreach (var start in batch)
                {
                    aStar.TryGetPath(start, Goal, path);
                    total += path.Count;
                }

                return total;
            }

            int FlowPaths(GridFlowField field)
            {
                int total = 0;
                foreach (var start in batch)
                {
                    field.TryGetPath(start, path);
                    total += path.Count;
                }

                return total;
            }

            int expectedLength = FlowPaths(cachedField);
            Require(expectedLength >= 2 * batch.Length && AStarPaths() == expectedLength, "Identical total path length in benchmark");
            int iterations = Math.Min(1500, 16000 / batch.Length);
            double aStarTime = Measure(iterations, AStarPaths);
            double flowTime = Measure(iterations, () => FlowPaths(new GridFlowField(map, Goal)));
            double cachedTime = Measure(iterations, () => FlowPaths(cachedField));
            Console.WriteLine($"{name,8} {aStarTime,13:F2} us {flowTime,21:F2} us {cachedTime,20:F2} us");
        }

        double buildTime = Measure(1500, () => new GridFlowField(map, Goal).TryGetNextStep(Spawn, out var next) ? next.X : -1);
        double stepTime = Measure(2000, () =>
        {
            int total = 0;
            foreach (var start in starts)
            {
                cachedField.TryGetNextStep(start, out var next);
                total += next.X;
            }

            return total;
        });
        Console.WriteLine($"Flow build + 1 lookup: {buildTime:F2} us. Cached flow, 256 next-step lookups: {stepTime:F2} us.");
    }

    internal static GridNavigationMap LoadMap(int grassCost = 3)
    {
        return GridNavigationMap.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ForestOutpostGrid.bytes")), grassCost);
    }

    private static void CheckPath(GridNavigationMap map, (int X, int Y) start, (int X, int Y) goal, List<(int X, int Y)> path)
    {
        Require(path[0] == start && path[^1] == goal, $"Endpoints from {start}");
        for (int i = 1; i < path.Count; i++)
        {
            var previous = path[i - 1];
            var current = path[i];
            Require(map.IsWalkable(current) && Math.Abs(current.X - previous.X) + Math.Abs(current.Y - previous.Y) == 1, $"Valid step to {current}");
        }
    }

    private static double Measure(int iterations, Func<int> workload)
    {
        int checksum = 0;
        for (int i = 0; i < 100; i++)
        {
            checksum += workload();
        }

        var samples = new double[7];
        for (int sample = 0; sample < samples.Length; sample++)
        {
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < iterations; i++)
            {
                checksum += workload();
            }

            samples[sample] = Stopwatch.GetElapsedTime(start).TotalMicroseconds / iterations;
        }

        GC.KeepAlive(checksum);
        Array.Sort(samples);
        return samples[samples.Length / 2];
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
