using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using Sinbinder.Gameplay;
using Sinbinder.Utilets;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using Layout = Sinbinder.Utilets.PrologueForestGreyboxLayout;
using Recipe = Sinbinder.Utilets.PrologueForestDevBuild;
using Generator = Sinbinder.Utilets.PrologueForestGreyboxBuilder;

internal static class Program
{
    private const string Optional = "Assets/Scenes/Tug/Tug_2.unity";
    private static readonly string[] Materials =
    {
        "Assets/Materials/PavingStones127.mat", "Assets/Materials/Gravel043.mat", "Assets/Materials/Rock022.mat"
    };
    private static int _ok, _bad;
    private static Scene _prior;
    private static GameObject _root, _geometry, _notches;
    private static readonly List<ForestTrailGround> Grounds = new();
    private static readonly List<Renderer> Scuffs = new();
    private static BoxCollider _back;
    private static PrologueForestHeroWalking _hero;
    private static Camera _cam;
    private static NavMeshSurface _surface;
    private static StandaloneInputModule _input;
    private static readonly string[] Cmd = { "Unity.exe", Recipe.Flag };
    private static void Expect(string label, Func<bool> f)
    {
        try
        {
            Reset();
            if (!f()) throw new Exception("condition false; editor last message: " + Debug.Last);
            _ok++;
        }
        catch (Exception e)
        {
            _bad++;
            Console.Error.WriteLine(label + ": " + e.Message);
        }
    }
    private static EditorBuildSettingsScene On(string p) => new(p, true);
    private static void Reset()
    {
        if (Directory.Exists(Recipe.Output)) Directory.Delete(Recipe.Output, true);
        if (File.Exists(Recipe.Output)) File.Delete(Recipe.Output);
        EditorBuildSettings.scenes = new[] { On(Recipe.Camp), On(Recipe.Crypt), On(Optional),
            new EditorBuildSettingsScene("ignore", false), On(Recipe.Dream) };
        EditorBuildSettings.Writes = 0;
        AssetDatabase.Library.Clear();
        foreach (var p in EditorBuildSettings.scenes.Where(s => s.enabled))
            AssetDatabase.Library[p.path] = new SceneAsset();
        foreach (var p in Materials) AssetDatabase.Library[p] = new Material();
        AssetDatabase.Dependencies = Materials;
        Generator.Generates = 0;
        Generator.AllowNew = true;
        Generator.UseHero = false;
        EditorApplication.isPlayingOrWillChangePlaymode = EditorApplication.isCompiling = false;
        BuildPipeline.isBuildingPlayer = false;
        BuildPipeline.Next = new BuildReport();
        BuildPipeline.Seen = null;
        EditorSceneManager.Opens = EditorSceneManager.Closes = 0;
        _prior = new Scene(new SceneData { Path = "original", Dirty = true });
        SceneManager.Open.Clear();
        SceneManager.Open[_prior.Value.Path] = _prior;
        SceneManager.Active = _prior;
        _root = new();
        _hero = _root.Add(new PrologueForestHeroWalking());
        _hero.Exit = _root.Add(new PrologueForestExit());
        _root.tag = "MainCamera";
        _hero.Eye = _cam = _root.Add(new Camera());
        _root.Add(new AudioListener());
        _root.Add(new EventSystem());
        _input = _root.Add(new StandaloneInputModule());
        _geometry = _root.Child();
        _geometry.Add(new GroundNavMesh());
        _surface = _geometry.Add(new NavMeshSurface { collectObjects = CollectObjects.Children });
        Grounds.Clear();
        Scuffs.Clear();
        foreach (var f in Layout.Floors().Where(f => f.Surface == Layout.Surface.Main && f.Cell.X == Layout.Entry.X
            && f.Cell.Z > Layout.Fork.Z && f.Cell.Z < Layout.Join.Z))
        {
            var floor = _geometry.Child();
            float x = f.Cell.X * Layout.TileSize, z = f.Cell.Z * Layout.TileSize;
            floor.transform.position = new Vector3(x, -.15f, z);
            floor.Add(new BoxCollider());
            var mark = _root.Child();
            mark.transform.position = new Vector3(x, .006f, z);
            var scuff = mark.Add(new Renderer { enabled = false, sharedMaterial = new Material() });
            Scuffs.Add(scuff);
            Grounds.Add(floor.Add(new ForestTrailGround { X = f.Cell.X, Z = f.Cell.Z, Scuff = scuff }));
        }
        var west = _geometry.Child();
        west.transform.position = new Vector3((Layout.PocketEnd.X - .5f) * Layout.TileSize, .85f,
                                             Layout.PocketEnd.Z * Layout.TileSize);
        _hero.PocketBack = _back = west.Add(new BoxCollider());
        _notches = _root.Child();
        _notches.transform.position = west.transform.position + new Vector3(.084f, -.13f, .26f);
        _hero.PocketDetail = _notches.transform;
        for (int i = 0; i < 4; i++) _notches.Child().Add(new Renderer { sharedMaterial = new Material() });
        EditorSceneManager.Disk = new SceneData { Path = Recipe.Forest, Roots = new[] { _root } };
        _root.AssignScene(new Scene(EditorSceneManager.Disk));
    }
    private static void Import() => AssetDatabase.Library[Recipe.Forest] = new SceneAsset();
    private static bool Run() => Recipe.TryBuild(Cmd);
    private static bool Closed() => EditorSceneManager.Opens == 1 && EditorSceneManager.Closes == 1 &&
        SceneManager.Active == _prior && SceneManager.GetSceneByPath(Recipe.Forest).IsValid() == false && _prior.isDirty;
    private static bool NoBuild() => BuildPipeline.Seen == null && !Directory.Exists(Recipe.Output);

