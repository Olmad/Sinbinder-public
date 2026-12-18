// Перевод: текст через Loc
using System.Collections.Generic;
using UnityEngine;
using Sinbinder.Core;

namespace Sinbinder.Gameplay
{
    /// <summary>
    /// Отряд между сценами.
    ///
    /// Демо требует «возвращение выжившего отряда, состав которого зависит
    /// от выбора командира в начале» (00-GDD.md §8). До этого списка каждая
    /// сцена собирала все восемь фигур заново: и выбор командира на доле 3,
    /// и потери в бою умирали вместе со сценой, а обещание §8 было
    /// невыполнимо в принципе.
    ///
    /// Здесь лежит только то, чего нельзя пересчитать: кто дожил, с какой
    /// верностью, сколько ему не доплатили и кого игрок поставил командиром.
    /// Отношения сюда не попадают намеренно — они складываются из общей
    /// памяти и считаются заново, а отдельное поле связи создало бы вторую
    /// правду о персонаже.
    ///
    /// Вылазки выбирают бойцов по имени. Снаряжение следует за
    /// идентификатором воина при смене сцены и загрузке.
    /// </summary>
    public static class SquadRoster
    {
        public struct Member
        {
            public string Name;
            public string WarriorId;
            public bool JoinedAfterRaid;
            public SinType Sin;
            public MoralType Moral;
            public Gender Gender;
            public float Intensity;
            // Null is legacy/new unbound data, not a captured neutral soul.
            public float[] SoulSpectra;
            public int SoulLevel;
            // Soul identity is distinct from WarriorId (the body's identity).
            public string SoulId;
            public string SoulPersonId;
            public string SoulKin;
            public float Loyalty;
            // 0 is old save / no recorded wounds; interpreted as full health.
            public float HealthFraction;
            // Runtime-only evidence recorded by fresh scene capture. The
            // compatibility normalizer maps invalid health to full, which is
            // not evidence that a new forest projection may use it.
            internal bool ForestConditionKnown;
            public int UnpaidMissions;

            /// <summary>
            /// Что на нём надето (docs/34-GEAR.md §9.4). Живёт здесь, а не
            /// только на теле: тело остаётся в сцене, а вещи на сбежавших
            /// обязаны уйти вместе с ними (решение автора, 24 сентября).
            /// До этого всё надетое пропадало при каждой смене доли.
            /// </summary>
            public List<Inventory.InventoryItem> Gear;
            public List<Inventory.EquippedItem> Equipment;

            /// <summary>Золото в личном кармане (§9.3). Уходит вместе с ним.</summary>
            public int Pocket;

            /// <summary>
            /// Носит ли перк «Брат по оружию». Живёт в реестре, а не
            /// только в составе лагеря: реестр переживает смену сцен,
            /// и братья обязаны остаться братьями в разгроме.
            /// </summary>
            public bool Brother;

            /// <summary>Ремесло души. Живёт в реестре: оно её свойство,
            /// а не свойство сцены, и переживает переход вместе с ней.</summary>
            public Core.Trade Trade;

            /// <summary>
            /// Память, пришедшая с ним: история сгенерированного (docs/53-GENERATOR.md §11 —
            /// как умер и как душа попала к нам). Пусто — память по составу лагеря.
            /// </summary>
            public Core.MemorySeed Seed;
            // True even for an explicitly absent biography; false for legacy roster data.
            public bool SeedCaptured;

            /// <summary>Слава, пришедшая с ним. Не заработанный титул.</summary>
            public bool Legend;

            /// <summary>
            /// Подвиги, уважение и страх (ReputationData) — путь к званию. С 23.11 живут здесь,
            /// как звание: тело остаётся в сцене, и счёт подвигов обнулялся каждой сменой доли.
            /// </summary>
            public List<AOS.DeedRecord> Deeds;
            public float Respect;
            public float Fear;

            /// <summary>
            /// Заработанный титул словом («Костекоп»; пусто — нет). Живёт
            /// здесь с 16 октября: титул лежит на теле (<c>ReputationData</c>),
            /// тело остаётся в сцене, и заслуживший имя в набеге входил в склеп
            /// без него. Вешает обратно <c>TitleManager.Bestow</c>.
            /// </summary>
            public string Title;

            /// <summary>
            /// Имя на экране — по тому же старшинству, что у воина в сцене
            /// (<see cref="Naming"/>): титул, иначе ремесло к имени из одного
            /// слова. Для окон, где воина в сцене нет: карта вылазок, эпилог.
            /// <see cref="Name"/> — голое имя, по нему ищут.
            /// </summary>
            public string ShownName => Naming.Full(Name, Trade, "",
                string.IsNullOrEmpty(Title) ? "" : Title + " " + Name);

            /// <summary>
            /// Тело: скелет, зомби, призрак. Живёт в составе, а не в сцене:
            /// зомби у костра обязан войти в склеп зомби и вернуться с вылазки
            /// в своём теле. По умолчанию — скелет, каким отряд был до 25 сентября.
            /// </summary>
            public ShellType Shell;

            /// <summary>Один из трёх, кого можно поставить командиром на доле 3.</summary>
            public bool IsCandidate;

            /// <summary>Кого игрок выбрал. До совета — ни один.</summary>
            public bool IsCommander;

