"""Source-linked check of the crypt wage save round-trip; not a Unity run."""
from pathlib import Path
import unittest


ROOT = Path(__file__).resolve().parents[2] / "Assets/Scripts"


def read(path):
    return (ROOT / path).read_text(encoding="utf-8")


class RaidWagesContinueTests(unittest.TestCase):
    def test_committed_pay_debits_once_then_saves_round_and_live_debt(self):
        gear = read("Gameplay/SquadGear.cs").split("public static bool PayDebt(", 1)[1]
        self.assertLess(gear.index("purse.SpendGold(wage)"), gear.index("UI.SalaryPanelUI.Settle(w);"))
        save = read("Core/SaveSystem.cs")
        self.assertIn("save.RaidPay = UI.SalaryPanelUI.CaptureRaidPay();", save)
        self.assertIn("captureRaidPay: save.RaidPay != null", save)
        roster = read("Gameplay/SquadRoster.cs").split("internal static IEnumerable<Member> SaveSnapshot(", 1)[1]
        self.assertIn("else if (captureRaidPay)", roster)
        self.assertIn("member.Loyalty = warrior.Loyalty;", roster.split("internal static void SyncEquipment", 1)[0])
        self.assertIn("member.UnpaidMissions = warrior.UnpaidMissions;", roster.split("internal static void SyncEquipment", 1)[0])

    def test_continue_restores_answer_before_opening_the_prompt(self):
        start = read("UI/StartPanel.cs")
        self.assertIn("if (!SaveSystem.ReturnTo(save))", start)
        save = read("Core/SaveSystem.cs")
        arrival = save.split("private static void Arrived(", 1)[1].split("private static void MarkCheckpoint", 1)[0]
        self.assertLess(arrival.index("UI.SalaryPanelUI.RestoreRaidPayOnArrival(restored.RaidPay);"),
                        arrival.index("MarkCheckpoint(scene.name, scene, captureLiveEquipment: false);"))
        ui = read("UI/SalaryPanelUI.cs")
        self.assertIn("Answered = state != null && state.Answered;", ui)
        self.assertIn("if (!Crypt.CryptMap.Opened && !Answered) StartCoroutine(AskWhenArrived());", ui)

    def test_partial_payment_restores_only_remaining_bodies_by_stable_id(self):
        ui = read("UI/SalaryPanelUI.cs")
        capture = ui.split("internal static SavedRaidPay CaptureRaidPay()", 1)[1].split("internal static bool RaidPayMatches", 1)[0]
        self.assertIn("foreach (var w in Owed)", capture)
        self.assertIn("state.OwedWarriorIds.Add(w.Id);", capture)
        apply = ui.split("private System.Collections.IEnumerator AskWhenArrived()", 1)[1]
        self.assertLess(apply.index("BeginPayday(Squad(), restored);"), apply.index("Open();"))
        resume = ui.split("internal static void BeginPayday(IEnumerable<Warrior> squad, SavedRaidPay restored)", 1)[1]
        self.assertIn("remaining.Contains(w.Id)", resume)
        self.assertIn("_paidInPerson = restored?.PaidCount ?? 0;", resume)

    def test_old_slots_are_not_rejected_and_different_payday_requires_rebuild(self):
        save = read("Core/SaveSystem.cs")
        self.assertIn("save.RaidPay != null && !UI.SalaryPanelUI.RaidPayMatches(save.RaidPay)", save)
        self.assertIn("|| raidPayChanged ||", save)
        self.assertIn("save.RaidPay != null && (save.Scene != CryptMap.SceneName || !save.RaidPay.IsValid)", save)
        self.assertIn("warrior.UnpaidMissions = member.UnpaidMissions;", save)
        dto = read("Core/SaveGame.cs")
        self.assertIn("public SavedRaidPay RaidPay;", dto)


if __name__ == "__main__":
    unittest.main()
