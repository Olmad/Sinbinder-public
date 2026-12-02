using System;
using System.Reflection;
using Sinbinder.Core;
using Sinbinder.Gameplay;
using Sinbinder.Inventory;

internal static class SquadGearProductionChecks
{
    private static int _assertions;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("FAIL: " + message);
        _assertions++;
    }

    private static void Main()
    {
        PlayerNoBagRefusalAndAcceptance();
        FullPackRefusalThenCapacityRetry();
        FullPackAndOccupiedGear();
        OffhandAndReplacement();
        RefusalFallsBackToPack();
        ReplacementRollbackAndExistingTransfers();
        NpcWithoutPack();
        NoPerTickItemAllocation();
        NegativeControl();
        ResetInventory();
        Console.WriteLine("PASS " + _assertions + ": production SquadGear + PlayerInventory + loot receiver path");
    }

    private static void PlayerNoBagRefusalAndAcceptance()
    {
        ResetInventory();
        var sloth = WarriorFor(Team.Player, SinType.Sloth, 80f);
        var body = Body("Sloth trophy");
        Check(!body.CanLoot(sloth), "no-pack Sloth refusal is not advertised to AOS");
        var refused = body.GatherLoot(sloth);
        Check(refused.gold == 0 && refused.equipment == null && body.HasEquipment,
            "no-pack Sloth refusal preserves the trophy");

        var wrath = WarriorFor(Team.Player, SinType.Wrath, 80f);
        body = Body("Wrath trophy");
        Check(body.CanLoot(wrath), "no-pack free weapon slot is feasible for Wrath");
        var accepted = body.GatherLoot(wrath);
        Check(accepted.equipment == "Wrath trophy" &&
              wrath.Worn(GearSlot.Weapon)?.Name == "Wrath trophy" && !body.HasEquipment,
            "real SquadGear.Pick/Wear/Give equips the accepted trophy once");
    }

    private static void FullPackRefusalThenCapacityRetry()
    {
        var store = OpenInventory();
        Fill(store);
        var sloth = WarriorFor(Team.Player, SinType.Sloth, 80f);
        var body = Body("Refused sword");

        Check(!body.CanLoot(sloth), "full pack plus Sloth refusal is not a reachable equipment target");
        var refused = body.GatherLoot(sloth);
        Check(refused.equipment == null && body.HasEquipment && store.Count == store.MaxSlots,
            "full pack refusal keeps the original corpse equipment");

        Check(store.RemoveItem(store.GetAllItems()[0].Id), "test frees exactly one pack slot");
        Check(body.CanLoot(sloth), "same corpse becomes reachable after pack capacity changes");
        var retry = body.GatherSelectedLoot(sloth, false, true,
            out bool equipped, out string refusal, out _);
        Check(retry.equipment == "Refused sword" && !equipped &&
              !string.IsNullOrEmpty(refusal) && !body.HasEquipment &&
              store.Count == store.MaxSlots &&
              store.GetAllItems().Exists(item => item.Name == "Refused sword"),
            "refused equipment is retained in the newly available pack slot, not lost or equipped");
    }

    private static void FullPackAndOccupiedGear()
    {
        var store = OpenInventory();
        Fill(store);
        var warrior = WarriorFor(Team.Player, SinType.Greed, 0f);
        var oldWeapon = Weapon("Old sword", 2f);
        var shield = Shield("Old shield");
        warrior.SeedGear(GearSlot.Weapon, oldWeapon);
        warrior.SeedGear(GearSlot.Offhand, shield);
        var body = Body("New sword");

        Check(SquadGear.WillTake(warrior, Trophy("Probe"), out _),
            "neutral disposition would accept a replacement if storage existed");
        Check(!body.CanLoot(warrior), "full pack plus no free gear slot cannot replace an old item");
        var refused = body.GatherLoot(warrior);
        Check(refused.equipment == null && body.HasEquipment &&
              ReferenceEquals(warrior.Worn(GearSlot.Weapon), oldWeapon) &&
              ReferenceEquals(warrior.Worn(GearSlot.Offhand), shield) &&
              store.Count == store.MaxSlots,
            "failed replacement preserves both worn items and the corpse trophy");
    }

    private static void OffhandAndReplacement()
    {
        var store = OpenInventory();
        Fill(store);
        var warrior = WarriorFor(Team.Player, SinType.Wrath, 80f);
        var main = Weapon("Heavy main", 3f);
        warrior.SeedGear(GearSlot.Weapon, main);
        var body = Body("Offhand trophy");

        Check(warrior.FreePlaceFor(GearSlot.Weapon) == GearSlot.Offhand,
            "production-compatible weapon placement finds the free offhand");
        Check(body.CanLoot(warrior), "full pack still permits a compatible free offhand");
        var loot = body.GatherLoot(warrior);
        Check(loot.equipment == "Offhand trophy" &&
              ReferenceEquals(warrior.Worn(GearSlot.Weapon), main) &&
              warrior.Worn(GearSlot.Offhand)?.Name == "Offhand trophy" &&
              store.Count == store.MaxSlots,
            "trophy occupies the free offhand without displacing the main weapon");

        var room = OpenInventory();
        var replacer = WarriorFor(Team.Player, SinType.Greed, 0f);
        var old = Weapon("Old replaceable", 1f);
        replacer.SeedGear(GearSlot.Weapon, old);
        replacer.SeedGear(GearSlot.Offhand, Shield("Old replacement shield"));
        body = Body("Replacement trophy");
        Check(body.CanLoot(replacer), "bag room makes a displaced item storable");
        var replaced = body.GatherLoot(replacer);
        Check(replaced.equipment == "Replacement trophy" &&
              replacer.Worn(GearSlot.Weapon)?.Name == "Replacement trophy" &&
              room.Count == 1 && ReferenceEquals(room.GetAllItems()[0], old),
            "Wear stores the displaced item before real Warrior.Give-equivalent placement");
    }

    private static void RefusalFallsBackToPack()
    {
        var store = OpenInventory();
        var pride = WarriorFor(Team.Player, SinType.Pride, 80f);
        var old = Weapon("Proud old sword", 2f);
        pride.SeedGear(GearSlot.Weapon, old);
        pride.SeedGear(GearSlot.Offhand, Shield("Proud old shield"));
        var body = Body("New trophy");

        Check(body.CanLoot(pride), "pack capacity is a valid fallback despite WillTake refusal");
        var result = body.GatherSelectedLoot(pride, false, true,
            out bool equipped, out string refusal, out _);
        Check(result.equipment == "New trophy" && !equipped &&
              !string.IsNullOrEmpty(refusal) &&
              ReferenceEquals(pride.Worn(GearSlot.Weapon), old) &&
              store.GetAllItems().Exists(item => item.Name == "New trophy"),
            "Pride refusal leaves old gear worn and stores the new trophy instead");
    }

    private static void ReplacementRollbackAndExistingTransfers()
    {
        var store = OpenInventory();
        var warrior = WarriorFor(Team.Player, SinType.Greed, 0f);
        var old = Weapon("Rollback old", 1f);
        warrior.SeedGear(GearSlot.Weapon, old);
        warrior.SeedGear(GearSlot.Offhand, Shield("Rollback shield"));
        warrior.FailNextGive = true;
        var body = Body("Rollback trophy");
        var result = body.GatherSelectedLoot(warrior, false, true,
            out bool equipped, out _, out _);
        Check(result.equipment == "Rollback trophy" && !equipped &&
              ReferenceEquals(warrior.Worn(GearSlot.Weapon), old) &&
              store.GetAllItems().Exists(item => item.Name == "Rollback trophy") &&
              !store.GetAllItems().Exists(item => ReferenceEquals(item, old)),
            "failed Give rolls the displaced item back before the trophy fallback");

        var handStore = OpenInventory();
        var recipient = WarriorFor(Team.Player, SinType.Greed, 0f);
        var handItem = Weapon("Existing hand transfer", 1f);
        Check(handStore.AddItem(handItem), "setup existing hand transfer");
        Check(SquadGear.Hand(recipient, handItem, handStore, out _),
            "existing Hand path still transfers from pack to warrior");
        Check(handStore.Count == 0 && ReferenceEquals(recipient.Worn(GearSlot.Weapon), handItem),
            "Hand removes exactly the transferred item");

        Check(SquadGear.Take(recipient, handItem, handStore, out _),
            "existing Take path still transfers from warrior to pack");
        Check(handStore.Count == 1 && handStore.GetAllItems().Exists(item => ReferenceEquals(item, handItem)) &&
              recipient.Worn(GearSlot.Weapon) == null,
            "Take stores exactly the removed item");

        var greedy = WarriorFor(Team.Player, SinType.Greed, 80f);
        var valuable = Trophy("Greedy keeps this");
        greedy.SeedGear(GearSlot.Weapon, valuable);
        Check(!SquadGear.Take(greedy, valuable, handStore, out _) &&
              ReferenceEquals(greedy.Worn(GearSlot.Weapon), valuable),
            "existing WillGive refusal still blocks taking valuable worn equipment");
    }

    private static void NpcWithoutPack()
    {
        ResetInventory();
        var npc = WarriorFor(Team.Enemy, SinType.Wrath, 80f);
        npc.SeedGear(GearSlot.Weapon, Weapon("NPC main", 2f));
        npc.SeedGear(GearSlot.Offhand, Shield("NPC shield"));
        var body = Body("NPC sword", foe: false);
        Check(!body.CanLoot(npc), "NPC without pack and without a free slot cannot target equipment");
        Check(body.GatherLoot(npc).equipment == null && body.HasEquipment,
            "NPC with no receiving path preserves equipment");

        npc = WarriorFor(Team.Enemy, SinType.Wrath, 80f);
        body = Body("NPC free-slot sword", foe: false);
        Check(body.CanLoot(npc), "NPC without pack can target a free compatible weapon slot");
        var received = body.GatherLoot(npc);
        Check(received.equipment == "NPC free-slot sword" &&
              npc.Worn(GearSlot.Weapon)?.Name == "NPC free-slot sword" && !body.HasEquipment,
            "NPC receives directly into its own slot without using the protagonist pack");

        npc = WarriorFor(Team.Enemy, SinType.Greed, 0f);
        npc.SeedGear(GearSlot.Weapon, Weapon("NPC main", 2f));
        npc.SeedGear(GearSlot.Offhand, Shield("NPC shield"));
        body = Body("NPC replacement", foe: false);
        Check(SquadGear.WillTake(npc, Trophy("NPC probe"), out _),
            "NPC would accept the replacement dispositionally");
        Check(!body.CanLoot(npc) && body.HasEquipment,
            "NPC without a pack cannot replace occupied gear because displaced gear has nowhere to go");
    }

    private static void NoPerTickItemAllocation()
    {
        ResetInventory();
        var warrior = WarriorFor(Team.Player, SinType.Wrath, 80f);
        var body = Body("Allocation probe");
        for (int i = 0; i < 200; i++) body.CanLoot(warrior);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++)
            if (!body.CanLoot(warrior)) throw new Exception("FAIL: allocation probe lost eligibility");
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, "10,000 read-only AOS eligibility checks allocate no bytes/GUIDs; bytes=" + allocated);
    }

    private static void NegativeControl()
    {
        Check(FeasibilityMatrix(SquadGear.CanReceiveTrophy),
            "candidate admission passes the full-bag/no-slot and no-pack matrix");
        Check(!FeasibilityMatrix((warrior, store) => true),
            "negative control: an always-true admission predicate fails the same matrix");
    }

    private static bool FeasibilityMatrix(Func<Warrior, PlayerInventory, bool> predicate)
    {
        var full = OpenInventory();
        Fill(full);
        var blocked = WarriorFor(Team.Player, SinType.Greed, 0f);
        blocked.SeedGear(GearSlot.Weapon, Weapon("Matrix main", 2f));
        blocked.SeedGear(GearSlot.Offhand, Shield("Matrix shield"));
        bool fullBlocked = !predicate(blocked, full);

        var noPack = WarriorFor(Team.Enemy, SinType.Greed, 0f);
        noPack.SeedGear(GearSlot.Weapon, Weapon("Matrix NPC main", 2f));
        noPack.SeedGear(GearSlot.Offhand, Shield("Matrix NPC shield"));
        bool noPackBlocked = !predicate(noPack, null);

        var allowed = WarriorFor(Team.Player, SinType.Wrath, 80f);
        bool freeSlotAllowed = predicate(allowed, full);
        ResetInventory();
        return fullBlocked && noPackBlocked && freeSlotAllowed;
    }

    private static HarvestableBody Body(string equipment, bool foe = true)
    {
        var body = new HarvestableBody { Foe = foe };
        body.Initialize(ShellType.Living, 0, true, equipment);
        return body;
    }

    private static InventoryItem Trophy(string name)
        => new InventoryItem(name, "", ItemType.Equipment,
            temptationSin: SinType.Pride, temptationValue: 20f,
            attack: LootChain.TrophyAttack, slot: LootChain.TrophySlot);

    private static InventoryItem Weapon(string name, float attack)
        => new InventoryItem(name, "", ItemType.Equipment, attack: attack, slot: GearSlot.Weapon);

    private static InventoryItem Shield(string name)
        => new InventoryItem(name, "", ItemType.Equipment, defense: 1f, slot: GearSlot.Offhand);

    private static Warrior WarriorFor(Team team, SinType sin, float intensity)
    {
        var soul = new SoulData { Sin = sin };
        soul.Set(sin, intensity);
        return new Warrior { Team = team, Soul = soul };
    }

    private static PlayerInventory OpenInventory()
    {
        ResetInventory();
        var store = new PlayerInventory();
        typeof(PlayerInventory).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(store, null);
        return store;
    }

    private static void Fill(PlayerInventory store)
    {
        for (int i = 0; i < store.MaxSlots; i++)
            Check(store.AddItem(new InventoryItem("Filler " + i, "", ItemType.Equipment)),
                "fill production PlayerInventory slot " + i);
    }

    private static void ResetInventory()
        => typeof(PlayerInventory).GetProperty(nameof(PlayerInventory.Instance))
            .SetValue(null, null);
}