using System;
using System.Collections.Generic;

namespace CrewStations
{
    /// <summary>What the specialist's map shows beside the map itself.</summary>
    internal sealed class TacView
    {
        public MapView Map = new MapView();

        /// <summary>How far out the two rings are, and how much of the ground the page shows from side to side, in the player's own units.</summary>
        public string Inner = "", Middle = "", Across = "";

        public Filter Filter;

        /// <summary>The contact looked at, or 0, and how far off its symbol is.</summary>
        public uint Focus;
        public Reading Far;

        /// <summary>Shares of full, or not a number when nobody knows.</summary>
        public float Charge = float.NaN, Fuel = float.NaN;

        /// <summary>What the pods are jamming right now, by what the pilot's PC says.</summary>
        public uint[] Jammed = new uint[0];

        /// <summary>The list beside a smaller map, or null while the map has the whole page.</summary>
        public ListView? List;
    }

    /// <summary>The one contact on the specialist's upper screen.</summary>
    internal sealed class TrackView
    {
        public Filter Filter;
        public Focus State;
        public int Place, Total;

        public string Name = "", Code = "";

        /// <summary>Not seen now, and who has it locked.</summary>
        public bool Remembered, Locked;

        /// <summary>The seat of whoever else aboard has it, or nothing.</summary>
        public string By = "";

        /// <summary>Degrees from north, from the aircraft to its symbol.</summary>
        public float Bearing;
        public Reading Far;

        /// <summary>Who has the jammer, in a word, and whether it's this player.</summary>
        public string Jammer = "";
        public bool Mine;

        /// <summary>Its switch is on.</summary>
        public bool Jams;

        /// <summary>The key that the bottom line tells the player about, or nothing.</summary>
        public string Lesson = "";
    }

    /// <summary>One jamming pod: what it's meant for, or what it's on.</summary>
    internal readonly struct PodRow
    {
        public readonly string Target, Far;
        public readonly PodState State;

        public PodRow(string target, string far, PodState state) { Target = target; Far = far; State = state; }
    }

    /// <summary>The jammer, on the specialist's upper screen.</summary>
    internal sealed class JamView
    {
        public JamMode Mode;
        public bool On;

        /// <summary>The host allows AUTO and the MISSILE button. Otherwise both are grey, and a click on them says why.</summary>
        public bool Auto = true;

        /// <summary>Why the switch can't be used, and what helps. Nothing when it can.</summary>
        public string Not = "", Instead = "";

        /// <summary>What the mode does now, or what it's waiting for.</summary>
        public string About = "";
        public PodRow[] Pods = new PodRow[0];

        /// <summary>A share of full, or not a number when nobody knows.</summary>
        public float Charge = float.NaN;

        /// <summary>There's a missile that the MISSILE button could lock.</summary>
        public bool Missile;

        /// <summary>Who has the jammer, in a word, whether it's this player, and whether it's what their trigger has.</summary>
        public string Jammer = "";
        public bool Mine, Trigger;

        /// <summary>The key that the bottom line tells the player about, or nothing.</summary>
        public string Lesson = "";
    }

    /// <summary>
    /// The pages of a specialist's seat: a large map on one screen, and on another one contact with the controls, or the jammer. What stands
    /// where goes back to the art team's design D14 r2 for the Medusa, and the look is that of the game's own screens. Values only, and no
    /// game types, so both can be drawn and looked at outside the game.
    /// </summary>
    internal static class RearPages
    {
        /// <summary>The map's lines above and below.</summary>
        public const int Head = 53, Foot = 67;

        /// <summary>The smallest pages that still have room for everything. The checks try them.</summary>
        public const int LeastMapWidth = 780, LeastMapHeight = 480, LeastCardWidth = 620, LeastCardHeight = 400;

        /// <summary>Nothing on either page is printed smaller.</summary>
        public const float Small = 22f;

        /// <summary>The middle of a map page and its outer ring, whatever shape the screen has. The page is four of those rings wide, if it's high enough.</summary>
        /// <param name="width">Of the part that the map has.</param>
        public static Field FieldOf(int width, int height) => new Field(width / 2f, height / 2f, Math.Min(width / 4f, Math.Min(height / 2f - Head, height / 2f - Foot) - 12f));

