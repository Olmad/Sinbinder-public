using System;
using System.IO;
using Sinbinder.Inventory;

internal static class ArmyCustodyChecks
{
    private static int _checks;

    private static void Main(string[] args)
    {
        string root = args.Length == 0 ? "." : args[0];
        var bag = new PlayerInventory();
        var item = NewItem();
        var owner = true;
        int refreshes = 0;
        int releases = 0;
        bag.OnInventoryChanged = () =>
        {
            Check(!owner && bag.Count == 1, "notification cannot expose two owners or no owner");
            refreshes++;
        };

        Check(!Exchange(bag, null, item, () => false) && bag.Count == 0 && owner && refreshes == 0,
            "declined or stale release does not add an item to the receiver");
        Check(Exchange(bag, null, item, () => { releases++; owner = false; return true; }) && bag.Count == 1,
            "successful release transfers the actual item");
        Check(ReferenceEquals(bag.GetAllItems()[0], item) && refreshes == 1 && releases == 1,
            "one real item, one transfer, one update");
        Check(!Exchange(bag, null, item, () => { releases++; return true; }) &&
              releases == 1 && refreshes == 1, "replayed click does not transfer or notify twice");
        var sameId = NewItem();
        typeof(InventoryItem).GetField("_id", System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic).SetValue(sameId, item.Id);
        Check(!Exchange(bag, null, sameId, () => { releases++; return true; }) && releases == 1,
            "duplicate logical asset is rejected even with a different reference");

        bag.OnInventoryChanged = null;
        while (bag.Count < bag.MaxSlots) Check(bag.AddItem(NewItem()), "fixture fills the bag");
        Check(!Exchange(bag, null, NewItem(), () => { releases++; return true; }) && releases == 1,
            "full bag never calls release");
        var emptyBag = new PlayerInventory();
        var gold = new InventoryItem("Gold", "", ItemType.Gold, 10);
        Check(!Exchange(emptyBag, null, gold, () => { releases++; return true; }) &&
              emptyBag.Gold == 0 && releases == 1, "equipment path cannot collect coins");
        Check(!Exchange(emptyBag, null, item, null) && !Exchange(emptyBag, null, null, () => true),
            "missing item or owner does not mutate custody");

        var replaced = NewItem();
        bool wearingReplacement = true;
        bag.OnInventoryChanged = () =>
        {
            Check(!wearingReplacement && bag.Count == bag.MaxSlots &&
                ReferenceEquals(bag.GetAllItems()[0], replaced),
                "a full bag publishes only the completely exchanged state");
            refreshes++;
        };
        Check(!Exchange(bag, item, replaced, () => false) && wearingReplacement &&
            ReferenceEquals(bag.GetAllItems()[0], item), "refusal leaves the bag and worn item alone");
        Check(!Exchange(bag, sameId, replaced, () => throw new Exception("must not call acceptance")),
            "an older reference from another bag cannot offer the current item with that ID");
        Check(Exchange(bag, item, replaced, () => { wearingReplacement = false; return true; }) &&
            refreshes == 2, "a swap requires no extra space and notifies exactly once");
        Check(!Exchange(bag, item, replaced, () => throw new Exception("must not replay acceptance")),
            "an already swapped item cannot be offered a second time");
        Check(emptyBag.AddItem(item) && Exchange(emptyBag, item, null, () => true) && emptyBag.Count == 0,
            "offering into an empty gear slot removes only the item offered");

        string gear = Read(root, "Gameplay/SquadGear.cs");
        Check(gear.Contains("store.TryExchangeGear(null, item, () => w.Drop(item))"),
            "gear uses the tested receiver directly");
        Check(gear.Contains("store.TryExchangeGear(fromBag ? item : null, old, ChangeWearer)") && gear.Contains("w.RestoreEquipment(equipment)"),
            "a rejected replacement restores the previous equipment instead of a reordered guess");
        Check(gear.Contains("!store.GetAllItems().Contains(item)"), "stale object is not offered from the bag");

        string panel = Read(root, "UI/GearPanel.cs");
        Check(panel.Contains("ReferenceEquals(_warrior, shown) && CanTalkTo(shown) && PlayerInventory.Instance != null") &&
            panel.Contains("hero.gameObject.scene == w.gameObject.scene") &&
            panel.Contains("CampFocus.GroundDistance(hero.transform.position, w.transform.position) <= _talkReach"),
            "exchange gates current ownership, same scene, and actual body distance");
        Check(panel.Contains("if (!CanExchange(shown)) return;\n            bool ok = SquadGear.Hand(") &&
              panel.Contains("if (!CanExchange(shown)) return;\n            bool ok = SquadGear.Take(") &&
              panel.Contains("if (!CanExchange(shown)) return;\n            bool ok = SquadGear.AskPocket("),
            "all three row callbacks recheck the gate");
        Check(panel.Contains("Crypt.CryptHands.What, null") &&
            panel.Contains("ArmyOverviewReadout.FilledJars(), jars"), "bag separates the hand from stored souls");

        Console.WriteLine($"PASS: {_checks} army inventory and exchange checks");
    }

    // SquadGear publishes only after syncing equipment and recording the memory.
    private static bool Exchange(PlayerInventory bag, InventoryItem offered, InventoryItem returned, Func<bool> accept)
    {
        if (!bag.TryExchangeGear(offered, returned, accept)) return false;
        bag.NotifyInventoryChanged();
        return true;
    }

    private static InventoryItem NewItem() => new InventoryItem("Sword", "", ItemType.Equipment);
    private static string Read(string root, string tail) => File.ReadAllText(Path.Combine(root, "Assets/Scripts", tail));

    private static void Check(bool result, string label)
    {
        if (!result) throw new InvalidOperationException(label);
        _checks++;
    }
}

// Standalone receiver tests need no Unity editor; production types remain linked above.
namespace UnityEngine
{
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class SerializeField : Attribute { }

    public class MonoBehaviour
    {
        protected object gameObject { get; } = new object();
        protected static void DontDestroyOnLoad(object ignored) { }
        protected static void Destroy(object ignored) { }
    }

    public static class Mathf { public static int Min(int a, int b) => Math.Min(a, b); }
    public static class Debug { public static void Log(string ignored) { } public static void LogException(Exception e) => throw e; }
}
