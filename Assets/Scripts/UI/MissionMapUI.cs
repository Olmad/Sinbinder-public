// Assets/Scripts/UI/MissionMapUI.cs
// Перевод: текст через Loc
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Sinbinder.AOS;
using Sinbinder.Crypt;
using Sinbinder.Gameplay;

using Sinbinder.Core;
namespace Sinbinder.UI
{
    /// <summary>
    /// Карта в хрустальном шаре: куда пойти и кого послать.
    ///
    /// Два шага в одной панели. Сперва точка — читается слух и то,
    /// насколько там опасно. Потом старший — и вот здесь у каждого
    /// стоит <b>пророчество</b>, посчитанное настоящим резолвером
    /// (<see cref="TemperamentPredictor"/>), а не написанное руками.
    ///
    /// Пророчество и есть то, ради чего этот экран вообще существует.
    /// Без него выбор старшего — выбор имени; с ним игрок читает,
    /// чем этот человек рискует всё сорвать, и решает, стоит ли оно
    /// того. Через полчаса ему вернут счёт.
    ///
    /// Панель ничего не считает: и допуск, и исход, и объяснение
    /// спрашиваются у <see cref="MissionBoard"/>. Своя проверка здесь
    /// разошлась бы с движком при первой же правке.
    ///
    /// Компонент висит <b>на Canvas</b>, а не на панели, которую сам
    /// выключает: у выключенного объекта не крутится Update, и подход
    /// игрока к шару остался бы незамеченным.
    /// </summary>
    public class MissionMapUI : MonoBehaviour
    {
        [SerializeField] private GameObject _panel;
        [SerializeField] private Text _title;
        [SerializeField] private RectTransform _rows;
        [SerializeField] private Font _font;

        private readonly List<GameObject> _spawned = new();
        private ScrollRect _missionScroll;

        private static MissionMapUI _shown;

        /// <summary>Открыта ли карта. Спрашивает <see cref="Modal.Any"/>.</summary>
        public static bool IsOpen => _shown != null && _shown._panel != null && _shown._panel.activeInHierarchy;

        private CrystalBall _ball;
        private MissionBoard _board;

        private bool _pickingCommander;
        private Mission _chosen;

        /// <summary>Открыта карточка экспедиции (между картой и выбором старшего).</summary>
        private bool _card;

        /// <summary>
        /// Шаг сбора отряда: старший выбран, игрок решает, кого он возьмёт.
        /// До 16 октября шага не было — спутников подбирал список по порядку
        /// (автор: «войны, отправляемые на них, фиксированные»).
        /// </summary>
        private bool _gathering;
        private bool _personal;
        private int _replayPage;
        private System.Action _reviewBack;
        private string _leader;
        private readonly HashSet<string> _party = new();

        /// <summary>Отходил ли игрок от шара с прошлого раза.</summary>
        private bool _leftTheBall = true;

        void Start()
        {
            EnsureScrolling();
            if (_panel == gameObject)
                Debug.LogError("[КАРТА] Компонент висит на панели, которую сам "
                             + "выключает: подход к шару замечен не будет.");

            if (_panel != null) _panel.SetActive(false);

            _ball = Object.FindFirstObjectByType<CrystalBall>();
            _board = Object.FindFirstObjectByType<MissionBoard>();

            // Стол в склепе демо спрятан без выключателя «вылазки» (CryptMap):
            // тогда его нет не по ошибке, и найдём, когда появится.
            if (Object.FindFirstObjectByType<CryptMap>() != null) return;

            if (_ball == null)
                Debug.LogWarning("[КАРТА] Шара в сцене нет: открывать нечем.");
            if (_board == null)
                Debug.LogError("[КАРТА] Доски вылазок нет: отправлять некому.");
        }

        private float _lookAgain;

        void Update()
        {
            if (_panel == null) return;

            // Карту включили на ходу (консоль «вылазки») — стол появился
            // после старта. Искать раз в секунду, а не каждый кадр.
            if ((_ball == null || _board == null) && Time.unscaledTime >= _lookAgain)
            {
                _lookAgain = Time.unscaledTime + 1f;
                if (_ball == null) _ball = Object.FindFirstObjectByType<CrystalBall>();
                if (_board == null) _board = Object.FindFirstObjectByType<MissionBoard>();
            }

            if (_panel.activeSelf)
            {
                // Выход обязан быть. Панель ставит игру на паузу, и карта,
                // которую нельзя закрыть, запирает склеп насмерть — ровно
                // тот род поломки, из-за которого пришлось вырезать сцену
                // побега.
                if (ExpeditionReplayViewer.OwnsEscape) return;
                if (Input.GetKeyDown(KeyCode.Escape)) Back();
                // Observe the old release even when it does not hit a button.
                else if (ExpeditionReplayViewer.BlocksMapClick) return;
                return;
            }

            if (_ball == null) return;

            bool near = _ball.PlayerIsClose();

            // Отойти и вернуться — вот способ открыть карту заново.
            // Без этого закрытая панель распахивалась бы в следующем же
            // кадре: игрок всё ещё стоит у шара.
            if (!near) { _leftTheBall = true; return; }
            if (!_leftTheBall) return;

            _leftTheBall = false;
            Open();
        }

        /// <summary>
        /// Шаг назад: со списка старших — к точкам, с точек — из карты.
        /// Один клавишный выход на оба шага: два разных были бы двумя
        /// правилами там, где хватает одного.
        /// </summary>
        private void Back()
        {
            if (_reviewBack != null) { _reviewBack(); return; }
            if (_gathering) { PickCommander(_chosen); return; }
            if (_pickingCommander) { ShowCard(_chosen); return; }
            if (_card) { ShowMissions(); return; }

            Close();
        }

        public void Open()
        {
            if (_panel == null || _board == null) return;

            // Склеп-песочница: состав — с тех, кто стоит в склепе. Поднятые
            // в мастерской иначе в нём не значились бы до смены сцены,
            // а плата лично меняет долг на живых, а не в составе.
            if (CryptMap.Opened) SquadRoster.RefreshFromScene(MissionBoard.Squad());

            _pickingCommander = false;
            Enlarge();
            ShowMissions();

            _shown = this;
            _panel.SetActive(true);
            Core.GamePauseController.Instance?.Pause();
        }

