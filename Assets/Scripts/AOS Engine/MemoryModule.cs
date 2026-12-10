// Перевод: текст через Loc
using UnityEngine;
using Sinbinder.Core;

namespace Sinbinder.AOS.Modules
{
    /// <summary>
    /// Память: прошлое, которое тянет за руку в настоящем.
    ///
    /// Своей шкалы у памяти нет и быть не должно — злопамятность
    /// не восьмой грех. Но и одинаковой у всех она быть не может:
    /// до появления <see cref="Recall"/> этот модуль (вес 1.5, третий
    /// по тяжести) не обращался к душе ни разу — параметр soul в Evaluate
    /// не использовался. Гордый и смиренный помнили спасение одинаково
    /// сильно, завистливый и щедрый одинаково держали обиду.
    ///
    /// Держится за прошлое каждый своим местом, и места эти уже есть
    /// на семи шкалах:
    ///
    /// — долг благодарности помнит привязчивый, а гордый норовит забыть:
    ///   быть обязанным унизительно;
    /// — обиду ведёт счётом завистливый, а гневный не даёт ей остыть;
    /// — за убитого своего мстит гнев;
    /// — где взял однажды, помнит жадность.
    /// </summary>
    public class MemoryModule : IPersonalityModule, IMissionModule, IRecordedVote
    {
        public string ModuleID => "Memory";
        public float Weight => 1.5f;

        private AOSConfig _config;

        public MemoryModule()
        {
            _config = AOSConfig.Load();
        }

        /// <summary>
        /// Множитель к силе воспоминания: насколько эта душа вообще
        /// держится за прошлое такого рода. Единица — как у всех,
        /// меньше — забывает, больше — не отпускает.
        /// </summary>
        private float Recall(float hold)
            => Mathf.Clamp(1f + hold / 100f, _config.RecallFloor, _config.RecallCeiling);

        /// <summary>
        /// Testimony of personally experienced expeditions is one bounded
        /// memory vote, not a scripted outcome. Existing 13 personality
        /// modules remain the sole decision makers; Loyalty/Morality and
        /// all other mission voices still participate.
        /// </summary>
        public float EvaluateMission(Soul soul, MissionContext context, MissionAction action)
        {
            return Sinbinder.Gameplay.ExpeditionMemoryVote.Score(
                context?.RecentMemories,context?.ExpeditionSite,action,
                soul.Get(SinType.Wrath));
        }

        public float Evaluate(Soul soul, DecisionContext context, ActionType action)
            => Evaluate(soul, context, action, out _);

        float IRecordedVote.Evaluate(Soul soul, DecisionContext context, ActionType action, out VoteEvidence evidence)
            => Evaluate(soul, context, action, out evidence);

        private float Evaluate(Soul soul, DecisionContext context, ActionType action, out VoteEvidence evidence)
        {
            evidence = VoteEvidence.None;
            if (context.RecentMemories == null) return 0f;

            float score = 0f;
            foreach (var memory in context.RecentMemories)
            {
                if (memory == null) continue;
                // Strength is signed for relationships. Behaviour multipliers decide direction.
                float strength = Mathf.Abs(memory.Strength);
                float contribution;
                VoteEvidence fact;
                switch (memory.EventType)
                {
                    // Меня спасли. Привязчивый помнит долг, гордый — что был должен.
                    case "AllySavedMe" when action == ActionType.SaveAlly
                        && OrderIntegrity.SameKnownTarget(context.RescueTargetId, memory.TargetID):
                        contribution = strength * _config.MemorySaveAllyStrengthMultiplier
                               * Recall(soul.Get(SinType.Lust) * _config.RecallBondShare
                                      - soul.Get(SinType.Pride) * _config.RecallPrideShare);
                        fact = VoteEvidence.RememberedRescue;
                        break;

                    // Меня предали. Обиду держат завистью и гневом.
                    case "AllyBetrayedMe" when action == ActionType.SaveAlly
                        && OrderIntegrity.SameKnownTarget(context.RescueTargetId, memory.TargetID):
                        contribution = strength * _config.MemoryBetrayalStrengthMultiplier
                               * Recall(soul.Get(SinType.Envy) * _config.RecallGrudgeEnvyShare
                                      + soul.Get(SinType.Wrath) * _config.RecallGrudgeWrathShare);
                        fact = VoteEvidence.RememberedBetrayal;
                        break;

                    // Убили моего. Мстит гнев.
                    // A murdered soul retains its own grievance after reanimation.
                    // This affects AOS attack voting, not a scripted Attack(killer) command.
                    case "MurderedMe" when action == ActionType.Attack && context.KnownMurdererInSight:
                    case "EnemyKilledAlly" when action == ActionType.Attack:
                        contribution = strength * _config.MemoryKillStrengthMultiplier
                               * Recall(soul.Get(SinType.Wrath) * _config.RecallVengeanceShare);
                        fact = memory.EventType == "MurderedMe" ? VoteEvidence.RememberedMurder : VoteEvidence.RememberedAllyDeath;
                        break;

                    // Здесь однажды взял. Помнит жадность.
                    case "FoundLoot" when action == ActionType.Loot:
                        contribution = strength * _config.MemoryLootStrengthMultiplier
                               * Recall(soul.Get(SinType.Greed) * _config.RecallGreedShare);
                        fact = VoteEvidence.RememberedLoot;
                        break;
                    default: continue;
                }
                score += contribution;
                if (contribution != 0f) evidence |= fact;
            }
            return score * Weight;
        }
    }
}
