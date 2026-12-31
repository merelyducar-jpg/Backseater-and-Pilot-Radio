using System;
using System.Collections.Generic;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.Rendering;

namespace CrewStations
{
    /// <summary>
    /// One crew member's own right-hand display: for this sortie, this aircraft, this seat and this glass. Another one means
    /// a new station that remembers nothing. It exists only on the PC of whoever sits there. The others aboard are told what's
    /// on it, and draw their own copy of it: <see cref="SeatCopy"/>. Without a crew it only comes on for the solo test, for the
    /// pilot alone in a single-player mission; the crew is null then.
    ///
    /// Other seats have the same as a <see cref="Stand"/>, on a monitor of ours or on the aircraft's own glass. In the Chicane and for the Tarantula's WSO, CAM opens the gun page. The pilot of a Chicane isn't
    /// told anything, because nobody else can see its front, and the crew system's own gun view and its key aren't touched.
    /// </summary>
    internal sealed class Station
    {
        /// <summary>What was drawn, to go with the right ground or picture, or to be dropped if the page has changed since.</summary>
        private struct Drawing
        {
            public int Turn;
            public Page Page;
            public MapView? Map;
            public bool Live;

            /// <summary>There's something on the bottom line that isn't there on every page of this kind.</summary>
            public bool Line;
        }

        /// <summary>It won't come back on this aircraft, so nothing is tried on it again.</summary>
        public const string BrokenOff = "the cockpit has broken off";

        private static Station? _now;
        private static Aircraft? _refused;

        /// <summary>The test grid was taken off by hand.</summary>
        private static bool _off;

        private readonly Aircraft _aircraft;
        private readonly uint _sortie, _me;
        private readonly bool _solo;
        private readonly Renderer _front;

        /// <summary>One of the other seats and what its monitor stands in or its page is in front of, or null for the Alkyon's screen.</summary>
        private readonly Stand? _stand;

        /// <summary>Where the second monitor is measured. That's the same one, but for the Alkyon.</summary>
        private readonly Stand _unit;
        private readonly Renderer _carrier;
        private readonly Arm? _body;

        /// <summary>The second monitor, with the list of targets, or null: then the list is a page of this display. And whether it was wanted.</summary>
        private readonly TargetPanel? _panel;

        /// <summary>The wide panel's own screen for the map, and its strip of figures. Null in every other seat.</summary>
        private readonly ChartPanel? _chart;
        private readonly StripPanel? _strip;
        private readonly bool _second;
        private bool _inSeat, _stayed;
        private readonly int _seat;
        private readonly UnitPart _part;
        private readonly DisplayState _state;
        private readonly Glass _glass;
        private readonly MapSource _map = new MapSource();
        private readonly Artist _artist = new Artist(Pages.Width, Pages.Height), _engraver = new Artist(KeyCaps.Width * KeyCaps.Count, KeyCaps.Height);

        private bool _flies, _seated, _seen, _hasCamera, _hasTarget, _compose;
        private int _turn;
        private Drawing _drawing, _shown = new Drawing { Turn = -1 };
        private List<Zone> _zones = new List<Zone>();
        private float _next, _nextCompose, _nextLook, _nextShare, _nextTry, _cueUntil;
        private string _cue = "", _cueHint = "", _left = "";

        /// <summary>The target picture is the pilot's.</summary>
        private string _lead = "";

        /// <summary>CAM has a choice of two pictures, whose buttons stand where an offer would.</summary>
        private int _systems, _shared;
        private (Page, bool, bool, int, int, bool?)? _engraved;

        // Pictures. One that failed isn't tried again until CAM is pressed again.
        private Feeds _failed;
        private NoseCamera? _nose;

        /// <summary>For the gun page of a monitor of ours: the gun, and the small camera on it. A camera that failed isn't tried again until CAM is.</summary>
        private readonly GunSight? _gun;
        private GunCamera? _barrel;
        private bool _barrelFailed;
        private Texture? _target, _symbols;
        private Pulse _targetPulse;
        private int _targetPictures;

        // The pointer, in the space of the game's screen object.
        private Matrix4x4 _eye;
        private float _upright;
        private bool _aimed, _dragged;
        private Hit _under, _held;
        private Zone _heldZone;
        private float _heldX, _heldY;
        private readonly Loan _loan = new Loan();

        // The list of targets. It goes by the aircraft and not by where the map has been dragged.
        private readonly MapMemory _around = new MapMemory();
        private Roster _roster = new Roster();
        private MapView? _nearby;
        private float _nextNearby;

        /// <summary>Every frame, after the game and the crew system have done theirs.</summary>
        public static void Tick()
        {
            object? crew = CrewMod.Crew;
            Aircraft? aboard = CrewMod.Boarded;
            if (aboard == null && Alone(crew) is Aircraft own)
            {
                aboard = own;
                crew = null;
            }
            uint me = GameManager.GetLocalPlayer(out Player player) && player != null ? player.NetId : 0;
            if (_now != null && _now.Over(crew, aboard, me) is string why)
            {
                if (why == BrokenOff)
                    _refused = aboard;
                Leave(why);
            }
            if (aboard == null)
            {
                _refused = null;
                _off = false;
            }
            if (Settings.Grid && (_now != null || _off) && Keys.Free && Keys.Down(Control.Camera))
            {
                _off = !_off;
                if (_off)
                    Leave("the test grid was taken off by hand, the same key puts it back");
            }
            if (_now == null && !_off && aboard != null && !aboard.disabled && !ReferenceEquals(aboard, _refused) && aboard.definition != null)
            {
                string vehicle = aboard.definition.jsonKey;
                int seat = crew == null || me == 0 ? -1 : CrewMod.SeatOf(crew, me);
                // The solo look says which seat it's at. The specialist's isn't one of these.
                Stand? stand = crew == null ? (ReferenceEquals(BackSeat.Now, aboard) && Array.IndexOf(Seats.All, BackSeat.Plan) < 0 ? For(vehicle, BackSeat.Plan!.Seat) : null) : seat < 0 ? null : For(vehicle, seat);
                if (crew == null ? ReferenceEquals(aboard, Alone(null)) && (stand == null ? vehicle == Shape.Vehicle : ReferenceEquals(BackSeat.Now, aboard)) : stand != null || (vehicle == Shape.Vehicle && seat == Shape.Seat))
                    Enter(aboard, me, crew == null, stand);
            }
            if (_now != null)
            {
                _now.Run(crew);
                _now.Share(crew);
            }
            LocalDisplay.Shows = _now == null ? 0 : _now.Shows();
            LocalDisplay.Solo = _now != null && _now._solo ? 1 : 0;
        }

        /// <summary>The first seat of that aircraft, or the one with that number, if it has pages and they're wanted.</summary>
        internal static Stand? For(string vehicle, int seat = -1) =>
            Array.Find(Stand.All, one => one.Vehicle == vehicle && (seat < 0 || one.Seat == seat) && (one.Own != null ? Settings.CrewPages : ReferenceEquals(one, Stand.Chicane) ? Settings.GunnerMonitor : Settings.CrewMonitors));

        /// <summary>The aircraft this player flies for the solo test, or null.</summary>
        internal static Aircraft? Alone(object? crew)
        {
            if (!Settings.Solo)
                return null;
            bool flies = GameManager.GetLocalAircraft(out Aircraft own) && own != null;
            return SoloTest.Allowed(Settings.Solo, GameManager.gameState == GameState.SinglePlayer, flies, crew == null ? 0 : CrewMod.Members(crew).Count) ? own : null;
        }

