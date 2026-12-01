using System;
using System.Collections.Generic;
using Sinbinder.Inventory;

namespace Sinbinder.Gameplay
{
    /// <summary>
    /// Transfers accepted equipment and gold. Rejected loot stays in the corpse bag.
    /// </summary>
    public static class FallenBagTransfer
    {
        internal static int MoveGold(ref int source, PlayerInventory purse)
        {
            if (purse == null || !purse.TryCreditGold(source)) return 0;
            int moved = source;
            source = 0;
            purse.NotifyInventoryChanged();
            return moved;
        }

        public static int Move<T>(List<T> source, Func<T, bool> receive)
        {
            if (source == null || receive == null) return 0;
            int moved = 0;
            for (int i = 0; i < source.Count;)
            {
                if (!receive(source[i])) { i++; continue; }
                source.RemoveAt(i);
                moved++;
            }
            return moved;
        }
    }
}
