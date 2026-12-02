using System;
using System.Collections.Generic;
using Sinbinder.Core;
using Sinbinder.Inventory;
using UnityEngine;

namespace UnityEngine
{
    [AttributeUsage(AttributeTargets.Field)]
    internal sealed class SerializeField : Attribute { }

    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType type) { }
    }

    internal enum RuntimeInitializeLoadType { SubsystemRegistration }

    public class MonoBehaviour
    {
        protected object gameObject { get; } = new object();
        protected void DontDestroyOnLoad(object value) { }
        protected void Destroy(object value) { }
    }

    public class Object
    {
        public static T FindFirstObjectByType<T>() where T : class => null;
    }

    public sealed class Transform
    {
        public Vector3 position { get; set; }
    }

    public struct Vector3 { }

    internal static class Debug
    {
        public static void Log(string message) { }
    }

    internal static class Mathf
    {
        public static int Min(int a, int b) => Math.Min(a, b);
        public static bool Approximately(float a, float b) => Math.Abs(a - b) < 0.00001f;
    }
}

namespace Sinbinder.Core
{
    public sealed class SoulData
    {
        private readonly float[] _spectra = new float[7];
        public SinType Sin { get; set; }
        public int Level { get; set; } = 1;

        public float Get(SinType sin) => _spectra[(int)sin];
        public void Set(SinType sin, float value) => _spectra[(int)sin] = value;
        public static string GetSinName(SinType sin) => sin.ToString();
    }

    internal static class Loc
    {
        public static string T(string value) => value;
        public static string N(string value) => value;
        public static string Name(string value) => value ?? "";
        public static string F(string format, params object[] args) => string.Format(format, args);
    }

    internal static class Grammar
    {
        public static string For(bool gender, string value) => value;
        public static string Pick(bool gender, string male, string female) => gender ? female : male;
    }
}

namespace Sinbinder.Gameplay
{
    public enum Team { Player, Enemy, Neutral }

    public class Warrior
    {
        private readonly InventoryItem[] _worn = new InventoryItem[6];
        private readonly List<InventoryItem> _carried = new List<InventoryItem>();

        public IReadOnlyList<InventoryItem> Carried => _carried;
        public SoulData Soul { get; set; } = new SoulData();
        public bool IsDead { get; set; }
        public bool Gender { get; set; }
        public Team Team { get; set; } = Team.Player;
        public int PocketGold { get; private set; }
        public int UnpaidMissions { get; set; }
        public Transform transform { get; } = new Transform();
        public string DisplayName { get; set; } = "Test warrior";
        public bool FailNextGive { get; set; }

        public InventoryItem Worn(GearSlot slot)
            => EquippedItem.IsSupported(slot) ? _worn[(int)slot] : null;

        public GearSlot FreePlaceFor(InventoryItem item)
            => item == null ? GearSlot.None : FreePlaceFor(item.Slot);

        internal GearSlot FreePlaceFor(GearSlot own)
        {
            if (!EquippedItem.IsSupported(own)) return GearSlot.None;
            if (Worn(own) == null) return own;
            if (own == GearSlot.Weapon && Worn(GearSlot.Offhand) == null)
                return GearSlot.Offhand;
            return GearSlot.None;
        }

        public bool Give(InventoryItem item)
        {
            if (FailNextGive)
            {
                FailNextGive = false;
                return false;
            }
            return Wear(item, FreePlaceFor(item));
        }

        public bool Wear(InventoryItem item, GearSlot slot)
        {
            if (item == null || !item.Fits(slot) || Worn(slot) != null || _carried.Contains(item))
                return false;
            _worn[(int)slot] = item;
            Arrange();
            return true;
        }

        public bool Drop(InventoryItem item)
        {
            if (item == null) return false;
            for (int slot = 0; slot < _worn.Length; slot++)
            {
                if (!ReferenceEquals(_worn[slot], item)) continue;
                _worn[slot] = null;
                Arrange();
                return true;
            }
            return false;
        }

        public void SeedGear(GearSlot slot, InventoryItem item)
        {
            _worn[(int)slot] = item;
            Arrange();
        }

        public void Pocket(int gold) => PocketGold = checked(PocketGold + gold);

        public int EmptyPocket()
        {
            int amount = PocketGold;
            PocketGold = 0;
            return amount;
        }

        public void PaySalary(int amount) => UnpaidMissions = 0;

        private void Arrange()
        {
            int main = (int)GearSlot.Weapon;
            int off = (int)GearSlot.Offhand;
            var second = _worn[off];
            if (second != null && second.Slot == GearSlot.Weapon
                && (_worn[main] == null || second.AttackBonus > _worn[main].AttackBonus))
            {
                _worn[off] = _worn[main];
                _worn[main] = second;
            }
            _carried.Clear();
            foreach (var item in _worn)
                if (item != null) _carried.Add(item);
        }
    }

    public sealed class SinbinderPlayer : Warrior
    {
        public static bool Exists { get; set; }
        public static SinbinderPlayer Instance { get; set; }
    }

    public sealed class Damageable
    {
        public Warrior Warrior;
        public bool IsDead => Warrior == null || Warrior.IsDead;
    }

    internal static class BodyWorth
    {
        public static int Gold(ShellType shell, SoulData soul) => 0;
        public static bool HasEquipment(ShellType shell, SoulData soul) => false;
        public static string Equipment(ShellType shell, SoulData soul) => null;
    }

    internal static class SquadRoster
    {
        public static void SyncEquipment(Warrior warrior) { }
    }
}

namespace Sinbinder.AOS
{
    internal sealed class MemoryProcessor
    {
        public static MemoryProcessor Instance { get; set; }
        public void RecordInteraction(Sinbinder.Gameplay.Warrior warrior,
            Sinbinder.Gameplay.SinbinderPlayer lord, string what) { }
    }
}

namespace Sinbinder.UI
{
    internal static class SalaryPanelUI
    {
        public static bool Owes(Sinbinder.Gameplay.Warrior warrior) => false;
        public static void Settle(Sinbinder.Gameplay.Warrior warrior) { }
    }

    internal sealed class BattleLogUI
    {
        public void Write(string message) { }
    }
}

namespace Sinbinder
{
    internal static class Audio
    {
        internal static class Sfx
        {
            public static void Coins(Vector3 position) { }
        }
    }
}