            /// <summary>
            /// Навык командования. Определяет только размер отряда,
            /// который этот воин уведёт (<see cref="Leadership"/>).
            /// Ноль — рядовой: вести может, но возьмёт троих.
            /// </summary>
            public float Leadership;

            /// <summary>
            /// Ушёл с отрядом на доле 2. Такого нет ни в одной сцене
            /// пролога, и он обязан пережить их все: вернётся он только
            /// в эпилоге (docs/09-PROLOGUE.md §4, сцена 8).
            /// </summary>
            public bool IsAway;

            /// <summary>
            /// Почему его нельзя поставить старшим. Пусто — можно.
            /// Причина показывается игроку прямо в строке совета, чтобы
            /// он не жал кнопку, которая соврёт (docs/09-PROLOGUE.md §6).
            /// </summary>
            public string Unavailable;
        }

        private static readonly List<Member> _members = new();

        // An empty committed party is not the absence of an escape. Keep the
        // pending handoff detached until the destination actually loads.
        private sealed class EscapeHandoff
        {
            public readonly List<Member> Roster;
            public bool ForestBypassed;
            public readonly float HeroHealth;

            public EscapeHandoff(List<Member> roster, float heroHealth)
            {
                Roster = roster;
                HeroHealth = heroHealth;
            }
        }
        private static EscapeHandoff _pendingEscape;
        // Runtime-only receipt for the existing Crypt title, never serialized.
        private static int? _forestBypassArrival;
        internal static bool PrologueEscapeRecorded { get; private set; }

        private sealed class ForestTransit
        {
            internal readonly PrologueForestRoute<EscapeHandoff> Route;
            internal readonly PrologueForestRoute<EscapeHandoff>.Leg Forest;
            internal int? ForestHandle;
            internal bool LoadingCrypt;
            internal SinbinderPlayer Hero;
            internal float ExitHeroHealth;
            internal readonly IReadOnlyList<ForestHunterDeparture> Hunters;

            internal ForestTransit(PrologueForestRoute<EscapeHandoff> route,
                                   PrologueForestRoute<EscapeHandoff>.Leg forest,
                                   IReadOnlyList<ForestHunterDeparture> hunters)
            {
                Route = route;
                Forest = forest;
                Hunters = hunters;
            }
        }

        internal enum ForestArrival { Ordinary, KeepPending, IgnoreAdditive }
        private static ForestTransit _forestTransit;
        internal static bool PrologueForestInTransit => _forestTransit != null;
        // Guard both accepted scene requests, not the playable interval
        // between them. Returning to a checkpoint is still valid there.
        internal static bool PrologueForestLoadPending =>
            _forestTransit != null && (!_forestTransit.ForestHandle.HasValue || _forestTransit.LoadingCrypt);

        internal static void StagePrologueEscape(IEnumerable<Warrior> escaped)
        {
            if (PrologueForestInTransit) return;
            var hero = SinbinderPlayer.Instance;
            float health = hero != null && !hero.IsDead
                ? ExpeditionHealthRules.Capture(hero.HP, hero.MaxHP)
                : 0f;
            // The forest probe has no live Sinbinder. Carry the admitted camp
            // state with the same lifetime as the escaped party, not in the probe.
            _pendingEscape = new EscapeHandoff(BuildSceneRoster(escaped, out _), health);
        }

        internal static bool TryBeginForestTransit(string activeScene, bool developmentBuild,
                IReadOnlyList<string> arguments, System.Func<string, bool> canLoad,
                System.Func<string, bool> requestLoad,
                System.Func<IReadOnlyList<ForestHunterDeparture>> captureHunters = null)
        {
            if (PrologueForestInTransit || requestLoad == null) return false;
            var route = new PrologueForestRoute<EscapeHandoff>(developmentBuild, arguments, canLoad);
            var forest = route.AfterRaid(activeScene, _pendingEscape);
            if (forest.Scene == null) return false;
            forest.Handoff.ForestBypassed = route.ForestRequested && forest.Scene == Crypt.CryptMap.SceneName;
            if (forest.Scene == Crypt.CryptMap.SceneName) return false;
            _forestTransit = new ForestTransit(route, forest, captureHunters?.Invoke());
            if (requestLoad(forest.Scene)) return true;

            // The request was rejected before Unity accepted it. Let the
            // same staged batch take the usual direct route instead.
            forest.Handoff.ForestBypassed = true;
            _forestTransit = null;
            return false;
        }

        // The test window may offer recovery only for the same settled scene
        // and handoff which can make the actual exit request.
        internal static bool IsSettledForestScene(string scene, int handle) =>
            IsSettledForestScene(_forestTransit, scene, handle);

        private static bool IsSettledForestScene(ForestTransit transit, string scene, int handle) =>
            transit != null && transit.Forest.Scene == scene && transit.ForestHandle == handle
            && !transit.LoadingCrypt && ReferenceEquals(transit.Forest.Handoff, _pendingEscape);

