// Only the API calls used by this scope. No Unity asset creation/rendering is simulated.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using Sinbinder.Core;

namespace UnityEngine
{
    public class Object
    {
        public bool Destroyed;
        public static void Destroy(Object o) { if (o != null) o.Destroyed = true; }
        public static GameObject Instantiate(GameObject source, Transform parent, bool worldPositionStays)
        {
            var clone=new GameObject(source.name);
            clone.transform.SetParent(parent,false);
            if (source.GetComponent<Animator>()!=null) clone.AddComponent<Animator>();
            if (source.GetComponent<SkinnedMeshRenderer>()!=null) clone.AddComponent<SkinnedMeshRenderer>();
            return clone;
        }
        public static void DestroyImmediate(Object o) { if (o != null) o.Destroyed = true; }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform => gameObject.transform;
        public T GetComponent<T>() where T : Component => gameObject.GetComponent<T>();
        public T GetComponentInChildren<T>() where T : Component => gameObject.GetComponentInChildren<T>();
    }
    public class MonoBehaviour : Component { public bool enabled = true; public bool isActiveAndEnabled=>enabled&&gameObject.activeSelf&&!Destroyed; }
    public class GameObject : Object
    {
        public static readonly List<GameObject> Created = new();
        public readonly Scene scene = SceneManager.GetActiveScene();
        private readonly List<Component> parts = new();
        public string name,tag;
        public int layer;
        public bool activeInHierarchy=>activeSelf && (transform.parent==null || transform.parent.gameObject.activeInHierarchy);
        public bool activeSelf=true;
        public void SetActive(bool active)=>activeSelf=active;
        public T GetComponentInChildren<T>() where T:Component =>
            GetComponent<T>() ?? Created.Where(c=>c.transform.parent==transform)
                       .Select(c=>c.GetComponentInChildren<T>()).FirstOrDefault(c=>c!=null);
        public readonly Transform transform;
        public GameObject(string label)
        {
            name=label;
            transform=AddComponent<Transform>();
            Created.Add(this);
        }
        public T AddComponent<T>() where T : Component, new()
        {
            var part = new T {gameObject=this};
            parts.Add(part);
            if (part is TextMesh) AddComponent<MeshRenderer>();
            return part;
        }
        public T GetComponent<T>() where T : Component =>
            parts.OfType<T>().FirstOrDefault(x=>!x.Destroyed);
        public static GameObject CreatePrimitive(PrimitiveType _)
        {
            var obj=new GameObject("Primitive");
            obj.AddComponent<MeshRenderer>();
            obj.AddComponent<Collider>();
            return obj;
        }
    }
    public enum PrimitiveType {Cube, Capsule, Cylinder}
    public class Transform : Component
    {
        public Vector3 forward=new(0,0,1);
        public int childCount=>GameObject.Created.Count(c=>c.transform.parent==this);
        public Transform GetChild(int i)=>GameObject.Created.Where(c=>c.transform.parent==this).ElementAt(i).transform;
        public Vector3 position,localScale,localPosition;
        public Quaternion rotation,localRotation;
        public Transform parent;
        public void SetParent(Transform transform,bool _) => parent=transform;
    }
    public struct Vector3
    {
        public float x,y,z;
        public Vector3(float a,float b,float c){x=a;y=b;z=c;}
        public static Vector3 down => new(0f,-1f,0f);
        public static Vector3 zero => default;
        public static float Distance(Vector3 a,Vector3 b)=>(float)Math.Sqrt((a-b).sqrMagnitude);
        public static Vector3 Lerp(Vector3 a,Vector3 b,float t)=>a+(b-a)*t;
        public static Vector3 up => new(0,1,0);
        public float magnitude=>(float)Math.Sqrt(sqrMagnitude);
        public Vector3 normalized=>magnitude>1e-6f?this*(1f/magnitude):default;
        public static float Angle(Vector3 a,Vector3 b)
        {
            var u=a.normalized; var v=b.normalized;
            return (float)(Math.Acos(Math.Clamp(u.x*v.x+u.y*v.y+u.z*v.z,-1f,1f))*180/Math.PI);
        }
        public float sqrMagnitude=>x*x+y*y+z*z;
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float b)=>new(a.x*b,a.y*b,a.z*b);
        public static Vector3 ClampMagnitude(Vector3 a,float b)=>a.sqrMagnitude<=b*b?a:a*(b/(float)Math.Sqrt(a.sqrMagnitude));
    }
    public struct Quaternion {public static Quaternion identity => default; public static Quaternion Euler(float x,float y,float z)=>default;}
    public class CharacterController : Collider
    {
        public float radius,height,stepOffset;
        public Vector3 Last;
        public bool SimpleMove(Vector3 move){Last=move;return true;}
    }
    public class Renderer : Component {public bool enabled=true; public Material sharedMaterial;}
    public class MeshRenderer : Renderer {}
    public class SkinnedMeshRenderer : Renderer {}
    public class RuntimeAnimatorController : Object {}
    public class Animator : Component
    {
        public bool applyRootMotion;
        public RuntimeAnimatorController runtimeAnimatorController;
        public int StatePlayed;
        public static int StringToHash(string name)=>name.GetHashCode();
        public bool HasState(int layer,int id)=>runtimeAnimatorController!=null;
        public void CrossFadeInFixedTime(int state,float duration,int layer)=>StatePlayed=state;
    }
    public class Collider : Component {public bool enabled=true;}
    public enum QueryTriggerInteraction {Ignore}
    public struct RaycastHit {public Collider collider; public Vector3 point;}
    public static class Physics
    {
        public const int DefaultRaycastLayers=-5;
        public static RaycastHit TestHit;
        public static Func<Vector3,Collider> Floor;
        public static bool Raycast(Vector3 origin,Vector3 direction,out RaycastHit hit,float range,int mask,QueryTriggerInteraction ignore)
        {
            hit = Floor != null
                ? new RaycastHit{collider=Floor(origin),point=new Vector3(origin.x,0,origin.z)}
                : TestHit;
            return hit.collider!=null && mask==DefaultRaycastLayers && ignore==QueryTriggerInteraction.Ignore
                && Vector3.Distance(origin,hit.point)<=range;
        }
    }
    public class Material : Object {}
    public class Font : Object {public readonly Material material=new();}
    public class TextMesh : Component
    {
        public Font font;
        public string text;
        public float characterSize;
        public int fontSize;
        public TextAnchor anchor;
        public TextAlignment alignment;
        public Color color;
    }
    public enum TextAnchor {MiddleCenter}
    public enum TextAlignment {Center}
    public struct Color {public Color(float r,float g,float b){}}
    public class Camera : Component
    {
        public static Camera main => GameObject.Created.LastOrDefault(g => g.scene == SceneManager.Active
                                                      && g.tag == "MainCamera")?.GetComponent<Camera>();
        public int cullingMask=-1; public bool enabled=true;
        public bool isActiveAndEnabled=>enabled && gameObject.activeInHierarchy;
        public bool FootprintVisible=false; public Object targetTexture;
        public static Camera[] allCameras => GameObject.Created.Where(g=>g.scene==SceneManager.Active).Select(g=>g.GetComponent<Camera>()).Where(c=>c!=null).ToArray();
        public float fieldOfView;
        public bool orthographic;
        public float orthographicSize;
        public CameraClearFlags clearFlags;
        public Color backgroundColor;
    }
    public class AudioListener : Component {}
    public enum CameraClearFlags {SolidColor}
    public class Light : Component {public LightType type; public float intensity;}
    public enum LightType {Directional}
    public static class Resources
    {
        public static readonly Dictionary<string,Object> TestAssets=new();
        public static T GetBuiltinResource<T>(string _) where T:Object,new()=>new();
        public static T Load<T>(string path) where T:Object =>
            TestAssets.TryGetValue(path,out var value) ? value as T : null;
    }
    public static class Time {public static int frameCount; public static float unscaledDeltaTime=.02f, deltaTime=.02f; public static float time; public static float timeScale=1f;}
    public static class Screen {public static int width=1280,height=720;}
    public struct Rect {public Rect(float x,float y,float w,float h){}}
    public sealed class GUIStyle {public GUIStyle(){} public GUIStyle(GUIStyle source){} public bool wordWrap;}
    public sealed class GUISkin {public readonly GUIStyle label=new(), box=new();}
    public static class GUI
    {
        public static readonly List<string> Labels = new();
        public static void Box(Rect r,string s,GUIStyle style) => Labels.Add(s);
        public static bool PressNextButton;
        public static readonly GUISkin skin=new();
        public static void Label(Rect r,string text,GUIStyle style)=>Label(r,text);
        public static void Label(Rect r,string text)=>Labels.Add(text);
        public static bool Button(Rect r,string text)
        {
            if (!PressNextButton) return false;
            PressNextButton = false;
            return true;
        }
    }
    public enum KeyCode {A,B,D,S,W,RightArrow,LeftArrow,UpArrow,DownArrow,Return}
    public static class Input
    {
        public static bool GetMouseButton(int button)=>false;
        public static readonly HashSet<KeyCode> Pressed = new();
        public static bool GetKey(KeyCode k)=>Pressed.Contains(k);
        public static bool GetKeyDown(KeyCode k)=>Pressed.Contains(k);
    }
    [AttributeUsage(AttributeTargets.Field)] public class SerializeField : Attribute {}
    [AttributeUsage(AttributeTargets.Class)] public class DefaultExecutionOrder : Attribute {public DefaultExecutionOrder(int _){}}
    [AttributeUsage(AttributeTargets.Class)] public class RequireComponent : Attribute {public RequireComponent(Type _){}}
    public static class Application
    {
        public static bool isFocused=true; public static bool isEditor=true;
        public static readonly HashSet<string> MissingScenes = new();
        public static bool CanStreamedLevelBeLoaded(string scene)=>!MissingScenes.Contains(scene);
    }
    public static class Debug
    {
        public static bool isDebugBuild;
        public static void Log(string _){}
        public static void LogWarning(string _,Object context=null){}
        public static int Exceptions;
        public static void LogException(Exception error,Object context)=>Exceptions++;
    }
    public class UnityException : Exception {}
    public class AsyncOperation {}
}

