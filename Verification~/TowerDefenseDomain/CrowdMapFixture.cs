using System;
using System.Collections.Generic;
using System.Text;

internal sealed class CrowdMapFixture
{
    internal const int Width = 42;
    internal const int Height = 30;
    internal readonly char[,] Cells = new char[Width, Height];
    internal readonly int Number;
    internal readonly string Name;
    internal readonly (int X, int Y) Goal;

    private CrowdMapFixture(int number, string name, (int X, int Y) goal)
    {
        Number = number;
        Name = name;
        Goal = goal;
        Fill(0, 0, Width - 1, Height - 1, '#');
        Fill(1, 1, Width - 2, Height - 2, 'g');
    }

    internal bool Walkable(int x, int y) => (uint)x < Width && (uint)y < Height && Cells[x, y] is 'g' or '.';

    internal string FileName => $"{Number:D2}-{Name.ToLowerInvariant().Replace(' ', '-')}.bytes";

    internal string Encode()
    {
        var data = new StringBuilder();
        data.Append($"NAVGRID 1\nsize {Width} {Height}\ncell 1\norigin 0 0\ntarget {Goal.X} {Goal.Y} 0\nrows north-to-south\n");
        for (int y = Height - 1; y >= 0; y--)
        {
            for (int x = 0; x < Width; x++)
            {
                data.Append(Cells[x, y]);
            }

            data.Append('\n');
        }

        return data.ToString();
    }

    internal static IEnumerable<CrowdMapFixture> Create()
    {
        yield return new CrowdMapFixture(1, "Open field", (32, 15));
        yield return new CrowdMapFixture(2, "Single gate", (33, 15)).Wall(19, 1, 19, 28).Open(19, 15, 19, 15);
        yield return new CrowdMapFixture(3, "Offset gates", (35, 7)).Wall(13, 1, 13, 28).Wall(26, 1, 26, 28)
            .Open(13, 4, 13, 4).Open(26, 23, 26, 24);
        yield return new CrowdMapFixture(4, "Serpentine", (37, 13)).Wall(10, 1, 10, 25).Wall(21, 4, 21, 28).Wall(31, 1, 31, 25);
        yield return new CrowdMapFixture(5, "Split islands", (12, 16)).Water(19, 1, 22, 28);
        yield return new CrowdMapFixture(6, "Central lake", (34, 14)).Water(10, 6, 30, 23);
        yield return new CrowdMapFixture(7, "Seeded grove", (30, 16)).Scatter(0x85a713u, 20, '*').Open(27, 13, 33, 19);
        yield return new CrowdMapFixture(8, "Diagonal ridge", (33, 22)).DiagonalRidge();
        yield return new CrowdMapFixture(9, "U shaped pocket", (28, 17)).Wall(17, 8, 17, 23).Wall(35, 8, 35, 23).Wall(17, 23, 35, 23);
        yield return new CrowdMapFixture(10, "Nested courtyards", (24, 15)).Box(10, 4, 35, 25).Box(17, 8, 31, 22)
            .Open(10, 7, 10, 8).Open(31, 18, 31, 18);
        yield return new CrowdMapFixture(11, "Crossroads", (22, 16)).Wall(1, 1, 40, 28).Open(1, 13, 40, 17)
            .Open(18, 1, 23, 28).Open(1, 8, 8, 22).Open(34, 8, 40, 22);
        yield return new CrowdMapFixture(12, "Six rooms", (35, 23)).Wall(13, 1, 13, 28).Wall(27, 1, 27, 28).Wall(1, 14, 40, 14)
            .Open(13, 6, 13, 6).Open(13, 22, 13, 22).Open(27, 8, 27, 8).Open(27, 23, 27, 24)
            .Open(6, 14, 6, 14).Open(20, 14, 20, 14).Open(34, 14, 34, 14);
        yield return new CrowdMapFixture(13, "Parallel corridors", (36, 15)).Wall(7, 1, 33, 28).Open(7, 7, 33, 7).Open(7, 21, 33, 22);
        yield return new CrowdMapFixture(14, "Four entrances", (21, 15)).Box(12, 7, 30, 23)
            .Open(12, 14, 12, 14).Open(30, 17, 30, 17).Open(19, 7, 19, 7).Open(24, 23, 24, 23);
        yield return new CrowdMapFixture(15, "Corner room", (38, 26)).Box(32, 21, 40, 28).Open(34, 21, 34, 21);
        yield return new CrowdMapFixture(16, "Island bridges", (35, 15)).Water(11, 1, 14, 28).Water(25, 1, 29, 28)
            .Open(11, 9, 14, 9).Open(25, 22, 29, 23);
        yield return new CrowdMapFixture(17, "Perforated wall", (33, 12)).PerforatedWall();
        yield return new CrowdMapFixture(18, "Comb dead ends", (36, 5)).Comb();
        yield return new CrowdMapFixture(19, "Long crescent", (24, 19)).Wall(12, 5, 34, 5).Wall(12, 5, 12, 25).Wall(12, 25, 31, 25)
            .Wall(16, 9, 36, 9).Wall(36, 9, 36, 28);
        yield return new CrowdMapFixture(20, "Seeded marsh", (31, 16)).Scatter(0xac34f9u, 27, '~').Open(1, 14, 40, 15).Open(29, 12, 34, 19);
    }

    internal static uint Mix(uint value)
    {
        unchecked
        {
            value ^= value >> 16;
            value *= 0x7feb352du;
            value ^= value >> 15;
            value *= 0x846ca68bu;
            return value ^ (value >> 16);
        }
    }

    private CrowdMapFixture Wall(int left, int bottom, int right, int top) => Fill(left, bottom, right, top, '^');
    private CrowdMapFixture Water(int left, int bottom, int right, int top) => Fill(left, bottom, right, top, '~');
    private CrowdMapFixture Open(int left, int bottom, int right, int top) => Fill(left, bottom, right, top, '.');

    private CrowdMapFixture Fill(int left, int bottom, int right, int top, char terrain)
    {
        for (int y = bottom; y <= top; y++)
        {
            for (int x = left; x <= right; x++)
            {
                Cells[x, y] = terrain;
            }
        }

        return this;
    }

    private CrowdMapFixture Box(int left, int bottom, int right, int top)
    {
        return Wall(left, bottom, right, bottom).Wall(left, top, right, top).Wall(left, bottom, left, top).Wall(right, bottom, right, top);
    }

    private CrowdMapFixture Scatter(uint seed, int blockedPercent, char terrain)
    {
        for (int y = 1; y < Height - 1; y++)
        {
            for (int x = 1; x < Width - 1; x++)
            {
                if (Mix((uint)(y * Width + x) ^ seed) % 100 < blockedPercent)
                {
                    Cells[x, y] = terrain;
                }
            }
        }

        return this;
    }

    private CrowdMapFixture DiagonalRidge()
    {
        for (int y = 1; y < Height - 1; y++)
        {
            int x = 8 + y;
            if (y != 7 && y != 20)
            {
                Wall(x, y, x + 1, y);
            }
        }

        return this;
    }

    private CrowdMapFixture PerforatedWall()
    {
        for (int y = 1; y < Height - 1; y += 3)
        {
            Wall(18, y, 23, Math.Min(y + 1, Height - 2));
        }

        return this;
    }

    private CrowdMapFixture Comb()
    {
        for (int x = 6; x < 34; x += 4)
        {
            Wall(x, 7, x, 28);
        }

        return this;
    }
}
