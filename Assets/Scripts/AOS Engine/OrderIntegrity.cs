// Assets/Scripts/AOS Engine/OrderIntegrity.cs
// The same order-integrity rules run in the real AOS and the .NET CI harness.
using System.Collections.Generic;

namespace Sinbinder.AOS
{
    /// <summary>
    /// Refusal is a consequential event, not an entry to write on every
    /// one-second AOS tick. One order may be reconsidered many times, but
    /// the warrior and the commander remember that refusal only once.
    ///
    /// Distinct orders can cause distinct refusals; a short cooldown also
    /// prevents players from farming hostility by spamming identical orders.
    /// Keys are runtime warrior instance IDs, not soul IDs: a newly raised
    /// warrior must not inherit an old scene object's cooldown.
    /// </summary>
    public sealed class RefusalEventGate
    {
        private struct Stamp
        {
            public uint OrderRevision;
            public float At;
        }

        private readonly Dictionary<int, Stamp> _last = new Dictionary<int, Stamp>();

        public bool TryRecord(int warriorInstanceId, uint orderRevision, float now, float cooldown)
        {
            if (warriorInstanceId == 0 || float.IsNaN(now) || float.IsInfinity(now))
                return false;

            if (_last.TryGetValue(warriorInstanceId, out var previous))
            {
                // Same order, even long after its first refusal.
                if (previous.OrderRevision == orderRevision) return false;

                // Different order, but not enough time has elapsed to
                // count it as another meaningful relationship event.
                if (now < previous.At || now - previous.At < cooldown) return false;
            }

            _last[warriorInstanceId] = new Stamp { OrderRevision = orderRevision, At = now };
            return true;
        }

        public void Clear() => _last.Clear();
    }

    /// <summary>One bounded review record per runtime warrior. Autonomous
    /// votes must never erase an already recorded order decision. The
    /// caller explicitly distinguishes a previous order from the active one.</summary>
    public sealed class OrderReviewHistory<T> where T : class
    {
        private T _last;
        private uint _revision;
        private T _displayed;
        private T _pendingDisplay;

        public bool PrepareDisplay(T snapshot)
        {
            if (snapshot == null || !object.ReferenceEquals(_last, snapshot)) return false;
            _pendingDisplay = snapshot;
            return true;
        }

        public void CancelDisplay(T snapshot)
        {
            if (object.ReferenceEquals(_pendingDisplay, snapshot)) _pendingDisplay = null;
        }

        // Pin the exact vote the player actually saw, not a later tick.
        public bool Pin(T snapshot)
        {
            if (snapshot == null || (!object.ReferenceEquals(_last, snapshot) &&
                !object.ReferenceEquals(_pendingDisplay, snapshot))) return false;
            _displayed = snapshot;
            _pendingDisplay = null;
            return true;
        }

        public void Record(bool hasOrder, uint revision, T snapshot)
        {
            if (!hasOrder || snapshot == null) return;
            if (_revision != revision) { _displayed = null; _pendingDisplay = null; }
            _last = snapshot;
            _revision = revision;
        }

        public bool TryGet(bool hasOrder, uint revision, out T snapshot, out bool historical)
        {
            snapshot = _displayed ?? _last;
            historical = snapshot != null && (!hasOrder || revision != _revision);
            return snapshot != null;
        }
    }

    // Pure presentation math: never reads live soul, mood or equipment.
    public sealed class CompactCourtBallot
    {
        public const int JudgeCount = 13;
        private readonly float[] _net = new float[JudgeCount];
        private readonly bool[,] _seen = new bool[JudgeCount, 2];
        private bool _invalid;

        public bool Add(int judge, bool alternate, float voice)
        {
            int side = alternate ? 1 : 0;
            if (judge < 0 || judge >= JudgeCount || float.IsNaN(voice) ||
                float.IsInfinity(voice) || _seen[judge, side])
            {
                _invalid = true;
                return false;
            }
            _seen[judge, side] = true;
            _net[judge] += alternate ? voice : -voice;
            return true;
        }

