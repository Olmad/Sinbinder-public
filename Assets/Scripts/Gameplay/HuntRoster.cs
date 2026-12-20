// Перевод: текст через Loc
using Sinbinder.Core;

namespace Sinbinder.Gameplay
{
    // Только поимённые лица Ордена. В генератор рядовых охотников этот список не попадает.
    internal static class HuntRoster
    {
        internal static readonly HuntMember Stone = new(Loc.N("Кремень Ордена"), DemoOutfit.StoneHunter, 1.82f);
        internal static readonly System.Collections.Generic.IReadOnlyList<HuntMember> Hunters =
            System.Array.AsReadOnly(new HuntMember[]
            {
                new(Loc.N("Райнер"), DemoOutfit.Son, 1.80f),
                new(Loc.N("Адель"), DemoOutfit.Granddaughter, 1.69f, Gender.Female),
                new(Loc.N("Рунар"), DemoOutfit.HalfElf, 1.50f),
            });
    }
}
