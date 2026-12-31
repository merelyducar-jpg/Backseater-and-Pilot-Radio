using System;
using System.Collections.Generic;

namespace CrewStations
{
    /// <summary>A part of a page that something has.</summary>
    internal readonly struct Patch
    {
        public readonly float X, Y, Wide, High;

        public Patch(float x, float y, float wide, float high) { X = x; Y = y; Wide = wide; High = high; }

        public static Patch Around(float x, float y, float half) => new Patch(x - half, y - half, 2f * half, 2f * half);

        /// <summary>They overlap, or are less than that apart.</summary>
        public bool Meets(Patch other, float gap = 0f) => X < other.X + other.Wide + gap && other.X < X + Wide + gap && Y < other.Y + other.High + gap && other.Y < Y + High + gap;

        /// <summary>A straight line goes through it.</summary>
        public bool Cut(Lead line)
        {
            float from = 0f, to = 1f;
            return line.Any && Between(line.X0, line.X1 - line.X0, X, X + Wide, ref from, ref to) && Between(line.Y0, line.Y1 - line.Y0, Y, Y + High, ref from, ref to);
        }

        private static bool Between(float start, float way, float low, float high, ref float from, ref float to)
        {
            if (way == 0f)
                return start > low && start < high;
            float one = (low - start) / way, other = (high - start) / way;
            from = Math.Max(from, Math.Min(one, other));
            to = Math.Min(to, Math.Max(one, other));
            return from < to;
        }
    }

    /// <summary>The thin line from a symbol to its name, if that isn't right beside it.</summary>
    internal readonly struct Lead
    {
        public readonly float X0, Y0, X1, Y1;
        public readonly bool Any;

        public Lead(float x0, float y0, float x1, float y1) { X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; Any = true; }
    }

    /// <summary>A contact's name on the map. P and J are part of it, so nobody takes them for another contact's.</summary>
    internal readonly struct MapLabel
    {
        public readonly Mark Mark;

        /// <summary>What's written, or nothing when there's only room for P and J.</summary>
        public readonly string Name;

        /// <summary>The pilot has it locked, and the jammer is on it.</summary>
        public readonly bool Others, Jammed;

        /// <summary>The whole of it, and the line from it to the symbol.</summary>
        public readonly Patch At;
        public readonly Lead Lead;

        public MapLabel(Mark mark, string name, bool others, bool jammed, Patch at, Lead lead) { Mark = mark; Name = name; Others = others; Jammed = jammed; At = at; Lead = lead; }
    }

    /// <summary>
    /// Where the names on a specialist's map go. Those that matter now come first and get the best places: the contact looked
    /// at, the one whose row is pointed at, what's being jammed, the pilot's targets and the player's own. Then come the
    /// distances of the two rings, and the other names as far as there's room. No name lies on another one, on a symbol or on
    /// a line, and only the one looked at or pointed at may do so when there's no other way. Beside the list the map is smaller and every name
    /// is in a row already, so there the others only get one if it's right beside a symbol that stands alone.
    /// Values only, and no game types.
    /// </summary>
    internal sealed class MapLabels
    {
        public const float High = 34f, Chip = 28f, Gap = 3f;

        private const int Rest = 5, Close = 4, Usual = 10;

        /// <summary>The places for a name, best first: to the right of the symbol, to the left or over the middle, how far off it is to that side, and how far down its upper edge is.</summary>
        private static readonly (int Side, float Off, float Down)[] Spots = All();

        private static readonly (float Across, float Down)[] OnRing = { (0.8f, 0.6f), (-0.8f, 0.6f), (0.8f, -0.6f), (-0.8f, -0.6f), (0f, 1f) };

        private readonly float _left, _top, _right, _bottom;
        private readonly List<Patch> _written = new List<Patch>();
        private readonly List<(uint Id, float X, float Y, Patch At)> _symbols = new List<(uint, float, float, Patch)>();
        private readonly List<Lead> _leads = new List<Lead>();
        private readonly List<MapLabel> _names = new List<MapLabel>();
        private readonly List<(string Text, float X, float Y, Patch At)> _rings = new List<(string, float, float, Patch)>();

