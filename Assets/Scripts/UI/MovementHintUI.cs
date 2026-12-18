// Assets/Scripts/UI/MovementHintUI.cs
// Перевод: текст через Loc
using UnityEngine;
using UnityEngine.UI;

using Sinbinder.Core;
namespace Sinbinder.UI
{
    /// <summary>
    /// Подсказка «как ходить». Сцена 1 пролога (docs/09-PROLOGUE.md §4):
    /// «Если игрок не двигается десять секунд, всплывает подсказка WASD».
    ///
    /// До сих пор это была строчка сценария и ничего больше. Пока лагерь
    /// был витриной, ею можно было пренебречь; теперь нельзя. Совет
    /// открывается подходом к столу, сундук — подходом к сундуку, и игрок,
    /// не знающий, что камера ходит, заперт в первой же сцене навсегда:
    /// вокруг него лагерь, в котором всё работает и ничего не происходит.
    ///
    /// Показывается один раз за пролог. Научившемуся ходить незачем
    /// напоминать об этом в каждой сцене — это раздражает ровно тех,
    /// кому подсказка уже не нужна.
    ///
    /// Буквы, а не цифры: правило «игрок не видит цифр» касается и
    /// подсказок, поэтому здесь «десять секунд» нигде не написано.
    /// </summary>
    public class MovementHintUI : MonoBehaviour
    {
        [SerializeField] private GameObject _panel;
        [SerializeField] private Text _text;

        [Tooltip("Сколько ждать неподвижности, прежде чем подсказать.")]
        [SerializeField] private float _afterSeconds = 10f;

        [Tooltip("Насколько сдвинуться, чтобы это считалось движением. "
               + "Камера дрожит на сглаживании, и ноль здесь не годится.")]
        [SerializeField] private float _moved = 0.25f;

        // Строки — в коде, а не в сцене: сериализованная строка держала старый
        // текст до пересборки сцен, и правка по таблице (47-TEXTS §5) до игры
        // не доходила.

        /// <summary>Глазами Греховода: W, A, S, D ведут его (47-TEXTS §5, п. 1).</summary>
        private static readonly string Eyes =
            Loc.N("W, A, S, D — идти. Мышь — оглядеться.");

        /// <summary>Сверху: W, A, S, D ведут камеру, Греховода — правая кнопка (§5, п. 2).</summary>
        private static readonly string FromAbove =
            Loc.N("Щёлкните по Греховоду, затем правой кнопкой по земле — он пойдёт туда.");

        /// <summary>
        /// Показывали ли уже. Статично и переживает смену сцен: подсказка
        /// одна на пролог, а не одна на сцену.
        /// </summary>
        public static bool Shown { get; private set; }

        // Actual player movement remains known after stopping or switching the camera.
        public static bool HasMoved { get; private set; }

        /// <summary>Забыть подсказку. Начало пролога.</summary>
        public static void Forget()
        {
            Shown = false;
            HasMoved = false;
        }

        private Transform _eye;
        private Vector3 _wasAt;
        private float _still;
        private bool _showing;

        void Start()
        {
            if (_panel != null) _panel.SetActive(false);

            // Следим за Греховодом, а не за камерой: ходит теперь он.
            // Пока тела не было, «сдвинулся» значило «повёл видом», и
            // подсказка гасла от одного движения мыши к краю экрана —
            // то есть ровно тогда, когда игрок ещё ничего не понял.
            if (Gameplay.SinbinderPlayer.Exists)
            {
                _eye = Gameplay.SinbinderPlayer.Instance.transform;
                _wasAt = _eye.position;
                return;
            }

            var cam = Camera.main;
            if (cam == null)
            {
                // Камеры нет — следить не за чем. Молчать об этом нельзя:
                // подсказка не появится, и никто не поймёт почему.
                Debug.LogWarning("[ПОДСКАЗКА] Камеры в сцене нет: "
                               + "неподвижность отслеживать не по чему.");
                enabled = false;
                return;
            }

            // Камера может быть неподвижной по замыслу сцены. Подсказать
            // «W, A, S, D» там значит соврать: игрок нажмёт и решит,
            // что игра сломана. Молча выключаемся — это не ошибка.
            if (cam.GetComponent<Gameplay.RTS_Camera>() == null) { enabled = false; return; }

            _eye = cam.transform;
            _wasAt = _eye.position;

            if (_text != null) _text.text = Loc.T(Eyes);
        }

        void Update()
        {
            if (Shown && !_showing) { enabled = false; return; }
            // Камеру сменили (поле «Перетягивания» ставит свою): следить не за чем.
            if (_eye == null) { enabled = false; return; }

            float went = Vector3.Distance(_eye.position, _wasAt);

            if (went >= _moved)
            {
                _wasAt = _eye.position;
                _still = 0f;
                var player = Gameplay.SinbinderPlayer.Instance;
                // A fallback camera, a reveal or a dream transition is not a player step.
                if (player != null && _eye == player.transform
                    && !Gameplay.OpeningReveal.Busy
                    && Gameplay.DreamTutorialDirector.Instance == null
                    && !(Letterbox.Instance != null && Letterbox.Instance.Covering)
                    && !(Core.GamePauseController.Instance != null
                         && Core.GamePauseController.Instance.IsPaused))
                    HasMoved = true;

                // Пошёл — значит понял. Больше не напоминаем.
                if (_showing) { Hide(); Shown = true; enabled = false; }
                return;
            }

            if (_showing)
            {
                // Refresh the real Lesson plate, not the retired scene Text.
                // Another hint may own the plate; do not take it back every frame.
                var (key, words) = Line();
                Gameplay.Lesson.RefreshHint(this, key, words);
                return;
            }

            // Реальное время: заставка доли 0 держит игру на паузе,
            // и отсчитывать неподвижность под ней было бы нечестно —
            // игрок в этот момент читает, а не бездействует.
            if (Core.GamePauseController.Instance != null
                && Core.GamePauseController.Instance.IsPaused) return;

            _still += Time.unscaledDeltaTime;
            if (_still < _afterSeconds) return;

            Show();
        }

        /// <summary>
        /// Строка под нынешний вид. Лагерь открывается сверху, и там W, A,
        /// S, D ведут камеру: подсказка «W, A, S, D — идти» до 24 сентября
        /// посылала игрока водить камеру, пока первый шаг пролога ждал,
        /// что Греховод отойдёт от палатки. Вид меняется клавишей, поэтому
        /// строка выбирается в миг показа, а не при старте.
        /// </summary>
        private (string key, string words) Line()
        {
            var view = Object.FindFirstObjectByType<Gameplay.RTS_Camera>();
            bool fromAbove = Gameplay.SinbinderPlayer.Exists && view != null && !view.FirstPersonNow;
            return fromAbove ? (Loc.T("ПКМ"), Loc.T(FromAbove)) : ("WASD", Loc.T(Eyes));
        }

        /// <summary>
        /// На плашке урока — клавиша в рамке и слова, как во сне (автор, 17.11). Панель сцены
        /// больше не показывается.
        /// </summary>
        private void Show()
        {
            _showing = true;
            var (key, words) = Line();
            Gameplay.Lesson.Hint(this, key, words);
        }

        private void Hide()
        {
            _showing = false;
            if (_panel != null) _panel.SetActive(false);
            Gameplay.Lesson.Unhint(this);
        }

        void OnDisable() => Gameplay.Lesson.Unhint(this);
    }
}
