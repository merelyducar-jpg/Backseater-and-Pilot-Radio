using System;

namespace CrewStations
{
    /// <summary>What the player points at: their map, the controls, or a screen beside the seat.</summary>
    internal enum Side { None, Map, Card, Beside }

    /// <summary>A place or a way inside a cockpit, in metres: right, up and forward. No game type, so all of this can be tried outside the game.</summary>
    internal readonly struct Spot
    {
        public readonly float X, Y, Z;

        public Spot(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public float Length => (float)Math.Sqrt(Dot(this, this));

        public void Deconstruct(out float x, out float y, out float z) => (x, y, z) = (X, Y, Z);

        public static implicit operator Spot((float X, float Y, float Z) at) => new Spot(at.X, at.Y, at.Z);
        public static Spot operator +(Spot a, Spot b) => new Spot(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Spot operator -(Spot a, Spot b) => new Spot(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Spot operator *(Spot a, float by) => new Spot(a.X * by, a.Y * by, a.Z * by);
        public static float Dot(Spot a, Spot b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        public static Spot Cross(Spot a, Spot b) => new Spot(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    }

    /// <summary>One flat screen and the page on it. Three of its corners are given, as seen from the seat and from the cockpit part that it hangs on.</summary>
    internal sealed class Face
    {
        /// <summary>Of its page, in pixels.</summary>
        public readonly int Width, Height;

        /// <summary>For a monitor of ours in a cockpit without a screen: how deep its case is, in metres. 0 on the aircraft's own glass.</summary>
        public readonly float Deep;

        /// <summary>One metre straight out of the glass.</summary>
        public readonly Spot Out;

        private readonly Spot _corner, _across, _up;

        public Face(int width, int height, Spot lowerLeft, Spot lowerRight, Spot upperLeft, float deep = 0f)
        {
            Width = width;
            Height = height;
            Deep = deep;
            _corner = lowerLeft;
            _across = lowerRight - lowerLeft;
            _up = upperLeft - lowerLeft;
            Spot towards = Spot.Cross(_up, _across);
            Out = towards * (1f / towards.Length);
        }

        /// <summary>In metres.</summary>
        public float Wide => _across.Length;
        public float High => _up.Length;

        /// <summary>A corner or any other place on the page, so far in front of the glass.</summary>
        /// <param name="lift">Metres towards the seat.</param>
        public Spot At(float x, float y, float lift = 0f) => _corner + _across * (x / Width) + _up * (1f - y / Height) + Out * lift;

        /// <summary>The same glass with a page of other measures on it.</summary>
        public Face Plain(int width, int height) => new Face(width, height, _corner, _corner + _across, _corner + _up);

        public Face Turned(float degrees) => Turned(degrees, out _, out _);

        /// <summary>
        /// The same screen as if it were on a swivel: its left edge stays and the right one comes out towards the seat, and
        /// everything keeps its height. With less than nothing it's the other way round.
        /// </summary>
        /// <param name="pivot">It turns about the upright through here, the middle of the edge that stays.</param>
        /// <param name="shift">A screen that leans would go into its old glass with one corner. This much further out it doesn't.</param>
        public Face Turned(float degrees, out Spot pivot, out Spot shift)
        {
            float cos = (float)Math.Cos(degrees * Math.PI / 180.0), sin = (float)Math.Sin(degrees * Math.PI / 180.0), behind = 0f;
            Spot middle = _corner + _up * 0.5f + _across * (degrees < 0f ? 1f : 0f);
            Spot Round(Spot at)
            {
                Spot from = at - middle, to = middle + new Spot(from.X * cos + from.Z * sin, from.Y, from.Z * cos - from.X * sin);
                behind = Math.Min(behind, Spot.Dot(to - _corner, Out));
                return to;
            }
            Spot left = Round(_corner), right = Round(_corner + _across), above = Round(_corner + _up);
            Round(_corner + _across + _up);
            pivot = middle;
            shift = Out * -behind;
            return new Face(Width, Height, left + shift, right + shift, above + shift, Deep);
        }

        /// <summary>The panel on this screen, moved onto another one: turned, made larger or smaller as a whole, and not stretched.</summary>
        /// <param name="front">How far in front of this glass the picture is. It comes to lie exactly on the other one.</param>
        public Hold Onto(Face other, float front) => new Hold(this, other, front);

        /// <summary>Its middle, and the ways to its right, upwards and out of the glass, one metre each and square to each other.</summary>
        public (Spot Middle, Spot Right, Spot Up, Spot Out) Axes
        {
            get
            {
                Spot right = _across * (1f / _across.Length);
                return (At(Width / 2f, Height / 2f), right, Spot.Cross(right, Out), Out);
            }
        }

        /// <summary>Its four corners from the lower left, against the clock as seen from the seat.</summary>
        public Spot[] Corners(float lift) => new[] { At(0f, Height, lift), At(Width, Height, lift), At(Width, 0f, lift), At(0f, 0f, lift) };

        /// <summary>Where a line from the eye meets its front, on the page.</summary>
        /// <param name="far">How far along that line, to tell which of two screens comes first.</param>
        public bool Meet(Spot from, Spot along, float lift, out float x, out float y, out float far)
        {
            x = y = far = 0f;
            float towards = Spot.Dot(along, Out);
            if (!(towards < -1e-7f))
                return false;
            Spot to = _corner + Out * lift - from;
            far = Spot.Dot(to, Out) / towards;
            if (!(far > 0f))
                return false;
            Spot on = along * far - to;
            x = Spot.Dot(on, _across) / Spot.Dot(_across, _across) * Width;
            y = (1f - Spot.Dot(on, _up) / Spot.Dot(_up, _up)) * Height;
            return x >= 0f && y >= 0f && x <= Width && y <= Height;
        }

        /// <summary>
        /// The case behind a screen that stands out: a rim around it, and walls from there straight back. For one that was turned
        /// they end behind the glass that it covers, as deep as the rim is wide, because on the side that stays the rim goes in
        /// there. For a monitor of ours they end at its back.
        /// </summary>
        /// <param name="flat">Where it was before it was turned, or nothing for a monitor.</param>
        /// <returns>Six flat pieces with four corners each, every one the right way round to be seen from outside.</returns>
        public Spot[] Case(Face? flat, float rim, float lift)
        {
            float across = rim / Wide * Width, down = rim / High * Height;
            Spot[] front = { At(-across, Height + down, lift), At(Width + across, Height + down, lift), At(Width + across, -down, lift), At(-across, -down, lift) }, back = new Spot[4];
            Spot middle = default;
            for (int i = 0; i < 4; i++)
            {
                back[i] = flat == null ? front[i] - Out * Deep : front[i] - flat.Out * (Spot.Dot(front[i] - flat._corner, flat.Out) + rim);
                middle += (front[i] + back[i]) * 0.125f;
            }
            var all = new Spot[24];
            int at = 0;
            void Piece(Spot a, Spot b, Spot c, Spot d)
            {
                // Against the clock as seen from outside, like the corners of a page. The triangles made of them then face that way.
                bool outwards = Spot.Dot(Spot.Cross(c - a, b - a), (a + c) * 0.5f - middle) > 0f;
                foreach (Spot one in outwards ? new[] { a, b, c, d } : new[] { a, d, c, b })
                    all[at++] = one;
            }
            Piece(front[0], front[1], front[2], front[3]);
            Piece(back[0], back[1], back[2], back[3]);
            for (int i = 0; i < 4; i++)
                Piece(front[i], front[(i + 1) % 4], back[(i + 1) % 4], back[i]);
            return all;
        }
    }

    /// <summary>Where a panel has to be, and how large, to have its picture on another screen. Worked out without the engine, so it can be tried outside the game.</summary>
    internal readonly struct Hold
    {
        /// <summary>For a panel that has its place, turn and size as nothing, as RearPanels makes them.</summary>
        public readonly Spot Place;
        public readonly float X, Y, Z, W, Scale;

        public Hold(Face from, Face to, float front)
        {
            (Spot was, Spot a, Spot b, Spot c) = from.Axes;
            (Spot goes, Spot right, Spot up, Spot out_) = to.Axes;
            Scale = to.Wide / from.Wide;
            // What turns the three ways of the one screen into those of the other, as nine numbers and then as the engine's four.
            float xx = right.X * a.X + up.X * b.X + out_.X * c.X, xy = right.X * a.Y + up.X * b.Y + out_.X * c.Y, xz = right.X * a.Z + up.X * b.Z + out_.X * c.Z;
            float yx = right.Y * a.X + up.Y * b.X + out_.Y * c.X, yy = right.Y * a.Y + up.Y * b.Y + out_.Y * c.Y, yz = right.Y * a.Z + up.Y * b.Z + out_.Y * c.Z;
            float zx = right.Z * a.X + up.Z * b.X + out_.Z * c.X, zy = right.Z * a.Y + up.Z * b.Y + out_.Z * c.Y, zz = right.Z * a.Z + up.Z * b.Z + out_.Z * c.Z;
            // Good for less than half a turn, and nothing in front of a seat is turned by more.
            W = (float)Math.Sqrt(Math.Max(1e-6, 1.0 + xx + yy + zz)) / 2f;
            X = (zy - yz) / (4f * W);
            Y = (xz - zx) / (4f * W);
            Z = (yx - xy) / (4f * W);
            Place = default;
            Place = goes - out_ * (Scale * front) - Turned(was * Scale);
        }

        private Spot Turned(Spot at)
        {
            var axis = new Spot(X, Y, Z);
            Spot once = Spot.Cross(axis, at);
            return at + once * (2f * W) + Spot.Cross(axis, once) * 2f;
        }

        /// <summary>Where a place on the panel comes to be.</summary>
        public Spot Of(Spot at) => Place + Turned(at * Scale);
    }

    /// <summary>How far the head may leave its place in a seat, in metres. Where nothing was measured it's what the game allows a pilot.</summary>
    internal sealed class Room
    {
        public float Left = 0.25f, Right = 0.25f, Up = 0.15f, Down = 0.15f, Ahead = 0.45f, Back = 0.1f;

        public Spot Keep(Spot head) => new Spot(Within(head.X, -Left, Right), Within(head.Y, -Down, Up), Within(head.Z, -Back, Ahead));

        private static float Within(float at, float least, float most) => at < least ? least : at > most ? most : at;
    }

    /// <summary>A screen next to the seat that has one of the front screens' pictures on. It can be turned towards the seat, or hang on an arm close to it.</summary>
    internal sealed class Beside
    {
        /// <summary>What that mod calls its panel there, or how that begins.</summary>
        public readonly string Panel;
        public readonly Face Face;

        /// <summary>The glass on the seat's arm that its picture goes to, or null without one.</summary>
        public readonly Face? Near;

        public Beside(string panel, Face face, Face? near = null)
        {
            Panel = panel;
            Face = face;
            Near = near;
        }
    }

    /// <summary>
    /// Everything that was measured or decided for one seat. A further aircraft needs one more of these: the pages, the pointer,
    /// the keys, the solo look and the head all go by it.
    /// </summary>
    internal sealed class SeatPlan
    {
        /// <summary>The game's own name for the aircraft, and the players'.</summary>
        public string Vehicle = "", Name = "";

        /// <summary>The seat's number, and where that is in words.</summary>
        public int Seat;
        public string Place = "";

        /// <summary>The cockpit part that all of this is measured from, and how many points its shape has. Another count means the game has changed it.</summary>
        public string Inside = "", Mesh = "";
        public int Points;

        /// <summary>The game's own screen in the front, for its brightness and its power.</summary>
        public string Front = "";

        /// <summary>How far in front of the glass our pages are.</summary>
        public float Lift = 0.007f;

        /// <summary>Where the eye rests, and how far it may go from there.</summary>
        public Spot Eye;
        public Room Room = new Room();

        public Face Map = null!, Card = null!;
        public Beside[] Beside = Array.Empty<Beside>();

        /// <summary>The arm that holds the screens beside the seat, by the name of its shape in the plugin, or nothing.</summary>
        public string Arm = "";

        /// <summary>The seat whose own screens the arm takes away, or less than nothing. While somebody sits there it stays off.</summary>
        public int Neighbour = -1;

        /// <summary>Which of the map's ranges it starts with.</summary>
        public int Range = MapMemory.Ranges.Length - 1;

        /// <summary>The first screen on a line from the eye, and where on its page.</summary>
        /// <param name="beside">The screens next to the seat as they're turned now.</param>
        public (Side Side, float X, float Y) Meet(Spot from, Spot along, params Face[] beside)
        {
            (Side Side, float X, float Y) first = default;
            float nearest = float.MaxValue;
            void Try(Face face, Side side)
            {
                if (!face.Meet(from, along, Lift, out float x, out float y, out float far) || far >= nearest)
                    return;
                nearest = far;
                first = (side, x, y);
            }
            Try(Map, Side.Map);
            Try(Card, Side.Card);
            foreach (Face one in beside)
                Try(one, Side.Beside);
            return first;
        }
    }

    internal static class Seats
    {
        /// <summary>
        /// The Medusa's left back seat, which one F6 leads to from the copilot's, measured in the installed game's own model
        /// (0.35.4). In the game its screens only glow, and RearPanels puts the front screens' pictures on them, 4 mm in front
        /// of the glass. The lowest one, with the flight instruments, stays as it is. The window is 54 cm to the
        /// left of the eye, and the game would take the head 20 cm closer to it.
        ///
        /// The arm is the art team's EW-25 delivery D14 r2. Its foot is on the frame between the two consoles, and its two glasses
        /// face the eye. Tried against the installed model: nothing but that frame is closer than 22 mm, and from everywhere the
        /// head may go it covers none of the other screens.
        /// </summary>
        public static readonly SeatPlan Medusa = new SeatPlan
        {
            Vehicle = "EW1", Name = "Medusa", Seat = 2, Place = "left back seat",
            Inside = "cockpit_R_int", Mesh = "EW1_cockpit_R_int", Points = 794, Front = "targetScreen",
            Eye = (-0.407f, 0.597f, 0.009f), Room = new Room { Left = 0f },
            Map = new Face(1050, 696, (-0.7644f, 0.2437f, 0.8186f), (-0.1995f, 0.2437f, 0.8186f), (-0.7644f, 0.6129f, 0.8808f)),
            Card = new Face(640, 410, (-0.5541f, 0.6584f, 0.9047f), (-0.2181f, 0.6584f, 0.9047f), (-0.5541f, 0.8488f, 0.8037f)),
            Beside = new[]
            {
                new Beside("Crew screen right bottom", new Face(1050, 696, (0.1995f, 0.2437f, 0.8186f), (0.7644f, 0.2437f, 0.8186f), (0.1995f, 0.6129f, 0.8808f)),
                    new Face(1050, 696, (-0.17053642f, 0.409805f, 0.76207767f), (0.04650678f, 0.409805f, 0.65504381f), (-0.17053642f, 0.570195f, 0.76207767f))),
                new Beside("Crew screen right top", new Face(640, 410, (0.2181f, 0.6584f, 0.9047f), (0.5541f, 0.6584f, 0.9047f), (0.2181f, 0.8488f, 0.8037f)),
                    new Face(640, 410, (-0.17053642f, 0.619395f, 0.76207767f), (0.04650678f, 0.619395f, 0.65504381f), (-0.17053642f, 0.774605f, 0.76207767f))),
            },
            Arm = "EW25-D14-r2.arm", Neighbour = 3,
        };

        public static readonly SeatPlan[] All = { Medusa };

        /// <param name="seat">The number of the seat, or less than nothing for the only one that this aircraft has.</param>
        public static SeatPlan? Find(string vehicle, int seat = -1)
        {
            foreach (SeatPlan plan in All)
                if (plan.Vehicle == vehicle && (seat < 0 || plan.Seat == seat))
                    return plan;
            return null;
        }
    }
}
