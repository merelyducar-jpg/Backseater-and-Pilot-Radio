using System;
using System.Collections.Generic;

namespace CrewStations
{
    /// <summary>
    /// Which contacts a list shows, in which order, and which page of it is open. Rows that jump about can't be read, and one
    /// that moves under the pointer gets the wrong contact locked. So nothing moves while somebody points at the list, a
    /// contact that goes meanwhile leaves its row empty, and otherwise the order is taken anew every two seconds. While
    /// somebody steps through the contacts, it's their order. No game types, so all of it can be tried outside.
    /// </summary>
    internal sealed class Listing
    {
        /// <summary>Milliseconds between two sortings while nobody does anything.</summary>
        public const long Calm = 2000;

        private readonly List<uint> _ids = new List<uint>();
        private long _sorted;
        private bool _any;

        public IReadOnlyList<uint> Ids => _ids;

        /// <summary>What it lists.</summary>
        public Filter Filter { get; private set; }

        /// <summary>The open page, from 0.</summary>
        public int Page { get; private set; }

        /// <param name="order">The contacts that the filter lets through, as the keys go through them.</param>
        /// <param name="still">Somebody goes through them, so that order stands still by itself.</param>
        /// <param name="held">The pointer is on the list.</param>
        /// <param name="fit">How many rows a page has.</param>
        /// <param name="now">Milliseconds.</param>
        public void See(List<uint> order, Filter filter, bool still, bool held, int fit, long now)
        {
            bool other = !_any || filter != Filter;
            if (other)
                Page = 0;
            if (other || (!held && (still || now - _sorted >= Calm)))
            {
                _ids.Clear();
                _ids.AddRange(order);
                _sorted = now;
            }
            else
            {
                if (!held)
                    _ids.RemoveAll(id => !order.Contains(id));
                foreach (uint id in order)
                    if (!_ids.Contains(id))
                        _ids.Add(id);
            }
            _any = true;
            Filter = filter;
            Turn(0, fit);
        }

        /// <summary>So many pages on, or back. It stops at both ends.</summary>
        public void Turn(int by, int fit) => Page = Math.Max(0, Math.Min(Pages(fit) - 1, Page + by));

        public int Pages(int fit) => Math.Max(1, (_ids.Count + fit - 1) / fit);

        /// <summary>Opens the page with that contact on it, if there's one.</summary>
        public void Open(uint id, int fit)
        {
            int at = _ids.IndexOf(id);
            if (at >= 0)
                Page = at / fit;
        }
    }

    /// <summary>One line of the list.</summary>
    internal readonly struct ListRow
    {
        /// <summary>Its number is 0 when the contact has gone while somebody pointed at the list.</summary>
        public readonly Mark Mark;

        public readonly Reading Far;

        /// <summary>One of the pods is on it, by what the pilot's PC says.</summary>
        public readonly bool Jammed;

        public ListRow(Mark mark, Reading far, bool jammed) { Mark = mark; Far = far; Jammed = jammed; }
    }

    internal sealed class ListView
    {
        /// <summary>Those of the open page.</summary>
        public ListRow[] Rows = new ListRow[0];

        public int Page, Pages = 1, Total;
        public Filter Filter;

        /// <summary>The contact looked at, the one whose row is under the pointer, and whether it's on the box in that row. The numbers are 0 for none.</summary>
        public uint Focus, Hover;
        public bool OnBox;

        /// <summary>This player has something locked, so there's something to let go.</summary>
        public bool Any;

        /// <summary>What the player's distances are in, as the head of that column.</summary>
        public string Unit = "";
    }

    /// <summary>
    /// The list of everything that can be locked, for any page that has a box of at least 400 by 330 pixels for it. It's laid out
    /// like the game's own TARGET SELECTION: buttons for the sorts, and a row with a tick for each contact. The game's lists only
    /// what's locked already, and its buttons say what the Target Select key may pick. This one lists all that the player's own
    /// map has, so they can be picked from it. Values only, and no game types.
    /// </summary>
    internal static class TargetList
    {
        public const int LeastWidth = 400, LeastHeight = 330;

        private const float Row = 42f, High = 46f, Gap = 6f, Side = 8f, Titles = 28f;

        /// <summary>What's written on the buttons, in the order of Sorts.Long.</summary>
        private static readonly string[] Names = { "ALL", "RADAR", "AIR", "MSL", "GND", "SHIP", "BLDG", "LOCKED" };

        private static int Columns(float wide) => wide >= 2f * Side + 8f * 98f ? 8 : 4;

        /// <summary>How far down the first row begins.</summary>
        private static float First(float wide) => Gap + (float)(Names.Length / Columns(wide)) * (High + Gap) + Titles;

        /// <summary>How many rows a box of that size has room for.</summary>
        public static int Fit(float wide, float high) => Math.Max(1, (int)((high - First(wide) - High - 2f * Gap + 2f) / Row));

