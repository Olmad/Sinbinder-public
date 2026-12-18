// Assets/Scripts/Audio/Sfx.cs
// Перевод: текст через Loc
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Sinbinder.Core;
using Sinbinder.Gameplay;

namespace Sinbinder.Audio
{
    /// <summary>
    /// Звуки мира: удары, колокол тревоги, монеты, треск огня, шаги
    /// Греховода, ночь лагеря — сверчки, ветер в соснах, скрип стволов,
    /// филин вдали, ворон Каргана (курс п. 3,
    /// docs/41-SHOWCASE.md). Записи — <c>Assets/Resources/Sounds</c>, все
    /// CC0, откуда каждая — docs/43-SOUND.md. Автор, 2 октября: «можешь
    /// искать и скачивать подходящие звуки».
    ///
    /// Голоса — не здесь: они синтезом (<see cref="VoiceGenerator"/>), это
    /// звуковое лицо игры (00-GDD.md §9). Записи — только миру: огонь
    /// и удар синтезом звучат помехой.
    ///
    /// Ставит себя сам и живёт между сценами. Нет записи — молчит и говорит
    /// об этом один раз. Какой из вариантов удара звучит — по счёту,
    /// а не жребием: одинаковый вход — одинаковый выход.
    /// </summary>
    public class Sfx : MonoBehaviour
    {
        /// <summary>Сколько звуков могут звучать разом.</summary>
        private const int Voices = 10;

        /// <summary>Больше ударов за кадр не слышно — только каша.</summary>
        private const int PerFrame = 4;

        /// <summary>
        /// Шаг Греховода, метры. Бежит он 4,2 м/с (<c>SinbinderPlayer.Spawn</c>),
        /// бегущий делает около 2,7 шага в секунду — шаг полтора метра.
        /// </summary>
        private const float Stride = 1.5f;

        /// <summary>Сдвиг больше этого за кадр — его перенесли, а не он прошёл: не шаг.</summary>
        private const float Teleport = 3f;

        /// <summary>
        /// Громкость ночи лагеря. Сверчки — высокий повтор на все десять минут
        /// лагеря: громче — и они станут клавесином «Grind», который «вечно
        /// звучит в ушах» (docs/43-SOUND.md §6). Здесь — воздух, а не звук.
        /// </summary>
        private const float NightVolume = 0.08f;

        /// <summary>
        /// Ветер в соснах — под сверчками и тише их на слух: петля 160 с, порывы
        /// в самой записи. Автор, 26.10: «тихо — воздух, а не звук».
        /// </summary>
        private const float WindVolume = 0.07f;

        /// <summary>
        /// С какой секунды петли ветра начинается лагерь: там затишье, первый
        /// порыв — через полминуты, когда игрок уже огляделся.
        /// </summary>
        private const float WindStart = 40f;

        private enum Call { Creak, Owl, Raven }

        /// <summary>
        /// Голоса бора — по таблице, а не жребием: через сколько секунд после
        /// предыдущего и кто. Круг — 207 с: скрип примерно раз в сорок секунд,
        /// ворон раз в минуту с небольшим, филин раз в три. Реже — и лес молчит,
        /// чаще — и он становится часами, которые слышно.
        /// </summary>
        private static readonly (float After, Call What)[] Calls =
        {
            (14f, Call.Creak), (12f, Call.Raven), (19f, Call.Creak), (23f, Call.Owl),
            (17f, Call.Creak), (26f, Call.Raven), (21f, Call.Creak), (33f, Call.Owl),
            (18f, Call.Creak), (24f, Call.Raven),
        };

        /// <summary>
        /// Где скрипит и где ухает — по кругу от слушателя на его высоте: громкость
        /// не зависит от того, сверху смотрит игрок или глазами Греховода.
        /// Скрип — в бору за палатками; филин — далеко, за краем леса.
        /// </summary>
        private const float CreakRing = 24f;
        private const float OwlRing = 55f;

        private const string CampScene = "Prologue_Camp";
        private const string ForestScene = "Prologue_ForestTransition";

