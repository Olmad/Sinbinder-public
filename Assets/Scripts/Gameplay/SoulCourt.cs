// Assets/Scripts/Gameplay/SoulCourt.cs
// Перевод: текст через Loc
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Sinbinder.AOS;
using Sinbinder.Core;

namespace Sinbinder.Gameplay
{
    /// <summary>
    /// Суд души: решение воина, показанное изнутри. Автор, 05.11: «при отказе —
    /// написать „произошёл отказ“, камера влетает в голову воину, и там
    /// в темноте стол и судьи (тьма в плащах), и происходит объяснение»;
    /// судьи — по облику Греховода (<see cref="SinbinderPlayer.Judge"/>).
    ///
    /// <b>Здесь ничего не придумано.</b> Судьи за столом — голоса движка
    /// (<see cref="BehaviourResolver.Ballot"/>), те, что в этом решении сказали
    /// громче прочих. Огонь перед судьёй — сила его голоса; за приказ он или
    /// против — по тому, чему отдал больше. Приговор — само решение, а его
    /// причина — пересчёт «от противного» (<see cref="Counterfactual"/>): то,
    /// без чего воин поступил бы иначе. Другая душа — другие судьи и другой
    /// приговор (автор: «игра должна показать, что она не скриптовая»;
    /// «разные души повышают заметность AOS при переигровке»).
    ///
    /// Зал строится на время суда глубоко под сценой и уходит вместе с ним;
    /// свет мира на это время гаснет, мир стоит на паузе.
    /// </summary>
    public class SoulCourt : MonoBehaviour
    {
        /// <summary>Идёт суд — для прогона и для подсказок, которые прячутся под ним.</summary>
        public static bool Sitting { get; private set; }

        /// <summary>Шаг суда — для прогона: enter, hall, compass, judge, stance, verdict, exit.</summary>
        public static string Step { get; private set; } = "";

        /// <summary>Сколько судей за столом в этот раз.</summary>
        public static int Seated { get; private set; }

        /// <summary>Чем кончился суд: refused, hesitated, obeyed, independent_match.</summary>
        public static string Outcome { get; private set; }

        /// <summary>Судьи последнего суда словами — для отчёта прогона.</summary>
        public static string Bench { get; private set; } = "";

        /// <summary>Сколько реплик суд сказал с запуска — прогон снимает кадр на каждую.</summary>
        public static int Spoken { get; private set; }

        /// <summary>Сколько раз Суд начал показ, включая прерванные попытки.</summary>
        public static int Held { get; private set; }

        /// <summary>Количество Судов, дошедших до восстановления камеры и выхода из зала.</summary>
        public static int Completed { get; private set; }

        /// <summary>Длительность последнего ЗАВЕРШЁННОГО Суда, в реальных секундах. -1: замера нет.</summary>
        public static float LastDurationSeconds { get; private set; } = -1f;

        /// <summary>Последний суд был коротким — для прогона.</summary>
        public static bool Brief { get; private set; }

        /// <summary>Как игрок дошёл до места приказа (вариант «вы — судья») — для прогона; пусто — не ходил.</summary>
        public static string TookSeat { get; private set; } = "";

        private const string SeenKey = "sinbinder.court.seen";

        /// <summary>
        /// Видел ли игрок полный суд — хоть раз, хоть в прошлый запуск. Полный объясняет
        /// себя целиком (компас, весы, тринадцать судей); после него суды по делу идут
        /// коротко: приказ, голоса, вердикт. Иначе загрузка записи снова учила бы три минуты.
        /// </summary>
        public static bool Seen => Completed > 0 || Sinbinder.Core.Prefs.GetInt(SeenKey, 0) != 0;

        /// <summary>Какие голоса уже решали суд на глазах у игрока: новый — интереснее.</summary>
        private static readonly HashSet<string> Decided = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Rearm()
        {
            Sitting = false; Step = ""; Seated = 0; Outcome = null; Bench = ""; Spoken = 0;
            Held = 0; Completed = 0; LastDurationSeconds = -1f;
            Decided.Clear(); TookSeat = "";
            // Суд, оборванный сменой сцены (выход в меню посреди суда), запирал
            // все следующие до перезапуска игры: Sitting оставался true.
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= Unstick;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += Unstick;
        }

        private static void Unstick(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            Sitting = false;
            Step = "";
        }

        /// <summary>Где стоит зал: под сценой, куда не смотрит ни одна камера.</summary>
        private static readonly Vector3 Hall = new Vector3(0f, -400f, 0f);

        /// <summary>
        /// Судьи — все голоса души, тринадцать (автор, 05.11: «голосов очень
        /// мало», «суд выглядит как сбор секты»). Кого вопрос не задел — тот
        /// воздерживается, но за кафедрой сидит и слово говорит.
        /// </summary>
        private static readonly string[] Voices =
        {
            "Loyalty", "Fear", "Memory", "Morality", "Virtue", "Patience",
            "Greed", "Pride", "Wrath", "Envy", "Lust", "Gluttony", "Sloth",
        };

        /// <summary>Тише этого голос в суде — воздержался.</summary>
        private const float Audible = 2f;

        /// <summary>
        /// Зал — суд, а не круг у стола: кафедра дугой, за ней судьи в высоких
        /// креслах, перед ней — подсудимый за оградкой; на стене весы, над ними
        /// моральный компас.
        /// </summary>
        private const float BenchRadius = 3.6f;
        private const float BenchFrom = 156f, BenchTo = 24f;   // уже — на 16:10 крайние не уходят за край
        private const float DeskTop = 1.12f;
        private const float Dais = 0.18f;
        private const float WallZ = 4.9f;

        /// <summary>Общий план: из-за спины подсудимого — кафедра, весы, компас.</summary>
        private static readonly Vector3 OverviewFrom = new Vector3(0f, 2.6f, -4.4f);
        private static readonly Vector3 OverviewLook = new Vector3(0f, 3.1f, 3.5f);

        /// <summary>
        /// Угол общего плана. Узкий угол наездов (36°) под полосами брал только
        /// весы и головы судей: компас уходил за верх кадра (прогон 06.11).
        /// </summary>
        private const float WideFov = 50f;

        /// <summary>Насколько общий план подползает к кафедре: чуть, чтобы все тринадцать оставались в кадре.</summary>
        private const float OverviewPush = 0.07f;

        /// <summary>
        /// Первый кадр зала — снизу, из-за спины подсудимого, чуть слева: он мал,
        /// суд и стена над ним, окна и колонны уходят во тьму (автор, 06.11:
        /// «суду не хватает грандиозности, возвышенности, величественности»).
        /// Отсюда камера поднимается на общий план.
        /// </summary>
        private static readonly Vector3 RiseFrom = new Vector3(-1.3f, 0.35f, -5.6f);
        private static readonly Vector3 RiseLook = new Vector3(0.5f, 3.9f, 4.9f);
        private const float RiseFov = 56f, RiseHold = 3.0f, RiseSeconds = 4.5f;

        /// <summary>Высота зала: стена и колонны выше любого кадра — свод теряется во тьме.</summary>
        private const float HallHeight = 18f;

        /// <summary>Окна: низ — выше весов и голов судей, верх — за краем общего плана.</summary>
        private const float WindowFrom = 3.7f, WindowTall = 7.0f;

        /// <summary>
        /// Весы — то, что 05.11 было «компасом»: часы со стрелкой (автор: «идея
        /// с часами как признаком согласия или нет — гениально… назовём весами»).
        /// Слева — «за приказ» (там и сидят такие судьи), справа — «против».
        /// Стрелка — сумма сказанного.
        /// </summary>
        private static readonly Vector3 ScalesAt = new Vector3(0f, 2.95f, WallZ - 0.2f);
        private static readonly Vector3 ScalesFrom = new Vector3(0f, 2.85f, -0.6f);
        private const float MaxTilt = 70f;
        // Весы-коромысло: наклон — доля наклона прежней стрелки; ось выше середины; плечо, подвес, чаша.
        // Подвес 0,34, а не 0,40, и основание выше: в общем плане чаши ложились на подписи судей (w0711zd).
        private const float BeamGain = 22f / MaxTilt, BeamRise = 0.16f, BeamHalf = 0.58f, PanDrop = 0.34f, PanRadius = 0.19f;
        private static readonly Color SoulTone = new Color(0.74f, 0.88f, 1f);
        public static readonly Color ForOrderTone = new Color(0.95f, 0.76f, 0.30f);   // и малые весы над головой
        public static readonly Color AgainstTone = new Color(0.82f, 0.22f, 0.20f);

        /// <summary>
        /// Моральный компас — выше весов (автор, 05.11: «я говорил про моральный
        /// компас персонажа: добрый, нейтральный, злой. Компас можешь сделать
        /// выше весов»). Слева — добро, вверху — середина, справа — зло.
        /// </summary>
        private static readonly Vector3 CompassAt = new Vector3(0f, 4.45f, WallZ - 0.2f);
        private static readonly Vector3 CompassFrom = new Vector3(0f, 4.2f, -0.6f);
        public static readonly Color PiousTone = new Color(0.98f, 0.90f, 0.62f);
        public static readonly Color NeutralTone = new Color(0.55f, 0.56f, 0.62f);
        public static readonly Color ViciousTone = new Color(0.85f, 0.10f, 0.08f);

        /// <summary>Куда смотрит стрелка компаса: плюс — влево (добро), минус — вправо (зло).</summary>
        private static float MoralAngle(MoralType m)
            => m == MoralType.Pious ? 60f : m == MoralType.Vicious ? -60f : 0f;

        // Стрелки живут на зале: у них вес — идут к цели, чуть проскакивают, успокаиваются.
        private Transform _needle, _compass;
        private readonly List<(Transform end, Transform hang)> _hangers = new();
        private Transform _soul;
        private Vector3 _soulAt;
        private Material _panFor, _panAgainst;
        private float _angle, _swing, _aim;
        private float _cAngle, _cSwing, _cAim;

        // ──────────────────────────────────
        // Подписи (автор, 06.11: «чтобы даже самый незаинтересованный и глупый
        // пользователь понял и проникся AOS»): имя над каждым судьёй и его «за»,
        // стороны весов и компаса, счёт голосов — словами прямо в зале.
        // ──────────────────────────────────

        private sealed class Tag
        {
            public Vector3 At;
            /// <summary>Место на экране (доли), если подпись не привязана к залу.</summary>
            public Vector2? Fixed;
            public RectTransform Rect;
            public Text Text;
            public float Size;
            public bool Shown;
        }

        private readonly List<Tag> _tags = new List<Tag>();
        private Transform _tagLayer;
        private Font _font;

