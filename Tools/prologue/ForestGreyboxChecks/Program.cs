using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Sinbinder.Gameplay;
using Sinbinder.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.AI;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using Sinbinder.Utilets;
using Layout = Sinbinder.Utilets.PrologueForestGreyboxLayout;
using Cell = Sinbinder.Utilets.PrologueForestGreyboxLayout.Cell;
#endif

static partial class Program
{
    private static int _checks, _failed;
    static void C(bool ok,string name)
    {
        _checks++;
        if(!ok){_failed++;Console.WriteLine("FAIL "+name);}
    }
    static int Main()
    {
#if UNITY_EDITOR
        CheckTopology();
        string cwd=Directory.GetCurrentDirectory();
        var working=Directory.CreateTempSubdirectory("forest-greybox-check-");
        try
        {
            Directory.SetCurrentDirectory(working.FullName);
            CheckBuilderAndExit();
            CheckHeroWalking();
            CheckCompanionWalking();
        }
        finally
        {
            Directory.SetCurrentDirectory(cwd);
            working.Delete(recursive:true);
        }
#else
        const BindingFlags Methods=BindingFlags.NonPublic|BindingFlags.Instance;
        var t=typeof(PrologueForestGreyboxProbe);
        C(t.GetMethod("Update",Methods)==null && t.GetMethod("OnGUI",Methods)==null,
            "shipping compilation contains no walking or exit behavior");
        var h=typeof(PrologueForestHeroWalking);
        C(h.GetMethod("Start",Methods)==null && h.GetMethod("Update",Methods)==null && h.GetMethod("OnGUI",Methods)==null,
            "shipping compilation contains no hero walking bootstrap or input");
        C(t.Assembly.GetType("Sinbinder.Utilets.PrologueForestGreyboxBuilder")==null,
            "shipping compilation contains no Unity editor builder");
        C(t.Assembly.GetType("Sinbinder.Gameplay.PrologueForestCompanionWalking")==null,
            "shipping compilation excludes all companion visuals");
#endif
        Console.WriteLine($"Forest greybox checks: {_checks-_failed}/{_checks}; failures={_failed}");
        return _failed==0?0:1;
    }

#if UNITY_EDITOR
    private static void CheckCompanionWalking()
    {
        int n=_checks, errors=_failed;
        var trail=new CompanionTrail();
        trail.Observe(new Vector3(0,0,0));
        trail.Observe(new Vector3(.11f,0,0));
        C(!trail.TryBehind(.05f,out _),"sub-step jitter is not new traveled length");
        trail.Observe(new Vector3(1,0,0));
        trail.Observe(new Vector3(1,0,1));
        C(trail.TryBehind(1.5f,out var bend)&&Math.Abs(bend.x-.5f)<.001f&&bend.z==0f,
            "follower destination is on the traversed bend, not the direct chord");
        C(!trail.TryBehind(float.NaN,out _)&&!trail.TryBehind(float.PositiveInfinity,out _),
            "non-finite trail distances rejected");
        trail.Observe(new Vector3(7,0,7));
        C(!trail.TryBehind(1.45f,out _),"large teleport does not bridge a false footpath");
        trail.Observe(new Vector3(8,0,7));
        C(trail.TryBehind(.55f,out bend)&&bend.x>7&&bend.z==7,"trail can restart after discontinuity");

        const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
        var scene=new Scene { name="Prologue_ForestTransition",handle=183 };
        SceneManager.Active=scene;
        SaveSystem.Arriving=false; Commitment.On=false;
        SquadRoster.PrologueForestInTransit=false;
        SinbinderPlayer.Instance=null;
        var root=new GameObject("Follower host");
        var bootstrap=root.AddComponent<PrologueForestHeroWalking>();
        var hero=SinbinderPlayer.Spawn(Vector3.zero,root.transform);
        var captured=new [] {
            new SquadRoster.ForestCompanion("exact-body-one","Same name",ShellType.Skeleton,Trade.Hunter,true),
            new SquadRoster.ForestCompanion("exact-body-two","Same name",ShellType.Skeleton,Trade.Peasant),
            new SquadRoster.ForestCompanion("absent-zombie-rig","No replacement",ShellType.Zombie)
        };
        SquadRoster.TestCompanions=captured;
        PrologueForestCompanionWalking.Install(bootstrap,hero);
        C(root.GetComponent<PrologueForestCompanionWalking>()==null,
            "direct unowned scene doesn't create companion host");
        SquadRoster.PrologueForestInTransit=true;
        var prefab=new GameObject("Skeleton FBX fixture");
        prefab.AddComponent<Animator>(); prefab.AddComponent<SkinnedMeshRenderer>();
        Resources.TestAssets["Bodies/Skeleton"]=prefab;
        Resources.TestAssets["Bodies/SkeletonMotion"]=new RuntimeAnimatorController();
        PrologueForestCompanionWalking.Install(bootstrap,hero);
        var controller=root.GetComponent<PrologueForestCompanionWalking>();
        C(controller!=null,"authenticated journey installs a scene-local host");
        PrologueForestCompanionWalking.Install(bootstrap,hero);
        C(root.GetComponent<PrologueForestCompanionWalking>()==controller,
            "repeat install cannot replace or duplicate host");
        var visuals=(Transform)controller.GetType().GetField("_figuresRoot",flags).GetValue(controller);
        GameObject[] Actors()=>GameObject.Created.Where(x=>!x.Destroyed&&x.activeSelf&&x.transform.parent==visuals).ToArray();
        void Tick(float x) {Time.time+=.3f; hero.transform.position=new Vector3(x,0,0);
            controller.GetType().GetMethod("Update",flags).Invoke(controller,null);}
        NavMeshAgent GetAgent(GameObject actor)=>actor.GetComponent<NavMeshAgent>();
        Tick(.9f);
        C(Actors().Length==0,"admitted figures wait for actual space behind hero");
        NavMesh.Complete=false; Tick(1.8f);
        C(Actors().Length==0,"incomplete navigation path cannot mint a figure");
        NavMesh.Complete=true; Tick(2.75f);
        var first=Actors().Single();
        C(first.name=="Same name"&&GetAgent(first)!=null&& Wardrobe.Worn.Contains("Quiver")
            &&Wardrobe.Worn.Contains("Circlet")&&!Wardrobe.Worn.Contains("LegendBanner"),
            "existing rig and role clothes, no invented banner");
        var firstAgent=GetAgent(first);
        C(firstAgent.areaMask==1&&firstAgent.hasPath,"only Walkable complete path used");
        first.transform.position=new Vector3(2.2f,0,0);
        Tick(3.8f);
        var sameNames=Actors();
        C(sameNames.Length==2&&sameNames.All(x=>x.name=="Same name"),
            "different captured bodies sharing name are not collapsed or doubled");
        var figures=(System.Collections.IList)controller.GetType().GetField("_figures",flags).GetValue(controller);
        var ids=figures.Cast<object>().Select(x=>
            ((SquadRoster.ForestCompanion)x.GetType().GetField("Source",flags).GetValue(x)).BodyId).ToArray();
        C(ids.SequenceEqual(new[]{"exact-body-one","exact-body-two"}),"actors retain the exact capture identity");
        C(sameNames.All(x=>x.GetComponent<SinbinderPlayer>()==null&&x.GetComponent<AutoAttack>()==null),
             "actors are not a second hero or combat object");
        C(firstAgent.avoidancePriority==99 && firstAgent.avoidancePriority>GetAgent(hero.gameObject).avoidancePriority,
            "noncolliding visual followers have lower avoidance priority than hero");
        firstAgent.velocity=new Vector3(1,0,0);
        var animator=first.GetComponentInChildren<Animator>();
        Tick(4.05f);
        C(animator.StatePlayed==Animator.StringToHash("Base Layer.Walk"),"animation reflects actual agent velocity");
        var blockers=new Action<bool>[]
        {
            on=>Time.timeScale=on?0f:1f,
            on=>Sinbinder.Dev.InputHush.Held=on,
            on=>Sinbinder.Dev.CheatConsole.OwnsEscape=on,
            on=>Sinbinder.UI.Modal.Any=on,
            on=>GamePauseController.Instance=new GamePauseController{IsPaused=on},
            on=>GetAgent(hero.gameObject).isOnNavMesh=!on
        };
        foreach(var block in blockers)
        {
            // Simulate NavMesh's unconsumed async request immediately before
            // the console/modal opens. InputHush is not required to pause time.
            block(true); firstAgent.pathPending=true;
            int requests=firstAgent.DestinationCalls;
            Tick(4.05f);
            C(firstAgent.isStopped&&!firstAgent.hasPath&&!firstAgent.pathPending
                &&firstAgent.DestinationCalls==requests&&Actors().Length==2
                &&animator.StatePlayed==Animator.StringToHash("Base Layer.Idle"),
                "pause/console/leader mesh loss stop old routes without hiding actors");
            block(false); Tick(4.05f);
            C(firstAgent.hasPath&&!firstAgent.isStopped,
                "resume requires a new complete route and resumes only then");
        }
        NavMesh.Complete=false; Tick(4.4f);
        C(!firstAgent.hasPath&&firstAgent.ResetCalls>0&&firstAgent.isStopped
             &&animator.StatePlayed==Animator.StringToHash("Base Layer.Idle"),
            "incomplete path invalidated immediately with no walk pose or teleport");
        NavMesh.Complete=true; firstAgent.RejectDestination=true; Tick(4.7f);
        C(firstAgent.isStopped&&!firstAgent.hasPath,"failed SetDestination never releases stopped agent");
        firstAgent.RejectDestination=false;
        first.transform.position=new Vector3(4.2f,0,0);
        sameNames[1].transform.position=new Vector3(3.75f,0,0);
        Tick(5.7f);
        C(Actors().Length==2&&Actors().All(x=>x.name!="No replacement"),"missing original shell never substitutes a model");
        foreach(string end in new [] {"gate accepted","wrong scene","hero died","hero replaced"})
        {
            if(end!="gate accepted")
            {
                SceneManager.Active=scene; SquadRoster.PrologueForestInTransit=true;
                SinbinderPlayer.Instance=null;
                var caseRoot=new GameObject("Exit case "+end);
                var caseBootstrap=caseRoot.AddComponent<PrologueForestHeroWalking>();
                hero=SinbinderPlayer.Spawn(Vector3.zero,caseRoot.transform);
                PrologueForestCompanionWalking.Install(caseBootstrap,hero);
                controller=caseRoot.GetComponent<PrologueForestCompanionWalking>();
                visuals=(Transform)controller.GetType().GetField("_figuresRoot",flags).GetValue(controller);
                Tick(1f); Tick(2f);
                C(Actors().Length==1,"fixture produced a visible actor before "+end);
            }
            if(end=="gate accepted") SquadRoster.PrologueForestInTransit=false;
            else if(end=="wrong scene") SceneManager.Active=new Scene{name="Other",handle=190};
            else if(end=="hero died") hero.IsDead=true;
            else SinbinderPlayer.Instance=null;
            controller.GetType().GetMethod("Update",flags).Invoke(controller,null);
            C(controller.Destroyed&&visuals.gameObject.Destroyed&&!visuals.gameObject.activeSelf,
                "synchronously hide group before deferred teardown: "+end);
            controller.GetType().GetMethod("OnDisable",flags).Invoke(controller,null);
        }
        SceneManager.Active=scene; SquadRoster.PrologueForestInTransit=true;
        SinbinderPlayer.Instance=null;
        var disableRoot=new GameObject("Manual disposal case");
        var disableHost=disableRoot.AddComponent<PrologueForestHeroWalking>();
        hero=SinbinderPlayer.Spawn(Vector3.zero,disableRoot.transform);
        disableHost.enabled=false;
        PrologueForestCompanionWalking.Install(disableHost,hero);
        C(disableRoot.GetComponent<PrologueForestCompanionWalking>()==null,
            "disabled host cannot install a companion actor");
        disableHost.enabled=true;
        PrologueForestCompanionWalking.Install(disableHost,hero);
        controller=disableRoot.GetComponent<PrologueForestCompanionWalking>();
        visuals=(Transform)controller.GetType().GetField("_figuresRoot",flags).GetValue(controller);
        Tick(1f); // still queued
        controller.GetType().GetMethod("OnDisable",flags).Invoke(controller,null);
        int objectCount=GameObject.Created.Count;
        Tick(2f);
        C(controller.Destroyed&&visuals.gameObject.Destroyed&&GameObject.Created.Count==objectCount,
            "manual disable/re-enable with pending actor cannot orphan a visual");
        SquadRoster.TestCompanions=Array.Empty<SquadRoster.ForestCompanion>();
        Console.WriteLine($"Forest visual followers: {_checks-n-_failed+errors}/{_checks-n}; failures={_failed-errors}");
    }

