using System;
using System.Collections.Generic;

namespace CrewStations
{
    internal readonly struct Ink
    {
        public readonly byte R, G, B, A;

        public Ink(byte r, byte g, byte b, byte a = 255) { R = r; G = g; B = b; A = a; }

        public Ink Fade(float share) => new Ink(R, G, B, (byte)(A * Math.Max(0f, Math.Min(1f, share)) + 0.5f));
    }

    internal enum Align { Left, Middle, Right }

    /// <summary>
    /// Draws lines, shapes, pictures and text into memory, without Unity, so every page can be drawn and looked at outside the game.
    /// Measured in pixels from the top left. Rows are kept bottom first, as Unity keeps a texture.
    /// </summary>
    internal sealed class Painter
    {
        public readonly int Width, Height;

        /// <summary>Red, green, blue, alpha.</summary>
        public readonly byte[] Pixels;

        private int _left, _top, _right, _bottom;
        private readonly Dictionary<(char, int, int, int, int), Glyph> _glyphs = new Dictionary<(char, int, int, int, int), Glyph>();

        /// <summary>The lettering that those were cut from.</summary>
        private Letters? _cutFrom;

        public Painter(int width, int height)
        {
            Width = width;
            Height = height;
            Pixels = new byte[width * height * 4];
            Unclip();
        }

        public void Clip(int x, int y, int width, int height)
        {
            _left = Math.Max(0, x);
            _top = Math.Max(0, y);
            _right = Math.Min(Width, x + width);
            _bottom = Math.Min(Height, y + height);
        }

        public void Unclip() => Clip(0, 0, Width, Height);

        /// <summary>Everything to one colour, which may be see-through.</summary>
        public void Clear(Ink ink)
        {
            Pixels[0] = ink.R;
            Pixels[1] = ink.G;
            Pixels[2] = ink.B;
            Pixels[3] = ink.A;
            for (int done = 4; done < Pixels.Length; done *= 2)
                Buffer.BlockCopy(Pixels, 0, Pixels, done, Math.Min(done, Pixels.Length - done));
        }

        public void Fill(float x, float y, float width, float height, Ink ink)
        {
            int left = Math.Max(_left, (int)Math.Round(x)), right = Math.Min(_right, (int)Math.Round(x + width));
            int top = Math.Max(_top, (int)Math.Round(y)), bottom = Math.Min(_bottom, (int)Math.Round(y + height));
            for (int row = top; row < bottom; row++)
                if (ink.A == 255)
                    Span(row, left, right, ink);
                else
                    for (int column = left; column < right; column++)
                        Blend(column, row, ink, 1f);
        }

        public void Line(float x0, float y0, float x1, float y1, float width, Ink ink)
        {
            float half = width / 2f, reach = half + 1f, dx = x1 - x0, dy = y1 - y0, square = dx * dx + dy * dy;
            int top = Math.Max(_top, (int)Math.Floor(Math.Min(y0, y1) - reach)), bottom = Math.Min(_bottom, (int)Math.Ceiling(Math.Max(y0, y1) + reach));
            float left = Math.Min(x0, x1) - reach, right = Math.Max(x0, x1) + reach;
            float slant = Math.Abs(dy) > 0.01f ? dx / dy : 0f, span = Math.Abs(dy) > 0.01f ? reach * (float)Math.Sqrt(square) / Math.Abs(dy) + 1f : 0f;
            for (int row = top; row < bottom; row++)
            {
                float from = left, to = right;
                if (span > 0f)
                {
                    float middle = x0 + (row + 0.5f - y0) * slant;
                    from = Math.Max(from, middle - span);
                    to = Math.Min(to, middle + span);
                }
                int first = Math.Max(_left, (int)Math.Floor(from)), last = Math.Min(_right, (int)Math.Ceiling(to));
                for (int column = first; column < last; column++)
                {
                    float cover = half + 0.5f - Away(column + 0.5f, row + 0.5f, x0, y0, dx, dy, square);
                    if (cover > 0f)
                        Blend(column, row, ink, Math.Min(1f, cover));
                }
            }
        }

