// Перевод: текст через Loc
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Sinbinder.Core;

namespace Sinbinder.Gameplay
{
    public class CombatManager : MonoBehaviour
    {
        public static CombatManager Instance { get; private set; }

        private List<Damageable> _playerUnits = new();
        private List<Damageable> _enemyUnits = new();
        private readonly List<Damageable> _neutralUnits = new();
        private List<HarvestableBody> _bodiesOnField = new();
        private readonly BattleEndGate _battleEndGate = new BattleEndGate();
        private readonly List<HarvestableBody> _battleBodies = new();
        private Scene _battleScene;
        private PersonalExpedition _battleVisit;
        private bool _battleTug;

        public System.Action<Damageable, GameObject> OnAnyDeath;
        public System.Action OnUnitsChanged;
        internal event System.Action<BattleResult> OnBattleResolved;

        public List<HarvestableBody> BodiesOnField => _bodiesOnField;

        void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
                HarvestableBody.SetActiveMapKey(PersonalExpedition.CurrentMapKey);
                HarvestableBody.RegisterExistingWorldBodies(
                    Object.FindObjectsByType<HarvestableBody>(FindObjectsSortMode.None));
                ReplaceWorldBodies(HarvestableBody.WorldBodiesSnapshot());
            }
            else Destroy(gameObject);
        }

        void OnEnable() => SceneManager.activeSceneChanged += ActiveSceneChanged;
        void OnDisable() => SceneManager.activeSceneChanged -= ActiveSceneChanged;

        private static void ActiveSceneChanged(Scene previous, Scene next)
            => HarvestableBody.SetActiveMapKey(next.name);

        internal void ReplaceWorldBodies(List<HarvestableBody> bodies)
        {
            _bodiesOnField.RemoveAll(body => body == null || body.IsWorldBody);
            if (bodies == null) return;
            foreach (var body in bodies)
                if (body != null && !_bodiesOnField.Contains(body))
                    _bodiesOnField.Add(body);
        }

        public void RegisterPlayerUnit(Damageable unit) => Register(unit, _playerUnits);
        public void RegisterEnemyUnit(Damageable unit) => Register(unit, _enemyUnits);
        public void RegisterNeutralUnit(Damageable unit) => Register(unit, _neutralUnits);

        private void Register(Damageable unit, List<Damageable> destination)
        {
            if (unit == null || unit.IsDead || unit.HasRetreated) return;
            if (destination.Contains(unit)
                && (destination == _playerUnits || !_playerUnits.Contains(unit))
                && (destination == _enemyUnits || !_enemyUnits.Contains(unit))
                && (destination == _neutralUnits || !_neutralUnits.Contains(unit))) return;
            RemoveFromTeams(unit);
            destination.Add(unit);
            ObserveBattleRoster();
            OnUnitsChanged?.Invoke();
        }

        private bool RemoveFromTeams(Damageable unit)
        {
            return _playerUnits.RemoveAll(u => ReferenceEquals(u, unit))
                 + _enemyUnits.RemoveAll(u => ReferenceEquals(u, unit))
                 + _neutralUnits.RemoveAll(u => ReferenceEquals(u, unit)) > 0;
        }

        public void UnregisterUnit(Damageable unit)
        {
            if (ReferenceEquals(unit, null) || !RemoveFromTeams(unit)) return;
            ObserveBattleRoster();
            OnUnitsChanged?.Invoke();
        }

        internal void ReportEnemyRetreat(Damageable unit)
        {
            if (unit == null || unit.IsDead || !_enemyUnits.Contains(unit)) return;
            SyncBattleScope();
            if (!OnBattleMap(unit)) return;

            ObserveBattleRoster(AlliesAlive() || _battleTug, enemiesAlive: true);
            unit.ConfirmRetreat();
            RemoveFromTeams(unit);
            _battleEndGate.RecordEnemyRetreat(EnemiesAlive());
            OnUnitsChanged?.Invoke();
        }

        private void SyncBattleScope()
        {
            var scene = SceneManager.GetActiveScene();
            HarvestableBody.SetActiveMapKey(PersonalExpedition.CurrentMapKey);
            var visit = PersonalExpedition.DialogueVisit;
            bool tug = Lords.Active;
            if (scene == _battleScene && ReferenceEquals(visit, _battleVisit) && tug == _battleTug) return;

            _battleScene = scene;
            _battleVisit = visit;
            _battleTug = tug;
            _battleEndGate.Reset();
            _battleBodies.Clear();
        }

        private bool OnBattleMap(Damageable unit)
        {
            if (unit == null || !unit.gameObject.activeInHierarchy || unit.gameObject.scene != _battleScene) return false;
            return _battleVisit == null || PersonalExpedition.Travels(unit.Warrior) || _battleVisit.HasGuard(unit.Warrior);
        }

        private bool LivingOnBattleMap(Damageable unit) => OnBattleMap(unit) && !unit.IsDead;
        private bool AlliesAlive() => _playerUnits.Exists(LivingOnBattleMap);
        private bool EnemiesAlive() => _enemyUnits.Exists(LivingOnBattleMap);

        private void ObserveBattleRoster()
        {
            SyncBattleScope();
            ObserveBattleRoster(AlliesAlive() || _battleTug, EnemiesAlive());
        }

        private bool ObserveBattleRoster(bool alliesAlive, bool enemiesAlive)
        {
            bool active = _battleEndGate.RosterChanged(alliesAlive, enemiesAlive);
            if (!active) _battleBodies.Clear();
            return active;
        }

        public void UpdateTeam(Damageable unit, Team newTeam)
        {
            if (newTeam == Team.Player) RegisterPlayerUnit(unit);
            else if (newTeam == Team.Neutral) RegisterNeutralUnit(unit);
            else RegisterEnemyUnit(unit);
        }

        /// <summary>
        /// Враги спросившего. Пока ничьих нет (демо) — как всегда: два списка друг против друга.
        /// С ничьими (54-TUG.md): охотник бьёт всех; ничей — кого сам считает врагом
        /// (<see cref="Hostility"/>); Греховод и его люди — охотников и тех ничьих, кто враждует с ними.
        /// Ответ ничьему держится полсекунды (<see cref="Hostility.EnemiesOf"/>): спрашивают его десятки раз за такт.
        /// </summary>
        public List<Damageable> GetEnemies(GameObject asker)
        {
            var askerDmg = asker.GetComponent<Damageable>();
            if (askerDmg == null) return new List<Damageable>();
            if (_neutralUnits.Count == 0) return _playerUnits.Contains(askerDmg) ? _enemyUnits : _playerUnits;

            if (_enemyUnits.Contains(askerDmg))
            {
                var all = new List<Damageable>(_playerUnits.Count + _neutralUnits.Count);
                all.AddRange(_playerUnits);
                all.AddRange(_neutralUnits);
                return all;
            }
            return Hostility.EnemiesOf(askerDmg, _playerUnits, _enemyUnits, _neutralUnits);
        }

        /// <summary>
        /// Свои — с точки зрения спросившего. <see cref="GetAliveAllies"/>
        /// отвечает «свои игрока» кому угодно, и охотник, спросивший его,
        /// считал своими наш отряд (14-HANDOFF §62). Ничьему свои — те, кто верней всех
        /// тому же Греховоду; никому не верен — один.
        /// </summary>
        public List<Damageable> GetAllies(GameObject asker)
        {
            var askerDmg = asker.GetComponent<Damageable>();
            if (askerDmg == null) return new List<Damageable>();
            if (_neutralUnits.Contains(askerDmg)) return Hostility.FriendsOf(askerDmg, _neutralUnits);
            return _playerUnits.Contains(askerDmg) ? _playerUnits : _enemyUnits;
        }

        public int NeutralCount { get { _neutralUnits.RemoveAll(u => u == null || u.IsDead); return _neutralUnits.Count; } }

        /// <summary> Возвращает ближайшего живого врага в радиусе. </summary>
        public Damageable GetClosestEnemy(Vector3 position, float radius, GameObject asker)
        {
            var enemies = GetEnemies(asker);
            Damageable closest = null;
            float minDist = radius;
            foreach (var enemy in enemies)
            {
                if (enemy == null || enemy.IsDead) continue;
                float dist = Vector3.Distance(position, enemy.transform.position);
                if (dist < minDist)
                {
                    minDist = dist;
                    closest = enemy;
                }
            }
            return closest;
        }

        internal void OnUnitKilled(Damageable killed, GameObject killer)
        {
            if (killed == null || !killed.TryReportDeath()) return;
            using var cost = Core.Cost.Of("death");
            SyncBattleScope();
            var victim = killed.Warrior;
            bool lordDown = _battleTug && victim != null && Lords.Of(victim) != null;
            // Temporary allegiance effects leave the original roster intact.
            bool participant = !lordDown && OnBattleMap(killed);
            bool ally = participant && _playerUnits.Contains(killed);
            bool enemy = participant && _enemyUnits.Contains(killed);
            bool registered = RemoveFromTeams(killed);
            bool alliesAlive = AlliesAlive() || _battleTug;
            bool enemiesAlive = EnemiesAlive();
            // Observe the roster before this death, then mark what the death changed.
            bool battleActive = ObserveBattleRoster(alliesAlive || ally, enemiesAlive || enemy);
            if (ally) _battleEndGate.RecordDeath(true, alliesAlive, victim?.Id, !_battleTug && victim is SinbinderPlayer);
            if (enemy) _battleEndGate.RecordDeath(false, enemiesAlive, null, false);
            if (registered) OnUnitsChanged?.Invoke();

            // «Перетягивание»: спас, победа под началом Греховода (Favor); в демо — ничего.
            if (_battleTug && killer != null)
            {
                var attacker = killer.GetComponent<Warrior>();
                Favor.Killed(victim, attacker);
                Hostility.NoteKill(victim, attacker);
            }

            // Пал Греховод («Перетягивание», автор 28.10): ни тела для жатвы, ни души — только кошель
            // на земле, и через минуту он встаёт у трона (TugMatch).
            if (lordDown)
            {
                TugMatch.LordDown(victim);
                return;
            }
            if (victim != null)
            {
                // Resolve card escrow before the fallen wallet becomes loot.
                CardTable.Instance?.CancelForDeath(victim);
                var bodyLoot = CreateLootOnField(killed);
                if (enemy && battleActive) _battleBodies.Add(bodyLoot);
                // Direct death path: independent of watcher Update timing.
                // The bag takes tangible belongings. If LootChain is off,
                // it also receives the body's generated treasure exactly
                // once so enemies do not leave untouchable invisible loot.
                FallenBag.CreateFor(killed, bodyLoot);
            }
            if (OnAnyDeath != null)
                foreach (var d in OnAnyDeath.GetInvocationList())
                    using (Core.Cost.Of(Core.Cost.On ? "death>" + d.Method.DeclaringType?.Name : null))
                        ((System.Action<Damageable, GameObject>)d)(killed, killer);
        }

        /// <summary>
        /// Что остаётся на поле от убитого. <b>Только тело.</b>
        ///
        /// Здесь же заводилась вторая душа — <c>HarvestableSoul</c>,
        /// на каждой смерти, невидимая и с незаполненным полем
        /// <c>_soul</c>: компонент вешали, а <c>Initialize</c> у него
        /// не звали никогда. Снята 18 сентября, разбор — 14-HANDOFF §43.
        ///
        /// Настоящая душа заводится строкой ниже по стеку:
        /// <c>OnAnyDeath</c> → <see cref="SoulManager.StartSoulFade"/>,
        /// и она же единственная, у которой есть огонёк, срок и цена
        /// промедления.
        /// </summary>
        private HarvestableBody CreateLootOnField(Damageable killed)
        {
            var pos = killed.transform.position;

            var bodyObj = new GameObject($"Body_{killed.Warrior.DisplayName}");
            bodyObj.transform.position = pos;
            var harvestableBody = bodyObj.AddComponent<HarvestableBody>();
            harvestableBody.Initialize(killed.Warrior.Shell, killed.Warrior.Soul);
            harvestableBody.Foe = killed.Warrior.Team != Team.Player;
            harvestableBody.MarkWorldBody(PersonalExpedition.CurrentMapKey);
            _bodiesOnField.Add(harvestableBody);
            return harvestableBody;
        }

        // Attacks and their callbacks can kill both sides in one frame.
        void LateUpdate()
        {
            SyncBattleScope();
            if (!_battleEndGate.HasPendingEnd) return;
            var survivors = _playerUnits.FindAll(LivingOnBattleMap);
            ObserveBattleRoster(survivors.Count != 0 || _battleTug, EnemiesAlive());
            if (!_battleEndGate.TryComplete(out var result)) return;

            Debug.Log($"[COMBAT] {result.Outcome}: врагов пало {result.EnemiesKilled}, своих {result.AlliesLost}.");
            AOS.AOSEventHub.Instance?.OnBattleEnd(result, survivors);
            if (result.Outcome == BattleOutcome.Victory) LootChain.Share(survivors, _battleBodies);
            _battleBodies.Clear();
            OnBattleResolved?.Invoke(result);
        }

        public int GetAlivePlayerCount() => CountAlive(_playerUnits);
        public int GetAliveEnemyCount() => CountAlive(_enemyUnits);

        private static int CountAlive(List<Damageable> units)
        {
            int count = 0;
            foreach (var unit in units)
                if (unit != null && !unit.IsDead) count++;
            return count;
        }
        public List<Damageable> GetAliveAllies() => new List<Damageable>(_playerUnits);
        public List<Damageable> GetAliveEnemies() => new List<Damageable>(_enemyUnits);
        public List<Warrior> GetAllWarriors()
        {
            List<Warrior> all = new();
            foreach (var d in _playerUnits) if (d != null && d.Warrior != null) all.Add(d.Warrior);
            foreach (var d in _enemyUnits) if (d != null && d.Warrior != null) all.Add(d.Warrior);
            foreach (var d in _neutralUnits) if (d != null && d.Warrior != null) all.Add(d.Warrior);
            return all;
        }
    }
}
