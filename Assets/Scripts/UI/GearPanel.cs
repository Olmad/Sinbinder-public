// Assets/Scripts/UI/GearPanel.cs
// Перевод: текст через Loc
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Sinbinder.Gameplay;
using Sinbinder.Inventory;

using Sinbinder.Core;
namespace Sinbinder.UI
{
    /// <summary>
    /// Снаряжение воина и мешок Греховода (docs/34-GEAR.md). Слева — пять
    /// мест воина (оружие, щит или второе оружие, шлем, броня, пояс),
    /// справа — мешок, который Греховод несёт сам. Вещь переносится
    /// щелчком, а воин отвечает как душа (<see cref="SquadGear"/>):
    /// может не взять и может не отдать.
    ///
    /// <b>Передают из рук в руки</b> (решение автора, 24 сентября): обмен —
    /// только в разговоре вблизи (F от первого лица). Клавиша I сверху —
    /// посмотреть издали, щелчки там не работают. Как с голосом
    /// (docs/31-VOICE.md): хочешь дать — подойди.
    ///
    /// <b>Сундук лагеря</b> — тот же экран, только слева сундук, а не воин
    /// (§9.4, выключатель «склад»): Греховод берёт, сколько унесёт, и что
    /// осталось в сундуке — осталось в лагере.
    ///
    /// У каждой вещи сразу написано, возьмёт ли её воин или отдаст ли. Это
    /// не подсказка ради удобства, а то, ради чего экран есть: игрок учит
    /// отряд, глядя, кто чему рад. «Искушай», а не «экипируй».
    ///
    /// Чисел нет: вместо «удар +2» — «бьёт тяжелее», золото — «кошель».
    /// Пока экран открыт, мир на паузе.
    ///
    /// Ставит себя сам и живёт между сценами.
    /// </summary>
    public class GearPanel : MonoBehaviour
    {
        [SerializeField] private KeyCode _key = KeyCode.I;

        [Tooltip("От первого лица: смотреть на воина и нажать — разговор, и в нём "
               + "тот же обмен. Та же клавиша, что «взаимодействовать».")]
        [SerializeField] private KeyCode _talkKey = KeyCode.F;

        [Tooltip("С какого расстояния можно заговорить, в метрах.")]
        [SerializeField] private float _talkReach = 3.5f;

        private static GearPanel _instance;

        /// <summary>Открыт ли экран. Другие клавиши на это время не слушают.</summary>
        public static bool Open => _instance != null && _instance._open;

        /// <summary>Открыт разговором вблизи — там, где вещи передают. Спрашивает урок обмена.</summary>
        public static bool Talking => Open && _instance._near && _instance._warrior != null;

        /// <summary>
        /// Дальность разговора. Спрашивает кнопка «Говорить» на полосе
        /// выбранного: горит она ровно тогда, когда F заговорит.
        /// </summary>
        public static float TalkReach => _instance != null ? _instance._talkReach : 3.5f;

        private bool _open;

        /// <summary>Открыт вблизи, в разговоре: можно передавать. Иначе только смотреть.</summary>
        private bool _near;

        /// <summary>
        /// Меню разговора (решение автора, 30 сентября: «как в Skyrim или
        /// Fallout 4»): узнать отношение, отдать долг, снаряжение. Третий
        /// пункт открывает прежний экран обмена.
        /// </summary>
        private bool _menu;
        private bool _choiceHistory;
        private bool _relations;
        private int _relationPage;
        private Button _relationToggle, _relationPrev, _relationNext;
        private Text _relationToggleText;
        private Button _historyToggle;
        private Text _historyToggleText;
        private Warrior _warrior;

        /// <summary>Открыт у сундука: слева сундук, а не воин.</summary>
        private TrophyChest _chest;

        /// <summary>Открыт без воина: мешок Греховода сам по себе, только смотреть.</summary>
        private bool _bagOnly;

        // Подсказка у предмета: «F — поговорить», «F — сундук». Без неё
        // о разговоре и о сундуке-складе игрок не узнает никогда.
        private Text _prompt;
        private float _nextLook;

        // Отметка своей паузы (GamePauseController.Stamp). Закрываясь, экран
        // снимает паузу, только если поверх никто не взял свою — церемония
        // титула, разговор: снять чужую значило бы пустить бой под ней.
        private int _stamp;
        private string _answer = "";

        private GameObject _root;
        private Text _title;
        private Text _gold;
        private Text _reply;
        private Text _bagTitle;
        private Text _leftTitle;
        private Text _hint;
        private RectTransform _hands;
        private RectTransform _store;
        private Font _font;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Rearm() => _instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (_instance != null) return;

            var go = new GameObject("Снаряжение");
            _instance = go.AddComponent<GearPanel>();
            DontDestroyOnLoad(go);
        }

        void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        // Консоль выключает экран на время ввода (InputHush) — подсказка
        // не должна висеть над ней старой.
        void OnDisable()
        {
            if (_prompt != null) _prompt.text = "";
        }

        /// <summary>Закрыть экран, если открыт. Автопрогону: клавиш у него нет.</summary>
        public static void Dismiss()
        {
            if (_instance != null && _instance._open) _instance.Close();
        }

        /// <summary>
        /// Разговор с этим воином вблизи — то же, что F от первого лица.
        /// Автопрогону: ни клавиш, ни взгляда у него нет.
        /// </summary>
        public static void TalkTo(Warrior w)
        {
            if (_instance == null || _instance._open || w == null || PlayerInventory.Instance == null) return;
            _instance.OpenMenu(w);
        }

        /// <summary>
        /// Пункт меню разговора — то же, что цифра или щелчок. Автопрогону:
        /// 1 — отношение, 2 — отдать долг, 3 — снаряжение, 4 — воспоминание. Ложь — меню не открыто.
        /// </summary>
        public static bool Say(int option)
        {
            if (_instance == null || !_instance._open || !_instance._menu) return false;
            _instance.Choose(option);
            return true;
        }

        /// <summary>Перерисовать открытый экран — после обмена мимо щелчка (автопрогон).</summary>
        public static void Refresh()
        {
            if (_instance != null && _instance._open) _instance.Redraw();
        }

        /// <summary>Кнопка «Вещи» на панели приказов: то же, что клавиша I.</summary>
        public static void Toggle()
        {
            if (_instance == null) return;
            if (_instance._open) _instance.Close();
            else _instance.TryOpen();
        }

