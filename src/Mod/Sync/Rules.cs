using System;
using System.Collections.Generic;

namespace CrewSync
{
    /// <summary>
    /// A level another PC decides, such as the capacitor's charge. It arrives several times a second, so between two updates
    /// this carries on at the last rate, for a moment. No game code here, so all of it can be tested.
    /// </summary>
    internal sealed class RemoteLevel
    {
        /// <summary>Seconds to carry on past the last update.</summary>
        public const float Ahead = 0.25f;
        /// <summary>After this long without an update, this PC goes back to its own simulation.</summary>
        public const float Stale = 1.5f;
        /// <summary>Seconds between two updates as they're sent.</summary>
        public const float Sent = 0.1f;
        /// <summary>No aircraft holds anywhere near as much.</summary>
        public const float Most = 1e6f;

        private float _value, _rate, _highest, _at = float.NegativeInfinity;
        private byte _sequence;

        /// <summary>Takes in an update. False for one that is broken, or that was overtaken by a newer one.</summary>
        public bool Hear(float value, byte sequence, float now)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f || value > Most)
                return false;
            float since = now - _at;
            bool following = since <= Stale;
            if (following && (sbyte)(sequence - _sequence) <= 0)
                return false;
            // By how far apart they were sent, not by how they arrive: one that's late and the next right behind it look like a jump.
            _rate = !following ? 0f : (value - _value) / Math.Max(since, Sent * (byte)(sequence - _sequence));
            _highest = following ? Math.Max(_highest, value) : value;
            _value = value;
            _sequence = sequence;
            _at = now;
            return true;
        }

        public bool TryGet(float now, out float value)
        {
            float since = now - _at;
            value = Math.Min(Math.Max(_value + _rate * Math.Min(Math.Max(since, 0f), Ahead), 0f), _highest);
            return since <= Stale;
        }
    }

    /// <summary>
    /// Decides when a difference in a count is real. While something fires, the PCs are always a few rounds apart, so it only
    /// counts once both sides are quiet and it has been seen twice in a row. It gives up after a few tries that change nothing.
    /// </summary>
    internal sealed class Mismatch
    {
        public const int SeenBefore = 2;
        public const int MaxTries = 3;

        private readonly Dictionary<int, (int Seen, int Tries)> _items = new Dictionary<int, (int, int)>();

        /// <returns>Whether to correct this one now.</returns>
        public bool Check(int item, bool quiet, bool same)
        {
            _items.TryGetValue(item, out (int Seen, int Tries) state);
            if (same)
            {
                _items.Remove(item);
                return false;
            }
            if (!quiet || state.Tries >= MaxTries)
                return false;
            state.Seen++;
            bool correct = state.Seen >= SeenBefore;
            _items[item] = correct ? (0, state.Tries + 1) : state;
            return correct;
        }

        public bool GaveUp(int item) => _items.TryGetValue(item, out (int Seen, int Tries) state) && state.Tries >= MaxTries;
    }

    internal static class Counts
    {
        public static bool Same(int[] a, int[] b)
        {
            if (a.Length != b.Length)
                return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i])
                    return false;
            return true;
        }

        public static string Show(int[] counts) => counts.Length == 0 ? "none" : string.Join("+", counts);
    }
}
