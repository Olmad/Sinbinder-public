using System;
using System.Collections.Generic;
using Sinbinder.Core;
using Sinbinder.Gameplay;
using Sinbinder.Inventory;

namespace UnityEngine
{
    public sealed class SerializeField:Attribute {}
    public sealed class Tooltip:Attribute { public Tooltip(string _){} }
    public static class Mathf
    {
        public static float Clamp(float x,float min,float max)=>Math.Clamp(x,min,max);
        public static int Min(int a,int b)=>Math.Min(a,b);
        public static float Abs(float f)=>Math.Abs(f);
    }
}

namespace Sinbinder.AOS
{
    public enum ActionType { Attack }
    public sealed class NarrativePerk { public string PerkName,RelatedCharacterID; public bool IsFound; }
    public static class TitleManager { public static string TitleOf(Warrior w)=>w.FixtureTitle; }
}
namespace Sinbinder.Core
{
    public enum Gender { Male, Female }
    public static class Loc {public static string T(string s)=>s; public static string N(string s)=>s;}
    public sealed class SavedMemory
    {
        public SavedMemory CopyAtAge(float elapsed,string owner=null)=>this;
        public bool IsValidForTransfer()=>false;
    }
}
namespace Sinbinder.Gameplay
{
    public enum Team { Player, Enemy, Neutral }
    public sealed class ReputationData {public bool LegendaryUnlocked;}
    public sealed class Warrior : UnityEngine.MonoBehaviour
    {
        public string Id,FixtureTitle;
        public SoulData Soul;
        public bool IsDead,IsCommander;
        public bool isActiveAndEnabled=true;
        public Team Team=Team.Enemy;
        public ShellType Shell=ShellType.Living;
        public ReputationData Reputation=new();
        public List<EquippedItem> Gear=new();
        public List<EquippedItem> CaptureEquipment()=>Gear;
    }
    public sealed class Damageable
    {
        public Warrior Warrior;
        public float HP=10f,MaxHP=40f;
        public bool IsDead=>HP<=0;
        public bool HasRetreated;
    }
}