        internal static bool TryBindForestHero(string scene, int handle, SinbinderPlayer hero)
        {
            var transit = _forestTransit;
            if (!IsSettledForestScene(transit, scene, handle) ||
                !ReferenceEquals(transit.Hero, null) || !IsForestHero(hero, scene, handle))
                return false;
            float health = transit.Forest.Handoff.HeroHealth;
            if (!(health > 0f)) return false;

            // Seed only the admitted forest body, after its rig is initialized.
            // SaveSystem's pending value belongs to disk/real Crypt arrivals.
            hero.SetHealthFraction(ExpeditionHealthRules.RestoreFraction(health));
            transit.Hero = hero;
            return true;
        }

        private static bool IsForestHero(SinbinderPlayer hero, string scene, int handle)
            => hero != null && !hero.IsDead && ReferenceEquals(SinbinderPlayer.Instance, hero)
                && hero.gameObject.scene.name == scene && hero.gameObject.scene.handle == handle;

        // Unknown source (null) and a verified empty wave are distinct.
        // Do not expose the snapshot outside the settled, owned forest leg.
        internal static bool TryReadForestHunters(string scene, int handle,
                                                  out IReadOnlyList<ForestHunterDeparture> hunters)
        {
            hunters = IsSettledForestScene(_forestTransit, scene, handle) ? _forestTransit.Hunters : null;
            return hunters != null;
        }

        // Display only the frozen record of the fighters who actually left
        // camp with the hero, not the separate expedition saved for the epilogue.
        internal static bool TryDescribeForestParty(string scene, int handle, out string summary)
        {
            summary = null;
            var transit = _forestTransit;
            if (!IsSettledForestScene(transit, scene, handle)) return false;

            int count = 0;
            var names = new List<string>(3);
            foreach (var member in transit.Forest.Handoff.Roster)
            {
                if (member.IsAway) continue;
                count++;
                if (names.Count >= 3 || string.IsNullOrWhiteSpace(member.Name)) continue;
                names.Add(Loc.Name(member.ShownName));
            }

            if (count == 0) summary = Loc.T("Вы выбрались из лагеря в одиночку.");
            else if (names.Count == 0) summary = Loc.F("С вами выбрались бойцы: {0}.", count);
            else
            {
                string listed = string.Join(", ", names);
                summary = count > names.Count
                    ? Loc.F("Из лагеря с вами выбрались: {0} и ещё {1}.", listed, count - names.Count)
                    : Loc.F("Из лагеря с вами выбрались: {0}.", listed);
            }

            return true;
        }

        // Display data only: the isolated forest view cannot mutate the roster,
        // remember a warrior, grant equipment, or change canonical crypt spawn.
        internal readonly struct ForestCompanion
        {
            internal readonly string BodyId, SoulId, PersonId, Name, ShownName;
            internal readonly ShellType Shell;
            internal readonly Trade Trade;
            internal readonly Gender Gender;
            internal readonly float HealthFraction;
            internal readonly bool IsCommander, IsCandidate, Legend;

            internal ForestCompanion(Member source)
            {
                BodyId = source.WarriorId;
                SoulId = source.SoulId;
                PersonId = source.SoulPersonId;
                Name = source.Name;
                ShownName = source.ShownName;
                Shell = source.Shell;
                Trade = source.Trade;
                Gender = source.Gender;
                HealthFraction = source.HealthFraction;
                IsCommander = source.IsCommander;
                IsCandidate = source.IsCandidate;
                Legend = source.Legend;
            }

            internal bool Valid => !string.IsNullOrWhiteSpace(BodyId) &&
                !string.IsNullOrWhiteSpace(SoulId) && !string.IsNullOrWhiteSpace(PersonId) &&
                !string.IsNullOrWhiteSpace(Name) && HealthFraction > 0f && HealthFraction <= 1f;
        }

        // Unknown and genuinely solo are distinct. The same name does not
        // identity-match a warrior; similarly PersonId describes the same life,
        // not the current soul/custody instance (two bodies can share that history).
        internal static bool TryReadForestCompanions(string scene, int handle,
            out IReadOnlyList<ForestCompanion> companions)
        {
            companions = null;
            var transit = _forestTransit;
            if (!IsSettledForestScene(transit, scene, handle)) return false;

            var bodies = new HashSet<string>(System.StringComparer.Ordinal);
            var souls = new HashSet<string>(System.StringComparer.Ordinal);
            var projected = new List<ForestCompanion>();
            // Absence does not need new data, but a known remote body or soul
            // may not be simultaneously projected in the forest.
            foreach (var member in transit.Forest.Handoff.Roster)
            {
                if (!member.IsAway) continue;
                if (!string.IsNullOrWhiteSpace(member.WarriorId)) bodies.Add(member.WarriorId);
                if (!string.IsNullOrWhiteSpace(member.SoulId)) souls.Add(member.SoulId);
            }
            foreach (var member in transit.Forest.Handoff.Roster)
            {
                // A fighter on the council's expedition is not physically here.
                if (member.IsAway) continue;
                var actor = new ForestCompanion(member);
                if (!member.ForestConditionKnown || !actor.Valid || !bodies.Add(actor.BodyId) || !souls.Add(actor.SoulId))
                    return false; // refuse ambiguous projection, never substitute a canon fighter
                projected.Add(actor);
            }

            companions = projected.AsReadOnly();
            return true;
        }

