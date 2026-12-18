// Runs the real stage constructor, identity lookup, and chronological Show path.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Sinbinder.Core;
using Sinbinder.Gameplay;
using Sinbinder.UI;
using UnityEngine;

static class Program
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    const string Raw = "Карган Старый Ворон";
    const string English = "Kargan Old Raven";
    static int checks, bad;
    static void Check(bool ok,string description)
    {
        checks++;
        if (!ok) { bad++; Console.WriteLine("FAIL " + description); }
    }
    static object Figure(ExpeditionReplayStage3D stage,string id,string name,bool roster=false)
    {
        var method = (!roster ? typeof(ExpeditionReplayStage3D).GetMethod("FindCombatant",Private) : null)
                     ?? typeof(ExpeditionReplayStage3D).GetMethod("Find",Private);
        return method.Invoke(stage,new object[]{id,name});
    }
    static object Attr(object figure,string field) => figure?.GetType().GetField(field)?.GetValue(figure);
    static bool Friendly(object figure) => Attr(figure,"Friendly") is true;
    static bool Hidden(object figure) => Attr(figure,"Root") is GameObject go && !go.activeSelf;
    static bool Fallen(object figure) => Attr(figure,"Fallen") is true;
    static bool Red(object figure)
    {
        if (Attr(figure,"Body") is not Transform body) return false;
        var color = body.owner.GetComponent<Renderer>().Tint;
        return color.r > color.g + 0.1f && color.r > color.b + 0.1f;
    }
    static int Figures(ExpeditionReplayStage3D stage) =>
        ((IEnumerable)typeof(ExpeditionReplayStage3D).GetField("_all",Private).GetValue(stage)).Cast<object>().Count();
    static ExpeditionReplayData Start(string roster)
    {
        var r=new ExpeditionReplayData("Salt",roster,new[]{roster});
        r.Append(ExpeditionReplayKind.Departure,roster,"Depart");
        return r;
    }
    static void Attack(ExpeditionReplayData r,string actorId,string label,string targetId,string target,bool kills=false)
        => r.Append(ExpeditionReplayKind.CombatAction,label,"Recorded attack",targetId,
                    damage:7f,round:1,targetName:target,hasOutcome:true,resolved:true,targetKilled:kills,
                    actorId:actorId,actionCode:"Attack");
    static void AddCombatant(ExpeditionReplayData data,string id,string name,bool friendly)
    {
        var field=typeof(ExpeditionReplayData).GetField("Combatants");
        if (field==null) return; // allow unmodified PR to execute the same red harness
        var list=(IList)field.GetValue(data);
        var type=field.FieldType.GetGenericArguments()[0];
        var item=Activator.CreateInstance(type);
        type.GetField("Id").SetValue(item,id);
        type.GetField("Name").SetValue(item,name);
        type.GetField("OriginalParty").SetValue(item,friendly);
        list.Add(item);
    }
    static void HomecomingBoundaries()
    {
        const string scout = "Дозорный", leader = "Старший", dead = "Павший", missing = "Без вести";
        var r = new ExpeditionReplayData("Salt", leader, new[] { scout, leader, dead, missing });
        AddCombatant(r, "scout", scout, true);
        AddCombatant(r, "leader", leader, true);
        AddCombatant(r, "dead", dead, true);
        AddCombatant(r, "missing", missing, true);
        AddCombatant(r, "guard", scout, false); // A different ID, even with the same label.
        RecordedExpeditionMember Row(string name, string person, RecordedExpeditionReturn outcome) =>
            new() { RosterName = name, PersonId = person, Outcome = outcome };
        var scoutRow = Row(scout, "person-scout", RecordedExpeditionReturn.Returned);
        var leaderRow = Row(leader, "person-leader", RecordedExpeditionReturn.Returned);
        var deadRow = Row(dead, "person-dead", RecordedExpeditionReturn.DidNotReturn);
        var missingRow = Row(missing, "person-missing", RecordedExpeditionReturn.Unknown);
        r.Crew.AddRange(new[] { scoutRow, leaderRow, deadRow, missingRow });
        void Flee(string id, string name, bool resolved) =>
            r.Append(ExpeditionReplayKind.CombatAction, name, "Recorded withdrawal", actorId: id,
                     hasOutcome: true, resolved: resolved, actionCode: "Flee");
        r.Append(ExpeditionReplayKind.Departure, leader, "Depart");
        Flee("scout", scout, true);
        Flee("leader", leader, false);
        Attack(r, "guard", scout, "dead", dead, true);
        Flee("missing", missing, true);
        Flee("guard", scout, true);
        r.Append(ExpeditionReplayKind.Loot, "", "Loot");
        r.Append(ExpeditionReplayKind.Return, "", "Home");

        var options = new JsonSerializerOptions { IncludeFields = true };
        string facts = JsonSerializer.Serialize(r, options);
        using (var stage = new ExpeditionReplayStage3D(r))
        {
            var a = Figure(stage, "scout", scout);
            var b = Figure(stage, "leader", leader);
            var c = Figure(stage, "dead", dead);
            var d = Figure(stage, "missing", missing);
            var e = Figure(stage, "guard", scout);
            Check(Figures(stage) == 5 && Friendly(a) && Red(e) && !ReferenceEquals(a, e),
                "homecoming retains both original sides for equal labels");
            stage.Show(1, 0.5f);
            Check(a != null && !Hidden(a), "a successful flee is visible during its own action");
            stage.Show(2, 0.5f);
            Check(Hidden(a) && b != null && !Hidden(b), "an executed flight disappears on the next event");
            stage.Show(6, 0.5f);
            Check(Hidden(a) && Hidden(e) && !Hidden(b), "loot does not return a deserter, and failed flight never hides an actor");
            stage.Show(7, 0.5f);
            Check(!Hidden(a) && Hidden(e), "only the confirmed same-name ally reappears at return");
            Check(Hidden(d) && !Hidden(b), "unconfirmed departure remains absent and failed flight remains present");
            Check(Fallen(c), "the killed actor remains fallen at return");
            stage.Show(6, 0.5f);
            Check(Hidden(a) && Hidden(e), "backward seek restores both actual withdrawals");
            stage.Show(7, 0.5f);
            Check(!Hidden(a) && Hidden(e), "seeking return again gives the same selective result");
        }
        Check(facts == JsonSerializer.Serialize(r, options), "viewing never mutates the factual replay");

        void VerifyRows(List<RecordedExpeditionMember> rows, string label, bool fallen = false)
        {
            r.Crew = rows;
            using var stage = new ExpeditionReplayStage3D(r);
            stage.Show(7, 0.5f);
            Check(fallen ? Fallen(Figure(stage, "dead", dead)) : Hidden(Figure(stage, "scout", scout)), label);
        }
        VerifyRows(new() { Row(dead, "person-dead", RecordedExpeditionReturn.Returned) },
            "even a contradictory Returned row cannot clear a known death", fallen: true);
        VerifyRows(null, "an old archive without crew does not invent a returned survivor");
        VerifyRows(new() { Row(scout, "", RecordedExpeditionReturn.Returned) },
            "a blank persistent identity is not evidence of a return");
        VerifyRows(new() { scoutRow, Row(leader, scoutRow.PersonId, RecordedExpeditionReturn.Returned) },
            "duplicate persistent identity is not proof that the scout returned");
        VerifyRows(new() { Row(scout, scoutRow.PersonId, RecordedExpeditionReturn.DidNotReturn) },
            "an identity with an explicit did-not-return outcome remains absent");
    }

    static int Main(string[] args)
    {
        string en=File.ReadAllText("Assets/Resources/Lang/en.txt");
        Resources.English = new TextAsset { text=en };
        Loc.Use("en",en);
        Check(Loc.Name(Raw)==English,"test uses the actual release translation");
        string capturedLabel=Loc.Name(Raw);
        var mixed=Start(Raw);
        Attack(mixed,"ally",capturedLabel,"guard","Чужой 1");
        Attack(mixed,"guard",Loc.Name("Чужой 1"),"ally",Raw,true);
        mixed.Append(ExpeditionReplayKind.Return,Raw,"Return");

        foreach(string viewing in new[]{"en","ru"})
        {
            Loc.Use(viewing,viewing=="en" ? en : null);
            using var stage=new ExpeditionReplayStage3D(mixed);
            object actor=Figure(stage,"ally",capturedLabel);
            object rawTarget=Figure(stage,"ally",Raw);
            object crew=Figure(stage,"",Raw,roster:true);
            Check(Figures(stage)==2,"["+viewing+"] one ally and one guard, not a false extra enemy");
            Check(actor!=null && Friendly(actor) && ReferenceEquals(actor,rawTarget) && ReferenceEquals(actor,crew),
                  "["+viewing+"] first English actor and later canonical target share the allied figure");
            stage.Show(mixed.Frames.Count-1,0.5f);
            Check(Fallen(crew) && !Fallen(Figure(stage,"guard","Чужой 1")),
                  "["+viewing+"] recorded hit marks the real ally, not a duplicate or the attacker");
        }

        // A historical English actor who was never a target still matches the
        // supplied English catalog when the viewing language is Russian.
        var neverTargeted=Start(Raw);
        Attack(neverTargeted,"ally",capturedLabel,"guard","Чужой 1");
        using (var stage=new ExpeditionReplayStage3D(neverTargeted))
            Check(Figures(stage)==2 && Friendly(Figure(stage,"ally",capturedLabel)),
                  "English-only legacy actor still joins the Russian roster");

        // Original Russian recordings with only a guard actor and an ally
        // target still show the guard on the hostile side.
        var russian=Start(Raw);
        Attack(russian,"guard","Чужой 1","ally",Raw);
        using (var stage=new ExpeditionReplayStage3D(russian))
            Check(Friendly(Figure(stage,"ally",Raw)) && Red(Figure(stage,"guard","Чужой 1")),
                  "Russian actor-only guard remains red when all allies are identified");

        var oldest=Start("Вейн");
        Attack(oldest,"","Вейн","","Чужой 1");
        using (var stage=new ExpeditionReplayStage3D(oldest))
            Check(Figures(stage)==2 && Friendly(Figure(stage,"","Вейн")) && Red(Figure(stage,"","Чужой 1")),
                  "pre-ID Russian replay still displays its unambiguous target and both sides");

        var both=Start("Вейн");
        Attack(both,"a","Вейн","b","Вейн",true);
        both.Append(ExpeditionReplayKind.Return,"Вейн","Return");
        using (var stage=new ExpeditionReplayStage3D(both))
        {
            var a=Figure(stage,"a","Вейн");var b=Figure(stage,"b","Вейн");
            Check(a!=null && b!=null && !ReferenceEquals(a,b),"two recorded IDs with the same name are not merged");
            stage.Show(2,0.5f);
            Check(!Fallen(a) && Fallen(b),"identical labels cannot redirect a killing blow to the attacker");
            stage.Show(0,0);
            Check(!Fallen(a) && !Fallen(b),"seeking backward clears both recorded fates");
            Check(Figure(stage,"","Вейн")==null,"ambiguous name-only event must not pick either namesake");
            Check(!Red(a) && !Red(b),"ambiguous legacy namesakes do not acquire an invented hostile side");
        }

        var declared=Start("Вейн");
        AddCombatant(declared,"guard","Вейн",false);
        AddCombatant(declared,"ally","Вейн",true);
        declared.Crew.Add(new RecordedExpeditionMember
            { RosterName="Вейн",PersonId="person-ally",Outcome=RecordedExpeditionReturn.Returned });
        declared.Append(ExpeditionReplayKind.CombatAction,"Veyn","Recorded withdrawal",resolved:true,
                        hasOutcome:true,actorId:"ally",actionCode:"Flee");
        declared.Append(ExpeditionReplayKind.Loot,"","Loot");
        declared.Append(ExpeditionReplayKind.Return,"","Home");
        ExpeditionReplayArchive.Forget(); ExpeditionReplayArchive.Add(declared);
        var saved=ExpeditionReplayArchive.Snapshot();
        ExpeditionReplayArchive.Restore(saved);
        var restored=ExpeditionReplayArchive.History.Single();
        using (var stage=new ExpeditionReplayStage3D(restored))
        {
            object ally=Figure(stage,"ally","Veyn");
            object foe=Figure(stage,"guard","Вейн");
            Check(ally!=null && foe!=null && Friendly(ally) && !Friendly(foe) && !ReferenceEquals(ally,foe),
                  "checkpoint IDs and original sides survive archive copy even for namesakes");
            Check(ReferenceEquals(ally,Figure(stage,"","Вейн",roster:true)),
                  "confirmed return resolves roster identity, not a same-name guard");
            stage.Show(2,0.5f);
            Check(Hidden(ally) && !Hidden(foe),"verified withdrawal hides only that actor before homecoming");
            stage.Show(3,0.5f);
            if (args.Contains("--homecoming"))
            {
                Check(!Hidden(ally) && !Hidden(foe),"independent returned-deserter patch restores the right ally at home");
                stage.Show(2,0.5f);
                Check(Hidden(ally) && !Hidden(foe),"backward seek restores the withdrawal with both patches");
            }
        }
        if (args.Contains("--homecoming")) HomecomingBoundaries();
        Loc.Use("ru",null);
        Console.WriteLine($"Stage identity C# checks: {checks-bad}/{checks}; failures={bad}");
        return bad==0 ? 0 : 1;
    }
}
