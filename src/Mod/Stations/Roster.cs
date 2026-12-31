using System;
using System.Collections.Generic;

namespace CrewStations
{
    /// <summary>
    /// What's on a TGT page, in numbers: which contacts are in its rows and what's picked. Whoever sits there has it from their
    /// own map, and it's what everyone else aboard is told, so that both PCs draw the same rows. No positions in it.
    /// </summary>
    internal sealed class ListState
    {
        public Filter Filter;

        /// <summary>The open page of rows, from 0, and how many there are.</summary>
        public int Page, Pages = 1;

        /// <summary>Which contact is looked at, from 1, of how many. It's 0 without one.</summary>
        public int Place, Total;

        /// <summary>The contact looked at and the one whose row is under the pointer, or 0, and what the pointer is on.</summary>
        public uint Focus, Hover;
        public Act Under;

        /// <summary>The contacts of the open page. 0 is one that has gone while somebody pointed at the list.</summary>
        public List<uint> Rows = new List<uint>();
    }

    /// <summary>What a press on the list asks for, and what to say about it.</summary>
    internal enum Wish { None, Looked, Lock, Clear }

    /// <summary>
    /// The list of targets for a crew seat: every hostile contact on the player's own map, nearest first, to look at and to lock
    /// without opening the big map. It has the same rules as the specialist's list in the Medusa, <see cref="Cycle"/> and
    /// <see cref="Listing"/>. It locks nothing by itself: it only says what a press is for. No game types.
    /// </summary>
    internal sealed class Roster
    {
        /// <summary>How many rows the page has.</summary>
        public const int Fit = 5;

        private readonly Cycle _cycle = new Cycle();
        private readonly Listing _listing = new Listing();
        private Act _under;
        private uint _hover;
        private bool _on;

        /// <summary>The contact looked at, or 0.</summary>
        public uint Focus => _cycle.State == CrewStations.Focus.On ? _cycle.Id : 0;

        public Filter Filter => _cycle.Filter;

        /// <summary>What the player's own map has now, or null without one.</summary>
        /// <param name="now">Milliseconds.</param>
        public void See(MapView? view, long now)
        {
            _cycle.See(view == null ? new List<Blip>() : view.Marks.ConvertAll(mark => mark.Told), view?.OwnEast ?? 0f, view?.OwnNorth ?? 0f, now);
            Sort(now);
        }

        /// <summary>Where the pointer is. While it's on a row, no row moves.</summary>
        /// <returns>Whether that's somewhere else than before.</returns>
        public bool Point(Act under, uint contact, bool onRows)
        {
            bool other = under != _under || contact != _hover;
            (_under, _hover, _on) = (under, contact, onRows);
            return other;
        }

        /// <summary>A press on a button or a row, or one of the keys. Look at the map right before.</summary>
        /// <param name="contact">Whose row it was, or 0 for a button or a key.</param>
        public (Wish Wish, uint Contact, string Say) Press(Act act, uint contact, long now)
        {
            switch (act)
            {
                case Act.Previous:
                case Act.Next:
                    if (!_cycle.Step(act == Act.Next ? 1 : -1, now))
                        return (Wish.None, 0, _cycle.Filter == Filter.All ? "NO HOSTILE CONTACTS" : "NONE WITH THIS FILTER");
                    Follow(now);
                    return (Wish.Looked, Focus, "");
                case Act.Lock when contact == 0:
                    return Focus != 0 ? (Wish.Lock, Focus, "") : (Wish.None, 0u, _cycle.State == CrewStations.Focus.Lost ? "CONTACT GONE" : "PICK A CONTACT FIRST");
                case Act.Lock:
                case Act.None when contact != 0:
                    // The box locks at once. Elsewhere in a row the first press looks at the contact, and another one on the same locks it.
                    bool looked = Focus == contact;
                    if (!looked && !_cycle.Pick(contact, true))
                        return (Wish.None, 0, "CONTACT GONE");
                    return (looked || act == Act.Lock ? Wish.Lock : Wish.Looked, contact, "");
                case Act.NextSort:
                    return Show(Sorts.After(_cycle.Filter, true), now);
                case Act.PageUp:
                case Act.PageDown:
                    _listing.Turn(act == Act.PageUp ? -1 : 1, Fit);
                    return (Wish.None, 0, "");
                case Act.UnlockAll:
                    return (Wish.Clear, 0, "");
                default:
                    return act >= Act.SortAll && act <= Act.SortLocked ? Show(Sorts.Press(_cycle.Filter, Sorts.Long[act - Act.SortAll]), now) : (Wish.None, 0u, "");
            }
        }

