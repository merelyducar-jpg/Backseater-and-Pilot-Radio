using System;

namespace PilotRadio
{
    /// <summary>What everything in here is worked out at. Radio voice ends at 3 kHz and the intercom at 5, so there's room to spare.</summary>
    internal static class Sound
    {
        public const int Rate = 16000;
        public static float Gain(float db) => (float)Math.Pow(10, db / 20);
        public static float Db(float gain) => 20f * (float)Math.Log10(Math.Max(gain, 1e-9f));
        /// <summary>How far a value goes towards its target in one sample, for a time constant in milliseconds.</summary>
        public static float Step(float ms) => 1f - (float)Math.Exp(-1000.0 / (ms * Rate));
        public static float Clamp(float v, float low, float high) => v < low ? low : v > high ? high : v;
    }

    /// <summary>Second-order filter, by the usual audio cookbook formulas.</summary>
    internal sealed class Biquad
    {
        private readonly float _b0, _b1, _b2, _a1, _a2;
        private float _z1, _z2;

        private Biquad(double b0, double b1, double b2, double a0, double a1, double a2) =>
            (_b0, _b1, _b2, _a1, _a2) = ((float)(b0 / a0), (float)(b1 / a0), (float)(b2 / a0), (float)(a1 / a0), (float)(a2 / a0));

        public static Biquad LowPass(double hz, double q = 0.7071)
        {
            (double c, double a) = Angle(hz, q);
            return new Biquad((1 - c) / 2, 1 - c, (1 - c) / 2, 1 + a, -2 * c, 1 - a);
        }

        public static Biquad HighPass(double hz, double q = 0.7071)
        {
            (double c, double a) = Angle(hz, q);
            return new Biquad((1 + c) / 2, -(1 + c), (1 + c) / 2, 1 + a, -2 * c, 1 - a);
        }

        public static Biquad Peak(double hz, double q, double db)
        {
            (double c, double a) = Angle(hz, q);
            double g = Math.Pow(10, db / 40);
            return new Biquad(1 + a * g, -2 * c, 1 - a * g, 1 + a / g, -2 * c, 1 - a / g);
        }

        private static (double, double) Angle(double hz, double q)
        {
            double w = 2 * Math.PI * hz / Sound.Rate;
            return (Math.Cos(w), Math.Sin(w) / (2 * q));
        }

        public float Next(float x)
        {
            float y = _b0 * x + _z1;
            _z1 = _b1 * x - _a1 * y + _z2;
            _z2 = _b2 * x - _a2 * y;
            // Numbers this small only cost time.
            if (Math.Abs(_z1) < 1e-15f) _z1 = 0f;
            if (Math.Abs(_z2) < 1e-15f) _z2 = 0f;
            return y;
        }
    }

    internal sealed class Chain
    {
        private readonly Biquad[] _filters;
        public Chain(params Biquad[] filters) => _filters = filters;
        public float Next(float x)
        {
            foreach (Biquad filter in _filters)
                x = filter.Next(x);
            return x;
        }
    }

    /// <summary>Random numbers without a lock or an allocation, for the audio thread.</summary>
    internal struct Dice
    {
        private uint _state;
        public Dice(uint seed) => _state = seed == 0 ? 0x9E3779B9u : seed;
        /// <summary>From -1 to 1.</summary>
        public float Next()
        {
            _state ^= _state << 13; _state ^= _state >> 17; _state ^= _state << 5;
            return _state / 2147483648f - 1f;
        }
    }

    /// <summary>A value that wanders between about -1 and 1, so many times a second.</summary>
    internal sealed class Wander
    {
        private readonly int _every;
        private Dice _dice;
        private float _from, _to;
        private int _at;
        public Wander(float hz, uint seed) { _every = Math.Max(1, (int)(Sound.Rate / hz)); _dice = new Dice(seed); }
        public float Next()
        {
            if (_at == 0) { _from = _to; _to = _dice.Next(); }
            float t = (float)_at / _every;
            _at = (_at + 1) % _every;
            return _from + (_to - _from) * t * t * (3 - 2 * t);
        }
    }

    /// <summary>Changes the sample rate of a stream, any rate to any other, with a windowed sinc so nothing folds back into the voice.</summary>
    internal sealed class Resampler
    {
        private const int Lobes = 10, Fine = 256;
        private static readonly float[] Table = Make();
        private readonly double _step;
        private readonly float _scale;
        private readonly int _half;
        private float[] _in = new float[4096];
        private int _count;
        private double _at;

        public Resampler(int from, int to)
        {
            _step = (double)from / to;
            // Below the lower of both limits, with a little to spare.
            _scale = (float)Math.Min(1.0, (double)to / from) * 0.92f;
            _half = (int)Math.Ceiling(Lobes / _scale);
            _count = _half;
            _at = _half;
        }

        private static float[] Make()
        {
            var table = new float[Lobes * Fine + 2];
            for (int i = 0; i < Lobes * Fine; i++)
            {
                double x = (double)i / Fine, window = Math.Cos(Math.PI * x / (2 * Lobes));
                table[i] = (float)((i == 0 ? 1.0 : Math.Sin(Math.PI * x) / (Math.PI * x)) * window * window);
            }
            return table;
        }

        public void Write(float[] samples, int offset, int count)
        {
            if (_count + count > _in.Length)
                Array.Resize(ref _in, Math.Max(_in.Length * 2, _count + count));
            Array.Copy(samples, offset, _in, _count, count);
            _count += count;
        }

        /// <summary>How many samples have to be written before so many can be read.</summary>
        public int Needs(int output) => Math.Max(0, (int)Math.Ceiling(_at + output * _step) + _half + 1 - _count);

        /// <returns>How many there were.</returns>
        public int Read(float[] output, int offset, int count)
        {
            int made = 0;
            for (; made < count && (int)_at + _half + 1 < _count; made++, _at += _step)
            {
                int middle = (int)_at;
                double sum = 0;
                for (int i = Math.Max(0, middle - _half + 1); i <= middle + _half; i++)
                {
                    float x = (float)Math.Abs(i - _at) * _scale * Fine;
                    int k = (int)x;
                    if (k < Lobes * Fine)
                        sum += _in[i] * (Table[k] + (Table[k + 1] - Table[k]) * (x - k));
                }
                output[offset + made] = (float)(sum * _scale);
            }
            int gone = (int)_at - _half;
            if (gone > 0)
            {
                Array.Copy(_in, gone, _in, 0, _count - gone);
                _count -= gone;
                _at -= gone;
            }
            return made;
        }
    }
}
