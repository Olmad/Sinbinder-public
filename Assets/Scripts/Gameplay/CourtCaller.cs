// Assets/Scripts/Gameplay/CourtCaller.cs
using System.Collections.Generic;
using UnityEngine;
using Sinbinder.AOS;
using Sinbinder.Core;

namespace Sinbinder.Gameplay
{
    /// <summary>
    /// Суд Души — по делу. Автор, 06.11: «эту НЕВЕРОЯТНО ВЕЛИКОЛЕПНУЮ сцену нужно
    /// показывать чаще, но по делу».
    ///
    /// Прежний автоматический Суд заменён компактными весами. Слушает отказы приказу (<see cref="AOSEventHub.OnRefusal"/>) в лагере и в поле
    /// и созывает суд, когда отказ того стоит (<see cref="SoulCourt.Importance"/>):
    /// на кону жизнь, отказал старший, или суд чему-то учит. Не чаще раза в
    /// <see cref="Cooldown"/> секунд, не поверх другой сцены, окна или урока. Во сне
    /// суд зовёт сам сон (DreamTutorialDirector). Настройка «Показывать Суд Души» —
    /// <see cref="Preferences.Court"/>.
    /// </summary>
    public class CourtCaller : MonoBehaviour
    {
        /// <summary>С этой важности отказ стоит суда.</summary>
        public const float Threshold = 0.5f;

        /// <summary>Между двумя судами — не меньше, секунд: суд — событие, а не помеха.</summary>
        public const float Cooldown = 180f;

        /// <summary>Чаще этого важность не считаем: в большом бою отказов десятки в секунду.</summary>
        private const float Throttle = 0.25f;

        /// <summary>Почему созван последний суд — для прогона и журнала.</summary>
        public static string Last { get; private set; } = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Rearm() { Last = ""; }

        // Called at the exact recorded decision, not through the throttled
        // memory event. Never pause the world or re-run the ballot.
        public static void Present(Warrior w, Decision d, DecisionContext c)
        {
            if (!Preferences.Court || SoulCourt.Sitting || Busy()) return;
            if (DreamTutorialDirector.Instance != null && !DreamTutorialDirector.CanReviewCourt) return;
            if (w == null || w.IsDead || w.Team != Team.Player || w is SinbinderPlayer) return;
            var mind = w.GetComponent<AOSWarriorWrapper>();
            if (mind == null || !mind.IsSourceOfLastCommandDecision(d, c) ||
                mind.LastDecisionBallot == null || mind.LastDecisionBallot.Count == 0) return;
            var originalVotes = new List<Vote>(mind.LastDecisionBallot);
            UI.ScalesOverhead.Show(w, d, mind.LastContext, originalVotes: originalVotes);
            Last = w.DisplayName + ": " + d.Action;
        }

        /// <summary>Экран занят другим: сцена, окно, урок, шар, заставка — суд подождёт следующего повода.</summary>
        private static bool Busy()
        {
            var pause = GamePauseController.Instance;
            var frame = Dialogue.DialogueCameraController.Instance;
            var box = UI.Letterbox.Instance;
            return (pause != null && pause.IsPaused)
                || (frame != null && frame.InDialogue)
                || (box != null && box.Shown)
                || UI.Modal.Any || Lesson.Holding || CrystalBall.Gazing || Herald.Busy
                || OpeningReveal.Busy || UI.PrologueTitleUI.Showing;
        }
    }
}
