// Assets/Scripts/AOS Engine/Decision.cs
// Перевод: текст через Loc
using System;
using System.Collections.Generic;
using Sinbinder.Core;
using Sinbinder.Gameplay;

namespace Sinbinder.AOS
{
    /// <summary>Один голос души за одно действие — строка раскладки (<see cref="BehaviourResolver.Ballot"/>).</summary>
    public readonly struct Vote
    {
        public readonly string Module;
        public readonly ActionType Action;
        public readonly float Voice;
        internal readonly VoteEvidence Evidence;

        public Vote(string module, ActionType action, float voice) : this(module, action, voice, VoteEvidence.None) { }

        internal Vote(string module, ActionType action, float voice, VoteEvidence evidence)
        {
            Module = module;
            Action = action;
            Voice = voice;
            Evidence = voice == 0f ? VoteEvidence.None : evidence;
        }
    }

    [Flags]
    internal enum VoteEvidence
    {
        None = 0,
        PocketGold = 1 << 0,
        UnpaidMissions = 1 << 1,
        RememberedRescue = 1 << 2,
        RememberedBetrayal = 1 << 3,
        RememberedMurder = 1 << 4,
        RememberedAllyDeath = 1 << 5,
        RememberedLoot = 1 << 6,
        WrathForAttack = 1 << 7,
        ImpatienceForAttack = 1 << 8
    }

    internal enum ScoreSource { Equipment, Perk, Strategy, CaptureMode }

    internal readonly struct ScoreAdjustment
    {
        public readonly ActionType Action;
        public readonly ScoreSource Source;
        public readonly float Amount;

        public ScoreAdjustment(ActionType action, ScoreSource source, float amount)
        {
            Action = action;
            Source = source;
            Amount = amount;
        }
    }

    /// <summary>The adjudicated scores and their evidence from a single evaluation.</summary>
    internal sealed class DecisionTally
    {
        private readonly Dictionary<ActionType, float> _scores;
        public IReadOnlyList<Vote> Votes { get; }
        public IReadOnlyList<ScoreAdjustment> Adjustments { get; }
        public DecisionProfile Profile { get; }

        internal DecisionTally(Dictionary<ActionType, float> scores, List<Vote> votes,
            List<ScoreAdjustment> adjustments, DecisionProfile profile)
        {
            _scores = scores;
            Votes = Array.AsReadOnly(votes.ToArray());
            Adjustments = adjustments.AsReadOnly();
            Profile = profile;
        }

        public bool TryGetScore(ActionType action, out float score) => _scores.TryGetValue(action, out score);
    }

    /// <summary>The parts of the warrior's state that the Court narrates.</summary>
    internal sealed class DecisionProfile
    {
        private readonly float[] _spectra;
        public string Name { get; }
        public Gender Gender { get; }
        public ShellType Shell { get; }
        public MoralType Moral { get; }

        internal DecisionProfile(Warrior warrior, Soul soul = null)
        {
            var data = warrior.Soul;
            _spectra = soul?.Spectra ?? data?.CopySpectra();
            Name = warrior.DisplayName;
            Gender = warrior.Gender;
            Shell = warrior.Shell;
            Moral = data?.Moral ?? MoralType.Neutral;
        }

        public float Get(SinType sin) => _spectra != null ? _spectra[(int)sin] : 0f;
    }

    /// <summary>
    /// Итог голосования вместе с причиной.
    ///
    /// Раньше резолвер возвращал только ActionType и выбрасывал всё
    /// остальное в Debug.Log. Из-за этого объяснить игроку решение было
    /// нечем: причина существовала полсекунды и исчезала. Теперь причина
    /// уезжает наверх вместе с действием — из неё строится подсказка
    /// при наведении и строка журнала.
    /// </summary>
    public struct Decision
    {
        internal DecisionTally Tally { get; set; }

        /// <summary>Что воин будет делать.</summary>
        public ActionType Action;

        /// <summary>ModuleID модуля, который дал победившему действию больше всех очков.</summary>
        public string TopModule;

        /// <summary>
        /// Что победило до порога колебания. При Hesitated поле Action
        /// становится Idle, а здесь остаётся настоящий лидер — иначе
        /// нечем объяснить, между чем именно воин выбирал.
        /// </summary>
        public ActionType TopContender;

        /// <summary>Что было вторым — то, чем воин пожертвовал.</summary>
        public ActionType RunnerUp;

        /// <summary>Разрыв между первым и вторым, в очках.</summary>
        public float Gap;

        /// <summary>
        /// Уверенность: разрыв в долях от громкости победившего голоса.
        /// Ноль — полная мука выбора, единица — решение без спора.
        ///
        /// Голыми очками уверенность измерять нельзя: в тихом лагере весь
        /// счёт лежит около нуля, и отрыв в семь очков там — уверенная
        /// победа, а в гуще боя те же семь очков при счёте под сотню —
        /// настоящее колебание. Один и тот же разрыв значит разное.
        /// </summary>
        public float Confidence;

        /// <summary>Уверенность ниже порога: воин колеблется, действие — Idle.</summary>
        public bool Hesitated;

        /// <summary>Приказ был отдан и проиграл голосование.</summary>
        public bool RefusedCommand;

        /// <summary>
        /// Отказ взвешен «от противного» (<see cref="Counterfactual"/>):
        /// поле <see cref="Decisive"/> — правда, а не пусто по умолчанию.
        /// </summary>
        public bool Weighed;

        /// <summary>
        /// Причина, без которой приказ был бы исполнен. None при Weighed —
        /// ни одна поодиночке не решает: решил характер.
        /// </summary>
        public Counterfactual.Factor Decisive;

        /// <summary>
        /// Вторая причина пары: отказ держался на двух причинах сразу,
        /// без обеих вместе приказ был бы исполнен. None — не пара.
        /// </summary>
        public Counterfactual.Factor DecisiveAlso;

        internal int? DecisiveItemSlot { get; set; }
        internal int? DecisiveAlsoItemSlot { get; set; }
        internal string DecisiveItemName { get; set; }
        internal string DecisiveAlsoItemName { get; set; }

        /// <summary>
        /// Голос души, без которого приказ был бы исполнен (второй круг,
        /// когда ни одна причина положения не решает). Null — всё разом.
        /// </summary>
        public string DecisiveVoice;

        /// <summary>
        /// Особенность души (<see cref="Traits"/>), без которой приказ был бы исполнен: третий круг,
        /// между причинами положения и голосами. Null — не решала ни одна (26.11).
        /// </summary>
        public string DecisiveTrait;
    }
}
