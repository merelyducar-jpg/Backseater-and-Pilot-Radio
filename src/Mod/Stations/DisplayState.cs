using System;

namespace CrewStations
{
    /// <summary>What the glass shows. Stock is the game's own picture, with nothing of ours in front of it.</summary>
    /// <remarks>Targets is the list of targets, and came last. A PC with a version before 0.13.0 doesn't know it, and leaves the screen alone while it's open.</remarks>
    internal enum Page { Stock, Map, Camera, Flight, Systems, Targets }

    internal enum Press { Ignored, Changed, NoFeed }

    /// <summary>What has become of the picture on the camera page: one came in where there was none, it's gone or another took its place, or this seat may no longer watch.</summary>
    internal enum Turn { None, Came, Lost, Closed }

    /// <summary>Pictures this seat may watch. Each is a view, never a claim on a gun, a sensor or the pilot's camera.</summary>
    [Flags]
    internal enum Feeds { None = 0, Nose = 1, Target = 2, Gun = 4 }

    /// <summary>What the map page remembers.</summary>
    internal sealed class MapMemory
    {
        /// <summary>Metres across the map's outer ring, and how much of that the ruler shows.</summary>
        public static readonly float[] Ranges = { 5000f, 10000f, 20000f, 40000f, 80000f }, Rulers = { 1000f, 2500f, 5000f, 10000f, 20000f };

        public bool Follow = true;

        /// <summary>The middle in the world's metres east and north, when it doesn't follow the aircraft.</summary>
        public float X, Z;

        public int Range = 3;
        public bool Radars;

        /// <summary>The contact picked on this display, or 0.</summary>
        public uint Contact;

        public float Metres => Ranges[Range];

        public float Ruler => Rulers[Range];

        /// <summary>Back to following the aircraft. False when it already did.</summary>
        public bool Home()
        {
            bool moved = !Follow;
            Follow = true;
            return moved;
        }

        public bool Step(int by)
        {
            int to = Math.Max(0, Math.Min(Ranges.Length - 1, Range + by));
            bool moved = to != Range;
            Range = to;
            return moved;
        }

        /// <summary>Everything, to compare before and after. Following, the place is wherever the aircraft is.</summary>
        public string Told() => $"{(Follow ? "following" : $"{X:R} {Z:R}")} {Told(false)}";

        /// <summary>For the log, which gets no positions.</summary>
        public string Told(bool place) => $"{(!place ? "" : Follow ? "following the aircraft, " : "moved by hand, ")}range {Metres:0} m, contact {Contact}, RDR {(Radars ? "on" : "off")}";
    }

    /// <summary>How this seat looks through a picture. Nothing outside this display moves with it.</summary>
    internal sealed class CameraMemory
    {
        /// <summary>Degrees down at rest. Straight ahead the aircraft's own nose fills a quarter of the picture, like this a tenth.</summary>
        public const float Rest = 10f;

        public int Zoom = 1;

        /// <summary>Degrees right and down from the aircraft's own direction.</summary>
        public float Yaw, Pitch = Rest;

        public void Recentre()
        {
            Yaw = 0f;
            Pitch = Rest;
        }

        public bool Step(int by)
        {
            int to = by > 0 ? Math.Min(4, Zoom * 2) : Math.Max(1, Zoom / 2);
            bool moved = to != Zoom;
            Zoom = to;
            return moved;
        }
    }

    /// <summary>
    /// The pages of one display, for one seat in one aircraft on one sortie; a new one is made for the next. No game or Unity
    /// types, so it can be tested outside the game. It is told what is allowed and never grants anything.
    /// Follows the state class in the crew station kit, with the game's own picture as one more page to come back to.
    /// </summary>
    internal sealed class DisplayState
    {
        private readonly Page _start, _home;
        private Page _before;

        public Page Page { get; private set; }
        public bool Powered { get; private set; }

        /// <summary>The picture on the camera page, or None on any other.</summary>
        public Feeds Feed { get; private set; }

        /// <summary>The picture picked last, for the next time there is a choice.</summary>
        public Feeds Preferred { get; private set; } = Feeds.Nose;

        public MapMemory Map { get; private set; } = new MapMemory();
        public CameraMemory Camera { get; private set; } = new CameraMemory();

        /// <summary>Which part of a long list of systems is on, from 0.</summary>
        public int Sheet { get; private set; }

