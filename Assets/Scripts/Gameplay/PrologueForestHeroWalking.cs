using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Sinbinder.Core;

namespace Sinbinder.Gameplay
{
    // Opt-in development slice only. The forest transit retains sole ownership
    // of the handoff; this adapter spawns no squad, writes no save and loads no scene.
    [DefaultExecutionOrder(-80)]
    public sealed class PrologueForestHeroWalking : MonoBehaviour
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [SerializeField] private PrologueForestExit _exit;
        [SerializeField] private Camera _camera;

        [SerializeField] private Collider _pocketBack;
        [SerializeField] private Transform _pocketDetail;
        private float _pocketReadUntil;

        private SinbinderPlayer _hero;
        private PlayerWalk _walk;
        private RTS_Camera _view;
        private PrologueForestTrailDriver _trail;
        private bool _recoveryViewReleased;
        private bool _recoveryMouseReady;
        private bool _failed;
        private bool _exitRejected;
        private bool _restartInterrupted;
        private const float GateRadius = 1.1f;

        private bool Settled()
        {
            var scene = gameObject.scene;
            return scene == SceneManager.GetActiveScene() && !SaveSystem.Arriving
                && !Commitment.On && SquadRoster.IsSettledForestScene(scene.name, scene.handle);
        }

        private void Start()
        {
            // Loading the generated scene in isolation is an inspection, never a new journey.
            if (!Settled()) return;
            if (SinbinderPlayer.Exists || _exit == null || _camera == null
                || _exit.gameObject.scene != gameObject.scene || _camera.gameObject.scene != gameObject.scene
                || _camera != Camera.main || _camera.GetComponent<RTS_Camera>() != null
                || !TryEntry(out var at))
            {
                _failed = true;
                Debug.LogWarning("[FOREST TEST] Hero walking unavailable: invalid setup or no complete NavMesh path to the gate.", this);
                return;
            }

            _hero = SinbinderPlayer.Spawn(at, transform);
            if (_hero == null || _hero.gameObject.scene != gameObject.scene)
            {
                _failed = true;
                return;
            }

            // This slice verifies walking and camera only. Don't expose actions
            // whose gameplay cannot be written back from the forest handoff yet.
            Disable<FirstPersonCombat>();
            Disable<AutoAttack>();
            Disable<SoulHarvester>();
            Disable<SatchelHands>();
            _walk = _hero.GetComponent<PlayerWalk>();
            if (!KeepHeroOnMesh()) return;
            var scene = gameObject.scene;
            if (!SquadRoster.TryBindForestHero(scene.name, scene.handle, _hero))
            {
                _failed = true;
                if (_walk != null) _walk.enabled = false;
                Debug.LogWarning("[FOREST TEST] Hero could not bind to this escape; walking disabled.", this);
                return;
            }
            if (_walk != null) _walk.enabled = !InputBlocked();
            RatBanner.Dress(_hero); // Cosmetic only; custody remains owned by RatBanner.
            PrologueForestCompanionWalking.Install(this, _hero);

            // RTS_Camera.Awake needs the tagged camera. Enable native input only
            // after the one real hero exists; the direct scene inspection stays passive.
            _view = _camera.gameObject.AddComponent<RTS_Camera>();
            _view.ShowRoleGuide = false; // Walking-only preview: neither combat role acts here.
            _view.Switch();
            _trail=PrologueForestTrailDriver.Open(this,_hero,_camera);
        }

        private void Disable<T>() where T : MonoBehaviour
        {
            var component = _hero.GetComponent<T>();
            if (component != null) component.enabled = false;
        }

        private bool TryEntry(out Vector3 at)
        {
            at = default;
            if (!NavMesh.SamplePosition(transform.position, out var entry, .45f, NavMesh.AllAreas)
                || !NavMesh.SamplePosition(_exit.transform.position - Vector3.up * .85f,
                                           out var gate, .45f, NavMesh.AllAreas))
                return false;
            var route = new NavMeshPath();
            if (!NavMesh.CalculatePath(entry.position, gate.position, NavMesh.AllAreas, route)
                || route.status != NavMeshPathStatus.PathComplete)
                return false;
            at = entry.position;
            return true;
        }

        private bool KeepHeroOnMesh()
        {
            var agent = _hero.GetComponent<NavMeshAgent>();
            if (agent != null && agent.enabled && agent.isOnNavMesh) return true;

            // Normal PlayerWalk can translate a body directly when it loses the
            // NavMesh. This test must not let that fallback bypass forest walls.
            if (_walk != null) _walk.enabled = false;
            _failed = true;
            Debug.LogWarning("[FOREST TEST] Hero left the NavMesh; walking disabled.", this);
            return false;
        }

