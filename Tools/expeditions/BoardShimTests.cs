// High-level CPU integration against the production MissionBoard,
// real expedition combat and actual save/replay state. Unity scene
// services, the camp spawner and the top-level personality vote are stubbed.
using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using Sinbinder.AOS;
using Sinbinder.Crypt;
using Sinbinder.Gameplay;
using Sinbinder.Inventory;
using Sinbinder.Core;
using SceneObjects=UnityEngine.Object;

static class BoardShimTests
{
    private static int assertions;
    static void Check(bool ok,string reason)
    {
        if(!ok)throw new Exception("BOARD SHIM FAIL: "+reason);
        assertions++;
    }

    static SquadRoster.Member Make(string name)
    {
        return new SquadRoster.Member
        {
            Name=name,WarriorId=name+"-id",IsAway=false,Loyalty=100f,
            HealthFraction=1f,Leadership=100f,
            Sin=SinType.Wrath,Moral=MoralType.Vicious,
            Shell=ShellType.Skeleton
        };
    }
    static void Reset()
    {
        MissionBoard.Forget();
        ExpeditionReplayArchive.Forget();
        Records.MissionRequests.Clear();
        SquadRoster.Members.Clear();
        Sinbinder.Core.SaveSystem.Arriving=false;
        Sinbinder.Core.SaveSystem.SaveCount=0;
        Sinbinder.Core.SaveSystem.LastSave=null;
        Sinbinder.Core.SaveSystem.LastPayouts=null;
        PersonalExpedition.Active=false;
        PlayerInventory.Instance=new PlayerInventory();
        SceneObjects.SceneWarriors.Clear();
        SceneObjects.CampSpawners.Clear();
        SceneObjects.CampSpawners.Add(new PrologueCampSpawner());
    }
    static Mission Find(string name)
    {
        foreach(var mission in MissionCatalog.All())
            if(mission.Name==name)return mission;
        throw new Exception("Missing test mission "+name);
    }
    static List<T> JsonRoundtrip<T>(List<T> entries)
    {
        var options=new JsonSerializerOptions{IncludeFields=true};
        var json=JsonSerializer.Serialize(entries,options);
        return JsonSerializer.Deserialize<List<T>>(json,options);
    }

    static Warrior PlaceWarrior(SquadRoster.Member member, bool active)
    {
        var warrior=new Warrior(member.Name,Team.Player) {Id=member.WarriorId};
        warrior.gameObject.SetActive(active);
        SceneObjects.SceneWarriors.Add(warrior);
        return warrior;
    }

    static void CommanderForecastUsesSelectedIdentity()
    {
        Reset();
        var board = new MissionBoard();
        var selected = Make("Тёзка");
        selected.SoulId = "bound-soul";
        selected.SoulPersonId = "selected-person";
        Warrior Body(Team team = Team.Player)
        {
            var w = PlaceWarrior(selected, true);
            w.Team = team;
            w.Soul.Id = selected.SoulId;
            w.Soul.PersonId = selected.SoulPersonId;
            return w;
        }
        Warrior Find() => board.CommanderForecastBody(selected, MissionBoard.Squad().ToArray());

        // Place the wrong bodies BEFORE the real one, including a hostile namesake
        // who would have supplied the old forecast even if no ally was present.
        Body(Team.Enemy);
        Body(Team.Neutral);
        Body().gameObject.scene = board.gameObject.scene + 1;
        Body().HP = 0f;
        Body().gameObject.SetActive(false);
        Body().Soul = null;
        Body().Id = "different-shell";
        Body().Soul.Id = "different-soul";
        Body().Soul.PersonId = "different-person";
        Check(Find() == null, "no forecast from the wrong body, soul, person, team or scene");
        var right = Body();
        Check(Find() == right, "the selected captain supplies the forecast after all namesakes");
        right.DisplayName = "Другое имя";
        Check(Find() == right, "display spelling is not identity");
        var twin = Body();
        Check(Find() == null, "ambiguous live copies do not fall back to the first one");
        Check(board.CommanderForecastBody(selected, MissionBoard.Squad().Reverse().ToArray()) == null,
            "ambiguous result is independent of object enumeration order");
        twin.gameObject.SetActive(false);
        selected.IsAway = true;
        Check(Find() == null, "an away captain never gets another body's local forecast");
        selected.IsAway = false;

        // A legacy row with only its stable body id is still supported if unique.
        SceneObjects.SceneWarriors.Clear();
        SceneObjects.SceneWarriors.Add(right);
        selected.SoulId = null;
        selected.SoulPersonId = null;
        Check(Find() == right, "one recorded body id is sufficient without old soul fields");
        selected.WarriorId = null;
        selected.Name = right.DisplayName;
        Check(Find() == null, "a matching name without recorded identity is not evidence");
    }

    static void AmbiguousPartyIsRejected(Mission mission)
    {
        Reset();
        var board=new MissionBoard();
        var commander=Make("Старший");
        var first=Make("Тёзка");
        var second=Make(first.Name);
        second.WarriorId="another-roster-id";
        SquadRoster.Members.AddRange(new[]{commander,first,second});
        var bodies=SquadRoster.Members.Select(m=>PlaceWarrior(m,true)).ToArray();

        board.Send(mission,first.Name,new[]{commander.Name},null);
        Check(!SquadRoster.Away.Any() && bodies.All(w=>w.gameObject.activeSelf) &&
              MissionBoard.Journeys.Count==0 && board.Sent==0 && SaveSystem.SaveCount==0,
            "duplicate commander names reject dispatch without reserving anyone or saving");

        board.Send(mission,commander.Name,new[]{first.Name},null);
        Check(!SquadRoster.Away.Any() && bodies.All(w=>w.gameObject.activeSelf) &&
              MissionBoard.Journeys.Count==0 && board.Sent==0 && SaveSystem.SaveCount==0,
            "duplicate companion names reject the whole party before mutation or autosave");
    }

