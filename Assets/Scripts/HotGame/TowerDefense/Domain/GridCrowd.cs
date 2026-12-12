using System;
using System.Collections.Generic;

namespace Game.HotUpdate.TowerDefense.Domain
{
    public enum GridPathfinding
    {
        AStar,
        FlowField
    }

    /// <summary>Shares grid occupancy between units. Routing costs are cached per destination and footprint.</summary>
    public sealed class GridCrowd
    {
        private const int BacktrackDelay = 3;
        private const int DetourWaitTicks = 8;
        private const int LongSearchesPerStep = 4;
        private GridNavigationMap map;
        private readonly GridPathfinding algorithm;
        private readonly int detourLimit;
        private IReadOnlyList<(int X, int Y)> defaultGoals;
        private RoutePlan defaultPlan;
        private readonly int reservedGoal;
        private readonly Dictionary<int, Unit> units = new Dictionary<int, Unit>();
        private readonly Dictionary<((int X, int Y) Goal, int Footprint), RoutePlan> plans = new Dictionary<((int, int), int), RoutePlan>();
        private readonly Dictionary<int, RoutePlan> areaPlans = new Dictionary<int, RoutePlan>();
        private readonly List<Unit> moveOrder = new List<Unit>();
        private readonly List<Unit> waitingToBacktrack = new List<Unit>();
        private readonly List<Unit> longSearches = new List<Unit>();
        private readonly Unit[] occupied;
        private readonly int[] visited;
        private readonly int[] previous;
        private readonly int[] pending;
        private int search;
        private int longSearchIndex;
        private bool needsStep;
        private bool mixedDestinations;
        private int[][] straightPassages;

        public GridCrowd(GridNavigationMap map, (int X, int Y) goal, GridPathfinding pathfinding, int detourLimit = 24)
            : this(map, pathfinding, new[] { goal }, reserveGoal: true, detourLimit)
        {
        }

        public GridCrowd(GridNavigationMap map, GridPathfinding pathfinding, int detourLimit = 24)
            : this(map, pathfinding, map?.TargetBoundary, reserveGoal: false, detourLimit)
        {
        }

        private GridCrowd(GridNavigationMap map, GridPathfinding algorithm, IReadOnlyList<(int X, int Y)> goals, bool reserveGoal, int detourLimit)
        {
            this.map = map ?? throw new ArgumentNullException(nameof(map));
            if (detourLimit < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(detourLimit));
            }

            this.algorithm = algorithm;
            this.detourLimit = detourLimit;
            defaultGoals = goals;
            defaultPlan = new RoutePlan(map, algorithm, goals);
            if (!defaultPlan.HasGoals)
            {
                throw new ArgumentException("The target requires at least one walkable destination.");
            }

            reservedGoal = reserveGoal ? map.WalkableIndex(goals[0]) : -1;
            occupied = new Unit[map.Count];
            visited = new int[map.Count];
            previous = new int[map.Count];
            pending = new int[map.Count];
        }

        /// <summary>True while the crowd has budgeted searches to finish, even if no unit moved this step.</summary>
        public bool HasPendingSearch => longSearchIndex < longSearches.Count;

        public bool TryAdd(int id, (int X, int Y) cell) => Add(id, cell, defaultPlan, 1, null);

        public bool TryAdd(int id, (int X, int Y) cell, (int X, int Y) goal, int footprint = 1)
        {
            var plan = PlanFor(goal, footprint);
            return plan.HasGoals && Add(id, cell, plan, footprint, goal);
        }

        internal bool TryAdd(int id, (int X, int Y) cell, int footprint)
        {
            var plan = PlanFor(null, footprint);
            return Add(id, cell, plan, footprint, null);
        }

