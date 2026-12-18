#!/usr/bin/env python3
"""Linux/Windows .NET harness for the shipped camp→raid→crypt handoff.

Compiles entire EscapeZone/SquadRoster plus real transition/spawn/capture
methods selected from the production source, with no Unity renderer/player.
Uses System.Text.Json for the fixture, not Unity's JsonUtility. Run at repo
root: python Tools/prologue/run_escape_handoff.py --dotnet dotnet
"""
import argparse
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile


ROOT = Path(__file__).resolve().parents[2]
SOURCES = ROOT / "Assets/Scripts"


def read(path):
    return (SOURCES / path).read_text(encoding="utf-8-sig")


# Spawner and director also contain hero rendering, camera, audio and
# presentation. Compile the selected actual methods verbatim, not copies.
TOKEN = re.compile(r'//[^\n]*|/\*.*?\*/|(?:\$?@?)"(?:[^"\\]|\\.)*"|[{}]', re.S)


def method(code, signature, optional=False):
    at = code.find(signature)
    if at < 0:
        if optional:
            return ""
        raise ValueError(f"Missing production method: {signature}")
    body = re.search(r"=>|\{", code[at + len(signature):])
    start = at + len(signature) + body.start()
    if body.group() == "=>":
        return code[at : code.index(";", start) + 1]
    level = 0
    for hit in TOKEN.finditer(code, start):
        if hit.group() == "{":
            level += 1
        elif hit.group() == "}":
            level -= 1
            if level == 0:
                return code[at : hit.end()]
    raise ValueError(f"Unclosed production method: {signature}")


def selected_methods(source, names):
    return "\n".join(method(source, name, optional) for name, optional in names)


