// Assets/Scripts/Gameplay/SquadGear.cs
// Перевод: текст через Loc
using System.Linq;
using UnityEngine;
using Sinbinder.Core;
using Sinbinder.Inventory;

namespace Sinbinder.Gameplay
{
    /// <summary>
    /// Обмен вещами между мешком Греховода и воином (docs/34-GEAR.md).
    /// Мешок — <see cref="PlayerInventory"/>: личный инвентарь Греховода,
    /// который он несёт сам, а не «запасы отряда» без места.
    ///
    /// Автор, 24 сентября: «у нас нет панели инвентаря и снаряжения…
    /// снаряжение и инвентарь должны быть у обычных воинов». Руки у воина
    /// были (<see cref="Warrior.Carried"/>), движок их читал — вещь спорит
    /// у воина в голове (TemptationResolver), с §80 она ещё и бьёт и держит
    /// удар, — но вложить её было негде.
    ///
    /// <b>Обмен — не нейтрален.</b> Отдать и забрать — поступки, и воин
    /// отвечает на них как душа: унылый не берёт лишнего, гневный не носит
    /// того, чем нельзя ударить, жадный не отдаёт своего. Правила те же,
    /// что у раздачи добычи (<see cref="LootCarrySystem"/>): один характер —
    /// одни руки. Каждая передача остаётся в памяти, а из памяти
    /// вычисляются отношения.
    ///
    /// <b>Места, а не руки</b> (решение автора, 24 сентября): оружие, щит
    /// или второе оружие, шлем, броня, пояс. Одно место — одна вещь.
    /// Раньше у воина было три «руки», и всё в них складывалось: три топора
    /// били как три. Теперь вторая вещь на занятое место — замена,
    /// и прежняя возвращается; а кто своего не отдаёт, тот и не меняет.
    ///
    /// Без жребия: одна и та же вещь одной и той же душе — один и тот же
    /// ответ. Ответ — словами, без чисел.
    /// </summary>
    public static class SquadGear
    {
        /// <summary>Место словом — для экрана и журнала.</summary>
        public static string SlotWord(GearSlot slot)
        {
            switch (slot)
            {
                case GearSlot.Weapon:  return Loc.T("Оружие");
                case GearSlot.Offhand: return Loc.T("Щит или второе оружие");
                case GearSlot.Head:    return Loc.T("Шлем");
                case GearSlot.Body:    return Loc.T("Броня");
                case GearSlot.Belt:    return Loc.T("Пояс");
                default:               return "";
            }
        }

        /// <summary>Места по порядку — как их показывает экран.</summary>
        public static readonly GearSlot[] Slots =
        {
            GearSlot.Weapon, GearSlot.Offhand, GearSlot.Head, GearSlot.Body, GearSlot.Belt,
        };

        /// <summary>
        /// Куда встанет вещь и что она сменит. Свободное место — без замены.
        /// Всё занято — замена: одно место, одна вещь, второй шлем встаёт
        /// вместо первого. Третье оружие сменяет слабейшее из двух; щит
        /// во второй руке оно не трогает — сменяет то, что в главной.
        /// Ложь — вещь не надевают (золото).
        /// </summary>
        public static bool Place(Warrior w, InventoryItem item, out GearSlot slot, out InventoryItem displaced)
        {
            displaced = null;
            slot = w.FreePlaceFor(item);
            if (slot != GearSlot.None) return true;

            var own = item.Slot;
            if (own == GearSlot.None) return false;

            slot = own;
            if (own == GearSlot.Weapon)
            {
                var main = w.Worn(GearSlot.Weapon);
                var second = w.Worn(GearSlot.Offhand);
                if (second != null && second.Slot == GearSlot.Weapon && second.AttackBonus <= main.AttackBonus)
                    slot = GearSlot.Offhand;
            }

            displaced = w.Worn(slot);
            return true;
        }

        /// <summary>Возьмёт ли воин вещь — и что скажет. Замену называет.</summary>
        public static bool WillTake(Warrior w, InventoryItem item, out string word)
        {
            if (w == null || w.Soul == null || item == null) { word = Loc.T("не взял"); return false; }
            var soul = w.Soul;
            bool weapon = item.AttackBonus > 0f;

            foreach (var carried in w.Carried)
                if (item.SameItemAs(carried)) { word = Grammar.For(w.Gender, Loc.T("это уже на нём")); return false; }

            if (!Place(w, item, out _, out var old)) { word = Loc.T("это не надевают"); return false; }

            // Лишнего унылый не несёт, а сменить одно на другое — не лишнее.
            if (old == null && soul.Sin == SinType.Sloth && soul.Get(SinType.Sloth) > 40f)
            {
                word = Loc.T("не хочет нести лишнего");
                return false;
            }

            if (soul.Sin == SinType.Wrath && soul.Get(SinType.Wrath) > 40f && !weapon)
            {
                word = Loc.T("не носит того, чем нельзя ударить");
                return false;
            }

            // Замена — это ещё и отдать своё. Кто своего не отдаёт, тот
            // и не меняет: гордец не выпустит оружия, жадный — ценного.
            if (old != null && !WillGive(w, old, out string keeps))
            {
                word = Loc.F("не сменит {0}, {1}", Lower(old), keeps);
                return false;
            }

            word = Glad(w, item) ? Loc.T("берёт охотно") : Loc.T("берёт");
            if (old != null) word += Loc.F(", взамен отдаёт {0}", Lower(old));
            return true;
        }

