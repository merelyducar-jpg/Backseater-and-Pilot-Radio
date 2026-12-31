using System;

namespace HelmetSound
{
    /// <summary>Second-order filter, by the usual audio cookbook formulas, for any rate. No game types in here.</summary>
    internal sealed class Filter
    {
        private readonly float _b0, _b1, _b2, _a1, _a2;
        private float _z1, _z2;

        private Filter(double b0, double b1, double b2, double a0, double a1, double a2) =>
            (_b0, _b1, _b2, _a1, _a2) = ((float)(b0 / a0), (float)(b1 / a0), (float)(b2 / a0), (float)(a1 / a0), (float)(a2 / a0));

        public static Filter LowPass(double rate, double hz, double q)
        {
            (double c, double a) = Angle(rate, hz, q);
            return new Filter((1 - c) / 2, 1 - c, (1 - c) / 2, 1 + a, -2 * c, 1 - a);
        }

        public static Filter HighPass(double rate, double hz, double q)
        {
            (double c, double a) = Angle(rate, hz, q);
            return new Filter((1 + c) / 2, -(1 + c), (1 + c) / 2, 1 + a, -2 * c, 1 - a);
        }

        public static Filter Peak(double rate, double hz, double q, double db)
        {
            (double c, double a) = Angle(rate, hz, q);
            double g = Math.Pow(10, db / 40);
            return new Filter(1 + a * g, -2 * c, 1 - a * g, 1 + a / g, -2 * c, 1 - a / g);
        }

        private static (double, double) Angle(double rate, double hz, double q)
        {
            double w = 2 * Math.PI * Math.Min(hz, rate * 0.45) / rate;
            return (Math.Cos(w), Math.Sin(w) / (2 * q));
        }

        public float Next(float x)
        {
            float y = _b0 * x + _z1;
            _z1 = _b1 * x - _a1 * y + _z2;
            _z2 = _b2 * x - _a2 * y;
            return y;
        }

        /// <summary>Numbers this small only cost time. Once in a block is enough.</summary>
        public void Rest()
        {
            if (Math.Abs(_z1) < 1e-15f) _z1 = 0f;
            if (Math.Abs(_z2) < 1e-15f) _z2 = 0f;
        }
    }
}
