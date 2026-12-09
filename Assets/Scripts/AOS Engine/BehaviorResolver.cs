// Перевод: текст через Loc
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Sinbinder.AOS.Modules;
using Sinbinder.Core;
using Sinbinder.Gameplay;

namespace Sinbinder.AOS
{
    public class BehaviourResolver
    {
        /// <summary>
        /// Ниже этой уверенности воин колеблется. Порог живёт здесь один раз:
        /// его же читает панель предсказания темперамента, иначе движок
        /// и подсказка будут говорить игроку разное.
        ///
        /// Значение переехало в конфиг: 11-MISSING §2.4 называет его первым,
        /// что придётся крутить, а константу нельзя покрутить, не пересобрав
        /// проект.
        ///
        /// Заодно поменялась мера. Порог был абсолютным — «меньше десяти
        /// очков», — и врал в обе стороны: в лагере, где голоса лежат около
        /// нуля, уверенная победа считалась колебанием, а в бою при счёте
        /// под сотню настоящая мука выбора колебанием не считалась. Тот же
        /// §2.4 советовал поднять порог, но это делает колебание чаще,
        /// а не реже: чем больше кандидатов, тем тоньше разрывы.
        /// </summary>
        public static float HesitationShare => AOSConfig.Load().HesitationShare;

        private List<IPersonalityModule> _modules;

        /// <summary>
        /// База нарративных перков. Сто штук написано, и до сих пор
        /// PerkResolver не вызывался ниоткуда: «Мать-волчица», «Бывший
        /// Охотник», «Певец смерти» существовали как данные и не влияли
        /// на решения ни одним битом.
        /// </summary>
        private static PerkDatabase _perks;
        private static bool _perksLookedUp;

        private static PerkDatabase Perks
        {
            get
            {
                if (_perksLookedUp) return _perks;
                _perksLookedUp = true;
                _perks = Resources.Load<PerkDatabase>("PerkDatabase");
                if (_perks == null)
                    Debug.LogWarning("[AOS] Resources/PerkDatabase не найден — "
                        + "сюжетные перки не влияют на решения. Создай ассет через "
                        + "Assets → Create → Sinbinder → Perk Database и положи в Resources.");
                return _perks;
            }
        }

        public BehaviourResolver()
        {
            _modules = new List<IPersonalityModule>
            {
                // Семь грехов — по одному голосу на шкалу.
                new GreedModule(),
                new PrideModule(),
                new WrathModule(),
                new EnvyModule(),
                new LustModule(),
                new GluttonyModule(),
                new SlothModule(),

                // Терпение читает шкалу Гнева со знаком минус. Отдельный
                // голос нужен потому, что только он высказывается за
                // умения Терпения — больше их никто не предлагает.
                new PatienceModule(),

                // Голоса, у которых нет своей шкалы.
                new FearModule(),
                new LoyaltyModule(),
                new MoralityModule(),
                new MemoryModule(),
                new VirtueModule()
            };
        }

        /// <summary>
        /// Что делать. Обёртка над DecideDetailed для тех, кому причина не нужна.
        /// </summary>
        public ActionType Decide(Warrior warrior, DecisionContext context)
            => DecideDetailed(warrior, context).Action;

        /// <summary>
        /// Что делать и почему. Причина нужна интерфейсу: без неё отказ
        /// нечем объяснить игроку.
        /// </summary>
        public Decision DecideDetailed(Warrior warrior, DecisionContext context)
            => DecideDetailed(warrior, context, null);