        private static string Lower(InventoryItem item) => Loc.Name(item.Name).ToLowerInvariant();

        /// <summary>Отдаст ли воин вещь из рук — и что скажет.</summary>
        public static bool WillGive(Warrior w, InventoryItem item, out string word)
        {
            var soul = w.Soul;

            bool valuable = item.TemptationValue > 0f
                         || item.Type == ItemType.Artifact
                         || item.Type == ItemType.Gold;

            if (soul.Sin == SinType.Greed && soul.Get(SinType.Greed) > 50f && valuable)
            {
                word = Grammar.For(w.Gender, Loc.T("не отдаёт — теперь это его"));
                return false;
            }

            if (soul.Sin == SinType.Pride && soul.Get(SinType.Pride) > 60f && item.AttackBonus > 0f)
            {
                // Без местоимений: «его» здесь — и оружие, и хозяин, и род
                // хозяина правилом не поменять, не задев оружия.
                word = Loc.T("не отдаёт оружия — отнять оружие значит унизить");
                return false;
            }

            word = Loc.T("отдаёт");
            return true;
        }

        /// <summary>Рада ли душа этой вещи: вещь тянет её же греху.</summary>
        private static bool Glad(Warrior w, InventoryItem item)
        {
            var sin = w.Soul.Sin;
            if (item.TemptationValue > 0f && item.TemptationSin == sin) return true;
            if (sin == SinType.Wrath && item.AttackBonus > 0f) return true;
            if (sin == SinType.Greed && (item.Type == ItemType.Artifact || item.Type == ItemType.Gold)) return true;
            return false;
        }

        /// <summary>
        /// Вещь против того, что сейчас на её месте (docs/35-CRITIQUE.md п. 7):
        /// «бьёт тяжелее» написано и у клинка, и у топора, хотя топор вдвое
        /// сильнее, — замену без сравнения не выбрать. Словами, без чисел.
        /// Место свободно — пусто, кроме второй руки: там оружие вполсилы.
        /// </summary>
        public static string Compare(Warrior w, InventoryItem item)
        {
            if (!Place(w, item, out var slot, out var old)) return "";
            if (old == null)
                return slot == GearSlot.Offhand && item.Slot == GearSlot.Weapon ? Loc.T("во второй руке — вполсилы") : "";

            string what = Lower(old);
            if (item.AttackBonus > 0f || old.AttackBonus > 0f)
            {
                if (item.AttackBonus > old.AttackBonus) return Loc.F("бьёт тяжелее, чем {0}", what);
                if (item.AttackBonus < old.AttackBonus) return Loc.F("бьёт слабее, чем {0}", what);
                return Loc.F("бьёт как {0}", what);
            }
            if (item.DefenseBonus > 0f || old.DefenseBonus > 0f)
            {
                if (item.DefenseBonus > old.DefenseBonus) return Loc.F("держит удар лучше, чем {0}", what);
                if (item.DefenseBonus < old.DefenseBonus) return Loc.F("держит удар хуже, чем {0}", what);
                return Loc.F("держит удар как {0}", what);
            }
            return "";
        }

