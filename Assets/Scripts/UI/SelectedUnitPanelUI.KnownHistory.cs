using System.Collections.Generic;
using Sinbinder.Core;
using Sinbinder.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace Sinbinder.UI
{
    public partial class SelectedUnitPanelUI
    {
        private Button _historyTab, _historyPrev, _historyNext;
        private Text _historyText, _historyPageText;
        private string _historyPerson;
        private int _historyPage;
        private List<ExpeditionReplayData> _knownHistory;

        private void BuildKnownHistory()
        {
            if (_voicesTitle == null || !(_voicesTitle.transform.parent is RectTransform parent)) return;

            _historyTab = RosterButton("Warrior history", parent, new Vector2(0f, 1f),
                new Vector2(20f, -209f), new Vector2(108f, 26f), ToggleKnownHistory);
            _historyPrev = RosterButton("Previous record", parent, new Vector2(0f, 1f),
                new Vector2(134f, -209f), new Vector2(36f, 26f), () => StepKnownHistory(-1));
            _historyNext = RosterButton("Next record", parent, new Vector2(0f, 1f),
                new Vector2(236f, -209f), new Vector2(36f, 26f), () => StepKnownHistory(1));
            _historyPrev.GetComponentInChildren<Text>().text = "‹";
            _historyNext.GetComponentInChildren<Text>().text = "›";
            _historyPageText = DiagramText("History page", parent,
                new Vector2(173f, -210f), new Vector2(60f, 25f), 16);
            _historyText = DiagramText("Verified history", parent,
                new Vector2(20f, -54f), new Vector2(560f, 147f), 21);
            _historyText.alignment = TextAnchor.UpperLeft;
            RefreshKnownHistory(null);
        }

        private bool CanSeeKnownHistory(Warrior who)
            => !_rosterOpen && _relationsPerson == null && CanOpenRoster(who) &&
               !(who is SinbinderPlayer) && who.Team == Team.Player &&
               !string.IsNullOrWhiteSpace(who.Soul?.PersonId) && Picked().Count == 1;

        private void ToggleKnownHistory()
        {
            var who = Current();
            if (!CanSeeKnownHistory(who)) return;
            ClearButtonFocus(_historyTab);
            if (_historyPerson != null) ClearKnownHistory();
            else
            {
                _historyPerson = who.Soul.PersonId;
                // Snapshot once per open, not one deep archive copy per UI tick.
                _knownHistory = ExpeditionReplayArchive.ForPerson(_historyPerson);
            }
            Refresh();
        }

        private void StepKnownHistory(int delta)
        {
            if (_knownHistory == null || !CanSeeKnownHistory(Current())) return;
            ClearButtonFocus(delta < 0 ? _historyPrev : _historyNext);
            _historyPage = Mathf.Clamp(_historyPage + delta, 0, Mathf.Max(0, _knownHistory.Count - 1));
            Refresh();
        }

        private void ClearKnownHistory()
        {
            _historyPerson = null;
            _knownHistory = null;
            _historyPage = 0;
        }

        private void RefreshKnownHistory(Warrior who)
        {
            if (_historyTab == null) return;
            bool available = CanSeeKnownHistory(who);
            if (!available || _historyPerson != who.Soul.PersonId) ClearKnownHistory();
            bool open = _knownHistory != null;
            int count = open ? _knownHistory.Count : 0;
            _historyTab.gameObject.SetActive(available);
            _historyText.gameObject.SetActive(open);
            _historyPrev.gameObject.SetActive(count > 1);
            _historyNext.gameObject.SetActive(count > 1);
            _historyPageText.gameObject.SetActive(count > 1);
            if (!available) return;
            _historyTab.GetComponentInChildren<Text>().text = open ? Loc.T("Обзор") : Loc.T("История");
            if (!open) return;

            foreach (var g in new Graphic[] { _voiceDot, _voiceLine, _reasonLine,
                _orderPlate, _orderLine, _orderWhy, _groupLine })
                if (g != null) g.gameObject.SetActive(false);
            Set(_voicesTitle, Loc.T("Подтверждённая история"), Bone);
            if (count == 0)
            {
                _historyText.text = Loc.T("В архиве пока нет подтверждённых походов этого участника.");
                return;
            }

            var replay = _knownHistory[_historyPage];
            var person = replay.CrewMember(_historyPerson);
            string role = person.IsLeader ? Loc.T("Старший похода") : Loc.T("Спутник");
            if (!string.IsNullOrWhiteSpace(person.Title))
                role = Loc.F("{0} · Титул на момент выхода: {1}", role, Loc.Name(person.Title));
            string outcome = person.Outcome switch
            {
                RecordedExpeditionReturn.Returned => Loc.T("Вернулся из похода"),
                RecordedExpeditionReturn.DidNotReturn => Loc.T("Из похода не вернулся"),
                _ => Loc.T("Личный исход не подтверждён")
            };
            _historyText.text = (string.IsNullOrWhiteSpace(replay.MissionKey)
                ? replay.MissionName : Loc.Name(replay.MissionKey))
                + "\n" + role + "\n" + outcome + "\n" + Loc.T("Источник: архив походов.");
            _historyPageText.text = (_historyPage + 1) + " / " + count;
            _historyPrev.interactable = _historyPage > 0;
            _historyNext.interactable = _historyPage + 1 < count;
        }
    }
}
