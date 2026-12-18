"""Source-linked save-mode integration checks (not a Unity scene run).

Actual rule transitions: dotnet run --project Tools/bench -- --commitment
"""
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2] / "Assets/Scripts"


def source(relative):
    return (ROOT / relative).read_text(encoding="utf-8")


class SavedCommitmentWiring(unittest.TestCase):
    def test_scene_awake_only_seeds_defaults(self):
        settings = source("Core/GameModeSettings.cs")
        awake = settings.split("void Awake()", 1)[1].split("public void Choose(", 1)[0]
        self.assertIn("_remember && Sinbinder.Core.Prefs.HasKey(Key)", awake)
        self.assertIn("Commitment.ApplySceneDefault(wanted);", awake)
        self.assertNotIn("Commitment.Set(", awake)
        self.assertNotIn("Prefs.SetInt(", awake)
        self.assertIn("Commitment.Describe(Commitment.On)", awake)

    def test_continue_validates_then_selects_saved_mode_before_loading(self):
        panel = source("UI/StartPanel.cs")
        self.assertIn("if (!SaveSystem.ReturnTo(save))", panel.split("private void Continue(", 1)[1])
        system = source("Core/SaveSystem.cs")
        transition = system.split("public static bool ReturnTo(", 1)[1].split("private static bool CryptSquadChanged", 1)[0]
        # Pending loads cannot mutate the live game until Unity accepts the request.
        sequence = [
            "if (!ValidateRestore(save, keepScene: false)) return false;",
            "operation = SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);",
            "if (operation == null)", "operation.allowSceneActivation = false;",
            "RestoreValidated(save, keepScene: false);", "operation.allowSceneActivation = true;",
        ]
        steps = [transition.index(step) for step in sequence]
        self.assertEqual(steps, sorted(steps))
        self.assertIn("if (!Restore(save)) return false;", transition)
        same = system.split("public static bool Restore(SaveGame save)", 1)[1].split(
            "private static bool ValidateRestore(", 1)[0]
        self.assertLess(same.index("if (!ValidateRestore(save, keepScene: true)) return false;"),
                        same.index("RestoreValidated(save, keepScene: true);"))
        validation, restore = system.split("private static bool ValidateRestore(", 1)[1].split(
            "private static void RestoreValidated(", 1)
        self.assertIn("if (save.Version != SaveGame.Current)", validation)
        restore = restore.split("private static HashSet<string> EmotionOwners", 1)[0]
        self.assertIn("Commitment.Set(save.Commitment);", restore)
        self.assertNotIn("Prefs.SetInt(", restore)

    def test_new_game_promotes_choice_but_only_remembers_it_if_enabled(self):
        panel = source("UI/StartPanel.cs")
        self.assertIn("mode.Choose(commitment);", panel)
        self.assertIn("else Commitment.Set(commitment);", panel)
        settings = source("Core/GameModeSettings.cs")
        choose = settings.split("public void Choose(bool commitment)", 1)[1]
        self.assertLess(choose.index("Commitment.Set(commitment);"), choose.index("if (!_remember) return;"))
        self.assertLess(choose.index("if (!_remember) return;"), choose.index("Prefs.SetInt("))

    def test_only_new_play_session_resets_mode_authority(self):
        settings = source("Core/GameModeSettings.cs")
        self.assertRegex(settings, r"\[RuntimeInitializeOnLoadMethod\(RuntimeInitializeLoadType\.SubsystemRegistration\)\]\s*private static void ResetRun\(\) => Commitment\.Reset\(\);")
        self.assertEqual(settings.count("Commitment.Reset()"), 1)


if __name__ == "__main__":
    unittest.main()