        /// <summary>How much of a page's width the map has. The list takes three sevenths, and never less than it needs.</summary>
        public static int SpanOf(int width, bool list) => list ? width - Math.Max(TargetList.LeastWidth, width * 3 / 7) : width;

        /// <summary>What's left of the upper screen while the game's own pictures are on: a tab on the black beside the picture.</summary>
        public static readonly (float X, float Y, float Wide, float High) Tab = (6f, 158f, 54f, 94f);

        /// <summary>Second words, what can't be used now, and a field of the grid.</summary>
        internal static readonly Ink Muted = Look.Soft, Ghost = Look.Off, Grid = new Ink(0, 255, 0, 34);

        /// <summary>The bottom line while a missile is on its way.</summary>
        internal static readonly Ink Alarm = new Ink(0x51, 0x00, 0x00);

        public static string Word(Filter filter)
        {
            switch (filter)
            {
                case Filter.All: return "ALL HOSTILE";
                case Filter.Radar: return "RADARS";
                case Filter.Air: return "AIR";
                case Filter.Surface: return "SURFACE";
                case Filter.Ground: return "GROUND";
                case Filter.Ship: return "SHIPS";
                case Filter.Building: return "BUILDINGS";
                case Filter.Missile: return "MISSILES";
                case Filter.Locked: return "LOCKED";
                default: return "SEVERAL";
            }
        }

        /// <summary>In place of a contact, when there's none of what the filter lets through.</summary>
        public static string None(Filter filter)
        {
            switch (filter)
            {
                case Filter.All: return "NO HOSTILE CONTACTS";
                case Filter.Radar: return "NO KNOWN RADARS";
                case Filter.Air: return "NO HOSTILE AIRCRAFT";
                case Filter.Surface: return "NO SURFACE CONTACTS";
                case Filter.Ship: return "NO HOSTILE SHIPS";
                case Filter.Missile: return "NO MISSILES IN SIGHT";
                case Filter.Locked: return "NOTHING LOCKED";
                default: return "NONE OF THESE";
            }
        }

