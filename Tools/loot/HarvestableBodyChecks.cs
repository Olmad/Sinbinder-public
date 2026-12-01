using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Sinbinder.Core;
using Sinbinder.Gameplay;
using Sinbinder.Inventory;

internal static class HarvestableBodyChecks
{
    internal static void Run(Action<bool, string> check)
    {
        PlayerLoot(check);
        ReceiverFailure(check);
        OtherTeams(check);
        InvalidOrUnavailable(check);
        ReentrantInventoryChange(check);
        PostBattleShare(check);
        PostBattleReplacement(check);
        PostBattleRemains(check);
        ResetInventory();
    }

    private static void PlayerLoot(Action<bool, string> check)
    {
        var store = OpenInventory();
        store.SetGold(20);
        var warrior = new Warrior { Team = Team.Player, Soul = new SoulData { Sin = SinType.Greed, Greed = 65f } };
        warrior.Pocket(6);
        var body = Body(13, "Sword", foe: true);
        check(body.CanLoot(warrior) && body.HasLoot, "AOS player warrior can target a resource-bearing enemy corpse");

        var loot = body.GatherLoot(warrior);
        check(loot.gold == 13 && warrior.PocketGold == 10 && store.Gold == 29 && body.GoldValue == 0,
            "accepted player gold is conserved across corpse, split pocket and wallet");
        check(loot.equipment == "Sword" && warrior.Worn(GearSlot.Weapon)?.Name == "Sword" && !body.HasEquipment && store.Count == 0,
            "accepted trophy is equipped once and does not create an inventory copy");
        check(!body.HasLoot && !body.CanLoot(warrior) && body.CanClaimRemains,
            "depleted resource body stops attracting AOS while remaining available to Remains");

        loot = body.GatherLoot(warrior);
        check(loot.gold == 0 && loot.equipment == null && body.CollectGold() == 0 && body.CollectEquipment() == null &&
              warrior.PocketGold == 10 && store.Gold == 29 && store.Count == 0,
            "a second resource action cannot duplicate money or equipment");

        var ally = Body(7, "Allied shield", foe: false);
        loot = ally.GatherLoot(warrior);
        check(!ally.CanLoot(warrior) && loot.gold == 0 && loot.equipment == null && ally.HasLoot,
            "player squad cannot consume the resources of a friendly corpse");
    }

    private static void ReceiverFailure(Action<bool, string> check)
    {
        var full = OpenInventory();
        FillPack(full);

        var warrior = ArmedPride(Team.Player, pride: 80f, greed: 40f);
        var body = Body(10, "Helmet", foe: true);
        var loot = body.GatherLoot(warrior);
        check(loot.gold == 10 && warrior.PocketGold == 2 && full.Gold == 8 &&
              loot.equipment == null && body.HasEquipment && body.HasLoot && !body.IsCollected && full.Count == full.MaxSlots,
            "full pack retains refused equipment after successful gold transfer");

        full.RemoveItem(full.GetAllItems()[0].Id);
        loot = body.GatherLoot(warrior);
        check(loot.gold == 0 && loot.equipment == "Helmet" && !body.HasEquipment &&
              full.GetAllItems().Any(item => item.Name == "Helmet") && full.Count == full.MaxSlots,
            "a newly free pack slot receives only the remaining trophy");

        ResetInventory();
        var noStore = new Warrior { Team = Team.Player, Soul = new SoulData { Sin = SinType.Greed, Greed = 60f } };
        body = Body(10, "Knife", foe: true);
        loot = body.GatherLoot(noStore);
        check(loot.gold == 0 && body.GoldValue == 10 && noStore.PocketGold == 0 &&
              loot.equipment == "Knife" && noStore.Worn(GearSlot.Weapon)?.Name == "Knife" && !body.HasEquipment,
            "missing wallet leaves the full split on the corpse but allows a free equipment slot");
        check(body.HasLoot && !body.CanLoot(noStore),
            "player avoids repeatedly targeting gold the missing wallet cannot receive");

        noStore.Give(Weapon("Spare knife", 0.5f));
        body = Body(5, "Shield", foe: true);
        loot = body.GatherLoot(noStore);
        check(loot.gold == 0 && loot.equipment == null && body.GoldValue == 5 && body.HasEquipment,
            "missing wallet and unavailable equipment slot preserve both recoverable resources");
    }