        /// <summary>
        /// Что вещь делает с тем, кто её несёт, — словами. Числа удара
        /// и защиты игрок не видит, он видит, что топор «бьёт тяжелее».
        /// </summary>
        public static string Effect(InventoryItem item)
        {
            var parts = new System.Collections.Generic.List<string>();
            if (item.AttackBonus > 0f) parts.Add(Loc.T("бьёт тяжелее"));
            if (item.DefenseBonus > 0f) parts.Add(Loc.T("держит удар"));
            // Инвентарь обязан объяснять не только слово «искушает», но и
            // что именно предмет делает с решениями AOS. Соответствует Pull
            // в TemptationResolver; показываем эффект словами, без чисел.
            if (!Mathf.Approximately(item.TemptationValue, 0f))
            {
                string nature = SoulData.GetSinName(item.TemptationSin);
                string direction = item.TemptationValue > 0f
                    ? Loc.F("искушает: {0}", nature)
                    : Loc.F("усмиряет: {0}", nature);
                string pull = item.TemptationSin switch
                {
                    SinType.Greed => Loc.T("к добыче, от приказа"),
                    SinType.Pride => Loc.T("к атаке, против бегства"),
                    SinType.Wrath => Loc.T("к атаке, против бездействия"),
                    SinType.Envy => Loc.T("к атаке и добыче"),
                    SinType.Lust => Loc.T("к добыче, от приказа"),
                    SinType.Gluttony => Loc.T("к добыче и отдыху"),
                    SinType.Sloth => Loc.T("к отдыху, против атаки"),
                    _ => ""
                };
                if (item.TemptationValue < 0f)
                    pull = Loc.T("ослабляет эти склонности: ") + pull;
                parts.Add(string.IsNullOrEmpty(pull) ? direction : direction + " (" + pull + ")");
            }
            if (item.Type == ItemType.Provision) parts.Add(Loc.T("припас"));
            return parts.Count == 0 ? "" : string.Join(", ", parts);
        }

        /// <summary>Больше этой доли найденного жадный себе не оставит.</summary>
        public const float MostKept = 0.5f;

        /// <summary>
        /// Сколько из найденного золота воин оставит себе (docs/34-GEAR.md
        /// §9.3, середина, предложенная автором): чем жаднее, тем больше,
        /// но не больше половины; щедрый и равнодушный отдают всё. Без жребия.
        /// </summary>
        public static int Kept(Warrior w, int gold)
        {
            if (w == null || gold <= 0) return 0;
            float greed = w.Soul.Get(SinType.Greed) / 100f;
            if (greed <= 0f) return 0;
            return (int)System.Math.Floor(gold * System.Math.Min(1f, greed) * MostKept);
        }

        /// <summary>
        /// Попросить золото из кармана в кошель Греховода. Золото ценно —
        /// очень жадный его не отдаст (<see cref="WillGive"/>). Отнятое
        /// записывается в память, как отнятая вещь.
        /// </summary>
        public static bool AskPocket(Warrior w, PlayerInventory store, out string word)
        {
            word = "";
            if (store == null || w == null || w.Soul == null || w.IsDead) return false;
            if (w.PocketGold <= 0) { word = Loc.T("карман пуст"); return false; }

            if (!WillGivePocket(w, out word)) return false;
            if (!store.TryCreditGold(w.PocketGold))
            {
                word = Loc.T("не может передать монеты в кошель");
                return false;
            }

            w.EmptyPocket();
            Remember(w, "SinbinderTookFromMe");
            store.NotifyInventoryChanged();
            return true;
        }

        /// <summary>Отдаст ли воин золото из кармана — по тем же правилам, что вещь.</summary>
        public static bool WillGivePocket(Warrior w, out string word)
            => WillGive(w, new InventoryItem(Loc.N("Монеты"), "", ItemType.Gold, w.PocketGold), out word);

        /// <summary>
        /// Что на воине — одной строкой, для панели приказов: надетое и карман.
        /// Пусто — «ничего не надето».
        /// </summary>
        public static string Summary(Warrior w)
        {
            var names = new System.Collections.Generic.List<string>();
            foreach (var item in w.Carried) names.Add(Loc.Name(item.Name).ToLowerInvariant());

            string line = names.Count == 0 ? Loc.T("Ничего не надето.") : Loc.F("Надето: {0}.", string.Join(", ", names));
            if (w.PocketGold > 0) line += Loc.F(" В кармане — {0}.", GoldWord(w.PocketGold));
            return line;
        }

        /// <summary>Золото словом: игрок не видит чисел, и казны тоже.</summary>
        public static string GoldWord(int gold)
        {
            if (gold <= 0) return Loc.T("ни монеты");
            if (gold < 30) return Loc.T("горсть монет");
            if (gold < 100) return Loc.T("кошель");
            return Loc.T("сундук золота");
        }

        /// <summary>
        /// Передать вещь из мешка воину. Ложь — воин не взял, и вещь
        /// осталась в мешке. Сменённая вещь возвращается в мешок.
        /// Взятое записывается в память.
        /// </summary>
        public static bool Hand(Warrior w, InventoryItem item, PlayerInventory store, out string word)
        {
            if (w == null || w.Soul == null || w.IsDead || item == null) { word = Loc.T("не взял"); return false; }
            if (store == null || !store.GetAllItems().Contains(item))
            {
                word = Loc.T("этого в мешке уже нет");
                return false;
            }
            if (!WillTake(w, item, out word)) return false;
            if (!Wear(w, item, store, fromBag: true, out _)) { word = Loc.T("не взял"); return false; }

            SquadRoster.SyncEquipment(w);
            Remember(w, "SinbinderGaveMe");
            store.NotifyInventoryChanged();
            return true;
        }

