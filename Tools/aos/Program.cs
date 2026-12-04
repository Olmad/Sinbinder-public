using System;
using System.IO;
using Sinbinder.AOS;

internal static class Program
{
    private static int _passed;

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException("FAIL: " + description);
        _passed++;
        Console.WriteLine("PASS: " + description);
    }

    private static void Contains(string file, string needle, string description)
    {
        // \r\n из git autocrlf на Windows — тот же код; сверяем по \n.
        Check(File.ReadAllText(file).Replace("\r\n", "\n").Contains(needle), description);
    }

    private static int Main(string[] args)
    {
        Check(ExecutionJournal.LootEffect(0, false) == ObservedEffect.None &&
              ExecutionJournal.LootEffect(-1, false) == ObservedEffect.None &&
              ExecutionJournal.LootEffect(3, false) == ObservedEffect.GoldCollected &&
              ExecutionJournal.LootEffect(0, true) == ObservedEffect.EquipmentCollected &&
              ExecutionJournal.LootEffect(3, true) == ObservedEffect.MixedLootCollected,
            "journal and receipt classify only actually accepted loot");
        Check(ExecutionJournal.FollowLatest(true, false, 1f) &&
              ExecutionJournal.FollowLatest(false, true, 0.6f) &&
              ExecutionJournal.FollowLatest(false, false, 0.02f) &&
              !ExecutionJournal.FollowLatest(false, false, 0.6f) &&
              !ExecutionJournal.FollowLatest(false, false, float.NaN) &&
              !ExecutionJournal.FollowLatest(false, false, float.PositiveInfinity),
            "journal follows the live edge only, preserving deliberate upward reading");
        var choices = new ChoiceEpisodeHistory<ActionType>();
        var firstChoice = choices.Record(1, true, true, ActionType.SaveAlly, false);
        firstChoice.Describe("save", "original reason");
        Check(choices.Record(2, true, true, ActionType.SaveAlly, false) == null &&
              choices.Entries.Count == 1, "repeat autonomous ticks are one episode");
        choices.Record(3, false, true, ActionType.SaveAlly, false);
        var secondChoice = choices.Record(4, true, true, ActionType.SaveAlly, false);
        secondChoice.Describe("save again", "new reason");
        choices.Observe(2, ObservedEffect.InterceptedHit);
        choices.Observe(3, ObservedEffect.GoldCollected);
        choices.Observe(0, ObservedEffect.DamageApplied);
        Check(firstChoice.Effect == ObservedEffect.InterceptedHit &&
              secondChoice.Effect == ObservedEffect.None &&
              firstChoice.Reason == "original reason", "delayed effect belongs to exact prior episode, not command or unknown token");
        choices.Record(5, true, false, ActionType.Idle, false);
        Check(choices.Record(6, true, true, ActionType.SaveAlly, false) != null &&
              choices.Entries.Count == 3, "ordinary idle ends episode without adding an entry");
        Check(choices.Record(7, true, true, ActionType.Idle, true) != null, "autonomous hesitation is significant");
        choices.BreakContinuity();
        Check(choices.Record(8, true, true, ActionType.Idle, true) != null, "team continuity break prevents merging");
        for (ulong n = 9; n < 40; n++)
            choices.Record(n, true, true, n % 2 == 0 ? ActionType.Attack : ActionType.Loot, false);
        Check(choices.Entries.Count == ChoiceEpisodeHistory<ActionType>.Capacity &&
              choices.Entries[0].Action == ActionType.Loot, "history is bounded and newest first");
        choices.Observe(1, ObservedEffect.GoldCollected);
        Check(choices.Entries[0].Effect == ObservedEffect.None, "evicted result cannot migrate");
        var split = new ChoiceEpisodeHistory<ActionType>();
        var early = split.Record(1, true, true, ActionType.SaveAlly, false, 10u);
        split.RecordAttempt(1, ExecutionAttempt.MoveRequested);
        var later = split.Record(2, true, true, ActionType.SaveAlly, false, 12u);
        split.RecordAttempt(1, ExecutionAttempt.ProtectionSet);
        split.RecordAttempt(0, ExecutionAttempt.LootCollected);
        Check(later != null && early.Attempt == ExecutionAttempt.MoveRequested &&
              later.Attempt == ExecutionAttempt.None, "new command revision splits episodes and stale/unknown attempts cannot migrate");
        split.RecordAttempt(2, ExecutionAttempt.NoTarget);
        Check(later.Attempt == ExecutionAttempt.NoTarget && later.Effect == ObservedEffect.None,
            "attempt without actual effect does not fabricate outcome");
        split.Observe(1, ObservedEffect.InterceptedHit);
        Check(early.Effect == ObservedEffect.InterceptedHit && later.Effect == ObservedEffect.None,
            "delayed effect still reaches old exact episode after command revision changes");
        var end = new OrderEndObservation();
        Check(end.Read(1u, false) == OrderEnd.None, "no fabricated order ending");
        Check(OrderEndObservation.Movement(true, true) == OrderEnd.ReachedPoint &&
              OrderEndObservation.Movement(false, true) == OrderEnd.NoPassage &&
              OrderEndObservation.Movement(false, false) == OrderEnd.StoppedShort,
            "arrival, blocked passage and short stop remain separate");
        end.Record(10u, OrderEnd.ReachedPoint);
        Check(end.Read(10u, true) == OrderEnd.None && end.Read(11u, false) == OrderEnd.ReachedPoint,
            "order receipt visible only after its clear");
        Check(end.Read(12u, true) == OrderEnd.None && end.Read(13u, false) == OrderEnd.None,
            "new order or subsequent cancellation cannot reuse old completion");
        end.Record(uint.MaxValue, OrderEnd.TargetUnavailable);
        Check(end.Read(0u, false) == OrderEnd.TargetUnavailable, "revision wrap retains exact cleared order");
        var observation = new ExecutionObservation<ActionType>();
        Check(observation.Current(1u, ActionType.SaveAlly) == ExecutionAttempt.None &&
              observation.LastEffect == ObservedEffect.None, "no fabricated attempt or result before voting");
        observation.Begin(1u, ActionType.SaveAlly);
        observation.Attempt(1u, ActionType.SaveAlly, ExecutionAttempt.ProtectionSet);
        Check(observation.Current(1u, ActionType.SaveAlly) == ExecutionAttempt.ProtectionSet &&
              observation.LastEffect == ObservedEffect.None, "protection request is not a rescue");
        observation.Observe(ObservedEffect.InterceptedHit);
        observation.Begin(2u, ActionType.Attack);
        observation.Attempt(1u, ActionType.SaveAlly, ExecutionAttempt.ProtectionSet);
        observation.Attempt(2u, ActionType.Loot, ExecutionAttempt.LootCollected);
        Check(observation.Current(2u, ActionType.Attack) == ExecutionAttempt.None &&
              observation.LastEffect == ObservedEffect.InterceptedHit, "stale and fallback attempts cannot impersonate current vote");
        observation.Attempt(2u, ActionType.Attack, ExecutionAttempt.AttackRequested);
        Check(observation.Current(3u, ActionType.Attack) == ExecutionAttempt.None &&
              observation.LastEffect == ObservedEffect.InterceptedHit, "new order hides old attempt but not factual effect");
        observation.Observe(ObservedEffect.DamageApplied);
        observation.Observe(ObservedEffect.None);
        Check(observation.LastEffect == ObservedEffect.DamageApplied, "actual delayed damage updates factual effect only");
        observation.Begin(3u, ActionType.Loot);
        observation.Attempt(3u, ActionType.Loot, ExecutionAttempt.LootRejected);
        Check(observation.LastEffect == ObservedEffect.DamageApplied, "refused loot cannot fabricate receipt");
        observation.Attempt(3u, ActionType.Loot, ExecutionAttempt.LootCollected);
        observation.Observe(ObservedEffect.MixedLootCollected);
        Check(observation.Current(3u, ActionType.Loot) == ExecutionAttempt.LootCollected &&
              observation.LastEffect == ObservedEffect.MixedLootCollected, "successful transfer records current attempt and factual effect");
        observation.Begin(3u, ActionType.Loot);
        Check(observation.Current(3u, ActionType.Loot) == ExecutionAttempt.None &&
              observation.LastEffect == ObservedEffect.MixedLootCollected, "new vote resets attempt even with same action and revision");

        var linked = new ExecutionObservation<ActionType>();
        linked.Begin(4u, ActionType.SaveAlly);
        ulong rescueToken = linked.VoteToken(4u, ActionType.SaveAlly);
        Check(rescueToken != 0 && linked.VoteToken(5u, ActionType.SaveAlly) == 0 &&
              linked.VoteToken(4u, ActionType.Attack) == 0, "only exact current action and revision exposes a token");
        linked.Begin(4u, ActionType.SaveAlly);
        linked.Observe(ObservedEffect.InterceptedHit, rescueToken);
        Check(linked.LastEffectVote == rescueToken && !linked.IsEffectFor(4u, ActionType.SaveAlly),
            "delayed interception keeps original vote even if next vote has same action and revision");
        linked.Begin(5u, ActionType.Loot);
        linked.Observe(ObservedEffect.GoldCollected, linked.VoteToken(5u, ActionType.Loot));
        Check(linked.IsEffectFor(5u, ActionType.Loot) && !linked.IsEffectFor(6u, ActionType.Loot),
            "accepted synchronous loot is linked to exact vote, not later order");
        linked.Observe(ObservedEffect.DamageApplied);
        Check(linked.LastEffectVote == 0 && !linked.IsEffectFor(5u, ActionType.Loot),
            "unattributed damage is not linked to the latest vote");
        linked.Observe(ObservedEffect.DamageApplied, ulong.MaxValue);
        Check(linked.LastEffectVote == 0, "future invented token is ignored");

        // Exercise the same bounded order review history used by the live wrapper.
        var history = new OrderReviewHistory<string>();
        Check(!history.TryGet(false, 0u, out _, out _), "no invented historical order");
        history.Record(false, 0u, "idle");
        Check(!history.TryGet(false, 0u, out _, out _), "autonomous vote cannot create order review");
        history.Record(true, 3u, "refused");
        Check(history.TryGet(true, 3u, out var review, out bool historical) &&
              review == "refused" && !historical, "active order uses recorded vote");
        history.Record(false, 4u, "idle after order");
        Check(history.TryGet(false, 4u, out review, out historical) &&
              review == "refused" && historical, "autonomous tick preserves previous order");
        Check(history.TryGet(true, 5u, out review, out historical) &&
              review == "refused" && historical, "pending new order cannot masquerade as previous verdict");
        history.Record(true, 5u, null);
        Check(history.TryGet(true, 5u, out review, out historical) &&
              review == "refused" && historical, "missing ballot does not erase last real order");
        history.Record(true, 5u, "obeyed");
        Check(history.TryGet(true, 5u, out review, out historical) &&
              review == "obeyed" && !historical, "new actual vote replaces previous record");
        history.Record(true, 5u, "hesitated");
        Check(history.TryGet(true, 5u, out review, out historical) &&
              review == "hesitated" && !historical, "reconsideration of same order updates review");
        var pinned = new OrderReviewHistory<object>();
        var shownVote = new object();
        var laterVote = new object();
        pinned.Record(true, 10u, shownVote);
        Check(pinned.Pin(shownVote), "visible compact Court pins the exact vote");
        pinned.Record(true, 10u, laterVote);
        Check(pinned.TryGet(true, 10u, out var pinnedVote, out _) &&
              ReferenceEquals(pinnedVote, shownVote), "later same-order tick cannot replace displayed vote");
        Check(!pinned.Pin(new object()), "cannot pin a fabricated vote");
        pinned.Record(true, 11u, laterVote);
        Check(pinned.TryGet(true, 11u, out pinnedVote, out _) &&
              ReferenceEquals(pinnedVote, laterVote), "a new voted order releases the old displayed record");
        Check(CompactCourtMath.Brightness(0f, 100f) == 0 &&
              CompactCourtMath.Brightness(20f, 100f) == 1 &&
              CompactCourtMath.Brightness(-50f, 100f) == 2 &&
              CompactCourtMath.Brightness(float.NaN, 100f) == 0,
            "three levels of actual signed net contribution, no live mood");
        var realBallot = new CompactCourtBallot();
        for (int judge = 0; judge < CompactCourtBallot.JudgeCount; judge++)
        {
            realBallot.Add(judge, false, judge == 0 ? 100f : judge == 2 ? 30f : 0f);
            realBallot.Add(judge, true, judge == 1 ? 40f : judge == 2 ? 30f : 0f);
        }
        Check(realBallot.TryRead(out float actualBalance, out var actualLights) &&
              actualLights.Length == 13 && actualLights[0] == 2 && actualLights[1] == 1 &&
              actualLights[2] == 0 && actualBalance < 0f,
            "all thirteen recorded judges, equal contributions cancel and raw balance is preserved");
        var incompleteBallot = new CompactCourtBallot();
        incompleteBallot.Add(0, false, 1f);
        Check(!incompleteBallot.TryRead(out _, out _), "missing recorded voices never become fabricated lights");
        Check(!realBallot.Add(0, false, 2f) && !realBallot.TryRead(out _, out _),
            "duplicate votes cannot distort the compact Court");
        var invalidBallot = new CompactCourtBallot();
        Check(!invalidBallot.Add(0, true, float.NaN) && !invalidBallot.TryRead(out _, out _),
            "nonfinite data does not render weights");
        var offscreen = new OrderReviewHistory<object>();
        offscreen.Record(true, 20u, shownVote);
        Check(offscreen.PrepareDisplay(shownVote), "reserve actual vote before first visible frame");
        offscreen.Record(true, 20u, laterVote);
        Check(offscreen.Pin(shownVote) && offscreen.TryGet(true, 20u, out pinnedVote, out _) &&
              ReferenceEquals(pinnedVote, shownVote), "delayed visible frame still pins the actual displayed vote");
        offscreen.PrepareDisplay(laterVote);
        offscreen.Record(true, 21u, new object());
        Check(!offscreen.Pin(laterVote), "new order invalidates pending old card");
        Check(OrderIntegrity.ConfirmedNoPassage(true, true, false, false, false, false) &&
              OrderIntegrity.ConfirmedNoPassage(true, true, false, true, false, false),
            "only confirmed invalid or insufficient partial route is blocked");
        Check(!OrderIntegrity.ConfirmedNoPassage(false, true, false, false, false, false) &&
              !OrderIntegrity.ConfirmedNoPassage(true, false, false, false, false, false) &&
              !OrderIntegrity.ConfirmedNoPassage(true, true, true, false, false, false) &&
              !OrderIntegrity.ConfirmedNoPassage(true, true, false, true, true, false) &&
              !OrderIntegrity.ConfirmedNoPassage(true, true, false, true, false, true),
            "pending, stale, already reached and usable routes do not invent blockage");
        Check(OrderIntegrity.RelevantPathFailure(4u, 4u, true) &&
              OrderIntegrity.RelevantPathFailure(4u, 5u, false) &&
              !OrderIntegrity.RelevantPathFailure(4u, 5u, true) &&
              !OrderIntegrity.RelevantPathFailure(4u, 6u, false),
            "route notice belongs only to that order including its immediate cancellation");
        Check(OrderIntegrity.MayTeachReview(true, true, true, false) &&
              !OrderIntegrity.MayTeachReview(true, true, true, true) &&
              !OrderIntegrity.MayTeachReview(true, true, false, false) &&
              !OrderIntegrity.MayTeachReview(true, false, true, false),
            "brothers lesson is one-time and based on real vote, independent of verdict");
        string reviewRoot = args.Length > 0 ? args[0] : ".";
        string wrapperReview = File.ReadAllText(Path.Combine(reviewRoot, "Assets/Scripts/AOS Engine/AOSWarriorWrapper.cs"));
        string selectionReview = File.ReadAllText(Path.Combine(reviewRoot, "Assets/Scripts/Gameplay/SelectionManager.cs"));
        string panelReview = File.ReadAllText(Path.Combine(reviewRoot, "Assets/Scripts/UI/SelectedUnitPanelUI.cs"));
        string courtReview = File.ReadAllText(Path.Combine(reviewRoot, "Assets/Scripts/Gameplay/SoulCourt.cs"));
        Check(wrapperReview.Contains("new OrderReview(NaturalDecisionDetail, LastContext,") &&
              wrapperReview.Contains("ballot.AsReadOnly(), LastDecisionOrderKind, LastWhisperCompelled)") &&
              selectionReview.Contains("review.Context, review.Kind") &&
              selectionReview.Contains("originalVotes: review.Ballot") &&
              selectionReview.Contains("force: true, historicalOrder: historical"),
            "manual Court reads original ordered snapshot including natural vote and whisper");
        Check(panelReview.Contains("wrapper.TryGetOrderReview(out _, out historical)") &&
              panelReview.Contains("Controls.Name(Act.Review)") &&
              courtReview.Contains("Loc.T(\"Прошлый приказ\") + \"\\n\" + Headline(w, verdict)"),
            "UI exposes remapped key and distinguishes historical review from active order");

        Check(panelReview.Contains("if (!who.HasCommand && context.HasCommand)") &&
              panelReview.Contains("Ожидаем самостоятельного решения") &&
              panelReview.Contains("Loc.F(\"Выбор души: {0}\", PhraseGenerator.Doing(decision.Action))") &&
              panelReview.Contains("decision.Action == ActionType.Idle ? Loc.T(\"Нет боевого намерения\")"),
            "selected warrior shows actual autonomous choice rather than stale order or claimed execution");

        string rescueHub = File.ReadAllText(Path.Combine(reviewRoot, "Assets/Scripts/AOS Engine/AOSEventHub.cs"));
        string rescueBody = File.ReadAllText(Path.Combine(reviewRoot, "Assets/Scripts/Gameplay/Bodyguard.cs"));
        Check(rescueBody.Contains("Loc.Name(target.Warrior.DisplayName)") &&
              rescueBody.Contains("!FogOfWar.Hides(target.Warrior)") &&
              rescueBody.IndexOf("guardBody.TakeInterceptedDamage", StringComparison.Ordinal) <
              rescueBody.IndexOf("OnAllySaved(w.Guard, target.Warrior)", StringComparison.Ordinal) &&
              rescueHub.Contains("memory.HasVividMemoryOf(saved.Id, \"AllySavedMe\", savior.Id)") &&
              rescueHub.Contains("saved.Team == Team.Player && !FogOfWar.Hides(savior)"),
            "rescue visibility follows actual interception and real remembered consequence, not intention");

        Check(rescueHub.Contains("float? relationBefore = NoticeRelationship(saved, savior);") &&
              rescueHub.Contains("float? relationBefore = NoticeRelationship(betrayedCommander, traitor);") &&
              rescueHub.Contains("memory.HasVividMemoryOf(betrayedCommander.Id, \"AllyBetrayedMe\", traitor.Id)") &&
              rescueHub.Contains("!FogOfWar.Hides(traitor)") &&
              rescueHub.LastIndexOf("NoticeRelationship(betrayedCommander, traitor)", StringComparison.Ordinal) >
              rescueHub.IndexOf("CreateMemory(w, \"WitnessedBetrayal\"", StringComparison.Ordinal),
            "rescue and betrayal notices compare the actual directed relationship across real memory writes");

        string observedDamage = File.ReadAllText(Path.Combine(reviewRoot, "Assets/Scripts/Gameplay/Damageable.cs"));
        Check(observedDamage.IndexOf("_hp -= damage;", StringComparison.Ordinal) <
              observedDamage.IndexOf("observer.ObserveEffect(AOS.ObservedEffect.DamageApplied)", StringComparison.Ordinal) &&
              observedDamage.Contains("observer.ObserveEffect(AOS.ObservedEffect.DamageApplied)") &&
              observedDamage.Contains("if (_hp < hpBeforeObservation && attacker != null"),
            "damage effect follows actual HP subtraction");
        Check(rescueBody.Contains("ObserveEffect(AOS.ObservedEffect.InterceptedHit, w.RescueVote)") &&
              rescueBody.Contains("RescueVote = vote") &&
              rescueBody.IndexOf("guardBody.TakeInterceptedDamage", StringComparison.Ordinal) <
              rescueBody.IndexOf("ObserveEffect(AOS.ObservedEffect.InterceptedHit, w.RescueVote)", StringComparison.Ordinal),
            "interception effect follows the actual redirected hit");
        Check(wrapperReview.Contains("_execution.Begin(LastDecisionCommandRevision, LastDecision)") &&
              wrapperReview.Contains("if (gold == 0 && equipment == null) { NoteAttempt") &&
              wrapperReview.Contains("ObserveEffect(ExecutionJournal.LootEffect(gold, !string.IsNullOrEmpty(equipment)), lootVote)") &&
              wrapperReview.Contains("bool guarding = Bodyguard.GuardForRescue(best, _warrior)"),
            "wrapper records attempts and accepted loot through real executor");
        Check(wrapperReview.Contains("FinishObservedOrder(OrderEndObservation.Movement(moveReached, moveBlocked))") &&
              wrapperReview.Contains("FinishObservedOrder(OrderEndObservation.Movement(attackMoveReached, attackMoveBlocked))") &&
              wrapperReview.Contains("OrderEnd.TargetDown : OrderEnd.TargetUnavailable"),
            "real order executor distinguishes reached, blocked, short and missing target");
        string liveJournal = File.ReadAllText(Path.Combine(reviewRoot, "Assets/Scripts/UI/BattleLogUI.cs"));
        Check(liveJournal.Contains("PhraseGenerator.DecisionLogLine(warrior, context, decision)"),
            "live vote journal does not claim completed actions");
        int finishStart = wrapperReview.IndexOf("private void FinishObservedOrder(", StringComparison.Ordinal);
        int finishEnd = wrapperReview.IndexOf("public ExecutionAttempt LatestAttempt", finishStart, StringComparison.Ordinal);
        string finishSource = wrapperReview.Substring(finishStart, finishEnd - finishStart);
        Check(finishSource.Contains("_warrior.HasCommand") &&
              finishSource.IndexOf("_warrior.ClearCommand();", StringComparison.Ordinal) <
              finishSource.IndexOf("?.OrderEnded(_warrior, end)", StringComparison.Ordinal) &&
              finishSource.Contains("record && LastOrderEnd == end"),
            "journal emits real exact cleared order only after clearing");
        int lootStart = wrapperReview.IndexOf("private void ExecuteLoot()", StringComparison.Ordinal);
        int lootEnd = wrapperReview.IndexOf("private void ExecuteSaveAlly()", lootStart, StringComparison.Ordinal);
        string lootSource = wrapperReview.Substring(lootStart, lootEnd - lootStart);
        Check(lootSource.IndexOf("closest.GatherLoot(_warrior)", StringComparison.Ordinal) <
              lootSource.IndexOf("?.LootReceived(_warrior, gold, equipment)", StringComparison.Ordinal) &&
              lootSource.IndexOf("if (gold == 0 && equipment == null)", StringComparison.Ordinal) <
              lootSource.IndexOf("?.LootReceived(_warrior, gold, equipment)", StringComparison.Ordinal) &&
              liveJournal.Contains("AOS.ExecutionJournal.LootEffect(gold, !string.IsNullOrEmpty(equipment))") &&
              liveJournal.Contains("Gameplay.FogOfWar.Hides(warrior)"),
            "journal shows actual loot and keeps visibility guard");
        Check(liveJournal.Contains("AOS.ExecutionJournal.FollowLatest(_shown.Count == 0, _scrollDue,") &&
              liveJournal.Contains("_scrollDue = follow;") &&
              liveJournal.Contains("bool on = _wanted && Core.Transparency.Shows(Core.Clarity.Log) && !Modal.Any") &&
              liveJournal.Contains("_group.blocksRaycasts = on;"),
            "live journal uses tested follow policy and hidden log does not intercept input");
        string gearHistory = File.ReadAllText(Path.Combine(reviewRoot, "Assets/Scripts/UI/GearPanel.cs"));
        Check(wrapperReview.Contains("_choices.Record(ObservationToken(LastDecision), !context.HasCommand,") &&
              wrapperReview.Contains("_choices.Observe(origin, effect)") &&
              wrapperReview.Contains("_choices.RecordAttempt(ObservationToken(action), attempt)") &&
              wrapperReview.Contains("else _choices.BreakContinuity()") &&
              gearHistory.Contains("if (_choiceHistory) { RedrawChoices(); return; }") &&
              gearHistory.Contains("mind.RecentChoices") &&
              gearHistory.Contains("FogOfWar.Hides(_warrior)") &&
              gearHistory.Contains("Результат не записан"),
            "actual autonomous vote episodes and correlated receipts reach a separate visible-warrior history page");
        Check(gearHistory.Contains("RelationshipSystem.ReadKnownPair(records, person.Id, person.Soul.PersonId, Time.time)") &&
              gearHistory.Contains("!UniqueRelationIdentity(candidate, all)") &&
              gearHistory.Contains("if (_relations) { RedrawRelations(); return; }") &&
              gearHistory.Contains("AOS.MemoryRecord.DescribeStrongestSocial(pair.Positive, Time.time, null)") &&
              gearHistory.Contains("AOS.MemoryRecord.DescribeStrongestSocial(pair.Negative, Time.time, null)") &&
              gearHistory.Contains("int pages = (people.Count + 5) / 6;"),
            "relationship view uses actual memories, both signs, unique identity and bounded pagination");
        // Exercise actual advice formatting and the production localization parser.
        string adviceRoot = args.Length > 0 ? args[0] : ".";
        string adviceSource = File.ReadAllText(Path.Combine(adviceRoot, "Assets/Scripts/UI/AOSDecisionAdvice.cs"));
        Check(adviceSource.Contains("decision.Weighed && decision.Decisive != Counterfactual.Factor.None") &&
              adviceSource.Contains("decision.DecisiveAlso != Counterfactual.Factor.None") &&
              adviceSource.Contains("decision.DecisiveAlso.ToString(), Loc.T") &&
              adviceSource.Contains("if (HasPair(decision)) return Loc.T(OrderAdvice.PairShort)"),
            "both advice displays preserve verified paired factors");
        Check(adviceSource.Contains("decision.Weighed ? decision.DecisiveVoice : decision.TopModule"),
            "weighed verdict without decisive voice does not promote the loudest voice to a proven cause");
        var adviceCatalog = File.ReadAllText(Path.Combine(adviceRoot, "Assets/Resources/Lang/en.txt"));
        Sinbinder.Core.Loc.Use("ru", null);
        Check(Sinbinder.Gameplay.OrderAdvice.NextPair("Debt", "Fatigue", Sinbinder.Core.Loc.T) ==
              "Две причины — попробуйте изменить обе: Выплатите долг; Дайте передышку.",
            "RU pair gives both interventions");
        Sinbinder.Core.Loc.Use("en", adviceCatalog);
        Check(Sinbinder.Gameplay.OrderAdvice.NextPair("Debt", "Fatigue", Sinbinder.Core.Loc.T) ==
              "Two reasons — try addressing both: Pay the outstanding wages; Let them rest.",
            "EN pair gives both interventions");
        Check(Sinbinder.Core.Loc.T(Sinbinder.Gameplay.OrderAdvice.PairShort) == "Consider both reasons for refusal",
            "compact panel does not suggest one factor is sufficient");
        string adviceCode = File.ReadAllText(Path.Combine(adviceRoot, "Assets/Scripts/Gameplay/OrderAdvice.cs"));
        foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(adviceCode, "return \"([^\"]+)\""))
            Check(Sinbinder.Core.Loc.Has(match.Groups[1].Value), "advice key has EN translation: " + match.Groups[1].Value);
        Check(Sinbinder.Core.Loc.Has(Sinbinder.Gameplay.OrderAdvice.PairFormat),
            "pair format is translated");
        Check(Sinbinder.Core.Loc.T(Sinbinder.Gameplay.OrderAdvice.Next(null, null)) ==
              "Try changing the circumstances or choosing another warrior.",
            "unknown decisive factor gets neutral advice");
        SoulDescriptionChecks.Run(Check, adviceCatalog);
        SoulKinChecks.Run(Check, adviceRoot);
        RosterBiographyChecks.Run(Check, adviceRoot);
        RosterSpectraChecks.Run(Check, adviceRoot);
        SoulHarvestCustodyChecks.Run(Check, adviceRoot);
        SoulDeathSnapshotChecks.Run(Check, adviceRoot);
        SoulPersonIdentityChecks.Run(Check, adviceRoot);
        SoulPastMemoryChecks.Run(Check, adviceRoot);
        LivePersonalitySaveChecks.Run(Check, adviceRoot);
        MemoryRestoreChecks.Run(Check, adviceRoot);
        string talkMemorySource = File.ReadAllText(Path.Combine(adviceRoot, "Assets/Scripts/Dialogue/TalkLines.cs"));
        string talkMenuSource = File.ReadAllText(Path.Combine(adviceRoot, "Assets/Scripts/UI/GearPanel.cs"));
        Check(talkMemorySource.Contains("DescribeStrongestSocial(memory.GetMemories(w),") &&
              talkMemorySource.Contains("!sameBody || !samePerson || match != null") &&
              talkMemorySource.Contains("!FogOfWar.Hides(match)") &&
              talkMenuSource.Contains("Dialogue.TalkLines.SocialMemory(_warrior)") &&
              talkMenuSource.Contains("else if (!Dialogue.CampLines.Mute(_warrior)) Choose(4);") &&
              talkMenuSource.Contains("KeyCode.Keypad4") &&
              talkMenuSource.Contains("Act = () => Choose(4)"),
            "social memories are accessible via existing conversation and cannot misname hidden or ambiguous people");

        string traitSource = File.ReadAllText(Path.Combine(adviceRoot, "Assets/Scripts/AOS Engine/Traits.cs"));
        string traitResolver = File.ReadAllText(Path.Combine(adviceRoot, "Assets/Scripts/AOS Engine/BehaviorResolver.cs"));
        string traitPerks = File.ReadAllText(Path.Combine(adviceRoot, "Assets/Scripts/AOS Engine/PerkResolver.cs"));
        string traitHover = File.ReadAllText(Path.Combine(adviceRoot, "Assets/Scripts/UI/WarriorTooltipUI.cs"));
        Check(traitSource.Contains("scores[v.Action] += v.Bonus;") &&
              traitSource.Contains("witness?.Add(new TraitContribution(t.Name, v.Action, v.Bonus))") &&
              traitResolver.Contains("null, decisionBallot, traitWitness") &&
              traitResolver.Contains("PerkResolver.ApplyPerks(scores, warrior, context, Perks, silenced, traitWitness)") &&
              traitPerks.Contains("context, mutedTrait, witness") &&
              wrapperReview.Contains("LastTraitContributions = traitWitness?.AsReadOnly()") &&
              traitHover.Contains("TraitWitnessLine(warrior, wrapper.LastTraitContributions, actualVote, wrapper.LastContext.HasCommand)") &&
              traitHover.Contains("Traits.TryStrongestContribution(witness, natural.TopContender, natural.RunnerUp,"),
            "actual initial tally captures trait contributions separately from thirteen judge votes");
        Check(traitHover.Contains("Dialogue.TalkLines.KnownSocialMemory(warrior, includeRelationship: true)") &&
              traitHover.Contains("MemoryVoteLine(wrapper.LastDecisionBallot, actualVote, wrapper.LastContext.HasCommand)") &&
              talkMemorySource.Contains("w.Relationships?.ReadForNotice(w.Id, remembered.Id)") &&
              talkMemorySource.Contains("string line = KnownSocialMemory(w)"),
            "hover and conversation share identity-safe real social memory");
        Check(OrderIntegrity.SameKnownTarget("brother-a", "brother-a"), "known rescue target matches");
        Check(!OrderIntegrity.SameKnownTarget("brother-a", "stranger") &&
              !OrderIntegrity.SameKnownTarget("brother-a", "BROTHER-A") &&
              !OrderIntegrity.SameKnownTarget(null, null) &&
              !OrderIntegrity.SameKnownTarget("", "") &&
              !OrderIntegrity.SameKnownTarget("brother-a", null),
            "different or unidentified souls never share a personal rescue memory");
        string aosDir = Path.Combine(adviceRoot, "Assets/Scripts/AOS Engine");
        string rescueContext = File.ReadAllText(Path.Combine(aosDir, "CombatDecisionContext.cs"));
        string rescueExecutor = File.ReadAllText(Path.Combine(aosDir, "AOSWarriorWrapper.cs"));
        string rescueMemory = File.ReadAllText(Path.Combine(aosDir, "MemoryModule.cs"));
        string autoContext = File.ReadAllText(Path.Combine(aosDir, "AutoBattleContext.cs"));
        string autoExecutor = File.ReadAllText(Path.Combine(aosDir, "AutoBattleResolver.cs"));
        Check(rescueContext.Contains("AllyInDanger = rescueTarget != null") &&
              rescueContext.Contains("RescueTargetId = rescueTarget != null ? rescueTarget.Id : null") &&
              rescueExecutor.Contains("OrderIntegrity.SameKnownTarget(LastContext.RescueTargetId, dmg.Warrior.Id)") &&
              rescueExecutor.Contains("LastDecision != ActionType.SaveAlly"),
            "3D rescue evaluates and executes one concrete eligible ally");
        Check(rescueMemory.Split(new[] { "OrderIntegrity.SameKnownTarget(context.RescueTargetId, memory.TargetID)" },
              StringSplitOptions.None).Length == 3,
            "gratitude and betrayal memories apply only to the actual rescue target");
        Check(autoContext.Contains("RescueTargetId = wounded != null ? wounded.Id : null") &&
              autoExecutor.Contains("record, round, context.RescueTargetId)") &&
              autoExecutor.Contains("OrderIntegrity.SameKnownTarget(rescueTargetId, a.Id)"),
            "automatic rescue uses the evaluated target too, without silent substitution");

        // This compiles the EXACT production gate. A voice's repeated vote
        // is not a fresh event and must not rewrite the same memory forever.
        var gate = new RefusalEventGate();
        const int soulA = 1001;
        const int soulB = 1002;
        Check(gate.TryRecord(soulA, 0u, 0f, 4f),
            "initial command loaded from a scene is eligible");
        Check(!gate.TryRecord(soulA, 0u, 1f, 4f),
            "same command cannot write a second refusal in the next tick");
        Check(!gate.TryRecord(soulA, 0u, 4f, 4f),
            "same command cannot write a second refusal at cooldown boundary");
        Check(!gate.TryRecord(soulA, 0u, 120f, 4f),
            "same command cannot repeatedly poison memory minutes later");
        Check(!gate.TryRecord(soulA, 1u, 2f, 4f),
            "spamming distinct orders inside four seconds has no reward");
        Check(gate.TryRecord(soulA, 1u, 4f, 4f),
            "new legitimate order is credited after cooldown");
        Check(!gate.TryRecord(soulA, 1u, 100f, 4f),
            "duplicate rejection persists after successful new refusal");
        Check(gate.TryRecord(soulB, 1u, 4.01f, 4f),
            "different warrior may refuse independently");
        Check(!gate.TryRecord(soulA, 2u, 3f, 4f),
            "clock rollback cannot evade event throttle");
        Check(!gate.TryRecord(soulA, 2u, float.NaN, 4f),
            "NaN does not create fictitious refusal");
        Check(!gate.TryRecord(soulA, 2u, float.PositiveInfinity, 4f),
            "infinite timestamps do not create fictitious refusal");
        Check(!gate.TryRecord(0, 1u, 9f, 4f),
            "unidentified warrior cannot produce a refusal event");
        Check(gate.TryRecord(soulA, 2u, 8f, 4f),
            "new order works after a valid time interval");
        gate.Clear();
        Check(gate.TryRecord(soulA, 0u, 0f, 4f),
            "new runtime session starts with clean event identity");

        // A refusal pause must never launch an old vote after the
        // commander changes the order in the same Unity frame.
        Check(OrderIntegrity.MayExecuteDelayed(5u, 5u),
            "unchanged order permits pending act");
        Check(!OrderIntegrity.MayExecuteDelayed(5u, 6u),
            "new order cancels old pending act");
        Check(!OrderIntegrity.MayExecuteDelayed(5u, 7u),
            "multiple same-frame orders invalidate old act");
        Check(!OrderIntegrity.MayExecuteDelayed(5u, 0u),
            "cancel or reset invalidates stale act");
        Check(OrderIntegrity.MayExecuteDelayed(0u, 0u),
            "initial order identity remains usable");
        AutoAttackTickChecks.Run(Check);
        EmotionSaveChecks.Run(Check, adviceRoot);
