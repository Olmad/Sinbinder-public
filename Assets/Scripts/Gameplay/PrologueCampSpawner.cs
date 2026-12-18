// Assets/Scripts/Gameplay/PrologueCampSpawner.cs
// Перевод: текст через Loc
using System.Collections.Generic;
using UnityEngine;
using Sinbinder.Core;

namespace Sinbinder.Gameplay
{
    /// <summary>
    /// Доля 1 пролога: пробуждение в лагере, восемь фигур вокруг костра
    /// (см. docs/09-PROLOGUE.md §3).
    ///
    /// Отряд создаётся в рантайме, а не запекается в сцену. У Warrior поля
    /// личности и отношений не помечены SerializeField, поэтому воин,
    /// собранный в редакторе, вышел бы в игру с пустыми Virtue и
    /// Relationships — то есть без души, ради которой всё и затевалось.
    ///
    /// Расстановка и характеры считаются по индексу, без Random:
    /// одинаковый вход обязан давать одинаковый выход.
    /// </summary>
    public class PrologueCampSpawner : MonoBehaviour
    {
        [SerializeField] private float _circleRadius = 3.5f;
        [SerializeField] private bool _spawnOnStart = true;
        private bool _escapeHandoffStaged;

        /// <summary>
        /// На сколько Греховод отходит от полога палатки в сторону лагеря.
        /// Не ноль: стоя в самой палатке, он был бы ею закрыт, и первое,
        /// что игрок увидел бы о себе, — что себя не видно.
        /// </summary>
        [SerializeField] private float _playerStepFromTent = 1.6f;

        [Tooltip("Уносить ли состав отряда в следующую сцену. Снимать только "
               + "для отладочных сцен, которым нужен полный отряд каждый раз.")]
        [SerializeField] private bool _carryOver = true;

        private Core.RelationshipSystem _relSystem;