    private static void OtherTeams(Action<bool, string> check)
    {
        var store = OpenInventory();
        store.SetGold(15);
        var neutral = ArmedPride(Team.Neutral, pride: 80f);
        var body = Body(8, "Relic", foe: false);
        var loot = body.GatherLoot(neutral);
        check(loot.gold == 8 && neutral.PocketGold == 8 && store.Gold == 15 && body.GoldValue == 0,
            "neutral keeps its gold in its own pocket without funding the protagonist");
        check(loot.equipment == null && body.HasEquipment && store.Count == 0,
            "neutral has no gear fallback to the protagonist pack");

        var enemy = new Warrior { Team = Team.Enemy };
        body = Body(6, "Dagger", foe: false);
        loot = body.GatherLoot(enemy);
        check(loot.gold == 6 && enemy.PocketGold == 6 && loot.equipment == "Dagger" &&
              enemy.Worn(GearSlot.Weapon)?.Name == "Dagger" && store.Gold == 15 && store.Count == 0 && body.CanClaimRemains,
            "enemy can accept both resources on its own while preserving remains");
    }

    private static void InvalidOrUnavailable(Action<bool, string> check)
    {
        var store = OpenInventory();
        var warrior = new Warrior { Team = Team.Player, Soul = new SoulData { Sin = SinType.Greed, Greed = 60f } };
        var body = Body(10, null, foe: true);
        store.SetGold(int.MaxValue - 1);
        var loot = body.GatherLoot(warrior);
        check(loot.gold == 0 && warrior.PocketGold == 0 && store.Gold == int.MaxValue - 1 && body.GoldValue == 10,
            "full numeric wallet preserves the entire gold split");

        store.SetGold(0);
        warrior.Pocket(int.MaxValue - 1);
        loot = body.GatherLoot(warrior);
        check(loot.gold == 0 && warrior.PocketGold == int.MaxValue - 1 && store.Gold == 0 && body.GoldValue == 10,
            "full numeric pocket preserves the entire gold split");

        var neutral = new Warrior { Team = Team.Neutral };
        neutral.Pocket(int.MaxValue);
        loot = body.GatherLoot(neutral);
        check(loot.gold == 0 && neutral.PocketGold == int.MaxValue && body.GoldValue == 10 && store.Gold == 0,
            "NPC pocket cannot overflow or transfer its balance to the protagonist");

        var strongGreed = new Warrior { Team = Team.Player, Soul = new SoulData { Sin = SinType.Greed, Greed = 100f } };
        loot = body.GatherLoot(strongGreed);
        check(loot.gold == 10 && strongGreed.PocketGold == 5 && body.GoldValue == 0 && store.Gold == 5,
            "strongest greed keeps half the accepted gold");

        var blocked = Body(10, "Hauberk", foe: true);
        bool claimed = blocked.TryClaimRemains();
        loot = blocked.GatherLoot(warrior);
        check(claimed && !blocked.HasLoot && !blocked.CanLoot(warrior) && loot.gold == 0 && loot.equipment == null,
            "a corpse already taken for remains cannot yield resources afterward");

        var corrupt = new HarvestableBody { Foe = true };
        corrupt.Initialize(ShellType.Living, -1, true, "");
        loot = corrupt.GatherLoot(warrior);
        check(!corrupt.HasLoot && !corrupt.CanLoot(warrior) && loot.gold == 0 && loot.equipment == null && store.Count == 0,
            "negative coins and nameless equipment never enter a pocket or pack");

        body = Body(4, "Trophy", foe: true);
        var dead = new Warrior { Team = Team.Player, IsDead = true };
        var uninitialized = new Warrior { Team = Team.Player, Soul = null };
        check(!body.CanLoot(null) && !body.CanLoot(dead) && !body.CanLoot(uninitialized) &&
              body.GatherLoot(dead).gold == 0 && body.GatherLoot(uninitialized).equipment == null && body.GoldValue == 4,
            "missing, dead and uninitialized collectors do not consume resources");
    }