        public static void Map(Painter p, TacView view, List<Zone> zones, Act under)
        {
            MapView v = view.Map;
            zones.Clear();
            p.Unclip();
            p.Clear(new Ink(0, 0, 0, 0));
            int page = p.Width, width = SpanOf(page, view.List != null), floor = p.Height - Foot;
            Field field = FieldOf(width, p.Height);
            float scale = field.PixelsPerMetre(v.Metres);
            float X(float east) => field.X + (east - v.East) * scale;
            float Y(float north) => field.Y - (north - v.North) * scale;
            p.Clip(0, Head, width, floor - Head);

            // The lines stand still on the ground, as far apart as the inner ring is wide from its middle.
            float step = field.Ring / 2f;
            if (Math.Abs(v.East * scale) < 1e6f && Math.Abs(v.North * scale) < 1e6f)
            {
                static float First(float middle, float step) => middle - (float)Math.Floor(middle / step) * step;
                for (float x = First(X(0f), step); x < width; x += step)
                    p.Fill(x, Head, 1f, floor - Head, Grid);
                for (float y = First(Y(0f), step); y < floor; y += step)
                    p.Fill(0f, y, width, 1f, Grid);
            }
            float ownX = X(v.OwnEast), ownY = Y(v.OwnNorth);
            p.Ring(ownX, ownY, field.Ring / 2f, 1.8f, Look.Line);
            p.Ring(ownX, ownY, field.Ring, 1.8f, Look.Soft);

            int focus = view.Focus == 0 ? -1 : v.Marks.FindIndex(mark => mark.Id == view.Focus);
            foreach (Mark mark in v.Marks)
            {
                float x = X(mark.East), y = Y(mark.North);
                if (mark.Danger == Danger.Incoming)
                    Pages.Coming(p, x, y, ownX, ownY, mark);
                if (!(x >= -40f && y >= -40f && x <= width + 40f && y <= p.Height + 40f))
                    continue;
                if (mark.Symbol != null)
                {
                    p.Turned(mark.Symbol.Edge, mark.Symbol.Size, x, y, mark.Turn, new Ink(0, 0, 0, 190));
                    p.Turned(mark.Symbol.Shape, mark.Symbol.Size, x, y, mark.Turn, mark.Ink, mark.Remembered);
                }
                else if (mark.Remembered)
                    p.Ring(x, y, 9f, 2.6f, mark.Ink, 5, 0.5f);
                else
                    p.Shape(mark.Ink, x, y - 9f, x + 8f, y, x, y + 9f, x - 8f, y);
                // An old place is struck through, so it's told from a new one without its colour.
                if (mark.Remembered)
                    foreach ((float line, Ink ink) in new[] { (5.5f, Look.Back), (2.6f, Look.Yellow) })
                        p.Line(x - 13f, y + 13f, x + 13f, y - 13f, line, ink);
                if (mark.Locked)
                    Look.Target(p, x, y, 19f, 2.4f);
            }
            p.Turned(Art.Now.OwnAircraft, ownX, ownY, v.Heading);
            var labels = new MapLabels(width, Head, floor);
            labels.Keep(Patch.Around(ownX, ownY, 22f));
            if (focus >= 0)
                Looked(p, width, field, view, v.Marks[focus], X(v.Marks[focus].East), Y(v.Marks[focus].North), labels, zones);
            labels.Lay(view, X, Y, ownX, ownY, (view.Inner, field.Ring / 2f), (view.Middle, field.Ring));
            Names(p, labels, view.Focus, zones);
            foreach (Mark mark in v.Marks)
            {
                if (mark.Danger == Danger.None)
                    continue;
                float[] diamond = Pages.Diamond(X(mark.East), Y(mark.North), 20f);
                p.Path(6f, Look.Back, diamond);
                p.Path(mark.Danger == Danger.Incoming ? 3.6f : 2f, new Ink(mark.Ink.R, mark.Ink.G, mark.Ink.B), diamond);
            }
            // Whose row the pointer is on.
            if (view.List is ListView rows && rows.Hover != 0 && rows.Hover != view.Focus && v.Marks.FindIndex(mark => mark.Id == rows.Hover) is int over && over >= 0)
                foreach ((float line, Ink with) in new[] { (6f, Look.Back), (2.6f, Look.White) })
                    Pages.Brackets(p, X(v.Marks[over].East) - 21f, Y(v.Marks[over].North) - 21f, 42f, 42f, 10f, line, with);
            p.Unclip();
            if (view.List is ListView list)
                TargetList.Draw(p, list, (width, Head, page - width, floor - Head), zones, under);
            width = page;

            p.Fill(0f, 0f, width, Head, Look.Back);
            p.Fill(0f, Head - 1f, width, 1f, Look.Line);
            float tabs = Tabs(p, zones, Head, ("TAC", 108f, view.List == null, Act.Tactical), ("TGT", 206f, view.List != null, Act.Targets), Look.Grey, under) + 18f;
            // A narrow page has smaller buttons and shorter words.
            bool full = width >= 1040;
            float north = view.List != null ? Math.Max(field.X, tabs + 38f) : full ? field.X : width - 220f;
            // Over the list there are buttons that say it.
            if (view.List == null)
                p.Text(Word(view.Filter), tabs, 26.5f, 22f, Look.Green, Align.Left, north - 46f - tabs);
            p.Text("N", north, 26.5f, 22f, Look.White, Align.Middle);
            p.Text(Pages.Compass(v.Heading) + "\u00B0", width - 20f, 26.5f, 26f, Look.Green, Align.Right);

            float top = floor + 6f, middle = top + 23f, next = full ? 86f : 76f, small = full ? 61f : 56f, scope = full ? 225f : 112f;
            p.Fill(0f, floor, width, Foot, Look.Back);
            p.Fill(0f, floor, width, 1f, Look.Line);
            Button(p, zones, Act.ZoomOut, "", (next - small - (full ? 9f : 6f), top, small, 46f), Small, false, under);
            Button(p, zones, Act.ZoomIn, "", (next, top, small, 46f), Small, false, under);
            Ink less = under == Act.ZoomOut ? Look.White : Look.Green, more = under == Act.ZoomIn ? Look.White : Look.Green;
            p.Fill(next - (full ? 9f : 6f) - small / 2f - 8f, middle - 1.5f, 16f, 3f, less);
            p.Fill(next + small / 2f - 8f, middle - 1.5f, 16f, 3f, more);
            p.Fill(next + small / 2f - 1.5f, middle - 8f, 3f, 16f, more);
            p.Text(view.Across, full ? 212f : 192f, middle, full ? 23f : Small, Look.White, Align.Middle, full ? 118f : 104f);
            // It lights up when the middle of the map isn't the aircraft any more.
            Button(p, zones, Act.Recentre, "CNTR", full ? (278f, top, 121f, 46f) : (252f, top, 84f, 46f), full ? 24f : Small, !v.Follow, under, Does.Page);
            float from = full ? 425f : 348f, room = width - 16f - scope - 12f - from;
            Gauge(p, "CAP", view.Charge, from, middle, 0.25f, room * 0.46f);
            Gauge(p, "FUEL", view.Fuel, full ? 612f : from + room * 0.47f + 6f, middle, 0.2f, full ? width - 16f - scope - 12f - 612f : room * 0.53f - 6f);
            Button(p, zones, Act.Native, full ? "RADAR SCOPE" : "SCOPE", (width - 17f - scope, top, scope, 46f), Small, false, under, Does.Page);
        }

