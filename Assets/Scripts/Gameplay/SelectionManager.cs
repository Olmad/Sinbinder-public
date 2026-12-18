// Перевод: текст через Loc
using System.Collections.Generic;
using UnityEngine;

using Sinbinder.Core;
namespace Sinbinder.Gameplay
{
    public class SelectionManager : MonoBehaviour
    {
        /// <summary>
        /// Игрок отдал приказ: какой и скольким. Приказ — не факт, а просьба,
        /// и услышать её должны не только воины: на «отходить» в доле 5
        /// трубит рог, и это единственное место, где такой момент виден.
        /// </summary>
        public static event System.Action<CommandKind, int> OnPlayerOrder;

        public static SelectionManager Instance { get; private set; }

        [SerializeField] private RectTransform _selectionBox;
        [Tooltip("По каким слоям искать юнитов. По умолчанию по всем: "
               + "отдельного слоя для воинов в проекте нет, а пустая маска "
               + "означает «ни по каким» — луч не находил никого и выделение "
               + "не работало вовсе. Что попало под луч действительно юнит, "
               + "решает SelectionComponent, а не слой.")]
        [SerializeField] private LayerMask _unitLayer = ~0;

        [SerializeField] private LayerMask _groundLayer = ~0;

        private List<SelectionComponent> _selectedUnits = new();
        private List<SelectionComponent> _allUnits = new();

        private Vector2 _selectionStart;
        private bool _isSelecting;
        private bool _complainedEmpty;
        private Camera _cam;

        public System.Action<List<SelectionComponent>> OnSelectionChanged;

