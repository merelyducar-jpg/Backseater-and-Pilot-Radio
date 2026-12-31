using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using CrewStations;
using NuclearOption.MissionEditorScripts;
using UnityEngine;
using UnityEngine.UI;

namespace PilotRadio
{
    /// <summary>
    /// The radio on the screen: a knob each for how loud the radio and the intercom are, and three keys on its glass, in the look of
    /// the game's cockpits. While it's open the mouse belongs to
    /// it: the game's own is switched off, so moving it doesn't fly the plane or turn the head, and a click doesn't fire. Stick, throttle and
    /// keyboard go on as ever. It never does anything on its own, so everything in here can also be set in the settings file.
    /// </summary>
    internal static class RadioMenu
    {
        /// <summary>A flag of our own. The game's go up to 256, the crew mod has 0x4000 and CrewStations 0x2000.</summary>
        private const CursorFlags Ours = (CursorFlags)0x1000;

        private static MenuLayout _layout = null!;
        private static Painter _painter = null!;
        private static Texture2D? _screen;
        /// <summary>The glass is drawn on another thread, and only when something on it has changed.</summary>
        private static Task? _work;
        private static GameObject? _root;
        private static RectTransform _set = null!;
        private static readonly Dictionary<string, RectTransform> Knobs = new Dictionary<string, RectTransform>();
        private const string Me = "radio";
        private static bool _asked, _beside, _paused;
        private static GameState _state;
        private static int _escaped = -9;
        private static Part? _held;
        private static bool _moving;
        private static float _rest, _nextPaint, _scale;
        private static Vector2 _last;
        private static string _told = "", _said = "";
        private static float _saidUntil;

        public static bool Open { get; private set; }

        /// <summary>All of it, once it has been put together. For the test, which photographs it.</summary>
        internal static GameObject? Root => _root;

        /// <summary>The TEST key is down, which is the same as the key for the radio check.</summary>
        public static bool Testing => Open && _held?.Name == "TEST";

        private static bool Wanted => Settings.Menu.Value != KeyCode.None && Input.GetKeyDown(Settings.Menu.Value) || Settings.MenuButton.Pressed;

        public static void Tick()
        {
            Face.Tick();
            if (Settings.MenuButton.Listen() is string news)
                Display.Tell(news);
            // The radio's own key doesn't put it away while it's listening for another.
            bool listening = Recorder.On;
            Recorder.Tick();
            if (!listening && Application.isFocused && !InputFieldChecker.InsideInputField && Wanted)
                Toggle();
            // Under its glass no menu of the game could be clicked, so it goes away for one, and with the match it was taken out in.
            bool paused = GameplayUI.GameIsPaused;
            GameState now = GameManager.gameState;
            if (Open && ((paused && !_paused) || now != _state || (Input.GetKeyDown(KeyCode.Escape) && !Recorder.Busy)))
            {
                _escaped = Time.frameCount;
                Close();
            }
            (_paused, _state) = (paused, now);
            if (Open)
                Use();
            // By the button in the crew window. Its click has to be over first.
            if (_asked && !Pressed)
            {
                _asked = false;
                _beside = !Open;
                Toggle();
            }
        }

        /// <summary>Escape has put the radio away in this frame, or is about to, and does nothing else then.</summary>
        public static bool TookEscape => Open || _escaped == Time.frameCount;

        /// <summary>Out, or away, as soon as the mouse button is up.</summary>
        public static void Ask() => _asked = true;

        /// <summary>The radio or its list is under the mouse, or is being dragged, so a click there is for nothing behind it.</summary>
        public static bool Covers(Vector2 mouse) => Open && _layout != null && (_held != null || _moving || _layout.Body.Has(On(mouse).x, On(mouse).y) || PlayerPanel.Has(On(mouse)));

        private static void Toggle()
        {
            if (Open)
                Close();
            else
                Show();
        }

