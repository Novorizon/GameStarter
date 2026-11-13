using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using Game.HotUpdate.TowerDefense.Domain;

internal static class CrowdMapMatrix
{
    internal const int Population = 64;
    internal const int MaxTicks = 1200;
    private const int DetourLimit = 24;
    private static readonly (int X, int Y)[] Offsets = { (-1, 0), (0, -1), (1, 0), (0, 1) };

    internal static List<MapResult> Run(string output, Action<string> log)
    {
        string maps = Path.Combine(output, "maps");
        Directory.CreateDirectory(maps);
        var results = new List<MapResult>();
        foreach (var fixture in CrowdMapFixture.Create())
        {
            string encoded = fixture.Encode();
            File.WriteAllText(Path.Combine(maps, fixture.FileName), encoded);
            var map = GridNavigationMap.Parse(encoded, grassCost: 1);
            var distances = Distances(fixture);
            var spawnOrder = distances.Keys.Where(cell => distances[cell] >= 8).OrderBy(cell => SpawnOrder(fixture, cell)).ToArray();
            if (spawnOrder.Length < Population * 2)
            {
                throw new InvalidOperationException($"Map {fixture.Number} needs more reachable starting cells.");
            }

            int islands = Enumerable.Range(0, CrowdMapFixture.Height).Sum(y => Enumerable.Range(0, CrowdMapFixture.Width)
                .Count(x => fixture.Walkable(x, y) && !distances.ContainsKey((x, y))));
            var result = new MapResult(fixture.Number, fixture.Name, distances.Count, islands);
            results.Add(result);
            foreach (var method in new[] { GridPathfinding.AStar, GridPathfinding.FlowField })
            {
                int pathErrors = CheckPaths(fixture, map, distances, method);
                var first = new Trial(fixture, map, method, distances, spawnOrder).Run();
                var replay = new Trial(fixture, map, method, distances, spawnOrder).Run();
                first.PathErrors = pathErrors;
                first.Repeatable = first.Trace == replay.Trace && first.Ticks == replay.Ticks && first.Settled == replay.Settled;
                result.Methods.Add(first);
                log($"{fixture.Number:D2} {fixture.Name,-20} {method,-9} {first.Status,-5} ticks={first.Ticks} " +
                    $"path={pathErrors} move={first.InvalidMoves} back-to-back={first.BackToBack} bounce={first.Bounce} " +
                    $"wait={first.MaxResumedWait} missed={first.Missed} beyond={first.BeyondLimit} replay={first.Repeatable}");
            }
        }

        WriteResults(output, results);
        return results;
    }

    private static uint SpawnOrder(CrowdMapFixture fixture, (int X, int Y) cell)
    {
        return CrowdMapFixture.Mix((uint)(cell.Y * CrowdMapFixture.Width + cell.X) + (uint)fixture.Number * 1709u);
    }

    private static Dictionary<(int X, int Y), int> Distances(CrowdMapFixture fixture)
    {
        var queue = new Queue<(int X, int Y)>();
        var found = new Dictionary<(int X, int Y), int>();
        queue.Enqueue(fixture.Goal);
        found.Add(fixture.Goal, 0);
        while (queue.Count != 0)
        {
            var (x, y) = queue.Dequeue();
            foreach (var (dx, dy) in Offsets)
            {
                var next = (x + dx, y + dy);
                if (fixture.Walkable(next.Item1, next.Item2) && !found.ContainsKey(next))
                {
                    found.Add(next, found[(x, y)] + 1);
                    queue.Enqueue(next);
                }
            }
        }

        return found;
    }

    private static int CheckPaths(
        CrowdMapFixture fixture,
        GridNavigationMap map,
        Dictionary<(int X, int Y), int> distances,
        GridPathfinding method)
    {
        var aStar = method == GridPathfinding.AStar ? new GridAStar(map) : null;
        var field = method == GridPathfinding.FlowField ? new GridFlowField(map, fixture.Goal) : null;
        var path = new List<(int X, int Y)>();
        int failures = 0;
        for (int y = 0; y < map.Height; y++)
        {
            for (int x = 0; x < map.Width; x++)
            {
                var start = (x, y);
                bool expected = distances.TryGetValue(start, out int distance);
                bool found = aStar != null ? aStar.TryGetPath(start, fixture.Goal, path) : field.TryGetPath(start, path);
                bool valid = found == expected && map.IsWalkable(start) == fixture.Walkable(x, y);
                valid &= found ? IsShortestPath(fixture, path, start, distance) : path.Count == 0;
                if (field != null)
                {
                    bool hasStep = field.TryGetNextStep(start, out var step);
                    valid &= hasStep == expected && (!found || path.Count > 0 && step == path[Math.Min(1, path.Count - 1)]);
                }

                failures += valid ? 0 : 1;
            }
        }

        return failures;
    }