        private void Tags(UI.Letterbox box)
        {
            var root = new GameObject("Суд души — подписи", typeof(Canvas));
            root.transform.SetParent(transform, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var under = box != null ? box.GetComponentInParent<Canvas>() : null;
            // Под темнотой влёта (она — на ступень ниже полос): в черноте подписей нет.
            canvas.sortingOrder = under != null ? under.rootCanvas.sortingOrder - 2 : 89;
            _tagLayer = root.transform;
            var sample = box != null ? box.GetComponentInChildren<Text>(true) : null;
            _font = sample != null ? sample.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        private Tag AddTag(Vector3 at, string text, Color colour, float size, bool bold = false)
        {
            if (_tagLayer == null) return null;
            var go = new GameObject("Подпись", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(_tagLayer, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(420f, 80f);
            var tx = go.GetComponent<Text>();
            tx.font = _font;
            tx.text = text;
            tx.color = colour;
            tx.alignment = TextAnchor.MiddleCenter;
            tx.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            tx.horizontalOverflow = HorizontalWrapMode.Overflow;
            tx.verticalOverflow = VerticalWrapMode.Overflow;
            tx.supportRichText = true;
            tx.raycastTarget = false;
            tx.enabled = false;
            var edge = go.AddComponent<Outline>();
            edge.effectColor = new Color(0f, 0f, 0f, 0.9f);
            edge.effectDistance = new Vector2(1.6f, -1.6f);
            var tag = new Tag { At = at, Rect = rt, Text = tx, Size = size };
            _tags.Add(tag);
            return tag;
        }

        private static void Show(Tag tag, bool on = true) { if (tag != null) tag.Shown = on; }

        private void LateUpdate()
        {
            Face();
            if (_tags.Count == 0) return;
            var eye = Camera.main;
            if (eye == null) return;
            foreach (var t in _tags)
            {
                if (t.Rect == null) continue;
                Vector3 v = t.Fixed.HasValue ? new Vector3(t.Fixed.Value.x, t.Fixed.Value.y, 1f)
                                             : eye.WorldToViewportPoint(t.At);
                bool on = t.Shown && v.z > 0.3f;
                if (t.Text.enabled != on) t.Text.enabled = on;
                if (!on) continue;
                t.Rect.anchorMin = t.Rect.anchorMax = new Vector2(v.x, v.y);
                t.Rect.anchoredPosition = Vector2.zero;
                t.Text.fontSize = Mathf.Max(11, Mathf.RoundToInt(Screen.height * t.Size));
            }
        }

        private static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        /// <summary>Свечи суда: свет, его дальность, огонёк, место огонька, своё зерно шума.</summary>
        private readonly List<(Light light, float range, Transform flame, Vector3 at, float seed)> _candles = new();

        private void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            // Свечи дышат: свет то ближе, то дальше, огонёк чуть ходит. Силу света не трогаем —
            // её ведут слово судьи и вердикт (Flare, Settle).
            float now = Time.unscaledTime;
            foreach (var (light, range, flame, at, seed) in _candles)
            {
                if (light == null) continue;
                light.range = range * (1f + 0.22f * (Mathf.PerlinNoise(seed, now * 5.5f) - 0.5f));
                if (flame != null)
                    flame.localPosition = at + new Vector3(0.012f * (Mathf.PerlinNoise(seed + 9f, now * 3.2f) - 0.5f), 0f,
                                                           0.012f * (Mathf.PerlinNoise(seed + 19f, now * 3.2f) - 0.5f));
            }
            if (_needle != null)
            {
                _swing += ((_aim - _angle) * 28f - _swing * 6.5f) * dt;
                _angle += _swing * dt;
                _needle.localRotation = Quaternion.AngleAxis(_angle * BeamGain, Vector3.forward);
                Hang();
                Breathe(now);
            }
            if (_compass != null)
            {
                // Компас ищет своё, как настоящий: крутится, проскакивает, встаёт.
                _cSwing += ((_cAim - _cAngle) * 9f - _cSwing * 1.6f) * dt;
                _cAngle += _cSwing * dt;
                _compass.localRotation = Quaternion.AngleAxis(_cAngle, Vector3.forward);
            }
        }

        /// <summary>Наклон стрелки: плюс — влево, к «за приказ»; минус — вправо, к «против».</summary>
        private static float Tilt(float against, float reach) => -MaxTilt * Mathf.Clamp(against / reach, -1f, 1f);

        private sealed class Judge
        {
            public string Module;
            public float Obey;
            public float Rival;
            public float Net => Rival - Obey;
            public bool ForOrder => Net < 0f;
            public bool Abstains => Mathf.Abs(Net) < Audible;
            public string Title;
            public Vector3 Seat;
            public Light Fire;
            public Transform Flame;
            public MonoBehaviour Voice;
            /// <summary>Шарнир в поясе: поклон, кивок, откидывание — весь верх тела.</summary>
            public Transform Waist;
            public Animator[] Anims;
            /// <summary>Подпись над судьёй: имя, после слова — «за», «против», «воздерж.».</summary>
            public object Tag;
        }

        /// <summary>
        /// Реплика суда: строка на полосе и голос говорящего (то же бормотание, что
        /// у Каргана на наезде, — <see cref="Audio.VoiceGenerator"/>). Щелчок —
        /// дальше (<see cref="UI.Letterbox.Hold"/>).
        /// </summary>
        private static IEnumerator Line(UI.Letterbox box, MonoBehaviour speaker, string name, string words,
                                        float? hold = null)
        {
            box.Say(name, words);
            Spoken++;
            Debug.Log($"[СУД] {name}: {words}");
            // Суд говорит не спеша и до конца фразы: времени голосу — больше, чем у наезда.
            if (speaker != null && speaker.TryGetComponent<Audio.VoiceGenerator>(out var voice))
                voice.Babble(words, Mathf.Min(Herald.Hold(words) - 0.4f, words.Length / 40f * 1.6f + 0.4f));
            yield return UI.Letterbox.Hold(hold ?? (Herald.Hold(words) + 0.5f));
        }

        private static float GreetingSeconds(UI.Letterbox box, string words)
        {
            // Сохраняем время на чтение после печати и даём голосу закончить фразу.
            return Mathf.Max(2.3f, Mathf.Max(box.TypeSeconds(words) + 0.9f, 0.6f + words.Length / 24f));
        }

        /// <summary>
        /// Слово Бога Смерти — одно на суд, решение (автор, 07.11: «каждое его слово должно
        /// быть редким, чтобы иметь больший вес»). С 06.11 по 07.11 Смерть вела весь суд —
        /// голос прекрасен, но много слов его обесценили. Голос — <see cref="Audio.DeathVoice.Utter"/>,
        /// печать — в его темпе: Смерть не торопится. Щелчок — дальше, как у всех реплик.
        /// </summary>
        private static IEnumerator Death(UI.Letterbox box, string name, string words)
        {
            float pace = box.LettersPerSecond;
            box.LettersPerSecond = Audio.DeathVoice.Letters;
            box.Say(name, words);
            Spoken++;
            Debug.Log($"[СУД] {name}: {words}");
            float said = Audio.DeathVoice.Utter(words);
            yield return UI.Letterbox.Hold(Mathf.Max(Herald.Hold(words) + 0.5f, said + 0.8f));
            box.LettersPerSecond = pace;
        }

        /// <summary>
        /// Голос судьи: ниже человеческого, у каждого свой, — и под сводами, с эхом
        /// (автор, 06.11: «нужно переработать голоса — они раздражают»). Глубина —
        /// самим голосом (<see cref="Audio.VoiceGenerator.Depth"/>), а не высотой
        /// источника: та тянула и звук, и слоги налезали друг на друга.
        /// </summary>
        private static MonoBehaviour Throat(GameObject who, float depth)
        {
            var voice = who.AddComponent<Audio.VoiceGenerator>();
            voice.Depth = depth;
            var source = who.GetComponent<AudioSource>();
            if (source != null) { source.pitch = 1f; source.spatialBlend = 0f; source.ignoreListenerPause = true; }
            var echo = who.AddComponent<AudioReverbFilter>();
            echo.reverbPreset = AudioReverbPreset.User;
            echo.dryLevel = 0f;
            echo.room = -1100f;
            echo.roomHF = -600f;
            echo.decayTime = 2.2f;
            echo.decayHFRatio = 0.6f;
            echo.reflectionsLevel = -1600f;
            echo.reflectionsDelay = 0.02f;
            echo.reverbLevel = -700f;
            echo.reverbDelay = 0.03f;
            echo.diffusion = 100f;
            echo.density = 100f;
            return voice;
        }

        /// <summary>
        /// Голос судьи по его сути, а не по месту за кафедрой: Гнев резок, Страх, Зависть
        /// и Похоть — с придыханием, Уныние и Чревоугодие — глухо и медленно, Гордыня
        /// и Верность — низко, Страх частит, Терпение не спешит.
        ///
        /// 16.11 автор: «голоса слабо узнаваемые». Тринадцать голосов стояли в узком коридоре —
        /// глубина 0,72–1,12 (85–130 Гц), темп 0,85–1,35, дрожь у всех одна. Развёл шире, по
        /// трём осям сразу: высота (Страх и Похоть — высоко, Уныние и Гордыня — у самого низа),
        /// темп (Страх частит вдвое против Уныния) и дрожь (Страх и Память дрожат, Гордыня
        /// и Верность говорят ровно, как по линейке).
        /// </summary>
        public static (float depth, Audio.VoiceGenerator.VoiceType kind, float tempo, float wobble) Cast(string module)
        {
            const Audio.VoiceGenerator.VoiceType Even = Audio.VoiceGenerator.VoiceType.Square,
                                                 Breath = Audio.VoiceGenerator.VoiceType.Sine,
                                                 Dull = Audio.VoiceGenerator.VoiceType.Triangle,
                                                 Sharp = Audio.VoiceGenerator.VoiceType.Sawtooth;
            switch (module)
            {
                case "Loyalty":  return (0.86f, Even,   1.00f, 0.10f);   // твёрдо и ровно
                case "Fear":     return (1.42f, Breath, 0.70f, 1.60f);   // высоко, часто, дрожит
                case "Memory":   return (0.92f, Breath, 1.25f, 0.90f);   // старческий шёпот, с дрожью
                case "Morality": return (1.00f, Even,   1.10f, 0.25f);   // наставник
                case "Virtue":   return (1.18f, Even,   1.00f, 0.35f);   // светлый
                case "Patience": return (0.84f, Dull,   1.45f, 0.15f);   // не спешит
                case "Greed":    return (1.10f, Sharp,  0.82f, 0.45f);   // торопливый, с прищуром
                case "Pride":    return (0.66f, Even,   1.25f, 0.05f);   // низко, свысока, ровно
                case "Wrath":    return (0.76f, Sharp,  0.80f, 0.60f);   // резко, отрывисто
                case "Envy":     return (1.24f, Breath, 0.95f, 0.70f);   // шипит
                case "Lust":     return (1.32f, Breath, 1.15f, 0.50f);   // мягко, с придыханием
                case "Gluttony": return (0.72f, Dull,   1.30f, 0.40f);   // глухо, сыто
                case "Sloth":    return (0.62f, Dull,   1.60f, 0.20f);   // у самого низа, тянет
                default:         return (0.90f, Even,   1.00f, 0.30f);
            }
        }

        /// <summary>
        /// Кто он такой — одной строкой. Имя — то, что видно на панели воина
        /// (у щедрого голосует щедрость, а не жадность), роль — по стороне шкалы.
        /// </summary>
        private static string Introduce(Judge j, Warrior w)
        {
            bool virtue = w.Soul != null && IsVirtue(j.Module, w.Soul);
            switch (j.Module)
            {
                case "Loyalty":  return Loc.F("Я — {0}. Я слышу владыку.", j.Title);
                case "Memory":   return Loc.F("Я — {0}. Я помню всё, что было.", j.Title);
                case "Fear":     return Loc.F("Я — {0}. Я берегу жизнь.", j.Title);
                case "Morality": return Loc.F("Я — {0}. Я знаю, что хорошо и что дурно.", j.Title);
                case "Virtue":   return Loc.F("Я — {0}. Я не прохожу мимо чужой беды.", j.Title);
                case "Patience": return Loc.F("Я — {0}. Я умею ждать.", j.Title);
                case "Wrath":    return virtue ? Loc.F("Я — {0}. Я гашу вспышки.", j.Title) : Loc.F("Я — {0}. Я не прощаю обид.", j.Title);
                case "Pride":    return virtue ? Loc.F("Я — {0}. Я знаю своё место.", j.Title) : Loc.F("Я — {0}. Я не склоняю головы.", j.Title);
                case "Greed":    return virtue ? Loc.F("Я — {0}. Я отдаю, не считая.", j.Title) : Loc.F("Я — {0}. Я считаю, что нам достанется.", j.Title);
                case "Envy":     return virtue ? Loc.F("Я — {0}. Я радуюсь чужому.", j.Title) : Loc.F("Я — {0}. Я вижу, у кого больше.", j.Title);
                case "Lust":     return virtue ? Loc.F("Я — {0}. Я никого не держу.", j.Title) : Loc.F("Я — {0}. Я держусь за тех, кто рядом.", j.Title);
                case "Gluttony": return virtue ? Loc.F("Я — {0}. Мне хватает малого.", j.Title) : Loc.F("Я — {0}. Мне всегда мало.", j.Title);
                case "Sloth":    return virtue ? Loc.F("Я — {0}. Я не бросаю дела.", j.Title) : Loc.F("Я — {0}. Я берегу силы.", j.Title);
                default:         return Loc.F("Я — {0}.", j.Title);
            }
        }

        // ──────────────────────────────────
        // Суд
        // ──────────────────────────────────

        /// <summary>
        /// Провести суд над решением <paramref name="d"/>, принятым в положении
        /// <paramref name="c"/>. Зовёт тот, кто ведёт миг (сон), — и ждёт конца:
        /// мир стоит, пока суд идёт.
        /// </summary>
        /// <summary>Пауза суда; сцену пропускают (Esc, Letterbox.SkipAll) — без паузы.</summary>
        /// <summary>
        /// Суд «вы — судья» (замысел автора, docs/68): тьма, свет — только над вашим местом,
        /// судьи уже стоят, огни их голосов горят. Игрок сам (W, A, S, D) идёт к месту своего
        /// приказа и встаёт на него — телом понимает, что его приказ — один голос из многих.
        /// С 26.11 место — кафедра Верности (автор: «он должен занимать место верности»): приказ
        /// владыки звучит в душе её голосом. Фигура — судейская, глаза цвета Верности; у кафедры —
        /// короткая тьма, и из неё вы уже судья Верности. Сам суд дальше прежний. Только первый суд;
        /// фигура дойдёт сама лишь по пропуску полос (Esc) или если 20 с не нажата ни одна клавиша хода.
        /// </summary>
        /// <summary>Куда идёт фигура игрока в первом суде (рука проверок, Editor/CourtHands).</summary>
        public static Vector3 WalkTarget { get; private set; }
        /// <summary>Прогон ведёт фигуру клавишами сам (Editor/CourtHands), а не игра за него.</summary>
        public static bool HandsOn;

        private static IEnumerator TakeSeat(SoulCourt host, Dialogue.DialogueCameraController camera, UI.Letterbox box,
                                            Fader fader, Transform hall, List<Judge> judges, float volume, string court,
                                            Vector3 look, Vector3 overview)
        {
            Step = "walk";
            TookSeat = "";
            const float Pace = 1.5f;
            // Место — Верности (автор, 26.11: «Греховод почему-то занимает особое место, а не одного из голосов
            // (вероятно, он должен занимать место верности)»): приказ владыки звучит в душе её голосом. До 26.11
            // было своё место с краю; теперь игрок встаёт за кафедру Верности, и дальше суд идёт с ним на ней.
            var loyal = judges.Find(j => j.Module == "Loyalty") ?? judges[0];
            Vector3 seat = loyal.Seat;
            Vector3 dir = Flat(seat - Hall);
            var face = Quaternion.LookRotation(-dir);
            Vector3 front = InHall(seat - dir * 1.05f);   // перед кафедрой — сюда ведут клавиши
            WalkTarget = front;
            // Судья Верности ждёт вас: кресло пусто, пока не дойдёте.
            Transform judgeBody = loyal.Waist != null && loyal.Waist.childCount > 0 ? loyal.Waist.GetChild(0) : null;
            if (judgeBody != null) judgeBody.gameObject.SetActive(false);
            var spot = new GameObject("Свет над местом приказа").AddComponent<Light>();
            spot.transform.SetParent(hall, false);
            spot.transform.position = seat + Vector3.up * 4.6f;
            spot.transform.rotation = Quaternion.LookRotation(Vector3.down);
            spot.type = LightType.Spot;
            spot.spotAngle = 34f;
            spot.innerSpotAngle = 16f;
            spot.range = 7f;
            spot.intensity = 6f;
            spot.color = new Color(1f, 0.86f, 0.62f);
            spot.shadows = LightShadows.None;
            _seatSpot = spot;
            // Сам свет должно быть видно, как луч подсудимого: тёплый столб с высоты (кадр 19.11 —
            // без него место терялось во тьме на общем плане).
            var shader = Application.isPlaying ? Shader.Find("Universal Render Pipeline/Particles/Unlit") : null;
            if (shader != null)
            {
                _seatBeam = BeamMesh(hall, seat + Vector3.up * 5.4f, seat + Vector3.up * Dais, "Луч над местом приказа",
                                     shader, 0.2f, 0.52f, out _);
                _seatBeam.SetColor("_BaseColor", new Color(1f, 0.80f, 0.52f, 0.11f));
            }
            var tag = host.AddTag(seat + Vector3.up * (Dais + 2.55f), Loc.T("Ваш приказ"), ForOrderTone, 0.024f, true);
            Show(tag);

            // Вы — из глубины зала, за спиной подсудимого. Ряса и глаза — как у судьи Верности: на месте вы им и станете.
            Vector3 start = Hall + new Vector3(-0.9f, 0f, -3.4f);
            Vector3 heading = Flat(front - start), right = Vector3.Cross(Vector3.up, heading);
            var me = new GameObject("Вы").transform;
            me.SetParent(hall, false);
            me.SetPositionAndRotation(start, Quaternion.LookRotation(heading));
            var body = SinbinderPlayer.Judge(me, Glow(loyal.Module) * (loyal.Abstains ? 0.55f : 1f));
            var anims = body != null ? body.GetComponentsInChildren<Animator>() : new Animator[0];
            foreach (var an in anims) an.updateMode = AnimatorUpdateMode.UnscaledTime;
            string pose = "";
            void Pose(string state)
            {
                if (pose == state) return;
                pose = state;
                int hash = Animator.StringToHash(state);
                foreach (var an in anims)
                    if (an != null && an.runtimeAnimatorController != null && an.HasState(0, hash)) an.CrossFade(hash, 0.15f, 0);
            }
            Pose(BodyMotion.Idle);
            // Во тьме зала себя должно быть видно: тусклый свет идёт с вами.
            var own = new GameObject("Свет над вами").AddComponent<Light>();
            own.transform.SetParent(me, false);
            own.transform.localPosition = new Vector3(0f, 2.3f, -0.6f);
            own.type = LightType.Point;
            own.range = 3.2f;
            own.intensity = 1.1f;
            own.color = new Color(1f, 0.82f, 0.62f);
            own.shadows = LightShadows.None;

            // Камера — за правым плечом и выше головы, курс — на место: W всегда ведёт к нему.
            // Прямо за спиной фигура сама заслоняла цель (кадр 19.11); со сдвигом место видно справа от неё.
            Vector3 Eye(Vector3 at) => at - heading * 2.7f + right * 0.85f + Vector3.up * 2.2f;
            Vector3 Aim(Vector3 at) => at + heading * 2.6f + right * 0.3f + Vector3.up * 0.7f;
            Vector3 follow = start;
            camera.Crane(Aim(follow), Eye(follow), WideFov, Aim(follow), Eye(follow), WideFov, 999f, 0.1f, 0f, 0f);
            yield return new WaitForSecondsRealtime(0.35f);
            Toll(hall, 0.62f, 0.5f);
            yield return fader.To(0f, 1.2f);
            host.StartCoroutine(Line(box, host, court,
                Loc.T("Ваш приказ — тоже голос в этом суде. Его место — в свете. Займите его: W, A, S, D."), 12f));

            // Ведёт игрок (автор, 26.11: «хоть и есть подсказка WASD, никуда пойти нельзя и идёт суд»): до 26.11
            // игра брала фигуру через 6 с без шагов — пока игрок читал строку и искал свет, фигура уходила сама.
            // Теперь сама — только по пропуску (Esc) или если за 20 с не нажато ни одной клавиши хода.
            float t0 = Time.unscaledTime;
            bool moved = false;
            bool led = Application.isBatchMode && !HandsOn;   // прогон без руки ведёт фигуру сам
            while (true)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                Vector3 at = me.position, to = front - at;
                to.y = 0f;
                if (to.magnitude < 0.3f) break;
                Vector3 move = Vector3.zero;
                if (!led)
                {
                    if (Sinbinder.Core.Controls.Held(Sinbinder.Core.Act.Forward) || Input.GetKey(KeyCode.UpArrow)) move += heading;
                    if (Sinbinder.Core.Controls.Held(Sinbinder.Core.Act.Back) || Input.GetKey(KeyCode.DownArrow)) move -= heading;
                    if (Sinbinder.Core.Controls.Held(Sinbinder.Core.Act.Right) || Input.GetKey(KeyCode.RightArrow)) move += right;
                    if (Sinbinder.Core.Controls.Held(Sinbinder.Core.Act.Left) || Input.GetKey(KeyCode.LeftArrow)) move -= right;
                    if (move.sqrMagnitude > 0f) moved = true;
                    if (UI.Letterbox.Skipping || (!moved && Time.unscaledTime - t0 > 20f)) led = true;
                }
                if (led) move = to;
                if (move.sqrMagnitude > 1e-4f)
                {
                    move.Normalize();
                    me.position = InHall(at + move * Mathf.Min(Pace * dt, led ? to.magnitude : 1f));
                    me.rotation = Quaternion.Slerp(me.rotation, Quaternion.LookRotation(move), 1f - Mathf.Exp(-10f * dt));
                    Pose(BodyMotion.Walk);
                }
                else Pose(BodyMotion.Idle);
                follow = Vector3.Lerp(follow, me.position, 1f - Mathf.Exp(-5f * dt));
                camera.Crane(Aim(follow), Eye(follow), WideFov, Aim(follow), Eye(follow), WideFov, 999f, 0.1f, 0f, 0f);
                yield return null;
            }

            // У кафедры: лицом к месту — и короткая тьма. Кафедры стоят плечом к плечу, обойти не по чему;
            // из тьмы вы уже за кафедрой Верности, лицом к подсудимому, как все судьи.
            Pose(BodyMotion.Idle);
            var turn = me.rotation;
            var toSeat = Quaternion.LookRotation(dir);
            for (float t = 0f; t < 0.3f; t += Time.unscaledDeltaTime)
            {
                me.rotation = Quaternion.Slerp(turn, toSeat, Mathf.SmoothStep(0f, 1f, t / 0.3f));
                yield return null;
            }
            yield return fader.To(1f, 0.25f);
            Vector3 last = me.position;
            Destroy(me.gameObject);
            if (judgeBody != null) judgeBody.gameObject.SetActive(true);
            if (loyal.Fire != null) loyal.Fire.intensity = 1.0f;
            Show(tag, false);
            follow = last;
            camera.Crane(Aim(follow), Eye(follow), WideFov, Aim(follow), Eye(follow), WideFov, 999f, 0.1f, 0f, 0f);
            yield return fader.To(0f, 0.35f);
            TookSeat = (led ? "довела игра" : "сам") + $" за {Time.unscaledTime - t0:F1} с, место — {loyal.Title}, громкость приказа {volume:F2}";
            Debug.Log($"[СУД] место приказа заняли: {TookSeat}");

            // Встали — камера поднимается на общий план, дальше привычный суд.
            yield return Beat(0.5f);
            var eye = Camera.main;
            Vector3 eyeAt = eye != null ? eye.transform.position : Eye(follow);
            Vector3 aimAt = eye != null ? eyeAt + eye.transform.forward * 4f : Aim(follow);
            camera.Crane(aimAt, eyeAt, WideFov, look, overview, WideFov, 0.2f, RiseSeconds * 0.8f, 20f, OverviewPush);
            host.StartCoroutine(SunbeamFade(0.6f, RiseSeconds * 0.7f));
            spot.intensity = 4f;
            yield return Beat(0.2f + RiseSeconds * 0.8f);
        }

        /// <summary>Пол зала для идущего к месту: к судьям не подняться, сквозь скамью подсудимого и аналой не пройти.</summary>
        private static Vector3 InHall(Vector3 p)
        {
            Vector3 d = p - Hall;
            d.y = 0f;
            d.x = Mathf.Clamp(d.x, -4.4f, 4.4f);
            d.z = Mathf.Clamp(d.z, -4.8f, 3.0f);
            if (d.z > -1f && d.magnitude > 3.2f) d = d.normalized * 3.2f;
            d = Outside(d, Vector2.zero, new Vector2(0.8f, 0.75f));                    // скамья подсудимого
            d = Outside(d, new Vector2(0f, 1.45f), new Vector2(0.42f, 0.36f));          // аналой с приказом
            return Hall + d;
        }

        private static Vector3 Outside(Vector3 d, Vector2 centre, Vector2 half)
        {
            float x = d.x - centre.x, z = d.z - centre.y;
            if (Mathf.Abs(x) >= half.x || Mathf.Abs(z) >= half.y) return d;
            if (half.x - Mathf.Abs(x) < half.y - Mathf.Abs(z)) d.x = centre.x + (x < 0f ? -half.x : half.x);
            else d.z = centre.y + (z < 0f ? -half.y : half.y);
            return d;
        }

        private static IEnumerator Beat(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!UI.Letterbox.Skipping && Time.realtimeSinceStartup < end) yield return null;
        }

        public static IEnumerator Convene(Warrior w, Decision d, DecisionContext c,
            CommandKind? given = null, bool? brief = null,
            IReadOnlyList<Vote> originalVotes = null,
            bool compelledByWhisper = false,
            bool force = false,
            bool historicalOrder = false)
        {
            // Player choice controls only AUTOMATIC court calls. The first
            // instructional trial and intentional U / Shift+U review still work.
            if (w == null || c == null || Sitting || (!Preferences.Court && !force)) yield break;

            // Сон, открытый из лагеря (меню паузы): Managers лагеря переживает
            // смену сцен, а Managers сна гибнет как двойник — и Instance мог
            // остаться на погибшем. Сборка 05.11 так молча пропустила суд.
            var camera = Dialogue.DialogueCameraController.Instance;
            if (camera == null) camera = Object.FindFirstObjectByType<Dialogue.DialogueCameraController>();
            var box = UI.Letterbox.Instance;
            if (box == null) box = Object.FindFirstObjectByType<UI.Letterbox>(FindObjectsInactive.Include);
            var eye = Camera.main;
            if (camera == null || box == null || eye == null)
            {
                Debug.LogWarning($"[СУД] не собрался: камера наезда {(camera != null)}, полосы {(box != null)}, главная камера {(eye != null)}");
                yield break;
            }

            // Real elapsed time, including animations, pauses, and player walking.
            // This is measured in Unity, never inferred from scripted line counts.
            float startedAt = Time.realtimeSinceStartup;
            Sitting = true;
            Step = "enter";
            bool shortly = brief ?? Seen;
            Brief = shortly;
            Held++;

            // Чужой наезд (перебранка перед боем) должен кончиться сам: уходя,
            // он возвращает камеру в мир — прогон 05.11 так выбросило из зала.
            yield return camera.WaitUntilFree(15f);

            var pause = GamePauseController.Instance;
            int mine = -1;
            if (pause != null && !pause.IsPaused) { pause.Pause(); mine = pause.Stamp; }

            // Причина «от противного» — даже если в этой сцене её не взвешивали.
            // When reviewing an earlier decision, counterfactual causes
            // must not be reweighed against current morale/equipment.
            // The original vote and original cause are authoritative.
            if (originalVotes == null && !d.Weighed &&
                (d.RefusedCommand || (d.Hesitated && c.HasCommand)))
                new BehaviourResolver().Weigh(w, c, ref d);

            // The original AOS verdict is passed BY VALUE. Normalize only this
            // Court's copy of the refusal flag against the original command
            // and chosen action; never rewrite stored votes or counterfactuals.
            bool recordedRefusal = d.RefusedCommand;
            var verdict = Verdict(d, c);
            if (c.HasCommand && !d.Hesitated)
                d.RefusedCommand = verdict == SoulCourtVerdictKind.Refused;
            if (c.HasCommand && !d.Hesitated && recordedRefusal != d.RefusedCommand)
            {
                // A cause weighed for the opposite classification is not
                // evidence for this one. Invalidate only the Court's struct copy.
                d.Weighed = false;
                Debug.LogWarning($"[СУД QA] Флаг и действие расходились: action={d.Action}, "
                    + $"command={c.CommandType}, recorded={recordedRefusal}, actual={verdict}");
            }
            Outcome = verdict == SoulCourtVerdictKind.Hesitated ? "hesitated"
                : verdict == SoulCourtVerdictKind.Refused ? "refused"
                : verdict == SoulCourtVerdictKind.IndependentMatch ? "independent_match" : "obeyed";
            bool independent = verdict == SoulCourtVerdictKind.IndependentMatch;
            CommandKind orderKind = given ?? (System.Enum.TryParse(c.CommandType, out CommandKind recorded)
                ? recorded : CommandKind.None);
            var rival = Rival(d);
            var judges = Seat(w, c, rival, out float total, originalVotes);
            Seated = judges.Count;
            var voting = judges.FindAll(j => !j.Abstains);
            var decisive = Loudest(judges, d.RefusedCommand || d.Hesitated || independent);
            if (decisive != null) Decided.Add(decisive);
            Bench = string.Join(", ", voting.ConvertAll(j => $"{j.Module} {(j.ForOrder ? "+" : "-")} {Mathf.Abs(j.Net):F0}"));
            Debug.Log($"[СУД] {w.DisplayName}: {Outcome}; против приказа — {rival}; голосуют: {Bench}; "
                    + $"воздержались: {string.Join(", ", judges.FindAll(j => j.Abstains).ConvertAll(j => j.Module))}");

            var moral = w.Soul != null ? w.Soul.Moral : MoralType.Neutral;
            var hall = Build(judges, w.Shell, out var host, out var orderFire, out var orderFlame);

            // 1. Отказ — на поле, лицом к воину.
            camera.SaveCameraPosition();
            yield return camera.FocusOn(w.transform);
            box.Say(null, historicalOrder
                ? Loc.T("Прошлый приказ") + "\n" + Headline(w, verdict)
                : Headline(w, verdict));
            Spoken++;
            yield return UI.Letterbox.Hold(2.8f);

            // 2. Влёт в голову: к лицу — и в темноту.
            Step = "dive";
            var fader = Fader.Make(box);
            host.Tags(box);
            Color Bright(Color c) => Color.Lerp(c, Color.white, 0.35f);
            for (int i = 0; i < judges.Count; i++)
            {
                var j = judges[i];
                // Через одного — выше: имена соседей на общем плане не налезают друг на друга.
                j.Tag = host.AddTag(j.Seat + Vector3.up * (Dais + 1.98f + (i % 2) * 0.26f), j.Title, Bright(Glow(j.Module)), 0.021f);
            }
            var accusedTag = host.AddTag(Hall + Vector3.up * 2.0f,
                Loc.Name(w.DisplayName) + "\n<color=#B8B0A0>" + Loc.T("подсудимый") + "</color>", new Color(1f, 0.95f, 0.85f), 0.022f, true);
            // Подписи — у чаш, а не у середины: «за приказ» у левой, «против» у правой.
            var forTag = host.AddTag(Hall + ScalesAt + new Vector3(-1.2f, BeamRise - PanDrop + 0.02f, -0.15f), Loc.T("ЗА ПРИКАЗ"), ForOrderTone, 0.026f, true);
            var againstTag = host.AddTag(Hall + ScalesAt + new Vector3(1.2f, BeamRise - PanDrop + 0.02f, -0.15f),
                independent ? Loc.T("СВОЙ ВЫБОР") : Loc.T("ПРОТИВ"), AgainstTone, 0.026f, true);
            // Счёт — внизу кадра, над подсудимым: у весов ему тесно между головами судей и компасом.
            var tally = host.AddTag(Vector3.zero, "", new Color(0.95f, 0.93f, 0.88f), 0.024f, true);
            if (tally != null) tally.Fixed = new Vector2(0.5f, 0.21f);
            var goodTag = host.AddTag(Hall + CompassAt + new Vector3(-1.02f, 0.42f, -0.15f), Loc.T("ДОБРО"), PiousTone, 0.024f, true);
            var midTag = host.AddTag(Hall + CompassAt + new Vector3(0f, 0.9f, -0.15f), Loc.T("СЕРЕДИНА"), Color.Lerp(NeutralTone, Color.white, 0.3f), 0.024f, true);
            var evilTag = host.AddTag(Hall + CompassAt + new Vector3(1.02f, 0.42f, -0.15f), Loc.T("ЗЛО"), ViciousTone, 0.024f, true);
            Vector3 head = Head(w);
            Vector3 back = eye.transform.position - head;
            back = back.sqrMagnitude < 0.01f ? -w.transform.forward : back.normalized;
            host.StartCoroutine(fader.Dive(eye, head, 0.75f));
            yield return camera.FocusOnPoint(head, head + back * 0.22f, null, push: 0.6f);
            yield return fader.To(1f, 0.2f);

            // 3. Зал: свет мира гаснет. Сначала — снизу, из-за спины подсудимого: он мал,
            // суд над ним, колонны и окна уходят во тьму, луч с высоты — на него; бьёт
            // колокол. Потом камера поднимается на общий план, луч гаснет.
            Step = "rise";
            box.Say(null, "");   // строка поля («…исполнил приказ») в зал не идёт: первый кадр — без слов
            var world = Darkness.Fall(eye);
            // Своя тема зала (Tools/music/court.py): тема Владыки на весах — с ми и с нотой
            // отказа, без разрешения. Тема места уходит и вернётся на выходе.
            var before = Audio.Music.Current;
            Audio.Music.Play(Audio.Track.Court, 2.5f);
            Vector3 overview = Hall + OverviewFrom, look = Hall + OverviewLook;
            string court = Loc.T("Суд души");
            _seatFire = null; _seatSpot = null; _seatFlame = null; _seatBeam = null;
            if (!shortly && Preferences.CourtWalk)
                yield return TakeSeat(host, camera, box, fader, hall.transform, judges, c.CommandVolume, court, look, overview);
            else
            {
                camera.Crane(Hall + RiseLook, Hall + RiseFrom, RiseFov, look, overview, WideFov,
                             RiseHold, RiseSeconds, 20f, OverviewPush);
                host.StartCoroutine(SunbeamFade(RiseHold + 0.4f, RiseSeconds * 0.7f));
                yield return new WaitForSecondsRealtime(0.35f);
                Toll(hall.transform, 0.62f, 0.5f);
                yield return fader.To(0f, 1.6f);
                yield return Beat(RiseHold + 0.5f - 0.35f - 1.6f);
            }
            Step = "hall";

            var spot = Spotlight(host.transform);
            if (shortly)
            {
                // Не первый суд (автор, 06.11: «показывать чаще, но по делу»): что значат
                // компас и весы, игрок уже слышал. Все на местах, подписи видны, суд
                // называет приказ и отказ — и сразу слово судьям.
                Show(accusedTag);
                Show(goodTag); Show(midTag); Show(evilTag);
                Show(forTag); Show(againstTag);
                foreach (var j in judges) Show(j.Tag as Tag);
                host._cSwing = 180f;
                host._cAim = MoralAngle(moral);
                yield return Line(box, host, court, Summon(w, verdict, orderKind));
                goto Stances;
            }

            // Первый суд объясняет себя сам: кто судьи, кто перед ними, что значат
            // компас, весы и огонь.
            Show(accusedTag);
            yield return Line(box, host, court, Opening(w, verdict));

            // Компас — кто он по натуре: крутится и встаёт на своё.
            Step = "compass";
            Show(goodTag); Show(midTag); Show(evilTag);
            host._cSwing = 540f;
            host._cAim = MoralAngle(moral);
            host.StartCoroutine(camera.FocusOnPoint(Hall + CompassAt, Hall + CompassFrom, null, push: 12f));
            yield return Line(box, host, court, CompassWords(w, moral));

            // Весы — как он поступит сейчас.
            Step = "scales";
            Show(forTag); Show(againstTag);
            host.StartCoroutine(camera.FocusOnPoint(Hall + ScalesAt, Hall + ScalesFrom, null, push: 12f));
            yield return Line(box, host, court, independent
                ? Loc.T("Ниже — весы. Слева — голоса за приказ, справа — за свой выбор.")
                : Loc.T("Ниже — весы. Слева — голоса за приказ, справа — против."));

            Step = "hall";
            host.StartCoroutine(camera.FocusOnPoint(look, overview, null, push: 20f, fov: WideFov, reach: OverviewPush));
            yield return Line(box, host, court,
                Loc.F("Перед судом — приказ владыки: «{0}». Судьи, встаньте и назовитесь.", OrderWords(orderKind)));

            // 4. Знакомство (автор, 05.11: «сначала познакомить с персонажами,
            // чтобы при знакомстве проиграли приветственные анимации, желательно
            // разные»): слева направо, каждый — крупно, под светом, своим жестом.
            foreach (var j in judges)
            {
                Step = "judge";
                string greeting = Introduce(j, w);
                float hold = GreetingSeconds(box, greeting);
                Vector3 dir = Flat(j.Seat - Hall);
                host.StartCoroutine(camera.FocusOnPoint(j.Seat + Vector3.up * (Dais + 1.35f),
                    j.Seat - dir * 1.25f + Vector3.up * (Dais + 1.55f), null, push: 9f));
                host.StartCoroutine(SpotOn(spot, j));
                host.StartCoroutine(Greet(j, hold));
                Show(j.Tag as Tag);
                yield return Line(box, j.Voice, j.Title, greeting, hold);
            }

            // 5. Слово каждого (автор: «а после каждый высказался»): тише — первыми,
            // громче — последними. Каждое «за» и «против» качает весы.
            Step = "stance";
            host.StartCoroutine(camera.FocusOnPoint(look, overview, null, push: 20f, fov: WideFov, reach: OverviewPush));
            yield return Line(box, host, court, Loc.T("Судьи, ваше слово. Тише — первыми, громче — последними. Чем сильнее голос, тем ярче его свеча и тем дальше качнутся весы."));

            Stances:
            Step = "stance";

            var order = new List<Judge>(judges);
            order.Sort((a, b) => Mathf.Abs(a.Net).CompareTo(Mathf.Abs(b.Net)));
            float loudest = 1f, running = 0f, reach = Mathf.Abs(total);
            foreach (var j in order)
            {
                loudest = Mathf.Max(loudest, Mathf.Abs(j.Net));
                running += j.Net;
                reach = Mathf.Max(reach, Mathf.Abs(running));
            }
            reach = Mathf.Max(1f, reach * 1.1f);
            running = 0f;
            int ayes = 0, nays = 0, quiet = 0;
            Show(accusedTag, false);
            void Count()
            {
                if (tally == null) return;
                tally.Text.text = independent
                    ? Loc.F("за приказ — {0}    за свой выбор — {1}    воздержались — {2}", ayes, nays, quiet)
                    : Loc.F("за — {0}    против — {1}    воздержались — {2}", ayes, nays, quiet);
            }
            Count();
            Show(tally);

            // Воздержавшиеся — быстрым кругом (прогон 06.11: одиннадцать «мне нечего
            // сказать» подряд — две минуты скуки). Каждый встаёт в свет, кивает
            // и одной строкой говорит, почему молчит; его подпись становится «воздерж.».
            // В коротком суде — разом, молча: подписи «воздерж.» и кивок.
            if (shortly)
                foreach (var j in order.FindAll(x => x.Abstains))
                {
                    host.StartCoroutine(Nod(j));
                    quiet++;
                    if (j.Tag is Tag quietTag)
                        quietTag.Text.text = j.Title + "\n" + $"<color=#{Hex(NeutralTone)}>{Loc.T("воздерж.")}</color>";
                }
            Count();

            // Полный суд (обучение) представляет и молчащих: что значит «воздержался» —
            // и почему каждый из них молчит (автор, 06.11).
            if (!shortly && order.Exists(x => x.Abstains))
                yield return Line(box, host, court, Loc.T("Кого вопрос не задел, тот воздерживается: весы он не качает."));

            foreach (var j in order.FindAll(x => x.Abstains && !shortly))
            {
                host.StartCoroutine(SpotOn(spot, j));
                host.StartCoroutine(Nod(j));
                quiet++;
                Count();
                if (j.Tag is Tag quietTag)
                    quietTag.Text.text = j.Title + "\n" + $"<color=#{Hex(NeutralTone)}>{Loc.T("воздерж.")}</color>";
                string idle = SoulCourtReasons.Idle(j.Module, w);
                box.Say(j.Title, idle);
                Spoken++;
                Debug.Log($"[СУД] {j.Title}: воздерживается — {idle}");
                if (j.Voice != null && j.Voice.TryGetComponent<Audio.VoiceGenerator>(out var murmur))
                    murmur.Babble(idle, 1.2f);
                yield return UI.Letterbox.Hold(Mathf.Max(2f, box.TypeSeconds(idle) + 0.6f));
            }

            foreach (var j in order.FindAll(x => !x.Abstains))
            {
                // Камера с общего плана чуть поворачивает к говорящему: весы — в кадре.
                host.StartCoroutine(camera.FocusOnPoint(Vector3.Lerp(look, j.Seat + Vector3.up * 1.6f, 0.3f),
                                                        overview, null, push: 14f, fov: WideFov, reach: OverviewPush));
                host.StartCoroutine(SpotOn(spot, j));
                host.StartCoroutine(Flare(j, Mathf.Abs(j.Net) / loudest));
                Play(j, j.Abstains ? "Idle" : "Talk");
                running += j.Net;
                host._aim = Tilt(running, reach);
                // «Поэтому» — связь причины с голосом (автор 06.11: «при чём тут тот или иной судья»).
                string stance = j.Abstains ? Loc.T("Воздерживаюсь.")
                              : j.ForOrder ? Loc.T("Поэтому я — за приказ.")
                              : independent ? Loc.T("Поэтому я — за свой выбор.") : Loc.T("Поэтому я — против.");
                if (j.ForOrder) ayes++; else nays++;
                Count();
                if (j.Tag is Tag tag)
                {
                    string alternative = independent ? Loc.T("за свой выбор") : Loc.T("против");
                    string mark = j.Abstains ? $"<color=#{Hex(NeutralTone)}>{Loc.T("воздерж.")}</color>"
                                : j.ForOrder ? $"<color=#{Hex(ForOrderTone)}>{Loc.T("за")}</color>"
                                             : $"<color=#{Hex(AgainstTone)}>{alternative}</color>";
                    tag.Text.text = j.Title + "\n" + mark;
                }
                yield return Line(box, j.Voice, j.Title, Words(j, rival, c, w) + " " + stance);
                Play(j, "Idle");
            }

            // 6. Вердикт: весы встают по решению, сильная сторона разгорается,
            // слабая никнет, свеча приказа гаснет — или вспыхивает.
            Step = "verdict";
            Toll(hall.transform, 0.5f, 0.55f);   // ниже первого: решено
            host.StartCoroutine(SpotOff(spot));
            host.StartCoroutine(camera.FocusOnPoint(look, overview, null, push: 20f, fov: WideFov, reach: OverviewPush));
            bool orderLost = d.RefusedCommand || d.Hesitated || independent;
            host._aim = Final(d, total, reach, independent);
            if (!d.Hesitated)
                foreach (var j in voting) host.StartCoroutine(Settle(j, orderLost ? !j.ForOrder : j.ForOrder));
            if (orderFire != null)
                host.StartCoroutine(orderLost ? Die(orderFire, orderFlame) : Blaze(orderFire));
            // Ваше место гаснет вместе со свечой приказа, когда этот голос не победил.
            if (_seatFire != null)
                host.StartCoroutine(orderLost ? Die(_seatFire, _seatFlame) : Blaze(_seatFire));
            if (orderLost && _seatSpot != null)
                host.StartCoroutine(Die(_seatSpot, null));
            if (orderLost && _seatBeam != null)
                host.StartCoroutine(Fade(_seatBeam, 1.4f));

            // Слово Смерти — одно на суд (автор, 07.11: «Голос Смерти — прекрасен, но им нельзя
            // говорить много — каждое его слово должно быть редким, чтобы иметь больший вес.
            // Так же Смерть не многословна»). Колокол отзвучал — Смерть называет решение;
            // кто за, кто против и почему — голос суда. Ничьей Смерть не судит: решения нет.
            string verdictTitle = Loc.T("Вердикт");
            string sentence = Sentence(verdict, voting);
            // Death reacts to disobedience, never celebrates independent
            // will. The Court itself states the full factual verdict.
            string deathWord = SoulCourtVerdict.DeathReaction(verdict, c != null && c.HasCommand);
            if (!string.IsNullOrEmpty(deathWord))
            {
                yield return Beat(0.6f);
                yield return Death(box, Loc.T("Бог Смерти"), Loc.T(deathWord));
            }
            yield return Line(box, host, verdictTitle, sentence);
            // Голосов «за» больше, а приказ отвергнут — новичок решит, что суд считает неправильно.
            string weight = independent ? null : Weight(d, voting);
            if (weight != null) yield return Line(box, host, verdictTitle, weight);

            string why = Why(w, d, c);
            if (!string.IsNullOrEmpty(why))
                yield return Line(box, host, verdictTitle, why);
            if (compelledByWhisper)
                yield return Line(box, host, verdictTitle,
                    Loc.T("Так решила душа без Шёпота. Уговор изменил выбор воина: тот согласился следовать приказу."));

            if (originalVotes != null)
                yield return Line(box, host, court,
                    Loc.T("Это голоса, записанные при решении. Помимо них, на итог могли повлиять вещи, перки и установка отряда."));

            // Что это значит для игры — одной строкой, напоследок. Короткий суд её не повторяет.
            if (!shortly)
                yield return Line(box, host, court,
                    Loc.T("Так решает каждый воин в отряде: приказ даёшь ты, а взвешивают его голоса. У другой души — другие голоса и другой суд."));

            // 6. Назад, в мир.
            Step = "exit";
            if (!shortly) { Sinbinder.Core.Prefs.SetInt(SeenKey, 1); Sinbinder.Core.Prefs.Save(); }
            Audio.DeathVoice.Quiet();
            if (Audio.Music.Current == Audio.Track.Court) Audio.Music.Play(before, 2.5f);
            yield return fader.To(1f, 0.6f);
            world.Rise();
            camera.StopSway();
            yield return camera.RestoreCamera();
            if (hall != null) Destroy(hall);
            yield return fader.To(0f, 0.6f);
            fader.Drop();

            if (pause != null && pause.IsPaused && pause.Stamp == mine) pause.Resume();
            Sitting = false;
            Step = "";
            // Count ONLY fully restored presentations. A missing camera or
            // an interrupted coroutine cannot masquerade as a completed lesson.
            LastDurationSeconds = Mathf.Max(0f, Time.realtimeSinceStartup - startedAt);
            Completed++;
            Debug.Log($"[СУД ЗАМЕР] completed={Completed} full={!shortly} " +
                $"duration_s={LastDurationSeconds:F1} outcome={Outcome} " +
                $"walk={(!shortly && Preferences.CourtWalk)}");
        }

        // ──────────────────────────────────
        // Зал для просмотра в редакторе
        // ──────────────────────────────────

        /// <summary>Откуда смотрит общий план — для камеры сцены просмотра (зал в нуле).</summary>
        public static Vector3 PreviewFrom => OverviewFrom;
        public static Vector3 PreviewLook => OverviewLook;

        /// <summary>Кадры для просмотра (зал в нуле): общий, компас, весы и крупно — судья <paramref name="seat"/> из 13.</summary>
        public static (string name, Vector3 from, Vector3 look)[] PreviewShots(int seat)
        {
            float a = Mathf.Lerp(BenchFrom, BenchTo, seat / 12f) * Mathf.Deg2Rad;
            var at = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * BenchRadius;
            var dir = Flat(at);
            return new[]
            {
                ("общий", OverviewFrom, OverviewLook),
                ("компас", CompassFrom, CompassAt),
                ("весы", ScalesFrom, ScalesAt),
                ("судья", at - dir * 1.25f + Vector3.up * (Dais + 1.55f), at + Vector3.up * (Dais + 1.35f)),
            };
        }

        /// <summary>
        /// Зал суда без игры — посмотреть в редакторе. Та же кафедра, судьи, весы
        /// и компас, что строит суд; раскладка — с прогона сна 05.11 (душа Гордыни
        /// при убийцах, злобная: Верность 40 и Страх 3 за приказ, Гордыня 36,
        /// Совесть 35, Добродетель 2 против, прочие воздержались), миг — вердикт,
        /// приказ отвергнут. <paramref name="shadows"/> оставлен для старого меню.
        /// </summary>
        public static GameObject Preview(bool shadows)
        {
            const bool refused = true;
            var votes = new Dictionary<string, (float obey, float rival)>
            {
                ["Fear"] = (3f, 0f), ["Loyalty"] = (40f, 0f), ["Virtue"] = (0f, 2f),
                ["Morality"] = (0f, 35f), ["Pride"] = (0f, 36f),
            };
            var all = new List<Judge>();
            foreach (var m in Voices)
            {
                votes.TryGetValue(m, out var v);
                all.Add(new Judge { Module = m, Obey = v.obey, Rival = v.rival });
            }
            var judges = Arrange(all);
            var hall = Build(judges, ShellType.Zombie, out var host, out var orderFire, out var orderFlame);
            host._cAngle = host._cAim = MoralAngle(MoralType.Vicious);
            if (host._compass != null) host._compass.localRotation = Quaternion.AngleAxis(host._cAngle, Vector3.forward);

            // Огни — как к концу вердикта: разгорелись по силе голоса, проигравшие сникли.
            float against = 0f, loudest = 1f;
            foreach (var j in judges) { against += j.Net; loudest = Mathf.Max(loudest, Mathf.Abs(j.Net)); }
            Judge decider = null;
            foreach (var j in judges)
            {
                if (j.Abstains) continue;
                bool won = refused ? !j.ForOrder : j.ForOrder;
                float share = Mathf.Abs(j.Net) / loudest;
                if (j.Fire != null) j.Fire.intensity = Mathf.Lerp(0.6f, 2.6f, share) * (won ? 1.25f : 0.2f);
                if (j.Flame != null) j.Flame.localScale *= (1f + share * 0.9f) * (won ? 1.15f : 0.45f);
                if (won && (decider == null || Mathf.Abs(j.Net) > Mathf.Abs(decider.Net))) decider = j;
            }

            if (orderFire != null)
            {
                if (refused) { orderFire.intensity = 0f; if (orderFlame != null) orderFlame.gameObject.SetActive(false); }
                else orderFire.intensity *= 2.2f;
            }

            float tilt = Tilt(against, Mathf.Abs(against) * 1.6f);
            host._angle = host._aim = refused ? Mathf.Min(tilt, -MinLean) : Mathf.Max(tilt, MinLean);
            if (host._needle != null) { host._needle.localRotation = Quaternion.AngleAxis(host._angle * BeamGain, Vector3.forward); host.Hang(); }

            var spot = Spotlight(hall.transform);
            if (decider != null) { Aim(spot, decider); spot.intensity = SpotPower; }
            return hall;
        }

        // ──────────────────────────────────
        // Кто за столом
        // ──────────────────────────────────

        /// <summary>
        /// Весы решения вне суда — тем же счётом, что за кафедрой (63-TEACHING, п. 4):
        /// «Весы: за приказ — Верность, Страх · против — Память». Имена — цветами голосов,
        /// стороны — цветами сторон весов, как в зале. Пусто — приказа не было или голоса молчат.
        /// </summary>
        public static string ScalesLine(Warrior w, Decision d, DecisionContext c, int most = 3,
            IReadOnlyList<Vote> originalVotes = null)
        {
            if (w == null || c == null || !c.HasCommand) return null;
            // Historical UI must show the captured vote, not a second
            // tally after an AOS refusal changed memories and emotions.
            var sum = Sums(w, d, c, originalVotes);
            var pro = new List<KeyValuePair<string, float>>();
            var con = new List<KeyValuePair<string, float>>();
            foreach (var kv in sum)
                if (Mathf.Abs(kv.Value) >= Audible) (kv.Value < 0f ? pro : con).Add(kv);
            if (pro.Count == 0 && con.Count == 0) return null;
            pro.Sort((a, b) => Mathf.Abs(b.Value).CompareTo(Mathf.Abs(a.Value)));
            con.Sort((a, b) => Mathf.Abs(b.Value).CompareTo(Mathf.Abs(a.Value)));

            string Names(List<KeyValuePair<string, float>> side)
            {
                if (side.Count == 0) return Loc.T("никто");
                var names = side.GetRange(0, Mathf.Min(most, side.Count))
                    .ConvertAll(kv => $"<color=#{Hex(Glow(kv.Key))}>{UI.SelectedUnitPanelUI.VoiceName(kv.Key, w.Soul)}</color>");
                return string.Join(", ", names);
            }
            string forVoices = Names(pro), againstVoices = Names(con);
            return Verdict(d, c) == SoulCourtVerdictKind.IndependentMatch
                ? Loc.F("Весы: <color=#{0}>за приказ</color> — {1} · <color=#{2}>за свой выбор</color> — {3}",
                        Hex(ForOrderTone), forVoices, Hex(AgainstTone), againstVoices)
                : Loc.F("Весы: <color=#{0}>за приказ</color> — {1} · <color=#{2}>против</color> — {3}",
                        Hex(ForOrderTone), forVoices, Hex(AgainstTone), againstVoices);
        }

        // Same judge order and palette as the full Court. Net contribution
        // compares the actual two alternatives; equal opposing votes cancel.
        internal static bool TryCompactVotes(Decision d, IReadOnlyList<Vote> ballot,
            out float lean, out int[] lights)
        {
            lean = 0f;
            lights = null;
            if (ballot == null || ballot.Count == 0) return false;
            ActionType rival = Rival(d);
            if (rival == ActionType.ObeyCommand) return false;
            var net = new float[Voices.Length];
            var forSeen = new bool[Voices.Length];
            var againstSeen = new bool[Voices.Length];
            foreach (var vote in ballot)
            {
                if (vote.Action != ActionType.ObeyCommand && vote.Action != rival) continue;
                int i = System.Array.IndexOf(Voices, vote.Module);
                if (i < 0 || float.IsNaN(vote.Voice) || float.IsInfinity(vote.Voice)) return false;
                if (vote.Action == ActionType.ObeyCommand)
                {
                    if (forSeen[i]) return false;
                    forSeen[i] = true;
                    net[i] -= vote.Voice;
                }
                else
                {
                    if (againstSeen[i]) return false;
                    againstSeen[i] = true;
                    net[i] += vote.Voice;
                }
            }
            float strongest = 0f, total = 0f, reach = 1f;
            for (int i = 0; i < net.Length; i++)
            {
                if (!forSeen[i] || !againstSeen[i]) return false;
                float magnitude = Mathf.Abs(net[i]);
                strongest = Mathf.Max(strongest, magnitude);
                total += net[i];
                reach += magnitude;
            }
            lights = new int[Voices.Length];
            for (int i = 0; i < lights.Length; i++)
                lights[i] = CompactCourtMath.Brightness(net[i], strongest);
            // Do not force the beam to the verdict: items, perks and
            // strategy can change the result after the thirteen votes.
            lean = Tilt(total, reach);
            return true;
        }

        internal static string CompactJudge(int index) => Voices[index];

        /// <summary>Голос каждого модуля: минус — за приказ, плюс — против (как Net судьи).</summary>
        private static Dictionary<string, float> Sums(Warrior w, Decision d, DecisionContext c,
            IReadOnlyList<Vote> originalVotes = null)
        {
            var rival = Rival(d);
            var sum = new Dictionary<string, float>();
            foreach (var v in originalVotes ?? (IReadOnlyList<Vote>)new BehaviourResolver().Ballot(w, c))
            {
                if (v.Action != ActionType.ObeyCommand && v.Action != rival) continue;
                sum.TryGetValue(v.Module, out float net);
                sum[v.Module] = net + (v.Action == ActionType.ObeyCommand ? -v.Voice : v.Voice);
            }
            return sum;
        }

        /// <summary>
        /// Малые весы над головой (<see cref="UI.ScalesOverhead"/>): куда встанет стрелка —
        /// тем же счётом, что в зале, — и кто громче всех на стороне решения.
        /// </summary>
        /// <summary>
        /// Чей голос малые весы назовут над головой (<see cref="Lean"/>) — ключ модуля. Сон называет
        /// его же: весы писали «против: Похоть», а строка — «теперь решает Жадность» (кадры 17.11).
        /// </summary>
        public static string Loudest(Warrior w, Decision d, DecisionContext c, IReadOnlyList<Vote> originalVotes = null)
        {
            if (w == null || c == null || !c.HasCommand) return null;
            var verdict = Verdict(d, c);
            // The same local-copy rule as in Convene: do not modify recorded votes.
            if (c.HasCommand && !d.Hesitated)
                d.RefusedCommand = verdict == SoulCourtVerdictKind.Refused;
            bool independent = verdict == SoulCourtVerdictKind.IndependentMatch;
            bool against = d.RefusedCommand || d.Hesitated || independent;
            float loud = 0f;
            string top = null;
            foreach (var kv in Sums(w, d, c, originalVotes))
            {
                bool winning = against ? kv.Value > 0f : kv.Value < 0f;
                if (winning && Mathf.Abs(kv.Value) > loud) { loud = Mathf.Abs(kv.Value); top = kv.Key; }
            }
            return top;
        }

        public static bool Lean(Warrior w, Decision d, DecisionContext c, out float lean, out string voice, out Color colour,
            IReadOnlyList<Vote> originalVotes = null)
            => Lean(w, d, c, out lean, out voice, out colour, out _, originalVotes);

        internal static bool Lean(Warrior w, Decision d, DecisionContext c,
            out float lean, out string voice, out Color colour, out SoulCourtVerdictKind verdict,
            IReadOnlyList<Vote> originalVotes = null)
        {
            lean = 0f; voice = null; colour = Color.white;
            verdict = default;
            if (w == null || c == null || !c.HasCommand) return false;
            verdict = Verdict(d, c);
            // The same local-copy rule as in Convene: do not modify recorded votes.
            if (c.HasCommand && !d.Hesitated)
                d.RefusedCommand = verdict == SoulCourtVerdictKind.Refused;
            bool independent = verdict == SoulCourtVerdictKind.IndependentMatch;
            bool against = d.RefusedCommand || d.Hesitated || independent;
            float total = 0f, reach = 1f, loud = 0f;
            string top = null;
            // A historical decision must use its captured ballot, never a
            // resimulation of changed emotions, HP, gear or squad strategy.
            foreach (var kv in Sums(w, d, c, originalVotes))
            {
                total += kv.Value;
                reach += Mathf.Abs(kv.Value);
                bool winning = against ? kv.Value > 0f : kv.Value < 0f;
                if (winning && Mathf.Abs(kv.Value) > loud) { loud = Mathf.Abs(kv.Value); top = kv.Key; }
            }
            if (top == null) return false;
            lean = Final(d, total, reach, independent);
            voice = UI.SelectedUnitPanelUI.VoiceName(top, w.Soul);
            colour = Glow(top);
            return true;
        }

        /// <summary>
        /// Весы до приказа (63-TEACHING, п. 7; как Into the Breach — намерение видно до хода):
        /// куда склонится душа, если отдать этот приказ сейчас. Без последствий для души —
        /// WouldObey и Ballot, а не решение: ни памяти, ни статистики, ни съёмочного отказа.
        /// Сторону решает WouldObey (в нём и вещи, и установка отряда), угол — голоса, как в зале.
        /// </summary>
        public static bool Foresee(Warrior w, DecisionContext c, out bool obeys, out float lean, out string voice, out Color colour)
        {
            obeys = false; lean = 0f; voice = null; colour = Color.white;
            if (w == null || c == null || !c.HasCommand) return false;
            var resolver = new BehaviourResolver();
            obeys = resolver.WouldObey(w, c);
            var votes = resolver.Ballot(w, c);

            // Соперник приказа — то, что громче всего тянет прочь.
            var pull = new Dictionary<ActionType, float>();
            foreach (var v in votes)
                if (v.Action != ActionType.ObeyCommand) { pull.TryGetValue(v.Action, out float s); pull[v.Action] = s + v.Voice; }
            var rival = ActionType.ObeyCommand;
            float strongest = float.NegativeInfinity;
            foreach (var kv in pull) if (kv.Value > strongest) { strongest = kv.Value; rival = kv.Key; }

            var sum = new Dictionary<string, float>();
            foreach (var v in votes)
            {
                if (v.Action != ActionType.ObeyCommand && v.Action != rival) continue;
                sum.TryGetValue(v.Module, out float net);
                sum[v.Module] = net + (v.Action == ActionType.ObeyCommand ? -v.Voice : v.Voice);
            }
            float total = 0f, reach = 1f, loud = 0f;
            string top = null;
            foreach (var kv in sum)
            {
                total += kv.Value;
                reach += Mathf.Abs(kv.Value);
                bool winning = obeys ? kv.Value < 0f : kv.Value > 0f;
                if (winning && Mathf.Abs(kv.Value) > loud) { loud = Mathf.Abs(kv.Value); top = kv.Key; }
            }
            float a = Tilt(total, reach);
            lean = obeys ? Mathf.Max(a, MinLean) : Mathf.Min(a, -MinLean);
            if (top != null)
            {
                voice = UI.SelectedUnitPanelUI.VoiceName(top, w.Soul);
                colour = Glow(top);
            }
            return true;
        }

        /// <summary>
        /// Court outcome reads the action against the ORIGINAL decision context.
        /// A later Warrior.Command cannot rewrite an earlier Soul Court.
        /// </summary>
        private static SoulCourtVerdictKind Verdict(Decision d, DecisionContext c)
            => SoulCourtVerdict.Classify(
                c != null && c.HasCommand,
                c != null && c.SatisfiedBy(d.Action),
                d.Action == ActionType.ObeyCommand,
                d.Hesitated, d.RefusedCommand);

        /// <summary>
        /// Слово Смерти в коротком суде: приказ и что сделал воин — и слово судьям.
        /// </summary>
        private static string Summon(Warrior w, SoulCourtVerdictKind verdict, CommandKind given)
        {
            string order = OrderWords(given), name = Loc.Name(w.DisplayName);
            if (verdict == SoulCourtVerdictKind.Refused)
                return Grammar.Pick(w.Gender,
                    Loc.F("Приказ владыки — «{0}». {1} отказал. Судьи, ваше слово.", order, name),
                    Loc.F("Приказ владыки — «{0}». {1} отказала. Судьи, ваше слово.", order, name));
            if (verdict == SoulCourtVerdictKind.Hesitated)
                return Grammar.Pick(w.Gender,
                    Loc.F("Приказ владыки — «{0}». {1} замешкался. Судьи, ваше слово.", order, name),
                    Loc.F("Приказ владыки — «{0}». {1} замешкалась. Судьи, ваше слово.", order, name));
            return Loc.F("Приказ владыки — «{0}». {1} Судьи, ваше слово.", order, Headline(w, verdict));
        }

        /// <summary>Самый громкий голос стороны, что победила: он и решил.</summary>
        private static string Loudest(List<Judge> judges, bool refused)
        {
            Judge top = null;
            foreach (var j in judges)
            {
                if (j.Abstains || j.ForOrder == refused) continue;
                if (top == null || Mathf.Abs(j.Net) > Mathf.Abs(top.Net)) top = j;
            }
            return top?.Module;
        }

        /// <summary>
        /// Важен ли отказ настолько, чтобы созвать суд (автор, 06.11: «эту сцену нужно
        /// показывать чаще, но по делу»). От 0 до 1, сумма поводов:
        /// <list type="bullet">
        /// <item>на кону жизнь — бой (0,3), не отходит из боя (0,2), ранен (0,15),
        /// окружён или последний (0,15);</item>
        /// <item>отказал старший отряда (0,15);</item>
        /// <item>суд чему-то учит — один голос перевесил многих (0,2) или весы на
        /// волоске (0,15); решил голос, который суд ещё не показывал (0,3).</item>
        /// </list>
        /// Вне боя одной новизны мало: нужен ещё повод. <paramref name="why"/> — поводы словами, для журнала.
        /// </summary>
        public static float Importance(Warrior w, Decision d, DecisionContext c, out string why,
            IReadOnlyList<Vote> originalVotes = null)
        {
            why = "";
            if (w == null || c == null || !c.HasCommand || !d.RefusedCommand) return 0f;

            var parts = new List<string>();
            float score = 0f;
            bool fight = c.NearbyEnemies > 0 || c.EnemiesInSight > 0 || c.IsEngaged;
            if (fight) { score += 0.3f; parts.Add("бой"); }
            if (fight && c.CommandIsFallBack) { score += 0.2f; parts.Add("не отходит из боя"); }
            if (fight && c.MaxHP > 0f && c.CurrentHP < c.MaxHP * 0.4f) { score += 0.15f; parts.Add("ранен"); }
            if (c.Surrounded || c.LastAlive) { score += 0.15f; parts.Add(c.LastAlive ? "последний" : "окружён"); }
            if (!string.IsNullOrEmpty(SquadRoster.CommanderName) && w.DisplayName == SquadRoster.CommanderName)
            { score += 0.15f; parts.Add("старший"); }

            // IMPORTANT: AOSEventHub records refusal memories and changes
            // emotions BEFORE notifying CourtCaller. Re-balloting here can
            // attribute the changed soul to its earlier decision.
            // Prefer the same immutable snapshot that the court will show.
            var rival = Rival(d);
            var net = new Dictionary<string, float>();
            foreach (var v in originalVotes ?? (IReadOnlyList<Vote>)new BehaviourResolver().Ballot(w, c))
            {
                if (v.Action != ActionType.ObeyCommand && v.Action != rival) continue;
                net.TryGetValue(v.Module, out float was);
                net[v.Module] = was + (v.Action == ActionType.ObeyCommand ? -v.Voice : v.Voice);
            }
            int pro = 0, con = 0;
            float sum = 0f, total = 0f, loud = 0f;
            string top = null;
            foreach (var kv in net)
            {
                if (Mathf.Abs(kv.Value) < Audible) continue;
                sum += Mathf.Abs(kv.Value);
                total += kv.Value;
                if (kv.Value < 0f) pro++;
                else { con++; if (kv.Value > loud) { loud = kv.Value; top = kv.Key; } }
            }
            if (con == 1 && pro >= 2) { score += 0.2f; parts.Add("один голос против многих"); }
            else if (sum > 0f && Mathf.Abs(total) < sum * 0.15f) { score += 0.15f; parts.Add("на волоске"); }
            if (top != null && !Decided.Contains(top)) { score += 0.3f; parts.Add("новый голос — " + top); }

            why = parts.Count > 0 ? string.Join(", ", parts) : "поводов нет";
            return Mathf.Clamp01(score);
        }

        /// <summary>Что душа выбрала вместо приказа — или что тянуло её прочь.</summary>
        internal static ActionType Rival(Decision d)
        {
            if (!d.Hesitated && d.Action != ActionType.ObeyCommand) return d.Action;
            if (d.TopContender != ActionType.ObeyCommand) return d.TopContender;
            return d.RunnerUp;
        }

        /// <summary>
        /// Судьи — все голоса души. Голос «за» и голос «против» — по разнице того,
        /// что он дал сопернику и что приказу; тише <see cref="Audible"/> — воздержался.
        /// </summary>
        private static List<Judge> Seat(Warrior w, DecisionContext c,
            ActionType rival, out float total, IReadOnlyList<Vote> originalVotes = null)
        {
            total = 0f;
            var byModule = new Dictionary<string, Judge>();
            foreach (var m in Voices) byModule[m] = new Judge { Module = m };
            // Replay uses the original decision's actual votes. A new
            // Ballot(w,c) would reflect changed HP, emotions and perks,
            // silently rewriting history in front of the player.
            var votes = originalVotes ?? (IReadOnlyList<Vote>)new BehaviourResolver().Ballot(w, c);
            foreach (var v in votes)
            {
                if (v.Action != ActionType.ObeyCommand && v.Action != rival) continue;
                if (!byModule.TryGetValue(v.Module, out var j))
                    byModule[v.Module] = j = new Judge { Module = v.Module };
                if (v.Action == ActionType.ObeyCommand) j.Obey += v.Voice;
                else j.Rival += v.Voice;
            }

            var all = new List<Judge>(byModule.Values);
            var ledger = new System.Text.StringBuilder();
            foreach (var j in all)
            {
                total += j.Net;
                j.Title = UI.SelectedUnitPanelUI.VoiceName(j.Module, w.Soul);
                ledger.Append($" {j.Module} {j.Obey:F1}/{j.Rival:F1}");
            }
            Debug.Log($"[СУД] Голоса, приказ/соперник:{ledger}");
            return Arrange(all);
        }

        /// <summary>
        /// Места за кафедрой слева направо: за приказ — слева (громче — ближе
        /// к середине), воздержавшиеся — посередине, под весами; против — справа.
        /// Кафедра сама — итог: видно, сколько на какой стороне.
        /// </summary>
        private static List<Judge> Arrange(List<Judge> all)
        {
            var pro = all.FindAll(j => !j.Abstains && j.ForOrder);
            var mid = all.FindAll(j => j.Abstains);
            var con = all.FindAll(j => !j.Abstains && !j.ForOrder);
            pro.Sort((a, b) => Mathf.Abs(a.Net).CompareTo(Mathf.Abs(b.Net)));
            con.Sort((a, b) => Mathf.Abs(b.Net).CompareTo(Mathf.Abs(a.Net)));
            mid.Sort((a, b) => System.Array.IndexOf(Voices, a.Module).CompareTo(System.Array.IndexOf(Voices, b.Module)));

            var row = new List<Judge>(pro);
            row.AddRange(mid);
            row.AddRange(con);
            for (int i = 0; i < row.Count; i++)
            {
                float k = row.Count == 1 ? 0.5f : i / (float)(row.Count - 1);
                float a = Mathf.Lerp(BenchFrom, BenchTo, k) * Mathf.Deg2Rad;
                row[i].Seat = Hall + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * BenchRadius;
                if (string.IsNullOrEmpty(row[i].Title)) row[i].Title = UI.SelectedUnitPanelUI.VoiceName(row[i].Module, null);
            }
            return row;
        }

        // ──────────────────────────────────
        // Слова
        // ──────────────────────────────────

        private static string Headline(Warrior w, SoulCourtVerdictKind verdict)
        {
            string name = Loc.Name(w.DisplayName);
            if (verdict == SoulCourtVerdictKind.Refused)
                return Grammar.Pick(w.Gender, Loc.F("Отказ. {0} не исполнил приказ.", name),
                                              Loc.F("Отказ. {0} не исполнила приказ.", name));
            if (verdict == SoulCourtVerdictKind.Hesitated)
                return Grammar.Pick(w.Gender, Loc.F("{0} замер: приказ не исполнен.", name),
                                              Loc.F("{0} замерла: приказ не исполнен.", name));
            if (verdict == SoulCourtVerdictKind.IndependentMatch)
                return Grammar.Pick(w.Gender,
                    Loc.F("{0} выбрал своё. Решение совпало с приказом.", name),
                    Loc.F("{0} выбрала своё. Решение совпало с приказом.", name));
            return Grammar.Pick(w.Gender, Loc.F("{0} решил послушаться.", name),
                                          Loc.F("{0} решила послушаться.", name));
        }

        /// <summary>
        /// Первая строка в зале — вопрос, на который суд ответит: игрок только
        /// что видел поступок и не знает почему. Суд — ответ.
        /// </summary>
        private static string Opening(Warrior w, SoulCourtVerdictKind verdict)
        {
            if (verdict == SoulCourtVerdictKind.Refused)
                return Grammar.Pick(w.Gender,
                    Loc.T("Почему он не послушался? Решал не он один — решала его душа. Вот её суд: судьи — тринадцать его голосов, перед ними — он сам."),
                    Loc.T("Почему она не послушалась? Решала не она одна — решала её душа. Вот её суд: судьи — тринадцать её голосов, перед ними — она сама."));
            if (verdict == SoulCourtVerdictKind.Hesitated)
                return Grammar.Pick(w.Gender,
                    Loc.T("Почему он замер? Решал не он один — решала его душа. Вот её суд: судьи — тринадцать его голосов, перед ними — он сам."),
                    Loc.T("Почему она замерла? Решала не она одна — решала её душа. Вот её суд: судьи — тринадцать её голосов, перед ними — она сама."));
            if (verdict == SoulCourtVerdictKind.IndependentMatch)
                return Loc.T("Почему собственное решение совпало с приказом? Вот суд души: здесь решают тринадцать её голосов.");
            return Grammar.Pick(w.Gender,
                Loc.T("Почему он послушался? Решал не он один — решала его душа. Вот её суд: судьи — тринадцать его голосов, перед ними — он сам."),
                Loc.T("Почему она послушалась? Решала не она одна — решала её душа. Вот её суд: судьи — тринадцать её голосов, перед ними — она сама."));
        }

        internal static string OrderWords(CommandKind kind)
        {
            switch (kind)
            {
                case CommandKind.FallBack:   return Loc.T("отступить");
                case CommandKind.Move:       return Loc.T("идти, куда велено");
                case CommandKind.Attack:     return Loc.T("бить, кого велено");
                case CommandKind.AttackMove: return Loc.T("идти и бить по дороге");
                case CommandKind.Hold:       return Loc.T("стоять на месте");
                default:                     return Loc.T("исполнить");
            }
        }

        /// <summary>
        /// Слово судьи — по его голосу и по стороне. Числа нет: сила голоса
        /// видна огнём, а не цифрой (00-GDD §7: четвёртая ступень заперта).
        /// </summary>
        private static string Words(Judge j, ActionType rival, DecisionContext c, Warrior w)
        {
            if (j.Abstains)
            {
                switch (System.Array.IndexOf(Voices, j.Module) % 4)
                {
                    case 0:  return Loc.T("Меня это не касается.");
                    case 1:  return Loc.T("Мне нечего сказать.");
                    case 2:  return Loc.T("Пусть решают другие.");
                    default: return Loc.T("Это не мой вопрос.");
                }
            }

            // Причина — из кода его модуля: что в душе и как это тянет сейчас (SoulCourtReasons).
            string why = SoulCourtReasons.Reason(j.Module, j.Obey, j.Rival, rival, c, w);
            if (!string.IsNullOrEmpty(why)) return why;

            bool virtue = w.Soul != null && IsVirtue(j.Module, w.Soul);
            if (j.ForOrder)
            {
                switch (j.Module)
                {
                    case "Loyalty":  return Loc.T("Владыка велел. Надо идти.");
                    case "Fear":     return Grammar.Pick(w.Gender, Loc.T("Уходи, пока цел."), Loc.T("Уходи, пока цела."));
                    case "Patience": return Loc.T("Не сейчас. Их час ещё придёт.");
                    case "Morality": return Loc.T("Ослушаться — грех.");
                    case "Sloth":    return virtue ? Loc.T("Велено — сделай.") : Loc.T("Уйти проще, чем драться.");
                    case "Greed":    return virtue ? Loc.T("Не о себе думай.") : Loc.T("Даром драться? Уходи.");
                    default:         return Loc.T("Послушай владыку.");
                }
            }

            if (rival == ActionType.Attack)
            {
                switch (j.Module)
                {
                    case "Memory":
                        return c.KnownMurdererInSight ? Loc.T("Это они нас убили. Я их помню.")
                                                      : Loc.T("Помню, чем это кончилось.");
                    case "Wrath":    return virtue ? Loc.T("Стой за своих.") : Loc.T("Бей. Пусть ответят кровью.");
                    case "Pride":    return virtue ? Loc.T("Не мне решать — но я не уйду.") : Loc.T("Бежать от них? Никогда.");
                    case "Envy":     return virtue ? Loc.T("Не уйду.") : Loc.T("Они живы, а мы — нет.");
                    case "Greed":    return virtue ? Loc.T("Не за себя — за правду.") : Loc.T("Своё надо вернуть.");
                    case "Lust":     return Loc.T("Не уйду, пока они здесь.");
                    case "Gluttony": return Loc.T("Мало. Хочу ещё.");
                    case "Fear":     return Loc.T("Спиной к ним не повернусь.");
                    case "Morality": return Loc.T("Убийц нельзя отпускать.");
                    case "Virtue":   return Loc.T("Уйдём — они убьют ещё кого-то.");
                    default:         return Loc.T("Бей!");
                }
            }

            switch (rival)
            {
                case ActionType.Idle:     return j.Module == "Sloth" && !virtue ? Loc.T("Никуда я не пойду.") : Loc.T("Стой, где стоишь.");
                case ActionType.Flee:     return Loc.T("Беги!");
                case ActionType.Loot:     return Loc.T("Сначала добыча.");
                case ActionType.SaveAlly: return Loc.T("Своих не бросают.");
                default:                  return Loc.T("Не уходи.");
            }
        }

        private static bool IsVirtue(string module, SoulData soul)
        {
            switch (module)
            {
                case "Greed":    return soul.Get(SinType.Greed) < 0f;
                case "Pride":    return soul.Get(SinType.Pride) < 0f;
                case "Wrath":    return soul.Get(SinType.Wrath) < 0f;
                case "Envy":     return soul.Get(SinType.Envy) < 0f;
                case "Lust":     return soul.Get(SinType.Lust) < 0f;
                case "Gluttony": return soul.Get(SinType.Gluttony) < 0f;
                case "Sloth":    return soul.Get(SinType.Sloth) < 0f;
                default:         return false;
            }
        }

        /// <summary>
        /// Приговор — по сторонам, а не по одному голосу: голоса складываются.
        /// До 05.11 здесь стояло «гордыня громче, чем верность» — а верность
        /// была громче (40 против 36), проиграла она сумме против.
        /// </summary>
        private static string Sentence(SoulCourtVerdictKind verdict, List<Judge> judges)
        {
            if (verdict == SoulCourtVerdictKind.Hesitated)
                return Loc.T("Голоса вровень — душа не выбрала ничего.");

            float proSum = 0f, conSum = 0f;
            // Only seated voting voices can appear in the final verdict.
            // A net below Audible is an abstention, not a vote for either side.
            foreach (var j in judges)
            {
                if (j.Abstains) continue;
                if (j.ForOrder) proSum += Mathf.Abs(j.Net);
                else conSum += Mathf.Abs(j.Net);
            }
            // Перевес меньше пятой части — сказать: иначе почти ровная стрелка спорит со словом «склонились».
            bool hair = proSum > 0f && conSum > 0f && Mathf.Abs(proSum - conSum) < 0.2f * Mathf.Max(proSum, conSum);
            string against = Roll(judges.FindAll(j => !j.Abstains && !j.ForOrder));
            string pro = Roll(judges.FindAll(j => !j.Abstains && j.ForOrder));

            if (verdict == SoulCourtVerdictKind.IndependentMatch)
                return Loc.F("Решение совпало с приказом по собственной воле. За приказ — {0}. За свой выбор — {1}.",
                    string.IsNullOrEmpty(pro) ? Loc.T("никто") : pro,
                    string.IsNullOrEmpty(against) ? Loc.T("никто") : against);

            if (verdict == SoulCourtVerdictKind.Refused)
            {
                if (string.IsNullOrEmpty(against)) return Loc.T("Приказ отвергнут.");
                if (string.IsNullOrEmpty(pro)) return Loc.F("Приказ отвергнут. Против — {0}. За приказ — никто.", against);
                return hair
                    ? Loc.F("Приказ отвергнут. Против — {0}. За — {1}. Весы склонились к «против» — на волосок.", against, pro)
                    : Loc.F("Приказ отвергнут. Против — {0}. За — {1}. Весы склонились к «против».", against, pro);
            }

            if (string.IsNullOrEmpty(pro)) return Loc.T("Душа решила послушаться.");
            if (string.IsNullOrEmpty(against)) return Loc.F("Душа решила послушаться. За — {0}. Против — никто.", pro);
            return hair
                ? Loc.F("Душа решила послушаться. За — {0}. Против — {1}. Весы склонились к «за» — на волосок.", pro, against)
                : Loc.F("Душа решила послушаться. За — {0}. Против — {1}. Весы склонились к «за».", pro, against);
        }

        /// <summary>
        /// Когда число и сила расходятся: «за — 3, против — 1», а приказ отвергнут
        /// (прогон 06.11: память −80 против 48 у трёх). Без этой строки счёт внизу
        /// кадра спорит с вердиктом.
        /// </summary>
        private static string Weight(Decision d, List<Judge> voting)
        {
            if (d.Hesitated) return null;
            bool refused = d.RefusedCommand;
            var winners = voting.FindAll(j => refused ? !j.ForOrder : j.ForOrder);
            var losers = voting.FindAll(j => refused ? j.ForOrder : !j.ForOrder);
            if (winners.Count == 0 || losers.Count <= winners.Count) return null;
            var loud = winners[0];
            foreach (var j in winners) if (Mathf.Abs(j.Net) > Mathf.Abs(loud.Net)) loud = j;
            return refused
                ? Loc.F("Голосов за приказ больше, но {0} — громче всех: весы решает сила голоса, а не число.", Lower(loud.Title))
                : Loc.F("Голосов против больше, но {0} — громче всех: весы решает сила голоса, а не число.", Lower(loud.Title));
        }

        /// <summary>Что показал компас — натура души, а не это решение.</summary>
        private static string CompassWords(Warrior w, MoralType m)
        {
            switch (m)
            {
                case MoralType.Pious:
                    return Grammar.Pick(w.Gender,
                        Loc.T("Над всем — его моральный компас: слева добро, вверху середина, справа зло. Стрелка встала на добро: он благочестив."),
                        Loc.T("Над всем — её моральный компас: слева добро, вверху середина, справа зло. Стрелка встала на добро: она благочестива."));
                case MoralType.Vicious:
                    return Grammar.Pick(w.Gender,
                        Loc.T("Над всем — его моральный компас: слева добро, вверху середина, справа зло. Стрелка встала на зло: он злобен."),
                        Loc.T("Над всем — её моральный компас: слева добро, вверху середина, справа зло. Стрелка встала на зло: она злобна."));
                default:
                    return Grammar.Pick(w.Gender,
                        Loc.T("Над всем — его моральный компас: слева добро, вверху середина, справа зло. Стрелка встала посередине: он ни добр, ни зол."),
                        Loc.T("Над всем — её моральный компас: слева добро, вверху середина, справа зло. Стрелка встала посередине: она ни добра, ни зла."));
            }
        }

        /// <summary>Имена стороны через запятую, громкий — первым: «гордыня, совесть и добродетель».</summary>
        private static string Roll(List<Judge> side)
        {
            if (side.Count == 0) return "";
            side.Sort((a, b) => Mathf.Abs(b.Net).CompareTo(Mathf.Abs(a.Net)));
            var names = side.ConvertAll(j => Lower(j.Title));
            if (names.Count == 1) return names[0];
            return Loc.F("{0} и {1}", string.Join(", ", names.GetRange(0, names.Count - 1)), names[names.Count - 1]);
        }

        /// <summary>
        /// Меньше — и «весы склонились» на экране не видно: при 93 против 83 стрелка
        /// стояла на 8°, почти на полудне (прогон 06.11).
        /// </summary>
        private const float MinLean = 14f;

        /// <summary>Где встанет стрелка: по сумме всех голосов, но не против самого решения.</summary>
        private static float Final(Decision d, float total, float reach, bool independent = false)
        {
            float a = Tilt(total, reach);
            if (d.Hesitated) return Mathf.Clamp(a, -4f, 4f);
            if (d.RefusedCommand || independent) return Mathf.Min(a, -MinLean);
            return Mathf.Max(a, MinLean);
        }

        /// <summary>
        /// Почему — «от противного»: без чего он поступил бы иначе. Это и есть
        /// довод, что решение — его, а не сцены: убери причину — и приговор другой.
        /// </summary>
        private static string Why(Warrior w, Decision d, DecisionContext c)
        {
            string obeyed = Grammar.Pick(w.Gender, Loc.T("он бы послушался"), Loc.T("она бы послушалась"));

            if (!(d.RefusedCommand || d.Hesitated))
                return Loc.T("Другая душа на его месте могла решить иначе.");

            if (d.Weighed && d.Decisive != Counterfactual.Factor.None)
            {
                string because = Counterfactual.Phrase(d.Decisive, c, w.Soul != null ? w.Soul.Sin : (SinType?)null, w.Gender);
                if (d.DecisiveAlso != Counterfactual.Factor.None)
                    because = Loc.F("{0}, и {1}", because,
                        Counterfactual.Phrase(d.DecisiveAlso, c, w.Soul != null ? w.Soul.Sin : (SinType?)null, w.Gender));
                return Loc.F("Решило одно: {0}. Не будь этого — {1}.", because, obeyed);
            }

            // Особенность — не судья за столом, а правило души; без неё приговор был бы другим.
            if (d.Weighed && !string.IsNullOrEmpty(d.DecisiveTrait))
                return Loc.F("Решила его особенность — «{0}»: {1}. Без неё {2}.",
                    Traits.Title(d.DecisiveTrait, w.Gender),
                    Grammar.For(w.Gender, Traits.Reason(d.DecisiveTrait)), obeyed);

            if (d.Weighed && !string.IsNullOrEmpty(d.DecisiveVoice))
                return Loc.F("Решил один голос — {0}. Без него {1}.",
                    Lower(UI.SelectedUnitPanelUI.VoiceName(d.DecisiveVoice, w.Soul)), obeyed);

            // Absence of a stored counterfactual is NOT evidence of a
            // collective motive. A fresh analysis would rewrite history.
            return d.Weighed ? Loc.T("Одной причины нет — так решила вся душа разом.")
                             : Loc.T("Причина отказа не установлена.");
        }

        private static string Lower(string s)
            => string.IsNullOrEmpty(s) ? s : char.ToLowerInvariant(s[0]) + s.Substring(1);

        // ──────────────────────────────────
        // Зал
        // ──────────────────────────────────

        private static GameObject Build(List<Judge> judges, ShellType accused, out SoulCourt host,
                                        out Light orderFire, out Transform orderFlame)
        {
            var hall = new GameObject("Суд души");
            hall.transform.position = Hall;
            host = hall.AddComponent<SoulCourt>();
            Throat(hall, 0.62f);   // голос самого суда; Бог Смерти говорит одно слово — вердикт (Death)

            var stone = Lit(new Color(0.075f, 0.07f, 0.075f), 0.1f);
            var wall = Lit(new Color(0.10f, 0.09f, 0.085f), 0.05f);
            var wood = Lit(new Color(0.20f, 0.12f, 0.07f), 0.3f);
            var dark = Lit(new Color(0.11f, 0.07f, 0.045f), 0.35f);
            var cloth = Lit(new Color(0.22f, 0.04f, 0.04f), 0.05f);
            var chair = Lit(new Color(0.045f, 0.028f, 0.022f), 0.05f);
            var wax = Lit(new Color(0.78f, 0.72f, 0.60f), 0.2f);
            var paper = Lit(new Color(0.82f, 0.76f, 0.62f), 0.05f);
            var t = hall.transform;

            // Пол и стена за кафедрой. Зал выше любого кадра (автор, 06.11: «суду не хватает
            // грандиозности, возвышенности, величественности»): стена, колонны и окна
            // уходят во тьму, свода не видно.
            Piece(t, PrimitiveType.Cube, "Пол", Hall + new Vector3(0f, -0.05f, 1.0f), new Vector3(22f, 0.1f, 14f), stone);
            Piece(t, PrimitiveType.Cube, "Стена", Hall + new Vector3(0f, HallHeight * 0.5f, WallZ + 0.15f), new Vector3(22f, HallHeight, 0.3f), wall);
            // Полотнище под весами и компасом — как герб над судом.
            Piece(t, PrimitiveType.Cube, "Полотнище", Hall + new Vector3(0f, 3.75f, WallZ - 0.02f), new Vector3(1.9f, 3.3f, 0.04f), cloth);
            // Колоннада по бокам: толстые столбы на базах — до самого свода.
            foreach (float x in new[] { -4.9f, 4.9f })
                foreach (float z in new[] { WallZ - 0.5f, 1.9f, -0.7f })
                {
                    Piece(t, PrimitiveType.Cube, "Колонна", Hall + new Vector3(x, HallHeight * 0.5f, z), new Vector3(0.9f, HallHeight, 0.9f), wall);
                    Piece(t, PrimitiveType.Cube, "База колонны", Hall + new Vector3(x, 0.22f, z), new Vector3(1.25f, 0.44f, 1.25f), stone);
                }
            // Окна — узкие, высокие, стрельчатые, по два с каждой стороны от весов и компаса.
            // Ниже весов не спускаются и стоят в стороне: середина кадра — циферблатам.
            // Стекло светлее кверху (кадр 06.11: ровные синие полосы читались плоскими
            // плашками): свет идёт с высоты, у весов окна тусклые, верх — в сиянии.
            Color sky = new Color(0.34f, 0.42f, 0.64f);
            float[] glow = { 0.30f, 0.42f, 0.60f, 0.90f, 1.35f };
            foreach (float x in new[] { -3.9f, -2.45f, 2.45f, 3.9f })
            {
                for (int k = 0; k < glow.Length; k++)
                    Piece(t, PrimitiveType.Cube, "Окно", Hall + new Vector3(x, WindowFrom + WindowTall * (k + 0.5f) / glow.Length, WallZ - 0.02f),
                          new Vector3(0.42f, WindowTall / glow.Length, 0.03f), Glowing(sky, glow[k]));
                Piece(t, PrimitiveType.Cube, "Окно, остриё", Hall + new Vector3(x, WindowFrom + WindowTall, WallZ - 0.02f),
                      new Vector3(0.297f, 0.297f, 0.03f), Glowing(sky, glow[glow.Length - 1])).transform.rotation = Quaternion.Euler(0f, 0f, 45f);
                for (int k = 1; k < 5; k++)
                    Piece(t, PrimitiveType.Cube, "Переплёт", Hall + new Vector3(x, WindowFrom + WindowTall * k / 5f, WallZ - 0.05f),
                          new Vector3(0.46f, 0.05f, 0.03f), chair);
            }
            // Холодный свет от окон — на стену вокруг них и на колонны; до весов и компаса не достаёт.
            foreach (float x in new[] { -3.2f, 3.2f })
            {
                var pane = new GameObject("Свет от окон").AddComponent<Light>();
                pane.transform.SetParent(t, false);
                pane.transform.position = Hall + new Vector3(x, 6.6f, WallZ - 1.2f);
                pane.type = LightType.Point;
                pane.range = 6f;
                pane.intensity = 1.4f;
                pane.color = new Color(0.50f, 0.60f, 0.90f);
                pane.shadows = LightShadows.None;
            }

            // Кафедра: на каждого судью — помост, своя доска стойки и высокое кресло за спиной.
            for (int i = 0; i < judges.Count; i++)
            {
                var j = judges[i];
                Vector3 dir = Flat(j.Seat - Hall);
                var face = Quaternion.LookRotation(-dir);
                Piece(t, PrimitiveType.Cube, "Помост", j.Seat + dir * 0.05f + Vector3.up * (Dais * 0.5f),
                      new Vector3(0.84f, Dais, 1.2f), dark).transform.rotation = face;
                Piece(t, PrimitiveType.Cube, "Кафедра", j.Seat - dir * 0.5f + Vector3.up * (DeskTop * 0.5f),
                      new Vector3(0.80f, DeskTop, 0.22f), wood).transform.rotation = face;
                Piece(t, PrimitiveType.Cube, "Кафедра, верх", j.Seat - dir * 0.44f + Vector3.up * (DeskTop + 0.02f),
                      new Vector3(0.84f, 0.04f, 0.42f), dark).transform.rotation = face;
                // Спинка тёмная и матовая: светлые спинки на кадре 05.11 стояли забором.
                // К краям — выше, как троны: дуга идёт вверх, к колоннам. Средние — не выше
                // прежнего: над ними весы.
                float tall = 1.86f + 0.95f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.9f, 3.3f, Mathf.Abs(j.Seat.x - Hall.x)));
                Piece(t, PrimitiveType.Cube, "Спинка кресла", j.Seat + dir * 0.42f + Vector3.up * (Dais + tall * 0.5f),
                      new Vector3(0.56f, tall, 0.08f), chair).transform.rotation = face;
                Piece(t, PrimitiveType.Cube, "Навершие", j.Seat + dir * 0.42f + Vector3.up * (Dais + tall + 0.04f),
                      new Vector3(0.16f, 0.16f, 0.10f), wood).transform.rotation = face * Quaternion.Euler(0f, 0f, 45f);

                var root = new GameObject("Судья — " + j.Module);
                root.transform.SetParent(t, false);
                root.transform.position = j.Seat + Vector3.up * Dais;
                root.transform.rotation = Quaternion.LookRotation(Flat(Hall - j.Seat));
                var cast = Cast(j.Module);
                j.Voice = Throat(root, cast.depth);
                if (j.Voice is Audio.VoiceGenerator throat) { throat.Kind = cast.kind; throat.Tempo = cast.tempo; throat.Tremble = cast.wobble; }

                // Шарнир в поясе: верх тела кланяется, ноги за кафедрой.
                j.Waist = new GameObject("Пояс").transform;
                j.Waist.SetParent(root.transform, false);
                j.Waist.localPosition = Vector3.up * 0.95f;
                var holder = new GameObject("Тело судьи").transform;
                holder.SetParent(j.Waist, false);
                holder.localPosition = Vector3.down * 0.95f;
                var body = SinbinderPlayer.Judge(holder, Glow(j.Module) * (j.Abstains ? 0.55f : 1f));
                if (body != null)
                {
                    j.Anims = body.GetComponentsInChildren<Animator>();
                    // Не в такт (автор, 06.11: «у всех одновременно включена анимация idle,
                    // и поэтому они стоят синхронно»): своя фаза покоя и чуть свой темп —
                    // по месту за кафедрой, без жребия: суд одинаков при каждом показе.
                    float phase = (i * 0.618034f) % 1f;
                    float tempo = 0.84f + 0.32f * ((i * 0.381966f + 0.37f) % 1f);
                    int idle = Animator.StringToHash("Idle");
                    foreach (var a in j.Anims)
                    {
                        a.updateMode = AnimatorUpdateMode.UnscaledTime;
                        a.speed = tempo;
                        if (a.runtimeAnimatorController != null && a.HasState(0, idle)) a.Play(idle, 0, phase);
                    }
                }

                // Свеча — на кафедре перед ним, его цвета: на общем плане видно, чей огонь чей.
                j.Fire = Candle(t, j.Seat - dir * 0.36f + Vector3.up * (DeskTop + 0.04f), 0.13f,
                                Color.Lerp(new Color(1f, 0.72f, 0.42f), Glow(j.Module), 0.75f), wax, out j.Flame, 1f);
                j.Fire.intensity = 0.35f;
                j.Fire.range = 2.2f;
            }

