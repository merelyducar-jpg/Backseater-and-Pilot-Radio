using System;
using System.Collections.Generic;
using RadarsLayer;

namespace CrewStations
{
    /// <summary>What a contact is, as far as sorting them goes.</summary>
    internal enum Kind { Aircraft, Ground, Ship, Building, Missile }

    /// <summary>Which contacts count: everything hostile but missiles, or one sort, or several sorts together.</summary>
    [Flags]
    internal enum Filter { All = 0, Radar = 1, Air = 2, Ground = 4, Ship = 8, Building = 16, Missile = 32, Locked = 64, Surface = Ground | Ship | Building }

    /// <summary>The buttons for those, and what a press on one does.</summary>
    internal static class Sorts
    {
        /// <summary>The four beside a contact, and the eight over the list, each in their order.</summary>
        public static readonly Filter[] Short = { Filter.All, Filter.Radar, Filter.Air, Filter.Surface }, Long = { Filter.All, Filter.Radar, Filter.Air, Filter.Missile, Filter.Ground, Filter.Ship, Filter.Building, Filter.Locked };

        public static Filter Of(Kind kind) => kind == Kind.Aircraft ? Filter.Air : kind == Kind.Ground ? Filter.Ground : kind == Kind.Ship ? Filter.Ship : kind == Kind.Building ? Filter.Building : Filter.Missile;

        /// <summary>
        /// After a press on a button over the list. Out of ALL it's only that sort. The next one comes on top, and a second press
        /// takes a sort off again. With none left, or with all but the missiles, it's ALL.
        /// </summary>
        public static Filter Press(Filter now, Filter sort)
        {
            Filter next = sort == Filter.All ? Filter.All : now ^ sort;
            return (next | Filter.Radar) == (Filter.Radar | Filter.Air | Filter.Surface) ? Filter.All : next;
        }

        public static bool Lit(Filter now, Filter sort) => sort == Filter.All ? now == Filter.All : (now & sort) != 0;

        /// <summary>One key goes through them, one sort at a time.</summary>
        /// <param name="list">The list is open, with its longer row of buttons.</param>
        public static Filter After(Filter now, bool list)
        {
            Filter[] row = list ? Long : Short;
            return row[(Array.IndexOf(row, now) + 1) % row.Length];
        }
    }

    /// <summary>The contact a specialist is looking at: none, one on the map, or one whose symbol has gone since.</summary>
    internal enum Focus { None, On, Lost }

    /// <summary>One symbol on the specialist's own map, with what's needed to sort it.</summary>
    internal readonly struct Blip
    {
        public readonly uint Id;
        public readonly bool Hostile, Radar;

        /// <summary>By anybody aboard.</summary>
        public readonly bool Locked;

        /// <summary>Where it comes among everything that's locked aboard, from 1, or 0.</summary>
        public readonly int Place;
        public readonly Kind Kind;
        public readonly float East, North;

        public Blip(uint id, bool hostile, Kind kind, bool radar, float east, float north, bool locked = false, int place = 0) { Id = id; Hostile = hostile; Kind = kind; Radar = radar; East = east; North = north; Locked = locked; Place = place; }

        public bool Passes(Filter filter) => Hostile && (filter == Filter.All ? Kind != Kind.Missile
            : (filter & Sorts.Of(Kind)) != 0 || ((filter & Filter.Radar) != 0 && Radar && Kind != Kind.Missile) || ((filter & Filter.Locked) != 0 && Locked));
    }

    /// <summary>
    /// Which contacts the RADARS filter lets through: those of a type that has a radar, going by the game's own data on the
    /// type and by RADARS' own facts. It says nothing about whether that radar is on.
    /// </summary>
    internal static class KnownRadar
    {
        /// <summary>Fighters have a radar too, and a rating of 0.6 at most. The Medusa has 0.8.</summary>
        private const float RadarAircraft = 0.7f;

        /// <param name="told">What this player's own map calls the contact. One that it doesn't name yet isn't a known radar, whatever it is.</param>
        /// <param name="type">What its type is called.</param>
        public static bool Is(TypeFacts facts, string told, string? type)
        {
            string name = Letters.Plain(type, "", 60);
            return name.Length > 0 && told.StartsWith(name, StringComparison.Ordinal) && (facts.Platform == Platform.Aircraft ? facts.RadarIdentity > RadarAircraft : facts.ClassedAsRadar || facts.CarriesRadar);
        }
    }

    /// <summary>
    /// Goes through the hostile contacts on the specialist's own map, one press at a time, nearest first. While somebody
    /// presses, the order stands still, because contacts that overtake each other would otherwise be skipped or come twice.
    /// It only looks: locking is another press, and nothing here fires. No game types, so all of it can be tried outside.
    /// </summary>
    internal sealed class Cycle
    {
        /// <summary>The order is taken anew when this many milliseconds have passed since the last step.</summary>
        public const long Rest = 6000;

        /// <summary>As of the last step, without those that have gone since.</summary>
        private readonly List<uint> _order = new List<uint>();

        private Dictionary<uint, Blip> _seen = new Dictionary<uint, Blip>();
        private double _east, _north;
        private bool _running;
        private long _stepped;

        /// <summary>Those that came before the one that got lost, as long as they stay.</summary>
        private readonly HashSet<uint> _before = new HashSet<uint>();

        public Filter Filter { get; private set; }

        /// <summary>The order stands still, because somebody goes through it.</summary>
        public bool Still => _running;

        public Focus State { get; private set; }

