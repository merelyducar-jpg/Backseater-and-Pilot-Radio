using System;

namespace PilotRadio
{
    /// <summary>What's to say about a microphone.</summary>
    internal enum MicState { Unknown, Good, Loud, Quiet, Silent }

    /// <summary>
    /// How well the microphone is set, from what it brings while it's open anyway. The radio evens out how loud people are, but what the
    /// microphone has already cut off at the top stays broken, and nobody hears that about themselves. Only numbers are kept. No game code.
    /// </summary>
    internal sealed class MicCheck
    {
        /// <summary>What's about the most a microphone can say. Three samples in a row up there have been cut off, one alone can be chance.</summary>
        private const float Top = 0.98f;
        private const int Flat = 3;
        /// <summary>The last three seconds of a voice, in parts of 20 ms, and how much of a voice it takes to say anything about it.</summary>
        private const int Memory = 150, Least = 50;
        /// <summary>This share of them cut off is too loud. A single shout isn't.</summary>
        private const float Share = 0.12f;
        /// <summary>A voice that's softer than this can't be brought all the way up any more. And no microphone in a room is as quiet as the last, unless it's switched off.</summary>
        private const float Soft = 0.0025f, Nothing = 0.0003f;
        /// <summary>For how long nothing comes in before that's said, in parts.</summary>
        private const int Patience = 250;

        private readonly byte[] _cut = new byte[Memory];
        private readonly float[] _size = new float[Memory];
        private float _floor = 0.004f, _peak, _shown;
        private double _sum;
        private int _count, _run, _at, _have, _cuts, _still;
        private bool _flat;

        /// <summary>As it is now: the loudest there was a moment ago, from 0 to 1. For the bar.</summary>
        public float Now => _shown;

        /// <summary>The share of the last words that was cut off, and how loud they were.</summary>
        public float Cut => _have == 0 ? 0f : _cuts / (float)_have;
        public float Loudness { get; private set; }

        /// <summary>Silent only as long as there never was a word: many microphones bring nothing at all between the words, because they take the room out.</summary>
        public MicState State => _still >= Patience && _have == 0 ? MicState.Silent : _have < Least ? MicState.Unknown : Cut >= Share ? MicState.Loud : Loudness < Soft ? MicState.Quiet : MicState.Good;

        /// <summary>As the microphone brings it, before anything is done to it.</summary>
        public void Hear(float[] samples, int count, int rate)
        {
            int part = Math.Max(1, rate / 50);
            for (int i = 0; i < count; i++)
            {
                float size = Math.Abs(samples[i]);
                _sum += size * size;
                _peak = Math.Max(_peak, size);
                _run = size >= Top ? _run + 1 : 0;
                _flat |= _run >= Flat;
                if (++_count < part)
                    continue;
                Judge((float)Math.Sqrt(_sum / part));
                (_sum, _count, _peak, _flat) = (0, 0, 0f, false);
            }
        }

        private void Judge(float loud)
        {
            // It drops by half in a third of a second, so it can be read.
            _shown = Math.Max(_peak, _shown * 0.96f);
            _still = _peak < Nothing ? Math.Min(_still + 1, Patience) : 0;
            _floor = Sound.Clamp(loud < _floor ? _floor + (loud - _floor) * 0.3f : _floor * 1.004f, 0.0001f, 0.05f);
            if (loud < Math.Max(_floor * 4f, 0.0004f))
                return;
            _cuts += (_flat ? 1 : 0) - _cut[_at];
            (_cut[_at], _size[_at]) = ((byte)(_flat ? 1 : 0), loud);
            _at = (_at + 1) % Memory;
            _have = Math.Min(_have + 1, Memory);
            double sum = 0;
            for (int i = 0; i < _have; i++)
                sum += _size[i] * _size[i];
            Loudness = (float)Math.Sqrt(sum / _have);
        }

        /// <summary>Another microphone.</summary>
        public void Forget()
        {
            Array.Clear(_cut, 0, Memory);
            (_at, _have, _cuts, _still, _shown, _floor, Loudness) = (0, 0, 0, 0, 0f, 0.004f, 0f);
        }

        /// <summary>Whether a call was worth telling the player that their microphone is silent. A tap on the key that only opens the intercom for good is none.</summary>
        /// <param name="packets">How long it was, in pieces of 40 ms.</param>
        public static bool WasSilent(float loudest, int packets) => loudest < Nothing && packets >= 20;

        // ---- Their names ----

        private static readonly string[] Common = { "microphone", "microphone array", "headset microphone", "headset", "mic", "line", "line in" };

        /// <summary>
        /// What's written on the glass for each: what's in the brackets, because nearly all of them are called Microphone in front of it. Where two are the same
        /// then, it's the whole name.
        /// </summary>
        public static string[] Names(string[] devices)
        {
            string[] names = Array.ConvertAll(devices, Name);
            return Array.ConvertAll(devices, device => Array.FindAll(names, one => string.Equals(one, Name(device), StringComparison.OrdinalIgnoreCase)).Length > 1 ? device : Name(device));
        }

        private static string Name(string device)
        {
            int open = device.IndexOf('('), close = device.LastIndexOf(')');
            if (open < 2 || close < open + 2 || Array.IndexOf(Common, device.Substring(0, open).Trim().ToLowerInvariant()) < 0)
                return device;
            string inside = device.Substring(open + 1, close - open - 1).Trim();
            // Windows counts the ones it has seen before: 3- Realtek Audio.
            int dash = inside.IndexOf("- ", StringComparison.Ordinal);
            if (dash > 0 && dash < 3 && int.TryParse(inside.Substring(0, dash), out _))
                inside = inside.Substring(dash + 2);
            return inside.Length > 0 ? inside : device;
        }

        /// <summary>The one that's meant: by its whole name, or by a part of it, as it could be written in the settings before there was a list. Or -1.</summary>
        public static int Find(string[] devices, string wanted)
        {
            wanted = wanted.Trim();
            if (wanted.Length == 0)
                return -1;
            int whole = Array.FindIndex(devices, name => string.Equals(name, wanted, StringComparison.OrdinalIgnoreCase));
            return whole >= 0 ? whole : Array.FindIndex(devices, name => name.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0);
        }
    }
}