        /// <summary>
        /// Панель шара крупнее прежнего списка (1000×640 из сборщика сцены): шар с картой и
        /// карточка с кадром места в старую не помещались (кадр 23.11 — кнопки за краем).
        /// </summary>
        private void Enlarge()
        {
            EnsureScrolling();
            if (_panel.transform is RectTransform panel && panel.sizeDelta.x < 1400f)
                panel.sizeDelta = new Vector2(1400f, 880f);
            var view = _missionScroll != null ? _missionScroll.viewport : _rows;
            if (view != null && view.sizeDelta.y < 760f)
                view.sizeDelta = new Vector2(view.sizeDelta.x, 880f - 86f - 24f);
        }

        private void Close()
        {
            _leftTheBall = false;
            if (_panel != null) _panel.SetActive(false);
            Core.GamePauseController.Instance?.Resume();
        }

        private void ShowMissions()
        {
            _reviewBack = null;
            _personal = false;
            _pickingCommander = false;
            _gathering = false;
            _card = false;

            if (_title != null)
                _title.text = Loc.T("Куда послать отряд?");

            Rows(out float y);

            // Карта окрестностей с точками экспедиций (автор, 23.11: «открывается небольшая карта
            // с точками интереса… нажимает на точку — описание, выйти и продолжить, как в This Is
            // the Police»). До 23.11 здесь был список строк в конце прокрутки.
            y -= MapBlock(y) + 8f;

            // Ongoing operations take precedence over archived reports.
            // A commander remains away until the real resolver finishes on return.
            foreach (var journey in MissionBoard.Journeys)
            {
                string commanderId=journey.Commander;
                bool canAdvise=journey.Phase==1 && JourneyJunction(journey.MissionName)!=Junction.None;
                var phase=journey.CombatBlocked
                    ? Loc.T("AOS-бой остановлен: снимок требует проверки")
                    : journey.ReturnBlocked
                    ? Loc.T("Возврат заблокирован: необходимо восстановить состав")
                    : journey.Phase==0 ? Loc.T("В пути к цели")
                    : journey.Phase==1
                    ? (canAdvise ? Loc.T("Ожидает совета (решит сам, если совета нет)")
                        : Loc.T("Ожидает решения старшего"))
                    : journey.Phase==3 ? Loc.T("Идёт реальный AOS-бой")
                    : Loc.T("Возвращается в склеп");
                int completed=journey.BattleCheckpoint!=null
                    ? journey.BattleCheckpoint.CompletedRounds : 0;
                var eta=journey.CombatBlocked
                    ? Loc.T("Бой приостановлен. Добыча не выдана; перезапускать расчёт нельзя.")
                    : journey.ReturnBlocked
                    ? Loc.T("Награды не выданы. Исправьте данные состава или загрузите исправное сохранение.")
                    : journey.Phase==3
                    ? Loc.F("Завершено ходов AOS: {0}. До следующего хода около {1} сек.",
                        completed,Mathf.CeilToInt(journey.SecondsRemaining))
                    : journey.Phase==1
                    ? (canAdvise
                        ? Loc.F("Старший решит сам через {0} сек. Нажмите, чтобы дать совет.",
                            Mathf.CeilToInt(journey.SecondsRemaining))
                        : Loc.F("Старший решит сам через {0} сек. Нажмите, чтобы не ждать.",
                            Mathf.CeilToInt(journey.SecondsRemaining)))
                    : journey.Phase==0 ? Loc.F("До прибытия около {0} сек. Нажмите, чтобы отозвать.",
                        Mathf.CeilToInt(journey.SecondsRemaining))
                    : Loc.F("До возвращения около {0} сек.",Mathf.CeilToInt(journey.SecondsRemaining));
                _spawned.Add(Row(y,true,
                    Loc.F("Отряд: {0}",Loc.Name(journey.MissionName)),
                    Loc.F("Старший: {0} · {1}",Loc.Name(journey.Commander),phase),
                    eta,journey.CombatBlocked ? null
                        : journey.Phase==1 ? (System.Action)(() => PickJourneyDecision(commanderId))
                        : journey.Phase==0 ? (System.Action)(() =>
                            { _board.RecallJourney(commanderId); ShowMissions(); })
                        : null,172f,
                    ArmyOverviewReadout.PartyLine(journey.Party)));
                y-=180f;
                _spawned.Add(Row(y,true,Loc.T("Открыть состав похода"),"", "",
                    () => ShowCrew(journey.MissionName, Loc.Name(journey.MissionName),
                        journey.Commander, phase, journey.Party, journey.DepartureCrew,
                        null, ReturnToMap()),54f));
                y-=62f;
            }

            if (MissionBoard.HasPendingPayouts)
            {
                _spawned.Add(Row(y,true,Loc.T("Добыча ожидает выдачи"),"",
                    Loc.T("Освободите место в кошельке или кармане получателя."),null,100f));
                y-=108f;
            }

            // Wounds are no longer an eternal penalty with no way to
            // recover. Returning soldiers can have their bodies repaired
            // for ordinary silver collected on expeditions. Never treat an
            // away soldier, heal an old save default, or revive the dead.
            var purse=Inventory.PlayerInventory.Instance;
            foreach(var member in SquadRoster.Members)
            {
                if(member.IsAway) continue;
                int cost=ExpeditionHealthRules.TreatmentCost(member.HealthFraction);
                if(cost<=0) continue;
                string name=member.Name;
                bool affordable=purse!=null && purse.Gold>=cost;
                _spawned.Add(Row(y,affordable,
                    Loc.F("Восстановить бойца: {0}",Loc.Name(member.ShownName)),
                    Loc.F("Здоровье: {0}% · восстановление: {1} монет",
                        Mathf.RoundToInt(
                            ExpeditionHealthRules.RestoreFraction(member.HealthFraction)*100f),
                        cost),
                    affordable
                        ? Loc.T("Нажмите: вернуть полное здоровье перед новой экспедицией.")
                        : Loc.T("Не хватает монет. Вернувшийся воин остаётся раненым."),
                    affordable ? (System.Action)(() => RepairWarrior(name))
                               : null,118f));
                y-=126f;
            }

            // Current decisions and treatment must remain above an arbitrarily long past report.
            if (!string.IsNullOrEmpty(_board.LastReport))
                y -= TextBlock(y, Loc.T("Последний отчёт"), _board.LastReport) + 8f;

            // The summary is in the scroll content; the complete
            // auto-battle log is now a separate user-controlled viewer.
            // A new mission does not erase old complete battle records.
            // These are actual events from the resolver, not invented shots.
            var history = ExpeditionReplayArchive.History;
            // Only two replays per page; the mission buttons must remain
            // reachable even after eight automatic expeditions.
            _replayPage = Mathf.Clamp(_replayPage, 0,
                Mathf.Max(0,(history.Count-1)/2));
            if (history.Count == 0)
            {
                _spawned.Add(Row(y,false,Loc.T("Архив походов"),
                    Loc.T("Завершённых походов с записью пока нет."),"",null,78f));
                y-=86f;
            }
            int last = history.Count - 1 - _replayPage*2;
            int first = Mathf.Max(0,last-1);
            for(int i=last; i>=first; i--)
            {
                var replay=history[i];
                if(replay==null || replay.Frames==null || replay.Frames.Count==0) continue;
                _spawned.Add(Row(y,true,
                    Loc.F("▶ Реплей: {0}",ReplayPlace(replay)),
                    Loc.F("Командир: {0} · событий: {1}",ReplayLeader(replay),replay.Frames.Count),
                    Loc.T("Полная хронология решений, без вымышленных координат."),
                    () => ExpeditionReplayViewer.Open(replay),172f,
                    ArmyOverviewReadout.RecordedReturn(replay)));
                y-=180f;
                _spawned.Add(Row(y,true,Loc.T("Открыть архивный состав"),"", "",
                    () => ShowCrew(replay.MissionKey, ReplayPlace(replay), ReplayLeader(replay),
                        ArmyOverviewReadout.RecordedReturn(replay), replay.Squad,
                        replay.Crew, replay, ReturnToMap()),54f));
                y-=62f;
            }
            if(history.Count>2)
            {
                bool older=first>0;
                bool newer=_replayPage>0;
                _spawned.Add(Row(y,true,
                    Loc.F("Архив: страница {0} из {1}",_replayPage+1,
                        (history.Count+1)/2),
                    older ? Loc.T("Ещё более ранние реплеи") :
                            Loc.T("Это самые ранние записи"),
                    newer ? Loc.T("Новые записи доступны выше в архиве") : "",
                    () => { _replayPage=older ? _replayPage+1 : 0; ShowMissions(); },
                    78f));
                y-=86f;
            }

        }

