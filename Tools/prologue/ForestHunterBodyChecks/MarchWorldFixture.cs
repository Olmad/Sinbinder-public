using UnityEngine.SceneManagement;
using UnityEngine;
namespace UnityEngine
{
    public static class Application { public static bool isEditor=true, isFocused=true; }
    public static class Debug { public static bool isDebugBuild=false; }
    public enum QueryTriggerInteraction { Ignore }
    public struct RaycastHit { public Collider collider; }
    public static class Physics
    {
        public const int DefaultRaycastLayers=-1;
        public static Collider Floor;
        public static bool Raycast(Vector3 p,Vector3 d,out RaycastHit hit,float dist,int mask,QueryTriggerInteraction triggers)
        { hit=new RaycastHit{collider=Floor};return Floor!=null; }
    }
    public struct Bounds { public Bounds(Vector3 c,Vector3 s){} }
    public class Camera : MonoBehaviour
    { public static Camera[] allCameras;public bool isActiveAndEnabled=true,visible; }
    public static class GeometryUtility
    {
        public static Camera CalculateFrustumPlanes(Camera camera)=>camera;
        public static bool TestPlanesAABB(Camera camera,Bounds bounds)=>camera.visible;
    }
}
namespace UnityEngine.AI
{
    public enum NavMeshPathStatus { PathComplete,PathPartial }
    public struct NavMeshHit { public Vector3 position; }
    public class NavMeshPath { public NavMeshPathStatus status;public Vector3[] corners; }
    public static class NavMesh
    {
        public const int AllAreas=-1;
        public static bool NoMesh,Obstructed;
        public static int LastRayMask,RayCalls;
        public static bool SamplePosition(Vector3 p,out NavMeshHit hit,float r,int mask)
        {hit=new NavMeshHit{position=p};return !NoMesh;}
        public static bool CalculatePath(Vector3 a,Vector3 b,int mask,NavMeshPath path)
        {path.status=NavMeshPathStatus.PathComplete;path.corners=new[]{a,b};return !NoMesh;}
        public static bool Raycast(Vector3 a,Vector3 b,out NavMeshHit hit,int mask)
        {hit=new NavMeshHit();RayCalls++;LastRayMask=mask;return Obstructed;}
    }
}
namespace Sinbinder.Core
{
    public static class SaveSystem { public static bool Arriving; }
    public sealed class GamePauseController { public static GamePauseController Instance;public bool Held,IsPaused; }
}
namespace Sinbinder.Dev
{
    public static class PhotoMode { public static bool Active; }
    public static class InputHush { public static bool Held; }
    public static class CheatConsole { public static bool OwnsEscape; }
}
namespace Sinbinder.UI { public static class Modal { public static bool Any; } }
namespace Sinbinder.Gameplay
{
    public sealed class SinbinderPlayer:MonoBehaviour
    {public static SinbinderPlayer Instance;public static bool Exists=>Instance!=null;public bool IsDead;}
    public sealed class PrologueForestHeroWalking:MonoBehaviour
    {
        public bool isActiveAndEnabled=true;
        public T GetComponent<T>() where T:Component=>gameObject.GetComponentInChildren<T>(true);
    }
    public sealed class PrologueForestCompanionWalking:MonoBehaviour
    {public bool Occupied;public bool OccupiesVisualSlot(Vector3 p,float radius)=>Occupied;}
}