        /// <summary>
        /// The exact real AOS vote ledger of THIS decision. Optional UI
        /// witness, collected inside the same Tally as the chosen action.
        /// Never call Ballot again later to reconstruct a historical vote.
        /// The caller owns and retains the list; normal decision callers
        /// incur no extra allocations for the ledger.
        /// </summary>
        public Decision DecideDetailed(Warrior warrior, DecisionContext context,
            List<Vote> decisionBallot)
        {
            if (MemoryProcessor.Instance != null)
                context.RecentMemories = MemoryProcessor.Instance.GetMemories(warrior);

            var decision = Evaluate(warrior, context, decisionBallot, allowCaptureMode: true, out float topScore);

            // Четвёртая ступень прозрачности: очки, разрыв, уверенность.
            // Игроку это не показывается никогда — и не потому, что строку
            // забыли выключить, а потому, что ступень для него заперта
            // (00-GDD.md §7, Core/Transparency.cs). Здесь же единственное
            // место в игре, где цифры вообще произносятся вслух.
            if (Core.Transparency.Shows(Core.Clarity.Trace))
            {
                if (decision.Hesitated)
                    Debug.Log($"[AOS] {warrior.DisplayName} колеблется "
                        + $"(gap={decision.Gap:F1}, уверенность={decision.Confidence:F2})");
                else
                    // Без пометки о приказе строка лога не даёт отличить
                    // послушание от его отсутствия: главное число игры
                    // оставалось неизмеримым.
                    Debug.Log($"[AOS] {warrior.DisplayName} выбрал {decision.TopContender} "
                        + $"(очки: {topScore:F1}, gap: {decision.Gap:F1}, "
                        + $"уверенность: {decision.Confidence:F2}, "
                        + $"громче всех: {decision.TopModule}, "
                        + $"приказ: {(context.HasCommand ? context.CommandType : "нет")})");
            }

            // Объяснение «от противного»: без какой причины приказ был бы
            // исполнен (Counterfactual). Для отказов и для колебаний при
            // приказе: замерший тоже приказа не исполнил, и стенд показал,
            // что карман и усталость чаще доводят до колебания, чем до
            // отказа, — без этого их причина осталась бы невидимой.
            // Послушание в объяснении причины не нуждается.
            bool balked = decision.RefusedCommand || (decision.Hesitated && context.HasCommand);
            if (balked && Counterfactual.Enabled) Weigh(warrior, context, ref decision);

            AOSStats.Record(decision, context);
            return decision;
        }

        /// <summary>Runs the same vote as a real order without recording or executing a decision.</summary>
        internal Decision PreviewDetailed(Warrior warrior, DecisionContext context, List<Vote> ballot)
        {
            var preview = context.Copy();
            if (MemoryProcessor.Instance != null)
                preview.RecentMemories = MemoryProcessor.Instance.GetMemories(warrior);
            return Evaluate(warrior, preview, ballot, allowCaptureMode: false, out _);
        }

        private Decision Evaluate(Warrior warrior, DecisionContext context, List<Vote> ballot,
            bool allowCaptureMode, out float topScore)
        {
            ballot?.Clear();
            var soul = Soul.FromWarrior(warrior);
            var loudest = new Dictionary<ActionType, (string module, float value)>();
            var adjustments = ballot == null ? null : new List<ScoreAdjustment>();
            var scores = Tally(warrior, context, soul, loudest, ledger: ballot, adjustments: adjustments);

            // Фоторежим: гарантированный отказ на один дубль
            // (<see cref="Dev.CaptureMode"/>). Решение **не подменяется** —
            // опускается голос подчинения на волосок ниже настоящего
            // второго, и дальше движок считает всё сам: победителя,
            // разрыв, уверенность, причину.
            //
            // Так сделано нарочно. Первая попытка меняла победителя
            // местами со вторым, и разрыв выходил отрицательным —
            // уверенность поехала бы, а подпись соврала. Здесь же отказ
            // получается **узким**, и «воин колеблется» под словом будет
            // чистой правдой: он и правда еле отказался.
            //
            // Рычаг только разработчику и снимается сразу же: иначе
            // отказался бы весь отряд разом и кадр развалился бы.
            if (allowCaptureMode && Dev.CaptureMode.NextRefusal && context.HasCommand
                && scores.ContainsKey(ActionType.ObeyCommand))
            {
                float rival = float.NegativeInfinity;
                foreach (var pair in scores)
                    if (pair.Key != ActionType.ObeyCommand && pair.Value > rival)
                        rival = pair.Value;

                if (rival > float.NegativeInfinity
                    && scores[ActionType.ObeyCommand] >= rival)
                {
                    float previous = scores[ActionType.ObeyCommand];
                    scores[ActionType.ObeyCommand] = rival - 0.01f;
                    adjustments?.Add(new ScoreAdjustment(ActionType.ObeyCommand, ScoreSource.CaptureMode,
                        scores[ActionType.ObeyCommand] - previous));
                    Dev.CaptureMode.RefusalTaken();
                }
            }

            var decision = Pick(scores, context, loudest, out topScore);
            if (ballot != null)
                decision.Tally = new DecisionTally(scores, ballot, adjustments, new DecisionProfile(warrior, soul));
            return decision;
        }

