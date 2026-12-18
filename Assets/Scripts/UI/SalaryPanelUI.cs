// Перевод: текст через Loc
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Sinbinder.Gameplay;

using Sinbinder.Core;
namespace Sinbinder.UI
{
    /// <summary>
    /// Плата после вылазки — второй соблазн пролога.
    ///
    /// Механика была написана и не подключена: <c>Warrior.PaySalary</c>
    /// существовал, но его не звал никто, а <c>UnpaidMissions</c> читали
    /// три места и не писало ни одно. Голос Жадности против приказа
    /// (<c>GreedObeyUnpaidPenalty</c>) поэтому не мог сработать никогда —
    /// один из четырёх рычагов игрока был муляжом.
    ///
    /// Соблазн должен быть настоящим, иначе он не соблазн: заплатить —
    /// значит расстаться с золотом, придержать — ничего не потерять
    /// сейчас и потерять верность потом. Игрок сам выбирает, чем
    /// заплатит, и узнаёт цену через четыре минуты.
    ///
    /// Чисел на панели нет: ни суммы, ни остатка. Только слова —
    /// правило проекта одно для всех экранов.
    ///
    /// <b>Плата лично</b> (решение автора, 30 сентября; docs/40-SWITCHES.md
    /// §8.1). Прежде «Заплатить» брало плату за всех разом — пять–восемь
    /// плат при кошеле меньше трёх, и «платить было нечем» выходило всегда:
    /// выбора не было. Теперь платят из рук в руки, в разговоре (F, пункт 2,
    /// <see cref="GearPanel"/>), кому хватит монет, — и вопрос становится
    /// «кому». Кончается плата у алтаря: кому не заплачено до него, тот
    /// запомнит. Заплатили всем — кончается сразу.
    /// </summary>
    public class SalaryPanelUI : MonoBehaviour
    {
        [SerializeField] private GameObject _panel;
        [SerializeField] private Text _title;
        [SerializeField] private Button _payButton;
        [SerializeField] private Text _payLabel;
        [SerializeField] private Button _withholdButton;
        [SerializeField] private Text _withholdLabel;

        // Плата одному — SquadGear.Wage: та же, что в разговоре в лагере.

        [Tooltip("Спросить о плате, как только отряд пришёл в сцену, а не "
               + "по концу боя. Ставится склепу: вылазка кончается побегом, "
               + "и платят за неё там, куда пришли, а не посреди набега.")]
        [SerializeField] private bool _askOnArrival;

        private CombatManager _combat;
        private bool _asked;

        /// <summary>
        /// Ответил ли игрок о плате. Конец доли в склепе ведётся этим,
        /// а не секундами (<see cref="Gameplay.PrologueDirector"/>):
        /// эпилог поверх неотвеченной панели запер бы выбор под собой.
        /// </summary>
        public static bool Answered { get; private set; }

        /// <summary>Идёт плата лично: от выбора «платить лично» до алтаря.</summary>
        public static bool Payday { get; private set; }

        /// <summary>Кому ещё не заплачено за эту вылазку.</summary>
        private static readonly HashSet<Warrior> Owed = new();

        /// <summary>Скольким заплачено лично за эту вылазку.</summary>
        private static int _paidInPerson;
        private static SavedRaidPay _raidPayOnArrival;

        /// <summary>Ближе этого к алтарю — плата кончена (как у эпилога, PrologueDirector).</summary>
        private const float AltarReach = 3.5f;

        private Transform _altar;

        /// <summary>Ждёт ли этот воин платы за вылазку.</summary>
        public static bool Owes(Warrior w) => Payday && w != null && Owed.Contains(w);

        /// <summary>Воину заплачено лично (<see cref="SquadGear.PayDebt"/>).</summary>
        public static void Settle(Warrior w)
        {
            if (w != null && Owed.Remove(w)) _paidInPerson++;
        }

        internal static SavedRaidPay CaptureRaidPay()
        {
            // A save made while the arrival dialogue is playing keeps the
            // pending IDs even though the restored warriors are not bound yet.
            if (_raidPayOnArrival != null) return _raidPayOnArrival;
            var state = new SavedRaidPay { Answered = Answered, InPerson = Payday, PaidCount = _paidInPerson };
            if (Payday)
                foreach (var w in Owed)
                    if (Due(w) && !string.IsNullOrEmpty(w.Id)) state.OwedWarriorIds.Add(w.Id);
            state.OwedWarriorIds.Sort(System.StringComparer.Ordinal);
            return state;
        }

        internal static bool RaidPayMatches(SavedRaidPay saved)
        {
            if (!saved.IsValid) return false;
            var current = CaptureRaidPay();
            return current.Answered == saved.Answered && current.InPerson == saved.InPerson &&
                   (!saved.InPerson || (current.PaidCount == saved.PaidCount &&
                    new HashSet<string>(current.OwedWarriorIds).SetEquals(saved.OwedWarriorIds)));
        }

