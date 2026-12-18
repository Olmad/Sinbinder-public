// Assets/Scripts/Gameplay/CryptArrival.cs
// Перевод: текст через Loc
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

using Sinbinder.Core;
namespace Sinbinder.Gameplay
{
    /// <summary>
    /// Прибытие в склеп: сперва потеря, потом дело (docs/37-DEMO.md §0).
    ///
    /// Автор, 10 октября: «У Греховода умер самый главный воин, он чудом
    /// спасся от неминуемой смерти и такой: „Ладно, плевать, что там у нас
    /// по экспедициям?“». До этого склеп открывался заставкой и сразу
    /// панелью «Отряд ждёт платы» — без единого слова о Каргане.
    ///
    /// Теперь, когда заставка ушла: тишина, и кто-то из отряда говорит,
    /// что Каргана нет — и как его не стало. Ещё тишина. Потом беда,
    /// на которую отвечает склеп: «нас мало, а они вернутся», — и если
    /// мастерская открыта и есть кого поднять, куда идти с этой бедой.
    /// Плата спрашивается после (<see cref="UI.SalaryPanelUI"/>): одна новая
    /// вещь за раз.
    ///
    /// Карган дошёл (игрок довёл его до круга) — говорит он сам, тот же
    /// смысл без потери. «Ранен» он не говорит: здоровье между сценами
    /// не переносится, и слово соврало бы (правило пролога §2).
    ///
    /// Как не стало — решает побег, а не эта сцена: <see cref="EscapeZone.Rearguard"/>
    /// и <see cref="EscapeZone.RearguardFell"/>. Ничего случайного: кто
    /// говорит — старший по навыку командования из дошедших.
    /// </summary>
    public class CryptArrival : MonoBehaviour
    {
        /// <summary>Как Карган не дошёл до склепа — или дошёл.</summary>
        public enum Fate
        {
            /// <summary>Дошёл со всеми.</summary>
            Here,
            /// <summary>Остался прикрывать отход и пал до ухода.</summary>
            FellCovering,
            /// <summary>Остался прикрывать отход; когда уходили, ещё стоял.</summary>
            StayedCovering,
            /// <summary>Не дошёл, а как — побег не знает: пал в бою или отстал.</summary>
            Missing,
        }

        /// <summary>Тишина до первого слова, секунд: отряд стоит в склепе молча.</summary>
        private const float Hush = 2f;

        /// <summary>Тишина между потерей и делом.</summary>
        private const float Grief = 2.5f;

        private static readonly string Kargan = Loc.N("Карган Старый Ворон");

