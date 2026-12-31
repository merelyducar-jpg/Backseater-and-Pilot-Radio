using System;
using System.Collections.Generic;

namespace PilotRadio
{
    /// <summary>
    /// The set in the listener's cockpit, one for each radio and one for the intercom. All calls on a radio meet in here as they
    /// would in the air: it's silent until somebody keys up, it needs a moment to settle on how strong they are, weak ones
    /// drown in static, and two at once spoil each other. Runs on the sound's thread and never allocates while it does.
    /// Tuned to a real recording of an AWACS and fighters.
    /// </summary>
    internal sealed class Receiver
    {
        /// <summary>10 ms.</summary>
        public const int Block = 160;
        /// <summary>How far the gain is up while nobody is on the air. The recording starts 10 dB too loud.</summary>
        private const float Eager = 3.4f;
        private const float Hiss = 0.013f;

        private sealed class Caller
        {
            public Incoming Call = null!;
            public float Size, Off;
            public Wander Slow = null!, Fast = null!;
            public int Missing;
            public bool Heard;
        }

        private readonly bool _intercom;
        private readonly object _lock = new object();
        private readonly List<Caller> _callers = new List<Caller>();
        private readonly float[] _voice = new float[Block];
        private readonly Chain _set, _static;
        private readonly float _settle = Sound.Step(26f), _rise = Sound.Step(260f), _edge = Sound.Step(0.8f);
        private readonly Biquad _buzz = Biquad.Peak(900, 1.5, 9);
        private Dice _dice = new Dice(1947u);
        private float _gain = Eager, _gate, _tail, _jam;
        /// <summary>How loud the player at this PC wants whoever is on the air, and how loud it is until it gets there.</summary>
        private float _wanted = 1f, _loud = 1f;
        private readonly float _turned = Sound.Step(8f);
        private int _hold;
        private double _sweep, _beat;
        private readonly Wander _drift = new Wander(7f, 4711u);

        public Receiver(bool intercom)
        {
            _intercom = intercom;
            _static = new Chain(Biquad.HighPass(300), Biquad.LowPass(2500, 0.6));
            _set = intercom
                ? new Chain(Biquad.HighPass(170), Biquad.LowPass(5200))
                : new Chain(Biquad.HighPass(240), Biquad.LowPass(3100, 0.75));
        }

        /// <summary>From 0 to 1, how strongly this aircraft is being jammed.</summary>
        public volatile float Jamming;

        /// <summary>While the listener talks on this radio, nothing is heard on it.</summary>
        public volatile bool Talking;

        /// <summary>1 for all of the static, less for less of it.</summary>
        public volatile float Static = 1f;

        public void Add(Incoming call)
        {
            lock (_lock)
                _callers.Add(new Caller
                {
                    Call = call,
                    // No two transmitters are on exactly the same frequency.
                    Off = call.Talker * 2654435761u % 900u,
                    Slow = new Wander(1.7f, call.Talker * 31 + 5), Fast = new Wander(13f, call.Talker * 17 + 3),
                });
        }

        /// <summary>Everyone who is on the air here now.</summary>
        public void Talkers(List<uint> into)
        {
            lock (_lock)
                foreach (Caller caller in _callers)
                    if (!caller.Call.Over)
                        into.Add(caller.Call.Talker);
        }

        public void Clear() { lock (_lock) _callers.Clear(); }

        /// <summary>Takes one off the air at once, and no other.</summary>
        public void Drop(uint talker) { lock (_lock) _callers.RemoveAll(caller => caller.Call.Talker == talker); }

        /// <summary>The next 10 ms, 16 kHz.</summary>
        public void Next(float[] output)
        {
            Array.Clear(output, 0, Block);
            lock (_lock)
            {
                if (_intercom)
                    Wire(output);
                else
                    Air(output);
                _callers.RemoveAll(IsOver);
            }
        }

        private static readonly Predicate<Caller> IsOver = caller => caller.Call.Over;

        /// <summary>
        /// Each player's own volume. The loudest of those who talk now sets how loud the whole set is, after everything it does to the sound, so
        /// turning somebody up or down changes nothing about how they sound. Whoever talks at the same time is that much softer beside them.
        /// </summary>
        private void Weigh()
        {
            float most = 0f;
            foreach (Caller caller in _callers)
                if (!caller.Call.Over)
                    most = Math.Max(most, caller.Call.Volume);
            // Nobody any more: what's left of the last call is as loud as it was.
            if (most <= 0f)
                return;
            _wanted = most;
            // A new call begins as loud as it's meant to be.
            if (_silent)
                _loud = most;
        }

        /// <summary>Nothing has come out of this set for a moment.</summary>
        private bool _silent = true;

        private float Share(Caller caller) => _wanted > 0f ? Math.Min(1f, caller.Call.Volume / _wanted) : 1f;

