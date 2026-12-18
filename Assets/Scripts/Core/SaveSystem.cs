// Перевод: текст через Loc
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using Sinbinder.Crypt;
using Sinbinder.Gameplay;

namespace Sinbinder.Core
{
    /// <summary>
    /// Снять состояние игры и вернуть его обратно.
    ///
    /// Состояние живёт в пяти местах и ни одно из них себя не хранит:
    /// отряд (<see cref="SquadRoster"/>), полка душ
    /// (<see cref="SoulManager"/>), казна
    /// (<see cref="Inventory.PlayerInventory"/>), улучшения склепа
    /// (<see cref="CryptUpgrades"/>) и открытая сцена. Собирать это
    /// по кускам из пяти вызывающих значило бы завести пятую и шестую
    /// правду о том, что такое «игра» — поэтому сборка одна и она здесь.
    ///
    /// Позиции, приказы и текущий ход боя остаются в сцене. Возврат к
    /// началу доли регулирует
    /// <see cref="Commitment"/>.
    /// </summary>
    public static class SaveSystem
    {
        /// <summary>
        /// Гнёзда свободной игры. Их немного и они постоянные: список,
        /// который растёт без края, — это архив, а не сохранение.
        /// </summary>
        public static readonly string[] Slots = { Loc.N("первое"), Loc.N("второе"), Loc.N("третье"), Loc.N("быстрое") };

        /// <summary>Быстрое гнездо: в него пишет F5.</summary>
        public static readonly string Quick = Loc.N("быстрое");   // имя файла; показ — Loc.T

        /// <summary>
        /// Единственное гнездо ответственной игры.
        ///
        /// Отдельное от гнёзд свободной намеренно: иначе одна партия
        /// затирала бы записи другой, а вернуться к свободной игре
        /// после ответственной — законно.
        /// </summary>
        public static readonly string Bound = Loc.N("с обязательством");   // имя файла; показ — Loc.T

        private static string Folder =>
            Path.Combine(DataFolder.Root, "saves");   // редактор — на D у Claude, сборка — на ПК (DataFolder)

        /// <summary>Путь к гнезду по имени.</summary>
        public static string PathOf(string slot)
        {
            // Имя гнезда приходит из нашего же списка, но путь собирается
            // из строки — и однажды кто-нибудь передаст сюда чужую.
            string safe = string.IsNullOrEmpty(slot) ? Quick : slot;
            foreach (char bad in Path.GetInvalidFileNameChars())
                safe = safe.Replace(bad, '_');

            return Path.Combine(Folder, safe + ".sinbin");
        }

        /// <summary>
        /// Куда пишет F5 сейчас. В ответственной игре — в её единственное
        /// гнездо: там «быстрое сохранение» и «сохранение» одно и то же.
        /// </summary>
        public static string QuickPath =>
            PathOf(Commitment.On ? Bound : Quick);

        /// <summary>Гнёзда, доступные сейчас. В ответственной игре — одно.</summary>
        public static string[] Available()
        {
            return Commitment.On ? new[] { Bound } : Slots;
        }

        // ──────────────────────────────────
        // Снимок
        // ──────────────────────────────────

        // Keep the test scene key in sync with PrologueForestRoute. A direct
        // inspection has no transit ticket, but still cannot own a slot.
        private const string TestForestScene = "Prologue_ForestTransition";

        private static bool IsTestForestScene(string scene) =>
            string.Equals(scene, TestForestScene, System.StringComparison.OrdinalIgnoreCase);

        public static SaveGame Snapshot() => Arriving || SquadRoster.PrologueForestInTransit
            || IsTestForestScene(SceneManager.GetActiveScene().name) || IsTestForestScene(StagedScene)
            ? null : Snapshot(SceneManager.GetActiveScene(), captureLiveEquipment: true);

