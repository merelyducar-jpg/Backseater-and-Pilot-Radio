using System;

namespace PilotRadio
{
    /// <summary>
    /// The last moment before the intercom opened by itself, so the first word is whole. While nobody speaks it's overwritten all the time, and
    /// nothing of it goes anywhere. Once somebody does, everything they say is a little late by what had to be kept, and between their first
    /// words it leaves out some of the silence until it isn't any more. No game code.
    /// </summary>
    internal sealed class Lead
    {
        /// <summary>
        /// The most that's kept. And of that as much as may go out at once: five packets, because whoever listens leaves some out when more
        /// than six are waiting, also with an older version. The rest follows as fast as somebody speaks.
        /// </summary>
        private const int Most = Sound.Rate * 36 / 100, Burst = Codec.Samples * 5;
        /// <summary>A call by key has two packets waiting at the other end as well, so that much isn't late.</summary>
        private const int Usual = Codec.Samples * 2;

        private readonly float[] _voice = new float[Most + 2 * Codec.Samples], _around = new float[Most + 2 * Codec.Samples];
        private int _count, _held, _late;
        private bool _left;

        /// <summary>How many samples there are to send now.</summary>
        public int Due => Math.Max(0, _count - _held);

        /// <summary>By how much this call is behind one that began with a key, in samples.</summary>
        public int Late => _late;

        /// <summary>While nobody speaks. The oldest falls out.</summary>
        /// <param name="around">The plane's own sounds at the same time, or nothing.</param>
        public void Keep(float[] voice, float[]? around, int count)
        {
            Put(voice, around, count);
            Forget(Math.Max(0, _count - Most));
        }

        /// <summary>Somebody speaks, and began so many samples ago. What was before that is thrown away.</summary>
        public void Open(int since)
        {
            Forget(Math.Max(0, _count - since));
            _held = Math.Max(0, _count - Burst);
            _late = Math.Max(0, _count - Usual);
            _left = false;
        }

        /// <summary>What they say from then on.</summary>
        /// <param name="quiet">It's between two words. Every second piece of that is left out while they're late, so the pause is shorter and still there.</param>
        public void Add(float[] voice, float[]? around, int count, bool quiet)
        {
            _left = quiet && !_left && _late > 0;
            if (!_left)
            {
                Put(voice, around, count);
                return;
            }
            _late = Math.Max(0, _late - count);
            _held = Math.Max(0, _held - count);
        }

        /// <summary>The next ones that are due, as many as fit.</summary>
        /// <param name="any">Whether any of the plane's sounds are with them.</param>
        public int Take(float[] voice, float[] around, out bool any)
        {
            int count = Math.Min(Due, voice.Length);
            Array.Copy(_voice, voice, count);
            Array.Copy(_around, around, count);
            any = Array.FindIndex(around, 0, count, Sounds) >= 0;
            Forget(count);
            return count;
        }

        public void Clear() => (_count, _held, _late) = (0, 0, 0);

        private static readonly Predicate<float> Sounds = value => value != 0f;

        private void Put(float[] voice, float[]? around, int count)
        {
            // More than there's room for only comes after the game has stood still.
            Forget(Math.Max(0, Math.Min(_count, _count + count - _voice.Length)));
            Array.Copy(voice, 0, _voice, _count, count);
            if (around != null)
                Array.Copy(around, 0, _around, _count, count);
            else
                Array.Clear(_around, _count, count);
            _count += count;
        }

        private void Forget(int count)
        {
            if (count == 0)
                return;
            _count -= count;
            Array.Copy(_voice, count, _voice, 0, _count);
            Array.Copy(_around, count, _around, 0, _count);
        }
    }
}
