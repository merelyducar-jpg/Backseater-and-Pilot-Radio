using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using Rewired;
using UnityEngine;

namespace CrewCore
{
    /// <summary>
    /// This player's own part: into the seat the host says they have, their weapon keys, their trigger, and the stick when it's
    /// theirs. What they do goes to the PC that flies the aircraft, and nothing is fired here.
    /// </summary>
    internal static class CrewClient
    {
        private const float HandsEvery = 0.05f;

        private static ConfigEntry<KeyCode> _window = null!, _seatKey = null!, _view = null!, _yes = null!, _no = null!;
        private static byte _turn;
        private static float _nextHands, _said;
        private static string _lastSaid = "";
        private static byte _kind;
        private static readonly Requests Wants = new Requests();
        private static string _asked = "";
        private static float _askedAt;
        private static StickReader? _stick;
        private static bool _flew;

        public static void Bind(ConfigFile config)
        {
            _window = config.Bind("Crew keys", "Window", KeyCode.F5, "Opens the crew window, and closes it: who sits where, who runs what, and which aircraft to join.");
            _seatKey = config.Bind("Crew keys", "NextSeat", KeyCode.F6, "As crew: to the next free seat. As the pilot: takes the stick back from whoever has it.");
            _view = config.Bind("Crew keys", "GunView", KeyCode.K, "As crew: looks along the gun you have picked, or out of the target camera, and back into the seat.");
            _yes = config.Bind("Crew keys", "Yes", KeyCode.Home, "As the pilot: yes to whoever asks for something, the oldest first. If they want several things, they get all of them. Without an aircraft: yes to a pilot who invites you.");
            _no = config.Bind("Crew keys", "No", KeyCode.End, "No to them.");
        }

        public static string WindowKey => _window.Value.ToString();
        public static string YesKey => _yes.Value.ToString();
        public static string NoKey => _no.Value.ToString();

        private static uint _invitedTo;
        private static float _invitedAt;

        /// <summary>This player's yes or no to the pilot who has invited them. By key, or by a click.</summary>
        public static void Answer(uint aircraft, bool yes) => CrewNet.Ask(aircraft, yes ? Wish.Join : Wish.Uninvite);

        /// <summary>A line of text on this PC only. The same one isn't repeated right away.</summary>
        public static void Say(string text)
        {
            if (text.Length == 0 || (text == _lastSaid && Time.unscaledTime - _said < 2f))
                return;
            (_lastSaid, _said) = (text, Time.unscaledTime);
            BoardWindow.Note(text);
            GameplayUI ui = SceneSingleton<GameplayUI>.i;
            if (ui != null)
                ui.GameMessage(text, 3f);
            Mod.Log.LogInfo("Told the player: " + text + ".");
        }

        /// <summary>No menu, chat or map wants the keyboard now.</summary>
        private static bool Free => Application.isFocused && !Typing.On && !GameplayUI.GameIsPaused;

        public static void Tick()
        {
            Crew? crew = CrewNet.Mine;
            uint me = Game.MyId;
            int seat = crew == null ? -1 : crew.SeatOf(me);
            Aircraft? aircraft = seat <= 0 ? null : Game.Find(crew!.Aircraft);
            // Somebody who has taken an aircraft of their own meanwhile is out at once, before the host says so.
            if (aircraft == null || aircraft.disabled || aircraft.HasEjected() || Game.Own != null)
            {
                if (SeatView.Aircraft != null || SeatView.Seat >= 0)
                    SeatView.Leave(seat > 0 ? "the aircraft is gone" : "not in that crew any more");
            }
            else if (!SeatView.In(aircraft, seat))
            {
                // Nothing of the last aircraft comes along: not its stick, and not which countermeasure was picked there.
                _stick = null;
                if (SeatView.Aircraft != aircraft)
                    Mod.Try("The countermeasure that's picked", () => _kind = aircraft.countermeasureManager.activeIndex ?? 0);
                SeatView.Sit(aircraft, seat);
            }
            else
                Mod.Try("Staying in the seat", SeatView.Stay);
            uint invited = CrewNet.MyInvite?.Aircraft ?? 0;
            if (invited != _invitedTo)
                (_invitedTo, _invitedAt) = (invited, Time.unscaledTime);
            Wants.Look(crew != null && seat == 0 ? crew.Wanted : Nothing, Time.unscaledTime);
            // Each by itself, so a fault in one doesn't take the trigger, the stick or the way out with it.
            if (Free)
                Mod.Try("The crew's keys", () => Press(crew, seat));
            if (SeatView.Aircraft is Aircraft here && crew != null)
                Mod.Try("The crew member's hands", () => Work(crew, here, me));
            else if (crew != null && seat == 0 && Game.Own is Aircraft own)
            {
                if (CombatTargets(own) is List<Unit> locked)
                    CrewNet.SendTargets(crew.Aircraft, locked);
                if (crew.Members.Any())
                    Strain.Tell(crew);
            }
            Tell(crew, seat);
            bool flies = seat > 0 && crew!.Runs(me, Job.Flight);
            if (flies != _flew)
                Say(flies ? "YOU HAVE THE CONTROLS" : seat > 0 ? "THE PILOT HAS THE CONTROLS" : "");
            _flew = flies;
        }

