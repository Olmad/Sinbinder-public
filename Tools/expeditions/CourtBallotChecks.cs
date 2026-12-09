using System;
using System.Collections.Generic;
using System.Linq;
using Sinbinder.AOS;
using Sinbinder.Core;
using Sinbinder.Gameplay;
using Sinbinder.Inventory;

internal static class CourtBallotChecks
{
    private static int _checks;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("SOUL COURT: " + message);
        _checks++;
    }

    public static void Run()
    {
        ComparesTwoLeadersAndDistinguishesNeutralVotes();
        RecordsTheResolvedScoresAndAnIndependentProfile();
        PreviewsTheRealDecisionWithoutRecordingIt();
        Console.WriteLine($"Soul Court: {_checks} checks with production scoring and scales");
    }

    private static void ComparesTwoLeadersAndDistinguishesNeutralVotes()
    {
        var decision = new Decision
        {
            Action = ActionType.Idle,
            Hesitated = true,
            TopContender = ActionType.Attack,
            RunnerUp = ActionType.Flee
        };
        var ballot = new SoulCourtBallot(decision, new[]
        {
            new Vote("Fear", ActionType.Attack, 30f),
            new Vote("Fear", ActionType.Flee, 30f),
            new Vote("Loyalty", ActionType.ObeyCommand, 20f),
            new Vote("Wrath", ActionType.Attack, 1.9f),
            new Vote("Sloth", ActionType.Flee, 0f),
            new Vote("Pride", ActionType.Attack, 20f),
            new Vote("Pride", ActionType.Flee, 21f)
        });
        Check(ballot.Left == ActionType.Attack && ballot.Right == ActionType.Flee,
            "hesitation compares the top contenders even if neither is obedience");
        Check(ballot.Votes["Fear"].HasWeight && !ballot.Votes["Fear"].HasPreference,
            "equal nonzero weights are not silence");
        Check(ballot.Votes["Loyalty"].HasOtherWeight && !ballot.Votes["Loyalty"].HasWeight,
            "the proposed order may be a third candidate");
        Check(!ballot.Votes["Sloth"].HasWeight && !ballot.Votes["Sloth"].HasOtherWeight,
            "a zero vote remains silent");
        Check(ballot.Votes["Wrath"].HasPreference && ballot.Votes["Wrath"].Net < 0f,
            "a quiet difference still contributes and has a side");
        Check(Math.Abs(ballot.Margin + 0.9f) < 0.0001f, "small votes and tied votes produce the actual margin");
    }

    private static void RecordsTheResolvedScoresAndAnIndependentProfile()
    {
        var warrior = new Warrior("Историческое имя", Team.Player) { Loyalty = 12f, Gender = Gender.Female };
        warrior.Soul.Sin = SinType.Greed;
        warrior.Soul.Spectra[(int)SinType.Greed] = -37f;
        warrior.Soul.Moral = MoralType.Vicious;
        var context = new DecisionContext
        {
            HasCommand = true, CommandType = "Move", NearbyEnemies = 1, CurrentHP = 15f, MaxHP = 15f
        };
        context.CarriedItems.Add(new InventoryItem("Клинок", "", ItemType.Shell)
            { TemptationSin = SinType.Wrath, TemptationValue = 25f });
        var scratch = new List<Vote>();
        var resolver = new BehaviourResolver();
        using (SquadOrders.UseForSimulation(SquadStrategy.Balanced))
        {
            var plain = resolver.DecideDetailed(warrior, context, scratch);
            using (SquadOrders.UseForSimulation(SquadStrategy.Focused))
            {
                var changed = resolver.DecideDetailed(warrior, context, scratch);
                var tally = changed.Tally;
                var ballot = new SoulCourtBallot(changed, tally.Votes);
                Check(tally.Votes.Select(v => v.Module).Distinct().Count() == 13,
                    "strategy does not add a fourteenth voice");
                Check(tally.Votes.Select(v => v.Voice).SequenceEqual(plain.Tally.Votes.Select(v => v.Voice)),
                    "strategy changes final weights independently of the voices");
                Check(tally.Adjustments.Any(a => a.Source == ScoreSource.Strategy && a.Action == ActionType.ObeyCommand),
                    "the actual squad strategy leaves a separate score adjustment");
                Check(tally.Adjustments.Any(a => a.Source == ScoreSource.Equipment && a.Action == ActionType.Attack),
                    "the actual temptation resolver leaves an equipment adjustment");
                Check(plain.TopContender != changed.TopContender,
                    "an external adjustment can reverse the choice while the voices are identical");
                foreach (var votes in tally.Votes.GroupBy(v => v.Action))
                {
                    float reconstructed = votes.Sum(v => v.Voice)
                        + tally.Adjustments.Where(a => a.Action == votes.Key).Sum(a => a.Amount);
                    Check(tally.TryGetScore(votes.Key, out float recorded) && Math.Abs(recorded - reconstructed) < 0.001f,
                        "votes and adjustments reproduce the score for " + votes.Key);
                }
                Check(tally.TryGetScore(ballot.Left, out float left) && tally.TryGetScore(ballot.Right, out float right)
                    && ballot.Margin == right - left, "scales take their direction from the resolved weights");

                scratch.Clear();
                warrior.DisplayName = "Новое имя";
                warrior.Gender = Gender.Male;
                warrior.Soul.Moral = MoralType.Pious;
                warrior.Soul.Spectra[(int)SinType.Greed] = 90f;
                Check(tally.Votes.Count > 0, "reusing the temporary vote list cannot clear an old decision");
                Check(tally.Profile.Name == "Историческое имя" && tally.Profile.Gender == Gender.Female
                    && tally.Profile.Moral == MoralType.Vicious && tally.Profile.Get(SinType.Greed) == -37f,
                    "the historical court keeps the sign, gender and morality of the original soul");
                var reviewed = new SoulCourtBallot(changed, tally.Votes);
                Check(reviewed.Margin == ballot.Margin && reviewed.Loudest() == ballot.Loudest(),
                    "the historical scales are independent of later personality changes");
            }
        }
    }

    private static void PreviewsTheRealDecisionWithoutRecordingIt()
    {
        var warrior = new Warrior("Лучник", Team.Player) { Loyalty = 0f };
        warrior.Soul.Moral = MoralType.Vicious;
        warrior.Soul.Spectra[(int)SinType.Wrath] = 100f;
        var context = new DecisionContext
        {
            HasCommand = true, CommandType = "Attack", NearbyEnemies = 1, CurrentHP = 15f, MaxHP = 15f
        };
        var resolver = new BehaviourResolver();
        var scratch = new List<Vote>();
        using (SquadOrders.UseForSimulation(SquadStrategy.Aggressive))
        {
            int before = AOSStats.Recorded;
            var preview = resolver.PreviewDetailed(warrior, context, scratch);
            Check(AOSStats.Recorded == before, "hover does not record a decision");
            var actual = resolver.DecideDetailed(warrior, context, scratch);
            Check(AOSStats.Recorded == before + 1, "only the real vote is recorded in statistics");
            Check(preview.Action == actual.Action && preview.RunnerUp == actual.RunnerUp
                && preview.Gap == actual.Gap && preview.Confidence == actual.Confidence,
                "the preview and normal decision rank the same adjusted candidates");
            Check(Classify(preview, context) == SoulCourtVerdictKind.IndependentMatch,
                "an independently selected attack under an attack order is not obedience");
            context.CommandType = "Move";
            var refusal = resolver.PreviewDetailed(warrior, context, scratch);
            Check(Classify(refusal, context) == SoulCourtVerdictKind.Refused,
                "the same attack under a move order is a refusal");
        }
        using (SquadOrders.UseForSimulation(SquadStrategy.Focused))
        {
            context.NearbyEnemies = 0;
            warrior.Loyalty = 85f;
            Sinbinder.Dev.CaptureMode.NextRefusal = true;
            var obedience = resolver.PreviewDetailed(warrior, context, scratch);
            Check(Classify(obedience, context) == SoulCourtVerdictKind.Obeyed && Sinbinder.Dev.CaptureMode.NextRefusal,
                "hover projects obedience without consuming the debug capture that could suppress it");
            var capture = resolver.DecideDetailed(warrior, context, scratch);
            Check(!Sinbinder.Dev.CaptureMode.NextRefusal && capture.Tally.Adjustments.Any(a => a.Source == ScoreSource.CaptureMode),
                "a real debug capture records its separate adjustment");

            context.NearbyEnemies = 1;
            bool sawHesitation = false;
            for (int loyalty = 0; loyalty <= 100; loyalty++)
            {
                warrior.Loyalty = loyalty;
                var nearTie = resolver.PreviewDetailed(warrior, context, scratch);
                if (!nearTie.Hesitated || nearTie.Gap == 0f) continue;
                var ballot = new SoulCourtBallot(nearTie, nearTie.Tally.Votes);
                sawHesitation = Classify(nearTie, context) == SoulCourtVerdictKind.Hesitated
                    && ballot.Left == nearTie.TopContender && ballot.Right == nearTie.RunnerUp;
                break;
            }
            Check(sawHesitation, "a small nonzero gap projects hesitation with both contenders");
        }
    }

    private static SoulCourtVerdictKind Classify(Decision decision, DecisionContext context)
        => SoulCourtVerdict.Classify(context.HasCommand, context.SatisfiedBy(decision.Action),
            decision.Action == ActionType.ObeyCommand, decision.Hesitated, decision.RefusedCommand);
}
