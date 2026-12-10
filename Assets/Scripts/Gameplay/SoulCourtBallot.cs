using System;
using System.Collections.Generic;
using Sinbinder.AOS;

namespace Sinbinder.Gameplay
{
    internal readonly struct CourtVote
    {
        public readonly float Left;
        public readonly float Right;
        public readonly VoteEvidence LeftEvidence;
        public readonly VoteEvidence RightEvidence;
        public readonly bool HasOtherWeight;
        public float Net => Right - Left;
        public bool HasPreference => Left != Right;
        public bool HasWeight => Left != 0f || Right != 0f;

        public CourtVote(float left, float right, bool hasOtherWeight = false,
            VoteEvidence leftEvidence = VoteEvidence.None, VoteEvidence rightEvidence = VoteEvidence.None)
        {
            Left = left;
            Right = right;
            LeftEvidence = leftEvidence;
            RightEvidence = rightEvidence;
            HasOtherWeight = hasOtherWeight;
        }
    }

    /// <summary>The two options shown on the scales and their recorded weights.</summary>
    internal sealed class SoulCourtBallot
    {
        private readonly Dictionary<string, CourtVote> _votes = new();
        public ActionType Left { get; }
        public ActionType Right { get; }
        public IReadOnlyDictionary<string, CourtVote> Votes => _votes;
        public float VoiceMargin { get; }
        public float Margin { get; }
        public float Reach { get; }

        public SoulCourtBallot(Decision decision, IReadOnlyList<Vote> votes)
        {
            Left = decision.Hesitated ? decision.TopContender : ActionType.ObeyCommand;
            Right = decision.Hesitated || decision.Action == ActionType.ObeyCommand
                ? decision.RunnerUp : decision.Action;

            if (Left != Right)
                foreach (var vote in votes)
                {
                    _votes.TryGetValue(vote.Module, out var current);
                    if (vote.Action == Left)
                        _votes[vote.Module] = new CourtVote(current.Left + vote.Voice, current.Right, current.HasOtherWeight,
                            current.LeftEvidence | vote.Evidence, current.RightEvidence);
                    else if (vote.Action == Right)
                        _votes[vote.Module] = new CourtVote(current.Left, current.Right + vote.Voice, current.HasOtherWeight,
                            current.LeftEvidence, current.RightEvidence | vote.Evidence);
                    else if (vote.Voice != 0f)
                        _votes[vote.Module] = new CourtVote(current.Left, current.Right, true, current.LeftEvidence, current.RightEvidence);
                }

            float voiceMargin = 0f, reach = 1f;
            foreach (var vote in _votes.Values)
            {
                voiceMargin += vote.Net;
                reach += Math.Abs(vote.Net);
            }
            VoiceMargin = voiceMargin;

            var tally = decision.Tally;
            if (tally != null && tally.TryGetScore(Left, out float left) && tally.TryGetScore(Right, out float right))
            {
                Margin = right - left;
                Reach = Math.Max(reach + Math.Abs(Margin - voiceMargin), Math.Max(Math.Abs(left), Math.Abs(right)));
            }
            else
            {
                Margin = voiceMargin;
                Reach = reach;
            }
        }

        public string Loudest()
        {
            string module = null;
            float strongest = 0f;
            foreach (var pair in _votes)
            {
                float net = pair.Value.Net;
                if ((Margin < 0f && net < 0f || Margin > 0f && net > 0f) && Math.Abs(net) > strongest)
                {
                    module = pair.Key;
                    strongest = Math.Abs(net);
                }
            }
            return module;
        }

        public float Adjustment(DecisionTally tally, ScoreSource source)
        {
            float margin = 0f;
            if (tally == null || Left == Right) return margin;
            foreach (var adjustment in tally.Adjustments)
            {
                if (adjustment.Source != source) continue;
                if (adjustment.Action == Left) margin -= adjustment.Amount;
                if (adjustment.Action == Right) margin += adjustment.Amount;
            }
            return margin;
        }
    }
}