namespace UnityEngine.SceneManagement
{
    public struct Scene
    {
        public int handle;
        public string name;
        public bool isLoaded=>handle!=0&&!SceneManager.Closed.Contains(handle);
        public bool IsValid()=>handle!=0;
        public static bool operator==(Scene a,Scene b)=>a.handle==b.handle;
        public static bool operator!=(Scene a,Scene b)=>!(a==b);
        public override bool Equals(object o)=>o is Scene e&&e==this;
        public override int GetHashCode()=>handle;
    }
    public enum LoadSceneMode {Single,Additive}
    public static class SceneManager
    {
        public static Scene Active;
        public static readonly HashSet<int> Closed=new();
        public static string Requested;
        public static Scene GetActiveScene()=>Active;
        public static Scene GetSceneByPath(string _)=>default;
        public static bool SetActiveScene(Scene s) {if(!s.isLoaded)return false;Active=s;return true;}
        public static AsyncOperation LoadSceneAsync(string scene,LoadSceneMode _) {Requested=scene;return new();}
    }
}

namespace UnityEditor
{
    [AttributeUsage(AttributeTargets.Method)] public class MenuItem : Attribute {public MenuItem(string _){}}
    public static class EditorApplication {public static bool isPlayingOrWillChangePlaymode;}
    public class SceneAsset : UnityEngine.Object {}
    public static class AssetDatabase
    {
        public static bool ExistingScene, MissingMaterial;
        public static T LoadAssetAtPath<T>(string path) where T:UnityEngine.Object,new() =>
            typeof(T)==typeof(SceneAsset) ? (ExistingScene ? new T() : null)
            : (MissingMaterial ? null : new T());
    }
    public class SerializedObject
    {
        private readonly object target;
        public SerializedObject(object obj)=>target=obj;
        public SerializedProperty FindProperty(string name)
        {
            var f=target.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic);
            return f==null?null:new SerializedProperty(target,f);
        }
        public void ApplyModifiedPropertiesWithoutUndo(){}
    }
    public class SerializedProperty
    {
        private readonly FieldInfo field;
        private readonly object target;
        public SerializedProperty(object owner,FieldInfo f){field=f;target=owner;}
        public UnityEngine.Object objectReferenceValue {set=>field.SetValue(target,value);}
    }
}

