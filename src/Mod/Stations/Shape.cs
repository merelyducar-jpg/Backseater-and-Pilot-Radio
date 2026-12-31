using System;

namespace CrewStations
{
    /// <remarks>Below is the glass of a second monitor under the first, Chart the wide panel's own screen for the map, and Side the play button in the back of the Eclipse.</remarks>
    internal enum Touch { None, Glass, Key, Below, Chart, Side }

    /// <summary>What a line of sight meets on the station.</summary>
    internal readonly struct Hit
    {
        public readonly Touch What;

        /// <summary>Which key, from the left.</summary>
        public readonly int Key;

        /// <summary>On the glass, in pixels of the page from its top left.</summary>
        public readonly float X, Y;

        public Hit(Touch what, int key, float x, float y) { What = what; Key = key; X = x; Y = y; }
    }

    /// <summary>
    /// Where the Alkyon's right-hand glass and the six keys under it are, measured in the installed game's own model
    /// (0.35.4) in metres from its screen object: across to the right, up, and away from the seats. The keys are part of the
    /// cockpit already, without lettering. A vehicle that isn't measured gets no station.
    /// </summary>
    internal static class Shape
    {
        public const string Vehicle = "FastBomber1", Screen = "fastBomber1_tacscreen";
        public const int Points = 117;
        public const int Seat = 1;

        public const float Left = 0.2766f, Right = 0.6660f, Bottom = -0.1572f, Top = 0.0694f, BottomAway = 0.5527f, TopAway = 0.5823f;

        /// <summary>The right glass in the game's screen texture, which the left glass shows the same part of.</summary>
        public const float TextureLeft = 0.0028f, TextureRight = 0.572f, TextureBottom = 0.2854f, TextureTop = 0.9542f;

        /// <summary>How far our surface is in front of the glass. Its frame stands out 2 to 3 mm.</summary>
        private const float Lift = 0.0017f;

        /// <summary>The six modelled keys from left to right: where each begins and ends.</summary>
        public static readonly (float From, float To)[] Keys =
        {
            (0.4277f, 0.4579f), (0.4609f, 0.4912f), (0.4942f, 0.5245f), (0.5279f, 0.5581f), (0.5611f, 0.5914f), (0.5944f, 0.6246f),
        };

        // A cap over each: it clears the ridge across the modelled key by 0.8 mm and closes behind its face.
        public const float KeyBottom = -0.1930f, KeyTop = -0.1702f, KeyBottomAway = 0.54301f, KeyTopAway = 0.54594f, KeyBack = 0.5535f, KeySide = 0.0003f;

        /// <summary>The surface's corners: lower left, lower right, upper right, upper left, three numbers each.</summary>
        /// <param name="up">How much of the glass it covers from the bottom, 0 to 1.</param>
        public static float[] Glass(float up)
        {
            float high = Top - Bottom, deep = TopAway - BottomAway, long_ = (float)Math.Sqrt(high * high + deep * deep);
            // Straight out of the glass, towards the seats.
            float y = deep / long_ * Lift, z = -high / long_ * Lift;
            float top = Bottom + high * up + y, topAway = BottomAway + deep * up + z;
            return new[] { Left, Bottom + y, BottomAway + z, Right, Bottom + y, BottomAway + z, Right, top, topAway, Left, top, topAway };
        }

        /// <summary>The six keys below the glass in one, from edge to edge.</summary>
        public static readonly Face Row = new Face(Pages.Width, 36, (Keys[0].From - KeySide, KeyBottom, KeyBottomAway), (Keys[Keys.Length - 1].To + KeySide, KeyBottom, KeyBottomAway), (Keys[0].From - KeySide, KeyTop, KeyTopAway));

        /// <summary>The same glass as a face.</summary>
        public static readonly Face Whole = new Face(Pages.Width, Pages.Height, (Left, Bottom, BottomAway), (Right, Bottom, BottomAway), (Left, Top, TopAway));

        /// <summary>Where a pixel of the page is on the glass, in the screen object's own space.</summary>
        public static (float X, float Y, float Z) At(float x, float y)
        {
            float up = 1f - y / Pages.Height;
            return (Left + x / Pages.Width * (Right - Left), Bottom + up * (Top - Bottom), BottomAway + up * (TopAway - BottomAway));
        }

        /// <summary>What a line from the eye meets first, in the screen object's own space.</summary>
        public static Hit Meet(float x, float y, float z, float alongX, float alongY, float alongZ)
        {
            const float margin = 0.0014f;
            if (Cross(x, y, z, alongX, alongY, alongZ, KeyBottom, KeyBottomAway, KeyTop, KeyTopAway, out float across, out float up)
                && up > -0.05f && up < 1.05f)
            {
                for (int i = 0; i < Keys.Length; i++)
                    if (across >= Keys[i].From - margin && across <= Keys[i].To + margin)
                        return new Hit(Touch.Key, i, 0f, 0f);
            }
            if (Cross(x, y, z, alongX, alongY, alongZ, Bottom, BottomAway, Top, TopAway, out across, out up)
                && across >= Left && across <= Right && up >= 0f && up <= 1f)
                return new Hit(Touch.Glass, -1, (across - Left) / (Right - Left) * Pages.Width, (1f - up) * Pages.Height);
            return default;
        }

        /// <summary>A flat face that runs straight across from one height and distance to another.</summary>
        private static bool Cross(float x, float y, float z, float alongX, float alongY, float alongZ, float low, float lowAway, float high, float highAway, out float across, out float up)
        {
            across = up = 0f;
            float rise = high - low, back = highAway - lowAway;
            // The face's own direction out, without the sideways part it doesn't have.
            float towards = alongY * back - alongZ * rise;
            if (Math.Abs(towards) < 1e-7f)
                return false;
            float far = ((low - y) * back - (lowAway - z) * rise) / towards;
            if (far <= 0f)
                return false;
            across = x + far * alongX;
            float metY = y + far * alongY - low, metZ = z + far * alongZ - lowAway;
            up = (metY * rise + metZ * back) / (rise * rise + back * back);
            return true;
        }
    }
}
