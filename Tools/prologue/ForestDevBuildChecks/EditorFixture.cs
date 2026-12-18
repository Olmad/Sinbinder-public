using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor.Build.Reporting;

namespace UnityEngine
{
    public class Object { }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform => gameObject.transform;
        public T GetComponentInChildren<T>(bool includeInactive) where T : Component =>
            gameObject.GetComponentsInChildren<T>(includeInactive).FirstOrDefault();
        public bool CompareTag(string tag) => gameObject.tag == tag;
        public T GetComponent<T>() where T : Component => gameObject.components.OfType<T>().FirstOrDefault();
    }
    public class Behaviour : Component
    {
        public bool enabled = true;
        public bool OnEnableCalled = true;
        public bool isActiveAndEnabled => enabled && gameObject.activeInHierarchy && OnEnableCalled;
    }
    public sealed class GameObject : Object
    {
        public readonly List<Component> components = new();
        public readonly List<GameObject> children = new();
        public readonly Transform transform;
        public string tag = "Untagged";
        public bool activeSelf = true;
        public bool activeInHierarchy => activeSelf && (transform.parent?.gameObject.activeInHierarchy ?? true);
        public int layer;
        public Scene scene;
        public GameObject() { transform = Add(new Transform()); }
        public GameObject Child()
        {
            var next = new GameObject { scene = scene };
            next.transform.parent = transform;
            children.Add(next);
            return next;
        }
        public void AssignScene(Scene value)
        {
            scene = value;
            foreach (var child in children) child.AssignScene(value);
        }
        public T Add<T>(T instance) where T : Component
        {
            instance.gameObject = this;
            components.Add(instance);
            return instance;
        }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component =>
            components.OfType<T>().Concat(children.SelectMany(c => c.GetComponentsInChildren<T>(includeInactive))).ToArray();
    }
    public class Transform : Component
    {
        public Transform parent;
        public Vector3 position;
        public int childCount => gameObject.children.Count;
        public Transform GetChild(int i) => gameObject.children[i].transform;
        public bool IsChildOf(Transform root) => this == root || parent?.IsChildOf(root) == true;
    }
    public readonly struct Vector3
    {
        public readonly float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public float sqrMagnitude => x*x + y*y + z*z;
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x+b.x, a.y+b.y, a.z+b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x-b.x, a.y-b.y, a.z-b.z);
    }
    public class Collider : Component { public bool enabled = true; public bool isTrigger; }
    public class BoxCollider : Collider { }
    public class Renderer : Component { public bool enabled = true; public Material sharedMaterial; }
    public static class Physics { public const int DefaultRaycastLayers = -5; }
    public class Camera : Behaviour { public int cullingMask = -1; }
    public class AudioListener : Behaviour { }
    public class Material : Object { }
    public static class Debug
    {
        public static string Last;
        public static void Log(string s) => Last = s;
        public static void LogError(string s) => Last = s;
        public static void LogWarning(string s) => Last = s;
    }
}