        private System.Action ReturnToMap()
        {
            float scroll = _missionScroll != null ? _missionScroll.verticalNormalizedPosition : 1f;
            return () =>
            {
                ShowMissions();
                if (_missionScroll != null)
                {
                    Canvas.ForceUpdateCanvases();
                    _missionScroll.verticalNormalizedPosition = scroll;
                }
            };
        }

        private static string ReplayPlace(ExpeditionReplayData replay)
            => string.IsNullOrWhiteSpace(replay.MissionKey)
                ? replay.MissionName : Loc.Name(replay.MissionKey);

        private static string ReplayLeader(ExpeditionReplayData replay)
        {
            if (replay.Crew != null)
                foreach (var entry in replay.Crew)
                    if (entry != null && entry.IsLeader && !string.IsNullOrWhiteSpace(entry.RosterName))
                        return Loc.Name(entry.RosterName);
            return replay.Leader;
        }

        private void ShowCrew(string missionKey, string title, string leader, string status,
            List<string> names, List<RecordedExpeditionMember> crew,
            ExpeditionReplayData replay, System.Action back)
        {
            _reviewBack = back;
            if (_title != null) _title.text = Loc.F("Состав похода: {0}", title);
            Rows(out float y);
            y -= TextBlock(y, Loc.T("Состав отдельного похода"),
                Loc.F("Старший: {0} · {1}", Loc.Name(leader), status)) + 8f;

            bool identityRecorded = crew != null && crew.Count > 0;
            if (identityRecorded)
            {
                // One row per member, not a shortened sentence. Role and historical title
                // were captured on departure, not recomputed from today's biography.
                foreach (var entry in crew)
                {
                    if (entry == null || string.IsNullOrWhiteSpace(entry.RosterName)) continue;
                    string name = Loc.Name(string.IsNullOrWhiteSpace(entry.DisplayName)
                        ? entry.RosterName : entry.DisplayName);
                    string role = entry.IsLeader ? Loc.T("Старший похода") : Loc.T("Спутник");
                    string info = string.IsNullOrWhiteSpace(entry.Title)
                        ? role : Loc.F("{0} · Титул на момент выхода: {1}", role, Loc.Name(entry.Title));
                    if (replay != null) info += " · " + KnownOutcome(entry.Outcome);
                    else info += " · " + Loc.T("Занят в этом походе");
                    string personId = entry.PersonId;
                    bool canSeeHistory = !string.IsNullOrWhiteSpace(personId)
                        && (replay == null || replay.CrewMember(personId) != null);
                    _spawned.Add(Row(y,true,name,info,
                        canSeeHistory ? Loc.T("Открыть подтверждённую историю участника") : "",
                        canSeeHistory ? (System.Action)(() => ShowPersonHistory(personId, name,
                            () => ShowCrew(missionKey, title, leader, status, names, crew, replay, back))) : null,
                        canSeeHistory ? 115f : 80f, fitHead: true));
                    y -= canSeeHistory ? 123f : 88f;
                }
            }
            else if (names != null && names.Count > 0)
            {
                var seen = new HashSet<string>();
                foreach (var name in names)
                {
                    if (string.IsNullOrWhiteSpace(name) || !seen.Add(name)) continue;
                    _spawned.Add(Row(y,true,Loc.Name(name),
                        Loc.T("Имя из записи похода; личность не подтверждена."),"",null,78f));
                    y -= 86f;
                }
            }
            else
                y -= TextBlock(y, Loc.T("Состав не записан"), "") + 8f;

            bool hasPlace = false;
            Mission destination = default;
            if (!string.IsNullOrWhiteSpace(missionKey))
                foreach (var candidate in MissionCatalog.All())
                    if (candidate.Name == missionKey)
                    { destination = candidate; hasPlace = true; break; }

            Buttons(y, (Loc.T("К карте походов"), true, back),
                replay == null
                    ? (Loc.T("Открыть место на карте"), hasPlace, (System.Action)(() =>
                    {
                        _reviewBack = null;
                        ShowCard(destination);
                    }))
                    : (Loc.T("Смотреть реплей"), true, (System.Action)(() => ExpeditionReplayViewer.Open(replay))));
        }