        /// <summary>This player has the Alkyon's display, whether they look at it or not. The pilot has a copy of that one, which offers go by.</summary>
        public static bool IsOn(Aircraft aircraft) => _now != null && _now._stand == null && ReferenceEquals(_now._aircraft, aircraft);

        /// <summary>This player's seat has a display, whether it has power or not.</summary>
        public static bool Here => _now != null;

        /// <summary>Puts a message on the display's bottom line, if the player has the display in front of them now.</summary>
        public static bool TrySay(string text, string hint)
        {
            if (!(_now is Station station) || !station._seated || !station._state.Powered || Settings.Grid)
                return false;
            station.Say(Letters.Plain(text, "", 60), Letters.Plain(hint, "", 60));
            return true;
        }

        /// <summary>Takes everything off the cockpit again and gives back the mouse.</summary>
        public static void Leave(string why)
        {
            Pointer.GiveBack();
            if (!(_now is Station station))
                return;
            _now = null;
            LocalDisplay.Shows = LocalDisplay.Solo = 0;
            RenderPipelineManager.beginCameraRendering -= station.Began;
            RenderPipelineManager.endCameraRendering -= station.Ended;
            station.CloseCameras();
            station._glass.Dispose();
            station._body?.Dispose();
            station._panel?.Dispose();
            station._chart?.Dispose();
            station._strip?.Dispose();
            Plugin.Log.LogInfo(station.HasStock ? $"{(station._stand == null ? "Right-hand display" : "Pages in the " + station._stand.Name)} released: {why}. The game's own picture is back." : $"Monitor in the {station._stand!.Name} taken out: {why}. The cockpit is as the game has it.");
        }

        /// <summary>The object that has the right-hand glass on it. False when it isn't the one that was measured, or no longer on the aircraft.</summary>
        internal static bool TryFit(Aircraft aircraft, out Renderer front, out UnitPart part)
        {
            Renderer? found = Screens.FrontOf(aircraft);
            Mesh? mesh = found == null || !found.TryGetComponent(out MeshFilter filter) ? null : filter.sharedMesh;
            UnitPart? on = found == null ? null : found.GetComponentInParent<UnitPart>();
            front = found!;
            part = on!;
            if (found != null && on != null && found.sharedMaterial != null && mesh != null && mesh.name == Shape.Screen && mesh.vertexCount == Shape.Points)
                return !on.IsDetached();
            Plugin.Log.LogWarning($"The Alkyon's screen isn't the one that was measured ({(mesh == null ? "no mesh" : $"{mesh.name}, {mesh.vertexCount} points")}). The cockpit stays as it is.");
            return false;
        }

        /// <summary>The cockpit part that a monitor of ours stands in, and the game's own screen for its brightness.</summary>
        internal static bool TryStand(Aircraft aircraft, Stand stand, out Renderer front, out Renderer carrier, out UnitPart part)
        {
            Renderer? screen = Screens.FrontOf(aircraft), inside = Specialist.Named(aircraft, stand.Inside);
            Mesh? mesh = inside == null || !inside.TryGetComponent(out MeshFilter filter) ? null : filter.sharedMesh;
            UnitPart? on = inside == null ? null : inside.GetComponentInParent<UnitPart>();
            front = screen!;
            carrier = inside!;
            part = on!;
            if (screen != null && screen.sharedMaterial != null && inside != null && on != null && mesh != null && mesh.name == stand.Mesh && mesh.vertexCount == stand.Points)
                return !on.IsDetached();
            Plugin.Log.LogWarning($"The {stand.Name}'s {stand.Place} isn't the one that was measured (front screen {(screen == null ? "missing" : "there")}, {(mesh == null ? "no interior" : $"{mesh.name}, {mesh.vertexCount} points")}). The cockpit stays as it is.");
            return false;
        }

