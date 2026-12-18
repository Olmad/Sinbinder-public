// Assets/Scripts/UI/PauseMenu.cs
// Перевод: текст через Loc
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Sinbinder.Core;

namespace Sinbinder.UI
{
    /// <summary>
    /// Пауза. Esc, когда ничего другого не открыто.
    ///
    /// <b>Почему «когда ничего другого».</b> На Esc уже отвечают совет,
    /// карта вылазок, гнёзда сохранений и настройка прозрачности —
    /// каждая закрывает себя. Если бы пауза тоже хватала Esc, она
    /// открывалась бы поверх закрывающейся панели, и игрок нажимал бы
    /// дважды, не понимая, почему.
    ///
    /// Признак простой и уже есть: открытая панель ставит игру на паузу.
    /// Значит «игра не на паузе» и означает «ничего не открыто».
    ///
    /// Пауза ничего не делает сама: она дверь к тому, что уже написано.
    /// Заводить здесь второй список сохранений или вторую настройку
    /// прозрачности значило бы развести их с первыми на первой правке.
    /// </summary>
    public class PauseMenu : MonoBehaviour
    {
        [SerializeField] private GameObject _panel;
        [SerializeField] private RectTransform _rows;
        [SerializeField] private Text _title;
        [SerializeField] private Font _font;

        private readonly List<GameObject> _spawned = new();
        private bool _open;

        void Start()
        {
            if (_panel != null) _panel.SetActive(false);
        }

        void Update()
        {
            // Страница «Управление» ждёт клавишу — кадр её, и Esc тоже (отмена, а не закрыть меню).
            if (_open && _controls && CaptureKey()) return;

            if (!Input.GetKeyDown(KeyCode.Escape)) return;

            // Этот Esc закрыл консоль (Dev.CheatConsole) — меню он не открывает.
            if (Dev.CheatConsole.OwnsEscape || Gameplay.CardTable.OwnsEscape ||
                ExpeditionReplayViewer.OwnsEscape) return;

            if (_open) { Close(); return; }

            // Под полосами Esc — «пропустить сцену» (Letterbox.SkipAll, 17.11); меню — на следующий Esc.
            if (Letterbox.CanSkip) return;

            // Пауза открывается только на свободный Esc. Игра уже
            // на паузе — значит Esc принадлежит тому, кто её поставил.
            var pause = GamePauseController.Instance;
            if (pause != null && pause.IsPaused) return;

            Open();
        }

        /// <summary>Открыто ли меню паузы. Спрашивает <see cref="Modal.Any"/>.</summary>
        public static bool IsOpen => _shown != null && _shown._open && _shown.isActiveAndEnabled;

        private static PauseMenu _shown;

        private void Open()
        {
            _shown = this;
            _open = true;
            _graphics = false;
            _controls = false;
            _capture = null;
            _hint = null;
            _maps = false;
            _lobby = false;
            if (_panel != null) _panel.SetActive(true);
            GamePauseController.Instance?.Pause();
            Draw();
        }

        private void Close()
        {
            _open = false;

            foreach (var go in _spawned) if (go != null) Destroy(go);
            _spawned.Clear();

            if (_panel != null) _panel.SetActive(false);
            GamePauseController.Instance?.Resume();
        }

