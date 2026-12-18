using System;
using System.Collections.Generic;
using System.Linq;
using Sinbinder.Gameplay;
using Sinbinder.Core;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Layout = Sinbinder.Utilets.PrologueForestGreyboxLayout;
using Cell = Sinbinder.Utilets.PrologueForestGreyboxLayout.Cell;
using Plan = Sinbinder.Gameplay.ForestPursuitPlacement;
using P = Sinbinder.Gameplay.ForestPursuitPlacement.Point;

static class ForestPursuitPlacementChecks
{
    static int _checks,_failed;
    static readonly Cell Earlier=new(0,6), A=new(0,7), A2=new(0,8), B=new(-3,6), Pocket=new(-4,6);
    static readonly Scene Forest=new("Prologue_ForestTransition",73);
    static readonly ForestHunterDeparture[] Actual=Source(2);
    static ForestHunterDeparture[] Source(int n)=>Enumerable.Range(1,n)
        .Select(i=>new ForestHunterDeparture("true-body-"+i,"true-soul-"+i,"true-person-"+i,Trade.Tracker,18,40)).ToArray();
    static void C(bool okay,string label)
    {
        _checks++;
        if (!okay) {_failed++;Console.WriteLine("FAIL "+label);}
    }
    static Plan PlanFor(IReadOnlyList<ForestHunterDeparture> source=null,Func<bool> owner=null,
            IEnumerable<(Cell Cell,Layout.Surface Surface)> floors=null)=>
        new(source??Actual,owner??(()=>true),3f,2f,floors);

    static Plan.NavProof Proof(P start,P end,bool hidden=true,bool complete=true,bool cut=false)
    {
        var points=new List<P>{start};
        var bend= end.X<0 ? new P(0f,0f,6f) : end;
        Join(bend);
        if (end.X<0)
        {
            if (!cut) Join(new P(-6f,0f,6f));
            Join(end);
        }
        return new Plan.NavProof(complete,hidden,points);
        void Join(P target)
        {
            var source=points[^1];
            int segments=Math.Max(1,(int)Math.Ceiling(Math.Sqrt(source.DistanceSquared(target))/.18));
            for(int i=1;i<=segments;i++)
            {
                float t=(float)i/segments;
                points.Add(new P(source.X+t*(target.X-source.X),0,source.Z+t*(target.Z-source.Z)));
            }
        }
    }
    static Plan.NavProof Good(P start,P end)=>Proof(start,end);
    static void Warm(Plan p,Cell at,bool useTracks=true)
    {
        var who=useTracks ? Plan.Evidence.MaterialTrail : Plan.Evidence.Heard;
        if (!p.Observe("trace",at,who,true,Actual[0].BodyId)
            || !p.Advance(P.At(at),3,false) || !p.ConfirmDelivered(P.At(at),false,"trace")
            || !p.Advance(P.At(at),2,false)) throw new InvalidOperationException("fixture cannot warm");
    }

    static void WindowCases()
    {
        var time = PlanFor();
        C(!time.Advance(P.At(A),100,false),"standing on direct floor doesn't fake evidence");
        C(!time.Observe("imaginary",A,Plan.Evidence.MaterialTrail,false),"unverified tracks are not evidence");
        C(!time.Observe("forge",A,Plan.Evidence.Heard,true,"namesake"),
           "foreign body cannot supply a sighting");
        C(!time.Observe("bog",B,Plan.Evidence.MaterialTrail,true),"bypass cannot inherit default group tracks");
        C(!time.Observe("pocket",Pocket,Plan.Evidence.Heard,true,Actual[0].BodyId),
           "pocket is not a placement target even with real evidence");
        C(!time.Observe("crypt",Layout.Exit,Plan.Evidence.Heard,true,Actual[0].BodyId),
           "crypt gate is never a placement target");
        C(time.Observe("trace",A,Plan.Evidence.MaterialTrail,true),"real direct track can wait");
        C(!time.Advance(P.At(A),100,true) && time.WarningFor(P.At(A),false)==null,
           "paused gameplay cannot queue pressure");
        C(time.Advance(P.At(A),3.5f,false) && time.WarningFor(P.At(A),false)=="trace","one local cue earned");
        C(time.WarningFor(P.At(B),false)==null && !time.ConfirmDelivered(P.At(B),false,"trace") &&
           !time.ConfirmDelivered(P.At(A),true,"trace"),"queued cue cannot be acknowledged off-point or paused");
        C(time.WarningFor(new P(0,20,14),false)==null &&
           time.WarningFor(new P(float.NaN,0f,14),false)==null,"sky/bad coordinates are not occupied floor");
        C(!time.TryPlan(P.At(A),false,Good,out _),"real warning acknowledgment required");
        C(time.ConfirmDelivered(P.At(A),false,"trace") && !time.TryPlan(P.At(A),false,Good,out _),
           "warning never spends its own separate lead budget");
        C(time.Advance(P.At(A),1,false) && !time.Advance(P.At(A2),.1f,false)
           && !time.TryPlan(P.At(A),false,Good,out _),"a new unobserved A segment cancels the whole warning/lead");
        C(time.Observe("new",A2,Plan.Evidence.MaterialTrail,true)
           && time.Advance(P.At(A2),2,false) && time.WarningFor(P.At(A2),false)==null,
           "after an unobserved gap a newly evidenced segment has a fresh clock");
        time.LoseContact(A2);
        C(!time.Advance(P.At(A2),3,false),"losing evidence closes its window");
    }