        internal static bool TryFinishForestTransit(string activeScene, int sceneHandle,
                                                     System.Func<string, bool> requestLoad,
                                                     SinbinderPlayer hero = null)
        {
            var transit = _forestTransit;
            if (requestLoad == null || !IsSettledForestScene(transit, activeScene, sceneHandle))
                return false;
            if (!ReferenceEquals(transit.Hero, hero) ||
                (!ReferenceEquals(hero, null) && !IsForestHero(hero, activeScene, sceneHandle)))
                return false;

            var crypt = transit.Route.AfterForest(activeScene, transit.Forest);
            if (crypt.Scene == null) return false;
            transit.ExitHeroHealth = hero == null ? 0f : ExpeditionHealthRules.Capture(hero.HP, hero.MaxHP);
            transit.LoadingCrypt = true;
            if (requestLoad(crypt.Scene)) return true;

            // We are still on the confirmed forest leg; allow the player to
            // retry, or load the untouched earlier checkpoint.
            transit.LoadingCrypt = false;
            transit.ExitHeroHealth = 0f;
            return false;
        }

        internal static ForestArrival OnForestSceneLoaded(string scene, int sceneHandle, bool single, bool fromSave)
        {
            var transit = _forestTransit;
            // Every admitted escape belongs to its Single scene request,
            // including the normal short path without a forest opt-in.
            if (!single && !fromSave && (transit != null || _pendingEscape != null))
                return ForestArrival.IgnoreAdditive;
            if (transit == null) return ForestArrival.Ordinary;

            if (!fromSave && ReferenceEquals(transit.Forest.Handoff, _pendingEscape))
            {
                if (!transit.LoadingCrypt && scene == transit.Forest.Scene &&
                    (!transit.ForestHandle.HasValue || transit.ForestHandle == sceneHandle))
                {
                    transit.ForestHandle = sceneHandle;
                    return ForestArrival.KeepPending;
                }

                if (transit.LoadingCrypt && transit.ForestHandle.HasValue && scene == Crypt.CryptMap.SceneName)
                    return ForestArrival.Ordinary; // Commit before the crypt checkpoint and spawner.
            }

            // A different Single scene (e.g. a debug load) is not our leg.
            _pendingEscape = null;
            _forestTransit = null;
            return ForestArrival.Ordinary;
        }

        internal static bool TakeForestBypassNotice(int sceneHandle)
        {
            if (_forestBypassArrival != sceneHandle) return false;
            _forestBypassArrival = null;
            return true;
        }

        internal static float CompletePrologueEscapeArrival(bool ordinaryCryptArrival, int? singleSceneHandle)
        {
            var pending = _pendingEscape;
            float health = _forestTransit?.ExitHeroHealth ?? 0f;
            if (singleSceneHandle.HasValue)
            {
                if (ordinaryCryptArrival && pending?.ForestBypassed == true)
                    _forestBypassArrival = singleSceneHandle;
                else if (!ordinaryCryptArrival || _forestBypassArrival != singleSceneHandle)
                    _forestBypassArrival = null;
            }
            if (ordinaryCryptArrival && pending != null)
            {
                _members.Clear();
                _members.AddRange(pending.Roster);
                PrologueEscapeRecorded = true;
            }
            // Discard only after installing the snapshot at a valid crypt, or
            // when the ordinary arrival path explicitly rejects the handoff.
            _pendingEscape = null;
            _forestTransit = null;
            return ordinaryCryptArrival ? (health > 0f ? health : pending?.HeroHealth ?? 0f) : 0f;
        }

        internal static void RestorePrologueEscape(bool recorded)
        {
            _pendingEscape = null;
            _forestTransit = null;
            _forestBypassArrival = null;
            PrologueEscapeRecorded = recorded;
        }

        internal static bool NeedsCanonicalParty(bool sandbox, bool storyCrypt)
            => !HasSquad && !sandbox && !(storyCrypt && PrologueEscapeRecorded);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetEscapeHandoff() => RestorePrologueEscape(false);

        public static IReadOnlyList<Member> Members => _members;
        public static bool HasSquad => _members.Count > 0;

        /// <summary>Имя выбранного командира или пусто, если совет ещё не был.</summary>
        public static string CommanderName
        {
            get
            {
                foreach (var m in _members) if (m.IsCommander) return m.Name;
                return "";
            }
        }

        /// <summary>Кто ушёл на вылазку и не показывается до эпилога.</summary>
        public static IEnumerable<Member> Away
        {
            get
            {
                foreach (var m in _members) if (m.IsAway) yield return m;
            }
        }

        /// <summary>
        /// Может ли он уйти на вылазку прямо сейчас: не телохранитель
        /// и не в пути с другим отрядом.
        /// </summary>
        public static bool CanGo(Member m)
            => string.IsNullOrEmpty(m.Unavailable) && !m.IsAway;

