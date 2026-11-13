using System;
using System.Linq;
using Game.HotUpdate.TowerDefense.Domain;

internal static class NavigationModuleVerification
{
    private static readonly (int X, int Y)[] Near = { (6, 1) };
    private static readonly (int X, int Y)[] Both = { (6, 1), (6, 5) };

    internal static void Run()
    {
        RoadCenter();
        foreach (var algorithm in new[] { GridPathfinding.AStar, GridPathfinding.FlowField })
        {
            Follow(algorithm);
            Bridges(algorithm);
            OppositeTraffic(algorithm);
            Footprints(algorithm);
        }
    }

    private static void RoadCenter()
    {
        var map = NavigationVerification.LoadMap().WithRoadCenterline(new[] { new Position2(-6000, -560), new Position2(2500, -560) });
        var first = map.GetMovementPoint((18, 13), 1);
        var second = map.GetMovementPoint((18, 14), 1);
        Require(first.Y == -560 && first.Equals(second), "Road rows share the authored midpoint");
        var crowd = new GridCrowd(map, GridPathfinding.AStar);
        Require(crowd.TryAdd(1, (18, 13)) && !crowd.TryAdd(2, (18, 14)), "A centered lane cannot be occupied twice");
    }

    private static void Follow(GridPathfinding algorithm)
    {
        const string rows = "#############\nS..........B#\n#############\n";
        var map = GridNavigationMap.Parse("NAVGRID 1\nsize 13 3\ncell 500\norigin 0 0\ntarget 5750 750 200\nrows north-to-south\n" + rows);
        var config = Configuration(map, (0, 1), algorithm);
        config.Enemies = new[]
        {
            config.Enemies[0],
            new EnemyDefinition { Id = 2, Health = 100, SpeedPerTick = 120, BaseDamage = 1 }
        };
        config.Waves[0].Groups = new[] { Group(1), Group(2) };
        var game = Start(config);
        int consecutive = 0;
        int longest = 0;
        int previous = 0;
        for (int tick = 0; tick < 150; tick++)
        {
            game.Step();
            if (game.Enemies.Count != 2)
            {
                continue;
            }

            int lead = game.Enemies[0].Position.X;
            int rear = game.Enemies[1].Position.X;
            Require(lead - rear >= GridMotion.FollowingGap(map.CellSize), "Units respect their minimum following gap");
            int advance = rear - previous;
            if (previous > 0 && advance > 0 && advance <= 65)
            {
                longest = Math.Max(longest, ++consecutive);
            }
            else
            {
                consecutive = 0;
            }

            previous = rear;
        }

        Require(longest >= 8, $"{algorithm}: fast unit follows slowly over several consecutive ticks ({longest})");
    }

    private static void Bridges(GridPathfinding algorithm)
    {
        const string rows = "#############\n......S......\n......~......\n......~....B.\n......~......\nS............\n#############\n";
        var map = GridNavigationMap.Parse("NAVGRID 1\nsize 13 7\ncell 500\norigin 0 0\ntarget 5750 1750 200\nrows north-to-south\n" + rows);
        var config = Configuration(map, (2, 1), algorithm);
        var game = Start(config);
        WaitForCell(game, map, (5, 1));
        Require(game.SetNavigationBlockedCells(Near), "Close the nearer bridge");
        bool usedFar = false;
        for (int tick = 0; tick < 650 && !game.Enemies[0].AttackingBase; tick++)
        {
            game.Step();
            map.TryGetCell(game.Enemies[0].Position, out var cell);
            Require(cell != (6, 1), "Shore unit does not enter a closed bridge");
            usedFar |= cell == (6, 5);
        }

        Require(usedFar && game.Enemies[0].AttackingBase && game.TerrainLosses == 0 && game.NavigationVersion == 1, "Surviving unit uses the farther bridge");

        game = Start(config);
        WaitForCell(game, map, (6, 1));
        Require(game.SetNavigationBlockedCells(Near), "Close the bridge under a unit");
        game.Step();
        Require(game.TerrainLosses == 1 && game.Enemies.Count == 0, "A unit on the bridge falls and releases occupancy");

        game = Start(config);
        Require(game.SetNavigationBlockedCells(Both), "Close both routes");
        game.Step(30);
        Require(game.Enemies[0].Position.Equals(map.GetCellCenter((2, 1))), "Disconnected units wait safely");
        Require(game.SetNavigationBlockedCells(Near), "Repair the farther bridge");
        for (int tick = 0; tick < 650 && !game.Enemies[0].AttackingBase; tick++)
        {
            game.Step();
        }

        Require(game.Enemies[0].AttackingBase && game.NavigationVersion == 2, "Repair wakes the waiting unit");
    }