        /// <summary>The contact that the upper screen is about: corners around it, or an arrow at the edge to one that's further out, with its name and how far off.</summary>
        private static void Looked(Painter p, float width, Field field, TacView view, Mark mark, float x, float y, MapLabels labels, List<Zone> zones)
        {
            float floor = p.Height - Foot;
            if (x >= 0f && x <= width && y >= Head && y <= floor)
            {
                foreach ((float line, Ink with) in new[] { (7f, Look.Back), (3.4f, mark.Remembered ? Look.Yellow : Look.Green) })
                    Pages.Brackets(p, x - 25f, y - 25f, 50f, 50f, 12f, line, with);
                return;
            }
            const float high = 34f, edge = 26f;
            string text = (mark.Code ?? "") + "  " + (mark.Remembered ? "LAST " : "") + view.Far.Told;
            float wide = Art.Now.Letters.Measure(text, Small) + 18f, across = x - field.X, down = y - field.Y, away = (float)Math.Sqrt(across * across + down * down);
            float reach = Math.Min(across == 0f ? float.MaxValue : (across > 0f ? width - edge - field.X : edge - field.X) / across, down == 0f ? float.MaxValue : (down > 0f ? floor - edge - field.Y : Head + edge - field.Y) / down);
            float tipX = field.X + across * reach, tipY = field.Y + down * reach;
            across /= away;
            down /= away;
            p.Shape(Look.Yellow, tipX + across * 12f, tipY + down * 12f, tipX - across * 10f - down * 12f, tipY - down * 10f + across * 12f, tipX - across * 10f + down * 12f, tipY - down * 10f - across * 12f);
            float left = Math.Max(8f, Math.Min(width - wide - 8f, tipX - across * 30f - (across > 0f ? wide : 0f))), top = Math.Max(Head + 6f, Math.Min(floor - high - 6f, tipY - down * 36f - high / 2f));
            if (!(left >= 0f && top >= 0f))
                return;
            p.Fill(left, top, wide, high, Look.Back);
            Look.Frame(p, left, top, wide, high, 2f, Look.Yellow);
            p.Text(text, left + wide / 2f, top + high / 2f, Small, Look.Yellow, Align.Middle);
            labels.Keep(new Patch(left, top, wide, high));
            zones.Add(new Zone(Act.None, left, top, wide, high, mark.Id));
        }

