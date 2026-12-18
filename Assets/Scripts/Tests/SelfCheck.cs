// Assets/Scripts/Tests/SelfCheck.cs
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using Sinbinder.AOS;
using Sinbinder.Core;
using Sinbinder.Gameplay;
using Sinbinder.Inventory;

namespace Sinbinder.Tests
{
    /// <summary>
    /// Самопроверка движка.
    ///
    /// Проверяет то, что можно проверить без сцены, без ассетов и без
    /// человека: спектры, перенос старых душ, распад, связывание
    /// с оболочкой, искушения, геометрию спины, правила голосования
    /// и правила текста.
    ///
    /// Зачем это здесь. Игра пишется вечерами, компилятор есть только
    /// у автора, а логика личности такая, что ошибку в ней не видно
    /// глазами: воин просто ведёт себя чуть иначе, и понять, баг это
    /// или характер, нельзя. Самопроверка отвечает на этот вопрос
    /// за секунду.
    ///
    /// Отдельно проверяется правило, которое иначе не проверяется
    /// ничем: игрок никогда не видит цифр. Это требование диздока,
    /// и оно ломается одной случайной интерполяцией в строке.
    ///
    /// Запуск: меню Sinbinder → Проверить движок, либо компонент
    /// SelfCheckRunner на любом объекте сцены.
    /// </summary>
    public static class SelfCheck
    {
        public class Report
        {
            public int Passed;
            public readonly List<string> Failures = new();
            public bool Ok => Failures.Count == 0;
            public int Total => Passed + Failures.Count;

            public override string ToString()
            {
                var sb = new StringBuilder();
                sb.AppendLine(Ok
                    ? $"ПРОВЕРКА ДВИЖКА: пройдено {Passed} из {Total}."
                    : $"ПРОВЕРКА ДВИЖКА: провалено {Failures.Count} из {Total}.");
                foreach (var f in Failures) sb.AppendLine("  ✗ " + f);
                return sb.ToString().TrimEnd();
            }
        }

        private static Report _report;
        private static readonly List<GameObject> _temp = new();

        public static Report RunAll()
        {
            _report = new Report();
            _temp.Clear();

            try
            {
                Spectra();
                Migration();
                Copying();
                Decay();
                Shells();
                Temptation();
                Geometry();
                Narration();
                ReturnRules();
                SaveCoverage();
                Voting();
                Commanding();
                Epilogue();
                Approach();
                Ladder();
                Spoils();
                Saving();
                SavingCryptSandbox();
                SavingCryptSquad();
                SavingExpeditionCondition();
                SavingEquipment();
                SavingCustody();
                Bodies();
                Blows();
                Gear();
                Pocket();
                DebtInHand();
                PaydayInPerson();
                Provoke();
                ReasonByContrast();
                DreamBench();
                PrideHalves();
                ChestStore();
                LootToHands();
                CampSpots();
                CampTalkLines();
                ContextualTalkLines();
                PatrolAndRush();
                Titles();
                Pursuit();
                Sides();
                HunterGoals();
                Roster();
                Pausing();
                RaidPart();
                MusicMap();
                VoiceOfSinbinder();
                Fog();
                OverheadNearLens();
                DialoguePairFraming();
                ExitMarkerPlace();
                PlaceMarkerFit();
                HeraldLines();
                SatchelJars();
                PunishmentNights();
                RatBannerHands();
                Thoughts();
                CryptWelcome();
                FloorOnSight();
                WindowsHush();
                TextRules();
                NamesAndCases();
                VirtueHalves();
                Translation();
                Lessons();
            }
            catch (Exception e)
            {
                Fail($"проверка сорвалась на исключении: {e.GetType().Name}: {e.Message}");
            }
            finally
            {
                foreach (var go in _temp)
                    if (go != null) UnityEngine.Object.DestroyImmediate(go);
                _temp.Clear();
            }

            return _report;
        }

        /// <summary>Разный рост и формат экрана: оба торса помещаются между полосами и рядом с меню.</summary>
        private static void DialoguePairFraming()
        {
            var go = new GameObject("Проверка общего плана");
            _temp.Add(go);
            var camera = go.AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = false;
            camera.fieldOfView = 36f;
            var a = new Bounds(new Vector3(-1f, 0.9f, 0.5f), new Vector3(0.55f, 1.2f, 0.55f));
            var b = new Bounds(new Vector3(2f, 1.5f, -0.6f), new Vector3(1f, 2f, 1f));
            foreach (float aspect in new[] { 9f / 16f, 1f, 16f / 9f, 32f / 9f })
                foreach (bool menu in new[] { false, true })
                    foreach (var side in new[] { Vector3.forward, Vector3.right, new Vector3(1f, 0f, -1f) })
                    {
                        camera.aspect = aspect;
                        Dialogue.DialogueCameraController.ComposePair(a, b, side, camera.fieldOfView, aspect,
                            menu, out var from, out var look);
                        camera.transform.SetPositionAndRotation(from, Quaternion.LookRotation(look - from));
                        bool fits = true;
                        foreach (var body in new[] { a, b })
                            for (int corner = 0; corner < 8; corner++)
                            {
                                var offset = new Vector3((corner & 1) == 0 ? -body.extents.x : body.extents.x,
                                    (corner & 2) == 0 ? -body.extents.y : body.extents.y,
                                    (corner & 4) == 0 ? -body.extents.z : body.extents.z);
                                var p = camera.WorldToViewportPoint(body.center + offset);
                                fits &= p.z > 0f && p.x >= 0.05f && p.x <= (menu ? 0.55f : 0.95f)
                                    && p.y >= 0.19f && p.y <= 0.81f;
                            }
                        Check(fits, $"камера разговора: оба собеседника в кадре, формат {aspect:F2}, меню {menu}, сторона {side}");
                    }
        }

        // ================= правки 24 сентября =================
        //
        // Одиннадцать правок одного дня по жалобам автора из живой игры
        // (14-HANDOFF §56–67). Каждая проверка ниже ловит ровно ту беду,
        // что была: верни старое поведение — и она провалится.
        //
        // Идёт в редакторе, не в игре: Awake у компонентов не зовётся,
        // поэтому проверяется то, что от него не зависит, — свойства,
        // прямые вызовы и закрытое через отражение.

        /// <summary>
        /// Одна правда о здоровье (§58, §60). У воина была своя полоса,
        /// которую бой не трогал: убитый оставался жив для души, раненый —
        /// цел, лечение уходило в пустоту.
        /// </summary>
        /// <summary>
        /// Удар и защита (§60.4, решение автора 24 сентября): от оболочки
        /// плюс от вещей в руках; защита гасит долю, а не вычитает.
        /// Выключено — бой прежний.
        /// </summary>
        private static void Blows()
        {
            bool was = CombatMath.Enabled;

            try
            {
                Near(CombatMath.Absorb(5f, 0f), 5f, "без защиты удар доходит целиком");
                Near(CombatMath.Absorb(8f, CombatMath.Scale), 4f, "защита, равная мере, гасит половину");
                Check(CombatMath.Absorb(5f, 4f) < CombatMath.Absorb(5f, 1f)
                      && CombatMath.Absorb(5f, 1000f) > 0f,
                      "крепче — меньше доходит, но удар не гаснет целиком");

                var bone = NewObject("Удар").AddComponent<Warrior>();
                bone.Initialize(new SoulData("Удар", SinType.Wrath, MoralType.Neutral, 5, 50f),
                    ShellType.Skeleton, new RelationshipSystem(null));
                var young = NewObject("Молодой").AddComponent<Warrior>();
                young.Initialize(new SoulData("Молодой", SinType.Wrath, MoralType.Neutral, 1, 50f),
                    ShellType.Skeleton, new RelationshipSystem(null));
                Near(bone.Attack, young.Attack, "уровень удара не прибавляет — уровней нет");
                Near(bone.Defense, young.Defense, "уровень защиты не прибавляет");

                float attack = bone.Attack, defense = bone.Defense;
                foreach (var item in Inventory.TrophyCatalog.Chest()) bone.Give(item);
                Check(bone.Attack > attack, "топор из сундука прибавляет удара тому, кто его несёт");
                Check(bone.Defense > defense, "кольчужный ворот прибавляет защиты");

                var body = bone.gameObject.AddComponent<Damageable>();
                CombatMath.Enabled = true;
                float before = body.HP;
                body.TakeDamage(10f, null);
                Near(before - body.HP, CombatMath.Absorb(10f, bone.Defense),
                     "тело гасит удар своей защитой — один раз, а не дважды");

                CombatMath.Enabled = false;
                before = body.HP;
                body.TakeDamage(10f, null);
                Near(before - body.HP, 10f, "выключено — удар доходит как прежде");
            }
            finally
            {
                CombatMath.Enabled = was;
            }
        }

        /// <summary>
        /// Обмен вещами (docs/34-GEAR.md): воин отвечает как душа — может
        /// не взять и не отдать; места, а не руки; всё словами.
        /// </summary>
        private static void Gear()
        {
            var sloth = MakeWarrior("Лень", SinType.Sloth, 70f);
            var wrath = MakeWarrior("Ярость", SinType.Wrath, 70f);
            var greed = MakeWarrior("Скупость", SinType.Greed, 80f);

            var axe = new InventoryItem("Топор", "", ItemType.Equipment, attack: 2f);
            var collar = new InventoryItem("Ворот", "", ItemType.Equipment, defense: 2f);
            var coin = new InventoryItem("Монета", "", ItemType.Artifact);

            Check(!SquadGear.WillTake(sloth, collar, out _), "унылый не берёт лишнего");
            Check(SquadGear.WillTake(wrath, axe, out string glad) && glad == "берёт охотно",
                  "гневный рад оружию");
            Check(!SquadGear.WillTake(wrath, collar, out _), "гневный не носит того, чем нельзя ударить");

            greed.Give(coin);
            Check(!SquadGear.WillGive(greed, coin, out _), "жадный не отдаёт ценного");
            Check(greed.Drop(coin) && greed.Carried.Count == 0, "выпустить из рук можно");

            // Места, а не руки (решение автора 24 сентября): одно место —
            // одна вещь, на занятое — замена, и ничто не складывается.
            var calm = MakeWarrior("Покой", SinType.Envy, 30f);
            float bare = calm.Attack;
            var first = new InventoryItem("Первый топор", "", ItemType.Equipment, attack: 2f);
            var second = new InventoryItem("Второй топор", "", ItemType.Equipment, attack: 2f);
            var third = new InventoryItem("Третий топор", "", ItemType.Equipment, attack: 4f);
            Check(calm.Give(first) && calm.Worn(GearSlot.Weapon) == first, "первое оружие — в руку");
            Check(calm.Give(second) && calm.Worn(GearSlot.Offhand) == second, "второе — во вторую руку");
            Near(calm.Attack, bare + 2f + 2f * CombatMath.OffhandShare, "вторая рука бьёт слабее главной");
            Check(!calm.Give(third), "третьему оружию места нет: три топора не бьют как три");
            Check(SquadGear.Place(calm, third, out _, out var weaker) && weaker == second,
                  "третье оружие сменяет слабейшее");
            Check(SquadGear.WillTake(calm, third, out string swap) && swap.Contains("взамен"),
                  "о замене сказано до передачи");

            var store = NewObject("Запасы").AddComponent<PlayerInventory>();
            store.AddItem(third);
            Check(SquadGear.Hand(calm, third, store, out _)
                  && calm.Worn(GearSlot.Weapon) == third && calm.Worn(GearSlot.Offhand) == first
                  && store.GetAllItems().Contains(second) && !store.GetAllItems().Contains(third),
                  "сменённое возвращается в запасы, лучшее — в главной руке");

            // Сравнение с тем, что на месте, — словами (разбор, п. 7).
            var blunt = new InventoryItem("Тупой нож", "", ItemType.Equipment, attack: 1f);
            Check(SquadGear.Compare(calm, blunt).StartsWith("бьёт слабее")
                  && !Regex.IsMatch(SquadGear.Compare(calm, blunt), "[0-9]"),
                  "слабое оружие названо слабее того, что сменит, — без чисел");

            var helm = new InventoryItem("Шлем", "", ItemType.Equipment, defense: 1f, slot: GearSlot.Head);
            var helm2 = new InventoryItem("Второй шлем", "", ItemType.Equipment, defense: 3f, slot: GearSlot.Head);
            Check(calm.Give(helm) && !calm.Give(helm2), "второй шлем поверх первого не надеть");
            Check(SquadGear.Place(calm, helm2, out _, out var was) && was == helm, "второй шлем — замена первого");

            var shield = new InventoryItem("Щит", "", ItemType.Equipment, defense: 2f, slot: GearSlot.Offhand);
            Check(SquadGear.Place(calm, shield, out var where, out var gone)
                  && where == GearSlot.Offhand && gone == first, "щит встаёт вместо второго оружия");
            Check(!calm.Give(new InventoryItem("Монеты", "", ItemType.Gold, 5)), "золото не надевают");

            // Кто своего не отдаёт, тот и не меняет. Унылому лишнего
            // не надо, а сменить одно на другое — не лишнее.
            var proud = MakeWarrior("Спесь", SinType.Pride, 80f);
            proud.Give(new InventoryItem("Свой меч", "", ItemType.Equipment, attack: 1f));
            proud.Give(new InventoryItem("Свой щит", "", ItemType.Equipment, defense: 1f, slot: GearSlot.Offhand));
            Check(!SquadGear.WillTake(proud, new InventoryItem("Чужой меч", "", ItemType.Equipment, attack: 3f), out _),
                  "гордец своего оружия не сменит");

            sloth.Give(new InventoryItem("Старый ворот", "", ItemType.Equipment, defense: 1f));
            Check(SquadGear.WillTake(sloth, collar, out _), "унылый сменить согласен — это не лишнее");

            Check(!Regex.IsMatch(SquadGear.GoldWord(57) + SquadGear.Effect(axe) + SquadGear.Effect(collar), "[0-9]"),
                  "казна и вещи — словами, без чисел");
        }

        /// <summary>
        /// Личный карман (docs/34-GEAR.md §9.3): жадный делит найденное
        /// сам, но не больше половины себе; карман читает Жадность; очень
        /// жадный своего не отдаёт, умеренный — отдаёт, если попросить.
        /// </summary>
        private static void Pocket()
        {
            var greedy = MakeWarrior("Скряга", SinType.Greed, 80f);
            var wrathful = MakeWarrior("Горячий", SinType.Wrath, 80f);

            int kept = SquadGear.Kept(greedy, 20);
            Check(kept > 0 && kept <= 10, "жадный оставляет себе часть, но не больше половины");
            Check(SquadGear.Kept(wrathful, 20) == 0, "не жадный отдаёт всё");

            var module = new AOS.Modules.GreedModule();
            var soul = Soul.FromWarrior(greedy);
            var poor = new DecisionContext { NearbyEnemies = 2 };
            var rich = new DecisionContext { NearbyEnemies = 2, PocketGold = 40 };
            Check(module.Evaluate(soul, rich, ActionType.Attack) < module.Evaluate(soul, poor, ActionType.Attack),
                  "с полным карманом жадный реже лезет в драку");
            Check(module.Evaluate(soul, rich, ActionType.Idle) > module.Evaluate(soul, poor, ActionType.Idle),
                  "и охотнее стоит в стороне: есть что терять");
            Check(Math.Abs(module.Evaluate(soul, rich, ActionType.Flee) - module.Evaluate(soul, poor, ActionType.Flee)) < 0.001f,
                  "стоит, а не бежит: бегство — голос страха, и причина врала бы");

            var store = NewObject("Кошель").AddComponent<PlayerInventory>();
            greedy.Pocket(10);
            Check(!SquadGear.AskPocket(greedy, store, out _) && greedy.PocketGold == 10,
                  "очень жадный своего золота не отдаёт");

            var modest = MakeWarrior("Скромник", SinType.Greed, 30f);
            modest.Pocket(10);
            Check(SquadGear.AskPocket(modest, store, out _) && modest.PocketGold == 0 && store.Gold == 10,
                  "умеренный отдаёт, если попросить, — золото уходит в кошель Греховода");
        }

        /// <summary>
        /// Долг из рук в руки (решение автора, 30 сентября): одна плата из
        /// кошеля снимает весь долг и поднимает верность; не хватает — долг
        /// остаётся, золото не тронуто. Меню разговора говорит о долге
        /// словами, без чисел.
        /// </summary>
        private static void DebtInHand()
        {
            var greedy = MakeWarrior("Должник", SinType.Greed, 65f);
            greedy.UnpaidMissions = 3;
            float was = greedy.Loyalty;

            var purse = NewObject("Кошель").AddComponent<PlayerInventory>();
            purse.AddGold(SquadGear.Wage(greedy) - 1);
            Check(!SquadGear.PayDebt(greedy, purse, out _) && greedy.UnpaidMissions == 3
                  && purse.Gold == SquadGear.Wage(greedy) - 1,
                  "не хватает на плату — долг остаётся, кошель не тронут");

            purse.AddGold(5);
            int before = purse.Gold;
            Check(SquadGear.PayDebt(greedy, purse, out _) && greedy.UnpaidMissions == 0,
                  "одна плата снимает весь долг");
            Check(purse.Gold == before - SquadGear.Wage(greedy), "плата уходит из кошеля Греховода");
            Check(greedy.Loyalty > was, "отданный долг поднимает верность");
            Check(!SquadGear.PayDebt(greedy, purse, out _), "второй раз отдавать нечего");

            foreach (var line in new[] { Dialogue.TalkLines.Greet(greedy), Dialogue.TalkLines.Attitude(greedy),
                                         Dialogue.TalkLines.Paid(greedy), Dialogue.TalkLines.Paid(greedy, 2),
                                         Dialogue.TalkLines.Paid(greedy, 3), Dialogue.TalkLines.Paid(greedy, 4) })
                Check(!string.IsNullOrEmpty(line) && line.IndexOfAny("0123456789".ToCharArray()) < 0,
                      $"строка разговора без цифр: «{line}»");
        }

        /// <summary>
        /// Плата лично в склепе (решение автора, 30 сентября): платят тому,
        /// кому хватит монет, пунктом разговора; у алтаря остальным —
        /// не заплачено, и они это запомнят (UI/SalaryPanelUI).
        /// </summary>
        private static void PaydayInPerson()
        {
            var paid = MakeWarrior("Плачено", SinType.Pride, 40f);
            var left = MakeWarrior("Неплачено", SinType.Greed, 40f);
            var purse = NewObject("Кошель склепа").AddComponent<PlayerInventory>();
            purse.AddGold(SquadGear.Wage(paid));

            UI.SalaryPanelUI.BeginPayday(new[] { paid, left });
            Check(UI.SalaryPanelUI.Payday && UI.SalaryPanelUI.Owes(paid) && UI.SalaryPanelUI.Owes(left),
                  "плата лично: должны всем живым своим");

            float was = paid.Loyalty;
            Check(SquadGear.PayDebt(paid, purse, out _) && !UI.SalaryPanelUI.Owes(paid)
                  && paid.UnpaidMissions == 0 && paid.Loyalty > was,
                  "заплачено лично — с платы снят, верность растёт");
            var roundTrip = JsonUtility.FromJson<SavedRaidPay>(JsonUtility.ToJson(UI.SalaryPanelUI.CaptureRaidPay()));
            var loadedPaid = SavedWarrior(paid.DisplayName, paid.Id, NewObject("Оплаченный после загрузки"));
            var loadedLeft = SavedWarrior(left.DisplayName, left.Id, NewObject("Ожидающий после загрузки"));
            var namesake = SavedWarrior(left.DisplayName, "wage-other-id", NewObject("Тёзка после загрузки"));
            UI.SalaryPanelUI.BeginPayday(new[] { loadedPaid, loadedLeft, namesake }, roundTrip);
            Check(roundTrip.IsValid && roundTrip.PaidCount == 1 && !UI.SalaryPanelUI.Owes(loadedPaid)
                  && UI.SalaryPanelUI.Owes(loadedLeft) && !UI.SalaryPanelUI.Owes(namesake),
                  "после загрузки плата осталась только за тем же неоплаченным воином");
            UI.SalaryPanelUI.BeginPayday(new[] { paid, left }, roundTrip);

            Check(!SquadGear.PayDebt(left, purse, out _) && UI.SalaryPanelUI.Owes(left),
                  "на второго монет не хватило — он всё ещё ждёт");

            int before = left.UnpaidMissions;
            UI.SalaryPanelUI.FinishPayday();
            Check(!UI.SalaryPanelUI.Payday && UI.SalaryPanelUI.Answered
                  && left.UnpaidMissions == before + 1,
                  "у алтаря плата кончена: кому не заплачено — запомнил");
            Check(!SquadGear.PayDebt(paid, purse, out _), "после платы платить нечего");
            var finished = JsonUtility.FromJson<SavedRaidPay>(JsonUtility.ToJson(UI.SalaryPanelUI.CaptureRaidPay()));
            UI.SalaryPanelUI.RestoreRaidPayOnArrival(finished);
            Check(finished.IsValid && UI.SalaryPanelUI.Answered && !finished.InPerson
                  && finished.OwedWarriorIds.Count == 0, "по завершённой плате склеп не спрашивает повторно");
        }

        /// <summary>
        /// Провокация (решение автора, 30 сентября): зов слышен в радиусе
        /// и только врагам; со щитом зовущий закрывается; кто ведётся —
        /// решают грехи: гневный — да, жадный — нет (Gameplay/Provocation,
        /// BehaviourResolver.TakesBait).
        /// </summary>
        private static void Provoke()
        {
            Provocation.Clear();

            var raven = MakeWarrior("Зовущий", SinType.Pride, 90f);
            raven.Give(new InventoryItem("Щит", "", ItemType.Equipment, defense: 2f, slot: GearSlot.Offhand));
            var wrathful = MakeWarrior("Гневный враг", SinType.Wrath, 60f);
            var greedy = MakeWarrior("Жадный враг", SinType.Greed, 50f);
            var far = MakeWarrior("Дальний враг", SinType.Wrath, 60f);
            var friend = MakeWarrior("Свой", SinType.Wrath, 60f);
            wrathful.Team = greedy.Team = far.Team = Team.Enemy;
            far.transform.position = new Vector3(Provocation.Radius * 3f, 0f, 0f);

            float before = raven.Defense;
            Provocation.Begin(raven);
            Check(raven.Defense >= before + Provocation.Stance - 0.01f, "зовёт со щитом — закрывается стойкой");
            Check(Provocation.Nearest(wrathful) == raven, "враг рядом слышит зов");
            Check(Provocation.Nearest(far) == null, "дальше радиуса зов не слышен");
            Check(Provocation.Nearest(friend) == null, "свой на зов своего не идёт");

            var resolver = new BehaviourResolver();
            var c1 = BaseContext(wrathful);
            c1.Provoker = raven;
            c1.Provoked = true;
            Check(resolver.TakesBait(wrathful, c1, out _), "гневный ведётся на зов");

            var c2 = BaseContext(greedy);
            c2.Provoker = raven;
            c2.Provoked = true;
            Check(!resolver.TakesBait(greedy, c2, out _), "жадный не ведётся: за этого не платят");

            var c3 = BaseContext(wrathful);
            Check(!resolver.TakesBait(wrathful, c3, out _), "никто не зовёт — и вестись не на что");

            Provocation.Clear();
            Check(Mathf.Abs(raven.Defense - before) < 0.01f, "зов кончился — стойки нет");
        }

