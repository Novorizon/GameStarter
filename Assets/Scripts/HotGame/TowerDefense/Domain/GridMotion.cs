using System;

namespace Game.HotUpdate.TowerDefense.Domain
{
    internal static class GridMotion
    {
        internal const int TurnDegreesPerSecond = 360;

        internal static int Heading(Position2 from, Position2 to)
        {
            int degrees = (int)Math.Round(Math.Atan2((long)to.X - from.X, (long)to.Y - from.Y) * (180 / Math.PI));
            return degrees == 180 ? -180 : degrees;
        }

        internal static int TurnTowards(int current, int target)
        {
            const int step = TurnDegreesPerSecond * FightSession.TickMilliseconds / 1000;
            int difference = (target - current + 540) % 360 - 180;
            return (current + Math.Clamp(difference, -step, step) + 540) % 360 - 180;
        }

        internal static int SegmentLength(Position2 from, Position2 to)
        {
            long dx = (long)to.X - from.X;
            long dy = (long)to.Y - from.Y;
            return (int)Math.Ceiling(Math.Sqrt(dx * dx + dy * dy));
        }

        internal static Position2 PositionAt(Position2 from, Position2 to, int progress, int length)
        {
            if (progress >= length)
            {
                return to;
            }

            int x = from.X + (int)(((long)to.X - from.X) * progress / length);
            int y = from.Y + (int)(((long)to.Y - from.Y) * progress / length);
            return new Position2(x, y);
        }

        internal static int FollowingGap(int cellSize) => Math.Max(1, cellSize * 7 / 10);

        internal static int ForwardGap(Position2 from, Position2 to, Position2 candidate)
        {
            if (from.Y == to.Y && candidate.Y == from.Y)
            {
                return Math.Sign(to.X - from.X) * (candidate.X - from.X);
            }

            if (from.X == to.X && candidate.X == from.X)
            {
                return Math.Sign(to.Y - from.Y) * (candidate.Y - from.Y);
            }

            return 0;
        }

        internal static int FollowingSpeed(int gap, int clearance, int leaderSpeed)
        {
            int desired = leaderSpeed + (gap - clearance) / 8;
            int available = gap - clearance * 7 / 10;
            return Math.Max(0, Math.Min(available, desired));
        }

        internal static int DistanceOnSegment(Position2 from, Position2 to, Position2 position, int length)
        {
            long dx = (long)to.X - from.X;
            long dy = (long)to.Y - from.Y;
            long x = (long)position.X - from.X;
            long y = (long)position.Y - from.Y;
            long dot = dx * x + dy * y;
            long squared = dx * dx + dy * dy;
            if (length == 0 || dot < 0 || dot > squared || Math.Abs(dx * y - dy * x) > 2L * length)
            {
                return -1;
            }

            return (int)(dot * length / squared);
        }
    }
}
