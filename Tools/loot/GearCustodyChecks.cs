using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Sinbinder.AOS;
using Sinbinder.Gameplay;
using Sinbinder.Inventory;

internal static class GearCustodyChecks
{
    internal static void Run(Action<bool, string> check)
    {
        MemoryProcessor.Instance = new MemoryProcessor();
        SinbinderPlayer.Instance = new SinbinderPlayer();
        try
        {
            TakeOnce(check);
            RejectStaleBagItem(check);
            SwapInFullBag(check);
            RollBackRefusedSwap(check);
            KeepDistinctItemIds(check);
            NotifyAfterTransfer(check);
            TransferPocket(check);
        }
        finally
        {
            MemoryProcessor.Instance = null;
            SinbinderPlayer.Instance = null;
        }
    }

    private static void TakeOnce(Action<bool, string> check)
    {
        var bag = new PlayerInventory();
        var warrior = new Warrior();
        var other = new Warrior();
        var sword = Weapon("Sword", 2f);
        warrior.Give(sword);
        var memories = MemoryProcessor.Instance.Interactions;
        memories.Clear();

        check(SquadGear.Take(warrior, sword, bag, out _) && !warrior.Carried.Any() &&
              bag.GetAllItems().Single() == sword && memories.SequenceEqual(new[] { (warrior, "SinbinderTookFromMe") }),
            "a real handover moves one item and records one memory");
        check(!SquadGear.Take(warrior, sword, bag, out _) && !SquadGear.Take(other, sword, bag, out _) &&
              bag.GetAllItems().Single() == sword && memories.Count == 1,
            "taking a stale item from its previous or unrelated wearer cannot duplicate it");

        check(SquadGear.Hand(other, sword, bag, out _) && !SquadGear.Take(warrior, sword, bag, out _) &&
              other.Worn(GearSlot.Weapon) == sword && bag.Count == 0 && memories.Count == 2,
            "the previous wearer cannot take an item back after it moved to a different warrior");

        Fill(bag);
        check(!SquadGear.Take(other, sword, bag, out _) && other.Worn(GearSlot.Weapon) == sword &&
              bag.Count == bag.MaxSlots && memories.Count == 2,
            "a full bag leaves gear and memory with their original owners");
    }

    private static void RejectStaleBagItem(Action<bool, string> check)
    {
        var bag = new PlayerInventory();
        var warrior = new Warrior();
        var sword = Weapon("Sword", 2f);
        var stale = Weapon("Old snapshot", 1f);
        SetId(stale, sword.Id);
        bag.AddItem(sword);
        var memories = MemoryProcessor.Instance.Interactions;
        memories.Clear();

        check(!SquadGear.Hand(warrior, stale, bag, out _) && bag.GetAllItems().Single() == sword &&
              !warrior.Carried.Any() && memories.Count == 0,
            "a stale bag object with the same identifier cannot replace the actual item");
        check(SquadGear.Hand(warrior, sword, bag, out _) && bag.Count == 0 &&
              warrior.Worn(GearSlot.Weapon) == sword && memories.SequenceEqual(new[] { (warrior, "SinbinderGaveMe") }),
            "the actual bag item can still be handed over exactly once");
    }

    private static void SwapInFullBag(Action<bool, string> check)
    {
        var bag = new PlayerInventory();
        var warrior = new Warrior();
        var main = Weapon("Sword", 3f);
        var offhand = Weapon("Knife", 1f);
        var gift = Weapon("Treasure", 2f);
        warrior.Give(main);
        warrior.Give(offhand);
        bag.AddItem(gift);
        Fill(bag);
        var memories = MemoryProcessor.Instance.Interactions;
        memories.Clear();

        int changes = 0;
        bool finalStateVisible = false;
        bag.OnInventoryChanged = () =>
        {
            if (++changes != 1) return;
            finalStateVisible = bag.Count == bag.MaxSlots && bag.GetAllItems().Contains(offhand) &&
                                !bag.GetAllItems().Contains(gift) && warrior.Worn(GearSlot.Offhand) == gift &&
                                memories.SequenceEqual(new[] { (warrior, "SinbinderGaveMe") }) &&
                                !SquadGear.Take(warrior, offhand, bag, out _) &&
                                !SquadGear.Hand(warrior, gift, bag, out _);
        };

        check(SquadGear.Hand(warrior, gift, bag, out _) && warrior.Worn(GearSlot.Weapon) == main &&
              warrior.Worn(GearSlot.Offhand) == gift && bag.GetAllItems().Count(item => item == offhand) == 1,
            "a swap in a full bag reuses the slot freed by the item handed over");
        check(changes == 1 && finalStateVisible,
            "the inventory callback sees the completed exchange and stale actions are rejected");
    }