    private static void ReentrantInventoryChange(Action<bool, string> check)
    {
        var store = OpenInventory();
        var warrior = ArmedPride(Team.Player, pride: 80f, greed: 60f);
        var body = Body(11, "Sword", foe: true);
        int calls = 0;
        bool reentryBlocked = true;
        store.OnInventoryChanged = () =>
        {
            calls++;
            var nested = body.GatherLoot(warrior);
            reentryBlocked &= nested.gold == 0 && nested.equipment == null &&
                              body.CollectGold() == 0 && body.CollectEquipment() == null &&
                              !body.CanClaimRemains && !body.TryClaimRemains();
        };

        var loot = body.GatherLoot(warrior);
        check(calls == 2 && reentryBlocked && loot.gold == 11 && loot.equipment == "Sword" &&
              store.Gold == 8 && warrior.PocketGold == 3 && store.Count == 1 && !body.HasLoot && body.CanClaimRemains,
            "inventory callbacks cannot loot or claim the same corpse during a transfer");
    }

    private static void PostBattleShare(Action<bool, string> check)
    {
        ResetInventory();
        var greed = new Warrior { Team = Team.Player, Soul = new SoulData { Sin = SinType.Greed, Greed = 60f } };
        var pride = ArmedPride(Team.Player, pride: 80f);
        var glutton = new Warrior { Team = Team.Player, Soul = new SoulData { Sin = SinType.Gluttony } };
        var main = pride.Worn(GearSlot.Weapon);
        var offhand = pride.Worn(GearSlot.Offhand);
        var body = Body(10, "Sword", foe: true);
        var bodies = new List<HarvestableBody> { body };
        var squad = new List<Damageable> {
            new Damageable { Warrior = glutton }, new Damageable { Warrior = greed }, new Damageable { Warrior = pride }
        };
        LootChain.Enabled = true;
        try
        {
            LootChain.Share(squad, bodies);
            check(body.GoldValue == 10 && body.HasEquipment && body.CanClaimRemains &&
                  greed.PocketGold == 0 && pride.Worn(GearSlot.Weapon) == main && pride.Worn(GearSlot.Offhand) == offhand,
                "missing wallet and rejected trophy survive complete post-battle distribution including remains choice");

            var store = OpenInventory();
            FillPack(store);
            LootChain.Share(squad, bodies);
            check(body.GoldValue == 0 && greed.PocketGold == 3 && store.Gold == 7 &&
                  body.HasEquipment && !body.IsCollected && store.Count == store.MaxSlots,
                "full bag consumes only accepted gold; refused trophy remains recoverable");

            LootChain.Share(squad, bodies);
            check(greed.PocketGold == 3 && store.Gold == 7 && body.HasEquipment,
                "repeat while full neither duplicates gold nor consumes rejected equipment");
            store.RemoveItem(store.GetAllItems()[0].Id);
            LootChain.Share(squad, bodies);
            check(!body.HasEquipment && store.GetAllItems().Count(i => i.Name == "Sword") == 1 &&
                  store.Gold == 7 && greed.PocketGold == 3 &&
                  pride.Worn(GearSlot.Weapon) == main && pride.Worn(GearSlot.Offhand) == offhand,
                "a proud warrior who refuses to swap keeps both weapons and the remaining trophy goes to the pack");
            LootChain.Share(squad, bodies);
            check(store.GetAllItems().Count(i => i.Name == "Sword") == 1 && store.Gold == 7,
                "repeat after full delivery does not duplicate trophy");

            var selective = Body(10, "Dagger", foe: true);
            var greedOnly = new List<Warrior> { greed };
            var result = LootCarrySystem.DistributeLoot(greedOnly,
                new List<HarvestableBody> { selective });
            check(result.Gold == 10 && result.GoldBy.Count == 1 && selective.HasEquipment && result.Equipment.Count == 0,
                "greed does not consume equipment through shared transfer path");
            var unarmed = new Warrior { Team = Team.Player, Soul = new SoulData { Sin = SinType.Pride } };
            var prideOnly = new List<Warrior> { unarmed };
            var equipBody = Body(10, "Knife", foe: true);
            result = LootCarrySystem.DistributeLoot(prideOnly,
                new List<HarvestableBody> { equipBody });
            check(result.Equipment.Count == 1 && unarmed.Worn(GearSlot.Weapon)?.Name == "Knife" &&
                  equipBody.GoldValue == 10 && !equipBody.HasEquipment,
                "pride equips only the trophy without consuming gold");
        }
        finally { LootChain.Enabled = false; ResetInventory(); }
    }

