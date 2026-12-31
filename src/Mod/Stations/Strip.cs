using System;
using System.Globalization;

namespace CrewStations
{
    /// <summary>The figures that a crew member has below the list on the wide panel, in place of the game's over the whole view.</summary>
    internal struct StripView
    {
        public float Heading;
        public Reading Speed, Altitude;

        /// <summary>In g, and the other two as parts of the most there is. Not a number when the game has none.</summary>
        public float Load, Fuel, Throttle;
    }

    /// <summary>Draws that strip. No game types.</summary>
    internal static class StripPage
    {
        public const int Width = 640, Height = 44;

        /// <summary>Below this the game warns about fuel in its own way. Here the figure changes its colour.</summary>
        private const float LowFuel = 0.15f;

        public static void Draw(Painter p, StripView v)
        {
            p.Fill(0f, 0f, Width, Height, Look.Back);
            float x = 0f;
            void Cell(string name, string value, float wide, float label, Ink ink)
            {
                if (x > 0f)
                    p.Fill(x - 1f, 8f, 1f, Height - 16f, Look.Line);
                p.Text(name, x + 8f, 22.5f, 11f, Look.Soft, Align.Left, label);
                p.Text(value, x + wide - 8f, 22f, 18f, ink, Align.Right, wide - label - 20f);
                x += wide;
            }
            Cell("HDG", Pages.Compass(v.Heading), 98f, 27f, Look.Green);
            Cell("SPD", v.Speed.Number ?? "-", 112f, 27f, Look.Green);
            Cell("ALT", v.Altitude.Number ?? "-", 128f, 27f, Look.Green);
            Cell("G", float.IsNaN(v.Load) || float.IsInfinity(v.Load) ? "-" : Math.Max(-99f, Math.Min(99f, v.Load)).ToString("0.0", CultureInfo.InvariantCulture), 88f, 10f, Look.Green);
            Cell("FUEL", Part(v.Fuel), 112f, 36f, v.Fuel < LowFuel ? Look.Yellow : Look.Green);
            Cell("THR", Part(v.Throttle), 102f, 27f, Look.Green);
        }

        private static string Part(float of) => float.IsNaN(of) || float.IsInfinity(of) ? "-" : ((int)Math.Round(Math.Max(0f, Math.Min(1f, of)) * 100f)).ToString(CultureInfo.InvariantCulture) + "%";
    }

    /// <summary>How far a hand on the mouse turns the head.</summary>
    internal static class Turned
    {
        /// <summary>The game's own limits for looking around in a seat, in degrees.</summary>
        public const float Side = 165f, Up = 65f;

        /// <summary>For one pixel on the screen at normal speed, in degrees.</summary>
        private const float PerStep = 0.1f;

        /// <param name="pan">To the right, and the tilt down, as the game counts them.</param>
        /// <param name="across">The mouse to the right, and away from the player.</param>
        public static (float Pan, float Tilt) By(float pan, float tilt, float across, float away, float speed, bool inverted)
        {
            if (float.IsNaN(across) || float.IsNaN(away))
                return (pan, tilt);
            return (Within(pan + across * PerStep * speed, Side), Within(tilt + (inverted ? away : -away) * PerStep * speed, Up));
        }

        /// <summary>This turn on top of the direction that the game has set, still within its limits.</summary>
        public static (float Pan, float Tilt) On(float gamePan, float gameTilt, float pan, float tilt) => (Within(gamePan + pan, Math.Max(Side, Math.Abs(gamePan))), Within(gameTilt + tilt, Math.Max(Up, Math.Abs(gameTilt))));

        /// <summary>One frame of the way back to straight ahead: quick at first, and there after about a third of a second.</summary>
        /// <returns>Both 0 at the end of it.</returns>
        public static (float Pan, float Tilt) Home(float pan, float tilt, float seconds)
        {
            float left = (float)Math.Exp(-14.0 * Math.Max(0f, Math.Min(seconds, 0.1f)));
            (pan, tilt) = (pan * left, tilt * left);
            return Math.Abs(pan) < 0.4f && Math.Abs(tilt) < 0.4f ? (0f, 0f) : (pan, tilt);
        }

        private static float Within(float at, float most) => Math.Max(-most, Math.Min(most, at));
    }

    /// <summary>
    /// The way the mouse goes, from where it is on the screen: what the arrow and the clicks go by as well. Towards an edge it has
    /// to be put back in the middle, and the jump there isn't part of the way.
    /// </summary>
    internal sealed class MouseWay
    {
        /// <summary>After so many frames it goes on without having got to the middle.</summary>
        private const int Frames = 12;

        /// <summary>The part of the screen next to each edge, and a step so long that it can only be the jump to the middle, however late that comes.</summary>
        private const float Edge = 0.12f, Jump = 0.3f;

        private float _x, _y;
        private int _wait;

        /// <summary>It's on its way to the middle.</summary>
        public bool Settling => _wait > 0;

        public void Start(float x, float y) => (_x, _y, _wait) = (x, y, 0);

        /// <summary>It's about to be put in the middle.</summary>
        public void Settle() => _wait = Frames;

        /// <summary>A frame on the way to the middle.</summary>
        public void Rest(float x, float y, float wide, float high)
        {
            bool there = Math.Abs(x - wide / 2f) < wide * 0.02f && Math.Abs(y - high / 2f) < high * 0.02f;
            _wait = there ? 0 : Math.Max(0, _wait - 1);
            (_x, _y) = (x, y);
        }

        /// <returns>The way since the last frame in pixels, and whether to put the mouse in the middle now.</returns>
        public (float Across, float Away, bool Centre) Step(float x, float y, float wide, float high)
        {
            if (_wait > 0)
            {
                Rest(x, y, wide, high);
                return (0f, 0f, false);
            }
            (float across, float away) = (x - _x, y - _y);
            (_x, _y) = (x, y);
            if (Math.Abs(across) > wide * Jump || Math.Abs(away) > high * Jump)
                (across, away) = (0f, 0f);
            // On its way out of there it's let be.
            bool centre = (x < wide * Edge && across <= 0f) || (x > wide * (1f - Edge) && across >= 0f) || (y < high * Edge && away <= 0f) || (y > high * (1f - Edge) && away >= 0f);
            if (centre)
                _wait = Frames;
            return (across, away, centre);
        }
    }
}
