using System;
using PilotRadio;

namespace HelmetSound
{
    /// <summary>What the aircraft and its pilot are doing. The game's thread sets it, the sound's thread reads it. No game types in here.</summary>
    internal sealed class Doing
    {
        /// <summary>Metres a second, and the density of the air: 1.2 at the ground.</summary>
        public volatile float Speed, Density = 1.2f;
        /// <summary>How fast the engines turn, from 0 to 1.</summary>
        public volatile float Power = 0.7f;
        public volatile float G = 1f;
        /// <summary>The player talks, so nobody breathes.</summary>
        public volatile bool Talking;
        /// <summary>Somebody can be heard on the radio, so everything else steps back.</summary>
        public volatile bool Called;
        /// <summary>1 is as it's meant to be.</summary>
        public volatile float Volume = 1f, Breathing = 1f;
        /// <summary>0 without the helmet, 1 with it. Between the two while it's put on or taken off.</summary>
        public volatile float Worn;
    }

    /// <summary>
    /// What the game has no sound for: a steady rush of air, by speed, height and engine, and whoever wears the mask. The game's own sounds are muffled by the
    /// game's own mixer. For the sound's thread, and nothing is ever allocated in it.
    /// </summary>
    internal sealed class Wearer
    {
        /// <summary>How loud the two are beside the game's own sounds, from the sample that the owner chose, measured in the game.</summary>
        public const float RushLevel = 2.1f, BreathLevel = 0.048f;

        private readonly Bank _bank;
        private readonly Doing _doing;
        private readonly int _rate;
        private readonly Filter[] _left, _right;
        private readonly Filter _maskHigh, _maskPeak, _maskTop, _maskEnd;
        private readonly Breaths _breaths;
        private Dice _dice = new Dice(1187u);
        private int _at, _togo, _shakeIn;
        private float _wind = 0.8f, _power = 0.7f, _load, _shake, _shakeTo, _called = 1f, _rush, _on;

        public Wearer(Bank bank, Doing doing, int rate)
        {
            (_bank, _doing, _rate) = (bank, doing, rate);
            Filter[] Side() => new[] { Filter.LowPass(rate, 1100, 0.6), Filter.LowPass(rate, 1100, 0.6), Filter.HighPass(rate, 55, 0.7), Filter.Peak(rate, 230, 0.7, 4.5) };
            (_left, _right) = (Side(), Side());
            // Tuned to a real one: most of the hiss of the valve is between 3.5 and 5 kHz.
            (_maskHigh, _maskPeak, _maskTop, _maskEnd) = (Filter.HighPass(rate, 1900, 0.7), Filter.Peak(rate, 4200, 1.2, 13), Filter.LowPass(rate, 5200, 0.8), Filter.LowPass(rate, 5600, 0.6));
            _breaths = new Breaths(bank, rate);
        }

        /// <summary>When each breath began, in samples.</summary>
        public Action<Piece>? Told { set => _breaths.Told = value; }

        /// <summary>In place of what's there. As many frames as the sound's thread asks for.</summary>
        public void Next(float[] data, int channels)
        {
            float[] rush = _bank.Rush;
            float volume = Sums.Safe(_doing.Volume, 0f, 2f, 1f), breathing = Sums.Safe(_doing.Breathing, 0f, 2f, 1f) * BreathLevel, step = 1f / (0.06f * _rate);
            for (int i = 0; i + channels <= data.Length; i += channels)
            {
                if (--_togo <= 0)
                {
                    _togo = _rate / 100;
                    Look();
                }
                if (--_shakeIn <= 0)
                {
                    _shakeIn = (int)(_rate * (0.0375f + 0.055f * Chance()));
                    _shakeTo = _dice.Next();
                }
                _shake += (_shakeTo - _shake) * 58f / _rate;
                float shake = 1f + 0.45f * _load * _shake;
                _on += (_doing.Worn - _on) * step;
                float a = rush[_at], b = rush[(_at + rush.Length / 2) % rush.Length], gain = _rush * shake * _called * volume * RushLevel;
                if (++_at >= rush.Length)
                    _at = 0;
                float l = (a * 0.8f + b * 0.2f) * gain, r = (b * 0.8f + a * 0.2f) * gain;
                foreach (Filter filter in _left)
                    l = filter.Next(l);
                foreach (Filter filter in _right)
                    r = filter.Next(r);
                float breath = _maskEnd.Next(_maskTop.Next(_maskPeak.Next(_maskHigh.Next(_breaths.Next())))) * breathing * volume;
                data[i] = Sums.Soft(l + breath) * _on;
                if (channels > 1)
                    data[i + 1] = Sums.Soft(r + breath) * _on;
                for (int c = 2; c < channels; c++)
                    data[i + c] = 0f;
            }
            foreach (Filter filter in _left)
                filter.Rest();
            foreach (Filter filter in _right)
                filter.Rest();
        }