        /// <summary>The contacts by their short names, in dark boxes with a line to the symbol, and with J and the letter of whoever has it in front. A click on one is a click on its contact.</summary>
        private static void Names(Painter p, MapLabels labels, uint focus, List<Zone> zones)
        {
            foreach ((string text, float x, float y, Patch at) in labels.Rings)
            {
                p.Fill(at.X, at.Y, at.Wide, at.High, Look.Shade);
                p.Text(text, x, y, Small, Look.White, Align.Middle);
            }
            // All lines first, so none of them goes over a name.
            foreach (MapLabel label in labels.Names)
                if (label.Lead.Any)
                    p.Line(label.Lead.X0, label.Lead.Y0, label.Lead.X1, label.Lead.Y1, 1.8f, label.Mark.Id == focus ? Look.Green : Look.Soft);
            foreach (MapLabel label in labels.Names)
            {
                bool looked = label.Mark.Id == focus;
                Patch at = label.At;
                float left = at.X, middle = at.Y + at.High / 2f;
                p.Fill(at.X, at.Y, at.Wide, at.High, Look.Shade);
                // Whoever else has it, by the first letter of their seat.
                if (label.Others)
                {
                    p.Fill(left, at.Y, MapLabels.Chip, at.High, Look.Back);
                    Look.Frame(p, left, at.Y, MapLabels.Chip, at.High, 2f, Look.Crew);
                    p.Text(label.Mark.By!.Substring(0, 1), left + MapLabels.Chip / 2f, middle, Small, Look.Crew, Align.Middle);
                    left += MapLabels.Chip + MapLabels.Gap;
                }
                if (label.Jammed)
                {
                    p.Fill(left, at.Y, MapLabels.Chip, at.High, Look.Green);
                    p.Text("J", left + MapLabels.Chip / 2f, middle, Small, Look.Back, Align.Middle);
                    left += MapLabels.Chip + MapLabels.Gap;
                }
                if (label.Name.Length > 0)
                {
                    float wide = at.X + at.Wide - left;
                    Ink ink = label.Mark.Remembered ? Look.Yellow : looked ? Look.Green : Look.White;
                    if (looked)
                        p.Fill(left, at.Y, wide, at.High, ink);
                    p.Text(label.Name, left + wide / 2f, middle, Small, looked ? Look.Back : ink, Align.Middle);
                }
                zones.Add(new Zone(Act.None, at.X, at.Y, at.Wide, at.High, label.Mark.Id));
            }
        }

        /// <param name="low">From there down it's yellow.</param>
        private static void Gauge(Painter p, string name, float share, float x, float y, float low, float room)
        {
            bool known = share >= 0f && share < 1000f;
            p.Text(name + " " + (known ? $"{Math.Round(share * 100f):0}%" : "--"), x, y, 23f, !known ? Ghost : share < low ? Look.Yellow : Look.Green, Align.Left, room);
        }

        /// <summary>A button of these pages. One that does nothing now is grey and can't be pressed.</summary>
        /// <param name="says">It can be pressed all the same, and then the bottom line says why it does nothing.</param>
        internal static void Button(Painter p, List<Zone> zones, Act act, string text, (float X, float Y, float Wide, float High) box, float size, bool on, Act under, Does does = Does.Act, bool can = true, bool says = false)
        {
            Look.Button(p, text, box, size, does, on, can && act == under, can);
            if (can || says)
                zones.Add(new Zone(act, box.X - 3f, box.Y - 3f, box.Wide + 6f, box.High + 6f));
        }

