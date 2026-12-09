using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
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
        check(ui.Contains("DreamTutorialDirector.KnownKinFor(person)") &&
              ui.Contains("KnownRescueRelations.For(person)") &&
              !ui.Contains("FindObjectsByType<Warrior>") && !ui.Contains("SoulData.Kindred("),
            "UI obtains relationship evidence only from reveal projections (source wiring)");
        check(ui.Contains("var facts = KnownRelationships(who.Soul.PersonId)") &&
              ui.Contains("var fact = facts[_relationIndex]") &&
              ui.Contains("_diagramSource.text = fact.Evidence") &&
              ui.Contains("lines.Append(facts[i].Evidence)") &&
              ui.Contains("RelationListPageSize = 2") &&
              ui.Contains("outgoing ? \"→\" : \"←\""),
            "list and diagram page all shared evidence without silently making protection reciprocal");
        CheckPublishedRescue(check, root, a, b, c);
        Loc.Use("ru", null);
        check(KnownRescueRelations.Source(2, 2).Contains("текущем походном цикле") &&
              KnownRescueRelations.Source(2, 5).EndsWith("назад: 3.", StringComparison.Ordinal),
            "a relationship action is explicitly dated and not presented as a current attitude score");
        Loc.Use("en", en);
        var dream = File.ReadAllText(Path.Combine(root, "Assets/Scripts/Gameplay/DreamTutorialDirector.cs"));
        var begin = dream.IndexOf("private void RaiseFallen(", StringComparison.Ordinal);
        var end = dream.IndexOf("private void OpenSeals(", begin, StringComparison.Ordinal);
        var raise = dream.Substring(begin, end - begin);
        var reveal = raise.IndexOf("_knownKin.Reveal", StringComparison.Ordinal);
        check(raise.Contains("if (risen == null)") && reveal > raise.IndexOf("Log(_line);", StringComparison.Ordinal)
              && dream.Split(new[] { "_knownKin.Reveal(" }, StringSplitOptions.None).Length == 2,
            "production reveals the named pair only after successfully raising the guard and publishing the clue (source wiring)");
    }

    private static void CheckPublishedRescue(Action<bool, string> check, string root,
        SoulData a, SoulData b, SoulData c)
    {
        KnownRescueRelations.Forget();
        KnownRescueRelations.Publish(a, a.Name, a, a.Name, 1);
        KnownRescueRelations.Publish(a, a.Name, c, c.Name, -1);
        check(!KnownRescueRelations.For(a.PersonId).Any(),
            "invalid targets and dates do not create relationships");
        KnownRescueRelations.Publish(a, a.Name, b, b.Name, 4);
        KnownRescueRelations.Publish(a, "Старое имя", b, b.Name, 3);
        check(KnownRescueRelations.For(a.PersonId).Single().ProtectedId == b.PersonId &&
              KnownRescueRelations.For(b.PersonId).Single().GuardId == a.PersonId &&
              KnownRescueRelations.For(b.PersonId).Single().GuardName == a.Name &&
              !KnownRescueRelations.For(c.PersonId).Any(),
            "a recorded rescue is one directed fact even for identical names; an older report cannot replace it");
        KnownRescueRelations.Publish(b, b.Name, a, a.Name, 5);
        check(KnownRescueRelations.For(a.PersonId).Count() == 2 &&
              KnownRescueRelations.For(a.PersonId).First().GuardId == b.PersonId,
            "genuine reciprocal rescue is independent evidence, newest first");
        var snapshot = KnownRescueRelations.Snapshot();
        var json = JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { IncludeFields = true });
        snapshot[0].ProtectedId = c.PersonId;
        check(!KnownRescueRelations.For(c.PersonId).Any(),
            "a detached snapshot cannot alter player knowledge");
        KnownRescueRelations.Restore(JsonSerializer.Deserialize<List<SavedKnownRescue>>(json,
            new JsonSerializerOptions { IncludeFields = true }));
        check(KnownRescueRelations.For(a.PersonId).First().Sortie == 5 &&
              KnownRescueRelations.For(b.PersonId).Count() == 2,
            "saved public evidence retains its direction, participants and age on round-trip");
        KnownRescueRelations.Restore(null);
        check(!KnownRescueRelations.For(a.PersonId).Any(),
            "loading a legacy save removes current knowledge rather than inheriting it");

        var bodyguard = File.ReadAllText(Path.Combine(root, "Assets/Scripts/Gameplay/Bodyguard.cs"));
        var done = bodyguard.IndexOf("guardBody.TakeInterceptedDamage", StringComparison.Ordinal);
        var credit = bodyguard.IndexOf("RescueCredits.TryCredit", StringComparison.Ordinal);
        var write = bodyguard.IndexOf("journal.Write(KnownRescueRelations.PublishedLine", StringComparison.Ordinal);
        var expected = bodyguard.IndexOf("KnownRescueRelations.Publish(guard.Soul", StringComparison.Ordinal);
        check(done >= 0 && credit > done &&
              bodyguard.IndexOf("published = PublishKnownRescue(", StringComparison.Ordinal) > credit &&
              write > credit && expected > write &&
              bodyguard.Contains("guard.Team != Team.Player || target.Team != Team.Player"),
            "only a real committed allied interception shown in the journal adds knowledge (source wiring)");

        var save = File.ReadAllText(Path.Combine(root, "Assets/Scripts/Core/SaveSystem.cs"));
        check(save.Contains("save.KnownRescues = KnownRescueRelations.Snapshot()") &&
              save.Contains("KnownRescueRelations.Restore(save.KnownRescues)"),
            "save/load restores only captured player knowledge (source wiring)");
    }
}
