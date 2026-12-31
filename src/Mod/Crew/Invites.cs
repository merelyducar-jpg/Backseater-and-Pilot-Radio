using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewCore
{
    /// <summary>
    /// Who a pilot has invited aboard, and into which seat. The host has the list that counts, and tells the pilot and whoever is
    /// invited. An invite is the pilot's yes in advance: whoever takes it sits down without another question. No game types, so it's
    /// tried outside the game.
    /// </summary>
    internal sealed class Invites
    {
        /// <summary>That many at once for one aircraft.</summary>
        public const int Most = 6;

        /// <summary>Seconds in which somebody who has said no can't be asked again by the same aircraft.</summary>
        public const float Quiet = 20f;

        /// <summary>Seconds that an aircraft can roll or hop without its invites being over.</summary>
        public const float Rolling = 10f;

        /// <summary>The first version that knows about them. An older one is never sent any of it.</summary>
        private static readonly Version Since = new Version(0, 4, 0);

        internal readonly struct One
        {
            public readonly uint Aircraft, Player;
            public readonly byte Seat;

            public One(uint aircraft, uint player, byte seat) { Aircraft = aircraft; Player = player; Seat = seat; }
        }

        private readonly List<One> _open = new List<One>();
        private readonly Dictionary<(uint Aircraft, uint Player), float> _no = new Dictionary<(uint, uint), float>();
        private readonly Dictionary<uint, float> _moving = new Dictionary<uint, float>();

        public static bool Knows(string version) => Version.TryParse(version, out Version theirs) && theirs >= Since;

        public bool Any => _open.Count > 0;

        /// <summary>Everybody who's invited into that aircraft, the oldest first.</summary>
        public List<One> Of(uint aircraft) => _open.FindAll(one => one.Aircraft == aircraft);

        public bool Has(uint aircraft, uint player) => _open.Exists(one => one.Aircraft == aircraft && one.Player == player);

        /// <summary>What somebody is invited into. With more than one, it's the newest.</summary>
        public One? For(uint player) => player != 0 && _open.FindLastIndex(one => one.Player == player) is int at && at >= 0 ? _open[at] : (One?)null;

        /// <returns>Null when it's done, or in a few words why it isn't.</returns>
        public string? Add(uint aircraft, uint player, byte seat, float now)
        {
            if (Has(aircraft, player))
                return "ALREADY INVITED";
            if (_no.TryGetValue((aircraft, player), out float at) && now - at < Quiet)
                return "THEY JUST SAID NO";
            if (_open.Count(one => one.Aircraft == aircraft) >= Most)
                return "THAT'S ENOUGH INVITES FOR NOW";
            _open.Add(new One(aircraft, player, seat));
            return null;
        }

        /// <summary>Taken back by the pilot, or no longer needed.</summary>
        public bool Drop(uint aircraft, uint player) => _open.RemoveAll(one => one.Aircraft == aircraft && one.Player == player) > 0;

        /// <summary>They don't want to.</summary>
        public bool Refuse(uint aircraft, uint player, float now)
        {
            if (!Drop(aircraft, player))
                return false;
            _no[(aircraft, player)] = now;
            return true;
        }

        /// <summary>All that somebody has, once they sit somewhere.</summary>
        public List<One> DropAll(uint player)
        {
            List<One> gone = _open.FindAll(one => one.Player == player);
            _open.RemoveAll(one => one.Player == player);
            return gone;
        }

        /// <summary>On any other PC: what the host has for one aircraft now.</summary>
        public void Set(uint aircraft, IReadOnlyList<uint> players, IReadOnlyList<byte> seats)
        {
            // The ones that stay keep their place, so the newest is still the newest.
            _open.RemoveAll(one => one.Aircraft == aircraft && !players.Contains(one.Player));
            for (int i = 0; i < Math.Min(Math.Min(players.Count, seats.Count), Most); i++)
                if (players[i] != 0 && !Has(aircraft, players[i]))
                    _open.Add(new One(aircraft, players[i], seats[i]));
        }

        /// <summary>Twice a second on the host.</summary>
        /// <param name="stands">Whether somebody could come aboard that aircraft now, or null when it's gone or has another pilot.</param>
        /// <param name="free">Whether that player could still come: on the same side, without an aircraft or a seat of their own.</param>
        /// <returns>Those that are over.</returns>
        public List<One> Clean(Func<uint, bool?> stands, Func<One, bool> free, float now)
        {
            var over = new List<One>();
            foreach (IGrouping<uint, One> each in _open.GroupBy(one => one.Aircraft).ToList())
            {
                bool? here = stands(each.Key);
                if (here == true)
                    _moving.Remove(each.Key);
                else if (here == false && !_moving.ContainsKey(each.Key))
                    _moving[each.Key] = now;
                bool gone = here == null || (here == false && now - _moving[each.Key] > Rolling);
                over.AddRange(each.Where(one => gone || !free(one)));
            }
            foreach (One one in over)
                Drop(one.Aircraft, one.Player);
            foreach (uint aircraft in _moving.Keys.Where(aircraft => !_open.Exists(one => one.Aircraft == aircraft)).ToList())
                _moving.Remove(aircraft);
            foreach ((uint, uint) old in _no.Where(one => now - one.Value >= Quiet).Select(one => one.Key).ToList())
                _no.Remove(old);
            return over;
        }

        public void Clear()
        {
            _open.Clear();
            _no.Clear();
            _moving.Clear();
        }
    }
}