        private static List<Unit>? CombatTargets(Aircraft own)
        {
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            return hud != null && hud.aircraft == own ? hud.GetTargetList() : null;
        }

        private static void Press(Crew? crew, int seat)
        {
            if (Input.GetKeyDown(_window.Value))
                BoardWindow.Toggle();
            if (crew == null)
            {
                bool come = Input.GetKeyDown(_yes.Value);
                if (_invitedTo != 0 && Time.unscaledTime - _invitedAt > Requests.Read && (come || Input.GetKeyDown(_no.Value)))
                    Answer(_invitedTo, come);
                return;
            }
            if (seat == 0)
            {
                bool yes = Input.GetKeyDown(_yes.Value), no = Input.GetKeyDown(_no.Value);
                // A question that has only just come up isn't the one they're answering.
                if ((yes || no) && crew.Waiting.Count > 0)
                {
                    if (_asked == Question(crew, seat) && Time.unscaledTime - _askedAt > Requests.Read)
                        CrewNet.Ask(crew.Aircraft, yes ? Wish.Let : Wish.Refuse, crew.Waiting[0]);
                }
                else if (yes || no)
                    Answer(crew, yes);
                if (Input.GetKeyDown(_seatKey.Value) && crew.HolderOf(Job.Flight) > 0)
                    CrewNet.Ask(crew.Aircraft, Wish.Give, 0, 0, Job.Flight);
            }
            else if (seat > 0 && Game.Find(crew.Aircraft) is Aircraft aircraft)
            {
                if (Input.GetKeyDown(_seatKey.Value))
                {
                    string vehicle = Game.Vehicle(aircraft);
                    int next = Enumerable.Range(1, crew.Seats.Length - 1).Select(on => (seat - 1 + on) % (crew.Seats.Length - 1) + 1).FirstOrDefault(one => one != seat && crew.Seats[one] == 0 && Game.Open(vehicle, one));
                    if (next > 0)
                        CrewNet.Ask(crew.Aircraft, Wish.Move, 0, (byte)next);
                    else
                        Say("NO OTHER SEAT IS FREE");
                }
                if (ReInput.isReady && GameManager.playerInput != null && GameManager.playerInput.GetButtonDown("Eject"))
                    CrewNet.Ask(crew.Aircraft, Wish.Leave);
                if (Input.GetKeyDown(_view.Value) && SeatView.InCockpit && !DynamicMap.mapMaximized)
                    SeatView.Toggle();
            }
        }

        private static readonly List<(byte, byte)> Nothing = new List<(byte, byte)>();

        /// <summary>The pilot's yes or no to everything that the one who has waited longest wants. By key, or in the crew window.</summary>
        public static void Answer(Crew crew, bool yes)
        {
            byte seat = Wants.Seat;
            foreach (byte job in Wants.Answer(Time.unscaledTime))
                CrewNet.Ask(crew.Aircraft, yes ? Wish.Give : Wish.Keep, 0, seat, job);
        }

        /// <summary>Whose jobs the pilot is asked for now, and which, in words. Nothing when nobody wants any.</summary>
        public static (byte Seat, string Jobs) Asking(Aircraft aircraft, int most = 4) =>
            Wants.Jobs.Count == 0 ? ((byte)0, "") : (Wants.Seat, Requests.Words(Wants.Jobs.ConvertAll(job => JobName(aircraft, job)), most));

        /// <summary>What the pilot is asked now: a player who wants aboard, or a seat and the jobs it wants.</summary>
        private static string Question(Crew? crew, int seat) =>
            crew == null || seat != 0 ? "" : crew.Waiting.Count > 0 ? "player " + crew.Waiting[0] : Wants.Jobs.Count > 0 ? $"seat {Wants.Seat}: {string.Join(" ", Wants.Jobs)} " : "";