        /// <summary>
        /// Отряд пролога. Трое отмечены командирами — это те самые три
        /// кандидата, из которых игрок выбирает на доле 3.
        ///
        /// Карган взят из docs/09-PROLOGUE.md §3: его пророчество
        /// «когда пора отходить — не отходит» должно сбыться на доле 6,
        /// и сбыться оно обязано голосованием Гордыни, а не сценарием.
        /// Поэтому спектр Гордыни у него выкручен, а Верность — нет.
        /// Остальные имена — заглушки, канон их не закрепляет.
        ///
        /// <b>Тела</b> — четверо скелетов, трое зомби, двое призраков (слово
        /// автора, 25 сентября: «очень сильно не хватает разнообразия, все
        /// скелеты»). Правило раздачи — от прогона, а не от вкуса (14-HANDOFF
        /// §108): <b>в разгроме не должно оказаться зомби и призрака вместе</b>.
        /// Вместе они затягивали первую волну вдвое, и Греховод гибнул у края;
        /// порознь — нет. В разгроме остаются Карган, Ждан и двое кандидатов,
        /// которых не выбрали старшим, — поэтому призраки только среди тех, кто
        /// уходит с вылазкой, а из кандидатов новое тело лишь у Марги.
        /// Тело ещё и тянет душу при каждом появлении (<see cref="ShellBinder"/>):
        /// зомби отнимает Гордыню — гордых зомби нет, на Гордыне Каргана держится
        /// пророчество доли 6; призрак отнимает Жадность — Марга не призрак,
        /// на Жадности держится его долг.
        /// </summary>
        private static readonly CampMember[] Squad =
        {
            // Карган водит больше всех и старшим не идёт: он телохранитель.
            // Причина стоит здесь, а не в интерфейсе, потому что игрок
            // увидит её строкой в совете и не нажмёт кнопку, которая соврёт
            // (docs/09-PROLOGUE.md §6).
            new(Loc.N("Карган Старый Ворон"), SinType.Pride,    MoralType.Neutral, 90f, 75f, 90f,
                Loc.N("телохранитель, не отходит от вас"), legend: true),
            // Ремесла у него нет нарочно: «Старый Ворон» — уже прозвище,
            // и оно стоит в имени. «Карган Старый Ворон Охотник» —
            // это не три сведения о человеке, а одно, сказанное трижды.

            // Трое опытных. Грехи — три греха демо (решение автора
            // 24 сентября: Гордыня, Уныние, Жадность): Вейн — Уныние,
            // Марга — Жадность, Хальд — Гордыня. Раньше Хальд был гневным,
            // а в отряде ходили все семь грехов — демо обещает три
            // (00-GDD.md §8), и девять человек с семью грехами читались
            // толпой, а не характерами. Имена канон не закрепляет.
            // Навыки разведены так, чтобы уводили по-разному, но все трое
            // проходили порог миссии доли 3 в пять человек.
            new(Loc.N("Вейн Тихий"),          SinType.Sloth,    MoralType.Pious,   40f, 90f, 55f,
                trade: Trade.Mage),
            // Долг в три вылазки — не случайность, а завязка. Строка, которой
            // игра продаётся дословно («ему не платили третью вылазку подряд»),
            // рождается только при долге больше двух, а демо заводило всех
            // с нулём: флагманская реплика была недостижима структурно.
            // Отряду задолжали до пробуждения — тем же приёмом, что и пять
            // пустых палаток: лагерь жил до того, как игрок открыл глаза.
            new(Loc.N("Марга Копатель"),      SinType.Greed,    MoralType.Vicious, 65f, 70f, 40f,
                unpaid: 3, trade: Trade.Peasant, shell: ShellType.Zombie,
                // За что ему не платят (автор, 16 октября): мост. Отряд дрался,
                // он копал монеты, почти всё оставил себе, и отряд почти весь
                // там лёг. Удержанная плата — наказание; механика — 48-PUNISHMENT.
                deed: Deed.Bridge),
            new(Loc.N("Брат Хальд"),          SinType.Pride,    MoralType.Pious,   35f, 95f, 25f,
                trade: Trade.Alchemist),

            // Рядовые. Повести отряд могут, но уведут троих — на миссию
            // доли 3, где нужно пятеро, их не хватит. Это и объясняет
            // игроку, зачем вообще нужен опытный.
            // Двое братьев по оружию. Хорь жаден до чужого, Гурт не говорит
            // ни с кем — и оба держатся друг друга. Пара выбрана из рядовых
            // нарочно: кандидаты в старшие уходят с отрядом, а братство
            // видно только пока оба на виду.
            new(Loc.N("Одноглазый Хорь"),     SinType.Greed,    MoralType.Vicious, 45f, 65f, 0f,
                brother: true, trade: Trade.Hunter, shell: ShellType.Zombie),
            // Уныние Ю — 25, а не прежние 55 от Чревоугодия: на 55 он не
            // исполнял и лагерного «иди» рядом (стенд: 78% отказов), и доля 2
            // ломалась бы об него, как прежде об Гурта. На 25 рядом слушается,
            // издали ленится, а патруль ему скучен — характер виден.
            new(Loc.N("Толстый Ю"),           SinType.Sloth,    MoralType.Neutral, 25f, 80f, 0f,
                trade: Trade.Peasant, shell: ShellType.Zombie),
            new(Loc.N("Лиска"),               SinType.Greed,    MoralType.Neutral, 30f, 85f, 0f,
                trade: Trade.Archer, shell: ShellType.Ghost),
            // Уныние приспущено с сорока: на них Гурт не исполнял даже
            // первый безобидный приказ в лагере, и доля 2 — обучение
            // послушанием — ломалась об одного лентяя. Он остаётся вторым
            // по унынию после Вейна, но лагерный приказ ему уже по силам.
            new(Loc.N("Немой Гурт"),          SinType.Sloth,    MoralType.Vicious, 20f, 85f, 0f,
                brother: true, trade: Trade.Peasant, shell: ShellType.Ghost),

            // Девятый. Пролог обещает, что «воинов видно девять»
            // (docs/09-PROLOGUE.md §4, сцена 1), и число это не
            // произвольное: с доли 2 уходят пятеро, и в лагере обязаны
            // остаться Карган и трое. На восьмерых сходилось трое.
            new(Loc.N("Косой Ждан"),          SinType.Pride,    MoralType.Neutral, 30f, 80f, 0f,
                trade: Trade.Archer),
        };

