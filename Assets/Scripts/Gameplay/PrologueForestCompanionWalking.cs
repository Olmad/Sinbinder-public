#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Sinbinder.Core;

namespace Sinbinder.Gameplay
{
    // A disposable visual projection only. No character, soul, inventory,
    // attack, relationship or persistence object is created here.
    [DefaultExecutionOrder(-60)]
    internal sealed class PrologueForestCompanionWalking : MonoBehaviour
    {
        private const float Gap = 1.45f;
        private const float SpawnClearance = .9f;
        private const float SampleRadius = .33f;
        private const float TickSeconds = .22f;
        private const int Walkable = 1 << 0;
        // Lower priority than the native hero (NavMeshAgent default 50).
        // These non-colliding visuals may yield, but should not make him yield.
        private const int VisualAvoidancePriority = 99;
        private static readonly int Idle = Animator.StringToHash("Base Layer.Idle");
        private static readonly int Walk = Animator.StringToHash("Base Layer.Walk");

        private sealed class Figure
        {
            internal readonly SquadRoster.ForestCompanion Source;
            internal readonly Transform Root;
            internal readonly NavMeshAgent Agent;
            internal readonly Animator Animator;
            internal int Played = -1;
            internal Figure(SquadRoster.ForestCompanion source, Transform root,
                            NavMeshAgent agent, Animator animator)
            { Source = source; Root = root; Agent = agent; Animator = animator; }
        }

        private readonly List<Figure> _figures = new();
        private readonly CompanionTrail _trail = new();
        private SinbinderPlayer _hero;
        private Transform _figuresRoot;
        private NavMeshAgent _leaderAgent;
        private IReadOnlyList<SquadRoster.ForestCompanion> _captured;
        private int _next;
        private float _pollAt;

        internal static void Install(PrologueForestHeroWalking host, SinbinderPlayer hero)
        {
            if (host == null || !host.isActiveAndEnabled || hero == null
                || hero.gameObject.scene != host.gameObject.scene
                || hero != SinbinderPlayer.Instance || SaveSystem.Arriving || Commitment.On)
                return;
            var scene = host.gameObject.scene;
            if (scene != SceneManager.GetActiveScene()
                || !SquadRoster.TryReadForestCompanions(scene.name, scene.handle, out var captured)
                || captured.Count == 0 || host.GetComponent<PrologueForestCompanionWalking>() != null)
                return;

            var slice = host.gameObject.AddComponent<PrologueForestCompanionWalking>();
            slice._hero = hero;
            slice._leaderAgent = hero.GetComponent<NavMeshAgent>();
            slice._captured = captured;
            slice._figuresRoot = new GameObject("Forest companion visuals").transform;
            slice._figuresRoot.SetParent(host.transform, false);
            slice._trail.Observe(hero.transform.position);
        }

