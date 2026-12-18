// Assets/Scripts/Editor/DemoWalkthrough.cs
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;
using Sinbinder.Gameplay;

namespace Sinbinder.EditorTools
{
    /// <summary>
    /// Прохождение демо целиком, без человека: от палатки до склепа.
    ///
    /// <see cref="DemoSmoke"/> ловит то, что падает само, но ничего не
    /// нажимает — а пролог с 13 сентября ведётся действиями игрока
    /// (14-HANDOFF §25), и сорок секунд простоя его не проверяют вовсе:
    /// лагерь честно ждёт, пока Греховод выйдет из палатки.
    ///
    /// Здесь игрок действует. Каждый шаг — то, что сделал бы человек,
    /// и условие, по которому видно, что игра ответила. Шаг, не
    /// дождавшийся ответа, пишется как провал с тем, чего ждали, и
    /// прохождение идёт дальше: одна застрявшая доля не должна прятать
    /// поломки в следующих.
    ///
    /// <b>Где автопилот срезает.</b> Героя он переносит, а не ведёт
    /// (<c>NavMeshAgent.Warp</c>), клавиши заменяет вызовами, а кнопки
    /// совета нажимает их же обработчиками. Это проверка того, что
    /// пролог отвечает на действия, а не того, удобно ли до них дойти:
    /// путь ногами проверяет только человек.
    ///
    /// Запуск: <c>-executeMethod Sinbinder.EditorTools.DemoWalkthrough.Run</c>
    /// без <c>-quit</c>. Итог — <c>Logs/demo-walkthrough.txt</c>.
    ///
    /// <b>Со всеми выключателями</b> — <c>RunAll</c> (24 сентября): те же
    /// шаги, но после входа в Play включено всё, что ждёт прогона (голос,
    /// причина, удар, добыча, лагерь, склад). Итог — отдельным файлом,
    /// <c>Logs/demo-walkthrough-all.txt</c>, чтобы сравнить с обычным.
    /// Провал здесь — не обязательно поломка: воин, не расслышавший приказ
    /// издали, так и задуман. Читать, а не верить приговору.
    /// </summary>
    [InitializeOnLoad]
    public static class DemoWalkthrough
    {
        private const string Active = "Sinbinder.DemoWalkthrough.Active";
        private const string AllOn = "Sinbinder.DemoWalkthrough.AllOn";

        private static string Report => SessionState.GetBool(AllOn, false)
            ? "Logs/demo-walkthrough-all.txt"
            : SessionState.GetBool(CampOnly, false) ? "Logs/demo-walkthrough-camp.txt" : "Logs/demo-walkthrough.txt";

        private static readonly string NL = Environment.NewLine;

        private sealed class Step
        {
            public string Name;
            public Action Do;
            public Func<bool> Done;
            public float Limit;

            /// <summary>
            /// Действие можно повторить, если его съел наезд: оно не переносит
            /// и не запускает, а только нажимает то, что игрок нажал бы снова.
            /// </summary>
            public bool Retry;
        }

        /// <summary>С какого мига кадр занят подряд; −1 — свободен.</summary>
        private static float _framedSince = -1f;

        // Суд по делу (06.11): когда начался, шаг суда и с какого мига, снятые кадры.
        private static float _courtSince = -1f, _courtStepSince;
        private static string _courtStep = "";
        private static readonly HashSet<string> _courtShots = new();

        /// <summary>Шаг видел наезд — после него действие стоит повторить.</summary>
        private static bool _framedInStep;

        /// <summary>Снят ли кадр наезда на реплику. Один за прогон.</summary>
        private static bool _heraldShot;

        /// <summary>Кадр 3 постоянного списка снят; с какого мига Хорь ждёт ответа.</summary>
        private static bool _askShot;
        private static float _askSince = -1f;

        /// <summary>Снят ли кадр шара, где гаснут отряды. Один за прогон.</summary>
        private static bool _ballShot;

        /// <summary>Уроки, чья плашка уже снята (опись, 46-UI §1): по кадру на урок.</summary>
        private static readonly HashSet<string> _lessonsShot = new();

        // Дерево с топором: попросили рассказать, сняли кадр, с какого мига.
        private static bool _axeAsked, _axeShot;
        private static string _axeFrame = "дерево с топором — вырезанное";
        private static string _axeTarget = "AxeTree";
        private static float _axeSince;

        // Сторожа глупостей (Guards): что уже сказано и когда смотреть снова.
        private static readonly HashSet<string> _guardSaid = new();
        private static float _guardNext;

        private static float _lastTick;

        private static List<Step> _steps;
        private static int _index;
        private static bool _entered;
        private static float _startedAt;
        private static int _failed, _skipped;
        private static string _skipReason;

        /// <summary>Ошибок и исключений за прогон. Роняют приговор.</summary>
        private static int _errors;

        /// <summary>
        /// Сработавших страховок: шаг прошёл, но не потому, что игра
        /// ответила, а потому, что истёк срок (<see cref="Gameplay.Beat"/>).
        /// Это третье состояние — не провал и не чистота.
        /// </summary>
        private static int _late;

        // ── Замер кадра (автор, 2 октября: «Игра очень нагружает ПК») ──
        //
        // Два замера, потому что редактор в пакетном режиме кадров сам
        // не рисует: камера рисует только по снимку. Кадр прогона — это
        // счёт игры (души, туман, ходьба, бой) без отрисовки; отрисовку
        // меряет Bench — тем же конвейером, кадром 1920×1080.

        /// <summary>Кадр, с которого идёт шаг, и время его начала.</summary>
        private static int _frameFrom;
        private static int _frameSeen;

        /// <summary>Сколько кадров шага сосчитано и сколько они заняли, мс.</summary>
        private static int _stepFrames;
        private static double _stepMs;

        /// <summary>Все кадры прогона, мс — для перцентилей.</summary>
        private static readonly List<float> _frameMs = new();

        /// <summary>
        /// Время скриптов кадра — всех Update игры. Не промежуток между
        /// кадрами и не весь игровой цикл: редактор в пакетном режиме сам
        /// держит кадр около 8 мс, ожидание сидит внутри цикла, и оба замера
        /// показывали его, а не игру (2 октября: 8,4 и 8,2 мс ровно у всех
        /// шагов).
        /// </summary>
        private static Unity.Profiling.ProfilerRecorder _loop;

        /// <summary>Шаги и их средний кадр, мс.</summary>
        private static readonly List<(string Step, double Ms)> _stepCost = new();

        static DemoWalkthrough()
        {
            if (!SessionState.GetBool(Active, false)) return;

            Application.logMessageReceived += Catch;
            EditorApplication.update += Tick;
        }

        public static void Run() => Begin(false);

        /// <summary>То же прохождение со всеми выключателями дня.</summary>
        public static void RunAll() => Begin(true);

        /// <summary>Короткий прогон: только лагерь, до тревоги шара.</summary>
        public static void RunCamp() => Begin(false, campOnly: true);

        private const string CampOnly = "Sinbinder.DemoWalkthrough.CampOnly";

        private static void Begin(bool all, bool campOnly = false)
        {
            SessionState.SetBool(AllOn, all);
            SessionState.SetBool(CampOnly, campOnly);

            // Проверки идут молча. Прогон и дымовая проверка входят
            // в Play со всем звуком игры — рог, голоса, бой, — идут
            // по десять минут и в любое время суток; автор попросил
            // не шуметь дважды.
            //
            // <b>Глушим не громкость слушателя, а звук редактора.</b>
            // `AudioListener.volume`, выставленный здесь, не доживает
            // до игры: вход в Play перезагружает домен и сбрасывает
            // статику к значению из настроек проекта. Ровно поэтому
            // первая правка 20 сентября не сработала, и звук пугал
            // автора снова. `EditorUtility.audioMasterMute` — та самая
            // кнопка «Mute Audio» в редакторе, она Play переживает.
            EditorUtility.audioMasterMute = true;
            AudioListener.volume = 0f;
            File.WriteAllText(Report, "");
            SessionState.SetBool(Active, true);

            EditorSceneManager.OpenScene("Assets/Scenes/Prologue_Camp.unity");
            EditorApplication.isPlaying = true;

            Application.logMessageReceived += Catch;
            EditorApplication.update += Tick;
        }

        private static void Write(string line)
            => File.AppendAllText(Report, "[" + Time.realtimeSinceStartup.ToString("F0") + "] " + line + NL);

        private static string _lastLine;

        /// <summary>
        /// Реплика с полосы — в отчёт, под шагом, в котором сказана: сценарий демо целиком
        /// для вычитки (58-ROADMAP, КТ1 п. 12 — «каждая к месту, говорящий знает, о чём говорит»).
        /// </summary>
        private static void Line(string who, string line, bool thought)
        {
            if (string.IsNullOrEmpty(line) || line == _lastLine) return;
            _lastLine = line;
            string text = System.Text.RegularExpressions.Regex.Replace(line, "<[^>]+>", "").Replace('\n', '/');
            Write("    [РЕПЛИКА] " + (thought ? "(мысль) " : string.IsNullOrEmpty(who) ? "" : who + ": ") + text);
        }

        private static void Tick()
        {
            if (!SessionState.GetBool(Active, false)) return;
            if (!EditorApplication.isPlaying) return;

            if (_steps == null)
            {
                UI.Letterbox.Said -= Line;
                UI.Letterbox.Said += Line;
                _lastLine = null;
                _steps = Build();
                _index = 0;
                _entered = false;
                _failed = _skipped = 0;
                _skipReason = null;
                _errors = 0;
                _late = 0;
                _framedSince = -1f;
                _courtSince = -1f;
                _courtStep = "";
                _courtShots.Clear();
                _heraldShot = false;
                _askShot = false;
                _askSince = -1f;
                _ballShot = false;
                _startSeen = -1f;
                _startShot = false;
                _lessonsShot.Clear();
                _mapSeen = -1f;
                _mapShot = _mapSendAttempted = false;
                _mapView = null;
                _mapProblem = null;
                _flapShot = false;
                _logoShot = false;
                _guardSaid.Clear();
                _guardNext = 0f;
                _roadsScene = null;
                _still.Clear();
                ResetHandChecks();
                _lessonSince = -1f;
                _lessonStuckTold = false;
                _frameMs.Clear();
                _stepCost.Clear();
                if (_loop.Valid) _loop.Dispose();
                _loop = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Scripts, "BehaviourUpdate");

                // Выключатели сбрасываются при входе в Play
                // (SubsystemRegistration), поэтому включаются здесь,
                // уже в игре, а не в Run.
                if (SessionState.GetBool(AllOn, false))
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
                    Write("=== ПРОХОЖДЕНИЕ СО ВСЕМИ ВЫКЛЮЧАТЕЛЯМИ: голос, причина, удар, добыча, лагерь, склад, уроки, связывание, вылазки ===");
                }
                else Write("=== ПРОХОЖДЕНИЕ ===");
            }

            if (_index >= _steps.Count)
            {
                Finish();
                return;
            }

            Sample();
            Opening();
            Guards();
            AxeWatch();

            var step = _steps[_index];

            // Кадр занят — наезд разговора, поступка или реплики Каргана
            // (Herald, 26 сентября). Игрок в этот миг тоже ждёт: мир стоит,
            // щелчок и экран вещей не отвечают. Прогон ждёт с ним и срок
            // шага на это не тратит. Не дольше полуминуты подряд: застрявший
            // кадр иначе запер бы прогон молча.
            float now = Time.realtimeSinceStartup;
            float tick = Mathf.Max(0f, now - _lastTick);
            _lastTick = now;

            // Суд по делу (Gameplay.CourtCaller): мир стоит, пока суд идёт. Прогон
            // ждёт с игроком и срок шага не тратит; кадры — слово судей и вердикт.
            if (SoulCourt.Sitting)
            {
                if (_courtSince < 0f)
                {
                    _courtSince = now;
                    Write("  [СУД ПО ДЕЛУ] " + CourtCaller.Last + (SoulCourt.Brief ? " — короткий" : " — полный"));
                }
                if (SoulCourt.Step != _courtStep) { _courtStep = SoulCourt.Step; _courtStepSince = now; }
                float wait = _courtStep == "verdict" ? 5f : 2.5f;
                if ((_courtStep == "stance" || _courtStep == "verdict") && now - _courtStepSince > wait
                    && _courtShots.Add(_courtStep))
                    Snap("суд по делу — " + (_courtStep == "stance" ? "слово судей" : "вердикт"));
                if (now - _courtSince < 240f)
                {
                    if (_entered) _startedAt += tick;
                    return;
                }
            }
            else if (_courtSince >= 0f)
            {
                Write($"  [СУД ПО ДЕЛУ] кончился за {now - _courtSince:F0} с; итог — {SoulCourt.Outcome}; голосовали: {SoulCourt.Bench}");
                _courtSince = -1f;
            }

            var frame = Dialogue.DialogueCameraController.Instance;
            bool framed = (frame != null && frame.InDialogue) || Herald.Busy;
            if (framed)
            {
                if (_framedSince < 0f) _framedSince = now;

                // Кадр наезда на реплику — один за прогон, когда полосы уже
                // выехали и строка легла: шаги снимаются после наезда,
                // и без этого его не видел бы никто.
                if (!_heraldShot && Herald.Busy && frame != null && frame.InDialogue
                    && now - _framedSince > 1.2f)
                {
                    _heraldShot = true;
                    Snap("реплика с наездом");
                }

                // Кадр шара — один за прогон, на вспышке второго огня
                // (CrystalBall.Gaze): первый уже погас, третий ещё горит.
                // Гибель отрядов шаги не снимают — она идёт внутри шага.
                if (!_ballShot && CrystalBall.Gazing && now - CrystalBall.GazeSince > 3.95f)
                {
                    _ballShot = true;
                    Snap("шар — отряды гаснут");
                }

                // Кадр 3 постоянного списка (58-ROADMAP): разговор с выбором — Хорь
                // спиной, знамя в кадре, ответы на экране. Ответ сам придёт через
                // три секунды — снимаем посередине.
                if (!_askShot && RatBanner.Asking)
                {
                    if (_askSince < 0f) _askSince = now;
                    else if (now - _askSince > 1.4f) { _askShot = true; Snap("КТ 3 — разговор с выбором"); }
                }

                // За картами (CardTable): кадр, когда камера доехала и прозвучала
                // первая реплика, — и встать: шаг ждёт именно этого.
                if (!_cardsShot && CardTable.Watching && now - _framedSince > 2.6f)
                {
                    _cardsShot = true;
                    Snap("за картами");
                    CardTable.Instance?.StandUp();
                }

                // Вызов Каргана: миг держит кадр, и шаг его не видит — снимаем здесь.
                ChallengeFrames();
                if (now - _framedSince < 30f)
                {
                    if (_entered) { _startedAt += tick; _framedInStep = true; }
                    return;
                }
            }
            else _framedSince = -1f;

            // Урок стоп-кадром (docs/36-LESSONS.md): мир стоит, пока игрок
            // не сделает глагол урока. Прогон делает его сам, как игрок,
            // и срок шага на это не тратит. Не дольше минуты: урок, который
            // не кончается, — это застрявшее демо, и отчёт обязан это сказать.
            if (Lesson.Holding)
            {
                if (_lessonSince < 0f)
                {
                    _lessonSince = now;
                    _lessonWarped = false;
                    Write("  [УРОК] " + Lesson.Now + ": мир стоит, кольцо по Греховоду");
                }
                // Опись (46-UI §1): плашка каждого урока — по кадру за прогон.
                // Был один кадр на прогон, и какой урок в него попадал, решал
                // порядок: 15 октября вторым прогоном — обмен, у которого своей
                // плашки нет, а плашка жатвы осталась несфотографированной.
                if (now - _lessonSince > 1.0f && _lessonsShot.Add(Lesson.Now.ToString()))
                    Snap("опись — плашка урока " + Lesson.Now);
                if (now - _lessonSince < 60f)
                {
                    Learn(now - _lessonSince);
                    if (_entered) _startedAt += tick;
                    return;
                }
                if (!_lessonStuckTold)
                {
                    _lessonStuckTold = true;
                    _failed++;
                    Write("  [ЗАСТРЯЛО] урок " + Lesson.Now + " не кончился за минуту — мир стоит");
                    Shot("ЗАСТРЯЛО урок");
                }
            }
            else if (_lessonSince >= 0f)
            {
                UI.WarriorTooltipUI.Pinned = null;
                Write("  [УРОК] кончился за " + (now - _lessonSince).ToString("F0") + " с — мир идёт");
                _lessonSince = -1f;
            }

            if (!_entered)
            {
                _entered = true;
                _framedInStep = false;
                _startedAt = Time.realtimeSinceStartup;
                _frameFrom = Time.frameCount;
                _stepFrames = 0;
                _stepMs = 0;

                try { step.Do?.Invoke(); }
                catch (Exception e) { Write("  [ОШИБКА ШАГА] " + step.Name + ": " + e.Message); }
            }

            bool done;
            try { done = step.Done == null || step.Done(); }
            catch (Exception e) { Write("  [ОШИБКА ПРОВЕРКИ] " + step.Name + ": " + e.Message); done = false; }

            if (!done && _framedInStep && step.Retry)
            {
                // Действие попало под наезд и не сработало — нажать ещё раз,
                // как нажал бы игрок. Только если шаг ещё не сделан: второе
                // нажатие по сделанному закрыло бы открытое.
                _framedInStep = false;
                try { step.Do?.Invoke(); }
                catch (Exception e) { Write("  [ОШИБКА ШАГА] " + step.Name + ": " + e.Message); }
                return;
            }

            float spent = Time.realtimeSinceStartup - _startedAt;

            if (done)
            {
                CompleteStep(step.Name, spent);
                Next();
                return;
            }

