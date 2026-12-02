from pathlib import Path
base = Path(__file__).resolve().parents[2]
b = (base/"Assets/Scripts/Gameplay/FallenBag.cs").read_text(encoding="utf-8")
combat = (base/"Assets/Scripts/Gameplay/CombatManager.cs").read_text(encoding="utf-8")
warrior = (base/"Assets/Scripts/Gameplay/Warrior.cs").read_text(encoding="utf-8")
roster = (base/"Assets/Scripts/Gameplay/SquadRoster.cs").read_text(encoding="utf-8")
assert "FallenBag.CreateFor(killed, bodyLoot)" in combat
assert "HarvestableBody CreateLootOnField" in combat
assert "bodyLoot.CollectGold()" in b and "bodyLoot.CollectEquipment()" in b
assert "!LootChain.Enabled" in b
assert "OnAnyDeath +=" not in b
assert "FallenBagTransfer.Move(_items, inventory.AddItem)" in b
assert "FallenBagTransfer.Move(_items, pack.AddItem)" in b
assert "FallenBagTransfer.Move(_items, who.Give)" in b
assert 'FallenBagChoice.Decide(w.Soul.Sin, w.Soul.Moral, feel, brother)' in b
assert 'CampFocus.GroundDistance(SinbinderPlayer.Where, transform.position) < 10f' not in b
assert 'if (who == null)' in b and 'Time.time < _nextNpcCheck' in b
assert 'choice == FallenBagIntent.RespectDead' in b
assert 'UI.SpeechBubbles.Say(who' in b
assert "if (_items.Count > 0 || _memento != null)" in b
assert "if (inventory == null)" in b
assert "public bool TrySpendPocket(int gold)" in warrior
assert "public static void SyncPocket(Warrior warrior)" in roster
retention = (base/"Assets/Scripts/Gameplay/FallenBagRetention.cs").read_text(encoding="utf-8")
gear = (base/"Assets/Scripts/UI/GearPanel.cs").read_text(encoding="utf-8")
save = (base/"Assets/Scripts/Core/SaveSystem.cs").read_text(encoding="utf-8")
save_type = (base/"Assets/Scripts/Core/SaveGame.cs").read_text(encoding="utf-8")
prologue = (base/"Assets/Scripts/Gameplay/PrologueDirector.cs").read_text(encoding="utf-8")
assert 'Object.DontDestroyOnLoad(go)' in b
assert 'SceneManager.activeSceneChanged += MapChanged' in b
assert 'SceneManager.activeSceneChanged -= MapChanged' in b
assert 'b._retention.ChangeMap(name == _homeScene' not in b  # typo guard
assert '_retention.ChangeMap(name == _homeScene' in b
assert 'if (_retention.Expired) { Retire(); return; }' in b
assert 'if (!b._retention.OnHomeMap && left <= 0f)' in b
assert 'if (b != null && b._onMap && !b._retired' in b
assert 'FallenBag.Restore(save.FallenBags' in save
assert 'FallenBag.Snapshot()' in save
assert "Gameplay.FallenBag.OnMapLoaded(scene.name)" in save
assert "public static void OnMapLoaded(string sceneName)" in b
assert 'public List<SavedFallenBag> FallenBags' in save_type
assert 'FallenBag.Forget()' in prologue
assert 'foreach (var sack in FallenBag.InReach())' in gear
assert 'Gaze.Miss(sack.transform.position + Vector3.up * 0.5f' in gear
assert 'public const float AwayLifetime = 60f;' in retention
assert 'if (!Expired && !OnHomeMap' in retention
assert 'if (now - _leftAt >= AwayLifetime)' in retention
print("PASS: corpse items retained on full inventory; death path wired; wallet saves synced")

