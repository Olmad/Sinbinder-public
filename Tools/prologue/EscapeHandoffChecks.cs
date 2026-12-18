// Calls the real EscapeZone time gate and the production roster/spawner transfer.
// The finish callback is driven explicitly to model Unity's sceneLoaded order.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Sinbinder.Core;
using Sinbinder.Gameplay;
using Sinbinder.Inventory;
using UnityEngine.SceneManagement;

static class Program
{
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    const string Crypt = "Crypt_Entrance";
    const string Camp = "Prologue_Camp";
    const string Forest = "Prologue_ForestTransition";
    static int checks,bad;
    static void C(bool ok,string label){checks++;if(!ok){bad++;Console.WriteLine("FAIL "+label);}}
    static void Call(object o,string method)=>o.GetType().GetMethod(method,Instance).Invoke(o,null);
    static bool Recorded()=> typeof(SquadRoster).GetProperty("PrologueEscapeRecorded",Static)?.GetValue(null) is true;
    static Warrior W(string id,string label,bool inside)=>new Warrior
         {Id=id,DisplayName=label,transform={position=new UnityEngine.Vector3(inside?0:25,0,0)}};
    static SquadRoster.Member Member(Warrior w,bool away=false)=>new SquadRoster.Member
         {Name=w.DisplayName,WarriorId=w.Id,IsAway=away};
    static PrologueCampSpawner Gate(Warrior[] local,bool away=false,string next=Crypt,float heroHP=7.5f,Action<EscapeZone> beforeCountdown=null)
    {
        SquadRoster.Clear();
        var roster=local.Select(w=>Member(w)).ToList();
        if(away) roster.Add(Member(W("sent","Council",false),true));
        SquadRoster.Set(roster);
        SaveSystem.Arriving=false;
        SaveSystem.StagedScene="Prologue_Raid";
        SaveSystem.HeroHealthOnArrival=0f;
        CryptMapReset();
        PlayerInventory.Instance.Gold=70;
        var loadedCamp=new Scene(Camp,701);
        SceneManager.Active=loadedCamp;SceneManager.Pending=null;
        var hero=new SinbinderPlayer {Id="hero",DisplayName="Hero",HP=heroHP};
        SinbinderPlayer.Instance=hero;
        hero.gameObject.scene=loadedCamp;
        var spawner=new PrologueCampSpawner();
        spawner.gameObject.scene=loadedCamp;
        foreach(var w in local)
        {
            w.gameObject.scene=loadedCamp;
            spawner.Children.Add(w);
        }
        var director=new PrologueDirector();
        director.gameObject.scene=loadedCamp;
        var gate=new EscapeZone();
        gate.gameObject.scene=loadedCamp;
        UnityEngine.Object.Live=new() {hero,spawner,director,gate};
        foreach(var w in local)UnityEngine.Object.Live.Add(w);
        Call(gate,"Awake");
        beforeCountdown?.Invoke(gate);
        UnityEngine.Time.time=1;Call(gate,"Update");
        C(SceneManager.Pending==null,"gate waits before the countdown finishes");
        UnityEngine.Time.time=10.1f;Call(gate,"Update");
        C(gate.Departing && SceneManager.Pending==next,"hero can commit the actual exit countdown");
        return spawner;
    }
    static void CryptMapReset()=>Sinbinder.Crypt.CryptMap.Opened=false;
    static PrologueCampSpawner Receive(PrologueCampSpawner from,bool loading=false,string destination=Crypt,bool destructionAfterArrival=false)
    {
        SaveSystem.Arriving=loading;
        if(from!=null&&!destructionAfterArrival)Call(from,"OnDestroy");
        SceneManager.Active=new Scene(destination);
        SaveSystem.TestArrive(SceneManager.Active);
        if(from!=null&&destructionAfterArrival)Call(from,"OnDestroy");
        var next=new PrologueCampSpawner();next.gameObject.scene=SceneManager.Active;
        next.SpawnCamp();
        return next;
    }
    static void ResetData()
    {
        SquadRoster.Clear(); PlayerInventory.Instance.Gold=70;
        UnityEngine.Object.Live.Clear();
        SinbinderPlayer.Instance=null;
        SceneManager.Pending=null;
        CryptMapReset();
    }
#if FOREST_TRANSIT
    static void PursuitReceiptCases()
    {
        UnityEngine.Application.isEditor = true;
        var scene = new Scene(Forest, 991);
        var packet = Array.AsReadOnly(new [] {
            new ForestHunterDeparture("hunter-body", "hunter-soul", "hunter-person", default, 11, 40)
        });
        var old = new [] { W("ally", "Survivor", true) };
        SceneManager.Available.Add(Forest);
        SceneManager.Available.Add(Crypt);
        RaidEvent.CaptureCalls = 0;
        RaidEvent.Hunters = packet;

        var camp = Gate(old, next: Forest);
        C(RaidEvent.CaptureCalls == 1, "accepted real escape captures once before unloading");
        C(!SquadRoster.TryReadForestHunters(scene.name,scene.handle,out _),
            "pending request is not a settled forest");
        SceneManager.Active = scene;
        SaveSystem.TestArrive(scene, LoadSceneMode.Additive);
        C(!SquadRoster.TryReadForestHunters(scene.name,scene.handle,out _), "additive load can't consume receipt");
        SaveSystem.TestArrive(scene);
        C(SquadRoster.TryReadForestHunters(scene.name,scene.handle,out var hunters) &&
            ReferenceEquals(hunters,packet), "ownership follows settled forest handle");
        C(!SquadRoster.TryReadForestHunters(scene.name,scene.handle+1,out _), "wrong handle can't read hunters");
        SaveSystem.TestArrive(scene);
        C(RaidEvent.CaptureCalls == 1, "repeat scene callback never resamples departed hunters");
        C(!SquadRoster.TryFinishForestTransit(scene.name,scene.handle,_=>false) &&
            SquadRoster.TryReadForestHunters(scene.name,scene.handle,out _), "rejected crypt exit retains receipt");
        C(SquadRoster.TryFinishForestTransit(scene.name,scene.handle,_=>true) &&
            !SquadRoster.TryReadForestHunters(scene.name,scene.handle,out _), "accepted crypt request fences forest access");
        Receive(camp,destination:Crypt);
        C(!SquadRoster.TryReadForestHunters(scene.name,scene.handle,out _), "completed journey drops receipt");

        RaidEvent.Hunters = Array.Empty<ForestHunterDeparture>();
        camp = Gate(old, next: Forest);
        SceneManager.Active = scene; SaveSystem.TestArrive(scene);
        C(SquadRoster.TryReadForestHunters(scene.name,scene.handle,out var empty) && empty.Count==0,
            "confirmed empty is not no source");
        SceneManager.Available.Remove(Forest);
        RaidEvent.CaptureCalls = 0;
        Gate(old);
        C(RaidEvent.CaptureCalls == 0, "missing forest bypass never samples raid");
        RaidEvent.Hunters = null;
        SquadRoster.Clear();
    }
#endif
    static void ForestCases()
    {
        var beforeCases=checks;
        var beforeFailures=bad;
        var old=new[]{W("old","Twin",false),W("carry","Twin",true)};
        old[1].HP=6f;
        var forest=new Scene(Forest,7);
        var crypt=new Scene(Crypt,8);
        SceneManager.Available.Add(Forest);

        // The baseline has no runtime switch: redirect only the requested
        // Unity scene in that fixture to model inserting the intermediate leg.
#if !FOREST_TRANSIT
        SceneManager.RedirectCryptToForest=true;
        var camp=Gate(old,away:true,next:Forest);
        SaveSystem.TestCheckpoint("Prologue_Raid");
#else
        SaveSystem.TestCheckpoint("Prologue_Raid");
        var camp=Gate(old,away:true,next:Forest);
#endif
        var oldCheckpoint=SaveSystem.Checkpoint;
        Call(camp,"OnDestroy");
        SinbinderPlayer.Instance.HP=30f; // simulated post-request body callback must not edit captured wound
        SceneManager.Active=forest;
        SaveSystem.TestArrive(forest);
        C(SaveSystem.HeroHealthOnArrival==0f,"technical capsule never consumes an in-flight wound");
        C(ReferenceEquals(SaveSystem.Checkpoint,oldCheckpoint),"authenticated forest must not become restart checkpoint");
        C(!Recorded() && SquadRoster.Members.Count==3,"forest does not commit or delete the outgoing roster");
        C(SaveSystem.Snapshot()==null && !SaveSystem.TestWrite(oldCheckpoint),"forest cannot write either a new or prebuilt snapshot");
        SaveSystem.TestCheckpoint(Forest);
        C(ReferenceEquals(SaveSystem.Checkpoint,oldCheckpoint),"manual forest checkpoint is blocked as well");
#if FOREST_TRANSIT
        var gate=new PrologueForestExit();
        gate.gameObject.scene=forest;
        var wrong=new PrologueForestExit();
        wrong.gameObject.scene=new Scene(Forest,99);
        SceneManager.Pending=null;
        wrong.ExitToCrypt();
        C(SceneManager.Pending==null,"wrong forest scene instance cannot confirm exit");
        SaveSystem.TestArrive(new Scene("Additive",3),LoadSceneMode.Additive);
        C(ReferenceEquals(SaveSystem.Checkpoint,oldCheckpoint),"unrelated additive load cannot terminate held transfer");
        SceneManager.Available.Remove(Crypt);
        var requestsBeforeMissingCrypt=SceneManager.AsyncRequests;
        gate.ExitToCrypt();
        C(SceneManager.AsyncRequests==requestsBeforeMissingCrypt &&
          ReferenceEquals(SaveSystem.Checkpoint,oldCheckpoint),"missing crypt on exit never asks Unity to load or replaces checkpoint");
        SceneManager.Available.Add(Crypt);
        SceneManager.RejectAsync=true;
        gate.ExitToCrypt();
        C(SceneManager.Pending==null && SaveSystem.Snapshot()==null,"rejected crypt request keeps transfer and last legitimate checkpoint");
        SceneManager.RejectAsync=false;
        gate.ExitToCrypt();
        C(SceneManager.Pending==Crypt,"confirmed forest exit asks for existing crypt");
        int requests=SceneManager.AsyncRequests;
        gate.ExitToCrypt();
        C(SceneManager.AsyncRequests==requests,"duplicate exit before arrival is ignored");
#endif
        SceneManager.Active=crypt;
        SaveSystem.TestArrive(crypt);
        C(SaveSystem.HeroHealthOnArrival==.25f && SaveSystem.Checkpoint.HeroHealth==.25f,
          "forest wound reaches crypt checkpoint before body spawns");
        var final=new PrologueCampSpawner(); final.gameObject.scene=crypt; final.SpawnCamp();
        C(Recorded() && SquadRoster.Members.Select(x=>x.WarriorId).SequenceEqual(new[]{"sent","carry"}) &&
          SquadRoster.Members[0].IsAway && final.Spawned.SequenceEqual(new[]{"carry"}),
          "crypt commits identical staged selected body and IsAway, never the namesake left in camp");
        C(final.Bodies["carry"].HP==6f && !final.Bodies.ContainsKey("sent"),
          "crypt after forest keeps real companion wound and does not spawn away companion");
        C(SaveSystem.Checkpoint.Scene==Crypt && SaveSystem.Checkpoint.PrologueEscapeRecorded &&
          SaveSystem.Checkpoint.Squad.Select(x=>x.WarriorId).SequenceEqual(new[]{"sent","carry"}) &&
          SaveSystem.Checkpoint.Squad[0].IsAway && SaveSystem.TestWrite(SaveSystem.Snapshot()),
          "crypt checkpoints selected IDs/IsAway and can write only after restore");

#if FOREST_TRANSIT
        foreach(bool away in new[]{false,true})
        {
            var lone=Gate(new[]{W("left","Left",false)},away:away,next:Forest);
            Call(lone,"OnDestroy");SceneManager.Active=forest;SaveSystem.TestArrive(forest);
            gate.ExitToCrypt();SceneManager.Active=crypt;SaveSystem.TestArrive(crypt);
            final=new PrologueCampSpawner();final.gameObject.scene=crypt;final.SpawnCamp();
            C(Recorded() && final.Spawned.Count==0 && SquadRoster.Members.Count==(away?1:0)
              && PlayerInventory.Instance.Gold==70,"solo forest does not spawn canonical or stage-away warriors or grant gold");
        }

        SceneManager.Available.Remove(Forest);
        var missing=Gate(old,away:true);
        var fallback=Receive(missing);
        C(fallback.Spawned.SequenceEqual(new[]{"carry"}),"forest missing falls back to normal crypt with chosen roster");
        C(fallback.Bodies["carry"].HP==6f,"short path keeps the same companion wound");
        C(SaveSystem.HeroHealthOnArrival==.25f && SaveSystem.Checkpoint.HeroHealth==.25f,
          "missing forest still preserves hero wound at short-route arrival");
        SceneManager.Available.Add(Forest);
        SceneManager.ThrowAsync=true;
        var cannotEnter=Gate(old);
        SceneManager.ThrowAsync=false;
        C(Receive(cannotEnter).Spawned.SequenceEqual(new[]{"carry"}),"scene loader exception before acceptance preserves ordinary crypt handoff");
        C(SaveSystem.HeroHealthOnArrival==.25f,"exception before forest acceptance preserves wound");
        SceneManager.RejectAsync=true;
        var rejected=Gate(old);
        SceneManager.RejectAsync=false;
        C(Receive(rejected).Spawned.SequenceEqual(new[]{"carry"}),"null scene request preserves the normal short handoff");

        C(SaveSystem.HeroHealthOnArrival==.25f,"null forest request preserves wound");
        var restored=Gate(old,away:true,next:Forest);
        Call(restored,"OnDestroy");SceneManager.Active=forest;SaveSystem.TestArrive(forest);
        SaveSystem.TestRestore(new SaveGame { Scene=Crypt, HeroHealth=.4f, Squad=new(){new(){WarriorId="saved",Name="Saved"}} });
        final=Receive(null,loading:true);
        C(!Recorded() && final.Spawned.SequenceEqual(new[]{"saved"}) && SaveSystem.Snapshot()!=null,
          "explicit restore aborts experimental token and old save remains authoritative");

        C(SaveSystem.HeroHealthOnArrival==.4f,"explicit save restore health wins over abandoned forest wound");
        var unrelated=Gate(old,next:Forest);
        Call(unrelated,"OnDestroy");
        SaveSystem.TestArrive(new Scene("Other",9));
        final=Receive(null);
        C(!Recorded() && final.Spawned.Contains("old") && !final.Spawned.SequenceEqual(new[]{"carry"}),
          "unexpected single scene invalidates handoff; later direct crypt doesn't spend stale token");

        C(SaveSystem.HeroHealthOnArrival==0f,"unexpected Single then direct crypt does not replay abandoned wound");
        ResetData();SceneManager.Active=forest;SceneManager.Pending=null;SaveSystem.TestArrive(forest);gate.ExitToCrypt();
        C(SceneManager.Pending==null && SaveSystem.Snapshot()==null,
          "direct editor forest no longer allows a save despite no real handoff");
        Commitment.On=true;
        var bound=Gate(old);
        C(Receive(bound).Spawned.SequenceEqual(new[]{"carry"}),"experimental leg cannot disable saving in a bound run");
        Commitment.On=false;
        UnityEngine.Application.isEditor=false;
        var cryptSnapshot=SaveSystem.TestSnapshot(Crypt);
        var roundtrip=JsonSerializer.Deserialize<SaveGame>(JsonSerializer.Serialize(cryptSnapshot,
            new JsonSerializerOptions{ IncludeFields=true }), new JsonSerializerOptions{ IncludeFields=true });
        SaveSystem.TestRestore(roundtrip);
        var continued=Receive(null,loading:true);
        C(continued.Bodies["carry"].HP==6f,"fresh crypt reload retains carried companion wound from snapshot");
        SaveSystem.TestRestore(new SaveGame{Scene=Crypt,Squad=new(){new(){WarriorId="legacy",Name="Legacy"}}});
        C(Receive(null,loading:true).Bodies["legacy"].HP==30f,"legacy missing fraction remains healthy");
        var retail=Gate(old,heroHP:30f);
        C(Receive(retail).Spawned.SequenceEqual(new[]{"carry"}),"release uses unchanged short path even with test launch flag");
        C(SaveSystem.HeroHealthOnArrival==1f,"healthy ordinary short path remains healthy");
#endif
        Console.WriteLine($"Forest transit subset: {checks-beforeCases-(bad-beforeFailures)}/{checks-beforeCases}; failures={bad-beforeFailures}");
    }

#if FOREST_TRANSIT
    static void ForestHeroHealth()
    {
        const BindingFlags lookup=BindingFlags.Static | BindingFlags.NonPublic;
        UnityEngine.Application.isEditor=true;
        Commitment.On=false;
        SaveSystem.TestCheckpoint("Prologue_Raid");
        var bind=typeof(SquadRoster).GetMethod("TryBindForestHero", lookup);
        var finish=typeof(SquadRoster).GetMethod("TryFinishForestTransit", lookup);
        bool Bind(SinbinderPlayer hero,string name,int handle)
            => bind?.Invoke(null,new object[]{name,handle,hero}) is true;
        bool Finish(SinbinderPlayer hero,Scene forest,Func<string,bool> request)
            => finish.Invoke(null,finish.GetParameters().Length == 4
                ? new object[]{forest.name,forest.handle,request,hero}
                : new object[]{forest.name,forest.handle,request}) is true;
        SceneManager.Available.Add(Forest);
        var forest=new Scene(Forest,47);
        var crypt=new Scene(Crypt,48);
        var from=Gate(new[]{W("friend","Friend",true)},next:Forest);
        Call(from,"OnDestroy"); SceneManager.Active=forest; SaveSystem.TestArrive(forest);
        var hero=new SinbinderPlayer{ HP=30f,MaxHP=30f }; hero.gameObject.scene=forest;
        SinbinderPlayer.Instance=hero;
        C(!Bind(hero,Forest,48) && hero.HP==30f,"wrong forest handle cannot hydrate a real body");
        C(Bind(hero,Forest,47) && hero.HP==7.5f,"bound body enters with admitted 25% camp HP");
        C(!Bind(hero,Forest,47) && hero.HP==7.5f,"repeat bind cannot heal or replace forest journey");
        SaveSystem.HeroHealthOnArrival=.9f; SaveSystem.ApplyHeroHealth();
        C(hero.HP==7.5f && SaveSystem.HeroHealthOnArrival==.9f,"foreign pending save cannot heal forest body");
        var stranger=new SinbinderPlayer { HP=30f }; stranger.gameObject.scene=forest;
        int requests=0;
        C(!Finish(null,forest,_=>{requests++;return false;}) && requests==0,"capsule exit cannot spend a bound hero transfer");
        C(!Finish(stranger,forest,_=>{requests++;return false;}) && requests==0,"different real body cannot spend transfer");
        hero.IsDead=true;
        C(!Finish(hero,forest,_=>{requests++;return false;}) && requests==0,"dead body can't leave the forest");
        hero.IsDead=false;
        hero.HP=6f;
        C(!Finish(hero,forest,_=>false) && SaveSystem.CanRestartPart && SaveSystem.Snapshot()==null,
          "denied request leaves same playable forest, untouched checkpoint, no writes");
        var staleSlot=new SaveGame{Scene="pRoLoGuE_fOrEsTtRaNsItIoN",HeroHealth=.99f};
        C(!SaveSystem.ReturnTo(staleSlot) && hero.HP==6f
          && SaveSystem.CanRestartPart && SaveSystem.HeroHealthOnArrival==.9f,
          "forged stale forest slot does not consume or replace in-memory real hero receipt");
        C(!SaveSystem.TestWrite(SaveSystem.Checkpoint) && !SaveSystem.TestWrite(staleSlot),
          "no foreign slot content can be written before admitted exit");
        SaveSystem.TestArrive(forest);
        C(!Bind(hero,Forest,47) && hero.HP==6f
          && SaveSystem.CanRestartPart && SaveSystem.HeroHealthOnArrival==.9f,
          "repeat forest settlement leaves same exact hero reference, wound and checkpoint");
        // Synthetic damage only: this is a callback-level test, not a claim
        // that the authored walking scene has combat or hazards.
        hero.HP=4.5f;
        C(Finish(hero,forest,c=>c==Crypt) && !SaveSystem.CanRestartPart,
            "accepted request freezes only the new HP before arrival and blocks restart overlap");
        hero.HP=1.5f;
        SaveSystem.TestArrive(new Scene(Crypt,49),LoadSceneMode.Additive);
        C(SaveSystem.HeroHealthOnArrival==.9f && SaveSystem.Snapshot()==null,
            "additive callback cannot spend accepted real-hero receipt");
        C(!SaveSystem.TestWrite(SaveSystem.Checkpoint) && !SaveSystem.ReturnTo(staleSlot),
          "accepted crypt request also bars every file write and competing forest slot");
        SceneManager.Active=crypt; SaveSystem.TestArrive(crypt);
        C(Math.Abs(SaveSystem.HeroHealthOnArrival-.15f)<.0001f &&
          Math.Abs(SaveSystem.Checkpoint.HeroHealth-.15f)<.0001f,
            "real crypt captures accepted exit HP, not camp HP, denied HP or outgoing late callback");
        SaveSystem.TestArrive(crypt);
        C(Math.Abs(SaveSystem.HeroHealthOnArrival-.15f)<.0001f
          && SaveSystem.Checkpoint.Scene==Crypt && !SaveSystem.TestWrite(staleSlot),
          "duplicate final callback does not settle health twice or allow forged slot write");
        C(SaveSystem.TestWrite(SaveSystem.Snapshot()),
          "ordinary crypt can write after valid scene acceptance");
        var arrived=new SinbinderPlayer { HP=30f, MaxHP=30f }; SinbinderPlayer.Instance=arrived;
        SaveSystem.ApplyHeroHealth();
        C(Math.Abs(arrived.HP-4.5f)<.0001f && SaveSystem.HeroHealthOnArrival==0f,
            "new real crypt body consumes accepted forest HP once");
    }
#endif

#if FOREST_TRANSIT
    static void ShortRouteAdditive()
    {
        UnityEngine.Application.isEditor=false; // no opt-in: ordinary authored short story
        var old=Gate(new[]{W("carry","Named",true)});
        var earlier=SaveSystem.Checkpoint;
        var otherCrypt=new Scene(Crypt,101);
        SaveSystem.TestArrive(otherCrypt,LoadSceneMode.Additive);
        C(!Recorded() && SaveSystem.HeroHealthOnArrival==0f && ReferenceEquals(earlier,SaveSystem.Checkpoint),
          "ordinary short route cannot be settled by an unrelated additive Crypt callback");
        var current=Receive(old);
        C(current.Spawned.SequenceEqual(new[]{"carry"}) && SaveSystem.HeroHealthOnArrival==.25f,
          "real Single still receives the selected group and frozen wound");
        UnityEngine.Application.isEditor=true;
    }
#endif

#if FOREST_TRANSIT
    static void PendingLoadCases()
    {
        var before = checks;
        var failures = bad;
        UnityEngine.Application.isEditor = true;
        SceneManager.Available.Add(Forest);
        SceneManager.Available.Add(Camp);
        var forest = new Scene(Forest, 70);
        var crypt = new Scene(Crypt, 80);
        var survivors = new[] { W("left", "Twin", false), W("chosen", "Twin", true) };
        var savedCamp = new SaveGame { Scene = Camp, Squad = new() { new() { WarriorId = "saved", Name = "Saved" } } };
        foreach (bool leavingForest in new[] { false, true })
        {
            ResetData();
            SceneManager.Active = new Scene(Camp);
            SaveSystem.StagedScene = null;
            SaveSystem.TestCheckpoint(Camp);
            var camp = Gate(survivors, next: Forest);
            if (leavingForest)
            {
                Call(camp, "OnDestroy");
                SceneManager.Active = forest;
                SceneManager.Pending = null;
                SaveSystem.TestArrive(forest);
                var exit = new PrologueForestExit();
                exit.gameObject.scene = forest;
                exit.ExitToCrypt();
            }

            var inFlight = leavingForest ? crypt : forest;
            string leg = leavingForest ? "forest-to-crypt" : "camp-to-forest";
            C(SceneManager.Pending == inFlight.name && !SaveSystem.Arriving, leg + " has an accepted asynchronous scene while ordinary Arriving is false");
            C(!SaveSystem.CanRestartPart, leg + " does not offer checkpoint restart mid-load");
            var checkpoint = SaveSystem.Checkpoint;
            int restoreCalls = SaveSystem.RestoreCalls, syncRequests = SceneManager.SyncRequests;
            SaveSystem.LastRestoredOnScene = null;
            SceneManager.FinishQueuedBeforeNextSync = () =>
            {
                SceneManager.Active = inFlight;
                SaveSystem.TestArrive(inFlight);
            };
            bool loaded = SaveSystem.ReturnTo(savedCamp, reload: true);
            C(!loaded && SaveSystem.RestoreCalls == restoreCalls && SceneManager.SyncRequests == syncRequests
                && SceneManager.Pending == inFlight.name && ReferenceEquals(SaveSystem.Checkpoint, checkpoint),
                leg + " blocks competing Continue/F6 before mutating roster, request, or checkpoint");
            C(SaveSystem.LastRestoredOnScene == null, leg + " cannot consume old slot on the wrong sceneLoaded");
            if (SaveSystem.LastRestoredOnScene != null)
                Console.WriteLine("OBSERVED wrong callback: slot " + savedCamp.Scene + " consumed by " + SaveSystem.LastRestoredOnScene);
            SceneManager.FinishQueuedBeforeNextSync = null;
            SquadRoster.RestorePrologueEscape(false);
            SaveSystem.TestArrive(new Scene(Camp));
        }

        // As soon as the first load is settled, returning to the real prior
        // checkpoint must still work normally and abort the test journey.
        ResetData();
        SceneManager.Active = new Scene(Camp);
        SaveSystem.StagedScene = null;
        SaveSystem.TestCheckpoint(Camp);
        var earlier = SaveSystem.Checkpoint;
        var departed = Gate(survivors, next: Forest);
        Call(departed, "OnDestroy");
        SceneManager.Active = forest;
        SceneManager.Pending = null;
        SaveSystem.TestArrive(forest);
        C(SaveSystem.CanRestartPart && ReferenceEquals(SaveSystem.Checkpoint, earlier),
            "settled forest still offers the unchanged earlier checkpoint");
        SaveSystem.LastRestoredOnScene = null;
        C(SaveSystem.RestartPart() && SceneManager.Pending == Camp && !SquadRoster.PrologueForestInTransit,
            "actual RestartPart can leave a settled forest and clears experimental transfer");
        SceneManager.Active = new Scene(Camp);
        SaveSystem.TestArrive(SceneManager.Active);
        C(SaveSystem.LastRestoredOnScene == Camp && !SaveSystem.Arriving,
            "the real old scene consumes the checkpoint exactly after restart");
        Console.WriteLine($"Forest async overlap subset: {checks-before-(bad-failures)}/{checks-before}; failures={bad-failures}");
    }
#endif