        /// <summary>One line for the pilot when somebody asks for something new.</summary>
        private static void Tell(Crew? crew, int seat)
        {
            string asks = Question(crew, seat), had = _asked;
            if (asks == had)
                return;
            (_asked, _askedAt) = (asks, Time.unscaledTime);
            if (asks.Length == 0 || crew == null || !(Game.Find(crew.Aircraft) is Aircraft aircraft))
                return;
            // Less of the same question than before is nothing to tell them again.
            if (crew.Waiting.Count == 0 && had.StartsWith($"seat {Wants.Seat}:", StringComparison.Ordinal) && Wants.Jobs.TrueForAll(job => had.Contains($" {job} ")))
                return;
            Say(crew.Waiting.Count > 0 ? $"{CrewStations.Letters.Plain(Game.NameOf(crew.Waiting[0]), "SOMEBODY", 24)} wants to come aboard. {_yes.Value}: yes, {_no.Value}: no"
                : $"{Game.SeatName(aircraft, Wants.Seat)} asks for {Asking(aircraft).Jobs}. {_yes.Value}: yes{(Wants.Jobs.Count > 1 ? " to all" : "")}, {_no.Value}: no");
        }

        public static string JobName(Aircraft aircraft, byte job) => Game.JobsOf(aircraft).Where(one => one.Id == job).Select(one => one.Name).FirstOrDefault() ?? "SOMETHING";

        private static bool Pressed(string action) => ReInput.isReady && GameManager.playerInput is Player input && input.GetButton(action);

        private static bool Tapped(string action) => ReInput.isReady && GameManager.playerInput is Player input && input.GetButtonTimedPressUp(action, 0f, PlayerSettings.pressDelay);

        private static void Work(Crew crew, Aircraft aircraft, uint me)
        {
            List<WeaponStation> own = aircraft.weaponStations.FindAll(station => station != null && station.Weapons.Count > 0 && crew.Runs(me, Game.JobOf(station)));
            if (SeatView.Station == null || !own.Contains(SeatView.Station))
                SeatView.Show(own.Find(station => station.HasTurret()) ?? (own.Count > 0 ? own[0] : null));
            // Nor while the radio waits for a new talk key: a trigger pressed for that isn't a shot.
            bool free = GameManager.flightControlsEnabled && !BoardWindow.Open && !Typing.On;
            if (free && own.Count > 1 && !RadialMenuMain.IsInUse())
            {
                int by = Tapped("Next Weapon") ? 1 : Tapped("Previous Weapon") ? -1 : 0;
                if (by != 0)
                    SeatView.Show(own[(own.IndexOf(SeatView.Station!) + by + own.Count) % own.Count]);
            }
            Mod.Try("The pilot's weapon on the HUD", SeatView.Follow);
            bool flares = crew.Runs(me, Job.Flares);
            bool next = free && flares && GameManager.playerInput.GetButtonDown("Next Countermeasure");
            Mod.Try("The countermeasures on the HUD", () => SeatHud.Countermeasures(aircraft, flares, ref _kind, next));
            if (free && crew.Runs(me, Job.Radar) && GameManager.playerInput.GetButtonDown("Radar"))
                CrewNet.Ask(crew.Aircraft, Wish.Switch, 0, 0, Job.Radar);
            SeatView.Targets.RemoveAll(unit => unit == null || unit.disabled);
            CrewNet.SendTargets(crew.Aircraft, SeatView.Targets);
            // The game gives the target camera the pilot's list when it starts. While nobody else's targets are on it, it has this seat's.
            if (!CrewStations.SharedCamera.On && CrewStations.Screens.StartedCamera(aircraft) is TargetCam camera)
                CrewStations.Screens.SetTargets(camera, SeatView.Targets, null);

            CameraStateManager view = SceneSingleton<CameraStateManager>.i;
            Vector3 way = view != null && view.mainCamera != null && SeatView.InCockpit ? view.mainCamera.transform.forward : aircraft.transform.forward;
            Unit? first = SeatView.Targets.Count > 0 ? SeatView.Targets[0] : null;
            // The turret moves at once here too, so it doesn't wait for the way there and back.
            if (SeatView.Station is WeaponStation station && station.HasTurret() && !aircraft.LocalSim)
                Mod.Try("The turret here", () => CrewArms.Aim(aircraft, station, first, way, false));
            if (Time.unscaledTime < _nextHands)
                return;
            _nextHands = Time.unscaledTime + HandsEvery;
            Vector3 seen = aircraft.transform.InverseTransformDirection(way);
            var hands = new Hands
            {
                Turn = ++_turn, Station = SeatView.Station == null ? Hands.NoStation : SeatView.Station.Number, Kind = _kind,
                Fire = free && SeatView.Station != null && Pressed("Fire"), Flares = free && flares && Pressed("Countermeasures"),
                X = seen.x, Y = seen.y, Z = seen.z,
            };
            if (crew.Runs(me, Job.Flight))
            {
                _stick ??= new StickReader(aircraft);
                _stick.Fill(aircraft, ref hands, free);
            }
            else
                _stick = null;
            CrewNet.Send(crew.Aircraft, hands);
        }

