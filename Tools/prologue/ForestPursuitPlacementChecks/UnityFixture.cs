using System;
using System.Collections.Generic;
using Sinbinder.Gameplay;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UnityEngine
{
    public class GameObject {public Scene scene;}
    public class Transform {public Vector3 position;}
    public static class Application { public static bool isEditor=true, isFocused=true; }
    public static class Debug { public static bool isDebugBuild=false; }
    public static class Time { public static float timeScale=1f; }
    public struct Vector3
    {
        public float x,y,z;
        public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        public static Vector3 down => new(0,-1,0);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static float Distance(Vector3 a,Vector3 b)=>MathF.Sqrt((a.x-b.x)*(a.x-b.x)+(a.y-b.y)*(a.y-b.y)+(a.z-b.z)*(a.z-b.z));
        public static Vector3 Lerp(Vector3 a,Vector3 b,float t)=>new(a.x+t*(b.x-a.x),a.y+t*(b.y-a.y),a.z+t*(b.z-a.z));
    }
    public enum QueryTriggerInteraction { Ignore }
    public class Collider { public GameObject gameObject=new(); }
    public struct RaycastHit { public Collider collider; }
    public static class Physics
    {
        public const int DefaultRaycastLayers = -1;
        public static bool Valid=true,Foreign=false;
        public static bool Raycast(Vector3 p, Vector3 dir, out RaycastHit hit,float d,int mask,QueryTriggerInteraction q)
        {
            hit=new RaycastHit{collider=new Collider()};
            hit.collider.gameObject.scene=Foreign?new Scene("Foreign",99):SceneManager.Active;
            return Valid;
        }
    }
    public struct Bounds { public Bounds(Vector3 c,Vector3 s){} }
    public class Camera
    {
        public static Camera[] allCameras=Array.Empty<Camera>();
        public bool isActiveAndEnabled=true,FootprintVisible=false;
        public GameObject gameObject=new();
    }
    public static class GeometryUtility
    {
        public static Camera CalculateFrustumPlanes(Camera c)=>c;
        public static bool TestPlanesAABB(Camera c,Bounds b)=>c.FootprintVisible;
    }
}

namespace UnityEngine.SceneManagement
{
    public readonly record struct Scene(string name,int handle);
    public static class SceneManager
    {
        public static Scene Active;
        public static Scene GetActiveScene()=>Active;
    }
}

namespace UnityEngine.AI
{
    public enum NavMeshPathStatus {PathComplete,PathPartial,PathInvalid}
    public struct NavMeshHit {public Vector3 position;}
    public class NavMeshPath
    {
        public NavMeshPathStatus status;
        public Vector3[] corners;
    }
    public static class NavMesh
    {
        public const int AllAreas=-1;
        public static bool HasMesh=true;
        public static bool Partial=false;
        public static int Asks;
        public static Func<Vector3,Vector3,Vector3[]> Stitch;
        public static bool SamplePosition(Vector3 p,out NavMeshHit hit,float r,int mask)
        {
            ++Asks; hit=new NavMeshHit{position=p}; return HasMesh;
        }
        public static bool CalculatePath(Vector3 from,Vector3 to,int mask,NavMeshPath result)
        {
            result.status=Partial?NavMeshPathStatus.PathPartial:NavMeshPathStatus.PathComplete;
            result.corners=Stitch?.Invoke(from,to)??new[]{from,to};
            return HasMesh;
        }
    }
}
namespace Sinbinder.Core
{
    public enum Trade{None,Tracker}
    public static class SaveSystem{public static bool Arriving=false;}
    public sealed class GamePauseController {public static GamePauseController Instance=new();public bool Held=false, IsPaused=false;}
}
namespace Sinbinder.Dev
{
    public static class PhotoMode{public static bool Active=false;}
    public static class InputHush{public static bool Held=false;}
    public static class CheatConsole{public static bool OwnsEscape=false;}
}
namespace Sinbinder.Gameplay
{
    public sealed class SinbinderPlayer
    {
        public static SinbinderPlayer Instance;
        public static bool Exists=>Instance!=null;
        public GameObject gameObject=new();
        public Transform transform=new();
        public bool IsDead=false;
    }
    public static class SquadRoster
    {
        internal static IReadOnlyList<ForestHunterDeparture> Manifest;
        internal static int Handle=73;
        internal static bool TryReadForestHunters(string scene,int handle,out IReadOnlyList<ForestHunterDeparture> roster)
        {
            roster=scene=="Prologue_ForestTransition"&&handle==Handle?Manifest:null;
            return roster!=null;
        }
    }
}

namespace Sinbinder.UI { public static class Modal { public static bool Any=false; } }
