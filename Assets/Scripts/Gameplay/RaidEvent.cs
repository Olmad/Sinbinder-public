// Assets/Scripts/Gameplay/RaidEvent.cs
// Перевод: текст через Loc
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

using Sinbinder.Core;
namespace Sinbinder.Gameplay
{
    /// <summary>
    /// Разгром лагеря — событие той же сцены, а не новая.
    ///
    /// Слово автора, 24 сентября: «Я думаю, стоит сделать вторую сцену
    /// событием первой. Чтобы Греховода не отбрасывало на респаун. И всё
    /// сохраняло своё положение. И звучит логично». До этого тревога шара
    /// грузила <c>Prologue_Raid</c> — копию того же лагеря, — и Греховод
    /// оказывался у палатки на холме, отряд — снова кругом у костра,
    /// сундук и стол исчезали. Разгром, ради которого место и узнаётся,
    /// начинался с того, что место подменили.
    ///
    /// Здесь ставится ровно то, что сборщик ставил в сцену набега: строка
    /// на чёрном, отъезд камеры, рог, две волны охотников, край карты.
    /// Числа те же, что в <c>DemoSceneBuilder.BuildRaid</c>, кроме края:
    /// в сцене набега он стоял на юге, за холмом, в двадцати пяти метрах,
    /// а в лагере юг закрыт частоколом (дуга в четырнадцать метров),
    /// и земля кончается на двадцати. Край — на востоке, за палатками.
    ///
    /// Отдельной сцены набега больше нет (удалена 24 сентября: автор считал,
    /// что сцен две — лагерь и склеп, — и так и должно быть). Запись,
    /// сделанная посреди разгрома, помнит долю «набег»
    /// (<see cref="Core.SaveSystem.StagedScene"/>); загрузка открывает лагерь,
    /// и разгром разворачивается в нём заново (<see cref="Resume"/>).
    /// </summary>
    public class RaidEvent : MonoBehaviour
    {
        /// <summary>
        /// Имя доли. Сцены с таким именем нет: по нему разгром узнаёт
        /// ведущий лагеря, а запись — что вернуться надо в разгром.
        /// </summary>
        public const string SceneName = "Prologue_Raid";

        /// <summary>Где разгром разворачивается на месте.</summary>
        private const string CampScene = "Prologue_Camp";

        /// <summary>Куда ведёт побег — та же следующая доля, что у сцены набега.</summary>
        private const string After = "Crypt_Entrance";

        private static readonly string Title = Loc.N("Лагерь знали не только свои.");

        // «Куда» — в самой реплике: без него игрок слышал «нужно бежать»
        // и искал выход по всему лагерю (автор, 26 сентября).
        private static readonly string SecondWaveLine =
            Loc.N("Карган: «Владыка, охотники знают, где наш лагерь, — видно, "
          + "кто-то из наших проговорился. Тяжело это признавать, "
          + "но надо бежать. К кругу на востоке — туда, где свет».");

        /// <summary>
        /// Чем звучит вторая волна. Автор, 10 октября: «сделать 2 волну более
        /// страшной и с музыкальной стороны». Первая волна — бой под марш набега;
        /// вторая — бегство: лагерь потерян, видец идёт по следу, и тема
        /// меняется на тёмную редакцию «The Hunt Begins» (docs/43-SOUND.md §6).
        /// </summary>
        public const Audio.Track SecondWaveMusic = Audio.Track.Hunted;

        private static readonly Vector3 FirstWave = new Vector3(0f, 0f, 12f) * CampFocus.Spread;
        private static readonly Vector3 SecondWave = new Vector3(0f, 0f, 15f) * CampFocus.Spread;

        // Круг выхода (до 27 сентября — ворота) — на востоке, за внешним
        // кольцом палаток (9.4 м), в проходе.
        // Прежде край стоял ровно на восток, на (16, 0, 0), — а на этой линии
        // во внешнем кольце палатка: из лагеря её было не видно за ней.
        // Восемьдесят градусов от севера — луч, что проходит в прорехи
        // обоих колец (внутреннее — палатки на 65° и 98°, внешнее — на 64°
        // и 90°): ворота видны от костра, дорога к ним прямая. Прошёл ли
        // навмеш — проверяет прогон демо шагом «набег: отряд у края».
        //
        // 21 октября — дальше по тому же лучу: 14 м → 22 м. Автор: «нам нужно
        // перенести выход из лагеря дальше, а то сейчас выглядит тупо» —
        // круг стоял впритык к палаткам. К нему ведёт дорога факелов
        // (DemoSceneBuilder.Outskirts).
        private static readonly Vector3 Edge = new Vector3(26.6f, 0f, 4.65f) * CampFocus.Spread;   // 21.10, вечер: 22 → 27 м, в конец тропинки (автор)

