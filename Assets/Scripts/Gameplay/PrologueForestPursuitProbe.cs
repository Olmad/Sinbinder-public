using System;
using System.Collections.Generic;
using Sinbinder.Core;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Cell = Sinbinder.Utilets.PrologueForestGreyboxLayout.Cell;
using Plan = Sinbinder.Gameplay.ForestPursuitPlacement;
using Layout = Sinbinder.Utilets.PrologueForestGreyboxLayout;

namespace Sinbinder.Gameplay
{
    // No scene component and no automatic caller. A future observer can open
    // this scoped probe; it never registers combat actors or writes saves.
    internal sealed class PrologueForestPursuitProbe
    {
        private readonly Scene _scene;
        private readonly SinbinderPlayer _hero;
        private readonly IReadOnlyList<ForestHunterDeparture> _manifest;
        private readonly Plan _plan;

        private PrologueForestPursuitProbe(Scene scene, SinbinderPlayer hero,
                IReadOnlyList<ForestHunterDeparture> manifest, float warningAt, float lead)
        {
            _scene = scene;
            _hero = hero;
            _manifest = manifest;
            _plan = new Plan(manifest, StillOwned, warningAt,lead);
        }

        internal static bool TryOpen(Scene scene, float warningAt, float lead, out PrologueForestPursuitProbe probe)
        {
            probe = null;
            if (!(Application.isEditor || Debug.isDebugBuild) || scene != SceneManager.GetActiveScene()
                || SaveSystem.Arriving || !SinbinderPlayer.Exists
                || !(warningAt > 0f) || !(lead > 0f) || float.IsInfinity(warningAt) || float.IsInfinity(lead)
                || !SquadRoster.TryReadForestHunters(scene.name,scene.handle,out var hunters) || hunters.Count == 0)
                return false;
            var hero = SinbinderPlayer.Instance;
            if (hero == null || hero.IsDead || hero.gameObject.scene != scene) return false;
            probe = new PrologueForestPursuitProbe(scene,hero,hunters,warningAt,lead);
            return true;
        }

        private bool StillOwned() => !SaveSystem.Arriving && _scene == SceneManager.GetActiveScene()
            && _hero != null && !_hero.IsDead && SinbinderPlayer.Exists
            && ReferenceEquals(SinbinderPlayer.Instance,_hero) && _hero.gameObject.scene == _scene
            && SquadRoster.TryReadForestHunters(_scene.name,_scene.handle,out var hunters)
            && ReferenceEquals(_manifest,hunters);

        private static bool Paused => !Application.isFocused || Time.timeScale <= 0f || GamePauseController.Instance?.Held == true
            || GamePauseController.Instance?.IsPaused == true || UI.Modal.Any
            || Dev.PhotoMode.Active || Dev.InputHush.Held || Dev.CheatConsole.OwnsEscape;

        internal bool OwnsTrail => StillOwned();
        internal bool BlockedForTrail => Paused;

        private Plan.Point Occupied
        {
            get
            {
                if (!StillOwned()) return new Plan.Point(float.NaN,0f,0f);
                var p = _hero.transform.position;
                // Hero pivot may lie above the floor; the narrow NavMesh
                // sample tolerance is for spawn feet, not this player probe.
                return OnForestFloor(p,1.65f) ? Read(p) : new Plan.Point(float.NaN,0f,0f);
            }
        }

        // No synthesized observation is made from Occupied. A caller must
        // authenticate a real material or hunter cue at that exact map tile.
        internal bool Observe(string uniqueId, Cell cueTile, Plan.Evidence evidence, bool witnessed,
                              string knownObserver = null) =>
            // This development safety slice tests A-side approach only.
            // B remains a usable escape, never a second entry for a wave.
            !Paused && cueTile.X == Layout.Entry.X
            && _plan.Observe(uniqueId,cueTile,evidence,witnessed,knownObserver);

