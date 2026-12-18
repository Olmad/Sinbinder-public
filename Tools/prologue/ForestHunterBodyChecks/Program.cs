using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Sinbinder.Core;
using Sinbinder.Gameplay;
using Sinbinder.Inventory;
using UnityEngine;
using UnityEngine.SceneManagement;
using Plan = Sinbinder.Gameplay.ForestPursuitPlacement;
using Snapshot = Sinbinder.Gameplay.ForestHunterBody;

static class Checks
{
    static int _checks,_failed;
    static void C(bool ok,string name)
    {
        _checks++;
        if(!ok){_failed++; Console.WriteLine("FAIL "+name);}
    }

    static (Warrior,Damageable) Enemy(string suffix,string person=null)
    {
        var memory=new MemorySeed { Story="Named original was here." };
        memory.ActionModifiers.Add(new ActionModifier { ScoreBonus=1.5f });
        memory.NarrativePerks.Add(new Sinbinder.AOS.NarrativePerk { PerkName="Tracked in rain" });
        var soul=new SoulData("Same historical name", MoralType.Neutral, 2,
            new float[]{10f,15f,0f,-75f,0f,0f,0f},memory, Gender.Male, "soul-"+suffix, person??"person-"+suffix);
        soul.SetTrade(Trade.Tracker);
        soul.SetKin("order-kin");
        soul.Remember("prior wartime title");
        var source=new Warrior { Id="body-"+suffix, Soul=soul, IsCommander=true, FixtureTitle="Current title" };
        source.Reputation.LegendaryUnlocked=true;
        source.Gear.Add(new EquippedItem { Slot=GearSlot.Offhand,
            Item=new InventoryItem("Damaged sword", "Carry same item, not name", ItemType.Equipment,
                attack:3f,slot:GearSlot.Weapon) });
        return (source,new Damageable{Warrior=source});
    }

    static ForestHunterDeparture Receipt(Warrior w,Damageable body)
    {
        var s=Snapshot.CaptureLivingEnemy(w,body);
        return new ForestHunterDeparture(w.Id,w.Soul.Id,w.Soul.PersonId,w.Soul.Trade,body.HP,body.MaxHP,s);
    }

    static bool Free(string body,string soul,string person)=>true;

    static void IdentityAndGear()
    {
        var (source,body)=Enemy("original");
        var sourceSoul=source.Soul;
        var sourceItem=source.Gear.Single().Item;
        var itemId=sourceItem.Id;
        var original=Receipt(source,body);
        C(Snapshot.TryPrepare(new[]{original},Free,out var members) && members.Count==1,"prepare only one authenticated entry");
        if(members==null) return;
        var ready=members.Single();
        C(ready.BodyId==source.Id && ready.Soul.Id==sourceSoul.Id && ready.Soul.PersonId==sourceSoul.PersonId &&
           !ReferenceEquals(ready.Soul,sourceSoul),"exact triple, no new instance ID and no live soul alias");
        C(ready.Soul.Name==sourceSoul.Name && ready.Soul.Trade==Trade.Tracker && ready.Soul.Kin=="order-kin" &&
           ready.Soul.EarnedTitle=="prior wartime title" &&
           ready.Title=="Current title" && ready.Commander && ready.Legendary,
           "name, profession, kinship, old and current title, commander and legendary preserved");
        C(ready.Soul.CopySpectra().SequenceEqual(sourceSoul.CopySpectra()) && ready.Soul.Level==2 &&
           ready.Soul.Moral==MoralType.Neutral,"all spectra restored with bound identity, no rebinding drift");
        C(ready.Health==10f && ready.MaxHealth==40f && Snapshot.Prepared.Shell==ShellType.Living &&
           Snapshot.Prepared.Side==Team.Enemy,"same wound and maximum, living hostile body");
        C(ready.Gear.Count==1 && ready.Gear[0].Slot==GearSlot.Offhand &&
           ready.Gear[0].Item.Id==itemId && !ReferenceEquals(ready.Gear[0].Item,sourceItem) &&
           ready.Gear[0].Item.AttackBonus==3f, "exact item and actual equipped slot, detached from source");

        body.HP=1;
        source.Gear.Clear();
        sourceSoul.Memory.Story="Changed in camp";
        sourceSoul.Memory.ActionModifiers[0].ScoreBonus=99f;
        ready.Soul.Set(SinType.Greed,100f);
        ready.Soul.Memory.NarrativePerks[0].IsFound=true;
        C(Snapshot.TryPrepare(new[]{original},Free,out var again) && again[0].Health==10f &&
           again[0].Gear.Single().Item.Id==itemId && again[0].Soul.Get(SinType.Greed)==10f,
           "scene/source and earlier prepared copy cannot mutate the frozen capture");
        C(again[0].Soul.Memory.Story=="Named original was here." &&
           !again[0].Soul.Memory.NarrativePerks[0].IsFound &&
           again[0].Soul.Memory.ActionModifiers[0].ScoreBonus==1.5f,
           "narrative per-row memory and modifiers are deep-copied");
    }

