// Assets/Scripts/Gameplay/RatBanner.cs
// Перевод: текст через Loc
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Sinbinder.Core;
using Sinbinder.UI;

namespace Sinbinder.Gameplay
{
    /// <summary>
    /// Знамя «Крыс» — имя отряда (docs/32-CAMP.md §12). Автор, 23 октября:
    /// музыке «Крыс» не хватает «явного образа» — «кто-то из лагеря стоял
    /// со знаменем, где изображена голова крысы, и предложил Игроку назваться
    /// Крысами»; «если он погибает, можно подбежать и забрать знамя. Тогда оно
    /// будет в склепе»; «если Хорь выживет — то пускай сам и носится со своим
    /// знаменем».
    ///
    /// Три вещи:
    /// 1. <b>Сцена у огня.</b> Провожатый дошёл, в лагере стихло — Хорь подходит
    ///    сам и предлагает имя. Ответ — отношение, а не исход: имя их, а не его,
    ///    и «нет» его не отменяет (приказ — один голос, docs/02-AOS.md).
    /// 2. <b>Знамя носят.</b> Вещь гардероба на спине того, кто несёт
    ///    (<c>wear.py</c> <c>rat_banner</c>), и идёт с ним само — в набег,
    ///    в бегство, в склеп. Носящий пал — знамя остаётся воткнутым там, где он
    ///    упал; Греховод подошёл — поднял и несёт дальше сам.
    /// 3. <b>Кто донёс — с тем и в склепе.</b> Носящий — имя из состава
    ///    (<see cref="SquadRoster"/> переносит отряд между сценами по именам);
    ///    спавнер надевает знамя, когда тело встало (<see cref="Dress"/>).
    ///
    /// Ставит себя спавнер отряда (<see cref="PrologueCampSpawner"/>) — в лагере
    /// и в склепе; сцену пересобирать не нужно.
    /// </summary>
    public class RatBanner : MonoBehaviour
    {
        /// <summary>Вещь гардероба (<see cref="Wardrobe"/>, кость Chest).</summary>
        public const string Item = "RatBanner";

        /// <summary>Знаменосец — вор, знамя из краденой ткани Ордена (32-CAMP §12, решение автора).</summary>
        public static readonly string Bearer = Loc.N("Одноглазый Хорь");

        /// <summary>Кто несёт — имя из состава. Пусто — знамя у Греховода или потеряно.</summary>
        public static string Holder { get; private set; } = Bearer;

        /// <summary>Несёт Греховод: поднял за павшим.</summary>
        public static bool BySinbinder { get; private set; }

        /// <summary>Сцена у огня прошла (или пропущена — Хоря в лагере не было).</summary>
        public static bool Named { get; private set; }

        /// <summary>Ответы на экране, Хорь ждёт выбора. Прогон снимает по нему кадр 3 постоянного списка (58-ROADMAP).</summary>
        public static bool Asking { get; private set; }

        /// <summary>Воткнутое знамя — пало с носящим и ещё не поднято; иначе null. Для прогона.</summary>
        public static GameObject Planted => _dropped;

        /// <summary>Где воткнуто — у древка, на земле. Для прогона.</summary>
        public static Vector3 PlantedAt => _droppedAt;

