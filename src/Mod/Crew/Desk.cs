using System.Collections.Generic;
using NuclearOption.MissionEditorScripts;
using Rewired;
using UnityEngine;

namespace CrewCore
{
    /// <summary>
    /// The mouse, while something of this mod has it. The game reads it through Rewired, where that one device is switched off for as
    /// long as anybody here wants it: the pointer in the cockpit, the radio on the screen, or both.
    /// </summary>
    internal static class MouseLoan
    {
        private static readonly HashSet<string> Holders = new HashSet<string>();
        /// <summary>Those that are done with it, but a button is still down. The game would take that for the trigger.</summary>
        private static readonly HashSet<string> Leaving = new HashSet<string>();
        private static Mouse? _mouse;

        public static void Take(string who)
        {
            Holders.Add(who);
            Leaving.Remove(who);
            Mouse? mouse = ReInput.isReady ? ReInput.controllers.Mouse : null;
            if (_mouse != null || mouse == null || !mouse.enabled)
                return;
            mouse.enabled = false;
            _mouse = mouse;
        }

        /// <summary>The game has it back when nobody else here has it any more.</summary>
        public static void Give(string who)
        {
            Leaving.Remove(who);
            if (!Holders.Remove(who) || Holders.Count > 0)
                return;
            if (_mouse != null)
                _mouse.enabled = true;
            _mouse = null;
        }

        public static bool Has(string who) => Holders.Contains(who);

        /// <summary>The same once no mouse button is down any more, so the last click isn't a shot.</summary>
        public static void GiveSoon(string who)
        {
            if (Holders.Contains(who))
                Leaving.Add(who);
        }

        /// <summary>Every frame, outside of everything that can fail and rest, so the mouse always comes back.</summary>
        public static void Tick()
        {
            if (Leaving.Count == 0 || Pressed)
                return;
            foreach (string who in new List<string>(Leaving))
                Give(who);
        }

        /// <summary>A mouse button is down, or has come up in this very frame.</summary>
        public static bool Pressed
        {
            get
            {
                for (int button = 0; button < 3; button++)
                    if (Input.GetMouseButton(button) || Input.GetMouseButtonUp(button))
                        return true;
                return false;
            }
        }
    }

    /// <summary>The keyboard is for writing now: in the chat, or because the radio waits for a new key. Then a key means nothing else.</summary>
    internal static class Typing
    {
        public static bool On => InputFieldChecker.InsideInputField || PilotRadio.Recorder.Busy;
    }
}