    static void Untrusted()
    {
        var (a,ba)=Enemy("a");
        var (b,bb)=Enemy("b");
        var (t,bt)=Enemy("samePerson",a.Soul.PersonId);
        var x=Receipt(a,ba); var y=Receipt(b,bb); var twin=Receipt(t,bt);
        int checks=0;
        bool Seen(string body,string soul,string person) {checks++; return soul!=b.Soul.Id;}
        C(!Snapshot.TryPrepare(null,Free,out var nil) && nil==null,"unknown is not empty");
        C(Snapshot.TryPrepare(Array.Empty<ForestHunterDeparture>(),null,out var empty) && empty.Count==0,
           "verified zero needs no fake actor reservation");
        C(!Snapshot.TryPrepare(new[]{x},null,out _),"known roster requires explicit live identity preflight");
        C(!Snapshot.TryPrepare(new[]{x,y},Seen,out var rejected) && rejected==null && checks==2,
           "any occupied live identity rejects all, not partial acceptance");
        C(Snapshot.TryPrepare(new[]{x,y},Free,out var namesakes) &&
           namesakes.Count==2 && namesakes[0].BodyId!=namesakes[1].BodyId,
           "equal names do not conflate current distinct identities");
        checks=0;
        C(!Snapshot.TryPrepare(new[]{x,x},Seen,out _) && checks==0,"duplicate bodies rejected before probing live scene");
        C(!Snapshot.TryPrepare(new[]{x,twin},Free,out _),"duplicate person with different soul and body is disallowed");
        C(!Snapshot.TryPrepare(new[]{new ForestHunterDeparture(x.BodyId,x.SoulId,x.PersonId,x.Trade,11,40,x.Body)},
               Free,out _),"disagreed HP cannot be fabricated");
        C(!Snapshot.TryPrepare(new[]{new ForestHunterDeparture(x.BodyId,y.SoulId,x.PersonId,x.Trade,x.Health,x.MaxHealth,x.Body)},
               Free,out _),"conflicting soul ID cannot be fabricated");
        C(!Snapshot.TryPrepare(new[]{new ForestHunterDeparture(x.BodyId,x.SoulId,x.PersonId,x.Trade,x.Health,x.MaxHealth)},
               Free,out _),"legacy lightweight receipt cannot create actor data");

        b.Gear.Clear();
        b.Gear.Add(a.Gear[0]);
        C(!Snapshot.TryPrepare(new[]{x,Receipt(b,bb)},Free,out _),
           "a copied item ID cannot be equipped by two reconstructed actors");

        a.Team=Team.Player;
        C(Snapshot.CaptureLivingEnemy(a,ba)==null,"friendly conversion is not a pursuer");
        a.Team=Team.Enemy; a.Shell=ShellType.Skeleton;
        C(Snapshot.CaptureLivingEnemy(a,ba)==null,"nonliving shell rejected even if nominally healthy");
        a.Shell=ShellType.Living; a.isActiveAndEnabled=false;
        C(Snapshot.CaptureLivingEnemy(a,ba)==null,"inactive rejected");
        a.isActiveAndEnabled=true; ba.HasRetreated=true;
        C(Snapshot.CaptureLivingEnemy(a,ba)==null,"withdrawn rejected");
        ba.HasRetreated=false; ba.HP=0f;
        C(Snapshot.CaptureLivingEnemy(a,ba)==null,"dead rejected");
        ba.HP=float.NaN;
        C(Snapshot.CaptureLivingEnemy(a,ba)==null,"nonfinite remaining HP rejected");
        ba.HP=10; ba.MaxHP=float.PositiveInfinity;
        C(Snapshot.CaptureLivingEnemy(a,ba)==null,"nonfinite max HP rejected");
        C(Snapshot.CaptureLivingEnemy(a,bb)==null,"unrelated damageable is not authority");
        ba.MaxHP=40;
        a.Soul.SetTrade((Trade)int.MaxValue);
        C(Snapshot.CaptureLivingEnemy(a,ba)==null,"undefined actual role is not reconstructible");
        a.Soul.SetTrade(Trade.Peasant);
        C(Snapshot.CaptureLivingEnemy(a,ba)==null,"an ordinary hostile profession is not an Order actor");
        a.Soul.SetTrade(Trade.Tracker);
        typeof(SoulData).GetField("_spectra", BindingFlags.Instance|BindingFlags.NonPublic)
            .SetValue(a.Soul,new float[]{10f,0f,0f,0f,0f,float.NaN,0f});
        C(Snapshot.CaptureLivingEnemy(a,ba)==null,"poisoned old spectra rejected without inventing defaults");
        a.Soul=b.Soul;
        a.Gear.Add(a.Gear[0]);
        C(Snapshot.CaptureLivingEnemy(a,ba)==null,"duplicate item or slot rejects complete snapshot");
    }

