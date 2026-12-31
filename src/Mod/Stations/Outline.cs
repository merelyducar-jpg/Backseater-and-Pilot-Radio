using System;
using System.Collections.Generic;

namespace CrewStations
{
    /// <summary>
    /// The outline of a screen as somebody sees it, for keeping the marks of the world outside off it. It runs from 0 to 1 across
    /// the view and upwards. Numbers only, so it can be tried outside the game.
    /// </summary>
    internal static class Outline
    {
        /// <summary>Closer to the eye than this, nothing is drawn.</summary>
        public const float Near = 0.02f;

        /// <param name="corners">Around the edge, as the eye has them: to its right, upwards and ahead, in metres.</param>
        /// <param name="across">How much a view widens it, from the view's own matrix. The same upwards.</param>
        /// <returns>Nothing when all of it is behind the eye. A corner behind it is cut off, so there can be one more than there were.</returns>
        public static (float X, float Y)[] Of(Spot[] corners, float across, float up)
        {
            var seen = new List<(float, float)>();
            for (int i = 0; i < corners.Length; i++)
            {
                Spot a = corners[i], b = corners[(i + 1) % corners.Length];
                if (a.Z >= Near)
                    seen.Add(At(a, across, up));
                if (a.Z >= Near != b.Z >= Near)
                    seen.Add(At(a + (b - a) * ((Near - a.Z) / (b.Z - a.Z)), across, up));
            }
            return seen.Count < 3 ? Array.Empty<(float, float)>() : seen.ToArray();
        }

        private static (float, float) At(Spot at, float across, float up) => (0.5f + 0.5f * across * at.X / at.Z, 0.5f + 0.5f * up * at.Y / at.Z);

        /// <summary>Whether something this large around a place touches it.</summary>
        /// <param name="wide">The view in pixels. The place and the reach are in pixels too, from the lower left.</param>
        public static bool Touches((float X, float Y)[] outline, float x, float y, float reach, float wide, float high)
        {
            if (outline.Length < 3)
                return false;
            // Which way round it runs depends on the side it's seen from.
            float turn = 0f;
            for (int i = 0; i < outline.Length; i++)
            {
                (float X, float Y) a = outline[i], b = outline[(i + 1) % outline.Length];
                turn += (a.X * b.Y - b.X * a.Y) * wide * high;
            }
            if (turn == 0f)
                return false;
            for (int i = 0; i < outline.Length; i++)
            {
                (float X, float Y) a = outline[i], b = outline[(i + 1) % outline.Length];
                float alongX = (b.X - a.X) * wide, alongY = (b.Y - a.Y) * high, length = (float)Math.Sqrt(alongX * alongX + alongY * alongY);
                if (length < 0.01f)
                    continue;
                float inside = (alongX * (y - a.Y * high) - alongY * (x - a.X * wide)) / length * Math.Sign(turn);
                if (inside < -reach)
                    return false;
            }
            return true;
        }
    }
}
