// Перевод: текст через Loc
using UnityEngine;
using Sinbinder.Core;

namespace Sinbinder.AOS.Modules
{
    public class WrathModule : IPersonalityModule, IMissionModule, ICampModule, IRecordedVote
    {
        public string ModuleID => "Wrath";
        public float Weight => 1.0f;

        private AOSConfig _config;

        public WrathModule()
        {
            _config = AOSConfig.Load();
        }

        /// <summary>Куда тянет в лагере без приказа (docs/32-CAMP.md).</summary>
        public float EvaluateSpot(Soul soul, CampSpot spot)
        {
            // Гнев не сидит: меряет шагами дозор, лицом туда, откуда придут.
            // Терпение (гнев со знаком минус) сидит у огня спокойно.
            // За картами гневному не сидится — до первого чужого туза.
            float w = soul.Get(SinType.Wrath) / 100f;
            switch (spot)
            {
                case CampSpot.Watch: return w > 0f ? 9f * w : 0f;
                case CampSpot.Tents: return w > 0f ? -5f * w : 0f;
                case CampSpot.Fire:  return w < 0f ? 5f * -w : 0f;
                case CampSpot.Cards: return w > 0f ? -3f * w : 0f;
                default:             return 0f;
            }
        }

        public float Evaluate(Soul soul, DecisionContext context, ActionType action)
            => Evaluate(soul, context, action, out _);

        float IRecordedVote.Evaluate(Soul soul, DecisionContext context, ActionType action, out VoteEvidence evidence)
            => Evaluate(soul, context, action, out evidence);

        private float Evaluate(Soul soul, DecisionContext context, ActionType action, out VoteEvidence evidence)
        {
            evidence = VoteEvidence.None;
            float score = 0f;
            float sin = soul.Get(SinType.Wrath);

            // Зов на себя: гневный ведётся, терпеливый (шкала со знаком
            // минус) — нет. Вопрос внутри удара, а не действие бюллетеня.
            if (action == ActionType.TakeBait) return sin * _config.TauntPull * Weight;

            // Атака с ходу гневному — праздник: идти туда, где будут бить.
            if (action == ActionType.ObeyCommand && context.CommandIsAttackMove)
                score += Mathf.Max(0f, sin) * _config.WrathAttackMove;

            switch (action)
            {
                case ActionType.Attack:
                    // Врагов видят все, но бить их хотят не все. Прибавка
                    // за каждого противника проходит через Гнев.
                    //
                    // Раньше она была плоской, и это ломало голосование
                    // целиком: при трёх врагах +45 получала любая душа, и
                    // Похоть 30 рвалась в драку наравне с Гневом 90. Гнев
                    // оказывался громче всех у всего отряда, Послушание
                    // не могло выиграть ни при каком поведении игрока —
                    // приказ не исполнял никто и никогда.
                    //
                    // Терпение (отрицательная половина шкалы) прибавки не
                    // получает вовсе; убавку за него даёт следующая строка.
                    score += context.NearbyEnemies * _config.WrathAttackPerEnemy
                             * Mathf.Clamp01(sin / 100f);
                    float wrath = sin * _config.WrathSinMultiplier;
                    score += wrath;
                    if (sin > 0f && wrath > 0f) evidence = VoteEvidence.WrathForAttack;
                    if (context.AllyInDanger && sin > 30f) score += _config.WrathAllyInDangerBonus;
                    // Зовут на себя — от такого гневный не уходит.
                    if (context.Provoked && sin > 0f) score += sin * _config.TauntAttackBonus;
                    break;
                case ActionType.Flee:
                    score -= sin * _config.WrathFleeSinMultiplier;
                    if (sin > 60f) score += _config.WrathFleeHighSinPenalty;
                    break;
                case ActionType.Idle:
                    if (sin > 40f) score += _config.WrathIdleHighSinPenalty;
                    break;

                // ---------- собственные умения ----------
                //
                // Пороги стоят в разных местах шкалы намеренно. Замер
                // чувствительности (docs/12-BALANCE.md) показал, что шкалы
                // работают плато: одна единица не значит почти нигде.
                // Порог — единственное место, где она значит всё сразу,
                // и умения дают их по нескольку на каждую шкалу.

                case ActionType.PowerStrike:
                    if (sin > 25f && context.NearbyEnemies > 0)
                    {
                        score += 30f + sin * 0.25f;
                        if (context.TargetBackExposed) score += 20f;
                    }
                    break;

                case ActionType.Berserk:
                    // Берсерк меняет защиту на силу. Гневному это кажется
                    // выгодной сделкой ровно тогда, когда врагов больше
                    // одного — то есть когда защита всё равно не спасёт.
                    if (sin > 55f && context.NearbyEnemies >= 2)
                    {
                        score += 45f + sin * 0.35f;
                        if (context.Surrounded) score += 15f;
                    }
                    break;
            }

            // Гнев не считает силы: усталость его не останавливает,
            // а раззадоривает. Единственный голос, который на неё
            // отвечает прибавкой, а не убавкой.
            if (action == ActionType.Attack && sin > 40f && context.IsExhausted)
                score += _config.WrathAttackFatigueIgnore;

            return score * Weight;
        }

        /// <summary>
        /// Мирная миссия. По таблице гневный убивает: злобный вырезает
        /// всех, прочие ограничиваются путником. Который из двух —
        /// решает Мораль, поэтому здесь оба поднимаются вместе.
        /// </summary>
        public float EvaluateMission(Soul soul, MissionContext context, MissionAction action)
        {
            float sin = soul.Get(SinType.Wrath) * _config.MissionSinScale;

            switch (action)
            {
                // Обычный гнев бьёт одного; вырезать всех — это уже
                // не гнев, а злоба, и добавляет её Мораль.
                case MissionAction.KillTraveler:  return sin;
                case MissionAction.KillEveryone:  return sin * 0.8f;
                case MissionAction.DestroyAltar:  return sin * 0.4f;
                case MissionAction.IgnoreVillage: return -sin;
                case MissionAction.HelpVillage:   return -sin * 0.6f;

                // Обоз. Свидетелей не оставляют, а «взять и отпустить» —
                // недоделанное дело.
                case MissionAction.TakeEverything:       return sin;
                case MissionAction.TakePeople:           return sin * 0.2f;
                case MissionAction.TakeGoodsSparePeople: return -sin * 0.4f;
                case MissionAction.LetThemPass:          return -sin;

                default:                          return 0f;
            }
        }

    }
}
