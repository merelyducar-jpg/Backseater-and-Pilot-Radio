using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using NuclearOption.MissionEditorScripts;
using Rewired;
using UnityEngine;

namespace CrewStations
{
    internal enum Control { Camera, Point, Missile, Map, Flight, Systems, ZoomOut, ZoomIn, Radars, Take, Previous, Next, Lock, Filter, BackSeat, Jam, JamMode, List }

    /// <summary>
    /// The optional keys. A key that the game or another plugin already uses isn't taken over: some have others to fall back on,
    /// the rest are refused with a line in the log, and the settings file is where to pick another one.
    /// </summary>
    internal static class Keys
    {
        private static readonly Dictionary<Control, ConfigEntry<KeyCode>> Bound = new Dictionary<Control, ConfigEntry<KeyCode>>();
        private static readonly HashSet<Control> Refused = new HashSet<Control>();
        private static string _told = "";

        /// <summary>What to try when one of the usual keys is in use. Those in one line only change together, and never once somebody has picked their own.</summary>
        private static readonly (Control[] Keys, KeyCode[][] Others)[] Spare =
        {
            (new[] { Control.Previous, Control.Next }, new[] { new[] { KeyCode.Comma, KeyCode.Period }, new[] { KeyCode.LeftBracket, KeyCode.RightBracket }, new[] { KeyCode.PageUp, KeyCode.PageDown } }),
            (new[] { Control.Jam }, new[] { new[] { KeyCode.I }, new[] { KeyCode.U }, new[] { KeyCode.Y } }),
            (new[] { Control.JamMode }, new[] { new[] { KeyCode.RightBracket }, new[] { KeyCode.Insert }, new[] { KeyCode.Semicolon } }),
            (new[] { Control.List }, new[] { new[] { KeyCode.LeftBracket }, new[] { KeyCode.Z }, new[] { KeyCode.End }, new[] { KeyCode.Equals }, new[] { KeyCode.Backspace } }),
        };

        /// <summary>Those that are in use instead since the last boarding.</summary>
        private static readonly Dictionary<Control, KeyCode> Instead = new Dictionary<Control, KeyCode>();

        public static void Bind(ConfigFile config)
        {
            void Key(Control control, KeyCode key, string what) => Bound[control] = config.Bind("Keys", control.ToString(), key, what + " None: no key.");
            Key(Control.Camera, KeyCode.C, "The CAM key under the right-hand display: opens a camera picture, and goes back to the page before it.");
            Key(Control.Point, KeyCode.LeftAlt, "Mouse pointer on and off, in every crew seat that doesn't fly: press it to point at the displays and their keys with the mouse, and press it again to give the mouse back to the game. Your trigger goes on working in between, unless it's a mouse button.");
            Key(Control.Missile, KeyCode.J, "As crew in any aircraft: locks the nearest radar-guided missile, for the jammer. Press it again for the next one. It never fires anything. Only where the host allows automatic jamming.");
            Key(Control.Map, KeyCode.None, "The MAP key. After you've moved the map by hand, the first press brings it back to your aircraft. For the specialist in the Medusa: their own two pages, or the radar scope and the rest that the screens have otherwise.");
            Key(Control.Flight, KeyCode.None, "The FLT key.");
            Key(Control.Systems, KeyCode.None, "The SYS key.");
            Key(Control.ZoomOut, KeyCode.None, "The minus key.");
            Key(Control.ZoomIn, KeyCode.None, "The plus key.");
            Key(Control.Radars, KeyCode.None, "Rings around known radars on this map only.");
            Key(Control.Take, KeyCode.O, "In any aircraft with a crew, for the pilot and for the crew: takes over the targets of the others aboard onto your own list. It takes them from whoever comes first and has some: the pilot, then the WSO or copilot, then any other seat. What you had locked stays locked. It never fires anything.");
            Key(Control.Previous, KeyCode.LeftArrow, "The specialist, in the left back seat of the Medusa, and in the Alkyon and the Chicane on the list of targets: goes to the previous hostile contact on your map. It only looks, and neither locks nor fires.");
            Key(Control.Next, KeyCode.RightArrow, "The same seats: goes to the next one. The first press takes the nearest.");
            Key(Control.Lock, KeyCode.RightControl, "The same seats: locks that contact on your own list of targets, or lets it go. It never fires anything.");
            Key(Control.Filter, KeyCode.Slash, "The same seats: goes through all hostile contacts, only known radars, only aircraft, or only the rest. With the list open it goes through the buttons there.");
            Key(Control.BackSeat, KeyCode.F7, "With Solo on, under Test: takes your view to the specialist's seat of the Medusa you fly, and back. You keep the controls. Single-player missions only.");
            // Not a Shift key: Windows offers Sticky Keys after five presses in a row, and takes the player out of the game for that.
            Key(Control.Jam, KeyCode.P, "The specialist, while the pilot has handed them the jammer: switches it on, and off again. It keeps jamming by itself in between, the way the JAM page is set.");
            Key(Control.JamMode, KeyCode.Backslash, "The specialist: goes through the jammer's three modes. ONE has every pod on the newest locked target, SPLIT gives each pod its own, and AUTO goes for radar-guided missiles on their way.");
            Key(Control.List, KeyCode.Quote, "Opens the list of targets, TGT, and closes it again: beside the specialist's map in the Medusa, and in place of the map in the Alkyon. The Chicane's gunner has it on a monitor of its own. It shows every hostile contact on your own map, with a box to lock each one.");
            StickButton.Bind(config);
        }

