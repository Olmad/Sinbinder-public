using System;
using System.IO;
using Sinbinder.Core;

internal static class KnownDreamKinChecks
{
    internal static void Run(Action<bool, string> check, string root, string en)
    {
        var a = new SoulData("Ивар", SinType.Wrath, MoralType.Neutral, 1);
        var b = new SoulData("Ивар", SinType.Wrath, MoralType.Neutral, 1);
        var c = new SoulData("Чужой", SinType.Wrath, MoralType.Neutral, 1);
        a.SetKin("true");
        b.SetKin("true");
        c.SetKin("elsewhere");
        var facts = new KnownDreamKin();
        check(facts.For(a.PersonId).Count == 0 && facts.For(b.PersonId).Count == 0,
            "true hidden sibling is absent before the in-game reveal");
        facts.Reveal(null, b);
        facts.Reveal(a, a);
        facts.Reveal(a, c);
        check(facts.For(a.PersonId).Count == 0 && facts.For(null).Count == 0 &&
              facts.For(c.PersonId).Count == 0, "invalid, self and unrelated reveals are rejected");
        facts.Reveal(a, b);
        var knownA = facts.For(a.PersonId);
        var knownB = facts.For(b.PersonId);
        check(knownA.Count == 1 && knownA[0].PersonId == b.PersonId &&
              knownB.Count == 1 && knownB[0].PersonId == a.PersonId,
            "a narrated pair is known in both cards, even with identical displayed names");
        facts.Reveal(b, a);
        facts.Reveal(a, b);
        check(knownA.Count == 1 && knownB.Count == 1,
            "repeated revelation does not duplicate known relationships");
        check(facts.For(c.PersonId).Count == 0 && new KnownDreamKin().For(a.PersonId).Count == 0,
            "an unrelated warrior and a new dream cannot inherit the knowledge");
        Loc.Use("ru", null);
        check(knownA[0].Describe() == "брат — Ивар", "RU kin row reads as evidence not a numeric score");
        Loc.Use("en", en);
        check(knownA[0].Describe().StartsWith("brother — ", StringComparison.Ordinal),
            "EN kin row uses production localization");
        foreach (var k in new[] { "Обзор", "Отношения", "Известные отношения",
            "О родстве этого воина пока ничего не известно.", "Источник: сообщение о поднятии стража у печатей.",
            "Список связей", "Схема связей", "Родство" })
            check(Loc.Has(k), "relationship label is translated: " + k);

        var ui = File.ReadAllText(Path.Combine(root, "Assets/Scripts/UI/SelectedUnitPanelUI.cs"));
        check(ui.Contains("DreamTutorialDirector.KnownKinFor(who.Soul.PersonId)") &&
              !ui.Contains("FindObjectsByType<Warrior>") && !ui.Contains("SoulData.Kindred("),
            "UI obtains relationship evidence only from the reveal projection (source wiring)");
        check(ui.Contains("bool diagramAvailable = facts.Count == 1;") &&
              ui.Contains("_diagramRelative.text = Loc.Name(facts[0].Name)") &&
              ui.Contains("_diagramSource.text = facts[0].Describe()") &&
              ui.Contains("lines.Append(fact.Describe())") &&
              ui.Contains("Append(RelationshipSource())"),
            "list and diagram share the known fact and source; a multi-fact list is not truncated to one (source wiring)");
        var dream = File.ReadAllText(Path.Combine(root, "Assets/Scripts/Gameplay/DreamTutorialDirector.cs"));
        var begin = dream.IndexOf("private void RaiseFallen(", StringComparison.Ordinal);
        var end = dream.IndexOf("private void OpenSeals(", begin, StringComparison.Ordinal);
        var raise = dream.Substring(begin, end - begin);
        var reveal = raise.IndexOf("_knownKin.Reveal", StringComparison.Ordinal);
        check(raise.Contains("if (risen == null)") && reveal > raise.IndexOf("Log(_line);", StringComparison.Ordinal)
              && dream.Split(new[] { "_knownKin.Reveal(" }, StringSplitOptions.None).Length == 2,
            "production reveals the named pair only after successfully raising the guard and publishing the clue (source wiring)");
    }
}
