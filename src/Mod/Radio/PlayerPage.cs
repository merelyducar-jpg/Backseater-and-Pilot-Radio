using System;
using CrewStations;

namespace PilotRadio
{
    /// <summary>One line of the list, as it's drawn.</summary>
    internal readonly struct MateRow
    {
        public readonly string Name;
        public readonly bool Ours, Muted, Talks;
        /// <summary>How loud they are for this player, where 1 is as usual.</summary>
        public readonly float Volume;

        public MateRow(string name, bool ours, bool muted, bool talks, float volume = 1f) => (Name, Ours, Muted, Talks, Volume) = (name, ours, muted, talks, volume);

        public override string ToString() => $"{Name}{(Ours ? "+" : "-")}{(Muted ? "m" : "")}{(Talks ? "t" : "")}{Volume:0.00}";
    }

    internal struct PlayerView
    {
        /// <summary>Those that fit on the glass, the first of them, and how many there are altogether.</summary>
        public MateRow[] Rows;
        public int First, All;
        /// <summary>How many there are in words, and what it says while there's nobody.</summary>
        public string Count, Nobody;
        public string Under;
        public bool Down;
    }

    /// <summary>The glass of the panel beside the radio: who's in the match with a radio, and who of them is muted. In the look of the game's screens.</summary>
    internal static class PlayerPage
    {
        public static void Draw(Painter p, MenuLayout plan, PlayerView v)
        {
            const int sharp = RadioPage.Sharp;
            float wide = p.Width;
            (float X, float Y, float Wide, float High) Box(Part part) => ((part.X - plan.PanelScreen.X) * sharp, (part.Y - plan.PanelScreen.Y) * sharp, part.Wide * sharp, part.High * sharp);
            p.Clear(Look.Back);
            p.Fill(16f, 10f, 172f, 46f, Look.Green);
            p.Text("PLAYERS", 102f, 33f, 30f, Look.Back, Align.Middle, 152f);
            p.Text(v.Count, wide - 20f, 33f, 28f, Look.Soft, Align.Right, wide - 220f);
            p.Fill(0f, 64f, wide, 2f, Look.Line);
            if (v.Rows.Length == 0)
                p.Text(v.Nobody, wide / 2f, 140f, 27f, Look.Soft, Align.Middle, wide - 40f);
            for (int i = 0; i < v.Rows.Length && i < plan.Rows.Count; i++)
                Row(p, Box(plan.Rows[i]), v.Rows[i], v.Under == plan.Rows[i].Name);
            (float X, float Y, float Wide, float High) fold = Box(plan.Fold);
            p.Fill(0f, fold.Y - 9f, wide, 2f, Look.Line);
            // How far down the list is, when there are more than fit.
            if (v.All > plan.Rows.Count)
            {
                (float _, float top, float _, float high) = Box(plan.Rows[0]);
                float all = high * plan.Rows.Count, share = all / v.All;
                p.Fill(wide - 11f, top, 6f, all, Look.Pane);
                p.Fill(wide - 11f, top + v.First * share, 6f, plan.Rows.Count * share, Look.Green);
            }
            bool over = v.Under == plan.Fold.Name;
            Look.Button(p, "FOLD IN", (fold.X + 2f, fold.Y + 2f, fold.Wide - 4f, fold.High - 4f), 28f, Does.Act, over && v.Down, over);
        }

        private static void Row(Painter p, (float X, float Y, float Wide, float High) box, MateRow row, bool over)
        {
            const float key = 118f, percent = 76f;
            float middle = box.Y + box.High / 2f, room = box.Wide - key - 34f;
            bool lit = row.Talks && !row.Muted;
            // How loud they are is only there when it isn't as usual, or when the wheel could change it.
            bool volume = !row.Muted && (over || Math.Abs(row.Volume - 1f) > 0.005f);
            if (lit)
                p.Fill(box.X, box.Y + 5f, box.Wide - key - 12f, box.High - 10f, Look.Green);
            // Whoever is muted, or on the other side, can't be heard. While a muted one talks there's a frame around the name, so it's clear that it works.
            else if (row.Talks)
                Look.Frame(p, box.X, box.Y + 5f, box.Wide - key - 12f, box.High - 10f, 2f, Look.Off);
            p.Text(row.Name, box.X + 12f, middle, 26f, lit ? Look.Back : over ? Look.White : row.Muted ? Look.Off : row.Ours ? Look.Green : Look.Line, Align.Left, volume ? room - percent : room);
            if (volume)
                p.Text((int)Math.Round(row.Volume * 100f) + "%", box.X + box.Wide - key - 22f, middle, 24f, lit ? Look.Back : over ? Look.White : Look.Soft, Align.Right, percent);
            Look.Button(p, row.Muted ? "MUTED" : "MUTE", (box.X + box.Wide - key, box.Y + 6f, key, box.High - 12f), 24f, row.Muted ? Does.Stop : Does.Page, false, over);
        }
    }
}
