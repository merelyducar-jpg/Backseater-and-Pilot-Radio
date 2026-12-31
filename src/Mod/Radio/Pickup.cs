using System;

namespace PilotRadio
{
    /// <summary>
    /// The sounds around the microphone, on their way from Unity's sound thread, which brings them in blocks and from several sources, to the
    /// transmitter, which takes as much as there is of the voice. The sound's own clock says what belongs together. No game code.
    /// </summary>
    internal sealed class Pickup
    {
        private const int Length = 1 << 16;

        private readonly object _lock = new object();
        private readonly float[] _ring = new float[Length], _part = new float[Length];
        private long _read, _now;
        private int _rate = 48000;
        private Resampler _down = new Resampler(48000, Sound.Rate);
        private bool _any;

        /// <summary>A call is on. Without one nothing is kept.</summary>
        public bool Live { get; private set; }

        public void Start(int rate)
        {
            lock (_lock)
            {
                (_rate, Live, _any) = (rate, true, false);
                _down = new Resampler(rate, Sound.Rate);
                Array.Clear(_ring, 0, Length);
                _read = _now - Behind;
            }
        }

        public void Stop() { lock (_lock) Live = false; }

        /// <summary>As far behind as the microphone roughly is, so there's always enough.</summary>
        private int Behind => _rate * 6 / 100;

        /// <summary>From the headset, which plays all the time: the block that begins now. Everything before it is complete.</summary>
        public void Now(long clock) { lock (_lock) _now = clock; }

        /// <summary>From one source, for the block that begins at that moment.</summary>
        public void Add(float[] data, int channels, long clock)
        {
            lock (_lock)
            {
                if (!Live)
                    return;
                int count = data.Length / channels;
                for (int i = 0; i < count; i++)
                {
                    float sum = 0f;
                    for (int c = 0; c < channels; c++)
                        sum += data[i * channels + c];
                    if (sum == 0f || clock + i < _read || clock + i >= _read + Length)
                        continue;
                    _ring[(int)((clock + i) & (Length - 1))] += sum / channels;
                    _any = true;
                }
            }
        }

        /// <summary>The next ones at 16 kHz.</summary>
        /// <returns>False while there's only silence.</returns>
        public bool Read(float[] into, int count)
        {
            lock (_lock)
            {
                Array.Clear(into, 0, count);
                if (!Live)
                    return false;
                // After a hitch it skips to where it should be.
                if (_now - _read > 4 * Behind)
                    Skip(_now - Behind);
                int need = Math.Min(_down.Needs(count), Length), there = (int)Math.Max(0, Math.Min(need, _now - _read));
                for (int i = 0; i < there; i++)
                {
                    int at = (int)((_read + i) & (Length - 1));
                    _part[i] = _ring[at];
                    _ring[at] = 0f;
                }
                Array.Clear(_part, there, need - there);
                _read += there;
                _down.Write(_part, 0, need);
                _down.Read(into, 0, count);
                return _any;
            }
        }

        private void Skip(long to)
        {
            for (long i = Math.Max(_read, to - Length); i < to; i++)
                _ring[(int)(i & (Length - 1))] = 0f;
            _read = to;
        }
    }
}
