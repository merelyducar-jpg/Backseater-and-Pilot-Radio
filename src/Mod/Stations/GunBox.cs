using System;

namespace CrewStations
{
    /// <summary>Whether a gun can point somewhere, and what keeps it from doing so.</summary>
    internal enum Reach : byte { Free, Limits, Own }

    /// <summary>What the gun page says about the target.</summary>
    internal enum Shot { NoTarget, Clear, OutOfReach, OwnAircraft, Terrain, TooFar }

    /// <summary>How far a gun turns and tilts on its mount, in degrees, as the game has it.</summary>
    internal readonly struct GunLimits
    {
        public readonly float Lowest, Highest, Around;

        /// <summary>This kind rolls around its own length first, so it tilts to every side.</summary>
        public readonly bool Rolls;

        public GunLimits(float lowest, float highest, float around, bool rolls) { Lowest = lowest; Highest = highest; Around = around; Rolls = rolls; }

        /// <param name="way">A direction as the mount sees it: X to its right, Y up, Z ahead.</param>
        public bool Allow(Spot way)
        {
            (float turn, float tilt) = GunBox.Angles(way);
            if (!Rolls)
                return tilt >= Lowest && tilt <= Highest && Math.Abs(turn) <= Around;
            float off = (float)(Math.Acos(Math.Max(-1.0, Math.Min(1.0, way.Z / way.Length))) * 180.0 / Math.PI);
            return off <= Math.Max(Highest, -Lowest);
        }
    }

    /// <summary>
    /// A map of everywhere a gun can point and where it can't. Turns count from its middle, so that a gun facing sideways or
    /// back isn't cut in two. It's measured a few columns at a time and never changes once it's done. No game types, so the
    /// checks can try all of it.
    /// </summary>
    internal sealed class GunBox
    {
        /// <summary>Degrees to a cell, and how many cells there are.</summary>
        public const int Step = 2, Across = 360 / Step, Up = 180 / Step;

        /// <summary>How much of what's out of reach the map shows around the rest, in degrees.</summary>
        public const float Margin = 14f;

        private readonly Reach[] _cells = new Reach[Across * Up];
        private int _next, _left = Across, _right = -1, _low = Up, _high = -1;

        /// <summary>The way it faces on its mount.</summary>
        public readonly float Middle;

        public GunBox(float middle) => Middle = middle;

        public bool Done => _next == Across;

        /// <summary>There's nowhere it can point, which would be a fault in what was read.</summary>
        public bool Empty => _right < 0;

        // What the map shows: how far it goes to each side of the middle, and down and up.
        public float Left => Math.Max(-180f, _left * Step - 180f - Margin);
        public float Right => Math.Min(180f, (_right + 1) * Step - 180f + Margin);
        public float Low => Math.Max(-90f, _low * Step - 90f - Margin);
        public float High => Math.Min(90f, (_high + 1) * Step - 90f + Margin);

        /// <summary>Measures some more of it.</summary>
        /// <param name="at">What the gun can do in a direction, as its mount sees it.</param>
        public void Measure(int columns, Func<Spot, Reach> at)
        {
            for (; columns > 0 && _next < Across; columns--, _next++)
                for (int y = 0; y < Up; y++)
                {
                    Reach reach = _cells[_next * Up + y] = at(Way(Middle + TurnOf(_next), TiltOf(y)));
                    if (reach != Reach.Free)
                        continue;
                    _left = Math.Min(_left, _next);
                    _right = Math.Max(_right, _next);
                    _low = Math.Min(_low, y);
                    _high = Math.Max(_high, y);
                }
        }

        /// <param name="turn">To the right of the middle.</param>
        public Reach At(float turn, float tilt) =>
            _cells[Cell(turn + 180f, Across) * Up + Cell(tilt + 90f, Up)];

        /// <summary>How far a direction is past what the gun can reach: to the right or left, and up or down. Nothing when it can reach it, or anything at all.</summary>
        public (float Turn, float Tilt) Past(float turn, float tilt)
        {
            if (Empty || At(turn, tilt) == Reach.Free)
                return default;
            float best = float.MaxValue;
            (float, float) past = default;
            for (int x = _left; x <= _right; x++)
                for (int y = _low; y <= _high; y++)
                {
                    if (_cells[x * Up + y] != Reach.Free)
                        continue;
                    float across = Around(turn - TurnOf(x)), up = tilt - TiltOf(y), flat = across * (float)Math.Cos(tilt * Math.PI / 180.0), off = flat * flat + up * up;
                    if (off < best)
                    {
                        best = off;
                        past = (across, up);
                    }
                }
            return past;
        }

