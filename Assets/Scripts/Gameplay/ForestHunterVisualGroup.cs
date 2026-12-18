#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Sinbinder.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using Layout = Sinbinder.Utilets.PrologueForestGreyboxLayout;
using Plan = Sinbinder.Gameplay.ForestPursuitPlacement;

namespace Sinbinder.Gameplay
{
    // Navigation-checked renderer projection of the exact admitted manifest. This is
    // neither a Warrior nor a battle: no decision logic, damage, faction,
    // orders, body registration, save writes, or gameplay-facing feedback.
    internal sealed class ForestHunterVisualGroup : MonoBehaviour, IDisposable
    {
        private sealed class Published { }
        private static readonly ConditionalWeakTable<IReadOnlyList<ForestHunterDeparture>, Published> Seen = new();
        private const float Separation = .76f;
        private Func<bool> _owns;
        private Scene _scene;
        private bool _disposed;
        // This adapter may march only its already-published renderer copies.
        // Keep the original group formation. There is no local avoidance, AI,
        // contact damage, collision layer or gate to win/lose the encounter.
        private Func<bool> _motionPaused;
        private Func<Vector3?> _target;
        private Func<Vector3,Vector3,Vector3?> _stepOnNav;
        private Func<Vector3,bool> _clearOfCompanions;
        private bool _endedMarch, _walking;
        private Vector3[] _next;
        private float[] _lanes;
        private const float Speed = 2.6f, RearClearance = 1.65f;
        private static readonly int IdleState = Animator.StringToHash("Base Layer.Idle");
        private static readonly int WalkState = Animator.StringToHash("Base Layer.Walk");

        internal readonly struct ActorView
        {
            internal readonly string BodyId, SoulId, PersonId;
            internal readonly Transform Visual;
            internal readonly Animator Motion;
            internal ActorView(ForestHunterBody.Prepared source, Transform visual)
            {
                BodyId = source.BodyId;
                SoulId = source.Soul.Id;
                PersonId = source.Soul.PersonId;
                Visual = visual;
                Motion = visual.GetComponentInChildren<Animator>(true);
            }
        }

        private IReadOnlyList<ActorView> _actors = Array.Empty<ActorView>();
        internal IReadOnlyList<ActorView> Actors => _actors;

        // Called only after the scoped pursuit probe accepts the real route.
        // Recheck every condition once more before enabling the inactive root.
        internal static bool TryStage(Transform owner, IReadOnlyList<ForestHunterDeparture> manifest,
            IReadOnlyList<Plan.Placement> positions, Func<bool> owns, Func<Vector3, bool> approvedPoint,
            out ForestHunterVisualGroup group)
        {
            group = null;
            if (owner == null || !owner.gameObject.activeInHierarchy || owns == null || approvedPoint == null
                || !owns() || owner.gameObject.scene != SceneManager.GetActiveScene()
                || manifest == null || manifest.Count == 0 || positions == null || manifest.Count != positions.Count
                || Seen.TryGetValue(manifest, out _))
                return false;

            var scene = owner.gameObject.scene;
            if (!SquadRoster.TryReadForestHunters(scene.name, scene.handle, out var admitted)
                || !ReferenceEquals(manifest, admitted)
                || !SquadRoster.TryReadForestCompanions(scene.name, scene.handle, out var companions))
                return false;

            bool IdentityFree(string body, string soul, string person)
            {
                foreach (var actor in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsInactive.Include,
                                                                                 FindObjectsSortMode.None))
                    if (actor.gameObject.scene == scene && (actor.Id == body || actor.Soul?.Id == soul
                        || actor.Soul?.PersonId == person)) return false;
                foreach (var companion in companions)
                    if (companion.BodyId == body || companion.SoulId == soul || companion.PersonId == person)
                        return false;
                return true;
            }

            if (!ForestHunterBody.TryPrepare(manifest, IdentityFree, out var exact)) return false;
            var points = new Vector3[exact.Count];
            for (int i = 0; i < points.Length; i++)
            {
                if (positions[i].BodyId != exact[i].BodyId || !positions[i].Position.FinitePosition)
                    return false;
                var p = positions[i].Position;
                points[i] = new Vector3(p.X, p.Y, p.Z);
                if (!approvedPoint(points[i])) return false;
                for (int j = 0; j < i; j++)
                    if ((points[i] - points[j]).sqrMagnitude < Separation * Separation) return false;
            }

