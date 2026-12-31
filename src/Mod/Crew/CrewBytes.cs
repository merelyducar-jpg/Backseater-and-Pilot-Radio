using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CrewCore
{
    /// <summary>
    /// What a crew member does with the aircraft right now: their trigger, where they look, their targets, and the stick when they
    /// have it. It goes to the PC that flies the aircraft many times a second. A lost one doesn't matter, the next one has it all.
    /// </summary>
    internal struct Hands
    {
        public const int MostTargets = 24;

        public byte Turn;
        /// <summary>The weapon station they have picked, or 255 for none.</summary>
        public byte Station;
        public bool Fire, Flares;
        /// <summary>Which countermeasure they have picked, as the game counts them.</summary>
        public byte Kind;
        /// <summary>Where they look, seen from the aircraft: a direction of length 1.</summary>
        public float X, Y, Z;
        public bool Flies;
        public float Pitch, Roll, Yaw, Throttle, Brake, Axis;

        public const byte NoStation = 255;
        public const int Length = 1 + 1 + 1 + 1 + 6 + 12;

        public byte[] Write()
        {
            var to = new byte[Flies ? Length : Length - 12];
            to[0] = Turn;
            to[1] = Station;
            to[2] = (byte)((Fire ? 1 : 0) | (Flares ? 2 : 0) | (Flies ? 4 : 0));
            to[3] = Kind;
            Put(to, 4, X); Put(to, 6, Y); Put(to, 8, Z);
            if (Flies)
            {
                Put(to, 10, Pitch); Put(to, 12, Roll); Put(to, 14, Yaw); Put(to, 16, Throttle); Put(to, 18, Brake); Put(to, 20, Axis);
            }
            return to;
        }

        /// <summary>False for anything that isn't one of these. It comes from another PC.</summary>
        public static bool TryRead(byte[] from, out Hands hands)
        {
            hands = default;
            if (from == null || from.Length < Length - 12)
                return false;
            bool flies = (from[2] & 4) != 0;
            if (from.Length != (flies ? Length : Length - 12))
                return false;
            hands = new Hands { Turn = from[0], Station = from[1], Fire = (from[2] & 1) != 0, Flares = (from[2] & 2) != 0, Flies = flies, Kind = from[3], X = Get(from, 4), Y = Get(from, 6), Z = Get(from, 8) };
            if (flies)
                (hands.Pitch, hands.Roll, hands.Yaw, hands.Throttle, hands.Brake, hands.Axis) = (Get(from, 10), Get(from, 12), Get(from, 14), Get(from, 16), Get(from, 18), Get(from, 20));
            return true;
        }

        /// <summary>From -1 to 1 in 65,535 steps. Everything here fits in that, and what doesn't is a mistake somewhere.</summary>
        private static void Put(byte[] to, int at, float value)
        {
            short whole = (short)Math.Round(Math.Max(-1f, Math.Min(1f, float.IsNaN(value) ? 0f : value)) * short.MaxValue);
            to[at] = (byte)(whole >> 8);
            to[at + 1] = (byte)whole;
        }

        private static float Get(byte[] from, int at) => Math.Max(-1f, (short)(from[at] << 8 | from[at + 1]) / (float)short.MaxValue);
    }

    /// <summary>How the crews go over the network, byte by byte.</summary>
    internal static class CrewBytes
    {
        /// <summary>Longer than any crew can be. Anything longer isn't even looked at.</summary>
        public const int Most = 600;

        public static byte[] Write(Crew crew)
        {
            using var memory = new MemoryStream();
            using var to = new BinaryWriter(memory);
            to.Write(crew.Aircraft);
            to.Write(crew.Turn);
            to.Write((byte)crew.Seats.Length);
            foreach (uint one in crew.Seats)
                to.Write(one);
            to.Write((byte)Math.Min(crew.Waiting.Count, Crew.MostWaiting));
            foreach (uint one in crew.Waiting.Take(Crew.MostWaiting))
                to.Write(one);
            to.Write((byte)Math.Min(crew.Handed.Count, 60));
            foreach (KeyValuePair<byte, byte> one in crew.Handed.Take(60))
            {
                to.Write(one.Key);
                to.Write(one.Value);
            }
            to.Write((byte)Math.Min(crew.Wanted.Count, 60));
            foreach ((byte seat, byte job) in crew.Wanted.Take(60))
            {
                to.Write(seat);
                to.Write(job);
            }
            return memory.ToArray();
        }

        public static Crew? Read(byte[] bytes)
        {
            if (bytes == null || bytes.Length > Most)
                return null;
            try
            {
                using var from = new BinaryReader(new MemoryStream(bytes));
                uint aircraft = from.ReadUInt32(), turn = from.ReadUInt32();
                int seats = from.ReadByte();
                if (seats < 1 || seats > Crew.MostSeats)
                    return null;
                var crew = new Crew(aircraft, seats) { Turn = turn };
                for (int i = 0; i < seats; i++)
                    crew.Seats[i] = from.ReadUInt32();
                for (int i = from.ReadByte(); i > 0; i--)
                    crew.Waiting.Add(from.ReadUInt32());
                for (int i = from.ReadByte(); i > 0; i--)
                {
                    byte job = from.ReadByte();
                    crew.Handed[job] = from.ReadByte();
                }
                for (int i = from.ReadByte(); i > 0; i--)
                {
                    byte seat = from.ReadByte();
                    crew.Wanted.Add((seat, from.ReadByte()));
                }
                return from.BaseStream.Position == bytes.Length ? crew : null;
            }
            catch (EndOfStreamException)
            {
                return null;
            }
        }
    }

    /// <summary>What came last from each crew member's hands, and whether it still counts. A held trigger on a line that broke lets go.</summary>
    internal sealed class LastHands
    {
        /// <summary>Seconds without news after which nothing is held any more.</summary>
        public const float Stale = 0.6f;

        private readonly Dictionary<uint, (Hands Hands, float At)> _last = new Dictionary<uint, (Hands, float)>();

        /// <returns>False for one that was overtaken by a newer one.</returns>
        public bool Put(uint player, Hands hands, float now)
        {
            if (_last.TryGetValue(player, out (Hands Hands, float At) had) && now - had.At <= Stale && (sbyte)(hands.Turn - had.Hands.Turn) <= 0)
                return false;
            _last[player] = (hands, now);
            return true;
        }

        public bool TryGet(uint player, float now, out Hands hands)
        {
            bool there = _last.TryGetValue(player, out (Hands Hands, float At) had) && now - had.At <= Stale;
            hands = there ? had.Hands : new Hands { Station = Hands.NoStation };
            return there;
        }

        public void Forget(uint player) => _last.Remove(player);
        public void Clear() => _last.Clear();
    }

    /// <summary>The last G that came from the pilot's PC, and how it goes over the network.</summary>
    internal sealed class Pull
    {
        /// <summary>Seconds without news after which it's level flight again. Nobody should stay blacked out over a line that broke.</summary>
        public const float Stale = 0.5f;

        /// <summary>More than any aircraft holds together at.</summary>
        public const float Most = 60f;

        private float _value = 1f, _at = float.NegativeInfinity;

        public void Hear(float g, float now)
        {
            if (float.IsNaN(g) || float.IsInfinity(g))
                return;
            _value = Math.Max(-Most, Math.Min(Most, g));
            _at = now;
        }

        /// <summary>
        /// Physics steps have a clock of their own, which is a little behind the one of the frame that the news came in. So news from
        /// just ahead counts as well. Without that, every other step was level flight, and nobody in the crew ever grayed out.
        /// </summary>
        public float At(float now) => Math.Abs(now - _at) <= Stale ? _value : 1f;

        public void Forget() => _at = float.NegativeInfinity;

        /// <summary>In hundredths, in two bytes.</summary>
        public static short Pack(float g) => float.IsNaN(g) ? (short)100 : (short)Math.Round(Math.Max(-Most, Math.Min(Most, g)) * 100f);

        public static float Unpack(short packed) => packed / 100f;
    }
}