            // Подсудимый — он сам, за оградкой посреди зала, лицом к суду.
            var dock = new GameObject("Скамья подсудимого").transform;
            dock.SetParent(t, false);
            dock.position = Hall;
            foreach (var (x, z) in new[] { (-0.6f, -0.55f), (0.6f, -0.55f), (-0.6f, 0.55f), (0.6f, 0.55f) })
                Piece(dock, PrimitiveType.Cube, "Столбик", Hall + new Vector3(x, 0.5f, z), new Vector3(0.08f, 1.0f, 0.08f), wood);
            Piece(dock, PrimitiveType.Cube, "Перила", Hall + new Vector3(0f, 0.98f, 0.55f), new Vector3(1.28f, 0.06f, 0.08f), dark);
            Piece(dock, PrimitiveType.Cube, "Перила", Hall + new Vector3(-0.6f, 0.98f, 0f), new Vector3(0.08f, 0.06f, 1.18f), dark);
            Piece(dock, PrimitiveType.Cube, "Перила", Hall + new Vector3(0.6f, 0.98f, 0f), new Vector3(0.08f, 0.06f, 1.18f), dark);
            var who = new GameObject("Подсудимый");
            who.transform.SetParent(dock, false);
            who.transform.position = Hall;
            who.transform.rotation = Quaternion.identity;
            var self = WarriorLook.Build(who, accused, 1.72f, 1f, 1.72f * 0.62f);
            if (self != null)
                foreach (var a in self.GetComponentsInChildren<Animator>()) a.updateMode = AnimatorUpdateMode.UnscaledTime;