        private static SaveGame Snapshot(Scene scene, bool captureLiveEquipment)
        {
            Gameplay.PersonalExpedition.BeforeSaveOrLoad();
            Gameplay.CardTable.BeforeSaveOrLoad(); // no open wager escrow in a save
            var destination = string.IsNullOrEmpty(StagedScene) ? scene.name : StagedScene;
            var save = new SaveGame
            {
                Scene = destination,
                Gold = Inventory.PlayerInventory.Instance != null
                     ? Inventory.PlayerInventory.Instance.Gold : 0,
                Installed = CryptUpgrades.InstalledAll(destination),
                Brought = CryptUpgrades.BroughtAll(destination),
                UpgradeSockets = CryptUpgrades.SocketLayout(destination),
                Commitment = Commitment.On,
                RatBanner = Gameplay.RatBanner.CaptureCustody(),
                CryptSandboxOpened = CryptMap.IsOpenIn(scene),
            };

            if (destination == CryptMap.SceneName && !save.CryptSandboxOpened)
                save.RaidPay = UI.SalaryPanelUI.CaptureRaidPay();

            save.FallenBags = Gameplay.FallenBag.Snapshot();
            save.CardPayouts = Gameplay.CampCardPayouts.Snapshot();
            save.PersonalExpeditions = Gameplay.PersonalExpedition.SnapshotProgress();
            save.Survivors = Gameplay.Survivors.Snapshot();
            save.Sorties = Gameplay.Sorties.Count;
            save.ExpeditionReplays = Gameplay.ExpeditionReplayArchive.Snapshot();
            save.AutoExpeditions = MissionBoard.SnapshotJourneys();
            save.ExpeditionPayouts = MissionBoard.SnapshotPayouts();
            save.AutoExpeditionReport = MissionBoard.SnapshotReport();
            save.ExpeditionMemories = Gameplay.ExpeditionMemoryLedger.Snapshot();
            save.KnownRescues = KnownRescueRelations.Snapshot();

            if (Inventory.PlayerInventory.Instance != null)
                save.Bag = new List<Inventory.InventoryItem>(Inventory.PlayerInventory.Instance.GetAllItems());
            save.ChestLooted = TrophyChest.Looted;
            save.Chest = TrophyChest.Remaining();
            save.Lessons = Lesson.Saved();

            IEnumerable<SquadRoster.Member> squad = SquadRoster.Members;
            if (captureLiveEquipment)
                squad = SquadRoster.SaveSnapshot(LivingSquadIn(scene), save.CryptSandboxOpened,
                    captureRaidPay: save.RaidPay != null);
            foreach (var m in squad)
            {
                save.Squad.Add(new SavedMember
                {
                    Name = m.Name,
                    WarriorId = m.WarriorId,
                    JoinedAfterRaid = m.JoinedAfterRaid,
                    Sin = (int)m.Sin,
                    Moral = (int)m.Moral,
                    Gender = (int)m.Gender,
                    Intensity = m.Intensity,
                    HasSoulSpectra = m.SoulSpectra != null,
                    SoulSpectra = m.SoulSpectra != null ? (float[])m.SoulSpectra.Clone() : null,
                    SoulLevel = m.SoulLevel,
                    SoulId = m.SoulId,
                    SoulPersonId = m.SoulPersonId,
                    SoulKin = m.SoulKin,
                    Loyalty = m.Loyalty,
                    HealthFraction = m.HealthFraction,
                    UnpaidMissions = m.UnpaidMissions,
                    Leadership = m.Leadership,
                    IsCommander = m.IsCommander,
                    IsCandidate = m.IsCandidate,
                    Unavailable = m.Unavailable,
                    Gear = m.Gear != null ? new List<Inventory.InventoryItem>(m.Gear)
                                          : new List<Inventory.InventoryItem>(),
                    HasEquipmentLayout = m.Equipment != null,
                    Equipment = m.Equipment != null ? new List<Inventory.EquippedItem>(m.Equipment) : null,
                    Pocket = m.Pocket,
                    IsAway = m.IsAway,
                    Trade = (int)m.Trade,
                    Brother = m.Brother,
                    Legend = m.Legend,
                    Shell = (int)m.Shell,
                    Title = m.Title,
                    HasSeed = m.Seed != null,
                    Seed = MemorySeed.Copy(m.Seed),
                    SeedCaptured = m.SeedCaptured,
                    Deeds = SquadRoster.CopyDeeds(m.Deeds),
                    Respect = m.Respect,
                    Fear = m.Fear,
                });
            }

            // Память AOS — тех, кто живёт дольше сцены: отряд и выжившие стражи.
            var owners = new HashSet<string>();
            foreach (var m in save.Squad) if (!string.IsNullOrEmpty(m.WarriorId)) owners.Add(m.WarriorId);
            foreach (var s in save.Survivors) if (!string.IsNullOrEmpty(s.Id)) owners.Add(s.Id);
            save.AosMemories = Sinbinder.AOS.MemoryProcessor.Snapshot(owners);
            save.AosEmotions = Sinbinder.AOS.EmotionSystem.Snapshot(owners);
            save.HasAosEmotions = true;

            // sceneLoaded records a checkpoint before the new body exists. Early F5
            // can also see that body before its second Update applies the saved wound.
            // Preserve the accepted fraction without consuming or applying it here.
            if (HeroHealthOnArrival > 0f)
                save.HeroHealth = Gameplay.ExpeditionHealthRules.RestoreFraction(HeroHealthOnArrival);
            else
            {
                var hero = Gameplay.SinbinderPlayer.Exists ? Gameplay.SinbinderPlayer.Instance : null;
                if (hero != null && !hero.IsDead)
                    save.HeroHealth = Gameplay.ExpeditionHealthRules.Capture(hero.HP, hero.MaxHP);
            }

            var souls = SoulManager.Instance;
            if (souls != null)
            {
                foreach (var kept in souls.Harvested)
                {
                    if (kept.Soul == null) continue;

                    save.Shelf.Add(Record(kept.Soul, kept.Quality));
                }
            }

            save.SoulCustody = SoulCustody.Capture(scene);
            save.PrologueEscapeRecorded = destination == CryptMap.SceneName && SquadRoster.PrologueEscapeRecorded;
            save.Label = Label(save);
            return save;
        }

        // ──────────────────────────────────
        // Возврат
        // ──────────────────────────────────

        // ──────────────────────────────────
        // Вернуться туда, где записался
        // ──────────────────────────────────

        /// <summary>
        /// Пришли ли мы в эту сцену загрузкой, а не ходом истории.
        ///
        /// Живёт ровно одну смену сцены: <c>sceneLoaded</c> звучит после
        /// <c>Awake</c> новой сцены и до её <c>Start</c>, так что директор
        /// в своём <c>Awake</c> флаг видит, а следующая сцена — уже нет.
        /// Иначе флаг пережил бы загрузку, и настоящая новая игра после
        /// конца демо не сбросила бы отряд.
        /// </summary>
        public static bool Arriving { get; private set; }

        /// <summary>
        /// Какая доля идёт, если она не совпадает со сценой. Набег —
        /// событие лагеря (<see cref="RaidEvent"/>): сцена — лагерь, а доля —
        /// набег, и запись, сделанная посреди него, обязана вернуть в набег,
        /// а не к совету. Сбрасывается сменой сцены.
        /// </summary>
        public static string StagedScene { get; set; }

        /// <summary>
        /// Где игрок сейчас — в долях, а не в сценах: посреди разгрома это
        /// «набег», хотя открыт лагерь. По этому месту пишется запись и по
        /// нему же решается, грузить ли сцену при загрузке.
        /// </summary>
        public static string Here =>
            string.IsNullOrEmpty(StagedScene)
                ? UnityEngine.SceneManagement.SceneManager.GetActiveScene().name
                : StagedScene;

        /// <summary>
        /// Доля, которую надо развернуть в сцене, открытой загрузкой. Живёт
        /// от <see cref="ReturnTo"/> до <c>sceneLoaded</c>.
        /// </summary>
        private static string _unfold;
        private static (SaveGame Save, HashSet<string> EmotionOwners)? _saveOnArrival;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Listen()
        {
            Arriving = false;
            StagedScene = null;
            _unfold = null;
            _saveOnArrival = null;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= Arrived;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += Arrived;
        }

