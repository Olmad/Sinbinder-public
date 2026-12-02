using System;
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
        GoldTargetFeasibility(check);
        EquipmentTargetFeasibility(check);
        RealSquadGearAdmission(check);
        ReentrantInventoryChange(check);
        PostBattleShare(check);
        ResetInventory();
    }

    private static void PlayerLoot(Action<bool, string> check)
    {
        var store = OpenInventory();
        store.SetGold(20);
        var warrior = new Warrior { Team = Team.Player, Kept = 4, EquipmentSlotFree = true };
        warrior.Pocket(6);
        var body = Body(13, "Sword", foe: true);
        check(body.CanLoot(warrior) && body.HasLoot, "AOS player warrior can target a resource-bearing enemy corpse");

        var loot = body.GatherLoot(warrior);
        check(loot.gold == 13 && warrior.PocketGold == 11 && store.Gold == 28 && body.GoldValue == 0,
            "accepted player gold is conserved across corpse, split pocket and wallet");
        check(loot.equipment == "Sword" && warrior.Equipped?.Name == "Sword" && !body.HasEquipment && store.Count == 0,
            "accepted trophy is equipped once and does not create an inventory copy");
        check(!body.HasLoot && !body.CanLoot(warrior) && !body.IsCollected,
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
        for (int i = 0; i < full.MaxSlots; i++)
            if (!full.AddItem(new InventoryItem("Stored gear " + i, "", ItemType.Equipment)))
                throw new InvalidOperationException("Failed to fill the production inventory");

        var warrior = new Warrior { Team = Team.Player, Kept = 2 };
        var body = Body(10, "Helmet", foe: true);
        var loot = body.GatherLoot(warrior);
        check(loot.gold == 10 && warrior.PocketGold == 2 && full.Gold == 8 &&
              loot.equipment == null && body.HasEquipment && body.HasLoot && !body.IsCollected && full.Count == full.MaxSlots,
            "full pack retains refused equipment after successful gold transfer");

        full.RemoveItem(full.GetAllItems()[0].Id);
        loot = body.GatherLoot(warrior);
        check(loot.gold == 0 && loot.equipment == "Helmet" && !body.HasEquipment &&
              warrior.IsWearing("Helmet") && full.GetAllItems().Exists(item => item.Name.StartsWith("Fixture", StringComparison.Ordinal)) &&
              full.Count == full.MaxSlots,
            "a newly free pack slot receives only the remaining trophy");

        ResetInventory();
        var noStore = new Warrior { Team = Team.Player, Kept = 3, EquipmentSlotFree = true };
        body = Body(10, "Knife", foe: true);
        loot = body.GatherLoot(noStore);
        check(loot.gold == 0 && body.GoldValue == 10 && noStore.PocketGold == 0 &&
              loot.equipment == "Knife" && noStore.Equipped?.Name == "Knife" && !body.HasEquipment,
            "missing wallet leaves the full split on the corpse but allows a free equipment slot");
        check(body.HasLoot && !body.CanLoot(noStore),
            "player avoids repeatedly targeting gold the missing wallet cannot receive");

        body = Body(5, "Shield", foe: true);
        loot = body.GatherLoot(noStore);
        check(loot.gold == 0 && loot.equipment == null && body.GoldValue == 5 && body.HasEquipment,
            "missing wallet and unavailable equipment slot preserve both recoverable resources");
    }

    private static void OtherTeams(Action<bool, string> check)
    {
        var store = OpenInventory();
        store.SetGold(15);
        var neutral = new Warrior { Team = Team.Neutral, Kept = 2 };
        var body = Body(8, "Relic", foe: false);
        var loot = body.GatherLoot(neutral);
        check(loot.gold == 8 && neutral.PocketGold == 8 && store.Gold == 15 && body.GoldValue == 0,
            "neutral keeps its gold in its own pocket without funding the protagonist");
        check(loot.equipment == null && body.HasEquipment && store.Count == 0 && !body.CanLoot(neutral),
            "neutral has no gear fallback to the protagonist pack");

        var enemy = new Warrior { Team = Team.Enemy, EquipmentSlotFree = true };
        body = Body(6, "Dagger", foe: false);
        loot = body.GatherLoot(enemy);
        check(loot.gold == 6 && enemy.PocketGold == 6 && loot.equipment == "Dagger" &&
              enemy.Equipped?.Name == "Dagger" && store.Gold == 15 && store.Count == 0 && !body.IsCollected,
            "enemy can accept both resources on its own while preserving remains");
    }

    private static void InvalidOrUnavailable(Action<bool, string> check)
    {
        var store = OpenInventory();
        var warrior = new Warrior { Team = Team.Player, Kept = 3, EquipmentSlotFree = true };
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

        var invalidSplit = new Warrior { Team = Team.Player, Kept = 11 };
        loot = body.GatherLoot(invalidSplit);
        check(loot.gold == 0 && invalidSplit.PocketGold == 0 && body.GoldValue == 10 && store.Gold == 0,
            "a split outside the resource quantity transfers nothing");

        var blocked = Body(10, "Hauberk", foe: true);
        blocked.MarkCollected();
        loot = blocked.GatherLoot(warrior);
        check(!blocked.HasLoot && !blocked.CanLoot(warrior) && loot.gold == 0 && loot.equipment == null,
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

    private static void GoldTargetFeasibility(Action<bool, string> check)
    {
        var store = OpenInventory();
        var warrior = new Warrior { Team = Team.Player, Kept = 3 };
        var body = Body(10, null, foe: true);
        store.SetGold(int.MaxValue - 1);
        check(body.HasLoot && !body.CanLoot(warrior) && body.GoldValue == 10,
            "R04: overflowing wallet removes only eligibility, never the gold");
        check(store.SpendGold(6) && body.CanLoot(warrior),
            "R04: exact wallet capacity restored makes the same corpse eligible");
        var loot = body.GatherLoot(warrior);
        check(loot.gold == 10 && warrior.PocketGold == 3 && store.Gold == int.MaxValue &&
              !body.CanLoot(warrior) && body.GoldValue == 0,
            "R04: resumed split is exact and cannot attract another collection");

        store.SetGold(0);
        var fullPocket = new Warrior { Team = Team.Player, Kept = 3 };
        fullPocket.Pocket(int.MaxValue - 2);
        body = Body(10, null, foe: true);
        check(body.HasLoot && !body.CanLoot(fullPocket) && body.GoldValue == 10,
            "R04: overflowing private pocket is not an executable gold target");
        var other = new Warrior { Team = Team.Player, Kept = 0 };
        check(body.CanLoot(other) && body.GatherLoot(other).gold == 10 && store.Gold == 10,
            "R04: another eligible warrior can collect retained gold");

        body = Body(10, null, foe: true);
        var invalid = new Warrior { Team = Team.Player, Kept = 11 };
        check(!body.CanLoot(invalid) && body.HasLoot,
            "R04: invalid split is not advertised as available");
        var neutral = new Warrior { Team = Team.Neutral };
        neutral.Pocket(int.MaxValue);
        check(!body.CanLoot(neutral) && body.HasLoot,
            "R04: full NPC pocket cannot advertise executable gold");

        // Do not accidentally suppress a valid equipment action just because
        // a different resource on the same corpse cannot be transferred.
        store.SetGold(int.MaxValue);
        var gear = new Warrior { Team = Team.Player, EquipmentSlotFree = true, Kept = 0 };
        body = Body(10, "Sword", foe: true);
        check(body.CanLoot(gear), "R04: mixed corpse can still offer equipment");
        loot = body.GatherLoot(gear);
        check(loot.gold == 0 && loot.equipment == "Sword" && body.GoldValue == 10 &&
              !body.CanLoot(gear) && body.HasLoot,
            "R04: accepted gear leaves blocked gold intact and stops futile gold targeting");
    }

    private static void EquipmentTargetFeasibility(Action<bool, string> check)
    {
        var store = OpenInventory();
        for (int i = 0; i < store.MaxSlots; i++)
            store.AddItem(new InventoryItem("Stored gear " + i, "", ItemType.Equipment));
        var refused = new Warrior { Team = Team.Player };
        var body = Body(0, "Sword", foe: true);
        check(body.HasLoot && !body.CanLoot(refused) && body.GatherLoot(refused).equipment == null &&
            body.HasEquipment && store.Count == store.MaxSlots,
            "R04b: full pack and unavailable equipment slot suppress futile target, not loot");
        store.RemoveItem(store.GetAllItems()[0].Id);
        check(body.CanLoot(refused) && body.GatherLoot(refused).equipment == "Sword" &&
            !body.HasEquipment && refused.IsWearing("Sword") &&
            store.GetAllItems().Exists(item => item.Name.StartsWith("Fixture", StringComparison.Ordinal)) &&
            store.Count == store.MaxSlots,
            "R04b: same corpse becomes executable when pack has space");

        var armed = new Warrior { Team = Team.Player, EquipmentSlotFree = true };
        body = Body(0, "Knife", foe: true);
        check(body.CanLoot(armed) && body.GatherLoot(armed).equipment == "Knife" &&
            armed.Equipped?.Name == "Knife" && !body.HasLoot,
            "R04b: full pack does not prevent a free equipment slot receiving a trophy");
        var mixed = Body(5, "Relic", foe: true);
        check(mixed.CanLoot(refused) && !mixed.CanLoot(refused, takeGold: false) &&
            mixed.CanLoot(refused, takeEquipment: false),
            "R04b: mixed body advertises only its executable selected resource");
        check(mixed.GatherLoot(refused).gold == 5 && mixed.HasEquipment && !mixed.CanLoot(refused),
            "R04b: after gold transfer blocked trophy remains and no longer attracts AOS");

        ResetInventory();
        var npc = new Warrior { Team = Team.Enemy };
        body = Body(0, "Sword", foe: false);
        check(!body.CanLoot(npc) && body.HasLoot, "R04b: NPC cannot rely on protagonist pack");
        npc.EquipmentSlotFree = true;
        check(body.CanLoot(npc) && body.GatherLoot(npc).equipment == "Sword" && !body.HasLoot,
            "R04b: NPC can accept into its own free slot after conditions change");
    }


    private static void RealSquadGearAdmission(Action<bool, string> check)
    {
        ResetInventory();
        var store = OpenInventory();
        FillInventory(store);

        var full = new Warrior { Team = Team.Player };
        var blocked = Body(0, "Blocked trophy", foe: true);
        check(!SquadGear.CanReceiveTrophy(full, store) && !blocked.CanLoot(full) &&
              blocked.HasEquipment && store.Count == store.MaxSlots,
            "real SquadGear: full pack plus both occupied hands is not an AOS loot target");

        var offhand = new Warrior { Team = Team.Player };
        var displacedOffhand = offhand.Worn(GearSlot.Offhand);
        offhand.Drop(displacedOffhand);
        var offhandItem = LootChain.Trophy("Offhand preview");
        var offhandBody = Body(0, "Offhand trophy", foe: true);
        check(offhand.FreePlaceFor(GearSlot.Weapon) == GearSlot.Offhand &&
              SquadGear.CanReceiveTrophy(offhand, store) &&
              SquadGear.Place(offhand, offhandItem, out var offhandSlot, out var offhandOld) &&
              offhandSlot == GearSlot.Offhand && offhandOld == null &&
              SquadGear.WillTake(offhand, offhandItem, out _),
            "real SquadGear: full pack resolves the free offhand as a compatible destination");
        var offhandLoot = offhandBody.GatherLoot(offhand);
        string offhandId = offhand.Worn(GearSlot.Offhand)?.Id;
        var offhandRetry = offhandBody.GatherLoot(offhand);
        check(offhandLoot.equipment == "Offhand trophy" && offhand.IsWearing("Offhand trophy") &&
              !string.IsNullOrEmpty(offhandId) && offhand.Worn(GearSlot.Offhand)?.Id == offhandId &&
              offhandRetry.equipment == null && store.Count == store.MaxSlots,
            "real SquadGear: offhand transfer keeps the same item ID and repeated loot does not duplicate");

        var sloth = new Warrior { Team = Team.Player, Soul = new SoulData { Sin = SinType.Sloth }, EquipmentSlotFree = true };
        sloth.Soul.Set(SinType.Sloth, 80f);
        var slothBlocked = Body(0, "Sloth blocked", foe: true);
        check(!SquadGear.CanReceiveTrophy(sloth, store) && !slothBlocked.CanLoot(sloth) &&
              slothBlocked.HasEquipment,
            "real SquadGear: full pack plus Sloth refusal is excluded before AOS execution");

        store.RemoveItem(store.GetAllItems()[0].Id);
        var slothFallback = Body(0, "Sloth fallback", foe: true);
        var slothLoot = slothFallback.GatherLoot(sloth);
        check(slothLoot.equipment == "Sloth fallback" && !slothFallback.HasEquipment &&
              store.GetAllItems().Exists(item => item.Name == "Sloth fallback") &&
              !sloth.IsWearing("Sloth fallback"),
            "real SquadGear: Sloth refusal still falls back to the available pack slot");

        store.RemoveItem(store.GetAllItems()[0].Id);
        var rollback = new Warrior { Team = Team.Player };
        string rollbackOldId = rollback.Worn(GearSlot.Offhand).Id;
        rollback.RejectNextGive = true;
        var rollbackBody = Body(0, "Rollback trophy", foe: true);
        var rollbackLoot = rollbackBody.GatherLoot(rollback);
        check(rollbackLoot.equipment == "Rollback trophy" && !rollbackBody.HasLoot &&
              rollback.Worn(GearSlot.Offhand)?.Id == rollbackOldId &&
              !store.GetAllItems().Exists(item => item.Id == rollbackOldId) &&
              store.GetAllItems().Exists(item => item.Name == "Rollback trophy"),
            "real SquadGear Wear rollback restores the displaced item when Give rejects, then preserves the new trophy in the bag");

        store.RemoveItem(store.GetAllItems()[0].Id);
        var pride = new Warrior { Team = Team.Player, Soul = new SoulData { Sin = SinType.Pride } };
        pride.Soul.Set(SinType.Pride, 80f);
        var prideOld = pride.Worn(GearSlot.Offhand);
        string prideOldId = prideOld.Id;
        var pridePreview = LootChain.Trophy("Pride preview");
        var prideBody = Body(0, "Pride refusal", foe: true);
        check(SquadGear.CanReceiveTrophy(pride, store) &&
              SquadGear.Place(pride, pridePreview, out _, out var prideDisplaced) &&
              prideDisplaced != null && !SquadGear.WillTake(pride, pridePreview, out _),
            "real SquadGear: Pride refuses the actual replacement item");
        var prideLoot = prideBody.GatherLoot(pride);
        check(prideLoot.equipment == "Pride refusal" &&
              store.GetAllItems().Exists(item => item.Name == "Pride refusal") &&
              pride.Worn(GearSlot.Offhand)?.Id == prideOldId,
            "real SquadGear: refused Pride replacement goes to the bag and preserves old gear");

        store.RemoveItem(store.GetAllItems()[0].Id);
        var greed = new Warrior { Team = Team.Player, Soul = new SoulData { Sin = SinType.Greed } };
        greed.Soul.Set(SinType.Greed, 80f);
        string greedOldId = greed.Worn(GearSlot.Offhand).Id;
        var greedPreview = LootChain.Trophy("Greed preview");
        var greedBody = Body(0, "Greed refusal", foe: true);
        check(SquadGear.CanReceiveTrophy(greed, store) &&
              !SquadGear.WillTake(greed, greedPreview, out _),
            "real SquadGear: Greed refuses to surrender a valuable replaced weapon");
        var greedLoot = greedBody.GatherLoot(greed);
        check(greedLoot.equipment == "Greed refusal" &&
              store.GetAllItems().Exists(item => item.Name == "Greed refusal") &&
              greed.Worn(GearSlot.Offhand)?.Id == greedOldId,
            "real SquadGear: refused Greed replacement falls back to the bag without losing old gear");

        var npcFull = new Warrior { Team = Team.Enemy };
        var npcBlocked = Body(0, "NPC blocked", foe: false);
        check(!SquadGear.CanReceiveTrophy(npcFull, null) && !npcBlocked.CanLoot(npcFull) &&
              npcBlocked.HasEquipment,
            "real SquadGear: NPC without a bag and without a free slot cannot receive a trophy");

        var npcFree = new Warrior { Team = Team.Enemy, EquipmentSlotFree = true };
        var npcBody = Body(0, "NPC free", foe: false);
        var npcLoot = npcBody.GatherLoot(npcFree);
        check(npcLoot.equipment == "NPC free" && npcFree.IsWearing("NPC free") &&
              !npcBody.HasLoot,
            "real SquadGear: NPC without a bag receives once into a compatible free slot");
        ResetInventory();
    }

    private static void ReentrantInventoryChange(Action<bool, string> check)
    {
        var store = OpenInventory();
        var warrior = new Warrior { Team = Team.Player, Kept = 3 };
        var body = Body(11, "Sword", foe: true);
        int calls = 0;
        bool reentryBlocked = true;
        store.OnInventoryChanged = () =>
        {
            calls++;
            var nested = body.GatherLoot(warrior);
            reentryBlocked &= nested.gold == 0 && nested.equipment == null &&
                              body.CollectGold() == 0 && body.CollectEquipment() == null;
        };

        var loot = body.GatherLoot(warrior);
        check(calls > 0 && reentryBlocked && loot.gold == 11 && loot.equipment == "Sword" &&
              store.Gold == 8 && warrior.PocketGold == 3 && store.Count == 1 && !body.HasLoot,
            "inventory callbacks cannot reenter the same corpse through either resource API");
    }

    // Production LootChain + LootCarrySystem + HarvestableBody + PlayerInventory;
    // only the fighter/gear/Unity and text boundaries are shims.
    private static void PostBattleShare(Action<bool, string> check)
    {
        ResetInventory();
        var greed = new Warrior { Team = Team.Player, Soul = new SoulData { Sin = SinType.Greed }, Kept = 3 };
        var pride = new Warrior { Team = Team.Player, Soul = new SoulData { Sin = SinType.Pride } };
        pride.Soul.Set(SinType.Pride, 80f);
        var glutton = new Warrior { Team = Team.Player, Soul = new SoulData { Sin = SinType.Gluttony } };
        var body = Body(10, "Sword", foe: true);
        var bodies = new System.Collections.Generic.List<HarvestableBody> { body };
        var squad = new System.Collections.Generic.List<Damageable> {
            new Damageable { Warrior = greed }, new Damageable { Warrior = pride }, new Damageable { Warrior = glutton }
        };
        LootChain.Enabled = true;
        try
        {
            LootChain.Share(squad, bodies);
            check(body.GoldValue == 10 && body.HasEquipment && !body.IsCollected &&
                  greed.PocketGold == 0 && !pride.IsWearing("Sword"),
                "missing wallet and rejected trophy survive complete post-battle distribution including remains choice");

            var store = OpenInventory();
            for (int i = 0; i < store.MaxSlots; i++)
                if (!store.AddItem(new InventoryItem("Filler " + i, "", ItemType.Equipment)))
                    throw new InvalidOperationException("fill failed");
            LootChain.Share(squad, bodies);
            check(body.GoldValue == 0 && greed.PocketGold == 3 && store.Gold == 7 &&
                  body.HasEquipment && !body.IsCollected && store.Count == store.MaxSlots,
                "full bag consumes only accepted gold; refused trophy remains recoverable");

            LootChain.Share(squad, bodies);
            check(greed.PocketGold == 3 && store.Gold == 7 && body.HasEquipment,
                "repeat while full neither duplicates gold nor consumes rejected equipment");
            store.RemoveItem(store.GetAllItems()[0].Id);
            LootChain.Share(squad, bodies);
            check(!body.HasEquipment && store.GetAllItems().FindAll(i => i.Name == "Sword").Count == 1 &&
                  store.Gold == 7 && greed.PocketGold == 3,
                "retry accepts exactly the remaining trophy without second gold transfer");
            LootChain.Share(squad, bodies);
            check(store.GetAllItems().FindAll(i => i.Name == "Sword").Count == 1 && store.Gold == 7,
                "repeat after full delivery does not duplicate trophy");

            var selective = Body(10, "Dagger", foe: true);
            var greedOnly = new System.Collections.Generic.List<Warrior> { greed };
            var result = LootCarrySystem.DistributeLoot(greedOnly,
                new System.Collections.Generic.List<HarvestableBody> { selective });
            check(result.Gold == 10 && result.GoldBy.Count == 1 && selective.HasEquipment && result.Equipment.Count == 0,
                "greed does not consume equipment through shared transfer path");
            var prideOnly = new System.Collections.Generic.List<Warrior> { pride };
            var equipBody = Body(10, "Knife", foe: true);
            pride.EquipmentSlotFree = true;
            result = LootCarrySystem.DistributeLoot(prideOnly,
                new System.Collections.Generic.List<HarvestableBody> { equipBody });
            check(result.Equipment.Count == 1 && pride.Equipped?.Name == "Knife" &&
                  equipBody.GoldValue == 10 && !equipBody.HasEquipment,
                "pride equips only the trophy without consuming gold");
        }
        finally { LootChain.Enabled = false; ResetInventory(); }
    }

    private static HarvestableBody Body(int gold, string equipment, bool foe)
    {
        var body = new HarvestableBody { Foe = foe };
        body.Initialize(ShellType.Living, gold, equipment != null, equipment);
        return body;
    }

    private static PlayerInventory OpenInventory()
    {
        ResetInventory();
        var store = new PlayerInventory();
        typeof(PlayerInventory).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(store, null);
        return store;
    }

    private static void ResetInventory()
        => typeof(PlayerInventory).GetProperty(nameof(PlayerInventory.Instance)).SetValue(null, null);
}

// The tests link production body and inventory code. Only Unity and the fighter,
// equipment and valuation boundaries are replaced to make reception explicit.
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
        public static T FindFirstObjectByType<T>() where T : class => null;
    }
    public class MonoBehaviour
    {
        protected object gameObject { get; } = new();
        protected void DontDestroyOnLoad(object value) { }
        protected void Destroy(object value) { }
    }

    internal static class Debug { public static void Log(string text) { } }
    internal static class Mathf
    {
        public static int Min(int a, int b) => Math.Min(a, b);
        public static bool Approximately(float a, float b) => Math.Abs(a - b) < 0.00001f;
    }
    public struct Vector3 { public float x, y, z; }
    public class Transform { public Vector3 position { get; set; } }
}

