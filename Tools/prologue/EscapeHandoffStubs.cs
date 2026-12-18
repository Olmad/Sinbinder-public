// Deliberately small Unity surface for the production escape/roster paths. No rendering or scene engine.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Sinbinder.Gameplay;
using UnityEngine.SceneManagement;

namespace UnityEngine
{
    public sealed class SerializeField : Attribute {}
    public sealed class ContextMenu : Attribute { public ContextMenu(string _) {} }
    public sealed class Tooltip : Attribute { public Tooltip(string _) {} }
    public enum RuntimeInitializeLoadType { SubsystemRegistration }
    public sealed class RuntimeInitializeOnLoadMethod : Attribute { public RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType _) {} }
    public enum FindObjectsSortMode { None, InstanceID }
    public class Object
    {
        internal static List<Object> Live = new();
        public static T FindFirstObjectByType<T>() where T : class => Live.OfType<T>().FirstOrDefault();
        public static T[] FindObjectsByType<T>(FindObjectsSortMode _) where T : class => Live.OfType<T>().ToArray();
    }
    public class GameObject : Object
    {
        public Scene scene;
        public bool activeInHierarchy = true;
    }
    public class MonoBehaviour : Object
    {
        public readonly Transform transform = new();
        public readonly GameObject gameObject = new();
        internal readonly List<Object> Children = new();
        public T[] GetComponentsInChildren<T>(bool includeInactive = false) where T : class => Children.OfType<T>().ToArray();
        public T GetComponent<T>() where T : class => null;
        protected void StartCoroutine(IEnumerator next)
        {
            for (int i=0; next.MoveNext(); i++)
                if (i>500) throw new Exception("coroutine fixture stalled");
        }
    }
    public class Camera : MonoBehaviour { public static Camera main; }
    public class Light : MonoBehaviour { public bool enabled; }
    public class Transform
    {
        public Vector3 position;
        public Quaternion rotation;
        public void SetPositionAndRotation(Vector3 p,Quaternion q){position=p;rotation=q;}
    }
    public struct Vector3
    {
        public float x,y,z;
        public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        public static Vector3 right => new(1,0,0);
        public static Vector3 up => new(0,1,0);
        public float sqrMagnitude => x*x+y*y+z*z;
        public Vector3 normalized => this * (1f / MathF.Sqrt(sqrMagnitude));
        public static Vector3 Lerp(Vector3 a,Vector3 b,float k) => a+(b-a)*k;
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float k)=>new(a.x*k,a.y*k,a.z*k);
    }
    public struct Quaternion
    {
        public static Quaternion LookRotation(Vector3 t)=>new();
        public static Quaternion Slerp(Quaternion a,Quaternion b,float k)=>new();
    }
    public struct Color { public Color(float a,float b,float c,float alpha=1f) {} }
    public static class Gizmos { public static Color color;public static void DrawWireSphere(Vector3 v,float r){} }
    public sealed class WaitForSecondsRealtime { public WaitForSecondsRealtime(float _) {} }
    public static class Time { public static float time; public static float unscaledDeltaTime=1f; }
    public class AsyncOperation { public bool allowSceneActivation; }
    public class UnityException : Exception {}
    public static class Application
    {
        public static bool isEditor = true;
        public static bool CanStreamedLevelBeLoaded(string scene) => SceneManager.Available.Contains(scene);
    }
    public static class Debug { public static bool isDebugBuild; public static readonly List<string> Messages = new(); public static void Log(string message) => Messages.Add(message); public static void LogWarning(string _){} public static void LogError(string _){} }
    public static class Mathf
    {
        public static bool Approximately(float a,float b)=>Math.Abs(a-b)<0.0001f;
        public static float Min(float a,float b)=>Math.Min(a,b);
        public static float Max(float a,float b)=>Math.Max(a,b);
        public static float Clamp(float x,float lo,float hi)=>Math.Clamp(x,lo,hi);
        public static float Clamp01(float x)=>Math.Clamp(x,0f,1f);
        public static float SmoothStep(float a,float b,float t)=>a+(b-a)*t*t*(3-2*t);
    }
}
namespace UnityEngine.SceneManagement
{
    public enum LoadSceneMode { Single, Additive }
    public readonly struct Scene
    {
        public readonly string name;
        public readonly int handle;
        // Unity Scene equality is by handle, not scene name. The historical
        // fixture shorthand new Scene(name) models one loaded instance per
        // name; negative IDs leave explicit positive handles unambiguous.
        private static readonly Dictionary<string,int> ImplicitHandles = new();
        public Scene(string value, int id=0)
        {
            name=value;
            if (id==0 && value!=null && !ImplicitHandles.TryGetValue(value,out id))
                ImplicitHandles[value]=id=-ImplicitHandles.Count-1;
            handle=id;
        }
        public static bool operator ==(Scene a,Scene b)=>a.handle==b.handle;
        public static bool operator !=(Scene a,Scene b)=>a.handle!=b.handle;
        public override bool Equals(object x)=>x is Scene a && a==this;
        public override int GetHashCode()=>handle;
    }
    public static class SceneManager
    {
        public static string Pending;
        public static Scene Active;
        public static Scene GetActiveScene()=>Active;
        public static readonly HashSet<string> Available = new() { "Crypt_Entrance" };
        public static bool RedirectCryptToForest, RejectAsync, ThrowAsync;
        public static int AsyncRequests, SyncRequests;
        // Explicit simulation of Unity forcing a prior AsyncOperation to
        // complete when a synchronous LoadScene is subsequently requested.
        public static Action FinishQueuedBeforeNextSync;
        public static void LoadScene(string scene)
        {
            SyncRequests++;
            var finish = FinishQueuedBeforeNextSync;
            FinishQueuedBeforeNextSync = null;
            finish?.Invoke();
            Pending=RedirectCryptToForest && scene=="Crypt_Entrance" ? "Prologue_ForestTransition" : scene;
        }
        public static UnityEngine.AsyncOperation LoadSceneAsync(string scene, LoadSceneMode mode)
        {
            AsyncRequests++;
            if (ThrowAsync) throw new UnityEngine.UnityException();
            if (RejectAsync) return null;
            Pending=scene;
            return new UnityEngine.AsyncOperation();
        }
    }
}
namespace Sinbinder.Core
{
    public enum SinType { Greed }
    public enum MoralType { Neutral }
    public enum Gender { Male }
    public enum Trade { None }
    public enum ShellType { Skeleton }
    public class MemorySeed { public static MemorySeed Copy(MemorySeed s)=>s==null?null:new(); }
    public class RelationshipSystem { public RelationshipSystem(object _){} }
    public static class Commitment { public static bool On; }
    public class GamePauseController
    {
        public static GamePauseController Instance = new();
        public void Pause(){}
        public void Resume(){}
        public void Unhalt(){}
    }
}
namespace Sinbinder.Inventory
{
    public class InventoryItem {}
    public struct EquippedItem {}
    public class PlayerInventory
    {
        public static PlayerInventory Instance = new();
        public int Gold;
        public void AddGold(int amount)=>Gold+=amount;
    }
}
namespace Sinbinder.AOS
{
    public static class EmotionSystem { public static void ForgetAll(){} }
    public enum DeedType { Escape }
    public class DeedRecord { public DeedType Type; public float Importance; }
    public static class TitleManager { public static void UpdateTitle(Warrior _){} public static string TitleOf(Warrior w)=>"title:"+w.Id; }
    public class MemoryProcessor { public static MemoryProcessor Instance; }
    public class Decision {}
    public class DecisionContext { public float CommandVolume; public bool CommandIsFallBack; public string CommandType; }
    public class AOSEventHub { public static AOSEventHub Instance; public event Action<Warrior,Decision,DecisionContext> OnRefusal; }
}
namespace Sinbinder.Audio
{
    public enum Cue { Fallen }
    public enum Track { None, Crypt }
    public static class Music { public static Track Current; public static void Play(Cue _){} public static void Stop(float _){} }
}
namespace Sinbinder.UI
{
    public static class SalaryPanelUI
    {
        public static void RestoreRaidPayOnArrival(object _) {}
        public static bool RaidPayMatches(object _) => true;
    }
    public class BattleLogUI : UnityEngine.MonoBehaviour { public void Write(string text){} }
    public static class GameOverUI { public static void Show(string t,string text){} }
    public class DemoEndUI : UnityEngine.MonoBehaviour { public bool CanShow; public void Show(bool _){} }
    public class PrologueTitleUI : UnityEngine.MonoBehaviour { public IEnumerator Darken(string s,float n) {yield break;} }
    public class Letterbox { public static Letterbox Instance; public void Show(){} public void Say(object a,string b){} }
    public static class ExitMarker { public static void Show(EscapeZone e){} }
}
namespace Sinbinder.Crypt
{
    public static class CryptMap
    {
        public static void Open()=>Opened=true;
        internal const string SceneName="Crypt_Entrance";
        internal static bool Opened;
        internal static bool IsOpenIn(Scene scene)=>Opened && scene.name==SceneName;
    }
}
namespace Sinbinder.Gameplay
{
    public class FallenBag { public static void OnMapLoaded(string _) {} }
    public enum Team { Player, Enemy }
    public static class Naming { public static string Full(string n,Core.Trade t,string a,string b)=>n; }
    public static class Leadership { public static bool IsExperienced(float x)=>x>30f; }
    public static class RatBanner { public static void Reset(){} public static void RestoreCustody(object state,bool dressNow){} }
    public class RTS_Camera : UnityEngine.MonoBehaviour { public bool enabled; }
    public static class RaidEvent
    {
        public const string SceneName="Prologue_Raid";
        public static string HostOf(string part)=>part==SceneName?"Prologue_Camp":part;
        public static void Resume(Scene scene){}
        internal static IReadOnlyList<ForestHunterDeparture> Hunters;
        internal static int CaptureCalls;
        internal static IReadOnlyList<ForestHunterDeparture> CaptureForestHunters(Scene scene)
        {
            CaptureCalls++;
            return Hunters;
        }
        public static bool Stage(PrologueDirector _)=>true;
    }
    public static class FogOfWar { public static void Reveal(UnityEngine.Vector3 p,float r){} }
    public static class RearguardMoment { public static void Play(Warrior w,string text){} }
    public static class Provocation
    {
        public static void Begin(Warrior w){}
        public static void Clear(){}
        public static bool HasShield(Warrior w)=>false;
    }
    public static class TrophyChest { public static void Abandon(){} }
    public class Soul
    {
        public string Id,PersonId,Kin;
        public int Level=1;
        public Core.MemorySeed Memory;
        public Core.Gender Gender;
        public Core.SinType Sin;
        public Core.MoralType Moral;
        public Core.Trade Trade;
        public float Get(Core.SinType s)=>20;
        public float[] CopySpectra()=>new float[7];
    }
    public class Reputation
    {
        public List<AOS.DeedRecord> Deeds = new();
        public float Fear,Respect;
    }
    public class Warrior : UnityEngine.MonoBehaviour
    {
        public string Id;
        public string DisplayName;
        public Soul Soul = new();
        public Reputation Reputation = new();
        public Core.Gender Gender;
        public Core.ShellType Shell;
        public Team Team;
        public bool IsDead,IsCommander;
        public int PocketGold,UnpaidMissions;
        public float HP=30,MaxHP=30,Loyalty=50;
        public void SetHealthFraction(float value)=>HP=MaxHP*value;
        public List<Inventory.InventoryItem> Carried = new();
        public List<Inventory.EquippedItem> CaptureEquipment()=>new();
    }
    public class SinbinderPlayer : Warrior
    {
        public static SinbinderPlayer Instance;
        public static bool Exists=>Instance!=null;
        public static UnityEngine.Vector3 Where=>Instance.transform.position;
    }
}