            // Приказ — лист на аналое между подсудимым и судом, и его свеча.
            Piece(t, PrimitiveType.Cube, "Аналой", Hall + new Vector3(0f, 0.45f, 1.45f), new Vector3(0.36f, 0.9f, 0.3f), wood);
            Piece(t, PrimitiveType.Cube, "Приказ", Hall + new Vector3(0f, 0.91f, 1.45f), new Vector3(0.30f, 0.01f, 0.22f), paper);
            orderFire = Candle(t, Hall + new Vector3(0.12f, 0.9f, 1.52f), 0.2f, new Color(1f, 0.78f, 0.5f), wax, out orderFlame);
            orderFire.intensity = 1.6f;
            orderFire.range = 3.2f;

            // Подсудимый — в луче сверху: в суде на него смотрят все (на кадре 05.11 он тонул во тьме).
            var beam = new GameObject("Свет на подсудимого").AddComponent<Light>();
            beam.transform.SetParent(t, false);
            beam.transform.position = Hall + new Vector3(0f, 5.2f, -1.1f);
            beam.transform.rotation = Quaternion.LookRotation(Hall + new Vector3(0f, 0.9f, 0.3f) - beam.transform.position);
            beam.type = LightType.Spot;
            beam.spotAngle = 36f;
            beam.innerSpotAngle = 18f;
            beam.range = 8f;
            beam.intensity = 7f;
            beam.color = new Color(1f, 0.92f, 0.80f);
            beam.shadows = LightShadows.None;
            Sunbeam(t, Hall + new Vector3(3.6f, 14f, 1.2f), Hall + new Vector3(0f, 0f, 0.1f));