        /// <summary>
        /// Склеп ещё встречает отряд. Пока так — плата не спрашивает,
        /// а эпилог не считает (<see cref="PrologueDirector"/>).
        /// </summary>
        public static bool Running { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Rearm() => Running = false;

        void Awake()
        {
            // В Awake, а не в Start: плата ждёт заставку в своём Start,
            // и порядок Start Unity не обещает.
            Running = true;
        }

        private Fate _fate;
        private bool _arrivedAlone;

        void Start()
        {
            if (Crypt.CryptMap.Opened)
            {
                Running = false;
                return;
            }

            // Судьба Каргана — по составу: он в нём, если дошёл, а состав
            // спавнер читает тот же. Знать её надо уже сейчас: потеря
            // начинается тишиной, ещё под заставкой. Тему склепа, которую
            // музыка поставила по сцене, глушим, не дав ей встать.
            bool here = KarganReachedCrypt();
            _fate = FateOf(here, EscapeZone.Rearguard == Kargan, EscapeZone.RearguardFell);
            if (_fate != Fate.Here) Audio.Music.Stop(0.5f);

            StartCoroutine(Meet());
        }

        void OnDisable() => Lesson.UnhintNow(this);

        void OnDestroy() => Running = false;

        void LateUpdate()
        {
            if (!_arrivedAlone) return;

            // Снимаем и уже нарисованную строку до кадра отрисовки:
            // пауза и связывание могут сменить состояние в Update.
            if (!CanGuideToWorkshop())
            {
                Lesson.UnhintNow(this);
                return;
            }

            var owner = Lesson.HintOwner;
            if (owner == null) Lesson.HintTextOnly(this, Loc.T(WorkshopDirection));
            else if (ReferenceEquals(owner, this)) Lesson.RefreshHint(this, "", Loc.T(WorkshopDirection));
        }

        private bool CanGuideToWorkshop() => CanShowStoryGuidance(gameObject.scene) && Crypt.CryptWorkshop.Waiting;

        internal static bool CanShowStoryGuidance(Scene scene)
        {
            if (Running || !Quiet() || !Lesson.Allowed || Transparency.Shows(Detail.Log) ||
                SaveSystem.Arriving || Crypt.CryptMap.Opened ||
                scene.name != Crypt.CryptMap.SceneName || scene != SceneManager.GetActiveScene()) return false;

            var hero = SinbinderPlayer.Instance;
            return hero != null && !hero.IsDead && !Lesson.Holding && !Herald.Busy && !OpeningReveal.Busy
                && !UI.Modal.Any && !UI.TalkView.Shown && !UI.ExpeditionReplayViewer.OwnsEscape
                && !Dev.InputHush.Held && !Dev.CheatConsole.OwnsEscape
                && !(UI.Letterbox.Instance != null && UI.Letterbox.Instance.Covering);
        }

        // A recruit raised in the crypt was never part of the escape, even
        // though his body now stands beside the survivors.
        private static bool EscapedWithHero(SquadRoster.Member m) => !m.IsAway && !m.JoinedAfterRaid;

        private static bool KarganReachedCrypt()
        {
            if (!SquadRoster.PrologueEscapeRecorded)
                return SquadRoster.TryGet(Kargan, out var k) && !k.IsAway;
            foreach (var m in SquadRoster.Members)
                if (EscapedWithHero(m) && m.Name == Kargan) return true;
            return false;
        }

        private static bool IsSoloEscape(Warrior speaker)
        {
            if (speaker != null || !SquadRoster.PrologueEscapeRecorded) return false;
            // Ушедшие с вылазкой ждут эпилога, а не стоят сейчас в склепе.
            foreach (var m in SquadRoster.Members)
                if (EscapedWithHero(m)) return false;
            return true;
        }

        private IEnumerator Meet()
        {
            // Сперва заставка на чёрном: потеря под полотном не прочтётся.
            // Кадр ожидания — заставка ставит паузу в своём Start.
            yield return null;
            yield return Beat.Until(Quiet, 30f, Loc.T("Заставка склепа не ушла — склеп встречает поверх неё."));

            // Отряд ставит спавнер в своём Start — ещё кадр.
            yield return null;

            var speaker = FindSpeaker(gameObject.scene);
            // A standalone/legacy scene may only have spawned its canonical
            // party now. Never override a recorded escape with a namesake.
            if (!SquadRoster.PrologueEscapeRecorded && speaker != null && speaker.DisplayName == Kargan)
                _fate = Fate.Here;
            _arrivedAlone = IsSoloEscape(speaker);
            string name = speaker != null ? Loc.Name(speaker.DisplayName) : null;

            if (_fate != Fate.Here)
            {
                // Потеря — в тишине: отряд стоит в склепе молча. Сигнал
                // «Whisper of the Fallen» — если ещё не звучал: пал прикрывая —
                // звучал в миг смерти, и второй раз он не событие.
                yield return new WaitForSecondsRealtime(Hush);

                if (_fate != Fate.FellCovering) Audio.Music.Play(Audio.Cue.Fallen);
                yield return Say(Loss(_fate), name);
                yield return new WaitForSecondsRealtime(Grief);
            }

            bool workshop = Crypt.CryptWorkshop.Waiting;
            yield return Say(Few(_fate, workshop), name);

            if (workshop)
                Object.FindFirstObjectByType<UI.BattleLogUI>()?.Write(Loc.T(Workshop));

            // Дальше — дело, и тема склепа возвращается. Звучит — ничего
            // не делает: та же тема не начинается заново.
            Audio.Music.Play(Audio.Track.Crypt, 4f);

            Running = false;
        }

        /// <summary>
        /// Где мастерская. Строка журнала, а не реплика: это не слова
        /// воина, а то, что игрок видит, если посмотрит налево.
        /// </summary>
        private static readonly string Workshop
            = Loc.N("Устройство связывания у левой стены.");

        private static readonly string WorkshopDirection
            = Loc.N("Устройство связывания в левой части зала.");

        private static bool Quiet()
            => !UI.StartPanel.Waiting && !UI.PrologueTitleUI.Showing && !Core.GamePauseController.Stopped;

        /// <summary>
        /// Как Карган не дошёл. Дошёл — <see cref="Fate.Here"/>; остался
        /// прикрывать — пал или стоял, как застал уход; иначе побег
        /// не знает как. Отдельно от сцены — самопроверке.
        /// </summary>
        public static Fate FateOf(bool here, bool covered, bool fell)
        {
            if (here) return Fate.Here;
            if (covered) return fell ? Fate.FellCovering : Fate.StayedCovering;
            return Fate.Missing;
        }

        /// <summary>
        /// Слова о потере — строками вида «{0}: «…».», где {0} — говорящий.
        /// Пусто — потери нет.
        /// </summary>
        public static IReadOnlyList<string> Loss(Fate fate)
        {
            switch (fate)
            {
                case Fate.FellCovering:   return new[] { FellLine };
                case Fate.StayedCovering: return new[] { StayedLine };
                case Fate.Missing:        return new[] { MissingLine };
                default:                  return new string[0];
            }
        }

        /// <summary>
        /// Беда, на которую отвечает склеп: людей мало, а охота не кончилась.
        /// Мастерская ждёт — следом, куда с этой бедой идти; нет — беда
        /// остаётся сказанной, и ответ на неё в полной игре.
        /// </summary>
        public static IReadOnlyList<string> Few(Fate fate, bool workshop)
        {
            string few = fate == Fate.Here ? FewHereLine : FewLine;
            return workshop ? new[] { few, SoulsLine } : new[] { few };
        }

        // Строки — целиком, с местом под имя: переводчик видит фразу, а не обрывок.
        private static readonly string FellLine = Loc.N(
            "{0}: «Карган пал у лагеря, владыка. Он держал их на себе, пока мы уходили».");
        private static readonly string StayedLine = Loc.N(
            "{0}: «Карган остался у лагеря, чтобы мы успели уйти. Один против них он не выстоит».");
        private static readonly string MissingLine = Loc.N(
            "{0}: «Карган не дошёл с нами, владыка. Он был при вас дольше всех нас».");
        private static readonly string FewLine = Loc.N(
            "{0}: «Нас осталось мало, владыка, а Охотники вернутся».");
        private static readonly string FewHereLine = Loc.N(
            "{0}: «Мы ушли, владыка, но нас осталось мало. Охотники вернутся, и в другой раз уйти не дадут».");
        private static readonly string SoulsLine = Loc.N(
            "{0}: «Владыка, устройством можно вселить душу в пустое тело».");

        /// <summary>
        /// Сказать голосом <paramref name="speaker"/> и дождаться, пока кадр
        /// освободится. Говорить некому — до склепа не дошёл никто, кроме
        /// Греховода, — и слов нет: «нас мало» без «нас» не говорят.
        /// </summary>
        private static IEnumerator Say(IReadOnlyList<string> lines, string speaker)
        {
            if (string.IsNullOrEmpty(speaker)) yield break;
            foreach (var line in lines) Herald.Line(Loc.F(line, speaker));

            while (Herald.Busy) yield return null;
        }

        // With a recorded id, never borrow another body's name. Two living
        // bodies claiming the same id are not an unambiguous witness.
        private static Warrior Living(Warrior[] bodies, Scene scene, string name, string id)
        {
            Warrior match = null;
            foreach (var w in bodies)
            {
                if (w == null || w is SinbinderPlayer || w.IsDead || w.Team != Team.Player ||
                    w.gameObject.scene != scene || !w.gameObject.activeInHierarchy || w.Soul == null) continue;
                if (id == null) // Direct/legacy arrival has no confirmed cohort.
                {
                    if (w.DisplayName == name) return w;
                    continue;
                }
                if (w.Id != id) continue;
                if (match != null) return null;
                match = w;
            }
            return match != null && match.DisplayName == name ? match : null;
        }

        /// <summary>
        /// Кто говорит вместо Каргана: старший по навыку командования
        /// из дошедших, при равных — первый по составу.
        /// </summary>
        private static Warrior FindSpeaker(Scene scene)
        {
            var bodies = Object.FindObjectsByType<Warrior>(FindObjectsSortMode.InstanceID);
            bool recorded = SquadRoster.PrologueEscapeRecorded;
            if (!recorded)
            {
                var canonical = Living(bodies, scene, Kargan, null);
                if (canonical != null) return canonical;
            }

            Warrior best = null;
            float lead = -1f;

            foreach (var m in SquadRoster.Members)
            {
                if (m.IsAway || (recorded && (m.JoinedAfterRaid || string.IsNullOrWhiteSpace(m.WarriorId))))
                    continue;
                bool kargan = m.Name == Kargan;
                if (!kargan && m.Leadership <= lead) continue;
                var w = Living(bodies, scene, m.Name, recorded ? m.WarriorId : null);
                if (w == null) continue;
                if (kargan) return w;

                best = w;
                lead = m.Leadership;
            }

            return best;
        }
    }
}