        private static void Show()
        {
            // A button that's down belongs to the game until it's let go.
            if (Pressed)
                return;
            if (_root == null)
                try { Build(); }
                catch
                {
                    // Half of it would lie over the game's buttons, and never be finished.
                    if (_root != null)
                        UnityEngine.Object.Destroy(_root);
                    _root = null;
                    throw;
                }
            _root!.SetActive(true);
            Open = true;
            _nextPaint = 0f;
            Face.Want();
            CursorManager.SetFlag(Ours, true);
            CrewCore.MouseLoan.Take(Me);
            Place();
        }

        public static void Close()
        {
            if (!Open)
                return;
            Open = false;
            _asked = _beside = false;
            Recorder.Stop();
            _held = null;
            _moving = false;
            CursorManager.SetFlag(Ours, false);
            // The game gets its mouse back once no button is down any more, so the last click isn't a shot.
            CrewCore.MouseLoan.GiveSoon(Me);
            if (_root != null)
                _root.SetActive(false);
        }

        /// <summary>After a fault in here: the mouse always comes back.</summary>
        public static void Force()
        {
            Close();
            Recorder.Force();
        }

        private static bool Pressed => CrewCore.MouseLoan.Pressed;

        // ---- The mouse on it ----

        private static void Use()
        {
            if (_scale != Scale)
                Place();
            Vector2 mouse = Input.mousePosition;
            Vector2 at = On(mouse);
            // The radio lies above the panel beside it.
            bool mine = _layout.Body.Has(at.x, at.y);
            Part? under = mine ? _layout.At(at.x, at.y) : PlayerPanel.At(at);
            if (Input.GetMouseButtonDown(0))
            {
                if (Recorder.On && under?.Name != (Recorder.For == Settings.Talk ? "KEYRADIO" : "KEYCREW"))
                    Recorder.Stop();
                _held = under;
                _moving = under == null && (mine || PlayerPanel.Has(at));
                PlayerPanel.Grab(under);
                _rest = 0f;
                if (under != null && !under.Knob)
                    Plugin.Speaker.Click(true);
            }
            else if (Input.GetMouseButton(0) && _held != null && _held.Knob)
                Drag(_held, mouse - _last);
            else if (Input.GetMouseButton(0) && _moving)
                Move(mouse - _last);
            if (!Input.GetMouseButton(0) && (_held != null || _moving))
            {
                if (_held != null && !_held.Knob)
                    Plugin.Speaker.Click(false);
                if (_held != null && _held == under)
                    Press(_held);
                else if (_moving)
                {
                    Remember();
                    PlayerPanel.Moved(Screen.width / _scale);
                }
                _held = null;
                _moving = false;
                if (!Open)
                    return;
            }
            _last = mouse;
            float wheel = Input.mouseScrollDelta.y;
            if (wheel != 0f && under != null && under.Knob)
                Turn(under, wheel > 0f ? Mathf.Max(1f, Mathf.Round(wheel)) : Mathf.Min(-1f, Mathf.Round(wheel)));
            else if (wheel != 0f && !mine && PlayerPanel.Has(at))
                PlayerPanel.Wheel(at, under, wheel > 0f ? Mathf.Max(1f, Mathf.Round(wheel)) : Mathf.Min(-1f, Mathf.Round(wheel)));
            PlayerPanel.Tick(_held ?? under, _held != null && _held == under);
            Paint(under);
        }

        private static void Press(Part part)
        {
            switch (part.Name)
            {
                case "HOT": Talk.Always(!Settings.AlwaysOn.Value); break;
                case "CLOSE": Close(); break;
                case "LOG": (_said, _saidUntil) = (SessionLogs.Plugin.Mark(), Time.unscaledTime + 6f); break;
                case "PLAYERS": PlayerPanel.Toggle(Leaf.Players, Screen.width / _scale); break;
                case "MIC": PlayerPanel.Toggle(Leaf.Mics, Screen.width / _scale); break;
                case "SETTINGS": PlayerPanel.Toggle(Leaf.Settings, Screen.width / _scale); break;
                case "KEYRADIO": Record(Settings.Talk, "THE TEAM"); break;
                case "KEYCREW": Record(Settings.Intercom, "THE INTERCOM"); break;
                default: PlayerPanel.Press(part); break;
            }
        }

