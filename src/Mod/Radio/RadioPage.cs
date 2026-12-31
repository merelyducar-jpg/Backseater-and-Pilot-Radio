using System;
using CrewStations;

namespace PilotRadio
{
    /// <summary>What's on the glass of the radio.</summary>
    internal struct RadioView
    {
        public float Radio, Crew;
        /// <summary>The intercom is open without a key.</summary>
        public bool Hot;
        /// <summary>What the player talks on: 0 the intercom, 1 the radio, or -1. And who is heard on each of them.</summary>
        public int Talking;
        public string OnRadio, OnCrew;
        /// <summary>What's written on the two keys for talking.</summary>
        public string RadioKey, CrewKey;
        /// <summary>SPEAK or LISTEN during the radio check, or nothing.</summary>
        public string Test;
        /// <summary>Which of them gets another key now: 0 the intercom, 1 the radio, or -1.</summary>
        public int Asks;
        /// <summary>One line about what's under the pointer.</summary>
        public string Hint;
        /// <summary>The part under the pointer, and whether the button is down on it.</summary>
        public string Under;
        public bool Down;
        /// <summary>The panel beside it is out, with the players, the microphones or the settings.</summary>
        public bool List, Mics, Sets;
        /// <summary>The microphone is too loud, too quiet or silent, so its key is yellow.</summary>
        public bool MicWrong;
    }

    internal enum Tone { Heard, Talking, Calm, News, Wrong }

    /// <summary>One line at the edge of the screen: which radio, and who's on it.</summary>
    internal readonly struct Notice
    {
        public readonly Tone Tone;
        public readonly string Tab, Words;

        public Notice(Tone tone, string tab, string words) => (Tone, Tab, Words) = (tone, tab, words);

        public override string ToString() => $"{Tone} {Tab}: {Words}";
    }

    /// <summary>
    /// Draws the glass like the game's own cockpit screens, with the drawing code, colours and lettering that CrewStations has for its pages:
    /// black glass, thin green lines, lit tabs, and keys in thin frames. No game types.
    /// </summary>
    internal static class RadioPage
    {
        /// <summary>Pixels for each one of the plan, so it's sharp on a large screen too.</summary>
        public const int Sharp = 2;

        public static void Draw(Painter p, MenuLayout plan, RadioView v)
        {
            float wide = p.Width, half = wide / 2f;
            float X(float x) => (x - plan.Screen.X) * Sharp;
            float Y(float y) => (y - plan.Screen.Y) * Sharp;
            (float, float, float, float) Box(string name)
            {
                Part key = plan.Named(name);
                return (X(key.X) + 2f, Y(key.Y) + 2f, key.Wide * Sharp - 4f, key.High * Sharp - 4f);
            }
            p.Clear(Look.Back);
            p.Fill(16f, 10f, 148f, 46f, Look.Green);
            p.Text("RADIO", 90f, 33f, 30f, Look.Back, Align.Middle, 128f);
            string right = v.Test.Length > 0 ? "CHECK: " + v.Test : v.Talking >= 0 ? "TRANSMITTING" : v.Hot ? "INTERCOM OPEN" : "READY";
            p.Text(right, wide - 20f, 33f, 28f, v.Test.Length > 0 || v.Talking >= 0 ? Look.White : Look.Soft, Align.Right, wide - 590f);
            p.Fill(0f, 66f, wide, 2f, Look.Line);
            float low = Y(plan.Named("HOT").Y) - 14f;
            p.Fill(half - 1f, 84f, 2f, low - 154f, Look.Line);
            p.Fill(0f, low - 60f, wide, 2f, Look.Line);
            p.Fill(0f, low, wide, 2f, Look.Line);
            p.Text(v.Hint, half, low - 29f, 25f, Look.Soft, Align.Middle, wide - 40f);
            Side(p, 0f, half, "TEAM", v.Radio, v.Talking == 1, v.OnRadio, v.Under == "RADIO");
            Key(p, Box("KEYRADIO"), v.RadioKey, v.Asks == 1, v.Under == "KEYRADIO");
            Side(p, half, half, "INTERCOM", v.Crew, v.Talking == 0, v.OnCrew, v.Under == "CREW");
            Key(p, Box("KEYCREW"), v.CrewKey, v.Asks == 0, v.Under == "KEYCREW");
            foreach (Part key in plan.Parts)
            {
                if (key.Knob || key.Name.StartsWith("KEY", StringComparison.Ordinal))
                    continue;
                bool over = v.Under == key.Name, page = key.Name == "HOT" || key.Name == "PLAYERS" || key.Name == "MIC" || key.Name == "SETTINGS", on = key.Name == "HOT" ? v.Hot : key.Name == "PLAYERS" ? v.List : key.Name == "MIC" ? v.Mics : key.Name == "SETTINGS" ? v.Sets : over && v.Down;
                (float X, float Y, float Wide, float High) box = Box(key.Name);
                Look.Button(p, key.Name == "HOT" ? "HOT MIC" : key.Name, box, key.High < 30f ? 24f : 32f, page ? Does.Page : Does.Act, on, over);
                if (key.Name == "MIC" && v.MicWrong && !on && !over)
                {
                    Look.Frame(p, box.X, box.Y, box.Wide, box.High, 2f, Look.Yellow);
                    p.Text(key.Name, box.X + box.Wide / 2f, box.Y + box.High / 2f, 24f, Look.Yellow, Align.Middle, box.Wide - 16f);
                }
            }
        }

