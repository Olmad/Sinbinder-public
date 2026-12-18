from pathlib import Path
r=Path(__file__).resolve().parents[2]
board=(r/"Assets/Scripts/Crypt/MissionBoard.cs").read_text(encoding="utf-8")
retelling=(r/"Assets/Scripts/Crypt/Retelling.cs").read_text(encoding="utf-8")
ui=(r/"Assets/Scripts/UI/MissionMapUI.cs").read_text(encoding="utf-8")
viewer=(r/"Assets/Scripts/UI/ExpeditionReplayViewer.cs").read_text(encoding="utf-8")
data=(r/"Assets/Scripts/Gameplay/ExpeditionReplayData.cs").read_text(encoding="utf-8")
assert 'for(int i=oldCount;i<combat.Record.Events.Count;i++)' in board
assert 'journey.EncounterTrace=nextTrace;' in board
assert 'journey.EncounterResolved=true;' in board
assert 'nextTrace.Append(ExpeditionReplayKind.CombatAction' in board
assert 'replay.Append(frame.Kind,frame.Actor,frame.Description,frame.Target,' in board
assert 'LastReplay = BuildReplay(' in board
assert 'SavedAutoExpedition outcome, List<string> survivors' in board
assert 'public static string Describe(BattleEvent ev)' in retelling
assert 'ExpeditionReplayViewer.Open(replay)' in ui
assert 'ExpeditionReplayArchive.Add(LastReplay)' in board
assert 'ExpeditionReplayArchive.History' in ui
assert 'private int _replayPage;' in ui
assert 'int last = history.Count - 1 - _replayPage*2;' in ui
save=(r/"Assets/Scripts/Core/SaveSystem.cs").read_text(encoding="utf-8")
assert 'save.ExpeditionReplays = Gameplay.ExpeditionReplayArchive.Snapshot()' in save
assert 'Gameplay.ExpeditionReplayArchive.Restore(save.ExpeditionReplays)' in save
assert 'ExpeditionReplays' in (r/"Assets/Scripts/Core/SaveGame.cs").read_text(encoding="utf-8")
assert 'public readonly List<ExpeditionReplayFrame>' not in data
assert 'ExpeditionReplayViewer.OwnsEscape' in ui
assert 'Time.unscaledDeltaTime' in viewer
# New saves with recorded AOS action identities use a 3D event display.
# Old saves must still use honest schematic fallback, not invented events.
archive=(r/"Assets/Scripts/Gameplay/ExpeditionReplayArchive.cs").read_text(encoding="utf-8")
stage=(r/"Assets/Scripts/UI/ExpeditionReplayStage3D.cs").read_text(encoding="utf-8")
assert 'Схематическая хронология' in viewer
assert 'Расстановка условная' in viewer
assert 'new ExpeditionReplayStage3D(data)' in viewer
assert 'string.IsNullOrEmpty(frame.ActionCode)' in viewer
assert 'frame.ActionCode == "Flee"' in stage
assert 'if (frame.TargetKilled)' in stage
assert 'ApplyPast(_data.Frames[i])' in stage
# A recorded escape hides a fighter in combat/loot, not at a separately
# confirmed homecoming. Do not infer any homecoming from display names.
home = stage.split("private void ApplyRecordedReturn()", 1)[1].split("private void RestoreFates()", 1)[0]
assert "member.Outcome != RecordedExpeditionReturn.Returned" in home
assert "_data.CrewMember(member.PersonId) != member" in home
assert "Find(\"\", member.RosterName)" in home
assert "figure.Friendly && figure.Escaped && !figure.Fallen" in home
assert stage.index("ApplyPast(_data.Frames[i])") < stage.index("ApplyRecordedReturn();") < stage.index("RestoreFates();")
assert "if (_data.Frames[index]?.Kind == ExpeditionReplayKind.Return)" in stage
assert 'frame.ActorId,frame.ActionCode' in board
assert 'ev.ActorId,ev.Action.ToString()' in board
assert 'ActorId = frame.ActorId' in archive
assert 'ActionCode = frame.ActionCode' in archive
assert 'AutoBattleResolver.Resolve(' not in stage
assert 'foreach(var frame in Frames) yield return frame' in data
assert 'Frames.Count' in viewer and 'GUI.BeginScrollView' in viewer
print("PASS: automatic mission replay retains all source events and opens timeline viewer")

