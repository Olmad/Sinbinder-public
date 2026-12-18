// Recorded battle IDs have priority over every display string.
// The legacy route joins only unambiguous aliases; it never merges two IDs.
using System;
using System.Collections.Generic;
using Sinbinder.Core;

namespace Sinbinder.Gameplay
{
    internal sealed class ExpeditionReplayCast
    {
        internal enum Side { Unknown, Friendly, Enemy }

        internal sealed class Participant
        {
            public string Name;
            public Side Origin;
        }

        private sealed class Seen
        {
            public string Id;
            public string RawTarget;
            public bool ConflictingTargets;
            public RecordedExpeditionCombatant Recorded;
            public string CrewName;
            public readonly List<string> Labels = new();
        }

        private readonly List<Participant> _all = new();
        private readonly Dictionary<string, Participant> _ids = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Participant> _aliases = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Participant> _crew = new(StringComparer.Ordinal);
        public IReadOnlyList<Participant> All => _all;

        public Participant Find(string id, string name)
        {
            if (!string.IsNullOrEmpty(id))
                return _ids.TryGetValue(id, out var exact) ? exact : null;
            return !string.IsNullOrEmpty(name) && _aliases.TryGetValue(name, out var named) ? named : null;
        }

        public Participant Crew(string canonicalName) =>
            !string.IsNullOrEmpty(canonicalName) && _crew.TryGetValue(canonicalName, out var figure) ? figure : null;

        public ExpeditionReplayCast(ExpeditionReplayData data, Func<string, string> historicalName)
        {
            var crew = new List<string>();
            var crewNames = new HashSet<string>(StringComparer.Ordinal);
            if (data.Squad != null)
                foreach (var name in data.Squad)
                    if (!string.IsNullOrEmpty(name) && crewNames.Add(name)) crew.Add(name);
            var rosterAliases = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var name in crew)
                foreach (var alias in Names(name, historicalName)) Unique(rosterAliases, alias, name);

            var seen = new Dictionary<string, Seen>(StringComparer.Ordinal);
            var ordered = new List<Seen>();
            var namesOnly = new List<string>();
            var nameOnlyTargets = new HashSet<string>(StringComparer.Ordinal);
            Seen Observe(string id, string name, bool target)
            {
                if (string.IsNullOrEmpty(id))
                {
                    if (!string.IsNullOrEmpty(name))
                    {
                        namesOnly.Add(name);
                        if (target) nameOnlyTargets.Add(name);
                    }
                    return null;
                }
                if (!seen.TryGetValue(id, out var item))
                {
                    item = new Seen { Id = id };
                    seen.Add(id, item);
                    ordered.Add(item);
                }
                if (!string.IsNullOrEmpty(name))
                {
                    if (!item.Labels.Contains(name)) item.Labels.Add(name);
                    if (target)
                    {
                        if (item.RawTarget != null && item.RawTarget != name) item.ConflictingTargets = true;
                        item.RawTarget = name;
                    }
                }
                return item;
            }

            // The initial battle snapshot (or a resumed round carrying the same
            // OriginalParty facts) is the only authoritative faction evidence.
            foreach (var entry in RecordedExpeditionCombatant.Copy(data.Combatants))
                Observe(entry.Id, entry.Name, false).Recorded = entry;
            if (data.Frames != null)
                foreach (var frame in data.Frames)
                    if (frame != null && frame.Kind == ExpeditionReplayKind.CombatAction)
                    {
                        Observe(frame.ActorId, frame.Actor, false);
                        Observe(frame.Target, frame.TargetName, true);
                    }