        private static Decision Pick(Dictionary<ActionType, float> scores, DecisionContext context,
            Dictionary<ActionType, (string module, float value)> loudest, out float topScore)
        {
            var sorted = scores.OrderByDescending(kv => kv.Value).ToList();
            var best = sorted[0];
            topScore = best.Value;

            // Бюллетень теперь бывает и коротким: в пустом лагере без приказа
            // выбирать не из чего. Спорить не с кем — значит, сомнений нет.
            bool alone = sorted.Count < 2;
            float gap = alone ? 0f : best.Value - sorted[1].Value;

            // Мера шкалы — громкость самого громкого из двух первых, а не
            // одного победителя. По победителю нормировать нельзя: когда он
            // сам около нуля, а второй глубоко в минусе (гордец, которому
            // одинаково нельзя и бежать, и стоять), деление на его почти-ноль
            // выдавало уверенность в двадцать пять единиц.
            //
            // Единица снизу — на вырожденный случай, когда молчат все.
            float loudness = Mathf.Max(
                Mathf.Max(Mathf.Abs(best.Value), alone ? 0f : Mathf.Abs(sorted[1].Value)), 1f);

            float confidence = alone ? 1f : gap / loudness;

            var decision = new Decision
            {
                Action = best.Key,
                TopContender = best.Key,
                RunnerUp = alone ? best.Key : sorted[1].Key,
                Gap = gap,
                Confidence = confidence,
                TopModule = loudest != null && loudest.TryGetValue(best.Key, out var top) ? top.module : "",
                Hesitated = confidence < HesitationShare
            };

            if (decision.Hesitated)
            {
                decision.Action = ActionType.Idle;
                decision.TopModule = "";
            }

            // Приказ отойти исполняется и бегством. Воин, побежавший от
            // врага, когда велено отходить, сделал ровно то, о чём просили,
            // — по своей причине и не в ту точку, но сделал. Считать это
            // ослушанием значило бы записать человеку отказ за то, что он
            // послушался, и выдать ему с командиром обоюдную память
            // о непослушании (AOSEventHub.OnCommandRefused).
            bool obeyed = context.SatisfiedBy(decision.Action);

            // Замереть и ослушаться — разные вещи. Колеблющийся не выбрал
            // ничего вместо приказа: два голоса тянули его поровну, и он
            // остался стоять. Отказ — это когда против приказа нашлось
            // что-то, что оказалось важнее.
            //
            // Разница не косметическая: отказ поднимает AOSEventHub, а тот
            // выдаёт воину и командиру обоюдную память о непослушании.
            // За оцепенение эта память ложна — она делает врагами двоих,
            // из которых никто ничего не решил. Игрок при этом всё равно
            // всё видит: журнал пишет «не сдвинулся с места — не смог выбрать».
            decision.RefusedCommand = context.HasCommand && !obeyed && !decision.Hesitated;

            return decision;
        }