namespace Sinbinder.Core
{
    public sealed class SoulData
    {
        private readonly System.Collections.Generic.Dictionary<SinType, float> _spectra = new();
        public SinType Sin = SinType.Wrath;
        public int Level = 1;
        public float Get(SinType sin) => _spectra.TryGetValue(sin, out var value) ? value : 0f;
        public void Set(SinType sin, float value) => _spectra[sin] = value;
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

    // Unity-backed Warrior boundary is a test double; production SquadGear and inventory classes are linked.
    // CI validation branch: same test content, no production gameplay changes.
    // Synchronize after PR open so repository checks evaluate this exact candidate.
    public class Warrior
    {
        private readonly InventoryItem[] _worn = new InventoryItem[6];
        private readonly System.Collections.Generic.List<InventoryItem> _carried = new();
        private SoulData _soul = new();
        private int _kept;

        public Warrior() => FillGear();

        public string DisplayName => "Fixture";
        public bool Gender => false;
        public Team Team;
        public bool IsDead;
        public bool RejectNextGive { get; set; }
        public SoulData Soul
        {
            get => _soul;
            set
            {
                _soul = value ?? new SoulData();
                _soul.Set(SinType.Greed, _kept * 20f);
            }
        }
        public int Kept
        {
            get => _kept;
            set
            {
                _kept = value;
                _soul.Set(SinType.Greed, value * 20f);
            }
        }
        public int PocketGold { get; private set; }
        public int UnpaidMissions { get; set; }
        public InventoryItem Equipped => Worn(GearSlot.Weapon) ?? Worn(GearSlot.Offhand);
        public System.Collections.Generic.List<InventoryItem> Carried => _carried;
        public UnityEngine.Transform transform { get; } = new();

