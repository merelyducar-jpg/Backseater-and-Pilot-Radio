using System;
using CrewStations;

namespace PilotRadio
{
    /// <summary>What's on the panel beside the radio while it shows the microphones.</summary>
    internal struct MicView
    {
        /// <summary>The names that fit on the glass, the first of them, how many there are altogether, and which one is used, counted from the first of all.</summary>
        public string[] Rows;
        public int First, All, Used;
        /// <summary>It's open now. Otherwise the bar has nothing to show.</summary>
        public bool Open;
        public MicState State;
        /// <summary>The loudest there was a moment ago, from 0 to 1.</summary>
        public float Level;
        public string Under;
        public bool Down;
    }

    /// <summary>The glass with the microphones: a bar that shows how loud it is, what to do about it, and the ones this PC has. In the look of the game's screens.</summary>
    internal static class MicPage
    {
        /// <summary>The bar and the words under it take the place of so many rows.</summary>
        public const int Above = 3;
        /// <summary>The bar goes from here to 0, the most a microphone can say, in dB. Between the two marks is where the loudest words belong.</summary>
        private const float Lowest = -60f, From = -24f, To = -3f;

        public static void Draw(Painter p, MenuLayout plan, MicView v)
        {
            const int sharp = RadioPage.Sharp;
            float wide = p.Width;
            (float X, float Y, float Wide, float High) Box(Part part) => ((part.X - plan.PanelScreen.X) * sharp, (part.Y - plan.PanelScreen.Y) * sharp, part.Wide * sharp, part.High * sharp);
            p.Clear(Look.Back);
            p.Fill(16f, 10f, 92f, 46f, Look.Green);
            p.Text("MIC", 62f, 33f, 30f, Look.Back, Align.Middle, 76f);
            bool wrong = v.Open && Wrong(v.State);
            p.Text(!v.Open ? "SHUT" : Word(v.State), wide - 20f, 33f, 28f, wrong ? Look.Yellow : v.Open && v.State == MicState.Good ? Look.Green : Look.Soft, Align.Right, wide - 140f);
            p.Fill(0f, 64f, wide, 2f, Look.Line);

            (float x, float y, float across, float _) = Box(plan.Rows[0]);
            y += 12f;
            float At(float db) => x + across * Math.Max(0f, Math.Min(1f, (db - Lowest) / -Lowest));
            float level = v.Open ? At(Sound.Db(v.Level)) : x;
            bool over = v.Open && Sound.Db(v.Level) > To;
            p.Fill(x, y, level - x, 34f, Look.Pane);
            if (level > x)
                p.Fill(Math.Min(level - 3f, x + across - 6f), y, 6f, 34f, over ? Look.Yellow : Look.Green);
            Look.Frame(p, x, y, across, 34f, 2f, Look.Line);
            foreach (float mark in new[] { From, To })
                p.Fill(At(mark) - 1.5f, y - 8f, 3f, 50f, Look.White);
            p.Text(!v.Open ? "HOLD TEST AND SPEAK" : wrong ? Advice(v.State) : "WORDS END BETWEEN THE MARKS", wide / 2f, y + 74f, 25f, wrong ? Look.Yellow : Look.Soft, Align.Middle, wide - 40f);
            p.Text("CLICK THE ONE TO USE:", x + 4f, y + 122f, 25f, Look.Soft, Align.Left, across);

            for (int i = 0; i < v.Rows.Length && Above + i < plan.Rows.Count; i++)
                Row(p, Box(plan.Rows[Above + i]), v.Rows[i], v.First + i == v.Used, v.Under == plan.Rows[Above + i].Name);
            (float X, float Y, float Wide, float High) fold = Box(plan.Fold);
            p.Fill(0f, fold.Y - 9f, wide, 2f, Look.Line);
            int room = plan.Rows.Count - Above;
            if (v.All > room)
            {
                (float _, float top, float _, float high) = Box(plan.Rows[Above]);
                float all = high * room, share = all / v.All;
                p.Fill(wide - 11f, top, 6f, all, Look.Pane);
                p.Fill(wide - 11f, top + v.First * share, 6f, room * share, Look.Green);
            }
            bool on = v.Under == plan.Fold.Name;
            Look.Button(p, "FOLD IN", (fold.X + 2f, fold.Y + 2f, fold.Wide - 4f, fold.High - 4f), 28f, Does.Act, on && v.Down, on);
        }

        private static void Row(Painter p, (float X, float Y, float Wide, float High) box, string name, bool used, bool over)
        {
            if (used)
                p.Fill(box.X, box.Y + 5f, box.Wide, box.High - 10f, Look.Green);
            if (over)
                Look.Frame(p, box.X, box.Y + 5f, box.Wide, box.High - 10f, 2f, Look.White);
            p.Text(name, box.X + 12f, box.Y + box.High / 2f, 25f, used ? Look.Back : over ? Look.White : Look.Green, Align.Left, box.Wide - 24f);
        }

        /// <summary>Whether the player should do something about it.</summary>
        public static bool Wrong(MicState state) => state == MicState.Loud || state == MicState.Quiet || state == MicState.Silent;

        private static string Word(MicState state) => state switch { MicState.Good => "GOOD", MicState.Loud => "TOO LOUD", MicState.Quiet => "TOO QUIET", MicState.Silent => "SILENT", _ => "SPEAK" };

        private static string Advice(MicState state) => state switch { MicState.Loud => "TURN IT DOWN IN WINDOWS", MicState.Quiet => "TURN IT UP IN WINDOWS", _ => "NOTHING COMES IN" };
    }
}
