using System;
using System.Collections.Generic;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.Rendering;

namespace CrewStations
{
    /// <summary>
    /// The specialist's station, in every seat that has a plan in Seats: so far the Medusa's left back seat, which F6 leads to
    /// from the copilot's. One screen has their own map, and another a single contact with the controls: go to the next one, lock
    /// it, let it go. The jammer has a page there too. All this exists only on the PC of whoever sits there, and nothing of it is sent but
    /// what the jammer is to do, by CrewSync. For another aircraft or sortie it starts
    /// from nothing. The back seats have no stick, and what else they may run is
    /// up to the pilot.
    /// </summary>
    internal sealed class Specialist
    {
        /// <summary>One of the two screens: who draws it, what's on it, and what can be clicked there.</summary>
        private sealed class Half : IDisposable
        {
            private readonly Pane _pane;
            private readonly Artist _artist;
            private Laid _drawing;
            private int _turn, _started;

            /// <summary>When it's due again.</summary>
            public float Next;

            /// <summary>What was drawn last is on it.</summary>
            public bool Ready { get; private set; }

            /// <summary>The map that's on it, for the mouse.</summary>
            public Laid Shown { get; private set; }

            private List<Zone> _zones = new List<Zone>();

            public Half(Renderer inside, Renderer front, Face face, float lift, string name, (float, float, float, float)? tab = null)
            {
                _pane = new Pane(inside, front, face, lift, name, tab);
                _artist = new Artist(face.Width, face.Height);
            }

            public bool Due(float now) => !_artist.Busy && now >= Next;

            public void Start(float next, Laid map, Action<Painter, List<Zone>> draw)
            {
                Next = next;
                _started = _turn;
                _drawing = map;
                _artist.Start(draw);
            }

            /// <summary>Puts a finished page on the glass, unless it's for something that isn't shown any more.</summary>
            public void Fetch()
            {
                if (!_artist.TryFetch(out byte[] page, out List<Zone> zones))
                    return;
                if (_started != _turn)
                {
                    Next = 0f;
                    return;
                }
                Laid map = Shown = _drawing;
                _pane.Put(page, map.View == null ? (Action?)null : () => MapSource.Ground(map.View, map.Field));
                _zones = zones;
                Ready = true;
            }

            /// <summary>It shows something else from now on, and nothing until that is there.</summary>
            public void Turn()
            {
                _turn++;
                Next = 0f;
                Ready = false;
                Shown = default;
                _zones = new List<Zone>();
                _pane.Black();
            }

            public Act Under(float x, float y)
            {
                foreach (Zone zone in _zones)
                    if (zone.Contact == 0 && zone.Has(x, y))
                        return zone.Act;
                return Act.None;
            }

            /// <summary>The contact whose name or row is there. Its act is Lock on the box in a row, and its number is 0 where there's none.</summary>
            public Zone Named(float x, float y)
            {
                foreach (Zone zone in _zones)
                    if (zone.Contact != 0 && zone.Has(x, y))
                        return zone;
                return default;
            }

            public void Show(bool page, bool tab = false)
            {
                _pane.Match();
                _pane.Show(page && Ready, tab && Ready);
            }

            public void Dispose() => _pane.Dispose();
        }

        /// <summary>A map as it lies on a page: where its middle is, and how much of the page's width it has. The list begins there.</summary>
        private readonly struct Laid
        {
            public readonly MapView? View;
            public readonly Field Field;
            public readonly int Span;

            public Laid(MapView view, Field field, int span) { View = view; Field = field; Span = span; }
        }

        private static readonly (Control Key, Act Act)[] ByKey =
        {
            (Control.Previous, Act.Previous), (Control.Next, Act.Next), (Control.Lock, Act.Lock), (Control.ZoomOut, Act.ZoomOut), (Control.ZoomIn, Act.ZoomIn),
        };

        /// <summary>How far one turn of the wheel swings the screens beside the seat, and how far they go.</summary>
        private const int Swing = 3, Widest = 30;

        private static Specialist? _now;
        private static Aircraft? _refused;

        /// <summary>What the player has used here since the game started, so nothing needs to tell them about it any more: the mouse, the keys that step, the one that locks, and the filter's. Then the jammer's switch and its modes, and the list.</summary>
        private static readonly bool[] _used = new bool[7];

        private readonly Aircraft _aircraft;
        private readonly SeatPlan _plan;
        private readonly uint _sortie, _me;
        private readonly bool _solo;
        private readonly Renderer _front, _inside;
        private readonly UnitPart _part;
        private readonly Half _map, _card;
        private readonly MapSource _source = new MapSource();
        private readonly MapMemory _memory;
        private readonly Cycle _cycle = new Cycle();
        private readonly Listing _listing = new Listing();
        private readonly List<Wing> _wings = new List<Wing>();
        private readonly RearPanels _panels;
        private Arm? _arm;
        private readonly Action _before;

        private bool _powered, _inSeat, _seated, _seen, _told, _native, _stayed;
        private int _turned = Settings.Beside;

        /// <summary>Why the arm was left off when the screens beside the seat were last looked for, or null, and what the log has on them.</summary>
        private string? _armless = "";
        private string _open = "";
        private Camera? _camera;
        private MapView? _view;
        private List<Threat> _warned = new List<Threat>();
        /// <summary>Seconds between two pictures of the map while nothing happens.</summary>
        private const float Often = 0.2f;

        private float _nextLook, _nextJammer, _nextWings, _cueUntil, _nextCharge, _charge = float.NaN;
        private string _cue = "", _cueHint = "", _name = "", _code = "", _jammer = "";
        private bool _mine;

        // The list beside the map: open, the pointer on it, and on whose row.
        private bool _list, _onList, _onBox;
        private uint _hover;

