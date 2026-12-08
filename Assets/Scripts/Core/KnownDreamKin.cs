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
}