namespace UnityEditor.SceneManagement
{
    public enum NewSceneSetup {EmptyScene}
    public enum NewSceneMode {Single,Additive}
    public static class EditorSceneManager
    {
        public static bool SaveSucceeds=true;
        public static NewSceneMode Mode;
        public static int NewCalls, SaveCalls, DirtyHandle, CloseHandle;
        public static Scene Saved;
        public static string SavedPath;
        public static Scene NewScene(NewSceneSetup _,NewSceneMode mode)
        {
            Mode=mode; NewCalls++;
            return new Scene{handle=100+NewCalls,name="Prologue_ForestTransition"};
        }
        public static bool CloseScene(Scene scene,bool _)
        {CloseHandle=scene.handle; SceneManager.Closed.Add(scene.handle);return true;}
        public static void MarkSceneDirty(Scene scene)=>DirtyHandle=scene.handle;
        public static bool SaveScene(Scene scene,string path)
        {SaveCalls++;Saved=scene;SavedPath=path;return SaveSucceeds;}
    }
}

namespace Sinbinder.Dev
{
    public static class PhotoMode { public static bool Active; }
    public static class InputHush {public static bool Held;}
    public static class CheatConsole {public static bool OwnsEscape;}
}

namespace Sinbinder.Core
{
    public sealed class SaveGame {public string Scene;}
    public static class SaveSystem
    {
        public static bool Arriving;
        public static bool CanRestartPart;
        public static SaveGame Checkpoint;
        public static Func<bool> RequestRestart = () => false;
        public static bool RestartPart()=>RequestRestart();
    }
    public static class Loc
    {
        public static string T(string text)=>text;
        public static string F(string text,params object[] args)=>string.Format(text,args);
    }
    public enum Act { Forward, Left, Back, Right, View }
    public static class Controls
    {
        public static readonly Dictionary<Act,string> Keys=new()
        {
            [Act.Forward]="W",[Act.Left]="A",[Act.Back]="S",[Act.Right]="D",[Act.View]="Tab"
        };
        public static string Name(Act action)=>Keys[action];
    }
    public enum Trade { None, Hunter, OrderHunter, Peasant, Alchemist, Mage, Tracker, Inquisitor, Catcher }
    public enum ShellType { Skeleton, Zombie }
    public static class Commitment {public static bool On;}
    public class GamePauseController {public static GamePauseController Instance; public bool IsPaused,Held; public void Resume(){}}
}