def compile_fixture(where, dotnet):
    where.mkdir(parents=True, exist_ok=True)
    for path in ("Gameplay/EscapeZone.cs", "Gameplay/SquadRoster.cs",
                 "Gameplay/ExpeditionHealthRules.cs", "Core/Loc.cs"):
        shutil.copyfile(SOURCES / path, where / Path(path).name)
    for path in ("Gameplay/PrologueForestRoute.cs", "Gameplay/PrologueForestExit.cs"):
        if (SOURCES / path).is_file():
            shutil.copyfile(SOURCES / path, where / Path(path).name)
    candidate = (SOURCES / "Gameplay/PrologueForestExit.cs").is_file()
    for name in ("EscapeHandoffStubs.cs", "EscapeHandoffChecks.cs"):
        shutil.copyfile(Path(__file__).with_name(name), where / name)
    # The exact project tree does not have a root NuGet.Config. This suite
    # needs no external packages; give its temporary project its own config.
    where.joinpath("NuGet.Config").write_text(
        "<configuration><packageSources><clear /></packageSources></configuration>\n",
        encoding="utf-8",
    )

    spawner = read("Gameplay/PrologueCampSpawner.cs")
    director = read("Gameplay/PrologueDirector.cs")
    save = read("Core/SaveSystem.cs")
    save_dto = read("Core/SaveGame.cs")
    model_flag = next((x.strip() for x in save_dto.splitlines()
                       if x.strip() == "public bool PrologueEscapeRecorded;"), "")
    snapshot_flag = next((x.strip() for x in save.splitlines()
                          if x.strip().startswith("save.PrologueEscapeRecorded = ")), "")
    restore_flag = next((x.strip() for x in save.splitlines()
                         if x.strip().startswith("SquadRoster.RestorePrologueEscape(save.")), "")
    arrival = method(save, "private static void Arrived(")
    apply_hero = method(save, "public static void ApplyHeroHealth()")
    checkpoint = method(save, "private static void MarkCheckpoint(")
    capture = method(save, "public static SaveGame Snapshot()")
    write = method(save, "public static bool Write(")
    write_guard = write[write.index("if (save == null"):write.index("return false;")+len("return false;")]
    forest_const = next(x.strip() for x in save.splitlines() if "private const string TestForestScene =" in x)
    forest_check = method(save, "private static bool IsTestForestScene(")
    if candidate:
        assert "if (!SquadRoster.PrologueForestInTransit) MarkCheckpoint(" in arrival
        assert "SquadRoster.RestorePrologueEscape(save.Scene" in save
    if model_flag:
        # The runtime gate must precede the checkpoint and spawner Start.
        assert arrival.index("CompletePrologueEscapeArrival") < arrival.index("MarkCheckpoint(scene.name")
        assert "SaveSystem.ReturnTo(save)" in read("UI/StartPanel.cs")
        assert "SquadRoster.RestorePrologueEscape" in save
    where.joinpath("PrologueRoutes.cs").write_text(
        """
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using Sinbinder.Core;
using Sinbinder.Gameplay;
using Sinbinder.Crypt;

namespace Sinbinder.Gameplay
{
    public class PrologueCampSpawner : MonoBehaviour
    {
        private bool _carryOver = true;
        private bool _escapeHandoffStaged;
        private RelationshipSystem _relSystem;
        public List<string> Spawned = new();
        public bool HeroSpawned;
        private IEnumerable<SquadRoster.Member> Canon() =>
            new [] { new SquadRoster.Member{ Name="Starting fixture", WarriorId="fixture-canon" } };
        private void Banner() {}
        private int PlaceInCircle(int i,int total)=>i;
        public Dictionary<string,Warrior> Bodies = new();
        private Warrior SpawnMember(SquadRoster.Member m,int where,Vector3 look,bool restoreHealth)
        {
            Spawned.Add(m.WarriorId);
            var w = new Warrior { Id=m.WarriorId };
            if (restoreHealth) w.SetHealthFraction(ExpeditionHealthRules.RestoreFraction(m.HealthFraction));
            Bodies[m.WarriorId]=w;
            return w;
        }
        private void SpawnPlayer()=>HeroSpawned=true;
""" + selected_methods(spawner, [
    ("void OnDestroy()", False), ("internal void StageEscape(", True),
    ("public void SpawnCamp()", False),
]) + """
    }
    public class PrologueDirector : MonoBehaviour
    {
        private bool _leaving;
        private float _delaySeconds = 4f;
        private string _nextScene = "Crypt_Entrance";
        private float _endsAfterSeconds = 0f;
""" + selected_methods(director, [
    ("public void LeaveNow(", False), ("internal void LeaveAfterEscape(", True),
    ("private void Leave(", False), ("private IEnumerator LeaveRoutine(", False),
]) + """
    }
}
namespace Sinbinder.Core
{
    public class SaveGame
    {
        public class SavedMember
        {
            public string WarriorId,Name;
            public bool IsAway;
            public float HealthFraction;
        }
        public string Scene, Label;
        public object RatBanner;
        public float HeroHealth;
        public object RaidPay; // optional fixture field for stacking the raid wages patch
        public List<SavedMember> Squad = new();
        internal bool OpensCryptSandbox;
""" + model_flag + """
    }
    public static class SaveSystem
    {
        public static bool Arriving;
        public static float HeroHealthOnArrival;
        public static string StagedScene;
        public static string Here => string.IsNullOrEmpty(StagedScene)
            ? SceneManager.GetActiveScene().name : StagedScene;
        public static int RestoreCalls;
        public static string LastRestoredOnScene;
        private static IEnumerable<Warrior> LivingSquadIn(Scene scene) =>
            Object.FindObjectsByType<Warrior>(FindObjectsSortMode.None)
                  .Where(w=>w.gameObject.scene==scene && w.Soul!=null && !w.IsDead &&
                            w.Team==Team.Player && !(w is SinbinderPlayer));
        private static string _unfold;
        private static (SaveGame Save, HashSet<string> EmotionOwners)? _saveOnArrival;
""" + forest_const + "\n" + forest_check + """
        public static SaveGame Checkpoint { get; private set; }
        public static void TestCheckpoint(string part) => MarkCheckpoint(part, SceneManager.Active, false);
        private static SaveGame Snapshot(Scene scene, bool captureLiveEquipment) => TestSnapshot(scene.name);
        private static string Label(SaveGame _) => "";
        private static void RestoreSouls(SaveGame save, Scene scene)
            => LastRestoredOnScene = scene.name;
        private static bool WorkshopRecruitsChanged(SaveGame save) => false;
        private static bool CapturedBodiesMatch(SaveGame save, IEnumerable<Warrior> living) => true;
        private static HashSet<string> EmotionOwners() => new();
        private static bool ValidateRestore(SaveGame save, bool keepScene) => save != null;
        private static void RestoreValidated(SaveGame save, bool keepScene) => Restore(save, keepScene);
        private static bool Restore(SaveGame save, bool keepScene=true)
        {
            RestoreCalls++;
            TestRestore(save);
            return true;
        }
        private static void RestoreMemories(SaveGame save, object x, object y, bool resetAll) {}
        private static void RestoreEmotions(SaveGame save, HashSet<string> owners) {}
        public static void TestArrive(Scene scene, LoadSceneMode mode = LoadSceneMode.Single) => Arrived(scene, mode);
        public static bool TestWrite(SaveGame save)
        {
""" + write_guard + """
            return true;
        }
""" + arrival + "\n" + checkpoint + "\n" + capture + "\n" + apply_hero + """
        public static SaveGame TestSnapshot(string destination)
        {
            var save = new SaveGame{ Scene=destination, HeroHealth=HeroHealthOnArrival };
            foreach(var m in SquadRoster.Members)save.Squad.Add(new SaveGame.SavedMember
                   {WarriorId=m.WarriorId, Name=m.Name, IsAway=m.IsAway, HealthFraction=m.HealthFraction});
""" + snapshot_flag + """
            return save;
        }
        public static void TestRestore(SaveGame save)
        {
            HeroHealthOnArrival=save.HeroHealth;
            SquadRoster.Set(save.Squad.Select(m=>new SquadRoster.Member
                {WarriorId=m.WarriorId,Name=m.Name,IsAway=m.IsAway,HealthFraction=m.HealthFraction}));
""" + restore_flag + """
        }
        public static bool TestRequiresCryptRebuild(SaveGame save) => CryptSquadChanged(save);
""" + selected_methods(save, [
    ("public static bool ReturnTo(", False),
    ("private static bool ReturnTo(", True),
    ("public static bool CanRestartPart", False),
    ("public static bool RestartPart(", False),
    ("private static bool CryptSquadChanged(", False),
    ("internal static bool CryptSquadMatches(", False),
]) + """
    }
}
""", encoding="utf-8")
    where.joinpath("EscapeHandoff.csproj").write_text(
        """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>
        <OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework>
        <DefineConstants>""" + ("FOREST_TRANSIT" if candidate else "") + """</DefineConstants>
        <Nullable>disable</Nullable><ImplicitUsings>disable</ImplicitUsings>
        <NoWarn>$(NoWarn);CS0169;CS0649;CS0067</NoWarn>
        </PropertyGroup></Project>""",
        encoding="utf-8",
    )
    env = os.environ.copy()
    env.setdefault("DOTNET_CLI_HOME", str(where / ".sdk"))
    env.setdefault("DOTNET_CLI_TELEMETRY_OPTOUT", "1")
    return subprocess.call(
        [dotnet, "run", "--project", str(where / "EscapeHandoff.csproj"), "--", "-big-demo-forest"],
        env=env, cwd=where,
    )


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--dotnet", default="dotnet")
    parser.add_argument("--build-dir", type=Path)
    options = parser.parse_args()
    if options.build_dir is not None:
        raise SystemExit(compile_fixture(options.build_dir.resolve(), options.dotnet))
    with tempfile.TemporaryDirectory() as scratch:
        raise SystemExit(compile_fixture(Path(scratch), options.dotnet))