        // The jammer: what it's told, and what the pilot's PC says each pod is on.
        private readonly JamPlan _jam = new JamPlan();
        private uint[] _aims = new uint[0];
        private uint[]? _doing;
        private int _pods;
        private bool _jamPage, _asked;
        private float _nextOrder, _askedAt;
        private string _jamTold = "";

        // The pointer, in the space of the rear cockpit's interior.
        private readonly Loan _loan = new Loan();
        private Matrix4x4 _eye;
        private float _upright, _heldX, _heldY;
        private bool _aimed, _dragged;
        private Act _under, _heldAct;
        private Side _held;

        /// <summary>Every frame, after the game and the crew system have done theirs.</summary>
        public static void Tick()
        {
            object? crew = CrewMod.Crew;
            Aircraft? aboard = CrewMod.Boarded;
            if (aboard == null && BackSeat.Now is Aircraft own)
            {
                aboard = own;
                crew = null;
            }
            uint me = GameManager.GetLocalPlayer(out Player player) && player != null ? player.NetId : 0;
            if (_now != null && _now.Over(crew, aboard, me) is string why)
            {
                if (why == Station.BrokenOff)
                    _refused = aboard;
                Leave(why);
            }
            if (aboard == null)
                _refused = null;
            if (_now == null && aboard != null && !aboard.disabled && !ReferenceEquals(aboard, _refused) && PlanOf(crew, aboard, me) is SeatPlan plan)
                Enter(aboard, plan, me, crew == null);
            _now?.Run(crew);
        }

        /// <summary>What was measured for the seat this player is in, or null where there's nothing for a specialist.</summary>
        private static SeatPlan? PlanOf(object? crew, Aircraft aboard, uint me) =>
            crew == null ? BackSeat.Plan is SeatPlan look && Array.IndexOf(Seats.All, look) >= 0 ? look : null : me == 0 || aboard.definition == null || !(CrewMod.SeatOf(crew, me) is int seat) || seat < 0 ? null : Seats.Find(aboard.definition.jsonKey, seat);

        /// <summary>This player's seat has the specialist's screens, whether they have power or not.</summary>
        public static bool Here => _now != null;

        /// <summary>A crew member looks out of this seat, where there's nothing to see of the sky. Not a pilot who only tries it.</summary>
        public static bool NoWindow => _now != null && _now._inSeat && CrewMod.Boarded != null;

        /// <summary>Puts a message on the upper screen's bottom line, if the player has it in front of them now.</summary>
        public static bool TrySay(string text, string hint)
        {
            if (!(_now is Specialist seat) || !seat._seated || !seat._powered || seat._native)
                return false;
            seat.Say(Letters.Plain(text, "", 60), Letters.Plain(hint, "", 60));
            return true;
        }

        /// <summary>Takes everything off the cockpit again and gives back the mouse.</summary>
        public static void Leave(string why)
        {
            if (!(_now is Specialist seat))
                return;
            _now = null;
            Pointer.GiveBack();
            RenderPipelineManager.beginCameraRendering -= seat.Began;
            seat._map.Dispose();
            seat._card.Dispose();
            seat.Fold();
            seat._panels.Dispose();
            Settings.Beside = seat._turned;
            seat.Quiet();
            Plugin.Log.LogInfo($"Specialist's screens released: {why}.");
        }

        private static void Enter(Aircraft aircraft, SeatPlan plan, uint me, bool solo)
        {
            // Until it has worked: a fault in here isn't tried again on every frame.
            _refused = aircraft;
            Renderer? front = Named(aircraft, plan.Front), inside = Named(aircraft, plan.Inside);
            UnitPart? part = inside == null ? null : inside.GetComponentInParent<UnitPart>();
            Mesh? mesh = inside == null || !inside.TryGetComponent(out MeshFilter filter) ? null : filter.sharedMesh;
            if (front == null || front.sharedMaterial == null || inside == null || part == null || part.IsDetached() || mesh == null || mesh.name != plan.Mesh || mesh.vertexCount != plan.Points)
            {
                Plugin.Log.LogWarning($"The {plan.Name}'s {plan.Place} isn't the one that was measured (front screen {(front == null ? "missing" : "there")}, {(mesh == null ? "no interior" : $"{mesh.name}, {mesh.vertexCount} points")}). The seat stays as the crew system has it.");
                return;
            }
            Keys.Check();
            var seat = new Specialist(aircraft, plan, me, solo, front, inside, part);
            _refused = null;
            RenderPipelineManager.beginCameraRendering += seat.Began;
            _now = seat;
            Plugin.Log.LogInfo($"Specialist's screens bound: aircraft {seat._sortie}, {plan.Name}, {plan.Place}, {(solo ? "SOLO LOOK by the pilot" : $"seat {plan.Seat}")}.");
        }

        /// <summary>A part of the cockpit by its name. On the PC that flies the aircraft, its parts aren't under it.</summary>
        internal static Renderer? Named(Aircraft aircraft, string name)
        {
            foreach (Renderer one in aircraft.GetComponentsInChildren<Renderer>(true))
                if (one.name == name)
                    return one;
            foreach (UnitPart part in aircraft.partLookup)
                if (part != null && part.parentUnit == aircraft && !part.IsDetached() && part.transform.parent == null)
                    foreach (Renderer one in part.GetComponentsInChildren<Renderer>(true))
                        if (one.name == name)
                            return one;
            return null;
        }

