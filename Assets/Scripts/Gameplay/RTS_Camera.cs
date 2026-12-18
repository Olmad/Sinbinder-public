// Перевод: текст через Loc
using System.Collections;
using UnityEngine;

namespace Sinbinder.Gameplay
{
    /// <summary>
    /// Два взгляда, и у каждого свои руки.
    ///
    /// Прежняя пара — «тактический» и «за плечом» — управлялась одинаково:
    /// краем экрана. Это не жанр ни одной из двух игр, которыми она
    /// притворяется. В стратегии камеру водят клавишами и смотрят почти
    /// отвесно; в игре от первого лица мышь вертит головой, а курсора
    /// на экране нет вовсе. Смешение давало худшее от обоих: в бою камера
    /// уезжала от края экрана сама, а в склепе повернуться можно было
    /// только уводом мыши в угол.
    ///
    /// Теперь режимы разведены до конца, вплоть до курсора.
    /// </summary>
    public class RTS_Camera : MonoBehaviour
    {
        public enum CameraView
        {
            /// <summary>Почти отвесно сверху. WASD водит камеру, курсор свободен.</summary>
            Tactical = 0,

            /// <summary>Глазами героя. Мышь вертит голову, курсор захвачен.</summary>
            FirstPerson = 1,
        }

        [Tooltip("С какого взгляда начинается сцена. Склеп — от первого лица, бой — тактический.")]
        [SerializeField] private CameraView _mode = CameraView.Tactical;

        [SerializeField] private KeyCode _switchKey = KeyCode.Tab;

        /// <summary>Tab — камера; V — Командир/Воин только в первом лице.</summary>
        public KeyCode SwitchKey => Sinbinder.Core.Controls.Key(Sinbinder.Core.Act.View);

        public enum FirstPersonRole { Commander, Warrior }
        [SerializeField] private FirstPersonRole _role = FirstPersonRole.Commander;
        public FirstPersonRole Role => _role;
        public bool WarriorModeNow => FirstPersonNow && _role == FirstPersonRole.Warrior;
        public bool CommanderModeNow => FirstPersonNow && _role == FirstPersonRole.Commander;

        // После переключения сначала отпустить обе кнопки. Чужой зажатый
        // клик не должен стать ударом, блоком или приказом после смены режима.
        private bool _mouseLatched = true;
        private bool _hasFocus = true;
        private int _lastChangeFrame = -1;
        private int _lastReleasedFrame = -1;
        public bool MouseActionsReady
        {
            get
            {
                if (!_hasFocus || Sinbinder.Core.Controls.Down(Sinbinder.Core.Act.View) ||
                    (FirstPersonNow && Sinbinder.Core.Controls.Down(Sinbinder.Core.Act.Role)) ||
                    Time.frameCount == _lastChangeFrame) return false;

                // Несколько компонентов читают это свойство за один кадр.
                // Результат должен быть ОДИНАКОВЫМ для всех читателей,
                // даже если именно первый запрос увидел отпускание мыши.
                if (_mouseLatched)
                {
                    if (Input.GetMouseButton(0) || Input.GetMouseButton(1)) return false;
                    _mouseLatched = false;
                    _lastReleasedFrame = Time.frameCount;
                }
                return Time.frameCount > _lastReleasedFrame;
            }
        }

        private void LatchMouse()
        {
            _mouseLatched = true;
            _lastChangeFrame = Time.frameCount;
        }

        // Суд полностью вернул камеру и снял именно свою паузу. Не ждём
        // пустого кадра, если руки уже свободны, но этот кадр ещё принадлежит Суду.
        internal void ReturnMouseAfterCourt()
        {
            LatchMouse();
            if (_hasFocus && !Input.GetMouseButton(0) && !Input.GetMouseButton(1))
                _mouseLatched = false;
        }