        private static Sfx _instance;
        private static readonly Dictionary<string, AudioClip[]> Clips = new();
        private static readonly HashSet<string> Told = new();
        private static int _turn;

        private readonly List<AudioSource> _pool = new();
        private int _next;
        private int _frame = -1;
        private int _thisFrame;

        private AudioSource _night;
        private AudioSource _wind;
        private Coroutine _nightFade;
        private Coroutine _calls;

        /// <summary>Вся ночь разом, от 0 до 1: сверчки и ветер вступают и затихают вместе.</summary>
        private float _nightLevel;
        private Vector3 _lastStep;
        private bool _stepArmed;
        private float _walked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Rearm()
        {
            _instance = null;
            Clips.Clear();
            Told.Clear();
            _turn = 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (_instance != null) return;
            var go = new GameObject("Звуки мира");
            _instance = go.AddComponent<Sfx>();
            DontDestroyOnLoad(go);
        }

        void Awake()
        {
            for (int i = 0; i < Voices; i++)
            {
                var child = new GameObject("Звук");
                child.transform.SetParent(transform, false);
                var src = child.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.rolloffMode = AudioRolloffMode.Linear;
                src.minDistance = 6f;
                src.maxDistance = 70f;
                src.dopplerLevel = 0f;
                _pool.Add(src);
            }

            SceneManager.sceneLoaded += OnScene;
            Fires();
            Night(SceneManager.GetActiveScene().name);
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnScene;
            if (_instance == this) _instance = null;
        }

        private void OnScene(Scene scene, LoadSceneMode mode)
        {
            Fires();
            Night(scene.name);
            _stepArmed = false;
        }

        void Update()
        {
            Steps();
            Digs();
        }

        // ---------- что звучит ----------

        /// <summary>
        /// Удар по воину — по его телу: кость щёлкает, плоть глохнет, камень
        /// бьётся, бесплотный звенит, живой — глухой удар. Закрылся щитом
        /// в стойке (<see cref="Provocation"/>) — железо.
        /// </summary>
        public static void Hit(Warrior victim, Vector3 where)
        {
            if (_instance == null) return;

            string set;
            if (victim != null && Provocation.StanceBonus(victim) > 0f) set = "Hit/Shield";
            else
            {
                switch (victim != null ? victim.Shell : ShellType.Living)
                {
                    case ShellType.Skeleton: set = "Hit/Bone"; break;
                    case ShellType.Zombie:   set = "Hit/Flesh"; break;
                    case ShellType.Ghost:    set = "Hit/Spirit"; break;
                    case ShellType.Golem:    set = "Hit/Stone"; break;
                    default:                 set = "Hit/Man"; break;
                }
            }

            _instance.Play(Pick(set), where, 0.55f, 0.6f, Pitch());
        }

        /// <summary>Тревога: колокол бьёт трижды. Для игрока, а не для места — без пространства.</summary>
        public static void Bell()
        {
            if (_instance == null) return;
            _instance.StartCoroutine(_instance.Strikes());
        }

        /// <summary>Монеты из рук в руки: плата, отданный долг.</summary>
        public static void Coins(Vector3 where)
        {
            if (_instance == null) return;
            _instance.Play(Pick("Coins"), where, 0.6f, 0.3f, 1f);
        }

        /// <summary>
        /// Полено в костёр (<see cref="CampfireStoke"/>): глухой стук дерева
        /// о дрова — удар по кости Kenney ниже на треть, это и есть дерево
        /// (`impactWood`), — и треск огня густеет на четыре секунды.
        /// </summary>
        public static void Stoke(Transform fire, Vector3 where)
        {
            if (_instance == null) return;
            _instance.Play(Pick("Hit/Bone"), where, 0.5f, 0.8f, 0.68f);

            var crackle = fire != null ? fire.Find("Треск") : null;
            var src = crackle != null ? crackle.GetComponent<AudioSource>() : null;
            if (src == null) return;

            if (_instance._swells.TryGetValue(src, out var running) && running != null)
                _instance.StopCoroutine(running);
            _instance._swells[src] = _instance.StartCoroutine(_instance.Swell(src));
        }

