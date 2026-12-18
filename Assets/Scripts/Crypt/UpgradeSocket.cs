// Assets/Scripts/Crypt/UpgradeSocket.cs
// Перевод: текст через Loc
using UnityEngine;
using Sinbinder.Gameplay;

using Sinbinder.Core;
namespace Sinbinder.Crypt
{
    /// <summary>
    /// Гнездо под улучшение склепа на полигоне.
    ///
    /// Пустое гнездо — это <b>обещание</b>, и обещание честное: игрок
    /// видит, что место есть, и знает, что принести туда что-то можно
    /// только с вылазки. Пустая комната без гнёзд ничего не обещала бы,
    /// а комната с десятью гнёздами обещала бы систему строительства,
    /// которой не будет (<c>05-BOUNDS.md</c>).
    ///
    /// Поставленная Казна остаётся рабочей: к ней подходят и платят
    /// отряду. Улучшение, которое после установки только украшает
    /// стену, — это не рычаг, а трофей.
    /// </summary>
    public class UpgradeSocket : CryptInteractable
    {
        // These three authored siblings are stable across load. Their
        // contents live in CryptUpgrades, never on a scene instance.
        private int Slot => transform.parent == null ? -1 : transform.GetSiblingIndex();
        private static int _lastUseFrame = -1;

        public override string Label
        {
            get
            {
                if (!CryptUpgrades.AtSocket(Slot, out var holds))
                    return Loc.T("Пустое гнездо\nпринесите с вылазки");
                return holds == Upgrade.Treasury
                    ? Loc.F("{0}\nзаплатить отряду", CryptUpgrades.Name(holds))
                    : $"{CryptUpgrades.Name(holds)}\n{CryptUpgrades.Does(holds)}";
            }
        }

        protected override bool Ready
            => CryptUpgrades.InLaboratory && !PersonalExpedition.Active && !Lords.Active &&
               !UI.Modal.Any && !SaveSystem.Arriving &&
               Slot >= 0 && Slot < CryptUpgrades.Limit &&
               (CryptUpgrades.AtSocket(Slot, out var holds)
                ? holds == Upgrade.Treasury : CryptUpgrades.AnyBrought);

        protected override string Hint
        {
            get
            {
                string key = Controls.Name(Act.Interact);
                if (CryptUpgrades.AtSocket(Slot, out var holds))
                {
                    if (holds != Upgrade.Treasury) return Flat(Label);
                    return Owed() == 0
                        ? Loc.T("Казна. Никому не должны.")
                        : Loc.F("Казна. Есть кому заплатить — {0}.", key);
                }

                return CryptUpgrades.AnyBrought
                    ? Loc.F("Пустое гнездо. Поставить {0} — {1}.", CryptUpgrades.Name(CryptUpgrades.FirstBrought()), key)
                    : Loc.T("Пустое гнездо. Ставить пока нечего.");
            }
        }

        protected override void Use()
        {
            // Two adjacent sockets can be at exactly the same distance.
            // Never turn a single key edge into two transactions.
            if (!Ready || _lastUseFrame == Time.frameCount) return;
            _lastUseFrame = Time.frameCount;
            if (CryptUpgrades.AtSocket(Slot, out var holds))
            {
                if (holds == Upgrade.Treasury) Pay();
                return;
            }

            if (CryptUpgrades.TryInstallAtSocket(Slot, out var what))
                Say(Loc.F("{0} поставлен. {1}", CryptUpgrades.Name(what), CryptUpgrades.Does(what)));
        }

        /// <summary>Сколько всего невыплат по отряду.</summary>
        private static int Owed()
        {
            int owed = 0;
            foreach (var m in SquadRoster.Members) owed += m.UnpaidMissions;
            return owed;
        }

        /// <summary>
        /// Заплатить всем.
        ///
        /// Это тот самый рычаг: долг — единственная причина отказа,
        /// которую игрок может убрать <b>заранее</b>, а не пережить.
        /// До казны рычаг существовал в замерах и не существовал в руках.
        /// </summary>
        private void Pay()
        {
            int owed = Owed();

            if (owed == 0) { Say(Loc.T("Никому не должны.")); return; }

            var purse = Inventory.PlayerInventory.Instance;
            int cost = owed * CoinPerMission;

            if (purse == null || !purse.SpendGold(cost))
            {
                Say(Loc.T("В казне столько не наберётся. Придётся идти должниками."));
                return;
            }

            SquadRoster.PayEveryone();
            Say(Loc.T("Отряду заплачено. Долгов за вами нет."));
        }

        /// <summary>Сколько стоит закрыть одну невыплату.</summary>
        private const int CoinPerMission = 10;

    }
}