        /// <summary>A hundred times a second.</summary>
        private void Look()
        {
            float speed = Sums.Safe(_doing.Speed, 0f, 900f, 0f), density = Sums.Safe(_doing.Density, 0f, 1.5f, 1f), g = Sums.Safe(_doing.G, 0f, 15f, 1f);
            // Air pressure against the canopy: half the speed is a quarter of the wind, and high up there's less of it.
            float q = Math.Min(1.4f, density * speed * speed / 90000f);
            _wind += (0.55f + 0.45f * (float)Math.Sqrt(q) - _wind) * 0.012f;
            _power += (Sums.Safe(_doing.Power, 0f, 1.1f, 0.7f) - _power) * 0.02f;
            _load += (Sums.Safe((g - 2.5f) / 5f, 0f, 1f, 0f) - _load) * 0.03f;
            _called += ((_doing.Called ? 0.62f : 1f) - _called) * (_doing.Called ? 0.12f : 0.03f);
            float turn = _power * _power;
            // In a real recording it hardly changes at all, so the wind has the larger share.
            _rush = 0.8f * _wind + 0.7f * turn;
            _breaths.Look(g, _doing.Talking);
        }

        private float Chance() => _dice.Next() * 0.5f + 0.5f;
    }

    /// <summary>Calm in level flight, and under G what pilots are taught: hold it, and snatch some air every three seconds.</summary>
    internal sealed class Breaths
    {
        private readonly Bank _bank;
        private readonly int _rate;
        private Dice _dice = new Dice(4219u);
        private float[]? _clip;
        private int _at, _wait;
        private bool _strain, _out, _talking;
        private float _size = 1f, _g = 1f, _gate = 1f;
        public Action<Piece>? Told;

        public Breaths(Bank bank, int rate) => (_bank, _rate, _wait) = (bank, rate, rate * 2 / 5);

        /// <summary>A hundred times a second.</summary>
        public void Look(float g, bool talking)
        {
            _g += (g - _g) * 0.05f;
            bool strain = _strain ? _g > 3f : _g > 3.8f;
            if (strain && !_strain)
                _wait = Math.Min(_wait, _rate / 5);
            if (!strain && _strain)
                _out = true;
            (_strain, _talking) = (strain, talking);
        }

        public float Next()
        {
            _gate += ((_talking ? 0f : 1f) - _gate) * 19f / _rate;
            if (_clip == null)
            {
                if (--_wait > 0)
                    return 0f;
                Piece piece = _strain ? Piece.Gasp : _out ? Piece.Out : Piece.In;
                _size = _strain ? 1.9f : (_out ? 0.4f : 1f) * (0.85f + 0.3f * Chance());
                (_clip, _at) = (_bank.Pick(piece, Chance()), 0);
                Told?.Invoke(piece);
            }
            float x = _clip[_at] * _size * _gate;
            if (++_at >= _clip.Length)
            {
                _clip = null;
                _wait = (int)(_rate * (_strain ? 1.7f + 0.7f * Chance() : _out ? 0.55f + 0.5f * Chance() : 0.12f + 0.1f * Chance()));
                _out = !_strain && !_out;
            }
            return x;
        }

        private float Chance() => _dice.Next() * 0.5f + 0.5f;
    }

    internal static class Sums
    {
        /// <summary>Between the two, and something sensible for a number that isn't one.</summary>
        public static float Safe(float v, float low, float high, float other) => float.IsNaN(v) || float.IsInfinity(v) ? other : v < low ? low : v > high ? high : v;

        /// <summary>Nothing goes far over the top, and nothing breaks. A bit over 1 is fine: the player's own volumes come after this.</summary>
        public static float Soft(float x) => x > 1f ? 1f + 0.4f * (float)Math.Tanh((x - 1f) / 0.4f) : x < -1f ? -1f + 0.4f * (float)Math.Tanh((x + 1f) / 0.4f) : x;
    }
}