        /// <summary>
        /// Взять вещь, которая ни у кого не лежит: трофей с тела. Сменённая
        /// уходит в мешок. Ложь — не взял; куда деть вещь, решает зовущий.
        /// </summary>
        public static bool Pick(Warrior w, InventoryItem item, PlayerInventory store, out string word)
        {
            if (!WillTake(w, item, out word)) return false;
            if ((store != null && store.HasMatchingItem(item)) ||
                !Wear(w, item, store, fromBag: false, out bool bagChanged))
            {
                word = Loc.T("не взял");
                return false;
            }
            SquadRoster.SyncEquipment(w);
            if (bagChanged) store.NotifyInventoryChanged();
            return true;
        }

        /// <summary>Надеть — сняв то, что место занимало, в мешок.</summary>
        private static bool Wear(Warrior w, InventoryItem item, PlayerInventory store, bool fromBag, out bool bagChanged)
        {
            bagChanged = false;
            if (!Place(w, item, out _, out var old)) return false;
            bagChanged = fromBag || old != null;
            if (!bagChanged) return w.Give(item);

            return store != null && store.TryExchangeGear(fromBag ? item : null, old, ChangeWearer);

            bool ChangeWearer()
            {
                if (old == null) return w.Give(item);
                var equipment = w.CaptureEquipment();
                if (!w.Drop(old)) return false;

                // Снятие может переложить второе оружие в главную руку.
                if (w.Give(item)) return true;
                w.RestoreEquipment(equipment);
                return false;
            }
        }

        /// <summary>
        /// Забрать вещь у воина в мешок. Ложь — не отдал или мешок полон.
        /// Отнятое записывается в память: отношения к Греховоду считаются
        /// и из этого.
        /// </summary>
        public static bool Take(Warrior w, InventoryItem item, PlayerInventory store, out string word)
        {
            if (w == null || w.Soul == null || w.IsDead || item == null || !w.Carried.Contains(item))
            {
                word = Loc.T("уже без этой вещи");
                return false;
            }
            if (!WillGive(w, item, out word)) return false;
            if (store != null && store.HasMatchingItem(item)) { word = Loc.T("эта вещь уже в мешке"); return false; }
            if (store == null || !store.TryExchangeGear(null, item, () => w.Drop(item)))
            {
                word = Loc.T("в мешке нет места");
                return false;
            }

            SquadRoster.SyncEquipment(w);
            Remember(w, "SinbinderTookFromMe");
            store.NotifyInventoryChanged();
            return true;
        }

        /// <summary>
        /// Одна плата воину — та же, что у алтаря склепа (<see cref="UI.SalaryPanelUI"/>):
        /// <see cref="Warrior.PaySalary"/> снимает весь долг, если заплачено
        /// не меньше неё. Игрок числа не видит.
        /// </summary>
        public static int Wage(Warrior w) => System.Math.Max(1, w.Soul.Level) * 10;

        /// <summary>
        /// Отдать долг лично, в разговоре (решение автора, 30 сентября: «в разговоре
        /// с Маргой можно отдать ему долг лично»). Золото — из кошеля Греховода;
        /// не хватает — долг остаётся, и воин не узнаёт о намерении: честность
        /// та же, что у платы в склепе. Отданное помнится, как подарок.
        ///
        /// В склепе, пока идёт плата лично (<see cref="UI.SalaryPanelUI.Payday"/>),
        /// тем же пунктом платят и за эту вылазку — даже тому, у кого старого
        /// долга нет. Одна плата снимает и вылазку, и старый долг: та же
        /// <see cref="Warrior.PaySalary"/>.
        /// </summary>
        public static bool PayDebt(Warrior w, PlayerInventory purse, out string word)
        {
            bool sortie = UI.SalaryPanelUI.Owes(w);
            if (w == null || (!sortie && w.UnpaidMissions <= 0)) { word = Loc.T("долга нет"); return false; }

            int wage = Wage(w);
            if (purse == null || !purse.SpendGold(wage)) { word = Loc.T("в кошеле не хватает"); return false; }

            w.PaySalary(wage);
            UI.SalaryPanelUI.Settle(w);
            Audio.Sfx.Coins(w.transform.position);
            Remember(w, "SinbinderGaveMe");
            word = sortie ? Loc.T("за вылазку заплачено") : Loc.T("долг отдан");
            return true;
        }

        private static void Remember(Warrior w, string what)
        {
            if (AOS.MemoryProcessor.Instance == null || !SinbinderPlayer.Exists) return;
            AOS.MemoryProcessor.Instance.RecordInteraction(w, SinbinderPlayer.Instance, what);
        }
    }
}
