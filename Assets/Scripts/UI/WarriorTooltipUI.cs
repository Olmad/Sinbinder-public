// Assets/Scripts/UI/WarriorTooltipUI.cs
// Перевод: текст через Loc
using UnityEngine;
using UnityEngine.UI;
using Sinbinder.AOS;
using Sinbinder.Gameplay;

namespace Sinbinder.UI
{
    /// <summary>
    /// Вторая ступень прозрачности: наведи мышь — узнай почему.
    ///
    /// Значок над головой говорит ЧТО. Здесь говорится ПОЧЕМУ, словами
    /// и без единой цифры. Ни очков, ни весов, ни процентов: только факты
    /// о воине и о том, что было вокруг.
    ///
    /// Настройка в сцене: повесить на Canvas, задать _panel (RectTransform
    /// панели), _text и _frame (Image рамки — красится в цвет греха).
    /// </summary>
    public class WarriorTooltipUI : MonoBehaviour
    {
        [SerializeField] private RectTransform _panel;
        [SerializeField] private Text _text;
        [SerializeField] private Image _frame;
        [SerializeField] private LayerMask _unitLayer = ~0;
        [SerializeField] private Vector2 _offset = new Vector2(18f, -18f);

        private Camera _cam;
        private Outline _edge;
        private Warrior _shown;
        private float _nextRefresh;
        private float _hoverStarted;
        private bool _details;
        // The tooltip may be resized by viewport fitting; keep the prefab's
        // own scale so repeated hovers and resolution changes never compound it.
        private Vector3 _nativePanelScale;


        /// <summary>
        /// Над кем подсказка сейчас. Урок отказа (<see cref="Lesson"/>) ждёт,
        /// пока её прочтут над отказавшим.
        /// </summary>
        public static Warrior Hovered { get; private set; }

        /// <summary>
        /// Прогон лагеря (пакетный режим, мыши нет): «навести» подсказку на этого воина,
        /// чтобы снять её кадром. В игре всегда пусто.
        /// </summary>
        public static Warrior Pinned;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Rearm() { Hovered = null; Pinned = null; }

        /// <summary>Где «мышь»: у прогона — у груди воина, в игре — сама мышь.</summary>
        private Vector2 Pointer()
        {
            if (Pinned == null || Pinned.IsDead || _cam == null) return Input.mousePosition;
            Vector3 p = _cam.WorldToScreenPoint(Pinned.transform.position + Vector3.up * 1.2f);
            // A pinned warrior behind the active camera has no meaningful
            // on-screen anchor. Avoid pinning the note to a mirrored projection.
            if (p.z <= 0f) return Input.mousePosition;
            return new Vector2(p.x, p.y);
        }

        void Awake()
        {
            _cam = Camera.main;
            if (_panel != null) _nativePanelScale = _panel.localScale;
            Hide();
        }

        void OnDisable() => Hide();