        /// <summary>One half of the glass, right above its knob.</summary>
        private static void Side(Painter p, float left, float wide, string name, float volume, bool talks, string who, bool over)
        {
            float middle = left + wide / 2f;
            bool heard = who.Length > 0;
            if (talks || heard)
                p.Fill(left + 20f, 84f, wide - 40f, 44f, talks ? Look.White : Look.Green);
            p.Text(talks ? name + " TX" : heard ? who : name, middle, 106f, 30f, talks || heard ? Look.Back : Look.Green, Align.Middle, wide - 56f);
            p.Text((int)Math.Round(volume * 100f) + "%", middle, 188f, 76f, over ? Look.White : Look.Green, Align.Middle, wide - 40f);
            // Filled up to where the knob points. The white mark is normal.
            float x = left + 40f, y = 250f, across = wide - 80f, share = Math.Max(0f, Math.Min(1f, volume / MenuLayout.Most));
            p.Fill(x, y, across * share, 30f, Look.Pane);
            p.Fill(x + across * share - 3f, y, 6f, 30f, Look.Green);
            Look.Frame(p, x, y, across, 30f, 2f, over ? Look.White : Look.Line);
            p.Fill(x + across / MenuLayout.Most - 1.5f, y - 8f, 3f, 46f, Look.White);
        }

        /// <summary>The key to talk with, in the grey frame of what can be pressed. White while it waits for another one.</summary>
        private static void Key(Painter p, (float X, float Y, float Wide, float High) box, string key, bool asks, bool over)
        {
            float middle = box.Y + box.High / 2f;
            if (asks)
            {
                p.Fill(box.X, box.Y, box.Wide, box.High, Look.White);
                p.Text("PRESS A KEY", box.X + box.Wide / 2f, middle, 27f, Look.Back, Align.Middle, box.Wide - 20f);
                return;
            }
            Look.Frame(p, box.X, box.Y, box.Wide, box.High, over ? 3f : 2f, over ? Look.White : Look.Grey);
            // A stick's button beside it needs all the room.
            bool alone = key.Length <= 14;
            if (alone)
                p.Text("KEY", box.X + 18f, middle, 27f, Look.Soft);
            p.Text(key, alone ? box.X + box.Wide - 18f : box.X + box.Wide / 2f, middle, 27f, Look.White, alone ? Align.Right : Align.Middle, box.Wide - (alone ? 110f : 24f));
        }

        /// <summary>The size of one notice in pixels, and how many there can be at once.</summary>
        public const int NoticeWide = 1040, NoticeHigh = 46, MostNotices = 4;

        /// <summary>The notices at the edge of the screen: a lit tab for the radio, and the name on the game's dark ground.</summary>
        public static void Notices(Painter p, Notice[] rows)
        {
            const float size = 26f, high = NoticeHigh - 6f;
            p.Clear(new Ink(0, 0, 0, 0));
            for (int i = 0; i < rows.Length && i < MostNotices; i++)
            {
                Notice row = rows[i];
                float top = i * NoticeHigh, middle = top + high / 2f, x = 0f;
                if (row.Tab.Length > 0)
                {
                    float tab = Art.Now.Letters.Measure(row.Tab, size) + 24f;
                    bool lit = row.Tone == Tone.Heard || row.Tone == Tone.Talking;
                    p.Fill(0f, top, tab, high, row.Tone == Tone.Talking ? Look.White : lit ? Look.Green : Look.Shade);
                    if (!lit)
                        Look.Frame(p, 0f, top, tab, high, 2f, Look.Line);
                    p.Text(row.Tab, tab / 2f, middle, size, lit ? Look.Back : Look.Soft, Align.Middle);
                    x = tab;
                }
                Ink ink = row.Tone == Tone.Wrong ? Look.Yellow : row.Tone == Tone.Heard ? Look.Green : row.Tone == Tone.Calm ? Look.Soft : Look.White;
                float room = Math.Min(Art.Now.Letters.Measure(row.Words, size), NoticeWide - x - 24f);
                p.Fill(x, top, room + 24f, high, Look.Shade);
                p.Text(row.Words, x + 12f, middle, size, ink, Align.Left, room + 0.5f);
            }
        }

        private static readonly float[] Linear = Array.ConvertAll(new int[256], _ => 0f);
        private static readonly byte[] Shown = new byte[4097];

        static RadioPage()
        {
            for (int i = 0; i < 256; i++)
                Linear[i] = (float)Math.Pow(i / 255.0, 2.2);
            for (int i = 0; i < Shown.Length; i++)
                Shown[i] = (byte)Math.Min(255.0, Math.Pow(i / 4096.0, 1 / 2.2) * 255 + 4);
        }

        /// <summary>
        /// The cockpit's screens glow, and the game's picture makes a softer green of that than the number says. This isn't in the cockpit, so
        /// it gets the colours as they come out there, measured in screenshots.
        /// </summary>
        public static void Glow(byte[] pixels)
        {
            byte Out(float v) => Shown[(int)(Math.Max(0f, Math.Min(1f, v)) * 4096f)];
            for (int i = 0; i < pixels.Length; i += 4)
            {
                float r = Linear[pixels[i]], g = Linear[pixels[i + 1]], b = Linear[pixels[i + 2]];
                pixels[i] = Out(0.62f * r + 0.13f * g + 0.04f * b);
                pixels[i + 1] = Out(0.07f * r + 0.62f * g + 0.06f * b);
                pixels[i + 2] = Out(0.05f * r + 0.12f * g + 0.62f * b);
            }
        }
    }
}