        private void Update()
        {
            var scene = gameObject.scene;
            if (_figuresRoot == null || _captured == null || _hero == null || _hero.IsDead
                || _hero != SinbinderPlayer.Instance
                || _hero.gameObject.scene != scene || scene != SceneManager.GetActiveScene()
                || Commitment.On || SaveSystem.Arriving
                || !SquadRoster.IsSettledForestScene(scene.name, scene.handle))
            {
                // Hide actors this frame, before Unity processes Destroy. The
                // hero's exit adapter runs first and can have accepted a load.
                DeactivateFigures();
                Destroy(this);
                return;
            }

            // An input hush or modal may open while game time is still running.
            // Holding only the next repath is not enough: agents would keep
            // their old destinations. Clear before considering a new route.
            if (Time.timeScale <= 0f || Dev.InputHush.Held || Dev.CheatConsole.OwnsEscape
                || UI.Modal.Any || GamePauseController.Instance?.IsPaused == true
                || _leaderAgent == null || !_leaderAgent.enabled || !_leaderAgent.isOnNavMesh)
            {
                foreach (var figure in _figures) Stop(figure.Agent);
                AnimateFigures();
                _pollAt = 0f;
                return;
            }

            float now = Time.time;
            _trail.Observe(_hero.transform.position);
            if (now < _pollAt)
            {
                AnimateFigures();
                return;
            }
            _pollAt = now + TickSeconds;

            // Advance at most one new visual per tick. Followers enter when
            // there is real space behind the hero, never stacked at the start.
            if (_next < _captured.Count
                && _trail.TryBehind((_figures.Count + 1) * Gap, out var entry)
                && TrySample(entry, out var at) && ClearOfActors(at)
                && HasPath(at, _hero.transform.position))
            {
                var source = _captured[_next++];
                if (!TryBuild(source, at, out var figure))
                    Debug.LogWarning("[FOREST TEST] Captured companion has no verified visual rig: "
                                     + source.BodyId, this);
                else
                    _figures.Add(figure);
            }

            for (int i = 0; i < _figures.Count; i++)
            {
                var figure = _figures[i];
                var agent = figure.Agent;
                if (agent == null || !agent.enabled || !agent.isOnNavMesh) continue;
                if (!_trail.TryBehind((i + 1) * Gap, out var point)
                    || !TrySample(point, out var target)
                    || !HasPath(figure.Root.position, target))
                {
                    Stop(agent);
                    continue;
                }
                if (!agent.hasPath || (agent.destination - target).sqrMagnitude > .09f)
                {
                    if (!agent.SetDestination(target))
                    {
                        Stop(agent);
                        continue;
                    }
                }
                agent.isStopped = false;
            }
            AnimateFigures();
        }

        private static void Stop(NavMeshAgent agent)
        {
            if (agent == null || !agent.enabled || !agent.isOnNavMesh) return;
            agent.isStopped = true;
            if (agent.hasPath || agent.pathPending) agent.ResetPath();
        }

        internal bool OccupiesVisualSlot(Vector3 point, float clearance)
        {
            foreach (var figure in _figures)
                if (figure.Root != null && figure.Root.gameObject.activeInHierarchy
                    && (figure.Root.position - point).sqrMagnitude < clearance * clearance)
                    return true;
            return false;
        }

        private bool ClearOfActors(Vector3 point)
        {
            if ((_hero.transform.position - point).sqrMagnitude < SpawnClearance * SpawnClearance)
                return false;
            foreach (var figure in _figures)
                if (figure.Root != null &&
                    (figure.Root.position - point).sqrMagnitude < SpawnClearance * SpawnClearance)
                    return false;
            return true;
        }

        private static bool TrySample(Vector3 point, out Vector3 at)
        {
            at = default;
            if (!NavMesh.SamplePosition(point, out var sampled, SampleRadius, Walkable)) return false;
            at = sampled.position;
            return true;
        }

        private static bool HasPath(Vector3 from, Vector3 to)
        {
            var path = new NavMeshPath();
            return NavMesh.CalculatePath(from, to, Walkable, path)
                && path.status == NavMeshPathStatus.PathComplete;
        }

        private bool TryBuild(SquadRoster.ForestCompanion source, Vector3 at, out Figure figure)
        {
            figure = null;
            string key = "Bodies/" + source.Shell;
            var prefab = Resources.Load<GameObject>(key);
            var motion = Resources.Load<RuntimeAnimatorController>(key + "Motion");
            if (prefab == null || motion == null) return false;

            var root = new GameObject(source.Name);
            root.transform.SetParent(_figuresRoot, false);
            root.transform.position = at;
            var visual = Instantiate(prefab, root.transform, false);
            var animator = visual.GetComponentInChildren<Animator>();
            if (animator == null || visual.GetComponentInChildren<SkinnedMeshRenderer>() == null)
            {
                root.SetActive(false);
                Destroy(root);
                return false;
            }

            // Same shell proportions as the camp, not a fallback cube.
            int stamp = Wardrobe.Stamp(source.Name);
            float height = (source.IsCommander || source.IsCandidate ? 1.5f : 1.2f)
                         * (.95f + (stamp % 6) * .02f);
            float thickness = .90f + ((stamp / 6) % 6) * .04f;
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = new Vector3(height * thickness, height, height * thickness);
            animator.applyRootMotion = false;
            animator.runtimeAnimatorController = motion;
            foreach (var piece in Appearance(source.Trade))
                Wardrobe.Wear(visual, piece);
            if (source.Legend) Wardrobe.Wear(visual, "Circlet"); // never invent a squad banner

            var agent = root.AddComponent<NavMeshAgent>();
            agent.radius = .35f;
            agent.height = 1.6f;
            agent.speed = 4.2f;
            agent.acceleration = 12f;
            agent.angularSpeed = 360f;
            agent.stoppingDistance = .25f;
            agent.areaMask = Walkable;
            agent.avoidancePriority = VisualAvoidancePriority;
            if (!agent.isOnNavMesh)
            {
                root.SetActive(false);
                Destroy(root);
                return false;
            }

            agent.isStopped = true; // advance only after a complete, accepted path
            figure = new Figure(source, root.transform, agent, animator);
            return true;
        }