        private Specialist(Aircraft aircraft, SeatPlan plan, uint me, bool solo, Renderer front, Renderer inside, UnitPart part)
        {
            _aircraft = aircraft;
            _plan = plan;
            _memory = new MapMemory { Range = plan.Range };
            _before = Before;
            _sortie = aircraft.persistentID.Id;
            _me = me;
            _solo = solo;
            _front = front;
            _inside = inside;
            _part = part;
            _map = new Half(inside, front, plan.Map, plan.Lift, "specialist map");
            try
            {
                _card = new Half(inside, front, plan.Card, plan.Lift, "specialist controls", RearPages.Tab);
            }
            catch
            {
                _map.Dispose();
                throw;
            }
            try
            {
                _panels = new RearPanels(aircraft, inside, front, plan);
            }
            catch
            {
                _map.Dispose();
                _card.Dispose();
                throw;
            }
        }

        /// <returns>Why this station has ended, or null while it hasn't.</returns>
        private string? Over(object? crew, Aircraft? aboard, uint me) =>
            aboard == null || !ReferenceEquals(aboard, _aircraft) ? (_solo ? "the pilot looks out in front again" : "left the aircraft") : (crew == null) != _solo ? "another crew"
            : _aircraft.persistentID.Id != _sortie ? "another sortie" : _aircraft.disabled ? "the aircraft is lost" : crew != null && (me != _me || CrewMod.SeatOf(crew, me) != _plan.Seat) ? "another seat"
            : _front == null || _inside == null || _part == null || _part.IsDetached() ? Station.BrokenOff : null;

        private static long Now => (long)(Time.unscaledTimeAsDouble * 1000.0);

        private void Run(object? crew)
        {
            float now = Time.unscaledTime;
            // The crew system only waits for the first start. Here the engines have to be on, so stopping them clears the screens too.
            bool powered = _aircraft.Ignition && (crew == null || !CrewMod.Dark) && _front.enabled && _front.gameObject.activeInHierarchy;
            if (powered != _powered)
            {
                _powered = powered;
                Turn();
                if (!powered)
                    Release();
                Plugin.Log.LogInfo(powered ? "Specialist's screens have power." : "Specialist's screens have no power.");
            }
            _inSeat = crew == null ? Screens.InCockpitView(_aircraft) : CrewMod.InOwnSeat;
            _panels.Tick(powered);
            Open(crew, now);
            Jam(crew, now);
            bool seated = _inSeat && !DynamicMap.mapMaximized;
            if (seated != _seated)
            {
                _seated = seated;
                Turn();
                if (_seen)
                    Plugin.Log.LogInfo(seated ? "Back at the specialist's screens." : $"{(_inSeat ? "Big map open" : "Out of the seat view")}, specialist's screens off.");
                _seen = true;
            }
            if (!seated || !powered)
            {
                Release();
                _map.Show(false);
                _card.Show(false);
                return;
            }
            Look(false);
            Listen(crew);
            Cover.Add(_inside.transform, _plan.Map, 0.018f);
            Cover.Add(_inside.transform, _plan.Card, 0.018f);
            foreach (Wing wing in _wings)
                Cover.Add(_inside.transform, wing.Face, 0.018f);
            Draw(crew, now);
        }

        /// <summary>What this player's own map has now. A press goes by the map of that moment, and the order of the contacts too.</summary>
        private void Look(bool atOnce)
        {
            float now = Time.unscaledTime;
            if (!atOnce && now < _nextLook)
                return;
            _nextLook = now + 0.1f;
            _view = _source.Read(_aircraft, _memory, _warned, SharedCamera.OwnIds(_aircraft), 0, _solo ? Locks.None : Aboard.LocksFor(_aircraft, _me), true);
            Focus was = _cycle.State;
            _cycle.See(_view == null ? new List<Blip>() : _view.Marks.ConvertAll(mark => mark.Told), _view?.OwnEast ?? 0f, _view?.OwnNorth ?? 0f, Now);
            if (was != _cycle.State)
                Plugin.Log.LogInfo(_cycle.State == Focus.Lost ? $"Contact {_cycle.Id} has gone from the map." : $"Contact {_cycle.Id} is back on the map.");
            if (!_list)
                return;
            // After another button over the list it's sorted anew, wherever the pointer is.
            if (_onList && _listing.Filter == _cycle.Filter)
                _cycle.Hold(_listing.Ids, Now);
            _listing.See(_cycle.Order(), _cycle.Filter, _cycle.Still, _onList, Fit, Now);
        }

        private int Span => RearPages.SpanOf(_plan.Map.Width, _list);

        /// <summary>How many rows the list has on one page.</summary>
        private int Fit => TargetList.Fit(_plan.Map.Width - Span, _plan.Map.Height - RearPages.Head - RearPages.Foot);

        /// <summary>The list goes to the contact looked at.</summary>
        private void Follow()
        {
            Look(true);
            if (_list && _cycle.State == Focus.On)
                _listing.Open(_cycle.Id, Fit);
        }

        private bool TryFind(uint id, out Mark mark)
        {
            int at = id == 0 || _view == null ? -1 : _view.Marks.FindIndex(one => one.Id == id);
            mark = at < 0 ? default : _view!.Marks[at];
            return at >= 0;
        }

