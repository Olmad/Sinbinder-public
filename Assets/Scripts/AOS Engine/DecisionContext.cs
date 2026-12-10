// Assets/Scripts/AOS Engine/DecisionContext.cs
// Перевод: текст через Loc
using System.Collections.Generic;
using Sinbinder.Gameplay;
using Sinbinder.Inventory;

namespace Sinbinder.AOS
{
    public class DecisionContext
    {
        /// <summary>
        /// Копия положения — для пересчёта «от противного» (<see cref="Counterfactual"/>).
        /// Неглубокая: списки общие, и тот, кто меняет список, заменяет его,
        /// а не правит на месте.
        /// </summary>
        public DecisionContext Copy() => (DecisionContext)MemberwiseClone();

        public float CurrentHP;
        public float MaxHP;
        public int NearbyEnemies;

        /// <summary>
        /// Враги в поле зрения — дальше, чем «рядом», но видны. Нужны погоне:
        /// до 24 сентября «атаковать» попадало в бюллетень, только когда враг
        /// ближе десяти метров, и отбежавший на двенадцать для голосования
        /// переставал существовать. Автор: «враждебные воины не бегут
        /// в погоню». Гнать ли — решает голос (Гнев и Гордыня гонят, Уныние
        /// нет); «бежать» по-прежнему только от тех, кто рядом.
        /// </summary>
        public int EnemiesInSight;

        public int NearbyAllies;
        public bool AllyInDanger;
        public int NearbyLoot;
        public float DangerLevel;
        // Supplied by the context builder when danger includes a health term.
        public float? DangerAtFullHealth;
        public bool HasCommand;
        public string CommandType;
        public int UnpaidMissions;
        public Warrior TargetWarrior;

        // Stable identity of the rescue candidate evaluated by the voices.
        public string RescueTargetId;

        // One of the visible hostile warriors has an ID recorded as my killer.
        // Separate from TargetWarrior, which is a wounded ally.
        public bool KnownMurdererInSight;
        public Warrior Commander;

        /// <summary>
        /// Враг рядом зовёт на себя (<see cref="Gameplay.Provocation"/>).
        /// Читают модули грехов: гневный и гордый ведутся, жадный,
        /// завистливый и ленивый — нет. Отдельно от <see cref="Provoker"/>,
        /// чтобы стенд мог ставить его без тела.
        /// </summary>
        public bool Provoked;

        /// <summary>Кто зовёт. Пусто — никто.</summary>
        public Warrior Provoker;
        public float RelationshipWithCommander;
        public List<MemoryRecord> RecentMemories;
        public bool EnemyIsUndead;
public bool EnemyIsPlant;
public bool EnemyIsBeast;
public bool EnemyIsBandit;
public bool EnemyIsHunter;
public bool EnemyIsMagister;
public bool EnemyIsPrisoner;
public bool BrotherNearby;
public bool AllyDamagedRecently;
public bool LastAlive;

        // ---------- положение на поле ----------
        // Пол игры: величины, которые есть у боя сами по себе, и которые
        // при этом читают модули личности. Механика, которую грехи не
        // читают, была бы второй игрой сбоку.

        /// <summary>Насколько воин вымотан, 0…1.</summary>
        public float Fatigue;

        /// <summary>Сил почти не осталось.</summary>
        public bool IsExhausted;

        /// <summary>Со сколькими противниками воин сцеплен в ближнем бою.</summary>
        public int EngagedWith;

        /// <summary>Сцеплен хотя бы с одним: уйти отсюда стоит удара вслед.</summary>
        public bool IsEngaged;

        /// <summary>Двое и больше: защита падает.</summary>
        public bool Surrounded;

        /// <summary>У ближайшей цели открыта спина.</summary>
        public bool TargetBackExposed;

        /// <summary>
        /// Приказ уводит из боя. Гордыня и Верность читают именно это,
        /// а не строку CommandType: модуль не должен разбирать приказы
        /// игрока по названию.
        /// </summary>
        public bool CommandLeavesFight;