        public ListState Told()
        {
            (int place, int total) = _cycle.Count();
            var told = new ListState { Filter = _cycle.Filter, Page = _listing.Page, Pages = _listing.Pages(Fit), Place = place, Total = total, Focus = Focus, Hover = _hover, Under = _under };
            for (int i = _listing.Page * Fit; i < _listing.Ids.Count && told.Rows.Count < Fit; i++)
            {
                uint id = _listing.Ids[i];
                told.Rows.Add(_cycle.Has(id) ? id : 0);
            }
            return told;
        }

        private (Wish, uint, string) Show(Filter filter, long now)
        {
            _cycle.Show(filter);
            Follow(now);
            return (Wish.Looked, Focus, "");
        }

        /// <summary>The list goes to the contact looked at.</summary>
        private void Follow(long now)
        {
            Sort(now);
            if (Focus != 0)
                _listing.Open(Focus, Fit);
        }

        private void Sort(long now)
        {
            // After another button it's sorted anew, wherever the pointer is.
            if (_on && _listing.Filter == _cycle.Filter)
                _cycle.Hold(_listing.Ids, now);
            _listing.See(_cycle.Order(), _cycle.Filter, _cycle.Still, _on, Fit, now);
        }
    }

    /// <summary>One row of the TGT page, as this PC's own map has it.</summary>
    internal readonly struct RosterRow
    {
        /// <summary>Its number is 0 for a contact that this player's map doesn't have.</summary>
        public readonly Mark Mark;

        /// <summary>Degrees from north, from the aircraft to the contact. Not said of one that's only remembered.</summary>
        public readonly int Bearing;

        public readonly Reading Far;

        public RosterRow(Mark mark, int bearing, Reading far) { Mark = mark; Bearing = bearing; Far = far; }
    }

    internal sealed class RosterView
    {
        public ListState List = new ListState();
        public RosterRow[] Rows = Array.Empty<RosterRow>();

        /// <summary>How many targets whoever sits there has locked, and whether the contact looked at is one of them.</summary>
        public int Locked;
        public bool FocusLocked;

        /// <summary>What the player's distances are in.</summary>
        public string Unit = "";

        /// <summary>The page is on a display that has the map as well, so there's a way back to it.</summary>
        public bool Tab;

        /// <summary>Why there's no list, or nothing.</summary>
        public string Why = "";

        /// <summary>The rows with what this PC's own map says about each contact.</summary>
        /// <param name="far">A distance in metres in the player's own units.</param>
        public static RosterView Of(ListState list, MapView? map, int locked, bool tab, Func<float, Reading> far)
        {
            var view = new RosterView { List = list, Locked = locked, Tab = tab, Unit = far(50000f).Unit, Why = map == null ? "NO MAP OF YOUR SIDE" : "" };
            if (map == null)
                return view;
            view.Rows = list.Rows.ConvertAll(id =>
            {
                int at = id == 0 ? -1 : map.Marks.FindIndex(mark => mark.Id == id && mark.Hostile);
                if (at < 0)
                    return default;
                Mark mark = map.Marks[at];
                double east = mark.East - map.OwnEast, north = mark.North - map.OwnNorth;
                int bearing = ((int)Math.Round(Math.Atan2(east, north) * 180.0 / Math.PI) + 360) % 360;
                return new RosterRow(mark, bearing, far((float)Math.Sqrt(east * east + north * north)));
            }).ToArray();
            view.FocusLocked = list.Focus != 0 && map.Marks.Exists(mark => mark.Id == list.Focus && mark.Locked);
            return view;
        }
    }

    /// <summary>
    /// The TGT page, 640 by 376 pixels: buttons for the sorts, five rows, and four keys, placed as in the art team's D18 r1 and drawn
    /// like the game's own TARGET SELECTION. Values only.
    /// </summary>
    internal static class RosterPage
    {
        public const float Head = 36f, Titles = 84f, First = 112f, Row = 42f, Foot = First + Roster.Fit * Row;

