using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using Rewired;
using UnityEngine;

namespace PilotRadio
{
    /// <summary>
    /// A key to hold while talking, and beside it a button on a stick or throttle, by the name the game's own controls menu has for
    /// it. A button that the game uses itself is refused.
    /// </summary>
    internal sealed class TalkKey
    {
        private const string Learn = "learn";

        private readonly string _name;
        private readonly ConfigEntry<KeyCode>? _key;
        private readonly ConfigEntry<string> _button;
        private string _found = "";
        private Joystick? _stick;
        private int _id;
        private float _next;
        private bool _refused, _down;

        /// <param name="key">None for a button alone, beside a key that's looked after elsewhere.</param>
        public TalkKey(string name, KeyCode? key, string what)
        {
            _name = name;
            _key = key is KeyCode usual ? Settings.Take(Settings.Keys, name, usual, what) : null;
            _button = Settings.Take(Settings.Keys, name + "Button", "", "The same with a button on a stick or throttle. Empty: none. Write learn here, and the next button you press that the game doesn't use is stored.");
        }

        public bool Held => (Key != KeyCode.None && Input.GetKey(Key)) || (Find() && _stick!.GetButtonById(_id));

        /// <summary>It has gone down since this was asked last.</summary>
        public bool Pressed
        {
            get
            {
                bool held = Held, now = held && !_down;
                _down = held;
                return now;
            }
        }

        /// <summary>For the glass of the radio: what's written on the key, and the stick's button beside it.</summary>
        public string Short => Key == KeyCode.None && HasButton ? ButtonName : KeyNames.Of(Key.ToString()) + (HasButton ? " / " + ButtonName : "");

        /// <summary>The stick button as it's written in the settings, or nothing.</summary>
        public string Button => HasButton ? _button.Value.Trim() : "";

        public bool HasButton => _button.Value.Trim().Length > 0 && !Learning;

        private bool Learning => string.Equals(_button.Value.Trim(), Learn, StringComparison.OrdinalIgnoreCase);

        private string ButtonName => _button.Value.Substring(_button.Value.LastIndexOf(": ", StringComparison.Ordinal) is int at && at >= 0 ? at + 2 : 0).Trim().ToUpperInvariant();

        public void Use(KeyCode key)
        {
            if (_key != null)
                _key.Value = key;
        }

        public void NoButton() => _button.Value = "";

        /// <summary>For the hint in the log.</summary>
        public string Called => Key + (_button.Value.Trim().Length > 0 ? " or " + _button.Value.Trim() : "");

        public KeyCode Key => _key?.Value ?? KeyCode.None;

        /// <summary>Stores the button that goes down now, when the settings ask for that.</summary>
        /// <returns>What to tell the player, or null.</returns>
        public string? Listen() => Learning ? Catch(out _) : null;

        /// <summary>Stores the button of a stick or throttle that goes down now, unless it's in use.</summary>
        /// <returns>What to tell the player, or null while none does.</returns>
        public string? Catch(out bool stored)
        {
            stored = false;
            if (!ReInput.isReady)
                return null;
            foreach (Joystick stick in ReInput.controllers.Joysticks)
                foreach (ControllerElementIdentifier one in stick.ButtonElementIdentifiers)
                {
                    if (!stick.GetButtonDownById(one.id))
                        continue;
                    string full = stick.name + ": " + one.name;
                    string? owner = OwnerOf(stick, one.id);
                    foreach (TalkKey other in new[] { Settings.Talk, Settings.Intercom, Settings.MenuButton })
                        if (other != this && string.Equals(other._button.Value.Trim(), full, StringComparison.OrdinalIgnoreCase))
                            owner = "for the " + other._name;
                    if (string.Equals(CrewStations.StickButton.Wanted, full, StringComparison.OrdinalIgnoreCase))
                        owner = "for taking over targets";
                    if (owner != null)
                        return $"{one.name.ToUpperInvariant()} IS {owner.ToUpperInvariant()}. PRESS ANOTHER ONE";
                    _button.Value = full;
                    stored = true;
                    return $"{_name.ToUpperInvariant()} IS ON {one.name.ToUpperInvariant()} NOW";
                }
            return null;
        }