        /// <summary>
        /// Объяснение «от противного» (docs/35-CRITIQUE.md §3): названа та
        /// причина, без которой приказ был бы исполнен, — и никакая другая.
        /// </summary>
        private static void ReasonByContrast()
        {
            var c = new DecisionContext
            {
                HasCommand = true, CommandType = "Move",
                CommandVolume = 0.5f, UnpaidMissions = 2, Fatigue = 0.5f,
            };

            Check(Counterfactual.Decisive(c, x => x.CommandVolume >= 1f) == Counterfactual.Factor.Distance,
                  "названа причина, без которой приказ исполнили бы");
            Check(Counterfactual.Decisive(c, x => x.UnpaidMissions == 0) == Counterfactual.Factor.Debt,
                  "причина, которая не решила, не названа, даже стоя первой по порядку");
            Check(Counterfactual.Decisive(c, x => x.UnpaidMissions == 0 && x.Fatigue <= 0f) == Counterfactual.Factor.None
                  && Counterfactual.DecisivePair(c, x => x.UnpaidMissions == 0 && x.Fatigue <= 0f, out var a, out var b)
                  && a == Counterfactual.Factor.Debt && b == Counterfactual.Factor.Fatigue,
                  "отказ на двух причинах назван парой");
            Check(Counterfactual.Decisive(c, x => false) == Counterfactual.Factor.None
                  && !Counterfactual.DecisivePair(c, x => false, out _, out _),
                  "ничего не решило — ничего и не выдумано");
            Check(Math.Abs(c.CommandVolume - 0.5f) < 0.001f && c.UnpaidMissions == 2,
                  "пересчёт не трогает настоящее положение");

            var order = new List<string>(Counterfactual.Voices(SinType.Greed));
            Check(order.Count > 0 && order[0] == "Greed" && !order.Contains("Loyalty"),
                  "свой грех проверяется первым, верность — никогда: она всегда за приказ");
            Check(Counterfactual.DecisiveVoice(order, id => id == "Pride") == "Pride",
                  "решил голос души — назван он");

            foreach (Counterfactual.Factor f in Enum.GetValues(typeof(Counterfactual.Factor)))
                Check(!Regex.IsMatch(Counterfactual.Phrase(f, c, SinType.Greed, Gender.Male), "[0-9]"),
                      $"причина «{f}» — словами, без чисел");

            // На настоящем голосовании: если отказ взвешен и причина названа,
            // без неё (или без пары) воин и правда послушался бы.
            bool was = Counterfactual.Enabled;
            try
            {
                Counterfactual.Enabled = true;
                var resolver = new BehaviourResolver();
                var proud = MakeWarrior("Спесь далёкая", SinType.Pride, 90f);
                var far = new DecisionContext
                {
                    HasCommand = true, CommandType = "Move", CommandVolume = 0.2f,
                    CurrentHP = 30f, MaxHP = 30f, Fatigue = 0.5f,
                };
                var d = resolver.DecideDetailed(proud, far);
                if (d.RefusedCommand)
                {
                    Check(d.Weighed, "отказ взвешен «от противного»");
                    if (d.Decisive != Counterfactual.Factor.None)
                    {
                        var without = Counterfactual.Without(far, d.Decisive);
                        if (d.DecisiveAlso != Counterfactual.Factor.None)
                            without = Counterfactual.Without(without, d.DecisiveAlso);
                        Check(resolver.WouldObey(proud, without),
                              "без названной причины воин и правда послушался бы");
                    }
                }
            }
            finally
            {
                Counterfactual.Enabled = was;
            }
        }

        /// <summary>
        /// Стенд сна (05.11): семь грехов в положении «Сна Бога Смерти» — приказ
        /// отступить, двое убийц на глазах. Таблица — кто отказал и почему — идёт
        /// в журнал: разные души решают по-разному, и это видно числом. Проверяется
        /// то, на чём стоит суд души (SoulCourt): голоса есть с обеих сторон,
        /// а названная причина — правда.
        /// </summary>
        private static void DreamBench()
        {
            bool was = Counterfactual.Enabled;
            try
            {
                Counterfactual.Enabled = true;
                var resolver = new BehaviourResolver();
                var table = new StringBuilder("[СОН-СТЕНД] приказ «отступить», убийцы на глазах:");
                int refused = 0, total = 0;
                foreach (SinType sin in Enum.GetValues(typeof(SinType)))
                    foreach (float force in new[] { 45f, 85f })
                    {
                        var w = MakeWarrior($"Сон {sin} {force:F0}", sin, force, ShellType.Zombie);
                        if (w == null) continue;
                        var c = DreamContext(w, murderer: true);
                        var d = resolver.DecideDetailed(w, c);
                        var votes = resolver.Ballot(w, c);
                        total++;
                        if (d.RefusedCommand) refused++;

                        Check(votes.Exists(v => v.Action == ActionType.ObeyCommand)
                              && votes.Exists(v => v.Action == ActionType.Attack),
                              $"сон, {sin}: в раскладке есть голоса и за приказ, и за удар");
                        if (d.RefusedCommand && d.Decisive != Counterfactual.Factor.None)
                        {
                            var without = Counterfactual.Without(c, d.Decisive);
                            if (d.DecisiveAlso != Counterfactual.Factor.None)
                                without = Counterfactual.Without(without, d.DecisiveAlso);
                            Check(resolver.WouldObey(w, without),
                                  $"сон, {sin}: без названной причины он и правда послушался бы");
                        }

                        bool calm = resolver.WouldObey(w, DreamContext(w, murderer: false));
                        table.Append($"\n  {sin} {force:F0}: ")
                             .Append(d.RefusedCommand ? "отказ" : d.Hesitated ? "колеблется" : "исполняет")
                             .Append($" ({d.Action}, причина {d.Decisive}")
                             .Append(string.IsNullOrEmpty(d.DecisiveVoice) ? "" : ", голос " + d.DecisiveVoice)
                             .Append($"); без убийц на глазах — {(calm ? "исполнил бы" : "нет")}");
                    }
                table.Append($"\n  отказали {refused} из {total}");
                Debug.Log(table.ToString());
            }
            finally
            {
                Counterfactual.Enabled = was;
            }
        }

        /// <summary>Положение сна: приказ отступить в полный голос, враги видны, но не рядом.</summary>
        private static DecisionContext DreamContext(Warrior w, bool murderer)
        {
            var c = BaseContext(w);
            c.NearbyEnemies = 0;
            c.EnemiesInSight = 2;
            c.DangerLevel = 0f;
            c.HasCommand = true;
            c.CommandType = CommandKind.FallBack.ToString();
            c.CommandIsFallBack = true;
            c.CommandLeavesFight = true;
            c.CommandVolume = 1f;
            c.KnownMurdererInSight = murderer;
            c.RecentMemories = new List<MemoryRecord>
            {
                new MemoryRecord("убийца-1", "MurderedMe", EmotionType.Anger, 1f),
                new MemoryRecord("убийца-2", "MurderedMe", EmotionType.Anger, 1f),
            };
            // Есть процессор памяти — решение спросит у него, а не у положения.
            if (MemoryProcessor.Instance != null)
            {
                MemoryProcessor.Instance.CreateMemory(w, "MurderedMe", "убийца-1", EmotionType.Anger, 1f);
                MemoryProcessor.Instance.CreateMemory(w, "MurderedMe", "убийца-2", EmotionType.Anger, 1f);
            }
            return c;
        }

        /// <summary>
        /// Голос Гордыни говорит той половиной шкалы, что голосовала
        /// (26 сентября). Смиренный — у зомби тело отнимает Гордыню — отходил,
        /// а журнал писал «он скорее ляжет, чем побежит. Вместо этого
        /// отступил». Стенд меряет то же на тысячах душ (ГОРДЫНЯ И СМИРЕНИЕ);
        /// здесь — сами случаи.
        /// </summary>
        private static void PrideHalves()
        {
            var meek = MakeWarrior("Смиренный", SinType.Pride, -40f);
            var proud = MakeWarrior("Гордый", SinType.Pride, 40f);

            var told = BaseContext(meek);
            told.HasCommand = true;
            told.CommandType = "Move";
            told.CommandLeavesFight = true;

            var fled = new Decision
            {
                Action = ActionType.Flee, TopContender = ActionType.Flee, RunnerUp = ActionType.ObeyCommand,
                TopModule = "Pride", Gap = 20f, RefusedCommand = true,
            };
            string line = PhraseGenerator.LogLine(meek, told, fled);
            Check(!line.Contains("побеж"), $"смиренный отошёл, а журнал пишет, что он не побежит: «{line}»");
            Check(PhraseGenerator.Reason(meek, told, fled) != PhraseGenerator.Reason(proud, told, fled),
                  "смиренный объясняется словами гордеца");

            // Гордецу велели уйти из схватки, а он бьётся — вот где эти слова правда.
            var held = BaseContext(proud);
            held.HasCommand = true;
            held.CommandType = "FallBack";
            held.CommandIsFallBack = true;
            held.CommandLeavesFight = true;
            held.IsEngaged = true;
            held.EngagedWith = 1;
            var stayed = new Decision
            {
                Action = ActionType.Attack, TopContender = ActionType.Attack, RunnerUp = ActionType.ObeyCommand,
                TopModule = "Pride", Gap = 20f, RefusedCommand = true,
            };
            string stand = PhraseGenerator.LogLine(proud, held, stayed);
            Check(stand.Contains("скорее ляжет"), $"гордец не ушёл из схватки, а причина другая: «{stand}»");

            // Даль «от противного»: окрик задевает гордеца, смиренного — нет.
            var far = BaseContext(meek);
            far.HasCommand = true;
            far.CommandType = "Move";
            far.CommandVolume = 0.3f;
            var distant = fled;
            distant.Weighed = true;
            distant.Decisive = Counterfactual.Factor.Distance;
            string meekFar = PhraseGenerator.Reason(meek, far, distant);
            Check(!meekFar.Contains("криком"), $"смиренного задел окрик издали: «{meekFar}»");

            // Смирению нечего сказать о добыче — причины нет, и подсказка
            // обходится без висящего тире.
            var looted = new Decision
            {
                Action = ActionType.Loot, TopContender = ActionType.Loot, RunnerUp = ActionType.ObeyCommand,
                TopModule = "Pride", Gap = 20f, RefusedCommand = true,
            };
            string hint = PhraseGenerator.Explain(meek, told, looted);
            Check(!hint.Contains(" ."), $"пустая причина оставила висящий знак: «{hint}»");
        }

        /// <summary>
        /// Сундук — склад (docs/34-GEAR.md §9.4): вещи перекладываются
        /// между сундуком и мешком Греховода туда и обратно, ничего не теряя;
        /// в полный мешок не взять, и вещь остаётся в сундуке.
        /// </summary>
        private static void ChestStore()
        {
            var chest = NewObject("Сундук").AddComponent<TrophyChest>();
            var bag = NewObject("Мешок").AddComponent<PlayerInventory>();
            var axe = new InventoryItem("Топор из сундука", "", ItemType.Equipment, attack: 2f);

            bag.AddItem(axe);
            Check(chest.Put(axe, bag, out _) && new List<InventoryItem>(chest.Contents).Contains(axe) && !bag.GetAllItems().Contains(axe),
                  "из мешка — в сундук");
            Check(chest.Take(axe, bag, out _) && !new List<InventoryItem>(chest.Contents).Contains(axe) && bag.GetAllItems().Contains(axe),
                  "из сундука — в мешок");
            Check(!chest.Take(axe, bag, out _), "чего в сундуке нет, того не взять");

            chest.Put(axe, bag, out _);
            for (int i = 0; bag.Count < bag.MaxSlots && i < 50; i++)
                bag.AddItem(new InventoryItem($"Груз {i}", "", ItemType.Equipment));
            Check(!chest.Take(axe, bag, out _) && new List<InventoryItem>(chest.Contents).Contains(axe),
                  "в полный мешок не взять — вещь остаётся в сундуке");
        }

        /// <summary>
        /// Цепь добычи (§83): гордый забирает трофей с тела врага, и трофей
        /// называет, кому он достался, — чтобы лечь в руки ему, а не отряду.
        /// </summary>
        private static void LootToHands()
        {
            var proud = MakeWarrior("Гордец", SinType.Pride, 80f);
            var body = NewObject("Тело врага").AddComponent<HarvestableBody>();
            body.Initialize(ShellType.Living, 0, true, "Родовой клинок");
            body.Foe = true;

            var loot = LootCarrySystem.DistributeLoot(new List<Warrior> { proud },
                                                      new List<HarvestableBody> { body });
            Check(loot.Trophies.Count == 1 && loot.Trophies[0].Who == proud,
                  "трофей помнит, кто его забрал");

            var trophy = LootChain.Trophy("Родовой клинок");
            Check(trophy.AttackBonus > 0f && trophy.TemptationSin == SinType.Pride,
                  "трофей бьёт тяжелее и тешит гордыню");
            Check(SquadGear.WillTake(proud, trophy, out _), "гордый берёт трофей в руки");
        }

        /// <summary>
        /// Разговоры у костра (docs/32-CAMP.md §6): положение говорит раньше
        /// греха, одна пара — одни слова, немой отвечает жестом, чисел нет.
        /// </summary>
        private static void CampTalkLines()
        {
            var greedy = MakeWarrior("Скупец", SinType.Greed, 60f);
            greedy.UnpaidMissions = 3;
            var proud = MakeWarrior("Спесивец", SinType.Pride, 60f);
            var mute = MakeWarrior("Немой Проба", SinType.Sloth, 30f);

            var (first, answer) = Dialogue.CampLines.Exchange(greedy, proud);
            Check(first.Contains("без платы") && !string.IsNullOrEmpty(answer),
                  "долг звучит раньше греха: реплика предупреждает об отказе");
            Check(Dialogue.CampLines.Exchange(greedy, proud) == (first, answer), "одна пара — одни слова");
            Check(Dialogue.CampLines.Exchange(proud, mute).Answer == "(молча кивает)", "немой отвечает жестом");

            var sins = new[] { SinType.Pride, SinType.Greed, SinType.Sloth };
            foreach (var x in sins)
                foreach (var y in sins)
                {
                    var (l1, l2) = Dialogue.CampLines.Exchange(MakeWarrior("Первый " + x, x, 50f),
                                                               MakeWarrior("Второй " + y, y, 50f));
                    Check(!string.IsNullOrEmpty(l1) && !string.IsNullOrEmpty(l2)
                          && !Regex.IsMatch(l1 + l2, "[0-9]"),
                          $"разговор {x} с {y} — есть и без чисел");
                }
        }

        /// <summary>Реплика отвечает услышанному и не выдумывает долг, монеты или голос немого.</summary>
        private static void ContextualTalkLines()
        {
            var debtor = MakeWarrior("Должник", SinType.Greed, 60f);
            debtor.UnpaidMissions = 3;
            var liska = MakeWarrior("Лиска", SinType.Greed, 60f);
            Check(Dialogue.CampLines.Exchange(debtor, liska).Answer == Loc.T("Тебе должны — с владыки и спрашивай."),
                  "Лиска отвечает на долг собеседника и не выдумывает свой");
            liska.UnpaidMissions = 2;
            Check(Dialogue.CampLines.Exchange(debtor, liska).Answer == Loc.T("И мне не платят. Считай за двоих."),
                  "свой долг звучит только когда он действительно есть");
            debtor.UnpaidMissions = 4;
            Check(Dialogue.CampLines.Exchange(debtor, liska).First == Loc.T("Давно без платы. Я запоминаю."),
                  "четвёртая неоплаченная вылазка не называется третьей");
            debtor.UnpaidMissions = 3;
            Check(Dialogue.CampLines.Exchange(debtor, liska).First == Loc.T("Третья вылазка без платы. Я запоминаю."),
                  "три неоплаченные вылазки всё ещё названы точно");

            debtor.UnpaidMissions = 0;
            debtor.Pocket(1);
            Check(Dialogue.CampLines.Exchange(debtor, liska).Answer == Loc.T("У меня пока не звенит."),
                  "пустой карман не звенит в ответ на чужие монеты");
            liska.Pocket(1);
            Check(Dialogue.CampLines.Exchange(debtor, liska).Answer == Loc.T("Звенит. И у меня звенит."),
                  "ответ о собственных монетах появляется вместе с монетами");

            var mute = MakeWarrior("Немой Проба", SinType.Greed, 60f);
            mute.UnpaidMissions = 3;
            string gesture = Dialogue.CampLines.Gesture(mute);
            var exchange = Dialogue.CampLines.Exchange(mute, liska);
            // С 11.11 (b8483589) на жест отвечают «Понял/Поняла» — кивок жесту,
            // а не ответ на жалобу о плате, которой немой не произносил.
            Check(exchange.First == gesture && exchange.Answer == Dialogue.CampLines.Acknowledge(liska),
                  "собеседник немого не отвечает на невысказанную жалобу");
            Check(Dialogue.TalkLines.Greet(mute) == gesture, "немой здоровается жестом даже при долге");
            Check(Dialogue.TalkLines.Attitude(mute) == gesture, "немой не произносит рассказ об отношении");
            Check(Dialogue.TalkLines.Paid(mute, 3) == gesture, "немой принимает плату без слов");
            Check(Dialogue.TalkLines.HowAreYou(mute) == gesture, "немой отвечает на вопрос о себе жестом");
            Check(Dialogue.EncounterLines.Say(mute, liska, "PRE_01") == gesture,
                  "немой не получает боевую реплику из общего банка");

            foreach (var sin in new[] { SinType.Pride, SinType.Wrath, SinType.Sloth })
            {
                var virtue = MakeWarrior("Добродетель " + sin, sin, -80f);
                Check(Dialogue.TalkLines.Greet(virtue) == Loc.T("Владыка?"),
                      $"приветствие не приписывает добродетели порок: {sin}");
            }
            var angry = MakeWarrior("Гневный", SinType.Wrath, 80f);
            Check(Dialogue.TalkLines.Greet(angry) == Loc.T("Что? Кого бить?"),
                  "характерное приветствие гневного сохранено");
            var envious = MakeWarrior("Завистливый", SinType.Envy, 60f);
            Check(Dialogue.TalkLines.Paid(envious) == Loc.T("Мне? …Спасибо."),
                  "получивший плату не утверждает неизвестный порядок выплат");
        }

        /// <summary>
        /// Жизнь в лагере (docs/32-CAMP.md): место выбирают модули, по душе,
        /// одинаково в каждом запуске.
        /// </summary>
        private static void CampSpots()
        {
            var voices = new List<ICampModule>
            {
                new AOS.Modules.GreedModule(), new AOS.Modules.PrideModule(),
                new AOS.Modules.WrathModule(), new AOS.Modules.EnvyModule(),
                new AOS.Modules.LustModule(), new AOS.Modules.GluttonyModule(),
                new AOS.Modules.SlothModule(), new AOS.Modules.LoyaltyModule(),
            };

            Soul One(SinType sin, float value, float loyalty = 50f)
            {
                var s = new Soul { Loyalty = loyalty };
                s.Spectra[(int)sin] = value;
                return s;
            }

            Check(CampChoice.Choose(voices, One(SinType.Greed, 80f)) == CampSpot.Chest, "жадный встаёт у сундука");
            Check(CampChoice.Choose(voices, One(SinType.Sloth, 80f)) == CampSpot.Tents, "унылый уходит в палатки");
            Check(CampChoice.Choose(voices, One(SinType.Sloth, -80f)) == CampSpot.Watch, "усердный встаёт в дозор");
            Check(CampChoice.Choose(voices, One(SinType.Pride, 80f)) == CampSpot.Apart, "гордый стоит в стороне");
            Check(CampChoice.Choose(voices, One(SinType.Wrath, 10f, 100f)) == CampSpot.Sinbinder,
                  "верный держится рядом с Греховодом");
            Check(CampChoice.Choose(voices, new Soul()) == CampSpot.Fire, "кому всё равно — греется у огня");

            // Стол с картами (2 октября): одному греху ближе своё место,
            // а жадному лентяю — кон и безделье разом.
            var gambler = One(SinType.Greed, 50f);
            gambler.Spectra[(int)SinType.Sloth] = 50f;
            Check(CampChoice.Choose(voices, gambler) == CampSpot.Cards, "жадный и унылый разом — за картами");
            Check(CampChoice.Choose(voices, One(SinType.Greed, 80f)) == CampChoice.Choose(voices, One(SinType.Greed, 80f)),
                  "одна душа — одно место, без жребия");
        }

        /// <summary>
        /// Приказы шага второго (docs/33-COMMANDS.md): патруль ходит
        /// маршрутом и скучен унылому; атаку с ходу удар по дороге исполняет.
        /// </summary>
        private static void PatrolAndRush()
        {
            var rush = new DecisionContext { HasCommand = true, CommandType = "AttackMove", CommandIsAttackMove = true };
            Check(rush.SatisfiedBy(ActionType.Attack), "удар по дороге исполняет атаку с ходу");

            var patrol = new DecisionContext { HasCommand = true, CommandType = "Patrol", CommandIsPatrol = true };
            Check(!patrol.SatisfiedBy(ActionType.Attack), "бросить маршрут ради драки — не патруль");

            var sloth = new AOS.Modules.SlothModule();
            var lazy = new Soul();
            lazy.Spectra[(int)SinType.Sloth] = 70f;
            var plain = new DecisionContext { HasCommand = true, CommandType = "Move" };
            Check(sloth.Evaluate(lazy, patrol, ActionType.ObeyCommand) < sloth.Evaluate(lazy, plain, ActionType.ObeyCommand),
                  "патруль скучен унылому");

            var walker = MakeWarrior("Дозорный", SinType.Wrath, 40f);
            walker.IssuePatrol(walker.transform.position + Vector3.forward * 10f);
            Check(walker.Command.Kind == CommandKind.Patrol && walker.Command.From == walker.transform.position,
                  "патруль помнит, откуда вышел");
            walker.TurnPatrol();
            Check(walker.Command.Back, "дойдя до конца, патруль разворачивается");
        }

        private static void Bodies()
        {
            var w = MakeWarrior("Тело", SinType.Wrath, 50f);
            var body = w.gameObject.AddComponent<Damageable>();

            Near(w.HP, body.HP, "здоровье воина — это здоровье тела");
            Near(w.MaxHP, body.MaxHP, "запас воина — это запас тела");

            float before = body.HP;
            w.TakeDamage(5f);
            Check(body.HP < before, "урон воину доходит до тела");

            float wounded = body.HP;
            w.Heal(2f);
            Check(body.HP > wounded, "лечение воина доходит до тела");

            body.TakeDamage(100000f, null);
            Check(body.IsDead, "тело можно убить");
            Check(w.IsDead, "убитый в бою мёртв и для души — вторая полоса здоровья (§58)");

            w.Heal(100f);
            Check(body.IsDead, "мёртвого не лечат");

            // Запас — от оболочки, и только от неё (§60).
            var bone = MakeWarrior("Кость", SinType.Wrath, 50f);
            var man = NewObject("Человек").AddComponent<Warrior>();
            man.Initialize(new SoulData("Человек", SinType.Wrath, MoralType.Neutral, 1, 50f),
                ShellType.Living, new RelationshipSystem(null));

            if (bone.ShellHP <= 0f || man.ShellHP <= 0f)
            {
                Fail("оболочки не загрузились — запасу тела не от чего считаться");
            }
            else
            {
                Near(bone.ShellHP, 29.7f, "скелет держит столько, сколько отряд держал в демо", 0.05f);
                Near(man.ShellHP, 40f, "человек — как задумано для второй волны", 0.05f);
            }

            var veteran = NewObject("Ветеран").AddComponent<Warrior>();
            veteran.Initialize(new SoulData("Ветеран", SinType.Wrath, MoralType.Neutral, 5, 50f),
                ShellType.Skeleton, new RelationshipSystem(null));
            Near(veteran.MaxHP, bone.MaxHP, "уровень здоровья не прибавляет — уровней нет");

            var fresh = NewObject("Рана").AddComponent<Damageable>();
            fresh.Wound(0.4f);
            Near(fresh.HP, fresh.MaxHP * 0.4f, "побитый выходит с назначенной долей запаса");
            Check(!fresh.IsDead, "побитый — не убитый");
        }