        void Update()
        {
            // A modal window owns the screen: never show a world tooltip above it.
            // Hide also clears Hovered, so tutorial reading cannot advance unseen.
            if (Modal.Any) { Hide(); return; }

            if (_cam == null) _cam = Camera.main;
            if (_cam == null) { Hide(); return; }

            // The selected-unit strip owns its screen area. Do not raycast
            // through it and mistake a warrior underneath for a hover/read.
            // Keep scripted pinned captures independent of the mouse position.
            if ((Pinned == null || Pinned.IsDead) && SelectedUnitPanelUI.Covers(Input.mousePosition))
            { Hide(); return; }

            // Трон и дверь склепа (автор, 27.10: «нельзя посмотреть трон на количество здоровья,
            // то же самое с дверью склепа»): прочность — при любой ступени прозрачности: это вещь,
            // а не чьи-то мысли.
            // Scripted diagnostic capture must remain anchored to its warrior,
            // even when the physical mouse happens to hover a sturdy object.
            // Normal gameplay still gives sturdy objects first priority.
            if (Pinned == null || Pinned.IsDead)
            {
                var sturdy = SturdyUnderCursor();
                if (sturdy != null) { ShowSturdy(sturdy); return; }
            }

            // Вторая ступень прозрачности. Игрок, выбравший только значки,
            // причин не спрашивает — и подсказка ему не мешает.
            bool tutorialNeedsAttitude = TugTutorial.Instance != null && TugTutorial.Instance.Step == 1;
            if (!Core.Transparency.Shows(Core.Clarity.Tooltips) && !tutorialNeedsAttitude)
            {
                Hide();
                return;
            }

            var warrior = Pinned != null && !Pinned.IsDead ? Pinned : WarriorUnderCursor();
            if (warrior == null) { Hide(); return; }

            // При подарке или приказе отношение меняется, даже если мышь не сдвинулась.
            // Не перерисовываем сложное объяснение каждый кадр: достаточно 3 раз в секунду.
            bool changed = warrior != _shown;
            if (changed) _hoverStarted = Time.unscaledTime;
            bool details = TooltipViewportFit.ShowDetails(Time.unscaledTime - _hoverStarted,
                Pinned == warrior || tutorialNeedsAttitude || Lesson.Holding ||
                DreamTutorialDirector.Instance != null || warrior.Team != Team.Player);
            if (changed || details != _details || Time.unscaledTime >= _nextRefresh)
            {
                _shown = warrior;
                _details = details;
                Refresh(warrior);
                _nextRefresh = Time.unscaledTime + 0.35f;
            }
            // Подсказку можно считать прочитанной лишь когда панель действительно видна.
            Hovered = _panel != null && _panel.gameObject.activeInHierarchy &&
                      _text != null && _text.gameObject.activeInHierarchy &&
                      !string.IsNullOrWhiteSpace(_text.text) ? _shown : null;

            PlaceNearPointer();
        }

        /// <summary>
        /// The hover note used to disappear beyond the screen edge near the
        /// right and bottom borders. Clamp the same overlay-space position,
        /// respecting the prefab's pivot and actual canvas scaling.
        /// </summary>
        private void PlaceNearPointer(bool actualMouse = false)
        {
            if (_panel == null) return;
            // Object tooltips must follow the hovered object, not a pinned warrior.
            Vector2 pointer = actualMouse ? (Vector2)Input.mousePosition : Pointer();
            Vector2 at = pointer + _offset;
            Vector2 size = _panel.rect.size;
            Vector3 scale = _panel.lossyScale;
            const float margin = 12f;

            // Bounds clamping alone cannot show a panel taller than the screen.
            // Measure at its ORIGINAL scale, not last frame's shrunken scale,
            // so mouse movement, text refreshes and resolution changes recover
            // the correct size without endlessly shrinking the tooltip.
            float width = size.x * Mathf.Abs(scale.x) *
                (Mathf.Abs(_nativePanelScale.x) / Mathf.Max(0.0001f, Mathf.Abs(_panel.localScale.x)));
            float height = size.y * Mathf.Abs(scale.y) *
                (Mathf.Abs(_nativePanelScale.y) / Mathf.Max(0.0001f, Mathf.Abs(_panel.localScale.y)));
            float fit = TooltipViewportFit.Scale(width, height, Screen.width, Screen.height, margin);
            _panel.localScale = new Vector3(_nativePanelScale.x * fit,
                                            _nativePanelScale.y * fit, _nativePanelScale.z);
            width *= fit;
            height *= fit;
            float left = width * _panel.pivot.x;
            float right = width * (1f - _panel.pivot.x);
            float bottom = height * _panel.pivot.y;
            float top = height * (1f - _panel.pivot.y);

            // When there is room on the opposite side, flip instead of
            // clamping the tooltip directly over the hovered unit/cursor.
            // Keep the original offsets and panel pivot in screen pixels.
            if (at.x + right + margin > Screen.width &&
                pointer.x - Mathf.Abs(_offset.x) - width - margin >= 0f)
                at.x = pointer.x - Mathf.Abs(_offset.x) - right;
            if (at.y - bottom - margin < 0f &&
                pointer.y + Mathf.Abs(_offset.y) + height + margin <= Screen.height)
                at.y = pointer.y + Mathf.Abs(_offset.y) + bottom;

            at.x = Mathf.Clamp(at.x, left + margin,
                Mathf.Max(left + margin, Screen.width - right - margin));
            at.y = Mathf.Clamp(at.y, bottom + margin,
                Mathf.Max(bottom + margin, Screen.height - top - margin));
            _panel.position = new Vector3(at.x, at.y, _panel.position.z);
        }

