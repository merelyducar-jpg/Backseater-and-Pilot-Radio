using System;

namespace RadarsLayer
{
    /// <summary>
    /// The three ring pictures and the button's frame, as plain pixels. The line is white, so the tint colours it, and its
    /// halo is black, which no tint changes: it keeps the ring readable on light terrain.
    /// </summary>
    internal static class RingArt
    {
        public const int Size = 128;

        private const float Halo = 4f;
        private const float Line = 8f;
        private const float ThinLine = 7f;
        private const int Dashes = 8;
        private const float DashShare = 0.6f;
        private const int Dots = 14;
        private const float DotShare = 0.4f;

        public const int FrameSize = 16;
        public const int FrameLine = 2;

        /// <summary>RGBA, four bytes a pixel, rows from the bottom.</summary>
        public static byte[] Render(Ring ring)
        {
            var pixels = new byte[Size * Size * 4];
            if (ring == Ring.None)
                return pixels;
            float line = ring == Ring.Neutral ? ThinLine : Line;
            const float centre = (Size - 1) / 2f;
            float radius = Size / 2f - 1f - Halo - line / 2f;
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float dx = x - centre, dy = y - centre;
                    float distance = (float)Math.Sqrt(dx * dx + dy * dy);
                    float across = Math.Abs(distance - radius);
                    float along = Along(ring, dx, dy, distance);
                    // How far outside the stroke this pixel is, measured from its nearest edge.
                    float outside = along <= 0f
                        ? across - line / 2f
                        : (float)Math.Sqrt(Math.Pow(Math.Max(0f, across - line / 2f), 2) + along * along);
                    float white = Clamp01(0.5f - outside);
                    float any = Clamp01(0.5f - (outside - Halo));
                    // White over a black halo at 70%.
                    float alpha = white + (1f - white) * any * 0.7f;
                    byte shade = alpha <= 0f ? (byte)0 : (byte)Math.Round(255f * white / alpha);
                    int at = (y * Size + x) * 4;
                    pixels[at] = pixels[at + 1] = pixels[at + 2] = shade;
                    pixels[at + 3] = (byte)Math.Round(255f * alpha);
                }
            }
            return pixels;
        }

        /// <summary>Distance along the ring from the nearest dash, or 0 on one.</summary>
        private static float Along(Ring ring, float dx, float dy, float distance)
        {
            if (ring == Ring.Solid)
                return 0f;
            int count = ring == Ring.Dashed ? Dashes : Dots;
            float share = ring == Ring.Dashed ? DashShare : DotShare;
            double step = 2 * Math.PI / count;
            double angle = Math.Atan2(dy, dx) + 2 * Math.PI;
            double fromMiddle = Math.Abs(angle % step - step / 2);
            return (float)Math.Max(0, (fromMiddle - step * share / 2) * distance);
        }

        /// <summary>A hollow square to stretch around the button.</summary>
        public static byte[] RenderFrame()
        {
            var pixels = new byte[FrameSize * FrameSize * 4];
            for (int y = 0; y < FrameSize; y++)
            {
                for (int x = 0; x < FrameSize; x++)
                {
                    int edge = Math.Min(Math.Min(x, y), Math.Min(FrameSize - 1 - x, FrameSize - 1 - y));
                    if (edge >= FrameLine)
                        continue;
                    int at = (y * FrameSize + x) * 4;
                    pixels[at] = pixels[at + 1] = pixels[at + 2] = pixels[at + 3] = 255;
                }
            }
            return pixels;
        }

        private static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
    }
}