    static void VisualBatchChecks()
    {
        var start=_checks;
        var failures=_failed;
        var forest=new Scene("Prologue_ForestTransition",7);
        SceneManager.Active=forest;
        var owner=new GameObject("Walking owner fixture");
        var (a,ba)=Enemy("left");
        var (b,bb)=Enemy("right");
        b.Soul.SetTrade(Trade.Inquisitor);
        var x=Receipt(a,ba);
        var y=Receipt(b,bb);
        IReadOnlyList<ForestHunterDeparture> manifest=new[]{x,y};
        SquadRoster.Hunters=manifest;
        var points=new[]{new Plan.Placement(x.BodyId,new Plan.Point(-.44f,0,0)),
                         new Plan.Placement(y.BodyId,new Plan.Point(.44f,0,0))};
        bool owned=true;
        bool Open(out ForestHunterVisualGroup group)=>ForestHunterVisualGroup.TryStage(owner.transform,
            manifest,points,()=>owned,p=>true,out group);
        C(!Open(out _),"no inferred actor when required resources are absent");

        var bodyAsset=new GameObject("Living FBX fixture");
        bodyAsset.AddComponent<SkinnedMeshRenderer>(); bodyAsset.AddComponent<Animator>();
        Resources.Assets["Bodies/Living"]=bodyAsset;
        Resources.Assets["Bodies/LivingMotion"]=new RuntimeAnimatorController();
        C(!ForestHunterVisualGroup.TryStage(owner.transform,new[]{x,y},points,()=>true,p=>true,out _),
            "only the exact authorized manifest reference may spawn");
        C(!ForestHunterVisualGroup.TryStage(owner.transform,manifest,points.Reverse().ToArray(),()=>true,p=>true,out _),
            "positions must retain exact identity order");
        var overlapping=new[]{points[0],new Plan.Placement(y.BodyId,points[0].Position)};
        C(!ForestHunterVisualGroup.TryStage(owner.transform,manifest,overlapping,()=>true,p=>true,out _),
            "batch overlap rejected");
        var untrusted=new[]{points[0],new Plan.Placement(y.BodyId,new Plan.Point(float.NaN,0,0))};
        C(!ForestHunterVisualGroup.TryStage(owner.transform,manifest,untrusted,()=>true,p=>true,out _),
            "nonfinite positions rejected");
        owned=false;
        C(!Open(out _),"no owner before staging");
        owned=true;

        var occupying=new GameObject("existing real warrior").AddComponent<Warrior>();
        occupying.Id=x.BodyId;
        C(!Open(out _),"existing real body blocks duplicate visual identity");
        occupying.gameObject.Destroyed=true;
        SquadRoster.Companions=new[]{new SquadRoster.Companion("different",y.SoulId,"another")};
        C(!Open(out _),"same soul present in actual companion receipt cannot be duplicated");
        SquadRoster.Companions=Array.Empty<SquadRoster.Companion>();

        Wardrobe.Missing="Tabard";
        C(!Open(out _),"missing required role garment vetoes whole batch, no fake replacement");
        C(GameObject.All.Where(g=>g.name=="Forest hunter rig check").All(g=>g.Destroyed&&!g.activeInHierarchy),
            "missing garment destroys inactive staged group, no partial actor appears");
        Wardrobe.Missing=null;
        int approvals=0;
        C(!ForestHunterVisualGroup.TryStage(owner.transform,manifest,points,()=>true,
            p=>++approvals<=points.Length,out _),"camera or ground veto is rechecked after staging");
        C(GameObject.All.Where(g=>g.name=="Forest hunter rig check").All(g=>g.Destroyed&&!g.activeInHierarchy),
            "late veto never publishes a partially visible wave");
        C(Open(out var batch),"full visual batch created after admitted proof");
        C(batch!=null&&batch.gameObject.activeInHierarchy&&batch.Actors.Count==2
          &&batch.Actors[0].BodyId==x.BodyId&&batch.Actors[0].SoulId==x.SoulId&&batch.Actors[0].PersonId==x.PersonId
          &&batch.Actors[1].BodyId==y.BodyId&&batch.Actors[1].SoulId==y.SoulId&&batch.Actors[1].PersonId==y.PersonId,
            "staged views carry original identity triples, not namesakes or generated replacements");
        C(batch.Actors[0].Visual.gameObject.name==a.Soul.Name
          &&batch.Actors[0].Visual.gameObject.GetComponentsInChildren<MonoBehaviour>(true).Length==0
          &&batch.Actors[1].Visual.gameObject.GetComponentsInChildren<Collider>(true).Length==0,
            "real named rig visuals have no behavioural or physical actor components");
        var animations=batch.Actors.Select(v=>v.Visual.gameObject.GetComponentInChildren<Animator>(true)).ToArray();
        C(animations.All(r=>r!=null&&!r.applyRootMotion&&r.runtimeAnimatorController!=null)
          &&batch.Actors[1].Visual.localScale.y>batch.Actors[0].Visual.localScale.y,
            "actual controllers, no root motion, already captured rank silhouette");
        C(!ForestHunterVisualGroup.RankClothing(Trade.Tracker,true).Contains("LegendBanner")
          &&ForestHunterVisualGroup.RankClothing(Trade.Tracker,true).Count(s=>s=="Cloak")==1,
            "living rank garment layering does not invent flags or duplicate cloak");
        C(!Open(out _),"accepted manifest can never publish twice");
        Vector3? target=new Vector3(0,0,14);
        bool paused=false, obstacle=false, badSnap=false, nearCompanion=false;
        int steps=0;
        batch.BeginMarch(()=>paused,()=>target,(from,to)=>{
            steps++;
            if(obstacle && from.x>0)return null;
            return badSnap ? new Vector3(to.x+.2f,to.y,to.z) : to;
        },p=>!nearCompanion);
        float Z(int i)=>batch.Actors[i].Visual.position.z;
        paused=true; batch.StepMarch(.08f);
        C(steps==0&&Z(0)==0&&Z(1)==0,"no movement opportunity accrues during pause");
        paused=false; obstacle=true; batch.StepMarch(.08f);
        C(steps==2&&Z(0)==0&&Z(1)==0,"no partial rank march when second lane obstructed");
        obstacle=false; badSnap=true; batch.StepMarch(.08f);
        C(Z(0)==0&&Z(1)==0,"no sideways nav snap around obstruction");
        badSnap=false; nearCompanion=true; batch.StepMarch(.08f);
        C(Z(0)==0&&Z(1)==0,"no marching through a visual companion");
        nearCompanion=false; batch.StepMarch(float.NaN); batch.StepMarch(float.PositiveInfinity); batch.StepMarch(-2);
        C(Z(0)==0&&Z(1)==0,"non-finite/negative time cannot move/warp");
        batch.StepMarch(4f);
        C(Z(0)>.20f&&Z(0)<.21f&&Z(1)==Z(0),"hitch advances only one bounded forward step for every real view");
        C(animations.All(a=>a.LastPlayed==2),"walk state requested only after actual displacement");
        var z=Z(0);paused=true;batch.StepMarch(3.5f);
        C(Z(0)==z&&animations.All(a=>a.LastPlayed==1),"pause halts displacement and returns idle");
        paused=false; target=new Vector3(0,0,8); for(int k=0;k<120;k++)batch.StepMarch(.08f);
        C(Z(0)>6.3f&&Z(0)<=6.3501f&&Z(0)==Z(1)&&animations.All(a=>a.LastPlayed==1),
            "never marches through the player's near space or forces detour");
        target=new Vector3(-4,0,12); z=Z(0); batch.StepMarch(.08f);
        target=new Vector3(0,0,15);batch.StepMarch(.08f);
        C(Z(0)==z&&Z(1)==z,"bypass ends the march; no omniscient reacquisition on return");
        C(batch.Actors.All(v=>v.Visual.gameObject.GetComponentsInChildren<Collider>(true).Length==0),
            "visible formation is never a gameplay wall");
        SceneManager.Active=new Scene("Crypt_Entrance",8);
        typeof(ForestHunterVisualGroup).GetMethod("Update",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(batch,null);
        C(batch.gameObject.Destroyed&&!batch.gameObject.activeInHierarchy&&batch.Actors.Count==0,
            "transition out immediately makes visuals unavailable");
        SceneManager.Active=forest;
        C(!Open(out _),"disposed group cannot reopen from same captured manifest");
        Console.WriteLine($"Forest hunter visual batch: {_checks-start-_failed+failures}/{_checks-start}; failures={_failed-failures}");
    }

    static void RealAdapterMarch()
    {
        var forest=new Scene("Prologue_ForestTransition",7);
        SceneManager.Active=forest;
        var host=new GameObject("admitted forest host").AddComponent<PrologueForestHeroWalking>();
        var a=Enemy("march-real");var b=Enemy("march-real-2");
        SquadRoster.Hunters=new[]{Receipt(a.Item1,a.Item2),Receipt(b.Item1,b.Item2)};
        SquadRoster.Companions=Array.Empty<SquadRoster.Companion>();
        SinbinderPlayer.Instance=new GameObject("escaped hero").AddComponent<SinbinderPlayer>();
        SinbinderPlayer.Instance.transform.position=new Vector3(0,.85f,14f);
        Physics.Floor=new GameObject("forest floor").AddComponent<Collider>();
        Camera.allCameras=new[]{ new GameObject("camera").AddComponent<Camera>() };
        C(PrologueForestPursuitProbe.TryOpen(forest,3.25f,2f,out var probe),"authentic real probe seams available");
        if(probe==null)return;
        var tile=new Sinbinder.Utilets.PrologueForestGreyboxLayout.Cell(0,7);
        C(!probe.TryCreateVisuals(host,out _),"driver cannot march before warning, evidence and lead");
        C(probe.Observe("tracks",tile,Plan.Evidence.MaterialTrail,true) && probe.Tick(3.25f)
            &&probe.ConfirmPerceivedCue("tracks")&&probe.Tick(2f),"establish genuine receipt and separate lead");
        C(probe.TryCreateVisuals(host,out var batch)&&batch!=null&&batch.Actors.Count==2,
            "actual scoped probe attaches movement only to exact approved batch");
        if(batch==null)return;
        float Z()=>batch.Actors[0].Visual.position.z;
        float z=Z();
        UnityEngine.AI.NavMesh.Obstructed=true;batch.StepMarch(.05f);
        C(UnityEngine.AI.NavMesh.RayCalls>0&&UnityEngine.AI.NavMesh.LastRayMask==1&&Z()==z,
            "direct NavMesh ray stops on a barrier despite walkable ends");
        UnityEngine.AI.NavMesh.Obstructed=false;UnityEngine.AI.NavMesh.NoMesh=true;batch.StepMarch(.05f);
        C(Z()==z,"missing sample after staging cannot become direct world translation");
        UnityEngine.AI.NavMesh.NoMesh=false;
        Sinbinder.UI.Modal.Any=true;batch.StepMarch(.05f);C(Z()==z,"live modal freezes exact batch");
        Sinbinder.UI.Modal.Any=false;batch.StepMarch(.05f);
        C(Z()>z&&batch.Actors.All(q=>q.Motion.LastPlayed==2),"actual probe-wired batch walks on unobstructed A");
        z=Z();
        Sinbinder.Dev.PhotoMode.Active=true;
        batch.StepMarch(.05f);
        C(Z()==z && batch.Actors.All(q=>q.Motion.LastPlayed==1),
          "photo mode freezes an already staged moving band and returns each actor to idle");
        Sinbinder.Dev.PhotoMode.Active=false;
        batch.StepMarch(.05f);
        z=Z();
        int rays=UnityEngine.AI.NavMesh.RayCalls;
        var admitted=batch.Actors.Select(x=>x.BodyId).ToArray();
        Application.isFocused=false; // project intentionally runs while backgrounded
        for(int i=0;i<12;i++) batch.StepMarch(.05f);
        C(Z()==z && UnityEngine.AI.NavMesh.RayCalls==rays && batch.Actors.All(q=>q.Motion.LastPlayed==1),
          "an already published moving batch neither moves nor probes the mesh while the window is unfocused");
        Application.isFocused=true;
        batch.StepMarch(.05f);
        C(Z()>z && Z()-z<=.14f && admitted.SequenceEqual(batch.Actors.Select(x=>x.BodyId)),
          "focus return resumes the exact same group by one normal step, no background catch-up");
        SceneManager.Active=new Scene("foreign",90);batch.StepMarch(.05f);
        C(batch.gameObject.Destroyed&&batch.Actors.Count==0,"ownership loss tears down group; no further steps");
        SceneManager.Active=forest;Camera.allCameras=Array.Empty<Camera>();Physics.Floor=null;
        SinbinderPlayer.Instance=null;
    }

    static int Main()
    {
        VisualBatchChecks();
        RealAdapterMarch();
        IdentityAndGear();
        Untrusted();
        Console.WriteLine($"Hunter body preparation: {_checks-_failed}/{_checks}; failures={_failed}");
        return _failed==0?0:1;
    }
}
