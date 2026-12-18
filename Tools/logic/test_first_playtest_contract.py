"""Source contracts for the first-playtest patch; not a substitute for a Unity run."""
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[2]

def read(path):
    return (ROOT / path).read_text(encoding="utf-8-sig")


class FirstPlaytestContract(unittest.TestCase):
    def test_opening_choice_owns_save_inputs_before_the_first_key_poll(self):
        # These components stay enabled even when the startup choice pauses the camp.
        for component in ("QuickSave", "SaveSlotsPanel"):
            with self.subTest(component=component):
                src = read(f"Assets/Scripts/UI/{component}.cs")
                code = re.sub(r"//[^\n]*", "", src)
                self.assertRegex(code, r"void\s+Update\(\)\s*\{\s*if\s*\(StartPanel\.OwnsSaveShortcuts\)\s*return;")
        start = read("Assets/Scripts/UI/StartPanel.cs")
        self.assertRegex(start, r"OwnsSaveShortcuts\s*=>\s*Waiting\s*\|\|\s*Time\.frameCount\s*==\s*_lastChoiceFrame\s*;")
        self.assertRegex(start, r"if\s*\(Waiting\)\s*_lastChoiceFrame\s*=\s*Time\.frameCount;\s*Waiting\s*=\s*false;")
        self.assertRegex(start, r"private static int _lastChoiceFrame\s*=\s*-1;")

    def test_failed_continue_leaves_opening_choice_in_control(self):
        start = read("Assets/Scripts/UI/StartPanel.cs")
        body = start.split("private void Continue(string slot)", 1)[1].split("private void Draw()", 1)[0]
        self.assertRegex(body, r"if\s*\(!SaveSystem\.ReturnTo\(save\)\)\s*\{[^{}]*?return;\s*\}\s*Hide\(\);")
        self.assertIn("if (_asked) { Hide(); return; }", start)  # non-choice scene startup must not claim a frame

    def test_camp_hint_teaches_the_input_not_a_promised_outcome(self):
        source = read("Assets/Scripts/UI/CommandHintUI.cs")
        locale = read("Assets/Resources/Lang/en.txt")
        self.assertNotIn("он пойдёт туда.", re.search(r"string Line\s*=\s*(.*?);", source, re.S)[1])
        ru = "Выберите воина и нажмите ПКМ по земле, чтобы приказать идти. Воин может отказаться."
        en = "Click a warrior, then right-click the ground to order a move. The warrior may refuse."
        self.assertIn('Loc.N("' + ru + '")', source)
        self.assertEqual(1, locale.count('msgid "' + ru + '"'))
        self.assertIn('msgid "' + ru + '"\nmsgstr "' + en + '"', locale)
        # The correction must not leak into dream/opening/first-person timing.
        self.assertIn("Gameplay.DreamTutorialDirector.Instance == null", source)
        self.assertIn("if (Ordered) { Hide(); return; }", source)

    def test_camp_command_hint_remembers_movement_after_switching_to_tactical_view(self):
        command = read("Assets/Scripts/UI/CommandHintUI.cs")
        movement = read("Assets/Scripts/UI/MovementHintUI.cs")
        update = command.split("void Update()", 1)[1].split("private static bool FirstPerson()", 1)[0]
        gate = "if (!MovementHintUI.Shown && !MovementHintUI.HasMoved) return;"
        self.assertIn(gate, update)
        self.assertLess(update.index("if (!fit) return;"), update.index(gate))
        self.assertLess(update.index(gate), update.index("_waited += Time.deltaTime;"))
        self.assertNotIn("walk.Walking", command)
        moved = movement.split("if (went >= _moved)", 1)[1].split("// Пошёл", 1)[0]
        for condition in ("_eye == player.transform", "!Gameplay.OpeningReveal.Busy",
                          "Gameplay.DreamTutorialDirector.Instance == null", "Letterbox.Instance.Covering"):
            self.assertIn(condition, moved)
        self.assertIn("HasMoved = true;", moved)
        reset = movement.split("public static void Forget()", 1)[1].split("private Transform", 1)[0]
        self.assertIn("HasMoved = false;", reset)

    def test_fallback_is_recorded_before_issuing_not_after_a_possible_callback(self):
        source = read("Assets/Scripts/Gameplay/DreamTutorialDirector.cs")
        warrior = read("Assets/Scripts/Gameplay/Warrior.cs")
        move = warrior.split("public void IssueCommand(", 1)[1].split("public void ", 1)[0]
        self.assertLess(move.index("unchecked { CommandRevision++; }"), move.index("Favor.Issued("))
        for route, kind in (("bridge", "Move"), ("chase", "Attack")):
            with self.subTest(route=route):
                self.assertEqual(1, source.count(f'_{route}FallbackRevision = null;'))
                self.assertRegex(source, rf"_{route}FallbackRevision = unchecked\(_zombie\.CommandRevision \+ 1u\);\s+"
                                         rf"_zombie\.IssueCommand\(CommandKind\.{kind}\b")

    def test_logs_associate_the_correct_route_and_exact_revision_without_claiming_player_input(self):
        source = read("Assets/Scripts/Gameplay/DreamTutorialDirector.cs")
        known = {"bridge": "LeverOrderedSinceMark", "chase": "ChaseOrderedSinceMark"}
        for route, predicate in known.items():
            with self.subTest(route=route):
                expected = rf'if \({predicate}\(\)\)\s*\{{[^{{}}]*?_decisionOrderRevision = _zombie\.CommandRevision;\s+'
                expected += rf'TraceFirstFive\("court_order_detected route={route} source="\s+'
                expected += rf'\+ \(_{route}FallbackRevision == _decisionOrderRevision \? "tutorial_fallback" : "not_tutorial_fallback"\)\s+'
                expected += r'\+ " revision=" \+ _decisionOrderRevision\);'
                self.assertRegex(source, expected)
        self.assertEqual(source.count('TraceFirstFive("court_order_detected route='), 2)
        self.assertIn('TraceFirstFive("first_verdict action="', source)

    def test_fallen_ring_and_task_agree_on_collect_select_and_raise(self):
        source = read("Assets/Scripts/Gameplay/DreamTutorialDirector.cs")
        self.assertIn("words) FallenPrompt()", source)
        prompt = source.split("words) FallenPrompt()", 1)[1].split("words) JarsPrompt()", 1)[0]
        self.assertRegex(prompt, r'if \(FindJar\(\) < 0\)\s+return \(Loc.T\("[^"]+"\), "E",')
        self.assertRegex(prompt, r'if \(HeldJar\(\) < 0\)\s+return \(Loc.T\("[^"]+"\), "J",')
        self.assertRegex(prompt, r'return \(Loc.T\("Верните душу в тело \(R\)"\), "R",')
        self.assertIn("var prompt = FallenPrompt(); return (prompt.key, prompt.words);", source)
        self.assertIn("_stage == Stage.Fallen ? FallenPrompt() : JarsPrompt()", source)

    def test_shrine_prompt_tracks_current_jar_selection_not_a_previous_step(self):
        source = read("Assets/Scripts/Gameplay/DreamTutorialDirector.cs")
        self.assertIn("words) JarsPrompt()", source)
        prompt = source.split("words) JarsPrompt()", 1)[1].split("words) SealPrompt()", 1)[0]
        self.assertIn('Loc.T("Подойдите к камню с банками"), null, null', prompt)
        self.assertRegex(prompt, r'if \(Satchel.Selected != _jarIndex\)\s+return \(Loc.T\("[^"]+"\), "J",')
        self.assertRegex(prompt, r'return \(Loc.T\("Возьмите банку в руку \(R\)"\), "R",')
        self.assertNotIn("(E, J, R)", source)
        en = read("Assets/Resources/Lang/en.txt")
        for line in ("Подойдите к камню с банками", "Выберите найденную банку (J)",
                     "Возьмите банку в руку (R)", "Выберите банку с нужной душой в суме."):
            self.assertEqual(1, en.count('msgid "' + line + '"'))

    def test_gate_key_and_marker_follow_the_same_reach_as_the_action(self):
        source = read("Assets/Scripts/Gameplay/DreamTutorialDirector.cs")
        self.assertIn("private static bool InGateReach(Vector3 at)", source)
        self.assertIn("DreamRoad.NearGate(at) || OnSeal(at, DreamRoad.LordSealAt)", source)
        self.assertIn("if (!InGateReach(_hero.transform.position)) break;", source)
        prompt = source.split("words) SealPrompt()", 1)[1].split("string SealNeedLine(", 1)[0]
        self.assertRegex(prompt, r'(?s)if \(_sealsOpen\).*?InGateReach\(_hero.transform.position\).*?'
                                  r'"F".*?Loc.T\("Подойдите к воротам склепа"\), null, null')
        marker = source.split("private void PlaceNow()", 1)[1].split("private void Place(", 1)[0]
        self.assertRegex(marker, r'(?s)case Stage.Return:.*?_sealsOpen\s*\? InGateReach\(')
        self.assertIn("_sealsOpen ? 0f : 6f", marker)

    def test_fallen_guard_fallback_does_not_show_an_out_of_range_key(self):
        source = read("Assets/Scripts/Gameplay/DreamTutorialDirector.cs")
        prompt = source.split("words) SealPrompt()", 1)[1].split("string SealNeedLine(", 1)[0]
        self.assertIn("bool nearGuard = NearFallen(_hero.transform.position) != null;", prompt)
        self.assertRegex(prompt, r'(?s)if \(_raiseOffered && !AnyRaisedAlive\(\).*?return nearGuard'
                                  r'.*?"E".*?Loc.T\("Подойдите к павшему стражу"\), null, null')
        self.assertIn("var near = NearFallen(me);", source)
        en = read("Assets/Resources/Lang/en.txt")
        self.assertIn('msgstr "Approach the crypt gate"', en)
        self.assertIn('msgstr "Approach a fallen guard"', en)


if __name__ == "__main__":
    unittest.main()
