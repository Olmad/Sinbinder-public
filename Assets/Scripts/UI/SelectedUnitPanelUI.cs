// Assets/Scripts/UI/SelectedUnitPanelUI.cs
// Перевод: текст через Loc
using UnityEngine;
using UnityEngine.UI;
using Sinbinder.Core;
using Sinbinder.Gameplay;
using Sinbinder.AOS;

namespace Sinbinder.UI
{
    /// <summary>
    /// Нижняя панель выбранного — две левые зоны макета лагеря
    /// (<c>docs/42-INTERFACE.md</c> §3): душа и «что тянет его сейчас».
    ///
    /// <b>Без выбора панели нет</b> (§1, п. 7: «без интерфейса по умолчанию»).
    /// До 1 октября никого не выделено — показывался Греховод; теперь
    /// пустой выбор — пустой низ экрана, а Греховода показывают, только
    /// когда его выбрали.
    ///
    /// <b>Душа.</b> Огонь цвета греха вместо черепа оболочки: внутри —
    /// громкий спектр, снаружи — второй (у всех скелетов один череп,
    /// а душа у каждого своя). Под именем — ремесло и тело, грехи словами,
    /// тело словами.
    ///
    /// <b>Голоса.</b> Громкий голос крупно, со словом громкости и причиной —
    /// теми же словами, что журнал (<see cref="PhraseGenerator.Reason"/>:
    /// одно решение — одни слова). Ниже — «Ваш приказ» одной строкой:
    /// приказ озвучивает верность (<c>LoyaltyModule</c>), две строки были бы
    /// второй правдой. Почему приказ тише — названо так, чтобы было ясно,
    /// чем помочь: «вы далеко: подойдите ближе», «не верит вам: заплатите».
    ///
    /// <b>Чисел нет</b> (00-GDD.md §7, 42-INTERFACE §2): громкость — словом
    /// и размером строки, тело — словом.
    /// </summary>
    public partial class SelectedUnitPanelUI : MonoBehaviour
    {
        [SerializeField] private GameObject _panel;

        [Header("Душа")]
        [SerializeField] private Image _flameOuter;
        [SerializeField] private Image _flameInner;

        /// <summary>Банка души поверх капли (26.10: «огонёк должен гореть, в 3D»); нет модели — капля.</summary>
        private SoulJarView _jar;
        [SerializeField] private Text _nameLine;
        [SerializeField] private Text _craftLine;
        // Рамка строки ремесла, как её поставил строитель сцены (одна строка, 28 точек).
        private Vector2 _craftAt, _craftSize;
        private bool _craftKnown;
        [SerializeField] private Text _sinLine;
        [SerializeField] private Text _bodyLine;

        [Header("Руки Греховода")]
        [SerializeField] private Text _handsTitle;
        [SerializeField] private Image _talkPlate;
        [SerializeField] private Text _talkText;
        [SerializeField] private Image _harvestPlate;
        [SerializeField] private Text _harvestText;
        [SerializeField] private Text _handsHint;

        [Header("Голоса")]
        [SerializeField] private Text _voicesTitle;
        [SerializeField] private Image _voiceDot;
        [SerializeField] private Text _voiceLine;
        [SerializeField] private Text _reasonLine;
        [SerializeField] private Image _orderPlate;
        [SerializeField] private Text _orderLine;
        [SerializeField] private Text _orderWhy;
        [SerializeField] private Text _groupLine;

        [Header("Греховод: вместо голосов")]
        [SerializeField] private Text _satchelText;
        [SerializeField] private Text _purseText;

        /// <summary>
        /// Как часто перечитывать. Решение живёт заметно дольше кадра,
        /// а строка, меняющаяся шестьдесят раз в секунду, — мигание.
        /// </summary>
        [SerializeField] private float _refreshEvery = 0.25f;

        // Цвета макета: кость, приглушённая кость, тлеющий.
        private static readonly Color Bone = new Color(0.90f, 0.86f, 0.78f);
        private static readonly Color Muted = new Color(0.70f, 0.65f, 0.55f);
        private static readonly Color Faint = new Color(0.56f, 0.51f, 0.44f);

        private float _next;

        private static SelectedUnitPanelUI _instance;

        /// <summary>
        /// Полоса видна — кто-то выбран. Спрашивает полоса сумы: при выборе
        /// на её месте голоса или зона приказов, а сама сума — в виде
        /// Греховода на полосе. Считается на месте, а не берётся из прошлого
        /// обновления полосы: у сумы и полосы свои часы, и кадр между ними
        /// показывал обе сразу (прогон -All 1 октября, кадр прогноза).
        /// </summary>
        public static bool ShowsAnyone => Current() != null;

        /// <summary>
        /// Лежит ли точка экрана на полосе. Спрашивает выделение, как
        /// у панели приказов: щелчок по полосе — не щелчок по земле под ней.
        /// Без этого он снимал выделение, и полоса пропадала из-под мыши.
        /// </summary>
        public static bool Covers(Vector2 screen)
        {
            if (_instance == null || _instance._panel == null || !_instance._panel.activeInHierarchy) return false;
            return RectTransformUtility.RectangleContainsScreenPoint(
                (RectTransform)_instance._panel.transform, screen, null);
        }

        void Awake() => _instance = this;

        void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        void Start()
        {
            if (_panel == null || _nameLine == null || _voiceLine == null || _orderLine == null)
            {
                Debug.LogWarning("[ПАНЕЛЬ] Нижняя панель не связана в сцене: "
                               + "пересоберите сцены демо.");
                enabled = false;
                return;
            }

            Dress();
            Fit();
            BuildRelationships();
            BuildKnownRoster();
            BuildKnownHistory();
            Refresh();
        }

        /// <summary>
        /// Длинная строка голоса ужимается, а не режется краем зоны: «Его душа
        /// звучит почти вровень с дру…» (опись экранов, 46-UI §1.1, п. 6). Не ниже
        /// нижней границы кегля (§2.3): голос — 22, остальные — 18.
        /// Здесь, а не в сборщике: так работает и без пересборки сцен.
        /// </summary>
        private void Fit()
        {
            Shrink(_voiceLine, 22);
            Shrink(_voicesTitle, 19);
            foreach (var t in new[] { _reasonLine, _orderLine, _orderWhy }) Shrink(t, 18);
        }

        private static void Shrink(Text text, int floor)
        {
            if (text == null) return;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.resizeTextForBestFit = true;
            text.resizeTextMaxSize = text.fontSize;
            text.resizeTextMinSize = Mathf.Min(floor, text.fontSize);
        }