        private readonly struct CampMember
        {
            public readonly string Name;
            public readonly SinType Sin;
            public readonly MoralType Moral;
            public readonly float Intensity;

            /// <summary>
            /// Верность командиру на начало пролога.
            ///
            /// Задавать её обязательно. Warrior заводится с пятьюдесятью —
            /// это верность незнакомца, а отряд пролога знает Греховода
            /// не первую вылазку. Голос Верности — главный и почти
            /// единственный «за» приказ, и на пятидесяти доля 2, где приказ
            /// обязан исполниться мгновенно и трижды подряд, не срабатывала:
            /// воины отказывались ещё в лагере, до всякого отказа Каргана.
            ///
            /// Это и есть то, что демо тратит: к доле 6 верность уже
            /// подъедена долгом и усталостью, и приказ отойти встречает
            /// не тех людей, что слушались в начале.
            /// </summary>
            public readonly float Loyalty;

            /// <summary>
            /// Навык командования: только размер отряда, который он уведёт
            /// (<see cref="Leadership"/>). Ноль — рядовой. Он тоже может
            /// повести, просто возьмёт троих.
            /// </summary>
            public readonly float Leadership;

            /// <summary>Почему старшим его не поставить. Пусто — можно.</summary>
            public readonly string Unavailable;

            /// <summary>
            /// Сколько вылазок ему не заплатили до начала пролога.
            ///
            /// Ноль у всех, кроме одного, и это не мелочь: Жадность
            /// начинает роптать после второй невыплаты, а строка,
            /// которой игра продаётся дословно, рождается после третьей.
            /// С нулём у всех она была недостижима за всё демо.
            /// </summary>
            public readonly int Unpaid;

            /// <summary>
            /// Пол.
            ///
            /// <b>В демо женщин нет.</b> Женские лица появятся только
            /// в основной игре и только уникальными: их не выдаёт ни
            /// жатва, ни полка, ни вылазка. Правило держится не памятью,
            /// а проверкой — см. <c>unique_women</c> в Tools/check.py,
            /// и отряд пролога в её списке разрешённых мест не стоит.
            ///
            /// Поле здесь всё равно нужно: без него текст о воине
            /// не согласуется, а согласовывать его придётся в тот же
            /// день, когда появится первая женщина.
            ///
            /// Марга — мужчина, несмотря на имя. Я прочитал имя вместо
            /// канона и ошибся; пометка стоит здесь, чтобы следующий
            /// не повторил.
            /// </summary>
            public readonly Gender Gender;

            /// <summary>
            /// Носит ли перк «Брат по оружию».
            ///
            /// Братство считает CombatDecisionContext: брат рядом —
            /// это когда перк есть и у самого воина, и у кого-то
            /// из своих поблизости. Перк лежал в базе и читался
            /// движком, но не было его ни у одной души: ветка Похоти
            /// «он не бросит своего» и прибавка к удару за брата
            /// не срабатывали ни разу за всё время.
            ///
            /// Носителей ровно двое, и это не мелочь: с одним
            /// братство не бывает, с тремя перестаёт быть парой.
            /// </summary>
            public readonly bool Brother;

            /// <summary>Кем он был до отряда. Наклоняет спектры при создании.</summary>
            public readonly Trade Trade;

            /// <summary>
            /// Легенда: его узнаю́т и обращаются иначе. Не титул,
            /// заработанный в игре, а слава, пришедшая с ним.
            /// </summary>
            public readonly bool Legend;

            /// <summary>Тело: скелет, зомби или призрак.</summary>
            public readonly ShellType Shell;

            /// <summary>Деяние, за которое ему держат плату. Нет — не наказан.</summary>
            public readonly Deed Deed;

            public CampMember(string name, SinType sin, MoralType moral,
                float intensity, float loyalty, float leadership,
                string unavailable = "", int unpaid = 0,
                Gender gender = Gender.Male, bool brother = false,
                Trade trade = Trade.None, bool legend = false,
                ShellType shell = ShellType.Skeleton, Deed deed = Deed.None)
            {
                Deed = deed;
                Shell = shell;
                Name = name;
                Sin = sin;
                Moral = moral;
                Gender = gender;
                Intensity = intensity;
                Loyalty = loyalty;
                Leadership = leadership;
                Unavailable = unavailable;
                Unpaid = unpaid;
                Brother = brother;
                Trade = trade;
                Legend = legend;
            }
        }