        /// <summary>Ten close ones, and then rows further out for the names that matter, the nearest first.</summary>
        private static (int, float, float)[] All()
        {
            var all = new List<(int Side, float Off, float Down)>
            {
                (1, 30f, -17f), (-1, 30f, -17f), (0, 0f, -67f), (0, 0f, 32f), (1, 31f, 26f), (-1, 31f, 26f), (1, 31f, -61f), (-1, 31f, -61f), (0, 0f, 69f), (0, 0f, -105f),
            };
            var further = new List<(int Side, float Off, float Down)>();
            for (int row = -5; row <= 5; row++)
                foreach (float off in new[] { 0f, 31f, 76f, 122f, 168f })
                    foreach (int side in off == 0f ? new[] { 0 } : new[] { 1, -1 })
                        if (off == 0f ? Math.Abs(row) > 2 : off > 31f || Math.Abs(row) > 1)
                            further.Add((side, off, -17f + 43f * row));
            float Away((int, float Off, float Down) spot) => spot.Off * spot.Off + (spot.Down + 17f) * (spot.Down + 17f);
            further.Sort((a, b) => Away(a) != Away(b) ? Away(a).CompareTo(Away(b)) : a.Side != b.Side ? b.Side.CompareTo(a.Side) : a.Down.CompareTo(b.Down));
            all.AddRange(further);
            return all.ToArray();
        }

        /// <param name="top">Where the map begins and ends on the page.</param>
        public MapLabels(float width, float top, float floor)
        {
            _left = 4f;
            _top = top + 3f;
            _right = width - 4f;
            _bottom = floor - 3f;
        }

        /// <summary>In the order they were placed.</summary>
        public IReadOnlyList<MapLabel> Names => _names;

        public IReadOnlyList<(string Text, float X, float Y, Patch At)> Rings => _rings;

        /// <summary>Something else is there, and it stays free.</summary>
        public void Keep(Patch patch) => _written.Add(patch);

