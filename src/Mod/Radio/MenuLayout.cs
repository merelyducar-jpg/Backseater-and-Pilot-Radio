using System;
using System.Collections.Generic;
using System.Globalization;

namespace PilotRadio
{
    /// <summary>Something on the radio that the mouse can use.</summary>
    internal sealed class Part
    {
        public string Name = "";
        /// <summary>A key's upper left corner and size. For a knob the middle, and how far it reaches.</summary>
        public float X, Y, Wide, High, Radius;
        public bool Knob => Radius > 0f;

        public bool Has(float x, float y) => Knob ? (x - X) * (x - X) + (y - Y) * (y - Y) <= Radius * Radius : x >= X && y >= Y && x < X + Wide && y < Y + High;
    }

    /// <summary>Where everything is on the picture, read from the same file that the model was built from. No game code.</summary>
    internal sealed class MenuLayout
    {
        /// <summary>How far a knob turns to each side of normal, in degrees.</summary>
        public const float Turn = 135f;
        /// <summary>One click of the wheel, and twice normal is the most.</summary>
        public const float Step = 0.05f, Most = 2f;

        public float Width, Height;
        public Part Body = new Part(), Screen = new Part();
        public readonly List<Part> Parts = new List<Part>();

        /// <summary>The panel with the players: its size, how far down it hangs, and how much of it stays behind the radio. Its parts are measured from its own upper left.</summary>
        public float PanelWide, PanelHigh, PanelDown, PanelTuck;
        public Part PanelScreen = new Part(), Fold = new Part();
        public readonly List<Part> Rows = new List<Part>();

        public static MenuLayout Read(string text)
        {
            var layout = new MenuLayout();
            foreach (string line in text.Split('\n'))
            {
                string[] word = line.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (word.Length == 0 || word[0][0] == '#')
                    continue;
                float N(int at) => float.Parse(word[at], CultureInfo.InvariantCulture);
                switch (word[0])
                {
                    case "size": (layout.Width, layout.Height) = (N(1), N(2)); break;
                    case "body": layout.Body = new Part { Name = "body", X = N(1), Y = N(2), Wide = N(3), High = N(4) }; break;
                    case "lcd": layout.Screen = new Part { Name = "lcd", X = N(1), Y = N(2), Wide = N(3), High = N(4) }; break;
                    case "panel": (layout.PanelWide, layout.PanelHigh, layout.PanelDown, layout.PanelTuck) = (N(1), N(2), N(3), N(4)); break;
                    case "glass": layout.PanelScreen = new Part { Name = "glass", X = N(1), Y = N(2), Wide = N(3), High = N(4) }; break;
                    case "fold": layout.Fold = new Part { Name = word[1], X = N(2), Y = N(3), Wide = N(4), High = N(5) }; break;
                    case "rows":
                        for (int i = 0; i < (int)N(5); i++)
                            layout.Rows.Add(new Part { Name = "ROW" + i, X = N(1), Y = N(2) + i * N(4), Wide = N(3), High = N(4) });
                        break;
                    case "key": layout.Parts.Add(new Part { Name = word[1], X = N(2), Y = N(3), Wide = N(4), High = N(5) }); break;
                    case "knob": layout.Parts.Add(new Part { Name = word[1], X = N(2), Y = N(3), Radius = N(4) * 1.2f }); break;
                }
            }
            return layout;
        }

        public Part? At(float x, float y) => Parts.Find(part => part.Has(x, y));

        /// <summary>The same on the panel.</summary>
        public Part? OnPanel(float x, float y) => Fold.Has(x, y) ? Fold : Rows.Find(row => row.Has(x, y));

        public Part Named(string name) => Parts.Find(part => part.Name == name) ?? throw new FormatException("The radio's picture has no " + name + ".");

        /// <summary>Which way a knob points for a volume, in degrees clockwise from the top. Normal is straight up.</summary>
        public static float Angle(float volume) => Math.Max(0f, Math.Min(volume, Most)) / Most * 2f * Turn - Turn;

        /// <summary>What a volume from before 0.7.0 is now: about half for the same loudness, and never above normal.</summary>
        public static float Since07(float before) => before >= 1f ? 1f : Turned(before / 2f, 0f);

        /// <summary>A volume so many steps on. It comes to rest on whole steps, so normal is always hit.</summary>
        public static float Turned(float volume, float steps) => Math.Max(0f, Math.Min(Most, (float)Math.Round((volume + steps * Step) / Step) * Step));
    }
}
