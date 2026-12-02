// Перевод: текст через Loc
using System;
using System.Collections.Generic;
using UnityEngine;
using Sinbinder.Core;
using Sinbinder.Inventory;

namespace Sinbinder.Gameplay
{
    /// <summary>
    /// Map-scoped snapshot of a corpse. The generated equipment remains a name
    /// until a receiver accepts it, so no InventoryItem/GUID is created by saving.
    /// </summary>
    [Serializable]
    public sealed class SavedHarvestableBody
    {
        public string Id;
        // Remains.Who uses the GameObject name as the carried body's player-facing identity.
        public string Name;
        public string MapKey;
        public Vector3 Position;
        public int Shell;
        public int GoldValue;
        public bool HasEquipment;
        public string EquipmentName;
        public bool Foe;
        public bool BodyCollected;
        public bool LootCollected;
    }

    public class HarvestableBody : MonoBehaviour
    {
        internal const float LootSearchRadius = 8f;

        private static readonly List<HarvestableBody> WorldBodies = new();
        private static string _activeMapKey;

        [SerializeField] private string _worldId;
        [SerializeField] private string _worldMapKey;
        [SerializeField] private bool _worldBody;
        [SerializeField] private ShellType _shell;
        [SerializeField] private int _goldValue;
        [SerializeField] private bool _hasEquipment;
        [SerializeField] private string _equipmentName;

        private bool _collected = false;
        private bool _lootCollected;
        private bool _gatheringLoot;

        public ShellType Shell => _shell;
        public int GoldValue => _goldValue;
        public bool HasEquipment => _hasEquipment;
        public string EquipmentName => _equipmentName;
        public bool IsCollected => _collected;
        internal bool HasLoot => !_lootCollected && !_gatheringLoot && (_goldValue > 0 || HasLootEquipment);
        internal bool IsWorldBody => _worldBody;
        internal string WorldId => _worldId;
        internal bool IsOnCurrentMap => !_worldBody || string.IsNullOrEmpty(_activeMapKey) ||
            string.Equals(_worldMapKey, _activeMapKey, StringComparison.Ordinal);

        // Body custody and resource custody are independent. Carrying a corpse
        // must not erase its untransferred gold or equipment.
        internal bool CanCarryRemains => IsOnCurrentMap && !_collected && !_gatheringLoot;

        private bool HasLootEquipment => _hasEquipment && !string.IsNullOrWhiteSpace(_equipmentName);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetWorldRegistry()
        {
            WorldBodies.Clear();
            _activeMapKey = null;
        }

        internal static void SetActiveMapKey(string mapKey)
            => _activeMapKey = mapKey ?? "";

        internal static List<HarvestableBody> WorldBodiesSnapshot()
        {
            WorldBodies.RemoveAll(body => body == null);
            return new List<HarvestableBody>(WorldBodies);
        }

        internal static void RegisterExistingWorldBodies(IEnumerable<HarvestableBody> bodies)
        {
            if (bodies == null) return;
            foreach (var body in bodies)
                if (body != null && body._worldBody && !WorldBodies.Contains(body))
                    WorldBodies.Add(body);
        }

        internal void MarkWorldBody(string mapKey)
        {
            if (string.IsNullOrWhiteSpace(mapKey)) return;
            _worldBody = true;
            _worldMapKey = mapKey;
            if (string.IsNullOrEmpty(_worldId)) _worldId = Guid.NewGuid().ToString("N");
            if (!WorldBodies.Contains(this)) WorldBodies.Add(this);
            UnityEngine.Object.DontDestroyOnLoad(gameObject);
        }

        private void OnEnable()
        {
            if (_worldBody && !WorldBodies.Contains(this)) WorldBodies.Add(this);
        }

        private void OnDestroy() => WorldBodies.Remove(this);