        private void Listen(object? crew)
        {
            bool free = Keys.Free;
            if (_loan.Wanted(Keys.Down(Control.Point), free))
                Pointer.Take();
            else
                Pointer.GiveBack();
            if (free)
            {
                if (Keys.Down(Control.Map))
                    Do(_native ? Act.Tac : _memory.Follow ? Act.Native : Act.Recentre, crew);
                if (!_native)
                {
                    foreach ((Control key, Act act) in ByKey)
                        if (Keys.Down(key))
                        {
                            _used[1] |= act == Act.Previous || act == Act.Next;
                            _used[2] |= act == Act.Lock;
                            // Those are about the contact, so that's what the upper screen shows.
                            _jamPage &= act == Act.ZoomOut || act == Act.ZoomIn;
                            Do(act, crew);
                        }
                    if (Keys.Down(Control.Filter))
                    {
                        _used[3] = true;
                        _jamPage = false;
                        Do(Act.NextSort, crew);
                    }
                    if (Keys.Down(Control.List))
                    {
                        _used[6] = true;
                        Do(_list ? Act.Tactical : Act.Targets, crew);
                    }
                }
            }
            if (!Pointer.On)
            {
                _aimed = false;
                _held = Side.None;
                _onList = false;
                Point(Act.None, default);
                Settings.Beside = _turned;
                return;
            }
            (Side side, float x, float y) = _aimed ? Aim() : default;
            _used[0] |= side == Side.Map || side == Side.Card;
            Act under = side == Side.Map ? _map.Under(x, y) : side == Side.Card ? _card.Under(x, y) : Act.None;
            _onList = side == Side.Map && !_native && _list && _map.Shown.View != null && x >= _map.Shown.Span && OnGround(y);
            Point(under, _onList ? _map.Named(x, y) : default);
            if (Input.GetMouseButtonDown(0))
            {
                (_held, _heldAct, _heldX, _heldY, _dragged) = (side, under, x, y, false);
                // The map waits until the button is let go, because a drag starts the same way.
                if (side == Side.Card && under != Act.None)
                    Do(under, crew);
            }
            if (_held == Side.Map && side == Side.Map && Input.GetMouseButton(0) && _heldAct == Act.None && OnGround(_heldY) && _heldX < _map.Shown.Span)
                Drag(x, y);
            if (Input.GetMouseButtonUp(0))
            {
                if (_held == Side.Map && side == Side.Map && !_dragged)
                {
                    if (_heldAct == Act.None)
                        Click(_heldX, _heldY);
                    else if (under == _heldAct)
                        Do(_heldAct, crew);
                }
                _held = Side.None;
            }
            float wheel = ViewZoom.Wheel;
            if (side != Side.None)
                ViewZoom.Over();
            if (wheel != 0f && side == Side.Beside && _arm != null)
                Say("THE ARM IS FIXED");
            else if (wheel != 0f && side == Side.Beside)
            {
                _turned = Mathf.Clamp(_turned + (wheel > 0f ? Swing : -Swing), 0, Widest);
                foreach (Wing wing in _wings)
                    wing.Turn(_turned);
                Say(_turned == 0 ? "SCREENS FLAT" : $"SCREENS TURNED {_turned}\u00B0");
            }
            else if (wheel != 0f && _onList)
                Do(wheel > 0f ? Act.PageUp : Act.PageDown, crew);
            else if (wheel != 0f && !_native && side != Side.None && !(side == Side.Card && _jamPage))
                Do(side == Side.Map ? (wheel > 0f ? Act.ZoomIn : Act.ZoomOut) : wheel > 0f ? Act.Previous : Act.Next, crew);
        }

        private void Point(Act under, Zone row)
        {
            bool box = row.Contact != 0 && row.Act == Act.Lock;
            if (under == _under && row.Contact == _hover && box == _onBox)
                return;
            (_under, _hover, _onBox) = (under, row.Contact, box);
            Fresh();
        }

        /// <summary>One of the buttons, by mouse or by key.</summary>
        private void Do(Act act, object? crew)
        {
            Fresh();
            Look(true);
            switch (act)
            {
                case Act.Previous:
                case Act.Next:
                    if (_cycle.Step(act == Act.Next ? 1 : -1, Now))
                    {
                        Told(act == Act.Next ? "NEXT" : "PREV");
                        Follow();
                    }
                    else
                        Say(_cycle.Filter == Filter.All ? "NO HOSTILE CONTACTS" : "NONE WITH THIS FILTER");
                    break;
                case Act.Lock:
                    if (_cycle.State == Focus.On)
                        Lock(_cycle.Id);
                    else
                        Say(_cycle.State == Focus.Lost ? "CONTACT GONE" : "PICK A CONTACT FIRST");
                    break;
                case Act.All:
                case Act.Radar:
                case Act.Air:
                case Act.Surface:
                    _cycle.Show(Sorts.Short[act - Act.All]);
                    Told("FILTER");
                    Follow();
                    break;
                case Act.NextSort:
                    _cycle.Show(Sorts.After(_cycle.Filter, _list));
                    Told("FILTER");
                    Follow();
                    break;
                case Act.SortAll:
                case Act.SortRadar:
                case Act.SortAir:
                case Act.SortMissile:
                case Act.SortGround:
                case Act.SortShip:
                case Act.SortBuilding:
                case Act.SortLocked:
                    _cycle.Show(Sorts.Press(_cycle.Filter, Sorts.Long[act - Act.SortAll]));
                    Told("FILTER");
                    Follow();
                    break;
                case Act.Tactical:
                case Act.Targets:
                    // Done with picking, or TAC pressed again: the map goes with the aircraft from here on.
                    bool home = act == Act.Tactical && _memory.Home();
                    _list = act == Act.Targets;
                    _onList = false;
                    Follow();
                    Plugin.Log.LogInfo(_list ? $"TGT: the list is open, {_listing.Ids.Count} on it, filter {_cycle.Filter}." : $"TAC: the list is closed{(home ? ", and the map follows the aircraft again" : "")}.");
                    break;
                case Act.PageUp:
                case Act.PageDown:
                    _listing.Turn(act == Act.PageUp ? -1 : 1, Fit);
                    break;
                case Act.UnlockAll:
                    int gone = MapSource.Clear(_aircraft);
                    Plugin.Log.LogInfo(gone < 0 ? "UNLOCK ALL: the targeting isn't ready." : $"UNLOCK ALL: {gone} let go on this seat's own list.");
                    Say(gone < 0 ? "CAN'T UNLOCK NOW" : gone == 0 ? "NOTHING LOCKED" : gone == 1 ? "1 TARGET UNLOCKED" : gone + " TARGETS UNLOCKED");
                    Look(true);
                    break;
                case Act.ZoomOut:
                case Act.ZoomIn:
                    _memory.Step(act == Act.ZoomOut ? 1 : -1);
                    Look(true);
                    break;
                case Act.Recentre:
                    if (_memory.Home())
                        Plugin.Log.LogInfo("The map follows the aircraft again.");
                    Look(true);
                    break;
                case Act.Native:
                case Act.Tac:
                    _native = act == Act.Native;
                    Turn();
                    Plugin.Log.LogInfo(_native ? "The front screens' pictures are on. TAC brings the specialist's pages back." : "Specialist's pages on.");
                    break;
                case Act.Track:
                case Act.JamPage:
                    _jamPage = act == Act.JamPage;
                    break;
                case Act.JamOne:
                case Act.JamSplit:
                case Act.JamAuto:
                    Share((JamMode)(act - Act.JamOne), crew);
                    break;
                case Act.JamSwitch:
                    Switch(crew);
                    break;
                case Act.Missile:
                    Missiles.Take(crew, _aircraft);
                    break;
            }
        }

