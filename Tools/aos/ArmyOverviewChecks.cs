using System;
using System.IO;
using Sinbinder.Core;
using Sinbinder.Gameplay;

internal static class ArmyOverviewChecks
{
    internal static void Run(Action<bool, string> check, string root)
    {
        check(Loc.IsSource || Loc.Has("Вышли: {0}"), "expedition party localization exists");
        check(ArmyOverviewReadout.PartyLine(null) == Loc.T("Состав не записан") &&
              ArmyOverviewReadout.PartyLine(new[] { "", null, " " }) == Loc.T("Состав не записан"),
            "missing or malformed party is not invented");
        check(ArmyOverviewReadout.PartyLine(new[] { "Edda", " ", "Edda", "Ulrich", "Ulf" }) ==
              Loc.F("Вышли: {0}", "Edda, Ulrich, Ulf"), "only recorded party, stable display order, without duplicate entries");

        var replay = new ExpeditionReplayData("Salt convoy", "Edda", new[] { "Edda", "Ulrich" });
        replay.Append(ExpeditionReplayKind.Departure, "Edda", "Left the crypt.");
        replay.Append(ExpeditionReplayKind.Loot, "Edda", "Kept the trophy.");
        check(ArmyOverviewReadout.RecordedReturn(replay) == Loc.T("Итог возвращения не записан."),
            "partial trace cannot be turned into a return");
        replay.Append(ExpeditionReplayKind.Return, "Edda", "Only Edda came back.");
        check(ArmyOverviewReadout.RecordedReturn(replay) == "Only Edda came back.",
            "return is reproduced verbatim, not inferred from the departing party");
        replay.Frames[replay.Frames.Count - 1] = null;
        check(ArmyOverviewReadout.RecordedReturn(replay) == Loc.T("Итог возвращения не записан.") &&
              ArmyOverviewReadout.RecordedReturn(null) == Loc.T("Итог возвращения не записан."),
            "missing or damaged return has an explicit unknown state");

        check(ArmyOverviewReadout.UpgradeStatus(true, true) == Loc.T("поставлено") &&
              ArmyOverviewReadout.UpgradeStatus(true, false) == Loc.T("поставлено") &&
              ArmyOverviewReadout.UpgradeStatus(false, true) == Loc.T("доставлено, ждёт установки") &&
              ArmyOverviewReadout.UpgradeStatus(false, false) == Loc.T("ещё не доставлено"),
            "upgrade display separates missing, brought and installed states");

        Satchel.Forget();
        check(ArmyOverviewReadout.FilledJars() == 0, "empty jars do not count as carried souls");
        var soul = new SoulData("Edda", SinType.Wrath, MoralType.Neutral, 1, 40f);
        check(Satchel.Fill(0, soul, SoulQuality.Shock) && ArmyOverviewReadout.FilledJars() == 1,
            "filled jar counted exactly once");
        Satchel.TakeSoul(0);
        check(ArmyOverviewReadout.FilledJars() == 0 && Satchel.Jars == Satchel.StartingJars,
            "taking the soul leaves the jar but removes the occupied count");
        Satchel.Forget();

        var gear = Read(root, "UI/GearPanel.cs");
        check(gear.Contains("skill != null && skill.Known") &&
              gear.Contains("null, warriorRowHeight);") &&
              !gear.Contains("skill.Ask(") &&
              gear.Contains("_near && store != null ? () => TakeBack(shown, item)") &&
              gear.Contains("_near ? () => HandOver(shown, item)"),
            "gear lists only discovered skills and does not add a remote action (source wiring)");
        check(gear.Contains("store.Count, store.MaxSlots"), "bag capacity uses the real inventory (source wiring)");
        var mission = Read(root, "UI/MissionMapUI.cs");
        check(mission.Contains("ArmyOverviewReadout.PartyLine(journey.Party)") &&
              mission.Contains("ArmyOverviewReadout.RecordedReturn(replay)") &&
              mission.Contains("ExpeditionReplayViewer.Open(replay)"),
            "mission and archive read the active journey and the existing replay (source wiring)");
        var roster = Read(root, "UI/SelectedUnitPanelUI.KnownRoster.cs");
        check(roster.Contains("Crypt.CryptUpgrades.Installed(upgrade)") &&
              roster.Contains("Crypt.CryptUpgrades.Brought(upgrade)") &&
              !roster.Contains("Crypt.CryptUpgrades.Install(") &&
              roster.Contains("PersonalExpedition.Active || Lords.Active"),
            "crypt status uses actual progression and is not a remote installation (source wiring)");
        var panel = Read(root, "UI/SelectedUnitPanelUI.cs");
        check(panel.Contains("ArmyOverviewReadout.FilledJars(), Satchel.Jars") &&
              panel.Contains("Crypt.CryptHands.HasSoul"),
            "readout distinguishes jar storage from the player's hands (source wiring)");

        foreach (var key in new[] { "Известный навык: {0}", "Готов к применению", "Пока не готов",
            "В мешке · занято {0} из {1}", "Сума: {0} из {1} банок занято · кошель",
            "Душа в руке", "Улучшения склепа", "Установка только у гнезда в склепе.",
            "поставлено", "доставлено, ждёт установки", "ещё не доставлено",
            "Состав не записан", "Вышли: {0}", "Итог возвращения не записан.",
            "Архив походов", "Завершённых походов с записью пока нет." })
            check(Loc.Has(key), "army overview key translated: " + key);
    }

    private static string Read(string root, string file)
        => File.ReadAllText(Path.Combine(root, "Assets/Scripts", file));
}