            // Холодный верхний свет на кафедру — чтобы зал читался залом, а не кругом в темноте.
            var fill = new GameObject("Свет над кафедрой").AddComponent<Light>();
            fill.transform.SetParent(t, false);
            fill.transform.position = Hall + new Vector3(0f, 6.2f, 1.0f);
            fill.type = LightType.Point;
            fill.range = 10f;
            fill.intensity = 0.6f;
            fill.color = new Color(0.55f, 0.60f, 0.80f);
            fill.shadows = LightShadows.None;

            host._needle = Dial(t, host);
            host._compass = Compass(t);

            float seed = 0f;
            foreach (var j in judges)
                if (j.Fire != null)
                    host._candles.Add((j.Fire, j.Fire.range, j.Flame, j.Flame != null ? j.Flame.localPosition : Vector3.zero, seed += 3.1f));
            if (orderFire != null)
                host._candles.Add((orderFire, orderFire.range, orderFlame, orderFlame != null ? orderFlame.localPosition : Vector3.zero, 101f));
            Atmosphere(t);
            return hall;
        }

        /// <summary>
        /// Моральный компас — медальон, а не прибор (автор, 07.11: «более стилизованные весы
        /// и показатель морали»; до того — тёмный круг с брусками делений, как спидометр).
        /// Обод зубцами, как корона; три дуги — добро слева, середина вверху, зло справа; на
        /// каждой — гнездо со знаком: солнце, ромб, рога. Стрелка — меч остриём к натуре души.
        /// </summary>
        private static Transform Compass(Transform parent)
        {
            var root = new GameObject("Моральный компас").transform;
            root.SetParent(parent, false);
            root.position = Hall + CompassAt;
            root.rotation = Quaternion.identity;
            var c = root.position;
            var brass = Lit(new Color(0.55f, 0.43f, 0.20f), 0.7f);
            var dark = Lit(new Color(0.05f, 0.045f, 0.055f), 0.3f);

            var face = Piece(root, PrimitiveType.Cylinder, "Круг", c + Vector3.forward * 0.04f,
                             new Vector3(1.26f, 0.02f, 1.26f), dark);
            face.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            Arc(root, "Обод — зубцы", c + Vector3.forward * 0.02f, 0.62f, 0.69f, 0f, 360f, brass, 72, 0.045f);
            Arc(root, "Обод — внутренний", c - Vector3.forward * 0.005f, 0.585f, 0.60f, 0f, 360f, brass, 72);
            Arc(root, "Ступица", c - Vector3.forward * 0.005f, 0.17f, 0.185f, 0f, 360f, brass, 48);
            // Низ — тёмный: туда стрелка не ходит. Тонкая гравировка, чтобы круг не был пустым.
            Arc(root, "Гравировка", c - Vector3.forward * 0.005f, 0.47f, 0.478f, 112f, 248f,
                Glowing(new Color(0.22f, 0.20f, 0.18f), 1f), 32);

            foreach (var (centre, tone, sign) in new[] { (-60f, PiousTone, 0), (0f, NeutralTone, 1), (60f, ViciousTone, 2) })
            {
                Arc(root, "Дуга", c - Vector3.forward * 0.01f, 0.44f, 0.53f, centre - 26f, centre + 26f, Glowing(tone, 0.75f), 24);
                var at = c - Vector3.forward * 0.02f
                       + new Vector3(Mathf.Sin(centre * Mathf.Deg2Rad), Mathf.Cos(centre * Mathf.Deg2Rad), 0f) * 0.485f;
                var socket = Piece(root, PrimitiveType.Cylinder, "Гнездо", at, new Vector3(0.15f, 0.01f, 0.15f), dark);
                socket.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                Arc(root, "Оправа", at - Vector3.forward * 0.005f, 0.072f, 0.082f, 0f, 360f, brass, 32);
                Sign(root, at - Vector3.forward * 0.012f, sign, Glowing(tone, 1.25f));
            }

            // Меч: клинок к натуре, гарда у оси, рукоять и навершие — хвост.
            var pivot = new GameObject("Стрелка компаса").transform;
            pivot.SetParent(root, false);
            pivot.localPosition = new Vector3(0f, 0f, -0.06f);
            var p = pivot.position;
            var steel = Glowing(new Color(0.86f, 0.88f, 0.93f), 1f);
            var hilt = Lit(new Color(0.60f, 0.47f, 0.22f), 0.7f);
            Piece(pivot, PrimitiveType.Cube, "Клинок", p + Vector3.up * 0.24f, new Vector3(0.04f, 0.36f, 0.01f), steel);
            Piece(pivot, PrimitiveType.Cube, "Дол", p + Vector3.up * 0.22f - Vector3.forward * 0.006f, new Vector3(0.008f, 0.28f, 0.004f),
                  Glowing(new Color(0.45f, 0.47f, 0.52f), 1f));
            Piece(pivot, PrimitiveType.Cube, "Остриё", p + Vector3.up * 0.42f, new Vector3(0.0283f, 0.0283f, 0.01f), steel)
                .transform.rotation = Quaternion.Euler(0f, 0f, 45f);
            Piece(pivot, PrimitiveType.Cube, "Гарда", p + Vector3.up * 0.045f, new Vector3(0.17f, 0.028f, 0.014f), hilt);
            Piece(pivot, PrimitiveType.Cube, "Рукоять", p - Vector3.up * 0.04f, new Vector3(0.026f, 0.11f, 0.012f),
                  Lit(new Color(0.20f, 0.12f, 0.08f), 0.3f));
            Piece(pivot, PrimitiveType.Sphere, "Навершие", p - Vector3.up * 0.11f, new Vector3(0.05f, 0.05f, 0.02f), hilt);

            var go = new GameObject("Свет компаса");
            go.transform.SetParent(root, false);
            go.transform.position = root.position - Vector3.forward * 0.9f + Vector3.up * 0.2f;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 2.0f;
            light.intensity = 0.7f;
            light.color = new Color(0.90f, 0.82f, 0.68f);
            light.shadows = LightShadows.None;
            return pivot;
        }

