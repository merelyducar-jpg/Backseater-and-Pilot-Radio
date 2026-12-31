using System;

namespace PilotRadio
{
    /// <summary>
    /// IMA ADPCM, four bits a sample. Every packet starts from its own numbers, so a lost one is only a gap and never spoils the
    /// next. 64 kbit/s while someone talks, and nothing while nobody does.
    /// </summary>
    internal static class Codec
    {
        /// <summary>40 ms.</summary>
        public const int Samples = 640;
        public const int Bytes = 3 + Samples / 2;

        private static readonly int[] Steps =
        {
            7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118, 130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337,
            371, 408, 449, 494, 544, 598, 658, 724, 796, 876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894,
            6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767,
        };
        private static readonly int[] Turn = { -1, -1, -1, -1, 2, 4, 6, 8 };

        /// <param name="index">Kept by whoever talks, from one packet to the next.</param>
        public static byte[] Pack(float[] samples, ref int index)
        {
            var bytes = new byte[Bytes];
            int value = Whole(samples[0]);
            bytes[0] = (byte)value; bytes[1] = (byte)(value >> 8); bytes[2] = (byte)index;
            for (int i = 0; i < Samples; i++)
            {
                int step = Steps[index], off = Whole(samples[i]) - value, code = 0;
                if (off < 0) { code = 8; off = -off; }
                if (off >= step) { code |= 4; off -= step; }
                if (off >= step >> 1) { code |= 2; off -= step >> 1; }
                if (off >= step >> 2) code |= 1;
                value = Follow(value, step, code);
                index = Math.Max(0, Math.Min(88, index + Turn[code & 7]));
                bytes[3 + i / 2] |= (byte)(i % 2 == 0 ? code : code << 4);
            }
            return bytes;
        }

        /// <returns>False for something that can't be a packet of ours.</returns>
        public static bool Unpack(byte[] bytes, float[] samples)
        {
            if (bytes.Length != Bytes || bytes[2] > 88)
                return false;
            int value = (short)(bytes[0] | bytes[1] << 8), index = bytes[2];
            for (int i = 0; i < Samples; i++)
            {
                int code = i % 2 == 0 ? bytes[3 + i / 2] & 15 : bytes[3 + i / 2] >> 4;
                value = Follow(value, Steps[index], code);
                index = Math.Max(0, Math.Min(88, index + Turn[code & 7]));
                samples[i] = value / 32768f;
            }
            return true;
        }

        private static int Follow(int value, int step, int code)
        {
            int by = step >> 3;
            if ((code & 4) != 0) by += step;
            if ((code & 2) != 0) by += step >> 1;
            if ((code & 1) != 0) by += step >> 2;
            return Math.Max(-32768, Math.Min(32767, (code & 8) != 0 ? value - by : value + by));
        }

        private static int Whole(float sample) => (int)(Sound.Clamp(sample, -1f, 1f) * 32767f);
    }
}