        private static void Arrived(UnityEngine.SceneManagement.Scene scene,
                                    UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            // Only the requested Single host can consume a pending save (the raid is hosted by the camp).
            if (_saveOnArrival.HasValue &&
                (mode != LoadSceneMode.Single ||
                 !string.Equals(scene.name, RaidEvent.HostOf(_saveOnArrival.Value.Save.Scene),
                                System.StringComparison.OrdinalIgnoreCase))) return;
            var forestArrival = SquadRoster.OnForestSceneLoaded(
                scene.name, scene.handle, mode == LoadSceneMode.Single, Arriving);
            if (forestArrival == SquadRoster.ForestArrival.IgnoreAdditive) return;

            // Both real arrivals are processed before any spawner Start. Only
            // the authenticated intermediate leg leaves the snapshot detached.
            if (forestArrival != SquadRoster.ForestArrival.KeepPending)
            {
                float escapedHeroHealth = SquadRoster.CompletePrologueEscapeArrival(
                    !Arriving && scene.name == CryptMap.SceneName,
                    mode == LoadSceneMode.Single ? scene.handle : (int?)null);
                // Snapshot below can run before the arriving body exists.
                // Use the same deferred body restore as a loaded save.
                if (escapedHeroHealth > 0f) HeroHealthOnArrival = escapedHeroHealth;
            }
            Arriving = false;
            StagedScene = null;
            Gameplay.FallenBag.OnMapLoaded(scene.name);

            // Уходящая сцена может доиграть кадр после LoadScene. Здесь
            // новая полка и устройство уже существуют, а старые ушли.
            var arrival = _saveOnArrival;
            _saveOnArrival = null;
            if (arrival.HasValue)
            {
                var restored = arrival.Value.Save;
                // Awake has reset the new map; restore before the arrival dialogue,
                // salary prompt and prologue director start in the loaded scene.
                if (scene.name == CryptMap.SceneName)
                {
                    if (restored.OpensCryptSandbox) CryptMap.Open();
                    else UI.SalaryPanelUI.RestoreRaidPayOnArrival(restored.RaidPay);
                }
                // The outgoing scene could still report a death after the request was accepted.
                // Apply to the admitted host, before its first checkpoint and spawner Start.
                Gameplay.RatBanner.RestoreCustody(restored.RatBanner, dressNow: false);
                RestoreSouls(restored, scene);
                // Discard late callbacks from the outgoing scene before checkpointing.
                RestoreMemories(restored, null, null, resetAll: true);
                Sinbinder.AOS.EmotionSystem.ForgetAll();
                RestoreEmotions(restored, arrival.Value.EmotionOwners);
            }

            // Начало доли — её отметка: сюда вернёт «С начала доли».
            // Сцена — пришедшая, а не «открытая»: в sceneLoaded Unity могла
            // ещё не сделать её открытой.
            if (!SquadRoster.PrologueForestInTransit) MarkCheckpoint(scene.name, scene, captureLiveEquipment: false);

            // Запись посреди разгрома: лагерь открыт — разгром разворачивается
            // в нём сейчас же, до Start сцены. Шар, совет и открытие лагеря
            // в своих Start видят, что идёт разгром, и молчат.
            string part = _unfold;
            _unfold = null;
            if (part == RaidEvent.SceneName) RaidEvent.Resume(scene);
        }

        // ──────────────────────────────────
        // Начало доли
        // ──────────────────────────────────

        /// <summary>
        /// Состояние в начале нынешней доли — в памяти, не в файле. Смерть
        /// Греховода или гибель отряда возвращают сюда кнопкой «С начала
        /// доли» (решение автора, 24 сентября): для демо на фестивале полный
        /// перезапуск пролога — это закрытое окно (docs/35-CRITIQUE.md п. 12).
        /// В игре с обязательством отметки не предлагают: переиграть смерть
        /// нельзя, в этом уговор.
        /// </summary>
        public static SaveGame Checkpoint { get; private set; }

        /// <summary>
        /// Отметить начало доли. Зовут приход в сцену и начало разгрома
        /// (<see cref="RaidEvent"/>). <paramref name="part"/> — доля; пусто —
        /// нынешняя (<see cref="Here"/>).
        /// </summary>
        public static void MarkCheckpoint(string part = null) =>
            MarkCheckpoint(part, SceneManager.GetActiveScene(), captureLiveEquipment: true);

        private static void MarkCheckpoint(string part, Scene scene, bool captureLiveEquipment)
        {
            if (Arriving || SquadRoster.PrologueForestInTransit || IsTestForestScene(scene.name)
                || IsTestForestScene(part) || IsTestForestScene(StagedScene)) return;
            var save = Snapshot(scene, captureLiveEquipment);
            if (string.IsNullOrEmpty(StagedScene) && !string.IsNullOrEmpty(part) && save.Scene != part)
            {
                save.Scene = part;
                save.Label = Label(save);
            }
            Checkpoint = save;
        }

        /// <summary>Можно ли сейчас вернуться к началу доли.</summary>
        public static bool CanRestartPart =>
            Checkpoint != null && !Commitment.On && !SquadRoster.PrologueForestLoadPending;

        /// <summary>
        /// Вернуться к началу доли: отметка — и сцена заново, даже если это
        /// та же доля (иначе мёртвые остались бы мёртвыми, а охотники — на поле).
        /// </summary>
        public static bool RestartPart()
        {
            if (!CanRestartPart) return false;
            return ReturnTo(Checkpoint, reload: true, unhaltOnSuccess: true);
        }

        /// <summary>
        /// Восстановить запись <b>и вернуться туда, где записался</b>.
        ///
        /// До 24 сентября загрузка возвращала состояние, но не место:
        /// <see cref="Restore"/> ставил отряд, золото и полку, а сцену
        /// из записи не читал никто. Самый вероятный путь игрока был
        /// худшим: запустил сборку, нажал «Продолжить» — и получил
        /// состояние склепа, стоя в лагере.
        ///
        /// <b>Порядок — принять запрос, восстановить состояние, активировать сцену.</b>
        /// Спавнеры читают восстановленный состав до своего Awake. Принятие
        /// запроса ещё не означает, что сцена уже прибыла.
        ///
        /// <b>Ловушка, ради которой заведён <see cref="Arriving"/>.</b>
        /// Директор лагеря в своём <c>Awake</c> забывает отряд — это
        /// сброс новой игры. Загрузи лагерь без флага, и он молча
        /// выбросит только что восстановленную запись.
        ///
        /// В той же доле состояние возвращается на месте. В песочнице
        /// склеп пересобирается, если состав на сцене расходится с записью.
        /// </summary>
        public static bool ReturnTo(SaveGame save, bool reload = false)
            => ReturnTo(save, reload, unhaltOnSuccess: false);

