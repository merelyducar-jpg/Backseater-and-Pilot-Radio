using System;
using System.Collections.Generic;

namespace CrewStations
{
    /// <summary>How the aircraft lies, from the directions of its nose, right wing and roof. No Unity types, so it can be tested.</summary>
    internal readonly struct Attitude
    {
        /// <summary>Degrees: nose up, right wing down, and clockwise from north.</summary>
        public readonly float Pitch, Roll, Heading;

        private Attitude(float pitch, float roll, float heading) { Pitch = pitch; Roll = roll; Heading = heading; }

        /// <param name="noseEast">And the rest: the world's east, up and north parts of each direction.</param>
        public static Attitude Of(float noseEast, float noseUp, float noseNorth, float rightUp, float roofUp)
        {
            const float degrees = (float)(180.0 / Math.PI);
            float heading = (float)Math.Atan2(noseEast, noseNorth) * degrees;
            return new Attitude((float)Math.Asin(Math.Max(-1f, Math.Min(1f, noseUp))) * degrees, (float)Math.Atan2(-rightUp, roofUp) * degrees, heading < 0f ? heading + 360f : heading);
        }
    }

    /// <summary>The way through one point of the screen, in the camera's own space: right, up and, being behind it, back.</summary>
    internal static class Sight
    {
        /// <param name="upright">The camera's field of view from bottom to top, in degrees.</param>
        public static (float X, float Y, float Z) Through(float mouseX, float mouseY, float width, float height, float upright)
        {
            float up = (float)Math.Tan(upright * Math.PI / 360.0);
            return ((2f * mouseX / width - 1f) * up * width / height, (2f * mouseY / height - 1f) * up, -1f);
        }

        /// <summary>The field of view that makes a picture this many times as large.</summary>
        public static float Zoomed(float upright, float times) => (float)(Math.Atan(Math.Tan(upright * Math.PI / 360.0) / times) * 360.0 / Math.PI);
    }

    /// <summary>The two things this plugin does on the HUD.</summary>
    internal static class HudRules
    {
        /// <summary>
        /// Where the crew system's list goes, as a part of the screen's height. The HUD's block ends at 147 of 1080 lines: its panel
        /// begins 59 lines above the screen, and the bar with the charge is 161 lines down on it and 45 high.
        /// </summary>
        public const float Below = 0.145f;

        /// <summary>Whether that list is still where the crew system puts it, on top of the HUD's countermeasures.</summary>
        public static bool Covers(float across, float down) => across >= 1f && down <= 0f;

        /// <summary>What stands beside the countermeasures, or nothing when the pilot has them and is this player.</summary>
        /// <param name="holder">The seat of whoever has them, or nothing when it's the pilot.</param>
        /// <param name="mine">It's this player.</param>
        /// <param name="flies">This player has the pilot's seat.</param>
        /// <param name="ai">The pilot is the game's.</param>
        public static string Holder(string holder, bool mine, bool flies, bool ai) =>
            mine ? (flies ? "" : "YOUR CONTROL") : holder.Length > 0 ? holder + " CONTROL" : ai ? "AI PILOT CONTROL" : "PILOT CONTROL";
    }

    /// <summary>Which keys this plugin may have.</summary>
    internal static class KeyRules
    {
        /// <summary>
        /// Who already has a key, or null when it's free. The game and every other plugin go first, and of this plugin's own
        /// settings the first in the list.
        /// </summary>
        /// <param name="key">The key's number, 0 for none.</param>
        public static string? Owner(int key, IEnumerable<(string Who, int Key)> taken)
        {
            if (key != 0)
                foreach ((string who, int other) in taken)
                    if (other == key)
                        return who;
            return null;
        }

        /// <summary>
        /// Whether a key that's down belongs to somebody else's combination right now, such as Ctrl, Shift and C. The same key alone is
        /// free then, but it mustn't do anything of ours while the others are down with it.
        /// </summary>
        /// <param name="combinations">A key, and what goes with it: for each of the others, the keys that will do, such as either Ctrl.</param>
        public static bool Combined(int key, IReadOnlyList<(int Key, int[][] With)> combinations, Func<int, bool> down)
        {
            foreach ((int with, int[][] others) in combinations)
                if (with == key && others.Length > 0 && Array.TrueForAll(others, any => Array.Exists(any, one => down(one))))
                    return true;
            return false;
        }

        /// <summary>The first of several sets of keys that has none in use yet, or the first of all if there's no such set.</summary>
        public static int FirstFree(IReadOnlyList<int[]> sets, IReadOnlyCollection<(string Who, int Key)> taken)
        {
            for (int set = 0; set < sets.Count; set++)
                if (!Array.Exists(sets[set], key => Owner(key, taken) != null))
                    return set;
            return 0;
        }

        /// <summary>A key's name as it's written on it: Unity calls the right Ctrl key RIGHTCONTROL, and the slash SLASH.</summary>
        public static string Label(string name)
        {
            switch (name)
            {
                case "LEFTBRACKET": return "[";
                case "RIGHTBRACKET": return "]";
                case "QUOTE": return "'";
                case "SEMICOLON": return ";";
                case "PAGEUP": return "PG UP";
                case "PAGEDOWN": return "PG DOWN";
                case "RETURN": return "ENTER";
            }
            foreach (string side in new[] { "LEFT", "RIGHT", "UP", "DOWN" })
                if (name.StartsWith(side, StringComparison.Ordinal) && name.Length > side.Length)
                    return side + " " + name.Substring(side.Length).Replace("CONTROL", "CTRL");
            return name == "SLASH" ? "/" : name == "BACKSLASH" ? "\\" : name == "PERIOD" ? "." : name == "COMMA" ? "," : name == "MINUS" ? "-" : name == "EQUALS" ? "=" : name.Replace("ALPHA", "").Replace("KEYPAD", "NUM ");
        }
    }
}
