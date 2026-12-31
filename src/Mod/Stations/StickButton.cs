using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Rewired;
using UnityEngine;

namespace CrewStations
{
    /// <summary>
    /// A button on a stick or throttle for taking over targets, by the names the game's own controls menu has for them. It's read
    /// the way the game reads it, so whether the game already uses that very button can be told for certain.
    /// </summary>
    internal static class StickButton
    {
        private const string Learn = "learn";

        private static ConfigEntry<string> _wanted = null!;
        private static string _found = "";
        private static Joystick? _stick;
        private static int _button;
        private static float _next;
        private static bool _refused;

        public static void Bind(ConfigFile config) =>
            _wanted = config.Bind("Keys", "TakeButton", "", "Taking over the targets of the others aboard with a button on a stick or throttle, besides the key. Empty: none. Write learn here, and the next free button you press in an aircraft with a crew is stored.");

        /// <summary>As it's written in the settings.</summary>
        public static string Wanted => _wanted == null ? "" : _wanted.Value.Trim();

        /// <summary>It's held now.</summary>
        public static bool Down => !_refused && Find() && _stick!.GetButtonById(_button);

        /// <summary>Another binding is another number.</summary>
        public static int Which => Find() ? _stick!.id * 1000 + _button + 1 : 0;

        /// <summary>What the pilot reads about it, or nothing without one.</summary>
        public static string Name => !_refused && Find() ? _wanted.Value.Trim() : "";

        /// <summary>What the game has that button for, or null when it's free.</summary>
        public static string? Owner() => Find() ? OwnerOf(_stick!, _button) : null;

        /// <summary>For the log, at the start of each time it can be used: whether it works, or why not.</summary>
        public static string Check()
        {
            _next = 0f;
            _refused = false;
            string wanted = _wanted.Value.Trim();
            if (wanted.Length == 0)
                return "no stick button";
            if (wanted == Learn)
                return "the next free stick button is learned";
            if (!Find())
                return $"no single stick has \"{wanted}\" now";
            string? owner = Owner();
            _refused = owner != null;
            return owner == null ? $"stick button \"{wanted}\"" : $"stick button \"{wanted}\" is refused, {owner} has it";
        }

        /// <summary>Stores the button that goes down now, when the settings ask for that and the game doesn't use it.</summary>
        /// <returns>What to tell the pilot, or null.</returns>
        public static string? Listen()
        {
            if (_wanted.Value.Trim() != Learn || !ReInput.isReady)
                return null;
            foreach (Joystick stick in ReInput.controllers.Joysticks)
                foreach (ControllerElementIdentifier one in stick.ButtonElementIdentifiers)
                {
                    if (!stick.GetButtonDownById(one.id))
                        continue;
                    if (OwnerOf(stick, one.id) is string owner)
                        return $"{one.name} is {owner}. Press another button for taking over targets.";
                    if (PilotRadio.Settings.Uses(stick.name + ": " + one.name))
                        return $"{one.name} is for the radio. Press another button for taking over targets.";
                    _wanted.Value = stick.name + ": " + one.name;
                    return $"Taking over targets is on {one.name} now.";
                }
            return null;
        }

        /// <summary>Looks for the stick only when it isn't there already. Two sticks of one name can't be told apart, so neither is used.</summary>
        private static bool Find()
        {
            string wanted = _wanted.Value.Trim();
            bool same = _found == wanted;
            if (same && _stick != null && _stick.isConnected)
                return true;
            _stick = null;
            _found = wanted;
            // One that isn't plugged in is looked for again now and then, not in every frame.
            if (wanted.Length == 0 || wanted == Learn || !ReInput.isReady || (same && Time.unscaledTime < _next))
                return false;
            _next = Time.unscaledTime + 2f;
            int found = 0;
            foreach (Joystick stick in ReInput.controllers.Joysticks)
                foreach (ControllerElementIdentifier one in stick.ButtonElementIdentifiers)
                    if (string.Equals(stick.name + ": " + one.name, wanted, StringComparison.OrdinalIgnoreCase))
                    {
                        found++;
                        _stick = stick;
                        _button = one.id;
                    }
            if (found != 1)
                _stick = null;
            return _stick != null;
        }

        private static string? OwnerOf(Joystick stick, int button)
        {
            if (GameManager.playerInput == null)
                return "one of the game's, whose controls can't be read";
            foreach (ControllerMap map in GameManager.playerInput.controllers.maps.GetAllMaps(ControllerType.Joystick))
                if (map.controllerId == stick.id)
                    foreach (ActionElementMap one in map.AllMaps)
                        if (one.elementType == ControllerElementType.Button && one.elementIdentifierId == button)
                            return "the game's " + (ReInput.mapping.GetAction(one.actionId)?.name ?? "own control");
            return null;
        }
    }
}