    private static bool IsShortestPath(CrowdMapFixture fixture, List<(int X, int Y)> path, (int X, int Y) start, int distance)
    {
        if (path.Count != distance + 1 || path[0] != start || path[^1] != fixture.Goal)
        {
            return false;
        }

        for (int i = 1; i < path.Count; i++)
        {
            if (!fixture.Walkable(path[i].X, path[i].Y) || Delta(path[i], path[i - 1]) != 1)
            {
                return false;
            }
        }

        return true;
    }

    private static int Delta((int X, int Y) first, (int X, int Y) second) => Math.Abs(first.X - second.X) + Math.Abs(first.Y - second.Y);

    private static void WriteResults(string output, List<MapResult> results)
    {
        using var report = File.CreateText(Path.Combine(output, "results.csv"));
        report.WriteLine("map,name,method,units,reachable_cells,unreachable_walkable_cells,cells_checked,path_errors,movement_errors,settled,ticks," +
            "consecutive_reversals,max_two_cell_reversals,max_wait_then_resumed,nearer_reachable_after_stop,beyond_24_steps," +
            "final_beyond_24_steps,longest_required_detour,refill_failures,replay_equal,trace");
        foreach (var result in results)
        {
            foreach (var method in result.Methods)
            {
                report.WriteLine($"{result.Number},{result.Name},{method.Method},{method.PeakUnits},{result.Reachable},{result.Disconnected}," +
                    $"{CrowdMapFixture.Width * CrowdMapFixture.Height},{method.PathErrors},{method.InvalidMoves},{method.Settled},{method.Ticks}," +
                    $"{method.BackToBack},{method.Bounce},{method.MaxResumedWait},{method.Missed},{method.BeyondLimit}," +
                    $"{method.FinalBeyondLimit},{method.LongestRequiredDetour},{method.RefillFailures}," +
                    $"{method.Repeatable},{method.Trace:x16}");
            }
        }
    }

    internal sealed class MapResult
    {
        internal readonly int Number;
        internal readonly string Name;
        internal readonly int Reachable;
        internal readonly int Disconnected;
        internal readonly List<MethodResult> Methods = new List<MethodResult>();

        internal MapResult(int number, string name, int reachable, int disconnected)
        {
            Number = number;
            Name = name;
            Reachable = reachable;
            Disconnected = disconnected;
        }
    }

    internal sealed class MethodResult
    {
        internal readonly GridPathfinding Method;
        internal int PeakUnits;
        internal int PathErrors;
        internal int InvalidMoves;
        internal int Ticks;
        internal int BackToBack;
        internal int Bounce;
        internal int MaxResumedWait;
        internal int Missed;
        internal int BeyondLimit;
        internal int FinalBeyondLimit;
        internal int LongestRequiredDetour;
        internal int RefillFailures;
        internal bool Settled;
        internal bool Repeatable;
        internal ulong Trace = 14695981039346656037ul;

        internal bool Correct => PeakUnits == Population && PathErrors == 0 && InvalidMoves == 0 && Settled && Missed == 0 &&
            RefillFailures == 0 && Repeatable;
        internal string Status => !Correct ? "FAIL" : Bounce > 1 || BeyondLimit > 0 ? "WARN" : "PASS";

        internal MethodResult(GridPathfinding method)
        {
            Method = method;
        }
    }

    private sealed class Trial
    {
        private readonly CrowdMapFixture fixture;
        private readonly GridCrowd crowd;
        private readonly Dictionary<(int X, int Y), int> distances;
        private readonly (int X, int Y)[] spawnOrder;
        private readonly MethodResult result;
        private readonly List<Unit> units = new List<Unit>();
        private readonly HashSet<(int X, int Y)> occupied = new HashSet<(int X, int Y)>();
        private readonly HashSet<(int X, int Y)> seen = new HashSet<(int X, int Y)>();
        private readonly Queue<((int X, int Y) Cell, int Steps)> search = new Queue<((int X, int Y), int)>();
        private int nextId;

        internal Trial(
            CrowdMapFixture fixture,
            GridNavigationMap map,
            GridPathfinding method,
            Dictionary<(int X, int Y), int> distances,
            (int X, int Y)[] spawnOrder)
        {
            this.fixture = fixture;
            this.distances = distances;
            this.spawnOrder = spawnOrder;
            crowd = new GridCrowd(map, fixture.Goal, method, DetourLimit);
            result = new MethodResult(method);
        }

