using System;
using System.Collections.Generic;
using System.Globalization;
using RadarsLayer;

namespace CrewStations
{
    /// <summary>What a press on the glass does.</summary>
    /// <remarks>From ZoomOut on they are the specialist's in the Medusa, and never told to another PC.</remarks>
    internal enum Act { None, Radars, Recentre, Nose, Target, NextSheet, ZoomOut, ZoomIn, Native, Tac, All, Radar, Air, Surface, Previous, Next, Lock, Track, JamPage, JamOne, JamSplit, JamAuto, JamSwitch, Missile, NextSort, Tactical, Targets, SortAll, SortRadar, SortAir, SortMissile, SortGround, SortShip, SortBuilding, SortLocked, PageUp, PageDown, UnlockAll }

    /// <summary>A part of the glass that can be pressed.</summary>
    internal readonly struct Zone
    {
        public readonly Act Act;
        public readonly float X, Y, Width, Height;

        /// <summary>For a contact's name on the specialist's map or its row in the list, whose it is. It isn't a button, so it has no act, but for the box in a row that locks it.</summary>
        public readonly uint Contact;

        public Zone(Act act, float x, float y, float width, float height, uint contact = 0) { Act = act; X = x; Y = y; Width = width; Height = height; Contact = contact; }

        public bool Has(float x, float y) => x >= X && y >= Y && x < X + Width && y < Y + Height;
    }

    /// <summary>Where a page has its map: the middle, and how far out the outer ring is. In pixels.</summary>
    internal readonly struct Field
    {
        public readonly float X, Y, Ring;

        public Field(float x, float y, float ring) { X = x; Y = y; Ring = ring; }

        /// <param name="metres">Across the outer ring.</param>
        public float PixelsPerMetre(float metres) => 2f * Ring / metres;
    }

    /// <summary>A map symbol's shape, cut once from the game's own picture of it, with room for a dark edge.</summary>
    internal sealed class Symbol
    {
        public readonly int Size;
        public readonly byte[] Shape, Edge;

        /// <param name="shape">Square, rows from the top, with at least two empty pixels all around.</param>
        public Symbol(byte[] shape, int size)
        {
            Shape = shape;
            Size = size;
            Edge = new byte[shape.Length];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int most = 0;
                    for (int row = Math.Max(0, y - 2); row <= Math.Min(size - 1, y + 2); row++)
                        for (int column = Math.Max(0, x - 2); column <= Math.Min(size - 1, x + 2); column++)
                            if ((row - y) * (row - y) + (column - x) * (column - x) <= 5)
                                most = Math.Max(most, shape[row * size + column]);
                    Edge[y * size + x] = (byte)most;
                }
        }

