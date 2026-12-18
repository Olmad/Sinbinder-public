// Assets/Scripts/UI/HarvestHintUI.cs
// Перевод: текст через Loc
using UnityEngine;
using UnityEngine.UI;
using Sinbinder.Gameplay;

using Sinbinder.Core;
namespace Sinbinder.UI
{
    /// <summary>
    /// Подсказка о жатве. Сцена 4 пролога: «здесь же обучение жатве душ
    /// и связыванию» (docs/09-PROLOGUE.md §4).
    ///
    /// Появляется в тот единственный миг, когда она осмысленна, — когда
    /// на поле есть угасающая душа. До этого «нажмите E» ничего не значит,
    /// после — уже поздно.
    ///
    /// Раньше эту работу делал OnGUI на каждом своём воине сразу, и текст
    /// был «доступно: N» — то есть игроку показывалась цифра, чего в этой
    /// игре не бывает нигде (00-GDD.md §7). Здесь цифр нет, и подсказка
    /// одна на сцену.
    ///
    /// Вторая строка — и есть урок. Она говорит не «нажмите», а «спешите»:
    /// цена промедления в <see cref="Core.SoulDecay"/> расписана подробно,
    /// и игрок должен узнать о ней до того, как заплатит.
    /// </summary>
    public class HarvestHintUI : MonoBehaviour
    {
        [SerializeField] private GameObject _panel;
        [SerializeField] private Text _text;

        /// <summary>
        /// Что говорит подсказка. Строка — в коде, а не в поле сцены: сцены
        /// строит DemoSceneBuilder, и сериализованное поле запоминало текст
        /// на миг сборки. Так подсказка обещала «потом R — чтобы вложить её
        /// в тело» и после того, как R стала перекладывать между рукой
        /// и сумой (<see cref="SatchelHands"/>), а связывание ушло
        /// в мастерскую склепа, которой в демо нет. Жатва же кладёт душу
        /// прямо в пустую банку (<see cref="SoulHarvester"/>) — это и сказано.
        /// </summary>
        public static string Line => Loc.F("Подойдите и нажмите {0}, чтобы забрать душу в банку. Чем дольше "
            + "она гаснет, тем меньше от неё останется.", Controls.Name(Act.Harvest));

        [Tooltip("Сколько держать подсказку на экране.")]
        [SerializeField] private float _holdSeconds = 8f;

        /// <summary>Показывали ли уже. Один раз за пролог, как и «как ходить».</summary>
        public static bool Shown { get; private set; }

        /// <summary>Забыть подсказку. Начало пролога.</summary>
        public static void Forget() => Shown = false;

        private float _hideAt = -1f;

        /// <summary>
        /// «Подойдите» — к чему, видно меткой над ближней гаснущей душой (автор, 06.11:
        /// «если есть конкретное место — показывать стрелкой как выход из лагеря»).
        /// </summary>
        private PlaceMarker _marker;

        void OnEnable()
        {
            Controls.Changed += RefreshLine;
            Loc.Changed += RefreshLine;
        }

        void OnDisable()
        {
            Controls.Changed -= RefreshLine;
            Loc.Changed -= RefreshLine;
        }

        private void RefreshLine()
        {
            if (_hideAt > 0f && _text != null) _text.text = Line;
        }

        void Start()
        {
            if (_panel != null) _panel.SetActive(false);

            if (SoulManager.Instance == null)
                Debug.LogWarning("[ПОДСКАЗКА] SoulManager в сцене нет: "
                               + "о жатве рассказать будет нечем.");
        }

        void Update()
        {
            if (_hideAt > 0f)
            {
                // Реальное время: панели пролога останавливают игру,
                // а подсказка обязана дочитываться и на паузе.
                // Встал круг обучения — у него своя плашка, две разом не читаются.
                if (Time.unscaledTime >= _hideAt || Lesson.Holding) Hide();
                return;
            }

            if (Shown) { enabled = false; return; }

            // Во сне жатву учит свой круг; души убийц после боя гаснут, пока идёт
            // проверка тем же приказом, и подсказка про банку вставала под её
            // плашкой (кадр «сон — весы до приказа», 06.11).
            if (DreamTutorialDirector.Instance != null) return;

            var souls = SoulManager.Instance;
            if (souls == null || souls.FadingCount == 0) return;

            // Первую душу объясняет урок стоп-кадром (docs/36-LESSONS.md):
            // подсказка ждёт второй — та уже гаснет, пока игрок идёт.
            if (Lesson.Holding || Lesson.Owes(LessonKind.Harvest)) return;

            Show();
        }

        private void Show()
        {
            Shown = true;
            _hideAt = Time.unscaledTime + _holdSeconds;

            // Читаем язык и назначение при показе; открытая подсказка также следит за их сменой.
            RefreshLine();
            if (_panel != null) _panel.SetActive(true);

            if (_marker == null)
            {
                var root = new GameObject("Метка души");
                root.transform.SetParent(transform, false);
                _marker = PlaceMarker.On(root, new Color(0.78f, 0.92f, 0.96f));
            }
            _marker.Aim(Loc.T("Душа"), NearestSoul, 2.2f);
        }

        /// <summary>Над ближней к Греховоду гаснущей душой; нет таких — места нет.</summary>
        private static Vector3? NearestSoul()
        {
            var souls = SoulManager.Instance;
            if (souls == null) return null;
            FadingSoul best = null;
            float far = float.MaxValue;
            foreach (var s in souls.GetAllFadingSouls())
            {
                if (s == null) continue;
                float d = SinbinderPlayer.Exists ? CampFocus.GroundDistance(SinbinderPlayer.Where, s.Position) : 0f;
                if (d < far) { far = d; best = s; }
            }
            return best != null ? best.Position + Vector3.up * 1.4f : (Vector3?)null;
        }

        private void Hide()
        {
            _hideAt = -1f;
            if (_panel != null) _panel.SetActive(false);
            if (_marker != null) _marker.Clear();
            enabled = false;
        }
    }
}
