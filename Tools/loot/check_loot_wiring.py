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
harvestable = (base/"Assets/Scripts/Gameplay/HarvestableBody.cs").read_text(encoding="utf-8")
carry = (base/"Assets/Scripts/Gameplay/LootCarrySystem.cs").read_text(encoding="utf-8")
chain = (base/"Assets/Scripts/Gameplay/LootChain.cs").read_text(encoding="utf-8")
assert "private bool _lootCollected;" in harvestable
assert "internal bool HasLoot => !_lootCollected" in harvestable
assert "internal bool CanCarryRemains => IsOnCurrentMap && !_collected && !_gatheringLoot;" in harvestable
assert "if (_lootCollected || _gatheringLoot) return 0;" in harvestable
assert "if (_lootCollected || _gatheringLoot || !_hasEquipment) return null;" in harvestable
assert "internal void MarkBodyCarried()" in harvestable
assert "body.MarkBodyCarried();" in carry and "anyBody.MarkBodyCarried();" in carry
assert "body.MarkCollected()" not in carry and "anyBody.MarkCollected()" not in carry
assert "(!b.IsCollected || b.HasLoot)" in chain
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
assert 'save.HarvestableBodies = Gameplay.HarvestableBody.SnapshotWorldBodies();' in save
assert 'Gameplay.HarvestableBody.RestoreWorldBodies(save.HarvestableBodies);' in save
assert 'Gameplay.HarvestableBody.SetActiveMapKey(scene.name);' in save
assert 'public List<Gameplay.SavedHarvestableBody> HarvestableBodies' in save_type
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
gluttony = (base / "Assets/Scripts/Gameplay/GluttonySkills.cs").read_text(encoding="utf-8")
combat = (base / "Assets/Scripts/Gameplay/CombatManager.cs").read_text(encoding="utf-8")
soul_manager = (base / "Assets/Scripts/Gameplay/SoulManager.cs").read_text(encoding="utf-8")
assert "public List<HarvestableBody> Bodies = new();" in carry
assert "loot.Bodies.Add(body);" in carry and "loot.Bodies.Add(anyBody);" in carry
devour = gluttony.split("IEnumerator DevourRoutine()", 1)[1].split("IEnumerator VomitRoutine()", 1)[0]
assert "body.MarkCollected();" in devour
assert "Destroy(body.gameObject);" in devour
assert "b.MarkCollected();" in remains
assert "OnAnyDeath.GetInvocationList()" in combat
assert "CombatManager.Instance.OnAnyDeath += OnAnyDeath" in soul_manager
assert "StartSoulFade(killed.Warrior, killed.transform.position);" in soul_manager
assert "MarkWorldBody(PersonalExpedition.CurrentMapKey)" in combat
assert "SceneManager.activeSceneChanged += ActiveSceneChanged" in combat
assert "ReplaceWorldBodies(HarvestableBody.WorldBodiesSnapshot())" in combat
assert "SetActiveMapKey(PersonalExpedition.CurrentMapKey)" in combat
assert "public string Name;" in harvestable
assert "Name = body.gameObject.name" in harvestable
assert 'gameObject.name = string.IsNullOrEmpty(record.Name) ? "Body_" + record.Id : record.Name;' in harvestable
assert "public string MapKey;" in harvestable
assert "b.IsOnCurrentMap" in remains
assert "body.IsOnCurrentMap" in gluttony
assert "internal bool IsOnCurrentMap" in harvestable
assert "DontDestroyOnLoad(gameObject)" in harvestable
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