        public static void Card(Painter p, TrackView v, Notice notice, List<Zone> zones, Act under)
        {
            zones.Clear();
            p.Unclip();
            p.Clear(Look.Back);
            // Drawn for 640 by 410. A lower page has lower buttons, and a higher one more room around the contact.
            float width = p.Width, less = Math.Min(0f, p.Height - 410f), more = Math.Max(0f, p.Height - 410f), low = p.Height - 64f, y = more / 2f;
            Tabs(p, zones, false, v.Jams, under);
            p.Text(v.Total == 0 ? "NONE" : v.Place > 0 ? $"{v.Place} OF {v.Total}" : $"{v.Total} LISTED", width - 20f, 24f, 23f, Look.Green, Align.Right, width - 366f);
            float quarter = (width - 44f) / 4f;
            for (int i = 0; i < 4; i++)
                Button(p, zones, Act.All + i, i == 0 ? "ALL" : Word(Sorts.Short[i]), (13f + i * (quarter + 6f), 57f, quarter, 48f), 23f, v.Filter == Sorts.Short[i], under, Does.Sort);

            bool none = v.State == Focus.None, lost = v.State == Focus.Lost, any = v.Total > 0;
            string name = lost ? "CONTACT GONE" : !none ? v.Name : any ? "NO SELECTION" : None(v.Filter);
            float code = none ? 0f : p.Text(v.Code, width - 19f, y + 136f, 26f, Look.Green, Align.Right, 204f) + 18f;
            p.Text(name, 17f, y + 137f, 31f, none || lost ? Muted : v.Remembered ? Look.Yellow : Look.Red, Align.Left, width - 42f - code);
            // An old place on the map and no place at all have to look different at a glance, not only in their colour.
            p.Text(lost ? "GONE FROM THE MAP" : none ? any ? "NEXT TAKES THE NEAREST" : "ON YOUR MAP" : v.Remembered ? "LAST SEEN HERE" : "TRACKED", 18f, y + 176f, Small, lost || (v.Remembered && !none) ? Look.Yellow : Muted, Align.Left, width - 36f);
            if (!none && !lost && (v.Locked || v.By.Length > 0))
                p.Text(v.Locked && v.By.Length > 0 ? "LOCKED BY YOU + " + v.By.Substring(0, 1) : v.Locked ? "LOCKED BY YOU" : "LOCKED BY " + v.By, width - 18f, y + 176f, Small, v.Locked ? Look.White : Look.Crew, Align.Right, width - 330f);
            p.Fill(15f, y + 197f, width - 30f, 2f, Look.Line);
            p.Text("BRG", 18f, y + 230f, Small, Muted);
            p.Text(none || lost ? "---" : Pages.Compass(v.Bearing) + "\u00B0", 88f, y + 230f, 33f, none || lost ? Ghost : Look.Green);
            p.Text("RNG", width * 0.472f, y + 230f, Small, Muted);
            p.Text(none || lost ? "---" : v.Far.Told, width - 20f, y + 230f, 33f, none || lost ? Ghost : Look.Green, Align.Right, width * 0.528f - 110f);

            float centre = width * 0.328f, side = (width - 50f - centre) / 2f, top = 265f + more, tall = 68f + less;
            Button(p, zones, Act.Previous, "PREV", (13f, top, side, tall), 28f, false, under, Does.Act, any);
            Button(p, zones, Act.Lock, v.Locked ? "UNLOCK" : "LOCK", (25f + side, top, centre, tall), 28f, false, under, Does.Act, v.State == Focus.On);
            Button(p, zones, Act.Next, "NEXT", (37f + side + centre, top, side, tall), 28f, false, under, Does.Act, any);

            Bottom(p, "JAMMER", v.Jammer, v.Mine, v.Lesson, notice);
        }

        /// <summary>The names of the upper screen's two pages, at its top. The open one is lit, and the other is a button. JAM also says when the switch is on.</summary>
        private static void Tabs(Painter p, List<Zone> zones, bool jam, bool on, Act under)
        {
            p.Fill(0f, 0f, p.Width, 48f, Look.Back);
            p.Fill(0f, 48f, p.Width, 1f, Look.Line);
            Tabs(p, zones, 48f, ("TRACK", 134f, !jam, Act.Track), (on ? "JAM ON" : "JAM", on ? 288f : 232f, jam, Act.JamPage), on ? Look.Yellow : Look.Grey, under);
        }

        /// <summary>Two pages of one screen, by name, as the game's weapon screen has its tabs: the open one is green, and the other grey.</summary>
        /// <param name="second">What the second one is filled with while it isn't open.</param>
        /// <returns>Where they end.</returns>
        private static float Tabs(Painter p, List<Zone> zones, float high, (string Name, float To, bool Open, Act Act) one, (string Name, float To, bool Open, Act Act) other, Ink second, Act under)
        {
            foreach ((string name, float from, float to, bool open, Act act, Ink closed) in new[] { (one.Name, 10f, one.To, one.Open, one.Act, Look.Grey), (other.Name, one.To + 6f, other.To, other.Open, other.Act, second) })
            {
                bool over = !open && under == act;
                p.Fill(from, 8f, to - from, high - 16f, open ? Look.Green : over ? Look.White : closed);
                p.Text(name, (from + to) / 2f, high / 2f, 23f, Look.Back, Align.Middle, to - from - 10f);
                if (!open)
                    zones.Add(new Zone(act, from - 6f, 0f, to - from + 9f, high + 3f));
            }
            return other.To;
        }