        private void Turn(float[] output)
        {
            float most = 0f;
            for (int i = 0; i < Block; i++)
            {
                most = Math.Max(most, Math.Abs(output[i]));
                if (_loud == 1f && _wanted == 1f)
                    continue;
                _loud += (_wanted - _loud) * _turned;
                output[i] *= _loud;
            }
            if (Math.Abs(_loud - _wanted) < 0.001f)
                _loud = _wanted;
            _silent = most < 0.0005f;
        }

        private void Wire(float[] output)
        {
            Weigh();
            foreach (Caller caller in _callers)
            {
                bool there = caller.Call.Read(_voice, Block);
                float share = Share(caller);
                for (int i = 0; i < Block; i++)
                {
                    caller.Size += ((there ? 1f : 0f) - caller.Size) * _edge * 0.4f;
                    output[i] += _voice[i] * caller.Size * share;
                }
            }
            for (int i = 0; i < Block; i++)
                output[i] = (float)Math.Tanh(_set.Next(output[i]) * 0.95f);
            Turn(output);
        }

        private void Air(float[] output)
        {
            float carrier = 0f, second = 0f, clearest = 0f;
            Weigh();
            foreach (Caller caller in _callers)
            {
                bool there = caller.Call.Read(_voice, Block);
                caller.Missing = there ? 0 : caller.Missing + 1;
                caller.Heard |= there;
                float clarity = Sound.Clamp(caller.Call.Clarity, 0f, 1f), weak = 1f - clarity;
                // A lost packet is a hole in the signal, and the set does with it what it does with any other.
                float share = Share(caller);
                float aim = there ? Sound.Gain(-36f * weak + weak * (7f * caller.Slow.Next() + 5f * caller.Fast.Next())) : 0f;
                for (int i = 0; i < Block; i++)
                {
                    caller.Slow.Next(); caller.Fast.Next();
                    caller.Size += (aim - caller.Size) * _edge;
                    output[i] += _voice[i] * caller.Size * share;
                }
                if (caller.Size > carrier) { second = carrier; carrier = caller.Size; clearest = clarity; }
                else second = Math.Max(second, caller.Size);
                if (there || (caller.Heard && caller.Missing < 12 && !caller.Call.Over))
                    _hold = Math.Max(_hold, 3);
            }
            // Two carriers growl and whistle against each other, by as much as they're apart, and spoil both voices.
            if (second > 0.02f * carrier && second > 0.0005f)
            {
                float apart = 0f, share = second / carrier;
                foreach (Caller caller in _callers)
                    if (caller.Size > 0.0005f)
                        apart = Math.Abs(apart - caller.Off);
                // Always where it can be heard, and never where it hurts.
                apart = 380f + apart * 0.8f;
                for (int i = 0; i < Block; i++)
                {
                    _beat = (_beat + apart * (1f + 0.05f * _drift.Next()) / Sound.Rate) % 1.0;
                    float beat = (float)Math.Sin(_beat * 2 * Math.PI);
                    output[i] = output[i] * (1f + 0.9f * share * beat) * 0.75f + 0.2f * second * (beat + 0.5f * beat * beat * beat);
                }
            }

            bool on = _hold > 0;
            if (_hold > 0)
                _hold--;
            _jam += (Jamming - _jam) * 0.05f;
            float level = Hiss * Static, wanted = on && carrier > 0.0001f ? Math.Min(1f / Math.Max(carrier, 0.012f), 80f) : Eager;
            float mute = Talking ? 0f : 1f;
            for (int i = 0; i < Block; i++)
            {
                // Quick to come down, slow to come up again.
                _gain += (wanted - _gain) * (wanted < _gain ? _settle : _rise);
                float air = _static.Next(_dice.Next());
                float sound = output[i] * Math.Min(_gain, 90f) + air * level * _gain * 1.6f;
                if (_jam > 0.01f)
                {
                    _sweep = (_sweep + (38.0 + 9.0 * _jam) / Sound.Rate) % 1.0;
                    sound = sound * (1f - 0.5f * _jam) + _buzz.Next(air * (_sweep < 0.55 ? 1f : 0.25f)) * 0.55f * _jam;
                }
                // The squelch opens at once and closes a moment after the signal has gone, which is the tick at the end of a call.
                _gate += ((on ? 1f : 0f) - _gate) * _edge * (on ? 1f : 0.7f);
                if (on)
                    _tail = 0.035f + 0.2f * (1f - clearest) * Static;
                sound = sound * _gate + (carrier < 0.0008f && _gate > 0.02f ? air * _tail * _gate : 0f);
                output[i] = (float)Math.Tanh(_set.Next(sound) * 1.15f) * mute;
            }
            Turn(output);
        }
    }
}
