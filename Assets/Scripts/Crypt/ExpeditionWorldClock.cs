// One lifetime owner for expedition world-time across Unity scenes.
// Does NOT grant rewards in remote scenes or bypass the game's pause.
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Sinbinder.Crypt
{
    /// <summary>
    /// Drives active journeys even when the crypt expedition table has
    /// been unloaded. Stage transitions and real AOS combat can happen
    /// remotely; homecoming is held until the actual crypt board and
    /// player inventory exist. A returning party never materializes in
    /// the wrong scene and never gets loot without a recipient.
    /// </summary>
    public sealed class ExpeditionWorldClock : MonoBehaviour
    {
        private static ExpeditionWorldClock _instance;
        private MissionBoard _offscreenBoard;

        public static bool IsRunning => _instance != null &&
            _instance.isActiveAndEnabled;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (_instance != null) return;
            var go = new GameObject("Expedition world clock");
            DontDestroyOnLoad(go);
            go.AddComponent<ExpeditionWorldClock>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            // A real MissionBoard has all the existing AOS resolver paths.
            // Keep the service proxy on an INACTIVE child: ordinary scene
            // lookups for MissionBoard must find the real crypt table, not
            // accidentally bind its UI to this persistent background service.
            var proxy=new GameObject("Offscreen expedition resolver");
            proxy.transform.SetParent(transform,false);
            proxy.SetActive(false);
            _offscreenBoard=proxy.AddComponent<MissionBoard>();
        }

        /// <summary>
        /// Настоящая доска вылазок этой сцены без карты склепа — полигон (Crypt_Test): там своя доска и место сбора
        /// отряда, и отряд, посланный оттуда, висел «возвращается», пока игрок не придёт в склеп (автор, 26.11:
        /// «экспедиции отправляются и не возвращаются… отряд ждал в полигоне»). Служебная доска часов — не в сцене.
        /// </summary>
        private MissionBoard SceneBoard()
        {
            var scene = SceneManager.GetActiveScene();
            foreach (var b in Object.FindObjectsByType<MissionBoard>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (b != null && b != _offscreenBoard && b.gameObject.scene == scene) return b;
            return null;
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private void Update()
        {
            bool hasExpeditions = MissionBoard.Journeys.Count > 0 || MissionBoard.HasPendingPayouts;
            if (Time.deltaTime <= 0f || (!hasExpeditions && !Gameplay.CampCardPayouts.HasPending))
                return;
            // Merely opening the main menu must not simulate the previous
            // game's party or overwrite the last legitimate autosave.
            // The clock advances only when a player or playable crypt scene
            // actually exists, not on empty boot/loading/menu scenes.
            if (!Gameplay.SinbinderPlayer.Exists && CryptMap.Board == null)
                return;
            if (Gameplay.CampCardPayouts.HasPending)
                Gameplay.CardTable.DeliverPendingPayouts();
            if (!hasExpeditions) return;

            // Only the crypt is allowed to settle its returning squads and
            // physical loot. Other scenes can advance time and resolve AOS
            // without reactivating or destroying local scene warriors.
            var activeCrypt = Object.FindFirstObjectByType<CryptMap>();
            MissionBoard deliveryBoard = activeCrypt != null
                ? CryptMap.Board : SceneBoard();
            if (deliveryBoard != null &&
                (deliveryBoard.gameObject.scene != SceneManager.GetActiveScene() ||
                 Gameplay.PersonalExpedition.Active))
                deliveryBoard = null;

            var resolver = deliveryBoard != null
                ? deliveryBoard : _offscreenBoard;
            if (resolver != null)
                resolver.AdvanceJourneys(Time.deltaTime,
                    canDeliver: deliveryBoard != null);
        }
    }
}