        /// <summary>The jammer: what the mode is, what each pod is on, and the switch.</summary>
        public static void Jam(Painter p, JamView v, Notice notice, List<Zone> zones, Act under)
        {
            zones.Clear();
            p.Unclip();
            p.Clear(Look.Back);
            float width = p.Width, less = Math.Min(0f, p.Height - 410f), more = Math.Max(0f, p.Height - 410f), y = more / 2f;
            Tabs(p, zones, true, v.On, under);
            bool known = v.Charge >= 0f && v.Charge < 1000f, can = v.Not.Length == 0;
            p.Text("CAP " + (known ? $"{Math.Round(v.Charge * 100f):0}%" : "--"), width - 20f, 24f, 23f, !known ? Ghost : v.Charge < 0.25f ? Look.Yellow : Look.Green, Align.Right, width - 366f);
            float third = (width - 42f) / 3f;
            for (int i = 0; i < 3; i++)
                Button(p, zones, Act.JamOne + i, JamWords.Of((JamMode)i), (13f + i * (third + 8f), 57f, third, 48f), 24f, can && (int)v.Mode == i, under, Does.Sort, can && (v.Auto || i != (int)JamMode.Auto), can);

            if (!can)
            {
                p.Text(v.Not, width / 2f, y + 166f, 26f, Look.Yellow, Align.Middle, width - 40f);
                p.Text(v.Instead, width / 2f, y + 208f, Small, Muted, Align.Middle, width - 40f);
            }
            else
            {
                p.Text(v.About, 18f, y + 131f, Small, Look.Green, Align.Left, width - 36f);
                p.Fill(15f, y + 150f, width - 30f, 2f, Look.Line);
                for (int i = 0; i < v.Pods.Length && i < 2; i++)
                {
                    PodRow pod = v.Pods[i];
                    float line = y + 178f + i * 42f;
                    string state = pod.State == PodState.Jamming ? "JAMMING" : pod.State == PodState.Asked ? "NOT YET" : pod.State == PodState.Ready ? "READY" : "";
                    float told = state.Length == 0 ? 0f : p.Text(state, width - 18f, line, 23f, pod.State == PodState.Jamming ? Look.Green : pod.State == PodState.Asked ? Look.Yellow : Muted, Align.Right, 170f) + 22f;
                    p.Text("POD " + (i + 1), 18f, line, Small, Muted);
                    if (pod.State == PodState.Idle)
                    {
                        p.Text("NO TARGET", 122f, line, 23f, Ghost, Align.Left, width - 140f);
                        continue;
                    }
                    float far = p.Text(pod.Far, width - 18f - told, line, 24f, Look.White, Align.Right, 150f);
                    p.Text(pod.Target, 122f, line, 25f, Look.Red, Align.Left, width - 18f - told - far - 20f - 122f);
                }
            }

            float left = width * 0.32f, top = 265f + more, tall = 68f + less;
            Button(p, zones, Act.Missile, "MISSILE", (13f, top, left, tall), 26f, false, under, Does.Act, v.Missile && v.Auto, v.Missile);
            // It can always be switched off.
            Button(p, zones, Act.JamSwitch, v.On ? "STOP JAMMING" : "START JAMMING", (25f + left, top, width - 38f - left, tall), 28f, v.On, under, Does.Act, can || v.On);
            Bottom(p, v.Mine ? "TRIGGER" : "JAMMER", !v.Mine ? v.Jammer : v.Trigger ? "JAMMER" : "OTHER WEAPON", v.Mine && v.Trigger, v.Lesson, notice);
        }

