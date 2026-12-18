#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using Sinbinder.Gameplay;
using Layout = Sinbinder.Utilets.PrologueForestGreyboxLayout;

namespace Sinbinder.Utilets
{
    // Explicit editor entry only; the standard demo build never calls this.
    public static class PrologueForestGreyboxBuilder
    {
        internal const string AssetPath = "Assets/Scenes/Prologue_ForestTransition.unity";
        private const string Menu = "Sinbinder/Тесты/Создать отдельную серую сцену леса";

        [MenuItem(Menu)]
        public static void Build() => TryBuild();

        [MenuItem("Sinbinder/Тесты/Создать отдельную серую сцену леса с Греховодом")]
        public static void BuildHeroWalking() => TryBuild(useHero: true);

        internal static bool TryBuild(bool useHero = false)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[FOREST TEST] Leave Play Mode before generating the graybox.");
                return false;
            }

            // Check both disk and import state, including an orphaned sidecar.
            if (File.Exists(AssetPath) || File.Exists(AssetPath + ".meta") ||
                AssetDatabase.LoadAssetAtPath<SceneAsset>(AssetPath) != null ||
                SceneManager.GetSceneByPath(AssetPath).IsValid())
            {
                Debug.LogWarning("[FOREST TEST] Scene or metadata already exists; no overwrite: " + AssetPath);
                return false;
            }

            var main = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/PavingStones127.mat");
            var bypass = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Gravel043.mat");
            var pocket = useHero ? bypass : AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Bricks076A.mat");
            var wall = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Rock022.mat");
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (main == null || bypass == null || pocket == null || wall == null || font == null)
            {
                Debug.LogWarning("[FOREST TEST] Missing a shared material or the built-in test label font.");
                return false;
            }

