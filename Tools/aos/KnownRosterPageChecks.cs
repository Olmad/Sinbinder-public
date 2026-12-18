using System;
using System.Collections.Generic;
using System.IO;
using Sinbinder.Core;

internal static class KnownRosterPageChecks
{
    internal static void Run(Action<bool, string> check, string root)
    {
        var input = new List<KnownRosterPage.Entry>();
        for (var i = 0; i < 15; i++)
            input.Add(new KnownRosterPage.Entry("stable-" + i, "Named warrior", "Shell", i == 2));
        input.Add(new KnownRosterPage.Entry("stable-2", "Later duplicate", "Other shell", false));
        var rows = KnownRosterPage.DistinctEntries(input);
        check(rows.Count == 15 && rows[14].Id == "stable-14" && rows[2].Away,
            "15 warriors are reachable in entry order, same names preserved, duplicate stable IDs dropped");
        check(KnownRosterPage.Count(3) == 1 && KnownRosterPage.Count(6) == 2 &&
              KnownRosterPage.Count(15) == 4 && KnownRosterPage.Clamp(7, 15) == 3,
            "3, 6 and 15 roster sizes use accessible page endpoints");
        check(KnownRosterPage.Count(0) == 1 && KnownRosterPage.Clamp(7, 0) == 0 &&
              KnownRosterPage.Clamp(-1, 15) == 0 && KnownRosterPage.Clamp(3, 2) == 0,
            "empty and shrinking rosters cannot leave an invalid page selected");
        var legacy = KnownRosterPage.DistinctEntries(new[] {
            new KnownRosterPage.Entry(null, "Same name", "", false),
            new KnownRosterPage.Entry("", "Same name", "", false),
            new KnownRosterPage.Entry("x", " ", "", false)
        });
        check(legacy.Count == 2, "legacy members missing IDs are not collapsed by name; nameless rows are skipped");

        var ui = File.ReadAllText(Path.Combine(root, "Assets/Scripts/UI/SelectedUnitPanelUI.KnownRoster.cs"));
        check(ui.Contains("foreach (var m in SquadRoster.Members)") &&
              !ui.Contains("RelationshipSystem") && !ui.Contains("FindObjectsByType<Warrior>") &&
              !ui.Contains("IssueCommand("),
            "roster UI reads the existing register only and does not issue orders (source wiring)");
        foreach (var k in new[] { "Мой отряд", "Состав отряда", "В реестре отряда пока нет записей.",
            " · в отъезде по записи", "По записи отряда · страница {0} из {1}", "Предыдущая", "Следующая" })
            check(Loc.Has(k), "roster label is translated: " + k);
    }
}