        /// <summary>The line at the bottom of both. A missile on its way comes before everything else down here, but for a word on what the player has just done.</summary>
        private static void Bottom(Painter p, string what, string how, bool good, string teach, Notice notice)
        {
            float width = p.Width, low = p.Height - 64f;
            p.Fill(0f, low, width, 64f, notice.Any && notice.Threat ? Alarm : Look.Back);
            p.Fill(0f, low, width, 1f, Look.Line);
            if (!notice.Any)
            {
                float lesson = teach.Length > 0 ? p.Text(teach, width - 18f, low + 32f, Small, Look.White, Align.Right, 270f) : 0f;
                float at = 16f + p.Text(what, 16f, low + 32f, Small, Muted) + 18f;
                p.Text(how, at, low + 32f, Small, good ? Look.Green : Look.White, Align.Left, width - 18f - lesson - 24f - at);
                return;
            }
            if (!notice.Threat)
                p.Fill(0f, low, width, 3f, Look.Yellow);
            float hint = string.IsNullOrEmpty(notice.Hint) ? 0f : p.Text(notice.Hint, width - 18f, low + 32f, Small, Look.White, Align.Right, 262f) + 20f;
            p.Text(notice.Text, 16f, low + 32f, 24f, notice.Threat ? Look.White : Look.Yellow, Align.Left, width - 34f - hint);
        }

        /// <summary>What the right end of the bottom line tells the player: one key after the other, until each has been used.</summary>
        /// <param name="mouse">They have the mouse now.</param>
        /// <param name="used">The mouse, the keys that step, the one that locks, and the one for the filter.</param>
        /// <param name="list">The key for the list, until it has been used.</param>
        public static string Lesson(bool mouse, bool[] used, string point, string previous, string next, string locks, string filter, string list = "")
        {
            string steps = previous == "LEFT ARROW" && next == "RIGHT ARROW" ? "ARROWS" : previous.Length > 0 && next.Length > 0 ? Short(previous) + (previous.Length == 1 && !char.IsLetterOrDigit(previous[0]) ? " " : "/") + Short(next) : "";
            return Teach(mouse, point, (point, "MOUSE", used[0]), (steps, "STEP", used[1]), (locks, "LOCK", used[2]), (list, "LIST", false), (filter, "FILTER", used[3]));
        }

        /// <summary>The same on the jammer's page.</summary>
        /// <param name="used">The mouse, the switch and the key for the modes.</param>
        public static string JamLesson(bool mouse, bool[] used, string point, string jam, string mode) =>
            Teach(mouse, point, (jam, "ON/OFF", used[1]), (mode, "MODE", used[2]), (point, "MOUSE", used[0]));

        /// <summary>With the mouse out, only how to put it away: the key doesn't have to be held any more.</summary>
        private static string Teach(bool mouse, string point, params (string Key, string Does, bool Used)[] all)
        {
            if (mouse)
                return point.Length > 0 ? Short(point) + "  MOUSE OFF" : "MOUSE ON";
            foreach ((string key, string does, bool used) in all)
                if (!used && key.Length > 0)
                    return Short(key) + "  " + does;
            return "";
        }

        private static string Short(string key) => key.StartsWith("LEFT ", StringComparison.Ordinal) ? "L" + key.Substring(4) : key.StartsWith("RIGHT ", StringComparison.Ordinal) ? "R" + key.Substring(5) : key;

        /// <summary>Both pages, when there's nothing to fill them with.</summary>
        public static void Nothing(Painter p, string why)
        {
            p.Unclip();
            p.Clear(Look.Back);
            p.Text(why, p.Width / 2f, p.Height / 2f, 24f, Look.Yellow, Align.Middle, p.Width - 40f);
        }

        /// <summary>Only the tab, to come back to these pages.</summary>
        public static void Back(Painter p, List<Zone> zones, Act under)
        {
            zones.Clear();
            p.Unclip();
            p.Clear(Look.Back);
            Look.Button(p, "TAC", Tab, Small, Does.Page, false, under == Act.Tac);
            zones.Add(new Zone(Act.Tac, Tab.X, Tab.Y, Tab.Wide, Tab.High));
        }
    }
}