        public void SwitchRole()
        {
            if (!FirstPersonNow) return;
            _role = _role == FirstPersonRole.Commander
                ? FirstPersonRole.Warrior : FirstPersonRole.Commander;
            SelectionManager.Instance?.StopAiming();
            LatchMouse();
            _fullRoleGuideUntil = Time.unscaledTime + 7f;
            // Смена V не меняет камеру, но меняет ЛКМ/ПКМ.
            Object.FindFirstObjectByType<UI.BattleLogUI>()?.Write(_role == FirstPersonRole.Warrior
                ? Core.Loc.T("Воин: ЛКМ — удар, ПКМ — блок. V — снова Командир.")
                : Core.Loc.T("Командир: мышь отдаёт приказы. V — Воин."));
        }

        [Header("Первое лицо")]
        [Tooltip("Высота глаз над ногами.")]
        [SerializeField] private float _eyeHeight = 1.65f;

        [Tooltip("Чувствительность мыши, градусов на единицу оси.")]
        [SerializeField] private float _mouseSensitivity = 2.2f;

        [Tooltip("Насколько можно задрать и опустить взгляд, градусов.")]
        [SerializeField] private float _pitchLimit = 82f;

        [Header("Тактический")]
        [Tooltip("Наклон. Девяносто — строго вниз; чуть меньше оставляет "
               + "тени и высоту читаемыми.")]
        //
        // 21 октября: 84° → 70° (62° — камера уезжала за шатёр Греховода). Автор: «Может сделать тактическую камеру
        // больше под углом?» Почти отвесно люди сверху были точками
        // и кольцами — кто есть кто, не разобрать (отзыв игрока 19.10, п. 2);
        // под углом видны силуэты. Камера над точкой — со сдвигом назад
        // (Over), иначе герой уезжал бы к нижнему краю кадра.
        [SerializeField] private float _tacticalPitch = 70f;

        [Tooltip("Высота над землёй, когда возвращаемся из первого лица.")]
        [SerializeField] private float _tacticalHeight = 22f;

        [SerializeField] private float _moveSpeed = 20f;
        [SerializeField] private float _scrollSpeed = 500f;
        [SerializeField] private float _edgeScrollSize = 20f;
        [SerializeField] private float _minZoom = 5f;
        [SerializeField] private float _maxZoom = 30f;

        private Camera _cam;
        private Vector3 _targetPosition;
        private float _targetZoom;

        private float _yaw;
        private float _pitch;

        /// <summary>Поворот, которым сцена поставила камеру: север сверху. Кран возвращает к нему.</summary>
        private float _homeYaw;

        /// <summary>Идёт кран (<see cref="Crane"/>): клавиши и мышь камеру не водят.</summary>
        private bool _craning;

        /// <summary>Виден ли сейчас взгляд от первого лица. Спрашивают другие.</summary>
        public bool FirstPersonNow => _mode == CameraView.FirstPerson && Following;

        /// <summary>Есть ли за кем следовать: без тела первое лицо бессмысленно.</summary>
        private bool Following => SinbinderPlayer.Exists;

        void Awake()
        {
            // Миграция значений из существующих сериализованных сцен.
            if (_switchKey == KeyCode.V) _switchKey = KeyCode.Tab;
            _cam = Camera.main;
            _targetPosition = transform.position;
            _targetZoom = _cam.fieldOfView;
            _yaw = transform.eulerAngles.y;
            _homeYaw = _yaw;
            _pitch = transform.eulerAngles.x;

            // Кадр, поставленный в сцене, — решение постановщика, и зум
            // не имеет права его подрезать на первом же кадре.
            if (_cam.fieldOfView > _maxZoom) _maxZoom = _cam.fieldOfView;
            if (_cam.fieldOfView < _minZoom) _minZoom = _cam.fieldOfView;
        }

        void Start()
        {
            // В Awake героя ещё нет — его лепят спавнеры в своих Start.
            // Решать про курсор до этого рано: без тела первого лица
            // не бывает, и мышь пришлось бы отпускать обратно.
            ApplyCursor();
            if (_mode == CameraView.Tactical) LookDown();
            else _fullRoleGuideUntil = Time.unscaledTime + 7f;
        }