        /// <summary>
        /// Взвесить неисполненный приказ «от противного» (<see cref="Counterfactual"/>):
        /// одна причина, пара, голос души — первое, без чего приказ был бы
        /// исполнен. Одно место на бой и на прогноз панели приказов.
        /// </summary>
        public void Weigh(Warrior warrior, DecisionContext context, ref Decision decision)
        {
            decision.Weighed = true;
            decision.Decisive = Counterfactual.Decisive(context, c => WouldObey(warrior, c));
            if (decision.Decisive == Counterfactual.Factor.None
                && Counterfactual.DecisivePair(context, c => WouldObey(warrior, c), out var first, out var second))
            {
                decision.Decisive = first;
                decision.DecisiveAlso = second;
            }
            // Третий круг — особенность (Traits, 26.11): она отличает этого человека от другого
            // с тем же грехом, и если отказ держится на ней, назвать грех было бы неправдой.
            if (decision.Decisive == Counterfactual.Factor.None)
                decision.DecisiveTrait = PerkResolver.DecisiveTrait(warrior, name => WouldObey(warrior, context, name));
            if (decision.Decisive == Counterfactual.Factor.None && decision.DecisiveTrait == null)
                decision.DecisiveVoice = Counterfactual.DecisiveVoice(
                    Counterfactual.Voices(warrior != null && warrior.Soul != null ? warrior.Soul.Sin : (SinType?)null),
                    id => WouldObey(warrior, context, id));
        }

        /// <summary>
        /// Исполнил бы воин приказ в таком положении. Тот же подсчёт, что
        /// в <see cref="DecideDetailed"/>, без его последствий: ни памяти, ни
        /// статистики, ни съёмочного отказа, ни трассировки. Колебание —
        /// не исполнение: замерший приказа не выполнил.
        /// </summary>
        public bool WouldObey(Warrior warrior, DecisionContext context, string silenced = null)
        {
            if (context == null || !context.HasCommand) return false;

            var scores = Tally(warrior, context, Soul.FromWarrior(warrior), null, silenced);

            var decision = Pick(scores, context, null, out _);
            return !decision.Hesitated && context.SatisfiedBy(decision.Action);
        }

        /// <summary>
        /// Голоса поимённо: сколько каждый модуль души дал каждому действию —
        /// тот же подсчёт, что в решении (<see cref="Tally"/>), без его
        /// последствий. Для «суда души» (<see cref="Gameplay.SoulCourt"/>):
        /// судьи за столом — эти голоса, а не придуманные (автор, 05.11:
        /// «игра должна показать, что она не скриптовая»). Вещи, перки
        /// и установка отряда в раскладку не входят: они не голоса души.
        /// </summary>
        public List<Vote> Ballot(Warrior warrior, DecisionContext context)
        {
            var votes = new List<Vote>();
            if (warrior == null || context == null) return votes;
            Tally(warrior, context, Soul.FromWarrior(warrior), null, null, votes);
            return votes;
        }

        /// <summary>
        /// Ведётся ли воин на зов (<see cref="Gameplay.Provocation"/>): бить
        /// того, кто зовёт на себя, или того, кого выбрал бы сам. Решено
        /// уже, что бить, — вопрос только кого. Поэтому не кандидат
        /// бюллетеня: «бить зовущего» рядом с «бить» давало бы ничью
        /// с самим собой и колебание на ровном месте.
        ///
        /// Голосуют те же модули тем же потолком голоса (решение автора
        /// 30 сентября: «сопротивляемость — через грехи»): Гнев и Гордыня
        /// за, Жадность, Зависть и Уныние против, Терпение и Смирение —
        /// против со знаком шкалы. Ведётся — если за громче, чем против.
        /// <paramref name="loudest"/> — чей голос громче всех, для журнала.
        /// </summary>
        public bool TakesBait(Warrior warrior, DecisionContext context, out string loudest)
        {
            loudest = "";
            if (warrior == null || context == null || !context.Provoked) return false;

            var soul = Soul.FromWarrior(warrior);
            float maxVoice = AOSConfig.Load().MaxVoice;
            float sum = 0f, top = 0f;

            foreach (var module in _modules)
            {
                float weight = EmotionSystem.Instance != null
                    ? EmotionSystem.Instance.GetEmotionWeight(warrior, module.ModuleID) : 1.0f;
                float voice = module.Evaluate(soul, context, ActionType.TakeBait) * weight;
                if (maxVoice > 0f) voice = Mathf.Clamp(voice, -maxVoice, maxVoice);

                sum += voice;
                if (Mathf.Abs(voice) > Mathf.Abs(top)) { top = voice; loudest = module.ModuleID; }
            }

            return sum > 0f;
        }