        private static bool ReturnTo(SaveGame save, bool reload, bool unhaltOnSuccess)
        {
            // Validate the destination before changing any live squad, soul or
            // inventory state. A save from a missing scene must fail atomically.
            // The raid part is hosted by the camp scene, not a standalone scene.
            if (save == null || Arriving || IsTestForestScene(save.Scene)) return false;
            // Do not replace world state while an accepted forest/crypt
            // scene request can still deliver its own sceneLoaded callback.
            if (SquadRoster.PrologueForestLoadPending) return false;
            bool sandboxChanged = save.Scene == CryptMap.SceneName && save.OpensCryptSandbox != CryptMap.Opened;
            // Rebuild the crypt if this snapshot changes who is still owed.
            // Both the wage modal and its live warrior references belong to a scene.
            bool raidPayChanged = save.Scene == CryptMap.SceneName && save.Scene == Here && !save.OpensCryptSandbox &&
                save.RaidPay != null && !UI.SalaryPanelUI.RaidPayMatches(save.RaidPay);
            bool changeScene = !string.IsNullOrEmpty(save.Scene)
                && (reload || save.Scene != Here || sandboxChanged || raidPayChanged || CryptSquadChanged(save) ||
                    WorkshopRecruitsChanged(save) || !CapturedBodiesMatch(save, LivingSquadIn(SceneManager.GetActiveScene())));
            string scene = changeScene ? RaidEvent.HostOf(save.Scene) : null;
            if (changeScene && !Application.CanStreamedLevelBeLoaded(scene))
            {
                Debug.LogWarning($"[ЗАПИСЬ] Сцены «{scene}» нет в сборке: загрузка отменена.");
                return false;
            }

            if (!changeScene)
            {
                if (!Restore(save)) return false;
                if (unhaltOnSuccess) GamePauseController.Instance?.Unhalt();
                return true;
            }

            if (!ValidateRestore(save, keepScene: false)) return false;
            var previousEmotionOwners = EmotionOwners();

            AsyncOperation operation;
            try
            {
                // Unlike the void overload, this tells us when no request was accepted.
                operation = SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
            }
            catch (System.Exception error) when (error is System.ArgumentException ||
                                                  error is System.InvalidOperationException || error is UnityException)
            {
                Debug.LogWarning($"[SAVE] Scene request rejected: {scene}. {error.Message}");
                return false;
            }

            if (operation == null)
            {
                Debug.LogWarning($"[SAVE] Scene request was not accepted: {scene}.");
                return false;
            }

            // No yield between acceptance, state application and activation. Awake
            // must see the restored state and Arriving, not a fresh game. An exception
            // during application must not release a partially restored scene.
            operation.allowSceneActivation = false;
            Arriving = true;
            _saveOnArrival = (save, previousEmotionOwners);
            _unfold = scene != save.Scene ? save.Scene : null;
            RestoreValidated(save, keepScene: false);
            if (unhaltOnSuccess) GamePauseController.Instance?.Unhalt();
            else GamePauseController.Instance?.Resume();
            operation.allowSceneActivation = true;
            return true;
        }

        private static bool CryptSquadChanged(SaveGame save) =>
            (save.OpensCryptSandbox || (save.Scene == CryptMap.SceneName && save.PrologueEscapeRecorded)) &&
            !CryptSquadMatches(save, LivingSquadIn(SceneManager.GetActiveScene()));

        internal static bool CryptSquadMatches(SaveGame save, IEnumerable<Warrior> livingWarriors)
        {
            if (save.Squad == null) return false;
            var presentIds = new HashSet<string>();
            foreach (var warrior in livingWarriors)
                if (warrior.gameObject.activeInHierarchy &&
                    (string.IsNullOrEmpty(warrior.Id) || !presentIds.Add(warrior.Id)))
                    return false;

            // Если в записи ещё нет идентификаторов, склеп надо собрать заново.
            var savedIds = new HashSet<string>();
            foreach (var member in save.Squad)
            {
                if (member == null) return false;
                if (!string.IsNullOrEmpty(member.WarriorId) && !savedIds.Add(member.WarriorId))
                    return false;
                if (!member.IsAway && !presentIds.Remove(member.WarriorId))
                    return false;
            }
            return presentIds.Count == 0;
        }

        // A known modern snapshot cannot be applied to a namesake or
        // another binding generation. Reconstruct through ReturnTo if needed.
        private static bool CapturedBodiesMatch(SaveGame save, IEnumerable<Warrior> living)
        {
            if (save?.Squad == null) return false;
            var bodies = living.ToLookup(w => w.Id);
            var seen = new HashSet<string>();
            foreach (var member in save.Squad)
            {
                if (member == null) return false;
                if (!member.HasSoulSpectra || member.IsAway || string.IsNullOrEmpty(member.SoulId)) continue;
                if (string.IsNullOrEmpty(member.WarriorId) || !seen.Add(member.WarriorId)) return false;
                var matches = bodies[member.WarriorId];
                if (matches.Count() != 1) return false;
                var body = matches.First();
                if (!body.gameObject.activeInHierarchy || body.Shell != (ShellType)member.Shell ||
                    !body.Soul.MatchesBoundIdentity(member.SoulId, member.SoulPersonId)) return false;
            }
            return true;
        }

        private static bool WorkshopRecruitsChanged(SaveGame save)
        {
            var device = CryptWorkshop.Device;
            if (device == null || device.gameObject.scene != SceneManager.GetActiveScene() || save.Squad == null)
                return false;

            // Запись до связывания возвращает душу в гнездо или суму.
            // Пересобираем склеп, чтобы в нём не осталось поднятого из этой души бойца.
            var current = new HashSet<string>(SquadRoster.Members
                .Where(member => member.JoinedAfterRaid).Select(member => member.WarriorId));
            return !current.SetEquals(save.Squad.Where(member => member != null && member.JoinedAfterRaid)
                .Select(member => member.WarriorId));
        }

        /// <summary>
        /// Вернуть состояние. Возвращает <c>false</c>, если снимок
        /// не от этой игры: молча прочитать половину хуже, чем не
        /// прочитать ничего, — половина выглядит целой.
        /// </summary>
        public static bool Restore(SaveGame save)
        {
            if (!ValidateRestore(save, keepScene: true)) return false;
            RestoreValidated(save, keepScene: true);
            return true;
        }

