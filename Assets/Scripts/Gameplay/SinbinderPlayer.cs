// Assets/Scripts/Gameplay/SinbinderPlayer.cs
// Перевод: текст через Loc
using UnityEngine;
using Sinbinder.Core;

namespace Sinbinder.Gameplay
{
    /// <summary>
    /// Греховод — тот, кем играют.
    ///
    /// До 8 сентября этот класс существовал только как объявление:
    /// ни один спавнер его не создавал, ни в одной сцене его не было,
    /// и «игрок» на деле означал камеру. Отсюда всё разом: подойти
    /// к столу значило навести взгляд, командование по локации не имело
    /// смысла (некому быть рядом), а доля 1 пролога — «вышел из палатки,
    /// под ним лагерь» — не могла быть поставлена, потому что выходить
    /// было некому (docs/13-DRIFT.md §1 и §2).
    ///
    /// Решение о теле принято давно и записано: <c>SinbinderPlayer</c>
    /// наследует <see cref="Warrior"/>, то есть у него есть место в сцене,
    /// здоровье и ноги. Здесь это решение наконец исполняется.
    ///
    /// <b>Он не голосует.</b> Тело — не повод давать ему бюллетень:
    /// весь замысел в том, что приказ игрока проходит через чужие души,
    /// а не через его собственную. <c>AOSSceneSetup.SetupWarrior</c>
    /// его пропускает, и это единственное исключение во всей сцене.
    /// </summary>
    public class SinbinderPlayer : Warrior
    {
        /// <summary>
        /// Игрок в сцене один, и диалоги обращаются к нему напрямую,
        /// не имея ссылки. Базовый Warrior своих Awake/OnDestroy не
        /// определяет, поэтому здесь ничего не перекрывается.
        /// </summary>
        public static SinbinderPlayer Instance { get; private set; }

        /// <summary>
        /// Где он стоит. Спрашивают все, кому нужно «игрок рядом»:
        /// шар, стол совета, зона побега. Пока тела не было, каждый
        /// из них спрашивал камеру — и «подойти» значило «посмотреть».
        /// </summary>
        public static Vector3 Where => Instance != null
            ? Instance.transform.position
            : Vector3.zero;

        public static bool Exists => Instance != null;