        private readonly Dictionary<AudioSource, float> _crackleBase = new();
        private readonly Dictionary<AudioSource, Coroutine> _swells = new();

        private IEnumerator Swell(AudioSource src)
        {
            if (!_crackleBase.TryGetValue(src, out float calm)) _crackleBase[src] = calm = src.volume;

            const float Seconds = 4f;
            for (float t = 0f; t < Seconds && src != null; t += Time.deltaTime)
            {
                float k = 1f - t / Seconds;
                src.volume = Mathf.Min(1f, calm * (1f + 1.3f * k * k));
                yield return null;
            }
            if (src != null) src.volume = calm;
            _swells.Remove(src);
        }

        /// <summary>
        /// Удар мечом в щит — вызов в миг арьергарда (<see cref="RearguardMoment"/>):
        /// железо Kenney (`impactPlate`), каждый следующий чуть ниже — три удара
        /// читаются счётом, а не эхом одного. Камера рядом — пространства мало.
        /// </summary>
        public static void ShieldStrike(Vector3 where, int count)
        {
            if (_instance == null) return;
            var set = Load("Hit/Shield");
            if (set.Length == 0) return;
            _instance.Play(set[count % set.Length], where, 0.75f, 0.4f, 1f - 0.04f * count);
        }

        /// <summary>
        /// Ворон Каргана каркает — там, где Карган: одно, два или три карканья
        /// по кругу. Голос — серая ворона на четыре полутона ниже (docs/43-SOUND.md §1).
        /// </summary>
        public static void Caw(Vector3 where)
        {
            if (_instance == null) return;
            _instance.Play(Pick("Raven/Call"), where, 0.4f, 0.8f, 1f);
        }

        /// <summary>
        /// Ночь замолкает: перед бедой сверчки затихают, ветер стихает, бор
        /// перестаёт скрипеть и ухать — мир затаил дыхание, и колокол тревоги
        /// бьёт уже в настоящей тишине. Зовёт <see cref="CrystalBall"/> на тревоге.
        /// До новой загрузки лагеря ночь не вернётся: после разгрома ей петь не о чем.
        /// </summary>
        public static void Hush(float fade = 1.5f)
        {
            if (_instance == null || _instance._nightLevel <= 0f) return;
            _instance.StopCalls();
            _instance.FadeNight(0f, fade);
        }

        private IEnumerator Strikes()
        {
            var bell = Load("Bell/Strike");
            for (int i = 0; i < bell.Length && i < 3; i++)
            {
                Play(bell[i], Vector3.zero, 0.55f, 0f, 1f);
                yield return new WaitForSecondsRealtime(1.1f);
            }
        }

        /// <summary>
        /// Треск у каждого живого огня (<see cref="FireFlicker"/>): громче
        /// у яркого костра, тише у фонаря. Петля одна — начало у каждого
        /// огня своё, от места, где он стоит: два костра не трещат в такт.
        /// </summary>
        private void Fires()
        {
            var fire = Load("Fire");
            if (fire.Length == 0) return;

            foreach (var f in Object.FindObjectsByType<FireFlicker>(FindObjectsSortMode.InstanceID))
            {
                if (f == null || f.transform.Find("Треск") != null) continue;

                var light = f.GetComponent<Light>();
                float bright = light != null ? light.intensity : 1f;

                var go = new GameObject("Треск");
                go.transform.SetParent(f.transform, false);
                var src = go.AddComponent<AudioSource>();
                src.clip = fire[0];
                src.loop = true;
                src.playOnAwake = false;
                src.spatialBlend = 0.8f;
                src.rolloffMode = AudioRolloffMode.Linear;
                src.minDistance = 4f;
                src.maxDistance = 45f;
                src.dopplerLevel = 0f;
                src.volume = Mathf.Clamp(bright / 6f, 0.12f, 0.6f);

                var p = f.transform.position;
                src.time = Mathf.Repeat(p.x * 3.7f + p.z * 5.3f, fire[0].length * 0.9f);
                src.Play();
            }
        }