        /// <summary>Знак в гнезде компаса: 0 — солнце (добро), 1 — ромб (середина), 2 — рога (зло).</summary>
        private static void Sign(Transform root, Vector3 at, int sign, Material glow)
        {
            if (sign == 0)
            {
                Arc(root, "Солнце", at, 0f, 0.026f, 0f, 360f, glow, 24);
                for (int k = 0; k < 8; k++)
                {
                    float a = k * 45f;
                    var dir = new Vector3(Mathf.Sin(a * Mathf.Deg2Rad), Mathf.Cos(a * Mathf.Deg2Rad), 0f);
                    Piece(root, PrimitiveType.Cube, "Луч", at + dir * 0.045f, new Vector3(0.009f, 0.022f, 0.004f), glow)
                        .transform.rotation = Quaternion.AngleAxis(-a, Vector3.forward);
                }
            }
            else if (sign == 1)
            {
                Piece(root, PrimitiveType.Cube, "Ромб", at, new Vector3(0.05f, 0.05f, 0.004f), glow)
                    .transform.rotation = Quaternion.Euler(0f, 0f, 45f);
            }
            else
            {
                // Рог — два колена: от лба наружу, потом вверх и внутрь. Прямые торчали
                // ушами — знак читался зайцем (прогон w0711zd).
                Arc(root, "Лоб", at - Vector3.up * 0.014f, 0f, 0.027f, 0f, 360f, glow, 24);
                foreach (float s in new[] { -1f, 1f })
                {
                    Piece(root, PrimitiveType.Cube, "Рог", at + new Vector3(0.034f * s, 0.006f, 0f), new Vector3(0.013f, 0.034f, 0.004f), glow)
                        .transform.rotation = Quaternion.Euler(0f, 0f, -62f * s);
                    Piece(root, PrimitiveType.Cube, "Рог — кончик", at + new Vector3(0.046f * s, 0.032f, 0f), new Vector3(0.009f, 0.03f, 0.004f), glow)
                        .transform.rotation = Quaternion.Euler(0f, 0f, 12f * s);
                }
            }
        }