        private Warrior WarriorUnderCursor()
        {
            Ray ray = _cam.ScreenPointToRay(Input.mousePosition);
            if (!Physics.Raycast(ray, out RaycastHit hit, 200f, _unitLayer)) return null;

            var warrior = hit.collider.GetComponentInParent<Warrior>();
            if (warrior == null || warrior.IsDead) return null;

            // Описание — тому, кто рядом с Греховодом (автор, 26.10: «ограничить дальность
            // показа описания воинов при наведении мыши»): о чём думает воин за полкарты,
            // Греховоду не слышно.
            if (Gameplay.SinbinderPlayer.Exists && !(warrior is Gameplay.SinbinderPlayer)
                && Gameplay.CampFocus.GroundDistance(Gameplay.SinbinderPlayer.Where, warrior.transform.position) > Reach)
                return null;
            return warrior;
        }

        /// <summary>Дальше этого от Греховода описание воина не показывается, метров.</summary>
        private const float Reach = 10f;

        private Sturdy SturdyUnderCursor()
        {
            Ray ray = _cam.ScreenPointToRay(Input.mousePosition);
            if (!Physics.Raycast(ray, out RaycastHit hit, 400f, _unitLayer)) return null;
            return hit.collider.GetComponentInParent<Sturdy>();
        }

        /// <summary>Подпись вещи склепа: имя, чья и прочность; рамка — золотом своя, серым чужая.</summary>
        private void ShowSturdy(Sturdy sturdy)
        {
            _shown = null;
            Hovered = null;
            if (_text != null) _text.text = sturdy.Describe();
            Tint(sturdy.Mine ? new Color(0.85f, 0.70f, 0.35f) : new Color(0.55f, 0.55f, 0.58f));
            if (_panel == null) return;
            _panel.gameObject.SetActive(true);
            PlaceNearPointer(actualMouse: true);
        }

