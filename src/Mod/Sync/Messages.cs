using System;
using Mirage.Serialization;

namespace CrewSync
{
    /// <summary>
    /// Host first, then answered. Nothing else is sent to a PC that hasn't answered. Version 0.1.0 only knows the first number
    /// and 0.2.0 the first two. They leave the rest unread, so they go on sharing what they know with newer ones, and are never
    /// sent anything else.
    /// </summary>
    internal struct SyncHello { public byte Protocol; public byte Screens; public byte Jammer; }

    /// <summary>The capacitor, ten times a second. A lost one doesn't matter. Shown is what the game's own gauge reads from.</summary>
    internal struct SyncPower { public uint Aircraft; public byte Sequence; public float Charge; public float Shown; }

    /// <summary>Everything that is counted, once a second: rounds per weapon in each station, and per countermeasure dispenser.</summary>
    internal struct SyncStock
    {
        public uint Aircraft;
        public float Fuel;
        public float ExtraCapacity;
        /// <summary>One bit per weapon station that isn't firing or reloading. Bit 31 is for the countermeasures.</summary>
        public uint Quiet;
        public int[][] Weapons;
        public int[][] Countermeasures;
    }

    /// <summary>
    /// What the screen at one seat shows, from whoever sits there, for everyone else aboard. What the bytes mean is up to the
    /// mod that draws it. The host fills in the player.
    /// </summary>
    internal struct SyncScreen { public uint Aircraft; public uint Player; public byte Seat; public byte[] State; }

    /// <summary>Crew to host: these gun stations don't match, please send the counts again the game's own way.</summary>
    internal struct SyncAsk { public uint Aircraft; public uint Stations; }

    /// <summary>
    /// What a crew member's page wants from the jamming pods. From them to the host, which fills in the player, and on to the PC
    /// that flies the aircraft.
    /// </summary>
    internal struct SyncJam { public uint Aircraft; public uint Player; public bool On; public uint[] Targets; }

    /// <summary>What each pod is jamming, or 0. From the PC that flies the aircraft to the host, and on to the crew.</summary>
    internal struct SyncJammed { public uint Aircraft; public uint[] Pods; }

    internal static class Messages
    {
        /// <summary>Goes up whenever a message changes. PCs with different numbers leave each other alone.</summary>
        public const byte Protocol = 1;
        /// <summary>The same for screens alone, so the resources don't stop when only this changes. 0 is a PC that doesn't have them.</summary>
        public const byte Screens = 1;
        /// <summary>And the same for the jammer.</summary>
        public const byte Jammer = 1;
        /// <summary>More jamming pods or targets than this in one message are refused.</summary>
        public const int MostPods = 8;
        public const int CountermeasureBit = 31;
        /// <summary>More than any aircraft has. Anything longer is refused.</summary>
        public const int Most = 64;
        /// <summary>The same for a screen's state, in bytes.</summary>
        public const int MostState = 400;