        /// <summary>A line in pieces, the first one at its start. Only those that can be seen are drawn, however far away it ends.</summary>
        public void Dashed(float x0, float y0, float x1, float y1, float width, Ink ink, float dash, float gap)
        {
            float dx = x1 - x0, dy = y1 - y0, length = (float)Math.Sqrt(dx * dx + dy * dy), from = 0f, to = length, step = dash + gap;
            if (!(length > 0f) || length > 1e6f || !(step > 0f))
                return;
            void Within(float start, float way, float low, float high)
            {
                if (way == 0f)
                    to = start < low || start > high ? -1f : to;
                else
                {
                    float one = (low - start) / way * length, other = (high - start) / way * length;
                    from = Math.Max(from, Math.Min(one, other));
                    to = Math.Min(to, Math.Max(one, other));
                }
            }
            Within(x0, dx, _left - width, _right + width);
            Within(y0, dy, _top - width, _bottom + width);
            for (int i = (int)(from / step); i * step < to; i++)
            {
                float begin = i * step / length, end = Math.Min(length, i * step + dash) / length;
                Line(x0 + dx * begin, y0 + dy * begin, x0 + dx * end, y0 + dy * end, width, ink);
            }
        }

        /// <param name="xy">Across and down in turn.</param>
        public void Path(float width, Ink ink, params float[] xy)
        {
            for (int i = 0; i + 3 < xy.Length; i += 2)
                Line(xy[i], xy[i + 1], xy[i + 2], xy[i + 3], width, ink);
        }

        public void Frame(float x, float y, float width, float height, float line, Ink ink)
        {
            Fill(x, y, width, line, ink);
            Fill(x, y + height - line, width, line, ink);
            Fill(x, y + line, line, height - 2f * line, ink);
            Fill(x + width - line, y + line, line, height - 2f * line, ink);
        }

        /// <param name="dashes">How many dashes around, or 0 for a closed ring.</param>
        /// <param name="solid">The share of each dash that is drawn.</param>
        public void Ring(float x, float y, float radius, float width, Ink ink, int dashes = 0, float solid = 0.6f)
        {
            float reach = radius + width / 2f + 1f, inner = Math.Max(0f, radius - width / 2f - 1f);
            Around(x, y, reach, (column, row, away) =>
            {
                float cover = width / 2f + 0.5f - Math.Abs(away - radius);
                if (cover <= 0f)
                    return;
                if (dashes > 0)
                {
                    double turn = Math.Atan2(row + 0.5f - y, column + 0.5f - x) / (2.0 * Math.PI) + 1.0, part = turn * dashes % 1.0;
                    // From the middle of a dash, in pixels along the ring, so the ends are smooth too.
                    double along = Math.Abs(part - 0.5) * 2.0 * Math.PI * radius / dashes, edge = solid * Math.PI * radius / dashes;
                    cover *= (float)Math.Max(0.0, Math.Min(1.0, edge - along + 0.5));
                }
                Blend(column, row, ink, Math.Min(1f, cover));
            }, inner);
        }

        public void Disc(float x, float y, float radius, Ink ink) =>
            Around(x, y, radius + 1f, (column, row, away) => Blend(column, row, ink, Math.Min(1f, radius + 0.5f - away)), 0f);

        /// <summary>Part of a row in one colour that nothing shows through.</summary>
        private void Span(int row, int from, int to, Ink ink)
        {
            int at = ((Height - 1 - row) * Width + from) * 4;
            for (int column = from; column < to; column++, at += 4)
            {
                Pixels[at] = ink.R;
                Pixels[at + 1] = ink.G;
                Pixels[at + 2] = ink.B;
                Pixels[at + 3] = 255;
            }
        }

        /// <summary>A filled shape with straight sides and no corner that points inwards.</summary>
        /// <param name="xy">Its corners in turn, either way around.</param>
        public void Shape(Ink ink, params float[] xy)
        {
            int corners = xy.Length / 2;
            float left = xy[0], right = xy[0], top = xy[1], bottom = xy[1], area = 0f;
            for (int i = 0; i < corners; i++)
            {
                int next = (i + 1) % corners;
                left = Math.Min(left, xy[i * 2]);
                right = Math.Max(right, xy[i * 2]);
                top = Math.Min(top, xy[i * 2 + 1]);
                bottom = Math.Max(bottom, xy[i * 2 + 1]);
                area += xy[i * 2] * xy[next * 2 + 1] - xy[next * 2] * xy[i * 2 + 1];
            }
            for (int row = Math.Max(_top, (int)Math.Floor(top)); row < Math.Min(_bottom, Math.Ceiling(bottom)); row++)
                for (int column = Math.Max(_left, (int)Math.Floor(left)); column < Math.Min(_right, Math.Ceiling(right)); column++)
                {
                    float inside = float.MaxValue;
                    for (int i = 0; i < corners; i++)
                    {
                        int next = (i + 1) % corners;
                        float dx = xy[next * 2] - xy[i * 2], dy = xy[next * 2 + 1] - xy[i * 2 + 1], length = (float)Math.Sqrt(dx * dx + dy * dy);
                        if (length > 0f)
                            inside = Math.Min(inside, (dx * (row + 0.5f - xy[i * 2 + 1]) - dy * (column + 0.5f - xy[i * 2])) / length * (area < 0f ? -1f : 1f));
                    }
                    if (inside > -0.5f)
                        Blend(column, row, ink, Math.Min(1f, inside + 0.5f));
                }
        }