            if (spent >= step.Limit)
            {
                Cost(step.Name);
                _failed++;
                Write("  [ЗАСТРЯЛО] " + step.Name + " — не дождались за " + step.Limit.ToString("F0") + " с");
                Shot("ЗАСТРЯЛО " + step.Name);
                Dump();
                Next();
            }
        }

        // Пропуск — не успех и не ошибка. Например, одиночный состав без
        // пригодного старшего не доказывает, что отправка отряда работает.
        private static bool SkipStep(string reason)
        {
            _skipReason = reason;
            return true;
        }

        private static void CompleteStep(string name, float spent)
        {
            Cost(name);
            if (_skipReason != null)
            {
                _skipped++;
                Write("  [ПРОПУЩЕНО] " + name + ": " + _skipReason);
                return;
            }
            Write("  [ГОТОВО] " + name + " — за " + spent.ToString("F0") + " с");
            Shot(name);
        }

        private static void Next()
        {
            if (_mapView != null) CloseProbeMap();
            _skipReason = null;
            _index++;
            _entered = false;
        }

        private static void Finish()
        {
            // Приговор обязан считать то, что отчёт записал. До 17 сентября
            // _failed рос только на истёкшем шаге, а ошибки и сработавшие
            // страховки уходили в отчёт и на приговор не влияли: прогон,
            // в котором каждый кадр летит NullReferenceException, печатал
            // «ПРОЙДЕНО ЦЕЛИКОМ» и выходил с нулём. Для инструмента,
            // который проходит демо **без человека**, приговор — всё,
            // что видно (14-HANDOFF.md §26).
            //
            // Состояний три, а не два. Страховка — не провал: шаг прошёл,
            // игра не развалилась. Но и не чистота: игрок на этом месте
            // не сделал того, ради чего шаг существует, и назвать это
            // «пройдено целиком» — соврать.
            Frames();

            Write(ReportVerdict(_failed, _errors, _late, _skipped));

            SessionState.SetBool(Active, false);
            UI.Letterbox.Said -= Line;
            EditorApplication.update -= Tick;
            EditorApplication.isPlaying = false;
            EditorApplication.delayCall += () => EditorApplication.Exit(_failed == 0 && _errors == 0 ? 0 : 1);
        }

        private static string ReportVerdict(int failed, int errors, int late, int skipped)
        {
            string omissions = skipped > 0 ? ", пропущено — " + skipped : "";
            if (failed != 0 || errors != 0)
                return "=== КОНЕЦ: застряло шагов — " + failed + ", ошибок — " + errors
                    + ", страховок — " + late + omissions + " ===";
            if (late != 0)
                return "=== ПРОШЛО НА СТРАХОВКАХ: сработало — " + late + omissions
                    + ". Демо не разваливается, но эти шаги игра не отработала. Искать [ПРОЛОГ] выше ===";
            return skipped > 0
                ? "=== ПРОЙДЕНО С ПРОПУСКАМИ: не проверено шагов — " + skipped + " ==="
                : "=== ПРОЙДЕНО ЦЕЛИКОМ ===";
        }

        // ─────────────────────────────── шаги ───────────────────────────────

        private static List<Step> Build()
        {
            // Со всеми выключателями — ещё и то, что план 25 сентября
            // оставлял рукам (28-ORDERS, этап 2): лагерь живёт, приказ
            // издали с прогнозом, «Мародёр» до экрана сундука, смерть
            // и «С начала доли». В обычном прогоне этих шагов нет: он
            // остаётся тем, на который ссылается ПОКАЗ.md.
            bool all = SessionState.GetBool(AllOn, false);

            var steps = new List<Step>
            {
                // ── Лагерь ──
                // Вопрос о сохранении — первое, что видит игрок, и первое,
                // на что отвечает прогон. Нажимаем каждый кадр, пока он
                // висит: сцена грузится не мгновенно, и одного нажатия
                // в начале шага могло бы не хватить.
                S("ответили на вопрос о сохранении", null, StartAnswered, 30f),

                S("лагерь загрузился, заставка ушла", null, () =>
                {
                    if (!(Scene("Prologue_Camp") && SinbinderPlayer.Exists
                          && !Sinbinder.UI.PrologueTitleUI.Showing && !Paused())) return false;
                    LookWorks();
                    return true;
                }, 30f),

                // Проверяем то, что должно было случиться, а не то, что
                // мы попросили: Done = () => true означал шаг, который
                // не может провалиться, — а таких в списке проверок
                // быть не должно вовсе.
                // Проснулся он в палатке (с 27 сентября) и выходит из неё
                // сам — ногами по навмешу, а не переносом: так прогон
                // проверяет, что пол внутри есть и выход не заперт стенами
                // (DemoSceneBuilder.Furnish).
                // Сон (п. 22 отзыва 21.10): темнота и огонёк, к нему идут; проснулся
                // у постели — F, поднялся. Автопилот сна — вместо клавиш W и F.
                // Свет за спиной (автор, 07.11): подождал подсказку «обернитесь» — обернулся.
                S("сон: свет сзади, подсказка обернуться", () => OpeningReveal.Autopilot = true,
                  () => OpeningReveal.TurnHintShown, 15f),
                S("сон: огонёк на полпути", null,
                  () => OpeningReveal.DreamProgress > 0.55f, 25f),
                S("сон: проснулся у постели, полог над головой", null,
                  () => OpeningReveal.Lying, 15f),
                S("сон: поднялся", null,
                  () => !OpeningReveal.Lying && !OpeningReveal.Dreaming, 10f),

                // Вещи шатра на F (п. 24 отзыва 21.10): карта, банки, постель.
                S("шатёр: карта на столе — прочли", GoToMap, MapRead, 40f),

                // Меч со стойки у входа (п. 23 отзыва 21.10): F — в ножны на пояс,
                // B — наголо. Проверяем, что встал в руку, и снимаем кадр наголо.
                S("Греховод взял меч у входа", TakeSword, SwordDrawn, 10f),

                S("Греховод вышел из палатки", WalkOutOfTent,
                  () => OutOfTent() && !Paused(), 15f),

                S("Греховод с мечом наголо", null, SwordPortrait, 5f),

                // Крысиное семейство (v306): мать и пятеро выходят к порогу через
                // 2,45 с после подъёма. Кадр — глазами Греховода, на мать.
                S("крысы: мать и пятеро у палатки", null, RatsShown, 40f),

                // ── Мышь ──
                // До 24 сентября прогон не касался мыши вовсе, и двенадцать
                // дней без коллайдеров у воинов (13-DRIFT, восьмая) прошли
                // сквозь все его зелёные отчёты. Нажатий ввод Unity в прогоне
                // не принимает, поэтому проверяется путь, по которому идёт
                // щелчок: луч из камеры попадает в воина, и выделение тем же
                // методом, что зовёт щелчок, даёт круг у ног.
                S("мышь: луч от камеры попадает в воина", null,
                  () => RayFinds(w => w.Team == Team.Player && !(w is SinbinderPlayer)), 10f),

                S("мышь: выделенный получает круг", SelectOneOwn,
                  () => SelectedWithRing(), 5f),

                S("провожатый дошёл, лагерь пошёл дальше", null,
                  () => CampOpening.EscortArrived, 40f),

                // Знамя «Крыс» (28-ORDERS, 23.10): стихло — Хорь подходит сам,
                // поворачивается спиной, в кадре знамя. Ответ — автопилот (1).
                // Кадр — на второй строке, когда он стоит спиной. Сразу за
                // провожатым: позже сцена успевает пройти до шага, без кадра.
                S("у огня: Хорь назвал отряд Крысами", null, BannerNamed, 90f),

                S("лагерь: балалайка у костра, глаза Каргана", null, CampLooks, 5f),

                // Клип «вызов» для арьергарда Каргана (28-ORDERS, 26.10): удары в щит,
                // руки в стороны. Кадр — через две секунды, когда руки разведены.
                S("лагерь: Карган — вызов (клип)", RavenChallenge, RavenChallengeShot, 6f),

                // КТ1, п. 10: «Вызов» Каргана по мерке шара — свет, пауза, крупный
                // план. В прогоне Карган в побеге не отказывается, и мига не бывает;
                // показываем его здесь, в тихом лагере: в набеге глашатай держит мир
                // на паузе очередью строк дольше двадцати секунд (w0511c).
                S("вызов: миг арьергарда — кадры", null, ChallengeShown, 40f),
                S("лагерь: Одноглазый Хорь — повязка", null, OneEyeShot, 3f),

                // Пластинки (37-DEMO §8; автор, 27.10): скрытая «Лунная соната» у граммофона,
                // F — играет, тема лагеря молчит; и сама луна в небе — кадр глазами.
                S("шатёр: пластинка поднята, граммофон играет", RecordAndPlay, RecordPlaying, 6f),
                S("небо: луна глазами Греховода", null, MoonShot, 3f),

                // Котёл (автор, 27.10: «интерактивный») и палатки, в которые можно зайти («все»).
                S("лагерь: котёл и палатки", null, PotAndTents, 3f),

                // Бревно у огня (автор, 26.10 и 27.10: «на брёвна по-прежнему нельзя сесть»).
                S("лагерь: Греховод на бревне у огня", SitOnLog, SatOnLog, 5f),
                S("лагерь: встал с бревна", LogSeat.Rise, RoseFromLog, 2f),

                // Учебник с гифками (автор, 28.10): серии кадров — Reel, гифки — Tools/shots/gif.py.
                S("учебник: сесть на бревно", ReelLog, () => ReelDone(LogSeat.Rise), 10f),
                S("учебник: полено в костёр", ReelStoke, () => ReelDone(null), 9f),
                S("учебник: колодец смывает варево", ReelWell, () => ReelDone(null), 9f),
                S("учебник: полка по взгляду", ReelShelf, ReelShelfTick, 12f),

                // Приметы (облачная, 26.10; автор): ворон на плече Каргана, Гурт тенью за Хорем,
                // Ждан с балалайкой — проверить, что встали.
                S("лагерь: ворон, тень Гурта, балалайка Ждана", null, Habits, 3f),
                // Ждан берёт балалайку и садится на бревно, а не в воздух (автор, 28.10) — ждём и снимаем.
                S("лагерь: Ждан сел с балалайкой на бревно", ZhdanHour, ZhdanSeated, 40f),
                S("КТ: общий план лагеря", null, CheckpointCamp, 5f),

                // Ворон летает (автор, 27.10: «ворон не улетает и не прилетает»): поднять и снять в полёте.
                S("лагерь: ворон слетел с плеча", RavenUp, RavenAloft, 8f),
                // Сел на ветку или на конёк (автор, 28.10: «садился бы на ветки») — кадр смотреть глазами.
                S("лагерь: ворон сел посидеть", null, RavenPerched, 30f),
                S("учебник: ворон чистит перья", ReelPreen, () => ReelDone(null), 13f),
                S("учебник: ворон кружит", ReelRaven, () => ReelDone(null), 10f),

                // Глаза в небе (автор, 27.10) — загадка без слов. Позвать раньше часа и снять.
                S("небо: глаза проступили", () => { SkyEyes.Summon(); _eyesAt = Time.realtimeSinceStartup; }, EyesShot, 12f),

                // Примета Марги Копателя (28-ORDERS, 26.10): в свой час — на коленях
                // у ямки на краю поляны. Кадр — портрет, пока копает.
                S("лагерь: Марга копает у края", null, DiggerSeen, 90f),

                // Огонь души выделенного — банка в 3D (26.10). Кадр панели.
                S("панель: банка души у выделенного", SelectOneOwn, JarShot, 6f),

                // «Все видят знамя по-разному» (28-ORDERS, 26.10): раз в 9 с —
                // строка над головой у того, кто ближе 12 м к Хорю. Кадр — первое
                // облачко (снимает сам шаг, когда готов).
                S("лагерь: о знамени — первое облачко", null, () => RatBanner.OpinionsSaid > 0, 60f),

                S("Карган позвал к шару", null,
                  () => Summoned(), 15f),
            };

            // Лагерь живёт только до совета: назначен старший — шар ведёт
            // сцену (CrystalBall.Leading) до самого разгрома, и CampLife молчит.
            // Значит, пять минут в лагере — здесь, пока Карган ждёт у стола.
            if (all)
            {
                // Опись экранов (46-UI §1): состояния, которых шаги не снимают.
                steps.Add(S("опись: воин, группа, Греховод, пауза", InventoryStart, InventoryDone, 20f));
                steps.Add(S("лагерь: пять минут игры — ходят и говорят", WatchCamp, CampDone, 400f));
                steps.Add(S("лагерь: за картами — подсесть посмотреть", GoToCards, AtCards, 40f));
                steps.Add(S("приказ издали: прогноз, отказы, причины", OrderFromAfar, FarOrderDone, 60f));
                // Шёпот отказавшему (60-TEMPTATION): мягко — отказов может и не быть.
                steps.Add(S("шёпот: отказавшему — по его греху", null, Whispered, 12f));
            }

            // Дерево с топором — и в обычном прогоне: F у вещи не за выключателем.
            steps.Add(S("лагерь: дерево с топором — прочли вырезанное", GoToAxeTree, AxeTreeRead, 60f));
            steps.Add(S("лагерь: пешка в палатке — заговорила", GoToPawn, AxeTreeRead, 90f));

            // За картами сидят (автор, 21.10: «ни разу не увидел, чтобы воины сидели
            // за картами»). Стол зовёт компанию сам (CampLife.Company) — ждём, кадр.
            steps.Add(S("лагерь: за картами сидят", null, () =>
            {
                var table = CardTable.Instance;
                var w = table != null ? table.AnySeated() : null;
                if (w == null)
                {
                    // Раз в 20 с — кто за картами и почему не сел.
                    if (table != null && Time.realtimeSinceStartup > _cardsNext)
                    {
                        _cardsNext = Time.realtimeSinceStartup + 20f;
                        var who = new List<string>();
                        foreach (var p in table.Players())
                        {
                            float seat = float.MaxValue;
                            foreach (Transform s in table.transform)
                                if (s.name == "Сиденье") seat = Mathf.Min(seat, CampFocus.GroundDistance(p.transform.position, s.position));
                            var ag = p.GetComponent<NavMeshAgent>();
                            who.Add($"{p.DisplayName} ({p.Shell}, до сиденья {seat:0.0} м, скорость {(ag != null ? ag.velocity.magnitude : -1f):0.0})");
                        }
                        Write("  [КАРТЫ] за столом: " + (who.Count == 0 ? "никого" : string.Join("; ", who)));
                    }
                    return false;
                }
                Write($"  [КАРТЫ] сидят за картами: {table.SeatedCount}");
                Sinbinder.Utilets.Snapshot.Portrait("Docs/Образцы/облик в игре", "за картами — сидит", w.transform);
                return true;
            }, 300f));   // тянет по греху; первым часто приходит призрак, а он не садится

            steps.AddRange(new[]
            {
                S("Греховод у стола", () => HeroTo(Ball()?.transform, 1.5f),
                  () => Ball() != null && Ball().PlayerIsClose(), 5f),

                S("совет открыт", () => Council()?.Open(),
                  () => CouncilPanelOpen(), 5f),

                S("старший назначен", ChooseCommander,
                  () => !string.IsNullOrEmpty(SquadRoster.CommanderName), 5f),

                S("Греховод у сундука", () => { HeroTo(Chest()?.transform, 1.2f); Chest()?.Open(); },   // с 21.10 — по F, не сам
                  () => TrophyChest.Looted, 15f),

                // Сундук-склад (выключатель «склад»): экран сундука обязан
                // открыться сам и держит паузу — автопилот берёт одну вещь
                // и закрывает его. Без вещи в мешке обмену ниже нечего было
                // отдать, и шаг обмена при складе проходил впустую
                // (14-HANDOFF §105.4). Без склада шаг проходит сразу.
                // Кадр — до того, как экран закрыт: кадр шага снимается после
                // проверки, и экранов сундука и вещей на них не было ни разу.
                S("склад: экран сундука открылся", null, () =>
                {
                    if (!TrophyChest.Store) return true;
                    if (!GearSettled()) return false;
                    Snap("склад — экран сундука");
                    ChestOpened();
                    UI.GearPanel.Dismiss();
                    return true;
                }, 10f),

                // Крышка — вверх, а не задняя стенка вниз (автор, 27.10). Кадр вблизи.
                S("сундук Марги открыт — крышка поднята", null, ChestLidShot, 4f),
            });

            // Стык §93: «Мародёр» за клад ставит свою паузу, и экран сундука
            // обязан ждать её конца, а не лечь поверх.
            if (all)
                steps.Add(S("склад: «Мародёр» — до экрана сундука, не поверх", null, CeremonyVerdict, 30f));

            steps.AddRange(new[]
            {

                // ── Вещи и прогноз (24 сентября): экраны, которые без рук
                // автора не открывал никто. Автопилот зовёт их напрямую,
                // клавиш и мыши у него нет. ──
                // Повторяемый: «выделить и нажать I» наезд тревоги мог съесть
                // (прогон 26 сентября) — игрок нажал бы снова.
                Retried(S("вещи: I у выделенного — экран открылся", () =>
                {
                    SelectOneOwn();
                    UI.GearPanel.Toggle();
                }, () =>
                {
                    if (!GearSettled()) return false;
                    Snap("вещи — экран выделенного");
                    UI.GearPanel.Dismiss();
                    SelectionManager.Instance?.Drop(_clicked);
                    return true;
                }, 5f)),

                S("вещи: разговор вблизи и обмен", TalkAndHand, () =>
                {
                    if (!GearSettled()) return false;
                    Snap("вещи — обмен вблизи");
                    UI.GearPanel.Dismiss();
                    return true;
                }, 5f),

                // Сценарий 30 сентября: после сундука Карган напоминает о долге,
                // и долг отдают лично — меню разговора, пункт 2.
                S("лагерь: долг отдан из рук в руки", PayDebtInCamp, () =>
                {
                    var w = CampOpening.Debtor();
                    if (w != null && w.UnpaidMissions > 0) return false;
                    if (UI.GearPanel.Open && !GearSettled()) return false;
                    if (UI.GearPanel.Open) { Snap("разговор — долг отдан"); UI.GearPanel.Dismiss(); }
                    return true;
                }, 5f),

                S("прогноз на панели приказов", ForecastSquad, ForecastShown, 5f),

                // Язык суда в лагере (63-TEACHING, п. 3–4): малые весы над головой и строка
                // весов в подсказке — кадром. Отказа в лагере может и не случиться, а увидеть
                // их глазами надо: весы показываются над тем, кто только что решил по приказу.
                S("опись: весы над головой и подсказка", CampScales, CampScalesShown, 10f),

                S("тревога после сундука", null,
                  () => Ball() != null && Ball().IsAlarmed, 30f),

                // С 24 сентября разгром — событие лагеря, а не новая сцена
                // (RaidEvent); отдельной сцены набега нет вовсе.
                S("Греховод у горящего шара", () => HeroTo(Ball()?.transform, 1.5f),
                  () => RaidEvent.Running && !Paused() && Faced(Ball() != null ? Ball().transform.position : (Vector3?)null), 60f),

                // ── Набег ──
                S("набег: охотники вышли", null,
                  () => Enemies() > 0 && Faced(NearestEnemy()), 30f),

                // Приказ «бить» — луч в охотника. Только в видимого: того,
                // кто в тумане, щелчком не достать, и так задумано (§67).
                S("мышь: луч попадает в видимого охотника", null,
                  () => RayFinds(w => w.Team == Team.Enemy && !FogOfWar.Hides(w)), 60f),
            });

            // Смерть Греховода посреди разгрома — и «С начала доли» (§101):
            // разгром заново, отряд с теми же вещами. Дальше прогон идёт
            // по перезапущенному разгрому, как игрок после кнопки.
            // После луча, а не до: перезапущенную первую волну отряд успевал
            // положить сам, прежде чем охотник попадал в кадр, — и проверять
            // луч становилось не на ком (14-HANDOFF §108).
            if (all)
            {
                steps.Add(S("смерть: Греховод пал — экран конца", KillHero,
                            () => UI.GameOverUI.Shown, 20f));
                steps.Add(S("смерть: «С начала доли» — разгром заново, вещи те же", AgainPart,
                            PartRestarted, 90f));
            }

            steps.AddRange(new[]
            {
                S("набег: первая волна положена", AttackAll,
                  () => Enemies() == 0 && FirstWaveOver(), 150f),

                // Навык Каргана (28-ORDERS, 26.10, п. 9): было ли «вороньим следом».
                // Не провал, если не понадобилось: беды у Греховода могло не случиться.
                S("набег: Карган вороньим следом — было ли", null, () =>
                {
                    Write(CrowStep.Used > 0
                        ? $"  [ВОРОН] вороньим следом — раз: {CrowStep.Used}"
                        : "  [ВОРОН] вороньим следом не понадобилось");
                    return true;
                }, 2f),

                // Знамя «Крыс» — пал и поднял (28-ORDERS, 23.10, п. 3). Хорь сам
                // не гибнет — кладём его: знамя должно встать воткнутым там, где
                // он упал, а Греховод, подойдя, — понести его на спине. Хорь ушёл
                // с вылазкой (прогон -All) — знамя с ним, шаги пропускаются.
                S("знамя: Хорь пал — знамя воткнуто", KillBearer, PlantedShot, 10f),
                // Поднимает по F (автор, 23.10) — подойти и нажать, как игрок.
                S("знамя: Греховод поднял", () =>
                  {
                      if (RatBanner.Planted != null && SinbinderPlayer.Instance != null)
                          Warp(SinbinderPlayer.Instance.gameObject, RatBanner.PlantedAt + Vector3.back * 0.8f);
                  },
                  () =>
                  {
                      if (_bearerAway) return true;
                      RatBanner.Lift();   // F у знамени
                      return RatBanner.BySinbinder && HeroShot("знамя — у Греховода");
                  }, 10f),

                // SoulManager.Instance == null раньше засчитывался за успех:
                // нет жнеца в сцене — значит души собраны. Это «ноль вместо
                // события», против которого весь проект. Нет его — шаг
                // обязан застрять, и в отчёте будет видно почему.
                S("набег: души собраны", HarvestAll,
                  () => SoulManager.Instance != null
                        && (SoulManager.Instance.FadingCount == 0
                            || Core.Satchel.FreeJar() < 0), 90f),

                // Мешки павших (облачная, 26.10) и кошели убитых наклоном с душой (решение 27.10).
                S("набег: мешки павших, кошель Греховода", null, () =>
                {
                    int bags = UnityEngine.Object.FindObjectsByType<FallenBag>(FindObjectsSortMode.None).Length;
                    int gold = Sinbinder.Inventory.PlayerInventory.Instance != null ? Sinbinder.Inventory.PlayerInventory.Instance.Gold : -1;
                    Write($"  [МЕШКИ] на поле мешков павших: {bags}; в кошеле Греховода: {gold}");
                    return true;
                }, 3f),

                S("набег: подкрепление вышло и край открыт", null,
                  () => EscapeZone.Active != null && EscapeZone.Active.Open, 20f),

                S("набег: отряд у края", SquadToEscape,
                  () => Scene("Crypt_Entrance"), 45f),

                // ── Склеп ──
                // Сперва потеря, потом дело (docs/37-DEMO.md §0, 10 октября):
                // склеп встречает отряд словами о Каргане и «нас мало».
                S("склеп: встретили — потеря и «нас мало»", null,
                  () => !CryptArrival.Running, 60f),
                S("КТ: дверь склепа и луч", null, CheckpointCrypt, 5f),

                S("склеп: знамя на Греховоде", null,
                  () => _bearerAway || (RatBanner.BySinbinder && HeroShot("знамя — в склепе")), 5f),

                // Мастерская (выключатель «связывание»): «нас мало» — и ответ
                // на это до платы. Без выключателя шаг сделан сразу.
                S("склеп: мастерская — воин поднят", BindInCrypt,
                  () => !Crypt.CryptWorkshop.Waiting, 20f),

                // Плата — после поднятого, когда ему дали постоять.
                S("склеп: спросили о плате", null,
                  () => SalaryOpen(), 20f),

                // Плата лично (решение автора 30 сентября): панель открывает
                // плату из рук в руки, платят в разговоре, кончается у алтаря.
                S("склеп: плата — лично", PaySalary,
                  () => UI.SalaryPanelUI.Payday || UI.SalaryPanelUI.Answered, 5f),

                S("склеп: заплачено из рук в руки", PayInCrypt, () =>
                {
                    if (UI.GearPanel.Open && !GearSettled()) return false;
                    if (UI.GearPanel.Open) { Snap("склеп — плата за вылазку"); UI.GearPanel.Dismiss(); }
                    return true;
                }, 5f),

                // С 24 сентября эпилог ждёт шага: Греховод входит в зал.
                // Раньше он приходил по часам, и прогон просто ждал.
                S("склеп: Греховод у алтаря", () => HeroTo(Altar(), 1.5f),
                  () => SinbinderPlayer.Exists && Altar() != null
                     && CampFocus.GroundDistance(SinbinderPlayer.Where,
                                                 Altar().position) <= 3.5f, 5f),

                // У алтаря плата кончена: кому не заплачено — запомнит.
                S("склеп: плата кончена у алтаря", null, () =>
                {
                    if (!UI.SalaryPanelUI.Answered) return false;
                    Write($"  [ПЛАТА] плата кончена; идёт ли ещё: {(UI.SalaryPanelUI.Payday ? "ДА" : "нет")}");
                    return true;
                }, 5f),

                S("склеп: конец демо показан", null,
                  () => DemoEndShown(), 60f),

                // Песочница после истории (docs/37-DEMO.md §0): «Остаться
                // в склепе», вернувшиеся входят, стол встаёт. Без выключателя
                // «вылазки» кнопки нет — обычный прогон явно пропускает оба шага.
                S("песочница: остались в склепе", PressStay, SandboxStayed, 10f),

                // Карта: обоз, если хватает людей, иначе первая точка,
                // на которую хватает.
                S("песочница: вылазка отправлена", null, MapThenSend, 20f),

                // ── Второй показ ──
                // «Начать сначала» с эпилога — путь, которым демо показывают
                // второй раз. После полного прохождения статика могла остаться
                // грязной (отряд, подсказки, отъезд камеры), а конец держит
                // мир своей паузой: проверяем, что лагерь встаёт заново.
                S("эпилог: «Начать сначала» — снова вопрос о сохранении", PressAgain,
                  () => Scene("Prologue_Camp") && Sinbinder.UI.StartPanel.Waiting, 30f),

                S("новая игра: лагерь встал заново, девять у костра", null, FreshCamp, 40f),

                // Автор, 26.10: «если начать сначала — всё ломается: голоса, диалоги, предметы».
                S("новая игра: прошлое забыто — мешок, стойка, звук, первые фразы", null, ForgotPast, 5f),
            });

            // Короткий прогон — только лагерь, до тревоги шара (автор, 22 октября:
            // полный идёт 7–8 минут, для правки облика или лагеря это лишнее).
            // Сторожа, портреты лагеря и кадры — те же.
            if (SessionState.GetBool(CampOnly, false))
            {
                int cut = steps.FindIndex(s => s.Name == "Греховод у горящего шара");
                if (cut > 0) steps.RemoveRange(cut, steps.Count - cut);
            }

            return steps;
        }

        /// <summary>
        /// Поднять воина в мастерской склепа — той же дорогой, что игрок:
        /// душа из сумы в руки, в гнездо; тело со стола — в ложе; рычаг.
        /// Душа — первая, которую примет хоть одно тело; тело — первое,
        /// которое её примет, — как игрок понял бы по отказу у рычага.
        /// </summary>
        private static void BindInCrypt()
        {
            var device = Crypt.CryptWorkshop.Device;
            if (!Crypt.CryptWorkshop.Waiting || device == null) return;

            if (!device.HasSoul)
            {
                if (!Crypt.CryptHands.HasSoul)
                    for (int i = 0; i < Core.Satchel.Jars; i++)
                    {
                        var slot = Core.Satchel.At(i);
                        if (!slot.FullJar || !Crypt.CryptWorkshop.Bindable(slot.Quality)) continue;
                        Core.Satchel.TakeSoul(i);   // банка остаётся в суме
                        Crypt.CryptHands.TakeSoul(slot.Soul, slot.Quality);
                        break;
                    }
                device.PutSoul();
            }

            foreach (Core.ShellType type in Enum.GetValues(typeof(Core.ShellType)))
            {
                if (!Core.ShellKinds.Bindable(type)) continue;
                if (device.HasShell && string.IsNullOrEmpty(device.NotReady)) break;
                if (device.HasShell) { device.TakeShellBack(); Crypt.CryptHands.Drop(); }
                if (Crypt.CryptHands.Empty) Crypt.CryptHands.TakeShell(type);
                device.PutShell();
            }

            string no = device.NotReady;
            if (!string.IsNullOrEmpty(no)) Write("  [СВЯЗЫВАНИЕ] не готово: " + no);
            else if (device.Bind()) Write("  [СВЯЗЫВАНИЕ] воин поднят в склепе");
        }

        /// <summary>
        /// Отправить вылазку с карты склепа — тем же вызовом, что кнопка
        /// карты. Обоз первым: ради него карта и встала в склеп.
        /// </summary>
        private static float _mapSeen = -1f;
        private static bool _mapShot, _mapSendAttempted;
        private static string _mapProblem;
        private static UI.MissionMapUI _mapView;

        private static bool MapBlocked(string reason)
        {
            if (_mapProblem != reason) Write("  [ПЕСОЧНИЦА] " + reason);
            _mapProblem = reason;
            return false; // если состояние не изменится, шаг истечёт как [ЗАСТРЯЛО]
        }

        private static bool SandboxDisabled()
        {
            return SessionState.GetBool(AllOn, false)
                ? MapBlocked("RunAll включал вылазки, но выключатель сейчас отключён.")
                : SkipStep("Вылазки отключены в этом прогоне.");
        }

        private static bool SandboxStayed()
        {
            if (!Crypt.CryptMap.Switch) return SandboxDisabled();
            if (DemoEndOpen() || !Crypt.CryptMap.Opened) return MapBlocked("Песочница ещё не открылась.");
            var board = Crypt.CryptMap.Board;
            return (board != null && board.isActiveAndEnabled) || MapBlocked("Стол вылазок не активен.");
        }

        // В RunAll сначала действительно открываем панель её штатным методом,
        // ждём кадр и закрываем. Это не проверка подхода игрока к шару.
        private static bool MapThenSend()
        {
            // После единственного Send никакое последующее изменение состава,
            // выключателя или списка рейсов не может подтвердить эту попытку.
            if (_mapSendAttempted) return false;
            if (!Crypt.CryptMap.Switch) return SandboxDisabled();
            var board = Crypt.CryptMap.Board;
            if (!Crypt.CryptMap.Opened || board == null || !board.isActiveAndEnabled)
                return MapBlocked("Нет открытой песочницы с активной доской вылазок.");

            if (SessionState.GetBool(AllOn, false) && !_mapShot)
            {
                var map = UnityEngine.Object.FindFirstObjectByType<UI.MissionMapUI>();
                if (map == null || !map.isActiveAndEnabled || Field<Crypt.MissionBoard>(map, "_board") != board)
                    return MapBlocked("Панель карты не нашла действующую доску склепа.");
                var panel = Field<GameObject>(map, "_panel");
                if (panel == null) return MapBlocked("В сцене нет панели карты вылазок.");
                if (map != _mapView || !panel.activeInHierarchy || !UI.MissionMapUI.IsOpen)
                {
                    if (_mapView != null && !CloseProbeMap()) return MapBlocked("Не удалось закрыть карту вылазок.");
                    map.Open();
                    if (!panel.activeInHierarchy || !UI.MissionMapUI.IsOpen)
                        return MapBlocked("Панель карты не открылась.");
                    _mapView = map;
                    _mapSeen = Time.realtimeSinceStartup;
                }
                if (Time.realtimeSinceStartup - _mapSeen < 1.2f) return false;
                Snap("опись — карта вылазок");
                if (!CloseProbeMap()) return MapBlocked("Не удалось закрыть карту вылазок.");
                _mapShot = true;
            }
            return SendFromCrypt(board);
        }

        private static bool CloseProbeMap()
        {
            var map = _mapView;
            if (map == null) return true;
            var panel = Field<GameObject>(map, "_panel");
            if (panel != null && panel.activeInHierarchy)
                typeof(UI.MissionMapUI).GetMethod("Close", BindingFlags.NonPublic | BindingFlags.Instance)?.Invoke(map, null);
            if (panel != null && panel.activeInHierarchy) return false;
            _mapView = null;
            return true;
        }

        private static bool SendFromCrypt(Crypt.MissionBoard board)
        {
            var missions = new List<Crypt.Mission>(board.Missions);
            if (missions.Count == 0) return MapBlocked("На доске нет экспедиций.");
            missions.Sort((a, b) => (b.Junction == Crypt.Junction.Caravan).CompareTo(a.Junction == Crypt.Junction.Caravan));

            // Оставляем прежний выбор: сперва полный отряд, затем меньший.
            for (int pass = 0; pass < 2; pass++)
                foreach (var mission in missions)
                {
                    if (pass == 0 && !board.EnoughPeople(mission)) continue;
                    foreach (var m in SquadRoster.Members)
                    {
                        if (!string.IsNullOrEmpty(board.WhyNot(m, mission))) continue;
                        var prior = new HashSet<string>(StringComparer.Ordinal);
                        foreach (var old in Crypt.MissionBoard.Journeys) prior.Add(old.JourneyId);
                        // Идентификатор души (не тела) может отсутствовать у старых бойцов.
                        string commander = m.Name, personId = m.SoulPersonId;
                        _mapSendAttempted = true;
                        string result = board.Send(mission, commander, null);
                        Write("  [ВЫЛАЗКА] " + mission.Name + ", старший — " + commander + ": " + result);
                        string id = FreshDispatchId(prior, mission.Name, commander, personId);
                        if (id == null) return MapBlocked("Send не подтвердился одним новым исходящим рейсом выбранного отряда.");
                        Write("  [АВТООТПРАВКА] " + mission.Name + ", старший — " + commander + ", JourneyId=" + id);
                        return true;
                    }
                }
            return SkipStep("Автоотправка не проверялась: некому вести отряд.");
        }

        private static string FreshDispatchId(HashSet<string> previous, string mission, string commander, string personId)
        {
            string id = null;
            foreach (var trip in Crypt.MissionBoard.Journeys)
            {
                if (previous.Contains(trip.JourneyId)) continue;
                if (id != null || string.IsNullOrWhiteSpace(trip.JourneyId) || trip.Phase != 0
                    || trip.MissionName != mission || trip.Commander != commander) return null;
                // Настоящий Send всегда пишет снимок состава, даже когда у
                // старшего из старого слота есть только уникальное имя.
                int leaders = 0;
                if (trip.DepartureCrew != null)
                    foreach (var member in trip.DepartureCrew)
                    {
                        if (member == null || !member.IsLeader) continue;
                        leaders++;
                        if (member.RosterName != commander || (!string.IsNullOrWhiteSpace(personId)
                            && member.PersonId != personId)) return null;
                    }
                if (leaders != 1) return null;
                id = trip.JourneyId;
            }
            return id;
        }

        /// <summary>Нажать «Остаться в склепе» на эпилоге — её же обработчиком.</summary>
        private static void PressStay()
        {
            if (!Crypt.CryptMap.Switch || !DemoEndOpen()) return;

            var end = UnityEngine.Object.FindFirstObjectByType<UI.DemoEndUI>();
            var stay = end != null ? Field<Button>(end, "_stay") : null;
            if (stay != null && stay.gameObject.activeInHierarchy) stay.onClick.Invoke();
            else Write("  [ПЕСОЧНИЦА] кнопки «Остаться в склепе» нет — сцены собраны до 10 октября?");
        }

        /// <summary>Нажать «Начать сначала» на эпилоге — её же обработчиком.</summary>
        private static void PressAgain()
        {
            var end = UnityEngine.Object.FindFirstObjectByType<UI.DemoEndUI>();
            var again = end != null ? Field<Button>(end, "_again") : null;
            if (again != null) again.onClick.Invoke();
            else Write("  [НОВАЯ ИГРА] кнопки «Начать сначала» нет — нажимать нечего");
        }

        /// <summary>
        /// Ответить «начать заново» и дождаться лагеря: заставка ушла, мир
        /// не стоит, конец игры снят, у костра девять — столько же, сколько
        /// в первый раз. Меньше — значит отряд прошлой игры пережил новую.
        /// </summary>
        /// <summary>
        /// Прошлая партия не пережила новую: мешок и кошель пусты, со стойки ничего
        /// не взято, музыка не заглушена, звук не прибран, лагерь живёт, первые фразы — снова
        /// первые. Что осталось — строкой, и шаг стоит (ЗАСТРЯЛО).
        /// </summary>
        private static bool _forgotTold;

        private static bool ForgotPast()
        {
            var left = new List<string>();
            var bag = Sinbinder.Inventory.PlayerInventory.Instance;
            if (bag != null && bag.GetAllItems().Count > 0) left.Add("в мешке " + bag.GetAllItems().Count);
            if (bag != null && bag.Gold > 0) left.Add("в кошеле " + bag.Gold);
            if (!string.IsNullOrEmpty(WeaponPickup.Taken)) left.Add("со стойки взято " + WeaponPickup.Taken);
            if (Sinbinder.Audio.Music.Silenced) left.Add("музыка заглушена");
            if (AudioListener.volume < 0.99f) left.Add("звук прибран до " + AudioListener.volume.ToString("F2"));
            if (!CampLife.Enabled) left.Add("лагерь не живёт");
            if (RatBanner.Named) left.Add("знамя уже названо");
            if (Core.Records.HiddenCount().found > 0) left.Add("золотые пластинки не сброшены: " + Core.Records.HiddenCount().found);

            if (left.Count > 0) { if (!_forgotTold) Write("  [НОВАЯ ИГРА] осталось от прошлой: " + string.Join("; ", left)); _forgotTold = true; return false; }
            Write("  [НОВАЯ ИГРА] прошлое забыто: мешок, стойка, звук, лагерь, знамя, золотые пластинки");
            return true;
        }
        private static bool FreshCamp()
        {
            Sinbinder.UI.StartPanel.ChooseFresh();

            if (!Scene("Prologue_Camp") || !SinbinderPlayer.Exists) return false;
            if (Sinbinder.UI.StartPanel.Waiting || Sinbinder.UI.PrologueTitleUI.Showing) return false;

            var pause = Core.GamePauseController.Instance;
            if (pause != null && (pause.IsPaused || pause.Halted)) return false;

            int own = Own().Count;
            if (own != 9)
            {
                if (!_freshTold) Write($"  [НОВАЯ ИГРА] у костра {own}, а не девять");
                _freshTold = true;
                return false;
            }

            Write("  [НОВАЯ ИГРА] лагерь заново: девять у костра, мир идёт");
            return true;
        }

        private static bool _freshTold;

        private static Step S(string name, Action action, Func<bool> done, float limit)
            => new Step { Name = name, Do = action, Done = done, Limit = limit };

        /// <summary>
        /// Действует ли взгляд игры — профиль «Knightcore» — в самой игре:
        /// тот же кадр основной камерой с объёмом взгляда и без него.
        /// Автор, 26 сентября: «Фильтр Knight-core вообще не чувствуется» —
        /// профиль с 20 сентября лежал пустым, и ни одна проверка этого
        /// не видела. Кадры не отличаются — шаг провален.
        /// </summary>
        private static void LookWorks()
        {
            var cam = Camera.main;
            UnityEngine.Rendering.Volume look = null;
            foreach (var v in UnityEngine.Object.FindObjectsByType<UnityEngine.Rendering.Volume>(FindObjectsSortMode.None))
                if (v.isGlobal && v.sharedProfile != null && v.sharedProfile.name == "Взгляд") look = v;

            if (cam == null || look == null)
            {
                Write("  [ВЗГЛЯД] нет камеры или объёма взгляда — проверять нечего");
                _failed++;
                return;
            }

            var on = Mean(cam);
            look.enabled = false;
            var off = Mean(cam);
            look.enabled = true;

            float shift = Mathf.Abs(on.x - off.x) + Mathf.Abs(on.y - off.y) + Mathf.Abs(on.z - off.z);
            Write($"  [ВЗГЛЯД] с фильтром R {on.x:F1} G {on.y:F1} B {on.z:F1}; без — R {off.x:F1} G {off.y:F1} B {off.z:F1}");
            if (shift < 3f)
            {
                Write("  [ВЗГЛЯД] фильтр кадра не меняет — в игре его нет");
                _failed++;
            }
        }

        /// <summary>Средний цвет кадра камеры, маленьким кадром: сравнить, а не смотреть.</summary>
        private static Vector3 Mean(Camera cam)
        {
            const int w = 160, h = 90;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var was = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = was;

            var read = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var active = RenderTexture.active;
            RenderTexture.active = rt;
            read.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            read.Apply();
            RenderTexture.active = active;

            var sum = Vector3.zero;
            foreach (var p in read.GetPixels32()) sum += new Vector3(p.r, p.g, p.b);
            UnityEngine.Object.DestroyImmediate(read);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            return sum / (w * h);
        }

        /// <summary>Шаг, действие которого можно повторить после наезда (<see cref="Step.Retry"/>).</summary>
        private static Step Retried(Step step)
        {
            step.Retry = true;
            return step;
        }

        // ─────────────────────────────── действия ───────────────────────────────

        /// <summary>Палатка, в которой Греховод проснулся. Нет — сцена собрана без нутра.</summary>
        private static TentInterior _wokeIn;

        /// <summary>
        /// Выйти из палатки своими ногами: путь считается навмешем от постели
        /// до порога и печатается, затем агент идёт по нему. Пола в палатке
        /// нет — агент не на навмеше, и шаг застревает с объяснением.
        /// </summary>
        private static float _cardsNext;

        private static void TakeSword()
        {
            foreach (var p in UnityEngine.Object.FindObjectsByType<WeaponPickup>(FindObjectsSortMode.None))
                if (p.name == "Меч")
                {
                    Warp(SinbinderPlayer.Instance.gameObject, p.transform.position - p.transform.parent.right * 0.6f);
                    p.Take();
                    return;
                }
            Write("  [МЕЧ] на стойке нет меча");
        }

        private static bool SwordDrawn()
        {
            if (WeaponPickup.Taken != "Sword") return false;
            var arms = SinbinderPlayer.Instance != null ? SinbinderPlayer.Instance.GetComponentInChildren<Armament>() : null;
            if (arms == null) return false;
            Write("  [МЕЧ] взят со стойки — " + (arms.CanSheathe ? "в ножнах на поясе" : "НОЖЕН НЕТ"));
            return true;
        }

        /// <summary>Снаружи шатра — кадр Греховода с мечом наголо (внутри камера упиралась в ткань).</summary>
        private static bool SwordPortrait()
        {
            var hero = SinbinderPlayer.Instance;
            var arms = hero != null ? hero.GetComponentInChildren<Armament>() : null;
            if (arms == null) return true;
            // В первом лице тело выключено — на кадр включаем и возвращаем как было.
            var renderers = hero.GetComponentsInChildren<Renderer>(true);
            var was = new bool[renderers.Length];
            for (int i = 0; i < renderers.Length; i++) { was[i] = renderers[i].enabled; renderers[i].enabled = true; }
            arms.Show(true);
            Sinbinder.Utilets.Snapshot.Portrait("Docs/Образцы/облик в игре", "Греховод — меч наголо", hero.transform);
            arms.Show(false);
            for (int i = 0; i < renderers.Length; i++) renderers[i].enabled = was[i];
            return true;
        }

        private static void WalkOutOfTent()
        {
            var hero = SinbinderPlayer.Instance;
            if (hero == null) return;

            _wokeIn = TentInterior.Around(hero.transform.position);
            if (_wokeIn == null)
            {
                Write("  [ПАЛАТКА] Греховод проснулся не в палатке — у сцены нет нутра. "
                    + "Шаг — переносом, как до 27 сентября.");
                StepHero(4.5f);
                return;
            }

            // Открытие (15 октября): проснулся — глазами Греховода, вход
            // закрыт пологом. Кадр — до первого шага.
            Snap("открытие — проснулся в шатре");

            var agent = hero.GetComponent<NavMeshAgent>();
            if (agent == null || !agent.isOnNavMesh)
            {
                Write($"  [ПАЛАТКА] {_wokeIn.name}: Греховод не на навмеше — пола в палатке нет");
                return;
            }

            var door = _wokeIn.Doorstep(2.5f);
            var path = new NavMeshPath();
            agent.CalculatePath(door, path);

            float length = 0f;
            var corners = path.corners;
            for (int i = 1; i < corners.Length; i++) length += Vector3.Distance(corners[i - 1], corners[i]);

            Write($"  [ПАЛАТКА] {_wokeIn.name}: проснулся внутри, до порога {length:0.0} м пешком "
                + $"({(path.status == NavMeshPathStatus.PathComplete ? "путь цел" : "путь оборван: " + path.status)})");

            agent.SetDestination(door);
        }

        /// <summary>Вышел ли: за порогом и на метр дальше — как считает <see cref="CampOpening"/>.</summary>
        private static bool OutOfTent()
        {
            if (!SinbinderPlayer.Exists) return false;
            if (_wokeIn == null) return true;

            var at = SinbinderPlayer.Where;
            return !_wokeIn.Contains(at)
                && CampFocus.GroundDistance(at, _wokeIn.Doorstep(0f)) >= 1f;
        }

        private static void StepHero(float metres)
        {
            var hero = SinbinderPlayer.Instance;
            if (hero == null) return;

            var target = hero.transform.position + hero.transform.forward * metres;
            Warp(hero.gameObject, target);
        }

        // ── Дерево с топором (21 октября): F у дерева — наезд и записи по букве ──

        private static void GoToAxeTree()
        {
            _axeAsked = false;
            _axeShot = false;
            _axeSince = -1f;
            _axeFrame = "дерево с топором — вырезанное";
            _axeTarget = "AxeTree";
            HeroTo(GameObject.Find("AxeTree")?.transform, 1.6f);
        }

        /// <summary>Пешка в палатке павшего (21 октября): с порога F — голос Смерти.</summary>
        private static void GoToPawn()
        {
            _axeAsked = false;
            _axeShot = false;
            _axeSince = -1f;
            _axeFrame = "пешка — голос Смерти";
            _axeTarget = "Pawn";
            var pawn = GameObject.Find("Pawn");
            var tent = pawn != null ? pawn.GetComponentInParent<TentInterior>() : null;
            var hero = SinbinderPlayer.Instance;
            if (tent != null && hero != null) Warp(hero.gameObject, tent.Doorstep(0.9f));
        }

        /// <summary>Карта на столе в шатре: подойти и F — та самая вещь, по имени.</summary>
        private static void GoToMap()
        {
            _axeAsked = false;
            _axeShot = false;
            _axeSince = -1f;
            _axeFrame = "шатёр — карта на столе";
            _axeTarget = "Карта";
            // Со стороны входа: стол у задней стенки, и «от того места, где стоял»
            // ставило Греховода за ткань — открытие считало, что он вышел.
            var map = Map();
            var hero = SinbinderPlayer.Instance;
            if (map != null && hero != null)
            {
                // На ось шатра перед столом: пол навмеша в шатре — полоса посередине,
                // и ближайшей «землёй» у самого стола была земля под холмом (−2,5 м).
                var tent = map.GetComponentInParent<TentInterior>();
                if (tent != null)
                {
                    var at = tent.transform.InverseTransformPoint(map.transform.position);
                    Warp(hero.gameObject, tent.transform.TransformPoint(new Vector3(0f, 0f, at.z + 0.9f)));
                }
                var local = tent != null ? tent.transform.InverseTransformPoint(SinbinderPlayer.Where) : Vector3.zero;
                Write($"  [КАРТА] Греховод у карты: в осях шатра ({local.x:0.00}; {local.y:0.00}; {local.z:0.00}), "
                    + $"под крышей — {(tent != null && tent.Contains(SinbinderPlayer.Where + Vector3.up * 0.1f) ? "да" : "НЕТ")}");
            }
        }

        private static Inspectable Map()
        {
            foreach (var i in UnityEngine.Object.FindObjectsByType<Inspectable>(FindObjectsSortMode.None))
                if (i.name == "Карта") return i;
            return null;
        }

        private static bool MapRead()
        {
            if (!_axeAsked)
            {
                var map = Map();
                if (map == null) return false;
                map.Inspect();
                _axeAsked = true;
                _axeSince = Time.realtimeSinceStartup;
                return false;
            }
            return _axeShot && !Inspectable.Telling;
        }

        private static bool AxeTreeRead()
        {
            if (!_axeAsked)
            {
                var thing = Inspectable.Nearest();
                // Та самая вещь, а не ближайшая какая-нибудь: без пешки шаг
                // «пешка заговорила» засчитал дерево (21.10).
                if (thing == null || thing.name != _axeTarget) return false;
                thing.Inspect();
                _axeAsked = true;
                _axeSince = Time.realtimeSinceStartup;
                return false;
            }

            // Кадр снимает AxeWatch: пока идёт наезд, условие шага не спрашивают.
            return _axeShot && !Inspectable.Telling;
        }

        /// <summary>
        /// Каждый тик, и в наезде тоже: первая запись напечатана — кадр.
        /// В условии шага кадр не снимался никогда — прогон ждёт с игроком,
        /// пока кадр занят, и шага не спрашивает (три прогона 21.10).
        /// </summary>
        private static void AxeWatch()
        {
            if (!_axeAsked || _axeShot || !Inspectable.Telling) return;
            if (UI.Letterbox.Instance == null || !UI.Letterbox.Instance.Typed) return;
            _axeShot = true;
            Snap(_axeFrame);
        }

        private static void HeroTo(Transform what, float gap)
        {
            var hero = SinbinderPlayer.Instance;
            if (hero == null || what == null) return;

            var from = hero.transform.position;
            var to = what.position;
            var dir = from - to;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.back;

            Warp(hero.gameObject, to + dir.normalized * gap);
        }

        private static void Warp(GameObject go, Vector3 to)
        {
            var agent = go.GetComponent<NavMeshAgent>();

            if (agent != null && agent.isOnNavMesh
                && NavMesh.SamplePosition(to, out var hit, 4f, NavMesh.AllAreas))
            {
                agent.Warp(hit.position);
                return;
            }

            go.transform.position = to;
        }

        private static void ChooseCommander()
        {
            var council = Council();
            if (council == null) return;

            var rows = Field<RectTransform>(council, "_rows");
            var confirm = Field<Button>(council, "_confirm");

            if (rows != null)
                foreach (var button in rows.GetComponentsInChildren<Button>(true))
                {
                    button.onClick.Invoke();
                    break;
                }

            // Два шага с 16 октября: «дальше» — к сбору отряда, второй раз —
            // отправить с тем составом, что предложен. Подсказка набирает
            // полный отряд, как набирал прежний список.
            confirm?.onClick.Invoke();

            // Обычный прогон оставляет знаменосца в лагере: иначе Хорь всегда
            // уходит на заставу, и знамя «пал — поднял» проверить не на ком
            // (28-ORDERS, 23.10, п. 3). -All отправляет полный отряд, как прежде.
            if (!SessionState.GetBool(AllOn, false))
                Field<HashSet<string>>(council, "_party")?.Remove(RatBanner.Bearer);

            confirm?.onClick.Invoke();
        }

        /// <summary>
        /// Приказ «в атаку» всему отряду — ровно то, что сделал бы игрок
        /// рамкой и правой кнопкой. Приказ голосуется, как и у человека:
        /// кто-то откажется, и это не провал прохождения, а игра.
        /// Повторяется, пока на поле есть враги: исполненный приказ гаснет,
        /// а новый охотник мог выйти.
        /// </summary>
        private static void AttackAll()
        {
            _sawFirstWave = true;
            _attackNext = 0f;
            EditorApplication.update -= Charge;
            EditorApplication.update += Charge;
        }

        private static float _attackNext;

        private static void Charge()
        {
            if (!EditorApplication.isPlaying || Enemies() == 0) { EditorApplication.update -= Charge; return; }
            if (Time.realtimeSinceStartup < _attackNext) return;
            _attackNext = Time.realtimeSinceStartup + 4f;

            var enemies = CombatManager.Instance.GetAliveEnemies();
            if (enemies == null || enemies.Count == 0) return;

            foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.InstanceID))
            {
                if (w == null || w.IsDead || w.Team != Team.Player || w is SinbinderPlayer) continue;
                if (w.HasCommand) continue;

                Damageable nearest = null;
                float best = float.MaxValue;
                foreach (var e in enemies)
                {
                    if (e == null || e.IsDead) continue;
                    float d = (e.transform.position - w.transform.position).sqrMagnitude;
                    if (d < best) { best = d; nearest = e; }
                }

                if (nearest != null)
                    w.IssueCommand(CommandKind.Attack, nearest.transform.position, nearest.gameObject);
            }
        }

        private static float _lessonSince = -1f;
        private static bool _lessonWarped, _tooltipShot;
        private static bool _lessonStuckTold;
        private static float _lessonNext;

        /// <summary>
        /// Пройти урок, как игрок: дойти до цели ногами по кольцу, сделать
        /// глагол. Идёт через приказ мышью (<see cref="UnitMover.CommandMove"/>) —
        /// то есть проверяет, что на замершем мире Греховод ходит и кольцо
        /// его пускает. Не дошёл за пятнадцать секунд — перенести и сказать:
        /// в игре так застрял бы игрок.
        /// </summary>
        private static void Learn(float spent)
        {
            if (Time.realtimeSinceStartup < _lessonNext) return;
            _lessonNext = Time.realtimeSinceStartup + 0.5f;

            var hero = SinbinderPlayer.Instance;
            if (hero == null) return;

            // Отказ: глагол — прочесть подсказку над отказавшим. Мышь прогону
            // не навести, а идти никуда не нужно: урок «прочтёт» сам (Autopilot).
            // С 06.11 прогон «наводит» подсказку на отказавшего, как игрок, и снимает её:
            // под объяснением — строка весов языком суда (63-TEACHING, п. 4).
            if (Lesson.Now == LessonKind.Refusal)
            {
                UI.WarriorTooltipUI.Pinned = Lesson.Partner;
                if (!_tooltipShot && spent > 1.4f && UI.WarriorTooltipUI.Hovered != null)
                {
                    _tooltipShot = true;
                    Snap("опись — подсказка отказавшего");
                }
                return;
            }

            // Спина: глагол — приказ, а не шаг Греховода. Послать обходящего
            // на отметку тем же вызовом, что правая кнопка по земле.
            if (Lesson.Now == LessonKind.Backstab)
            {
                var flanker = Lesson.Flanker;
                if (flanker == null) return;
                flanker.IssueCommand(CommandKind.Move, Lesson.Mark);
                Write("  [УРОК] спина: " + flanker.DisplayName + " послан за спину врага");
                return;
            }

            float reach = Lesson.Now == LessonKind.Harvest ? 1.2f : 2.5f;
            float left = CampFocus.GroundDistance(hero.transform.position, Lesson.Target);

            if (left > reach)
            {
                if (spent < 15f)
                {
                    hero.GetComponent<UnitMover>()?.CommandMove(Lesson.Target);
                    return;
                }
                if (!_lessonWarped)
                {
                    _lessonWarped = true;
                    Write("  [УРОК] Греховод не дошёл по кольцу за пятнадцать секунд — переношу. "
                        + "Кольцо сейчас — " + Lesson.Radius.ToString("F1") + " м");
                }
                Warp(hero.gameObject, Lesson.Target + Vector3.back * (reach * 0.5f));
                return;
            }

            if (Lesson.Now == LessonKind.Harvest)
            {
                var harvester = hero.GetComponent<SoulHarvester>();
                var m = typeof(SoulHarvester).GetMethod("TryHarvest",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                if (harvester != null) m?.Invoke(harvester, null);
                return;
            }

            // Вселение: та же цепочка, что шаг склепа, — сума, гнездо, тело, рычаг.
            if (Lesson.Now == LessonKind.Raising) { BindInCrypt(); return; }

            // Обмен: поговорить вблизи и закрыть экран — как игрок, F и Esc.
            if (UI.GearPanel.Open) UI.GearPanel.Dismiss();
            else if (Lesson.Partner != null) UI.GearPanel.TalkTo(Lesson.Partner);
        }

        private static bool _sawFirstWave;
        private static float _harvestNext;

        private static bool FirstWaveOver() => _sawFirstWave;

        private static void HarvestAll()
        {
            _harvestNext = 0f;
            EditorApplication.update -= Reap;
            EditorApplication.update += Reap;
        }

        /// <summary>
        /// Собирать души, пока они есть: перенестись к ближайшей и нажать
        /// жатву тем же методом, что вызывает клавиша.
        /// </summary>
        private static void Reap()
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= Reap; return; }
            if (Time.realtimeSinceStartup < _harvestNext) return;
            _harvestNext = Time.realtimeSinceStartup + 0.6f;

            var souls = SoulManager.Instance;
            var hero = SinbinderPlayer.Instance;
            if (souls == null || hero == null || souls.FadingCount == 0)
            {
                EditorApplication.update -= Reap;
                return;
            }

            var all = souls.GetAllFadingSouls();
            if (all == null || all.Count == 0) return;

            Warp(hero.gameObject, all[0].Position + Vector3.back * 0.5f);

            var harvester = hero.GetComponent<SoulHarvester>();
            if (harvester == null) return;

            // Банки кончились — сбор окончен, как у игрока: нести не во что.
            if (Core.Satchel.FreeJar() < 0) { EditorApplication.update -= Reap; return; }

            var m = typeof(SoulHarvester).GetMethod("TryHarvest",
                BindingFlags.Instance | BindingFlags.NonPublic);
            m?.Invoke(harvester, null);
        }

        private static void SquadToEscape()
        {
            var zone = EscapeZone.Active;
            if (zone == null) return;

            // Отряд прогон переносит, а не ведёт — и дорогу к краю ногами
            // до 26 сентября не проходил никто: автор «не смог выйти из
            // лагеря», а прогон был зелёным. Поэтому сперва — дойдут ли
            // пешком, по тому же навмешу, что у игрока.
            Road(zone.transform.position);

            int i = 0;
            foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.InstanceID))
            {
                if (w == null || w.IsDead || w.Team != Team.Player) continue;

                var offset = new Vector3(Mathf.Cos(i) * 1.5f, 0f, Mathf.Sin(i) * 1.5f);
                Warp(w.gameObject, zone.transform.position + offset);
                i++;
            }
        }

        /// <summary>
        /// Дойдёт ли до ворот пешком каждый свой — отряд и Греховод. Путь
        /// считается навмешем сцены от того места, где воин стоит; не дошёл
        /// хоть один — шаг провален: ворота, до которых нет дороги, для
        /// игрока то же, что их отсутствие.
        /// </summary>
        private static void Road(Vector3 gate)
        {
            if (!NavMesh.SamplePosition(gate, out var at, 2f, NavMesh.AllAreas))
            {
                Write("  [ДОРОГА] у ворот нет навмеша — до них не дойти никому");
                _failed++;
                return;
            }

            var path = new NavMeshPath();
            var cut = new List<string>();
            int walked = 0;

            foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.InstanceID))
            {
                if (w == null || w.IsDead || w.Team != Team.Player) continue;

                bool ok = NavMesh.SamplePosition(w.transform.position, out var from, 2f, NavMesh.AllAreas)
                       && NavMesh.CalculatePath(from.position, at.position, NavMesh.AllAreas, path)
                       && path.status == NavMeshPathStatus.PathComplete;

                if (ok) walked++;
                else cut.Add(w.DisplayName);
            }

            if (cut.Count == 0)
            {
                Write($"  [ДОРОГА] до ворот дойдут пешком все: {walked}");
                return;
            }

            Write("  [ДОРОГА] до ворот не дойти: " + string.Join(", ", cut));
            _failed++;
        }

        /// <summary>
        /// Что было на поле в миг, когда шаг не дождался. Без снимка
        /// «застряло» говорит только где, а не почему: первый прогон
        /// так и оставил загадкой бой, в котором за полторы минуты
        /// не погиб никто.
        /// </summary>
        /// <summary>
        /// Снимок шага. Прогон и так печатает, что случилось, — но
        /// написанное «отряд у края» и увиденное «отряд у края» это,
        /// как выяснилось 18 сентября, две разные вещи: неделю все
        /// предметы стояли в сто раз меньше, и ни одна строка отчёта
        /// об этом не сказала.
        ///
        /// Заодно это единственные наши кадры с людьми: воины рождаются
        /// в игре, и в собранной сцене их нет вовсе.
        /// </summary>
        private static void Shot(string step)
        {
            _shot++;

            // Имя файла — из имени шага, без двоеточий и косых: иначе
            // Windows молча откажет в записи посреди прогона.
            var clean = new System.Text.StringBuilder();
            foreach (var c in step)
                clean.Append(Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0 ? ' ' : c);

            try
            {
                Sinbinder.Utilets.Snapshot.Now("Docs/Образцы/прохождение",
                    _shot.ToString("00") + " " + clean.ToString().Trim());

                // Два места, где стоит подойти вплотную: лагерь, где
                // свои, и набег, где охотники. Гардероб виден только так.
                if (step == "старший назначен") Portraits("лагерь");
                if (step == "набег: первая волна положена")
                {
                    Portraits("набег");
                    // Удар без взмаха читался ходьбой (автор, 21 октября).
                    Write($"  [ВЗМАХ] показано взмахов с начала игры: {WarriorAnimation.Swings}");
                }

                // Отрисовка — в трёх местах, где свет разный: костёр
                // с тенями, поле набега с отрядом и охотниками, склеп
                // с факелами.
                // С 15 октября выход из шатра — от первого лица, с надписью
                // и краном (OpeningReveal): лагерь меряем, когда камера уже
                // сверху — к приходу провожатого.
                if (step == "провожатый дошёл, лагерь пошёл дальше") Bench("лагерь у костра", parts: true);
                if (step == "набег: охотники вышли") Bench("набег", parts: false);
                if (step == "склеп: Греховод у алтаря") Bench("склеп", parts: false);
            }
            catch (Exception e)
            {
                Write("  [СНИМОК НЕ ВЫШЕЛ] " + e.Message);
            }
        }

        private static int _shot;

        // ── Замер кадра ──

        /// <summary>
        /// Кадр прогона — в замер, по разу на кадр. Первые кадры шага несут
        /// его действие (загрузку сцены, снимок прошлого шага): это не цена
        /// игры, их не считаем.
        /// </summary>
        private static void Sample()
        {
            int frame = Time.frameCount;
            if (frame == _frameSeen) return;
            _frameSeen = frame;

            if (!_entered || frame <= _frameFrom + 2) return;

            // Нет счётчика скриптов — нечего и мерить: промежуток кадров
            // показал бы ожидание редактора, а не игру.
            if (!_loop.Valid) return;
            float ms = _loop.LastValue * 1e-6f;
            _frameMs.Add(ms);
            _stepFrames++;
            _stepMs += ms;
        }

        /// <summary>Шаг кончился — его средний кадр в список.</summary>
        private static void Cost(string step)
        {
            if (_stepFrames >= 10) _stepCost.Add((step, _stepMs / _stepFrames));
            _stepFrames = 0;
            _stepMs = 0;
        }

        /// <summary>Итог замера: средний кадр, перцентили, три самых тяжёлых шага.</summary>
        private static void Frames()
        {
            if (_frameMs.Count == 0) return;

            var sorted = new List<float>(_frameMs);
            sorted.Sort();
            double sum = 0;
            foreach (var ms in sorted) sum += ms;
            float At(float q) => sorted[Mathf.Clamp(Mathf.CeilToInt(q * sorted.Count) - 1, 0, sorted.Count - 1)];

            Write($"[КАДРЫ] скрипты игры (все Update), без отрисовки: "
                + $"кадров {sorted.Count}, среднее {sum / sorted.Count:F2} мс, "
                + $"95% кадров — не дольше {At(0.95f):F1} мс, 99% — {At(0.99f):F1} мс");
            if (_loop.Valid) _loop.Dispose();

            _stepCost.Sort((a, b) => b.Ms.CompareTo(a.Ms));
            var top = new List<string>();
            for (int i = 0; i < Mathf.Min(3, _stepCost.Count); i++)
                top.Add($"«{_stepCost[i].Step}» {_stepCost[i].Ms:F1} мс");
            if (top.Count > 0) Write("[КАДРЫ] тяжелее всего: " + string.Join(" · ", top));
        }

        /// <summary>
        /// Сколько стоит отрисовка кадра: основная камера, тот же конвейер,
        /// что в игре, кадр 1920×1080 тридцать раз подряд, видеокарту
        /// дожидаемся. С <paramref name="parts"/> — ещё без затенения углов
        /// (SSAO), без теней, без взгляда (постобработки) и облегчённая —
        /// та, что у игрока со встроенной видеокартой (<see cref="Core.FrameBudget"/>).
        ///
        /// Варианты идут вперемешку, кругами, и берётся лучший из кругов:
        /// встроенная видеокарта гуляет частотой, и один заход давал одному
        /// и тому же кадру то 26, то 20 мс (2 октября). Мир на время замера
        /// стоит — всё в одном кадре редактора.
        /// </summary>
        private static void Bench(string where, bool parts)
        {
            var cam = Camera.main;
            if (cam == null) { Write("  [КАДР] " + where + ": нет камеры — мерить нечем"); return; }

            try
            {
                var configs = new List<(string Name, Action On, Action Off)> { ("", null, null) };

                if (parts)
                {
                    UnityEngine.Rendering.Universal.ScriptableRendererFeature ao = null;
                    foreach (var f in Resources.FindObjectsOfTypeAll<UnityEngine.Rendering.Universal.ScriptableRendererFeature>())
                        // Класс затенения в URP закрыт — узнаём его по имени типа.
                        if (f.isActive && f.GetType().Name.Contains("AmbientOcclusion")) { ao = f; break; }

                    var extra = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                    bool shadows = extra != null && extra.renderShadows;
                    bool post = extra != null && extra.renderPostProcessing;

                    if (ao != null)
                        configs.Add(("без затенения углов", () => ao.SetActive(false), () => ao.SetActive(true)));
                    if (extra != null)
                    {
                        configs.Add(("без теней", () => extra.renderShadows = false, () => extra.renderShadows = shadows));
                        configs.Add(("без взгляда", () => extra.renderPostProcessing = false, () => extra.renderPostProcessing = post));
                    }
                    // Точечные огни с тенями — по одному: каждый рисует шесть
                    // карт теней на кадр, и знать надо, какой сколько стоит.
                    foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                    {
                        if (l.type != LightType.Point || l.shadows == LightShadows.None || !l.isActiveAndEnabled) continue;
                        var lamp = l;
                        var was = l.shadows;
                        string who = lamp.transform.parent != null ? lamp.transform.parent.name : lamp.name;
                        configs.Add(($"без теней огня «{who}»", () => lamp.shadows = LightShadows.None, () => lamp.shadows = was));
                        if (was == LightShadows.Soft)
                            configs.Add(($"«{who}» с жёсткими тенями", () => lamp.shadows = LightShadows.Hard, () => lamp.shadows = was));
                    }

                    // Тени луны (направленный свет) — по замеру 2 октября главная
                    // доля теней: один каскад вместо двух, дальность 40 м вместо 50,
                    // жёсткие вместо мягких. Правится настройка рендера в памяти
                    // и сразу возвращается.
                    var pipe = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline
                               as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
                    if (pipe != null)
                    {
                        int cascades = pipe.shadowCascadeCount;
                        float reach = pipe.shadowDistance;
                        configs.Add(("луна: один каскад", () => pipe.shadowCascadeCount = 1, () => pipe.shadowCascadeCount = cascades));
                        configs.Add(("луна: тени до 40 м", () => pipe.shadowDistance = 40f, () => pipe.shadowDistance = reach));
                    }
                    var moon = RenderSettings.sun;
                    if (moon != null && moon.shadows == LightShadows.Soft)
                        configs.Add(("луна с жёсткими тенями", () => moon.shadows = LightShadows.Hard, () => moon.shadows = LightShadows.Soft));

                    // 26.10, оптимизация (автор: «у нас и сейчас огромные проблемы
                    // с производительностью»): что стоит бор, частицы, лучи луны и контровой
                    // свет — включать и выключать целиком, по корню сцены.
                    void Whole(string label, Func<GameObject, bool> pick)
                    {
                        var hit = new List<Renderer>();
                        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                            if (r.enabled && pick(r.gameObject)) hit.Add(r);
                        if (hit.Count == 0) return;
                        configs.Add(($"{label} ({hit.Count})",
                            () => { foreach (var r in hit) if (r != null) r.enabled = false; },
                            () => { foreach (var r in hit) if (r != null) r.enabled = true; }));
                    }
                    bool Under(GameObject g, string root)
                    {
                        for (var t = g.transform; t != null; t = t.parent) if (t.name == root) return true;
                        return false;
                    }
                    Whole("без бора", g => Under(g, "Лес"));
                    Whole("без частиц", g => g.GetComponent<ParticleSystemRenderer>() != null);
                    Whole("без лучей луны", g => Under(g, "Лучи луны"));
                    var rimLight = GameObject.Find("Лунный контур")?.GetComponent<Light>();
                    if (rimLight != null && rimLight.enabled)
                        configs.Add(("без лунного контура", () => rimLight.enabled = false, () => rimLight.enabled = true));
                    var plain = new List<Light>();
                    foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                        if (l.isActiveAndEnabled && l.type == LightType.Point && l.shadows == LightShadows.None) plain.Add(l);
                    if (plain.Count > 0)
                        configs.Add(($"без точечных огней без теней ({plain.Count})",
                            () => { foreach (var l in plain) if (l != null) l.enabled = false; },
                            () => { foreach (var l in plain) if (l != null) l.enabled = true; }));

                    // Облегчённая (Core.FrameBudget): без теней и без затенения углов.
                    if (extra != null)
                        configs.Add(("облегчённая",
                            () =>
                            {
                                extra.renderShadows = false;
                                if (ao != null) ao.SetActive(false);
                            },
                            () =>
                            {
                                extra.renderShadows = shadows;
                                if (ao != null) ao.SetActive(true);
                            }));

                    // Облегчённая с кадром в 85%: встроенная видеокарта упирается
                    // в заливку точек, а не в счёт.
                    if (extra != null && pipe != null)
                    {
                        float scale = pipe.renderScale;
                        configs.Add(("облегчённая, кадр 85%",
                            () =>
                            {
                                extra.renderShadows = false;
                                if (ao != null) ao.SetActive(false);
                                pipe.renderScale = 0.85f;
                            },
                            () =>
                            {
                                extra.renderShadows = shadows;
                                if (ao != null) ao.SetActive(true);
                                pipe.renderScale = scale;
                            }));
                    }
                }

                int rounds = parts ? 3 : 2;
                var best = new double[configs.Count];
                for (int i = 0; i < best.Length; i++) best[i] = double.MaxValue;

                for (int r = 0; r < rounds; r++)
                for (int i = 0; i < configs.Count; i++)
                {
                    configs[i].On?.Invoke();
                    try { best[i] = Math.Min(best[i], Render(cam)); }
                    finally { configs[i].Off?.Invoke(); }
                }

                string line = $"  [КАДР] {where}: отрисовка {best[0]:F1} мс на кадр 1920×1080";
                for (int i = 1; i < configs.Count; i++) line += $"; {configs[i].Name} {best[i]:F1}";
                Write(line + $" (лучшее из {rounds} кругов)");

                // Счётчики последнего кадра основной камеры (редактор): вызовы,
                // смены материала, треугольники; сколько всего рисующихся объектов.
                if (parts)
                {
                    Render(cam);
                    int renderers = 0;
                    foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)) if (r.enabled) renderers++;
                    Write($"  [КАДР] {where}: вызовов {UnityEditor.UnityStats.batches}, смен материала "
                        + $"{UnityEditor.UnityStats.setPassCalls}, треугольников {UnityEditor.UnityStats.triangles / 1000} тыс., "
                        + $"теней — вызовов {UnityEditor.UnityStats.shadowCasters}; рисующихся объектов в сцене {renderers}");
                }
            }
            catch (Exception e)
            {
                Write("  [КАДР] " + where + ": замер не вышел — " + e.Message);
            }
        }

        /// <summary>Тридцать кадров камеры в свою текстуру; среднее на кадр, мс.</summary>
        private static double Render(Camera cam)
        {
            const int w = 1920, h = 1080, n = 30;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var probe = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            var was = cam.targetTexture;
            var active = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                cam.Render();               // прогрев: шейдеры, цели рендера
                Wait(rt, probe);

                var clock = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < n; i++) cam.Render();
                Wait(rt, probe);
                return clock.Elapsed.TotalMilliseconds / n;
            }
            finally
            {
                cam.targetTexture = was;
                RenderTexture.active = active;
                UnityEngine.Object.DestroyImmediate(probe);
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        /// <summary>Дождаться видеокарты: чтение точки ждёт, пока кадр дорисован.</summary>
        private static void Wait(RenderTexture rt, Texture2D probe)
        {
            RenderTexture.active = rt;
            probe.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
            probe.Apply(false);
        }

        /// <summary>
        /// Портреты: по одному от каждой стороны. Не все подряд — двадцать
        /// пять кадров одинаковых скелетов никто смотреть не станет,
        /// а различить оболочку и снаряжение хватает и двух.
        /// </summary>
        private static void Portraits(string where)
        {
            // Сперва сам Греховод: он не воин и в общий перебор не попадает,
            // а показывать в первую очередь надо именно его.
            var hero = SinbinderPlayer.Instance;
            if (hero != null)
                Sinbinder.Utilets.Snapshot.Portrait("Docs/Образцы/облик в игре",
                    where + " — Греховод", hero.transform);

            var seen = new HashSet<Team>();

            foreach (var warrior in UnityEngine.Object.FindObjectsByType<Warrior>(
                         FindObjectsSortMode.None))
            {
                if (warrior == null || !warrior.isActiveAndEnabled) continue;

                // Только стоящие. Павший лежит, и камера, поставленная
                // «перед лицом», ложится вместе с ним на землю: первый
                // же портрет вышел изнутри трупа.
                var body = warrior.GetComponentInChildren<SkinnedMeshRenderer>();
                if (body == null) continue;

                var size = body.bounds.size;
                if (size.y < Mathf.Max(size.x, size.z)) continue;

                // Легенды — всегда (п. 12 отзыва: «легенды слабо выделяются»):
                // их облик правится, и кадр нужен каждый прогон.
                bool legend = warrior.Reputation != null && warrior.Reputation.LegendaryUnlocked;
                if (!legend && !seen.Add(warrior.Team)) continue;

                Sinbinder.Utilets.Snapshot.Portrait("Docs/Образцы/облик в игре",
                    where + " — " + warrior.Team + " — " + warrior.DisplayName,
                    warrior.transform);
            }
        }

        private static void Dump()
        {
            var pause = Core.GamePauseController.Instance;
            Write("    · сцена " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name
                  + ", timeScale " + Time.timeScale.ToString("F2")
                  + ", пауза " + (pause != null && pause.IsPaused)
                  + ", разговор " + (Dialogue.DialogueCameraController.Instance != null
                                     && Dialogue.DialogueCameraController.Instance.InDialogue));

            // Кто держит паузу. «Пауза True» без имени оставила загадкой
            // склеп 25 сентября (14-HANDOFF §108): мир стоял, а на экране
            // не было ничего.
            var open = new List<string>();
            if (UI.StartPanel.Waiting) open.Add("вопрос о сохранении");
            if (UI.PrologueTitleUI.Showing) open.Add("заставка");
            if (UI.GameOverUI.Shown) open.Add("конец игры");
            if (UI.GearPanel.Open) open.Add("вещи");
            if (SalaryOpen()) open.Add("плата");
            if (CouncilPanelOpen()) open.Add("совет");
            if (DemoEndOpen()) open.Add("конец демо");
            Write("    · на экране: " + (open.Count == 0 ? "ничего" : string.Join(", ", open))
                  + (pause == null ? ", паузы нет"
                     : $", пауз поставлено {pause.Stamp}, насовсем {pause.Halted}, "
                       + $"пауза из сцены {pause.gameObject.scene.name}"));

            foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.InstanceID))
            {
                if (w == null) continue;

                var mind = w.GetComponent<AOS.AOSWarriorWrapper>();
                var agent = w.GetComponent<NavMeshAgent>();
                var dmg = w.GetComponent<Damageable>();

                Write("    · " + w.Team + " " + w.DisplayName
                      + (w.IsDead ? " [мёртв]" : "")
                      + " @" + w.transform.position.ToString("F0")
                      + " решение " + (mind != null ? mind.LastDecision.ToString() : "нет ума")
                      + " навмеш " + (agent != null && agent.isOnNavMesh)
                      + " жизнь " + (dmg != null ? dmg.HP.ToString("F0") : "?"));
            }
        }

        // ──────────── то, что план оставлял рукам (только со всеми выключателями) ────────────
        //
        // 28-ORDERS, 25 сентября, этап 2 — ручной проход. Здесь то из него,
        // что проверяется без глаз: ходят ли и говорят ли в лагере, что
        // отвечают на приказ издали и сходится ли это с прогнозом, ждёт ли
        // сундук церемонию, возвращает ли «С начала доли» те же вещи.
        // Глазам остаётся своё: живо это или суетливо, читается ли отказ
        // как решение, а не как сломанный ИИ, не проседают ли кадры.

        /// <summary>Свои живые, без Греховода.</summary>
        private static List<Warrior> Own()
        {
            var own = new List<Warrior>();
            foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.InstanceID))
                if (w != null && !w.IsDead && w.Team == Team.Player && !(w is SinbinderPlayer)) own.Add(w);
            return own;
        }

        /// <summary>Кадр вне шагов — реплики, отказ. Туда же, куда кадры шагов.</summary>
        private static void Snap(string name)
        {
            try { Sinbinder.Utilets.Snapshot.Now("Docs/Образцы/прохождение", name); }
            catch (Exception e) { Write("  [СНИМОК НЕ ВЫШЕЛ] " + e.Message); }
        }

        // ── Открытие игры (15 октября): полог и надпись ──

        private static bool _flapShot, _logoShot;

        /// <summary>
        /// Кадры открытия: полог откинут (Греховод у порога, от первого лица)
        /// и надпись над лагерем — через полсекунды после того, как проявилась
        /// целиком. По одному за прогон.
        /// </summary>
        private static void Opening()
        {
            float now = Time.realtimeSinceStartup;

            if (!_flapShot)
            {
                var flap = UnityEngine.Object.FindFirstObjectByType<TentFlap>();
                if (flap != null && flap.IsOpen)
                {
                    _flapShot = true;
                    Snap("открытие — полог откинут");
                }
            }

            if (!_logoShot && OpeningReveal.Showing && now - OpeningReveal.ShownSince > 0.5f)
            {
                _logoShot = true;
                Snap("открытие — надпись над лагерем");
                Write("  [ОТКРЫТИЕ] надпись над лагерем — кадр снят");
            }
        }

        // ── Сторожа глупостей (автор, 21 октября: «подумай, на какие ещё
        // глупые проблемы нужно делать проверки») ──
        //
        // Дважды в секунду, всю игру. Каждая находка — ошибка один раз
        // на случай: прогон краснеет, отчёт называет кого и где.

        private static Transform _seenTarget;
        private static float _seenSince;
        private static readonly HashSet<string> _shutShot = new();

        private static void Guards()
        {
            float now = Time.realtimeSinceStartup;
            if (now < _guardNext) return;
            _guardNext = now + 0.5f;

            Heads();
            Hidden();
            Roads();
            Stuck();
            Clipped();
            Through();
            Hanging();
            Overlapping();
        }

        private static readonly Dictionary<string, float> _together = new();

        /// <summary>
        /// Воин в воине (список сторожей 21.10): двое живых ближе 0,35 м друг
        /// к другу дольше трёх секунд игры — тела проходят друг сквозь друга.
        /// Свалка в бою на миг — не в счёт; стоят так — ошибка.
        /// </summary>
        private static void Overlapping()
        {
            if (Time.timeScale <= 0f) return;
            var all = UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.InstanceID);
            var seen = new HashSet<string>();
            for (int i = 0; i < all.Length; i++)
            {
                var a = all[i];
                if (a == null || a.IsDead) continue;
                for (int j = i + 1; j < all.Length; j++)
                {
                    var b = all[j];
                    if (b == null || b.IsDead) continue;
                    var d = a.transform.position - b.transform.position;
                    d.y = 0f;
                    if (d.magnitude > 0.35f) continue;
                    string key = a.DisplayName + "|" + b.DisplayName;
                    seen.Add(key);
                    if (!_together.TryGetValue(key, out var since)) { _together[key] = Time.time; continue; }
                    if (Time.time - since > 3f)
                        Guard("ВОИН В ВОИНЕ", key,
                            $"{a.DisplayName} и {b.DisplayName} стоят друг в друге ({d.magnitude:0.00} м) у ({a.transform.position.x:0.0}; {a.transform.position.z:0.0})");
                }
            }
            var gone = new List<string>();
            foreach (var k in _together.Keys) if (!seen.Contains(k)) gone.Add(k);
            foreach (var k in gone) _together.Remove(k);
        }

        /// <summary>
        /// «Со временем всё замирает» (автор, 21 октября, п. 16): приказ на ходу,
        /// отвергнутый или в недостижимую точку, висел вечно и выводил воина
        /// из жизни лагеря. В лагере вне набега такой приказ старше 30 с — ошибка.
        /// </summary>
        private static void Hanging()
        {
            if (UnityEngine.Object.FindFirstObjectByType<CampOpening>() == null || RaidEvent.Running) return;
            if (Time.timeScale <= 0f) return;
            foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.None))
            {
                if (w == null || w.IsDead || w is SinbinderPlayer || w.Team != Team.Player || !w.HasCommand) continue;
                var k = w.Command.Kind;
                if (k != CommandKind.Move && k != CommandKind.FallBack && k != CommandKind.AttackMove && k != CommandKind.Attack) continue;
                float age = Time.time - w.Command.IssuedAt;
                if (age > 30f)
                    Guard("ПРИКАЗ ВИСИТ", w.DisplayName + "|" + Mathf.RoundToInt(w.Command.IssuedAt),
                        $"{w.DisplayName}: приказ «{k}» висит {age:0} с — воин выпал из жизни лагеря");
            }
        }

        // ── Сквозь предмет: ноги внутри палатки, камня, стола ──

        private static string _solidsScene;
        private static readonly List<Renderer> _solids = new();

        /// <summary>
        /// «Воины нередко ходят по палаткам и другим объектам» (автор,
        /// 21 октября, п. 15; 22-го уточнил: «по верхам… если объект низкий —
        /// ничего страшного, если до бедра — убирай»). Ноги над следом
        /// предмета выше колена из корзин сборки и выше его низа на 0,25 м —
        /// идёт по нему. Мерить от нуля нельзя: шатёр Греховода на холме.
        /// Под скатом жилой палатки — её нутро, не меряем.
        /// </summary>
        private static void Through()
        {
            if (UnityEngine.Object.FindFirstObjectByType<CampOpening>() == null) return;

            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (scene != _solidsScene)
            {
                _solidsScene = scene;
                _solids.Clear();
                foreach (var basket in new[] { "Палатки", "Обстановка", "Окрестности", "Камни у тропы", "Мастерская" })
                {
                    var root = GameObject.Find(basket);
                    if (root == null) continue;
                    foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
                        if (r.enabled && r.bounds.size.y > 0.6f && r.GetComponentInParent<TentInterior>() == null)
                            _solids.Add(r);
                }
            }

            foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.None))
            {
                if (w == null || w.IsDead) continue;
                var agent = w.GetComponent<NavMeshAgent>();
                if (agent == null || !agent.isActiveAndEnabled) continue;
                var feet = w.transform.position;
                if (TentInterior.Around(feet + Vector3.up * 0.1f) != null) continue;

                foreach (var r in _solids)
                {
                    if (r == null) continue;
                    var wb = r.bounds;
                    float lift = feet.y - wb.min.y;
                    if (lift < 0.25f || feet.y > wb.max.y + 0.2f) continue;
                    if (feet.x < wb.min.x || feet.x > wb.max.x || feet.z < wb.min.z || feet.z > wb.max.z) continue;
                    // Рамка мира у повёрнутого предмета шире его самого — уточняем в его осях.
                    var local = r.transform.InverseTransformPoint(feet);
                    var b = r.localBounds;
                    if (!(local.x >= b.min.x && local.x <= b.max.x && local.z >= b.min.z && local.z <= b.max.z)
                        && !(local.x >= b.min.x && local.x <= b.max.x && local.y >= b.min.y && local.y <= b.max.y)) continue;
                    Guard("ПО ВЕРХУ", w.DisplayName + "|" + r.transform.parent?.name + "/" + r.name,
                        $"{w.DisplayName} идёт по «{r.transform.parent?.name}/{r.name}» на {lift:0.00} м над землёй у ({feet.x:0.0}; {feet.z:0.0})");
                    break;
                }
            }
        }

        // ── Предмет на пути: до всего, к чему игрок обязан подойти, есть дорога ──

        private static string _roadsScene;
        private static float _roadsSceneSince;
        private static bool _roadsDone;

        /// <summary>
        /// Раз на сцену, через три секунды после загрузки (навмеш печётся
        /// в игре): от Греховода — дорога до костра, стола совета, сундука,
        /// стола с картами, шара, круга выхода и всего, у чего в склепе F.
        /// Нет дороги — ошибка: предмет, к которому не пройти, — глупость
        /// того же рода, что сундук в склоне.
        /// </summary>
        private static void Roads()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            float now = Time.realtimeSinceStartup;
            if (scene != _roadsScene) { _roadsScene = scene; _roadsSceneSince = now; _roadsDone = false; return; }
            if (_roadsDone || now - _roadsSceneSince < 3f || !SinbinderPlayer.Exists) return;
            _roadsDone = true;

            if (!NavMesh.SamplePosition(SinbinderPlayer.Where, out var start, 2f, NavMesh.AllAreas))
            {
                Guard("ДОРОГА", scene + "|старт", $"{scene}: под Греховодом нет навмеша — идти неоткуда");
                return;
            }

            var goals = new List<(string Name, Vector3 At)>();
            void Goal(string name, Component c) { if (c != null) goals.Add((name, c.transform.position)); }

            Goal("костёр", UnityEngine.Object.FindFirstObjectByType<CampOpening>());
            Goal("сундук Марги", UnityEngine.Object.FindFirstObjectByType<TrophyChest>());
            Goal("стол с картами", UnityEngine.Object.FindFirstObjectByType<CardTable>());
            Goal("шар", UnityEngine.Object.FindFirstObjectByType<CrystalBall>());
            var council = GameObject.Find("Стол совета");
            if (council != null) goals.Add(("стол совета", council.transform.position));
            if (UnityEngine.Object.FindFirstObjectByType<CampOpening>() != null)
                goals.Add(("круг выхода", RaidEvent.ExitPoint));
            foreach (var f in UnityEngine.Object.FindObjectsByType<Crypt.CryptInteractable>(FindObjectsSortMode.None))
                goals.Add((f.name, f.transform.position));

            int ok = 0;
            var path = new NavMeshPath();
            foreach (var (name, at) in goals)
            {
                if (!NavMesh.SamplePosition(at, out var near, 2.5f, NavMesh.AllAreas))
                {
                    Guard("ДОРОГА", scene + "|" + name, $"{scene}: у «{name}» нет земли, на которую встать (2,5 м)");
                    continue;
                }
                if (!NavMesh.CalculatePath(start.position, near.position, NavMesh.AllAreas, path)
                    || path.status != NavMeshPathStatus.PathComplete)
                {
                    var end = path.corners.Length > 0 ? path.corners[path.corners.Length - 1] : start.position;
                    Guard("ДОРОГА", scene + "|" + name, $"{scene}: до «{name}» от Греховода не дойти — дорога перекрыта, "
                        + $"обрывается у ({end.x:0.0}; {end.z:0.0}), цель ({near.position.x:0.0}; {near.position.z:0.0})");
                    continue;
                }
                ok++;
            }
            Write($"  [ДОРОГА] {scene}: дойти можно до {ok} из {goals.Count}");
        }

        // ── Застрял: идёт, а с места не сходит ──

        private static readonly Dictionary<NavMeshAgent, (Vector3 At, float Since)> _still = new();

        /// <summary>
        /// Агент с целью дальше метра, не остановленный, за шесть секунд
        /// игрового времени не сдвинулся на полметра. Мир на паузе (наезд,
        /// урок, окно) не в счёт — время игры стоит.
        /// </summary>
        private static void Stuck()
        {
            if (Time.timeScale <= 0f) return;
            float now = Time.time;

            foreach (var agent in UnityEngine.Object.FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None))
            {
                if (agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh) continue;
                var w = agent.GetComponent<Warrior>();
                if (w == null || w.IsDead) { _still.Remove(agent); continue; }

                // Дошёл «почти» — не застрял: агент встаёт в метре от точки,
                // когда у неё уже стоят (первый прогон: девять «застрявших»
                // в 1,0–1,2 м от цели — все стояли там, куда шли).
                bool going = agent.hasPath && !agent.isStopped && !agent.pathPending
                          && agent.remainingDistance > agent.stoppingDistance + 1.5f;
                var at = agent.transform.position;

                if (!going || !_still.TryGetValue(agent, out var was) || (at - was.At).magnitude > 0.5f)
                {
                    _still[agent] = (at, now);
                    continue;
                }

                if (now - was.Since > 6f)
                    Guard("ЗАСТРЯЛ", w.DisplayName + "|" + Mathf.RoundToInt(at.x) + "," + Mathf.RoundToInt(at.z),
                        $"{w.DisplayName} идёт к цели в {agent.remainingDistance:0.0} м, а шесть секунд стоит у ({at.x:0.0}; {at.z:0.0}); "
                        + $"цель ({agent.destination.x:0.0}; {agent.destination.z:0.0}), путь {agent.pathStatus}, "
                        + $"в лагере — «{CampLife.Now(w)}», приказ — {(w.HasCommand ? w.Command.Kind.ToString() : "нет")}; "
                        + StuckWhy(agent));
            }
        }

        /// <summary>
        /// Почему стоит: Хорь у (-0,5; 5,8) застревает почти в каждом -Camp с 29.10 и ни разу
        /// в -All, причину не нашли (carving Ждана не помог). Скорость, желаемая скорость
        /// (есть, а хода нет — упёрся в соседа), ведёт ли агент тело, ближайший сосед и препятствие.
        /// </summary>
        private static string StuckWhy(NavMeshAgent agent)
        {
            var at = agent.transform.position;
            string near = "нет";
            float best = 3f;
            foreach (var other in UnityEngine.Object.FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None))
            {
                if (other == agent || !other.isActiveAndEnabled) continue;
                float d = Vector3.Distance(other.transform.position, at);
                if (d < best) { best = d; near = $"{other.name} в {d:0.0} м (стоит: {other.velocity.magnitude < 0.05f}, приоритет {other.avoidancePriority})"; }
            }
            string block = "нет";
            foreach (var o in UnityEngine.Object.FindObjectsByType<NavMeshObstacle>(FindObjectsSortMode.None))
            {
                if (!o.isActiveAndEnabled) continue;
                float d = Vector3.Distance(o.transform.position, at);
                if (d < 3f) { block = $"{o.name} в {d:0.0} м (вырезает: {o.carving})"; break; }
            }
            var anim = agent.GetComponentInChildren<Animator>();
            return $"скорость {agent.speed:0.0}, ход {agent.velocity.magnitude:0.00}, хочет {agent.desiredVelocity.magnitude:0.00}, "
                 + $"ведёт тело {agent.updatePosition}, приоритет {agent.avoidancePriority}, сосед: {near}, препятствие: {block}, "
                 + $"аниматор {(anim != null ? anim.speed.ToString("0.0") : "нет")}";
        }

        // ── Текст не влез: рамка обрезала надпись ──

        /// <summary>
        /// Видимая надпись со строгой рамкой (обрезка по высоте), в которой
        /// уложено меньше знаков, чем написано. Разметку (&lt;color&gt;…)
        /// не считаем — её не видно.
        /// </summary>
        private static void Clipped()
        {
            foreach (var t in UnityEngine.Object.FindObjectsByType<Text>(FindObjectsSortMode.None))
            {
                if (t == null || !t.isActiveAndEnabled || string.IsNullOrEmpty(t.text)) continue;
                if (t.verticalOverflow == VerticalWrapMode.Overflow || t.resizeTextForBestFit) continue;
                if (t.canvasRenderer.GetAlpha() < 0.05f) continue;
                var group = t.GetComponentInParent<CanvasGroup>();
                if (group != null && group.alpha < 0.05f) continue;

                string plain = System.Text.RegularExpressions.Regex.Replace(t.text, "<[^>]+>", "");
                int visible = t.cachedTextGenerator.characterCountVisible;
                int need = plain.Replace("\n", "").Replace(" ", "").Length;
                int got = Mathf.Max(0, visible);
                // characterCountVisible считает и пробелы — сравниваем грубо, с запасом.
                if (visible > 0 && got + 2 < plain.Length && plain.Length - got > 3 && need > 0)
                    Guard("ОБРЕЗАН", t.name + "|" + plain.GetHashCode(),
                        $"«{t.name}»: видно {got} знаков из {plain.Length} — «{(plain.Length > 50 ? plain.Substring(0, 50) + "…" : plain)}»");
            }
        }

        private static void Guard(string kind, string key, string text)
        {
            if (_guardSaid.Add(kind + "|" + key)) Debug.LogError($"[{kind}] {text}");
        }

        /// <summary>Верх тела по его сеткам — макушка, а не точка опоры.</summary>
        private static float Top(Component body)
        {
            float top = float.MinValue;
            foreach (var r in body.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r is ParticleSystemRenderer || r is LineRenderer) continue;
                if (r.GetComponent<TextMesh>() != null) continue;
                top = Mathf.Max(top, r.bounds.max.y);
            }
            return top == float.MinValue ? body.transform.position.y + 1.8f : top;
        }

        /// <summary>
        /// «Головы воинов торчат из палаток» (автор, 21 октября). Под скатом —
        /// макушка не выше крыши над ней. Греховода не меряем: в своём шатре
        /// он пригибается (RTS_Camera.Eye), а тело его — не тело воина.
        /// </summary>
        private static void Heads()
        {
            foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.None))
            {
                if (w == null || w.IsDead || w is SinbinderPlayer) continue;

                var feet = w.transform.position;
                var tent = TentInterior.Around(feet + Vector3.up * 0.1f);
                if (tent == null) continue;

                float over = Top(w) - tent.Ceiling(feet);
                if (over > 0.05f)
                    Guard("ГОЛОВА", w.DisplayName + "|" + tent.name,
                        $"{w.DisplayName} стоит под скатом «{tent.name}» — голова на {over:0.00} м выше крыши");
            }
        }

        /// <summary>
        /// «Карган наполовину вещал из палатки» (автор, 21 октября). Пока идёт
        /// наезд, между камерой и лицом говорящего нет палатки.
        /// </summary>
        private static void Hidden()
        {
            var talk = Dialogue.DialogueCameraController.Instance;
            var cam = Camera.main;
            if (talk == null || !talk.InDialogue || talk.Target == null || cam == null) return;

            var who = talk.Target;

            // Камера подъезжает — по пути она может пройти сквозь ткань.
            // Смотрим, когда кадр встал: через секунду после наведения.
            float now = Time.realtimeSinceStartup;
            if (who != _seenTarget) { _seenTarget = who; _seenSince = now; return; }
            if (now - _seenSince < 1f) return;

            // Стена, скат палатки или чужое тело вблизи на трети кадра и больше (w0711e: разговор
            // со Жданом — полкадра ската, перед ним Карган). Та же мерка, что выбирает план.
            float shut = talk.ShutNow();
            string whose = who.TryGetComponent<Warrior>(out var speaker) ? speaker.DisplayName : who.name;
            if (shut > 0.34f && _shutShot.Add(whose))
            {
                Guard("ЗАКРЫТ", whose, $"{whose}: кадр разговора закрыт вблизи на {shut:P0} — стена, палатка или чужое тело");
                Snap("ЗАКРЫТ кадр — " + whose);
            }

            HiddenSpeaker(who, cam, talk.Partner != null, talk.Partner);
            if (talk.Partner != null) HiddenSpeaker(talk.Partner, cam, true, who);
        }

        private static void HiddenSpeaker(Transform who, Camera cam, bool pair, Transform other)
        {
            // Лицо — той же меркой, что у камеры (рост по Scale), а не по верху сеток: верх
            // у Греховода — навершие посоха, на локоть выше головы (w0711l/m, 373 с — лицо
            // в кадре открыто, а сторож вёл отрезок мимо него, через угол палатки).
            float scale = Dialogue.DialogueCameraController.Scale(who, out float ground);
            var face = new Vector3(who.position.x, ground + 1.56f * scale, who.position.z);
            var eye = cam.transform.position;
            string name = who.TryGetComponent<Warrior>(out var w) ? w.DisplayName : who.name;

            if (pair)
            {
                var p = cam.WorldToViewportPoint(face);
                if (p.z <= 0f || p.x < 0.04f || p.x > 0.96f || p.y < 0.18f || p.y > 0.82f)
                    Guard("ОБЩИЙ ПЛАН", name, $"{name}: лицо вне общего кадра разговора ({p})");
            }

            var own = TentInterior.Around(who.position + Vector3.up * 0.1f);
            if (own != null)
                Guard("ЗАСЛОНЁН", name + "|в " + own.name, $"{name} говорит, стоя в «{own.name}» — лицо за тканью");

            float length = Vector3.Distance(eye, face);
            for (int i = 1; i < 24; i++)
            {
                var p = Vector3.Lerp(eye, face, i / 24f);
                if (Vector3.Distance(p, face) < 0.4f) break;
                var tent = TentInterior.Around(p);
                if (tent == null || tent == own) continue;
                // Чей кадр — общий, крупный или домашний: по одному лицу не понять (w0711l, 373 с).
                var mate = other != null ? TentInterior.Around(other.position + Vector3.up * 0.1f) : null;
                string key = "ЗАСЛОНЁН|" + name + "|" + tent.name;
                if (!_guardSaid.Contains(key)) Snap("ЗАСЛОНЁН кадр — " + name);
                Guard("ЗАСЛОНЁН", name + "|" + tent.name,
                    $"{name} говорит, а между камерой и лицом — «{tent.name}» ({length:0.0} м, ткань в {Vector3.Distance(p, face):0.0} м от лица; "
                    + $"лицо на {face.y - ground:0.00} м, верх сеток на {Top(who) - ground:0.00} м); камера {eye.x:0.0} {eye.y:0.0} {eye.z:0.0}, "
                    + (pair ? $"общий план с {(other != null ? other.name : "?")}" + (mate != null ? $" (тот в «{mate.name}»)" : "") : "без пары"));
                break;
            }

            // Чужое тело во весь кадр (w0511a: затылок Брата Хальда в наезде на Ждана).
            // Мерка та же, что у камеры: сердцевина рамки сетки, Греховода камера прячет сама.
            if (CombatManager.Instance == null || length < 0.5f) return;
            var ray = new Ray(eye, (face - eye) / length);
            foreach (var body in CombatManager.Instance.GetAllWarriors())
            {
                if (body == null || body is SinbinderPlayer || body.transform == who || body.transform == other) continue;
                var mesh = body.GetComponentInChildren<SkinnedMeshRenderer>();
                if (mesh == null || !mesh.enabled) continue;
                var b = mesh.bounds;
                b.size = new Vector3(b.size.x * 0.6f, b.size.y * 0.95f, b.size.z * 0.6f);
                if (!b.Contains(eye) && !(b.IntersectRay(ray, out float hit) && hit < length - 0.4f)) continue;
                Guard("ЗАСЛОНЁН", name + "|" + body.DisplayName,
                    $"{name} говорит, а между камерой и лицом — {body.DisplayName} ({length:0.0} м)");
                break;
            }
        }

        // ── Опись экранов (46-UI §1, 15 октября) ──
        //
        // Кадры «до» для работы над интерфейсом: состояния, которых шаги
        // прогона не снимают. Только в -All — обычный прогон тот, на который
        // ссылается ПОКАЗ.md. Каждое состояние — через кадр-другой после
        // того, как его поставили: панели обновляются в своём Update.

        private static float _startSeen = -1f;
        private static bool _startShot;

        /// <summary>
        /// Вопрос о сохранении: с -All — сперва кадр, когда панель провисела
        /// полторы секунды (раньше кадр шага выходил чёрным: затемнение);
        /// потом «начать заново», как и прежде.
        /// </summary>
        private static Warrior _challenger;
        private static float _challengeSince = -1f;

        private static void RavenChallenge()
        {
            _challenger = null;
            foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.None))
                if (CrowStep.Raven(w) && !w.IsDead) { _challenger = w; break; }
            if (_challenger != null && _challenger.TryGetComponent<WarriorAnimation>(out var body)) body.Challenge();
            _challengeSince = Time.realtimeSinceStartup;
        }

        /// <summary>
        /// Открытый сундук Марги вблизи: край крышки, дальний от петли, должен быть выше
        /// корпуса (крышка поднята), а не ниже (стенка откинута вниз).
        /// </summary>
        private static bool ChestLidShot()
        {
            var chest = Chest();
            var lid = chest != null ? chest.transform.Find("Крышка") : null;
            if (lid == null) { Write("  [КРЫШКА] нет сундука или крышки"); return true; }
            float top = float.MinValue;
            foreach (var r in lid.GetComponentsInChildren<Renderer>()) top = Mathf.Max(top, r.bounds.max.y);
            float up = top - lid.position.y;
            // Где крышка: поднятая на задней петле стоит над задней половиной (z < 0 в осях
            // сундука; перед — +Z, там замок). Спереди — значит, откинулась не та сторона.
            var b = new Bounds(lid.position, Vector3.zero);
            foreach (var r in lid.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            float z = chest.transform.InverseTransformPoint(b.center).z;
            Write($"  [КРЫШКА] верх над петлёй {up:F2} м, середина крышки по глубине {z:F2} — {(up > 0.3f && z < 0.05f ? "поднята сзади, как надо" : "НЕ ТАК")}");
            Sinbinder.Utilets.Snapshot.Portrait("Docs/Образцы/облик в игре", "сундук Марги — открыт, сбоку", chest.transform, chest.transform.right);
            return true;
        }

        /// <summary>Поднять скрытую пластинку (если лежит) и поставить на граммофон.</summary>
        private static void RecordAndPlay()
        {
            var disc = UnityEngine.Object.FindFirstObjectByType<HiddenRecord>();
            if (disc != null) disc.Take();
            var g = UnityEngine.Object.FindFirstObjectByType<Gramophone>();
            if (g == null) { Write("  [ПЛАСТИНКИ] граммофона в лагере нет"); return; }

            // В руках нет (собрана в прошлый прогон) — взять с полки, как игрок.
            if (RecordHands.Empty) UnityEngine.Object.FindFirstObjectByType<RecordShelf>()?.Use();
            string held = RecordHands.Empty ? "ничего" : RecordHands.Holding.Title;
            g.Use();
            var (found, total) = Core.Records.HiddenCount();
            Write($"  [ПЛАСТИНКИ] собрано {Core.Records.Owned().Count}, золотых {found} из {total}; в руках было: {held}; играет: {Sinbinder.Audio.Music.Gramophone}");

            // Ярлык — с ладонь, а не круг на полдвора (автор, 27.10: «пластинка на пол лагеря»).
            float widest = 0f;
            foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                if (r.name == "Ярлык" && r.enabled) widest = Mathf.Max(widest, r.bounds.size.x, r.bounds.size.z);
            Write($"  [ЯРЛЫК] шире всех ярлыков — {widest * 100f:F0} см: {(widest > 0.01f && widest < 0.2f ? "с ладонь, как надо" : "НЕ ТАК")}");
        }

        private static bool RecordPlaying()
        {
            if (!Sinbinder.Audio.Music.Gramophone) return false;
            var g = UnityEngine.Object.FindFirstObjectByType<Gramophone>();
            g.Use();                                                  // снять в руки: прогону музыка ни к чему
            bool inHand = !RecordHands.Empty;
            Write("  [РУКИ] строка клавиш с пластинкой в руках: «" + UI.SatchelUI.KeysLine() + "» — " + (UI.SatchelUI.KeysLine().Contains("G") ? "G видно" : "G НЕТ"));
            RecordHands.Drop();                                       // и на полку
            Write($"  [ПЛАСТИНКИ] граммофон играл, тема лагеря молчала; снята в руки: {inHand}; на полке: {RecordShelf.OnShelf().Count}");

            // На землю и обратно (автор, 27.10: «нельзя убрать пластинку из рук»).
            var shelf = UnityEngine.Object.FindFirstObjectByType<RecordShelf>();
            shelf?.Use();
            var held = RecordHands.Holding;
            RecordHands.PutDown();
            bool lying = held != null && HiddenRecord.Lying(held) && !RecordShelf.OnShelf().Contains(held);
            foreach (var h in UnityEngine.Object.FindObjectsByType<HiddenRecord>(FindObjectsSortMode.None))
                if (h.name == "Пластинка на земле") { h.Take(); break; }
            bool back = held != null && RecordHands.Holding == held;
            shelf?.PutBack();
            Write($"  [ПЛАСТИНКИ] на землю: {(lying ? "легла" : "НЕТ")}; поднята снова: {(back ? "да" : "НЕТ")}; на полку: {(RecordHands.Empty ? "да" : "НЕТ")}");
            return true;
        }

        private static Warrior Zhdan()
        {
            foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.None))
                if (w.DisplayName.Contains("Ждан") && !w.IsDead) return w;
            return null;
        }

        private static float _zhdanSatAt = -1f;

        /// <summary>Час Ждана — сейчас (BalalaikaHabit.HourNow).</summary>
        private static void ZhdanHour()
        {
            var z = Zhdan();
            if (z == null) { Write("  [ЖДАН] Ждана нет"); return; }
            BalalaikaHabit.HourNow(z);
        }

        /// <summary>Сидит на бревне с балалайкой: таз над корой, балалайка у него; кадр вблизи — смотреть глазами.</summary>
        private static bool ZhdanSeated()
        {
            var z = Zhdan();
            if (z == null) return true;
            if (!BalalaikaHabit.SeatedWith(z)) { _zhdanSatAt = -1f; return false; }
            // Поза входит плавно (переход аниматора) — снимать не в миг посадки, а когда сел (кадр 29.10 вышел
            // со стойкой вместо игры).
            if (_zhdanSatAt < 0f) _zhdanSatAt = Time.realtimeSinceStartup;
            if (Time.realtimeSinceStartup - _zhdanSatAt < 1.5f) return false;
            var lute = GameObject.Find("Balalaika");
            bool held = lute != null && lute.transform.IsChildOf(z.transform);
            Write($"  [ЖДАН] сел на бревно; балалайка у него: {(held ? "да" : "НЕТ")}; звук: {(BalalaikaHabit.Playing(z) ? "есть" : "НЕТ")}");
            var mark = new GameObject("метка кадра");
            mark.transform.position = z.transform.position - Vector3.up * 0.4f;
            Sinbinder.Utilets.Snapshot.Portrait("Docs/Образцы/облик в игре", "Ждан на бревне с балалайкой", mark.transform, z.transform.forward);
            UnityEngine.Object.Destroy(mark);
            FireAndZhdan(z);
            BalalaikaHabit.Shift = 0f;
            return true;
        }

        /// <summary>Ворон у Каргана, Гурт за Хорем (расстояние), привычка у Ждана.</summary>
        private static bool Habits()
        {
            Warrior raven = null, gurt = null, khor = null, zhdan = null;
            foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.None))
            {
                if (w.IsDead || w.DisplayName == null) continue;
                if (CrowStep.Raven(w)) raven = w;
                if (w.DisplayName.Contains("Гурт")) gurt = w;
                if (w.DisplayName.Contains("Хорь")) khor = w;
                if (w.DisplayName.Contains("Ждан")) zhdan = w;
            }
            // Ворон летает (автор, 27.10: «не улетает и не прилетает») — на плече он или в полёте, он есть.
            bool has = raven != null && RavenFlight.Has(raven);
            string bird = has ? RavenFlight.State(raven) : "НЕТ";
            bool wings = false;
            if (raven != null)
                foreach (var f in UnityEngine.Object.FindObjectsByType<RavenFlight>(FindObjectsSortMode.None))
                    foreach (var t in f.GetComponentsInChildren<Transform>(true)) if (t.name == RavenFlight.LeftWingPart) wings = true;
            string shadow = gurt != null && khor != null
                ? $"{Vector3.Distance(gurt.transform.position, khor.transform.position):F1} м"
                : "кого-то нет";
            bool lute = zhdan != null && zhdan.GetComponent<BalalaikaHabit>() != null;
            Write($"  [ПРИМЕТЫ] ворон: {bird}, крылья для полёта: {(wings ? "есть" : "НЕТ")}; Гурт от Хоря: {shadow}; привычка Ждана: {(lute ? "есть" : "НЕТ")}");
            if (raven != null) Sinbinder.Utilets.Snapshot.Portrait("Docs/Образцы/облик в игре", "Карган с вороном", raven.transform);
            return true;
        }

        private static float _satAt;

        /// <summary>Подвести Греховода к бревну у главного костра и посадить, как по F.</summary>
        private static void SitOnLog()
        {
            var stoke = UnityEngine.Object.FindFirstObjectByType<CampfireStoke>();
            var fire = stoke != null ? stoke.Centre : Vector3.zero;
            LogSeat best = null;
            float bestD = float.MaxValue;
            foreach (var s in UnityEngine.Object.FindObjectsByType<LogSeat>(FindObjectsSortMode.None))
            {
                float d = Vector3.Distance(s.transform.position, fire);
                if (d < bestD) { bestD = d; best = s; }
            }
            if (best == null || SinbinderPlayer.Instance == null) { Write("  [БРЕВНО] брёвен в лагере нет"); return; }

            var away = best.Centre - fire; away.y = 0f;
            Warp(SinbinderPlayer.Instance.gameObject, best.Centre + away.normalized * 0.9f);
            // Скрытое тело (от первого лица) Unity не анимирует — таз остался бы стоячим, и замер врал бы.
            var anim = SinbinderPlayer.Instance.GetComponentInChildren<Animator>();
            if (anim != null) anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            best.Sit();
            _satAt = Time.realtimeSinceStartup;
        }

        private static bool SatOnLog()
        {
            if (Time.realtimeSinceStartup - _satAt < 1.5f) return false;
            var hero = SinbinderPlayer.Instance;
            var seat = LogSeat.Taken;
            if (hero == null || seat == null) { Write("  [БРЕВНО] сел: НЕТ"); return true; }
            Transform hips = null;
            foreach (var t in hero.GetComponentsInChildren<Transform>()) if (t.name == "Hips") { hips = t; break; }
            float top = seat.GetComponent<Renderer>().bounds.max.y;
            float lift = hips != null ? hips.position.y - top : float.NaN;
            var anim = hero.GetComponentInChildren<Animator>();
            bool sitClip = anim != null && anim.GetCurrentAnimatorStateInfo(0).IsName(BodyMotion.Sit);
            bool ok = hips != null && Mathf.Abs(lift) < 0.25f && sitClip;
            Write($"  [БРЕВНО] сел: да; клип «сидя»: {(sitClip ? "да" : "НЕТ")}; таз над верхом бревна {lift:F2} м — {(ok ? "сидит на бревне" : "НЕ ТАК")}");
            Sinbinder.Utilets.Snapshot.Portrait("Docs/Образцы/облик в игре", "Греховод на бревне", hero.transform);
            return true;
        }

        private static bool RoseFromLog()
        {
            var hero = SinbinderPlayer.Instance;
            var agent = hero != null ? hero.GetComponent<UnityEngine.AI.NavMeshAgent>() : null;
            Write($"  [БРЕВНО] встал: {(!LogSeat.Sitting ? "да" : "НЕТ")}; на навмеше: {(agent != null && agent.isOnNavMesh ? "да" : "НЕТ")}");
            return true;
        }

        // ---------------------------------------------------------- учебник: серии кадров

        private static float _reelAt;
        private static bool _reelEyes;
        private static RecordShelf _reelShelf;
        private static bool _reelTook;

        /// <summary>Серия кончилась — доделать (встать с бревна…) и идти дальше.</summary>
        private static bool ReelDone(Action after)
        {
            if (Sinbinder.Utilets.Reel.Rolling) return false;
            after?.Invoke();
            return true;
        }

        private static void ReelLog()
        {
            SitOnLog();
            if (LogSeat.Taken != null) Sinbinder.Utilets.Reel.Aim(LogSeat.Taken.Centre, 6f);
            Sinbinder.Utilets.Reel.Start("бревно", 4.5f);
        }

        private static void ReelStoke()
        {
            var stoke = UnityEngine.Object.FindFirstObjectByType<CampfireStoke>();
            if (stoke == null || SinbinderPlayer.Instance == null) return;
            var c = stoke.Centre;
            Warp(SinbinderPlayer.Instance.gameObject, new Vector3(c.x, 0f, c.z) + Vector3.back * 2.2f);
            Sinbinder.Utilets.Reel.Aim(c, 8f);
            Sinbinder.Utilets.Reel.Start("полено", 4.5f);
            // Как игрок: полено из поленницы — в руки, из рук — в огонь (КТ1 п. 16).
            var pile = GameObject.Find("Поленница");
            Write("  [ПОЛЕННИЦА] " + (pile != null ? "сложена у огня в " + Vector3.Distance(pile.transform.position, c).ToString("F1") + " м" : "НЕТ — сложить было негде"));
            stoke.TakeLog();
            Write("  [ПОЛЕННИЦА] полено в руках: " + (CampfireStoke.Carrying ? "да" : "нет"));
            stoke.Feed();
        }

        /// <summary>Колодец (КТ1 п. 15): глоток варева — зелень; F у колодца — ведро, всплеск, зелень уходит.</summary>
        private static void ReelWell()
        {
            var well = CampWell.Instance;
            if (well == null || SinbinderPlayer.Instance == null) { Write("  [КОЛОДЕЦ] НЕТ — места на краю лагеря не нашлось"); return; }
            var c = well.transform.position;
            var fire = UnityEngine.Object.FindFirstObjectByType<CampfireStoke>();
            var toFire = fire != null ? fire.Centre - c : Vector3.back; toFire.y = 0f;
            Warp(SinbinderPlayer.Instance.gameObject, c + toFire.normalized * 1.6f);
            Sinbinder.Utilets.Reel.Aim(c + Vector3.up * 0.8f, 7f);
            Sinbinder.Utilets.Reel.Start("колодец", 4.5f);
            Brew.Sip(2, c);
            bool before = Brew.Active;
            well.Wash();
            Write($"  [КОЛОДЕЦ] в {(fire != null ? Vector3.Distance(c, fire.Centre) : 0f):F1} м от огня; варево до умывания: {(before ? "действует" : "НЕТ")}");
        }

        /// <summary>Ворон на насесте вблизи, восемь секунд — дольше одного круга «почистил перья, встряхнулся» (КТ1 п. 7).</summary>
        private static void ReelPreen()
        {
            Warrior master = null;
            foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.None))
                if (!w.IsDead && CrowStep.Raven(w)) master = w;
            if (master == null || !RavenFlight.Perched(master, out var bird)) { Write("  [ВОРОН] не на насесте — крупно не снять"); return; }
            Sinbinder.Utilets.Reel.Aim(bird.position, 2.2f);
            Sinbinder.Utilets.Reel.Start("ворон на насесте", 8f);
        }

        private static void ReelRaven()
        {
            RavenUp();
            Warrior master = null;
            foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.None))
                if (!w.IsDead && CrowStep.Raven(w)) master = w;
            if (master != null) Sinbinder.Utilets.Reel.Aim(master.transform.position + Vector3.up * 3f, 20f);
            Sinbinder.Utilets.Reel.Start("ворон", 6f);
        }

        /// <summary>Глазами у полки: взгляд на одну пластинку, на другую — подсказка меняется; F — та, на которую смотрит.</summary>
        private static void ReelShelf()
        {
            _reelShelf = UnityEngine.Object.FindFirstObjectByType<RecordShelf>();
            _reelTook = false;
            _reelAt = Time.realtimeSinceStartup;
            var hero = SinbinderPlayer.Instance;
            if (_reelShelf == null || hero == null || _reelShelf.Shown.Count < 3) { Write("  [УЧЕБНИК] полка: мало пластинок — без серии"); _reelShelf = null; return; }
            // Встать перед полкой — с той стороны, что ближе к середине шатра.
            var s = _reelShelf.transform;
            var tent = TentInterior.Around(s.position);
            var mid = tent != null ? tent.transform.position : s.position - s.forward;
            var a = s.position + s.forward * 1.1f;
            var b = s.position - s.forward * 1.1f;
            Warp(hero.gameObject, (a - mid).sqrMagnitude < (b - mid).sqrMagnitude ? a : b);
            var view = Camera.main != null ? Camera.main.GetComponent<RTS_Camera>() : null;
            _reelEyes = view != null && view.FirstPersonNow;
            Sinbinder.Utilets.Reel.Eyes(_reelShelf.DiscAt(0));
            Sinbinder.Utilets.Reel.Start("полка", 6.5f);
        }

        private static bool ReelShelfTick()
        {
            if (_reelShelf == null) return true;
            float t = Time.realtimeSinceStartup - _reelAt;
            if (t < 2.2f) Sinbinder.Utilets.Reel.Eyes(_reelShelf.DiscAt(0));
            else if (t < 4.4f) Sinbinder.Utilets.Reel.Eyes(_reelShelf.DiscAt(2));
            else if (!_reelTook && _reelShelf.Shown.Count > 2) { _reelTook = true; _reelShelf.Take(_reelShelf.Shown[2]); }
            if (Sinbinder.Utilets.Reel.Rolling) return false;
            // Вернуть, как было: пластинку — на полку, взгляд — сверху, если смотрел сверху.
            _reelShelf.PutBack();
            var view = Camera.main != null ? Camera.main.GetComponent<RTS_Camera>() : null;
            if (view != null && view.FirstPersonNow && !_reelEyes) view.Switch();
            Write($"  [УЧЕБНИК] полка: взята по взгляду — {(_reelTook ? "да" : "НЕТ")}");
            return true;
        }

        private static RavenFlight _bird;
        private static float _birdAt;

        private static void RavenUp()
        {
            Warrior raven = null;
            foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.None))
                if (!w.IsDead && CrowStep.Raven(w)) raven = w;
            _bird = raven != null ? RavenFlight.Launch(raven) : null;
            _birdAt = Time.realtimeSinceStartup;
        }

        private static bool RavenPerched()
        {
            Warrior master = null;
            foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.None))
                if (!w.IsDead && CrowStep.Raven(w)) master = w;
            if (master == null) { Write("  [ВОРОН] хозяина нет"); return true; }
            if (!RavenFlight.Perched(master, out var bird)) return false;
            bool tree = false;
            foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
                if ((mf.name.StartsWith("DeadTree") || mf.name.StartsWith("AxeTree")) && Vector3.Distance(mf.transform.position, bird.position) < 2.5f) tree = true;
            Write($"  [ВОРОН] сел: {(tree ? "на ветку" : "на конёк")}, на высоте {bird.position.y:F1} м");
            var mark = new GameObject("метка кадра");
            mark.transform.position = bird.position - Vector3.up * 1.0f;
            Sinbinder.Utilets.Snapshot.Portrait("Docs/Образцы/облик в игре", tree ? "ворон на ветке" : "ворон на коньке", mark.transform, Vector3.zero);
            UnityEngine.Object.Destroy(mark);
            return true;
        }

        private static bool RavenAloft()
        {
            if (Time.realtimeSinceStartup - _birdAt < 3.5f) return false;
            if (_bird == null) { Write("  [ВОРОН] ворона нет — не взлетел: НЕТ"); return true; }
            Warrior master = null;
            foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.None))
                if (!w.IsDead && CrowStep.Raven(w)) master = w;
            float up = master != null ? _bird.transform.position.y - master.transform.position.y : 0f;
            bool open = false;
            foreach (var t in _bird.GetComponentsInChildren<Transform>()) if (t.name == RavenFlight.LeftWingPart && t.gameObject.activeInHierarchy) open = true;
            bool flying = master != null && RavenFlight.Flying(master);
            string state = master != null ? RavenFlight.State(master) : "нет";
            Write($"  [ВОРОН] {state}, над Карганом {up:F1} м, крылья раскрыты: {(open ? "да" : "НЕТ")} — {(flying && up > 2f && open ? "летает" : "НЕ ТАК")}");
            Sinbinder.Utilets.Snapshot.Portrait("Docs/Образцы/облик в игре", "ворон в полёте", _bird.transform);
            return true;
        }

        /// <summary>Кто у котла, что ответят на F; в скольких живых палатках есть пол в рост.</summary>
        private static bool PotAndTents()
        {
            var pot = Cauldron.Instance;
            if (pot == null) Write("  [КОТЁЛ] котла в лагере нет");
            else
            {
                var at = new List<string>();
                foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.None))
                    if (Cauldron.Fits(w, out _)) at.Add(w.DisplayName);
                Warp(SinbinderPlayer.Instance.gameObject, pot.transform.position + Vector3.back * 1.2f);
                pot.Taste();
                Write($"  [КОТЁЛ] живут у котла: {string.Join(", ", at)}; F — сказано вслух, над головой");
                Sinbinder.Utilets.Snapshot.Portrait("Docs/Образцы/облик в игре", "котёл у огня", pot.transform);
            }

            int open = 0, total = 0;
            foreach (var t in UnityEngine.Object.FindObjectsByType<TentInterior>(FindObjectsSortMode.None))
            {
                if (t.name.Contains("павшего") || t.name.Contains("Греховода")) continue;
                total++;
                if (UnityEngine.AI.NavMesh.SamplePosition(t.transform.position + Vector3.up * 0.1f, out _, 0.4f, UnityEngine.AI.NavMesh.AllAreas))
                    open++;
            }
            Write($"  [ПАЛАТКИ] с полом в рост внутри: {open} из {total}");
            return true;
        }

        private static float _eyesAt;

        /// <summary>Через семь секунд после зова — кадр туда, где проступили глаза.</summary>
        private static bool EyesShot()
        {
            if (Time.realtimeSinceStartup - _eyesAt < 7f) return false;
            var dir = SkyEyes.Where();
            var cam = Camera.main;
            if (dir == Vector3.zero || cam == null || !SinbinderPlayer.Exists) { Write("  [ГЛАЗА] не проступили"); return false; }
            var rig = cam.GetComponent<RTS_Camera>();
            if (rig != null) rig.enabled = false;
            var was = (cam.transform.position, cam.transform.rotation, cam.fieldOfView);
            cam.transform.SetPositionAndRotation(SinbinderPlayer.Where + Vector3.up * 1.7f, Quaternion.LookRotation(dir));
            cam.fieldOfView = 60f;
            Sinbinder.Utilets.Snapshot.Now("Docs/Образцы/облик в игре", "глаза в небе");
            cam.transform.SetPositionAndRotation(was.position, was.rotation);
            cam.fieldOfView = was.fieldOfView;
            if (rig != null) rig.enabled = true;
            Write("  [ГЛАЗА] проступили; кадр снят");
            return true;
        }

        /// <summary>Кадр луны: камера у глаз Греховода, смотрит на луну («Холодный свет»).</summary>
        private static bool MoonShot()
        {
            var key = GameObject.Find("Холодный свет");
            var cam = Camera.main;
            if (key == null || cam == null || !SinbinderPlayer.Exists) { Write("  [ЛУНА] нечем снять"); return true; }
            var rig = cam.GetComponent<RTS_Camera>();
            if (rig != null) rig.enabled = false;
            var was = (cam.transform.position, cam.transform.rotation, cam.fieldOfView);
            var eye = SinbinderPlayer.Where + Vector3.up * 1.7f;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(-key.transform.forward));
            cam.fieldOfView = 60f;
            bool moon = GameObject.Find("Луна") != null;
            Sinbinder.Utilets.Snapshot.Now("Docs/Образцы/облик в игре", "луна глазами Греховода");
            cam.transform.SetPositionAndRotation(was.position, was.rotation);
            cam.fieldOfView = was.fieldOfView;
            if (rig != null) rig.enabled = true;
            Write(moon ? "  [ЛУНА] в небе; кадр снят" : "  [ЛУНА] нет в сцене");
            return true;
        }

        /// <summary>Портрет Одноглазого Хоря — села ли повязка на глазницу (SinEyes.Patch).</summary>
        private static bool OneEyeShot()
        {
            foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.None))
            {
                if (w.IsDead || w.DisplayName == null || !w.DisplayName.Contains("Одноглаз")) continue;
                bool patched = false;
                foreach (var t in w.GetComponentsInChildren<Transform>(true)) if (t.name == "EyePatch") patched = true;
                Write(patched ? "  [ПОВЯЗКА] у Хоря на глазу" : "  [ПОВЯЗКА] нет — повязка не села");
                Sinbinder.Utilets.Snapshot.Portrait("Docs/Образцы/облик в игре", "Хорь — повязка", w.transform);
                return true;
            }
            Write("  [ПОВЯЗКА] Хоря в лагере нет");
            return true;
        }

        /// <summary>Через две секунды вызова — портрет Каргана (руки разведены).</summary>
        private static bool RavenChallengeShot()
        {
            if (_challenger == null) { Write("  [ВЫЗОВ] Каргана в лагере нет"); return true; }
            if (Time.realtimeSinceStartup - _challengeSince < 2.0f) return false;
            Sinbinder.Utilets.Snapshot.Portrait("Docs/Образцы/облик в игре", "Карган — вызов", _challenger.transform);
            Write("  [ВЫЗОВ] Карган бросил вызов — кадр снят");
            return true;
        }

        /// <summary>
        /// Два кадра вблизи: балалайка у костра (28-ORDERS §8.2) и голова Каргана —
        /// горят ли глаза цветом Гордыни, не уходя в белый (§135.51). Портрет целится
        /// в опору + метр — метку ставим на метр ниже того, что снимаем.
        /// </summary>
        private static bool CampLooks()
        {
            void Close(string name, Vector3 at, Vector3 dir)
            {
                var mark = new GameObject("метка кадра");
                mark.transform.position = at - Vector3.up * 1.2f;
                Sinbinder.Utilets.Snapshot.Portrait("Docs/Образцы/облик в игре", name, mark.transform, dir);
                UnityEngine.Object.Destroy(mark);
            }

            var lute = GameObject.Find("Balalaika");
            if (lute != null) Close("балалайка у костра", lute.transform.position + Vector3.up * 0.3f, Vector3.zero);
            else Write("  [ЛАГЕРЬ] балалайки нет — props.py не собран?");

            foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.None))
            {
                if (!w.DisplayName.StartsWith("Карган")) continue;
                Transform head = null;
                foreach (var t in w.GetComponentsInChildren<Transform>())
                    if (t.name == "Head") { head = t; break; }
                if (head != null) Close("Карган — глаза", head.position, w.transform.forward);
                break;
            }
            return true;
        }

        /// <summary>Куда кладутся кадры постоянного списка (58-ROADMAP): рядом с кадрами прогона.</summary>
        private const string Checkpoint = "Docs/Образцы/прохождение";

        /// <summary>
        /// Кадр 1 постоянного списка (58-ROADMAP): лагерь ночью общим планом — костёр,
        /// факелы, небо, туман. Кадры шагов сняты тактической камерой сверху: неба в них нет.
        /// Кадр 2 — в миг посадки Ждана (<see cref="FireAndZhdan"/>).
        ///
        /// Общий план: восемнадцать метров от огня, четыре или шесть над землёй, взгляд
        /// почти горизонтально — небо в верхней половине. Из восьми сторон и двух высот
        /// берём ту, где огонь открыт, камера не в палатке и меньше всего кадра закрыто
        /// вблизи: в кадре w0711v ближняя палатка слева занимала четверть кадра.
        /// </summary>
        private static bool CheckpointCamp()
        {
            var fire = UnityEngine.Object.FindFirstObjectByType<CampfireStoke>();
            if (fire == null) { Write("  [КТ] костра нет — общего плана не будет"); return true; }
            var c = fire.Centre;

            try
            {
                var at = c + Vector3.up * 2.2f;
                Vector3 best = Vector3.zero;
                int side = -1, least = int.MaxValue;
                float lift = 0f;
                for (int k = 0; k < 8; k++)
                {
                    var d = Quaternion.Euler(0f, 22.5f + 45f * k, 0f) * Vector3.forward;
                    var foot = c + d * 18f;
                    float ground = Physics.Raycast(foot + Vector3.up * 60f, Vector3.down, out var hit, 120f) ? hit.point.y : c.y;
                    foreach (float up in new[] { 4f, 6f })
                    {
                        var from = new Vector3(foot.x, ground + up, foot.z);
                        if (best == Vector3.zero) best = from;
                        if (Physics.CheckSphere(from, 0.7f) || Physics.Linecast(from, at)) continue;
                        int near = NearCover(from, at);
                        if (near >= least) continue;
                        least = near; best = from; side = k; lift = up;
                    }
                }
                Write($"  [КТ] общий план: сторона {(side < 0 ? "первая (чистой нет)" : side.ToString())}, "
                    + $"{Vector3.Distance(best, c):F0} м от огня, {lift:F0} м над землёй, закрыто вблизи {(side < 0 ? 0 : least)} из 45 лучей");
                Bare(() => Sinbinder.Utilets.Snapshot.Look(Checkpoint, "КТ 1 — лагерь ночью", best, at));
            }
            catch (Exception e) { Write("  [СНИМОК НЕ ВЫШЕЛ] общий план: " + e.Message); }
            return true;
        }

        /// <summary>
        /// Сколько кадра закрыто вблизи: сетка 9×5 лучей по полю зрения снимка
        /// (по вертикали 30°, кадр 16:9) — луч, упёршийся во что-то ближе 13 м
        /// (огонь в 18; при 9 м палатка в 10–12 м прошла как чистая, прогон w0711za).
        /// Земля — не заслон: ровное, смотрящее вверх, не считаем.
        /// </summary>
        private static int NearCover(Vector3 from, Vector3 at)
        {
            var look = Quaternion.LookRotation((at - from).normalized);
            float tanV = Mathf.Tan(15f * Mathf.Deg2Rad), tanH = tanV * 16f / 9f;
            int near = 0;
            for (int x = 0; x < 9; x++)
                for (int y = 0; y < 5; y++)
                {
                    var ray = look * new Vector3(tanH * (x / 4f - 1f), tanV * (y / 2f - 1f), 1f).normalized;
                    if (!Physics.Raycast(from, ray, out var hit, 13f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (hit.normal.y > 0.8f) continue;   // ровное снизу — земля, не заслон
                    near++;
                }
            return near;
        }

        /// <summary>
        /// Кадр постоянного списка без линий по земле: круг голоса и круги выделения
        /// (LineRenderer) — разметка приказа, а не облик лагеря. В кадре w0711v круг
        /// голоса шёл через весь общий план — по холму, мимо костра, через палатки.
        /// </summary>
        private static void Bare(Action shot)
        {
            var off = new List<LineRenderer>();
            foreach (var line in UnityEngine.Object.FindObjectsByType<LineRenderer>(FindObjectsSortMode.None))
                if (line.enabled) { line.enabled = false; off.Add(line); }
            try { shot(); }
            finally { foreach (var line in off) if (line != null) line.enabled = true; }
        }

        /// <summary>
        /// Кадр 2 постоянного списка: костёр крупно, Ждан с балалайкой. Снимается в миг,
        /// когда он сидит (<see cref="ZhdanSeated"/>): шагом позже смена кончается, и он
        /// уже стоит (кадр w0711v). Камера низко за огнём, чуть в стороне: пламя
        /// в ближнем углу, Ждан за ним на бревне.
        ///
        /// В три метра от огня, а не в полтора: вплотную пламя ложилось на объектив тёплым
        /// пятном без языков (КТ1, кадр 2). Сторона — та, где за Жданом никто не стоит:
        /// тёмный скелет в шлеме прямо за ним сливался с ним в одну фигуру.
        /// </summary>
        private static void FireAndZhdan(Warrior zhdan)
        {
            try
            {
                var fire = UnityEngine.Object.FindFirstObjectByType<CampfireStoke>();
                if (fire == null) { Write("  [КТ] костра нет — кадра у костра не будет"); return; }
                var c = fire.Centre;
                var to = zhdan.transform.position - c; to.y = 0f;
                if (to.sqrMagnitude < 0.01f) to = Vector3.forward;
                var dir = to.normalized;
                var aside = Vector3.Cross(Vector3.up, dir);
                var face = zhdan.transform.position + Vector3.up * 0.95f;
                Vector3 from = Vector3.zero;
                int fewest = int.MaxValue;
                foreach (float s in new[] { 1f, -1f })
                {
                    var spot = c - dir * 3.0f + aside * (1.5f * s) + Vector3.up * 1.3f;
                    var ray = (face - spot).normalized;
                    int behind = 0;
                    foreach (var other in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.None))
                    {
                        if (other == zhdan || other.IsDead) continue;
                        var rel = other.transform.position + Vector3.up * 0.95f - face;
                        float along = Vector3.Dot(rel, ray);
                        if (along < 0.2f || along > 4f) continue;
                        if ((rel - ray * along).magnitude < 0.8f) behind++;
                    }
                    if (behind >= fewest) continue;
                    fewest = behind; from = spot;
                }
                // Взгляд ниже: при Lerp(огонь + 0,6 м, лицо, 0,55) костёр срезало нижним
                // краем (прогон w0711za). Так — дрова и пламя целиком, Ждан у верхней трети.
                var at = Vector3.Lerp(c + Vector3.up * 0.2f, face, 0.35f);
                Write($"  [КТ] костёр крупно: Ждан сидит в {to.magnitude:F1} м от огня, за ним в кадре {fewest}");
                Bare(() => Sinbinder.Utilets.Snapshot.Look(Checkpoint, "КТ 2 — костёр и Ждан с балалайкой", from, at));
            }
            catch (Exception e) { Write("  [СНИМОК НЕ ВЫШЕЛ] костёр крупно: " + e.Message); }
        }

        /// <summary>
        /// Кадр 5 постоянного списка: дверь склепа и луч из неё (<see cref="CryptShaft"/>) —
        /// изнутри зала, от алтаря назад к проёму: полосы идут к камере, пыль в них видна.
        /// </summary>
        private static bool CheckpointCrypt()
        {
            try
            {
                var gate = GameObject.Find("Вход в склеп");
                if (gate == null) { Write("  [КТ] входа в склеп нет — кадра двери не будет"); return true; }
                var g = gate.transform.position;
                var inside = Vector3.back;
                var hall = GameObject.Find("Зал");
                if (hall != null)
                {
                    var to = hall.transform.position - g; to.y = 0f;
                    if (to.sqrMagnitude > 0.01f) inside = to.normalized;
                }
                var aside = Vector3.Cross(Vector3.up, inside);
                var from = g + inside * 7f + aside * 1.4f + Vector3.up * 1.6f;
                var at = g + inside * 0.8f + Vector3.up * 1.7f;
                Write($"  [КТ] дверь склепа: камера в {Vector3.Distance(from, g):F1} м от входа"
                    + (Physics.Linecast(from, at) ? ", между ней и дверью что-то стоит" : ""));
                Bare(() => Sinbinder.Utilets.Snapshot.Look(Checkpoint, "КТ 5 — дверь склепа и луч", from, at));
            }
            catch (Exception e) { Write("  [СНИМОК НЕ ВЫШЕЛ] дверь склепа: " + e.Message); }
            return true;
        }

        private static float _jarSince = -1f;

        /// <summary>Выделен — через полторы секунды кадр экрана с панелью, и выделение снять.</summary>
        private static bool JarShot()
        {
            var manager = SelectionManager.Instance;
            if (_clicked == null || manager == null) return true;
            if (_jarSince < 0f) _jarSince = Time.realtimeSinceStartup;
            if (Time.realtimeSinceStartup - _jarSince < 1.5f) return false;

            var jar = UnityEngine.Object.FindFirstObjectByType<UI.SoulJarView>();
            Write($"  [ПАНЕЛЬ] банка души: {(jar != null ? "есть" : "нет — капля")}, выделен {_clicked.name}");
            Snap("панель — банка души");
            manager.Drop(_clicked);
            return true;
        }

        private static float _digSince = -1f;

        /// <summary>
        /// Копатель стоит на коленях у ямки — портрет; до тех пор ждём. Через
        /// две секунды после начала: в первый миг он ещё стоит (переход позы).
        /// </summary>
        private static bool DiggerSeen()
        {
            foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.None))
            {
                if (!Wardrobe.Digger(w) || !w.TryGetComponent<WarriorAnimation>(out var body)) continue;
                if (!body.Digging) { _digSince = -1f; return false; }
                if (_digSince < 0f) _digSince = Time.time;
                if (Time.time - _digSince < 2f) return false;
                Write($"  [ПРИМЕТА] {w.DisplayName} копает у ({w.transform.position.x:0.0}; {w.transform.position.z:0.0})");
                Sinbinder.Utilets.Snapshot.Portrait("Docs/Образцы/облик в игре", "Марга копает", w.transform, Vector3.zero);
                return true;
            }
            Write("  [ПРИМЕТА] копателя в лагере нет");
            return true;
        }

        /// <summary>Снят ли кадр спины со знаменем.</summary>
        private static bool _bannerShot;

        /// <summary>
        /// Сцена у огня прошла: <see cref="RatBanner.Named"/>; кадр спины со знаменем.
        /// </summary>
        private static bool BannerNamed()
        {
            if (!RatBanner.Named) return false;

            // Сцена проходит, пока снимается замер кадра после провожатого, —
            // поймать её посреди не выходит. Знамя видно и потом: портрет Хоря
            // со спины.
            if (!_bannerShot)
            {
                _bannerShot = true;
                foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.None))
                    if (w.DisplayName == RatBanner.Bearer)
                        Sinbinder.Utilets.Snapshot.Portrait("Docs/Образцы/облик в игре", "знамя — Хорь спиной",
                            w.transform, -w.transform.forward);
            }
            return true;
        }

        private static bool StartAnswered()
        {
            if (SessionState.GetBool(AllOn, false) && !_startShot && Sinbinder.UI.StartPanel.Waiting)
            {
                float now = Time.realtimeSinceStartup;
                if (_startSeen < 0f) _startSeen = now;
                if (now - _startSeen < 1.5f) return false;
                _startShot = true;
                Snap("опись — вопрос о сохранении");
            }
            Sinbinder.UI.StartPanel.ChooseFresh();
            return !Sinbinder.UI.StartPanel.Waiting;
        }

        private static int _invStage;
        private static float _invAt;

        private static void InventoryStart()
        {
            _invStage = 0;
            _invAt = Time.realtimeSinceStartup;
        }

        /// <summary>
        /// Один воин → группа из троих → один Греховод → пауза; по кадру
        /// на каждое. Одиночный — здесь же: кадр шага «выделенный получает
        /// круг» снят в миг выделения, когда полоса ещё не выехала.
        /// </summary>
        private static bool InventoryDone()
        {
            float now = Time.realtimeSinceStartup;
            if (now < _invAt) return false;

            var own = Own();
            switch (_invStage)
            {
                case 0:
                    Deselect();
                    if (own.Count > 0) Select(own[0]);
                    break;
                case 1:
                    Snap("опись — выбран один воин");
                    Deselect();
                    for (int i = 0; i < Mathf.Min(3, own.Count); i++) Select(own[i]);
                    break;
                case 2:
                    Snap("опись — выбрана группа");
                    Deselect();
                    Select(SinbinderPlayer.Instance);
                    break;
                case 3:
                    Snap("опись — выбран Греховод");
                    Deselect();
                    Pause("Open");
                    break;
                case 4:
                    Snap("опись — пауза");
                    Pause("Close");
                    return true;
            }

            _invStage++;
            _invAt = now + 0.8f;
            return false;
        }

        private static void Select(Warrior w)
        {
            var unit = w != null ? w.GetComponent<SelectionComponent>() : null;
            var manager = SelectionManager.Instance;
            if (unit == null || manager == null) return;
            typeof(SelectionManager).GetMethod("SelectUnit", BindingFlags.NonPublic | BindingFlags.Instance)
                ?.Invoke(manager, new object[] { unit });
        }

        private static void Deselect()
        {
            var manager = SelectionManager.Instance;
            if (manager == null) return;
            typeof(SelectionManager).GetMethod("DeselectAll", BindingFlags.NonPublic | BindingFlags.Instance)
                ?.Invoke(manager, null);
        }

        /// <summary>Открыть или закрыть меню паузы тем же методом, что Esc.</summary>
        private static void Pause(string method)
        {
            var menu = UnityEngine.Object.FindFirstObjectByType<UI.PauseMenu>();
            if (menu == null) { Write("  [ОПИСЬ] меню паузы в сцене нет"); return; }
            typeof(UI.PauseMenu).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)
                ?.Invoke(menu, null);
        }

        // ── Стол с картами (автор, 2 октября) ──

        private static bool _cardsShot, _cardsTold;

        private static void GoToCards()
        {
            _cardsShot = false;
            _cardsTold = false;
            var table = CardTable.Instance;
            if (table != null) HeroTo(table.transform, 1.2f);
        }

        /// <summary>
        /// Подсесть к картам: дойти, F — камера смотрит на игру; кадр снимает
        /// ветка «кадр занят» в Tick и там же встаёт. Никого за картами — шаг
        /// проходит с записью: место выбирают души, а не прогон.
        /// </summary>
        private static bool AtCards()
        {
            var table = CardTable.Instance;
            if (table == null)
            {
                if (!_cardsTold) Write("  [КАРТЫ] стола с картами в сцене нет");
                _cardsTold = true;
                return true;
            }
            if (_cardsShot) return true;
            if (!CardTable.Near || CardTable.Watching) return false;

            var players = table.Players();
            if (players.Count == 0)
            {
                if (!_cardsTold) Write("  [КАРТЫ] за картами никого — подсесть не к кому");
                _cardsTold = true;
                return true;
            }

            var names = new List<string>();
            foreach (var p in players) names.Add(p.DisplayName);
            Write("  [КАРТЫ] за картами: " + string.Join(", ", names));
            table.SitDown();
            return false;
        }

        // ── Лагерь живёт: пять минут игры ──

        /// <summary>Сколько минут игры стоять в лагере — столько, сколько просил план.</summary>
        private const float CampMinutes = 5f;

        /// <summary>
        /// Во сколько раз быстрее идёт игра, пока стоим. Места и разговоры
        /// идут по игровым часам, а пять настоящих минут — больше, чем
        /// весь остальной прогон.
        /// </summary>
        private const float CampFast = 6f;

        private static float _campFrom;
        private static readonly Dictionary<Warrior, string> _campWhere = new();
        private static readonly HashSet<string> _campMovers = new();
        private static readonly HashSet<string> _heardLines = new();
        private static int _campMoves, _campLines, _campShots;

        /// <summary>
        /// Сколько прошёл каждый за пять минут. Переходы между местами считают
        /// смену места; «стоят как вкопанные» (автор, 26 сентября) видно только
        /// по шагам — по метрам.
        /// </summary>
        private static readonly Dictionary<Warrior, float> _campWalked = new();
        private static readonly Dictionary<Warrior, Vector3> _campLast = new();

        private static void WatchCamp()
        {
            _campFrom = Time.time;
            _campWalked.Clear();
            _campLast.Clear();
            EditorApplication.update -= Camp;
            EditorApplication.update += Camp;
        }

        /// <summary>Каждый кадр: кто сменил место, кто что сказал.</summary>
        private static void Camp()
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= Camp; return; }
            if (!Paused() && Time.timeScale > 0f && Time.timeScale < CampFast) Time.timeScale = CampFast;

            foreach (var w in Own())
            {
                string now = CampLife.Now(w);
                if (string.IsNullOrEmpty(now)) continue;

                var at = w.transform.position;
                if (_campLast.TryGetValue(w, out var before))
                {
                    var step = at - before;
                    step.y = 0f;
                    _campWalked[w] = (_campWalked.TryGetValue(w, out float sum) ? sum : 0f) + step.magnitude;
                }
                _campLast[w] = at;

                if (!_campWhere.TryGetValue(w, out string was))
                {
                    _campWhere[w] = now;
                    Write($"  [МЕСТО] {CampClock()} {w.DisplayName} — {now}");
                    continue;
                }
                if (was == now) continue;

                _campWhere[w] = now;
                _campMoves++;
                _campMovers.Add(w.DisplayName);
                Write($"  [МЕСТО] {CampClock()} {w.DisplayName}: {was} → {now}");
            }

            var live = Bubbles();
            bool fresh = false;
            foreach (var (who, line, until) in live)
            {
                if (!_heardLines.Add(who + "|" + line + "|" + until.ToString("F1"))) continue;
                fresh = true;
                _campLines++;
                Write($"  [РЕПЛИКА] {CampClock()} {who}: «{line}»");
            }

            // Кадр, когда над головами двое: читается ли строка с высоты
            // камеры, решают глаза, а не отчёт.
            if (fresh && live.Count >= 2 && _campShots < 3)
            {
                _campShots++;
                Snap("лагерь — реплики " + _campShots);
            }
        }

        private static bool CampDone()
        {
            if (Time.time - _campFrom < CampMinutes * 60f) return false;

            EditorApplication.update -= Camp;
            if (Mathf.Approximately(Time.timeScale, CampFast)) Time.timeScale = 1f;

            // Тела вблизи — по одному на оболочку: с высоты тактической
            // камеры скелет, зомби и призрак неотличимы, а отряд с 25 сентября
            // — все три (слово автора: «не хватает разнообразия»).
            var bodies = new HashSet<Core.ShellType>();
            foreach (var w in Own())
                if (bodies.Add(w.Shell))
                    Sinbinder.Utilets.Snapshot.Portrait("Docs/Образцы/облик в игре",
                        "лагерь — " + w.Shell + " — " + w.DisplayName, w.transform);

            Write($"  [ЛАГЕРЬ] за {CampMinutes:0} минут игры: переходов {_campMoves} "
                  + $"(ходили {_campMovers.Count} из {_campWhere.Count}), реплик {_campLines}");

            if (_campWalked.Count > 0)
            {
                var walked = new List<(string Who, float Metres)>();
                foreach (var pair in _campWalked) if (pair.Key != null) walked.Add((pair.Key.DisplayName, pair.Value));
                walked.Sort((x, y) => x.Metres.CompareTo(y.Metres));

                float total = 0f;
                foreach (var (_, m) in walked) total += m;
                Write($"  [ЛАГЕРЬ] прошли за {CampMinutes:0} минут: в среднем {total / walked.Count:F0} м; "
                      + string.Join(", ", walked.ConvertAll(x => $"{x.Who} {x.Metres:F0}")));
            }

            // Ни шага или ни слова за пять минут — лагерь не живёт, а ради
            // этого он и за выключателем (14-HANDOFF §102–103).
            if (_campMoves == 0 || _campLines == 0)
            {
                _failed++;
                Write("  [ЛАГЕРЬ НЕ ЖИВЁТ] " + (_campMoves == 0 ? "никто не сменил места. " : "")
                      + (_campLines == 0 ? "Никто не заговорил." : ""));
            }
            return true;
        }

        private static string CampClock()
        {
            float t = Mathf.Max(0f, Time.time - _campFrom);
            return $"{(int)(t / 60f)}:{(int)(t % 60f):00}";
        }

        /// <summary>
        /// Строки, что сейчас над головами. У <see cref="UI.SpeechBubbles"/>
        /// нет события — и ради прогона не нужно: список читается так же,
        /// как прогон читает совет.
        /// </summary>
        private static List<(string Who, string Line, float Until)> Bubbles()
        {
            var found = new List<(string, string, float)>();

            var instance = typeof(UI.SpeechBubbles)
                .GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null);
            if (instance == null) return found;

            if (!(instance.GetType().GetField("_live", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.GetValue(instance) is System.Collections.IList live)) return found;

            foreach (var bubble in live)
            {
                if (bubble == null) continue;
                var type = bubble.GetType();
                var who = type.GetField("Who")?.GetValue(bubble) as Warrior;
                var text = type.GetField("Line")?.GetValue(bubble) as Text;
                var words = type.GetField("Words")?.GetValue(bubble) as string;
                float until = type.GetField("Until")?.GetValue(bubble) is float u ? u : 0f;
                if (who == null || text == null || string.IsNullOrEmpty(words)) continue;
                found.Add((who.DisplayName, words, until));
            }
            return found;
        }

        // ── Приказ издали: прогноз против того, что вышло ──

        private const string Unheard = "не слышит";

        private static readonly List<string> _refusedNames = new();
        private static readonly Dictionary<string, string> _earshot = new();
        private static float _orderAt = -1f;
        private static string _farForecast = "";
        private static float _refusalAt = -1f;
        private static bool _refusalShot;

        /// <summary>
        /// Греховод отходит от костра, выделяет отряд, смотрит прогноз
        /// на «иди» — и отдаёт приказ тем же путём, что ПКМ по земле
        /// (<c>SelectionManager.OrderAt</c>): с голосом и его приглушённостью.
        /// Остальные приказы прогона звучат в полную силу — голосу там
        /// нечего проверять.
        /// </summary>
        private static void OrderFromAfar()
        {
            var hero = SinbinderPlayer.Instance;
            var fire = UnityEngine.Object.FindFirstObjectByType<CampOpening>();
            var manager = SelectionManager.Instance;
            if (hero == null || fire == null || manager == null)
            {
                Write("  [ПРИКАЗ ИЗДАЛИ] нет Греховода, костра или выделения — проверять нечем");
                return;
            }

            // Одиннадцать метров от костра: у огня приказ слышен тихо (голос
            // гаснет с половины зрения Греховода), дальние места не слышат.
            Warp(hero.gameObject, fire.transform.position + Vector3.right * 11f);

            var select = typeof(SelectionManager).GetMethod("SelectUnit", BindingFlags.NonPublic | BindingFlags.Instance);
            foreach (var w in Own())
            {
                var unit = w.GetComponent<SelectionComponent>();
                if (unit != null) select?.Invoke(manager, new object[] { unit });

                float muffle = Voice.MuffleFor(w);
                string heard = !Voice.Heard(muffle) ? Unheard : muffle > 0f ? "слышит тихо" : "слышит";
                _earshot[w.DisplayName] = heard;
                Write($"  [ГОЛОС] {w.DisplayName}: "
                      + $"{CampFocus.GroundDistance(SinbinderPlayer.Where, w.transform.position):0} м — {heard}");
            }

            _farForecast = UI.CommandPanel.Predict(CommandKind.Move) ?? "";
            Write("  [ПРОГНОЗ ИЗДАЛИ] " + _farForecast.Replace("\n", " | "));

            var hub = AOS.AOSEventHub.Instance;
            if (hub != null) { hub.OnRefusal -= Refused; hub.OnRefusal += Refused; }

            var toward = fire.transform.position - hero.transform.position;
            toward.y = 0f;
            if (!Ground(hero.transform.position + toward.normalized * 2f, out var ground))
            {
                Write("  [ПРИКАЗ ИЗДАЛИ] под точкой приказа нет земли");
                return;
            }

            typeof(SelectionManager).GetMethod("OrderAt", BindingFlags.NonPublic | BindingFlags.Instance)
                ?.Invoke(manager, new object[] { ground, false });
            _orderAt = Time.time;
            Write("  [ПРИКАЗ ИЗДАЛИ] «иди» — всему отряду, к Греховоду");
        }

        /// <summary>Земля под точкой — то, во что попал бы щелчок: не воин.</summary>
        private static bool Ground(Vector3 at, out RaycastHit ground)
        {
            ground = default;
            float best = float.MaxValue;
            foreach (var hit in Physics.RaycastAll(new Ray(at + Vector3.up * 30f, Vector3.down), 60f))
            {
                if (hit.collider == null || hit.collider.GetComponentInParent<Warrior>() != null) continue;
                if (hit.distance >= best) continue;
                best = hit.distance;
                ground = hit;
            }
            return best < float.MaxValue;
        }

        private static void Refused(Warrior w, AOS.Decision d, AOS.DecisionContext c)
        {
            if (w == null || _refusedNames.Contains(w.DisplayName)) return;
            _refusedNames.Add(w.DisplayName);

            string why;
            try { why = AOS.PhraseGenerator.Reason(w, c, d); }
            catch (Exception e) { why = "(причина не собралась: " + e.Message + ")"; }

            Write($"  [ОТКАЗ] {w.DisplayName}: {(string.IsNullOrEmpty(why) ? "(без причины)" : why)}"
                  + $" · решило: {d.Decisive}"
                  + (d.DecisiveAlso != AOS.Counterfactual.Factor.None ? " и " + d.DecisiveAlso : "")
                  + (string.IsNullOrEmpty(d.DecisiveVoice) ? "" : ", голос " + d.DecisiveVoice));

            if (_refusalAt < 0f) _refusalAt = Time.realtimeSinceStartup;
        }

        private static float _whisperSince = -1f;
        private static bool _whisperStarted;
        private static bool _whisperOutcomeShot;

        /// <summary>
        /// Шепнуть отказавшему или колеблющемуся (Whisper): кому можно — тому и шепчем, ждём ответа, снимаем кадр.
        /// Некому (отказов не было) — шаг пройден с пометкой: отказ — вероятность, а не долг.
        /// </summary>
        private static bool Whispered()
        {
            if (_whisperSince < 0f) { _whisperSince = Time.realtimeSinceStartup; _whisperStarted = false; Gameplay.Whisper.LastResult = null; }
            if (!_whisperStarted)
            {
                _whisperStarted = Gameplay.Whisper.TryAny();
                if (!_whisperStarted && Time.realtimeSinceStartup - _whisperSince > 8f)
                {
                    Write("  [ШЁПОТ] шептать некому — отказов и колебаний рядом не было");
                    _whisperSince = -1f;
                    return true;
                }
                if (!_whisperStarted) return false;
                Snap("шёпот — миг");
                _whisperOutcomeShot = false;
            }
            // Итог на полосе — цена и след в душе (аудит 03.11, п. 1): кадром, когда допечатан.
            if (!_whisperOutcomeShot && Gameplay.Whisper.ShowingOutcome
                && UI.Letterbox.Instance != null && UI.Letterbox.Instance.Typed)
            {
                _whisperOutcomeShot = true;
                Snap("шёпот — итог");
            }
            if (Gameplay.Whisper.LastResult == null) return false;
            Write("  [ШЁПОТ] " + Gameplay.Whisper.LastResult);
            _whisperSince = -1f;
            return true;
        }

        private static bool FarOrderDone()
        {
            if (_orderAt < 0f) return true;   // проверять было нечем — сказано выше

            // Кадр отказа — чуть позже самого отказа: подпись и наезд
            // встают не в тот же кадр.
            if (!_refusalShot && _refusalAt > 0f && Time.realtimeSinceStartup - _refusalAt > 0.8f)
            {
                _refusalShot = true;
                Snap("приказ издали — отказ");
            }

            if (Time.time - _orderAt < 8f) return false;

            var hub = AOS.AOSEventHub.Instance;
            if (hub != null) hub.OnRefusal -= Refused;

            // Прогноз — строками: «Скорее пойдут», «Вряд ли», «Не услышат».
            // Последнюю он пишет с 26 сентября; до того неуслышавших
            // числил среди идущих или сомневающихся.
            int doubtAt = _farForecast.IndexOf("Вряд ли", StringComparison.Ordinal);
            int deafAt = _farForecast.IndexOf("Не услышат", StringComparison.Ordinal);
            string doubtful = doubtAt < 0 ? ""
                : _farForecast.Substring(doubtAt, (deafAt > doubtAt ? deafAt : _farForecast.Length) - doubtAt);
            string deaf = deafAt >= 0 ? _farForecast.Substring(deafAt) : "";
            int agree = 0, differ = 0;

            foreach (var w in Own())
            {
                string name = w.DisplayName;
                if (_earshot.TryGetValue(name, out string heard) && heard == Unheard)
                {
                    bool told = deaf.Contains(name);
                    if (told) agree++; else differ++;
                    Write($"  [СВЕРКА] {name}: не слышал — приказа не было"
                          + (told ? ", прогноз так и сказал" : "   ← прогноз этого не сказал"));
                    continue;
                }

                bool doubted = doubtful.Contains(name);
                bool refused = _refusedNames.Contains(name);
                if (doubted == refused) agree++; else differ++;
                Write($"  [СВЕРКА] {name}: прогноз — {(doubted ? "вряд ли" : "пойдёт")}, "
                      + $"вышло — {(refused ? "отказал" : "послушался")}"
                      + (doubted == refused ? "" : "   ← разошлось"));
            }

            Write($"  [ПРИКАЗ ИЗДАЛИ] прогноз сошёлся у {agree}, разошёлся у {differ}; отказов {_refusedNames.Count}");

            // Назад, к лагерю: приказ снят, выделение тоже.
            foreach (var w in Own()) w.ClearCommand();
            var manager = SelectionManager.Instance;
            if (manager != null)
                foreach (var unit in new List<SelectionComponent>(manager.GetSelectedUnits())) manager.Drop(unit);

            return true;
        }

        // ── Сундук и «Мародёр» ──

        private static readonly List<(float At, string Line)> _ceremonies = new();
        private static float _chestOpenedAt = -1f;
        private static bool _ceremonyAtOpen;

        /// <summary>
        /// Экран сундука открылся: запомнить миг и шла ли церемония; взять
        /// одну вещь с местом на теле — «взять часть, остальное оставить».
        /// </summary>
        private static void ChestOpened()
        {
            _chestOpenedAt = Time.realtimeSinceStartup;
            _ceremonyAtOpen = CeremonyPlaying();
            Write("  [СУНДУК] экран открылся" + (_ceremonyAtOpen ? " — а церемония ещё идёт" : ""));

            var chest = Chest();
            var bag = Inventory.PlayerInventory.Instance;
            if (chest == null || bag == null) return;

            var left = TrophyChest.Remaining();

            // Монеты — как игрок: «идёт собирать, тут у него появляются деньги»
            // (сценарий 30 сентября). Без них долг Марге отдать нечем.
            foreach (var item in left)
            {
                if (item == null || item.Type != Inventory.ItemType.Gold) continue;
                bool took = chest.Take(item, bag, out string word);
                Write($"  [СКЛАД] из сундука: {item.Name} — {(took ? word : "не взял: " + word)}");
                break;
            }

            foreach (var item in left)
            {
                if (item == null || item.Slot == Inventory.GearSlot.None) continue;
                bool took = chest.Take(item, bag, out string word);
                Write($"  [СКЛАД] из сундука: {item.Name} — {(took ? word : "не взял: " + word)}; "
                      + $"в сундуке осталось {TrophyChest.Remaining().Count} из {left.Count}");
                return;
            }
            Write("  [СКЛАД] в сундуке нет вещи, которую можно надеть");
        }

        /// <summary>
        /// Долг должнику — лично, в разговоре (решение автора, 30 сентября):
        /// подойти, заговорить, пункт 2. В отчёт — сказал ли Карган о долге,
        /// сколько было и что стало.
        /// </summary>
        private static void PayDebtInCamp()
        {
            var w = CampOpening.Debtor();
            Write($"  [ДОЛГ] Карган сказал о долге: {(CampOpening.DebtWarned ? "да" : "НЕТ")}");
            if (w == null) { Write("  [ДОЛГ] должника в лагере нет — отдавать некому"); return; }

            var purse = Inventory.PlayerInventory.Instance;
            int before = w.UnpaidMissions;
            HeroTo(w.transform, 1.5f);
            UI.GearPanel.TalkTo(w);
            UI.GearPanel.Say(2);
            Write($"  [ДОЛГ] {w.DisplayName}: невыплат было {before}, стало {w.UnpaidMissions}; "
                  + $"в кошеле {(purse != null ? purse.Gold : 0)}");
        }

        private static bool CeremonyPlaying()
        {
            var ceremony = UnityEngine.Object.FindFirstObjectByType<AOS.TitleCeremonyBehaviour>();
            return ceremony != null && Field<bool>(ceremony, "_playing");
        }

        /// <summary>
        /// Приговор стыку: церемония прозвучала до экрана сундука, и ни одна
        /// не началась после — иначе она легла бы поверх открытого экрана.
        /// Ждём, пока церемоний в очереди нет и прошло восемь секунд.
        /// </summary>
        private static bool CeremonyVerdict()
        {
            if (_chestOpenedAt < 0f)
            {
                Write("  [СУНДУК] экран сундука не открывался — сверять не с чем");
                return true;
            }
            if (CeremonyPlaying() || Time.realtimeSinceStartup - _chestOpenedAt < 8f) return false;

            int near = 0, after = 0;
            foreach (var (at, line) in _ceremonies)
            {
                float gap = at - _chestOpenedAt;
                if (gap > 0f) after++;
                else if (gap > -30f) near++;
                Write($"  [ЦЕРЕМОНИЯ] {(gap > 0f ? "через" : "за")} {Mathf.Abs(gap):0} с "
                      + $"{(gap > 0f ? "ПОСЛЕ экрана сундука" : "до экрана")}: {line}");
            }

            if (_ceremonyAtOpen || after > 0)
            {
                _failed++;
                Write("  [СУНДУК ПОВЕРХ ЦЕРЕМОНИИ] экран сундука открылся, пока церемония шла или ждала камеры");
            }
            else if (near == 0)
                Write("  [СУНДУК] церемонии у сундука не было — «Мародёр» не вручён, стык не проверен");
            else
                Write("  [СУНДУК] экран — после церемонии, как задумано");
            return true;
        }

        // ── Смерть и «С начала доли» ──

        private static Dictionary<string, string> _gearBefore;
        private static SinbinderPlayer _fallenHero;

        /// <summary>
        /// Сперва падает один из отряда, потом Греховод — от ближайшего
        /// охотника, тем же уроном, что в бою (<see cref="Damageable.TakeDamage"/>);
        /// конец игры Греховод замечает сам. Так и бывает в разгроме: свои
        /// гибнут раньше. Отметка начала доли помнит павшего живым, и
        /// «С начала доли» обязана его вернуть (SaveSystem.RestartPart:
        /// «иначе мёртвые остались бы мёртвыми»). Состав, вещи, мешок,
        /// сундук и ушедшие запоминаются до обеих смертей.
        /// </summary>
        /// <summary>Хоря в набеге нет (ушёл с вылазкой) — шаги знамени пропускаются.</summary>
        private static bool _bearerAway;

        private static void KillBearer()
        {
            _bearerAway = true;
            foreach (var w in Own())
            {
                if (w.DisplayName != RatBanner.Bearer) continue;
                _bearerAway = false;
                Write($"  [ЗНАМЯ] кладём знаменосца: {w.DisplayName} у ({w.transform.position.x:0.0}; {w.transform.position.z:0.0})");
                Strike(w.gameObject);
                return;
            }
            Write("  [ЗНАМЯ] Хоря в набеге нет — знамя ушло с ним, пал-поднял не проверить");
        }

        /// <summary>Знамя воткнуто: низ древка — у земли, кадр с той стороны, откуда смотрит камера.</summary>
        private static bool PlantedShot()
        {
            if (_bearerAway) return true;
            var flag = RatBanner.Planted;
            if (flag == null) return false;

            var look = flag.GetComponentInChildren<Renderer>();
            if (look == null) return true;
            // От земли под знаменем, а не от нуля: Хорь падает и на холме у шатра.
            float ground = RatBanner.PlantedAt.y;
            Write($"  [ЗНАМЯ] воткнуто: древко {look.bounds.min.y - ground:0.00} … {look.bounds.max.y - ground:0.00} м от земли");

            // Портрет целится в опору + метр, а опора сетки знамени — у ног
            // прежнего носящего, в стороне. Ставим метку у самого древка.
            var mark = new GameObject("знамя — метка кадра");
            mark.transform.position = look.bounds.center - Vector3.up * 0.4f;
            Sinbinder.Utilets.Snapshot.Portrait("Docs/Образцы/облик в игре", "знамя — воткнуто", mark.transform, Vector3.zero);
            UnityEngine.Object.Destroy(mark);
            return true;
        }

        /// <summary>
        /// Портрет Греховода — знамя на нём. Со стороны игрока, а не строго со
        /// спины: со спины камера упиралась в палатку и вставала вплотную к плащу.
        /// </summary>
        private static bool HeroShot(string name)
        {
            var hero = SinbinderPlayer.Instance;
            if (hero == null) return false;
            Sinbinder.Utilets.Snapshot.Portrait("Docs/Образцы/облик в игре", name, hero.transform, Vector3.zero);
            return true;
        }

        private static void KillHero()
        {
            _gearBefore = GearNow();
            foreach (var pair in _gearBefore)
                Write($"  [ДОЛЯ] до смерти — {pair.Key}: {(string.IsNullOrEmpty(pair.Value) ? "пусто" : pair.Value)}");

            var hero = SinbinderPlayer.Instance;
            if (hero == null) return;
            _fallenHero = hero;

            var own = Own();
            if (own.Count > 0)
            {
                Write($"  [ДОЛЯ] перед Греховодом пал {own[0].DisplayName}");
                Strike(own[0].gameObject);
            }

            Strike(hero.gameObject);
        }

        /// <summary>Смертельный удар от ближайшего живого охотника.</summary>
        private static void Strike(GameObject victim)
        {
            GameObject killer = null;
            float best = float.MaxValue;
            var enemies = CombatManager.Instance != null ? CombatManager.Instance.GetAliveEnemies() : null;
            if (enemies != null)
                foreach (var e in enemies)
                {
                    if (e == null || e.IsDead) continue;
                    float d = (e.transform.position - victim.transform.position).sqrMagnitude;
                    if (d < best) { best = d; killer = e.gameObject; }
                }

            var body = victim.GetComponent<Damageable>();
            if (body != null) body.TakeDamage(body.MaxHP * 100f + 1000f, killer);
        }

        /// <summary>Кнопка «С начала доли» — её же обработчиком.</summary>
        private static void AgainPart()
        {
            Write("  [ДОЛЯ] экран конца: " + (Core.SaveSystem.CanRestartPart
                ? "кнопка «С начала доли» есть"
                : "КНОПКИ «С начала доли» НЕТ — будет полный перезапуск"));
            typeof(UI.GameOverUI).GetMethod("AgainPart", BindingFlags.NonPublic | BindingFlags.Static)
                ?.Invoke(null, null);
        }

        /// <summary>
        /// Разгром заново: новый Греховод жив, экрана конца нет, охотники
        /// на поле. И вещи те же, что были до смерти.
        /// </summary>
        private static bool PartRestarted()
        {
            var hero = SinbinderPlayer.Instance;
            if (UI.GameOverUI.Shown || hero == null || hero == _fallenHero || hero.IsDead) return false;
            if (!RaidEvent.Running || Enemies() == 0) return false;
            if (_gearBefore == null) return true;

            var now = GearNow();
            int differ = 0;

            // Души старого поля в перезапущенный разгром не переезжают
            // (14-HANDOFF §109): после кнопки гаснущих нет, пока никто не пал.
            // Раньше собиралась и душа самого Греховода.
            int stale = SoulManager.Instance != null ? SoulManager.Instance.FadingCount : 0;
            if (stale > 0)
            {
                differ++;
                Write($"  [ДОЛЯ РАЗОШЛАСЬ] гаснущих душ с прежнего поля: {stale}");
            }
            foreach (var pair in _gearBefore)
            {
                now.TryGetValue(pair.Key, out string after);
                if (after == pair.Value) continue;
                differ++;
                Write($"  [ДОЛЯ РАЗОШЛАСЬ] {pair.Key}: было «{pair.Value}», стало «{after ?? "(его нет)"}»");
            }
            foreach (var pair in now)
                if (!_gearBefore.ContainsKey(pair.Key))
                    Write($"  [ДОЛЯ] снова в строю: {pair.Key} — {pair.Value}");

            if (differ > 0) _failed++;
            else Write("  [ДОЛЯ] разгром заново; вещи отряда, мешок и сундук — те же, что до смерти");
            return true;
        }

        /// <summary>Что на ком, что в мешке и в сундуке — словами, для сравнения.</summary>
        private static Dictionary<string, string> GearNow()
        {
            var gear = new Dictionary<string, string>();
            foreach (var w in Own()) gear[w.DisplayName] = SquadGear.Summary(w);

            var bag = new List<string>();
            var inventory = Inventory.PlayerInventory.Instance;
            if (inventory != null)
                foreach (var item in inventory.GetAllItems())
                    if (item != null) bag.Add(item.Name);
            bag.Sort(StringComparer.Ordinal);
            gear["(мешок)"] = string.Join(", ", bag);

            var chest = new List<string>();
            foreach (var item in TrophyChest.Remaining())
                if (item != null) chest.Add(item.Name);
            chest.Sort(StringComparer.Ordinal);
            gear["(сундук)"] = string.Join(", ", chest);

            // Ушедших на вылазку нет ни в одной сцене — их правда живёт
            // только в составе, и возвращаться им в эпилоге.
            var away = new List<string>();
            foreach (var m in SquadRoster.Away) away.Add(m.Name);
            away.Sort(StringComparer.Ordinal);
            gear["(ушли с вылазкой)"] = string.Join(", ", away);
            gear["(старший)"] = SquadRoster.CommanderName;

            // Кем каждый был: ремесло, братство, слава — то, что живёт
            // только в составе и в записи и глазом на поле не проверяется.
            var who = new List<string>();
            foreach (var m in SquadRoster.Members)
                who.Add(m.Name + ": " + m.Shell + ", " + m.Trade
                        + (m.Brother ? ", брат" : "") + (m.Legend ? ", слава" : ""));
            who.Sort(StringComparer.Ordinal);
            gear["(кто есть кто)"] = string.Join("; ", who);

            return gear;
        }

        /// <summary>Сбросить память проверок этапа 2 — в начале прогона.</summary>
        private static void ResetHandChecks()
        {
            _campWhere.Clear();
            _campMovers.Clear();
            _heardLines.Clear();
            _campMoves = _campLines = _campShots = 0;
            _refusedNames.Clear();
            _earshot.Clear();
            _orderAt = -1f;
            _farForecast = "";
            _refusalAt = -1f;
            _refusalShot = false;
            _ceremonies.Clear();
            _chestOpenedAt = -1f;
            _ceremonyAtOpen = false;
            _gearBefore = null;
            _fallenHero = null;
        }

        // ─────────────────────────────── вопросы ───────────────────────────────

        private static bool Scene(string name)
            => UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == name;

        private static bool Paused()
            => Core.GamePauseController.Instance != null && Core.GamePauseController.Instance.IsPaused;

        private static CrystalBall Ball() => UnityEngine.Object.FindFirstObjectByType<CrystalBall>();

        private static TrophyChest Chest() => UnityEngine.Object.FindFirstObjectByType<TrophyChest>();

        /// <summary>
        /// Попадает ли луч из камеры, пущенный в экранную точку воина,
        /// в его коллайдер. Ровно это делают щелчок, правый клик и подсказка
        /// при наведении. Все лучи, а не первый: заслонить воина палаткой —
        /// не поломка, а вот пройти сквозь него — поломка.
        /// </summary>
        private static bool RayFinds(Func<Warrior, bool> which)
        {
            var cam = Camera.main;
            if (cam == null) return false;

            foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.None))
            {
                if (w == null || w.IsDead || !which(w)) continue;

                var p = cam.WorldToScreenPoint(w.transform.position + Vector3.up * 0.9f);
                if (p.z <= 0f || p.x < 0f || p.y < 0f || p.x > Screen.width || p.y > Screen.height)
                    continue;

                foreach (var hit in Physics.RaycastAll(cam.ScreenPointToRay(p), 200f))
                    if (hit.collider != null && hit.collider.GetComponentInParent<Warrior>() == w)
                        return true;
            }

            return false;
        }

        private static SelectionComponent _clicked;

        /// <summary>
        /// Выделить своего тем же методом, что зовёт щелчок
        /// (<c>SelectionManager.SelectUnit</c>): нажатие в прогоне не подделать,
        /// а путь после него — можно.
        /// </summary>
        private static void SelectOneOwn()
        {
            _clicked = null;

            foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.None))
            {
                if (w == null || w.IsDead || w.Team != Team.Player || w is SinbinderPlayer) continue;
                _clicked = w.GetComponent<SelectionComponent>();
                if (_clicked != null) break;
            }

            var manager = SelectionManager.Instance;
            if (manager == null || _clicked == null) return;

            typeof(SelectionManager)
                .GetMethod("SelectUnit", BindingFlags.NonPublic | BindingFlags.Instance)
                ?.Invoke(manager, new object[] { _clicked });
        }

        /// <summary>
        /// Подойти к своему, заговорить, отдать первую вещь мешка. Воин может
        /// не взять — это ответ души, а не провал; в отчёт идёт, что сказал.
        /// </summary>
        private static void TalkAndHand()
        {
            Warrior w = null;
            foreach (var x in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.InstanceID))
                if (x != null && !x.IsDead && x.Team == Team.Player && !(x is SinbinderPlayer)) { w = x; break; }
            if (w == null) return;

            HeroTo(w.transform, 1.5f);
            UI.GearPanel.TalkTo(w);
            UI.GearPanel.Say(3);   // меню разговора → снаряжение

            var bag = Inventory.PlayerInventory.Instance;
            if (bag == null) return;
            foreach (var item in new List<Inventory.InventoryItem>(bag.GetAllItems()))
            {
                if (item == null || item.Slot == Inventory.GearSlot.None) continue;
                bool took = SquadGear.Hand(w, item, bag, out string word);
                Write($"  [ОБМЕН] {w.DisplayName} — {item.Name}: {(took ? "взял" : "не взял")} ({word})");
                break;
            }
            UI.GearPanel.Refresh();
        }

        private static float _gearSince = -1f;

        /// <summary>
        /// Экран вещей открыт и простоял треть секунды. Кадр, снятый в тот же
        /// тик, что экран открылся, ловил под ним непогашенную строку
        /// «F — сундук Марги»: экран гасит её в своём Update, кадром позже.
        /// </summary>
        private static bool GearSettled()
        {
            if (!UI.GearPanel.Open) { _gearSince = -1f; return false; }
            if (_gearSince < 0f) _gearSince = Time.realtimeSinceStartup;
            if (Time.realtimeSinceStartup - _gearSince < 0.3f) return false;

            _gearSince = -1f;
            return true;
        }

        private static bool _forecastOk;
        private static int _forecastFrame = -1;

        /// <summary>
        /// Прогноз «кто пойдёт» на атаку для всего отряда. Без выключателя
        /// «причина» прогноза нет, и шаг проходит сразу. Прогноз обязан
        /// быть непустым и без цифр.
        /// </summary>
        private static void ForecastSquad()
        {
            _forecastOk = false;
            _forecastFrame = -1;
            if (!AOS.Counterfactual.Enabled) { _forecastOk = true; return; }

            var manager = SelectionManager.Instance;
            if (manager == null) return;
            var select = typeof(SelectionManager).GetMethod("SelectUnit", BindingFlags.NonPublic | BindingFlags.Instance);
            foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.InstanceID))
            {
                if (w == null || w.IsDead || w.Team != Team.Player || w is SinbinderPlayer) continue;
                var unit = w.GetComponent<SelectionComponent>();
                if (unit != null) select?.Invoke(manager, new object[] { unit });
            }

            string text = UI.CommandPanel.Predict(CommandKind.Attack);
            Write("  [ПРОГНОЗ] " + text.Replace("\n", " | "));
            _forecastOk = !string.IsNullOrEmpty(text) && !System.Text.RegularExpressions.Regex.IsMatch(text, "[0-9]");

            // Навести «мышь» на кнопку обороны: подсказка с прогнозом встаёт
            // на панели только при наведении, а мыши у прогона нет. Выделение
            // и наведение снимает ForecastShown, сняв кадр.
            Hover(DefendButton);
            _forecastFrame = Time.frameCount;
            _forecastAt = Time.realtimeSinceStartup;
        }

        private static float _forecastAt;

        private static Warrior _scalesWho;
        private static float _scalesSince = -1f, _scalesShownAt = -1f;

        /// <summary>Ближнему к Греховоду своему — короткий приказ: весам нужно решение по приказу.</summary>
        private static void CampScales()
        {
            _scalesWho = null;
            _scalesShownAt = -1f;
            _scalesSince = Time.realtimeSinceStartup;
            Vector3 hero = SinbinderPlayer.Exists ? SinbinderPlayer.Where : Vector3.zero;
            float best = float.MaxValue;
            foreach (var w in Own())
            {
                float d = (w.transform.position - hero).sqrMagnitude;
                if (d < best) { best = d; _scalesWho = w; }
            }
            if (_scalesWho == null) return;
            var wrapper = _scalesWho.GetComponent<AOS.AOSWarriorWrapper>();
            // Шагов на пять: на полутора метрах воин доходил раньше, чем решал (прогон 06.11),
            // и решение по приказу не успевало случиться. И решить — сразу, а не в свой черёд.
            if (wrapper == null || wrapper.LastContext == null || !wrapper.LastContext.HasCommand)
                _scalesWho.IssueCommand(CommandKind.Move, _scalesWho.transform.position + new Vector3(3.5f, 0f, 3.5f));
            if (wrapper != null && _scalesWho.HasCommand) wrapper.Decide();
        }

        private static bool CampScalesShown()
        {
            float now = Time.realtimeSinceStartup;
            var wrapper = _scalesWho != null ? _scalesWho.GetComponent<AOS.AOSWarriorWrapper>() : null;
            if (wrapper == null || wrapper.LastContext == null || !wrapper.LastContext.HasCommand)
            {
                if (wrapper != null && _scalesWho.HasCommand) wrapper.Decide();
                if (now - _scalesSince < 6f) return false;
                Write("  [ВЕСЫ] решения по приказу так и не было — кадра нет");
                return true;
            }
            if (_scalesShownAt < 0f)
            {
                UI.ScalesOverhead.Show(_scalesWho, wrapper.LastDecisionDetail, wrapper.LastContext, force: true);
                UI.WarriorTooltipUI.Pinned = _scalesWho;
                _scalesShownAt = now;
                return false;
            }
            if (now - _scalesShownAt < 1.0f) return false;
            Snap("опись — весы над головой и подсказка");
            string line = SoulCourt.ScalesLine(_scalesWho, wrapper.LastDecisionDetail, wrapper.LastContext) ?? "(строки весов нет)";
            Write($"  [ВЕСЫ] {_scalesWho.DisplayName}: подсказка {(UI.WarriorTooltipUI.Hovered == _scalesWho ? "видна" : "НЕ видна")}; "
                  + System.Text.RegularExpressions.Regex.Replace(line, "<[^>]+>", ""));
            UI.WarriorTooltipUI.Pinned = null;
            return true;
        }

        /// <summary>
        /// Номер кнопки «Оборона» на панели приказов — вторая из двух (с 1 октября
        /// кнопками только «Строй» и «Оборона», 42-INTERFACE §3; «Атака» — мышью).
        /// </summary>
        private const int DefendButton = 1;

        /// <summary>
        /// Подсказка встала — снять кадр, убрать наведение и выделение.
        /// До 26 сентября прогноз проверялся строкой отчёта, а на экране
        /// его не видел никто: в показе лежал кадр «прогноз приказа»
        /// без прогноза.
        /// </summary>
        private static bool ForecastShown()
        {
            if (_forecastFrame < 0) return _forecastOk;

            // Панель приказов пишет подсказку в своём Update, а панель
            // выделенного перечитывает выделение раз в четверть секунды:
            // снятый через два кадра, кадр показывал четверых в кругах
            // и «Никто не выделен» под ними.
            if (Time.frameCount < _forecastFrame + 2
                || Time.realtimeSinceStartup < _forecastAt + 0.35f) return false;

            Snap("прогноз — подсказка на кнопке «Оборона»");
            Hover(-1);
            _forecastFrame = -1;

            var manager = SelectionManager.Instance;
            if (manager != null)
                foreach (var unit in new List<SelectionComponent>(manager.GetSelectedUnits())) manager.Drop(unit);

            return _forecastOk;
        }

        /// <summary>
        /// Навести на кнопку панели приказов по номеру; −1 — убрать. Наведение
        /// панель узнаёт от EventTrigger, а событий мыши у прогона нет.
        /// </summary>
        private static void Hover(int index)
        {
            var type = typeof(UI.CommandPanel);
            var panel = type.GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
            if (panel == null) return;

            var slots = type.GetField("_slots", BindingFlags.NonPublic | BindingFlags.Instance)
                            ?.GetValue(panel) as System.Collections.IList;
            object slot = slots != null && index >= 0 && index < slots.Count ? slots[index] : null;

            type.GetField("_hover", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(panel, slot);
        }

        /// <summary>Выделен ли он и горит ли у ног круг. Проверив — снять выделение.</summary>
        private static bool SelectedWithRing()
        {
            var manager = SelectionManager.Instance;
            if (_clicked == null || manager == null) return false;

            bool selected = manager.GetSelectedUnits().Contains(_clicked);
            var ring = _clicked.transform.Find("Круг выбора");
            bool shown = ring != null && ring.gameObject.activeSelf
                      && ring.GetComponent<LineRenderer>() != null;

            if (selected && shown)
            {
                manager.Drop(_clicked);
                BoxTakesHero(manager);
            }
            return selected && shown;
        }

        /// <summary>
        /// Рамка на весь экран берёт и отряд, и Греховода — автор,
        /// 26 сентября: «При выделении войск рамкой Греховод не выделяется».
        /// Проверив — снять выделение: дальше прогон ждёт пустого.
        /// </summary>
        private static void BoxTakesHero(SelectionManager manager)
        {
            manager.SelectInRect(Vector2.zero, new Vector2(Screen.width, Screen.height));

            bool hero = false;
            int squad = 0;
            foreach (var unit in manager.GetSelectedUnits())
            {
                var w = unit != null ? unit.GetComponentInParent<Warrior>() : null;
                if (w is SinbinderPlayer) hero = true;
                else if (w != null) squad++;
            }

            if (hero && squad > 0)
                Write($"  [РАМКА] рамка на весь экран: Греховод и отряд ({squad})");
            else
            {
                Write($"  [РАМКА] рамка на весь экран взяла {(hero ? "одного Греховода" : "отряд без Греховода")} ({squad})");
                var cam = Camera.main;
                if (!hero && cam != null && SinbinderPlayer.Exists)
                {
                    var s = cam.WorldToScreenPoint(SinbinderPlayer.Where);
                    Write($"    Греховод на экране ({s.x:0}; {s.y:0}; глубина {s.z:0.0}) при {Screen.width}×{Screen.height}; "
                        + $"камера {cam.transform.position} наклон {cam.transform.eulerAngles.x:0}°");
                }
                _failed++;
            }

            foreach (var unit in new List<SelectionComponent>(manager.GetSelectedUnits())) manager.Drop(unit);
        }

        /// <summary>
        /// Алтарь зала склепа — туда входит Греховод перед эпилогом.
        /// Нет алтаря — зал целиком: тем же порядком ищет PrologueDirector.
        /// </summary>
        private static Transform Altar()
        {
            var altar = GameObject.Find("Altar");
            if (altar == null) altar = GameObject.Find("Зал");
            return altar != null ? altar.transform : null;
        }

        private static UI.CommanderCouncilUI Council()
            => UnityEngine.Object.FindFirstObjectByType<UI.CommanderCouncilUI>();

        private static bool Summoned()
        {
            var council = Council();
            return council != null && Field<bool>(council, "_summoned");
        }

        private static bool CouncilPanelOpen()
        {
            var council = Council();
            var panel = council != null ? Field<GameObject>(council, "_panel") : null;
            return panel != null && panel.activeSelf;
        }

        private static int Enemies()
            => CombatManager.Instance != null ? CombatManager.Instance.GetAliveEnemyCount() : 0;

        /// <summary>
        /// Повернуть голову Греховода к точке и дать камере два кадра на поворот.
        /// Прогон переносит героя, но не поворачивает: «у горящего шара» снимался
        /// в стену палатки, «охотники вышли» — без единого охотника (05.11).
        /// </summary>
        private static bool Faced(Vector3? at)
        {
            if (at == null) return true;
            if (_facedAt < 0)
            {
                var cam = UnityEngine.Object.FindFirstObjectByType<RTS_Camera>();
                if (cam == null) return true;
                cam.Face(at.Value);
                // И наклон — к самой точке: крыса в 2 м от ног при взгляде
                // прямо уходит под нижний край кадра.
                var d = at.Value - cam.transform.position;
                float flat = new Vector2(d.x, d.z).magnitude;
                if (flat > 0.1f) cam.Pitch = Mathf.Clamp(Mathf.Atan2(-d.y, flat) * Mathf.Rad2Deg, -10f, 45f);
                // На паузе (глашатай в начале набега) камера свой Update пропускает,
                // и поворот доходил до кадра только после неё (w0511c) — ставим сразу.
                if (cam.FirstPersonNow && flat > 0.1f)
                    cam.transform.rotation = Quaternion.Euler(cam.Pitch,
                        Quaternion.LookRotation(new Vector3(d.x, 0f, d.z)).eulerAngles.y, 0f);
                _facedAt = Time.frameCount;
                return false;
            }
            if (Time.frameCount < _facedAt + 2) return false;
            _facedAt = -1;
            return true;
        }

        private static int _facedAt = -1;

        private static Vector3? _ratsLookBack;

        private static bool RatsShown()
        {
            // После крана над лагерем: в нём камера — не глаза Греховода (w0511c).
            if (OpeningReveal.Busy || Sinbinder.UI.PrologueTitleUI.Showing || Paused()) return false;
            var rats = UnityEngine.Object.FindObjectsByType<RatFamilyActor>(FindObjectsSortMode.None);
            RatFamilyActor mother = null;
            foreach (var r in rats) if (r.IsMother) mother = r;
            if (rats.Length < 6 || mother == null || SinbinderPlayer.Instance == null) return false;

            if (_ratsLookBack == null)
                _ratsLookBack = SinbinderPlayer.Where + SinbinderPlayer.Instance.transform.forward * 5f;
            if (!Faced(mother.transform.position)) return false;

            int moving = 0;
            foreach (var r in rats) if (r.Moving) moving++;
            Write($"  [КРЫСЫ] семья: {rats.Length}, идут {moving}; мать в "
                + $"{Vector3.Distance(mother.transform.position, SinbinderPlayer.Where):0.0} м от Греховода");

            // Сверху крыса в ладонь — точка (кадр w0511d): ещё кадр вблизи,
            // с метра, чуть сверху, со стороны Греховода.
            try
            {
                var toHero = SinbinderPlayer.Where - mother.transform.position;
                toHero.y = 0f;
                if (toHero.sqrMagnitude < 0.01f) toHero = Vector3.back;
                var side = Quaternion.Euler(0f, 30f, 0f) * toHero.normalized;
                Sinbinder.Utilets.Snapshot.Look("Docs/Образцы/прохождение", "крысы — вблизи",
                    mother.Focus + side * 1.1f + Vector3.up * 0.45f, mother.Focus);
            }
            catch (Exception e) { Write("  [СНИМОК НЕ ВЫШЕЛ] крысы вблизи: " + e.Message); }

            // Кадр шага снимается сразу, камера повернётся обратно только в своём
            // LateUpdate. Вернуть взгляд: следующие шаги (луч мыши) снимают туда,
            // куда он смотрел.
            var cam = UnityEngine.Object.FindFirstObjectByType<RTS_Camera>();
            if (cam != null) { cam.Face(_ratsLookBack.Value); cam.Pitch = 0f; }
            _ratsLookBack = null;
            return true;
        }

        private static float _challengeAt = -1f;
        private static float _challengeWait = -1f;
        private static int _challengeShots;

        /// <summary>
        /// Миг арьергарда на Каргане и два кадра: удары в щит (общий план со
        /// светом) и крупный план после 1,65 с жеста. Карган пал — нечего
        /// показывать, шаг проходит с пометкой.
        /// </summary>
        private static bool ChallengeShown()
        {
            var moment = UnityEngine.Object.FindFirstObjectByType<RearguardMoment>();
            if (_challengeAt < 0f)
            {
                if (moment == null)
                {
                    var talk = Dialogue.DialogueCameraController.Instance;
                    if (talk == null || talk.InDialogue || Herald.Busy || Core.GamePauseController.Stopped)
                    {
                        if (_challengeWait < 0f) _challengeWait = Time.realtimeSinceStartup;
                        if (Time.realtimeSinceStartup - _challengeWait < 30f) return false;
                        Write("  [ВЫЗОВ] кадр занят 30 с (разговор, глашатай или пауза) — миг не показан");
                        _challengeWait = -1f;
                        return true;
                    }
                    _challengeWait = -1f;
                    Warrior kargan = null;
                    foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.None))
                        if (w.DisplayName.StartsWith("Карган") && !w.IsDead) { kargan = w; break; }
                    if (kargan == null) { Write("  [ВЫЗОВ] Карган пал — миг показать не на ком"); return true; }
                    RearguardMoment.Play(kargan, Core.Loc.F("{0}: «Я не бегу от них, владыка. Уходите — я выиграю вам время».",
                        Core.Loc.Name(kargan.DisplayName)));
                    if (UnityEngine.Object.FindFirstObjectByType<RearguardMoment>() == null)
                    { Write("  [ВЫЗОВ] миг не начался — строка ушла глашатаю"); return true; }
                }
                _challengeAt = Time.realtimeSinceStartup;
                _challengeShots = 0;
                return false;
            }

            ChallengeFrames();
            float t = Time.realtimeSinceStartup - _challengeAt;
            if (_challengeShots < 2 || (moment != null && t < 6f)) return false;
            Write($"  [ВЫЗОВ] миг шёл {t:0.0} с; время после него {Time.timeScale:0.##}");
            _challengeAt = -1f;
            return true;
        }

        /// <summary>
        /// Два кадра вызова — по часам самого мига (RearguardMoment.Clock), а не по секундам
        /// прогона. Зовётся и из шага, и из ветки «камера в кадре»: пока миг держит камеру,
        /// шаги стоят, и до 07.11 оба кадра выходили после мига, общим планом сверху (w0611).
        /// Удары в щит — после третьего (1,02 с), крупный план — когда камера доехала
        /// (наезд с 1,65 с, переезд 0,2 с).
        /// </summary>
        private static void ChallengeFrames()
        {
            if (_challengeAt < 0f || _challengeShots >= 2) return;
            float t = Time.realtimeSinceStartup - _challengeAt;
            float clock = RearguardMoment.Clock;
            bool going = UnityEngine.Object.FindFirstObjectByType<RearguardMoment>() != null;
            if (_challengeShots == 0 && (clock >= 1.1f || (!going && t > 1f)))
            { ChallengeState(t); Snap("вызов — удары в щит"); _challengeShots++; return; }
            if (_challengeShots == 1 && (clock >= 2.4f || !going))
            { ChallengeState(t); Snap("вызов — крупный план"); _challengeShots++; }
        }

        /// <summary>Что было в кадре, когда снимали вызов: оба кадра w0611 вышли общим планом сверху.</summary>
        private static void ChallengeState(float t)
        {
            var talk = Dialogue.DialogueCameraController.Instance;
            var box = UI.Letterbox.Instance;
            var cam = Camera.main;
            float clock = RearguardMoment.Clock;
            Write($"  [ВЫЗОВ] кадр на {t:0.0} с: " + (clock >= 0f ? $"вызов идёт {clock:0.0} с" : "МИГ КОНЧИЛСЯ")
                + $", строка {(box != null && box.Shown && box.Typed ? "допечатана" : "печатается")}, в кадре {(talk != null && talk.InDialogue)}, "
                + $"камера {(cam != null ? cam.transform.position.ToString("F1") : "нет")}");
        }

        /// <summary>Ближайший живой охотник — куда смотреть, когда набег начался.</summary>
        private static Vector3? NearestEnemy()
        {
            var hero = SinbinderPlayer.Instance;
            if (hero == null || CombatManager.Instance == null) return null;
            Vector3? best = null;
            float bestSq = float.MaxValue;
            foreach (var w in CombatManager.Instance.GetAllWarriors())
            {
                if (w == null || w.Team != Team.Enemy || w.IsDead) continue;
                float sq = (w.transform.position - hero.transform.position).sqrMagnitude;
                if (sq < bestSq) { bestSq = sq; best = w.transform.position; }
            }
            return best;
        }

        private static bool SalaryOpen()
        {
            var salary = UnityEngine.Object.FindFirstObjectByType<UI.SalaryPanelUI>();
            var panel = salary != null ? Field<GameObject>(salary, "_panel") : null;
            return panel != null && panel.activeSelf;
        }

        private static void PaySalary()
        {
            var salary = UnityEngine.Object.FindFirstObjectByType<UI.SalaryPanelUI>();
            if (salary != null) Field<Button>(salary, "_payButton")?.onClick.Invoke();
        }

        /// <summary>
        /// Заплатить за вылазку тому, кому должны, — лично, пунктом 2 разговора.
        /// Первый по порядку сцены из тех, кто ждёт: прогону важно, что плата
        /// идёт из рук в руки, а не кому именно.
        /// </summary>
        private static void PayInCrypt()
        {
            Warrior due = null;
            int waiting = 0;
            var squad = CombatManager.Instance?.GetAllWarriors();
            if (squad != null)
                foreach (var w in squad)
                    if (UI.SalaryPanelUI.Owes(w)) { waiting++; if (due == null) due = w; }

            var purse = Inventory.PlayerInventory.Instance;
            if (due == null) { Write($"  [ПЛАТА] платить некому; плата идёт: {(UI.SalaryPanelUI.Payday ? "да" : "нет")}"); return; }

            int before = purse != null ? purse.Gold : 0;
            HeroTo(due.transform, 1.5f);
            UI.GearPanel.TalkTo(due);
            UI.GearPanel.Say(2);
            int after = purse != null ? purse.Gold : 0;
            Write($"  [ПЛАТА] {due.DisplayName}: {(UI.SalaryPanelUI.Owes(due) ? "НЕ заплачено" : "заплачено лично")}; "
                  + $"ждали платы {waiting}; в кошеле было {before}, стало {after}");
        }

        /// <summary>
        /// Эпилог на экране — и из него есть куда уйти. Без кнопок игрок
        /// после «Демо окончено» стоял перед текстом: меню паузы, пока игра
        /// стоит, не открывается (до 26 сентября так и было).
        /// </summary>
        private static bool DemoEndShown()
        {
            if (!DemoEndOpen()) return false;

            var end = UnityEngine.Object.FindFirstObjectByType<UI.DemoEndUI>();
            var again = Field<Button>(end, "_again");
            var quit = Field<Button>(end, "_quit");
            if (again == null || quit == null)
            {
                if (!_endButtonsTold) Write("  [КОНЕЦ] у эпилога нет кнопок — сцены собраны до 26 сентября?");
                _endButtonsTold = true;
                return false;
            }

            Write("  [КОНЕЦ] кнопки эпилога: «Начать сначала», «Выйти из игры»");
            return true;
        }

        private static bool _endButtonsTold;

        /// <summary>Эпилог на экране — без проверки кнопок и без записи в отчёт.</summary>
        private static bool DemoEndOpen()
        {
            var end = UnityEngine.Object.FindFirstObjectByType<UI.DemoEndUI>();
            var panel = end != null ? Field<GameObject>(end, "_panel") : null;
            return panel != null && panel.activeSelf;
        }

        private static T Field<T>(object owner, string name)
        {
            var f = owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            return f != null && f.GetValue(owner) is T value ? value : default;
        }

        private static void Catch(string message, string stack, LogType type)
        {
            if (!SessionState.GetBool(Active, false)) return;

            string first = (message ?? "").Split('\n')[0];

            // Церемония титула пишет обычной строкой; стыку со сундуком
            // нужно, когда именно она прозвучала.
            if (first.StartsWith("[TITLE CEREMONY]"))
                _ceremonies.Add((Time.realtimeSinceStartup, first));

            if (type == LogType.Log) return;

            if (type == LogType.Warning)
            {
                // Страховка Beat пишет единообразно, с приставкой [ПРОЛОГ].
                // По ней и отличаем «шаг не случился, но срок вышел»
                // от прочих предупреждений, которых в игре хватает.
                if (first.StartsWith("[ПРОЛОГ]")) _late++;

                Write("    [ПРЕДУПРЕЖДЕНИЕ] " + first);
                return;
            }

            _errors++;
            Write("    [ОШИБКА] " + first);
            Write("        " + (stack ?? "").Split('\n')[0]);
        }
    }
}
