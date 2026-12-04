// Стенд балансировки. Собирает НАСТОЯЩИЕ модули Sinbinder и прогоняет
// через них сотни тысяч голосований, чтобы увидеть распределения,
// которых иначе не увидеть без сотни часов игры.
//
// Цикл голосования повторяет BehaviourResolver.DecideDetailed построчно:
// те же кандидаты, тот же потолок голоса, та же относительная
// уверенность, тот же порог колебания. Сами модули и AOSConfig взяты
// из проекта без единой правки — значит, выводы о весах относятся
// к его коду, а не к моей выдумке.
using System;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Reflection;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Sinbinder.AOS;
using Sinbinder.AOS.Modules;
using Sinbinder.Core;
using Sinbinder.Gameplay;
using Sinbinder.Inventory;

static class Bench
{
    static List<IPersonalityModule> Modules() => new List<IPersonalityModule>
    {
        new GreedModule(), new PrideModule(), new WrathModule(), new EnvyModule(),
        new LustModule(), new GluttonyModule(), new SlothModule(), new PatienceModule(),
        new FearModule(), new LoyaltyModule(), new MoralityModule(), new MemoryModule(),
        new VirtueModule()
    };

    // ---------- случайные, но правдоподобные души и положения ----------

    static SoulData MakeSoul(Random r, string name)
    {
        var spectra = new float[7];
        int dominant = r.Next(7);
        for (int i = 0; i < 7; i++)
            spectra[i] = i == dominant
                ? (float)(40 + r.NextDouble() * 55) * (r.NextDouble() < 0.25 ? -1 : 1)
                : (float)((r.NextDouble() * 50) - 25);

        var moral = (MoralType)r.Next(3);
        return new SoulData(name, moral, 1 + r.Next(3), spectra);
    }

    static DecisionContext MakeContext(Random r, Warrior w, bool forceCommand)
    {
        float hpRatio = (float)(0.15 + r.NextDouble() * 0.85);
        int enemies = r.NextDouble() < 0.20 ? 0 : r.Next(1, 6);
        int allies  = r.Next(0, 5);

        var c = new DecisionContext
        {
            MaxHP = 30f,
            CurrentHP = 30f * hpRatio,
            NearbyEnemies = enemies,
            NearbyAllies = allies,
            AllyInDanger = allies > 0 && r.NextDouble() < 0.30,
            NearbyLoot = r.NextDouble() < 0.35 ? r.Next(1, 4) : 0,
            DangerLevel = Mathf.Clamp01((1f - hpRatio) * 0.5f + Mathf.Min(enemies, 4) / 8f),
            UnpaidMissions = r.NextDouble() < 0.30 ? r.Next(1, 5) : 0,
            RelationshipWithCommander = (float)(r.NextDouble() * 100),
            // Усталость копится с нуля и редко доходит до предела,
            // поэтому не равномерно, а со скосом к малым значениям:
            // равномерное распределение переоценивало Уныние.
            Fatigue = (float)(r.NextDouble() * r.NextDouble()),
            RecentMemories = new List<MemoryRecord>()
        };
        c.IsExhausted = c.Fatigue > 0.7f;

        int eng = enemies == 0 ? 0 : r.Next(0, Math.Min(enemies, 3) + 1);
        c.EngagedWith = eng;
        c.IsEngaged = eng > 0;
        c.Surrounded = eng >= 2;
        c.TargetBackExposed = enemies > 0 && r.NextDouble() < 0.25;
        c.BrotherNearby = allies > 0 && r.NextDouble() < 0.15;
        c.LastAlive = allies == 0 && enemies > 0;

        if (forceCommand)
        {
            c.HasCommand = true;
            string[] kinds = { "Move", "Attack", "Hold", "Defend" };
            c.CommandType = kinds[r.Next(kinds.Length)];
        }

        c.CarriedItems = new List<InventoryItem>();
        if (r.NextDouble() < 0.20)
            c.CarriedItems.Add(new InventoryItem("предмет", "", ItemType.Equipment, 1,
                (SinType)r.Next(7), (float)(20 + r.NextDouble() * 60)));

        return c;
    }

    // ---------- голосование, один в один с резолвером ----------

    struct Outcome
    {
        public ActionType Action; public string Module;
        public ActionType Runner;
        /// <summary>Кто вёл до порога колебания — TopContender движка.</summary>
        public ActionType Leader;
        public float Gap, Confidence; public bool Hesitated, Refused;
    }

    /// <summary>
    /// Умения в бюллетене стенда. По умолчанию выключены: пока движок
    /// их никому не вешает, включённые умения мерили бы не игру, а замысел.
    /// </summary>
    static bool _skillsOnBallot = false;

    /// <summary>Множитель силы особенностей — только для подбора в TraitsCheck.</summary>
    static float _traitScale = 1f;

    static Dictionary<ActionType, float> Candidates(DecisionContext c, Soul soul = null)
    {
        var s = new Dictionary<ActionType, float> { { ActionType.Idle, 0f } };
        if (c.NearbyEnemies > 0) { s[ActionType.Attack] = 0f; s[ActionType.Flee] = 0f; }
        // Зеркало BehaviorResolver: погоня за видимым, но далёким врагом.
        if (c.EnemiesInSight > 0) s[ActionType.Attack] = 0f;
        if (c.NearbyLoot > 0) s[ActionType.Loot] = 0f;
        if (c.AllyInDanger) s[ActionType.SaveAlly] = 0f;
        if (c.HasCommand) s[ActionType.ObeyCommand] = 0f;

        // Список умений берётся из SkillCatalog — из той же таблицы,
        // которую спрашивают сами наборы умений в игре. Своей копии
        // у стенда нет намеренно: прибор, который сам решает, что воин
        // умеет, меряет себя.
        //
        // Откат здесь не учитывается: в стенде нет времени, а значит
        // все умения считаются готовыми. Это верхняя оценка их влияния,
        // и так честнее — заниженная оценка усыпила бы.
        if (_skillsOnBallot && soul != null)
            foreach (var action in SkillCatalog.Dominant(soul))
                s[action] = 0f;

        return s;
    }

    static Outcome Vote(List<IPersonalityModule> modules, Warrior w, DecisionContext c,
                        AOSConfig cfg, SquadStrategy strategy, List<NarrativePerk> traits = null)
    {
        var soul = Soul.FromWarrior(w);
        var scores = Candidates(c, soul);
        var loudest = new Dictionary<ActionType, (string m, float v)>();

        foreach (var module in modules)
            foreach (var action in scores.Keys.ToList())
            {
                float voice = module.Evaluate(soul, c, action);
                if (cfg.MaxVoice > 0f) voice = Mathf.Clamp(voice, -cfg.MaxVoice, cfg.MaxVoice);
                scores[action] += voice;
                if (!loudest.TryGetValue(action, out var cur) || voice > cur.v)
                    loudest[action] = (module.ModuleID, voice);
            }

        TemptationResolver.Apply(scores, c, cfg.TemptationScale);

        // Особенности — тем же местом, что в резолвере: после снаряжения, до установки отряда.
        // Масштаб — только для подбора силы (TraitsCheck); при единице — ровно Traits.Apply игры.
        if (traits != null && _traitScale == 1f) Traits.Apply(scores, traits, c);
        else if (traits != null)
            foreach (var p in traits)
                foreach (var v in Traits.Find(p.PerkName)?.Votes ?? Array.Empty<TraitVote>())
                    if (scores.ContainsKey(v.Action) && v.When(c)) scores[v.Action] += v.Bonus * _traitScale;

        if (cfg.StrategyScale > 0f)
            foreach (var mod in StrategyDatabase.GetModifiers(strategy))
                if (scores.ContainsKey(mod.Action))
                    scores[mod.Action] += mod.Bonus * cfg.StrategyScale;

        var sorted = scores.OrderByDescending(kv => kv.Value).ToList();
        var best = sorted[0];
        bool alone = sorted.Count < 2;
        float gap = alone ? 0f : best.Value - sorted[1].Value;
        float loudness = Mathf.Max(
            Mathf.Max(Mathf.Abs(best.Value), alone ? 0f : Mathf.Abs(sorted[1].Value)), 1f);
        float confidence = alone ? 1f : gap / loudness;

        var o = new Outcome
        {
            Action = best.Key,
            Module = loudest.TryGetValue(best.Key, out var t) ? t.m : "",
            Runner = sorted.Count > 1 ? sorted[1].Key : best.Key,
            Leader = best.Key,
            Gap = gap, Confidence = confidence,
            Hesitated = confidence < cfg.HesitationShare
        };
        if (o.Hesitated) { o.Action = ActionType.Idle; o.Module = ""; }

        bool obeyed = c.SatisfiedBy(o.Action);
        o.Refused = c.HasCommand && !obeyed && !o.Hesitated;
        return o;
    }

    // ---------- прогон ----------

    class Tally
    {
        public int N, WithCmd, Refused, Hesitated, RefusedButAligned;
        public Dictionary<ActionType, int> Actions = new();
        public Dictionary<string, int> Voices = new();
        public List<float> Gaps = new();
        public float RefusalRate => WithCmd > 0 ? (float)Refused / WithCmd : 0f;
        public float HesitationRate => N > 0 ? (float)Hesitated / N : 0f;
    }

    static Tally Run(int n, AOSConfig cfg, SquadStrategy strategy, int seed,
                     double commandShare = 0.5)
    {
        var r = new Random(seed);
        var modules = Modules();
        var t = new Tally();

        for (int i = 0; i < n; i++)
        {
            var w = new Warrior { Soul = MakeSoul(r, "В" + i), Loyalty = (float)(r.NextDouble() * 100) };
            bool cmd = r.NextDouble() < commandShare;
            var c = MakeContext(r, w, cmd);
            w.UnpaidMissions = c.UnpaidMissions;

            var o = Vote(modules, w, c, cfg, strategy);

            t.N++;
            t.Actions.TryGetValue(o.Action, out int a); t.Actions[o.Action] = a + 1;
            if (!string.IsNullOrEmpty(o.Module))
            { t.Voices.TryGetValue(o.Module, out int v); t.Voices[o.Module] = v + 1; }
            if (o.Hesitated) t.Hesitated++;
            if (c.HasCommand)
            {
                t.WithCmd++;
                if (o.Refused)
                {
                    t.Refused++;
                    // Приказ «Attack», а воин пошёл в атаку по своей причине —
                    // он сделал ровно то, о чём просили. Такой же случай уже
                    // разобран для отхода (Flee при CommandIsFallBack).
                    bool aligned =
                        (c.CommandType == "Attack" && o.Action == ActionType.Attack) ||
                        (c.CommandType == "Hold"   && o.Action == ActionType.Idle) ||
                        (c.CommandType == "Defend" && (o.Action == ActionType.Idle
                                                    || o.Action == ActionType.Attack));
                    if (aligned) t.RefusedButAligned++;
                }
            }
            if (t.Gaps.Count < 200000) t.Gaps.Add(o.Gap);
        }
        return t;
    }

    static string Pct<T>(Dictionary<T, int> d, int total)
    {
        return string.Join(", ", d.OrderByDescending(kv => kv.Value)
            .Select(kv => $"{kv.Key} {kv.Value * 100.0 / Math.Max(total, 1):F1}%"));
    }

    // ---------- честна ли панель пророчеств ----------
    //
    // TemperamentPredictor обещает игроку, как воин поступит в четырёх
    // положениях, и на этом обещании стоит третье требование к демо:
    // отказ можно было предотвратить, и игрок это видел. Если панель
    // ошибается, вся лестница прозрачности — ложь, а отказ читается
    // как подстава.
    //
    // Проверка: берём пророчество для положения (на тех же выдуманных
    // контекстах, что строит предсказатель), потом много раз ставим
    // воина в ПОХОЖЕЕ, но не тождественное положение — сохраняем
    // определяющий признак, остальное случайно — и смотрим, совпадает
    // ли поступок с обещанным.

    static DecisionContext Predictor(Warrior w, int kind)
    {
        var c = new DecisionContext
        {
            CurrentHP = w.MaxHP, MaxHP = w.MaxHP,
            NearbyEnemies = 2, NearbyAllies = 2, DangerLevel = 0.3f,
            UnpaidMissions = w.UnpaidMissions,
            RelationshipWithCommander = 50f,
            RecentMemories = new List<MemoryRecord>(),
            CarriedItems = new List<InventoryItem>()
        };
        if (kind == 1) c.AllyInDanger = true;
        if (kind == 2) c.NearbyLoot = 3;
        if (kind == 3) { c.HasCommand = true; c.CommandType = "Move"; c.IsEngaged = true; c.EngagedWith = 1; }
        return c;
    }

    static DecisionContext Similar(Random r, Warrior w, int kind)
    {
        var c = MakeContext(r, w, kind == 3);
        if (c.NearbyEnemies == 0) c.NearbyEnemies = 1 + r.Next(3);
        c.AllyInDanger = kind == 1;
        if (kind == 1 && c.NearbyAllies == 0) c.NearbyAllies = 1;
        c.NearbyLoot = kind == 2 ? 1 + r.Next(3) : 0;
        if (kind == 3) { c.HasCommand = true; c.CommandType = "Move"; c.IsEngaged = true; c.EngagedWith = Math.Max(1, c.EngagedWith); }
        return c;
    }

    static void Prophecy(AOSConfig cfg, int n)
    {
        Console.WriteLine("\n=== ЧЕСТНА ЛИ ПАНЕЛЬ ПРОРОЧЕСТВ ===");
        Console.WriteLine("совпало — воин поступил так, как обещала панель\n");

        string[] names = { "Пока бой ровен", "Когда падает друг",
                           "Когда рядом золото", "Когда велено отойти" };
        var modules = Modules();
        var r = new Random(101);

        // Калибровка: при какой уверенности обещание можно давать без
        // оговорок. Формулировка должна соответствовать точности, иначе
        // панель врёт даже когда движок прав.
        {
            var buckets = new (float lo, float hi, int hit, int total)[]
            {
                (0.00f, 0.10f, 0, 0), (0.10f, 0.25f, 0, 0), (0.25f, 0.50f, 0, 0),
                (0.50f, 0.80f, 0, 0), (0.80f, 1.20f, 0, 0), (1.20f, 99f, 0, 0)
            };
            var rr = new Random(202);
            for (int i = 0; i < n / 8; i++)
            {
                var w = new Warrior { Soul = MakeSoul(rr, "В"), Loyalty = (float)(rr.NextDouble() * 100) };
                int kind = rr.Next(4);
                var told = Vote(modules, w, Predictor(w, kind), cfg, SquadStrategy.Balanced);
                if (told.Hesitated) continue;
                var real = Vote(modules, w, Similar(rr, w, kind), cfg, SquadStrategy.Balanced);
                for (int b = 0; b < buckets.Length; b++)
                    if (told.Confidence >= buckets[b].lo && told.Confidence < buckets[b].hi)
                    {
                        buckets[b].total++;
                        if (real.Action == told.Action) buckets[b].hit++;
                        break;
                    }
            }
            Console.WriteLine("калибровка: уверенность → доля сбывшихся");
            foreach (var b in buckets)
                if (b.total > 50)
                    Console.WriteLine($"    {b.lo:F2}–{(b.hi > 90 ? 99 : b.hi),4:F2}  "
                        + $"{b.hit * 100.0 / b.total,5:F1}%   ({b.total} случаев)");
            Console.WriteLine();
        }

        Console.WriteLine($"{"положение",22} {"всего",9} {"уверенно",10} {"с оговоркой",12} {"колеблется",11}");
        for (int kind = 0; kind < 4; kind++)
        {
            int hit = 0, total = 0, vague = 0;
            int sureHit = 0, sureTotal = 0, softHit = 0, softTotal = 0;

            for (int i = 0; i < n / 40; i++)
            {
                var w = new Warrior { Soul = MakeSoul(r, "В"), Loyalty = (float)(r.NextDouble() * 100) };
                var told = Vote(modules, w, Predictor(w, kind), cfg, SquadStrategy.Balanced);
                if (told.Hesitated) { vague++; continue; }

                // Так предсказатель выбирает формулировку: при разрыве
                // втрое выше порога он обещает без оговорок, иначе
                // добавляет «скорее всего, но не наверняка».
                bool sure = told.Confidence > cfg.HesitationShare * 3f;

                for (int k = 0; k < 5; k++)
                {
                    var real = Vote(modules, w, Similar(r, w, kind), cfg, SquadStrategy.Balanced);
                    total++;
                    bool ok = real.Action == told.Action;
                    if (ok) hit++;
                    if (sure) { sureTotal++; if (ok) sureHit++; }
                    else      { softTotal++; if (ok) softHit++; }
                }
            }
            Console.WriteLine($"{names[kind],22} {hit * 100.0 / Math.Max(total, 1),8:F1}% "
                + $"{sureHit * 100.0 / Math.Max(sureTotal, 1),10:F1}% "
                + $"{softHit * 100.0 / Math.Max(softTotal, 1),12:F1}% "
                + $"{vague * 100.0 / Math.Max(n / 40, 1),11:F1}%");
        }
    }

    // ---------- автономный бой ----------
    //
    // AutoBattleResolver не вызывался ни разу за всю историю проекта.
    // Здесь его цикл повторён на настоящем AutoBattleContext, чтобы
    // проверить главное: собирается ли осмысленный бюллетень без сцены.
    // Прежний CombatDecisionContext возвращал мир без врагов, в нём
    // оставалось одно «стоять», и бой проходил в неподвижности.

    static void AutoBattle(AOSConfig cfg, int n)
    {
        Console.WriteLine("\n=== АВТОНОМНЫЙ БОЙ (никогда не запускался) ===");
        var modules = Modules();
        var r = new Random(303);

        int battles = Math.Max(200, n / 500);
        int draws = 0, squadWins = 0, enemyWins = 0;
        long turnSum = 0, actionSum = 0, idleSum = 0;

        for (int b = 0; b < battles; b++)
        {
            var squad = new List<Warrior>();
            var foes = new List<Warrior>();
            for (int i = 0; i < 4; i++)
            {
                squad.Add(new Warrior { Soul = MakeSoul(r, "С" + i), Attack = 5f + (float)r.NextDouble() * 4f,
                                        Loyalty = (float)(r.NextDouble() * 100), Team = Team.Player,
                                        IsCommander = i == 0, Relationships = new RelationshipSystem() });
                foes.Add(new Warrior { Soul = MakeSoul(r, "В" + i), Attack = 5f + (float)r.NextDouble() * 4f,
                                       Loyalty = (float)(r.NextDouble() * 100), Team = Team.Enemy,
                                       Relationships = new RelationshipSystem() });
            }

            int turns = 0;
            while (turns < 20 && squad.Exists(w => !w.IsDead) && foes.Exists(e => !e.IsDead))
            {
                foreach (var w in squad.Where(x => !x.IsDead).ToList())
                {
                    var ctx = AutoBattleContext.Create(w, squad, foes);
                    var o = Vote(modules, w, ctx, cfg, SquadStrategy.Balanced);
                    actionSum++; if (o.Action == ActionType.Idle) idleSum++;
                    if (o.Action == ActionType.Attack)
                    {
                        var t = foes.Where(x => !x.IsDead).OrderBy(x => x.HP).FirstOrDefault();
                        t?.TakeDamage(w.Attack);
                    }
                    else if (o.Action == ActionType.SaveAlly)
                    {
                        var a = squad.Where(x => !x.IsDead && x != w && x.HP < x.MaxHP * 0.5f)
                                     .OrderBy(x => x.HP).FirstOrDefault();
                        a?.Heal(5f);
                    }
                }
                foreach (var e in foes.Where(x => !x.IsDead).ToList())
                {
                    var ctx = AutoBattleContext.Create(e, foes, squad);
                    var o = Vote(modules, e, ctx, cfg, SquadStrategy.Balanced);
                    actionSum++; if (o.Action == ActionType.Idle) idleSum++;
                    if (o.Action == ActionType.Attack)
                    {
                        var t = squad.Where(x => !x.IsDead).OrderBy(x => x.HP).FirstOrDefault();
                        t?.TakeDamage(e.Attack);
                    }
                }
                turns++;
            }

            turnSum += turns;
            bool squadAlive = squad.Exists(w => !w.IsDead);
            bool foesAlive = foes.Exists(e => !e.IsDead);
            if (squadAlive && foesAlive) draws++;
            else if (squadAlive) squadWins++;
            else enemyWins++;
        }

        Console.WriteLine($"боёв: {battles}, средняя длина {turnSum / (double)battles:F1} ходов "
                        + $"(предел 20)");
        Console.WriteLine($"исходы: победа отряда {squadWins * 100.0 / battles:F0}%, "
                        + $"поражение {enemyWins * 100.0 / battles:F0}%, "
                        + $"ничья по истечении ходов {draws * 100.0 / battles:F0}%");
        Console.WriteLine($"бездействие: {idleSum * 100.0 / Math.Max(actionSum, 1):F1}% решений");
        Console.WriteLine(idleSum * 100.0 / Math.Max(actionSum, 1) > 80
            ? "  ВНИМАНИЕ: бой проходит в неподвижности — бюллетень пуст"
            : "  бой идёт: воины действуют");
    }

    // ---------- слухи ----------
    // RumourManager тоже не вызывался ни разу. Проверяем главное:
    // выходит ли что-нибудь наружу и накапливается ли молва.

    static void Rumours()
    {
        Console.WriteLine("\n=== СЛУХИ (никогда не запускались) ===");
        RumourManager.Clear();

        var r = new Random(404);
        var squad = new List<Warrior>();
        for (int i = 0; i < 5; i++)
            squad.Add(new Warrior { Soul = MakeSoul(r, "Воин" + i), Team = Team.Player,
                                    Relationships = new RelationshipSystem() });
        var enemy = new Warrior { Soul = MakeSoul(r, "Чужой"), Team = Team.Enemy,
                                  Relationships = new RelationshipSystem() };

        var hero = squad[0];

        // Один слушатель слышит о герое трижды — молва должна копиться,
        // а текст обновляться вместе с деянием.
        RumourManager.Spread(squad[1], hero, DeedType.SaveAlly, 30f);
        // What отдаёт живой объект, а не снимок — значение надо забрать сразу.
        float progress1 = RumourManager.What(squad[1], hero).Progress;
        string text1 = RumourManager.What(squad[1], hero).Text;

        RumourManager.Spread(squad[1], hero, DeedType.LastStand, 30f);
        RumourManager.Spread(squad[1], hero, DeedType.LastStand, 30f);
        var after3 = RumourManager.What(squad[1], hero);

        Console.WriteLine($"  копится:  после первого {progress1:F0}, "
                        + $"после трёх {after3.Progress:F0}");
        Console.WriteLine($"  текст:    было «{text1}», стало «{after3.Text}»");
        Console.WriteLine($"  верит:    {RumourManager.Believes(squad[1], hero)} "
                        + $"(порог {RumourManager.ConfirmAt:F0})");

        // Остальные тоже слышат — считаем, сколько верят.
        for (int i = 2; i < squad.Count; i++)
            RumourManager.Spread(squad[i], hero, DeedType.LastStand, 120f);
        Console.WriteLine($"  верящих в отряде: {RumourManager.BelieverCount(hero)} из {squad.Count - 1}");

        // Чужому не рассказывают.
        RumourManager.Spread(enemy, hero, DeedType.Kill, 200f);
        Console.WriteLine($"  чужой услышал: {(RumourManager.What(enemy, hero) == null ? "нет" : "ДА — ошибка")}");

        // Сам о себе не сплетничает.
        RumourManager.Spread(hero, hero, DeedType.Kill, 200f);
        Console.WriteLine($"  сам о себе:    {(RumourManager.What(hero, hero) == null ? "нет" : "ДА — ошибка")}");

        // Пустые аргументы не роняют.
        RumourManager.Spread(null, hero, DeedType.Kill, 10f);
        RumourManager.Spread(squad[1], null, DeedType.Kill, 10f);
        Console.WriteLine("  пустые аргументы: не уронили");

        RumourManager.Clear();
        Console.WriteLine($"  после Clear: слухов о герое {RumourManager.About(hero).Count}");
    }

    // ---------- мирные миссии ----------
    //
    // FalseGodQuest содержит таблицу «грех × мораль → поступок» на
    // пятнадцать строк — авторский замысел того, как командир решает
    // судьбу деревни. ResolveCommander её не читает: он зовёт
    // голосование, у которого до сегодня не было ни одного голосующего.
    //
    // Проверка прямая: воспроизводит ли голосование таблицу.

    static void Missions(AOSConfig cfg)
    {
        Console.WriteLine("\n=== МИРНЫЕ МИССИИ: сходится ли с таблицей квеста ===");

        var table = new (SinType sin, MoralType moral, MissionAction want)[]
        {
            (SinType.Wrath, MoralType.Vicious, MissionAction.KillEveryone),
            (SinType.Wrath, MoralType.Neutral, MissionAction.KillTraveler),
            (SinType.Wrath, MoralType.Pious,   MissionAction.KillTraveler),
            (SinType.Pride, MoralType.Vicious, MissionAction.DestroyAltar),
            (SinType.Pride, MoralType.Neutral, MissionAction.SanctifyAltar),
            (SinType.Pride, MoralType.Pious,   MissionAction.SanctifyAltar),
            (SinType.Greed, MoralType.Vicious, MissionAction.TaxVillage),
            (SinType.Greed, MoralType.Neutral, MissionAction.TaxVillage),
            (SinType.Greed, MoralType.Pious,   MissionAction.TaxVillage),
            (SinType.Sloth, MoralType.Vicious, MissionAction.IgnoreVillage),
            (SinType.Sloth, MoralType.Neutral, MissionAction.IgnoreVillage),
            (SinType.Sloth, MoralType.Pious,   MissionAction.IgnoreVillage),
            (SinType.Envy,  MoralType.Vicious, MissionAction.EnslaveVillage),
            (SinType.Envy,  MoralType.Neutral, MissionAction.EnslaveVillage),
            (SinType.Envy,  MoralType.Pious,   MissionAction.HelpVillage),
        };

        var available = new List<MissionAction>
        {
            MissionAction.KillEveryone, MissionAction.KillTraveler,
            MissionAction.DestroyAltar, MissionAction.SanctifyAltar,
            MissionAction.TaxVillage,   MissionAction.IgnoreVillage,
            MissionAction.EnslaveVillage, MissionAction.HelpVillage
        };

        var modules = Modules();
        int hit = 0;

        foreach (var row in table)
        {
            var spectra = new float[7];
            spectra[(int)row.sin] = 80f;
            var soul = new SoulData("К", row.moral, 2, spectra);
            var w = new Warrior { Soul = soul, Loyalty = 50f };

            var ctx = new MissionContext
            {
                HasAltar = true, IsVillageIntact = true, HasInnocentVictims = true,
                RecentMemories = new List<MemoryRecord>(),
                CarriedItems = new List<InventoryItem>()
            };

            var scores = new Dictionary<MissionAction, float>();
            foreach (var a in available) scores[a] = 0f;

            var s2 = Soul.FromWarrior(w);
            int voices = 0;
            foreach (var m in modules)
            {
                if (!(m is IMissionModule mm)) continue;
                voices++;
                foreach (var a in available) scores[a] += mm.EvaluateMission(s2, ctx, a);
            }

            var best = scores.OrderByDescending(kv => kv.Value).First();
            bool ok = best.Key == row.want;
            if (ok) hit++;

            Console.WriteLine($"  {(ok ? "+" : "-")} {row.sin,-8} {row.moral,-8} "
                + $"таблица {row.want,-14} голосование {best.Key,-14}"
                + (voices == 0 ? "  (НЕТ ГОЛОСУЮЩИХ)" : ""));
        }

        Console.WriteLine($"\n  сошлось {hit} из {table.Length}");
    }


    // ---------- где голос упирается в потолок ----------

    static DecisionContext TypicalContext()
    {
        var c = new DecisionContext
        {
            NearbyEnemies = 3, NearbyAllies = 2, NearbyLoot = 1,
            CurrentHP = 60f, MaxHP = 100f, DangerLevel = 0.7f,
            AllyInDanger = true, HasCommand = true, CommandType = "Attack",
            RelationshipWithCommander = 50f, Fatigue = 0.3f,
            RecentMemories = new List<MemoryRecord>(),
            CarriedItems = new List<InventoryItem>()
        };
        c.EngagedWith = 1; c.IsEngaged = true;
        return c;
    }

    static void Saturation(AOSConfig cfg)
    {
        Console.WriteLine("\n=== НАСЫЩЕНИЕ: при каком грехе модуль упирается в MaxVoice ===");
        Console.WriteLine($"MaxVoice = {cfg.MaxVoice}\n");

        var ctx = TypicalContext();
        var actions = new[] { ActionType.Attack, ActionType.Flee, ActionType.Idle,
                              ActionType.Loot, ActionType.SaveAlly, ActionType.ObeyCommand };

        foreach (var m in Modules())
        {
            int at = -1;
            float peakAt100 = 0f;
            for (int v = 1; v <= 200 && at < 0; v++)
            {
                var spectra = new float[7];
                for (int i = 0; i < 7; i++) spectra[i] = v;
                var soul = new Soul
                {
                    Name = "T", Spectra = spectra,
                    Morality = MoralityType.Neutral,
                    Loyalty = Math.Min(v, 100)
                };
                foreach (var a in actions)
                {
                    float voice = Math.Abs(m.Evaluate(soul, ctx, a));
                    if (v == 100 && voice > peakAt100) peakAt100 = voice;
                    if (voice >= cfg.MaxVoice) { at = v; break; }
                }
            }

            string verdict = at < 0
                ? $"не упирается (громче всего при 100: {peakAt100:F0})"
                : at <= 100
                    ? $"упирается при {at}  ← выше этого разницы нет"
                    : $"упирается при {at}";
            Console.WriteLine($"  {m.ModuleID,-10} {verdict}");
        }
    }

    static void CapComparison(int n, AOSConfig cfg)
    {
        Console.WriteLine("\n=== ПОТОЛОК ШКАЛЫ: меняется ли решение выше 100 ===");

        var modules = Modules();
        int[] caps = { 100, 40, 60, 80, 125, 150, 200 };
        var differs = new int[caps.Length];

        var r = new Random(7);
        for (int i = 0; i < n; i++)
        {
            var baseSoul = MakeSoul(r, "Б");
            var spectra = baseSoul.CopySpectra();

            int dom = 0;
            for (int k = 1; k < 7; k++)
                if (Math.Abs(spectra[k]) > Math.Abs(spectra[dom])) dom = k;

            var w = new Warrior { Loyalty = (float)(r.NextDouble() * 100) };
            var c = MakeContext(r, w, r.NextDouble() < 0.5);

            ActionType baseline = default;
            for (int ci = 0; ci < caps.Length; ci++)
            {
                var sp = (float[])spectra.Clone();
                sp[dom] = Math.Sign(sp[dom]) * caps[ci];
                w.Soul = new SoulData("Б", (MoralType)baseSoul.Moral, 2, sp);

                var o = Vote(modules, w, c, cfg, SquadStrategy.Balanced);
                if (ci == 0) baseline = o.Action;
                else if (o.Action != baseline) differs[ci]++;
            }
        }

        Console.WriteLine($"  выборка: {n:N0} положений, доминирующий грех поднят до потолка\n");
        for (int ci = 1; ci < caps.Length; ci++)
            Console.WriteLine($"  потолок {caps[ci],3}: решение отличается от потолка 100 "
                            + $"в {differs[ci] * 100.0 / n:F1}% случаев");
    }


    // ---------- навык командования ----------

    static void LeadershipCheck()
    {
        Console.WriteLine("\n=== НАВЫК КОМАНДОВАНИЯ: одна ось, одно следствие ===");

        int bad = 0;
        void Check(bool ok, string what)
        {
            if (!ok) { bad++; Console.WriteLine($"  ПРОВАЛ: {what}"); }
        }

        // Рядовой ведёт, но мало. Это и есть разница «командир — рядовой».
        Check(Leadership.SquadSize(0f) == Leadership.PrivateSquad, "ноль навыка уводит троих");
        Check(!Leadership.IsExperienced(0f), "ноль навыка — не командир");
        Check(Leadership.IsExperienced(25f), "двадцать пять — уже командир");

        // Предел и края шкалы.
        Check(Leadership.SquadSize(100f) == Leadership.MaxSquad, "сотня уводит двенадцать");
        Check(Leadership.SquadSize(-50f) == Leadership.PrivateSquad, "минус не ломает шкалу");
        Check(Leadership.SquadSize(9000f) == Leadership.MaxSquad, "выше сотни не растёт");

        // Монотонность: больше опыта — не меньше людей.
        int prev = 0;
        for (int v = 0; v <= 100; v++)
        {
            int size = Leadership.SquadSize(v);
            Check(size >= prev, $"навык {v} уводит не меньше предыдущего");
            prev = size;
        }

        // Порог демо: миссия доли 3 требует пятерых. Опытные проходят,
        // рядовой — нет, и именно это объясняет игроку, зачем нужен старший.
        Check(!Leadership.CanLead(0f, 5), "рядовой не уводит пятерых");
        Check(Leadership.CanLead(25f, 5), "Брат Хальд (25) уводит пятерых");
        Check(Leadership.CanLead(40f, 5), "Мара Сквалыга (40) уводит пятерых");
        Check(Leadership.CanLead(55f, 5), "Вейн Тихий (55) уводит пятерых");

        // Игрок не должен видеть цифр нигде.
        foreach (float v in new[] { 0f, 25f, 40f, 55f, 90f })
        {
            string text = Leadership.Describe(v);
            Check(!text.Any(char.IsDigit), $"описание навыка {v} без цифр: «{text}»");
        }
        Check(!Leadership.Shortfall(0f, 5).Any(char.IsDigit), "нехватка описана без цифр");

        Console.WriteLine($"  состав лагеря: рядовой {Leadership.SquadSize(0f)}, "
                        + $"Хальд {Leadership.SquadSize(25f)}, "
                        + $"Мара {Leadership.SquadSize(40f)}, "
                        + $"Вейн {Leadership.SquadSize(55f)}, "
                        + $"Карган {Leadership.SquadSize(90f)}");
        Console.WriteLine($"  словами: рядовой — «{Leadership.Describe(0f)}», "
                        + $"Вейн — «{Leadership.Describe(55f)}»");
        Console.WriteLine($"  не проходит: «{Leadership.Shortfall(0f, 5)}»");
        Console.WriteLine(bad == 0 ? "\n  все проверки прошли" : $"\n  ПРОВАЛОВ: {bad}");
    }

    // ---------- возвращение отряда ----------

    /// <summary>
    /// Эпилог. Числа отсюда ушли: сколько вернулось, считает
    /// <c>Gameplay.Expedition</c> настоящим боем, а он живёт в Unity
    /// и стенду недоступен (см. docs/12-BALANCE.md, «Вылазка стала боем»).
    ///
    /// Осталось то, что стенд проверить может и обязан: **сходятся ли
    /// слова Каргана с тем, что движок правда делает.** Раньше они
    /// расходились молча — таблица хвалила Жадность за сбережённых людей,
    /// а движок терял с ней людей больше всех после Уныния.
    /// </summary>
    static void HomecomingCheck(AOSConfig cfg)
    {
        Console.WriteLine("\n=== ЭПИЛОГ: сходятся ли слова с движком ===");

        int bad = 0;
        void Check(bool ok, string what)
        {
            if (!ok) { bad++; Console.WriteLine($"  ПРОВАЛ: {what}"); }
        }

        // Оба рода: в демо женщин нет, но род у старшего есть, и женские
        // слова обязаны быть не пустыми и без цифр так же, как мужские.
        foreach (SinType sin in Enum.GetValues(typeof(SinType)))
        foreach (Gender g in new[] { Gender.Male, Gender.Female })
        {
            Check(!string.IsNullOrEmpty(Homecoming.Story(sin, g)), $"{sin}/{g}: объяснение есть");
            Check(!Homecoming.Story(sin, g).Any(char.IsDigit), $"{sin}/{g}: объяснение без цифр");
            Check(!string.IsNullOrEmpty(Homecoming.Guess(sin, g)), $"{sin}/{g}: догадка есть");
            Check(!Homecoming.Guess(sin, g).Any(char.IsDigit), $"{sin}/{g}: догадка без цифр");
        }

        // Женская форма — действительно женская. Догадка — всегда глагол
        // прошедшего времени, и у старшей она обязана отличаться; в объяснении
        // о старшей не должно остаться «он».
        foreach (SinType sin in Enum.GetValues(typeof(SinType)))
        {
            Check(Homecoming.Guess(sin, Gender.Female) != Homecoming.Guess(sin, Gender.Male),
                  $"{sin}: догадка о старшей — в мужском роде: {Homecoming.Guess(sin, Gender.Female)}");
            Check(!System.Text.RegularExpressions.Regex.IsMatch(Homecoming.Story(sin, Gender.Female), @"\b[Оо]н\b"),
                  $"{sin}: у старшей в объяснении «он»");
        }

        // Догадка обязана отличать командиров друг от друга — иначе
        // выбор старшего не слышен в тот же вечер, когда он сделан.
        var guesses = new HashSet<string>();
        var stories = new HashSet<string>();
        foreach (SinType sin in new[] { SinType.Sloth, SinType.Wrath, SinType.Greed })
        {
            guesses.Add(Homecoming.Guess(sin, Gender.Male));
            stories.Add(Homecoming.Story(sin, Gender.Male));
        }
        Check(guesses.Count == 3, "три канонных греха гадают по-разному");
        Check(stories.Count == 3, "три канонных греха объясняются по-разному");

        // Ни одно объяснение не имеет права обещать засаду: засады
        // в автономном бою нет, и именно на ней слова расходились
        // с движком сильнее всего.
        foreach (SinType sin in Enum.GetValues(typeof(SinType)))
        {
            Check(!Homecoming.Story(sin, Gender.Male).Contains("засад"), $"{sin}: объяснение без засады");
            Check(!Homecoming.Guess(sin, Gender.Male).Contains("засад"), $"{sin}: догадка без засады");
        }

        // Главное: порядок. Слова написаны под движок — значит движок
        // обязан этот порядок подтверждать, а не наоборот.
        var table = Expedition(cfg, Modules(), 5, 200, 5, 6f, "сверка слов с движком");

        Check(table[SinType.Sloth] < table[SinType.Wrath],
            "Уныние возвращает меньше Гнева — как и говорят слова");
        Check(table[SinType.Greed] < table[SinType.Wrath],
            "Жадность возвращает меньше Гнева — прежняя таблица утверждала обратное");

        double worst = table.Values.Min();
        Check(Math.Abs(table[SinType.Sloth] - worst) < 1e-9,
            "хуже всех Уныние");

        Console.WriteLine(bad == 0 ? "  все проверки прошли" : $"  ПРОВАЛОВ: {bad}");
    }

    /// <summary>
    /// Куда ложится взгляд игрока и что считается «подойти к столу».
    ///
    /// Тихая ошибка здесь стоила бы всей сцены 2: совет, открывшийся сам
    /// на первом кадре, выглядит точно так же, как совет, к которому
    /// игрок подошёл, — и разницу видно только по тому, что игрок ничего
    /// не делал.
    /// </summary>
    static void CampFocusCheck()
    {
        Console.WriteLine("\n=== ЛАГЕРЬ: куда смотрит игрок ===");

        int bad = 0;
        void Check(bool ok, string what)
        {
            if (!ok) { bad++; Console.WriteLine($"  ПРОВАЛ: {what}"); }
        }

        // Взгляд ровно вниз с высоты 4 падает под ноги.
        Check(CampFocus.TryGroundPoint(new Vector3(2f, 4f, -3f),
                new Vector3(0f, -1f, 0f), 0f, out var under), "вниз: точка есть");
        Check(MathF.Abs(under.x - 2f) < 0.01f && MathF.Abs(under.z + 3f) < 0.01f,
            "вниз: падает под ноги");

        // Горизонт не пересекает землю нигде. Наивная формула вернула бы
        // сюда ноль и решила бы, что игрок стоит в начале координат —
        // то есть у костра, то есть почти у стола.
        Check(!CampFocus.TryGroundPoint(new Vector3(0f, 4f, 0f),
                new Vector3(0f, 0f, 1f), 0f, out _), "горизонт: точки нет");
        Check(!CampFocus.TryGroundPoint(new Vector3(0f, 4f, 0f),
                new Vector3(0f, 1f, 1f), 0f, out _), "вверх: точки нет");
        Check(!CampFocus.TryGroundPoint(new Vector3(0f, 0f, 0f),
                new Vector3(0f, -1f, 1f), 0f, out _), "камера на земле: точки нет");
        Check(!CampFocus.TryGroundPoint(new Vector3(0f, -2f, 0f),
                new Vector3(0f, -1f, 1f), 0f, out _), "камера под землёй: точки нет");

        // Наклон 45 с высоты 4: точка ровно в четырёх метрах впереди.
        Check(CampFocus.TryGroundPoint(new Vector3(0f, 4f, 0f),
                new Vector3(0f, -1f, 1f), 0f, out var slant), "наклон: точка есть");
        Check(MathF.Abs(slant.z - 4f) < 0.01f, "наклон 45 с высоты 4 даёт 4 вперёд");

        // Высота в «подойти» не участвует: подняться над столом — не то же
        // самое, что подойти к нему.
        Check(MathF.Abs(CampFocus.GroundDistance(
                new Vector3(0f, 100f, 0f), new Vector3(3f, 0f, 4f)) - 5f) < 0.01f,
            "расстояние считается по земле");

        // Радиус ноль и меньше никого не пускает — иначе выключённая
        // проверка выглядела бы как пройденная.
        Check(!CampFocus.Reached(new Vector3(0f, 4f, 0f), new Vector3(0f, -1f, 0f),
                Vector3.zero, 0f), "нулевой радиус не срабатывает");

        // Настоящая постановка лагеря: открывающий кадр не должен
        // дотягиваться до шара. Это те же числа, что стоят в сборщике сцен.
        var eye = new Vector3(0f, 3.5f, -12.5f);
        var forward = new Vector3(0f, -MathF.Sin(13f * MathF.PI / 180f),
                                      MathF.Cos(13f * MathF.PI / 180f));
        var ball = new Vector3(3.0f, 1.22f, 2.2f);

        Check(!CampFocus.Reached(eye, forward, ball, CampFocus.TableReach),
            "открывающий кадр НЕ дотягивается до стола");

        CampFocus.TryGroundPoint(eye, forward, ball.y, out var opening);
        float away = CampFocus.GroundDistance(opening, ball);
        Check(away > CampFocus.TableReach + 1.5f, "запас до стола больше полутора метров");

        // А дойти можно: сместим камеру туда, куда ведёт WASD.
        Check(CampFocus.Reached(eye + new Vector3(3.0f, 0f, 4.8f), forward,
                ball, CampFocus.TableReach), "подойдя, игрок стол достаёт");

        Console.WriteLine($"  от открывающего кадра до шара {away:F2} м "
                        + $"при радиусе {CampFocus.TableReach:F1}");
        Console.WriteLine(bad == 0 ? "  все проверки прошли" : $"  ПРОВАЛОВ: {bad}");
    }

    /// <summary>
    /// Лестница прозрачности: кому что позволено видеть.
    ///
    /// Главное здесь — что четвёртая ступень заперта, а не выключена.
    /// Выключенное однажды включают по ошибке, и тогда игрок видит очки
    /// и веса — то самое, чего правило «игрок не видит цифр» не допускает
    /// нигде и никогда.
    /// </summary>
    static void BodyMotionCheck()
    {
        Console.WriteLine("\n=== ТЕЛО: во что превращается решение ===");

        int bad = 0;
        void Check(bool ok, string what)
        {
            if (!ok) { bad++; Console.WriteLine($"  ПРОВАЛ: {what}"); }
        }

        var contract = BodyMotion.All();
        Console.WriteLine($"  договор с художником: {string.Join(", ", contract)}");

        // Каждое решение обязано во что-то превращаться, и только
        // в то, что художник обещал нарисовать. Состояние, которого
        // нет в договоре, — это анимация, которую никто не заказывал:
        // Animator.Play по чужому имени молча ничего не делает.
        var used = new Dictionary<string, int>();

        foreach (ActionType act in Enum.GetValues(typeof(ActionType)))
        {
            string state = BodyMotion.For(act);

            Check(!string.IsNullOrWhiteSpace(state), $"{act} не превращается ни во что");
            Check(contract.Contains(state),
                  $"{act} просит состояние «{state}», которого нет в договоре");

            used[state] = used.GetValueOrDefault(state) + 1;
        }

        Console.WriteLine($"\n  {"состояние",-10} решений");
        foreach (var kv in used.OrderByDescending(x => x.Value))
            Console.WriteLine($"  {kv.Key,-10} {kv.Value}");

        // Побег обязан быть отдельным. Всё остальное можно свести
        // к удару и ходьбе, но ровно ради побега всё и затевалось:
        // подпись «Сбегает» над телом, которое бьёт, — враньё.
        Check(BodyMotion.For(ActionType.Flee) == BodyMotion.Flee,
              "побег выглядит не побегом — подпись «Сбегает» осталась "
            + "подписью к ничему");

        Check(BodyMotion.For(ActionType.Idle) == BodyMotion.Idle,
              "стояние выглядит не стоянием");
        Check(BodyMotion.For(ActionType.Attack) == BodyMotion.Attack,
              "драка выглядит не дракой");
        Check(BodyMotion.For(ActionType.Loot) == BodyMotion.Walk,
              "поход за добычей выглядит не ходьбой");

        // Пять состояний, разговор и пара «достать — убрать оружие» (автор,
        // 29 сентября: «сделай возможность доставать и убирать оружие»;
        // клипы Draw и Sheathe — коммит ba0f038, 1 октября). Девятое означает,
        // что кто-то начал заводить анимацию на каждое умение, а их полсотни.
        // До 16 октября рамка стояла на шести и падала с 1 октября молча:
        // вывод стенда никто не читал целиком.
        //
        // 26.11: рамка мерила весь договор, а с 22.10 по 29.10 в него легли пять клипов сцен — сесть
        // за карты, копать, вызов арьергарда, сбор души, балалайка (коммиты 11337db5…19dbab32). Это
        // не «анимация на умение», а сцены, и с ними рамка падала месяц молча — вторично. Мерим то,
        // ради чего она стоит: во сколько состояний сводятся решения AOS; клипы сцен — списком.
        Check(used.Count <= 8,
              $"решения разошлись на {used.Count} состояний: рамка «пять анимаций, "
            + "не пятьдесят» поехала");
        var scenic = contract.Where(s => !used.ContainsKey(s)).ToArray();
        Console.WriteLine($"  клипы вне решений (сцены, движение, смерть): {string.Join(", ", scenic)}");

        Console.WriteLine(bad == 0 ? "  Тело: чисто." : $"  Тело: провалов {bad}.");
    }

    static void GenderCheck()
    {
        Console.WriteLine("\n=== РОД: согласуется ли текст ===");

        int bad = 0;
        void Check(bool ok, string what)
        {
            if (!ok) { bad++; Console.WriteLine($"  ПРОВАЛ: {what}"); }
        }

        // ── 1. Местоимения: целыми словами и только ими ──
        var pairs = new (string was, string now)[]
        {
            ("он думает о своей доле", "она думает о своей доле"),
            ("его обступили со всех сторон", "её обступили со всех сторон"),
            ("ему до сих пор не заплатили", "ей до сих пор не заплатили"),
            ("на нём нет живого места", "на ней нет живого места"),
            ("силы у него на исходе", "силы у неё на исходе"),
        };

        foreach (var (was, now) in pairs)
        {
            string got = Grammar.Her(was);
            Check(got == now, $"«{was}» → «{got}», а надо «{now}»");
        }

        // Слово, внутри которого спрятано местоимение, трогать нельзя.
        Check(Grammar.Her("его обступили со всех сторон").Contains("сторон"),
              "«сторон» испорчено заменой: местоимение поймано внутри слова");
        Check(Grammar.Her("оно того стоит") == "оно того стоит",
              "тронуто слово, которое не местоимение");
        Check(Grammar.Her("Он ждёт").StartsWith("Она"),
              "заглавная буква потеряна");
        Check(Grammar.For(Gender.Male, "он ждёт") == "он ждёт",
              "мужской род тронут");

        // ── 1а. Имя в дательном: «бросился к Косому Ждану» ──
        // Весь отряд пролога, ремёсла и прозвища охотников: закрытый набор,
        // и каждое имя сверено руками (14-HANDOFF §111: «к Косой Ждан»).
        var dative = new (string name, Gender g, string want)[]
        {
            ("Карган Старый Ворон",       Gender.Male,   "Каргану Старому Ворону"),
            ("Вейн Тихий",                Gender.Male,   "Вейну Тихому"),
            ("Марга Копатель",            Gender.Male,   "Марге Копателю"),
            ("Брат Хальд",                Gender.Male,   "Брату Хальду"),
            ("Одноглазый Хорь",           Gender.Male,   "Одноглазому Хорю"),
            ("Толстый Ю",                 Gender.Male,   "Толстому Ю"),
            ("Лиска",                     Gender.Female, "Лиске"),
            ("Немой Гурт",                Gender.Male,   "Немому Гурту"),
            ("Косой Ждан",                Gender.Male,   "Косому Ждану"),
            ("Греховод",                  Gender.Male,   "Греховоду"),
            ("Охотник",                   Gender.Male,   "Охотнику"),
            ("Охотник-следопыт Хромой",   Gender.Male,   "Охотнику-следопыту Хромому"),
            ("Ловчий Рыжий",              Gender.Male,   "Ловчему Рыжему"),
            ("Инквизитор Седой",          Gender.Male,   "Инквизитору Седому"),
            ("Гертон Крестьянин",         Gender.Male,   "Гертону Крестьянину"),
            ("Костекоп Гертон",           Gender.Male,   "Костекопу Гертону"),
            ("Сквип Паук",                Gender.Male,   "Сквипу Пауку"),
            ("Гертон из Вельска",         Gender.Male,   "Гертону из Вельска"),
            ("Косая Мара",                Gender.Female, "Косой Маре"),
        };
        foreach (var (name, g, want) in dative)
        {
            string got = Grammar.Dative(name, g);
            Check(got == want, $"к кому: «{name}» → «{got}», а надо «{want}»");
        }

        // ── 2. Глаголы: обе формы и они разные ──
        Console.WriteLine($"\n  {"поступок",-18} {"он",-26} она");

        int same = 0, named = 0;
        var ctxNone = TypicalContext();
        ctxNone.HasCommand = false;

        foreach (ActionType act in Enum.GetValues(typeof(ActionType)))
        {
            if (Moment.Loudness(act) == Notice.None) continue;

            named++;
            string he = PhraseGenerator.Did(act, ctxNone, Gender.Male);
            string she = PhraseGenerator.Did(act, ctxNone, Gender.Female);

            if (he == she) same++;
            Console.WriteLine($"  {act,-18} {he,-26} {she}");
        }

        Check(named > 0, "объявляемых поступков не нашлось вовсе");
        Check(same == 0, $"{same} поступков звучат одинаково в обоих родах — "
                       + "где-то забыли вторую форму");

        // Ловушка на механическое правило: «пошёл» даёт «пошла»,
        // и никакая замена окончания этого не берёт.
        Check(PhraseGenerator.Did(ActionType.Loot, ctxNone, Gender.Female) == "пошла за добычей",
              "«пошёл» превратился не в «пошла» — правило по окончанию соврало");

        Check(PhraseGenerator.Did(ActionType.Flee, ctxNone, Gender.Female) == "сбежала",
              "побег в женском роде назван неверно");

        // ── 3. Отказ женщины целиком: имя, причина, поступок ──
        // План 69 §7 (20.11): в личной вылазке отказ женщины звучал
        // «ему… остался». Каждая часть строки по отдельности проверена
        // выше; здесь — что они сходятся в одной строке журнала.
        var woman = new Warrior
        {
            Soul = new SoulData("Лиска", MoralType.Neutral, 1, new float[7], null, Gender.Female),
            Loyalty = 50f
        };
        foreach (var (voice, act) in new[] { ("Sloth", ActionType.Idle), ("Fear", ActionType.Flee),
                                             ("Greed", ActionType.Loot), ("Wrath", ActionType.Attack) })
        {
            var refusal = new Decision { Action = act, TopModule = voice, RefusedCommand = true };
            string refusalLine = PhraseGenerator.LogLine(woman, TypicalContext(), refusal);
            Console.WriteLine($"  отказ женщины ({voice}): «{refusalLine}»");
            Check(refusalLine.Contains("не выполнила")
                  && !System.Text.RegularExpressions.Regex.IsMatch(refusalLine,
                         @"\b([Оо]н|его|ему|нём|него|остался|устал|сбежал|пошёл|бросился|выполнил)\b"),
                  $"отказ женщины в мужском роде ({voice}): «{refusalLine}»");
        }

        Console.WriteLine(bad == 0 ? "  Род: чисто." : $"  Род: провалов {bad}.");
    }

    static void CommitmentCheck()
    {
        Console.WriteLine("\n=== ОБЯЗАТЕЛЬСТВО: держится ли запрет ===");

        int bad = 0;
        void Check(bool ok, string what)
        {
            if (!ok) { bad++; Console.WriteLine($"  ПРОВАЛ: {what}"); }
        }

        Commitment.Reset();
        Check(!Commitment.On, "обязательство взято само собой");
        Check(Commitment.CanLoad, "в свободной игре не грузится");

        Commitment.Set(true);
        Check(Commitment.On, "обязательство не взялось");
        Check(!Commitment.CanLoad,
              "в ответственной игре можно грузиться — тогда отказ ничего не стоит, "
            + "и весь движок работает впустую");

        // Запрет обязан объясняться. Молчащая клавиша читается как
        // поломка, а этот запрет — половина замысла.
        Check(!string.IsNullOrWhiteSpace(Commitment.WhyNoLoad),
              "запрет на загрузку ничем не объяснён");
        Check(!Commitment.WhyNoLoad.Any(char.IsDigit),
              "в объяснении запрета появилась цифра");

        foreach (bool on in new[] { false, true })
        {
            string name = Commitment.Describe(on);
            Console.WriteLine($"  {(on ? "с обязательством" : "свободно"),-18} «{name}»");
            Check(!string.IsNullOrWhiteSpace(name), "режим не назван");
            Check(!name.Any(char.IsDigit), "в названии режима появилась цифра");
        }

        Commitment.Set(false);
        Check(Commitment.CanLoad, "обязательство не снимается");

        Commitment.Reset();
        Console.WriteLine(bad == 0 ? "  Обязательство: чисто."
                                   : $"  Обязательство: провалов {bad}.");
    }

    static void ClarityFlagsCheck()
    {
        Console.WriteLine("\n=== ГАЛОЧКИ: разбирается ли лестница на части ===");

        int bad = 0;
        void Check(bool ok, string what)
        {
            if (!ok) { bad++; Console.WriteLine($"  ПРОВАЛ: {what}"); }
        }

        Transparency.Reset();

        // ── 1. Ступени накопительные ──
        // Повысить прозрачность и что-то при этом потерять нельзя:
        // иначе лестница перестаёт быть лестницей.
        var steps = new[] { Clarity.Silent, Clarity.Icons, Clarity.Tooltips,
                            Clarity.Log, Clarity.Trace };

        Console.WriteLine($"  {"ступень",-10} что показывает");
        foreach (var step in steps)
        {
            var set = Transparency.Preset(step);
            var names = Transparency.Pieces()
                .Where(p => (set & p) == p)
                .Select(Transparency.Describe);
            Console.WriteLine($"  {step,-10} {(names.Any() ? string.Join(", ", names) : "ничего")}");
        }

        for (int i = 1; i < steps.Length; i++)
        {
            var lower = Transparency.Preset(steps[i - 1]);
            var upper = Transparency.Preset(steps[i]);
            Check((upper & lower) == lower,
                  $"{steps[i]} теряет то, что показывала {steps[i - 1]}");
        }

        // ── 2. Замок на цифрах ──
        // Он и есть всё правило «игрок не видит чисел». Обойти его
        // не должно ни ступенью, ни своей галочкой.
        Transparency.Reset();
        Check(!Transparency.Shows(Detail.Trace), "игрок видит внутренности по умолчанию");

        var got = Transparency.SetCustom(Detail.Trace | Detail.Log);
        Check((got & Detail.Trace) == 0,
              "своя галочка открыла игроку цифры — замка нет");
        Check((got & Detail.Log) == Detail.Log,
              "вместе с цифрами срезали и журнал");

        Transparency.SetDeveloper(true);
        Transparency.SetCustom(Detail.Trace);
        Check(Transparency.Shows(Detail.Trace), "разработчику цифры не показываются");

        // Замок закрыли обратно — цифры обязаны уйти и из своего набора.
        Transparency.SetDeveloper(false);
        Check(!Transparency.Shows(Detail.Trace),
              "замок закрыли, а цифры остались: запирать нечем");

        // ── 3. Галочки работают поодиночке ──
        Transparency.Reset();
        Transparency.SetCustom(Detail.Moments | Detail.MomentCause);

        Check(Transparency.Shows(Detail.Moments), "слово о поступке не показывается");
        Check(Transparency.Shows(Detail.MomentCause), "причина под словом не показывается");
        Check(!Transparency.Shows(Detail.Log), "журнал показывается, хотя не отмечен");
        Check(!Transparency.Shows(Clarity.Log), "старая проверка ступени разошлась с галочками");

        Transparency.Toggle(Detail.MomentCause, false);
        Check(Transparency.Shows(Detail.Moments), "выключили причину — пропало и слово");
        Check(!Transparency.Shows(Detail.MomentCause), "причина не выключилась");

        // ── 4. Ступень снимает выбор с галочек, но не стирает их ──
        //
        // Две разные вещи, и обе нужны. Смотреть надо ступень — иначе
        // ползунок двигается, а картинка не меняется. Но сам набор
        // собирают минуту, а теряют одним щелчком по соседней строке:
        // игрок, ткнувший «Молча» посмотреть, обязан иметь дорогу назад.
        Transparency.Reset();
        Check(!Transparency.UseCustom(), "вернулись к набору, которого не собирали");

        var mine = Transparency.SetCustom(Detail.Icons | Detail.Moments);
        Check(Transparency.IsCustom, "свой набор не включился");

        Transparency.Set(Clarity.Silent);
        Check(!Transparency.IsCustom, "выбрали ступень, а смотрим всё равно набор");
        Check(Transparency.HasCustom, "выбрали ступень — и набор стёрся, возвращаться некуда");
        Check(Transparency.Shown == Detail.None, "ступень «Молча» что-то показывает");

        Check(Transparency.UseCustom(), "к собранному набору не вернуться");
        Check(Transparency.IsCustom, "вернулись, а смотрим не набор");
        Check(Transparency.Shown == mine, "набор вернулся не таким, каким его собирали");

        Transparency.Set(Clarity.Log);
        Check(Transparency.Shows(Detail.Log), "ступень с журналом журнала не показывает");

        // ── 5. Значение по умолчанию не изменилось ──
        Transparency.Reset();
        Check(Transparency.Shows(Detail.Moments) && Transparency.Shows(Detail.MomentCause),
              "по умолчанию игрок не видит ни слова о поступке, ни причины — "
              + "а это продукт демо");

        Console.WriteLine(bad == 0 ? "  Галочки: чисто." : $"  Галочки: провалов {bad}.");
        Transparency.Reset();
    }

    static void TransparencyCheck()
    {
        Console.WriteLine("\n=== ПРОЗРАЧНОСТЬ: кому что видно ===");

        int bad = 0;
        void Check(bool ok, string what)
        {
            if (!ok) { bad++; Console.WriteLine($"  ПРОВАЛ: {what}"); }
        }

        Transparency.Reset();

        // Игрок, ничего не настраивавший, получает журнал: игра, которая
        // продаёт понятный отказ, не имеет права начинаться с непонятного.
        Check(Transparency.Level == Clarity.Log, "по умолчанию — с журналом");
        Check(Transparency.Shows(Clarity.Icons), "значки видны");
        Check(Transparency.Shows(Clarity.Tooltips), "подсказки видны");
        Check(Transparency.Shows(Clarity.Log), "журнал виден");
        Check(!Transparency.Shows(Clarity.Trace), "трассировка не видна");

        // Замок: игрок не может добраться до цифр никакими настройками.
        Check(Transparency.Set(Clarity.Trace) == Clarity.Log,
            "просьба о трассировке зажата до журнала");
        Check(!Transparency.Shows(Clarity.Trace), "и после просьбы не видна");

        // Ступень ниже гасит то, что выше, и не гасит то, что ниже.
        Transparency.Set(Clarity.Icons);
        Check(Transparency.Shows(Clarity.Icons), "на первой значки видны");
        Check(!Transparency.Shows(Clarity.Tooltips), "на первой подсказок нет");
        Check(!Transparency.Shows(Clarity.Log), "на первой журнала нет");

        Transparency.Set(Clarity.Silent);
        Check(!Transparency.Shows(Clarity.Icons), "молча — значит молча");
        Check(Transparency.Set((Clarity)(-5)) == Clarity.Silent,
            "ступень ниже нуля не проваливается");

        // Разработчику открыто всё.
        Transparency.SetDeveloper(true);
        Check(Transparency.Set(Clarity.Trace) == Clarity.Trace,
            "разработчик доходит до трассировки");
        Check(Transparency.Shows(Clarity.Trace), "и видит её");

        // Заперев замок обратно, ступень обязана опуститься сама, иначе
        // замок не запирает ничего.
        Transparency.SetDeveloper(false);
        Check(Transparency.Level <= Clarity.Log, "замок опустил ступень");
        Check(!Transparency.Shows(Clarity.Trace), "и трассировки больше нет");

        // Названия ступеней — тоже текст для игрока: без цифр.
        foreach (Clarity c in Enum.GetValues(typeof(Clarity)))
        {
            string name = Transparency.Describe(c);
            Check(!string.IsNullOrEmpty(name), $"{c}: название есть");
            Check(!name.Any(char.IsDigit), $"{c}: название без цифр");
        }

        Transparency.Reset();
        Console.WriteLine(bad == 0 ? "  все проверки прошли" : $"  ПРОВАЛОВ: {bad}");
    }

    /// <summary>
    /// Имена на колышках. Пять пустых палаток — вся предыстория отряда,
    /// и держится она на том, что имена есть, различимы и не пусты.
    /// </summary>
    static void FallenCheck()
    {
        Console.WriteLine("\n=== ПАВШИЕ: имена на колышках ===");

        int bad = 0;
        void Check(bool ok, string what)
        {
            if (!ok) { bad++; Console.WriteLine($"  ПРОВАЛ: {what}"); }
        }

        const int mourning = 5;   // столько пустых палаток ставит сборщик

        Check(Fallen.Count >= mourning, "имён хватает на все пустые палатки");
        Check(Fallen.Names[0] == "Кир Бессонный", "Кир Бессонный стоит первым");

        var seen = new HashSet<string>();
        foreach (var name in Fallen.Names)
        {
            Check(!string.IsNullOrWhiteSpace(name), "имя не пустое");
            Check(!name.Any(char.IsDigit), $"«{name}» без цифр");
            Check(seen.Add(name), $"«{name}» не повторяется");
        }

        // Колышки просят имена по кругу и обязаны получить их все,
        // ни одного пустого: пустой колышек в сцене никто не заметит.
        var used = new HashSet<string>();
        for (int i = 0; i < mourning; i++)
        {
            string n = Fallen.NameFor(i);
            Check(!string.IsNullOrEmpty(n), $"колышек {i} получил имя");
            used.Add(n);
        }
        Check(used.Count == mourning, "пять колышков — пять разных имён");

        // Край: отрицательный и большой индекс не должны падать.
        Check(!string.IsNullOrEmpty(Fallen.NameFor(-1)), "отрицательный индекс даёт имя");
        Check(!string.IsNullOrEmpty(Fallen.NameFor(999)), "большой индекс даёт имя");

        Console.WriteLine($"  павших названо: {Fallen.Count}");
        Console.WriteLine(bad == 0 ? "  все проверки прошли" : $"  ПРОВАЛОВ: {bad}");
    }

    /// <summary>
    /// Распад души во времени. Вторая ставка боя помимо победы — успеть.
    ///
    /// Правила не было вовсе, и потому не работало всё остальное:
    /// множители спектров, память и перки расписаны подробно, а качество
    /// стояло на Shock до самого конца.
    /// </summary>
    static void SoulDecayCheck()
    {
        Console.WriteLine("\n=== ДУША: цена промедления ===");

        int bad = 0;
        void Check(bool ok, string what)
        {
            if (!ok) { bad++; Console.WriteLine($"  ПРОВАЛ: {what}"); }
        }

        const float fade = 60f;

        Check(SoulDecay.QualityAt(fade, fade) == SoulQuality.Shock,
            "сразу после смерти — Shock");
        Check(SoulDecay.QualityAt(fade * 0.5f, fade) == SoulQuality.Acceptance,
            "на половине — Acceptance");
        Check(SoulDecay.QualityAt(fade * 0.2f, fade) == SoulQuality.Fading,
            "к концу — Fading");
        Check(SoulDecay.QualityAt(fade * 0.05f, fade) == SoulQuality.Dissolved,
            "перед самым угасанием — Dissolved");
        Check(SoulDecay.QualityAt(0f, fade) == SoulQuality.Dissolved,
            "угасшая — Dissolved");

        // Ноль в знаменателе — событие, а не Shock: душа, которой некуда
        // угасать, не должна выглядеть свежайшей.
        Check(SoulDecay.QualityAt(10f, 0f) == SoulQuality.Dissolved,
            "нулевое время угасания не даёт свежую душу");

        // Порядок обязан быть монотонным: чем позже пришёл, тем хуже.
        var seen = new List<SoulQuality>();
        for (int i = 100; i >= 0; i -= 5)
            seen.Add(SoulDecay.QualityAt(fade * i / 100f, fade));

        for (int i = 1; i < seen.Count; i++)
            Check((int)seen[i] >= (int)seen[i - 1], "качество только падает");

        // Промедление обязано стоить: множители и память различимы.
        Check(SoulDecay.SpectrumFactor(SoulQuality.Shock)
            > SoulDecay.SpectrumFactor(SoulQuality.Dissolved),
            "распавшаяся душа тусклее свежей");
        Check(SoulDecay.KeepsMemory(SoulQuality.Shock), "свежая помнит себя");
        Check(!SoulDecay.KeepsMemory(SoulQuality.Fading), "гаснущая уже не помнит");
        Check(!SoulDecay.KeepsPerks(SoulQuality.Dissolved), "распавшаяся без перков");

        // Слова для игрока: без цифр.
        foreach (SoulQuality q in Enum.GetValues(typeof(SoulQuality)))
        {
            string d = SoulDecay.Describe(q);
            Check(!string.IsNullOrEmpty(d), $"{q}: описание есть");
            Check(!d.Any(char.IsDigit), $"{q}: описание без цифр");
        }

        Console.WriteLine("  из шестидесяти секунд: свежая до 24-й, "
                        + "помнит себя до 42-й, гаснет до 54-й, дальше шелуха");
        Console.WriteLine(bad == 0 ? "  все проверки прошли" : $"  ПРОВАЛОВ: {bad}");
    }

    /// <summary>
    /// Вылазка, которой игрок не видит: тот самый отряд, что уходит
    /// на сцене 2 и возвращается на сцене 8.
    ///
    /// Вопрос ровно один и он про правило пролога (§2): «ни одна
    /// постановочная сцена не имеет права показать воина, делающего то,
    /// чего движок AOS не мог бы решить сам». Исход вылазки сейчас берут
    /// из таблицы Homecoming — то есть из руки сценариста. Здесь мы
    /// спрашиваем движок: даёт ли он сам по себе разные исходы для разных
    /// грехов командира?
    ///
    /// Если даёт — таблицу надо выбрасывать, и эпилог считать боем.
    /// Если не даёт — таблица остаётся, но тогда это осознанное
    /// исключение из правила, а не недосмотр.
    /// </summary>
    static void ExpeditionCheck(AOSConfig cfg)
    {
        Console.WriteLine("\n=== ВЫЛАЗКА: решает ли исход грех командира ===");

        var modules = Modules();
        const int sent = 5;
        const int runs = 400;

        // Три расклада, а не один. Почти нулевая разница на лёгком враге
        // ничего не доказывает: если выживают все, различать нечего,
        // и мы измерили бы не движок, а лёгкость боя.
        foreach (var (foeCount, foeAttack, label) in new[]
                 {
                     (3, 4f, "враг слабее"),
                     (5, 6f, "вровень"),
                     (7, 7f, "враг сильнее"),
                 })
            Expedition(cfg, modules, sent, runs, foeCount, foeAttack, label);
    }

    static Dictionary<SinType, double> Expedition(AOSConfig cfg,
        List<IPersonalityModule> modules,
        int sent, int runs, int foeCount, float foeAttack, string label)
    {
        Console.WriteLine($"\n  --- {label}: {sent} против {foeCount} ---");
        Console.WriteLine($"  {"грех",-10} {"стратегия",-16} {"вернулось",10} {"разброс",9}");

        var table = new Dictionary<SinType, double>();

        foreach (SinType sin in new[] { SinType.Sloth, SinType.Wrath, SinType.Greed,
                                        SinType.Pride, SinType.Envy })
        {
            var strategy = SquadOrders.FromSin(sin);
            var counts = new List<int>();

            for (int b = 0; b < runs; b++)
            {
                // Зерно от номера прогона, а не от часов: одинаковый вход
                // обязан давать одинаковый выход.
                var r = new Random(1000 + b);

                var squad = new List<Warrior>();
                var foes = new List<Warrior>();

                for (int i = 0; i < sent; i++)
                {
                    var soul = i == 0
                        ? new SoulData("Старший", sin, MoralType.Neutral, 1, 70f)
                        : MakeSoul(r, "Рядовой" + i);

                    squad.Add(new Warrior
                    {
                        Soul = soul,
                        Attack = 5f + (float)r.NextDouble() * 3f,
                        Loyalty = 50f + (float)r.NextDouble() * 40f,
                        Team = Team.Player,
                        IsCommander = i == 0,
                        Relationships = new RelationshipSystem(),
                    });
                }

                for (int i = 0; i < foeCount; i++)
                    foes.Add(new Warrior
                    {
                        Soul = MakeSoul(r, "Чужой" + i),
                        Attack = foeAttack + (float)r.NextDouble() * 3f,
                        Loyalty = 50f,
                        Team = Team.Enemy,
                        Relationships = new RelationshipSystem(),
                    });

                int turns = 0;
                while (turns < 20 && squad.Exists(w => !w.IsDead)
                                  && foes.Exists(e => !e.IsDead))
                {
                    Fight(modules, squad, foes, cfg, strategy);
                    Fight(modules, foes, squad, cfg, SquadStrategy.Balanced);
                    turns++;
                }

                counts.Add(squad.Count(w => !w.IsDead));
            }

            double avg = counts.Average();
            double spread = Math.Sqrt(counts.Average(c => (c - avg) * (c - avg)));
            table[sin] = avg;

            Console.WriteLine($"  {sin,-10} {SquadOrders.Name(strategy),-16} "
                            + $"{avg,10:F2} {spread,9:F2}");
        }

        double lo = table.Values.Min(), hi = table.Values.Max();
        Console.WriteLine($"  разница между лучшим и худшим грехом: {hi - lo:F2} из {sent}"
                        + (hi - lo >= 1.0 ? "  ← различает" : "  ← почти не различает"));

        return table;
    }

    /// <summary>Один ход одной стороны.</summary>
    static void Fight(List<IPersonalityModule> modules, List<Warrior> side,
        List<Warrior> other, AOSConfig cfg, SquadStrategy strategy)
    {
        foreach (var w in side.Where(x => !x.IsDead).ToList())
        {
            var ctx = AutoBattleContext.Create(w, side, other);
            var o = Vote(modules, w, ctx, cfg, strategy);

            if (o.Action == ActionType.Attack)
            {
                var t = other.Where(x => !x.IsDead).OrderBy(x => x.HP).FirstOrDefault();
                t?.TakeDamage(w.Attack);
            }
            else if (o.Action == ActionType.SaveAlly)
            {
                var a = side.Where(x => !x.IsDead && x != w && x.HP < x.MaxHP * 0.5f)
                            .OrderBy(x => x.HP).FirstOrDefault();
                a?.Heal(5f);
            }
        }
    }

    /// <summary>
    /// Наказание Жадности (docs/48-PUNISHMENT.md): ночь за ночью без платы.
    ///
    /// Три вопроса. Слышно ли исправление — меняет ли оно отказ, когда
    /// долг отдан (наказание снято)? Не съедает ли обида исправление —
    /// не хуже ли наказанный, чем не наказанный вовсе? И разные ли
    /// души переносят одно наказание по-разному — иначе мораль здесь
    /// для красоты.
    ///
    /// Отказ — в голом поле, приказ отходить (как «Долг Марги»): там,
    /// где без долга он послушался бы, — иначе рычаг не виден.
    /// </summary>
    static void PunishmentCheck(AOSConfig cfg)
    {
        Console.WriteLine("\n=== НАКАЗАНИЕ: ПЛАТА УДЕРЖАНА ===");

        var modules = Modules();
        const int runs = 600;

        foreach (var (moral, label) in new[]
                 {
                     (MoralType.Vicious, "порочный — Марга"),
                     (MoralType.Neutral, "нейтральный"),
                     (MoralType.Pious,   "праведный"),
                 })
        {
            Console.WriteLine($"\n  --- {label}: Жадность 65, верность 70, деяние «мост» ---");
            Console.WriteLine($"  {"ночь",-5} {"жадн.",6} {"верн.",6} {"в долгу",8} {"снято",8}");

            var soul = new SoulData("Марга", SinType.Greed, moral, 1, 65f,
                new MemorySeed { Object = Punishment.BridgeDeed, Story = "мост" });
            float loyalty = 70f;

            double before = OrderRun(modules, cfg, SinType.Greed, moral, 65f, 75f, 0, runs,
                loot: 0, allyInDanger: false).Rate;

            for (int night = 0; night <= 4; night++)
            {
                if (night > 0)
                    loyalty = Math.Max(0f, loyalty - Punishment.Night(soul, SinType.Greed, out _));

                float greed = soul.Get(SinType.Greed);
                double owed = OrderRun(modules, cfg, SinType.Greed, moral, greed, loyalty, night, runs,
                    loot: 0, allyInDanger: false).Rate;
                // Снять наказание — заплатить: долг ноль, верность +5 (Warrior.PaySalary).
                double lifted = OrderRun(modules, cfg, SinType.Greed, moral, greed,
                    Math.Min(100f, loyalty + 5f), 0, runs, loot: 0, allyInDanger: false).Rate;

                Console.WriteLine($"  {night,-5} {greed,6:F0} {loyalty,6:F0} {owed * 100,7:F1}% {lifted * 100,7:F1}%");
            }

            Console.WriteLine($"  до моста, без долга и обиды (верность 75): {before * 100:F1}%");
        }

        // Насколько надо сдвинуть Жадность, чтобы отказ сдвинулся на слух.
        Console.WriteLine("\n  --- Жадность против отказа: верность 75, долга нет ---");
        Console.WriteLine($"  {"жадн.",6} {"порочн. поле",13} {"порочн. добыча",15} {"нейтр. добыча",14} {"праведн. добыча",16}");
        foreach (float g in new[] { 65f, 55f, 45f, 35f, 25f, 15f })
        {
            double vb = OrderRun(modules, cfg, SinType.Greed, MoralType.Vicious, g, 75f, 0, runs, loot: 0, allyInDanger: false).Rate;
            double vl = OrderRun(modules, cfg, SinType.Greed, MoralType.Vicious, g, 75f, 0, runs, loot: 2, allyInDanger: false).Rate;
            double nl = OrderRun(modules, cfg, SinType.Greed, MoralType.Neutral, g, 75f, 0, runs, loot: 2, allyInDanger: false).Rate;
            double pl = OrderRun(modules, cfg, SinType.Greed, MoralType.Pious, g, 75f, 0, runs, loot: 2, allyInDanger: false).Rate;
            Console.WriteLine($"  {g,6:F0} {vb * 100,12:F1}% {vl * 100,14:F1}% {nl * 100,13:F1}% {pl * 100,15:F1}%");
        }

        // С добычей рядом — там, где Жадность и правда тянет прочь от приказа.
        Console.WriteLine("\n  --- рядом добыча: снято после двух ночей против «до моста» ---");
        foreach (var moral in new[] { MoralType.Vicious, MoralType.Neutral, MoralType.Pious })
        {
            var soul = new SoulData("Марга", SinType.Greed, moral, 1, 65f,
                new MemorySeed { Object = Punishment.BridgeDeed, Story = "мост" });
            float loyalty = 70f;
            for (int night = 1; night <= Punishment.Limit; night++)
                loyalty = Math.Max(0f, loyalty - Punishment.Night(soul, SinType.Greed, out _));

            double was = OrderRun(modules, cfg, SinType.Greed, moral, 65f, 75f, 0, runs, loot: 2, allyInDanger: false).Rate;
            // Цена — пока наказание идёт: вторая ночь, долг висит.
            double during = OrderRun(modules, cfg, SinType.Greed, moral, soul.Get(SinType.Greed),
                loyalty, Punishment.Limit, runs, loot: 2, allyInDanger: false).Rate;
            double now = OrderRun(modules, cfg, SinType.Greed, moral, soul.Get(SinType.Greed),
                Math.Min(100f, loyalty + 5f), 0, runs, loot: 2, allyInDanger: false).Rate;
            Console.WriteLine($"  {moral,-8} жадность {soul.Get(SinType.Greed),3:F0}, верность {loyalty + 5f,3:F0}: "
                + $"отказов {was * 100,5:F1}% → в наказании {during * 100,5:F1}% → снято {now * 100,5:F1}%");
        }
    }

    /// <summary>
    /// Лагерь под приказом отходить: кто послушается и почему.
    ///
    /// Проверяются две вещи, которые не проверялись никогда.
    ///
    /// <b>Первая — третье требование к демо</b> (00-GDD.md §8): «отказ
    /// можно было предотвратить, и игрок это видит». Рычаг заявлен как
    /// важнейший, а работает ли он — не измерялось ни разу. Если уплата
    /// долга почти не меняет вероятность отказа, то рычаг декоративный,
    /// и демо обещает игроку власть, которой у него нет.
    ///
    /// <b>Вторая — существует ли главный скриншот</b>: один приказ,
    /// несколько душ, у каждой свой поступок и своя причина. Если
    /// объяснения у всех сойдутся в одно, показывать нечего.
    ///
    /// Души взяты настоящие, из PrologueCampSpawner.
    /// </summary>
    static void CampUnderOrderCheck(AOSConfig cfg)
    {
        Console.WriteLine("\n=== ЛАГЕРЬ ПОД ПРИКАЗОМ «ОТХОДИТЬ» ===");

        var modules = Modules();
        const int runs = 600;

        // Состав как в PrologueCampSpawner: имя, грех, мораль,
        // интенсивность, верность, долг.
        var camp = new (string Name, SinType Sin, MoralType Moral,
                        float Intensity, float Loyalty, int Unpaid)[]
        {
            ("Карган",  SinType.Pride,    MoralType.Neutral, 90f, 75f, 0),
            ("Вейн",    SinType.Sloth,    MoralType.Pious,   40f, 90f, 0),
            ("Марга",   SinType.Greed,    MoralType.Vicious, 65f, 70f, 3),
            ("Хальд",   SinType.Pride,    MoralType.Pious,   35f, 95f, 0),
            ("Хорь",    SinType.Greed,    MoralType.Vicious, 45f, 65f, 0),
            ("Ю",       SinType.Sloth,    MoralType.Neutral, 25f, 80f, 0),
            ("Лиска",   SinType.Greed,    MoralType.Neutral, 30f, 85f, 0),
            ("Гурт",    SinType.Sloth,    MoralType.Vicious, 20f, 85f, 0),
            ("Ждан",    SinType.Pride,    MoralType.Neutral, 30f, 80f, 0),
        };

        // Три положения. Одно ничего не доказало бы: в голом поле
        // грехам не за что зацепиться, и разница могла бы отсутствовать
        // не потому, что её нет, а потому, что не за что хотеть.
        foreach (var (loot, ally, label) in new[]
                 {
                     (0, false, "голое поле: ни добычи, ни раненых"),
                     (2, false, "рядом добыча"),
                     (2, true,  "добыча и раненый свой"),
                 })
        {
            Console.WriteLine($"\n  --- {label} ---");
            Console.WriteLine($"  {"кто",-8} {"грех",-9} {"отказов",8}  причина отказа");

            var reasons = new HashSet<string>();

            foreach (var m in camp)
            {
                var (rate, reason) = OrderRun(modules, cfg, m.Sin, m.Moral,
                    m.Intensity, m.Loyalty, m.Unpaid, runs, loot, ally);

                if (rate > 0.01) reasons.Add(reason);
                Console.WriteLine($"  {m.Name,-8} {m.Sin,-9} {rate * 100,7:F1}%  {reason}");
            }

            Console.WriteLine($"  разных причин: {reasons.Count}"
                + (reasons.Count >= 4 ? "  ← хватает на скриншот" : "  ← сливаются"));
        }

        ObedienceOrPanic(modules, cfg);

        // --- работает ли рычаг ---
        Console.WriteLine("\n  --- Предотвратим ли отказ? Долг Марги ---");
        Console.WriteLine($"  {"долг",-6} {"отказов",8}  причина");

        // В голом поле: там, где без долга он послушался бы. В богатом
        // положении он отказывается и так, и рычага не видно — не потому,
        // что его нет, а потому, что отказ уже насыщен.
        double paid = 0, owed = 0, previous = 0;
        int stepsHeard = 0;
        for (int unpaid = 0; unpaid <= 5; unpaid++)
        {
            var (rate, reason) = OrderRun(modules, cfg, SinType.Greed,
                MoralType.Vicious, 65f, 70f, unpaid, runs, loot: 0, allyInDanger: false);

            if (unpaid == 0) paid = rate;
            if (unpaid == 3) owed = rate;

            // Ступень «слышна», если одна невыплата двигает исход хотя бы
            // на три положения из ста. Ради этого замер и переделан:
            // прежде спрашивали только про края и не видели выключателя.
            string step = "—";
            if (unpaid > 0)
            {
                double d = rate - previous;
                if (Math.Abs(d) >= 0.03) stepsHeard++;
                step = $"{d * 100,+6:F1}";
            }
            previous = rate;

            Console.WriteLine($"  {unpaid,-6} {rate * 100,7:F1}% {step,8}  {reason}");
        }

        double lever = owed - paid;
        Console.WriteLine($"\n  уплата долга меняет отказ на {lever * 100:F1} процентных пункта");
        Console.WriteLine($"  слышных ступеней: {stepsHeard} из 5");
        Console.WriteLine(lever >= 0.15
            ? "  ВЫВОД: рычаг настоящий — заплатив, игрок правда меняет исход."
            : "  ВЫВОД: рычаг слаб. Демо обещает власть, которой у игрока нет.");
        Console.WriteLine(stepsHeard >= 3
            ? "  ВЫВОД: долг — шкала. Частичная уплата тоже что-то значит."
            : "  ВЫВОД: долг — выключатель. Игрок не увидит, что задолжал, "
            + "пока не станет поздно.");

        // --- один и тот же долг двум разным душам ---
        Console.WriteLine("\n  --- Долг в три вылазки: кто как считает ---");
        Console.WriteLine($"  {"жадность",-10} {"отказов",8}  причина");

        foreach (float greed in new[] { -80f, -40f, 0f, 40f, 80f })
        {
            var (rate, reason) = OrderRun(modules, cfg, SinType.Greed,
                MoralType.Vicious, greed, 70f, 3, runs, loot: 0, allyInDanger: false);
            Console.WriteLine($"  {greed,-10:F0} {rate * 100,7:F1}%  {reason}");
        }

        Console.WriteLine("  Долг был единственным рычагом игрока, который действовал");
        Console.WriteLine("  на всех одинаково. Если строки совпали — он всё ещё такой.");
    }

    /// <summary>
    /// Чем на самом деле кончается приказ отходить: какое действие
    /// выбрано и какой модуль его протолкнул.
    ///
    /// Нужно, чтобы отличить подчинение от совпадения. Приказ «отходить»
    /// исполняется действием Flee — тем же, которое выбирает Страх,
    /// когда ему просто страшно. Значит по одному «послушался» нельзя
    /// сказать, послушался он или сбежал.
    /// </summary>
    static void ObedienceOrPanic(List<IPersonalityModule> modules, AOSConfig cfg)
    {
        Console.WriteLine("\n  --- подчинение или совпадение? ---");
        Console.WriteLine($"  {"кто",-8} {"грех",-9} {"действие",-12} {"громче всех",-10} доля");

        var camp = new (string Name, SinType Sin, MoralType Moral, float I, float L, int U)[]
        {
            ("Карган", SinType.Pride,    MoralType.Neutral, 90f, 75f, 0),
            ("Вейн",   SinType.Sloth,    MoralType.Pious,   40f, 90f, 0),
            ("Марга",  SinType.Greed,    MoralType.Vicious, 65f, 70f, 3),
            ("Хальд",  SinType.Pride,    MoralType.Pious,   35f, 95f, 0),
            ("Хорь",   SinType.Greed,    MoralType.Vicious, 45f, 65f, 0),
        };

        foreach (var m in camp)
        {
            var actions = new Dictionary<ActionType, int>();
            var mods = new Dictionary<string, int>();

            for (int i = 0; i < 600; i++)
            {
                var r = new Random(7000 + i);
                var w = new Warrior
                {
                    Soul = new SoulData("Воин", m.Sin, m.Moral, 1, m.I),
                    Attack = 5f, Loyalty = m.L, Team = Team.Player,
                    Relationships = new RelationshipSystem(),
                };
                var ctx = new DecisionContext
                {
                    CurrentHP = 12f + (float)r.NextDouble() * 10f,
                    MaxHP = 30f,
                    NearbyEnemies = 1 + r.Next(3),
                    NearbyLoot = 0,
                    Fatigue = (float)r.NextDouble() * 0.6f,
                    UnpaidMissions = m.U,
                    RelationshipWithCommander = m.L,
                    HasCommand = true,
                    CommandType = "FallBack",
                    CommandIsFallBack = true,
                };

                var d = Vote(modules, w, ctx, cfg, SquadStrategy.Balanced);
                actions[d.Action] = actions.TryGetValue(d.Action, out var a) ? a + 1 : 1;
                string mod = string.IsNullOrEmpty(d.Module) ? "—" : d.Module;
                mods[mod] = mods.TryGetValue(mod, out var c) ? c + 1 : 1;
            }

            var topAction = ActionType.Idle; int ba = 0;
            foreach (var kv in actions) if (kv.Value > ba) { ba = kv.Value; topAction = kv.Key; }

            var topMod = "—"; int bm = 0;
            foreach (var kv in mods) if (kv.Value > bm) { bm = kv.Value; topMod = kv.Key; }

            Console.WriteLine($"  {m.Name,-8} {m.Sin,-9} {topAction,-12} {topMod,-10} "
                            + $"{ba * 100.0 / 600,5:F1}%");
        }

        // Кто и насколько громко голосует за само подчинение.
        Console.WriteLine("\n  --- голоса ЗА и ПРОТИВ подчинения ---");
        Console.WriteLine($"  {"грех",-10} {"верность",9} {"голос Loyalty",14} "
                        + $"{"против него",12}  перевесит?");

        foreach (SinType sin in new[] { SinType.Pride, SinType.Wrath, SinType.Sloth,
                                        SinType.Greed, SinType.Envy, SinType.Lust })
        foreach (float loyalty in new[] { 30f, 65f, 95f })
        {
            var w = new Warrior
            {
                Soul = new SoulData("Воин", sin, MoralType.Neutral, 1, 80f),
                Attack = 5f, Loyalty = loyalty, Team = Team.Player,
                Relationships = new RelationshipSystem(),
            };
            var ctx = new DecisionContext
            {
                CurrentHP = 20f, MaxHP = 30f, NearbyEnemies = 2, NearbyLoot = 0,
                UnpaidMissions = 0, RelationshipWithCommander = loyalty,
                HasCommand = true, CommandType = "FallBack", CommandIsFallBack = true,
            };

            float pro = 0f, con = 0f;
            foreach (var mod in modules)
            {
                float v = mod.Evaluate(Soul.FromWarrior(w), ctx, ActionType.ObeyCommand);
                v = Math.Clamp(v, -cfg.MaxVoice, cfg.MaxVoice);
                if (v > 0) pro += v; else con += v;
            }

            if (loyalty == 65f)
                Console.WriteLine($"  {sin,-10} {loyalty,9:F0} {pro,14:F1} {con,12:F1}"
                                + $"  {(pro + con > 0 ? "подчинится" : "откажется")}");
        }

        LoyaltySweep(modules, cfg);
    }

    /// <summary>
    /// Что будет, если голос за подчинение перестанет упираться в потолок.
    ///
    /// Множитель 2.5 при потолке 80 означает, что верность выше 32 не значит
    /// ничего: и преданный, и почти чужой звучат одинаково громко. Мерим,
    /// с какого множителя верность снова начинает быть шкалой, а грех —
    /// иметь шанс.
    /// </summary>
    static void LoyaltySweep(List<IPersonalityModule> modules, AOSConfig cfg)
    {
        Console.WriteLine("\n  --- цена приказа: сцеплен ли воин ближним боем ---");
        Console.WriteLine($"  {"положение",-22} {"голос за",9} {"против",9}  итог");

        foreach (var (engaged, label) in new[]
                 {
                     (false, "свободен"),
                     (true,  "сцеплен, приказ уводит"),
                 })
        {
            var w = new Warrior
            {
                Soul = new SoulData("Воин", SinType.Wrath, MoralType.Neutral, 1, 80f),
                Attack = 5f, Loyalty = 65f, Team = Team.Player,
                Relationships = new RelationshipSystem(),
            };
            var ctx = new DecisionContext
            {
                CurrentHP = 20f, MaxHP = 30f, NearbyEnemies = 2,
                RelationshipWithCommander = 65f,
                HasCommand = true, CommandType = "FallBack", CommandIsFallBack = true,
                IsEngaged = engaged, CommandLeavesFight = engaged,
            };

            float pro = 0f, con = 0f;
            foreach (var mod in modules)
            {
                float v = mod.Evaluate(Soul.FromWarrior(w), ctx, ActionType.ObeyCommand);
                v = Math.Clamp(v, -cfg.MaxVoice, cfg.MaxVoice);
                if (v > 0) pro += v; else con += v;
            }

            Console.WriteLine($"  {label,-22} {pro,9:F1} {con,9:F1}  {pro + con,6:F1}");
        }

        Console.WriteLine("\n  --- если опустить множитель верности (воин сцеплен) ---");
        Console.WriteLine($"  {"множ.",6} {"верн.30",9} {"верн.65",9} {"верн.95",9}"
                        + $" {"разброс",9}  отказов всего");

        float saved = cfg.LoyaltyObeySinMultiplier;

        foreach (float mult in new[] { 2.5f, 1.6f, 1.0f, 0.8f, 0.6f })
        {
            cfg.LoyaltyObeySinMultiplier = mult;

            var rates = new List<double>();
            double all = 0;

            foreach (float loyalty in new[] { 30f, 65f, 95f })
            {
                int refused = 0;
                const int runs = 600;

                for (int i = 0; i < runs; i++)
                {
                    var r = new Random(7000 + i);
                    var sin = (SinType)(i % 7);

                    var w = new Warrior
                    {
                        Soul = new SoulData("Воин", sin, MoralType.Neutral, 1,
                                            50f + (float)r.NextDouble() * 45f),
                        Attack = 5f, Loyalty = loyalty, Team = Team.Player,
                        Relationships = new RelationshipSystem(),
                    };
                    var ctx = new DecisionContext
                    {
                        CurrentHP = 12f + (float)r.NextDouble() * 14f,
                        MaxHP = 30f,
                        NearbyEnemies = 1 + r.Next(3),
                        NearbyLoot = r.Next(2),
                        Fatigue = (float)r.NextDouble() * 0.6f,
                        RelationshipWithCommander = loyalty,
                        AllyInDanger = r.Next(3) == 0,
                        HasCommand = true,
                        CommandType = "FallBack",
                        CommandIsFallBack = true,

                        // Приказ отходить имеет цену только для того, кто
                        // уже сцеплен: уйти — значит подставить спину.
                        // Без этого мерилась бы обстановка, в которой
                        // приказ бесплатен, а таких в сцене 5 не бывает.
                        IsEngaged = true,
                        CommandLeavesFight = true,
                    };

                    var d = Vote(modules, w, ctx, cfg, SquadStrategy.Balanced);
                    if (!ctx.SatisfiedBy(d.Action) && !d.Hesitated) refused++;
                }

                double rate = refused / (double)runs;
                rates.Add(rate);
                all += rate;
            }

            double spread = rates.Max() - rates.Min();
            Console.WriteLine($"  {mult,6:F1} {rates[0] * 100,8:F1}% {rates[1] * 100,8:F1}%"
                            + $" {rates[2] * 100,8:F1}% {spread * 100,8:F1}п.п."
                            + $"  {all / 3 * 100,6:F1}%");
        }

        cfg.LoyaltyObeySinMultiplier = saved;

        Console.WriteLine("\n  Разброс — это и есть «верность что-то значит».");
        Console.WriteLine("  При 2.5 он нулевой: преданный и чужой ведут себя одинаково.");

        // Немонотонность: откуда. Один грех, мелкий шаг по верности.
        Console.WriteLine("\n  --- откуда немонотонность: Гнев, шаг по верности ---");
        Console.WriteLine($"  {"верн.",6} {"голос за",9} {"против",8} {"итог",7} "
                        + $"{"отказов",8}  громче всех");

        foreach (float loyalty in new[] { 20f, 30f, 40f, 50f, 65f, 80f, 95f })
        {
            var w = new Warrior
            {
                Soul = new SoulData("Воин", SinType.Wrath, MoralType.Neutral, 1, 70f),
                Attack = 5f, Loyalty = loyalty, Team = Team.Player,
                Relationships = new RelationshipSystem(),
            };
            var probe = new DecisionContext
            {
                CurrentHP = 20f, MaxHP = 30f, NearbyEnemies = 2,
                RelationshipWithCommander = loyalty,
                HasCommand = true, CommandType = "FallBack", CommandIsFallBack = true,
                IsEngaged = true, CommandLeavesFight = true,
            };

            float pro = 0f, con = 0f;
            foreach (var mod in modules)
            {
                float v = mod.Evaluate(Soul.FromWarrior(w), probe, ActionType.ObeyCommand);
                v = Math.Clamp(v, -cfg.MaxVoice, cfg.MaxVoice);
                if (v > 0) pro += v; else con += v;
            }

            int refused = 0;
            var mods = new Dictionary<string, int>();

            for (int i = 0; i < 400; i++)
            {
                var r = new Random(7000 + i);
                var ctx = new DecisionContext
                {
                    CurrentHP = 12f + (float)r.NextDouble() * 14f,
                    MaxHP = 30f,
                    NearbyEnemies = 1 + r.Next(3),
                    NearbyLoot = r.Next(2),
                    Fatigue = (float)r.NextDouble() * 0.6f,
                    RelationshipWithCommander = loyalty,
                    AllyInDanger = r.Next(3) == 0,
                    HasCommand = true, CommandType = "FallBack", CommandIsFallBack = true,
                    IsEngaged = true, CommandLeavesFight = true,
                };
                var d = Vote(modules, w, ctx, cfg, SquadStrategy.Balanced);
                if (!ctx.SatisfiedBy(d.Action) && !d.Hesitated) refused++;

                string mm = string.IsNullOrEmpty(d.Module) ? "—" : d.Module;
                mods[mm] = mods.TryGetValue(mm, out var c) ? c + 1 : 1;
            }

            var top = "—"; int bm = 0;
            foreach (var kv in mods) if (kv.Value > bm) { bm = kv.Value; top = kv.Key; }

            Console.WriteLine($"  {loyalty,6:F0} {pro,9:F1} {con,8:F1} {pro + con,7:F1} "
                            + $"{refused * 100.0 / 400,7:F1}%  {top}");
        }
    }

    /// <summary>
    /// Голос Греховода (docs/31-VOICE.md): меняет ли расстояние решения —
    /// и по-разному ли у разных душ. Если на всём диапазоне громкость
    /// не сдвигает ни одного решения, механики нет, и узнать это надо
    /// здесь, а не на показе.
    /// </summary>
    static void VoiceCheck(AOSConfig cfg)
    {
        Console.WriteLine("\n=== ГОЛОС ГРЕХОВОДА: ОТКАЗЫ ПО ГРОМКОСТИ ===");

        var modules = Modules();
        const int runs = 400;
        float[] volumes = { 1f, 0.7f, 0.35f };

        var squad = new (string Name, SinType Sin, MoralType Moral, float Intensity, float Loyalty)[]
        {
            ("Карган", SinType.Pride,    MoralType.Neutral, 90f, 75f),
            ("Вейн",   SinType.Sloth,    MoralType.Pious,   40f, 90f),
            ("Марга",  SinType.Greed,    MoralType.Vicious, 65f, 70f),
            ("Хальд",  SinType.Pride,    MoralType.Pious,   35f, 95f),
            ("Хорь",   SinType.Greed,    MoralType.Vicious, 45f, 65f),
            ("Ю",      SinType.Sloth,    MoralType.Neutral, 25f, 80f),
            ("Лиска",  SinType.Greed,    MoralType.Neutral, 30f, 85f),
            ("Гурт",   SinType.Sloth,    MoralType.Vicious, 20f, 85f),
            ("Ждан",   SinType.Pride,    MoralType.Neutral, 30f, 80f),
            ("Чужак",  SinType.Pride,    MoralType.Vicious, 70f, 30f),
        };

        double widest = 0;

        foreach (var (battle, label) in new[] { (false, "лагерь, приказ «иди»"),
                                                (true,  "бой, приказ «отходи»") })
        {
            Console.WriteLine($"\n  --- {label} ---");
            Console.WriteLine($"  {"кто",-7} {"грех",-9} {"рядом",7} {"издали",7} {"край",7}"
                            + $" {"сдвиг",7}  причина на краю");

            foreach (var m in squad)
            {
                var rates = new double[volumes.Length];
                string reason = "—";

                for (int v = 0; v < volumes.Length; v++)
                {
                    var (rate, why) = OrderRun(modules, cfg, m.Sin, m.Moral, m.Intensity,
                        m.Loyalty, 0, runs, loot: 0, allyInDanger: battle,
                        volume: volumes[v], battle: battle);
                    rates[v] = rate;
                    if (v == volumes.Length - 1) reason = why;
                }

                double shift = rates[volumes.Length - 1] - rates[0];
                widest = Math.Max(widest, shift);

                Console.WriteLine($"  {m.Name,-7} {m.Sin,-9} {rates[0] * 100,6:F1}% {rates[1] * 100,6:F1}%"
                                + $" {rates[2] * 100,6:F1}% {shift * 100,+6:F1}  {reason}");
            }
        }

        Console.WriteLine(widest >= 0.05
            ? "\n  ВЫВОД: расстояние меняет решения — голос есть."
            : "\n  ВЫВОД: расстояние решений не меняет. Механики нет, есть числа.");
    }

    /// <summary>
    /// Приказы шага второго (docs/33-COMMANDS.md): патруль против «иди»
    /// в лагере, атака с ходу против «отходи» в бою. Патруль обязан быть
    /// скучнее унылым; атаку с ходу нарушают бегущие, а не бьющие.
    /// </summary>
    static void CommandsCheck(AOSConfig cfg)
    {
        Console.WriteLine("\n=== ПРИКАЗЫ ШАГА ВТОРОГО: ПАТРУЛЬ И АТАКА С ХОДУ ===");

        var modules = Modules();
        const int runs = 400;

        var squad = new (string Name, SinType Sin, MoralType Moral, float Intensity, float Loyalty)[]
        {
            ("Карган", SinType.Pride,    MoralType.Neutral, 90f, 75f),
            ("Вейн",   SinType.Sloth,    MoralType.Pious,   40f, 90f),
            ("Марга",  SinType.Greed,    MoralType.Vicious, 65f, 70f),
            ("Хальд",  SinType.Pride,    MoralType.Pious,   35f, 95f),
            ("Хорь",   SinType.Greed,    MoralType.Vicious, 45f, 65f),
            ("Ю",      SinType.Sloth,    MoralType.Neutral, 25f, 80f),
            ("Лиска",  SinType.Greed,    MoralType.Neutral, 30f, 85f),
            ("Гурт",   SinType.Sloth,    MoralType.Vicious, 20f, 85f),
            ("Ждан",   SinType.Pride,    MoralType.Neutral, 30f, 80f),
        };

        Console.WriteLine($"  {"кто",-7} {"грех",-9} {"иди",7} {"патруль",8} {"отходи",8} {"с ходу",8}");
        double moveAll = 0, patrolAll = 0, fallAll = 0, rushAll = 0;

        foreach (var m in squad)
        {
            double Rate(bool battle, string order) => OrderRun(modules, cfg, m.Sin, m.Moral, m.Intensity,
                m.Loyalty, 0, runs, loot: 0, allyInDanger: battle, battle: battle, order: order).Rate;

            double move = Rate(false, null), patrol = Rate(false, "Patrol");
            double fall = Rate(true, null), rush = Rate(true, "AttackMove");
            moveAll += move; patrolAll += patrol; fallAll += fall; rushAll += rush;

            Console.WriteLine($"  {m.Name,-7} {m.Sin,-9} {move * 100,6:F1}% {patrol * 100,7:F1}%"
                            + $" {fall * 100,7:F1}% {rush * 100,7:F1}%");
        }

        int n = squad.Length;
        Console.WriteLine($"  среднее: иди {moveAll / n * 100:F1}%, патруль {patrolAll / n * 100:F1}%, "
                        + $"отходи {fallAll / n * 100:F1}%, с ходу {rushAll / n * 100:F1}%");
        Console.WriteLine(patrolAll > moveAll
            ? "  ВЫВОД: патруль скучнее простого «иди» — унылые его чувствуют."
            : "  ВЫВОД: патруль не отличим от «иди» — голос уныния молчит.");

        // Не вывод, а напоминание, как читать правую пару. В бою с ранеными
        // атаку с ходу нарушают те, кто бежит, — а отход тем же бегством
        // исполняют; поэтому «с ходу» тут выше «отходи», и это верно
        // («трус и раненый — нет»). Бьющий по дороге приказ не нарушает:
        // у гневных и гордых доли равны.
        Console.WriteLine("  (в бою: «с ходу» нарушают бегущие и спасающие своих, а не бьющие)");
    }

    /// <summary>Исполнил бы воин приказ в таком положении — зеркало BehaviourResolver.WouldObey.</summary>
    static bool Obeys(List<IPersonalityModule> modules, Warrior w, DecisionContext c, AOSConfig cfg)
    {
        var o = Vote(modules, w, c, cfg, SquadStrategy.Balanced);
        return !o.Hesitated && c.SatisfiedBy(o.Action);
    }

    /// <summary>
    /// Объяснение «от противного» (docs/35-CRITIQUE.md §3): прежнее
    /// объяснение называет самый громкий голос за победителя; новое —
    /// причину, без которой приказ был бы исполнен. Меряем, как часто
    /// прежнее <b>называло не решившее</b> (игрок чинит не то) и как часто
    /// <b>молчало о решившем</b> (игрок не знает, что чинить).
    /// </summary>
    static void ReasonCheck(AOSConfig cfg)
    {
        Console.WriteLine("\n=== ОБЪЯСНЕНИЕ ОТ ПРОТИВНОГО ===");
        Console.WriteLine("  прежнее: громкий голос за победителя; новое: без чего приказ был бы исполнен\n");

        var modules = Modules();
        const int runs = 300;

        var squad = new (string Name, SinType Sin, MoralType Moral, float Intensity, float Loyalty)[]
        {
            ("Карган", SinType.Pride,    MoralType.Neutral, 90f, 75f),
            ("Вейн",   SinType.Sloth,    MoralType.Pious,   40f, 90f),
            ("Марга",  SinType.Greed,    MoralType.Vicious, 65f, 70f),
            ("Хальд",  SinType.Pride,    MoralType.Pious,   35f, 95f),
            ("Хорь",   SinType.Greed,    MoralType.Vicious, 45f, 65f),
            ("Ю",      SinType.Sloth,    MoralType.Neutral, 25f, 80f),
            ("Лиска",  SinType.Greed,    MoralType.Neutral, 30f, 85f),
            ("Гурт",   SinType.Sloth,    MoralType.Vicious, 20f, 85f),
            ("Ждан",   SinType.Pride,    MoralType.Neutral, 30f, 80f),
        };

        // Положения, где отказов много и причины разные.
        var situations = new (string Name, int Unpaid, int Loot, float Volume, bool Battle, string Order, int Pocket)[]
        {
            ("бой, отходи",          0, 1, 1.0f, true,  null,     0),
            ("бой, отходи издали",   0, 1, 0.5f, true,  null,     0),
            ("лагерь, иди издали",   0, 0, 0.5f, false, null,     0),
            ("лагерь, долг в три",   3, 0, 1.0f, false, null,     0),
            ("бой, бей, с карманом", 0, 0, 1.0f, true,  "Attack", 40),
        };

        bool was = Counterfactual.Enabled;
        int total = 0, fixable = 0, wrongOld = 0, silentOld = 0, byVoice = 0, allAtOnce = 0, wrongSin = 0, pairs = 0, hesitated = 0,
            hesitatedCaused = 0, hesitatedPocket = 0;
        var byFactor = new Dictionary<Counterfactual.Factor, int>();
        var voices = new Dictionary<string, int>();

        foreach (var sit in situations)
        {
            int sitRefused = 0, sitWrong = 0, sitSilent = 0, sitFixable = 0;
            foreach (var m in squad)
            {
                Counterfactual.Enabled = true;
                OrderRun(modules, cfg, m.Sin, m.Moral, m.Intensity, m.Loyalty, sit.Unpaid, runs,
                    loot: sit.Loot, volume: sit.Volume, battle: sit.Battle, order: sit.Order, pocket: sit.Pocket,
                    refusal: (w, ctx, decision) =>
                    {
                        // Колебание — не отказ: движок его так и не считает
                        // (RefusedCommand), и объясняет его своя фраза —
                        // «тянут почти поровну». Считаем отдельно.
                        if (!decision.RefusedCommand)
                        {
                            hesitated++;
                            if (decision.Decisive != Counterfactual.Factor.None || !string.IsNullOrEmpty(decision.DecisiveVoice))
                                hesitatedCaused++;
                            if (decision.Decisive == Counterfactual.Factor.Pocket || decision.DecisiveAlso == Counterfactual.Factor.Pocket)
                                hesitatedPocket++;
                            return;
                        }
                        sitRefused++;
                        var gender = w.Gender;
                        var decisive = decision.Decisive;
                        if (decisive != Counterfactual.Factor.None)
                        {
                            sitFixable++;
                            if (decision.DecisiveAlso != Counterfactual.Factor.None) pairs++;
                            else { byFactor.TryGetValue(decisive, out int k); byFactor[decisive] = k + 1; }
                        }
                        else if (!string.IsNullOrEmpty(decision.DecisiveVoice))
                        {
                            byVoice++;
                            voices.TryGetValue(decision.DecisiveVoice, out int v); voices[decision.DecisiveVoice] = v + 1;

                            // Прежнее назвало бы голос громкого за победителя.
                            // Молчание того голоса приказа не вернуло бы — не тот грех.
                            string loud = decision.TopModule;
                            if (!string.IsNullOrEmpty(loud) && loud != decision.DecisiveVoice
                                && !Obeys(modules.Where(x => x.ModuleID != loud).ToList(), w, ctx, cfg))
                                wrongSin++;
                        }
                        else allAtOnce++;

                        // Прежнее объяснение того же отказа.
                        var old = decision;
                        old.Weighed = false;
                        old.Decisive = Counterfactual.Factor.None;
                        string oldReason = PhraseGenerator.Reason(w, ctx, old);

                        // Какую причину положения прежнее назвало (если назвало).
                        var named = Counterfactual.Factor.None;
                        foreach (Counterfactual.Factor f in Enum.GetValues(typeof(Counterfactual.Factor)))
                        {
                            if (f == Counterfactual.Factor.None || !Counterfactual.Present(ctx, f)) continue;
                            string phrase = Grammar.For(gender, Counterfactual.Phrase(f, ctx, w.Soul.Sin, gender));
                            if (phrase == oldReason) { named = f; break; }
                        }

                        bool namedHelps = named != Counterfactual.Factor.None
                                       && Obeys(modules, w, Counterfactual.Without(ctx, named), cfg);
                        if (named != Counterfactual.Factor.None && !namedHelps) sitWrong++;
                        if (named == Counterfactual.Factor.None && decisive != Counterfactual.Factor.None) sitSilent++;
                    });
            }

            total += sitRefused; fixable += sitFixable; wrongOld += sitWrong; silentOld += sitSilent;
            double r = Math.Max(sitRefused, 1);
            Console.WriteLine($"  {sit.Name,-22} отказов {sitRefused,5}   исправимых {sitFixable / r * 100,5:F1}%   "
                            + $"прежнее: не то {sitWrong / r * 100,5:F1}%, промолчало {sitSilent / r * 100,5:F1}%");
        }
        Counterfactual.Enabled = was;

        double all = Math.Max(total, 1);
        Console.WriteLine($"\n  колебаний при приказе: {hesitated}, из них причина названа в {hesitatedCaused * 100.0 / Math.Max(hesitated, 1):F1}%"
                        + $" (карман — {hesitatedPocket}); без причины — прежняя фраза «тянут почти поровну»");
        Console.WriteLine($"  всего отказов {total}: исправимых {fixable / all * 100:F1}% — у них названа причина, без которой приказ бы исполнили");
        Console.WriteLine($"  из них парой причин: {pairs / all * 100:F1}%");
        Console.WriteLine("  решившие поодиночке: " + string.Join(", ",
            byFactor.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} {kv.Value / all * 100:F1}%")));
        Console.WriteLine($"  характер (второй круг): {byVoice / all * 100:F1}% — "
            + string.Join(", ", voices.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} {kv.Value / all * 100:F1}%")));
        Console.WriteLine($"  всё разом, ни причина, ни голос поодиночке: {allAtOnce / all * 100:F1}%");
        Console.WriteLine($"  прежнее объяснение: называло не решившее в {wrongOld / all * 100:F1}%, молчало о решившем в {silentOld / all * 100:F1}%, "
                        + $"называло не тот грех в {wrongSin / all * 100:F1}%");
        Console.WriteLine("  новое по построению не называет не решившее: причина названа, только если без неё приказ исполнили бы.");
    }

    /// <summary>
    /// Голос Гордыни говорит за обе половины шкалы: гордыня держит в бою,
    /// смирение — та же шкала со знаком минус — отпускает (PrideModule).
    /// Причина обязана звучать той половиной, что голосовала.
    ///
    /// Нашёл прогон 25 сентября: Марга в теле зомби (тело отнимает
    /// Гордыню, и она уходит в смирение) отходил, а журнал писал «не
    /// выполнил приказ: он скорее ляжет, чем побежит. Вместо этого
    /// отступил». Смиренному гордость уйти не мешает — его голос Гордыни
    /// за отход и был громче всех.
    ///
    /// Души и положения — как в основном прогоне, с приказом и без,
    /// «от противного» и без него; слова — настоящим PhraseGenerator.
    /// Зеркало — та же душа с Гордыней другого знака: при том же решении
    /// смиренный и гордец не могут объясняться одними словами.
    /// </summary>
    static void PrideVoiceCheck(AOSConfig cfg)
    {
        Console.WriteLine("\n=== ГОРДЫНЯ И СМИРЕНИЕ: причина не спорит с поступком ===");

        var modules = Modules();
        int bad = 0;
        void Check(bool ok, string what)
        {
            if (!ok) { bad++; Console.WriteLine($"  ПРОВАЛ: {what}"); }
        }

        var said = new Dictionary<(bool Humble, ActionType Action, string Why), int>();
        int proud = 0, humble = 0, same = 0, runAway = 0, dangling = 0;
        string sameExample = null, runExample = null, danglingExample = null;

        bool was = Counterfactual.Enabled;
        foreach (bool weigh in new[] { false, true })
        {
            Counterfactual.Enabled = weigh;
            var r = new Random(2609);
            for (int i = 0; i < 40000; i++)
            {
                var w = new Warrior { Soul = MakeSoul(r, "Воин"), Loyalty = (float)(r.NextDouble() * 100) };
                var ctx = MakeContext(r, w, r.NextDouble() < 0.6);
                if (ctx.HasCommand) Order(r, ctx);
                w.UnpaidMissions = ctx.UnpaidMissions;

                var d = Decide(modules, w, ctx, cfg);

                // Всё, что игрок читает: подсказка, журнал, подпись.
                string why = PhraseGenerator.Reason(w, ctx, d);
                string told = PhraseGenerator.Explain(w, ctx, d);
                string log = PhraseGenerator.LogLine(w, ctx, d);

                bool toldDangles = told.Contains(" .") || told.Contains(": .");
                if (toldDangles || log.Contains(": ."))
                { dangling++; danglingExample ??= toldDangles ? told : log; }

                // Отход, объяснённый отказом бежать, — чей бы голос ни говорил.
                if (d.Action == ActionType.Flee && why.Contains("побеж"))
                { runAway++; runExample ??= log; }

                if (d.Hesitated || !PrideNames(w, ctx, d)) continue;

                bool meek = w.Soul.Get(SinType.Pride) < 0f;
                if (meek) humble++; else proud++;
                var key = (meek, d.Action, why);
                said[key] = said.TryGetValue(key, out int k) ? k + 1 : 1;

                if (!meek) continue;
                var mirror = new Warrior { Soul = new SoulData(w.Soul), Loyalty = w.Loyalty };
                mirror.Soul.Set(SinType.Pride, -w.Soul.Get(SinType.Pride));
                if (PhraseGenerator.Reason(mirror, ctx, d) == why)
                { same++; sameExample ??= log; }
            }
        }
        Counterfactual.Enabled = was;

        Console.WriteLine($"  причину назвала Гордыня: у гордых {proud}, у смиренных {humble}\n");
        Console.WriteLine($"  {"половина",-9} {"поступок",-12} {"раз",6}  причина");
        foreach (var kv in said.OrderByDescending(x => x.Value).Take(14))
            Console.WriteLine($"  {(kv.Key.Humble ? "смирение" : "гордыня"),-9} {kv.Key.Action,-12} {kv.Value,6}  "
                            + (kv.Key.Why == "" ? "— (причины нет)" : $"«{kv.Key.Why}»"));

        // Тот самый случай из прогона: Марга Копатель в теле зомби.
        // Положения — сеткой, как в разгроме: тело крепкое (случайные
        // положения стенда дают здоровье из тридцати и часто низкое —
        // там Страх перекрикивает всех), враг рядом, приказ любой.
        // Тело тянет душу при каждом появлении: после «С начала доли»
        // смирения в Марге вдвое больше.
        var zombie = LoadShells().FirstOrDefault(s => s.type == ShellType.Zombie);
        for (int bound = 1; bound <= 2 && zombie != null; bound++)
        {
            var marga = new Warrior
            {
                Soul = new SoulData("Марга Копатель", SinType.Greed, MoralType.Vicious, 1, 65f),
                Loyalty = 70f, UnpaidMissions = 3,
            };
            for (int b = 0; b < bound; b++) ShellBinder.Bind(marga.Soul, zombie);

            Console.WriteLine($"\n  Марга Копатель, зомби, связан {bound} раз: Гордыня {marga.Soul.Get(SinType.Pride):F0}");
            foreach (bool weigh in new[] { false, true })
            {
                Counterfactual.Enabled = weigh;
                int refusals = 0, byPride = 0;
                string example = null;
                foreach (float hp in new[] { 1f, 0.8f, 0.6f })
                foreach (int enemies in new[] { 1, 2, 3 })
                foreach (bool engaged in new[] { false, true })
                foreach (string order in new[] { "Move", "FallBack", "Attack" })
                foreach (float volume in new[] { 1f, 0.5f })
                foreach (int loot in new[] { 0, 1 })
                {
                    var ctx = new DecisionContext
                    {
                        MaxHP = 60f, CurrentHP = 60f * hp,
                        NearbyEnemies = enemies, NearbyAllies = 3, NearbyLoot = loot,
                        DangerLevel = Mathf.Clamp01((1f - hp) * 0.5f + enemies / 8f),
                        UnpaidMissions = marga.UnpaidMissions, RelationshipWithCommander = 70f,
                        IsEngaged = engaged, EngagedWith = engaged ? 1 : 0,
                        HasCommand = true, CommandType = order, CommandVolume = volume,
                        CommandIsFallBack = order == "FallBack",
                        CommandLeavesFight = order != "Attack",
                        CommandIntoFight = order == "Attack",
                        RecentMemories = new List<MemoryRecord>(),
                        CarriedItems = new List<InventoryItem>(),
                    };

                    var d = Decide(modules, marga, ctx, cfg);
                    if (!d.RefusedCommand) continue;
                    refusals++;
                    if (!PrideNames(marga, ctx, d)) continue;
                    byPride++;
                    if (d.Action == ActionType.Flee) example ??= PhraseGenerator.LogLine(marga, ctx, d);
                }
                Console.WriteLine($"    {(weigh ? "с «причиной»" : "без «причины»"),-14} отказов {refusals,3} из 216, "
                                + $"причину назвала Гордыня в {byPride}"
                                + (example != null ? $"\n      «{example}»" : ""));
            }
        }
        Counterfactual.Enabled = was;

        Check(humble > 0, "смиренных, за кого говорит Гордыня, не нашлось — проверка пуста");
        Check(proud > 0, "гордых, за кого говорит Гордыня, не нашлось — проверка пуста");
        Check(same == 0, $"смиренный объясняется словами гордеца — {same} раз, например «{sameExample}»");
        Check(runAway == 0, $"отход объяснён отказом бежать — {runAway} раз, например «{runExample}»");
        Check(dangling == 0, $"пустая причина оставила висящий знак — {dangling} раз, например «{danglingExample}»");

        Console.WriteLine(bad == 0 ? "  Гордыня: чисто." : $"  Гордыня: провалов {bad}.");
    }

    /// <summary>
    /// Приказ с признаками, как их ставит CombatDecisionContext: «иди»
    /// и «отходи» уводят из боя, «бей» ведёт в него; часть — издали.
    /// </summary>
    static void Order(Random r, DecisionContext c)
    {
        string[] kinds = { "Move", "FallBack", "Attack", "Hold", "Defend" };
        c.HasCommand = true;
        c.CommandType = kinds[r.Next(kinds.Length)];
        c.CommandIsFallBack = c.CommandType == "FallBack";
        c.CommandLeavesFight = c.CommandIsFallBack || c.CommandType == "Move";
        c.CommandIntoFight = c.CommandType == "Attack";
        c.CommandVolume = r.NextDouble() < 0.4 ? (float)(0.2 + r.NextDouble() * 0.5) : 1f;
    }

    /// <summary>
    /// Решение, как его отдаёт движок: стендовое голосование и «от
    /// противного» тем же правилом, что BehaviourResolver.Weigh.
    /// </summary>
    static Decision Decide(List<IPersonalityModule> modules, Warrior w, DecisionContext ctx, AOSConfig cfg)
    {
        var o = Vote(modules, w, ctx, cfg, SquadStrategy.Balanced);
        var d = new Decision
        {
            Action = o.Action, TopModule = o.Module,
            TopContender = o.Leader, RunnerUp = o.Runner,
            Gap = o.Gap, Confidence = o.Confidence,
            Hesitated = o.Hesitated, RefusedCommand = o.Refused,
        };

        bool balked = d.RefusedCommand || (d.Hesitated && ctx.HasCommand);
        if (!balked || !Counterfactual.Enabled) return d;

        d.Weighed = true;
        d.Decisive = Counterfactual.Decisive(ctx, c => Obeys(modules, w, c, cfg));
        if (d.Decisive == Counterfactual.Factor.None
            && Counterfactual.DecisivePair(ctx, c => Obeys(modules, w, c, cfg), out var first, out var second))
        {
            d.Decisive = first;
            d.DecisiveAlso = second;
        }
        if (d.Decisive == Counterfactual.Factor.None)
            d.DecisiveVoice = Counterfactual.DecisiveVoice(Counterfactual.Voices(w.Soul.Sin),
                id => Obeys(modules.Where(x => x.ModuleID != id).ToList(), w, ctx, cfg));
        return d;
    }

    /// <summary>
    /// Называет ли причину Гордыня: победил её голос, или даль звучит
    /// её словами. Правило — то же, что в PhraseGenerator.Because.
    /// </summary>
    /// <summary>
    /// Добродетельные половины остальных шести грехов (14-HANDOFF §111:
    /// «раздел расширяется на все семь той же меркой — зеркалом»).
    /// Шкала со знаком минус — добродетель: щедрость, кротость, радость
    /// чужому, целомудрие, умеренность, усердие. Голос греха у такой души
    /// голосует наоборот, и слова порока за неё врут. Мерка та же, что
    /// у Гордыни: та же душа с тем же грехом другого знака при том же
    /// решении не может объясняться теми же словами — кроме слов о самом
    /// положении (долг, добыча), которые правдивы при любом знаке.
    /// </summary>
    static void VirtueHalvesCheck(AOSConfig cfg)
    {
        Console.WriteLine("\n=== ДОБРОДЕТЕЛЬ: причина не говорит словами порока ===");

        var modules = Modules();
        int bad = 0;
        void Check(bool ok, string what)
        {
            if (!ok) { bad++; Console.WriteLine($"  ПРОВАЛ: {what}"); }
        }

        var sins = new[] { SinType.Greed, SinType.Wrath, SinType.Envy, SinType.Lust, SinType.Gluttony, SinType.Sloth };
        var said = new Dictionary<(SinType Sin, bool Virtue, ActionType Action, string Why), int>();
        var same = new Dictionary<SinType, int>();
        var sameExample = new Dictionary<SinType, string>();
        var virtue = new Dictionary<SinType, int>();
        var vice = new Dictionary<SinType, int>();
        foreach (var x in sins) { same[x] = 0; virtue[x] = 0; vice[x] = 0; }

        bool was = Counterfactual.Enabled;
        foreach (bool weigh in new[] { false, true })
        {
            Counterfactual.Enabled = weigh;
            var r = new Random(2809);
            for (int i = 0; i < 60000; i++)
            {
                var w = new Warrior { Soul = MakeSoul(r, "Воин"), Loyalty = (float)(r.NextDouble() * 100) };
                var ctx = MakeContext(r, w, r.NextDouble() < 0.6);
                if (ctx.HasCommand) Order(r, ctx);
                w.UnpaidMissions = ctx.UnpaidMissions;

                var d = Decide(modules, w, ctx, cfg);
                if (d.Hesitated) continue;
                if (d.Weighed && d.Decisive != Counterfactual.Factor.None) continue;   // причина — положение

                string voice = d.Weighed && !string.IsNullOrEmpty(d.DecisiveVoice) ? d.DecisiveVoice : d.TopModule;
                if (!Enum.TryParse(voice, out SinType sin) || Array.IndexOf(sins, sin) < 0) continue;

                string why = PhraseGenerator.Reason(w, ctx, d);
                bool good = w.Soul.Get(sin) < 0f;
                if (good) virtue[sin]++; else vice[sin]++;
                var key = (sin, good, d.Action, why);
                said[key] = said.TryGetValue(key, out int k) ? k + 1 : 1;

                if (!good || why == "" || Situational(why)) continue;
                var mirror = new Warrior { Soul = new SoulData(w.Soul), Loyalty = w.Loyalty };
                mirror.Soul.Set(sin, -w.Soul.Get(sin));
                if (PhraseGenerator.Reason(mirror, ctx, d) == why)
                {
                    same[sin]++;
                    if (!sameExample.ContainsKey(sin)) sameExample[sin] = $"{d.Action}: «{why}»";
                }
            }
        }
        Counterfactual.Enabled = was;

        Console.WriteLine($"  {"грех",-9} {"порок",7} {"добродетель",12} {"словами порока",15}");
        foreach (var x in sins)
            Console.WriteLine($"  {x,-9} {vice[x],7} {virtue[x],12} {same[x],15}");

        Console.WriteLine($"\n  {"грех",-9} {"поступок",-12} {"раз",6}  причина у добродетели");
        foreach (var kv in said.Where(x => x.Key.Virtue).OrderByDescending(x => x.Value).Take(24))
            Console.WriteLine($"  {kv.Key.Sin,-9} {kv.Key.Action,-12} {kv.Value,6}  "
                            + (kv.Key.Why == "" ? "— (причины нет)" : $"«{kv.Key.Why}»"));

        foreach (var x in sins)
            Check(same[x] == 0, $"{x}: добродетель объясняется словами порока — {same[x]} раз, например {(sameExample.TryGetValue(x, out var e) ? e : "")}");

        Console.WriteLine(bad == 0 ? "  Добродетель: чисто." : $"  Добродетель: провалов {bad}.");
    }

    /// <summary>Слова о положении, а не о душе: правдивы при любом знаке шкалы.</summary>
    static bool Situational(string why)
        => why.Contains("не платили") || why.Contains("не заплатили")
        || why.Contains("добыча лежала") || why.Contains("выдохся") || why.Contains("выдохлась")
        || why.Contains("силы у него на исходе") || why.Contains("он устал") || why.Contains("она устала");

    /// <summary>
    /// Перевод (docs/38-LANG.md): английская таблица грузится так же, как
    /// в игре, и всё, что генератор фраз говорит игроку — подсказка, журнал,
    /// причина, — на английском не содержит ни одной русской буквы. Имена
    /// вычёркиваются: воины стенда зовутся по-русски, это данные, а не текст.
    /// </summary>
    static void EnglishCheck(AOSConfig cfg)
    {
        Console.WriteLine("\n=== АНГЛИЙСКИЙ: генератор фраз без русских букв ===");

        // Вверх от сборки до корня проекта: стенд собирают и в bin/, и в Tools/ci/.work/bench (unity-dotnet.ps1),
        // и путь «пять ступеней вверх» верен только для первого — во втором таблица «пропадала» (до 26.11).
        string path = Path.Combine(AppContext.BaseDirectory, "../../../../../Assets/Resources/Lang/en.txt");
        for (var up = new DirectoryInfo(AppContext.BaseDirectory); up != null; up = up.Parent)
        {
            string probe = Path.Combine(up.FullName, "Assets", "Resources", "Lang", "en.txt");
            if (File.Exists(probe)) { path = probe; break; }
        }
        if (!File.Exists(path))
        {
            Console.WriteLine($"  ПРОВАЛ: нет таблицы {path}");
            return;
        }
        int loaded = Loc.Use("en", File.ReadAllText(path));
        Console.WriteLine($"  строк в таблице с переводом: {loaded}");

        var modules = Modules();
        var cyr = new Regex("[А-Яа-яЁё]");
        int total = 0, russian = 0, bad = 0;
        string example = null;
        var samples = new List<string>();
        bool was = Counterfactual.Enabled;
        try
        {
            foreach (bool weigh in new[] { false, true })
            {
                Counterfactual.Enabled = weigh;
                var r = new Random(2810);
                for (int i = 0; i < 30000; i++)
                {
                    var w = new Warrior { Soul = MakeSoul(r, "Воин"), Loyalty = (float)(r.NextDouble() * 100) };
                    var ctx = MakeContext(r, w, r.NextDouble() < 0.6);
                    if (ctx.HasCommand) Order(r, ctx);
                    w.UnpaidMissions = ctx.UnpaidMissions;
                    var d = Decide(modules, w, ctx, cfg);

                    foreach (string said in new[]
                    {
                        PhraseGenerator.Explain(w, ctx, d),
                        PhraseGenerator.LogLine(w, ctx, d),
                        PhraseGenerator.Reason(w, ctx, d),
                    })
                    {
                        total++;
                        string plain = said.Replace("Воин", "");
                        if (ctx.TargetWarrior != null) plain = plain.Replace(ctx.TargetWarrior.DisplayName, "");
                        if (ctx.CarriedItems != null)     // название вещи — тоже данные
                            foreach (var item in ctx.CarriedItems)
                                if (item != null) plain = plain.Replace(item.Name.ToLowerInvariant(), "");
                        if (cyr.IsMatch(plain)) { russian++; example ??= said; }
                    }
                    if (samples.Count < 8 && d.RefusedCommand && i % 97 == 0)
                        samples.Add(PhraseGenerator.LogLine(w, ctx, d));
                }
            }
        }
        finally
        {
            Counterfactual.Enabled = was;
            Loc.Use(Loc.Source, null);
        }

        Console.WriteLine($"  строк проверено: {total}, с русскими буквами: {russian}");
        foreach (var line in samples) Console.WriteLine($"    {line}");
        if (russian > 0) { bad++; Console.WriteLine($"  ПРОВАЛ: русский текст в английском — {russian} раз, например «{example}»"); }
        Console.WriteLine(bad == 0 ? "  Английский: чисто." : $"  Английский: провалов {bad}.");
    }

    static bool PrideNames(Warrior w, DecisionContext c, Decision d)
    {
        if (d.Weighed && d.Decisive != Counterfactual.Factor.None)
            return w.Soul.Sin == SinType.Pride
                && (d.Decisive == Counterfactual.Factor.Distance
                    || d.DecisiveAlso == Counterfactual.Factor.Distance);

        string voice = d.Weighed && !string.IsNullOrEmpty(d.DecisiveVoice) ? d.DecisiveVoice : d.TopModule;
        return voice == "Pride";
    }

    /// <summary>
    /// Личный карман (docs/34-GEAR.md §9.3): жадный, оставивший себе золото,
    /// бережёт себя. Карман обязан менять решения, а не только числа —
    /// иначе это вторая игра сбоку. Меряем приказ «бей» в бою: сколько
    /// отказов с пустым карманом и с полным. Верных и не жадных карман
    /// трогать не должен — у них его и не бывает, но проверка честнее,
    /// если положить золото всем.
    /// </summary>
    static void PocketCheck(AOSConfig cfg)
    {
        Console.WriteLine("\n=== ЛИЧНЫЙ КАРМАН: ЕСТЬ ЧТО ТЕРЯТЬ ===");

        var modules = Modules();
        const int runs = 400;
        int full = (int)cfg.GreedPocketFull;

        var squad = new (string Name, SinType Sin, MoralType Moral, float Intensity, float Loyalty)[]
        {
            ("Марга",  SinType.Greed,    MoralType.Vicious, 65f, 70f),
            ("Скряга", SinType.Greed,    MoralType.Neutral, 90f, 50f),
            ("Карган", SinType.Pride,    MoralType.Neutral, 90f, 75f),
            ("Хальд",  SinType.Pride,    MoralType.Pious,   35f, 95f),
            ("Ю",      SinType.Sloth,    MoralType.Neutral, 25f, 80f),
        };

        Console.WriteLine($"  {"кто",-7} {"грех",-9} {"пусто",7} {"полон",7}   причина отказа с полным");
        foreach (var m in squad)
        {
            var empty = OrderRun(modules, cfg, m.Sin, m.Moral, m.Intensity, m.Loyalty, 0, runs,
                                 loot: 0, allyInDanger: false, order: "Attack");
            var rich = OrderRun(modules, cfg, m.Sin, m.Moral, m.Intensity, m.Loyalty, 0, runs,
                                loot: 0, allyInDanger: false, order: "Attack", pocket: full);
            Console.WriteLine($"  {m.Name,-7} {m.Sin,-9} {empty.Rate * 100,6:F1}% {rich.Rate * 100,6:F1}%   {rich.Reason}");
        }
        Console.WriteLine("  (отказ — не бить, когда велено: с полным карманом жадный бережёт себя)");

        // Честность причины: «карман» обязан объяснять примерно столько
        // решительных отказов, сколько карман и добавил. Больше — причина
        // врёт про тех, кто отказал бы и с пустым карманом; меньше — карман
        // решает молча, и игрок не узнает почему. Колебания — свой слой
        // объяснения («тянут почти поровну»), карман в них честно не назван.
        foreach (var m in squad.Take(2))
        {
            var with = PocketRun(modules, cfg, m.Sin, m.Moral, m.Intensity, m.Loyalty, runs, full);
            var without = PocketRun(modules, cfg, m.Sin, m.Moral, m.Intensity, m.Loyalty, runs, 0);
            double added = with.Decisive - without.Decisive;
            Console.WriteLine($"  {m.Name}: решительных отказов карман добавил {added * 100:F1}%, "
                            + $"«карман» назван в {with.Named * 100:F1}%; колебаний {(with.Rate - with.Decisive) * 100:F1}%");
            Console.WriteLine(Math.Abs(added - with.Named) <= 0.03
                ? "    ВЫВОД: причина честна — карман назван там, где решил карман."
                : "    ВЫВОД: причина врёт — «карман» назван не там, где он решил.");
        }

        // Перебор силы кармана. Марга жаден выше половины, и золото из
        // кармана не отдаёт (SquadGear.WillGive): слишком сильный карман
        // сделал бы его навсегда негодным для драки, и игроку нечем было бы
        // это исправить. Нужна прибавка, а не приговор.
        Console.WriteLine("\n  перебор силы «в стороне» (удар — той же силы) → отказы с полным карманом");
        var was = (cfg.GreedPocketAside, cfg.GreedPocketAttack);
        foreach (float v in new[] { 0f, 5f, 8f, 12f, 20f })
        {
            cfg.GreedPocketAside = cfg.GreedPocketAttack = v;
            var modulesNow = Modules();
            string line = $"    {v,4:F0}:";
            foreach (var m in squad.Take(2))
            {
                var (rate, _, named) = PocketRun(modulesNow, cfg, m.Sin, m.Moral, m.Intensity, m.Loyalty, runs, full);
                line += $"  {m.Name} {rate * 100,5:F1}% (из них «карман» {named * 100,4:F1}%)";
            }
            Console.WriteLine(line);
        }
        (cfg.GreedPocketAside, cfg.GreedPocketAttack) = was;
    }

    /// <summary>
    /// Отказы приказу «бей» с таким карманом. Решительные — без колебаний.
    /// Названо карманом — сколько решительных объяснено карманом.
    /// </summary>
    static (double Rate, double Decisive, double Named) PocketRun(List<IPersonalityModule> modules,
        AOSConfig cfg, SinType sin, MoralType moral, float intensity, float loyalty, int runs, int pocket)
    {
        int refused = 0, decisive = 0, named = 0;
        for (int i = 0; i < runs; i++)
        {
            var (rate, reason) = OrderRun(modules, cfg, sin, moral, intensity, loyalty, 0, 1,
                                          loot: 0, allyInDanger: false, order: "Attack", pocket: pocket, seed: 7000 + i);
            if (rate <= 0) continue;
            refused++;
            if (reason.StartsWith("Воин колеблется") || reason.StartsWith("Воин медлит")) continue;
            decisive++;
            if (reason.Contains("карман")) named++;
        }
        return (refused / (double)runs, decisive / (double)runs, named / (double)runs);
    }

    /// <summary>
    /// Жизнь в лагере (docs/32-CAMP.md): кто где встанет без приказа.
    /// Выбор тот же, что в игре (<see cref="CampChoice"/>). Если все
    /// выбрали костёр — мест нет, и узнать это надо здесь.
    /// </summary>
    static void CampCheck()
    {
        Console.WriteLine("\n=== ЖИЗНЬ В ЛАГЕРЕ: КТО ГДЕ ВСТАНЕТ БЕЗ ПРИКАЗА ===");

        var voices = new List<ICampModule>();
        foreach (var m in Modules()) if (m is ICampModule c) voices.Add(c);

        var squad = new (string Name, SinType Sin, MoralType Moral, float Intensity, float Loyalty)[]
        {
            ("Карган", SinType.Pride,    MoralType.Neutral, 90f, 75f),
            ("Вейн",   SinType.Sloth,    MoralType.Pious,   40f, 90f),
            ("Марга",  SinType.Greed,    MoralType.Vicious, 65f, 70f),
            ("Хальд",  SinType.Pride,    MoralType.Pious,   35f, 95f),
            ("Хорь",   SinType.Greed,    MoralType.Vicious, 45f, 65f),
            ("Ю",      SinType.Sloth,    MoralType.Neutral, 25f, 80f),
            ("Лиска",  SinType.Greed,    MoralType.Neutral, 30f, 85f),
            ("Гурт",   SinType.Sloth,    MoralType.Vicious, 20f, 85f),
            ("Ждан",   SinType.Pride,    MoralType.Neutral, 30f, 80f),
        };

        var where = new Dictionary<CampSpot, List<string>>();
        foreach (var m in squad)
        {
            var w = new Warrior
            {
                Soul = new SoulData(m.Name, m.Sin, m.Moral, 1, m.Intensity),
                Attack = 5f, Loyalty = m.Loyalty, Team = Team.Player,
                Relationships = new RelationshipSystem(),
            };

            var spot = CampChoice.Choose(voices, Soul.FromWarrior(w));
            if (!where.ContainsKey(spot)) where[spot] = new List<string>();
            where[spot].Add(m.Name);
        }

        foreach (var pair in where)
            Console.WriteLine($"  {pair.Key,-10} {string.Join(", ", pair.Value)}");

        Console.WriteLine(where.Count >= 4
            ? $"  ВЫВОД: отряд расходится по {where.Count} местам."
            : $"  ВЫВОД: мест всего {where.Count} — лагерь по-прежнему толпа у костра.");

        // Ритм (автор, 25 сентября: «где жизнь?»): десять минут лагеря,
        // пересмотр раз в полминуты, тем же шагом, что в игре (CampChoice.Next).
        // Минуты — стенду; игрок видит только, кто куда пошёл.
        Console.WriteLine("\n  ритм, десять минут: место и сколько там простоял");
        int movers = 0, slothMoves = 0, othersMoves = 0, sloths = 0, others = 0;
        foreach (var m in squad)
        {
            var w = new Warrior
            {
                Soul = new SoulData(m.Name, m.Sin, m.Moral, 1, m.Intensity),
                Attack = 5f, Loyalty = m.Loyalty, Team = Team.Player,
                Relationships = new RelationshipSystem(),
            };
            var soul = Soul.FromWarrior(w);

            var here = CampChoice.Choose(voices, soul);
            float since = 0f, leftAt = -99f;
            CampSpot? left = null;
            var path = new List<string>();
            int moves = 0;
            for (float t = 0.5f; t <= 10.001f; t += 0.5f)
            {
                var next = CampChoice.Next(voices, soul, here, t - since, left, t - leftAt);
                if (next == here) continue;
                path.Add($"{here} {t - since:F1}");
                left = here; leftAt = t; here = next; since = t; moves++;
            }
            path.Add($"{here} {10f - since:F1}");
            if (moves > 0) movers++;
            if (m.Sin == SinType.Sloth) { sloths++; slothMoves += moves; } else { others++; othersMoves += moves; }
            Console.WriteLine($"  {m.Name,-7} {m.Sin,-6} переходов {moves,2}:  {string.Join(" → ", path)}");
        }
        double slothAvg = sloths == 0 ? 0 : slothMoves / (double)sloths;
        double otherAvg = others == 0 ? 0 : othersMoves / (double)others;
        Console.WriteLine($"  ходят {movers} из {squad.Length}; унылые в среднем {slothAvg:F1} перехода, прочие {otherAvg:F1}");
        Console.WriteLine(movers >= squad.Length - 2 && slothAvg < otherAvg
            ? "  ВЫВОД: лагерь живёт — ходят почти все, унылые реже прочих."
            : "  ВЫВОД: лагерь стоит — места не приедаются или унылые бегают наравне со всеми.");
    }

    /// <summary>Одна душа под приказом отходить: доля отказов и типичная причина.</summary>
    static (double Rate, string Reason) OrderRun(List<IPersonalityModule> modules,
        AOSConfig cfg, SinType sin, MoralType moral, float intensity,
        float loyalty, int unpaid, int runs, int loot = 1, bool allyInDanger = true,
        float volume = 1f, bool battle = true, string order = null, int pocket = 0, int seed = 7000,
        Action<Warrior, DecisionContext, Decision> refusal = null)
    {
        int refused = 0;
        var seen = new Dictionary<string, int>();

        for (int i = 0; i < runs; i++)
        {
            var r = new Random(seed + i);

            var w = new Warrior
            {
                Soul = new SoulData("Воин", sin, moral, 1, intensity),
                Attack = 5f,
                Loyalty = loyalty,
                Team = Team.Player,
                Relationships = new RelationshipSystem(),
            };

            // Положение боя, в котором приказ отходить осмыслен: враг рядом,
            // здоровье потрёпано, кто-то из своих ранен.
            var ctx = new DecisionContext
            {
                CurrentHP = 12f + (float)r.NextDouble() * 10f,
                MaxHP = 30f,
                NearbyEnemies = 1 + r.Next(3),
                NearbyLoot = loot,
                Fatigue = (float)r.NextDouble() * 0.6f,
                UnpaidMissions = unpaid,
                RelationshipWithCommander = loyalty,
                AllyInDanger = allyInDanger && r.Next(2) == 0,
                Surrounded = r.Next(4) == 0,
                HasCommand = true,
                CommandType = "FallBack",
                CommandIsFallBack = true,
                CommandVolume = volume,
                PocketGold = pocket,
            };

            // Лагерь: врагов нет, здоровье целое, приказ — «иди туда».
            // Голос Греховода меряется и здесь: в лагере игрок учится
            // подходить к отряду раньше, чем это станет стоить крови.
            if (!battle)
            {
                ctx.NearbyEnemies = 0;
                ctx.CurrentHP = ctx.MaxHP;
                ctx.Surrounded = false;
                ctx.AllyInDanger = false;
                ctx.CommandType = "Move";
                ctx.CommandIsFallBack = false;
            }

            // Приказ шага второго (docs/33-COMMANDS.md): патруль или атака с ходу.
            if (order != null)
            {
                ctx.CommandType = order;
                ctx.CommandIsFallBack = false;
                ctx.CommandIsPatrol = order == "Patrol";
                ctx.CommandIsAttackMove = order == "AttackMove";
                ctx.CommandIntoFight = order == "Attack" || order == "AttackMove";
            }

            var d = Vote(modules, w, ctx, cfg, SquadStrategy.Balanced);

            bool obeyed = ctx.SatisfiedBy(d.Action);
            if (!obeyed) refused++;

            // Стендовый Outcome — не Decision движка: перекладываем поля,
            // чтобы объяснение считал настоящий PhraseGenerator, а не копия.
            var decision = new Decision
            {
                Action = d.Action,
                TopModule = d.Module,
                Gap = d.Gap,
                Confidence = d.Confidence,
                Hesitated = d.Hesitated,
                RefusedCommand = !obeyed && !d.Hesitated,

                // Без этих двух фраза колебания выходила «Драка и Драка»:
                // движок их заполняет, а стендовый мостик — забыл. Чуть
                // не объявили чужим багом свой.
                TopContender = d.Action,
                RunnerUp = d.Runner,
            };

            // Считаем причину только у отказов: игрока интересует, почему
            // не послушались, а не почему послушались. Смешав их, мы бы
            // показывали объяснение послушания при половине отказов.
            if (obeyed) continue;

            // «От противного» — тем же правилом, что в игре (Counterfactual),
            // но пересчёт — своим голосованием стенда.
            if ((decision.RefusedCommand || decision.Hesitated) && Counterfactual.Enabled)
            {
                decision.Weighed = true;
                decision.Decisive = Counterfactual.Decisive(ctx, c => Obeys(modules, w, c, cfg));
                if (decision.Decisive == Counterfactual.Factor.None
                    && Counterfactual.DecisivePair(ctx, c => Obeys(modules, w, c, cfg), out var first, out var second))
                {
                    decision.Decisive = first;
                    decision.DecisiveAlso = second;
                }
                if (decision.Decisive == Counterfactual.Factor.None)
                    decision.DecisiveVoice = Counterfactual.DecisiveVoice(Counterfactual.Voices(w.Soul.Sin),
                        id => Obeys(modules.Where(x => x.ModuleID != id).ToList(), w, ctx, cfg));
            }

            refusal?.Invoke(w, ctx, decision);

            string phrase = PhraseGenerator.Explain(w, ctx, decision);
            if (!string.IsNullOrEmpty(phrase))
                seen[phrase] = seen.TryGetValue(phrase, out var c) ? c + 1 : 1;
        }

        string top = "—";
        int best = 0;
        foreach (var kv in seen)
            if (kv.Value > best || (kv.Value == best && string.CompareOrdinal(kv.Key, top) < 0))
            { best = kv.Value; top = kv.Key; }

        return (refused / (double)runs, top);
    }

    /// <summary>
    /// Влить в конфиг значения из Resources/AOSConfig.asset.
    ///
    /// Стенд создавал конфиг с нуля и брал значения по умолчанию из кода,
    /// а игра грузит ассет. Четыре поля расходились: Страх в игре втрое
    /// громче, голос за подчинение впятеро тише. То есть весь баланс,
    /// записанный в 12-BALANCE.md, измерялся на конфигурации, которая
    /// в игре не запускается ни разу.
    ///
    /// Читаем YAML грубо, парой регулярок: формат ассета простой,
    /// а тащить в стенд разбор Unity-сериализации незачем.
    /// </summary>
    static void ApplyAsset(AOSConfig cfg)
    {
        string root = AssetsRoot();
        string path = root == null ? "AOSConfig.asset"
                    : Path.Combine(root, "Resources", "AOSConfig.asset");

        if (!File.Exists(path))
        {
            Console.WriteLine("[СТЕНД] Resources/AOSConfig.asset не найден — "
                            + "меряем на значениях по умолчанию из кода.");
            return;
        }

        var text = ReadAsset(path);
        var fields = typeof(AOSConfig).GetFields(BindingFlags.Public | BindingFlags.Instance);

        int applied = 0, differs = 0;

        foreach (var f in fields)
        {
            var m = Regex.Match(text, @"^  " + Regex.Escape(f.Name) + @": (-?[\d.]+)$",
                                RegexOptions.Multiline);
            if (!m.Success) continue;

            if (f.FieldType == typeof(float))
            {
                float v = float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                if (Math.Abs((float)f.GetValue(cfg) - v) > 1e-6f) differs++;
                f.SetValue(cfg, v);
                applied++;
            }
            else if (f.FieldType == typeof(int))
            {
                int v = (int)float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                if ((int)f.GetValue(cfg) != v) differs++;
                f.SetValue(cfg, v);
                applied++;
            }
        }

        Console.WriteLine($"[СТЕНД] Взято из ассета полей: {applied}, "
                        + $"из них отличались от кода: {differs}.");

        // Ассет на месте, а не взято ничего — значит, разбор ослеп,
        // и дальше меряется конфиг из кода. Строкой выше это «0»,
        // которое читается как «всё совпало».
        if (applied == 0)
            Console.WriteLine("[СТЕНД] ПРОВАЛ: ассет есть, а полей не взято ни одного — "
                            + "всё ниже мерено на значениях из кода, не на игре.");
    }

    /// <summary>
    /// Ассет Unity текстом, строки через <c>\n</c>.
    ///
    /// На Windows git отдаёт рабочие файлы с CRLF (<c>core.autocrlf</c>),
    /// и разбор по <c>$</c> и <c>\n</c> молча не находил ничего: конфиг
    /// брался из кода («Взято из ассета полей: 0»), тяга тел читалась
    /// нулями, и раздел оболочек проваливался за тела, которые исправны.
    /// В облаке файлы с LF — там стенд видел игру, а на ПК автора нет.
    /// </summary>
    static string ReadAsset(string path) => File.ReadAllText(path).Replace("\r\n", "\n");

    /// <summary>
    /// Подбор разумных чисел, а не идеального баланса.
    ///
    /// Уникальность воинов несут грех, память, верность и эмоции —
    /// значит важно не среднее, а <b>разброс</b>. Средняя доля отказов
    /// должна быть просто вменяемой; расходиться друг с другом воины
    /// обязаны сильно.
    ///
    /// Поэтому меряем сразу две величины на каждой настройке: сколько
    /// отказов вообще и насколько далеко расходятся девять настоящих душ
    /// лагеря. Настройка, где средняя приличная, а разброс схлопнулся, —
    /// хуже, чем чуть кривая средняя при широком разбросе.
    ///
    /// Крутим три числа Страха разом, одним множителем: в ассете они
    /// заданы согласованно (90/85/60), и растаскивать их порознь значит
    /// подбирать три числа вместо одного.
    /// </summary>
    static void FearSweep(AOSConfig cfg)
    {
        Console.WriteLine("\n=== ПОДБОР: сколько отказов и насколько разные ===");

        var modules = Modules();

        var camp = new (string Name, SinType Sin, MoralType Moral, float I, float L, int U)[]
        {
            ("Карган", SinType.Pride,    MoralType.Neutral, 90f, 75f, 0),
            ("Вейн",   SinType.Sloth,    MoralType.Pious,   40f, 90f, 0),
            ("Марга",  SinType.Greed,    MoralType.Vicious, 65f, 70f, 3),
            ("Хальд",  SinType.Pride,    MoralType.Pious,   35f, 95f, 0),
            ("Хорь",   SinType.Greed,    MoralType.Vicious, 45f, 65f, 0),
            ("Ю",      SinType.Sloth,    MoralType.Neutral, 25f, 80f, 0),
            ("Лиска",  SinType.Greed,    MoralType.Neutral, 30f, 85f, 0),
            ("Гурт",   SinType.Sloth,    MoralType.Vicious, 20f, 85f, 0),
            ("Ждан",   SinType.Pride,    MoralType.Neutral, 30f, 80f, 0),
        };

        float d0 = cfg.FearFleeDangerMultiplier;
        float h0 = cfg.FearFleeLowHpBonus;
        float s0 = cfg.FearFleeSurroundedBonus;

        Console.WriteLine($"  {"множ.",6} {"опасн.",7} {"мало HP",8} {"окруж.",7}"
                        + $" {"средне",8} {"мин",6} {"макс",6} {"разброс",8}  различимых");

        foreach (float k in new[] { 1.0f, 0.8f, 0.6f, 0.45f, 0.35f, 0.25f })
        {
            cfg.FearFleeDangerMultiplier = d0 * k;
            cfg.FearFleeLowHpBonus = h0 * k;
            cfg.FearFleeSurroundedBonus = s0 * k;

            var rates = new List<double>();

            foreach (var m in camp)
            {
                var (rate, _) = OrderRun(modules, cfg, m.Sin, m.Moral,
                    m.I, m.L, m.U, 400, loot: 0, allyInDanger: false);
                rates.Add(rate);
            }

            double avg = rates.Average();
            double lo = rates.Min(), hi = rates.Max();

            // Различимых — сколько воинов попадают в разные десятки
            // процентов. Грубая мера того, отличит ли их игрок на глаз.
            var bands = new HashSet<int>(rates.Select(x => (int)(x * 10)));

            Console.WriteLine($"  {k,6:F2} {d0 * k,7:F0} {h0 * k,8:F0} {s0 * k,7:F0}"
                            + $" {avg * 100,7:F1}% {lo * 100,5:F0}% {hi * 100,5:F0}%"
                            + $" {(hi - lo) * 100,7:F0}п.п.  {bands.Count,2} из 9");
        }

        cfg.FearFleeDangerMultiplier = d0;
        cfg.FearFleeLowHpBonus = h0;
        cfg.FearFleeSurroundedBonus = s0;

        Console.WriteLine("\n  «Различимых» — сколько воинов попадают в разные десятки");
        Console.WriteLine("  процентов. Это и есть уникальность на глаз игрока.");

        // Страх не та ручка: уменьшая его, мы уменьшаем Flee, а Flee и есть
        // исполнение приказа отходить. Настоящая ручка — голос Верности.
        Console.WriteLine("\n  --- голос за подчинение (LoyaltyObeySinMultiplier) ---");
        Console.WriteLine($"  {"множ.",6} {"голос@75",9} {"средне",8} {"мин",6} {"макс",6}"
                        + $" {"разброс",8}  различимых  миссии");

        float saved = cfg.LoyaltyObeySinMultiplier;

        foreach (float mult in new[] { 0.5f, 0.8f, 1.1f, 1.4f, 1.7f, 2.0f })
        {
            cfg.LoyaltyObeySinMultiplier = mult;

            var rates = new List<double>();
            foreach (var m in camp)
            {
                var (rate, _) = OrderRun(modules, cfg, m.Sin, m.Moral,
                    m.I, m.L, m.U, 400, loot: 0, allyInDanger: false);
                rates.Add(rate);
            }

            double avg = rates.Average();
            double lo = rates.Min(), hi = rates.Max();
            var bands = new HashSet<int>(rates.Select(x => (int)(x * 10)));

            int missions = MissionsMatched(cfg);

            Console.WriteLine($"  {mult,6:F1} {Math.Min(75f * mult, cfg.MaxVoice),9:F1}"
                            + $" {avg * 100,7:F1}% {lo * 100,5:F0}% {hi * 100,5:F0}%"
                            + $" {(hi - lo) * 100,7:F0}п.п.  {bands.Count,2} из 9"
                            + $"    {missions}/15");
        }

        cfg.LoyaltyObeySinMultiplier = saved;
    }

    /// <summary>
    /// Чувствительность одной шкалы верности при текущем конфиге:
    /// в скольких положениях из ста одна единица меняет решение
    /// и какова самая длинная мёртвая зона.
    ///
    /// Отдельно от SensitivityCheck потому, что подбор ручки обязан
    /// мерить то, ради чего ручку крутят. Иначе мы бы выбирали помеху
    /// по доле отказов, а мёртвую зону смотрели потом и отдельно —
    /// то есть выбирали вслепую.
    /// </summary>
    static (double Avg, int Dead) LoyaltyFeel(AOSConfig cfg)
    {
        var modules = Modules();
        const int probes = 100;

        double sum = 0; int steps = 0;
        int dead = 0, worst = 0;
        ActionType[] previous = null;

        for (int v = 20; v <= 100; v++)
        {
            var now = new ActionType[probes];

            for (int i = 0; i < probes; i++)
            {
                var spectra = new float[7];
                spectra[(int)SinType.Greed] = 60f;

                var w = new Warrior
                {
                    Soul = new SoulData("Воин", MoralType.Neutral, 1, spectra),
                    Attack = 5f, Loyalty = v, Team = Team.Player,
                    Relationships = new RelationshipSystem(),
                };

                var ctx = new DecisionContext
                {
                    CurrentHP = 8f + (i % 20),
                    MaxHP = 30f,
                    NearbyEnemies = 1 + (i % 4),
                    NearbyLoot = i % 3,
                    Fatigue = (i % 10) / 10f,
                    RelationshipWithCommander = v,
                    AllyInDanger = i % 3 == 0,
                    Surrounded = i % 7 == 0,
                    HasCommand = true, CommandType = "FallBack",
                    CommandIsFallBack = true,
                    IsEngaged = true, CommandLeavesFight = true,
                };

                now[i] = Vote(modules, w, ctx, cfg, SquadStrategy.Balanced).Action;
            }

            if (previous != null)
            {
                int differ = 0;
                for (int i = 0; i < probes; i++)
                    if (now[i] != previous[i]) differ++;

                sum += differ / (double)probes; steps++;

                if (differ == 0) { dead++; if (dead > worst) worst = dead; }
                else dead = 0;
            }

            previous = now;
        }

        return (sum / Math.Max(steps, 1), worst);
    }

    /// <summary>
    /// Подбор помехи своеволию: насколько тяжело верному пренебречь
    /// стоящим приказом.
    ///
    /// Смотрим сразу на четыре величины, потому что ручка тянет их
    /// в разные стороны: помеха уменьшает отказы (хорошо, автор считает
    /// их частыми), но может схлопнуть разброс (плохо, разброс и есть
    /// уникальность воинов) и обязана уменьшать мёртвую зону — иначе
    /// её незачем было вводить.
    /// </summary>
    static void DisobeyDragSweep(AOSConfig cfg)
    {
        Console.WriteLine("\n=== ПОМЕХА СВОЕВОЛИЮ: подбор ===");

        var modules = Modules();

        var camp = new (string Name, SinType Sin, MoralType Moral, float I, float L, int U)[]
        {
            ("Карган", SinType.Pride,    MoralType.Neutral, 90f, 75f, 0),
            ("Вейн",   SinType.Sloth,    MoralType.Pious,   40f, 90f, 0),
            ("Марга",  SinType.Greed,    MoralType.Vicious, 65f, 70f, 3),
            ("Хальд",  SinType.Pride,    MoralType.Pious,   35f, 95f, 0),
            ("Хорь",   SinType.Greed,    MoralType.Vicious, 45f, 65f, 0),
            ("Ю",      SinType.Sloth,    MoralType.Neutral, 25f, 80f, 0),
            ("Лиска",  SinType.Greed,    MoralType.Neutral, 30f, 85f, 0),
            ("Гурт",   SinType.Sloth,    MoralType.Vicious, 20f, 85f, 0),
            ("Ждан",   SinType.Pride,    MoralType.Neutral, 30f, 80f, 0),
        };

        float saved = cfg.LoyaltyDisobeyDrag;

        Console.WriteLine($"  {"помеха",7} {"помеха@95",10} {"средне",8} {"разброс",8}"
                        + $"  различимых  {"единица",8}  мёртвая  миссии");

        foreach (float drag in new[] { 0f, 0.35f, 0.6f, 0.9f, 1.2f, 1.6f, 2.2f })
        {
            cfg.LoyaltyDisobeyDrag = drag;

            var rates = new List<double>();
            foreach (var m in camp)
            {
                var (rate, _) = OrderRun(modules, cfg, m.Sin, m.Moral,
                    m.I, m.L, m.U, 400, loot: 0, allyInDanger: false);
                rates.Add(rate);
            }

            double avg = rates.Average();
            double lo = rates.Min(), hi = rates.Max();
            var bands = new HashSet<int>(rates.Select(x => (int)(x * 10)));

            var (feel, deadZone) = LoyaltyFeel(cfg);
            int missions = MissionsMatched(cfg);

            Console.WriteLine($"  {drag,7:F2} {(95f - cfg.LoyaltyIndifferent) * drag,10:F1}"
                            + $" {avg * 100,7:F1}% {(hi - lo) * 100,7:F0}п.п."
                            + $"  {bands.Count,2} из 9    {feel * 100,7:F1}%"
                            + $"  {deadZone,5}    {missions}/15");
        }

        cfg.LoyaltyDisobeyDrag = saved;

        Console.WriteLine("\n  «Помеха@95» — сколько очков теряет действие, которым верный");
        Console.WriteLine("  воин пренебрёг бы приказом. «Единица» — в скольких положениях");
        Console.WriteLine("  из ста одна единица верности меняет решение. «Мёртвая» — самый");
        Console.WriteLine("  длинный участок шкалы, где не меняет ни в одном.");
        Console.WriteLine("  Ноль в первой строке — поведение до правки.");
    }

    /// <summary>
    /// Что будет, если привесить воинам умения.
    ///
    /// Проводки пока нет: наборы умений написаны, но ни на кого не
    /// вешаются. Записка предлагала «сперва привесить — баланс
    /// не тронется, умения встанут в бюллетень с нулём». Это надо
    /// проверить до того, как править игру, а не после: действие
    /// с нулём выигрывает у всего, что ушло в минус, и «ноль»
    /// в голосовании — не то же самое, что «нет».
    ///
    /// Меряем на девяти душах лагеря, в положении «приказ отходить,
    /// враг рядом» — том самом, на котором стоит вся остальная сверка.
    /// </summary>
    static void SkillsCheck(AOSConfig cfg)
    {
        Console.WriteLine("\n=== УМЕНИЯ В БЮЛЛЕТЕНЕ: что будет, если привесить ===");

        var modules = Modules();

        var camp = new (string Name, SinType Sin, MoralType Moral, float I, float L, int U)[]
        {
            ("Карган", SinType.Pride,    MoralType.Neutral, 90f, 75f, 0),
            ("Вейн",   SinType.Sloth,    MoralType.Pious,   40f, 90f, 0),
            ("Марга",  SinType.Greed,    MoralType.Vicious, 65f, 70f, 3),
            ("Хальд",  SinType.Pride,    MoralType.Pious,   35f, 95f, 0),
            ("Хорь",   SinType.Greed,    MoralType.Vicious, 45f, 65f, 0),
            ("Ю",      SinType.Sloth,    MoralType.Neutral, 25f, 80f, 0),
            ("Лиска",  SinType.Greed,    MoralType.Neutral, 30f, 85f, 0),
            ("Гурт",   SinType.Sloth,    MoralType.Vicious, 20f, 85f, 0),
            ("Ждан",   SinType.Pride,    MoralType.Neutral, 30f, 80f, 0),
        };

        Console.WriteLine($"  {"кто",-8} {"грех",-9} {"умений",7} {"отказов до",11}"
                        + $" {"после",7} {"под приказом",10} {"в бою",10}  чаще всего");

        int silent = 0;

        foreach (var m in camp)
        {
            _skillsOnBallot = false;
            var (before, _) = OrderRun(modules, cfg, m.Sin, m.Moral, m.I, m.L, m.U,
                                       400, loot: 0, allyInDanger: false);

            _skillsOnBallot = true;
            var (after, _) = OrderRun(modules, cfg, m.Sin, m.Moral, m.I, m.L, m.U,
                                      400, loot: 0, allyInDanger: false);

            // Сколько раз победило именно умение, а не базовое действие.
            var spectra = new float[7];
            spectra[(int)m.Sin] = m.I;
            var probe = new SoulData("Воин", m.Moral, 1, spectra);
            var skills = new HashSet<ActionType>(
                SkillCatalog.For(m.Sin, m.I));

            int won = 0;
            var which = new Dictionary<ActionType, int>();

            for (int i = 0; i < 400; i++)
            {
                var r = new Random(7000 + i);
                var w = new Warrior
                {
                    Soul = new SoulData("Воин", m.Sin, m.Moral, 1, m.I),
                    Attack = 5f, Loyalty = m.L, Team = Team.Player,
                    Relationships = new RelationshipSystem(),
                };
                var ctx = new DecisionContext
                {
                    CurrentHP = 12f + (float)r.NextDouble() * 10f,
                    MaxHP = 30f,
                    NearbyEnemies = 1 + r.Next(3),
                    NearbyLoot = 0,
                    Fatigue = (float)r.NextDouble() * 0.6f,
                    UnpaidMissions = m.U,
                    RelationshipWithCommander = m.L,
                    AllyInDanger = false,
                    Surrounded = r.Next(4) == 0,
                    HasCommand = true,
                    CommandType = "FallBack",
                    CommandIsFallBack = true,
                };

                var d = Vote(modules, w, ctx, cfg, SquadStrategy.Balanced);
                if (!skills.Contains(d.Action)) continue;

                won++;
                which[d.Action] = which.TryGetValue(d.Action, out var c) ? c + 1 : 1;
            }

            _skillsOnBallot = false;

            string top = "—";
            int best = 0;
            foreach (var kv in which)
                if (kv.Value > best) { best = kv.Value; top = kv.Key.ToString(); }

            // Бой без приказа. Умения проверяются здесь, а не только
            // под приказом: под приказом Верность 65-95 перекрывает всё,
            // и нулевой результат сказал бы не «умения слабы», а «мы
            // смотрели туда, где решает не характер».
            _skillsOnBallot = true;
            int freeWon = 0;
            var freeWhich = new Dictionary<ActionType, int>();

            for (int i = 0; i < 400; i++)
            {
                var r = new Random(9000 + i);
                var w = new Warrior
                {
                    Soul = new SoulData("Воин", m.Sin, m.Moral, 1, m.I),
                    Attack = 5f, Loyalty = m.L, Team = Team.Player,
                    Relationships = new RelationshipSystem(),
                };
                var ctx = new DecisionContext
                {
                    CurrentHP = 8f + (float)r.NextDouble() * 16f,
                    MaxHP = 30f,
                    NearbyEnemies = 1 + r.Next(3),
                    NearbyAllies = r.Next(3),
                    NearbyLoot = 0,
                    Fatigue = (float)r.NextDouble(),
                    IsExhausted = r.Next(3) == 0,
                    UnpaidMissions = m.U,
                    AllyInDanger = false,
                    Surrounded = r.Next(4) == 0,
                    TargetBackExposed = r.Next(3) == 0,
                    DangerLevel = (float)r.NextDouble(),
                    HasCommand = false,
                };

                var d = Vote(modules, w, ctx, cfg, SquadStrategy.Balanced);
                if (!skills.Contains(d.Action)) continue;

                freeWon++;
                freeWhich[d.Action] = freeWhich.TryGetValue(d.Action, out var c2) ? c2 + 1 : 1;
            }
            _skillsOnBallot = false;

            string freeTop = "—";
            int freeBest = 0;
            foreach (var kv in freeWhich)
                if (kv.Value > freeBest) { freeBest = kv.Value; freeTop = kv.Key.ToString(); }

            int count = SkillCatalog.For(m.Sin, m.I).Count;
            if (count == 0) silent++;

            Console.WriteLine($"  {m.Name,-8} {m.Sin,-9} {count,7} {before * 100,10:F1}%"
                            + $" {after * 100,6:F1}% {won / 4.0,10:F1}% {freeWon / 4.0,10:F1}%"
                            + $"  {freeTop}");
        }

        Console.WriteLine($"\n  Воинов без единого умения: {silent} из 9 — у Жадности,");
        Console.WriteLine("  Гордыни и Зависти наборов не написано вовсе.");
        Console.WriteLine("  «Отказов до/после» — меняется ли послушание от одного факта,");
        Console.WriteLine("  что умения появились в бюллетене. Два следующих столбца — как");
        Console.WriteLine("  часто воин делает своё вместо базового действия: под приказом");
        Console.WriteLine("  и в бою, где приказа нет и решает только характер.");
    }

    /// <summary>
    /// Оболочки, прочитанные из тех же ассетов, что грузит игра.
    ///
    /// Своей таблицы тел у стенда нет намеренно. Прибор, который сам
    /// придумывает, что умеет оболочка, меряет себя, а не игру — этот
    /// урок проекту уже стоил целого документа по балансу.
    /// </summary>

    /// <summary>
    /// Папка Assets, найденная от того места, где лежит сам стенд.
    ///
    /// До 17 сентября оба загрузчика — конфига и оболочек — брали путь
    /// относительно **рабочей папки**: `../../Assets/...`. Из `Tools/bench`
    /// это верно, из корня проекта — нет. И тогда стенд молча пропускал
    /// два раздела: конфиг брался из значений по умолчанию в коде,
    /// а оболочки не мерились вовсе. При этом провалов он показывал ноль,
    /// и ноль этот читался как «чисто».
    ///
    /// Это ровно та ложь прибора, которую чинили 7 сентября («Стенд мерил
    /// не ту игру: конфиг брался из кода, а не из ассета») — починили
    /// тогда для одной папки запуска и не заметили, что она не одна.
    ///
    /// Ищем от каталога сборки вверх: он известен всегда, откуда бы
    /// стенд ни запустили.
    /// </summary>
    static string AssetsRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        for (int up = 0; up < 8 && dir != null; up++, dir = dir.Parent)
        {
            string guess = Path.Combine(dir.FullName, "Assets");
            if (Directory.Exists(Path.Combine(guess, "Resources")))
                return guess;
        }

        return null;
    }

    static List<ShellData> LoadShells()
    {
        var list = new List<ShellData>();
        string root = AssetsRoot();
        string dir = root == null ? "Shells"
                   : Path.Combine(root, "Resources", "Shells");

        if (!Directory.Exists(dir))
        {
            Console.WriteLine("  ПРОВАЛ: Resources/Shells не найден — оболочки "
                            + "не мерены вовсе, и ноль провалов здесь ничего "
                            + "не значит.");
            return list;
        }

        foreach (var path in Directory.GetFiles(dir, "*.asset").OrderBy(x => x))
        {
            var text = ReadAsset(path);
            var shell = ScriptableObject.CreateInstance<ShellData>();

            shell.shellName = Unescape(One(text, "shellName")).Trim('"');
            shell.type = (ShellType)(int)Num(text, "type");
            shell.baseHP = Num(text, "baseHP");
            shell.baseDefense = Num(text, "baseDefense");
            shell.baseAttack = Num(text, "baseAttack");
            shell.movementSpeed = Num(text, "movementSpeed");
            shell.canBeRevived = Num(text, "canBeRevived") > 0.5f;
            shell.wear = Num(text, "wear");
            shell.bindStrength = Num(text, "bindStrength");

            shell.spectrumBias = new float[SoulData.SpectrumCount];
            var block = Regex.Match(text, @"^  spectrumBias:\n((?:  - -?[\d.]+\n)+)",
                                    RegexOptions.Multiline);
            if (block.Success)
            {
                int i = 0;
                foreach (Match m in Regex.Matches(block.Groups[1].Value, @"-?[\d.]+"))
                {
                    if (i >= SoulData.SpectrumCount) break;
                    shell.spectrumBias[i++] = float.Parse(m.Value, CultureInfo.InvariantCulture);
                }
            }

            list.Add(shell);
        }

        return list;
    }

    static string One(string text, string key)
    {
        var m = Regex.Match(text, @"^  " + Regex.Escape(key) + @": (.*)$",
                            RegexOptions.Multiline);
        return m.Success ? m.Groups[1].Value.Trim() : "";
    }

    static float Num(string text, string key)
    {
        var v = One(text, key);
        return float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var f)
            ? f : 0f;
    }

    /// <summary>Unity пишет кириллицу в ассетах как \uXXXX.</summary>
    static string Unescape(string s)
        => Regex.Replace(s, @"\\u([0-9a-fA-F]{4})",
                         m => ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString());

    /// <summary>
    /// Выбор оболочки: значит ли он что-нибудь и не запирает ли игрока.
    ///
    /// Проверяются две разные вещи. Первая — что правило «оболочка требует
    /// воли» оставляет выход при любом качестве души: тупик здесь означал бы,
    /// что игрок собрал душу и не может её никуда деть. Ровно такой тупик
    /// уже стоил проекту вырезанной сцены побега.
    ///
    /// Вторая — что выбор вообще меняет воина. Экран, где четыре кнопки
    /// дают один результат, хуже отсутствия экрана: он обещает решение
    /// и не даёт его.
    /// </summary>
    static void ShellsCheck()
    {
        Console.WriteLine("\n=== ОБОЛОЧКИ: значит ли выбор ===");

        var shells = LoadShells();
        if (shells.Count == 0) return;

        int bad = 0;
        void Check(bool ok, string what)
        {
            if (!ok) { bad++; Console.WriteLine($"  ПРОВАЛ: {what}"); }
        }

        Console.WriteLine($"  {"оболочка",-10} {"тянет",6} {"Шок",6} {"Принятие",9}"
                        + $" {"Угасание",9} {"Раствор",8}");

        foreach (var sh in shells.OrderBy(x => x.bindStrength))
        {
            var row = new List<string>();
            foreach (SoulQuality q in Enum.GetValues(typeof(SoulQuality)))
                row.Add(ShellChoice.Allows(sh, q) ? "да" : "—");

            Console.WriteLine($"  {sh.shellName,-10} {sh.bindStrength,6:F2} {row[0],6}"
                            + $" {row[1],9} {row[2],9} {row[3],8}");
        }

        // Тупика быть не должно ни при одном качестве.
        foreach (SoulQuality q in Enum.GetValues(typeof(SoulQuality)))
        {
            int open = shells.Count(sh => ShellChoice.Allows(sh, q));
            Check(open > 0, $"{q}: не осталось ни одной оболочки — душу некуда деть");
        }

        // Отказ обязан быть объяснён, и объяснён без цифр.
        foreach (var sh in shells)
            foreach (SoulQuality q in Enum.GetValues(typeof(SoulQuality)))
            {
                if (ShellChoice.Allows(sh, q)) continue;
                string why = ShellChoice.Refusal(sh, q);
                Check(!string.IsNullOrEmpty(why), $"{sh.shellName}/{q}: отказ без объяснения");
                Check(!why.Any(char.IsDigit), $"{sh.shellName}/{q}: в отказе цифры");
            }

        // --- меняет ли тело душу ---
        //
        // Смотрим ту шкалу, которую тело тянет сильнее всего, а не
        // доминирующий грех: доминирующий может быть тем, до которого
        // этой оболочке нет дела, и тогда таблица показала бы «ничего
        // не изменилось» там, где изменилось многое.
        Console.WriteLine("\n  --- что тело делает с душой ---");
        Console.WriteLine($"  {"оболочка",-10} {"тянет за",-14} {"было",6} {"стало",7}"
                        + $" {"после второго",14}");

        var spectra = new float[SoulData.SpectrumCount];
        spectra[(int)SinType.Wrath] = 55f;
        spectra[(int)SinType.Greed] = 30f;
        var soul = new SoulData("Проба", MoralType.Neutral, 1, spectra);

        var outcomes = new HashSet<string>();
        int drifted = 0;

        foreach (var sh in shells.OrderBy(x => x.type))
        {
            bool binds = sh.bindStrength > 0f;

            // Самая громкая шкала этого тела.
            SinType pulled = SinType.Greed;
            float loudest = 0f;
            for (int i = 0; i < SoulData.SpectrumCount; i++)
            {
                float v = Math.Abs(sh.GetBias((SinType)i));
                if (v > loudest) { loudest = v; pulled = (SinType)i; }
            }

            var once = ShellChoice.Preview(soul, sh);
            var twice = ShellChoice.Preview(once, sh);

            // Итог целиком, по всем семи шкалам: две оболочки не имеют
            // права дать одну и ту же душу.
            var all = new System.Text.StringBuilder();
            for (int i = 0; i < SoulData.SpectrumCount; i++)
                all.Append(once.Get((SinType)i).ToString("F1")).Append(';');
            if (binds) outcomes.Add(all.ToString());

            // Дрейф необратим: второе связывание уводит дальше первого.
            if (binds && Math.Abs(twice.Get(pulled) - once.Get(pulled)) > 0.01f)
                drifted++;

            Console.WriteLine($"  {sh.shellName,-10} {SoulData.GetSinName(pulled),-14}"
                            + $" {soul.Get(pulled),6:F1} {once.Get(pulled),7:F1}"
                            + $" {twice.Get(pulled),14:F1}");
        }

        // Считаем по тем, в кого вселяют. Живое тело (bindStrength 0)
        // оболочкой не является: в него не вселяют, его не поднимают,
        // и тянуть душу ему нечем — три числа в Living.asset согласованы
        // между собой нарочно.
        //
        // До 17 сентября обе проверки считали строки таблицы целиком,
        // и пятая оболочка, заведённая 14 сентября, ломала их обе.
        // Провал висел в стенде непрочитанным: стенд печатает, а не
        // роняет, и его читают, только когда ищут что-то другое.
        int bindable = shells.Count(x => x.bindStrength > 0f);

        Check(outcomes.Count == bindable,
            "разные оболочки дают разный итог — иначе выбор ничего не значит");

        Check(drifted == bindable,
            "второе связывание уводит душу дальше — дрейф необратим "
          + "у тел, в которые вселяют");

        // И обратное правило, которого не было: в кого не вселяют,
        // тот и душу не тянет. Иначе тяга висела бы числом, которое
        // не применяется никогда, — «написано, до игры не доведено»
        // в чистом виде.
        foreach (var sh in shells.Where(x => x.bindStrength <= 0f))
        {
            bool quiet = true;
            for (int i = 0; i < SoulData.SpectrumCount; i++)
                if (Math.Abs(sh.GetBias((SinType)i)) > 0.01f) quiet = false;

            Check(quiet, $"{sh.shellName}: в это тело не вселяют "
                       + "(bindStrength 0), а тяга у него задана — "
                       + "число, которое не применится никогда");
        }

        Console.WriteLine(bad == 0 ? "\n  все проверки прошли" : $"\n  ПРОВАЛОВ: {bad}");
    }

    /// <summary>Сколько строк таблицы миссий сходится при этом конфиге.</summary>
    static int MissionsMatched(AOSConfig cfg)
    {
        var table = new (SinType sin, MoralType moral, MissionAction want)[]
        {
            (SinType.Wrath, MoralType.Vicious, MissionAction.KillEveryone),
            (SinType.Wrath, MoralType.Neutral, MissionAction.KillTraveler),
            (SinType.Wrath, MoralType.Pious,   MissionAction.KillTraveler),
            (SinType.Pride, MoralType.Vicious, MissionAction.DestroyAltar),
            (SinType.Pride, MoralType.Neutral, MissionAction.SanctifyAltar),
            (SinType.Pride, MoralType.Pious,   MissionAction.SanctifyAltar),
            (SinType.Greed, MoralType.Vicious, MissionAction.TaxVillage),
            (SinType.Greed, MoralType.Neutral, MissionAction.TaxVillage),
            (SinType.Greed, MoralType.Pious,   MissionAction.TaxVillage),
            (SinType.Sloth, MoralType.Vicious, MissionAction.IgnoreVillage),
            (SinType.Sloth, MoralType.Neutral, MissionAction.IgnoreVillage),
            (SinType.Sloth, MoralType.Pious,   MissionAction.IgnoreVillage),
            (SinType.Envy,  MoralType.Vicious, MissionAction.EnslaveVillage),
            (SinType.Envy,  MoralType.Neutral, MissionAction.EnslaveVillage),
            (SinType.Envy,  MoralType.Pious,   MissionAction.HelpVillage),
        };

        var available = new[]
        {
            MissionAction.KillEveryone, MissionAction.KillTraveler,
            MissionAction.DestroyAltar, MissionAction.SanctifyAltar,
            MissionAction.TaxVillage,   MissionAction.IgnoreVillage,
            MissionAction.EnslaveVillage, MissionAction.HelpVillage
        };

        var modules = Modules();
        int hit = 0;

        foreach (var row in table)
        {
            var spectra = new float[7];
            spectra[(int)row.sin] = 80f;
            var w = new Warrior { Soul = new SoulData("К", row.moral, 2, spectra), Loyalty = 50f };

            var ctx = new MissionContext
            {
                HasAltar = true, IsVillageIntact = true, HasInnocentVictims = true,
                RecentMemories = new List<MemoryRecord>(),
                CarriedItems = new List<InventoryItem>()
            };

            var scores = new Dictionary<MissionAction, float>();
            foreach (var a in available) scores[a] = 0f;

            var soul = Soul.FromWarrior(w);
            foreach (var m in modules)
            {
                if (!(m is IMissionModule mm)) continue;
                foreach (var a in available) scores[a] += mm.EvaluateMission(soul, ctx, a);
            }

            if (scores.OrderByDescending(kv => kv.Value).First().Key == row.want) hit++;
        }

        return hit;
    }

    /// <summary>
    /// Мораль отдельно от греха: тот же грех, та же сила, та же верность,
    /// меняется только мораль. Если разницы нет — мораль не участвует,
    /// и «воины уникальны» держится на одном грехе.
    /// </summary>
    static void MoralityCheck(AOSConfig cfg)
    {
        Console.WriteLine("\n=== МОРАЛЬ: различает ли она воинов сама по себе ===");

        var modules = Modules();

        Console.WriteLine($"  {"грех",-10} {"Vicious",9} {"Neutral",9} {"Pious",9}"
                        + $" {"разброс",9}");

        var spreads = new List<double>();

        foreach (SinType sin in new[] { SinType.Pride, SinType.Wrath, SinType.Greed,
                                        SinType.Sloth, SinType.Envy })
        {
            var r = new List<double>();

            foreach (MoralType moral in new[] { MoralType.Vicious, MoralType.Neutral,
                                                MoralType.Pious })
            {
                var (rate, _) = OrderRun(modules, cfg, sin, moral, 60f, 80f, 0, 400,
                                         loot: 0, allyInDanger: false);
                r.Add(rate);
            }

            double spread = r.Max() - r.Min();
            spreads.Add(spread);

            Console.WriteLine($"  {sin,-10} {r[0] * 100,8:F1}% {r[1] * 100,8:F1}%"
                            + $" {r[2] * 100,8:F1}% {spread * 100,8:F0}п.п.");
        }

        Console.WriteLine($"\n  средний разброс по морали: {spreads.Average() * 100:F0} п.п.");
        Console.WriteLine(spreads.Average() >= 0.15
            ? "  Мораль участвует: при одном грехе она меняет поведение заметно."
            : "  Мораль почти не участвует — уникальность держится на грехе.");
    }

    /// <summary>
    /// Чувствительность шкал: меняет ли воина разница в одну единицу.
    ///
    /// Замысел прямой: «в идеале разница в 1 единицу где угодно заметно
    /// меняет воина». Это проверяемо. Шагаем по шкале по единице и смотрим,
    /// как часто соседние значения дают разное решение.
    ///
    /// Меряем в одинаковых положениях — иначе мерили бы шум обстановки,
    /// а не чувствительность шкалы. Разное решение при одном и том же
    /// положении и разнице в единицу — это и есть «единица что-то значит».
    ///
    /// Мёртвая зона — участок, где ни один шаг ничего не меняет. Её видно
    /// сразу: там, где голос упёрся в потолок, шкала перестаёт быть шкалой.
    /// </summary>
    /// <summary>
    /// Особенности (AOS.Traits, 26.11). Автор: генератор выдавал «пустых» воинов — с одним грехом, —
    /// «что абсолютно противоречит AOS и идее игры». Три вопроса: есть ли пустые (на карте «Перетягивания»
    /// жителей больше, чем примет); меняет ли каждая особенность решение (иначе это декоративное обещание,
    /// 69-PLAN Э1.07); у каждого ли греха и добродетели есть свои.
    /// </summary>
    // A deterministic production-linked regression gate, independent of balance sweeps.
    static int TraitSpectrumChecks()
    {
        int bad = 0, checks = 0;
        void Check(bool ok, string what)
        {
            checks++;
            if (!ok) { bad++; Console.WriteLine($"  FAIL: {what}"); }
        }

        // 0. Знаки двух спектров независимы; ноль не даёт греховных особенностей.
        var signedSoul = new SoulData("Знаки", SinType.Wrath, MoralType.Neutral, 1, 80f);
        signedSoul.Set(SinType.Greed, -60f);
        var signed = TraitSoul.Of(signedSoul, ShellType.Ghost);
        Check(signed.Is(SinType.Wrath) && !signed.Has(SinType.Greed),
              "щедрость ошибочно считается вторичной жадностью");
        Check(!Traits.Fitting(signed).Exists(t => t.Name == "Падок на добро"),
              "щедрая душа получает особенность жадности");

        signedSoul.Set(SinType.Wrath, -80f);
        signedSoul.Set(SinType.Greed, 60f);
        signed = TraitSoul.Of(signedSoul, ShellType.Ghost);
        Check(signed.Virtue && !signed.Is(SinType.Wrath) && signed.Has(SinType.Greed),
              "главная добродетель скрывает настоящий вторичный грех");
        Check(Traits.Fitting(signed).Exists(t => t.Name == "Падок на добро"),
              "вторичная жадность не учитывается при подборе особенностей");

        signedSoul.Set(SinType.Greed, 0f);
        signed = TraitSoul.Of(signedSoul, ShellType.Ghost);
        Check(!signed.Has(signed.Second), "нулевой второй спектр считается грехом");
        signedSoul.Set(SinType.Wrath, 0f);
        signed = TraitSoul.Of(signedSoul, ShellType.Ghost);
        Check(!Enum.GetValues(typeof(SinType)).Cast<SinType>().Any(signed.Has),
              "нулевая душа имеет вымышленный грех");
        var sketchSigns = TraitSoul.Of(new Sketch { Sin = SinType.Wrath, Second = SinType.Greed, Strength = 80f });
        Check(sketchSigns.Is(SinType.Wrath) && sketchSigns.Has(SinType.Greed),
              "генератор положительных грехов потерял вторичный грех");

        // Exhaust every ordered pair of distinct axes and both independent signs.
        foreach (SinType primary in Enum.GetValues(typeof(SinType)))
        foreach (SinType secondary in Enum.GetValues(typeof(SinType)))
        {
            if (primary == secondary) continue;
            foreach (int p in new[] { -1, 1 })
            foreach (int q in new[] { -1, 0, 1 })
            {
                var soul = new SoulData("Matrix", primary, MoralType.Neutral, 1, p * 80f);
                soul.Set(secondary, q * 60f);
                var t = TraitSoul.Of(soul, ShellType.Ghost);
                Check(t.Is(primary) == (p > 0) && t.Has(primary) == (p > 0)
                      && t.Has(secondary) == (q > 0)
                      && !Enum.GetValues(typeof(SinType)).Cast<SinType>()
                          .Any(axis => axis != primary && axis != secondary && t.Has(axis)),
                      $"spectrum matrix {primary}:{p}, {secondary}:{q}");
            }
        }
        // Exercise the same preview -> binder -> description chain with the
        // checked-in shell asset values, rather than just manufactured after-states.
        var previewShells = LoadShells();
        Check(previewShells.Any(sh => sh.bindStrength > 0f &&
                    sh.spectrumBias.Any(v => Math.Abs(v) > 0f)),
              "binding preview asset matrix contains a real drifting shell");
        Check(previewShells.Any(sh => sh.bindStrength <= 0f),
              "binding preview asset matrix contains a non-drifting shell");
        foreach (var sh in previewShells)
        {
            var inputs = new[]
            {
                new float[SoulData.SpectrumCount],
                new[] { 80f, -60f, 40f, -30f, 20f, -10f, 5f },
                Enumerable.Range(0, SoulData.SpectrumCount)
                    .Select(i => sh.GetBias((SinType)i) < 0f ? -100f : 100f).ToArray()
            };
            for (int n = 0; n < inputs.Length; n++)
            {
                var original = new SoulData("Asset preview", MoralType.Neutral, 1, inputs[n]);
                var initial = original.CopySpectra();
                var bound = new SoulData(original);
                for (int pass = 1; pass <= 2; pass++)
                {
                    var prior = bound.CopySpectra();
                    var predicted = ShellChoice.Preview(bound, sh);
                    string forecast = ShellChoice.DescribePreview(bound, predicted);
                    string label = $"shell {sh.type}, input {n}, binding {pass}";
                    Check(bound.CopySpectra().SequenceEqual(prior),
                          label + ": preview and description must not modify the soul");
                    ShellBinder.Bind(bound, sh);
                    var actual = bound.CopySpectra();
                    Check(predicted != null && predicted.CopySpectra().SequenceEqual(actual),
                          label + ": all seven predicted spectra equal the real binding");
                    var changes = Enumerable.Range(0, SoulData.SpectrumCount)
                        .Select(i => (axis: (SinType)i, delta: actual[i] - prior[i]))
                        .OrderByDescending(x => Math.Abs(x.delta)).ToArray();
                    var strongest = changes[0];
                    bool unchanged = strongest.delta == 0f;
                    string expectedDirection = strongest.delta > 0f
                        ? SoulData.GetSinName(strongest.axis) : SoulData.GetVirtueName(strongest.axis);
                    Check(unchanged
                            ? forecast.Contains("Оболочка не меняет склонности души.")
                            : !forecast.Contains("не меняет") && forecast.Contains(expectedDirection),
                          label + ": text reports the actual signed drift, including saturation");
                    string expectedDominant = bound.SinIntensity == 0f
                        ? "Выраженной склонности не останется."
                        : $"Главная склонность после связывания: {(bound.SinIntensity > 0f
                            ? SoulData.GetSinName(bound.Sin) : SoulData.GetVirtueName(bound.Sin))}.";
                    Check(forecast.Contains(expectedDominant),
                          label + ": text reports the actual resulting dominant pole");
                }
                Check(original.CopySpectra().SequenceEqual(initial),
                      $"shell {sh.type}, input {n}: independent binding leaves original unchanged");
            }
        }

        // Binding prediction must report an actual change even if the dominant axis stays.
        var before = new SoulData("Preview", SinType.Greed, MoralType.Neutral, 1, 80f);
        var after = new SoulData(before);
        after.Set(SinType.Greed, 74f);
        string prediction = ShellChoice.DescribePreview(before, after);
        Check(prediction.Contains("Щедрость") && prediction.Contains("Жадность") &&
              !prediction.Contains("не меняет") && before.Get(SinType.Greed) == 80f,
              "binding weakens greed without changing dominant axis; preview is honest and read-only");

        after = new SoulData(before);
        after.Set(SinType.Wrath, -12f);
        prediction = ShellChoice.DescribePreview(before, after);
        Check(prediction.Contains("Терпение") && prediction.Contains("Жадность"),
              "binding describes changed secondary spectrum");

        before.Set(SinType.Greed, 4f);
        after = new SoulData(before);
        after.Set(SinType.Greed, -4f);
        prediction = ShellChoice.DescribePreview(before, after);
        Check(prediction.Contains("Щедрость") && !prediction.Contains("Жадность"),
              "same-axis sign crossing is described as virtue");

        before.Set(SinType.Greed, -80f);
        after = new SoulData(before);
        Check(ShellChoice.DescribePreview(before, after).Contains("не меняет") &&
              ShellChoice.DescribePreview(before, after).Contains("Щедрость"),
              "unchanged virtue is not named a sin");
        after.Set(SinType.Greed, 0f);
        Check(ShellChoice.DescribePreview(before, after).Contains("Выраженной склонности не останется."),
              "zero result is not given an invented dominant inclination");

        after.Set(SinType.Wrath, -90f);
        Check(ShellChoice.DescribePreview(before, after).Contains("Терпение"),
              "changed dominant axis uses its actual pole");
        Check(ShellChoice.DescribePreview(null, after) == "" &&
              ShellChoice.DescribePreview(before, null) == "", "missing preview has no forecast");

        string catalog = null;
        for (var up = new DirectoryInfo(AppContext.BaseDirectory); up != null; up = up.Parent)
        {
            string path = Path.Combine(up.FullName, "Assets", "Resources", "Lang", "en.txt");
            if (File.Exists(path)) { catalog = File.ReadAllText(path); break; }
        }
        Check(catalog != null, "binding forecast translation catalog is available");
        if (catalog != null)
        {
            try
            {
                Loc.Use("en", catalog);
                after = new SoulData(before);
                after.Set(SinType.Greed, -70f);
                prediction = ShellChoice.DescribePreview(before, after);
                Check(prediction.Contains("Greed") && prediction.Contains("Generosity") &&
                      !new Regex("[А-Яа-яЁё]").IsMatch(prediction),
                      "English forecast translates direction and actual dominant virtue");
                Check(!new Regex("[А-Яа-яЁё]").IsMatch(ShellChoice.DescribePreview(before, before)),
                      "English unchanged forecast is translated");
                after.Set(SinType.Greed, 0f);
                Check(!new Regex("[А-Яа-яЁё]").IsMatch(ShellChoice.DescribePreview(before, after)),
                      "English neutral result is translated");
            }
            finally { Loc.Use(Loc.Source, null); }
        }

        Console.WriteLine($"Trait spectrum checks: {checks - bad}/{checks} PASS");
        return bad;
    }

    static void TraitsCheck(AOSConfig cfg)
    {
        Console.WriteLine("\n=== ОСОБЕННОСТИ: пустых нет, каждая меняет решение ===");
        int bad = 0;
        void Check(bool ok, string what) { if (!ok) { bad++; Console.WriteLine($"  ПРОВАЛ: {what}"); } }

        bad += TraitSpectrumChecks();

        // 1. Карта, где людей больше, чем примет: 8 очагов по 12 жителей, все происхождения.
        int people = 0, noTrait = 0, noLines = 0, noNick = 0, two = 0;
        var seen = new Dictionary<string, int>();
        for (int map = 0; map < 20; map++)
        {
            var present = new List<string>();
            for (int i = 0; i < 96; i++)
            {
                var k = WarriorGenerator.Make(map * 1000 + i, (SoulOrigin)(i % 4), present);
                present.Add(k.Name);
                people++;
                var mine = k.Seed?.NarrativePerks?.FindAll(p => Traits.Find(p.PerkName) != null) ?? new List<NarrativePerk>();
                if (mine.Count == 0) noTrait++;
                if (mine.Count >= 2) two++;
                if (string.IsNullOrEmpty(k.Why)) noLines++;
                if (string.IsNullOrEmpty(k.Nickname)) noNick++;
                foreach (var p in mine) seen[p.PerkName] = seen.GetValueOrDefault(p.PerkName) + 1;
            }
        }
        Console.WriteLine($"  людей {people}: без особенностей {noTrait}, с двумя {two * 100f / people:F0}%, "
                        + $"без строк привычки {noLines}, без прозвища {noNick * 100f / people:F0}% (прозвища кончаются — это можно)");
        Check(noTrait == 0, $"пустые воины: {noTrait} без единой особенности");
        Check(noLines == 0, $"воины без строк привычки: {noLines}");
        foreach (var t in Traits.All)
            Check(seen.ContainsKey(t.Name), $"особенность «{t.Name}» генератор не выдаёт никому");

        // 2. Каждая особенность меняет решение: одни и те же души и положения — с ней и без неё.
        var modules = Modules();
        var r = new Random(4242);
        // Сколько людей носит каждую: одна на всех — снова однообразие, только другое.
        Console.WriteLine("\n  раздача (из " + people + "): " + string.Join(", ",
            seen.OrderByDescending(x => x.Value).Select(x => $"{x.Key} {x.Value * 100f / people:F0}%")));
        int top = seen.Count > 0 ? seen.Values.Max() : 0;
        Check(top * 100f / people <= 20f, $"одна особенность у {top * 100f / people:F0}% людей — больше пятой части");

        // Могла ли особенность здесь что-то решить: её положение, и она тянет к действию, которое пока
        // не победило, или отталкивает от победившего. Где душа и так поступает по особенности, мерить
        // нечего — там она ничего не меняет и не должна.
        bool Matters(Trait t, DecisionContext c, ActionType before)
        {
            var cand = Candidates(c);
            return t.Votes.Any(v => v.When(c) && cand.ContainsKey(v.Action)
                                    && (v.Bonus > 0f ? before != v.Action : before == v.Action));
        }

        // Положение для особенности: обычное случайное, плюс признаки, которых MakeContext не ставит.
        (Warrior w, DecisionContext c, bool crypt) Situation(Random rnd)
        {
            var w = new Warrior { Soul = MakeSoul(rnd, "В"), Loyalty = (float)(rnd.NextDouble() * 100) };
            var c = MakeContext(rnd, w, rnd.NextDouble() < 0.5);
            c.EnemyIsHunter = c.NearbyEnemies > 0 && rnd.NextDouble() < 0.3;
            c.EnemyIsUndead = c.NearbyEnemies > 0 && rnd.NextDouble() < 0.3;
            c.AllyDamagedRecently = c.NearbyAllies > 0 && rnd.NextDouble() < 0.3;
            c.LastAlive = c.NearbyAllies == 0 && c.NearbyEnemies > 0;
            if (c.HasCommand)
            {
                c.CommandVolume = (float)(0.3 + rnd.NextDouble() * 0.7);
                if (rnd.NextDouble() < 0.3) c.CommandType = rnd.NextDouble() < 0.5 ? "Hold" : "Defend";
                c.CommandLeavesFight = c.IsEngaged && rnd.NextDouble() < 0.4;
                c.CommandRepeated = rnd.NextDouble() < 0.3;
                c.CommandNagged = c.CommandRepeated && rnd.NextDouble() < 0.4;
            }
            w.UnpaidMissions = c.UnpaidMissions;
            return (w, c, rnd.NextDouble() < 0.3);
        }

        // Подбор силы: как часто особенность меняет поступок в своём положении при силе ×k.
        if (Environment.GetEnvironmentVariable("SINBINDER_TRAIT_TUNE") == "1")
        {
            Console.WriteLine($"\n  подбор силы — «там меняет» при ×1 / ×1,5 / ×2 / ×3 / ×4");
            foreach (var t in Traits.All)
            {
                var one = new List<NarrativePerk> { new NarrativePerk { PerkName = t.Name } };
                var row = new List<string>();
                foreach (float k in new[] { 1f, 1.5f, 2f, 3f, 4f })
                {
                    var rt = new Random(4242);
                    int fired = 0, changed = 0;
                    _traitScale = k;
                    for (int i = 0; i < 1500; i++)
                    {
                        var (w, c, crypt) = Situation(rt);
                        Traits.PlaceHas = tag => crypt && tag == "Crypt";
                        var before = Vote(modules, w, c, cfg, SquadStrategy.Balanced).Action;
                        if (!Matters(t, c, before)) continue;
                        fired++;
                        if (before != Vote(modules, w, c, cfg, SquadStrategy.Balanced, one).Action) changed++;
                    }
                    row.Add($"{changed * 100f / Math.Max(fired, 1),3:F0}%");
                }
                _traitScale = 1f;
                Console.WriteLine($"  {t.Name,-20} {string.Join("  ", row)}");
            }
            Traits.PlaceHas = null;
        }

        Console.WriteLine($"\n  {"особенность",-20} {"срабатывает",12} {"там меняет",11}  куда");
        foreach (var t in Traits.All)
        {
            int changed = 0, n = 0, fired = 0;
            var towards = new Dictionary<ActionType, int>();
            var one = new List<NarrativePerk> { new NarrativePerk { PerkName = t.Name } };
            for (int i = 0; i < 1500; i++)
            {
                var (w, c, crypt) = Situation(r);
                Traits.PlaceHas = tag => crypt && tag == "Crypt";

                n++;
                var plain = Vote(modules, w, c, cfg, SquadStrategy.Balanced);
                if (!Matters(t, c, plain.Action)) continue;   // не его положение — или душа и так поступает по нему
                fired++;
                var with = Vote(modules, w, c, cfg, SquadStrategy.Balanced, one);
                if (plain.Action != with.Action)
                {
                    changed++;
                    towards[with.Action] = towards.GetValueOrDefault(with.Action) + 1;
                }
            }
            Traits.PlaceHas = null;
            string where = string.Join(", ", towards.OrderByDescending(x => x.Value).Take(2)
                                                    .Select(x => $"{x.Key} {x.Value * 100f / Math.Max(changed, 1):F0}%"));
            float there = changed * 100f / Math.Max(fired, 1);
            Console.WriteLine($"  {t.Name,-20} {fired * 100f / n,11:F0}% {there,10:F0}%  {where}");
            Check(changed > 0, $"«{t.Name}» не меняет ни одного решения — декоративная");
            // В своём положении особенность обязана быть заметна игроку, но не отменять душу.
            // «Своё положение» — где особенность может что-то решить (Matters), а не просто где её условие верно.
            Check(there >= 25f, $"«{t.Name}» в своём положении меняет {there:F0}% решений — игрок её не заметит");
            Check(there <= 75f, $"«{t.Name}» в своём положении меняет {there:F0}% — это уже не душа, а правило");
        }

        // 3. Симметрия: у каждого греха и каждой добродетели — не меньше двух своих.
        Console.WriteLine();
        foreach (SinType sin in Enum.GetValues(typeof(SinType)))
            foreach (bool virtue in new[] { false, true })
            {
                var s = new TraitSoul { Sin = sin, Second = sin == SinType.Greed ? SinType.Pride : SinType.Greed,
                                        Virtue = virtue, SecondIsVice = !virtue, Moral = virtue ? MoralType.Pious : MoralType.Neutral,
                                        Trade = Trade.Hunter, Shell = ShellType.Ghost };
                int fits = Traits.Fitting(s).Count;
                string label = (virtue ? "добродетель " : "") + sin;
                if (fits < 2) Check(false, $"{label}: подходит особенностей {fits} — меньше двух");
            }

        // 4. Двое одного греха — решают ли теперь по-разному.
        int pairs = 0, differPlain = 0, differWith = 0;
        var rr = new Random(77);
        for (int i = 0; i < 400; i++)
        {
            var a = WarriorGenerator.Make(5000 + i * 2, SoulOrigin.Pact, new List<string>());
            var b = WarriorGenerator.Make(5001 + i * 2, SoulOrigin.Pact, new List<string>());
            if (a.Sin != b.Sin) continue;
            pairs++;
            var spectra = new float[7]; spectra[(int)a.Sin] = 60f;
            var wa = new Warrior { Soul = new SoulData("А", MoralType.Neutral, 1, spectra), Loyalty = 60f };
            var wb = new Warrior { Soul = new SoulData("Б", MoralType.Neutral, 1, (float[])spectra.Clone()), Loyalty = 60f };
            for (int j = 0; j < 20; j++)
            {
                var c = MakeContext(rr, wa, rr.NextDouble() < 0.5);
                c.EnemyIsHunter = c.NearbyEnemies > 0 && rr.NextDouble() < 0.3;
                c.AllyDamagedRecently = c.NearbyAllies > 0 && rr.NextDouble() < 0.3;
                if (Vote(modules, wa, c, cfg, SquadStrategy.Balanced).Action != Vote(modules, wb, c, cfg, SquadStrategy.Balanced).Action) differPlain++;
                if (Vote(modules, wa, c, cfg, SquadStrategy.Balanced, a.Seed.NarrativePerks).Action
                    != Vote(modules, wb, c, cfg, SquadStrategy.Balanced, b.Seed.NarrativePerks).Action) differWith++;
            }
        }
        Console.WriteLine($"  двое одного греха с одной силой, {pairs} пар × 20 положений: решают по-разному "
                        + $"{differPlain * 100f / Math.Max(pairs * 20, 1):F1}% без особенностей → {differWith * 100f / Math.Max(pairs * 20, 1):F1}% с ними");
        Check(differWith > differPlain, "особенности не делают одногрешных разными");

        // 5. Честное объяснение (69-PLAN, требование 2): отказ, который держится на особенности, называет её —
        //    тем же порядком, что BehaviourResolver.Weigh: причины положения, пара, особенность, голос.
        //    Слова причины — из PhraseGenerator игры.
        var none = new List<NarrativePerk>();
        var probe = new Dictionary<ActionType, float> { { ActionType.ObeyCommand, 0f }, { ActionType.Idle, 0f } };
        var probeCtx = new DecisionContext { HasCommand = true, CommandVolume = 1f };
        Traits.Apply(probe, new List<NarrativePerk> { new NarrativePerk { PerkName = "Клятва" } }, probeCtx, "Клятва");
        Check(probe[ActionType.ObeyCommand] == 0f, "приглушённая особенность всё равно голосует (Traits.Apply, muted)");

        var witness = new List<TraitContribution>();
        var oath = new List<NarrativePerk> { new NarrativePerk { PerkName = "Клятва" } };
        var plainScores = new Dictionary<ActionType, float>(probe);
        var observedScores = new Dictionary<ActionType, float>(probe);
        Traits.Apply(plainScores, oath, probeCtx);
        Traits.Apply(observedScores, oath, probeCtx, null, witness);
        Check(plainScores[ActionType.ObeyCommand] == observedScores[ActionType.ObeyCommand] &&
              plainScores[ActionType.Idle] == observedScores[ActionType.Idle] &&
              witness.Count == 1 && witness[0].Name == "Клятва" &&
              witness[0].Action == ActionType.ObeyCommand && witness[0].Delta == 60f,
            "trait witness records exact applied contribution without changing scores");
        witness.Clear();
        Traits.Apply(probe, oath, probeCtx, "Клятва", witness);
        Check(witness.Count == 0, "silenced trait leaves no contribution receipt");
        Traits.Apply(new Dictionary<ActionType, float> { { ActionType.Idle, 0f } }, oath, probeCtx, null, witness);
        Check(witness.Count == 0, "unavailable action leaves no contribution receipt");
        Traits.Apply(probe, oath, new DecisionContext { HasCommand = false }, null, witness);
        Check(witness.Count == 0, "unmet trait condition leaves no contribution receipt");
        var nag = new List<NarrativePerk> { new NarrativePerk { PerkName = "Не терпит окрика" } };
        Traits.Apply(probe, nag, new DecisionContext { HasCommand = true, CommandNagged = true }, null, witness);
        Check(witness.Count == 1 && witness[0].Delta == -25f &&
              witness[0].Action == ActionType.ObeyCommand, "negative contribution retains its actual sign");

        var cancelling = new List<TraitContribution> {
            new TraitContribution("Клятва", ActionType.ObeyCommand, 60f),
            new TraitContribution("Клятва", ActionType.ObeyCommand, -60f),
            new TraitContribution("Не терпит окрика", ActionType.ObeyCommand, -25f),
            new TraitContribution("irrelevant", ActionType.Loot, 100f)
        };
        Check(Traits.TryStrongestContribution(cancelling, ActionType.Idle, ActionType.Attack, true, out var strongest) &&
              strongest.Name == "Не терпит окрика" && strongest.Delta == -25f,
            "cancelled and irrelevant trait contributions cannot overshadow the real net");
        Check(!Traits.TryStrongestContribution(cancelling, ActionType.Idle, ActionType.Attack, false, out _),
            "order-only contributions do not leak into autonomous decision");
        Check(!Traits.TryStrongestContribution(cancelling.GetRange(0, 2), ActionType.Idle, ActionType.ObeyCommand, true, out _),
            "zero net has no influence line");

        int balks = 0, byTrait = 0, wasVoice = 0, wrongWords = 0, fake = 0;
        var namedBy = new Dictionary<string, int>();
        var rh = new Random(9090);
        for (int i = 0; i < 12000; i++)
        {
            var (w, c, crypt) = Situation(rh);
            if (!c.HasCommand) continue;
            Traits.PlaceHas = tag => crypt && tag == "Crypt";
            var t = Traits.All[rh.Next(Traits.All.Length)];
            var mine = new List<NarrativePerk> { new NarrativePerk { PerkName = t.Name } };

            bool ObeysWith(DecisionContext x, List<NarrativePerk> perks)
            {
                var v = Vote(modules, w, x, cfg, SquadStrategy.Balanced, perks);
                return !v.Hesitated && x.SatisfiedBy(v.Action);
            }

            var o = Vote(modules, w, c, cfg, SquadStrategy.Balanced, mine);
            if (!o.Hesitated && c.SatisfiedBy(o.Action)) continue;
            balks++;

            var d = new Decision { Action = o.Action, TopModule = o.Module, TopContender = o.Leader,
                                   Hesitated = o.Hesitated, RefusedCommand = !o.Hesitated, Weighed = true };
            d.Decisive = Counterfactual.Decisive(c, x => ObeysWith(x, mine));
            if (d.Decisive == Counterfactual.Factor.None
                && Counterfactual.DecisivePair(c, x => ObeysWith(x, mine), out var f1, out var f2))
            { d.Decisive = f1; d.DecisiveAlso = f2; }
            if (d.Decisive != Counterfactual.Factor.None) continue;

            d.DecisiveTrait = Traits.Decisive(new MemorySeed { NarrativePerks = mine },
                                              name => ObeysWith(c, mine.FindAll(p => p.PerkName != name)));
            if (d.DecisiveTrait == null) continue;

            byTrait++;
            namedBy[d.DecisiveTrait] = namedBy.GetValueOrDefault(d.DecisiveTrait) + 1;
            // Названа — значит, без неё он послушался бы, а с ней нет.
            if (!ObeysWith(c, none) || ObeysWith(c, mine)) fake++;
            // Прежде здесь назывался бы голос души.
            if (Counterfactual.DecisiveVoice(Counterfactual.Voices(w.Soul.Sin),
                    id => { var v = Vote(modules.Where(m => m.ModuleID != id).ToList(), w, c, cfg, SquadStrategy.Balanced, mine);
                            return !v.Hesitated && c.SatisfiedBy(v.Action); }) != null) wasVoice++;
            string reason = PhraseGenerator.Reason(w, c, d);
            if (!reason.Contains(Traits.Reason(d.DecisiveTrait).Split(' ')[0])) wrongWords++;
        }
        Traits.PlaceHas = null;
        Console.WriteLine($"\n  объяснение: неисполненных приказов {balks}, решила особенность {byTrait} "
                        + $"({byTrait * 100f / Math.Max(balks, 1):F0}%); прежде в {wasVoice} из них назывался голос души");
        Console.WriteLine("  названы: " + string.Join(", ", namedBy.OrderByDescending(x => x.Value).Select(x => $"{x.Key} {x.Value}")));
        Check(byTrait > 0, "особенность не названа ни разу — объяснение её не видит");
        Check(fake == 0, $"названа особенность, без которой исход тот же: {fake}");
        Check(wrongWords == 0, $"причина звучит не словами особенности: {wrongWords}");

        // 6. Спокойное положение: голоса там дают по 2–3 очка, и плоская прибавка особенности решает всё.
        //    Сон 26.11: брату со «Свободным» (приказ −20 всегда) мирный приказ не доходил никогда — печать
        //    не горела. Требование: у каждой особенности есть рычаг игрока (повтор/не повтор, подойти,
        //    передышка), при котором слушаются не хуже, чем без неё.
        Console.WriteLine($"\n  спокойно, мирный приказ: {"особенность",-20} {"сразу",7} {"с рычагом",10}  (без неё — сразу)");
        var levers = new (bool repeat, float volume, bool rested, string name)[]
        {
            (false, 1f, false, "как есть"), (true, 1f, false, "повтор"), (false, 1f, true, "передышка"),
            (true, 1f, true, "повтор+передышка"),
        };
        var calmSouls = new List<(Warrior w, DecisionContext c)>();
        var rc = new Random(5151);
        while (calmSouls.Count < 400)
        {
            var (w, c, _) = Situation(rc);
            c.NearbyEnemies = 0; c.EnemiesInSight = 0; c.DangerLevel = 0f; c.AllyInDanger = false; c.NearbyLoot = 0;
            c.IsEngaged = false; c.EngagedWith = 0; c.Surrounded = false; c.LastAlive = false; c.TargetBackExposed = false;
            c.EnemyIsHunter = false; c.EnemyIsUndead = false; c.AllyDamagedRecently = false; c.KnownMurdererInSight = false;
            c.Provoked = false; c.HasCommand = true; c.CommandType = "Move"; c.CommandLeavesFight = false;
            c.CommandIntoFight = false; c.CommandIsPatrol = false; c.CommandIsFallBack = false;
            c.CommandVolume = 1f; c.UnpaidMissions = 0; c.PocketGold = 0; w.UnpaidMissions = 0;
            calmSouls.Add((w, c));
        }
        float Rate(List<NarrativePerk> perks, (bool repeat, float volume, bool rested, string name) l)
        {
            int ok = 0;
            foreach (var (w, c0) in calmSouls)
            {
                var c = c0.Copy();
                // Щелчков подряд игрок может не делать — окрик не рычаг, а ошибка (CommandNagged = false).
                c.CommandRepeated = l.repeat; c.CommandNagged = false; c.CommandVolume = l.volume;
                if (l.rested) { c.Fatigue = 0f; c.IsExhausted = false; }
                var v = Vote(modules, w, c, cfg, SquadStrategy.Balanced, perks);
                if (!v.Hesitated && c.SatisfiedBy(v.Action)) ok++;
            }
            return ok * 100f / calmSouls.Count;
        }
        float plainRate = Rate(none, levers[0]);
        foreach (var t in Traits.All)
        {
            var one = new List<NarrativePerk> { new NarrativePerk { PerkName = t.Name } };
            float first = Rate(one, levers[0]);
            float best = float.MinValue; string how = "";
            foreach (var l in levers)
            {
                float gap = Rate(one, l) - Rate(none, l);
                if (gap > best) { best = gap; how = l.name; }
            }
            Console.WriteLine($"  {"",26}{t.Name,-20} {first,6:F0}% {best,+9:+0;-0;0}п.п. ({how})");
            Check(best >= -5f, $"«{t.Name}»: в спокойном положении нет рычага — слушается на {-best:F0} п.п. хуже при любом");
        }
        Console.WriteLine($"  {"",26}{"(без особенностей)",-20} {plainRate,6:F0}%");

        Console.WriteLine(bad == 0 ? "  Особенности: чисто." : $"  Особенности: провалов {bad}.");
    }

    static void SensitivityCheck(AOSConfig cfg)
    {
        Console.WriteLine("\n=== ЧУВСТВИТЕЛЬНОСТЬ: значит ли одна единица ===");

        var modules = Modules();
        const int probes = 200;

        Console.WriteLine($"  {"шкала",-20} {"ход",-10} {"в среднем меняет",17} "
                        + $"{"лучший шаг",11}  мёртвая зона");

        foreach (var axis in new[] { "верность", "сила греха", "усталость", "здоровье" })
        {
            (int from, int to) = axis switch
            {
                "верность"   => (20, 100),
                "сила греха" => (20, 100),
                "усталость"  => (0, 100),
                _            => (3, 30),
            };

            double sum = 0;
            int steps = 0;
            double best = 0; int bestAt = from;
            int dead = 0, bestDead = 0, deadFrom = -1, curFrom = -1, deadTo = -1;

            ActionType[] previous = null;

            for (int v = from; v <= to; v++)
            {
                var now = new ActionType[probes];

                for (int i = 0; i < probes; i++)
                {
                    var spectra = new float[7];
                    spectra[(int)SinType.Greed] = 60f;

                    var w = new Warrior
                    {
                        Soul = new SoulData("Воин", MoralType.Neutral, 1, spectra),
                        Attack = 5f, Loyalty = 70f, Team = Team.Player,
                        Relationships = new RelationshipSystem(),
                    };

                    // Двести разных положений, но ОДНИ И ТЕ ЖЕ на обоих шагах:
                    // иначе мерили бы шум обстановки, а не чувствительность.
                    var ctx = new DecisionContext
                    {
                        CurrentHP = 8f + (i % 20),
                        MaxHP = 30f,
                        NearbyEnemies = 1 + (i % 4),
                        NearbyLoot = i % 3,
                        Fatigue = (i % 10) / 10f,
                        RelationshipWithCommander = 70f,
                        AllyInDanger = i % 3 == 0,
                        Surrounded = i % 7 == 0,
                        HasCommand = true, CommandType = "FallBack",
                        CommandIsFallBack = true,
                        IsEngaged = true, CommandLeavesFight = true,
                    };

                    switch (axis)
                    {
                        case "верность":
                            w.Loyalty = v; ctx.RelationshipWithCommander = v; break;
                        case "сила греха":
                            spectra[(int)SinType.Greed] = v;
                            w.Soul = new SoulData("Воин", MoralType.Neutral, 1, spectra);
                            break;
                        case "усталость":
                            ctx.Fatigue = v / 100f; ctx.IsExhausted = v > 70; break;
                        default:
                            ctx.CurrentHP = v; break;
                    }

                    now[i] = Vote(modules, w, ctx, cfg, SquadStrategy.Balanced).Action;
                }

                if (previous != null)
                {
                    int differ = 0;
                    for (int i = 0; i < probes; i++)
                        if (now[i] != previous[i]) differ++;

                    double share = differ / (double)probes;
                    sum += share; steps++;

                    if (share > best) { best = share; bestAt = v; }

                    if (differ == 0)
                    {
                        if (curFrom < 0) curFrom = v;
                        dead++;
                        if (dead > bestDead) { bestDead = dead; deadFrom = curFrom; deadTo = v; }
                    }
                    else { dead = 0; curFrom = -1; }
                }

                previous = now;
            }

            double avg = sum / Math.Max(steps, 1);
            string deadText = bestDead > 3
                ? $"{deadFrom}–{deadTo} ({bestDead} подряд)"
                : "нет";

            Console.WriteLine($"  {axis,-20} {from + "–" + to,-10} {avg * 100,16:F1}% "
                            + $"{best * 100,9:F1}% @{bestAt,-3}  {deadText}");
        }

        Console.WriteLine("\n  «В среднем меняет» — в скольких положениях из двухсот одна");
        Console.WriteLine("  единица шкалы даёт другое решение. Это и есть «единица значит».");
        Console.WriteLine("  Мёртвая зона — участок, где не меняет ни в одном.");
    }


    // ──────────────────────────────────────────────────────────────
    //  ДОБЫЧА
    //
    //  Раньше труп стоил Random.Range(5, 20). Оттуда случайность шла
    //  дальше: важность деяния = золото/10, TitleManager складывает
    //  важность по типу деяния и сравнивает с порогом в TitleDatabase,
    //  а титул — шестой из восьми рычагов игрока. Два прогона с одними
    //  душами давали разные имена.
    //
    //  Замер отвечает на два вопроса. Первый: одинаков ли выход на
    //  одинаковом входе. Второй, ради которого замер и нужен: куда
    //  уехал порог титула. Средняя добыча за труп была 12 — если
    //  новая средняя другая, титулы придут раньше или позже, и это
    //  надо увидеть числом, а не на глаз.
    // ──────────────────────────────────────────────────────────────

    readonly struct Corpse
    {
        public readonly string Name;
        public readonly ShellType Shell;
        public readonly SinType Sin;
        public readonly MoralType Moral;
        public readonly float Intensity;
        public readonly int Level;

        public Corpse(string name, ShellType shell, SinType sin, MoralType moral,
                      float intensity, int level)
        {
            Name = name; Shell = shell; Sin = sin;
            Moral = moral; Intensity = intensity; Level = level;
        }

        public SoulData Soul() => new SoulData(Name, Sin, Moral, Level, Intensity);
    }

    /// <summary>
    /// Охотники пролога — ровно те, что в HunterSquadSpawner.Kinds.
    /// Это единственные трупы, которые игрок разбирает в демо.
    /// </summary>
    static Corpse[] PrologueDead() => new[]
    {
        new Corpse("Охотник",          ShellType.Living, SinType.Wrath,    MoralType.Vicious, 60f, 1),
        new Corpse("Охотник-следопыт", ShellType.Living, SinType.Envy,     MoralType.Neutral, 45f, 1),
        new Corpse("Инквизитор",       ShellType.Living, SinType.Pride,    MoralType.Vicious, 55f, 2),
        new Corpse("Ловчий",           ShellType.Living, SinType.Greed,    MoralType.Vicious, 50f, 1),
    };


    // ─────────────────────────────────────────────────────────────
    //  ТИТУЛЫ
    // ─────────────────────────────────────────────────────────────

    /// Базовая важность деяния — та, что пишется безусловно.
    /// Совпадает с тем, что кладут AOSEventHub и AOSWarriorWrapper.
    static readonly Dictionary<DeedType, float> DeedBase = new()
    {
        { DeedType.Kill, 0.5f },              { DeedType.KillCommander, 0.5f },
        { DeedType.NeverRetreat, 0.5f },      { DeedType.SaveAlly, 0.7f },
        { DeedType.ProtectCommander, 0.7f },  { DeedType.SurviveMission, 0.3f },
        { DeedType.Escape, 0.3f },            { DeedType.LastStand, 1.0f },
        { DeedType.FindTreasure, 1.2f },      { DeedType.DigMostSouls, 1.0f },
        { DeedType.RecruitWarrior, 1.0f },    { DeedType.ExecuteEnemy, 0.5f },
        { DeedType.CollectMostLoot, 1.2f },   { DeedType.StayedOut, 0.3f },
    };

    /// Деяния, которые конец боя пишет каждому уцелевшему без условий.
    /// Титул на таком деянии со счётом 1 получает весь отряд после
    /// первой же волны — так было с «Тенью» до 24 сентября.
    static readonly HashSet<DeedType> ForEveryone = new() { DeedType.SurviveMission };

    static void TitleCheck()
    {
        Console.WriteLine("\n=== ТИТУЛЫ: когда приходит имя ===");
        Console.WriteLine("  два столбца обязаны сходиться: если они далеко,");
        Console.WriteLine("  одно из условий мёртво и имя держит второе\n");
        Console.WriteLine($"  {"титул",-22} {"деяние",-17} {"по счёту",9} {"по важности",12}  расхождение");

        int bad = 0;

        foreach (var rule in TitleDatabase.Rules)
        {
            if (!DeedBase.TryGetValue(rule.MainDeed, out float baseImp) || baseImp <= 0f)
                continue;

            int byCount = rule.RequiredCount;
            int byImp = (int)Math.Ceiling(rule.RequiredImportance / baseImp);

            // Расхождение считаем долей от большего: «семь против восьми»
            // и «семьдесят против восьмидесяти» — разные беды.
            int most = Math.Max(byCount, byImp);
            float drift = most == 0 ? 0f : Math.Abs(byCount - byImp) / (float)most;

            string mark = drift <= 0.15f ? "" : "  ← РАСХОЖДЕНИЕ";
            if (drift > 0.15f) bad++;

            Console.WriteLine($"  {rule.Title,-22} {rule.MainDeed,-17} {byCount,9} {byImp,12}{mark}");
        }

        Console.WriteLine();
        Console.WriteLine(bad == 0
            ? "  Титулы: счёт и важность сходятся везде."
            : $"  Титулы: разошлись у {bad}. Условие, до которого не дойти, — мёртвое.");

        // Имя — за поступок, а не за присутствие. Выжить в одном бою
        // может весь отряд разом, и титул за это — не имя, а форма.
        int free = 0;
        foreach (var rule in TitleDatabase.Rules)
        {
            if (!ForEveryone.Contains(rule.MainDeed) || rule.RequiredCount > 1) continue;
            free++;
            Console.WriteLine($"  ПРОВАЛ: «{rule.Title}» даётся за одно {rule.MainDeed} — "
                            + "его получит каждый уцелевший после первого же боя");
        }
        Console.WriteLine(free == 0
            ? "  Даром, за одно выживание, не даётся ни одно имя."
            : $"  ПРОВАЛОВ: {free}");

        TitleGenderCheck();
    }

    /// <summary>
    /// Как зовут по заслугам мужчину и как женщину.
    ///
    /// До 17 сентября пол титул не спрашивал, и в базе стояла
    /// <b>«Защитница»</b> самостоятельным правилом на двенадцать
    /// спасений: мужчина с двенадцатью спасениями становился
    /// «Защитница Марга». Теперь у правила одно условие и две формы
    /// слова, а пара пишется руками — правило по окончанию здесь
    /// не работает («Беглец» даёт «Беглянка», «Скупой» — «Скупая»).
    ///
    /// Сторожим ровно ту беду, что была: <b>ни одно слово, помеченное
    /// женским, не имеет права быть чьей-то мужской формой</b>.
    /// Правилом это не вывести, списком — выводится.
    /// </summary>
    static void TitleGenderCheck()
    {
        Console.WriteLine("\n=== ТИТУЛЫ: одно условие, две формы ===");
        Console.WriteLine("  деянию всё равно, чьё это тело, — слову нет\n");
        Console.WriteLine($"  {"мужчине",-24} {"женщине",-24} порог");

        int bad = 0;
        void Check(bool ok, string what)
        {
            if (!ok) { bad++; Console.WriteLine($"  ПРОВАЛ: {what}"); }
        }

        int pairs = 0;
        var seenHe = new HashSet<string>();
        var seenShe = new HashSet<string>();

        foreach (var r in TitleDatabase.Rules)
        {
            // Главное требование, и оно же единственное, которое здесь
            // вообще можно проверить: обе формы объявлены. Из слова
            // «Защитница» не вывести, что оно женское, а из «Тень» —
            // что оно общее; правило по окончанию тут врёт на обоих.
            // Зато «поле не заполнено» видно всегда, и заполнить его
            // значит решить вопрос, а не обойти его.
            Check(!string.IsNullOrEmpty(r.Female),
                  $"{r.Title}: женская форма не объявлена — как её носит женщина, никто не решил");

            string he = r.For(Gender.Male);
            string she = r.For(Gender.Female);

            Check(he == r.Title, $"{r.Title}: мужская форма — это само слово");
            Check(seenHe.Add(he), $"{he}: слово мужчине занято дважды");
            Check(seenShe.Add(she), $"{she}: слово женщине занято дважды");

            if (he == she) continue;

            pairs++;
            Console.WriteLine($"  {he,-24} {she,-24} {r.RequiredCount}");
        }

        Console.WriteLine();
        Console.WriteLine($"  форма своя: {pairs}, "
                        + $"слово одно на обоих: {TitleDatabase.Rules.Count - pairs}");
        Console.WriteLine(bad == 0
            ? "  У всех двадцати восьми решено, как имя носит женщина."
            : $"  ПРОВАЛОВ: {bad}");
    }

    /// <summary>
    /// Строка имени (Core/Naming): легенда старше титула, титул старше
    /// ремесла, прозвище — часть имени (автор, 16 октября).
    /// </summary>
    /// <summary>
    /// Стражи пяти печатей сна (№69 §17.1, Core/DreamGuards): при любом seed — гневный, два брата
    /// с общим знаком родни, тихий охотник Ордена и ещё один охотник; роли не пересекаются,
    /// имена не повторяются, родство переживает жатву (копию души).
    /// </summary>
    static void DreamGuardsCheck()
    {
        Console.WriteLine("\n=== СТРАЖИ ПЕЧАТЕЙ: генератор учебного состава ===");
        int bad = 0, seeds = 3000;
        void Fail(int seed, string what) { if (bad++ < 12) Console.WriteLine($"  ПРОВАЛ seed {seed}: {what}"); }
        bool Wrathful(SoulData s) => s.Sin == SinType.Wrath && s.Get(SinType.Wrath) >= 25f;

        for (int seed = 0; seed < seeds; seed++)
        {
            var present = new List<string> { "Ульрих", "Конрад", "Ставр Молельник" };
            var g = DreamGuards.Make(seed * 7919, present);
            if (g.Count != DreamGuards.Count) { Fail(seed, $"стражей {g.Count}"); continue; }
            var names = new HashSet<string> { "Ульрих", "Конрад", "Ставр Молельник" };
            foreach (var s in g) if (!names.Add(s.Name)) Fail(seed, "имя повторилось: " + s.Name);

            SoulData wrath = g[0], a = g[1], b = g[2], quiet = g[3], any = g[4];
            if (!Wrathful(wrath) || Trades.OfOrder(wrath.Trade) || wrath.Trade == Trade.Hunter) Fail(seed, "гневный не гневный или из Ордена");
            if (!SoulData.Kindred(a, b)) Fail(seed, "братья не родня");
            if (SoulData.Kindred(a, a)) Fail(seed, "душа родня сама себе");
            if (Wrathful(a) || Wrathful(b) || Trades.OfOrder(a.Trade) || Trades.OfOrder(b.Trade)) Fail(seed, "брат читается мечом или крестом");
            if (a.Sin == SinType.Greed || a.Sin == SinType.Sloth || b.Sin == SinType.Greed || b.Sin == SinType.Sloth) Fail(seed, "брат жадный или ленивый");
            if (!Trades.OfOrder(quiet.Trade) || Wrathful(quiet) || !Trades.OfOrder(any.Trade)) Fail(seed, "охотников Ордена нет");
            foreach (var s in new[] { wrath, quiet, any }) if (s.Kin.Length > 0) Fail(seed, "родня у небрата");

            // Жатва копирует душу с новым Id: брат остаётся братом, и не становится братом сам себе.
            var copy = new SoulData(a);
            if (copy.Kin != a.Kin || !SoulData.Kindred(copy, b) || copy.Id == a.Id) Fail(seed, "родство потерялось при копии души");
        }
        // Разные seed — разные люди: иначе «генератор» — один и тот же отряд.
        var first = DreamGuards.Make(1, new List<string>());
        var second = DreamGuards.Make(2, new List<string>());
        if (first[0].Name == second[0].Name && first[1].Name == second[1].Name && first[3].Name == second[3].Name)
        { bad++; Console.WriteLine("  ПРОВАЛ: seed не меняет стражей"); }
        foreach (var s in DreamGuards.Make(0, new List<string>()))
            Console.WriteLine($"  образец: {Naming.Full(s.Name, s.Trade, "", ""),-26} {s.Sin} {s.Get(s.Sin):0}, {s.Trade}{(s.Kin.Length > 0 ? ", брат" : "")}");
        Console.WriteLine(bad == 0 ? $"  Стражи печатей: чисто ({seeds} seed)." : $"  Стражи печатей: провалов {bad}.");
    }

    static void NamingCheck()
    {
        Console.WriteLine("\n=== ИМЕНА: что стоит в строке имени ===");

        int bad = 0;
        void Same(string got, string want, string what)
        {
            Console.WriteLine($"  {what,-40} {got}");
            if (got != want) { bad++; Console.WriteLine($"  ПРОВАЛ: {what} — ждали «{want}»"); }
        }

        Same(Naming.Full("Гертон", Trade.Peasant, "", ""), "Гертон Крестьянин", "одно слово — ремесло после");
        Same(Naming.Full("Лиска", Trade.Archer, null, null), "Лиска Лучник", "пустые титулы как нет титула");
        Same(Naming.Full("Марга Копатель", Trade.Peasant, "", ""), "Марга Копатель", "прозвище — ремесло молчит");
        Same(Naming.Full("Карган Старый Ворон", Trade.None, "", ""), "Карган Старый Ворон", "без ремесла — как есть");
        Same(Naming.Full("Гертон", Trade.Peasant, "", "Костекоп Гертон"), "Костекоп Гертон", "титул вытесняет ремесло");
        Same(Naming.Full("Гертон", Trade.Peasant, "Легенда Гертон", "Тень Гертон"), "Легенда Гертон", "легенда старше титула");
        Same(Naming.Full("Сквип", Trade.None, "", ""), "Сквип", "ни титула, ни ремесла");
        Same(Naming.Full("Ульрих", Trade.Inquisitor, "", ""), "Ульрих Инквизитор", "охотник — имя и чин");

        // Чин Ордена — тоже ремесло: имя и первые слова поднятого.
        Console.WriteLine();
        for (var t = Trade.OrderHunter; t <= Trade.Catcher; t++)
        {
            var hunter = new SoulData("Ансельм", SinType.Wrath, MoralType.Vicious, 1, 60f);
            hunter.SetTrade(t);
            string words = RisingWords.OnRising(hunter, ShellType.Skeleton);
            Console.WriteLine($"  {Trades.Name(t),-12} {words}");
            if (!Trades.OfOrder(t)) { bad++; Console.WriteLine($"  ПРОВАЛ: {t} — не чин Ордена"); }
            if (string.IsNullOrEmpty(Trades.Name(t))) { bad++; Console.WriteLine($"  ПРОВАЛ: у чина {t} нет имени"); }
            if (words == RisingWords.OnRising(new SoulData("Ансельм", SinType.Wrath, MoralType.Vicious, 1, 60f), ShellType.Skeleton))
            { bad++; Console.WriteLine($"  ПРОВАЛ: поднятый {t} молчит о чине"); }
        }
        for (var t = Trade.None; t <= Trade.Spider; t++)
            if (Trades.OfOrder(t)) { bad++; Console.WriteLine($"  ПРОВАЛ: {t} — мирное ремесло записано в Орден"); }

        // Монеты — числом и с окончанием (Grammar.Coins): кошель и цена.
        var coins = new[] { (1, "1 монета"), (3, "3 монеты"), (5, "5 монет"), (11, "11 монет"),
                            (12, "12 монет"), (21, "21 монета"), (22, "22 монеты"), (35, "35 монет") };
        foreach (var (n, want) in coins)
            if (Grammar.Coins(n) != want) { bad++; Console.WriteLine($"  ПРОВАЛ: {n} — «{Grammar.Coins(n)}», ждали «{want}»"); }

        // Имена Ордена склоняются, как свои: журнал пишет «бросился к Хагену».
        // Склоняется голое имя (DisplayName) — титул и чин в журнал не идут.
        var order = new[] { "Ансельм", "Бертрам", "Ульрих", "Готфрид", "Кунрад", "Ортвин",
                            "Вольфрам", "Лотар", "Эберхард", "Рупрехт", "Хаген", "Дитмар",
                            "Гунтрам", "Адальберт", "Фолькмар", "Зигфрид" };
        var wrong = order.Where(n => Grammar.Dative(n, Gender.Male) != n + "у").ToList();
        Console.WriteLine($"  к кому: {Grammar.Dative("Хаген", Gender.Male)}, {Grammar.Dative("Адальберт", Gender.Male)}…");
        if (wrong.Count > 0)
        { bad++; Console.WriteLine($"  ПРОВАЛ: в дательном не так: {string.Join(", ", wrong)}"); }

        // Пожалованные имена Ордена — не заслуживаемые: среди правил с условиями
        // их нет, иначе с пустыми условиями их получал бы любой.
        foreach (var g in TitleDatabase.Granted)
            if (TitleDatabase.Rules.Exists(r => r.Title == g.Title))
            { bad++; Console.WriteLine($"  ПРОВАЛ: «{g.Title}» и пожаловано, и заслуживается"); }
        if (!TitleDatabase.WitchHammer.Legend) { bad++; Console.WriteLine("  ПРОВАЛ: Молот Ведьм — не легенда"); }

        // Слово Ордена — только у правил, что называют другую сторону.
        foreach (var r in TitleDatabase.Rules)
            if (!string.IsNullOrEmpty(r.Order))
                Console.WriteLine($"  {r.Title,-20} у Ордена — {r.For(Gender.Male, true)}");

        Console.WriteLine(bad == 0 ? "  Порядок старшинства держится." : $"  ПРОВАЛОВ: {bad}");
    }

    /// <summary>
    /// Что говорит поднятый во второй раз.
    ///
    /// Случай автора от 17 сентября, дословно: «Копатель умер,
    /// но Греховод успел забрать душу и снова поднял». До этого дня
    /// ответа не было — титул жил в репутации, то есть на теле,
    /// и с телом пропадал.
    ///
    /// Цепь из трёх звеньев: смерть кладёт имя в душу
    /// (<c>SoulManager.StartSoulFade</c> → <c>SoulData.Remember</c>),
    /// жатва решает, донесла ли душа имя (<c>SoulDecay.Harvest</c>),
    /// поднятие его произносит (<c>RisingWords</c>). Первое звено
    /// требует сцены и здесь подставлено вручную; два других —
    /// живой код игры, и стенд проговаривает их вслух.
    ///
    /// Спрашиваем ровно то, из-за чего цепь и заводилась:
    /// <list type="number">
    /// <item>имя держится тем же качеством, что и память — успел
    /// забрать свежей, значит помнит;</item>
    /// <item>пол и ремесло <b>не</b> зависят от качества: жатва теряла
    /// их молча, и поднятая женщина становилась мужчиной;</item>
    /// <item>жребия нет: та же душа в том же теле говорит то же самое.</item>
    /// </list>
    /// </summary>
    static void RaisedAgainCheck()
    {
        Console.WriteLine("\n=== ВТОРАЯ ЖИЗНЬ: что доносит душа через смерть ===");

        int bad = 0;
        void Check(bool ok, string what)
        {
            if (!ok) { bad++; Console.WriteLine($"  ПРОВАЛ: {what}"); }
        }

        // Копатель: охотник, женщина, при жизни заслужил «Костекоп».
        var spectra = new float[7];
        spectra[(int)SinType.Greed] = 60f;

        var digger = new SoulData("Сквип", MoralType.Vicious, 2, spectra,
                                  new MemorySeed { Story = "Копала до самого низа." },
                                  Gender.Female);
        digger.SetTrade(Trade.Hunter);

        // Первое звено цепи вручную: в игре это делает смерть.
        digger.Remember("Костекоп");

        Console.WriteLine("  при жизни: Сквип, охотница, Костекоп, порочная\n");
        Console.WriteLine($"  {"взяли",-12} {"имя",-10} {"пол",-8} {"ремесло",-9} первая фраза в скелете");

        foreach (SoulQuality q in Enum.GetValues(typeof(SoulQuality)))
        {
            var taken = SoulDecay.Harvest(digger, q);
            string line = RisingWords.OnRising(taken, ShellType.Skeleton);

            Check(taken.Gender == Gender.Female, $"{q}: пол уцелел");
            Check(taken.Trade == Trade.Hunter, $"{q}: ремесло уцелело");

            bool named = !string.IsNullOrEmpty(taken.EarnedTitle);
            Check(named == SoulDecay.KeepsMemory(q),
                  $"{q}: имя держится ровно тем же качеством, что и память");

            // Имя вытесняет ремесло, а не прибавляется к нему.
            Check(named
                    ? line.Contains("Костекоп") && !line.Contains("лук")
                    : line.Contains("лук") && !line.Contains("Костекоп"),
                  $"{q}: говорит одним голосом — либо имя, либо руки");

            Console.WriteLine($"  {q,-12} {(named ? taken.EarnedTitle : "—"),-10} "
                            + $"{taken.Gender,-8} {taken.Trade,-9} {line}");
        }

        // Мораль — вторая ось имени, та же, что на церемонии титула.
        Console.WriteLine();
        foreach (MoralType m in Enum.GetValues(typeof(MoralType)))
        {
            var one = new SoulData("Сквип", m, 2, spectra, null, Gender.Female);
            one.Remember("Костекоп");
            Console.WriteLine($"  {m,-10} {RisingWords.OnRising(one, ShellType.Zombie)}");
        }

        // Три морали обязаны звучать по-разному, иначе ось декоративна.
        var voices = new HashSet<string>();
        foreach (MoralType m in Enum.GetValues(typeof(MoralType)))
        {
            var one = new SoulData("Сквип", m, 2, spectra, null, Gender.Female);
            one.Remember("Костекоп");
            voices.Add(RisingWords.OnRising(one, ShellType.Zombie));
        }
        Check(voices.Count == 3, "три морали — три разных голоса");

        // Жребия нет: тот же вход даёт тот же выход.
        var again = SoulDecay.Harvest(digger, SoulQuality.Shock);
        Check(RisingWords.OnRising(again, ShellType.Ghost)
            == RisingWords.OnRising(SoulDecay.Harvest(digger, SoulQuality.Shock), ShellType.Ghost),
            "жребия нет: одна душа в одном теле говорит одно и то же");

        // Безымянная душа обязана остаться при своих руках.
        var plain = new SoulData("Гертон", MoralType.Neutral, 1, spectra);
        plain.SetTrade(Trade.Peasant);
        Check(RisingWords.OnRising(plain, ShellType.Golem).Contains("Земля"),
              "без титула руки говорят как прежде");

        Console.WriteLine();
        Console.WriteLine(bad == 0
            ? "  Имя переживает тело ровно настолько, насколько память."
            : $"  ПРОВАЛОВ: {bad}");
    }

    /// <summary>
    /// Выключатель «удар» (CombatMath): что он меняет в бою один на один.
    ///
    /// Выключено — у всех удар одного числа (AutoAttack) и защиты нет;
    /// включено — удар и защита от оболочки плюс вещи в руках, защита гасит
    /// долю (CombatMath.Absorb). Числа оболочек — из ассетов, вещи — из
    /// сундука Марги и трофея добычи, нагрудник Инквизитора и прежний удар
    /// читаются из кода игры: стенд не держит своих копий чисел.
    ///
    /// Меряем «ударов до смерти» без положения (спина, окружение) и без
    /// первой побитой волны: это одинаково в обоих режимах.
    /// </summary>
    static void CombatCheck()
    {
        Console.WriteLine("\n=== УДАР: что меняет выключатель ===");

        int bad = 0;
        void Check(bool ok, string what)
        {
            if (!ok) { bad++; Console.WriteLine($"  ПРОВАЛ: {what}"); }
        }

        var shells = LoadShells();
        if (shells.Count == 0) return;

        string scripts = AssetsRoot() == null ? null : Path.Combine(AssetsRoot(), "Scripts");
        float Read(string file, string pattern, string what)
        {
            string path = scripts == null ? null : Path.Combine(scripts, file);
            var m = path != null && File.Exists(path)
                ? Regex.Match(File.ReadAllText(path), pattern) : Match.Empty;
            Check(m.Success, $"{what}: не прочитал из {file} — число поменяли или переименовали");
            return m.Success ? float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0f;
        }

        float flat = Read("Gameplay/AutoAttack.cs", @"_attackDamage\s*=\s*([\d.]+)f", "удар при выключенном");
        float breast = Read("Gameplay/HunterSquadSpawner.cs",
            @"Освящённый нагрудник""[\s\S]*?defense:\s*([\d.]+)f", "нагрудник Инквизитора");
        float trophy = Read("Gameplay/LootChain.cs",
            @"public static InventoryItem Trophy[\s\S]*?attack:\s*([\d.]+)f", "трофей добычи");

        var chest = TrophyCatalog.Chest().ToList();
        var axe = chest.FirstOrDefault(i => i.AttackBonus > 0f);
        var mail = chest.FirstOrDefault(i => i.DefenseBonus > 0f);
        Check(axe != null && mail != null, "в сундуке нет оружия или брони — сравнивать нечем");
        if (axe == null || mail == null || flat <= 0f) return;

        var man = shells.FirstOrDefault(x => x.type == ShellType.Living);
        Check(man != null, "нет оболочки «Человек» — охотники без тела");
        if (man == null) return;

        int Hits(ShellData target, float armour, float blow, bool on)
        {
            float hurt = on ? CombatMath.Absorb(blow, target.baseDefense + armour) : blow;
            return (int)Math.Ceiling(target.EffectiveHP / Math.Max(0.01f, hurt));
        }

        Console.WriteLine($"  ударов до смерти: выключено → включено; прежний удар {flat:F0}, защиты нет\n");
        Console.WriteLine($"  {"свой",-9} {"бьёт охотника",14} {"Инквизитора",12} {"с топором",10}"
                        + $" {"охотник бьёт его",17} {"в вороте",9}");

        foreach (var own in shells.Where(x => x.type != ShellType.Living).OrderBy(x => x.baseHP))
        {
            string Pair(int off, int on) => $"{off,2} → {on,-2}";
            int hOff = Hits(man, 0f, flat, false), hOn = Hits(man, 0f, own.baseAttack, true);
            int iOn = Hits(man, breast, own.baseAttack, true);
            int aOn = Hits(man, 0f, own.baseAttack + axe.AttackBonus, true);
            int tOff = Hits(own, 0f, flat, false), tOn = Hits(own, 0f, man.baseAttack, true);
            int mOn = Hits(own, mail.DefenseBonus, man.baseAttack, true);

            Console.WriteLine($"  {own.shellName,-9} {Pair(hOff, hOn),14} {Pair(hOff, iOn),12} {Pair(hOff, aOn),10}"
                            + $" {Pair(tOff, tOn),17} {Pair(tOff, mOn),9}");

            // Выключено вещи в поле не значат ничего — это и есть довод.
            Check(Hits(man, 0f, flat, false) == Hits(man, 0f, flat, false), "повторяемость");
            // Включено вещь обязана что-то менять: иначе «бьёт тяжелее» — ложь и тут.
            Check(aOn < hOn || own.baseAttack + axe.AttackBonus <= own.baseAttack,
                  $"{own.shellName}: топор не сокращает бой — «бьёт тяжелее» ничего не значит");
            Check(mOn >= tOn, $"{own.shellName}: ворот делает слабее");
            // Ни одна защита не делает неуязвимым (решение §80: доля, не вычитание).
            Check(tOn < 1000, $"{own.shellName}: неуязвим при включённом ударе");
        }

        // Трофей добычи: гордый надевает всё, что снял, — главная рука
        // и вторая, дальше только замена. Потолок прибавки — полтора трофея.
        var skel = shells.FirstOrDefault(x => x.type == ShellType.Skeleton);
        if (skel != null)
        {
            float cap = trophy + trophy * CombatMath.OffhandShare;
            int bare = Hits(man, 0f, skel.baseAttack, true);
            int one = Hits(man, 0f, skel.baseAttack + trophy, true);
            int two = Hits(man, 0f, skel.baseAttack + cap, true);
            Console.WriteLine($"\n  трофей добычи у гордого скелета: без него {bare}, с одним {one},"
                            + $" с двумя (вторая рука вполсилы) {two} — дальше только замена");
            Check(two <= one && one <= bare, "трофей делает гордого слабее");
            Check(cap <= 2f * trophy, "прибавка трофеев без потолка — снежный ком");
        }

        // Вылазка считается без сцены (Warrior.TakeDamage без тела): удар —
        // Warrior.Attack с вещами всегда, а защита при выключенном — вычитание
        // голой оболочки, max(1, удар − защита). Та самая формула, от которой
        // отказались 24 сентября: при малом ударе броня всесильна.
        var foe = shells.FirstOrDefault(x => x.type == ShellType.Skeleton);
        if (foe != null)
        {
            Console.WriteLine($"\n  вылазка: сколько ударов вражеского скелета выдержит свой"
                            + $" (выключено — вычитание, включено — доля)");
            foreach (var own in shells.Where(x => x.type != ShellType.Living).OrderBy(x => x.baseDefense))
            {
                float sub = Math.Max(1f, foe.baseAttack - own.baseDefense);
                int off = (int)Math.Ceiling(own.EffectiveHP / sub);
                int on = (int)Math.Ceiling(own.EffectiveHP / CombatMath.Absorb(foe.baseAttack, own.baseDefense));
                Console.WriteLine($"  {own.shellName,-9} {off,4} → {on,-4}"
                                + (sub <= 1f ? "  ← при выключенном почти неуязвим" : ""));
            }
            Console.WriteLine("  (вещи в вылазке при выключенном бьют, но не защищают:"
                            + " удар берёт вещи, вычитание — голую оболочку)");
        }

        Console.WriteLine("\n  выключено: у всех удар одного числа, вещи в поле не значат ничего —");
        Console.WriteLine("  а экран вещей пишет «бьёт тяжелее» и «держит удар»");
        Console.WriteLine(bad == 0 ? "  все проверки прошли" : $"  ПРОВАЛОВ: {bad}");
    }

    /// <summary>
    /// Выключатели вместе: «голос» и «добыча» (через карман) складываются
    /// у одного человека. Прежний разбор (docs/35-CRITIQUE.md п. 2) просил
    /// бюджет отказов и узкий характер у обучающего Марги; здесь видно,
    /// сколько отказов даёт каждое сочетание. Голос выключен — приказ
    /// слышен в полную силу; добыча выключена — карман пуст (в прологе
    /// его наполняет только она).
    /// </summary>
    // Провокация (решение автора 30 сентября): «у Каргана будет навык
    // „провокация“, из-за которого враги не могут от него отойти и атакуют
    // только его; сопротивляемость — через грехи». Кто ведётся — тот же сбор
    // голосов, что BehaviourResolver.TakesBait: модули, потолок голоса,
    // за громче против. И сколько он стоит под ними — со стойкой и без.
    static void ProvocationCheck(AOSConfig cfg)
    {
        Console.WriteLine("\n=== ПРОВОКАЦИЯ: КТО ВЕДЁТСЯ НА ЗОВ И СКОЛЬКО ОН СТОИТ ===");

        int bad = 0;
        void Check(bool ok, string what)
        {
            if (!ok) { bad++; Console.WriteLine($"  ПРОВАЛ: {what}"); }
        }

        var modules = Modules();

        // Охотники — как в HunterSquadSpawner.Kinds.
        var hunters = new (string Name, SinType Sin, MoralType Moral, float I, bool Want)[]
        {
            ("Охотник",          SinType.Wrath, MoralType.Vicious, 60f, true),
            ("Охотник-следопыт", SinType.Envy,  MoralType.Neutral, 45f, false),
            ("Инквизитор",       SinType.Pride, MoralType.Vicious, 55f, true),
            ("Ловчий",           SinType.Greed, MoralType.Vicious, 50f, false),
        };

        Console.WriteLine($"\n  {"кто",-18} {"за",7} {"против",8}  {"ведётся?",-9} громче всех   бьёт: без зова → с зовом");
        foreach (var h in hunters)
        {
            var w = new Warrior
            {
                Soul = new SoulData(h.Name, h.Sin, h.Moral, 1, h.I),
                Attack = 5f, Loyalty = 50f, Team = Team.Enemy,
                Relationships = new RelationshipSystem(),
            };
            var soul = Soul.FromWarrior(w);
            var calm = new DecisionContext
            {
                CurrentHP = 40f, MaxHP = 40f, NearbyEnemies = 3, EnemiesInSight = 3, NearbyAllies = 3,
            };
            var taunted = calm.Copy();
            taunted.Provoked = true;

            float pro = 0f, con = 0f, top = 0f;
            string loud = "";
            foreach (var m in modules)
            {
                float v = Math.Clamp(m.Evaluate(soul, taunted, ActionType.TakeBait), -cfg.MaxVoice, cfg.MaxVoice);
                if (v > 0f) pro += v; else con += v;
                if (Math.Abs(v) > Math.Abs(top)) { top = v; loud = m.ModuleID; }
            }
            bool takes = pro + con > 0f;

            var before = Vote(modules, w, calm, cfg, SquadStrategy.Balanced).Action;
            var after = Vote(modules, w, taunted, cfg, SquadStrategy.Balanced).Action;

            Console.WriteLine($"  {h.Name,-18} {pro,7:F1} {con,8:F1}  {(takes ? "да" : "нет"),-9} {loud,-12} {before} → {after}");
            Check(takes == h.Want, $"{h.Name}: ведётся «{(takes ? "да" : "нет")}», а по замыслу — «{(h.Want ? "да" : "нет")}»");
            Check(!(h.Want && after != ActionType.Attack), $"{h.Name}: ведётся, а под зовом выбрал {after}, не драку");
        }

        // Чужие голоса: о зове говорят только Гнев, Гордыня, Жадность,
        // Зависть и Уныние. Любой другой модуль, давший голос, — утечка:
        // он говорит о зове, не зная о нём.
        var speaks = new HashSet<string> { "Wrath", "Pride", "Greed", "Envy", "Sloth" };
        var leaks = new HashSet<string>();
        var r = new Random(30);
        for (int i = 0; i < 3000; i++)
        {
            var w = new Warrior { Soul = MakeSoul(r, "Т"), Attack = 5f, Loyalty = r.Next(0, 101),
                                  Team = Team.Enemy, Relationships = new RelationshipSystem() };
            var c = MakeContext(r, w, r.NextDouble() < 0.5);
            c.Provoked = true;
            var soul = Soul.FromWarrior(w);
            foreach (var m in modules)
                if (!speaks.Contains(m.ModuleID) && Math.Abs(m.Evaluate(soul, c, ActionType.TakeBait)) > 0.0001f)
                    leaks.Add(m.ModuleID);
        }
        Console.WriteLine($"\n  чужие голоса о зове (3000 случайных душ): {(leaks.Count == 0 ? "нет" : string.Join(", ", leaks))}");
        Check(leaks.Count == 0, $"о зове говорят модули, которые о нём не знают: {string.Join(", ", leaks)}");

        // Сколько он стоит. Тело — скелет с износом, защита — оболочка, вещи
        // легенды и стойка; удар охотника — оболочка «Человек». Каждый бьёт
        // раз в секунду (AutoAttack), окружённый получает на 15% больше
        // за каждого лишнего (Engagement), треть ударов — в спину, вполтора
        // (Facing). Секунды — до последнего удара, первый залп — нулевая.
        var shells = LoadShells();
        var bone = shells.FirstOrDefault(x => x.type == ShellType.Skeleton);
        var man = shells.FirstOrDefault(x => x.type == ShellType.Living);
        Check(bone != null && man != null, "нет оболочек скелета или человека — считать не на чем");
        if (bone != null && man != null)
        {
            string scripts = AssetsRoot() == null ? null : Path.Combine(AssetsRoot(), "Scripts");
            string spawner = scripts == null ? "" : File.ReadAllText(Path.Combine(scripts, "Gameplay/PrologueCampSpawner.cs"));
            string prov = scripts == null ? "" : File.ReadAllText(Path.Combine(scripts, "Gameplay/Provocation.cs"));

            var own = Regex.Match(spawner, @"OwnGear\(CampMember m\)[\s\S]*?\n        \}");
            float gear = 0f;
            foreach (Match d in Regex.Matches(own.Value, @"defense:\s*([\d.]+)f"))
                gear += float.Parse(d.Groups[1].Value, CultureInfo.InvariantCulture);
            var st = Regex.Match(prov, @"public const float Stance\s*=\s*([\d.]+)f");
            float stance = st.Success ? float.Parse(st.Groups[1].Value, CultureInfo.InvariantCulture) : 0f;
            Check(gear > 0f, "вещи легенды не прочитаны из PrologueCampSpawner.OwnGear");
            Check(stance > 0f, "стойка не прочитана из Provocation.Stance");

            int Seconds(float defense, int n)
            {
                int behind = n / 3;
                float crowd = 1f + 0.15f * Math.Max(0, n - 1);
                float volley = 0f;
                for (int i = 0; i < n; i++)
                    volley += CombatMath.Absorb(man.baseAttack * (i < behind ? 1.5f : 1f) * crowd, defense);
                float hp = bone.EffectiveHP;
                for (int t = 0; t < 120; t++) { hp -= volley; if (hp <= 0f) return t; }
                return 120;
            }

            Console.WriteLine($"\n  Карган (скелет, {bone.EffectiveHP:F0} с износом) — секунд под ударами, охотников: 2 / 3 / 6");
            var rows = new (string Label, float D)[]
            {
                ("без вещей",                bone.baseDefense),
                ("свои вещи",                bone.baseDefense + gear),
                ("свои вещи + стойка",       bone.baseDefense + gear + stance),
            };
            foreach (var row in rows)
                Console.WriteLine($"  {row.Label,-24} {Seconds(row.D, 2),3} {Seconds(row.D, 3),4} {Seconds(row.D, 6),4}");

            // Зов делит волну: ведутся двое из каждых четырёх (Гнев, Гордыня).
            // Вторая волна — шестеро: Охотник, Следопыт, Инквизитор, Ловчий,
            // Охотник, Следопыт — на зов идут трое.
            int held = Seconds(bone.baseDefense + gear + stance, 3);
            Console.WriteLine($"  вторая волна: на зов идут трое — держит {held} с; отсчёт круга выхода — 9 с");
            Check(held >= 4, $"со стойкой против троих — {held} с: «выиграю вам время» снова неправда");
        }

        Console.WriteLine(bad == 0 ? "\n  все проверки прошли" : $"\n  ПРОВАЛОВ: {bad}");
    }

    static void SwitchesTogetherCheck(AOSConfig cfg)
    {
        Console.WriteLine("\n=== ВЫКЛЮЧАТЕЛИ ВМЕСТЕ: ГОЛОС И КАРМАН У ОДНОГО ЧЕЛОВЕКА ===");

        var modules = Modules();
        const int runs = 400;
        int full = (int)cfg.GreedPocketFull;

        var who = new (string Name, SinType Sin, MoralType Moral, float Intensity, float Loyalty)[]
        {
            ("Марга",  SinType.Greed, MoralType.Vicious, 65f, 70f),
            ("Карган", SinType.Pride, MoralType.Neutral, 90f, 75f),
            ("Ю",      SinType.Sloth, MoralType.Neutral, 25f, 80f),
        };

        var cases = new (string Label, float Volume, int Pocket)[]
        {
            ("всё выключено",          1f,    0),
            ("добыча (карман полон)",  1f,    full),
            ("голос, издали",          0.7f,  0),
            ("голос, издали + карман", 0.7f,  full),
            ("голос, край + карман",   0.35f, full),
        };

        foreach (var (order, label) in new[] { ("Attack", "бой, приказ «бей»"), (null, "бой, приказ «отходи»") })
        {
            Console.WriteLine($"\n  --- {label} ---");
            Console.Write($"  {"сочетание",-24}");
            foreach (var m in who) Console.Write($" {m.Name,8}");
            Console.WriteLine();

            foreach (var c in cases)
            {
                Console.Write($"  {c.Label,-24}");
                foreach (var m in who)
                {
                    var (rate, _) = OrderRun(modules, cfg, m.Sin, m.Moral, m.Intensity, m.Loyalty, 0, runs,
                        loot: 0, allyInDanger: order == null, volume: c.Volume, order: order, pocket: c.Pocket);
                    Console.Write($" {rate * 100,7:F1}%");
                }
                Console.WriteLine();
            }
        }

        var (worst, _) = OrderRun(modules, cfg, SinType.Greed, MoralType.Vicious, 65f, 70f, 0, runs,
            loot: 0, allyInDanger: false, volume: 0.7f, order: "Attack", pocket: full);
        var (calm, _) = OrderRun(modules, cfg, SinType.Greed, MoralType.Vicious, 65f, 70f, 0, runs,
            loot: 0, allyInDanger: false, volume: 1f, order: "Attack", pocket: 0);
        Console.WriteLine($"\n  Марга, «бей» издали с полным карманом: {worst * 100:F0}% отказов против {calm * 100:F0}% без обоих");
        Console.WriteLine(worst > 0.5
            ? "  ВНИМАНИЕ: обучающий персонаж отказывает чаще, чем слушается (35-CRITIQUE п. 2)"
            : "  обучающий персонаж слушается чаще, чем отказывает");

        // Варианты решений автора (docs/40-SWITCHES.md §4): что дала бы
        // подстройка. Ничего не меняет в игре — только меряет. Марга
        // начинает пролог с долгом за три вылазки (PrologueCampSpawner),
        // плата — у алтаря склепа, то есть весь набег он в долгу.
        Console.WriteLine("\n  --- варианты для Марги: «бей» в бою ---");
        Console.WriteLine($"  {"вариант",-30} {"в долгу: тихо",14} {"в долгу: голос+карман",22} {"оплачен: голос+карман",22}");
        foreach (var (label, intensity, loyalty, moral) in new[]
        {
            ("как сейчас: 65, верность 70", 65f, 70f, MoralType.Vicious),
            ("жадность 50",                 50f, 70f, MoralType.Vicious),
            ("верность 85",                 65f, 85f, MoralType.Vicious),
            ("жадность 50, верность 85",    50f, 85f, MoralType.Vicious),
            ("обычный, а не порочный",      65f, 70f, MoralType.Neutral),
        })
        {
            double R(int unpaid, float volume, int pocket) => OrderRun(modules, cfg, SinType.Greed, moral,
                intensity, loyalty, unpaid, runs, loot: 0, allyInDanger: false, volume: volume,
                order: "Attack", pocket: pocket).Rate * 100;
            Console.WriteLine($"  {label,-30} {R(3, 1f, 0),13:F0}% {R(3, 0.7f, full),21:F0}% {R(0, 0.7f, full),21:F0}%");
        }
        double camp = OrderRun(modules, cfg, SinType.Greed, MoralType.Vicious, 65f, 70f, 3, runs,
            loot: 0, allyInDanger: false, battle: false).Rate * 100;
        double campFar = OrderRun(modules, cfg, SinType.Greed, MoralType.Vicious, 65f, 70f, 3, runs,
            loot: 0, allyInDanger: false, battle: false, volume: 0.7f).Rate * 100;
        Console.WriteLine($"  лагерь, «иди», как сейчас в долгу: рядом {camp:F0}%, издали {campFar:F0}%"
                        + " (платы в лагере нет — только у алтаря склепа)");

        // Карган. Даль бьёт по нему не через гордость, а через верность:
        // далёкий приказ слышен тише (LoyaltyModule), а вблизи на «отходи»
        // в бою он стоит ровно на грани — половина положений туда, половина
        // сюда. Любая тишина перекидывает все.
        Console.WriteLine("\n  --- варианты для Каргана: «отходи» в бою (рядом / издали / край) ---");
        foreach (var (label, intensity, loyalty) in new[]
        {
            ("как сейчас: гордыня 90, верность 75", 90f, 75f),
            ("верность 85",                         90f, 85f),
            ("верность 95",                         90f, 95f),
            ("гордыня 75",                          75f, 75f),
        })
        {
            var rates = new List<string>();
            foreach (float v in new[] { 1f, 0.7f, 0.35f })
                rates.Add($"{OrderRun(modules, cfg, SinType.Pride, MoralType.Neutral, intensity, loyalty, 0, runs, loot: 0, allyInDanger: true, volume: v).Rate * 100,4:F0}%");
            Console.WriteLine($"  {label,-38} {string.Join(" /", rates)}");
        }
    }

    static void LootCheck()
    {
        Console.WriteLine("\n=== ДОБЫЧА: чего стоит труп ===");

        int bad = 0;
        void Check(bool ok, string what)
        {
            if (!ok) { bad++; Console.WriteLine($"  ПРОВАЛ: {what}"); }
        }

        // ── 1. Повторяемость ──
        // Тот же вход дважды обязан дать тот же выход. Раньше это
        // не выполнялось ни разу.
        foreach (var c in PrologueDead())
        {
            int a = BodyWorth.Gold(c.Shell, c.Soul());
            int b = BodyWorth.Gold(c.Shell, c.Soul());
            Check(a == b, $"{c.Name}: два одинаковых трупа дали {a} и {b}");
            Check(BodyWorth.Equipment(c.Shell, c.Soul())
               == BodyWorth.Equipment(c.Shell, c.Soul()),
                  $"{c.Name}: снаряжение не повторилось");
        }

        // ── 2. Охотники пролога ──
        Console.WriteLine($"  {"кто",-18} {"грех",-12} {"золото",7} {"важность",9}  снаряжение");

        double sum = 0;
        int min = int.MaxValue, max = 0;
        foreach (var c in PrologueDead())
        {
            var soul = c.Soul();
            int gold = BodyWorth.Gold(c.Shell, soul);
            string kit = BodyWorth.Equipment(c.Shell, soul) ?? "—";
            sum += gold;
            min = Math.Min(min, gold);
            max = Math.Max(max, gold);
            Console.WriteLine($"  {c.Name,-18} {c.Sin,-12} {gold,7} {gold / 10f,9:F2}  {kit}");
        }

        double avg = sum / PrologueDead().Length;
        const double WasAvg = 12.0;   // (5 + 19) / 2 при Random.Range(5, 20)

        Console.WriteLine($"\n  средняя за труп: {avg:F2}   было при жребии: {WasAvg:F2}   "
                        + $"сдвиг {(avg / WasAvg - 1) * 100:+0.0;-0.0}%");
        Console.WriteLine($"  разброс: {min}…{max}   было: 5…19 (но у одного и того же трупа)");

        // Средняя обязана остаться в пределах десятой части прежней,
        // иначе титулы придут заметно раньше или позже, а балансировать
        // их сейчас никто не просил.
        Check(Math.Abs(avg / WasAvg - 1) <= 0.10,
              $"средняя добыча уехала на {(avg / WasAvg - 1) * 100:F0}% — пороги титулов сдвинутся");

        // ── 3. Порог титула: сколько трупов до имени ──
        Console.WriteLine("\n  Сколько трупов до титула (средняя важность "
                        + $"{avg / 10:F2} за труп, было {WasAvg / 10:F2}):");
        Console.WriteLine($"    {"титул",-16} {"счёт",5} {"важность",9} {"трупов было",12} {"стало",7}");

        int idleCount = 0, lootRules = 0;

        foreach (var rule in TitleDatabase.Rules)
        {
            if (rule.MainDeed != DeedType.CollectMostLoot) continue;
            lootRules++;

            double wasN = Math.Ceiling(rule.RequiredImportance / (WasAvg / 10));
            double nowN = Math.Ceiling(rule.RequiredImportance / (avg / 10));

            Console.WriteLine($"    {rule.Title,-16} {rule.RequiredCount,5} "
                            + $"{rule.RequiredImportance,9:F0} {wasN,12:F0} {nowN,7:F0}");

            // Оба условия обязаны связывать. Счёт, набираемый втрое
            // раньше важности, — мёртвое поле: имя держит одна важность,
            // и второе условие можно было бы удалить, не заметив.
            //
            // Меряем отношение: за сколько трупов набирается счёт
            // и за сколько важность. Если они разъехались вдвое —
            // одно из двух ничего не решает.
            double byCount = rule.RequiredCount;
            double ratio = byCount / Math.Max(nowN, 1);
            if (ratio < 0.5 || ratio > 2.0) idleCount++;
        }

        if (idleCount > 0)
            Console.WriteLine($"\n  ПРОВАЛ: у {idleCount} из {lootRules} жадных титулов "
                            + "счёт и важность разъехались больше чем вдвое — "
                            + "одно из двух условий ничего не решает");

        // ── 4. Читается ли грех через добычу ──
        // Ради этого правка и стоит того: четыре вида охотников должны
        // отличаться добычей так же, как отличаются повадкой.
        var greedy = new Corpse("жадный", ShellType.Zombie, SinType.Greed, MoralType.Neutral, 80f, 1);
        var slothful = new Corpse("унылый", ShellType.Zombie, SinType.Sloth, MoralType.Neutral, 80f, 1);
        var generous = new Corpse("щедрый", ShellType.Zombie, SinType.Greed, MoralType.Neutral, -80f, 1);

        int gGold = BodyWorth.Gold(greedy.Shell, greedy.Soul());
        int sGold = BodyWorth.Gold(slothful.Shell, slothful.Soul());
        int vGold = BodyWorth.Gold(generous.Shell, generous.Soul());

        Console.WriteLine($"\n  жадный {gGold}   унылый {sGold}   щедрый {vGold}"
                        + $"   (одна оболочка, одна мораль)");

        Check(gGold > sGold, "жадный труп обязан быть богаче унылого");
        Check(gGold > vGold, "щедрый труп обязан быть беднее жадного — "
                           + "добродетель это та же шкала со знаком минус");
        Check(gGold >= sGold * 1.4, "разница между жадным и унылым слишком мала, "
                                  + "чтобы игрок её заметил");

        // ── 5. Оболочка ──
        Console.WriteLine($"\n  {"оболочка",-10} {"пусто",6} {"жадный 80",10} {"унылый 80",10}");
        foreach (ShellType sh in Enum.GetValues(typeof(ShellType)))
        {
            var blank = new SoulData("никакой", MoralType.Neutral, 1, new float[7]);
            int flat = BodyWorth.Gold(sh, blank);
            int gg = BodyWorth.Gold(sh, new SoulData("ж", SinType.Greed, MoralType.Neutral, 1, 80f));
            int ss = BodyWorth.Gold(sh, new SoulData("у", SinType.Sloth, MoralType.Neutral, 1, 80f));
            Console.WriteLine($"  {sh,-10} {flat,6} {gg,10} {ss,10}");
        }

        Check(BodyWorth.Gold(ShellType.Ghost,
                new SoulData("ж", SinType.Greed, MoralType.Neutral, 1, 100f)) == 0,
              "с призрака нечего взять: тела нет");

        // ── 6. Снаряжение ──
        // Прежний жребий оставлял трофей на трёх трупах из десяти.
        // Теперь его носят те, кому он что-то значил, — доля должна
        // остаться того же порядка, иначе опись отряда изменится.
        int withKit = 0, total = 0;
        foreach (SinType sin in Enum.GetValues(typeof(SinType)))
            foreach (float inten in new[] { -80f, -40f, 0f, 40f, 80f })
            {
                total++;
                if (BodyWorth.HasEquipment(ShellType.Zombie,
                        new SoulData("x", sin, MoralType.Neutral, 1, inten)))
                    withKit++;
            }

        double share = withKit * 100.0 / total;
        Console.WriteLine($"\n  трофей остаётся на {share:F0}% трупов по всей сетке "
                        + $"грех×сила (жребий давал 30%)");

        int kits = 0;
        foreach (var c in PrologueDead())
            if (BodyWorth.HasEquipment(c.Shell, c.Soul())) kits++;
        Console.WriteLine($"  из четырёх охотников пролога трофей несут: {kits}");

        Check(kits > 0, "ни один охотник пролога не несёт трофея — "
                      + "обучение снаряжению в доле 3 остаётся без предмета");
        Check(kits < PrologueDead().Length, "трофей несут все — он перестал что-либо значить");

        Console.WriteLine(bad == 0 ? "  Добыча: чисто." : $"  Добыча: провалов {bad}.");
    }


    // ──────────────────────────────────────────────────────────────
    //  РАЗВИЛКА и ВЫЛАЗКИ
    //
    //  Развилка обоза (docs/19-MISSIONS.md §4.1). Проверяется одно:
    //  предложение игрока обязано иногда выигрывать и иногда
    //  проигрывать. Всегда выигрывает — это приказ, и вся игра
    //  разваливается. Никогда — игрока нет за столом.
    //
    //  Тальи те же, что в BehaviorResolver.DecideMission, построчно.
    // ──────────────────────────────────────────────────────────────

    static MissionAction JunctionVote(List<IPersonalityModule> modules, SoulData soul,
        float loyalty, MissionAction? suggestion, List<MissionAction> options)
    {
        var w = new Warrior { Soul = soul, Loyalty = loyalty };
        var ctx = new MissionContext
        {
            HasInnocentVictims = true,
            HasTreasure = true,
            HasGuiltyParty = false,
            RecentMemories = new List<MemoryRecord>(),
            CarriedItems = new List<InventoryItem>(),
            HasSuggestion = suggestion.HasValue,
            SuggestedAction = suggestion ?? default
        };

        var scores = new Dictionary<MissionAction, float>();
        foreach (var a in options) scores[a] = 0f;

        var s = Soul.FromWarrior(w);
        foreach (var m in modules)
        {
            if (!(m is IMissionModule mm)) continue;
            foreach (var a in options) scores[a] += mm.EvaluateMission(s, ctx, a);
        }

        return scores.OrderByDescending(kv => kv.Value).First().Key;
    }

    static void JunctionCheck(AOSConfig cfg)
    {
        Console.WriteLine("\n=== РАЗВИЛКА: слушают ли предложение игрока ===");

        var modules = Modules();
        var options = Sinbinder.Crypt.JunctionCatalog.Options(Sinbinder.Crypt.Junction.Caravan);

        int bad = 0;
        void Check(bool ok, string what)
        {
            if (!ok) { bad++; Console.WriteLine($"  ПРОВАЛ: {what}"); }
        }

        Check(options.Count == 4, "у развилки обоза не четыре ответа");

        // ── 1. Что решает командир, когда его не просят ──
        Console.WriteLine($"  {"грех",-10} {"мораль",-9} сам решит");
        foreach (SinType sin in Enum.GetValues(typeof(SinType)))
            foreach (MoralType moral in new[] { MoralType.Vicious, MoralType.Neutral, MoralType.Pious })
            {
                var spectra = new float[7];
                spectra[(int)sin] = 70f;
                var soul = new SoulData("К", moral, 1, spectra);
                var own = JunctionVote(modules, soul, 50f, null, options);
                if (moral == MoralType.Neutral)
                    Console.WriteLine($"  {sin,-10} {moral,-9} {own}");
            }

        // ── 2. Слушают ли предложение ──
        // Считаем по всей сетке: 7 грехов × 3 морали × 4 предложения.
        int listened = 0, total = 0;
        var deaf = new List<string>();
        var obedient = new List<string>();

        foreach (SinType sin in Enum.GetValues(typeof(SinType)))
            foreach (MoralType moral in new[] { MoralType.Vicious, MoralType.Neutral, MoralType.Pious })
            {
                var spectra = new float[7];
                spectra[(int)sin] = 70f;
                var soul = new SoulData("К", moral, 1, spectra);

                int here = 0;
                foreach (var offer in options)
                {
                    total++;
                    if (JunctionVote(modules, soul, 50f, offer, options) == offer)
                    { listened++; here++; }
                }

                if (here == 0) deaf.Add($"{sin}/{moral}");
                if (here == options.Count) obedient.Add($"{sin}/{moral}");
            }

        double rate = listened * 100.0 / total;
        Console.WriteLine($"\n  предложение проходит в {rate:F0}% случаев "
                        + $"({listened} из {total})");
        Console.WriteLine($"  не слышат вовсе: {(deaf.Count == 0 ? "никто" : string.Join(", ", deaf))}");
        Console.WriteLine($"  слушаются во всём: {(obedient.Count == 0 ? "никто" : string.Join(", ", obedient))}");

        Check(rate > 25, "предложение почти никогда не проходит — игрока нет за столом");
        Check(rate < 90, "предложение проходит почти всегда — это приказ, а не искушение");
        Check(obedient.Count < 8, "слишком многие соглашаются на что угодно");

        // ── 3. Верность обязана что-то менять — но не всё ──
        //
        // Мерить это на самых злых парах («попроси праведника вырезать
        // обоз») бессмысленно: там верность обязана проигрывать, иначе
        // душа перестаёт быть душой. Меряем по всей сетке: у скольких
        // пар «кто × что предложили» ответ вообще меняется между
        // презрением и преданностью.
        int pairs = 0, flipped = 0;

        foreach (SinType sin in Enum.GetValues(typeof(SinType)))
            foreach (MoralType moral in new[] { MoralType.Vicious, MoralType.Neutral, MoralType.Pious })
            {
                var spectra = new float[7];
                spectra[(int)sin] = 70f;
                var soul = new SoulData("К", moral, 1, spectra);

                foreach (var offer in options)
                {
                    pairs++;
                    var cold = JunctionVote(modules, soul, 10f, offer, options);
                    var warm = JunctionVote(modules, soul, 90f, offer, options);
                    if (cold != warm) flipped++;
                }
            }

        double flipRate = flipped * 100.0 / pairs;
        Console.WriteLine($"\n  верность 10 → 90 меняет ответ у {flipRate:F0}% пар "
                        + $"({flipped} из {pairs})");

        // Кого именно она переубеждает — это и есть портрет ручки.
        Console.WriteLine($"  {"верность",9} {"жадный ← «пропустите»",-26} праведник ← «возьмите товар»");
        var greedy = new float[7];
        greedy[(int)SinType.Greed] = 70f;
        var greedySoul = new SoulData("Жадный", MoralType.Neutral, 1, greedy);
        var piousSoul = new SoulData("Праведник", MoralType.Pious, 1, new float[7]);

        foreach (float loyal in new[] { 10f, 30f, 50f, 70f, 90f })
        {
            var a = JunctionVote(modules, greedySoul, loyal, MissionAction.LetThemPass, options);
            var b = JunctionVote(modules, piousSoul, loyal, MissionAction.TakeGoodsSparePeople, options);
            Console.WriteLine($"  {loyal,9:F0} {a,-26} {b}");
        }

        Check(flipRate > 5, "верность не двигает решение нигде — "
                          + "ручка MissionLoyaltyWeight мертва");
        Check(flipRate < 60, "верность переубеждает почти всех — "
                           + "это приказ, а не голос");

        // ── 4. След на людях ──
        // Развилка без следа — это выбор из четырёх наград. Смешанный
        // отряд обязан расколоться за одну вылазку, а не за десять.
        Console.WriteLine($"\n  {"поступок",-24} {"благочестивый",14} {"ровный",8} {"порочный",10}");
        foreach (var act in options)
        {
            float p = Sinbinder.Crypt.Aftermath.LoyaltyShift(MoralType.Pious, act);
            float n = Sinbinder.Crypt.Aftermath.LoyaltyShift(MoralType.Neutral, act);
            float v = Sinbinder.Crypt.Aftermath.LoyaltyShift(MoralType.Vicious, act);
            Console.WriteLine($"  {act,-24} {p,14:+0.0;-0.0;0} {n,8:+0.0;-0.0;0} {v,10:+0.0;-0.0;0}");
        }

        float splitAfterMassacre =
            Sinbinder.Crypt.Aftermath.LoyaltyShift(MoralType.Vicious, MissionAction.TakeEverything)
          - Sinbinder.Crypt.Aftermath.LoyaltyShift(MoralType.Pious, MissionAction.TakeEverything);

        Console.WriteLine($"\n  резня разводит благочестивого и порочного "
                        + $"на {splitAfterMassacre:F0} за одну вылазку");

        Check(splitAfterMassacre >= 15f, "резня почти не разводит отряд — "
                                       + "след слишком тихий, чтобы игрок его заметил");
        Check(splitAfterMassacre <= 40f, "одна вылазка переворачивает отряд целиком");
        Check(Sinbinder.Crypt.Aftermath.LoyaltyShift(MoralType.Neutral, MissionAction.LetThemPass) == 0f,
              "ровному есть дело до отпущенного обоза — у ровного дела нет ни до чего");

        Console.WriteLine(bad == 0 ? "  Развилка: чисто." : $"  Развилка: провалов {bad}.");
    }

    static void ExpeditionEconomy()
    {
        Console.WriteLine("\n=== ВЫЛАЗКИ: сходится ли петля ===");
        Console.WriteLine("  Долг растёт на размер отряда по 10 за голову. "
                        + "Доход — добыча плюс то, что сняли с павших.");

        // Стражи строятся Expedition одинаково: скелеты, Vicious, грех
        // по кругу, сила 40 + 5·номер. Считаем по той же формуле, что
        // и игра, — через BodyWorth, а не своей.
        int GuardGold(int index) => BodyWorth.Gold(ShellType.Skeleton,
            new SoulData("Чужой", (SinType)(index % 7), MoralType.Vicious, 1, 40f + index * 5f));

        Console.WriteLine($"\n  {"точка",-24} {"отряд",6} {"стражи",7} {"добыча",7}"
                        + $" {"долг",6} {"всё",6} {"половина",9}");

        int profitable = 0, profitableHalf = 0;
        foreach (var m in Sinbinder.Crypt.MissionCatalog.All())
        {
            int prize = Sinbinder.Crypt.MissionCatalog.Coin(m.Prize);

            int all = 0, half = 0;
            for (int i = 0; i < m.Guards; i++)
            {
                all += GuardGold(i);
                if (i % 2 == 0) half += GuardGold(i);
            }

            int debt = m.Squad * 10;
            int net = prize + all - debt;
            int netHalf = prize + half - debt;
            if (net > 0) profitable++;
            if (netHalf > 0) profitableHalf++;

            Console.WriteLine($"  {m.Name,-24} {m.Squad,6} {m.Guards,7} {prize,7}"
                            + $" {debt,6} {net,+6} {netHalf,+9}");
        }

        Console.WriteLine($"\n  «всё» — если легла вся охрана; «половина» — "
                        + "если легла половина. Настоящий бой между ними.");
        Console.WriteLine($"  окупается при половине павших: {profitableHalf} из "
                        + $"{Sinbinder.Crypt.MissionCatalog.All().Length}");

        Console.WriteLine($"\n  прибыльных точек: {profitable} из "
                        + $"{Sinbinder.Crypt.MissionCatalog.All().Length}"
                        + "   (столбец «с павших» — потолок: столько выйдет, "
                        + "если ляжет вся охрана)");

        int bad = 0;
        if (profitable == 0)
        {
            bad++;
            Console.WriteLine("  ПРОВАЛ: ни одна вылазка не окупается — "
                            + "долг не гасится никогда, а рычаг казны нарисован");
        }
        if (profitable == Sinbinder.Crypt.MissionCatalog.All().Length)
        {
            bad++;
            Console.WriteLine("  ПРОВАЛ: окупается всё — долг перестал что-либо значить");
        }

        // Обоз обязан быть самым прибыльным: он единственная точка,
        // где богатство и опасность разошлись, и он же — искушение.
        var caravan = Sinbinder.Crypt.MissionCatalog.All()[0];
        int caravanNet = Sinbinder.Crypt.MissionCatalog.Coin(caravan.Prize)
                       + GuardGold(0) + GuardGold(1) - caravan.Squad * 10;
        foreach (var m in Sinbinder.Crypt.MissionCatalog.All())
        {
            if (m.Name == caravan.Name) continue;
            int f = 0;
            for (int i = 0; i < m.Guards; i++) f += GuardGold(i);
            int net = Sinbinder.Crypt.MissionCatalog.Coin(m.Prize) + f - m.Squad * 10;
            if (net >= caravanNet)
            {
                bad++;
                Console.WriteLine($"  ПРОВАЛ: {m.Name} выгоднее обоза ({net} против "
                                + $"{caravanNet}) — искушение перестало быть искушением");
            }
        }

        Console.WriteLine(bad == 0 ? "  Петля: чисто." : $"  Петля: провалов {bad}.");
    }


    // ──────────────────────────────────────────────────────────────
    //  МОМЕНТЫ
    //
    //  Автор заметил убегающего воина краем глаза. Значит движок
    //  производит ровно те моменты, ради которых игра затевалась,
    //  а показать их некому.
    //
    //  Показывать всё — то же самое, что не показывать ничего:
    //  решение принимается каждый тик. Замер отвечает на один вопрос:
    //  сколько строк и сколько наездов выйдет за бой при нынешнем
    //  отборе. Бой настоящий, тик за тиком, и приказа в нём нет —
    //  то есть это ровно тот случай, ради которого Moment заведён.
    // ──────────────────────────────────────────────────────────────

    // Production-linked regression: concise summaries do not replace the full replay.
    static int RetellingOutcomeChecks()
    {
        int bad = 0, count = 0;
        void Check(bool ok, string message)
        {
            count++;
            if (!ok) { bad++; Console.WriteLine("FAIL: " + message); }
        }
        BattleEvent Event(string id, string name, ActionType action, bool resolved = false)
            => new BattleEvent { ActorId = id, ActorName = name, Action = action, Resolved = resolved };
        var fail = Event("A", "Мясник", ActionType.Flee);
        var success = Event("A", "Мясник", ActionType.Flee, true);
        var namesake = Event("B", "Мясник", ActionType.Flee);
        var record = new BattleRecord();
        record.AddEvent(fail);
        record.AddEvent(namesake);
        record.AddEvent(Event("C", "Ловчий", ActionType.Loot));
        record.AddEvent(success);
        var picked = Sinbinder.Crypt.Retelling.Pick(record);
        Check(picked.Count == 3 && picked[0] == success && picked[1] == namesake,
            "confirmed outcome replaces failed attempt even after summary cap; namesakes remain distinct");
        Check(record.Events.Count == 4 && record.Events[0] == fail && !fail.Resolved,
            "selection must not rewrite full event history");
        Check(Sinbinder.Crypt.Retelling.Describe(fail).Contains("пытался сбежать, но не вырвался"),
            "failed escape must be described as failed");
        Check(Sinbinder.Crypt.Retelling.Describe(success).Contains("сбежал с поля боя"),
            "confirmed escape must be described as completed");
        var legacy = new BattleRecord();
        legacy.AddEvent(Event(null, "Кир", ActionType.Flee));
        legacy.AddEvent(Event(null, "Кир", ActionType.Flee, true));
        Check(Sinbinder.Crypt.Retelling.Pick(legacy).Count == 1 &&
              Sinbinder.Crypt.Retelling.Pick(legacy)[0].Resolved,
            "legacy records deduplicate by name and keep confirmed result");
        var mixed = new BattleRecord();
        mixed.AddEvent(Event(null, "Кир", ActionType.Flee));
        mixed.AddEvent(Event("known", "Кир", ActionType.Flee, true));
        Check(Sinbinder.Crypt.Retelling.Pick(mixed).Count == 2,
            "unknown legacy identity must not be attributed to known actor by name");
        var order = new BattleRecord();
        order.AddEvent(Event("D", "D", ActionType.Berserk));
        order.AddEvent(Event("A", "A", ActionType.Flee, true));
        order.AddEvent(Event("A", "A", ActionType.Flee));
        Check(Sinbinder.Crypt.Retelling.Pick(order).Select(e => e.Action)
                .SequenceEqual(new[] { ActionType.Flee, ActionType.Berserk }) &&
              Sinbinder.Crypt.Retelling.Pick(order)[0].Resolved,
            "louder actions first; later failed event cannot erase success");
        Console.WriteLine($"Retelling outcomes: {count - bad}/{count} PASS");
        return bad;
    }

    static void MomentsCheck(AOSConfig cfg)
    {
        Console.WriteLine("\n=== МОМЕНТЫ: сколько их за бой ===");

        var modules = Modules();
        int bad = 0;
        void Check(bool ok, string what)
        {
            if (!ok) { bad++; Console.WriteLine($"  ПРОВАЛ: {what}"); }
        }

        var words = new Dictionary<ActionType, int>();
        var scenes = new Dictionary<ActionType, int>();
        int ticks = 0, battles = 0, selfWilled = 0;

        for (int run = 0; run < 40; run++)
        {
            var r = new Random(1000 + run);
            var ours = new List<Warrior>();
            var theirs = new List<Warrior>();

            for (int i = 0; i < 6; i++)
            {
                ours.Add(new Warrior { Soul = MakeSoul(r, $"С{i}"), Loyalty = 40f + i * 8f });
                theirs.Add(new Warrior { Soul = MakeSoul(r, $"Ч{i}"), Loyalty = 50f });
            }

            var last = new Dictionary<Warrior, ActionType>();
            battles++;

            for (int round = 0; round < 40; round++)
            {
                if (ours.All(w => w.IsDead) || theirs.All(w => w.IsDead)) break;

                foreach (var w in ours.Where(x => !x.IsDead).ToList())
                {
                    var ctx = AutoBattleContext.Create(w, ours, theirs);
                    var outcome = Vote(modules, w, ctx, cfg, SquadStrategy.Balanced);
                    ticks++;

                    if (Moment.SelfWilled(ctx)) selfWilled++;

                    // Тот же затвор, что в AOSWarriorWrapper: объявляем
                    // начало поступка, а не каждый тик, пока он длится.
                    bool changed = !last.TryGetValue(w, out var prev)
                                || prev != outcome.Action;
                    last[w] = outcome.Action;
                    if (!changed) continue;

                    var decision = new Decision
                    {
                        Action = outcome.Action,
                        Hesitated = outcome.Hesitated
                    };

                    var loud = Moment.Worth(decision, ctx);
                    if (loud == Notice.Word)
                        words[outcome.Action] = words.GetValueOrDefault(outcome.Action) + 1;
                    else if (loud == Notice.Scene)
                        scenes[outcome.Action] = scenes.GetValueOrDefault(outcome.Action) + 1;
                }

                Fight(modules, theirs, ours, cfg, SquadStrategy.Aggressive);
            }
        }

        int wordTotal = words.Values.Sum();
        int sceneTotal = scenes.Values.Sum();

        Console.WriteLine($"  боёв {battles}, решений {ticks:N0}, "
                        + $"из них без приказа {selfWilled * 100.0 / Math.Max(ticks, 1):F0}%");
        Console.WriteLine($"\n  {"что объявлено",-22} {"за все бои",11} {"за один бой",12}");

        foreach (var kv in scenes.OrderByDescending(x => x.Value))
            Console.WriteLine($"  {kv.Key + " (камера)",-22} {kv.Value,11} "
                            + $"{kv.Value / (double)battles,12:F1}");

        foreach (var kv in words.OrderByDescending(x => x.Value))
            Console.WriteLine($"  {kv.Key + " (слово)",-22} {kv.Value,11} "
                            + $"{kv.Value / (double)battles,12:F1}");

        double perBattle = (wordTotal + sceneTotal) / (double)battles;
        Console.WriteLine($"\n  строк в журнал за бой: {perBattle:F1}");
        int kinds = Enum.GetValues(typeof(ActionType)).Cast<ActionType>()
                        .Count(a => Moment.Loudness(a) == Notice.Scene);

        Console.WriteLine($"  из них просятся на камеру: {sceneTotal / (double)battles:F1}"
                        + $"   (но тратится она на первый случай каждого рода, "
                        + $"то есть не больше {kinds} за бой)");

        Check(sceneTotal > 0, "ни один поступок не дошёл до камеры — "
                            + "правило не сработает никогда");
        Check(perBattle >= 1.0, "за бой объявляется меньше строки — "
                              + "игрок так и не узнает, что у воинов есть своя воля");
        Check(perBattle <= 25.0, $"{perBattle:F0} строк за бой — журнал станет "
                               + "водопадом, и читать его перестанут");

        // Рядовое обязано молчать: иначе объявляется дыхание.
        var plain = new Decision { Action = ActionType.Attack };
        var idle = new Decision { Action = ActionType.Idle };
        var ctxNone = TypicalContext();
        ctxNone.HasCommand = false;
        Check(Moment.Worth(plain, ctxNone) == Notice.None, "драка объявляется как поступок");
        Check(Moment.Worth(idle, ctxNone) == Notice.None, "стояние объявляется как поступок");

        // С приказом — молчим: у отказа своё событие, громче этого.
        var ctxCmd = TypicalContext();
        ctxCmd.HasCommand = true;
        var fled = new Decision { Action = ActionType.Flee };
        Check(Moment.Worth(fled, ctxCmd) == Notice.None,
              "побег при живом приказе объявляется дважды — и тут, и отказом");
        Check(Moment.Worth(fled, ctxNone) == Notice.Scene,
              "побег без приказа не доходит до камеры");

        // Ярус «слово» в автобое не срабатывает: там нет ни трупов,
        // ни умений на бюллетене. Значит проверить его боем нельзя —
        // проверяем прямо: у каждого поступка, который Moment берётся
        // объявить, обязано быть слово. Названный поступок без слова
        // даёт пустую строку в журнале, и молча.
        Console.WriteLine($"\n  {"поступок",-18} {"громкость",10}  {"подпись",-16} слово");
        int mute = 0, named = 0, longCaption = 0;

        foreach (ActionType act in Enum.GetValues(typeof(ActionType)))
        {
            var probe = new Decision { Action = act };
            var loud = Moment.Worth(probe, ctxNone);
            if (loud == Notice.None) continue;

            named++;
            string word = PhraseGenerator.Doing(act);
            string brief = PhraseGenerator.Short(act, ctxNone);

            bool ok = !string.IsNullOrWhiteSpace(word)
                   && !string.IsNullOrWhiteSpace(brief);
            if (!ok) mute++;

            // Подпись читают краем глаза за полсекунды. Три слова там
            // уже не подпись, а строка, и она проиграет бою.
            int count = string.IsNullOrWhiteSpace(brief)
                      ? 0 : brief.Split(' ').Length;
            if (count > 2) { longCaption++; }

            Console.WriteLine($"  {act,-18} {loud,10}  {(brief ?? "— НЕТ ПОДПИСИ"),-16} {word}");
        }

        Check(mute == 0, $"{mute} объявляемых поступков без слова или подписи — "
                       + "журнал напишет пустую строку, а экран пустое место");
        Check(longCaption == 0, $"{longCaption} подписей длиннее двух слов — "
                              + "их не прочитают, пока идёт бой");

        // Отход по приказу и побег без приказа обязаны называться
        // по-разному: разница между ними и есть предмет игры.
        var runner = new Warrior
        {
            Soul = new SoulData("Беглец", MoralType.Neutral, 1, new float[7]),
            Loyalty = 50f
        };
        var fleeDecision = new Decision { Action = ActionType.Flee, TopModule = "Fear" };

        string told = PhraseGenerator.LogLine(runner, ctxNone, fleeDecision);
        string ordered = PhraseGenerator.LogLine(runner, ctxCmd, fleeDecision);

        Console.WriteLine($"\n  без приказа: «{told}»");
        Console.WriteLine($"  по приказу:  «{ordered}»");

        Check(told != ordered, "побег без приказа и отход по приказу "
                             + "описываются одинаково — разница потеряна");
        Check(told.Contains("сбеж"), "побег без приказа не назван побегом");
        Check(named >= 5, "объявляемых поступков слишком мало: "
                        + "своеволие снова окажется незаметным");

        // ── 5. Пересказ вылазки ──
        // Бой, которого игрок не видел, до сих пор возвращал только
        // список выживших: запись боя заполнялась и не читалась никем.
        var record = new BattleRecord();
        void Log(string who, ActionType act)
            => record.AddEvent(new BattleEvent { ActorName = who, Action = act });

        Log("Марга", ActionType.Attack);
        Log("Ловчий", ActionType.Loot);
        Log("Кир", ActionType.Attack);
        Log("Мясник", ActionType.Flee);
        Log("Мясник", ActionType.Flee);      // то же самое второй раз
        Log("Марга", ActionType.SaveAlly);
        Log("Ловчий", ActionType.Loot);      // и это тоже

        var picked = Sinbinder.Crypt.Retelling.Pick(record);
        string story = Sinbinder.Crypt.Retelling.Tell(record);

        Console.WriteLine($"\n  пересказ: «{story}»");

        Check(picked.Count <= Sinbinder.Crypt.Retelling.Most,
              "пересказ длиннее трёх случаев — это протокол, а не рассказ");
        Check(picked.Count > 0, "из вылазки нечего пересказать");

        // Громкое вперёд. Проверяем не список поступков, а порядок
        // громкости: список меняется от решений автора — добыча вчера
        // была словом, сегодня камерой, — а правило «сначала громкое»
        // не меняется. Проверка, написанная по списку, ломается при
        // каждой такой правке и учит править проверку, а не код.
        var order = picked.Select(e => Moment.Loudness(e.Action)).ToList();
        Check(order.SequenceEqual(order.OrderByDescending(x => x)),
              "пересказ идёт не по громкости: тихое встало впереди громкого");
        Check(order[0] == Notice.Scene,
              "пересказ начинается с тихого, хотя громкое в бою было");

        Check(!picked.Any(e => e.Action == ActionType.Attack),
              "в пересказ попала драка — это и есть бой, а не случай в бою");

        int fleeTimes = picked.Count(e => e.Action == ActionType.Flee
                                       && e.ActorName == "Мясник");
        Check(fleeTimes <= 1, "один и тот же побег пересказан дважды");

        // Приказов на вылазке не отдают: побег — «сбежать», не «отступить».
        // А удался он или нет — разные строки: попытку не выдать за побег.
        Check(story.Contains("сбеж") && !story.Contains("отступ"),
              "побег на вылазке назван отходом — а приказов там не отдают");
        string Escape(bool done)
        {
            var one = new BattleRecord();
            one.AddEvent(new BattleEvent { ActorName = "Мясник", Action = ActionType.Flee, Resolved = done });
            return Sinbinder.Crypt.Retelling.Tell(one);
        }
        string escaped = Escape(true), tried = Escape(false);
        Console.WriteLine($"  побег удался: «{escaped}»; не удался: «{tried}»");
        Check(escaped.Contains("сбежал") && !escaped.Contains("пытал"),
              "удавшийся побег пересказан как попытка");
        Check(tried.Contains("пытал") && !tried.Contains("сбежал"),
              "неудавшийся побег выдан за удавшийся");

        Check(Sinbinder.Crypt.Retelling.Tell(null) == "",
              "пересказ пустой записи что-то выдумал");

        var dull = new BattleRecord();
        dull.AddEvent(new BattleEvent { ActorName = "Кир", Action = ActionType.Attack });
        Check(Sinbinder.Crypt.Retelling.Tell(dull) == "",
              "из боя, где все просто дрались, выжат рассказ");

        bad += RetellingOutcomeChecks();
        Console.WriteLine(bad == 0 ? "  Моменты: чисто." : $"  Моменты: провалов {bad}.");
    }

    /// <summary>
    /// Генератор воинов (docs/53-GENERATOR.md): образцы по каждому происхождению
    /// и сводка по тысяче отрядов по девять — разные ли выходят люди.
    ///   dotnet run -- генератор
    /// </summary>
    static void GeneratorReport()
    {
        foreach (SoulOrigin origin in Enum.GetValues(typeof(SoulOrigin)))
        {
            Console.WriteLine($"=== {origin} ===");
            var present = new List<string> { "Карган Старый Ворон", "Марга Копатель" };
            for (int i = 1; i <= 4; i++)
            {
                var k = WarriorGenerator.Make(i, origin, present);
                present.Add(k.Name);
                Console.WriteLine($"  {k.Name} — {Trades.Name(k.Trade)}, {k.Shell}, {k.Sin} + {k.Second}, {k.Moral}");
                Console.WriteLine($"    {k.Why}");
                Console.WriteLine($"    «{k.First}»");
                Console.WriteLine($"    {k.Seed?.Story}");
            }
        }

        int squads = 1000, size = 9, noNick = 0, dupName = 0, dupNick = 0;
        var sins = new Dictionary<SinType, int>();
        var nicks = new Dictionary<string, int>();
        for (int s = 0; s < squads; s++)
        {
            var present = new List<string>();
            var givenSeen = new HashSet<string>();
            var nickSeen = new HashSet<string>();
            for (int i = 0; i < size; i++)
            {
                var k = WarriorGenerator.Make(s * size + i + 1, (SoulOrigin)(i % 4), present);
                present.Add(k.Name);
                sins[k.Sin] = sins.TryGetValue(k.Sin, out var c) ? c + 1 : 1;
                if (string.IsNullOrEmpty(k.Nickname)) noNick++;
                else
                {
                    nicks[k.Nickname] = nicks.TryGetValue(k.Nickname, out var n) ? n + 1 : 1;
                    if (!nickSeen.Add(k.Nickname)) dupNick++;
                }
                if (!givenSeen.Add(k.Given)) dupName++;
            }
        }
        int total = squads * size;
        Console.WriteLine($"\n=== СВОДКА: {squads} отрядов по {size} ===");
        Console.WriteLine($"Грехи: {string.Join(", ", sins.OrderByDescending(x => x.Value).Select(x => $"{x.Key} {x.Value * 100 / total}%"))}");
        Console.WriteLine($"Прозвищ разных: {nicks.Count}; без прозвища: {noNick * 100.0 / total:F1}%");
        Console.WriteLine($"В одном отряде повторилось имя: {dupName}; прозвище: {dupNick}");
    }

    /// <summary>
    /// Автор, 27.11: «через сколько сгенерированных воинов появится похожий?» Воины рождаются тем же
    /// порядком, что на карте (WarriorGenerator.Make по номеру, все происхождения), душа — тем же
    /// конструктором, что в игре (грех, мораль, сила, история). Каждый проходит одни и те же 60 положений.
    /// Двойник «на панели» — тот же грех и тот же набор особенностей; «в поступках» — то же действие
    /// в 57 из 60 положений (95 %) и во всех 60.
    /// </summary>
    static void TwinsCheck(AOSConfig cfg)
    {
        var modules = Modules();
        var r = new Random(31337);
        var dummy = new Warrior { Soul = new SoulData("x", MoralType.Neutral, 1, new float[7]), Loyalty = 60f };
        var ctx = new List<DecisionContext>();
        for (int j = 0; j < 60; j++)
        {
            var c = MakeContext(r, dummy, r.NextDouble() < 0.5);
            c.EnemyIsHunter = c.NearbyEnemies > 0 && r.NextDouble() < 0.3;
            c.AllyDamagedRecently = c.NearbyAllies > 0 && r.NextDouble() < 0.3;
            ctx.Add(c);
        }

        const int maps = 100, size = 96;
        List<ActionType[]> lastActs = null, lastSeven = null;
        var first = new Dictionary<string, List<int>>();
        var share56 = new Dictionary<string, List<float>>();
        string[] kinds = { "на панели", "в поступках 95%", "в поступках 100%", "без особенностей 95%", "жители поля 95%", "все семь 95%", "все семь 100%" };
        foreach (var kk in kinds) { first[kk] = new List<int>(); share56[kk] = new List<float>(); }

        for (int m = 0; m < maps; m++)
        {
            var present = new List<string>();
            var panel = new List<string>();
            var acts = new List<ActionType[]>();
            var plain = new List<ActionType[]>();
            var field = new List<ActionType[]>();
            var seven = new List<ActionType[]>();
            var found = new Dictionary<string, int>();
            var twin56 = new Dictionary<string, bool[]>();
            foreach (var kk in kinds) twin56[kk] = new bool[56];
            for (int i = 0; i < size; i++)
            {
                var k = WarriorGenerator.Make(m * 1000 + i, (SoulOrigin)(i % 4), present);
                present.Add(k.Name);
                var traits = k.Seed?.NarrativePerks?.FindAll(p => Traits.Find(p.PerkName) != null) ?? new List<NarrativePerk>();
                panel.Add(k.Sin + ":" + string.Join("+", traits.Select(p => p.PerkName).OrderBy(x => x)));
                var w = new Warrior { Soul = new SoulData(k.Name, k.Sin, k.Moral, 1, k.Strength, k.Seed), Loyalty = 60f };
                var a = new ActionType[ctx.Count];
                var b = new ActionType[ctx.Count];
                var f = new ActionType[ctx.Count];
                // Жители поля (Residents.cs:226) и кузня склепа добавляют второй грех ×0,6 — сон и вылазки нет.
                var wf = new Warrior { Soul = new SoulData(k.Name, k.Sin, k.Moral, 1, k.Strength, k.Seed), Loyalty = 60f };
                wf.Soul.Set(k.Second, k.Strength * 0.6f);
                // Замысел автора: влияют все семь, главный сильнее всех. Остальные шесть — по номеру, до половины главного.
                var sr = new Random(k.Number * 7919 + 17);
                var sp = new float[7];
                for (int q = 0; q < 7; q++) sp[q] = (float)(sr.NextDouble() * k.Strength * 0.5);
                sp[(int)k.Sin] = k.Strength;
                var ws = new Warrior { Soul = new SoulData(k.Name, k.Moral, 1, sp, k.Seed), Loyalty = 60f };
                var g = new ActionType[ctx.Count];
                for (int j = 0; j < ctx.Count; j++)
                {
                    a[j] = Vote(modules, w, ctx[j], cfg, SquadStrategy.Balanced, traits).Action;
                    b[j] = Vote(modules, w, ctx[j], cfg, SquadStrategy.Balanced).Action;
                    f[j] = Vote(modules, wf, ctx[j], cfg, SquadStrategy.Balanced, traits).Action;
                    g[j] = Vote(modules, ws, ctx[j], cfg, SquadStrategy.Balanced, traits).Action;
                }
                acts.Add(a); plain.Add(b); field.Add(f); seven.Add(g);

                for (int p = 0; p < i; p++)
                {
                    int same = 0, samePlain = 0, sameField = 0, sameSeven = 0;
                    for (int j = 0; j < ctx.Count; j++) { if (acts[p][j] == a[j]) same++; if (plain[p][j] == b[j]) samePlain++; if (field[p][j] == f[j]) sameField++; if (seven[p][j] == g[j]) sameSeven++; }
                    var hit = new Dictionary<string, bool>
                    {
                        ["на панели"] = panel[p] == panel[i],
                        ["в поступках 95%"] = same >= 57,
                        ["в поступках 100%"] = same == ctx.Count,
                        ["без особенностей 95%"] = samePlain >= 57,
                        ["жители поля 95%"] = sameField >= 57,
                        ["все семь 95%"] = sameSeven >= 57,
                        ["все семь 100%"] = sameSeven == ctx.Count,
                    };
                    foreach (var kk in kinds)
                    {
                        if (!hit[kk]) continue;
                        if (!found.ContainsKey(kk)) found[kk] = i + 1;
                        if (i < 56) { twin56[kk][i] = true; twin56[kk][p] = true; }
                    }
                }
            }
            lastActs = acts; lastSeven = seven;
            foreach (var kk in kinds)
            {
                first[kk].Add(found.TryGetValue(kk, out var at) ? at : size + 1);
                share56[kk].Add(twin56[kk].Count(x => x) * 100f / 56);
            }
        }

        Console.WriteLine($"\n=== ДВОЙНИКИ: через сколько воинов появляется похожий ({maps} карт по {size}, 60 положений) ===");

        // Охотники Ордена (HunterSquadSpawner): 4 вида по кругу, у вида свои грех, мораль и сила; имя — по месту
        // в строю; особенности — по имени (Warrior.Stamp). Без жребия: в каждой игре те же люди.
        {
            string[] hn = { "Ансельм", "Бертрам", "Ульрих", "Готфрид", "Кунрад", "Ортвин", "Вольфрам", "Лотар", "Эберхард",
                            "Рупрехт", "Хаген", "Дитмар", "Гунтрам", "Адальберт", "Фолькмар", "Зигфрид" };
            string[] he = { "Рыжий", "Хромой", "Седой", "Рябой", "Щербатый", "Долговязый", "Лысый", "Бородатый" };
            var kindsH = new (Trade t, SinType s, MoralType m, float i)[]
            {
                (Trade.OrderHunter, SinType.Wrath, MoralType.Vicious, 60f), (Trade.Tracker, SinType.Envy, MoralType.Neutral, 45f),
                (Trade.Inquisitor, SinType.Pride, MoralType.Vicious, 55f), (Trade.Catcher, SinType.Greed, MoralType.Vicious, 50f),
            };
            int Stamp(string s) { unchecked { int h = (int)2166136261u; foreach (char ch in s) h = (h ^ ch) * 16777619; return h & 0x7fffffff; } }
            var hv = new List<ActionType[]>();
            int firstH = 0, twinsH = 0;
            const int raid = 24;
            for (int i = 0; i < raid; i++)
            {
                string name = hn[i % hn.Length] + (i / hn.Length == 0 ? "" : " " + he[(i / hn.Length - 1) % he.Length]);
                var kd = kindsH[i % kindsH.Length];
                var soul = new SoulData(name, kd.s, kd.m, 1, kd.i);
                soul.SetTrade(kd.t);
                var seed = new MemorySeed();
                Traits.Write(seed, Traits.Pick(TraitSoul.Of(soul, ShellType.Living), Stamp(name)));
                var tr = seed.NarrativePerks.FindAll(p => Traits.Find(p.PerkName) != null);
                var w = new Warrior { Soul = soul, Loyalty = 60f };
                var v = ctx.Select(c => Vote(modules, w, c, cfg, SquadStrategy.Balanced, tr).Action).ToArray();
                bool twin = hv.Any(o => o.Zip(v, (x, y) => x == y).Count(z => z) >= 57);
                if (twin) { twinsH++; if (firstH == 0) firstH = i + 1; }
                hv.Add(v);
            }
            Console.WriteLine($"  охотники Ордена: из {raid} подряд похож (57 из 60) на кого-то раньше — {twinsH}; первый такой — {firstH}-й; "
                            + "в каждой игре это те же люди с теми же особенностями");
        }
        foreach (var (label, all) in new[] { ("один грех", lastActs), ("все семь", lastSeven) })
        {
            int unanimous = 0;
            for (int j = 0; j < ctx.Count; j++)
            {
                var top = all.GroupBy(v => v[j]).Max(gr => gr.Count());
                if (top >= all.Count * 0.9) unanimous++;
            }
            Console.WriteLine($"  {label}: положений, где 90% людей поступают одинаково, — {unanimous} из {ctx.Count}");
        }
        foreach (var kk in kinds)
        {
            var s = first[kk].OrderBy(x => x).ToList();
            int Q(float q) => s[Math.Min(s.Count - 1, (int)(q * s.Count))];
            string n(int v) => v > size ? $">{size}" : v.ToString();
            Console.WriteLine($"  {kk,-22} первый двойник: обычно на {n(Q(0.5f))}-м (от {n(Q(0.1f))} до {n(Q(0.9f))}); "
                            + $"на карте в 56 человек с двойником {share56[kk].Average():F0}% людей");
        }
    }

    static void Main(string[] args)
    {
        Debug.Mute = true;
        if (args.Length > 0 && args[0] == "генератор") { GeneratorReport(); return; }
        if (args.Length == 1 && args[0] == "--trait-spectra")
        {
            Environment.ExitCode = TraitSpectrumChecks() == 0 ? 0 : 1;
            return;
        }
        if (args.Length == 1 && args[0] == "--retelling-outcomes")
        {
            Environment.ExitCode = RetellingOutcomeChecks() == 0 ? 0 : 1;
            return;
        }
        int n = args.Length > 0 && int.TryParse(args[0], out var asked) ? asked : 200000;
        var cfg = ScriptableObject.CreateInstance<AOSConfig>();
        ApplyAsset(cfg);

        // Модули читают конфиг через Resources.Load в своих конструкторах.
        // Регистрируем наш экземпляр, иначе каждый создаст запасной
        // и правки весов на стенде не дойдут до голосования.
        UnityEngine.Resources.Register(cfg);
        if ((args.Length > 0 && args[0] == "двойники") || Environment.GetEnvironmentVariable("SINBINDER_TWINS") == "1")
        { TwinsCheck(cfg); return; }

        // Секции перебора весов правят cfg на месте и не возвращают его
        // обратно — всё, что идёт после них, считалось бы на объедках
        // последнего варианта. Снимок берём здесь, восстанавливаем перед
        // замерами, которые обязаны видеть настоящий конфиг.
        var snapshot = (
            cfg.MaxVoice, cfg.HesitationShare,
            cfg.FearFleeLowHpBonus, cfg.FearFleeDangerMultiplier,
            cfg.FearFleeSurroundedBonus, cfg.LoyaltyObeySinMultiplier);

        Console.WriteLine($"=== ОСНОВНОЙ ПРОГОН: {n:N0} голосований ===");
        Console.WriteLine($"MaxVoice={cfg.MaxVoice}  HesitationShare={cfg.HesitationShare}  "
                        + $"StrategyScale={cfg.StrategyScale}\n");

        var b = Run(n, cfg, SquadStrategy.Balanced, 1);
        Console.WriteLine($"Действия:  {Pct(b.Actions, b.N)}");
        Console.WriteLine($"Голоса:    {Pct(b.Voices, b.Voices.Values.Sum())}");
        Console.WriteLine($"Колебание: {b.HesitationRate * 100:F1}%");
        Console.WriteLine($"Отказы при приказе: {b.RefusalRate * 100:F1}%  "
                        + $"(решений с приказом: {b.WithCmd:N0})");
        Console.WriteLine($"  из них воин всё же сделал требуемое: "
                        + $"{b.RefusedButAligned * 100.0 / Math.Max(b.Refused, 1):F1}% "
                        + $"→ настоящих отказов {(b.Refused - b.RefusedButAligned) * 100.0 / Math.Max(b.WithCmd, 1):F1}%\n");

        Console.WriteLine("=== ПОТОЛОК ГОЛОСА: как он меняет картину ===");
        Console.WriteLine($"{"MaxVoice",9} {"отказы",8} {"колеб.",8} {"SaveAlly",9} {"Flee",7} {"Страх",7}");
        foreach (float mv in new float[] { 0, 40, 60, 80, 100, 120, 160, 250 })
        {
            cfg.MaxVoice = mv;
            var t = Run(n / 4, cfg, SquadStrategy.Balanced, 2);
            int save = t.Actions.TryGetValue(ActionType.SaveAlly, out var sv) ? sv : 0;
            int flee = t.Actions.TryGetValue(ActionType.Flee, out var fl) ? fl : 0;
            int fear = t.Voices.TryGetValue("Fear", out var fr) ? fr : 0;
            Console.WriteLine($"{(mv == 0 ? "нет" : mv.ToString("F0")),9} "
                + $"{t.RefusalRate * 100,7:F1}% {t.HesitationRate * 100,7:F1}% "
                + $"{save * 100.0 / t.N,8:F1}% {flee * 100.0 / t.N,6:F1}% "
                + $"{fear * 100.0 / Math.Max(t.Voices.Values.Sum(), 1),6:F1}%");
        }
        cfg.MaxVoice = 120f;

        Console.WriteLine("\n=== УСТАНОВКИ ОТРЯДА: работает ли рычаг ===");
        Console.WriteLine($"{"установка",20} {"отказы",8} {"SaveAlly",9} {"Attack",8} {"Loot",7} {"Flee",7}");
        foreach (var s in new[] { SquadStrategy.Balanced, SquadStrategy.Aggressive,
                                  SquadStrategy.Defensive, SquadStrategy.Cautious,
                                  SquadStrategy.LootFocused, SquadStrategy.Focused })
        {
            var t = Run(n / 4, cfg, s, 3);
            double P(ActionType a) => (t.Actions.TryGetValue(a, out var v) ? v : 0) * 100.0 / t.N;
            Console.WriteLine($"{SquadOrders.Name(s),20} {t.RefusalRate * 100,7:F1}% "
                + $"{P(ActionType.SaveAlly),8:F1}% {P(ActionType.Attack),7:F1}% "
                + $"{P(ActionType.Loot),6:F1}% {P(ActionType.Flee),6:F1}%");
        }

        Console.WriteLine("\n=== ПОДБОР ВЕСОВ: перебор по трём осям ===");
        Console.WriteLine("цель: отказы 20-30%, ни одно действие выше 35%, "
                        + "ни один голос выше 25%, колебание 5-12%\n");

        float fearHp0 = cfg.FearFleeLowHpBonus;
        float fearDanger0 = cfg.FearFleeDangerMultiplier;
        float fearSurr0 = cfg.FearFleeSurroundedBonus;
        float loyalty0 = cfg.LoyaltyObeySinMultiplier;
        float maxVoice0 = cfg.MaxVoice;

        var results = new List<(double score, float fear, float loyal, float mv, Tally t)>();

        foreach (float fearScale in new float[] { 1.0f, 0.7f, 0.5f, 0.35f, 0.25f })
        foreach (float loyal in new float[] { 0.5f, 1.0f, 1.5f, 2.0f, 3.0f })
        foreach (float mv in new float[] { 60f, 80f, 120f })
        {
            cfg.FearFleeLowHpBonus = fearHp0 * fearScale;
            cfg.FearFleeDangerMultiplier = fearDanger0 * fearScale;
            cfg.FearFleeSurroundedBonus = fearSurr0 * fearScale;
            cfg.LoyaltyObeySinMultiplier = loyal;
            cfg.MaxVoice = mv;

            var t = Run(n / 8, cfg, SquadStrategy.Balanced, 7);

            double refus = t.RefusalRate;
            double topAction = t.Actions.Values.Max() * 1.0 / t.N;
            double topVoice = t.Voices.Count == 0 ? 1 :
                              t.Voices.Values.Max() * 1.0 / t.Voices.Values.Sum();
            double hes = t.HesitationRate;

            // Штраф за отклонение от каждой цели. Отказы весят вдвое:
            // это центральное число игры.
            double score =
                2.0 * Math.Abs(refus - 0.25) / 0.25
                + Math.Max(0, topAction - 0.35) / 0.35
                + Math.Max(0, topVoice - 0.25) / 0.25
                + Math.Max(0, Math.Abs(hes - 0.085) - 0.035) / 0.085;

            results.Add((score, fearScale, loyal, mv, t));
        }

        Console.WriteLine($"{"Страх×",7} {"Верн.",6} {"Потол.",7} | {"отказы",7} {"колеб.",7} "
                        + $"{"верх.дейст.",12} {"верх.голос",11}");
        foreach (var r in results.OrderBy(x => x.score).Take(8))
        {
            var t = r.t;
            var topA = t.Actions.OrderByDescending(kv => kv.Value).First();
            var topV = t.Voices.OrderByDescending(kv => kv.Value).First();
            Console.WriteLine($"{r.fear,7:F2} {r.loyal,6:F1} {r.mv,7:F0} | "
                + $"{t.RefusalRate * 100,6:F1}% {t.HesitationRate * 100,6:F1}% "
                + $"{topA.Key + " " + (topA.Value * 100.0 / t.N).ToString("F0") + "%",12} "
                + $"{topV.Key + " " + (topV.Value * 100.0 / t.Voices.Values.Sum()).ToString("F0") + "%",11}");
        }

        var best = results.OrderBy(x => x.score).First();
        cfg.FearFleeLowHpBonus = fearHp0 * best.fear;
        cfg.FearFleeDangerMultiplier = fearDanger0 * best.fear;
        cfg.FearFleeSurroundedBonus = fearSurr0 * best.fear;
        cfg.LoyaltyObeySinMultiplier = best.loyal;
        cfg.MaxVoice = best.mv;

        Console.WriteLine($"\nЛУЧШЕЕ: Страх×{best.fear:F2} "
            + $"(бонусы {fearHp0 * best.fear:F0}/{fearDanger0 * best.fear:F0}/{fearSurr0 * best.fear:F0}), "
            + $"верность {best.loyal:F1}, потолок {best.mv:F0}");

        var final = Run(n, cfg, SquadStrategy.Balanced, 11);
        Console.WriteLine($"  действия: {Pct(final.Actions, final.N)}");
        Console.WriteLine($"  голоса:   {Pct(final.Voices, final.Voices.Values.Sum())}");
        Console.WriteLine($"  отказы {final.RefusalRate * 100:F1}%, "
                        + $"колебание {final.HesitationRate * 100:F1}%");

        Console.WriteLine("\n  установки на подобранных весах:");
        foreach (var st in new[] { SquadStrategy.Defensive, SquadStrategy.Focused,
                                   SquadStrategy.Aggressive, SquadStrategy.Cautious })
        {
            var t = Run(n / 8, cfg, st, 12);
            double P(ActionType a) => (t.Actions.TryGetValue(a, out var v) ? v : 0) * 100.0 / t.N;
            Console.WriteLine($"    {SquadOrders.Name(st),-20} отказы {t.RefusalRate * 100,5:F1}%  "
                + $"SaveAlly {P(ActionType.SaveAlly),4:F1}%  Attack {P(ActionType.Attack),4:F1}%  "
                + $"Flee {P(ActionType.Flee),4:F1}%");
        }

        Console.WriteLine("\n=== ИМЕНОВАННЫЕ ВАРИАНТЫ ===");
        Console.WriteLine($"{"вариант",26} {"отказы",8} {"колеб.",7} {"Flee",6} {"Obey",6} {"верх.голос",12}");
        foreach (var v in new (string name, float fear, float loyal, float mv)[] {
            ("применено сейчас",      0.35f, 2.5f,  80f),
            ("верность 3.0",          0.35f, 3.0f,  80f),
            ("верность 3.5",          0.35f, 3.5f,  80f),
            ("верность 4.0",          0.35f, 4.0f,  80f),
            ("верность 5.0",          0.35f, 5.0f,  80f),
            ("верность 4.0, Страх 0.25", 0.25f, 4.0f, 80f) })
        {
            cfg.FearFleeLowHpBonus = fearHp0 * v.fear;
            cfg.FearFleeDangerMultiplier = fearDanger0 * v.fear;
            cfg.FearFleeSurroundedBonus = fearSurr0 * v.fear;
            cfg.LoyaltyObeySinMultiplier = v.loyal;
            cfg.MaxVoice = v.mv;
            var t = Run(n / 3, cfg, SquadStrategy.Balanced, 21);
            double P(ActionType a) => (t.Actions.TryGetValue(a, out var x) ? x : 0) * 100.0 / t.N;
            var tv = t.Voices.OrderByDescending(kv => kv.Value).First();
            Console.WriteLine($"{v.name,26} {t.RefusalRate * 100,7:F1}% {t.HesitationRate * 100,6:F1}% "
                + $"{P(ActionType.Flee),5:F1}% {P(ActionType.ObeyCommand),5:F1}% "
                + $"{tv.Key + " " + (tv.Value * 100.0 / t.Voices.Values.Sum()).ToString("F0") + "%",12}");
        }

        Prophecy(cfg, n);
        AutoBattle(cfg, n);
        Rumours();
        (cfg.MaxVoice, cfg.HesitationShare,
         cfg.FearFleeLowHpBonus, cfg.FearFleeDangerMultiplier,
         cfg.FearFleeSurroundedBonus, cfg.LoyaltyObeySinMultiplier) = snapshot;

        LeadershipCheck();
        HomecomingCheck(cfg);
        CampFocusCheck();
        TransparencyCheck();
        ClarityFlagsCheck();
        CommitmentCheck();
        GenderCheck();
        BodyMotionCheck();
        FallenCheck();
        SoulDecayCheck();
        ExpeditionCheck(cfg);
        CampUnderOrderCheck(cfg);
        PunishmentCheck(cfg);
        VoiceCheck(cfg);
        CampCheck();
        CommandsCheck(cfg);
        PocketCheck(cfg);
        SwitchesTogetherCheck(cfg);
        ProvocationCheck(cfg);
        ReasonCheck(cfg);
        PrideVoiceCheck(cfg);
        VirtueHalvesCheck(cfg);
        EnglishCheck(cfg);
        FearSweep(cfg);
        MoralityCheck(cfg);
        SensitivityCheck(cfg);
        TraitsCheck(cfg);
        DisobeyDragSweep(cfg);
        SkillsCheck(cfg);
        ShellsCheck();
        CombatCheck();
        LootCheck();
        TitleCheck();
        NamingCheck();
        DreamGuardsCheck();
        RaisedAgainCheck();
        JunctionCheck(cfg);
        MomentsCheck(cfg);
        ExpeditionEconomy();
        Missions(cfg);
        Saturation(cfg);
        CapComparison(Math.Min(n, 50000), cfg);

        Console.WriteLine("\n=== ПОРОГ КОЛЕБАНИЯ ===");
        foreach (float hs in new float[] { 0.05f, 0.10f, 0.15f, 0.20f, 0.30f })
        {
            cfg.HesitationShare = hs;
            var t = Run(n / 8, cfg, SquadStrategy.Balanced, 4);
            Console.WriteLine($"  доля {hs:F2} → колебание {t.HesitationRate * 100:F1}%, "
                            + $"отказы {t.RefusalRate * 100:F1}%");
        }
    }
}