        /// <summary>
        /// «Тень» за одно выживание получали все, Греховод и мёртвые — тоже
        /// (§57, §58).
        /// </summary>
        private static void Titles()
        {
            var quiet = MakeWarrior("Тихоня", SinType.Sloth, 70f);
            quiet.Reputation.Deeds.Add(new DeedRecord { Type = DeedType.SurviveMission, Importance = 0.3f });
            TitleManager.UpdateTitle(quiet);
            Check(string.IsNullOrEmpty(TitleManager.TitleOf(quiet)),
                "за одно выживание имени не дают");

            quiet.Reputation.Deeds.Add(new DeedRecord { Type = DeedType.StayedOut, Importance = 0.3f });
            quiet.Reputation.Deeds.Add(new DeedRecord { Type = DeedType.StayedOut, Importance = 0.3f });
            TitleManager.UpdateTitle(quiet);
            Same(TitleManager.TitleOf(quiet), "Тень", "два боя без удара — «Тень»");

            var hero = NewObject("Греховод").AddComponent<SinbinderPlayer>();
            hero.Initialize(new SoulData("Греховод", SinType.Pride, MoralType.Neutral, 1, 0f),
                ShellType.Skeleton, null, isCommander: false, team: Team.Player);
            hero.Reputation.Deeds.Add(new DeedRecord { Type = DeedType.StayedOut, Importance = 0.3f });
            hero.Reputation.Deeds.Add(new DeedRecord { Type = DeedType.StayedOut, Importance = 0.3f });
            TitleManager.UpdateTitle(hero);
            Check(string.IsNullOrEmpty(TitleManager.TitleOf(hero)), "Греховод титулов не носит");

            var fallen = MakeWarrior("Павший", SinType.Sloth, 70f);
            var fallenBody = fallen.gameObject.AddComponent<Damageable>();
            fallenBody.TakeDamage(100000f, null);
            fallen.Reputation.Deeds.Add(new DeedRecord { Type = DeedType.StayedOut, Importance = 0.3f });
            fallen.Reputation.Deeds.Add(new DeedRecord { Type = DeedType.StayedOut, Importance = 0.3f });
            TitleManager.UpdateTitle(fallen);
            Check(string.IsNullOrEmpty(TitleManager.TitleOf(fallen)), "павшему имени не присуждают");

            // Старшинство имён (16 октября): титул впереди, ремесла нет.
            Same(quiet.ShownName, "Тень Тихоня", "титул стоит в имени впереди");

            // Имя возвращается без церемонии — новое тело, прежняя слава:
            // так его несут состав между долями и поднятие.
            var again = MakeWarrior("Тихоня", SinType.Sloth, 70f);
            TitleManager.Bestow(again, TitleManager.TitleOf(quiet));
            Same(TitleManager.TitleOf(again), "Тень", "новое тело носит прежнее имя");

            // Пожалованная легенда Ордена: титул, хоть деяниями его не заслужить,
            // и легенда по флагу — её узнают отряд и гардероб.
            var hagen = MakeWarrior("Хаген", SinType.Pride, 55f);
            hagen.Team = Team.Enemy;
            hagen.Soul.SetTrade(Trade.Inquisitor);
            TitleManager.Bestow(hagen, TitleDatabase.WitchHammer.Title);
            Same(TitleManager.TitleOf(hagen), "Молот Ведьм", "душа запомнит пожалованное имя");
            Check(hagen.Reputation.LegendaryUnlocked, "легенду Ордена видно как легенду");
            Same(hagen.ShownName, "Молот Ведьм Хаген", "легенда стоит в имени впереди");

            // Враг заслуживает имя по тем же правилам, но словом своей стороны.
            var killer = MakeWarrior("Готфрид", SinType.Wrath, 60f);
            killer.Team = Team.Enemy;
            killer.Soul.SetTrade(Trade.OrderHunter);
            for (int i = 0; i < 7; i++)
                killer.Reputation.Deeds.Add(new DeedRecord { Type = DeedType.Kill, Importance = 0.5f });
            TitleManager.UpdateTitle(killer);
            Same(TitleManager.TitleOf(killer), "Убийца Мертвецов", "охотник за семерых — не «Убийца Охотников»");
        }

        /// <summary>
        /// Погоня (§62): «атаковать» было кандидатом только при враге рядом,
        /// и отбежавший на двенадцать метров переставал существовать.
        /// </summary>
        private static void Pursuit()
        {
            var fury = MakeWarrior("Ярый", SinType.Wrath, 95f);
            var resolver = new BehaviourResolver();

            var far = BaseContext(fury);
            far.NearbyEnemies = 0;
            far.EnemiesInSight = 1;
            far.DangerLevel = 0f;

            var d = resolver.DecideDetailed(fury, far);
            Same(d.TopContender, ActionType.Attack,
                "гневный гонится за видимым, но далёким врагом");

            var hurt = BaseContext(fury);
            hurt.NearbyEnemies = 0;
            hurt.EnemiesInSight = 1;
            hurt.CurrentHP = hurt.MaxHP * 0.2f;

            d = resolver.DecideDetailed(fury, hurt);
            Check(d.Action != ActionType.Flee && d.TopContender != ActionType.Flee,
                "от далёкого врага не бегут — бежать можно только от того, кто рядом");
        }

        /// <summary>
        /// Свои и чужие — с точки зрения спросившего (§62). Охотники считали
        /// своими наш отряд, а врагами — товарищей.
        /// </summary>
        private static void Sides()
        {
            var combat = NewObject("Бой").AddComponent<CombatManager>();
            var ours = NewObject("Наш").AddComponent<Damageable>();
            var theirs = NewObject("Их").AddComponent<Damageable>();

            combat.RegisterPlayerUnit(ours);
            combat.RegisterEnemyUnit(theirs);

            var theirAllies = combat.GetAllies(theirs.gameObject);
            Check(theirAllies.Contains(theirs) && !theirAllies.Contains(ours),
                "свои у охотника — охотники, а не наш отряд");
            Check(combat.GetEnemies(theirs.gameObject).Contains(ours),
                "враги у охотника — наш отряд");
            Check(combat.GetAllies(ours.gameObject).Contains(ours)
                  && !combat.GetAllies(ours.gameObject).Contains(theirs),
                "свои у нашего — наши");
        }

        /// <summary>
        /// Цели охотников (§66): первая волна — к костру, вторая — по следу
        /// Инквизитора. Здесь Инквизиторов нет, поэтому след — остывший.
        /// </summary>
        private static void HunterGoals()
        {
            bool hadTrail = SinbinderTrail.Known;
            var hadWhere = SinbinderTrail.Where;

            try
            {
                var toFire = NewObject("К костру").AddComponent<HunterGoal>();
                toFire.Configure(HunterGoal.Aim.CampCentre, Vector3.zero);

                Check(toFire.TryGet(new Vector3(20f, 0f, 0f), out var where) && where == Vector3.zero,
                    "первая волна идёт к костру");
                Check(!toFire.TryGet(new Vector3(1f, 0f, 1f), out _),
                    "дошла до костра — дальше решает голос");
                Check(!toFire.TryGet(new Vector3(20f, 0f, 0f), out _),
                    "дошедшая к костру не возвращается");

                SinbinderTrail.Forget();
                var tracker = NewObject("По следу").AddComponent<HunterGoal>();
                tracker.Configure(HunterGoal.Aim.Trail, Vector3.zero);

                Check(!tracker.TryGet(new Vector3(20f, 0f, 0f), out _),
                    "пока Инквизитор не искал — следа нет, решает голос");

                var found = new Vector3(10f, 0f, 10f);
                SinbinderTrail.Mark(found);
                Check(tracker.TryGet(new Vector3(-10f, 0f, -10f), out var trail) && trail == found,
                    "стая идёт туда, где Греховода нашли в последний раз");
                Check(!tracker.TryGet(found + new Vector3(1f, 0f, 0f), out _),
                    "остывший след обрывается на последнем месте");
            }
            finally
            {
                if (hadTrail) SinbinderTrail.Mark(hadWhere);
                else SinbinderTrail.Forget();
            }
        }

        /// <summary>
        /// Смена доли стирала пол, ремесло, братство и славу (§63): уникальная
        /// женщина входила в склеп мужчиной.
        /// </summary>
        private static void Roster()
        {
            var saved = new List<SquadRoster.Member>(SquadRoster.Members);

            try
            {
                const string name = "Проверка переноса";
                // Живая душа и запись отряда согласованы: CaptureSoul берёт
                // пол и ремесло с души, а не из прежней записи (f03).
                var her = MakeWarrior(name, SinType.Greed, 40f, ShellType.Ghost, Gender.Female);
                her.Soul.SetTrade(Trade.Archer);
                SquadRoster.Set(new[]
                {
                    new SquadRoster.Member
                    {
                        Name = name, WarriorId = her.Id, Sin = SinType.Greed, Moral = MoralType.Neutral,
                        Gender = Gender.Female, Trade = Trade.Archer,
                        Brother = true, Legend = true, Intensity = 40f, Loyalty = 60f,
                        Unavailable = "",
                    },
                });

                var axe = new InventoryItem("Топор беглянки", "", ItemType.Equipment, attack: 2f);
                her.Give(axe);
                her.Pocket(7);
                SquadRoster.Remember(new[] { her });

                Check(SquadRoster.TryGet(name, out var m), "воин пережил смену доли");
                Same(m.Gender, Gender.Female, "смена доли не меняет пол");
                Same(m.Trade, Trade.Archer, "смена доли не отнимает ремесло");
                Check(m.Brother, "братство переживает смену доли");
                Check(m.Legend, "слава переживает смену доли");

                // Вещи на сбежавших остаются на них (docs/34-GEAR.md §9.4):
                // до 24 сентября всё надетое пропадало при смене доли.
                Check(m.Gear != null && m.Gear.Contains(axe) && m.Pocket == 7,
                      "надетое и карман переживают смену доли");
                var again = Expedition.Summon(NewObject("Держатель"), m, new RelationshipSystem(null));
                Check(again.Worn(GearSlot.Weapon) == axe && again.PocketGold == 7,
                      "воин из записи снова в своём и при своём золоте");

                // Тело — тоже его (слово автора 25 сентября: отряд не одни
                // скелеты). Призрак у костра обязан войти в склеп призраком.
                Same(m.Shell, ShellType.Ghost, "смена доли меняет тело — призрак вошёл скелетом");
                Same(again.Shell, ShellType.Ghost, "воин из записи вернулся не в своём теле");

                m.IsAway = true;
                SquadRoster.Set(new[] { m });
                var namesake = MakeWarrior(name, SinType.Pride, 40f);
                SquadRoster.RefreshFromScene(new[] { her, namesake });
                Check(SquadRoster.Members.Count == 2 && !SquadRoster.HasUniqueName(name),
                    "тёзка в склепе остаётся отдельным от одноимённого бойца в походе");
                namesake.Pocket(8);
                Check(SquadRoster.Members[0].IsAway && SquadRoster.Members[0].Pocket == 7 &&
                      SquadRoster.Members[1].WarriorId == namesake.Id && SquadRoster.Members[1].Pocket == 8,
                    "тёзки хранят монеты в разных карманах");

                SquadRoster.RefreshFromScene(Array.Empty<Warrior>());
                Check(SquadRoster.Members.Count == 1 && SquadRoster.Members[0].IsAway &&
                      SquadRoster.Members[0].WarriorId == her.Id,
                    "пустая сцена убирает павших дома и сохраняет тех, кто в походе");
            }
            finally
            {
                SquadRoster.Set(saved);
            }
        }

        /// <summary>
        /// Пауза без хозяина (§57, §61): наезд снимал чужую паузу, а церемония,
        /// начатая рядом со смертью Греховода, снимала бы паузу конца игры.
        /// </summary>
        private static void Pausing()
        {
            var pause = NewObject("Пауза").AddComponent<GamePauseController>();
            float was = Time.timeScale;

            try
            {
                int before = pause.Stamp;
                pause.Pause();
                Check(pause.IsPaused && pause.Stamp == before + 1,
                    "пауза считает, сколько раз её ставили");

                int mine = pause.Stamp;
                pause.Pause();
                Check(pause.Stamp != mine,
                    "чужая пауза поверх меняет счёт — наезд её уже не снимет");

                pause.Resume();
                Check(!pause.IsPaused, "пауза снимается");

                pause.Halt();
                pause.Resume();
                Check(pause.IsPaused, "конец игры не снимается чужим Resume");

                pause.Unhalt();
                Check(!pause.IsPaused && !pause.Halted, "«начать сначала» снимает конец игры");
            }
            finally
            {
                Time.timeScale = was;
            }
        }

        /// <summary>
        /// Разгром — доля без своей сцены (§70): запись посреди него помнит
        /// «набег», а открывается по ней лагерь. Сцены набега в сборке нет,
        /// и грузить доли по имени значило бы грузить пустоту.
        /// </summary>
        private static void RaidPart()
        {
            string was = SaveSystem.StagedScene;

            try
            {
                Check(RaidEvent.HostOf(RaidEvent.SceneName) == "Prologue_Camp",
                    "запись посреди разгрома открывает лагерь");
                Check(RaidEvent.HostOf("Crypt_Entrance") == "Crypt_Entrance",
                    "остальные доли открывают свои сцены");

                SaveSystem.StagedScene = RaidEvent.SceneName;
                Check(SaveSystem.Here == RaidEvent.SceneName,
                    "посреди разгрома запись пишет «набег», а не «лагерь»");
            }
            finally
            {
                SaveSystem.StagedScene = was;
            }
        }

        /// <summary>
        /// Музыка пролога (Audio.Music, docs/43-SOUND.md §4): у каждой доли
        /// своя тема, и каждая запись лежит на месте. Пропавший файл в игре
        /// молчит — только строкой в консоли, которую в показе не читают.
        /// </summary>
        private static void MusicMap()
        {
            Check(Sinbinder.Audio.Music.ForScene("Prologue_Camp") == Sinbinder.Audio.Track.Camp,
                "лагерь начинается своей темой");
            Check(Sinbinder.Audio.Music.ForScene("Crypt_Entrance") == Sinbinder.Audio.Track.Crypt,
                "склеп начинается своей темой");
            Check(Sinbinder.Audio.Music.ForScene("Prologue_Dream") == Sinbinder.Audio.Track.Dream,
                "сон-обучение звучит своей темой, а не тишиной");
            Check(Sinbinder.Audio.Music.ForScene(RaidEvent.SceneName) == Sinbinder.Audio.Track.None,
                "у набега нет своей сцены — его тему включает разгром, а не загрузка");
            // Вторая волна набега звучит своей темой, не темой первой (автор, 10 октября):
            // бой кончился, начинается бегство.
            Check(RaidEvent.SecondWaveMusic != Sinbinder.Audio.Track.None
                  && Sinbinder.Audio.Music.FileOf(RaidEvent.SecondWaveMusic)
                     != Sinbinder.Audio.Music.FileOf(Sinbinder.Audio.Track.Raid),
                "вторая волна набега меняет тему, а не продолжает первую");
            Check(Sinbinder.Audio.Music.FileOf(Sinbinder.Audio.Track.None) == null,
                "у тишины нет файла");
            // Склеп — передышка ценою потерь, и конец демо — она же (автор, 23.10:
            // «Bad is good» и «A Lord Returns» — «абсолютно не уместна», обе).
            Check(Sinbinder.Audio.Music.FileOf(Sinbinder.Audio.Track.Epilogue)
                  == Sinbinder.Audio.Music.FileOf(Sinbinder.Audio.Track.Crypt),
                "конец демо звучит плачем склепа и не начинает его заново");

            foreach (Sinbinder.Audio.Track track in System.Enum.GetValues(typeof(Sinbinder.Audio.Track)))
            {
                if (track == Sinbinder.Audio.Track.None) continue;
                var files = Sinbinder.Audio.Music.FilesOf(track);
                bool all = files != null && files.Length > 0;
                if (all)
                    foreach (var file in files)
                        all &= !string.IsNullOrEmpty(file) && Resources.Load<AudioClip>("Music/" + file) != null;
                Check(all, $"все записи темы «{track}» лежат в Resources/Music");
            }
            // Лагерь — десять минут: одна короткая пьеса по кругу стала бы вторым
            // «Grind» (автор, 21.10). Две «Крысы» по очереди (автор, 23.10).
            Check(Sinbinder.Audio.Music.FilesOf(Sinbinder.Audio.Track.Camp).Length >= 2,
                "в лагере пьесы сменяют друг друга, а не одна по кругу");

            // Звуки мира, которые ищутся по сцене: шаги и ночь лагеря.
            Check(Sinbinder.Audio.Sfx.Surface("Prologue_Camp") == "Step/Grass", "в лагере Греховод идёт по траве");
            Check(Sinbinder.Audio.Sfx.Surface("Crypt_Entrance") == "Step/Stone", "в склепе — по камню");
            Check(Sinbinder.Audio.Sfx.Surface("SampleScene") == null, "в чужой сцене шаги молчат, а не звучат травой");
            foreach (string set in new[] { "Step/Grass", "Step/Stone" })
                Check(Resources.Load<AudioClip>("Sounds/" + set + "0") != null, $"запись шагов «{set}» лежит в Resources/Sounds");
            Check(Resources.Load<AudioClip>("Sounds/Night") != null, "запись ночи лагеря лежит в Resources/Sounds");

            // Сигналы — поверх темы: новая душа в склепе, павший в арьергарде.
            foreach (Sinbinder.Audio.Cue cue in System.Enum.GetValues(typeof(Sinbinder.Audio.Cue)))
            {
                string file = Sinbinder.Audio.Music.FileOf(cue);
                Check(Resources.Load<AudioClip>("Music/" + file) != null,
                    $"запись сигнала «{cue}» лежит в Resources/Music");
            }
        }

        /// <summary>
        /// Голос Греховода (docs/31-VOICE.md): громкость по расстоянию и то,
        /// как её читают модули. Выключенный голос не меняет ничего.
        /// </summary>
        private static void VoiceOfSinbinder()
        {
            bool was = Voice.Enabled;

            try
            {
                Voice.Enabled = false;
                Check(Voice.Muffle(Voice.Far * 2f) == 0f, "выключенный голос слышен на любом расстоянии");

                Voice.Enabled = true;
                float mid = Voice.Muffle((Voice.Near + Voice.Far) * 0.5f);
                float edge = Voice.Muffle(Voice.Far);
                Check(Voice.Muffle(Voice.Near) == 0f, "рядом приказ звучит в полную силу");
                Check(mid > 0f && mid < edge, "издали тише, чем рядом, и громче, чем на краю");
                Check(Voice.Heard(edge), "на самом краю приказ ещё слышен");
                Check(!Voice.Heard(Voice.Muffle(Voice.Far + 0.5f)), "за краем приказа не слышно");

                var loyalty = new AOS.Modules.LoyaltyModule();
                float Obey(float loyal, float volume) => loyalty.Evaluate(
                    new Soul { Loyalty = loyal },
                    new DecisionContext { HasCommand = true, CommandType = "Move", CommandVolume = volume },
                    ActionType.ObeyCommand);

                Check(Obey(50f, 0.35f) < Obey(50f, 1f), "далёкий приказ верности тише близкого");
                Check(Obey(95f, 0.35f) / Obey(95f, 1f) > Obey(30f, 0.35f) / Obey(30f, 1f),
                      "верный теряет с расстоянием меньше неверного");

                var pride = new AOS.Modules.PrideModule();
                var proud = new Soul();
                proud.Spectra[(int)SinType.Pride] = 80f;
                var humble = new Soul();
                humble.Spectra[(int)SinType.Pride] = -80f;

                float Heed(Soul s, float volume) => pride.Evaluate(s,
                    new DecisionContext { HasCommand = true, CommandType = "Move", CommandVolume = volume },
                    ActionType.ObeyCommand);

                Check(Heed(proud, 0.35f) < Heed(proud, 1f), "гордец противится приказу, крикнутому издали");
                Check(Heed(humble, 0.35f) >= Heed(humble, 1f), "смиренному расстояние не помеха");
            }
            finally
            {
                Voice.Enabled = was;
            }
        }

        /// <summary>
        /// Надголовное у объектива гаснет (26 сентября): наезд ставит камеру
        /// в двух метрах от говорящего, и метровая полоса соседа закрывала
        /// пол-кадра. С тактической высоты полоса видна целиком всегда.
        /// </summary>
        private static void OverheadNearLens()
        {
            // Камера наезда — в двух метрах перед лицом и чуть ниже полосы.
            Near(UI.Billboard.Presence(2f), 0f, "полоса у камеры наезда не видна");

            // Тактическая камера — двадцать два метра над землёй (RTS_Camera),
            // полоса — на высоте OverheadBuilder.Height над ногами.
            Near(UI.Billboard.Presence(22f - UI.OverheadBuilder.Height), 1f,
                 "с тактической высоты полоса видна целиком");

            float half = UI.Billboard.Presence((UI.Billboard.Near + UI.Billboard.Far) / 2f);
            Check(half > 0f && half < 1f, "между ними полоса проявляется, а не выскакивает");
        }

        /// <summary>
        /// Метка выхода (26 сентября, «я не смог выйти из лагеря»): ворота
        /// в кадре — метка над ними; вне кадра — у края экрана со стрелкой
        /// туда, куда поворачивать; за спиной — не в обратную сторону.
        /// </summary>
        private static void ExitMarkerPlace()
        {
            const float w = 1600f, h = 900f;

            var at = UI.ExitMarker.Place(new Vector3(800f, 450f, 10f), w, h, out var text);
            Check(text == "Выход" && Mathf.Abs(at.x - 800f) < 0.01f,
                  "ворота в кадре — метка над ними, без стрелки");

            at = UI.ExitMarker.Place(new Vector3(5000f, 450f, 10f), w, h, out text);
            Check(text.EndsWith("→") && Mathf.Abs(at.x - (w - UI.ExitMarker.Margin)) < 0.5f,
                  "ворота правее кадра — метка у правого края, стрелка вправо");

            // За спиной камеры WorldToScreenPoint отражает точку: ворота
            // сзади справа приходят слева. Стрелка обязана смотреть вправо.
            UI.ExitMarker.Place(new Vector3(-3000f, 450f, -10f), w, h, out text);
            Check(text.EndsWith("→"), "ворота за спиной справа — стрелка вправо, а не влево");

            // Метка места задачи (06.11) — тот же расчёт со своим словом.
            UI.ExitMarker.Place(new Vector3(800f, 5000f, 10f), w, h, "Шар", out text);
            Check(text == "↑ Шар", "место выше кадра — его имя у верхнего края, стрелка вверх");
            UI.ExitMarker.Place(new Vector3(800f, 450f, 10f), w, h, "Сундук Марги", out text);
            Check(text == "Сундук Марги", "место в кадре — одно имя, без стрелки");
        }

        private static void PlaceMarkerFit()
        {
            const float w = 1280f, h = 720f, line = 180f;
            // На первом шаге сна «← Умирающий» шире двойного отступа ExitMarker.
            var left = UI.ExitMarker.Place(new Vector3(-200f, 360f, 10f), w, h, "Умирающий", out var text);
            Check(text.StartsWith("←"), "у первой цели слева есть указатель");
            var (x, scale) = UI.PlaceMarker.FitHorizontal(left.x, w, line);
            Near(scale, 1f, "метка у края читается в штатном размере");
            Near(x - line * 0.5f, 12f, "у левого края целы и слово, и стрелка");

            // За спиной справа проекция отражается. Подгонка не меняет сторону указателя.
            var right = UI.ExitMarker.Place(new Vector3(-200f, 360f, -10f), w, h, "Умирающий", out text);
            Check(text.EndsWith("→"), "указатель за спиной смотрит в сторону поворота");
            (x, scale) = UI.PlaceMarker.FitHorizontal(right.x, w, line);
            Near(w - (x + line * 0.5f), 12f, "справа строка тоже не обрезана");

            (x, scale) = UI.PlaceMarker.FitHorizontal(w * 0.5f, w, line);
            Near(x, w * 0.5f, "метка над видимой целью остаётся на месте");
            Near(scale, 1f, "метка короткой строки не увеличивается");

            (x, scale) = UI.PlaceMarker.FitHorizontal(70f, 320f, 960f);
            Near(x, 160f, "сверхдлинная строка в узком окне центрируется");
            Near(960f * scale, 296f, "сверхдлинная строка входит в окно с полями");
        }

