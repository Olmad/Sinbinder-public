// Assets/Scripts/AOS Engine/CombatDecisionContext.cs
// Перевод: текст через Loc
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Sinbinder.Core;
using Sinbinder.Gameplay;

namespace Sinbinder.AOS
{
    public static class CombatDecisionContext
    {
        /// <summary>
        /// Положение, как если бы приказ этого вида только что отдали, — для
        /// прогноза на панели приказов (docs/35-CRITIQUE.md п. 5): тот же
        /// сбор, но признаки приказа — от кнопки, а не от нынешнего приказа
        /// воина. <paramref name="muffle"/> — сколько голоса съела даль.
        /// </summary>
        public static DecisionContext Imagine(Warrior warrior, CommandKind kind, float muffle)
        {
            var context = Create(warrior, kind == CommandKind.None ? "" : kind.ToString());
            context.CommandLeavesFight = kind == CommandKind.FallBack || kind == CommandKind.Move
                                      || kind == CommandKind.Patrol;
            context.CommandIsFallBack = kind == CommandKind.FallBack;
            context.CommandVolume = 1f - Mathf.Clamp01(muffle);
            context.CommandIsPatrol = kind == CommandKind.Patrol;
            context.CommandIsAttackMove = kind == CommandKind.AttackMove;
            context.CommandIntoFight = kind == CommandKind.Attack || kind == CommandKind.AttackMove;
            return context;
        }