        /// <summary>
        /// The jammer goes on with what it was told while the player looks at something else: a gun's camera, the big map, or what's
        /// outside. It stops when they switch it off, when the pilot takes it back, and when they leave the seat or the engines stop.
        /// </summary>
        private void Jam(object? crew, float now)
        {
            if (now >= _nextJammer)
            {
                _nextJammer = now + 0.5f;
                (_jammer, _mine) = Jammer(crew);
                _pods = Missiles.Pods(_aircraft);
            }
            if (Keys.FreeOnMap)
            {
                if (Keys.Down(Control.Jam))
                {
                    _used[4] = true;
                    Switch(crew);
                }
                if (Keys.Down(Control.JamMode))
                {
                    _used[5] = true;
                    Share(_jam.After(CrewMod.AutoJamming), crew);
                }
            }
            if (_jam.Mode == JamMode.Auto && !CrewMod.AutoJamming)
            {
                Share(JamMode.One, crew);
                Missiles.Tell(crew, Missiles.NotAllowed, "Mode is ONE now");
            }
            if (now < _nextOrder)
                return;
            _nextOrder = now + 0.1f;
            _warned = Missiles.Warned(_aircraft);
            if (!_mine || !_aircraft.Ignition || (crew != null && CrewMod.Dark))
            {
                if (_jam.Off())
                    Plugin.Log.LogInfo(_mine ? "Jammer's switch off: the aircraft has no power." : $"Jammer's switch off: it's with {_jammer} now.");
                Quiet();
                return;
            }
            if (!_asked)
                (_asked, _askedAt) = (true, now);
            _aims = _jam.Targets(SharedCamera.OwnIds(_aircraft), _warned, _pods);
            JamLink.Order(_sortie, _jam.On, _aims);
            _doing = JamLink.Latest(_sortie);
            string told = _doing == null ? "no news of the pods" : Array.TrueForAll(_doing, one => one == 0) ? "no pod is jamming" : "jamming " + string.Join(" and ", Array.ConvertAll(_doing, one => one == 0 ? "nothing" : one.ToString()));
            if (told == _jamTold)
                return;
            _jamTold = told;
            Plugin.Log.LogInfo($"From the pilot's PC: {told}.");
        }

        /// <summary>The pods are told to stop, once.</summary>
        private void Quiet()
        {
            if (_asked)
                JamLink.Order(_sortie, false, new uint[0]);
            _asked = false;
            _doing = null;
            _aims = new uint[0];
            _jamTold = "";
        }

        /// <summary>Why the switch can't be used now, and what helps. Nothing when it can.</summary>
        private (string Not, string Instead) Why()
        {
            if (_pods == 0)
                return ("NO JAMMING POD", "");
            if (!_mine)
                return ((_jammer == "PILOT" ? "THE PILOT" : _jammer) + " HAS THE JAMMER", "THE PILOT HANDS IT OVER WITH F5");
            if (!JamLink.On)
                return ("ONLY THE TRIGGER WORKS", "THE SWITCH NEEDS THE NEW PACK ON THE HOST'S PC");
            if (_doing == null)
                return Time.unscaledTime - _askedAt < 2f ? ("ONE MOMENT", "") : ("NO ANSWER FROM THE PILOT'S PC", "IT NEEDS THE NEW PACK FOR THE SWITCH");
            return ("", "");
        }

        private void Switch(object? crew)
        {
            Fresh();
            _jamPage = true;
            _nextOrder = 0f;
            string not = Why().Not;
            if (not.Length > 0 && !_jam.On)
            {
                Plugin.Log.LogInfo($"JAM: not now, {not}.");
                Missiles.Tell(crew, not, "");
                return;
            }
            _jam.Press();
            Plugin.Log.LogInfo($"JAM: {(_jam.On ? "on" : "off")}, {JamWords.Of(_jam.Mode)}, {_pods} pods.");
            if (!_seated || _native)
                Missiles.Tell(crew, _jam.On ? "Jammer on, " + JamWords.Of(_jam.Mode).ToLowerInvariant() : "Jammer off", "");
        }