        /// <summary>The round attitude ball: sky above the horizon and earth below it, with a clean edge.</summary>
        /// <param name="up">How far the horizon is below the middle, in pixels.</param>
        /// <param name="turn">Degrees clockwise that the horizon is tilted.</param>
        public void Ball(float x, float y, float radius, float up, float turn, Ink sky, Ink ground)
        {
            float sine = (float)Math.Sin(turn * Math.PI / 180.0), cosine = (float)Math.Cos(turn * Math.PI / 180.0);
            Around(x, y, radius + 0.5f, (column, row, away) =>
            {
                float below = (row + 0.5f - y) * cosine - (column + 0.5f - x) * sine - up, share = Math.Max(0f, Math.Min(1f, below + 0.5f));
                Blend(column, row, new Ink(Mix(sky.R, ground.R, share), Mix(sky.G, ground.G, share), Mix(sky.B, ground.B, share)), Math.Min(1f, radius + 0.5f - away));
            }, 0f);
        }

        /// <summary>A square shape from elsewhere, turned about its middle.</summary>
        /// <param name="turn">Degrees clockwise.</param>
        /// <param name="broken">With gaps, for something that isn't where it was drawn any more, as far as anyone knows.</param>
        public void Turned(byte[] mask, int size, float x, float y, float turn, Ink ink, bool broken = false)
        {
            float sine = (float)Math.Sin(turn * Math.PI / 180.0), cosine = (float)Math.Cos(turn * Math.PI / 180.0), middle = size / 2f, reach = middle * 1.4143f;
            int top = Math.Max(_top, (int)Math.Floor(y - reach)), bottom = Math.Min(_bottom, (int)Math.Ceiling(y + reach));
            int left = Math.Max(_left, (int)Math.Floor(x - reach)), right = Math.Min(_right, (int)Math.Ceiling(x + reach));
            for (int row = top; row < bottom; row++)
                for (int column = left; column < right; column++)
                {
                    float across = column + 0.5f - x, down = row + 0.5f - y;
                    if (broken && ((column - (int)Math.Floor(x) + row - (int)Math.Floor(y)) % 7 + 7) % 7 < 3)
                        continue;
                    float from = across * cosine + down * sine + middle - 0.5f, at = down * cosine - across * sine + middle - 0.5f;
                    int u = (int)Math.Floor(from), v = (int)Math.Floor(at);
                    if (u < -1 || v < -1 || u >= size || v >= size)
                        continue;
                    float alongU = from - u, alongV = at - v;
                    float cover = (Of(mask, size, u, v) * (1f - alongU) + Of(mask, size, u + 1, v) * alongU) * (1f - alongV)
                                  + (Of(mask, size, u, v + 1) * (1f - alongU) + Of(mask, size, u + 1, v + 1) * alongU) * alongV;
                    if (cover > 1f)
                        Blend(column, row, ink, cover / 255f);
                }
        }

        private static float Of(byte[] mask, int size, int x, int y) => x < 0 || y < 0 || x >= size || y >= size ? 0f : mask[y * size + x];

        /// <summary>A shape from elsewhere, in one colour.</summary>
        /// <param name="mask">Rows from the top.</param>
        public void Stamp(byte[] mask, int width, int height, int left, int top, Ink ink)
        {
            for (int row = Math.Max(0, _top - top); row < height && top + row < _bottom; row++)
                for (int column = Math.Max(0, _left - left); column < width && left + column < _right; column++)
                {
                    byte cover = mask[row * width + column];
                    if (cover > 0)
                        Blend(left + column, top + row, ink, cover / 255f);
                }
        }

