using System;
using System.Collections.Generic;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.Rendering;

namespace CrewStations
{
    /// <summary>
    /// The display at someone else's seat as this player sees it when they look across, on this player's own PC: for the pilot
    /// and for everyone else aboard. The other PC says which page is on and what's picked on it, and everything on that page is
    /// drawn here from what this player's own side knows. There's nothing to press, and it changes nothing of this player's: not
    /// their screens, view, targets or camera. There's one of these for each seat that has a display and somebody at it. Of a monitor
    /// that can't be read from another seat, it's only the case.
    /// </summary>
    internal sealed class SeatCopy
    {
        private struct Drawing
        {
            public int Turn;
            public Page Page;
            public MapView? Map;
            public bool Live;

            /// <summary>There's something on the bottom line that isn't there on every page of this kind.</summary>
            public bool Line;
        }

        private static readonly List<SeatCopy> Copies = new List<SeatCopy>();

        /// <summary>Seats of one aircraft whose cockpit isn't the one that was measured, or has broken off. They aren't tried again on every frame.</summary>
        private static readonly HashSet<int> Refused = new HashSet<int>();
        private static Aircraft? _refusedOn;

        private readonly Aircraft _aircraft;
        private readonly uint _sortie, _player;
        private readonly int _seat;
        private readonly string _name;

        /// <summary>One of the other seats, or null for the Alkyon's display.</summary>
        private readonly Stand? _stand;

        /// <summary>This player is the pilot, and otherwise somebody else of the crew.</summary>
        private readonly bool _pilot;
        private readonly Arm? _body;

        private readonly Renderer _front, _carrier;
        private readonly UnitPart _part;
        /// <summary>Null when nobody but its own player can see that glass.</summary>
        private readonly Glass? _glass;
        private readonly MapSource _map = new MapSource();

        /// <summary>For the list of targets, which goes by the aircraft and not by where the map has been dragged.</summary>
        private readonly MapMemory _around = new MapMemory();
        private readonly Artist _artist = new Artist(Pages.Width, Pages.Height), _engraver = new Artist(KeyCaps.Width * KeyCaps.Count, KeyCaps.Height);

        private byte[]? _told;

        // The second monitor with the list, while the crew member has one.
        private TargetPanel? _panel;
        private bool _without;
        private SeatState _state = new SeatState();
        private bool _seated, _powered, _compose, _strip;
        private int _turn;
        private Drawing _drawing, _shown = new Drawing { Turn = -1 };
        private float _next, _nextCompose;
        private (Page, bool, bool, int, int)? _engraved;

        // The pilot's own target picture, as it is on their left screen.
        private Texture? _target, _symbols;
        private Pulse _pulse;
        private int _pictures;

        /// <summary>Every frame, after the display and the shared camera have done theirs.</summary>
        public static void Tick()
        {
            Aircraft? aboard = CrewMod.Boarded;
            bool pilot = aboard == null;
            if (pilot)
                aboard = GameManager.GetLocalAircraft(out Aircraft mine) && mine != null ? mine : null;
            object? crew = aboard == null || aboard.disabled || aboard.definition == null ? null : CrewMod.Crew;
            if (crew == null)
                aboard = null;
            uint me = GameManager.GetLocalPlayer(out Player player) && player != null ? player.NetId : 0;
            if (!ReferenceEquals(aboard, _refusedOn))
            {
                _refusedOn = aboard;
                Refused.Clear();
            }
            for (int i = Copies.Count - 1; i >= 0; i--)
            {
                SeatCopy copy = Copies[i];
                byte[]? told = News(aboard, crew, me, copy._seat, out uint from);
                if (copy.Over(aboard, told, from) is string why)
                {
                    if (why == Station.BrokenOff)
                        Refused.Add(copy._seat);
                    copy.Leave(why);
                }
                else
                    copy.Run(crew!, told!);
            }
            if (aboard == null)
                return;
            string vehicle = aboard.definition!.jsonKey;
            if (vehicle == Shape.Vehicle)
                Find(aboard, crew!, me, pilot, Shape.Seat, null);
            else
                foreach (Stand stand in Stand.All)
                    if (stand.Vehicle == vehicle)
                        Find(aboard, crew!, me, pilot, stand.Seat, stand);
        }

        /// <summary>A seat that isn't copied yet, once there's news of what's on its display.</summary>
        private static void Find(Aircraft aircraft, object crew, uint me, bool pilot, int seat, Stand? stand)
        {
            if (Refused.Contains(seat) || Copies.Exists(copy => copy._seat == seat) || !(News(aircraft, crew, me, seat, out uint from) is byte[] told) || (stand != null && !Wanted(stand)))
                return;
            if (Enter(aircraft, from, pilot, seat, stand) is SeatCopy made)
                made.Run(crew, told);
        }