assert 'if (!_running && _index >= _data.Frames.Count - 1) Seek(0);' in viewer
assert '_clock -= FrameSeconds;' in viewer
for key, command in (
    ('LeftArrow', 'Seek(_index - 1)'), ('RightArrow', 'Seek(_index + 1)'),
    ('PageUp', 'SeekCombat(-1)'), ('PageDown', 'SeekCombat(1)'),
    ('Home', 'Seek(0)'), ('End', 'Seek(_data.Frames.Count - 1)'), ('Space', 'TogglePlayback()'),
):
    assert f'Input.GetKeyDown(KeyCode.{key})) {command};' in viewer
assert 'frame.Kind == ExpeditionReplayKind.CombatAction' in viewer
assert '_stage?.Show(_index,' in viewer
print("PASS: 3D replay seeks recorded events and restarts completed playback")

# AOS decision != executed effect: a fighter who actually flees leaves the
# encounter, and a converted enemy must not take a turn for the old side.
resolver=(r/"Assets/Scripts/AOS Engine/AutoBattleResolver.cs").read_text(encoding="utf-8")
battle=(r/"Assets/Scripts/AOS Engine/BattleRecord.cs").read_text(encoding="utf-8")
expedition=(r/"Assets/Scripts/Gameplay/Expedition.cs").read_text(encoding="utf-8")
assert 'public bool Resolved;' in battle
assert 'evt.Resolved = allies.Remove(warrior);' in resolver
assert 'if(_enemies.Contains(enemy) && !enemy.IsDead)' in resolver
assert 'if(_squad.Contains(warrior) && !warrior.IsDead)' in resolver
assert 'evt.Resolved=true;' in resolver
assert 'case ActionType.Flee:' in retelling
assert 'return ev.Resolved' in retelling
assert 'case ActionType.BribeEnemy:' in retelling
assert 'case ActionType.Loot:' in retelling
assert 'case ActionType.SaveAlly:' in retelling
assert 'private readonly List<Warrior> _originalSquad' in expedition
assert 'i=0;i<_originalSquad.Count;i++' in expedition
assert 'AutoBattleResolver.SquadGold=0;' in expedition
assert 'AutoBattleResolver.SquadGold=previousGold;' in expedition
assert 'var w=Summon(_holder,member,relations);' in expedition
print("PASS: AOS retreat/bribe effects and expedition outcomes are distinguished from intent")

# Round number is the genuine AOS turn, not fabricated spatial timing.
resolver=(r/"Assets/Scripts/AOS Engine/AutoBattleResolver.cs").read_text(encoding="utf-8")
battle=(r/"Assets/Scripts/AOS Engine/BattleRecord.cs").read_text(encoding="utf-8")
assert "public int Round;" in battle and "Round = round" in resolver
assert "public int Round;" in data
assert "ev.HealDealt,ev.Round,ev.TargetName,true," in board and "ev.Resolved,ev.TargetKilled" in board
assert "frame.Damage,frame.Healing,frame.Round" in board
assert "Round = frame.Round" in archive
assert 'Loc.F("Ход AOS: {0}",frame.Round)' in viewer
assert 'frame.Round>0' in viewer
locale=(r/"Assets/Resources/Lang/en.txt").read_text(encoding="utf-8")
assert locale.count('msgid "Ход AOS: {0}"') == 1
assert 'msgstr "AOS turn: {0}"' in locale
print("PASS: factual AOS round provenance retained through save and replay")