        private static void Enter(Aircraft aircraft, uint me, bool solo, Stand? stand)
        {
            // Until it has worked: a fault in here isn't tried again on every frame.
            _refused = aircraft;
            Renderer front, carrier;
            UnitPart part;
            if (stand == null)
            {
                if (!TryFit(aircraft, out front, out part))
                    return;
                carrier = front;
            }
            else if (!TryStand(aircraft, stand, out front, out carrier, out part))
                return;
            Keys.Check();
            var station = new Station(aircraft, me, solo, front, carrier, part, stand);
            _refused = null;
            RenderPipelineManager.beginCameraRendering += station.Began;
            RenderPipelineManager.endCameraRendering += station.Ended;
            _now = station;
            if (stand != null)
            {
                Plugin.Log.LogInfo($"{(stand.Own == null ? "Monitor" : "Pages")} bound: aircraft {station._sortie}, {stand.Name}, {(solo ? "SOLO LOOK by the pilot" : $"seat {stand.Seat}")}, {(stand.Own == null ? stand.Body + " in " : "on the glass of ")}{stand.Inside}, {(station._panel != null ? stand.LowerBody + " below it with the list of targets" : "no second monitor")}, starts on {station._state.Page}. {(station._gun == null ? "CAM has the target picture." : $"CAM opens the gun page, {(Settings.GunPicture ? $"with a picture {Settings.GunRate:0} times a second" : "without its picture")}, and the full-screen gun view has its own key.")}");
                return;
            }
            Plugin.Log.LogInfo($"Right-hand display bound: aircraft {station._sortie}, {(solo ? "SOLO TEST from the pilot's seat" : $"seat {Shape.Seat}")}, starts on {Settings.Start}, nose picture {(Settings.Nose ? "ON" : "off, on hold")}, test grid {(Settings.Grid ? "ON" : "off")}.");
            Inventory.Write(aircraft, front);
        }

        private Station(Aircraft aircraft, uint me, bool solo, Renderer front, Renderer carrier, UnitPart part, Stand? stand)
        {
            _solo = solo;
            _aircraft = aircraft;
            _sortie = aircraft.persistentID.Id;
            _me = me;
            _front = front;
            _part = part;
            _stand = stand;
            _carrier = carrier;
            _seat = stand?.Seat ?? Shape.Seat;
            _gun = stand is { Gun: true } ? new GunSight(aircraft) : null;
            _unit = stand ?? Stand.Alkyon;
            _second = Second(_unit);
            _state = stand?.Chart != null ? new DisplayState(Settings.Start == Page.Systems ? Page.Systems : Page.Flight, Page.Flight) : new DisplayState(_second && Begins(stand) == Page.Targets ? Page.Map : Begins(stand), HasStock ? Page.Stock : Page.Map);
            _glass = new Glass(front, carrier, stand);
            try
            {
                _body = stand == null || stand.Body.Length == 0 ? null : new Arm(carrier, stand.Body, stand.BodyAt);
                if (stand?.Chart != null)
                {
                    _chart = new ChartPanel(carrier, front, stand);
                    _strip = new StripPanel(carrier, front, stand);
                }
            }
            catch
            {
                _chart?.Dispose();
                _body?.Dispose();
                _glass.Dispose();
                throw;
            }
            if (!_second)
                return;
            try
            {
                _panel = TargetPanel.In(aircraft, carrier, front, _unit);
            }
            catch (Exception e) when (_chart == null)
            {
                // The first monitor goes on without it, and has the list as a page.
                Plugin.Log.LogWarning($"The second monitor couldn't be put in, so the list of targets opens from MAP: {e.Message}");
            }
        }

        /// <summary>The seat gets its second monitor. Where it's one of several screens in the same unit, it's always there.</summary>
        private static bool Second(Stand unit) => unit.Lower != null && ((unit.LowerBody.Length == 0 && unit.LowerOwn == null) || Settings.TargetMonitor);

        /// <summary>The list may be on now. On the aircraft's own glass it makes way for the game's instruments while this seat flies.</summary>
        private bool ListOn => _state.Powered && !Settings.Grid && !(_flies && _unit.LowerOwn != null);

        /// <summary>The page that this seat begins with.</summary>
        private static Page Begins(Stand? stand) => stand != null && Settings.Start == Page.Stock ? stand.Opens : Settings.Start;

        /// <summary>This player sits at a wide panel that has the flight's figures on it now, and doesn't fly.</summary>
        public static bool HasFigures => _now != null && _now._strip != null && _now._seated && _now._state.Powered && !_now._flies && !Settings.Grid;

        /// <summary>The glass is the game's own, so its picture is there to go back to.</summary>
        private bool HasStock => _stand == null || _stand.Own != null;

        /// <returns>Why this station has ended, or null while it hasn't.</returns>
        private string? Over(object? crew, Aircraft? aboard, uint me) =>
            aboard == null || !ReferenceEquals(aboard, _aircraft) ? "left the aircraft" : (crew == null) != _solo ? (_solo ? "the solo test is over" : "no longer in a crew")
            : _aircraft.persistentID.Id != _sortie ? "another sortie" : _aircraft.disabled ? "the aircraft is lost" : crew != null && (me != _me || CrewMod.SeatOf(crew, me) != _seat) ? "another seat" : _second != Second(_unit) ? "the second monitor was switched on or off" : _stand != null && !ReferenceEquals(For(_stand.Vehicle, _seat), _stand) ? "it was switched off in the settings"
            : _solo && _stand != null && !(ReferenceEquals(BackSeat.Now, _aircraft) && BackSeat.Plan!.Seat == _seat) ? "the solo look is over"
            : _front == null || _carrier == null || _part == null || _part.IsDetached() ? BrokenOff : null;

        private void Run(object? crew)
        {
            float now = Time.unscaledTime;
            // The crew system only waits for the first start. Here the engines have to be on, so stopping them clears the display too.
            if (_state.Power(_aircraft.Ignition && (crew == null || !CrewMod.Dark) && _glass.FrontOn))
            {
                Plugin.Log.LogInfo(_state.Powered ? "Display power on." : "Display power off, everything on it forgotten.");
                Turn();
                _roster = new Roster();
                _nearby = null;
                if (_state.Powered)
                    Inventory.Seat(_aircraft, _carrier);
                else
                {
                    CloseCameras();
                    Release();
                }
            }
            bool flies = crew != null && CrewMod.Flies(crew, _me);
            if (flies != _flies)
            {
                _flies = flies;
                bool changed = flies && HasStock && _state.Restore();
                if (changed)
                    Turn();
                if (flies)
                {
                    CloseCameras();
                    Release();
                }
                Plugin.Log.LogInfo(flies ? $"This seat flies now{(changed ? ", the game's own picture is back" : "")}." : "This seat no longer flies.");
            }
            // The big map covers the cockpit.
            bool inSeat = crew == null ? Screens.InCockpitView(_aircraft) : CrewMod.InOwnSeat, seated = inSeat && !DynamicMap.mapMaximized;
            _inSeat = inSeat;
            if (seated != _seated)
            {
                _seated = seated;
                Turn();
                if (_seen)
                    Plugin.Log.LogInfo(seated ? $"Back in the seat view, display on {_state.Page}." : $"{(inSeat ? "Big map open" : "Out of the seat view")}, display off.");
                _seen = true;
                // Nobody looked at the picture for as long as the display was off, which is no fault of the picture.
                if (seated)
                {
                    _failed = Feeds.None;
                    StartWaiting();
                }
            }
            if (!seated)
            {
                CloseCameras();
                Release();
                _glass.Show(false, false, false);
                _panel?.Draw(false, now, Listed, default);
                _chart?.Draw(false, now, () => null, () => default, Act.None);
                _strip?.Draw(false, now, () => default);
                return;
            }

            if (_gun != null && _gun.Look(crew, _me))
            {
                // Another gun, or none: what's on the page was about the old one.
                CloseBarrel();
                _barrelFailed = false;
                if (_state.Feed == Feeds.Gun)
                    Turn();
                Plugin.Log.LogInfo(_gun.Has ? $"Gun page is about {_gun.Name}, {(_gun.Held ? "this player's" : "which this player doesn't have")}." : $"No gun for the gun page{(GunSight.Missing is string missing ? ": this version of the game has no " + missing : "")}.");
            }
            if (now >= _nextLook)
            {
                _nextLook = now + 0.5f;
                _hasCamera = CrewMod.HasCamera(_aircraft);
            }
            if (_lead != SharedCamera.Whose.Word)
            {
                // Someone else's targets are on that camera now, so the picture gets a moment to come in.
                _lead = SharedCamera.Whose.Word;
                StartWaiting();
                _next = 0f;
            }
            Feeds allowed = Allowed(crew);
            LookAround(crew, false);
            Listen(crew, allowed);
            allowed = Allowed(crew);
            if (_state.Page == Page.Camera && _state.Feed == Feeds.None && now >= _nextTry)
            {
                // A picture that stopped is asked for again every few seconds.
                _nextTry = now + 3f;
                _failed = Feeds.None;
                StartWaiting();
                allowed = Allowed(crew);
            }
            Feeds was = _state.Feed;
            Turn turn = _state.Check(allowed, _state.Powered && MayWatch(crew));
            if (turn == CrewStations.Turn.Came)
            {
                Turn();
                StartWaiting();
                Plugin.Log.LogInfo($"CAM: there's a picture now, {_state.Feed}, view only.");
            }
            else if (turn != CrewStations.Turn.None)
            {
                // Off the glass first, then the mouse, then the message.
                Turn();
                CloseCameras();
                Release();
                StartWaiting();
                _nextTry = now + 3f;
                LocalDisplay.Losses++;
                if (_state.Page != Page.Camera)
                    Say(Notice.Lost.Text, Missing(crew));
                else if (_state.Feed != Feeds.None)
                    Say(Pages.Name(was) + " PICTURE LOST");
                Plugin.Log.LogInfo($"{was} picture lost: {Why(crew, was)}. Now on {(_state.Page != Page.Camera ? _state.Page.ToString() : _state.Feed == Feeds.None ? "CAM without one" : "the " + _state.Feed + " picture")}.");
            }
            if (_state.Page == Page.Camera && _state.Feed == Feeds.Nose && !Settings.Grid)
            {
                _nose ??= NoseCamera.Open(_aircraft, Settings.Rate);
                if (_nose == null)
                    _failed |= Feeds.Nose;
                else
                    _nose.Tick(_state.Camera);
            }
            else
                CloseNose();
            FollowGun();
            if (_state.Powered && !_flies)
                Shade();
            Draw(crew, now);
            Engrave();
            if (_panel == null)
                return;
            List<Threat> warned = Missiles.Warned(_aircraft);
            bool on = _state.Powered && !Settings.Grid;
            _chart?.Draw(on, now, () => Mapped(warned), () => Note(crew, warned), _under.What == Touch.Chart ? UnderAct(_under) : Act.None);
            _strip?.Draw(on, now, () => Figures(crew));
            _panel.Draw(ListOn, now, Listed, Threats.TryLead(warned, out Threat threat) ? Coming(_aircraft, crew, warned, threat) : default);
        }

        /// <summary>The player's own map as the page or the wide panel's own screen shows it.</summary>
        private MapView? Mapped(List<Threat> warned) =>
            _map.Read(_aircraft, _state.Map, warned, SharedCamera.OwnIds(_aircraft), CrewMod.TryGetOffer(out _, out Unit offered, out _) ? offered.persistentID.Id : 0u, Aboard.LocksFor(_aircraft, _me));

        private StripView Figures(object? crew)
        {
            FlightView flight = FlightOf(_aircraft, crew);
            ControlInputs inputs = _aircraft.GetInputs();
            return new StripView
            {
                Heading = flight.Heading, Speed = flight.Speed, Altitude = flight.Altitude,
                Load = _aircraft.gForce, Fuel = _aircraft.GetFuelLevel(), Throttle = inputs == null ? float.NaN : inputs.throttle,
            };
        }

        /// <summary>The list of targets is on, here or on the second monitor.</summary>
        private bool HasList => _state.Powered && !Settings.Grid && (_panel != null || _state.Page == Page.Targets);

        private static long Milliseconds => (long)(Time.unscaledTimeAsDouble * 1000.0);

        internal static Reading Away(float metres) => Reading.Of(UnitConverter.DistanceReading(metres));

        /// <summary>What this player's own map has now, for the list. A press goes by the map of that moment.</summary>
        private void LookAround(object? crew, bool atOnce)
        {
            float now = Time.unscaledTime;
            if (!HasList || (!atOnce && now < _nextNearby))
                return;
            _nextNearby = now + 0.15f;
            _nearby = _map.Read(_aircraft, _around, Missiles.Warned(_aircraft), SharedCamera.OwnIds(_aircraft), 0, crew == null ? Locks.None : Aboard.LocksFor(_aircraft, _me), true);
            _roster.See(_nearby, Milliseconds);
        }

        private RosterView Listed() => RosterView.Of(_roster.Told(), _nearby, SharedCamera.Own(_aircraft), _panel == null, Away);

        /// <summary>One of the list's buttons, a row, or one of its keys on the keyboard.</summary>
        private void Order(object? crew, Act act, uint contact)
        {
            LookAround(crew, true);
            (Wish wish, uint id, string say) = _roster.Press(act, contact, Milliseconds);
            if (wish == Wish.Looked)
            {
                // The map marks the same one, so it's easy to find there.
                _state.Map.Contact = id;
                Plugin.Log.LogInfo($"TGT: {(id == 0 ? "no contact" : $"contact {id}")}, {_roster.Told().Total} on the list, filter {_roster.Filter}.");
            }
            else if (wish == Wish.Lock)
            {
                _state.Map.Contact = id;
                string happened;
                (happened, say) = _map.Lock(id, _aircraft);
                Plugin.Log.LogInfo($"TGT: contact {id}, {happened}.");
            }
            else if (wish == Wish.Clear)
            {
                int gone = MapSource.Clear(_aircraft);
                Plugin.Log.LogInfo(gone < 0 ? "UNLOCK ALL: the targeting isn't ready." : $"UNLOCK ALL: {gone} let go on this seat's own list.");
                say = gone < 0 ? "CAN'T UNLOCK NOW" : gone == 0 ? "NOTHING LOCKED" : gone == 1 ? "1 TARGET UNLOCKED" : gone + " TARGETS UNLOCKED";
            }
            LookAround(crew, true);
            _next = 0f;
            _panel?.Fresh();
            if (say.Length == 0)
                return;
            if (_panel != null)
                _panel.Say(say);
            else
                Say(say);
        }

        /// <summary>Opens the list in place of the map, or the map again.</summary>
        private void OpenList(bool open, Feeds allowed)
        {
            if (_panel != null || (_state.Page == Page.Targets) == open || _state.Key(open ? Page.Targets : Page.Map, allowed) != CrewStations.Press.Changed)
                return;
            Turn();
            _nearby = null;
            Plugin.Log.LogInfo(open ? "TGT: the list is open." : $"TGT: the list is closed, back on {_state.Page}.");
        }

        /// <summary>It's on a glass that has the list on it now.</summary>
        private bool OnList(Hit hit) => hit.What == Touch.Below || (hit.What == Touch.Glass && _state.Page == Page.Targets);

        /// <summary>What this seat may watch now. The crew system says who may, and the aircraft what there is.</summary>
        private Feeds Allowed(object? crew)
        {
            _target = _symbols = null;
            _hasTarget = false;
            // The gun page's seats never have the target camera's or the nose's picture, whatever there is.
            if (_gun != null)
                return Grant.OfGun(_state.Powered, MayWatch(crew), _gun.Has);
            bool may = _state.Powered && MayWatch(crew), nose = false, target = false;
            if (may)
            {
                if (_nose != null && _nose.Lost)
                    _failed |= Feeds.Nose;
                // That one is measured for the Alkyon and nothing else.
                nose = _stand == null && Settings.Nose && (_failed & Feeds.Nose) == 0 && _hasCamera;
                if (_state.Feed == Feeds.Target && _targetPulse.Stopped(Time.unscaledTime, Time.frameCount))
                    _failed |= Feeds.Target;
                Texture picture = null!;
                Texture? symbols = null;
                // The crew system only knows the picture of someone who came aboard as crew. Alone, it's the pilot's own.
                if ((_failed & Feeds.Target) == 0 && (crew == null ? Screens.TargetPicture(_aircraft, out picture, out symbols) : CrewMod.TargetPicture(out picture, out symbols)))
                {
                    target = true;
                    _target = picture;
                    _symbols = symbols;
                }
                // One of this crew member's own only comes on the camera once CAM is open, and any takes a moment. If it doesn't come, that's found out above.
                else if ((_failed & Feeds.Target) == 0 && crew != null && SharedCamera.Due(_aircraft))
                    target = true;
            }
            _hasTarget = may && target;
            return Grant.Of(_state.Powered, may, nose, target);
        }

        private bool MayWatch(object? crew) => crew == null || CrewMod.MayWatch(crew, _me);

        /// <summary>Why there's no target picture, in a few words for the player, or nothing when it isn't clear.</summary>
        private string Missing(object? crew) =>
            _gun != null ? (_state.Powered && MayWatch(crew) ? "NO GUN ON THE AIRCRAFT" : "") : !_state.Powered || !MayWatch(crew) || !(Screens.StartedCamera(_aircraft) is TargetCam camera) ? "" : Screens.Shows(camera) == Showing.Landing ? "THE LANDING CAMERA IS ON"
            : SharedCamera.Whose.Seat >= 0 ? "" : Pages.NoTarget;

        private string Why(object? crew, Feeds feed) =>
            !_state.Powered ? "no power" : _flies ? "this seat flies" : !MayWatch(crew) ? "this seat may not watch now" : _gun != null ? "there is no gun turret on the aircraft"
            : feed != Feeds.Nose ? (crew != null ? $"{Aboard.LocksFor(_aircraft, _me).Count} targets are locked aboard, {SharedCamera.Own(_aircraft)} of them from this seat, and none is on the target camera" : "no target is on the target camera") + (feed == Feeds.None ? ", and " + Why(crew, Feeds.Nose) : "") + (crew == null ? $" ({Screens.TargetCameraNow(_aircraft)})" : "") : !Settings.Nose ? "the nose picture is switched off in the settings"
            : !CrewMod.HasCamera(_aircraft) ? "the nose camera isn't on the aircraft any more" : "no picture came in";

        private void Listen(object? crew, Feeds allowed)
        {
            bool free = _state.Powered && Keys.Free;
            if (_loan.Wanted(Keys.Down(Control.Point), free))
                Pointer.Take();
            else
                Pointer.GiveBack();
            if (free && !Settings.Grid)
            {
                for (int key = 0; key < Shape.Keys.Length; key++)
                    if (Keys.Down(key == 0 ? Control.Map : key == 1 ? Control.Camera : key == 2 ? Control.Flight : key == 3 ? Control.Systems : key == 4 ? Control.ZoomOut : Control.ZoomIn))
                        Press(crew, key, allowed);
                if (Keys.Down(Control.Radars) && (_chart != null || _state.Page == Page.Map))
                    Do(Act.Radars, allowed, true);
                if (_panel == null && Keys.Down(Control.List))
                    OpenList(_state.Page != Page.Targets, allowed);
                if (HasList)
                    foreach ((Control control, Act act) in ListKeys)
                        if (Keys.Down(control))
                            Order(crew, act, 0);
            }
            if (!Pointer.On)
            {
                if (_under.What != Touch.None)
                    _next = 0f;
                _under = _held = default;
                _aimed = false;
                Point(default, false);
                return;
            }
            Hit under = _aimed ? Aim() : default;
            if (UnderAct(under) != UnderAct(_under))
                Fresh();
            _under = under;
            Zone row = ZoneAt(under);
            Point(row, OnList(under));
            if (Settings.Grid)
            {
                // Here only the pointer itself is tried out. Nothing it touches does anything.
                _held = Input.GetMouseButton(0) ? under : default;
                return;
            }
            if (Input.GetMouseButtonDown(0))
            {
                _held = under;
                _heldZone = row;
                _heldX = under.X;
                _heldY = under.Y;
                _dragged = false;
                if (under.What == Touch.Key)
                    Press(crew, under.Key, allowed);
            }
            if ((_held.What == Touch.Glass || _held.What == Touch.Chart) && under.What == _held.What && Input.GetMouseButton(0))
                Drag(under.X, under.Y);
            if (Input.GetMouseButtonUp(0))
            {
                if (OnList(_held))
                {
                    // Let go on the same button or row that it was pressed on, or nothing happens.
                    if (_held.What == under.What && row.Act == _heldZone.Act && row.Contact == _heldZone.Contact && (row.Act != Act.None || row.Contact != 0))
                    {
                        if (row.Act == Act.Tactical)
                            OpenList(false, allowed);
                        else
                            Order(crew, row.Act, row.Contact);
                    }
                }
                else if ((_held.What == Touch.Glass || _held.What == Touch.Chart) && !_dragged)
                    Click(_held, allowed);
                _held = default;
            }
            float wheel = ViewZoom.Wheel;
            if (under.What != Touch.None)
                ViewZoom.Over();
            if (wheel != 0f && OnList(under))
                Order(crew, wheel > 0f ? Act.PageUp : Act.PageDown, 0);
            else if (wheel != 0f && under.What != Touch.None)
                Zoom(wheel > 0f, OnMap(under));
        }

        /// <summary>The list's keys, which are the specialist's in the Medusa.</summary>
        private static readonly (Control, Act)[] ListKeys = { (Control.Previous, Act.Previous), (Control.Next, Act.Next), (Control.Lock, Act.Lock), (Control.Filter, Act.NextSort) };

        /// <summary>What the list has under the pointer. While that's a row, no row moves.</summary>
        private void Point(Zone on, bool list)
        {
            if (!_roster.Point(list ? on.Act : Act.None, list ? on.Contact : 0, list && on.Contact != 0))
                return;
            _next = 0f;
            _panel?.Fresh();
        }

        private Zone ZoneAt(Hit hit)
        {
            List<Zone>? zones = hit.What == Touch.Glass ? _zones : hit.What == Touch.Below ? _panel?.Zones : hit.What == Touch.Chart ? _chart?.Zones : null;
            if (zones != null)
                foreach (Zone zone in zones)
                    if (zone.Has(hit.X, hit.Y))
                        return zone;
            return default;
        }

        /// <summary>The target picture has a moment to come in before it counts as lost.</summary>
        private void StartWaiting()
        {
            _targetPulse.Beat(Time.unscaledTime, Time.frameCount);
            _targetPictures = 0;
        }

        /// <summary>One of the six keys under the glass, by finger or by keyboard.</summary>
        private void Press(object? crew, int key, Feeds allowed)
        {
            if (key > 3)
            {
                Zoom(key == 5, _chart != null || _state.Page == Page.Map);
                return;
            }
            Page page = key == 0 ? Page.Map : key == 1 ? Page.Camera : key == 2 ? Page.Flight : Page.Systems, was = _state.Page;
            // Moved by hand, MAP first brings the map back to the aircraft. Only then does it lead to the game's own picture, which a monitor of ours doesn't have.
            // On the wide panel it never leaves its own screen.
            if (page == Page.Map && (_chart != null || (was == Page.Map && (!HasStock || !_state.Map.Follow))))
            {
                Do(Act.Recentre, allowed, true);
                return;
            }
            if (page == Page.Camera && was != Page.Camera)
            {
                _failed = Feeds.None;
                _barrelFailed = false;
                _gun?.Look(crew, _me, true);
                StartWaiting();
                allowed = Allowed(crew);
                _left = _state.Map.Told();
            }
            switch (_state.Key(page, allowed, _state.Powered && MayWatch(crew)))
            {
                case CrewStations.Press.NoFeed:
                    Say(Notice.Lost.Text, Missing(crew));
                    Plugin.Log.LogInfo($"CAM: NO FEED, {Why(crew, Feeds.None)}. Stays on {was}.");
                    break;
                case CrewStations.Press.Changed:
                    Turn();
                    _cueUntil = 0f;
                    Plugin.Log.LogInfo(was == Page.Camera && page == Page.Camera
                        ? $"CAM closed, back on {_state.Page}: {(_state.Map.Told() == _left ? "the map is as it was left" : "THE MAP IS NOT AS IT WAS LEFT")}, {_state.Map.Told(true)}."
                        : _state.Page == Page.Camera && _state.Feed == Feeds.None ? $"CAM opened from {was} without a picture: {Why(crew, Feeds.None)}." : _state.Page == Page.Camera ? $"CAM opened from {was}: {_state.Feed} picture, view only.{(_state.Feed == Feeds.Target ? " This is the locked target and says nothing about the nose picture." : "")}" : $"Page {was} to {_state.Page}.");
                    break;
            }
        }

        /// <summary>What's there is the map: the page, or the wide panel's own screen for it with the three keys below.</summary>
        private bool OnMap(Hit hit) => _chart != null ? hit.What == Touch.Chart || (hit.What == Touch.Key && (hit.Key == 0 || hit.Key > 3)) : _state.Page == Page.Map;

        /// <summary>Drawn again as soon as they can be.</summary>
        private void Fresh()
        {
            _next = 0f;
            _chart?.Fresh();
        }

        private void Click(Hit at, Feeds allowed)
        {
            (float x, float y) = (at.X, at.Y);
            if (ZoneAt(at).Act is Act act && act != Act.None)
            {
                Do(act, allowed, OnMap(at));
                return;
            }
            MapView? map = at.What == Touch.Chart ? _chart?.Shown : _state.Page == Page.Map && _shown.Turn == _turn ? _shown.Map : null;
            // What a box on the map hides can't be picked through it.
            if (map == null || y < Pages.Head || y > Pages.Height - Pages.Foot || Pages.Covered(x, y, 0f, 0f, map.Follow, map.List))
                return;
            uint contact = MapSource.At(map, x, y);
            _state.Map.Contact = contact;
            Fresh();
            if (contact == 0)
                return;
            (string happened, string say) = _map.Lock(contact, _aircraft);
            Plugin.Log.LogInfo($"Contact {contact} picked: {happened}.");
            if (say.Length > 0)
                Say(say);
        }

        /// <param name="map">It was done on the map or for it.</param>
        private void Do(Act act, Feeds allowed, bool map)
        {
            Fresh();
            if (act == Act.Radars)
            {
                _state.Map.Radars = !_state.Map.Radars;
                Plugin.Log.LogInfo($"Radar rings on this display {(_state.Map.Radars ? "on" : "off")}.");
            }
            else if (act == Act.Recentre && map)
            {
                _state.Map.Home();
                Plugin.Log.LogInfo("The map follows the aircraft again.");
            }
            else if (act == Act.Recentre)
                _state.Camera.Recentre();
            else if (act == Act.Targets)
                OpenList(true, allowed);
            else if (act == Act.NextSheet)
                _state.NextSheet(Pages.Sheets(_systems));
            else if (act != Act.None && _state.Pick(act == Act.Nose ? Feeds.Nose : Feeds.Target, allowed))
            {
                StartWaiting();
                Turn();
                Plugin.Log.LogInfo($"{_state.Feed} picture, view only.");
            }
        }

        private void Zoom(bool closer, bool map)
        {
            bool moved = map ? _state.Map.Step(closer ? -1 : 1) : _state.Page == Page.Camera && (_state.Feed == Feeds.Nose || (_state.Feed == Feeds.Gun && Settings.GunPicture)) && _state.Camera.Step(closer ? 1 : -1);
            if (moved)
                Fresh();
        }

        /// <summary>What's under the pointer comes along, on the map and in the picture. The nose window's edges stop it.</summary>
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
            _heldX = x;
            _heldY = y;
            if (OnMap(_held))
            {
                float metres = 1f / Pages.PixelsPerMetre(_state.Map.Metres);
                if (_state.Map.Follow)
                    Plugin.Log.LogInfo("Map dragged. It stands still until MAP or OWN A/C.");
                _state.Map.Follow = false;
                _state.Map.X = Mathf.Clamp(_state.Map.X - across * metres, -200000f, 200000f);
                _state.Map.Z = Mathf.Clamp(_state.Map.Z + down * metres, -200000f, 200000f);
                Fresh();
            }
            else if (_state.Page == Page.Camera && _state.Feed == Feeds.Nose && _nose != null)
            {
                float degrees = Sight.Zoomed(NoseCamera.Upright, _state.Camera.Zoom) / Pages.Height;
                (_state.Camera.Yaw, _state.Camera.Pitch) = _nose.Limit(_state.Camera.Yaw - across * degrees, _state.Camera.Pitch - down * degrees);
                _next = 0f;
            }
        }

        private Act UnderAct(Hit hit)
        {
            return hit.What == Touch.Glass || hit.What == Touch.Chart ? ZoneAt(hit).Act : Act.None;
        }

        /// <summary>Everything of this seat's that the HUD's marks shouldn't lie on. Whoever flies keeps all of them.</summary>
        private void Shade()
        {
            Transform on = _carrier.transform;
            Cover.Add(on, _stand == null ? Shape.Whole : _stand.Own ?? _stand.Page, _stand != null && _stand.Own == null ? 0.018f : 0.008f);
            if (_panel != null)
                Cover.Add(on, _unit.LowerOwn ?? _unit.Lower!, _unit.LowerOwn != null ? 0.008f : 0.018f);
            if (_unit.Chart != null)
                Cover.Add(on, _unit.Chart, 0.018f);
            if (_unit.Strip != null)
                Cover.Add(on, _unit.Strip, 0.004f);
            if (_stand == null)
                Cover.Add(on, Shape.Row, 0.004f);
            else if (_stand.Own == null)
                foreach (Face key in _stand.Keys)
                    Cover.Add(on, key, 0.004f);
        }

        private Hit Aim()
        {
            (float x, float y, float z) = Sight.Through(Input.mousePosition.x, Input.mousePosition.y, Screen.width, Screen.height, _upright);
            Vector3 from = _eye.MultiplyPoint3x4(Vector3.zero), along = _eye.MultiplyVector(new Vector3(x, y, z));
            // On a post of its own the list stands before the aircraft's screen and can hide some of it, so it's asked first.
            bool before = _panel != null && _unit.Shell.Length > 0;
            Hit hit = before ? _unit.MeetLower((from.x, from.y, from.z), (along.x, along.y, along.z)) : default;
            if (hit.What == Touch.None)
                hit = _stand == null ? Shape.Meet(from.x, from.y, from.z, along.x, along.y, along.z) : _stand.Meet((from.x, from.y, from.z), (along.x, along.y, along.z));
            if (hit.What == Touch.None && _panel != null && !before)
                hit = _unit.MeetLower((from.x, from.y, from.z), (along.x, along.y, along.z));
            return hit.What == Touch.None && _chart != null ? _unit.MeetChart((from.x, from.y, from.z), (along.x, along.y, along.z)) : hit;
        }

        /// <summary>The display shows something else from now on. It's black until that is there.</summary>
        private void Turn()
        {
            _turn++;
            _next = 0f;
            _zones = new List<Zone>();
            // A click or drag that began on what's gone mustn't go on in what comes.
            if (_held.What == Touch.Glass)
                _held = default;
            _glass.Black();
        }

        /// <summary>The game has its mouse back now, and keeps it until the pointing key is let go and pressed again.</summary>
        private void Release()
        {
            _loan.End();
            Pointer.GiveBack();
            _under = _held = default;
            _aimed = false;
            Point(default, false);
        }

        /// <summary>For <see cref="LocalDisplay"/>: what is on the glass, not what was asked for.</summary>
        private int Shows() =>
            !_seated ? 1 : Settings.Grid || !_state.Powered || _state.Page != Page.Camera || (_state.Feed == Feeds.Gun && !Settings.GunPicture) ? 2
            : _shown.Turn != _turn || !_shown.Live ? 3 : _state.Feed == Feeds.Nose ? 4 : _state.Feed == Feeds.Gun ? 6 : 5;

        private void Say(string text, string hint = "")
        {
            _cue = text;
            _cueHint = hint;
            _cueUntil = Time.unscaledTime + 2f;
            Fresh();
        }

        /// <summary>What goes on the bottom line: first what the player just did, then a missile on its way, then a target someone sends.</summary>
        private Notice Note(object? crew, List<Threat> warned)
        {
            bool said = Time.unscaledTime < _cueUntil, coming = Threats.TryLead(warned, out Threat threat);
            // On a monitor of ours a missile comes before anything else, as on the specialist's pages.
            if (said && !(coming && _stand != null))
                return _cue == Notice.Lost.Text ? Notice.LostBecause(_cueHint) : new Notice(_cue, _cueHint);
            if (coming)
            {
                Notice missile = Coming(_aircraft, crew, warned, threat);
                return said ? new Notice(missile.Text, _cue, threat: true) : missile;
            }
            return crew != null && CrewMod.TryGetOffer(out uint from, out Unit unit, out int count)
                ? new Notice($"{CrewMod.Seat(crew, _aircraft, from)} SENDS {Letters.Plain(unit.unitName, "A TARGET", 30)}{(count > 1 ? $" (+{count - 1})" : "")}", "SELECT KEY LOCKS IT") : default;
        }

        internal static Notice Coming(Aircraft aircraft, object? crew, List<Threat> warned, Threat threat) =>
            new Notice("MISSILE" + Missiles.Far(threat) + (warned.Count > 1 ? $" (+{warned.Count - 1})" : ""), Letters.Plain(Missiles.Hint(threat, aircraft, crew), "", 60), threat: true);

        /// <summary>
        /// Tells the others aboard what's on here, so that they see the same when they look across. Also while this player looks
        /// elsewhere, because the display stays where it is.
        /// </summary>
        private void Share(object? crew)
        {
            float now = Time.unscaledTime;
            if (crew == null || !SeatLink.On || (now < _nextShare && _shared == _turn))
                return;
            _nextShare = now + 0.1f;
            _shared = _turn;
            // The test grid is only for whoever tests it.
            Page page = Settings.Grid ? Page.Stock : _state.Page;
            // CAM without a picture is told as the target's with nothing in it, which older versions can read as well.
            Feeds feed = page != Page.Camera ? Feeds.None : _state.Feed == Feeds.None ? Feeds.Target : _state.Feed;
            if (_stand is { Shared: false })
            {
                // Nobody else can see what's on it, only that it's there.
                SeatLink.Share(_sortie, _seat, new SeatState { Other = true, Powered = _state.Powered, Page = Page.Map }.Told());
                return;
            }
            var told = new SeatState
            {
                Powered = _state.Powered, Page = page, Feed = feed, Pilots = _state.Feed == Feeds.Target && SharedCamera.Whose.Seat == 0, Watched = _state.Feed == Feeds.Target ? SharedCamera.Watched(_aircraft) : 0u, Refused = Refused(),
                Map = _state.Map, Sheet = _state.Sheet, Locked = SharedCamera.OwnIds(_aircraft), Offered = CrewMod.TryGetOffer(out _, out Unit offered, out _) ? offered.persistentID.Id : 0u,
                Beside = _panel != null && page != Page.Targets, List = _panel != null || page == Page.Targets ? _roster.Told() : new ListState(),
                Under = _under.What == Touch.Key ? _under.Key : -1, Down = _held.What == Touch.Key ? _held.Key : -1, Act = UnderAct(_under),
                Note = page == Page.Stock && (Settings.Grid || now >= _cueUntil) ? default : Note(crew, Missiles.Warned(_aircraft)),
            };
            if (_stand != null)
                (told.Other, told.Mouse, told.Powered) = (true, Pointer.On, _state.Powered && !Settings.Grid);
            SeatLink.Share(_sortie, _seat, told.Told());
        }

        private void Draw(object? crew, float now)
        {
            if (TestSurface.News() is string news)
                Plugin.Log.LogInfo(news);
            if (_artist.TryFetch(out byte[] pixels, out List<Zone> zones))
            {
                if (_drawing.Turn == _turn)
                {
                    _glass.Take(pixels);
                    _zones = zones;
                    _shown = _drawing;
                    _compose = true;
                }
                else
                    _next = 0f;
            }
            bool stock = _state.Page == Page.Stock && !Settings.Grid, said = now < _cueUntil, cue = stock && _state.Powered && said;
            bool live = _state.Feed == Feeds.Nose ? _nose != null && _nose.Drawn > 0 : _state.Feed == Feeds.Gun ? _barrel != null && _barrel.Drawn > 0 : _state.Feed == Feeds.Target && _target != null && _targetPictures > 0;
            if (_shown.Turn == _turn && _shown.Live != live)
                _next = 0f;
            if (_state.Powered && (!stock || cue) && !_artist.Busy && now >= _next)
                Start(crew, now, live);
            if (_shown.Turn == _turn)
                Compose(now, live);
            _glass.Match();
            // Keys that are part of the glass only cover the game's own picture while the mouse is out.
            _glass.Show(_state.Powered && !stock, cue && _shown.Turn == _turn && _shown.Line, _stand?.Own == null || (_state.Powered && (!stock || Pointer.On)));
        }

        /// <summary>Gathers what a page needs here, and leaves the drawing to the other thread.</summary>
        private void Start(object? crew, float now, bool live)
        {
            List<Threat> warned = Missiles.Warned(_aircraft);
            bool plain = _state.Page == Page.Stock && now >= _cueUntil;
            // The game's own picture only gets a strip along the bottom, and only for what the player did.
            Notice note = plain ? default : Note(crew, warned);
            Feeds allowed = _state.Page == Page.Camera ? Allowed(crew) : Feeds.None;
            _drawing = new Drawing { Turn = _turn, Page = _state.Page, Live = live, Line = note.Any };
            Act under = _under.What == Touch.Glass ? UnderAct(_under) : Act.None;
            if (Settings.Grid)
            {
                _next = now + 1f;
                Paint((p, zones) =>
                {
                    if (TestSurface.Now is Surface theirs)
                        Buffer.BlockCopy(theirs.PagePixels, 0, p.Pixels, 0, p.Pixels.Length);
                    else
                        Pages.Grid(p);
                });
                return;
            }
            switch (_state.Page)
            {
                case Page.Map:
                    _next = now + 0.1f;
                    MapView? map = _drawing.Map = Mapped(warned);
                    if (map == null)
                        Paint((p, zones) => Pages.Nothing(p, Page.Map, "NO MAP OF YOUR SIDE", note));
                    else
                    {
                        map.List = _panel == null;
                        Paint((p, zones) => Pages.Map(p, map, note, zones, under));
                    }
                    break;
                case Page.Targets:
                    _next = now + 0.1f;
                    if (_nearby == null)
                        LookAround(crew, true);
                    RosterView list = Listed();
                    // It has no place for the seat's name, so it isn't written there.
                    _artist.Start((p, zones) => RosterPage.Draw(p, list, note, zones));
                    break;
                case Page.Camera when _state.Feed == Feeds.None:
                    _next = now + 0.25f;
                    bool gunner = _gun != null;
                    string missing = Missing(crew);
                    Paint((p, zones) => Pages.Waiting(p, gunner, missing, note, zones));
                    break;
                case Page.Camera when _state.Feed == Feeds.Gun:
                    _next = now + 0.1f;
                    GunView gun = _gun!.Read(Settings.GunPicture, live, _state.Camera.Zoom);
                    Paint((p, zones) => Pages.Gun(p, gun, note));
                    break;
                case Page.Camera:
                    _next = now + 0.25f;
                    var camera = new CameraView
                    {
                        Feed = _state.Feed, Allowed = allowed, Zoom = _state.Camera.Zoom, Yaw = _state.Camera.Yaw, Pitch = _state.Camera.Pitch, Live = live, Whose = crew == null ? "" : _lead,
                        Bar = _state.Feed == Feeds.Target && _target != null ? TargetRoom(_target).x : 0f,
                    };
                    Paint((p, zones) => Pages.Camera(p, camera, note, zones, under));
                    break;
                case Page.Flight:
                    _next = now + 0.05f;
                    FlightView flight = FlightOf(_aircraft, crew);
                    Paint((p, zones) => Pages.Flight(p, flight, note));
                    break;
                case Page.Systems:
                    _next = now + 0.5f;
                    List<SystemRow>? rows = crew == null ? null : CrewMod.Systems(crew, _aircraft);
                    if (rows == null)
                        Paint((p, zones) => Pages.Nothing(p, Page.Systems, "NO CREW ABOARD", note));
                    else
                    {
                        _systems = rows.Count;
                        int sheet = _state.Sheet;
                        Paint((p, zones) => Pages.Systems(p, rows, sheet, note, zones, under));
                    }
                    break;
                default:
                    _next = now + 0.25f;
                    Paint((p, zones) => Pages.Cue(p, note));
                    break;
            }
        }

        /// <summary>On the other thread. A monitor of ours has the name of its own seat at the top.</summary>
        private void Paint(Action<Painter, List<Zone>> draw)
        {
            string title = _stand?.Title ?? "";
            _artist.Start(title.Length == 0 || Settings.Grid ? draw : (p, zones) =>
            {
                draw(p, zones);
                Pages.Whose(p, title);
            });
        }

        internal static FlightView FlightOf(Aircraft aircraft, object? crew)
        {
            Transform hull = aircraft.transform;
            Vector3 nose = hull.forward;
            Attitude lies = Attitude.Of(nose.x, nose.y, nose.z, hull.right.y, hull.up.y);
            return new FlightView
            {
                Pitch = lies.Pitch, Roll = lies.Roll, Heading = lies.Heading, Pilot = crew == null ? "YOU" : CrewMod.FlownBy(crew, aircraft),
                Speed = Reading.Of(UnitConverter.SpeedReading(aircraft.speed)), Altitude = Reading.Of(UnitConverter.AltitudeReading(aircraft.GlobalPosition().y)),
            };
        }

        /// <summary>The page and what's under it, whenever either is new.</summary>
        private void Compose(float now, bool live)
        {
            if (_shown.Page == Page.Camera && live && _state.Feed == Feeds.Nose)
            {
                if (!_compose && !_nose!.Fresh)
                    return;
                _nose!.Used();
                _glass.Compose(_nose.Picture, Vector2.one, Vector2.zero, null);
            }
            else if (_shown.Page == Page.Camera && live && _state.Feed == Feeds.Gun)
            {
                if (!_compose && !_barrel!.Fresh)
                    return;
                _barrel!.Used();
                Compose(_glass, new Rect(Pages.GunPicture.X, Pages.GunPicture.Y, Pages.GunPicture.Wide, Pages.GunPicture.High), _barrel.Picture, null);
            }
            else if (_shown.Page == Page.Camera && live && _target != null)
            {
                if (!_compose && now < _nextCompose)
                    return;
                _nextCompose = now + 1f / 30f;
                Compose(_glass, null, _target, _symbols);
            }
            else if (_compose)
                Compose(_glass, _shown.Map, null, null);
            _compose = false;
        }

        /// <summary>A drawn page with what belongs under it: a target picture, the ground of a map, or nothing.</summary>
        internal static void Compose(Glass glass, MapView? map, Texture? target, Texture? symbols)
        {
            if (target == null)
            {
                glass.Compose(null, Vector2.one, Vector2.zero, map == null ? (Action?)null : () => MapSource.Ground(map));
                return;
            }
            Compose(glass, TargetRoom(target), target, symbols);
        }

        /// <summary>A picture in its own place on the page, which covers the rest.</summary>
        private static void Compose(Glass glass, Rect room, Texture picture, Texture? symbols) =>
            glass.Compose(picture, new Vector2(Pages.Width / room.width, Pages.Height / room.height), new Vector2(-room.x / room.width, -(Pages.Height - room.yMax) / room.height),
                symbols == null ? (Action?)null : () => Glass.Draw(room, symbols, new Rect(0f, 0f, 1f, 1f), Color.white));

        /// <summary>Between the header and the bottom line, in the picture's own shape.</summary>
        internal static Rect TargetRoom(Texture picture)
        {
            const float high = Pages.Height - Pages.Head - Pages.Foot;
            float wide = Mathf.Min(Pages.Width, high * picture.width / picture.height);
            return new Rect((Pages.Width - wide) / 2f, Pages.Head, wide, high);
        }

        /// <summary>CAM says beforehand that it has nothing, and also when it was pressed for nothing.</summary>
        private bool Refused() => (_gun != null ? !_gun.Has : (!Settings.Nose || !_hasCamera) && !_hasTarget) || (Time.unscaledTime < _cueUntil && _cue == Notice.Lost.Text);

        /// <summary>The lettering on the keys, when something about it changes.</summary>
        private void Engrave()
        {
            if (_engraver.TryFetch(out byte[] pixels, out _))
                _glass.TakeKeys(pixels);
            bool refused = Refused();
            bool? follows = _chart == null ? (bool?)null : _state.Map.Follow;
            var wanted = (_state.Page, _state.Powered, refused, _under.What == Touch.Key ? _under.Key : -1, _held.What == Touch.Key ? _held.Key : -1, follows);
            if (_engraver.Busy || wanted.Equals(_engraved))
                return;
            _engraved = wanted;
            (Page page, bool powered, bool _, int under, int down, bool? _) = wanted;
            bool grid = Settings.Grid && powered, stand = _stand != null;
            _engraver.Start((p, zones) =>
            {
                if (grid && TestSurface.Now is Surface theirs)
                    Buffer.BlockCopy(theirs.CapPixels, 0, p.Pixels, 0, p.Pixels.Length);
                else
                    KeyCaps.Draw(p, page, powered, refused, under, down, stand, follows);
            });
        }

        /// <summary>
        /// The gun page's part of each frame: some more of the map of the gun's limits, and the small camera at its barrel while
        /// its picture is up. Without the camera the page goes on.
        /// </summary>
        private void FollowGun()
        {
            if (_gun == null || _state.Feed != Feeds.Gun || Settings.Grid)
            {
                CloseBarrel();
                return;
            }
            _gun.Measure();
            if (!Settings.GunPicture)
            {
                CloseBarrel();
                return;
            }
            if (_barrel != null && _barrel.Lost)
            {
                // Off the glass at once, so that it can't stand still there.
                Turn();
                CloseBarrel();
                _barrelFailed = true;
                LocalDisplay.Losses++;
                Plugin.Log.LogInfo("Gun picture lost. The rest of the page goes on; CAM twice tries again.");
            }
            if (_barrel == null && !_barrelFailed)
            {
                _barrel = GunCamera.Open(_gun, _aircraft, Settings.GunRate);
                _barrelFailed = _barrel == null;
            }
            _barrel?.Tick(_state.Camera.Zoom);
        }

        private void CloseCameras()
        {
            CloseNose();
            CloseBarrel();
        }

        private void CloseBarrel()
        {
            if (_barrel == null)
                return;
            Plugin.Log.LogInfo($"Gun picture off: {_barrel.Told()}.");
            _barrel.Dispose();
            _barrel = null;
        }

        private void CloseNose()
        {
            if (_nose == null)
                return;
            Plugin.Log.LogInfo($"Nose picture off: {_nose.Told()}.");
            _nose.Dispose();
            _nose = null;
        }

        /// <summary>Everything has its place for this frame now, so this is what the player will click on in the next.</summary>
        private void Began(ScriptableRenderContext context, Camera camera)
        {
            if (_barrel != null || _nose != null)
                Part.Seat.Run(() =>
                {
                    _barrel?.Began(camera);
                    _nose?.Began(camera);
                });
            if (!Pointer.On && _stand?.Room == null)
                return;
            Part.Seat.Run(() =>
            {
                CameraStateManager view = SceneSingleton<CameraStateManager>.i;
                if (view == null || _front == null || _carrier == null || (camera != view.mainCamera && camera != view.cockpitCamRender))
                    return;
                HoldHead(view, camera);
                if (!Pointer.On)
                    return;
                Camera inside = view.cockpitCamRender;
                _eye = _carrier.transform.worldToLocalMatrix * inside.cameraToWorldMatrix;
                _upright = inside.fieldOfView;
                _aimed = true;
            });
        }

        /// <summary>Where the head could go into the monitor, it stays short of it.</summary>
        private void HoldHead(CameraStateManager view, Camera camera)
        {
            if (_inSeat && _stand?.Room is Room room && camera == view.mainCamera)
                Heads.Stay(_aircraft, view.transform, room, ref _stayed);
        }

        private void Ended(ScriptableRenderContext context, Camera camera)
        {
            if (_nose != null && _nose.Ended(camera))
                LocalDisplay.NosePictures++;
            _barrel?.Ended(camera);
            if (_state.Feed != Feeds.Target || _target == null || camera.targetTexture != _target)
                return;
            _targetPictures++;
            _targetPulse.Beat(Time.unscaledTime, Time.frameCount);
        }
    }
}