        /// <summary>
        /// Кого старший возьмёт, если игрок не выберет сам, — без старшего,
        /// на <paramref name="size"/> минус одно место. Это прежнее правило
        /// набора, и до 16 октября оно было единственным: игрок выбирал
        /// старшего, а спутников ему подбирал список. Теперь это подсказка:
        /// окно выбора открывается с ней, и не тронувший ничего получает
        /// ровно то, что получал раньше.
        ///
        /// Порядок — по списку, без Random. <paramref name="keepExperienced"/> —
        /// в прологе опытные по подсказке остаются в лагере: так он не пустеет
        /// к набегу. Игрок может взять их сам.
        /// </summary>
        public static List<string> Suggest(string commanderName, int size, bool keepExperienced)
        {
            var party = new List<string>();
            foreach (var m in _members)
            {
                if (party.Count >= size - 1) break;
                if (m.Name == commanderName || !CanGo(m) || !HasUniqueName(m.Name)) continue;
                if (keepExperienced && Leadership.IsExperienced(m.Leadership)) continue;
                party.Add(m.Name);
            }
            return party;
        }

        /// <summary>
        /// Отправить отряд по подсказке (<see cref="Suggest"/>): в прологе
        /// опытные остаются. Для тех, кто посылает без окна выбора, —
        /// самопроверки и сцен без игрока.
        /// </summary>
        public static void SendAway(string commanderName, int size)
            => SendAway(commanderName, Suggest(commanderName, size, keepExperienced: true));

        /// <summary>То же, с выбором, держать ли опытных дома.</summary>
        public static void SendAway(string commanderName, int size, bool keepExperienced)
            => SendAway(commanderName, Suggest(commanderName, size, keepExperienced));

        /// <summary>
        /// Отправить старшего и тех, кого выбрал игрок (решение автора, 16 октября:
        /// «по плану можно выбирать командира и его отряд из списка всех воинов»;
        /// <c>00-GDD.md</c> §5: «сбор отряда → выбор командира → вылазка»).
        /// Кто не может уйти (<see cref="CanGo"/>), не уходит, даже если назван.
        /// </summary>
        public static void SendAway(string commanderName, ICollection<string> party)
        {
            int taken = 0;
            for (int i = 0; i < _members.Count; i++)
            {
                var m = _members[i];
                bool named = m.Name == commanderName || (party != null && party.Contains(m.Name));
                // Старшего уже проверили, когда давали выбрать; спутник,
                // названный по ошибке (телохранитель, ушедший), — остаётся.
                if (!named || m.IsAway) continue;
                if (m.Name != commanderName && !CanGo(m)) continue;

                m.IsAway = true;
                _members[i] = m;
                taken++;
            }

            Debug.Log($"[ОТРЯД] С {commanderName} ушли {taken}. "
                    + $"Остались {_members.Count - taken}.");
        }

        /// <summary>
        /// Отряд вернулся. Кого нет в списке выживших — тот не вернулся,
        /// и его в составе больше нет.
        ///
        /// <b>И каждому вернувшемуся прибавляется невыплата.</b> Это
        /// не мелочь учёта, а тот самый рычаг: долг — единственная
        /// причина отказа, которую игрок может убрать заранее
        /// (<c>12-BALANCE.md</c>, «Долг»). Пока вылазка ничего не стоила,
        /// рычага не было; теперь после каждой ему должны, и заплатить
        /// или нет — решение.
        /// </summary>
        /// <summary>
        /// Вернуть одну вылазку, а не всех ушедших: из склепа уходят, пока
        /// отряд, посланный из лагеря, ещё в пути. Прежний <see cref="ComeBack(IReadOnlyList{string})"/>
        /// снимал всех ушедших разом — и тех, кто на эту вылазку не ходил,
        /// не найдя их среди вернувшихся, вычёркивал из отряда как павших.
        /// </summary>
        public static void ComeBack(IReadOnlyList<string> party, IReadOnlyList<string> survivors)
            => ComeBack(party, survivors, clearCommander: false);

        internal static void ComeBack(IReadOnlyList<string> party, IReadOnlyList<string> survivors,
            bool clearCommander)
        {
            for (int i = _members.Count - 1; i >= 0; i--)
            {
                var m = _members[i];
                if (!m.IsAway || !Contains(party, m.Name)) continue;

                if (!Contains(survivors, m.Name)) { _members.RemoveAt(i); continue; }

                m.IsAway = false;
                if (clearCommander) m.IsCommander = false;
                m.UnpaidMissions++;
                _members[i] = m;
            }
        }

        private static bool Contains(IReadOnlyList<string> names, string name)
        {
            if (names == null) return false;
            for (int j = 0; j < names.Count; j++)
                if (names[j] == name) return true;
            return false;
        }

        public static void ComeBack(IReadOnlyList<string> survivors)
        {
            for (int i = _members.Count - 1; i >= 0; i--)
            {
                var m = _members[i];
                if (!m.IsAway) continue;

                bool alive = false;
                if (survivors != null)
                    for (int j = 0; j < survivors.Count; j++)
                        if (survivors[j] == m.Name) { alive = true; break; }

                if (!alive) { _members.RemoveAt(i); continue; }

                m.IsAway = false;
                m.IsCommander = false;
                m.UnpaidMissions++;
                _members[i] = m;
            }
        }

        /// <summary>
        /// Сдвинуть верность одного по имени.
        ///
        /// Нужно тому, кто судит о поступке: сам роcтер не знает,
        /// что случилось на дороге, и знать не должен. Он хранит людей,
        /// а не мораль.
        /// </summary>
        public static void ShiftLoyalty(string name, float delta)
        {
            if (string.IsNullOrEmpty(name) || Mathf.Approximately(delta, 0f)) return;

            for (int i = 0; i < _members.Count; i++)
            {
                if (_members[i].Name != name) continue;

                var m = _members[i];
                m.Loyalty = Mathf.Clamp(m.Loyalty + delta, 0f, 100f);
                _members[i] = m;
                return;
            }
        }

