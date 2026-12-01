using System;
using System.Collections.Generic;
using System.Linq;
using Sinbinder.Core;
using Sinbinder.Gameplay;
using Sinbinder.UI;
using UnityEngine;

internal static class SoulPurseChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var purse = HarvestableBodyChecks.OpenInventory();
        HarvestableBodyChecks.FillPack(purse);
        var hero = new SinbinderPlayer { Team = Team.Player };
        var harvester = new SoulHarvester { TestComponent = hero };
        var journal = new BattleLogUI();
        BattleLogUI.Active = journal;
        var souls = SoulManager.Instance = new SoulManager();
        var field = CombatManager.Instance = new CombatManager();
        // The nearer enemy has no harvestable soul left, but still has money.
        var neighbour = Body(17, 0.5f);
        var selected = Body(41, 1.2f);
        field.BodiesOnField.AddRange(new[] { neighbour, selected });

        try
        {
            souls.Pending = new FadingSoul { BodyLoot = selected };
            harvester.HarvestNow();
            check(purse.Gold == 41 && purse.Count == purse.MaxSlots && neighbour.GoldValue == 17 &&
                  selected.GoldValue == 0 && selected.HasEquipment,
                "the hero takes the harvested soul's purse even when another enemy body is closer");
            check(hero.Reputation.Deeds.Count == 1 && PurseReports() == 1,
                "the accepted purse is announced once alongside the soul harvest");

            harvester.HarvestNow();
            check(purse.Gold == 41 && neighbour.GoldValue == 17 && PurseReports() == 1,
                "a second harvest with no soul cannot take another corpse's money");

            souls.Pending = new FadingSoul { BodyLoot = selected };
            harvester.HarvestNow();
            souls.Pending = new FadingSoul();
            harvester.HarvestNow();
            check(purse.Gold == 41 && neighbour.GoldValue == 17 && PurseReports() == 1,
                "an empty or unlinked corpse does not redirect the harvest to a neighbour's wallet");

            var ally = Body(23, 1f);
            ally.Foe = false;
            souls.Pending = new FadingSoul { BodyLoot = ally };
            harvester.HarvestNow();
            check(purse.Gold == 41 && ally.GoldValue == 23 && neighbour.GoldValue == 17 && PurseReports() == 1,
                "harvesting an allied soul never enlists a different corpse's purse or takes the ally's gold");

            var pending = souls.Pending = new FadingSoul { BodyLoot = neighbour };
            Satchel.OpenJar = -1;
            harvester.HarvestNow();
            check(souls.Pending == pending && neighbour.GoldValue == 17 && purse.Gold == 41,
                "full jars leave both the pending soul and its purse at the source");

            Satchel.OpenJar = 0;
            purse.SetGold(int.MaxValue - 1);
            harvester.HarvestNow();
            check(souls.Pending == null && purse.Gold == int.MaxValue - 1 && neighbour.GoldValue == 17 &&
                  PurseReports() == 1, "a wallet that cannot accept the whole purse leaves its coins on the exact corpse");
        }
        finally
        {
            CombatManager.Instance = null;
            SoulManager.Instance = null;
            Satchel.OpenJar = 0;
            BattleLogUI.Active = null;
            HarvestableBodyChecks.ResetInventory();
        }

        int PurseReports() => journal.Lines.Count(line => line.StartsWith("Кошель убитого", StringComparison.Ordinal));
    }

    private static HarvestableBody Body(int gold, float place)
    {
        var body = new HarvestableBody { Foe = true };
        body.Initialize(ShellType.Living, gold, true, "Knife");
        body.transform.position = new Vector3(place, 0f, 0f);
        return body;
    }
}

namespace UnityEngine
{
    internal readonly record struct Vector3(float x, float y, float z);
    internal static class Time
    {
        public static float deltaTime => 0f;
        public static int frameCount => 1;
    }
    internal sealed class WaitForSeconds { public WaitForSeconds(float delay) { } }
}

namespace UnityEngine.AI
{
    internal sealed class NavMeshAgent
    {
        public bool enabled => false;
        public bool isOnNavMesh => false;
        public bool isStopped { get; set; }
        public void ResetPath() { }
    }
}

namespace Sinbinder.Core
{
    internal enum Act { Harvest }
    internal static class Controls { public static bool Down(Act act) => false; }
    internal static class SoulDecay { public static string Describe(SoulQuality quality) => quality.ToString(); }
    internal static class Satchel
    {
        internal static int OpenJar { get; set; }
        public static int FreeJar() => OpenJar;
    }
}

namespace Sinbinder.Gameplay
{
    internal sealed class CombatManager
    {
        internal static CombatManager Instance { get; set; }
        internal List<HarvestableBody> BodiesOnField { get; } = new();
    }
    internal sealed class FadingSoul
    {
        internal HarvestableBody BodyLoot { get; set; }
        internal string NameAtDeath => "Hunter";
        internal SoulQuality SoulQuality => SoulQuality.Shock;
    }
    internal sealed class SoulManager
    {
        internal static SoulManager Instance { get; set; }
        internal FadingSoul Pending { get; set; }
        internal FadingSoul TryHarvestIntoJar(Vector3 position, int jar)
        {
            var harvested = Pending;
            Pending = null;
            return harvested;
        }
    }
    internal static class Lords { public static bool Active => false; }
    internal sealed class WarriorAnimation
    {
        public static float GatherFor => 1.5f;
        public void Gather() { }
    }
    internal sealed class TestReputation { public List<AOS.DeedRecord> Deeds { get; } = new(); }
}

namespace Sinbinder.AOS
{
    internal enum DeedType { DigMostSouls }
    internal sealed class DeedRecord
    {
        public DeedType Type;
        public float Importance;
    }
    internal static class TitleManager { public static void UpdateTitle(Warrior warrior) { } }
}

namespace Sinbinder.Crypt { internal sealed class SoulShelf { } }