        /// <summary>A small picture turned about its middle.</summary>
        /// <param name="turn">Degrees clockwise.</param>
        public void Turned(Tile tile, float x, float y, float turn)
        {
            float sine = (float)Math.Sin(turn * Math.PI / 180.0), cosine = (float)Math.Cos(turn * Math.PI / 180.0), reach = Math.Max(tile.Width, tile.Height) * 0.7072f;
            int top = Math.Max(_top, (int)Math.Floor(y - reach)), bottom = Math.Min(_bottom, (int)Math.Ceiling(y + reach));
            int left = Math.Max(_left, (int)Math.Floor(x - reach)), right = Math.Min(_right, (int)Math.Ceiling(x + reach));
            for (int row = top; row < bottom; row++)
                for (int column = left; column < right; column++)
                {
                    float across = column + 0.5f - x, down = row + 0.5f - y;
                    float from = across * cosine + down * sine + tile.Width / 2f - 0.5f, at = down * cosine - across * sine + tile.Height / 2f - 0.5f;
                    int u = (int)Math.Floor(from), v = (int)Math.Floor(at);
                    if (u < -1 || v < -1 || u >= tile.Width || v >= tile.Height)
                        continue;
                    float red = 0f, green = 0f, blue = 0f, alpha = 0f;
                    for (int corner = 0; corner < 4; corner++)
                    {
                        int cu = u + (corner & 1), cv = v + (corner >> 1);
                        if (cu < 0 || cv < 0 || cu >= tile.Width || cv >= tile.Height)
                            continue;
                        int one = (cv * tile.Width + cu) * 4;
                        float share = tile.Pixels[one + 3] * ((corner & 1) == 0 ? 1f - (from - u) : from - u) * ((corner >> 1) == 0 ? 1f - (at - v) : at - v);
                        red += tile.Pixels[one] * share;
                        green += tile.Pixels[one + 1] * share;
                        blue += tile.Pixels[one + 2] * share;
                        alpha += share;
                    }
                    if (alpha > 1f)
                        Blend(column, row, new Ink((byte)(red / alpha + 0.5f), (byte)(green / alpha + 0.5f), (byte)(blue / alpha + 0.5f)), Math.Min(1f, alpha / 255f));
                }
        }

        /// <param name="y">The middle of the capitals.</param>
        /// <param name="size">The height of a capital.</param>
        /// <param name="room">The most it may take up. A longer text is squeezed, and only then cut short.</param>
        /// <param name="stretch">How wide the letters are drawn, where what they go on makes them wider or narrower again.</param>
        /// <returns>How wide it came out.</returns>
        /// <summary>For the checks: every text with its left edge, its middle line, its width and how tall its capitals are. Null in the game.</summary>
        public System.Collections.Generic.List<(string Text, float X, float Y, float Wide, float Size)>? Texts { get; set; }

        public float Text(string text, float x, float y, float size, Ink ink, Align align = Align.Left, float room = float.MaxValue, float stretch = 1f)
        {
            Letters letters = Art.Now.Letters;
            if (letters != _cutFrom)
            {
                _glyphs.Clear();
                _cutFrom = letters;
            }
            float squeeze = letters.Fit(ref text, size, room / stretch, out float tighter) * stretch, width = letters.Measure(text, size, tighter) * squeeze;
            float at = align == Align.Left ? x : align == Align.Right ? x - width : x - width / 2f;
            Texts?.Add((text, at, y, width, size));
            foreach (char letter in text)
            {
                if (letter != ' ')
                    Put(letters, letter, at, y, size, squeeze, ink);
                at += letters.Step(letter, size, tighter) * squeeze;
            }
            return width;
        }

        private sealed class Glyph
        {
            public readonly byte[] Shape;
            public readonly int Width, Height;

            public Glyph(int width, int height)
            {
                Width = width;
                Height = height;
                Shape = new byte[width * height];
            }
        }

