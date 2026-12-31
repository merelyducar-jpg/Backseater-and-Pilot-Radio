using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CrewStations;
using UnityEngine;
using UnityEngine.UI;

namespace PilotRadio
{
    /// <summary>What the panel shows.</summary>
    internal enum Leaf { Players, Mics, Settings }

    /// <summary>
    /// The panel that slides out from behind the radio on the screen: everyone in the match who has a radio, and a click on a name mutes them, and the
    /// wheel makes them louder or softer. Or the microphones of this PC, and a click on one takes it. Or a few settings. It comes out to the right, or to the left where
    /// there's no room. RadioMenu has the mouse, and asks here for what isn't its own.
    /// </summary>
    internal static class PlayerPanel
    {
        /// <summary>How long it takes to come out, in seconds.</summary>
        private const float Slide = 0.16f;

        private static MenuLayout _layout = null!;
        private static RectTransform _panel = null!, _radio = null!;
        private static Painter _painter = null!;
        private static Texture2D? _screen;
        private static Task? _work;
        private static string _told = "";
        private static float _out, _nextPaint, _nextList;
        private static bool _left;
        private static Leaf _leaf;
        private static int _first;
        private static uint _grabbed;
        private static List<Mate> _mates = new List<Mate>();

        /// <summary>It's out, or on its way. It stays that way when the radio is put away and taken out again.</summary>
        public static bool Open { get; private set; }

        public static bool Shows(Leaf leaf) => Open && _leaf == leaf;

        /// <summary>The bar of the page with the microphones is there to be looked at.</summary>
        public static bool Listens => RadioMenu.Open && Shows(Leaf.Mics);

        /// <param name="radio">The radio's own picture, which has to come after this one, so it lies above it.</param>
        public static void Build(Transform root, MenuLayout layout, RectTransform radio)
        {
            _layout = layout;
            _radio = radio;
            RawImage body = RadioMenu.Make<RawImage>("panel", root);
            body.texture = RadioMenu.Picture("panel.png");
            _panel = body.rectTransform;
            _panel.SetSiblingIndex(radio.GetSiblingIndex());
            _panel.anchorMin = _panel.anchorMax = Vector2.zero;
            _panel.pivot = new Vector2(0f, 1f);
            _panel.sizeDelta = new Vector2(layout.PanelWide, layout.PanelHigh);
            Part glass = layout.PanelScreen;
            _painter = new Painter(Mathf.RoundToInt(glass.Wide) * RadioPage.Sharp, Mathf.RoundToInt(glass.High) * RadioPage.Sharp);
            _screen = RadioMenu.Glass(_painter, "PilotRadio players");
            RawImage screen = RadioMenu.Make<RawImage>("glass of the panel", _panel);
            screen.texture = _screen;
            RadioMenu.Fit(screen.rectTransform, new Rect(glass.X, glass.Y, glass.Wide, glass.High));
            _told = "";
        }

        /// <summary>Out, or away. While the other page is there, only the page changes.</summary>
        public static void Toggle(Leaf leaf, float screenWide)
        {
            Open = !Shows(leaf);
            if (!Open)
                return;
            _leaf = leaf;
            _first = 0;
            _nextList = 0f;
            if (_out <= 0f)
                _left = Leftward(screenWide);
        }

        /// <summary>The radio has been moved: where there's no room any more, it comes out on the other side.</summary>
        public static void Moved(float screenWide)
        {
            if (_left == Leftward(screenWide))
                return;
            _left = !_left;
            _out = 0f;
        }

        private static bool Leftward(float screenWide) =>
            _radio.anchoredPosition.x + _layout.Width - _layout.PanelTuck + _layout.PanelWide > screenWide && _radio.anchoredPosition.x + _layout.PanelTuck >= _layout.PanelWide;

        /// <summary>Every frame while the radio is out.</summary>
        public static void Tick(Part? under, bool down)
        {
            _out = Mathf.MoveTowards(_out, Open ? 1f : 0f, Time.unscaledDeltaTime / Slide);
            _panel.gameObject.SetActive(_out > 0f);
            if (_out <= 0f)
                return;
            // Quick at first, and it comes to rest softly.
            float eased = 1f - (1f - _out) * (1f - _out), behind = _left ? 20f : _layout.Width - _layout.PanelWide - 20f, beside = _left ? _layout.PanelTuck - _layout.PanelWide : _layout.Width - _layout.PanelTuck;
            _panel.anchoredPosition = _radio.anchoredPosition + new Vector2(Mathf.Lerp(behind, beside, eased), -_layout.PanelDown);
            if (Time.unscaledTime >= _nextList)
                Look();
            Paint(under, down);
        }