    static void ContinuousRoute()
    {
        var walk=PlanFor();
        C(walk.Observe("a-previous",Earlier,Plan.Evidence.MaterialTrail,true) &&
           walk.Observe("a-current",A,Plan.Evidence.MaterialTrail,true) &&
           walk.Observe("a-next",A2,Plan.Evidence.MaterialTrail,true),"three distinct authentic A tile facts");
        C(walk.Advance(P.At(Earlier),1.4f,false) && walk.WarningFor(P.At(Earlier),false)==null,
           "the first segment does not warn early");
        C(walk.Advance(P.At(A),1.7f,false) && walk.WarningFor(P.At(A),false)=="a-current",
           "walking into the adjacent confirmed tile carries active route exposure");
        C(walk.WarningFor(P.At(A2),false)==null && !walk.ConfirmDelivered(P.At(A2),false,"a-current") &&
           !walk.ConfirmDelivered(P.At(A),false,"a-previous"),
           "an eligible cue is only acknowledgeable at its own current occupied tile");
        C(walk.ConfirmDelivered(P.At(A),false,"a-current") && walk.Advance(P.At(A),.6f,false),
           "lead begins after, not before, actual delivery");
        C(!walk.Advance(P.At(A),600,true) && !walk.TryPlan(P.At(A),true,Good,out _),
           "long pause freezes freshness, lead and placement");
        C(walk.Advance(P.At(A2),1.5f,false) &&
           walk.TryPlan(P.At(A2),false,Good,out var known) && known.Count==Actual.Length,
           "acknowledged lead carries only across continuous evidenced A movement");
        C(!walk.TryPlan(P.At(A),false,Good,out _),"placement cannot target the old warning tile");
        C(walk.Observe("new-actual-warning-point",A,Plan.Evidence.MaterialTrail,true) &&
           !walk.TryPlan(P.At(A2),false,Good,out _),"replacing the delivered cue ends its old lead receipt");
        C(walk.WarningFor(P.At(A2),false)=="a-next" &&
           !walk.ConfirmDelivered(P.At(A2),false,"a-current"),"old warning ID cannot authorize a pending new cue");

        var jump=PlanFor();
        C(jump.Observe("here",Earlier,Plan.Evidence.MaterialTrail,true)
           && jump.Observe("there",A2,Plan.Evidence.MaterialTrail,true)
           && jump.Advance(P.At(Earlier),2.8f,false)
           && !jump.Advance(P.At(A2),.25f,false)
           && jump.WarningFor(P.At(A2),false)==null,
           "non-adjacent move cannot stitch two real facts into a continuous exposed walk");
        C(!jump.Observe("there",A2,Plan.Evidence.MaterialTrail,true)
            && jump.Observe("new-there",A2,Plan.Evidence.MaterialTrail,true)
            && jump.Advance(P.At(A2),.4f,false) && jump.WarningFor(P.At(A2),false)==null,
           "arrival after a jump needs a new genuine cue and gets no inherited duration");

        foreach(var detour in new[]{B,Pocket,Layout.Fork,Layout.Join,Layout.Entry,Layout.Exit})
        {
            var lane=PlanFor(); Warm(lane,A);
            C(!lane.Observe("detour",detour,Plan.Evidence.Heard,true,Actual[0].BodyId)
               && !lane.Advance(P.At(detour),.2f,false) && !lane.TryPlan(P.At(A),false,Good,out _)
               && !lane.Observe("trace",A,Plan.Evidence.MaterialTrail,true),
               $"outside direct interior {detour} resets continuity, no replay allowed");
        }

        var stale=PlanFor();
        stale.Observe("expires",A,Plan.Evidence.MaterialTrail,true);
        stale.Advance(P.At(A),3,false);
        C(!stale.Advance(P.At(A),4,false) && stale.WarningFor(P.At(A),false)==null
           && !stale.Observe("expires",A,Plan.Evidence.MaterialTrail,true),
           "an expired receipt cannot wait forever or reauthorize itself after expiry");

        var lost=PlanFor();
        lost.Observe("trail-old",Earlier,Plan.Evidence.MaterialTrail,true);
        lost.Observe("trail-next",A,Plan.Evidence.MaterialTrail,true);
        lost.Advance(P.At(Earlier),2,false);
        lost.Advance(P.At(A),1.1f,false);
        lost.LoseContact(Earlier);
        C(lost.WarningFor(P.At(A),false)==null && !lost.Advance(P.At(A),1,false),
           "explicit loss of an earlier contributing tile invalidates that run");

        bool currentOwner=true;
        var lease=PlanFor(owner:()=>currentOwner); Warm(lease,A);
        currentOwner=false;
        C(!lease.TryPlan(P.At(A),false,Good,out _),"end of exact owner invalidates prepared path");
        currentOwner=true;
        C(!lease.Observe("later-identical",A,Plan.Evidence.MaterialTrail,true)
           && !lease.TryPlan(P.At(A),false,Good,out _),"old proof session cannot revive when owner looks identical");
    }

