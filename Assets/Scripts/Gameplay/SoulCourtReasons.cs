// Assets/Scripts/Gameplay/SoulCourtReasons.cs
// Перевод: текст через Loc
using UnityEngine;
using Sinbinder.AOS;
using Sinbinder.Core;

namespace Sinbinder.Gameplay
{
    /// <summary>Explains the sign, action and recorded facts of each judge's vote.</summary>
    public static class SoulCourtReasons
    {
        internal static string Reason(CourtVote vote, ActionType left, ActionType right, DecisionProfile profile)
        {
            if (!vote.HasPreference) return null;
            bool useLeft = Mathf.Abs(vote.Left) > Mathf.Abs(vote.Right);
            var action = useLeft ? left : right;
            var evidence = useLeft ? vote.LeftEvidence : vote.RightEvidence;
            bool supports = (useLeft ? vote.Left : vote.Right) > 0f;
            string fact = Fact(evidence, action, supports, profile);
            string option = PhraseGenerator.Doing(action);
            string stance = supports ? Loc.F("Я поддерживаю вариант «{0}».", option)
                : Loc.F("Я возражаю против варианта «{0}».", option);
            return fact == null ? stance : fact + " " + stance;
        }

        private static string Fact(VoteEvidence evidence, ActionType action, bool supports, DecisionProfile profile)
        {
            switch (action)
            {
                case ActionType.Attack when supports:
                    if ((evidence & VoteEvidence.RememberedMurder) != 0)
                        return Grammar.For(profile.Gender, Loc.T("Я помню его гибель. Его убийца на виду."));
                    if ((evidence & VoteEvidence.RememberedAllyDeath) != 0)
                        return Loc.T("Я помню гибель товарища.");
                    if ((evidence & VoteEvidence.WrathForAttack) != 0)
                        return Grammar.For(profile.Gender, Loc.T("В нём гнев. Гнев требует драки."));
                    if ((evidence & VoteEvidence.ImpatienceForAttack) != 0)
                        return Grammar.For(profile.Gender, Loc.T("В нём нет терпения. Ему не терпится вступить в бой."));
                    break;
                case ActionType.Attack when !supports && (evidence & VoteEvidence.PocketGold) != 0:
                    return Loc.T("В кошеле есть золото. Жалко рисковать им в драке.");
                case ActionType.Idle when supports && (evidence & VoteEvidence.PocketGold) != 0:
                    return Loc.T("В кошеле есть золото. Лучше переждать в стороне.");
                case ActionType.ObeyCommand when !supports && (evidence & VoteEvidence.UnpaidMissions) != 0:
                    return Grammar.For(profile.Gender, Loc.T("Ему не заплатили за прошлые дела. Жадность ведёт счёт."));
                case ActionType.Loot when supports && (evidence & VoteEvidence.RememberedLoot) != 0:
                    return Loc.T("Я помню прежнюю добычу.");
                case ActionType.SaveAlly when supports && (evidence & VoteEvidence.RememberedRescue) != 0:
                    return Loc.T("Память тянет помочь союзнику.");
                case ActionType.SaveAlly when !supports && (evidence & VoteEvidence.RememberedBetrayal) != 0:
                    return Loc.T("Память удерживает от помощи.");
            }
            return null;
        }

        internal static string Idle(string module, DecisionContext c, DecisionProfile profile)
        {
            switch (module)
            {
                case "Fear" when c.DangerLevel <= 0f && !c.IsEngaged && !c.CommandIntoFight
                    && c.NearbyEnemies == 0 && c.EnemiesInSight == 0:
                    return Grammar.For(profile.Gender, Loc.T("Воздерживаюсь: его жизни этот приказ не грозит."));
                case "Memory" when c.RecentMemories != null && c.RecentMemories.Count == 0 && c.UnpaidMissions == 0:
                    return Loc.T("Воздерживаюсь: обид и долгов тут нет.");
                case "Wrath" when profile.Get(SinType.Wrath) == 0f:
                    return Grammar.Pick(profile.Gender, Loc.T("Воздерживаюсь: гнева в нём нет."), Loc.T("Воздерживаюсь: гнева в ней нет."));
                default:
                    return Loc.T("Воздерживаюсь.");
            }
        }

    }
}