        private const float BoxX = 11f, BoxWide = 25f, CodeX = 48f, NameX = 172f, NameEnd = 438f, BearingX = 536f, FarX = 622f;

        private static readonly string[] Sort = { "ALL", "RDR", "AIR", "MSL", "GND", "SHP", "BLD", "LOCKED" };

        public static void Draw(Painter p, RosterView v, Notice notice, List<Zone> zones)
        {
            zones.Clear();
            p.Clear(Look.Back);
            ListState list = v.List;
            p.Fill(0f, Head - 2f, Pages.Width, 1f, Look.Line);
            Pages.Tab(p, "TGT");
            if (v.Tab)
                Key(p, zones, Act.Tactical, "MAP", (78f, 2f, 92f, 31f), 16f, Does.Page, false, list.Under);
            else
                p.Text("ENEMY", 84f, 17f, 16f, Look.Red);
            p.Text($"LOCKED {v.Locked}", 340f, 17f, 16f, v.Locked > 0 ? Look.White : Look.Soft, Align.Middle, 180f);
            p.Text($"{list.Place}/{list.Total}", 625f, 17f, 16f, Look.Green, Align.Right, 150f);

            const float cell = 74f, longer = Pages.Width - 7f * (cell + 4f);
            for (int i = 0; i < Sort.Length; i++)
                Key(p, zones, Act.SortAll + i, Sort[i], (i * (cell + 4f), Head + 3f, i == Sort.Length - 1 ? longer : cell, 43f), 17f, Does.Sort, Sorts.Lit(list.Filter, Sorts.Long[i]), list.Under);

            float title = Titles + 14f;
            p.Text("CONTACT", CodeX, title, 14f, Look.Soft);
            p.Text("NAME", NameX, title, 14f, Look.Soft);
            p.Text("BRG", BearingX, title, 14f, Look.Soft, Align.Right);
            p.Text(v.Unit, FarX, title, 14f, Look.Soft, Align.Right, 70f);
            for (int i = 0; i < Roster.Fit; i++)
            {
                float top = First + i * Row;
                p.Fill(6f, top, Pages.Width - 12f, 1f, Look.Line);
                if (i < v.Rows.Length)
                    Line(p, v, v.Rows[i], top, zones);
            }
            if (v.Rows.Length == 0)
                p.Text(v.Why.Length > 0 ? v.Why : RearPages.None(list.Filter), Pages.Width / 2f, First + Row * 2.5f, 19f, Look.Soft, Align.Middle, 600f);
            if (list.Pages > 1)
            {
                // How far down the list this is. The wheel goes on from here.
                const float high = Foot - First - 6f;
                float part = Math.Max(18f, high / list.Pages);
                p.Fill(633f, First + 3f, 4f, high, Look.Pane);
                p.Fill(633f, First + 3f + (high - part) * list.Page / (list.Pages - 1), 4f, part, Look.Green);
            }

            p.Fill(0f, Foot, Pages.Width, Pages.Height - Foot, Look.Back);
            p.Fill(6f, Foot, Pages.Width - 12f, 1f, Look.Line);
            if (notice.Any)
                Tell(p, notice);
            else
            {
                const float wide = (Pages.Width - 3f * 4f) / 4f, high = 51f;
                bool any = list.Total > 0;
                Key(p, zones, Act.Previous, "PREV", (0f, Foot + 3f, wide, high), 19f, Does.Act, false, list.Under, any);
                Key(p, zones, Act.Lock, v.FocusLocked ? "UNLOCK" : "LOCK", (wide + 4f, Foot + 3f, wide, high), 19f, Does.Act, false, list.Hover == 0 ? list.Under : Act.None, list.Focus != 0);
                Key(p, zones, Act.Next, "NEXT", (2f * (wide + 4f), Foot + 3f, wide, high), 19f, Does.Act, false, list.Under, any);
                Key(p, zones, Act.UnlockAll, "UNLOCK ALL", (3f * (wide + 4f), Foot + 3f, wide, high), 18f, Does.Stop, false, list.Under, v.Locked > 0);
            }
        }