        private static void Look()
        {
            _nextList = Time.unscaledTime + 0.25f;
            if (_leaf == Leaf.Mics)
                MicList.Tick();
            if (_leaf != Leaf.Players)
            {
                Scroll(0);
                return;
            }
            uint[]? with = Air.With;
            List<Mate> mates = Air.Playing ? World.Others() : new List<Mate>();
            // A host with an older version doesn't say who has a radio, so it's everyone on the same side then.
            mates.RemoveAll(one => with != null ? Array.IndexOf(with, one.Id) < 0 : !one.Ours);
            mates.Sort((a, b) => a.Ours != b.Ours ? (a.Ours ? -1 : 1) : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase) is int by && by != 0 ? by : a.Id.CompareTo(b.Id));
            _mates = mates;
            Scroll(0);
        }

        /// <summary>How many there are on this page, and how many of them fit on the glass.</summary>
        private static int Count => _leaf == Leaf.Mics ? MicList.Count : _leaf == Leaf.Settings ? SettingsList.Count : _mates.Count;
        private static int Room => _layout.Rows.Count - (_leaf == Leaf.Mics ? MicPage.Above : _leaf == Leaf.Settings ? SettingsPage.Above : 0);

        private static void Scroll(int by) => _first = Mathf.Clamp(_first + by, 0, Mathf.Max(0, Count - Room));

        /// <summary>Over a name the wheel is for how loud they are. Over the keys beside the names, and everywhere else on the panel, it moves the list.</summary>
        public static void Wheel(Vector2 at, Part? under, float steps)
        {
            if (In(under) is Mate mate && !Mutes.Has(mate.Steam) && On(at).x < under!.X + under.Wide - 64f)
                Volumes.Set(mate.Id, mate.Steam, MenuLayout.Turned(Volumes.Of(mate.Steam), steps));
            else if (SetIn(under) is int set && set >= 0)
                SettingsList.Turn(set, steps);
            else
                Scroll(steps > 0f ? -1 : 1);
        }

        // ---- The mouse ----

        private static Vector2 On(Vector2 at) => new Vector2(at.x - (_panel.anchoredPosition.x - _radio.anchoredPosition.x), at.y - _layout.PanelDown);

        /// <param name="at">On the radio, from its upper left.</param>
        public static bool Has(Vector2 at) => _out > 0f && On(at) is Vector2 on && on.x >= 8f && on.y >= 8f && on.x < _layout.PanelWide - 8f && on.y < _layout.PanelHigh - 8f;

        /// <summary>What's there. Only once it has come out, and only rows with somebody in them.</summary>
        public static Part? At(Vector2 at)
        {
            if (!Open || _out < 1f || !(On(at) is Vector2 on) || !(_layout.OnPanel(on.x, on.y) is Part part))
                return null;
            return part == _layout.Fold || In(part) != null || MicIn(part) >= 0 || SetIn(part) >= 0 ? part : null;
        }

        private static Mate? In(Part? row)
        {
            int at = row == null || _leaf != Leaf.Players ? -1 : _layout.Rows.FindIndex(one => one.Name == row.Name);
            return at >= 0 && _first + at < _mates.Count ? _mates[_first + at] : (Mate?)null;
        }

        /// <summary>The microphone in that row, counted from the first of all, or -1.</summary>
        private static int MicIn(Part? row)
        {
            int at = row == null || _leaf != Leaf.Mics ? -1 : _layout.Rows.FindIndex(one => one.Name == row.Name) - MicPage.Above;
            return at >= 0 && _first + at < MicList.Count ? _first + at : -1;
        }

        /// <summary>The setting in that row, counted from the first of all, or -1.</summary>
        private static int SetIn(Part? row)
        {
            int at = row == null || _leaf != Leaf.Settings ? -1 : _layout.Rows.FindIndex(one => one.Name == row.Name) - SettingsPage.Above;
            return at >= 0 && _first + at < SettingsList.Count ? _first + at : -1;
        }

        /// <summary>The button went down there. Whoever is in that row then is meant, even if the list moves before it's let go.</summary>
        public static void Grab(Part? part) => _grabbed = In(part)?.Id ?? 0;

        public static void Press(Part part)
        {
            if (part == _layout.Fold)
                Open = false;
            else if (In(part) is Mate mate && mate.Id == _grabbed)
                Mutes.Set(mate.Id, mate.Steam, !Mutes.Has(mate.Steam));
            else if (MicIn(part) is int mic && mic >= 0)
                MicList.Press(mic);
            else if (SetIn(part) is int set && set >= 0)
                SettingsList.Press(set);
        }

