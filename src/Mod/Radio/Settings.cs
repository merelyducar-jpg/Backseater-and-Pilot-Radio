using System;
using System.IO;
using BepInEx.Configuration;
using UnityEngine;

namespace PilotRadio
{
    /// <summary>The radio's part of the settings file. Whoever had the radio on its own keeps their keys, volumes and mutes: they're taken over once.</summary>
    internal static class Settings
    {
        /// <summary>The three sections. The first one is how a file is told that has had the radio before.</summary>
        public const string Keys = "Radio keys", Radio = "Radio", Sound = "Radio sound", Lines = "Radio on the screen";

        public static TalkKey Talk = null!, Intercom = null!, MenuButton = null!;
        public static ConfigEntry<KeyCode> Hear = null!, Menu = null!;
        public static ConfigEntry<bool> On = null!, Range = null!, Lost = null!, Jamming = null!, Show = null!, AlwaysOn = null!, Tap = null!, Combat = null!, VoiceOnly = null!;
        public static ConfigEntry<string> Microphone = null!, Muted = null!, Volumes = null!;
        public static ConfigEntry<float> Volume = null!, CrewVolume = null!, Static = null!, Cockpit = null!, Ease = null!, Left = null!, Top = null!, MenuLeft = null!, MenuTop = null!, MenuSize = null!;

        private static ConfigFile _config = null!;
        private static ConfigFile? _older;

        /// <summary>Whether the radio has that button of a stick or throttle.</summary>
        public static bool Uses(string button) => Plugin.On && System.Array.Exists(new[] { Talk, Intercom, MenuButton }, key => string.Equals(key.Button, button, System.StringComparison.OrdinalIgnoreCase));

        /// <param name="older">The file of the radio that was a mod of its own, in the same folder. It's only read.</param>
        public static void Bind(ConfigFile config, string older)
        {
            _config = config;
            string file = Path.Combine(Path.GetDirectoryName(config.ConfigFilePath) ?? "", older), before = "";
            bool first = !File.Exists(config.ConfigFilePath) || !File.ReadAllText(config.ConfigFilePath).Contains("[" + Keys + "]");
            _older = null;
            if (first && File.Exists(file))
                try
                {
                    before = "\n" + File.ReadAllText(file).Replace("\r", "");
                    _older = new ConfigFile(file, false) { SaveOnConfigSet = false };
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"The settings of the separate radio can't be read, so the radio starts with the usual ones: {e.Message}");
                    before = "";
                    _older = null;
                }