        /// <summary>
        /// Весы — настоящие (автор, 07.11; до того — циферблат со стрелкой, как часы): стойка
        /// на ступенчатом основании, коромысло, две чаши на подвесах, язычок над дугой шкалы.
        /// Чаша «за приказ» — слева, «против» — справа; перевесившая опускается и разгорается.
        /// Наклон коромысла — доля наклона прежней стрелки (<see cref="BeamGain"/>): стрелка ходила
        /// до 70°, коромысло — до 22°, язычок над шкалой читается так же.
        /// </summary>
        private static Transform Dial(Transform parent, SoulCourt host)
        {
            var root = new GameObject("Весы").transform;
            root.SetParent(parent, false);
            root.position = Hall + ScalesAt;
            root.rotation = Quaternion.identity;
            var c = root.position;
            var brass = Lit(new Color(0.58f, 0.46f, 0.22f), 0.7f);
            // Брус, ось и стойка — матовее: глянцевые, они ловили свет весов прямо у оси и давали
            // белую звезду — самой яркой точкой весов была ось, а не душа в бусине (w0711zf).
            var satin = Lit(new Color(0.58f, 0.46f, 0.22f), 0.3f);
            // Без круга-подложки: весы стоят в зале вещью, а не висят прибором. Круг шире
            // старого циферблата лёг бы на компас (до его зубцов над весами 0,2 м).

            // Ось коромысла выше середины: под ним висят чаши, над ним — язычок и шкала.
            var axis = c + Vector3.up * BeamRise;
            Piece(root, PrimitiveType.Cube, "Стойка", new Vector3(c.x, (axis.y + c.y - 0.5f) * 0.5f, c.z - 0.01f),
                  new Vector3(0.05f, axis.y - (c.y - 0.5f), 0.02f), satin);
            Piece(root, PrimitiveType.Cube, "Основание", c - Vector3.up * 0.52f - Vector3.forward * 0.01f, new Vector3(0.40f, 0.05f, 0.03f), brass);
            Piece(root, PrimitiveType.Cube, "Ступень", c - Vector3.up * 0.475f - Vector3.forward * 0.01f, new Vector3(0.22f, 0.045f, 0.03f), brass);

            // Шкала над осью: золото — за приказ, белое — вровень, красное — против.
            Arc(root, "Шкала за", axis - Vector3.forward * 0.01f, 0.40f, 0.44f, -26f, -3.5f, Glowing(ForOrderTone, 0.9f), 16);
            Arc(root, "Шкала вровень", axis - Vector3.forward * 0.01f, 0.39f, 0.45f, -1.6f, 1.6f, Glowing(new Color(0.95f, 0.93f, 0.88f), 1f), 2);
            Arc(root, "Шкала против", axis - Vector3.forward * 0.01f, 0.40f, 0.44f, 3.5f, 26f, Glowing(AgainstTone, 0.9f), 16);

            var beam = new GameObject("Коромысло").transform;
            beam.SetParent(root, false);
            beam.position = axis - Vector3.forward * 0.04f;
            var b = beam.position;
            Piece(beam, PrimitiveType.Cube, "Брус", b, new Vector3(BeamHalf * 2f, 0.035f, 0.02f), satin);
            // Язычок светится тускло: при 1,1 он с осью давал белую звезду сияния (прогон w0711zd).
            var tongue = Glowing(new Color(0.90f, 0.84f, 0.68f), 0.8f);
            Piece(beam, PrimitiveType.Cube, "Язычок", b + Vector3.up * 0.095f, new Vector3(0.022f, 0.15f, 0.012f), tongue);
            Piece(beam, PrimitiveType.Cube, "Язычок — конец", b + Vector3.up * 0.375f, new Vector3(0.016f, 0.05f, 0.012f), tongue);
            Piece(beam, PrimitiveType.Cube, "Остриё язычка", b + Vector3.up * 0.40f, new Vector3(0.026f, 0.026f, 0.012f), tongue)
                .transform.rotation = Quaternion.Euler(0f, 0f, 45f);
            SoulBead(host, beam, b + Vector3.up * 0.265f, brass);
            var hub = Piece(beam, PrimitiveType.Cylinder, "Ось", b - Vector3.forward * 0.01f, new Vector3(0.085f, 0.012f, 0.085f), satin);
            hub.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            foreach (var (sx, tone, name) in new[] { (-1f, ForOrderTone, "за приказ"), (1f, AgainstTone, "против") })
            {
                var end = new GameObject("Конец — " + name).transform;
                end.SetParent(beam, false);
                end.position = b + Vector3.right * (BeamHalf * sx);
                Piece(beam, PrimitiveType.Sphere, "Наконечник", end.position, new Vector3(0.055f, 0.055f, 0.03f), brass);

                // Подвес: два шнура от конца коромысла к краям чаши. Держится отвесно (Hang).
                var hang = new GameObject("Чаша — " + name).transform;
                hang.SetParent(root, false);
                hang.position = end.position;
                var h = hang.position;
                var bowl = h - Vector3.up * PanDrop;
                foreach (float k in new[] { -1f, 1f })
                {
                    var rim = bowl + Vector3.right * (PanRadius * 0.92f * k);
                    var mid = (h + rim) * 0.5f;
                    var len = Vector3.Distance(h, rim);
                    var cord = Piece(hang, PrimitiveType.Cube, "Шнур", mid, new Vector3(0.01f, len, 0.006f),
                                     Glowing(new Color(0.55f, 0.48f, 0.35f), 0.9f));
                    cord.transform.rotation = Quaternion.FromToRotation(Vector3.up, (h - rim).normalized);
                }
                var glow = Glowing(tone, 0.8f);
                Arc(hang, "Чаша", bowl, 0f, PanRadius, 90f, 270f, glow, 20);
                Piece(hang, PrimitiveType.Cube, "Край чаши", bowl + Vector3.up * 0.008f, new Vector3(PanRadius * 2.1f, 0.022f, 0.02f), brass);
                host._hangers.Add((end, hang));
                if (sx < 0f) host._panFor = glow; else host._panAgainst = glow;
            }

            var go = new GameObject("Свет весов");
            go.transform.SetParent(root, false);
            go.transform.position = root.position - Vector3.forward * 0.9f + Vector3.up * 0.2f;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 2.2f;
            light.intensity = 0.8f;
            light.color = new Color(0.85f, 0.80f, 0.92f);
            light.shadows = LightShadows.None;
            return beam;
        }

        /// <summary>
        /// Стеклянная бусина в язычке весов, в ней — маленькая душа (автор, 07.11: «было бы
        /// прикольно, если у весов в стрелке был стеклянный кружочек с маленькой душой»).
        /// Латунная оправа, стекло с бликом, внутри огонёк с ореолом — дышит и чуть ходит
        /// (<see cref="Breathe"/>). Качается вместе с коромыслом: душа — то, что взвешивают.
        /// </summary>
        private static void SoulBead(SoulCourt host, Transform beam, Vector3 at, Material brass)
        {
            const float r = 0.082f;
            Arc(beam, "Оправа бусины", at - Vector3.forward * 0.086f, r, r + 0.015f, 0f, 360f, brass, 48);

            // Душа — призрачек: голова, тельце, хвостик завитком и два тёмных глаза. Капля-огонёк
            // в прогоне w0711zf читалась каплей, не душой.
            var soul = new GameObject("Душа в бусине").transform;
            soul.SetParent(beam, false);
            soul.position = at;
            // Крупнее в 1,45 раза и светит мягче: при 1,4 сияние съедало глаза, душа в кадре
            // крупного плана была белым пятнышком в треть бусины (w0711zg).
            const float k = 1.45f;
            var ghost = Glowing(SoulTone, 0.95f);
            Piece(soul, PrimitiveType.Sphere, "Голова", at + Vector3.up * (0.014f * k), Vector3.one * (0.032f * k), ghost);
            Piece(soul, PrimitiveType.Sphere, "Тельце", at - Vector3.up * (0.008f * k), new Vector3(0.034f, 0.036f, 0.026f) * k, ghost);
            Piece(soul, PrimitiveType.Sphere, "Хвостик", at + new Vector3(0.008f, -0.028f, 0f) * k, new Vector3(0.018f, 0.022f, 0.016f) * k, ghost);
            Piece(soul, PrimitiveType.Sphere, "Кончик хвостика", at + new Vector3(0.017f, -0.038f, 0f) * k, new Vector3(0.010f, 0.012f, 0.010f) * k, ghost);
            var eye = Glowing(new Color(0.06f, 0.07f, 0.14f), 1f);
            foreach (float s in new[] { -1f, 1f })
                Piece(soul, PrimitiveType.Sphere, "Глаз", at + new Vector3(0.0075f * s * k, 0.016f * k, -0.0165f * k),
                      new Vector3(0.0075f, 0.0105f, 0.004f) * k, eye);

            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader != null)
            {
                // Ореол — мягкое пятно, сложением: огонёк светится сквозь стекло.
                var halo = new Material(shader) { name = "Ореол души" };
                var tex = Soft(32, false);
                halo.SetTexture("_BaseMap", tex);
                halo.mainTexture = tex;
                halo.SetFloat("_Surface", 1f);
                halo.SetFloat("_Blend", 2f);
                halo.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                halo.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                halo.SetFloat("_ZWrite", 0f);
                halo.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                halo.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 2;
                halo.SetColor("_BaseColor", new Color(SoulTone.r, SoulTone.g, SoulTone.b, 0.35f));
                Piece(soul, PrimitiveType.Quad, "Ореол", at + Vector3.forward * 0.03f, Vector3.one * 0.12f, halo);

                // Стекло: бледное, почти прозрачное, обычным смешиванием поверх огонька.
                var glass = new Material(shader) { name = "Стекло бусины" };
                glass.SetFloat("_Surface", 1f);
                glass.SetFloat("_Blend", 0f);
                glass.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                glass.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                glass.SetFloat("_ZWrite", 0f);
                glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                glass.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 1;
                glass.SetColor("_BaseColor", new Color(0.62f, 0.74f, 0.86f, 0.14f));
                Piece(beam, PrimitiveType.Sphere, "Стекло", at, Vector3.one * (r * 2f), glass);
            }
            // Блик — белая точка вверху слева: так стекло читается стеклом.
            Piece(beam, PrimitiveType.Sphere, "Блик", at + new Vector3(-0.034f, 0.036f, -0.088f), new Vector3(0.018f, 0.018f, 0.004f),
                  Glowing(Color.white, 1.1f));
            Piece(beam, PrimitiveType.Sphere, "Блик малый", at + new Vector3(-0.045f, 0.017f, -0.088f), new Vector3(0.008f, 0.008f, 0.003f),
                  Glowing(Color.white, 0.9f));