            var bodyAsset = Resources.Load<GameObject>("Bodies/Living");
            var motion = Resources.Load<RuntimeAnimatorController>("Bodies/LivingMotion");
            if (bodyAsset == null || motion == null || bodyAsset.GetComponentsInChildren<MonoBehaviour>(true).Length != 0
                || bodyAsset.GetComponentsInChildren<Collider>(true).Length != 0)
                return false;

            var root = new GameObject("Forest hunter rig check");
            root.SetActive(false);
            root.transform.SetParent(owner, false);
            bool committed = false;
            try
            {
                var created = new List<ActorView>(exact.Count);
                for (int i = 0; i < exact.Count; i++)
                {
                    if (!TryBuild(root.transform, bodyAsset, motion, exact[i], points[i], out var visual))
                        return false;
                    created.Add(new ActorView(exact[i], visual));
                }

                if (!owns() || owner == null || !owner.gameObject.activeInHierarchy
                    || root.scene != scene || !SceneManager.GetActiveScene().Equals(scene)
                    || Seen.TryGetValue(manifest, out _))
                    return false;
                foreach (var point in points)
                    if (!approvedPoint(point)) return false;

                group = root.AddComponent<ForestHunterVisualGroup>();
                group._scene = scene;
                group._owns = owns;
                group._actors = created.AsReadOnly();
                // One detached visual batch per exact handoff, never another
                // clone after a later disable, re-open or same-cue callback.
                Seen.Add(manifest, new Published());
                root.SetActive(true);
                committed = true;
                return true;
            }
            finally
            {
                if (!committed)
                {
                    root.SetActive(false);
                    Destroy(root);
                    group = null;
                }
            }
        }

        private static bool TryBuild(Transform root, GameObject bodyAsset, RuntimeAnimatorController controller,
            ForestHunterBody.Prepared source, Vector3 at, out Transform visual)
        {
            visual = null;
            if (!HunterSquadSpawner.TryForestVisualShape(source.Soul.Trade, source.Legendary,
                    out var height, out var girth))
                return false;

            var model = Instantiate(bodyAsset, root, false);
            model.name = source.Soul.Name; // existing name, never derived from rank or slot
            model.transform.position = at;
            model.transform.localRotation = Quaternion.identity;
            float width = height * (girth / .5f);
            model.transform.localScale = new Vector3(width, height, width);
            var surface = model.GetComponentInChildren<SkinnedMeshRenderer>(true);
            var animator = model.GetComponentInChildren<Animator>(true);
            if (surface == null || surface.sharedMesh == null || animator == null) return false;
            animator.applyRootMotion = false;
            animator.runtimeAnimatorController = controller;

            foreach (var item in RankClothing(source.Soul.Trade, source.Legendary))
                if (Wardrobe.WearStaged(model, item) == null) return false;

            // Defensive: retain no physical body or runtime C# component in
            // either the imported shell or any instantiated garment.
            if (model.GetComponentsInChildren<MonoBehaviour>(true).Length != 0
                || model.GetComponentsInChildren<Collider>(true).Length != 0)
                return false;

            visual = model.transform;
            return true;
        }

        internal static IEnumerable<string> RankClothing(Trade rank, bool legendary)
        {
            // Only non-combat pieces from the Living branch of Wardrobe.For.
            // No naked fallback, guessed weapon, loot, role bonus or banner.
            switch (rank)
            {
                case Trade.OrderHunter: yield return "Hood"; yield return "Quiver"; break;
                case Trade.Tracker: yield return "Hood"; yield return "Cloak"; break;
                case Trade.Inquisitor:
                    yield return "InquisitorCap"; yield return "Tabard";
                    yield return "PauldronLeft"; yield return "PauldronRight";
                    break;
                case Trade.Catcher: yield return "WideHat"; yield return "Net"; break;
            }
            if (legendary && rank != Trade.Tracker) yield return "Cloak";
        }

        internal void BeginMarch(Func<bool> paused, Func<Vector3?> target,
            Func<Vector3,Vector3,Vector3?> stepOnNav, Func<Vector3,bool> clearOfCompanions)
        {
            if (_disposed || _target != null || paused == null || target == null
                || stepOnNav == null || clearOfCompanions == null) return;
            _motionPaused = paused; _target = target; _stepOnNav = stepOnNav;
            _clearOfCompanions = clearOfCompanions; _next = new Vector3[_actors.Count];
            _lanes = new float[_actors.Count];
            for (int i=0;i<_actors.Count;i++) _lanes[i] = _actors[i].Visual.position.x;
        }