        private void Refresh(Warrior warrior)
        {
            var wrapper = warrior.GetComponent<AOSWarriorWrapper>();
            // New command, old AOS context: don't attribute the old verdict to it.
            bool waitingForCommand = warrior.HasCommand &&
                (wrapper == null || !wrapper.HasCurrentCommandDecision);
            bool hasDecision = wrapper != null && wrapper.LastContext != null;
            bool isNeutralInMatch = warrior.Team == Team.Neutral && Lords.Active;
            bool blocked = wrapper != null && wrapper.OrderBlocked;
            bool endedOrder = OrderIntegrity.IsEndedOrderVote(warrior.HasCommand,
                hasDecision && wrapper.LastContext.HasCommand);
            // У только появившегося ничьего ещё нет решения ИИ, но отношение к нему уже есть.
            // Без этой ветки подсказка не появлялась и второй урок мог стать непроходимым.
            if (!hasDecision && !isNeutralInMatch && !waitingForCommand && !blocked) { Hide(); return; }

            if (_text != null)
            {
                // Explain what the thirteen voices genuinely voted for.
                // If the warrior was persuaded, tell the player separately
                // that the external whisper changed what actually happened.
                var actualVote = hasDecision && wrapper.LastWhisperCompelled
                    ? wrapper.NaturalDecisionDetail : hasDecision ? wrapper.LastDecisionDetail : default;
                _text.text = blocked ? Core.Loc.T("Нет прохода. Воин принял приказ, но не может добраться.")
                    : waitingForCommand
                    ? Core.Loc.T("Новый приказ отдан. Ожидаем решения воина.")
                    : endedOrder
                    ? Core.Loc.T("Приказ завершён или снят. Ожидаем самостоятельного решения.")
                    : hasDecision
                        ? Core.Loc.T("Решение души (не итог действия):") + "\n" +
                          PhraseGenerator.Explain(warrior, wrapper.LastContext, actualVote)
                        : string.Empty;
                // Весы — языком суда из сна: кто за приказ, кто против, цветами голосов (63-TEACHING, п. 4).
                if (hasDecision && !waitingForCommand && !blocked && !endedOrder)
                {
                    // A context alone is not a complete visual cache key: hovering
                    // another warrior (or compelling this verdict) must not reuse
                    // the previous warrior's displayed voice balance.
                    // The verdict may change while the context object and warrior stay
                    // the same. Refresh from the current vote, not a stale UI cache.
                    // Refresh() already runs at most once per 0.35 seconds.
                    if (_details)
                    {
                        string scales = SoulCourt.ScalesLine(warrior, actualVote, wrapper.LastContext,
                            originalVotes: wrapper.LastDecisionBallot);
                        if (!string.IsNullOrEmpty(scales)) _text.text += "\n" + scales;
                    }
                    if (_details && warrior.Team == Team.Player)
                    {
                        string traits = TraitWitnessLine(warrior, wrapper.LastTraitContributions, actualVote, wrapper.LastContext.HasCommand);
                        if (!string.IsNullOrEmpty(traits)) _text.text += "\n" + traits;
                        string memoryVote = MemoryVoteLine(wrapper.LastDecisionBallot, actualVote, wrapper.LastContext.HasCommand);
                        if (!string.IsNullOrEmpty(memoryVote)) _text.text += "\n" + memoryVote;
                    }
                    if (wrapper.LastWhisperCompelled)
                        _text.text += "\n" + Core.Loc.T(
                            "Поддался шёпоту: выбрано подчинение вопреки голосованию души.");

                    // После отказа игроку нужен следующий осмысленный шаг,
                    // а не ещё один процент послушания. Весь текст исходит
                    // из Counterfactual и положения, не гарантирует результата.
                    if (warrior.HasCommand &&
                        (wrapper.LastDecisionDetail.RefusedCommand || wrapper.LastDecisionDetail.Hesitated))
                    {
                        string advice = AOSDecisionAdvice.Next(wrapper.LastDecisionDetail, wrapper.LastContext);
                        if (!string.IsNullOrEmpty(advice))
                            _text.text += "\n" + Core.Loc.T("Можно попробовать: ") + advice;
                    }
                    else if (warrior.HasCommand &&
                             AOSDecisionAdvice.Fulfilled(wrapper.LastDecisionDetail, wrapper.LastContext) &&
                             wrapper.LastDecisionDetail.Action != ActionType.ObeyCommand)
                    {
                        _text.text += "\n" + Core.Loc.T("Решение совпало с приказом по собственной воле.");
                    }
                }
                string orderEnd = wrapper != null ? OrderEndWord(wrapper.LastOrderEnd) : "";
                if (!string.IsNullOrEmpty(orderEnd) && !(blocked && wrapper.LastOrderEnd == OrderEnd.NoPassage))
                    _text.text += "\n" + orderEnd;
                // The attempt belongs to the current vote only; the last factual
                // effect is separately labelled and can predate that vote.
                if (warrior.Team == Team.Player && wrapper != null)
                {
                    if (hasDecision && !waitingForCommand && !blocked && !endedOrder)
                    {
                        string attempt = AttemptWord(wrapper.LatestAttempt);
                        if (!string.IsNullOrEmpty(attempt))
                            _text.text += "\n" + Core.Loc.F("Последняя попытка: {0}.", attempt);
                    }
                    string effect = EffectWord(wrapper.LastObservedEffect);
                    bool current = hasDecision && !waitingForCommand && !blocked && !endedOrder &&
                        wrapper.EffectMatchesLatestVote;
                    if (!string.IsNullOrEmpty(effect) && (_details || current))
                    {
                        string line = current ? Core.Loc.F("Результат этого решения: {0}.", effect)
                            : wrapper.HasObservedEffectOrigin
                                ? Core.Loc.F("Результат прошлого решения: {0}.", effect)
                                : Core.Loc.F("Последний подтверждённый результат: {0}.", effect);
                        _text.text += "\n" + line;
                    }
                }
                if (_details && warrior.Team == Team.Player && !FogOfWar.Hides(warrior))
                {
                    string memory = Dialogue.TalkLines.KnownSocialMemory(warrior, includeRelationship: true);
                    if (!string.IsNullOrEmpty(memory)) _text.text += "\n" + Core.Loc.F("Память: {0}", memory);
                }
                // После суда тот же язык работает на поле боя: герой может
                // увидеть, какое искушение принёс конкретный предмет, не
                // возвращаясь в полный суд и не открывая панель снаряжения.
                int shownTemptations = 0;
                if (_details) foreach (var item in warrior.Carried)
                {
                    if (item == null || Mathf.Approximately(item.TemptationValue, 0f)) continue;
                    string effect = SquadGear.Effect(item);
                    _text.text += "\n" + Core.Loc.F("{0}: {1}", Core.Loc.Name(item.Name), effect);
                    if (++shownTemptations >= 2) break;
                }
                if (!_details && warrior.Team == Team.Player)
                    _text.text += "\n" + Core.Loc.T("Задержите курсор — подробнее о душе.");
                if (isNeutralInMatch)
                    _text.text = Favor.Attitude(warrior) +
                        (hasDecision || waitingForCommand || blocked ? "\n" + _text.text : string.Empty);
                // Титулованный или легенда — дар словами (Gift).
                if (Lords.Active && warrior.TryGetComponent<Gift>(out var gift))
                {
                    var giftLine = Core.Loc.F("Дар: {0}.", gift.What);
                    // В уроке подсказка отношения должна оставаться первой строкой.
                    _text.text = isNeutralInMatch ? _text.text + "\n" + giftLine : giftLine + "\n" + _text.text;
                }
            }

            // Never carry the previous warrior's sin colour into a tooltip
            // for a warrior whose soul has not been revealed or assigned.
            Tint(warrior.Soul != null
                ? SinColor(warrior.Soul.Sin)
                : new Color(0.55f, 0.55f, 0.58f));

            if (_panel != null) _panel.gameObject.SetActive(true);
        }

