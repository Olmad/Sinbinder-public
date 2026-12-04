// Assets/Scripts/AOS Engine/AOSWarriorWrapper.cs
// Перевод: текст через Loc
using UnityEngine;
using System.Collections.Generic;
using Sinbinder.Gameplay;
using Sinbinder.Core;

namespace Sinbinder.AOS
{
    [RequireComponent(typeof(Warrior))]
    public class AOSWarriorWrapper : MonoBehaviour
    {
        private Warrior _warrior;
        private BehaviourResolver _resolver;
        private Damageable _self;

        // Кэш спрайтов для иконок решений
        private static Dictionary<string, Sprite> _iconCache = new();

        public ActionType LastDecision { get; private set; }

        private readonly ExecutionObservation<ActionType> _execution = new();
        private readonly OrderEndObservation _orderEnd = new();
        private readonly ChoiceEpisodeHistory<ActionType> _choices = new();
        public IReadOnlyList<ChoiceEpisodeHistory<ActionType>.Entry> RecentChoices => _choices.Entries;
        public OrderEnd LastOrderEnd => _warrior == null ? OrderEnd.None :
            _orderEnd.Read(_warrior.CommandRevision, _warrior.HasCommand);

        private void FinishObservedOrder(OrderEnd end)
        {
            bool record = _warrior.Team == Team.Player && _warrior.HasCommand;
            if (record) _orderEnd.Record(_warrior.CommandRevision, end);
            _warrior.ClearCommand();
            if (record && LastOrderEnd == end)
                FindFirstObjectByType<UI.BattleLogUI>()?.OrderEnded(_warrior, end);
        }
        public ExecutionAttempt LatestAttempt => _warrior == null ? ExecutionAttempt.None :
            _execution.Current(_warrior.CommandRevision, LastDecision);
        public ObservedEffect LastObservedEffect => _execution.LastEffect;
        public bool HasObservedEffectOrigin => _execution.LastEffectVote != 0;
        public bool EffectMatchesLatestVote => _warrior != null &&
            _execution.IsEffectFor(_warrior.CommandRevision, LastDecision);

        public ulong ObservationToken(ActionType action)
            => _warrior != null && _warrior.Team == Team.Player
                ? _execution.VoteToken(_warrior.CommandRevision, action) : 0;

        private void NoteAttempt(ActionType action, ExecutionAttempt attempt)
        {
            if (_warrior != null && _warrior.Team == Team.Player)
            {
                _execution.Attempt(_warrior.CommandRevision, action, attempt);
                _choices.RecordAttempt(ObservationToken(action), attempt);
            }
        }

        public void ObserveEffect(ObservedEffect effect, ulong origin = 0)
        {
            if (_warrior != null && _warrior.Team == Team.Player)
            {
                _execution.Observe(effect, origin);
                _choices.Observe(origin, effect);
            }
        }

        /// <summary>Последнее решение вместе с причиной. Читают подсказка и журнал.</summary>
        public Decision LastDecisionDetail { get; private set; }

        /// <summary>
        /// Exact 13-module votes captured when this decision was made.
        /// This is the real decision's ballot, not a re-simulation using
        /// a later HP, emotion, strategy or situation.
        /// Only player-side warriors keep this UI snapshot.
        /// </summary>
        public IReadOnlyList<Vote> LastDecisionBallot { get; private set; }
        public IReadOnlyList<TraitContribution> LastTraitContributions { get; private set; }
        public CommandKind LastDecisionOrderKind { get; private set; }

        /// <summary>Unmodified thirteen-voice vote, before any explicit whisper agreement.</summary>
        public Decision NaturalDecisionDetail { get; private set; }

        /// <summary>True if an accepted whisper changed the actual action to obedience.</summary>
        public bool LastWhisperCompelled { get; private set; }

        /// <summary>Контекст последнего решения. Нужен генератору фраз.</summary>
        public DecisionContext LastContext { get; private set; }

        // A review is not the live decision. Keep one actual ordered vote
        // even after the command finishes and ordinary camp ticks resume.
        public sealed class OrderReview
        {
            public readonly Decision Natural;
            public readonly DecisionContext Context;
            public readonly IReadOnlyList<Vote> Ballot;
            public readonly CommandKind Kind;
            public readonly bool Compelled;

            internal OrderReview(Decision natural, DecisionContext context,
                IReadOnlyList<Vote> ballot, CommandKind kind, bool compelled)
            {
                Natural = natural;
                Context = context;
                Ballot = ballot;
                Kind = kind;
                Compelled = compelled;
            }
        }

        private readonly OrderReviewHistory<OrderReview> _orderReview = new();
        public OrderReview LatestOrderedVote { get; private set; }
        public bool PrepareDisplayedReview(OrderReview review) => _orderReview.PrepareDisplay(review);
        public bool PinDisplayedReview(OrderReview review) => _orderReview.Pin(review);
        public void CancelDisplayedReview(OrderReview review) => _orderReview.CancelDisplay(review);

        private bool _orderedMoveRequested, _pathFailed;
        private uint _orderedMoveRevision, _pathFailureRevision;
        private Vector3 _orderedMoveTarget;
        private float _pathNoticeUntil;
        public bool OrderBlocked => _warrior != null && _pathFailed &&
            OrderIntegrity.RelevantPathFailure(_pathFailureRevision, _warrior.CommandRevision, _warrior.HasCommand);
        public bool NoPassageNotice => OrderBlocked && Time.unscaledTime < _pathNoticeUntil;

        public bool TryGetOrderReview(out OrderReview review, out bool historical)
        {
            review = null;
            historical = false;
            return _warrior != null && !_warrior.IsDead && _warrior.Team == Team.Player &&
                !OrderBlocked && _orderReview.TryGet(_warrior.HasCommand, _warrior.CommandRevision,
                    out review, out historical);
        }

