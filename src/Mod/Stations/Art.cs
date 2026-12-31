using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace CrewStations
{
    /// <summary>A small picture with see-through parts, rows from the top.</summary>
    internal sealed class Tile
    {
        public readonly int Width, Height;

        /// <summary>Red, green, blue, alpha.</summary>
        public readonly byte[] Pixels;

        /// <summary>Cuts it out of a larger one that has its bottom row first.</summary>
        public Tile(byte[] sheet, int sheetWidth, int left, int top, int width, int height)
        {
            Width = width;
            Height = height;
            Pixels = new byte[width * height * 4];
            int rows = sheet.Length / 4 / sheetWidth;
            for (int y = 0; y < height; y++)
                Buffer.BlockCopy(sheet, ((rows - 1 - top - y) * sheetWidth + left) * 4, Pixels, y * width * 4, width * 4);
        }
    }

    internal enum Cap { Plain, Lit, Refused, Pointer, Held, Dark }

    /// <summary>
    /// What the pages are drawn with that isn't a line or a box: the art team's lettering and symbols, which are compiled into the
    /// plugin, and in the game the lettering of its own instruments in place of the first. No game or Unity types. Read once, by
    /// whichever drawing thread is first to need it.
    /// </summary>
    internal sealed class Art
    {
        public const string Revision = "d2-r2";

        private const int Cell = 64;

        private static readonly Lazy<Art> Read = new Lazy<Art>(() => new Art());

        public static Art Now => Read.Value;

        private static volatile Letters? _given;

        /// <summary>The game's own lettering is in use.</summary>
        public static bool Given => _given != null;

        /// <summary>From the next page on every text is written with these. Null gives the pages their own back.</summary>
        public static void Give(Letters? letters) => _given = letters;

        private readonly Letters _own;

        public Letters Letters => _given ?? _own;

        public readonly Tile OwnAircraft;

        private Art()
        {
            _own = new Letters(Picture("glyphs.png", Letters.Cell * Letters.Columns, Letters.Cell * Letters.Rows));
            OwnAircraft = new Tile(Picture("symbols.png", 8 * Cell, Cell), 8 * Cell, 0, 0, Cell, Cell);
        }

        private static byte[] Picture(string name, int width, int height)
        {
            using Stream from = typeof(Art).Assembly.GetManifestResourceStream(name) ?? throw new InvalidDataException($"{name} isn't in the plugin");
            var data = new byte[from.Length];
            for (int have = 0; have < data.Length;)
            {
                int more = from.Read(data, have, data.Length - have);
                if (more <= 0)
                    throw new InvalidDataException($"{name} ends too early");
                have += more;
            }
            return Png.Read(data, width, height);
        }
    }

    /// <summary>
    /// The project's own instrument lettering, from the art team's sheet of white letters: ASCII and the degree sign. How
    /// wide each letter is gets measured in the sheet, so nothing about the letters is written down twice.
    /// </summary>
    internal sealed class Letters
    {
        public const int Cell = 48, Columns = 16, Rows = 6;

        /// <summary>In the sheet: how high a capital is, and where its middle is in the cell.</summary>
        public const float Capital = 24f, Middle = 23f;

        /// <summary>In the sheet: the space between two letters, and the least room for one, so a point or a colon isn't cramped.</summary>
        private const float Between = 3.6f, Least = 6.6f;

        /// <summary>The space between two letters of this lettering, and how small it may get before the letters are squeezed.</summary>
        private readonly float _gap = Between, _closest = Between;

        /// <summary>Text is squeezed to fit, but never to less than this share of its width.</summary>
        private const float Tightest = 0.75f;

        private readonly byte[] _ink;
        private readonly (float Left, float Right, float Top, float Bottom)[] _edges = new (float, float, float, float)[Columns * Rows];
        private readonly float[] _room = new float[Columns * Rows], _lead = new float[Columns * Rows];

        /// <param name="sheet">Red, green, blue and alpha, the bottom row first. Only the alpha counts.</param>
        public Letters(byte[] sheet)
        {
            const int wide = Cell * Columns, high = Cell * Rows;
            _ink = new byte[wide * high];
            for (int y = 0; y < high; y++)
                for (int x = 0; x < wide; x++)
                    _ink[y * wide + x] = sheet[((high - 1 - y) * wide + x) * 4 + 3];
            float digit = 0f;
            for (int at = 0; at < _edges.Length; at++)
            {
                _edges[at] = Edges(at);
                _room[at] = at == 0 ? 2.2f * Between : Math.Max(Least, _edges[at].Right - _edges[at].Left);
                if (at >= '0' - 32 && at <= '9' - 32)
                    digit = Math.Max(digit, _room[at]);
            }
            // All digits are as wide as the widest, so a number that changes doesn't dance.
            for (int at = '0' - 32; at <= '9' - 32; at++)
                _room[at] = digit;
            for (int at = 0; at < _lead.Length; at++)
                _lead[at] = (_room[at] - (_edges[at].Right - _edges[at].Left)) / 2f;
        }

        /// <summary>A lettering in which every letter takes the same room, as a typewriter has it.</summary>
        /// <param name="ink">How much of each point is covered, the top row first. Each letter's room is in the middle of its cell.</param>
        /// <param name="step">From one letter to the next in the sheet's pixels, and the least that it may be.</param>
        public Letters(byte[] ink, float step, float close)
        {
            _ink = ink;
            for (int at = 0; at < _edges.Length; at++)
                _edges[at] = Edges(at);
            float widest = _edges['H' - 32].Right - _edges['H' - 32].Left;
            _gap = Math.Max(0f, step - widest);
            _closest = Math.Max(0f, close - widest);
            for (int at = 0; at < _edges.Length; at++)
            {
                _room[at] = step - _gap;
                _lead[at] = _edges[at].Left - (Cell - step) / 2f - _gap / 2f;
            }
        }

        /// <summary>The letter in that place of the sheet, and how much of one point of its cell is covered.</summary>
        internal static char At(int place) => place == 95 ? '\u00B0' : (char)(place + 32);

        internal byte Point(char letter, int x, int y) => _ink[(Of(letter) / Columns * Cell + y) * Cell * Columns + Of(letter) % Columns * Cell + x];

        public static bool Has(char letter) => (letter >= ' ' && letter <= '~') || letter == '\u00B0';

        /// <summary>From the start of this letter to the start of the next, for capitals this high.</summary>
        /// <param name="tighter">How much less than usual there is between two letters, in the sheet's pixels.</param>
        public float Step(char letter, float size, float tighter = 0f) => (_room[Of(letter)] + _gap - tighter) * size / Capital;

        public float Measure(string text, float size, float tighter = 0f)
        {
            float width = 0f;
            foreach (char letter in text)
                width += Step(letter, size, tighter);
            return Math.Max(0f, width - (_gap - tighter) * size / Capital);
        }

        public float Fit(ref string text, float size, float room) => Fit(ref text, size, room, out _);

        /// <summary>How much narrower a text has to be for its room. If that isn't enough it loses its end, but not a count such as X12.</summary>
        /// <param name="tighter">First the letters come closer together, as far as this lettering allows. That's before they get narrower.</param>
        public float Fit(ref string text, float size, float room, out float tighter)
        {
            tighter = 0f;
            float width = Measure(text, size);
            if (width <= room)
                return 1f;
            if (text.Length > 1 && _gap > _closest)
            {
                // In steps here too, so that a number that changes doesn't move.
                float needed = (width - room) * Capital / size / (text.Length - 1), most = _gap - _closest;
                tighter = Math.Min(most, (float)Math.Ceiling(needed / most * 4f) * most / 4f);
                width = Measure(text, size, tighter);
                if (width <= room)
                    return 1f;
            }
            if (width * Tightest > room)
            {
                int count = text.LastIndexOf(" X", StringComparison.Ordinal), keep = text.Length;
                for (int i = count + 2; count >= 0 && i < text.Length; i++)
                    if (!char.IsDigit(text[i]) || count + 2 == text.Length)
                        count = -1;
                string end = count > 0 ? text.Substring(count) : "", start = count > 0 ? text.Substring(0, count) : text;
                for (keep = start.Length - 1; keep > 1 && Measure(text = start.Substring(0, keep).TrimEnd() + "." + end, size, tighter) * Tightest > room;)
                    keep--;
                width = Measure(text, size, tighter);
            }
            // In steps, so the letters cut for one squeezed text can be used for the next.
            return Math.Min(1f, (float)Math.Floor(room / width * 64f) / 64f);
        }

        /// <summary>Where a letter's ink begins and ends in its cell.</summary>
        public (float Left, float Right, float Top, float Bottom) InkOf(char letter) => _edges[Of(letter)];

        /// <summary>How far the ink begins after the start of the letter's room, in the sheet's pixels.</summary>
        public float Lead(char letter) => _lead[Of(letter)];

        /// <summary>How much of a small rectangle of a letter's cell is ink, 0 to 255. There is none outside the cell.</summary>
        public float Cover(char letter, float x0, float x1, float y0, float y1)
        {
            int at = Of(letter), left = at % Columns * Cell, top = at / Columns * Cell;
            float sum = 0f;
            for (int y = Math.Max(0, (int)Math.Floor(y0)); y < Math.Min(Cell, y1); y++)
                for (int x = Math.Max(0, (int)Math.Floor(x0)); x < Math.Min(Cell, x1); x++)
                    sum += _ink[(top + y) * Cell * Columns + left + x] * (Math.Min(x + 1, x1) - Math.Max(x, x0)) * (Math.Min(y + 1, y1) - Math.Max(y, y0));
            return sum / ((x1 - x0) * (y1 - y0));
        }

        /// <summary>
        /// Capitals without accents, as far as this lettering goes. A player's name in another script can't be written, so
        /// then it's the other text, such as the name of their seat.
        /// </summary>
        public static string Plain(string? text, string otherwise, int longest = 40)
        {
            var kept = new StringBuilder();
            int lost = 0;
            foreach (char letter in (text ?? "").Normalize(NormalizationForm.FormD).ToUpperInvariant())
            {
                if (CharUnicodeInfo.GetUnicodeCategory(letter) == UnicodeCategory.NonSpacingMark)
                    continue;
                char plain = char.IsWhiteSpace(letter) ? ' ' : letter == '\u00D7' ? 'X' : letter == '\u2212' || letter == '\u2013' || letter == '\u2014' ? '-' : letter == '\u2019' ? '\'' : letter;
                if (Has(plain))
                    kept.Append(plain);
                else if (char.IsLetterOrDigit(plain) || char.IsSurrogate(plain))
                    lost++;
            }
            string result = kept.ToString().Trim();
            if (result.Length == 0 || lost > result.Length)
                return otherwise;
            return result.Length <= longest ? result : result.Substring(0, longest - 1).TrimEnd() + ".";
        }

        private static int Of(char letter) => letter == '\u00B0' ? 95 : letter >= ' ' && letter <= '~' ? letter - 32 : '?' - 32;

        /// <summary>To a fraction of a pixel, from how much of the outermost columns and rows is covered.</summary>
        private (float, float, float, float) Edges(int at)
        {
            int left = at % Columns * Cell, top = at / Columns * Cell;
            var across = new float[Cell];
            var down = new float[Cell];
            for (int y = 0; y < Cell; y++)
                for (int x = 0; x < Cell; x++)
                {
                    float ink = _ink[(top + y) * Cell * Columns + left + x] / 255f;
                    across[x] = Math.Max(across[x], ink);
                    down[y] = Math.Max(down[y], ink);
                }
            (float From, float To) Ends(float[] ink)
            {
                int first = Array.FindIndex(ink, one => one > 0.1f), last = Array.FindLastIndex(ink, one => one > 0.1f);
                return first < 0 ? (0f, 0f) : (first + 1 - ink[first], last + ink[last]);
            }
            (float x0, float x1) = Ends(across);
            (float y0, float y1) = Ends(down);
            return (x0, x1, y0, y1);
        }
    }
}