        /// <summary>Где круг выхода из лагеря. Сборщик ставит к нему дорогу.</summary>
        public static Vector3 ExitPoint => Edge;
        private const float EdgeRadius = 5f;

        /// <summary>
        /// Идёт ли разгром в лагере. Спрашивают прогон демо и то, что в лагере
        /// начинается само (открытие, сбор, шар, строка на чёрном): посреди
        /// разгрома, открытого загрузкой, им молчать.
        ///
        /// Разгром помнит сцену, в которой развёрнут, а не просто «да»:
        /// сменили сцену — и он кончился, в каком бы порядке Unity ни
        /// выгружала старую. Флаг, который снимал бы OnDestroy, мог бы
        /// дожить до Start нового лагеря и заглушить его открытие.
        /// </summary>
        public static bool Running =>
            _staged && _stagedIn == SceneManager.GetActiveScene();

        private static bool _staged;
        private static Scene _stagedIn;
        private static RaidEvent _currentRaid;
        private HunterSquadSpawner _secondWave;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Rearm() => Forget();

        /// <summary>Новая игра: набег ещё не поставлен.</summary>
        public static void Forget()
        {
            _staged = false;
            _currentRaid = null;
        }

        // No search by object name, trade, or enemy count. Authorization is
        // the current raid instance and the precise spawner created by it.
        internal static IReadOnlyList<ForestHunterDeparture> CaptureForestHunters(Scene scene)
        {
            var raid = _currentRaid;
            if (!Running || raid == null || raid.gameObject.scene != scene
                || scene != SceneManager.GetActiveScene() || SaveSystem.Arriving
                || SaveSystem.StagedScene != SceneName || !SinbinderPlayer.Exists)
                return null;

            var hero = SinbinderPlayer.Instance;
            if (hero == null || hero.IsDead || hero.gameObject.scene != scene || raid._secondWave == null
                || raid._secondWave.gameObject.scene != scene)
                return null;

            return raid._secondWave.CaptureForestDeparture();
        }

        /// <summary>
        /// Какую сцену открыть ради доли. Доля «набег» своей сцены не имеет —
        /// её открывает лагерь; остальные доли и есть сцены.
        /// </summary>
        public static string HostOf(string part) => part == SceneName ? CampScene : part;

        /// <summary>
        /// Развернуть разгром на месте. Ложь — ведущий не в лагере, и тогда
        /// он грузит следующую долю сам.
        /// </summary>
        public static bool Stage(PrologueDirector director)
        {
            if (director == null) return false;

            // Сцена ведущего, а не открытая: при загрузке записи разгром
            // ставится из sceneLoaded, и так он не зависит от того, успела ли
            // Unity сделать новый лагерь открытой сценой.
            var scene = director.gameObject.scene;
            if (scene.name != CampScene) return false;
            if (_staged && _stagedIn == scene) return true;

            _staged = true;
            _stagedIn = scene;
            Core.SaveSystem.StagedScene = SceneName;

            // Разгром — своя доля: «С начала доли» вернёт в его начало,
            // а не к совету. Состав сперва сверяется с живыми: запись отряда
            // обновляется только при уходе из сцены, и без сверки отметка
            // взяла бы его таким, каким он пришёл в лагерь, — без вещей,
            // отданных у костра, а мешок уже без них.
            var spawner = Object.FindFirstObjectByType<PrologueCampSpawner>();
            if (spawner != null) SquadRoster.Remember(spawner.GetComponentsInChildren<Warrior>());
            Core.SaveSystem.MarkCheckpoint();

            // Ведущий лагеря становится ведущим набега до того, как что-то
            // появится: иначе его страховки лагеря успели бы сработать.
            director.BecomeRaid(After);

            var go = new GameObject("Разгром");
            SceneManager.MoveGameObjectToScene(go, scene);
            _currentRaid = go.AddComponent<RaidEvent>();
            _currentRaid.StartCoroutine(_currentRaid.Unfold(go.transform));
            return true;
        }

