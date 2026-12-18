#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Sinbinder.Gameplay;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using Layout = Sinbinder.Utilets.PrologueForestGreyboxLayout;

namespace Sinbinder.Utilets
{
    // Separate local QA lane. Never modifies the standard build's scenes/settings.
    public static class PrologueForestDevBuild
    {
        internal const string Camp = "Assets/Scenes/Prologue_Camp.unity";
        internal const string Dream = "Assets/Scenes/Prologue_Dream.unity";
        internal const string Crypt = "Assets/Scenes/Crypt_Entrance.unity";
        internal const string Forest = PrologueForestGreyboxBuilder.AssetPath;
        internal const string Output = "Build/SinbinderBigDemo-QA";
        internal const string Executable = Output + "/SinbinderBigDemoQA.exe";
        internal const string Flag = "-big-demo-forest";
        private static readonly string[] ForestMaterials =
        {
            "Assets/Materials/PavingStones127.mat", "Assets/Materials/Gravel043.mat", "Assets/Materials/Rock022.mat"
        };

        [MenuItem("Sinbinder/Тесты/Собрать большое демо в отдельную QA-папку (Windows)")]
        public static void Build()
        {
            if (!TryBuild(Environment.GetCommandLineArgs()))
                Debug.LogError("[BIG DEMO QA] Сборка не готова; смотрите причину выше.");
        }

        internal static bool TryBuild(string[] args)
        {
            if (args == null || !args.Contains(Flag, StringComparer.Ordinal))
                return Refuse("Откройте изолированную копию проекта в новом процессе Unity с " + Flag + ".");
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                BuildPipeline.isBuildingPlayer)
                return Refuse("Дождитесь окончания импорта/сборки и выйдите из Play Mode.");
            if (File.Exists(Output) || Directory.Exists(Output))
                return Refuse("Папка результата уже существует; используйте свежую копию проекта.");

            if (!TryPlan(EditorBuildSettings.scenes, out var paths))
                return Refuse("Включите Camp первым, Dream и Crypt в списке сцен. Штатные настройки не изменены.");

            // Verify the existing mandatory/imported selections before authoring a new scene.
            if (paths.Any(path => path != Forest && AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null))
                return Refuse("Не импортирована одна из включённых сцен.");
            var imported = AssetDatabase.LoadAssetAtPath<SceneAsset>(Forest);
            if (imported == null)
            {
                // The existing builder independently rejects an orphan .meta, an existing
                // scene and any import already in progress; no overwrite or repair here.
                if (!PrologueForestGreyboxBuilder.TryBuild(useHero: true))
                    return Refuse("Не удалось подготовить лес с Греховодом без перезаписи.");
                imported = AssetDatabase.LoadAssetAtPath<SceneAsset>(Forest);
            }
            if (imported == null) return Refuse("Сцена тестового леса не импортирована.");
            if (!ValidateImportedForest(out var reason)) return Refuse(reason);

