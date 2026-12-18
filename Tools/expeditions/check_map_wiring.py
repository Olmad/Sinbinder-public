from pathlib import Path
root=Path(__file__).resolve().parents[2]
def src(path): return (root/path).read_text(encoding="utf-8")
p=src("Assets/Scripts/Gameplay/PersonalExpedition.cs")
m=src("Assets/Scripts/Gameplay/ExpeditionMapBuilder.cs")
ui=src("Assets/Scripts/UI/MissionMapUI.cs")
bag=src("Assets/Scripts/Gameplay/FallenBag.cs")
save=src("Assets/Scripts/Core/SaveSystem.cs")
s=src("Assets/Scripts/Core/SaveGame.cs")
board=src("Assets/Scripts/Crypt/MissionBoard.cs")
# A resolved peaceful caravan must not spawn its wagons on re-entry.
# Assert the actual state predicate and the builder's selective removal,
# not the obsolete single-argument spelling.
assert (
    "ExpeditionMapBuilder.Build(plan, "
    "plan.Kind == ExpeditionMapKind.SaltRoad && visit._state.CaravanPassed)"
) in " ".join(p.split())
assert "Build(ExpeditionMapPlan plan, bool caravanGone = false)" in m
assert "if (caravanGone && p.Kind == ExpeditionPropKind.Wagon)" in m
assert "new GameObject" in m and "surface.BuildNavMesh()" in m
assert "NavMesh.SamplePosition(entrance, out _, 3f, NavMesh.AllAreas)" in m
assert "surface.RemoveData();" in m
assert "if (NavMesh.SamplePosition(point, out var safe, 3f, NavMesh.AllAreas))" in p
assert "WarriorRig.Attach(go)" in p and "sceneSetup?.SetupWarrior(go)" in p
assert "ExpeditionMapPlan.ForName(mission.Name)" in p
# Personal caravan junction must persist a non-loot peaceful result and
# never award the wagon cargo after the encounter has been resolved.
assert "public bool CaravanPassed;" in p
assert "CaravanPassed=state.CaravanPassed" in p
assert "_state.CaravanPassed=true;" in p
assert "_state.CargoTaken=true;" in p
assert "_state.EnemiesRemaining=0;" in p
assert "_state.CaravanAssaulted=true;" in p
assert "CaravanAssaulted=state.CaravanAssaulted" in p
assert "private void OpenCaravanChoice()" in p
# 26.11 (автор: «выбор во время диалога, как в Ведьмаке 3»): окно с двумя кнопками заменено
# разговором со старшим охраны (CaravanStories): решение — ответом, исход — когда разговор закрыт.
assert "private void EndTalk()" in p and "private void LetCaravanGo(int coins)" in p
assert "UI.TalkView.Show(" in p and "CaravanStories.Get(" in p
depart = p.split("private void LetCaravanGo(int coins)", 1)[1].split("private bool TryAcceptCaravanSilver", 1)[0]
collect = p.split("private void CollectObjective()", 1)[1].split("private void Announce", 1)[0]
assert (
    depart.index("!TryAcceptCaravanSilver(coins,out purse)) return;")
    < depart.index("_state.CaravanPassed=true;")
    < depart.index("purse.NotifyInventoryChanged();")
)
assert (
    collect.index("!TryAcceptCaravanSilver(coins,out var inventory)) return;")
    < collect.index("_state.CargoTaken=true;")
    < collect.index("inventory.NotifyInventoryChanged();")
)
# The caravan is a PLAYABLE choice, not a fake two-button dialogue
# while hostile guards are already attacking the player. A returning hunter
# has a separate reason to be hostile, even on a peaceful caravan route.
assert "bool hunter=was!=null && was.Reason==Survivors.Hunt;" in p
assert (
    "Team disposition=!hunter && _plan.Kind==ExpeditionMapKind.SaltRoad && "
    "!_state.CaravanAssaulted && !_state.CaravanPassed ? Team.Neutral : Team.Enemy;"
) in " ".join(p.split())
assert "w.Initialize(soul,shell,relations,false,disposition," in p
assert "private void ProvokeCaravan()" in p
assert "visit._state.EnemiesRemaining<mission.Guards" in p
assert "Вы напали на обоз: охрана теперь враждебна" in p
assert "Охрана не нападёт первой" in p
assert "guard.Team=Team.Enemy;" in p
assert "CombatManager.Instance.UpdateTeam(body,Team.Enemy);" in p
assert "public static void OnGuardAttacked(Warrior victim, GameObject attacker)" in p
assert "attacker.GetComponentInParent<Warrior>()" in p
damage=src("Assets/Scripts/Gameplay/Damageable.cs")
combat=src("Assets/Scripts/Gameplay/CombatManager.cs")
assert "PersonalExpedition.OnGuardAttacked(_warrior,attacker);" in damage
assert "else RegisterEnemyUnit(unit);" in combat
assert "public void RegisterEnemyUnit(Damageable unit) => Register(unit, _enemyUnits);" in combat
assert "_state.CaravanPassed=true;" in p and "_state.CaravanAssaulted=true;" in p
assert "expedition.OpenCaravanChoice" in p
assert "(_state.CargoTaken && !_state.CaravanPassed)" in p
assert "if(_state.CaravanPassed)" in p
assert "if (!expedition.CaravanObjectiveGone && Dist(" in p
assert "CaravanObjectiveGone ? Loc.T(\"Следуйте к бирюзовому огню" in p
assert "После победы исследуйте отмеченную цель." in p
assert "PersonalExpedition.Enter(_chosen" in ui
assert "viewport.gameObject.AddComponent<RectMask2D>()" in ui
assert "_missionScroll = viewport.gameObject.AddComponent<ScrollRect>()" in ui
assert "_rows.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, required)" in ui
assert "_missionScroll.verticalNormalizedPosition = 1f" in ui
gear=src("Assets/Scripts/UI/GearPanel.cs")
assert "PersonalExpedition.OfferInteractions(Offer);" in gear
assert "public static void OfferInteractions(" in p
assert "FallenBag.Near()" not in p
assert "Input.GetKeyDown(KeyCode.F)" not in p
# At the exit no second key reader or misleading proximity-only HUD is allowed.
# Aiming at a reachable thing still wins; a fallback to the sign keeps the
# existing sit/put-down actions and the one authoritative F selector.
best = gear.split("private static bool Best", 1)[1].split("private const float PromptFloor", 1)[0]
at_gate = p.split("internal static bool TryGetNearbyReturn", 1)[1].split("public static void OfferInteractions", 1)[0]
assert "private bool NearGate => Dist(SinbinderPlayer.Where,Gate)<4f;" in p
assert "!expedition.NearGate" in at_gate and "action = expedition.Exit;" in at_gate
assert "TryGetNearbyReturn(out var returnPrompt, out var leave)" in p
fallback = best.split("if (Targets.Count == 0)", 1)[1].split("best = Targets[0];", 1)[0]
assert fallback.index("LogSeat.Rise") < fallback.index("RecordHands.PutDown") < fallback.index("TryGetNearbyReturn")
assert "target.Act();" in gear and "string prompt=NearGate ? \"\"" in p
availability = ui.split("private bool CanGo(Mission m)", 1)[1].split("private void ShowCard", 1)[0]
assert (
    "bool personalPossible = ExpeditionMapPlan.ForName(m.Name) != null && "
    "SinbinderPlayer.Exists && !SinbinderPlayer.Instance.IsDead; "
    "return _board.Ready() > 0 || personalPossible;"
) in " ".join(availability.split())
assert 'bool can = CanGo(m);' in ui and '(Loc.T("Продолжить"), can, () => PickCommander(m))' in ui
assert "SquadRoster.CanGo(member)" in p
assert "seen.Count + 1 > Mathf.Max(1, mission.Squad)" in p
assert "Экспедиция" in p and "Exit()" in p
assert "PersonalExpedition.CurrentMapKey" in bag
assert "_active.Exit(commitResult:false)" in p
assert "if (commitResult)" in p
assert "private void Exit(bool commitResult)" in p
assert "if (commitResult && _state != null)" in p
assert "Gameplay.PersonalExpedition.BeforeSaveOrLoad()" in save
assert "Gameplay.PersonalExpedition.RestoreProgress(save.PersonalExpeditions)" in save
assert "public List<Sinbinder.Gameplay.SavedPersonalExpedition> PersonalExpeditions" in s
assert "public void RecordPersonal(Mission mission" in board
assert 'GameObject.CreatePrimitive(type)' in m
# Commander advice must start from live friendly bodies, count the correct identity
# only, and never substitute a same-name actor. CPU scenarios live in BoardShimTests.
chooser = ui.split("private void PickCommander(Mission mission)", 1)[1].split("private void LeadPersonal", 1)[0]
assert "new List<Warrior>(MissionBoard.Squad())" in chooser
assert "_board.CommanderForecastBody(member, present)" in chooser
assert 'body != null ? TemperamentPredictor.Describe(body) : ""' in chooser
assert "Foretell(name)" not in chooser