    private static void CheckHeroWalking()
    {
        const BindingFlags Methods=BindingFlags.NonPublic|BindingFlags.Instance;
        var original=SceneManager.Active;
        SquadRoster.PrologueForestInTransit=false;
        SquadRoster.PrologueForestLoadPending=false;
        SquadRoster.RejectCryptRequest=false;
        Sinbinder.Core.SaveSystem.Arriving=false;
        Input.Pressed.Clear();
        SceneManager.Requested=null;
        EditorSceneManager.SaveSucceeds=true;
        C(PrologueForestGreyboxBuilder.TryBuild(useHero:true),"alternate menu builds the hero fixture");
        var scene=EditorSceneManager.Saved;
        C(SceneManager.Active==original && EditorSceneManager.SavedPath==PrologueForestGreyboxBuilder.AssetPath,
            "walking variant does not replace scene keys or active editor scene");
        var created=GameObject.Created.Where(o=>o.scene==scene).ToArray();
        C(created.All(o=>o.GetComponent<TextMesh>()==null),
            "hero route does not reveal paths, pocket or gate with world labels");
        var accents=created.Where(o=>o.name.StartsWith("Trail accent: ")).ToArray();
        C(accents.Length==5 && accents.All(o=>o.GetComponent<Collider>()==null),
            "five low trail accents have no collision");
        var floorB=created.Single(o=>o.name=="Bypass tile -3,6").GetComponent<Renderer>().sharedMaterial;
        C(created.Where(o=>o.name.StartsWith("Pocket tile ")).All(o=>o.GetComponent<Renderer>().sharedMaterial==floorB),
            "pocket does not advertise itself with separate brick floor");
        var camera=created.Single(x=>x.GetComponent<Camera>()!=null);
        var exit=created.Single(x=>x.GetComponent<PrologueForestExit>()!=null);
        var heroNode=created.Single(x=>x.GetComponent<PrologueForestHeroWalking>()!=null);
        var heroDriver=heroNode.GetComponent<PrologueForestHeroWalking>();
        C(camera.tag=="MainCamera" && created.Count(x=>x.GetComponent<AudioListener>()!=null)==1
            && !camera.GetComponent<Camera>().orthographic,"one tagged perspective camera and one listener");
        C(created.All(x=>x.GetComponent<CharacterController>()==null && x.name!="Managers"
                     && x.GetComponent<PrologueForestGreyboxProbe>()==null),
            "runtime hero mode installs neither capsule nor duplicate story managers");
        C(created.Count(x=>x.GetComponent<GroundNavMesh>()!=null)==1
            && created.Where(x=>x.name.StartsWith("Rail ")).All(x=>x.GetComponent<Unity.AI.Navigation.NavMeshModifier>()?.area==1),
            "bake is scoped to geometry and rail tops are non-walkable");
        SceneManager.Closed.Remove(scene.handle);
        SceneManager.Active=scene;
        void Call(PrologueForestHeroWalking h,string name)=>h.GetType().GetMethod(name,Methods).Invoke(h,null);
        int start=SinbinderPlayer.SpawnCount;
        Call(heroDriver,"Start");
        C(SinbinderPlayer.SpawnCount==start && camera.GetComponent<RTS_Camera>()==null,
            "direct scene launch never spawns a hero or activates input");
        SquadRoster.PrologueForestInTransit=true;
        UnityEngine.AI.NavMesh.Complete=false;
        Call(heroDriver,"Start");
        C(SinbinderPlayer.SpawnCount==start,"partial mesh path fails closed");
        UnityEngine.AI.NavMesh.Complete=true;
        void Wire(PrologueForestHeroWalking target)
        {
            var wire=new UnityEditor.SerializedObject(target);
            wire.FindProperty("_camera").objectReferenceValue=camera.GetComponent<Camera>();
            wire.FindProperty("_exit").objectReferenceValue=exit.GetComponent<PrologueForestExit>();
            wire.FindProperty("_pocketBack").objectReferenceValue=created.Single(x=>x.name=="Rail -5,6 [-1,0]").GetComponent<Collider>();
            wire.FindProperty("_pocketDetail").objectReferenceValue=created.Single(x=>x.name=="Notched stone").transform;
        }
        var offMesh=new GameObject("Off-mesh fixture");
        var offDriver=offMesh.AddComponent<PrologueForestHeroWalking>();
        Wire(offDriver);
        SinbinderPlayer.AgentAttachedToMesh=false;
        Call(offDriver,"Start");
        C(SinbinderPlayer.SpawnCount==start+1 && !SinbinderPlayer.Instance.GetComponent<PlayerWalk>().enabled
            && camera.GetComponent<RTS_Camera>()==null,"off-mesh actual actor never enables input or free movement");
        SinbinderPlayer.AgentAttachedToMesh=true;
        SinbinderPlayer.Instance=null;
        var deniedNode=new GameObject("Denied hero HP fixture");
        var denied=deniedNode.AddComponent<PrologueForestHeroWalking>(); Wire(denied);
        SquadRoster.RejectBind=true; Call(denied,"Start");
        C(camera.GetComponent<RTS_Camera>()==null && !SinbinderPlayer.Instance.GetComponent<PlayerWalk>().enabled,
            "failed body bind leaves no native camera or walking input");
        SquadRoster.RejectBind=false;
        SinbinderPlayer.Instance=null;
        start++;
        var readyNode=new GameObject("Ready fixture");
        var driver=readyNode.AddComponent<PrologueForestHeroWalking>(); Wire(driver);
        SquadRoster.TestHunters=new[]{new ForestHunterDeparture("h-b","h-s","h-p",Trade.None,8,11),
                                       new ForestHunterDeparture("h2-b","h2-s","h2-p",Trade.None,4,12)};
        Call(driver,"Start");
        C(SinbinderPlayer.SpawnCount==start+2 && SinbinderPlayer.Instance.transform.parent==readyNode.transform
            && camera.GetComponent<RTS_Camera>().FirstPersonNow && RatBanner.DressCalls==1,
            "authorized arrival spawns the actual hero and switches native view, applying cosmetic custody");
        var hero=SinbinderPlayer.Instance;
        C(SquadRoster.Bound==hero && hero.Hp==7.5f,"successful start submits exact initialized hero before enabling control");
        C(!hero.GetComponent<FirstPersonCombat>().enabled && !hero.GetComponent<AutoAttack>().enabled
            && !hero.GetComponent<SoulHarvester>().enabled && !hero.GetComponent<SatchelHands>().enabled,
            "walking slice disables combat, harvesting and inventory actions without altering story state");
        var nativeView=camera.GetComponent<RTS_Camera>();
        C(!nativeView.ShowRoleGuide,"the dynamically created forest camera alone suppresses the normal role guide");
        GUI.Labels.Clear();
        Call(driver,"OnGUI");
        C(GUI.Labels.Any(line=>line.Contains("W/A/S/D: ходьба · Tab: вид сверху")),
            "forest first-person hint displays defaults");
        Controls.Keys[Act.Forward]="I"; Controls.Keys[Act.Left]="J";
        Controls.Keys[Act.Back]="K"; Controls.Keys[Act.Right]="L"; Controls.Keys[Act.View]="Y";
        GUI.Labels.Clear();
        Call(driver,"OnGUI");
        C(GUI.Labels.Any(line=>line.Contains("I/J/K/L: ходьба · Y: вид сверху")) &&
          GUI.Labels.All(line=>!line.Contains("Tab:")),
            "remapped first-person hint uses live bindings rather than stock keys");
        nativeView.Switch();
        GUI.Labels.Clear();
        Call(driver,"OnGUI");
        C(GUI.Labels.Any(line=>line.Contains("I/J/K/L: камера · Y: от первого лица")),
            "remapped tactical hint describes camera and view switching");
        nativeView.Switch();
        Controls.Keys[Act.Forward]="W"; Controls.Keys[Act.Left]="A";
        Controls.Keys[Act.Back]="S"; Controls.Keys[Act.Right]="D"; Controls.Keys[Act.View]="Tab";
        // Authenticated optional pocket; real source chooses a candidate, never polls another key.
        var details=created.Single(o=>o.name=="Notched stone");
        var originalHero=hero.transform.position; var originalCam=camera.transform.position;
        var back=created.Single(o=>o.name=="Rail -5,6 [-1,0]").GetComponent<Collider>();
        C(details.transform.childCount==4 && Enumerable.Range(0,4).All(i=>
          details.transform.GetChild(i).GetComponent<Renderer>()!=null &&
          details.transform.GetChild(i).GetComponent<Collider>()==null),"notches have four real collider-free strokes");
        C(details.transform.parent!=back.transform.parent, "notch strokes are outside the navigation geometry subtree");
        var cut=details.transform.GetChild(0).GetComponent<Renderer>();
        var eye=new Vector3(-9.5f,1.65f,12.08f);
        var feet=new Vector3(-9.5f,0,12.08f);
        var p=details.transform.position;
        var realisticHit=new RaycastHit{collider=back,point=p+new Vector3(-.004f,0,0)};
        hero.transform.position=feet; camera.transform.position=eye;
        camera.transform.forward=(p-eye).normalized;
        Time.time=10; Gaze.TestMiss=.0001f; Physics.TestHit=realisticHit;
        Action FindPocket()
        {
            Action action=null;
            PrologueForestHeroWalking.OfferPocket((miss,label,act)=>
            {if (miss<Gaze.Away && label=="F — осмотреть зарубки") action=act;});
            return action;
        }
        bool ReadNote(){GUI.Labels.Clear();Call(driver,"OnGUI");
            return GUI.Labels.Any(v=>v=="Три зарубки. Нижняя обрывается у светлой жилки.");}
        var action=FindPocket();
        C(action!=null && !ReadNote(),"looking at the visible cuts alone offers an optional inspection but does not read it");
        Sinbinder.UI.Modal.Any=true;action?.Invoke();Sinbinder.UI.Modal.Any=false;
        C(!ReadNote(),"stale look result cannot open the note through a modal");
        hero.transform.position=new Vector3(-6f,0,12f);
        C(FindPocket()==null,"not offered at bypass pocket mouth");
        hero.transform.position=feet; nativeView.Switch();C(FindPocket()==null,"overhead camera cannot inspect");nativeView.Switch();
        camera.transform.forward=new Vector3(1,0,0);C(FindPocket()==null,"no offer when looking away");
        camera.transform.forward=(p-eye).normalized;
        Physics.TestHit=new RaycastHit{collider=cut.gameObject.AddComponent<Collider>(),point=p};
        C(FindPocket()==null,"a different first ray-hit hides the notches");
        Physics.TestHit=realisticHit;
        cut.enabled=false;C(FindPocket()==null,"missing visual stroke is never sold as a discovery");cut.enabled=true;
        camera.GetComponent<Camera>().cullingMask=0;C(FindPocket()==null,"culled strokes are not inspectable");camera.GetComponent<Camera>().cullingMask=-1;
        Gaze.TestMiss=Gaze.Away;C(FindPocket()==null,"native gaze arbitration can decline a merely nearby target");Gaze.TestMiss=.0001f;
        SquadRoster.PrologueForestLoadPending=true;C(FindPocket()==null,"no offer during transition");SquadRoster.PrologueForestLoadPending=false;
        Sinbinder.Dev.InputHush.Held=true;C(FindPocket()==null,"console/input ownership respected");Sinbinder.Dev.InputHush.Held=false;
        camera.transform.position=new Vector3(eye.x+.7f,eye.y,eye.z);
        C(FindPocket()==null,"detached eye cannot inspect for actor");camera.transform.position=eye;
        action=FindPocket();action?.Invoke();
        C(ReadNote() && FindPocket()==null,"selected action shows short nonmodal note and cannot repeat immediately");
        Time.time+=3.6f;C(!ReadNote() && FindPocket()!=null,"note expires and the optional action becomes available again");
        Physics.TestHit=default;Time.time=0;hero.transform.position=originalHero;camera.transform.position=originalCam;
        CheckTrailDriver(driver,hero,created);
        SquadRoster.TestHunters=Array.Empty<ForestHunterDeparture>();
        int attempts=SquadRoster.FinishAttempts;
        Input.Pressed.Add(KeyCode.Return);
        Call(driver,"Update");
        C(SquadRoster.FinishAttempts==attempts,"hero far from exit cannot trigger it");
        hero.transform.position=exit.transform.position-Vector3.up*.85f;
        Sinbinder.UI.Modal.Any=true;
        Call(driver,"Update");
        C(SquadRoster.FinishAttempts==attempts && !hero.GetComponent<PlayerWalk>().enabled,
            "modal owns Enter and blocks walking when hero stands at gate");
        Sinbinder.UI.Modal.Any=false;
        Sinbinder.Dev.CheatConsole.OwnsEscape=true;
        Call(driver,"Update");
        C(SquadRoster.FinishAttempts==attempts && !hero.GetComponent<PlayerWalk>().enabled,
            "console blocks Enter and walking");
        Sinbinder.Dev.CheatConsole.OwnsEscape=false;
        hero.IsDead=true;
        Call(driver,"Update");
        C(SquadRoster.FinishAttempts==attempts,"dead hero cannot trigger the gate");
        hero.IsDead=false;
        Call(driver,"Update");
        C(SquadRoster.FinishAttempts==attempts+1 && SceneManager.Requested=="Crypt_Entrance"
            && hero.GetComponent<PlayerWalk>().enabled && SquadRoster.Submitted==hero,
            "alive nearby hero routes through existing authenticated exit after controls are free");
        SquadRoster.PrologueForestLoadPending=false;
        hero.GetComponent<UnityEngine.AI.NavMeshAgent>().isOnNavMesh=false;
        Sinbinder.UI.Modal.Any=true;
        Call(driver,"Update");
        Sinbinder.UI.Modal.Any=false;
        C(!hero.GetComponent<PlayerWalk>().enabled && SquadRoster.FinishAttempts==attempts+1,
            "losing mesh after spawn disables walking and prevents gate trigger");
        Input.Pressed.Clear();
        SinbinderPlayer.Instance=null;
        SceneManager.Active=original;
    }