        public bool EquipmentSlotFree
        {
            get => FreePlaceFor(GearSlot.Weapon) != GearSlot.None;
            set
            {
                if (value) ClearGear();
                else if (_carried.Count == 0) FillGear();
            }
        }

        public void Pocket(int gold) => PocketGold = checked(PocketGold + gold);
        public int EmptyPocket() { int value = PocketGold; PocketGold = 0; return value; }
        public void PaySalary(int amount) { UnpaidMissions = System.Math.Max(0, UnpaidMissions - 1); }

        public InventoryItem Worn(GearSlot slot)
            => (int)slot >= 0 && (int)slot < _worn.Length ? _worn[(int)slot] : null;

        public GearSlot FreePlaceFor(InventoryItem item)
            => item == null ? GearSlot.None : FreePlaceFor(item.Slot);

        internal GearSlot FreePlaceFor(GearSlot own)
        {
            if (!EquippedItem.IsSupported(own)) return GearSlot.None;
            if (Worn(own) == null) return own;
            if (own == GearSlot.Weapon && Worn(GearSlot.Offhand) == null) return GearSlot.Offhand;
            return GearSlot.None;
        }

        public bool Give(InventoryItem item)
        {
            if (RejectNextGive) { RejectNextGive = false; return false; }
            return Wear(item, FreePlaceFor(item));
        }

