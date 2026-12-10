// Standalone compile-and-run integration harness. Production
// AutoBattleResolver.cs, BattleRecord.cs and ExpeditionCombatFacts.cs
// compile unchanged; only Unity/decision inputs are minimal fakes.
using System;
using System.Collections.Generic;
using System.Linq;
using Sinbinder.AOS;
using Sinbinder.Gameplay;

namespace UnityEngine
{
    public static partial class Mathf
    {
#if REAL_AOS
        public static bool Approximately(float a, float b)
            => Math.Abs(b - a) < Math.Max(0.000001f * Math.Max(Math.Abs(a), Math.Abs(b)), float.Epsilon * 8f);
#endif
        public static int Max(int a,int b) => Math.Max(a,b);
        public static float Max(float a,float b) => Math.Max(a,b);
        public static int RoundToInt(float v) => (int)MathF.Round(v);
    }
    public static class Application { public static bool isPlaying=true; }
    public static partial class Object
    {
        public static void Destroy(GameObject obj)
        {
            if(obj!=null) obj.WasDestroyed=true;
        }
        public static void DestroyImmediate(GameObject obj) => Destroy(obj);
    }
    public sealed class Transform
    {
        public void SetParent(Transform parent) {}
    }
    public sealed partial class GameObject
    {
        public readonly string name;
        public readonly Transform transform=new Transform();
        public int scene;
        public bool activeSelf {get;private set;}=true;
        public bool WasDestroyed {get;internal set;}
        public GameObject(string name) { this.name=name; }
        public void SetActive(bool active) => activeSelf=active;
        public T AddComponent<T>() where T : new() => new T();
    }
}
namespace Sinbinder.Core
{
#if !REAL_AOS
    public enum Gender { Male, Female }
#endif
    public enum SinType { Greed, Wrath, Pride, Envy, Sloth, Gluttony, Lust }
    public enum MoralType { Vicious, Neutral, Pious }
    public enum ShellType { Skeleton }
    public enum Trade { None, Hunter, Peasant, Archer, Alchemist, Mage }
    public sealed class MemorySeed
    {
        public string Story;
        public string Trigger;
        public readonly List<object> NarrativePerks=new List<object>();
        public static MemorySeed Copy(MemorySeed source)
        {
            if(source==null) return null;
            var result=new MemorySeed{Story=source.Story,Trigger=source.Trigger};
            result.NarrativePerks.AddRange(source.NarrativePerks);
            return result;
        }
    }
    public sealed class SoulData
    {
        public string Name;
        public SinType Sin;
        public Gender Gender;
        public int Level = 1;
        public float Greed;
        public MoralType Moral;
        public Trade Trade {get;private set;}
        public string Id=Guid.NewGuid().ToString();
        public string PersonId;
        public string Kin="";
        public MemorySeed Memory;
        public bool HasMemory => Memory!=null && !string.IsNullOrEmpty(Memory.Story);
        public const int SpectrumCount=7;
        public readonly float[] Spectra=new float[SpectrumCount];
        public float[] CopySpectra() => (float[])Spectra.Clone();
        public SoulData() {}
        public SoulData(string name, SinType sin, MoralType moral, int level,
            float intensity,MemorySeed memory,Gender gender)
        {
            Name=name;Sin=sin;Level=level;Gender=gender;Greed=intensity;Memory=memory;
            Spectra[(int)sin]=intensity;
        }
        public void SetTrade(Trade trade) => Trade=trade;
        public static SoulData FromRoster(string name,SinType sin,MoralType moral,float intensity,
            int level,float[] spectra,MemorySeed memory,Gender gender,string id,string kin,string personId)
        {
            var soul=new SoulData(name,sin,moral,spectra==null ? 1 : level,intensity,memory,gender);
            soul.Moral=moral;
            if(spectra!=null)
            {
                Array.Copy(spectra,soul.Spectra,SpectrumCount);
                if(!string.IsNullOrEmpty(id)) soul.Id=id;
                soul.Kin=kin ?? "";
            }
            soul.PersonId=spectra!=null && !string.IsNullOrEmpty(personId) ? personId : soul.Id;
            return soul;
        }
        public float Get(SinType type) => Spectra[(int)type];
    }
    public sealed class RelationshipSystem
    {
        public RelationshipSystem(object memories) {}
    }
#if !REAL_AOS
    // The combined REAL_AOS test builds the actual LocationManager.cs.
    // Older AOS harnesses intentionally use a tiny equivalent boundary.
    public static class LocationManager
    {
        private sealed class Scope : IDisposable
        {
            public void Dispose() {}
        }
        public static IDisposable ForOffscreenSite(params string[] tags)
            => new Scope();
    }
#endif
}
namespace Sinbinder.Inventory
{
    public sealed partial class InventoryItem {}
    public struct EquippedItem {}
}
namespace Sinbinder.Gameplay
{
    public enum Team { Player, Enemy, Neutral }
    public static class BodyWorth
    {
        public static int Gold(Core.ShellType shell,Core.SoulData soul) => 3;
    }
    public static partial class SquadRoster
    {
        public sealed partial class Member
        {
            public string Name;
            public Core.SinType Sin;
            public Core.MoralType Moral;
            public Core.Gender Gender;
            public Core.ShellType Shell;
            public float Intensity, Loyalty, HealthFraction;
            public bool IsCommander;
            public int UnpaidMissions, Pocket;
            public Core.MemorySeed Seed;
            public float[] SoulSpectra;
            public int SoulLevel;
            public string SoulId, SoulKin, SoulPersonId;
            public Core.Trade Trade;
            public List<Inventory.InventoryItem> Gear=new List<Inventory.InventoryItem>();
            public List<Inventory.EquippedItem> Equipment;
        }
    }
    public partial class Warrior
    {
        private static int ids;
        public string Id;
        public string DisplayName;
        public Core.Gender Gender;
        public Team Team;
        public Core.SoulData Soul;
        public Core.ShellType Shell;
        public int UnpaidMissions;
        public int PocketGold {get;private set;}
        public float HP, MaxHP, Attack, Loyalty;
        public ActionType PreferredAction = ActionType.Attack;
        public bool ThrowDecision;
        public bool IsDead => HP<=0f;
        public Warrior() { }
        public Warrior(string name, Team team, float health=15f,float damage=5f)
        {
            Id=name+"-id";DisplayName=name;Team=team;
            MaxHP=health;HP=health;Attack=damage;
            Soul=new Core.SoulData();
        }
        public void Initialize(Core.SoulData soul,Core.ShellType shell,
            Core.RelationshipSystem relations,bool isCommander,Team team)
        {
            Id="temp-"+(++ids);DisplayName=soul.Name;Soul=soul;
            Shell=shell;Gender=soul.Gender;Team=team;
            HP=MaxHP=15f;Attack=5f;Loyalty=50f;
        }
        public bool RestoredBoundBody {get;private set;}
        internal void RestoreBoundBody(Core.SoulData soul,Core.ShellType shell,
            Core.RelationshipSystem relations,bool isCommander,Team team,string warriorId)
        {
            Initialize(soul,shell,relations,isCommander,team);
            if(!string.IsNullOrEmpty(warriorId)) Id=warriorId;
            RestoredBoundBody=true;
        }
        public void ChangeLoyalty(float value) { Loyalty+=value; }
        public void SetHealthFraction(float fraction) { HP=MaxHP*fraction; }
        public void RestoreAutoExpeditionSnapshot(string stableId,
            float fraction,bool dead,Team team)
        {
            Id=stableId;Team=team;HP=dead ? 0f : MaxHP*fraction;
        }
        public void RestoreEquipment(IReadOnlyList<Inventory.EquippedItem> equipment,
            IReadOnlyList<Inventory.InventoryItem> legacy) {}
        public void Pocket(int coins)
        {
            if(coins<=0) return;
            PocketGold=checked(PocketGold+coins);
#if BOARD_SHIM
            if (SquadRoster.TryGet(DisplayName, out var member) && !member.IsAway && member.WarriorId == Id)
                member.Pocket=PocketGold;
#endif
        }
        public void TakeDamage(float damage)
        {
            HP=Math.Max(0f,HP-Math.Max(0f,damage));
        }
        public void Heal(float amount) { HP=Math.Min(MaxHP,HP+amount); }
        public T[] GetComponents<T>() => Array.Empty<T>();
    }
}
namespace Sinbinder.AOS
{
#if !REAL_AOS
    public enum ActionType { Attack, SaveAlly, BribeEnemy, Flee, Loot, Idle }
#endif
#if !REAL_AOS
    public enum SquadStrategy { Balanced, Aggressive, Defensive }
    public static class SquadOrders
    {
        public static SquadStrategy Current {get; private set;} = SquadStrategy.Defensive;
        public static void Set(SquadStrategy strategy) => Current=strategy;
        public static SquadStrategy FromSin(Sinbinder.Core.SinType sin)
            => SquadStrategy.Balanced;
        private sealed class NoVisualChange : IDisposable
        {
            public void Dispose() {}
        }
        public static IDisposable UseForSimulation(SquadStrategy strategy)
            => new NoVisualChange();
    }
#endif
    public sealed class MemoryProcessor
    {
        public static MemoryProcessor Instance {get;}=new MemoryProcessor();
#if REAL_AOS
        public List<MemoryRecord> GetMemories(Warrior warrior)
            => new List<MemoryRecord>();
#endif
    }
#if !REAL_AOS
    public sealed class DecisionContext
    {
        public Warrior Actor;
        public string RescueTargetId;
    }
#endif
    public static class AutoBattleContext
    {
        public static DecisionContext Create(Warrior warrior,List<Warrior> allies,
            List<Warrior> enemies)
        {
            var wounded=allies.Where(w=>w!=null && w!=warrior && !w.IsDead && w.HP<w.MaxHP*0.5f)
                .OrderBy(w=>w.HP).FirstOrDefault();
#if REAL_AOS
            return new DecisionContext {
                CurrentHP=warrior.HP,MaxHP=warrior.MaxHP,
                NearbyEnemies=enemies.Count(w=>w!=null && !w.IsDead),
                EnemiesInSight=enemies.Count(w=>w!=null && !w.IsDead),
                NearbyAllies=allies.Count(w=>w!=null && !w.IsDead)-1,
                NearbyLoot=0,DangerLevel=0.6f,
                AllyInDanger=wounded!=null,TargetWarrior=wounded,RescueTargetId=wounded?.Id,
                RecentMemories=new List<MemoryRecord>()};
#else
            return new DecisionContext { Actor=warrior,RescueTargetId=wounded?.Id };
#endif
        }
    }
#if !REAL_AOS
    public sealed partial class BehaviourResolver
    {
        public ActionType Decide(Warrior warrior,DecisionContext context)
        {
            if(warrior.ThrowDecision) throw new InvalidOperationException("simulated brain failure");
            return warrior.PreferredAction;
        }
    }
#endif
}

