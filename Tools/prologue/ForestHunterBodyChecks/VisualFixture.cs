using System;
using System.Collections.Generic;
using System.Linq;
using Sinbinder.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UnityEngine
{
    public enum FindObjectsInactive { Include }
    public enum FindObjectsSortMode { None }
    public class Object
    {
        public bool Destroyed;
        public static void Destroy(Object value) => value.Destroyed = true;
        public static T[] FindObjectsByType<T>(FindObjectsInactive _,FindObjectsSortMode __) where T:MonoBehaviour
            => GameObject.All.Where(g=>!g.Destroyed).SelectMany(x=>x.GetComponentsInChildren<T>(true)).Distinct().ToArray();
        public static GameObject Instantiate(GameObject prefab,Transform parent,bool _)
        {
            var clone=new GameObject(prefab.name);
            clone.transform.SetParent(parent,false);
            if(prefab.GetComponentInChildren<Animator>(true)!=null)clone.AddComponent<Animator>();
            if(prefab.GetComponentInChildren<SkinnedMeshRenderer>(true)!=null)clone.AddComponent<SkinnedMeshRenderer>();
            return clone;
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform=>gameObject.transform;
    }
    public class MonoBehaviour : Component { public T GetComponentInChildren<T>(bool include) where T:Component => gameObject.GetComponentInChildren<T>(include); }
    public class Collider : Component {}
    public class Animator : Component
    {
        public int LastPlayed;
        public static int StringToHash(string s) => s.EndsWith("Walk",StringComparison.Ordinal)?2:1;
        public bool HasState(int layer,int state)=>true;
        public void CrossFadeInFixedTime(int state,float duration,int layer){ LastPlayed=state; }
        public bool applyRootMotion;
        public RuntimeAnimatorController runtimeAnimatorController;
    }
    public class SkinnedMeshRenderer : Component { public object sharedMesh=new(); }
    public class RuntimeAnimatorController : Object {}
    public class GameObject : Object
    {
        public static readonly List<GameObject> All=new();
        private readonly List<Component> _parts=new();
        public readonly Transform transform;
        public readonly Scene scene;
        public string name;
        public bool activeSelf=true;
        public bool activeInHierarchy=>activeSelf&&(transform.parent==null||transform.parent.gameObject.activeInHierarchy);
        public GameObject(string label){name=label;scene=SceneManager.GetActiveScene();transform=AddComponent<Transform>();All.Add(this);}
        public void SetActive(bool active)=>activeSelf=active;
        public T AddComponent<T>() where T:Component,new(){var t=new T{gameObject=this};_parts.Add(t);return t;}
        public T[] GetComponentsInChildren<T>(bool include) where T:Component =>
            (include||activeInHierarchy?_parts.OfType<T>():Enumerable.Empty<T>())
            .Concat(All.Where(g=>!g.Destroyed&&g.transform.parent==transform).SelectMany(g=>g.GetComponentsInChildren<T>(include))).ToArray();
        public T GetComponentInChildren<T>(bool include) where T:Component => GetComponentsInChildren<T>(include).FirstOrDefault();
    }
    public static class Time { public static float deltaTime=.016f,timeScale=1f; }
    public class Transform : Component
    {
        public T GetComponentInChildren<T>(bool include) where T:Component => gameObject.GetComponentInChildren<T>(include);
        public Transform parent;
        public Vector3 position,localScale;
        public Quaternion localRotation, rotation;
        public void SetParent(Transform p,bool _) => parent=p;
    }
    public struct Quaternion {public static Quaternion identity=>default;}
    public readonly struct Vector3
    {
        public readonly float x,y,z;
        public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        public float sqrMagnitude=>x*x+y*y+z*z;
        public static Vector3 down => new Vector3(0,-1,0);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);
        public static float Distance(Vector3 a,Vector3 b)=>MathF.Sqrt((a-b).sqrMagnitude);
        public static Vector3 Lerp(Vector3 a,Vector3 b,float t)=>new(a.x+(b.x-a.x)*t,a.y+(b.y-a.y)*t,a.z+(b.z-a.z)*t);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
    }
    public static class Resources
    {
        public static readonly Dictionary<string,Object> Assets=new();
        public static T Load<T>(string key) where T:Object => Assets.TryGetValue(key,out var item)?item as T:null;
    }
}
namespace UnityEngine.SceneManagement
{
    public readonly struct Scene : IEquatable<Scene>
    {
        public readonly string name;
        public readonly int handle;
        public Scene(string name,int handle){this.name=name;this.handle=handle;}
        public bool Equals(Scene value)=>value.name==name&&value.handle==handle;
        public override bool Equals(object o)=>o is Scene s&&Equals(s);
        public override int GetHashCode()=>HashCode.Combine(name,handle);
        public static bool operator ==(Scene a,Scene b)=>a.Equals(b);
        public static bool operator !=(Scene a,Scene b)=>!a.Equals(b);
    }
    public static class SceneManager
    {
        public static Scene Active;
        public static Scene GetActiveScene()=>Active;
    }
}
namespace Sinbinder.Gameplay
{
    public static class SquadRoster
    {
        internal readonly struct Companion
        {
            internal readonly string BodyId,SoulId,PersonId;
            internal Companion(string body,string soul,string person){BodyId=body;SoulId=soul;PersonId=person;}
        }
        internal static IReadOnlyList<ForestHunterDeparture> Hunters;
        internal static IReadOnlyList<Companion> Companions=Array.Empty<Companion>();
        internal static bool TryReadForestHunters(string scene,int handle,out IReadOnlyList<ForestHunterDeparture> hunters)
        {hunters=scene=="Prologue_ForestTransition"&&handle==7?Hunters:null;return hunters!=null;}
        internal static bool TryReadForestCompanions(string scene,int handle,out IReadOnlyList<Companion> companions)
        {companions=scene=="Prologue_ForestTransition"&&handle==7?Companions:null;return companions!=null;}
    }
    public static class HunterSquadSpawner
    {
        internal static bool TryForestVisualShape(Trade rank,bool legendary,out float h,out float g)
        {
            (h,g)=rank switch{
                Trade.OrderHunter=>(1.30f,.55f), Trade.Tracker=>(1.15f,.42f), Trade.Inquisitor=>(1.45f,.62f),
                Trade.Catcher=>(1.25f,.60f),_=>(0f,0f)};
            if(legendary)h*=1.12f;
            return h>0f;
        }
    }
    public static class Wardrobe
    {
        public static string Missing;
        public static readonly List<string> Pieces=new();
        public static GameObject WearStaged(GameObject model,string item)
        {
            if(model.activeInHierarchy)throw new InvalidOperationException("outfit must be assembled inactive");
            if(item==Missing)return null;
            Pieces.Add(item);
            var piece=new GameObject(item);piece.transform.SetParent(model.transform,false);return piece;
        }
    }
}