    private static IEnumerable<Cell> Neighbors(Cell c)
    {
        yield return c.Offset(1,0); yield return c.Offset(-1,0);
        yield return c.Offset(0,1); yield return c.Offset(0,-1);
    }
    private static Dictionary<Cell,int> Distances(Cell start,HashSet<Cell> walkable)
    {
        var visited=new Dictionary<Cell,int> {{start,0}};
        var queue=new Queue<Cell>();queue.Enqueue(start);
        while(queue.TryDequeue(out var cell))
            foreach(var next in Neighbors(cell))
                if(walkable.Contains(next)&&visited.TryAdd(next,visited[cell]+1))queue.Enqueue(next);
        return visited;
    }
    private static void CheckTopology()
    {
        var tiles=Layout.Floors().ToArray();
        var cells=tiles.Select(x=>x.Cell).ToHashSet();
        var walls=Layout.Walls().ToArray();
        C(tiles.Length==26 && cells.Count==26,"26 distinct walkable tiles");
        C(Distances(Layout.Entry,cells).Count==cells.Count,"entry can reach both branches, pocket and exit");
        var main=tiles.Where(t=>t.Surface==Layout.Surface.Main).Select(t=>t.Cell).ToHashSet();
        var bypass=new HashSet<Cell>(cells.Where(c=>!c.Equals(new Cell(0,6))));
        C(Distances(Layout.Entry,main)[Layout.Exit]==12,"direct road A measures 24m");
        C(Distances(Layout.Entry,bypass)[Layout.Exit]==18,"independent bypass B measures 36m");
        C(Neighbors(Layout.Fork).Count(cells.Contains)==3 &&
          Neighbors(Layout.Join).Count(cells.Contains)==3,"one obvious branch and common junction");
        var leaves=cells.Where(c=>Neighbors(c).Count(cells.Contains)==1).ToHashSet();
        C(leaves.SetEquals(new[]{Layout.Entry,Layout.Exit,Layout.PocketEnd}),"one non-through pocket, no accidental dead ends");
        int edges=cells.Sum(c=>Neighbors(c).Count(cells.Contains))/2;
        C(edges==cells.Count,"one cycle, not multiple uncontrolled shortcuts");
        C(walls.Length==52 && walls.Distinct().Count()==52 &&
          walls.All(w=>!cells.Contains(w.Cell.Offset(w.DX,w.DZ))),
          "sealed boundaries without placing a barrier across either walkable route");
    }