        private RoutePlan PlanFor((int X, int Y)? target, int footprint)
        {
            if (target is { } goal)
            {
                if (!plans.TryGetValue((goal, footprint), out var specific))
                {
                    specific = new RoutePlan(map.ForFootprint(footprint), algorithm, new[] { goal });
                    plans.Add((goal, footprint), specific);
                }

                return specific;
            }

            if (footprint == 1)
            {
                return defaultPlan;
            }

            if (!areaPlans.TryGetValue(footprint, out var plan))
            {
                var anchorMap = map.ForFootprint(footprint);
                var goals = new HashSet<(int X, int Y)>();
                foreach (var boundary in defaultGoals)
                {
                    for (int y = 0; y < footprint; y++)
                    {
                        for (int x = 0; x < footprint; x++)
                        {
                            goals.Add((boundary.X - x, boundary.Y - y));
                        }
                    }
                }

                plan = new RoutePlan(anchorMap, algorithm, new List<(int X, int Y)>(goals));
                areaPlans.Add(footprint, plan);
            }

            return plan;
        }

        private bool Add(int id, (int X, int Y) cell, RoutePlan plan, int footprint, (int X, int Y)? target)
        {
            int index = plan.Map.WalkableIndex(cell);
            if (index < 0 || units.ContainsKey(id))
            {
                return false;
            }

            var unit = new Unit(id, index, plan, footprint, target);
            if (!IsFree(index, unit))
            {
                return false;
            }

            plan.GetDistance(index);
            units.Add(id, unit);
            mixedDestinations |= plan != defaultPlan;
            if (mixedDestinations && straightPassages == null)
            {
                straightPassages = FindStraightPassages();
            }
            Claim(index, unit);
            Wake();
            return true;
        }

        internal void ReplaceTerrain(GridNavigationMap updated)
        {
            if (updated.Width != map.Width || updated.Height != map.Height || updated.CellSize != map.CellSize || !updated.Origin.Equals(map.Origin))
            {
                throw new ArgumentException("Terrain updates must retain the grid coordinates.", nameof(updated));
            }

            map = updated;
            if (mixedDestinations)
            {
                straightPassages = FindStraightPassages();
            }
            if (reservedGoal < 0)
            {
                defaultGoals = updated.TargetBoundary;
            }

            defaultPlan = new RoutePlan(map, algorithm, defaultGoals);
            plans.Clear();
            areaPlans.Clear();
            foreach (var unit in units.Values)
            {
                unit.Plan = PlanFor(unit.Target, unit.Footprint);
                unit.Detour.Clear();
                unit.PreviousCell = -1;
                unit.WaitTicks = 0;
                unit.YieldedExit = -1;
                unit.YieldedPassage = null;
            }

            Wake();
        }

        internal bool CancelMovement(int id)
        {
            return units.TryGetValue(id, out var unit) && CancelMovement(unit);
        }

        private bool CancelMovement(Unit unit)
        {
            if (unit.ReservedOrigin < 0 || unit.OriginReleased)
            {
                return false;
            }

            if (!CancelFollower(unit.ReservedOrigin, unit))
            {
                return false;
            }

            foreach (int peer in map.RoadPeers(unit.ReservedOrigin))
            {
                if (!CancelFollower(peer, unit))
                {
                    return false;
                }
            }

            Release(unit.Cell, unit, unit.ReservedOrigin);
            unit.Cell = unit.ReservedOrigin;
            Claim(unit.Cell, unit);
            unit.ReservedOrigin = -1;
            unit.Detour.Clear();
            Wake();
            return true;
        }

        private bool CancelFollower(int cell, Unit unit)
        {
            var follower = occupied[cell];
            return follower == null || follower == unit || CancelMovement(follower);
        }

        public bool TryRemove(int id)
        {
            if (!units.Remove(id, out var unit))
            {
                return false;
            }

            Release(unit.Cell, unit, preserve: -1);
            if (unit.ReservedOrigin >= 0 && !unit.OriginReleased)
            {
                Release(unit.ReservedOrigin, unit, preserve: -1);
            }

            Wake();
            return true;
        }

        internal void ReleaseMovementOrigin(int id)
        {
            if (units.TryGetValue(id, out var unit) && unit.ReservedOrigin >= 0 && !unit.OriginReleased)
            {
                Release(unit.ReservedOrigin, unit, unit.Cell);
                unit.OriginReleased = true;
                Wake();
            }
        }

