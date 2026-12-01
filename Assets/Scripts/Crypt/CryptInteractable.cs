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

        protected virtual Transform InteractionVisual => transform;
        protected string InteractionKey => Controls.Name(Act.Interact);

        /// <summary>Что сказать при подходе.</summary>
        protected virtual string Hint => Loc.F("{0} — нажмите {1}.", Flat(Label), Sinbinder.Core.Controls.Name(Sinbinder.Core.Act.Interact));

        /// <summary>Crypt props compete in the common interaction resolver. No
        /// per-object key polling: one press can no longer transfer twice.</summary>
        public static void OfferInteractions(System.Action<float, string, System.Action> offer)
        {
            if (offer == null || !SinbinderPlayer.Exists) return;
            foreach (var item in FindObjectsByType<CryptInteractable>(FindObjectsSortMode.None))
            {
                if (item == null || !item.isActiveAndEnabled || !item.Ready || !item.Near()) continue;
                var visual = item.InteractionVisual;
                float score = Gaze.Miss(item.transform);
                if (visual != item.transform && Gaze.Eyes)
                    score = Mathf.Min(score, Gaze.Miss(visual));
                if (score >= Gaze.Away) continue;
                offer(score, item.Hint, () =>
                {
                    if (item != null && item.isActiveAndEnabled && item.Ready && item.Near())
                        item.Use();
                });
            }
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
