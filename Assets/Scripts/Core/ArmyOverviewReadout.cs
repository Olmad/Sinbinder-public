using System;
using System.Collections.Generic;
using Sinbinder.Gameplay;

namespace Sinbinder.Core
{
    /// <summary>Read-only projections of facts the corresponding screens already own.</summary>
    internal static class ArmyOverviewReadout
    {
        internal static int FilledJars()
        {
            int filled = 0;
            for (int i = 0; i < Satchel.Jars; i++)
                if (Satchel.At(i).FullJar) filled++;
            return filled;
        }

        internal static string UpgradeStatus(bool installed, bool brought)
            => installed ? Loc.T("поставлено")
                : brought ? Loc.T("доставлено, ждёт установки")
                : Loc.T("ещё не доставлено");

        internal static string PartyLine(IEnumerable<string> party)
        {
            var names = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (party != null)
                foreach (var name in party)
                    if (!string.IsNullOrWhiteSpace(name) && seen.Add(name))
                        names.Add(Loc.Name(name));
            return names.Count == 0 ? Loc.T("Состав не записан")
                : Loc.F("Вышли: {0}", string.Join(", ", names));
        }

        internal static string RecordedReturn(ExpeditionReplayData replay)
        {
            // Descriptions were written when the existing replay was archived,
            // in the then-current language. Never rerun the encounter or infer
            // survivors from membership or prose.
            var frames = replay?.Frames;
            if (frames != null && frames.Count >= 3 &&
                frames[0]?.Kind == ExpeditionReplayKind.Departure)
            {
                var final = frames[frames.Count - 1];
                if (final?.Kind == ExpeditionReplayKind.Return &&
                    !string.IsNullOrWhiteSpace(final.Description))
                    return final.Description;
            }
            return Loc.T("Итог возвращения не записан.");
        }
    }
}
