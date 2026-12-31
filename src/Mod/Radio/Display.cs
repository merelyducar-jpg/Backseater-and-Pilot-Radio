using System.Collections.Generic;
using System.Threading.Tasks;
using CrewStations;
using UnityEngine;

namespace PilotRadio
{
    /// <summary>Who is on which radio, in the look of the cockpit's screens. Nothing at all while it's quiet, but for an intercom that's always on.</summary>
    internal static class Display
    {
        private static readonly List<uint> Talkers = new List<uint>();
        private static readonly List<Notice> Rows = new List<Notice>();
        private static string _news = "";
        private static bool _wrong;
        private static float _until;

        private static Painter? _painter;
        private static Texture2D? _picture;
        private static Task? _work;
        /// <summary>What's being drawn, and what's in the picture. Drawn on another thread, and only when it has changed.</summary>
        private static string _doing = "", _shown = "";

        public static void Tell(string news, bool wrong = false)
        {
            Journal.Note("Shown: " + news);
            // The crew window lies over these lines, and has a place of its own for them.
            if (CrewCore.BoardWindow.Open)
            {
                CrewCore.BoardWindow.Note(news);
                return;
            }
            _news = news;
            _wrong = wrong;
            _until = Time.unscaledTime + 2.5f;
        }

        public static void Draw()
        {
            if (Event.current == null || Event.current.type != EventType.Repaint || GameplayUI.UIHidden || CrewCore.BoardWindow.Open)
                return;
            Rows.Clear();
            if (Settings.Show.Value)
            {
                Row(Net.Team, "TEAM");
                Row(Net.Intercom, "INTERCOM");
            }
            if (Talk.Test.Length > 0)
                Rows.Add(new Notice(Tone.Talking, "CHECK", Talk.Test));
            if (Time.unscaledTime < _until)
                Rows.Add(new Notice(_wrong ? Tone.Wrong : Tone.News, "", _news));
            if (Rows.Count == 0)
            {
                _shown = "";
                return;
            }
            Face.Want();
            Paint();
            if (_shown.Length == 0)
                return;
            float scale = Screen.height / 1080f / RadioPage.Sharp;
            GUI.DrawTexture(new Rect(Mathf.Round(Screen.width * Settings.Left.Value), Mathf.Round(Screen.height * Settings.Top.Value), _picture!.width * scale, _picture.height * scale), _picture);
        }

        private static void Paint()
        {
            string all = $"{Art.Given}|{string.Join("|", Rows)}";
            if (_work != null)
            {
                if (!_work.IsCompleted)
                    return;
                Task done = _work;
                _work = null;
                done.GetAwaiter().GetResult();
                // An old call isn't shown again in front of a new one.
                if (_doing == all || _shown.Length > 0)
                {
                    _picture!.SetPixelData(_painter!.Pixels, 0);
                    _picture.Apply(true);
                    _shown = _doing;
                }
            }
            if (_shown == all)
                return;
            if (_picture == null)
            {
                _painter = new Painter(RadioPage.NoticeWide, RadioPage.NoticeHigh * RadioPage.MostNotices);
                _picture = new Texture2D(_painter.Width, _painter.Height, TextureFormat.RGBA32, true) { name = "PilotRadio notices", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.HideAndDontSave };
            }
            _doing = all;
            Notice[] rows = Rows.ToArray();
            _work = Task.Run(() =>
            {
                RadioPage.Notices(_painter!, rows);
                RadioPage.Glow(_painter!.Pixels);
            });
        }

        /// <summary>The same for the crew window, in one line.</summary>
        public static string Line()
        {
            Rows.Clear();
            Row(Net.Team, "TEAM");
            Row(Net.Intercom, "INTERCOM");
            return string.Join("     ", Rows.ConvertAll(row => $"{row.Tab}: {(row.Tone == Tone.Talking ? "YOU" : row.Words)}"));
        }

        /// <summary>That player can be heard now, or it's this one who talks.</summary>
        public static bool Talks(uint player) => Plugin.On && player != 0 && (World.Me is NuclearOption.Networking.Player me && me.NetId == player ? Talk.On != null : Air.Talks(player));

        /// <summary>Whether somebody else is heard there now. Who it is is in the list then.</summary>
        public static bool Anyone(Net net)
        {
            Talkers.Clear();
            Plugin.Speaker.Sets[(int)net].Talkers(Talkers);
            Talkers.RemoveAll(id => id == Talk.Myself);
            return Talkers.Count > 0;
        }

        /// <summary>The names of everybody else who's heard there now.</summary>
        public static string Who(Net net) => Anyone(net) ? string.Join(", ", Talkers.ConvertAll(id => Letters.Plain(World.NameOf(id), "PLAYER"))) : "";

        private static void Row(Net net, string name)
        {
            if (Talk.On == net)
                Rows.Add(new Notice(Tone.Talking, name, "TX"));
            else if (Who(net) is { Length: > 0 } who)
                Rows.Add(new Notice(Tone.Heard, name, who));
            else if (net == Net.Intercom && Talk.Hot)
                Rows.Add(new Notice(Tone.Calm, name, "OPEN"));
        }
    }
}