        void Start()
        {
            if (_spawnOnStart) SpawnCamp();
        }

        /// <summary>
        /// Отряд уходит в следующую сцену в том составе, в каком вышел
        /// из этой. Сцена закрывается — снимаем с живых их состояние.
        /// </summary>
        void OnDestroy()
        {
            if (!_carryOver || _escapeHandoffStaged) return;

            // Сцену закрывает загрузка или «С начала доли»: состав уже
            // возвращён из записи (SaveSystem.ReturnTo — сперва состояние,
            // потом сцена). Снять его с живых уходящей сцены значило бы
            // затереть запись тем, что было в миг смерти: павшие остались бы
            // мёртвыми, ушедшие — выброшенными (14-HANDOFF §105.7).
            if (Core.SaveSystem.Arriving) return;

            SquadRoster.Remember(GetComponentsInChildren<Warrior>());
        }

        internal void StageEscape(IReadOnlyList<Warrior> selected)
        {
            // Preserve the camp's roster order and include exactly the living
            // bodies selected at the gate, not same-name warriors further away.
            var wanted = new HashSet<Warrior>(selected);
            var escaped = new List<Warrior>();
            foreach (var warrior in GetComponentsInChildren<Warrior>())
                if (wanted.Contains(warrior)) escaped.Add(warrior);
            SquadRoster.StagePrologueEscape(escaped);
            _escapeHandoffStaged = true;
        }

        [ContextMenu("Собрать лагерь")]
        public void SpawnCamp()
        {
            // Отношения читаются из общей памяти. Синглтон процессора готов
            // только после всех Awake, поэтому система строится здесь.
            _relSystem = new Core.RelationshipSystem(AOS.MemoryProcessor.Instance);

            // Первая сцена пролога заводит канон, дальнейшие берут то, что
            // от отряда осталось: выбор командира на доле 3 и потери в бою
            // обязаны дожить до последней сцены (00-GDD.md §8).
            bool sandbox = Crypt.CryptMap.IsOpenIn(gameObject.scene);
            if (SquadRoster.NeedsCanonicalParty(sandbox, gameObject.scene.name == Crypt.CryptMap.SceneName))
            {
                SquadRoster.Set(Canon());
                RatBanner.Reset();
                // Starting purses, only once when a genuinely new squad is
                // created. No gold is minted on scene transitions or reload.
                if (!Core.SaveSystem.Arriving &&
                    Inventory.PlayerInventory.Instance != null)
                    Inventory.PlayerInventory.Instance.AddGold(10);        // новая игра — знамя «Крыс» снова у Хоря
            }
            Banner();

            // Ушедших не ставим. Они живут в составе — им возвращаться
            // в эпилоге, — но в сцене их нет и быть не может.
            //
            // До 14 сентября круг собирался из всего состава, и в набег
            // приходили все девять: пятеро, которых игрок только что
            // отправил с командиром, стояли у костра рядом с Карганом.
            // Совет доли 3 ничего не менял на поле, а «пятеро уходят,
            // остаются Карган и трое» (пролог §4) было неправдой ровно
            // в той сцене, ради которой отряд и редеет. Нашёл прогон
            // DemoWalkthrough.
            var squad = new List<SquadRoster.Member>();
            foreach (var m in SquadRoster.Members)
                if (!m.IsAway) squad.Add(m);

            bool keepEscapeWounds = !sandbox && SquadRoster.PrologueEscapeRecorded
                && gameObject.scene.name == Crypt.CryptMap.SceneName;
            for (int i = 0; i < squad.Count; i++)
            {
                var member = squad[i];
                var warrior = SpawnMember(member, PlaceInCircle(i, squad.Count), transform.position,
                    restoreHealth: sandbox);
                // A real escape already captured these survivors. Apply HP
                // after the rig installs the body, without changing story
                // loyalty, purse or commander initialization.
                if (keepEscapeWounds)
                    warrior.SetHealthFraction(ExpeditionHealthRules.RestoreFraction(member.HealthFraction));
            }

            SpawnPlayer();

            Debug.Log($"[ПРОЛОГ] Лагерь собран: {squad.Count} фигур вокруг костра"
                + (string.IsNullOrEmpty(SquadRoster.CommanderName)
                    ? ", командир ещё не выбран." : $", командир — {SquadRoster.CommanderName}."));
        }