        public static List<SavedHarvestableBody> SnapshotWorldBodies()
        {
            var saved = new List<SavedHarvestableBody>();
            foreach (var body in WorldBodiesSnapshot())
            {
                if (body == null || !body._worldBody || string.IsNullOrEmpty(body._worldId)) continue;
                saved.Add(new SavedHarvestableBody
                {
                    Id = body._worldId,
                    Name = body.gameObject.name,
                    MapKey = body._worldMapKey,
                    Position = body.transform.position,
                    Shell = (int)body._shell,
                    GoldValue = body._goldValue,
                    HasEquipment = body._hasEquipment,
                    EquipmentName = body._equipmentName,
                    Foe = body.Foe,
                    BodyCollected = body._collected,
                    LootCollected = body._lootCollected
                });
            }
            return saved;
        }

        internal static bool AreValidWorldSnapshots(List<SavedHarvestableBody> saved)
        {
            if (saved == null) return true; // legacy saves did not store map bodies
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var record in saved)
            {
                if (record == null || string.IsNullOrWhiteSpace(record.Id) ||
                    string.IsNullOrWhiteSpace(record.MapKey) || record.GoldValue < 0 ||
                    !Enum.IsDefined(typeof(ShellType), record.Shell) ||
                    (record.HasEquipment && string.IsNullOrWhiteSpace(record.EquipmentName)) ||
                    !ids.Add(record.Id))
                    return false;
            }
            return true;
        }

        public static bool RestoreWorldBodies(List<SavedHarvestableBody> saved)
        {
            if (!AreValidWorldSnapshots(saved)) return false;

            var existing = new Dictionary<string, HarvestableBody>(StringComparer.Ordinal);
            foreach (var body in WorldBodiesSnapshot())
                if (body != null && body._worldBody && !string.IsNullOrEmpty(body._worldId))
                    existing[body._worldId] = body;

            var restored = new List<HarvestableBody>();
            if (saved != null)
            {
                foreach (var record in saved)
                {
                    if (!existing.TryGetValue(record.Id, out var body) || body == null)
                    {
                        var go = new GameObject("Body_" + record.Id);
                        body = go.AddComponent<HarvestableBody>();
                    }
                    body.ApplyWorldSnapshot(record);
                    UnityEngine.Object.DontDestroyOnLoad(body.gameObject);
                    restored.Add(body);
                }
            }

            foreach (var body in existing.Values)
                if (body != null && !restored.Contains(body))
                {
                    body.RetireWorldBody();
                    UnityEngine.Object.Destroy(body.gameObject);
                }

            WorldBodies.Clear();
            WorldBodies.AddRange(restored);
            return true;
        }

        private void RetireWorldBody()
        {
            _collected = true;
            _lootCollected = true;
            _worldBody = false;
        }

        private void ApplyWorldSnapshot(SavedHarvestableBody record)
        {
            _worldBody = true;
            _worldId = record.Id;
            gameObject.name = string.IsNullOrEmpty(record.Name) ? "Body_" + record.Id : record.Name;
            _worldMapKey = record.MapKey;
            _shell = (ShellType)record.Shell;
            _goldValue = record.GoldValue;
            _hasEquipment = record.HasEquipment;
            _equipmentName = record.EquipmentName;
            Foe = record.Foe;
            _collected = record.BodyCollected;
            _lootCollected = record.LootCollected;
            _gatheringLoot = false;
            transform.position = record.Position;
        }

        internal void RemoveFromWorldRegistryForTests() => WorldBodies.Remove(this);

        /// <summary>
        /// Враг ли лежит. Добычу отряд берёт с врагов (<see cref="LootChain"/>);
        /// обирать павших товарищей — другой поступок, и он пока не написан.
        /// </summary>
        public bool Foe { get; set; }

        /// <summary>
        /// Собрать труп по покойнику.
        ///
        /// Единственная правда о том, чего он стоит, лежит в
        /// <see cref="BodyWorth"/>: вызывающим её не пересчитывать
        /// и не подменять. Раньше золото приходило сюда числом
        /// с места вызова, и это число было случайным.
        /// </summary>
        public void Initialize(ShellType shell, SoulData soul)
        {
            _shell = shell;
            _goldValue = BodyWorth.Gold(shell, soul);
            _hasEquipment = BodyWorth.HasEquipment(shell, soul);
            _equipmentName = BodyWorth.Equipment(shell, soul);
        }

