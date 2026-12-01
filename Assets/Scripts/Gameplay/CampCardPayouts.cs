using System;
using System.Collections.Generic;

namespace Sinbinder.Gameplay
{
    [Serializable]
    public struct SavedCardPayout
    {
        public string Id;
        public bool ToLord;
        public string WarriorId;
        public int Coins;
    }

    public static class CampCardPayouts
    {
        private static readonly List<SavedCardPayout> Pending = new();
        public static bool HasPending => Pending.Count > 0;

        // Each accepted stake leaves the bank either as a credit or a claim.
        internal static bool CreditOrHold(bool toLord, string warriorId, int amount, Func<int, bool> tryCredit)
        {
            if (tryCredit(amount)) return true;
            Pending.Add(new SavedCardPayout
            {
                Id = Guid.NewGuid().ToString("N"),
                ToLord = toLord,
                WarriorId = warriorId,
                Coins = amount
            });
            return false;
        }

        // The receiver credits silently. Publish any inventory change after
        // the accepted entries have been removed from the list.
        internal static bool Retry(Func<SavedCardPayout, bool> tryCredit)
        {
            bool purseChanged = false;
            for (int i = 0; i < Pending.Count;)
            {
                var payout = Pending[i];
                if (!tryCredit(payout))
                {
                    i++;
                    continue;
                }
                Pending.RemoveAt(i);
                purseChanged |= payout.ToLord;
            }
            return purseChanged;
        }

        internal static bool HasForWarrior(string id)
            => !string.IsNullOrEmpty(id) && Pending.Exists(p => !p.ToLord && p.WarriorId == id);

        internal static void TransferForWarrior(string id, Action<int> receive)
        {
            if (string.IsNullOrEmpty(id)) return;
            for (int i = 0; i < Pending.Count;)
            {
                var payout = Pending[i];
                if (payout.ToLord || payout.WarriorId != id)
                {
                    i++;
                    continue;
                }
                receive(payout.Coins);
                Pending.RemoveAt(i);
            }
        }

        public static List<SavedCardPayout> Snapshot() => new(Pending);

        public static void Restore(List<SavedCardPayout> saved)
        {
            Forget();
            if (saved == null) return;
            var ids = new HashSet<string>();
            foreach (var payout in saved)
            {
                if (payout.Coins <= 0 || string.IsNullOrEmpty(payout.Id) ||
                    (!payout.ToLord && string.IsNullOrEmpty(payout.WarriorId))) continue;
                if (ids.Add(payout.Id)) Pending.Add(payout);
            }
        }

        public static void Forget() => Pending.Clear();
    }
}