        /// <summary>
        /// Мысли Греховода (37-DEMO §8.7; автор, 23.10: «пробуй»): у дерева,
        /// пешки и постели последнее слово — его, у прочих вещей мысли нет;
        /// мысль тусклее реплики, а не ярче.
        /// </summary>
        private static void Thoughts()
        {
            var tree = InspectTexts.For("AxeTree");
            var pawn = InspectTexts.For("Pawn");
            var map = InspectTexts.For("Map");
            var bed = InspectTexts.For("Bed");
            Check(tree.HasValue && !string.IsNullOrEmpty(tree.Value.Thought)
                  && bed.HasValue && !string.IsNullOrEmpty(bed.Value.Thought)
                  && pawn.HasValue && !string.IsNullOrEmpty(pawn.Value.Thought)
                  && map.HasValue && string.IsNullOrEmpty(map.Value.Thought),
                  "мысли: у дерева, пешки и постели — мысль Греховода, у карты — нет");

            var bone = new Color(0.90f, 0.84f, 0.72f);
            var mind = UI.Letterbox.Thinking(bone);
            Check(mind.r < bone.r && mind.g < bone.g && mind.b < bone.b && Mathf.Approximately(mind.a, bone.a),
                  "мысли: тусклее реплики — тише, а не громче");
        }

        /// <summary>
        /// Наказание Жадности (docs/48-PUNISHMENT.md): невыплата тому, кто
        /// помнит деяние, — две ночи исправления с малой обидой, дальше —
        /// затянулось: обида больше обычной; без деяния — просто невыплата;
        /// мораль решает, сколько исправит.
        /// </summary>
        /// <summary>
        /// Знамя «Крыс» (32-CAMP §12): носит Хорь; пал — знамя ничьё; поднял
        /// Греховод — несёт он, и гибель прежнего носящего его уже не касается.
        /// </summary>
        private static void RatBannerHands()
        {
            RatBanner.Reset();
            Check(RatBanner.Holder == RatBanner.Bearer && !RatBanner.BySinbinder && !RatBanner.Named,
                  "знамя «Крыс»: в новой игре его несёт Хорь, имени ещё нет");
            Check(!RatBanner.Fell("Кто-то другой") && RatBanner.Holder == RatBanner.Bearer,
                  "знамя «Крыс»: гибель другого знамени не роняет");
            Check(RatBanner.Fell(RatBanner.Bearer) && string.IsNullOrEmpty(RatBanner.Holder),
                  "знамя «Крыс»: носящий пал — знамя ничьё");
            RatBanner.PickedUp();
            Check(RatBanner.BySinbinder && !RatBanner.Fell(RatBanner.Bearer),
                  "знамя «Крыс»: поднял Греховод — несёт он");
            Check(Wardrobe.Knows(RatBanner.Item), "знамя «Крыс» — вещь гардероба, на кость ей есть место");
            Check(RatBanner.Opinion(SinType.Pride) != null && RatBanner.Opinion(SinType.Greed) != null
                  && RatBanner.Opinion(SinType.Sloth) != null && RatBanner.Opinion(SinType.Wrath) == null,
                  "знамя «Крыс»: у трёх грехов демо — свои слова о нём, у прочих — молчание");
            RatBanner.Reset();
        }

        private static void PunishmentNights()
        {
            var plain = new SoulData("Без деяния", SinType.Greed, MoralType.Neutral, 1, 65f);
            float hurt = Punishment.Night(plain, SinType.Greed, out float none);
            Check(hurt == Punishment.Unpaid && none == 0f && plain.Get(SinType.Greed) == 65f,
                  "наказание: без деяния невыплата — только обида, Жадность не тронута");

            MemorySeed Bridge() => new MemorySeed { Object = Punishment.BridgeDeed, Story = "мост" };
            var marga = new SoulData("Нейтральный", SinType.Greed, MoralType.Neutral, 1, 65f, Bridge());

            float first = Punishment.Night(marga, SinType.Greed, out float fixedFirst);
            float second = Punishment.Night(marga, SinType.Greed, out _);
            Check(fixedFirst > 0f && first < Punishment.Unpaid && second < Punishment.Unpaid
                  && marga.Get(SinType.Greed) < 65f && Punishment.Overdue(marga),
                  "наказание: две ночи за деяние — Жадность ниже, обида меньше невыплаты");

            float greed = marga.Get(SinType.Greed);
            float third = Punishment.Night(marga, SinType.Greed, out float fixedThird);
            Check(third > Punishment.Unpaid && fixedThird == 0f && marga.Get(SinType.Greed) == greed,
                  "наказание: затянулось — исправления нет, обида больше обычной невыплаты");

            var wrath = new SoulData("Не та кара", SinType.Wrath, MoralType.Neutral, 1, 65f, Bridge());
            Check(Punishment.Night(wrath, SinType.Wrath, out _) == Punishment.Unpaid,
                  "наказание: отнимают не то, чего хочет грех деяния, — это не кара за него");

            var pious = new SoulData("Праведный", SinType.Greed, MoralType.Pious, 1, 65f, Bridge());
            var vicious = new SoulData("Порочный", SinType.Greed, MoralType.Vicious, 1, 65f, Bridge());
            Punishment.Night(pious, SinType.Greed, out float p);
            Punishment.Night(vicious, SinType.Greed, out float v);
            Check(p > v, "наказание: праведный принимает и исправляется сильнее порочного");
        }

        /// <summary>
        /// Сума по банкам (автор, 19 октября: «количество ячеек по количеству
        /// банок с максимумом 6»): ячеек столько, сколько банок; душу вынимают —
        /// банка остаётся; из рук душа наливается в банку под рукой, а если
        /// та полна — в первую пустую; Tab ходит только по банкам.
        /// </summary>
        private static void SatchelJars()
        {
            Satchel.Forget();
            Check(Satchel.Jars == Satchel.StartingJars && Satchel.At(Satchel.Jars).Empty
                  && Satchel.At(0).EmptyJar,
                  "сума: на старте три банки — и ни одной ячейки сверх них");

            var a = new SoulData("Первая", SinType.Greed, MoralType.Neutral, 1, 50f);
            var b = new SoulData("Вторая", SinType.Wrath, MoralType.Neutral, 1, 50f);
            Check(Satchel.Fill(Satchel.FreeJar(), a, SoulQuality.Shock) && Satchel.FreeJar() == 1,
                  "сума: жатва наливает в первую пустую банку");

            var taken = Satchel.TakeSoul(0);
            Check(taken.Soul == a && Satchel.Jars == Satchel.StartingJars && Satchel.At(0).EmptyJar,
                  "сума: душу вынули — банка осталась в суме пустой");

            Satchel.Fill(0, b, SoulQuality.Shock);   // под рукой банка 0 — полна
            Check(Satchel.JarFor() == 1, "сума: из рук — в банку под рукой, а если полна — в первую пустую");

            for (int i = 0; i < Satchel.Jars; i++) Satchel.Next();
            Check(Satchel.Selected == 0, "сума: Tab ходит по кругу банок, а не шести мест");

            Satchel.Fill(1, a, SoulQuality.Shock);
            Satchel.Fill(2, a, SoulQuality.Shock);
            Check(Satchel.FreeJar() < 0 && Satchel.JarFor() < 0 && !Satchel.Fill(Satchel.Jars, b, SoulQuality.Shock),
                  "сума: банки полны — налить некуда, лишней ячейки нет");

            Satchel.Forget();
        }

        /// <summary>
        /// Реплика с наездом (26 сентября, «почти все фразы Каргана требуют
        /// камеры»): из строки журнала берутся говорящий и слова; ремарка
        /// после кавычки — журналу, а не голосу; строка поступка — не реплика.
        /// </summary>
        private static void HeraldLines()
        {
            Check(Herald.Split("Карган: «Владыка, шар». Он ждёт у стола.", out var who, out var words)
                  && who == "Карган" && words == "Владыка, шар.",
                  "реплика: говорящий и слова — без ремарки после кавычки, с точкой из-за кавычки");
            Check(!Herald.Split("Одноглазый Хорь сбежал: ему страшно.", out _, out _),
                  "строка поступка — не реплика, наезда нет");
            Check(Herald.Relabel("Карган: «Владыка, шар». Он ждёт.", "Карган", "Карган Старый Ворон")
                  == "Карган Старый Ворон: «Владыка, шар». Он ждёт.",
                  "реплика: один человек — одна подпись в журнале, полным именем");
            Check(Herald.Hold("") >= 2f && Herald.Hold(new string('а', 400)) <= 7f,
                  "кадр держится, чтобы прочесть, и не дольше семи секунд");
        }

        /// <summary>
        /// Окно требует ответа — сума, журнал и облачка молчат (опись экранов
        /// 15 октября, docs/46-UI.md §1.1, пп. 3–5). И окно, ушедшее вместе
        /// со сценой, не держит их погашенными в следующей.
        /// </summary>
        private static void WindowsHush()
        {
            var canvas = NewObject("Холст окон").AddComponent<Canvas>();
            var panel = new GameObject("SelfCheck_Окно", typeof(RectTransform));
            panel.transform.SetParent(canvas.transform, false);

            bool before = UI.Modal.Any;
            UI.Modal.Open(panel);
            Check(UI.Modal.Any, "окно открыто — а сума и журнал о нём не знают");

            UnityEngine.Object.DestroyImmediate(panel);
            Check(UI.Modal.Any == before,
                  "окно ушло со сценой — а сума и журнал погашены и дальше");
        }

        /// <summary>
        /// Пол на виду (решение автора 15 октября, docs/08-FLOOR.md §8): над
        /// воином — полоса сил с чертой порога измождения и знак «окружён».
        /// До того усталость и окружение решали бой, а игрок видел их только
        /// причиной отказа. Набор из пула, собранный раньше, обязан их получить.
        /// </summary>
        private static void FloorOnSight()
        {
            var w = MakeWarrior("Пол на виду", SinType.Sloth, 30f);
            if (w == null) { Fail("не удалось собрать воина для полосы сил"); return; }

            var damageable = w.gameObject.AddComponent<Damageable>();
            var fatigue = w.gameObject.AddComponent<Fatigue>();
            w.gameObject.AddComponent<Engagement>();

            var root = UI.OverheadBuilder.Attach(w.gameObject, damageable);
            var ui = root != null ? root.GetComponent<UI.OverheadUI>() : null;
            Check(ui != null && ui.Stamina != null && ui.Surrounded != null,
                  "над воином нет полосы сил или знака окружения — пол снова невидим");

            var tick = root != null ? root.transform.Find("Полоса сил/Порог") as RectTransform : null;
            Check(tick != null && Mathf.Abs(tick.anchorMin.x - fatigue.ExhaustedBelow) < 0.001f,
                  "черта на полосе сил не на пороге измождения: игрок не увидит, где воин слабеет");

            Check(fatigue.ExhaustedBelow > 0f && fatigue.ExhaustedBelow < 1f,
                  "порог измождения вне полосы");
        }

        /// <summary>
        /// Склеп встречает отряд (docs/37-DEMO.md §0, 10 октября): сперва
        /// потеря, потом дело. Каргана нет — о нём говорят, и говорят так,
        /// как его не стало; дошёл — потери нет, «нас мало» говорит он сам.
        /// Каждая строка — реплика, на которую Herald даёт наезд: строка,
        /// которую он не разберёт, ушла бы журналом мимо глаз — та беда,
        /// из-за которой реплики Каргана и стали кадром (26 сентября).
        /// </summary>
        private static void CryptWelcome()
        {
            var F = CryptArrival.Fate.FellCovering;
            var S = CryptArrival.Fate.StayedCovering;
            var M = CryptArrival.Fate.Missing;
            var H = CryptArrival.Fate.Here;

            Check(CryptArrival.FateOf(true, true, true) == H
                  && CryptArrival.FateOf(false, true, true) == F
                  && CryptArrival.FateOf(false, true, false) == S
                  && CryptArrival.FateOf(false, false, false) == M,
                  "склеп: судьба Каргана — дошёл, пал прикрывая, остался прикрывать, не дошёл");

            Check(CryptArrival.Loss(H).Count == 0, "склеп: Карган дошёл — о потере ни слова");

            var loss = new HashSet<string>();
            foreach (var fate in new[] { F, S, M })
                if (CryptArrival.Loss(fate).Count == 1) loss.Add(CryptArrival.Loss(fate)[0]);
            Check(loss.Count == 3, "склеп: как Каргана не стало — три разных слова, а не одно на всё");

            Check(CryptArrival.Few(M, workshop: true).Count == 2
                  && CryptArrival.Few(M, workshop: false).Count == 1
                  && CryptArrival.Few(H, false)[0] != CryptArrival.Few(M, false)[0],
                  "склеп: «нас мало» — с мастерской следом, куда идти; Карган говорит своими словами");

            bool spoken = true;
            foreach (var fate in new[] { F, S, M, H })
            {
                var lines = new List<string>(CryptArrival.Loss(fate));
                lines.AddRange(CryptArrival.Few(fate, true));
                foreach (var line in lines)
                    if (!Herald.Split(Loc.F(line, "Вейн Тихий"), out var who, out _) || who != "Вейн Тихий")
                        spoken = false;
            }
            Check(spoken, "склеп: каждая строка встречи — реплика с наездом на говорящего");
        }