        public static DecisionContext Create(Warrior warrior, string commandType = "")
        {
            // Используем CombatManager вместо FindObjectsOfType
            var enemies = GetNearbyEnemies(warrior);
            var allies = GetNearbyAllies(warrior);
            var loot = GetNearbyLoot(warrior);

            Warrior targetAlly = null, rescueTarget = null;
            float nearestRescue = float.MaxValue;
            foreach (var ally in allies)
            {
                if (targetAlly == null && ally.HP < ally.MaxHP * 0.5f)
                    targetAlly = ally;
                if (ally.HP >= ally.MaxHP * 0.3f) continue;
                float distance = Vector3.Distance(warrior.transform.position, ally.transform.position);
                if (distance >= nearestRescue) continue;
                nearestRescue = distance;
                rescueTarget = ally;
            }

            float relationshipWithCommander = 50f;
            Warrior commander = null;
            if (warrior.Team == Team.Player)
            {
                commander = GetCommander(warrior);
                if (commander != null)
                    relationshipWithCommander = warrior.Relationships.GetRelationship(warrior.Id, commander.Id);
            }
            var context = new DecisionContext
            {
                CurrentHP = warrior.HP,
                MaxHP = warrior.MaxHP,
                NearbyEnemies = enemies.Count,
                EnemiesInSight = GetNearbyEnemies(warrior, SightRadius).Count,
                NearbyAllies = allies.Count,
                AllyInDanger = rescueTarget != null,
                NearbyLoot = loot.Count,
                DangerLevel = CalculateDanger(enemies.Count, warrior.MaxHP > 0f ? warrior.HP / warrior.MaxHP : 1f),
                DangerAtFullHealth = CalculateDanger(enemies.Count, 1f),
                HasCommand = !string.IsNullOrEmpty(commandType),
                CommandType = commandType,
                UnpaidMissions = warrior.UnpaidMissions,
                TargetWarrior = rescueTarget ?? targetAlly,
                RescueTargetId = rescueTarget != null ? rescueTarget.Id : null,
                RelationshipWithCommander = relationshipWithCommander,
                RecentMemories = MemoryProcessor.Instance?.GetMemories(warrior) ?? new List<MemoryRecord>(),
                Commander = commander // ← новое поле
            };

            // Match the soul's grievance with actual visible enemy IDs, not with any nearby target.
            // TargetWarrior refers to a wounded ally and must not be used for revenge.
            var visibleEnemies = GetNearbyEnemies(warrior, SightRadius);
            context.KnownMurdererInSight = visibleEnemies.Any(enemy => enemy != null && !enemy.IsDead
                && context.RecentMemories.Any(memory => memory != null
                    && memory.EventType == "MurderedMe" && memory.TargetID == enemy.Id));

            // Положение на поле: усталость, зацепление, открытая спина.
            var fatigue = warrior.GetComponent<Fatigue>();
            if (fatigue != null)
            {
                context.Fatigue = fatigue.Spent;
                context.IsExhausted = fatigue.IsExhausted;
            }

            var engagement = warrior.GetComponent<Engagement>();
            if (engagement != null)
            {
                context.EngagedWith = engagement.Count;
                context.IsEngaged = engagement.IsEngaged;
                context.Surrounded = engagement.IsSurrounded;
            }

            // Зовёт ли кто-то из врагов на себя (Provocation): читают модули
            // грехов и вопрос «кого бить» (BehaviourResolver.TakesBait).
            context.Provoker = Provocation.Nearest(warrior);
            context.Provoked = context.Provoker != null;

            // Разбор приказа один раз здесь, чтобы модули личности читали
            // готовые признаки, а не сравнивали название приказа со строкой.
            var command = warrior.Command;
            context.CommandLeavesFight = command.IsSet && command.LeadsAwayFromFight;
            context.CommandIsFallBack = command.Kind == CommandKind.FallBack;
            context.CommandVolume = command.IsSet ? 1f - command.Muffle : 1f;
            context.CommandRepeated = command.IsSet && warrior.CommandRepeats > 0;
            context.CommandNagged = context.CommandRepeated && warrior.CommandRepeatGap < Warrior.NagWindow;
            // Чей приказ и насколько воин верен именно ему (54-TUG.md); −1 — Греховод один, как в демо.
            context.CommandLord = command.Lord;
            context.LordLoyalty = command.IsSet
                ? Core.Allegiance.Of(warrior.Id, warrior.Loyalty, command.Lord) : -1f;
            context.CommandIsPatrol = command.Kind == CommandKind.Patrol;
            context.CommandIsAttackMove = command.Kind == CommandKind.AttackMove;
            context.CommandIntoFight = command.Kind == CommandKind.Attack
                                    || command.Kind == CommandKind.AttackMove;

            // Есть ли рядом противник, которого можно ударить в спину.
            foreach (var enemy in enemies)
            {
                if (enemy == null || enemy.IsDead) continue;
                if (Facing.IsFromBehind(enemy.transform, warrior.transform.position))
                {
                    context.TargetBackExposed = true;
                    break;
                }
            }

            // Типы противников. Пока читаются по оболочке и по имени;
            // когда у врагов появятся теги, переехать на них.
            context.EnemyIsUndead = enemies.Any(e => e.Shell == ShellType.Skeleton || e.Shell == ShellType.Zombie);
            context.EnemyIsPlant = enemies.Any(e => e.Shell == ShellType.Golem);
            context.EnemyIsBeast = enemies.Any(e => e.Shell == ShellType.Ghost);
            context.EnemyIsBandit = enemies.Any(e => e.DisplayName.Contains("Бандит"));
            // Охотник — любой чин Ордена (Trades.OfOrder), а не имя: с 16 октября
            // у охотников свои имена («Ансельм»), и по строке их не узнать.
            // До того «Охотником» по имени были двое из четырёх видов —
            // ловчий и инквизитор под проверку не попадали.
            context.EnemyIsHunter = enemies.Any(e => e.Soul != null && Trades.OfOrder(e.Soul.Trade));
            context.EnemyIsMagister = enemies.Any(e => e.DisplayName.Contains("Магистр"));
            context.EnemyIsPrisoner = enemies.Any(e => e.DisplayName.Contains("Заключённый"));

            // Брат рядом: перк "Брат по оружию" есть и у воина, и у кого-то из своих.
            if (warrior.Soul.Memory?.NarrativePerks != null
                && warrior.Soul.Memory.NarrativePerks.Exists(p => p.PerkName == "Брат по оружию"))
            {
                context.BrotherNearby = allies.Any(a => a != warrior
                    && a.Soul.Memory?.NarrativePerks != null
                    && a.Soul.Memory.NarrativePerks.Exists(p => p.PerkName == "Брат по оружию"));
            }

            // Последний живой: рядом не осталось своих на ногах.
            context.LastAlive = allies.Count == 0 && !warrior.IsDead;

            // Своего рядом только что ранили (особенность «Мстит за своих», перк «Скорбящий отец»).
            // До 26.11 поле не заполнял никто, и перк не срабатывал ни разу.
            foreach (var a in allies)
                if (a != null && a != warrior && a.TryGetComponent<Damageable>(out var body)
                    && Time.time - body.LastHitAt < Traits.AllyHurtWindow)
                { context.AllyDamagedRecently = true; break; }

            // Искушает то, что воин несёт сам. Раньше сюда шёл общий мешок
            // Греховода, и «дать золочёный клинок жадному» соблазняло им
            // весь отряд разом — рычаг был не про этого воина, а про всех.
            context.CarriedItems = new List<Inventory.InventoryItem>(warrior.Carried);
            context.PocketGold = warrior.PocketGold;

            // Прокидываем сюжетные перки
            if (warrior.Soul.HasMemory && warrior.Soul.Memory.NarrativePerks.Count > 0)
            {
                context.AvailableNarrativePerks = warrior.Soul.Memory.NarrativePerks;
            }

            return context;
        }

