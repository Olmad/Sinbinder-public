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
    /// Подсказки ходьбы и камеры независимы. Каждое управление нужно
    /// освоить один раз за пролог, даже если игрок сначала сменил вид.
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
            Loc.N("Камера. ПКМ по земле — приказ выбранному Греховоду.");

        // Помним освоенное управление между сценами, независимо для каждого вида.
        private static bool _walkingLearned;
        private static bool _tacticalLearned;

        public static bool Shown => _walkingLearned || _tacticalLearned;

        // Actual player movement remains known after stopping or switching the camera.
        public static bool HasMoved { get; private set; }

        /// <summary>Забыть подсказку. Начало пролога.</summary>
        public static void Forget()
        {
            _walkingLearned = _tacticalLearned = false;
            HasMoved = false;
        }

        private Transform _eye;
        private Vector3 _wasAt;
        private float _still;
        private bool _showing;
        private bool _trackingTactical;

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
            // Камеру сменили (поле «Перетягивания» ставит свою): следить не за чем.
            if (_eye == null) { enabled = false; return; }

            bool tactical = TacticalView();
            var cam = Camera.main;
            Transform target = tactical && cam != null ? cam.transform
                : Gameplay.SinbinderPlayer.Exists ? Gameplay.SinbinderPlayer.Instance.transform : _eye;
            if (target != _eye || tactical != _trackingTactical)
            {
                if (tactical != _trackingTactical && _showing) Hide();
                _eye = target;
                _trackingTactical = tactical;
                _wasAt = _eye.position;
                _still = 0f;
            }

            // Не выключаем компонент после освоения одного вида: Tab может
            // переключить на другой, у которого своя подсказка и свой таймер.
            if (tactical ? _tacticalLearned : _walkingLearned) return;

            // Tab мог занять эту же плашку. После него можно показать WASD снова,
            // но нельзя вернуть подсказку силой поверх чужой.
            if (_showing && !ReferenceEquals(Gameplay.Lesson.HintOwner, this)) _showing = false;

            // Сдвиг камеры от края экрана или катсцены не доказывает знание WASD.
            // Владение плашкой не означает показ: её может закрыть урок или суд.
            if (tactical && _showing && Gameplay.Lesson.HintPresented(this) &&
                (Controls.Held(Act.Forward) || Controls.Held(Act.Back) ||
                 Controls.Held(Act.Left) || Controls.Held(Act.Right)) &&
                !Gameplay.OpeningReveal.Busy && !Gameplay.DreamTutorialDirector.InputLocked &&
                (Core.GamePauseController.Instance == null || !Core.GamePauseController.Instance.IsPaused) &&
                !Modal.Any)
            {
                _tacticalLearned = true;
                Hide();
                return;
            }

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
                if (!tactical)
                {
                    if (_showing)
                    {
                        _walkingLearned = true;
                        Hide();
                    }
                    return;
                }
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
            if (Gameplay.OpeningReveal.Busy || Gameplay.DreamTutorialDirector.InputLocked) return;
            if (!tactical && _still < _afterSeconds) return;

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
            return ("WASD", Loc.T(TacticalView() ? FromAbove : Eyes));
        }

        private static bool TacticalView()
        {
            var cam = Camera.main;
            return cam != null && cam.TryGetComponent<Gameplay.RTS_Camera>(out var view)
                   && !view.FirstPersonNow;
        }

        /// <summary>
        /// На плашке урока — клавиша в рамке и слова, как во сне (автор, 17.11). Панель сцены
        /// больше не показывается.
        /// </summary>
        private void Show()
        {
            if (Gameplay.Lesson.HintOwner != null) return;
            var (key, words) = Line();
            Gameplay.Lesson.Hint(this, key, words);
            _showing = ReferenceEquals(Gameplay.Lesson.HintOwner, this);
        }

        private void Hide()
        {
            _showing = false;
            if (_panel != null) _panel.SetActive(false);
            Gameplay.Lesson.Unhint(this);
        }

        void OnDisable()
        {
            _showing = false;
            Gameplay.Lesson.Unhint(this);
        }
    }
}