        /// <param name="rings">What's written on each ring around the aircraft, and how large it is.</param>
        public void Lay(TacView view, Func<float, float> atX, Func<float, float> atY, float ownX, float ownY, params (string Text, float Ring)[] rings)
        {
            var wanted = new List<(int Rank, float Away, Mark Mark, float X, float Y)>();
            bool thin = view.List != null;
            uint pointed = view.List == null ? 0 : view.List.Hover;
            foreach (Mark mark in view.Map.Marks)
            {
                float x = atX(mark.East), y = atY(mark.North);
                if (!(x >= 0f && x <= _right + 4f && y >= _top - 3f && y <= _bottom + 3f))
                    continue;
                bool at = mark.Id != 0 && (mark.Id == view.Focus || mark.Id == pointed);
                // With the corners, the ring or the diamond around it.
                _symbols.Add((mark.Id, x, y, Patch.Around(x, y, at ? 27f : mark.Locked ? 22f : mark.Danger != Danger.None ? 21f : 14f)));
                int rank = mark.Id == 0 || !mark.Hostile ? -1 : mark.Id == view.Focus ? 0 : at ? 1 : Jammed(view, mark) ? 2 : mark.Others ? 3 : mark.Locked ? 4 : mark.Told.Passes(view.Filter) ? Rest : -1;
                if (rank >= 0)
                    wanted.Add((rank, (x - ownX) * (x - ownX) + (y - ownY) * (y - ownY), mark, x, y));
            }
            wanted.Sort((a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : a.Away != b.Away ? a.Away.CompareTo(b.Away) : a.Mark.Id.CompareTo(b.Mark.Id));
            int next = 0;
            for (; next < wanted.Count && wanted[next].Rank < Rest; next++)
                Matters(wanted[next].Mark, wanted[next].X, wanted[next].Y, wanted[next].Rank, Jammed(view, wanted[next].Mark));
            foreach ((string text, float ring) in rings)
                Ring(text, ownX, ownY, ring);
            for (; next < wanted.Count; next++)
            {
                (int _, float _, Mark mark, float x, float y) = wanted[next];
                string name = Written(mark);
                if (name.Length == 0 || (thin && _symbols.Exists(other => other.Id != mark.Id && Math.Abs(other.X - x) < 40f && Math.Abs(other.Y - y) < 40f)))
                    continue;
                if (Best(mark.Id, x, y, Wide(name, 0), thin ? Close : Usual, true, out Patch at, out Lead lead) == 0f)
                    Put(new MapLabel(mark, name, false, false, at, lead));
            }
        }

        private static bool Jammed(TacView view, Mark mark) => Array.IndexOf(view.Jammed, mark.Id) >= 0;

        private static string Written(Mark mark) => string.IsNullOrEmpty(mark.Code) ? "" : mark.Code + (mark.Remembered ? " LAST" : "");

        private static float Wide(string name, int chips) => (name.Length == 0 ? -Gap : Art.Now.Letters.Measure(name, RearPages.Small) + 14f) + chips * (Chip + Gap);

        /// <summary>One that should have its name: anywhere around it that's free, or else only its P and J.</summary>
        private void Matters(Mark mark, float x, float y, int rank, bool jammed)
        {
            // Less than that and it lies on no name and on no symbol, but at most near a line.
            const float free = 40f;
            string name = Written(mark);
            int chips = (mark.Others ? 1 : 0) + (jammed ? 1 : 0);
            if (name.Length > 0 && Best(mark.Id, x, y, Wide(name, chips), Spots.Length, false, out Patch at, out Lead lead) is float cost && (cost < free || rank <= 1))
                Put(new MapLabel(mark, name, mark.Others, jammed, at, lead));
            else if (chips > 0)
            {
                // Not on another name, which would then have the wrong letters.
                if (Best(mark.Id, x, y, Wide("", chips), Spots.Length, false, out at, out lead) < 100f)
                    Put(new MapLabel(mark, "", mark.Others, jammed, at, lead));
            }
        }

        private void Put(MapLabel label)
        {
            _names.Add(label);
            _written.Add(label.At);
            if (label.Lead.Any)
                _leads.Add(label.Lead);
        }

        /// <summary>On the ring, below and to the right, or at another corner if that's taken.</summary>
        private void Ring(string text, float ownX, float ownY, float ring)
        {
            if (text.Length == 0)
                return;
            float half = Art.Now.Letters.Measure(text, RearPages.Small) / 2f + 6f;
            foreach ((float across, float down) in OnRing)
            {
                float x = ownX + ring * across, y = ownY + ring * down;
                var at = new Patch(x - half, y - 15f, 2f * half, 30f);
                if (!Inside(at) || _written.Exists(other => at.Meets(other, 2f)) || _symbols.Exists(other => at.Meets(other.At)) || _leads.Exists(at.Cut))
                    continue;
                _rings.Add((text, x, y, at));
                _written.Add(at);
                return;
            }
        }

        private bool Inside(Patch at) => at.X >= _left && at.X + at.Wide <= _right && at.Y >= _top && at.Y + at.High <= _bottom;

        /// <summary>The best of the first so many places.</summary>
        /// <param name="only">Only one that's quite free will do, so it needn't look any further into the others.</param>
        /// <returns>0 if it's quite free, and more the more is in its way.</returns>
        private float Best(uint id, float x, float y, float wide, int places, bool only, out Patch best, out Lead line)
        {
            // If none of them is inside the map: as near as it gets.
            best = new Patch(Math.Max(_left, Math.Min(_right - wide, x + 30f + wide > _right ? x - wide - 30f : x + 30f)), Math.Max(_top, Math.Min(_bottom - High, y - 17f)), wide, High);
            line = Between(x, y, best);
            float least = float.MaxValue;
            for (int i = 0; i < places; i++)
            {
                (int side, float off, float down) = Spots[i];
                var at = new Patch(side > 0 ? x + off : side < 0 ? x - wide - off : x - wide / 2f, y + down, wide, High);
                if (!Inside(at))
                    continue;
                Lead lead = Between(x, y, at);
                float cost = Cost(id, at, lead, only ? 0f : least);
                if (cost >= least)
                    continue;
                (best, line, least) = (at, lead, cost);
                if (cost == 0f)
                    break;
            }
            return least;
        }

        /// <param name="enough">More than that isn't of interest.</param>
        private float Cost(uint id, Patch at, Lead lead, float enough)
        {
            float cost = 0f;
            foreach (Patch other in _written)
            {
                cost += at.Meets(other, 3f) ? 100f : other.Cut(lead) ? 10f : 0f;
                if (cost > enough)
                    return cost;
            }
            foreach ((uint other, float x, float y, Patch symbol) in _symbols)
            {
                if (other == id)
                    continue;
                cost += at.Meets(symbol) ? 40f : Patch.Around(x, y, 9f).Cut(lead) ? 5f : 0f;
                if (cost > enough)
                    return cost;
            }
            foreach (Lead other in _leads)
                if (at.Cut(other))
                    cost += 10f;
            return cost;
        }

        private static Lead Between(float x, float y, Patch at)
        {
            float toX = Math.Max(at.X, Math.Min(at.X + at.Wide, x)), toY = Math.Max(at.Y, Math.Min(at.Y + at.High, y)), apart = (float)Math.Sqrt((toX - x) * (toX - x) + (toY - y) * (toY - y));
            return apart > 16f ? new Lead(x + (toX - x) / apart * 14f, y + (toY - y) / apart * 14f, toX, toY) : default;
        }
    }
}
