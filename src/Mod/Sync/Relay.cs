using System.Collections.Generic;

namespace CrewSync
{
    /// <summary>Decides when a screen's state goes out: what's new within a tenth of a second, and otherwise once a second, which also reaches anyone who has just come aboard. No game code here, so all of it can be tested.</summary>
    internal sealed class Outbox
    {
        /// <summary>Seconds between two of the same.</summary>
        public const float Repeat = 1f;

        /// <summary>When nobody has shared anything for this long, nothing more goes out.</summary>
        public const float Quiet = 0.5f;

        private byte[]? _state, _sent;
        private float _shared = float.NegativeInfinity, _at = float.NegativeInfinity;

        /// <param name="state">Copied when it's new, so the caller may use the same array again.</param>
        public void Put(byte[] state, float now)
        {
            if (_state == null || !Same(state, _state))
                _state = (byte[])state.Clone();
            _shared = now;
        }

        public bool Due(float now, out byte[] state)
        {
            state = _state!;
            if (_state == null || now - _shared > Quiet || (_sent != null && Same(_state, _sent) && now - _at < Repeat))
                return false;
            _sent = _state;
            _at = now;
            return true;
        }

        /// <summary>The next one goes out at once, whatever it is.</summary>
        public void Again() => _sent = null;

        private static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
                return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i])
                    return false;
            return true;
        }
    }

    /// <summary>The last state of each screen that came in, and from whom.</summary>
    internal sealed class Inbox
    {
        /// <summary>Seconds after which one is thrown away. Whoever draws it stops much earlier.</summary>
        public const float Keep = 10f;

        private readonly Dictionary<(uint Aircraft, byte Seat), (uint Player, byte[] State, float At)> _last = new Dictionary<(uint, byte), (uint, byte[], float)>();

        public int Count => _last.Count;

        public void Put(uint aircraft, byte seat, uint player, byte[] state, float now)
        {
            // Another aircraft's are of no use any more: a player is only ever aboard one.
            foreach (var key in new List<(uint, byte)>(_last.Keys))
                if (key.Item1 != aircraft || now - _last[key].At > Keep)
                    _last.Remove(key);
            _last[(aircraft, seat)] = (player, state, now);
        }

        public byte[]? Get(uint aircraft, byte seat, float now, out uint player, out float age)
        {
            player = 0;
            age = float.PositiveInfinity;
            if (!_last.TryGetValue((aircraft, seat), out (uint Player, byte[] State, float At) last) || now - last.At > Keep)
                return null;
            player = last.Player;
            age = now - last.At;
            return last.State;
        }

        public void Clear() => _last.Clear();
    }

    /// <summary>So one broken PC can't flood the rest: the host passes on this many a second for each player and drops the others.</summary>
    internal sealed class Limit
    {
        private readonly int _most;

        public Limit(int most = 25) => _most = most;

        private readonly Dictionary<uint, (float From, int Count)> _used = new Dictionary<uint, (float, int)>();

        public bool Take(uint player, float now)
        {
            if (!_used.TryGetValue(player, out (float From, int Count) used) || now - used.From >= 1f || now < used.From)
                used = (now, 0);
            used.Count++;
            _used[player] = used;
            return used.Count <= _most;
        }

        public void Clear() => _used.Clear();
    }
}