    static void DepartureHidesSelectedIdentities(Mission mission)
    {
        Reset();
        var board=new MissionBoard();
        var commander=Make("Старший");
        var companion=Make("Спутник");
        var alreadyAway=Make("Ранее ушедший");
        alreadyAway.IsAway=true;
        SquadRoster.Members.AddRange(new[]{commander,companion,alreadyAway});
        var captainBody=PlaceWarrior(commander,true);
        var namesake=PlaceWarrior(companion,true);
        namesake.Id="unrelated-scene-id";
        var companionBody=PlaceWarrior(companion,true);

        board.Send(mission,commander.Name,new[]{companion.Name},null);
        var party=new[]{commander.Name,companion.Name};
        Check(commander.IsAway && companion.IsAway && alreadyAway.IsAway &&
              MissionBoard.Journeys.Count==1 && MissionBoard.Journeys[0].Party.SequenceEqual(party) &&
              SaveSystem.LastSave?.Count==1 && SaveSystem.LastSave[0].Party.SequenceEqual(party),
            "departure reserves and saves exactly the newly selected party");
        Check(!captainBody.gameObject.activeSelf && !companionBody.gameObject.activeSelf &&
              namesake.gameObject.activeSelf,
            "departure hides only the selected IDs when another scene actor shares a name");
    }

    static void MissionRecordsRequireSecuredObjective(Mission mission)
    {
        foreach(var won in new[]{false,true})
        {
            Reset();
            var board=new MissionBoard();
            var survivor=Make("Вернувшийся");
            survivor.IsAway=true;
            SquadRoster.Members.Add(survivor);
            MissionBoard.RestoreJourneys(JsonRoundtrip(new List<SavedAutoExpedition>
            {
                new SavedAutoExpedition
                {
                    MissionName=mission.Name,
                    Commander=survivor.Name,
                    Party=new List<string>{survivor.Name},
                    Phase=2,
                    EncounterResolved=true,
                    EncounterFought=true,
                    BattleWon=won,
                    Survivors=new List<string>{survivor.Name},
                    EncounterTrace=new ExpeditionReplayData(),
                    FoesFallen=1,
                    TakenCoins=12
                }
            }));

            board.AdvanceJourneys(0.1f,true);
            Check(MissionBoard.Journeys.Count==0 && !survivor.IsAway &&
                  ExpeditionReplayArchive.History.Count==1,
                "a surviving fighter completes homecoming after either combat outcome");
            board.AdvanceJourneys(1f,true);
            if(won)
                Check(Records.MissionRequests.SequenceEqual(new[]{mission.Name}) &&
                      PlayerInventory.Instance.Gold==12+MissionCatalog.Coin(mission.Prize),
                    "secured objective acquires its mission record once");
            else
                Check(Records.MissionRequests.Count==0 && PlayerInventory.Instance.Gold==0,
                    "defeat with a survivor never attempts to acquire a mission record or payout");
        }
    }

    static void RestoreReturningReward(Mission mission, SquadRoster.Member fighter)
    {
        fighter.IsAway = true;
        SquadRoster.Members.Add(fighter);
        MissionBoard.RestoreJourneys(JsonRoundtrip(new List<SavedAutoExpedition>
        {
            new SavedAutoExpedition
            {
                MissionName = mission.Name,
                Commander = fighter.Name,
                Party = new List<string> { fighter.Name },
                Phase = 2,
                EncounterResolved = true,
                EncounterFought = true,
                BattleWon = true,
                Survivors = new List<string> { fighter.Name },
                EncounterTrace = new ExpeditionReplayData(),
                TakenCoins = 12
            }
        }));
    }

    static void ReturningRewardRequiresAcceptance(Mission mission)
    {
        Reset();
        var board = new MissionBoard();
        var fighter = Make("Вернувшийся с добычей");
        RestoreReturningReward(mission, fighter);
        var purse = PlayerInventory.Instance;
        purse.Gold = int.MaxValue;
        int notifications = 0;
        purse.OnInventoryChanged = () => notifications++;
        board.AdvanceJourneys(0.1f, true);
        Check(!fighter.IsAway && MissionBoard.Journeys.Count == 0 && purse.Gold == int.MaxValue,
            "the wallet limit does not strand the returning fighter or change the balance");
        int reward = 12 + MissionCatalog.Coin(mission.Prize);
        Check(!board.LastReplay.Frames.Any(frame => frame.Kind == ExpeditionReplayKind.Loot &&
              frame.Description == $"Доля добычи для кошеля Греховода: {reward} монет."),
            "the expedition report cannot credit coins the wallet refused");
        var saved = JsonRoundtrip(SaveSystem.LastPayouts);
        Check(MissionBoard.HasPendingPayouts && saved.Count == 1 && saved[0].ToLord &&
              saved[0].Coins == reward && notifications == 0,
            "an unaccepted purse reward is saved in full without reporting an inventory change");

        MissionBoard.RestoreJourneys(JsonRoundtrip(SaveSystem.LastSave));
        MissionBoard.RestorePayouts(saved.Concat(saved).ToList());
        Check(MissionBoard.SnapshotPayouts().Count == 1 && MissionBoard.Journeys.Count == 0,
            "a reload restores the payout without returning the same squad again or accepting duplicate records");
        int saves = SaveSystem.SaveCount;
        purse.Gold -= reward;
        board.AdvanceJourneys(1f, false);
        PersonalExpedition.Active = true;
        board.AdvanceJourneys(1f, true);
        PersonalExpedition.Active = false;
        Check(purse.Gold == int.MaxValue - reward && MissionBoard.HasPendingPayouts &&
              SaveSystem.SaveCount == saves,
            "deferred rewards wait for the crypt and stay untouched on a personal expedition");

        bool observedCommittedPayout = false;
        purse.OnInventoryChanged = () =>
        {
            notifications++;
            observedCommittedPayout = !MissionBoard.HasPendingPayouts && SaveSystem.LastPayouts.Count == 0;
            board.AdvanceJourneys(0.1f, true);
        };
        board.AdvanceJourneys(0.1f, true);
        board.AdvanceJourneys(1f, true);
        Check(purse.Gold == int.MaxValue && notifications == 1 && observedCommittedPayout &&
              SaveSystem.SaveCount == saves + 1 && ExpeditionReplayArchive.History.Count == 1,
            "one crypt payout clears saved debt before notifying and cannot repeat homecoming");
    }

