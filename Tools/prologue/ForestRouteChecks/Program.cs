using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
#if CANDIDATE_ROUTE
using Route = Sinbinder.Gameplay.PrologueForestRoute<ForestRouteChecks.EscapeBatch>;
#endif

internal static class ForestRouteChecks
{
    // Opaque stand-in for the actual staged escape batch, not a Unity or save API mock.
    // Object identity and duplicate label/distinct ID cases must survive the pure route.
    internal sealed class EscapeBatch
    {
        internal readonly (string Id, string Name, bool IsAway)[] Members;
        internal EscapeBatch(params (string, string, bool)[] members) => Members = members;
    }

    private const string Forest = "Prologue_ForestTransition";
    private const string Flag = "-big-demo-forest";
    private static int _checks, _failed;

    private static int Main(string[] args)
    {
        if (args.Length != 1 || !Directory.Exists(Path.Combine(args[0], "Assets")))
        {
            Console.Error.WriteLine("Usage: dotnet run --project Tools/prologue/ForestRouteChecks -- <source root>");
            return 2;
        }

        var root = args[0];
        string Read(string path) => File.ReadAllText(Path.Combine(root, path));
        var raid = Read("Assets/Scripts/Gameplay/RaidEvent.cs");
        var director = Read("Assets/Scripts/Gameplay/PrologueDirector.cs");
        var cryptMap = Read("Assets/Scripts/Crypt/CryptMap.cs");
        var buildSettings = Read("ProjectSettings/EditorBuildSettings.asset");
        var builder = Read("Assets/Scripts/Editor/DemoSceneBuilder.cs");
        var activeCamp = Constant(raid, "CampScene");
        var crypt = Constant(cryptMap, "SceneName");

        Check("authored raid occurs in Prologue_Camp", activeCamp == "Prologue_Camp");
        Check("authored raid stages direct Crypt_Entrance",
            Constant(raid, "After") == crypt && crypt == "Crypt_Entrance"
            && raid.Contains("director.BecomeRaid(After);", StringComparison.Ordinal)
            && director.Contains("SceneManager.LoadScene(_nextScene);", StringComparison.Ordinal));
        Check("camp and crypt are enabled in the existing build",
            SceneEnabled(buildSettings, activeCamp) && SceneEnabled(buildSettings, crypt));
        Check("candidate does not silently add an unbuilt forest scene",
            !buildSettings.Contains(Forest, StringComparison.Ordinal)
            && !buildSettings.Contains("Prologue_Escape.unity", StringComparison.Ordinal)
            && !builder.Contains(Forest, StringComparison.Ordinal));
#if CANDIDATE_ROUTE
        Check("only the explicit dev flag is recognized", Route.OptInFlag == Flag);
        RunCandidate(activeCamp, crypt);
#else
        // Before applying the candidate the supported source really has no optional
        // second leg. This is an intentional red *capability* check, not a Unity run.
        Check("opt-in forest routing capability available", Constant(raid, "After") == Forest);
#endif
        Console.WriteLine($"{_checks - _failed}/{_checks} checks passed.");
        return _failed == 0 ? 0 : 1;
    }

#if CANDIDATE_ROUTE
    private static void RunCandidate(string camp, string crypt)
    {
        var empty = new EscapeBatch();
        var partial = new EscapeBatch(("esc-9", "Волк", false), ("away-1", "Волк", true));
        var onlyAway = new EscapeBatch(("away-1", "Волк", true));
        var all = new EscapeBatch(("esc-2", "Волк", false), ("esc-9", "Волк", false), ("away-1", "Волк", true));
        var scenes = new HashSet<string>(StringComparer.Ordinal) { camp, crypt, Forest };
        var queries = new List<string>();
        bool CanLoad(string scene)
        {
            queries.Add(scene);
            return scenes.Contains(scene);
        }
        static bool SameBatch(Route.Leg leg, EscapeBatch batch) => ReferenceEquals(leg.Handoff, batch);

        var retail = new Route(false, new[] { Flag }, CanLoad);
        var devDefault = new Route(true, Array.Empty<string>(), CanLoad);
        var devMissingArgs = new Route(true, null, CanLoad);
        var devWrongArg = new Route(true, new[] { "--big-demo-forest", Flag + "=true", Flag.ToUpperInvariant() }, CanLoad);
        var enabled = new Route(true, new[] { "Sinbinder.exe", Flag, "-logFile" }, CanLoad);
        var unqueried = new Route(true, new[] { Flag }, null);

        queries.Clear();
        var retailLeg = retail.AfterRaid(camp, partial);
        Check("retail stays direct even with flag; does not query experimental scene",
            retailLeg.Scene == crypt && SameBatch(retailLeg, partial) && queries.SequenceEqual(new[] { crypt }));
        Check("dev with no flag stays direct", devDefault.AfterRaid(camp, partial).Scene == crypt);
        Check("missing argument list stays direct", devMissingArgs.AfterRaid(camp, partial).Scene == crypt);
        Check("flag prefix, case and assignment do not activate it", devWrongArg.AfterRaid(camp, partial).Scene == crypt);
        Check("legacy / no authored transfer has no proposed step", enabled.AfterRaid(camp, null).Scene == null);
        Check("raid is not a separate scene", enabled.AfterRaid("Prologue_Raid", partial).Scene == null);
        Check("wrong source / case cannot start forest", enabled.AfterRaid("prologue_camp", partial).Scene == null);
        Check("without trustworthy scene registry stay in place", unqueried.AfterRaid(camp, partial).Scene == null);
        var solo = enabled.AfterRaid(camp, empty);
        var selected = enabled.AfterRaid(camp, partial);
        var everyone = enabled.AfterRaid(camp, all);
        Check("solo escape is recorded, not legacy / unknown",
            solo.Scene == Forest && SameBatch(solo, empty) && solo.Handoff.Members.Length == 0);
        Check("partial escape enters forest", selected.Scene == Forest && SameBatch(selected, partial));
        Check("all escape enters forest", everyone.Scene == Forest && SameBatch(everyone, all));
        Check("solo forest exit preserves authenticated empty roster",
            enabled.AfterForest(Forest, solo).Scene == crypt && SameBatch(enabled.AfterForest(Forest, solo), empty));
        var onlyAwayExit = enabled.AfterForest(Forest, enabled.AfterRaid(camp, onlyAway));
        Check("solo on scene with a previously dispatched squad does not materialize them",
            onlyAwayExit.Scene == crypt && SameBatch(onlyAwayExit, onlyAway) && onlyAwayExit.Handoff.Members[0].IsAway);
        var partialExit = enabled.AfterForest(Forest, selected);
        Check("partial forest exit only points to existing crypt with the same staged object",
            partialExit.Scene == crypt && SameBatch(partialExit, partial));
        Check("partial forest exit neither merges equal display names nor clears IsAway",
            partialExit.Handoff?.Members.SequenceEqual(new[] { ("esc-9", "Волк", false), ("away-1", "Волк", true) }) == true);
        Check("all survive the pure routing boundary",
            enabled.AfterForest(Forest, everyone).Scene == crypt && SameBatch(enabled.AfterForest(Forest, everyone), all));
        Check("direct forest test launch / no accepted camp leg cannot exit as story",
            enabled.AfterForest(Forest, default).Scene == null);
        Check("short exit or already completed forest leg is not a valid forest entry",
            enabled.AfterForest(Forest, retailLeg).Scene == null && enabled.AfterForest(Forest, partialExit).Scene == null);
        Check("wrong active scene cannot spend a valid leg",
            enabled.AfterForest("Prologue_Escape", selected).Scene == null && enabled.AfterForest(camp, selected).Scene == null);
        var nextRun = new Route(true, new[] { Flag }, CanLoad);
        Check("previous-session or foreign route leg cannot unlock forest exit",
            nextRun.AfterForest(Forest, selected).Scene == null);
        Check("retail cannot consume experimental leg", retail.AfterForest(Forest, selected).Scene == null);

        scenes.Remove(Forest);
        var forestMissing = enabled.AfterRaid(camp, empty);
        Check("forest missing or disabled: accept real zero roster, use unchanged crypt target",
            forestMissing.Scene == crypt && SameBatch(forestMissing, empty));
        Check("new build with no forest remains direct for nonempty too",
            enabled.AfterRaid(camp, partial).Scene == crypt);
        scenes.Add(Forest);
        Check("same router's earlier direct leg is not a forest ticket",
            enabled.AfterForest(Forest, forestMissing).Scene == null);
        scenes.Remove(crypt);
        Check("do not enter a one-way forest without its final crypt", enabled.AfterRaid(camp, partial).Scene == null);
        Check("missing exit destination never consumes or rewrites escape batch",
            enabled.AfterForest(Forest, selected).Scene == null && SameBatch(selected, partial));
        Check("missing crypt also fails safe in direct route", retail.AfterRaid(camp, partial).Scene == null);
        scenes.Add(crypt);
        Check("same ticket still works if missing exit is restored",
            enabled.AfterForest(Forest, selected).Scene == crypt && SameBatch(enabled.AfterForest(Forest, selected), partial));
    }
#endif

    private static string Constant(string code, string name) =>
        Regex.Match(code, @"\bconst\s+string\s+" + Regex.Escape(name) + @"\s*=\s*""([^""]+)""\s*;").Groups[1].Value;

    private static bool SceneEnabled(string settings, string scene) =>
        !string.IsNullOrWhiteSpace(scene) && Regex.IsMatch(settings,
            @"(?m)^[ \t]*-[ \t]+enabled:[ \t]*1[ \t]*\r?\n[ \t]+path:[ \t]*Assets/Scenes/"
            + Regex.Escape(scene) + @"\.unity[ \t]*\r?$");

    private static void Check(string name, bool condition)
    {
        _checks++;
        if (condition) return;
        _failed++;
        Console.Error.WriteLine("FAIL " + name);
    }
}
