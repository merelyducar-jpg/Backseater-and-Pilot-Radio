using Mirage.Serialization;

namespace PilotRadio
{
    /// <summary>Host first, then answered. Nothing else is sent to a PC that hasn't answered, so players without the mod are left alone.</summary>
    internal struct RadioHello { public byte Protocol; }

    /// <summary>To the host: the flight this player listened to in 0.2.0. Since 0.6.0 it says that this PC knows the list below, which a host without it takes in good part.</summary>
    internal struct RadioTune { public byte Flight; }

    /// <summary>From the host, to those who know it: every player in the match who has the radio.</summary>
    internal struct RadioList { public uint[] Players; }

    /// <summary>40 ms of someone's voice. To the host, which fills in who and where from, and on to everyone it's for.</summary>
    internal struct RadioVoice
    {
        public uint Talker, Aircraft;
        public Net Net;
        /// <summary>Goes up with every call, and the other with every packet in it.</summary>
        public ushort Call, Number;
        public bool End;
        public byte[] Sound;
    }

    internal static class Messages
    {
        /// <summary>Goes up whenever a message changes. PCs with different numbers leave each other alone.</summary>
        public const byte Protocol = 1;

        public static void Register()
        {
            Writer<RadioHello>.Write = (w, m) => w.WriteByte(m.Protocol);
            Reader<RadioHello>.Read = r => new RadioHello { Protocol = r.ReadByte() };
            Writer<RadioTune>.Write = (w, m) => w.WriteByte(m.Flight);
            Reader<RadioTune>.Read = r => new RadioTune { Flight = r.ReadByte() };
            Writer<RadioList>.Write = (w, m) =>
            {
                int count = System.Math.Min(m.Players.Length, 255);
                w.WriteByte((byte)count);
                for (int i = 0; i < count; i++)
                    w.WriteUInt32(m.Players[i]);
            };
            Reader<RadioList>.Read = r =>
            {
                var players = new uint[r.ReadByte()];
                for (int i = 0; i < players.Length; i++)
                    players[i] = r.ReadUInt32();
                return new RadioList { Players = players };
            };
            Writer<RadioVoice>.Write = (w, m) =>
            {
                w.WriteUInt32(m.Talker); w.WriteUInt32(m.Aircraft); w.WriteByte((byte)((byte)m.Net | (m.End ? 128 : 0)));
                w.WriteByte((byte)m.Call); w.WriteByte((byte)(m.Call >> 8)); w.WriteByte((byte)m.Number); w.WriteByte((byte)(m.Number >> 8));
                // Always the same length, so there's none to lie about.
                w.WriteBytes(m.Sound, 0, Codec.Bytes);
            };
            Reader<RadioVoice>.Read = r =>
            {
                var read = new RadioVoice { Talker = r.ReadUInt32(), Aircraft = r.ReadUInt32() };
                byte kind = r.ReadByte();
                read.Net = (Net)(kind & 127);
                read.End = (kind & 128) != 0;
                read.Call = (ushort)(r.ReadByte() | r.ReadByte() << 8);
                read.Number = (ushort)(r.ReadByte() | r.ReadByte() << 8);
                read.Sound = new byte[Codec.Bytes];
                r.ReadBytes(read.Sound, 0, Codec.Bytes);
                return read;
            };
        }
    }
}
