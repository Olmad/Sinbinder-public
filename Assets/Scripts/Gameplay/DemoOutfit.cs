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

        public static readonly DemoOutfit Weaver = new(ShellType.Living, .465f, (63, 104, 75),
            "RushHat", "WillowBasket");
        public static readonly DemoOutfit Innkeeper = new(ShellType.Living, .585f, (137, 48, 36),
            "InnCap", "InnApron", "InnTowel", "Tankard");
        public static readonly DemoOutfit Smith = new(ShellType.Living, .585f, (65, 77, 85),
            "ForgeBeard", "ForgeApron", "ForgeBelt", "ForgeHammer");
        public static readonly DemoOutfit Standard = new(ShellType.Living, .515f, (99, 36, 31),
            "SaltKettle", "OrderCross", "HighBanner");
        public static readonly DemoOutfit Son = new(ShellType.Living, .555f, (46, 62, 99),
            "HeirHelm", "HeirPlate", "PauldronLeft", "PauldronRight");
        public static readonly DemoOutfit Granddaughter = new(ShellType.Living, .45f, (117, 39, 48),
            "HuntBraid", "HuntCape");
        public static readonly DemoOutfit StoneHunter = new(ShellType.Golem, .50f, null,
            "StoneSeal", "StoneDiadem");
        public static readonly DemoOutfit HalfElf = new(ShellType.Living, .625f, (36, 84, 86),
            "RuneBeard", "RuneMail");

        public bool Civilian => this == Villager || this == Driver || this == Weaver ||
                                this == Innkeeper || this == Smith;

        public string DefaultWeapon => Civilian || Shell != ShellType.Living ? null :
            this == Granddaughter ? "Dagger" : this == HalfElf || this == Pursuer ? "Axe" : "Sword";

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

    /// <summary>Только для «Перетягивания». Позиция в строю не зависит от счётчика созданных душ.</summary>
    internal sealed class HuntMember
    {
        public readonly string Name;
        public readonly DemoOutfit Outfit;
        public readonly float Height;
        public readonly bool Female;

        private HuntMember(string name, DemoOutfit outfit, float height, bool female = false)
        {
            Name = name;
            Outfit = outfit;
            Height = height;
            Female = female;
        }

        private static readonly HuntMember Standard = new(null, DemoOutfit.Standard, 1.72f);
        private static readonly HuntMember Stone = new(Loc.N("Кремень Ордена"), DemoOutfit.StoneHunter, 1.82f);
        private static readonly HuntMember[] Hunters =
        {
            new(Loc.N("Райнер"), DemoOutfit.Son, 1.80f),
            new(Loc.N("Адель"), DemoOutfit.Granddaughter, 1.69f, female: true),
            new(Loc.N("Рунар"), DemoOutfit.HalfElf, 1.50f),
        };

        // Голем уже служит Ордену в каменоломне. Оставляем ему его каменное тело.
        public static HuntMember ForPost(string eventId, ShellType shell, int slot)
            => eventId == "quarry" && shell == ShellType.Golem && slot == 0 ? Stone : null;

        // Каждому отряду — знамя, именных делим по одному между действующими склепами.
        public static HuntMember ForWave(bool great, int front, int fronts, int slot)
        {
            if (front < 0 || front >= fronts || slot < 0) return null;
            if (slot == 0) return Standard;
            if (!great || slot > Hunters.Length) return null;
            int index = (slot - 1) * fronts + front;
            return index < Hunters.Length ? Hunters[index] : null;
        }
    }
}