        /// <summary>
        /// Шаги Греховода — только его: он тело, которым ходит игрок
        /// (00-GDD.md §4, «тело — микро»). Шаги всего отряда и охотников
        /// слились бы в кашу под голосами. Считаются по пройденному пути,
        /// а не по анимации: шаг — каждые <see cref="Stride"/> метров, идёт
        /// медленнее — шагает реже. Трава в лагере, камень в склепе.
        /// </summary>
        private void Steps()
        {
            var me = SinbinderPlayer.Instance;
            if (me == null || me.IsDead) { _stepArmed = false; return; }

            var p = me.transform.position;
            p.y = 0f;
            if (!_stepArmed) { _lastStep = p; _walked = 0f; _stepArmed = true; return; }

            float d = Vector3.Distance(p, _lastStep);
            _lastStep = p;
            if (d > Teleport) { _walked = 0f; return; }

            _walked += d;
            if (_walked < Stride) return;
            _walked -= Stride;

            // По доскам — глухой стук: камень Kenney на треть ниже звучит деревом, как полено о дрова
            // (КТ1 п. 20: «шаги по земле и по дереву звучат по-разному»). Пол избы, настил, помост.
            if (OnWood(me.transform.position))
            {
                Play(Pick("Step/Stone"), me.transform.position, 0.32f, 0.6f, Pitch() * 0.68f);
                return;
            }

            string set = Surface(SceneManager.GetActiveScene().name);
            if (set == null) return;
            Play(Pick(set), me.transform.position, set == "Step/Grass" ? 0.4f : 0.3f, 0.6f, Pitch());
        }

        /// <summary>Под ногами дерево: луч вниз попал в доски (материал Planks/Wood) или в пол избы.</summary>
        private static bool OnWood(Vector3 feet)
        {
            if (!Physics.Raycast(feet + Vector3.up * 0.4f, Vector3.down, out var hit, 0.8f, ~0, QueryTriggerInteraction.Ignore))
                return false;
            var name = hit.collider.name;
            if (name.Contains("Izba") || name.Contains("Изба") || name.StartsWith("Пол")) return true;
            var r = hit.collider.GetComponent<Renderer>();
            var m = r != null ? r.sharedMaterial : null;
            return m != null && (m.name.Contains("Planks") || m.name.Contains("Wood"));
        }

        /// <summary>Клип Dig (Tools/blender/motion/Dig.json): 126 кадров при 30 в секунду.</summary>
        private const float DigLoop = 4.2f;

        /// <summary>Лопата входит в землю: рывок рук на 84-м кадре клипа.</summary>
        private const float DigStrike = 2.8f;

        private class Digger
        {
            public Warrior Who;
            public WarriorAnimation Body;
            public float Since = -1f;
            public int Strikes;
            public int Gold = -1;
        }

        private readonly List<Digger> _diggers = new();
        private float _nextDiggerLook;

        /// <summary>
        /// Примета Марги Копателя на слух (<see cref="DiggerHabit"/>): лопата
        /// в землю — в такт клипу, найденное — звон монет у него в руках.
        /// Привычку видно сверху, но взгляд бывает в другой стороне; звук
        /// приводит его к ямке. Шаг по траве Kenney на треть ниже — это и есть
        /// хруст земли под лопатой. Следит за телом, а не правит привычку: она
        /// решает, когда копать, звук только слушает (<c>WarriorAnimation.Digging</c>).
        /// </summary>
        private void Digs()
        {
            if (Time.unscaledTime >= _nextDiggerLook)
            {
                _nextDiggerLook = Time.unscaledTime + 3f;
                _diggers.RemoveAll(d => d.Who == null || d.Body == null);
                foreach (var habit in Object.FindObjectsByType<DiggerHabit>(FindObjectsSortMode.InstanceID))
                {
                    var who = habit.GetComponent<Warrior>();
                    var body = habit.GetComponent<WarriorAnimation>();
                    if (who != null && body != null && !_diggers.Exists(d => d.Who == who))
                        _diggers.Add(new Digger { Who = who, Body = body });
                }
            }

            foreach (var d in _diggers)
            {
                if (d.Who == null || d.Body == null) continue;
                var at = d.Who.transform.position;

                if (d.Gold >= 0 && d.Who.PocketGold > d.Gold && d.Body.Digging) Coins(at);
                d.Gold = d.Who.PocketGold;

                if (!d.Body.Digging) { d.Since = -1f; continue; }
                if (d.Since < 0f) { d.Since = Time.time; d.Strikes = 0; }

                float t = Time.time - d.Since;
                int due = t < DigStrike ? 0 : 1 + Mathf.FloorToInt((t - DigStrike) / DigLoop);
                if (due <= d.Strikes) continue;
                d.Strikes = due;
                Play(Pick("Step/Grass"), at, 0.45f, 0.85f, 0.72f);
            }
        }