        /// <summary>
        /// Туман войны (§67): видно то, что видят свои; враг вне круга
        /// зрения скрыт; свои туманом не скрываются.
        /// </summary>
        private static void Fog()
        {
            // Туман ищет глаза поиском по сцене, а он не видит объектов
            // с HideAndDontSave — такими NewObject делает всё остальное.
            // Здесь объекты обычные; удаляются они в конце, как и прочие.
            var eye = Visible("Глаз").AddComponent<Warrior>();
            eye.Initialize(new SoulData("Глаз", SinType.Wrath, MoralType.Neutral, 1, 50f),
                ShellType.Skeleton, new RelationshipSystem(null));
            eye.transform.position = Vector3.zero;

            var near = Visible("Близкий").AddComponent<Warrior>();
            near.Initialize(new SoulData("Близкий", SinType.Wrath, MoralType.Neutral, 1, 50f),
                ShellType.Living, new RelationshipSystem(null), false, Team.Enemy);
            near.transform.position = new Vector3(5f, 0f, 0f);

            var far = Visible("Дальний").AddComponent<Warrior>();
            far.Initialize(new SoulData("Дальний", SinType.Wrath, MoralType.Neutral, 1, 50f),
                ShellType.Living, new RelationshipSystem(null), false, Team.Enemy);
            far.transform.position = new Vector3(0f, 0f, 19f);

            var fog = NewObject("Туман").AddComponent<FogOfWar>();
            var build = typeof(FogOfWar).GetMethod("Build",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (build == null) { Fail("у тумана нет Build — проверка тумана недостоверна"); return; }

            build.Invoke(fog, new object[] { new Bounds(Vector3.zero, new Vector3(40f, 1f, 40f)) });

            Check(!FogOfWar.Hides(near), "враг в круге зрения виден");
            Check(FogOfWar.Hides(far), "враг вне зрения скрыт туманом");
            Check(!FogOfWar.Hides(eye), "свои туманом не скрываются");
        }

        // ================= добыча =================

        /// <summary>
        /// Чего стоит труп.
        ///
        /// Здесь стоял Random.Range(5, 20), и случайность оттуда доходила
        /// до титула — то есть до рычага игрока. Разбор ведёт стенд
        /// (Tools/bench → ДОБЫЧА), но стенд считает на своей заглушке
        /// Mathf. Эта проверка — единственное место, где те же числа
        /// считает настоящий Юнити: если заглушка и движок разойдутся
        /// в округлении, разойдутся здесь.
        /// </summary>
        private static void Spoils()
        {
            var hunter = new SoulData("Ловчий", SinType.Greed, MoralType.Vicious, 1, 50f);

            int first = BodyWorth.Gold(ShellType.Zombie, hunter);
            int second = BodyWorth.Gold(ShellType.Zombie,
                new SoulData("Ловчий", SinType.Greed, MoralType.Vicious, 1, 50f));
            Same(second, first, "два одинаковых трупа стоят разного");

            // Числа те же, что печатает стенд. Расхождение означает,
            // что заглушка врёт, а не что баланс поехал.
            Same(first, 15, "Ловчий пролога стоит не того, что показал замер");
            Same(BodyWorth.Gold(ShellType.Zombie,
                    new SoulData("Охотник", SinType.Wrath, MoralType.Vicious, 1, 60f)),
                 10, "Охотник пролога стоит не того, что показал замер");

            var greedy = new SoulData("жадный", SinType.Greed, MoralType.Neutral, 1, 80f);
            var generous = new SoulData("щедрый", SinType.Greed, MoralType.Neutral, 1, -80f);
            var idle = new SoulData("унылый", SinType.Sloth, MoralType.Neutral, 1, 80f);

            Check(BodyWorth.Gold(ShellType.Zombie, greedy)
                > BodyWorth.Gold(ShellType.Zombie, generous),
                  "щедрый труп обязан быть беднее жадного");
            Check(BodyWorth.Gold(ShellType.Zombie, greedy)
                > BodyWorth.Gold(ShellType.Zombie, idle),
                  "унылый труп обязан быть беднее жадного");

            // С призрака нечего взять: тела нет, и это не «мало».
            Same(BodyWorth.Gold(ShellType.Ghost, greedy), 0,
                 "с призрака что-то сняли");
            Check(!BodyWorth.HasEquipment(ShellType.Ghost, greedy),
                  "на призраке нашлось снаряжение");

            // Трофей носит тот, кому он что-то значил.
            var proud = new SoulData("гордый", SinType.Pride, MoralType.Neutral, 1, 60f);
            Check(BodyWorth.HasEquipment(ShellType.Skeleton, proud),
                  "гордый лёг без трофея");
            Check(!BodyWorth.HasEquipment(ShellType.Skeleton, idle),
                  "унылый почему-то нёс трофей");
            Same(BodyWorth.Equipment(ShellType.Skeleton, idle), null,
                 "у трупа без снаряжения нашлось название предмета");
        }

        // ================= сохранение =================

        /// <summary>
        /// Снимок игры доходит до файла и возвращается целым.
        ///
        /// Стенду это не проверить: JsonUtility — настоящий Unity,
        /// и ведёт он себя по-своему. Плоские поля, никаких свойств,
        /// никаких словарей — узнаётся это обычно на пустом файле,
        /// который записался без единой ошибки.
        /// </summary>
        private static void Saving()
        {
            var wasCommitment = Commitment.On;
            var kept = new List<SquadRoster.Member>(SquadRoster.Members);

            try
            {
                SquadRoster.Set(new[]
                {
                    new SquadRoster.Member
                    {
                        Name = "Проба", Sin = SinType.Greed, Moral = MoralType.Vicious,
                        Intensity = 60f, Loyalty = 42f, UnpaidMissions = 3,
                        Leadership = 5f, IsCommander = true,
                        Trade = Trade.Hunter, Brother = true, Legend = true,
                        Shell = ShellType.Zombie,
                        Gear = new List<InventoryItem>
                        {
                            new InventoryItem("Топор пробы", "", ItemType.Equipment, attack: 2f),
                        },
                        Pocket = 5,
                        Seed = new MemorySeed { Story = "Проба: утонул у мельницы", Atoned = 2 },
                        Deeds = new List<Sinbinder.AOS.DeedRecord>
                            { new Sinbinder.AOS.DeedRecord { Type = Sinbinder.AOS.DeedType.Kill, Importance = 1.5f } },
                        Respect = 7f, Fear = 3f,
                    },
                    new SquadRoster.Member
                    {
                        Name = "Вторая", Sin = SinType.Sloth, Moral = MoralType.Pious,
                        Intensity = -30f, Loyalty = 71f, Gender = Gender.Female,
                        IsAway = true,
                    },
                });

                Commitment.Set(true);

                var snapshot = SaveSystem.Snapshot();
                Same(snapshot.Squad.Count, 2, "снимок взял не весь отряд");
                snapshot.Bag.Add(new InventoryItem("Мясо пробы", "", ItemType.Provision, 3));
                snapshot.ChestLooted = true;

                // Через текст и обратно: в игре между снимком и возвратом
                // всегда стоит файл, и проверять надо путь целиком.
                string json = JsonUtility.ToJson(snapshot);
                var back = JsonUtility.FromJson<SaveGame>(json);

                Check(back != null, "снимок не прочитался обратно");
                if (back == null) return;

                SquadRoster.Clear();
                Check(SaveSystem.Restore(back), "снимок не принят обратно");

                Same(SquadRoster.Members.Count, 2, "вернулся не весь отряд");
                if (SquadRoster.Members.Count < 2) return;

                var first = SquadRoster.Members[0];
                Same(first.Name, "Проба", "имя не пережило файл");
                Same(first.Sin, SinType.Greed, "грех не пережил файл");
                Same(first.Moral, MoralType.Vicious, "мораль не пережила файл");
                Near(first.Loyalty, 42f, "верность не пережила файл");
                Same(first.UnpaidMissions, 3, "долг не пережил файл");
                Check(first.IsCommander, "старшинство не пережило файл");
                Check(first.Gear != null && first.Gear.Count == 1 && first.Gear[0].Name == "Топор пробы"
                      && Math.Abs(first.Gear[0].AttackBonus - 2f) < 0.01f && first.Gear[0].Slot == GearSlot.Weapon,
                      "надетое не пережило файл");
                Same(first.Pocket, 5, "карман не пережил файл");
                Check(back.Bag.Count == 1 && back.Bag[0].Name == "Мясо пробы" && back.ChestLooted,
                      "мешок Греховода и открытый сундук не пережили файл");

                var second = SquadRoster.Members[1];
                Near(second.Intensity, -30f, "добродетель вернулась грехом: "
                                           + "знак спектра потерян");
                Same(second.Gender, Gender.Female, "пол не пережил файл — "
                                                 + "вернувшаяся женщина стала мужчиной");
                Check(second.IsAway, "уход на вылазку не пережил файл — «С начала доли» "
                                   + "в разгроме теряла ушедших и старшего (§105.7)");
                Check(!first.IsAway, "оставшийся в лагере записан ушедшим");
                Same(first.Trade, Trade.Hunter, "ремесло не пережило файл — лучник "
                                              + "после «С начала доли» без колчана (§105.13)");
                Check(first.Brother, "братство не пережило файл — братья после загрузки чужие");
                Check(first.Legend, "слава не пережила файл");
                Check(second.Trade == Trade.None && !second.Brother && !second.Legend,
                      "ремесло, братство или слава приписаны тому, у кого их не было");
                Same(first.Shell, ShellType.Zombie, "тело не пережило файл — зомби вернулся скелетом");
                // Проверка сохранений 23.11: история выкованного и путь к званию.
                Check(first.Seed != null && first.Seed.Story == "Проба: утонул у мельницы" && first.Seed.Atoned == 2,
                      "история выкованного не пережила файл — после загрузки он помнил чужую жизнь");
                Check(second.Seed == null, "истории не было — после файла её и нет");
                Check(first.Deeds != null && first.Deeds.Count == 1 && first.Deeds[0].Type == Sinbinder.AOS.DeedType.Kill
                      && Math.Abs(first.Respect - 7f) < 0.01f && Math.Abs(first.Fear - 3f) < 0.01f,
                      "подвиги, уважение и страх не пережили файл — путь к званию обнулялся");
                Same(second.Shell, ShellType.Skeleton, "тело по умолчанию — не скелет");

                Check(Commitment.On, "режим обязательств не пережил файл — "
                                   + "ответственную игру можно было бы открыть свободной");

                // Начало доли (решение автора): отметка помнит долю, а в игре
                // с обязательством вернуться к ней нельзя — уговор режима.
                // Доля набега от прежней игры в редакторе (StagedScene сбрасывает только запуск игры) —
                // 25.11 после съёмки Shorts проверка падала на ней, а не на отметке.
                SaveSystem.StagedScene = null;
                SaveSystem.MarkCheckpoint("Prologue_Camp");
                Check(SaveSystem.Checkpoint != null && SaveSystem.Checkpoint.Scene == "Prologue_Camp",
                      "отметка начала доли помнит долю");
                Check(Commitment.On && !SaveSystem.CanRestartPart,
                      "в игре с обязательством «С начала доли» не предлагается");

                // Файл другого уклада обязан быть отвергнут целиком.
                back.Version = SaveGame.Current + 1;
                Check(!SaveSystem.Restore(back),
                      "снимок чужого уклада прочитан: половина состояния "
                    + "хуже, чем ничего, потому что выглядит целой");
            }
            finally
            {
                SquadRoster.Set(kept);
                Commitment.Set(wasCommitment);
            }
        }

        private static Warrior SavedWarrior(string name, string id, GameObject holder)
        {
            var warrior = holder.AddComponent<Warrior>();
            warrior.Initialize(new SoulData(name, SinType.Greed, MoralType.Neutral, 1), ShellType.Skeleton,
                null, warriorId: id);
            return warrior;
        }

        private static void SavingCryptSandbox()
        {
            var beforeEpilogue = JsonUtility.FromJson<SaveGame>("{\"Scene\":\"Crypt_Entrance\"}");
            Check(!beforeEpilogue.OpensCryptSandbox, "ранняя запись склепа не пропускает эпилог");

            var opened = new SaveGame { Scene = Crypt.CryptMap.SceneName, CryptSandboxOpened = true };
            var reopened = JsonUtility.FromJson<SaveGame>(JsonUtility.ToJson(opened));
            Check(reopened.OpensCryptSandbox, "песочница остаётся открытой при загрузке до первой вылазки");

            var olderExpedition = JsonUtility.FromJson<SaveGame>(
                "{\"Scene\":\"Crypt_Entrance\",\"AutoExpeditions\":[{\"Phase\":2}]}");
            Check(olderExpedition.OpensCryptSandbox, "старая запись с вылазкой возвращает в песочницу");
            olderExpedition.Scene = "Camp_Day";
            Check(!olderExpedition.OpensCryptSandbox, "наличие вылазки не открывает песочницу в другой сцене");
        }

        private static void SavingCryptSquad()
        {
            var guard = SavedWarrior("Сторож пробы", "selfcheck-crypt-guard", NewObject("Сторож склепа"));
            var scout = SavedWarrior("Разведчик пробы", "selfcheck-crypt-scout", NewObject("Разведчик склепа"));
            var inactiveParent = NewObject("Скрытый отряд");
            scout.transform.SetParent(inactiveParent.transform);
            inactiveParent.SetActive(false);

            var savedGuard = new SavedMember { Name = guard.DisplayName, WarriorId = guard.Id };
            var savedScout = new SavedMember { Name = scout.DisplayName, WarriorId = scout.Id, IsAway = true };
            var save = new SaveGame
            {
                Scene = Crypt.CryptMap.SceneName,
                CryptSandboxOpened = true,
                Squad = new List<SavedMember> { savedScout, savedGuard },
            };
            var bodies = new[] { guard, scout };
            Check(SaveSystem.CryptSquadMatches(save, bodies) &&
                  SaveSystem.CryptSquadMatches(save, new[] { guard }),
                "совпавший состав можно загрузить в той же сцене со скрытым или отсутствующим ушедшим");

            savedScout.IsAway = false;
            Check(!SaveSystem.CryptSquadMatches(save, bodies),
                "запись до вылазки требует вернуть скрытого бойца в склеп");
            inactiveParent.SetActive(true);
            Check(SaveSystem.CryptSquadMatches(save, bodies),
                "порядок бойцов в записи не меняет совпадение состава");
            Check(!SaveSystem.CryptSquadMatches(save, new[] { guard }),
                "запись до потери бойца требует пересобрать отряд даже без текущих вылазок");

            savedScout.IsAway = true;
            Check(!SaveSystem.CryptSquadMatches(save, bodies),
                "запись с вылазкой требует убрать бойца, который успел вернуться");
            inactiveParent.SetActive(false);
            savedGuard.WarriorId = "selfcheck-crypt-namesake";
            Check(!SaveSystem.CryptSquadMatches(save, bodies),
                "одноимённый боец с другим идентификатором не заменяет сохранённого");
            savedGuard.WarriorId = null;
            Check(!SaveSystem.CryptSquadMatches(save, bodies),
                "для старой записи без идентификатора готового бойца нужен новый состав сцены");
        }

        private static void SavingExpeditionCondition()
        {
            var kept = new List<SquadRoster.Member>(SquadRoster.Members);
            var warrior = SavedWarrior("Боец после вылазки", "selfcheck-expedition-condition", NewObject("Боец после вылазки"));
            var body = warrior.gameObject.AddComponent<Damageable>();
            var saved = new SquadRoster.Member
            {
                Name = warrior.DisplayName,
                WarriorId = warrior.Id,
                HealthFraction = 0.4f,
                Loyalty = 32f,
                IsCommander = true,
                UnpaidMissions = 3,
                Pocket = 4,
            };
            var rosterMember = saved;
            rosterMember.Pocket = 11;

            try
            {
                warrior.Pocket(15);
                SquadRoster.Set(new[] { rosterMember });
                warrior.RestoreExpeditionCondition(saved);
                warrior.RestoreExpeditionCondition(saved);
                Near(body.HP, body.MaxHP * 0.4f, "запись возвращает раны на настоящее тело бойца");
                Near(warrior.Loyalty, 32f, "запись возвращает верность бойца");
                Check(warrior.IsCommander && warrior.UnpaidMissions == 3 && warrior.PocketGold == 4,
                    "повторное восстановление сохраняет старшинство, долг и точную сумму в кармане");
                var snapshot = new List<SquadRoster.Member>(SquadRoster.SaveSnapshot(new[] { warrior }, true));
                Check(snapshot.Count == 1 && snapshot[0].Pocket == 4,
                    "снимок склепа записывает карман живого бойца");
                if (snapshot.Count == 1)
                    Near(snapshot[0].HealthFraction, 0.4f, "снимок склепа записывает раны живого бойца");

                saved.HealthFraction = 0f;
                saved.IsCommander = false;
                saved.UnpaidMissions = 0;
                saved.Pocket = 0;
                warrior.RestoreExpeditionCondition(saved);
                Near(body.HP, body.MaxHP, "старая запись без доли здоровья возвращает бойца целым");
                Check(!warrior.IsCommander && warrior.UnpaidMissions == 0 && warrior.PocketGold == 0,
                    "восстановление снимает старшинство и убирает долг и монеты из будущего");
                Check(SquadRoster.TryGet(saved.Name, out var unchanged) && unchanged.Pocket == rosterMember.Pocket,
                    "восстановление тела не меняет карман в реестре");
            }
            finally
            {
                SquadRoster.Set(kept);
            }
        }

        private static void SavingEquipment()
        {
            const string name = "Проверка сохранения снаряжения";
            var keptRoster = new List<SquadRoster.Member>(SquadRoster.Members);
            var keptSave = SaveSystem.Snapshot();
            var keptBag = PlayerInventory.Instance;
            // Подставляем настоящий мешок, не запуская Awake временного компонента.
            var inventoryInstance = typeof(PlayerInventory).GetProperty(nameof(PlayerInventory.Instance));
            var bagObject = NewObject("Мешок проверки снаряжения");
            bagObject.SetActive(false);
            var bag = bagObject.AddComponent<PlayerInventory>();
            var body = Visible("Тело проверки снаряжения");

            try
            {
                inventoryInstance.SetValue(null, bag);
                var warrior = SavedWarrior(name, null, body);
                var blade = new InventoryItem("Меч пробы", "", ItemType.Equipment, attack: 2f);
                var shield = new InventoryItem("Щит пробы", "", ItemType.Equipment, defense: 3f, slot: GearSlot.Offhand);
                SquadRoster.Set(new[] { new SquadRoster.Member { Name = name, WarriorId = warrior.Id } });
                Check(warrior.Give(blade) && bag.AddItem(shield), "снаряжение пробы готово к передаче");

                var before = EquipmentRoundTrip();
                Same(before.Squad[0].Equipment?.Count, 1, "снимок увидел оружие на живом воине");
                Check(SquadRoster.Members[0].Equipment == null && SquadRoster.Members[0].Gear == null,
                    "снимок обновляет снаряжение в записи без изменения реестра");

                Check(SquadGear.Hand(warrior, shield, bag, out _), "щит передан из мешка воину");
                var after = EquipmentRoundTrip();
                Check(after.Bag.Count == 0 && after.Squad[0].Equipment?.Count == 2,
                    "снимок после передачи оставляет щит только на воине");

                var missingScene = JsonUtility.FromJson<SaveGame>(JsonUtility.ToJson(before));
                missingScene.Scene = "SelfCheck_missing_scene_" + Guid.NewGuid().ToString("N");
                Check(!SaveSystem.ReturnTo(missingScene) && warrior.Worn(GearSlot.Offhand)?.Id == shield.Id && bag.Count == 0,
                    "недоступная сцена оставляет снаряжение и мешок на месте");

                for (int attempt = 0; attempt < 2; attempt++)
                {
                    Check(SaveSystem.ReturnTo(before), "запись до передачи открывается в той же доле");
                    Check(warrior.Worn(GearSlot.Weapon)?.Id == blade.Id && warrior.Worn(GearSlot.Offhand) == null
                          && warrior.Carried.Count == 1 && bag.Count == 1 && bag.GetAllItems()[0].Id == shield.Id,
                        "возврат до передачи снимает щит и оставляет ровно один экземпляр в мешке");
                    Check(SaveSystem.ReturnTo(after), "запись после передачи открывается в той же доле");
                    Check(warrior.Worn(GearSlot.Weapon)?.Id == blade.Id && warrior.Worn(GearSlot.Offhand)?.Id == shield.Id
                          && warrior.Carried.Count == 2 && bag.Count == 0,
                        "возврат после передачи восстанавливает обе руки и пустой мешок");
                }

                // В старой записи мог одновременно сохраниться щит из устаревшего реестра и из мешка.
                string legacyJson = "{\"Version\":1,\"Squad\":[{\"Name\":\"" + name + "\",\"Gear\":["
                    + JsonUtility.ToJson(blade) + "," + JsonUtility.ToJson(shield) + "]}],\"Shelf\":[],\"Bag\":["
                    + JsonUtility.ToJson(shield) + "]}";
                var legacy = JsonUtility.FromJson<SaveGame>(legacyJson);
                Check(SaveSystem.Restore(legacy), "старая запись со списком вещей читается");
                Check(warrior.Worn(GearSlot.Weapon)?.Id == blade.Id && warrior.Worn(GearSlot.Offhand) == null
                      && bag.Count == 1 && bag.GetAllItems()[0].Id == shield.Id,
                    "старый список надевает меч и оставляет единственный щит в мешке");

                UnityEngine.Object.DestroyImmediate(body);
                // Запись со снимком души не ставит её на месте пропавшего тела:
                // такую запись ReturnTo открывает пересборкой сцены (f03).
                int bagBefore = bag.Count;
                Check(!SaveSystem.Restore(after) && bag.Count == bagBefore,
                    "запись с душой без прежнего тела не грузится на месте и ничего не трогает");
                // Старая запись без снимка души по-прежнему грузится на месте.
                var noSoul = JsonUtility.FromJson<SaveGame>(JsonUtility.ToJson(after));
                foreach (var member in noSoul.Squad)
                {
                    member.HasSoulSpectra = false;
                    member.SoulSpectra = null;
                    member.SoulId = null;
                    member.SoulPersonId = null;
                }
                Check(SaveSystem.Restore(noSoul), "снаряжение восстанавливается при отсутствии прежнего тела");
                var restoredHolder = NewObject("Тело из записи");
                restoredHolder.SetActive(false);
                var restored = Expedition.Summon(restoredHolder, SquadRoster.Members[0], new RelationshipSystem(null));
                Check(restored.Worn(GearSlot.Weapon)?.Id == blade.Id && restored.Worn(GearSlot.Offhand)?.Id == shield.Id
                      && restored.Carried.Count == 2 && bag.Count == 0,
                    "созданный заново воин получает оба сохранённых места без копий в мешке");
            }
            finally
            {
                if (body != null) UnityEngine.Object.DestroyImmediate(body);
                inventoryInstance.SetValue(null, keptBag);
                SaveSystem.Restore(keptSave);
                SquadRoster.Set(keptRoster);
            }
        }

        private static SaveGame EquipmentRoundTrip()
            => JsonUtility.FromJson<SaveGame>(JsonUtility.ToJson(SaveSystem.Snapshot()));

        private static void SavingCustody()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var original = SoulCustody.Capture(scene);
            try
            {
                Satchel.Forget();
                Crypt.CryptHands.Forget();
                Check(Satchel.AddJar(), "добытая банка не добавилась к пробе записи");
                for (int i = 0; i < Satchel.Jars - 1; i++) Satchel.Next();

                var memory = new MemorySeed { Story = "Помнит переход через реку." };
                memory.NarrativePerks.Add(new NarrativePerk { PerkName = "Проводник" });
                var inJar = new SoulData("Душа в банке", SinType.Pride, MoralType.Neutral, 2, 48f, memory);
                inJar.Set(SinType.Envy, -22f);
                inJar.Remember("Проводник");
                var inHand = new SoulData("Душа в руках", SinType.Greed, MoralType.Neutral, 1, 19f);
                Check(Satchel.Fill(3, inJar, SoulQuality.Acceptance)
                      && Crypt.CryptHands.TakeSoul(inHand, SoulQuality.Fading),
                    "проба мест хранения душ не подготовилась");

                var snapshot = SaveSystem.Snapshot();
                // Снимок в памяти должен быть отделён от живой души.
                inJar.Set(SinType.Envy, 40f);
                memory.NarrativePerks[0].PerkName = "Чужой перк";
                Satchel.TakeSoul(3);
                Crypt.CryptHands.Drop();
                Crypt.CryptHands.TakeShell(ShellType.Zombie);

                var loaded = JsonUtility.FromJson<SaveGame>(JsonUtility.ToJson(snapshot));
                if (loaded == null || loaded.SoulCustody == null)
                {
                    Fail("места хранения душ не пережили JSON");
                    return;
                }
                Check(SoulCustody.IsValid(loaded.SoulCustody, loaded.Shelf),
                    "исправная запись мест хранения душ отклоняется");
                SoulCustody.Restore(loaded.SoulCustody, scene);

                Same(Satchel.Jars, 4, "запись потеряла число банок");
                Same(Satchel.Selected, 3, "запись потеряла выбранную банку");
                Check(Satchel.At(0).EmptyJar, "загрузка заполнила пустую банку");
                var jar = Satchel.At(3);
                Check(jar.FullJar && jar.Soul.Id == inJar.Id && jar.Quality == SoulQuality.Acceptance,
                    "запись перепутала душу, её банку или свежесть");
                if (jar.FullJar)
                {
                    Near(jar.Soul.Get(SinType.Envy), -22f, "банка потеряла второй спектр");
                    Same(jar.Soul.EarnedTitle, "Проводник", "банка потеряла титул души");
                    Same(jar.Soul.Memory?.NarrativePerks?[0]?.PerkName, "Проводник", "банка потеряла перк души");
                }
                Check(Crypt.CryptHands.HasSoul && !Crypt.CryptHands.HasShell &&
                      Crypt.CryptHands.Soul.Id == inHand.Id && Crypt.CryptHands.Quality == SoulQuality.Fading,
                    "запись потеряла душу в руках или оставила тело из будущего");

                Check(!SoulCustody.IsValid(loaded.SoulCustody,
                          new[] { SaveSystem.Record(inJar, SoulQuality.Acceptance) }),
                    "одна душа принята одновременно в банке и на полке");
                SoulCustody.Restore(null, scene);
                Check(Satchel.Jars == Satchel.StartingJars && Satchel.At(0).EmptyJar && Crypt.CryptHands.Empty,
                    "старая запись не убрала содержимое рук и сумы из будущего");
            }
            finally
            {
                SoulCustody.Restore(original, scene);
            }
        }

        // ================= утверждения =================

        private static void Check(bool condition, string what)
        {
            if (condition) _report.Passed++;
            else _report.Failures.Add(what);
        }

        private static void Fail(string what) => _report.Failures.Add(what);

        private static void Near(float actual, float expected, string what, float eps = 0.01f)
            => Check(Mathf.Abs(actual - expected) <= eps, $"{what}: ожидалось {expected}, получено {actual}");

        private static void Same(object actual, object expected, string what)
            => Check(Equals(actual, expected), $"{what}: ожидалось {expected}, получено {actual}");

        // ================= спектры =================

        private static void Spectra()
        {
            var soul = new SoulData("Пробный", SinType.Greed, MoralType.Neutral, 1, 60f);

            Near(soul.Get(SinType.Greed), 60f, "Жадность легла в свою шкалу");
            Near(soul.Get(SinType.Wrath), 0f, "остальные шкалы пусты");
            Same(soul.Sin, SinType.Greed, "доминирующий грех");
            Near(soul.SinIntensity, 60f, "интенсивность доминирующего");

            soul.Set(SinType.Wrath, 500f);
            Near(soul.Get(SinType.Wrath), 100f, "верхний предел шкалы");

            soul.Change(SinType.Wrath, -1000f);
            Near(soul.Get(SinType.Wrath), -100f, "нижний предел шкалы");

            // Шкалы независимы: это и была вся суть правки.
            Near(soul.Get(SinType.Greed), 60f, "изменение одной шкалы не трогает другие");

            // Доминирует наиболее удалённая от нуля, а не наибольшая:
            // святая душа определяется добродетелью так же, как порочная пороком.
            var saint = new SoulData("Праведник", MoralType.Pious, 1,
                new[] { 30f, 0f, 0f, 0f, 0f, 0f, -80f });
            Same(saint.Sin, SinType.Sloth, "доминирует шкала, дальше всех от нуля");
            Near(saint.SinIntensity, -80f, "доминирующее значение отрицательно");

            var balanced = new SoulData("Ровный", MoralType.Neutral, 1,
                new[] { 70f, 0f, 0f, 0f, 0f, 0f, -70f });
            Near(balanced.AverageSpectrum, 0f, "среднее по шкалам");

            // Ни одна шкала не выражена — описание не должно врать.
            var blank = new SoulData("Никакой", MoralType.Neutral, 1, new float[7]);
            Check(blank.GetSpectraDescription().Contains("Ничем не выделяется"),
                "пустая душа описывается честно");
        }

        // ================= перенос старых душ =================

        private static void Migration()
        {
            // Так выглядит душа, сохранённая до введения семи шкал:
            // массива нет, есть номер греха и интенсивность.
            foreach (var empty in new[] { (float[])null, new float[0] })
            {
                var soul = new SoulData("Старая", SinType.Greed, MoralType.Neutral, 1, 0f);
                SetPrivate(soul, "_spectra", empty);
                SetPrivate(soul, "_sinType", (int)SinType.Wrath);
                SetPrivate(soul, "_sinIntensity", 70f);

                string label = empty == null ? "массив null" : "массив пуст";
                Near(soul.Get(SinType.Wrath), 70f, $"перенос старой души ({label})");
                Same(soul.Sin, SinType.Wrath, $"грех старой души сохранён ({label})");
            }

            // Массив уже заполнен — старые поля не должны его перебить.
            var modern = new SoulData("Новая", MoralType.Neutral, 1,
                new[] { 0f, 0f, 0f, 0f, 0f, 0f, 55f });
            SetPrivate(modern, "_sinType", (int)SinType.Greed);
            SetPrivate(modern, "_sinIntensity", 90f);
            Near(modern.Get(SinType.Greed), 0f, "заполненный массив не перетирается наследием");
            Same(modern.Sin, SinType.Sloth, "доминирующий грех берётся из массива");
        }