        /// <summary>
        /// Облик макета (<see cref="UiStyle"/>): капля огня души и овалы рук.
        /// Спрайты рисуются кодом и в сцену не сохраняются — ставятся здесь.
        /// </summary>
        private void Dress()
        {
            foreach (var flame in new[] { _flameOuter, _flameInner })
            {
                if (flame == null) continue;
                flame.sprite = UiStyle.Drop;
                flame.preserveAspect = true;
            }

            // Живая банка души — поверх капли; капля гаснет, пока банка есть.
            if (_jar == null) _jar = SoulJarView.Over(_flameOuter);

            foreach (var plate in new[] { _talkPlate, _harvestPlate })
            {
                if (plate == null) continue;
                plate.sprite = UiStyle.Pill;
                plate.type = Image.Type.Sliced;
                plate.pixelsPerUnitMultiplier = 1.4f;
            }

            if (_orderPlate != null)
            {
                _orderPlate.sprite = UiStyle.Pill;
                _orderPlate.type = Image.Type.Sliced;
                _orderPlate.pixelsPerUnitMultiplier = 3.5f;   // почти прямой угол: плашка, а не таблетка
            }
        }

        void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + _refreshEvery;

            Refresh();
        }

        private void Refresh()
        {
            var who = Current();

            if (who == null)
            {
                RefreshRelationships(null);
                RefreshKnownRoster(null);
                RefreshKnownHistory(null);
                _panel.SetActive(false);
                return;
            }

            _panel.SetActive(true);

            bool hero = who is SinbinderPlayer;
            Shown(!hero);

            if (hero) ShowSinbinder(who);
            else { ShowWarrior(who); Group(who); }

            Hands(who);
            RefreshRelationships(who);
            RefreshKnownRoster(who);
            RefreshKnownHistory(who);
        }

        /// <summary>Голоса воина или сума Греховода — одно из двух на том же месте.</summary>
        private void Shown(bool voices)
        {
            foreach (var g in new Graphic[] { _voiceDot, _voiceLine, _reasonLine, _orderPlate, _orderLine, _orderWhy, _groupLine })
                if (g != null) g.gameObject.SetActive(voices);
            foreach (var g in new Graphic[] { _satchelText, _purseText })
                if (g != null) g.gameObject.SetActive(!voices);
        }

        // ---------- группа ----------

        /// <summary>
        /// Выбрано несколько (42-INTERFACE §3, «Группа»): в портрете тот, кто
        /// громче всех не согласен, — его покажет <see cref="Current"/>; здесь —
        /// заголовок «Выбрано пятеро · что тянет его» и строка про остальных:
        /// «Лиска медлит · ещё трое — в строю». Числа — словами.
        /// </summary>
        private void Group(Warrior shown)
        {
            var all = Picked();
            if (_groupLine != null) _groupLine.text = "";
            if (all.Count < 2) return;

            Set(_voicesTitle, Grammar.For(shown.Gender,
                Loc.F("Выбрано {0} · что тянет его", Many(all.Count))), Bone);
            if (_craftLine != null && Disagrees(shown))
                _craftLine.text = Grammar.For(shown.Gender, Loc.T("громче всех не согласен"));

            var odd = new System.Collections.Generic.List<string>();
            int decided = 0;
            int pending = 0;
            int unordered = 0;
            foreach (var w in all)
            {
                if (w == shown) continue;
                var d = w.GetComponent<AOSWarriorWrapper>();
                // No order, awaiting AOS, and a completed verdict are distinct
                // states. A verdict alone does not prove physical execution.
                if (!w.HasCommand)
                    unordered++;
                else if (d == null || !d.HasCurrentCommandDecision)
                    pending++;
                else if (Disagrees(w))
                    odd.Add(Loc.F("{0} {1}", Loc.Name(w.DisplayName),
                        d.LastDecisionDetail.Hesitated ? Grammar.For(w.Gender, Loc.T("медлит"))
                                                       : PhraseGenerator.Doing(d.LastDecisionDetail.Action).ToLowerInvariant()));
                else decided++;
            }

            if (pending > 0) odd.Add(Loc.F("ещё {0} — ожидают решения", Many(pending)));
            // Автор, 16.11: «верни старые» — без приказа и согласные снова «в строю».
            // Ожидающие решения AOS по-прежнему отдельно: приказ отдан, голоса ещё не сказали.
            int calm = unordered + decided;
            if (calm > 0) odd.Add(Loc.F("ещё {0} — в строю", Many(calm)));
            if (_groupLine != null)
            {
                _groupLine.text = string.Join(" · ", odd);
                _groupLine.color = Muted;
            }
        }

        /// <summary>Отказал или колеблется — не согласен с приказом.</summary>
        private static bool Disagrees(Warrior w)
        {
            var d = w.GetComponent<AOSWarriorWrapper>();
            if (d == null || !d.HasCurrentCommandDecision) return false;
            return d.LastDecisionDetail.RefusedCommand || d.LastDecisionDetail.Hesitated;
        }

        /// <summary>Сколько — словом: «пятеро», «один». Чисел о душах нет (42-INTERFACE §2).</summary>
        private static string Many(int n)
        {
            switch (n)
            {
                case 1: return Loc.T("один");
                case 2: return Loc.T("двое");
                case 3: return Loc.T("трое");
                case 4: return Loc.T("четверо");
                case 5: return Loc.T("пятеро");
                case 6: return Loc.T("шестеро");
                case 7: return Loc.T("семеро");
                case 8: return Loc.T("восьмеро");
                case 9: return Loc.T("девятеро");
                default: return Loc.T("многие");
            }
        }

        // ---------- руки Греховода ----------

        private static readonly Color HandOn = new Color(0.227f, 0.173f, 0.133f, 1f);
        private static readonly Color HandOff = new Color(0.13f, 0.10f, 0.08f, 1f);