# Map copy and click routing must agree, even for an old phase-1 save
# whose mission has no junction. A new chapel journey never enters phase 1.
journey_rows = ui.split("foreach (var journey in MissionBoard.Journeys)", 1)[1].split("// Wounds", 1)[0]
pick = ui.split("private void PickJourneyDecision", 1)[1].split("private void Send", 1)[0]
assert "journey.Phase==1 && JourneyJunction(journey.MissionName)!=Junction.None" in journey_rows, "Advice copy must depend on a real junction"
assert "var junction=JourneyJunction(pending.MissionName);" in pick
assert "if(junction==Junction.None)" in pick
assert "_board.OfferJourneyOrder(commanderId,null);" in pick
assert "JunctionCatalog.Options(junction)" in pick
assert "journey.CombatBlocked ? null" in journey_rows and "_board.RecallJourney(commanderId)" in journey_rows
offer = board.split("public bool OfferJourneyOrder", 1)[1].split("journey.Phase=2;", 1)[0]
assert "LastReport=offer.HasValue" in offer, "No advice must not be reported as given"
locale=src("Assets/Resources/Lang/en.txt")
for source, phrase, translation in (
    (journey_rows, "Ожидает решения старшего", "Waiting for the leader's decision"),
    (journey_rows, "Старший решит сам через {0} сек. Нажмите, чтобы не ждать.", "The leader will decide alone in {0} s. Click to skip the wait."),
    (journey_rows, "Старший решит сам через {0} сек. Нажмите, чтобы дать совет.", "The leader will decide alone in {0} s. Click to give advice."),
    (offer, "Отряд «{0}» начал AOS-столкновение. Старший решает сам, без совета.", "Squad “{0}” has started an AOS clash. The leader decides without advice."),
):
    assert phrase in source
    assert f'msgid "{phrase}"\nmsgstr "{translation}"' in locale
print("PASS: two real navigable personal maps, AOS enemies, virtual bag map, UI and saves wired")