        private void ShowPersonHistory(string personId, string displayName, System.Action back)
        {
            _reviewBack = back;
            if (_title != null) _title.text = Loc.F("История походов: {0}", displayName);
            Rows(out float y);
            var history = ExpeditionReplayArchive.ForPerson(personId);
            if (history.Count == 0)
                y -= TextBlock(y, Loc.T("В архиве пока нет подтверждённых походов этого участника."),
                    Loc.T("Старые записи без личности не связываются по имени.")) + 8f;
            foreach (var replay in history)
            {
                var entry = replay.CrewMember(personId);
                if (entry == null) continue;
                string role = entry.IsLeader ? Loc.T("Старший похода") : Loc.T("Спутник");
                if (!string.IsNullOrWhiteSpace(entry.Title))
                    role = Loc.F("{0} · Титул на момент выхода: {1}", role, Loc.Name(entry.Title));
                _spawned.Add(Row(y,true,ReplayPlace(replay), role, Loc.T("Смотреть реплей"),
                    () => ExpeditionReplayViewer.Open(replay),172f, KnownOutcome(entry.Outcome), fitHead: true));
                y -= 180f;
            }
            _spawned.Add(Row(y,true,Loc.T("Назад к составу"),"", "",back,54f));
        }

        private static string KnownOutcome(RecordedExpeditionReturn outcome)
            => outcome switch
            {
                RecordedExpeditionReturn.Returned => Loc.T("Вернулся из похода"),
                RecordedExpeditionReturn.DidNotReturn => Loc.T("Из похода не вернулся"),
                _ => Loc.T("Личный исход не подтверждён")
            };

        /// <summary>Можно ли сюда идти: есть кому вести, или Греховод пойдёт сам (личная карта).</summary>
        private bool CanGo(Mission m)
        {
            // The Sinbinder himself is a valid one-person party.
            // No roster soldiers is NOT a reason to disable a personally
            // visitable expedition. Automatic dispatch still requires
            // an available commander.
            bool personalPossible = ExpeditionMapPlan.ForName(m.Name) != null &&
                                    SinbinderPlayer.Exists && !SinbinderPlayer.Instance.IsDead;
            return _board.Ready() > 0 || personalPossible;
        }

        /// <summary>
        /// Карточка экспедиции: слух, опасность и добыча словами, что известно о месте, —
        /// и два выхода: «К карте походов» и «Продолжить» (выбрать, кто поведёт). О противниках —
        /// только встреченное (автор, 23.11: «знать о противниках экспедиции только после того,
        /// как узнали их»): что сделали мы и кого видели (PersonalExpedition.KnownAbout).
        /// </summary>
        private void ShowCard(Mission m)
        {
            _personal = false;
            _pickingCommander = false;
            _gathering = false;
            _card = true;
            _chosen = m;

            if (_title != null) _title.text = Loc.T("Экспедиция") + Loc.T("  Esc — назад");
            Rows(out float y);
            // Шапка — кадр места и имя поверх (автор, 23.11: «сверху нужен эпичный красивый кадр локации»).
            y -= ReliefMap.Header(_rows, y, 300f, m.Name, Loc.Name(m.Name), _font) + 8f;
            _spawned.Add(_rows.GetChild(_rows.childCount - 1).gameObject);
            Grow(y, 0f);

            // Людей меньше, чем советуют, — не запрет (с 16 октября):
            // послать можно и одного. Строка говорит, сколько советуют
            // и сколько есть, а решает игрок.
            int ready = _board.Ready();
            string facts = $"{MissionCatalog.Danger(m)} {MissionCatalog.Riches(m.Prize)} "
                         + MissionCatalog.Promise(m.Spoils);
            // Сколько советуют — уже в строке опасности (MissionCatalog.Danger).
            if (ready < m.Squad)
                facts += " " + Loc.F("У вас сейчас только {0}.", Leadership.Collective(ready));
            y -= TextBlock(y, Loc.T("Слух"), m.Rumour + "\n" + facts) + 8f;

            var plan = ExpeditionMapPlan.ForName(m.Name);
            var known = PersonalExpedition.KnownAbout(plan);
            y -= TextBlock(y, Loc.T("Что известно"), known.Count > 0 ? string.Join("\n", known)
                : Loc.T("Здесь ещё никто из ваших не был. Кто там — узнаете на месте.")) + 8f;

            bool can = CanGo(m);
            Buttons(y, (Loc.T("К карте походов"), true, ShowMissions),
                       (Loc.T("Продолжить"), can, () => PickCommander(m)));
            if (!can)
                _spawned.Add(Row(y - 84f, false, Loc.T("Вести некому"),
                    Loc.T("Все бойцы в пути или не могут идти."), "", null, 68f));
        }

        private void PickCommander(Mission mission)
        {
            _personal = false;
            _card = false;
            _chosen = mission;
            _pickingCommander = true;
            _gathering = false;

            if (_title != null)
                _title.text = Loc.F("{0}. Кто поведёт отряд?  Esc — назад", Loc.Name(mission.Name));

            Rows(out float y);

            // Personal visit is available on the first two physical maps.
            // It uses the same party picker, but the Lord commands directly.
            if (ExpeditionMapPlan.ForName(mission.Name) != null && SinbinderPlayer.Exists)
            {
                _spawned.Add(Row(y, true,
                    Loc.T("Греховод — вести лично"),
                    Loc.T("Выйти на трёхмерную карту, командовать и собрать добычу самому."),
                    Loc.T("Души может собирать только Греховод."),
                    () => LeadPersonal()));
                y -= 150f;
            }

            var present = new List<Warrior>(MissionBoard.Squad());
            foreach (var member in SquadRoster.Members)
            {
                string why = _board.WhyNot(member, mission);
                bool can = string.IsNullOrEmpty(why);
                var name = member.Name;

                // Пророчество спрашиваем у настоящей души со сцены,
                // а не у записи в составе: у души есть смещения оболочки,
                // а у записи их нет.
                var body = _board.CommanderForecastBody(member, present);
                string prophecy = body != null ? TemperamentPredictor.Describe(body) : "";

                // Имя — по старшинству, как в совете у стола (Core/Naming);
                // до 16 октября здесь стояло голое имя, и без Loc.Name.
                _spawned.Add(Row(y, can,
                    Loc.Name(member.ShownName),
                    !can ? why
                        : (Leadership.CanLead(member.Leadership, mission.Squad) ? Leadership.Describe(member.Leadership)
                            : Leadership.Shortfall(member.Leadership, mission.Squad))
                          + (HealthNote(member).Length>0 ? " · " + HealthNote(member) : ""),
                    prophecy,
                    can ? () => Lead(name) : (System.Action)null));

                y -= 150f;
            }
        }