            On = config.Bind(Radio, "On", true, "Off: no radio on this PC. The microphone is never opened then, and nobody is heard.");
            Talk = new TalkKey("Talk", KeyCode.CapsLock, "Hold to talk to everyone on your side. Easier to set on the radio: click the key on its glass.");
            Intercom = new TalkKey("Intercom", KeyCode.Z, "Hold to talk to the others in your aircraft. A short tap switches it to always on, and back.");
            Tap = Take(Keys, "TapForAlwaysOn", true, "Off: a tap on the intercom's key does nothing.");
            Hear = Take(Keys, "HearYourself", KeyCode.F11, "Hold it and say something. When you let go, you hear how the others hear you on the radio. Nobody else hears it, and it works in the menu too.");
            Menu = Take(Keys, "Radio", KeyCode.U, "Takes the radio out and puts it away: a knob each for how loud the radio and the intercom are. The mouse is for the radio while it's out.");
            MenuButton = new TalkKey("Radio", null, "");
            AlwaysOn = Take(Radio, "IntercomAlwaysOn", false, "On: the intercom opens by itself when you speak. Only while the game has the keyboard, and never on the radio.");
            VoiceOnly = Take(Radio, "IntercomVoiceOnly", true, "On: only a voice opens the intercom while it's always on, and breathing, keys or the game from the loudspeakers don't. Off: everything opens it that's louder than your room, if it doesn't recognize your voice.");
            Range = Take(Radio, "Range", true, "On: calls from far away, from below the horizon or from behind a hill come in with static. Off: every call is clear.");
            Lost = Take(Radio, "LoseContact", false, "On: a call from too far away can get lost altogether. Off: it always stays just about readable.");
            Jamming = Take(Radio, "Jamming", true, "On: while your aircraft is being jammed, the jammer is on your radio too.");
            Combat = Take(Radio, "Combat", true, "On: your own gun, what you launch and what hits you is heard behind your voice while you talk, with the game's own sounds. And a call ends in static when your plane is destroyed.");
            Microphone = Take(Sound, "Microphone", "", "The microphone to use, or a part of its name. Empty: the one Windows uses. Easier to set on the radio: MIC, and a click on one of them.");
            Ease = Take(Sound, "VoiceEase", 1f, "How easily your voice opens the intercom while it's always on. More if it misses words, less if your room opens it.", 0.3f, 4f);
            Volume = Louder("RadioVolume", "TeamVolume", "How loud your team is on the radio. 1 is normal. The game's own volume for its interface counts too.", before);
            CrewVolume = Louder("IntercomVolume", "CrewVolume", "How loud the others in your aircraft are.", before);
            Static = Take(Sound, "Static", 1f, "How much static there is. 1 is as in a real recording.", 0f, 1.5f);
            Cockpit = Take(Sound, "CockpitNoise", 1f, "How much of your own cockpit the others hear behind your voice. 1 is as in a real recording.", 0f, 1.5f);
            Muted = Take(Sound, "Muted", "", "The players you don't hear, by their Steam number. The radio does this for you: PLAYERS, and a click on a name. Empty: everybody is heard.");
            Volumes = Take(Sound, "PlayerVolumes", "", "How loud each player is for you, by their Steam number: number=0.5 is half as loud. The radio does this for you: PLAYERS, and the wheel over a name. Empty: everybody as usual.");
            Show = Take(Lines, "Show", true, "Who is on which radio, in small letters, only while someone talks.", "Display");
            Left = Take(Lines, "Left", 0.015f, "Where that is: 0 is the left edge of the screen, 1 the right one.", 0f, 0.95f, "Display");
            Top = Take(Lines, "Top", 0.42f, "And 0 is the upper edge, 1 the lower one.", 0f, 0.95f, "Display");
            MenuLeft = Take(Lines, "RadioLeft", 0.06f, "Where the radio is when it's out. Drag it by its housing to move it.", 0f, 1f, "Display");
            MenuTop = Take(Lines, "RadioTop", 0.22f, "And how far down.", 0f, 1f, "Display");
            MenuSize = Take(Lines, "RadioSize", 0.9f, "How large it is.", 0.4f, 1.6f, "Display");
            if (_older != null)
                Plugin.Log.LogInfo("Your settings from the separate radio have been taken over.");
            _older = null;
        }

        /// <param name="section">With "Radio" in front. The radio on its own had the same names without it.</param>
        /// <param name="old">What the section was called there, where it's more than that.</param>
        public static ConfigEntry<T> Take<T>(string section, string name, T usual, string what, string? old = null) => Take(section, name, usual, new ConfigDescription(what), old);

        private static ConfigEntry<float> Take(string section, string name, float usual, string what, float least, float most, string? old = null) =>
            Take(section, name, usual, new ConfigDescription(what, new AcceptableValueRange<float>(least, most)), old);

        private static ConfigEntry<T> Take<T>(string section, string name, T usual, ConfigDescription what, string? old)
        {
            ConfigEntry<T> entry = _config.Bind(section, name, usual, what);
            if (_older != null)
                entry.Value = _older.Bind(old ?? (section == Keys ? "Keys" : section == Sound ? "Sound" : section), name, usual).Value;
            return entry;
        }

        /// <summary>
        /// Everything got louder in the radio's 0.7.0, so a volume from before means something else now. Whoever had turned it up has normal, which is as
        /// loud as the most was, and whoever had turned it down keeps about what they had.
        /// </summary>
        /// <param name="before">The older file as text, or nothing.</param>
        private static ConfigEntry<float> Louder(string old, string name, string what, string before)
        {
            ConfigEntry<float> volume = _config.Bind(Sound, name, 1f, new ConfigDescription(what, new AcceptableValueRange<float>(0f, 2f)));
            if (_older != null && before.Contains("\n" + name + " = "))
                volume.Value = _older.Bind("Sound", name, 1f).Value;
            else if (_older != null && before.Contains("\n" + old + " = "))
                volume.Value = MenuLayout.Since07(_older.Bind("Sound", old, 1f).Value);
            return volume;
        }
    }
}