        private static void Line(Painter p, RosterView v, RosterRow row, float top, List<Zone> zones)
        {
            Mark mark = row.Mark;
            float middle = top + Row / 2f;
            if (mark.Id == 0)
            {
                p.Text("GONE", CodeX, middle, 18f, Look.Off);
                return;
            }
            bool looked = mark.Id == v.List.Focus, over = mark.Id == v.List.Hover, last = mark.Remembered;
            // White on the lit row, because red on green is hard to read.
            Ink hostile = last ? Look.Yellow : looked ? Look.White : Look.Red;
            if (looked)
            {
                p.Fill(4f, top + 2f, 625f, Row - 3f, Look.Pane);
                Look.Frame(p, 4f, top + 2f, 625f, Row - 3f, 2f, last ? Look.Yellow : Look.Green);
            }
            Look.Tick(p, BoxX, middle - BoxWide / 2f, BoxWide, mark.Locked, over && v.List.Under == Act.Lock);
            if (over && v.List.Under != Act.Lock)
                Pages.Brackets(p, CodeX - 6f, top + 4f, 626f - CodeX, Row - 7f, 10f, 3f, Look.White);

            float end = NameEnd;
            if (mark.Others)
            {
                end -= 28f;
                Look.Frame(p, end, middle - 14f, 28f, 28f, 2f, Look.Crew);
                p.Text(mark.By!.Substring(0, 1), end + 14f, middle, 18f, Look.Crew, Align.Middle);
                end -= 8f;
            }
            if (mark.Danger == Danger.Incoming)
            {
                // As on the map: a missile that's coming for this aircraft.
                float at = end - 14f;
                p.Path(3.4f, Look.Red, at, middle - 13f, at + 13f, middle, at, middle + 13f, at - 13f, middle, at, middle - 13f);
                end -= 36f;
            }
            // One that the map doesn't name has only its number, and it's never cut short.
            string code = mark.Code ?? "", name = !string.IsNullOrEmpty(mark.Name) ? mark.Name! : mark.Kind == Kind.Missile ? "MISSILE" : "CONTACT";
            p.Text(code.StartsWith("CONTACT ", StringComparison.Ordinal) ? code.Substring(8) : code, CodeX, middle, 18f, last ? Look.Yellow : Look.Green, Align.Left, NameX - CodeX - 10f);
            p.Text(name.ToUpperInvariant(), NameX, middle, 18f, hostile, Align.Left, end - NameX);
            // Where something was seen last says nothing about where it is now.
            p.Text(last ? "LAST" : $"{row.Bearing:000}\u00B0", BearingX, middle, 18f, last ? Look.Yellow : Look.White, Align.Right, 88f);
            p.Text(last ? "--" : row.Far.Unit == v.Unit ? row.Far.Number : row.Far.Told, FarX, middle, 18f, last ? Look.Yellow : Look.White, Align.Right, 76f);
            zones.Add(new Zone(Act.Lock, 0f, top, CodeX - 6f, Row, mark.Id));
            zones.Add(new Zone(Act.None, CodeX - 6f, top, 632f - CodeX, Row, mark.Id));
        }

        /// <summary>A warning or a message takes all of the bottom line, and there's nothing to press there meanwhile.</summary>
        private static void Tell(Painter p, Notice notice)
        {
            Ink ink = notice.Threat ? Look.Red : Look.Yellow;
            Look.Frame(p, 4f, Foot + 4f, Pages.Width - 8f, Pages.Height - Foot - 8f, notice.Threat ? 4f : 2f, ink);
            const float middle = (Foot + Pages.Height) / 2f;
            float hint = string.IsNullOrEmpty(notice.Hint) ? 0f : p.Text(notice.Hint, 622f, middle, 15f, Look.White, Align.Right, 270f) + 16f;
            p.Text(notice.Text, 18f, middle, 19f, ink, Align.Left, 604f - hint);
        }

        /// <summary>The place that takes the click has no gaps, and the button in it is drawn smaller.</summary>
        private static void Key(Painter p, List<Zone> zones, Act act, string text, (float X, float Y, float Wide, float High) box, float size, Does does, bool on, Act under, bool can = true)
        {
            float side = box.X <= 0f ? 5f : 1f, end = box.X + box.Wide >= Pages.Width - 1f ? 5f : 1f, over = box.High > 40f ? 5f : 2f;
            Look.Button(p, text, (box.X + side, box.Y + over, box.Wide - side - end, box.High - 2f * over), size, does, on, can && act == under, can);
            if (can)
                zones.Add(new Zone(act, box.X, box.Y, box.Wide, box.High));
        }
    }
}