        /// <param name="home">What's on when no page is: the game's own picture, or on a monitor of ours, which has none, the map.</param>
        public DisplayState(Page start, Page home = Page.Stock)
        {
            _home = home;
            _start = start == Page.Camera || start == Page.Stock ? home : start;
            Page = _before = _start;
        }

        /// <summary>The page CAM goes back to.</summary>
        public Page Before => Page == Page.Camera ? _before : Page;

        /// <summary>Without power everything goes back to how it started.</summary>
        /// <returns>Whether that changed anything.</returns>
        public bool Power(bool on)
        {
            if (on == Powered)
                return false;
            Powered = on;
            if (!on)
            {
                Page = _before = _start;
                Feed = Feeds.None;
                Preferred = Feeds.Nose;
                Map = new MapMemory();
                Camera = new CameraMemory();
                Sheet = 0;
            }
            return true;
        }

        /// <summary>
        /// CAM opens a picture and, pressed again, goes back to the page before it. Without a picture the page opens all the same, says
        /// what's missing, and has the picture as soon as there is one. Up to 0.18.1 it refused, and 25 of 31 presses ended that way. A
        /// lit page key goes back to the game's own picture.
        /// </summary>
        /// <param name="allowed">What this seat may watch right now.</param>
        /// <param name="may">Whether it may watch anything, if it were there.</param>
        public Press Key(Page key, Feeds allowed, bool may = false)
        {
            if (!Powered || key == Page.Stock)
                return Press.Ignored;
            if (key == Page.Camera)
            {
                if (Page == Page.Camera)
                {
                    Close();
                    return Press.Changed;
                }
                Feeds feed = Choose(Preferred, allowed);
                if (feed == Feeds.None && !may)
                    return Press.NoFeed;
                _before = Page;
                Page = Page.Camera;
                Feed = feed;
                return Press.Changed;
            }
            Page = Page == key ? _home : key;
            Feed = Feeds.None;
            return Press.Changed;
        }

        /// <summary>The player picks one of several pictures.</summary>
        public bool Pick(Feeds feed, Feeds allowed)
        {
            if (Page != Page.Camera || feed == Feed || (feed != Feeds.Nose && feed != Feeds.Target) || (allowed & feed) == 0)
                return false;
            Feed = Preferred = feed;
            return true;
        }

        /// <summary>
        /// Every frame on the camera page. When the picture is gone, takes the other one or waits without any. The old one is never
        /// left on. When this seat may no longer watch, it goes back to the page before.
        /// </summary>
        public Turn Check(Feeds allowed, bool may)
        {
            if (Page != Page.Camera)
                return Turn.None;
            if (!may)
            {
                Close();
                return Turn.Closed;
            }
            if ((allowed & Feed) != 0)
                return Turn.None;
            Feeds was = Feed;
            Feed = Choose(Preferred, allowed);
            return Feed == was ? Turn.None : was == Feeds.None ? Turn.Came : Turn.Lost;
        }

        /// <summary>Puts the game's own picture back, as when this seat starts flying. What the map remembers stays.</summary>
        /// <returns>Whether something else was on.</returns>
        public bool Restore()
        {
            bool was = Page != _home;
            Page = _before = _home;
            Feed = Feeds.None;
            return was;
        }

        /// <summary>The next part of the list of systems, and after the last one the first.</summary>
        /// <param name="sheets">How many there are now. The list gets shorter when a rack is empty.</param>
        public void NextSheet(int sheets) => Sheet = Sheet + 1 < sheets ? Sheet + 1 : 0;

        public static Feeds Choose(Feeds preferred, Feeds allowed) =>
            (allowed & preferred) != 0 ? preferred : (allowed & Feeds.Nose) != 0 ? Feeds.Nose : (allowed & Feeds.Target) != 0 ? Feeds.Target : allowed & Feeds.Gun;

        private void Close()
        {
            Page = _before;
            Feed = Feeds.None;
        }
    }

    /// <summary>What a seat may watch at this moment.</summary>
    internal static class Grant
    {
        /// <param name="powered">The display has power.</param>
        /// <param name="may">The crew system lets this seat watch. Without that nothing else counts, however fresh a picture is.</param>
        /// <param name="nose">There is a picture from the nose, and it's coming in.</param>
        /// <param name="target">The same for the target camera.</param>
        public static Feeds Of(bool powered, bool may, bool nose, bool target) =>
            !powered || !may ? Feeds.None : (nose ? Feeds.Nose : Feeds.None) | (target ? Feeds.Target : Feeds.None);