        /// <summary>Looks for the stick only when it isn't there already. Two sticks of one name can't be told apart, so neither is used.</summary>
        private bool Find()
        {
            string wanted = _button.Value.Trim();
            bool same = _found == wanted;
            if (same && _stick != null && _stick.isConnected)
                return !_refused;
            _stick = null;
            _found = wanted;
            if (wanted.Length == 0 || Learning || !ReInput.isReady || (same && Time.unscaledTime < _next))
                return false;
            _next = Time.unscaledTime + 2f;
            int found = 0;
            foreach (Joystick stick in ReInput.controllers.Joysticks)
                foreach (ControllerElementIdentifier one in stick.ButtonElementIdentifiers)
                    if (string.Equals(stick.name + ": " + one.name, wanted, StringComparison.OrdinalIgnoreCase))
                    {
                        found++;
                        _stick = stick;
                        _id = one.id;
                    }
            if (found != 1)
                _stick = null;
            string? owner = _stick == null ? null : OwnerOf(_stick, _id);
            _refused = owner != null;
            if (_refused)
                Plugin.Log.LogWarning($"{_name}Button = {wanted} isn't used: it's {owner}.");
            return _stick != null && !_refused;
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

        /// <summary>Everyone else who has one of these keys, for the log. Talking still works then, but the other thing happens too.</summary>
        public static List<string> Clashes(params (string Name, KeyCode Key)[] ours)
        {
            var clashes = new List<string>();
            foreach ((string who, KeyCode key) in Others())
                foreach ((string name, KeyCode own) in ours)
                    if (key != KeyCode.None && key == own)
                        clashes.Add($"{own} is for {name}, and also {who}");
            return clashes;
        }

        /// <summary>What else happens with a key, in the game or in another mod, or null.</summary>
        public static string? UserOf(KeyCode key)
        {
            foreach ((string who, KeyCode theirs) in Others())
                if (theirs == key)
                    return who;
            return null;
        }

        private static IEnumerable<(string Who, KeyCode Key)> Others()
        {
            if (ReInput.isReady && GameManager.playerInput != null)
                foreach (ControllerMap map in GameManager.playerInput.controllers.maps.GetAllMaps(ControllerType.Keyboard))
                    foreach (ActionElementMap one in map.AllMaps)
                        if (one.modifierKey1 == ModifierKey.None)
                            yield return ("the game's " + (ReInput.mapping.GetAction(one.actionId)?.name ?? "own control"), one.keyCode);
            // The mouse's own buttons, from the third one on. Rewired counts them after the mouse's three ways to move.
            if (ReInput.isReady && GameManager.playerInput != null)
                foreach (ControllerMap map in GameManager.playerInput.controllers.maps.GetAllMaps(ControllerType.Mouse))
                    foreach (ActionElementMap one in map.AllMaps)
                        if (one.elementType == ControllerElementType.Button && one.elementIdentifierId >= 3 && one.elementIdentifierId <= 9)
                            yield return ("the game's " + (ReInput.mapping.GetAction(one.actionId)?.name ?? "own control"), KeyCode.Mouse0 + (one.elementIdentifierId - 3));
            // Where one of the crew's keys was in use at boarding, another took its place.
            foreach ((string who, KeyCode key) in CrewStations.Keys.InPlace())
                yield return (who, key);
            foreach (KeyValuePair<string, PluginInfo> plugin in Chainloader.PluginInfos)
            {
                if (plugin.Value.Instance == null)
                    continue;
                ConfigFile config = plugin.Value.Instance.Config;
                foreach (ConfigDefinition definition in config.Keys)
                {
                    // The radio's own are looked after where one is set. The rest of this mod's count like anybody else's.
                    if (plugin.Key == CrewCore.Mod.Id && definition.Section == Settings.Keys)
                        continue;
                    object value = config[definition].BoxedValue;
                    if (value is KeyCode key)
                        yield return ($"{plugin.Value.Metadata.Name}'s {definition.Key}", key);
                    else if (value is KeyboardShortcut shortcut && new List<KeyCode>(shortcut.Modifiers).Count == 0)
                        yield return ($"{plugin.Value.Metadata.Name}'s {definition.Key}", shortcut.MainKey);
                }
            }
        }
    }
}