        /// <summary>
        /// Две кнопки рук — F «Говорить», E «Забрать душу» (42-INTERFACE §3).
        /// Недоступное — тусклое (§1, п. 6): иначе игрок жмёт и ничего
        /// не происходит. «Говорить» горит, когда F заговорит с этим воином;
        /// «Забрать душу» — когда душа в досягаемости жатвы и есть пустая банка.
        /// </summary>
        private void Hands(Warrior who)
        {
            var me = SinbinderPlayer.Instance;
            bool hero = who is SinbinderPlayer;

            bool talk = !hero && me != null
                     && CampFocus.GroundDistance(SinbinderPlayer.Where, who.transform.position) <= GearPanel.TalkReach;

            var souls = SoulManager.Instance;
            bool harvest = me != null && souls != null && souls.InReach(SinbinderPlayer.Where)
                        && Satchel.FreeJar() >= 0;

            // Слова — при показе: язык меняют в меню паузы.
            Set(_handsTitle, Loc.T("РУКИ ГРЕХОВОДА"), Muted);
            if (_talkText != null) _talkText.text = Loc.T("Говорить");
            if (_harvestText != null) _harvestText.text = Loc.T("Забрать душу");

            Hand(_talkPlate, _talkText, talk);
            Hand(_harvestPlate, _harvestText, harvest);

            if (_handsHint == null) return;
            _handsHint.color = Faint;
            _handsHint.text = hero ? Loc.T("Подойдите к воину, чтобы говорить")
                            : talk ? Loc.T("В разговоре: как он к вам · отдать долг · снаряжение")
                            : Loc.T("Подойдите ближе, чтобы говорить");
        }

        private static void Hand(Image plate, Text text, bool on)
        {
            if (plate != null) plate.color = on ? HandOn : HandOff;
            if (text != null) text.color = on ? Bone : Faint;
        }

        /// <summary>
        /// Кого показывать. Из выделенных воинов — того, кто громче всех
        /// не согласен (42-INTERFACE §3, «Группа»): сперва отказавшего, потом
        /// колеблющегося, иначе первого. Греховода — только если выделен он
        /// один: рамка берёт и его (26 сентября), и панель с героем вместо
        /// воина врала бы, о ком речь.
        /// </summary>
        private static Warrior Current()
        {
            Warrior first = null, hesitant = null;
            foreach (var w in Picked())
            {
                var d = w.GetComponent<AOSWarriorWrapper>();
                if (d != null && d.HasCurrentCommandDecision)
                {
                    if (d.LastDecisionDetail.RefusedCommand) return w;
                    if (hesitant == null && d.LastDecisionDetail.Hesitated) hesitant = w;
                }
                if (first == null) first = w;
            }
            if (hesitant != null) return hesitant;
            if (first != null) return first;

            var manager = SelectionManager.Instance;
            if (manager == null) return null;
            foreach (var unit in manager.GetSelectedUnits())
            {
                if (unit == null) continue;
                var hero = unit.GetComponentInParent<Warrior>();
                if (hero is SinbinderPlayer) return hero;
            }
            return null;
        }

        /// <summary>Выделенные воины, без Греховода, по порядку выделения.</summary>
        private static System.Collections.Generic.List<Warrior> Picked()
        {
            var list = new System.Collections.Generic.List<Warrior>();
            var manager = SelectionManager.Instance;
            if (manager == null) return list;

            foreach (var unit in manager.GetSelectedUnits())
            {
                if (unit == null) continue;
                var w = unit.GetComponentInParent<Warrior>();
                if (w == null || w is SinbinderPlayer || list.Contains(w)) continue;
                list.Add(w);
            }
            return list;
        }

        // ---------- воин ----------

