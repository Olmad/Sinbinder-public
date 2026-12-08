// Assets/Scripts/UI/CommandHintUI.cs
// Перевод: текст через Loc
using UnityEngine;
using UnityEngine.UI;

using Sinbinder.Core;
namespace Sinbinder.UI
{
    /// <summary>
    /// Вторая ступень обучения: приказывать.
    ///
    /// Первая («как ходить») учила двигаться, третья — жать души.
    /// Между ними зияла дыра: <b>нигде не сказано, что воинам можно
    /// приказывать вообще.</b> А это не одна из механик, это главная:
    /// вся игра — «отдай приказ и посмотри, послушают ли». Игрок,
    /// не отдавший ни одного приказа, не увидит ни одного отказа,
    /// то есть не увидит игры.
    ///
    /// Появляется, только если приказа всё ещё не было, и гаснет
    /// на первом же — не по времени, а по делу: научившемуся подсказка
    /// не показывается вовсе.
    ///
    /// Ждёт, пока игрок научится ходить: две подсказки разом читаются
    /// как список требований, а не как урок. Порядок тот же, в каком
    /// они нужны — сначала дойти до отряда, потом им командовать.
    /// </summary>
    public class CommandHintUI : MonoBehaviour
    {
        [SerializeField] private GameObject _panel;
        [SerializeField] private Text _text;

        [Tooltip("Сколько ждать после того, как игрок пошёл, прежде чем "
               + "подсказать про приказы.")]
        [SerializeField] private float _afterSeconds = 6f;

        // В коде, а не в сцене — как у подсказки движения (47-TEXTS §5, п. 3).
        private static readonly string Line =
            Loc.N("Выберите воина и нажмите ПКМ по земле, чтобы приказать идти. Воин может отказаться.");

        /// <summary>
        /// Показывали ли уже. Как и у подсказки движения — одна на пролог,
        /// а не одна на сцену.
        /// </summary>
        public static bool Shown { get; private set; }

        /// <summary>Отдавал ли игрок хоть один приказ за пролог.</summary>
        public static bool Ordered { get; private set; }

        /// <summary>Забыть обучение. Начало пролога.</summary>
        public static void Forget()
        {
            Shown = false;
            Ordered = false;
        }

        private float _waited;
        private bool _showing;

        void OnEnable()
        {
            Gameplay.SelectionManager.OnPlayerOrder += Noticed;
        }

        void OnDisable()
        {
            Gameplay.SelectionManager.OnPlayerOrder -= Noticed;
            Gameplay.Lesson.Unhint(this);
        }

        void Start()
        {
            if (_panel != null) _panel.SetActive(false);

            if (Shown || Ordered) { enabled = false; return; }
        }

        void Update()
        {
            if (Ordered) { Hide(); return; }

            // Щелчки по воинам — дело вида сверху. От первого лица (и пока идёт
            // открытие) строка не к месту: автор видел её в шатре над пешкой
            // (скриншоты 21.10). Прячем на это время, не забывая урок.
            // И не поверх кино: наезд камеры снимает «первое лицо», и панель
            // включалась заново посреди мига, мимо полос (кадры 05.11).
            // Во сне — свои уроки (кольцо Lesson.Guide: «ЛКМ — выделить», «X — отступить»): общая
            // строка «он пойдёт туда» спорила с ними посреди мига с убийцами (кадры 17.11).
            bool fit = !Gameplay.OpeningReveal.Busy && !FirstPerson()
                       && !(Letterbox.Instance != null && Letterbox.Instance.Covering)
                       && Gameplay.DreamTutorialDirector.Instance == null;
            if (_showing) { if (fit) Plate(); else Gameplay.Lesson.Unhint(this); }
            if (!fit) return;

            // Пока не пошёл — молчим: первый урок ещё не сдан.
            if (!MovementHintUI.Shown && !Walking()) return;

            _waited += Time.deltaTime;
            if (_waited < _afterSeconds) return;

            Show();
        }

        /// <summary>
        /// Идёт ли Греховод прямо сейчас. Нужно на случай, когда игрок
        /// пошёл сам, не дождавшись первой подсказки: тогда она никогда
        /// не показывалась, и ждать её было бы вечно.
        /// </summary>
        private bool Walking()
        {
            var player = Gameplay.SinbinderPlayer.Instance;
            if (player == null) return false;

            var walk = player.GetComponent<Gameplay.PlayerWalk>();
            return walk != null && walk.Walking;
        }

        private static bool FirstPerson()
        {
            var cam = Camera.main;
            var view = cam != null ? cam.GetComponent<Gameplay.RTS_Camera>() : null;
            return view != null && view.FirstPersonNow;
        }

        private void Show()
        {
            if (_showing) return;
            _showing = true;
            Shown = true;
            Plate();
        }

        /// <summary>
        /// На плашке урока — клавиша в рамке и слова, как во сне (автор, 17.11: «в лагере и
        /// в сне обучение и плашки с заданиями отличаются»). Панель сцены больше не показывается.
        /// Строка — в миг показа: язык могли сменить в меню после начала сцены.
        /// </summary>
        private void Plate() => Gameplay.Lesson.Hint(this, Loc.T("ПКМ"), Loc.T(Line));

        private void Hide()
        {
            if (_panel != null) _panel.SetActive(false);
            Gameplay.Lesson.Unhint(this);
            _showing = false;
            enabled = false;
        }

        /// <summary>
        /// Приказ отдан — урок сдан. Подписка статическая, поэтому ловит
        /// приказ любого рода: идти, держать, обороняться.
        /// </summary>
        private void Noticed(Gameplay.CommandKind kind, int count)
        {
            Ordered = true;
            Hide();
        }
    }
}