    static void ForestCompanionCases()
    {
        var start=checks;
        var failures=bad;
        var forest=new Scene(Forest,731);
        var crypt=new Scene(Crypt,732);
        var flags=new[] { "-big-demo-forest" };
        bool CanLoad(string s)=>s==Forest||s==Crypt;
        Warrior Pose(string id,string soul,string person,float hp=30)
        {
            var w=W(id, "Twin", true);
            w.HP=hp;
            w.Soul.Id=soul;
            w.Soul.PersonId=person;
            return w;
        }
        void Stage(params Warrior[] actual)
        {
            ResetData(); SaveSystem.Arriving=false; SceneManager.Active=new Scene(Camp);
            SaveSystem.StagedScene=RaidEvent.SceneName; SaveSystem.TestCheckpoint(RaidEvent.SceneName);
            SquadRoster.Set(new List<SquadRoster.Member> {
                new(){WarriorId="already-away",SoulId="malformed-use-must-ignore",Name="Away",IsAway=true}
            });
            SquadRoster.StagePrologueEscape(actual);
        }
        void ReceiveForest()
        {
            C(SquadRoster.TryBeginForestTransit(Camp,true,flags,CanLoad,_=>true),"accept legitimate forest request");
            SceneManager.Active=forest; SaveSystem.TestArrive(forest);
        }
        var wounded=Pose("chosen-1","retained-soul-1","life",7.5f);
        var namesake=Pose("chosen-2","retained-soul-2","life");
        var dead=Pose("dead","s-dead","p-dead",0); dead.IsDead=true;
        Stage(wounded,namesake,dead);
        var checkpoint=SaveSystem.Checkpoint;
        // Projection must use frozen departure values even if source objects
        // mutate in an outgoing frame before sceneLoaded.
        wounded.HP=30; wounded.Soul.Id="outgoing-change";
        C(!SquadRoster.TryReadForestCompanions(Forest,forest.handle,out _),"not readable before load");
        ReceiveForest();
        C(SquadRoster.TryReadForestCompanions(Forest,forest.handle,out var got)&&got.Count==2,
            "selected living companions only; away and dead not projected");
        C(got!=null&&got[0].BodyId=="chosen-1"&&got[0].SoulId=="retained-soul-1"&&got[0].HealthFraction==.25f,
            "exact pre-transition body/soul/health survived outgoing changes");
        C(got!=null&&got[0].Name==got[1].Name&&got[0].PersonId==got[1].PersonId&&got[0].SoulId!=got[1].SoulId,
            "two legitimate physical soul instances may share name and life ancestry");
        C(got is System.Collections.ObjectModel.ReadOnlyCollection<SquadRoster.ForestCompanion>,
            "no mutable Member, equipment list or roster references escape");
        C(!SquadRoster.TryReadForestCompanions(Forest,733,out _)&&
          !SquadRoster.TryReadForestCompanions(Camp,forest.handle,out _),"wrong handle or scene rejected");
        C(ReferenceEquals(checkpoint,SaveSystem.Checkpoint)&&SquadRoster.Members.Count==1
            &&SquadRoster.Members[0].IsAway,"read creates no save, marks no record, adds no member");
        C(!SquadRoster.TryFinishForestTransit(Forest,forest.handle,_=>false)
            &&SquadRoster.TryReadForestCompanions(Forest,forest.handle,out var retry)&&retry.Count==2,
            "rejected exit leaves actors available");
        C(SquadRoster.TryFinishForestTransit(Forest,forest.handle,_=>true)
            &&!SquadRoster.TryReadForestCompanions(Forest,forest.handle,out _),"accepted exit stops projection");
        SceneManager.Active=crypt; SaveSystem.TestArrive(crypt);
        C(Recorded()&&SquadRoster.Members.Count==3
            &&SquadRoster.Members[1].HealthFraction==.25f,"crypt canonical handoff stays untouched");

        Stage(dead); ReceiveForest();
        C(SquadRoster.TryReadForestCompanions(Forest,forest.handle,out got)&&got.Count==0,
            "authoritative solo differs from unavailable data");
        SquadRoster.Clear();
        C(!SquadRoster.TryReadForestCompanions(Forest,forest.handle,out _),"reset revokes old scene ownership");

        Stage(Pose("bad-person","this-soul","")); ReceiveForest();
        C(!SquadRoster.TryReadForestCompanions(Forest,forest.handle,out _),"missing person lineage fails closed");
        Stage(Pose("bad-soul","","has-person")); ReceiveForest();
        C(!SquadRoster.TryReadForestCompanions(Forest,forest.handle,out _),"missing soul identity fails closed");
        Stage(Pose("same-body","soul-one","p1"),Pose("same-body","soul-two","p2")); ReceiveForest();
        C(!SquadRoster.TryReadForestCompanions(Forest,forest.handle,out _),"duplicate bodies rejected");
        Stage(Pose("body-one","same-soul","p1"),Pose("body-two","same-soul","p2")); ReceiveForest();
        C(!SquadRoster.TryReadForestCompanions(Forest,forest.handle,out _),"duplicate soul custody rejected");
        Stage(Pose("duplicate-remote-custody","malformed-use-must-ignore","p1")); ReceiveForest();
        C(!SquadRoster.TryReadForestCompanions(Forest,forest.handle,out _),"an away soul cannot also appear in the forest");
        Stage(Pose("body","soul","p1",float.NaN)); ReceiveForest();
        C(!SquadRoster.TryReadForestCompanions(Forest,forest.handle,out _),"invalid or missing health cannot invent a ready actor");
        Console.WriteLine($"Forest companion projection {checks-start-bad+failures}/{checks-start}; failures={bad-failures}");
    }