        /// <summary>
        /// Старший выбран — собрать ему отряд. Открывается с подсказкой
        /// (<see cref="SquadRoster.Suggest"/>): не тронувший ничего уводит
        /// тех же, кого уводил до 16 октября. Опытных в склепе подсказка
        /// не бережёт — кем рискнуть, решает игрок.
        /// </summary>
        private void LeadPersonal()
        {
            _personal = true;
            _leader = Loc.N("Греховод");
            _gathering = true;
            _party.Clear();
            int count = 0;
            foreach(var member in SquadRoster.Members)
                if (count < Room && string.IsNullOrEmpty(_board.WhyNot(member, _chosen)))
                {
                    _party.Add(member.Name);
                    count++;
                }
            ShowParty(null);
        }

        private void Lead(string commanderName)
        {
            _personal = false;
            _leader = commanderName;
            _gathering = true;
            _party.Clear();
            foreach (var name in SquadRoster.Suggest(commanderName, MissionBoard.Fits(commanderName, _chosen),
                                                     keepExperienced: false))
                _party.Add(name);
            ShowParty(null);
        }

        /// <summary>Скольких старший возьмёт сверх себя.</summary>
        private int Room => Mathf.Max(0,
            (_personal ? _chosen.Squad : MissionBoard.Fits(_leader, _chosen)) - 1);

        /// <summary>Отправить отряд или начать личную вылазку.</summary>
        private void Gathered()
        {
            _gathering = false;
            if (_personal)
            {
                if (PersonalExpedition.Enter(_chosen, new List<string>(_party), out var error))
                {
                    Close();
                    return;
                }
                _gathering = true;
                ShowParty(error);
                return;
            }
            // Decisions occur when the squad reaches the location, not before departure.
            Send(_leader, null);
        }

        private void Toggle(string name)
        {
            if (_party.Contains(name)) _party.Remove(name);
            else if (_party.Count < Room) _party.Add(name);
            else { ShowParty(Loc.T("Свободных мест в отряде нет. Сначала снимите выбор с другого бойца.")); return; }
            ShowParty(null);
        }

        /// <summary>
        /// Кого старший возьмёт: строка на каждого, щелчок — идёт или
        /// остаётся. Последняя строка — отправить: с любым числом, хоть одного
        /// старшего (16 октября); меньше совета — заголовок говорит, чем грозит.
        /// </summary>
        private void ShowParty(string warning)
        {
            int total = _party.Count + 1;
            string leader = _personal ? Loc.T("Греховод") : Loc.Name(Shown(_leader));

            // Меньше, чем советуют, — можно; сказано, чем это грозит.
            string risk = total >= _chosen.Squad ? ""
                : total == 1
                    ? Loc.F("Советуют послать {0}, а пойдёт один — охраны от этого меньше не станет.",
                            Leadership.Count(_chosen.Squad))
                    : Loc.F("Советуют послать {0}, а пойдут {1} — охраны от этого меньше не станет.",
                            Leadership.Count(_chosen.Squad), Leadership.Collective(total));

            if (_title != null)
                _title.text = Loc.F("{0}. Кого {1} возьмёт.", Loc.Name(_chosen.Name), leader)
                    + Loc.T("  Esc — назад")
                    + (risk == "" ? "" : "\n" + risk)
                    + (string.IsNullOrEmpty(warning) ? "" : "\n" + warning);

            Rows(out float y);

            var members = new List<SquadRoster.Member>();
            foreach (var m in SquadRoster.Members)
                if (m.Name != _leader && !m.IsAway) members.Add(m);

            // Строк до десятка: шаг — по месту, как в совете у стола, иначе
            // последние уходят за край панели.
            float room = _rows != null ? _rows.rect.height : 0f;
            float step = room > 1f ? Mathf.Min(150f, room / (members.Count + 1)) : 150f;
            float height = Mathf.Max(48f, step - 8f);

            foreach (var m in members)
            {
                string why = _board.WhyNot(m, _chosen);
                bool can = string.IsNullOrEmpty(why);
                bool goes = can && _party.Contains(m.Name);
                string name = m.Name;

                _spawned.Add(Row(y, goes, Loc.Name(m.ShownName), can ? PartyLine(m, goes) : why, "",
                    can ? () => Toggle(name) : (System.Action)null, height));
                y -= step;
            }

            _spawned.Add(Row(y, true,
                _personal ? Loc.T("Войти на карту лично")
                : _party.Count == 0 ? Loc.F("Отправить одного: {0}", leader)
                                  : Loc.F("Отправить отряд — ведёт {0}", leader),
                "", "", Gathered, height));
        }

        /// <summary>Идёт ли и что о нём стоит знать, решая: грех словом, долг, братство.</summary>
        private static string PartyLine(SquadRoster.Member m, bool goes)
        {
            var parts = new List<string> { goes ? Loc.T("идёт") : Loc.T("остаётся в склепе") };
            parts.Add(SoulData.GetSinName(m.Sin).ToLowerInvariant());
            string condition=HealthNote(m);
            if(condition.Length>0) parts.Add(condition.Trim());
            if (m.UnpaidMissions > 0) parts.Add(Grammar.Pick(m.Gender, Loc.T("ему должны"), Loc.T("ей должны")));
            if (m.Brother) parts.Add(Loc.T("брат по оружию"));
            return string.Join(" · ", parts);
        }

        /// <summary>
        /// An actual crypt action: spend real carried silver, repair the
        /// persistent body AND the currently spawned Warrior, then autosave.
        /// Rechecks stock and availability at click time to prevent repeat
        /// purchases from stale UI rows.
        /// </summary>
        private void RepairWarrior(string name)
        {
            if(!CryptMap.Opened || PersonalExpedition.Active ||
               !SquadRoster.TryGet(name,out var member) || member.IsAway)
            { ShowMissions(); return; }

            int cost=ExpeditionHealthRules.TreatmentCost(member.HealthFraction);
            var purse=Inventory.PlayerInventory.Instance;
            if(cost<=0 || purse==null || !purse.SpendGold(cost))
            { ShowMissions(); return; }

            if(!SquadRoster.RepairReturnedWarrior(name))
            {
                purse.AddGold(cost); // reverse a cancelled purchase
                ShowMissions();
                return;
            }

            foreach(var warrior in MissionBoard.Squad())
                if(warrior.DisplayName==name && !warrior.IsDead)
                    warrior.SetHealthFraction(1f);

            Core.SaveSystem.AutoSave();
            ShowMissions();
        }