        private static bool ValidateRestore(SaveGame save, bool keepScene)
        {
            if (save == null) return false;

            // Validate before touching the live game. A damaged or hand-edited
            // save must not leave half a squad, shelf, or wager restored.
            if (save.Squad == null || save.Shelf == null ||
                (uint)save.RatBanner > (uint)SavedRatBanner.Planted ||
                (save.RaidPay != null && (save.Scene != CryptMap.SceneName || !save.RaidPay.IsValid)) ||
                save.Squad.Exists(m => m == null || (m.HasEquipmentLayout && InvalidEquipment(m.Equipment)) ||
                     (m.HasSoulSpectra && !SoulData.IsValidRosterSpectra(m.SoulSpectra))) ||
                save.Shelf.Exists(s => !IsValidSoul(s)) ||
                !SoulCustody.IsValid(save.SoulCustody, save.Shelf))
            {
                Debug.LogWarning("[СОХРАНЕНИЕ] Повреждены данные отряда, снаряжения или душ.");
                return false;
            }

            if (save.Version != SaveGame.Current)
            {
                Debug.LogWarning($"[СОХРАНЕНИЕ] Файл другого уклада "
                               + $"({save.Version}, ждали {SaveGame.Current}). Не читаю.");
                return false;
            }

            if (keepScene && !CapturedBodiesMatch(save, LivingSquadIn(SceneManager.GetActiveScene())))
            {
                Debug.LogWarning("[SAVE] Captured personality needs scene reconstruction; in-place load cancelled.");
                return false;
            }

            return true;
        }

        private static void RestoreValidated(SaveGame save, bool keepScene)
        {
            Gameplay.CardTable.BeforeSaveOrLoad();
            var previousEmotionOwners = keepScene ? EmotionOwners() : null;
            if (!keepScene)
            {
                Sinbinder.AOS.EmotionSystem.ForgetAll();
                Sinbinder.AOS.MemoryProcessor.ResetBodyIdentities();
            }
            var emotionOwnerIds = keepScene ? new Dictionary<string, string>() : null;

            // В той же доле тела остаются на месте, включая ещё не
            // вернувшихся с вылазки. Снаряжение сверяем по владельцам.
            var scene = SceneManager.GetActiveScene();
            bool restoreCryptCondition = keepScene && save.OpensCryptSandbox && CryptMap.IsOpenIn(scene);
            var liveWarriors = keepScene ? LivingSquadIn(scene).ToArray() : System.Array.Empty<Warrior>();
            bool restoreStoryCryptWounds = keepScene && !save.OpensCryptSandbox && !CryptMap.IsOpenIn(scene)
                && save.Scene == CryptMap.SceneName && scene.name == CryptMap.SceneName
                && save.PrologueEscapeRecorded && CryptSquadMatches(save, liveWarriors);
            var liveNames = liveWarriors.ToLookup(w => w.DisplayName);
            var savedNames = save.Squad.ToLookup(m => m.Name);

            // Старый снимок мог записать меч в актуальный мешок и в прежний
            // состав. Запись мешка делалась с живого состояния.
            var itemIds = new HashSet<string>();
            var bag = save.Bag?.Where(item => item != null && item.Type != Inventory.ItemType.Gold &&
                                             ClaimItem(item, itemIds)).ToList();
            if (save.FallenBags != null)
                foreach (var bodyBag in save.FallenBags)
                {
                    if (bodyBag?.Memento != null) ClaimItem(bodyBag.Memento, itemIds);
                    if (bodyBag?.Items == null) continue;
                    foreach (var item in bodyBag.Items)
                        if (item != null) ClaimItem(item, itemIds);
                }
            var mappedBodies = new Dictionary<Warrior, SquadRoster.Member>();
            var members = new List<SquadRoster.Member>();
            foreach (var m in save.Squad)
            {
                var living = !string.IsNullOrEmpty(m.WarriorId)
                    ? liveWarriors.FirstOrDefault(w => w.Id == m.WarriorId &&
                        (!(restoreCryptCondition || restoreStoryCryptWounds) ||
                            w.gameObject.activeInHierarchy == !m.IsAway)) : null;
                var namesakes = liveNames[m.Name];
                if (living == null && !restoreStoryCryptWounds && !m.HasSoulSpectra &&
                    (!restoreCryptCondition || string.IsNullOrEmpty(m.WarriorId)) &&
                    namesakes.Count() == 1 && savedNames[m.Name].Count() == 1)
                    living = namesakes.First();
                if (living != null && mappedBodies.ContainsKey(living)) living = null;

                var equipment = m.HasEquipmentLayout
                    ? m.Equipment.Where(entry => ClaimItem(entry.Item, itemIds)).ToList() : null;
                var gear = equipment != null
                    ? equipment.Select(entry => entry.Item).ToList()
                    : m.Gear?.Where(item => CanWear(item) && ClaimItem(item, itemIds)).ToList();
                var member = new SquadRoster.Member
                {
                    Name = m.Name,
                    WarriorId = living != null ? living.Id : m.WarriorId,
                    JoinedAfterRaid = m.JoinedAfterRaid,
                    Sin = (SinType)m.Sin,
                    Moral = (MoralType)m.Moral,
                    Gender = (Gender)m.Gender,
                    Intensity = m.Intensity,
                    SoulSpectra = m.HasSoulSpectra ? (float[])m.SoulSpectra.Clone() : null,
                    SoulLevel = m.SoulLevel,
                    SoulId = m.SoulId,
                    SoulPersonId = m.SoulPersonId,
                    SoulKin = m.SoulKin,
                    Loyalty = m.Loyalty,
                    HealthFraction = m.HealthFraction,
                    UnpaidMissions = m.UnpaidMissions,
                    Leadership = m.Leadership,
                    IsCommander = m.IsCommander,
                    IsCandidate = m.IsCandidate,
                    Unavailable = m.Unavailable,
                    Gear = gear,
                    Equipment = equipment,
                    Pocket = m.Pocket,
                    IsAway = m.IsAway,
                    Trade = (Trade)m.Trade,
                    Brother = m.Brother,
                    Legend = m.Legend,
                    Shell = (ShellType)m.Shell,
                    Title = m.Title ?? "",
                    Seed = m.HasSeed ? MemorySeed.Copy(m.Seed) : null,
                    SeedCaptured = m.SeedCaptured,
                    // Старая запись подвигов не несла: null — тело остаётся со своими.
                    Deeds = m.Deeds != null && m.Deeds.Count > 0 ? SquadRoster.CopyDeeds(m.Deeds) : null,
                    Respect = m.Respect,
                    Fear = m.Fear,
                };
                members.Add(member);
                if (living != null) mappedBodies.Add(living, member);
            }

            SquadRoster.Set(members);
            if (keepScene)
            {
                RestoreWarriorsInScene(liveWarriors, mappedBodies, itemIds, restoreCryptCondition,
                    restoreRaidPay: save.RaidPay != null && scene.name == CryptMap.SceneName,
                    restoreStoryCryptWounds: restoreStoryCryptWounds);
                for (int i = 0; i < save.Squad.Count; i++)
                {
                    string savedId = save.Squad[i].WarriorId;
                    if (!string.IsNullOrEmpty(savedId))
                        emotionOwnerIds.TryAdd(savedId, SquadRoster.Members[i].WarriorId);
                }
            }
            Gameplay.FallenBag.Restore(save.FallenBags, RaidEvent.HostOf(save.Scene));
            Gameplay.CampCardPayouts.Restore(save.CardPayouts);
            Gameplay.PersonalExpedition.RestoreProgress(save.PersonalExpeditions);
            Gameplay.Survivors.Restore(save.Survivors);
            Gameplay.Sorties.Restore(save.Sorties);
            Gameplay.ExpeditionReplayArchive.Restore(save.ExpeditionReplays);
            Gameplay.ExpeditionMemoryLedger.Restore(save.ExpeditionMemories);
            KnownRescueRelations.Restore(save.KnownRescues);
            RestoreMemories(save, previousEmotionOwners, emotionOwnerIds, resetAll: !keepScene);
            if (keepScene) RestoreEmotions(save, previousEmotionOwners, emotionOwnerIds);
            // Смена сцены: прежний Греховод ещё здесь — здоровье ждёт нового (SinbinderPlayer.Update).
            HeroHealthOnArrival = save.HeroHealth;
            if (keepScene) ApplyHeroHealth();
            MissionBoard.RestoreJourneys(save.AutoExpeditions);
            MissionBoard.RestorePayouts(save.ExpeditionPayouts);
            MissionBoard.RestoreReport(save.AutoExpeditionReport);
            CryptUpgrades.Restore(save.Installed, save.Brought, save.UpgradeSockets, save.Scene);
            Commitment.Set(save.Commitment);
            SquadRoster.RestorePrologueEscape(save.Scene == CryptMap.SceneName && save.PrologueEscapeRecorded);

            Inventory.PlayerInventory.Instance?.SetGold(save.Gold);
            Inventory.PlayerInventory.Instance?.ReplaceItems(bag);
            TrophyChest.Restore(save.ChestLooted, save.Chest);
            Lesson.Restore(save.Lessons);

            if (keepScene)
            {
                Gameplay.RatBanner.RestoreCustody(save.RatBanner, dressNow: true);
                RestoreSouls(save, scene);
            }
        }