    private static void PostBattleReplacement(Action<bool, string> check)
    {
        var store = OpenInventory();
        FillPack(store);
        var proud = ArmedPride(Team.Player, pride: 60f);
        var main = proud.Worn(GearSlot.Weapon);
        var offhand = proud.Worn(GearSlot.Offhand);
        var body = Body(0, "Battle trophy", foe: true);
        var bodies = new List<HarvestableBody> { body };
        var squad = new List<Damageable> { new() { Warrior = proud } };
        var log = new Sinbinder.UI.BattleLogUI();
        Sinbinder.UI.BattleLogUI.Active = log;
        LootChain.Enabled = true;
        try
        {
            LootChain.Share(squad, bodies);
            check(body.HasEquipment && proud.Worn(GearSlot.Weapon) == main && proud.Worn(GearSlot.Offhand) == offhand &&
                  store.Count == store.MaxSlots && !store.GetAllItems().Contains(offhand) && log.Lines.Count == 0,
                "a full pack blocks a willing weapon swap without changing ownership or reporting a pickup");

            store.RemoveItem(store.GetAllItems()[0].Id);
            LootChain.Share(squad, bodies);
            check(!body.HasEquipment && proud.Worn(GearSlot.Weapon) == main &&
                  proud.Worn(GearSlot.Offhand)?.Name == "Battle trophy" &&
                  store.GetAllItems().Count(item => item.Id == offhand.Id) == 1 &&
                  store.Count == store.MaxSlots && log.Lines.Count == 1 && log.Lines[0].Contains(offhand.Name.ToLowerInvariant()),
                "one free slot receives the displaced weapon and the trophy goes into the weaker hand");

            LootChain.Share(squad, bodies);
            check(proud.Carried.Count(item => item.Name == "Battle trophy") == 1 &&
                  store.GetAllItems().Count(item => item.Id == offhand.Id) == 1 && log.Lines.Count == 1,
                "repeating the handover neither duplicates items nor reports another pickup");
        }
        finally
        {
            LootChain.Enabled = false;
            Sinbinder.UI.BattleLogUI.Active = null;
            ResetInventory();
        }
    }

    private static void PostBattleRemains(Action<bool, string> check)
    {
        OpenInventory();
        var glutton = new Warrior { Team = Team.Player, Soul = new SoulData { Sin = SinType.Gluttony } };
        var envious = new Warrior { Team = Team.Player, Soul = new SoulData { Sin = SinType.Envy } };
        var empty = Body(0, null, foe: true);
        var other = Body(0, null, foe: true);
        var intact = Body(3, "Blade", foe: true);
        LootCarrySystem.DistributeLoot(new List<Warrior> { glutton, envious },
            new List<HarvestableBody> { empty, other, intact });
        check(empty.CanClaimRemains && other.CanClaimRemains && intact.CanClaimRemains && intact.HasLoot,
            "post-battle distribution leaves both stripped and intact corpses available");
        check(empty.TryClaimRemains() && !empty.TryClaimRemains() && empty.IsCollected &&
              intact.TryClaimRemains() && intact.CollectGold() == 0 && intact.CollectEquipment() == null,
            "an explicit claim takes remains once and prevents a later loot transfer");
    }