        /// <summary>По чему идёт Греховод: в лагере — трава, в склепе — камень, в прочих сценах — тихо.</summary>
        public static string Surface(string scene)
        {
            switch (scene)
            {
                case CampScene:        return "Step/Grass";
                case "Crypt_Entrance":
                case "Crypt_Test":     return "Step/Stone";
                default:               return null;
            }
        }

        /// <summary>
        /// Ночь лагеря слоями (автор, 26.10: «атмосфера, музыка»): сверчки и ветер
        /// в соснах — постель без пространства; поверх неё бор — скрип стволов,
        /// филин вдали, ворон Каргана (<see cref="NightCalls"/>). В пробном лесу только
        /// ветер из того же ресурса. В склепе своя музыка звучит всё время, а гул подземелья спорил бы
        /// с ней (docs/43-SOUND.md §3).
        /// </summary>
        private void Night(string scene)
        {
            bool camp = scene == CampScene;
            bool forest = scene == ForestScene && PrologueForestRoute<object>.IsOptedIn(
                Application.isEditor || Debug.isDebugBuild, System.Environment.GetCommandLineArgs());
            if (!camp)
            {
                if (_nightFade != null) StopCoroutine(_nightFade);
                _nightFade = null;
                StopCalls();
                _nightLevel = 0f;
                if (_night != null) _night.Stop();
                if (_wind != null) _wind.Stop();
                if (!forest) return;
            }

            // Только ветер в техническом лесу: звуки лагеря и ворона Каргана
            // не переносятся. Погоня вправе отдельно озвучить свои предупреждения.
            var night = camp ? Load("Night") : System.Array.Empty<AudioClip>();
            var wind = Load("Forest/Wind");
            if (night.Length == 0 && wind.Length == 0) return;

            if (camp && _night == null) _night = Bed("Ночь");
            if (_wind == null) _wind = Bed("Ветер");

            _nightLevel = 0f;
            ApplyNight();

            if (night.Length > 0)
            {
                _night.clip = night[0];
                _night.Play();
            }

            if (wind.Length > 0)
            {
                _wind.clip = wind[0];
                _wind.Play();
                if (wind[0].length > WindStart) _wind.time = WindStart;
            }

            FadeNight(1f, 3f);
            StopCalls();
            if (camp) _calls = StartCoroutine(NightCalls());
        }

        private AudioSource Bed(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.dopplerLevel = 0f;
            return src;
        }

        private void ApplyNight()
        {
            if (_night != null) _night.volume = NightVolume * _nightLevel;
            if (_wind != null) _wind.volume = WindVolume * _nightLevel;
        }

        private void FadeNight(float to, float seconds)
        {
            if (_nightFade != null) StopCoroutine(_nightFade);
            _nightFade = StartCoroutine(NightFade(to, seconds));
        }

        private IEnumerator NightFade(float to, float seconds)
        {
            float from = _nightLevel;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                _nightLevel = Mathf.Lerp(from, to, t / seconds);
                ApplyNight();
                yield return null;
            }
            _nightLevel = to;
            ApplyNight();
            if (to <= 0f)
            {
                if (_night != null) _night.Stop();
                if (_wind != null) _wind.Stop();
            }
            _nightFade = null;
        }