        /// <summary>Канонический отряд доли 1, из которого начинается всё.</summary>
        private static IEnumerable<SquadRoster.Member> Canon()
        {
            foreach (var m in Squad)
                yield return new SquadRoster.Member
                {
                    Name = m.Name,
                    Sin = m.Sin,
                    Moral = m.Moral,
                    Gender = m.Gender,
                    Intensity = m.Intensity,
                    Loyalty = m.Loyalty,
                    UnpaidMissions = m.Unpaid,

                    // Опытные помечены кандидатами, но командиром пока
                    // никто: до военного совета доли 3 отряд идёт без старшего.
                    IsCandidate = Leadership.IsExperienced(m.Leadership),
                    IsCommander = false,

                    Leadership = m.Leadership,
                    Unavailable = m.Unavailable,
                    Brother = m.Brother,
                    Trade = m.Trade,
                    Legend = m.Legend,
                    Shell = m.Shell,
                    Gear = OwnGear(m),
                    Pocket = 8
                };
        }

        /// <summary>
        /// Своё железо легенды: слава пришла с ним — и щит с кольчугой тоже.
        /// Автор, 30 сентября: «Каргану нужна изначально броня, чтобы он правда
        /// смог потянуть время хоть чуть-чуть». Одной бронёй время не тянется
        /// (защита гасит удар по 10/(10+D), а толпа бьёт окружённого и в спину):
        /// щит нужен ради стойки — пока он зовёт охотников на себя, он
        /// закрывается (<see cref="Provocation"/>). Замер — docs/41-SHOWCASE.md,
        /// п. 11, и стенд, раздел «ПРОВОКАЦИЯ».
        /// Остальные приходят с пустыми руками: снаряжает их игрок.
        /// </summary>
        private static List<Inventory.InventoryItem> OwnGear(CampMember m)
        {
            if (!m.Legend) return null;

            return new List<Inventory.InventoryItem>
            {
                new Inventory.InventoryItem(Loc.N("Щит Старого Ворона"),
                    Loc.N("Дуб, обитый железом. По краю — зарубки: по одной на каждого, кто не прошёл."),
                    Inventory.ItemType.Equipment, defense: 2f, slot: Inventory.GearSlot.Offhand),
                new Inventory.InventoryItem(Loc.N("Старая кольчуга"),
                    Loc.N("Латаная, но своя. Снимать её он не станет."),
                    Inventory.ItemType.Equipment, defense: 2f, slot: Inventory.GearSlot.Body),
                new Inventory.InventoryItem(Loc.N("Шлем с вороньим пером"),
                    Loc.N("Помятый, с чёрным пером за ремнём. Откуда прозвище — видно издали."),
                    Inventory.ItemType.Equipment, defense: 1f, slot: Inventory.GearSlot.Head),
            };
        }

        /// <summary>
        /// Место в круге определяется индексом, а не случайностью: лагерь
        /// обязан выглядеть одинаково при каждом запуске, иначе игрок
        /// не сможет узнать своих в тумане на второй попытке.
        /// </summary>
        private Vector3 PlaceInCircle(int index, int total)
        {
            float angle = index * Mathf.PI * 2f / Mathf.Max(total, 1);
            return transform.position + new Vector3(
                Mathf.Cos(angle) * _circleRadius,
                0f,
                Mathf.Sin(angle) * _circleRadius);
        }