    private static void CheckBuilderAndExit()
    {
        var original=new Scene{handle=1,name="Original unsaved scene"};
        SceneManager.Active=original;
        var preserve=new GameObject("User's existing object");
        C(PrologueForestGreyboxBuilder.TryBuild(),"new graybox generated by editor code");
        var saved=EditorSceneManager.Saved;
        string target=PrologueForestGreyboxBuilder.AssetPath;
        C(EditorSceneManager.Mode==NewSceneMode.Additive,"uses additive editor scene");
        C(target=="Assets/Scenes/Prologue_ForestTransition.unity" &&
          EditorSceneManager.SavedPath==target && EditorSceneManager.SaveCalls==1,"saves only the expected new asset");
        C(EditorSceneManager.DirtyHandle==saved.handle && EditorSceneManager.CloseHandle==saved.handle &&
          SceneManager.Active==original && !preserve.Destroyed &&
          GameObject.Created.Count(g=>g.scene==original)==1,"original open unsaved scene is not populated, saved or closed");

        var objects=GameObject.Created.Where(o=>o.scene==saved).ToArray();
        C(objects.Count(o=>o.GetComponent<Camera>()!=null)==1,"one technical preview camera");
        C(objects.Count(o=>o.name.Contains(" tile "))==26 && objects.Count(o=>o.name.StartsWith("Rail "))==52,
            "builder realizes validated tiles and collision rails");
        C(objects.Count(o=>o.GetComponent<TextMesh>()!=null)==6,"labels distinguish entrance, routes, pocket, join, and exit");
        var exit=objects.Select(o=>o.GetComponent<PrologueForestExit>()).Single(o=>o!=null);
        var probe=objects.Select(o=>o.GetComponent<PrologueForestGreyboxProbe>()).Single(o=>o!=null);
        C(objects.All(o=>o.name!="Managers" && o.name!="Отряд"),"no standard game manager or auto-spawn root");
        C(probe.GetComponent<CharacterController>()!=null &&
            objects.Single(o=>o.name=="Preview marker mesh").GetComponent<Collider>()==null,
            "only controller collision is attached to walking marker");

        const BindingFlags Methods=BindingFlags.NonPublic|BindingFlags.Instance;
        void Tick()=>probe.GetType().GetMethod("Update",Methods).Invoke(probe,null);
        SceneManager.Closed.Remove(saved.handle);
        SceneManager.Active=saved;
        probe.GetType().GetMethod("Awake",Methods).Invoke(probe,null);
        Input.Pressed.Add(KeyCode.W);Input.Pressed.Add(KeyCode.D);Input.Pressed.Add(KeyCode.Return);
        Tick();
        C(Math.Abs(probe.GetComponent<CharacterController>().Last.sqrMagnitude-16f)<.001f,
            "normalizes diagonal walking speed");
        C(SquadRoster.FinishAttempts==0,"Enter at entry does not enter crypt or invoke the exit");
        Input.Pressed.Clear();
        probe.transform.position=exit.transform.position;
        Tick();
        C(SquadRoster.FinishAttempts==0,"no automatic transition by crossing exit marker");
        Input.Pressed.Add(KeyCode.Return);Tick();
        C(SquadRoster.FinishAttempts==0 && SceneManager.Requested==null,
            "crossing does not bypass existing direct-test story gate");
        SquadRoster.PrologueForestInTransit=true;
        Sinbinder.Dev.InputHush.Held=true;
        Tick();
        C(SquadRoster.FinishAttempts==0, "foreign input owner suppresses forest Enter");
        Sinbinder.Dev.InputHush.Held=false;
        Sinbinder.Dev.CheatConsole.OwnsEscape=true;
        Tick();
        C(SquadRoster.FinishAttempts==0, "console frame suppresses forest Enter");
        Sinbinder.Dev.CheatConsole.OwnsEscape=false;
        Tick();
        C(SquadRoster.FinishAttempts==1 && SceneManager.Requested=="Crypt_Entrance","explicit exit uses existing adapter");
        void Draw()
        {
            GUI.Labels.Clear();
            probe.GetType().GetMethod("OnGUI",Methods).Invoke(probe,null);
        }
        bool Shown(string text)=>GUI.Labels.Any(label=>label.Contains(text));
        SceneManager.Active=saved;
        SceneManager.Requested=null;
        SquadRoster.PrologueForestLoadPending=false;
        SquadRoster.RejectCryptRequest=true;
        Tick();
        Draw();
        C(Shown("Склеп не открылся") && Shown("Возврат к набегу недоступен") &&
            SceneManager.Requested==null,"failed crypt request does not start a transition");
        SaveSystem.CanRestartPart=true;
        SaveSystem.Checkpoint=new SaveGame{Scene=RaidEvent.SceneName};
        Application.MissingScenes.Add("Prologue_Camp");
        Draw();
        C(Shown("Возврат к набегу недоступен") && !Shown("Возврат начнёт набег заново"),
            "missing camp scene prevents advertising a restart");
        Application.MissingScenes.Clear();
        int restarts=0;
        SaveSystem.RequestRestart=()=>{restarts++;return false;};
        GUI.PressNextButton=true;
        Draw();
        C(restarts==1 && Shown("Возврат не начался"),"failed restart reports rejection once");
        SaveSystem.RequestRestart=()=>{restarts++;throw new UnityException();};
        GUI.PressNextButton=true;
        Draw();
        int attempts=SquadRoster.FinishAttempts;
        Tick();
        GUI.PressNextButton=true;
        Draw();
        GUI.PressNextButton=false;
        C(restarts==2 && SquadRoster.FinishAttempts==attempts && Debug.Exceptions==1 &&
            Shown("Возврат прерван") && !Shown("Склеп не открылся"),
            "interrupted restart disables both further restart and Enter");
        SquadRoster.RejectCryptRequest=false;
        SceneManager.Active=original;
        SquadRoster.PrologueForestInTransit=false;
        Input.Pressed.Clear();

        EditorApplication.isPlayingOrWillChangePlaymode=true;
        C(!PrologueForestGreyboxBuilder.TryBuild() && EditorSceneManager.NewCalls==1,"blocks build during Play Mode");
        EditorApplication.isPlayingOrWillChangePlaymode=false;
        AssetDatabase.ExistingScene=true;
        C(!PrologueForestGreyboxBuilder.TryBuild() && EditorSceneManager.NewCalls==1,"existing imported scene is never overwritten");
        AssetDatabase.ExistingScene=false;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllText(target,"Existing scene bytes");
        C(!PrologueForestGreyboxBuilder.TryBuild() && File.ReadAllText(target)=="Existing scene bytes","existing disk scene preserved verbatim");
        File.Delete(target);
        File.WriteAllText(target+".meta","Existing meta bytes");
        C(!PrologueForestGreyboxBuilder.TryBuild() &&
            File.ReadAllText(target+".meta")=="Existing meta bytes","orphaned metadata prevents an unsafe replacement");
        File.Delete(target+".meta");
        AssetDatabase.MissingMaterial=true;
        C(!PrologueForestGreyboxBuilder.TryBuild() && EditorSceneManager.NewCalls==1,"missing assets fail before opening a new scene");
        AssetDatabase.MissingMaterial=false;
        EditorSceneManager.SaveSucceeds=false;
        C(!PrologueForestGreyboxBuilder.TryBuild() && SceneManager.Active==original &&
            EditorSceneManager.CloseHandle==EditorSceneManager.Saved.handle &&
            EditorSceneManager.NewCalls==2,"save failure cleans only temporary scene, not original");
    }
#endif
}