        private void Share(JamMode mode, object? crew)
        {
            Fresh();
            _jamPage = true;
            _nextOrder = 0f;
            if (mode == JamMode.Auto && !CrewMod.AutoJamming)
            {
                Plugin.Log.LogInfo("JAM mode: AUTO isn't allowed by the host.");
                Missiles.Tell(crew, Missiles.NotAllowed, "");
                return;
            }
            _jam.Set(mode);
            Plugin.Log.LogInfo($"JAM mode: {JamWords.Of(mode)}.");
            if (!_seated || _native)
                Missiles.Tell(crew, "Jammer mode: " + JamWords.Of(mode).ToLowerInvariant(), "");
        }

        private void Told(string what)
        {
            (int place, int total) = _cycle.Count();
            Plugin.Log.LogInfo($"{what}: {(_cycle.State == Focus.On ? $"contact {_cycle.Id}, {place} of {total}" : $"no contact, {total} on the list")}, filter {_cycle.Filter}.");
        }

        /// <summary>A click on the map locks a contact, and the upper screen shows it. In the list, a row is only looked at, and its box locks it.</summary>
        private void Click(float x, float y)
        {
            Laid map = _map.Shown;
            if (map.View == null || !OnGround(y))
                return;
            bool list = x >= map.Span;
            Zone named = _map.Named(x, y);
            uint id = named.Contact;
            if (id == 0 && !list)
                id = MapSource.At(map.View, x, y, map.Field);
            if (id == 0)
                return;
            Fresh();
            Look(true);
            if (list)
            {
                bool looked = _cycle.State == Focus.On && _cycle.Id == id;
                if (!looked && !_cycle.Pick(id, true))
                    Say("CONTACT GONE");
                else if (looked || named.Act == Act.Lock)
                    Lock(id);
                else
                    Told("LIST");
                return;
            }
            // As on the game's own big map and in every other seat, one click locks, and another one lets go.
            bool here = _cycle.State == Focus.On && _cycle.Id == id;
            if (here || _cycle.Pick(id))
            {
                if (!here)
                {
                    Told("PICK");
                    Follow();
                }
                Lock(id);
            }
            else if (!TryFind(id, out Mark mark))
                Say("CONTACT GONE");
            else if (mark.Hostile && Missiles.Key.Length > 0)
                Say("MISSILE", Keys.Label(Control.Missile) + " LOCKS THE NEAREST");
            else
                Say(mark.Hostile ? "MISSILE" : "NOT HOSTILE");
        }

        private void Lock(uint id)
        {
            (string happened, string say) = _source.Lock(id, _aircraft);
            Plugin.Log.LogInfo($"LOCK: contact {id}, {happened}.");
            if (say.Length > 0)
                Say(say);
            Look(true);
        }

        private bool OnGround(float y) => y >= RearPages.Head && y <= _plan.Map.Height - RearPages.Foot;

        /// <summary>What's under the pointer comes along.</summary>
        private void Drag(float x, float y)
        {
            float across = x - _heldX, down = y - _heldY;
            if (!_dragged)
            {
                if (!MapPick.Drags(across, down))
                    return;
                // From here on, so the map doesn't jump by the way that it took to become a drag.
                (_dragged, _heldX, _heldY) = (true, x, y);
                return;
            }
            (_heldX, _heldY) = (x, y);
            float metres = 1f / _map.Shown.Field.PixelsPerMetre(_memory.Metres);
            _memory.Follow = false;
            _memory.X = Mathf.Clamp(_memory.X - across * metres, -200000f, 200000f);
            _memory.Z = Mathf.Clamp(_memory.Z + down * metres, -200000f, 200000f);
            Look(true);
            _map.Next = 0f;
        }

        private (Side, float, float) Aim()
        {
            (float x, float y, float z) = Sight.Through(Input.mousePosition.x, Input.mousePosition.y, Screen.width, Screen.height, _upright);
            Vector3 from = _eye.MultiplyPoint3x4(Vector3.zero), along = _eye.MultiplyVector(new Vector3(x, y, z));
            return _plan.Meet((from.x, from.y, from.z), (along.x, along.y, along.z), _wings.ConvertAll(wing => wing.Face).ToArray());
        }

        private void Fresh() => _map.Next = _card.Next = 0f;

        private void Turn()
        {
            _map.Turn();
            _card.Turn();
            _onList = false;
            // A click or drag that began on what's gone mustn't go on in what comes.
            _held = Side.None;
        }

        /// <summary>The game has its mouse back now, and keeps it until the pointing key is pressed again.</summary>
        private void Release()
        {
            _loan.End();
            Pointer.GiveBack();
            _held = Side.None;
            _under = Act.None;
            _aimed = false;
        }

        private void Say(string text, string hint = "")
        {
            _cue = text;
            _cueHint = hint;
            _cueUntil = Time.unscaledTime + 2f;
            _card.Next = 0f;
        }

        /// <summary>What goes on the bottom line: a missile on its way, and a word on what the player just did.</summary>
        private Notice Note(object? crew)
        {
            bool cue = Time.unscaledTime < _cueUntil;
            if (!Threats.TryLead(_warned, out Threat threat))
                return Notice.First("", "", cue ? _cue : "", _cueHint);
            List<uint> own = SharedCamera.OwnIds(_aircraft);
            string hint = JamWords.Hint(Missiles.Hint(threat, _aircraft, crew), threat.Radar, _doing != null && Array.IndexOf(_doing, threat.Id) >= 0, Why().Not.Length == 0, _jam.On, _jam.Mode, own.Count > 0 && own[0] == threat.Id, Keys.Label(Control.Jam));
            return Notice.First("MISSILE" + Missiles.Far(threat) + (_warned.Count > 1 ? $" (+{_warned.Count - 1})" : ""), Letters.Plain(hint, "", 60), cue ? _cue : "", _cueHint);
        }