        internal void CompleteMovement(int id)
        {
            if (units.TryGetValue(id, out var unit) && unit.ReservedOrigin >= 0)
            {
                ReleaseMovementOrigin(id);
                unit.ReservedOrigin = -1;
                Wake();
            }
        }

        public bool TryGetPosition(int id, out (int X, int Y) cell)
        {
            if (!units.TryGetValue(id, out var unit))
            {
                cell = default;
                return false;
            }

            cell = map.GetCell(unit.Cell);
            return true;
        }

        internal bool AtGoal(int id) => units.TryGetValue(id, out var unit) && unit.Plan.GetDistance(unit.Cell) == 0;

        internal bool IsAvoiding(int id) => units.TryGetValue(id, out var unit) && unit.Avoiding;

        internal bool TryGetPreferredStep(int id, (int X, int Y) from, out (int X, int Y) next)
        {
            next = default;
            if (!units.TryGetValue(id, out var unit))
            {
                return false;
            }

            int index = unit.Plan.Map.WalkableIndex(from);
            if (index < 0 || unit.Plan.GetDistance(index) is 0 or long.MaxValue)
            {
                return false;
            }

            next = map.GetCell(unit.Plan.Preferred(index));
            return true;
        }

        internal bool TryContinueMovement(int id)
        {
            if (!units.TryGetValue(id, out var unit) || unit.ReservedOrigin >= 0 || unit.Avoiding ||
                unit.Plan.GetDistance(unit.Cell) is 0 or long.MaxValue)
            {
                return false;
            }

            int next = unit.Plan.Preferred(unit.Cell);
            if (next == unit.PreviousCell || !CanStep(next, unit))
            {
                return false;
            }

            Move(unit, next, reserveOrigin: true);
            return true;
        }

        public int Step() => Step(reserveOrigin: false);

        internal int StepWithReservations() => Step(reserveOrigin: true);

        private int Step(bool reserveOrigin)
        {
            if (!needsStep)
            {
                return StepLongSearch(reserveOrigin);
            }

            moveOrder.Clear();
            moveOrder.AddRange(units.Values);
            moveOrder.Sort(CompareUnits);
            waitingToBacktrack.Clear();
            longSearches.Clear();
            longSearchIndex = 0;
            int moved = 0;
            bool waitingForTraffic = false;
            foreach (var unit in moveOrder)
            {
                if (unit.ReservedOrigin >= 0 || unit.Plan.GetDistance(unit.Cell) == 0)
                {
                    continue;
                }

                bool canBacktrack = unit.WaitTicks >= BacktrackDelay;
                int next = ChooseStep(unit, canBacktrack, reserveOrigin);
                if (next >= 0)
                {
                    Move(unit, next, reserveOrigin);
                    moved++;
                }
                else
                {
                    unit.WaitTicks = Math.Min(int.MaxValue - 1, unit.WaitTicks + 1);
                    waitingForTraffic |= unit.WaitingForTraffic;
                    if (!unit.WaitingForTraffic && !canBacktrack && unit.PreviousCell >= 0 && IsFree(unit.PreviousCell, unit))
                    {
                        waitingToBacktrack.Add(unit);
                    }
                }
            }

            if (moved == 0)
            {
                foreach (var unit in waitingToBacktrack)
                {
                    int next = ChooseStep(unit, canBacktrack: true, reserveOrigin);
                    if (next >= 0)
                    {
                        Move(unit, next, reserveOrigin);
                        moved++;
                    }
                }
            }

            needsStep = moved > 0 || waitingForTraffic;
            if (needsStep)
            {
                return moved;
            }

            for (int i = moveOrder.Count - 1; i >= 0; i--)
            {
                var unit = moveOrder[i];
                if (unit.NeedsLongSearch && unit.ReservedOrigin < 0)
                {
                    longSearches.Add(unit);
                }
            }

            return StepLongSearch(reserveOrigin);
        }

        private int StepLongSearch(bool reserveOrigin)
        {
            if (!HasPendingSearch)
            {
                return 0;
            }

            // Bound the expensive pass per tick. Any change in occupancy restarts the remaining searches.
            for (int budget = 0; budget < LongSearchesPerStep && HasPendingSearch; budget++)
            {
                var unit = longSearches[longSearchIndex++];
                if (FindDetour(unit, -1, map.Count))
                {
                    unit.Avoiding = true;
                    Move(unit, unit.Detour.Pop(), reserveOrigin);
                    Wake();
                    return 1;
                }
            }

            return 0;
        }