        /// <summary>Сколько уже сказали о знамени над головой (<see cref="Opinions"/>). Для прогона.</summary>
        public static int OpinionsSaid { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Rearm() => Reset();

        /// <summary>Новая игра: знамя снова у Хоря, имени ещё нет.</summary>
        public static void Reset()
        {
            Holder = Bearer;
            BySinbinder = false;
            Named = false;
            Asking = false;
            OpinionsSaid = 0;
            _worn = null;
            _dropped = null;
        }

        internal static SavedRatBanner CaptureCustody() =>
            BySinbinder ? SavedRatBanner.WithHero :
            !string.IsNullOrEmpty(Holder) ? SavedRatBanner.WithBearer :
            _dropped != null ? SavedRatBanner.Planted : SavedRatBanner.Unclaimed;

        internal static void RestoreCustody(SavedRatBanner saved, bool dressNow)
        {
            // There was no ownership record in old saves. Keep the original bearer rule;
            // never infer a pickup merely because the bearer is absent from the roster.
            var next = saved == SavedRatBanner.Legacy ? SavedRatBanner.WithBearer : saved;
            // Do not reuse another slot's reachable prop for a flag left behind on a different map.
            // An in-place reload of the same planted state leaves the scene's own prop interactable.
            if (next != CaptureCustody())
            {
                RemoveVisual(ref _worn);
                RemoveVisual(ref _dropped);
                BySinbinder = next == SavedRatBanner.WithHero;
                Holder = next == SavedRatBanner.WithBearer ? Bearer : null;
            }
            if (dressNow) Heal();
        }

        private static void RemoveVisual(ref GameObject visual)
        {
            if (visual != null)
            {
                visual.SetActive(false); // Destroy is deferred; do not show two flags this frame.
                Destroy(visual);
            }
            visual = null;
        }

        /// <summary>Носит ли знамя этот: Греховод — если поднял, воин — если он и есть носящий.</summary>
        public static bool Carries(Warrior w)
        {
            if (w == null) return false;
            if (w is SinbinderPlayer) return BySinbinder;
            return !BySinbinder && !string.IsNullOrEmpty(Holder) && w.DisplayName == Holder;
        }

        /// <summary>
        /// Носящий пал: знамя больше ничьё и лежит там, где он упал.
        /// Не он — ничего; Греховода не касается: его гибель кончает демо.
        /// </summary>
        public static bool Fell(string name)
        {
            if (BySinbinder || string.IsNullOrEmpty(Holder) || name != Holder) return false;
            Holder = null;
            return true;
        }

        /// <summary>Греховод поднял знамя павшего.</summary>
        public static void PickedUp()
        {
            Holder = null;
            BySinbinder = true;
        }

        // Вещь на теле и вещь на земле. Живут в своей сцене; при смене сцены
        // ссылки становятся пустыми, и знамя надевается заново (Dress).
        private static GameObject _worn;
        private static GameObject _dropped;
        private static Vector3 _droppedAt;

        /// <summary>
        /// Надеть знамя, если этот — носящий. Зовёт спавнер, когда тело
        /// встало: в лагере, в склепе и для вернувшихся с вылазки.
        /// Модели ещё нет (не собран <c>wear.py</c>) — молча без неё:
        /// об отсутствии один раз скажет <see cref="Wardrobe"/>.
        /// </summary>
        public static void Dress(Warrior w)
        {
            if (!Carries(w)) return;
            if (_worn != null && _worn.transform.IsChildOf(w.transform)) return;
            RemoveVisual(ref _worn);
            _worn = Wardrobe.Wear(w.gameObject, Item);
        }

        private CombatManager _subscribed;
        private float _nextHeal;

        // ---------- числа ----------

        private const float QuietFor = 4f;       // сколько секунд в лагере должно быть тихо, прежде чем Хорь пойдёт
        private const float TalkReach = 3.5f;    // с какого расстояния он заговаривает, метров
        private const float StepBack = 1.6f;     // где встаёт перед Греховодом, метров
        private const float StuckFor = 4f;       // сколько не подходить ближе, чтобы заговорить оттуда, секунд
        private const float TalkFrom = 8f;       // откуда ещё можно заговорить, если ближе не пройти, метров
        private const float PickReach = 1.4f;    // с какого расстояния Греховод поднимает знамя, метров
        private const float PlantDepth = 0.25f;  // насколько древко ушло в землю, метров
        private const float PlantLean = 9f;      // наклон воткнутого древка, градусов

        // Строки — 47-TEXTS.md §9 (автор: «да», 23.10).
        private static readonly string Offer = Loc.N("Владыка, мы тут с Гуртом подумали. Раз уж мы всё бегаем да прячемся по углам — пусть хоть знамя будет честное.");
        private static readonly string Show = Loc.N("Крысы. А что? Живучие.");
        private static readonly string Yes = Loc.N("Крысы так крысы.");
        private static readonly string No = Loc.N("Мы не крысы.");
        private static readonly string OnYes = Loc.N("Вот и я говорю. Гурт, слыхал? Мы теперь Крысы.");
        private static readonly string OnNo = Loc.N("Вы — нет, Владыка. А мы — да.");
        private static readonly string Thought = Loc.N("Крысы. Хуже имени для того, кто ушёл от Смерти, не придумать. И точнее — тоже.");

        void Start()
        {
            // Сцена — только в лагере: там начинается пролог (CampOpening).
            if (!Named && FindFirstObjectByType<CampOpening>() != null)
                StartCoroutine(Naming());
        }

        void OnDestroy()
        {
            if (_subscribed != null) _subscribed.OnAnyDeath -= OnDeath;
        }

        void Update()
        {
            // Менеджер боя ставит сцена; подписываемся, когда он есть.
            var combat = CombatManager.Instance;
            if (combat != null && combat != _subscribed)
            {
                if (_subscribed != null) _subscribed.OnAnyDeath -= OnDeath;
                combat.OnAnyDeath += OnDeath;
                _subscribed = combat;
            }

            // Модель тела пересобирают (титул, оболочка) — знамя с ней уходит.
            // Раз в секунду: носящий жив, а знамени на нём нет — надеть снова.
            if (Time.unscaledTime >= _nextHeal)
            {
                _nextHeal = Time.unscaledTime + 1f;
                Heal();
            }
        }

        private static void Heal()
        {
            if (_dropped != null) return;
            if (BySinbinder)
            {
                if (SinbinderPlayer.Exists) Dress(SinbinderPlayer.Instance);
                return;
            }
            var holder = Find(Holder);
            if (holder != null) Dress(holder);
        }

        // ---------- пал и поднял ----------

        private void OnDeath(Damageable killed, GameObject killer)
        {
            var w = killed != null ? killed.Warrior : null;
            if (w == null || w is SinbinderPlayer || !Fell(w.DisplayName)) return;

            Plant(w.transform.position);
            Log(Loc.F("Знамя «Крыс» осталось там, где пал {0}.", Loc.Name(w.DisplayName)));
        }

        /// <summary>
        /// Воткнуть знамя там, где упал носящий. Стоймя, а не лёжа: сверху
        /// древко с тряпкой видно издали — это метка места, к которой бегут.
        /// </summary>
        private static void Plant(Vector3 at)
        {
            if (_worn == null) return;

            var t = _worn.transform;
            t.SetParent(null, true);

            // Со спины падающего знамя снимается в любом положении — косо, почти
            // лёжа. Сперва стоймя: длинная ось модели (древко) — вверх, полотнищем
            // кверху; потом наклон; и только потом — вниз, пока низ древка не уйдёт
            // в землю. Коробка — после каждого шага: до 23.10 её брали до наклона,
            // и знамя висело (прогон: низ древка на 1,5 м).
            var mesh = _worn.GetComponentInChildren<MeshFilter>();
            var look = _worn.GetComponentInChildren<Renderer>();
            if (mesh != null && mesh.sharedMesh != null && look != null)
            {
                var size = mesh.sharedMesh.bounds.size;
                var axis = size.x >= size.y && size.x >= size.z ? Vector3.right
                         : size.y >= size.z ? Vector3.up : Vector3.forward;
                var pole = mesh.transform.TransformDirection(axis);
                // Какой конец верхний: сетка собрана в координатах тела (wear.py),
                // её начало — у ног, а знамя — на спине, выше. Значит, от начала
                // к середине сетки — это «вверх» знамени на стоящем.
                var middle = mesh.sharedMesh.bounds.center;
                if (Vector3.Dot(axis, middle) < 0f) pole = -pole;

                var centre = look.bounds.center;
                t.rotation = Quaternion.FromToRotation(pole, Vector3.up) * t.rotation;
                t.position += centre - look.bounds.center;
                t.RotateAround(look.bounds.center, Vector3.right, PlantLean);
                t.position += new Vector3(at.x - look.bounds.center.x, 0f, at.z - look.bounds.center.z);

                // Нижний конец древка — на PlantDepth под землёй.
                t.position -= Vector3.up * (look.bounds.min.y - (at.y - PlantDepth));
                _droppedAt = new Vector3(look.bounds.center.x, at.y, look.bounds.center.z);
                Debug.Log($"[ЗНАМЯ] воткнуто у {at}: древко {look.bounds.min.y - at.y:0.00} … {look.bounds.max.y - at.y:0.00} м от земли");
            }
            else
            {
                _droppedAt = at;
            }

            _dropped = _worn;
            _worn = null;
        }

        /// <summary>Воткнутое знамя в пределах руки Греховода — его можно поднять на F.</summary>
        public static bool Reachable
            => _dropped != null && SinbinderPlayer.Exists
            && CampFocus.GroundDistance(SinbinderPlayer.Where, _droppedAt) <= PickReach;

        /// <summary>Строка F у воткнутого знамени (<see cref="UI.GearPanel"/>).</summary>
        public static string Prompt => Loc.T("F — поднять знамя «Крыс»");

        /// <summary>
        /// Поднять знамя — по F, а не само (автор, 23.10: «поднимать ГГ будет
        /// не автоматически, а через F»): подойти к павшему и поднять его знамя —
        /// поступок, а не то, что случилось, пока шёл мимо.
        /// </summary>
        public static void Lift()
        {
            if (!Reachable) return;

            Destroy(_dropped);
            _dropped = null;
            PickedUp();
            Dress(SinbinderPlayer.Instance);
            Log(Loc.T("Греховод поднял знамя «Крыс»."));
        }

        // ---------- сцена у огня ----------

        private IEnumerator Naming()
        {
            // Провожатый дошёл (CampOpening) — и подождать, пока в лагере
            // стихнет: Карган зовёт к столу, идёт открытие, кто-то говорит.
            while (!CampOpening.EscortArrived) yield return null;

            float quiet = 0f;
            while (quiet < QuietFor)
            {
                quiet = Busy() ? 0f : quiet + Time.unscaledDeltaTime;
                yield return null;
            }

            var bearer = Find(Bearer);
            if (bearer == null)
            {
                Debug.Log("[ЗНАМЯ] Хоря в лагере нет — сцены у огня не будет.");
                Named = true;
                yield break;
            }

            // Подходит сам, как провожатый. Приказ — через настоящий конвейер:
            // не дошёл с первого раза — просим снова, пока не окажется рядом.
            // Не подходит ближе — значит, ближе не пройти: точка перед Греховодом
            // на холме у шатра бывала за краем навмеша (путь PathPartial, сторож
            // «ЗАСТРЯЛ» в двух прогонах 23 и 26.10). Тогда — говорить оттуда, где
            // стоит, если недалеко; камера наедет на него сама.
            float nextAsk = 0f, best = float.MaxValue, bestAt = Time.unscaledTime;
            while (bearer != null && !bearer.IsDead && !Near(bearer))
            {
                float d = SinbinderPlayer.Exists
                    ? CampFocus.GroundDistance(bearer.transform.position, SinbinderPlayer.Where) : 0f;
                if (d < best - 0.3f) { best = d; bestAt = Time.unscaledTime; }
                else if (!Busy() && Time.unscaledTime - bestAt > StuckFor && d <= TalkFrom) break;

                if (Time.unscaledTime >= nextAsk && !Busy())
                {
                    nextAsk = Time.unscaledTime + 2f;
                    bearer.IssueCommand(CommandKind.Move, Before(bearer));
                }
                yield return null;
            }
            if (bearer != null) bearer.ClearCommand();

            while (Busy()) yield return null;
            if (bearer == null || bearer.IsDead) yield break;

            yield return Talk(bearer);
            StartCoroutine(Opinions(bearer));
        }

        // ---------- все видят по-разному ----------

        // Автор, 23.10: «кто-то будет прям носить гордо знамя „Крыс“. Все видят это
        // по-разному»; строки — 47-TEXTS §9 (автор: «да», 26.10). По главному греху
        // говорящего — три греха демо; немой Гурт кивает.
        private static readonly string PrideSees = Loc.N("Крысы… Под такой тряпкой я в бой не пойду. Пойду, конечно. Но не под ней.");
        private static readonly string GreedSees = Loc.N("Крыса своего не упустит. Мне нравится.");
        private static readonly string SlothSees = Loc.N("Крысы так крысы. Всё одно бежать.");

        // Реже и короче (автор, отзыв 26.10, п. 19: «все довольно долго обсуждают знамя…
        // странно, но в общем интересно»): было — все по очереди раз в 9 с, восемь человек
        // тремя строками больше минуты. Теперь каждая строка — один раз, от первого с этим
        // грехом, и кивок Гурта: не больше четырёх реплик.
        private const float OpinionEvery = 14f;  // секунд игры между строками — лагерь не лента новостей
        private const float SeesBanner = 12f;    // с какого расстояния до Хоря знамя видно, метров

        /// <summary>Что о знамени скажет душа с этим главным грехом; нет строки — промолчит.</summary>
        public static string Opinion(SinType sin)
        {
            switch (sin)
            {
                case SinType.Pride: return PrideSees;
                case SinType.Greed: return GreedSees;
                case SinType.Sloth: return SlothSees;
                default:            return null;
            }
        }

        /// <summary>
        /// После имени о знамени говорят по одному на грех — строкой над головой,
        /// раз в <see cref="OpinionEvery"/> секунд, первый по имени, без жребия; та же
        /// строка вторым ртом не повторяется. Немой Гурт кивает. Только пока лагерь
        /// живёт: разгром обрывает разговоры.
        /// </summary>
        private IEnumerator Opinions(Warrior bearer)
        {
            var said = new HashSet<string>();
            var heard = new HashSet<SinType>();
            while (CampLife.Enabled && bearer != null && !bearer.IsDead)
            {
                yield return new WaitForSeconds(OpinionEvery);
                if (Busy()) continue;

                Warrior next = null;
                int left = 0;
                foreach (var w in FindObjectsByType<Warrior>(FindObjectsSortMode.InstanceID))
                {
                    if (w == null || w.IsDead || w == bearer || w is SinbinderPlayer || w.Team != Team.Player) continue;
                    if (w.Soul == null || said.Contains(w.DisplayName)) continue;
                    bool mute = Dialogue.CampLines.Mute(w);
                    if (!mute && (Opinion(w.Soul.Sin) == null || heard.Contains(w.Soul.Sin))) continue;
                    left++;
                    if (!CampLife.Idle(w) || CampTalk.Partner(w, out _)) continue;
                    if (CampFocus.GroundDistance(w.transform.position, bearer.transform.position) > SeesBanner) continue;
                    if (next == null || string.CompareOrdinal(w.DisplayName, next.DisplayName) < 0) next = w;
                }
                if (left == 0) yield break;
                if (next == null) continue;

                said.Add(next.DisplayName);
                if (!Dialogue.CampLines.Mute(next)) heard.Add(next.Soul.Sin);
                string line = Dialogue.CampLines.Mute(next)
                    ? Dialogue.CampLines.Gesture(next)
                    : Loc.T(Opinion(next.Soul.Sin));
                SpeechBubbles.Say(next, line);
                OpinionsSaid++;
                Debug.Log($"[ЗНАМЯ] {next.DisplayName} о знамени: {line}");
                var body = next.GetComponent<WarriorAnimation>();
                if (body != null) body.TalkFor(3f);
            }
        }

        private static bool Busy()
        {
            var pause = Core.GamePauseController.Instance;
            if (pause != null && pause.IsPaused) return true;
            if (Letterbox.Instance != null && Letterbox.Instance.Shown) return true;
            if (TalkView.Shown || OpeningReveal.Busy) return true;
            var cam = Dialogue.DialogueCameraController.Instance;
            return cam != null && cam.InDialogue;
        }

        private static bool Near(Warrior w)
            => !SinbinderPlayer.Exists
            || CampFocus.GroundDistance(w.transform.position, SinbinderPlayer.Where) <= TalkReach;

        /// <summary>Место перед Греховодом со стороны подходящего.</summary>
        private static Vector3 Before(Warrior w)
        {
            var to = SinbinderPlayer.Where;
            var from = w.transform.position;
            var step = to - from;
            step.y = 0f;
            if (step.sqrMagnitude < 0.01f) return from;
            var at = from + step.normalized * Mathf.Max(0f, step.magnitude - StepBack);
            // Высота — Греховода, не подходящего, и на навмеш: Греховод на холме
            // у шатра стоит на 1,8 м, и точка «на высоте Хоря» уходила внутрь холма —
            // путь выходил неполным, и Хорь стоял у костра (сторож «ЗАСТРЯЛ», 26.10).
            at.y = to.y;
            if (UnityEngine.AI.NavMesh.SamplePosition(at, out var hit, 2.5f, UnityEngine.AI.NavMesh.AllAreas))
                at = hit.position;
            return at;
        }

        private IEnumerator Talk(Warrior bearer)
        {
            var pause = Core.GamePauseController.Instance;
            int stamp = 0;
            if (pause != null) { pause.Pause(); stamp = pause.Stamp; }

            Face(bearer, SinbinderPlayer.Exists ? SinbinderPlayer.Where : bearer.transform.position + bearer.transform.forward);

            // Наезд на лицо, как в разговоре (GearPanel): полосы поднимает камера.
            // Лицо левее середины — справа встанут ответы.
            var cam = Dialogue.DialogueCameraController.Instance;
            bool framed = false;
            if (cam != null && !cam.InDialogue)
            {
                cam.SaveCameraPosition();
                cam.StartCoroutine(cam.FocusOn(bearer.transform, menu: true));
                framed = true;
            }
            Letterbox.Instance?.Show();

            string name = Loc.Name(bearer.DisplayName);
            var none = new List<TalkView.Option>();

            // «Мы тут с Гуртом подумали…»
            TalkView.Show(name, Loc.T(Offer), none, null, bearer);
            yield return Hold(Loc.T(Offer));

            // Поворачивается спиной — камера стоит перед ним, и в кадр входит
            // знамя: на краденой тряпке Ордена — голова крысы углём.
            Face(bearer, bearer.transform.position - bearer.transform.forward);
            int answer = 0;
            var options = new List<TalkView.Option>
            {
                new TalkView.Option { Text = "1. " + Loc.T(Yes), Act = () => answer = 1 },
                new TalkView.Option { Text = "2. " + Loc.T(No),  Act = () => answer = 2 },
            };
            TalkView.Show(name, Loc.T(Show), options, Loc.T("Выберите ответ — цифрой или мышью."), bearer);

            float auto = Time.unscaledTime + 3f;
            Asking = true;
            while (answer == 0)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) answer = 1;
                else if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) answer = 2;
                else if (OpeningReveal.Autopilot && Time.unscaledTime >= auto) answer = 1;
                yield return null;
            }