        private static KeyCode KeyOf(Control control) => Instead.TryGetValue(control, out KeyCode key) ? key : Bound[control].Value;

        /// <summary>The game's combinations and other plugins', such as Ctrl, Shift and C for Eject, since the last boarding.</summary>
        private static readonly List<(int Key, int[][] With)> Combinations = new List<(int, int[][])>();

        public static bool Down(Control control) => !Refused.Contains(control) && KeyOf(control) != KeyCode.None && Input.GetKeyDown(KeyOf(control)) && Alone(control);

        public static bool Held(Control control) => !Refused.Contains(control) && KeyOf(control) != KeyCode.None && Input.GetKey(KeyOf(control)) && Alone(control);

        private static bool Alone(Control control) => Combinations.Count == 0 || !KeyRules.Combined(Which(control), Combinations, key => Input.GetKey((KeyCode)key));

        /// <summary>The key's own number, 0 for none.</summary>
        public static int Which(Control control) => (int)KeyOf(control);

        /// <summary>What the key is called, for a hint, or nothing when it can't be used.</summary>
        public static string Name(Control control) => Refused.Contains(control) || KeyOf(control) == KeyCode.None ? "" : KeyOf(control).ToString().ToUpperInvariant();

        /// <summary>The same as it's written on the key.</summary>
        public static string Label(Control control) => KeyRules.Label(Name(control));

        /// <summary>Nothing else wants the keyboard or the mouse: no chat, menu, full map, radial menu or crew window.</summary>
        public static bool Free =>
            Application.isFocused && !CrewCore.Typing.On && !Pointer.OthersWantCursor && !DynamicMap.mapMaximized && !CrewMod.WindowOpen
            && !GameplayUI.GameIsPaused && GameManager.flightControlsEnabled && !RadialMenuMain.IsInUse();

        /// <summary>The same for a key that also works with the full map open, where it's needed as much.</summary>
        public static bool FreeOnMap => !DynamicMap.mapMaximized ? Free
            : Application.isFocused && !CrewCore.Typing.On && !CrewMod.WindowOpen && !GameplayUI.GameIsPaused && !RadialMenuMain.IsInUse();

        /// <summary>At every boarding, because bindings can change between flights.</summary>
        public static void Check()
        {
            Refused.Clear();
            Instead.Clear();
            Combinations.Clear();
            foreach ((string _, int key, int[][] with) in Others())
                if (with.Length > 0 && key != 0)
                    Combinations.Add((key, with));
            var taken = new List<(string, int)>(Taken());
            foreach ((Control[] keys, KeyCode[][] others) in Spare)
            {
                if (!Array.TrueForAll(keys, key => Bound[key].Value == (KeyCode)Bound[key].DefaultValue))
                    continue;
                var sets = new List<int[]> { Array.ConvertAll(keys, key => (int)Bound[key].Value) };
                foreach (KeyCode[] other in others)
                    sets.Add(Array.ConvertAll(other, key => (int)key));
                // Nor one that this plugin uses for something else.
                var used = new List<(string, int)>(taken);
                foreach (Control own in Bound.Keys)
                    if (Array.IndexOf(keys, own) < 0)
                        used.Add(("this plugin's " + own, (int)KeyOf(own)));
                int set = KeyRules.FirstFree(sets, used);
                for (int i = 0; set > 0 && i < keys.Length; i++)
                    Instead[keys[i]] = (KeyCode)sets[set][i];
            }
            var lines = new List<string>();
            foreach (KeyValuePair<Control, ConfigEntry<KeyCode>> pair in Bound)
            {
                KeyCode key = KeyOf(pair.Key);
                // Unity counts the buttons of sticks in its own way, so nobody could tell whether the game uses that one.
                bool stick = pair.Key == Control.Take && key >= KeyCode.JoystickButton0;
                if (stick || KeyRules.Owner((int)key, taken) is string)
                {
                    Refused.Add(pair.Key);
                    lines.Add($"{pair.Key} = {key} is refused, {(stick ? "a stick or throttle button goes into TakeButton" : KeyRules.Owner((int)key, taken) + " has it")}");
                }
                else if (key != KeyCode.None)
                {
                    lines.Add($"{pair.Key} = {key}{(Instead.ContainsKey(pair.Key) ? $" instead of {pair.Value.Value}" : "")}");
                    taken.Add(("this plugin's " + pair.Key, (int)key));
                }
            }
            foreach ((string who, int key, int[][] with) in Others())
                if (with.Length > 0 && key != 0 && lines.Exists(line => line.Contains($" = {(KeyCode)key}")))
                    lines.Add($"{who} has {(KeyCode)key} only together with {with.Length} more");
            string told = string.Join(", ", lines);
            if (told != _told)
                Plugin.Log.Log(Refused.Count > 0 ? BepInEx.Logging.LogLevel.Warning : BepInEx.Logging.LogLevel.Info, "Keys: " + told + ".");
            _told = told;
        }