        private static bool Finite(Vector3 p) => !float.IsNaN(p.x) && !float.IsNaN(p.y)
            && !float.IsNaN(p.z) && !float.IsInfinity(p.x) && !float.IsInfinity(p.y)
            && !float.IsInfinity(p.z);

        internal void StepMarch(float dt)
        {
            if (_disposed || _target == null) return;
            if (_owns == null || !_owns() || _scene != SceneManager.GetActiveScene())
            { Dispose(); return; }
            if (_endedMarch || _motionPaused() || !(dt > 0f) || float.IsInfinity(dt))
            { Animate(false); return; }

            var target = _target();
            if (!target.HasValue || !Finite(target.Value))
            { _endedMarch = true; Animate(false); return; }
            var hero = target.Value;
            // Once the escaped body steps off the direct route, the hunters
            // cannot reacquire it by omniscience. Remain where they were seen.
            var size = Layout.TileSize;
            if (Math.Abs(hero.x - Layout.Entry.X*size) >= size*.5f
                || hero.z <= (Layout.Fork.Z + .5f)*size || hero.z >= (Layout.Join.Z - .5f)*size)
            { _endedMarch = true; Animate(false); return; }
            float front = float.NegativeInfinity;
            foreach (var actor in _actors)
            {
                if (actor.Visual == null || !actor.Visual.gameObject.activeInHierarchy || !Finite(actor.Visual.position))
                { Dispose(); return; }
                front = Math.Max(front, actor.Visual.position.z);
            }
            // Stop the foremost rank inside A, never on the rejoin/gate or
            // inside the player's body. Clamp hitches instead of warping.
            float ceiling = Math.Min((Layout.Join.Z - 1)*size, hero.z - RearClearance);
            float d = Math.Min(Speed*Math.Min(dt,.08f), ceiling-front);
            if (d <= .0001f) { Animate(false); return; }

            for (int i=0; i<_actors.Count; i++)
            {
                var p = _actors[i].Visual.position;
                var want = new Vector3(_lanes[i],p.y,p.z+d);
                var probe = _stepOnNav(p,want);
                if (!probe.HasValue || !Finite(probe.Value) || Math.Abs(probe.Value.y-p.y) > .12f
                    || Math.Abs(probe.Value.x-want.x) > .01f || Math.Abs(probe.Value.z-want.z) > .01f
                    || probe.Value.z <= p.z || probe.Value.z > ceiling+.0001f
                    || Math.Abs(probe.Value.x-Layout.Entry.X*size) >= size*.5f
                    || (probe.Value-hero).sqrMagnitude < RearClearance*RearClearance
                    || !_clearOfCompanions(probe.Value))
                { Animate(false); return; }
                _next[i] = probe.Value;
                for(int j=0;j<i;j++)
                    if ((_next[j]-_next[i]).sqrMagnitude < Separation*Separation)
                    { Animate(false); return; }
            }
            if (!_owns() || _scene != SceneManager.GetActiveScene()) { Dispose(); return; }
            if (_motionPaused()) { Animate(false); return; }
            // No member moves if any lane didn't prove this frame's step.
            for (int i=0;i<_actors.Count;i++)
            {
                _actors[i].Visual.rotation = Quaternion.identity; // authored march direction: world +Z
                _actors[i].Visual.position = _next[i];
            }
            Animate(true);
        }

        private void Animate(bool walking)
        {
            if (_walking == walking) return;
            _walking = walking;
            int state = walking ? WalkState : IdleState;
            foreach (var actor in _actors)
                if (actor.Motion != null && actor.Motion.HasState(0,state))
                    actor.Motion.CrossFadeInFixedTime(state,.10f,0);
        }

        private void Update()
        {
            if (_disposed) return;
            if (_owns == null || SceneManager.GetActiveScene() != _scene || !_owns()) { Dispose(); return; }
            StepMarch(Time.deltaTime);
        }

        private void OnDisable()
        {
            if (!_disposed) Dispose();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _owns = null; _target = null; _motionPaused = null; _stepOnNav = null; _clearOfCompanions = null; _next = null; _lanes = null;
            _actors = Array.Empty<ActorView>();
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
    }
}
#endif
