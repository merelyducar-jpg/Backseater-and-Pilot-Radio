using System;
using System.Collections.Generic;
using System.Linq;
using CrewStations;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace CrewCore
{
    /// <summary>The crew window on this PC. It only asks the host, and shows what the host says.</summary>
    internal static class BoardWindow
    {
        /// <summary>How much of the game's window it fills.</summary>
        private const float Share = 0.72f;

        private static GameObject? _canvas;
        private static RawImage? _image;
        private static Texture2D? _texture;
        private static Painter? _painter;
        private static List<Spot> _spots = new List<Spot>();
        private static System.Threading.Tasks.Task<List<Spot>>? _work;
        private static Fitted? _held;
        private static Spot _pressed;
        private static string _shown = "";
        private static Split? _dealt;
        /// <summary>The seat that this pilot is picking somebody for, or 0.</summary>
        private static byte _inviting;

        private const string Me = "crew window";

        public static bool Open { get; private set; }

        private static string _note = "";
        private static float _noted = float.NegativeInfinity;

        /// <summary>What was just told to the player, for a few seconds in the window, which would cover it elsewhere.</summary>
        public static void Note(string text) => (_note, _noted) = (text.ToUpperInvariant(), Time.unscaledTime);

        public static void Toggle()
        {
            if (Open)
                Close();
            else
            {
                Open = true;
                _shown = "";
                _dealt = null;
                _inviting = 0;
                CursorManager.SetFlag(CursorFlags.Dialogue, true);
                MouseLoan.Take(Me);
            }
        }

        public static void Close()
        {
            if (!Open)
                return;
            Open = false;
            _held = null;
            _pressed = default;
            CursorManager.SetFlag(CursorFlags.Dialogue, false);
            // Closed in the middle of a drag, the button would be the trigger.
            MouseLoan.GiveSoon(Me);
            if (_canvas != null)
                _canvas.SetActive(false);
        }

        public static void Tick()
        {
            if (!Open)
                return;
            if (GameplayUI.GameIsPaused || GameManager.gameState != GameState.SinglePlayer && GameManager.gameState != GameState.Multiplayer || (Input.GetKeyDown(KeyCode.Escape) && !Typing.On && !PilotRadio.RadioMenu.TookEscape))
            {
                Close();
                return;
            }
            Make();
            RectTransform place = _image!.rectTransform;
            float wide = Mathf.Min(Screen.width * Share, Screen.height * Share * BoardPage.Width / BoardPage.Height), high = wide * BoardPage.Height / BoardPage.Width;
            place.sizeDelta = new Vector2(wide, high);
            float x = (Input.mousePosition.x - (Screen.width - wide) / 2f) / wide * BoardPage.Width, y = ((Screen.height + high) / 2f - Input.mousePosition.y) / high * BoardPage.Height;
            BoardView view = View();
            view.Note = Time.unscaledTime - _noted < 4f ? _note : "";
            view.Held = _held;
            // The radio lies over the window. What's clicked on it isn't clicked in here too.
            bool covered = PilotRadio.RadioMenu.Covers(Input.mousePosition);
            view.Over = covered ? default : BoardPage.Under(_spots, x, y, _held != null);
            if (PilotRadio.Plugin.On)
                (view.Radio, view.RadioOut, view.OnAir) = (true, PilotRadio.RadioMenu.Open, PilotRadio.Display.Line());
            (view.Allowed, view.Hosts) = (CrewNet.Allowed, CrewNet.Hosting);
            (view.X, view.Y) = (x, y);
            Mouse(view);
            view.Held = _held;
            Show(view);
        }

        private static void Mouse(BoardView view)
        {
            Crew? crew = Shown(out _);
            Spot over = view.Over;
            if (Input.GetMouseButtonDown(0))
            {
                _pressed = over;
                if (over.What == On.Job && view.Pilot && crew != null)
                    foreach (SeatCard card in view.Seats)
                        foreach (Fitted job in card.Jobs)
                            if (job.Id == over.Job && card.Seat == over.Seat)
                                _held = job;
                return;
            }
            if (!Input.GetMouseButtonUp(0))
                return;
            Fitted? held = _held;
            _held = null;
            if (held is Fitted job1)
            {
                // Dropped on a seat, or only clicked: then it goes to the next one along.
                if (crew == null)
                    return;
                byte to = over.What == On.Seat ? over.Seat : (byte)255;
                if (to == _pressed.Seat && BoardPage.Under(_spots, view.X, view.Y, false).Same(_pressed))
                    to = Next(crew, to, job1.Id);
                if (to < crew.Seats.Length && to != _pressed.Seat)
                {
                    _dealt = null;
                    CrewNet.Ask(crew.Aircraft, Wish.Give, 0, to, job1.Id);
                }
                return;
            }
            if (!over.Same(_pressed) || over.What == On.None)
                return;
            switch (over.What)
            {
                case On.Close:
                    Close();
                    break;
                case On.Radio:
                    PilotRadio.RadioMenu.Ask();
                    break;
                case On.Allow:
                    HostRules.Switch((Allow)over.Job);
                    break;
                case On.Invite:
                    _inviting = over.Seat;
                    break;
                case On.Back:
                    _inviting = 0;
                    break;
                case On.Guest when crew != null && view.Pilot:
                    bool invited = CrewNet.InvitedTo(crew.Aircraft).Exists(one => one.Player == over.Id);
                    CrewNet.Ask(crew.Aircraft, invited ? Wish.Uninvite : Wish.Invite, over.Id, _inviting);
                    // Back to the aircraft, where the seat says who's invited now.
                    if (!invited)
                        _inviting = 0;
                    break;
                case On.Yes when crew == null:
                case On.No when crew == null:
                    CrewClient.Answer(over.Id, over.What == On.Yes);
                    break;
                case On.Join:
                    bool asked = CrewNet.Of(over.Id)?.Waiting.Contains(Game.MyId) == true;
                    CrewNet.Ask(over.Id, asked ? Wish.Leave : Wish.Join);
                    break;
                case On.Leave when crew != null:
                    CrewNet.Ask(crew.Aircraft, Wish.Leave);
                    Close();
                    break;
                case On.Split when crew != null:
                    _dealt = (Split)over.Job;
                    CrewNet.Ask(crew.Aircraft, Wish.Split, 0, 0, over.Job);
                    break;
                case On.Remove when crew != null:
                    CrewNet.Ask(crew.Aircraft, Wish.Remove, 0, over.Seat);
                    break;
                case On.Yes when crew != null:
                case On.No when crew != null:
                    bool yes = over.What == On.Yes;
                    if (over.Id != 0)
                        CrewNet.Ask(crew.Aircraft, yes ? Wish.Let : Wish.Refuse, over.Id);
                    else
                        CrewClient.Answer(crew, yes);
                    break;
                case On.Job when crew != null && view.Pilot && crew.Wanted.Contains((over.Seat, over.Job)):
                    // Only this one of everything they want.
                    CrewNet.Ask(crew.Aircraft, Wish.Give, 0, over.Seat, over.Job);
                    break;
                case On.Seat when crew != null && !view.Pilot && over.Seat < crew.Seats.Length && crew.Seats[over.Seat] == 0:
                    CrewNet.Ask(crew.Aircraft, Wish.Move, 0, over.Seat);
                    break;
                case On.Job when crew != null && !view.Pilot:
                    // A crew member's click on a job: theirs goes back to the pilot, and any other is asked for.
                    CrewNet.Ask(crew.Aircraft, crew.Runs(Game.MyId, over.Job) || crew.Wanted.Contains(((byte)crew.SeatOf(Game.MyId), over.Job)) ? Wish.Drop : Wish.Want, 0, 0, over.Job);
                    break;
            }
        }

        private static byte Next(Crew crew, byte from, byte job)
        {
            for (int on = 1; on < crew.Seats.Length; on++)
            {
                int seat = (from + on) % crew.Seats.Length;
                if (crew.Seats[seat] != 0 && (job != Job.Flight || CrewRules.MayFly(seat)))
                    return (byte)seat;
            }
            return from;
        }

        /// <summary>The crew that's in the window: this player's own, or for a pilot alone one that's still empty.</summary>
        private static Crew? Shown(out Aircraft? aircraft)
        {
            Crew? crew = CrewNet.Mine;
            aircraft = crew != null ? Game.Find(crew.Aircraft) : Game.Own;
            if (aircraft == null || !Game.HasSeats(aircraft))
                return null;
            if (crew != null)
                return crew;
            var alone = new Crew(aircraft.persistentID.Id, aircraft.pilots.Length);
            alone.Seats[0] = Game.MyId;
            return alone;
        }

        private static BoardView View()
        {
            var view = new BoardView { Trouble = CrewNet.Why };
            Crew? crew = Shown(out Aircraft? aircraft);
            uint me = Game.MyId;
            if (crew != null && aircraft != null)
            {
                string vehicle = Game.Vehicle(aircraft);
                List<Fitted> jobs = Game.JobsOf(aircraft);
                view.Crewed = true;
                view.Pilot = crew.Pilot == me;
                view.Rotor = vehicle.IndexOf("Helo", StringComparison.OrdinalIgnoreCase) >= 0;
                view.Tandem = vehicle == "AttackHelo1" || vehicle == "trainer" || vehicle == "VTOLTrainer1" || vehicle == "COIN" || vehicle == "Aryx_Interceptor1";
                for (int seat = 0; seat < crew.Seats.Length; seat++)
                {
                    uint who = crew.Seats[seat];
                    if (!Game.Open(vehicle, seat) && who == 0)
                        continue;
                    view.Seats.Add(new SeatCard
                    {
                        Seat = (byte)seat, Name = Game.SeatName(vehicle, seat), Who = Letters.Plain(Game.NameOf(who), "PLAYER", 24), Me = who == me && who != 0, Taken = who != 0, Talks = PilotRadio.Display.Talks(who),
                        Jobs = jobs.FindAll(job => crew.HolderOf(job.Id) == seat && who != 0),
                        Wants = jobs.FindAll(job => crew.Wanted.Contains(((byte)seat, job.Id))),
                        Invited = who != 0 || crew.Pilot != me ? new List<(uint, string)>() : CrewNet.InvitedTo(crew.Aircraft).FindAll(one => one.Seat == seat).ConvertAll(one => (one.Player, Letters.Plain(Game.NameOf(one.Player), "A PLAYER", 24))),
                    });
                }
                string type = Letters.Plain(aircraft.definition.unitName, vehicle, 30).ToUpperInvariant();
                view.Title = $"{type}   {view.Seats.Count(card => card.Taken)} OF {view.Seats.Count} SEATS TAKEN";
                view.Hint = view.Pilot ? "DRAG A JOB ONTO A SEAT" : "CLICK A JOB TO ASK FOR IT";
                view.Dealt = _dealt;
                // Two at most have room here. Every one of them is on that seat's card anyway.
                (byte asking, string wants) = view.Pilot ? CrewClient.Asking(aircraft, 2) : ((byte)0, "");
                view.Asked = crew.Waiting.Count > 0 ? (crew.Waiting[0], (byte)0, (byte)0) : (0u, asking, (byte)0);
                view.Asks = !view.Pilot ? "" : crew.Waiting.Count > 0 ? Letters.Plain(Game.NameOf(crew.Waiting[0]), "A PLAYER", 24) + " WANTS TO COME ABOARD"
                    : asking > 0 ? $"{Game.SeatName(vehicle, asking)} ASKS FOR {wants.ToUpperInvariant()}" : "";
                view.Invites = view.Pilot && CrewNet.CanInvite && Game.CanBoard(aircraft);
                view.Keys = !view.Pilot || crew.Members.Any() ? "" : view.Invites ? $"OR FRIENDS PRESS {CrewClient.WindowKey.ToUpperInvariant()} AND ASK TO JOIN WHILE YOU STAND ON THE GROUND" : $"FRIENDS PRESS {CrewClient.WindowKey.ToUpperInvariant()} AND ASK TO JOIN WHILE YOU STAND ON THE GROUND";
                // Off the ground, or somebody has sat down there: there's nobody to pick any more.
                if (_inviting != 0 && (!view.Invites || _inviting >= crew.Seats.Length || crew.Seats[_inviting] != 0))
                    _inviting = 0;
                if (_inviting != 0)
                {
                    view.InviteTo = Game.SeatName(vehicle, _inviting);
                    view.Title = $"{type}   INVITE FOR: {view.InviteTo}";
                    view.Hint = "THEY SIT DOWN AS SOON AS THEY SAY YES";
                    view.Guests = GuestsFor(crew);
                }
                return view;
            }
            view.Title = "FLY WITH SOMEBODY";
            view.Hint = "THEY HAVE TO STAND ON THE GROUND";
            FactionHQ? side = Game.Me is Player player ? player.HQ : null;
            if (view.Trouble.Length == 0 && side == null)
                view.Trouble = "PICK A SIDE FIRST";
            if (side != null)
                foreach (Player pilot in side.GetPlayers(false))
                {
                    if (pilot == null || pilot.NetId == me || !(pilot.Aircraft is Aircraft theirs) || !Game.HasSeats(theirs))
                        continue;
                    uint id = theirs.persistentID.Id;
                    Crew? there = CrewNet.Of(id);
                    string vehicle = Game.Vehicle(theirs);
                    int seats = Enumerable.Range(1, theirs.pilots.Length - 1).Count(seat => Game.Open(vehicle, seat)), free = seats - (there?.Members.Count() ?? 0);
                    bool board = Game.CanBoard(theirs), asked = there?.Waiting.Contains(me) == true;
                    view.Rows.Add(new JoinRow
                    {
                        Invited = CrewNet.MyInvite != null && CrewNet.InvitedTo(id).Exists(one => one.Player == me),
                        Aircraft = id, Pilot = Letters.Plain(Game.NameOf(pilot.NetId), "PLAYER", 30), Type = Letters.Plain(theirs.definition.unitName, vehicle, 30).ToUpperInvariant(),
                        Seats = $"{seats + 1 - free} OF {seats + 1} TAKEN", Can = board && free > 0 && Game.Own == null, Asked = asked, Why = Game.Own != null ? "YOU HAVE AN AIRCRAFT" : free <= 0 ? "FULL" : "IN THE AIR",
                    });
                }
            // Those that can be joined first: not all of a big side fit.
            view.Rows = view.Rows.OrderByDescending(row => row.Invited).ThenByDescending(row => row.Asked).ThenByDescending(row => row.Can).ToList();
            return view;
        }

        /// <summary>Everybody else on this side, those who could come first.</summary>
        private static List<GuestRow> GuestsFor(Crew crew)
        {
            var rows = new List<GuestRow>();
            FactionHQ? side = Game.Me is Player player ? player.HQ : null;
            if (side == null)
                return rows;
            foreach (Player one in side.GetPlayers(false))
            {
                if (one == null || one.NetId == Game.MyId || one.NetId == 0)
                    continue;
                uint id = one.NetId;
                bool invited = CrewNet.InvitedTo(crew.Aircraft).Exists(open => open.Player == id), here = crew.SeatOf(id) > 0, sits = CrewNet.All.Any(other => other.SeatOf(id) > 0);
                string why = here ? "ABOARD ALREADY" : sits ? "IN ANOTHER AIRCRAFT'S CREW" : one.Aircraft is Aircraft own && own != null ? "FLIES A " + Letters.Plain(own.definition.unitName, "PLANE", 24).ToUpperInvariant() : "";
                rows.Add(new GuestRow { Id = id, Name = Letters.Plain(Game.NameOf(id), "PLAYER", 30), Invited = invited, Can = !invited && why.Length == 0, Why = why });
            }
            return rows.OrderByDescending(row => row.Invited).ThenByDescending(row => row.Can).ThenBy(row => row.Name, StringComparer.Ordinal).ToList();
        }

        private static void Make()
        {
            if (_canvas != null)
            {
                if (!_canvas.activeSelf)
                    _canvas.SetActive(true);
                return;
            }
            _canvas = new GameObject(Mod.Name + " crew window");
            UnityEngine.Object.DontDestroyOnLoad(_canvas);
            Canvas canvas = _canvas.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            var picture = new GameObject("page");
            picture.transform.SetParent(_canvas.transform, false);
            _texture = new Texture2D(BoardPage.Width, BoardPage.Height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            _image = picture.AddComponent<RawImage>();
            _image.texture = _texture;
            _image.raycastTarget = true;
            _canvas.AddComponent<GraphicRaycaster>();
            _painter = new Painter(BoardPage.Width, BoardPage.Height);
        }

        /// <summary>Drawn on another thread, and only when something has changed.</summary>
        private static void Show(BoardView view)
        {
            if (_work != null)
            {
                if (!_work.IsCompleted)
                    return;
                System.Threading.Tasks.Task<List<Spot>> done = _work;
                _work = null;
                _spots = done.GetAwaiter().GetResult();
                _texture!.LoadRawTextureData(_painter!.Pixels);
                _texture.Apply(false);
            }
            string now = Told(view);
            if (now == _shown)
                return;
            _shown = now;
            Painter painter = _painter!;
            _work = System.Threading.Tasks.Task.Run(() =>
            {
                var spots = new List<Spot>();
                BoardPage.Draw(painter, view, spots);
                return spots;
            });
        }

        private static string Told(BoardView v) => string.Join("|", new[] { v.InviteTo + v.Invites, string.Join(",", v.Guests.Select(row => $"{row.Id}{row.Name}{row.Can}{row.Invited}{row.Why}")), string.Join(",", v.Seats.SelectMany(card => card.Invited.Select(one => $"{card.Seat}{one.Id}{one.Name}"))), string.Concat(v.Rows.Select(row => row.Invited ? 1 : 0)), v.Title, v.Hint, v.Trouble, v.Asks, v.Keys, v.Note, v.OnAir, $"{v.Radio}{v.RadioOut}{v.Hosts}{(byte)v.Allowed}", v.Dealt?.ToString() ?? "", v.Over.What + "." + v.Over.Seat + "." + v.Over.Job + "." + v.Over.Id, v.Held == null ? "" : $"{v.Held.Value.Id} {v.X:0} {v.Y:0}" }
            .Concat(v.Seats.Select(card => $"{card.Seat}{card.Who}{card.Taken}{card.Me}{card.Talks}{string.Join(",", card.Jobs.Select(job => job.Id + job.Name))}?{string.Join(",", card.Wants.Select(job => job.Id))}"))
            .Concat(v.Rows.Select(row => $"{row.Aircraft}{row.Pilot}{row.Type}{row.Seats}{row.Can}{row.Asked}{row.Why}")));
    }
}