        /// <summary>
        /// Поставить Греховода в его палатку на холме.
        ///
        /// Место не выдумано: доля 1 пролога — «вышел из палатки на холме,
        /// под ним лагерь» (docs/13-DRIFT.md §2), а с 27 сентября он в ней
        /// и просыпается (слово автора: «Греховод будет просыпаться
        /// в палатке»): выход из неё — первый шаг демо. Палатку ставит
        /// сборщик; ищем её по имени, а не по координатам, чтобы холм можно
        /// было двигать, не трогая этот файл.
        ///
        /// Не нашли — ставим у костра и говорим об этом вслух: Греховод
        /// без места хуже, чем Греховод не на своём месте.
        /// </summary>
        private void SpawnPlayer()
        {
            var tent = GameObject.Find("Палатка Греховода");
            Vector3 where;

            // У постели, лицом ко входу: проснулся. Место ставит сборщик
            // внутри палатки (DemoSceneBuilder.Headquarters).
            var bed = tent != null ? tent.transform.Find("Где проснулся") : null;

            if (bed != null)
            {
                var woke = SinbinderPlayer.Spawn(bed.position, transform.parent);
                if (woke != null) woke.transform.rotation = bed.rotation;
                return;
            }

            if (tent != null)
            {
                // Сцена собрана до 27 сентября: нутра у палатки нет.
                // Перед входом, лицом к лагерю: он только что вышел.
                Vector3 toCamp = transform.position - tent.transform.position;
                toCamp.y = 0f;
                where = tent.transform.position
                      + toCamp.normalized * _playerStepFromTent;
            }
            else
            {
                // Жалуемся только в лагере. В склепе палатки нет по замыслу,
                // и Греховод у костра там верен; предупреждение на каждом
                // входе в склеп учило бы пропускать его и в лагере, где оно
                // означает настоящую поломку (найдено прогоном DemoSmoke).
                if (gameObject.scene.name.Contains("Camp"))
                    Debug.LogWarning("[ПРОЛОГ] Палатки Греховода в сцене нет: "
                                   + "ставлю его у костра. Доля 1 задумана "
                                   + "с холма — пересоберите сцены.");
                where = transform.position + new Vector3(0f, 0f, -_circleRadius * 1.6f);
            }

            var player = SinbinderPlayer.Spawn(where, transform.parent);
            if (player == null) return;

            player.transform.LookAt(new Vector3(
                transform.position.x, player.transform.position.y, transform.position.z));
        }

        /// <summary>
        /// Память души. Пока нужна ровно для одного — перка «Брат
        /// по оружию», по которому движок и узнаёт братьев
        /// (<c>CombatDecisionContext</c>).
        ///
        /// Пустая память и отсутствие памяти — разные вещи: проверка
        /// в движке смотрит <c>Memory?.NarrativePerks</c>, и лишний
        /// пустой мешок у восьмерых ничего не стоит, зато у двоих
        /// в нём лежит то, из-за чего они держатся вместе.
        /// </summary>
        /// <summary>
        /// Деяние из прошлого, которое помнит душа и за которое её наказали.
        /// Пока одно — мост Марги; механика наказания — `48-PUNISHMENT.md`.
        /// </summary>
        public enum Deed { None, Bridge }

        /// <summary>
        /// Что он помнит. Объект памяти — ключ, по которому разговор и Карган
        /// узнают, за что наказан: <see cref="BridgeMemory"/>.
        /// </summary>
        public const string BridgeMemory = Punishment.BridgeDeed;

        private static MemorySeed Memory(SquadRoster.Member member)
            => MemorySeed.ForRosterSpawn(member.Seed, member.SeedCaptured, () => LegacyMemory(member));

