using System;

namespace PilotRadio
{
    /// <summary>
    /// Keeps a loud sound below a ceiling by turning it down for a moment, where a plain cut would crackle. It looks 3 ms ahead, so it's down before the
    /// peak is there, and comes up again slowly. Below the ceiling it changes nothing. For the sound's thread: it never allocates.
    /// </summary>
    internal sealed class Limiter
    {
        /// <summary>3 ms.</summary>
        private const int Ahead = Sound.Rate * 3 / 1000;

        private readonly float[] _sound = new float[Ahead], _wanted = new float[Ahead], _held = new float[Ahead];
        private readonly float _up = Sound.Step(60f);
        private float _gain = 1f;
        private int _at;

        public Limiter()
        {
            for (int i = 0; i < Ahead; i++)
                _wanted[i] = _held[i] = 1f;
        }

        /// <summary>What went in 3 ms ago, and never above the ceiling.</summary>
        public float Next(float sound, float ceiling)
        {
            float size = Math.Abs(sound), last = _sound[(_at + 1) % Ahead];
            _sound[_at] = sound;
            _wanted[_at] = size > ceiling ? ceiling / size : 1f;
            // The lowest gain that anything on the way needs, held as long as it's on the way, and then its mean, so there's no step in it.
            float lowest = 1f, mean = 0f;
            for (int i = 0; i < Ahead; i++)
                lowest = Math.Min(lowest, _wanted[i]);
            _gain = Math.Min(lowest, _gain + (1f - _gain) * _up);
            _held[_at] = _gain;
            for (int i = 0; i < Ahead; i++)
                mean += _held[i];
            _at = (_at + 1) % Ahead;
            return last * mean / Ahead;
        }
    }
}
