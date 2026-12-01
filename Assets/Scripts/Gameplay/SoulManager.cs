// Перевод: текст через Loc
using System.Collections.Generic;
using UnityEngine;

namespace Sinbinder.Gameplay
{
    public class SoulManager : MonoBehaviour
    {
        public static SoulManager Instance { get; private set; }

        [SerializeField] private float _fadeTime = 60f;

        /// <summary>
        /// Сколько душа держится с учётом склепа.
        ///
        /// Срок остаётся здешним, множитель приходит от улучшений:
        /// Ледник продлевает вдвое. Так улучшение меняет не число
        /// в настройках, а <b>выбор тела</b> — истлевшую душу тяжёлое
        /// тело не примет, и продлить ей жизнь значит вернуть игроку
        /// решение.
        /// </summary>
        private float FadeTime => _fadeTime * Crypt.CryptUpgrades.FadeMultiplier;
        [SerializeField] private float _harvestRadius = 1.8f;
        [SerializeField] private GameObject _soulIndicatorPrefab;

        private List<FadingSoul> _fadingSouls = new();
        // One physical death may produce only one fading soul, even if
        // a callback is accidentally delivered twice before scene unload.
        private readonly HashSet<Warrior> _deathRegistered = new();
        private List<SoulIndicator> _indicators = new();

        public System.Action<FadingSoul> OnSoulHarvested;
        public System.Action<FadingSoul> OnSoulFaded;

        public int FadingCount => _fadingSouls.Count;

        /// <summary>
        /// Собранная душа и то, в каком виде её застали.
        ///
        /// Качество приходится нести рядом, а не только внутри спектров:
        /// потери <see cref="Core.SoulDecay.Harvest"/> уже вшил в копию,
        /// но <b>выбор оболочки</b> спрашивает не «насколько потускнела»,
        /// а «сколько воли осталось» — и по потускневшим числам этого
        /// не восстановить. Душа с Гневом 40 могла быть свежей и слабой
        /// или сильной и истлевшей, и это два разных набора тел.
        /// </summary>
        public readonly struct Kept
        {
            public readonly Core.SoulData Soul;
            public readonly Core.SoulQuality Quality;

            public Kept(Core.SoulData soul, Core.SoulQuality quality)
            {
                Soul = soul;
                Quality = quality;
            }
        }

        private readonly List<Kept> _harvested = new();

        /// <summary>
        /// Собранные души, ждущие тела.
        ///
        /// Раньше собранная душа просто исчезала: TryHarvestSoul убирал её
        /// из списка угасающих, писал строчку в лог и возвращал — а держать
        /// её было негде. Жатва не давала ничего, и связывать было нечего.
        ///
        /// Кладём сюда уже с потерями: <see cref="Core.SoulDecay.Harvest"/>
        /// снимает копию по качеству, и промедление оседает в самой душе.
        /// </summary>
        public IReadOnlyList<Kept> Harvested => _harvested;

        /// <summary>Первая в очереди, не забирая. Нужна экрану выбора тела.</summary>
        public Kept PeekHarvested()
            => _harvested.Count == 0 ? default : _harvested[0];

        /// <summary>Забрать душу под связывание. Первая собранная уходит первой.</summary>
        public Kept TakeHarvested() => TakeHarvested(0);

        /// <summary>
        /// Забрать <b>ту самую</b> душу, а не первую в очереди.
        ///
        /// Нужна полкам склепа: там банки стоят рядом, и игрок берёт
        /// ту, за которой пришёл. Очередь годится, пока выбора нет;
        /// как только он появился, «первая попавшаяся» стала бы обманом
        /// — игрок нёс бы к устройству одну душу, а вселялась бы другая.
        /// </summary>
        public Kept TakeHarvested(int index)
        {
            if (index < 0 || index >= _harvested.Count) return default;

            var kept = _harvested[index];
            _harvested.RemoveAt(index);
            return kept;
        }

        /// <summary>Положить душу обратно — банку вернули на полку.</summary>
        /// <summary>
        /// Убрать с полки всё. Нужно загрузке: сохранённые души
        /// кладутся поверх, и без этого полка складывалась бы
        /// с полкой текущей игры.
        /// </summary>
        public void ClearShelf() => _harvested.Clear();

        public void PutBack(Kept kept)
        {
            if (kept.Soul == null) return;
            _harvested.Add(kept);
        }

        void Start()
        {
            // До сих пор StartSoulFade не звал никто вообще: души
            // не начинали угасать никогда, жать было нечего, и весь слой
            // существовал как труба без воды. Слушать смерти — работа
            // того, кто ведёт список угасающих, а не чья-то ещё.
            if (CombatManager.Instance != null)
                CombatManager.Instance.OnAnyDeath += OnAnyDeath;
            else
                Debug.LogWarning("[ДУШИ] CombatManager в сцене нет: "
                               + "о смертях узнать неоткуда, жать будет нечего.");
        }

