// Lossless chronological expedition trace for automatic missions.
// Data is intentionally independent from the small three-line retelling.
using System;
using System.Collections.Generic;

namespace Sinbinder.Gameplay
{
    public enum ExpeditionReplayKind
    {
        Departure,
        March,
        CommandDecision,
        CombatAction,
        Loot,
        Return
    }

    [Serializable]
    public sealed class ExpeditionReplayFrame
    {
        public ExpeditionReplayKind Kind;
        public string Actor;
        // Authoritative AOS identity and the action executed at this event.
        // Empty in legacy saves: never infer a specific action from prose.
        public string ActorId;
        public string ActionCode;
        public string Target;
        public string Description;
        public float Damage;
        public float Healing;
        public int Sequence;
        public int Round; // 0 outside combat or from old save
        // Additional factual AOS outcome fields. Old saves have
        // HasOutcome=false, so absent booleans are never treated as failure.
        public bool HasOutcome;
        public bool Resolved;
        public bool TargetKilled;
        public string TargetName;
        public float TargetHealthAfter;
    }

    public enum RecordedExpeditionReturn { Unknown, Returned, DidNotReturn }

    /// <summary>Evidence captured from the real roster on dispatch, not simulated actor IDs.</summary>
    [Serializable]
    public sealed class RecordedExpeditionMember
    {
        public string RosterName;
        public string DisplayName;
        public string Title;
        public string PersonId;
        public bool IsLeader;
        public RecordedExpeditionReturn Outcome;

        public static List<RecordedExpeditionMember> Copy(IEnumerable<RecordedExpeditionMember> source)
        {
            var result = new List<RecordedExpeditionMember>();
            if (source == null) return result;
            foreach (var entry in source)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.RosterName)) continue;
                result.Add(new RecordedExpeditionMember
                {
                    RosterName = entry.RosterName,
                    DisplayName = entry.DisplayName ?? "",
                    Title = entry.Title ?? "",
                    PersonId = entry.PersonId ?? "",
                    IsLeader = entry.IsLeader,
                    Outcome = entry.Outcome
                });
            }
            return result;
        }
    }

    // A battle ID, not a campaign PersonId or a translated display label.
    [Serializable]
    public sealed class RecordedExpeditionCombatant
    {
        public string Id;
        public string Name;
        public bool OriginalParty;

        internal static List<RecordedExpeditionCombatant> Copy(IEnumerable<RecordedExpeditionCombatant> source)
        {
            var result = new List<RecordedExpeditionCombatant>();
            if (source == null) return result;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var duplicates = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in source)
                if (item != null && !string.IsNullOrEmpty(item.Id) && !seen.Add(item.Id))
                    duplicates.Add(item.Id);
            foreach (var item in source)
                if (item != null && !string.IsNullOrEmpty(item.Id) && !duplicates.Contains(item.Id))
                    result.Add(new RecordedExpeditionCombatant
                    {
                        Id = item.Id,
                        Name = item.Name ?? "",
                        OriginalParty = item.OriginalParty,
                    });
            return result;
        }
    }

    [Serializable]
    public sealed class ExpeditionReplayData
    {
        public string MissionName;
        public string Leader;
        public List<string> Squad = new List<string>();
        public string MissionKey;
        // Absent on old recordings. Temporary simulation IDs stay stable
        // through each combat checkpoint and never replace Crew.PersonId.
        public List<RecordedExpeditionCombatant> Combatants = new List<RecordedExpeditionCombatant>();
        // Old saves did not record a roster identity. Never infer one from Squad/Actor strings.
        public List<RecordedExpeditionMember> Crew = new List<RecordedExpeditionMember>();

        public RecordedExpeditionMember CrewMember(string personId)
        {
            if (string.IsNullOrWhiteSpace(personId) || Crew == null) return null;
            RecordedExpeditionMember found = null;
            foreach (var entry in Crew)
            {
                if (entry == null || !string.Equals(entry.PersonId, personId, StringComparison.Ordinal))
                    continue;
                if (found != null) return null; // ambiguous evidence
                found = entry;
            }
            return found;
        }
        public List<ExpeditionReplayFrame> Frames =
            new List<ExpeditionReplayFrame>();

        public ExpeditionReplayData() { } // Unity JsonUtility deserialization

        public ExpeditionReplayData(string missionName, string leader,
                                    IEnumerable<string> squad)
        {
            MissionName=missionName ?? "";
            Leader=leader ?? "";
            if(squad != null)
                foreach(var name in squad)
                    if(!string.IsNullOrWhiteSpace(name) && !Squad.Contains(name))
                        Squad.Add(name);
        }

        public void Append(ExpeditionReplayKind kind, string actor,
                           string description, string target = "",
                           float damage = 0f, float healing = 0f, int round = 0,
                           string targetName = "", bool hasOutcome = false,
                           bool resolved = false, bool targetKilled = false,
                           float targetHealthAfter = 0f,
                           string actorId = "", string actionCode = "")
        {
            Frames.Add(new ExpeditionReplayFrame
            {
                Kind=kind,Actor=actor ?? "",ActorId=actorId ?? "",
                ActionCode=actionCode ?? "",Target=target ?? "",
                Description=description ?? "",Damage=damage,Healing=healing,
                Sequence=Frames.Count, Round=round,
                TargetName=targetName ?? "",HasOutcome=hasOutcome,
                Resolved=resolved,TargetKilled=targetKilled,
                TargetHealthAfter=targetHealthAfter
            });
        }

        // Unlike Retelling, no duplicate filter or three-entry cap.
        public IEnumerable<ExpeditionReplayFrame> AllEvents()
        {
            foreach(var frame in Frames) yield return frame;
        }

        public bool HasCompleteRoute =>
            Frames != null && Frames.Count >= 3 &&
            Frames[0]?.Kind == ExpeditionReplayKind.Departure &&
            Frames[Frames.Count - 1]?.Kind == ExpeditionReplayKind.Return;
    }
}
