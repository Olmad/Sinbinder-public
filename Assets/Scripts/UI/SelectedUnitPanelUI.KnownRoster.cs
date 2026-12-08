using System.Collections.Generic;
using Sinbinder.Core;
using Sinbinder.Gameplay;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Sinbinder.UI
{
    public partial class SelectedUnitPanelUI
    {
        private Button _rosterTab, _rosterPrev, _rosterNext;
        private Text _rosterTabLabel, _rosterFooter;
        private readonly Text[] _rosterRows = new Text[KnownRosterPage.Size];
        private RectTransform _rosterContent;
        private bool _rosterOpen;
        private int _rosterPage;

        private void BuildKnownRoster()
        {
            if (_voicesTitle == null || !(_voicesTitle.transform.parent is RectTransform parent)) return;
            _rosterTab = RosterButton("Known squad", parent, new Vector2(1f, 1f),
                new Vector2(-17f, -209f), new Vector2(148f, 26f), () =>
                {
                    if (!CanOpenRoster(Current())) return;
                    ClearButtonFocus(_rosterTab);
                    _rosterOpen = !_rosterOpen;
                    if (!_rosterOpen) _rosterPage = 0;
                    Refresh();
                });
            _rosterTabLabel = _rosterTab.GetComponentInChildren<Text>();
            _rosterContent = RelationshipRect("Known squad view", parent, new Vector2(0f, 1f),
                new Vector2(20f, -51f), new Vector2(560f, 183f));
            for (int i = 0; i < _rosterRows.Length; i++)
            {
                var row = _rosterRows[i] = DiagramText("Known warrior " + i,
                    _rosterContent, new Vector2(0f, -i * 29f), new Vector2(560f, 28f), 20);
                row.alignment = TextAnchor.MiddleLeft;
            }
            _rosterFooter = DiagramText("Register source", _rosterContent,
                new Vector2(0f, -123f), new Vector2(560f, 29f), 16);
            _rosterFooter.alignment = TextAnchor.MiddleLeft;
            _rosterFooter.color = Muted;
            _rosterPrev = RosterButton("Previous page", _rosterContent, new Vector2(0f, 1f),
                new Vector2(0f, -158f), new Vector2(110f, 26f), () => ChangeRosterPage(-1));
            _rosterNext = RosterButton("Next page", _rosterContent, new Vector2(0f, 1f),
                new Vector2(122f, -158f), new Vector2(110f, 26f), () => ChangeRosterPage(1));
            _rosterContent.gameObject.SetActive(false);
            _rosterTab.gameObject.SetActive(false);
        }

        private Button RosterButton(string name, RectTransform parent, Vector2 anchor,
            Vector2 at, Vector2 size, UnityEngine.Events.UnityAction action)
        {
            var rect = RelationshipRect(name, parent, anchor, at, size);
            var bg = rect.gameObject.AddComponent<Image>();
            bg.color = HandOn;
            bg.sprite = UiStyle.Pill;
            bg.type = Image.Type.Sliced;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            DiagramText("Label", rect, Vector2.zero, size, 17);
            button.onClick.AddListener(action);
            return button;
        }

        private static bool CanOpenRoster(Warrior who)
        {
            if (who == null || who.IsDead || DreamTutorialDirector.Instance != null ||
                Modal.Any || Cursor.lockState == CursorLockMode.Locked) return false;
            string scene = SceneManager.GetActiveScene().name;
            return scene == "Prologue_Camp" || scene == "Crypt_Entrance";
        }

        private void ChangeRosterPage(int delta)
        {
            if (!_rosterOpen || !CanOpenRoster(Current())) return;
            ClearButtonFocus(delta < 0 ? _rosterPrev : _rosterNext);
            _rosterPage += delta;
            Refresh();
        }

        private static IEnumerable<KnownRosterPage.Entry> RecordedRoster()
        {
            foreach (var m in SquadRoster.Members)
                yield return new KnownRosterPage.Entry(m.WarriorId, m.ShownName,
                    Crypt.CryptHands.ShellName(m.Shell), m.IsAway);
        }

        private void RefreshKnownRoster(Warrior who)
        {
            if (_rosterTab == null) return;
            bool available = CanOpenRoster(who);
            if (!available)
            {
                _rosterOpen = false;
                _rosterPage = 0;
            }
            _rosterTab.gameObject.SetActive(available);
            _rosterContent.gameObject.SetActive(_rosterOpen);
            if (!available) return;
            _rosterTabLabel.text = _rosterOpen ? Loc.T("Обзор") : Loc.T("Мой отряд");
            if (!_rosterOpen) return;

            foreach (var g in new Graphic[] { _voiceDot, _voiceLine, _reasonLine,
                _orderPlate, _orderLine, _orderWhy, _groupLine, _satchelText, _purseText })
                if (g != null) g.gameObject.SetActive(false);
            Set(_voicesTitle, Loc.T("Состав отряда"), Bone);
            var rows = KnownRosterPage.DistinctEntries(RecordedRoster());
            _rosterPage = KnownRosterPage.Clamp(_rosterPage, rows.Count);
            int pages = KnownRosterPage.Count(rows.Count);
            for (int i = 0; i < _rosterRows.Length; i++)
            {
                var row = _rosterRows[i];
                int j = _rosterPage * KnownRosterPage.Size + i;
                if (j >= rows.Count)
                {
                    row.text = i == 0 ? Loc.T("В реестре отряда пока нет записей.") : "";
                    continue;
                }
                var e = rows[j];
                row.text = Loc.Name(e.Name) + " · " + e.Shell
                    + (e.Away ? Loc.T(" · в отъезде по записи") : "");
            }
            _rosterFooter.text = Loc.F("По записи отряда · страница {0} из {1}", _rosterPage + 1, pages);
            _rosterPrev.GetComponentInChildren<Text>().text = Loc.T("Предыдущая");
            _rosterNext.GetComponentInChildren<Text>().text = Loc.T("Следующая");
            _rosterPrev.gameObject.SetActive(pages > 1);
            _rosterNext.gameObject.SetActive(pages > 1);
            _rosterPrev.interactable = _rosterPage > 0;
            _rosterNext.interactable = _rosterPage + 1 < pages;
        }
    }
}