        private int CompareUnits(Unit first, Unit second)
        {
            if (mixedDestinations)
            {
                int waiting = second.WaitTicks.CompareTo(first.WaitTicks);
                if (waiting != 0)
                {
                    return waiting;
                }
            }

            int order = first.Plan.GetDistance(first.Cell).CompareTo(second.Plan.GetDistance(second.Cell));
            return order != 0 ? order : first.Id.CompareTo(second.Id);
        }

        private void Wake()
        {
            needsStep = true;
            longSearches.Clear();
            longSearchIndex = 0;
        }

        private void Move(Unit unit, int next, bool reserveOrigin)
        {
            int origin = unit.Cell;
            Claim(next, unit);
            if (reserveOrigin)
            {
                unit.ReservedOrigin = origin;
                unit.OriginReleased = false;
            }
            else
            {
                Release(origin, unit, next);
            }

            unit.PreviousCell = origin;
            unit.Cell = next;
            unit.WaitTicks = 0;
            unit.NeedsLongSearch = false;
        }

        private bool IsFree(int anchor, Unit unit)
        {
            for (int y = 0; y < unit.Footprint; y++)
            {
                for (int x = 0; x < unit.Footprint; x++)
                {
                    int cell = anchor + y * map.Width + x;
                    if (IsHeld(cell, cell, unit))
                    {
                        return false;
                    }

                    foreach (int peer in map.RoadPeers(cell))
                    {
                        if (peer != cell && IsHeld(cell, peer, unit))
                        {
                            return false;
                        }
                    }
                }
            }

            return true;
        }

        private bool IsHeld(int next, int cell, Unit unit)
        {
            var owner = occupied[cell];
            return cell == reservedGoal || (owner != null && owner != unit && !CanFollowOrigin(next, cell, unit, owner));
        }

        private bool CanFollowOrigin(int next, int cell, Unit follower, Unit leader)
        {
            if (follower.Footprint != 1 || leader.Footprint != 1 || leader.ReservedOrigin != cell || leader.OriginReleased)
            {
                return false;
            }

            var from = map.GetCell(follower.Cell);
            var to = map.GetCell(next);
            if (Math.Abs(to.X - from.X) + Math.Abs(to.Y - from.Y) != 1)
            {
                return false;
            }

            var a = map.GetMovementPoint(from, 1);
            var b = map.GetMovementPoint(to, 1);
            var c = map.GetMovementPoint(map.GetCell(leader.Cell), 1);
            return !a.Equals(b) && GridMotion.ForwardGap(a, b, c) > GridMotion.ForwardGap(a, b, b);
        }

        private bool CanStep(int next, Unit unit)
        {
            if (!IsFree(next, unit))
            {
                return false;
            }

            if (next == unit.YieldedExit && unit.YieldedPassage != null)
            {
                foreach (int cell in unit.YieldedPassage)
                {
                    if (occupied[cell] != null && occupied[cell] != unit)
                    {
                        return false;
                    }
                }
            }

            var passage = straightPassages?[next];
            if (passage == null || passage == straightPassages[unit.Cell])
            {
                return true;
            }

            int direction = Math.Sign(next - unit.Cell);
            foreach (int cell in passage)
            {
                var inside = occupied[cell];
                if (inside != null && inside != unit && (inside.PreviousCell < 0 || Math.Sign(inside.Cell - inside.PreviousCell) != direction))
                {
                    return false;
                }
            }

            return true;
        }