        private static void SetPrivate(object target, string field, object value)
        {
            var f = target.GetType().GetField(field,
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (f == null) { Fail($"поле {field} не найдено — проверка переноса недостоверна"); return; }
            f.SetValue(target, value);
        }

        // ================= копирование =================

        private static void Copying()
        {
            var source = new SoulData("Оригинал", MoralType.Vicious, 3,
                new[] { 10f, 20f, 30f, 40f, 50f, 60f, 70f });

            var copy = new SoulData(source);

            for (int i = 0; i < SoulData.SpectrumCount; i++)
                Near(copy.Get((SinType)i), source.Get((SinType)i), $"копия сохраняет шкалу {(SinType)i}");

            Check(copy.Id != source.Id, "у копии новый идентификатор");
            Same(copy.Moral, source.Moral, "копия сохраняет мораль");

            copy.Set(SinType.Greed, 0f);
            Near(source.Get(SinType.Greed), 10f, "правка копии не трогает оригинал");
        }

        // ================= распад души =================

        private static void Decay()
        {
            var seed = new MemorySeed { Story = "Была нянькой", NarrativePerks = new List<NarrativePerk>() };
            var source = new SoulData("Покойник", MoralType.Neutral, 2,
                new[] { 60f, 0f, 0f, 0f, 0f, 0f, 0f }, seed);

            var fresh = SoulDecay.Harvest(source, SoulQuality.Shock);
            Near(fresh.Get(SinType.Greed), 60f, "свежая душа не теряет характера");
            Check(fresh.HasMemory, "свежая душа помнит себя");

            var fading = SoulDecay.Harvest(source, SoulQuality.Fading);
            Near(fading.Get(SinType.Greed), 33f, "гаснущая душа тускнеет");
            Check(!fading.HasMemory, "гаснущая душа теряет историю");
            Check(fading.Memory != null && fading.Memory.NarrativePerks != null,
                "но повадки при ней остаются");

            var gone = SoulDecay.Harvest(source, SoulQuality.Dissolved);
            Near(gone.Get(SinType.Greed), 12f, "распавшаяся душа почти ровная");
            Check(gone.Memory == null, "распавшаяся душа не помнит ничего");

            // Собранная душа — копия. Тело на поле не должно меняться.
            Near(source.Get(SinType.Greed), 60f, "сбор не портит исходную душу");
            Check(source.HasMemory, "сбор не стирает исходную память");

            // Чем позже собрана, тем меньше осталось. Иначе смерть ничего не стоит.
            Check(SoulDecay.SpectrumFactor(SoulQuality.Shock)
                  > SoulDecay.SpectrumFactor(SoulQuality.Acceptance)
                  && SoulDecay.SpectrumFactor(SoulQuality.Acceptance)
                  > SoulDecay.SpectrumFactor(SoulQuality.Fading)
                  && SoulDecay.SpectrumFactor(SoulQuality.Fading)
                  > SoulDecay.SpectrumFactor(SoulQuality.Dissolved),
                "качество убывает строго со временем");

            Check(SoulDecay.Harvest(null, SoulQuality.Shock) == null, "сбор пустой души не падает");

            Shelf();
        }

        /// <summary>
        /// Душа, записанная на полку и прочитанная обратно.
        ///
        /// Полка теряла **пол, ремесло и заслуженное имя**: конструктор
        /// их не берёт, и душа вставала мужчиной без ремесла и без имени.
        /// Женщина переставала быть женщиной — против правила о том, что
        /// женские лица уникальны, — охотник переставал быть охотником,
        /// а первая фраза поднятого теряла и руки, и имя.
        ///
        /// Зовём тот же код, которым пишет и читает игра
        /// (<c>SaveSystem.Record</c> и <c>SaveSystem.Soul</c>), а не свою
        /// копию перекладки: копия проверяла бы саму себя.
        /// </summary>
        private static void Shelf()
        {
            var her = new SoulData("Сквип", MoralType.Vicious, 2,
                new[] { 60f, 0f, 0f, 0f, 0f, 0f, 0f }, null, Gender.Female);
            her.SetTrade(Trade.Hunter);
            her.Remember("Костекоп");

            var back = SaveSystem.Soul(SaveSystem.Record(her, SoulQuality.Shock));

            Check(back.Gender == Gender.Female, "полка не меняет пол души");
            Check(back.Trade == Trade.Hunter, "полка не теряет ремесло");
            Check(back.EarnedTitle == "Костекоп", "полка помнит заслуженное имя");
            Check(back.Moral == MoralType.Vicious, "полка не теряет мораль");
            Near(back.Get(SinType.Greed), 60f, "полка не теряет характера");

            // Старая запись новых полей не знает: нули обязаны читаться
            // как «мужчина, ремесла нет, имени нет», а не падать.
            var old = new SavedSoul
            {
                Name = "Гертон",
                Moral = (int)MoralType.Neutral,
                Level = 1,
                Spectra = new float[7],
                Quality = (int)SoulQuality.Fading,
            };

            var read = SaveSystem.Soul(old);
            Check(read != null && read.Gender == Gender.Male,
                "старая запись читается мужчиной, а не падает");
            Check(read.Trade == Trade.None, "у старой записи ремесла нет");
            Check(read.EarnedTitle == "", "у старой записи имени нет");

            Check(SaveSystem.Record(null, SoulQuality.Shock) == null,
                "пустая душа в запись не ложится");
            Check(SaveSystem.Soul(null) == null, "пустая запись не поднимается");
        }

        // ================= оболочки =================

        private static void Shells()
        {
            var shell = ScriptableObject.CreateInstance<ShellData>();
            shell.shellName = "Волчье тело";
            shell.bindStrength = 0.5f;
            shell.spectrumBias = new float[SoulData.SpectrumCount];
            shell.spectrumBias[(int)SinType.Wrath] = 40f;
            shell.spectrumBias[(int)SinType.Greed] = -20f;

            var soul = new SoulData("Терпеливый", MoralType.Pious, 1, new float[7]);

            ShellBinder.Bind(soul, shell);
            Near(soul.Get(SinType.Wrath), 20f, "плоть тянет душу на себя");
            Near(soul.Get(SinType.Greed), -10f, "смещение работает в обе стороны");

            // Дрейф необратим и накапливается: второй раз в волка — дальше.
            ShellBinder.Bind(soul, shell);
            Near(soul.Get(SinType.Wrath), 40f, "дрейф накапливается при повторном связывании");

            for (int i = 0; i < 20; i++) ShellBinder.Bind(soul, shell);
            Near(soul.Get(SinType.Wrath), 100f, "дрейф упирается в предел шкалы");

            ShellBinder.Bind(null, shell);
            ShellBinder.Bind(soul, null);
            _report.Passed++; // не упало на пустых аргументах

            var quiet = ScriptableObject.CreateInstance<ShellData>();
            quiet.spectrumBias = new float[SoulData.SpectrumCount];
            Check(quiet.DescribeBias().Contains("ничего не навязывает"),
                "нейтральное тело описывается честно");

            UnityEngine.Object.DestroyImmediate(shell);
            UnityEngine.Object.DestroyImmediate(quiet);
        }

        // ================= искушения =================

        private static void Temptation()
        {
            var context = new DecisionContext();
            context.CarriedItems = new List<InventoryItem>
            {
                new InventoryItem("Золочёный клинок", "", ItemType.Equipment, 1, SinType.Greed, 50f)
            };

            var scores = new Dictionary<ActionType, float>
            {
                { ActionType.Loot, 0f }, { ActionType.ObeyCommand, 0f }, { ActionType.Attack, 0f }
            };

            TemptationResolver.Apply(scores, context);

            Near(scores[ActionType.Loot], 10f, "предмет тянет к добыче");
            Near(scores[ActionType.ObeyCommand], -3f, "и мешает слушать приказ");
            Near(scores[ActionType.Attack], 0f, "не задевая непричастные действия");

            Near(TemptationResolver.Sum(context, SinType.Greed), 50f, "сумма искушения по греху");
            Near(TemptationResolver.Sum(context, SinType.Wrath), 0f, "чужой грех не считается");

            // Действия, которых нет среди кандидатов, добавляться не должны.
            var narrow = new Dictionary<ActionType, float> { { ActionType.Idle, 0f } };
            TemptationResolver.Apply(narrow, context);
            Same(narrow.Count, 1, "искушение не выдумывает новых кандидатов");

            TemptationResolver.Apply(null, context);
            TemptationResolver.Apply(scores, null);
            Near(TemptationResolver.Sum(null, SinType.Greed), 0f, "сумма по пустому контексту");
            _report.Passed++; // не упало на пустых аргументах
        }

        // ================= геометрия =================

        private static void Geometry()
        {
            var victim = NewObject("жертва");
            victim.transform.position = Vector3.zero;
            victim.transform.rotation = Quaternion.LookRotation(Vector3.forward);

            Check(Facing.IsFromBehind(victim.transform, new Vector3(0f, 0f, -5f)),
                "удар точно со спины распознан");
            Check(!Facing.IsFromBehind(victim.transform, new Vector3(0f, 0f, 5f)),
                "удар в лицо спиной не считается");
            Check(!Facing.IsFromBehind(victim.transform, new Vector3(5f, 0f, 0f)),
                "удар сбоку спиной не считается");

            Near(Facing.DamageMultiplier(victim.transform, new Vector3(0f, 0f, -5f)),
                Facing.RearMultiplier, "удар в спину бьёт сильнее");
            Near(Facing.DamageMultiplier(victim.transform, new Vector3(0f, 0f, 5f)),
                1f, "удар в лицо бьёт как обычно");

            // Высота не должна превращать удар в лицо в удар в спину.
            Check(!Facing.IsFromBehind(victim.transform, new Vector3(0f, 10f, 5f)),
                "разница высот не меняет сектор");

            Check(!Facing.IsFromBehind(null, Vector3.zero), "пустая цель не падает");
            Check(!Facing.IsFromBehind(victim.transform, Vector3.zero),
                "совпадение позиций не считается ударом в спину");
        }

        // ================= место не обновляется (Survivors, план 69 §7 п.1б) =================

        // ── Сторож сохранений (автор, 23.11: «полную проверку все и везде где нужно и как нужно
        // сохранять»). Запись — список, который пишут руками; система, написанная без шага
        // «в SaveGame и SaveSystem», жила до закрытия игры, и это находилось через недели.
        // Теперь у каждой статической коллекции игры — пометка, что с ней при записи.
        // Новая без пометки роняет проверку: решать надо сразу. Пометки:
        //   запись — пишется в SaveGame;   сцена — живёт одну сцену/бой, строится заново;
        //   кэш — справочник, звуки, таблицы;   партия — «Перетягивание», до конца партии;
        //   раз — «уже сказано/показано», после загрузки может повториться (некритично).
        private static readonly Dictionary<string, string> StateKinds = Kinds(
            // запись: SaveGame / SaveSystem (или PlayerPrefs — помечено)
            ("запись", "AOS.MemoryProcessor._pending AOS.EmotionSystem._pending Crypt.CryptUpgrades._brought Crypt.CryptUpgrades._installed " +
                       "Crypt.MissionBoard.ActiveJourneys Gameplay.ExpeditionMemoryLedger.Entries Gameplay.ExpeditionReplayArchive.Entries " +
                       "Gameplay.PersonalExpedition.Progress Gameplay.SquadRoster._members Gameplay.Survivors._all Gameplay.Lesson._given " +
                       "Gameplay.TrophyChest._restoreContents Gameplay.FallenBag.Live Core.Satchel._jars " +
                       "Core.Records._have Core.Controls.Keys Core.Prefs._map"),   // пластинки, клавиши, настройки — Core.Prefs (файл на флешке), навсегда; тайники забываются новой игрой
            // сцена: живые объекты, бой, разговор — строятся заново
            ("сцена", "AOS.AOSStats._actions AOS.AOSStats._voices AOS.RumourManager._rumours Core.LocationManager._offscreenTags " +
                      "Dev.InputHush.Holders Dev.InputHush.Was Gameplay.AltarVisualEnhancer.Decorated Gameplay.Bodyguard.Watched " +
                      "Gameplay.BuildSite.Live Gameplay.CampLife.Chosen Gameplay.CampLife._tents Gameplay.CampYard.Residents " +
                      "Gameplay.CryptDoor.Live Gameplay.DreamRoad.SealAt Gameplay.DreamTutorialDirector.FallenAt Gameplay.DreamTutorialDirector._timeline " +
                      "Gameplay.Raising._lastOpening Gameplay.Raising._lastOpeningAt " +
                      "Gameplay.EscapeZone._escapedNames Gameplay.Gift.Live Gameplay.Gramophone.Live Gameplay.HiddenRecord.Live " +
                      "Gameplay.Hostility.Foes Gameplay.Hostility.Friends Gameplay.Inspectable.Live Gameplay.IzbaThing.Live " +
                      "Gameplay.LogSeat.Live Gameplay.LordPurse.Live Gameplay.MapEvent.Live Gameplay.PrologueCampSpawner.Squad " +
                      "Gameplay.Provocation.Answered Gameplay.Provocation.Taunting Gameplay.RatFamilyActor.Live Gameplay.RavenFlight.Live " +
                      "Gameplay.RearguardMoment.Strikes Gameplay.RecordShelf.Live Gameplay.RivalLord.Live Gameplay.Scryer.All " +
                      "Gameplay.TentInterior.Live Gameplay.TowerPost.Live Gameplay.WarriorAnimation._everyone Gameplay.WeaponPickup.Live " +
                      "Gameplay.WeaponPickup._worn Gameplay.Whisper.Last Gameplay.Whisper.Until UI.CommandPanel.Picked UI.GearPanel.Targets " +
                      "UI.Letterbox._hits UI.Modal.Dimmed UI.OverheadWord.Lit UI.ScalesOverhead.NextFor UI.SpeechBubbles.Hits " +
                      "UI.SalaryPanelUI.Owed UI.OverheadUIPool._pool Core.Controls.Pretend UI.MiniMap.Marks " +
                      "AOS.MemoryProcessor._bodyPeople"),
            // партия «Перетягивание»: до конца партии, партия в запись не идёт
            ("партия", "Core.Allegiance.Toward Core.MapSession.<Seats>k__BackingField Gameplay.Favor.GiftedAt Gameplay.Favor.Gifts " +
                       "Gameplay.Favor.Groups Gameplay.Favor.Purses Gameplay.Favor.SaidAt Gameplay.Remains.Stock Gameplay.Trophies.Got " +
                       "Gameplay.Hostility.Blows Gameplay.Hostility.Killers Gameplay.Hostility.Marks"),
            // раз: «уже сказано/показано» — после загрузки может прозвучать снова
            ("раз", "Gameplay.CampfireStoke.Said Gameplay.Signature.Greeted Gameplay.Signature.Born Gameplay.SoulCourt.Decided " +
                    "UI.HintArrival.Flown"),
            // кэш: справочники, таблицы, звуки
            ("кэш", "Gameplay.AutoAttack._shaftMat Gameplay.AutoAttack._featherMat Gameplay.AutoAttack._tipMat Gameplay.AutoAttack._trailMat AOS.AOSWarriorWrapper._iconCache AOS.Counterfactual.Order AOS.Counterfactual.VoiceOrder AOS.PerkResolver._warned " +
                    "AOS.SkillCatalog.Diligence AOS.SkillCatalog.Gluttony AOS.SkillCatalog.Lust AOS.SkillCatalog.None " +
                    "AOS.SkillCatalog.Patience AOS.SkillCatalog.Sloth AOS.SkillCatalog.Wrath AOS.TemptationResolver.Pull " +
                    "AOS.Traits.All AOS.Traits._byName Core.Controls.Defaults Core.Controls.Shared Gameplay.CaravanStories.All " +
                    "AOS.TitleDatabase.Granted AOS.TitleDatabase.Rules Audio.DeathVoice.VowelFormants Audio.Music.Clips Audio.Music.Told " +
                    "Audio.Sfx.Calls Audio.Sfx.Clips Audio.Sfx.Told Audio.VoiceGenerator.Formants Audio.VoiceGenerator._clips " +
                    "Core.Cost.Spent Core.Grammar.HerEn Core.Grammar.Preposition Core.Loc.LatinOf Core.Loc.Table Core.LocSetup.Languages " +
                    "Core.Preferences.MusicSteps Core.Preferences.Steps Core.Records.All Core.SaveSystem.Slots Core.ShellLibrary._cache " +
                    "Core.Trades.Bias Core.Trades.Names Core.WarriorGenerator.Marks Core.WarriorGenerator.Names " +
                    "Core.WarriorGenerator.OrderNames Core.WarriorGenerator.Ours Core.WarriorGenerator.Ranks Crypt.WarriorForge.Faith " +
                    "Crypt.WarriorForge.ShellList Crypt.WarriorForge.Strength Crypt.WarriorForge.TradeList Dev.CheatConsole.Commands " +
                    "Dialogue.CampLines.EpithetFirst Dialogue.CampLines.EpithetFirstEn Dialogue.DialogueCameraController.Bodies " +
                    "Dialogue.DialogueCameraController.FrameAngles Dialogue.DialogueCameraController.GazeAngles " +
                    "Dialogue.DialogueCameraController.Lifts Dialogue.DialogueCameraController.PairAngles Dialogue.EncounterLines.AboutCraft " +
                    "Dialogue.EncounterLines.AboutLegend Dialogue.EncounterLines.Against Dialogue.EncounterLines.Alone " +
                    "Dialogue.EncounterLines.Brothers Dialogue.VillageDialogueRules.LordReplies Dialogue.VillageDialogueRules.SinReplies " +
                    "Gameplay.CampLife.Voices Gameplay.CampWell.Rings Gameplay.CampfireStoke.Lines Gameplay.Champions.Legends " +
                    "Gameplay.Champions.Titles Gameplay.DreamRoad.ForestTrail Gameplay.DreamRoad.Glades Gameplay.DreamRoad.Lanes " +
                    "Gameplay.DreamRoad.River Gameplay.DreamRoad.Route Gameplay.ExpeditionBook.All Gameplay.ExpeditionBook.Cargo " +
                    "Gameplay.ExpeditionBook.Proud Gameplay.ExpeditionBook.Schemes Gameplay.ExpeditionBook.Selfish Gameplay.Fallen._names " +
                    "Gameplay.HunterSquadSpawner.Epithets Gameplay.HunterSquadSpawner.Kinds Gameplay.HunterSquadSpawner.Names " +
                    "Gameplay.InspectTexts.AxeTree Gameplay.InspectTexts.Bed Gameplay.InspectTexts.Jars Gameplay.InspectTexts.Map " +
                    "Gameplay.InspectTexts.Pawn Gameplay.MapEditor.Palette Gameplay.RatFamilyActor.Lines Gameplay.RatFamilyActor.Names " +
                    "Gameplay.RatFamilyActor.Prompts Gameplay.RatFamilyVisual.BodyLength Gameplay.RatFamilyVisual.Coats " +
                    "Gameplay.RatFamilyVisual.Models Gameplay.RatFamilyVisual.Palette Gameplay.RatFamilyVisual.Sizes " +
                    "Gameplay.RavenFlight.Perches Gameplay.Signature.Table Gameplay.SoulCourt.Voices Gameplay.SoulCourt._sunbeam " +
                    "Gameplay.SquadGear.Slots Gameplay.SquadOrders.InDemo Gameplay.Survivors._dead Gameplay.Survivors._living " +
                    "Gameplay.Survivors._order Gameplay.Survivors._ranks Gameplay.TugBench.Markers Gameplay.TugBench.Shells Gameplay.TugTutorial.Lessons " +
                    "Gameplay.TugTutorial.Objectives Gameplay.Wardrobe.Hands Gameplay.Wardrobe.Hollows Gameplay.Wardrobe.Soft " +
                    "Gameplay.Wardrobe.SoftMeshes Gameplay.Wardrobe.Worn Gameplay.CrystalBall.CampSquads UI.ReliefMap.Places " +
                    "UI.ReliefMap.RoadPairs UI.ReliefMap.River UI.ReliefMap.Art UI.ReliefMap._colors UI.ReliefMap._heights " +
                    "UI.ScalesOverhead.Corners UI.SpeechBubbles.Corners " +
                    "Gameplay.ExpeditionMapBuilder._worn Gameplay.ExpeditionMapBuilder.Pines Gameplay.ExpeditionMapBuilder.DeadTrees " +
                    "UI.SquadStrategyUI.Keys"));

        private static Dictionary<string, string> Kinds(params (string kind, string keys)[] groups)
        {
            var d = new Dictionary<string, string>();
            foreach (var (kind, keys) in groups)
                foreach (var k in keys.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) d[k] = kind;
            return d;
        }

        /// <summary>Статические коллекции игры без пометки в <see cref="StateKinds"/>.</summary>
        public static List<string> UnclassifiedState()
        {
            var missing = new List<string>();
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Static
                | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.DeclaredOnly;
            foreach (var t in typeof(SelfCheck).Assembly.GetTypes())
            {
                string ns = t.Namespace ?? "";
                if (!ns.StartsWith("Sinbinder") || ns.StartsWith("Sinbinder.Tests") || ns.StartsWith("Sinbinder.EditorTools")) continue;
                if (t.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false)) continue;
                foreach (var f in t.GetFields(flags))
                {
                    if (f.IsLiteral || f.Name.StartsWith("<") && !f.Name.EndsWith("k__BackingField")) continue;
                    var ft = f.FieldType;
                    bool collection = ft.IsArray || ft.IsGenericType && (
                        ft.GetGenericTypeDefinition() == typeof(List<>) || ft.GetGenericTypeDefinition() == typeof(Dictionary<,>)
                        || ft.GetGenericTypeDefinition() == typeof(HashSet<>) || ft.GetGenericTypeDefinition() == typeof(Queue<>)
                        || ft.GetGenericTypeDefinition() == typeof(Stack<>));
                    if (!collection) continue;
                    string key = t.FullName.Substring("Sinbinder.".Length).Replace('+', '.') + "." + f.Name;
                    if (!StateKinds.ContainsKey(key)) missing.Add(key);
                }
            }
            missing.Sort(System.StringComparer.Ordinal);
            return missing;
        }

        private static void SaveCoverage()
        {
            var missing = UnclassifiedState();
            Check(missing.Count == 0, "у долгоживущего состояния нет пометки, пишется ли оно в запись (SelfCheck.StateKinds): "
                                      + string.Join(", ", missing.GetRange(0, Math.Min(6, missing.Count))));
        }

