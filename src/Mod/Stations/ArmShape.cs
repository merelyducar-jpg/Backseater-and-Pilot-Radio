using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace CrewStations
{
    /// <summary>One material of the arm: its colour as light, not as a picture has it, how it shines, and its triangles.</summary>
    internal sealed class ArmPart
    {
        public string Name = "";
        public float Red, Green, Blue, Metal, Smooth;

        /// <summary>Three points in turn for each triangle.</summary>
        public int[] Corners = Array.Empty<int>();
    }

    /// <summary>
    /// The arm for the screens beside a seat, packed from its model: places in metres in the cockpit part that the seat was measured
    /// in, and the way the surface faces at each.
    /// </summary>
    internal sealed class ArmShape
    {
        public Spot[] Points = Array.Empty<Spot>(), Ways = Array.Empty<Spot>();
        public readonly List<ArmPart> Parts = new List<ArmPart>();

        /// <summary>Unpacked once and kept. It takes long enough to be noticed, and nobody changes one.</summary>
        private static readonly Dictionary<string, ArmShape> Loaded = new Dictionary<string, ArmShape>();

        public static ArmShape Load(string name)
        {
            lock (Loaded)
            {
                if (!Loaded.TryGetValue(name, out ArmShape shape))
                    Loaded[name] = shape = Read(name);
                return shape;
            }
        }

        private static ArmShape Read(string name)
        {
            using Stream packed = typeof(ArmShape).Assembly.GetManifestResourceStream(name) ?? throw new InvalidDataException($"{name} isn't in the plugin");
            using var from = new BinaryReader(new DeflateStream(packed, CompressionMode.Decompress), Encoding.ASCII);
            if (Encoding.ASCII.GetString(from.ReadBytes(4)) != "CSA2")
                throw new InvalidDataException($"{name} isn't an arm");
            int count = (int)from.ReadUInt32();
            if (count < 3 || count > 65535)
                throw new InvalidDataException($"{name} has {count} points");
            float[] least = new float[3], step = new float[3], at = new float[count * 3], way = new float[count * 3];
            foreach (float[] three in new[] { least, step })
                for (int i = 0; i < 3; i++)
                    three[i] = from.ReadSingle();
            for (int axis = 0; axis < 3; axis++)
                for (int i = 0; i < count; i++)
                    at[i * 3 + axis] = least[axis] + step[axis] * from.ReadUInt16();
            for (int axis = 0; axis < 3; axis++)
                for (int i = 0; i < count; i++)
                    way[i * 3 + axis] = from.ReadSByte() / 127f;
            var shape = new ArmShape { Points = new Spot[count], Ways = new Spot[count] };
            for (int i = 0; i < count; i++)
            {
                shape.Points[i] = new Spot(at[i * 3], at[i * 3 + 1], at[i * 3 + 2]);
                var faces = new Spot(way[i * 3], way[i * 3 + 1], way[i * 3 + 2]);
                shape.Ways[i] = faces * (1f / Math.Max(1e-3f, faces.Length));
            }
            for (int parts = (int)from.ReadUInt32(); parts > 0; parts--)
            {
                var part = new ArmPart
                {
                    Name = Encoding.ASCII.GetString(from.ReadBytes(from.ReadByte())),
                    Red = from.ReadSingle(), Green = from.ReadSingle(), Blue = from.ReadSingle(), Metal = from.ReadSingle(), Smooth = from.ReadSingle(),
                };
                part.Corners = new int[from.ReadUInt32()];
                for (int i = 0; i < part.Corners.Length; i++)
                    if ((part.Corners[i] = from.ReadUInt16()) >= count)
                        throw new InvalidDataException($"{name} is damaged");
                shape.Parts.Add(part);
            }
            return shape;
        }
    }
}