        /// <summary>The contact looked at, or the one that was, or 0.</summary>
        public uint Id { get; private set; }

        /// <summary>What the map has now. Before every press, and often enough to notice one that goes and comes back.</summary>
        /// <param name="now">Milliseconds.</param>
        public void See(IEnumerable<Blip> blips, double ownEast, double ownNorth, long now)
        {
            var seen = new Dictionary<uint, Blip>();
            foreach (Blip blip in blips)
                seen[blip.Id] = blip;
            if (_running && now - _stepped >= Rest)
                _running = false;
            // Its place, while it still has one.
            List<uint> order = Order();
            _seen = seen;
            _east = ownEast;
            _north = ownNorth;
            if (State == Focus.On && !Listed(Id))
            {
                State = Focus.Lost;
                _before.Clear();
                _before.UnionWith(order.GetRange(0, Math.Max(0, order.IndexOf(Id))));
            }
            else if (State == Focus.Lost && Listed(Id))
                State = Focus.On;
            // One that comes back later counts as new.
            _order.RemoveAll(id => !Listed(id));
            _before.RemoveWhere(id => !Listed(id));
        }

        /// <summary>One further, or one back, and around at the ends.</summary>
        /// <returns>Whether there was one to go to.</returns>
        public bool Step(int way, long now)
        {
            bool running = _running;
            List<uint> order = Order();
            if (order.Count == 0)
            {
                // Nothing left to go to, so one that's gone isn't kept up either.
                Clear();
                return false;
            }
            _order.Clear();
            _order.AddRange(order);
            _running = true;
            _stepped = now;
            int at = State == Focus.On ? order.IndexOf(Id) + way : State == Focus.Lost && running ? order.FindAll(_before.Contains).Count + (way > 0 ? 0 : -1) : 0;
            Take(order[(at % order.Count + order.Count) % order.Count]);
            return true;
        }

        /// <summary>A click on a symbol, or on a row of the list.</summary>
        /// <param name="listed">On a row. It may be there still although it isn't one of the sort any more, and the list stays as it is.</param>
        /// <returns>Whether it's one that can be looked at here: hostile, and no missile unless the filter has them.</returns>
        public bool Pick(uint id, bool listed = false)
        {
            if (!_seen.TryGetValue(id, out Blip blip) || !blip.Hostile || !(listed || blip.Passes(Filter.All) || blip.Passes(Filter)))
                return false;
            if (!listed && !blip.Passes(Filter))
                Filter = Filter.All;
            _running = false;
            Take(id);
            return true;
        }

        public void NextFilter() => Show(Sorts.After(Filter, false));

        /// <summary>Only contacts of one sort from now on. The one looked at stays if it's of that sort. Otherwise it's the nearest that is.</summary>
        public void Show(Filter filter)
        {
            Filter = filter;
            _running = false;
            if (State == Focus.On && _seen.TryGetValue(Id, out Blip blip) && blip.Passes(filter))
                return;
            State = Focus.None;
            List<uint> order = Order();
            if (order.Count > 0)
                Take(order[0]);
            else
                Clear();
        }

        /// <summary>While somebody points at the list, its contacts keep the order they have there, for the keys too.</summary>
        public void Hold(IEnumerable<uint> shown, long now)
        {
            _order.Clear();
            foreach (uint id in shown)
                if (Listed(id))
                    _order.Add(id);
            _running = true;
            _stepped = now;
        }

        /// <summary>Nothing is looked at any more.</summary>
        public void Clear()
        {
            Id = 0;
            State = Focus.None;
            _running = false;
        }

        /// <summary>Which one this is, from 1, and of how many. It's 0 without one, and for one that's lost.</summary>
        public (int Place, int Total) Count()
        {
            List<uint> order = Order();
            return (State == Focus.On ? order.IndexOf(Id) + 1 : 0, order.Count);
        }

        /// <summary>It's on the map now, whatever its sort.</summary>
        public bool Has(uint id) => _seen.ContainsKey(id);

        /// <summary>The order now: the one that was taken, with those that came since at its end. Without a run it's what's locked aboard first, the pilot's before the WSO's, and then the nearest.</summary>
        public List<uint> Order()
        {
            var order = new List<uint>();
            if (_running)
                order.AddRange(_order);
            var rest = new List<uint>();
            foreach (KeyValuePair<uint, Blip> one in _seen)
                if (Listed(one.Key) && !order.Contains(one.Key))
                    rest.Add(one.Key);
            rest.Sort((a, b) => Placed(a) is int one && Placed(b) is int other && one != other ? one.CompareTo(other) : Away(a) is double first && Away(b) is double second && first != second ? first.CompareTo(second) : a.CompareTo(b));
            order.AddRange(rest);
            return order;
        }

        /// <summary>What nobody has locked comes after all that somebody has.</summary>
        private int Placed(uint id) => _seen[id].Place is int place && place > 0 ? place : int.MaxValue;

        private void Take(uint id)
        {
            Id = id;
            State = Focus.On;
        }

        /// <summary>With LOCKED on, one that the player looks at while they let it go stays until they go on to another. It's still on the map, and they may want it back.</summary>
        private bool Listed(uint id) => _seen.TryGetValue(id, out Blip blip) && (blip.Passes(Filter) || ((Filter & Filter.Locked) != 0 && id == Id && State == Focus.On && blip.Hostile));

        /// <summary>Flat, and squared: it's only compared.</summary>
        private double Away(uint id)
        {
            Blip blip = _seen[id];
            double east = blip.East - _east, north = blip.North - _north;
            return east * east + north * north;
        }
    }
}