        /// <summary>
        /// Фон — тёмный, цвет — рамкой. До 06.11 цвет греха красил весь фон подсказки:
        /// на жёлтом Уныния белый текст и цветные имена голосов в строке весов не читались
        /// (кадр лагеря 06.11). Теперь фон лишь чуть тронут этим цветом.
        /// </summary>
        private static string TraitWitnessLine(Warrior who,
            System.Collections.Generic.IReadOnlyList<TraitContribution> witness, Decision natural, bool hasOrder)
        {
            if (!Traits.TryStrongestContribution(witness, natural.TopContender, natural.RunnerUp,
                hasOrder, out var best)) return "";
            return Core.Loc.F(best.Delta > 0f
                    ? "Вклад особенности {0}: усиливает выбор «{1}»."
                    : "Вклад особенности {0}: ослабляет выбор «{1}».",
                Traits.Title(best.Name, who.Gender), PhraseGenerator.Doing(best.Action));
        }

        // Separate the actual Memory judge's vote from the remembered
        // story below. A strong remembered event need not be the cause.
        private static string MemoryVoteLine(System.Collections.Generic.IReadOnlyList<Vote> ballot,
            Decision natural, bool hasOrder)
        {
            if (ballot == null) return "";
            Vote best = default;
            float strength = 0f;
            foreach (var vote in ballot)
            {
                if (vote.Module != "Memory" ||
                    (vote.Action != natural.TopContender && vote.Action != natural.RunnerUp &&
                    !(hasOrder && vote.Action == ActionType.ObeyCommand))) continue;
                float magnitude = Mathf.Abs(vote.Voice);
                if (float.IsNaN(magnitude) || float.IsInfinity(magnitude) || magnitude <= strength) continue;
                best = vote;
                strength = magnitude;
            }
            if (strength <= 0f) return "";
            return Core.Loc.F(best.Voice > 0f
                ? "Голос Памяти: за выбор «{0}»."
                : "Голос Памяти: против выбора «{0}».", PhraseGenerator.Doing(best.Action));
        }

        internal static string OrderEndWord(OrderEnd end)
        {
            switch (end)
            {
                case OrderEnd.ReachedPoint: return Core.Loc.T("Приказ завершён: точка достигнута.");
                case OrderEnd.NoPassage: return Core.Loc.T("Приказ снят: нет прохода.");
                case OrderEnd.StoppedShort: return Core.Loc.T("Приказ снят: остановился до цели.");
                case OrderEnd.TargetDown: return Core.Loc.T("Приказ завершён: цель повержена.");
                case OrderEnd.TargetUnavailable: return Core.Loc.T("Приказ снят: цель недоступна.");
                default: return "";
            }
        }