        private int[][] FindStraightPassages()
        {
            var passages = new int[map.Count][];
            Span<int> neighbors = stackalloc int[4];
            var direction = new int[map.Count];
            for (int index = 0; index < map.Count; index++)
            {
                if (map.GetTraversalCost(index) != 0 && map.GetNeighbors(index, neighbors) == 2)
                {
                    int stride = index - neighbors[0];
                    if (stride > 0 && neighbors[1] - index == stride)
                    {
                        direction[index] = stride;
                    }
                }
            }

            for (int index = 0; index < direction.Length; index++)
            {
                int stride = direction[index];
                if (stride == 0 || passages[index] != null)
                {
                    continue;
                }

                var run = new List<int>();
                for (int cell = index; cell < direction.Length && direction[cell] == stride; cell += stride)
                {
                    run.Add(cell);
                }

                var passage = run.ToArray();
                foreach (int cell in passage)
                {
                    passages[cell] = passage;
                }
            }

            return passages;
        }

        private void Claim(int anchor, Unit unit)
        {
            for (int y = 0; y < unit.Footprint; y++)
            {
                for (int x = 0; x < unit.Footprint; x++)
                {
                    occupied[anchor + y * map.Width + x] = unit;
                }
            }
        }

        private void Release(int anchor, Unit unit, int preserve)
        {
            var remaining = preserve >= 0 ? map.GetCell(preserve) : (-unit.Footprint, -unit.Footprint);
            for (int y = 0; y < unit.Footprint; y++)
            {
                for (int x = 0; x < unit.Footprint; x++)
                {
                    int index = anchor + y * map.Width + x;
                    var cell = map.GetCell(index);
                    if (occupied[index] == unit &&
                        ((uint)(cell.X - remaining.Item1) >= (uint)unit.Footprint || (uint)(cell.Y - remaining.Item2) >= (uint)unit.Footprint))
                    {
                        occupied[index] = null;
                    }
                }
            }
        }

        private int ChooseStep(Unit unit, bool canBacktrack, bool waitForTraffic)
        {
            unit.NeedsLongSearch = false;
            unit.WaitingForTraffic = false;
            if (unit.Plan.GetDistance(unit.Cell) == long.MaxValue)
            {
                return -1;
            }

            if (unit.Detour.Count > 0)
            {
                if (CanStep(unit.Detour.Peek(), unit))
                {
                    unit.Avoiding = true;
                    return unit.Detour.Pop();
                }

                if (waitForTraffic && unit.WaitTicks < DetourWaitTicks)
                {
                    unit.WaitingForTraffic = true;
                    return -1;
                }

                unit.Detour.Clear();
            }

            int avoid = canBacktrack ? -1 : unit.PreviousCell;
            int next = unit.Plan.Preferred(unit.Cell);
            if (next != avoid && CanStep(next, unit))
            {
                unit.Avoiding = false;
                return next;
            }

            if (waitForTraffic && unit.WaitTicks < DetourWaitTicks)
            {
                unit.WaitingForTraffic = true;
                return -1;
            }

            if (FindDetour(unit, avoid, detourLimit))
            {
                unit.Avoiding = true;
                return unit.Detour.Pop();
            }

            int side = YieldExit(unit, next, avoid);
            unit.Avoiding = side >= 0;
            return side;
        }

        private int YieldExit(Unit unit, int next, int avoid)
        {
            var passage = straightPassages?[next];
            if (passage == null || passage == straightPassages[unit.Cell])
            {
                return -1;
            }

            bool opposite = false;
            int direction = Math.Sign(next - unit.Cell);
            foreach (int cell in passage)
            {
                var inside = occupied[cell];
                if (inside != null && inside.PreviousCell >= 0 && Math.Sign(inside.Cell - inside.PreviousCell) == -direction)
                {
                    opposite = true;
                    break;
                }
            }

            if (!opposite)
            {
                return -1;
            }

            Span<int> neighbors = stackalloc int[4];
            int count = unit.Plan.Map.GetNeighbors(unit.Cell, neighbors);
            for (int i = 0; i < count; i++)
            {
                int side = neighbors[i];
                if (side != next && side != avoid && straightPassages[side] != passage && CanStep(side, unit))
                {
                    unit.YieldedExit = unit.Cell;
                    unit.YieldedPassage = passage;
                    return side;
                }
            }

            return -1;
        }