        private static bool InputBlocked() => Dev.InputHush.Held || Dev.CheatConsole.OwnsEscape
            || UI.Modal.Any || GamePauseController.Instance?.IsPaused == true;

        private void OnDisable() => _trail?.Stop();

        private void LateUpdate()
        {
            if (_trail==null) return;
            if (_failed || _exitRejected || _restartInterrupted || !Settled()) { _trail.Stop(); return; }
            if (InputBlocked()) { _trail.Suspend(); return; }
            _trail.Tick(Time.deltaTime);
        }

        private void Update()
        {
            if (_restartInterrupted || !Settled())
            {
                if (_walk != null) _walk.enabled = false;
                return;
            }
            if (_failed)
            {
                ReleaseForRecovery();
                return;
            }
            if (_hero == null || _hero.IsDead)
            {
                if (_walk != null) _walk.enabled = false;
                return;
            }
            if (!KeepHeroOnMesh())
            {
                ReleaseForRecovery();
                return;
            }
            bool blocked = InputBlocked();
            if (_walk != null) _walk.enabled = !blocked && !_exitRejected;
            if (blocked) return;
            if (_exitRejected) ReleaseForRecovery();
            // Use the actor, never the overhead camera. Reject a remote Enter,
            // including after changing view or switching to tactical WASD.
            if (!NearGate() || !Input.GetKeyDown(KeyCode.Return)) return;
            _exit.ExitToCryptWithHero(_hero);
            _exitRejected = Settled();
            if (_exitRejected) ReleaseForRecovery();
        }

        // Only GearPanel's existing Interact arbitration offers/executes this. No key listener here.
        internal static void OfferPocket(System.Action<float, string, System.Action> offer)
        {
            var hero = SinbinderPlayer.Instance;
            if (offer == null || hero == null || hero.transform.parent == null) return;
            var walker = hero.transform.parent.GetComponent<PrologueForestHeroWalking>();
            if (walker == null || !walker.PocketTarget(out var miss)) return;
            offer(miss, Loc.T("F — осмотреть зарубки"), walker.ReadPocket);
        }

        private bool PocketTarget(out float miss)
        {
            miss = Gaze.Away;
            if (!isActiveAndEnabled || !Settled() || _failed || _exitRejected || _restartInterrupted
                || InputBlocked() || _hero == null || _hero != SinbinderPlayer.Instance || _hero.IsDead
                || _walk == null || !_walk.isActiveAndEnabled || _view == null || !_view.isActiveAndEnabled
                || !_view.FirstPersonNow || _camera == null || _camera != Camera.main || !_camera.isActiveAndEnabled
                || _camera.gameObject.scene != gameObject.scene || _hero.gameObject.scene != gameObject.scene
                || _pocketBack == null || !_pocketBack.enabled || !_pocketBack.gameObject.activeInHierarchy
                || _pocketBack.gameObject.scene != gameObject.scene || _pocketDetail == null
                || _pocketDetail.gameObject.scene != gameObject.scene || !_pocketDetail.gameObject.activeInHierarchy
                || _pocketDetail.childCount != 4 || Time.time < _pocketReadUntil) return false;
            var feet = _hero.transform.position;
            if (feet.x < -10.75f || feet.x > -9.05f || feet.z < 11.15f || feet.z > 12.85f) return false;
            var agent = _hero.GetComponent<NavMeshAgent>();
            if (agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh) return false;
            var target = _pocketDetail.position;
            float dx = target.x - feet.x, dz = target.z - feet.z;
            if (dx*dx + dz*dz > 1.65f*1.65f) return false;
            for (int i = 0; i < 4; i++)
            {
                var renderer = _pocketDetail.GetChild(i).GetComponent<Renderer>();
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy
                    || (_camera.cullingMask & (1 << renderer.gameObject.layer)) == 0) return false;
            }
            var eye = _camera.transform.position;
            var toMark = target - eye;
            var cameraOffset = eye - feet;
            if (cameraOffset.x*cameraOffset.x + cameraOffset.z*cameraOffset.z > .09f
                || cameraOffset.y < .25f || cameraOffset.y > 2.15f
                || Vector3.Angle(_camera.transform.forward, toMark) > 18f) return false;
            // The uncollidable marks sit 4 mm in front of their original solid rail.
            // Looking through another object/companion or from behind that rail is not an inspection.
            if (eye.x <= target.x || !Physics.Raycast(eye, toMark.normalized, out var hit,
                toMark.magnitude + .04f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                || hit.collider != _pocketBack || (hit.point - target).sqrMagnitude > .04f*.04f) return false;
            miss = Gaze.Miss(target, .13f);
            return miss < Gaze.Away;
        }