        void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
                _cam = Camera.main;
            }
            else
            {
                Destroy(gameObject);
            }
        }

        void Update()
        {
            // Обзор решения, окно или смена роли могут забрать кадр отпускания.
            // Старая кнопка не владеет следующим нажатием; один Up всё ещё нужно
            // обработать ниже, если он относится к принятому нажатию в мире.
            if ((_selectionPressed || _swallowUp) &&
                (Input.GetMouseButtonDown(0) || (!Input.GetMouseButton(0) && !Input.GetMouseButtonUp(0))))
                CancelGesture();

            if (DreamTutorialDirector.InputLocked) return;
            // Фоторежим (F8): мышь и клавиши — камере, не отряду.
            if (Sinbinder.Dev.PhotoMode.Active) return;

            // На паузе игрок разговаривает с панелью, а не с отрядом.
            //
            // Без этой строки любая открытая панель — совет, выбор тела,
            // карта вылазок — продолжала пропускать выделение и приказы
            // мимо себя: щелчок по строке панели попадал заодно и в землю
            // за ней, а Esc «назад» снимал приказы с отряда. Панель ставит
            // паузу, значит пауза и есть признак того, что руки заняты.
            if ((Core.GamePauseController.Instance != null &&
                 Core.GamePauseController.Instance.IsPaused) || UI.Modal.Any || OpeningReveal.Busy) return;
            if (Dialogue.DialogueCameraController.Instance != null &&
                Dialogue.DialogueCameraController.Instance.InDialogue) return;

            // U is a player-facing review of a decision that has ALREADY
            // happened. It never asks the soul to decide again and cannot
            // replace the ongoing tutorial's scripted first Court.
            // Not J: J is SatchelHands' "next jar" in every scene, so one press
            // switched the jar AND opened the Court (review 16.11).
            if (Sinbinder.Core.Controls.Down(Sinbinder.Core.Act.Review) && !SoulCourt.Sitting &&
                (DreamTutorialDirector.Instance == null ||
                 DreamTutorialDirector.StageName == "Finished"))
            {
                ReviewLastCommand();
                return;
            }

            var view = Camera.main != null ? Camera.main.GetComponent<RTS_Camera>() : null;
            if (Sinbinder.Core.Controls.Down(Sinbinder.Core.Act.View) ||
                (view != null && view.FirstPersonNow && Sinbinder.Core.Controls.Down(Sinbinder.Core.Act.Role)))
            { CancelGesture(); return; }
            if (view != null && (view.WarriorModeNow || !view.MouseActionsReady))
            { CancelGesture(); return; }

            if (Aiming != CommandKind.None)
            {
                HandleAiming();
                HandleStanceInput();
                return;
            }

            HandleSelectionInput();
            HandleCommandInput();
            HandleStanceInput();
        }

        // ---------- прицел: приказ с точкой из панели или с клавиши ----------

        /// <summary>
        /// Какой приказ ждёт точки: «Идти», «Атака» или «Отход» нажаты
        /// на панели (или M, T, X), и следующий щелчок указывает, куда.
        /// Как в Warcraft 3. ПКМ — передумать.
        /// </summary>
        public CommandKind Aiming { get; private set; } = CommandKind.None;

        /// <summary>Отпущенная кнопка мыши принадлежит прицелу или панели, а не выделению.</summary>
        private bool _swallowUp;
        private bool _selectionPressed;

        private void CancelGesture()
        {
            bool hadBox = _isSelecting;
            _isSelecting = false;
            _selectionPressed = false;
            _swallowUp = false;
            if (hadBox)
            {
                var box = Box();
                if (box != null) box.gameObject.SetActive(false);
            }
            // Выделенные воины и их приказы не изменяются.
        }

        public void Aim(CommandKind kind)
        {
            if (_selectedUnits.Count == 0) return;
            Aiming = kind;
        }

        public void StopAiming() => Aiming = CommandKind.None;

        private void HandleAiming()
        {
            if (Input.GetMouseButtonUp(0)) _swallowUp = false;
            if (_selectedUnits.Count == 0) { StopAiming(); return; }

            if (Input.GetMouseButtonDown(1)) { StopAiming(); return; }
            if (!Input.GetMouseButtonDown(0)) return;

            // Щелчок по панели не отдаёт приказ. Даже если прицел отменят
            // до отпускания кнопки, тот же жест не должен выбрать кого-то в мире.
            _swallowUp = true;
            if (OverPanels(Input.mousePosition)) return;

            Ray ray = Cam().ScreenPointToRay(Input.mousePosition);
            if (!Physics.Raycast(ray, out RaycastHit hit, 100f)) return;

            // «Атака» по живому чужому — бить его; по земле — атака с ходу,
            // как A-щелчок в Warcraft 3: идти туда и бить всех по дороге.
            if (Aiming == CommandKind.Attack)
            {
                var foe = hit.collider.GetComponentInParent<Warrior>();
                if (foe == null || foe.IsDead || foe.Team == Team.Player)
                {
                    OrderPoint(hit.point, CommandKind.AttackMove);
                    StopAiming();
                    return;
                }
            }

            if (Aiming == CommandKind.Patrol)
            {
                OrderPoint(hit.point, CommandKind.Patrol);
                StopAiming();
                return;
            }

            OrderAt(hit, Aiming == CommandKind.FallBack);
            StopAiming();
        }

        /// <summary>
        /// Приказ с точкой без цели: атака с ходу или патруль. Греховод
        /// просто идёт туда — он не голосует. Голос Греховода — как у всех
        /// приказов.
        /// </summary>
        private void OrderPoint(Vector3 point, CommandKind kind)
        {
            if (!DreamTutorialDirector.PermitDestination(point)) return;
            int given = 0;

            foreach (var unit in _selectedUnits)
            {
                if (unit == null) continue;
                var warrior = unit.GetComponent<Warrior>();
                if (!Ours(warrior)) continue;

                if (warrior is SinbinderPlayer)
                {
                    var legs = warrior.GetComponent<UnitMover>();
                    if (legs != null && !HeroWalksHimself()) { legs.CommandMove(point); given++; }
                    continue;
                }

                if (!Hear(warrior, out float muffle)) continue;

                if (kind == CommandKind.Patrol) warrior.IssuePatrol(point, muffle);
                else warrior.IssueCommand(kind, point, null, muffle);
                given++;
            }

            TellUnheard();
            if (given > 0) OnPlayerOrder?.Invoke(kind, given);
        }

        /// <summary>Кто выделен — для панели приказов.</summary>
        public enum Picked { Nobody, HeroOnly, Squad }

        public Picked Selection
        {
            get
            {
                bool hero = false, squad = false;
                foreach (var unit in _selectedUnits)
                {
                    if (unit == null) continue;
                    var w = unit.GetComponent<Warrior>();
                    if (!Ours(w)) continue;
                    if (w is SinbinderPlayer) hero = true;
                    else squad = true;
                }
                return squad ? Picked.Squad : hero ? Picked.HeroOnly : Picked.Nobody;
            }
        }

        /// <summary>
        /// H — держать позицию, G — обороняться, C — снять приказ.
        ///
        /// Снятие было на Esc, и одно нажатие делало две вещи: снимало
        /// приказ и открывало меню паузы, которое слушает ту же клавишу.
        /// Автор, 24 сентября: «Отмена приказа — на C (cancel)». Esc
        /// теперь только меню.
        /// Это тоже предложения, а не команды: голосование решает.
        /// </summary>
        private void HandleStanceInput()
        {
            if (_selectedUnits.Count == 0) return;

            if (Sinbinder.Core.Controls.Down(Sinbinder.Core.Act.StanceHold)) Stance(CommandKind.Hold);
            // Оборона на G, а не на D: D одновременно ведёт камеру вправо
            // (RTS_Camera), и при выделенном отряде одно нажатие делало
            // и то и другое. WASD принадлежат камере целиком.
            // G с вещью в руках — отпустить её (HandsDrop), а не «оборона».
            else if (Sinbinder.Core.Controls.Down(Sinbinder.Core.Act.StanceDefend) && !HandsDrop.Busy) Stance(CommandKind.Defend);
            else if (Sinbinder.Core.Controls.Down(Sinbinder.Core.Act.StanceFree)) Stance(CommandKind.None);

            // Приказы с точкой — через прицел, как на панели (UI.CommandPanel).
            else if (Sinbinder.Core.Controls.Down(Sinbinder.Core.Act.OrderMove)) Aim(CommandKind.Move);
            else if (Sinbinder.Core.Controls.Down(Sinbinder.Core.Act.OrderAttack)) Aim(CommandKind.Attack);
            else if (Sinbinder.Core.Controls.Down(Sinbinder.Core.Act.OrderFallBack)) Aim(CommandKind.FallBack);
            else if (Sinbinder.Core.Controls.Down(Sinbinder.Core.Act.OrderPatrol)) Aim(CommandKind.Patrol);
        }

        /// <summary>
        /// Приказ без точки всем выделенным: держать, обороняться или
        /// <see cref="CommandKind.None"/> — снять приказ. Зовут клавиши
        /// и панель приказов.
        /// </summary>
        public void Stance(CommandKind kind)
        {
            bool clear = kind == CommandKind.None;

            foreach (var unit in _selectedUnits)
            {
                if (unit == null) continue;
                var warrior = unit.GetComponent<Warrior>();
                if (!Ours(warrior)) continue;

                if (!Hear(warrior, out float muffle)) continue;

                if (clear) warrior.ClearCommand();
                else warrior.IssueCommand(kind, warrior.transform.position, null, muffle);
            }

            TellUnheard();
        }

        /// <summary>Суд над последним решением выбранного воина; Shift — полный суд.</summary>
        public static KeyCode ReviewKey => Sinbinder.Core.Controls.Key(Sinbinder.Core.Act.Review);

        /// <summary>
        /// Replay the exact LAST ORDER decision of one selected soldier in
        /// the existing Soul Court. This does NOT create a second AOS
        /// decision, raise a refusal event or grant memory/reputation.
        /// Non-order autonomous decisions require a separate court layout:
        /// claiming that the soldier obeyed a nonexistent order would lie.
        /// </summary>
        private void ReviewLastCommand()
        {
            var log = FindFirstObjectByType<UI.BattleLogUI>();
            void Notice(string message)
            {
                if (log != null) log.Write(message);
                else Debug.Log("[СУД] " + message);
            }

            Warrior chosen = null;
            foreach(var unit in _selectedUnits)
            {
                if (unit == null) continue;
                var warrior = unit.GetComponentInParent<Warrior>();
                if (warrior == null || warrior is SinbinderPlayer ||
                    warrior.IsDead || warrior.Team != Team.Player) continue;
                if(chosen != null && chosen != warrior)
                {
                    Notice(Core.Loc.T("Для суда выберите одного воина, а не весь отряд."));
                    return;
                }
                chosen = warrior;
            }

            if (chosen == null)
            {
                Notice(Core.Loc.T("Для суда выберите одного живого воина."));
                return;
            }

            var mind = chosen.GetComponent<AOS.AOSWarriorWrapper>();
            if (mind == null || mind.LastContext == null ||
                mind.LastDecisionBallot == null || mind.LastDecisionBallot.Count == 0)
            {
                Notice(Core.Loc.T("У выбранного воина ещё нет записанного решения."));
                return;
            }

            if (!mind.LastContext.HasCommand)
            {
                Notice(Core.Loc.T("Последнее решение принято без приказа. Для него нужен суд самостоятельного поступка."));
                return;
            }

            // The Court needs a cinematic camera and letterbox. Give
            // actionable feedback instead of printing "Court started"
            // when a minimalist expedition scene has no Court rig.
            if (Camera.main == null ||
                (Dialogue.DialogueCameraController.Instance == null &&
                 FindFirstObjectByType<Dialogue.DialogueCameraController>() == null) ||
                (UI.Letterbox.Instance == null &&
                 FindFirstObjectByType<UI.Letterbox>(FindObjectsInactive.Include) == null))
            {
                Notice(Core.Loc.T("Зал Суда души недоступен в этой сцене."));
                return;
            }

            Notice(Core.Loc.F("Суд души: последнее решение воина {0}.",
                Core.Loc.Name(chosen.DisplayName)));
            bool showFullCourt = Input.GetKey(KeyCode.LeftShift) ||
                                 Input.GetKey(KeyCode.RightShift);
            StartCoroutine(SoulCourt.Convene(chosen, mind.NaturalDecisionDetail,
                mind.LastContext, mind.LastDecisionOrderKind, brief: !showFullCourt,
                originalVotes: mind.LastDecisionBallot,
                compelledByWhisper: mind.LastWhisperCompelled,
                force: true));
        }

        // ---------- голос Греховода ----------

        private readonly List<Warrior> _unheard = new();

        /// <summary>
        /// Слышит ли воин приказ и насколько громко (<see cref="Voice"/>).
        /// Не слышит — приказа ему нет вовсе: это не отказ, и ни слова
        /// «отказывается», ни наезда камеры не будет.
        /// </summary>
        private bool Hear(Warrior warrior, out float muffle)
        {
            muffle = Voice.MuffleFor(warrior);
            if (Voice.Heard(muffle)) return true;

            _unheard.Add(warrior);
            return false;
        }

        /// <summary>
        /// Кто не расслышал последний приказ. Слушает сбор у стола (<see cref="CampMuster"/>):
        /// Карган называет их вслух, а не только журнал.
        /// </summary>
        public static event System.Action<IReadOnlyList<Warrior>> Unheard;

        /// <summary>Одна строка на приказ, а не по строке на глухого.</summary>
        private void TellUnheard()
        {
            if (_unheard.Count == 0) return;
            Unheard?.Invoke(_unheard);

            string line;
            if (_unheard.Count == 1)
            {
                var w = _unheard[0];
                line = Core.Grammar.Pick(w.Gender,
                    Loc.F("{0} не расслышал приказ: Греховод далеко.", Loc.Name(w.DisplayName)),
                    Loc.F("{0} не расслышала приказ: Греховод далеко.", Loc.Name(w.DisplayName)));
            }
            else
            {
                var names = new List<string>();
                foreach (var w in _unheard) names.Add(Loc.Name(w.DisplayName));
                line = Loc.F("Не расслышали приказ: {0}. Греховод далеко.", string.Join(", ", names));
            }

            _unheard.Clear();
            FindFirstObjectByType<UI.BattleLogUI>()?.Write(line);
        }

        /// <summary>Имя объекта рамки. Его же ставит сборщик сцен.</summary>
        private const string BoxName = "Рамка выделения";

        /// <summary>
        /// Щелчок пришёлся на панель, а не на землю: панель приказов или нижняя
        /// полоса выбранного. Полоса во всю ширину, и щелчок по ней снимал бы
        /// выделение — она пропадала бы прямо из-под мыши.
        /// </summary>
        private static bool OverPanels(Vector2 screen)
            => UI.CommandPanel.Covers(screen) || UI.SelectedUnitPanelUI.Covers(screen) || UI.MiniMap.Covers(screen);

        /// <summary>
        /// Камера, найденная заново, если прежней не стало.
        ///
        /// Та же беда, что у рамки: менеджер переживает смену сцен,
        /// а камера — нет. Ссылка бралась один раз в Awake, и со второй
        /// сцены каждый щелчок бил бы по уничтоженному объекту.
        /// </summary>
        private Camera Cam()
        {
            if (_cam == null) _cam = Camera.main;
            return _cam;
        }

        /// <summary>
        /// Смотрит ли игрок глазами героя. Тогда курсор заперт в середине
        /// экрана: тянуть рамку нечем, и щелчок означает «то, на что смотрю».
        /// </summary>
        private bool FirstPerson()
        {
            var cam = Cam();
            if (cam == null) return false;

            var view = cam.GetComponent<RTS_Camera>();
            return view != null && view.FirstPersonNow;
        }

        /// <summary>
        /// Рамка выделения, найденная заново, если прежней не стало.
        ///
        /// Менеджер переживает смену сцен (<c>DontDestroyOnLoad</c>
        /// в Awake), а рамка живёт на Canvas и умирает вместе со сценой.
        /// Ссылки, связанной в сборщике, хватало бы ровно на одну сцену:
        /// со второй рамка стала бы невидимой, и понять почему было бы
        /// нечем — выделение-то работает.
        ///
        /// Ищем через <see cref="Transform.Find"/>, а не
        /// <c>GameObject.Find</c>: рамка выключена, пока её не тянут,
        /// а выключенные объекты второй не находит.
        /// </summary>
        private RectTransform Box()
        {
            if (_selectionBox != null) return _selectionBox;

            foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.InstanceID))
            {
                var found = canvas.transform.Find(BoxName) as RectTransform;
                if (found == null) continue;

                _selectionBox = found;
                return found;
            }

            return null;
        }

        /// <summary>
        /// Во сколько раз холст растянут против своего эталона.
        /// Единица, если холста нет: тогда и делить не на что.
        /// </summary>
        private static float CanvasScale(RectTransform box)
        {
            var canvas = box.GetComponentInParent<Canvas>();
            if (canvas == null) return 1f;

            return Mathf.Approximately(canvas.scaleFactor, 0f) ? 1f : canvas.scaleFactor;
        }

        public void RegisterUnit(SelectionComponent unit)
        {
            if (!_allUnits.Contains(unit))
                _allUnits.Add(unit);
        }

        public void UnregisterUnit(SelectionComponent unit)
        {
            _allUnits.Remove(unit);
            _selectedUnits.Remove(unit);
        }

        private void HandleSelectionInput()
        {
            // Нажатие по панели приказов: кнопка своё сделала, выделение
            // и рамка его не видят — вплоть до отпускания.
            if (Input.GetMouseButtonDown(0) && OverPanels(Input.mousePosition))
            {
                _swallowUp = true;
                return;
            }

            if (_swallowUp)
            {
                if (Input.GetMouseButtonUp(0)) _swallowUp = false;
                return;
            }

            if (Input.GetMouseButtonDown(0))
            {
                _selectionPressed = true;
                _selectionStart = Input.mousePosition;

                // В первом лице рамки нет: курсор заперт, тянуть нечем.
                // Щелчок при этом работает как был — луч из середины
                // экрана и есть прицел.
                _isSelecting = !FirstPerson();

                var box = _isSelecting ? Box() : null;
                if (box != null)
                {
                    box.gameObject.SetActive(true);
                    box.position = _selectionStart;
                    box.sizeDelta = Vector2.zero;
                }
            }

            if (_isSelecting && Input.GetMouseButton(0))
            {
                Vector2 currentPos = Input.mousePosition;
                Vector2 min = Vector2.Min(_selectionStart, currentPos);
                Vector2 max = Vector2.Max(_selectionStart, currentPos);

                var box = Box();
                if (box != null)
                {
                    // position — в экранных пикселях (холст экранный),
                    // а sizeDelta — в единицах холста. При CanvasScaler
                    // это разные вещи: без деления на масштаб рамка
                    // совпадала бы с курсором только на 1920×1080,
                    // а на любом другом экране отставала бы от него.
                    box.position = min;
                    box.sizeDelta = (max - min) / CanvasScale(box);
                }
            }

            if (Input.GetMouseButtonUp(0) && _selectionPressed)
            {
                _selectionPressed = false;
                _isSelecting = false;
                var box = Box();
                if (box != null)
                    box.gameObject.SetActive(false);

                float dragDistance = Vector2.Distance(_selectionStart, Input.mousePosition);

                if (dragDistance < 10f)
                {
                    HandleSingleClick();
                }
                else
                {
                    HandleBoxSelection();
                }
            }
        }

        private void HandleSingleClick()
        {
            Ray ray = Cam().ScreenPointToRay(Input.mousePosition);
            if (Physics.Raycast(ray, out RaycastHit hit, 100f, _unitLayer))
            {
                var unit = hit.collider.GetComponentInParent<SelectionComponent>();

                // Павший стоит на месте и ловит луч, но выделять
                // в нём некого: щелчок по нему — промах.
                var who = unit != null ? unit.GetComponentInParent<Warrior>() : null;
                if (who != null && who.IsDead) unit = null;

                if (unit != null)
                {
                    if (!Input.GetKey(KeyCode.LeftShift))
                        DeselectAll();

                    SelectUnit(unit);
                }
                else
                {
                    DeselectAll();
                }
            }
            else
            {
                DeselectAll();
            }
        }

        private void HandleBoxSelection()
        {
            // Shift копит выделение — и рамкой тоже, а не только щелчком.
            // Раньше рамка сбрасывала набранное всегда, и две половины
            // одного жеста вели себя по-разному: щелчком с Shift воин
            // добавлялся, рамкой с Shift — отряд начинался заново.
            if (!Input.GetKey(KeyCode.LeftShift) && !Input.GetKey(KeyCode.RightShift))
                DeselectAll();

            SelectInRect(_selectionStart, Input.mousePosition);
        }

        /// <summary>
        /// Выделить своих, кто стоит в прямоугольнике экрана между двумя
        /// углами, — Греховода тоже. Рамка мыши зовёт это на отпускании;
        /// прогон демо — чтобы проверить рамку без мыши.
        /// </summary>
        public void SelectInRect(Vector2 a, Vector2 b)
        {
            Vector2 min = Vector2.Min(a, b);
            Vector2 max = Vector2.Max(a, b);
            Rect selectionRect = new Rect(min, max - min);

            // Убитых вычёркиваем на месте: воин мог погибнуть между
            // двумя рамками, а список у менеджера живёт дольше сцены.
            _allUnits.RemoveAll(u => u == null);

            // Пустой список — событие, а не ноль. Ровно из-за него рамка
            // не выделяла ничего и никогда: воины на учёт не вставали,
            // а перебор пустоты выглядел как «рамка кривая», а не как
            // «рамки нет». Жалуемся один раз за запуск: в каждом кадре
            // это была бы стена в консоли.
            if (_allUnits.Count == 0 && !_complainedEmpty)
            {
                _complainedEmpty = true;
                Debug.LogWarning("[ВЫДЕЛЕНИЕ] Рамка обвела пустоту: на учёте "
                               + "нет ни одного воина. Значит SelectionComponent "
                               + "не зарегистрировался — смотреть его Start.");
            }

            foreach (var unit in _allUnits)
            {
                if (unit == null) continue;

                // Рамка собирает отряд, а не толпу: охотник, попавший
                // в неё посреди свалки, получил бы следующий приказ
                // в собственное голосование.
                var warrior = unit.GetComponentInParent<Warrior>();
                if (!Ours(warrior)) continue;

                Vector3 screenPos = Cam().WorldToScreenPoint(unit.transform.position);
                if (screenPos.z < 0f || !selectionRect.Contains(screenPos)) continue;

                // Греховод попадает в рамку вместе с отрядом. До 26 сентября
                // его оттуда вынимали — боялись, что «иди» уведёт самого
                // игрока. Автор, пройдя демо: «При выделении войск рамкой
                // Греховод не выделяется» — он ведёт отряд и идёт с ним.
                // От первого лица его ноги слушают клавиши, а не мышь
                // (HeroWalksHimself).
                SelectUnit(unit);
            }
        }

        /// <summary>
        /// От первого лица Греховода ведут клавиши (<see cref="PlayerWalk"/>):
        /// приказ мышью тогда ведёт отряд, а его самого — нет, иначе ноги
        /// слушали бы двоих разом.
        /// </summary>
        private bool HeroWalksHimself()
        {
            var cam = Cam();
            var view = cam != null ? cam.GetComponent<RTS_Camera>() : null;
            return view != null && view.FirstPersonNow;
        }

        /// <summary>
        /// Слушает ли воин приказы игрока: живой и свой. Выделить можно
        /// и чужого — посмотреть его строку в панели, — но приказ
        /// охотнику ушёл бы в его голосование как ObeyCommand.
        /// </summary>
        private static bool Ours(Warrior warrior)
            => warrior != null && !warrior.IsDead
               && (warrior.Team == Team.Player || (Lords.Active && warrior.Team == Team.Neutral))
               // Чужой Греховод (ИИ) — не ничей воин: приказывать ему нельзя (автор, 28.10: выделил его и отдал приказ).
               && RivalLord.LordOf(warrior) == null;
        // «Перетягивание» (54-TUG.md): ничьему тоже приказывают — слушается он по верности к Греховоду.

        /// <summary>
        /// Снять выделение с одного. Зовёт туман войны: враг, ушедший
        /// из зрения, не может оставаться выбранным — круг и строка панели
        /// выдали бы, где он.
        /// </summary>
        public void Drop(SelectionComponent unit)
        {
            if (unit == null || !_selectedUnits.Remove(unit)) return;

            unit.Deselect();
            OnSelectionChanged?.Invoke(_selectedUnits);
        }

        private void SelectUnit(SelectionComponent unit)
        {
            // Уже выделенного не добавляем второй раз. С Shift это
            // случается легко — обвести рамкой того, по кому уже щёлкнул, —
            // и стоило бы дорого: приказ рассылается перебором списка,
            // то есть двойник получил бы его дважды, а счёт выделенных
            // показал бы больше, чем на поле.
            if (_selectedUnits.Contains(unit)) return;

            unit.Select();
            _selectedUnits.Add(unit);
            OnSelectionChanged?.Invoke(_selectedUnits);
        }

        private void DeselectAll()
        {
            foreach (var unit in _selectedUnits)
            {
                if (unit != null)
                    unit.Deselect();
            }
            _selectedUnits.Clear();
            OnSelectionChanged?.Invoke(_selectedUnits);
        }

        public List<SelectionComponent> GetSelectedUnits()
        {
            _selectedUnits.RemoveAll(u => u == null);
            return _selectedUnits;
        }

        private void HandleCommandInput()
        {
            if (Input.GetMouseButtonDown(1) && _selectedUnits.Count > 0)
            {
                // ПКМ по панели приказов — не приказ в землю за ней.
                if (OverPanels(Input.mousePosition)) return;

                Ray ray = Cam().ScreenPointToRay(Input.mousePosition);
                if (Physics.Raycast(ray, out RaycastHit hit, 100f))
                {
                    // Shift + ПКМ по земле — «отходи», а не «иди туда».
                    bool isFallBack = Input.GetKey(KeyCode.LeftShift)
                                   || Input.GetKey(KeyCode.RightShift);
                    OrderAt(hit, isFallBack);
                }
            }
        }

        /// <summary>
        /// Приказ всем выделенным туда, куда попал луч: по живому чужому —
        /// бить, по земле — идти или отходить. Зовут ПКМ и прицел панели.
        /// </summary>
        private void OrderAt(RaycastHit hit, bool isFallBack)
        {
            if (!DreamTutorialDirector.PermitDestination(hit.point)) return;
                {
                    // Приказ записывается на воина и уходит в голосование.
                    // Раньше он шёл прямо в NavMeshAgent, минуя AOS, и
                    // исполнялся всегда — то есть подчинения как решения
                    // не существовало, а модуль Верности был мёртвым кодом.
                    //
                    // «Бить» — только по живому чужому. Прежняя проверка
                    // «кто угодно, кроме выделенных» делала целью и своих:
                    // пока луч проходил воинов насквозь, это было не видно,
                    // а с телами для луча ПКМ рядом с товарищем стал бы
                    // приказом его зарубить.
                    var enemyUnit = hit.collider.GetComponentInParent<SelectionComponent>();
                    var foe = enemyUnit != null ? enemyUnit.GetComponentInParent<Warrior>() : null;
                    bool isAttackOrder = foe != null && !foe.IsDead && foe.Team != Team.Player;

                    // Греховод указал — его верные бьют и без приказа (Hostility, «кого бить»).
                    if (isAttackOrder && Lords.Active) Hostility.Mark(Lords.Player, foe);

                    // Экспедиция («Перетягивание»): ПКМ у знака события — отряд идёт туда; на месте решит лидер.
                    var expedition = !isAttackOrder && Lords.Active ? MapEvent.Near(hit.point, MapEvent.Reach) : null;
                    if (expedition != null)
                    {
                        var squad = new List<Warrior>();
                        foreach (var unit in _selectedUnits)
                        {
                            var w = unit != null ? unit.GetComponent<Warrior>() : null;
                            if (!Ours(w) || w is SinbinderPlayer || !Hear(w, out float hush)) continue;
                            w.IssueCommand(CommandKind.Move, expedition.transform.position, null, hush);
                            squad.Add(w);
                        }
                        TellUnheard();
                        if (squad.Count > 0) { expedition.Send(Lords.Player, squad); OnPlayerOrder?.Invoke(CommandKind.Move, squad.Count); }
                        return;
                    }

                    // Чужой трон или дверь («Перетягивание»): ПКМ — осада, те же голосование и голос.
                    var candidate = !isAttackOrder && Lords.Active ? hit.collider.GetComponentInParent<Sturdy>() : null;
                    var wall = candidate;
                    if (wall != null && !wall.Mine && !wall.Broken)
                    {
                        int laid = 0;
                        foreach (var unit in _selectedUnits)
                        {
                            var w = unit != null ? unit.GetComponent<Warrior>() : null;
                            if (!Ours(w) || w is SinbinderPlayer || !Hear(w, out float hush)) continue;
                            w.IssueCommand(CommandKind.Attack, wall.transform.position, wall.gameObject, hush);
                            laid++;
                        }
                        TellUnheard();
                        if (laid > 0) OnPlayerOrder?.Invoke(CommandKind.Attack, laid);
                        return;
                    }

                    // «Отходи», а не «иди туда»: разница не в ногах. Отход
                    // звучит для характера иначе, и исполнить его воин может
                    // по-своему — побежав.
                    int given = 0;

                    foreach (var unit in _selectedUnits)
                    {
                        if (unit == null) continue;
                        var warrior = unit.GetComponent<Warrior>();
                        if (!Ours(warrior)) continue;

                        // Греховод не голосует — значит и приказ ему отдавать
                        // некуда: IssueCommand кладёт приказ в бюллетень,
                        // а бюллетень читает AOSWarriorWrapper, которого
                        // у героя нет намеренно. Приказ уходил в пустоту:
                        // выделить его было можно, сдвинуть — нет.
                        //
                        // Он и не должен голосовать: это игрок. Значит ноги
                        // слушают прямо, без спора.
                        if (warrior is SinbinderPlayer)
                        {
                            var legs = warrior.GetComponent<UnitMover>();
                            if (legs != null && !HeroWalksHimself())
                            {
                                if (isAttackOrder) legs.CommandAttack(enemyUnit.gameObject);
                                else legs.CommandMove(hit.point);
                                given++;
                            }
                            continue;
                        }

                        if (!Hear(warrior, out float muffle)) continue;

                        if (isAttackOrder)
                            warrior.IssueCommand(CommandKind.Attack, enemyUnit.transform.position,
                                                 enemyUnit.gameObject, muffle);
                        else
                            warrior.IssueCommand(isFallBack ? CommandKind.FallBack : CommandKind.Move,
                                                 hit.point, null, muffle);

                        given++;
                    }

                    TellUnheard();

                    if (given > 0)
                    {
                        var kind = isAttackOrder ? CommandKind.Attack
                                 : isFallBack ? CommandKind.FallBack
                                 : CommandKind.Move;

                        OnPlayerOrder?.Invoke(kind, given);
                    }
                }
        }
    }
}