    static void RearguardCases()
    {
        int before=checks, failedBefore=bad;
        UnityEngine.Application.isEditor=false;
        void CheckDeparture(bool dies,bool enters,Team namesakeTeam,bool foreign,
                            string expectedName,bool expectedFell,int expectedLeft)
        {
            var guard=W("authored-guard","Kargan",false);
            var twin=W("namesake","Kargan",false);
            var selected=W("selected","Selected",true);
            twin.Team=namesakeTeam;
            var source=Gate(new[]{guard,twin,selected},beforeCountdown:gate=>{
                if(foreign)twin.gameObject.scene=new Scene("Additive",23);
                SquadRoster.Set(new[]{new SquadRoster.Member{Name=guard.DisplayName,WarriorId=guard.Id,Unavailable="Guard"},
                  Member(twin),Member(selected)});
                var refuse=typeof(EscapeZone).GetMethod("Refused",Instance);
                refuse.Invoke(gate,new object[]{guard,new Sinbinder.AOS.Decision(),
                    new Sinbinder.AOS.DecisionContext{CommandIsFallBack=true}});
                C(EscapeZone.Rearguard=="Kargan", "actual refusal selects authored live body before departure");
                guard.IsDead=dies;
                if(enters)guard.transform.position=new UnityEngine.Vector3(0,0,0);
                UnityEngine.Debug.Messages.Clear();
            });
            var arrival=Receive(source);
            C(EscapeZone.Rearguard==expectedName && EscapeZone.RearguardFell==expectedFell,
              $"actual Depart classifies authored reference: dies={dies}, enters={enters}, twin={namesakeTeam}, foreign={foreign}");
            C(UnityEngine.Debug.Messages.Any(x=>x.Contains($"остались {expectedLeft}.")),
              "actual reported left count excludes only the counted guard, not a namesake or foreign actor");
            var expected=enters ? new[]{"authored-guard","selected"} : new[]{"selected"};
            C(arrival.Spawned.SequenceEqual(expected), "accepted Crypt preserves only exact selected bodies");
        }
        CheckDeparture(false,false,Team.Enemy,false,"Kargan",false,0);
        CheckDeparture(true,false,Team.Enemy,false,"Kargan",true,0);
        CheckDeparture(false,true,Team.Enemy,false,null,false,0);
        CheckDeparture(true,false,Team.Player,false,"Kargan",true,1);
        CheckDeparture(false,false,Team.Player,true,"Kargan",false,0);
        var guest=W("guest","Guest",true);
        var solo=Gate(new[]{guest},beforeCountdown:_=>guest.gameObject.scene=new Scene(Camp,81));
        C(Receive(solo).Spawned.Count==0 && Recorded(), "same-name different-handle friendly body in local circle never joins solo escape");
        UnityEngine.Application.isEditor=true;
        Console.WriteLine($"Exact rear guard handoff: {checks-before-(bad-failedBefore)}/{checks-before}");
    }