            host._soul = soul;
            host._soulAt = soul.localPosition;
        }

        /// <summary>Душа в бусине дышит: огонёк пульсирует, сама чуть ходит вверх-вниз и вбок.</summary>
        private void Breathe(float now)
        {
            if (_soul == null) return;
            _soul.localPosition = _soulAt + new Vector3(0.006f * Mathf.Sin(now * 1.3f), 0.008f * Mathf.Sin(now * 2.1f), 0f);
            _soul.localScale = Vector3.one * (1f + 0.06f * Mathf.Sin(now * 3.7f));
        }

        /// <summary>
        /// Плоская дуга кольца в плоскости зала, лицом к камере (камера смотрит вдоль +z):
        /// радиусы <paramref name="r0"/>–<paramref name="r1"/>, углы по часовой от верха.
        /// <paramref name="tooth"/> — зубцы по внешнему краю (через шаг выше на столько).
        /// </summary>
        private static GameObject Arc(Transform parent, string name, Vector3 centre, float r0, float r1,
                                      float from, float to, Material material, int steps = 24, float tooth = 0f)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.position = centre;
            go.transform.rotation = Quaternion.identity;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            for (int i = 0; i <= steps; i++)
            {
                float a = Mathf.Lerp(from, to, i / (float)steps) * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f);
                float outer = r1 + (tooth > 0f && i % 2 == 1 ? tooth : 0f);
                verts.Add(dir * r0);
                verts.Add(dir * outer);
                if (i == 0) continue;
                int v = verts.Count - 4;
                // По часовой, как видит камера: лицом к ней.
                tris.Add(v); tris.Add(v + 1); tris.Add(v + 3);
                tris.Add(v); tris.Add(v + 3); tris.Add(v + 2);
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        /// <summary>Чаши висят отвесно за концами коромысла; перевесившая разгорается.</summary>
        private void Hang()
        {
            foreach (var (end, hang) in _hangers)
            {
                if (end == null || hang == null) continue;
                hang.position = end.position;
                hang.rotation = hang.parent != null ? hang.parent.rotation : Quaternion.identity;
            }
            float t = Mathf.Clamp(_angle / MaxTilt, -1f, 1f);
            if (_panFor != null) _panFor.color = ForOrderTone * (0.7f + 0.8f * Mathf.Max(0f, t));
            if (_panAgainst != null) _panAgainst.color = AgainstTone * (0.7f + 0.8f * Mathf.Max(0f, -t));
        }

        /// <summary>Сила света на говорящем: при 2,6 его на кадрах 05.11 не было видно — до судьи три метра.</summary>
        private const float SpotPower = 14f;

        /// <summary>Свет сверху на говорящего — один на весь суд, переезжает от судьи к судье.</summary>
        private static Light Spotlight(Transform parent)
        {
            var go = new GameObject("Свет на говорящего");
            go.transform.SetParent(parent, false);
            var light = go.AddComponent<Light>();
            light.type = LightType.Spot;
            light.spotAngle = 34f;
            light.innerSpotAngle = 16f;
            light.range = 6f;
            light.intensity = 0f;
            light.shadows = LightShadows.None;
            Shaft(light);
            return light;
        }

        // Луч в воздухе от фонаря к говорящему (автор, 06.11: «на говорящего судью
        // должен светить луч света»). Свет судью освещал, но тумана в зале нет —
        // и самого света не было видно. Клин сложением цвета: узкий у фонаря,
        // широкий внизу, края мягкие; всегда лицом к камере (Face).
        private static Transform _shaft;
        private static Light _shaftLight;
        private static Material _shaftMat;
        private const float ShaftLength = 3.0f, ShaftAlpha = 0.2f;

        private static void Shaft(Light spot)
        {
            if (!Application.isPlaying) return;   // в сцене просмотра материал из кода не сохранится — был бы розовый клин
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) return;
            var mat = Additive(shader, "Луч");   // сложение: луч светит, а не застилает

            // Пять столбцов поперёк (края гаснут), шесть рядов вдоль (книзу тише).
            float[] across = { -1f, -0.45f, 0f, 0.45f, 1f };
            float[] bright = { 0f, 0.55f, 1f, 0.55f, 0f };
            const int rows = 6;
            var verts = new List<Vector3>();
            var cols = new List<Color>();
            var tris = new List<int>();
            for (int r = 0; r <= rows; r++)
            {
                float k = r / (float)rows;
                float half = Mathf.Lerp(0.07f, 0.62f, k);
                // Верх гаснет: над средними судьями луч шёл прямо перед весами. Свет собирается вокруг судьи.
                float fade = Mathf.Lerp(1f, 0.35f, k) * Mathf.Clamp01((k - 0.3f) * 3.3f);
                for (int c = 0; c < across.Length; c++)
                {
                    verts.Add(new Vector3(across[c] * half, 0f, k * ShaftLength));
                    cols.Add(new Color(1f, 1f, 1f, bright[c] * fade));
                }
            }
            int w = across.Length;
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < w - 1; c++)
                {
                    int a = r * w + c;
                    tris.AddRange(new[] { a, a + w, a + 1, a + 1, a + w, a + w + 1 });
                }
            var mesh = new Mesh { name = "Луч" };
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();

            var go = new GameObject("Луч");
            go.transform.SetParent(spot.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            _shaft = go.transform;
            _shaftLight = spot;
            _shaftMat = mat;
            _dustMat = Dust(spot.transform, shader);
        }

        // Пылинки в луче говорящего — только вокруг него: красиво, и взгляд сам идёт к тому, кто говорит.
        private static Material _dustMat;

        private static Material Dust(Transform spot, Shader shader, float along = 1.9f, float radius = 0.6f, float rate = 18f)
        {
            var mat = new Material(shader) { name = "Пылинки" };
            var tex = Soft(16, false);
            mat.SetTexture("_BaseMap", tex);
            mat.mainTexture = tex;
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 2f);
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            mat.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0f));

            var go = new GameObject("Пылинки в луче");
            go.transform.SetParent(spot, false);
            go.transform.localPosition = new Vector3(0f, 0f, along);   // у головы судьи; у луча с высоты — у подсудимого
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.duration = 6f;
            main.useUnscaledTime = true;   // суд идёт при стоящем мире
            main.startLifetime = new ParticleSystem.MinMaxCurve(3f, 5.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0f, 0.03f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.032f);
            main.startColor = new Color(1f, 0.95f, 0.85f, 1f);
            main.maxParticles = Mathf.CeilToInt(rate * 5f);
            main.simulationSpace = ParticleSystemSimulationSpace.Local;   // свет переехал — и пыль с ним
            var emission = ps.emission;
            emission.rateOverTime = rate;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = radius;
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.06f;
            noise.frequency = 0.6f;
            var colour = ps.colorOverLifetime;
            colour.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0.6f, 0.6f), new GradientAlphaKey(0f, 1f) });
            colour.color = new ParticleSystem.MinMaxGradient(g);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
            return mat;
        }

        /// <summary>Мягкое пятно: ровное (пылинка) или с рваным краем (туман).</summary>
        private static Texture2D Soft(int size, bool ragged)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size - 0.5f, dy = (y + 0.5f) / size - 0.5f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                    float n = ragged ? Mathf.Lerp(0.35f, 1f, Mathf.PerlinNoise(x * 0.08f, y * 0.08f) * 0.65f
                                                            + Mathf.PerlinNoise(x * 0.21f + 3f, y * 0.21f) * 0.35f) : 1f;
                    float a = Mathf.Clamp01(1f - d) * n;
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            t.Apply();
            return t;
        }

        /// <summary>
        /// Туман у пола и свет кадра: свечение огней и тёмные края (автор, 06.11: «накинуть
        /// эфектов, чтобы выглядело красиво и загадочно» — «но главное, чтобы было понятно»).
        /// Туман — ниже кафедр, края — темнее середины: весы, компас и подписи остаются
        /// самым ясным в кадре. Подписи — поверх кадра, их свет кадра не трогает.
        /// </summary>
        private static void Atmosphere(Transform t)
        {
            if (!Application.isPlaying) return;
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader != null)
            {
                var mat = new Material(shader) { name = "Туман суда" };
                var tex = Soft(64, true);
                mat.SetTexture("_BaseMap", tex);
                mat.mainTexture = tex;
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

                var go = new GameObject("Туман у пола");
                go.transform.SetParent(t, false);
                go.transform.position = Hall + new Vector3(0f, 0.12f, 1.4f);
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.loop = true;
                main.prewarm = true;
                main.duration = 20f;
                main.useUnscaledTime = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(14f, 22f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.01f, 0.05f);
                main.startSize = new ParticleSystem.MinMaxCurve(1.2f, 2.0f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startColor = new Color(0.55f, 0.60f, 0.78f, 0.08f);
                main.maxParticles = 70;
                var emission = ps.emission;
                emission.rateOverTime = 3.5f;
                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(9f, 0.1f, 5.5f);
                shape.randomDirectionAmount = 1f;
                var colour = ps.colorOverLifetime;
                colour.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                          new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
                colour.color = new ParticleSystem.MinMaxGradient(g);
                var spin = ps.rotationOverLifetime;
                spin.enabled = true;
                spin.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.sharedMaterial = mat;
                r.renderMode = ParticleSystemRenderMode.Billboard;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                ps.Play();
            }

            // Свет кадра — на время суда: объём уходит вместе с залом.
            var vol = new GameObject("Свет кадра суда").AddComponent<UnityEngine.Rendering.Volume>();
            vol.transform.SetParent(t, false);
            vol.isGlobal = true;
            vol.priority = 200f;
            var profile = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
            var bloom = profile.Add<UnityEngine.Rendering.Universal.Bloom>(true);
            bloom.intensity.Override(0.9f);
            bloom.threshold.Override(0.85f);
            bloom.scatter.Override(0.7f);
            var vignette = profile.Add<UnityEngine.Rendering.Universal.Vignette>(true);
            vignette.intensity.Override(0.24f);
            vignette.smoothness.Override(0.55f);
            vignette.color.Override(Color.black);
            vol.sharedProfile = profile;
        }

        /// <summary>Свет в воздухе: прозрачный, сложением цвета, виден с обеих сторон.</summary>
        private static Material Additive(Shader shader, string name)
        {
            var mat = new Material(shader) { name = name };
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 2f);
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            mat.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0f));
            return mat;
        }

        // Луч с высоты на подсудимого — для первого кадра, снизу. Две скрещённые
        // полосы сложением цвета: объём виден с любой стороны, поворачивать к камере
        // не надо. К общему плану гаснет (SunbeamFade): там он лёг бы поперёк весов.
        private static readonly List<(Material mat, Color full)> _sunbeam = new();

        // Место приказа в зале (TakeSeat): его свет гаснет вместе со свечой приказа при отказе.
        private static Light _seatFire, _seatSpot;
        private static Transform _seatFlame;
        private static Material _seatBeam;

        private static void Sunbeam(Transform parent, Vector3 from, Vector3 to)
        {
            _sunbeam.Clear();
            if (!Application.isPlaying) return;   // в сцене просмотра материал из кода не сохранится
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) return;
            var mat = BeamMesh(parent, from, to, "Луч с высоты", shader, 0.32f, 0.62f, out var go);
            float length = Vector3.Distance(from, to);

            var full = new Color(0.78f, 0.85f, 1f, 0.12f);
            mat.SetColor("_BaseColor", full);
            _sunbeam.Add((mat, full));
            var dust = Dust(go, shader, length - 1.5f, 1.1f, 30f);
            var mote = new Color(0.90f, 0.93f, 1f, 0.8f);
            dust.SetColor("_BaseColor", mote);
            _sunbeam.Add((dust, mote));
        }

        /// <summary>Столб света из двух скрещённых полос: сверху выходит из тьмы, у пола слабеет.</summary>
        private static Material BeamMesh(Transform parent, Vector3 from, Vector3 to, string name, Shader shader,
                                         float near, float far, out Transform beam)
        {
            var mat = Additive(shader, name);
            float length = Vector3.Distance(from, to);

            // Пять столбцов поперёк (края гаснут), восемь рядов вдоль: сверху выходит
            // из тьмы, у пола слабеет — ни начала, ни конца не видно.
            float[] across = { -1f, -0.4f, 0f, 0.4f, 1f };
            float[] bright = { 0f, 0.6f, 1f, 0.6f, 0f };
            const int rows = 8;
            var verts = new List<Vector3>();
            var cols = new List<Color>();
            var tris = new List<int>();
            int w = across.Length;
            for (int plane = 0; plane < 2; plane++)
            {
                int start = verts.Count;
                for (int r = 0; r <= rows; r++)
                {
                    float k = r / (float)rows;
                    float half = Mathf.Lerp(near, far, k);
                    float fade = Mathf.Clamp01(k * 2.5f) * Mathf.Lerp(1f, 0.3f, Mathf.InverseLerp(0.85f, 1f, k));
                    for (int c = 0; c < w; c++)
                    {
                        float a = across[c] * half;
                        verts.Add(plane == 0 ? new Vector3(a, 0f, k * length) : new Vector3(0f, a, k * length));
                        cols.Add(new Color(1f, 1f, 1f, bright[c] * fade));
                    }
                }
                for (int r = 0; r < rows; r++)
                    for (int c = 0; c < w - 1; c++)
                    {
                        int a = start + r * w + c;
                        tris.AddRange(new[] { a, a + w, a + 1, a + 1, a + w, a + w + 1 });
                    }
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();

            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(to - from));
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            beam = go.transform;
            return mat;
        }

        private static IEnumerator Fade(Material mat, float seconds)
        {
            Color full = mat.GetColor("_BaseColor");
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                if (mat == null) yield break;
                var c = full; c.a *= 1f - Mathf.SmoothStep(0f, 1f, t / seconds);
                mat.SetColor("_BaseColor", c);
                yield return null;
            }
            if (mat != null) { var c = full; c.a = 0f; mat.SetColor("_BaseColor", c); }
        }

        private static IEnumerator SunbeamFade(float hold, float seconds)
        {
            yield return new WaitForSecondsRealtime(hold);
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                float k = 1f - Mathf.SmoothStep(0f, 1f, t / seconds);
                foreach (var (mat, full) in _sunbeam)
                    if (mat != null) { var c = full; c.a *= k; mat.SetColor("_BaseColor", c); }
                yield return null;
            }
            foreach (var (mat, full) in _sunbeam)
                if (mat != null) { var c = full; c.a = 0f; mat.SetColor("_BaseColor", c); }
        }

        /// <summary>
        /// Колокол суда: тот же, что бьёт тревогу в лагере, но ниже — и под сводами,
        /// с долгим эхом. Бьёт, когда открывается зал, и на вердикте.
        /// </summary>
        private static void Toll(Transform hall, float pitch, float volume)
        {
            if (hall == null || !Application.isPlaying) return;
            var clip = Resources.Load<AudioClip>("Sounds/Bell/Strike0");
            if (clip == null) return;
            var go = new GameObject("Колокол суда");
            go.transform.SetParent(hall, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.ignoreListenerPause = true;
            src.pitch = pitch;
            src.volume = volume;
            src.clip = clip;
            go.AddComponent<AudioReverbFilter>().reverbPreset = AudioReverbPreset.Arena;
            src.Play();
        }

        /// <summary>Луч — лицом к камере (вокруг своей оси) и ярок, как сам свет.</summary>
        private static void Face()
        {
            if (_shaft == null || _shaftLight == null || _shaftMat == null) return;
            var eye = Camera.main;
            if (eye == null) return;
            Vector3 axis = _shaftLight.transform.forward;
            Vector3 toEye = Vector3.ProjectOnPlane(eye.transform.position - _shaft.position, axis);
            if (toEye.sqrMagnitude > 1e-4f) _shaft.rotation = Quaternion.LookRotation(axis, toEye);
            Color c = _shaftLight.color;
            float k = Mathf.Clamp01(_shaftLight.intensity / SpotPower);
            c.a = ShaftAlpha * k;
            _shaftMat.SetColor("_BaseColor", c);
            if (_dustMat != null)
            {
                Color dust = Color.Lerp(Color.white, _shaftLight.color, 0.5f);
                dust.a = 0.85f * k;
                _dustMat.SetColor("_BaseColor", dust);
            }
        }

        /// <summary>Поставить свет над судьёй: сверху и чуть спереди, его цвета.</summary>
        private static void Aim(Light spot, Judge j)
        {
            Vector3 dir = Flat(j.Seat - Hall);
            // Почти прямо над судьёй: фонарь в 0,9 м перед ним клал верх луча на соседа (кадры 06.11).
            Vector3 at = j.Seat - dir * 0.3f + Vector3.up * 3.4f;
            spot.transform.SetPositionAndRotation(at, Quaternion.LookRotation(j.Seat + Vector3.up * 1.0f - at));
            spot.color = Color.Lerp(new Color(0.78f, 0.80f, 0.92f), Glow(j.Module), 0.35f);
        }

        private static IEnumerator SpotOn(Light spot, Judge j)
        {
            if (spot == null) yield break;
            Aim(spot, j);
            for (float t = 0f; t < 0.35f; t += Time.unscaledDeltaTime)
            {
                if (spot == null) yield break;
                spot.intensity = Mathf.Lerp(0f, SpotPower, t / 0.35f);
                yield return null;
            }
            if (spot != null) spot.intensity = SpotPower;
        }

        private static IEnumerator SpotOff(Light spot)
        {
            if (spot == null) yield break;
            float from = spot.intensity;
            for (float t = 0f; t < 0.5f; t += Time.unscaledDeltaTime)
            {
                if (spot == null) yield break;
                spot.intensity = Mathf.Lerp(from, 0f, t / 0.5f);
                yield return null;
            }
            if (spot != null) spot.intensity = 0f;
        }

        /// <summary>Вердикт: сильная сторона разгорается, слабая никнет.</summary>
        private static IEnumerator Settle(Judge j, bool won)
        {
            if (j.Fire == null) yield break;
            float from = j.Fire.intensity, to = won ? from * 1.25f : from * 0.2f;
            Vector3 size = j.Flame != null ? j.Flame.localScale : Vector3.one;
            for (float t = 0f; t < 0.9f; t += Time.unscaledDeltaTime)
            {
                if (j.Fire == null) yield break;
                float k = Mathf.SmoothStep(0f, 1f, t / 0.9f);
                j.Fire.intensity = Mathf.Lerp(from, to, k);
                if (j.Flame != null) j.Flame.localScale = size * Mathf.Lerp(1f, won ? 1.15f : 0.45f, k);
                yield return null;
            }
        }

        // ──────────────────────────────────
        // Жесты
        // ──────────────────────────────────

        /// <summary>Короткий кивок — «воздерживаюсь».</summary>
        private static IEnumerator Nod(Judge j)
        {
            for (float t = 0f; t < 0.6f; t += Time.unscaledDeltaTime)
            {
                if (j.Waist == null) yield break;
                j.Waist.localRotation = Quaternion.Euler(12f * Mathf.Sin(t / 0.6f * Mathf.PI), 0f, 0f);
                yield return null;
            }
            if (j.Waist != null) j.Waist.localRotation = Quaternion.identity;
        }

        /// <summary>Движение тела судьи, если у его модели такое есть.</summary>
        private static void Play(Judge j, string state)
        {
            if (j.Anims == null) return;
            int hash = Animator.StringToHash(state);
            // В покой — не с начала круга: иначе вернувшиеся разом снова дышат в такт.
            float offset = state == "Idle" ? (System.Array.IndexOf(Voices, j.Module) * 0.618034f + 0.2f) % 1f : 0f;
            foreach (var a in j.Anims)
                if (a != null && a.runtimeAnimatorController != null && a.HasState(0, hash))
                    a.CrossFade(hash, 0.12f, 0, offset);   // доля длины клипа, не секунды
        }

        /// <summary>
        /// Приветствие — у каждого голоса своё (автор, 05.11: «приветственные
        /// анимации, желательно разные»): движение тела и жест корпусом в поясе.
        /// Верность и Совесть кланяются, Гордыня откидывается, Гнев подаётся
        /// вперёд, Зависть косится, Лень садится.
        /// </summary>
        private static IEnumerator Greet(Judge j, float hold)
        {
            string state = "Idle";
            float pitch = 0f, roll = 0f, seconds = 1.6f;
            int beats = 1;
            switch (j.Module)
            {
                case "Loyalty":  pitch = 32f; seconds = 1.7f; break;                    // поклон владыке
                case "Morality": pitch = 42f; seconds = 2.0f; break;                    // глубокий поклон
                case "Patience": pitch = 20f; seconds = 2.6f; break;                    // медленный поклон
                case "Fear":     pitch = -9f; seconds = 0.5f; beats = 2; break;         // вздрагивает
                case "Memory":   state = "Talk"; pitch = 9f; break;                     // кивает, вспоминая
                case "Virtue":   state = "Gather"; pitch = 14f; break;                  // протягивает руку
                case "Greed":    state = "Gather"; pitch = 6f; seconds = 1.2f; break;   // сгребает
                case "Pride":    state = "Challenge"; pitch = -11f; seconds = 1.9f; break; // нос кверху
                case "Wrath":    state = "Draw"; pitch = 14f; seconds = 0.9f; break;    // рывок вперёд
                case "Envy":     state = "Talk"; roll = 11f; seconds = 1.8f; break;     // косится по сторонам
                case "Lust":     state = "Strum"; roll = 7f; seconds = 2.0f; beats = 2; break; // покачивается
                case "Gluttony": state = "Dig"; pitch = 16f; break;                     // тянется к блюду
                case "Sloth":    state = "Sit"; seconds = 1.8f; break;                  // садится — лень вставать
            }
            // Если приветствие короткое, жест полностью помещается в его кадр.
            const float rest = 0.6f;
            seconds = Mathf.Min(seconds, (hold - rest) / beats);
            Play(j, state);
            for (int b = 0; b < beats; b++)
            {
                for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
                {
                    if (j.Waist == null) yield break;
                    float k = t / seconds;
                    // Туда — задержка — обратно; покачивание — синусом.
                    float lean = k < 0.3f ? Mathf.SmoothStep(0f, 1f, k / 0.3f)
                               : k < 0.65f ? 1f : Mathf.SmoothStep(1f, 0f, (k - 0.65f) / 0.35f);
                    float sway = Mathf.Sin(k * Mathf.PI * 2f);
                    j.Waist.localRotation = Quaternion.Euler(pitch * lean, 0f, roll * sway);
                    yield return null;
                }
            }
            if (j.Waist != null) j.Waist.localRotation = Quaternion.identity;
            yield return new WaitForSecondsRealtime(rest);
            Play(j, "Idle");
        }

        /// <summary>Свеча: воск, огонёк и свет. Возвращает свет; огонёк — в <paramref name="flame"/>.</summary>
        private static Light Candle(Transform parent, Vector3 at, float tall, Color colour, Material wax, out Transform flame,
                                    float bright = 1.3f)
        {
            Piece(parent, PrimitiveType.Cylinder, "Свеча", at + Vector3.up * (tall * 0.5f), new Vector3(0.055f, tall * 0.5f, 0.055f), wax);

            // Огонёк судьи — не пересвечен: пересвет съедал цвет, и все огни были белыми (кадры 05.11).
            var tip = Piece(parent, PrimitiveType.Sphere, "Огонёк", at + Vector3.up * (tall + 0.03f), new Vector3(0.035f, 0.06f, 0.035f), Glowing(colour, bright));
            flame = tip.transform;

            var go = new GameObject("Свет свечи");
            go.transform.SetParent(parent, false);
            go.transform.position = at + Vector3.up * (tall + 0.1f);
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = colour;
            light.range = 2.6f;
            light.shadows = LightShadows.None;
            return light;
        }

        private static GameObject Piece(Transform parent, PrimitiveType type, string name, Vector3 at, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null) { if (Application.isPlaying) Destroy(col); else DestroyImmediate(col); }
            go.transform.SetParent(parent, false);
            go.transform.position = at;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        private static Material Lit(Color colour, float smooth)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var m = new Material(shader) { color = colour };
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smooth);
            return m;
        }

        private static Material Glowing(Color colour, float bright = 1.3f)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            return new Material(shader) { color = colour * bright };
        }

        /// <summary>Цвет голоса: у греха — его цвет, у прочих — свой.</summary>
        internal static Color Glow(string module)
        {
            switch (module)
            {
                case "Greed":    return SinPalette.Of(SinType.Greed);
                case "Pride":    return SinPalette.Of(SinType.Pride);
                case "Wrath":    return SinPalette.Of(SinType.Wrath);
                case "Envy":     return SinPalette.Of(SinType.Envy);
                case "Lust":     return SinPalette.Of(SinType.Lust);
                case "Gluttony": return SinPalette.Of(SinType.Gluttony);
                case "Sloth":    return SinPalette.Of(SinType.Sloth);
                case "Memory":   return new Color(0.40f, 0.62f, 1f);
                case "Loyalty":  return new Color(1f, 0.74f, 0.22f);
                case "Fear":     return new Color(0.45f, 0.80f, 0.50f);
                case "Patience": return new Color(0.35f, 0.52f, 1f);
                case "Morality": return new Color(0.95f, 0.95f, 0.92f);
                case "Virtue":   return new Color(0.35f, 0.88f, 0.85f);
                default:         return new Color(0.9f, 0.85f, 0.75f);
            }
        }

        // ──────────────────────────────────
        // Огни
        // ──────────────────────────────────

        /// <summary>Огонь судьи разгорается до силы его голоса.</summary>
        private static IEnumerator Flare(Judge j, float share)
        {
            if (j.Fire == null) yield break;
            float from = j.Fire.intensity;
            float to = Mathf.Lerp(0.6f, 2.6f, Mathf.Clamp01(share));
            Vector3 size = j.Flame != null ? j.Flame.localScale : Vector3.one;
            for (float t = 0f; t < 0.7f; t += Time.unscaledDeltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / 0.7f);
                if (j.Fire == null) yield break;
                j.Fire.intensity = Mathf.Lerp(from, to, k);
                if (j.Flame != null) j.Flame.localScale = size * Mathf.Lerp(1f, 1f + share * 0.9f, k);
                yield return null;
            }
        }

        /// <summary>Свеча приказа гаснет — как огни отрядов в шаре: вспышка и провал.</summary>
        private static IEnumerator Die(Light fire, Transform flame)
        {
            float start = fire.intensity;
            const float seconds = 1.4f;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                if (fire == null) yield break;
                float k = t / seconds;
                fire.intensity = start * (k < 0.25f ? Mathf.Lerp(1f, 2.2f, k / 0.25f) : Mathf.Lerp(2.2f, 0f, (k - 0.25f) / 0.75f));
                yield return null;
            }
            if (fire != null) fire.intensity = 0f;
            if (flame != null) flame.gameObject.SetActive(false);
        }

        private static IEnumerator Blaze(Light fire)
        {
            float start = fire.intensity;
            for (float t = 0f; t < 0.9f; t += Time.unscaledDeltaTime)
            {
                if (fire == null) yield break;
                fire.intensity = Mathf.Lerp(start, start * 2.2f, Mathf.SmoothStep(0f, 1f, t / 0.9f));
                yield return null;
            }
        }

        // ──────────────────────────────────
        // Мелочи
        // ──────────────────────────────────

        private static Vector3 Head(Warrior w)
        {
            float scale = Dialogue.DialogueCameraController.Scale(w.transform, out float ground);
            return new Vector3(w.transform.position.x, ground, w.transform.position.z)
                 + Vector3.up * (1.62f * scale);
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude < 1e-4f ? Vector3.forward : v.normalized;
        }

        /// <summary>Свет мира на время суда: гаснет и возвращается тем же, что был.</summary>
        private sealed class Darkness
        {
            private Camera _eye;
            private CameraClearFlags _clear;
            private Color _background;
            private UnityEngine.Rendering.AmbientMode _ambientMode;
            private Color _ambient, _sky, _equator, _groundColor;
            private float _ambientIntensity, _reflections;
            private bool _fog;
            private readonly List<(Light light, bool on)> _suns = new();
            private UnityEngine.Rendering.Universal.UniversalAdditionalCameraData _data;
            private bool _post;

            public static Darkness Fall(Camera eye)
            {
                var d = new Darkness { _eye = eye };
                if (eye != null) { d._clear = eye.clearFlags; d._background = eye.backgroundColor; }
                d._ambientMode = RenderSettings.ambientMode;
                d._ambient = RenderSettings.ambientLight;
                d._sky = RenderSettings.ambientSkyColor;
                d._equator = RenderSettings.ambientEquatorColor;
                d._groundColor = RenderSettings.ambientGroundColor;
                d._ambientIntensity = RenderSettings.ambientIntensity;
                d._reflections = RenderSettings.reflectionIntensity;
                d._fog = RenderSettings.fog;

                if (eye != null) { eye.clearFlags = CameraClearFlags.SolidColor; eye.backgroundColor = Color.black; }
                // Свечение и тёмные края суда — через обработку кадра; вернуть, как была.
                if (eye != null && eye.TryGetComponent(out d._data)) { d._post = d._data.renderPostProcessing; d._data.renderPostProcessing = true; }
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.018f, 0.016f, 0.024f);
                RenderSettings.reflectionIntensity = 0f;
                RenderSettings.fog = false;
                foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l != null && l.type == LightType.Directional) { d._suns.Add((l, l.enabled)); l.enabled = false; }
                return d;
            }

            public void Rise()
            {
                if (_eye != null) { _eye.clearFlags = _clear; _eye.backgroundColor = _background; }
                if (_data != null) _data.renderPostProcessing = _post;
                RenderSettings.ambientMode = _ambientMode;
                RenderSettings.ambientLight = _ambient;
                RenderSettings.ambientSkyColor = _sky;
                RenderSettings.ambientEquatorColor = _equator;
                RenderSettings.ambientGroundColor = _groundColor;
                RenderSettings.ambientIntensity = _ambientIntensity;
                RenderSettings.reflectionIntensity = _reflections;
                RenderSettings.fog = _fog;
                foreach (var (light, on) in _suns) if (light != null) light.enabled = on;
            }
        }

        /// <summary>Темнота поверх мира, но под полосами: влёт в голову и выход из неё.</summary>
        private sealed class Fader
        {
            private GameObject _root;
            private Image _black;

            public static Fader Make(UI.Letterbox box)
            {
                var f = new Fader();
                f._root = new GameObject("Суд души — темнота", typeof(Canvas));
                var canvas = f._root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                var under = box != null ? box.GetComponentInParent<Canvas>() : null;
                canvas.sortingOrder = under != null ? under.rootCanvas.sortingOrder - 1 : 90;

                var go = new GameObject("Тьма", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(f._root.transform, false);
                var rt = (RectTransform)go.transform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = rt.offsetMax = Vector2.zero;
                f._black = go.GetComponent<Image>();
                f._black.color = new Color(0f, 0f, 0f, 0f);
                f._black.raycastTarget = false;
                return f;
            }

            /// <summary>
            /// Влёт в голову: темнеет и со временем, и с близостью — черно раньше, чем камера
            /// войдёт в лицо. Автор, 06.11: «в голове должно быть темно», а была прозрачность:
            /// изнутри голова не рисуется, и сквозь неё на миг проступали мир и суд.
            /// </summary>
            public IEnumerator Dive(Camera eye, Vector3 head, float seconds)
            {
                if (_black == null) yield break;
                float from = _black.color.a;
                // Лицо — в ~0.15 м от середины головы; черно, пока до него дальше ближней плоскости камеры.
                float dark = Mathf.Max(0.5f, (eye != null ? eye.nearClipPlane : 0.3f) + 0.25f);
                for (float t = 0f; ; t += Time.unscaledDeltaTime)
                {
                    if (_black == null || eye == null) yield break;
                    float byTime = Mathf.Lerp(from, 1f, Mathf.SmoothStep(0f, 1f, t / seconds));
                    float byNear = 1f - Mathf.InverseLerp(dark, dark + 0.7f, Vector3.Distance(eye.transform.position, head));
                    float a = Mathf.Max(byTime, byNear);
                    _black.color = new Color(0f, 0f, 0f, a);
                    if (a >= 0.999f) yield break;
                    yield return null;
                }
            }

            public IEnumerator To(float alpha, float seconds)
            {
                if (_black == null) yield break;
                float from = _black.color.a;
                for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
                {
                    if (_black == null) yield break;
                    _black.color = new Color(0f, 0f, 0f, Mathf.Lerp(from, alpha, Mathf.SmoothStep(0f, 1f, t / seconds)));
                    yield return null;
                }
                if (_black != null) _black.color = new Color(0f, 0f, 0f, alpha);
            }

            public void Drop()
            {
                if (_root != null) Object.Destroy(_root);
            }
        }
    }
}