        public static void Register()
        {
            Writer<SyncHello>.Write = (w, m) => { w.WriteByte(m.Protocol); w.WriteByte(m.Screens); w.WriteByte(m.Jammer); };
            Reader<SyncHello>.Read = r => new SyncHello { Protocol = r.ReadByte(), Screens = r.CanReadBytes(1) ? r.ReadByte() : (byte)0, Jammer = r.CanReadBytes(1) ? r.ReadByte() : (byte)0 };

            Writer<SyncJam>.Write = (w, m) => { w.WriteUInt32(m.Aircraft); w.WriteUInt32(m.Player); w.WriteByte(m.On ? (byte)1 : (byte)0); WriteIds(w, m.Targets); };
            Reader<SyncJam>.Read = r => new SyncJam { Aircraft = r.ReadUInt32(), Player = r.ReadUInt32(), On = r.ReadByte() == 1, Targets = ReadIds(r) };

            Writer<SyncJammed>.Write = (w, m) => { w.WriteUInt32(m.Aircraft); WriteIds(w, m.Pods); };
            Reader<SyncJammed>.Read = r => new SyncJammed { Aircraft = r.ReadUInt32(), Pods = ReadIds(r) };

            Writer<SyncScreen>.Write = (w, m) =>
            {
                w.WriteUInt32(m.Aircraft); w.WriteUInt32(m.Player); w.WriteByte(m.Seat);
                int length = Math.Min(m.State.Length, MostState);
                w.WriteByte((byte)(length >> 8)); w.WriteByte((byte)length); w.WriteBytes(m.State, 0, length);
            };
            Reader<SyncScreen>.Read = r =>
            {
                var read = new SyncScreen { Aircraft = r.ReadUInt32(), Player = r.ReadUInt32(), Seat = r.ReadByte() };
                int length = r.ReadByte() << 8 | r.ReadByte();
                if (length > MostState)
                    throw new FormatException("A shared message with an impossible length.");
                read.State = new byte[length];
                r.ReadBytes(read.State, 0, length);
                return read;
            };

            Writer<SyncPower>.Write = (w, m) => { w.WriteUInt32(m.Aircraft); w.WriteByte(m.Sequence); WriteFloat(w, m.Charge); WriteFloat(w, m.Shown); };
            Reader<SyncPower>.Read = r => new SyncPower { Aircraft = r.ReadUInt32(), Sequence = r.ReadByte(), Charge = ReadFloat(r), Shown = ReadFloat(r) };

            Writer<SyncStock>.Write = (w, m) =>
            {
                w.WriteUInt32(m.Aircraft); WriteFloat(w, m.Fuel); WriteFloat(w, m.ExtraCapacity); w.WriteUInt32(m.Quiet);
                WriteCounts(w, m.Weapons); WriteCounts(w, m.Countermeasures);
            };
            Reader<SyncStock>.Read = r => new SyncStock
            {
                Aircraft = r.ReadUInt32(), Fuel = ReadFloat(r), ExtraCapacity = ReadFloat(r), Quiet = r.ReadUInt32(),
                Weapons = ReadCounts(r), Countermeasures = ReadCounts(r),
            };

            Writer<SyncAsk>.Write = (w, m) => { w.WriteUInt32(m.Aircraft); w.WriteUInt32(m.Stations); };
            Reader<SyncAsk>.Read = r => new SyncAsk { Aircraft = r.ReadUInt32(), Stations = r.ReadUInt32() };
        }

        private static void WriteIds(NetworkWriter w, uint[] ids)
        {
            int length = Math.Min(ids.Length, MostPods);
            w.WriteByte((byte)length);
            for (int i = 0; i < length; i++)
                w.WriteUInt32(ids[i]);
        }

        private static uint[] ReadIds(NetworkReader r)
        {
            byte length = r.ReadByte();
            if (length > MostPods)
                throw new FormatException("A shared message with an impossible length.");
            var ids = new uint[length];
            for (int i = 0; i < length; i++)
                ids[i] = r.ReadUInt32();
            return ids;
        }

        private static void WriteFloat(NetworkWriter w, float value) => w.WriteUInt32((uint)BitConverter.SingleToInt32Bits(value));

        private static float ReadFloat(NetworkReader r) => BitConverter.Int32BitsToSingle((int)r.ReadUInt32());

        private static void WriteCounts(NetworkWriter w, int[][] groups)
        {
            w.WriteByte((byte)Math.Min(groups.Length, Most));
            for (int g = 0; g < groups.Length && g < Most; g++)
            {
                w.WriteByte((byte)Math.Min(groups[g].Length, Most));
                for (int i = 0; i < groups[g].Length && i < Most; i++)
                    w.WriteUInt32((uint)groups[g][i]);
            }
        }

        private static int[][] ReadCounts(NetworkReader r)
        {
            var groups = new int[Length(r)][];
            for (int g = 0; g < groups.Length; g++)
            {
                groups[g] = new int[Length(r)];
                for (int i = 0; i < groups[g].Length; i++)
                    groups[g][i] = (int)r.ReadUInt32();
            }
            return groups;
        }

        private static int Length(NetworkReader r)
        {
            byte length = r.ReadByte();
            return length <= Most ? length : throw new FormatException("A shared message with an impossible length.");
        }
    }
}
