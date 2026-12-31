using System;
using BepInEx.Configuration;
using HelmetSound;

namespace PilotRadio
{
    /// <summary>What can be set on the radio's page with the settings. Each of them is in the settings file too, and counts at once.</summary>
    internal static class SettingsList
    {
        private sealed class Line
        {
            public string Name = "", Hint = "";
            public Func<ConfigEntry<bool>>? Switch;
            public Func<ConfigEntry<float>>? Volume;
            /// <summary>Whether it has something to do now.</summary>
            public Func<bool> Counts = () => true;
        }

        private static bool Worn => HelmetSound.Plugin.On.Value;

        private static readonly Line[] Lines =
        {
            new Line { Name = "HELMET", Switch = () => HelmetSound.Plugin.On, Hint = "ENGINES, WIND AND GUNS AS THROUGH A FLIGHT HELMET" },
            new Line { Name = "PILOT BREATHING", Switch = () => HelmetSound.Plugin.Breathes, Counts = () => Worn, Hint = "YOUR OWN BREATH IN THE MASK, HARDER UNDER G" },
            new Line { Name = "HELMET VOLUME", Volume = () => HelmetSound.Plugin.Volume, Counts = () => Worn, Hint = "WHEEL: THE RUSH OF AIR AND THE BREATHING. CLICK: 100%" },
            new Line { Name = "BREATH VOLUME", Volume = () => HelmetSound.Plugin.Breathing, Counts = () => Worn && HelmetSound.Plugin.Breathes.Value, Hint = "WHEEL: ONLY THE BREATHING. CLICK: 100%" },
        };

        /// <summary>None at all where the helmet doesn't fit this version of the game.</summary>
        public static int Count => HelmetSound.Plugin.Works ? Lines.Length : 0;

        public static SetRow RowOf(int at)
        {
            Line line = Lines[at];
            return line.Switch != null ? new SetRow(line.Name, line.Switch().Value, line.Counts()) : new SetRow(line.Name, line.Volume!().Value, line.Counts());
        }

        public static string HintOf(int at) => Lines[at].Hint;

        /// <summary>A switch goes over to the other side, and a volume back to normal.</summary>
        public static void Press(int at)
        {
            if (Lines[at].Switch is Func<ConfigEntry<bool>> which)
                which().Value = !which().Value;
            else
                Lines[at].Volume!().Value = 1f;
        }

        /// <returns>False for a switch, which has nothing to turn.</returns>
        public static bool Turn(int at, float steps)
        {
            if (!(Lines[at].Volume is Func<ConfigEntry<float>> which))
                return false;
            which().Value = MenuLayout.Turned(which().Value, steps);
            return true;
        }
    }
}