            var claims = new Dictionary<string, List<Seen>>(StringComparer.Ordinal);
            foreach (var item in ordered)
            {
                if (item.Recorded != null)
                {
                    if (item.Recorded.OriginalParty && crewNames.Contains(item.Recorded.Name))
                        item.CrewName = item.Recorded.Name;
                }
                else if (!item.ConflictingTargets)
                {
                    // Legacy target names were recorded raw; actor labels
                    // could be translated in a different language each round.
                    if (item.RawTarget != null)
                        item.CrewName = crewNames.Contains(item.RawTarget) ? item.RawTarget : null;
                    else
                        item.CrewName = LegacyCrewFor(item.Labels, rosterAliases);
                }
                if (item.CrewName == null) continue;
                if (!claims.TryGetValue(item.CrewName, out var entries))
                    claims[item.CrewName] = entries = new List<Seen>();
                entries.Add(item);
            }

            // Preserve roster order; suppress an extra name-only figure when
            // this row already belongs to one or more recorded IDs.
            bool allCrewBound = crew.Count > 0;
            foreach (var name in crew)
            {
                if (!claims.TryGetValue(name, out var entries))
                {
                    allCrewBound = false;
                    _crew[name] = Add(name, null, Side.Friendly, historicalName);
                    continue;
                }
                Seen exact = null;
                int declared = 0;
                foreach (var item in entries)
                    if (item.Recorded != null) { exact = item; declared++; }
                if (declared == 0 && entries.Count == 1) exact = entries[0];
                if (exact != null && declared <= 1)
                    _crew[name] = AddSeen(exact, name, Side.Friendly, historicalName);
                else allCrewBound = false;
            }

            foreach (var item in ordered)
            {
                if (_ids.ContainsKey(item.Id)) continue;
                var record = item.Recorded;
                string name = record?.Name ?? (!item.ConflictingTargets ? item.RawTarget : null)
                    ?? (item.Labels.Count > 0 ? item.Labels[0] : null);
                Side side = record != null ? (record.OriginalParty ? Side.Friendly : Side.Enemy)
                    : !item.ConflictingTargets && item.CrewName == null &&
                      (item.RawTarget != null || allCrewBound) ? Side.Enemy
                    : Side.Unknown;
                AddSeen(item, name, side, historicalName);
            }

            // Legacy name-only actions can use a unique alias but may not pick
            // an arbitrary participant when distinct combat IDs share a label.
            foreach (var name in namesOnly)
                if (!_aliases.ContainsKey(name))
                    Add(name, null, nameOnlyTargets.Contains(name) ? Side.Enemy : Side.Unknown, historicalName);
        }

        private static string LegacyCrewFor(IEnumerable<string> labels, Dictionary<string, string> rosterAliases)
        {
            string candidate = null;
            foreach (var label in labels)
                if (rosterAliases.TryGetValue(label, out var raw))
                {
                    if (raw == null || (candidate != null && candidate != raw)) return null;
                    candidate = raw;
                }
            return candidate;
        }

        private Participant AddSeen(Seen source, string name, Side side, Func<string, string> historic)
        {
            var figure = Add(name, source.Id, side, historic);
            foreach (var label in source.Labels)
                foreach (var alias in Names(label, historic)) Unique(_aliases, alias, figure);
            return figure;
        }

        private Participant Add(string name, string id, Side side, Func<string, string> historic)
        {
            var figure = new Participant { Name = name ?? "", Origin = side };
            _all.Add(figure);
            if (!string.IsNullOrEmpty(id)) _ids.Add(id, figure);
            foreach (var alias in Names(name, historic)) Unique(_aliases, alias, figure);
            return figure;
        }

        private static IEnumerable<string> Names(string name, Func<string, string> historic)
        {
            if (string.IsNullOrEmpty(name)) yield break;
            yield return name;
            yield return Loc.Name(name);
            if (historic != null) yield return historic(name);
        }

        private static void Unique<T>(Dictionary<string, T> index, string alias, T item) where T : class
        {
            if (string.IsNullOrEmpty(alias)) return;
            if (!index.TryGetValue(alias, out var previous)) index.Add(alias, item);
            else if (!EqualityComparer<T>.Default.Equals(previous, item)) index[alias] = null;
        }
    }
}