        private static HashSet<string> EmotionOwners()
        {
            var owners = new HashSet<string>();
            foreach (var m in SquadRoster.Members)
                if (!string.IsNullOrEmpty(m.WarriorId)) owners.Add(m.WarriorId);
            foreach (var survivor in Survivors.All)
                if (survivor != null && !string.IsNullOrEmpty(survivor.Id)) owners.Add(survivor.Id);
            return owners;
        }

        private static void RestoreMemories(SaveGame save, HashSet<string> previousOwners,
            IReadOnlyDictionary<string, string> ownerIds, bool resetAll)
        {
            var owners = EmotionOwners();
            var replace = new HashSet<string>(owners);
            if (previousOwners != null) replace.UnionWith(previousOwners);
            var records = new List<Sinbinder.AOS.SavedMemory>();
            if (save.AosMemories != null)
                foreach (var saved in save.AosMemories)
                {
                    if (saved == null || !saved.IsValidForTransfer()) continue;
                    string owner = saved.Owner;
                    if (ownerIds != null && ownerIds.TryGetValue(owner, out var liveId)) owner = liveId;
                    if (string.IsNullOrEmpty(owner) || !owners.Contains(owner)) continue;
                    // Copy the event; never modify the save object or remap
                    // an unidentified target based on a name.
                    records.Add(saved.CopyAtAge(0f, owner));
                }
            Sinbinder.AOS.MemoryProcessor.Restore(records, owners, replace, resetAll);
        }

        private static void RestoreEmotions(SaveGame save, HashSet<string> previousOwners = null,
            IReadOnlyDictionary<string, string> ownerIds = null)
        {
            var owners = EmotionOwners();
            var replace = previousOwners ?? new HashSet<string>();
            replace.UnionWith(owners);

            var emotions = new List<Sinbinder.AOS.SavedEmotion>();
            foreach (var saved in StoredEmotions(save))
            {
                var emotion = saved;
                if (string.IsNullOrEmpty(emotion.Owner)) continue;
                if (ownerIds != null && ownerIds.TryGetValue(emotion.Owner, out var liveId))
                    emotion.Owner = liveId;
                if (owners.Contains(emotion.Owner)) emotions.Add(emotion);
            }
            Sinbinder.AOS.EmotionSystem.Restore(emotions, replace);
        }

        private static IEnumerable<Sinbinder.AOS.SavedEmotion> StoredEmotions(SaveGame save)
        {
            if (save.HasAosEmotions || save.AosEmotions?.Count > 0)
            {
                if (save.AosEmotions != null)
                    foreach (var emotion in save.AosEmotions) yield return emotion;
                yield break;
            }

            foreach (var member in save.Squad)
                if (member.Emotions != null)
                    foreach (var saved in member.Emotions)
                    {
                        var emotion = saved;
                        emotion.Owner = member.WarriorId;
                        yield return emotion;
                    }
        }

        /// <summary>
        /// Здоровье Греховода из записи: 0 — старая запись или уже отдано. Загрузка на месте
        /// кладёт его сразу; загрузка со сменой сцены — когда Греховод появится (SinbinderPlayer.Start).
        /// </summary>
        public static float HeroHealthOnArrival;

        public static void ApplyHeroHealth()
        {
            if (SquadRoster.PrologueForestInTransit || HeroHealthOnArrival <= 0f ||
                !Gameplay.SinbinderPlayer.Exists) return;
            var hero = Gameplay.SinbinderPlayer.Instance;
            if (hero == null || hero.IsDead) return;
            hero.SetHealthFraction(Gameplay.ExpeditionHealthRules.RestoreFraction(HeroHealthOnArrival));
            HeroHealthOnArrival = 0f;
        }

        private static IEnumerable<Warrior> LivingSquadIn(Scene scene) =>
            Object.FindObjectsByType<Warrior>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(w => w != null && w.gameObject.scene == scene && w.Soul != null && !w.IsDead
                    && w.Team == Team.Player && !(w is SinbinderPlayer));

        private static bool InvalidEquipment(List<Inventory.EquippedItem> equipment) =>
            equipment == null || equipment.Any(entry => !entry.IsValid)
                || equipment.Select(entry => entry.Slot).Distinct().Count() != equipment.Count;