            var prior = SceneManager.GetActiveScene();
            if (!prior.IsValid() || !prior.isLoaded)
            {
                Debug.LogWarning("[FOREST TEST] Keep an open editor scene so it can remain the active scene.");
                return false;
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                if (!scene.IsValid() || !scene.isLoaded || !SceneManager.SetActiveScene(scene))
                    return false;

                Assemble(main, bypass, pocket, wall, font, useHero);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene, AssetPath))
                {
                    Debug.LogWarning("[FOREST TEST] Unity did not save the graybox. No existing scene was saved.");
                    return false;
                }
                Debug.Log("[FOREST TEST] Saved only " + AssetPath + ". Build Settings unchanged.");
                return true;
            }
            finally
            {
                // Close the generated scene, not the project's other open/dirty scenes.
                SceneManager.SetActiveScene(prior);
                if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static void Assemble(Material main, Material bypass, Material pocket, Material wall, Font font, bool useHero)
        {
            var sceneRoot = new GameObject("FOREST DEV GRAYBOX").transform;
            var geometry = Node(sceneRoot, "Walkable trail and guard rails");
            // Only the walking variant bakes navigation; the legacy capsule fixture remains unchanged.
            if (useHero)
            {
                var surface = geometry.gameObject.AddComponent<Unity.AI.Navigation.NavMeshSurface>();
                surface.collectObjects = Unity.AI.Navigation.CollectObjects.Children;
                geometry.gameObject.AddComponent<GroundNavMesh>();
            }
            foreach (var floor in Layout.Floors())
            {
                Material material = floor.Surface == Layout.Surface.Main ? main
                    : floor.Surface == Layout.Surface.Bypass ? bypass : pocket;
                var floorObject=Box(geometry, $"{floor.Surface} tile {floor.Cell}", Place(floor.Cell, -.15f),
                    new Vector3(Layout.TileSize, .3f, Layout.TileSize), material);
                if (useHero && floor.Cell.X==Layout.Entry.X && floor.Cell.Z>Layout.Fork.Z
                    && floor.Cell.Z<Layout.Join.Z && floor.Surface==Layout.Surface.Main)
                {
                    var scuff=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    scuff.name="Player track (unmarked)";
                    scuff.transform.SetParent(sceneRoot,false); // outside NavMeshSurface collection.
                    scuff.transform.localScale=new Vector3(.12f,.002f,.28f);
                    scuff.transform.position=Place(floor.Cell,.006f);
                    UnityEngine.Object.DestroyImmediate(scuff.GetComponent<Collider>());
                    var visual=scuff.GetComponent<Renderer>();
                    visual.sharedMaterial=bypass;
                    floorObject.AddComponent<ForestTrailGround>().Author(floor.Cell,visual);
                }
            }
            Collider pocketBack = null;
            foreach (var edge in Layout.Walls())
            {
                Vector3 pos = Place(edge.Cell, .85f) + new Vector3(edge.DX, 0f, edge.DZ) * (Layout.TileSize * .5f);
                // Slight overlap seals corners against the small technical capsule.
                Vector3 size = edge.DX == 0 ? new Vector3(Layout.TileSize + .16f, 1.7f, .16f)
                    : new Vector3(.16f, 1.7f, Layout.TileSize + .16f);
                var rail = Box(geometry, $"Rail {edge.Cell} [{edge.DX},{edge.DZ}]", pos, size, wall);
                if (useHero)
                {
                    if (edge.Cell.Equals(Layout.PocketEnd) && edge.DX == -1 && edge.DZ == 0)
                        pocketBack = rail.GetComponent<Collider>();
                    var noWalk = rail.AddComponent<Unity.AI.Navigation.NavMeshModifier>();
                    noWalk.overrideArea = true;
                    noWalk.area = UnityEngine.AI.NavMesh.GetAreaFromName("Not Walkable");
                }
            }

            if (useHero) PrologueForestPocketDressing.Place(sceneRoot, bypass, wall);
            else
            {
                Label(sceneRoot, font, Layout.Entry, "ВХОД");
                Label(sceneRoot, font, Layout.Fork.Offset(0, 1), "A · ПРЯМАЯ");
                Label(sceneRoot, font, Layout.Fork.Offset(-3, 1), "B · ОБХОД");
                Label(sceneRoot, font, Layout.PocketEnd, "ЗАКУТОК");
                Label(sceneRoot, font, Layout.Join, "СХОЖДЕНИЕ");
                Label(sceneRoot, font, Layout.Exit, "СКЛЕП · ENTER");
            }
            var endpoint = Node(sceneRoot, "Story exit adapter");
            endpoint.position = Place(Layout.Exit, .85f);
            var exit = endpoint.gameObject.AddComponent<PrologueForestExit>();

            var lightAnchor = Node(sceneRoot, "Neutral testing light");
            lightAnchor.rotation = Quaternion.Euler(58f, -31f, 0f);
            var light = lightAnchor.gameObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.35f;

            if (useHero)
            {
                if (pocketBack == null) throw new InvalidOperationException("Missing pocket back wall.");
                // Visual only: these shallow strokes are outside the navigation bake hierarchy.
                var detail = PrologueForestPocketDressing.Carve(sceneRoot, pocketBack.transform.position, wall, bypass);
                AssembleHeroWalking(sceneRoot, exit, pocketBack, detail);
                return;
            }

            var pawn = Node(sceneRoot, "Technical capsule only");
            pawn.position = Place(Layout.Entry, .9f);
            var body = pawn.gameObject.AddComponent<CharacterController>();
            body.height = 1.6f;
            body.radius = .30f;
            body.stepOffset = .20f;
            var marker = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            marker.name = "Preview marker mesh";
            marker.transform.SetParent(pawn, false);
            marker.transform.localScale = new Vector3(.53f, .79f, .53f);
            marker.GetComponent<Renderer>().sharedMaterial = pocket;
            UnityEngine.Object.DestroyImmediate(marker.GetComponent<Collider>());
            var probe = pawn.gameObject.AddComponent<PrologueForestGreyboxProbe>();
            var savedProbe = new SerializedObject(probe);
            var exitRef = savedProbe.FindProperty("_exit");
            if (exitRef == null) throw new InvalidOperationException("Graybox probe has no serialized exit reference.");
            exitRef.objectReferenceValue = exit;
            savedProbe.ApplyModifiedPropertiesWithoutUndo();

            var cameraAnchor = Node(sceneRoot, "Technical overview camera");
            cameraAnchor.position = new Vector3(-5f, 32f, 12f);
            cameraAnchor.rotation = Quaternion.Euler(90f, 0f, 0f);
            var camera = cameraAnchor.gameObject.AddComponent<Camera>();
            cameraAnchor.gameObject.AddComponent<AudioListener>();
            camera.orthographic = true;
            camera.orthographicSize = 15.5f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.12f, .14f, .17f);

        }

        private static void AssembleHeroWalking(Transform parent, PrologueForestExit exit, Collider pocketBack, Transform detail)
        {
            // K opens the map via raw Input; pointer clicks and drags need this
            // scene-local system. Match the existing demo UI's legacy module.
            var events = Node(parent, "EventSystem").gameObject;
            events.AddComponent<EventSystem>();
            events.AddComponent<StandaloneInputModule>();

            var entry = Node(parent, "Forest hero entry");
            entry.position = Place(Layout.Entry, 0f);

            var cameraAnchor = Node(parent, "Main Camera");
            cameraAnchor.gameObject.tag = "MainCamera";
            cameraAnchor.position = entry.position + new Vector3(0f, 2f, -2f);
            var camera = cameraAnchor.gameObject.AddComponent<Camera>();
            camera.fieldOfView = 55f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.12f, .14f, .17f);
            cameraAnchor.gameObject.AddComponent<AudioListener>();

            var walking = entry.gameObject.AddComponent<PrologueForestHeroWalking>();
            var wire = new SerializedObject(walking);
            wire.FindProperty("_exit").objectReferenceValue = exit;
            wire.FindProperty("_camera").objectReferenceValue = camera;
            wire.FindProperty("_pocketBack").objectReferenceValue = pocketBack;
            wire.FindProperty("_pocketDetail").objectReferenceValue = detail;
            wire.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Vector3 Place(Layout.Cell cell, float y) =>
            new Vector3(cell.X * Layout.TileSize, y, cell.Z * Layout.TileSize);

        private static Transform Node(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static void Label(Transform parent, Font font, Layout.Cell cell, string message)
        {
            var node = Node(parent, "Label: " + message);
            node.position = Place(cell, .035f);
            node.rotation = Quaternion.Euler(90f, 0f, 0f);
            var text = node.gameObject.AddComponent<TextMesh>();
            text.text = message;
            text.font = font;
            text.fontSize = 42;
            text.characterSize = .07f;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.color = new Color(1f, 1f, .85f);
            node.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        }

        private static GameObject Box(Transform parent, string name, Vector3 position, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = material;
            return go;
        }
    }
}
#endif
