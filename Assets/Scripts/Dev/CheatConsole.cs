// Assets/Scripts/Dev/CheatConsole.cs
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Sinbinder.Dev
{
    /// <summary>
    /// Консоль на ~ — строка вверху экрана, куда пишут команду.
    ///
    /// Автор, 24 сентября: «Консоль должна открываться на ~». Клавиша
    /// была запретной («на ё ничего не планировать» — это та же клавиша)
    /// именно ради неё; запрет снят.
    ///
    /// Команд пока две: <c>aos</c> — съёмка (<see cref="Shooting"/>),
    /// <c>помощь</c> — список. Секретной консоли внутри этой нет и пока
    /// не будет: автор отложил её, «посмотрим, как получится с игрой».
    ///
    /// Ставит себя сама в первой сцене и живёт между сценами, как
    /// <see cref="CaptureMode"/>: сборщик сцен о ней не знает, и
    /// пересобирать ради неё ничего не нужно. Пока открыта, клавиши игры
    /// молчат (<see cref="InputHush"/>): иначе «aos» водило бы камеру.
    /// </summary>
    public class CheatConsole : MonoBehaviour
    {
        [SerializeField] private KeyCode _key = KeyCode.BackQuote;

        /// <summary>Открыта ли консоль. Съёмка на это время замолкает.</summary>
        public static bool Open { get; private set; }

        /// <summary>
        /// Кадр, в котором консоль закрылась. Esc закрывает консоль, и тот же
        /// Esc в том же кадре не должен открыть меню паузы.
        /// </summary>
        public static int ClosedAt { get; private set; } = -1;

        /// <summary>Esc этого кадра принадлежит консоли.</summary>
        public static bool OwnsEscape => Open || ClosedAt == Time.frameCount;

        private const int Remembered = 13;

        private GameObject _bar;
        private InputField _input;
        private Text _log;
        private readonly List<string> _lines = new();
        private GameObject _ownSystem;
        private int _openedAt = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Rearm()
        {
            Open = false;
            ClosedAt = -1;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (FindFirstObjectByType<CheatConsole>(FindObjectsInactive.Include) != null) return;

            var go = new GameObject("Консоль");
            go.AddComponent<CheatConsole>();
            DontDestroyOnLoad(go);
        }

        void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
        void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (Open) Close();
        }

        // BackQuote is the physical ~/Ё key on Windows. Some keyboard
        // layouts deliver the Russian glyph instead, so recognize either
        // without binding unrelated gameplay keys.
        private bool ConsoleKeyDown()
        {
            if (Input.GetKeyDown(_key)) return true;
            string typed = Input.inputString;
            foreach (char key in typed)
                if (ConsoleCommandSyntax.IsToggleCharacter(key)) return true;
            return false;
        }

        void Update()
        {
            if (!Open)
            {
                if (ConsoleKeyDown()) Show();
                return;
            }

            // Кадр открытия пропускаем: та же ~ иначе закрыла бы консоль
            // сразу, а поле успело бы поймать её символом.
            if (Time.frameCount == _openedAt) return;

            if (ConsoleKeyDown() || Input.GetKeyDown(KeyCode.Escape))
            {
                Close();
                return;
            }

            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                Run(_input.text);
                _input.text = "";
                _input.ActivateInputField();
            }
        }

        // ──────────────────────────────────
        // Команды
        // ──────────────────────────────────

        /// <summary>
        /// Команды: слово → что делать. Таблица, а не ветки: команду пишет
        /// игрок, и новая добавляется одной строкой. «Съёмка» через ё
        /// не наберётся вовсе — ё закрывает консоль, — поэтому «съемка».
        /// </summary>
        private static readonly Dictionary<string, System.Action<CheatConsole>> Commands = new()
        {
            ["aos"] = c => c.Shoot(),
            ["аос"] = c => c.Shoot(),
            ["съемка"] = c => c.Shoot(),
            ["голос"] = c => c.ToggleVoice(),
            ["удар"] = c => c.ToggleCombat(),
            ["добыча"] = c => c.ToggleLoot(),
            ["лагерь"] = c => c.ToggleCamp(),
            ["склад"] = c => c.ToggleStore(),
            ["причина"] = c => c.ToggleReason(),
            ["уроки"] = c => c.ToggleLessons(),
            ["связывание"] = c => c.ToggleWorkshop(),
            ["вылазки"] = c => c.ToggleMap(),
            // «всё» не набрать: ё на той же клавише, что закрывает консоль.
            ["все"] = c => c.AllOn(),
            ["all"] = c => c.AllOn(),
            ["voice"] = c => c.ToggleVoice(),
            ["combat"] = c => c.ToggleCombat(),
            ["loot"] = c => c.ToggleLoot(),
            ["camp"] = c => c.ToggleCamp(),
            ["store"] = c => c.ToggleStore(),
            ["reason"] = c => c.ToggleReason(),
            ["lessons"] = c => c.ToggleLessons(),
            ["workshop"] = c => c.ToggleWorkshop(),
            ["map"] = c => c.ToggleMap(),
            // Real expedition QA, no parallel AOS or reward implementations.
            ["chamber"] = c => c.GoToChamber(),
            ["testchamber"] = c => c.GoToChamber(),
            ["chamber reset"] = c => c.RepeatChamber(),
            ["chamber next"] = c => c.NextChamberSubject(),
            ["chamber status"] = c => c.ChamberStatus(),
            ["chamber upgrade delivery"] = c => c.StockUpgradeFixture(),
            ["missions"] = c => c.OpenMissionBoard(),
            ["expeditions"] = c => c.OpenMissionBoard(),
            ["replays"] = c => c.OpenMissionBoard(),
            ["expedition salt"] = c => c.StartPersonal("salt"),
            ["expedition chapel"] = c => c.StartPersonal("chapel"),
            ["replay latest"] = c => c.ReplayLatest(),
            ["replay last"] = c => c.ReplayLatest(),
            ["help legacy"] = c => c.HelpLegacy(),
            ["помощь"] = c => c.Help(),
            ["help"] = c => c.Help(),
            ["?"] = c => c.Help(),
        };

        private void Run(string typed)
        {
            string command = Clean(typed);
            if (command.Length == 0) return;

            Write("> " + command);

            if (Commands.TryGetValue(command, out var act)) act(this);
            else Write("Такой команды нет. «помощь» — список.");
        }

        private bool QASceneAvailable()
        {
            if ((Core.GamePauseController.Instance != null &&
                 Core.GamePauseController.Instance.IsPaused) || UI.PauseMenu.IsOpen)
            {
                Write("Close the pause menu before launching QA actions.");
                return false;
            }
            if (Gameplay.PersonalExpedition.Active)
            {
                Write("Return from your current personal expedition first.");
                return false;
            }
            return true;
        }

        private Crypt.TestChamber Chamber()
        {
            var chamber = FindFirstObjectByType<Crypt.TestChamber>();
            if (chamber == null)
                Write("TestChamber is not active. Run 'chamber' first.");
            return chamber;
        }

        private void StockUpgradeFixture()
        {
            if (!QASceneAvailable()) return;
            if (!Crypt.CryptUpgrades.InLaboratory || Gameplay.Lords.Active || Chamber() == null)
            {
                Write("Upgrade deliveries are available only in the mechanics test chamber.");
                return;
            }
            if (!Crypt.CryptUpgrades.Bring(out var what))
            {
                Write("All three upgrade fixtures have already been delivered.");
                return;
            }
            Write("Test delivery: " + Crypt.CryptUpgrades.Name(what) + ". Install it at a physical socket.");
        }

        private void GoToChamber()
        {
            if (!QASceneAvailable()) return;
            if (SceneManager.GetActiveScene().name == "Crypt_Test")
            {
                Write("Already in TestChamber. Try 'missions' or 'expedition salt'.");
                return;
            }
            if (!Application.CanStreamedLevelBeLoaded("Crypt_Test"))
            {
                Write("Crypt_Test is not enabled in the build scenes.");
                return;
            }
            Close();
            SceneManager.LoadScene("Crypt_Test");
        }

        private void RepeatChamber()
        {
            if (!QASceneAvailable()) return;
            var chamber = Chamber();
            if (chamber == null) return;
            chamber.Repeat();
            Write("TestChamber repeated the SAME conditions. Issue an order to compare.");
        }

        private void NextChamberSubject()
        {
            if (!QASceneAvailable()) return;
            var chamber = Chamber();
            if (chamber == null) return;
            chamber.NextSubject();
            Write("TestChamber switched the AOS soul. Other conditions stay unchanged.");
        }

        private void ChamberStatus()
        {
            var chamber = Chamber();
            if (chamber == null) return;
            Write("Current: " + (string.IsNullOrEmpty(chamber.Current) ? "(no decision yet)" : chamber.Current));
            Write("Previous: " + (string.IsNullOrEmpty(chamber.Previous) ? "(none)" : chamber.Previous));
        }

        private void OpenMissionBoard()
        {
            if (!QASceneAvailable()) return;
            var chamber = Chamber();
            if (chamber == null) return;
            if (!chamber.OpenExpeditions(out var error))
            {
                Write(error);
                return;
            }
            // The existing MissionMapUI owns pause, roster, commander picks,
            // auto-dispatch, personal visits and the full replay archive.
            Close();
        }

        private void StartPersonal(string map)
        {
            if (!QASceneAvailable()) return;
            var chamber = Chamber();
            if (chamber == null) return;
            if (!chamber.StartPersonalExpedition(map, out var error))
            {
                Write(string.IsNullOrEmpty(error) ? "Personal expedition could not start." : error);
                return;
            }
            Close();
        }

        private void ReplayLatest()
        {
            if (UI.ExpeditionReplayViewer.IsOpen)
            {
                Write("Close the current replay before opening another.");
                return;
            }
            if (Core.GamePauseController.Instance != null &&
                Core.GamePauseController.Instance.IsPaused)
            {
                Write("Close the pause/mission menu first, or select a replay there.");
                return;
            }
            var entries = Gameplay.ExpeditionReplayArchive.History;
            if (entries.Count == 0)
            {
                Write("No completed automatic expeditions recorded yet.");
                return;
            }
            var last = entries[entries.Count - 1];
            if (last == null || last.Frames == null || last.Frames.Count == 0)
            {
                Write("Last replay is empty or corrupt; nothing to play.");
                return;
            }
            Close();
            UI.ExpeditionReplayViewer.Open(last);
        }

        private void Shoot()
        {
            if (!Shooting.Toggle())
            {
                Write("Съёмка окончена.");
                return;
            }

            Write("Съёмка. Клавиши — на экране, F1 прячет их.");
            Close();
        }

        /// <summary>
        /// Выключатель голоса Греховода (<see cref="Gameplay.Voice"/>). До прогона
        /// 24 сентября голос выключен, а включают его здесь — вторым проходом,
        /// чтобы проверить отдельно от правок дня.
        /// </summary>
        private void ToggleVoice()
        {
            Gameplay.Voice.Enabled = !Gameplay.Voice.Enabled;
            Write(Gameplay.Voice.Enabled
                ? "Голос Греховода включён: приказ слышен тем лучше, чем ближе Греховод."
                : "Голос Греховода выключен: любой приказ слышен в полную силу.");
        }

        /// <summary>
        /// Выключатель удара и защиты (<see cref="Gameplay.CombatMath"/>):
        /// с 15 октября включён по умолчанию; здесь — выключить для сравнения.
        /// </summary>
        private void ToggleCombat()
        {
            Gameplay.CombatMath.Enabled = !Gameplay.CombatMath.Enabled;
            Write(Gameplay.CombatMath.Enabled
                ? "Удар и защита включены: от оболочки и от вещей в руках."
                : "Удар и защита выключены: у всех удар 5, защиты нет.");
        }

        /// <summary>Выключатель цепи добычи (<see cref="Gameplay.LootChain"/>).</summary>
        private void ToggleLoot()
        {
            Gameplay.LootChain.Enabled = !Gameplay.LootChain.Enabled;
            Write(Gameplay.LootChain.Enabled
                ? "Добыча включена: трофей надевает взявший, золото делит подобравший."
                : "Добыча выключена: тела остаются лежать, как прежде.");
        }

        /// <summary>Выключатель жизни в лагере (<see cref="Gameplay.CampLife"/>).</summary>
        private void ToggleCamp()
        {
            Gameplay.CampLife.Enabled = !Gameplay.CampLife.Enabled;
            Write(Gameplay.CampLife.Enabled
                ? "Лагерь живёт: без приказа каждый встаёт туда, куда тянет душа."
                : "Лагерь стоит: без приказа все ждут на месте, как прежде.");
        }

        /// <summary>Выключатель сундука-склада (<see cref="Gameplay.TrophyChest.Store"/>).</summary>
        private void ToggleStore()
        {
            Gameplay.TrophyChest.Store = !Gameplay.TrophyChest.Store;
            Write(Gameplay.TrophyChest.Store
                ? "Сундук — склад: берёте, сколько унесёте; остальное остаётся в лагере."
                : "Сундук — раздача: всё сразу в мешок Греховода, как прежде.");
        }

        /// <summary>Выключатель объяснения «от противного» (<see cref="AOS.Counterfactual"/>).</summary>
        private void ToggleReason()
        {
            AOS.Counterfactual.Enabled = !AOS.Counterfactual.Enabled;
            Write(AOS.Counterfactual.Enabled
                ? "Причина отказа — та, без которой приказ был бы исполнен."
                : "Причина отказа — самый громкий голос, как прежде.");
        }

        /// <summary>Выключатель уроков стоп-кадром (<see cref="Gameplay.Lesson"/>).</summary>
        private void ToggleLessons()
        {
            Gameplay.Lesson.Switch = !Gameplay.Lesson.Switch;
            Write(Gameplay.Lesson.Switch
                ? "Уроки: первая душа и первый обмен — мир замирает, кольцо, плашка. Выключаются и на O."
                : "Уроки выключены: первую душу объясняет подсказка, как прежде.");
        }

        /// <summary>Выключатель мастерской связывания в склепе демо (<see cref="Crypt.CryptWorkshop"/>).</summary>
        private void ToggleWorkshop()
        {
            Crypt.CryptWorkshop.Switch = !Crypt.CryptWorkshop.Switch;
            Write(Crypt.CryptWorkshop.Switch
                ? "Связывание в склепе: мастерская у левой стены; пока в суме душа, плата и эпилог ждут поднятого."
                : "Связывание в склепе выключено: склеп как прежде, мастерская только на полигоне.");
        }

        /// <summary>Выключатель карты вылазок в склепе демо (<see cref="Crypt.CryptMap"/>).</summary>
        private void ToggleMap()
        {
            Crypt.CryptMap.Switch = !Crypt.CryptMap.Switch;
            Write(Crypt.CryptMap.Switch
                ? "Вылазки из склепа: после эпилога — «Остаться в склепе», шар у правой стены, обоз первым."
                : "Вылазки из склепа выключены: эпилог кончает демо, карта только на полигоне.");
        }

        /// <summary>
        /// Все выключатели дня разом — для общего прохода прогона: один проход
        /// со всем вместе быстрее шести поодиночке, а поодиночке включают
        /// только чтобы найти, кто из них виноват.
        /// </summary>
        private void AllOn()
        {
            Gameplay.Voice.Enabled = true;
            AOS.Counterfactual.Enabled = true;
            Gameplay.CombatMath.Enabled = true;
            Gameplay.LootChain.Enabled = true;
            Gameplay.CampLife.Enabled = true;
            Gameplay.TrophyChest.Store = true;
            Gameplay.Lesson.Switch = true;
            Crypt.CryptWorkshop.Switch = true;
            Crypt.CryptMap.Switch = true;
            Write("Включено всё: голос, причина, удар, добыча, лагерь, склад, уроки, связывание, вылазки.");
        }

        private void Help()
        {
            Write("QA: chamber | chamber reset | chamber next | chamber status.");
            Write("MISSIONS: missions (real board: auto + squad + personal).");
            Write("SOLO: expedition salt | expedition chapel.");
            Write("UPGRADE QA: chamber upgrade delivery (test chamber only).");
            Write("REPLAY: replay latest | replays (full archive).");
            Write("SETTINGS: aos | all | voice | combat | loot | camp | store.");
            Write("SETTINGS: reason | lessons | workshop | map.");
            Write("help legacy = detailed Russian options; ~ / ё / Esc = close.");
        }

        private void HelpLegacy()
        {
            Write("aos — съёмка: буквы A, O, S, свободная камера, позы.");
            Write("голос — включить или выключить голос Греховода.");
            Write("удар — включить или выключить удар и защиту от оболочки и вещей.");
            Write("добыча — включить или выключить раздачу добычи после боя.");
            Write("лагерь — включить или выключить жизнь в лагере.");
            Write("склад — сундук лагеря как склад: взять, сколько унесёте.");
            Write("причина — объяснять отказ тем, без чего приказ был бы исполнен.");
            Write("уроки — уроки стоп-кадром: жатва и обмен вещью.");
            Write("связывание — мастерская в склепе: поднять воина из души набега.");
            Write("вылазки — карта вылазок в склепе: обоз с развилкой и прочие.");
            Write("все — включить все девять разом.");
            Write("help — English commands. ~ / ё / Esc — закрыть.");
        }

        /// <summary>
        /// Строка без мусора. ~ и ё — та же клавиша, что открывает консоль,
        /// и поле иногда ловит её символом; регистр игроку не важен.
        /// </summary>
        private static string Clean(string typed)
            => ConsoleCommandSyntax.Normalize(typed);

        private void Write(string line)
        {
            _lines.Add(line);
            while (_lines.Count > Remembered) _lines.RemoveAt(0);
            if (_log != null) _log.text = string.Join("\n", _lines);
        }

        // ──────────────────────────────────
        // Показ
        // ──────────────────────────────────

        private void Show()
        {
            if (_bar == null) Build();

            Open = true;
            _openedAt = Time.frameCount;
            _bar.SetActive(true);
            InputHush.Hold(this, menuToo: true);

            // Поле ввода работает только при EventSystem. В сценах демо он
            // есть; в пустой сцене ставим свой и убираем, закрываясь.
            if (EventSystem.current == null)
            {
                _ownSystem = new GameObject("События консоли", typeof(EventSystem),
                                            typeof(StandaloneInputModule));
            }

            _input.text = "";
            _input.ActivateInputField();
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(_input.gameObject);
        }

        private void Close()
        {
            Open = false;
            ClosedAt = Time.frameCount;
            if (_bar != null) _bar.SetActive(false);
            InputHush.Release(this);

            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            if (_ownSystem != null) Destroy(_ownSystem);
            _ownSystem = null;
        }

        private void Build()
        {
            var font = Fonts.Find();

            var canvasGo = new GameObject("Холст консоли", typeof(Canvas),
                                          typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            _bar = new GameObject("Строка", typeof(RectTransform), typeof(Image));
            var bar = (RectTransform)_bar.transform;
            bar.SetParent(canvasGo.transform, false);
            bar.anchorMin = new Vector2(0f, 1f);
            bar.anchorMax = new Vector2(1f, 1f);
            bar.pivot = new Vector2(0.5f, 1f);
            bar.sizeDelta = new Vector2(0f, 340f);
            _bar.GetComponent<Image>().color = new Color(0.04f, 0.035f, 0.03f, 0.92f);

            _log = Label("Журнал консоли", bar, font, 20, new Color(0.72f, 0.68f, 0.60f));
            var logRt = _log.rectTransform;
            logRt.anchorMin = new Vector2(0f, 0f);
            logRt.anchorMax = new Vector2(1f, 1f);
            logRt.offsetMin = new Vector2(24f, 52f);
            logRt.offsetMax = new Vector2(-24f, -10f);
            _log.alignment = TextAnchor.LowerLeft;

            var fieldGo = new GameObject("Ввод", typeof(RectTransform), typeof(Image), typeof(InputField));
            var field = (RectTransform)fieldGo.transform;
            field.SetParent(bar, false);
            field.anchorMin = new Vector2(0f, 0f);
            field.anchorMax = new Vector2(1f, 0f);
            field.pivot = new Vector2(0.5f, 0f);
            field.sizeDelta = new Vector2(-32f, 40f);
            field.anchoredPosition = new Vector2(0f, 8f);
            fieldGo.GetComponent<Image>().color = new Color(0.12f, 0.10f, 0.09f, 1f);

            var text = Label("Текст", field, font, 22, new Color(0.94f, 0.92f, 0.86f));
            Stretch(text.rectTransform, 10f);
            text.supportRichText = false;

            var hint = Label("Подсказка", field, font, 22, new Color(0.45f, 0.42f, 0.38f));
            Stretch(hint.rectTransform, 10f);
            hint.text = "English command… help (QA: chamber, missions, expedition salt)";
            hint.fontStyle = FontStyle.Italic;

            _input = fieldGo.GetComponent<InputField>();
            _input.textComponent = text;
            _input.placeholder = hint;
            _input.lineType = InputField.LineType.SingleLine;

            Write("Sinbinder QA console. Type help. ~ / ё / Esc closes.");
            _bar.SetActive(false);
        }

        private static Text Label(string name, RectTransform parent, Font font, int size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAnchor.MiddleLeft;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.raycastTarget = false;
            return t;
        }

        private static void Stretch(RectTransform rt, float pad)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(pad, 0f);
            rt.offsetMax = new Vector2(-pad, 0f);
        }
    }

    /// <summary>Шрифт для того, что собирается кодом: как у сцены, иначе встроенный.</summary>
    internal static class Fonts
    {
        public static Font Find()
        {
            var any = Object.FindFirstObjectByType<Text>(FindObjectsInactive.Include);
            if (any != null && any.font != null) return any.font;

            var builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (builtin == null)
                Debug.LogWarning("[КОНСОЛЬ] Шрифта нет: ни одного Text в сцене, ни встроенного.");
            return builtin;
        }
    }
}