        /// <summary>What was last told from that seat, by whoever sits there now, or null. This player's own seat has no copy.</summary>
        private static byte[]? News(Aircraft? aircraft, object? crew, uint me, int seat, out uint from)
        {
            from = 0;
            byte[]? told = aircraft == null || crew == null ? null : SeatLink.Latest(aircraft.persistentID.Id, seat, out from);
            return told != null && from != me && CrewMod.SeatOf(crew!, from) == seat && CrewMod.SeatOf(crew!, me) != seat ? told : null;
        }

        /// <summary>Whoever turned these pages off for themselves doesn't get them from others either.</summary>
        private static bool Wanted(Stand stand) => ReferenceEquals(Station.For(stand.Vehicle, stand.Seat), stand);

        /// <summary>Takes all of them off the cockpit again.</summary>
        public static void End(string why)
        {
            while (Copies.Count > 0)
                Copies[Copies.Count - 1].Leave(why);
        }

        private void Leave(string why)
        {
            Copies.Remove(this);
            RenderPipelineManager.endCameraRendering -= Ended;
            _panel?.Dispose();
            _body?.Dispose();
            _glass?.Dispose();
            Plugin.Log.LogInfo($"{_name} no longer follows the crew member's: {why}.");
        }

        private static SeatCopy? Enter(Aircraft aircraft, uint player, bool pilot, int seat, Stand? stand)
        {
            // Until it has worked: a fault in here isn't tried again on every frame.
            Refused.Add(seat);
            Renderer front, carrier;
            UnitPart part;
            if (stand == null)
            {
                if (!Station.TryFit(aircraft, out front, out part))
                    return null;
                carrier = front;
            }
            else if (!Station.TryStand(aircraft, stand, out front, out carrier, out part))
                return null;
            var copy = new SeatCopy(aircraft, player, pilot, seat, stand, front, carrier, part);
            Refused.Remove(seat);
            RenderPipelineManager.endCameraRendering += copy.Ended;
            Copies.Add(copy);
            Plugin.Log.LogInfo($"{copy._name} follows the one of the crew member in seat {seat} from here on: aircraft {copy._sortie}, for {(pilot ? "the pilot" : "someone else of the crew")}.");
            return copy;
        }

        private SeatCopy(Aircraft aircraft, uint player, bool pilot, int seat, Stand? stand, Renderer front, Renderer carrier, UnitPart part)
        {
            _aircraft = aircraft;
            _sortie = aircraft.persistentID.Id;
            _player = player;
            _pilot = pilot;
            _seat = seat;
            _stand = stand;
            _front = front;
            _carrier = carrier;
            _part = part;
            _name = stand == null ? "Right-hand screen" : $"The {(stand.Own == null ? "monitor" : "screen")} at the {stand.Name}'s {stand.Place}";
            _glass = stand is { Shared: false } ? null : new Glass(front, carrier, stand);
            try
            {
                _body = stand == null || stand.Body.Length == 0 ? null : new Arm(carrier, stand.Body, stand.BodyAt);
            }
            catch
            {
                _glass?.Dispose();
                throw;
            }
        }

        /// <returns>Why this has ended, or null while it hasn't.</returns>
        private string? Over(Aircraft? aboard, byte[]? told, uint player) =>
            aboard == null || !ReferenceEquals(aboard, _aircraft) ? "left the aircraft" : aboard.persistentID.Id != _sortie ? "another sortie"
            : _front == null || _carrier == null || _part == null || _part.IsDetached() ? Station.BrokenOff : told == null ? "nobody there, or no news from their PC" : player != _player ? "someone else sits there"
            : _pilot != (CrewMod.Boarded == null) ? "this player has another seat" : _stand != null && !Wanted(_stand) ? "it was switched off in the settings" : null;

        private void Run(object crew, byte[] told)
        {
            if (!(_glass is Glass glass))
                return;
            float now = Time.unscaledTime;
            if (!ReferenceEquals(told, _told))
            {
                _told = told;
                if (!SeatState.TryRead(told, out SeatState read) || read.Other != (_stand != null))
                    read = new SeatState();
                bool other = read.Powered != _state.Powered || read.Page != _state.Page || read.Feed != _state.Feed || read.Pilots != _state.Pilots, said = read.Page == Page.Stock && read.Note.Text != _state.Note.Text;
                _state = read;
                _next = 0f;
                if (other || said)
                    Turn();
                if (other)
                    Plugin.Log.LogInfo($"{_name}, as the crew member has it: {_state.Name()}.");
            }
            bool powered = _state.Powered && _aircraft.Ignition && glass.FrontOn, seated = (_pilot ? Screens.InCockpitView(_aircraft) : CrewMod.InOwnSeat) && !DynamicMap.mapMaximized;
            if (powered != _powered || seated != _seated)
            {
                _powered = powered;
                _seated = seated;
                Turn();
            }
            Second(crew, now, powered && seated);
            if (!seated)
            {
                glass.Show(false, false, false);
                return;
            }
            Draw(glass, crew, now, Live(now));
            Engrave(glass);
        }

