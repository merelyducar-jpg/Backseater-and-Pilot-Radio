using System;
using CrewStations;

namespace PilotRadio
{
    /// <summary>One line of the page with the settings, as it's drawn: a switch, or how loud something is.</summary>
    internal readonly struct SetRow
    {
        public readonly string Name;
        /// <summary>For a switch, whether it's on.</summary>
        public readonly bool On;
        /// <summary>How loud, where 1 is normal, or less than 0 for a switch.</summary>
        public readonly float Volume;
        /// <summary>It has something to do now. Without the helmet there's no breathing, whatever the switch says.</summary>
        public readonly bool Counts;

        public SetRow(string name, bool on, bool counts) => (Name, On, Volume, Counts) = (name, on, -1f, counts);
        public SetRow(string name, float volume, bool counts) => (Name, On, Volume, Counts) = (name, false, Math.Max(0f, volume), counts);

        public bool Switch => Volume < 0f;
        public override string ToString() => $"{Name}{(On ? "+" : "-")}{Volume:0.00}{(Counts ? "" : "x")}";
    }

    /// <summary>What's on the panel beside the radio while it shows the settings.</summary>
    internal struct SetView
    {
        public SetRow[] Rows;
        public string Under;
        public bool Down;
    }

    /// <summary>The glass with the settings: a switch or a volume in each line. In the look of the game's screens, and drawn like the list of players.</summary>
    internal static class SettingsPage
    {
        /// <summary>The words above them take the place of so many rows.</summary>
        public const int Above = 1;

        public static void Draw(Painter p, MenuLayout plan, SetView v)
        {
            const int sharp = RadioPage.Sharp;
            float wide = p.Width;
            (float X, float Y, float Wide, float High) Box(Part part) => ((part.X - plan.PanelScreen.X) * sharp, (part.Y - plan.PanelScreen.Y) * sharp, part.Wide * sharp, part.High * sharp);
            p.Clear(Look.Back);
            p.Fill(16f, 10f, 192f, 46f, Look.Green);
            p.Text("SETTINGS", 112f, 33f, 30f, Look.Back, Align.Middle, 172f);
            p.Text("ONLY FOR YOU", wide - 20f, 33f, 28f, Look.Soft, Align.Right, wide - 240f);
            p.Fill(0f, 64f, wide, 2f, Look.Line);
            (float X, float Y, float Wide, float High) head = Box(plan.Rows[0]);
            p.Text(v.Rows.Length == 0 ? "NOTHING TO SET IN THIS VERSION" : "HOW A JET SOUNDS TO YOU:", head.X + 12f, head.Y + head.High / 2f, 25f, Look.Soft, Align.Left, head.Wide - 24f);
            for (int i = 0; i < v.Rows.Length && Above + i < plan.Rows.Count; i++)
                Row(p, Box(plan.Rows[Above + i]), v.Rows[i], v.Under == plan.Rows[Above + i].Name);
            (float X, float Y, float Wide, float High) fold = Box(plan.Fold);
            p.Fill(0f, fold.Y - 9f, wide, 2f, Look.Line);
            bool over = v.Under == plan.Fold.Name;
            Look.Button(p, "FOLD IN", (fold.X + 2f, fold.Y + 2f, fold.Wide - 4f, fold.High - 4f), 28f, Does.Act, over && v.Down, over);
        }

        private static void Row(Painter p, (float X, float Y, float Wide, float High) box, SetRow row, bool over)
        {
            const float key = 118f;
            float middle = box.Y + box.High / 2f, left = box.X + box.Wide - key;
            p.Text(row.Name, box.X + 12f, middle, 26f, over ? Look.White : row.Counts ? Look.Green : Look.Line, Align.Left, box.Wide - key - 34f);
            if (row.Switch)
            {
                Look.Button(p, row.On ? "ON" : "OFF", (left, box.Y + 6f, key, box.High - 12f), 24f, Does.Page, row.On && row.Counts, over);
                return;
            }
            // Filled up to where it stands, as on the radio. The two ticks are normal.
            float y = box.Y + 8f, high = box.High - 16f, share = Math.Min(1f, row.Volume / MenuLayout.Most);
            p.Fill(left, y, key * share, high, Look.Pane);
            Look.Frame(p, left, y, key, high, 2f, over ? Look.White : Look.Line);
            foreach (float tick in new[] { y - 4f, y + high - 2f })
                p.Fill(left + key / MenuLayout.Most - 1.5f, tick, 3f, 6f, row.Counts ? Look.White : Look.Line);
            p.Text((int)Math.Round(row.Volume * 100f) + "%", left + key / 2f, middle, 24f, over ? Look.White : row.Counts ? Look.Green : Look.Line, Align.Middle, key - 12f);
        }
    }
}