namespace Sinbinder.Gameplay
{
    public static class Gaze
    {
        public const float Away=float.MaxValue;
        public static float TestMiss=.001f;
        public static float Miss(Vector3 target,float radius)=>TestMiss;
    }
    public static class RaidEvent
    {
        public const string SceneName = "Prologue_Raid";
        internal static IReadOnlyList<ForestHunterDeparture> CaptureForestHunters(Scene scene)=>null;
        public static string HostOf(string part)=>part==SceneName ? "Prologue_Camp" : part;
    }

    // Previous candidate owns and separately verifies the real transit state.
    // Here this seam only measures whether the builder/marker uses that API.
    public static class SquadRoster
    {
        internal static IReadOnlyList<ForestHunterDeparture> TestHunters=Array.Empty<ForestHunterDeparture>();
        internal static bool TryReadForestHunters(string s,int h,out IReadOnlyList<ForestHunterDeparture> hunters){hunters=IsSettledForestScene(s,h)?TestHunters:null;return hunters!=null;}
        public static bool PrologueForestInTransit;
        public static int FinishAttempts;
        public static bool RejectCryptRequest;
        public static bool PrologueForestLoadPending;
        internal readonly struct ForestCompanion
        {
            internal readonly string BodyId, Name;
            internal readonly ShellType Shell;
            internal readonly Trade Trade;
            internal readonly bool IsCommander, IsCandidate, Legend;
            internal ForestCompanion(string bodyId,string name, ShellType shell,Trade trade=Trade.None,bool legend=false)
            { BodyId=bodyId; Name=name; Shell=shell; Trade=trade; Legend=legend; IsCommander=false; IsCandidate=false; }
        }
        internal static IReadOnlyList<ForestCompanion> TestCompanions=Array.Empty<ForestCompanion>();
        internal static bool TryReadForestCompanions(string scene,int handle,out IReadOnlyList<ForestCompanion> companions)
        {
            companions=IsSettledForestScene(scene,handle)?TestCompanions:null;
            return companions!=null;
        }
        public static bool TryDescribeForestParty(string scene,int handle,out string summary)
        {
            summary = "Fixture describes confirmed party";
            return IsSettledForestScene(scene,handle);
        }
        public static bool IsSettledForestScene(string scene,int handle) =>
            PrologueForestInTransit && !PrologueForestLoadPending && scene=="Prologue_ForestTransition" && handle!=0;
        internal static bool TryBeginForestTransit(string s,bool dev,IReadOnlyList<string> args,
            Func<string,bool> canLoad,Func<string,bool> request,
            Func<IReadOnlyList<ForestHunterDeparture>> capture=null)=>false;
        public static SinbinderPlayer Bound, Submitted;
        public static bool RejectBind;
        public static bool TryBindForestHero(string scene,int handle,SinbinderPlayer hero)
        {
            if (RejectBind || !IsSettledForestScene(scene,handle) || hero != SinbinderPlayer.Instance)
                return false;
            Bound=hero;
            hero.Hp=7.5f;
            return true;
        }
        public static bool TryFinishForestTransit(string scene,int handle,Func<string,bool> request,SinbinderPlayer hero=null)
        {
            FinishAttempts++;
            Submitted=hero;
            if (!IsSettledForestScene(scene,handle) || RejectCryptRequest || !request("Crypt_Entrance")) return false;
            PrologueForestLoadPending=true;
            return true;
        }
    }
}