        private static void ReturnRules()
        {
            Check(Survivors.OnReturn(-1, -1, false, 2, 5) == Return.First, "первый вход — первый");
            Check(Survivors.OnReturn(4, -1, false, 2, 4) == Return.SameNight, "без похода между — та же ночь");
            Check(Survivors.OnReturn(4, -1, false, 2, 5) == Return.Later, "прошёл поход — позже");
            Check(Survivors.OnReturn(4, 4, true, 0, 6) == Return.Later,
                  "разграбленная часовня через два похода ещё пустует");
            Check(Survivors.OnReturn(4, 4, true, 0, 4 + Survivors.ReoccupyAfter) == Return.Reoccupied,
                  "разграбленную часовню через три похода занимает дозор");
            Check(Survivors.OnReturn(4, 4, false, 0, 20) != Return.Reoccupied,
                  "зачищенное, но не разграбленное, пустует: беречь там нечего");
            Check(Survivors.OnReturn(4, 4, true, 1, 20) != Return.Reoccupied,
                  "пока там кто-то жив, место не занимают заново");

            // Переходы (п.2): только живые и только с поводом. Память игры откладывается и возвращается.
            var kept = Survivors.Snapshot();
            int clock = Sorties.Count;
            try
            {
                Survivors.Restore(null);
                Survivors.Wander(new List<SavedSurvivor>
                {
                    new SavedSurvivor { Name = "Проба Обозный", Undead = false, Meetings = 1 },
                    new SavedSurvivor { Name = "Проба Покойник", Undead = true, Meetings = 1 },
                });
                Check(Survivors.All.Count == 1, "на дорогу уходит только живой: покойник места не покидает");
                var guide = Survivors.Guide("expedition:roadside-chapel");
                Check(guide != null && guide.Name == "Проба Обозный" && guide.Reason == "guide"
                      && Survivors.At("expedition:roadside-chapel").Count == 1,
                      "охранник разграбленного обоза приходит с дозором Ордена");
                Check(Survivors.Guide("expedition:roadside-chapel") == null, "второго проводника нет — его не выдумывают");
                Check(Survivors.Why(guide, 40f).Contains(Loc.Name("Проба Обозный")),
                      "проводник объяснён словами, по имени");

                var at = new List<SavedSurvivor>
                {
                    new SavedSurvivor { Name = "Проба Беглец", Undead = false, Fled = true },
                    new SavedSurvivor { Name = "Проба Кости", Undead = true, Fled = true },
                };
                Check(Survivors.BringFriends(at, Return.SameNight).Count == 0, "той же ночью подмоги нет — не успел");
                var friends = Survivors.BringFriends(at, Return.Later);
                Check(friends.Count == 1 && friends[0].Name == "Проба Беглец", "бежавший живой возвращается не один, покойник — нет");
                Check(Survivors.BringFriends(at, Return.Later).Count == 0, "подмогу приводят один раз");

                // Убил воина — ищет Греховода сам (п.2): только живой убийца, только с места, откуда весть.
                Survivors.Restore(new List<SavedSurvivor>
                {
                    new SavedSurvivor { Name = "Проба Убийца", Place = "expedition:salt-road", Killed = "Проба Павший" },
                    new SavedSurvivor { Name = "Проба Мёртвый Убийца", Place = "expedition:salt-road", Undead = true, Killed = "Проба Павший" },
                    new SavedSurvivor { Name = "Проба Мирный", Place = "expedition:salt-road" },
                    new SavedSurvivor { Name = "Проба Дальний", Place = "expedition:roadside-chapel", Killed = "Проба Другой" },
                });
                var hunters = Survivors.GoHunting(new[] { "expedition:salt-road" });
                Check(hunters.Count == 1 && hunters[0].who.Name == "Проба Убийца" && hunters[0].left == "expedition:salt-road"
                      && hunters[0].who.Place == Survivors.Hunt,
                      "ищет Греховода только живой, убивший нашего; покойник и не убивавший остаются на месте");
                Check(Survivors.At("expedition:roadside-chapel").Count == 1,
                      "весть — только о месте, откуда её принесли: дальний убийца ещё не знает, что о нём узнали");
                Check(Survivors.GoHunting(new[] { "expedition:salt-road" }).Count == 0, "ушедший охотник второй раз не уходит");
                string rumour = Survivors.Rumour(hunters[0].who);
                Check(rumour.Contains(Loc.Name("Проба Убийца")) && rumour.Contains("Проба Павший"),
                      "слух в склепе называет охотника и того, кого он убил");
                var joined = Survivors.JoinHunt("expedition:roadside-chapel");
                Check(joined.Count == 1 && Survivors.At("expedition:roadside-chapel").Count == 2
                      && Survivors.JoinHunt("expedition:salt-road").Count == 0,
                      "охотник приходит туда, куда пошёл Греховод, — один раз");
                Check(Survivors.Why(joined[0], 40f).Contains(Loc.Name("Проба Убийца")) && Survivors.Why(joined[0], 40f).Contains("Проба Павший"),
                      "при входе сказано, почему он здесь и что на нём");

                // Личные счёты (автор, 23.11): не «отряд вообще», а кто именно — и они в сохранении.
                var foe = new SavedSurvivor { Name = "Проба Счёт", Place = "expedition:roadside-chapel", Id = "id-проба" };
                Survivors.Grudge(foe, "Проба Наш", "Проба Павший", false);
                Survivors.Grudge(foe, "Проба Наш", "Проба Павший", false);
                Survivors.Grudge(foe, "Проба Свидетель", "Проба Свой", true);
                Survivors.Grudge(foe, "", "Проба Павший", false);
                Check(foe.Grudges.Count == 2, "одна смерть — один счёт; без имени счёта нет");
                Survivors.Grudge(foe, "Проба Наш", null, false);
                Check(foe.Grudges.Count == 3 && foe.Grudges[2].Victim == "", "рана — тоже счёт, без павшего");
                foe.Grudges.RemoveAt(2);
                Survivors.Restore(new List<SavedSurvivor> { foe });
                var copy = Survivors.Snapshot();
                foe.Grudges.Clear();
                Check(copy.Count == 1 && copy[0].Id == "id-проба" && copy[0].Grudges.Count == 2
                      && copy[0].Grudges[1].Ours && copy[0].Grudges[1].Who == "Проба Свидетель",
                      "сохранение несёт личность и счёты, копией");
                string call = Survivors.CallOut("Проба Наш", "Проба Павший");
                Check(call.Contains(Loc.Name("Проба Наш")) && call.Contains(Loc.Name("Проба Павший")),
                      "оклик называет обидчика и павшего по имени");
                Check(Survivors.Scar("Проба Наш").Contains(Loc.Name("Проба Наш")), "раненый называет того, кто ранил");

                // Память AOS в файле (проверка сохранений 23.11): возраст, а не Time.time.
                var aosKept = Sinbinder.AOS.MemoryProcessor.Snapshot(null);
                try
                {
                    var sample = new List<Sinbinder.AOS.SavedMemory>
                    {
                        new Sinbinder.AOS.SavedMemory { Owner = "проба-воин", EventType = "AllySavedMe", TargetID = "проба-друг",
                            Emotion = (int)Sinbinder.AOS.EmotionType.Joy, Importance = 0.8f, DecayRate = 0.01f, Age = 120f },
                    };
                    var through = JsonUtility.FromJson<SaveGame>(JsonUtility.ToJson(new SaveGame { AosMemories = sample }));
                    // Враг, живой в сцене: загрузка на месте его тела не трогает — и памяти тоже.
                    var live = Sinbinder.AOS.MemoryProcessor.Instance;
                    live?.CreateMemoryById("проба-враг-в-сцене", "EnemyKilledAlly", "проба-наш", Sinbinder.AOS.EmotionType.Anger, 0.8f);
                    Sinbinder.AOS.MemoryProcessor.Restore(through.AosMemories);
                    if (live != null)
                        Check(live.GetMemoriesById("проба-враг-в-сцене").Count == 1,
                              "загрузка на месте не стирает память врагов, живых в сцене");
                    var again = Sinbinder.AOS.MemoryProcessor.Snapshot(new HashSet<string> { "проба-воин" });
                    Check(again.Count == 1 && again[0].EventType == "AllySavedMe" && again[0].TargetID == "проба-друг"
                          && Math.Abs(again[0].Age - 120f) < 2f,
                          "память AOS пережила файл — кто кого спас, с прежним возрастом");
                    Check(Sinbinder.AOS.MemoryProcessor.Snapshot(new HashSet<string> { "чужой" }).Count == 0,
                          "в запись идёт память только тех, кто живёт дольше сцены");
                    // Выживший страж — враг с памятью: его память AOS идёт в запись вместе с ним.
                    if (live != null)
                    {
                        var guardKept = Survivors.Snapshot();
                        try
                        {
                            Survivors.Restore(new List<SavedSurvivor>
                                { new SavedSurvivor { Name = "Проба Страж Памяти", Place = "expedition:roadside-chapel", Id = "проба-страж-ид" } });
                            live.CreateMemoryById("проба-страж-ид", "EnemyKilledAlly", "проба-наш", Sinbinder.AOS.EmotionType.Anger, 0.8f);
                            var file = JsonUtility.FromJson<SaveGame>(JsonUtility.ToJson(SaveSystem.Snapshot()));
                            Check(file.Survivors.Exists(s => s.Id == "проба-страж-ид")
                                  && file.AosMemories.Exists(m => m.Owner == "проба-страж-ид" && m.EventType == "EnemyKilledAlly"),
                                  "выживший страж в записи — вместе со своей памятью AOS");
                        }
                        finally { Survivors.Restore(guardKept); }
                    }
                }
                finally { Sinbinder.AOS.MemoryProcessor.Restore(aosKept); }

                // Бой отряда без Греховода с выжившими места — по записи AOS (п.1в, авто-вылазки).
                const string spot = "expedition:roadside-chapel";
                Survivors.Restore(new List<SavedSurvivor>
                {
                    new SavedSurvivor { Name = "Проба Страж А", Place = spot, Meetings = 1 },
                    new SavedSurvivor { Name = "Проба Страж Б", Place = spot, Meetings = 1 },
                    new SavedSurvivor { Name = "Проба Страж В", Place = spot, Meetings = 1 },
                });
                var rec = new Sinbinder.AOS.BattleRecord();
                rec.AddEvent(new Sinbinder.AOS.BattleEvent { ActorName = "Проба Страж А", TargetName = "Проба Боец", DamageDealt = 9f, TargetKilled = true });
                rec.AddEvent(new Sinbinder.AOS.BattleEvent { ActorName = "Проба Командир", TargetName = "Проба Страж Б", DamageDealt = 12f, TargetKilled = true });
                rec.AddEvent(new Sinbinder.AOS.BattleEvent { ActorName = "Проба Командир", TargetName = "Проба Страж А", DamageDealt = 4f });
                int fell = Survivors.AfterAutoBattle(spot, new List<string> { "Проба Страж А", "Проба Страж Б" },
                    new List<string> { "Проба Командир", "Проба Боец" }, rec,
                    new Dictionary<string, float> { { "Проба Страж А", 0.4f } });
                var left = Survivors.At(spot);
                var a = left.Find(s => s.Name == "Проба Страж А");
                var v = left.Find(s => s.Name == "Проба Страж В");
                Check(fell == 1 && left.Count == 2 && left.Find(s => s.Name == "Проба Страж Б") == null,
                      "павший в бою без Греховода забыт, уцелевшие — на месте");
                Check(a != null && a.Meetings == 2 && v != null && v.Meetings == 1,
                      "встреча засчитана тем, кто был в бою, а не всем на месте");
                Check(a != null && Math.Abs(a.Health - 0.4f) < 0.001f && v != null && v.Health > 0.999f,
                      "раны из снимка боя — у того, кто бился");
                Check(a != null && a.Grudges.Exists(g => !g.Ours && g.Who == "Проба Командир" && g.Victim == "Проба Страж Б")
                      && a.Grudges.Exists(g => g.Ours && g.Who == "Проба Боец" && g.Victim == "Проба Боец")
                      && a.Grudges.Exists(g => g.Ours && g.Who == "Проба Командир" && g.Victim == "Проба Боец"),
                      "счёты по записи AOS: командир убил товарища; страж убил бойца — помнят все, и сам павший");
                Check(v != null && v.Grudges.Count == 0, "кого в бою не было, тот счетов не завёл");

                // Меню экспедиций (автор, 23.11): имена — только встреченных; пришедший без нас — неизвестен.
                Survivors.Restore(new List<SavedSurvivor>
                {
                    new SavedSurvivor { Name = "Проба Виденный", Place = spot, SeenAt = spot, Meetings = 1, Killed = "Проба Павший" },
                    new SavedSurvivor { Name = "Проба Проводник", Place = spot, SeenAt = "expedition:salt-road", Meetings = 1, Reason = "guide" },
                    new SavedSurvivor { Name = "Проба Новичок", Place = spot, Reason = "order" },
                    new SavedSurvivor { Name = "Проба Старый", Place = spot, Meetings = 2 },
                    new SavedSurvivor { Name = "Проба Ловец", Place = Survivors.Hunt, Killed = "Проба Павший" },
                });
                var seen = Survivors.KnownAt(spot);
                Check(seen.Count == 2 && seen.Exists(s => s.Name == "Проба Виденный") && seen.Exists(s => s.Name == "Проба Старый"),
                      "карточка называет встреченных здесь; ушедший сюда без нас и новый дозор — без имён");
                Check(Survivors.Known(seen.Find(s => s.Name == "Проба Виденный")).Contains("Проба Павший"),
                      "о встреченном сказано, что на нём");
                Check(Survivors.Hunters().Count == 1, "охотник известен по слуху — на карте отдельной строкой");

                // Чин Ордена (автор, 23.11: германские имена и чины, как у охотников пролога).
                var knight = new SavedSurvivor { Name = Survivors.NameFor("order", new List<string>()), Trade = (int)Survivors.OrderRank(0) };
                Check(Survivors.Shown(knight) != Loc.Name(knight.Name) && Survivors.Shown(knight).Contains(Loc.Name(knight.Name)),
                      "страж Ордена — с чином: имя и чин");
                Check(!Survivors.NameFor("order", new List<string>()).StartsWith("Брат"), "у Ордена нет «братьев» — это из чужого канона");
            }
            finally
            {
                Survivors.Restore(kept);
                Sorties.Restore(clock);
            }
        }

        // ================= рассказ =================

        private static void Narration()
        {
            // С 19.11 (8133e14d) пустой журнал ничего не утверждает о бое:
            // «без единого спора» было бы выдумкой — записей нет.
            Check(BattleNarrator.Build(null) == Loc.T("Записей о ходе боя нет."),
                "пустой бой описывается как бой без споров");
            Check(BattleNarrator.Build(new List<string>()) == Loc.T("Записей о ходе боя нет."),
                "пустой список тоже");

            var repeated = BattleNarrator.Build(new List<string> { "Марга ушла за добычей.", "Марга ушла за добычей.", "Марга ушла за добычей." });
            Same(CountOf(repeated, "Марга ушла за добычей."), 1,
                "повтор сворачивается в одну строку");
            Check(repeated.Contains("раз за разом"), "повтор помечен как привычка");

            var two = BattleNarrator.Build(new List<string> { "Первое.", "Второе." });
            Check(two.Contains("Первое.") && two.Contains("Второе."),
                "разные события не теряются");
        }

        private static int CountOf(string haystack, string needle)
        {
            int n = 0, i = 0;
            while ((i = haystack.IndexOf(needle, i, StringComparison.Ordinal)) >= 0) { n++; i += needle.Length; }
            return n;
        }

        // ================= голосование =================

        private static void Voting()
        {
            var warrior = MakeWarrior("Марга", SinType.Greed, 80f);
            if (warrior == null) { Fail("не удалось собрать воина для проверки голосования"); return; }

            var resolver = new BehaviourResolver();

            // Без приказа «подчиниться» не должно быть даже среди кандидатов:
            // иначе пустое подчинение может выиграть и выродиться в бездействие.
            var free = BaseContext(warrior);
            for (int i = 0; i < 5; i++)
            {
                var d = resolver.DecideDetailed(warrior, free);
                Check(d.Action != ActionType.ObeyCommand,
                    "без приказа воин не может «подчиниться»");
                Check(!d.RefusedCommand, "без приказа не бывает отказа");
            }

            // Колебание всегда исполняется как бездействие, но настоящий
            // лидер сохраняется — иначе нечем объяснить, между чем выбирали.
            var ordered = BaseContext(warrior);
            ordered.HasCommand = true;
            ordered.CommandType = CommandKind.Move.ToString();
            ordered.CommandLeavesFight = true;

            var decision = resolver.DecideDetailed(warrior, ordered);
            Check(decision.RefusedCommand
                    == (decision.Action != ActionType.ObeyCommand && !decision.Hesitated),
                "признак отказа согласован с выбранным действием");

            // Замереть и ослушаться — разные вещи: за оцепенение движок
            // не имеет права выдать воину и командиру память о непослушании.
            Check(!decision.Hesitated || !decision.RefusedCommand,
                "колебание не считается отказом");

            if (decision.Hesitated)
                Same(decision.Action, ActionType.Idle, "колеблющийся воин бездействует");

            Check(decision.Gap >= 0f, "разрыв между первым и вторым не отрицателен");
            Check(!string.IsNullOrEmpty(decision.TopModule) || decision.Hesitated,
                "у решения есть причина");

            // Приказ отойти — единственный, который исполняется и бегством.
            // Воин, побежавший от врага, когда велено отходить, сделал ровно
            // то, о чём просили: своим способом и не в ту точку, но сделал.
            // Пока движок этого не различал, он записывал такому отказ
            // и выдавал ему с командиром обоюдную память о непослушании —
            // то есть обвинял человека в том, что тот послушался.
            var retreat = BaseContext(warrior);
            retreat.HasCommand = true;
            retreat.CommandType = CommandKind.FallBack.ToString();
            retreat.CommandIsFallBack = true;
            retreat.CommandLeavesFight = true;

            // Положение, из которого бежит кто угодно: окружён, на последних
            // силах, врагов вчетверо. Иначе проверка проходила бы вхолостую.
            retreat.NearbyEnemies = 4;
            retreat.DangerLevel = 0.9f;
            retreat.Surrounded = true;
            retreat.CurrentHP = retreat.MaxHP * 0.2f;

            var underFire = resolver.DecideDetailed(warrior, retreat);
            Same(underFire.Action, ActionType.Flee,
                "окружённый и почти добитый воин выбирает бегство");
            Check(!underFire.RefusedCommand,
                "бегство по приказу отойти не считается отказом");

            // Тот же выбор при обычном приказе «иди туда» отказом остаётся:
            // там бегство — не исполнение, а замена приказа своим решением.
            // Контекст собираем заново: DecisionContext — класс, и присваивание
            // отдало бы ту же ссылку, а не копию.
            var ploughOn = BaseContext(warrior);
            ploughOn.HasCommand = true;
            ploughOn.CommandType = CommandKind.Move.ToString();
            ploughOn.CommandLeavesFight = true;
            ploughOn.NearbyEnemies = 4;
            ploughOn.DangerLevel = 0.9f;
            ploughOn.Surrounded = true;
            ploughOn.CurrentHP = ploughOn.MaxHP * 0.2f;

            var underFireMove = resolver.DecideDetailed(warrior, ploughOn);
            Check(underFireMove.Action != ActionType.Flee || underFireMove.RefusedCommand,
                "бегство вместо приказа «иди туда» остаётся отказом");

            // Одинаковый вход — одинаковый выход. Детерминизм заявлен
            // как сильная сторона движка; проверяем, что он есть.
            var a = resolver.DecideDetailed(warrior, BaseContext(warrior));
            var b = resolver.DecideDetailed(warrior, BaseContext(warrior));
            Same(a.Action, b.Action, "одинаковый вход даёт одинаковый выход");
            Near(a.Gap, b.Gap, "и одинаковый разрыв");

            // Жадный при добыче под ногами не должен вести себя как святой.
            var greedy = MakeWarrior("Скряга", SinType.Greed, 95f);
            var generous = MakeWarrior("Щедрый", SinType.Greed, -95f);
            if (greedy != null && generous != null)
            {
                var loot = BaseContext(greedy);
                loot.NearbyLoot = 4;
                var g1 = resolver.DecideDetailed(greedy, loot);
                var g2 = resolver.DecideDetailed(generous, loot);
                Check(g1.Action != g2.Action || Mathf.Abs(g1.Gap - g2.Gap) > 0.01f,
                    "противоположные характеры решают по-разному");
            }
        }

        private static DecisionContext BaseContext(Warrior warrior)
        {
            return new DecisionContext
            {
                CurrentHP = warrior.MaxHP,
                MaxHP = warrior.MaxHP,
                NearbyEnemies = 2,
                NearbyAllies = 1,
                DangerLevel = 0.3f,
                RelationshipWithCommander = 50f,
                RecentMemories = new List<MemoryRecord>()
            };
        }

        private static Warrior MakeWarrior(string name, SinType sin, float intensity,
                                           ShellType shell = ShellType.Skeleton,
                                           Gender gender = Gender.Male)
        {
            var go = NewObject(name);
            var warrior = go.AddComponent<Warrior>();
            warrior.Initialize(new SoulData(name, sin, MoralType.Neutral, 1, intensity, null, gender),
                shell, new RelationshipSystem(null));
            return warrior;
        }

        /// <summary>Временный объект, который находит поиск по сцене.</summary>
        private static GameObject Visible(string name)
        {
            var go = new GameObject("SelfCheck_" + name);
            _temp.Add(go);
            return go;
        }

        private static GameObject NewObject(string name)
        {
            var go = new GameObject("SelfCheck_" + name);
            go.hideFlags = HideFlags.HideAndDontSave;
            _temp.Add(go);
            return go;
        }

        // ================= правила текста =================

        private static readonly Regex Digit = new Regex(@"\d");

        /// <summary>
        /// Навык командования. Проверяем ровно то, что он обещает:
        /// он решает, скольких уведут, и ничего больше.
        /// </summary>
        private static void Commanding()
        {
            Same(Leadership.SquadSize(0f), Leadership.PrivateSquad,
                "без опыта уводит троих");
            Same(Leadership.SquadSize(100f), Leadership.MaxSquad,
                "полный опыт уводит двенадцать");
            Check(!Leadership.IsExperienced(0f), "рядовой не помечен командиром");
            Check(Leadership.IsExperienced(25f), "с опытом 25 уже командир");

            // Края шкалы не должны ломать список совета.
            Same(Leadership.SquadSize(-10f), Leadership.PrivateSquad,
                "отрицательный опыт не уводит меньше троих");
            Same(Leadership.SquadSize(1000f), Leadership.MaxSquad,
                "опыт выше сотни не уводит больше предела");

            // Порог миссии доли 3: пятеро. Рядовой не проходит, и это
            // единственное объяснение, зачем игроку опытный старший.
            Check(!Leadership.CanLead(0f, 5), "рядовой не поведёт пятерых");
            Check(Leadership.CanLead(25f, 5), "самый слабый из опытных поведёт пятерых");

            // Цифр игроку не показываем нигде, включая эти строки.
            foreach (float skill in new[] { 0f, 25f, 55f, 90f })
            {
                string line = Leadership.Describe(skill);
                Check(!HasDigit(line), $"навык описан без цифр: «{line}»");
            }
            Check(!HasDigit(Leadership.Shortfall(0f, 5)),
                "нехватка навыка описана без цифр");
        }

        /// <summary>
        /// Отправка отряда и его возвращение. Проверяем обещание сценария:
        /// «пятеро уходят, остаются Карган и трое», а в эпилоге состав
        /// зависит от того, кого игрок поставил старшим.
        /// </summary>
        private static void Epilogue()
        {
            var saved = new List<SquadRoster.Member>(SquadRoster.Members);

            try
            {
                SquadRoster.Set(CampLike());
                SquadRoster.ChooseCommander("Опытный А");
                SquadRoster.SendAway("Опытный А", 5);

                int away = 0, stayed = 0;
                bool guardStayed = false, otherLeadersStayed = true;

                foreach (var m in SquadRoster.Members)
                {
                    if (m.IsAway) { away++; continue; }
                    stayed++;
                    if (!string.IsNullOrEmpty(m.Unavailable)) guardStayed = true;
                }

                foreach (var m in SquadRoster.Away)
                    if (Leadership.IsExperienced(m.Leadership) && !m.IsCommander)
                        otherLeadersStayed = false;

                Same(away, 5, "с командиром ушли пятеро");
                Same(stayed, 4, "в лагере остались четверо");
                Check(guardStayed, "телохранитель не уходит");
                Check(otherLeadersStayed, "прочие опытные остаются в лагере");

                // Состав выбирает игрок (16 октября): уходят ровно названные,
                // телохранитель — нет, даже если назван. Подсказка — прежнее
                // правило: четверо рядовых при опытном старшем.
                SquadRoster.Set(CampLike());
                var hint = SquadRoster.Suggest("Опытный А", 5, keepExperienced: true);
                Same(hint.Count, 4, "подсказка набирает отряд целиком");
                Check(!hint.Contains("Опытный Б") && !hint.Contains("Страж"),
                      "подсказка в лагере не берёт опытных и телохранителя");

                SquadRoster.SendAway("Опытный А", new[] { "Опытный Б", "Страж", "Рядовой 5" });
                var gone = new HashSet<string>();
                foreach (var m in SquadRoster.Away) gone.Add(m.Name);
                Check(gone.SetEquals(new[] { "Опытный А", "Опытный Б", "Рядовой 5" }),
                      $"ушли не те, кого выбрали: {string.Join(", ", gone)}");

                // Меньше — можно, вплоть до одного старшего (автор: «даже просто
                // лидера»): размер — совет, а не порог.
                SquadRoster.Set(CampLike());
                SquadRoster.SendAway("Рядовой 1", new string[0]);
                int alone = 0;
                foreach (var m in SquadRoster.Away) alone++;
                Same(alone, 1, "старший без отряда уходит один");

                SquadRoster.Set(CampLike());
                SquadRoster.ChooseCommander("Опытный А");
                SquadRoster.SendAway("Опытный А", 5);

                // Ушедших нет ни в одной сцене. Если Remember их забудет,
                // возвращаться в эпилоге будет некому.
                SquadRoster.Remember(new List<Warrior>());
                int stillAway = 0;
                foreach (var m in SquadRoster.Away) stillAway++;
                Same(stillAway, 5, "ушедшие пережили смену сцены");

                // Вылазка из склепа, пока отряд из лагеря в пути
                // (14-HANDOFF §121): вернуть только свою. Прежний ComeBack
                // вычёркивал всех ушедших, кого не было среди вернувшихся,
                // а ChooseCommander снимал старшего с отряда из лагеря.
                SquadRoster.SendAway("Опытный Б", 1, keepExperienced: false);
                SquadRoster.ComeBack(new[] { "Опытный Б" }, new string[0]);
                int stillFromCamp = 0;
                bool bGone = true;
                foreach (var m in SquadRoster.Away) stillFromCamp++;
                foreach (var m in SquadRoster.Members) if (m.Name == "Опытный Б") bGone = false;
                Same(stillFromCamp, 5, "вылазка из склепа вычеркнула отряд, ушедший из лагеря");
                Same(SquadRoster.CommanderName, "Опытный А", "вылазка из склепа сняла старшего с отряда из лагеря");
                Check(bGone, "павший на вылазке из склепа остался в отряде");

                // Исход вылазки больше не таблица, а настоящий бой
                // (Gameplay/Expedition). Значит и проверять надо не число
                // из таблицы, а свойства боя.
                var went = new List<SquadRoster.Member>();
                foreach (var m in SquadRoster.Away) went.Add(m);

                var first = Expedition.Resolve(went);
                var again = Expedition.Resolve(went);

                Check(first.Count <= went.Count, "вернулось не больше, чем ушло");

                // Повторяемость. Главное свойство: объяснение «он свернул
                // за блеском» врало бы через раз, если бы тот же выбор
                // игрока давал разный исход.
                bool same = first.Count == again.Count;
                for (int i = 0; same && i < first.Count; i++)
                    if (first[i] != again[i]) same = false;
                Check(same, "вылазка повторяема: тот же состав — тот же исход");

                foreach (var name in first)
                {
                    bool known = false;
                    foreach (var m in went) if (m.Name == name) { known = true; break; }
                    Check(known, $"вернулся тот, кто уходил: {name}");
                }

                Check(Expedition.Resolve(new List<SquadRoster.Member>()).Count == 0,
                    "пустой отряд не возвращает никого");

                // Догадка Каргана на сцене 3 и рассказ на сцене 8 растут
                // из одного греха. Разойдись они — доля 3 обещала бы исход,
                // которого не будет.
                foreach (SinType sin in Enum.GetValues(typeof(SinType)))
                foreach (Gender g in new[] { Gender.Male, Gender.Female })
                {
                    string guess = Homecoming.Guess(sin, g);
                    Check(!string.IsNullOrEmpty(guess), $"{sin}/{g}: догадка есть");
                    Check(!HasDigit(guess), $"{sin}/{g}: догадка без цифр");
                }

                Check(Homecoming.Guess(SinType.Sloth, Gender.Male) != Homecoming.Guess(SinType.Wrath, Gender.Male)
                   && Homecoming.Guess(SinType.Wrath, Gender.Male) != Homecoming.Guess(SinType.Greed, Gender.Male),
                    "три канонных греха гадают по-разному");

                // Старшей в основной игре может стать женщина: «она свернул» — описка.
                Check(Homecoming.Guess(SinType.Greed, Gender.Female) != Homecoming.Guess(SinType.Greed, Gender.Male),
                    "догадка о старшей — в мужском роде");
            }
            finally
            {
                SquadRoster.Set(saved);
            }
        }