WitnessGriefChecks.Run(Check);

        Check(OrderIntegrity.ShouldPresentRefusal(false, 0u, 0u),
            "first refusal gets a visible pause");
        Check(!OrderIntegrity.ShouldPresentRefusal(true, 5u, 5u),
            "repeated vote on same order does not spam the refusal overlay");
        Check(OrderIntegrity.ShouldPresentRefusal(true, 5u, 6u),
            "next order gets its own visible refusal");
        Check(!OrderIntegrity.ShouldPresentRefusal(true, 6u, 6u),
            "same-frame repeated vote cannot cause a second overlay");

        // Idle is a real AOS decision, not an unbounded leftover NavMesh
        // journey and not a reason to wander off to the campfire mid-order.
        Check(OrderIntegrity.MayRoamCamp(true, false),
            "autonomous idle can use genuine camp-life routine");
        Check(!OrderIntegrity.MayRoamCamp(true, true),
            "hesitation while commanded cannot start camp movement");
        Check(!OrderIntegrity.MayRoamCamp(false, false),
            "an attack/escape decision cannot start idle camp routine");
        Check(!OrderIntegrity.MayRoamCamp(false, true),
            "active command and non-idle action never trigger camp routine");

        // A whisper is a temporary purchase of obedience to ONE order,
        // not a universal obedience buff lasting twenty seconds.
        Check(OrderIntegrity.WhisperApplies(12u, 12u, true, 25f, 20f),
            "accepted whisper applies to its exact active order");
        Check(OrderIntegrity.WhisperApplies(12u, 12u, true, 25f, 25f),
            "accepted whisper expires at the documented boundary");
        Check(!OrderIntegrity.WhisperApplies(12u, 13u, true, 25f, 21f),
            "changing the order cancels whisper compulsion");
        Check(!OrderIntegrity.WhisperApplies(12u, 12u, false, 25f, 21f),
            "cancelling the order cancels whisper compulsion");
        Check(!OrderIntegrity.WhisperApplies(12u, 12u, true, 25f, 25.001f),
            "old whisper cannot compel after expiration");
        Check(!OrderIntegrity.WhisperApplies(12u, 12u, true, 25f, float.NaN),
            "invalid current time cannot extend a whisper");
        Check(!OrderIntegrity.WhisperApplies(12u, 12u, true, float.PositiveInfinity, 20f),
            "invalid expiration cannot grant eternal obedience");

        // Bodyguard's one-shot protection must survive a zero-damage probe
        // for BOTH ordinary Guard and AOS GuardForRescue. These are source
        // wiring assertions, not Unity execution or proof of a real hit.
        string bodyguardSource = File.ReadAllText(Path.Combine(args.Length > 0 ? args[0] : ".",
            "Assets/Scripts/Gameplay/Bodyguard.cs"));
        int absorbStart = bodyguardSource.IndexOf("public static bool Absorb(", StringComparison.Ordinal);
        int absorbEnd = bodyguardSource.IndexOf("public static int Blocks", absorbStart, StringComparison.Ordinal);
        Check(absorbStart >= 0 && absorbEnd > absorbStart,
            "production bodyguard interception path exists");
        string absorbSource = bodyguardSource.Substring(absorbStart, absorbEnd - absorbStart);
        int realHitGate = absorbSource.IndexOf("if (!RescueCreditGate.IsRealAttack(damage, attacker != null)) return false;", StringComparison.Ordinal);
        int consumeWatch = absorbSource.IndexOf("Watched.Remove(target);", StringComparison.Ordinal);
        Check(realHitGate >= 0 && consumeWatch > realHitGate,
            "zero damage or missing attacker cannot consume ordinary or rescue watch");
        Check(!absorbSource.Contains("if (w.Rescue && !RescueCreditGate.IsRealAttack"),
            "real-hit guard is not limited to AOS rescue");
        Check(absorbSource.Contains("guardBody.TakeInterceptedDamage(damage * Blocked, attacker);") &&
              absorbSource.Contains("Blocks++;") && absorbSource.Contains("return true;"),
            "real attack still follows the original interception and credit path");

        // Regression for two injured allies guarding each other. A hit on A
        // is intercepted by B exactly once; B's own watch remains available
        // for a LATER, independent attack on B. These are source-linked
        // production wiring assertions, not Unity runtime combat tests.
        string damageSource = File.ReadAllText(Path.Combine(args.Length > 0 ? args[0] : ".",
            "Assets/Scripts/Gameplay/Damageable.cs"));
        Check(damageSource.Contains("public void TakeDamage(float damage, GameObject attacker)") &&
              damageSource.Contains("ApplyDamage(damage, attacker, allowGuardInterception: true);"),
            "new direct attack always enables ordinary interception");
        Check(damageSource.Contains("internal void TakeInterceptedDamage(float damage, GameObject attacker)") &&
              damageSource.Contains("ApplyDamage(damage, attacker, allowGuardInterception: false);"),
            "guard's redirected damage bypasses a second bodyguard interception");
        Check(damageSource.Contains("if (allowGuardInterception && Bodyguard.Absorb(this, attacker, damage)) return;"),
            "bodyguard calls are guarded by the per-hit interception flag");
        Check(!absorbSource.Contains("guardBody.TakeDamage(damage * Blocked, attacker);"),
            "the old recursive interception route cannot return");

        // Wire checks are intentionally supplemental to executable tests:
        // they prevent a future refactor from silently bypassing the tested
        // production gate. They do NOT substitute for Unity Play Mode.
        string root = args.Length > 0 ? args[0] : ".";
        string gameplay = Path.Combine(root, "Assets/Scripts/Gameplay/Warrior.cs");
        string hub = Path.Combine(root, "Assets/Scripts/AOS Engine/AOSEventHub.cs");
        string tick = Path.Combine(root, "Assets/Scripts/AOS Engine/AutoAttackAOS.cs");
        Contains(gameplay, "public uint CommandRevision", "Warrior carries a command revision");
        Contains(gameplay, "unchecked { CommandRevision++; }", "issuing and clearing commands update revision");
        Contains(hub, "_refusalEvents.TryRecord(", "real memory event uses checked per-command identity");
        Contains(hub, "warrior.GetInstanceID(), warrior.CommandRevision", "event keyed by runtime identity and revision");
        Contains(tick, "OrderIntegrity.MayExecuteDelayed(", "real AOS tick checks paused command freshness");
        Contains(tick, "yield break;", "stale decision can be discarded without executing");
        Contains(tick, "OrderIntegrity.ShouldPresentRefusal(", "production tick uses single-refusal-pause rule");
        string whisper = Path.Combine(root, "Assets/Scripts/Gameplay/Whisper.cs");
        string aosWrapper = Path.Combine(reviewRoot, "Assets/Scripts/AOS Engine/AOSWarriorWrapper.cs");
        string ui = Path.Combine(reviewRoot, "Assets/Scripts/UI/SelectedUnitPanelUI.cs");
        Contains(whisper, "OrderIntegrity.WhisperApplies(", "whisper checks the production per-order guard");
        Contains(whisper, "OrderRevision = agreedOrder", "accepted whisper records exact order identity");
        Contains(aosWrapper, "NaturalDecisionDetail = decision;", "true 13-voice vote is preserved");
        // Source-level wiring guards: no old refusal can be displayed while
        // a new command waits for its first genuine AOS decision.
        string tooltip = Path.Combine(root, "Assets/Scripts/UI/WarriorTooltipUI.cs");
        Contains(aosWrapper, "public uint LastDecisionCommandRevision", "AOS verdict records the order identity");
        Contains(aosWrapper, "LastDecisionCommandRevision = _warrior.CommandRevision;", "each real vote stamps the current command");
        Contains(aosWrapper, "LastDecisionCommandRevision == _warrior.CommandRevision", "verdict freshness compares exact revision");
        Contains(ui, "if (who.HasCommand && !wrapper.HasCurrentCommandDecision)", "selected unit shows pending verdict for a new order");
        Contains(ui, "current && d.LastDecisionDetail.RefusedCommand", "group refuses only for current order");
        // Group UI must distinguish an undeliberated order from a genuine
        // non-refusal; otherwise "in formation" implies obedience prematurely.
        string panelSource = File.ReadAllText(ui);
        int groupStart = panelSource.IndexOf("private void Group(Warrior shown)", StringComparison.Ordinal);
        int groupEnd = panelSource.IndexOf("private static GroupOrderState GroupState", groupStart, StringComparison.Ordinal);
        Check(groupStart >= 0 && groupEnd > groupStart, "group verdict summary exists in production panel");
        string groupSource = panelSource.Substring(groupStart, groupEnd - groupStart);
        foreach (GroupOrderState state in Enum.GetValues(typeof(GroupOrderState)))
            Check(groupSource.Contains("case GroupOrderState." + state + ":"), "group renders " + state);
        Check(groupSource.Contains("ожидают решения") && groupSource.Contains("в строю") &&
              groupSource.Contains("int calm = unordered + decided;"),
            "author-approved calm wording is preserved, pending remains separate");
        Check(OrderIntegrity.GroupState(false, true, false, false, false, false) == GroupOrderState.Blocked,
            "just-cleared blocked order remains visible");
        Check(OrderIntegrity.GroupState(false, false, true, true, true, true) == GroupOrderState.Unordered,
            "cleared order cannot reuse stale verdict");
        Check(OrderIntegrity.GroupState(true, false, false, true, true, true) == GroupOrderState.Pending,
            "new order ignores stale refusal and matching flags");
        Check(OrderIntegrity.GroupState(true, false, true, true, true, false) == GroupOrderState.Hesitating,
            "hesitation is not refusal");
        Check(OrderIntegrity.GroupState(true, false, true, true, false, false) == GroupOrderState.Refused,
            "current genuine refusal stays distinct");
        Check(OrderIntegrity.GroupState(true, false, true, false, false, true) == GroupOrderState.Matching &&
              OrderIntegrity.GroupState(true, false, true, false, false, false) == GroupOrderState.Independent,
            "matching choice and autonomous disagreement are not physical execution");
        Check(OrderIntegrity.GroupPriority(GroupOrderState.Refused) > OrderIntegrity.GroupPriority(GroupOrderState.Blocked) &&
              OrderIntegrity.GroupPriority(GroupOrderState.Blocked) > OrderIntegrity.GroupPriority(GroupOrderState.Hesitating) &&
              OrderIntegrity.GroupPriority(GroupOrderState.Hesitating) > OrderIntegrity.GroupPriority(GroupOrderState.Pending),
            "portrait priority exposes the most relevant problem");
        Contains(ui, "OrderIntegrity.GroupState(w.HasCommand", "production group uses tested state classifier");
        Contains(ui, "OrderIntegrity.GroupPriority(state)", "production portrait uses tested priority");
        Contains(tooltip, "if (hasDecision && !waitingForCommand && !blocked && !endedOrder)", "tooltip hides old decision while order pending or path failure is shown");
        Contains(tooltip, "Новый приказ отдан. Ожидаем решения воина.", "tooltip explains pending status without promising obedience");
        Check(OrderIntegrity.IsEndedOrderVote(false, true) &&
              !OrderIntegrity.IsEndedOrderVote(true, true) &&
              !OrderIntegrity.IsEndedOrderVote(false, false) &&
              !OrderIntegrity.IsEndedOrderVote(true, false),
            "only recorded order followed by cancellation is stale for current tooltip");
        Contains(tooltip, "OrderIntegrity.IsEndedOrderVote(warrior.HasCommand,",
            "tooltip uses tested stale order classifier");
        Contains(tooltip, "wrapper.EffectMatchesLatestVote ? EffectWord(wrapper.LastObservedEffect) :",
            "selected evidence never labels old/unattributed receipt as current");
        Contains(ui, "TooltipViewportFit.FirstNonempty(evidence, voice)",
            "autonomous selected panel shows real execution evidence before fallback voice");
        Contains(ui, "TooltipViewportFit.FirstNonempty(WarriorTooltipUI.CurrentEvidence(wrapper),",
            "matching independent choice exposes actual evidence");
        Contains(tooltip, "Решение души (не итог действия):",
            "hover explicitly distinguishes vote from execution outcome");
        // Neutral match warriors have an attitude prefix. It must not hide
        // the first pending AOS verdict when no LastContext exists yet.
        Contains(tooltip, "hasDecision || waitingForCommand || blocked ? \"\\n\" + _text.text : string.Empty",
            "neutral warrior tooltip retains first-order pending feedback alongside attitude");
        Contains(aosWrapper, "OrderIntegrity.MayRoamCamp(", "real AOS executor uses camp movement gate");
        Contains(aosWrapper, "case ActionType.Idle:", "idle has an explicit execution path");
        string idleSource = File.ReadAllText(aosWrapper);
        int idleStart = idleSource.IndexOf("case ActionType.Idle:", StringComparison.Ordinal);
        int idleEnd = idleSource.IndexOf("case ActionType.Attack:", idleStart, StringComparison.Ordinal);
        Check(idleStart >= 0 && idleEnd > idleStart, "idle execution branch exists");
        string idleBranch = idleSource.Substring(idleStart, idleEnd - idleStart);
        Check(idleBranch.Contains("var idleMover = GetComponent<UnitMover>();") &&
              idleBranch.Contains("if (idleMover != null) { idleMover.Stop(); NoteAttempt(action, ExecutionAttempt.StopRequested); }") &&
              idleBranch.Contains("else NoteAttempt(action, ExecutionAttempt.NoMover);"),
            "idle stops stale NavMesh path and reports request only when mover exists");
        Contains(aosWrapper, "ExecuteDefenseAtPost();", "Defend uses the no-pursuit executor");
        Contains(aosWrapper, "distance <= aa.Reach && distance < closestDistance",
            "defensive attack requires the nearest enemy within the warrior's weapon reach");
        // 382f8cf4 вынес условие в OrderIntegrity.MustCompelByWhisper(context.HasCommand, ...) — проверяем новую форму.
        Contains(aosWrapper, "LastWhisperCompelled = OrderIntegrity.MustCompelByWhisper(\n                context.HasCommand", "effective action is labelled as whisper-driven");
        Contains(aosWrapper, "decision.RefusedCommand = false;", "successful persuasion cannot generate fictitious refusal memory");
        Contains(aosWrapper, "_obeyedOrderRevision != _warrior.CommandRevision", "obedience credit distinguishes two same-frame commands");
        Contains(aosWrapper, "if (!LastWhisperCompelled && !string.IsNullOrEmpty(cmd.Lord)", "whisper compulsion cannot farm earned loyalty");
        Contains(whisper, "void ResolveBargain()", "whisper settles only after the soul speaks");
        Contains(whisper, "w.CommandRevision == agreedOrder", "cancelled or changed orders cannot be paid for");
        Contains(whisper, "if (applied)", "false agreement cannot consume money or corrupt the soul");
        // Positive: the existing refusal/hesitation branch still permits a
        // current, genuinely evaluated order. Negative: no whisper while a
        // new command has not yet received its own thirteen-voice verdict.
        string whisperSource = File.ReadAllText(whisper);
        int canStart = whisperSource.IndexOf("private static bool Can(Warrior w, bool anyDistance)", StringComparison.Ordinal);
        int canEnd = whisperSource.IndexOf("private static Whisper _one;", canStart, StringComparison.Ordinal);
        Check(canStart >= 0 && canEnd > canStart, "whisper eligibility production method exists");
        string canSource = whisperSource.Substring(canStart, canEnd - canStart);
        int freshness = canSource.IndexOf("if (!mind.HasCurrentCommandDecision) return false;", StringComparison.Ordinal);
        int refusal = canSource.IndexOf("return d.Hesitated || d.RefusedCommand;", StringComparison.Ordinal);
        Check(freshness >= 0 && refusal > freshness,
            "stale command is rejected before considering refusal or hesitation");
        Check(canSource.Contains("if (mind == null || !w.HasCommand) return false;"),
            "current command and AOS wrapper remain mandatory for whisper eligibility");
        // The same tooltip file also exposes the natural verdict versus whisper compulsion.
        // Hovering a door/throne must use the real cursor even if QA has pinned a warrior.
        // Positive: sturdy tooltip bypasses the pinned-warrior projection.
        // Negative: warrior tooltip keeps the pinned placement used for QA.
        string tooltipSource = File.ReadAllText(tooltip);
        int sturdyMethod = tooltipSource.IndexOf("private void ShowSturdy(Sturdy sturdy)", StringComparison.Ordinal);
        int refreshMethod = tooltipSource.IndexOf("private void Refresh(Warrior warrior)", sturdyMethod, StringComparison.Ordinal);
        Check(sturdyMethod >= 0 && refreshMethod > sturdyMethod, "sturdy tooltip method exists");
        string sturdySource = tooltipSource.Substring(sturdyMethod, refreshMethod - sturdyMethod);
        Check(sturdySource.Contains("PlaceNearPointer(actualMouse: true);"),
            "sturdy tooltip uses actual hovered cursor despite a pinned warrior");
        Check(tooltipSource.Contains("Vector2 pointer = actualMouse ? (Vector2)Input.mousePosition : Pointer();"),
            "tooltip placement supports separate real cursor and pinned QA anchor");
        Check(tooltipSource.Contains("void Update()") &&
              tooltipSource.Substring(tooltipSource.IndexOf("void Update()", StringComparison.Ordinal),
                  tooltipSource.IndexOf("private void PlaceNearPointer(", StringComparison.Ordinal) -
                  tooltipSource.IndexOf("void Update()", StringComparison.Ordinal))
                  .Contains("PlaceNearPointer();"),
            "warrior tooltip retains default pinned positioning");

        // Tutorial must not mark a warrior's reason as read when the text
        // component is absent, hidden, or empty despite an active panel.
        Contains(tooltip, "_text != null && _text.gameObject.activeInHierarchy &&",
            "tutorial hover requires an active readable text component");
        Contains(tooltip, "!string.IsNullOrWhiteSpace(_text.text) ? _shown : null;",
            "tutorial hover does not credit blank explanations");
        Contains(tooltip, "wrapper.NaturalDecisionDetail", "court tooltip retains natural thirteen-voice verdict");
        Contains(tooltip, "wrapper.LastWhisperCompelled", "tooltip distinguishes external persuasion from AOS vote");
        Contains(ui, "wrapper.LastWhisperCompelled", "selected warrior panel distinguishes compulsion from loyalty");

        // AOS is a vote of thirteen distinct personality voices, not a
        // tutorial-friendly script or a substitute AI. Guard the actual
        // resolver's constructor registry against accidental truncation.
        string resolver = File.ReadAllText(Path.Combine(root, "Assets/Scripts/AOS Engine/BehaviorResolver.cs"));
        string registry = resolver.Split(new[] { "public BehaviourResolver()" }, StringSplitOptions.None)[1]
            .Split(new[] { "/// <summary>" }, StringSplitOptions.None)[0];
        var voices = new[]
        {
            "GreedModule", "PrideModule", "WrathModule", "EnvyModule",
            "LustModule", "GluttonyModule", "SlothModule", "PatienceModule",
            "FearModule", "LoyaltyModule", "MoralityModule", "MemoryModule", "VirtueModule"
        };
        foreach (var voice in voices)
            Check(registry.Contains("new " + voice + "()"), voice + " is present in production AOS");
        int registrations = System.Text.RegularExpressions.Regex.Matches(registry,
            @"new\s+[A-Za-z]+Module\s*\(\s*\)").Count;
        Check(registrations == 13, "AOS keeps exactly thirteen registered voices");

        Console.WriteLine("PASS: " + _passed + " AOS order-integrity assertions");
        return 0;
    }
}