        private static void Record(TalkKey key, string name)
        {
            if (Recorder.For == key)
                Recorder.Stop();
            else
                Recorder.Start(key, name);
        }

        /// <summary>Up or to the right is louder. Twelve pixels are a step, on a screen with 1080 lines.</summary>
        private static void Drag(Part knob, Vector2 by)
        {
            _rest += (by.x + by.y) / (12f * Screen.height / 1080f);
            int steps = (int)_rest;
            if (steps == 0)
                return;
            _rest -= steps;
            Turn(knob, steps);
        }

        private static void Turn(Part knob, float steps)
        {
            BepInEx.Configuration.ConfigEntry<float> volume = VolumeOf(knob.Name);
            float now = MenuLayout.Turned(volume.Value, steps);
            if (Mathf.Approximately(now, volume.Value))
                return;
            volume.Value = now;
            // So there's something to hear while nobody talks.
            Plugin.Speaker.Sample(knob.Name == "CREW" ? Net.Intercom : Net.Team);
        }

        private static BepInEx.Configuration.ConfigEntry<float> VolumeOf(string knob) => knob == "CREW" ? Settings.CrewVolume : Settings.Volume;

        private static string HintOf(Part? part)
        {
            switch (part?.Name)
            {
                case "RADIO": return "TEAM VOLUME: TURN WITH THE WHEEL, OR HOLD AND DRAG";
                case "CREW": return "CREW VOLUME: TURN WITH THE WHEEL, OR HOLD AND DRAG";
                case "HOT": return Settings.AlwaysOn.Value ? "INTERCOM BACK TO TALKING BY KEY" : "INTERCOM ALWAYS ON: OPENS WHEN YOU SPEAK";
                case "LOG": return "SOMETHING WRONG? THIS WRITES IT INTO THE LOG";
                case "TEST": return "HOLD AND SPEAK, THEN LET GO AND HEAR YOURSELF";
                case "KEYRADIO": case "KEYCREW": return "CLICK TO SET ANOTHER KEY OR STICK BUTTON";
                case "CLOSE": return "PUT THE RADIO AWAY";
                case "PLAYERS": return PlayerPanel.Shows(Leaf.Players) ? "PUT THE LIST AWAY" : "WHO HAS A RADIO, AND HOW LOUD YOU WANT THEM";
                case "MIC": return PlayerPanel.Shows(Leaf.Mics) ? "PUT THE LIST AWAY" : "WHICH MICROPHONE, AND WHETHER IT'S SET WELL";
                case "SETTINGS": return PlayerPanel.Shows(Leaf.Settings) ? "PUT THE SETTINGS AWAY" : "THE HELMET'S SOUND, AND THE PILOT'S BREATHING";
                default: return PlayerPanel.HintOf(part) is string hint ? hint : part == null && !PlayerPanel.Shows(Leaf.Mics) && Mic.Works && Mic.Check.State == MicState.Loud ? "YOUR MICROPHONE IS TOO LOUD: LOOK AT MIC" : Settings.Menu.Value == KeyCode.None ? "" : $"{Settings.Menu.Value.ToString().ToUpperInvariant()} PUTS THE RADIO AWAY";
            }
        }

        // ---- What it looks like ----

