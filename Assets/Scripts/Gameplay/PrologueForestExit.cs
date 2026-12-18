using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using Sinbinder.Core;

namespace Sinbinder.Gameplay
{
    // No scene is added by this candidate. Bind ExitToCrypt once at the
    // graybox exit; it cannot spend a handoff from a direct editor launch.
    public sealed class PrologueForestExit : MonoBehaviour
    {
        internal static bool TryDepart(Scene scene)
        {
            if (!(Application.isEditor || Debug.isDebugBuild) || SaveSystem.Arriving
                || Commitment.On || scene != SceneManager.GetActiveScene())
                return false;

            return SquadRoster.TryBeginForestTransit(scene.name, true, Environment.GetCommandLineArgs(),
                                                     Application.CanStreamedLevelBeLoaded, RequestLoad,
                                                     () => RaidEvent.CaptureForestHunters(scene));
        }

        public void ExitToCrypt() => ExitToCryptWithHero(null);

        internal void ExitToCryptWithHero(SinbinderPlayer hero)
        {
            var scene = gameObject.scene;
            if (scene != SceneManager.GetActiveScene() ||
                !SquadRoster.TryFinishForestTransit(scene.name, scene.handle, RequestLoad, hero))
            {
                Debug.Log("[FOREST TEST] No accepted crypt request. Retry this exit or use the previous checkpoint.");
                return;
            }

            GamePauseController.Instance?.Resume();
        }

        private static bool RequestLoad(string target)
        {
            try
            {
                return SceneManager.LoadSceneAsync(target, LoadSceneMode.Single) != null;
            }
            catch (Exception error) when (error is ArgumentException ||
                                          error is InvalidOperationException || error is UnityException)
            {
                Debug.LogWarning($"[FOREST TEST] Scene request rejected: {target}. {error.Message}");
                return false;
            }
        }
    }
}