        /// <summary>
        /// The game tints its symbols, so what is light and solid in the picture is the shape. That also leaves out the
        /// black square some of them stand on.
        /// </summary>
        /// <param name="rgba">The symbol stretched over a square, bottom row first.</param>
        /// <param name="wide">Its real proportions.</param>
        /// <returns>Null for an empty picture.</returns>
        public static Symbol? Cut(byte[] rgba, int side, float wide, float high, int size)
        {
            const int margin = 4;
            var light = new float[side * side];
            float most = 0f;
            for (int i = 0; i < light.Length; i++)
                most = Math.Max(most, light[i] = Math.Max(rgba[i * 4], Math.Max(rgba[i * 4 + 1], rgba[i * 4 + 2])) * rgba[i * 4 + 3] / 255f);
            if (most < 8f || wide <= 0f || high <= 0f)
                return null;
            float scale = (size - 2 * margin) / Math.Max(wide, high), across = wide * scale / side, down = high * scale / side;
            float left = (size - wide * scale) / 2f, top = (size - high * scale) / 2f;
            var shape = new byte[size * size];
            for (int y = margin; y < size - margin; y++)
                for (int x = margin; x < size - margin; x++)
                {
                    float u0 = (x - left) / across, u1 = (x + 1 - left) / across, v0 = (y - top) / down, v1 = (y + 1 - top) / down, sum = 0f;
                    for (int v = Math.Max(0, (int)Math.Floor(v0)); v < Math.Min(side, v1); v++)
                        for (int u = Math.Max(0, (int)Math.Floor(u0)); u < Math.Min(side, u1); u++)
                            sum += light[(side - 1 - v) * side + u] * (Math.Min(u + 1, u1) - Math.Max(u, u0)) * (Math.Min(v + 1, v1) - Math.Max(v, v0));
                    shape[y * size + x] = (byte)Math.Min(255f, sum / ((u1 - u0) * (v1 - v0)) * 255f / most + 0.5f);
                }
            return new Symbol(shape, size);
        }
    }

    /// <summary>What a missile on the map means to this aircraft.</summary>
    internal enum Danger
    {
        None,

        /// <summary>A hostile missile that the player's side sees now.</summary>
        Seen,

        /// <summary>The aircraft's own missile warning has it.</summary>
        Incoming,
    }

    /// <summary>One symbol on the crew member's own map, where that map draws it.</summary>
    internal struct Mark
    {
        public uint Id;
        public float East, North;
        public Symbol? Symbol;
        public Ink Ink;

        /// <summary>Solid is seen now, dashed is the last known place. Only says the type has a radar, never that it's on.</summary>
        public Ring Ring;

        /// <summary>Not seen now: this is where it was.</summary>
        public bool Remembered;

        /// <summary>Degrees clockwise, as the map has it.</summary>
        public float Turn;

        /// <summary>One of the targets of whoever sits at the display.</summary>
        public bool Locked;

        public bool Offered;

        public Danger Danger;

        // The rest is only filled in for the specialist's map.

        /// <summary>What the map calls it, and that in short with its number.</summary>
        public string? Name, Code;

        public bool Hostile;

        /// <summary>Of a type that this player's own map names, and that has a radar. It never says that it's on.</summary>
        public bool HasRadar;

        public Kind Kind;

        /// <summary>The seat of whoever else aboard has it locked, the first of them in the order, or nothing.</summary>
        public string? By;

        /// <summary>Where it comes among everything that's locked aboard, from 1, or 0.</summary>
        public int Place;

        public bool Others => !string.IsNullOrEmpty(By);

        public Blip Told => new Blip(Id, Hostile, Kind, HasRadar, East, North, Locked || Others, Place);
    }

    internal sealed class MapView
    {
        /// <summary>Metres across the outer ring, and as long as the ruler is.</summary>
        public float Metres, Ruler;

        public float East, North;
        public float OwnEast, OwnNorth, Heading;
        public bool Radars, Follow;

        /// <summary>There's a button on the map that leads to the list of targets.</summary>
        public bool List;

        /// <summary>The same two in the player's own units.</summary>
        public Reading Range, RulerRange;

        /// <summary>The picked contact in words, or nothing.</summary>
        public string Contact = "";

        /// <summary>How far off the picked contact is drawn.</summary>
        public Reading Far;

        public uint Picked;
        public readonly List<Mark> Marks = new List<Mark>();
    }

    internal struct CameraView
    {
        public Feeds Feed, Allowed;

        /// <summary>Whose targets are in the picture, by their seat. Nothing for someone who is alone aboard.</summary>
        public string Whose;

        public int Zoom;
        public float Yaw, Pitch;

        /// <summary>A picture has arrived. Until then the page stays black.</summary>
        public bool Live;

        /// <summary>How much stays black at each side, for a picture of another shape than the glass.</summary>
        public float Bar;

        /// <summary>For someone who looks across at a picture their own PC doesn't have: why not, and instead what's in it and how far off.</summary>
        public string Why, Name;
        public Reading Far;
    }

    /// <summary>A value as the game words it for this player, such as "912km/h", and the number in it.</summary>
    internal readonly struct Reading
    {
        /// <summary>Capitals. Never null when made by <see cref="Of"/>.</summary>
        public readonly string Number, Unit;

        /// <summary>Not a number when the game gave none.</summary>
        public readonly float Value;

        private Reading(string number, string unit, float value) { Number = number; Unit = unit; Value = value; }

        public static Reading Of(string? told)
        {
            string text = Letters.Plain(told, "-");
            int end = 0;
            while (end < text.Length && (char.IsDigit(text[end]) || text[end] == '.' || text[end] == ',' || text[end] == '-' || text[end] == '+' || (text[end] == ' ' && end + 1 < text.Length && char.IsDigit(text[end + 1]))))
                end++;
            if (end == 0)
                return new Reading(text, "", float.NaN);
            string number = text.Substring(0, end).Trim(), plain = number.Replace(" ", "");
            // Whichever comes last is the decimal sign, unless it's the only one and three digits follow: then it only parts the thousands.
            int last = Math.Max(plain.LastIndexOf('.'), plain.LastIndexOf(','));
            bool decimals = last >= 0 && (plain.Length - last != 4 || plain.IndexOfAny(new[] { '.', ',' }) != last);
            string whole = (decimals ? plain.Substring(0, last) : plain).Replace(".", "").Replace(",", ""), rest = decimals ? "." + plain.Substring(last + 1) : "";
            return new Reading(number, text.Substring(end).Trim(), float.TryParse(whole + rest, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ? value : float.NaN);
        }

        /// <summary>For a display, written as the game writes it, such as 4.7km, without a decimal that says nothing.</summary>
        public string Told
        {
            get
            {
                if (string.IsNullOrEmpty(Number))
                    return "";
                string number = Number.EndsWith(".0", StringComparison.Ordinal) || Number.EndsWith(",0", StringComparison.Ordinal) ? Number.Substring(0, Number.Length - 2) : Number;
                return number + Unit.ToLowerInvariant();
            }
        }
    }

    internal struct FlightView
    {
        /// <summary>Degrees: up, right wing down, and clockwise from north.</summary>
        public float Pitch, Roll, Heading;

        public Reading Speed, Altitude;

        /// <summary>Who is flying.</summary>
        public string Pilot;
    }

    /// <summary>One system or weapon of the aircraft: who runs it, and who asks for it or nobody.</summary>
    internal struct SystemRow
    {
        public string Name, Operator, Asked;

        /// <summary>
        /// Each kind of weapon once: racks of the same one that the same person runs are counted together. Racks that
        /// different people run or ask for stay apart, because that's what the list is for.
        /// </summary>
        public static List<SystemRow> Merged(List<SystemRow> rows)
        {
            var made = new List<SystemRow>();
            foreach (SystemRow row in rows)
            {
                (string kind, int count) = Counted(row.Name);
                int same = made.FindIndex(other => Counted(other.Name) is var (its, number) && its == kind && number >= 0 == count >= 0 && other.Operator == row.Operator && (other.Asked ?? "") == (row.Asked ?? ""));
                if (same < 0)
                    made.Add(row);
                else if (count >= 0)
                    made[same] = new SystemRow { Name = $"{kind} X{Counted(made[same].Name).Count + count}", Operator = row.Operator, Asked = row.Asked };
            }
            return made;
        }

        /// <summary>The crew system writes "Name x4". Without a number at the end it's -1.</summary>
        private static (string Kind, int Count) Counted(string name)
        {
            int at = name.LastIndexOf(" X", StringComparison.Ordinal);
            return at > 0 && int.TryParse(name.Substring(at + 2), NumberStyles.None, CultureInfo.InvariantCulture, out int count) && count < 100000 ? (name.Substring(0, at), count) : (name, -1);
        }
    }

    /// <summary>A line at the bottom of any page, such as a target someone offers.</summary>
    internal readonly struct Notice
    {
        public readonly string Text, Hint;

        /// <summary>The art team's own warning at the right end of the line. Why it's there goes to the left end, if there's anything to say.</summary>
        public readonly bool NoFeed;

        /// <summary>A missile on its way, and not only a word on what was pressed. The specialist's page shows it as an alarm.</summary>
        public readonly bool Threat;

        public Notice(string text, string hint = "", bool noFeed = false, bool threat = false) { Text = text; Hint = hint; NoFeed = noFeed; Threat = threat; }

        public static Notice Lost => new Notice("NO FEED", "", true);

        /// <summary>
        /// The bottom line of the specialist's pages. A missile on its way always comes first, whatever page or mode is on. A word
        /// on what the player has just done takes the place of the hint beside it, or the whole line when there's no missile.
        /// </summary>
        public static Notice First(string missile, string hint, string cue, string cueHint) =>
            missile.Length > 0 ? new Notice(missile, cue.Length > 0 ? cue : hint, threat: true) : cue.Length > 0 ? new Notice(cue, cueHint) : default;

        /// <summary>The same with a reason.</summary>
        public static Notice LostBecause(string why) => new Notice("NO FEED", why, true);

        public bool Any => !string.IsNullOrEmpty(Text);
    }

    /// <summary>
    /// The pages of a crew seat's display, drawn from plain values in the look of the game's own cockpit screens. The map's ground
    /// and the camera's picture go underneath and are added by the graphics card, so those pages stay see-through where they belong.
    /// </summary>
    internal static class Pages
    {
        // The shape of the glass, 389 by 228 mm, and what the frames leave free.
        public const int Width = 640, Height = 376, Head = 34, Foot = 38, Body = Height - Head - Foot;

        /// <summary>The middle of the map and its outer ring, in pixels.</summary>
        public const float MapX = 320f, MapY = 192f, MapRing = 125f;

        public static readonly Field MapField = new Field(MapX, MapY, MapRing);

        /// <summary>Where the head of a page has the aircraft and the seat.</summary>
        public const float WhoseLeft = 78f, WhoseTop = 4f, WhoseWide = 240f, WhoseHigh = 25f;

        /// <summary>Writes the aircraft and the seat. A page has the Alkyon's until it's told another one.</summary>
        public static void Whose(Painter p, string title)
        {
            p.Fill(WhoseLeft, WhoseTop, WhoseWide, WhoseHigh, Look.Back);
            p.Text(title, WhoseLeft + 6f, 17f, 16f, Look.Soft, Align.Left, WhoseWide - 12f);
        }

        /// <summary>Where the warning about a lost picture begins on the bottom line.</summary>
        public const int NoFeedX = 381;

        /// <summary>The list of systems: how many fit, and how high each is.</summary>
        public const int Rows = 8, RowHigh = 32, RowTop = 78;

        /// <summary>The middle of the bottom line's letters, and of the page between the two lines.</summary>
        private const float Floor = 357f, Middle = Head + Body / 2f;

        /// <summary>What the pages call the game's colours: the one of everything that's as it should be, of marks, of what isn't as it should be, of second words, and of lines.</summary>
        public static readonly Ink Green = Look.Green, Pale = Look.White, Amber = Look.Yellow, Dim = Look.Soft, Line = Look.Line, Back = Look.Back;

        /// <summary>What stands on the map, as left, top, width and height.</summary>
        internal static readonly (float X, float Y, float Wide, float High) HeadingBox = (11f, 46f, 78f, 38f), NorthBox = (298f, 39f, 44f, 23f), RulerBox = (12f, 293f, 160f, 34f),
            RadarsBox = (528f, 46f, 101f, 38f), RecentreBox = (528f, 293f, 101f, 34f), ListBox = (528f, 93f, 101f, 36f);

        /// <param name="metres">Across the outer ring.</param>
        public static float PixelsPerMetre(float metres) => 2f * MapRing / metres;

        /// <summary>How many pages a list this long takes.</summary>
        public static int Sheets(int rows) => Math.Max(1, (rows + Rows - 1) / Rows);

        public static void Map(Painter p, MapView v, Notice notice, List<Zone> zones, Act under)
        {
            Shell(p, "MAP", true);
            zones.Clear();
            float scale = PixelsPerMetre(v.Metres);
            float X(float east) => MapX + (east - v.East) * scale;
            float Y(float north) => MapY - (north - v.North) * scale;
            p.Clip(0, Head, Width, Body);

            float ownX = X(v.OwnEast), ownY = Y(v.OwnNorth);
            // As the game's own radar page has it: thin rings and a cross.
            p.Ring(ownX, ownY, MapRing, 1.5f, Dim);
            p.Ring(ownX, ownY, MapRing / 2f, 1.5f, Line);
            for (int degrees = 0; degrees < 360; degrees += 90)
                Tick(p, ownX, ownY, 24f, MapRing, degrees, 1.2f, Line);

            int picked = v.Picked == 0 ? -1 : v.Marks.FindIndex(mark => mark.Id == v.Picked);
            if (picked >= 0)
                p.Dashed(ownX, ownY, X(v.Marks[picked].East), Y(v.Marks[picked].North), 1.6f, v.Marks[picked].Remembered ? Amber : Pale, 8f, 6f);
            foreach (Mark mark in v.Marks)
            {
                float x = X(mark.East), y = Y(mark.North);
                if (mark.Danger == Danger.Incoming)
                    Coming(p, x, y, ownX, ownY, mark);
                if (x < -40f || y < -40f || x > Width + 40f || y > Height + 40f)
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
                if (v.Radars && mark.Ring != Ring.None)
                    p.Ring(x, y, 29f, 2f, Amber, mark.Ring == Ring.Dashed ? 9 : mark.Ring == Ring.Neutral ? 24 : 0, mark.Ring == Ring.Neutral ? 0.35f : 0.6f);
                if (mark.Locked)
                    Look.Target(p, x, y, 18f);
                // As the brackets on the HUD: somebody else aboard has it.
                if (mark.Others)
                    Brackets(p, x - 23f, y - 23f, 46f, 46f, 10f, 2.6f, Look.Crew);
                if (mark.Offered)
                    Brackets(p, x - 25f, y - 25f, 50f, 50f, 10f, 2.4f, Amber);
            }
            p.Turned(Art.Now.OwnAircraft, ownX, ownY, v.Heading);
            if (picked >= 0)
                Picked(p, v, X(v.Marks[picked].East), Y(v.Marks[picked].North), v.Marks[picked].Remembered);
            // Over the aircraft's own mark, because the last kilometres are only a few pixels.
            foreach (Mark mark in v.Marks)
            {
                if (mark.Danger == Danger.None)
                    continue;
                float[] diamond = Diamond(X(mark.East), Y(mark.North), 19f);
                p.Path(6f, Back, diamond);
                p.Path(mark.Danger == Danger.Incoming ? 3.4f : 2f, new Ink(mark.Ink.R, mark.Ink.G, mark.Ink.B), diamond);
            }

            if (v.Follow)
                Look.Tag(p, "N", MapX, 51f, 15f, Pale, Align.Middle);
            Look.Tag(p, Compass(v.Heading) + "\u00B0", HeadingBox.X, 62f, 20f, Green);
            // The ruler is part of the picture, as lines are on the game's map, and stands on nothing.
            float end = 24f + v.Ruler * scale;
            foreach ((float more, Ink ink) in new[] { (1.5f, new Ink(0, 0, 0, 170)), (0f, Pale) })
            {
                p.Fill(24f - more, 316f - more, end - 24f + 2f * more, 2f + 2f * more, ink);
                p.Fill(23f - more, 308f - more, 2f + 2f * more, 10f + 2f * more, ink);
                p.Fill(end - 1f - more, 308f - more, 2f + 2f * more, 10f + 2f * more, ink);
            }
            Look.Tag(p, v.RulerRange.Told, end + 8f, 312f, 15f, Pale, Align.Left, 84f);
            Button(p, zones, Act.Radars, "RDR", RadarsBox, v.Radars, under);
            if (v.List)
                Button(p, zones, Act.Targets, "TGT", ListBox, false, under);
            if (!v.Follow)
                Button(p, zones, Act.Recentre, "CNTR", RecentreBox, false, under);
            p.Unclip();

            Header(p, "RNG " + v.Range.Told);
            p.Text("SEL", 15f, Floor, 16f, Dim);
            p.Text(Or(v.Contact), 66f, Floor, 17f, Green, Align.Left, 330f);
            Right(p, v.Follow ? "NORTH UP" : "MOVED");
            Tell(p, notice);
        }

        /// <summary>
        /// A line from an incoming missile to the aircraft, broken when the missile isn't seen now. It also tells the direction
        /// of one that's off the page.
        /// </summary>
        internal static void Coming(Painter p, float x, float y, float ownX, float ownY, Mark mark)
        {
            float across = ownX - x, down = ownY - y, away = (float)Math.Sqrt(across * across + down * down);
            if (!(away > 50f) || away > 1e6f)
                return;
            float fromX = x + across / away * 21f, fromY = y + down / away * 21f, toX = ownX - across / away * 26f, toY = ownY - down / away * 26f;
            var warning = new Ink(mark.Ink.R, mark.Ink.G, mark.Ink.B);
            foreach ((float line, Ink ink) in new[] { (5f, Back), (2.4f, warning) })
                if (mark.Remembered)
                    p.Dashed(fromX, fromY, toX, toY, line, ink, 6f, 7f);
                else
                    p.Line(fromX, fromY, toX, toY, line, ink);
        }

        internal static float[] Diamond(float x, float y, float reach) => new[] { x, y - reach, x + reach, y, x, y + reach, x - reach, y, x, y - reach };

        /// <summary>The contact picked on this display: where it is, or in which direction when it's off the page, and how far.</summary>
        private static void Picked(Painter p, MapView v, float x, float y, bool remembered)
        {
            string far = (remembered ? "LAST " : "") + v.Far.Told;
            Ink ink = remembered ? Amber : Pale;
            if (x >= 0f && x < Width && y >= Head && y < Height - Foot)
            {
                // Whoever has it locked sees the square already. This says that it's the one the display is about.
                Brackets(p, x - 23f, y - 23f, 46f, 46f, 9f, 1.8f, ink);
                Label(p, far, x, y, 28f, v, ink);
                return;
            }
            // From the middle of the map towards it, as far as the page goes and no box stands.
            float across = x - MapX, down = y - MapY, away = (float)Math.Sqrt(across * across + down * down);
            float reach = Math.Min(across == 0f ? float.MaxValue : (across > 0f ? 306f : -306f) / across, down == 0f ? float.MaxValue : (down > 0f ? Height - Foot - 14f - MapY : Head + 14f - MapY) / down) * away;
            across /= away;
            down /= away;
            while (reach > MapRing && Covered(MapX + across * reach - 14f, MapY + down * reach - 14f, 28f, 28f, v.Follow, v.List))
                reach -= 4f;
            float tipX = MapX + across * (reach + 9f), tipY = MapY + down * (reach + 9f), backX = MapX + across * (reach - 9f), backY = MapY + down * (reach - 9f);
            p.Shape(ink, tipX, tipY, backX - down * 9f, backY + across * 9f, backX + down * 9f, backY - across * 9f);
            Label(p, far, MapX + across * (reach - 12f), MapY + down * (reach - 12f), 14f, v, ink);
        }

        /// <summary>Whether something that stays in its place on the map is in the way, or at one point with no width and height.</summary>
        /// <param name="list">The way to the list of targets is on the map as well.</param>
        internal static bool Covered(float left, float top, float wide, float high, bool follow, bool list = false)
        {
            bool In((float X, float Y, float Wide, float High) box) => left < box.X + box.Wide && left + wide > box.X && top < box.Y + box.High && top + high > box.Y;
            return In(HeadingBox) || In(RulerBox) || In(RadarsBox) || In(follow ? NorthBox : RecentreBox) || (list && In(ListBox));
        }

        /// <summary>A few letters on a dark ground beside a point: above and to the right, or where else there's room.</summary>
        private static void Label(Painter p, string text, float x, float y, float off, MapView v, Ink ink)
        {
            if (text.Length == 0)
                return;
            const float high = 24f;
            float wide = Math.Min(150f, Art.Now.Letters.Measure(text, 16f)) + 12f;
            (float left, float top) = Place(x, y, off, wide, high, v.Follow, v.List);
            p.Fill(left, top, wide, high, Look.Shade);
            p.Text(text, left + wide / 2f, top + high / 2f, 16f, ink, Align.Middle, 150f);
        }

        internal static (float Left, float Top) Place(float x, float y, float off, float wide, float high, bool follow, bool list = false)
        {
            for (int step = 0; step < 16; step++)
            {
                float left = (float)Math.Round((step & 1) == 0 ? x + off : x - off - wide), away = (step >> 2) * 24f, top = (float)Math.Round((step & 2) == 0 ? y - 33f - away : y + 9f + away);
                if (left >= 4f && left + wide <= Width - 4f && top >= Head + 4f && top + high <= Height - Foot - 4f && !Covered(left - 3f, top - 3f, wide + 6f, high + 6f, follow, list))
                    return (left, top);
            }
            return (MapX - wide / 2f, MapY + 30f);
        }

        /// <summary>Over the picture, which fills the glass underneath.</summary>
        public static void Camera(Painter p, CameraView v, Notice notice, List<Zone> zones, Act under)
        {
            Shell(p, "CAM", v.Live);
            zones.Clear();
            if (v.Live && v.Bar > 0f)
            {
                p.Fill(0f, Head, v.Bar, Body, Back);
                p.Fill(Width - v.Bar, Head, v.Bar, Body, Back);
            }
            if (!v.Live && string.IsNullOrEmpty(v.Why))
                p.Text("NO PICTURE YET", MapX, Middle, 18f, Dim, Align.Middle);
            else if (!v.Live)
            {
                p.Text(v.Name ?? "", MapX, 158f, 24f, Green, Align.Middle, 560f);
                p.Text(v.Far.Told, MapX, 194f, 20f, Pale, Align.Middle, 500f);
                p.Text(v.Why, MapX, 244f, 16f, Dim, Align.Middle, 560f);
            }

            bool nose = v.Feed == Feeds.Nose, turned = nose && (Math.Abs(v.Yaw) >= 0.5f || Math.Abs(v.Pitch - CameraMemory.Rest) >= 0.5f);
            if (turned)
                Button(p, zones, Act.Recentre, "CNTR", RecentreBox, false, under);
            Header(p, nose ? $"NOSE X{v.Zoom}" : (string.IsNullOrEmpty(v.Whose) ? "YOUR" : v.Whose) + " TARGET");
            if (v.Allowed == (Feeds.Nose | Feeds.Target))
            {
                Button(p, zones, Act.Nose, "NOSE", (15f, 342f, 100f, 29f), nose, under);
                Button(p, zones, Act.Target, "TARGET", (123f, 342f, 100f, 29f), !nose, under);
            }
            else
                Left(p, "PASSIVE");
            Right(p, nose ? Way(v.Yaw, v.Pitch) : "VIEW ONLY");
            Tell(p, notice);
        }

        /// <summary>Where the gun page has the picture along the barrel: the upper part of the page, right across it.</summary>
        public static readonly (float X, float Y, float Wide, float High) GunPicture = (0f, Head, Width, 176f);

        private static readonly Ink Beyond = new Ink(0x5A, 0x00, 0x00), Hull = new Ink(0x90, 0x90, 0x00);

        /// <summary>
        /// The gun page: the picture along the barrel, and below it the map of where the gun can point, with a cross where it
        /// does and a diamond on the target, and in words whether that one is clear. Without the picture the map is larger.
        /// </summary>
        public static void Gun(Painter p, GunView v, Notice notice)
        {
            bool live = v.Camera && v.Live;
            Shell(p, "CAM", live);
            float top = Head + 1f;
            if (v.Camera)
            {
                top = GunPicture.Y + GunPicture.High;
                if (live)
                    Aim(p, GunPicture.X + GunPicture.Wide / 2f, GunPicture.Y + GunPicture.High / 2f, v.Settled ? Green : Amber);
                else
                {
                    p.Fill(0f, Head + 1f, Width, top - Head - 1f, Back);
                    p.Text("NO PICTURE YET", Width / 2f, GunPicture.Y + GunPicture.High / 2f, 18f, Dim, Align.Middle);
                }
            }
            p.Fill(0f, top, Width, Height - Foot - top, Back);
            if (v.Camera)
                p.Fill(0f, top, Width, 1.5f, Line);

            float wide = v.Camera ? 262f : 384f, high = Height - Foot - top - (v.Camera ? 14f : 24f), text = 14f + wide + 18f, room = Width - text - 14f, y = top + (v.Camera ? 23f : 70f);
            if (v.Box is GunBox box)
                Limits(p, v, box, 14f, top + (v.Camera ? 8f : 12f), wide, high);
            else
                p.Text(string.IsNullOrEmpty(v.Gun) ? "NO GUN" : "MEASURING", 14f + wide / 2f, top + high / 2f + 8f, 16f, Dim, Align.Middle);
            p.Text(Shots.Told(v.Shot), text, y, 27f, v.Shot == Shot.Clear ? Green : v.Shot == Shot.NoTarget ? Dim : Amber, Align.Left, room);
            string why = v.Shot switch
            {
                Shot.NoTarget => "LOCK ONE TO CHECK IT", Shot.Clear => "NOTHING IN THE WAY", Shot.Terrain => "THE GROUND IS IN THE WAY", Shot.TooFar => "BEYOND THE GUN'S RANGE",
                _ => v.Box?.Told(v.TargetTurn, v.TargetTilt) ?? "",
            };
            p.Text(why, text, y + 28f, 15f, Dim, Align.Left, room);
            if (v.Shot != Shot.NoTarget)
            {
                p.Text(v.Target, text, y + 59f, 18f, Look.Red, Align.Left, room);
                p.Text(v.Far.Told + (v.LastSeen ? " LAST SEEN" : ""), text, y + 86f, 18f, v.LastSeen ? Amber : Pale, Align.Left, room);
            }
            Header(p, v.Camera ? $"GUN X{v.Zoom}" : "GUN");
            Left(p, v.Gun);
            Right(p, v.Held ? "YOUR GUN" : "VIEW ONLY");
            Tell(p, notice);
        }

        /// <summary>Where the barrel points in its picture. Not where the shells land.</summary>
        private static void Aim(Painter p, float x, float y, Ink ink)
        {
            foreach (int side in new[] { -1, 1 })
            {
                p.Line(x + side * 9f, y, x + side * 30f, y, 2.4f, ink);
                p.Line(x, y + side * 9f, x, y + side * 24f, 2.4f, ink);
            }
        }

        /// <summary>The map of a gun's limits in its own proportions, as large as fits. Green it can reach, red it can't, and striped is its own aircraft in the way.</summary>
        private static void Limits(Painter p, GunView v, GunBox box, float left, float top, float wide, float high)
        {
            float scale = Math.Min(wide / (box.Right - box.Left), high / (box.High - box.Low));
            int across = (int)((box.Right - box.Left) * scale), down = (int)((box.High - box.Low) * scale), x0 = (int)(left + (wide - across) / 2f), y0 = (int)(top + (high - down) / 2f);
            for (int y = 0; y < down; y++)
                for (int x = 0, from = 0; x < across; x++)
                {
                    if (x + 1 < across && Cell(x + 1, y) == Cell(from, y))
                        continue;
                    p.Fill(x0 + from, y0 + y, x + 1 - from, 1f, Cell(from, y) switch { 0 => Look.Pane, 1 => Beyond, 2 => Hull, _ => Back });
                    from = x + 1;
                }
            // 3 is the gap between two stripes.
            int Cell(int x, int y) => box.At(box.Left + (x + 0.5f) / scale, box.High - (y + 0.5f) / scale) switch { Reach.Free => 0, Reach.Limits => 1, _ => (x + y) % 8 < 4 ? 2 : 3 };
            float AtX(float turn) => x0 + Math.Max(0f, Math.Min(across, (turn - box.Left) * scale));
            float AtY(float tilt) => y0 + Math.Max(0f, Math.Min(down, (box.High - tilt) * scale));

            if (box.Low < 0f && box.High > 0f)
                p.Dashed(x0, AtY(0f), x0 + across, AtY(0f), 1.6f, Dim, 5f, 5f);
            p.Frame(x0 - 2f, y0 - 2f, across + 4f, down + 4f, 2f, Dim);
            foreach ((float turn, float part) in new[] { (v.Nose, 0.16f), (v.RightSide, 0.08f), (v.LeftSide, 0.08f) })
            {
                if (turn < box.Left || turn > box.Right)
                    continue;
                p.Line(AtX(turn), y0, AtX(turn), y0 + down * part, 2.4f, Pale);
                p.Line(AtX(turn), y0 + down * (1f - part), AtX(turn), y0 + down, 2.4f, Pale);
            }
            float gunX = AtX(v.Turn), gunY = AtY(v.Tilt);
            Ink aim = v.Settled ? Green : Amber;
            p.Line(gunX - 10f, gunY, gunX + 10f, gunY, 2.6f, aim);
            p.Line(gunX, gunY - 10f, gunX, gunY + 10f, 2.6f, aim);
            if (v.Shot == Shot.NoTarget)
                return;
            float x1 = AtX(v.TargetTurn), y1 = AtY(v.TargetTilt);
            p.Path(2.6f, v.LastSeen ? Amber : Pale, x1, y1 - 8f, x1 + 8f, y1, x1, y1 + 8f, x1 - 8f, y1, x1, y1 - 8f);
        }

        /// <summary>The attitude ball's middle and size, and how far one degree is on it.</summary>
        internal const float BallX = 320f, BallY = 197f, BallRing = 98f, PerDegree = 3.2f;

        /// <summary>
        /// The flight page, built like the game's own small instrument: the ball with its W, the heading above it, and at either side
        /// a bracket with a pointer. Speed and height run along the brackets, because this page is wide enough for it.
        /// </summary>
        public static void Flight(Painter p, FlightView v, Notice notice)
        {
            const float x = BallX, y = BallY;
            Shell(p, "FLT", false);
            float up = Math.Max(-90f, Math.Min(90f, v.Pitch));
            p.Ball(x, y, BallRing, up * PerDegree, -v.Roll, Look.Sky, Look.Earth);
            float sine = (float)Math.Sin(-v.Roll * Math.PI / 180.0), cosine = (float)Math.Cos(-v.Roll * Math.PI / 180.0);
            // Across and down on the tilted horizon, from the aircraft's own mark.
            float AtX(float across, float down) => x + across * cosine - down * sine;
            float AtY(float across, float down) => y + across * sine + down * cosine;
            for (int degrees = -90; degrees <= 90; degrees += 10)
            {
                float down = (up - degrees) * PerDegree, reach = degrees == 0 ? (float)Math.Sqrt(Math.Max(0f, BallRing * BallRing - down * down)) : 30f;
                if (Math.Abs(down) > BallRing - 16f || (degrees == 0 && Math.Abs(down) >= BallRing))
                    continue;
                foreach (int side in new[] { -1, 1 })
                {
                    float from = degrees == 0 ? 0f : 11f;
                    if (degrees >= 0)
                        p.Line(AtX(side * from, down), AtY(side * from, down), AtX(side * reach, down), AtY(side * reach, down), degrees == 0 ? 2f : 1.8f, Pale);
                    else
                        p.Dashed(AtX(side * from, down), AtY(side * from, down), AtX(side * reach, down), AtY(side * reach, down), 1.8f, Pale, 5f, 4f);
                    if (degrees != 0)
                        p.Text(Math.Abs(degrees).ToString(CultureInfo.InvariantCulture), AtX(side * (reach + 14f), down), AtY(side * (reach + 14f), down), 13f, Pale, Align.Middle);
                }
            }
            p.Ring(x, y, BallRing + 1f, 2f, Dim);
            for (int degrees = -60; degrees <= 60; degrees += degrees < -30 || degrees >= 30 ? 30 : 10)
                Tick(p, x, y, BallRing + 4f, degrees % 30 == 0 ? BallRing + 14f : BallRing + 9f, degrees, 2f, Green);
            // Always towards the sky, so it moves with the horizon.
            double bank = -v.Roll * Math.PI / 180.0;
            float acrossX = (float)Math.Cos(bank), acrossY = (float)Math.Sin(bank), outX = (float)Math.Sin(bank), outY = -(float)Math.Cos(bank);
            p.Shape(Pale, x + outX * (BallRing - 1f), y + outY * (BallRing - 1f), x + outX * (BallRing - 13f) + acrossX * 7f, y + outY * (BallRing - 13f) + acrossY * 7f,
                x + outX * (BallRing - 13f) - acrossX * 7f, y + outY * (BallRing - 13f) - acrossY * 7f);

            // The game's own mark for the aircraft.
            foreach ((float line, Ink ink) in new[] { (6f, new Ink(0, 0, 0, 170)), (2.6f, Pale) })
                p.Path(line, ink, x - 34f, y, x - 15f, y, x - 8f, y + 11f, x, y, x + 8f, y + 11f, x + 15f, y, x + 34f, y);
            p.Text(Compass(v.Heading) + "\u00B0", x, 59f, 21f, Green, Align.Middle);
            Tape(p, false, "SPD", v.Speed, 5f);
            Tape(p, true, "ALT", v.Altitude, v.Altitude.Unit == "FT" ? 100f : 25f);

            Header(p, "VIEW ONLY");
            p.Text("FLYING", 15f, Floor, 16f, Dim);
            p.Text(v.Pilot, 106f, Floor, 17f, Green, Align.Left, 515f);
            Tell(p, notice);
        }

        /// <summary>A scale that runs along the game's bracket behind the value, which stands in a box with a white pointer.</summary>
        /// <param name="step">From one mark to the next, 20 pixels further. Every second one has its number.</param>
        private static void Tape(Painter p, bool right, string name, Reading v, float step)
        {
            const float middle = BallY, high = 20f, top = 92f, bottom = 302f;
            float edge = right ? 484f : 156f, way = right ? 1f : -1f, centre = right ? 549f : 91f;
            // Also not a number, which is in no order with anything.
            if (Math.Abs(v.Value) < 1e7f)
            {
                p.Clip(right ? (int)edge : 0, (int)top, right ? Width - (int)edge : (int)edge, (int)(bottom - top));
                int nearest = (int)Math.Round(v.Value / step);
                for (int mark = Math.Max(0, nearest - 6); mark <= nearest + 6; mark++)
                {
                    float y = middle - (mark - v.Value / step) * high;
                    // Fading out before the ends of the bracket, so no number is cut through.
                    float clear = Math.Min(1f, Math.Min(y - top - 6f, bottom - 6f - y) / 10f);
                    if (clear <= 0f)
                        continue;
                    var ink = new Ink(Dim.R, Dim.G, Dim.B, (byte)(clear * 255f));
                    p.Line(edge, y, edge + way * (mark % 2 == 0 ? 12f : 7f), y, 1.6f, ink);
                    if (mark % 2 == 0 && Math.Abs(y - middle) > 30f)
                        p.Text((mark * step).ToString("0", CultureInfo.InvariantCulture), edge + way * 20f, y, 16f, ink, right ? Align.Left : Align.Right, 90f);
                }
                p.Unclip();
            }
            p.Path(2f, Green, edge + way * 14f, top, edge, top, edge, bottom, edge + way * 14f, bottom);
            p.Text(name, centre, 70f, 17f, Green, Align.Middle);
            p.Text((v.Unit ?? "").ToLowerInvariant(), centre, 321f, 16f, Dim, Align.Middle, 110f);
            p.Fill(centre - 54f, middle - 19f, 108f, 38f, Back);
            p.Frame(centre - 54f, middle - 19f, 108f, 38f, 2f, Green);
            p.Text(v.Number ?? "-", centre, middle, 23f, Green, Align.Middle, 96f);
            p.Shape(Pale, edge - way * 3f, middle, edge - way * 14f, middle - 7f, edge - way * 14f, middle + 7f);
        }

        /// <param name="sheet">Which eight of them, from 0.</param>
        public static void Systems(Painter p, List<SystemRow> rows, int sheet, Notice notice, List<Zone> zones, Act under)
        {
            Shell(p, "SYS", false);
            zones.Clear();
            p.Text("SYSTEM", 18f, 57f, 15f, Dim);
            p.Text("RUN BY", 332f, 57f, 15f, Dim);
            p.Text("ASKED BY", 480f, 57f, 15f, Dim);
            int sheets = Sheets(rows.Count);
            sheet = Math.Max(0, Math.Min(sheets - 1, sheet));
            for (int i = 0; i < Rows && sheet * Rows + i < rows.Count; i++)
            {
                SystemRow row = rows[sheet * Rows + i];
                float y = RowTop + RowHigh * i;
                // One lit field for each, like the Alkyon's own list of its weapon bays.
                p.Fill(10f, y + 2f, 620f, RowHigh - 4f, new Ink(0, 48, 0));
                Look.Frame(p, 10f, y + 2f, 620f, RowHigh - 4f, 1f, string.IsNullOrEmpty(row.Asked) ? Line : Amber);
                y += RowHigh / 2f;
                p.Text(row.Name, 20f, y, 17f, Green, Align.Left, 300f);
                p.Text(Or(row.Operator), 332f, y, 17f, string.IsNullOrEmpty(row.Operator) ? Dim : Pale, Align.Left, 138f);
                p.Text(Or(row.Asked), 480f, y, 17f, string.IsNullOrEmpty(row.Asked) ? Line : Amber, Align.Left, 142f);
            }
            if (rows.Count == 0)
                p.Text("NOTHING TO HAND OVER", MapX, Middle, 18f, Dim, Align.Middle);
            Header(p, "CREW");
            p.Text("ASK IN THE CREW WINDOW", 15f, Floor, 15f, Dim, Align.Left, 344f);
            string which = $"{sheet + 1}/{sheets}";
            if (sheets > 1)
                Button(p, zones, Act.NextSheet, $"MORE {sheet + 1}/{sheets}", (478f, 342f, 151f, 29f), false, under);
            else
                Right(p, which);
            if (Tell(p, notice))
                zones.Clear();
        }

        /// <summary>A page that has nothing to show, and says so.</summary>
        public static void Nothing(Painter p, Page page, string why, Notice notice)
        {
            Shell(p, page == Page.Systems ? "SYS" : page == Page.Flight ? "FLT" : page == Page.Camera ? "CAM" : "MAP", false);
            p.Text(why, MapX, Middle, 18f, Amber, Align.Middle, 580f);
            Tell(p, notice);
        }

        /// <summary>CAM while there's no picture: that there is none, what helps, and that it then comes by itself.</summary>
        /// <param name="gun">The page has the gun, and not the target camera.</param>
        /// <param name="why">What's in the way, if it's known.</param>
        public static void Waiting(Painter p, bool gun, string why, Notice notice, List<Zone> zones)
        {
            Shell(p, "CAM", false);
            zones.Clear();
            bool target = !gun && why == NoTarget;
            p.Text(target ? "NO TARGET LOCKED" : why.Length > 0 ? why : "NO PICTURE", MapX, 160f, 24f, Green, Align.Middle, 560f);
            if (target)
                p.Text("LOCK ONE ON THE MAP OR THE LIST", MapX, 200f, 17f, Pale, Align.Middle, 560f);
            p.Text("THE PICTURE COMES BY ITSELF", MapX, target ? 236f : 204f, 16f, Dim, Align.Middle, 560f);
            Header(p, gun ? "GUN" : "TARGET");
            Left(p, "WAITING");
            Tell(p, notice);
        }

        /// <summary>What's missing on CAM most of the time.</summary>
        public const string NoTarget = "LOCK A TARGET FIRST";

        /// <summary>Only the strip along the bottom, over the game's own picture.</summary>
        public static void Cue(Painter p, Notice notice)
        {
            Shell(p, "MAP", false);
            Tell(p, notice);
        }

        /// <summary>To see in the cockpit that the surface sits right: nothing mirrored, cut off or flickering.</summary>
        public static void Grid(Painter p)
        {
            p.Clear(Back);
            for (int x = 0; x <= Width; x += 40)
                p.Fill(x - 1f, 0f, 2f, Height, x == Width / 2 ? Green : Line);
            for (int y = Height / 2 % 40; y <= Height; y += 40)
                p.Fill(0f, y - 1f, Width, 2f, y == Height / 2 ? Green : Line);
            p.Frame(0f, 0f, Width, Height, 4f, Amber);
            p.Ring(MapX, Height / 2f, 90f, 3f, Green);
            void Word(string text, float x, float y, float size, Ink ink, Align align)
            {
                float wide = Art.Now.Letters.Measure(text, size) + 12f;
                p.Fill(align == Align.Left ? x - 6f : align == Align.Right ? x + 6f - wide : x - wide / 2f, y - size / 2f - 4f, wide, size + 8f, Back);
                p.Text(text, x, y, size, ink, align);
            }
            Word("TOP LEFT", 16f, 24f, 17f, Pale, Align.Left);
            Word("TOP RIGHT", Width - 16f, 24f, 17f, Pale, Align.Right);
            Word("BOTTOM LEFT", 16f, Height - 24f, 17f, Pale, Align.Left);
            Word("BOTTOM RIGHT", Width - 16f, Height - 24f, 17f, Pale, Align.Right);
            float down = 122f;
            foreach (float size in new[] { 32f, 24f, 19f, 17f, 15f, 13f })
            {
                Word($"SIZE {size:0} ABC 0123", MapX, down, size, Green, Align.Middle);
                down += size + 12f;
            }
        }

        public static string Name(Feeds feed) => feed == Feeds.Nose ? "NOSE" : feed == Feeds.Target ? "TARGET" : feed == Feeds.Gun ? "GUN" : "";

        /// <summary>Three digits, and never 360.</summary>
        public static string Compass(float degrees) => (((int)Math.Round(degrees) % 360 + 360) % 360).ToString("000", CultureInfo.InvariantCulture);

        private static string Or(string? text) => string.IsNullOrEmpty(text) ? "-" : text!;

        private static string Way(float yaw, float pitch)
        {
            string across = Math.Abs(yaw) < 0.5f ? "" : $"{Math.Abs(yaw):0}\u00B0 {(yaw < 0f ? "LEFT" : "RIGHT")}";
            string down = Math.Abs(pitch) < 0.5f ? "" : $"{Math.Abs(pitch):0}\u00B0 {(pitch < 0f ? "UP" : "DOWN")}";
            return across.Length > 0 && down.Length > 0 ? across + "  " + down : across + down;
        }

        /// <summary>A page before anything is on it: black glass with one thin frame, a lit tab with its name, and a line above and below.</summary>
        /// <param name="open">See-through between the lines, for the map and the camera.</param>
        internal static void Shell(Painter p, string name, bool open)
        {
            p.Clear(open ? new Ink(0, 0, 0, 0) : Back);
            if (open)
            {
                p.Fill(0f, 0f, Width, Head, Back);
                p.Fill(0f, Height - Foot, Width, Foot, Back);
            }
            p.Fill(0f, Head - 1f, Width, 1f, Line);
            p.Fill(0f, Height - Foot, Width, 1f, Line);
            Tab(p, name);
            Whose(p, "AB-4 / WSO 1");
        }

        /// <summary>The name of the page, lit like the open tab of the game's weapon screen.</summary>
        internal static void Tab(Painter p, string name)
        {
            p.Fill(9f, 6f, 60f, 22f, Green);
            p.Text(name, 39f, 17f, 16f, Back, Align.Middle, 54f);
        }

        private static void Header(Painter p, string value) => p.Text(value, 625f, 17f, 18f, Green, Align.Right, 290f);

        private static void Left(Painter p, string text) => p.Text(text, 15f, Floor, 17f, Green, Align.Left, 360f);

        private static void Right(Painter p, string text) => p.Text(text, 625f, Floor, 16f, Dim, Align.Right, 225f);

        /// <summary>The warning or message on the bottom line, over whatever is there.</summary>
        /// <returns>Whether it takes all of the line.</returns>
        private static bool Tell(Painter p, Notice notice)
        {
            if (!notice.Any)
                return false;
            if (notice.NoFeed)
            {
                p.Fill(NoFeedX, Height - Foot, Width - NoFeedX, Foot, Back);
                p.Fill(NoFeedX + 3f, Height - Foot + 4f, Width - NoFeedX - 9f, Foot - 9f, Amber);
                p.Text("NO FEED", (NoFeedX + Width - 3f) / 2f, Floor, 19f, Back, Align.Middle);
                if (string.IsNullOrEmpty(notice.Hint))
                    return false;
                p.Fill(0f, Height - Foot + 1f, NoFeedX, Foot - 1f, Back);
                p.Text(notice.Hint, 15f, Floor, 17f, Amber, Align.Left, NoFeedX - 30f);
                return true;
            }
            // Red is for a missile on its way, as everywhere in the game. A word on what was just done is yellow.
            Ink ink = notice.Threat ? Look.Red : Amber;
            p.Fill(0f, Height - Foot, Width, Foot, Back);
            Look.Frame(p, 4f, Height - Foot + 3f, Width - 8f, Foot - 7f, 2f, ink);
            if (string.IsNullOrEmpty(notice.Hint))
            {
                p.Text(notice.Text, MapX, Floor, 17f, ink, Align.Middle, Width - 32f);
                return true;
            }
            float hint = p.Text(notice.Hint, 625f, Floor, 15f, Pale, Align.Right, 250f);
            p.Text(notice.Text, 15f, Floor, 17f, ink, Align.Left, Width - 46f - hint);
            return true;
        }

        /// <summary>Something on the glass that can be pressed, with the look of the game's NAV and RESET. It's drawn a little smaller than the place that takes the click.</summary>
        internal static void Button(Painter p, List<Zone> zones, Act act, string text, (float X, float Y, float Wide, float High) box, bool on, Act under, float size = 16f)
        {
            Look.Button(p, text, (box.X + 2f, box.Y + 2f, box.Wide - 4f, box.High - 4f), size, Does.Page, on, act == under);
            zones.Add(new Zone(act, box.X - 4f, box.Y - 4f, box.Wide + 8f, box.High + 8f));
        }

        /// <param name="arm">How long each half of a corner is.</param>
        internal static void Brackets(Painter p, float x, float y, float wide, float high, float arm, float line, Ink ink)
        {
            foreach (int right in new[] { 0, 1 })
                foreach (int low in new[] { 0, 1 })
                {
                    float at = x + wide * right, down = y + high * low;
                    p.Path(line, ink, at + (1 - 2 * right) * arm, down, at, down, at, down + (1 - 2 * low) * arm);
                }
        }

        /// <param name="degrees">Clockwise from the top.</param>
        internal static void Tick(Painter p, float x, float y, float from, float to, float degrees, float line, Ink ink)
        {
            float sine = (float)Math.Sin(degrees * Math.PI / 180.0), cosine = (float)Math.Cos(degrees * Math.PI / 180.0);
            p.Line(x + sine * from, y - cosine * from, x + sine * to, y - cosine * to, line, ink);
        }
    }

    /// <summary>The lettering on the six keys under the glass, side by side in one picture. They look like the game's own buttons.</summary>
    internal static class KeyCaps
    {
        public const int Width = 128, Height = 90, Count = 6;

        /// <summary>On the keys of our own monitors, and of a glass that has none, each cap is this much wider than it's drawn. Its letters are drawn narrower by as much.</summary>
        private const float Flat = 2.1f / ((float)Width / Height);

        /// <summary>What one key looks like. Each state has its own marks, so it can be told without its colour.</summary>
        /// <param name="refused">There is nothing CAM could show now.</param>
        /// <param name="follows">On the wide panel the map has its own screen, and MAP is lit while that follows the aircraft. Null without one.</param>
        public static Cap Of(int key, Page lit, bool powered, bool refused, int under, int down, bool? follows = null)
        {
            // The list of targets is a part of the map page.
            bool on = key == 0 ? follows ?? (lit == Page.Map || lit == Page.Targets) : key == 1 ? lit == Page.Camera : key == 2 ? lit == Page.Flight : key == 3 && lit == Page.Systems;
            return !powered ? Cap.Dark : down == key ? Cap.Held : key == 1 && refused && !on ? Cap.Refused : on ? Cap.Lit : under == key ? Cap.Pointer : Cap.Plain;
        }

        public static void Draw(Painter p, Page lit, bool powered, bool refused, int under, int down, bool stand = false, bool? follows = null)
        {
            p.Clear(Look.Back);
            for (int key = 0; key < Count; key++)
            {
                Cap state = Of(key, lit, powered, refused, under, down, follows);
                bool lights = state == Cap.Lit || state == Cap.Held, over = under == key && powered;
                float left = key * Width, side = stand ? 4f : 6f, wide = stand ? 4f / Flat : 5f;
                (float x, float y, float across, float high) = (left + side, 9f, Width - 2f * side, Height - 18f);
                Ink frame = state == Cap.Dark ? new Ink(0x24, 0x24, 0x24) : over ? Look.White : state == Cap.Refused ? Look.Off : Look.Grey;
                Ink words = lights ? Look.Back : state == Cap.Dark ? new Ink(0x3A, 0x3A, 0x3A) : over ? Look.White : state == Cap.Refused ? Look.Off : Bright;
                if (lights)
                    p.Fill(x, y, across, high, state == Cap.Held ? Look.White : Look.Green);
                if (!lights || over)
                {
                    float thick = over ? 1.7f : 1f;
                    p.Fill(x, y, across, 4f * thick, frame);
                    p.Fill(x, y + high - 4f * thick, across, 4f * thick, frame);
                    p.Fill(x, y, wide * thick, high, frame);
                    p.Fill(x + across - wide * thick, y, wide * thick, high, frame);
                }
                float middle = left + Width / 2f, line = Height / 2f;
                if (key < 4)
                    p.Text(Surface.Caps[key], middle, line, 34f, words, Align.Middle, float.MaxValue, stand ? 1f / Flat : 1f);
                else
                {
                    float reach = stand ? 17f / Flat : 17f, bar = stand ? 6f / Flat : 6f;
                    p.Fill(middle - reach, line - 3f, 2f * reach, 6f, words);
                    if (key == 5)
                        p.Fill(middle - bar / 2f, line - 17f, bar, 34f, words);
                }
                // Without its colour: a key with nothing to show now is struck through.
                if (state == Cap.Refused)
                    p.Line(x + 8f, y + high - 8f, x + across - 8f, y + 8f, 4f, frame);
            }
        }

        /// <summary>The olive of the game's buttons, brighter: these glow at half the strength of a screen.</summary>
        private static readonly Ink Bright = new Ink(0xE0, 0xE0, 0x20);
    }
}
