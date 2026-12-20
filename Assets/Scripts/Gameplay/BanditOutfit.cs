// Перевод: текст через Loc
using Sinbinder.Core;

namespace Sinbinder.Gameplay
{
    /// <summary>Разбойничий стан в «Перетягивании». Снаряжение для показа,
    /// без изменения ремесла, боевых характеристик и добычи.</summary>
    internal sealed class BanditOutfit
    {
        public readonly string Name;
        public readonly float Girth;
        public readonly (byte R, byte G, byte B) Coat;
        public readonly string Weapon;
        public readonly string[] Pieces;

        private BanditOutfit(string name, float girth, (byte, byte, byte) coat,
                             string weapon, params string[] pieces)
        {
            Name = name;
            Girth = girth;
            Coat = coat;
            Weapon = weapon;
            Pieces = pieces;
        }

        private static readonly BanditOutfit[] Gang =
        {
            new(Loc.N("Коршун"), .54f, (46, 75, 73), "Sword",
                "BanditHarness", "BanditSash", "BanditCap", "Cloak", "PauldronLeft"),
            new(Loc.N("Клык"), .56f, (132, 77, 47), "Axe",
                "BanditHarness", "BanditSash", "BanditKerchief", "PauldronRight"),
            new(Loc.N("Сыч"), .47f, (71, 73, 55), "Dagger", "Hood", "ForestCowl"),
            new(Loc.N("Бык"), .59f, (104, 96, 55), "Club",
                "BanditHarness", "BanditSash", "Shield"),
        };

        public static BanditOutfit ForPost(string eventId, ShellType shell, int slot)
            => eventId == "bandits" && shell == ShellType.Living && slot >= 0 && slot < Gang.Length
                ? Gang[slot] : null;
    }
}