        /// <summary>
        /// Очки кандидатов: голоса модулей, вещи, перки, установка отряда.
        /// Один подсчёт на решение и на пересчёт «от противного» — две копии
        /// разошлись бы, и объяснение считало бы не ту игру.
        /// <paramref name="loudest"/> — куда записать громкий голос каждого
        /// действия; null — не записывать. <paramref name="silenced"/> — голос,
        /// который молчит (второй круг «от противного»); null — говорят все.
        /// </summary>
        private Dictionary<ActionType, float> Tally(Warrior warrior, DecisionContext context, Soul soul,
            Dictionary<ActionType, (string module, float value)> loudest, string silenced = null,
            List<Vote> ledger = null, List<ScoreAdjustment> adjustments = null)
        {
            var scores = BuildCandidates(warrior, context);
            float maxVoice = AOSConfig.Load().MaxVoice;

            // Список действий — один на подсчёт, а не по копии на каждый голос:
            // подсчётов теперь до семидесяти на неисполненный приказ («от
            // противного»). Копия нужна — менять словарь, перебирая его же
            // ключи, в Unity нельзя.
            var actions = new List<ActionType>(scores.Keys);

            foreach (var module in _modules)
            {
                if (silenced != null && module.ModuleID == silenced) continue;

                float weight = EmotionSystem.Instance != null
                    ? EmotionSystem.Instance.GetEmotionWeight(warrior, module.ModuleID) : 1.0f;

                foreach (var action in actions)
                {
                    float voice = module.Evaluate(soul, context, action) * weight;

                    // Потолок вклада. Без него Страх выдавал до пятисот очков
                    // там, где остальные голоса дают по сорок: его тройной
                    // бонус (мало здоровья, высокая опасность, окружение)
                    // умножался на вес 2.0. Совет, в котором один участник
                    // может перекричать всех разом, — не совет.
                    //
                    // Ограничение симметрично: запретить голосу в одиночку
                    // проталкивать действие и в одиночку его хоронить —
                    // одно и то же требование.
                    if (maxVoice > 0f) voice = Mathf.Clamp(voice, -maxVoice, maxVoice);

                    scores[action] += voice;
                    ledger?.Add(new Vote(module.ModuleID, action, voice));

                    if (loudest != null
                        && (!loudest.TryGetValue(action, out var current) || voice > current.value))
                        loudest[action] = (module.ModuleID, voice);
                }
            }

            // Keep the external adjustments separate from the thirteen voices.
            var previous = adjustments == null ? null : new Dictionary<ActionType, float>(scores);
            void Record(ScoreSource source)
            {
                if (previous == null) return;
                foreach (var action in actions)
                {
                    float amount = scores[action] - previous[action];
                    if (amount != 0f) adjustments.Add(new ScoreAdjustment(action, source, amount));
                    previous[action] = scores[action];
                }
            }

            // Снаряжение: восьмой рычаг игрока. Считается один раз, после характера.
            TemptationResolver.Apply(scores, context, AOSConfig.Load().TemptationScale);
            Record(ScoreSource.Equipment);

            // Сюжетные перки: врождённая история воина правит очки.
            // silenced — голос души или особенность: их имена не совпадают («Greed» и «Свободный»).
            PerkResolver.ApplyPerks(scores, warrior, context, Perks, silenced);
            Record(ScoreSource.Perk);

            // Установка отряда: седьмой рычаг игрока. Меняет склонность
            // всех сразу, но не отменяет характер — поправка складывается
            // с голосами и может им проиграть.
            if (warrior != null && warrior.Team == Team.Player)
            {
                float scale = AOSConfig.Load().StrategyScale;
                if (scale > 0f)
                {
                    foreach (var mod in Gameplay.SquadOrders.CurrentModifiers())
                        if (scores.ContainsKey(mod.Action))
                            scores[mod.Action] += mod.Bonus * scale;
                }
            }

            Record(ScoreSource.Strategy);
            return scores;
        }