    static void FullPocketRetainsItsOwnersShare(Mission mission)
    {
        Reset();
        var board = new MissionBoard();
        var fighter = Make("Жадный выживший");
        fighter.Sin = SinType.Greed;
        fighter.Intensity = 80f; // A label alone can also mean generosity. This survivor keeps a share.
        fighter.Loyalty = 50f;
        fighter.Pocket = int.MaxValue;
        RestoreReturningReward(mission, fighter);
        var other = Make(fighter.Name);
        other.WarriorId = "namesake";
        var namesake = PlaceWarrior(other, true);

        board.AdvanceJourneys(0.1f, true);
        int reward = 12 + MissionCatalog.Coin(mission.Prize);
        int personal = Math.Min(10, Math.Max(1, reward / 5));
        var saved = JsonRoundtrip(SaveSystem.LastPayouts);
        var returned = MissionBoard.Squad().Single(w => w.Id == fighter.WarriorId);
        Check(!fighter.IsAway && MissionBoard.Journeys.Count == 0 && returned.PocketGold == int.MaxValue &&
              PlayerInventory.Instance.Gold == reward - personal,
            "the survivor returns with a full pocket while the purse can accept its own share");
        Check(saved.Count == 1 && !saved[0].ToLord && saved[0].WarriorId == fighter.WarriorId &&
              saved[0].Coins == personal && namesake.PocketGold == 0,
            "the delayed personal share retains its amount and exact roster owner");
        Check(!board.LastReplay.Frames.Any(frame => frame.Description == $"Оставил себе {personal} монет."),
            "the replay omits an unpaid personal share");

        MissionBoard.RestorePayouts(saved);
        string ownerId = fighter.WarriorId;
        fighter.WarriorId = namesake.Id;
        fighter.Pocket = 0;
        board.AdvanceJourneys(0.1f, true);
        Check(MissionBoard.HasPendingPayouts && fighter.Pocket == 0 && namesake.PocketGold == 0,
            "a matching name with a different identity cannot receive the saved share");

        fighter.WarriorId = ownerId;
        fighter.Pocket = int.MaxValue - personal;
        returned.RestoreExpeditionCondition(fighter);
        board.AdvanceJourneys(0.1f, true);
        board.AdvanceJourneys(1f, true);
        Check(!MissionBoard.HasPendingPayouts && returned.PocketGold == int.MaxValue &&
              fighter.Pocket == int.MaxValue && namesake.PocketGold == 0 &&
              PlayerInventory.Instance.Gold == reward - personal && ExpeditionReplayArchive.History.Count == 1,
            "only the original owner receives the saved share once its pocket has room");
    }

    static string RestoreConvoyReport(MissionAction action, bool fought, bool won,
        SquadRoster.Member survivor, SquadRoster.Member fallenCommander=null)
    {
        Reset();
        var mission=Find("Соляной обоз");
        var board=new MissionBoard();
        if(fallenCommander!=null)
        {
            fallenCommander.IsAway=true;
            SquadRoster.Members.Add(fallenCommander);
        }
        survivor.IsAway=true;
        SquadRoster.Members.Add(survivor);
        MissionBoard.RestoreJourneys(JsonRoundtrip(new List<SavedAutoExpedition>
        {
            new SavedAutoExpedition
            {
                MissionName=mission.Name,
                Commander=(fallenCommander ?? survivor).Name,
                Party=SquadRoster.Members.Select(member=>member.Name).ToList(),
                Phase=2,
                EncounterResolved=true,
                EncounterFought=fought,
                BattleWon=won,
                HasChosenAction=true,
                ChosenAction=(int)action,
                Survivors=new List<string>{survivor.Name},
                EncounterTrace=new ExpeditionReplayData(),
                FoesFallen=0
            }
        }));

        board.AdvanceJourneys(0.1f,true);
        Check(MissionBoard.Journeys.Count==0 && !survivor.IsAway &&
              SquadRoster.Members.Count==1 && ExpeditionReplayArchive.History.Count==1,
            "the saved convoy outcome settles and keeps its sole survivor");
        return board.LastReport;
    }