        /// <summary>Who else has this key by now, or null. Bindings can change in the middle of a flight.</summary>
        public static string? Owner(Control control) => KeyRules.Owner(Which(control), new List<(string, int)>(Taken()));

        /// <summary>The keys that are in use instead of the usual ones since the last boarding.</summary>
        public static IEnumerable<(string, KeyCode)> InPlace()
        {
            foreach (KeyValuePair<Control, KeyCode> one in Instead)
                yield return ($"{CrewCore.Mod.Name}'s {one.Key}", one.Value);
        }

        /// <summary>Every key that somebody else has for itself. One that only counts together with others, such as Ctrl, isn't taken.</summary>
        private static IEnumerable<(string, int)> Taken()
        {
            foreach ((string who, int key, int[][] with) in Others())
                if (with.Length == 0)
                    yield return (who, key);
        }

        private static IEnumerable<(string Who, int Key, int[][] With)> Others()
        {
            if (ReInput.isReady && GameManager.playerInput != null)
                foreach (ControllerMap map in GameManager.playerInput.controllers.maps.GetAllMaps(ControllerType.Keyboard))
                    foreach (ActionElementMap one in map.AllMaps)
                        yield return ("the game's " + (ReInput.mapping.GetAction(one.actionId)?.name ?? "own control"), (int)one.keyCode, With(one.modifierKey1, one.modifierKey2, one.modifierKey3));
            foreach (KeyValuePair<string, PluginInfo> plugin in Chainloader.PluginInfos)
            {
                if (plugin.Value.Instance == null)
                    continue;
                ConfigFile config = plugin.Value.Instance.Config;
                foreach (ConfigDefinition definition in config.Keys)
                {
                    // Of this mod's own only the other parts' count: the crew's keys, the radio's, and the one for the log.
                    if (plugin.Key == Plugin.Id && ((definition.Section == "Keys" && Enum.IsDefined(typeof(Control), definition.Key)) || (definition.Section == PilotRadio.Settings.Keys && !PilotRadio.Plugin.On)))
                        continue;
                    // The mouse aim mod has O for the distance of its outside view, alone in single-player. Taking over takes a crew.
                    if (plugin.Key == "local.noteam.mouseaim.compass" && definition.Key == "ViewKey")
                        continue;
                    object value = config[definition].BoxedValue;
                    if (value is KeyCode key)
                        yield return ($"{plugin.Value.Metadata.Name}'s {definition.Key}", (int)key, new int[0][]);
                    else if (value is KeyboardShortcut shortcut)
                        yield return ($"{plugin.Value.Metadata.Name}'s {definition.Key}", (int)shortcut.MainKey, new List<KeyCode>(shortcut.Modifiers).ConvertAll(with => new[] { (int)with }).ToArray());
                }
            }
        }

        /// <summary>The keys that will do for each of the game's own modifiers.</summary>
        private static int[][] With(params ModifierKey[] modifiers)
        {
            var with = new List<int[]>();
            foreach (ModifierKey one in modifiers)
                if (one == ModifierKey.Control)
                    with.Add(new[] { (int)KeyCode.LeftControl, (int)KeyCode.RightControl });
                else if (one == ModifierKey.Shift)
                    with.Add(new[] { (int)KeyCode.LeftShift, (int)KeyCode.RightShift });
                else if (one == ModifierKey.Alt)
                    with.Add(new[] { (int)KeyCode.LeftAlt, (int)KeyCode.RightAlt, (int)KeyCode.AltGr });
                else if (one == ModifierKey.Command)
                    with.Add(new[] { (int)KeyCode.LeftCommand, (int)KeyCode.RightCommand, (int)KeyCode.LeftWindows, (int)KeyCode.RightWindows });
            return with.ToArray();
        }
    }
}