        private void ShowWarrior(Warrior who)
        {
            var soul = who.Soul;

            // Имя — по старшинству (Core/Naming): легенда, титул, ремесло.
            // Ремесло ушло из второй строки (автор, 16 октября: «вторую строку
            // с второстепенным прозвищем можно вообще не показывать»): боя оно
            // не меняет, а у кого прозвища нет, оно и так стоит в имени —
            // «Лиска Лучник». Тело осталось: от него с 15 октября зависят
            // удар и защита, это знание для приказа.
            _nameLine.text = Loc.Name(who.ShownName);
            // Примета — под именем: почему так зовут (28-ORDERS, 26.10; Gameplay/Signature).
            // Есть — тело уходит в строку здоровья; нет — как прежде.
            string named = Signature.Why(who);
            // Особенности — первыми, перед приметой: это правила, по которым он решает не как все
            // (AOS.Traits, 26.11). Имена — словом; что делает каждая — в карточке души.
            string traits = TraitNames(who);
            if (!string.IsNullOrEmpty(traits))
                named = string.IsNullOrEmpty(named) ? traits : traits + ". " + named;
            // Родня — по знаку души (SoulData.Kin), не по прозвищу: братья у печатей сна (№69 §17.1).
            string kin = KinLine(who);
            string craft = string.IsNullOrEmpty(named) ? ShellLine(who) : named;
            if (!string.IsNullOrEmpty(kin)) craft += " · " + kin;
            Set(_craftLine, craft, Muted);
            // Примета длиннее строки ремесла (400 точек): в две строки, мельче —
            // в одну её обрезало посередине слова (кадр 26.10).
            if (_craftLine != null)
            {
                bool longLine = !string.IsNullOrEmpty(named) || !string.IsNullOrEmpty(kin);
                _craftLine.horizontalOverflow = longLine ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
                // Подбор размера у Unity не работает, пока текст может уйти за рамку по высоте:
                // примета стояла кеглем 20 в две строки и вторая ложилась на «Гордыня тлеет…»
                // (КТ1, кадр интерфейса, 7 ноября). В рамке — подбор ужимает до двух строк в ней.
                _craftLine.verticalOverflow = longLine ? VerticalWrapMode.Truncate : VerticalWrapMode.Overflow;
                _craftLine.resizeTextForBestFit = longLine;
                _craftLine.resizeTextMinSize = 12;
                _craftLine.resizeTextMaxSize = 20;
                _craftLine.lineSpacing = longLine ? 0.9f : 1f;
                // В рамку одной строки (28 точек) две строки влезали только кеглем 11 —
                // примету было не прочесть (прогон w0711za). Длинной — рамка на две строки:
                // на 4 точки вверх, в зазор под именем, и на 4 вниз; строка грехов
                // стоит по середине своей рамки, буквы не сходятся.
                var box = _craftLine.rectTransform;
                if (!_craftKnown) { _craftAt = box.anchoredPosition; _craftSize = box.sizeDelta; _craftKnown = true; }
                box.anchoredPosition = longLine ? _craftAt + new Vector2(0f, 4f) : _craftAt;
                box.sizeDelta = longLine ? _craftSize + new Vector2(0f, 8f) : _craftSize;
            }
            Set(_sinLine, soul != null ? SinsLine(soul) : Loc.T("Душа неизвестна"), Bone);
            Set(_bodyLine, string.IsNullOrEmpty(named) ? BodyLine(who) : ShellLine(who) + " · " + BodyLine(who), Muted);
            Flame(soul);

            var wrapper = who.GetComponent<AOSWarriorWrapper>();
            bool canReviewOrder = wrapper != null && wrapper.LastContext != null &&
                (!who.HasCommand || wrapper.HasCurrentCommandDecision) &&
                wrapper.LastContext.HasCommand && wrapper.LastDecisionBallot != null &&
                wrapper.LastDecisionBallot.Count > 0;
            Set(_voicesTitle,
                Grammar.For(who.Gender, Loc.T("Что тянет его сейчас")) +
                (canReviewOrder ? Loc.T(" · U — Суд решения") : ""), Bone);
            if (wrapper == null || wrapper.LastContext == null)
            {
                Voice(null, Loc.T("Пока молчит"), "", Faint, 22);
                if (who.HasCommand)
                    Order(Loc.T("Приказ отдан — решение ожидается"), "", true);
                else
                    Order(Loc.T("Приказа нет"), "", false);
                return;
            }

            // A newly issued order has not yet been voted on: never reuse an old refusal.
            if (who.HasCommand && !wrapper.HasCurrentCommandDecision)
            {
                Voice(null, Loc.T("Новый приказ"), Loc.T("Ожидаем решения воина"), Faint, 27);
                Order(Loc.T("Приказ отдан — решение ожидается"), "", true);
                return;
            }

            var decision = wrapper.LastDecisionDetail;
            var context = wrapper.LastContext;
            bool ordered = who.Command.IsSet && context.HasCommand;

            // The whisper is an EXTERNAL bargain, not a fourteenth AOS
            // voice and not free loyalty. Show the difference to the player.
            if (ordered && wrapper.LastWhisperCompelled)
            {
                Voice(null, Loc.T("Поддался шёпоту"),
                    Loc.T("Голоса души спорили, но уговор изменил поступок."), Bone, 27);
                Order(Loc.T("Исполняет уговорённый приказ"),
                    Loc.T("Шёпот действует только на этот приказ."), true);
                return;
            }

            // Исполняет приказ — громче всех ваш голос, и он один на панели:
            // строки «Верность кричит» и «Ваш приказ громче» — одна правда дважды.
            if (ordered && AOSDecisionAdvice.Fulfilled(decision, context)
                && decision.Action == ActionType.ObeyCommand)
            {
                // Середина зоны не пустует (разбор кадра 1 октября): крупно —
                // что он делает, тише — что в нём сейчас никто не спорит.
                string doing = PhraseGenerator.Doing(decision.Action);
                Voice(null, string.IsNullOrEmpty(doing) ? "" : char.ToUpper(doing[0]) + doing.Substring(1),
                      Grammar.For(who.Gender, Loc.T("ничто в нём сейчас не спорит с приказом")), Muted, 30);
                Order(Loc.T("Исполняет приказ"),
                      Grammar.For(who.Gender, Loc.T("решил послушаться")), true);
                return;
            }

            // Иногда душа выбирает тот же поступок не из послушания:
            // гневный идёт атаковать сам, исполняя приказ на атаку.
            // Называть это отказом — показывать игроку ложную причину.
            if (ordered && AOSDecisionAdvice.Fulfilled(decision, context))
            {
                var doing = PhraseGenerator.Doing(decision.Action);
                Voice(null, Loc.T("Сам выбрал: ") + doing,
                    PhraseGenerator.Reason(who, context, decision), Bone, 27);
                Order(Loc.T("Решение совпало с приказом"),
                    Loc.T("Его собственное решение совпало с приказом."), true);
                return;
            }

            // Решила особенность — заголовком она, а не голос: строка ниже — её слова (Traits, 26.11).
            if (decision.Weighed && !string.IsNullOrEmpty(decision.DecisiveTrait))
                Voice(null, Loc.F("Особенность: {0}", AOS.Traits.Title(decision.DecisiveTrait, who.Gender)),
                      PhraseGenerator.Reason(who, context, decision),
                      Bone, decision.Hesitated ? 30 : 34);
            else
            {
                string module = Speaker(decision);
                var sin = SinOf(module);

                Voice(sin.HasValue ? SinPalette.Of(sin.Value) : (Color?)null,
                      Loc.F("{0} {1}", VoiceName(module, soul), Loudness(decision)),
                      PhraseGenerator.Reason(who, context, decision),
                      Bone, decision.Hesitated ? 30 : 34);
            }

            if (!ordered)
            {
                Order(Loc.T("Приказа нет"), Grammar.For(who.Gender, Loc.T("Он решает сам")), false);
                return;
            }

            string suggestion = AOSDecisionAdvice.NextShort(decision, context);
            string why = string.IsNullOrEmpty(suggestion)
                ? Grammar.For(who.Gender, Quieter(decision, context))
                : suggestion;
            if (decision.Hesitated)
                Order(Loc.T("Колеблется — приказ не исполнен"), why, true);
            else if (decision.RefusedCommand)
                Order(Loc.T("Отказался от приказа"), why, true);
            else
                Order(Loc.T("Решает самостоятельно"), why, true);
        }

        private static string KinLine(Warrior who)
        {
            var facts = DreamTutorialDirector.KnownKinFor(who.Soul?.PersonId);
            return facts.Count > 0 ? facts[0].Describe() : null;
        }

        // Второй режим той же карточки. Не открывает окно, не добавляет клавишу
        // и не читает RelationshipSystem или родство существ из сцены.
        private Button _relationsTab;
        private Text _relationsTabLabel, _relationsBody;
        private string _relationsPerson;
        private bool _relationshipDiagram;
        private int _relationIndex;
        private Button _diagramToggle, _relationsPrev, _relationsNext;
        private Text _diagramToggleLabel, _diagramSubject, _diagramSource, _relationCount;
        private RectTransform _diagram;
        private const int RelationListPageSize = 2;
        private readonly Button[] _relationNodes = new Button[RelationListPageSize];
        private readonly Text[] _relationNodeNames = new Text[RelationListPageSize];
        private readonly Text[] _relationEdges = new Text[RelationListPageSize];

        private readonly struct RelationReadout
        {
            internal readonly string Other, Label, Evidence, Arrow;
            internal RelationReadout(string other, string label, string evidence, string arrow)
            {
                Other = other;
                Label = label;
                Evidence = evidence;
                Arrow = arrow;
            }
        }