    static void ConvoyLootRespectsSpectrumSign()
    {
        var mission=Find("Соляной обоз");
        int cargo=MissionCatalog.Coin(mission.Prize);
        const int startingPocket=7;
        foreach(var (sin,positiveShare) in new[]
        {
            (SinType.Greed,10), (SinType.Envy,4), (SinType.Pride,2)
        })
        foreach(bool captured in new[]{false,true})
        foreach(float sign in new[]{-80f,0f,0.01f,80f})
        foreach(float loyalty in new[]{40f,75f})
        {
            Reset();
            var board=new MissionBoard();
            var member=Make("Доставивший обоз");
            member.IsAway=true;
            member.Sin=sin;
            member.Intensity=captured ? (sign>0f ? -80f : 80f) : sign;
            if(captured)
            {
                member.SoulSpectra=new float[7];
                member.SoulSpectra[(int)sin]=sign;
            }
            member.Loyalty=loyalty;
            member.Pocket=startingPocket;
            SquadRoster.Members.Add(member);

            // This is the saved outcome of taking the goods without combat,
            // not a substitute for the AOS choice or an invented victory.
            MissionBoard.RestoreJourneys(JsonRoundtrip(new List<SavedAutoExpedition>
            {
                new SavedAutoExpedition
                {
                    MissionName=mission.Name,
                    Commander=member.Name,
                    Party=new List<string>{member.Name},
                    Phase=2,
                    EncounterResolved=true,
                    HasChosenAction=true,
                    ChosenAction=(int)MissionAction.TakeGoodsSparePeople,
                    Survivors=new List<string>{member.Name},
                    EncounterTrace=new ExpeditionReplayData()
                }
            }));
            board.AdvanceJourneys(0.1f,true);

            int kept=sign>0f && loyalty<75f ? positiveShare : 0;
            var returned=MissionBoard.Squad().SingleOrDefault(w=>w.Id==member.WarriorId);
            var label=$"{sin}: {sign}, captured={captured}, loyalty={loyalty}";
            Check(returned!=null && returned.PocketGold==startingPocket+kept &&
                  PlayerInventory.Instance.Gold==cargo-kept,
                "autoloot credits pockets only for the positive pole: "+label);
            Check(board.LastReplay!=null &&
                  board.LastReplay.Frames.Count(f=>f.Kind==ExpeditionReplayKind.Loot &&
                      f.Actor==member.Name)==(kept>0 ? 1 : 0),
                "replay reports only a physical personal coin share: "+label);
            board.AdvanceJourneys(1f,true);
            Check(MissionBoard.Journeys.Count==0 && ExpeditionReplayArchive.History.Count==1 &&
                  returned.PocketGold==startingPocket+kept &&
                  PlayerInventory.Instance.Gold==cargo-kept,
                "another world tick cannot pay the same caravan again: "+label);
        }
    }

    static void ConvoyReportsDescribeTheOutcome()
    {
        var scout=Make("Разведчица");
        scout.Gender=Gender.Female;
        string victory=RestoreConvoyReport(MissionAction.TakeEverything,true,true,
            scout,Make("Старший"));
        string peaceful=RestoreConvoyReport(MissionAction.LetThemPass,false,false,
            Make("Возвратившийся"));
        string defeat=RestoreConvoyReport(MissionAction.TakeEverything,true,false,
            Make("Отступивший"));

        // 25.11: authored outcome lines stay until the author decides (bot rewrite listed for him).
        Check(victory.Contains("товар захвачен.",StringComparison.Ordinal),
            "a convoy victory reports cargo captured");
        Check(victory.Contains("Ей вы должны плату за эту вылазку.",StringComparison.Ordinal) &&
              !victory.Contains("Ему вы должны плату",StringComparison.Ordinal),
            "the wage line follows the sole surviving woman even when the commander was a man");
        Check(peaceful.Contains("Обоз пропустили.",StringComparison.Ordinal),
            "peaceful passage reports the outcome");
        Check(peaceful.Contains("Ему вы должны плату за эту вылазку.",StringComparison.Ordinal),
            "the wage line still addresses a sole male survivor");
        Check(defeat.Contains("цель не достигнута",StringComparison.Ordinal) &&
              !defeat.Contains("товар захвачен",StringComparison.OrdinalIgnoreCase),
            "a repelled convoy attack reports defeat without claiming captured cargo");
    }