        /// <summary>
        /// Куда ложится взгляд игрока и что значит «подойти к столу»
        /// (docs/09-PROLOGUE.md §4, сцена 2).
        ///
        /// Ошибка здесь тихая вдвойне: совет, открывшийся сам на первом
        /// кадре, выглядит ровно так же, как совет, к которому игрок
        /// подошёл. Разницу видно только по тому, что игрок ничего не делал.
        /// </summary>
        private static void Approach()
        {
            // Взгляд ровно вниз падает под ноги.
            Check(CampFocus.TryGroundPoint(new Vector3(2f, 4f, -3f),
                    Vector3.down, 0f, out var under), "взгляд вниз даёт точку");
            Near(under.x, 2f, "вниз: точка под ногами по X");
            Near(under.z, -3f, "вниз: точка под ногами по Z");

            // Горизонт не пересекает землю нигде. Наивная формула вернула бы
            // сюда ноль и решила бы, что игрок стоит у костра — то есть
            // почти у стола.
            Check(!CampFocus.TryGroundPoint(new Vector3(0f, 4f, 0f),
                    Vector3.forward, 0f, out _), "горизонт не даёт точки");
            Check(!CampFocus.TryGroundPoint(new Vector3(0f, 4f, 0f),
                    new Vector3(0f, 1f, 1f), 0f, out _), "взгляд вверх не даёт точки");
            Check(!CampFocus.TryGroundPoint(new Vector3(0f, 0f, 0f),
                    new Vector3(0f, -1f, 1f), 0f, out _), "камера на земле не даёт точки");

            // Наклон 45 с высоты 4 кладёт точку ровно в четырёх впереди.
            Check(CampFocus.TryGroundPoint(new Vector3(0f, 4f, 0f),
                    new Vector3(0f, -1f, 1f), 0f, out var slant), "наклон даёт точку");
            Near(slant.z, 4f, "наклон 45 с высоты 4 даёт 4 вперёд");

            // Высота в «подойти» не участвует.
            Near(CampFocus.GroundDistance(new Vector3(0f, 100f, 0f),
                    new Vector3(3f, 0f, 4f)), 5f, "расстояние считается по земле");

            // Выключенная проверка не должна выглядеть пройденной.
            Check(!CampFocus.Reached(new Vector3(0f, 4f, 0f), Vector3.down,
                    Vector3.zero, 0f), "нулевой радиус никого не пускает");

            // Постановка лагеря из DemoSceneBuilder: открывающий кадр
            // не дотягивается до шара, а подойдя — дотягивается.
            var eye = new Vector3(0f, 3.5f, -12.5f);
            var forward = Quaternion.Euler(13f, 0f, 0f) * Vector3.forward;
            var ball = new Vector3(3.0f, 1.22f, 2.2f);

            Check(!CampFocus.Reached(eye, forward, ball, CampFocus.TableReach),
                "открывающий кадр не открывает совет сам");
            Check(CampFocus.Reached(eye + new Vector3(3.0f, 0f, 4.8f), forward,
                    ball, CampFocus.TableReach), "подойдя, игрок стол достаёт");
        }

        /// <summary>
        /// Лестница прозрачности (00-GDD.md §7).
        ///
        /// Проверяем не «выключено ли», а «заперто ли». Разница в том,
        /// что выключенное однажды включат по ошибке — и тогда игрок
        /// увидит очки, веса и разрыв, то есть ровно то, чего правило
        /// «игрок не видит цифр» не допускает нигде.
        ///
        /// Состояние восстанавливаем: в редакторе трассировка открыта,
        /// и отбирать её у автора после проверки нельзя.
        /// </summary>
        private static void Ladder()
        {
            var savedLevel = Transparency.Level;
            bool savedDev = Transparency.DeveloperUnlocked;

            try
            {
                Transparency.Reset();

                Same(Transparency.Level, Clarity.Log, "по умолчанию — с журналом");
                Check(Transparency.Shows(Clarity.Icons), "значки видны");
                Check(Transparency.Shows(Clarity.Tooltips), "подсказки видны");
                Check(Transparency.Shows(Clarity.Log), "журнал виден");
                Check(!Transparency.Shows(Clarity.Trace), "трассировка игроку не видна");

                Same(Transparency.Set(Clarity.Trace), Clarity.Log,
                    "просьба о трассировке зажата до журнала");
                Check(!Transparency.Shows(Clarity.Trace),
                    "и после просьбы трассировки нет");

                Transparency.Set(Clarity.Icons);
                Check(Transparency.Shows(Clarity.Icons), "на первой значки видны");
                Check(!Transparency.Shows(Clarity.Tooltips), "на первой подсказок нет");
                Check(!Transparency.Shows(Clarity.Log), "на первой журнала нет");

                Transparency.Set(Clarity.Silent);
                Check(!Transparency.Shows(Clarity.Icons), "молча — значит молча");

                Transparency.SetDeveloper(true);
                Same(Transparency.Set(Clarity.Trace), Clarity.Trace,
                    "разработчик доходит до трассировки");
                Check(Transparency.Shows(Clarity.Trace), "и видит её");

                // Заперев замок, ступень обязана опуститься сама.
                Transparency.SetDeveloper(false);
                Check(Transparency.Level <= Clarity.Log, "замок опустил ступень");
                Check(!Transparency.Shows(Clarity.Trace), "и трассировки больше нет");

                // Названия ступеней игрок читает глазами — значит без цифр.
                foreach (Clarity c in Enum.GetValues(typeof(Clarity)))
                    Check(!HasDigit(Transparency.Describe(c)),
                        $"{c}: название без цифр");
            }
            finally
            {
                Transparency.SetDeveloper(savedDev);
                Transparency.Set(savedLevel);
            }
        }

        /// <summary>Состав вроде лагерного: страж, трое опытных, пятеро рядовых.</summary>
        private static List<SquadRoster.Member> CampLike()
        {
            var list = new List<SquadRoster.Member>
            {
                new SquadRoster.Member { Name = "Страж", Sin = SinType.Pride,
                    Leadership = 90f, Unavailable = "телохранитель" },
                new SquadRoster.Member { Name = "Опытный А", Sin = SinType.Sloth, Leadership = 55f },
                new SquadRoster.Member { Name = "Опытный Б", Sin = SinType.Greed, Leadership = 40f },
                new SquadRoster.Member { Name = "Опытный В", Sin = SinType.Wrath, Leadership = 25f },
            };

            for (int i = 0; i < 5; i++)
                list.Add(new SquadRoster.Member { Name = $"Рядовой {i + 1}", Sin = SinType.Envy });

            return list;
        }

        private static bool HasDigit(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (char c in text) if (char.IsDigit(c)) return true;
            return false;
        }

        /// <summary>
        /// Перевод (docs/38-LANG.md): таблица читается, перевод находится,
        /// места подставляются, нет перевода — русская строка, а не пустота;
        /// местоимения и падежи — языка, на котором показывают.
        /// </summary>
        private static void Translation()
        {
            string was = Loc.Language;
            try
            {
                const string table =
                    "# проба\n\nmsgid \"Пауза\"\nmsgstr \"Paused\"\n\n" +
                    "msgid \"{0} не выполнил приказ\"\nmsgstr \"{0} disobeyed the order\"\n\n" +
                    "msgid \"без перевода\"\nmsgstr \"\"\n\n" +
                    "msgid \"Соляной обоз\"\nmsgstr \"Salt caravan\"\n";
                Same(Loc.Use("en", table), 3, "в пробной таблице три переведённые строки");
                Same(Loc.T("Пауза"), "Paused", "перевод не нашёлся");
                Same(Loc.T("без перевода"), "без перевода", "пустой перевод — показать русскую строку");
                Same(Loc.T("нет в таблице"), "нет в таблице", "строки нет в таблице — показать русскую");
                Same(Loc.F("{0} не выполнил приказ", "Kargan"), "Kargan disobeyed the order", "место не подставилось");
                Same(Grammar.For(Gender.Female, "he thinks of his share"), "she thinks of her share",
                     "английские местоимения не сменили род");
                // Падеж — русский, в переводе имя не склоняется, но показывается
                // как везде (Loc.Name): частей нет в таблице — латиницей.
                Same(Grammar.Dative("Косой Ждан", Gender.Male), "Kosoy Zhdan",
                     "в переводе имя должно идти несклонённым и своим словом");

                // Название вылазки — данные: душа с вылазки выбирает грех по его
                // хэшу, и переведённое название меняло бы исход от языка.
                var salt = Sinbinder.Crypt.MissionCatalog.All()[0];
                Same(salt.Name, "Соляной обоз", "название вылазки перевелось в данных — исход зависит от языка");
                Same(Loc.Name(salt.Name), "Salt caravan", "название вылазки не переводится при показе");

                Loc.Use(Loc.Source, null);
                Same(Loc.T("Пауза"), "Пауза", "на русском строка обязана остаться собой");
                Same(Grammar.Dative("Косой Ждан", Gender.Male), "Косому Ждану", "на русском падеж пропал");
            }
            finally
            {
                LocSetup.Apply(was, remember: false);
            }
        }

        /// <summary>
        /// Уроки стоп-кадром (docs/36-LESSONS.md). Кольцо встаёт по Греховоду
        /// и только стягивается; наружу не выпускает, вдоль края пускает;
        /// перенесённого не дёргает рывком. Урок держит время поверх чужой
        /// паузы и не снимает её. «Молча» — без уроков. Запись помнит
        /// пройденные, новая игра — нет.
        /// </summary>
        private static void Lessons()
        {
            // ── кольцо ──
            var centre = new Vector3(10f, 0f, 10f);
            var leash = new Lesson.Leash(centre, centre + new Vector3(20f, 3f, 0f));
            Check(Mathf.Abs(leash.Radius - (20f + Lesson.Slack)) < 0.001f,
                  "кольцо встало не по Греховоду: далёкий упёрся бы с первого шага");

            var at = centre + new Vector3(20f, 0f, 0f);
            at += leash.Rein(at, new Vector3(-10f, 0f, 0f));
            Check(Mathf.Abs(leash.Radius - (10f + Lesson.Slack)) < 0.01f,
                  "шаг к цели — а кольцо не подтянулось следом");

            var away = leash.Rein(at, new Vector3(5f, 0f, 0f));
            Check(leash.Flat(at + away) <= 10f + Lesson.Slack + 0.001f,
                  "назад дальше запаса — кольцо не держит");

            leash.Tighten(centre + new Vector3(1f, 0f, 0f));
            Check(Mathf.Abs(leash.Radius - Lesson.Inner) < 0.001f,
                  "у цели кольцо сжалось не до радиуса урока");

            var edge = centre + new Vector3(Lesson.Inner, 0f, 0f);
            var slide = leash.Rein(edge, new Vector3(1f, 0f, 1f));
            Check(slide.z > 0.5f && leash.Flat(edge + slide) <= Lesson.Inner + 0.001f,
                  "на краю Греховод встаёт как вкопанный, а не скользит вдоль");

            var up = leash.Rein(centre, new Vector3(0f, 2f, 0f));
            Check(Mathf.Abs(up.y - 2f) < 0.001f, "кольцо срезало подъём на холм: оно по земле, не по высоте");

            var far = centre + new Vector3(30f, 0f, 0f);
            var nudge = leash.Rein(far, new Vector3(0f, 0f, 0.1f));
            Check(nudge.magnitude < 0.2f, "перенесённого за кольцо кольцо дёрнуло к себе рывком");

            // Мастерская шире: тело со стола у стены должно быть досягаемо изнутри.
            var wide = new Lesson.Leash(centre, centre + new Vector3(20f, 0f, 0f), Lesson.WorkshopInner);
            wide.Tighten(centre);
            Check(Mathf.Abs(wide.Radius - Lesson.WorkshopInner) < 0.001f && Lesson.WorkshopInner > Lesson.Inner,
                  "кольцо урока вселения сжалось уже мастерской — стол тел за краем");

            // ── мир стоит, а игра — нет ──
            var pause = NewObject("Пауза урока").AddComponent<GamePauseController>();
            float was = Time.timeScale;
            try
            {
                pause.Hold(true);
                Check(pause.Held && !pause.IsPaused && Time.timeScale == 0f,
                      "урок не остановил время — или назвался паузой, и обмен вещью на нём закрыт");

                pause.Pause();
                pause.Resume();
                Check(Time.timeScale == 0f, "панель поверх урока, закрываясь, пустила мир");

                pause.Hold(false);
                Check(Time.timeScale == 1f && !pause.Held, "конец урока не отпустил мир");

                pause.Pause();
                pause.Hold(true);
                pause.Hold(false);
                Check(pause.IsPaused && Time.timeScale == 0f, "урок, кончившись, снял чужую паузу");
                pause.Resume();
            }
            finally
            {
                Time.timeScale = was;
            }

            // ── ступень ясности ──
            Check((Transparency.Preset(Clarity.Silent) & Detail.Lessons) == 0, "«молча» — а уроки идут");
            Check((Transparency.Preset(Clarity.Icons) & Detail.Lessons) != 0, "со значками уроков нет");
            Check((Transparency.Preset(Clarity.Log) & Detail.Lessons) != 0, "по умолчанию уроков нет");
            Check(Array.IndexOf(Transparency.Pieces(), Detail.Lessons) >= 0, "галочки «Уроки» нет на O");
            Check(!HasDigit(Transparency.Describe(Detail.Lessons)), "в галочке уроков цифра");

            // ── выключатель и запись ──
            bool sw = Lesson.Switch;
            var level = Transparency.Level;
            var given = Lesson.Saved();
            try
            {
                Lesson.Switch = false;
                Check(!Lesson.Allowed, "урок идёт мимо выключателя");

                Lesson.Switch = true;
                Transparency.Set(Clarity.Silent);
                Check(!Lesson.Allowed, "урок идёт на ступени «молча»");
                Transparency.Set(Clarity.Log);
                Check(Lesson.Allowed, "уроки включены и ступень с журналом — а урока нет");

                // Урок отказа кончается чтением подсказки (26.10): на ступени
                // без подсказок он ждал бы дела, которого нет, — мир стоял бы насовсем.
                Check(Lesson.RefusalTeachable, "уроки и подсказки включены — а отказу не учат");
                Transparency.Set(Clarity.Icons);
                Check(Lesson.Allowed && !Lesson.RefusalTeachable,
                      "урок отказа встал бы на ступени без подсказок — и не кончился бы");
                Transparency.Set(Clarity.Log);

                Lesson.Restore(new List<string> { "Harvest", "Unknown" });
                Check(Lesson.Given(LessonKind.Harvest) && !Lesson.Given(LessonKind.Exchange),
                      "запись не вернула пройденный урок");
                Same(string.Join(",", Lesson.Saved()), "Harvest", "незнакомый урок из записи прижился");

                var back = JsonUtility.FromJson<SaveGame>(JsonUtility.ToJson(new SaveGame { Lessons = Lesson.Saved() }));
                Check(back.Lessons != null && back.Lessons.Contains("Harvest"), "уроки не пережили запись в файл");

                // Урок спины (15 октября) — в записи по имени, как прочие.
                Lesson.Restore(new List<string> { "Backstab" });
                Check(Lesson.Given(LessonKind.Backstab) && Lesson.Saved().Contains("Backstab"),
                      "урок спины не пережил запись: в новой игре он встал бы снова");

                Lesson.Forget();
                Check(!Lesson.Given(LessonKind.Harvest), "новая игра помнит уроки прошлой");
                Check(!Lesson.Holding, "урок идёт без повода");
            }
            finally
            {
                Lesson.Switch = sw;
                Transparency.Set(level);
                Lesson.Restore(given);
            }
        }

        /// <summary>
        /// Добродетельные половины (стенд, ДОБРОДЕТЕЛЬ): шкала греха со знаком
        /// минус голосует наоборот, и слова порока за неё врут. Три случая,
        /// которые стенд ловил чаще всего: щедрый у раненого, кроткий
        /// в отходе, усердный в отходе.
        /// </summary>
        private static void VirtueHalves()
        {
            string Why(string name, SinType sin, float value, string voice, ActionType action)
            {
                var w = MakeWarrior(name, SinType.Pride, 40f);
                if (w == null) return null;
                w.Soul.Set(sin, value);
                var context = BaseContext(w);
                context.DangerLevel = 0.8f;
                var d = new Decision
                {
                    Action = action, TopContender = action, RunnerUp = ActionType.Idle,
                    TopModule = voice, Gap = 30f
                };
                return PhraseGenerator.Reason(w, context, d);
            }

            string generous = Why("Щедрый", SinType.Greed, -60f, "Greed", ActionType.SaveAlly);
            Check(generous != null && !generous.Contains("доле"),
                  $"щедрый у раненого «думает о своей доле»: «{generous}»");
            string meek = Why("Кроткий", SinType.Wrath, -60f, "Wrath", ActionType.Flee);
            Check(meek != null && !meek.Contains("ударить"),
                  $"кроткий в отходе «не умеет стоять, когда есть кого ударить»: «{meek}»");
            string diligent = Why("Усердный", SinType.Sloth, -60f, "Sloth", ActionType.Flee);
            Check(diligent != null && !diligent.Contains("безразлично"),
                  $"у усердного «всё безразлично»: «{diligent}»");
        }

        /// <summary>
        /// Тексты, найденные прогоном 26 сентября (<c>14-HANDOFF.md</c> §111):
        /// цифры в именах охотников, имя без падежа, «не выполнил приказ»
        /// только в мужском роде. Верни любое — и проверка провалится.
        /// </summary>
        private static void NamesAndCases()
        {
            // Охотники: имя Ордена вместо номера, все разные; вид — чин в душе,
            // а не начало имени (16 октября). Обе волны вместе — тоже разные:
            // вторая выходит, пока первая лежит на поле.
            var seen = new HashSet<string>();
            for (int i = 0; i < 40; i++)
            {
                string hunter = HunterSquadSpawner.HunterName(i);
                Check(!Digit.IsMatch(hunter), $"цифра в имени охотника: «{hunter}»");
                Check(seen.Add(hunter), $"два охотника с одним именем: «{hunter}»");
            }
            Check(HunterSquadSpawner.HunterTrade(2) == Trade.Inquisitor
               && HunterSquadSpawner.HunterTrade(3) == Trade.Catcher,
                  "виды охотников сбились с круга: инквизитор третий, ловчий четвёртый");
            Same(Naming.Full(HunterSquadSpawner.HunterName(3), HunterSquadSpawner.HunterTrade(3), "", ""),
                 "Готфрид Ловчий", "охотник показывается именем и чином");

            // Спасение: к кому бросились — в дательном.
            var saver = MakeWarrior("Карган Старый Ворон", SinType.Pride, 70f);
            var fallen = MakeWarrior("Косой Ждан", SinType.Pride, 30f);
            if (saver == null || fallen == null) { Fail("не удалось собрать воинов для падежа"); return; }

            var context = BaseContext(saver);
            context.TargetWarrior = fallen;
            var save = new Decision
            {
                Action = ActionType.SaveAlly, TopContender = ActionType.SaveAlly,
                RunnerUp = ActionType.Idle, TopModule = "Loyalty", Gap = 30f
            };
            string log = PhraseGenerator.LogLine(saver, context, save);
            Check(log.Contains("к Косому Ждану"), $"имя в журнале без падежа: «{log}»");
            string hint = PhraseGenerator.Explain(saver, context, save);
            Check(hint.Contains("к Косому Ждану"), $"имя в подсказке без падежа: «{hint}»");

            // «Не выполнила» — у неё.
            var go = NewObject("Лиска");
            var liska = go.AddComponent<Warrior>();
            liska.Initialize(new SoulData("Лиска", MoralType.Vicious, 1,
                    new[] { 30f, 0f, 0f, 0f, 0f, 0f, 0f }, null, Gender.Female),
                ShellType.Skeleton, new RelationshipSystem(null));
            var refused = new Decision
            {
                Action = ActionType.Idle, TopContender = ActionType.Idle, RunnerUp = ActionType.Flee,
                TopModule = "Greed", Gap = 30f, RefusedCommand = true
            };
            string her = PhraseGenerator.LogLine(liska, BaseContext(liska), refused);
            Check(her.Contains("не выполнила приказ"), $"отказ у неё — в мужском роде: «{her}»");
        }

        private static void TextRules()
        {
            var warrior = MakeWarrior("Карган", SinType.Pride, 70f);
            if (warrior == null) { Fail("не удалось собрать воина для проверки текста"); return; }

            var context = BaseContext(warrior);
            context.UnpaidMissions = 3;
            context.Surrounded = true;
            context.Fatigue = 0.7f;
            context.IsExhausted = true;
            context.TargetBackExposed = true;

            string[] modules =
            {
                "Greed", "Pride", "Wrath", "Envy", "Lust", "Gluttony",
                "Sloth", "Patience", "Fear", "Loyalty", "Morality", "Memory", "Virtue", ""
            };

            var actions = (ActionType[])Enum.GetValues(typeof(ActionType));

            foreach (var module in modules)
            {
                foreach (var action in new[]
                {
                    ActionType.Attack, ActionType.SaveAlly, ActionType.Loot,
                    ActionType.Flee, ActionType.Idle, ActionType.ObeyCommand
                })
                {
                    foreach (bool refused in new[] { false, true })
                    foreach (bool hesitated in new[] { false, true })
                    {
                        var decision = new Decision
                        {
                            Action = hesitated ? ActionType.Idle : action,
                            TopContender = action,
                            RunnerUp = ActionType.Flee,
                            TopModule = module,
                            Gap = hesitated ? 3f : 40f,
                            Hesitated = hesitated,
                            RefusedCommand = refused
                        };

                        string explain = PhraseGenerator.Explain(warrior, context, decision);
                        string log = PhraseGenerator.LogLine(warrior, context, decision);

                        if (Digit.IsMatch(explain))
                        { Fail($"в подсказке появилась цифра: «{explain}»"); return; }
                        if (Digit.IsMatch(log))
                        { Fail($"в журнале появилась цифра: «{log}»"); return; }

                        if (string.IsNullOrWhiteSpace(explain))
                        { Fail($"пустая подсказка: модуль {module}, действие {action}"); return; }
                        if (string.IsNullOrWhiteSpace(log))
                        { Fail($"пустая строка журнала: модуль {module}, действие {action}"); return; }

                        // Одинаковое решение всегда описывается одинаково,
                        // иначе игрок не может учиться на объяснениях.
                        if (explain != PhraseGenerator.Explain(warrior, context, decision))
                        { Fail("подсказка не воспроизводится дословно"); return; }
                    }
                }
            }
            _report.Passed++; // весь перебор прошёл без цифр и пустот

            // Все действия вообще, включая умения: генератор не должен
            // спотыкаться о значение, которого не ждал.
            foreach (var action in actions)
            {
                var decision = new Decision { Action = action, TopContender = action, RunnerUp = ActionType.Idle, TopModule = "Wrath", Gap = 30f };
                string s = PhraseGenerator.Explain(warrior, context, decision);
                if (string.IsNullOrWhiteSpace(s) || Digit.IsMatch(s))
                { Fail($"генератор фраз споткнулся на действии {action}: «{s}»"); return; }
            }
            _report.Passed++;

            // Описание души и оболочки игрок тоже видит.
            string spectra = warrior.Soul.GetSpectraDescription();
            Check(!Digit.IsMatch(spectra), $"в описании души появилась цифра: «{spectra}»");

            // Пророчество — тем более: это первое, что читает игрок при сборке.
            string prophecy = TemperamentPredictor.Describe(warrior);
            Check(!Digit.IsMatch(prophecy), $"в пророчестве появилась цифра: «{prophecy}»");
            Check(!string.IsNullOrWhiteSpace(prophecy), "пророчество не пустое");

            var lines = TemperamentPredictor.Predict(warrior);
            Same(lines.Count, 4, "пророчество состоит из четырёх положений");
            foreach (var line in lines)
                Check(!string.IsNullOrWhiteSpace(line.Outcome), $"положение «{line.Situation}» без исхода");
        }
    }
}