    static void ExactRefusalNomination()
    {
        int before=checks, failedBefore=bad;
        UnityEngine.Application.isEditor=false;
        foreach(bool guardFirst in new[]{false,true}) foreach(bool twinFirst in new[]{true,false})
        {
            var guard=W("body-real","Shared",false);
            var twin=W("body-twin","Shared",false);
            var sel=W("take","Take",true);
            var source=Gate(new[]{guard,twin,sel},beforeCountdown:gate=>{
                var g=Member(guard); g.Unavailable="Guard";
                var t=Member(twin); t.Unavailable="";
                SquadRoster.Set(guardFirst?new[]{g,t,Member(sel)}:new[]{t,g,Member(sel)});
                var decide=typeof(EscapeZone).GetMethod("Refused",Instance);
                var ctrl=typeof(EscapeZone).GetField("_rearguard",Instance);
                void Refuse(Warrior who)=>decide.Invoke(gate,new object[]{who,new Sinbinder.AOS.Decision(),
                    new Sinbinder.AOS.DecisionContext{CommandIsFallBack=true}});
                if(twinFirst){
                    Refuse(twin);
                    C(ctrl.GetValue(gate)==null&&EscapeZone.Rearguard==null,
                      "ordinary namesake cannot volunteer as the designated rearguard");
                }
                Refuse(guard);
                C(ReferenceEquals(ctrl.GetValue(gate),guard)&&EscapeZone.Rearguard=="Shared",
                    "only exact designated body is selected regardless of record order");
                Refuse(twin);
                C(ReferenceEquals(ctrl.GetValue(gate),guard),"second refusal never steals nomination");
            });
            C(Receive(source).Spawned.SequenceEqual(new[]{"take"}),"escaped body's identity unchanged after refusals");
        }
        foreach(bool away in new[]{false,true})
        {
            var claimant=W(away?"away-body":"unsaved-namesake","Designated",false);
            var sel=W("inside-root","Take",true);
            var source=Gate(new[]{claimant,sel},beforeCountdown:gate=>{
                var recorded=Member(claimant);recorded.WarriorId=away?claimant.Id:"different-body";recorded.Unavailable="Guard"; recorded.IsAway=away;
                SquadRoster.Set(new[]{recorded,Member(sel)});
                typeof(EscapeZone).GetMethod("Refused",Instance).Invoke(gate,new object[]{claimant,new Sinbinder.AOS.Decision(),new Sinbinder.AOS.DecisionContext{CommandIsFallBack=true}});
                C(EscapeZone.Rearguard==null,away?"sent-away exact body cannot pledge a second time":"absent exact roster ID cannot match a unique display name");
            });
            C(Receive(source).Spawned.Contains("inside-root"), "inside body survives an invalid nomination");
        }
        UnityEngine.Application.isEditor=true;
        Console.WriteLine($"Exact refusal identity: {checks-before-(bad-failedBefore)}/{checks-before}; failures={bad-failedBefore}");
    }

