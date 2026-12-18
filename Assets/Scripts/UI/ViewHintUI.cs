// Assets/Scripts/UI/ViewHintUI.cs
// Перевод: текст через Loc
using UnityEngine;
using UnityEngine.UI;
using Sinbinder.Core;
using Sinbinder.Gameplay;

namespace Sinbinder.UI
{
    /// <summary>
    /// Тихая строка о виде сверху. Автор, 26 октября: «при выходе Греховода
    /// из палатки и переходе в тактический вид — должно аккуратно появиться тихая
    /// подсказка о переключении вида, может даже с советом осмотреть лагерь
    /// на секреты».
    ///
    /// Один раз: в первый миг, когда камера после шатра встала сверху
    /// (<see cref="RTS_Camera.FirstPersonNow"/> сменилось на «нет»). Тихо — не
    /// прилетает из центра, как разовые подсказки (<see cref="HintArrival"/>),
    /// а проявляется вверху по центру, стоит и гаснет: это не правило, без
    /// которого игра не пойдёт, а приглашение. Ждёт, пока идёт сцена или урок.
    /// Собирает себя сама — сцены пересобирать не нужно.
    /// </summary>
    public class ViewHintUI : MonoBehaviour
    {
        private static readonly string Line =
            Loc.N("Вид сверху. {0} — снова глазами Греховода. Осмотрите лагерь: в нём есть что найти.");

        private const float VisibleSeconds = 7.3f;  // прежние FadeIn + Hold

        public static bool Shown { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Rearm() => Shown = false;

        /// <summary>Новая игра: строка о виде сверху — снова.</summary>
        public static void Forget() => Shown = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (Shown || Object.FindFirstObjectByType<ViewHintUI>() != null) return;
            new GameObject("Подсказка вида").AddComponent<ViewHintUI>();
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= Again;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += Again;
        }

        private static void Again(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m)
        {
            if (!Shown && Object.FindFirstObjectByType<ViewHintUI>() == null)
                new GameObject("Подсказка вида").AddComponent<ViewHintUI>();
        }

        private bool _wasEyes, _pending;
        private float _visible;

        void OnEnable()
        {
            Controls.Changed += Refresh;
            Loc.Changed += Refresh;
            Refresh();
        }

        void OnDisable()
        {
            Controls.Changed -= Refresh;
            Loc.Changed -= Refresh;
        }

        void Update()
        {
            // This is a camp invitation, not a generic camera-mode hint.
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "Prologue_Camp"
                || DreamTutorialDirector.Instance != null)
            {
                _wasEyes = _pending = false;
                _visible = 0f;
                Lesson.Unhint(this);
                return;
            }

            if (Shown) { Lesson.Unhint(this); Destroy(gameObject); return; }
            var cam = Camera.main != null ? Camera.main.GetComponent<RTS_Camera>() : null;
            if (cam == null)
            {
                _wasEyes = false;
                Lesson.Unhint(this);
                return;
            }
            if (cam.FirstPersonNow)
            {
                _wasEyes = true;
                // Уже прочёл строку и сам переключился — повторять не нужно.
                if (_visible > 0f) Finish();
                else Lesson.Unhint(this);
                return;
            }

            // Переход часто бывает под открытием. Помним его до свободной плашки.
            if (_wasEyes) _pending = true;
            _wasEyes = false;
            if (!_pending || OpeningReveal.Busy || Lesson.Holding || GamePauseController.Stopped
                || Modal.Any || SoulCourt.Sitting
                || (Letterbox.Instance != null && Letterbox.Instance.Covering)) return;

            if (!ReferenceEquals(Lesson.HintOwner, this))
            {
                Show();
                return;
            }

            // Запрос не значит показ: пауза, другой урок или порядок Update
            // могут убрать строку прежде, чем Lesson успеет её нарисовать.
            if (!Lesson.HintPresented(this)) return;
            if (_visible == 0f) Debug.Log("[ПОДСКАЗКА] вид сверху: строка о Tab и секретах лагеря.");
            _visible += Time.unscaledDeltaTime;
            if (_visible >= VisibleSeconds) Finish();
        }

        private void Show()
        {
            var owner = Lesson.HintOwner;
            // Только для пары Tab/WASD: Tab получает краткий показ, а WASD
            // вернётся сразу после. Другие подсказки не перебиваем.
            if (owner != null && !(owner is MovementHintUI)) return;
            var (key, words) = Prompt();
            Lesson.Hint(this, key, words);
        }

        // Рамку Lesson сам переназначит из исходного токена; в середине фразы
        // общей эвристике Controls не на что опираться, поэтому берём клавишу явно.
        private static (string key, string words) Prompt()
            => (Controls.Name(Controls.Default(Act.View)), Loc.F(Line, Controls.Name(Act.View)));

        private void Refresh()
        {
            if (!ReferenceEquals(Lesson.HintOwner, this)) return;
            var (key, words) = Prompt();
            Lesson.RefreshHint(this, key, words);
        }

        private void Finish()
        {
            Shown = true;
            Lesson.Unhint(this);
            Destroy(gameObject);
        }

        void OnDestroy() => Lesson.Unhint(this);
    }
}
