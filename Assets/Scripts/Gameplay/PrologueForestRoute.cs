using System;
using System.Collections.Generic;
using Sinbinder.Core;

namespace Sinbinder.Gameplay
{
    // Opaque to the route and generic save/arrival fixtures.
    internal interface IForestHunterBodySnapshot
    {
        string BodyId { get; }
        string SoulId { get; }
        string PersonId { get; }
    }

    // A value-only departure receipt. This does not claim re-instantiation,
    // physical arrival, a forest sighting, or that an untracked hunter died.
    internal readonly struct ForestHunterDeparture
    {
        internal readonly string BodyId, SoulId, PersonId;
        internal readonly Trade Trade;
        internal readonly float Health, MaxHealth;
        internal readonly IForestHunterBodySnapshot Body;

        internal ForestHunterDeparture(string bodyId, string soulId, string personId, Trade trade,
                                       float health, float maxHealth, IForestHunterBodySnapshot body = null)
        {
            BodyId = bodyId; SoulId = soulId; PersonId = personId;
            Trade = trade; Health = health; MaxHealth = maxHealth; Body = body;
        }

        internal bool Valid => !string.IsNullOrWhiteSpace(BodyId) && !string.IsNullOrWhiteSpace(SoulId)
            && !string.IsNullOrWhiteSpace(PersonId) && Health > 0f && Health <= MaxHealth
            && !float.IsInfinity(MaxHealth);
    }

    // Candidate for a separate, developer-only story leg. No scene loads, save writes
    // or scene-local rediscovery of the surviving party happen here.
    internal sealed class PrologueForestRoute<TEscapeHandoff> where TEscapeHandoff : class
    {
        internal const string OptInFlag = "-big-demo-forest";
        private const string CampScene = "Prologue_Camp";
        private const string ForestScene = "Prologue_ForestTransition";
        private const string CryptScene = "Crypt_Entrance";

        private readonly bool _forestEnabled;
        private readonly Func<string, bool> _canLoad;
        internal bool ForestRequested => _forestEnabled;

        // One route instance per escape journey. The future Unity adapter should
        // use Application.isEditor || Debug.isDebugBuild and CanStreamedLevelBeLoaded.
        internal PrologueForestRoute(bool editorOrDevelopmentBuild,
                                     IReadOnlyList<string> commandLine, Func<string, bool> canLoad)
        {
            _forestEnabled = IsOptedIn(editorOrDevelopmentBuild, commandLine);
            _canLoad = canLoad;
        }

        internal readonly struct Leg
        {
            private readonly PrologueForestRoute<TEscapeHandoff> _route;
            internal readonly string Scene;
            internal readonly TEscapeHandoff Handoff;

            internal Leg(PrologueForestRoute<TEscapeHandoff> route, string scene, TEscapeHandoff handoff)
            {
                _route = route;
                Scene = scene;
                Handoff = handoff;
            }

            internal bool IsForestArrivalOf(PrologueForestRoute<TEscapeHandoff> route) =>
                ReferenceEquals(_route, route) && Scene == ForestScene && Handoff != null;
        }

        // Null means no recorded departure; an observed zero-survivor selection is
        // a non-null handoff. Do not use the old roster count or the saved flag here.
        internal Leg AfterRaid(string activeScene, TEscapeHandoff pendingEscapeHandoff)
        {
            if (activeScene != CampScene || pendingEscapeHandoff == null || !CanLoad(CryptScene))
                return default;

            // Check the final destination first: never offer a one-way forest.
            string next = _forestEnabled && CanLoad(ForestScene) ? ForestScene : CryptScene;
            return new Leg(this, next, pendingEscapeHandoff);
        }

        // A direct scene start/legacy save has no leg for this journey. The
        // adapter owns the lifetime of the leg and commits it only on actual
        // arrival in the crypt; a rejected route neither commits nor consumes it.
        internal Leg AfterForest(string activeScene, Leg forestArrival)
        {
            if (!_forestEnabled || activeScene != ForestScene
                || !forestArrival.IsForestArrivalOf(this) || !CanLoad(CryptScene))
                return default;

            return new Leg(this, CryptScene, forestArrival.Handoff);
        }

        private bool CanLoad(string scene) => _canLoad?.Invoke(scene) == true;

        internal static bool IsOptedIn(bool editorOrDevelopmentBuild, IReadOnlyList<string> commandLine)
            => editorOrDevelopmentBuild && HasOptIn(commandLine);

        private static bool HasOptIn(IReadOnlyList<string> commandLine)
        {
            if (commandLine == null) return false;
            for (int i = 0; i < commandLine.Count; i++)
                if (string.Equals(commandLine[i], OptInFlag, StringComparison.Ordinal)) return true;
            return false;
        }
    }
}