namespace UnityEngine.SceneManagement
{
    public sealed class SceneData
    {
        public string Path;
        public bool Loaded = true;
        public bool Dirty;
        public GameObject[] Roots = Array.Empty<GameObject>();
    }
    public readonly struct Scene : IEquatable<Scene>
    {
        public readonly SceneData Value;
        public Scene(SceneData data) => Value = data;
        public bool IsValid() => Value != null;
        public bool isLoaded => Value?.Loaded == true;
        public bool isDirty => Value?.Dirty == true;
        public GameObject[] GetRootGameObjects() => Value.Roots;
        public bool Equals(Scene other) => ReferenceEquals(Value, other.Value);
        public override bool Equals(object other) => other is Scene s && Equals(s);
        public override int GetHashCode() => Value?.GetHashCode() ?? 0;
        public static bool operator ==(Scene left, Scene right) => left.Equals(right);
        public static bool operator !=(Scene left, Scene right) => !left.Equals(right);
    }
    public static class SceneManager
    {
        public static readonly Dictionary<string, Scene> Open = new(StringComparer.Ordinal);
        public static Scene Active;
        public static Scene GetSceneByPath(string path) => Open.TryGetValue(path, out var value) ? value : default;
        public static Scene GetActiveScene() => Active;
        public static bool SetActiveScene(Scene value) { Active = value; return true; }
    }
}
namespace Unity.AI.Navigation
{
    public enum CollectObjects { All, Volume, Children }
    public class NavMeshSurface : Behaviour { public CollectObjects collectObjects; }
}
namespace UnityEngine.EventSystems
{
    public class EventSystem : Behaviour { }
    public class StandaloneInputModule : Behaviour { }
}
namespace Sinbinder.Gameplay
{
    public class PrologueForestHeroWalking : Behaviour
    {
        public UnityEngine.Object Exit;
        public UnityEngine.Object Eye;
        public UnityEngine.Object PocketBack, PocketDetail;
    }
    public class ForestTrailGround : Behaviour
    {
        public int X, Z;
        public UnityEngine.Object Scuff;
    }
    public class PrologueForestExit : Behaviour { }
    public class PrologueForestGreyboxProbe : Behaviour { }
    public class GroundNavMesh : Behaviour { }
    public class RTS_Camera : Behaviour { }
}
namespace UnityEditor
{
    public class MenuItem : Attribute { public MenuItem(string s) { } }
    public class SceneAsset : UnityEngine.Object { }
    public static class EditorApplication
    {
        public static bool isPlayingOrWillChangePlaymode, isCompiling;
    }
    public sealed class EditorBuildSettingsScene
    {
        public string path;
        public bool enabled;
        public EditorBuildSettingsScene(string p, bool active) { path = p; enabled = active; }
    }
    public static class EditorBuildSettings
    {
        private static EditorBuildSettingsScene[] _scenes;
        public static int Writes;
        public static EditorBuildSettingsScene[] scenes
        {
            get => _scenes;
            set { Writes++; _scenes = value; }
        }
    }
    public static class AssetDatabase
    {
        public static readonly Dictionary<string, UnityEngine.Object> Library = new(StringComparer.Ordinal);
        public static string[] Dependencies;
        public static T LoadAssetAtPath<T>(string path) where T : UnityEngine.Object =>
            Library.TryGetValue(path, out var obj) ? obj as T : null;
        public static string[] GetDependencies(string path, bool recursive) => Dependencies;
    }
    public sealed class SerializedObject
    {
        private readonly UnityEngine.Object _target;
        public SerializedObject(UnityEngine.Object target) => _target = target;
        public SerializedProperty FindProperty(string property)
        {
            if (_target is Sinbinder.Gameplay.PrologueForestHeroWalking hero)
                return property switch
                {
                    "_exit" => new SerializedProperty { objectReferenceValue = hero.Exit },
                    "_camera" => new SerializedProperty { objectReferenceValue = hero.Eye },
                    "_pocketBack" => new SerializedProperty { objectReferenceValue = hero.PocketBack },
                    "_pocketDetail" => new SerializedProperty { objectReferenceValue = hero.PocketDetail },
                    _ => null
                };
            if (_target is Sinbinder.Gameplay.ForestTrailGround ground)
                return property switch
                {
                    "_x" => new SerializedProperty { intValue = ground.X },
                    "_z" => new SerializedProperty { intValue = ground.Z },
                    "_scuff" => new SerializedProperty { objectReferenceValue = ground.Scuff },
                    _ => null
                };
            return null;
        }
    }
    public sealed class SerializedProperty
    {
        public UnityEngine.Object objectReferenceValue;
        public int intValue;
    }
    [Flags] public enum BuildOptions { None, Development }
    public enum BuildTarget { StandaloneWindows64 }
    public sealed class BuildPlayerOptions
    {
        public string[] scenes;
        public string locationPathName;
        public BuildTarget target;
        public BuildOptions options;
    }
    public static class BuildPipeline
    {
        public static bool isBuildingPlayer;
        public static BuildReport Next;
        public static BuildPlayerOptions Seen;
        public static BuildReport BuildPlayer(BuildPlayerOptions options) { Seen = options; return Next; }
    }
}
namespace UnityEditor.Build.Reporting
{
    public enum BuildResult { Unknown, Succeeded, Failed }
    public sealed class BuildReport { public BuildSummary summary = new(); }
    public sealed class BuildSummary { public BuildResult result = BuildResult.Succeeded; }
}
namespace UnityEditor.SceneManagement
{
    public enum OpenSceneMode { Additive }
    public static class EditorSceneManager
    {
        public static SceneData Disk;
        public static int Opens, Closes;
        public static Scene OpenScene(string path, OpenSceneMode mode)
        {
            Opens++;
            var scene = new Scene(Disk);
            SceneManager.Open[path] = scene;
            SceneManager.Active = scene; // exercise restoration even if editor switches focus.
            return scene;
        }
        public static bool CloseScene(Scene scene, bool remove)
        {
            Closes++;
            SceneManager.Open.Remove(scene.Value.Path);
            return true;
        }
    }
}
namespace Sinbinder.Utilets
{
    internal static class PrologueForestGreyboxBuilder
    {
        internal const string AssetPath = "Assets/Scenes/Prologue_ForestTransition.unity";
        public static int Generates;
        public static bool AllowNew, UseHero;
        public static bool TryBuild(bool useHero)
        {
            Generates++;
            UseHero = useHero;
            if (!AllowNew) return false;
            UnityEditor.AssetDatabase.Library[AssetPath] = new UnityEditor.SceneAsset();
            return true;
        }
    }
}