        public static void FixedTick()
        {
            if (_stick != null && SeatView.Aircraft is Aircraft aircraft)
                _stick.Read(aircraft);
        }
    }

    /// <summary>
    /// This player's stick, pedals and throttle, for an aircraft that another PC flies. The game's own code for a pilot's controls
    /// reads them, into inputs of our own, so every setting for curves, virtual joystick and throttle counts as it does for the pilot.
    /// </summary>
    internal sealed class StickReader
    {
        private static readonly MethodInfo Axes = AccessTools.Method(typeof(PilotPlayerState), "PlayerAxisControls"), Throttle = AccessTools.Method(typeof(PilotPlayerState), "PlayerThrottleAxis1Controls");
        private static readonly FieldInfo Inputs = AccessTools.Field(typeof(PilotBaseState), "controlInputs"), Rewired = AccessTools.Field(typeof(PilotPlayerState), "player"),
            Blackout = AccessTools.Field(typeof(PilotPlayerState), "gloc"), Lever = AccessTools.Field(typeof(PilotPlayerState), "simulatedThrottle"), Axis = AccessTools.Field(typeof(PilotPlayerState), "simulatedCustomAxis1");

        /// <summary>On the pilot's PC, while somebody else flies: the pilot's own throttle where theirs is.</summary>
        public static void Follow(Aircraft aircraft, Hands stick)
        {
            if (!aircraft.TryGetPilotPlayerState(out PilotPlayerState pilot) || pilot == null)
                return;
            Lever?.SetValue(pilot, stick.Throttle);
            Axis?.SetValue(pilot, stick.Axis);
        }

        private readonly PilotPlayerState _state = new PilotPlayerState();
        private readonly ControlInputs _own = new ControlInputs();
        private readonly Aircraft _of;
        private bool _failed;

        public StickReader(Aircraft aircraft)
        {
            _of = aircraft;
            try
            {
                ControlInputs now = aircraft.GetInputs();
                _own.throttle = now.throttle;
                _own.customAxis1 = now.customAxis1;
                _state.Initialize(aircraft.pilots[0]);
                Inputs.SetValue(_state, _own);
                Rewired.SetValue(_state, GameManager.playerInput);
                // The game asks it whether the pilot is awake.
                Blackout.SetValue(_state, UnityEngine.Object.FindFirstObjectByType<GLOC>(FindObjectsInactive.Include));
                // Where they are now, or the engines would go to idle in the moment somebody takes the stick.
                Lever.SetValue(_state, now.throttle);
                Axis.SetValue(_state, now.customAxis1);
            }
            catch (Exception e) { Fail(e); }
        }

        public void Read(Aircraft aircraft)
        {
            if (_failed || !ReferenceEquals(aircraft, _of) || !GameManager.flightControlsEnabled)
                return;
            try
            {
                Axes.Invoke(_state, null);
                Throttle.Invoke(_state, null);
            }
            catch (Exception e) { Fail(e); }
        }

        private void Fail(Exception e)
        {
            _failed = true;
            string missing = string.Join(", ", AccessTools.GetDeclaredFields(typeof(PilotPlayerState)).Concat(AccessTools.GetDeclaredFields(typeof(PilotBaseState))).Where(field => !field.IsStatic && !field.FieldType.IsValueType && field.GetValue(_state) == null).Select(field => field.Name));
            Mod.Log.LogWarning($"The stick is read in a simpler way, without the game's own curves. Empty in there: {missing}. {(e is TargetInvocationException ? e.InnerException : e)}");
        }

        public void Fill(Aircraft aircraft, ref Hands hands, bool free)
        {
            hands.Flies = true;
            if (_failed && free)
            {
                Player input = GameManager.playerInput;
                (_own.pitch, _own.roll, _own.yaw) = (input.GetAxis("Pitch"), input.GetAxis("Roll"), input.GetAxis("Yaw"));
                _own.throttle = Mathf.Clamp01(_own.throttle + input.GetAxis("Throttle") * 0.03f);
                _own.brake = input.GetButton("Brake") ? 1f : 0f;
            }
            (hands.Pitch, hands.Roll, hands.Yaw, hands.Throttle, hands.Brake, hands.Axis) = (free ? _own.pitch : 0f, free ? _own.roll : 0f, free ? _own.yaw : 0f, _own.throttle, _own.brake, _own.customAxis1);
        }
    }
}