        private static bool CanWear(Inventory.InventoryItem item) =>
            item != null && item.Slot > Inventory.GearSlot.None && item.Slot <= Inventory.GearSlot.Belt;

        private static bool ClaimItem(Inventory.InventoryItem item, HashSet<string> itemIds) =>
            string.IsNullOrEmpty(item.Id) || itemIds.Add(item.Id);

        private static void RestoreWarriorsInScene(IEnumerable<Warrior> liveWarriors,
            Dictionary<Warrior, SquadRoster.Member> mappedBodies, HashSet<string> itemIds,
            bool restoreCryptCondition, bool restoreRaidPay, bool restoreStoryCryptWounds)
        {
            foreach (var warrior in liveWarriors)
            {
                if (mappedBodies.TryGetValue(warrior, out var member))
                {
                    if (member.SoulSpectra != null && !string.IsNullOrEmpty(member.SoulId) &&
                        warrior.Soul.MatchesBoundIdentity(member.SoulId, member.SoulPersonId))
                    {
                        var captured = SoulData.FromRoster(member.Name, member.Sin, member.Moral,
                            member.Intensity, member.SoulLevel, member.SoulSpectra, member.Seed,
                            member.Gender, member.SoulId, member.SoulKin, member.SoulPersonId);
                        captured.SetTrade(member.Trade);
                        warrior.Soul.RestoreBoundPersonality(captured, member.SeedCaptured || member.Seed != null);
                    }
                    warrior.RestoreEquipment(member.Equipment, member.Gear);
                    SquadRoster.ApplyDeeds(warrior, member);
                    if (restoreCryptCondition && !member.IsAway)
                        warrior.RestoreExpeditionCondition(member);
                    else if (restoreRaidPay && !member.IsAway)
                    {
                        warrior.ChangeLoyalty(member.Loyalty - warrior.Loyalty);
                        warrior.UnpaidMissions = member.UnpaidMissions;
                    }
                    // Restore only HP here; wages keep their existing path.
                    // A legacy/unrecorded fraction must not heal a live body.
                    if (restoreStoryCryptWounds && !member.IsAway && warrior.gameObject.activeInHierarchy
                        && member.HealthFraction > 0f && !float.IsInfinity(member.HealthFraction))
                        warrior.SetHealthFraction(ExpeditionHealthRules.RestoreFraction(member.HealthFraction));
                    continue;
                }

                // Воин, поднятый после записи, остаётся на сцене при загрузке
                // на месте. Предметы из записи возвращаются к своим владельцам.
                var equipment = warrior.CaptureEquipment();
                if (equipment.RemoveAll(entry => itemIds.Contains(entry.Item.Id)) > 0)
                    warrior.RestoreEquipment(equipment);
            }
        }

        private static void RestoreSouls(SaveGame save, Scene scene)
        {
            var souls = SoulManager.Instance;
            if (souls != null)
            {
                souls.ClearShelf();

                foreach (var s in save.Shelf)
                {
                    souls.PutBack(new SoulManager.Kept(Soul(s), (SoulQuality)s.Quality));
                }
            }

            SoulCustody.Restore(save.SoulCustody, scene);
        }

        // ──────────────────────────────────
        // Душа на полке: туда и обратно
        // ──────────────────────────────────

        /// <summary>
        /// Душа в запись. Вынесено отдельно вместе с починкой 18 сентября,
        /// чтобы самопроверка звала **тот же код**, что и игра: проверка,
        /// переписывающая перекладку своими руками, не проверяет ничего.
        ///
        /// Пол, ремесло и заслуженное имя терялись здесь целиком, а отряд
        /// (<see cref="SavedMember"/>) пол сохранял всегда — это
        /// расхождение и выдало недосмотр.
        /// </summary>
        public static SavedSoul Record(SoulData soul, SoulQuality quality)
        {
            if (soul == null) return null;

            return new SavedSoul
            {
                Id = soul.Id,
                PersonId = soul.PersonId,
                Kin = soul.Kin,
                Name = soul.Name,
                Moral = (int)soul.Moral,
                Level = soul.Level,
                Spectra = soul.CopySpectra(),
                Quality = (int)quality,
                Gender = (int)soul.Gender,
                Trade = (int)soul.Trade,
                Title = soul.EarnedTitle,
                HasMemorySeed = soul.Memory != null,
                Memory = CopyMemorySeed(soul.Memory),
                PastMemories = soul.PastMemoriesAt(Time.time),
            };
        }

        /// <summary>
        /// Запись обратно в душу. У старых записей новых полей нет,
        /// и читаются они нулями: мужчина, ремесла нет, имени нет —
        /// ровно то, что старая запись и означала.
        /// </summary>
        public static SoulData Soul(SavedSoul s)
        {
            if (s == null) return null;

            var memory = s.HasMemorySeed ? CopyMemorySeed(s.Memory) : null;
            var soul = new SoulData(s.Name, (MoralType)s.Moral, s.Level,
                                    s.Spectra, memory, (Gender)s.Gender, s.Id, s.PersonId);
            soul.SetTrade((Trade)s.Trade);
            soul.SetKin(s.Kin);
            soul.Remember(s.Title);
            if (SoulDecay.KeepsMemory((SoulQuality)s.Quality))
                soul.SetPastMemories(s.PastMemories, Time.time);
            return soul;
        }

        internal static bool IsValidSoul(SavedSoul soul) => soul != null &&
            System.Enum.IsDefined(typeof(SoulQuality), soul.Quality) &&
            System.Enum.IsDefined(typeof(MoralType), soul.Moral) &&
            System.Enum.IsDefined(typeof(Gender), soul.Gender) &&
            System.Enum.IsDefined(typeof(Trade), soul.Trade) &&
            !(soul.HasMemorySeed && soul.Memory == null) &&
            (soul.PastMemories == null || soul.PastMemories.All(m => m != null && m.IsValidForTransfer())) &&
            (soul.Spectra == null || soul.Spectra.All(value => !float.IsNaN(value) && !float.IsInfinity(value)));

        private static MemorySeed CopyMemorySeed(MemorySeed memory) =>
            memory != null ? JsonUtility.FromJson<MemorySeed>(JsonUtility.ToJson(memory)) : null;

        // ──────────────────────────────────
        // Файл
        // ──────────────────────────────────