        private void StopCalls()
        {
            if (_calls != null) StopCoroutine(_calls);
            _calls = null;
        }

        /// <summary>
        /// Голоса бора по таблице <see cref="Calls"/>. Время — игровое: в паузе
        /// бор ждёт вместе с миром. В тишине первого отказа (<c>RefusalSilence</c>)
        /// голос пропускается, а не копится: тишина — событие, лес её не перебивает.
        /// </summary>
        private IEnumerator NightCalls()
        {
            for (int i = 0; ; i++)
            {
                var (after, what) = Calls[i % Calls.Length];
                yield return new WaitForSeconds(after);
                if (_nightLevel < 0.5f || AudioListener.volume <= 0f) continue;

                var ear = Object.FindAnyObjectByType<AudioListener>();
                if (ear == null) continue;

                // Направление — золотым углом от номера: два скрипа подряд
                // никогда не из одного места, и каждый прогон — те же места.
                float a = i * 137.5f * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var at = ear.transform.position;

                switch (what)
                {
                    case Call.Creak:
                        Play(Pick("Forest/Creak"), at + dir * CreakRing, 0.35f, 0.8f, Pitch());
                        break;

                    case Call.Owl:
                        Play(Pick("Forest/Owl"), at + dir * OwlRing, 0.3f, 0.6f, 1f);
                        break;

                    case Call.Raven:
                        var raven = Kargan();
                        if (raven != null) Caw(raven.transform.position + Vector3.up * 1.6f);
                        break;
                }
            }
        }

        /// <summary>Карган, если он жив и в лагере: ворон каркает у него на плече.</summary>
        private static Warrior Kargan()
        {
            foreach (var w in Object.FindObjectsByType<Warrior>(FindObjectsSortMode.InstanceID))
                if (CrowStep.Raven(w) && !w.IsDead) return w;
            return null;
        }

        // ---------- как звучит ----------

        private void Play(AudioClip clip, Vector3 where, float volume, float spatial, float pitch)
        {
            if (clip == null) return;

            if (Time.frameCount != _frame) { _frame = Time.frameCount; _thisFrame = 0; }
            if (_thisFrame >= PerFrame) return;
            _thisFrame++;

            var src = _pool[_next];
            _next = (_next + 1) % _pool.Count;

            src.transform.position = where;
            src.spatialBlend = spatial;
            src.volume = volume;
            src.pitch = pitch;
            src.clip = clip;
            src.Play();
        }

        /// <summary>Вариант по кругу: три удара подряд звучат по-разному, и всегда в одном порядке.</summary>
        private static AudioClip Pick(string set)
        {
            var clips = Load(set);
            return clips.Length == 0 ? null : clips[(_turn++) % clips.Length];
        }

        /// <summary>Высота по кругу, без жребия: удар за ударом чуть иначе.</summary>
        private static float Pitch()
        {
            float[] steps = { 1f, 0.95f, 1.04f, 0.98f, 1.07f };
            return steps[_turn % steps.Length];
        }

        /// <summary>
        /// Записи набора: «Hit/Bone» — Bone0, Bone1, … пока есть; одиночная —
        /// по имени. Нет ни одной — сказать один раз, где положить.
        /// </summary>
        private static AudioClip[] Load(string set)
        {
            if (Clips.TryGetValue(set, out var ready)) return ready;

            var found = new List<AudioClip>();
            var single = Resources.Load<AudioClip>("Sounds/" + set);
            if (single != null) found.Add(single);
            else
                for (int i = 0; ; i++)
                {
                    var clip = Resources.Load<AudioClip>($"Sounds/{set}{i}");
                    if (clip == null) break;
                    found.Add(clip);
                }

            if (found.Count == 0 && Told.Add(set))
                Debug.LogWarning($"[ЗВУК] Нет записи «{set}» в Assets/Resources/Sounds — звучит тишина.");

            var clips = found.ToArray();
            Clips[set] = clips;
            return clips;
        }
    }
}