        private void BuildRelationships()
        {
            if (_voicesTitle == null || !(_voicesTitle.transform.parent is RectTransform parent)) return;

            var rt = RelationshipRect("Relations tab", parent, new Vector2(1f, 1f),
                new Vector2(-179f, -209f), new Vector2(148f, 26f));
            var bg = rt.gameObject.AddComponent<Image>();
            bg.color = HandOn;
            bg.sprite = UiStyle.Pill;
            bg.type = Image.Type.Sliced;
            _relationsTab = rt.gameObject.AddComponent<Button>();
            _relationsTab.targetGraphic = bg;
            // Tab/V принадлежат игровому вводу, здесь только кнопка на карточке.
            _relationsTab.navigation = new Navigation { mode = Navigation.Mode.None };
            _relationsTab.onClick.AddListener(ToggleRelationships);

            var label = new GameObject("Label", typeof(RectTransform), typeof(Text));
            var fill = (RectTransform)label.transform;
            fill.SetParent(rt, false);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.offsetMin = new Vector2(6f, 0f);
            fill.offsetMax = new Vector2(-6f, 0f);
            _relationsTabLabel = label.GetComponent<Text>();
            _relationsTabLabel.font = UiStyle.BodyBold;
            _relationsTabLabel.fontSize = 18;
            _relationsTabLabel.alignment = TextAnchor.MiddleCenter;
            _relationsTabLabel.raycastTarget = false;
            _relationsTabLabel.color = Bone;

            var body = RelationshipRect("Known relationships", parent, new Vector2(0f, 1f),
                new Vector2(20f, -54f), new Vector2(560f, 147f));
            _relationsBody = body.gameObject.AddComponent<Text>();
            _relationsBody.font = UiStyle.Body;
            _relationsBody.fontSize = 22;
            _relationsBody.alignment = TextAnchor.UpperLeft;
            _relationsBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            _relationsBody.verticalOverflow = VerticalWrapMode.Truncate;
            _relationsBody.supportRichText = false;
            _relationsBody.raycastTarget = false;
            _relationsBody.color = Bone;
            Shrink(_relationsBody, 17);
            _relationsBody.gameObject.SetActive(false);
            _relationsTab.gameObject.SetActive(false);
            BuildRelationshipDiagram(parent);
            _relationsPrev = RosterButton("Previous relationship", parent, new Vector2(0f, 1f),
                new Vector2(134f, -209f), new Vector2(36f, 26f), () => StepRelationship(-1));
            _relationsNext = RosterButton("Next relationship", parent, new Vector2(0f, 1f),
                new Vector2(236f, -209f), new Vector2(36f, 26f), () => StepRelationship(1));
            _relationsPrev.GetComponentInChildren<Text>().text = "‹";
            _relationsNext.GetComponentInChildren<Text>().text = "›";
            _relationCount = DiagramText("Relationship page", parent,
                new Vector2(173f, -210f), new Vector2(60f, 25f), 16);
            ShowRelationPaging(false);
        }

        private void BuildRelationshipDiagram(RectTransform parent)
        {
            var rt = RelationshipRect("Relationships view switch", parent, new Vector2(0f, 1f),
                new Vector2(20f, -209f), new Vector2(108f, 26f));
            var bg = rt.gameObject.AddComponent<Image>();
            bg.color = HandOn;
            bg.sprite = UiStyle.Pill;
            bg.type = Image.Type.Sliced;
            _diagramToggle = rt.gameObject.AddComponent<Button>();
            _diagramToggle.targetGraphic = bg;
            _diagramToggle.navigation = new Navigation { mode = Navigation.Mode.None };
            _diagramToggleLabel = DiagramText("View", rt, Vector2.zero, new Vector2(108f, 26f), 17);
            _diagramToggle.onClick.AddListener(() =>
            {
                if (_relationsPerson == null || !CanShowRelationships(Current())) return;
                ClearButtonFocus(_diagramToggle);
                _relationshipDiagram = !_relationshipDiagram;
                Refresh();
            });

            _diagram = RelationshipRect("Relationship diagram", parent, new Vector2(0f, 1f),
                new Vector2(20f, -55f), new Vector2(560f, 148f));
            _diagramSubject = DiagramNode("Selected warrior", _diagram, new Vector2(0f, -20f));
            for (int i = 0; i < RelationListPageSize; i++)
            {
                int cell = i;
                float y = -i * 46f;
                _relationNodes[i] = RosterButton("Known other " + i, _diagram, new Vector2(0f, 1f),
                    new Vector2(356f, y), new Vector2(204f, 42f), () => SelectRelationshipNode(cell));
                _relationNodeNames[i] = _relationNodes[i].GetComponentInChildren<Text>();
                _relationEdges[i] = DiagramText("Kind of link " + i, _diagram,
                    new Vector2(204f, y), new Vector2(152f, 42f), 19);
            }
            _diagramSource = DiagramText("Evidence", _diagram, new Vector2(0f, -95f), new Vector2(560f, 53f), 18);
            _diagramSource.alignment = TextAnchor.UpperLeft;
            _diagram.gameObject.SetActive(false);
            _diagramToggle.gameObject.SetActive(false);
        }

        private static Text DiagramNode(string name, RectTransform parent, Vector2 at)
        {
            var rect = RelationshipRect(name, parent, new Vector2(0f, 1f), at, new Vector2(204f, 48f));
            var tile = rect.gameObject.AddComponent<Image>();
            tile.color = HandOn;
            tile.raycastTarget = false;
            return DiagramText("Name", rect, new Vector2(5f, -2f), new Vector2(194f, 44f), 20);
        }

        private static Text DiagramText(string name, RectTransform parent, Vector2 at, Vector2 size, int fontSize)
        {
            var rt = RelationshipRect(name, parent, new Vector2(0f, 1f), at, size);
            var text = rt.gameObject.AddComponent<Text>();
            text.font = UiStyle.Body;
            text.fontSize = fontSize;
            text.color = Bone;
            text.alignment = TextAnchor.MiddleCenter;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.supportRichText = false;
            text.raycastTarget = false;
            Shrink(text, 16);
            return text;
        }

        private static RectTransform RelationshipRect(string name, RectTransform parent,
            Vector2 anchor, Vector2 position, Vector2 size)
        {
            var rt = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            return rt;
        }