        /// <summary>
        /// The AOS simulator has already determined who survived and how
        /// wounded they are. Apply ONLY that named survivor's condition;
        /// never re-roll damage when the party reaches home.
        /// </summary>
        public static void ApplyExpeditionHealth(string name, float fraction)
        {
            if(string.IsNullOrEmpty(name)) return;
            float safe=ExpeditionHealthRules.RestoreFraction(fraction);
            for(int i=0;i<_members.Count;i++)
            {
                var member=_members[i];
                if(member.Name!=name || !member.IsAway) continue;
                member.HealthFraction=safe;
                _members[i]=member;
                return;
            }
        }

        /// <summary>
        /// Actual crypt repair after an expedition, not a save-file heal.
        /// This is only available to present (not away) wounded warriors.
        /// The caller charges the player's inventory and synchronizes any
        /// currently spawned scene body before saving.
        /// </summary>
        public static bool RepairReturnedWarrior(string name)
        {
            if(string.IsNullOrEmpty(name)) return false;
            for(int i=0;i<_members.Count;i++)
            {
                var member=_members[i];
                if(member.Name!=name || member.IsAway ||
                   ExpeditionHealthRules.TreatmentCost(member.HealthFraction)==0)
                    continue;
                member.HealthFraction=1f;
                _members[i]=member;
                return true;
            }
            return false;
        }

        /// <summary>Заплатить всем: долги обнуляются, верность растёт.</summary>
        public static void PayEveryone()
        {
            for (int i = 0; i < _members.Count; i++)
            {
                var m = _members[i];
                if (m.UnpaidMissions <= 0) continue;

                m.UnpaidMissions = 0;
                m.Loyalty = Mathf.Min(100f, m.Loyalty + 5f);
                _members[i] = m;
            }
        }

        public static void Set(IEnumerable<Member> members)
        {
            _members.Clear();
            var ids = new HashSet<string>();
            foreach (var member in members)
            {
                var m = member;
                if (string.IsNullOrEmpty(m.WarriorId) || !ids.Add(m.WarriorId))
                {
                    m.WarriorId = System.Guid.NewGuid().ToString();
                    ids.Add(m.WarriorId);
                }
                _members.Add(m);
            }
        }

        /// <summary>
        /// Запомнить выбор игрока. Командир остаётся один: остальные
        /// кандидаты возвращаются в строй рядовыми.
        /// </summary>
        /// <summary>
        /// Immediate transfer of a warrior's pocket into the roster used
        /// by SaveSystem.Snapshot. Without this, card stakes could vanish
        /// on save/reload because only the old pocket value was written.
        /// Away members are deliberately never overwritten.
        /// </summary>
        /// <summary>
        /// Return escrow after a scene has destroyed the warrior object.
        /// Only the persistent roster can receive those coins safely.
        /// </summary>
        public static void CreditPocket(string name, int amount)
        {
            if (string.IsNullOrEmpty(name) || amount <= 0) return;
            for (int i = 0; i < _members.Count; i++)
            {
                var member = _members[i];
                if (member.Name != name) continue;
                member.Pocket = checked(member.Pocket + amount);
                _members[i] = member;
                break;
            }
        }

        internal static bool TryCreditPocketById(string id, int amount)
        {
            if (string.IsNullOrEmpty(id) || amount <= 0) return false;
            for (int i = 0; i < _members.Count; i++)
            {
                var member = _members[i];
                if (member.WarriorId != id) continue;
                if ((long)member.Pocket + amount > int.MaxValue) return false;
                member.Pocket += amount;
                _members[i] = member;
                return true;
            }
            return false;
        }

        public static void SyncPocket(Warrior warrior)
        {
            if (warrior == null || warrior.Soul == null) return;
            int index = PresentMemberIndex(warrior);
            if (index < 0) return;

            var member = _members[index];
            member.Pocket = warrior.PocketGold;
            _members[index] = member;
        }

        internal static IEnumerable<Member> SaveSnapshot(IEnumerable<Warrior> liveWarriors,
            bool captureCondition, bool captureRaidPay = false)
        {
            var owners = new Dictionary<int, Warrior>();
            var ambiguous = new HashSet<int>();
            foreach (var warrior in liveWarriors)
            {
                if (!IsEquipmentOwner(warrior) || !warrior.gameObject.activeInHierarchy || warrior.IsDead) continue;
                int index = PresentMemberIndex(warrior);
                if (index >= 0 && !owners.TryAdd(index, warrior) && owners[index] != warrior)
                    ambiguous.Add(index);
            }

            for (int i = 0; i < _members.Count; i++)
            {
                var member = _members[i];
                if (!ambiguous.Contains(i) && owners.TryGetValue(i, out var warrior))
                {
                    member = CaptureSoul(warrior, member);
                    member = CaptureEquipment(warrior, member);
                    // Звание и подвиги, заслуженные в этой же сцене, — тоже в запись (проверка 23.11:
                    // снимок брал только вещи, и загрузка отнимала имя, полученное после смены доли).
                    string title = AOS.TitleManager.TitleOf(warrior);
                    if (!string.IsNullOrEmpty(title)) member.Title = title;
                    CaptureDeeds(warrior, ref member);
                    if (captureCondition) member = CaptureCondition(warrior, member);
                    else if (captureRaidPay)
                    {
                        // The story crypt has not opened the sandbox yet, but the
                        // actual loyalty and debt from its one-time wage matter.
                        member.Loyalty = warrior.Loyalty;
                        member.UnpaidMissions = warrior.UnpaidMissions;
                    }
                }
                yield return member;
            }
        }