        // Identity of the exact context used by the last AOS evaluation.
        // The UI-facing LastContext above is a copy, never an event identity.
        private DecisionContext _lastDecisionSourceContext;

        /// <summary>
        /// Confirm this refusal event belongs to the current AOS evaluation.
        /// Equal decisions and command revisions can occur on successive ticks.
        /// </summary>
        public bool IsSourceOfLastCommandDecision(Decision decision, DecisionContext sourceContext) =>
            sourceContext != null &&
            object.ReferenceEquals(_lastDecisionSourceContext, sourceContext) &&
            HasCurrentCommandDecision &&
            LastDecisionDetail.Equals(decision);

        /// <summary>Identity of the command for which LastDecisionDetail was calculated.</summary>
        public uint LastDecisionCommandRevision { get; private set; }

        /// <summary>Never display a previous command's refusal as the current verdict.</summary>
        public bool HasCurrentCommandDecision =>
            _warrior != null && _warrior.HasCommand &&
            LastContext != null && LastContext.HasCommand &&
            LastDecisionCommandRevision == _warrior.CommandRevision;

        void Awake()
        {
            _warrior = GetComponent<Warrior>();
            _self = GetComponent<Damageable>();
            _goal = GetComponent<HunterGoal>();
            _resolver = new BehaviourResolver();
        }

        public ActionType Decide()
        {
            if (_self != null && _self.IsDead) return ActionType.Idle;

            // Приказ уезжает в контекст. Без второго аргумента HasCommand
            // всегда оставался false, LoyaltyModule возвращал ноль,
            // и ObeyCommand не мог победить ни при каких условиях.
            var cmd = _warrior.Command;
            DecisionContext context;
            using (Core.Cost.Of("decide.context")) context = CombatDecisionContext.Create(_warrior, cmd.TypeName);

            // A replay of a real vote must use the real original votes:
            // capture alongside decision scoring instead of recomputing
            // at the next J keypress. Enemy votes need no player UI log.
            List<Vote> ballot = _warrior.Team == Team.Player
                ? new List<Vote>(96) : null;
            List<TraitContribution> traitWitness = ballot != null ? new List<TraitContribution>(4) : null;
            Decision decision;
            using (Core.Cost.Of("decide.vote"))
                decision = _resolver.DecideDetailed(_warrior, context, ballot, traitWitness);

            // The thirteen voices ALWAYS vote honestly. Whisper is an
            // explicit external bargain; it changes the effective action,
            // not the votes. Preserve the raw result for the Soul Court.
            NaturalDecisionDetail = decision;
            // Accepting Whisper does not erase a naturally matching vote.
            // Attack under an Attack order, for example, already fulfils
            // the command without external compulsion.
            LastWhisperCompelled = OrderIntegrity.MustCompelByWhisper(
                context.HasCommand, Gameplay.Whisper.Persuaded(_warrior),
                decision.Hesitated, context.SatisfiedBy(decision.Action));
            if (LastWhisperCompelled)
            {
                decision.Action = ActionType.ObeyCommand;
                decision.RefusedCommand = false;
                decision.Hesitated = false;
            }

            // Смена действия — до присваивания: объявлять надо начало
            // поступка, а не каждый тик, пока он длится. Бежать можно
            // полминуты, и «сбегает» полминуты подряд — это не событие,
            // а мигающая надпись.
            bool changed = decision.Action != LastDecision;

            _lastDecisionSourceContext = context;
            LastContext = context.Copy();
            if (context.RecentMemories != null)
                LastContext.RecentMemories = new List<MemoryRecord>(context.RecentMemories);
            LastDecisionBallot = ballot;
            LastTraitContributions = traitWitness?.AsReadOnly();
            LastDecisionOrderKind = cmd.Kind;
            LastDecisionCommandRevision = _warrior.CommandRevision;
            LastDecisionDetail = decision;
            LastDecision = decision.Action;
            if (_warrior.Team == Team.Player)
            {
                _execution.Begin(LastDecisionCommandRevision, LastDecision);
                // Record only actual autonomous votes. Ordinary Idle breaks
                // an episode, but is not itself a significant new entry.
                var entry = _choices.Record(ObservationToken(LastDecision), !context.HasCommand,
                    LastDecision != ActionType.Idle || decision.Hesitated, LastDecision, decision.Hesitated,
                    LastDecisionCommandRevision);
                if (entry != null)
                    entry.Describe(decision.Hesitated ? Loc.T("Колеблется") : PhraseGenerator.Doing(LastDecision),
                        PhraseGenerator.Reason(_warrior, context, decision));
            }
            else _choices.BreakContinuity();

            // The per-tick list and context copy above are replaced, not
            // reused. Keep their original references as a single record.
            if (context.HasCommand && ballot != null && ballot.Count > 0)
            {
                LatestOrderedVote = new OrderReview(NaturalDecisionDetail, LastContext,
                        ballot.AsReadOnly(), LastDecisionOrderKind, LastWhisperCompelled);
                _orderReview.Record(true, LastDecisionCommandRevision, LatestOrderedVote);
                if (decision.RefusedCommand || decision.Hesitated)
                {
                    _pathFailed = false;
                    CourtCaller.Present(_warrior, decision, context);
                }
            }

            // Зовут на себя, а решено бить — кого? Решают те же голоса
            // (BehaviourResolver.TakesBait): ведётся — бьёт зовущего.
            _bait = null;
            if (context.Provoked && decision.Action == ActionType.Attack)
            {
                bool takes = _resolver.TakesBait(_warrior, context, out _);
                if (takes) _bait = context.Provoker;
                Provocation.Answer(_warrior, takes);
            }

            if (decision.RefusedCommand)
                using (Core.Cost.Of("decide.refused")) AOSEventHub.Instance?.OnCommandRefused(_warrior, decision, context);
            else if (changed && !LastWhisperCompelled)
                using (Core.Cost.Of("decide.selfwilled")) AOSEventHub.Instance?.OnSelfWilled(_warrior, decision, context);

            return LastDecision;
        }