        public static void Draw(Painter p, ListView v, (float X, float Y, float Wide, float High) box, List<Zone> zones, Act under)
        {
            (float left, float top, float wide, float high) = box;
            p.Fill(left, top, wide, high, Look.Back);
            p.Fill(left, top, 1f, high, Look.Line);
            int columns = Columns(wide), fit = Fit(wide, high);
            float cell = (wide - 2f * Side - (columns - 1) * Gap) / columns;
            for (int i = 0; i < Names.Length; i++)
                RearPages.Button(p, zones, Act.SortAll + i, Names[i], (left + Side + i % columns * (cell + Gap), top + Gap + (float)(i / columns) * (High + Gap), cell, High), RearPages.Small, Sorts.Lit(v.Filter, Sorts.Long[i]), under, Does.Sort);

            float first = top + First(wide), title = first - Titles / 2f - 1f, name = left + 100f, right = left + wide - 15f;
            p.Text(v.Total == 1 ? "1 CONTACT" : v.Total + " CONTACTS", left + 18f, title, RearPages.Small, RearPages.Muted, Align.Left, wide - 120f);
            p.Text(v.Unit, right, title, RearPages.Small, RearPages.Muted, Align.Right, 70f);
            if (v.Rows.Length == 0)
                p.Text(RearPages.None(v.Filter), left + wide / 2f, first + Row * 1.5f, 23f, RearPages.Muted, Align.Middle, wide - 40f);
            for (int i = 0; i < v.Rows.Length && i < fit; i++)
                Line(p, v, v.Rows[i], (left, first + i * Row, wide), name, right, zones);

            float low = top + high - Gap - High, turn = 56f;
            foreach ((Act act, float x, float way, bool can) in new[] { (Act.PageUp, left + Side, -1f, v.Page > 0), (Act.PageDown, left + Side + turn + Gap, 1f, v.Page < v.Pages - 1) })
            {
                RearPages.Button(p, zones, act, "", (x, low, turn, High), RearPages.Small, false, under, Does.Act, can);
                float middle = x + turn / 2f, y = low + High / 2f;
                p.Shape(Look.Sign(can, act == under), middle, y + way * 9f, middle - 12f, y - way * 7f, middle + 12f, y - way * 7f);
            }
            float all = 190f, from = left + Side + 2f * turn + Gap;
            p.Text($"{v.Page + 1}/{v.Pages}", (from + left + wide - Side - all) / 2f, low + High / 2f, RearPages.Small, Look.Green, Align.Middle, wide - 2f * Side - 2f * turn - Gap - all - 12f);
            RearPages.Button(p, zones, Act.UnlockAll, "UNLOCK ALL", (left + wide - Side - all, low, all, High), RearPages.Small, false, under, Does.Stop, v.Any);
        }

        private static void Line(Painter p, ListView v, ListRow row, (float X, float Y, float Wide) at, float name, float right, List<Zone> zones)
        {
            Mark mark = row.Mark;
            float middle = at.Y + Row / 2f, boxX = at.X + 18f, boxY = middle - 13f, symbol = at.X + 74f;
            if (mark.Id == 0)
            {
                p.Fill(at.X + Side, at.Y, at.Wide - 2f * Side, 1f, Look.Line);
                p.Text("GONE", name, middle, RearPages.Small, RearPages.Ghost);
                return;
            }
            Ink ink = mark.Remembered ? Look.Yellow : mark.Id == v.Focus ? Look.White : Look.Red;
            if (mark.Id == v.Focus)
            {
                p.Fill(at.X + 4f, at.Y + 1f, at.Wide - 8f, Row - 2f, Look.Pane);
                p.Frame(at.X + 4f, at.Y + 1f, at.Wide - 8f, Row - 2f, 2.6f, mark.Remembered ? Look.Yellow : Look.Green);
            }
            else
                p.Fill(at.X + Side, at.Y, at.Wide - 2f * Side, 1f, Look.Line);
            if (mark.Id == v.Hover && !v.OnBox)
                Pages.Brackets(p, at.X + 50f, at.Y + 3f, at.Wide - 57f, Row - 6f, 10f, 3f, Look.White);
            Look.Tick(p, boxX, boxY, 26f, mark.Locked, mark.Id == v.Hover && v.OnBox);
            // As it is on the map, but upright: an aircraft's heading is on the map beside this.
            if (mark.Symbol != null)
                p.Turned(mark.Symbol.Shape, mark.Symbol.Size, symbol, middle, 0f, mark.Ink, mark.Remembered);
            else
                p.Shape(mark.Ink, symbol, middle - 9f, symbol + 8f, middle, symbol, middle + 9f, symbol - 8f, middle);
            if (mark.Remembered)
                foreach ((float line, Ink with) in new[] { (5.5f, Look.Back), (2.6f, Look.Yellow) })
                    p.Line(symbol - 13f, middle + 13f, symbol + 13f, middle - 13f, line, with);

            // The head of the column says what it's in. Only another unit, such as metres close by, is written out.
            string far = row.Far.Unit == v.Unit ? row.Far.Number : row.Far.Told;
            float end = right - p.Text(far, right, middle, 23f, mark.Remembered ? Look.Yellow : Look.White, Align.Right, 150f) - 12f;
            if (row.Jammed)
            {
                end -= 28f;
                p.Fill(end, middle - 15f, 28f, 30f, Look.Green);
                p.Text("J", end + 14f, middle, RearPages.Small, Look.Back, Align.Middle);
                end -= 5f;
            }
            if (mark.Others)
            {
                end -= 28f;
                Look.Frame(p, end, middle - 15f, 28f, 30f, 2f, Look.Crew);
                p.Text(mark.By!.Substring(0, 1), end + 14f, middle, RearPages.Small, Look.Crew, Align.Middle);
                end -= 5f;
            }
            p.Text(string.IsNullOrEmpty(mark.Code) ? "CONTACT" : mark.Code!, name, middle, 23f, ink, Align.Left, end - 5f - name);
            // The box locks it, and the rest of the row looks at it.
            zones.Add(new Zone(Act.Lock, at.X + 2f, at.Y, 46f, Row, mark.Id));
            zones.Add(new Zone(Act.None, at.X + 48f, at.Y, at.Wide - 50f, Row, mark.Id));
        }
    }
}
