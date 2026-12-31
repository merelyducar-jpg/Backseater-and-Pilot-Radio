using System;
using System.Collections.Generic;
using System.IO;
using PilotRadio;

namespace HelmetSound
{
    internal enum Piece : byte { Rush, In, Out, Gasp }

    /// <summary>
    /// The helmet's sounds: a rush of air that goes round and round, and single breaths in a mask. They're worked out here, from noise and filters.
    /// Recorded ones can take their place, as one packed file inside the mod. No game types in here.
    /// </summary>
    internal sealed class Bank
    {
        private const uint Mark = 0x314D4C48; // HLM1
        private readonly float[][][] _all = new float[4][][];

        private Bank() { }

        public float[] Rush => _all[0][0];
        public int Count(Piece piece) => _all[(int)piece].Length;

        /// <param name="which">From 0 to 1, any of them.</param>
        public float[] Pick(Piece piece, float which)
        {
            float[][] all = _all[(int)piece];
            return all[Math.Min(all.Length - 1, Math.Max(0, (int)(which * all.Length)))];
        }

        /// <summary>The recorded ones, or our own for a file that isn't there, isn't whole, or leaves one out. It takes a moment, so not on the game's thread.</summary>
        public static Bank Read(Stream? stream, int rate)
        {
            if (stream == null)
                return Make(rate);
            try
            {
                using var r = new BinaryReader(stream);
                if (r.ReadUInt32() != Mark)
                    return Make(rate);
                var all = new[] { new List<float[]>(), new List<float[]>(), new List<float[]>(), new List<float[]>() };
                int count = r.ReadUInt16();
                for (int i = 0; i < count; i++)
                {
                    int piece = r.ReadByte(), its = r.ReadInt32(), length = r.ReadInt32();
                    if (piece >= all.Length || its < 4000 || its > 48000 || length <= 0 || length > its * 30)
                        return Make(rate);
                    var clip = new float[length];
                    var part = new float[Codec.Samples];
                    for (int at = 0; at < length; at += Codec.Samples)
                    {
                        if (!Codec.Unpack(r.ReadBytes(Codec.Bytes), part))
                            return Make(rate);
                        Array.Copy(part, 0, clip, at, Math.Min(Codec.Samples, length - at));
                    }
                    all[piece].Add(At(clip, its, rate, piece == 0));
                }
                return Array.TrueForAll(all, clips => clips.Count > 0) ? Of(all) : Make(rate);
            }
            catch (Exception e) when (e is IOException || e is ArgumentException)
            {
                return Make(rate);
            }
        }

        /// <summary>For the tool that packs them.</summary>
        public static void Write(Stream stream, (Piece Piece, int Rate, float[] Clip)[] clips)
        {
            using var w = new BinaryWriter(stream);
            w.Write(Mark);
            w.Write((ushort)clips.Length);
            var part = new float[Codec.Samples];
            foreach ((Piece piece, int rate, float[] clip) in clips)
            {
                w.Write((byte)piece);
                w.Write(rate);
                w.Write(clip.Length);
                int index = 0;
                for (int at = 0; at < clip.Length; at += Codec.Samples)
                {
                    Array.Clear(part, 0, part.Length);
                    Array.Copy(clip, at, part, 0, Math.Min(Codec.Samples, clip.Length - at));
                    w.Write(Codec.Pack(part, ref index));
                }
            }
        }

        private static Bank Of(List<float[]>[] all)
        {
            var bank = new Bank();
            for (int i = 0; i < all.Length; i++)
                bank._all[i] = all[i].ToArray();
            return bank;
        }

        /// <summary>To the rate of the player's headset.</summary>
        /// <param name="round">It goes round, so what's before the beginning is the end.</param>
        private static float[] At(float[] clip, int its, int rate, bool round)
        {
            if (its == rate)
                return clip;
            int lead = Math.Min(clip.Length, 400), skip = (int)((long)lead * rate / its), length = (int)((long)clip.Length * rate / its);
            var up = new Resampler(its, rate);
            var before = new float[lead];
            if (round)
                Array.Copy(clip, clip.Length - lead, before, 0, lead);
            up.Write(before, 0, lead);
            up.Write(clip, 0, clip.Length);
            if (round)
                Array.Copy(clip, 0, before, 0, lead);
            up.Write(before, 0, lead);
            var all = new float[skip + length];
            up.Read(all, 0, all.Length);
            var result = new float[length];
            Array.Copy(all, skip, result, 0, length);
            return result;
        }

        /// <summary>All of them from noise and filters, about as loud as the recorded ones.</summary>
        public static Bank Make(int rate)
        {
            var dice = new Dice(7121u);
            float[] Noise(double seconds, double wanted, Func<double, double> size, params Filter[] filters)
            {
                var clip = new float[(int)(seconds * rate)];
                double sum = 0;
                for (int i = 0; i < clip.Length; i++)
                {
                    float x = dice.Next();
                    foreach (Filter filter in filters)
                        x = filter.Next(x);
                    clip[i] = x * (float)size(i / (double)rate);
                    sum += clip[i] * clip[i];
                }
                float gain = (float)(wanted / Math.Sqrt(sum / clip.Length + 1e-12));
                for (int i = 0; i < clip.Length; i++)
                    clip[i] *= gain;
                return clip;
            }
            Func<double, double> Swell(double seconds, double up) => t => Math.Pow(Math.Sin(Math.PI * Math.Pow(Math.Min(1.0, t / seconds), up)), 1.3);
            float[] rush = Noise(9.0, 0.085, t => 1.0, Filter.HighPass(rate, 80, 0.7), Filter.LowPass(rate, 420, 0.6), Filter.LowPass(rate, 1300, 0.6));
            // The end goes over into the beginning.
            int over = rate, length = rush.Length - over;
            var loop = new float[length];
            for (int i = 0; i < length; i++)
            {
                float k = i < over ? i / (float)over : 1f;
                loop[i] = rush[i] * (float)Math.Sqrt(k) + (k < 1f ? rush[length + i] * (float)Math.Sqrt(1f - k) : 0f);
            }
            float[] Breath(double seconds, double wanted, double up, double hz) => Noise(seconds, wanted, Swell(seconds, up), Filter.HighPass(rate, hz * 0.55, 0.7), Filter.LowPass(rate, hz * 1.9, 0.7));
            return Of(new[]
            {
                new List<float[]> { loop },
                new List<float[]> { Breath(1.15, 0.15, 0.8, 2600), Breath(1.25, 0.15, 0.7, 2500), Breath(1.2, 0.15, 0.85, 2700) },
                new List<float[]> { Breath(1.1, 0.15, 0.5, 1500), Breath(1.2, 0.15, 0.55, 1400) },
                new List<float[]> { Breath(0.7, 0.15, 0.6, 2300), Breath(0.6, 0.15, 0.55, 2400) },
            });
        }
    }
}