        /// <summary>
        /// The capacitor for both pages. They're drawn at different moments, and while jamming drains it they would differ if each
        /// of them read it for itself. So there's one reading, which is taken anew when the map is drawn.
        /// </summary>
        private float Charge(float now)
        {
            if (now >= _nextCharge)
            {
                _nextCharge = now + Often;
                PowerSupply power = _aircraft.GetPowerSupply();
                _charge = power == null ? float.NaN : power.GetCharge();
            }
            return _charge;
        }

        /// <summary>A pod's target by the name it has on the map, and how far off that is.</summary>
        private PodRow Pod(int pod)
        {
            uint meant = JamPlan.For(pod, _aims), doing = _doing != null && pod < _doing.Length ? _doing[pod] : 0, shown = doing != 0 ? doing : meant;
            PodState state = JamPlan.StateOf(_jam.On, meant, doing);
            if (TryFind(shown, out Mark mark) && _view is MapView view)
                return new PodRow(string.IsNullOrEmpty(mark.Code) ? "CONTACT" : mark.Code, Away(Mathf.Sqrt((mark.East - view.OwnEast) * (mark.East - view.OwnEast) + (mark.North - view.OwnNorth) * (mark.North - view.OwnNorth))).Told, state);
            int warned = _warned.FindIndex(threat => threat.Id == shown);
            return new PodRow(warned >= 0 ? "MISSILE" : shown == 0 ? "" : "TARGET " + shown, warned >= 0 && _warned[warned].Away < float.MaxValue ? Away(_warned[warned].Away).Told : "", state);
        }

        /// <summary>Who has the jammer. The pilot hands it out in the crew system's window.</summary>
        private (string, bool) Jammer(object? crew)
        {
            if (!Missiles.HasJammer(_aircraft))
                return ("NONE", false);
            if (crew == null || CrewMod.Jams(crew, _me))
                return ("YOURS", true);
            foreach (uint member in CrewMod.Members(crew))
                if (CrewMod.Jams(crew, member))
                    return (CrewMod.Seat(crew, _aircraft, member), false);
            return ("PILOT", false);
        }

        private void Draw(object? crew, float now)
        {
            _map.Fetch();
            _card.Fetch();
            Act under = _under;
            if (_native)
            {
                if (_card.Due(now))
                    _card.Start(now + 1f, default, (p, zones) => RearPages.Back(p, zones, under));
            }
            else
            {
                (int place, int total) = _cycle.Count();
                Mark mark = default;
                bool on = _cycle.State == Focus.On && TryFind(_cycle.Id, out mark);
                float east = on ? mark.East - _view!.OwnEast : 0f, north = on ? mark.North - _view!.OwnNorth : 0f;
                Reading far = on ? Away(Mathf.Sqrt(east * east + north * north)) : default;
                if (on)
                    (_name, _code) = (mark.Name ?? "CONTACT", mark.Code ?? "");
                if (_view == null)
                {
                    if (_map.Due(now))
                        _map.Start(now + 1f, default, (p, zones) => RearPages.Nothing(p, "NO MAP OF YOUR SIDE"));
                }
                else if (_map.Due(now))
                {
                    int span = Span;
                    Field field = RearPages.FieldOf(span, _plan.Map.Height);
                    var tac = new TacView
                    {
                        Map = _view, Inner = Away(_view.Metres / 4f).Told, Middle = Away(_view.Metres / 2f).Told, Across = Away(_view.Metres * span / (2f * field.Ring)).Told, Filter = _cycle.Filter, Focus = on ? mark.Id : 0, Far = far,
                        Charge = Charge(now), Fuel = _aircraft.fuelLevel, Jammed = _doing == null ? new uint[0] : Array.FindAll(_doing, one => one != 0), List = _list ? Rows(_view) : null,
                    };
                    _map.Start(now + Often, new Laid(_view, field, span), (p, zones) => RearPages.Map(p, tac, zones, under));
                }
                if (_jamPage && _card.Due(now))
                {
                    (string not, string instead) = Why();
                    int missiles = _warned.FindAll(threat => threat.Radar).Count;
                    var jam = new JamView
                    {
                        Mode = _jam.Mode, On = _jam.On, Auto = CrewMod.AutoJamming, Not = not, Instead = instead, About = JamWords.About(_jam.Mode, SharedCamera.OwnIds(_aircraft).Count, missiles, _pods), Charge = Charge(now),
                        Missile = missiles > 0, Jammer = _jammer, Mine = _mine, Trigger = Missiles.Picked(_aircraft),
                        Lesson = RearPages.JamLesson(Pointer.On, new[] { _used[0], _used[4], _used[5] }, Keys.Label(Control.Point), Keys.Label(Control.Jam), Keys.Label(Control.JamMode)),
                    };
                    var pods = new List<PodRow>();
                    for (int i = 0; i < _pods; i++)
                        pods.Add(Pod(i));
                    jam.Pods = pods.ToArray();
                    Notice note = Note(crew);
                    _card.Start(now + 0.1f, default, (p, zones) => RearPages.Jam(p, jam, note, zones, under));
                }
                else if (_card.Due(now))
                {
                    var track = new TrackView
                    {
                        Filter = _cycle.Filter, State = _cycle.State, Place = place, Total = total, Name = _name, Code = _code, Remembered = mark.Remembered, Locked = mark.Locked, By = mark.By ?? "",
                        Bearing = Mathf.Atan2(east, north) * Mathf.Rad2Deg, Far = far, Jammer = _jam.On ? "ON, " + JamWords.Of(_jam.Mode) : _jammer, Mine = _mine, Jams = _jam.On,
                        Lesson = RearPages.Lesson(Pointer.On, _used, Keys.Label(Control.Point), Keys.Label(Control.Previous), Keys.Label(Control.Next), Keys.Label(Control.Lock), Keys.Label(Control.Filter), _used[6] ? "" : Keys.Label(Control.List)),
                    };
                    Notice note = Note(crew);
                    _card.Start(now + 0.1f, default, (p, zones) => RearPages.Card(p, track, note, zones, under));
                }
            }
            _map.Show(!_native);
            _card.Show(!_native, _native);
        }