        private void Put(Letters letters, char letter, float at, float y, float size, float squeeze, Ink ink)
        {
            (float Left, float Right, float Top, float Bottom) edges = letters.InkOf(letter);
            float high = size / Letters.Capital, wide = high * squeeze;
            // The upper left of the ink, in quarters of a pixel.
            int across = (int)Math.Round((at + letters.Lead(letter) * wide) * 4f), down = (int)Math.Round((y + (edges.Top - Letters.Middle) * high) * 4f);
            int left = (int)Math.Floor(across / 4f), top = (int)Math.Floor(down / 4f);
            var key = (letter, (int)Math.Round(size * 4f), (int)Math.Round(squeeze * 64f), across - left * 4, down - top * 4);
            if (!_glyphs.TryGetValue(key, out Glyph? glyph))
            {
                float fromX = key.Item4 / 4f, fromY = key.Item5 / 4f;
                glyph = new Glyph((int)Math.Ceiling(fromX + (edges.Right - edges.Left) * wide) + 1, (int)Math.Ceiling(fromY + (edges.Bottom - edges.Top) * high) + 1);
                for (int row = 0; row < glyph.Height; row++)
                    for (int column = 0; column < glyph.Width; column++)
                        glyph.Shape[row * glyph.Width + column] = (byte)(letters.Cover(letter, edges.Left + (column - fromX) / wide, edges.Left + (column + 1 - fromX) / wide,
                            edges.Top + (row - fromY) / high, edges.Top + (row + 1 - fromY) / high) + 0.5f);
                // Numbers and names change all the time. This only keeps what's in use from being cut again.
                if (_glyphs.Count >= 4000)
                    _glyphs.Clear();
                _glyphs[key] = glyph;
            }
            Stamp(glyph.Shape, glyph.Width, glyph.Height, left, top, ink);
        }

        private static byte Mix(byte from, byte to, float share) => (byte)(from + (to - from) * share + 0.5f);

        /// <summary>From a point to a stretch of line.</summary>
        private static float Away(float x, float y, float x0, float y0, float dx, float dy, float square)
        {
            float along = square > 0f ? Math.Max(0f, Math.Min(1f, ((x - x0) * dx + (y - y0) * dy) / square)) : 0f;
            float offX = x - x0 - along * dx, offY = y - y0 - along * dy;
            return (float)Math.Sqrt(offX * offX + offY * offY);
        }

        private void Around(float x, float y, float reach, Action<int, int, float> each, float skip)
        {
            int top = Math.Max(_top, (int)Math.Floor(y - reach)), bottom = Math.Min(_bottom, (int)Math.Ceiling(y + reach));
            for (int row = top; row < bottom; row++)
            {
                float down = row + 0.5f - y, wide = reach * reach - down * down;
                if (wide <= 0f)
                    continue;
                wide = (float)Math.Sqrt(wide);
                int first = Math.Max(_left, (int)Math.Floor(x - wide)), last = Math.Min(_right, (int)Math.Ceiling(x + wide));
                // Over the empty middle of a ring in one step.
                float gap = skip * skip - down * down, half = gap > 0f ? (float)Math.Sqrt(gap) : 0f;
                int from = gap > 0f ? (int)Math.Ceiling(x - half) : int.MaxValue, to = gap > 0f ? (int)Math.Floor(x + half) - 1 : int.MinValue;
                for (int column = first; column < last; column++)
                {
                    if (column >= from && column < to)
                        column = to;
                    if (column >= last)
                        break;
                    float across = column + 0.5f - x, away = (float)Math.Sqrt(across * across + down * down);
                    if (away >= skip && away < reach)
                        each(column, row, away);
                }
            }
        }

        private void Blend(int x, int y, Ink ink, float cover)
        {
            float over = ink.A / 255f * cover;
            if (over <= 0.003f)
                return;
            int at = ((Height - 1 - y) * Width + x) * 4;
            if (over >= 0.997f)
            {
                Pixels[at] = ink.R;
                Pixels[at + 1] = ink.G;
                Pixels[at + 2] = ink.B;
                Pixels[at + 3] = 255;
                return;
            }
            float under = Pixels[at + 3] / 255f * (1f - over), total = over + under;
            Pixels[at] = (byte)((ink.R * over + Pixels[at] * under) / total + 0.5f);
            Pixels[at + 1] = (byte)((ink.G * over + Pixels[at + 1] * under) / total + 0.5f);
            Pixels[at + 2] = (byte)((ink.B * over + Pixels[at + 2] * under) / total + 0.5f);
            Pixels[at + 3] = (byte)(total * 255f + 0.5f);
        }
    }
}