        private static RadioView View(Part? under) => new RadioView
        {
            Radio = Settings.Volume.Value, Crew = Settings.CrewVolume.Value, Hot = Settings.AlwaysOn.Value, Talking = Talk.On is Net net ? (int)net : -1, OnRadio = Display.Who(Net.Team), OnCrew = Display.Who(Net.Intercom),
            RadioKey = Settings.Talk.Short, CrewKey = Settings.Intercom.Short, Test = Talk.Test, Under = (_held ?? under)?.Name ?? "", Hint = Recorder.Line.Length > 0 ? Recorder.Line : Time.unscaledTime < _saidUntil ? _said : HintOf(_held ?? under), Asks = !Recorder.On ? -1 : Recorder.For == Settings.Talk ? 1 : 0, Down = _held != null && _held == under, List = PlayerPanel.Shows(Leaf.Players), Mics = PlayerPanel.Shows(Leaf.Mics), Sets = PlayerPanel.Shows(Leaf.Settings), MicWrong = Mic.Works && MicPage.Wrong(Mic.Check.State),
        };

        private static void Paint(Part? under)
        {
            foreach (KeyValuePair<string, RectTransform> knob in Knobs)
                knob.Value.localRotation = Quaternion.Euler(0f, 0f, -MenuLayout.Angle(VolumeOf(knob.Key).Value));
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
            RadioView view = View(under);
            string all = $"{view.Radio}|{view.Crew}|{view.Hot}|{view.Talking}|{view.OnRadio}|{view.OnCrew}|{view.Test}|{view.Under}|{view.Hint}|{view.Asks}|{view.RadioKey}|{view.CrewKey}|{view.Down}|{view.List}|{view.Mics}|{view.Sets}|{view.MicWrong}|{Art.Given}";
            if (all == _told)
                return;
            _told = all;
            _work = Task.Run(() =>
            {
                RadioPage.Draw(_painter, _layout, view);
                RadioPage.Glow(_painter.Pixels);
            });
        }

        // ---- Where it is ----

        private static float Scale => Screen.height / 1080f * Settings.MenuSize.Value;

        private static Vector2 On(Vector2 mouse)
        {
            Vector2 corner = _set.anchoredPosition;
            return new Vector2(mouse.x / _scale - corner.x, corner.y - mouse.y / _scale);
        }

        private static void Place()
        {
            _scale = Scale;
            _root!.GetComponent<CanvasScaler>().scaleFactor = _scale;
            float wide = Screen.width / _scale, high = Screen.height / _scale, left = Settings.MenuLeft.Value, top = Settings.MenuTop.Value;
            // Opened from the crew window it goes over the drawing of the aircraft, where nothing can be clicked. Where the player has put it stays in the settings.
            if (_beside)
                (left, top) = (0.5f - _layout.Width / wide / 2f, 0.2f);
            _set.anchoredPosition = new Vector2(Mathf.Clamp(left * wide, 0f, Mathf.Max(0f, wide - _layout.Width)), Mathf.Clamp(high - top * high, Mathf.Min(high, _layout.Height), high));
        }

        private static void Move(Vector2 by)
        {
            float wide = Screen.width / _scale, high = Screen.height / _scale;
            Vector2 to = _set.anchoredPosition + by / _scale;
            _set.anchoredPosition = new Vector2(Mathf.Clamp(to.x, 0f, Mathf.Max(0f, wide - _layout.Width)), Mathf.Clamp(to.y, Mathf.Min(high, _layout.Height), high));
        }

        private static void Remember()
        {
            Settings.MenuLeft.Value = Mathf.Clamp01(_set.anchoredPosition.x * _scale / Screen.width);
            Settings.MenuTop.Value = Mathf.Clamp01(1f - _set.anchoredPosition.y * _scale / Screen.height);
        }

        // ---- Putting it together, once ----

        /// <summary>For the test in Unity, which has no such files inside it.</summary>
        internal static Func<string, byte[]>? From = null;

        private static byte[] File(string name)
        {
            if (From != null)
                return From(name);
            using Stream from = typeof(RadioMenu).Assembly.GetManifestResourceStream("PilotRadio.menu." + name) ?? throw new FileNotFoundException(name);
            var bytes = new byte[from.Length];
            for (int at = 0, got; at < bytes.Length && (got = from.Read(bytes, at, bytes.Length - at)) > 0;)
                at += got;
            return bytes;
        }

