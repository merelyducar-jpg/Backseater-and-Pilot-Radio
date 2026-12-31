using System.Collections.Generic;
using CrewStations;

namespace CrewCore
{
    /// <summary>
    /// The strip that an invite comes on: who asks, into which seat of what, and a yes and a no with their keys. Only somebody without
    /// an aircraft gets one, so there's never a HUD or a cockpit under it. No game types, so it's drawn and checked without the game.
    /// </summary>
    internal static class InvitePage
    {
        public const int Width = 880, Height = 92;

        public static void Draw(Painter p, string who, string where, string yes, string no, On over, List<Spot> spots)
        {
            p.Clear(Look.Back);
            Look.Frame(p, 0f, 0f, Width, Height, 2f, Look.Yellow);
            p.Text(who + " INVITES YOU", 24f, 32f, 24f, Look.Yellow, Align.Left, 560f);
            p.Text(where, 24f, 64f, 18f, Look.Soft, Align.Left, 560f);
            foreach ((On what, string word, string key, float x, Does kind) in new[] { (On.Yes, "YES", yes, Width - 24f - 256f, Does.Act), (On.No, "NO", no, Width - 24f - 122f, Does.Stop) })
            {
                var spot = new Spot(what, x, 14f, 122f, 40f);
                Look.Button(p, word, (spot.X, spot.Y, spot.Wide, spot.High), 20f, kind, false, over == what);
                spots.Add(spot);
                p.Text(key, x + 61f, 71f, 15f, Look.Soft, Align.Middle, 122f);
            }
        }
    }
}