        // SaveSystem.sceneLoaded runs after Awake and before Start.
        internal static void RestoreRaidPayOnArrival(SavedRaidPay state)
        {
            Answered = state != null && state.Answered;
            _paidInPerson = state?.PaidCount ?? 0;
            _raidPayOnArrival = state != null && state.InPerson ? state : null;
        }

        void Awake()
        {
            _raidPayOnArrival = null;
            Answered = false;
            Payday = false;
            Owed.Clear();
            _paidInPerson = 0;
        }

        void Start()
        {
            if (_panel != null) _panel.SetActive(false);

            if (_payButton != null) _payButton.onClick.AddListener(PayInPerson);
            if (_withholdButton != null) _withholdButton.onClick.AddListener(Withhold);

            // До 14 сентября панель стояла в набеге и открывалась, когда
            // падала первая волна: «Вылазка окончена» и пауза — посреди
            // боя, до подкрепления, которое вот-вот выйдет. В порядке
            // пролога, записанном автором, после сбора душ идут
            // подкрепление и сразу побег. Нашёл прогон DemoWalkthrough.
            if (_askOnArrival)
            {
                if (!Crypt.CryptMap.Opened && !Answered) StartCoroutine(AskWhenArrived());
                return;
            }

            _combat = CombatManager.Instance;
            if (_combat != null) _combat.OnBattleResolved += OnBattleResolved;
        }

        /// <summary>
        /// Спросить, когда уйдёт заставка сцены: панель поверх чёрного
        /// полотна никто не прочтёт.
        ///
        /// <b>И не раньше, чем склеп встретил отряд, а мастерская подняла
        /// воина</b> (docs/37-DEMO.md §0, 10 октября): сперва потеря Каргана,
        /// потом «нас мало» и ответ на это — связывание, и только потом
        /// плата. До того панель вставала сразу после заставки — первым,
        /// что игрок видел в склепе после бегства, было «Отряд ждёт платы».
        /// </summary>
        private System.Collections.IEnumerator AskWhenArrived()
        {
            yield return Gameplay.Beat.Until(() => Core.GamePauseController.Instance == null
                                                 || !Core.GamePauseController.Instance.IsPaused,
                30f, Loc.T("Заставка склепа не ушла — о плате спрашиваем поверх неё."));

            // Отряд должен успеть появиться: платят живым, а их ставит
            // спавнер в своём Start.
            yield return null;

            while (Gameplay.CryptArrival.Running) yield return null;

            if (_raidPayOnArrival != null)
            {
                var restored = _raidPayOnArrival;
                _raidPayOnArrival = null;
                _asked = true;
                BeginPayday(Squad(), restored);
                FollowPayday();
                yield break;
            }

            // Связывание — шаг игрока, ждём сколько нужно: напоминает
            // о нём ведущий (PrologueDirector). Поднял — миг поднятому:
            // панель поверх «Spark of Eternity» отняла бы его.
            if (Crypt.CryptWorkshop.Waiting)
            {
                while (Crypt.CryptWorkshop.Waiting) yield return null;
                yield return Moment(RaisedMoment);
            }

            Open();
        }

        /// <summary>Сколько дать поднятому постоять, прежде чем спросить о плате, секунд.</summary>
        private const float RaisedMoment = 5f;