# An AOS BattleEvent's attempted attack power is not the actual HP removed.
# Replay remembers source GUID AND human-readable target, the actual HP loss
# after protection, execution status and a genuinely observed killing blow.
facts=(r/"Assets/Scripts/Gameplay/ExpeditionCombatFacts.cs").read_text(encoding="utf-8")
assert "public string TargetName;" in battle
assert "public bool TargetKilled;" in battle
assert "public float TargetHealthAfter;" in battle
assert "float before=target.HP;" in resolver
assert "target.TakeDamage(warrior.Attack);" in resolver
assert "ExpeditionCombatFacts.ActualDamage(before,target.HP)" in resolver
assert "ExpeditionCombatFacts.ActualHealing(before,ally.HP)" in resolver
assert "evt.TargetName=target.DisplayName;" in resolver
assert "evt.TargetKilled=wasAlive && target.IsDead;" in resolver
assert "Math.Max(0f, beforeHp-afterHp)" in facts
assert "Math.Max(0f, afterHp-beforeHp)" in facts
assert "ev.Round,ev.TargetName,true," in board and "ev.Resolved,ev.TargetKilled" in board
assert "frame.TargetName,frame.HasOutcome,frame.Resolved" in board
assert "public bool HasOutcome;" in data
assert "public bool TargetKilled;" in data
assert "public float TargetHealthAfter;" in data
assert "TargetName = frame.TargetName" in archive
assert "HasOutcome = frame.HasOutcome" in archive
assert "TargetKilled = frame.TargetKilled" in archive
assert "ObservedEffect(frame)" in viewer
assert "if(frame.TargetKilled)" in viewer
assert "frame.HasOutcome" in viewer
assert "ev.DamageDealt.ToString" in retelling
assert "ev.HealDealt.ToString" in retelling
print("PASS: actual HP deltas, target names and killing blows persisted through AOS and replay")

# When a traveller reaches its destination, the saved real battle frames
# are appended after each AOS turn. On load the previous round's events are
# kept exactly once, then only next-round events are added.
assert "private bool AdvanceEncounterRound(SavedAutoExpedition journey)" in board
assert "int oldCount=journey.BattleCheckpoint.Record.Events.Count;" in board
assert "journey.EncounterTrace.Frames.Count!=oldCount" in board
assert "var nextTrace=CopyTrace(journey.EncounterTrace);" in board
assert "for(int i=oldCount;i<combat.Record.Events.Count;i++)" in board
assert "nextTrace.Append(ExpeditionReplayKind.CombatAction" in board
assert "journey.EncounterTrace=nextTrace;" in board
assert "CommitFight(journey,combat.Outcome(),chosen,true);" in board
print("PASS: replay append-only real combat round boundary with no duplicated old events")

# The viewer is modal even though it renders via IMGUI over the uGUI mission map.
# Escape must be consumed by the viewer in either Update order; map callbacks must
# not dispatch, spend, or advance a journey through the overlay or closing frame.
pause_menu=(r/"Assets/Scripts/UI/PauseMenu.cs").read_text(encoding="utf-8")
open_viewer=viewer.split("public static void Open(",1)[1].split("private ExpeditionReplayData",1)[0]
close_viewer=viewer.split("private void Close()",1)[1].split("private void OnGUI()",1)[0]
assert "if (OwnsEscape) return;" in open_viewer, "stacking replay viewers can release the new viewer's pause"
assert "Destroy(_open.gameObject)" not in open_viewer
assert "IsOpen || Time.frameCount == _closedFrame" in viewer
assert close_viewer.index("_closedFrame = Time.frameCount;") < close_viewer.index("_open = null;")
assert "ExpeditionReplayViewer.OwnsEscape) return;" in pause_menu
assert ui.count("button.onClick.AddListener(") == ui.count(
    "button.onClick.AddListener(() => { if (!ExpeditionReplayViewer.BlocksMapClick)"), "all map controls must respect the replay and its pointer-release fence"
assert "_waitingForMapMouseUp = Input.GetMouseButton(0);" in close_viewer
assert "if (OwnsEscape) return true;" in viewer
assert "if (Input.GetMouseButtonUp(0)) _mapMouseUpFrame = Time.frameCount;" in viewer
assert "return _waitingForMapMouseUp || Time.frameCount == _mapMouseUpFrame;" in viewer
assert "if (Input.GetKeyDown(KeyCode.Escape)) Back();" in ui
assert "else if (ExpeditionReplayViewer.BlocksMapClick) return;" in ui
assert "pause.Stamp == _pauseStamp && !pause.Halted" in viewer
print("PASS: replay owns its closing input without replacing or unpausing another modal")

# Pointer-only players can reach a recorded ending. Long narration remains available
# and scroll from a previous event cannot hide the start of the next event.
assert '34f),">|"))' in viewer and 'Seek(_data.Frames.Count - 1);' in viewer
assert "GUI.BeginScrollView(detailsRect, _detailsScroll" in viewer
assert "frame.Description + ObservedEffect(frame)" in viewer
assert viewer.count("_detailsScroll = Vector2.zero;") == 2
print("PASS: replay exposes recorded outcomes and mouse navigation to the final event")