        private void Draw()
        {
            foreach (var go in _spawned) if (go != null) Destroy(go);
            _spawned.Clear();

            if (_graphics) { DrawGraphics(); return; }
            if (_controls) { DrawControls(); return; }
            if (_maps) { DrawMaps(); return; }
            if (_lobby) { DrawLobby(); return; }

            if (_title != null)
                _title.text = Commitment.On
                    ? Loc.T("Пауза.  Игра с обязательством — переиграть нельзя")
                    : Loc.T("Пауза");

            float y = 0f;

            Add(ref y, Loc.T("Продолжить"), "", Close);

            Add(ref y, Loc.T("Записать"), Where(), () =>
            {
                bool ok = SaveSystem.Write(SaveSystem.Snapshot(), SaveSystem.QuickPath);
                Say(ok ? Loc.T("Записано.") : Loc.T("Записать не вышло."));
                Draw();
            });

            // Загрузка в ответственной игре не прячется, а объясняется:
            // отсутствие строки читается как забытая возможность,
            // а запрет с причиной — как уговор.
            if (Commitment.CanLoad)
            {
                bool has = SaveSystem.Exists(SaveSystem.QuickPath);

                Add(ref y, Loc.T("Вернуться к записанному"),
                    has ? Where() : Loc.T("Записи нет"),
                    has ? () => Load() : (System.Action)null);
            }
            else
            {
                Add(ref y, "", Commitment.WhyNoLoad, null);
            }

            y -= MenuRows.Height * 0.5f;

            Add(ref y, Loc.T("Гнёзда сохранений"), "F9", null);
            Add(ref y, Loc.T("Что игра объясняет"), "O", null);
            Add(ref y, Loc.T("Сменить взгляд"), Controls.Name(Act.View), null);
            Add(ref y, Loc.T("Командир или Воин (первое лицо)"), Controls.Name(Act.Role), null);

            // Настройки — только те, которых больше нигде нет. Ясность
            // живёт своей панелью (строка выше — дверь к ней), сохранения
            // своими гнёздами. Громкость — одна, музыки (Core.Preferences):
            // до 2 октября звука не было, и рычаг был бы мишурой.
            y -= MenuRows.Height * 0.5f;

            Add(ref y, Loc.T("Экран"), Core.Preferences.ScreenName(), () =>
            {
                Core.Preferences.ToggleScreen();
                Draw();
            });

            Add(ref y, Loc.T("Поворот взгляда"), Core.Preferences.SensitivityName(), () =>
            {
                Core.Preferences.CycleSensitivity();
                Draw();
            });

            // Управление — своя страница: клавиши переназначаются (автор, 26.11).
            Add(ref y, Loc.T("Управление"), Loc.T("переназначить клавиши"), () =>
            {
                _controls = true;
                Draw();
            });

            // Графика (Core.FrameBudget): на встроенной видеокарте тени
            // и затенение углов съедают больше половины кадра. Пока игрок
            // не выбрал сам, выбор — по видеокарте.
            // С 21 октября — своя страница, каждый пункт отдельно (Core.GraphicsOptions).
            Add(ref y, Loc.T("Графика"), Core.Preferences.GraphicsName(), () =>
            {
                _graphics = true;
                Draw();
            });

            // Музыка (Audio.Music): как задумано / тише / выключена — сразу,
            // без перезапуска.
            Add(ref y, Loc.T("Музыка"), Core.Preferences.MusicName(), () =>
            {
                Core.Preferences.CycleMusic();
                Draw();
            });

            // Only automatic important-moment courts. U / Shift+U manual
            // replay and the first instructional court remain available.
            Add(ref y, Loc.T("Автоматический Суд души"), Core.Preferences.CourtName(), () =>
            {
                Core.Preferences.ToggleCourt();
                Draw();
            });

            // Первый суд — вариант (docs/68): «вы — судья» (идёте к месту своего приказа) или как раньше.
            Add(ref y, Loc.T("Первый суд"), Core.Preferences.CourtWalkName(), () =>
            {
                Core.Preferences.ToggleCourtWalk();
                Draw();
            });

            // Язык — названием на самом языке (LocSetup.Languages): включивший
            // чужой по ошибке узнает свой, не читая чужого.
            Add(ref y, Loc.T("Язык"), Core.LocSetup.CurrentName(), () =>
            {
                Core.LocSetup.Cycle();
                Draw();
            });

            // Выйти из игры было нечем: Application.Quit не звался
            // во всём проекте ни разу. В редакторе это незаметно — там
            // выход всегда есть кнопкой Stop, — а человеку, которому
            // прислали сборку, оставался Alt+F4. Меню без выхода
            // читается как незаконченное, и читается верно.
            //
            // Стоит последней и отделена пустой строкой: случайно
            // нажать выход — потерять проход.
            // Счёт скрытых пластинок (автор, 27.10: «счёт будет в меню паузы»). Открывает его
            // первая найденная — «Лунная соната» у граммофона; до неё строки нет: о тайнике
            // не рассказывают заранее. Счёт — вещь Греховода, поэтому числом (42-INTERFACE §2).
            var (found, total) = Core.Records.HiddenCount();
            if (found > 0)
                Add(ref y, Loc.T("Золотые пластинки"), Loc.F("{0} из {1}", found, total), () => { });

            // Поля «Перетягивания» — прогуляться одному (автор, 27.10). Пока здесь, до меню
            // карт из папки (28-ORDERS): там они станут первыми двумя картами списка.
            Add(ref y, Loc.T("Карты «Перетягивания»"), Loc.T("выбрать карту, стороны — и на поле"), () => { _maps = true; Draw(); });
            Add(ref y, Loc.T("Редактор карт"), Loc.T("новая карта или правка готовой"), () => { MapSession.Path = null; MapSession.Map = null; Field("MapEditor"); });

            // Сон Греховода — его собственный сон перед пробуждением в лагере; обучение с судом души (автор, 05.11: «сейчас в игре
            // я могу оценить суд?»). С 07.11 с него начинается новая игра (StartPanel), а здесь — вернуться в него
            // или, во сне, проснуться: при новой игре не всякий раз хочется проходить его заново.
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == StartPanel.Dream)
                Add(ref y, Loc.T("Проснуться"), Loc.T("пропустить сон — в лагерь"), () => Field("Prologue_Camp"));
            else
                Add(ref y, Loc.T("Сон Греховода"), Loc.T("обучение и суд души"), () => Field(StartPanel.Dream));