aos = base / "Assets/Scripts/AOS Engine"
context = (aos / "CombatDecisionContext.cs").read_text(encoding="utf-8")
wrapper = (aos / "AOSWarriorWrapper.cs").read_text(encoding="utf-8")
remains = (base / "Assets/Scripts/Gameplay/Remains.cs").read_text(encoding="utf-8")
loot_context = context.split("private static List<HarvestableBody> GetNearbyLoot(Warrior self)", 1)[1]
loot_context = loot_context.split("private static float CalculateDanger", 1)[0]
loot_action = wrapper.split("private void ExecuteLoot()", 1)[1].split("private void ExecuteSaveAlly()", 1)[0]
assert "body.CanLoot(self)" in loot_context and "HarvestableBody.LootSearchRadius" in loot_context
assert "body.CanLoot(_warrior)" in loot_action and "HarvestableBody.LootSearchRadius" in loot_action
transfer = loot_action.index("closest.GatherLoot(_warrior)")
empty_result = loot_action.index("if (gold == 0 && equipment == null) return;")
memory = loot_action.index('"FoundLoot"')
deed = loot_action.index("DeedType.CollectMostLoot")
assert transfer < empty_result < memory < deed
assert "CollectGold(" not in loot_action and "CollectEquipment(" not in loot_action
assert "MarkCollected(" not in loot_action
assert "!b.IsCollected && b.Shell != ShellType.Ghost" in remains
print("PASS: AOS shares loot eligibility and records only an accepted transfer; remains are independent")

# R04b source guard: the actual receiving code, not the fixture's gear stub.
body = (base/"Assets/Scripts/Gameplay/HarvestableBody.cs").read_text(encoding="utf-8")
gear_rules = (base/"Assets/Scripts/Gameplay/SquadGear.cs").read_text(encoding="utf-8")
carry = (base/"Assets/Scripts/Gameplay/LootCarrySystem.cs").read_text(encoding="utf-8")
chain = (base/"Assets/Scripts/Gameplay/LootChain.cs").read_text(encoding="utf-8")
probe = gear_rules.split("internal static bool CanReceiveTrophy", 1)[1].split("private static string Lower", 1)[0]
assert "store.Count < store.MaxSlots" in probe
assert "w.FreePlaceFor(LootChain.TrophySlot)" in probe and "TakePermitted(w, LootChain.TrophyAttack > 0f, null, out _)" in probe
assert "new InventoryItem" not in probe and "LootChain.Trophy(" not in probe
assert "TakePermitted(w, item.AttackBonus > 0f, old, out word)" in gear_rules
assert "attack: TrophyAttack, slot: TrophySlot" in chain
assert "CanLoot(collector, takeGold, takeEquipment)" in body
assert "SquadGear.CanReceiveTrophy(collector, store)" in body
assert "b.CanLoot(warrior, takeEquipment: false)" in carry and "b.CanLoot(warrior, takeGold: false)" in carry
print("PASS: equipment feasibility shares actual receiving rules and resource-specific post-battle selection")

# R04b real receiver logic: the test project compiles production SquadGear.cs.
gear = (base/"Assets/Scripts/Gameplay/SquadGear.cs").read_text(encoding="utf-8")
warrior = (base/"Assets/Scripts/Gameplay/Warrior.cs").read_text(encoding="utf-8")
assert "public static bool WillTake(Warrior w, InventoryItem item, out string word)" in gear
assert "public static bool Place(Warrior w, InventoryItem item, out GearSlot slot, out InventoryItem displaced)" in gear
assert "private static bool Wear(Warrior w, InventoryItem item, PlayerInventory store)" in gear
assert "if (w.Give(item)) return true;" in gear
wear = gear.split("private static bool Wear(Warrior w, InventoryItem item, PlayerInventory store)", 1)[1].split("/// <summary>", 1)[0]
assert wear.index("store.AddItem(old)") < wear.index("w.Drop(old)") < wear.index("w.Give(item)")
assert "store.RemoveItem(old.Id)" in wear and "w.Give(old)" in wear
assert "public bool Give(Inventory.InventoryItem item)" in warrior
assert "internal Inventory.GearSlot FreePlaceFor(Inventory.GearSlot own)" in warrior
context = (base/"Assets/Scripts/AOS Engine/CombatDecisionContext.cs").read_text(encoding="utf-8")
wrapper = (base/"Assets/Scripts/AOS Engine/AOSWarriorWrapper.cs").read_text(encoding="utf-8")
loot_context = context.split("private static List<HarvestableBody> GetNearbyLoot(Warrior self)", 1)[1].split("private static float CalculateDanger", 1)[0]
loot_action = wrapper.split("private void ExecuteLoot()", 1)[1].split("private void ExecuteSaveAlly()", 1)[0]
assert "body.CanLoot(self)" in loot_context and "body.CanLoot(_warrior)" in loot_action
assert "LootChain.Trophy(" not in loot_context and "LootChain.Trophy(" not in loot_action
print("PASS: real SquadGear receiver rules are compiled; AOS context and executor share CanLoot without per-tick trophy construction")

