using System;

namespace PilotRadio
{
    /// <summary>
    /// What else an open microphone in a cockpit picks up: the plane's own gun, what it launches, what hits it, and its end. All of it is
    /// mixed into the voice before the radio squeezes and cuts it, so it comes out as rough as the voice does, and it needs nothing from
    /// whoever listens. While none of it happens, it doesn't touch the sound at all. No game code.
    /// </summary>
    internal sealed class Bleed
    {
        /// <summary>In seconds, from the blow to silence.</summary>
        public const float EndTime = 1.05f, OutTime = 1.25f;

        private const int Line = 256;

        /// <summary>A part of the airframe that rings when it's struck.</summary>
        private struct Ring
        {
            private readonly float _a, _b, _in;
            private float _y1, _y2;
            public Ring(float hz, float ms)
            {
                float r = (float)Math.Exp(-1000.0 / (ms * Sound.Rate)), w = 2f * (float)Math.PI * hz / Sound.Rate;
                (_a, _b, _in, _y1, _y2) = (2f * r * (float)Math.Cos(w), -r * r, (float)Math.Sin(w), 0f, 0f);
            }
            public float Next(float blow)
            {
                float y = _a * _y1 + _b * _y2 + blow * _in;
                (_y2, _y1) = (_y1, Math.Abs(y) < 1e-12f ? 0f : y);
                return y;
            }
        }

        private struct Rush { public int Age, Length; public float Size, Low, Band; public bool On; }

        private readonly Rush[] _rushes = new Rush[8];
        private readonly float[] _line = new float[Line];
        private readonly Wander _jolt = new Wander(17f, 311u), _roar = new Wander(28f, 499u), _buffet = new Wander(9f, 733u);
        private Ring _floor = new Ring(265f, 16f), _panel = new Ring(640f, 8f), _rail = new Ring(1420f, 3.5f);
        private Dice _dice = new Dice(6271u);
        private double _turn, _gap = 1.0;
        private float _rate, _spin, _blow, _spark, _shake, _wind;
        private int _at, _rattle, _age = -1, _until, _hold;
        private bool _firing, _left, _open = true;

        /// <summary>1 as it is on the radio. The crew hears the real thing through the game, so on the intercom it's less.</summary>
        public float Size { get; set; } = 1f;

        /// <summary>Something can be heard, or still has to end.</summary>
        public bool Busy => _firing || _spin > 0.01f || _shake > 0.001f || _spark > 0.0005f || _rattle > 0 || _age >= 0 || Array.Exists(_rushes, IsOn);
        private static readonly Predicate<Rush> IsOn = rush => rush.On;

        /// <summary>The end has begun.</summary>
        public bool Dying => _age >= 0;

        /// <summary>The voice is shaken by something that has a sound of its own.</summary>
        /// <param name="hard">From 0 to 1.</param>
        public void Jolt(float hard) => _shake = Math.Max(_shake, hard * Size);

        /// <summary>The plane is gone, and so is the radio.</summary>
        public bool Over => _age >= _until && _age >= 0;

        /// <param name="rounds">In a second.</param>
        public void Gun(bool firing, float rounds) => (_firing, _rate) = (firing, firing ? Sound.Clamp(rounds, 3f, 120f) : _rate);

        /// <summary>It drops off its rail with a clunk, and its motor lights a moment later.</summary>
        public void Missile()
        {
            _blow += 1.5f * Size;
            _spark = Math.Max(_spark, 0.16f * Size);
            _shake = Math.Max(_shake, 0.35f * Size);
            Start(-Sound.Rate * 13 / 100, Sound.Rate * 11 / 10, 0.23f);
        }

        public void Rocket()
        {
            _blow += 0.9f * Size;
            _spark = Math.Max(_spark, 0.20f * Size);
            _shake = Math.Max(_shake, 0.2f * Size);
            Start(0, Sound.Rate * 34 / 100, 0.13f);
        }

        /// <param name="hard">From 0 to 1.</param>
        public void Hit(float hard)
        {
            _blow += (2f + 3f * hard) * Size;
            _spark = Math.Max(_spark, (0.25f + 0.5f * hard) * Size);
            _shake = Math.Max(_shake, (0.5f + 0.5f * hard) * Size);
            _rattle = Math.Max(_rattle, (int)(Sound.Rate * (0.3f + 0.6f * hard)));
        }

        /// <summary>From here on it's only the end, whatever else goes on.</summary>
        /// <param name="left">The pilot has jumped out. Otherwise the plane has blown up.</param>
        public void End(bool left)
        {
            if (_age >= 0)
                return;
            (_age, _left, _until) = (0, left, (int)(Sound.Rate * (left ? OutTime : EndTime)));
            Hit(1f);
        }

        /// <summary>A new call, in a plane that's whole.</summary>
        public void Fresh()
        {
            // What went on in the last call isn't heard in this one, unless it still does.
            (_age, _open, _hold, _spark, _shake, _rattle, _wind, _firing, _spin, _blow) = (-1, true, 0, 0f, 0f, 0, 0f, false, 0f, 0f);
            Array.Clear(_rushes, 0, _rushes.Length);
        }

        private void Start(int age, int length, float size)
        {
            int free = Array.FindIndex(_rushes, rush => !rush.On);
            _rushes[free < 0 ? 0 : free] = new Rush { Age = age, Length = length, Size = size * Size, On = true };
        }