            Asking = false;

            // Обернулся обратно — отвечает. Имя остаётся при обоих ответах.
            Face(bearer, SinbinderPlayer.Exists ? SinbinderPlayer.Where : bearer.transform.position - bearer.transform.forward);
            string reply = Loc.T(answer == 1 ? OnYes : OnNo);
            TalkView.Show(name, reply, none, null, bearer);
            yield return Hold(reply);

            // Последнее слово — мысль Греховода: про него, а не про ответ.
            TalkView.Hide();
            Letterbox.Instance?.Think(Loc.T(Thought));
            yield return Hold(Loc.T(Thought));

            Named = true;
            Log(Loc.T("Отряд назвал себя Крысами."));
            Debug.Log($"[ЗНАМЯ] Отряд назвался Крысами; ответ Греховода — {(answer == 1 ? "«крысы так крысы»" : "«мы не крысы»")}.");

            if (framed && cam != null) cam.StartCoroutine(cam.RestoreCamera());
            else Letterbox.Instance?.Hide();
            if (pause != null && pause.Stamp == stamp) pause.Resume();
        }

        /// <summary>
        /// Дать строке допечататься и прочитаться: по букве идёт она сама
        /// (Letterbox), здесь — срок по длине. F, пробел, Enter или щелчок — дальше.
        /// </summary>
        private static IEnumerator Hold(string line)
        {
            float until = Time.unscaledTime + 1.5f + (line?.Length ?? 0) * 0.045f;
            if (OpeningReveal.Autopilot) until = Time.unscaledTime + 1.5f;
            yield return null;   // нажатие, которым ответили, — не «дальше»
            while (Time.unscaledTime < until)
            {
                if (Sinbinder.Core.Controls.Down(Sinbinder.Core.Act.Interact) || Input.GetKeyDown(KeyCode.Space)
                    || Input.GetKeyDown(KeyCode.Return) || Input.GetMouseButtonDown(0)) yield break;
                yield return null;
            }
        }

        private static void Face(Warrior w, Vector3 point)
        {
            var d = point - w.transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > 0.0001f) w.transform.rotation = Quaternion.LookRotation(d);
        }

        // ---------- общее ----------

        /// <summary>Живой свой воин с этим именем — тот, кто в сцене.</summary>
        private static Warrior Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (var w in FindObjectsByType<Warrior>(FindObjectsSortMode.InstanceID))
                if (w != null && !w.IsDead && w.Team == Team.Player && !(w is SinbinderPlayer)
                    && w.DisplayName == name)
                    return w;
            return null;
        }

        private static void Log(string line)
            => FindFirstObjectByType<BattleLogUI>()?.Write(line);
    }
}