        /// <summary>The same in words, such as 24 DEG TOO FAR RIGHT.</summary>
        public string Told(float turn, float tilt)
        {
            (float across, float up) = Past(turn, tilt);
            float cosine = (float)Math.Cos(tilt * Math.PI / 180.0);
            bool sideways = Math.Abs(across) * cosine >= Math.Abs(up);
            int by = (int)Math.Round(Math.Abs(sideways ? across : up));
            return by == 0 ? "" : $"{by} DEG TOO {(sideways ? across > 0f ? "FAR RIGHT" : "FAR LEFT" : up > 0f ? "HIGH" : "LOW")}";
        }

        /// <summary>How far right of straight ahead and how far up a direction is.</summary>
        public static (float Turn, float Tilt) Angles(Spot way)
        {
            double long_ = way.Length;
            return long_ < 1e-9 ? default : ((float)(Math.Atan2(way.X, way.Z) * 180.0 / Math.PI), (float)(Math.Asin(Math.Max(-1.0, Math.Min(1.0, way.Y / long_))) * 180.0 / Math.PI));
        }

        public static Spot Way(float turn, float tilt)
        {
            double t = turn * Math.PI / 180.0, u = tilt * Math.PI / 180.0;
            return ((float)(Math.Sin(t) * Math.Cos(u)), (float)Math.Sin(u), (float)(Math.Cos(t) * Math.Cos(u)));
        }

        /// <summary>Between half a turn to the left and half a turn to the right.</summary>
        public static float Around(float turn) => turn - 360f * (float)Math.Floor((turn + 180f) / 360f);

        private static float TurnOf(int column) => (column + 0.5f) * Step - 180f;

        private static float TiltOf(int row) => (row + 0.5f) * Step - 90f;

        private static int Cell(float degrees, int many) => Math.Max(0, Math.Min(many - 1, (int)Math.Floor(degrees / Step)));
    }

    /// <summary>What the page says about a shot at the target.</summary>
    internal static class Shots
    {
        /// <summary>What's this near to the target doesn't count as in the way: it stands on the ground, and its place isn't known to the metre.</summary>
        public const float Near = 12f;

        /// <summary>The first thing that's wrong with it: the gun can't get there, then what's in the way, then how far it is.</summary>
        /// <param name="known">There is a target, and this side knows where it is or was.</param>
        /// <param name="hidden">The ground is in the way.</param>
        /// <param name="range">How far the gun shoots, or 0 when that isn't known.</param>
        public static Shot Of(bool known, Reach reach, bool hidden, float metres, float range) =>
            !known ? Shot.NoTarget : reach == Reach.Limits ? Shot.OutOfReach : reach == Reach.Own ? Shot.OwnAircraft : hidden ? Shot.Terrain : range > 0f && metres > range ? Shot.TooFar : Shot.Clear;

        /// <summary>Whether something that a line to the target meets counts as ground in the way.</summary>
        /// <param name="unit">It belongs to a vehicle, a ship, a building or an aircraft. Those don't count: one that this side hasn't found yet would be given away.</param>
        public static bool Hides(float met, float metres, bool unit) => !unit && met < metres - Near;

        public static string Told(Shot shot) => shot switch
        {
            Shot.Clear => "CLEAR", Shot.OutOfReach => "OUT OF REACH", Shot.OwnAircraft => "OWN AIRCRAFT", Shot.Terrain => "TERRAIN", Shot.TooFar => "TOO FAR", _ => "NO TARGET",
        };
    }

    /// <summary>What the gun page draws. All angles count from the middle of the gun's map.</summary>
    internal struct GunView
    {
        /// <summary>The gun's name, and whether this player has it.</summary>
        public string Gun;
        public bool Held;

        /// <summary>The page has a place for the gun's camera, and its picture is in.</summary>
        public bool Camera, Live;
        public int Zoom;

        /// <summary>Null until it's measured.</summary>
        public GunBox? Box;

        /// <summary>Where the barrel points, and whether it has got to where it's told to.</summary>
        public float Turn, Tilt;
        public bool Settled;

        /// <summary>Where the aircraft's nose, right side and left side are.</summary>
        public float Nose, RightSide, LeftSide;

        public Shot Shot;
        public string Target;
        public Reading Far;

        /// <summary>Nobody sees the target now, and this is where it was.</summary>
        public bool LastSeen;
        public float TargetTurn, TargetTilt;
    }
}