        /// <summary>The voice of somebody who is being shaken.</summary>
        public float Voice(float x)
        {
            _line[_at] = x;
            float shake = _firing ? Math.Max(_shake, 0.42f * _spin * Size) : _shake;
            float behind = Math.Min(shake, 1f) * (1.05f + _jolt.Next()) * 15f, whole = (float)Math.Floor(behind), part = behind - whole;
            int near = _at - (int)whole;
            x = _line[near & (Line - 1)] * (1f - part) + _line[(near - 1) & (Line - 1)] * part;
            _at = (_at + 1) & (Line - 1);
            return x * (1f - 0.35f * Math.Min(shake, 1f) * Math.Abs(_buffet.Next()));
        }

        /// <summary>What comes through the plane and the mask, beside the voice.</summary>
        public float Next()
        {
            float white = _dice.Next(), blow = _blow;
            _blow = 0f;
            // A rotary gun needs a moment to get up to speed, and one more to run down.
            _spin += ((_firing ? 1f : 0f) - _spin) * (_firing ? 0.0011f : 0.0016f);
            if (_firing)
            {
                _turn += _rate * (0.45f + 0.55f * _spin) / Sound.Rate;
                if (_turn >= _gap)
                {
                    _turn -= _gap;
                    // No two rounds are quite alike, or it would hum like a machine.
                    _gap = 1.0 + 0.24 * _dice.Next();
                    // Slow guns strike harder.
                    float each = (0.55f + 1.7f / (float)Math.Sqrt(1f + _rate / 12f)) * (0.75f + 0.35f * _dice.Next()) * 0.52f * Size;
                    blow += each;
                    _spark = Math.Max(_spark, 0.11f * each);
                }
            }
            if (_rattle > 0)
            {
                _rattle--;
                if (_dice.Next() > 0.9955f)
                    (blow, _spark) = (blow + 0.7f * Size, Math.Max(_spark, 0.09f * Size));
            }
            float sound = 0.115f * _floor.Next(blow) + 0.085f * _panel.Next(blow) + 0.05f * _rail.Next(blow) + white * _spark;
            _spark *= 0.9925f;
            _shake *= 0.99985f;
            if (_shake < 0.001f)
                _shake = 0f;
            for (int i = 0; i < _rushes.Length; i++)
                if (_rushes[i].On)
                    sound += Go(ref _rushes[i], white);
            return sound;
        }

        /// <summary>A motor that goes away: it swells, gets lower and is gone.</summary>
        private static float Go(ref Rush rush, float white)
        {
            if (++rush.Age <= 0)
                return 0f;
            float t = (float)rush.Age / rush.Length;
            rush.On = t < 1f;
            float swell = Math.Min(1f, rush.Age / (0.045f * Sound.Rate)) * (float)Math.Pow(1f - Math.Min(t, 1f), 1.7);
            float cut = 0.10f + 0.62f * (float)Math.Exp(-3.2f * t);
            rush.Low += cut * (white - 0.55f * rush.Band - rush.Low * 0.35f);
            rush.Band += cut * (rush.Low - rush.Band);
            return rush.Band * swell * rush.Size * 3.2f;
        }

        /// <summary>The last second, after everything else has been squeezed: the signal itself goes to pieces.</summary>
        /// <param name="real">From 0 to 1, how much of the game's own bang there is. The made-up one only fills in what's missing.</param>
        public float Last(float x, float real = 0f)
        {
            if (_age < 0)
                return x;
            float t = (float)_age++ / Sound.Rate, all = (float)_until / Sound.Rate, white = _dice.Next();
            if (_age >= _until)
                return 0f;
            // It breaks up in pieces, and they get shorter.
            float gone = Sound.Clamp((t - (_left ? 0.75f : 0.10f)) / (_left ? 0.35f : 0.42f), 0f, 1f);
            if (--_hold <= 0)
            {
                _open = (_dice.Next() * 0.5f + 0.5f) > gone * 1.15f;
                _hold = (int)(Sound.Rate * (0.012f + 0.045f * (_dice.Next() * 0.5f + 0.5f) * (1.2f - gone)));
            }
            float made = 1f - 0.8f * Sound.Clamp(real, 0f, 1f), bang = made * (float)Math.Exp(-t * 26f), crackle = 0.74f + 0.26f * _roar.Next();
            if (_dice.Next() > 0.9992f)
                crackle = 1.25f;
            // As loud as the set can get, because there's nothing left to hold it down.
            float hiss = Sound.Clamp(white * crackle * 2.1f, -0.95f, 0.95f);
            if (_left)
            {
                // Out into the wind. The seat's rocket is the loudest of it.
                float seat = made * Sound.Clamp((t - 0.17f) / 0.05f, 0f, 1f) * (float)Math.Exp(-Math.Max(0f, t - 0.22f) * 4.5f);
                _wind += (Sound.Clamp((t - 0.08f) / 0.25f, 0f, 1f) - _wind) * 0.002f;
                float wind = white * (0.30f + 0.18f * _buffet.Next()) * _wind;
                x = x * (1f - 0.75f * _wind) + wind + hiss * seat * 0.6f + hiss * bang * 0.7f;
                return Sound.Clamp((_open ? x : 0f) + hiss * gone * 0.6f, -0.9f, 0.9f);
            }
            x = (_open ? x * (1f - gone) : 0f) + hiss * (0.14f + 0.86f * gone) + hiss * bang;
            // No fading: the set has no power any more.
            return Sound.Clamp(x * Math.Min(1f, (all - t) * 250f), -0.9f, 0.9f);
        }
    }
}