        internal static IEnumerable<string> Appearance(Trade trade)
        {
            // Existing camp garment keys only. No equipment reconstruction or
            // guesses about which sword, flag or insignia was carried.
            switch (trade)
            {
                case Trade.Hunter:
                case Trade.OrderHunter: yield return "Hood"; yield return "Quiver"; break;
                case Trade.Peasant: yield return "StrawHat"; break;
                case Trade.Alchemist: yield return "Flasks"; break;
                case Trade.Mage:
                case Trade.Tracker: yield return "Hood"; yield return "Cloak"; break;
                case Trade.Inquisitor: yield return "InquisitorCap"; yield return "Tabard"; break;
                case Trade.Catcher: yield return "WideHat"; break;
            }
        }

        private void AnimateFigures()
        {
            foreach (var figure in _figures)
            {
                if (figure.Animator == null || figure.Agent == null) continue;
                int state = figure.Agent.enabled && figure.Agent.isOnNavMesh && !figure.Agent.isStopped
                    && figure.Agent.velocity.sqrMagnitude > .09f ? Walk : Idle;
                if (figure.Played == state) continue;
                if (figure.Animator.HasState(0, state))
                    figure.Animator.CrossFadeInFixedTime(state, .10f, 0);
                figure.Played = state;
            }
        }

        private void OnDisable() => DeactivateFigures();

        private void DeactivateFigures()
        {
            // Disposal is one-way, including an inspector disable/re-enable
            // in the same still-valid transit. Never attach a new actor to null.
            _captured = null;
            _hero = null;
            _leaderAgent = null;
            if (_figuresRoot == null) return;
            _figuresRoot.gameObject.SetActive(false);
            Destroy(_figuresRoot.gameObject);
            _figuresRoot = null;
        }
    }

    // Distance behind the actual traveled route, not a straight line
    // through rails. Long jumps invalidate traces rather than bridging them.
    internal sealed class CompanionTrail
    {
        private const float Spacing = .30f, Cutoff = 1.8f;
        private const int Limit = 160;
        private readonly List<Vector3> _points = new();

        internal void Observe(Vector3 position)
        {
            if (_points.Count != 0)
            {
                float d = (position - _points[_points.Count - 1]).sqrMagnitude;
                if (d > Cutoff * Cutoff) _points.Clear();
                else if (d < Spacing * Spacing) return;
            }
            _points.Add(position);
            if (_points.Count > Limit) _points.RemoveAt(0);
        }

        internal bool TryBehind(float distance, out Vector3 point)
        {
            point = default;
            if (!(distance > 0f) || float.IsInfinity(distance)) return false;
            for (int i = _points.Count - 1; i > 0; i--)
            {
                var newer = _points[i];
                var older = _points[i - 1];
                float length = Vector3.Distance(newer, older);
                if (distance <= length && length > .001f)
                {
                    point = Vector3.Lerp(newer, older, distance / length);
                    return true;
                }
                distance -= length;
            }
            return false;
        }
    }
}
#endif