        public bool TryRead(out float balance, out int[] lights)
        {
            balance = 0f;
            lights = null;
            if (_invalid) return false;
            float strongest = 0f, total = 0f, reach = 1f;
            for (int i = 0; i < JudgeCount; i++)
            {
                if (!_seen[i, 0] || !_seen[i, 1] || float.IsNaN(_net[i]) ||
                    float.IsInfinity(_net[i])) return false;
                float magnitude = System.Math.Abs(_net[i]);
                strongest = System.Math.Max(strongest, magnitude);
                total += _net[i];
                reach += magnitude;
            }
            if (float.IsNaN(total) || float.IsInfinity(total) || float.IsInfinity(reach)) return false;
            lights = new int[JudgeCount];
            for (int i = 0; i < JudgeCount; i++)
                lights[i] = CompactCourtMath.Brightness(_net[i], strongest);
            balance = total / reach;
            return true;
        }
    }

    public static class CompactCourtMath
    {
        public static int Brightness(float net, float strongest)
        {
            if (float.IsNaN(net) || float.IsInfinity(net) ||
                float.IsNaN(strongest) || float.IsInfinity(strongest) ||
                System.Math.Abs(net) <= 0.00001f || strongest <= 0.00001f) return 0;
            return System.Math.Abs(net) >= strongest * 0.5f ? 2 : 1;
        }
    }

    // Presentation only. A requested operation is not evidence of an effect.
    public enum ExecutionAttempt
    {
        None, NoTarget, MoveRequested, AttackRequested, ProtectionSet,
        ProtectionUnavailable, LootRejected, LootCollected, NoMover,
        SkillRequested, SkillUnavailable, CommandRequested, StopRequested
    }

    public enum ObservedEffect { None, DamageApplied, InterceptedHit, GoldCollected, EquipmentCollected, MixedLootCollected }

    // Factual journal classification shares the actual transfer result,
    // not CanLoot, the decision or the requested interaction.
    public static class ExecutionJournal
    {
        // At the live edge, new entries follow automatically. A reader
        // above that edge owns the scroll position.
        public static bool FollowLatest(bool firstEntry, bool pendingFollow, float normalized)
            => firstEntry || pendingFollow ||
                (!float.IsNaN(normalized) && !float.IsInfinity(normalized) && normalized <= 0.025f);

        public static ObservedEffect LootEffect(int gold, bool equipment)
            => gold > 0 ? (equipment ? ObservedEffect.MixedLootCollected : ObservedEffect.GoldCollected)
                : equipment ? ObservedEffect.EquipmentCollected : ObservedEffect.None;
    }

    public sealed class ExecutionObservation<TAction> where TAction : struct
    {
        private bool _voted;
        private uint _revision;
        private TAction _action;
        private ExecutionAttempt _attempt;
        private ulong _voteSequence;
        public ObservedEffect LastEffect { get; private set; }
        public ulong LastEffectVote { get; private set; }

        public void Begin(uint revision, TAction action)
        {
            _voted = true;
            _voteSequence++;
            _revision = revision;
            _action = action;
            _attempt = ExecutionAttempt.None;
        }

        public void Attempt(uint revision, TAction action, ExecutionAttempt attempt)
        {
            if (_voted && revision == _revision && EqualityComparer<TAction>.Default.Equals(action, _action))
                _attempt = attempt;
        }

        public ExecutionAttempt Current(uint revision, TAction action)
            => _voted && revision == _revision && EqualityComparer<TAction>.Default.Equals(action, _action)
                ? _attempt : ExecutionAttempt.None;

        // Only a caller holding the token captured when it dispatched
        // the operation can correlate a later effect with that vote.
        public ulong VoteToken(uint revision, TAction action)
            => _voted && revision == _revision && EqualityComparer<TAction>.Default.Equals(action, _action) ? _voteSequence : 0;

        public bool IsEffectFor(uint revision, TAction action)
            => LastEffectVote != 0 && LastEffectVote == VoteToken(revision, action);

        public void Observe(ObservedEffect effect, ulong origin = 0)
        {
            if (effect == ObservedEffect.None) return;
            LastEffect = effect;
            LastEffectVote = origin != 0 && origin <= _voteSequence ? origin : 0;
        }
    }