        public bool Wear(InventoryItem item, GearSlot slot)
        {
            if (item == null || !item.Fits(slot) || Worn(slot) != null || _carried.Contains(item)) return false;
            _worn[(int)slot] = item;
            _carried.Add(item);
            return true;
        }

        public bool Drop(InventoryItem item)
        {
            if (item == null) return false;
            bool removed = false;
            for (int i = 1; i < _worn.Length; i++)
            {
                if (!ReferenceEquals(_worn[i], item)) continue;
                _worn[i] = null;
                removed = true;
            }
            if (removed) _carried.Remove(item);
            return removed;
        }

        public bool IsWearing(string name) => _carried.Exists(item => item.Name == name);

        private void FillGear()
        {
            ClearGear();
            Wear(new InventoryItem("Fixture main", "", ItemType.Equipment,
                temptationSin: SinType.Greed, temptationValue: 20f, attack: 1f, slot: GearSlot.Weapon), GearSlot.Weapon);
            Wear(new InventoryItem("Fixture offhand", "", ItemType.Equipment,
                temptationSin: SinType.Greed, temptationValue: 20f, attack: 1f, slot: GearSlot.Weapon), GearSlot.Offhand);
        }

        private void ClearGear()
        {
            foreach (var item in new System.Collections.Generic.List<InventoryItem>(_carried))
                Drop(item);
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

    internal static class BodyWorth
    {
        public static int Gold(ShellType shell, SoulData soul) => 0;
        public static bool HasEquipment(ShellType shell, SoulData soul) => false;
        public static string Equipment(ShellType shell, SoulData soul) => null;
    }

    internal static class SquadRoster
    {
        public static void SyncEquipment(Warrior warrior) { }
        public static void SyncPocket(Warrior warrior) { }
    }

    internal static class Audio
    {
        internal static class Sfx { public static void Coins(UnityEngine.Vector3 position) { } }
    }
}

namespace Sinbinder.AOS
{
    internal sealed class MemoryProcessor
    {
        public static MemoryProcessor Instance { get; set; }
        public void RecordInteraction(Sinbinder.Gameplay.Warrior from, Sinbinder.Gameplay.Warrior to, string what) { }
    }
}

namespace Sinbinder.UI
{
    internal sealed class BattleLogUI { public void Write(string text) { } }
}
