using System;
using Rewired;
using UnityEngine;

namespace PilotRadio
{
    /// <summary>
    /// Sets another key for talking: the next key or stick button that goes down is taken. Meanwhile the game's own keyboard is switched
    /// off, so the key does nothing in the plane, and it comes back once no key is down any more. Escape or a click leaves everything as it was.
    /// </summary>
    internal static class Recorder
    {
        /// <summary>How long it waits for a key, how long the answer stays, and the longest that the game waits for its keyboard after that.</summary>
        private const float Patience = 10f, Stays = 5f, Longest = 2f;

        private static readonly KeyCode[] Usable = Array.FindAll((KeyCode[])Enum.GetValues(typeof(KeyCode)), Fits);

        private static TalkKey? _for;
        private static string _name = "", _answer = "";
        private static float _until, _back;
        private static KeyCode _again;
        private static Keyboard? _keyboard;
        private static int _ended = -9;

        public static bool On => _for != null;

        /// <summary>The same, and for a moment after it: the key that was just taken has gone down in this very frame, and means nothing else.</summary>
        public static bool Busy => On || Time.frameCount - _ended <= 1;

        /// <summary>The one that gets another key now.</summary>
        public static TalkKey? For => _for;

        /// <summary>What to tell the player on the glass, or nothing.</summary>
        public static string Line => Time.unscaledTime > _until ? "" : _answer;

        /// <summary>Not the two mouse buttons and the wheel, which the radio needs, nor Escape, the Windows key and the sticks. Those are asked by name.</summary>
        private static bool Fits(KeyCode key) => key != KeyCode.None && key != KeyCode.Escape && key != KeyCode.LeftWindows && key != KeyCode.RightWindows && key != KeyCode.LeftMeta && key != KeyCode.RightMeta
            && (key < KeyCode.Mouse0 || (key >= KeyCode.Mouse3 && key <= KeyCode.Mouse6));

        public static void Start(TalkKey key, string name)
        {
            _for = key;
            _name = name;
            _again = KeyCode.None;
            Ask($"KEY OR STICK BUTTON FOR {name}? ESC: AS IT WAS" + (key.HasButton ? ", DEL: NO BUTTON" : ""));
            Keyboard? keyboard = ReInput.isReady ? ReInput.controllers.Keyboard : null;
            if (_keyboard == null && keyboard != null && keyboard.enabled)
            {
                keyboard.enabled = false;
                _keyboard = keyboard;
            }
        }

        public static void Stop(string answer = "")
        {
            if (_for == null)
                return;
            _for = null;
            _ended = Time.frameCount;
            _answer = answer;
            _until = Time.unscaledTime + Stays;
            _back = Time.unscaledTime + Longest;
        }

        /// <summary>Every frame, also while the radio is put away.</summary>
        public static void Tick()
        {
            if (_for != null)
                Listen(_for);
            else if (_keyboard != null && (!Input.anyKey || Time.unscaledTime > _back))
                GiveBack();
        }

        /// <summary>After a fault: the keyboard always comes back.</summary>
        public static void Force()
        {
            Stop();
            GiveBack();
        }

        private static void GiveBack()
        {
            if (_keyboard != null)
                _keyboard.enabled = true;
            _keyboard = null;
        }

        private static void Ask(string what)
        {
            _answer = what;
            _until = Time.unscaledTime + Patience;
        }

        private static void Listen(TalkKey wanted)
        {
            if (Time.unscaledTime > _until || !Application.isFocused)
                Stop();
            else if (Input.GetKeyDown(KeyCode.Escape))
                Stop("NOTHING HAS CHANGED");
            else if (wanted.HasButton && Input.GetKeyDown(KeyCode.Delete))
            {
                wanted.NoButton();
                Stop($"{_name} HAS NO STICK BUTTON NOW");
            }
            else if (Array.Find(Usable, Input.GetKeyDown) is KeyCode key && key != KeyCode.None)
                Take(wanted, key);
            else if (wanted.Catch(out bool stored) is string news)
            {
                if (!stored)
                    Ask(news);
                else
                    Done(news);
            }
        }

        private static void Take(TalkKey wanted, KeyCode key)
        {
            string called = KeyNames.Of(key.ToString());
            string? ours = key == Settings.Menu.Value ? "THE RADIO ITSELF" : key == Settings.Hear.Value ? "THE RADIO CHECK" : wanted != Settings.Talk && key == Settings.Talk.Key ? "THE TEAM" : wanted != Settings.Intercom && key == Settings.Intercom.Key ? "THE INTERCOM" : null;
            if (ours != null)
                Ask($"{called} IS FOR {ours}. PRESS ANOTHER ONE");
            else if (key != wanted.Key && key != _again && TalkKey.UserOf(key) is string user)
            {
                // Some want it that way, so the second time it's taken.
                _again = key;
                Ask($"{called} IS ALSO {(user.Length > 26 ? user.Substring(0, 25) + "." : user).ToUpperInvariant()}. AGAIN: USE IT");
            }
            else
            {
                wanted.Use(key);
                Done($"HOLD {called} FOR {_name} NOW");
            }
        }

        private static void Done(string news)
        {
            Stop(news);
            // It's still down, and that's no call.
            Talk.Rest();
            Plugin.Log.LogInfo($"Keys: {news}.");
        }
    }
}
