using System;
using System.Collections.Generic;

namespace Sinbinder.Core
{
    /// <summary>Только родство, уже раскрытое игроку у печатей в этом сне.</summary>
    internal sealed class KnownDreamKin
    {
        internal readonly struct Fact
        {
            internal readonly string PersonId;
            internal readonly string Name;
            internal readonly Gender Gender;
            internal Fact(SoulData person)
            {
                PersonId = person.PersonId;
                Name = person.Name;
                Gender = person.Gender;
            }

            internal string Describe() => Grammar.Pick(Gender,
                Loc.F("брат — {0}", Loc.Name(Name)), Loc.F("сестра — {0}", Loc.Name(Name)));
        }

        private readonly Dictionary<string, List<Fact>> _known = new(StringComparer.Ordinal);

        // Вызывать только после публикации сообщения игроку. Сам по себе Kin —
        // условие в мире, а не знание Греховода.
        internal void Reveal(SoulData a, SoulData b)
        {
            if (!SoulData.Kindred(a, b) ||
                string.IsNullOrWhiteSpace(a.Name) || string.IsNullOrWhiteSpace(b.Name)) return;
            Add(a.PersonId, b);
            Add(b.PersonId, a); // родство симметрично; не переносить это правило на мнения
        }

        private void Add(string subject, SoulData other)
        {
            if (!_known.TryGetValue(subject, out var facts))
                _known.Add(subject, facts = new List<Fact>());
            foreach (var fact in facts)
                if (fact.PersonId == other.PersonId) return;
            facts.Add(new Fact(other));
        }

        internal IReadOnlyList<Fact> For(string personId)
            => personId != null && _known.TryGetValue(personId, out var facts)
                ? facts : Array.Empty<Fact>();
    }

    /// <summary>Игровая запись о публично названном поступке, не снимок отношений AOS.</summary>
    [Serializable]
    public sealed class SavedKnownRescue
    {
        public string GuardId;
        public string GuardName;
        public string ProtectedId;
        public string ProtectedName;
        public int Sortie;
    }

    internal static class KnownRescueRelations
    {
        private const int Capacity = 128;
        private static readonly List<SavedKnownRescue> Entries = new();

        internal static void Publish(SoulData guard, string guardName,
            SoulData target, string targetName, int sortie)
        {
            Add(new SavedKnownRescue { GuardId = guard?.PersonId, GuardName = guardName,
                ProtectedId = target?.PersonId, ProtectedName = targetName, Sortie = sortie });
        }

        internal static List<SavedKnownRescue> Snapshot() => Entries.ConvertAll(Copy);

        internal static void Restore(IEnumerable<SavedKnownRescue> saved)
        {
            Entries.Clear();
            if (saved != null)
                foreach (var item in saved) Add(item);
        }

        internal static void Forget() => Entries.Clear();

        internal static IEnumerable<SavedKnownRescue> For(string person)
        {
            if (string.IsNullOrWhiteSpace(person)) yield break;
            for (int i = Entries.Count - 1; i >= 0; i--)
            {
                var item = Entries[i];
                if (person == item.GuardId || person == item.ProtectedId) yield return Copy(item);
            }
        }

        private static void Add(SavedKnownRescue item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.GuardId) ||
                string.IsNullOrWhiteSpace(item.ProtectedId) || item.GuardId == item.ProtectedId ||
                string.IsNullOrWhiteSpace(item.GuardName) || string.IsNullOrWhiteSpace(item.ProtectedName) ||
                item.Sortie < 0) return;
            // Keep the recent proof for this exact directed edge, not a combat
            // counter. A rescue in the opposite direction is separate evidence.
            for (int i = Entries.Count - 1; i >= 0; i--)
            {
                var prior = Entries[i];
                if (prior.GuardId != item.GuardId || prior.ProtectedId != item.ProtectedId) continue;
                if (prior.Sortie > item.Sortie) return;
                Entries.RemoveAt(i);
                break;
            }
            Entries.Add(Copy(item));
            if (Entries.Count > Capacity) Entries.RemoveAt(0);
        }

        private static SavedKnownRescue Copy(SavedKnownRescue item) => new()
        {
            GuardId = item.GuardId, GuardName = item.GuardName,
            ProtectedId = item.ProtectedId, ProtectedName = item.ProtectedName, Sortie = item.Sortie
        };

        internal static string PublishedLine(string guardName, string targetName)
            => Loc.F("Перехват удара: защитник — {0}, под защитой — {1}.", Loc.Name(guardName), Loc.Name(targetName));

        internal static string Source(int recordedSortie, int currentSortie)
        {
            if (currentSortie <= recordedSortie)
                return Loc.T("Источник: журнал боя · в текущем походном цикле.");
            // A dated action is evidence about the past, never a forecast of
            // willingness now, even if the same people are still alive.
            return Loc.F("Источник: журнал боя · походных циклов назад: {0}.",
                currentSortie - recordedSortie);
        }
    }
}