        void Awake()
        {
            if (Instance == null) Instance = this;
            else if (Instance != this) { Destroy(gameObject); return; }

            // Круг голоса — его: приказ слышен от того места, где он стоит.
            if (GetComponent<VoiceRing>() == null) gameObject.AddComponent<VoiceRing>();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private bool _fallen;
        private int _aliveFrames;

        /// <summary>
        /// Пал — конец игры. Слово автора, 24 сентября: «После смерти
        /// Греховода полный game over». До того мёртвый Греховод просто
        /// переставал действовать, а бой шёл дальше без того, кем играют.
        ///
        /// Смотрим в Update, а не в событие смерти: Греховода бьют и боем,
        /// и умением, и собственной ценой умения — путь один не у всех,
        /// а признак смерти один (§58).
        /// </summary>
        void Update()
        {
            // A Single load may leave the outgoing body alive for several frames.
            // It must not consume the saved health or end the newly loaded run.
            if (Core.SaveSystem.Arriving) return;
            // Загрузка со сменой сцены: здоровье из записи — когда тело уже собрано (кадр после
            // появления), иначе сборка тела перезаписала бы его полным (проверка сохранений 23.11).
            if (Core.SaveSystem.HeroHealthOnArrival > 0f && ++_aliveFrames > 1) Core.SaveSystem.ApplyHeroHealth();
            if (_fallen || !IsDead) return;
            _fallen = true;

            // «Перетягивание»: пал — встанет у трона через минуту (TugMatch.LordDown зовёт бой),
            // это не конец игры. Сохранение демо (и обязательство) не трогаем.
            if (Lords.Active) return;

            bool bound = Core.Commitment.On;
            if (bound) Core.SaveSystem.EraseBound();

            UI.GameOverUI.Show(Loc.T("Греховод пал."),
                Loc.T("Тот, кто связывал их, лежит среди них. Души разойдутся "
              + "Некроэфиром, и приказа им больше не будет — ни услышанного, "
              + "ни отвергнутого.")
              + (bound ? Loc.T("\n\nОбязательство исполнено: этой игры больше нет.")
                       : Loc.T("\n\nИгра окончена.")));
        }

        /// <summary>
        /// Поставить Греховода в мир.
        ///
        /// Тело собирается тем же <see cref="WarriorRig"/>, что и у отряда:
        /// он ходит теми же ногами и по тому же навмешу, иначе «юнит»
        /// был бы на словах. Отличие — не в устройстве, а в облике,
        /// и оно намеренно грубое: игрок обязан находить себя на экране
        /// мгновенно, без поисков.
        /// </summary>
        public static SinbinderPlayer Spawn(Vector3 position, Transform parent = null)
        {
            if (Instance != null) return Instance;

            var go = new GameObject("Греховод");
            if (parent != null) go.transform.SetParent(parent);
            go.transform.position = position;

            var player = go.AddComponent<SinbinderPlayer>();

            // Душа у него есть, потому что Warrior без неё не живёт,
            // но она ничего не решает: голосования он не проходит.
            // Гордыня — не характеристика героя, а просто непустая шкала;
            // морали у него нет вовсе (её носит Морган, не он).
            var soul = new SoulData(Loc.N("Греховод"), SinType.Pride, MoralType.Neutral, 1, 0f);

            // isCommander: false — и это не описка. Признак читает
            // CombatDecisionContext.GetCommander: он берёт первого
            // помеченного союзника и от него считает «верность командиру».
            // Греховод оказался бы первым, а общей памяти с отрядом у него
            // нет — верность у всех девятерых схлопнулась бы в нейтраль,
            // и доля отказов уехала бы молча, мимо всех замеров стенда.
            //
            // Он командует приказом (ActionType.ObeyCommand), а не флагом.
            // Старшего отряду выбирают на совете — вот он и помечается.
            player.Initialize(soul, ShellType.Skeleton, null, isCommander: false, team: Team.Player);

            // Ноги, урон, выделение — как у всех. Скорость чуть выше
            // отрядной: за героем, который ходит медленнее свиты,
            // неприятно вести камеру.
            WarriorRig.Attach(go, speed: 4.2f);

            // Личный удар и блок в первом лице, роль Воина (V). Бьёт через тот же
            // AutoAttack, что повесил WarriorRig: урон, темп и звук общие.
            go.AddComponent<FirstPersonCombat>();

            // Жатва — его заклинание, а не отрядное. Связывание с него
            // снято: воин создаётся у устройства руками, а не клавишей
            // из любой точки мира (SoulBinding.cs.later).
            go.AddComponent<SoulHarvester>();

            // Сума и руки: чем он перекладывает. Висит на нём, а не
            // на суме — сума статическая, в сцене её нет, а нажатия
            // слушать кто-то должен.
            go.AddComponent<SatchelHands>();

            // Ходит сам, с клавиш. Это и есть «юнит, а не камера».
            go.AddComponent<PlayerWalk>();

            BuildBody(go.transform);

            return player;
        }

        private static readonly Color BodyCrimson = new Color(0.42f, 0.06f, 0.12f);
        // 22 октября: 0,14/0,04/0,08 → темнее и глуше. Под красным светом шатра
        // капюшон читался розовым (портрет «лагерь — Греховод»).
        private static readonly Color MantleCrimson = new Color(0.075f, 0.022f, 0.040f);

        /// <summary>Металл облачения — шипы оплечья, клетка посоха: тёмное железо, не белое.</summary>
        private static readonly Color DarkIron = new Color(0.16f, 0.14f, 0.15f);

        /// <summary>
        /// Глаза Греховода. Лица у него нет: под капюшоном темнота
        /// и два уголька (слово автора от 20 сентября — как в Overlord).
        ///
        /// Цвет задан здесь, а не взят у греха: грех есть у воинов,
        /// а Греховод — тот, кто их связывает, и гореть ему положено
        /// одним и тем же всегда.
        /// </summary>
        private static readonly Color EyeCrimson = new Color(0.92f, 0.16f, 0.06f);

        /// <summary>
        /// Облик. Отряд — модели ростом около 1,2, старшие 1,5. Греховод
        /// обязан читаться на их фоне с одного взгляда, поэтому отличий
        /// сразу три, а не одно: он выше всех, он тёмно-багровый там, где
        /// вся палитра игры приглушённо-серая (единственное исключение —
        /// <c>22-LOOK.md</c>, <c>23-PROMPTS.md</c> §2), и под ним лежит
        /// кольцо, которое видно даже когда его самого заслонили палатки.
        ///
        /// Три признака, а не один, потому что каждый по отдельности
        /// теряется: рост — среди старших, цвет — в сумерках лагеря,
        /// кольцо — за спинами. Вместе они не теряются нигде.
        ///
        /// Тело собирает тот же <see cref="WarriorLook"/>, что и у всех
        /// (запасной куб на месте, если модели вдруг нет). Капюшон и плащ
        /// надеты явно, не через <see cref="Wardrobe.For"/>: те правила
        /// про ремесло и легенду, а Греховод — не воин со сцены боя,
        /// им не проходит.
        /// </summary>
        private static void BuildBody(Transform root)
        {
            var model = WarriorLook.Build(root.gameObject, ShellType.Skeleton,
                                           height: 1.60f, girth: 0.55f, lift: 0.95f);

            if (model != null)
            {
                Wardrobe.Tint(model.gameObject, BodyCrimson);
                Wardrobe.Wear(model.gameObject, "Hood", MantleCrimson);
                // Облачение одним куском (автор, 08.11: «одежда Греховода — кусочная»):
                // ряса, рукава и накидка — одна мягкая ткань (Wardrobe.Soften). Нет её
                // в сборке — прежние куски и плащ с истрёпанным краем.
                bool whole = Wardrobe.Wear(model.gameObject, "SinGarment") != null;
                if (!whole && Wardrobe.Wear(model.gameObject, "SinCloak", MantleCrimson) == null)
                    Wardrobe.Wear(model.gameObject, "Cloak", MantleCrimson);

                // Облачение (автор, 21 октября: «сделать его более… Греховодом»,
                // «он не должен быть голым»; 23 октября: «бывшая пешка Смерти
                // в бегах, не маг»): ряса до середины икры с разрезом, истрёпанная,
                // рукава, оплечье с шипами, кушак с банками душ (гримуара нет),
                // костяной посох с огоньком души. Цвета — в самих вещах.
                foreach (var item in whole ? new[] { "SinMantle", "SinBelt", "SinStaff" }
                                           : new[] { "SinRobe", "SinSkirt", "SinSleeveLeft", "SinSleeveRight",
                                                     "SinCuffLeft", "SinCuffRight", "SinMantle",
                                                     "SinBelt", "SinStaff" })
                    Wardrobe.Wear(model.gameObject, item);

                // Тень надевается ПОСЛЕ общей покраски: иначе она
                // перекрасилась бы в багрец вместе со всем прочим,
                // и никакой темноты под капюшоном не осталось бы.
                Wardrobe.Wear(model.gameObject, "Shade");
                Wardrobe.Tint(model.gameObject, "Void", Color.black);
                Wardrobe.Matte(model.gameObject, "Void");
                // Сукно не блестит: капюшон с бликом читался пластиком
                // (портрет прогона 27 сентября, после куколя).
                Wardrobe.Matte(model.gameObject, "Cloth");
                // Единица, а не полторы: порог свечения в профиле «Взгляд»
                // стоит на 1,05, и всё ярче него выбеливается добела.
                // Угольку положено остаться красным.
                Wardrobe.Tint(model.gameObject, "Eye", EyeCrimson, glow: 1.0f);
                // Огонёк души на посохе — тот же тёплый, что у костра.
                Wardrobe.Tint(model.gameObject, "Soulfire", new Color(1f, 0.55f, 0.22f), glow: 1.0f);
                Wardrobe.Matte(model.gameObject, "Robe");
                Wardrobe.Matte(model.gameObject, "Dust");
                Wardrobe.Matte(model.gameObject, "Patch");
                // Шипы оплечья светились белыми иглами на портрете (22.10).
                Wardrobe.Tint(model.gameObject, "Iron", DarkIron);

                // Тьма под капюшоном — провал, а не чёрное лицо (автор,
                // 22 октября): неосвещаемая пустота и дымка из глубины.
                HoodVoid.Make(model.gameObject);
            }

            // Багрового диска под ногами больше нет (автор, 21 октября: «нужно
            // наконец-то убрать розовый круг под Греховодом»). Он ставился,
            // пока камера смотрела отвесно и Греховода терялся за палатками;
            // теперь камера под углом, и узнаётся он ростом и багрецом,
            // а выбранный — тем же кругом, что у всех (SelectionComponent).
        }

        /// <summary>Сукно судьи: тьма, едва отличимая от темноты зала.</summary>
        private static readonly Color JudgeCloth = new Color(0.045f, 0.040f, 0.050f);

        /// <summary>
        /// Судья «суда души» (<see cref="SoulCourt"/>). Облик Греховода (автор,
        /// 05.11: «самих судей сделать на основе Греховода модели») — тот же
        /// капюшон, плащ и ряса, но тьма в плаще: сукно чёрное, посоха нет,
        /// под капюшоном провал, глаза — цветом своего голоса. Души у судьи
        /// нет: он голос, а не воин, — поэтому глаза красятся здесь, а не
        /// <see cref="SinEyes"/> (тот ищет душу и ругается, не найдя).
        /// </summary>
        public static GameObject Judge(Transform root, Color eye)
        {
            var model = WarriorLook.Build(root.gameObject, ShellType.Skeleton,
                                           height: 1.60f, girth: 0.55f, lift: 0.95f);
            if (model == null) return null;

            var sinEyes = model.GetComponent<SinEyes>();
            if (sinEyes != null) Object.DestroyImmediate(sinEyes);

            Wardrobe.Wear(model.gameObject, "Hood");
            // То же облачение, что у Греховода (одним куском, 08.11); нет — прежние куски.
            bool whole = Wardrobe.Wear(model.gameObject, "SinGarment") != null;
            if (!whole && Wardrobe.Wear(model.gameObject, "SinCloak") == null)
                Wardrobe.Wear(model.gameObject, "Cloak");
            foreach (var item in whole ? new[] { "SinMantle" }
                                       : new[] { "SinRobe", "SinSkirt", "SinSleeveLeft", "SinSleeveRight",
                                                 "SinCuffLeft", "SinCuffRight", "SinMantle" })
                Wardrobe.Wear(model.gameObject, item);

            // Всё — в тьму, потом провал и глаза поверх: порядок тот же, что у Греховода.
            Wardrobe.Tint(model.gameObject, JudgeCloth);
            Wardrobe.Wear(model.gameObject, "Shade");
            Wardrobe.Tint(model.gameObject, "Void", Color.black);
            foreach (var slot in new[] { "Void", "Cloth", "Robe", "Dust", "Patch" })
                Wardrobe.Matte(model.gameObject, slot);
            Wardrobe.Tint(model.gameObject, "Iron", DarkIron);
            // Глаза — цвета его голоса, без пересвета: при glow 1 у полного цвета
            // все судьи смотрели одинаково белым (кадры 05.11).
            Wardrobe.Tint(model.gameObject, "Eye", eye * 0.3f, glow: 2.8f);
            HoodVoid.Make(model.gameObject);

            return model.gameObject;
        }
    }
}