    static ExpeditionReplayData BuildConvoyReplay(MissionAction? chosen, bool fought, bool won,
        bool hadSurvivor, int takenCoins, int coinsForLord)
    {
        var survivors = hadSurvivor ? new List<string> { "Старший" } : new List<string>();
        var outcome = new SavedAutoExpedition
        {
            EncounterResolved = true, EncounterFought = fought, BattleWon = won,
            Survivors = survivors, TakenCoins = takenCoins
        };
        var build = typeof(MissionBoard).GetMethod("BuildReplay",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
            ?? throw new Exception("Missing production MissionBoard.BuildReplay");
        return (ExpeditionReplayData)build.Invoke(null, new object[]
        {
            Find("Соляной обоз"), "Старший", new List<string> { "Старший" },
            chosen, outcome, survivors, new List<ExpeditionLootShare>(), coinsForLord,
            ExpeditionObjectiveRules.Secured(fought, won, survivors.Count)
        });
    }

    static void ConvoyReplaySeparatesDecisionAndOutcome()
    {
        var won = BuildConvoyReplay(MissionAction.TakeEverything, true, true, true, 12, 9);
        var repelled = BuildConvoyReplay(MissionAction.TakeEverything, true, false, true, 12, 0);
        var lost = BuildConvoyReplay(MissionAction.TakeEverything, true, false, false, 0, 0);
        foreach (var replay in new[] { won, repelled, lost })
            Check(replay.Frames.Single(f => f.Kind == ExpeditionReplayKind.CommandDecision).Description ==
                  "Решение командира: Возьмите всё.",
                "the planned action remains the same when the squad wins, retreats or perishes");

        Check(won.Frames.Any(f => f.Description == "С павших противников взяли монет: 12.") &&
              won.Frames.Any(f => f.Description == "Доля добычи для кошеля Греховода: 9 монет."),
            "victory shows observed battlefield coins and the share allocated to the purse");
        Check(repelled.Frames.Any(f => f.Description.Contains("отступил без добычи")) &&
              !repelled.Frames.Any(f => f.Description.Contains("кошеля Греховода")),
            "a repelled squad does not report delivery, even if it took battlefield coins");
        Check(lost.Frames.Any(f => f.Description.Contains("Отряд погиб")) &&
              !lost.Frames.Any(f => f.Description.Contains("кошеля Греховода")),
            "a lost squad cannot report an allocated reward");

        var peaceful = BuildConvoyReplay(MissionAction.TakeGoodsSparePeople, false, false, true, 0, 15);
        Check(peaceful.Frames.Any(f => f.Description.Contains("Обоз разгрузили без боя")) &&
              peaceful.Frames.Any(f => f.Description == "Доля добычи для кошеля Греховода: 15 монет.") &&
              !peaceful.Frames.Any(f => f.Description.Contains("павших противников")),
            "peaceful seizure records real cargo and has no fictional fallen enemies");
        var passed = BuildConvoyReplay(MissionAction.LetThemPass, false, false, true, 0, 0);
        Check(passed.Frames.Any(f => f.Description.Contains("командир разрешил проход")) &&
              passed.Frames.Any(f => f.Description == "Доля добычи для кошеля Греховода: 0 монет.") &&
              !passed.Frames.Any(f => f.Description.Contains("павших противников")),
            "peaceful passage shows zero coin allocation without fictional combat");
        var unspecified = BuildConvoyReplay(null, false, false, true, 0, 0);
        Check(!unspecified.Frames.Any(f => f.Kind == ExpeditionReplayKind.CommandDecision),
            "no recorded choice cannot mean that the commander allowed passage");
    }

    static void BlockedEncountersStayBlocked()
    {
        foreach (int phase in new[] { 0, 1 })
        {
            Reset();
            var board = new MissionBoard();
            var commander = Make("Старший остановленного похода");
            commander.IsAway = true;
            SquadRoster.Members.Add(commander);
            MissionBoard.RestoreJourneys(new List<SavedAutoExpedition>
            {
                new SavedAutoExpedition
                {
                    MissionName = "Соляной обоз",
                    Commander = commander.Name,
                    Party = new List<string> { commander.Name },
                    Phase = phase,
                    CombatBlocked = true,
                }
            });
            board.AdvanceJourneys(30f, true);
            Check(MissionBoard.Journeys.Count == 1 && MissionBoard.Journeys[0].Phase == phase &&
                  MissionBoard.Journeys[0].CombatBlocked && SaveSystem.SaveCount == 0,
                "blocked encounters never retry their decisions on the next tick");
            Check(!board.OfferJourneyOrder(commander.Name, null) && !board.RecallJourney(commander.Name),
                "player actions do not re-enter blocked encounters");
        }
    }

    static void ColdHomecoming(MissionBoard board, Mission mission)
    {
        Reset();
        var missing=Make("Раненый командир");
        missing.Sin=SinType.Greed;
        missing.Intensity=60f;
        missing.Loyalty=50f;
        var inactive=Make("Боец в резерве");
        var active=Make("Боец на ногах");
        var fallen=Make("Павший боец");
        inactive.UnpaidMissions=2;
        var members=new[]{missing,inactive,active,fallen};
        foreach(var member in members) member.IsAway=true;
        SquadRoster.Members.AddRange(members);

        var reserve=PlaceWarrior(inactive,false);
        var standing=PlaceWarrior(active,true);
        var casualty=PlaceWarrior(fallen,false);
        var namesake=PlaceWarrior(missing,true);
        namesake.Id="another-warrior-id";
        var wrongScene=PlaceWarrior(missing,true);
        wrongScene.gameObject.scene=1;
        var cryptSpawner=SceneObjects.CampSpawners.Single();
        SceneObjects.CampSpawners.Clear();

        const int droppedCoins=13;
        MissionBoard.RestoreJourneys(JsonRoundtrip(new List<SavedAutoExpedition>
        {
            new SavedAutoExpedition
            {
                MissionName=mission.Name,
                Commander=missing.Name,
                Party=members.Select(member=>member.Name).ToList(),
                Phase=2,
                EncounterResolved=true,
                EncounterFought=true,
                BattleWon=true,
                Survivors=new List<string>{missing.Name,inactive.Name,active.Name},
                SurvivorHealth=new List<ExpeditionSurvivorHealth>
                {
                    new ExpeditionSurvivorHealth {Name=missing.Name,Fraction=0.4f},
                    new ExpeditionSurvivorHealth {Name=inactive.Name,Fraction=0.6f}
                },
                EncounterTrace=new ExpeditionReplayData(),
                TakenCoins=droppedCoins
            }
        }));
        Check(MissionBoard.Journeys.Count==1 && SquadRoster.Away.Count()==members.Length,
            "cold load restores returning party with absent and present scene bodies");
        board.AdvanceJourneys(0.1f,true);
        Check(MissionBoard.Journeys.Count==1 && SquadRoster.Away.Count()==members.Length &&
              !reserve.gameObject.activeSelf && !casualty.gameObject.WasDestroyed &&
              PlayerInventory.Instance.Gold==0 && ExpeditionReplayArchive.History.Count==0,
            "homecoming waits without scene or payout changes when camp spawner is unavailable");

        var otherSpawner=new PrologueCampSpawner();
        otherSpawner.gameObject.scene=1;
        SceneObjects.CampSpawners.Add(otherSpawner);
        board.AdvanceJourneys(0.1f,true);
        Check(MissionBoard.Journeys.Count==1 && PlayerInventory.Instance.Gold==0,
            "a spawner in another loaded scene cannot complete crypt homecoming");

        SceneObjects.CampSpawners.Add(cryptSpawner);
        board.AdvanceJourneys(0.1f,true);
        var present=MissionBoard.Squad().Where(w=>w.gameObject.scene==0).ToArray();
        var restored=present.SingleOrDefault(w=>w.Id==missing.WarriorId);
        Check(restored!=null && Math.Abs(restored.HP/restored.MaxHP-0.4f)<0.001f,
            "return materializes the original missing survivor with saved wounds");
        Check(present.Length==4 && present.Contains(reserve) && present.Contains(standing) &&
              reserve.UnpaidMissions==inactive.UnpaidMissions &&
              Math.Abs(reserve.HP/reserve.MaxHP-0.6f)<0.001f,
            "cold return reuses both present bodies and restores the dormant body state");
        Check(namesake.HP==namesake.MaxHP && namesake.gameObject.activeSelf &&
              !namesake.gameObject.WasDestroyed &&
              wrongScene.HP==wrongScene.MaxHP && wrongScene.gameObject.activeSelf,
            "same-name and wrong-scene actors stay untouched during homecoming");
        Check(casualty.gameObject.WasDestroyed && !SquadRoster.TryGet(fallen.Name,out _) &&
              !SquadRoster.Away.Any(),"homecoming removes the casualty and clears survivor reservations");
        int paid=PlayerInventory.Instance.Gold;
        int kept=restored.PocketGold;
        Check(kept>0 && namesake.PocketGold==0 && wrongScene.PocketGold==0 &&
              kept+paid==droppedCoins+MissionCatalog.Coin(mission.Prize),
            "the restored survivor receives the personal share in the returning scene");
        board.AdvanceJourneys(1f,true);
        Check(MissionBoard.Journeys.Count==0 && PlayerInventory.Instance.Gold==paid &&
              restored.PocketGold==kept &&
              ExpeditionReplayArchive.History.Count==1 &&
              MissionBoard.Squad().Count(w=>w.gameObject.scene==0)==4,
            "retried cold homecoming delivers bodies, loot and replay only once");
    }

    static void ArchivedCrewUsesStableDepartureIdentity(Mission mission)
    {
        Reset();
        var board = new MissionBoard();
        var captain = Make("Старший");
        captain.SoulPersonId = "captain-soul";
        captain.Title = "Дозорный";
        var scout = Make("Спутник");
        scout.SoulPersonId = "scout-soul";
        SquadRoster.Members.AddRange(new[] { captain, scout });
        PlaceWarrior(captain, true);
        PlaceWarrior(scout, true);
        board.Send(mission, captain.Name, new[] { scout.Name }, null);
        var sent = MissionBoard.Journeys.Single();
        Check(sent.DepartureCrew.Count == 2 &&
              sent.DepartureCrew.Any(x => x.PersonId == captain.SoulPersonId && x.IsLeader),
            "departure captures actual dispatched member IDs and leader status");
        Check(ExpeditionReplayArchive.ForPerson(captain.SoulPersonId).Count == 0,
            "unresolved journey cannot appear as a personal archive item");
        var detached = MissionBoard.SnapshotJourneys();
        detached[0].DepartureCrew[0].DisplayName = "corrupted";
        Check(sent.DepartureCrew[0].DisplayName != "corrupted",
            "departed crew arrays are detached from save snapshots");

        Check(board.RecallJourney(captain.Name), "test recalls the outgoing crew");
        MissionBoard.RestoreJourneys(JsonRoundtrip(MissionBoard.SnapshotJourneys()));
        // A later title mutation cannot rewrite the earlier, confirmed title;
        // replacing the identity under one name cannot prove that person's outcome.
        captain.Title = "Новый";
        scout.SoulPersonId = "replacement-scout";
        board.AdvanceJourneys(60f, true);
        var record = ExpeditionReplayArchive.ForPerson(captain.SoulPersonId).Single();
        var oldCaptain = record.CrewMember(captain.SoulPersonId);
        Check(record.MissionKey == mission.Name && oldCaptain.Title == "Дозорный" &&
              oldCaptain.Outcome == RecordedExpeditionReturn.Returned && oldCaptain.IsLeader,
            "settled recalled crew keeps verified historical title and return across a save");
        var unconfirmed = record.CrewMember("scout-soul");
        Check(unconfirmed != null && unconfirmed.Outcome == RecordedExpeditionReturn.Unknown &&
              ExpeditionReplayArchive.ForPerson("replacement-scout").Count == 0,
            "name reuse never attributes an outcome or crew participation to the wrong person");
    }

    static void RecallWithAndWithoutBody(MissionBoard board, Mission mission)
    {
        Reset();
        var recalled=Make("Отозванный");
        recalled.IsAway=true;
        recalled.HealthFraction=0.75f;
        SquadRoster.Members.Add(recalled);
        var recall=new List<SavedAutoExpedition>
        {
            new SavedAutoExpedition
            {
                MissionName=mission.Name,
                Commander=recalled.Name,
                Party=new List<string>{recalled.Name},
                Phase=2,
                Recalled=true
            }
        };
        MissionBoard.RestoreJourneys(JsonRoundtrip(recall));
        board.AdvanceJourneys(0.1f,true);
        var warrior=MissionBoard.Squad().SingleOrDefault();
        Check(warrior!=null && warrior.Id==recalled.WarriorId &&
              Math.Abs(warrior.HP/warrior.MaxHP-0.75f)<0.001f && !recalled.IsAway,
            "a recalled expedition restores its absent warrior from roster on cold load");
        Check(MissionBoard.Journeys.Count==0 && PlayerInventory.Instance.Gold==0 &&
              ExpeditionReplayArchive.History.Count==1,
            "cold recall preserves single return reporting without loot");

        SceneObjects.CampSpawners.Clear();
        warrior.gameObject.SetActive(false);
        recalled.IsAway=true;
        MissionBoard.RestoreJourneys(JsonRoundtrip(recall));
        board.AdvanceJourneys(0.1f,true);
        Check(MissionBoard.Journeys.Count==0 && MissionBoard.Squad().SingleOrDefault()==warrior &&
              !recalled.IsAway && ExpeditionReplayArchive.History.Count==2,
            "an existing dormant recall body returns in place without a camp spawner");
    }

    public static void Run()
    {
        Reset();
        SquadRoster.Members.AddRange(new [] { Make("Командир"),Make("Боец1"),Make("Боец2") });
        var mission=Find("Придорожная часовня");
        var board=new MissionBoard();
        var sent=board.Send(mission,"Командир",new[]{"Боец1","Боец2"},null);
        Check(sent.Contains("отправлен"),"real MissionBoard.Send marks mission departure");
        Check(MissionBoard.Journeys.Count==1 && SquadRoster.Away.Count()==3,
            "exactly one journey dispatched with three real reserved warriors");
        Check(Sinbinder.Core.SaveSystem.SaveCount>0,
            "outbound stage requests an autosave");

        board.AdvanceJourneys(15f,false);
        var trip=MissionBoard.Journeys[0];
        Check(trip.Phase==3 && trip.BattleCheckpoint!=null &&
              trip.BattleCheckpoint.CompletedRounds==0,
            "arrival starts REAL phase-3 AOS battle without precomputing it");
        Check(trip.EncounterTrace.Frames.Count==0,
            "no invented future battle events at the destination");

        board.AdvanceJourneys(ExpeditionJourneyTiming.BattleRoundSeconds,false);
        trip=MissionBoard.Journeys[0];
        Check(trip.Phase==3 && trip.BattleCheckpoint.CompletedRounds==1,
            "next game-time interval executes ONE genuine AOS round");
        Check(trip.EncounterTrace.Frames.Count>0 &&
              trip.EncounterTrace.Frames.All(f=>f.Round==1),
            "live trace contains only genuinely completed first-round events");
        Check(PlayerInventory.Instance.Gold==0 &&
              ExpeditionReplayArchive.History.Count==0,
            "no loot or invented complete replay before encounter ends");

        var before=JsonRoundtrip(MissionBoard.SnapshotJourneys());
        int oldEvents=before[0].EncounterTrace.Frames.Count;
        string firstGuid=before[0].BattleCheckpoint.Actors[0].Id;
        MissionBoard.RestoreJourneys(before);
        Check(MissionBoard.Journeys.Count==1 &&
              MissionBoard.Journeys[0].BattleCheckpoint.CompletedRounds==1,
            "serial JSON-style load restores one completed battle round");
        Check(MissionBoard.Journeys[0].BattleCheckpoint.Actors[0].Id==firstGuid,
            "load retains original actors instead of creating replacement identities");
        board.AdvanceJourneys(ExpeditionJourneyTiming.BattleRoundSeconds,false);
        trip=MissionBoard.Journeys[0];
        Check(trip.BattleCheckpoint==null || trip.BattleCheckpoint.CompletedRounds==2,
            "first post-load action is round two, never round one again");
        if(trip.BattleCheckpoint!=null)
        {
            Check(trip.EncounterTrace.Frames.Count>oldEvents &&
                trip.EncounterTrace.Frames.Skip(oldEvents).All(e=>e.Round==2),
                "no old events duplicated on second round");
        }
        int safety=0;
        while(MissionBoard.Journeys.Count>0 && MissionBoard.Journeys[0].Phase==3)
        {
            if(++safety>30) throw new Exception("AOS fight stuck");
            board.AdvanceJourneys(ExpeditionJourneyTiming.BattleRoundSeconds,false);
        }
        trip=MissionBoard.Journeys[0];
        Check(trip.Phase==2 && trip.EncounterResolved &&
              trip.BattleCheckpoint==null,
            "final AOS round records a durable result and only then heads home");
        Check(trip.EncounterTrace.Frames.All(f=>f.HasOutcome && f.Round>0),
            "all stored combat events are real executed AOS events");

        board.AdvanceJourneys(ExpeditionJourneyTiming.ReturnSeconds,false);
        Check(MissionBoard.Journeys.Count==1 && PlayerInventory.Instance.Gold==0,
            "remote scene cannot settle the battle or grant loot");
        Check(ExpeditionReplayArchive.History.Count==0,
            "replay archive is not prematurely completed outside crypt");
        var savedReturn=JsonRoundtrip(MissionBoard.SnapshotJourneys());
        MissionBoard.RestoreJourneys(savedReturn);
        board.AdvanceJourneys(0.1f,true);
        Check(MissionBoard.Journeys.Count==0,
            "return in real crypt removes only completed journey");
        Check(ExpeditionReplayArchive.History.Count==1,
            "one completed return adds exactly one full archival replay");
        var returnedCoins=PlayerInventory.Instance.Gold;
        board.AdvanceJourneys(99f,true);
        Check(PlayerInventory.Instance.Gold==returnedCoins &&
              ExpeditionReplayArchive.History.Count==1,
            "subsequent time cannot duplicate expedition loot or replay");
        Check(!SquadRoster.Away.Any(),
            "the roster no longer holds original surviving warriors in flight");

        // Tampered save at a committed battle boundary may never reroll
        // the first AOS round or manufacture a successful payout.
        Reset();
        SquadRoster.Members.AddRange(new [] {Make("Командир"),Make("Боец1"),Make("Боец2")});
        board.Send(mission,"Командир",new[]{"Боец1","Боец2"},null);
        board.AdvanceJourneys(15f,false);
        board.AdvanceJourneys(ExpeditionJourneyTiming.BattleRoundSeconds,false);
        var corrupted=JsonRoundtrip(MissionBoard.SnapshotJourneys());
        corrupted[0].BattleCheckpoint.Actors[0].Id=
            corrupted[0].BattleCheckpoint.Actors[1].Id;
        MissionBoard.RestoreJourneys(corrupted);
        Check(MissionBoard.Journeys.Count==1 && MissionBoard.Journeys[0].CombatBlocked,
            "invalid checkpoint is preserved in blocked state, not discarded");
        int oldRound=MissionBoard.Journeys[0].BattleCheckpoint.CompletedRounds;
        board.AdvanceJourneys(100f,true);
        Check(MissionBoard.Journeys[0].BattleCheckpoint.CompletedRounds==oldRound &&
              PlayerInventory.Instance.Gold==0,
            "invalid state cannot be re-executed or awarded rewards");

        // A real personal map must not be destroyed by an automatic
        // expedition autosave or remote homecoming.
        Reset();
        SquadRoster.Members.Add(Make("Командир"));
        board.Send(Find("Соляной обоз"),"Командир",new string[0],
            Sinbinder.AOS.MissionAction.LetThemPass);
        int autosaves=Sinbinder.Core.SaveSystem.SaveCount;
        PersonalExpedition.Active=true;
        board.AdvanceJourneys(15f,true);
        Check(Sinbinder.Core.SaveSystem.SaveCount==autosaves,
            "personal expedition never forced closed by offscreen autosave");
        PersonalExpedition.Active=false;
        Check(MissionBoard.Journeys.Count==1,"personal map does not delete remote trip");

        // Two separate teams must be able to fight simultaneously, each
        // keeping its own round checkpoint and immutable stream of events.
        Reset();
        SquadRoster.Members.AddRange(new [] {
            Make("A0"),Make("A1"),Make("A2"),
            Make("B0"),Make("B1"),Make("B2")
        });
        board.Send(mission,"A0",new[]{"A1","A2"},null);
        board.Send(Find("Затопленная каменоломня"),
            "B0",new[]{"B1","B2"},null);
        Check(MissionBoard.Journeys.Count==2 &&
              MissionBoard.Journeys[0].JourneyId!=MissionBoard.Journeys[1].JourneyId,
            "parallel trips each have unique durable journey IDs");
        board.AdvanceJourneys(15f,false);
        Check(MissionBoard.Journeys.All(j=>j.Phase==3 &&
              j.BattleCheckpoint.CompletedRounds==0),
            "both teams reach independent genuine AOS combat states");
        board.AdvanceJourneys(ExpeditionJourneyTiming.BattleRoundSeconds,false);
        var independent=JsonRoundtrip(MissionBoard.SnapshotJourneys());
        Check(independent.All(j=>j.BattleCheckpoint.CompletedRounds==1 &&
              j.EncounterTrace.Frames.Count>0),
            "each encounter saves its own first AOS round");
        var savedIds=independent.ToDictionary(j=>j.JourneyId,
            j=>j.BattleCheckpoint.Actors[0].Id);
        MissionBoard.RestoreJourneys(independent);
        Check(MissionBoard.Journeys.Count==2 &&
              MissionBoard.Journeys.All(j=>
                  savedIds[j.JourneyId]==j.BattleCheckpoint.Actors[0].Id),
            "parallel JSON restore keeps stable warrior identities per squad");
        int rounds=0;
        while(MissionBoard.Journeys.Any(j=>j.Phase==3))
        {
            if(++rounds>25)throw new Exception("Parallel AOS encounters stuck");
            board.AdvanceJourneys(ExpeditionJourneyTiming.BattleRoundSeconds,false);
        }
        Check(MissionBoard.Journeys.Count==2 &&
              MissionBoard.Journeys.All(j=>j.Phase==2 && j.EncounterResolved),
            "two independent AOS outcomes completed without losing squads");
        var journeyIds=MissionBoard.Journeys.Select(j=>j.JourneyId).ToList();
        board.AdvanceJourneys(ExpeditionJourneyTiming.ReturnSeconds,false);
        Check(MissionBoard.Journeys.Count==2 &&
              ExpeditionReplayArchive.History.Count==0,
            "neither offscreen squad can settle or create archived loot");
        board.AdvanceJourneys(0.1f,true);
        Check(MissionBoard.Journeys.Count==0 &&
              ExpeditionReplayArchive.History.Count==2,
            "both real returns settled exactly once in crypt");
        Check(journeyIds.Count==2 && !SquadRoster.Away.Any(),
            "parallel parties are not stranded in roster after return");
        int paid=PlayerInventory.Instance.Gold;
        board.AdvanceJourneys(50f,true);
        Check(ExpeditionReplayArchive.History.Count==2 &&
              PlayerInventory.Instance.Gold==paid,
            "two concurrent expeditions never duplicate loot on later frames");

        ColdHomecoming(board,mission);
        RecallWithAndWithoutBody(board,mission);
        ArchivedCrewUsesStableDepartureIdentity(mission);
        BlockedEncountersStayBlocked();
        CommanderForecastUsesSelectedIdentity();
        AmbiguousPartyIsRejected(mission);
        DepartureHidesSelectedIdentities(mission);
        MissionRecordsRequireSecuredObjective(mission);
        ReturningRewardRequiresAcceptance(mission);
        FullPocketRetainsItsOwnersShare(mission);
        ConvoyReportsDescribeTheOutcome();
        ConvoyReplaySeparatesDecisionAndOutcome();
        ConvoyLootRespectsSpectrumSign();

        Console.WriteLine("PASS: "+assertions+
            " real MissionBoard Unity API shim scenarios, JSON roundtrips and single payout");
    }
}
