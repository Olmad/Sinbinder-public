using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Sinbinder.AOS;
using Sinbinder.AOS.Modules;
using Sinbinder.Core;
using Sinbinder.Gameplay;
using Sinbinder.Inventory;
using Factor = Sinbinder.AOS.Counterfactual.Factor;

internal static class CourtEvidenceChecks
{
    private static int _checks;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("COURT EVIDENCE: " + message);
        _checks++;
    }

    public static void Run()
    {
        RemovesTheActualItems();
        TestsAllVoicesIncludingLoyalty();
        ClearsOldEvidenceAndChecksTheBaseline();
        ChangesLinkedContextFieldsTogether();
        ExplainsTheRecordedVoteInBothLanguages();
        Console.WriteLine($"Soul Court evidence: {_checks} checks with production scoring and text");
    }

    private static DecisionContext Order() => new DecisionContext
    {
        HasCommand = true, CommandType = "Move", CurrentHP = 15f, MaxHP = 15f
    };

    private static InventoryItem Item(string name, SinType sin, float tendency)
        => new InventoryItem(name, "", ItemType.Shell) { TemptationSin = sin, TemptationValue = tendency };

    private static void RemovesTheActualItems()
    {
        var warrior = new Warrior("Воин", Team.Player) { Loyalty = 0f };
        warrior.Soul.Moral = MoralType.Neutral;
        var context = Order();
        var resolver = new BehaviourResolver();
        float loyaltyScale = AOSConfig.Load().LoyaltyObeySinMultiplier * new LoyaltyModule().Weight;
        warrior.Loyalty = 0.3f / loyaltyScale;
        // The game creates Pride +20 blades in LootChain.Trophy. With no foes,
        // this blade can affect neither Attack nor Flee in the actual ballot.
        var trophy = Item("Трофейный клинок", SinType.Pride, 20f);
        var trinket = Item("Подвеска", SinType.Greed, 10f);
        context.CarriedItems.AddRange(new[] { trophy, trinket });
        var votes = new List<Vote>();
        var choice = resolver.DecideDetailed(warrior, context, votes);
        Check(choice.RefusedCommand && !resolver.WouldObey(warrior, context), "equipment fixture starts with refusal");
        resolver.Weigh(warrior, context, ref choice);
        var changed = Counterfactual.Without(context, choice);
        Check(choice.Decisive == Factor.Temptation && choice.DecisiveItemName == "Подвеска"
            && choice.DecisiveAlso == Factor.None, "the actual item is named instead of the stronger irrelevant blade");
        Check(context.CarriedItems.SequenceEqual(new[] { trophy, trinket }) && changed.CarriedItems[0] == trophy
            && changed.CarriedItems[1] == null && resolver.WouldObey(warrior, changed), "only the recorded item was neutralized");
        var after = resolver.PreviewDetailed(warrior, changed, votes);
        Check(choice.Tally.TryGetScore(ActionType.ObeyCommand, out float beforeScore)
            && after.Tally.TryGetScore(ActionType.ObeyCommand, out float afterScore)
            && Math.Abs((afterScore - beforeScore) - 10f * 0.3f * AOSConfig.Load().TemptationScale) < 0.0001f,
            "the exact obedience delta matches the removed Greed term");

        var other = Item("Перстень", SinType.Greed, 10f);
        context.CarriedItems.Add(other);
        resolver.Weigh(warrior, context, ref choice);
        Check(choice.Decisive == Factor.Temptation && choice.DecisiveItemName == null
            && Counterfactual.Describe(choice) == "без влияния снаряжения", "a combined result carries no guessed item name");

        warrior.Loyalty = 0.02f / loyaltyScale;
        var helpful = Item("Скромная застёжка", SinType.Greed, -10f);
        context.CarriedItems.Add(helpful);
        Check(!resolver.WouldObey(warrior, Counterfactual.Without(context, Factor.Temptation)),
            "removing all equipment can hide the useful two-item intervention");
        resolver.Weigh(warrior, context, ref choice);
        changed = Counterfactual.Without(context, choice);
        Check(choice.Decisive == Factor.Temptation && choice.DecisiveAlso == Factor.Temptation
            && choice.DecisiveItemName == "Подвеска" && choice.DecisiveAlsoItemName == "Перстень"
            && changed.CarriedItems[3] == helpful && resolver.WouldObey(warrior, changed),
            "a proven pair names both items and preserves the helpful one");
    }

    private static void TestsAllVoicesIncludingLoyalty()
    {
        var warrior = new Warrior("Воин", Team.Player) { Loyalty = 0f };
        warrior.Soul.Moral = MoralType.Pious;
        var context = Order();
        context.NearbyEnemies = 1;
        context.IsEngaged = context.CommandLeavesFight = true;
        context.EngagedWith = 1;
        var resolver = new BehaviourResolver();
        var votes = resolver.Ballot(warrior, context);
        var modules = votes.Select(v => v.Module).Distinct().ToArray();
        var evaluated = Counterfactual.Voices(warrior.Soul.Sin).ToArray();
        Check(modules.Length == 13 && evaluated.Length == 13 && modules.ToHashSet().SetEquals(evaluated),
            "all thirteen real modules are candidates for silencing");
        Check(!resolver.WouldObey(warrior, context)
            && modules.Where(id => resolver.WouldObey(warrior, context, id)).SequenceEqual(new[] { "Loyalty" }),
            "only silencing Loyalty changes a real low-loyalty vote under engagement");
        var choice = resolver.DecideDetailed(warrior, context);
        resolver.Weigh(warrior, context, ref choice);
        Check(choice.Weighed && choice.DecisiveVoice == "Loyalty", "the real refusal explanation can name Loyalty");
    }

    private static void ClearsOldEvidenceAndChecksTheBaseline()
    {
        var context = Order();
        context.UnpaidMissions = 2;
        context.Fatigue = 0.7f;
        var decision = new Decision();
        Counterfactual.WeighFactors(context, c => c.UnpaidMissions == 0 && c.Fatigue == 0f, ref decision);
        Check(decision.Decisive == Factor.Debt && decision.DecisiveAlso == Factor.Fatigue, "pair requires both input changes");
        decision.DecisiveVoice = "Memory";
        decision.DecisiveTrait = "Другая особенность";
        Counterfactual.WeighFactors(context, c => c.UnpaidMissions == 0, ref decision);
        Check(decision.Weighed && decision.Decisive == Factor.Debt && decision.DecisiveAlso == Factor.None
            && decision.DecisiveVoice == null && decision.DecisiveTrait == null, "a second comparison clears stale causes");
        Check(!Counterfactual.WeighFactors(context, c => true, ref decision) && !decision.Weighed
            && decision.Decisive == Factor.None, "an already complying baseline provides no counterfactual cause");
        Check(Counterfactual.WeighFactors(context, c => false, ref decision) && decision.Weighed
            && decision.Decisive == Factor.None, "an inconclusive comparison records no caused-by claim");
    }

    private static void ChangesLinkedContextFieldsTogether()
    {
        var context = Order();
        var wounded = new Warrior("Союзник", Team.Player);
        context.CurrentHP = 4f;
        context.DangerLevel = 0.8f;
        context.DangerAtFullHealth = 0.3f;
        context.EngagedWith = 3;
        context.NearbyEnemies = 4;
        context.IsEngaged = context.Surrounded = true;
        context.AllyInDanger = true;
        context.TargetWarrior = wounded;
        context.RescueTargetId = wounded.Id;
        context.CommandType = "Patrol";
        context.CommandIsPatrol = context.CommandLeavesFight = true;

        var healthy = Counterfactual.Without(context, Factor.Wounds);
        Check(healthy.CurrentHP == context.MaxHP && healthy.DangerLevel == 0.3f && healthy.NearbyEnemies == 4,
            "health updates its danger term without erasing the enemies");
        var clear = Counterfactual.Without(context, Factor.Surrounded);
        Check(!clear.Surrounded && clear.IsEngaged && clear.EngagedWith == 1 && clear.NearbyEnemies == 4,
            "removing encirclement leaves the one-on-one engagement");
        var safe = Counterfactual.Without(context, Factor.AllyInDanger);
        Check(!safe.AllyInDanger && safe.RescueTargetId == null && safe.TargetWarrior == null,
            "removing rescue demand cannot leave an addressable rescue target");
        var move = Counterfactual.Without(context, Factor.Patrol);
        Check(!move.CommandIsPatrol && move.CommandType == "Move" && move.CommandLeavesFight && move.HasCommand,
            "one-way travel preserves the shared command attributes");
        Check(context.RescueTargetId == wounded.Id && context.CommandType == "Patrol" && context.CurrentHP == 4f,
            "interventions leave the live context unmodified");
    }

    private static void ExplainsTheRecordedVoteInBothLanguages()
    {
        var warrior = new Warrior("Воин", Team.Player) { Gender = Gender.Female };
        warrior.Soul.Spectra[(int)SinType.Wrath] = 65f;
        warrior.Soul.Spectra[(int)SinType.Gluttony] = 60f;
        var context = Order();
        context.NearbyLoot = context.NearbyEnemies = 1;
        context.RecentMemories = new List<MemoryRecord>
        {
            new MemoryRecord { EventType = "FoundLoot", Strength = 0.6f },
            new MemoryRecord { EventType = "MurderedMe", Strength = 0.9f }
        };
        var resolver = new BehaviourResolver();
        var profile = new DecisionProfile(warrior);
        var votes = resolver.Ballot(warrior, context);
        var withoutRecord = resolver.DecideDetailed(warrior, context.Copy());
        var withRecord = resolver.DecideDetailed(warrior, context.Copy(), new List<Vote>());
        Check(withRecord.Action == withoutRecord.Action && withRecord.Gap == withoutRecord.Gap
            && withRecord.Confidence == withoutRecord.Confidence, "recording testimony leaves the actual vote unchanged");
        Check(votes.Where(v => v.Module == "Memory" && v.Action == ActionType.Attack)
            .All(v => v.Voice == 0f && v.Evidence == VoteEvidence.None), "a hidden killer creates no testimony");

        string Line(string module, ActionType action)
        {
            var comparison = new SoulCourtBallot(new Decision { Action = action }, votes);
            return SoulCourtReasons.Reason(comparison.Votes[module], comparison.Left, comparison.Right, profile);
        }

        var loot = Line("Memory", ActionType.Loot);
        Check(loot.Contains("Я помню прежнюю добычу.") && !loot.Contains("здесь"),
            "the exact Memory contribution establishes prior loot without placing it here");
        var rest = Line("Gluttony", ActionType.Idle);
        Check(rest.Contains("стоит на месте") && !rest.Contains("сыт"), "Gluttony explains the actual preference, without invented satiety");
        Check(Line("Wrath", ActionType.Attack).Contains("В ней гнев.")
            && Line("Patience", ActionType.Attack).Contains("Ей не терпится"), "recorded wrath and impatience preserve the authored female lines");
        context.KnownMurdererInSight = true;
        votes = resolver.Ballot(warrior, context);
        Check(Line("Memory", ActionType.Attack).Contains("Её убийца на виду."), "Memory names the killer context when the real vote used it");

        foreach (var sin in Enum.GetValues<SinType>()) warrior.Soul.Spectra[(int)sin] = 65f;
        warrior.Soul.Moral = MoralType.Pious;
        warrior.Loyalty = 22f;
        context.CurrentHP = 4f;
        context.NearbyEnemies = 3;
        context.DangerLevel = 0.85f;
        votes = resolver.Ballot(warrior, context);
        profile = new DecisionProfile(warrior);
        foreach (var group in votes.GroupBy(v => v.Module))
        {
            var order = group.Single(v => v.Action == ActionType.ObeyCommand);
            var alternative = group.Where(v => v.Action != order.Action)
                .OrderByDescending(v => Math.Abs(v.Voice - order.Voice)).First();
            var described = Math.Abs(order.Voice) > Math.Abs(alternative.Voice) ? order : alternative;
            string line = Line(group.Key, alternative.Action);
            Check(line != null && line.Contains(PhraseGenerator.Doing(described.Action))
                && line.Contains(described.Voice > 0f ? "Я поддерживаю" : "Я возражаю"),
                group.Key + " links its testimony to the signed ballot weight and exact action");
        }

        string catalog = File.ReadAllText("Assets/Resources/Lang/en.txt");
        Loc.Use("en", catalog);
        try
        {
            foreach (var skill in Enum.GetValues<SinType>().SelectMany(s => SkillCatalog.For(s, 90f)
                .Concat(SkillCatalog.For(s, -90f))).Distinct())
            {
                string caption = SoulCourtReasons.Reason(new CourtVote(0f, 1f), ActionType.ObeyCommand, skill, profile);
                Check(caption.Contains(PhraseGenerator.Doing(skill)) && !caption.Contains("acts on their own")
                    && !Regex.IsMatch(caption, "[А-Яа-яЁё]"), "English Court names skill " + skill);
            }
            Check(Line("Memory", ActionType.Attack).Contains("Her killer is in sight."),
                "the translated testimony keeps both the evidence and gender");
        }
        finally { Loc.Use("ru", null); }
    }
}
