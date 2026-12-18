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


if __name__ == "__main__":
    unittest.main()