        /// <summary>
        /// Докуда видно врага. Дальше «рядом» (десять метров): на этом
        /// расстоянии не страшно и не тесно, но гнаться уже есть за кем.
        /// Цель для удара ищется в том же радиусе
        /// (<see cref="AOSWarriorWrapper.FindBestTarget"/>): видеть врага,
        /// за которым нельзя пойти, — то же самое, что не видеть.
        /// </summary>
        public const float SightRadius = 30f;

        /// <summary>
        /// Враги и свои — с точки зрения самого воина.
        ///
        /// До 24 сентября здесь стояли <c>GetAliveEnemies</c> и
        /// <c>GetAliveAllies</c>: «враги игрока» и «свои игрока» для любого,
        /// кто спросит. Для отряда это совпадало, а охотники решали по
        /// перевёрнутой картине: товарищей считали врагами, а наш отряд —
        /// своими. Их опасность росла от собственного строя, а «союзник
        /// в беде» был нашим раненым. Никакая проверка этого не видела:
        /// стенд кормит модули готовым контекстом, а бой шёл, потому что
        /// удар ищет цель правильно (<c>GetEnemies</c>).
        /// </summary>
        private static List<Warrior> GetNearbyEnemies(Warrior self, float radius = 10f)
        {
            List<Warrior> result = new();
            if (CombatManager.Instance == null) return result;

            foreach (var dmg in CombatManager.Instance.GetEnemies(self.gameObject))
            {
                if (dmg == null || dmg.IsDead || dmg.Warrior == null) continue;
                if (Vector3.Distance(self.transform.position, dmg.transform.position) < radius)
                    result.Add(dmg.Warrior);
            }
            return result;
        }

        private static List<Warrior> GetNearbyAllies(Warrior self)
        {
            List<Warrior> result = new();
            if (CombatManager.Instance == null) return result;

            foreach (var dmg in CombatManager.Instance.GetAllies(self.gameObject))
            {
                if (dmg == null || dmg.IsDead || dmg.Warrior == null || dmg.Warrior == self) continue;
                if (Vector3.Distance(self.transform.position, dmg.transform.position) < 10f)
                    result.Add(dmg.Warrior);
            }
            return result;
        }

        private static List<HarvestableBody> GetNearbyLoot(Warrior self)
        {
            List<HarvestableBody> result = new();
            if (CombatManager.Instance == null) return result;

            foreach (var body in CombatManager.Instance.BodiesOnField)
            {
                if (body == null || !body.CanLoot(self)) continue;
                if (Vector3.Distance(self.transform.position, body.transform.position) < HarvestableBody.LootSearchRadius)
                    result.Add(body);
            }
            return result;
        }

        private static float CalculateDanger(int nearbyEnemies, float healthFraction)
        {
            if (nearbyEnemies == 0) return 0f;
            float enemyRatio = Mathf.Clamp01(nearbyEnemies / 3f);
            return Mathf.Clamp01((1f - healthFraction + enemyRatio) / 2f);
        }

        private static Warrior GetCommander(Warrior warrior)
        {
            if (CombatManager.Instance == null) return null;
            foreach (var dmg in CombatManager.Instance.GetAliveAllies())
            {
                if (dmg.Warrior != null && dmg.Warrior.IsCommander && dmg.Warrior.Team == warrior.Team)
                    return dmg.Warrior;
            }
            return null;
        }
    }
}