        /// <summary>
        /// Чем назвать запись. Словами и по тому, что в ней лежит:
        /// «Склеп · девять воинов · трое в долгу».
        /// </summary>
        private static string Label(SaveGame save)
        {
            string where = Where(save.Scene);

            // Счёт словами берём у Leadership: он уже говорит об этом же
            // отряде теми же словами, и второй словарь чисел разошёлся
            // бы с ним на первой правке — там об этом прямо написано.
            string who = Leadership.Collective(save.Squad.Count);

            int owed = 0;
            foreach (var m in save.Squad) if (m.UnpaidMissions > 0) owed++;

            string debt = owed == 0
                ? Loc.T("долгов нет")
                : Loc.F("{0} в долгу", Leadership.Collective(owed));

            return $"{where} · {who} · {debt}";
        }

        /// <summary>
        /// Где игрок записался — <b>словами, а не именем файла</b>.
        ///
        /// Здесь стояло имя сцены как есть, и в списке сохранений игрок
        /// читал «Prologue_Camp · девятеро · долгов нет». Замысел был
        /// другой и записан прямо в <c>SaveGame.cs</c> над полем метки:
        /// «Склеп · девять воинов · трое в долгу». Игра, где игрок
        /// не видит чисел, показывала ему snake_case из проводника.
        ///
        /// Сцена, которой здесь нет, названа вслух один раз: молчаливое
        /// «Где-то» на новой сцене выглядело бы как забытая запись,
        /// а не как забытая строчка в этом списке.
        /// </summary>
        private static string Where(string scene)
        {
            if (string.IsNullOrEmpty(scene)) return Loc.T("Где-то");

            switch (scene)
            {
                case "Prologue_Camp":  return Loc.T("Лагерь");
                case "Prologue_Raid":  return Loc.T("Набег");
                case "Crypt_Entrance": return Loc.T("Склеп");
                case "Crypt_Test":     return Loc.T("Полигон");
            }

            if (!_toldAboutPlace)
            {
                _toldAboutPlace = true;
                Debug.LogWarning($"[ЗАПИСЬ] Сцена «{scene}» без человеческого "
                               + "имени — в списке сохранений она будет "
                               + "«Где-то». Добавьте её в SaveSystem.Where.");
            }

            return Loc.T("Где-то");
        }

        private static bool _toldAboutPlace;

        public static bool Write(SaveGame save, string path)
        {
            if (save == null || Arriving || SquadRoster.PrologueForestInTransit
                || IsTestForestScene(SceneManager.GetActiveScene().name) || IsTestForestScene(save.Scene)) return false;

            try
            {
                // Stage the complete JSON beside the slot. Never truncate a valid
                // save before the replacement is ready.
                string fullPath = Path.GetFullPath(path);
                string directory = Path.GetDirectoryName(fullPath);
                Directory.CreateDirectory(directory);
                string temp = fullPath + "." + System.Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    byte[] bytes = System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(save, true));
                    using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        stream.Write(bytes, 0, bytes.Length);
                        stream.Flush(true);
                    }

                    if (File.Exists(fullPath))
                    {
                        // On an unsupported filesystem, fail rather than deleting
                        // or overwriting the only known-good save.
                        File.Replace(temp, fullPath, null);
                    }
                    else
                    {
                        File.Move(temp, fullPath);
                    }
                    return true;
                }
                finally
                {
                    // A cleanup failure must not turn a successful replacement into
                    // a reported failure or conceal the original write error.
                    try { if (File.Exists(temp)) File.Delete(temp); }
                    catch (IOException) { }
                    catch (System.UnauthorizedAccessException) { }
                }
            }
            catch (IOException e)
            {
                // Отсутствие права записи — событие, а не ноль: молча
                // «сохранить» и не сохранить хуже любой ошибки.
                Debug.LogWarning($"[СОХРАНЕНИЕ] Не записалось: {e.Message}");
                return false;
            }
            catch (System.UnauthorizedAccessException e)
            {
                Debug.LogWarning($"[СОХРАНЕНИЕ] Нет доступа к слоту: {e.Message}");
                return false;
            }
            catch (System.PlatformNotSupportedException e)
            {
                Debug.LogWarning($"[СОХРАНЕНИЕ] Замена слота не поддерживается: {e.Message}");
                return false;
            }
        }

        public static SaveGame Read(string path)
        {
            if (!File.Exists(path)) return null;

            try
            {
                return JsonUtility.FromJson<SaveGame>(File.ReadAllText(path));
            }
            catch (IOException e)
            {
                Debug.LogWarning($"[СОХРАНЕНИЕ] Не прочиталось: {e.Message}");
                return null;
            }
            catch (System.ArgumentException e)
            {
                // Unity JsonUtility throws for malformed JSON, not IOException.
                Debug.LogWarning($"[СОХРАНЕНИЕ] Повреждённый формат: {e.Message}");
                return null;
            }
            catch (System.UnauthorizedAccessException e)
            {
                Debug.LogWarning($"[СОХРАНЕНИЕ] Нет доступа к записи: {e.Message}");
                return null;
            }
        }

        public static bool Exists(string path) => File.Exists(path);

        /// <summary>
        /// Стереть запись ответственной игры. Зовёт конец игры: Греховод пал,
        /// и в игре с обязательством переиграть это нельзя — ни быстрой
        /// загрузкой, ни «Продолжить» при следующем запуске (запись к тому
        /// мигу была сделана до смерти). В свободной игре записи не трогаем:
        /// грузиться когда угодно — её уговор.
        /// </summary>
        public static void EraseBound()
        {
            string path = PathOf(Bound);
            if (!File.Exists(path)) return;

            try
            {
                File.Delete(path);
                Debug.Log("[СОХРАНЕНИЕ] Греховод пал: запись игры с обязательством стёрта.");
            }
            catch (IOException e)
            {
                Debug.LogWarning($"[СОХРАНЕНИЕ] Запись с обязательством не стёрлась: {e.Message}");
            }
        }

        /// <summary>
        /// Записать самой, без нажатия. Зовётся в названные моменты —
        /// пока такой момент один: отряд вернулся с вылазки.
        ///
        /// В свободной игре тоже пишет: точка, к которой игрок вернётся,
        /// если закроет игру, нужна в обоих режимах. Разница между
        /// режимами не в том, кто пишет, а в том, можно ли грузить.
        /// </summary>
        public static bool AutoSave()
        {
            bool ok = Write(Snapshot(), QuickPath);

            if (ok) Debug.Log("[СОХРАНЕНИЕ] Записано само.");
            return ok;
        }
    }
}