        // The camera updates in Update; evaluate the actual final reticle in LateUpdate.
        void LateUpdate()
        {
            if (!_open)
            {
                if (Sinbinder.Core.Controls.Down(Sinbinder.Core.Act.Inventory))
                {
                    TryOpen();
                    if (_prompt != null) _prompt.text = "";
                    return;
                }
                ResolveInteraction();
                return;
            }
            if (_prompt != null) _prompt.text = "";

            if ((_choiceHistory || _relations) && (_warrior == null || _warrior.Team != Team.Player || FogOfWar.Hides(_warrior)))
            { Close(); return; }
            // Воин мог пасть или исчезнуть, пока экран был открыт.
            if (_chest == null && !_bagOnly && (_warrior == null || _warrior.IsDead)) { Close(); return; }

            if (_menu)
            {
                // Долга нет — пункта о нём нет, и номера на экране идут подряд:
                // клавиша «2» — снаряжение. Пересчёт — здесь, у клавиш: строка
                // по щелчку зовёт свой пункт сама, номер ей не нужен.
                bool owes = _warrior != null && (SalaryPanelUI.Owes(_warrior) || _warrior.UnpaidMissions > 0);
                if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) Choose(1);
                else if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) Choose(owes ? 2 : 3);
                else if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3))
                {
                    if (owes) Choose(3);
                    else if (!Dialogue.CampLines.Mute(_warrior)) Choose(4);
                }
                else if (owes && !Dialogue.CampLines.Mute(_warrior) &&
                    (Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.Keypad4))) Choose(4);
            }

            if (Sinbinder.Core.Controls.Down(Sinbinder.Core.Act.Inventory) || Sinbinder.Core.Controls.Down(Sinbinder.Core.Act.Interact) || Input.GetKeyDown(KeyCode.Escape))
                Close();
        }

        // ──────────────────────────────────
        // Открыть и закрыть
        // ──────────────────────────────────

        private void TryOpen()
        {
            // Мир уже стоит — руки у другой панели (совет, плата, меню).
            var pause = Core.GamePauseController.Instance;
            if (pause != null && pause.IsPaused) return;

            if (PlayerInventory.Instance == null)
            {
                Say(Loc.T("Мешка Греховода в этой сцене нет."));
                return;
            }

            // Воин не выделен (или выделен один Греховод) — свой мешок.
            var w = Chosen();
            if (w == null) { OpenBag(); return; }

            OpenFor(w, "", near: false);
        }

        /// <summary>
        /// Разговор вблизи: Греховод смотрит на воина рядом (сверху — наводит мышь) и жмёт F.
        /// Воин отвечает на «как ты?» по своей душе (<see cref="Dialogue.TalkLines"/>),
        /// а ниже — тот же обмен вещами. Вдали — только обмен (I): туда приходят
        /// за вещами, а сюда — ногами, и за это здесь больше слов.
        /// </summary>
         /// <summary>Разговор вблизи: воин здоровается, игрок выбирает, что сказать.</summary>
        private void OpenMenu(Warrior w)
        {
            // Первый разговор — его фраза-примета вместо приветствия (Gameplay/Signature, 26.10).
            string hello = Signature.FirstLine(w) ?? Dialogue.TalkLines.Greet(w);
            OpenFor(w, Loc.F("{0}: «{1}»", Loc.Name(w.DisplayName), hello), near: true);
            _menu = true;

            // Наезд на лицо — разговор как в Skyrim и Fallout (TalkView).
            var cam = Dialogue.DialogueCameraController.Instance;
            if (cam != null && !cam.InDialogue)
            {
                cam.SaveCameraPosition();
                cam.StartCoroutine(cam.FocusConversation(w.transform,
                    SinbinderPlayer.Exists ? SinbinderPlayer.Instance.transform : null, menu: true));
                _framed = true;
            }
            Redraw();
        }

        /// <summary>Камера наехала на собеседника — вернуть при закрытии.</summary>
        private bool _framed;

        /// <summary>Пункт меню разговора.</summary>
        private void Choose(int option)
        {
            if (!_menu || _warrior == null) return;
            string name = Loc.Name(_warrior.DisplayName);


            switch (option)
            {
                case 1:
                    _answer = Loc.F("{0}: «{1}»", name, Dialogue.TalkLines.Attitude(_warrior));
                    break;

                case 2:
                    bool sortie = SalaryPanelUI.Owes(_warrior);
                    if (!sortie && _warrior.UnpaidMissions <= 0) return;
                    int owed = _warrior.UnpaidMissions;
                    if (SquadGear.PayDebt(_warrior, PlayerInventory.Instance, out string word))
                    {
                        _answer = Loc.F("{0}: «{1}»", name, Dialogue.TalkLines.Paid(_warrior, owed));
                        FindFirstObjectByType<BattleLogUI>()?.Write(sortie
                            ? Loc.F("Плата за вылазку — из рук в руки: {0}.", name)
                            : Loc.F("Долг отдан из рук в руки: {0}.", name));
                    }
                    else _answer = Loc.F("{0} — {1}.", sortie ? Loc.T("Заплатить") : Loc.T("Отдать долг"), word);
                    break;

                case 3:
                    _menu = false;
                    _answer = "";
                    break;

                case 4:
                    if (Dialogue.CampLines.Mute(_warrior)) return;
                    _answer = Loc.F("{0}: «{1}»", name, Dialogue.TalkLines.SocialMemory(_warrior));
                    break;

                default:
                    return;
            }

            Redraw();
        }

        /// <summary>
        /// Свой воин вблизи, с которым говорить: от первого лица — на кого Греховод смотрит,
        /// сверху — на кого наведена мышь (автор, 26.10: «хочется, чтобы взаимодействовать
        /// Греховод с предметами мог в тактическом режиме вблизи»). Нет — null.
        /// </summary>
        private bool InteractionAllowed()
        {
            var pause = GamePauseController.Instance;
            var dialogue = Sinbinder.Dialogue.DialogueCameraController.Instance;
            var cam = Camera.main;
            var view = cam != null ? cam.GetComponent<RTS_Camera>() : null;
            return SinbinderPlayer.Exists && !SinbinderPlayer.Instance.IsDead &&
                   (view == null || view.WorldInteractionReady) &&
                   (pause == null || !pause.IsPaused) && !Modal.Any &&
                   !Dev.CheatConsole.Open && !Sinbinder.Dev.PhotoMode.Active &&
                   !DreamTutorialDirector.InputLocked && !OpeningReveal.Busy &&
                   !CardTable.OwnsEscape && (dialogue == null || !dialogue.InDialogue) &&
                   (Letterbox.Instance == null || !Letterbox.Instance.Covering);
        }

        // One resolution for prompt and execution. Refresh on the actual key press
        // even between scheduled UI refreshes; never execute a stale target.
        private void ResolveInteraction()
        {
            if (_prompt == null) BuildPrompt();
            if (!InteractionAllowed()) { _prompt.text = ""; _nextLook = 0f; return; }
            bool pressed = Controls.Down(Act.Interact);
            if (!pressed && Time.unscaledTime < _nextLook) return;
            _nextLook = Time.unscaledTime + 0.1f;
            Rise();
            bool found = Best(out var target);
            _prompt.text = found ? Controls.Relabel(target.Prompt) : "";
            if (pressed && found) target.Act();
        }

        /// <summary>Что сделает F: насколько взгляд промахнулся мимо вещи, подпись и само дело.</summary>
        private readonly struct Target
        {
            public readonly float Miss;
            public readonly string Prompt;
            public readonly System.Action Act;

            public Target(float miss, string prompt, System.Action act) { Miss = miss; Prompt = prompt; Act = act; }
        }

        private static readonly List<Target> Targets = new();

        private static void Offer(float miss, string prompt, System.Action act)
        {
            if (miss < Gaze.Away) Targets.Add(new Target(miss, prompt, act));
        }

        /// <summary>
        /// Кому F — тому, на что смотрит Греховод (автор, 27.10: «по-прежнему РАДИУС взаимодействия,
        /// а не взгляд»; п. 2 отзыва 26.10). Радиус каждой вещи — только предел руки: из всего, до чего
        /// она достаёт, F получает ближайшее к взгляду (<see cref="Gaze"/>) — глазами середина кадра,
        /// сверху мышь. Ни на что не смотрит, а в руках пластинка — положить её на землю (автор, 27.10:
        /// «нельзя убрать пластинку из рук»).
        /// </summary>
        private bool Best(out Target best)
        {
            Targets.Clear();
            Gaze.BeginSelection();

            // All world targets, including conversation, compete with the same
            // score. Special UI entry points must not consume F independently.
            DreamRoad.OfferInteractions(Offer);
            DreamTutorialDirector.OfferInteractions(Offer);
            Sinbinder.Crypt.CryptInteractable.OfferInteractions(Offer);
            RatBanner.OfferInteractions(Offer);
            CardTable.OfferInteractions(Offer);
            CommanderCouncilUI.OfferInteractions(Offer);
            if (PlayerInventory.Instance != null)
                foreach (var warrior in FindObjectsByType<Warrior>(FindObjectsSortMode.None))
                {
                    if (warrior == null || warrior is SinbinderPlayer || warrior.IsDead ||
                        warrior.Team != Team.Player ||
                        CampFocus.GroundDistance(SinbinderPlayer.Where, warrior.transform.position) > _talkReach) continue;
                    var w = warrior;
                    Offer(Gaze.Miss(w.transform), Loc.F("F — поговорить: {0}", Loc.Name(w.DisplayName)),
                        () => OpenMenu(w));
                }

            var shut = TrophyChest.Unopened();
            if (shut != null) Offer(Gaze.Miss(shut.transform), Loc.T("F — открыть сундук Марги"), shut.Open);
            var chest = TrophyChest.Reachable();
            if (chest != null) Offer(Gaze.Miss(chest.transform), Loc.T("F — сундук Марги"), () => OpenChest(chest));
            foreach (var sack in FallenBag.InReach())
                Offer(Gaze.Miss(sack.transform), sack.Prompt, sack.Take);
            // Expedition gate/objective must compete fairly with nearby
            // bags and conversations; a single F press selects one action.
            PersonalExpedition.OfferInteractions(Offer);
            // Map-authored object interactions participate in the existing F priority.
            MapLogicRunner.OfferInteractions(Offer);
            var pot = Cauldron.Nearest();
            if (pot != null) Offer(Gaze.Miss(pot.transform), pot.Prompt, pot.Taste);
            var well = CampWell.Nearest();
            if (well != null) Offer(Gaze.Miss(well.transform), well.Prompt, well.Wash);
            var fire = CampfireStoke.Nearest();
            if (fire != null) Offer(Gaze.Miss(fire.FireVisual, fire.Centre, 0.9f), fire.Prompt, fire.Feed);
            var pile = CampfireStoke.PileInReach();
            if (pile != null) Offer(Gaze.Miss(pile.PileVisual), pile.PilePrompt, pile.TakeLog);
            foreach (var weapon in WeaponPickup.InReach()) Offer(Gaze.Miss(weapon.transform), weapon.Prompt, weapon.Take);
            foreach (var disc in HiddenRecord.InReach()) Offer(Gaze.Miss(disc.transform), disc.Prompt, disc.Take);
            foreach (var gramophone in Gramophone.InReach())
                Offer(Gaze.Miss(gramophone.transform), gramophone.Prompt, gramophone.Use);
            foreach (var shelf in RecordShelf.InReach()) shelf.Offer(Offer);
            foreach (var seat in LogSeat.InReach()) Offer(Gaze.Miss(seat.transform), seat.Prompt, seat.Sit);
            // Убранство избы (IzbaThing): печь, стол, крынки, сундук, банка…
            foreach (var t in IzbaThing.InReach()) { var thing = t; Offer(Gaze.Miss(thing.transform), thing.Prompt, thing.Use); }
            foreach (var door in CryptDoor.InReach()) Offer(Gaze.Miss(door.Leaf), door.Prompt, door.Toggle);
            // «Перетягивание»: место постройки перед своим склепом — заложить (BuildSite).
            foreach (var s in BuildSite.InReach()) { var site = s; Offer(Gaze.Miss(site.transform), site.Prompt, site.Lay); }
            // «Перетягивание»: тело павшего — взвалить на плечи и нести к алтарю (Remains).
            foreach (var b in Remains.Bodies()) { var body = b; Offer(Gaze.Miss(body.transform.position + Vector3.up * 0.3f, 0.7f), Remains.TakePrompt(body), () => Remains.Take(body)); }
            // «Перетягивание»: кошель павшего Греховода — поднять (LordPurse).
            foreach (var p in LordPurse.InReach()) { var bag = p; Offer(Gaze.Miss(bag.transform), bag.Prompt, () => bag.Take(Lords.Player)); }
            // «Перетягивание»: монета ничьему, на которого смотришь (Favor).
            foreach (var taker in Favor.Takers()) { var w = taker; Offer(Gaze.Miss(w.transform), Favor.GiftPrompt(w), () => Favor.Give(w)); }
            foreach (var thing in Inspectable.InReach())
                Offer(Mathf.Min(Gaze.Miss(thing.transform), Gaze.Miss(thing.transform, thing.Focus, 0.35f)), thing.Prompt, thing.Inspect);
            // Крысиное семейство (v306): общий F, кто ближе к взгляду — тот и ответит.
            foreach (var rat in RatFamilyActor.InReach())
                Offer(Gaze.Miss(rat.transform), rat.Prompt, rat.Interact);

            best = default;
            if (Targets.Count == 0)
            {
                // Сидя на бревне — до огня рука достаёт (полено), а ни на что не смотрит — встать.
                if (LogSeat.Sitting && !LogSeat.JustSat) { best = new Target(0f, Loc.T("F — встать"), LogSeat.Rise); return true; }
                if (RecordHands.Empty || !SinbinderPlayer.Exists) return false;
                best = new Target(0f, Loc.T("F — положить пластинку на землю"), RecordHands.PutDown);
                return true;
            }
            best = Targets[0];
            foreach (var t in Targets) if (t.Miss < best.Miss) best = t;
            return true;
        }

        /// <summary>Нижний край строки F, когда над панелью выделенного пусто.</summary>
        private const float PromptFloor = 250f;

        /// <summary>Имя стопки над панелью выделенного. Его же ставит сборщик сцен.</summary>
        private const string StackName = "Над выделенным";

        private RectTransform _stack;

        /// <summary>
        /// Встать над стопкой. Строка F живёт на своём холсте, а под ней, над
        /// панелью выделенного, — стопка: подпись предмета и уроки. Стояла
        /// строка на одной высоте с нижней строкой стопки, и «F — сундук
        /// Марги» ложилась на подсказку ходьбы. Теперь встаёт над тем, что
        /// в стопке сейчас видно; стопка пуста — на прежнее место.
        ///
        /// Стопку ищем по имени, как PlateSight свою строку: компонент
        /// переживает смену сцен, а стопка умирает вместе со сценой.
        /// </summary>
        private void Rise()
        {
            if (_stack == null)
                foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                {
                    var found = canvas.transform.Find(StackName);
                    if (found == null) continue;
                    _stack = (RectTransform)found;
                    break;
                }

            float y = PromptFloor;
            if (_stack != null && _stack.gameObject.activeInHierarchy)
            {
                float tall = _stack.rect.height;
                if (tall > 0f) y = _stack.anchoredPosition.y + tall + 8f;
            }

            _promptPlate.anchoredPosition = new Vector2(0f, y);
        }

        /// <summary>Мешок Греховода сам по себе: что несёт он и как отдать это воину.</summary>
        private void OpenBag()
        {
            if (_root == null) Build();

            _warrior = null;
            _chest = null;
            _bagOnly = true;
            _near = false;
            _answer = "";
            _open = true;
            _root.SetActive(true);
            Hold();
            Redraw();
        }

        /// <summary>
        /// F у открытого сундука — снова к нему (§9.4). В любом виде, сверху
        /// и от первого лица: сундук не собеседник, к нему только подходят.
        /// </summary>
         /// <summary>Открыть сундук лагеря: слева он, справа мешок Греховода.</summary>
        public static void OpenChest(TrophyChest chest)
        {
            if (_instance == null || chest == null || PlayerInventory.Instance == null) return;
            if (_instance._open) return;

            var panel = _instance;
            if (panel._root == null) panel.Build();

            panel._chest = chest;
            panel._bagOnly = false;
            panel._warrior = null;
            panel._near = true;
            panel._answer = "";
            panel._open = true;
            panel._root.SetActive(true);
            panel.Hold();
            panel.Redraw();
        }

        private void OpenFor(Warrior w, string first, bool near)
        {
            if (_root == null) Build();

            _warrior = w;
            _choiceHistory = false;
            _relations = false;
            _relationPage = 0;
            _chest = null;
            _bagOnly = false;
            _near = near;
            _menu = false;
            _answer = first;
            _open = true;
            _root.SetActive(true);
            Hold();
            Redraw();
        }

        private void Close()
        {
            _open = false;
            _choiceHistory = false;
            _relations = false;
            _relationPage = 0;
            _menu = false;
            _chest = null;
            _bagOnly = false;
            if (_root != null) _root.SetActive(false);

            TalkView.Hide();
            if (_framed)
            {
                _framed = false;
                var cam = Dialogue.DialogueCameraController.Instance;
                if (cam != null) cam.StartCoroutine(cam.RestoreCamera());
            }

            var pause = Core.GamePauseController.Instance;
            if (pause != null && pause.Stamp == _stamp) pause.Resume();
        }

        /// <summary>Поставить свою паузу и запомнить её отметку.</summary>
        private void Hold()
        {
            var pause = Core.GamePauseController.Instance;
            if (pause == null) return;
            pause.Pause();
            _stamp = pause.Stamp;
        }

        /// <summary>Первый выделенный свой живой воин — не Греховод: у того свои руки.</summary>
        private static Warrior Chosen()
        {
            var manager = SelectionManager.Instance;
            if (manager == null) return null;

            foreach (var unit in manager.GetSelectedUnits())
            {
                if (unit == null) continue;
                var w = unit.GetComponentInParent<Warrior>();
                if (w != null && !(w is SinbinderPlayer) && !w.IsDead && w.Team == Team.Player)
                    return w;
            }
            return null;
        }

        // ──────────────────────────────────
        // Содержимое
        // ──────────────────────────────────

        private void Redraw()
        {
            // Меню разговора — свой вид (TalkView), без коробки; остальное — коробка.
            if (_root != null) _root.SetActive(!(_menu && _warrior != null));
            if (!(_menu && _warrior != null)) TalkView.Hide();

            bool canHistory = !_menu && _chest == null && !_bagOnly && _warrior != null &&
                _warrior.Team == Team.Player && !FogOfWar.Hides(_warrior);
            if (_historyToggle != null)
            {
                _historyToggle.gameObject.SetActive(canHistory);
                _historyToggleText.text = _choiceHistory ? Loc.T("Снаряжение") : Loc.T("История решений");
            }
            if (_relationToggle != null)
            {
                _relationToggle.gameObject.SetActive(canHistory);
                _relationToggleText.text = _relations ? Loc.T("Снаряжение") : Loc.T("Отношения");
                _relationPrev.gameObject.SetActive(false);
                _relationNext.gameObject.SetActive(false);
            }
            var titleRect = _title.rectTransform;
            titleRect.offsetMax = new Vector2(canHistory ? -430f : -28f, titleRect.offsetMax.y);
            if (!canHistory) { _choiceHistory = false; _relations = false; }
            if (_relations) { RedrawRelations(); return; }
            if (_choiceHistory) { RedrawChoices(); return; }
            if (_chest != null) { RedrawChest(); return; }
            if (_bagOnly) { RedrawBag(); return; }
            if (_menu) { RedrawMenu(); return; }

            var store = PlayerInventory.Instance;
            string name = Loc.Name(_warrior.DisplayName);

            _title.text = Loc.F("Снаряжение: {0}", name);
            _leftTitle.text = Loc.T("На воине");
            Clear(_hands);
            Clear(_store);

            foreach (var slot in SquadGear.Slots)
            {
                var item = _warrior.Worn(slot);
                string place = SquadGear.SlotWord(slot);
                if (item == null) { Row(_hands, Loc.F("{0}: — Пусто —", place), "", null); continue; }

                bool gives = SquadGear.WillGive(_warrior, item, out string word);
                Row(_hands, $"{place}: {Loc.Name(item.Name)}", Line(item, gives ? Loc.T("отдаст") : Loc.F("не отдаст: {0}", word)),
                    _near ? () => TakeBack(item) : (System.Action)null);
            }

            // Личный карман (docs/34-GEAR.md §9.3): своё золото воина.
            // Строка — только когда в нём что-то есть.
            if (_warrior.PocketGold > 0)
            {
                bool gives = SquadGear.WillGivePocket(_warrior, out string word);
                Row(_hands, Loc.F("Карман: {0}", SquadGear.GoldWord(_warrior.PocketGold)),
                    Core.Grammar.For(_warrior.Gender, gives ? Loc.T("своё золото · отдаст, если попросить")
                                                            : Loc.F("своё золото · не отдаст: {0}", word)),
                    _near ? AskPocket : (System.Action)null);
            }

            if (store != null)
            {
                var bag = Bag(store);
                float height = RowHeight(_store, bag.Count);
                int shown = 0;
                foreach (var item in bag)
                {
                    bool takes = SquadGear.WillTake(_warrior, item, out string word);
                    string than = SquadGear.Compare(_warrior, item);
                    if (!string.IsNullOrEmpty(than)) word = $"{than} · {word}";
                    Row(_store, Loc.Name(item.Name), Line(item, takes ? word : Loc.F("не возьмёт: {0}", word)),
                        _near ? () => HandOver(item) : (System.Action)null, height);
                    shown++;
                }

                if (shown == 0) Row(_store, Loc.T("— Пусто —"), "", null);
                _gold.text = Loc.F("Кошель Греховода: {0}", Grammar.Coins(store.Gold));
            }

            _bagTitle.text = _near ? Loc.T("Мешок Греховода — щелчок: отдать")
                                   : Loc.T("Мешок Греховода");
            _hint.text = _near
                ? Loc.T("Щелчок по вещи на воине — забрать в мешок. Занятое место — замена. I, F или Esc — закрыть.")
                : Loc.T("Издали только смотрят. Отдать и забрать — подойдя: F от первого лица. I или Esc — закрыть.");

            _reply.text = _answer;
        }

        /// <summary>
        /// Сундук и мешок (§9.4). Слева — что лежит в сундуке, справа — мешок;
        /// щелчок перекладывает. Всё, что останется слева, останется в лагере.
        /// </summary>
        private void RedrawChest()
        {
            var store = PlayerInventory.Instance;

            _title.text = Loc.T("Сундук Марги");
            _leftTitle.text = Loc.T("В сундуке — щелчок: взять в мешок");
            _bagTitle.text = Loc.T("Мешок Греховода — щелчок: положить в сундук");
            Clear(_hands);
            Clear(_store);

            var inside = new List<InventoryItem>(_chest.Contents);
            float left = RowHeight(_hands, inside.Count);
            foreach (var item in inside)
            {
                string how = item.Type == ItemType.Gold ? Loc.T("в кошель") : Loc.T("в мешок");
                Row(_hands, Loc.Name(item.Name), Plain(item, how), () => FromChest(item), left);
            }
            if (inside.Count == 0) Row(_hands, Loc.T("— Пусто —"), "", null);

            if (store != null)
            {
                var bag = Bag(store);
                float right = RowHeight(_store, bag.Count);
                foreach (var item in bag)
                    Row(_store, Loc.Name(item.Name), Plain(item, Loc.T("в сундук")), () => ToChest(item), right);
                if (bag.Count == 0) Row(_store, Loc.T("— Пусто —"), "", null);
                _gold.text = Loc.F("Кошель Греховода: {0}", Grammar.Coins(store.Gold));
            }

            _hint.text = Loc.T("Что останется в сундуке, останется в лагере: придётся бежать — достанется охотникам. F или Esc — закрыть.");
            _reply.text = _answer;
        }

        /// <summary>
        /// Меню разговора: слева — что сказать, справа — что Греховод знает
        /// о нём. Долг назван словами; плата — одна, как у алтаря склепа.
        /// </summary>
        private void RedrawRelations()
        {
            _title.text = Loc.F("Отношения: {0}", Loc.Name(_warrior.DisplayName));
            _leftTitle.text = Loc.T("Товарищи");
            _bagTitle.text = Loc.T("Товарищи");
            _gold.text = "";
            _reply.text = Loc.T("Отношение выбранного воина к другим. Не обязательно взаимное.");
            _hint.text = Loc.T("Только сохранившиеся воспоминания о живых видимых товарищах.");
            Clear(_hands);
            Clear(_store);

            var all = CombatManager.Instance?.GetAllWarriors();
            var memory = AOS.MemoryProcessor.Instance;
            if (all == null || memory == null || _warrior.Soul == null ||
                string.IsNullOrEmpty(_warrior.Soul.PersonId) || string.IsNullOrEmpty(_warrior.Id) ||
                !UniqueRelationIdentity(_warrior, all))
            {
                Row(_hands, Loc.T("Нет достоверных сведений об отношениях."), "", null);
                return;
            }
            var records = memory.GetMemories(_warrior);
            var people = new List<Warrior>();
            foreach (var candidate in all)
            {
                if (candidate == null || candidate == _warrior || candidate is SinbinderPlayer ||
                    candidate.IsDead || !candidate.gameObject.activeInHierarchy ||
                    candidate.Team != Team.Player || FogOfWar.Hides(candidate) ||
                    candidate.Soul == null || string.IsNullOrEmpty(candidate.Id) ||
                    string.IsNullOrEmpty(candidate.Soul.PersonId) || !UniqueRelationIdentity(candidate, all)) continue;
                people.Add(candidate);
            }
            if (people.Count == 0)
            {
                Row(_hands, Loc.T("Нет доступных товарищей."), "", null);
                return;
            }
            int pages = (people.Count + 5) / 6;
            _relationPage = Mathf.Clamp(_relationPage, 0, pages - 1);
            _gold.text = Loc.F("Страница {0} из {1}", _relationPage + 1, pages);
            _relationPrev.gameObject.SetActive(pages > 1);
            _relationNext.gameObject.SetActive(pages > 1);
            _relationPrev.interactable = _relationPage > 0;
            _relationNext.interactable = _relationPage + 1 < pages;
            for (int i = _relationPage * 6; i < Mathf.Min(people.Count, (_relationPage + 1) * 6); i++)
            {
                var person = people[i];
                var pair = RelationshipSystem.ReadKnownPair(records, person.Id, person.Soul.PersonId, Time.time);
                string name = Loc.Name(person.DisplayName);
                string attitude = !pair.Score.HasValue ? Loc.T("Отношение не установлено: личность не подтверждена.")
                    : pair.Positive.Count + pair.Negative.Count == 0 ? Loc.T("Нет сохранившихся воспоминаний.")
                    : pair.Score.Value > 0.0001f ? Loc.T("Положительные воспоминания преобладают.")
                    : pair.Score.Value < -0.0001f ? Loc.T("Отрицательные воспоминания преобладают.")
                    : Loc.T("Воспоминания уравновешивают друг друга.");
                string positive = AOS.MemoryRecord.DescribeStrongestSocial(pair.Positive, Time.time, null);
                string negative = AOS.MemoryRecord.DescribeStrongestSocial(pair.Negative, Time.time, null);
                if (string.IsNullOrEmpty(positive) && pair.Positive.Count > 0)
                    positive = Loc.T("Есть положительные воспоминания без подробного описания.");
                if (string.IsNullOrEmpty(negative) && pair.Negative.Count > 0)
                    negative = Loc.T("Есть отрицательные воспоминания без подробного описания.");
                var column = i % 6 < 3 ? _hands : _store;
                var rt = Box("Отношение", column, new Vector2(0f, 1f), new Vector2(1f, 1f),
                    Vector2.zero, new Vector2(0f, 108f), new Color(0.12f, 0.105f, 0.095f, 1f));
                var heading = Label(rt, "Имя", 20, TextAnchor.UpperLeft,
                    Vector2.zero, Vector2.one, new Vector2(12f, 79f), new Vector2(-10f, -5f));
                heading.text = name;
                heading.resizeTextForBestFit = true;
                heading.resizeTextMinSize = 13;
                heading.resizeTextMaxSize = 20;
                var body = Label(rt, "Воспоминания", 16, TextAnchor.UpperLeft,
                    Vector2.zero, Vector2.one, new Vector2(12f, 5f), new Vector2(-10f, -30f));
                body.text = attitude + (string.IsNullOrEmpty(positive) ? "" : "\n" + positive) +
                    (string.IsNullOrEmpty(negative) ? "" : "\n" + negative);
                body.resizeTextForBestFit = true;
                body.resizeTextMinSize = 12;
                body.resizeTextMaxSize = 16;
            }
        }

        // Reject duplicate live body OR person IDs, including enemies and
        // hidden units: filtering visibility first could hide a collision.
        private static bool UniqueRelationIdentity(Warrior subject, List<Warrior> all)
        {
            int matches = 0;
            foreach (var w in all)
            {
                if (w == null || w.IsDead || !w.gameObject.activeInHierarchy || w.Soul == null) continue;
                if (w.Id != subject.Id && w.Soul.PersonId != subject.Soul.PersonId) continue;
                if (w != subject || ++matches > 1) return false;
            }
            return matches == 1;
        }

        private void RedrawChoices()
        {
            _title.text = Loc.F("Решения: {0}", Loc.Name(_warrior.DisplayName));
            _leftTitle.text = Loc.T("Недавние выборы");
            _bagTitle.text = Loc.T("Более ранние выборы");
            _gold.text = "";
            _reply.text = Loc.T("Причина записана при начале выбора. Результат указан только при подтверждении.");
            _hint.text = Loc.T("Последние самостоятельные выборы этой сцены. Повторы объединены.");
            Clear(_hands);
            Clear(_store);
            var mind = _warrior.GetComponent<AOS.AOSWarriorWrapper>();
            var entries = mind != null ? mind.RecentChoices : null;
            if (entries == null || entries.Count == 0)
            {
                Row(_hands, Loc.T("Самостоятельных решений пока нет."), "", null);
                return;
            }
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                var column = i < 3 ? _hands : _store;
                var rt = Box("Решение", column, new Vector2(0f, 1f), new Vector2(1f, 1f),
                    Vector2.zero, new Vector2(0f, 108f), new Color(0.12f, 0.105f, 0.095f, 1f));
                var heading = Label(rt, "Выбор", 20, TextAnchor.UpperLeft,
                    Vector2.zero, Vector2.one, new Vector2(12f, 76f), new Vector2(-10f, -6f));
                heading.text = Loc.F("Выбор: {0}", entry.Choice);
                heading.resizeTextForBestFit = true;
                heading.resizeTextMinSize = 14;
                heading.resizeTextMaxSize = 20;
                var reason = Label(rt, "Причина", 16, TextAnchor.UpperLeft,
                    Vector2.zero, Vector2.one, new Vector2(12f, 32f), new Vector2(-10f, -33f));
                reason.text = string.IsNullOrEmpty(entry.Reason) ? Loc.T("Причина не записана") : entry.Reason;
                reason.resizeTextForBestFit = true;
                reason.resizeTextMinSize = 12;
                reason.resizeTextMaxSize = 16;
                string effect = WarriorTooltipUI.EffectWord(entry.Effect);
                var outcome = Label(rt, "Результат", 15, TextAnchor.LowerLeft,
                    Vector2.zero, Vector2.one, new Vector2(12f, 4f), new Vector2(-10f, -79f));
                string attempt = WarriorTooltipUI.AttemptWord(entry.Attempt);
                outcome.text = !string.IsNullOrEmpty(effect) ? Loc.F("Результат: {0}", effect)
                    : string.IsNullOrEmpty(attempt) ? Loc.T("Результат не записан")
                    : Loc.F("Попытка: {0} · итог не записан", attempt);
                outcome.resizeTextForBestFit = true;
                outcome.resizeTextMinSize = 12;
                outcome.resizeTextMaxSize = 15;
            }
        }

        private void RedrawMenu()
        {
            var store = PlayerInventory.Instance;
            string name = Loc.Name(_warrior.DisplayName);

            // С 22 октября — вид Skyrim/Fallout (TalkView): наезд, реплика
            // субтитром, ответы списком. Пункты и их смысл — прежние.
            var options = new List<TalkView.Option>
            {
                new TalkView.Option { Text = Loc.T("1 · Как ты? Что думаешь обо мне?"), Sub = Loc.T("узнать отношение"), Act = () => Choose(1) },
            };

            // В склепе, пока идёт плата лично, второй пункт — плата за вылазку:
            // платят тем же, что и долг в лагере (SalaryPanelUI, решение
            // автора 30 сентября).
            // 47-TEXTS §3, пп. 5–8 (автор: «да»): цена и кошель — числом
            // (решение 30.09: чем Греховод платит — числом); «Долга нет» —
            // не пункт: ничего не делает, и справа то же сказано.
            bool sortie = SalaryPanelUI.Owes(_warrior);
            bool owes = sortie || _warrior.UnpaidMissions > 0;
            if (owes)
            {
                int wage = SquadGear.Wage(_warrior);
                int gold = store != null ? store.Gold : 0;
                bool can = gold >= wage;
                string what = !sortie ? Loc.F("{0} из кошеля — долг снят целиком", Grammar.Coins(wage))
                            : _warrior.UnpaidMissions > 0 ? Loc.F("{0} из кошеля — и за вылазку, и за старый долг", Grammar.Coins(wage))
                            : Loc.F("{0} из кошеля", Grammar.Coins(wage));
                options.Add(new TalkView.Option
                {
                    Text = sortie ? Loc.T("2 · Плата за вылазку") : Loc.T("2 · Отдать долг"),
                    Sub = can ? what : Loc.F("нужно {0}, у вас {1}", Grammar.Coins(wage), gold),
                    Act = can ? () => Choose(2) : (System.Action)null,
                });
            }

            options.Add(new TalkView.Option
            {
                Text = owes ? Loc.T("3 · Покажи снаряжение") : Loc.T("2 · Покажи снаряжение"),
                Sub = Loc.T("вещи на воине и в мешке — обмен из рук в руки"),
                Act = () => Choose(3),
            });
            if (!Dialogue.CampLines.Mute(_warrior))
                options.Add(new TalkView.Option
                {
                    Text = owes ? Loc.T("4 · Что ты помнишь о товарищах?") : Loc.T("3 · Что ты помнишь о товарищах?"),
                    Act = () => Choose(4),
                });
            options.Add(new TalkView.Option { Text = Loc.T("F · Уйти"), Act = Close });

            string footer = Loc.F("Долг: {0}", Debt(_warrior.UnpaidMissions))
                          + (sortie ? Loc.T(" · за вылазку не заплачено") : "")
                          + (store != null ? " · " + Loc.F("кошель: {0}", Grammar.Coins(store.Gold)) : "");

            // «Имя: «реплика»» — имя на полосе отдельно, реплика по букве.
            string speaker = "", line = _answer ?? "";
            int colon = line.IndexOf(": ", System.StringComparison.Ordinal);
            if (colon > 0 && line.StartsWith(name)) { speaker = name; line = line.Substring(colon + 2).Trim('«', '»'); }
            // Голос — только у его слов; строка без имени — пересказ, не он.
            TalkView.Show(speaker, line, options, footer, string.IsNullOrEmpty(speaker) ? null : _warrior);
        }

        /// <summary>Долг словами. Без чисел: «три вылазки без платы», а не «3».</summary>
        private static string Debt(int unpaid)
        {
            switch (unpaid)
            {
                case 0:  return Loc.T("нет");
                case 1:  return Loc.T("одна вылазка без платы");
                case 2:  return Loc.T("две вылазки без платы");
                case 3:  return Loc.T("три вылазки без платы");
                default: return Loc.T("давно без платы");
            }
        }

        /// <summary>
        /// Мешок сам по себе: слева — что в нём, справа — как этим
        /// распорядиться. Щелчков нет: отдают из рук в руки, а не отсюда.
        /// </summary>
        private void RedrawBag()
        {
            var store = PlayerInventory.Instance;

            _title.text = Loc.T("Мешок Греховода");
            _leftTitle.text = Loc.T("В мешке");
            _bagTitle.text = Loc.T("Как отдать");
            Clear(_hands);
            Clear(_store);

            var bag = store != null ? Bag(store) : new List<InventoryItem>();
            float height = RowHeight(_hands, bag.Count);
            foreach (var item in bag) Row(_hands, Loc.Name(item.Name), Plain(item, Loc.T(item.Description)), null, height);
            if (bag.Count == 0) Row(_hands, Loc.T("— Пусто —"), "", null);

            Row(_store, Loc.T("Воину"), Loc.T("подойти к нему и F от первого лица"), null);
            Row(_store, Loc.T("Посмотреть, что на воине"), Loc.T("выделить его и I — или «Вещи»"), null);
            if (TrophyChest.Store) Row(_store, Loc.T("В сундук лагеря"), Loc.T("подойти к сундуку и F"), null);

            if (store != null) _gold.text = Loc.F("Кошель Греховода: {0}", Grammar.Coins(store.Gold));
            _hint.text = Loc.T("I или Esc — закрыть.");
            _reply.text = "";
        }

        private void FromChest(InventoryItem item)
        {
            bool ok = _chest.Take(item, PlayerInventory.Instance, out string word);
            _answer = ok ? $"{Loc.Name(item.Name)} — {word}." : Loc.F("Не взять: {0}.", word);
            Redraw();
        }

        private void ToChest(InventoryItem item)
        {
            bool ok = _chest.Put(item, PlayerInventory.Instance, out string word);
            _answer = ok ? $"{Loc.Name(item.Name)} — {word}." : Loc.F("Не положить: {0}.", word);
            Redraw();
        }

        /// <summary>Вещи мешка без золота: золото — строкой кошеля.</summary>
        private static List<InventoryItem> Bag(PlayerInventory store)
        {
            var bag = new List<InventoryItem>();
            foreach (var item in store.GetAllItems())
                if (item != null && item.Type != ItemType.Gold) bag.Add(item);
            return bag;
        }

        /// <summary>
        /// Высота строки, чтобы столбец вместил все: мешок держит восемь вещей,
        /// а по старой высоте в столбец влезало шесть — остальные уходили
        /// за край панели.
        /// </summary>
        private static float RowHeight(RectTransform column, int rows)
        {
            if (rows <= 0) return 58f;
            float room = column.rect.height > 1f ? column.rect.height : 382f;
            return Mathf.Clamp((room - 6f * (rows - 1)) / rows, 40f, 58f);
        }

        /// <summary>Вторая строка вещи: что она даёт и как её примут — в роде воина.</summary>
        private string Line(InventoryItem item, string how)
            => Core.Grammar.For(_warrior.Gender, Plain(item, how));

        private static string Plain(InventoryItem item, string how)
        {
            string effect = SquadGear.Effect(item);
            return string.IsNullOrEmpty(effect) ? how : $"{effect} · {how}";
        }

        private void HandOver(InventoryItem item)
        {
            bool ok = SquadGear.Hand(_warrior, item, PlayerInventory.Instance, out string word);
            Answer(ok ? $"{Loc.Name(_warrior.DisplayName)} {word}: {Loc.Name(item.Name).ToLowerInvariant()}."
                      : $"{Loc.Name(_warrior.DisplayName)} {word}.");
        }

        private void TakeBack(InventoryItem item)
        {
            bool ok = SquadGear.Take(_warrior, item, PlayerInventory.Instance, out string word);
            Answer(ok ? $"{Loc.Name(_warrior.DisplayName)} {word}: {Loc.Name(item.Name).ToLowerInvariant()}."
                      : $"{Loc.Name(_warrior.DisplayName)} {word}.");
        }

        private void AskPocket()
        {
            bool ok = SquadGear.AskPocket(_warrior, PlayerInventory.Instance, out string word);
            Answer(ok ? Loc.F("{0} отдаёт своё золото в кошель Греховода.", Loc.Name(_warrior.DisplayName))
                      : $"{Loc.Name(_warrior.DisplayName)} {word}.");
        }

        private void Answer(string line)
        {
            _answer = Core.Grammar.For(_warrior.Gender, line);
            Say(_answer);
            Redraw();
        }

        private static void Say(string line)
            => FindFirstObjectByType<BattleLogUI>()?.Write(line);

        // ──────────────────────────────────
        // Сборка
        // ──────────────────────────────────

        private void Build()
        {
            _font = UIFont();

            _root = new GameObject("Холст снаряжения", typeof(Canvas), typeof(CanvasScaler),
                                   typeof(GraphicRaycaster));
            _root.transform.SetParent(transform, false);
            var canvas = _root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 70;
            var scaler = _root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = Sinbinder.UI.UiStyle.Reference;

            var shade = Box("Тень", _root.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                            new Color(0f, 0f, 0f, 0.55f));
            shade.offsetMin = shade.offsetMax = Vector2.zero;

            // Чуть выше середины и ниже прежнего: при шестистах по центру
            // низ панели ложился на журнал и панель выделенного (до 260
            // от края) — строка клавиш наезжала на рамку журнала на кадрах
            // сундука и обмена 26 сентября. Теперь низ на 280.
            var panel = Box("Панель", _root.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                            new Vector2(0f, 30f), new Vector2(1000f, 580f), new Color(0.07f, 0.06f, 0.055f, 0.97f));
            // Табличка, как у окон сборщика (46-UI §2.1): до 15 октября это окно
            // было своей семьёй — плоская заливка без рамки (опись, кадры 6–7).
            UiStyle.Dress(panel.GetComponent<Image>(), UiStyle.PlateWeight.Screen);

            _title = Label(panel, "Заголовок", 30, TextAnchor.UpperLeft,
                           new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(28f, -64f), new Vector2(-28f, -18f));

            var history = Box("История решений", panel, new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-285f, -40f), new Vector2(195f, 40f), new Color(0.20f, 0.16f, 0.11f, 1f));
            _historyToggle = history.gameObject.AddComponent<Button>();
            _historyToggle.targetGraphic = history.GetComponent<Image>();
            _historyToggle.onClick.AddListener(() =>
            {
                if (_warrior == null || _warrior.Team != Team.Player || FogOfWar.Hides(_warrior) || _menu) return;
                _choiceHistory = !_choiceHistory;
                _relations = false;
                Redraw();
            });
            _historyToggleText = Label(history, "Текст", 19, TextAnchor.MiddleCenter,
                Vector2.zero, Vector2.one, new Vector2(6f, 3f), new Vector2(-6f, -3f));
            _historyToggleText.resizeTextForBestFit = true;
            _historyToggleText.resizeTextMinSize = 14;
            _historyToggleText.resizeTextMaxSize = 19;
            history.gameObject.SetActive(false);

            _relationToggle = RelationButton(panel, "Отношения", new Vector2(1f, 1f),
                new Vector2(-107f, -40f), new Vector2(145f, 40f), () =>
                {
                    if (_warrior == null || _warrior.Team != Team.Player || FogOfWar.Hides(_warrior) || _menu) return;
                    _relations = !_relations;
                    _choiceHistory = false;
                    _relationPage = 0;
                    Redraw();
                }, out _relationToggleText);
            _relationPrev = RelationButton(panel, "‹", new Vector2(0.5f, 0f),
                new Vector2(-62f, 84f), new Vector2(42f, 30f),
                () => { if (_relations) { _relationPage--; Redraw(); } }, out _);
            _relationNext = RelationButton(panel, "›", new Vector2(0.5f, 0f),
                new Vector2(-12f, 84f), new Vector2(42f, 30f),
                () => { if (_relations) { _relationPage++; Redraw(); } }, out _);

            _leftTitle = Label(panel, "Слева", 20, TextAnchor.UpperLeft,
                               new Vector2(0f, 1f), new Vector2(0.5f, 1f), new Vector2(28f, -100f), new Vector2(-12f, -70f));
            _leftTitle.color = new Color(0.80f, 0.72f, 0.46f);

            _bagTitle = Label(panel, "Мешок", 20, TextAnchor.UpperLeft,
                              new Vector2(0.5f, 1f), new Vector2(1f, 1f), new Vector2(12f, -100f), new Vector2(-28f, -70f));
            _bagTitle.color = new Color(0.80f, 0.72f, 0.46f);

            _hands = Column(panel, "Руки", new Vector2(0f, 0f), new Vector2(0.5f, 1f), new Vector2(28f, 110f), new Vector2(-12f, -108f));
            _store = Column(panel, "Мешок Греховода", new Vector2(0.5f, 0f), new Vector2(1f, 1f), new Vector2(12f, 110f), new Vector2(-28f, -108f));

            _gold = Label(panel, "Кошель", 20, TextAnchor.LowerRight,
                          new Vector2(0.5f, 0f), new Vector2(1f, 0f), new Vector2(12f, 68f), new Vector2(-28f, 100f));

            _reply = Label(panel, "Ответ", 21, TextAnchor.LowerLeft,
                           new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(28f, 34f), new Vector2(-28f, 66f));
            _reply.color = new Color(0.94f, 0.86f, 0.62f);
            // Длинный ответ в две строки не влезал в 32 точки высоты — сторож
            // прогона «ОБРЕЗАН» (21.10): «Одна плата за три вылазки? …Ладно…».
            _reply.resizeTextForBestFit = true;
            _reply.resizeTextMaxSize = 21;
            _reply.resizeTextMinSize = 14;

            _hint = Label(panel, "Клавиши", 16, TextAnchor.LowerLeft,
                          new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(28f, 10f), new Vector2(-28f, 32f));
            _hint.color = new Color(0.55f, 0.52f, 0.48f);

            _root.SetActive(false);
        }

        private Button RelationButton(RectTransform parent, string word, Vector2 anchor,
            Vector2 position, Vector2 size, System.Action action, out Text label)
        {
            var rt = Box(word, parent, anchor, anchor, position, size, new Color(0.20f, 0.16f, 0.11f, 1f));
            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = rt.GetComponent<Image>();
            button.onClick.AddListener(() => action());
            label = Label(rt, "Текст", 18, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one,
                new Vector2(4f, 3f), new Vector2(-4f, -3f));
            label.text = Loc.T(word);
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 12;
            label.resizeTextMaxSize = 18;
            rt.gameObject.SetActive(false);
            return button;
        }

        private RectTransform Column(RectTransform parent, string name, Vector2 min, Vector2 max,
                                     Vector2 offMin, Vector2 offMax)
        {
            var rt = Box(name, parent, min, max, Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0f));
            rt.offsetMin = offMin;
            rt.offsetMax = offMax;

            var layout = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 6f;
            layout.childControlHeight = false;
            layout.childForceExpandHeight = false;
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;
            return rt;
        }

        private void Row(RectTransform column, string title, string line, System.Action click,
                         float height = 58f)
        {
            var rt = Box("Вещь", column, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero,
                         new Vector2(0f, height), new Color(0.12f, 0.105f, 0.095f, 1f));

            if (click != null)
            {
                var button = rt.gameObject.AddComponent<Button>();
                button.targetGraphic = rt.GetComponent<Image>();
                button.onClick.AddListener(() => click());
            }

            var name = Label(rt, "Имя", 20, TextAnchor.UpperLeft,
                             Vector2.zero, Vector2.one, new Vector2(12f, 4f), new Vector2(-10f, -6f));
            name.text = title;

            var small = Label(rt, "Строка", 15, TextAnchor.LowerLeft,
                              Vector2.zero, Vector2.one, new Vector2(12f, 5f), new Vector2(-10f, -4f));
            small.text = line;
            small.color = new Color(0.66f, 0.62f, 0.56f);
        }

        private static void Clear(RectTransform column)
        {
            // Выключить сразу: Destroy доедет до конца кадра, а раскладка
            // успела бы на кадр поставить новые строки рядом со старыми.
            for (int i = column.childCount - 1; i >= 0; i--)
            {
                var child = column.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
        }

        private static RectTransform Box(string name, Transform parent, Vector2 min, Vector2 max,
                                         Vector2 at, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.anchoredPosition = at;
            rt.sizeDelta = size;
            go.GetComponent<Image>().color = color;
            return rt;
        }

        private Text Label(RectTransform parent, string name, int size, TextAnchor align,
                           Vector2 min, Vector2 max, Vector2 offMin, Vector2 offMax)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = offMin;
            rt.offsetMax = offMax;

            var t = go.GetComponent<Text>();
            t.font = _font;
            t.fontSize = size;
            t.alignment = align;
            t.color = new Color(0.94f, 0.92f, 0.86f);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.raycastTarget = false;
            return t;
        }

        /// <summary>Подсказка у предмета — внизу посередине, поверх игры, мимо щелчков.</summary>
        private void BuildPrompt()
        {
            var canvasGo = new GameObject("Подсказка F", typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 35;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = Sinbinder.UI.UiStyle.Reference;

            // Строка — на тонкой табличке по своей длине (46-UI §2.1): до 15 октября
            // висела голым текстом поверх мира и ложилась на кромку полосы.
            var plate = new GameObject("Табличка", typeof(RectTransform));
            _promptPlate = (RectTransform)plate.transform;
            _promptPlate.SetParent(canvasGo.transform, false);
            _promptPlate.anchorMin = _promptPlate.anchorMax = _promptPlate.pivot = new Vector2(0.5f, 0f);
            _promptPlate.anchoredPosition = new Vector2(0f, PromptFloor);
            _promptPlate.sizeDelta = new Vector2(700f, 40f);
            var fit = plate.AddComponent<PlateFit>();

            var go = new GameObject("Строка", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(_promptPlate, false);

            _prompt = go.GetComponent<Text>();
            _prompt.font = UIFont();
            _prompt.fontSize = 24;
            _prompt.alignment = TextAnchor.MiddleCenter;
            _prompt.color = new Color(0.94f, 0.86f, 0.62f);
            _prompt.raycastTarget = false;
            go.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);

            fit.Bind(_prompt, 700f, new Vector2(18f, 6f));
        }

        private RectTransform _promptPlate;

        /// <summary>Шрифт макета (<see cref="UiStyle"/>) — тот же, что на полосе и в журнале.</summary>
        private static Font UIFont() => UiStyle.Body;
    }
}