        internal static string AttemptWord(ExecutionAttempt attempt)
        {
            switch (attempt)
            {
                case ExecutionAttempt.NoTarget: return Core.Loc.T("подходящая цель не найдена");
                case ExecutionAttempt.MoveRequested: return Core.Loc.T("запрошено движение");
                case ExecutionAttempt.AttackRequested: return Core.Loc.T("запрошена атака");
                case ExecutionAttempt.ProtectionSet: return Core.Loc.T("защита установлена, перехват ещё не подтверждён");
                case ExecutionAttempt.ProtectionUnavailable: return Core.Loc.T("не удалось установить защиту");
                case ExecutionAttempt.LootRejected: return Core.Loc.T("добыча не получена");
                case ExecutionAttempt.LootCollected: return Core.Loc.T("добыча получена");
                case ExecutionAttempt.NoMover: return Core.Loc.T("движение недоступно");
                case ExecutionAttempt.SkillRequested: return Core.Loc.T("запрошено умение");
                case ExecutionAttempt.SkillUnavailable: return Core.Loc.T("умение недоступно");
                case ExecutionAttempt.CommandRequested: return Core.Loc.T("начата обработка приказа");
                case ExecutionAttempt.StopRequested: return Core.Loc.T("запрошена остановка");
                default: return "";
            }
        }

        // Compact selected strip uses exactly the same factual vocabulary
        // as hover. Never put a historical or unattributed result next to
        // today's choice as though it were its consequence.
        internal static string CurrentEvidence(AOSWarriorWrapper wrapper)
        {
            if (wrapper == null) return "";
            string effect = wrapper.EffectMatchesLatestVote ? EffectWord(wrapper.LastObservedEffect) : "";
            string attempt = AttemptWord(wrapper.LatestAttempt);
            return TooltipViewportFit.FirstNonempty(
                string.IsNullOrEmpty(effect) ? "" : Core.Loc.F("Результат: {0}", effect),
                string.IsNullOrEmpty(attempt) ? "" : Core.Loc.F("Попытка: {0}", attempt));
        }

        internal static string EffectWord(ObservedEffect effect)
        {
            switch (effect)
            {
                case ObservedEffect.DamageApplied: return Core.Loc.T("нанесён урон");
                case ObservedEffect.InterceptedHit: return Core.Loc.T("перехвачен удар по товарищу");
                case ObservedEffect.GoldCollected: return Core.Loc.T("получено золото");
                case ObservedEffect.EquipmentCollected: return Core.Loc.T("получен трофей");
                case ObservedEffect.MixedLootCollected: return Core.Loc.T("получены золото и трофей");
                default: return "";
            }
        }

        private void Tint(Color edge)
        {
            if (_frame == null) return;
            _frame.color = new Color(Mathf.Lerp(0.06f, edge.r, 0.12f), Mathf.Lerp(0.06f, edge.g, 0.12f),
                                     Mathf.Lerp(0.07f, edge.b, 0.12f), 0.92f);
            if (_edge == null)
            {
                _edge = _frame.GetComponent<Outline>();
                if (_edge == null) _edge = _frame.gameObject.AddComponent<Outline>();
                _edge.effectDistance = new Vector2(2f, -2f);
                _edge.useGraphicAlpha = false;
            }
            _edge.effectColor = new Color(edge.r, edge.g, edge.b, 1f);
        }

        private void Hide()
        {
            _shown = null;
            Hovered = null;
            _details = false;
            _hoverStarted = 0f;
            if (_panel != null)
            {
                // Hidden/next tooltip starts at the prefab's native size.
                _panel.localScale = _nativePanelScale;
                _panel.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// Цвет доминирующего греха. Таблица — одна на игру
        /// (<see cref="Core.SinPalette"/>): с 15 сентября тот же цвет
        /// горит у воина в глазах, и разъехаться им нельзя.
        /// </summary>
        public static Color SinColor(Core.SinType sin) => Core.SinPalette.Of(sin);
    }
}