        private void ReadPocket()
        {
            if (!PocketTarget(out _)) return; // input tick always revalidates geometry and owner.
            _pocketReadUntil = Time.time + 3.5f;
        }

        private void ReleaseForRecovery()
        {
            if (_walk != null) _walk.enabled = false;
            // InputHush restores a listener's previous enabled state on release.
            // Wait until it no longer owns the input before our one-way handoff.
            if (InputBlocked()) return;
            if (!_recoveryViewReleased)
            {
                _recoveryViewReleased = true;
                // Use the native OnDisable cursor release. Never touch another
                // camera or reapply the cursor state while the panel is open.
                if (_view != null) _view.enabled = false;
                return;
            }
            if (!_recoveryMouseReady && !Input.GetMouseButton(0) && !Input.GetMouseButton(1))
                _recoveryMouseReady = true;
        }

        private bool NearGate()
        {
            if (_hero == null || _exit == null) return false;
            var offset = _hero.transform.position - (_exit.transform.position - Vector3.up * .85f);
            return offset.sqrMagnitude <= GateRadius * GateRadius;
        }

        private void OnGUI()
        {
            if (_restartInterrupted)
            {
                GUI.Label(new Rect(12f, 12f, Screen.width - 24f, 70f),
                    Loc.T("Возврат прерван. Остановите отдельный тестовый прогон."));
                return;
            }
            if (!Settled()) return;
            bool blocked = InputBlocked();
            if (blocked && !_failed && !_exitRejected) return;

            string text = Loc.T("ЛЕС · ТЕСТ ХОДЬБЫ · Без боёв. Спутники — визуальная проба.");
            if (_failed) text += "\n" + Loc.T("Греховод не появился: проверьте навигацию и консоль.");
            else if (_exitRejected) text += "\n" + Loc.T("Склеп не открылся. Enter у ворот: повторить.");
            else
            {
                var move = string.Join("/", Controls.Name(Act.Forward), Controls.Name(Act.Left),
                    Controls.Name(Act.Back), Controls.Name(Act.Right));
                var changeView = Controls.Name(Act.View);
                text += "\n" + (_view != null && _view.FirstPersonNow
                    ? Loc.F("{0}: ходьба · {1}: вид сверху", move, changeView)
                    : Loc.F("{0}: камера · {1}: от первого лица", move, changeView));
                if (NearGate()) text += "\n" + Loc.T("Enter: выйти в склеп");
            }
            GUI.Label(new Rect(12f, 12f, Screen.width - 24f, 90f), text);
            if (!_failed && !_exitRejected && !blocked && _hero != null && !_hero.IsDead && Time.time < _pocketReadUntil)
                GUI.Label(new Rect(12f, 106f, Screen.width - 24f, 54f),
                    Loc.T("Три зарубки. Нижняя обрывается у светлой жилки."));
            if (!blocked && !_failed && !_exitRejected) _trail?.Paint();

            if ((_failed || _exitRejected) && _recoveryMouseReady && !blocked) DrawRecovery();
        }

        private void DrawRecovery()
        {
            bool canRestart = SaveSystem.CanRestartPart && SaveSystem.Checkpoint?.Scene == RaidEvent.SceneName
                && Application.CanStreamedLevelBeLoaded(RaidEvent.HostOf(RaidEvent.SceneName));
            if (!canRestart)
            {
                GUI.Label(new Rect(12f, 105f, Screen.width - 24f, 50f),
                    Loc.T("Возврат к набегу недоступен. Остановите тестовый прогон."));
                return;
            }
            if (!GUI.Button(new Rect(12f, 105f, 188f, 30f), Loc.T("С начала доли"))) return;
            try
            {
                if (!SaveSystem.RestartPart())
                    Debug.LogWarning("[FOREST TEST] Raid checkpoint restart was not accepted.", this);
            }
            catch (System.Exception error)
            {
                // An interrupted restore may already have changed the outgoing scene.
                // Do not repeat requests against that state.
                _restartInterrupted = true;
                Debug.LogException(error, this);
            }
        }
#endif
    }
}
