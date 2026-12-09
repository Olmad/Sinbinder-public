// Assets/Scripts/UI/SatchelUI.cs
// Перевод: текст через Loc
using UnityEngine;
using UnityEngine.UI;
using Sinbinder.Core;

namespace Sinbinder.UI
{
    /// <summary>
    /// Сума на экране: ячейка на каждую банку и та, что под рукой.
    ///
    /// Без неё сума существовала бы только в голове у игрока: он нажимает
    /// <c>Tab</c>, что-то там переключается, а увидеть это негде. Предел
    /// «сколько душ унесёшь» тем более обязан быть виден — предел, о котором
    /// узнаёшь по отказу, читается как поломка.
    ///
    /// Ни одной цифры (00-GDD.md §7): ячейки считаются от единицы просто
    /// как места, а что в них лежит, названо словом.
    ///
    /// Ячеек столько, сколько банок (автор, 19 октября): сборщик сцен ставит
    /// шесть мест слева направо у правого края экрана, а видны только правые —
    /// по одному на банку. Пустых мест «— Пусто —» больше нет.
    /// </summary>
    public class SatchelUI : MonoBehaviour
    {
        [SerializeField] private GameObject _panel;
        [SerializeField] private Text[] _cells;
        [SerializeField] private Image[] _frames;

        [Tooltip("Как часто перечитывать. Каждый кадр не нужно: сума меняется "
               + "нажатием, а не сама.")]
        [SerializeField] private float _refreshEvery = 0.2f;

        private static readonly Color Chosen = new(0.62f, 0.54f, 0.30f, 0.95f);
        private static readonly Color Plain = new(0.10f, 0.09f, 0.09f, 0.80f);

        private static readonly Color Full = new(0.94f, 0.92f, 0.86f);
        private static readonly Color Idle = new(0.55f, 0.52f, 0.48f);

        /// <summary>
        /// Чернила по золоту: текст выбранной ячейки.
        ///
        /// Раньше выбранная ячейка красилась золотом, а текст в ней
        /// оставался прежним — и у пустой ячейки серый `Idle` (яркость
        /// 0.52) ложился на золото (яркость 0.54). Контраст **1.03 к 1**,
        /// то есть текста не было видно вовсе; на снимках автора
        /// от 19 сентября выбранная ячейка стоит пустой надписью.
        ///
        /// Тёмные чернила дают против того же золота **4.9 к 1** —
        /// читается и в кадре, и на сжатом видео.
        /// </summary>
        private static readonly Color Ink = new(0.08f, 0.07f, 0.04f);

        private float _next;

        void Start()
        {
            if (_cells == null || _cells.Length != Satchel.Max)
            {
                Debug.LogWarning("[СУМА] Полоса сумы не связана в сцене или "
                               + "ячеек не столько, сколько в суме. "
                               + "Пересоберите сцены.");
                enabled = false;
                return;
            }

            // «пустая банка» в ячейку не влезала и резалась до «пустая» —
            // рядом с «— Пусто —» это читалось как две разные ошибки
            // (отзыв игрока 19 октября, п. 3). Длинное имя ужимается, а не режется.
            foreach (var cell in _cells)
            {
                if (cell == null) continue;
                cell.resizeTextForBestFit = true;
                cell.resizeTextMaxSize = cell.fontSize;
                cell.resizeTextMinSize = Mathf.Min(10, cell.fontSize);
            }

            Keys();
            Refresh();
        }

        /// <summary>
        /// Строка клавиш над сумой. Автор, 24 сентября: «Есть только быстрые
        /// слоты для банок, и я не понимаю, как между ними переключаться».
        /// Клавиши были только в УПРАВЛЕНИЕ.md, а на экране — ни слова.
        ///
        /// Собирается здесь, а не сборщиком сцен: строка живёт на той же
        /// панели и гаснет вместе с сумой, и пересобирать сцены ради неё
        /// незачем.
        /// </summary>
        private void Keys()
        {
            if (_panel == null || _cells[0] == null) return;

            var go = new GameObject("Клавиши сумы", typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(_panel.transform, false);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 4f);
            rt.sizeDelta = new Vector2(0f, 24f);

            var text = go.AddComponent<Text>();
            text.font = _cells[0].font;
            text.fontSize = 16;
            text.alignment = TextAnchor.MiddleRight;
            text.color = Idle;
            text.raycastTarget = false;
            text.text = KeysLine();
            _keys = text;
        }

        private Text _keys;

        /// <summary>Строка клавиш над сумой сейчас: с «G — отпустить», пока в руках что-то есть. Её же читает проход.</summary>
        public static string KeysLine()
            => Loc.F("{0} — следующая банка · {1} — душу в руку или обратно в суму",
                   Controls.Name(Act.NextJar), Controls.Name(Act.Raise))
                + (Gameplay.HandsDrop.Busy ? " · " + Loc.F("{0} — отпустить", Controls.Name(Act.Drop)) : "");