        internal void LoseContact(Cell cueTile) => _plan.LoseContact(cueTile);
        internal bool Tick(float activeSeconds) => _plan.Advance(Occupied,activeSeconds,Paused);
        internal string PendingCue => _plan.WarningFor(Occupied,Paused);
        internal bool ConfirmPerceivedCue(string id) => _plan.ConfirmDelivered(Occupied,Paused,id);
        internal bool TryPlan(out IReadOnlyList<Plan.Placement> slots) =>
            _plan.TryPlan(Occupied,Paused,ProveSlot,out slots);

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Deliberately has no caller. An approved development-only observer
        // must drive the actual evidence/warning before this can be used.
        internal bool TryCreateVisuals(PrologueForestHeroWalking owner, out ForestHunterVisualGroup group)
        {
            group = null;
            if (owner == null || !owner.isActiveAndEnabled || owner.gameObject.scene != _scene
                || !TryPlan(out var positions))
                return false;
            var companions = owner.GetComponent<PrologueForestCompanionWalking>();
            if (!ForestHunterVisualGroup.TryStage(owner.transform, _manifest, positions,
                () => owner != null && owner.isActiveAndEnabled && StillOwned(),
                p => !Paused && OffCamera(p) && OnForestFloor(p)
                    && (companions == null || !companions.OccupiesVisualSlot(p, .76f)),
                out group)) return false;
            // The group is already published from the authenticated receipt.
            // Check current player floor for motion, not an offscreen spawn
            // veto; entering the player's view is intended after admission.
            group.BeginMarch(() => Paused, () => {
                var current = Occupied;
                return current.FinitePosition ? (Vector3?)World(current) : null;
            }, StepOnWalkable, p => companions == null || !companions.OccupiesVisualSlot(p,.76f));
            return true;
        }

        private Vector3? StepOnWalkable(Vector3 from,Vector3 desired)
        {
            const int walkable = 1 << 0;
            if (!StillOwned() || Paused || !OnForestFloor(from) || !OnForestFloor(desired)
                || !NavMesh.SamplePosition(from,out var start,.075f,walkable)
                || !NavMesh.SamplePosition(desired,out var end,.075f,walkable)
                || (from-start.position).sqrMagnitude > .0025f
                || NavMesh.Raycast(start.position,end.position,out _,walkable)
                || !OnForestFloor(end.position)) return null;
            // NavMesh.Raycast follows connected walkable polygons and detects
            // an intervening boundary. A sample on each side alone cannot.
            return end.position;
        }
#endif

        private Plan.NavProof ProveSlot(Plan.Point slot, Plan.Point target)
        {
            if (!StillOwned() || Paused
                || !NavMesh.SamplePosition(World(slot),out var start,Plan.MaximumSnap,NavMesh.AllAreas)
                || !NavMesh.SamplePosition(World(target),out var end,Plan.MaximumSnap,NavMesh.AllAreas)
                || !OffCamera(start.position)) return null;
            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(start.position,end.position,NavMesh.AllAreas,path)
                || path.status != NavMeshPathStatus.PathComplete) return null;
            var corners = path.corners;
            if (corners == null || corners.Length < 2 || corners.Length > 128 || !OffCamera(corners[0]))
                return null;

            var samples = new List<Plan.Point>();
            for (int corner = 0; corner < corners.Length; corner++)
            {
                var b = corners[corner];
                if (corner != 0)
                {
                    var a = corners[corner-1];
                    float distance = Vector3.Distance(a,b);
                    if (float.IsNaN(distance) || float.IsInfinity(distance) || distance > 60f) return null;
                    int segments = Math.Max(1,(int)Math.Ceiling(distance/.2f));
                    for (int k = 1; k < segments; k++)
                    {
                        var intermediate = Vector3.Lerp(a,b,(float)k/segments);
                        if (!OnForestFloor(intermediate)) return null;
                        samples.Add(Read(intermediate));
                    }
                }
                if (samples.Count > 1480 || !OnForestFloor(b)) return null;
                samples.Add(Read(b));
            }
            return new Plan.NavProof(complete:true,hidden:true,samples:samples.AsReadOnly());
        }

        private bool OnForestFloor(Vector3 p, float maxDown = .40f) =>
            Physics.Raycast(p + new Vector3(0f,.22f,0f),Vector3.down,out var ground,maxDown,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
            && ground.collider != null && ground.collider.gameObject.scene == _scene;

        private bool OffCamera(Vector3 p)
        {
            var active = Camera.allCameras;
            if (active == null || active.Length == 0) return false;
            // Conservative envelope for a future rig, no occlusion guessed
            // inside a frustum. The top-down technical camera may veto all slots.
            var footprint = new Bounds(p + new Vector3(0f,1f,0f),new Vector3(2f,3f,2f));
            foreach (var camera in active)
            {
                if (camera == null || !camera.isActiveAndEnabled || camera.gameObject.scene != _scene
                    || GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(camera),footprint))
                    return false;
            }
            return true;
        }

        private static Plan.Point Read(Vector3 p) => new Plan.Point(p.x,p.y,p.z);
        private static Vector3 World(Plan.Point p) => new Vector3(p.X,p.Y,p.Z);
    }
}
