"""Guard the actual Court onboarding copy and its manual shortcut contract.

Run from repository root: python -m unittest Tools.logic.test_court_choice_shortcuts
This is a source-linked regression guard, not a Unity UI test.
"""
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
DREAM = ROOT / "Assets/Scripts/Gameplay/DreamTutorialDirector.cs"
EN = ROOT / "Assets/Resources/Lang/en.txt"
SELECTION = ROOT / "Assets/Scripts/Gameplay/SelectionManager.cs"
CONTROLS = ROOT / "Assets/Scripts/Core/Controls.cs"
PAUSE = ROOT / "Assets/Scripts/UI/PauseMenu.cs"


class CourtChoiceShortcutCopyTests(unittest.TestCase):
    def test_review_uses_recorded_votes_and_both_shift_keys(self):
        selection = SELECTION.read_text(encoding="utf-8")
        self.assertIn("{ Act.Review, KeyCode.U }", CONTROLS.read_text(encoding="utf-8"))
        self.assertIn("Controls.Down(Sinbinder.Core.Act.Review) && !SoulCourt.Sitting", selection)
        self.assertIn('DreamTutorialDirector.StageName == "Finished"', selection)
        self.assertIn("bool showFullCourt = Input.GetKey(KeyCode.LeftShift)", selection)
        self.assertIn("Input.GetKey(KeyCode.RightShift)", selection)
        self.assertIn("brief: !showFullCourt", selection)
        self.assertIn("originalVotes: mind.LastDecisionBallot", selection)
        self.assertIn("force: true", selection)

    def test_automatic_court_setting_is_in_pause_menu(self):
        menu = PAUSE.read_text(encoding="utf-8")
        self.assertIn('Loc.T("Автоматический Суд души")', menu)
        self.assertIn("Core.Preferences.ToggleCourt();", menu)
        self.assertIn('msgid "Автоматический Суд души"\nmsgstr "Automatic Soul Court"',
                      EN.read_text(encoding="utf-8"))
        self.assertNotIn("OfferShortCourtPreview", DREAM.read_text(encoding="utf-8"))

    def test_only_a_completed_first_lesson_enables_brief_court(self):
        dream = DREAM.read_text(encoding="utf-8")
        judge = dream.split("private IEnumerator Judge(", 1)[1].split("_courtRunning = false;", 1)[0]
        self.assertIn("bool briefCourt = _courts > 0;", judge)
        self.assertIn("originalVotes: originalVotes, force: true", judge)
        self.assertNotIn("AOS.Decide(", judge)
        self.assertLess(judge.index("int completedBefore = SoulCourt.Completed;"),
                        judge.index("yield return SoulCourt.Convene("))
        self.assertRegex(judge, r"if \(SoulCourt.Completed > completedBefore\)\s*\{\s*_courts\+\+;")
        self.assertEqual(judge.count("_courts++"), 1)

    def test_old_misleading_copy_is_absent(self):
        self.assertNotIn("Не показывать автоматически (U — Суд вручную)",
                         DREAM.read_text(encoding="utf-8"))
        self.assertNotIn('msgstr "Do not show automatically (U: open Court manually)"',
                         EN.read_text(encoding="utf-8"))


if __name__ == "__main__":
    unittest.main()