        private static MemorySeed LegacyMemory(SquadRoster.Member member)
        {

            foreach (var c in Squad)
                if (c.Name == member.Name && c.Deed == Deed.Bridge)
                    return new MemorySeed
                    {
                        Object = BridgeMemory,
                        // Три невыплаты до пробуждения — две ночи наказания уже
                        // отбыты: оно затянулось ещё до того, как игрок открыл
                        // глаза (Карган: «Наказание затянулось»).
                        Atoned = System.Math.Min(member.UnpaidMissions, Punishment.Limit),
                        Emotion = Loc.N("Вина"),
                        Story = Loc.N("У моста отряд дрался, а он копал монеты. Выкопал много, "
                                    + "почти всё оставил себе — а отряд почти весь там лёг."),
                    };

            if (!member.Brother) return null;

            var seed = new MemorySeed
            {
                Object = Loc.N("брат по оружию"),
                Emotion = Loc.N("Привязанность"),
                Story = Loc.N("Они пришли в отряд вдвоём и с тех пор держатся рядом."),
            };

            seed.NarrativePerks.Add(new NarrativePerk
            {
                PerkName = Loc.N("Брат по оружию"),
                IsFound = true,
            });

            return seed;
        }
        /// <summary>
        /// Один воин по описанию — создатель полигона (<see cref="Crypt.WarriorForge"/>,
        /// docs/53-GENERATOR.md §9). Тем же путём, что лагерь: душа, ремесло, тело,
        /// снаряжение, ноги, значок, — воин настоящий, а не кукла.
        /// </summary>
        public Warrior Forge(SquadRoster.Member member, Vector3 at)
        {
            var warrior = SpawnMember(member, at, transform.position);

            // Сцена уже настроена (AOSSceneSetup — в своём Start): поздно рождённого
            // движок решений не подхватит сам, как не подхватил бы вторую волну
            // охотников. Без этого созданные стояли столбом — решения «—» (27.10).
            var setup = Object.FindFirstObjectByType<AOS.AOSSceneSetup>();
            if (warrior != null && setup != null) setup.SetupWarrior(warrior.gameObject);
            return warrior;
        }

        /// <summary>
        /// Вернувшиеся с вылазки входят в склеп (docs/37-DEMO.md §0, часть 6):
        /// встают рядом в ряд позади отряда, лицом в зал. До 10 октября они
        /// были только строкой эпилога — в склепе их не было, и после конца
        /// истории ни заплатить им, ни послать их было нельзя.
        /// </summary>
        public void Arrive(IReadOnlyList<string> names, bool restoreHealth = false)
        {
            if (names == null || names.Count == 0) return;

            // Спавнер мог не собирать отряд в этой сцене сам.
            _relSystem ??= new Core.RelationshipSystem(AOS.MemoryProcessor.Instance);
            Banner();

            var party = new List<SquadRoster.Member>();
            foreach (var name in names)
                if (SquadRoster.TryGet(name, out var m) && !m.IsAway) party.Add(m);

            var setup = Object.FindFirstObjectByType<AOS.AOSSceneSetup>();
            for (int i = 0; i < party.Count; i++)
            {
                var at = transform.position
                       + new Vector3((i - (party.Count - 1) * 0.5f) * ArriveGap, 0f, -ArriveBehind);
                var warrior = SpawnMember(party[i], at, at + Vector3.forward * 10f, restoreHealth);
                if (setup != null) setup.SetupWarrior(warrior.gameObject);
            }

            Debug.Log($"[ПРОЛОГ] Вернулись с вылазки и вошли: {party.Count}.");
        }

        /// <summary>Шаг между вернувшимися в ряду и насколько ряд позади отряда, метров.</summary>
        private const float ArriveGap = 1.6f, ArriveBehind = 3f;