        /// <summary>The second monitor stands there for everyone aboard while the crew member has it, with the same list on it.</summary>
        private void Second(object crew, float now, bool on)
        {
            if (!_state.Beside)
            {
                _panel?.Dispose();
                _panel = null;
                return;
            }
            if (_panel == null && !_without)
            {
                // Until it has worked: a fault in here isn't tried again on every frame.
                _without = true;
                try
                {
                    _panel = TargetPanel.In(_aircraft, _carrier, _front, _stand ?? Stand.Alkyon);
                    _without = false;
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"{_name}: the crew member's second monitor couldn't be put in here: {e.Message}");
                }
            }
            if (_panel == null)
                return;
            List<Threat> warned = Missiles.Warned(_aircraft);
            _panel.Draw(on, now, Listed, Threats.TryLead(warned, out Threat threat) ? Station.Coming(_aircraft, crew, warned, threat) : default);
        }

        /// <summary>The rows are the crew member's, and what's in them is from this player's own map.</summary>
        private RosterView Listed() =>
            RosterView.Of(_state.List, _map.Read(_aircraft, _around, Missiles.Warned(_aircraft), _state.Locked, 0, Aboard.LocksFor(_aircraft, _player), true), _state.Locked.Count, !_state.Beside, Station.Away);

        /// <summary>Whether the picture the crew member has on is on this PC as well, and coming in. With the same version it is, because both go by the same order.</summary>
        private bool Live(float now)
        {
            _target = _symbols = null;
            if (_powered && _state.Feed == Feeds.Target && Same && Screens.TargetPicture(_aircraft, out Texture picture, out Texture? symbols))
            {
                _target = picture;
                _symbols = symbols;
            }
            if (_target == null || _pulse.Stopped(now, Time.frameCount))
                _pictures = 0;
            return _pictures > 0;
        }

        /// <summary>This PC's target camera is on the same target as theirs.</summary>
        private bool Same => _state.Watched != 0 && SharedCamera.Watched(_aircraft) == _state.Watched;

        private void Draw(Glass glass, object crew, float now, bool live)
        {
            if (_artist.TryFetch(out byte[] pixels, out _))
            {
                if (_drawing.Turn == _turn)
                {
                    glass.Take(pixels);
                    _shown = _drawing;
                    _compose = true;
                }
                else
                    _next = 0f;
            }
            bool stock = _state.Page == Page.Stock, cue = stock && _powered && _state.Note.Any;
            if (_shown.Turn == _turn && _shown.Live != live)
                _next = 0f;
            if (_powered && (!stock || cue) && !_artist.Busy && now >= _next)
                Start(crew, now, live);
            if (_shown.Turn == _turn && (_compose || (_shown.Live && live && now >= _nextCompose)))
            {
                _nextCompose = now + 1f / 30f;
                _compose = false;
                Station.Compose(glass, _shown.Map, _shown.Live && live ? _target : null, _symbols);
            }
            glass.Match();
            _strip = cue && _shown.Turn == _turn && _shown.Line;
            // Keys that are part of the glass only cover the game's own picture while the mouse is out there.
            glass.Show(_powered && !stock, _strip, _stand?.Own == null || (_powered && (!stock || _state.Mouse)));
        }

