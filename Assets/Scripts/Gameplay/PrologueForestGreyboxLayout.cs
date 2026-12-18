using System;
using System.Collections.Generic;

namespace Sinbinder.Utilets
{
    // Grid is the single source for layout, geometry and the connectivity check.
    public static class PrologueForestGreyboxLayout
    {
        public const float TileSize = 2f;
        public enum Surface { Main, Bypass, Pocket }
        public readonly struct Cell : IEquatable<Cell>
        {
            public readonly int X;
            public readonly int Z;
            public Cell(int x, int z) { X = x; Z = z; }
            public bool Equals(Cell other) => X == other.X && Z == other.Z;
            public override bool Equals(object obj) => obj is Cell other && Equals(other);
            public override int GetHashCode() => unchecked((X * 397) ^ Z);
            public override string ToString() => $"{X},{Z}";
            public Cell Offset(int x, int z) => new Cell(X + x, Z + z);
        }

        public static readonly Cell Entry = new Cell(0, 0);
        public static readonly Cell Fork = new Cell(0, 3);
        public static readonly Cell Join = new Cell(0, 9);
        public static readonly Cell Exit = new Cell(0, 12);
        public static readonly Cell PocketEnd = new Cell(-5, 6);

        public static IEnumerable<(Cell Cell, Surface Surface)> Floors()
        {
            for (int z = Entry.Z; z <= Exit.Z; z++) yield return (new Cell(0, z), Surface.Main);
            for (int x = -3; x < 0; x++)
            {
                yield return (new Cell(x, Fork.Z), Surface.Bypass);
                yield return (new Cell(x, Join.Z), Surface.Bypass);
            }
            for (int z = Fork.Z + 1; z < Join.Z; z++) yield return (new Cell(-3, z), Surface.Bypass);
            yield return (new Cell(-4, PocketEnd.Z), Surface.Pocket);
            yield return (PocketEnd, Surface.Pocket);
        }

        public static IEnumerable<(Cell Cell, int DX, int DZ)> Walls()
        {
            var floor = new HashSet<Cell>();
            foreach (var entry in Floors()) floor.Add(entry.Cell);
            foreach (var entry in Floors())
            {
                var cell = entry.Cell;
                if (!floor.Contains(cell.Offset(0, 1))) yield return (cell, 0, 1);
                if (!floor.Contains(cell.Offset(0, -1))) yield return (cell, 0, -1);
                if (!floor.Contains(cell.Offset(1, 0))) yield return (cell, 1, 0);
                if (!floor.Contains(cell.Offset(-1, 0))) yield return (cell, -1, 0);
            }
        }
    }
}