        internal MethodResult Run()
        {
            for (int wave = 0; wave < 2; wave++)
            {
                AddUnits(Population / 2);
                if (!Settle())
                {
                    return result;
                }
            }

            var front = units.OrderBy(unit => distances[unit.Cell]).First();
            var gap = front.Cell;
            bool shouldRefill = Offsets.Any(offset => units.Any(unit => unit != front && unit.Cell == (gap.X + offset.X, gap.Y + offset.Y) &&
                distances[unit.Cell] > distances[gap]));
            if (!crowd.TryRemove(front.Id))
            {
                result.InvalidMoves++;
            }

            units.Remove(front);
            if (!Settle())
            {
                return result;
            }

            result.RefillFailures += shouldRefill && !occupied.Contains(gap) ? 1 : 0;
            AddUnits(1);
            result.Settled = Settle();
            return result;
        }

        private void AddUnits(int count)
        {
            foreach (var cell in spawnOrder)
            {
                if (count == 0)
                {
                    break;
                }

                if (crowd.TryAdd(nextId, cell))
                {
                    units.Add(new Unit(nextId++, cell, result.Ticks));
                    count--;
                }
            }

            if (count != 0)
            {
                result.InvalidMoves += count;
            }

            result.PeakUnits = Math.Max(result.PeakUnits, units.Count);
        }

        private bool Settle()
        {
            int phaseStart = result.Ticks;
            for (int step = 0; step < MaxTicks; step++)
            {
                result.Ticks++;
                int moved = crowd.Step();
                int observed = Observe(phaseStart);
                result.InvalidMoves += moved == observed ? 0 : 1;
                if (moved == 0 && !crowd.HasPendingSearch)
                {
                    CheckStoppedUnits();
                    return true;
                }
            }

            return false;
        }

        private int Observe(int phaseStart)
        {
            occupied.Clear();
            occupied.Add(fixture.Goal);
            int moved = 0;
            foreach (var unit in units)
            {
                if (!crowd.TryGetPosition(unit.Id, out var cell) || !distances.ContainsKey(cell) || !occupied.Add(cell))
                {
                    result.InvalidMoves++;
                    continue;
                }

                int delta = Delta(unit.Cell, cell);
                if (delta > 0)
                {
                    moved++;
                    result.InvalidMoves += delta == 1 ? 0 : 1;
                    if (unit.PreviousCell == cell)
                    {
                        unit.Bounces++;
                        result.Bounce = Math.Max(result.Bounce, unit.Bounces);
                        if (unit.LastMoved == result.Ticks - 1)
                        {
                            result.BackToBack++;
                        }
                    }
                    else
                    {
                        unit.Bounces = 0;
                    }

                    int wait = result.Ticks - Math.Max(unit.LastMoved, phaseStart) - 1;
                    result.MaxResumedWait = Math.Max(result.MaxResumedWait, wait);
                    unit.LastMoved = result.Ticks;
                    unit.PreviousCell = unit.Cell;
                    unit.Cell = cell;
                }

                unchecked
                {
                    result.Trace = (result.Trace ^ (uint)(unit.Id * 2048 + cell.Y * CrowdMapFixture.Width + cell.X)) * 1099511628211ul;
                }
            }

            return moved;
        }

        private void CheckStoppedUnits()
        {
            result.FinalBeyondLimit = 0;
            foreach (var unit in units)
            {
                int steps = StepsToCloserCell(unit.Cell);
                if (steps > DetourLimit)
                {
                    result.BeyondLimit++;
                    result.FinalBeyondLimit++;
                    result.LongestRequiredDetour = Math.Max(result.LongestRequiredDetour, steps);
                }
                else if (steps > 0)
                {
                    result.Missed++;
                }
            }
        }

        private int StepsToCloserCell((int X, int Y) start)
        {
            seen.Clear();
            search.Clear();
            search.Enqueue((start, 0));
            int baseline = distances[start];
            while (search.Count != 0)
            {
                var (cell, steps) = search.Dequeue();
                foreach (var (dx, dy) in Offsets)
                {
                    var next = (cell.X + dx, cell.Y + dy);
                    if (occupied.Contains(next) || !distances.TryGetValue(next, out int distance) || !seen.Add(next))
                    {
                        continue;
                    }

                    if (distance < baseline)
                    {
                        return steps + 1;
                    }

                    search.Enqueue((next, steps + 1));
                }
            }

            return 0;
        }

        private sealed class Unit
        {
            internal readonly int Id;
            internal (int X, int Y) Cell;
            internal (int X, int Y) PreviousCell = (-1, -1);
            internal int LastMoved;
            internal int Bounces;

            internal Unit(int id, (int X, int Y) cell, int tick)
            {
                Id = id;
                Cell = cell;
                LastMoved = tick;
            }
        }
    }
}