        /// <summary>On a monitor of ours CAM has the gun page and nothing else.</summary>
        /// <param name="gun">There's a gun turret on the aircraft.</param>
        public static Feeds OfGun(bool powered, bool may, bool gun) => powered && may && gun ? Feeds.Gun : Feeds.None;
    }

    /// <summary>
    /// Whether the mouse may be out on the display. One press of the key brings it out, and the next one gives it back. When what
    /// it was out for goes away, or something else wants it, the game has it back at once, and it stays there until the key is
    /// pressed again.
    /// </summary>
    internal sealed class Loan
    {
        private bool _out;

        public void End() => _out = false;

        /// <param name="pressed">The pointing key has just gone down.</param>
        /// <param name="free">The display has power and nothing else wants the mouse or the keyboard.</param>
        public bool Wanted(bool pressed, bool free) => _out = free && _out != pressed;
    }

    /// <summary>Whether the game has answered its map key. It has until the next frame.</summary>
    internal sealed class MapKey
    {
        private bool _asked, _before, _last;

        /// <summary>Nobody's asking here. Only how the map is now is kept.</summary>
        public void Forget(bool open)
        {
            _asked = false;
            _last = open;
        }

        /// <param name="pressed">The key has gone down in this frame.</param>
        /// <param name="open">The big map is open now, at the end of the frame.</param>
        /// <returns>The key went down in the frame before, and the map is still as it was then.</returns>
        public bool Unanswered(bool pressed, bool open)
        {
            bool unanswered = _asked && open == _before && open == _last;
            _asked = pressed;
            _before = _last;
            _last = open;
            return unanswered;
        }
    }

    internal static class SeatRules
    {
        /// <summary>Whether a player may have the mouse pointer in a seat without screens of this plugin's.</summary>
        /// <param name="screens">The seat has some after all, and they look after the pointer.</param>
        /// <param name="seat">The seat's number: 0 is the pilot's, and below that is none.</param>
        /// <param name="flies">They have the flight controls now.</param>
        /// <param name="looking">They look out of the seat or through its gun's camera, and not from outside.</param>
        public static bool MayPoint(bool screens, int seat, bool flies, bool looking) => !screens && seat != 0 && !flies && looking;
    }

    /// <summary>The display without a crew, to look at it alone. Never in multiplayer, whatever the settings say.</summary>
    internal static class SoloTest
    {
        public static bool Allowed(bool setting, bool singlePlayer, bool ownAircraft, int crew) => setting && singlePlayer && ownAircraft && crew == 0;
    }

    /// <summary>
    /// What another plugin on this PC, such as a frame logger, may ask about the display here. Only numbers, as they were after
    /// the last frame. Nothing here can be set from outside, and none of it is sent anywhere.
    /// </summary>
    public static class LocalDisplay
    {
        /// <summary>Another number when one of the others gets another meaning.</summary>
        public static int Version => 1;

        /// <summary>
        /// 0: no display on this PC. 1: there is one, and the player isn't looking out of the seat it's in. 2: a page without a
        /// picture, or the game's own. 3: a camera page without a picture yet. 4: the live picture from the nose. 5: the target picture.
        /// 6: the gun page with its live picture.
        /// </summary>
        public static int Shows { get; internal set; }

        /// <summary>Pictures drawn from the nose since the game started.</summary>
        public static int NosePictures { get; internal set; }

        /// <summary>How often a picture has gone away by itself since the game started.</summary>
        public static int Losses { get; internal set; }

        /// <summary>1 when the display is only there for the solo test, from the pilot's seat.</summary>
        public static int Solo { get; internal set; }
    }

    /// <summary>Whether a picture is still coming in. A picture that stands still must never pass for a live one.</summary>
    internal struct Pulse
    {
        private float _at;
        private int _frame;

        public void Beat(float now, int frame)
        {
            _at = now;
            _frame = frame;
        }

        /// <summary>By time and by frames, so one long frame while the game loads something doesn't count as a loss.</summary>
        public bool Stopped(float now, int frame) => now - _at > 0.6f && frame - _frame > 8;
    }
}
