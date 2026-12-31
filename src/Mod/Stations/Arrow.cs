using System;

namespace CrewStations
{
    /// <summary>The mouse pointer on the cockpit's screens: a light arrow with a dark edge. Its tip is the upper left corner.</summary>
    internal static class Arrow
    {
        public const int Width = 48, Height = 72;

        /// <summary>Pixels of the edge.</summary>
        private const float Edge = 3.5f;

        /// <summary>The outline, as parts of the height, from the tip down the left side and around.</summary>
        private static readonly (float X, float Y)[] Shape = { (0f, 0f), (0f, 0.86f), (0.2f, 0.67f), (0.335f, 0.985f), (0.465f, 0.93f), (0.33f, 0.62f), (0.605f, 0.62f) };

        /// <returns>Red, green, blue and alpha of each pixel, the bottom row first.</returns>
        public static byte[] Draw()
        {
            const int fine = 4;
            // A little smaller than the picture, so the edge fits around it.
            float size = Height - 2f * Edge;
            var pixels = new byte[Width * Height * 4];
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    int inside = 0, near = 0;
                    for (int sub = 0; sub < fine * fine; sub++)
                    {
                        float px = (x + (sub % fine + 0.5f) / fine - Edge) / size, py = (y + (sub / fine + 0.5f) / fine - Edge) / size;
                        if (Inside(px, py))
                            inside++;
                        else if (Away(px, py) * size <= Edge)
                            near++;
                    }
                    int at = ((Height - 1 - y) * Width + x) * 4, all = inside + near;
                    if (all == 0)
                        continue;
                    float light = (float)inside / all;
                    pixels[at] = Mix(0x05, 0xF2, light);
                    pixels[at + 1] = Mix(0x11, 0xFF, light);
                    pixels[at + 2] = Mix(0x0F, 0xF4, light);
                    pixels[at + 3] = (byte)(255 * all / (fine * fine));
                }
            return pixels;
        }

        private static byte Mix(int dark, int bright, float light) => (byte)(dark + (bright - dark) * light + 0.5f);

        private static bool Inside(float x, float y)
        {
            bool inside = false;
            for (int i = 0, j = Shape.Length - 1; i < Shape.Length; j = i++)
                if (Shape[i].Y > y != Shape[j].Y > y && x < (Shape[j].X - Shape[i].X) * (y - Shape[i].Y) / (Shape[j].Y - Shape[i].Y) + Shape[i].X)
                    inside = !inside;
            return inside;
        }

        /// <summary>How far it is to the outline.</summary>
        private static float Away(float x, float y)
        {
            float least = float.MaxValue;
            for (int i = 0, j = Shape.Length - 1; i < Shape.Length; j = i++)
            {
                float ax = Shape[j].X, ay = Shape[j].Y, dx = Shape[i].X - ax, dy = Shape[i].Y - ay;
                float along = Math.Min(1f, Math.Max(0f, ((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy)));
                float ex = x - ax - along * dx, ey = y - ay - along * dy;
                least = Math.Min(least, (float)Math.Sqrt(ex * ex + ey * ey));
            }
            return least;
        }
    }
}
