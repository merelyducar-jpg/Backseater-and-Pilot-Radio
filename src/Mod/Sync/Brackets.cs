using System;

namespace CrewSync
{
    /// <summary>Four corners around a marker, as bars to fill. Numbers only, so it can be tried outside the game.</summary>
    internal static class Brackets
    {
        /// <summary>From the marker's middle to the brackets, in pixels: a little outside whatever the game draws there, and never lost or huge.</summary>
        /// <param name="marker">How large the game's own marker is on the screen, or 0 when there's none.</param>
        /// <param name="screen">The screen's height.</param>
        public static float Reach(float marker, float screen)
        {
            float unit = screen / 1080f, least = 16f * unit, most = 44f * unit;
            float wanted = marker > 0f && !float.IsNaN(marker) && !float.IsInfinity(marker) ? marker / 2f + 7f * unit : 20f * unit;
            return Math.Max(least, Math.Min(most, wanted));
        }

        /// <summary>How thick, in whole pixels. The target that comes first for somebody has thicker ones.</summary>
        public static float Thick(bool first, float screen) => Math.Max(first ? 3f : 2f, (float)Math.Round((first ? 4f : 3f) * screen / 1080f));

        /// <summary>Eight bars, two for each corner, on whole pixels. With an edge they're that much larger all around, for the dark line behind them.</summary>
        public static (float X, float Y, float Wide, float High)[] Bars(float x, float y, float reach, float thick, float edge)
        {
            float left = (float)Math.Round(x - reach), top = (float)Math.Round(y - reach), size = (float)Math.Round(2f * reach), arm = Math.Max(thick + 2f, (float)Math.Round(size * 0.3f));
            float right = left + size, low = top + size;
            var bars = new[]
            {
                (left, top, arm, thick), (left, top, thick, arm), (right - arm, top, arm, thick), (right - thick, top, thick, arm),
                (left, low - thick, arm, thick), (left, low - arm, thick, arm), (right - arm, low - thick, arm, thick), (right - thick, low - arm, thick, arm),
            };
            return Array.ConvertAll(bars, bar => (bar.Item1 - edge, bar.Item2 - edge, bar.Item3 + 2f * edge, bar.Item4 + 2f * edge));
        }
    }
}