        private bool CanShowRelationships(Warrior who)
            => !_rosterOpen && _historyPerson == null && who != null && !(who is SinbinderPlayer) && who.Team == Team.Player && !who.IsDead &&
               !Lords.Active && !string.IsNullOrEmpty(who.Soul?.PersonId) &&
               Picked().Count == 1 && !Modal.Any && Cursor.lockState != CursorLockMode.Locked;

        private void ToggleRelationships()
        {
            var who = Current();
            if (!CanShowRelationships(who)) return;
            ClearButtonFocus(_relationsTab);
            string person = who.Soul.PersonId;
            _relationsPerson = person == _relationsPerson ? null : person;
            Refresh();
        }

        private static void ClearButtonFocus(Button button)
        {
            var events = UnityEngine.EventSystems.EventSystem.current;
            if (events != null && events.currentSelectedGameObject == button.gameObject)
                events.SetSelectedGameObject(null);
        }

        private void StepRelationship(int delta)
        {
            if (_relationsPerson == null || !CanShowRelationships(Current())) return;
            ClearButtonFocus(delta < 0 ? _relationsPrev : _relationsNext);
            _relationIndex = Mathf.Max(0, (_relationIndex / RelationListPageSize + delta) * RelationListPageSize);
            Refresh();
        }

        private void SelectRelationshipNode(int cell)
        {
            if (_relationsPerson == null || !_relationshipDiagram || !CanShowRelationships(Current())) return;
            ClearButtonFocus(_relationNodes[cell]);
            _relationIndex = _relationIndex / RelationListPageSize * RelationListPageSize + cell;
            Refresh();
        }

        private void ShowRelationPaging(bool shown)
        {
            _relationsPrev.gameObject.SetActive(shown);
            _relationsNext.gameObject.SetActive(shown);
            _relationCount.gameObject.SetActive(shown);
        }

        private static System.Collections.Generic.List<RelationReadout> KnownRelationships(string person)
        {
            var result = new System.Collections.Generic.List<RelationReadout>();
            foreach (var fact in DreamTutorialDirector.KnownKinFor(person))
                result.Add(new RelationReadout(Loc.Name(fact.Name), Loc.T("Родство"),
                    fact.Describe() + "\n" + Loc.T("Источник: сообщение о поднятии стража у печатей."), "────"));
            if (DreamTutorialDirector.Instance != null) return result;

            foreach (var rescue in KnownRescueRelations.For(person))
            {
                bool outgoing = rescue.GuardId == person;
                result.Add(new RelationReadout(Loc.Name(outgoing ? rescue.ProtectedName : rescue.GuardName),
                    Loc.T("Защита"), KnownRescueRelations.PublishedLine(rescue.GuardName, rescue.ProtectedName)
                    + "\n" + KnownRescueRelations.Source(rescue.Sortie, Sorties.Count),
                    outgoing ? "→" : "←"));
            }
            return result;
        }

        private void RefreshRelationships(Warrior who)
        {
            if (_relationsTab == null) return;
            bool available = CanShowRelationships(who);
            if (!available || _relationsPerson != who.Soul.PersonId) _relationsPerson = null;
            bool open = _relationsPerson != null;
            _relationsTab.gameObject.SetActive(available);
            _relationsBody.gameObject.SetActive(open);
            if (!open)
            {
                _relationshipDiagram = false;
                _relationIndex = 0;
                _diagram.gameObject.SetActive(false);
                _diagramToggle.gameObject.SetActive(false);
                ShowRelationPaging(false);
            }

            if (available)
                _relationsTabLabel.text = open ? Loc.T("Обзор") : Loc.T("Отношения");
            if (!open) return;

            foreach (var g in new Graphic[] { _voiceDot, _voiceLine, _reasonLine,
                _orderPlate, _orderLine, _orderWhy, _groupLine })
                if (g != null) g.gameObject.SetActive(false);
            Set(_voicesTitle, Loc.T("Известные отношения"), Bone);
            var facts = KnownRelationships(who.Soul.PersonId);
            bool diagramAvailable = facts.Count > 0;
            _diagramToggle.gameObject.SetActive(diagramAvailable);
            _relationshipDiagram &= diagramAvailable;
            _diagram.gameObject.SetActive(_relationshipDiagram);
            if (diagramAvailable) _diagramToggleLabel.text = _relationshipDiagram
                ? Loc.T("Список связей") : Loc.T("Схема связей");
            int step = RelationListPageSize;
            int pages = Mathf.Max(1, (facts.Count + step - 1) / step);
            int page = Mathf.Clamp(_relationIndex / step, 0, pages - 1);
            _relationIndex = Mathf.Clamp(_relationIndex, 0, Mathf.Max(0, facts.Count - 1));
            ShowRelationPaging(pages > 1);
            _relationsPrev.interactable = page > 0;
            _relationsNext.interactable = page + 1 < pages;
            _relationCount.text = $"{page + 1}/{pages}";

            if (_relationshipDiagram)
            {
                var fact = facts[_relationIndex];
                _diagramSubject.text = Loc.Name(who.ShownName);
                for (int i = 0; i < RelationListPageSize; i++)
                {
                    int index = page * step + i;
                    bool shown = index < facts.Count;
                    _relationNodes[i].gameObject.SetActive(shown);
                    _relationEdges[i].gameObject.SetActive(shown);
                    if (!shown) continue;
                    var edge = facts[index];
                    _relationNodeNames[i].text = edge.Other;
                    _relationNodeNames[i].color = index == _relationIndex ? Bone : Muted;
                    _relationEdges[i].text = edge.Label + " " + edge.Arrow;
                }
                _diagramSource.text = fact.Evidence;
                _relationsBody.gameObject.SetActive(false);
                return;
            }
            if (facts.Count == 0)
            {
                _relationsBody.text = Loc.T("Подтверждённых сведений об отношениях пока нет.");
                return;
            }

            var lines = new System.Text.StringBuilder();
            for (int i = page * step; i < Mathf.Min((page + 1) * step, facts.Count); i++)
            {
                if (lines.Length != 0) lines.Append("\n\n");
                lines.Append(facts[i].Evidence);
            }
            _relationsBody.text = lines.ToString();
        }

        /// <summary>Тело строчными: «зомби», «скелет».</summary>
        private static string ShellLine(Warrior who)
            => Crypt.CryptHands.ShellName(who.Shell).ToLowerInvariant();

