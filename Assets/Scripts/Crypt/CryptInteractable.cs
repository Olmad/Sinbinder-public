// Assets/Scripts/Crypt/CryptInteractable.cs
// Перевод: текст через Loc
using UnityEngine;
using Sinbinder.Gameplay;

using Sinbinder.Core;
namespace Sinbinder.Crypt
{
    /// <summary>
    /// То, к чему в склепе подходят и что нажимают.
    ///
    /// Один общий предок на все рычаги, банки, подставки и гнёзда.
    /// Заведён сразу, а не после пятой копии: «подойти и нажать» —
    /// правило мира, и разъехавшись по пяти файлам, оно разъедется
    /// и по смыслу. В одном месте рычаг слушался бы с двух метров,
    /// в другом с трёх, и игрок решил бы, что игра барахлит.
    ///
    /// <b>Подойти значит дойти ногами.</b> Не навести взгляд. На этом
    /// проект уже обжёгся: пока Греховода не существовало в сцене,
    /// «подойти к столу» означало посмотреть на него, и совет падал
    /// на игрока внезапно (`14-HANDOFF.md` §8.1).
    /// </summary>
    public abstract class CryptInteractable : MonoBehaviour
    {
        [Tooltip("С какого расстояния слушается.")]
        [SerializeField] protected float _reach = 2.2f;

        [SerializeField] protected KeyCode _key = KeyCode.F;

        private bool _wasNear;
        private static int _claimedFrame = -1;
        private static int _claimedScene;
        private static int _takenShellFrame = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Rearm() => _claimedFrame = _takenShellFrame = -1;

        protected static bool TookShellThisFrame => _takenShellFrame == Time.frameCount;

        // Возврат меняет содержимое рук. Это же нажатие не выдаёт другое
        // тело и не забирает душу у соседнего предмета.
        protected void ClaimInteractFrame()
        {
            _claimedFrame = Time.frameCount;
            _claimedScene = gameObject.scene.handle;
        }

        protected virtual bool PreferOnExactTie => false;

        /// <summary>Что на нём написано. Читают и табличка, и подсказка.</summary>
        public abstract string Label { get; }

        /// <summary>Что происходит по нажатию.</summary>
        protected abstract void Use();

        /// <summary>
        /// Готов ли слушаться прямо сейчас. Неготовое молчит и не мигает
        /// подсказкой: обещание, которого предмет не выполнит, хуже
        /// молчания.
        /// </summary>
        protected virtual bool Ready => true;

        /// <summary>Что сказать при подходе.</summary>
        protected virtual string Hint => Loc.F("{0} — нажмите {1}.", Flat(Label), Sinbinder.Core.Controls.Name(Sinbinder.Core.Act.Interact));

        void Update()
        {
            bool near = Near();

            // Подсказка один раз на подход, а не каждый кадр: иначе
            // журнал заполнится одной строкой за две секунды.
            if (near && !_wasNear && Ready) Say(Hint);
            _wasNear = near;

            if (!near || !Ready) return;
            if (!Controls.Down(Act.Interact)) return;
            if (_claimedFrame == Time.frameCount && _claimedScene == gameObject.scene.handle) return;

            // Esc принадлежит экрану и в кадре открытия, и в кадре закрытия:
            // порядок наших Update не задан. Урок Held, в отличие от паузы,
            // оставляет Греховоду управление.
            if (Input.GetKeyDown(KeyCode.Escape) || GamePauseController.Instance?.IsPaused == true ||
                SaveSystem.Arriving || UI.Modal.Any || UI.GearPanel.ClosedThisFrame ||
                UI.ExpeditionReplayViewer.OwnsEscape || Dev.InputHush.Held || Dev.CheatConsole.OwnsEscape)
                return;

            // Отвечает только ближайший.
            //
            // Предметы зоны стоят вплотную — банка, разъём, подставка,
            // рукоять, — и радиуса в пару метров хватает, чтобы игрок
            // оказался рядом сразу с несколькими. У каждого свой Update
            // с одной и той же проверкой клавиши, а порядок между ними
            // Unity не определяет: одно нажатие делало несколько дел
            // сразу и в непредсказуемом порядке.
            //
            // Отсюда и «взял душу, а её нельзя поставить»: банка отдавала
            // её в руки, и в том же кадре разъём забирал обратно.
            if (!Closest()) return;

            // При равной дальности ложе может первым выдать тело. Соседняя
            // стойка не должна сразу вернуть только что взятый предмет.
            bool heldShell = CryptHands.HasShell;
            Use();
            if (!heldShell && CryptHands.HasShell) _takenShellFrame = Time.frameCount;
        }

        /// <summary>
        /// Я ли ближе всех к игроку среди готовых слушаться.
        ///
        /// Перебор по всем: спрашивают при нажатии и для подписи одной
        /// стойки под взглядом, если в руках нужное ей тело.
        /// </summary>
        protected bool Closest()
        {
            float mine = CampFocus.GroundDistance(SinbinderPlayer.Where, transform.position);

            foreach (var other in FindObjectsByType<CryptInteractable>(FindObjectsSortMode.None))
            {
                if (other == this || other == null || !other.Ready) continue;

                float theirs = CampFocus.GroundDistance(SinbinderPlayer.Where,
                                                        other.transform.position);

                if (theirs > other._reach) continue;   // он игрока не слышит
                if (theirs < mine || (theirs == mine && other.PreferOnExactTie && !PreferOnExactTie))
                    return false;
            }

            return true;
        }

        protected bool Near()
        {
            if (!SinbinderPlayer.Exists) return false;

            return CampFocus.GroundDistance(SinbinderPlayer.Where, transform.position)
                   <= _reach;
        }

        /// <summary>Табличка бывает в две строки, а журнал — в одну.</summary>
        protected static string Flat(string text)
            => string.IsNullOrEmpty(text)
                ? ""
                : text.Replace(System.Environment.NewLine, " ").Replace("\n", " ");

        protected static void Say(string line)
            => Object.FindFirstObjectByType<UI.BattleLogUI>()?.Write(line);
    }
}