        private static string HealthNote(SquadRoster.Member member)
        {
            float health=ExpeditionHealthRules.RestoreFraction(member.HealthFraction);
            if(health<0.35f) return Loc.T("тяжело ранен");
            if(health<0.99f) return Loc.T("ранен");
            return "";
        }

        /// <summary>Имя по старшинству для голого имени из состава.</summary>
        private static string Shown(string name)
            => SquadRoster.TryGet(name, out var m) ? m.ShownName : name;

        /// <summary>
        /// Развилка. Игрок <b>предлагает</b>, и это надо было сказать
        /// словами: кнопка, после которой случается не то, что на ней
        /// написано, читается как поломка, пока не объяснено, что это
        /// не приказ.
        /// </summary>
        private void PickOffer(string commanderName)
        {
            _pickingCommander = true;

            if (_title != null)
                _title.text = JunctionCatalog.Situation(_chosen.Junction)
                            + Loc.T("  Что вы им скажете?  Esc — к карте");

            Rows(out float y);

            foreach (var option in JunctionCatalog.Options(_chosen.Junction))
            {
                var offer = option;
                _spawned.Add(Row(y, true,
                    JunctionCatalog.Offer(offer),
                    Loc.T("Это не приказ. Решать будет старший."),
                    "",
                    () => Send(commanderName, offer)));

                y -= 150f;
            }

            // Промолчать — тоже ход: тогда за отряд не говорит никто,
            // и видно, чего он хочет сам.
            _spawned.Add(Row(y, true,
                Loc.T("Промолчать."),
                Loc.T("Пусть решают сами."),
                "",
                () => Send(commanderName, null)));
        }

        private Junction JourneyJunction(string missionName)
        {
            foreach(var mission in _board.Missions)
                if(mission.Name==missionName) return mission.Junction;
            return Junction.None;
        }

        private void PickJourneyDecision(string commanderId)
        {
            SavedAutoExpedition pending=null;
            foreach(var journey in MissionBoard.Journeys)
                if(journey.Commander==commanderId && journey.Phase==1)
                { pending=journey; break; }
            if(pending==null) { ShowMissions(); return; }
            var junction=JourneyJunction(pending.MissionName);
            if(junction==Junction.None)
            {
                _board.OfferJourneyOrder(commanderId,null);
                ShowMissions();
                return;
            }
            _pickingCommander=true;
            if(_title!=null)
                _title.text=JunctionCatalog.Situation(junction)+
                    Loc.T(" Ваш совет будет передан старшему; окончательное решение за ним.");
            Rows(out float y);
            foreach(var option in JunctionCatalog.Options(junction))
            {
                var value=option;
                _spawned.Add(Row(y,true,JunctionCatalog.Offer(value),
                    Loc.T("Предложить действие командиру"),"",
                    () => { _board.OfferJourneyOrder(commanderId,value); ShowMissions(); }));
                y-=150f;
            }
            _spawned.Add(Row(y,true,Loc.T("Пусть командир решает сам"),
                Loc.T("Не отправлять рекомендацию"),"",
                () => { _board.OfferJourneyOrder(commanderId,null); ShowMissions(); }));
        }

        private void Send(string commanderName, MissionAction? offer)
        {
            int before=MissionBoard.Journeys.Count;
            string result=_board.Send(_chosen, commanderName,
                new List<string>(_party), offer);
            if (MissionBoard.Journeys.Count != before)
            {
                ShowMissions();
                return;
            }

            _party.RemoveWhere(name => !SquadRoster.TryGet(name, out var member) ||
                !string.IsNullOrEmpty(_board.WhyNot(member, _chosen)));
            _gathering = true;
            ShowParty(result);
        }

        /// <summary>
        /// Old scenes contain a fixed-height list of mission buttons with
        /// no scroll component. Runtime installation preserves those scenes
        /// while ensuring every mission and archived replay stays reachable.
        /// </summary>
        private void EnsureScrolling()
        {
            if (_rows == null || _missionScroll != null) return;
            var existing = _rows.GetComponentInParent<ScrollRect>();
            if (existing != null)
            {
                _missionScroll = existing;
                if (existing.content != null) _rows = existing.content;
                return;
            }

            var viewport = _rows;
            if (viewport.GetComponent<RectMask2D>() == null)
                viewport.gameObject.AddComponent<RectMask2D>();

            var contentObj = new GameObject("Список экспедиций — прокрутка",
                typeof(RectTransform));
            var content = (RectTransform)contentObj.transform;
            content.SetParent(viewport, false);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.sizeDelta = new Vector2(0f, Mathf.Max(1f, viewport.rect.height));
            content.anchoredPosition = Vector2.zero;

            _missionScroll = viewport.gameObject.AddComponent<ScrollRect>();
            _missionScroll.viewport = viewport;
            _missionScroll.content = content;
            _missionScroll.horizontal = false;
            _missionScroll.vertical = true;
            _missionScroll.movementType = ScrollRect.MovementType.Clamped;
            _missionScroll.scrollSensitivity = 34f;
            _missionScroll.inertia = true;
            _rows = content;
        }

        private void Rows(out float y)
        {
            EnsureScrolling();
            foreach (var go in _spawned) if (go != null) Destroy(go);
            _spawned.Clear();
            if (_rows != null)
                _rows.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
                    _missionScroll != null ? _missionScroll.viewport.rect.height : 550f);
            if (_missionScroll != null)
                _missionScroll.verticalNormalizedPosition = 1f;
            y = 0f;
        }

