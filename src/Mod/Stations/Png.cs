using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace CrewStations
{
    /// <summary>Reads one kind of PNG, the kind art tools write for a flat picture: 8 bits, with or without transparency, not interlaced.</summary>
    internal static class Png
    {
        private static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };

        /// <returns>Red, green, blue and alpha, the bottom row first, as the display's own drawings are.</returns>
        public static byte[] Read(byte[] file, int width, int height)
        {
            if (file.Length < Signature.Length || !file.Take(Signature.Length).SequenceEqual(Signature))
                throw new InvalidDataException("isn't a PNG");
            int at = Signature.Length, channels = 0;
            using var packed = new MemoryStream();
            for (string part = ""; part != "IEND";)
            {
                if (file.Length - at < 12)
                    throw new InvalidDataException("ends too early");
                uint length = Number(file, at);
                if (length > file.Length - at - 12)
                    throw new InvalidDataException("ends too early");
                int from = at + 8, size = (int)length;
                part = Encoding.ASCII.GetString(file, at + 4, 4);
                if (Check(file, at + 4, size + 4) != Number(file, from + size))
                    throw new InvalidDataException("is damaged");
                if (at == Signature.Length)
                {
                    if (part != "IHDR" || size != 13)
                        throw new InvalidDataException("has no header");
                    if (Number(file, from) != width || Number(file, from + 4) != height)
                        throw new InvalidDataException($"is {Number(file, from)} x {Number(file, from + 4)} pixels and has to be {width} x {height}");
                    channels = file[from + 9] == 2 ? 3 : file[from + 9] == 6 ? 4 : 0;
                    if (channels == 0 || file[from + 8] != 8 || file[from + 10] != 0 || file[from + 11] != 0 || file[from + 12] != 0)
                        throw new InvalidDataException("has to be 8-bit RGB or RGBA, not interlaced");
                }
                else if (part == "IDAT")
                    packed.Write(file, from, size);
                else if (part != "IEND" && part != "PLTE" && (file[at + 4] & 0x20) == 0)
                    throw new InvalidDataException("has a part this can't read");
                at = from + size + 4;
            }
            return Unpack(packed.ToArray(), width, height, channels);
        }

        private static byte[] Unpack(byte[] packed, int width, int height, int channels)
        {
            if (packed.Length < 3 || (packed[0] & 15) != 8 || ((packed[0] << 8) | packed[1]) % 31 != 0 || (packed[1] & 0x20) != 0)
                throw new InvalidDataException("has no picture in it");
            using var rows = new DeflateStream(new MemoryStream(packed, 2, packed.Length - 2), CompressionMode.Decompress);
            int wide = width * channels;
            byte[] row = new byte[wide], before = new byte[wide], pixels = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
            {
                int filter = rows.ReadByte();
                for (int have = 0; have < wide;)
                {
                    int more = filter < 0 ? 0 : rows.Read(row, have, wide - have);
                    if (more <= 0)
                        throw new InvalidDataException("has too few rows");
                    have += more;
                }
                if (filter > 4)
                    throw new InvalidDataException("is damaged");
                for (int i = 0; i < wide; i++)
                {
                    int left = i < channels ? 0 : row[i - channels], up = before[i], corner = i < channels ? 0 : before[i - channels];
                    row[i] += (byte)(filter == 0 ? 0 : filter == 1 ? left : filter == 2 ? up : filter == 3 ? (left + up) / 2 : Nearest(left, up, corner));
                }
                int to = (height - 1 - y) * width * 4;
                for (int x = 0; x < width; x++)
                {
                    pixels[to + x * 4] = row[x * channels];
                    pixels[to + x * 4 + 1] = row[x * channels + 1];
                    pixels[to + x * 4 + 2] = row[x * channels + 2];
                    pixels[to + x * 4 + 3] = channels == 4 ? row[x * channels + 3] : (byte)255;
                }
                (row, before) = (before, row);
            }
            if (rows.ReadByte() >= 0)
                throw new InvalidDataException("has too many rows");
            return pixels;
        }

        private static int Nearest(int left, int up, int corner)
        {
            int l = Math.Abs(up - corner), u = Math.Abs(left - corner), c = Math.Abs(left + up - 2 * corner);
            return l <= u && l <= c ? left : u <= c ? up : corner;
        }

        private static uint Number(byte[] from, int at) => (uint)((from[at] << 24) | (from[at + 1] << 16) | (from[at + 2] << 8) | from[at + 3]);

        /// <summary>The checksum at the end of every part of a PNG.</summary>
        private static uint Check(byte[] data, int from, int length)
        {
            uint sum = uint.MaxValue;
            for (int i = from; i < from + length; i++)
            {
                sum ^= data[i];
                for (int bit = 0; bit < 8; bit++)
                    sum = (sum & 1) != 0 ? 0xEDB88320u ^ (sum >> 1) : sum >> 1;
            }
            return ~sum;
        }
    }

    /// <summary>Just enough JSON for one short list. Strict: a slip in the list has to be found, not guessed around.</summary>
    internal static class Json
    {
        public static object? Read(string text)
        {
            int at = 0;
            object? value = Value(text, ref at, 0);
            Skip(text, ref at);
            return at == text.Length ? value : throw Wrong(text, at);
        }

        private static object? Value(string text, ref int at, int deep)
        {
            Skip(text, ref at);
            if (at >= text.Length || deep > 8)
                throw Wrong(text, at);
            char first = text[at];
            if (first == '"')
                return Quoted(text, ref at);
            if (first == '{')
            {
                var named = new Dictionary<string, object?>(StringComparer.Ordinal);
                for (at++; !Ends(text, ref at, '}', named.Count > 0);)
                {
                    Skip(text, ref at);
                    int from = at;
                    string name = Quoted(text, ref at);
                    if (named.ContainsKey(name))
                        throw Wrong(text, from);
                    Expect(text, ref at, ':');
                    named[name] = Value(text, ref at, deep + 1);
                }
                return named;
            }
            if (first == '[')
            {
                var list = new List<object?>();
                for (at++; !Ends(text, ref at, ']', list.Count > 0);)
                    list.Add(Value(text, ref at, deep + 1));
                return list;
            }
            int start = at;
            while (at < text.Length && (char.IsLetterOrDigit(text[at]) || text[at] == '-' || text[at] == '+' || text[at] == '.'))
                at++;
            string word = text.Substring(start, at - start);
            return word == "true" ? true : word == "false" ? false : word == "null" ? (object?)null
                : word.Length > 0 && word.All(c => (c >= '0' && c <= '9') || "+-.eE".IndexOf(c) >= 0) && double.TryParse(word, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out double number) ? number : throw Wrong(text, start);
        }

        /// <summary>At the end of an object or list, or past the comma before its next item.</summary>
        private static bool Ends(string text, ref int at, char end, bool any)
        {
            Skip(text, ref at);
            if (at < text.Length && text[at] == end)
            {
                at++;
                return true;
            }
            if (any)
                Expect(text, ref at, ',');
            return false;
        }

        private static string Quoted(string text, ref int at)
        {
            if (at >= text.Length || text[at] != '"')
                throw Wrong(text, at);
            var made = new StringBuilder();
            for (at++; ; at++)
            {
                if (at >= text.Length || text[at] < ' ')
                    throw Wrong(text, at);
                if (text[at] == '"')
                    break;
                if (text[at] != '\\')
                {
                    made.Append(text[at]);
                    continue;
                }
                int which = ++at < text.Length ? "\"\\/bfnrt".IndexOf(text[at]) : -1;
                if (which >= 0)
                    made.Append("\"\\/\b\f\n\r\t"[which]);
                else if (at + 4 < text.Length && text[at] == 'u' && int.TryParse(text.Substring(at + 1, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int code))
                {
                    made.Append((char)code);
                    at += 4;
                }
                else
                    throw Wrong(text, at);
            }
            at++;
            return made.ToString();
        }

        private static void Expect(string text, ref int at, char what)
        {
            Skip(text, ref at);
            if (at >= text.Length || text[at] != what)
                throw Wrong(text, at);
            at++;
        }

        private static void Skip(string text, ref int at)
        {
            while (at < text.Length && (text[at] == ' ' || text[at] == '\t' || text[at] == '\n' || text[at] == '\r'))
                at++;
        }

        private static InvalidDataException Wrong(string text, int at) => new InvalidDataException($"the list isn't valid JSON at line {text.Take(at).Count(c => c == '\n') + 1}");
    }
}