        private Warrior SpawnMember(SquadRoster.Member member, Vector3 at, Vector3 look,
            bool restoreHealth = false)
        {
            var go = new GameObject(member.Name);
            go.transform.SetParent(transform);
            go.transform.position = at;
            go.transform.LookAt(new Vector3(look.x, at.y, look.z));

            var warrior = go.AddComponent<Warrior>();
            bool alreadyBound = member.SoulSpectra != null;
            var soul = SoulData.FromRoster(member.Name, member.Sin, member.Moral,
                member.Intensity, member.SoulLevel, member.SoulSpectra, Memory(member), member.Gender,
                member.SoulId, member.SoulKin, member.SoulPersonId);

            // Ремесло тянет душу на себя — тем же приёмом, каким это
            // делает оболочка (08-FLOOR.md §3.2). Прикладывается один
            // раз, при создании: второй вызов удвоил бы наклон.
            soul.SetTrade(member.Trade);
            if (!alreadyBound) Trades.Apply(soul, member.Trade);

            // Слава не зарабатывается на месте: она пришла с ним.
            // Дальше её читают те, кто встречает его через строй.
            if (member.Legend) warrior.Reputation.LegendaryUnlocked = true;
            if (alreadyBound)
                warrior.RestoreBoundBody(soul, member.Shell, _relSystem, member.IsCommander, Team.Player, member.WarriorId);
            else
                warrior.Initialize(soul, member.Shell, _relSystem, member.IsCommander, Team.Player, member.WarriorId);

            // Имя, заслуженное в прошлой доле, — при нём (SquadRoster.Member.Title).
            AOS.TitleManager.Bestow(warrior, member.Title);
            // И путь к следующему — подвиги, уважение, страх (проверка сохранений 23.11).
            SquadRoster.ApplyDeeds(warrior, member);

            // Сбежавший уносит своё, включая раскладку по местам.
            warrior.RestoreEquipment(member.Equipment, member.Gear);
            if (!restoreHealth)
            {
                warrior.ChangeLoyalty(member.Loyalty - warrior.Loyalty);
                warrior.UnpaidMissions = member.UnpaidMissions;
                warrior.Pocket(member.Pocket);
            }

            // Ноги, урон, усталость, значок над головой — всё общее сразу.
            // Собиралось это только в UnitFactory, которым пролог
            // не пользуется: воины выходили без агента и не могли сделать
            // ни шага, а без значка не работала первая ступень лестницы.
            WarriorRig.Attach(go);
            if (restoreHealth)
                warrior.RestoreExpeditionCondition(member);

            // Жатва душ: сцена 4 учит ей, а научить некому, если её
            // некому и делать. Раньше жнец висел только в тестовой сцене.
            go.AddComponent<SoulHarvester>();

            // И вторая половина того же урока: собранную душу надо во что-то
            // вложить, иначе жатва — просто исчезновение трупа.

            // Опытного видно ростом ещё до совета: игрок должен успеть
            // разглядеть тех, из кого будет выбирать. Разница остаётся
            // и на модели — там она станет разницей в силуэте.
            bool seasoned = member.IsCommander || member.IsCandidate;

            // Девять фигур у костра — девять людей, а не два размера.
            // Рост и сложение разводятся по имени: одинаковое имя даёт
            // одинаковое тело в любом запуске, случайности здесь нет.
            // Разброс небольшой нарочно: заметный в ряду, но не шарж.
            int stamp = Wardrobe.Stamp(member.Name);
            float tall = (seasoned ? 1.50f : 1.20f) * (0.95f + (stamp % 6) * 0.02f);
            float thick = 0.50f * (0.90f + ((stamp / 6) % 6) * 0.04f);

            // Братьев видно по одной ленте на плече на двоих (Wardrobe,
            // «BrotherBand»). Бирюзовый куб над головой висел здесь и после
            // ленты — автор, 23 октября: «убери летающий знак у братьев».
            WarriorLook.Build(go, member.Shell, tall, thick, tall * 0.5f);

            // Знамя «Крыс» — на том, кто его несёт: Хорь с начала,
            // в склепе — тот, кто донёс (RatBanner).
            RatBanner.Dress(warrior);

            // Примета Марги Копателя — копает у края лагеря (DiggerHabit, 26.10).
            if (Wardrobe.Digger(warrior) && go.GetComponent<DiggerHabit>() == null)
                go.AddComponent<DiggerHabit>();

            // Примета Вейна Тихого — свеча, полог его палатки тлеет (CandleHabit, 26.10).
            if (CandleHabit.Reader(warrior) && go.GetComponent<CandleHabit>() == null)
                go.AddComponent<CandleHabit>();

            // Навык Каргана Старого Ворона — «Вороньим следом» (CrowStep, 26.10).
            if (CrowStep.Raven(warrior) && go.GetComponent<CrowStep>() == null)
                go.AddComponent<CrowStep>();

            return warrior;
        }

        /// <summary>
        /// Знамя «Крыс» живёт там же, где отряд: в лагере и в склепе
        /// (docs/32-CAMP.md §12). Ставится один раз на спавнер.
        /// </summary>
        private void Banner()
        {
            if (GetComponent<RatBanner>() == null) gameObject.AddComponent<RatBanner>();
        }
    }
}