        private bool FindDetour(Unit unit, int avoidFirstStep, int limit)
        {
            if (search == int.MaxValue)
            {
                Array.Clear(visited, 0, visited.Length);
                search = 0;
            }

            search++;
            int origin = unit.Cell;
            long originDistance = unit.Plan.GetDistance(origin);
            int head = 0;
            int tail = 1;
            pending[0] = origin;
            visited[origin] = search;
            Span<int> neighbors = stackalloc int[4];
            for (int depth = 0; depth < limit && head < tail; depth++)
            {
                int layerEnd = tail;
                while (head < layerEnd)
                {
                    int current = pending[head++];
                    int count = unit.Plan.Map.GetNeighbors(current, neighbors);
                    for (int i = 0; i < count; i++)
                    {
                        int next = neighbors[i];
                        if (visited[next] == search || (current == origin ? next == avoidFirstStep || !CanStep(next, unit) : !IsFree(next, unit)))
                        {
                            continue;
                        }

                        visited[next] = search;
                        previous[next] = current;
                        if (unit.Plan.GetDistance(next) < originDistance)
                        {
                            for (int cell = next; cell != origin; cell = previous[cell])
                            {
                                unit.Detour.Push(cell);
                            }

                            return true;
                        }

                        pending[tail++] = next;
                    }
                }
            }

            unit.NeedsLongSearch = head < tail;
            return false;
        }

        private sealed class RoutePlan
        {
            private readonly GridNavigationGoals goals;
            private readonly GridAStar aStar;
            private readonly GridFlowField flowField;
            private readonly long[] distance;
            private readonly int[] preferred;
            private readonly List<(int X, int Y)> path = new List<(int X, int Y)>();

            internal RoutePlan(GridNavigationMap map, GridPathfinding algorithm, IReadOnlyList<(int X, int Y)> ends)
            {
                Map = map;
                goals = new GridNavigationGoals(map, ends);
                if (algorithm == GridPathfinding.AStar)
                {
                    aStar = new GridAStar(map);
                }
                else if (algorithm == GridPathfinding.FlowField)
                {
                    flowField = GridFlowField.ToAny(map, ends);
                }
                else
                {
                    throw new ArgumentOutOfRangeException(nameof(algorithm));
                }

                distance = new long[map.Count];
                Array.Fill(distance, -1L);
                preferred = new int[map.Count];
                foreach (int goal in goals.Indices)
                {
                    distance[goal] = 0;
                }
            }

            internal GridNavigationMap Map { get; }
            internal bool HasGoals => goals.Indices.Length > 0;
            internal int Preferred(int index) => preferred[index];

            internal long GetDistance(int index)
            {
                if (distance[index] >= 0)
                {
                    return distance[index];
                }

                var start = Map.GetCell(index);
                bool found = aStar != null ? aStar.TryGetPathToAny(start, goals, path) : flowField.TryGetPath(start, path);
                if (!found)
                {
                    distance[index] = long.MaxValue;
                    return long.MaxValue;
                }

                int next = Map.WalkableIndex(path[^1]);
                for (int i = path.Count - 2; i >= 0; i--)
                {
                    int cell = Map.WalkableIndex(path[i]);
                    if (distance[cell] < 0)
                    {
                        distance[cell] = distance[next] + Map.GetTraversalCost(next);
                        preferred[cell] = next;
                    }

                    next = cell;
                }

                return distance[index];
            }
        }

        private sealed class Unit
        {
            internal readonly int Id;
            internal RoutePlan Plan;
            internal readonly int Footprint;
            internal readonly (int X, int Y)? Target;
            internal readonly Stack<int> Detour = new Stack<int>();
            internal int Cell;
            internal int PreviousCell = -1;
            internal int ReservedOrigin = -1;
            internal int WaitTicks;
            internal bool OriginReleased;
            internal bool NeedsLongSearch;
            internal bool WaitingForTraffic;
            internal bool Avoiding;
            internal int YieldedExit = -1;
            internal int[] YieldedPassage;

            internal Unit(int id, int cell, RoutePlan plan, int footprint, (int X, int Y)? target)
            {
                Id = id;
                Cell = cell;
                Plan = plan;
                Footprint = footprint;
                Target = target;
            }
        }
    }
}
