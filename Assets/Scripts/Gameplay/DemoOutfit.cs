// Перевод: текст через Loc
using Sinbinder.Core;

namespace Sinbinder.Gameplay
{
    /// <summary>Одежда для конкретного места. Не меняет ремесло, инвентарь и сохранённую душу.</summary>
    public sealed class DemoOutfit
    {
        public static readonly DemoOutfit Captain = new(ShellType.Living, .55f, (37, 84, 88),
            "SaltHelm", "SaltMantle");
        public static readonly DemoOutfit ChapelDead = new(ShellType.Skeleton, .50f, null,
            "ChapelShroud", "ChapelRags", "ChapelLeft", "ChapelRight");
        public static readonly DemoOutfit Villager = new(ShellType.Living, .46f, (57, 96, 109),
            "VillageKerchief", "VillageBib", "VillageApron");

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
