// Перевод: текст через Loc
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Sinbinder.Core;

namespace Sinbinder.UI
{
    /// <summary>
    /// Дверь в игру: каким режимом играть и продолжать ли прошлое.
    ///
    /// <b>Зачем.</b> Режим обязательств — половина замысла: если после
    /// отказа воина можно перезагрузиться, отказ не стоит ничего.
    /// Но выбрать его было нечем — он стоял галкой в инспекторе, то есть
    /// существовал для автора и не существовал для игрока. Механика,
    /// которую нельзя включить, всё равно что ненаписанная.
    ///
    /// <b>Спрашиваем один раз за запуск.</b> Демо идёт через три сцены,
    /// и вопрос, заданный в каждой, превратил бы уговор в формальность.
    /// Признак статический: он и обязан пережить смену сцен.
    ///
    /// Дверь открывается до слогана доли 1, а не после: выбор режима —
    /// это ещё не игра, а условие, на котором в неё садятся. Порядок
    /// меняется переносом компонента, если автор решит иначе.
    /// </summary>
    public class StartPanel : MonoBehaviour
    {
        /// <summary>Спрашивали ли уже в этом запуске.</summary>
        private static bool _asked;

        /// <summary>Сон Греховода — с него начинается новая игра.</summary>
        public const string Dream = "Prologue_Dream";

        [SerializeField] private GameObject _panel;
        [SerializeField] private RectTransform _rows;
        [SerializeField] private Text _title;
        [SerializeField] private Font _font;

        private readonly List<GameObject> _spawned = new();

        /// <summary>Спросить заново. Для меню и проверок.</summary>
        public static void Forget() => _asked = false;

        /// <summary>
        /// Вопрос на экране и ответа ещё нет.
        ///
        /// Спрашивает заставка пролога: до 19 сентября она и этот вопрос
        /// ставили паузу каждый сам по себе, а снимала её заставка —
        /// через четыре секунды игра шла, а вопрос «продолжить или начать
        /// заново» висел поверх неё до конца демо. На снимках прохождения
        /// он стоял во всех восемнадцати кадрах.
        /// </summary>
        public static bool Waiting { get; private set; }

        // Update order is not fixed: a slot shortcut from the frame that accepted
        // New/Continue still belongs to the opening choice, not the arriving game.
        private static int _lastChoiceFrame = -1;
        internal static bool OwnsSaveShortcuts => Waiting || Time.frameCount == _lastChoiceFrame;

        /// <summary>
        /// Ответить «начать заново» — для прогона демо и дымовой проверки.
        ///
        /// Проверка обязана отвечать на тот же вопрос, что и человек:
        /// пропускать его особым путём значит проверять не ту игру,
        /// которую увидит игрок. Сон перед лагерем прогон лагеря не проходит:
        /// у сна свой прогон (DreamWalkthrough), и кончается он тем же — загрузкой лагеря.
        /// </summary>
        public static void ChooseFresh()
        {
            if (!Waiting) return;

            var panel = Object.FindFirstObjectByType<StartPanel>(FindObjectsInactive.Include);
            if (panel != null) panel.Begin(false, dream: false);
        }

        void Start()
        {
            if (_asked) { Hide(); return; }

            _asked = true;
            Waiting = true;

            if (_panel != null) Modal.Open(_panel);
            GamePauseController.Instance?.Pause();
            Draw();
        }

        private void Hide()
        {
            foreach (var go in _spawned) if (go != null) Destroy(go);
            _spawned.Clear();

            if (Waiting) _lastChoiceFrame = Time.frameCount;
            Waiting = false;
            Modal.Close(_panel);
        }

        private void Begin(bool commitment) => Begin(commitment, dream: true);

        /// <summary>
        /// Новая игра. Начинается она со сна Греховода (автор, 05.11: «нужно один раз
        /// КОНКРЕТНО, на сто процентов понятно показать AOS»): один приказ, суд души —
        /// и пробуждение в лагере (сон сам грузит лагерь, когда кончится). До 07.11 новая
        /// игра начиналась в лагере, а в сон вела строка меню паузы — новичок мог так
        /// и не увидеть, что воины решают сами. Продолжить запись — сразу в лагерь.
        /// Только дверь лагеря: у полигона склепа своя дверь, и сна перед ним нет.
        /// </summary>
        private void Begin(bool commitment, bool dream)
        {
            if (SaveSystem.Arriving) return;
            var mode = Object.FindFirstObjectByType<GameModeSettings>();

            // Через настройку, а не через правило напрямую: выбор обязан
            // пережить запуск, а помнит его она.
            if (mode != null) mode.Choose(commitment);
            else Commitment.Set(commitment);

            Hide();
            GamePauseController.Instance?.Resume();

            if (dream && gameObject.scene.name == "Prologue_Camp" && Application.CanStreamedLevelBeLoaded(Dream))
            {
                // Clock starts at the player's click and includes scene loading.
                Sinbinder.Gameplay.DreamTutorialDirector.BeginFirstFiveTrace();
                Debug.Log("[ДВЕРЬ] Новая игра — со сна Греховода.");
                UnityEngine.SceneManagement.SceneManager.LoadScene(Dream);
            }
        }