        private GameObject Row(float y, bool bright, string title, string second,
            string third, System.Action onClick, float height = 140f, string evidence = null, bool fitHead = false)
        {
            var go = new GameObject(title, typeof(RectTransform));
            go.transform.SetParent(_rows, false);

            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, height);
            rt.anchoredPosition = new Vector2(0f, y);
            if (_missionScroll != null && _rows != null)
            {
                // Rows are top-anchored; extend the content's actual size
                // or Unity's ScrollRect will clamp all scrolling to zero.
                float required = -y + height + 12f;
                if (required > _rows.rect.height)
                    _rows.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, required);
            }

            var plate = go.AddComponent<Image>();
            plate.color = bright
                ? new Color(0.10f, 0.09f, 0.08f, 0.92f)
                : new Color(0.07f, 0.06f, 0.06f, 0.80f);

            // Кнопка только там, где нажатие сработает. Строка, которая
            // не сработает, не должна и нажиматься.
            if (onClick != null)
            {
                var button = go.AddComponent<Button>();
                button.targetGraphic = plate;
                button.onClick.AddListener(() => { if (!ExpeditionReplayViewer.BlocksMapClick) onClick(); });
            }

            // Узкая строка (сбор отряда) — имя и одна строка под ним.
            if (height < 100f)
            {
                Label(rt, title, 24, new Vector2(18f, -6f), 30f, bright, fit: fitHead);
                Label(rt, second, 18, new Vector2(18f, -Mathf.Min(36f, height * 0.55f)), 24f, bright, fit: fitHead);
                return go;
            }

            Label(rt, title, 28, new Vector2(18f, -10f), 36f, bright, fit: fitHead);
            Label(rt, second, 20, new Vector2(18f, -46f), 28f, bright, fit: fitHead);
            if (evidence == null)
                Label(rt, third, 20, new Vector2(18f, -76f), 58f, bright);
            else
            {
                Label(rt, evidence, 18, new Vector2(18f, -75f), 46f, bright, fit: true);
                Label(rt, third, 19, new Vector2(18f, -122f), 45f, bright, fit: true);
            }

            return go;
        }

        // ── Карта окрестностей в шаре (автор, 23.11: «в шаре — рельефная общая карта с точками
        // интереса») ──

        private Text _preview;

        /// <summary>
        /// Слева — шар с рельефной картой (<see cref="ReliefMap"/>, та же земля, что в стекле на
        /// столе): склеп, пепелище лагеря, места; огни — отряды в пути. Справа — что за место под
        /// курсором, подсказка, охотник и выход. Нажатие на место — его карточка. Вернёт высоту.
        /// </summary>
        private float MapBlock(float y)
        {
            float view = _missionScroll != null ? _missionScroll.viewport.rect.height : 550f;
            float height = Mathf.Max(540f, view - 10f), ball = height - 20f;
            var go = new GameObject("Карта окрестностей", typeof(RectTransform));
            go.transform.SetParent(_rows, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(0f, 1f);
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, height);
            rt.anchoredPosition = new Vector2(0f, y);
            Grow(y, height);
            _spawned.Add(go);

            var sphere = ReliefMap.Ball(rt, ball, new Vector2(0f, -10f));
            foreach (var journey in MissionBoard.Journeys)
                if (ReliefMap.Has(journey.MissionName))
                    ReliefMap.Glow(sphere, journey.MissionName, new Color(1f, 0.93f, 0.78f));
            ReliefMap.Point(sphere, ReliefMap.Camp, Loc.T("Пепелище лагеря"), "", new Color(0.55f, 0.50f, 0.46f),
                            false, _font, null, home: true);
            ReliefMap.Point(sphere, ReliefMap.Crypt, Loc.T("Склеп"), "", new Color(0.55f, 0.75f, 0.85f),
                            true, _font, null, home: true);
            foreach (var mission in _board.Missions)
            {
                var m = mission;
                bool can = CanGo(m);
                var plan = ExpeditionMapPlan.ForName(m.Name);
                bool known = plan != null && Survivors.KnownAt(plan.Id).Count > 0;
                bool been = plan != null && PersonalExpedition.KnownAbout(plan).Count > 0;
                bool away = false;
                foreach (var j in MissionBoard.Journeys) away |= j.MissionName == m.Name;
                string note = away ? Loc.T("там ваш отряд") : known ? Loc.T("там ждут знакомые") : been ? Loc.T("вы там были") : "";
                var colour = known ? new Color(0.90f, 0.36f, 0.28f) : new Color(0.92f, 0.76f, 0.40f);
                ReliefMap.Point(sphere, m.Name, Loc.Name(m.Name), note, colour, can, _font, () => ShowCard(m), () => Preview(m));
            }

            // Правый столбец.
            float x = ball + 24f, w = Mathf.Max(200f, (_rows.rect.width > 10f ? _rows.rect.width : 952f) - x - 8f);
            TextAt(rt, x, -14f, w, 40f, Loc.T("Окрестности склепа"), 28, new Color(0.95f, 0.90f, 0.80f));
            TextAt(rt, x, -56f, w, 96f, FirstTime()
                ? Loc.T("Нажмите на место в шаре, чтобы узнать о нём. Выберите старшего, чтобы отправить отряд, "
                      + "или «Греховод — вести лично», если этот вариант доступен.")
                : Loc.T("Нажмите на место в шаре, чтобы прочесть о нём."), 19, new Color(0.78f, 0.74f, 0.68f));
            _preview = TextAt(rt, x, -164f, w, 260f, Loc.T("Наведите на место — здесь будет, что о нём говорят."),
                              20, new Color(0.86f, 0.83f, 0.78f));

            var hunters = Survivors.Hunters();
            if (hunters.Count > 0)
            {
                // Кто ищет Греховода сам — известно по слуху, принесённому в склеп; места у него нет —
                // он там, куда пойдёте вы.
                var names = new List<string>();
                foreach (var hunter in hunters) names.Add(Survivors.Shown(hunter));
                TextAt(rt, x, -440f, w, 70f, Loc.F("Ищет Греховода: {0}. Куда пойдёте вы, туда придёт и он.",
                    string.Join(", ", names)), 18, new Color(0.90f, 0.36f, 0.28f));
            }

            if (MissionBoard.Journeys.Count > 0)
                TextAt(rt, x, -(height - 108f), w, 30f, Loc.T("Время вылазок остановлено, пока открыта карта."),
                       16, new Color(0.62f, 0.58f, 0.52f));
            ButtonAt(rt, x, -(height - 74f), w, 64f, Loc.T("Продолжить игру"), Close);
            return height;
        }

        /// <summary>Первый поход ещё не начат: ни отряд не уходил, ни Греховод не водил сам.</summary>
        private bool FirstTime()
            => _board != null && _board.Sent == 0 && !PersonalExpedition.SnapshotProgress().Exists(s => s.Visits > 0);

        /// <summary>Что за место под курсором: имя, слух, опасность словами.</summary>
        private void Preview(Mission m)
        {
            if (_preview == null) return;
            _preview.text = $"<size=25>{Loc.Name(m.Name)}</size>\n{m.Rumour}\n\n{MissionCatalog.Danger(m)}";
        }

        private Text TextAt(RectTransform parent, float x, float top, float width, float height, string text, int size, Color colour)
        {
            var go = new GameObject("Текст", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f); rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(width, height);
            rt.anchoredPosition = new Vector2(x, top);
            var label = go.AddComponent<Text>();
            label.font = _font; label.fontSize = size; label.text = text; label.color = colour;
            label.supportRichText = true; label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap; label.verticalOverflow = VerticalWrapMode.Truncate;
            label.alignment = TextAnchor.UpperLeft;
            return label;
        }

        private void ButtonAt(RectTransform parent, float x, float top, float width, float height, string text, System.Action onClick)
        {
            var go = new GameObject(text, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f); rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(width, height);
            rt.anchoredPosition = new Vector2(x, top);
            var plate = go.AddComponent<Image>();
            plate.color = new Color(0.14f, 0.12f, 0.10f, 0.95f);
            var button = go.AddComponent<Button>();
            button.targetGraphic = plate;
            button.onClick.AddListener(() => { if (!ExpeditionReplayViewer.BlocksMapClick) onClick(); });
            var label = Caption(rt, text, 26, -16f, true);
            label.alignment = TextAnchor.UpperCenter;
        }

        private Text Caption(RectTransform parent, string text, int size, float top, bool bright)
        {
            var go = new GameObject("Подпись", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(0f, size + 8f);
            rt.anchoredPosition = new Vector2(0f, top);
            var label = go.AddComponent<Text>();
            label.font = _font; label.fontSize = size; label.text = text; label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.color = bright ? new Color(0.91f, 0.89f, 0.85f) : new Color(0.55f, 0.52f, 0.48f);
            return label;
        }

        /// <summary>Плашка с заголовком и текстом любой длины. Вернёт высоту.</summary>
        private float TextBlock(float y, string title, string body)
        {
            var go = new GameObject(title, typeof(RectTransform));
            go.transform.SetParent(_rows, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(0f, 1f);
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            rt.anchoredPosition = new Vector2(0f, y);
            go.AddComponent<Image>().color = new Color(0.10f, 0.09f, 0.08f, 0.92f);
            _spawned.Add(go);
            Label(rt, title, 26, new Vector2(18f, -10f), 34f, true);

            // Высота текста — по ширине плашки: строки переносятся, плашка растёт под них.
            float width = Mathf.Max(1f, (_rows != null ? _rows.rect.width : 900f) - 36f);
            var probe = new GameObject("Текст", typeof(RectTransform));
            probe.transform.SetParent(rt, false);
            var pt = (RectTransform)probe.transform;
            pt.anchorMin = new Vector2(0f, 1f); pt.anchorMax = new Vector2(1f, 1f); pt.pivot = new Vector2(0f, 1f);
            pt.offsetMin = new Vector2(18f, 0f); pt.offsetMax = new Vector2(-18f, 0f);
            var text = probe.AddComponent<Text>();
            text.font = _font; text.fontSize = 21; text.text = body; text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow;
            text.color = new Color(0.86f, 0.84f, 0.80f);
            text.lineSpacing = 1.1f;
            float textHeight = text.cachedTextGeneratorForLayout.GetPreferredHeight(body,
                text.GetGenerationSettings(new Vector2(width, 0f))) / Mathf.Max(0.01f, text.pixelsPerUnit);
            pt.sizeDelta = new Vector2(pt.sizeDelta.x, textHeight + 4f);
            pt.anchoredPosition = new Vector2(18f, -50f);

            float height = 50f + textHeight + 20f;
            rt.sizeDelta = new Vector2(0f, height);
            Grow(y, height);
            return height;
        }

        /// <summary>Ряд кнопок поровну по ширине: «Выйти» и «Продолжить».</summary>
        private void Buttons(float y, params (string label, bool enabled, System.Action onClick)[] buttons)
        {
            const float height = 76f;
            var go = new GameObject("Кнопки", typeof(RectTransform));
            go.transform.SetParent(_rows, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(0f, 1f);
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, height);
            rt.anchoredPosition = new Vector2(0f, y);
            Grow(y, height);
            _spawned.Add(go);
            for (int i = 0; i < buttons.Length; i++)
            {
                var (label, enabled, onClick) = buttons[i];
                var b = new GameObject(label, typeof(RectTransform));
                b.transform.SetParent(rt, false);
                var bt = (RectTransform)b.transform;
                bt.anchorMin = new Vector2((float)i / buttons.Length, 0f);
                bt.anchorMax = new Vector2((float)(i + 1) / buttons.Length, 1f);
                bt.offsetMin = new Vector2(i == 0 ? 0f : 6f, 0f);
                bt.offsetMax = new Vector2(i == buttons.Length - 1 ? 0f : -6f, 0f);
                var plate = b.AddComponent<Image>();
                bool primary = i == buttons.Length - 1;
                plate.color = !enabled ? new Color(0.07f, 0.06f, 0.06f, 0.80f)
                    : primary ? new Color(0.30f, 0.22f, 0.10f, 0.95f) : new Color(0.12f, 0.11f, 0.10f, 0.95f);
                if (enabled && onClick != null)
                {
                    var button = b.AddComponent<Button>();
                    button.targetGraphic = plate;
                    var act = onClick;
                    button.onClick.AddListener(() => { if (!ExpeditionReplayViewer.BlocksMapClick) act(); });
                }
                var text = Caption(bt, label, 28, -20f, enabled);
                text.alignment = TextAnchor.UpperCenter;
            }
        }

        /// <summary>Прокрутка должна знать настоящую высоту содержимого, иначе низ не достать.</summary>
        private void Grow(float y, float height)
        {
            if (_missionScroll == null || _rows == null) return;
            float required = -y + height + 12f;
            if (required > _rows.rect.height)
                _rows.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, required);
        }

        private void Label(RectTransform parent, string text, int size,
            Vector2 offset, float height, bool bright, bool fit = false)
        {
            var go = new GameObject("Строка", typeof(RectTransform));
            go.transform.SetParent(parent, false);

            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.offsetMin = new Vector2(offset.x, 0f);
            rt.offsetMax = new Vector2(-18f, 0f);
            rt.sizeDelta = new Vector2(rt.sizeDelta.x, height);
            rt.anchoredPosition = new Vector2(offset.x, offset.y);

            var label = go.AddComponent<Text>();
            label.font = _font;
            label.fontSize = size;
            label.alignment = TextAnchor.UpperLeft;
            label.color = bright
                ? new Color(0.91f, 0.89f, 0.85f)
                : new Color(0.55f, 0.52f, 0.48f);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = fit ? VerticalWrapMode.Truncate : VerticalWrapMode.Overflow;
            if (fit)
            {
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 16;
                label.resizeTextMaxSize = size;
            }
            label.raycastTarget = false;
            label.text = text;
        }
    }
}