        internal static Texture2D Picture(string name)
        {
            var picture = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = "PilotRadio " + name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.HideAndDontSave };
            if (!picture.LoadImage(File(name)))
                throw new FormatException(name + " can't be read.");
            return picture;
        }

        /// <summary>A black glass for what the painter draws.</summary>
        internal static Texture2D Glass(Painter painter, string name)
        {
            var glass = new Texture2D(painter.Width, painter.Height, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.HideAndDontSave };
            RadioPage.Glow(painter.Pixels);
            glass.SetPixelData(painter.Pixels, 0);
            glass.Apply(true);
            return glass;
        }

        internal static void Build()
        {
            _layout = MenuLayout.Read(System.Text.Encoding.UTF8.GetString(File("layout.txt")));
            _root = new GameObject("PilotRadio radio") { hideFlags = HideFlags.HideAndDontSave };
            UnityEngine.Object.DontDestroyOnLoad(_root);
            Canvas canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            _root.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            // Clear glass before the game's own buttons, which would get the clicks otherwise.
            _root.AddComponent<GraphicRaycaster>();
            Image glass = Make<Image>("glass", _root.transform);
            glass.color = Color.clear;
            glass.canvasRenderer.cullTransparentMesh = false;
            (glass.rectTransform.anchorMin, glass.rectTransform.anchorMax) = (Vector2.zero, Vector2.one);
            glass.rectTransform.offsetMin = glass.rectTransform.offsetMax = Vector2.zero;

            RawImage body = Make<RawImage>("set", _root.transform);
            body.texture = Picture("radio.png");
            body.raycastTarget = false;
            _set = body.rectTransform;
            _set.anchorMin = _set.anchorMax = Vector2.zero;
            _set.pivot = new Vector2(0f, 1f);
            _set.sizeDelta = new Vector2(_layout.Width, _layout.Height);

            _painter = new Painter(Mathf.RoundToInt(_layout.Screen.Wide) * RadioPage.Sharp, Mathf.RoundToInt(_layout.Screen.High) * RadioPage.Sharp);
            _screen = Glass(_painter, "PilotRadio glass");
            RawImage screen = Make<RawImage>("glass of the radio", _set);
            screen.texture = _screen;
            Fit(screen.rectTransform, new Rect(_layout.Screen.X, _layout.Screen.Y, _layout.Screen.Wide, _layout.Screen.High));

            Texture2D cap = Picture("knob.png");
            Knobs.Clear();
            foreach (Part knob in _layout.Parts)
                if (knob.Knob)
                {
                    RawImage image = Make<RawImage>(knob.Name, _set);
                    image.texture = cap;
                    // The picture is 2.3 times the knob's radius wide.
                    float wide = knob.Radius / 1.2f * 2.3f;
                    (image.rectTransform.anchorMin, image.rectTransform.anchorMax, image.rectTransform.pivot) = (new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0.5f, 0.5f));
                    image.rectTransform.sizeDelta = new Vector2(wide, wide);
                    image.rectTransform.anchoredPosition = new Vector2(knob.X, -knob.Y);
                    Knobs[knob.Name] = image.rectTransform;
                }
            PlayerPanel.Build(_root.transform, _layout, _set);
            _root.SetActive(false);
            _told = "";
        }

        internal static T Make<T>(string name, Transform on) where T : Graphic
        {
            var made = new GameObject(name);
            made.transform.SetParent(on, false);
            T graphic = made.AddComponent<T>();
            graphic.raycastTarget = name == "glass";
            return graphic;
        }

        /// <summary>In the picture's own pixels, from its upper left.</summary>
        internal static void Fit(RectTransform part, Rect at)
        {
            (part.anchorMin, part.anchorMax, part.pivot) = (new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f));
            part.sizeDelta = at.size;
            part.anchoredPosition = new Vector2(at.x, -at.y);
        }
    }
}