        void OnDestroy()
        {
            if (CombatManager.Instance != null)
                CombatManager.Instance.OnAnyDeath -= OnAnyDeath;

            if (Instance == this)
                UnityEngine.SceneManagement.SceneManager.sceneUnloaded -= OnSceneUnloaded;
        }

        private void OnAnyDeath(Damageable killed, GameObject killer)
        {
            if (killed == null || killed.Warrior == null) return;

            // Греховод — не душа для жатвы: жнёт он сам, а его смерть —
            // конец игры (SinbinderPlayer). Огонёк над ним после «С начала
            // доли» переезжал в новый разгром, и в суме оказывалась банка
            // «Греховод» (14-HANDOFF §109).
            if (killed.Warrior is SinbinderPlayer) return;

            StartSoulFade(killed.Warrior, killed.transform.position, killed.DeathLoot);
        }

        void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
                UnityEngine.SceneManagement.SceneManager.sceneUnloaded += OnSceneUnloaded;
            }
            else
            {
                Destroy(gameObject);
            }
        }

        /// <summary>
        /// Сцена ушла — ушло и её поле. Гаснущая душа лежит там, где пал
        /// воин, а менеджер переживает смену сцен: без этого души старого
        /// поля переезжали в новое — после «С начала доли» в перезапущенный
        /// разгром, после побега в склеп, — и собирались там, за сотни метров
        /// от места смерти (14-HANDOFF §109). Запись середины боя не хранит
        /// (<see cref="Core.SaveSystem"/>), значит и огоньков тоже.
        /// </summary>
        private void OnSceneUnloaded(UnityEngine.SceneManagement.Scene scene)
        {
            if (_fadingSouls.Count == 0) { _deathRegistered.Clear(); return; }
            _deathRegistered.Clear();

            Debug.Log($"[ДУШИ] Поле ушло вместе со сценой {scene.name}: несобранных — {_fadingSouls.Count}.");
            _fadingSouls.Clear();

            // Огоньки — предметы сцены и ушли вместе с ней.
            _indicators.RemoveAll(i => i == null);
        }

        void Update()
        {
            for (int i = _fadingSouls.Count - 1; i >= 0; i--)
            {
                var soul = _fadingSouls[i];
                soul.RemainingTime -= Time.deltaTime;

                // Качество ставилось один раз, в момент смерти, и больше
                // не менялось: собранная через минуту душа была та же,
                // что собранная сразу. Цена промедления, расписанная
                // в SoulDecay до последнего множителя, не наступала никогда.
                soul.SoulQuality = Core.SoulDecay.QualityAt(soul.RemainingTime, FadeTime);

                if (soul.RemainingTime <= 0f)
                {
                    Debug.Log($"[SOUL] Душа {soul.NameAtDeath} угасла навсегда");
                    OnSoulFaded?.Invoke(soul);

                    RemoveIndicator(soul);
                    _fadingSouls.RemoveAt(i);
                }
            }
        }

        public void StartSoulFade(Warrior warrior, Vector3 position, HarvestableBody bodyLoot = null)
        {
            // A repeated death event must not duplicate the harvestable soul.
            // Reject missing souls before creating an invalid FadingSoul.
            if (warrior == null || warrior.Soul == null || !_deathRegistered.Add(warrior)) return;
            // Имя, заслуженное при жизни, переносим с тела в душу —
            // здесь и только здесь, потому что здесь душа и уходит.
            // Титул живёт в ReputationData, то есть на трупе, и вместе
            // с трупом пропадал: собранный заново воин не мог знать,
            // кем был. Дальше его судьба общая с памятью — вовремя
            // взяли, значит помнит (SoulDecay.Harvest).
            if (warrior != null && warrior.Soul != null)
                warrior.Soul.Remember(AOS.TitleManager.TitleOf(warrior));

            var fadingSoul = new FadingSoul
            {
                Warrior = warrior,
                BodyLoot = bodyLoot,
                DeathSnapshot = Core.SoulData.CaptureDeath(warrior.Soul, warrior.Soul.EarnedTitle),
                Position = position,
                RemainingTime = FadeTime,
                SoulQuality = Core.SoulQuality.Shock
            };

            // Snapshot only this body before it can acquire postmortem events.
            fadingSoul.DeathSnapshot.SetPastMemories(
                AOS.MemoryProcessor.Snapshot(new[] { warrior.Id }), Time.time);
            _fadingSouls.Add(fadingSoul);

            // Префаба нет ни одного, и это не повод оставить душу невидимой:
            // огонёк — единственное, чем игрок узнаёт, что забирать
            // и откуда. Собираем сами, как и весь остальной мир демо.
            SoulIndicator indicator = null;

            if (_soulIndicatorPrefab != null)
            {
                var go = Instantiate(_soulIndicatorPrefab, position, Quaternion.identity);
                indicator = go.GetComponent<SoulIndicator>();
                if (indicator != null) indicator.Initialize(fadingSoul);
            }
            else
            {
                indicator = SoulIndicator.Create(fadingSoul);
            }

            if (indicator != null) _indicators.Add(indicator);

            Debug.Log($"[SOUL] Душа {warrior.DisplayName} покинула тело. Угаснет через {FadeTime} сек.");
        }

        /// <summary>
        /// Есть ли гаснущая душа в досягаемости жатвы — без жатвы. Спрашивает
        /// кнопка «Забрать душу» на полосе: недоступное — тусклое
        /// (docs/42-INTERFACE.md §1, п. 6). Радиус тот же, что у самой жатвы,
        /// иначе кнопка и клавиша E разошлись бы.
        /// </summary>
        public bool InReach(Vector3 harvesterPosition)
        {
            foreach (var soul in _fadingSouls)
                if (Vector3.Distance(harvesterPosition, soul.Position) < _harvestRadius) return true;
            return false;
        }

        public FadingSoul TryHarvestSoul(Vector3 harvesterPosition)
            => TryHarvestSoul(harvesterPosition, kept =>
            {
                _harvested.Add(kept);
                return true;
            });

        // The player's harvest is a transfer directly into the reserved jar,
        // never a temporary shelf entry that an event listener can reorder.
        internal FadingSoul TryHarvestIntoJar(Vector3 harvesterPosition, int jar)
            => TryHarvestSoul(harvesterPosition,
                kept => Core.Satchel.Fill(jar, kept.Soul, kept.Quality));

        private FadingSoul TryHarvestSoul(Vector3 harvesterPosition, System.Func<Kept, bool> store)
        {
            FadingSoul closest = null;
            float minDist = _harvestRadius;

            foreach (var soul in _fadingSouls)
            {
                float dist = Vector3.Distance(harvesterPosition, soul.Position);
                if (dist < minDist)
                {
                    minDist = dist;
                    closest = soul;
                }
            }

            if (closest != null)
            {
                // Копия с потерями по качеству. Оригинал остаётся у мертвеца.
                // До подтверждения назначения огонёк и право на жатву остаются.
                var kept = Core.SoulDecay.Harvest(closest.DeathSnapshot, closest.SoulQuality);
                if (kept == null || !store(new Kept(kept, closest.SoulQuality))) return null;
                _fadingSouls.Remove(closest);
                RemoveIndicator(closest);
                // Listeners now observe the committed destination and cannot
                // accidentally cause the harvester to take a different soul.
                Debug.Log($"[SOUL] Душа {closest.NameAtDeath} собрана! Осталось угасающих: {_fadingSouls.Count}");
                OnSoulHarvested?.Invoke(closest);
                return closest;
            }

            Debug.Log("[SOUL] Нет душ поблизости для сбора");
            return null;
        }

        /// <summary>Убрать огонёк и душу тела, которую урок уже вернул напрямую.</summary>
        internal void RemoveFadingSoul(Warrior body)
        {
            for (int i = _fadingSouls.Count - 1; i >= 0; i--)
            {
                var soul = _fadingSouls[i];
                if (soul.Warrior != body) continue;
                _fadingSouls.RemoveAt(i);
                RemoveIndicator(soul);
            }
        }

        public void RemoveIndicator(FadingSoul soul)
        {
            // Огонёк этой души, а не последний в списке: до 16.11 гасился последний зажжённый,
            // и при двух павших собранная душа продолжала гореть над телом, а гасла чужая.
            for (int i = _indicators.Count - 1; i >= 0; i--)
            {
                var it = _indicators[i];
                if (it == null) { _indicators.RemoveAt(i); continue; }
                if (!ReferenceEquals(it.Soul, soul)) continue;
                Destroy(it.gameObject);
                _indicators.RemoveAt(i);
                return;
            }
        }

        public List<FadingSoul> GetAllFadingSouls()
        {
            return _fadingSouls;
        }
    }

    [System.Serializable]
    public class FadingSoul
    {
        public Warrior Warrior;
        internal HarvestableBody BodyLoot { get; set; }
        // Only used as a historical source for decay, not as a new owner.
        internal Core.SoulData DeathSnapshot { get; set; }
        public string NameAtDeath => DeathSnapshot != null ? DeathSnapshot.Name : "";
        public Vector3 Position;
        public float RemainingTime;
        public Core.SoulQuality SoulQuality;
    }
}