        public void Execute(ActionType action)
        {
            if (_self != null && _self.IsDead) return;

            // Охотник пришёл убивать: враг рядом — он не стоит, что бы ни шептал грех. Стоящий у лагеря охотник
            // читался поломкой, а не характером (трейлер 29.10: охотники и наши стояли друг против друга; 59-PATH,
            // «набег как зрелище»). Грех у охотника — в том, как бьёт и когда бежит, а не в «стоять или нет».
            if (_goal != null && action == ActionType.Idle && LastContext != null && LastContext.NearbyEnemies > 0)
                action = ActionType.Attack;

            // Охотник бежит и оторвался — дальше 30 м от всех, кто его бьёт: он сбежал, поле его больше не держит.
            // Иначе раненый уходил в лес живым, «поле чисто» не наступало, и вторая волна набега не выходила
            // никогда (проход демо 31.10: «первая волна положена — не дождались», Ульрих и Бертрам у z≈66).
            // Или бежит уже восемь секунд кряду: у края поля его не догонят — он ушёл в лес (проход 31.10, w3110b:
            // беглецы стояли у края, за ними гнались, и душа павшего там легла туда, куда не дойти).
            if (_goal != null && action != ActionType.Flee) _fleeSince = -1f;
            else if (_goal != null && _fleeSince < 0f) _fleeSince = Time.time;
            if (_goal != null && action == ActionType.Flee && (Escaped() || Time.time - _fleeSince > FleeOut))
            {
                Debug.Log($"[НАБЕГ] {_warrior.DisplayName} сбежал с поля");
                CombatManager.Instance?.ReportEnemyRetreat(_self);
                Destroy(gameObject);
                return;
            }

            // The actual decision is authoritative. Do not turn an
            // independent matching action into obedience merely because
            // old Whisper consent remains active. A newer order invalidates
            // the prior compelled decision, too.
            if (OrderIntegrity.MayApplyWhisperOverride(
                action == ActionType.ObeyCommand, HasCurrentCommandDecision,
                LastWhisperCompelled,
                _warrior != null && Gameplay.Whisper.Persuaded(_warrior)))
                action = ActionType.ObeyCommand;

            if (action != ActionType.ObeyCommand || !_warrior.HasCommand)
                _orderedMoveRequested = false;

            // Охотник без врага рядом идёт к своей цели, что бы ни выбрал голос
            // (HunterGoal): первая волна — к костру, вторая — по следу
            // Инквизитора. Рядом кто-то есть — решает голос, как у всех.
            if (Hunting(action, out var goal))
            {
                ShowDecisionIcon(ActionType.Attack);
                var legs = GetComponent<UnitMover>();
                if (legs != null) legs.CommandMove(goal);
                NoteAttempt(LastDecision, legs != null ? ExecutionAttempt.MoveRequested : ExecutionAttempt.NoMover);
                return;
            }

            // Жизнь в лагере (docs/32-CAMP.md): решил «стоять» — стоит там,
            // куда тянет душа. Голос решил что, лагерь — где.
            if (OrderIntegrity.MayRoamCamp(action == ActionType.Idle, _warrior.HasCommand) &&
                CampLife.Where(_warrior, out var spot, out _))
            {
                ShowDecisionIcon(action);
                var legs = GetComponent<UnitMover>();
                if (legs != null)
                {
                    legs.CommandMove(spot);
                    NoteAttempt(action, ExecutionAttempt.MoveRequested);

                    // Дошёл — лицом к делу: к огню, к столу, к собеседнику.
                    if (CampLife.Facing(_warrior, out var look)) legs.Face(look);
                }
                else NoteAttempt(action, ExecutionAttempt.NoMover);
                return;
            }

            // Holding a defensive post is compatible with choosing to
            // attack an enemy who is already in range. It is NOT a license
            // to chase an enemy across the map and abandon the post.
            if (_warrior != null && _warrior.HasCommand &&
                _warrior.Command.Kind == CommandKind.Defend &&
                (action == ActionType.Attack || action == ActionType.Idle))
            {
                ShowDecisionIcon(action);
                ExecuteDefenseAtPost();
                return;
            }

            ShowDecisionIcon(action);
            switch (action)
            {
                case ActionType.Idle:
                    // AOS hesitation must actually stop the previous move.
                    // TryExecuteSkill(Idle) used to leave a NavMesh path alive.
                    var idleMover = GetComponent<UnitMover>();
                    if (idleMover != null) { idleMover.Stop(); NoteAttempt(action, ExecutionAttempt.StopRequested); }
                    else NoteAttempt(action, ExecutionAttempt.NoMover);
                    break;
                case ActionType.Attack: ExecuteAttack(); break;
                case ActionType.Flee: ExecuteFlee(); break;
                case ActionType.Loot: ExecuteLoot(); break;
                case ActionType.SaveAlly: ExecuteSaveAlly(); break;
                case ActionType.ObeyCommand:
                    if (_warrior.HasCommand) NoteAttempt(action, ExecutionAttempt.CommandRequested);
                    ExecuteCommand(); break;
                case ActionType.AcceptBribe:
                    bool wasOurs = _warrior.Team == Team.Player;
                    _warrior.Team = wasOurs ? Team.Enemy : Team.Player;

                    // Поля мало. CombatManager решает, кто кому враг,
                    // по спискам, а не по полю Team: GetEnemies спрашивает
                    // «в каком ты списке». До 17 сентября перебежчик менял
                    // только надпись — оставался в списке своих, продолжал
                    // бить своих новых друзей, а конец боя считал его нашим.
                    // UpdateTeam для этого и написан, и не звался ниоткуда
                    // (правило orphans, 11-MISSING.md §5).
                    var body = GetComponent<Damageable>();
                    if (body != null && CombatManager.Instance != null)
                        CombatManager.Instance.UpdateTeam(body, _warrior.Team);

                    Debug.Log($"[AOS] {_warrior.DisplayName} принял подкуп и перешёл на сторону противника!");

                    // Предательство надо объявить, иначе его никто
                    // не заметит. Обработчик написан целиком — злость
                    // командира, отряд рядом, запись в память с весом
                    // MemoryBetrayalStrengthMultiplier (-40, сильнейшее
                    // число в конфиге) — и до 14 сентября его не звал
                    // никто. Воин уходил к чужим, и всем было всё равно.
                    if (wasOurs) AOSEventHub.Instance?.OnBetrayal(_warrior, Commander());
                    break;
                default:
                    TryExecuteSkill(action);
                    break;
            }
        }