        /// <summary>
        /// Что воин вообще может выбрать в этот момент.
        ///
        /// Пять базовых действий доступны всегда. Подчинение — только если
        /// приказ есть: без него «подчиниться» было пустым кандидатом,
        /// который мог выиграть голосование и выродиться в бездействие.
        /// Умения добавляются с самого воина: какие компоненты на нём висят
        /// и что из них не на откате.
        /// </summary>
        private Dictionary<ActionType, float> BuildCandidates(Warrior warrior, DecisionContext context)
        {
            // Стоять на месте можно всегда — это пол голосования.
            var scores = new Dictionary<ActionType, float> { { ActionType.Idle, 0f } };

            // Остальное надо ещё иметь возможность сделать.
            //
            // Раньше все пять базовых действий стояли в бюллетене при любом
            // положении, и модули исправно голосовали за недоступное: Гордыня
            // шла в драку в пустом лагере, где драться не с кем, Зависть — за
            // добычей, которой нет. Такой голос не просто пропадал: он выигрывал
            // у приказа, и первый же приказ пролога оказывался невыполним.
            //
            // Умения фильтровались так с самого начала — «на откате
            // не предлагаем». Базовым действиям того же не досталось.
            if (context.NearbyEnemies > 0)
            {
                scores[ActionType.Attack] = 0f;

                // Бежать не от кого, когда врагов нет. Отход по приказу —
                // это ObeyCommand, а не Flee.
                scores[ActionType.Flee] = 0f;
            }

            // Погоня: враг далеко, но виден. Бить его можно — надо лишь
            // догнать, и захочет ли воин гнаться, решает голос. Бежать
            // от далёкого — нет: его ещё нет рядом (DecisionContext.EnemiesInSight).
            if (context.EnemiesInSight > 0) scores[ActionType.Attack] = 0f;

            if (context.NearbyLoot > 0) scores[ActionType.Loot] = 0f;
            if (context.AllyInDanger) scores[ActionType.SaveAlly] = 0f;
            if (context.HasCommand) scores[ActionType.ObeyCommand] = 0f;

            if (warrior == null) return scores;

            foreach (var set in warrior.GetComponents<ISkillSet>())
            {
                if (set?.SkillActions == null) continue;
                foreach (var action in set.SkillActions)
                {
                    if (scores.ContainsKey(action)) continue;
                    if (!set.CanUseSkill(action)) continue;   // на откате — не предлагаем
                    scores[action] = 0f;
                }
            }

            return scores;
        }

        /// <summary>
        /// Принимает решение по мирной миссии на основе доступных действий.
        /// </summary>
        public MissionAction DecideMission(Warrior warrior, MissionContext context, List<MissionAction> availableActions)
        {
            var soul = Soul.FromWarrior(warrior);

            if (availableActions == null || availableActions.Count == 0)
            {
                Debug.LogWarning($"[AOS MISSION] {warrior.DisplayName}: пустой список действий.");
                return default;
            }

            // Создаём словарь только из доступных действий
            Dictionary<MissionAction, float> scores = new();
            foreach (var action in availableActions)
                scores[action] = 0f;

            int voices = 0;
            foreach (var module in _modules)
            {
                if (!(module is IMissionModule missionModule)) continue;
                voices++;

                float weight = EmotionSystem.Instance != null
                    ? EmotionSystem.Instance.GetEmotionWeight(warrior, module.ModuleID) : 1.0f;
                foreach (var action in availableActions)
                    scores[action] += missionModule.EvaluateMission(soul, context, action) * weight;
            }

            if (voices == 0)
                Debug.LogWarning("[AOS MISSION] Ни один модуль не голосует по миссиям: "
                    + "решение определяется порядком списка, а не характером.");

            var best = scores.OrderByDescending(kv => kv.Value).First();
            Debug.Log($"[AOS MISSION] {warrior.DisplayName} выбрал {best.Key} (очки: {best.Value:F1}, голосов: {voices})");
            return best.Key;
        }
    }
}