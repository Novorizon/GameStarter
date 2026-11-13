using System;
using System.Collections.Generic;
using System.IO;
using Game.HotUpdate.TowerDefense.Domain;

internal static class CrowdVerification
{
    internal static void Run(bool showResults)
    {
        var forest = GridNavigationMap.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ForestOutpostGrid.bytes")), grassCost: 1);
        var open = new GridNavigationMap(49, 49, 1, default, (_, _) => true);
        var corridor = new GridNavigationMap(12, 3, 1, default, (_, y) => y == 1);
        foreach (var method in new[] { GridPathfinding.AStar, GridPathfinding.FlowField })
        {
            var clearing = new Scenario(open, (24, 24), method);
            Require(!clearing.Crowd.TryAdd(-1, clearing.Goal), "The target cell is occupied");
            var singleEntrance = new[] { (2, 24) };
            clearing.SpawnAndSettle(singleEntrance, 4);
            Require(clearing.CountAtDistance(1) == 4, "Four units form the inner ring");
            int secondWaveTicks = clearing.SpawnAndSettle(singleEntrance, 8);
            if (showResults)
            {
                Console.WriteLine($"{method}: open field, one entrance, second wave settled in {secondWaveTicks} ticks.");
                clearing.PrintNearGoal();
            }

            Require(clearing.CountAtDistance(1) == 4 && clearing.CountAtDistance(2) == 8, "Eight later units complete the outer ring");

            int frontUnit = clearing.UnitAtDistance(1);
            clearing.Remove(frontUnit);
            int refillTicks = clearing.SpawnAndSettle(singleEntrance, 0);
            Require(clearing.CountAtDistance(1) == 4 && clearing.CountAtDistance(2) == 7, "An outer unit fills a vacated inner cell");

            var forestScenario = new Scenario(forest, (36, 10), method);
            var forestEntrance = new[] { (2, 25) };
            int forestTicks = forestScenario.SpawnAndSettle(forestEntrance, 4);
            Require(forestScenario.CountAtDistance(1) == 4, "The first forest wave fills the inner ring");
            forestTicks += forestScenario.SpawnAndSettle(forestEntrance, 8);
            int forestOuter = forestScenario.CountAtDistance(2);
            Require(forestOuter == 8, $"{method}: expected 8 outer-ring units on Forest Outpost, found {forestOuter}");
            forestScenario.Remove(forestScenario.UnitAtDistance(1));
            forestScenario.SpawnAndSettle(forestEntrance, 0);
            Require(forestScenario.CountAtDistance(1) == 4, "The forest crowd fills a vacated inner cell");

            var narrowScenario = new Scenario(corridor, (11, 1), method);
            int corridorTicks = narrowScenario.SpawnAndSettle(new[] { (0, 1) }, 5);
            for (int distance = 1; distance <= 5; distance++)
            {
                Require(narrowScenario.CountAtDistance(distance) == 1, "The narrow passage forms a single queue");
            }

            var corridorEntrance = new[] { (0, 1) };
            narrowScenario.SpawnAndSettle(corridorEntrance, 6);
            Require(!narrowScenario.Crowd.TryAdd(-1, corridorEntrance[0]), "A full corridor blocks new arrivals");
            narrowScenario.Remove(narrowScenario.UnitAtDistance(1));
            Require(narrowScenario.SpawnAndSettle(corridorEntrance, 0) == 2, "The entire queue advances when the front opens");
            narrowScenario.SpawnAndSettle(corridorEntrance, 1);

            var large = new Scenario(open, (24, 24), method);
            var entrances = new[] { (2, 6), (2, 12), (2, 18), (2, 24), (2, 30), (2, 36), (2, 42) };
            int largeTicks = large.SpawnAndSettle(entrances, 256);
            Require(large.CountAtDistance(1) == 4 && large.CountAtDistance(2) == 8, "The larger crowd fills the inner rings");
            Require(large.MaxDistance() <= 12, "The larger crowd stays compact on open ground");

            int forestLargeTicks = forestScenario.SpawnAndSettle(forestEntrance, 245);
            Require(forestScenario.CountAtDistance(1) == 4 && forestScenario.CountAtDistance(2) == 8, "The larger forest crowd keeps both inner rings full");
            Require(forestScenario.ConsecutiveReversals == 0, "Forest units do not reverse direction in consecutive ticks");
            if (showResults)
            {
                Console.WriteLine($"  Gap refilled in {refillTicks - 1} ticks. Forest Outpost: two full rings in {forestTicks} ticks.");
                Console.WriteLine($"  One-cell corridor: 5 units queued in {corridorTicks} ticks.");
                Console.WriteLine($"  Large crowd: 256 units settled in {largeTicks} ticks; {large.MaxDistance()} cells to the farthest unit.");
                Console.WriteLine($"  Forest Outpost: 256 units settled after {forestLargeTicks} additional ticks, without consecutive reversals.");
            }
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private sealed class Scenario
    {
        private readonly GridNavigationMap map;
        private readonly Dictionary<int, (int X, int Y)> positions = new Dictionary<int, (int X, int Y)>();
        private readonly Dictionary<int, (int X, int Y)> lastStepOrigins = new Dictionary<int, (int X, int Y)>();
        private readonly List<int> ids = new List<int>();
        private readonly HashSet<(int X, int Y)> occupied = new HashSet<(int X, int Y)>();
        private int nextId;

        internal GridCrowd Crowd { get; }
        internal (int X, int Y) Goal { get; }
        internal int ConsecutiveReversals { get; private set; }

        internal Scenario(GridNavigationMap map, (int X, int Y) goal, GridPathfinding method)
        {
            this.map = map;
            Goal = goal;
            Crowd = new GridCrowd(map, goal, method);
        }

        internal int SpawnAndSettle((int X, int Y)[] entrances, int count)
        {
            for (int tick = 1; tick <= 512; tick++)
            {
                foreach (var entrance in entrances)
                {
                    if (count > 0 && Crowd.TryAdd(nextId, entrance))
                    {
                        positions.Add(nextId, entrance);
                        ids.Add(nextId++);
                        count--;
                    }
                }

                if (CheckedStep() == 0 && !Crowd.HasPendingSearch)
                {
                    Require(count == 0, "The entrance became blocked before all units could spawn");
                    Require(Crowd.Step() == 0, "A settled crowd stays still");
                    return tick;
                }
            }

            throw new InvalidOperationException("The crowd did not settle within 512 ticks.");
        }

        internal int CountAtDistance(int distance)
        {
            int count = 0;
            foreach (var cell in positions.Values)
            {
                if (Distance(cell, Goal) == distance)
                {
                    count++;
                }
            }

            return count;
        }

        internal int UnitAtDistance(int distance)
        {
            foreach (int id in ids)
            {
                if (Distance(positions[id], Goal) == distance)
                {
                    return id;
                }
            }

            throw new InvalidOperationException("No unit at the requested distance.");
        }

        internal void Remove(int id)
        {
            Require(Crowd.TryRemove(id), "Remove unit");
            positions.Remove(id);
            lastStepOrigins.Remove(id);
            ids.Remove(id);
        }

        internal int MaxDistance()
        {
            int farthest = 0;
            foreach (var cell in positions.Values)
            {
                farthest = Math.Max(farthest, Distance(cell, Goal));
            }

            return farthest;
        }

        internal void PrintNearGoal()
        {
            for (int y = Goal.Y + 2; y >= Goal.Y - 2; y--)
            {
                for (int x = Goal.X - 2; x <= Goal.X + 2; x++)
                {
                    var cell = (x, y);
                    char symbol = cell == Goal ? 'T' : '.';
                    if (cell != Goal && occupied.Contains(cell))
                    {
                        symbol = Distance(cell, Goal) == 1 ? '1' : '2';
                    }

                    Console.Write(symbol);
                }

                Console.WriteLine();
            }
        }

        private int CheckedStep()
        {
            int moved = Crowd.Step();
            int observedMoves = 0;
            occupied.Clear();
            occupied.Add(Goal);
            foreach (int id in ids)
            {
                Require(Crowd.TryGetPosition(id, out var cell), "Unit remains registered");
                Require(map.IsWalkable(cell) && occupied.Add(cell), "Units never overlap or enter blocked cells");
                int delta = Distance(positions[id], cell);
                Require(delta <= 1, "A unit moves at most one cell per tick");
                if (delta == 0)
                {
                    lastStepOrigins.Remove(id);
                }
                else
                {
                    if (lastStepOrigins.TryGetValue(id, out var previous) && cell == previous)
                    {
                        ConsecutiveReversals++;
                    }

                    lastStepOrigins[id] = positions[id];
                }

                observedMoves += delta;
                positions[id] = cell;
            }

            Require(moved == observedMoves, "The movement count matches position changes");
            return moved;
        }

        private static int Distance((int X, int Y) first, (int X, int Y) second) => Math.Abs(first.X - second.X) + Math.Abs(first.Y - second.Y);
    }
}