    private static Warrior ArmedPride(Team team, float pride, float greed = 0f)
    {
        var warrior = new Warrior { Team = team, Soul = new SoulData { Sin = SinType.Pride, Pride = pride, Greed = greed } };
        if (!warrior.Give(Weapon("Old sword", 2f)) || !warrior.Give(Weapon("Old knife", 0.5f)))
            throw new InvalidOperationException("Failed to equip fixture warrior");
        return warrior;
    }

    private static InventoryItem Weapon(string name, float attack)
        => new InventoryItem(name, "", ItemType.Equipment, attack: attack);

    internal static void FillPack(PlayerInventory store)
    {
        for (int i = 0; i < store.MaxSlots; i++)
            if (!store.AddItem(new InventoryItem("Stored gear " + i, "", ItemType.Equipment)))
                throw new InvalidOperationException("Failed to fill the production inventory");
    }

    private static HarvestableBody Body(int gold, string equipment, bool foe)
    {
        var body = new HarvestableBody { Foe = foe };
        body.Initialize(ShellType.Living, gold, equipment != null, equipment);
        return body;
    }

    internal static PlayerInventory OpenInventory()
    {
        ResetInventory();
        var store = new PlayerInventory();
        typeof(PlayerInventory).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(store, null);
        return store;
    }

    internal static void ResetInventory()
        => typeof(PlayerInventory).GetProperty(nameof(PlayerInventory.Instance)).SetValue(null, null);
}

// The transfer, inventory and gear decisions use production code. These shims
// stand in for the scene, fighter slots, soul values and presentation.
namespace UnityEngine
{
    internal sealed class SerializeField : Attribute { }
    internal enum RuntimeInitializeLoadType { SubsystemRegistration }
    internal sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType mode) { }
    }
    internal static class Object
    {
        public static T FindFirstObjectByType<T>() where T : class => Sinbinder.UI.BattleLogUI.Active as T;
    }
    public class Component
    {
        internal object TestComponent { get; set; }
        internal Transform transform { get; } = new();
        public T GetComponent<T>() where T : class => TestComponent as T;
        public T GetComponentInChildren<T>() where T : class => null;
        public T[] GetComponents<T>() => Array.Empty<T>();
    }

    public class MonoBehaviour : Component
    {
        protected object gameObject { get; } = new();
        protected void DontDestroyOnLoad(object value) { }
        protected void Destroy(object value) { }
        public bool isActiveAndEnabled => true;
        public void StartCoroutine(System.Collections.IEnumerator routine) { }
    }

    internal sealed class Transform { public Vector3 position { get; set; } }
    internal static class Debug
    {
        public static void Log(string text) { }
        public static void LogWarning(string text) { }
        public static void LogException(Exception exception) { }
    }
    internal static class Mathf
    {
        public static int Min(int a, int b) => Math.Min(a, b);
        public static bool Approximately(float a, float b) => Math.Abs(a - b) < 0.00001f;
    }
}

namespace Sinbinder.Core
{
    public sealed class SoulData
    {
        public SinType Sin = SinType.Wrath;
        public float Greed;
        public float Pride;
        public int Level => 1;
        public float Get(SinType sin) => sin switch
        {
            SinType.Greed => Greed,
            SinType.Pride => Pride,
            _ => 0f
        };
        public static string GetSinName(SinType sin) => sin.ToString();
    }
    internal static class Loc
    {
        public static string T(string text) => text;
        public static string N(string text) => text;
        public static string Name(string text) => text;
        public static string F(string text, params object[] args) => string.Format(text, args);
    }
    internal static class Grammar
    {
        public static string For(bool gender, string text) => text;
        public static string Pick(bool gender, string male, string female) => gender ? female : male;
    }
}