            // Полигон (Crypt_Test): создатель воинов и стрельбище (автор, 25.11: «добавь полигон в меню паузы»).
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "Crypt_Test")
                Add(ref y, Loc.T("Полигон"), Loc.T("создатель воинов (N) и стрельбище"), () => Field("Crypt_Test"));

            y -= MenuRows.Height * 0.5f;
            Add(ref y, Loc.T("Выйти из игры"), Commitment.On
                    ? Loc.T("Игра с обязательством — записывайте перед выходом")
                    : "", Quit);

            Fit(y);
        }

        /// <summary>
        /// Панель — по строкам. Собрана на 600 точек, а строк давно больше,
        /// чем в неё входит: по счёту строк «Выйти из игры» на экране
        /// 1920×1080 уходило под нижний край (найдено 2 октября, когда
        /// добавлялась «Графика»; глазами не проверено).
        /// Растягиваем под нарисованное; не влезает в экран — уменьшаем.
        /// </summary>
        private void Fit(float y)
        {
            if (_panel == null || _rows == null) return;

            var panel = (RectTransform)_panel.transform;
            // Высота — по странице, но не меньше собранной в сцене: короткая страница после длинной не остаётся
            // длинной пустой доской (страница «Управление», 26.11).
            if (_baseHeight <= 0f) _baseHeight = panel.sizeDelta.y;
            float need = -_rows.anchoredPosition.y - y + 24f;
            panel.sizeDelta = new Vector2(panel.sizeDelta.x, Mathf.Max(_baseHeight, need));
            _rows.sizeDelta = new Vector2(_rows.sizeDelta.x, -y);

            // Экран — холст целиком: родитель панели бывает растянутой пустышкой нулевой высоты, и тогда
            // уменьшение не срабатывало — меню уходило за верх и низ экрана (кадр полигона 26.11, 1600×900).
            var canvas = _panel.GetComponentInParent<Canvas>();
            var screenRect = canvas != null ? (RectTransform)canvas.rootCanvas.transform : panel.parent as RectTransform;
            float room = screenRect != null ? screenRect.rect.height - 40f : 0f;
            float height = panel.sizeDelta.y;
            panel.localScale = room > 0f && height > room ? Vector3.one * (room / height) : Vector3.one;
        }

        private bool _graphics;
        private bool _maps, _lobby;
        private float _baseHeight;

        // ── Страница «Управление» (автор, 26.11: «необходима настройка управления, чтобы можно было переназначить
        // кнопки»). Две колонки строк «клавиша · действие»; щелчок — ждём клавишу, Esc — отмена. Занятая клавиша
        // меняется местами (Core.Controls.Bind) — ни одно действие не остаётся без клавиши.
        private bool _controls;
        private Core.Act? _capture;

        /// <summary>Ждёт ли страница клавишу (верстаку и Update).</summary>
        public static bool Capturing => _shown != null && _shown._open && _shown._capture.HasValue;

        /// <summary>Esc и выбор клавиши, пока страница ждёт. true — кадр занят.</summary>
        private bool CaptureKey()
        {
            if (!_capture.HasValue) return false;
            if (Input.GetKeyDown(KeyCode.Escape)) { _capture = null; Draw(); return true; }
            foreach (KeyCode k in System.Enum.GetValues(typeof(KeyCode)))
            {
                if (!Input.GetKeyDown(k) || !Core.Controls.Bindable(k)) continue;
                Press(_capture.Value, k);
                return true;
            }
            return true;
        }

        /// <summary>Назначить клавишу (страница и верстак).</summary>
        public static string Press(Core.Act act, KeyCode key)
        {
            var swapped = Core.Controls.Bind(act, key);
            string line = swapped.HasValue
                ? Loc.F("«{0}» — {1}; «{2}» теперь на {3}.", Core.Controls.Title(act), Core.Controls.Name(act),
                        Core.Controls.Title(swapped.Value), Core.Controls.Name(swapped.Value))
                : Loc.F("«{0}» — {1}.", Core.Controls.Title(act), Core.Controls.Name(act));
            if (_shown != null) { _shown._capture = null; _shown._hint = line; _shown.Draw(); }
            return line;
        }

        private string _hint;

        private void DrawControls()
        {
            if (_title != null) _title.text = Loc.T("Управление");

            float y = 0f;
            Add(ref y, Loc.T("Назад"), "", () => { _controls = false; _capture = null; _hint = null; Draw(); });
            string say = _capture.HasValue
                ? Loc.F("Нажмите клавишу для «{0}» · Esc — отмена", Core.Controls.Title(_capture.Value))
                : _hint ?? Loc.T("Щёлкните действие и нажмите новую клавишу. Esc, цифры и F1–F12 заняты игрой.");
            Add(ref y, "", say, null);
            y -= MenuRows.Height * 0.25f;

            var acts = (Core.Act[])System.Enum.GetValues(typeof(Core.Act));
            int half = (acts.Length + 1) / 2;
            float top = y;
            for (int i = 0; i < acts.Length; i++)
            {
                var a = acts[i];
                bool waiting = _capture == a;
                string key = waiting ? "…" : Core.Controls.Name(a);
                bool moved = Core.Controls.Key(a) != Core.Controls.Default(a);
                string title = key + "   " + Core.Controls.Title(a) + (moved && !waiting ? "  *" : "");
                float rowY = top - (i % half) * MenuRows.Height;
                var go = MenuRows.Row(_rows, _font, rowY, title, "", () => { _capture = a; _hint = null; Draw(); });
                foreach (var label in go.GetComponentsInChildren<Text>()) label.fontSize = 22;   // две колонки — шрифт помельче
                var rt = (RectTransform)go.transform;
                bool right = i >= half;
                rt.anchorMin = new Vector2(right ? 0.5f : 0f, 1f);
                rt.anchorMax = new Vector2(right ? 1f : 0.5f, 1f);
                rt.sizeDelta = new Vector2(-6f, rt.sizeDelta.y);
                rt.anchoredPosition = new Vector2(right ? 3f : 0f, rowY);
                _spawned.Add(go);
            }
            y = top - half * MenuRows.Height - MenuRows.Height * 0.25f;
            Add(ref y, Loc.T("Сбросить всё"), Loc.T("клавиши как задумано"), () => { Core.Controls.Reset(); _capture = null; _hint = Loc.T("Клавиши — как задумано."); Draw(); });
            Fit(y);
        }

        /// <summary>
        /// Страница карт «Перетягивания» (автор, 27.10: «меню, где отображаются карты в определённой
        /// папке»): все карты из папки <see cref="MapData.Folder"/>; выбрал — лобби.
        /// </summary>
        private void DrawMaps()
        {
            if (_title != null) _title.text = Loc.T("Карты «Перетягивания»");

            float y = 0f;
            Add(ref y, Loc.T("Назад"), "", () => { _maps = false; Draw(); });
            Add(ref y, Loc.T("Папка карт"), MapData.Folder, () => Application.OpenURL("file:///" + MapData.Folder.Replace('\\', '/')));
            // Обучение — первым из партий: новичку правила показывают, а не перечисляют (TugTutorial).
            Add(ref y, Loc.T("Обучение «Перетягиванию»"), Loc.T("девять уроков против слабого ИИ"),
                () => { MapSession.ChooseTutorial(); Field("Field"); });
            y -= MenuRows.Height * 0.5f;

            foreach (var (path, map) in MapData.List())
            {
                var p = path; var m = map;
                string who = string.IsNullOrEmpty(m.Author) ? "" : " · " + m.Author;
                Add(ref y, Loc.T(m.Name), Loc.F("на {0}{1}", m.Players, who), () =>
                {
                    MapSession.Choose(p, m);
                    _maps = false; _lobby = true;
                    Draw();
                });
            }
            Fit(y);
        }

        /// <summary>
        /// Лобби, как в Warcraft III (автор, 27.10): по каждой стороне — игрок, ИИ (слабый, средний,
        /// сильный) или пусто. ИИ пока только записывается в выбор — Греховод-ИИ придёт шагом 3 (54-TUG.md).
        /// </summary>
        private void DrawLobby()
        {
            var map = MapSession.Map;
            if (_title != null) _title.text = map != null ? Loc.T(map.Name) : Loc.T("Лобби");

            float y = 0f;
            Add(ref y, Loc.T("Назад"), "", () => { _lobby = false; _maps = true; Draw(); });
            y -= MenuRows.Height * 0.5f;

            for (int i = 0; i < MapSession.Seats.Count; i++)
            {
                int k = i;
                Add(ref y, Loc.F("Склеп {0}", i + 1), SeatName(MapSession.Seats[i]), () =>
                {
                    MapSession.Seats[k] = (MapSession.Seat)(((int)MapSession.Seats[k] + 1) % 5);
                    Draw();
                });
            }

            // Великая охота — включается здесь (автор, 28.10): на 25-й минуте Орден идёт на всех, и через три
            // минуты партию решают уцелевшие. Выключена — партия идёт до последнего трона.
            Add(ref y, Loc.T("Великая охота"), MapSession.GreatHunt ? Loc.T("на 25-й минуте — включена") : Loc.T("выключена: до последнего трона"),
                () => { MapSession.GreatHunt = !MapSession.GreatHunt; Draw(); });

            y -= MenuRows.Height * 0.5f;
            Add(ref y, Loc.T("Начать"), Loc.T("на поле"), () => Field("Field"));
            Add(ref y, Loc.T("Править в редакторе"), "", () => Field("MapEditor"));
            Fit(y);
        }

        private static string SeatName(MapSession.Seat seat) => seat switch
        {
            MapSession.Seat.Player => Loc.T("игрок"),
            MapSession.Seat.AiWeak => Loc.T("ИИ — слабый"),
            MapSession.Seat.AiMedium => Loc.T("ИИ — средний"),
            MapSession.Seat.AiStrong => Loc.T("ИИ — сильный"),
            _ => Loc.T("пусто"),
        };

        /// <summary>
        /// Страница «Графика»: каждый пункт отдельно, сразу в игру
        /// (<see cref="Core.GraphicsOptions"/>). Автор, 21 октября: «сделай
        /// настройки, которые реально помогут… переключать, выключать».
        /// </summary>
        private void DrawGraphics()
        {
            if (_title != null) _title.text = Loc.T("Графика");

            float y = 0f;
            void Row(string title, string now, System.Action act)
                => Add(ref y, title, now, () => { act(); Draw(); });

            Add(ref y, Loc.T("Назад"), "", () => { _graphics = false; Draw(); });
            y -= MenuRows.Height * 0.5f;

            Row(Loc.T("Набор"), Core.GraphicsOptions.PresetName(), Core.Preferences.ToggleGraphics);
            // Сторож кадра (FrameBudget.Watch): облегчает видимое, пока машине тяжело.
            Row(Loc.T("Подстраивать под машину"), Core.GraphicsOptions.AdaptName(), Core.GraphicsOptions.ToggleAdapt);
            y -= MenuRows.Height * 0.5f;

            Row(Loc.T("Тени"), Core.GraphicsOptions.ShadowsName(), Core.GraphicsOptions.CycleShadows);
            Row(Loc.T("Затенение углов"), Core.GraphicsOptions.OcclusionName(), Core.GraphicsOptions.ToggleOcclusion);
            Row(Loc.T("Сглаживание краёв"), Core.GraphicsOptions.AntialiasName(), Core.GraphicsOptions.CycleAntialias);
            Row(Loc.T("Чёткость"), Core.GraphicsOptions.DetailName(), Core.GraphicsOptions.CycleDetail);
            Row(Loc.T("Зерно и виньетка"), Core.GraphicsOptions.GrainName(), Core.GraphicsOptions.ToggleGrain);
            Row(Loc.T("Кадры"), Core.GraphicsOptions.FramesName(), Core.GraphicsOptions.CycleFrames);

            // Отдельно от наборов (автор, 26.10): лучи луны сквозь кроны и дальность её теней.
            // «Объёмный свет», а не «RTX» / «трассировка лучей»: это не трассировка, а её
            // обманка, и такое имя было бы неправдой игроку (и чужая торговая марка).
            y -= MenuRows.Height * 0.5f;
            Row(Loc.T("Объёмный свет"), Core.GraphicsOptions.MoonName(), Core.GraphicsOptions.CycleMoon);

            Fit(y);
        }

        /// <summary>
        /// Закрыть игру. В редакторе ничего не делает — так задумано
        /// самим Unity, и подменять это чем-то своим не нужно: проверять
        /// выход всё равно надо на сборке.
        /// </summary>
        private static void Quit() => Application.Quit();

        /// <summary>Уйти на поле «Перетягивания»: игра снимается с паузы, сцена — поле.</summary>
        private static void Field(string scene)
        {
            if (SaveSystem.Arriving) return;
            Core.GamePauseController.Instance?.Resume();
            UnityEngine.SceneManagement.SceneManager.LoadScene(scene);
        }

        private void Add(ref float y, string title, string second, System.Action act)
        {
            _spawned.Add(MenuRows.Row(_rows, _font, y, title, second, act));
            y -= string.IsNullOrEmpty(second) ? MenuRows.Height : MenuRows.Height * 1.5f;
        }

        private void Load()
        {
            var save = SaveSystem.Read(SaveSystem.QuickPath);

            if (!SaveSystem.ReturnTo(save))
            {
                Say(Loc.T("Загрузка не началась."));
                return;
            }

            Say(SaveSystem.Arriving ? Loc.T("Загрузка началась.") : Loc.T("Вернулись к записанному."));
            Close();
        }

        /// <summary>Что лежит в гнезде, куда пишет пауза.</summary>
        private static string Where()
        {
            var save = SaveSystem.Read(SaveSystem.QuickPath);
            if (save == null) return Loc.T("Гнездо пустое");

            return string.IsNullOrEmpty(save.Label) ? Loc.T("Запись") : save.Label;
        }

        private static void Say(string line)
            => Object.FindFirstObjectByType<BattleLogUI>()?.Write(line);
    }
}
