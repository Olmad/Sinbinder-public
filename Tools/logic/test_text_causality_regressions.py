"""Source-linked checks for corrected player-facing text, NOT Unity playtests.

Checks exact text contracts and paired RU/EN messages on the game branch.
Independent manual semantic coverage of *all* game texts is tracked in 88.
"""
from __future__ import annotations

import re
import unittest
from pathlib import Path

from Tools.logic.check_whisper_semantics import KEYS, ROOT, extract, scan


def read(relative: str) -> str:
    return (ROOT / relative).read_text(encoding="utf-8")


class CorrectedTextRegressions(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.whisper = read("Assets/Scripts/Gameplay/Whisper.cs")
        cls.court = read("Assets/Scripts/Gameplay/SoulCourtReasons.cs")
        cls.tutorial = read("Assets/Scripts/Gameplay/DreamTutorialDirector.cs")
        cls.encounter = read("Assets/Scripts/Dialogue/EncounterLines.cs")
        cls.locale = read("Assets/Resources/Lang/en.txt")
        cls.approvals = __import__("json").loads(read("Tools/logic/whisper_semantics_approved.json"))["approved"]

    def test_expedition_report_is_in_scroll_content_not_map_title(self):
        ui = read("Assets/Scripts/UI/MissionMapUI.cs")
        show = ui.split("private void ShowMissions()", 1)[1].split(
            "private bool CanGo(", 1)[0]
        self.assertIn('_title.text = Loc.T("Куда послать отряд?");', show)
        self.assertNotRegex(show, r"_title\\.text\\s*=[^;]*LastReport")
        self.assertIn('if (!string.IsNullOrEmpty(_board.LastReport))', show)
        self.assertIn('y -= TextBlock(y, Loc.T("Последний отчёт"), _board.LastReport) + 8f;', show)
        self.assertLess(show.index("Rows(out float y)"), show.index("MapBlock(y)"))
        self.assertLess(show.index("MapBlock(y)"), show.index("foreach (var journey in MissionBoard.Journeys)"))
        self.assertLess(show.index("foreach (var journey in MissionBoard.Journeys)"), show.index("TextBlock(y"))
        self.assertLess(show.index("foreach(var member in SquadRoster.Members)"), show.index("TextBlock(y"))
        self.assertLess(show.index("TextBlock(y"), show.index("var history = ExpeditionReplayArchive.History"))
        block = ui.split("private float TextBlock(", 1)[1].split("private void Buttons(", 1)[0]
        for contract in ("SetParent(_rows, false)", "HorizontalWrapMode.Wrap",
                         "GetPreferredHeight(body", "Grow(y, height)",
                         "Mathf.Max(1f, (_rows != null ? _rows.rect.width : 900f) - 36f)"):
            self.assertIn(contract, block)
        self.assertIn('msgid "Последний отчёт"\nmsgstr "Latest report"', self.locale)

    def test_whisper_all_seven_pairs_source_reviewed_and_translated(self):
        result = scan(self.whisper, self.locale, self.approvals)
        self.assertEqual(set(KEYS), {item["sin"] for item in result})
        self.assertEqual([], [(item["sin"], item["status"]) for item in result
                              if item["status"] != "SOURCE_REVIEWED"])

    def test_whisper_has_no_unverified_specific_people_history_or_rewards(self):
        phrases = ("Она смотрит.", "Он смеялся над тобой у огня.",
                   "Карган бы смог.", "Половина добычи — твоя.",
                   "После — котёл твой.", "до утра никто не тронет")
        for phrase in phrases:
            with self.subTest(phrase=phrase):
                self.assertNotIn(phrase, self.whisper)
        pairs = extract(self.whisper)
        self.assertIn("желание", pairs["Lust"][0])
        self.assertIn("гнев", pairs["Wrath"][0])
        self.assertIn("покоя", pairs["Sloth"][0])

    def test_whisper_payment_promises_exact_amount_spent(self):
        m = re.search(r"private const int GreedCoins = (\d+);", self.whisper)
        self.assertIsNotNone(m)
        self.assertEqual(3, int(m.group(1)),
                         "When price changes, update localized offer and tests")
        self.assertIn("За твой ответ я заплачу три монеты.", self.whisper)
        self.assertIn("!bag.SpendGold(GreedCoins)", self.whisper)
        self.assertIn("w.Pocket(GreedCoins)", self.whisper)
        self.assertIn("canPay = false;", self.whisper)
        self.assertIn("w.CommandRevision == agreedOrder", self.whisper)

    def test_whisper_insufficient_funds_not_described_as_empty_wallet(self):
        self.assertIn("Gold < GreedCoins", self.whisper)
        for text in ("Трёх монет у тебя нет.",
                     "Монет на уговор больше не хватает.",
                     "Уговор не состоялся: не хватает монет.",
                     "На уговор жадного не хватило монет."):
            self.assertIn(text, self.whisper)
            self.assertIn('msgid "' + text + '"', self.locale)
        self.assertNotIn("Кошель уже пуст.", self.whisper)

    def test_court_uses_recorded_evidence_and_not_a_gendered_guess_about_virtue(self):
        self.assertIn("var evidence = useLeft ? vote.LeftEvidence : vote.RightEvidence;", self.court)
        self.assertIn("PhraseGenerator.Doing(action)", self.court)
        self.assertNotIn("Добрых черт в ней больше, чем грешных.", self.court)

    def test_court_mentions_pocket_only_with_a_recorded_gold_term(self):
        self.assertNotIn("У него полный кошель.", self.court)
        self.assertIn("when !supports && (evidence & VoteEvidence.PocketGold) != 0:", self.court)
        self.assertIn("when supports && (evidence & VoteEvidence.PocketGold) != 0:", self.court)

    def test_court_memory_no_longer_invents_a_specific_personal_event(self):
        for phrase in ("Его однажды спасли.", "Его однажды предали."):
            self.assertNotIn(phrase, self.court)
        self.assertIn("Память тянет помочь союзнику.", self.court)
        self.assertIn("Память удерживает от помощи.", self.court)

    def test_tutorial_does_not_claim_sole_cause_of_changed_decision(self):
        self.assertNotIn("Причины больше нет: убийцы мертвы.", self.tutorial)
        self.assertNotIn("у его души нашлась другая причина.", self.tutorial)
        # 24.11 integration: the authored tutorial words the retest its own way, also without a
        # sole-cause claim — the decision "matched yours", and which voice won is "unknown".
        self.assertIn("Тот же приказ — и теперь его решение совпало с вашим. Убийц рядом больше нет.", self.tutorial)
        self.assertIn("И снова нет. Убийц рядом больше нет; какой голос перевесил, неизвестно.", self.tutorial)

    def test_combat_dialogue_does_not_invent_tasting_specific_vials(self):
        self.assertNotIn("Твои склянки на вкус пробовал.", self.encounter)
        self.assertIn("Алхимик. От твоих зелий хоть сытым станешь?", self.encounter)

    def test_court_attack_reasons_do_not_invent_unobserved_events(self):
        attack = self.court.split("case ActionType.Attack when supports:", 1)[1].split(
            "case ActionType.Attack when !supports", 1)[0]
        self.assertIn("VoteEvidence.WrathForAttack", attack)
        self.assertIn("VoteEvidence.ImpatienceForAttack", attack)
        for old in ("В нём гнев. Гнев хочет крови, а враг рядом.",
                    "Терпения в нём нет. Ждать он не умеет — бьёт первым."):
            self.assertNotIn(old, attack)
            self.assertNotIn('msgid "' + old + '"', self.locale)
        revisions = (
            ("В нём гнев. Гнев требует драки.",
             "Wrath burns within. Wrath demands a fight."),
            ("В нём нет терпения. Ему не терпится вступить в бой.",
             "Patience is gone. This warrior is eager to fight."),
        )
        for ru, en in revisions:
            with self.subTest(ru=ru):
                self.assertIn('Loc.T("' + ru + '")', attack)
                self.assertEqual(1, self.locale.count('msgid "' + ru + '"'))
                self.assertIn('msgid "' + ru + '"\nmsgstr "' + en + '"',
                              self.locale)

    def test_hesitation_names_both_contenders_instead_of_assuming_a_tie(self):
        scene = read("Assets/Scripts/Gameplay/SoulCourt.cs")
        sentence = scene.split("private static string Sentence(", 1)[1].split(
            "private static string Adjustments(", 1)[0]
        self.assertIn("verdict == SoulCourtVerdictKind.Hesitated", sentence)
        self.assertIn('if (ballot.Margin == 0f && ballot.VoiceMargin == 0f)', sentence)
        self.assertIn("PhraseGenerator.Doing(ballot.Left), PhraseGenerator.Doing(ballot.Right)", sentence)
        self.assertIn('msgid "Душа колебалась между «{0}» и «{1}» и не выбрала ни одного."', self.locale)

    def test_court_final_verdict_excludes_neutral_judges(self):
        scene = read("Assets/Scripts/Gameplay/SoulCourt.cs")
        sentence = scene.split("private static string Sentence(", 1)[1].split(
            "private static string Adjustments(", 1)[0]
        self.assertIn("Roll(judges.FindAll(j => !j.Neutral && !j.ForLeft))", sentence)
        self.assertIn("Roll(judges.FindAll(j => !j.Neutral && j.ForLeft))", sentence)
        self.assertIn("var voting = judges.FindAll(j => !j.Neutral);", scene)
        self.assertIn("public bool Neutral => !Vote.HasPreference;", scene)
        self.assertIn("host._aim = Tilt(ballot.Margin, reach);", scene)

    def test_equal_weight_and_third_choice_have_own_lines(self):
        scene = read("Assets/Scripts/Gameplay/SoulCourt.cs")
        self.assertIn('j.Vote.HasWeight ? Loc.T("Я дал обоим вариантам равный вес.")', scene)
        self.assertIn('j.Vote.HasOtherWeight ? Loc.T("Мой голос касался другого варианта.")', scene)
        self.assertIn("SoulCourtReasons.Idle(j.Module, c, profile)", scene)
        self.assertIn('case "Memory" when c.RecentMemories != null && c.RecentMemories.Count == 0 && c.UnpaidMissions == 0:',
                      self.court)

    def test_all_revised_ru_lines_have_single_english_translation(self):
        phrases = (
            "За твой ответ я заплачу три монеты.",
            "Направь своё желание на этот приказ.",
            "В кошеле есть золото. Жалко рисковать им в драке.",
            "В кошеле есть золото. Лучше переждать в стороне.",
            "Жадность велит держаться в стороне.",
            "Память тянет помочь союзнику.",
            "Память удерживает от помощи.",
            "Добрых черт в ней больше, чем грешных. А добрая слушается.",
            "Грешных черт в ней больше, чем добрых. А грешница слушаться не привыкла.",
            "Теперь он послушался приказа. Убийц рядом больше нет.",
            "Теперь она послушалась приказа. Убийц рядом больше нет.",
            "Приказ снова не выполнен. Обстановка изменилась. Наведите на воина мышь, чтобы узнать, что повлияло на решение.",
            "Алхимик. От твоих зелий хоть сытым станешь?",
        )
        for phrase in phrases:
            with self.subTest(phrase=phrase):
                self.assertEqual(1, self.locale.count('msgid "' + phrase + '"'))
                m = re.search(r'^msgid "' + re.escape(phrase) +
                              r'"\s*\nmsgstr "([^"]+)"', self.locale, re.MULTILINE)
                self.assertIsNotNone(m, "Missing/empty EN for " + phrase)
                self.assertFalse(re.search(r"[А-Яа-яЁё]", m.group(1)))

if __name__ == "__main__":
    unittest.main()
