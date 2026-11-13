using System;

namespace Game.HotUpdate.TowerDefense.Domain
{
    internal static class GridMotion
    {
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
            int available = Math.Max(0, gap - clearance);
            return Math.Min(available, leaderSpeed + available / 6);
        }
    }
}
