using System;
using Sinbinder.Gameplay;
using Sinbinder.Inventory;

internal static class WalletChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var purse = new PlayerInventory();
        purse.SetGold(10);
        int changes = 0;
        purse.OnInventoryChanged = () => changes++;

        check(!purse.SpendGold(-5) && !purse.SpendGold(int.MinValue) && purse.Gold == 10 && changes == 0,
            "negative spends do not create gold or publish a change");
        check(purse.SpendGold(0) && purse.Gold == 10 && changes == 0,
            "a free operation succeeds without debiting the wallet");
        check(!purse.SpendGold(11) && purse.SpendGold(10) && purse.Gold == 0,
            "insufficient funds are rejected and an exact payment is accepted");

        purse.OnInventoryChanged = null;
        purse.SetGold(-20);
        check(purse.Gold == 0, "an old save with negative gold restores an empty wallet");
        purse.SetGold(int.MaxValue - 1);
        changes = 0;
        purse.OnInventoryChanged = () => changes++;
        check(!purse.AddGold(2) && purse.Gold == int.MaxValue - 1 && changes == 0,
            "oversize deposits cannot wrap the wallet into a negative balance");
        check(!purse.AddGold(-3) && !purse.AddItem(Gold(-3)) &&
              !purse.AddItem(Gold(0)) && !purse.AddItem(Gold(2)) &&
              purse.Gold == int.MaxValue - 1 && changes == 0,
            "invalid gold deposits and gold items are rejected before they touch the wallet");

        var filledBag = new PlayerInventory();
        HarvestableBodyChecks.FillPack(filledBag);
        filledBag.SetGold(int.MaxValue - 1);
        check(filledBag.AddItem(Gold(1)) && filledBag.Gold == int.MaxValue && filledBag.Count == filledBag.MaxSlots,
            "gold fits at the exact numeric limit independently of equipment slots");

        FallenBagCoins(check);
    }

    private static void FallenBagCoins(Action<bool, string> check)
    {
        var purse = new PlayerInventory();
        purse.SetGold(int.MaxValue - 4);
        int source = 7;
        check(FallenBagTransfer.MoveGold(ref source, purse) == 0 && source == 7 && purse.Gold == int.MaxValue - 4,
            "the fallen bag retains the whole rejected amount");
        purse.SpendGold(3);
        int reports = 0;
        bool sawCommittedTransfer = false;
        purse.OnInventoryChanged = () =>
        {
            reports++;
            sawCommittedTransfer = source == 0 && purse.Gold == int.MaxValue &&
                FallenBagTransfer.MoveGold(ref source, purse) == 0;
        };
        check(FallenBagTransfer.MoveGold(ref source, purse) == 7 && reports == 1 && sawCommittedTransfer,
            "one retry transfers the bag's exact amount before notifying about the change");
    }

    private static InventoryItem Gold(int amount) => new InventoryItem("Coins", "", ItemType.Gold, amount);
}
