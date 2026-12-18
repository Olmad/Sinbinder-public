using System.Collections.Generic;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using Sinbinder.Gameplay;

namespace Sinbinder.Utilets
{
    /// <summary>Checks authored components only. Never opens, edits or saves scenes.</summary>
    internal static class PrologueForestRigPreflight
    {
        private const string Menu = "Sinbinder/Тесты/Проверить управление в сцене леса";
        private const string ForestScene = "Prologue_ForestTransition";

        [MenuItem(Menu)]
        private static void Run()
        {
            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || !scene.IsValid() ||
                !scene.isLoaded || scene.name != ForestScene)
            {
                Debug.LogWarning("[ЛЕС] Выйдите из Play Mode и сделайте сцену " +
                    ForestScene + " активной. Другие сцены не проверяются.");
                return;
            }

            var errors = Check(scene);
            if (errors.Count == 0)
                Debug.Log("[ЛЕС] Компоненты управления на месте. Спавн Греховода, навигацию " +
                    "по маршруту и ввод ещё нужно проверить в Play Mode.");
            else
                Debug.LogWarning("[ЛЕС] Сцена не готова для прогона управления:\n• " +
                    string.Join("\n• ", errors));
        }

        internal static List<string> Check(Scene scene)
        {
            var roots = scene.GetRootGameObjects();
            var errors = new List<string>();

            var main = Active<Camera>(roots).Where(c => c.CompareTag("MainCamera")).ToArray();
            var rigs = Active<RTS_Camera>(roots).ToArray();
            var camera = main.Length == 1 ? main[0] : null;
            if (camera == null || camera.orthographic || rigs.Length != 1 ||
                rigs[0].gameObject != camera.gameObject)
                errors.Add("Нужна одна активная перспективная MainCamera с единственным активным RTS_Camera в сцене.");

            if (!Active<NavMeshSurface>(roots).Any(surface => surface.navMeshData != null ||
                    surface.TryGetComponent<GroundNavMesh>(out var baker) && baker.isActiveAndEnabled))
                errors.Add("Нужен активный NavMeshSurface с запечёнными данными или активным GroundNavMesh на том же объекте.");

            var events = Active<EventSystem>(roots).ToArray();
            if (events.Length != 1 || !events[0].GetComponents<BaseInputModule>().Any(input => input.isActiveAndEnabled))
                errors.Add("Для мини-карты нужен один активный EventSystem с активным модулем ввода.");

            if (Active<PrologueForestGreyboxProbe>(roots).Any())
                errors.Add("Отключите технический PrologueForestGreyboxProbe: иначе он тоже читает WASD.");

            return errors;
        }

        private static IEnumerable<T> Active<T>(IEnumerable<GameObject> roots) where T : Behaviour
            => roots.SelectMany(root => root.GetComponentsInChildren<T>(true))
                .Where(component => component.isActiveAndEnabled);
    }
}
