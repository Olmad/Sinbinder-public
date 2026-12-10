// Assets/Scripts/AOS Engine/Counterfactual.cs
// Перевод: текст через Loc
using System;
using System.Collections.Generic;
using UnityEngine;
using Sinbinder.Core;
using Sinbinder.Inventory;

namespace Sinbinder.AOS
{
    /// <summary>
    /// Tests whether removing an input or silencing a voice would make the chosen
    /// action satisfy the same order. A successful comparison is one sufficient
    /// change in this calculation.
    /// </summary>
    public static class Counterfactual
    {
        public static bool Enabled { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Rearm() => Enabled = false;

        /// <summary>Причины, которые можно убрать из положения по одной.</summary>
        public enum Factor
        {
            None,
            Distance,      // приказ издали (голос Греховода)
            Debt,          // не заплатили
            Pocket,        // есть что терять
            Temptation,    // вещь тянет в другую сторону
            Loot,          // добыча рядом
            Patrol,        // скучный приказ
            AllyInDanger,  // свой в беде
            Wounds,        // ранен
            Surrounded,    // обступили
            Fatigue,       // устал
            Murderer,      // его убийца на глазах (сон, 05.11: «игра должна показать, что она не скриптовая»)
        }

        /// <summary>
        /// Порядок проверки — он же порядок выбора, если решают несколько
        /// причин поодиночке: сперва то, что игрок исправит сам и сразу.
        /// </summary>
        private static readonly Factor[] Order =
        {
            Factor.Distance, Factor.Murderer, Factor.Debt, Factor.Pocket, Factor.Temptation, Factor.Loot,
            Factor.Patrol, Factor.AllyInDanger, Factor.Wounds, Factor.Surrounded, Factor.Fatigue,
        };

        /// <summary>Есть ли эта причина в положении вообще.</summary>
        public static bool Present(DecisionContext c, Factor f)
        {
            switch (f)
            {
                case Factor.Distance:     return c.HasCommand && c.CommandVolume < 1f;
                case Factor.Debt:         return c.UnpaidMissions > 0;
                case Factor.Pocket:       return c.PocketGold > 0;
                case Factor.Temptation:   return c.CarriedItems != null && c.CarriedItems.Exists(HasInfluence);
                case Factor.Loot:         return c.NearbyLoot > 0;
                case Factor.Patrol:       return c.CommandIsPatrol;
                case Factor.AllyInDanger: return c.AllyInDanger;
                case Factor.Wounds:       return c.MaxHP > 0f && c.CurrentHP < c.MaxHP * 0.6f;
                case Factor.Surrounded:   return c.Surrounded;
                case Factor.Fatigue:      return c.Fatigue > 0.2f || c.IsExhausted;
                case Factor.Murderer:     return c.KnownMurdererInSight;
                default:                  return false;
            }
        }

        private readonly struct Intervention
        {
            public readonly Factor Factor;
            public readonly int? ItemSlot;

            public Intervention(Factor factor, int? itemSlot = null)
            {
                Factor = factor;
                ItemSlot = itemSlot;
            }
        }

        private static bool HasInfluence(InventoryItem item)
            => item != null && !Mathf.Approximately(item.TemptationValue, 0f);

        /// <summary>Copies the input and changes the fields belonging to the tested factor.</summary>
        public static DecisionContext Without(DecisionContext context, Factor factor)
            => Without(context, new Intervention(factor));

        internal static DecisionContext Without(DecisionContext context, Decision decision)
        {
            var changed = Without(context, new Intervention(decision.Decisive, decision.DecisiveItemSlot));
            return decision.DecisiveAlso == Factor.None ? changed
                : Without(changed, new Intervention(decision.DecisiveAlso, decision.DecisiveAlsoItemSlot));
        }

        private static DecisionContext Without(DecisionContext context, Intervention change)
        {
            var changed = context.Copy();
            switch (change.Factor)
            {
                case Factor.Distance: changed.CommandVolume = 1f; break;
                case Factor.Debt: changed.UnpaidMissions = 0; break;
                case Factor.Pocket: changed.PocketGold = 0; break;
                case Factor.Loot: changed.NearbyLoot = 0; break;
                case Factor.Patrol:
                    changed.CommandIsPatrol = false;
                    if (changed.CommandType == "Patrol") changed.CommandType = "Move";
                    break;
                case Factor.AllyInDanger:
                    changed.AllyInDanger = false;
                    changed.RescueTargetId = null;
                    changed.TargetWarrior = null;
                    break;
                case Factor.Wounds:
                    changed.CurrentHP = changed.MaxHP;
                    changed.DangerLevel = changed.DangerAtFullHealth ?? changed.DangerLevel;
                    break;
                case Factor.Surrounded:
                    changed.Surrounded = false;
                    changed.EngagedWith = Math.Min(changed.EngagedWith, 1);
                    changed.IsEngaged = changed.EngagedWith > 0;
                    break;
                case Factor.Fatigue: changed.Fatigue = 0f; changed.IsExhausted = false; break;
                case Factor.Murderer: changed.KnownMurdererInSight = false; break;
                case Factor.Temptation:
                    if (context.CarriedItems == null) break;
                    var carried = new List<InventoryItem>(context.CarriedItems);
                    // Keep slot indexes stable when composing two interventions.
                    for (int i = 0; i < carried.Count; i++)
                        if (HasInfluence(carried[i]) && (!change.ItemSlot.HasValue || i == change.ItemSlot.Value))
                            carried[i] = null;
                    changed.CarriedItems = carried;
                    break;
            }
            return changed;
        }

        private static bool HasRefusalBaseline(DecisionContext context, Func<DecisionContext, bool> obeys)
            => context != null && context.HasCommand && obeys != null && !obeys(context);

        private static List<Intervention> Available(DecisionContext context, bool inspectItems)
        {
            var changes = new List<Intervention>();
            foreach (var factor in Order)
            {
                if (!Present(context, factor)) continue;
                if (factor != Factor.Temptation || !inspectItems)
                {
                    changes.Add(new Intervention(factor));
                    continue;
                }

                int itemCount = 0;
                for (int i = 0; i < context.CarriedItems.Count; i++)
                {
                    if (!HasInfluence(context.CarriedItems[i])) continue;
                    changes.Add(new Intervention(Factor.Temptation, i));
                    itemCount++;
                }

                if (itemCount > 1) changes.Add(new Intervention(Factor.Temptation));
            }
            return changes;
        }

        private static (Intervention first, Intervention second) Find(DecisionContext context,
            Func<DecisionContext, bool> obeys, bool inspectItems, bool includePairs)
        {
            var changes = Available(context, inspectItems);
            foreach (var change in changes)
                if (obeys(Without(context, change))) return (change, default);
            if (!includePairs) return default;

            for (int i = 0; i < changes.Count; i++)
            {
                var first = changes[i];
                var withoutFirst = Without(context, first);
                for (int j = i + 1; j < changes.Count; j++)
                {
                    var second = changes[j];
                    // The group already includes each individual item.
                    if (first.Factor == second.Factor && (!first.ItemSlot.HasValue || !second.ItemSlot.HasValue))
                        continue;
                    if (obeys(Without(withoutFirst, second))) return (first, second);
                }
            }
            return default;
        }

        internal static bool WeighFactors(DecisionContext context, Func<DecisionContext, bool> obeys, ref Decision decision)
        {
            decision.Weighed = false;
            decision.Decisive = decision.DecisiveAlso = Factor.None;
            decision.DecisiveItemSlot = decision.DecisiveAlsoItemSlot = null;
            decision.DecisiveItemName = decision.DecisiveAlsoItemName = null;
            decision.DecisiveTrait = decision.DecisiveVoice = null;
            if (!HasRefusalBaseline(context, obeys)) return false;

            decision.Weighed = true;
            var (first, second) = Find(context, obeys, inspectItems: true, includePairs: true);
            decision.Decisive = first.Factor;
            decision.DecisiveAlso = second.Factor;
            decision.DecisiveItemSlot = first.ItemSlot;
            decision.DecisiveAlsoItemSlot = second.ItemSlot;
            if (first.ItemSlot.HasValue)
                decision.DecisiveItemName = context.CarriedItems[first.ItemSlot.Value].Name;
            if (second.ItemSlot.HasValue)
                decision.DecisiveAlsoItemName = context.CarriedItems[second.ItemSlot.Value].Name;
            return true;
        }

        // The benchmark's factor-only API considers equipment as a group.
        public static Factor Decisive(DecisionContext context, Func<DecisionContext, bool> obeys)
            => HasRefusalBaseline(context, obeys)
                ? Find(context, obeys, inspectItems: false, includePairs: false).first.Factor
                : Factor.None;

        public static bool DecisivePair(DecisionContext context, Func<DecisionContext, bool> obeys,
            out Factor first, out Factor second)
        {
            first = second = Factor.None;
            if (!HasRefusalBaseline(context, obeys)) return false;
            var pair = Find(context, obeys, inspectItems: false, includePairs: true);
            if (pair.second.Factor == Factor.None) return false;
            first = pair.first.Factor;
            second = pair.second.Factor;
            return true;
        }

        /// <summary>Checks the dominant spectrum first, followed by the other voices.</summary>
        public static IEnumerable<string> Voices(SinType? own)
        {
            string dominant = own?.ToString();
            if (Array.IndexOf(VoiceOrder, dominant) >= 0) yield return dominant;
            foreach (var id in VoiceOrder)
                if (id != dominant) yield return id;
        }

        private static readonly string[] VoiceOrder =
        {
            "Greed", "Pride", "Wrath", "Envy", "Lust", "Gluttony", "Sloth",
            "Patience", "Fear", "Loyalty", "Morality", "Memory", "Virtue",
        };

        /// <summary>
        /// Returns the first tested voice whose removal changed the choice.
        /// </summary>
        public static string DecisiveVoice(IEnumerable<string> voices, Func<string, bool> obeysWithout)
        {
            if (voices == null || obeysWithout == null) return null;
            foreach (var id in voices)
                if (obeysWithout(id)) return id;
            return null;
        }

        /// <summary>
        /// Причина словами — в мужском роде, как все причины; род наводит
        /// <see cref="PhraseGenerator"/> на выходе. Глаголы, несущие род, —
        /// парами. Чисел нет.
        /// </summary>
        public static string Phrase(Factor f, DecisionContext c, SinType? sin, Gender gender)
        {
            string P(string he, string she) => Grammar.Pick(gender, he, she);

            switch (f)
            {
                case Factor.Distance:
                    // Как даль звучит для характера — прежние слова голоса.
                    if (sin == SinType.Pride) return Loc.T("приказ крикнули издали, а он не из тех, кого зовут криком");
                    if (sin == SinType.Sloth) return P(Loc.T("он сделал вид, что не расслышал"), Loc.T("она сделала вид, что не расслышала"));
                    return Loc.T("Греховод был далеко — приказ еле долетел");

                case Factor.Debt:
                    if (c.UnpaidMissions > 3) return Loc.T("ему не платили вылазку за вылазкой");
                    if (c.UnpaidMissions == 3) return Loc.T("ему не платили третью вылазку подряд");
                    if (c.UnpaidMissions == 2) return Loc.T("ему не платили вторую вылазку подряд");
                    return Loc.T("ему до сих пор не заплатили");

                case Factor.Pocket:     return Loc.T("ему есть что терять — карман не пустой");
                case Factor.Temptation: return Loc.T("в расчёте учитывалось снаряжение");
                case Factor.Loot:       return Loc.T("добыча лежала слишком близко");
                case Factor.Patrol:     return Loc.T("ходить туда-сюда ему скучно");
                case Factor.AllyInDanger: return Loc.T("рядом свой был в беде");
                case Factor.Wounds:
                    return c.MaxHP > 0f && c.CurrentHP < c.MaxHP * 0.3f
                        ? Loc.T("на нём нет живого места") : Loc.T("он ранен и бережёт себя");
                case Factor.Surrounded: return Loc.T("его обступили со всех сторон");
                // Ступенями, по правде: причина включается, когда потрачена
                // пятая часть сил, и «на исходе» на трёх четвертях было ложью —
                // в мирном лагере после прогулки (кадр описи 46-UI, 12).
                case Factor.Fatigue:
                    if (c.IsExhausted) return P(Loc.T("он выдохся и больше не может"), Loc.T("она выдохлась и больше не может"));
                    if (c.Fatigue > 0.5f) return Loc.T("силы у него на исходе");
                    return P(Loc.T("он устал"), Loc.T("она устала"));
                case Factor.Murderer:
                    return P(Loc.T("его убийцы у него на глазах"), Loc.T("её убийцы у неё на глазах"));
                default: return "";
            }
        }

        internal static string Describe(Decision decision)
        {
            string first = Describe(decision.Decisive, decision.DecisiveItemName);
            if (decision.DecisiveAlso == Factor.None) return first;
            return Loc.F("{0} и {1}", first, Describe(decision.DecisiveAlso, decision.DecisiveAlsoItemName));
        }

        private static string Describe(Factor factor, string itemName)
        {
            switch (factor)
            {
                case Factor.Distance:     return Loc.T("при полной слышимости приказа");
                case Factor.Debt:         return Loc.T("без долга за вылазки");
                case Factor.Pocket:       return Loc.T("при пустом кармане");
                case Factor.Temptation:   return string.IsNullOrEmpty(itemName)
                    ? Loc.T("без влияния снаряжения")
                    : Loc.F("без влияния предмета «{0}»", Loc.Name(itemName));
                case Factor.Loot:         return Loc.T("без добычи поблизости");
                case Factor.Patrol:       return Loc.T("при разовом перемещении вместо патруля");
                case Factor.AllyInDanger: return Loc.T("без союзника, которому требовалось спасение");
                case Factor.Wounds:       return Loc.T("при полном здоровье воина");
                case Factor.Surrounded:   return Loc.T("без окружения");
                case Factor.Fatigue:      return Loc.T("при полном запасе сил");
                case Factor.Murderer:     return Loc.T("если бы его убийцы скрылись из виду");
                default:                  return "";
            }
        }
    }
}