        private void Continue(string slot)
        {
            var save = SaveSystem.Read(SaveSystem.PathOf(slot));

            // Режим лежит в самом файле, поэтому его здесь не спрашивают:
            // снимок ответственной игры не имеет права открыться свободной.
            if (!SaveSystem.ReturnTo(save))
            {
                Say(Loc.T("Эта запись не от нынешней игры."));
                return;
            }

            Hide();
            GamePauseController.Instance?.Resume();
        }

        private void Draw()
        {
            foreach (var go in _spawned) if (go != null) Destroy(go);
            _spawned.Clear();

            if (_title != null)
                _title.text = Loc.T("Греху всё равно, чьё это тело.");

            float y = 0f;

            // Язык — первым (автор, 23 октября: «Сделай выбор языка в начале
            // игры»): от него зависит всё дальше, и надпись над лагерем тоже —
            // «Греховод» или «Sinbinder» (OpeningReveal). Названия — на самих
            // языках: свой узнают, не читая чужого. Щелчок — следующий язык,
            // и дверь тут же перерисовывается на нём.
            _spawned.Add(Row(y, Languages(),
                Loc.F("Язык игры — щелчок, чтобы сменить. Сейчас: {0}.", LocSetup.CurrentName()),
                () => { LocSetup.Cycle(); Draw(); }));
            y -= RowHeight * 1.2f;

            // Сначала продолжить: игрок, у которого есть незаконченная
            // партия, пришёл за ней, а не выбирать режим заново.
            foreach (var slot in new[] { SaveSystem.Bound, SaveSystem.Quick })
            {
                var save = SaveSystem.Read(SaveSystem.PathOf(slot));
                if (save == null) continue;

                var where = slot;
                string what = string.IsNullOrEmpty(save.Label) ? Loc.T("Запись") : save.Label;
                string how = save.Commitment
                    ? Loc.T("с обязательством — переиграть нельзя")
                    : Loc.T("свободно");

                _spawned.Add(Row(y, Loc.T("Продолжить"), $"{what} · {how}",
                                 () => Continue(where)));
                y -= RowHeight;
            }

            if (y < 0f) y -= RowHeight * 0.4f;

            _spawned.Add(Row(y, Loc.T("Начать заново"),
                Commitment.Describe(false), () => Begin(false)));
            y -= RowHeight;

            _spawned.Add(Row(y, Loc.T("Начать заново, взяв обязательство"),
                Commitment.Describe(true), () => Begin(true)));
            y -= RowHeight * 1.3f;

            // Объяснение, а не предупреждение. Режим с обязательством —
            // не «сложнее», а тот, в котором игра работает как задумана,
            // и сказать это надо до выбора, а не после.
            _spawned.Add(Row(y, "",
                Loc.T("Воины здесь спорят и отказываются. Если отказ можно "
              + "переиграть, он ничего не стоит — и весь спор становится "
              + "помехой, которую обходят клавишей."), null));
        }

        /// <summary>«Русский · English» — все языки меню, каждый на себе самом.</summary>
        private static string Languages()
        {
            var names = new List<string>();
            foreach (var l in LocSetup.Languages) names.Add(l.Name);
            return string.Join("  ·  ", names);
        }

        private static void Say(string line)
            => Object.FindFirstObjectByType<BattleLogUI>()?.Write(line);

        private const float RowHeight = 92f;

        private GameObject Row(float y, string title, string second, System.Action onClick)
        {
            var go = new GameObject(string.IsNullOrEmpty(title) ? "Пояснение" : title,
                                    typeof(RectTransform));
            go.transform.SetParent(_rows, false);

            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, RowHeight - 8f);
            rt.anchoredPosition = new Vector2(0f, y);

            var plate = go.AddComponent<Image>();
            plate.color = new Color(0.10f, 0.09f, 0.08f, onClick == null ? 0f : 0.88f);

            if (onClick != null)
            {
                var button = go.AddComponent<Button>();
                button.targetGraphic = plate;
                button.onClick.AddListener(() => onClick());
            }

            if (!string.IsNullOrEmpty(title)) Label(rt, title, 30, -10f, true);
            Label(rt, second, 21, string.IsNullOrEmpty(title) ? -8f : -48f, false);

            return go;
        }

        private void Label(RectTransform parent, string text, int size, float y, bool bright)
        {
            var go = new GameObject("Строка", typeof(RectTransform));
            go.transform.SetParent(parent, false);

            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.offsetMin = new Vector2(22f, 0f);
            rt.offsetMax = new Vector2(-22f, 0f);
            rt.sizeDelta = new Vector2(rt.sizeDelta.x, 72f);
            rt.anchoredPosition = new Vector2(22f, y);

            var label = go.AddComponent<Text>();
            label.font = _font;
            label.fontSize = size;
            label.alignment = TextAnchor.UpperLeft;
            label.color = bright
                ? new Color(0.93f, 0.91f, 0.87f)
                : new Color(0.62f, 0.59f, 0.55f);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            label.text = text;
        }
    }
}