        /// <summary>
        /// Вернуться в разгром по записи, сделанной посреди него. Зовёт
        /// <see cref="Core.SaveSystem"/>, когда лагерь открыт загрузкой, —
        /// до Start сцены, чтобы шар, совет и открытие лагеря успели увидеть,
        /// что идёт разгром.
        ///
        /// Разгром начинается сначала: строка на чёрном, обе волны, край.
        /// Середины боя запись не хранит (<see cref="Core.SaveSystem"/>),
        /// и отдельная сцена набега, пока она была, делала то же самое.
        /// </summary>
        public static void Resume(Scene scene)
        {
            // Ищем в открытой сцене, а не где попало: в sceneLoaded старая
            // сцена может быть ещё не выгружена, и её ведущий нашёлся бы
            // первым — а он склепа или прошлого лагеря.
            PrologueDirector director = null;
            foreach (var d in Object.FindObjectsByType<PrologueDirector>(FindObjectsSortMode.None))
                if (d.gameObject.scene == scene) { director = d; break; }

            if (Stage(director))
            {
                Debug.Log("[ЗАПИСЬ] Запись посреди разгрома: разгром развёрнут в лагере заново.");
                return;
            }

            Debug.LogWarning("[ЗАПИСЬ] Запись сделана посреди разгрома, но в открытой "
                           + "сцене нет ведущего лагеря — разгрому негде развернуться. "
                           + "Пересоберите сцены демо.");
        }

        private IEnumerator Unfold(Transform root)
        {
            // Кадр на то, чтобы сцена устоялась. По записи разгром ставится
            // из sceneLoaded: старая сцена ещё может быть загружена, и её
            // строка на чёрном или камера нашлись бы вместо своих — строка,
            // уничтоженная посреди показа, заперла бы разгром до конца игры.
            yield return null;

            // «Шуганули» встают под строкой на чёрном (автор, 23.10: «под бой мне
            // нравится черновой „Шуганули“»; docs/43-SOUND.md, «Первая волна»).
            Audio.Music.Play(Audio.Track.Raid, 2f);

            // Строка на чёрном — та же, что открывала сцену набега.
            // Пока она на экране, мир стоит, и охотники выходят после.
            var title = Object.FindFirstObjectByType<UI.PrologueTitleUI>();
            if (title != null)
            {
                title.Again(Loc.T(Title));
                yield return null;
                while (UI.PrologueTitleUI.Showing) yield return null;
            }
            else
            {
                Object.FindFirstObjectByType<UI.BattleLogUI>()?.Write(Loc.T(Title));
            }

            // Отъезд камеры после отказа и рог на приказ «отходить» —
            // по разу за пролог, как было в сцене набега.
            var cam = Camera.main;
            if (cam != null && cam.GetComponent<CameraPullback>() == null)
                cam.gameObject.AddComponent<CameraPullback>();

            var horn = new GameObject("Рог");
            horn.transform.SetParent(root);
            horn.AddComponent<AudioSource>();
            horn.AddComponent<RetreatHorn>();

            // Край ставим раньше волн: вторая открывает его, выходя.
            Escape(root);

            Wave(root, "Охотники", FirstWave, count: 3, width: 5f,
                 afterFieldClear: false, opensEscape: false, announce: "");

            _secondWave = Wave(root, "Охотники: вторая волна", SecondWave, count: 6, width: 10f,
                 afterFieldClear: true, opensEscape: true, announce: Loc.T(SecondWaveLine),
                 music: SecondWaveMusic);
            // Start of the scene's new components runs later, so the
            // enrollment flag is set before a single hunter can spawn.
            if (Application.isEditor || Debug.isDebugBuild) _secondWave.TrackForestDeparture();

            Debug.Log("[ПРОЛОГ] Разгром развёрнут в лагере.");
        }

        private static HunterSquadSpawner Wave(Transform root, string name, Vector3 at, int count,
            float width, bool afterFieldClear, bool opensEscape, string announce,
            Audio.Track music = Audio.Track.None)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root);
            go.transform.position = at;
            go.transform.LookAt(new Vector3(0f, at.y, 0f));

            var spawner = go.AddComponent<HunterSquadSpawner>();
            spawner.Configure(count, width, afterFieldClear, opensEscape, announce, music);
            return spawner;
        }

        /// <summary>
        /// Круг выхода — конкретная точка, а не «край где-то на востоке».
        ///
        /// Автор, 26 сентября: «Я не смог выйти из лагеря» — тогда здесь
        /// встали ворота с факелами. 27 сентября: «хочется, чтобы были
        /// не ворота, а круг типа „контрольная точка“ как в Warcraft 3».
        /// Теперь это круг силы на земле (<see cref="ExitCircle"/>): пока
        /// уходить рано, он тлеет; открывая край, <see cref="EscapeZone.Arm"/>
        /// его зажигает и ставит над ним метку «Выход» (<see cref="UI.ExitMarker"/>).
        /// Кто ушёл, по-прежнему считает зона — тем же радиусом.
        /// </summary>
        private static void Escape(Transform root)
        {
            var go = new GameObject("Круг выхода");
            go.transform.SetParent(root);
            go.transform.position = Edge;

            go.AddComponent<EscapeZone>().Configure(EdgeRadius, openAtStart: false);
            ExitCircle.Dress(go.transform);
        }
    }
}