        internal static void SyncEquipment(Warrior warrior)
        {
            if (!IsEquipmentOwner(warrior)) return;
            int index = PresentMemberIndex(warrior);
            if (index >= 0) _members[index] = CaptureEquipment(warrior, _members[index]);
        }

        private static bool IsEquipmentOwner(Warrior warrior)
            => warrior != null && warrior.Soul != null && warrior.Team == Team.Player && !(warrior is SinbinderPlayer);

        /// <summary>Вылазка уже забронировала это тело, даже если оно ещё есть на сцене.</summary>
        internal static bool IsAwayForExpedition(Warrior warrior)
        {
            if (warrior == null || warrior.Soul == null) return false;
            int index = MemberIndex(warrior);
            return index >= 0 && _members[index].IsAway;
        }

        // A name can be shared by several bodies. Only the present designated
        // body can volunteer; a missing identity is not evidence of that role.
        internal static bool CanCoverRetreat(Warrior warrior)
        {
            if (warrior == null || string.IsNullOrEmpty(warrior.Id)) return false;
            int i = PresentMemberIndex(warrior);
            return i >= 0 && _members[i].WarriorId == warrior.Id
                && !string.IsNullOrEmpty(_members[i].Unavailable);
        }

        private static int PresentMemberIndex(Warrior warrior)
        {
            int index = MemberIndex(warrior);
            return index >= 0 && !_members[index].IsAway ? index : -1;
        }

        private static int MemberIndex(Warrior warrior)
        {
            int named = -1;
            bool ambiguous = false;
            for (int i = 0; i < _members.Count; i++)
            {
                var member = _members[i];
                if (!string.IsNullOrEmpty(member.WarriorId) && member.WarriorId == warrior.Id)
                    return i;
                if (member.Name != warrior.DisplayName) continue;
                if (named >= 0) ambiguous = true;
                named = i;
            }
            // На старых записях имени хватает, только если оно единственное.
            if (!ambiguous && named >= 0 && string.IsNullOrEmpty(_members[named].WarriorId))
                return named;
            return -1;
        }

        private static Member CaptureEquipment(Warrior warrior, Member member)
        {
            member.Equipment = warrior.CaptureEquipment();
            member.Gear = new List<Inventory.InventoryItem>(warrior.Carried);
            return member;
        }

        public static void ChooseCommander(string name)
        {
            for (int i = 0; i < _members.Count; i++)
            {
                var m = _members[i];
                m.IsCommander = m.Name == name;
                _members[i] = m;
            }

            Debug.Log($"[ОТРЯД] Командиром выбран {name}.");
        }

        /// <summary>Вписать поднятого в склепе воина сразу после связывания.</summary>
        internal static void Recruit(Warrior warrior)
        {
            foreach (var member in _members)
                if (member.WarriorId == warrior.Id) return;

            var recruit = Capture(warrior, NewMember(warrior));
            recruit.JoinedAfterRaid = true;
            _members.Add(recruit);
        }

        internal static bool OwedRaidPay(Warrior warrior)
        {
            // A legacy/direct start without a roster is not a committed solo escape.
            if (!HasSquad) return !PrologueEscapeRecorded;
            int index = PresentMemberIndex(warrior);
            return index >= 0 && !_members[index].JoinedAfterRaid;
        }

        /// <summary>
        /// Снять состояние с живых воинов сцены: кто дожил и с чем.
        /// Кого в списке нет — тот не дожил, и в следующей сцене
        /// его не будет.
        /// </summary>
        public static void Remember(IEnumerable<Warrior> warriors)
            => CaptureSceneRoster(warriors, preserveWhenEmpty: true);

        /// <summary>Обновить состав с живой сцены, даже если в ней никого не осталось.</summary>
        public static void RefreshFromScene(IEnumerable<Warrior> warriors)
            => CaptureSceneRoster(warriors, preserveWhenEmpty: false);

        private static void CaptureSceneRoster(IEnumerable<Warrior> warriors, bool preserveWhenEmpty)
        {
            var survivors = BuildSceneRoster(warriors, out int awayCount);
            // A routine unload may mean the scene never spawned. The staged
            // raid handoff does not use this conservative fallback.
            if (preserveWhenEmpty && survivors.Count == awayCount) return;

            _members.Clear();
            _members.AddRange(survivors);
            Debug.Log($"[ОТРЯД] Дальше идут {survivors.Count}.");
        }

