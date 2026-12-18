using UnityEngine;
using UnityEngine.SceneManagement;
using Sinbinder.Core;

namespace Sinbinder.Gameplay
{
    // A technical walking marker, not SinbinderPlayer or a roster spawner.
    // Shipping players have no movement/exit behavior even if the level is
    // accidentally added to their scene list. The route gate itself is unchanged.
    [RequireComponent(typeof(CharacterController))]
    public sealed class PrologueForestGreyboxProbe : MonoBehaviour
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [SerializeField] private PrologueForestExit _exit;
        private CharacterController _body;
        private GUIStyle _partyStyle;
        private enum Recovery { None, ExitRejected, RestartRejected, RestartInterrupted }
        private Recovery _recovery;

        private void Awake() => _body = GetComponent<CharacterController>();

        private bool AtExit()
        {
            if (_exit == null) return false;
            var offset = transform.position - _exit.transform.position;
            offset.y = 0f;
            return offset.sqrMagnitude <= 1.1f * 1.1f;
        }

        private void Update()
        {
            // The dev console owns keys while open and through its closing frame.
            if (_recovery == Recovery.RestartInterrupted || Dev.InputHush.Held ||
                Dev.CheatConsole.OwnsEscape) return;
            float dx = (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1f : 0f)
                       - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1f : 0f);
            float dz = (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1f : 0f)
                       - (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1f : 0f);
            _body.SimpleMove(Vector3.ClampMagnitude(new Vector3(dx, 0f, dz), 1f) * 4f);

            // No early/remote automatic exit and no scene loading in this probe.
            if (AtExit() && Input.GetKeyDown(KeyCode.Return) && AtSettledForest())
            {
                _exit.ExitToCrypt();
                _recovery = AtSettledForest() ? Recovery.ExitRejected : Recovery.None;
            }
        }

        private bool AtSettledForest()
        {
            var scene = gameObject.scene;
            return _exit != null && _exit.gameObject.scene == scene && scene == SceneManager.GetActiveScene()
                && !SaveSystem.Arriving && SquadRoster.IsSettledForestScene(scene.name, scene.handle);
        }

        private static bool CanRestartRaid() =>
            SaveSystem.CanRestartPart && SaveSystem.Checkpoint?.Scene == RaidEvent.SceneName
            && Application.CanStreamedLevelBeLoaded(RaidEvent.HostOf(RaidEvent.SceneName));

        private void OnGUI()
        {
            float width = Screen.width - 24f;
            if (_recovery == Recovery.RestartInterrupted)
            {
                GUI.Label(new Rect(12f, 12f, width, 62f),
                    "ЛЕС · ТЕХНИЧЕСКИЙ ТЕСТ\nВозврат прерван. Остановите отдельный тестовый прогон: повтор отключён.");
                return;
            }

            string title = Loc.T("ЛЕС · ТЕХНИЧЕСКИЙ ТЕСТ");
            if (SaveSystem.Arriving || SquadRoster.PrologueForestLoadPending)
            {
                GUI.Label(new Rect(12f, 12f, width, 70f), title + "\n" + Loc.T("Идёт загрузка сцены."));
                return;
            }

            bool settled = AtSettledForest();
            string keys = settled
                ? Loc.T("WASD / стрелки: ходьба · Enter у ворот: выйти в склеп")
                : Loc.T("WASD / стрелки: ходьба");
            string mode = settled ? Loc.T("В лесу нет сохранений.")
                : Loc.T("Технический запуск · сюжетный переход недоступен.");
            GUI.Label(new Rect(12f, 12f, width, 70f), title + "\n" + keys + "\n" + mode);
            if (!settled) return;

            var scene = gameObject.scene;
            if (SquadRoster.TryDescribeForestParty(scene.name, scene.handle, out var party))
            {
                _partyStyle ??= new GUIStyle(GUI.skin.label) { wordWrap = true };
                float y = _recovery == Recovery.None ? 76f : 205f;
                GUI.Label(new Rect(12f, y, width, 80f), party, _partyStyle);
            }
            if (_recovery == Recovery.None) return;

            GUI.Label(new Rect(12f, 82f, width, 24f), "Склеп не открылся. Enter у ворот: повторить.");
            if (!CanRestartRaid())
            {
                GUI.Label(new Rect(12f, 108f, width, 42f),
                    "Возврат к набегу недоступен. Остановите тест; после исправления начните набег заново.");
                return;
            }

            GUI.Label(new Rect(12f, 108f, width, 24f), "Возврат начнёт набег заново.");
            if (GUI.Button(new Rect(12f, 134f, 188f, 30f), Loc.T("С начала доли")))
            {
                try
                {
                    _recovery = SaveSystem.RestartPart() ? Recovery.None : Recovery.RestartRejected;
                }
                catch (System.Exception error)
                {
                    // ReturnTo may have restored in-memory state before Unity throws.
                    // Do not claim that the forest has rolled back or make a second request.
                    _recovery = Recovery.RestartInterrupted;
                    Debug.LogException(error, this);
                }
            }

            if (_recovery == Recovery.RestartRejected)
                GUI.Label(new Rect(12f, 170f, width, 24f), "Возврат не начался. Проверьте консоль.");
        }
#endif
    }
}