        /// <summary>The same pages from the same drawing as on the crew member's PC, only with what this one knows.</summary>
        private void Start(object crew, float now, bool live)
        {
            Notice note = _state.Note;
            _drawing = new Drawing { Turn = _turn, Page = _state.Page, Live = live, Line = note.Any };
            Act under = _state.Act;
            switch (_state.Page)
            {
                case Page.Map:
                    _next = now + 0.1f;
                    MapView? map = _drawing.Map = _map.Read(_aircraft, _state.Map, Missiles.Warned(_aircraft), _state.Locked, _state.Offered, Aboard.LocksFor(_aircraft, _player));
                    if (map == null)
                        Paint((p, zones) => Pages.Nothing(p, Page.Map, "NO MAP OF YOUR SIDE", note));
                    else
                    {
                        map.List = !_state.Beside;
                        Paint((p, zones) => Pages.Map(p, map, note, zones, under));
                    }
                    break;
                case Page.Targets:
                    _next = now + 0.1f;
                    RosterView list = Listed();
                    _artist.Start((p, zones) => RosterPage.Draw(p, list, note, zones));
                    break;
                case Page.Camera when _state.Feed == Feeds.Target && _state.Watched == 0:
                    _next = now + 0.25f;
                    Paint((p, zones) => Pages.Waiting(p, false, Pages.NoTarget, note, zones));
                    break;
                case Page.Camera:
                    _next = now + 0.25f;
                    var camera = new CameraView
                    {
                        Feed = _state.Feed, Allowed = _state.Feed, Zoom = 1, Pitch = CameraMemory.Rest, Live = live, Whose = Same ? SharedCamera.Whose.Word : CrewMod.SeatAt(_aircraft, _state.Pilots ? 0 : _seat),
                        Bar = live ? Station.TargetRoom(_target!).x : 0f,
                    };
                    if (!live && _state.Feed == Feeds.Target)
                        (camera.Name, camera.Far) = _map.Told(_aircraft, _state.Watched);
                    camera.Why = live ? "" : Same ? "NO PICTURE ON YOUR CAMERA YET" : "NO VIDEO AT THIS SEAT";
                    Paint((p, zones) => Pages.Camera(p, camera, note, zones, under));
                    break;
                case Page.Flight:
                    _next = now + 0.05f;
                    FlightView flight = Station.FlightOf(_aircraft, crew);
                    Paint((p, zones) => Pages.Flight(p, flight, note));
                    break;
                case Page.Systems:
                    _next = now + 0.5f;
                    List<SystemRow> rows = CrewMod.Systems(crew, _aircraft);
                    int sheet = _state.Sheet;
                    Paint((p, zones) => Pages.Systems(p, rows, sheet, note, zones, under));
                    break;
                default:
                    _next = now + 0.25f;
                    _artist.Start((p, zones) => Pages.Cue(p, note));
                    break;
            }
        }

        /// <summary>On the other thread, with the name of that seat at the top.</summary>
        private void Paint(Action<Painter, List<Zone>> draw)
        {
            string title = _stand?.Title ?? "";
            _artist.Start(title.Length == 0 ? draw : (p, zones) =>
            {
                draw(p, zones);
                Pages.Whose(p, title);
            });
        }

        /// <summary>It's black until what it shows from now on is there.</summary>
        private void Turn()
        {
            _turn++;
            _next = 0f;
            _pictures = 0;
            _glass?.Black();
        }

        private void Engrave(Glass glass)
        {
            if (_engraver.TryFetch(out byte[] pixels, out _))
                glass.TakeKeys(pixels);
            var wanted = (_state.Page, _powered, _state.Refused, _state.Under, _state.Down);
            if (_engraver.Busy || wanted.Equals(_engraved))
                return;
            _engraved = wanted;
            (Page page, bool powered, bool refused, int under, int down) = wanted;
            _engraver.Start((p, zones) => KeyCaps.Draw(p, page, powered, refused, under, down, _stand != null));
        }

        private void Ended(ScriptableRenderContext context, Camera camera)
        {
            if (_target == null || camera.targetTexture != _target)
                return;
            _pictures++;
            _pulse.Beat(Time.unscaledTime, Time.frameCount);
        }
    }

    /// <summary>
    /// The other way round, in any aircraft: which page the pilot has on the cockpit's own screen. The pilot's PC tells it, and
    /// a crew member's PC turns its own copy of that screen to the same one.
    /// </summary>
    internal static class PilotPage
    {
        private const int Seat = 0;

        private static float _next;

        /// <summary>On the pilot's PC, while someone is aboard.</summary>
        public static void Tick()
        {
            if (Time.unscaledTime < _next || !SeatLink.On)
                return;
            _next = Time.unscaledTime + 0.1f;
            if (CrewMod.Boarded == null && GameManager.GetLocalAircraft(out Aircraft own) && own != null && !own.disabled && CrewMod.Crew is object crew && CrewMod.Members(crew).Count > 0 && Screens.PageNow(own) is Showing page)
                SeatLink.Share(own.persistentID.Id, Seat, SeatState.Told(page));
        }

        /// <summary>On a crew member's PC, or null when it isn't known: then nothing is changed.</summary>
        public static Showing? Of(Aircraft aircraft, object crew) =>
            SeatLink.Latest(aircraft.persistentID.Id, Seat, out uint player) is byte[] told && player == CrewMod.Pilot(crew) && SeatState.TryRead(told, out Showing page) ? page : (Showing?)null;
    }
}