    private static int Main()
    {
        string priorDir = Environment.CurrentDirectory;
        string scratch = Directory.CreateTempSubdirectory("sinbinder-build-fixture-").FullName;
        try
        {
            Environment.CurrentDirectory = scratch;
            Expect("new Hero scene compiled as dev only and normal options unmodified", () =>
            {
                var stock = EditorBuildSettings.scenes;
                bool ok = Run();
                return ok && Generator.Generates == 1 && Generator.UseHero && Closed() &&
                    EditorBuildSettings.Writes == 0 && ReferenceEquals(stock, EditorBuildSettings.scenes) &&
                    BuildPipeline.Seen.options == BuildOptions.Development &&
                    BuildPipeline.Seen.target == BuildTarget.StandaloneWindows64 &&
                    BuildPipeline.Seen.locationPathName == Recipe.Executable &&
                    BuildPipeline.Seen.scenes.SequenceEqual(new[] { Recipe.Camp, Recipe.Crypt, Optional, Recipe.Dream, Recipe.Forest }) &&
                    Debug.Last.Contains(Recipe.Executable + " " + Recipe.Flag);
            });
            Expect("flag required before generating anything", () =>
                !Recipe.TryBuild(new[] { "Unity.exe", Recipe.Flag.ToUpperInvariant() }) && NoBuild() && Generator.Generates == 0);
            Expect("play mode rejected", () => { EditorApplication.isPlayingOrWillChangePlaymode = true; return !Run() && NoBuild() && Generator.Generates == 0; });
            Expect("compiling rejected", () => { EditorApplication.isCompiling = true; return !Run() && NoBuild() && Generator.Generates == 0; });
            Expect("building rejected", () => { BuildPipeline.isBuildingPlayer = true; return !Run() && NoBuild() && Generator.Generates == 0; });
            Expect("existing output directory preserved", () =>
            {
                Directory.CreateDirectory(Recipe.Output);
                File.WriteAllText(Recipe.Executable, "old");
                return !Run() && File.ReadAllText(Recipe.Executable) == "old" && Generator.Generates == 0 && BuildPipeline.Seen == null;
            });
            Expect("wrong boot scene rejected", () =>
            {
                EditorBuildSettings.scenes = new[] { On(Recipe.Dream), On(Recipe.Camp), On(Recipe.Crypt) };
                return !Run() && NoBuild() && Generator.Generates == 0;
            });
            Expect("missing Dream rejects", () =>
            {
                EditorBuildSettings.scenes = new[] { On(Recipe.Camp), On(Recipe.Crypt) };
                return !Run() && NoBuild() && Generator.Generates == 0;
            });
            Expect("missing Crypt rejects", () =>
            {
                EditorBuildSettings.scenes = new[] { On(Recipe.Camp), On(Recipe.Dream) };
                return !Run() && NoBuild() && Generator.Generates == 0;
            });
            Expect("unimported non-forest selection rejects before writing", () =>
            {
                AssetDatabase.Library.Remove(Optional);
                return !Run() && NoBuild() && Generator.Generates == 0;
            });
            Expect("forgotten or pre-existing sidecar refusal honored", () =>
            {
                Generator.AllowNew = false;
                return !Run() && NoBuild() && Generator.Generates == 1 && EditorSceneManager.Opens == 0;
            });
            Expect("imported hero scene reused without rewriting it", () => { Import(); return Run() && Generator.Generates == 0 && Closed(); });
            Expect("loaded dirty forest not silently built or closed", () =>
            {
                Import(); EditorSceneManager.Disk.Dirty = true;
                var opened = new Scene(EditorSceneManager.Disk);
                SceneManager.Open[Recipe.Forest] = opened;
                return !Run() && NoBuild() && EditorSceneManager.Opens == 0 && EditorSceneManager.Closes == 0 &&
                    SceneManager.GetSceneByPath(Recipe.Forest) == opened;
            });
            Expect("serialized active edit-mode Forest is accepted before OnEnable", () =>
            {
                Import();
                foreach (var component in _root.GetComponentsInChildren<Behaviour>(true))
                    component.OnEnableCalled = false;
                return !_hero.isActiveAndEnabled && _hero.enabled && _hero.gameObject.activeInHierarchy &&
                    Run() && Closed();
            });
            Expect("disabled serialized hero is still rejected in edit mode", () =>
            {
                Import(); _hero.enabled = false; _hero.OnEnableCalled = false;
                return !Run() && NoBuild() && Closed();
            });
            Expect("disabled serialized ground is still rejected in edit mode", () =>
            {
                Import(); Grounds[2].enabled = false; Grounds[2].OnEnableCalled = false;
                return !Run() && NoBuild() && Closed();
            });
            Expect("inactive ancestor still rejects otherwise enabled nav", () =>
            {
                Import(); _geometry.activeSelf = false;
                return _surface.enabled && !_surface.gameObject.activeInHierarchy && !Run() && NoBuild() && Closed();
            });
            Expect("loaded clean forest not removed", () =>
            {
                Import(); var opened = new Scene(EditorSceneManager.Disk);
                SceneManager.Open[Recipe.Forest] = opened;
                return Run() && SceneManager.GetSceneByPath(Recipe.Forest) == opened && EditorSceneManager.Opens == 0 &&
                    EditorSceneManager.Closes == 0 && SceneManager.Active == _prior;
            });
            Expect("capsule rejects even if hero also exists", () =>
            { Import(); _root.Add(new PrologueForestGreyboxProbe()); return !Run() && NoBuild() && Closed(); });
            Expect("duplicate hero rejects", () =>
            { Import(); _root.Add(new PrologueForestHeroWalking()); return !Run() && NoBuild() && Closed(); });
            Expect("wrong camera wire rejects", () =>
            { Import(); _hero.Eye = new Camera(); return !Run() && NoBuild() && Closed(); });
            Expect("wrong exit wire rejects", () =>
            { Import(); _hero.Exit = new PrologueForestExit(); return !Run() && NoBuild() && Closed(); });
            Expect("untagged camera rejected", () =>
            { Import(); _cam.gameObject.tag = "Untagged"; return !Run() && NoBuild() && Closed(); });
            Expect("premature RTS camera rejects",
                () => { Import(); _root.Add(new RTS_Camera()); return !Run() && NoBuild() && Closed(); });
            Expect("inactive NavMesh surface rejects",
                () => { Import(); _surface.enabled = false; return !Run() && NoBuild() && Closed(); });
            Expect("inactive legacy input rejects", () =>
            { Import(); _input.enabled = false; return !Run() && NoBuild() && Closed(); });
            Expect("nav collects only scene geometry children", () =>
            { Import(); _surface.collectObjects = CollectObjects.All; return !Run() && NoBuild() && Closed(); });
            Expect("missing required material direct dependency rejects", () =>
            { Import(); AssetDatabase.Dependencies = Materials.Skip(1).ToArray(); return !Run() && NoBuild() && Closed(); });
            Expect("missing imported material rejects", () =>
            { Import(); AssetDatabase.Library.Remove(Materials[2]); return !Run() && NoBuild() && Closed(); });
            Expect("current authoring has all five distinct ground/scuff wires", () =>
                Grounds.Count == 5 && Grounds.Select(g => (g.X, g.Z)).Distinct().Count() == 5 &&
                Scuffs.Count == 5 && Run() && Closed());
            Expect("old hero scene without trail components refuses without generating", () =>
            {
                Import();
                foreach (var ground in Grounds) ground.gameObject.components.Remove(ground);
                return !Run() && NoBuild() && Generator.Generates == 0 && Closed();
            });
            Expect("one missing ground tile refuses", () =>
            { Import(); Grounds[2].gameObject.components.Remove(Grounds[2]); return !Run() && NoBuild() && Closed(); });
            Expect("ground tile roster duplicate refuses", () =>
            { Import(); Grounds[1].Z = Grounds[0].Z; return !Run() && NoBuild() && Closed(); });
            Expect("traversal to B cannot masquerade as an authored A tile", () =>
            { Import(); Grounds[0].X = -3; return !Run() && NoBuild() && Closed(); });
            Expect("ground component must be on expected floor transform", () =>
            { Import(); Grounds[2].transform.position += new Vector3(0f, 0f, 2f); return !Run() && NoBuild() && Closed(); });
            Expect("ground must be on a solid collider", () =>
            { Import(); Grounds[2].GetComponent<BoxCollider>().isTrigger = true; return !Run() && NoBuild() && Closed(); });
            Expect("exact serialized missing scuff refuses", () =>
            { Import(); Grounds[2].Scuff = null; return !Run() && NoBuild() && Closed(); });
            Expect("scuff renderer cannot be reused", () =>
            { Import(); Grounds[2].Scuff = Scuffs[1]; return !Run() && NoBuild() && Closed(); });
            Expect("scuff starts unseen", () =>
            { Import(); Scuffs[2].enabled = true; return !Run() && NoBuild() && Closed(); });
            Expect("scuff cannot be smuggled into the bake hierarchy", () =>
            { Import(); Scuffs[2].transform.parent = _geometry.transform; return !Run() && NoBuild() && Closed(); });
            Expect("scuff cannot carry a collider", () =>
            { Import(); Scuffs[2].gameObject.Add(new BoxCollider()); return !Run() && NoBuild() && Closed(); });
            Expect("scuff cannot cross to another scene", () =>
            { Import(); Scuffs[2].gameObject.AssignScene(_prior); return !Run() && NoBuild() && Closed(); });
            Expect("old hero scene without pocket references refuses without generating", () =>
            {
                Import(); _hero.PocketBack = _hero.PocketDetail = null;
                return !Run() && NoBuild() && Generator.Generates == 0 && Closed();
            });
            Expect("pocket wall reference must be exact, not another valid floor", () =>
            { Import(); _hero.PocketBack = Grounds[0].GetComponent<BoxCollider>(); return !Run() && NoBuild() && Closed(); });
            Expect("pocket wall must be raycast-visible", () =>
            { Import(); _back.gameObject.layer = 2; return !Run() && NoBuild() && Closed(); });
            Expect("pocket needs current notch layout, not just a named prop", () =>
            { Import(); _notches.transform.position += new Vector3(.1f, 0f, 0f); return !Run() && NoBuild() && Closed(); });
            Expect("pocket notch count validated", () =>
            { Import(); _notches.children.RemoveAt(0); return !Run() && NoBuild() && Closed(); });
            Expect("pocket notch camera layer validated", () =>
            { Import(); _notches.children[0].layer = 6; _cam.cullingMask = 1; return !Run() && NoBuild() && Closed(); });
            Expect("pocket detail has no collision", () =>
            { Import(); _notches.children[0].Add(new BoxCollider()); return !Run() && NoBuild() && Closed(); });
            Expect("pocket can be rejected without generating from already-open clean scene", () =>
            {
                Import();
                var opened = new Scene(EditorSceneManager.Disk);
                SceneManager.Open[Recipe.Forest] = opened;
                _hero.PocketDetail = null;
                return !Run() && NoBuild() && Generator.Generates == 0 &&
                    EditorSceneManager.Opens == 0 && EditorSceneManager.Closes == 0 &&
                    SceneManager.GetSceneByPath(Recipe.Forest) == opened;
            });
            Expect("development build failure not claimed", () =>
            {
                BuildPipeline.Next.summary.result = BuildResult.Failed;
                return !Run() && BuildPipeline.Seen != null && !Debug.Last.Contains(Recipe.Executable + " " + Recipe.Flag);
            });
            Expect("enabled Forest accepted once, never duplicated", () => Recipe.TryPlan(
                new[] { On(Recipe.Camp), On(Recipe.Crypt), On(Recipe.Forest), On(Recipe.Dream) }, out var plan) &&
                plan.Count(p => p == Recipe.Forest) == 1);
            Expect("disabled Forest added for QA only", () => Recipe.TryPlan(
                new[] { On(Recipe.Camp), On(Recipe.Crypt), new EditorBuildSettingsScene(Recipe.Forest, false), On(Recipe.Dream) }, out var plan) &&
                plan.Last() == Recipe.Forest && plan.Count(p => p == Recipe.Forest) == 1);
            Expect("duplicate scene path rejected independent of casing", () => !Recipe.TryPlan(
                new[] { On(Recipe.Camp), On(Recipe.Crypt), On(Recipe.Dream), On(Recipe.Camp.ToUpperInvariant()) }, out _));
            Expect("foreign-cased Forest rejected", () => !Recipe.TryPlan(
                new[] { On(Recipe.Camp), On(Recipe.Crypt), On(Recipe.Dream), On(Recipe.Forest.ToUpperInvariant()) }, out _));
        }
        finally
        {
            Environment.CurrentDirectory = priorDir;
            Directory.Delete(scratch, true);
        }
        Console.WriteLine($"Forest development build entry: {_ok}/{_ok + _bad}; failures={_bad}");
        return _bad == 0 ? 0 : 1;
    }
}