        /// <summary>
        /// Реквизит без покойника: сундук на полигоне, подложенный узел.
        /// Для трупа этот путь не годится — у трупа есть душа.
        /// </summary>
        public void Initialize(ShellType shell, int gold, bool equipment, string equipName)
        {
            _shell = shell;
            _goldValue = gold;
            _hasEquipment = equipment;
            _equipmentName = equipName;
        }

        public int CollectGold()
        {
            if (_lootCollected || _gatheringLoot) return 0;
            int gold = _goldValue;
            _goldValue = 0;
            Debug.Log($"[LOOT] +{gold} золота");
            return gold;
        }

        public string CollectEquipment()
        {
            if (_lootCollected || _gatheringLoot || !_hasEquipment) return null;
            _hasEquipment = false;
            Debug.Log($"[LOOT] +{_equipmentName}");
            return _equipmentName;
        }

        internal bool CanLoot(Warrior collector) => IsOnCurrentMap && HasLoot && collector != null &&
            collector.Soul != null && !collector.IsDead &&
            (collector.Team != Team.Player || (Foe && (HasLootEquipment || PlayerInventory.Instance != null)));

        /// <summary>Переносит имущество. Само тело остаётся доступно для других действий.</summary>
        internal (int gold, string equipment) GatherLoot(Warrior collector)
            => GatherSelectedLoot(collector, true, true, out _, out _, out _);

        // Both live AOS and post-battle distribution use the same custody boundary.
        // The latter selects only its assigned resource, preserving sin-specific choices.
        internal (int gold, string equipment) GatherSelectedLoot(Warrior collector,
            bool takeGold, bool takeEquipment, out bool equipped, out string refusal, out int keptGold)
        {
            equipped = false;
            refusal = "";
            keptGold = 0;
            if (!CanLoot(collector)) return (0, null);

            // Inventory callbacks can observe the corpse during a transfer.
            _gatheringLoot = true;
            try
            {
                bool sharesWithPlayer = collector.Team == Team.Player;
                var store = sharesWithPlayer ? PlayerInventory.Instance : null;
                int gold = takeGold ? TransferGold(collector, sharesWithPlayer, store, out keptGold) : 0;
                if (!takeEquipment || !HasLootEquipment) return (gold, null);

                var trophy = LootChain.Trophy(_equipmentName);
                equipped = SquadGear.Pick(collector, trophy, store, out refusal);
                if (!equipped && (store == null || !store.AddItem(trophy))) return (gold, null);

                _hasEquipment = false;
                return (gold, _equipmentName);
            }
            finally
            {
                _gatheringLoot = false;
            }
        }

        private int TransferGold(Warrior collector, bool sharesWithPlayer, PlayerInventory store, out int keptGold)
        {
            keptGold = 0;
            int gold = _goldValue;
            if (gold <= 0 || (sharesWithPlayer && store == null)) return 0;

            int kept = sharesWithPlayer ? SquadGear.Kept(collector, gold) : gold;
            if (kept < 0 || kept > gold) return 0;

            int toPurse = gold - kept;
            if ((long)collector.PocketGold + kept > int.MaxValue ||
                (toPurse > 0 && (long)store.Gold + toPurse > int.MaxValue)) return 0;

            _goldValue = 0;
            collector.Pocket(kept);
            if (toPurse > 0) store.AddGold(toPurse);
            keptGold = kept;
            return gold;
        }

        /// <summary>
        /// Terminal collection closes both body and resource actions.
        /// Used by devouring and altar processing; body-only carrying uses MarkBodyCarried.
        /// </summary>
        public void MarkCollected()
        {
            _collected = true;
            _lootCollected = true;
        }

        /// <summary>
        /// Carry only the body. Remaining contents stay claimable by Greed/Pride/AOS
        /// until their existing transfer path accepts them.
        /// </summary>
        internal void MarkBodyCarried()
        {
            _collected = true;
        }
    }
}