        /// <summary>
        /// Небольшой постоянный ключ к роли в первом лице. После V камера
        /// не меняется, зато ЛКМ/ПКМ делают противоположные вещи.
        /// Журнал раньше сообщал это однажды, и подсказка тут же терялась.
        /// </summary>
        // Scene-owned dev preview may replace the caption with its own help.
        // Input, role switching and every regular camera keep their existing behavior.
        internal bool ShowRoleGuide { get; set; } = true;

        private GUIStyle _roleGuideStyle;
        private float _fullRoleGuideUntil;

        void OnGUI()
        {
            if (!ShowRoleGuide || !isActiveAndEnabled || !FirstPersonNow || OpeningReveal.Busy || UI.Modal.Any) return;
            if (UI.Letterbox.Instance != null && UI.Letterbox.Instance.Shown) return;
            if (Core.GamePauseController.Instance != null && Core.GamePauseController.Instance.IsPaused) return;
            // Full explanation when changing mode; then a small persistent
            // role label. The 68px help box no longer occupies the corner
            // of the screen throughout combat.
            bool full = Time.unscaledTime < _fullRoleGuideUntil;
            float width = Mathf.Min(360f, Screen.width - 32f);
            string caption = full
                ? CommanderModeNow
                    ? Core.Loc.T("КОМАНДИР  ·  V — Воин, Tab — вид сверху") + "\n" +
                      Core.Loc.T("ЛКМ — выбрать    ПКМ — приказ")
                    : Core.Loc.T("ВОИН  ·  V — Командир, Tab — вид сверху") + "\n" +
                      Core.Loc.T("ЛКМ — удар    ПКМ — блок")
                : CommanderModeNow
                    ? Core.Loc.T("КОМАНДИР · ЛКМ выбор · ПКМ приказ · V/Tab")
                    : Core.Loc.T("ВОИН · ЛКМ удар · ПКМ блок · V/Tab");
            if (_roleGuideStyle == null)
                _roleGuideStyle = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleLeft, wordWrap = true };
            _roleGuideStyle.fontSize = Mathf.Clamp(Screen.height / (full ? 60 : 78), 12, full ? 19 : 15);
            // A fixed 37/68px box can clip localized instructions when
            // wordWrap creates an extra line on smaller displays.
            float textHeight = _roleGuideStyle.CalcHeight(new GUIContent(caption), width);
            float guideHeight = Mathf.Max(full ? 68f : 37f, Mathf.Ceil(textHeight));
            GUI.Box(new Rect(Screen.width - width - 16f, 12f, width, guideHeight), caption, _roleGuideStyle);
        }

        void OnApplicationFocus(bool focus)
        {
            _hasFocus = focus;
            LatchMouse();
            if (!focus) Release();
        }

        void OnDisable()
        {
            LatchMouse();
            // Отдать мышь. Компонент выключают на время разговора и при
            // смене сцены, и захваченный курсор пережил бы и то и другое:
            // игрок остался бы без указателя в панели, которую сам открыл.
            Release();
        }

        void Update()
        {
            if (DreamTutorialDirector.InputLocked) { LatchMouse(); return; }
            if (!_hasFocus) { LatchMouse(); Release(); return; }
            if (_craning) { LatchMouse(); return; }

            if (Dialogue.DialogueCameraController.Instance != null &&
                Dialogue.DialogueCameraController.Instance.InDialogue)
            {
                LatchMouse();
                // Разговор с ответами, обмен вещами, окно — мышь нужна игроку и при наезде камеры (автор, 26.11:
                // «нередко в меню снаряжения/передачи снаряжения пропадает курсор»): из разговора от первого лица
                // «Покажи снаряжение» открывало обмен, а курсор оставался запертым с первого лица.
                if (UI.TalkView.Shown || UI.GearPanel.Open || UI.Modal.Any) Release();
                return;
            }
            // Экран снаряжения и разговора (GearPanel) — тоже окно: в первом лице
            // курсор оставался запертым, и отдать вещь было нечем (автор, 12.11:
            // «при открытии снаряжения не отображается мышка»).
            if (Sinbinder.Dev.PhotoMode.Active || UI.Modal.Any || UI.GearPanel.Open)
            { LatchMouse(); Release(); return; }

            // На паузе игрок разговаривает с панелью, и мышь нужна ему,
            // а не камере.
            bool paused = Core.GamePauseController.Instance != null
                       && Core.GamePauseController.Instance.IsPaused;

            if (paused) { LatchMouse(); Release(); return; }

            if (OpeningReveal.Busy) LatchMouse();
            else if (Sinbinder.Core.Controls.Down(Sinbinder.Core.Act.View)) Switch();
            else if (Sinbinder.Core.Controls.Down(Sinbinder.Core.Act.Role) && FirstPersonNow) SwitchRole();

            ApplyCursor();

            if (FirstPersonNow) FirstPerson();
            else Tactical();

            HandleZoom();
        }