        /// <summary>
        /// Исполнение того, что велел игрок. Ветки не было вовсе:
        /// ObeyCommand проваливался в default, оттуда в TryExecuteSkill,
        /// не находил подходящего умения и вырождался в Idle.
        /// То есть подчинение исполнялось как «стоять на месте».
        /// </summary>
        private bool _hasObeyedOrder;
        private uint _obeyedOrderRevision;
        private float _siegeReady;

        /// <summary>
        /// Бить трон или дверь (54-TUG.md: «конец партии — уничтожение тронов»): дойти до вещи и бить её
        /// тем же уроном и темпом, что и тело (AutoAttack), — у вещи нет ни защиты, ни сдачи.
        /// </summary>
        private void Siege(Sturdy target, UnitMover mover)
        {
            var hit = target.GetComponentInChildren<Collider>();
            var near = hit != null ? hit.ClosestPoint(transform.position) : target.transform.position;
            var auto = GetComponent<AutoAttack>();
            float range = (auto != null ? auto.AttackRange : 2f) + 0.4f;
            bool reach = Vector3.Distance(new Vector3(transform.position.x, near.y, transform.position.z), near) <= range;
            if (mover != null) { if (reach) mover.Stop(); else mover.CommandMove(near); }
            if (!reach || Time.time < _siegeReady) return;

            _siegeReady = Time.time + SiegeBeat;
            target.TakeDamage(auto != null ? auto.AttackDamage : 6f, _warrior);
            var to = near - transform.position; to.y = 0f;
            if (to.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(to);
            GetComponent<WarriorAnimation>()?.Struck();
        }

        /// <summary>Удар по трону или двери — раз в столько секунд.</summary>
        private const float SiegeBeat = 1.3f;

        // Report the execution obstacle separately from the recorded vote.
        // Check a previous actual request before issuing another SetDestination,
        // which can temporarily make the path pending again.
        private bool OrderedMove(UnitMover mover, Vector3 to, float reach)
        {
            if (mover == null) return false;
            uint revision = _warrior.CommandRevision;
            bool same = _orderedMoveRequested && revision == _orderedMoveRevision &&
                (to - _orderedMoveTarget).sqrMagnitude < 0.25f;
            bool blocked = same && mover.ConfirmedNoPassage(to, reach);
            if (blocked)
            {
                bool first = !_pathFailed || _pathFailureRevision != revision;
                _pathFailed = true;
                _pathFailureRevision = revision;
                _pathNoticeUntil = Time.unscaledTime + 5f;
                if (first && _warrior.Team == Team.Player)
                    FindFirstObjectByType<UI.BattleLogUI>()?.Write(
                        Loc.F("{0}: нет прохода. Воин принял приказ, но не может добраться.", Loc.Name(_warrior.DisplayName)));
            }
            else if (!same || mover.IsMoving || Vector3.Distance(transform.position, to) <= reach)
                _pathFailed = false;
            _orderedMoveRequested = true;
            _orderedMoveRevision = revision;
            _orderedMoveTarget = to;
            mover.CommandMove(to);
            return blocked;
        }

        private void ExecuteCommand()
        {
            var cmd = _warrior.Command;
            if (!cmd.IsSet) { Execute(ActionType.Idle); return; }

            // Послушал Греховода — привыкает слушать его, а приказ по душе — сильнее (Favor, 54-TUG.md):
            // раз на приказ, а не каждый такт.
            // A purchased whisper is not earned trust. The player has
            // bought this action, not proved that the soul trusts its Lord.
            if (!LastWhisperCompelled && !string.IsNullOrEmpty(cmd.Lord) &&
                (!_hasObeyedOrder || _obeyedOrderRevision != _warrior.CommandRevision))
            {
                _hasObeyedOrder = true;
                _obeyedOrderRevision = _warrior.CommandRevision;
                Favor.Obeyed(_warrior, cmd);
            }

            var mover = GetComponent<UnitMover>();

            switch (cmd.Kind)
            {
                case CommandKind.Attack:
                    if (cmd.Target != null)
                    {
                        var dmg = cmd.Target.GetComponent<Damageable>();
                        if (dmg != null && !dmg.IsDead)
                        {
                            var autoAttack = GetComponent<AutoAttack>();
                            bool reach = autoAttack != null
                                && Vector3.Distance(transform.position, cmd.Target.transform.position) <= autoAttack.Reach;
                            // В досягаемости — стоит и бьёт; не дошёл — идёт. Раньше шёл
                            // и в досягаемости: упирался в цель грудью (п. 8 отзыва 21.10).
                            if (mover != null)
                            {
                                if (reach) { _pathFailed = false; mover.Stop(); }
                                else OrderedMove(mover, cmd.Target.transform.position,
                                    autoAttack != null ? autoAttack.Reach : 2f);
                            }
                            // Деяние за убийство — когда клинок дойдёт (AutoAttack.Land).
                            if (reach) autoAttack.ForceAttack(dmg);
                            NoteAttempt(ActionType.ObeyCommand, reach ? ExecutionAttempt.AttackRequested :
                                mover != null ? ExecutionAttempt.MoveRequested : ExecutionAttempt.NoMover);
                            return;
                        }

                        // Осада: трон или дверь склепа («Перетягивание», Sturdy) — не тело, а вещь.
                        var sturdy = cmd.Target.GetComponentInParent<Sturdy>();
                        if (sturdy != null && !sturdy.Broken)
                        {
                            Siege(sturdy, mover);
                            return;
                        }
                    }
                    // A vanished target is not proof of its death or of this warrior's kill.
                    var endedTarget = cmd.Target != null ? cmd.Target.GetComponent<Damageable>() : null;
                    var endedStructure = cmd.Target != null ? cmd.Target.GetComponentInParent<Sturdy>() : null;
                    FinishObservedOrder((endedTarget != null && endedTarget.IsDead) ||
                        (endedStructure != null && endedStructure.Broken) ? OrderEnd.TargetDown : OrderEnd.TargetUnavailable);
                    break;

                // Отход исполняется тем же движением, что и обычный переход:
                // разница между ними не в ногах, а в том, как приказ звучит
                // для характера и что считать его исполнением.
                case CommandKind.Move:
                case CommandKind.FallBack:
                    bool moveBlocked = OrderedMove(mover, cmd.Point, 1.5f);
                    // Дошёл — приказ исчерпан. Или дошёл, докуда пускают: точка
                    // в предмете или за толпой (22 октября: такие приказы висели
                    // вечно и выводили воина из жизни лагеря — «со временем всё
                    // замирает», отзыв автора п. 16).
                    bool moveReached = Vector3.Distance(transform.position, cmd.Point) < 1.5f;
                    if (moveReached || (Time.time - cmd.IssuedAt > 1f && (moveBlocked || (mover != null && mover.Arrived))))
                        FinishObservedOrder(OrderEndObservation.Movement(moveReached, moveBlocked));
                    else NoteAttempt(ActionType.ObeyCommand, mover != null ? ExecutionAttempt.MoveRequested : ExecutionAttempt.NoMover);
                    break;

                // Патруль: туда и обратно, пока не снимут. Драка по дороге —
                // уже решение голоса, а не маршрут.
                case CommandKind.Patrol:
                    var leg = cmd.Back ? cmd.From : cmd.Point;
                    OrderedMove(mover, leg, 1.5f);
                    NoteAttempt(ActionType.ObeyCommand, mover != null ? ExecutionAttempt.MoveRequested : ExecutionAttempt.NoMover);
                    if (Vector3.Distance(transform.position, leg) < 1.5f) _warrior.TurnPatrol();
                    break;

                // Атака с ходу: идти в точку. Бить по дороге — дело голоса,
                // и удар приказ исполняет (DecisionContext.SatisfiedBy).
                case CommandKind.AttackMove:
                    bool attackMoveBlocked = OrderedMove(mover, cmd.Point, 1.5f);
                    bool attackMoveReached = Vector3.Distance(transform.position, cmd.Point) < 1.5f;
                    if (attackMoveReached || (Time.time - cmd.IssuedAt > 1f && (attackMoveBlocked || (mover != null && mover.Arrived))))
                        FinishObservedOrder(OrderEndObservation.Movement(attackMoveReached, attackMoveBlocked));
                    else NoteAttempt(ActionType.ObeyCommand, mover != null ? ExecutionAttempt.MoveRequested : ExecutionAttempt.NoMover);
                    break;

                case CommandKind.Hold:
                    if (mover != null) mover.Stop();
                    NoteAttempt(ActionType.ObeyCommand, mover != null ? ExecutionAttempt.StopRequested : ExecutionAttempt.NoMover);
                    break;

                case CommandKind.Defend:
                    ExecuteDefenseAtPost();
                    break;
            }
        }

        /// <summary>
        /// Defend means HOLD this position and repel attackers who reached
        /// weapon range. An AOS Attack candidate may satisfy Defend, but
        /// must not turn into an unbounded pursuit.
        /// </summary>
        private void ExecuteDefenseAtPost()
        {
            var defenderMover = GetComponent<UnitMover>();
            defenderMover?.Stop();
            NoteAttempt(LastDecision, defenderMover != null ? ExecutionAttempt.StopRequested : ExecutionAttempt.NoMover);
            var aa = GetComponent<AutoAttack>();
            if (aa == null || CombatManager.Instance == null) return;

            Damageable closest = null;
            float closestDistance = float.MaxValue;
            foreach (var enemy in CombatManager.Instance.GetEnemies(gameObject))
            {
                if (enemy == null || enemy.IsDead) continue;
                float distance = Vector3.Distance(transform.position, enemy.transform.position);
                if (distance <= aa.Reach && distance < closestDistance)
                {
                    closest = enemy;
                    closestDistance = distance;
                }
            }
            if (closest != null)
            {
                aa.ForceAttack(closest);
                NoteAttempt(LastDecision, ExecutionAttempt.AttackRequested);
            }
        }

        /// <summary>Кто позвал на себя и на чей зов этот воин повёлся. Пусто — никто.</summary>
        private Warrior _bait;

        private void ExecuteAttack()
        {
            // Повёлся на зов — бьёт зовущего, пока тот жив: «враги не могут
            // от него отойти и атакуют только его» (автор, 30 сентября).
            Damageable target = null;
            if (_bait != null && !_bait.IsDead) target = _bait.GetComponent<Damageable>();
            if (target == null) target = FindBestTarget();
            if (target == null || target.IsDead) { NoteAttempt(ActionType.Attack, ExecutionAttempt.NoTarget); ExecuteLoot(); return; }
            var mover = GetComponent<UnitMover>();
            float dist = Vector3.Distance(transform.position, target.transform.position);
            // Проверка стояла ПОСЛЕ обращения: autoAttack.AttackRange
            // читался у того, кого могло не быть. У прологовых воинов
            // его и не было — значит на каждом решении Attack, у каждого,
            // дважды в секунду, летело исключение.
            var autoAttack = GetComponent<AutoAttack>();
            bool reach = autoAttack != null && dist <= autoAttack.Reach;   // лучник — с выстрела
            // В досягаемости — стоит; не дошёл — идёт (п. 8 отзыва 21.10).
            if (mover != null)
            {
                if (reach) mover.Stop(); else mover.CommandMove(target.transform.position);
            }
            // Деяние за убийство — когда клинок дойдёт (AutoAttack.Land).
            if (reach)
            {
                autoAttack.ForceAttack(target);
                NoteAttempt(ActionType.Attack, ExecutionAttempt.AttackRequested);
            }
            else NoteAttempt(ActionType.Attack, mover != null ? ExecutionAttempt.MoveRequested : ExecutionAttempt.NoMover);
        }

        private HunterGoal _goal;
        private float _fleeSince = -1f;
        private const float FleeOut = 8f;

        /// <summary>Никого из тех, кто его бьёт, ближе 30 м — сбежал.</summary>
        private bool Escaped()
        {
            if (CombatManager.Instance == null) return false;
            foreach (var w in CombatManager.Instance.GetEnemies(gameObject))
                if (w != null && !w.IsDead && (w.transform.position - transform.position).sqrMagnitude < 900f) return false;
            return true;
        }

        /// <summary>
        /// Идёт ли охотник к цели вместо выбранного. Только когда рядом
        /// (десять метров, <see cref="DecisionContext.NearbyEnemies"/>) драться
        /// не с кем, а голос выбрал стоять, грабить или бить кого-то вдали:
        /// тогда он не стоит, не бредёт к трупам и не гонится за дальним
        /// рядовым — он идёт туда, зачем пришёл. Бегство, спасение своего,
        /// умения — остаются голосу: они случаются, только когда рядом кто-то есть.
        /// </summary>
        private bool Hunting(ActionType action, out Vector3 where)
        {
            where = default;
            if (_goal == null) return false;
            if (LastContext != null && LastContext.NearbyEnemies > 0) return false;

            if (action != ActionType.Idle
             && action != ActionType.Loot
             && action != ActionType.Attack) return false;

            return _goal.TryGet(transform.position, out where);
        }

        /// <summary> Публичный метод для поиска лучшей вражеской цели. </summary>
        public Damageable FindBestTarget()
        {
            if (CombatManager.Instance == null) return null;
            var enemies = CombatManager.Instance.GetEnemies(gameObject);
            var leash = GetComponent<EventGuard>();   // страж события — на привязи у места
            Damageable best = null;
            float bestScore = float.MinValue;
            var memories = MemoryProcessor.Instance != null ? MemoryProcessor.Instance.GetMemories(_warrior) : null;
            foreach (var w in enemies)
            {
                if (w == null || w.IsDead) continue;
                if (leash != null && !leash.Within(w.transform.position)) continue;
                float dist = Vector3.Distance(transform.position, w.transform.position);

                // Тот же радиус, в котором враг виден для голоса. Было 15:
                // решивший гнаться за тем, кто в двадцати метрах, не находил
                // цели и шёл грабить.
                if (dist < CombatDecisionContext.SightRadius)
                {
                    float score = -dist + (1f - w.HP / w.MaxHP) * 50f + Grudge(memories, w);
                    if (score > bestScore) { bestScore = score; best = w; }
                }
            }
            return best;
        }

        /// <summary>
        /// Личный счёт в выборе цели (автор, 23.11: «убили брата, атаковали его»).
        /// Видит того, кто убил его товарища или его самого, — тянется к нему,
        /// и тем сильнее, чем больше в душе гнева; ранивший — слабее убийцы.
        /// Не приказ «бей его»: ближний и раненый по-прежнему тоже весят.
        /// </summary>
        public float Grudge(List<MemoryRecord> memories, Damageable target)
        {
            if (memories == null || target == null || target.Warrior == null || _warrior == null) return 0f;
            string id = target.Warrior.Id;
            float pull = 0f;
            foreach (var m in memories)
            {
                if (m == null || m.TargetID != id) continue;
                if (m.EventType == "EnemyKilledAlly" || m.EventType == "MurderedMe") pull = Mathf.Max(pull, 1f);
                else if (m.EventType == "WoundedMe") pull = Mathf.Max(pull, 0.4f);
            }
            if (pull <= 0f) return 0f;
            float wrath = _warrior.Soul != null ? Mathf.Clamp01(_warrior.Soul.Get(Core.SinType.Wrath) / 100f) : 0f;
            // 20…60: убийца в 20 м перетягивает ближнего; раненный наполовину (+25) — уже спор.
            return pull * (20f + 40f * wrath);
        }

        /// <summary>
        /// Бежал ли этот воин в текущем бою. Нужен «Берсерку»: титул
        /// стоит на NeverRetreat, а писать это деяние было некому —
        /// признак есть только у того, кто исполняет побег.
        /// </summary>
        public bool Fled { get; private set; }

        /// <summary>
        /// Ударил ли этот воин хоть раз в текущем бою. Нужен «Тени»:
        /// титул за то, что был в бою и в нём не участвовал. Ставит его
        /// <see cref="Damageable.TakeDamage"/> — единственное место, куда
        /// сходятся все удары: вблизи, умением, по приказу и без.
        /// </summary>
        public bool Struck { get; private set; }

        public void MarkStruck() => Struck = true;

        /// <summary>Бой кончился: и бегство, и удары считаются заново.</summary>
        public void ForgetBattle()
        {
            Fled = false;
            Struck = false;
        }

        private void ExecuteFlee()
        {
            Fled = true;

            var mover = GetComponent<UnitMover>();
            if (mover != null)
            {
                Vector3 fleeDir = (transform.position - GetAverageEnemyPosition()).normalized;
                mover.CommandMove(transform.position + fleeDir * 15f);
                NoteAttempt(ActionType.Flee, ExecutionAttempt.MoveRequested);
            }
            else NoteAttempt(ActionType.Flee, ExecutionAttempt.NoMover);
        }


        /// <summary>
        /// Командир отряда, которого предали. Ищется по имени из
        /// <see cref="SquadRoster"/>: хранить ссылку нельзя — воин
        /// может погибнуть, а ссылка переживёт его и бросит
        /// MissingReferenceException (тот же случай, что у долгожителей
        /// на Managers, 13-DRIFT.md).
        ///
        /// Командира нет — это событие, а не ноль: предательство
        /// случилось, объявить его некому, и об этом надо сказать вслух.
        /// </summary>
        private Warrior Commander()
        {
            string name = SquadRoster.CommanderName;

            if (!string.IsNullOrEmpty(name))
                foreach (var w in Object.FindObjectsByType<Warrior>(
                             FindObjectsSortMode.InstanceID))
                    if (!w.IsDead && w.Team == Team.Player && w.DisplayName == name)
                        return w;

            Debug.LogWarning($"[AOS] {_warrior.DisplayName} ушёл к чужим, "
                           + "а старшего в отряде нет — предательство некому "
                           + "запомнить.");
            return null;
        }

        private void ExecuteLoot()
        {
            if (CombatManager.Instance == null) { NoteAttempt(ActionType.Loot, ExecutionAttempt.NoTarget); return; }
            HarvestableBody closest = null;
            float minDist = HarvestableBody.LootSearchRadius;
            foreach (var body in CombatManager.Instance.BodiesOnField)
            {
                if (body == null || !body.CanLoot(_warrior)) continue;
                float dist = Vector3.Distance(transform.position, body.transform.position);
                if (dist < minDist) { minDist = dist; closest = body; }
            }
            if (closest == null) { NoteAttempt(ActionType.Loot, ExecutionAttempt.NoTarget); return; }

            if (minDist >= 2f)
            {
                var mover = GetComponent<UnitMover>();
                if (mover != null) mover.CommandMove(closest.transform.position);
                NoteAttempt(ActionType.Loot, mover != null ? ExecutionAttempt.MoveRequested : ExecutionAttempt.NoMover);
                return;
            }

            ulong lootVote = ObservationToken(ActionType.Loot);
            var (gold, equipment) = closest.GatherLoot(_warrior);
            if (gold == 0 && equipment == null) { NoteAttempt(ActionType.Loot, ExecutionAttempt.LootRejected); return; }
            NoteAttempt(ActionType.Loot, ExecutionAttempt.LootCollected);
            ObserveEffect(ExecutionJournal.LootEffect(gold, !string.IsNullOrEmpty(equipment)), lootVote);

            // «Здесь однажды взял» влияет на следующий выбор в MemoryModule.
            MemoryProcessor.Instance?.CreateMemory(_warrior, "FoundLoot", "", EmotionType.Joy,
                Mathf.Clamp01(0.3f + gold * 0.02f));
            Debug.Log($"[LOOT] {_warrior.DisplayName} собрал {gold} золота и {equipment ?? "ничего"}");

            if (gold > 0)
            {
                _warrior.Reputation.Deeds.Add(new DeedRecord { Type = DeedType.CollectMostLoot, Importance = gold / 10f });
                TitleManager.UpdateTitle(_warrior);
            }
            if (_warrior.Team == Team.Player)
                FindFirstObjectByType<UI.BattleLogUI>()?.LootReceived(_warrior, gold, equipment);
        }

        /// <summary>
        /// AOS решила СПАСТИ, а не просто подойти и мгновенно записать подвиг.
        /// Выбираем раненого среди друзей ЭТОГО воина: GetAliveAllies()
        /// возвращал только отряд игрока, и враги «спасали» не тех.
        /// Приблизившись, воин прикрывает товарища от следующего удара.
        /// Только реальный блок Bodyguard.Absorb создаёт событие спасения.
        /// </summary>
        private void ExecuteSaveAlly()
        {
            if (CombatManager.Instance == null || _warrior == null || _warrior.IsDead) { NoteAttempt(ActionType.SaveAlly, ExecutionAttempt.NoTarget); return; }
            Damageable best = null;
            float bestDist = float.MaxValue;
            var mover = GetComponent<UnitMover>();
            // Execute the candidate the voices actually evaluated.
            // If it is no longer eligible, do not substitute another ally.
            if (LastContext == null || LastDecision != ActionType.SaveAlly)
            {
                mover?.Stop();
                return;
            }
            foreach (var dmg in CombatManager.Instance.GetAllies(gameObject))
            {
                if (dmg == null || dmg.IsDead || dmg.Warrior == null || dmg.Warrior == _warrior) continue;
                if (!OrderIntegrity.SameKnownTarget(LastContext.RescueTargetId, dmg.Warrior.Id)) continue;
                if (dmg.HP >= dmg.MaxHP * 0.3f) continue;
                float dist = Vector3.Distance(transform.position, dmg.transform.position);
                if (dist >= 10f) continue;
                bestDist = dist;
                best = dmg;
                break;
            }
            if (best == null)
            {
                mover?.Stop();
                NoteAttempt(ActionType.SaveAlly, ExecutionAttempt.NoTarget);
                return;
            }
            if (bestDist > 2.5f)
            {
                mover?.CommandMove(best.transform.position);
                NoteAttempt(ActionType.SaveAlly, mover != null ? ExecutionAttempt.MoveRequested : ExecutionAttempt.NoMover);
                return;
            }

            mover?.Stop();
            bool guarding = Bodyguard.GuardForRescue(best, _warrior);
            NoteAttempt(ActionType.SaveAlly, guarding ? ExecutionAttempt.ProtectionSet : ExecutionAttempt.ProtectionUnavailable);
            // Нет OnAllySaved здесь. Пока удар не перехвачен,
            // раненый ещё не спасён и никому ничего не должен.
        }

        /// <summary>
        /// Исполнение умения. Раньше здесь была лестница из шести
        /// GetComponent с перечислением конкретных классов: добавить набор
        /// умений значило не забыть дописать сюда ещё одну ветку.
        /// Теперь спрашиваются все наборы, какие на воине есть.
        /// </summary>
        private void TryExecuteSkill(ActionType action)
        {
            foreach (var set in GetComponents<ISkillSet>())
            {
                if (set == null || !set.CanUseSkill(action)) continue;
                set.ExecuteSkill(action);
                NoteAttempt(action, ExecutionAttempt.SkillRequested);

                // Умение стоит сил, как и удар. До 17 сентября SpendForSkill
                // был написан и не звался ниоткуда: умения выходили даром,
                // и «силы у него на исходе» после десятка умений не наступало
                // никогда. А на усталость смотрят три модуля из тринадцати —
                // Гордыня, Лень и Гнев.
                GetComponent<Gameplay.Fatigue>()?.SpendForSkill();

                return;
            }

            // Умения нет или оно на откате — воин стоит, но не проваливается
            // обратно в Execute: это была бы рекурсия.
            NoteAttempt(action, ExecutionAttempt.SkillUnavailable);
            ShowDecisionIcon(ActionType.Idle);
        }

        /// <summary>Что показывали в прошлый раз. Смотри ShowDecisionIcon.</summary>
        private ActionType _shownAction;
        private bool _shownEver;

        /// <summary>
        /// Первая ступень прозрачности: значок намерения <b>в момент
        /// решения</b> (00-GDD.md §7).
        ///
        /// Показывается на смену намерения, а не каждый такт. Решение
        /// принимается раз в секунду, а значок горел полторы — то есть
        /// новый показ приходил раньше, чем истекал старый, и значок
        /// не гас никогда. Вместо вспышки в момент решения над каждым
        /// висела постоянная лампа, и «знак атаки» стоял над тем, кто
        /// просто стоит.
        ///
        /// Молчание тоже говорит: пока намерение не менялось, показывать
        /// нечего. Что он решил и почему — вторая и третья ступени,
        /// подсказка и журнал.
        /// </summary>
        private void ShowDecisionIcon(ActionType action)
        {
            if (_shownEver && action == _shownAction) return;

            _shownAction = action;
            _shownEver = true;

            var overheadUI = GetComponentInChildren<UI.OverheadUI>();
            if (overheadUI?.DecisionIcon != null)
            {
                Sprite icon = GetIconForAction(action);
                // Четыре секунды, а не полторы: значок теперь вспыхивает
                // только на смену намерения, и мелькнувший на полтора
                // такта успевал бы не всякий взгляд. Гаснуть он всё
                // равно обязан — иначе это не намерение, а ярлык.
                if (icon != null) overheadUI.DecisionIcon.Show(icon, 4f);
            }
        }

        private Sprite GetIconForAction(ActionType action)
        {
            string path = action switch
            {
                ActionType.Attack => "Icons/Attack",
                ActionType.SaveAlly => "Icons/SaveAlly",
                ActionType.Loot => "Icons/Loot",
                ActionType.Flee => "Icons/Flee",
                _ => null
            };

            if (string.IsNullOrEmpty(path)) return null;

            if (!_iconCache.TryGetValue(path, out Sprite sprite))
            {
                sprite = Resources.Load<Sprite>(path);
                _iconCache[path] = sprite;
            }

            return sprite;
        }

        private Vector3 GetAverageEnemyPosition()
        {
            if (CombatManager.Instance == null) return transform.position + Vector3.back * 10f;
            var enemies = CombatManager.Instance.GetEnemies(gameObject);
            Vector3 sum = Vector3.zero;
            int count = 0;
            foreach (var w in enemies)
            {
                if (w == null || w.IsDead) continue;
                sum += w.transform.position;
                count++;
            }
            return count > 0 ? sum / count : transform.position + Vector3.back * 10f;
        }

        // Запись деяния при убийстве врага
        public void OnKilledEnemy(Warrior enemy)
        {
            if (enemy == null) return;
            _warrior.Reputation.Deeds.Add(new DeedRecord { Type = DeedType.Kill, Importance = 0.5f });
            // Специальные деяния для перков
            if (_warrior.Soul.Memory?.NarrativePerks != null)
            {
                foreach (var perk in _warrior.Soul.Memory.NarrativePerks)
                {
                    if (perk.PerkName == "Мститель" && enemy.DisplayName.Contains("Бандит"))
                        _warrior.Reputation.Deeds.Add(new DeedRecord { Type = DeedType.Kill, Importance = 1.5f });
                    if (perk.PerkName == "Бывший Охотник (ненавидит)" && enemy.Soul != null && Trades.OfOrder(enemy.Soul.Trade))
                        _warrior.Reputation.Deeds.Add(new DeedRecord { Type = DeedType.Kill, Importance = 2.0f });
                }
            }
            TitleManager.UpdateTitle(_warrior);
        }
    }
}
