using System;
using UnityEngine;

namespace PilotRadio
{
    /// <summary>
    /// The player's microphone. It's opened when a match with the radio begins, because opening it takes a moment that would cost the
    /// first words. While no key is down, what comes in is thrown away at once.
    /// </summary>
    internal static class Mic
    {
        private static AudioClip? _clip;
        private static string? _device;
        private static Resampler? _down;
        private static float[] _part = new float[0];
        private static int _at, _rate;
        private static float _retry, _moved, _opened;
        /// <summary>Seconds without anything new after which a microphone counts as gone.</summary>
        private const float Still = 3f;
        private static bool _used;

        /// <summary>How well it's set, from what comes in while somebody talks.</summary>
        public static readonly MicCheck Check = new MicCheck();

        /// <summary>Whether sound really comes in.</summary>
        public static bool Works => _clip != null && Time.unscaledTime - _moved < 1.5f;

        public static void Open()
        {
            if (_clip != null || Time.unscaledTime < _retry)
                return;
            _retry = Time.unscaledTime + 3f;
            string[] devices = Microphone.devices;
            if (devices.Length == 0)
            {
                Plugin.Log.LogWarning("There's no microphone. In Windows, look at Settings, Privacy & security, Microphone, and let desktop apps use it.");
                return;
            }
            string wanted = Settings.Microphone.Value.Trim();
            int found = MicCheck.Find(devices, wanted);
            _device = found < 0 ? null : devices[found];
            if (wanted.Length > 0 && _device == null)
                Plugin.Log.LogWarning($"No microphone is called \"{wanted}\", so the one Windows uses is taken.");
            Microphone.GetDeviceCaps(_device, out int low, out int high);
            AudioClip clip = Microphone.Start(_device, true, 1, high == 0 ? 48000 : Mathf.Clamp(48000, Math.Max(low, 1), high));
            if (clip == null)
            {
                Plugin.Log.LogWarning("The microphone can't be opened.");
                return;
            }
            _rate = clip.frequency;
            _part = new float[Math.Max(1, _rate / 100)];
            // Last, because it says that everything above is there.
            _clip = clip;
            _down = null;
            _moved = _opened = Time.unscaledTime;
            Drop();
            Plugin.Log.LogInfo($"Microphone: {(_device == null ? "the one Windows uses" : Nameless(_device))} at {_rate} Hz. There {(devices.Length == 1 ? "is" : "are")}: {string.Join(" | ", Array.ConvertAll(devices, Nameless))}.");
        }

        /// <summary>A headset is often called after whoever it belongs to, and that's nobody's business in a log.</summary>
        internal static string Nameless(string device) => System.Text.RegularExpressions.Regex.Replace(device, @"[^\s(]+['\u2019]s\s+", "");

        public static void Close()
        {
            if (_clip == null)
                return;
            Microphone.End(_device);
            _clip = null;
        }

        /// <summary>Another one, from the radio's list. If one is open now, this one opens in its place at once, and otherwise the next time one is needed.</summary>
        /// <param name="device">Its name, or nothing for the one Windows uses.</param>
        public static void Use(string device)
        {
            Settings.Microphone.Value = device;
            Close();
            Check.Forget();
            _retry = 0f;
            Plugin.Log.LogInfo($"Another microphone was chosen: {(device.Length == 0 ? "the one Windows uses" : Nameless(device))}.");
        }

        /// <summary>Throws away what has come in so far.</summary>
        public static void Drop()
        {
            if (_clip == null)
                return;
            int now = Microphone.GetPosition(_device);
            if (now != _at)
                _moved = Time.unscaledTime;
            _at = now;
            // It has stopped, such as a headset that was unplugged. It's looked for again, also while nobody talks.
            if ((!Microphone.IsRecording(_device) && Time.unscaledTime - _opened > 1f) || Time.unscaledTime - _moved > Still)
            {
                Close();
                return;
            }
            // The last call's end mustn't be the next one's beginning.
            if (_down == null || _used)
                _down = new Resampler(_rate, Sound.Rate);
            _used = false;
        }

        /// <summary>What's new, at 16 kHz.</summary>
        /// <returns>How much there was. There may be more when the array is full.</returns>
        public static int Read(float[] into)
        {
            if (_clip == null)
                return 0;
            if (!Microphone.IsRecording(_device))
            {
                // Unplugged. It's looked for again.
                Close();
                return 0;
            }
            int now = Microphone.GetPosition(_device), there = (now - _at + _clip.samples) % _clip.samples;
            if (there == 0 && Time.unscaledTime - _moved > Still)
            {
                Close();
                return 0;
            }
            for (; there >= _part.Length; there -= _part.Length)
            {
                _clip.GetData(_part, _at);
                _at = (_at + _part.Length) % _clip.samples;
                Check.Hear(_part, _part.Length, _rate);
                _down!.Write(_part, 0, _part.Length);
                _used = true;
                _moved = Time.unscaledTime;
            }
            return _down!.Read(into, 0, into.Length);
        }
    }
}
