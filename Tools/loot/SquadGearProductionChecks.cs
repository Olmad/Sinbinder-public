using System;
using System.Collections.Generic;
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
        PostBattleResourceSelectionAndRepeat();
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
        Check(BaselineEquipmentTarget(body, sloth), "baseline #45 advertises the same refused trophy");
        Check(!body.CanLoot(sloth), "candidate #51 suppresses the no-pack Sloth refusal target");
        var refused = body.GatherLoot(sloth);
        Check(refused.gold == 0 && refused.equipment == null && body.HasEquipment,
            "no-pack Sloth refusal preserves the trophy");

        var wrath = WarriorFor(Team.Player, SinType.Wrath, 80f);
        body = Body("Wrath trophy");
        Check(BaselineEquipmentTarget(body, wrath) && body.CanLoot(wrath),
            "baseline and candidate both preserve a no-pack free weapon slot for Wrath");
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

        Check(BaselineEquipmentTarget(body, sloth), "baseline #45 advertises full-pack Sloth refusal");
        Check(!body.CanLoot(sloth), "candidate #51 suppresses full-pack Sloth refusal");
        var refused = body.GatherLoot(sloth);
        Check(refused.equipment == null && body.HasEquipment && store.Count == store.MaxSlots,
            "full pack refusal keeps the original corpse equipment");

        Check(store.RemoveItem(store.GetAllItems()[0].Id), "test frees exactly one pack slot");
        Check(BaselineEquipmentTarget(body, sloth) && body.CanLoot(sloth),
            "baseline and candidate both restore the same corpse after one pack slot frees");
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
        Check(BaselineEquipmentTarget(body, warrior) && !body.CanLoot(warrior),
            "same full-pack/occupied-slot input: baseline advertises, candidate rejects impossible replacement");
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
        Check(BaselineEquipmentTarget(body, warrior) && body.CanLoot(warrior),
            "baseline and candidate both preserve a compatible free offhand");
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
        Check(BaselineEquipmentTarget(body, replacer) && body.CanLoot(replacer),
            "baseline and candidate both preserve replacement when bag room can hold the displaced item");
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

        Check(BaselineEquipmentTarget(body, pride) && body.CanLoot(pride),
            "baseline and candidate both preserve the valid pack fallback after Pride refuses to wear");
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

    private static void PostBattleResourceSelectionAndRepeat()
    {
        var store = OpenInventory();
        Fill(store);
        var pride = WarriorFor(Team.Player, SinType.Pride, 80f);
        var old = Weapon("Post-battle old sword", 2f);
        pride.SeedGear(GearSlot.Weapon, old);
        pride.SeedGear(GearSlot.Offhand, Shield("Post-battle shield"));
        var body = Body("Post-battle trophy");
        var squad = new List<Damageable> { new Damageable { Warrior = pride } };
        var bodies = new List<HarvestableBody> { body };

        Check(BaselineEquipmentTarget(body, pride),
            "baseline #45 advertises the same Pride trophy despite full pack and refusal");
        LootChain.Enabled = true;
        try
        {
            LootChain.Share(squad, bodies);
            Check(body.HasEquipment && !body.IsCollected && store.Count == store.MaxSlots &&
                  ReferenceEquals(pride.Worn(GearSlot.Weapon), old),
                "candidate post-battle selection skips impossible Pride replacement while pack is full");

            Check(store.RemoveItem(store.GetAllItems()[0].Id),
                "post-battle retry frees exactly one pack slot");
            LootChain.Share(squad, bodies);
            Check(!body.HasEquipment && !body.IsCollected &&
                  ReferenceEquals(pride.Worn(GearSlot.Weapon), old) &&
                  store.GetAllItems().Exists(item => item.Name == "Post-battle trophy"),
                "Pride refusal transfers the remaining trophy to the newly available pack slot");

            LootChain.Share(squad, bodies);
            Check(store.GetAllItems().FindAll(item => item.Name == "Post-battle trophy").Count == 1 &&
                  ReferenceEquals(pride.Worn(GearSlot.Weapon), old),
                "repeated post-battle Share cannot duplicate the accepted trophy or replace refused gear");
        }
        finally { LootChain.Enabled = false; ResetInventory(); }

        var greed = WarriorFor(Team.Player, SinType.Greed, 0f);
        body = Body("Gear-only Greed decoy");
        Check(BaselineEquipmentTarget(body, greed),
            "baseline #45 advertises a gear-only body to Greed's gold-only selection");
        var greedResult = LootCarrySystem.DistributeLoot(
            new List<Warrior> { greed }, new List<HarvestableBody> { body });
        Check(greedResult.Gold == 0 && greedResult.Equipment.Count == 0 && body.HasEquipment,
            "candidate Greed selection excludes gear-only bodies and preserves the trophy");
    }

    private static void NpcWithoutPack()
    {
        ResetInventory();
        var npc = WarriorFor(Team.Enemy, SinType.Wrath, 80f);
        npc.SeedGear(GearSlot.Weapon, Weapon("NPC main", 2f));
        npc.SeedGear(GearSlot.Offhand, Shield("NPC shield"));
        var body = Body("NPC sword", foe: false);
        Check(BaselineEquipmentTarget(body, npc) && !body.CanLoot(npc),
            "same NPC/no-pack/occupied-slot input: baseline advertises, candidate rejects impossible replacement");
        Check(body.GatherLoot(npc).equipment == null && body.HasEquipment,
            "NPC with no receiving path preserves equipment");

        npc = WarriorFor(Team.Enemy, SinType.Wrath, 80f);
        body = Body("NPC free-slot sword", foe: false);
        Check(BaselineEquipmentTarget(body, npc) && body.CanLoot(npc),
            "baseline and candidate both preserve NPC direct equipment reception in a free slot");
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
        Check(BaselineEquipmentTarget(body, npc) && !body.CanLoot(npc) && body.HasEquipment,
            "same NPC/no-pack replacement input: baseline advertises, candidate rejects and retains trophy");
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

    private static bool BaselineEquipmentTarget(HarvestableBody body, Warrior collector)
    {
        // Exact #45 baseline branch for a gear-bearing corpse: once collector
        // validity passes, HasLootEquipment was advertised without receiver checks.
        return body.HasLoot && collector != null && collector.Soul != null && !collector.IsDead &&
               !(collector.Team == Team.Player && !body.Foe) && body.HasEquipment;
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