static class Program
{
    static int checks;
    static void Check(bool ok,string message)
    {
        if(!ok) throw new Exception("FAIL: "+message);
        checks++;
    }

    static void Main()
    {
#if REAL_AOS
        RealBoardShimTests.Run();
#else
        var one=new Warrior("Марга",Team.Player,15f,5f);
        var foe=new Warrior("Чужой 1",Team.Enemy,15f,1f);
        var squad=new List<Warrior>{one};
        var foes=new List<Warrior>{foe};
        var history=new BattleRecord();
        var session=new AutoBattleResolver.Session(one,squad,foes,
            SquadStrategy.Aggressive,history);
        Check(!session.IsComplete && session.Result==null,
            "encounter is not silently resolved during construction");
        Check(session.CompletedRounds==0 && history.Events.Count==0,
            "no battle events are fabricated before first step");
        Check(session.StepRound(),"first genuine resolver round executed");
        Check(session.CompletedRounds==1 && !session.IsComplete,
            "after one round later rounds are still pending");
        Check(one.HP==14f && foe.HP==10f,
            "real damage applied only for the first round");
        Check(history.Events.Count==2 && history.Events.All(e=>e.Round==1),
            "only first round's executed actors are recorded");
        Check(SquadOrders.Current==SquadStrategy.Defensive,
            "temporary AOS orders restored after each round");

        Check(session.StepRound(),"second round actually progressed");
        Check(session.CompletedRounds==2 && history.Events.Count==4,
            "second-round actors were not retrospectively simulated");
        Check(!session.IsComplete,"encounter still live before decisive blow");
        Check(session.StepRound(),"third round completes encounter");
        Check(session.IsComplete && session.CompletedRounds==3,
            "real battle ends when last enemy falls");
        Check(session.Result.TotalTurns==3 && history.TotalTurns==3 &&
              history.Winner=="Squad","genuine final winner and turn count");
        Check(foe.HP==0f && session.Result.EnemiesDefeated==1,
            "final enemy actually fell in combat");
        Check(!session.StepRound() && history.Events.Count==5,
            "finished encounter cannot repeat actions or duplicate record");

        var one2=new Warrior("Марга",Team.Player,15f,5f);
        var foe2=new Warrior("Чужой 1",Team.Enemy,15f,1f);
        var record2=new BattleRecord();
        var instant=AutoBattleResolver.Resolve(one2,new List<Warrior>{one2},
            new List<Warrior>{foe2},SquadStrategy.Aggressive,record2);
        Check(instant.TotalTurns==session.Result.TotalTurns &&
              instant.EnemiesDefeated==session.Result.EnemiesDefeated &&
              record2.Events.Count==history.Events.Count &&
              record2.Winner==history.Winner,
            "legacy Resolve and manual round-stepping share exact results");
        Check(record2.Events.Select(e=>e.Action)
                  .SequenceEqual(history.Events.Select(e=>e.Action)),
            "legacy and staged executor have identical decisions");

        var a=new Warrior("Отряд А",Team.Player,20f,2f);
        var b=new Warrior("Чужой А",Team.Enemy,20f,2f);
        var c=new Warrior("Отряд Б",Team.Player,20f,3f);
        var d=new Warrior("Чужой Б",Team.Enemy,20f,3f);
        var sa=new AutoBattleResolver.Session(a,new List<Warrior>{a},
            new List<Warrior>{b},SquadStrategy.Aggressive);
        var sb=new AutoBattleResolver.Session(c,new List<Warrior>{c},
            new List<Warrior>{d},SquadStrategy.Balanced);
        sa.StepRound(); sb.StepRound(); sa.StepRound();
        Check(sa.CompletedRounds==2 && sb.CompletedRounds==1,
            "two concurrent battles progress independently");
        Check(SquadOrders.Current==SquadStrategy.Defensive,
            "interleaved AOS sessions cannot leak temporary order policy");
        Check(sa.Record.Events.Count==4 && sb.Record.Events.Count==2,
            "parallel battle records do not mix");

        var fleeing=new Warrior("Беглец",Team.Player,20f,3f)
            {PreferredAction=ActionType.Flee};
        var blocker=new Warrior("Охранник",Team.Enemy,20f,4f);
        var withdrew=new AutoBattleResolver.Session(fleeing,
            new List<Warrior>{fleeing},new List<Warrior>{blocker},
            SquadStrategy.Defensive);
        Check(withdrew.StepRound() && withdrew.IsComplete,
            "real fleeing removes last combatant without 20 phantom turns");
        Check(withdrew.Record.Events.Count==1 &&
              withdrew.Record.Events[0].Resolved &&
              withdrew.Record.Winner=="Enemy",
            "confirmed retreat is not narrated as a win");

        var runaway=new Warrior("Неисправный",Team.Player,10f,1f)
            {ThrowDecision=true};
        var testEnemy=new Warrior("Чужой",Team.Enemy,10f,1f);
        var broken=new AutoBattleResolver.Session(runaway,
            new List<Warrior>{runaway},new List<Warrior>{testEnemy},
            SquadStrategy.Aggressive);
        bool caught=false;
        try {broken.StepRound();}catch(InvalidOperationException){caught=true;}
        Check(caught && SquadOrders.Current==SquadStrategy.Defensive,
            "AOS order restored even when decision engine throws");
        Check(broken.CompletedRounds==0,
            "incomplete failed round is not marked as committed");

        Check(broken.IsFaulted,"failed real AOS step is marked unsafe to repeat");
        caught=false;
        try {broken.StepRound();}catch(InvalidOperationException){caught=true;}
        Check(caught,"partially failed round cannot be run a second time");

        var snapshot=new ExpeditionBattleCheckpoint();
        snapshot.Actors.Add(new ExpeditionBattleActor
        {
            Name="Марга",Id="stable-player-1",OriginalParty=true,Team=0,
            HealthFraction=1f,SquadIndex=0,EnemyIndex=-1
        });
        snapshot.Actors.Add(new ExpeditionBattleActor
        {
            Name="Чужой 1",Id="stable-enemy-1",OriginalParty=false,Team=1,
            HealthFraction=1f,SquadIndex=-1,EnemyIndex=0
        });
        Check(ExpeditionBattleCheckpoint.IsValid(snapshot,1,1,20),
            "fresh combat has a valid and empty pre-first-round snapshot");
        snapshot.CompletedRounds=1;
        snapshot.Actors[0].HealthFraction=0.75f;
        snapshot.Record.Events.Add(new BattleEvent
        {
            ActorId="stable-player-1",ActorName="Марга",Round=1,
            Action=ActionType.Attack,Resolved=true,DamageDealt=3f
        });
        var copy=ExpeditionBattleCheckpoint.Copy(snapshot);
        Check(ExpeditionBattleCheckpoint.IsValid(copy,1,1,20),
            "snapshot with real AOS first round validates");
        snapshot.Actors[0].HealthFraction=1f;
        snapshot.Record.Events[0].DamageDealt=99f;
        Check(copy.Actors[0].HealthFraction==0.75f &&
              copy.Record.Events[0].DamageDealt==3f,
            "saving a round makes deep copy of actor HP and actions");
        copy.Actors[1].Id="stable-player-1";
        Check(!ExpeditionBattleCheckpoint.IsValid(copy,1,1,20),
            "a corrupted save cannot put two actors at the same ID");
        copy.Actors[1].Id="stable-enemy-1";
        copy.Actors[1].SquadIndex=1;
        Check(!ExpeditionBattleCheckpoint.IsValid(copy,1,1,20),
            "one actor cannot act on both teams in a saved round");
        copy.Actors[1].SquadIndex=-1;
        copy.Actors[1].EnemyIndex=2;
        Check(!ExpeditionBattleCheckpoint.IsValid(copy,1,1,20),
            "hole in saved squad order cannot invent actors");
        copy.Actors[1].EnemyIndex=0;
        copy.Actors[1].Dead=true;
        Check(!ExpeditionBattleCheckpoint.IsValid(copy,1,1,20),
            "dead actors cannot retain living HP after restore");
        copy.Actors[1].HealthFraction=0f;
        Check(ExpeditionBattleCheckpoint.IsValid(copy,1,1,20),
            "legitimately dead original foe can be restored");
        copy.Record.Events.Add(new BattleEvent{ Round=2 });
        Check(!ExpeditionBattleCheckpoint.IsValid(copy,1,1,20),
            "future events cannot appear before their AOS round");
        copy.Record.Events.RemoveAt(1);
        Check(!ExpeditionBattleCheckpoint.IsValid(copy,1,2,20),
            "checkpoint cannot silently omit an original enemy");
        Check(!ExpeditionBattleCheckpoint.IsValid(null,1,1,20),
            "missing battle checkpoint is invalid, never an excuse to reroll");

        var members=new List<SquadRoster.Member>
        {
            new SquadRoster.Member{ Name="Марга",Sin=Sinbinder.Core.SinType.Greed,
                IsCommander=true,Loyalty=50f,HealthFraction=1f },
            new SquadRoster.Member{ Name="Вейн",Sin=Sinbinder.Core.SinType.Wrath,
                IsCommander=false,Loyalty=50f,HealthFraction=0.75f }
        };
        var priorLife=new Sinbinder.Core.MemorySeed
        {
            Story="Remembered encounter before the expedition"
        };
        members[0].Seed=priorLife;
        var storyHolder=new UnityEngine.GameObject("Offscreen story");
        storyHolder.SetActive(false);
        var storyWarrior=Expedition.Summon(storyHolder,members[0],
            new Sinbinder.Core.RelationshipSystem(null));
        Check(storyWarrior.Soul.HasMemory &&
              !object.ReferenceEquals(storyWarrior.Soul.Memory,priorLife) &&
              storyWarrior.Soul.Memory.Story==priorLife.Story,
            "expedition projection receives a copy of the roster's real narrative seed");
        var full=Expedition.Fight(members,3);
        ExpeditionBattleCheckpoint firstRound;
        using(var underway=new Expedition.CombatEncounter(members,3))
        {
            Check(underway.CompletedRounds==0 && underway.Record.Events.Count==0,
                "gameplay expedition does not precompute any AOS rounds");
            Check(underway.StepRound(),"one real AOS round executed on expedition actors");
            firstRound=underway.Snapshot();
            Check(firstRound.CompletedRounds==1 &&
                  firstRound.Record.Events.Count==underway.Record.Events.Count &&
                  !underway.IsComplete,"first expedition round saved without ending encounter");
        }
        using(var restored=new Expedition.CombatEncounter(members,3,firstRound))
        {
            Check(restored.CompletedRounds==1 &&
                  restored.Record.Events.Count==firstRound.Record.Events.Count,
                "loading reconstructs current actors without replaying the first AOS round");
            var before=restored.Record.Events.Count;
            Check(restored.StepRound(),"loaded game executes its next actual AOS round");
            Check(restored.Record.Events.Count>before &&
                  restored.Record.Events.Skip(before).All(e=>e.Round==2),
                "only new AOS events appear in the second recorded round");
            while(restored.StepRound()) {}
            var staged=restored.Outcome();
            Check(staged.Record.TotalTurns==full.Record.TotalTurns &&
                  staged.Record.Winner==full.Record.Winner,
                "one-shot and serialized resumed battle reach same actual AOS outcome");
            Check(staged.FoesFallen==full.FoesFallen && staged.Taken==full.Taken &&
                  staged.Survivors.SequenceEqual(full.Survivors),
                "resumed battle conserves original enemies, spoils and survivor identities");
            Check(staged.Health.Count==full.Health.Count &&
                  staged.Health.Select(x=>x.Fraction).SequenceEqual(
                     full.Health.Select(x=>x.Fraction)),
                "saved intermediate wounds reach the exact same final health");
            Check(staged.Record.Events.Count==full.Record.Events.Count &&
                  staged.Record.Events.Select(e=>e.Round).SequenceEqual(
                      full.Record.Events.Select(e=>e.Round)),
                "no duplicated or missing real AOS events after round-boundary load");
        }

#if BOARD_SHIM
        BoardShimTests.Run();
#endif
        Console.WriteLine("PASS: "+checks+" real AOS session, one-round progression, and legacy equivalence checks");
#endif
    }
}
