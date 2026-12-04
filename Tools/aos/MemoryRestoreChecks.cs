using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Sinbinder.AOS;
using Sinbinder.Core;
using Sinbinder.Gameplay;
using UnityEngine;

internal static class MemoryRestoreChecks
{
    private static SavedMemory Row(string owner, string target, string type = "AllySavedMe")
        => new SavedMemory { Owner = owner, TargetID = target, EventType = type,
            Emotion = (int)EmotionType.Joy, Importance = 0.8f, Age = 5f, DecayRate = 0.01f };
    private static void Invoke(MemoryProcessor system, string method)
        => typeof(MemoryProcessor).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(system, null);

    internal static void Run(Action<bool, string> check, string root)
    {
        var allowed = new HashSet<string> { "incoming" };
        var replace = new HashSet<string> { "incoming", "outgoing" };
        MemoryProcessor.ForgetAll();
        MemoryProcessor.Restore(new List<SavedMemory> { Row("outgoing", "old") });
        var incoming = Row("incoming", "known");
        incoming.TargetPersonId = "person-known";
        MemoryProcessor.Restore(new[] { incoming, Row("foreign", "intruder") }, allowed, replace, true);
        incoming.TargetID = "mutated";
        var pending = MemoryProcessor.Snapshot(null);
        check(pending.Count == 1 && pending[0].Owner == "incoming" &&
              pending[0].TargetID == "known" && pending[0].TargetPersonId == "person-known",
            "second cold load drops outgoing and foreign records and detaches payload");
        pending[0].TargetID = "mutated snapshot";
        check(MemoryProcessor.Snapshot(null)[0].TargetID == "known",
            "reading cold snapshot does not mutate pending load");

        float previous = Time.time;
        Time.time = 100f;
        var system = new MemoryProcessor();
        Invoke(system, "Awake");
        try
        {
            check(system.GetMemoriesById("outgoing").Count == 0 &&
                  system.GetMemoriesById("foreign").Count == 0 &&
                  system.GetMemoriesById("incoming").Single().CreationTime == 95f &&
                  system.GetMemoriesById("incoming").Single().TargetPersonId == "person-known" &&
                  system.GetMemoriesById("incoming").Single().TargetID == "known",
                "actual memory manager installs only selected cold state");
            system.CreateMemoryById("outgoing", "Old", "", EmotionType.Joy, 0.9f);
            system.CreateMemoryById("incoming", "Future", "", EmotionType.Anger, 0.9f);
            system.CreateMemoryById("npc", "Witness", "", EmotionType.Joy, 0.9f);
            MemoryProcessor.Restore(new[] { Row("incoming", "saved") }, allowed, replace, false);
            check(system.GetMemoriesById("outgoing").Count == 0 &&
                  system.GetMemoriesById("incoming").Single().TargetID == "saved" &&
                  system.GetMemoriesById("npc").Count == 1,
                "in-place restore drops outgoing and future participant events but retains unrelated current NPC");
            MemoryProcessor.Restore(Array.Empty<SavedMemory>(), allowed, replace, false);
            check(system.GetMemoriesById("incoming").Count == 0 && system.GetMemoriesById("npc").Count == 1,
                "empty participant snapshot does not revive old memories");
            var bad = Row("incoming", "bad");
            bad.Age = float.NaN;
            MemoryProcessor.Restore(new[] { bad, Row("foreign", "bad"), Row("incoming", "fresh") }, allowed, replace, true);
            check(MemoryProcessor.Snapshot(null).Count == 1 &&
                  system.GetMemoriesById("incoming").Single().TargetID == "fresh" &&
                  system.GetMemoriesById("npc").Count == 0,
                "scene reload drops all old ledgers and ignores malformed or foreign records");

            MemoryProcessor.RegisterBodyIdentity("reused", "old-person");
            MemoryProcessor.ResetBodyIdentities();
            MemoryProcessor.RegisterBodyIdentity("reused", "new-person");
            system.CreateMemoryById("incoming", "NewEvent", "reused", EmotionType.Joy, 0.8f);
            check(MemoryProcessor.Snapshot(allowed).Single(m => m.EventType == "NewEvent").TargetPersonId == "new-person",
                "new scene does not inherit prior body identity mappings");
            // QA PR23: a conflicting body registration must not refresh an
            // already addressed historical event or assign it to the wrong soul.
            MemoryProcessor.ForgetAll();
            var historical = Row("incoming", "collision");
            historical.TargetPersonId = "person-a";
            historical.Age = 15f;
            MemoryProcessor.Restore(new List<SavedMemory> { historical });
            MemoryProcessor.RegisterBodyIdentity("collision", "person-a");
            MemoryProcessor.RegisterBodyIdentity("collision", "person-b");
            system.CreateMemoryById("incoming", historical.EventType, "collision", EmotionType.Joy, 0.9f);
            var afterConflict = MemoryProcessor.Snapshot(allowed);
            check(afterConflict.Count == 1 && afterConflict[0].TargetPersonId == "person-a" &&
                  afterConflict[0].Age == 15f && afterConflict[0].Importance == 0.8f,
                "ambiguous body address cannot refresh or create a targeted historical memory");

            // Both directions of known/unknown matching must fail closed,
            // including an old save without TargetPersonId.
            MemoryProcessor.ResetBodyIdentities();
            system.CreateMemoryById("incoming", historical.EventType, "collision", EmotionType.Joy, 0.9f);
            check(MemoryProcessor.Snapshot(allowed).Count == 2 &&
                  MemoryProcessor.Snapshot(allowed).Single(m => m.TargetPersonId == "person-a").Age == 15f,
                "unknown current address cannot refresh a known person");
            MemoryProcessor.RegisterBodyIdentity("collision", "person-b");
            system.CreateMemoryById("incoming", historical.EventType, "collision", EmotionType.Joy, 0.7f);
            check(MemoryProcessor.Snapshot(allowed).Count == 3 &&
                  MemoryProcessor.Snapshot(allowed).Single(m => string.IsNullOrEmpty(m.TargetPersonId)).Importance == 0.9f &&
                  MemoryProcessor.Snapshot(allowed).Single(m => m.TargetPersonId == "person-b").Importance == 0.7f,
                "known person cannot inherit a legacy memory merely by sharing its body address");

            check(!system.HasVividMemoryOf("incoming", historical.EventType, "missing") &&
                  !system.HasVividMemoryOf("incoming", historical.EventType, "") &&
                  !system.HasVividMemoryOf("missing", historical.EventType, "collision") &&
                  !system.HasVividMemoryOf("incoming", "WrongEvent", "collision"),
                "consequence notice cannot invent a memory or confuse its participant or event");
            check(system.HasVividMemoryOf("incoming", historical.EventType, "collision"),
                "known matching vivid memory permits a consequence notice");
            MemoryProcessor.RegisterBodyIdentity("collision", "third-person");
            check(!system.HasVividMemoryOf("incoming", historical.EventType, "collision"),
                "ambiguous body never permits a consequence notice");
            system.CreateMemoryById("incoming", "Faded", "faded-target", EmotionType.Joy, 0f);
            check(!system.HasVividMemoryOf("incoming", "Faded", "faded-target"),
                "faded memory is not described as active");
            system.CreateMemoryById("incoming", "AllySavedMe", "legacy-rescuer", EmotionType.Joy, 0.9f);
            check(system.HasVividMemoryOf("incoming", "AllySavedMe", "legacy-rescuer"),
                "real legacy rescue memory is visible");

            // Positive controls: legacy repetition remains valid, and known
            // identity is recognized across bodies, with normal recency update.
            system.CreateMemoryById("incoming", "LegacyRepeat", "legacy-only", EmotionType.Joy, 0.6f);
            system.CreateMemoryById("incoming", "LegacyRepeat", "legacy-only", EmotionType.Joy, 0.8f);
            check(MemoryProcessor.Snapshot(allowed).Single(m => m.EventType == "LegacyRepeat").Importance == 0.8f,
                "two unknown legacy addresses still match on their body key");
            MemoryProcessor.RegisterBodyIdentity("new-a", "person-a");
            system.CreateMemoryById("incoming", historical.EventType, "new-a", EmotionType.Joy, 0.95f);
            var renewed = MemoryProcessor.Snapshot(allowed).Single(m => m.TargetPersonId == "person-a");
            check(renewed.Age == 0f && renewed.Importance == 0.95f && renewed.TargetID == "collision",
                "same known person in another body refreshes the original event without rewriting history");

            // A current projection may not point a known person's old
            // memory at a different present person, or an ambiguous live body.
            var live = renewed.ToLive(Time.time);
            var absent = MemoryRecord.UniqueLivingBodies(new[]
            {
                new KeyValuePair<string, string>("person-b", "collision")
            });
            check(live.ProjectTarget(absent).TargetID == "" && live.TargetID == "collision",
                "absent person cannot project onto reused historical body");
            var shared = MemoryRecord.UniqueLivingBodies(new[]
            {
                new KeyValuePair<string, string>("person-a", "shared"),
                new KeyValuePair<string, string>("person-b", "shared"),
                new KeyValuePair<string, string>("person-a", "shared")
            });
            check(live.ProjectTarget(shared).TargetID == "" && shared["person-b"] == null,
                "two live people sharing one body cannot project to an arbitrary target");
            var returned = MemoryRecord.UniqueLivingBodies(new[]
            {
                new KeyValuePair<string, string>("person-a", "new-a"),
                new KeyValuePair<string, string>("person-b", "collision")
            });
            check(live.ProjectTarget(returned).TargetID == "new-a" && live.TargetID == "collision",
                "unique returning person resolves to current body while original memory remains intact");

            var pairRecords = new[] {
                new MemoryRecord { TargetID = "b", TargetPersonId = "p", EventType = "AllySavedMe",
                    Emotion = EmotionType.Joy, Importance = 0.9f, CreationTime = 10f },
                new MemoryRecord { TargetID = "b", TargetPersonId = "p", EventType = "AllyBetrayedMe",
                    Emotion = EmotionType.Anger, Importance = 1f, CreationTime = 10f },
                new MemoryRecord { TargetID = "other", TargetPersonId = "other", EventType = "AllySavedMe",
                    Emotion = EmotionType.Joy, Importance = 1f, CreationTime = 10f }
            };
            var known = RelationshipSystem.ReadKnownPair(pairRecords, "b", "p", 10f);
            check(known.Score < 0f && known.Positive.Count == 1 && known.Negative.Count == 1 &&
                !known.Ambiguous, "known pair preserves conflicting memories and actual signed aggregate");
            var stranger = RelationshipSystem.ReadKnownPair(pairRecords, "missing", "missing", 10f);
            check(stranger.Score == 0f && stranger.Positive.Count == 0 && stranger.Negative.Count == 0,
                "unrelated person has no invented history");
            var collision = RelationshipSystem.ReadKnownPair(pairRecords, "b", "different", 10f);
            check(collision.Ambiguous && collision.Score == null && collision.Positive.Count == 0,
                "reused body cannot identify a remembered person");
            pairRecords[2].TargetID = "b"; pairRecords[2].TargetPersonId = null;
            var legacy = RelationshipSystem.ReadKnownPair(pairRecords, "b", "p", 10f);
            check(legacy.Ambiguous && legacy.Score == null && legacy.Positive.Count == 1,
                "legacy memory does not silently contaminate known identity or aggregate");
            check(RelationshipSystem.ReadKnownPair(pairRecords, "b", "", 10f).Score == null,
                "missing stable identity gives unknown, not neutral");
            // Actual RelationshipSystem reads the actual stored memory. A
            // rescue changes one directed relationship, not automatically
            // its reverse; a second identical event at the same time does
            // not manufacture a second change.
            var relation = new RelationshipSystem(system);
            Loc.Use("ru", null);
            float? before = relation.ReadForNotice("notice-owner", "notice-target");
            system.CreateMemoryById("notice-owner", "AllySavedMe", "notice-target", EmotionType.Joy, 0.9f);
            float? after = relation.ReadForNotice("notice-owner", "notice-target");
            check(before == 0f && after > before &&
                RelationshipSystem.DescribeChange("Ивар", "Карган", before, after) ==
                "Ивар: отношение к воину Карган улучшилось.",
                "real rescue memory improves directed relation and explains it in RU");
            check(RelationshipSystem.DescribeCurrent("Карган", after) ==
                "Воспоминания о воине Карган в сумме положительные." &&
                RelationshipSystem.DescribeCurrent("Ивар", relation.ReadForNotice("notice-target", "notice-owner")) == "",
                "current remembered attitude is directed and does not fabricate reciprocity");
            check(relation.ReadForNotice("notice-target", "notice-owner") == 0f &&
                relation.ReadForNotice("notice-owner", "stranger") == 0f,
                "rescue notice must not invent reciprocal or unrelated relation change");
            system.CreateMemoryById("notice-owner", "AllySavedMe", "notice-target", EmotionType.Joy, 0.9f);
            check(RelationshipSystem.DescribeChange("Ивар", "Карган", after,
                relation.ReadForNotice("notice-owner", "notice-target")) == "",
                "same-time identical rescue does not falsely announce another change");
            system.CreateMemoryById("notice-owner", "AllyBetrayedMe", "notice-target", EmotionType.Anger, 1f);
            float? betrayed = relation.ReadForNotice("notice-owner", "notice-target");
            check(RelationshipSystem.DescribeCurrent("Карган", betrayed) == "Воспоминания о воине Карган в сумме отрицательные." &&
                RelationshipSystem.DescribeCurrent("Карган", null) == "" && RelationshipSystem.DescribeCurrent("Карган", float.NaN) == "",
                "actual negative remembered attitude, unknown or invalid data hidden");
            check(betrayed < after && RelationshipSystem.DescribeChange("Ивар", "Карган", after, betrayed) ==
                "Ивар: отношение к воину Карган ухудшилось.",
                "real betrayal memory worsens directed relation and explains it in RU");
            check(new RelationshipSystem(null).ReadForNotice("owner", "target") == null &&
                relation.ReadForNotice("owner", "") == null && relation.ReadForNotice("owner", "owner") == null &&
                RelationshipSystem.DescribeChange("A", "B", null, 1f) == "" &&
                RelationshipSystem.DescribeChange("A", "B", float.NaN, 1f) == "" &&
                RelationshipSystem.DescribeChange("A", "B", 1f, float.PositiveInfinity) == "",
                "missing or invalid relation data never becomes a player-facing claim");
            Loc.Use("en", File.ReadAllText(Path.Combine(root, "Assets/Resources/Lang/en.txt")));
            check(RelationshipSystem.DescribeChange("Ivar", "Kargan", before, after) ==
                "Ivar: feels more positively toward Kargan." &&
                RelationshipSystem.DescribeChange("Ivar", "Kargan", after, betrayed) ==
                "Ivar: feels more negatively toward Kargan.",
                "actual English catalog explains both directions without numbers");

            // Real memory ledger, real dialogue formatter: no extra story
            // state or synthetic memory. Strongest means absolute strength.
            Loc.Use("ru", null);
            system.CreateMemoryById("talk-owner", "AllySavedMe", "rescuer", EmotionType.Joy, 0.7f);
            system.CreateMemoryById("talk-owner", "UnknownEvent", "stranger", EmotionType.Anger, 1f);
            var social = system.GetMemoriesById("talk-owner");
            check(MemoryRecord.DescribeStrongestSocial(social, Time.time, _ => "Карган") ==
                "Помню, кто мне помог: Карган.", "dialogue exposes actual strongest supported memory");
            check(MemoryRecord.DescribeStrongestSocial(social, Time.time, _ => null) ==
                "Помню, как мне помогли.", "unresolved person is not misnamed");
            system.CreateMemoryById("talk-owner", "AllyBetrayedMe", "traitor", EmotionType.Anger, 0.9f);
            social = system.GetMemoriesById("talk-owner");
            check(MemoryRecord.DescribeStrongestSocial(social, Time.time, row => row.TargetID) ==
                "Помню, кто меня предал: traitor.", "negative memory competes by magnitude");
            check(MemoryRecord.DescribeStrongestSocial(social, Time.time + 100000f, _ => "wrong") == "" &&
                MemoryRecord.DescribeStrongestSocial(null, Time.time, _ => "wrong") == "",
                "forgotten or absent memories never generate a story");
            var untouched = MemoryProcessor.Snapshot(null).Count;
            MemoryRecord.DescribeStrongestSocial(social, Time.time, _ => "Карган");
            check(MemoryProcessor.Snapshot(null).Count == untouched, "repeated questions do not create memories");
            Loc.Use("en", File.ReadAllText(Path.Combine(root, "Assets/Resources/Lang/en.txt")));
            check(MemoryRecord.DescribeStrongestSocial(social, Time.time, _ => "Kargan") ==
                "I remember who betrayed me: Kargan.", "social memory dialogue translates through actual catalog");

            MemoryProcessor.ForgetAll();
            check(MemoryProcessor.Snapshot(null).Count == 0, "new game discards every accumulated memory");
        }
        finally
        {
            MemoryProcessor.ForgetAll();
            Invoke(system, "OnDestroy");
            Time.time = previous;
        }

        string save = File.ReadAllText(Path.Combine(root, "Assets/Scripts/Core/SaveSystem.cs"));
        int arrival = save.IndexOf("RestoreMemories(restored, null, null, resetAll: true);", StringComparison.Ordinal);
        int checkpoint = save.IndexOf("MarkCheckpoint(scene.name, scene", StringComparison.Ordinal);
        check(arrival >= 0 && checkpoint > arrival &&
              save.Contains("RestoreMemories(save, previousEmotionOwners, emotionOwnerIds, resetAll: !keepScene);") &&
              save.Contains("replace.UnionWith(previousOwners);") &&
              save.Contains("!owners.Contains(owner)"),
            "save wiring filters incoming owners, replaces outgoing and incoming ledgers and repeats reset on arrival");
        check(save.Contains("save.HasAosEmotions = true;") &&
              save.Contains("if (save.HasAosEmotions || save.AosEmotions?.Count > 0)") &&
              save.Contains("Sinbinder.AOS.EmotionSystem.ForgetAll();"),
            "modern empty emotion snapshot wins over legacy and scene reset discards old emotions (source)");
    }
}