    // Bounded history of autonomous choice episodes, NOT a record of
    // every tick or a reconstruction from the warrior's current mind.
    public sealed class ChoiceEpisodeHistory<TAction> where TAction : struct
    {
        public const int Capacity = 6;
        public sealed class Entry
        {
            public TAction Action { get; internal set; }
            public bool Hesitated { get; internal set; }
            public string Reason { get; private set; }
            public string Choice { get; private set; }
            public ObservedEffect Effect { get; internal set; }
            internal ulong First, Last;
            internal uint Revision;
            public ExecutionAttempt Attempt { get; internal set; }
            public void Describe(string choice, string reason)
            {
                if (Choice != null) return;
                Choice = choice ?? "";
                Reason = reason ?? "";
            }
        }
        private readonly List<Entry> _entries = new(Capacity);
        private Entry _open;
        private ulong _seen;
        public IReadOnlyList<Entry> Entries => _entries;

        public Entry Record(ulong token, bool autonomous, bool meaningful, TAction action, bool hesitated, uint revision = 0)
        {
            if (token == 0 || token <= _seen) return null;
            bool consecutive = token == _seen + 1;
            _seen = token;
            if (!autonomous || !meaningful) { _open = null; return null; }
            if (consecutive && _open != null && _open.Revision == revision && _open.Hesitated == hesitated &&
                EqualityComparer<TAction>.Default.Equals(_open.Action, action))
            {
                _open.Last = token;
                return null;
            }
            _open = new Entry { Action = action, Hesitated = hesitated, First = token, Last = token, Revision = revision };
            _entries.Insert(0, _open);
            if (_entries.Count > Capacity) _entries.RemoveAt(Capacity);
            return _open;
        }

        public void RecordAttempt(ulong token, ExecutionAttempt attempt)
        {
            // Attempts are synchronous; only the current episode's last
            // vote can supply its most recent request.
            if (token != 0 && _open != null && token == _open.Last && attempt != ExecutionAttempt.None)
                _open.Attempt = attempt;
        }

        public void Observe(ulong token, ObservedEffect effect)
        {
            if (token == 0 || effect == ObservedEffect.None) return;
            foreach (var entry in _entries)
                if (token >= entry.First && token <= entry.Last)
                { entry.Effect = effect; return; }
        }

        public void BreakContinuity() => _open = null;
    }

    public enum OrderEnd { None, ReachedPoint, NoPassage, StoppedShort, TargetDown, TargetUnavailable }

    public sealed class OrderEndObservation
    {
        private uint _revision;
        private OrderEnd _end;

        public void Record(uint revision, OrderEnd end)
        {
            _revision = revision;
            _end = end;
        }

        // A new command invalidates the old ending. Clearing the recorded
        // command increments its revision once; remain visible after later
        // autonomous votes, but never attach it to a different order.
        public OrderEnd Read(uint revision, bool hasCommand)
            => !hasCommand && unchecked(_revision + 1u) == revision ? _end : OrderEnd.None;

        public static OrderEnd Movement(bool reached, bool blocked)
            => reached ? OrderEnd.ReachedPoint : blocked ? OrderEnd.NoPassage : OrderEnd.StoppedShort;
    }

    public enum GroupOrderState { Unordered, Pending, Matching, Independent, Hesitating, Blocked, Refused }

    public static class OrderIntegrity
    {
        // A recorded order verdict can survive cancellation until the next AOS tick.
        public static bool IsEndedOrderVote(bool hasOrder, bool recordedOrder)
            => !hasOrder && recordedOrder;

        // A path failure can remain relevant immediately after the order
        // was cleared by the executor. Never bury that fact in "in formation".
        public static GroupOrderState GroupState(bool hasOrder, bool blocked, bool current,
            bool refused, bool hesitated, bool matching)
        {
            if (blocked) return GroupOrderState.Blocked;
            if (!hasOrder) return GroupOrderState.Unordered;
            if (!current) return GroupOrderState.Pending;
            if (hesitated) return GroupOrderState.Hesitating;
            if (refused) return GroupOrderState.Refused;
            return matching ? GroupOrderState.Matching : GroupOrderState.Independent;
        }