namespace Sinbinder.Gameplay
{
    public enum Team { Player, Enemy, Neutral }

    public class Warrior
    {
        private readonly InventoryItem[] _worn = new InventoryItem[(int)GearSlot.Belt + 1];

        public string DisplayName => "Fixture";
        public bool Gender => false;
        public Team Team;
        public bool IsDead;
        public SoulData Soul = new();
        public int PocketGold { get; private set; }
        public int UnpaidMissions => 0;
        internal TestReputation Reputation { get; } = new();
        public IEnumerable<InventoryItem> Carried => _worn.Where(item => item != null);
        internal UnityEngine.Transform transform { get; } = new();
        internal bool RejectNextGear { get; set; }

        public void Pocket(int gold) => PocketGold = checked(PocketGold + gold);
        public int EmptyPocket()
        {
            int gold = PocketGold;
            PocketGold = 0;
            return gold;
        }
        public void PaySalary(int wage) { }

        public InventoryItem Worn(GearSlot slot) => _worn[(int)slot];

        internal List<EquippedItem> CaptureEquipment()
        {
            var equipment = new List<EquippedItem>();
            for (int slot = (int)GearSlot.Weapon; slot < _worn.Length; slot++)
                if (_worn[slot] != null)
                    equipment.Add(new EquippedItem { Slot = (GearSlot)slot, Item = _worn[slot] });
            return equipment;
        }

        internal void RestoreEquipment(IReadOnlyList<EquippedItem> equipment)
        {
            Array.Clear(_worn);
            foreach (var entry in equipment) _worn[(int)entry.Slot] = entry.Item;
        }

        public GearSlot FreePlaceFor(InventoryItem item)
        {
            var slot = item.Slot;
            if (slot == GearSlot.None) return GearSlot.None;
            if (Worn(slot) == null) return slot;
            if (slot == GearSlot.Weapon && Worn(GearSlot.Offhand) == null) return GearSlot.Offhand;
            return GearSlot.None;
        }

        public bool Give(InventoryItem item)
        {
            if (RejectNextGear)
            {
                RejectNextGear = false;
                return false;
            }
            var slot = FreePlaceFor(item);
            if (slot == GearSlot.None || Array.IndexOf(_worn, item) >= 0) return false;
            _worn[(int)slot] = item;
            return true;
        }

        public bool Drop(InventoryItem item)
        {
            int slot = Array.IndexOf(_worn, item);
            if (slot < 0) return false;
            _worn[slot] = null;
            return true;
        }
    }

    public sealed class SinbinderPlayer : Warrior
    {
        public static SinbinderPlayer Instance { get; set; }
        public static bool Exists => Instance != null;
    }
    public sealed class Damageable
    {
        public Warrior Warrior;
        public bool IsDead => Warrior == null || Warrior.IsDead;
    }

    internal static class SquadRoster
    {
        public static void SyncEquipment(Warrior warrior) { }
    }

    internal static class BodyWorth
    {
        public static int Gold(ShellType shell, SoulData soul) => 0;
        public static bool HasEquipment(ShellType shell, SoulData soul) => false;
        public static string Equipment(ShellType shell, SoulData soul) => null;
    }
}

namespace Sinbinder.UI
{
    internal sealed class BattleLogUI
    {
        internal static BattleLogUI Active { get; set; }
        internal List<string> Lines { get; } = new();
        public void Write(string text) => Lines.Add(text);
    }

    internal static class SalaryPanelUI
    {
        public static bool Owes(Warrior warrior) => false;
        public static void Settle(Warrior warrior) { }
    }
}

namespace Sinbinder.AOS
{
    internal sealed class MemoryProcessor
    {
        public static MemoryProcessor Instance { get; set; }
        public List<(Warrior Who, string What)> Interactions { get; } = new();
        public void RecordInteraction(Warrior warrior, SinbinderPlayer player, string what)
            => Interactions.Add((warrior, what));
    }
}

namespace Sinbinder.Audio
{
    internal static class Sfx { public static void Coins(object position) { } }
}
