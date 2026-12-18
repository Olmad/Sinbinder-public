using System;
using System.Collections.Generic;

namespace Sinbinder.Core
{
    /// <summary>Read-only view of the ordered, already known squad register.</summary>
    internal static class KnownRosterPage
    {
        internal readonly struct Entry
        {
            internal readonly string Id;
            internal readonly string Name;
            internal readonly string Shell;
            internal readonly bool Away;

            internal Entry(string id, string name, string shell, bool away)
            {
                Id = id;
                Name = name;
                Shell = shell;
                Away = away;
            }
        }

        internal const int Size = 4;

        internal static List<Entry> DistinctEntries(IEnumerable<Entry> entries)
        {
            var rows = new List<Entry>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                if (string.IsNullOrWhiteSpace(entry.Name)) continue;
                // Старые записи без ID показываем, но не сливаем по имени.
                if (!string.IsNullOrEmpty(entry.Id) && !ids.Add(entry.Id)) continue;
                rows.Add(entry);
            }
            return rows;
        }

        internal static int Count(int rows) => rows < 1 ? 1 : (rows - 1) / Size + 1;

        internal static int Clamp(int page, int rows) => Math.Max(0, Math.Min(page, Count(rows) - 1));
    }
}