    private static void OppositeTraffic(GridPathfinding algorithm)
    {
        var map = new GridNavigationMap(15, 5, 1, default, (x, y) => x < 4 || x > 10 || y == 2);
        var crowd = new GridCrowd(map, (0, 0), algorithm);
        Require(crowd.TryAdd(1, (3, 2), (12, 3)) && crowd.TryAdd(2, (11, 2), (2, 3)), "Opposing units enter the shared crowd");
        for (int tick = 0; tick < 100; tick++)
        {
            crowd.Step();
            if (crowd.AtGoal(1) && crowd.AtGoal(2))
            {
                return;
            }
        }

        Require(false, $"{algorithm}: traffic from both ends clears the one-cell passage");
    }

    private static void Footprints(GridPathfinding algorithm)
    {
        var map = new GridNavigationMap(12, 6, 1, default, (x, y) => x != 5 || y is 1 or 4 or 5);
        var crowd = new GridCrowd(map, (0, 0), algorithm);
        Require(crowd.TryAdd(1, (2, 1), (9, 1)), "Small unit can use the narrow opening");
        Require(crowd.TryAdd(2, (2, 3), (9, 3), footprint: 2), "Large unit fits the starting room");
        Require(!crowd.TryAdd(3, (3, 4), (9, 4)), "A footprint reserves all of its cells");
        bool largeUsedWide = false;
        bool smallUsedNarrow = false;
        for (int tick = 0; tick < 100; tick++)
        {
            crowd.Step();
            crowd.TryGetPosition(1, out var small);
            crowd.TryGetPosition(2, out var large);
            smallUsedNarrow |= small == (5, 1);
            largeUsedWide |= large == (5, 4);
            if (crowd.AtGoal(1) && crowd.AtGoal(2))
            {
                break;
            }
        }

        Require(smallUsedNarrow && largeUsedWide && crowd.AtGoal(1) && crowd.AtGoal(2), "Clearance sends large units to the wider opening");
    }

    private static FightConfiguration Configuration(GridNavigationMap map, (int X, int Y) start, GridPathfinding algorithm)
    {
        return new FightConfiguration
        {
            NavigationMap = map, NavigationAlgorithm = algorithm, BaseHealth = 10000,
            Objective = new BattleObjective(BattleObjectiveType.DefendBase, "Target", 30),
            Routes = new[] { new RouteDefinition { Id = 1, Points = new[] { map.GetCellCenter(start), map.TargetCenter } } },
            Enemies = new[] { new EnemyDefinition { Id = 1, Health = 100, SpeedPerTick = 50, BaseDamage = 1 } },
            Waves = new[] { new WaveDefinition { Id = 1, Groups = new[] { Group(1) } } },
            Cards = new[]
            {
                new CardDefinition { Id = 1, Name = "Gold", Effect = CardEffect.Gold, Value = 1 },
                new CardDefinition { Id = 2, Name = "Damage", Effect = CardEffect.DamagePercent, Value = 1 },
                new CardDefinition { Id = 3, Name = "Speed", Effect = CardEffect.AttackSpeedPercent, Value = 1 }
            }
        };
    }

    private static SpawnGroup Group(int id) => new SpawnGroup { EnemyId = id, RouteId = 1, Count = 1, IntervalTicks = 1 };

    private static FightSession Start(FightConfiguration config)
    {
        var game = new FightSession(config);
        Require(game.StartNextWave(), "Start movement scenario");
        return game;
    }

    private static void WaitForCell(FightSession game, GridNavigationMap map, (int X, int Y) target)
    {
        for (int tick = 0; tick < 250; tick++)
        {
            game.Step();
            if (game.Enemies.Any(enemy => map.TryGetCell(enemy.Position, out var cell) && cell == target))
            {
                return;
            }
        }

        Require(false, $"Unit reaches {target}");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
