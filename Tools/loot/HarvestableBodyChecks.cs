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
        BodyAndLootCustody(check);
        FriendlyBodyNegativeControl(check);
        ReentrantInventoryChange(check);
        PostBattleShare(check);
        SingleGluttonyAndDefault(check);
        BodyCarryOrderPermutations(check);
        WorldBodyPersistence(check);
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
        check(loot.gold == 13 && warrior.PocketGold == 10 && store.Gold == 29 && body.GoldValue == 0,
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
              full.GetAllItems().Exists(item => item.Name == "Helmet") && full.Count == full.MaxSlots,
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
        check(loot.equipment == null && body.HasEquipment && store.Count == 0 && SquadGear.LastStore == null,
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
            "terminal MarkCollected still prevents loot after remains/devour consumption");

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
            check(body.GoldValue == 10 && body.HasEquipment && body.IsCollected && body.HasLoot &&
                  greed.PocketGold == 0 && pride.Equipped == null,
                "Gluttony carries the body while unavailable wallet and rejected trophy remain recoverable");

            var store = OpenInventory();
            for (int i = 0; i < store.MaxSlots; i++)
                if (!store.AddItem(new InventoryItem("Filler " + i, "", ItemType.Equipment)))
                    throw new InvalidOperationException("fill failed");
            LootChain.Share(squad, bodies);
            check(body.GoldValue == 0 && greed.PocketGold == 3 && store.Gold == 7 &&
                  body.HasEquipment && body.IsCollected && body.HasLoot && store.Count == store.MaxSlots,
                "full bag consumes accepted gold; carried body retains refused trophy for retry");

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


    private static void BodyAndLootCustody(Action<bool, string> check)
    {
        ResetInventory();
        var store = OpenInventory();
        var warrior = new Warrior { Team = Team.Player, Kept = 3, EquipmentSlotFree = true };
        var carried = Body(10, "Sword", foe: true);
        carried.MarkBodyCarried();
        check(carried.IsCollected && carried.HasLoot && carried.CanLoot(warrior) && !carried.CanCarryRemains,
            "body-only carry removes the corpse from Remains without closing loot custody");

        var loot = carried.GatherLoot(warrior);
        check(loot.gold == 10 && loot.equipment == "Sword" && carried.GoldValue == 0 &&
              !carried.HasEquipment && warrior.PocketGold == 3 && store.Gold == 7 &&
              warrior.Equipped?.Name == "Sword" && !carried.HasLoot,
            "carried body still transfers its real gold and equipment exactly once");
        loot = carried.GatherLoot(warrior);
        check(loot.gold == 0 && loot.equipment == null && warrior.PocketGold == 3 &&
              store.Gold == 7 && store.Count == 0,
            "repeat transfer from a carried body cannot duplicate either resource");

        var terminal = Body(10, "Sword", foe: true);
        terminal.MarkCollected();
        loot = terminal.GatherLoot(warrior);
        check(terminal.IsCollected && !terminal.HasLoot && !terminal.CanLoot(warrior) &&
              loot.gold == 0 && loot.equipment == null && terminal.GoldValue == 10 && terminal.HasEquipment,
            "negative control: terminal MarkCollected still blocks loot without deleting stored values");
        ResetInventory();
    }


    private static void FriendlyBodyNegativeControl(Action<bool, string> check)
    {
        ResetInventory();
        OpenInventory();
        var greed = new Warrior { Team = Team.Player, Soul = new SoulData { Sin = SinType.Greed }, Kept = 3 };
        var pride = new Warrior { Team = Team.Player, Soul = new SoulData { Sin = SinType.Pride } };
        var glutton = new Warrior { Team = Team.Player, Soul = new SoulData { Sin = SinType.Gluttony } };
        var ally = Body(10, "Allied Sword", foe: false);
        var result = LootCarrySystem.DistributeLoot(
            new System.Collections.Generic.List<Warrior> { greed, pride, glutton },
            new System.Collections.Generic.List<HarvestableBody> { ally });
        check(result.Bodies.Count == 0 && result.Gold == 0 && result.Equipment.Count == 0 &&
              !ally.IsCollected && ally.GoldValue == 10 && ally.HasEquipment && ally.HasLoot &&
              !ally.CanLoot(greed),
            "friendly corpse is a negative control: automatic enemy loot and body carry leave it untouched");
        ResetInventory();
    }

    private static void SingleGluttonyAndDefault(Action<bool, string> check)
    {
        foreach (var sin in new[] { SinType.Gluttony, SinType.Lust })
        foreach (bool full in new[] { false, true })
        {
            ResetInventory();
            var store = OpenInventory();
            if (full) FillInventory(store);
            var carrier = new Warrior { Team = Team.Player, Soul = new SoulData { Sin = sin } };
            var body = Body(10, "Sword", foe: true);
            var result = LootCarrySystem.DistributeLoot(
                new System.Collections.Generic.List<Warrior> { carrier },
                new System.Collections.Generic.List<HarvestableBody> { body });
            check(result.Bodies.Count == 1 && object.ReferenceEquals(result.Bodies[0], body) &&
                  body.IsCollected && body.HasLoot && body.GoldValue == 10 && body.HasEquipment,
                sin + (full ? " with full pack" : " with empty pack") +
                " carries a resource-bearing corpse exactly once without consuming its contents");

            result = LootCarrySystem.DistributeLoot(
                new System.Collections.Generic.List<Warrior> { carrier },
                new System.Collections.Generic.List<HarvestableBody> { body });
            check(result.Bodies.Count == 0 && body.IsCollected && body.HasLoot,
                sin + " repeated distribution does not carry the same body twice or erase its loot");
        }
        ResetInventory();
    }

    private static void BodyCarryOrderPermutations(Action<bool, string> check)
    {
        var orders = new[]
        {
            new[] { SinType.Greed, SinType.Pride, SinType.Gluttony },
            new[] { SinType.Greed, SinType.Gluttony, SinType.Pride },
            new[] { SinType.Pride, SinType.Greed, SinType.Gluttony },
            new[] { SinType.Pride, SinType.Gluttony, SinType.Greed },
            new[] { SinType.Gluttony, SinType.Greed, SinType.Pride },
            new[] { SinType.Gluttony, SinType.Pride, SinType.Greed }
        };

        foreach (var order in orders)
        foreach (bool full in new[] { false, true })
        {
            ResetInventory();
            var store = OpenInventory();
            if (full) FillInventory(store);

            var greed = new Warrior { Team = Team.Player, Soul = new SoulData { Sin = SinType.Greed }, Kept = 3 };
            var pride = new Warrior { Team = Team.Player, Soul = new SoulData { Sin = SinType.Pride } };
            var glutton = new Warrior { Team = Team.Player, Soul = new SoulData { Sin = SinType.Gluttony } };
            var bySin = new System.Collections.Generic.Dictionary<SinType, Warrior>
            {
                [SinType.Greed] = greed,
                [SinType.Pride] = pride,
                [SinType.Gluttony] = glutton
            };
            var squad = new System.Collections.Generic.List<Damageable>();
            foreach (var sin in order) squad.Add(new Damageable { Warrior = bySin[sin] });

            var body = Body(10, "Sword", foe: true);
            var bodies = new System.Collections.Generic.List<HarvestableBody> { body };
            LootChain.Enabled = true;
            try
            {
                LootChain.Share(squad, bodies);
                check(body.IsCollected && body.GoldValue == 0 && greed.PocketGold == 3 && store.Gold == 7,
                    "order " + string.Join("-", order) + (full ? " full pack" : " empty pack") +
                    " carries the body and transfers gold once");
                if (full)
                {
                    check(body.HasEquipment && body.HasLoot && store.Count == store.MaxSlots,
                        "order " + string.Join("-", order) + " full pack retains the refused trophy");
                    LootChain.Share(squad, bodies);
                    check(body.HasEquipment && greed.PocketGold == 3 && store.Gold == 7,
                        "order " + string.Join("-", order) + " full-pack retry does not duplicate gold");

                    store.RemoveItem(store.GetAllItems()[0].Id);
                    LootChain.Share(squad, bodies);
                    check(!body.HasEquipment && !body.HasLoot && store.Count == store.MaxSlots &&
                          store.GetAllItems().FindAll(item => item.Name == "Sword").Count == 1 &&
                          greed.PocketGold == 3 && store.Gold == 7,
                        "order " + string.Join("-", order) + " accepts the same refused trophy after a slot opens");
                    LootChain.Share(squad, bodies);
                    check(store.GetAllItems().FindAll(item => item.Name == "Sword").Count == 1 &&
                          greed.PocketGold == 3 && store.Gold == 7,
                        "order " + string.Join("-", order) + " post-accept retry creates no duplicate");
                }
                else
                {
                    check(!body.HasEquipment && !body.HasLoot && store.Count == 1 &&
                          store.GetAllItems().FindAll(item => item.Name == "Sword").Count == 1,
                        "order " + string.Join("-", order) + " empty pack accepts the trophy once");
                    LootChain.Share(squad, bodies);
                    check(store.GetAllItems().FindAll(item => item.Name == "Sword").Count == 1 &&
                          greed.PocketGold == 3 && store.Gold == 7,
                        "order " + string.Join("-", order) + " empty-pack retry creates no duplicate");
                }
            }
            finally
            {
                LootChain.Enabled = false;
                ResetInventory();
            }
        }
    }

    private static void WorldBodyPersistence(Action<bool, string> check)
    {
        ResetInventory();
        HarvestableBody.RestoreWorldBodies(new System.Collections.Generic.List<SavedHarvestableBody>());
        HarvestableBody.SetActiveMapKey("ExpeditionA");

        var store = OpenInventory();
        FillInventory(store);
        var warrior = new Warrior { Team = Team.Player, Kept = 3 };
        var transientControl = Body(10, "Sword", foe: true); // unregistered scene-local control
        transientControl.gameObject.name = "Body_TransientControl";
        var candidate = Body(10, "Sword", foe: true);
        candidate.gameObject.name = "Body_SwordGuard";
        candidate.MarkWorldBody("ExpeditionA");
        candidate.transform.position = new UnityEngine.Vector3(3f, 4f, 5f);
        candidate.MarkBodyCarried();

        // Same input: full pack, accepted gold, refused equipment, body already carried.
        var first = candidate.GatherLoot(warrior);
        check(first.gold == 10 && first.equipment == null && candidate.GoldValue == 0 &&
              candidate.HasEquipment && candidate.IsCollected && candidate.HasLoot &&
              store.Gold == 7 && warrior.PocketGold == 3,
            "baseline/candidate same input: accepted gold transfers once while refused equipment remains on carried body");

        var snapshot = HarvestableBody.SnapshotWorldBodies();
        string bodyId = candidate.WorldId;
        check(snapshot.Count == 1 && snapshot[0].Id == bodyId &&
              snapshot[0].Name == "Body_SwordGuard" &&
              !snapshot.Exists(record => record.Name == transientControl.gameObject.name) &&
              snapshot[0].MapKey == "ExpeditionA" && snapshot[0].GoldValue == 0 &&
              snapshot[0].HasEquipment && snapshot[0].BodyCollected &&
              snapshot[0].Position.x == 3f && snapshot[0].Position.y == 4f &&
              snapshot[0].Position.z == 5f,
            "candidate snapshot stores stable body identity, map, position, custody and remaining resources");

        // A map transition keeps the same runtime body, but it must not be lootable elsewhere.
        HarvestableBody.SetActiveMapKey("Camp");
        check(!candidate.IsOnCurrentMap && !candidate.CanLoot(warrior),
            "off-map body is retained but excluded from AOS loot eligibility");
        HarvestableBody.SetActiveMapKey("ExpeditionA");
        check(candidate.IsOnCurrentMap && candidate.CanLoot(warrior),
            "returning to the home map restores the same body's loot eligibility");

        // Simulate process unload and load from the captured save data.
        UnityEngine.Object.Destroy(transientControl.gameObject);
        UnityEngine.Object.Destroy(candidate.gameObject);
        HarvestableBody.SetActiveMapKey("Camp");
        check(HarvestableBody.RestoreWorldBodies(snapshot),
            "valid body snapshot restores after the scene-owned baseline object is gone");
        var restored = HarvestableBody.WorldBodiesSnapshot()[0];
        check(restored.WorldId == bodyId && restored.IsCollected && restored.HasLoot &&
              restored.GoldValue == 0 && restored.HasEquipment &&
              restored.transform.position.x == 3f && restored.transform.position.y == 4f &&
              restored.transform.position.z == 5f && restored.gameObject.name == "Body_SwordGuard" &&
              restored.gameObject.Persistent &&
              !restored.IsOnCurrentMap && !restored.CanLoot(warrior),
            "restore preserves body identity and remaining loot without exposing it on another map");

        HarvestableBody.SetActiveMapKey("ExpeditionA");
        store.RemoveItem(store.GetAllItems()[0].Id);
        var retry = restored.GatherLoot(warrior);
        var accepted = store.GetAllItems().Find(item => item.Name == "Sword");
        string itemId = accepted?.Id;
        check(retry.gold == 0 && retry.equipment == "Sword" && !restored.HasEquipment &&
              !restored.HasLoot && itemId != null && store.Count == store.MaxSlots &&
              store.Gold == 7 && warrior.PocketGold == 3,
            "after load, freeing one slot accepts the same remaining trophy without repeating gold");

        var delivered = HarvestableBody.SnapshotWorldBodies();
        UnityEngine.Object.Destroy(restored.gameObject);
        HarvestableBody.RestoreWorldBodies(delivered);
        var afterDelivery = HarvestableBody.WorldBodiesSnapshot()[0];
        var repeated = afterDelivery.GatherLoot(warrior);
        check(repeated.gold == 0 && repeated.equipment == null &&
              store.GetAllItems().FindAll(item => item.Id == itemId).Count == 1 &&
              store.Gold == 7 && warrior.PocketGold == 3,
            "post-delivery save/load preserves the accepted InventoryItem ID and cannot duplicate it");

        HarvestableBody.RestoreWorldBodies(new System.Collections.Generic.List<SavedHarvestableBody>());
        var terminal = Body(5, "Axe", foe: true);
        terminal.MarkWorldBody("ExpeditionA");
        terminal.MarkCollected();
        var terminalSnapshot = HarvestableBody.SnapshotWorldBodies();
        UnityEngine.Object.Destroy(terminal.gameObject);
        HarvestableBody.RestoreWorldBodies(terminalSnapshot);
        var terminalRestored = HarvestableBody.WorldBodiesSnapshot()[0];
        check(terminalRestored.IsCollected && !terminalRestored.HasLoot &&
              !terminalRestored.CanLoot(warrior) && terminalRestored.GoldValue == 5 &&
              terminalRestored.HasEquipment,
            "negative control: terminal MarkCollected remains terminal after save/load");

        var devoured = Body(0, null, foe: true);
        devoured.gameObject.name = "Body_Devoured";
        devoured.MarkWorldBody("ExpeditionA");
        string devouredId = devoured.WorldId;
        devoured.MarkCollected();
        UnityEngine.Object.Destroy(devoured.gameObject);
        check(!HarvestableBody.SnapshotWorldBodies().Exists(record => record.Id == devouredId),
            "devoured world body is removed from persistent map state");

        // A body without a world identity is deliberately absent from the map snapshot.
        var localOnly = Body(1, "Local", foe: true);
        check(!localOnly.IsWorldBody && HarvestableBody.SnapshotWorldBodies().Count == 1,
            "negative control: transient/test bodies are not promoted into persistent map loot");

        HarvestableBody.RestoreWorldBodies(new System.Collections.Generic.List<SavedHarvestableBody>());
        var stale = Body(2, "Stale", foe: true);
        stale.MarkWorldBody("OtherMap");
        HarvestableBody.RestoreWorldBodies(new System.Collections.Generic.List<SavedHarvestableBody>());
        check(stale.IsCollected && !stale.IsWorldBody && !stale.HasLoot && !stale.CanLoot(warrior),
            "negative control: a body absent from the loaded snapshot is retired before deferred destruction");

        HarvestableBody.SetActiveMapKey(null);
        ResetInventory();
    }

    private static void FillInventory(PlayerInventory store)
    {
        for (int i = 0; i < store.MaxSlots; i++)
            if (!store.AddItem(new InventoryItem("Filler " + i, "", ItemType.Equipment)))
                throw new InvalidOperationException("Failed to fill the production inventory");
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
        public static void DontDestroyOnLoad(GameObject value)
        {
            if (value != null) value.Persistent = true;
        }
        public static void Destroy(GameObject value)
        {
            if (value == null) return;
            value.Destroyed = true;
            if (value.Component is HarvestableBody body)
                body.RemoveFromWorldRegistryForTests();
        }
    }
    public sealed class GameObject
    {
        public string name;
        public Transform transform { get; } = new();
        public bool Persistent;
        public bool Destroyed;
        internal MonoBehaviour Component;
        public GameObject(string name = "") { this.name = name; }
        public T AddComponent<T>() where T : MonoBehaviour, new()
        {
            var component = new T();
            component.Attach(this);
            return component;
        }
    }
    public sealed class Transform
    {
        public Vector3 position;
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public class MonoBehaviour
    {
        public GameObject gameObject { get; private set; }
        public Transform transform => gameObject.transform;
        protected MonoBehaviour()
        {
            gameObject = new GameObject();
            gameObject.Component = this;
        }
        internal void Attach(GameObject value)
        {
            gameObject = value;
            value.Component = this;
        }
        protected void DontDestroyOnLoad(object value) { }
        protected void Destroy(object value) { }
    }

    internal static class Debug { public static void Log(string text) { } }
    internal static class Mathf { public static int Min(int a, int b) => Math.Min(a, b); }
}

namespace Sinbinder.Core
{
    public sealed class SoulData { public SinType Sin = SinType.Wrath; }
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
        public string DisplayName => "Fixture";
        public bool Gender => false;
        public Team Team;
        public bool IsDead;
        public SoulData Soul = new();
        public int Kept;
        public bool EquipmentSlotFree;
        public int PocketGold { get; private set; }
        public InventoryItem Equipped { get; private set; }

        public void Pocket(int gold) => PocketGold = checked(PocketGold + gold);

        public bool Give(InventoryItem item)
        {
            if (!EquipmentSlotFree || Equipped != null) return false;
            Equipped = item;
            return true;
        }
    }

    public sealed class SinbinderPlayer : Warrior { }
    public sealed class Damageable
    {
        public Warrior Warrior;
        public bool IsDead => Warrior == null || Warrior.IsDead;
    }

    internal static class SquadGear
    {
        public static bool Place(Warrior warrior, InventoryItem item, out GearSlot slot, out InventoryItem old)
        {
            slot = GearSlot.Weapon;
            old = warrior.Equipped;
            return true;
        }
        public static string GoldWord(int gold) => gold.ToString();
        internal static PlayerInventory LastStore { get; private set; }
        public static int Kept(Warrior warrior, int gold) => warrior.Kept;

        public static bool Pick(Warrior warrior, InventoryItem item, PlayerInventory store, out string word)
        {
            LastStore = store;
            word = "";
            return warrior.Give(item);
        }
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
    internal sealed class BattleLogUI { public void Write(string text) { } }
}