        /// <summary>
        /// Два самых громких спектра словами: «Жадность жжёт, Уныние тлеет».
        /// Ниже нуля — добродетель, своим именем: щедрость — это жадность
        /// со знаком минус, а не отсутствие жадности.
        /// </summary>
        /// <summary>«Глуховат, Не бросит своих» — особенности души по именам.</summary>
        private static string TraitNames(Warrior who)
        {
            var perks = who?.Soul?.Memory?.NarrativePerks;
            if (perks == null) return "";
            var names = new System.Collections.Generic.List<string>();
            foreach (var p in perks)
                if (AOS.Traits.Find(p.PerkName) != null) names.Add(AOS.Traits.Title(p.PerkName, who.Gender));
            return string.Join(", ", names);
        }

        private static string SinsLine(SoulData soul)
        {
            SoulJarGlow.Read(soul, out var loudest, out var next, out _, out _);

            string first = Spectrum(soul, loudest);
            if (next == loudest || Mathf.Abs(soul.Get(next)) < 10f) return first;
            return Loc.F("{0}, {1}", first, Spectrum(soul, next));
        }

        private static string Spectrum(SoulData soul, SinType sin)
        {
            float v = soul.Get(sin);
            string name = v < 0f ? SoulData.GetVirtueName(sin) : SoulData.GetSinName(sin);
            float a = Mathf.Abs(v);

            if (a >= 60f) return Loc.F("{0} жжёт", name);
            if (a >= 25f) return Loc.F("{0} тлеет", name);
            return Loc.F("{0} дремлет", name);
        }

        /// <summary>Тело словом. Цифры здоровья нет и здесь.</summary>
        private static string BodyLine(Warrior who)
        {
            float max = who.MaxHP;
            float share = max > 0f ? who.HP / max : 1f;

            if (share >= 0.95f) return Loc.T("Тело: цело");
            if (share >= 0.6f) return Loc.T("Тело: задето");
            if (share >= 0.3f) return Loc.T("Тело: ранено");
            return Loc.T("Тело: едва держится");
        }

        /// <summary>Огонь души: внутри громкий спектр, снаружи второй.</summary>
        private void Flame(SoulData soul)
        {
            if (_flameOuter == null || _flameInner == null) return;

            if (_jar != null)
            {
                _jar.Show(soul);
                _flameOuter.color = _flameInner.color = new Color(0f, 0f, 0f, 0f);
                return;
            }

            if (soul == null)
            {
                _flameOuter.color = Faint;
                _flameInner.color = new Color(0f, 0f, 0f, 0f);
                return;
            }

            SoulJarGlow.Read(soul, out var loudest, out var next, out _, out bool virtue);

            // В покое огонь тлеет (§1, п. 1–2): яркость — расход, и панель,
            // которая видна весь бой, гореть в полную силу не должна.
            _flameInner.color = Dim(SoulJarGlow.Tone(loudest, virtue));
            _flameOuter.color = Dim(SinPalette.Of(next)) * new Color(1f, 1f, 1f, 0.85f);
        }

        private static Color Dim(Color c) => new Color(c.r * 0.72f, c.g * 0.72f, c.b * 0.72f, 1f);

        // ---------- Греховод ----------

        /// <summary>
        /// Греховод: пустая капля без цвета греха — своей души у него в этом
        /// смысле нет, он не голосует. Сума и кошель вместо голосов — следующий шаг.
        /// </summary>
        private void ShowSinbinder(Warrior who)
        {
            _nameLine.text = Loc.T("Греховод");
            Set(_craftLine, Loc.T("это вы: слушается всегда"), Muted);
            Set(_sinLine, "", Bone);
            Set(_bodyLine, BodyLine(who), Muted);

            // Пустая банка: своей души он не носит. Каплю гасим и здесь — иначе она
            // оставалась белой поверх банки (скриншот автора, склеп, 26.10).
            if (_jar != null)
            {
                _jar.Show(null);
                if (_flameOuter != null) _flameOuter.color = new Color(0f, 0f, 0f, 0f);
                if (_flameInner != null) _flameInner.color = new Color(0f, 0f, 0f, 0f);
            }
            else
            {
                if (_flameOuter != null) _flameOuter.color = Faint;
                if (_flameInner != null) _flameInner.color = new Color(0.10f, 0.08f, 0.07f, 1f);
            }

            // The bag and the soul held in the player's hands are different
            // containers. Show the held soul separately; never count it twice.
            Set(_voicesTitle, Loc.F("Сума: {0} из {1} банок занято · кошель",
                ArmyOverviewReadout.FilledJars(), Satchel.Jars), Bone);

            if (_satchelText != null)
            {
                var lines = new System.Text.StringBuilder();
                for (int i = 0; i < Satchel.Jars; i++)
                {
                    if (lines.Length > 0) lines.Append('\n');
                    lines.Append(i == Satchel.Selected ? "▸ " : "   ").Append(Satchel.Describe(i));
                }
                _satchelText.text = lines.Length > 0 ? lines.ToString() : Loc.T("Банок при себе нет");
                _satchelText.color = Bone;
            }

            if (_purseText != null)
            {
                var purse = Inventory.PlayerInventory.Instance;
                _purseText.text = purse != null
                    ? Loc.F("Кошель: {0}\n\nR — в руку и обратно\nJ — следующая банка", purse.Gold)
                    : Loc.T("R — в руку и обратно\nJ — следующая банка");
                if (Crypt.CryptHands.HasSoul)
                    _purseText.text = Loc.T("Душа в руке") + "\n" + _purseText.text;
                _purseText.color = Muted;
            }
        }

        // ---------- голоса ----------

        private void Voice(Color? dot, string line, string reason, Color color, int size)
        {
            if (_voiceDot != null)
            {
                _voiceDot.enabled = dot.HasValue;
                if (dot.HasValue) _voiceDot.color = Dim(dot.Value);
            }

            _voiceLine.text = line;
            _voiceLine.color = color;
            _voiceLine.fontSize = size;
            // Одной строкой, ужимаясь: «Уныние говорит чуть громче прочих» кеглем 34 уходила
            // в две строки и ложилась на заголовок и на причину (кадр сна, w0711zd).
            _voiceLine.horizontalOverflow = HorizontalWrapMode.Wrap;
            _voiceLine.verticalOverflow = VerticalWrapMode.Truncate;
            _voiceLine.resizeTextForBestFit = true;
            _voiceLine.resizeTextMinSize = 20;
            _voiceLine.resizeTextMaxSize = size;
            Set(_reasonLine, reason, Muted);
        }

        private void Order(string line, string why, bool plate)
        {
            _orderLine.text = line;
            _orderLine.color = plate ? Bone : Faint;
            Set(_orderWhy, why, plate ? Bone : Faint);
            if (_orderPlate != null) _orderPlate.enabled = plate;
        }