    static void PlacementCases()
    {
        var p=PlanFor(); Warm(p,A);
        C(p.TryPlan(P.At(A),false,Good,out var slots) && slots.Count==Actual.Length &&
            slots.Select(x=>x.BodyId).SequenceEqual(Actual.Select(x=>x.BodyId)) &&
            slots.All(x=>x.Position.Z<6f),"no replacements: exact manifested roster all camp-side");
        C(!p.TryPlan(P.At(A),false,(a,b)=>Proof(a,b,hidden:false),out _),"visible pose denied");
        C(!p.TryPlan(P.At(A),false,(a,b)=>Proof(a,b,complete:false),out _),"partial NavMesh denied");
        C(!p.TryPlan(P.At(A),false,(a,b)=>null,out _),"unknown NavMesh denied");
        C(!p.TryPlan(P.At(A),false,(a,b)=>new Plan.NavProof(true,true,new[]{a,b}),out _),
           "unwitnessed segment jump denied");
        C(!p.TryPlan(P.At(A),false,(a,b)=>Proof(new P(a.X+.5f,a.Y,a.Z),b),out _),
           "NavMesh snap into another location denied");
        int n=0;
        C(!p.TryPlan(P.At(A),false,(a,b)=>n++==0?Good(a,b):null,out var noPartial) && noPartial==null,
           "one hidden slot does not accept partial roster");
        C(!p.TryPlan(P.At(Pocket),false,Good,out _) && !p.TryPlan(P.At(Layout.Exit),false,Good,out _),
           "no camp-side entry while player is in pocket or at crypt gate");
        var early = new Cell(0,4);
        var wholeEarly = PlanFor(Source(6)); Warm(wholeEarly,early);
        var wholeLate = PlanFor(Source(6)); Warm(wholeLate,A);
        C(!wholeEarly.TryPlan(P.At(early),false,Good,out _) &&
           wholeLate.TryPlan(P.At(A),false,Good,out var six) && six.Count==6,
           "six originals may not fit early; distant proof never falls back to partial or duplicate spawn");
        var tooMany=PlanFor(Source(7)); Warm(tooMany,A);
        C(!tooMany.TryPlan(P.At(A),false,Good,out _),"capped placement slots cannot invent a seventh placement");
        var broken=PlanFor(floors:Layout.Floors().Where(t=>!t.Cell.Equals(Layout.Fork))); Warm(broken,A);
        int probed=0;
        C(!broken.TryPlan(P.At(A),false,(a,b)=>{probed++;return Good(a,b);},out _) && probed==0,
           "authored missing fork breaks graph before physical probes");
        C(!p.Observe("seen-b",B,Plan.Evidence.Seen,true,Actual[0].BodyId)
           && !p.TryPlan(P.At(B),false,Good,out _),"B is always a safe alternative, not an A pursuit target");
        var absent=new Plan(null,()=>true,3,2);
        var empty=PlanFor(Array.Empty<ForestHunterDeparture>());
        var duplicate=PlanFor(new[]{Actual[0],Actual[0]});
        C(!absent.Observe("x",A,Plan.Evidence.MaterialTrail,true)
            && !empty.Observe("x",A,Plan.Evidence.MaterialTrail,true)
            && !duplicate.Observe("x",A,Plan.Evidence.MaterialTrail,true),
            "unknown, verified empty or duplicated manifests grant no placements");
    }