        /// <summary>The open page of the list, from the same moment as the map beside it.</summary>
        private ListView Rows(MapView view)
        {
            int fit = Fit;
            var rows = new List<ListRow>();
            for (int i = _listing.Page * fit; i < _listing.Ids.Count && rows.Count < fit; i++)
            {
                uint id = _listing.Ids[i];
                bool on = TryFind(id, out Mark mark);
                float east = mark.East - view.OwnEast, north = mark.North - view.OwnNorth;
                rows.Add(on ? new ListRow(mark, Away(Mathf.Sqrt(east * east + north * north)), _doing != null && Array.IndexOf(_doing, id) >= 0) : default);
            }
            return new ListView
            {
                Rows = rows.ToArray(), Page = _listing.Page, Pages = _listing.Pages(fit), Total = _cycle.Count().Total, Filter = _cycle.Filter, Focus = _cycle.State == Focus.On ? _cycle.Id : 0,
                Hover = _hover, OnBox = _onBox, Any = SharedCamera.OwnIds(_aircraft).Count > 0, Unit = Away(50000f).Unit,
            };
        }

        private static Reading Away(float metres) => Reading.Of(UnitConverter.DistanceReading(metres));

        /// <summary>
        /// Hangs the screens beside the seat on its arm, or turns them towards it where they are. Somebody may come to the seat next to this one or leave it.
        /// </summary>
        private void Open(object? crew, float now)
        {
            if (now < _nextWings)
                return;
            _nextWings = now + 1f;
            string? armless = _plan.Arm.Length == 0 ? "there's none for this seat" : !Settings.Arm ? "it's off in the settings" : Taken(crew) ? "somebody sits in the other back seat" : null;
            // A try that failed isn't repeated until something about it has changed.
            if (armless == _armless && _wings.Count == _plan.Beside.Length && !_wings.Exists(wing => wing.Gone))
                return;
            _armless = armless;
            Fold();
            foreach (Beside one in _plan.Beside)
                if (Wing.On(_inside, one) is Wing wing)
                    _wings.Add(wing);
            if (armless == null)
                armless = _wings.Count < _plan.Beside.Length ? "not all of them are there" : _wings.Exists(wing => !wing.Fits) ? "they aren't as they were measured" : Hang();
            if (armless != null)
                foreach (Wing wing in _wings)
                    wing.Turn(_turned);
            string open = $"{_wings.Count} of {_plan.Beside.Length} found, " + (armless == null ? "on the arm." : $"turned {_turned} degrees. No arm: {armless}.");
            if (_open == open)
                return;
            _open = open;
            Plugin.Log.LogInfo("Screens beside the seat: " + open);
        }

        /// <summary>The arm first, so that nothing hangs in the air if it can't be made.</summary>
        /// <returns>Why there's none, or null when it's up.</returns>
        private string? Hang()
        {
            try
            {
                _arm = new Arm(_inside, _plan.Arm);
                foreach (Wing wing in _wings)
                    wing.Hang();
                return null;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"The arm couldn't be made: {e.Message}.");
                _arm?.Dispose();
                _arm = null;
                return "it couldn't be made";
            }
        }

        /// <summary>Whoever sits in the seat next to this one has those screens in front of them, and this player sees that too.</summary>
        private bool Taken(object? crew)
        {
            if (crew != null && _plan.Neighbour >= 0)
                foreach (uint member in CrewMod.Members(crew))
                    if (CrewMod.SeatOf(crew, member) == _plan.Neighbour)
                        return true;
            return false;
        }

        private void Fold()
        {
            foreach (Wing wing in _wings)
                wing.Dispose();
            _wings.Clear();
            _arm?.Dispose();
            _arm = null;
        }

        private void Began(ScriptableRenderContext context, Camera camera)
        {
            _camera = camera;
            Part.Specialist.Run(_before);
        }

        /// <summary>Everything has its place for this frame now. The head stays where there's room for it, and this is what the player will click on in the next frame.</summary>
        private void Before()
        {
            CameraStateManager view = SceneSingleton<CameraStateManager>.i;
            if (view == null || _inside == null || (_camera != view.mainCamera && _camera != view.cockpitCamRender))
                return;
            if (_inSeat && _camera == view.mainCamera)
                Heads.Stay(_aircraft, view.transform, _plan.Room, ref _stayed);
            if (!Pointer.On && _told)
                return;
            Camera eyes = view.cockpitCamRender;
            _eye = _inside.transform.worldToLocalMatrix * eyes.cameraToWorldMatrix;
            _upright = eyes.fieldOfView;
            _aimed = Pointer.On;
            if (_told || !_seated || !_powered)
                return;
            // Once for the log, to compare with the measurements in the installed files.
            _told = true;
            Vector3 at = _eye.MultiplyPoint3x4(Vector3.zero), looks = _eye.MultiplyVector(Vector3.back);
            Plugin.Log.LogInfo($"Specialist's eye at ({at.x:0.000}, {at.y:0.000}, {at.z:0.000}) m in the cockpit, {(at - Wing.Of(_plan.Eye)).magnitude * 1000f:0} mm from where it was measured, looking ({looks.x:0.00}, {looks.y:0.00}, {looks.z:0.00}), view {_upright:0} degrees, screen {Screen.width} x {Screen.height}.");
        }
    }
}