    private static void RollBackRefusedSwap(Action<bool, string> check)
    {
        var bag = new PlayerInventory();
        var warrior = new Warrior();
        var main = Weapon("Sword", 3f);
        var offhand = Weapon("Knife", 1f);
        var gift = Weapon("Treasure", 2f);
        warrior.Give(main);
        warrior.Give(offhand);
        bag.AddItem(gift);
        Fill(bag);
        var before = bag.GetAllItems().ToArray();
        var memories = MemoryProcessor.Instance.Interactions;
        memories.Clear();
        int changes = 0;
        bag.OnInventoryChanged = () => changes++;

        warrior.RejectNextGear = true;
        check(!SquadGear.Hand(warrior, gift, bag, out _) && warrior.Worn(GearSlot.Weapon) == main &&
              warrior.Worn(GearSlot.Offhand) == offhand && bag.GetAllItems().SequenceEqual(before) &&
              changes == 0 && memories.Count == 0,
            "a refused replacement restores the exact slots without touching the bag or memory");
        check(SquadGear.Hand(warrior, gift, bag, out _) && warrior.Worn(GearSlot.Offhand) == gift &&
              bag.GetAllItems().Contains(offhand) && changes == 1 && memories.Count == 1,
            "an exchange can be retried after a rejected replacement");
    }

    private static void KeepDistinctItemIds(Action<bool, string> check)
    {
        var bag = new PlayerInventory();
        var warrior = new Warrior();
        var sword = Weapon("Sword", 2f);
        var copy = Weapon("Copied sword", 2f);
        SetId(copy, sword.Id);
        bag.AddItem(sword);

        check(!bag.AddItem(sword) && !bag.AddItem(copy) && !SquadGear.Pick(warrior, copy, bag, out _) &&
              !warrior.Carried.Any() && bag.GetAllItems().Single() == sword,
            "one identified item cannot occupy the bag twice or be picked into a second container");
        check((IList<InventoryItem>)bag.GetAllItems() is { IsReadOnly: true },
            "the inventory item view cannot bypass its add and remove methods");
        check(SquadGear.Hand(warrior, sword, bag, out _) && !SquadGear.Pick(warrior, copy, bag, out _) &&
              warrior.Carried.Single() == sword && bag.Count == 0,
            "the same item identifier cannot be equipped in a second slot");

        var oldWarrior = new Warrior();
        var oldSword = Weapon("Old sword without an ID", 2f);
        var oldKnife = Weapon("Old knife without an ID", 1f);
        SetId(oldSword, null);
        SetId(oldKnife, null);
        bag.AddItem(oldSword);
        check(bag.AddItem(oldKnife) && SquadGear.Hand(oldWarrior, oldKnife, bag, out _) &&
              bag.GetAllItems().Contains(oldSword) && oldWarrior.Worn(GearSlot.Weapon) == oldKnife,
            "separate items from older saves without identifiers can still be moved by reference");
    }

    private static void NotifyAfterTransfer(Action<bool, string> check)
    {
        var bag = new PlayerInventory();
        var warrior = new Warrior();
        var sword = Weapon("Sword", 2f);
        warrior.Give(sword);
        int calls = 0;
        bag.OnInventoryChanged = () =>
        {
            calls++;
            throw new InvalidOperationException("Fixture notification failed");
        };
        check(SquadGear.Take(warrior, sword, bag, out _) && calls == 1 &&
              !warrior.Carried.Any() && bag.GetAllItems().Single() == sword,
            "a failed notification cannot interrupt committed ownership");
    }

    private static InventoryItem Weapon(string name, float attack)
        => new InventoryItem(name, "", ItemType.Equipment, attack: attack);

    private static void TransferPocket(Action<bool, string> check)
    {
        var purse = new PlayerInventory();
        var warrior = new Warrior();
        warrior.Pocket(7);
        purse.SetGold(int.MaxValue - 3);
        var memories = MemoryProcessor.Instance.Interactions;
        memories.Clear();
        int changes = 0;
        purse.OnInventoryChanged = () => changes++;
        check(!SquadGear.AskPocket(warrior, purse, out _) && warrior.PocketGold == 7 &&
              purse.Gold == int.MaxValue - 3 && memories.Count == 0 && changes == 0,
            "a full wallet refuses the coins without emptying the warrior's pocket or recording a memory");

        purse.SpendGold(4);
        bool sawCommittedTransfer = false;
        purse.OnInventoryChanged = () =>
        {
            sawCommittedTransfer = warrior.PocketGold == 0 && purse.Gold == int.MaxValue &&
                memories.SequenceEqual(new[] { (warrior, "SinbinderTookFromMe") }) &&
                !SquadGear.AskPocket(warrior, purse, out _);
        };
        check(SquadGear.AskPocket(warrior, purse, out _) && sawCommittedTransfer,
            "the wallet can receive a retained pocket after spending and a callback sees one completed transfer");
    }

    private static void SetId(InventoryItem item, string id)
        => typeof(InventoryItem).GetField("_id", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(item, id);

    private static void Fill(PlayerInventory bag)
    {
        while (bag.Count < bag.MaxSlots)
            if (!bag.AddItem(new InventoryItem("Stored gear " + bag.Count, "", ItemType.Equipment)))
                throw new InvalidOperationException("Failed to fill fixture bag");
    }
}