        // Банка загорается, когда в неё легла душа (план 66, сцена 1): рамка вспыхивает цветом
        // греха и за полторы секунды гаснет к обычной. Пока горит — перечитываем каждый кадр.
        private const float FlashFor = 1.5f;
        private readonly SoulData[] _seen = new SoulData[Satchel.Max];
        private readonly float[] _flashAt = new float[Satchel.Max];
        private readonly Color[] _flashTone = new Color[Satchel.Max];
        private bool _primed;

        private bool Flashing()
        {
            for (int j = 0; j < _flashAt.Length; j++)
                if (_flashAt[j] > 0f && Time.unscaledTime - _flashAt[j] < FlashFor) return true;
            return false;
        }

        void Update()
        {
            if (Time.unscaledTime < _next && !Flashing()) return;
            _next = Time.unscaledTime + _refreshEvery;

            // В руках что-то есть — сказать, как отпустить (КТ1 п. 17; автор, 29.10: «отпускание на G»).
            if (_keys != null) _keys.text = KeysLine();

            Refresh();
        }

        /// <summary>
        /// Пока сума пуста, её не видно. Шесть ячеек «пусто» на экране
        /// с первой секунды — не сума, а рамка, которую игрок читает
        /// поломкой: ему нечего туда класть до первой собранной души.
        ///
        /// Гасим прозрачностью, а не выключением: панель ищут по типу,
        /// а выключенный объект не находится (этим уже ломались тут
        /// подсказка, плата и конец демо).
        /// </summary>
        private void Fade(bool show)
        {
            if (_panel == null) return;

            var group = _panel.GetComponent<CanvasGroup>();
            if (group == null) group = _panel.AddComponent<CanvasGroup>();

            group.alpha = show ? 1f : 0f;
        }

        private void Refresh()
        {
            // При выборе на месте сумы — полоса выбранного (docs/42-INTERFACE.md
            // §3): голоса воина или сума самого Греховода, уже на полосе.
            // Под окном и под полосами кино сумы нет: окно требует ответа,
            // кино — внимания (опись экранов 15 октября, 46-UI §1.1, п. 3).
            Fade(Satchel.Anything() && !SelectedUnitPanelUI.ShowsAnyone && !Modal.Any
                 && !(Letterbox.Instance != null && Letterbox.Instance.Covering)
                 && !Gameplay.OpeningReveal.Busy);

            int chosen = Satchel.Selected;
            int jars = Satchel.Jars;
            int skip = _cells.Length - jars;   // места слева, на которых банок нет

            for (int i = 0; i < _cells.Length; i++)
            {
                // Место i показывает банку i - skip: банки прижаты вправо.
                int j = i - skip;
                var place = Place(i);
                if (place == null) continue;

                bool shown = j >= 0;
                if (place.gameObject.activeSelf != shown) place.gameObject.SetActive(shown);
                if (!shown) continue;

                var slot = Satchel.At(j);

                // Новая душа в банке — вспышка. Не при первом чтении: загруженная сума не «легла».
                if (slot.Soul != null && slot.Soul != _seen[j] && _primed)
                {
                    // Летит от тела (SoulFlight) — загореться, когда долетит, а не по нажатию E.
                    _flashAt[j] = Time.unscaledTime + (Gameplay.SoulFlight.InAir > 0 ? Gameplay.SoulFlight.FlightSeconds : 0f);
                    _flashTone[j] = SinPalette.Of(slot.Soul.Sin);
                }
                _seen[j] = slot.Soul;

                if (_cells[i] != null)
                {
                    _cells[i].text = slot.FullJar ? Loc.Name(slot.Soul.Name) : Satchel.Describe(j);
                    _cells[i].color = j == chosen ? Ink : (slot.EmptyJar ? Idle : Full);
                }

                if (_frames != null && i < _frames.Length && _frames[i] != null)
                {
                    var frame = j == chosen ? Chosen : Plain;
                    float since = Time.unscaledTime - _flashAt[j];
                    if (_flashAt[j] > 0f && since >= 0f && since < FlashFor)
                    {
                        var tone = _flashTone[j]; tone.a = 0.95f;
                        frame = Color.Lerp(tone, frame, Mathf.SmoothStep(0f, 1f, since / FlashFor));
                    }
                    _frames[i].color = frame;
                }
            }
            _primed = true;
        }

        /// <summary>
        /// Место ячейки — объект с рамкой; текст лежит внутри него
        /// (<c>DemoSceneBuilder.BuildSatchel</c>).
        /// </summary>
        private RectTransform Place(int i)
        {
            if (_frames != null && i < _frames.Length && _frames[i] != null)
                return _frames[i].rectTransform;
            return _cells[i] != null ? _cells[i].transform.parent as RectTransform : null;
        }
    }
}