        /// <summary>Подождать столько секунд игры не на паузе.</summary>
        private static System.Collections.IEnumerator Moment(float seconds)
        {
            float t = 0f;
            while (t < seconds)
            {
                if (!Core.GamePauseController.Stopped) t += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        void OnDestroy()
        {
            if (_combat != null) _combat.OnBattleResolved -= OnBattleResolved;
        }

        private void OnBattleResolved(BattleResult result)
        {
            if (isActiveAndEnabled && !PersonalExpedition.Active && result.Outcome == BattleOutcome.Victory)
                Open();
        }

        public void Open()
        {
            if (_asked) return;

            // 47-TEXTS §3, пп. 11–12 (автор: «да»): сколько платить — сказано,
            // монеты числом (решение 30.09); «придержать всем» — не по-русски.
            int waiting = 0, total = 0;
            foreach (var w in Squad())
                if (Due(w)) { waiting++; total += SquadGear.Wage(w); }

            // No recipient means the wage decision is already complete.
            // Resolve it without opening a modal, pausing, or changing debts.
            if (waiting == 0)
            {
                _asked = true;
                BeginPayday(System.Array.Empty<Warrior>());
                return;
            }

            if (_panel == null) return;
            _asked = true;
            var purse = Inventory.PlayerInventory.Instance;

            // Заголовок стал в две строки: шрифт мельче и без обрезки — до кнопок
            // место есть (панель 760×300, кнопки — ниже середины).
            if (_title != null)
            {
                _title.fontSize = Mathf.Min(_title.fontSize, 24);
                _title.horizontalOverflow = HorizontalWrapMode.Wrap;
                _title.verticalOverflow = VerticalWrapMode.Overflow;
            }
            if (_title != null)
                _title.text = Loc.F("Отряд пережил эту ночь и ждёт платы: ждут {0}, всего — {1}. В кошеле — {2}.",
                    Leadership.Collective(waiting), Grammar.Coins(total),
                    Grammar.Coins(purse != null ? purse.Gold : 0));
            if (_payLabel != null) _payLabel.text = Loc.T("Платить каждому сам\nиз рук в руки");
            if (_withholdLabel != null) _withholdLabel.text = Loc.T("Не платить никому\nотряд это запомнит");

            Modal.Open(_panel);
            Core.GamePauseController.Instance?.Pause();
        }

        /// <summary>
        /// Платить лично: панель уходит, мир идёт, игрок подходит к воинам
        /// и платит в разговоре. Кому — решает он: монет на всех не хватит.
        /// </summary>
        private void PayInPerson()
        {
            BeginPayday(Squad());
            Modal.Close(_panel);
            Core.GamePauseController.Instance?.Resume();
            FollowPayday();
        }

        private void FollowPayday()
        {
            if (!Payday) { Answered = true; return; }

            var altar = GameObject.Find("Altar");
            if (altar == null) altar = GameObject.Find("Зал");
            _altar = altar != null ? altar.transform : null;

            Log(Loc.T("Платите каждому из рук в руки: подойдите к воину, нажмите F "
                    + "и выберите «Плата за вылазку». Кому не заплатите, пока не дойдёте "
                    + "до алтаря, тот это запомнит."));
        }

        /// <summary>
        /// Начать плату лично: должны все живые свои, кроме Греховода.
        /// Отдельно от кнопки — самопроверке (Tests/SelfCheck, PaydayInPerson).
        /// Платить некому — плата сразу кончена.
        /// </summary>
        public static void BeginPayday(IEnumerable<Warrior> squad) => BeginPayday(squad, null);

        internal static void BeginPayday(IEnumerable<Warrior> squad, SavedRaidPay restored)
        {
            Owed.Clear();
            _paidInPerson = restored?.PaidCount ?? 0;
            var remaining = restored == null ? null : new HashSet<string>(restored.OwedWarriorIds);
            if (squad != null)
                foreach (var w in squad)
                    if (Due(w) && (remaining == null || remaining.Contains(w.Id))) Owed.Add(w);

            Payday = Owed.Count > 0;
            if (!Payday)
            {
                Answered = true;
                Log(Loc.T("Платить некому."));
            }
        }

        /// <summary>
        /// Плата кончена: кому не заплачено — не заплачено, и он это
        /// запомнит (<see cref="Warrior.PaySalary"/> с нулём — тот же,
        /// что «придержать»). Честность та же: намерение не в счёт.
        /// </summary>
        public static void FinishPayday()
        {
            if (!Payday) return;
            Payday = false;

            int left = 0;
            foreach (var w in Owed)
            {
                if (w == null || w.IsDead) continue;
                w.PaySalary(0f);
                left++;
            }
            Owed.Clear();

            if (left == 0) Log(Loc.T("Отряду заплачено — каждому из рук в руки."));
            else if (_paidInPerson == 0) Log(Loc.T("Никому не заплачено. Отряд это запомнил."));
            else Log(Loc.T("Остальным не заплачено. Они это запомнили."));

            Answered = true;
        }

        /// <summary>
        /// Кому платят за эту ночь: кто её пережил. Поднятый в мастерской
        /// склепа её не переживал — этой ночью он охотился на вас, — и плата
        /// за набег начисляется бойцам, которые пришли с отрядом.
        /// </summary>
        private IEnumerable<Warrior> Squad()
        {
            var all = CombatManager.Instance?.GetAllWarriors();
            if (all == null) yield break;

            foreach (var w in all)
                if (w != null && w.gameObject.activeInHierarchy &&
                    w.gameObject.scene == gameObject.scene && SquadRoster.OwedRaidPay(w))
                    yield return w;
        }

        /// <summary>Платят своим живым воинам. Греховод себе не платит.</summary>
        private static bool Due(Warrior w)
            => w != null && !w.IsDead && w.Team == Team.Player && !(w is SinbinderPlayer);

        void Update()
        {
            if (!Payday) return;

            // Заплатили всем — кончено: ждать алтаря незачем.
            Owed.RemoveWhere(w => w == null || w.IsDead);
            if (Owed.Count == 0) { FinishPayday(); return; }

            // Алтарь — конец платы: дальше эпилог, и кто вернулся, тот вернулся.
            if (_altar != null && SinbinderPlayer.Exists
                && CampFocus.GroundDistance(SinbinderPlayer.Where, _altar.position) <= AltarReach)
                FinishPayday();
        }

        private void Withhold()
        {
            foreach (var w in Squad())
                if (Due(w)) w.PaySalary(0f);

            Log(Loc.T("Золото осталось в мешке. Отряд это запомнил."));
            Close();
        }

        private void Close()
        {
            Answered = true;
            Modal.Close(_panel);
            Core.GamePauseController.Instance?.Resume();
        }

        private static void Log(string text)
        {
            var log = Object.FindFirstObjectByType<BattleLogUI>();
            if (log != null) log.Write(text);
            else Debug.Log("[ПЛАТА] " + text);
        }
    }
}
