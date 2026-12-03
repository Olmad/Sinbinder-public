// Headless stand-ins for Unity services not owned by the production AOS.
// Production BehaviourResolver and all 13 personality modules are compiled
// without modification. External perks, emotions and effects remain stubs.
using System;
using System.Collections.Generic;
using Sinbinder.AOS;
using Sinbinder.Gameplay;
using Sinbinder.Core;

namespace UnityEngine
{
    public sealed class SerializeField : Attribute {}
    public sealed class CreateAssetMenuAttribute : Attribute
    {
        public string fileName,menuName;
    }
    public sealed class HeaderAttribute : Attribute
    {
        public HeaderAttribute(string name) {}
    }
    public sealed class TooltipAttribute : Attribute
    {
        public TooltipAttribute(string name) {}
    }
    public sealed class RangeAttribute : Attribute
    {
        public RangeAttribute(float min,float max) {}
    }
    public class ScriptableObject
    {
        public string name;
        public static T CreateInstance<T>() where T:new() => new T();
    }
    public static class Resources
    {
        public static T Load<T>(string key) where T:class => null;
    }
    public static partial class Mathf
    {
        public static float Abs(float value)=>Math.Abs(value);
        public static float Min(float x,float y)=>Math.Min(x,y);
        public static float Clamp01(float x)=>Clamp(x,0f,1f);
    }
    public static partial class Debug
    {
        public static void Log(object value) {}
    }
}
namespace UnityEngine.SceneManagement
{
    public struct Scene
    {
        public string name;
    }
    public enum LoadSceneMode { Single, Additive }
    public static class SceneManager
    {
        public static event Action<Scene,LoadSceneMode> sceneLoaded;
        public static void Deliver(Scene scene, LoadSceneMode mode)
            => sceneLoaded?.Invoke(scene,mode);
    }
}
namespace Sinbinder.Core
{
    public sealed class LocationData
    {
        public string SceneName;
        public string Tag;
    }
    public sealed class LocationDatabase
    {
        public readonly List<LocationData> Locations=new List<LocationData>();
    }
    public sealed class NarrativePerk {}
    public enum Clarity { Trace }
    public static class Transparency
    {
        public static bool Shows(Clarity clarity)=>false;
    }
}
namespace Sinbinder.Gameplay
{
    public interface ISkillSet
    {
        IEnumerable<ActionType> SkillActions {get;}
        bool CanUseSkill(ActionType action);
    }
}
namespace Sinbinder.Dev
{
    public static class CaptureMode
    {
        public static bool NextRefusal=>false;
        public static void RefusalTaken() {}
    }
}
namespace Sinbinder.AOS
{
    public sealed class EmotionSystem
    {
        public static EmotionSystem Instance => null;
        public float GetEmotionWeight(Warrior warrior,string module)=>1f;
    }
    public sealed class PerkDatabase {}
    public static class PerkResolver
    {
        // A witness for the real Context selection. The full PerkResolver
        // remains stubbed here, but its caller must never see the live
        // Crypt tag while voting for an offscreen expedition.
        public static int OffscreenVoteChecks;
        public static int LiveSceneVoteChecks;
        public static void ApplyPerks(Dictionary<ActionType,float> scores,
            Warrior warrior,DecisionContext context,PerkDatabase db,string mutedTrait=null,List<TraitContribution> witness=null)
        {
            if(Core.LocationManager.HasTag("Crypt")) LiveSceneVoteChecks++;
            else OffscreenVoteChecks++;
        }
        public static string DecisiveTrait(Warrior warrior,Func<string,bool> obeysWithout)=>null;
    }
    public static class TemptationResolver
    {
        public static void Apply(Dictionary<ActionType,float> scores,
            DecisionContext context,float scale) {}
    }
    public static class AOSStats
    {
        public static void Record(Decision result,DecisionContext context) {}
    }
    public static class Counterfactual
    {
        public enum Factor { None }
        public static bool Enabled=>false;
        public static Factor Decisive(DecisionContext context,
            Func<DecisionContext,bool> predicate)=>Factor.None;
        public static bool DecisivePair(DecisionContext context,
            Func<DecisionContext,bool> predicate,out Factor first,out Factor second)
        { first=Factor.None;second=Factor.None;return false; }
        public static IEnumerable<string> Voices(SinType? sin)
            => Array.Empty<string>();
        public static string DecisiveVoice(IEnumerable<string> voices,
            Func<string,bool> predicate)=>null;
    }
}