namespace UnityEngine.AI
{
    public class NavMeshAgent : MonoBehaviour
    {
        public float radius,height,speed,acceleration,angularSpeed,stoppingDistance;
        public int areaMask,avoidancePriority=50,DestinationCalls,ResetCalls;
        public bool isOnNavMesh=true,hasPath,isStopped,pathPending,RejectDestination;
        public Vector3 velocity,destination;
        public bool SetDestination(Vector3 target){DestinationCalls++;if(RejectDestination)return false;destination=target;hasPath=true;return true;}
        public void ResetPath(){pathPending=false;hasPath=false;ResetCalls++;}
    }
    public struct NavMeshHit {public Vector3 position;}
    public enum NavMeshPathStatus {PathComplete, PathPartial, PathInvalid}
    public class NavMeshPath { public NavMeshPathStatus status; public Vector3[] corners; }
    public static class NavMesh
    {
        public const int AllAreas = -1;
        public static bool HasSamples = true, Complete = true;
        public static bool Raycast(Vector3 from,Vector3 to,out NavMeshHit hit,int area){hit=default;return false;}
        public static int GetAreaFromName(string name) => name == "Not Walkable" ? 1 : -1;
        public static bool SamplePosition(Vector3 position, out NavMeshHit hit, float radius, int areas)
        { hit = new NavMeshHit{position=position}; return HasSamples; }
        public static bool CalculatePath(Vector3 a, Vector3 b, int areas, NavMeshPath path)
        { path.corners=new[]{a,b}; path.status=Complete?NavMeshPathStatus.PathComplete:NavMeshPathStatus.PathPartial; return true; }
    }
}

namespace Unity.AI.Navigation
{
    public enum CollectObjects { All, Children }
    public class NavMeshSurface : UnityEngine.Component {public CollectObjects collectObjects;}
    public class NavMeshModifier : UnityEngine.Component {public bool overrideArea; public int area;}
}

namespace Sinbinder.UI { public static class Modal {public static bool Any;} }

namespace Sinbinder.Gameplay
{
    public static class Wardrobe
    {
        public static readonly List<string> Worn=new();
        public static int Stamp(string name)=>4;
        public static GameObject Wear(GameObject model,string item){Worn.Add(item);return null;}
    }
    public class GroundNavMesh : MonoBehaviour {}
    public class PlayerWalk : MonoBehaviour {}
    public class FirstPersonCombat : MonoBehaviour {}
    public class AutoAttack : MonoBehaviour {}
    public class SoulHarvester : MonoBehaviour {}
    public class SatchelHands : MonoBehaviour {}
    public class RTS_Camera : MonoBehaviour {public bool ShowRoleGuide=true; public bool FirstPersonNow; public void Switch() => FirstPersonNow=!FirstPersonNow;}
    public class SinbinderPlayer : MonoBehaviour
    {
        public static SinbinderPlayer Instance;
        public static bool Exists => Instance != null;
        public static bool AgentAttachedToMesh=true;
        public static int SpawnCount;
        public bool IsDead;
        public float Hp=30f;
        public static SinbinderPlayer Spawn(Vector3 at, Transform parent)
        {
            if (Exists) return Instance;
            var obj=new GameObject("Real hero fixture");
            obj.transform.SetParent(parent,false);
            obj.transform.position=at;
            obj.AddComponent<UnityEngine.AI.NavMeshAgent>().isOnNavMesh=AgentAttachedToMesh;
            obj.AddComponent<PlayerWalk>();
            obj.AddComponent<FirstPersonCombat>();
            obj.AddComponent<AutoAttack>();
            obj.AddComponent<SoulHarvester>();
            obj.AddComponent<SatchelHands>();
            SpawnCount++;
            return Instance=obj.AddComponent<SinbinderPlayer>();
        }
    }
    public static class RatBanner
    {
        public static int DressCalls;
        public static void Dress(SinbinderPlayer _) => DressCalls++;
    }
}

namespace UnityEngine.EventSystems
{
    public class EventSystem : UnityEngine.MonoBehaviour {}
    public class StandaloneInputModule : UnityEngine.MonoBehaviour {}
}
