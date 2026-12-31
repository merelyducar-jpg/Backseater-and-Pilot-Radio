using System;

namespace CrewStations
{
    /// <summary>What a button of ours is for. The game gives each kind its own look.</summary>
    internal enum Does { Page, Act, Sort, Stop }

    /// <summary>
    /// The look of the game's own cockpit screens, in one place for every page of ours. The colours are the numbers that its
    /// instruments have: black glass, one green at 100, 65, 35 and 7 percent, white for needles and marks, grey frames around
    /// olive words on what can be pressed, and red and yellow only for what's wrong. Our glass shines like the game's, with
    /// its material and its brightness, so the same numbers come out the same. No game types, and nothing copied: only values.
    /// </summary>
    internal static class Look
    {
        public static readonly Ink Back = new Ink(0, 0, 0), Green = new Ink(0, 255, 0);

        /// <summary>
        /// That green at 65, 35 and 7 percent on black: second words, lines, and the inside of a lit field. The game mixes light and not
        /// numbers, so 65 percent of 255 is 210 here. Measured in screenshots of its own screens.
        /// </summary>
        public static readonly Ink Soft = new Ink(0, 210, 0), Line = new Ink(0, 158, 0), Pane = new Ink(0, 76, 0);

        /// <summary>Needles and marks, the frame around a button, and what can't be used now.</summary>
        public static readonly Ink White = new Ink(255, 255, 255), Grey = new Ink(0xB9, 0xB9, 0xB9), Off = new Ink(0x58, 0x58, 0x58);

        /// <summary>The words on NAV, RESET, VIEW and CNTR. A step brighter than the game's 909000, because these are there to be pressed.</summary>
        public static readonly Ink Olive = new Ink(0xB4, 0xB4, 0x00);

        /// <summary>Not as it should be, or not from now. And danger, and what's hostile.</summary>
        public static readonly Ink Yellow = new Ink(0xFF, 0xFF, 0x00), Red = new Ink(0xFF, 0x29, 0x29);

        /// <summary>Somebody else aboard has it, as the brackets on the HUD say it.</summary>
        public static readonly Ink Crew = new Ink(0xFF, 0x40, 0xFF);

        public static readonly Ink Sky = new Ink(0x00, 0x5A, 0xA0), Earth = new Ink(0x8C, 0x4B, 0x14);

        /// <summary>The dark that the game puts behind words on a picture.</summary>
        public static readonly Ink Shade = new Ink(0, 0, 0, 200);

        /// <summary>A thin frame whose corners are a little round, as on the game's buttons.</summary>
        public static void Frame(Painter p, float x, float y, float wide, float high, float line, Ink ink)
        {
            float round = line >= 2f ? 2f : 1f;
            p.Fill(x + round, y, wide - 2f * round, line, ink);
            p.Fill(x + round, y + high - line, wide - 2f * round, line, ink);
            p.Fill(x, y + round, line, high - 2f * round, ink);
            p.Fill(x + wide - line, y + round, line, high - 2f * round, ink);
        }

        /// <summary>
        /// Something that can be pressed. A page or a view has the grey frame and olive words of NAV and RESET, and is lit up when
        /// it's on, like the open tab of the game's weapon screen. What does something is green, like the buttons of TARGET SELECTION;
        /// what lets go of everything is red, like CLEAR TARGETS there; and a sort that's off is grey. White means the pointer is on it.
        /// </summary>
        public static void Button(Painter p, string text, (float X, float Y, float Wide, float High) box, float size, Does kind, bool on, bool over, bool can = true)
        {
            Ink frame = !can ? Off : over ? White : kind == Does.Page ? Grey : kind == Does.Stop ? Red : kind == Does.Sort && !on ? Off : Green;
            Ink words = !can ? Off : over ? White : kind == Does.Page ? Olive : kind == Does.Stop ? Red : kind == Does.Sort && !on ? Grey : Green;
            bool lit = can && on && kind != Does.Sort;
            if (lit)
            {
                p.Fill(box.X, box.Y, box.Wide, box.High, Green);
                words = Back;
            }
            else
                p.Fill(box.X, box.Y, box.Wide, box.High, can && on ? Pane : Back);
            float line = over ? 3f : box.High >= 44f ? 2f : 1.6f;
            if (!lit || over)
                Frame(p, box.X, box.Y, box.Wide, box.High, Math.Max(1f, (float)Math.Round(line)), lit ? White : frame);
            if (text.Length > 0)
                p.Text(text, box.X + box.Wide / 2f, box.Y + box.High / 2f, size, words, Align.Middle, box.Wide - 16f);
        }

        /// <summary>What a button that has a sign and no word draws it with.</summary>
        public static Ink Sign(bool can, bool over) => !can ? Off : over ? White : Green;

        /// <summary>The box with a tick in front of a target, as in TARGET SELECTION.</summary>
        public static void Tick(Painter p, float x, float y, float wide, bool ticked, bool over)
        {
            p.Fill(x, y, wide, wide, Back);
            Frame(p, x, y, wide, wide, over ? 3f : 2f, over ? White : Green);
            if (!ticked)
                return;
            float one = wide / 26f;
            p.Path(3f, White, x + 6f * one, y + 13.5f * one, x + 11f * one, y + 19f * one, x + 20.5f * one, y + 7f * one);
        }

        /// <summary>A few words on a picture or a map, on the game's dark ground.</summary>
        /// <returns>How wide it came out.</returns>
        public static float Tag(Painter p, string text, float x, float middle, float size, Ink ink, Align align = Align.Left, float room = float.MaxValue)
        {
            if (text.Length == 0)
                return 0f;
            float side = size * 0.35f, wide = Math.Min(Art.Now.Letters.Measure(text, size), room) + 2f * side, high = size * 1.75f;
            float left = align == Align.Left ? x : align == Align.Right ? x - wide : x - wide / 2f;
            p.Fill(left, middle - high / 2f, wide, high, Shade);
            p.Text(text, left + side, middle, size, ink, Align.Left, wide - 2f * side + 0.5f);
            return wide;
        }

        /// <summary>The white square that the game has around a target.</summary>
        public static void Target(Painter p, float x, float y, float reach, float line = 2f)
        {
            p.Frame(x - reach - 1f, y - reach - 1f, 2f * reach + 2f, 2f * reach + 2f, line + 2f, new Ink(0, 0, 0, 150));
            p.Frame(x - reach, y - reach, 2f * reach, 2f * reach, line, White);
        }
    }
}
