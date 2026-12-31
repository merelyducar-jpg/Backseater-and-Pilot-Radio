using System;
using System.Collections.Generic;

namespace CrewStations
{
    /// <summary>
    /// The lettering of the game's own instruments, as its table in memory has it: for each letter a small field that says how far
    /// every point is from the letter's edge. It's read from the running game, so none of it is in this plugin. No game types.
    /// </summary>
    internal sealed class LetterTable
    {
        public readonly struct Cut
        {
            /// <summary>Where the letter is in the table, from its lower left corner.</summary>
            public readonly int X, Y, Wide, High;

            /// <summary>The same letter on a line of text: how wide and high, and from the start and the base line to its left and its top.</summary>
            public readonly float Across, Up, Left, Top;

            public Cut(int x, int y, int wide, int high, float across, float up, float left, float top) { X = x; Y = y; Wide = wide; High = high; Across = across; Up = up; Left = left; Top = top; }
        }

        private readonly byte[] _field;
        private readonly int _width, _height;
        private readonly float _slope;
        private readonly Dictionary<char, Cut> _cuts;

        /// <summary>From one letter to the next, as parts of a capital's height: as it's written, and the closest that the game has it.</summary>
        private readonly float _step, _close;

        /// <param name="field">One byte for each point, the bottom row first. Half of 255 is the edge.</param>
        /// <param name="slope">How many points of the table it takes from nothing to everything.</param>
        public LetterTable(byte[] field, int width, int height, float slope, Dictionary<char, Cut> cuts, float step, float close)
        {
            (_field, _width, _height, _slope, _cuts, _step, _close) = (field, width, height, slope, cuts, step, close);
        }

        /// <summary>As the pages use it, or null if it isn't what it should be. Then they keep their own lettering.</summary>
        /// <param name="own">The pages' own, for the few signs that this one doesn't have.</param>
        public Letters? Read(Letters own)
        {
            if (_field.Length < _width * _height || !_cuts.TryGetValue('H', out Cut tall) || !(tall.Up > 4f) || !(_slope > 0f) || !(_close >= 0.6f && _step >= _close && _step < 1.4f))
                return null;
            const int cell = Letters.Cell, wide = cell * Letters.Columns;
            float scale = Letters.Capital / tall.Up, advance = _step * Letters.Capital, from = (cell - advance) / 2f, line = Letters.Middle + Letters.Capital / 2f;
            var ink = new byte[wide * cell * Letters.Rows];
            int missing = 0;
            for (int at = 1; at < Letters.Columns * Letters.Rows; at++)
            {
                char letter = Letters.At(at);
                int left = at % Letters.Columns * cell, top = at / Letters.Columns * cell;
                bool has = _cuts.TryGetValue(letter, out Cut cut) && cut.Wide > 0 && cut.High > 0 && cut.Across > 0f && cut.Up > 0f && cut.X >= 0 && cut.Y >= 0 && cut.X + cut.Wide <= _width && cut.Y + cut.High <= _height;
                if (!has)
                    missing++;
                for (int y = 0; y < cell; y++)
                    for (int x = 0; x < cell; x++)
                        ink[(top + y) * wide + left + x] = has ? Cover(cut, (x + 0.5f - from) / scale, (line - y - 0.5f) / scale, scale) : own.Point(letter, x, y);
            }
            if (missing > 4)
                return null;
            var made = new Letters(ink, _step * Letters.Capital, _close * Letters.Capital);
            // A table that was read wrongly gives blots or nothing at all.
            foreach (char letter in "AHXE08")
            {
                (float l, float r, float t, float b) = made.InkOf(letter);
                float covered = made.Cover(letter, l, r, t, b);
                if (Math.Abs(b - t - Letters.Capital) > 2.5f || r - l < 9f || r - l > advance + 2f || covered < 40f || covered > 215f)
                    return null;
            }
            // The H has two legs and nothing between them above its bar. Noise doesn't.
            (float from1, float to1, float top1, _) = made.InkOf('H');
            float third = (to1 - from1) / 3f, high = top1 + Letters.Capital / 3f;
            if (made.Cover('H', from1, from1 + third, top1, high) < 1.8f * made.Cover('H', from1 + third, to1 - third, top1, high) + 30f)
                return null;
            return made;
        }

        /// <summary>How much of a point on the line of text is ink.</summary>
        private byte Cover(in Cut cut, float along, float up, float scale)
        {
            // From the letter's lower left corner, in the table's own points. It has some room around each letter.
            float x = cut.X + (along - cut.Left) * cut.Wide / cut.Across - 0.5f, y = cut.Y + (up - (cut.Top - cut.Up)) * cut.High / cut.Up - 0.5f, room = _slope - 1f;
            if (x < cut.X - room || y < cut.Y - room || x > cut.X + cut.Wide + room || y > cut.Y + cut.High + room)
                return 0;
            int u = (int)Math.Floor(x), v = (int)Math.Floor(y);
            float across = x - u, over = y - v;
            float value = ((Of(u, v) * (1f - across) + Of(u + 1, v) * across) * (1f - over) + (Of(u, v + 1) * (1f - across) + Of(u + 1, v + 1) * across) * over) / 255f;
            return (byte)(Math.Max(0f, Math.Min(1f, 0.5f + (value - 0.5f) * _slope * scale)) * 255f + 0.5f);
        }

        private float Of(int x, int y) => x < 0 || y < 0 || x >= _width || y >= _height ? 0f : _field[y * _width + x];
    }
}
