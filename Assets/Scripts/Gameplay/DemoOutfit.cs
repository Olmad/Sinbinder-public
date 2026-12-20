// Перевод: текст через Loc
using Sinbinder.Core;

namespace Sinbinder.Gameplay
{
    /// <summary>Одежда для конкретного места. Не меняет ремесло, инвентарь и сохранённую душу.</summary>
    public sealed class DemoOutfit
    {
        public static readonly DemoOutfit Captain = new(ShellType.Living, .55f, (37, 84, 88),
            "SaltHelm", "SaltMantle");
        public static readonly DemoOutfit CaravanGuard = new(ShellType.Living, .51f, (37, 84, 88),
            "SaltKettle", "SaltJerkin");
        public static readonly DemoOutfit Driver = new(ShellType.Living, .53f, (108, 70, 42),
            "DriverCap", "DriverCape");
        public static readonly DemoOutfit Patrol = new(ShellType.Living, .56f, (98, 33, 29),
            "OrderHelm", "OrderCross", "PauldronLeft", "PauldronRight", "Shield");
        public static readonly DemoOutfit Pursuer = new(ShellType.Living, .51f, (47, 68, 57),
            "TrailHat", "TrailPack");
        public static readonly DemoOutfit ChapelDead = new(ShellType.Skeleton, .50f, null,
            "ChapelShroud", "ChapelRags", "ChapelLeft", "ChapelRight");
        public static readonly DemoOutfit Villager = new(ShellType.Living, .46f, (57, 96, 109),
            "VillageKerchief", "VillageBib", "VillageApron");

        public bool Civilian => this == Villager || this == Driver;

        // Охотник следует за игроком и сохраняет свой наряд при смене места и гарнизона.
        public static DemoOutfit ForGuard(bool hunter, bool captain, bool bones, bool order)
            => hunter ? Pursuer : captain ? Captain : bones ? ChapelDead : order ? Patrol : CaravanGuard;

        public readonly ShellType Shell;
        public readonly float Girth;
        public readonly (byte R, byte G, byte B)? Coat;
        public readonly System.Collections.Generic.IReadOnlyList<string> Pieces;

        private DemoOutfit(ShellType shell, float girth, (byte, byte, byte)? coat, params string[] pieces)
        {
            Shell = shell;
            Girth = girth;
            Coat = coat;
            Pieces = System.Array.AsReadOnly(pieces);
        }
    }
}