        private static List<Member> BuildSceneRoster(IEnumerable<Warrior> warriors, out int awayCount)
        {
            var survivors = new List<Member>();

            // Ушедших в сцене нет и быть не может. Не перенести их руками —
            // значит потерять отряд, который обязан вернуться в эпилоге,
            // и вместе с ним весь смысл военного совета.
            foreach (var m in _members) if (m.IsAway) survivors.Add(m);
            awayCount = survivors.Count;

            foreach (var w in warriors)
            {
                if (w == null || w.IsDead || w.Soul == null) continue;

                // An automatic expedition reserves real warriors in the
                // roster before the crypt scene has despawned them. Never
                // re-import their lingering GameObjects as available units:
                // doing so would create two entries for one soul and permit
                // the same soldier to join overlapping missions.
                var previous = Previous(w);
                if (previous.IsAway) continue;

                // Начинаем с прежней записи, а не с пустой: пол, ремесло,
                // братство, слава, навык и запрет живут только здесь, и снять
                // их со сцены нельзя. До 24 сентября переносились лишь навык
                // и запрет — а пол, ремесло, братство и слава обнулялись при
                // каждой смене доли: уникальная женщина входила в склеп
                // мужчиной, братья переставали быть братьями.
                survivors.Add(Capture(w, previous));
            }

            return survivors;
        }

        private static Member Capture(Warrior w, Member member)
        {
            member = CaptureSoul(w, member);
            member.IsAway = false;
            member.Shell = w.Shell;
            member.Title = AOS.TitleManager.TitleOf(w);
            CaptureDeeds(w, ref member);
            // Record provenance before CaptureCondition's legacy clamping.
            float hp = w.HP, maxHp = w.MaxHP;
            member.ForestConditionKnown = hp > 0f && hp <= maxHp && !float.IsInfinity(maxHp);
            return CaptureEquipment(w, CaptureCondition(w, member));
        }

        // Save the live personality, not the previous scene's roster.
        private static Member CaptureSoul(Warrior w, Member member)
        {
            member.Name = w.DisplayName;
            member.WarriorId = w.Id;
            member.Sin = w.Soul.Sin;
            member.Moral = w.Soul.Moral;
            member.Intensity = w.Soul.Get(w.Soul.Sin);
            member.SoulSpectra = w.Soul.CopySpectra();
            member.SoulLevel = w.Soul.Level;
            member.SoulId = w.Soul.Id;
            member.SoulPersonId = w.Soul.PersonId;
            member.SoulKin = w.Soul.Kin;
            member.Seed = MemorySeed.Copy(w.Soul.Memory);
            member.SeedCaptured = true;
            member.Gender = w.Soul.Gender;
            member.Trade = w.Soul.Trade;
            return member;
        }

        /// <summary>Подвиги с тела — копией: тело в сцене живёт своей жизнью дальше.</summary>
        public static void CaptureDeeds(Warrior w, ref Member member)
        {
            var rep = w != null ? w.Reputation : null;
            if (rep == null) return;
            member.Deeds = CopyDeeds(rep.Deeds);
            member.Respect = rep.Respect;
            member.Fear = rep.Fear;
        }

        /// <summary>Подвиги — на тело (спавн, загрузка на месте). Нет записи — тело не трогаем.</summary>
        public static void ApplyDeeds(Warrior w, Member member)
        {
            var rep = w != null ? w.Reputation : null;
            if (rep == null || member.Deeds == null) return;
            rep.Deeds = CopyDeeds(member.Deeds);
            rep.Respect = member.Respect;
            rep.Fear = member.Fear;
        }

        public static List<AOS.DeedRecord> CopyDeeds(List<AOS.DeedRecord> deeds)
        {
            var list = new List<AOS.DeedRecord>();
            if (deeds == null) return list;
            foreach (var d in deeds)
                if (d != null) list.Add(new AOS.DeedRecord { Type = d.Type, Importance = d.Importance });
            return list;
        }

        private static Member CaptureCondition(Warrior warrior, Member member)
        {
            member.Loyalty = warrior.Loyalty;
            member.HealthFraction = ExpeditionHealthRules.Capture(warrior.HP, warrior.MaxHP);
            member.UnpaidMissions = warrior.UnpaidMissions;
            member.IsCommander = warrior.IsCommander;
            member.Pocket = warrior.PocketGold;
            return member;
        }

        /// <summary>
        /// Прежняя запись о воине. Нет её — он пришёл не из состава
        /// (поднятый в склепе): пол и ремесло берём у его души, остальное
        /// пусто.
        /// </summary>
        private static Member Previous(Warrior w)
        {
            int index = MemberIndex(w);
            return index >= 0 ? _members[index] : NewMember(w);
        }

        private static Member NewMember(Warrior w)
            => new Member
            {
                Gender = w.Gender,
                Trade = w.Soul.Trade,
                Unavailable = "",
            };

        public static bool HasUniqueName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;

            bool found = false;
            foreach (var member in _members)
            {
                if (member.Name != name) continue;
                if (found) return false;
                found = true;
            }
            return found;
        }

        /// <summary>Найти воина в составе по имени.</summary>
        public static bool TryGet(string name, out Member member)
        {
            foreach (var m in _members)
                if (m.Name == name) { member = m; return true; }

            member = default;
            return false;
        }

        /// <summary>Забыть всё — начать пролог заново.</summary>
        public static void Clear()
        {
            _members.Clear();
            RestorePrologueEscape(false);
        }
    }
}
