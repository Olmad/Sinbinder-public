using System;
using System.Collections.Generic;
using System.Linq;
using Sinbinder.Gameplay;
using Sinbinder.Core;

namespace Sinbinder.Core
{
    // Same identity marker as Loc.N. The offline checks do not load a language.
    static class Loc { public static string N(string text) => text; }
}

static class Program
{
    static int n;
    static void Check(bool yes, string reason) { if (!yes) throw new Exception("FAIL " + reason); n++; }
    static void Main()
    {
        var gang = Enumerable.Range(0, 4)
            .Select(i => BanditOutfit.ForPost("bandits", ShellType.Living, i)).ToArray();
        Check(gang.All(b => b != null), "each camp post has a bandit");
        Check(gang.Select(b => b.Name).Distinct().Count() == 4, "unique bandit names");
        Check(gang.Select(b => b.Coat).Distinct().Count() == 4, "distinct coat colours");
        Check(gang.Select(b => b.Weapon).SequenceEqual(new[] { "Sword", "Axe", "Dagger", "Club" }),
            "distinct weapons in stable post order");
        for (int i = 0; i < gang.Length; i++)
        {
            Check(BanditOutfit.ForPost("caravan", ShellType.Living, i) == null, "normal caravan guard");
            Check(BanditOutfit.ForPost("bandits", ShellType.Ghost, i) == null, "human gear only");
            Check(BanditOutfit.ForPost("bandits", ShellType.Living, i) == gang[i], "stable after other guards");
        }
        Check(BanditOutfit.ForPost("bandits", ShellType.Living, -1) == null &&
              BanditOutfit.ForPost("bandits", ShellType.Living, 4) == null, "out-of-range guard fallback");

        Check(gang[2].Pieces.SequenceEqual(new[] { "Hood", "ForestCowl" }), "forest bandit without uniform");
        Check(gang.Where((b, i) => i != 2).All(b => b.Pieces.Contains("BanditHarness") &&
              b.Pieces.Contains("BanditSash")), "other posts keep their equipment");

        var captain = DemoOutfit.ForGuard(false, true, false, false);
        var guard = DemoOutfit.ForGuard(false, false, false, false);
        var patrol = DemoOutfit.ForGuard(false, false, false, true);
        var dead = DemoOutfit.ForGuard(false, false, true, false);
        var hunter = DemoOutfit.ForGuard(true, false, false, false);
        Check(captain == DemoOutfit.Captain && guard == DemoOutfit.CaravanGuard &&
              captain.Coat == guard.Coat && !captain.Pieces.Intersect(guard.Pieces).Any(),
              "caravan colours, different silhouettes");
        Check(patrol == DemoOutfit.Patrol && patrol.Pieces.Contains("OrderHelm") &&
              patrol.Pieces.Contains("OrderCross"), "Order patrol in the occupied chapel");
        Check(dead == DemoOutfit.ChapelDead && dead.Shell == ShellType.Skeleton, "chapel dead");
        Check(hunter == DemoOutfit.Pursuer && hunter.Shell == ShellType.Living &&
              hunter.Pieces.Contains("TrailPack") && !hunter.Pieces.Contains("OrderHelm") &&
              hunter == DemoOutfit.ForGuard(true, false, false, true), "pursuer independent of garrison");
        Check(DemoOutfit.Driver.Civilian && DemoOutfit.Villager.Civilian &&
              !new[] { captain, guard, patrol, dead, hunter }.Any(o => o.Civilian), "civilian appearances");

        var first = ExpeditionMapPlan.ForName("Соляной обоз");
        var second = ExpeditionMapPlan.ForName("Придорожная часовня");
        Check(first != null && second != null, "two real supported maps");
        Check(first.Id != second.Id && first.Kind != second.Kind, "distinct stable map ids");
        Check(ExpeditionMapPlan.ForName("Старый гарнизон") == null, "unsupported mission isn't a fake level");
        foreach (var m in new[]{first, second})
        {
            Check(m.Props.Count >= 35, "map has real assembled environment");
            Check(m.EntranceZ < -40 && m.GoalZ > 20, "clear traversable route");
            Check(m.Width > 95 && m.Depth > 110, "map has playable scale");
            Check(m.Props.All(p => Math.Abs(p.X) < m.Width/2 && Math.Abs(p.Z) < m.Depth/2),
                "no scenery outside field");
            Check(m.Props.All(p => p.Size > 0), "all props positive size");
            Check(m.Props.All(p => Math.Abs(p.X) > 9 || p.Z > 8),
                "no decorative blockers in the entry lane");
        }
        Check(first.Props.Any(p => p.Kind == ExpeditionPropKind.Wagon),
            "caravan has actual wagons");
        Check(second.Props.Any(p => p.Kind == ExpeditionPropKind.Grave),
            "chapel has graveyard");
        Check(second.Props.Any(p => p.Kind == ExpeditionPropKind.Altar),
            "chapel has physical altar");
        Check(first.Props.Count != second.Props.Count,
            "two maps genuinely differ");
        Console.WriteLine($"PASS: {n} expedition level assertions");
    }
}