        private static void Set(Text text, string value, Color color)
        {
            if (text == null) return;
            text.text = value ?? "";
            text.color = color;
        }

        /// <summary>
        /// Громкость словом. Уверенность — разрыв в долях от громкости
        /// победителя (<see cref="Decision.Confidence"/>), а не голые очки:
        /// в тихом лагере и в гуще боя те же очки значат разное.
        /// </summary>
        private static string Loudness(Decision d)
        {
            if (d.Hesitated) return Loc.T("звучит почти вровень с другим");
            if (d.Confidence >= 0.5f) return Loc.T("кричит");
            if (d.Confidence >= 0.2f) return Loc.T("говорит громко");
            return Loc.T("говорит чуть громче прочих");
        }

        /// <summary>
        /// Почему приказ тише — так, чтобы было видно, чем помочь.
        /// Взвешено «от противного» (<see cref="Counterfactual"/>) — решающая
        /// причина; нет — по положению: даль и долг игрок исправит сам.
        /// </summary>
        private static string Quieter(Decision d, DecisionContext c)
        {
            var f = d.Weighed ? d.Decisive : Counterfactual.Factor.None;

            // A completed counterfactual with no decisive factor is not evidence
            // that distance or debt caused this verdict. Only use context as a
            // fallback when no counterfactual weighing was performed.
            if (!d.Weighed && f == Counterfactual.Factor.None)
            {
                if (c.CommandVolume < 0.75f) f = Counterfactual.Factor.Distance;
                else if (c.UnpaidMissions > 0) f = Counterfactual.Factor.Debt;
            }

            switch (f)
            {
                case Counterfactual.Factor.Distance:     return Loc.T("вы далеко: подойдите ближе");
                case Counterfactual.Factor.Debt:         return Loc.T("не верит вам: отдайте долг");
                case Counterfactual.Factor.Pocket:       return Loc.T("ему есть что терять");
                case Counterfactual.Factor.Temptation:   return Loc.T("вещь в руках тянет его в другую сторону");
                case Counterfactual.Factor.Loot:         return Loc.T("добыча лежит слишком близко");
                case Counterfactual.Factor.Patrol:       return Loc.T("приказ ему скучен");
                case Counterfactual.Factor.AllyInDanger: return Loc.T("свой в беде");
                case Counterfactual.Factor.Wounds:       return Loc.T("он ранен");
                case Counterfactual.Factor.Surrounded:   return Loc.T("его обступили");
                case Counterfactual.Factor.Murderer:     return Loc.T("его убийцы на виду");
                case Counterfactual.Factor.Fatigue:
                    // Те же ступени, что у причины в журнале (Counterfactual.Reason).
                    if (c.IsExhausted) return Loc.T("выдохся");
                    return c.Fatigue > 0.5f ? Loc.T("силы на исходе") : Loc.T("устал");
                default:                                 return Loc.T("тише, чем его душа");
            }
        }

        /// <summary>
        /// Чей голос назвать — тот, чьи слова стоят строкой ниже
        /// (<see cref="PhraseGenerator.Reason"/>): одно решение — одни слова.
        ///
        /// Громче всех за поступок голосует <see cref="Decision.TopModule"/> —
        /// за «остаться на месте» это обычно уныние. Но приказ проиграл не ему,
        /// а причине «от противного» (<see cref="Counterfactual"/>), и строка
        /// ниже — её. В кадре прогона 2 октября так и вышло: «Уныние говорит
        /// громко — ему не платили третью вылазку подряд». Поэтому: решил голос
        /// души — он; решила причина — голос, которому она принадлежит
        /// (долг, карман, добыча, вещь — жадность; усталость, скучный обход —
        /// уныние; раны, обступили — страх; свой в беде — совесть); даль —
        /// тот, кто её слышит, то есть громкий.
        /// </summary>
        private static string Speaker(Decision d)
        {
            if (!d.Weighed) return d.TopModule;
            if (!string.IsNullOrEmpty(d.DecisiveVoice)) return d.DecisiveVoice;

            switch (d.Decisive)
            {
                case Counterfactual.Factor.Debt:
                case Counterfactual.Factor.Pocket:
                case Counterfactual.Factor.Loot:
                case Counterfactual.Factor.Temptation:   return "Greed";
                case Counterfactual.Factor.Fatigue:
                case Counterfactual.Factor.Patrol:       return "Sloth";
                case Counterfactual.Factor.Wounds:
                case Counterfactual.Factor.Surrounded:   return "Fear";
                case Counterfactual.Factor.AllyInDanger: return "Morality";
                case Counterfactual.Factor.Murderer:     return "Memory";
                default:                                 return d.TopModule;
            }
        }

        /// <summary>Шкала, которой голосует модуль греха. Не грех — пусто.</summary>
        private static SinType? SinOf(string module)
        {
            switch (module)
            {
                case "Greed":    return SinType.Greed;
                case "Pride":    return SinType.Pride;
                case "Wrath":    return SinType.Wrath;
                case "Patience": return SinType.Wrath;
                case "Envy":     return SinType.Envy;
                case "Lust":     return SinType.Lust;
                case "Gluttony": return SinType.Gluttony;
                case "Sloth":    return SinType.Sloth;
                default:         return null;
            }
        }

        /// <summary>
        /// Имя голоса. У греха — имя той половины шкалы, что голосовала:
        /// у щедрого голосует не «Жадность», а щедрость.
        /// </summary>
        public static string VoiceName(string module, SoulData soul)
        {
            var sin = SinOf(module);
            if (sin.HasValue)
            {
                bool virtue = module == "Patience" || (soul != null && soul.Get(sin.Value) < 0f);
                // Добрая сторона гнева — «Кротость», а не «Терпение»: Терпение — свой голос,
                // и у доброй души за кафедрой сидели два «Терпения» (суд по делу, 06.11).
                if (virtue && module == "Wrath") return Loc.T("Кротость");
                return virtue ? SoulData.GetVirtueName(sin.Value) : SoulData.GetSinName(sin.Value);
            }

            switch (module)
            {
                case "Fear":     return Loc.T("Страх");
                case "Memory":   return Loc.T("Память");
                case "Loyalty":  return Loc.T("Верность");
                case "Morality": return Loc.T("Совесть");
                case "Virtue":   return Loc.T("Добродетель");
                default:         return Loc.T("Его душа");
            }
        }
    }
}