    static void Main()
    {
        ForestCompanionCases();
        var stale=new[] { W("behind-a","Alice",false), W("behind-b","Boris",false) };
        var old=Gate(stale);
        C(SquadRoster.Members.Count==2 && !Recorded(),"pending transfer cannot change the outgoing raid save");
        var crypt=Receive(old);
        C(SquadRoster.Members.Count==0 && crypt.Spawned.Count==0 && Recorded(),"solo escape cannot respawn stale fighters or canon");
        C(crypt.HeroSpawned && PlayerInventory.Instance.Gold==70,"solo hero appears without a new starter purse");
        SaveGame saved=SaveSystem.TestSnapshot(Crypt);
        var opt=new JsonSerializerOptions {IncludeFields=true};
        var roundTrip=JsonSerializer.Deserialize<SaveGame>(JsonSerializer.Serialize(saved,opt),opt);
        ResetData();
        SaveSystem.TestRestore(roundTrip);
        C(Recorded(),"serialized confirmed empty survives a new process");
        crypt=Receive(null,loading:true);
        C(crypt.Spawned.Count==0 && crypt.HeroSpawned && PlayerInventory.Instance.Gold==70,
            "Continue to the confirmed solo crypt leaves it empty");

        // Runtime replacement must also remove any stale present object even
        // when the save points to the already open story crypt.
        var ghost=W("ghost","Wrong",false); ghost.gameObject.scene=new Scene(Crypt);
        UnityEngine.Object.Live.Add(ghost);
        C(SaveSystem.TestRequiresCryptRebuild(roundTrip),"same-scene confirmed empty reload rejects a stray live body");
        var oldCrypt = new SaveGame { Scene = Crypt };
        C(!SaveSystem.TestRequiresCryptRebuild(oldCrypt),
            "a legacy story crypt without escape evidence keeps the previous fallback");
        var sandbox = new SaveGame { Scene = Crypt, OpensCryptSandbox = true };
        C(SaveSystem.TestRequiresCryptRebuild(sandbox),
            "the existing sandbox path still detects an extra on-scene body");
        var falseScene = JsonSerializer.Deserialize<SaveGame>(
            "{\"Scene\":\"Prologue_Camp\",\"PrologueEscapeRecorded\":true}", opt);
        C(!SaveSystem.TestRequiresCryptRebuild(falseScene),
            "an escape marker in a non-crypt save is not a story-crypt roster rebuild");
        sandbox.Squad.Add(new SaveGame.SavedMember { WarriorId = ghost.Id, IsAway = true });
        C(SaveSystem.TestRequiresCryptRebuild(sandbox),
            "an away roster record cannot account for its stray active body at the destination");
        UnityEngine.Object.Live.Clear();
        C(!SaveSystem.TestRequiresCryptRebuild(roundTrip),"already empty crypt does not require reconstruction");

        var lone=Gate(stale,away:true);
        crypt=Receive(lone,destructionAfterArrival:true);
        C(SquadRoster.Members.Count==1 && SquadRoster.Members[0].WarriorId=="sent" &&
          SquadRoster.Members[0].IsAway && crypt.Spawned.Count==0,
          "late spawner destruction cannot overwrite handoff; council IsAway survives without being spawned");

        var twins=new[]{W("inside","Twin",true),W("outside","Twin",false),W("outside2","Rearguard",false)};
        var casePartial=Gate(twins);
        crypt=Receive(casePartial);
        C(crypt.Spawned.SequenceEqual(new[]{"inside"}),
          "partial escape transfers the selected body, never a namesake outside the gate");
        C(twins[0].Reputation.Deeds.Count==1 && twins[1].Reputation.Deeds.Count==0,
          "real escape deed belongs only to the selected body");

        var all=Gate(new[]{W("a","Alice",true), W("b","Boris",true)});
        crypt=Receive(all);
        C(crypt.Spawned.SequenceEqual(new[]{"a","b"}),"all present survivors retain normal ordered handoff");

        var rerouted=Gate(stale);
        SaveSystem.TestRestore(new SaveGame { Scene=Camp,
            Squad=new List<SaveGame.SavedMember>{new(){Name="Restored",WarriorId="earlier"}} });
        var rolledBack=Receive(rerouted,loading:true,destination:Camp);
        C(!Recorded() && rolledBack.Spawned.SequenceEqual(new[]{"earlier"}),
          "loading earlier than the escape cancels a queued handoff, even after the gate committed");

        ResetData();
        SaveSystem.TestRestore(JsonSerializer.Deserialize<SaveGame>("{\"Scene\":\"Crypt_Entrance\",\"Squad\":[]}",opt));
        crypt=Receive(null,true);
        C(!Recorded() && crypt.Spawned.Count==1,"old empty slot without the flag preserves the old direct-crypt fallback");
        ResetData();
        crypt=Receive(null);
        C(!Recorded() && crypt.Spawned.Count==1 && crypt.HeroSpawned,
          "direct developer launch still gets its fixture party");

        // Ordinary non-escape teardown still keeps a roster when a scene
        // never spawned its bodies.
        SquadRoster.Set(new[]{Member(W("old","Kept",false))});
        Call(new PrologueCampSpawner(),"OnDestroy");
        C(SquadRoster.Members.Single().WarriorId=="old","non-escape empty Remember keeps the legacy teardown safety");

#if FOREST_TRANSIT
        PursuitReceiptCases();
#endif
        ExactRefusalNomination();
        RearguardCases();
        ForestCases();
        ForestHeroHealth();
        ShortRouteAdditive();
#if FOREST_TRANSIT
        PendingLoadCases();
#endif
        Console.WriteLine($"Prologue escape C# checks: {checks-bad}/{checks}; failures={bad}");
        Environment.ExitCode=bad==0?0:1;
    }
}