        public static int GroupPriority(GroupOrderState state)
        {
            switch (state)
            {
                case GroupOrderState.Refused: return 3;
                case GroupOrderState.Blocked: return 2;
                case GroupOrderState.Hesitating: return 1;
                default: return 0;
            }
        }

        // Only a settled, checked route for the same outstanding order
        // may be called blocked. Waiting or being outside range is not proof.
        public static bool ConfirmedNoPassage(bool sameRequest, bool settled,
            bool withinReach, bool pathFound, bool complete, bool partialEndInReach)
            => sameRequest && settled && !withinReach &&
                (!pathFound || (!complete && !partialEndInReach));

        public static bool RelevantPathFailure(uint failedRevision, uint currentRevision, bool hasOrder)
            => hasOrder ? failedRevision == currentRevision :
                unchecked(failedRevision + 1u) == currentRevision;

        public static bool MayTeachReview(bool bothAlive, bool kin, bool hasRealVote, bool alreadyTaught)
            => bothAlive && kin && hasRealVote && !alreadyTaught;
        /// <summary>Unknown identity is never evidence of a personal relationship.</summary>
        public static bool SameKnownTarget(string expectedId, string actualId)
            => !string.IsNullOrEmpty(expectedId) && !string.IsNullOrEmpty(actualId)
                && string.Equals(expectedId, actualId, System.StringComparison.Ordinal);

        /// <summary>
        /// An Idle vote while a player's command is still pending is a
        /// hesitation/choice to stand, not permission for camp-life AI to
        /// start another move. Without orders, autonomous camp activity is
        /// legitimate.
        /// </summary>
        public static bool MayRoamCamp(bool decidedIdle, bool hasCommand)
            => decidedIdle && !hasCommand;

        /// <summary>
        /// A single repeated vote should not pause and announce the very
        /// same refusal every second. The next distinct order gets a fresh
        /// visible refusal even when its memory event is in cooldown.
        /// </summary>
        public static bool ShouldPresentRefusal(bool presented, uint presentedRevision, uint currentRevision)
            => !presented || presentedRevision != currentRevision;

        /// <summary>
        /// Reject an action decided before the latest order was issued or
        /// cancelled. The next AOS tick will vote again in the new context.
        /// </summary>
        public static bool MayExecuteDelayed(uint decidedForRevision, uint currentRevision)
            => decidedForRevision == currentRevision;

        /// <summary>
        /// A whispered bargain must change the effective decision ONLY when
        /// the soul was going to hesitate or act against the active command.
        /// An independent Attack under an Attack order is still the soul's
        /// own matching choice, not obedience purchased by Whisper.
        /// </summary>
        public static bool MustCompelByWhisper(
            bool hasCommand, bool persuaded, bool hesitated,
            bool chosenActionSatisfiesOrder)
            => hasCommand && persuaded &&
               (hesitated || !chosenActionSatisfiesOrder);

        /// <summary>
        /// Execute must not overwrite a naturally matching AOS action just
        /// because Whisper consent remains active. It also must not execute
        /// compelled obedience after the command revision has changed.
        /// </summary>
        public static bool MayApplyWhisperOverride(
            bool alreadyObeyAction, bool currentCommandDecision,
            bool lastDecisionWasCompelled, bool stillPersuaded)
            => !alreadyObeyAction && currentCommandDecision &&
               lastDecisionWasCompelled && stillPersuaded;

        /// <summary>
        /// A successful whisper buys obedience to ONE specific order, not
        /// to any future order during the next twenty seconds. The soul's
        /// natural vote still exists, but it must not be misreported as
        /// the physical action when the whisper is accepted.
        /// </summary>
        public static bool WhisperApplies(
            uint consentRevision, uint activeRevision, bool hasCommand,
            float until, float now)
            => hasCommand && consentRevision == activeRevision &&
               !float.IsNaN(now) && !float.IsInfinity(now) &&
               !float.IsNaN(until) && !float.IsInfinity(until) && now <= until;
    }
}