        public static string? HintOf(Part? part)
        {
            if (part != null && part == _layout.Fold)
                return _leaf == Leaf.Settings ? "PUT THE SETTINGS AWAY" : "PUT THE LIST AWAY";
            if (SetIn(part) is int set && set >= 0)
                return SettingsList.HintOf(set);
            if (MicIn(part) is int mic && mic >= 0)
                return mic == 0 ? "THE MICROPHONE THAT WINDOWS USES" : Letters.Plain(MicList.Whole(mic), "MICROPHONE", 60);
            if (!(In(part) is Mate mate))
                return null;
            string name = Letters.Plain(mate.Name, "PLAYER", 20);
            return Mutes.Has(mate.Steam) ? $"CLICK TO HEAR {name} AGAIN" : $"WHEEL: HOW LOUD {name} IS. CLICK: MUTE. ONLY FOR YOU";
        }

        // ---- What it looks like ----

        private static void Paint(Part? under, bool down)
        {
            if (_work != null)
            {
                if (!_work.IsCompleted)
                    return;
                Task done = _work;
                _work = null;
                done.GetAwaiter().GetResult();
                _screen!.SetPixelData(_painter.Pixels, 0);
                _screen.Apply(true);
            }
            if (Time.unscaledTime < _nextPaint)
                return;
            _nextPaint = Time.unscaledTime + 0.03f;
            if (_leaf == Leaf.Mics)
            {
                PaintMics(under, down);
                return;
            }
            if (_leaf == Leaf.Settings)
            {
                PaintSettings(under, down);
                return;
            }
            var rows = new MateRow[Math.Min(_layout.Rows.Count, _mates.Count - _first)];
            for (int i = 0; i < rows.Length; i++)
            {
                Mate mate = _mates[_first + i];
                rows[i] = new MateRow(Letters.Plain(mate.Name, "PLAYER"), mate.Ours, Mutes.Has(mate.Steam), Air.Talks(mate.Id), Volumes.Of(mate.Steam));
            }
            var view = new PlayerView
            {
                Rows = rows, First = _first, All = _mates.Count, Under = under?.Name ?? "", Down = down,
                Count = _mates.Count == 0 ? "" : Air.With == null ? _mates.Count + " ON YOUR SIDE" : _mates.Count == 1 ? "1 RADIO" : _mates.Count + " RADIOS",
                Nobody = Air.Playing ? "NOBODY ELSE WITH A RADIO" : "ONLY IN A MATCH WITH OTHERS",
            };
            string all = $"{string.Join("|", rows)}|{view.First}|{view.All}|{view.Count}|{view.Nobody}|{view.Under}|{view.Down}|{Art.Given}";
            if (all == _told)
                return;
            _told = all;
            _work = Task.Run(() =>
            {
                PlayerPage.Draw(_painter, _layout, view);
                RadioPage.Glow(_painter.Pixels);
            });
        }

        private static void PaintSettings(Part? under, bool down)
        {
            var rows = new SetRow[Mathf.Clamp(SettingsList.Count - _first, 0, Room)];
            for (int i = 0; i < rows.Length; i++)
                rows[i] = SettingsList.RowOf(_first + i);
            var view = new SetView { Rows = rows, Under = under?.Name ?? "", Down = down };
            string all = $"settings|{string.Join("|", rows)}|{view.Under}|{view.Down}|{Art.Given}";
            if (all == _told)
                return;
            _told = all;
            _work = Task.Run(() =>
            {
                SettingsPage.Draw(_painter, _layout, view);
                RadioPage.Glow(_painter.Pixels);
            });
        }

        private static void PaintMics(Part? under, bool down)
        {
            var rows = new string[Mathf.Clamp(MicList.Count - _first, 0, Room)];
            for (int i = 0; i < rows.Length; i++)
                rows[i] = MicList.NameOf(_first + i);
            // In whole dB, so it's only drawn again when there's something to see.
            var view = new MicView
            {
                Rows = rows, First = _first, All = MicList.Count, Used = MicList.Used, Open = Mic.Works, State = Mic.Check.State, Level = Sound.Gain(Mathf.Round(Sound.Db(Mic.Check.Now))),
                Under = under?.Name ?? "", Down = down,
            };
            string all = $"mics|{string.Join("|", rows)}|{view.First}|{view.All}|{view.Used}|{view.Open}|{view.State}|{(view.Open ? view.Level : 0f)}|{view.Under}|{view.Down}|{Art.Given}";
            if (all == _told)
                return;
            _told = all;
            _work = Task.Run(() =>
            {
                MicPage.Draw(_painter, _layout, view);
                RadioPage.Glow(_painter.Pixels);
            });
        }
    }
}