    static void UnityBoundary()
    {
        SceneManager.Active=Forest;
        SinbinderPlayer.Instance=null;
        SquadRoster.Manifest=Actual;
        C(!PrologueForestPursuitProbe.TryOpen(Forest,3,2,out _),"technical capsule cannot stand in as real hero");
        SinbinderPlayer.Instance=new SinbinderPlayer();
        SinbinderPlayer.Instance.gameObject.scene=Forest;
        SinbinderPlayer.Instance.transform.position=new Vector3(0,.85f,A.Z*2f);
        SquadRoster.Handle=7;
        C(!PrologueForestPursuitProbe.TryOpen(Forest,3,2,out _),"foreign handle or direct scene preview can't start");
        SquadRoster.Handle=Forest.handle;
        C(PrologueForestPursuitProbe.TryOpen(Forest,3.25f,2f,out var probe),
           "active scene, real hero, authenticated receipt; provisional 3.25s exposure and 2s lead");
        if (probe==null) return;
        C(!probe.Observe("bypass",B,Plan.Evidence.Heard,true,Actual[0].BodyId),
           "Unity safety slice does not reserve any approach while on B");
        Physics.Valid=false;
        C(probe.Observe("trace",A,Plan.Evidence.MaterialTrail,true) && !probe.Tick(99)
           && probe.PendingCue==null, "handed-off position without same-scene authored floor is not occupancy");
        Physics.Valid=true;
        C(probe.Observe("fresh-after-void",A,Plan.Evidence.MaterialTrail,true) &&
           probe.Tick(3.2f) && probe.PendingCue==null && probe.Tick(.1f)
           && probe.ConfirmPerceivedCue("fresh-after-void") && probe.Tick(2),
           "active occupancy uses the actual fresh cue and the provisional threshold");
        Sinbinder.Dev.PhotoMode.Active=true;
        C(!probe.Observe("offscreen",A,Plan.Evidence.MaterialTrail,true)&&!probe.Tick(4),
           "F8 real-time camera cannot authenticate a new cue or spend an escape window");
        Sinbinder.Dev.PhotoMode.Active=false;
        // After a full legitimate new window, camera eligibility is tested below.
        probe.Observe("resolved-camera-probe",A,Plan.Evidence.MaterialTrail,true);
        probe.Tick(3.3f); probe.ConfirmPerceivedCue("resolved-camera-probe"); probe.Tick(2);
        Camera.allCameras=Array.Empty<Camera>();
        C(!probe.TryPlan(out _),"missing active cameras doesn't mean invisible");
        var camera=new Camera{FootprintVisible=true}; camera.gameObject.scene=Forest;
        Camera.allCameras=new[]{camera};
        C(!probe.TryPlan(out _),"camera with full overview blocks all slots");
        camera.FootprintVisible=false;
        NavMesh.HasMesh=false;
        C(!probe.TryPlan(out _),"unbaked / unavailable mesh blocks a placement proposal");
        NavMesh.HasMesh=true; NavMesh.Partial=true;
        C(!probe.TryPlan(out _),"actual partial Unity path status fails closed");
        NavMesh.Partial=false; Physics.Foreign=true;
        C(!probe.TryPlan(out _),"floor contacts cannot be taken from additive/foreign scene");
        Physics.Foreign=false;
        C(probe.TryPlan(out var staged) && staged.Count==Actual.Length,"traversable hidden path proof only yields data");
        Sinbinder.Dev.PhotoMode.Active=true;
        C(probe.PendingCue==null && !probe.TryPlan(out _),
           "F8 free camera at timescale one cannot authorize already armed placement");
        Sinbinder.Dev.PhotoMode.Active=false;
        C(probe.TryPlan(out _),"after leaving photo mode the same legitimate game camera may authorize");
        Time.timeScale=0f;
        C(probe.PendingCue==null && !probe.TryPlan(out _),"pause blocks planning after proof");
        Time.timeScale=1f;
        Sinbinder.UI.Modal.Any=true;
        C(!probe.TryPlan(out _),"a panel owning input vetoes planning even without pausing world time");
        Sinbinder.UI.Modal.Any=false;
        SquadRoster.Manifest=Source(2);
        C(!probe.TryPlan(out _),"another receipt invalidates old session even with equal body IDs");
        SquadRoster.Manifest=Actual;
        SaveSystem.Arriving=true;
        C(!probe.TryPlan(out _) && !PrologueForestPursuitProbe.TryOpen(Forest,3,2,out _),
           "during save arrival cannot reuse or open a session");
        SaveSystem.Arriving=false;
        SceneManager.Active=new Scene("Crypt_Entrance",74);
        C(!probe.TryPlan(out _),"crypt scene cannot use forest session");
    }

    static int Main()
    {
        WindowCases(); ContinuousRoute(); PlacementCases(); UnityBoundary();
        Console.WriteLine($"Hunter approach placement: {_checks-_failed}/{_checks}; failures={_failed}");
        return _failed==0?0:1;
    }
}
