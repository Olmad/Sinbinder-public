// Shared, Unity-independent viewport geometry for the AOS warrior tooltip.
// Compiled by Unity and by Tools/tutorial/TutorialChecks.csproj in CI.
using System;

namespace Sinbinder.UI
{
    public static class TooltipViewportFit
    {
        public const float DetailDelay = 1.25f;

        // Same warrior must remain hovered; caller resets the clock on
        // target changes, modal hiding and object tooltips.
        public static bool ShowDetails(float elapsed, bool forced)
            => forced || (!float.IsNaN(elapsed) && !float.IsInfinity(elapsed) && elapsed >= DetailDelay);

        // A compact status has room for one factual line: current
        // confirmed effect first, otherwise actual attempt, otherwise caller's context.
        public static string FirstNonempty(string primary, string fallback)
            => !string.IsNullOrWhiteSpace(primary) ? primary : fallback ?? "";

        // Never enlarge a standard tooltip. Fit even an oversized explanation
        // inside the view while preserving its native aspect and panel pivot.
        // The caller measures the panel at its original prefab scale.
        public static float Scale(float width, float height,
                                  float screenWidth, float screenHeight, float margin)
        {
            float availableWidth = Math.Max(1f, screenWidth - 2f * margin);
            float availableHeight = Math.Max(1f, screenHeight - 2f * margin);
            return Math.Min(1f, Math.Min(availableWidth / Math.Max(1f, Math.Abs(width)),
                                         availableHeight / Math.Max(1f, Math.Abs(height))));
        }
    }
}