        /// <summary>
        /// Приказ был именно «отходи», а не «иди туда».
        ///
        /// Единственный приказ, который исполняется и бегством: воин,
        /// побежавший от врага, когда велено отходить, сделал то, о чём
        /// просили. Отсюда это поле читает резолвер, решая, был ли отказ.
        /// </summary>
        public bool CommandIsFallBack;

        /// <summary>
        /// Сделал ли воин то, о чём просили, — даже если выбрал это
        /// по своей причине, а не из послушания.
        ///
        /// Приказ «в атаку» гневному, который и так рвётся драться,
        /// раньше засчитывался отказом: голосование выбирало Attack,
        /// а не ObeyCommand, и воин с командиром получали обоюдную
        /// память о непослушании за то, что приказ был исполнен.
        /// На прогоне таких ложных отказов оказалось около восьмой части.
        ///
        /// Для отхода это уже было разобрано (Flee при CommandIsFallBack).
        /// Здесь то же правило распространено на остальные приказы.
        /// </summary>
        public bool SatisfiedBy(ActionType action)
        {
            if (!HasCommand) return false;
            if (action == ActionType.ObeyCommand) return true;

            switch (CommandType)
            {
                case "Attack":   return action == ActionType.Attack;
                case "Hold":     return action == ActionType.Idle;
                case "Defend":   return action == ActionType.Idle || action == ActionType.Attack;
                case "FallBack": return action == ActionType.Flee;
                // Драка по дороге — это и есть атака с ходу.
                case "AttackMove": return action == ActionType.Attack;
                default:         return CommandIsFallBack && action == ActionType.Flee;
            }
        }

        /// <summary>
        /// Громкость приказа: 1 — сказан рядом, в полную силу; меньше —
        /// издали (голос Греховода, docs/31-VOICE.md). Читают верность,
        /// гордыня и уныние — каждый по-своему. Без приказа — 1.
        /// </summary>
        public float CommandVolume = 1f;

        /// <summary>
        /// Тот же приказ повторён: тот же вид, та же точка, недавно (Warrior.CommandRepeats).
        /// Рычаг для особенности «Свободный» — с первого раза не слышит (Traits, 26.11).
        /// </summary>
        public bool CommandRepeated;

        /// <summary>Тот же приказ снова через считаные секунды — окрик, щелчки подряд («Не терпит окрика»).</summary>
        public bool CommandNagged;

        /// <summary>Чей приказ (54-TUG.md): имя Греховода; пусто — Греховод один, как в демо.</summary>
        public string CommandLord;

        /// <summary>
        /// Верность воина к отдавшему приказ (<see cref="Core.Allegiance"/>); −1 — не названный:
        /// голос верности берёт верность души, как было всегда.
        /// </summary>
        public float LordLoyalty = -1f;

        /// <summary>Приказ — патруль: ходить маршрутом (docs/33-COMMANDS.md).</summary>
        public bool CommandIsPatrol;

        /// <summary>Приказ — атака с ходу: идти и бить всех по дороге.</summary>
        public bool CommandIsAttackMove;

        /// <summary>
        /// Приказ ведёт в драку: бить врага или атака с ходу. По нему
        /// объяснение узнаёт отказ жадного с карманом (docs/34-GEAR.md §9.3).
        /// </summary>
        public bool CommandIntoFight;

        // Предметы, которые несёт воин
        public List<InventoryItem> CarriedItems = new List<InventoryItem>();

        /// <summary>
        /// Золото в личном кармане воина (docs/34-GEAR.md §9.3). Читает
        /// Жадность: кому есть что терять, тот бережёт себя.
        /// </summary>
        public int PocketGold;

        // Сюжетные перки воина. Читает PerkResolver.
        public List<Sinbinder.Core.NarrativePerk> AvailableNarrativePerks
            = new List<Sinbinder.Core.NarrativePerk>();
    }
}