            // No EditorBuildSettings assignment, profile switch, PlayerSettings calls,
            // standard output path, or automatic player launch.
            Directory.CreateDirectory(Output);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = paths,
                locationPathName = Executable,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development
            });
            if (report.summary.result != BuildResult.Succeeded)
                return Refuse("Unity не собрала QA-версию: " + report.summary.result + ".");

            Debug.Log("[BIG DEMO QA] Запускайте только так: " + Executable + " " + Flag +
                      ". Начинайте в лагере; прямое открытие леса не считается прохождением.");
            return true;
        }

        internal static bool TryPlan(EditorBuildSettingsScene[] configured, out string[] paths)
        {
            paths = Array.Empty<string>();
            if (configured == null) return false;
            var effective = new List<string>();
            var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var scene in configured)
            {
                if (scene == null) return false;
                if (!scene.enabled) continue;
                if (string.IsNullOrEmpty(scene.path) || !unique.Add(scene.path)) return false;
                effective.Add(scene.path);
            }
            if (effective.Count == 0 || effective[0] != Camp ||
                !effective.Contains(Dream) || !effective.Contains(Crypt)) return false;
            if (effective.Any(path => string.Equals(path, Forest, StringComparison.OrdinalIgnoreCase) && path != Forest))
                return false;
            if (!effective.Contains(Forest)) effective.Add(Forest);
            paths = effective.ToArray();
            return true;
        }

        private static bool ValidateImportedForest(out string reason)
        {
            // Validate the asset actually about to be built, not merely a matching GUID
            // or the presence of a class name in a text file.
            reason = "Нужна сохранённая сцена леса с Греховодом, выходом, камерой, вводом, навигацией и материалами. Техническая капсула не подходит.";
            var before = SceneManager.GetActiveScene();
            if (!before.IsValid() || !before.isLoaded) return false;
            var current = SceneManager.GetSceneByPath(Forest);
            bool openedHere = !current.IsValid();
            if (!openedHere && (!current.isLoaded || current.isDirty)) return false;
            try
            {
                if (openedHere) current = EditorSceneManager.OpenScene(Forest, OpenSceneMode.Additive);
                if (!current.IsValid() || !current.isLoaded || current.isDirty) return false;
                var roots = current.GetRootGameObjects();
                var heroes = In<PrologueForestHeroWalking>(roots);
                var exits = In<PrologueForestExit>(roots);
                var cameras = In<Camera>(roots);
                var input = In<EventSystem>(roots);
                var nav = In<GroundNavMesh>(roots);
                if (heroes.Length != 1 || exits.Length != 1 || cameras.Length != 1 ||
                    input.Length != 1 || nav.Length != 1 || In<PrologueForestGreyboxProbe>(roots).Length != 0)
                    return false;
                var surface = nav[0].GetComponent<NavMeshSurface>();
                if (!ActiveOnLoad(heroes[0]) || !ActiveOnLoad(exits[0]) ||
                    !ActiveOnLoad(cameras[0]) || !cameras[0].CompareTag("MainCamera") ||
                    !ActiveOnLoad(cameras[0].GetComponent<AudioListener>()) ||
                    cameras[0].GetComponent<RTS_Camera>() != null || !ActiveOnLoad(input[0]) ||
                    !ActiveOnLoad(input[0].GetComponent<StandaloneInputModule>()) ||
                    !ActiveOnLoad(nav[0]) || !ActiveOnLoad(surface) ||
                    surface.collectObjects != CollectObjects.Children)
                    return false;

                var wires = new SerializedObject(heroes[0]);
                if (wires.FindProperty("_exit")?.objectReferenceValue != exits[0] ||
                    wires.FindProperty("_camera")?.objectReferenceValue != cameras[0])
                    return false;

                if (!ValidateTrailGround(roots, current, surface.transform))
                {
                    reason = "В сцене нет актуальных пяти следов прямой тропы. Создайте сцену в новой изолированной копии; существующий лес не перезаписан.";
                    return false;
                }
                if (!ValidatePocket(wires, current, surface.transform, cameras[0]))
                {
                    reason = "Не подключён актуальный осмотр закутка. Создайте сцену в новой изолированной копии; существующий лес не перезаписан.";
                    return false;
                }

                var dependencies = new HashSet<string>(AssetDatabase.GetDependencies(Forest, false),
                                                        StringComparer.Ordinal);
                return ForestMaterials.All(path => dependencies.Contains(path) &&
                    AssetDatabase.LoadAssetAtPath<Material>(path) != null);
            }
            finally
            {
                if (SceneManager.GetActiveScene() != before)
                    SceneManager.SetActiveScene(before);
                if (openedHere && current.IsValid() && current.isLoaded)
                    EditorSceneManager.CloseScene(current, true);
            }
        }

        private static bool ValidateTrailGround(GameObject[] roots, Scene scene, Transform geometry)
        {
            var expected = new HashSet<Layout.Cell>(Layout.Floors()
                .Where(floor => floor.Surface == Layout.Surface.Main && floor.Cell.X == Layout.Entry.X
                    && floor.Cell.Z > Layout.Fork.Z && floor.Cell.Z < Layout.Join.Z)
                .Select(floor => floor.Cell));
            var grounds = In<ForestTrailGround>(roots);
            if (grounds.Length != expected.Count) return false;

            var distinct = new HashSet<Renderer>();
            foreach (var ground in grounds)
            {
                var wires = new SerializedObject(ground);
                var x = wires.FindProperty("_x");
                var z = wires.FindProperty("_z");
                if (x == null || z == null || !expected.Remove(new Layout.Cell(x.intValue, z.intValue)))
                    return false;
                float worldX = x.intValue * Layout.TileSize, worldZ = z.intValue * Layout.TileSize;
                var floor = ground.GetComponent<BoxCollider>();
                var mark = wires.FindProperty("_scuff")?.objectReferenceValue as Renderer;
                if (!ActiveOnLoad(ground) || !IsSolid(floor, scene, geometry)
                    || !Near(ground.transform.position, new Vector3(worldX, -.15f, worldZ))
                    || mark == null || !distinct.Add(mark) || mark.enabled || mark.sharedMaterial == null
                    || mark.gameObject.scene != scene || !mark.gameObject.activeInHierarchy
                    || mark.transform.IsChildOf(geometry) || mark.GetComponentInChildren<Collider>(true) != null
                    || !Near(mark.transform.position, new Vector3(worldX, .006f, worldZ)))
                    return false;
            }
            return expected.Count == 0;
        }

        private static bool ValidatePocket(SerializedObject wires, Scene scene, Transform geometry, Camera camera)
        {
            var back = wires.FindProperty("_pocketBack")?.objectReferenceValue as BoxCollider;
            var detail = wires.FindProperty("_pocketDetail")?.objectReferenceValue as Transform;
            var end = Layout.PocketEnd;
            var wall = new Vector3((end.X - .5f) * Layout.TileSize, .85f, end.Z * Layout.TileSize);
            // Match the saved authoring geometry: the marks must face the pocket
            // on the western back wall, not another collider or a different scene.
            if (!IsSolid(back, scene, geometry) || !Near(back.transform.position, wall)
                || detail == null || detail.gameObject.scene != scene || !detail.gameObject.activeInHierarchy
                || detail.IsChildOf(geometry) || detail.childCount != 4
                || !Near(detail.position, wall + new Vector3(.084f, -.13f, .26f))
                || detail.GetComponentInChildren<Collider>(true) != null) return false;

            for (int i = 0; i < detail.childCount; i++)
            {
                var part = detail.GetChild(i).GetComponent<Renderer>();
                if (part == null || !part.enabled || !part.gameObject.activeInHierarchy
                    || part.sharedMaterial == null || (camera.cullingMask & (1 << part.gameObject.layer)) == 0)
                    return false;
            }
            return true;
        }

        // This is inspection of a saved asset in edit mode. isActiveAndEnabled
        // additionally depends on OnEnable having run, which isn't required here.
        private static bool ActiveOnLoad(Behaviour component) =>
            component != null && component.enabled && component.gameObject.activeInHierarchy;

        private static bool IsSolid(BoxCollider body, Scene scene, Transform geometry) =>
            body != null && body.enabled && !body.isTrigger && body.gameObject.activeInHierarchy &&
            body.gameObject.scene == scene && body.transform.IsChildOf(geometry) &&
            (Physics.DefaultRaycastLayers & (1 << body.gameObject.layer)) != 0;

        private static bool Near(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < .0001f;

        private static T[] In<T>(GameObject[] roots) where T : Component =>
            roots.SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();

        private static bool Refuse(string message)
        {
            Debug.LogWarning("[BIG DEMO QA] " + message);
            return false;
        }
    }
}
#endif