        /// <summary>
        /// Сменить взгляд. Без тела героя первое лицо невозможно —
        /// остаёмся в тактическом и молчим: это не ошибка сцены,
        /// а сцена без Греховода.
        /// </summary>
        public void Switch()
        {
            LatchMouse();
            SelectionManager.Instance?.StopAiming();
            if (!Following) { _mode = CameraView.Tactical; LookDown(); return; }

            _mode = _mode == CameraView.Tactical
                ? CameraView.FirstPerson
                : CameraView.Tactical;

            // Своё поле зрения у каждого вида (автор, 26.10: «при приближении в тактическом
            // виде приближается и камера от первого лица»): зум сверху — только сверху.
            if (_mode == CameraView.Tactical) { LookDown(); _cam.fieldOfView = _targetZoom; }
            else { _pitch = 0f; _cam.fieldOfView = EyeFov; }   // из-под потолка голова не начинает смотреть в пол

            ShowHero(_mode == CameraView.Tactical);
            if (_mode == CameraView.FirstPerson)
                _fullRoleGuideUntil = Time.unscaledTime + 7f;
        }

        /// <summary>
        /// Повернуть голову к точке (от первого лица). Открытие ставит
        /// взгляд на выход из шатра: проснувшись, Греховод смотрел в скат.
        /// </summary>
        public void Face(Vector3 world)
        {
            var d = world - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude < 1e-4f) return;
            _yaw = Quaternion.LookRotation(d).eulerAngles.y;
            _pitch = 0f;
        }

        /// <summary>
        /// Лёжа (0 — стоит, 1 — лежит): глаза опускаются к подушке. Ставит сон
        /// в начале игры (<see cref="OpeningReveal"/>, автор, п. 22 отзыва 21.10:
        /// «он лежит на кровати, и ему нужно нажать F, чтобы подняться»).
        /// </summary>
        public float Lying { get; set; }

        /// <summary>Наклон взгляда от первого лица, градусы (минус — вверх).</summary>
        public float Pitch { get => _pitch; set => _pitch = Mathf.Clamp(value, -85f, 85f); }

        /// <summary>Поворот взгляда от первого лица, градусы. Сон в шатре: свет сзади.</summary>
        public float Yaw { get => _yaw; set => _yaw = value; }

        /// <summary>Задать взгляд из сборщика сцены.</summary>
        public void SetView(CameraView view)
        {
            LatchMouse();
            _mode = view;
            if (view == CameraView.Tactical) LookDown();
            else _fullRoleGuideUntil = Time.unscaledTime + 7f;
        }

        /// <summary>
        /// Из глаз Греховода — в вид сверху, краном: камера поднимается
        /// за <paramref name="seconds"/> секунд, поворачиваясь на север
        /// (как сцена её поставила) и опуская взгляд, а не прыгает. Зовёт
        /// открытие игры (<see cref="OpeningReveal"/>): вышел из шатра —
        /// надпись над лагерем — и лагерь сверху.
        ///
        /// Пока кран идёт, клавиши и мышь камеру не водят. Начался разговор
        /// или наезд — кран уступает: дом наезда — там, где камера была,
        /// а вид сверху доедет сам, когда кадр освободится.
        /// </summary>
        public IEnumerator Crane(float seconds)
        {
            if (!FirstPersonNow) yield break;

            _craning = true;
            LatchMouse();
            _mode = CameraView.Tactical;
            ShowHero(true);
            Release();

            Vector3 fromPos = transform.position;
            Quaternion fromRot = transform.rotation;

            _yaw = _homeYaw;
            _pitch = _tacticalPitch;
            var ground = SinbinderPlayer.Where;
            ground.y = 0f;
            Vector3 toPos = Over(ground);
            Quaternion toRot = Quaternion.Euler(_tacticalPitch, _yaw, 0f);
            _targetPosition = toPos;

            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                var talk = Dialogue.DialogueCameraController.Instance;
                if (talk != null && talk.InDialogue) { _craning = false; yield break; }

                float k = Mathf.SmoothStep(0f, 1f, t / seconds);
                transform.position = Vector3.Lerp(fromPos, toPos, k);
                transform.rotation = Quaternion.Slerp(fromRot, toRot, k);
                yield return null;
            }

            transform.position = toPos;
            transform.rotation = toRot;
            _craning = false;
        }

        // ---------- первое лицо ----------

        /// <summary>
        /// Глазами героя. Мышь вертит голову, ноги слушают WASD
        /// (<see cref="PlayerWalk"/>), край экрана не делает ничего.
        ///
        /// Положение ставится прямо, без сглаживания: сглаженная голова
        /// плывёт за шагом и читается как качка, а не как ходьба.
        /// </summary>
        private void FirstPerson()
        {
            // Множитель игрока поверх основы, подобранной автором:
            // сборку получают люди с другой мышью (Core.Preferences).
            float sens = _mouseSensitivity * Core.Preferences.SensitivityScale;

            _yaw += Input.GetAxisRaw("Mouse X") * sens;
            _pitch -= Input.GetAxisRaw("Mouse Y") * sens;
            // Лёжа можно смотреть в полог над собой — выше обычного предела.
            float limit = Mathf.Lerp(_pitchLimit, 85f, Lying);
            _pitch = Mathf.Clamp(_pitch, -limit, _pitchLimit);

            transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            // Сидя на бревне (LogSeat) — глаза на высоте сидящего, а не стоячего.
            float eye = LogSeat.Sitting ? SeatedEye : Eye();
            transform.position = SinbinderPlayer.Where + Vector3.up * Mathf.Lerp(eye, 0.32f, Lying);

            // Тело поворачивается туда, куда смотрит голова. Курс задаёт
            // камера, а не шаг: иначе шаг поворачивал бы героя, поворот
            // героя — камеру, и он крутился бы на месте.
            var hero = SinbinderPlayer.Instance;
            if (hero != null)
                hero.transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
        }

        /// <summary>Сколько оставлять между глазом и скатом.</summary>
        private const float UnderRoof = 0.15f;

        /// <summary>Глаза сидящего над его ступнями, м: тело на бревне опущено на ладонь ниже земли.</summary>
        private const float SeatedEye = 1.15f;

        /// <summary>Ниже этого не пригибается: дальше он уже ползёт.</summary>
        private const float Crouched = 0.9f;

        /// <summary>Как быстро пригибается и выпрямляется, м/с.</summary>
        private const float CrouchSpeed = 2.5f;

        private float _eyeNow;

        /// <summary>
        /// Высота глаз с поправкой на крышу. В рядовой палатке конёк ниже
        /// роста Греховода с запасом, и глаз на прежних 1,65 оказался бы
        /// над скатом — снаружи палатки, в которой он стоит. Под крышей
        /// он пригибается: глаза уходят под скат, но не ниже пояса.
        /// Плавно — рывок взгляда на пороге читался бы как поломка.
        /// </summary>
        private float Eye()
        {
            var feet = SinbinderPlayer.Where;
            float want = _eyeHeight;

            var tent = TentInterior.Around(feet);
            if (tent != null)
                want = Mathf.Clamp(tent.Ceiling(feet) - feet.y - UnderRoof, Crouched, _eyeHeight);

            _eyeNow = _eyeNow <= 0f
                ? want
                : Mathf.MoveTowards(_eyeNow, want, CrouchSpeed * Time.unscaledDeltaTime);

            return _eyeNow;
        }

        // ---------- тактический ----------

        /// <summary>
        /// Вид сверху. WASD водит камеру — здесь она и есть руки игрока,
        /// а Греховод стоит там, где стоял.
        /// </summary>
        private void Tactical()
        {
            Orbit();

            Vector3 move = Vector3.zero;

            if (Sinbinder.Core.Controls.Held(Sinbinder.Core.Act.Forward)) move.z += 1;
            if (Sinbinder.Core.Controls.Held(Sinbinder.Core.Act.Back)) move.z -= 1;
            if (Sinbinder.Core.Controls.Held(Sinbinder.Core.Act.Left)) move.x -= 1;
            if (Sinbinder.Core.Controls.Held(Sinbinder.Core.Act.Right)) move.x += 1;

            // Край экрана водит камеру только когда мышь в окне и окно
            // в работе. Иначе камера уезжает сама: курсор, оставленный
            // за краем окна (а в пакетном прогоне он стоит в углу),
            // толкает её без остановки. Прогон 18 сентября показал это
            // в числах — от лагеря до конца демо камера уползла
            // на четверть километра, и последние семь шагов игра
            // разыгрывалась в пустоте, за спиной у зрителя.
            if (MouseInside())
            {
                if (Input.mousePosition.x < _edgeScrollSize) move.x -= 1;
                if (Input.mousePosition.x > Screen.width - _edgeScrollSize) move.x += 1;
                if (Input.mousePosition.y < _edgeScrollSize) move.z -= 1;
                if (Input.mousePosition.y > Screen.height - _edgeScrollSize) move.z += 1;
            }

            // Отвесной камере «вперёд» — это север карты, а не её взгляд:
            // взгляд смотрит в землю, и его проекция вырождается.
            var forward = Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward;
            var right = Quaternion.Euler(0f, _yaw, 0f) * Vector3.right;

            _targetPosition += (forward * move.z + right * move.x).normalized
                             * (_moveSpeed * Lesson.Delta);   // на уроке мир стоит, а камера — нет

            _targetPosition = Fence(_targetPosition);

            transform.position = Vector3.Lerp(transform.position, _targetPosition, 0.35f);
            transform.rotation = Quaternion.Euler(_tacticalPitch, _yaw, 0f);
        }

        // ---------- поворот и наклон ----------

        private const float OrbitSpeed = 3f;      // градусов на единицу оси мыши
        private const float TiltKeys = 45f;       // градусов в секунду на PageUp/PageDown
        private const float TiltMin = 35f;
        private const float TiltMax = 85f;

        private float _homePitch = -1f;

        /// <summary>
        /// Как в Dawn of War (автор, 21 октября: «сделай, чтобы угол камеры
        /// можно было менять»): зажатое колесо — камера ходит вокруг точки
        /// в середине экрана, мышь вбок — поворот, вверх-вниз — наклон.
        /// Без колеса: PageUp/PageDown — наклон; Home — как было.
        /// Точка остаётся в середине кадра, расстояние до неё — прежним.
        /// </summary>
        private void Orbit()
        {
            if (_homePitch < 0f) _homePitch = _tacticalPitch;

            float dYaw = 0f, dTilt = 0f;
            if (Input.GetMouseButton(2))
            {
                dYaw = Input.GetAxisRaw("Mouse X") * OrbitSpeed;
                dTilt = -Input.GetAxisRaw("Mouse Y") * OrbitSpeed;
            }
            if (Input.GetKey(KeyCode.PageUp)) dTilt += TiltKeys * Time.unscaledDeltaTime;
            if (Input.GetKey(KeyCode.PageDown)) dTilt -= TiltKeys * Time.unscaledDeltaTime;
            bool home = Input.GetKeyDown(KeyCode.Home);

            if (dYaw == 0f && dTilt == 0f && !home) return;

            // Точка на земле в середине кадра — вокруг неё и ходим.
            var look = Quaternion.Euler(_tacticalPitch, _yaw, 0f) * Vector3.forward;
            if (look.y > -0.05f) return;
            float dist = -_targetPosition.y / look.y;
            var focus = _targetPosition + look * dist;

            if (home)
            {
                _yaw = _homeYaw;
                _tacticalPitch = _homePitch;
            }
            else
            {
                _yaw += dYaw;
                _tacticalPitch = Mathf.Clamp(_tacticalPitch + dTilt, TiltMin, TiltMax);
            }

            _pitch = _tacticalPitch;
            var now = Quaternion.Euler(_tacticalPitch, _yaw, 0f);
            _targetPosition = focus - now * Vector3.forward * dist;
            transform.position = _targetPosition;
            transform.rotation = now;
        }

        /// <summary>
        /// Мышь в окне и окно в работе. Пакетный прогон и свёрнутое окно
        /// дают курсор в углу — а угол для края экрана неотличим
        /// от «игрок ведёт камеру влево-вниз».
        /// </summary>
        private static bool MouseInside()
        {
            if (!Application.isFocused) return false;

            var m = Input.mousePosition;
            return m.x > 0f && m.y > 0f && m.x < Screen.width && m.y < Screen.height;
        }

        /// <summary>
        /// Не пускать камеру за край мира.
        ///
        /// Границу берём у земли, а не из настройки: земля в каждой сцене
        /// своя, а забор, заданный числом, разошёлся бы с ней при первой
        /// же правке сцены. За краем земли смотреть всё равно не на что —
        /// там чёрная пустота, и игрок, уехавший туда, считает, что игра
        /// сломалась.
        /// </summary>
        private Vector3 Fence(Vector3 where)
        {
            if (!_fenced)
            {
                _fenced = true;

                // Только настоящая земля — от 20 м в каждую сторону. В сне земли с таким
                // именем нет, и GameObject.Find("Камень") брал придорожный камень с банками
                // (1,3 м): камера пряталась над ним, в левом верхнем углу карты, и Греховода
                // было не видно — играли через Tab (автор, 16.11). Мала земля — забора нет.
                foreach (var name in new[] { "Земля", "Камень", "Плиты" })
                {
                    var ground = GameObject.Find(name);
                    var renderer = ground == null ? null : ground.GetComponent<Renderer>();
                    if (renderer == null) continue;
                    var b = renderer.bounds;
                    if (b.size.x < 20f || b.size.z < 20f) continue;
                    _fence = new Bounds(b.center, b.size);
                    break;
                }
            }

            if (_fence.size.sqrMagnitude < 1f) return where;

            where.x = Mathf.Clamp(where.x, _fence.min.x, _fence.max.x);
            where.z = Mathf.Clamp(where.z, _fence.min.z, _fence.max.z);
            return where;
        }

        private bool _fenced;
        private Bounds _fence;

        /// <summary>
        /// Поставить камеру над героем и наклонить вниз. Зовётся при входе
        /// в тактический: из первого лица камера стоит у него в голове,
        /// и без этого вид сверху начался бы изнутри черепа.
        /// </summary>
        private void LookDown()
        {
            _pitch = _tacticalPitch;

            var ground = Following ? SinbinderPlayer.Where : transform.position;
            ground.y = 0f;

            _targetPosition = Over(ground);
            transform.position = _targetPosition;
            transform.rotation = Quaternion.Euler(_tacticalPitch, _yaw, 0f);
        }

        /// <summary>
        /// Вид сверху плавно переходит так, чтобы точка земли встала в середину кадра. Сон зовёт
        /// в миг с убийцами (17.11): над Греховодом убийцы стояли у самого верхнего края кадра.
        /// Глазами — ничего: туда камеру ведёт голова.
        /// </summary>
        public void Overlook(Vector3 ground)
        {
            if (FirstPersonNow) return;
            ground.y = 0f;
            if (_overlook != null) StopCoroutine(_overlook);
            _overlook = StartCoroutine(Glide(ground, 0.8f));
        }

        /// <summary>Переносит только тактическую камеру и использует её обычное сглаживание.</summary>
        public void PanFromMiniMap(Vector3 ground)
        {
            if (!isActiveAndEnabled || !_hasFocus || FirstPersonNow || _craning ||
                !MouseActionsReady || OpeningReveal.Busy || DreamTutorialDirector.InputLocked ||
                Sinbinder.Dev.PhotoMode.Active) return;
            var dialogue = Dialogue.DialogueCameraController.Instance;
            if (dialogue != null && dialogue.InDialogue) return;

            if (_overlook != null) { StopCoroutine(_overlook); _overlook = null; }
            ground.y = 0f;
            _targetPosition = Fence(Over(ground));
        }

        private Coroutine _overlook;

        /// <summary>
        /// Переезд сам, а не через <see cref="Tactical"/>: тот стоит, пока кран не кончился или окно
        /// без фокуса (прогон 17.11: точка сменилась, а кадр остался над Греховодом).
        /// </summary>
        private IEnumerator Glide(Vector3 ground, float seconds)
        {
            while (_craning) yield return null;
            if (FirstPersonNow) { _overlook = null; yield break; }
            Vector3 from = transform.position;
            Vector3 to = Fence(Over(ground));
            _targetPosition = to;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                if (FirstPersonNow || _craning || _targetPosition != to) { _overlook = null; yield break; }
                transform.position = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / seconds));
                yield return null;
            }
            if (_targetPosition == to) transform.position = to;
            _overlook = null;
        }

        /// <summary>
        /// Где встать, чтобы точка на земле была в середине кадра: на высоте
        /// и назад от неё на высоту, делённую на тангенс наклона. Отвесно
        /// сдвиг был бы нулём, под 70° — восемь метров.
        /// </summary>
        private Vector3 Over(Vector3 ground)
        {
            float run = _tacticalHeight / Mathf.Tan(Mathf.Clamp(_tacticalPitch, 10f, 90f) * Mathf.Deg2Rad);
            var back = Quaternion.Euler(0f, _yaw, 0f) * Vector3.back * run;
            return ground + Vector3.up * _tacticalHeight + back;
        }

        // ---------- курсор и тело ----------

        /// <summary>
        /// Мышь принадлежит режиму. В первом лице курсора нет и он заперт
        /// в середине экрана — иначе поворот упирался бы в край окна.
        /// В тактическом курсор нужен: им выделяют и отдают приказы.
        /// </summary>
        private void ApplyCursor()
        {
            if (FirstPersonNow)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            else
            {
                Release();
            }
        }

        private static void Release()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        /// <summary>
        /// Показать или спрятать тело героя. В первом лице камера стоит
        /// внутри капсулы, и та застила бы пол-экрана изнанкой.
        /// </summary>
        private void ShowHero(bool visible)
        {
            var hero = SinbinderPlayer.Instance;
            if (hero == null) return;

            foreach (var r in hero.GetComponentsInChildren<Renderer>(true))
                r.enabled = visible;
        }

        /// <summary>Поле зрения от первого лица — глаза, не объектив.</summary>
        private const float EyeFov = 60f;

        /// <summary>Градусов на щелчок колеса сверху.</summary>
        private const float ZoomPerNotch = 5f;

        private void HandleZoom()
        {
            // В первом лице колесо ничего не приближает: там не зум,
            // а шаг. Поле зрения трогать нельзя — оно и есть кадр.
            if (FirstPersonNow) return;

            // Щелчок колеса — событие, а не скорость: на время кадра его не множим. Множили —
            // и щелчок давал меньше градуса (автор, 26.10: «скорость прокрутки слишком мала»).
            // Ось колеса — 0,1 на щелчок.
            float scroll = Input.GetAxis("Mouse ScrollWheel");
            _targetZoom -= scroll * 10f * ZoomPerNotch;
            _targetZoom = Mathf.Clamp(_targetZoom, _minZoom, _maxZoom);

            _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, _targetZoom, 0.35f);
        }

        /// <summary>
        /// Принять нынешнее положение камеры за своё. Зовёт тот, кто двигал
        /// камеру мимо этого компонента, — отъезд доли 5, например.
        /// </summary>
        public void Resync()
        {
            _targetPosition = transform.position;
            if (_cam != null) _targetZoom = _cam.fieldOfView;

            _yaw = transform.eulerAngles.y;
            _pitch = transform.eulerAngles.x;
        }
    }
}
