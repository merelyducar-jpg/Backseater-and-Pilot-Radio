using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using UnityEngine;
using UnityEngine.UI;

namespace CrewCore
{
    /// <summary>
    /// This player's own view out of a crew seat, with the HUD of the aircraft they're in and a list of targets of their own. How the game's
    /// HUD is bound to somebody else's aircraft, and let go again without leaving its alarms behind, is after Multicrew Nuclear
    /// Option (bslie) and SimpleWSO (ItsBongus), both in the public domain. The place of the seat is our own: the game's eye point
    /// is put over the seat on every frame, and back when they leave.
    /// </summary>
    internal static class SeatView
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        private static readonly AccessTools.FieldRef<CombatHUD, List<Unit>> HudTargets = AccessTools.FieldRefAccess<CombatHUD, List<Unit>>("targetList");
        private static readonly AccessTools.FieldRef<CombatHUD, ThreatList> Threats = AccessTools.FieldRefAccess<CombatHUD, ThreatList>("threatList");
        private static readonly AccessTools.FieldRef<LaserDesignator, List<Unit>> LaserTargets = AccessTools.FieldRefAccess<LaserDesignator, List<Unit>>("targetList");
        private static readonly AccessTools.FieldRef<Gun, Transform[]> Muzzles = AccessTools.FieldRefAccess<Gun, Transform[]>("muzzles");
        private static readonly AccessTools.FieldRef<TargetCam, Camera> TargetEye = AccessTools.FieldRefAccess<TargetCam, Camera>("cam");
        private static readonly AccessTools.FieldRef<Cockpit, TacScreen> FrontScreen = AccessTools.FieldRefAccess<Cockpit, TacScreen>("tacScreen");
        private static readonly AccessTools.FieldRef<TacScreen, RenderTexture> FrontPicture = AccessTools.FieldRefAccess<TacScreen, RenderTexture>("renderTexture");

        private static Aircraft? _aircraft;
        private static int _seat = -1;
        private static Transform? _view, _hull;
        private static Vector3 _place, _eye;
        private static Quaternion _turn, _looks;
        private static GameObject? _status;
        private static List<Unit>? _laser;
        private static bool _hidden;

        /// <summary>What this player has locked, newest first. Nobody else's list is touched by it.</summary>
        public static readonly List<Unit> Targets = new List<Unit>();

        /// <summary>The aircraft this player sits in as crew, or null.</summary>
        public static Aircraft? Aircraft => _aircraft is null || _aircraft == null ? null : _aircraft;

        public static int Seat => _seat;

        /// <summary>The weapon station on this player's HUD, or null.</summary>
        public static WeaponStation? Station { get; private set; }

        /// <summary>Looking along a gun or out of the target camera, full screen.</summary>
        public static bool Outside { get; private set; }

        /// <summary>While the game starts the target camera for this seat, it has to think the aircraft is this PC's own.</summary>
        public static bool Starting { get; private set; }

        public static bool In(Aircraft aircraft, int seat) => ReferenceEquals(aircraft, _aircraft) && seat == _seat;

        /// <summary>Whether that HUD is the one of this player's crew seat.</summary>
        public static bool IsHud(CombatHUD hud) => Aircraft != null && hud != null && hud.aircraft == _aircraft;

        public static bool IsWeapons(WeaponManager weapons) => Aircraft != null && weapons != null && weapons == _aircraft!.weaponManager;

        /// <summary>In the seat now, or out on the wing of the usual outside views. The game's own view key goes on working.</summary>
        public static bool InCockpit
        {
            get
            {
                CameraStateManager view = SceneSingleton<CameraStateManager>.i;
                return Aircraft != null && view != null && view.followingUnit == _aircraft && view.currentState == view.cockpitState;
            }
        }

        public static void Sit(Aircraft aircraft, int seat)
        {
            CameraStateManager view = SceneSingleton<CameraStateManager>.i;
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            if (view == null || hud == null || aircraft.cockpitViewPoint == null || seat >= aircraft.pilots.Length || aircraft.pilots[seat] == null || aircraft.pilots[0] == null)
                return;
            bool same = ReferenceEquals(aircraft, _aircraft);
            if (same)
                PutBack();
            else
                Leave("another aircraft", false);
            _aircraft = aircraft;
            _seat = seat;
            Quietly("the place", () => Place(aircraft, seat));
            if (same)
            {
                Mod.Log.LogInfo($"Moved to the {Game.SeatName(aircraft, seat)}'s seat.");
                return;
            }
            CloseMenus();
            Targets.Clear();
            _sat = Time.unscaledTime;
            // Each by itself: this only runs once, so whatever fails in one of them mustn't cost the others.
            Quietly("the last HUD", () => Clean(hud));
            Quietly("the HUD", () => hud.SetAircraft(aircraft));
            HudTargets(hud) = Targets;
            _onPanel = null;
            Quietly("the laser", () =>
            {
                LaserDesignator laser = aircraft.GetLaserDesignator();
                if (laser == null)
                    return;
                _laser = LaserTargets(laser);
                LaserTargets(laser) = Targets;
            });
            Show(null);
            Quietly("the view", () =>
            {
                view.SetFollowingUnit(aircraft);
                view.SwitchState(view.cockpitState);
            });
            StartScreens(aircraft);
            AircraftParameters? parameters = null;
            Quietly("what belongs to the aircraft", () => parameters = aircraft.GetAircraftParameters());
            Quietly("the damage display", () =>
            {
                if (parameters == null || parameters.StatusDisplay == null)
                    return;
                _status = UnityEngine.Object.Instantiate(parameters.StatusDisplay, Vector3.zero, Quaternion.identity);
                if (_status.GetComponent<StatusDisplay>() is StatusDisplay display && display != null)
                    display.Initialize(aircraft);
            });
            FlightHud flight = SceneSingleton<FlightHud>.i;
            if (flight != null)
            {
                Quietly("the flight HUD", () => flight.SetAircraft(aircraft));
                // Speed, height, throttle, weapon, countermeasures and the rest: the game adds them for each aircraft anew.
                if (parameters != null && parameters.HUDExtras != null)
                    Quietly("the HUD's figures", () => _figures = UnityEngine.Object.Instantiate(parameters.HUDExtras, flight.GetHUDCenter()));
            }
            Quietly("the flight HUD", () => FlightHud.EnableCanvas(true));
            DynamicMap.AllowedToOpen = true;
            Quietly("the map", CloseMap);
            Quietly("the last blackout", () =>
            {
                foreach (GLOC blackout in UnityEngine.Object.FindObjectsByType<GLOC>(FindObjectsSortMode.None))
                    blackout.ResetGLOC();
            });
            Mod.Log.LogInfo($"Sat down in the {Game.SeatName(aircraft, seat)}'s seat of a {Game.Vehicle(aircraft)}.");
        }

        /// <summary>
        /// Whoever is let aboard may still be picking an aircraft of their own. That menu goes back to the map first, the way its own
        /// button does it, and then everything else that belongs to it goes as well.
        /// </summary>
        /// <returns>Whether there was one.</returns>
        private static bool CloseMenus()
        {
            bool any = false;
            foreach (AircraftSelectionMenu menu in UnityEngine.Object.FindObjectsByType<AircraftSelectionMenu>(FindObjectsSortMode.None))
            {
                any = true;
                Quietly("the aircraft menu", menu.ReturnToMap);
            }
            GameplayUI ui = SceneSingleton<GameplayUI>.i;
            // With no menu there, whoever presses Escape in the first seconds keeps the game's own.
            if (ui != null && (any || !GameplayUI.GameIsPaused))
            {
                Quietly("the airbase menu", ui.HideSelectAirbase);
                Quietly("the spectator's menu", ui.HideSpectatorPanel);
                Quietly("the menus", () => ui.SetActiveCanvas(GameplayUI.ActiveCanvas.Gameplay));
            }
            if (any)
                Mod.Log.LogInfo("The aircraft menu was still open. It's closed now.");
            return any;
        }

        private static void CloseMap()
        {
            Quietly("the map", () => Call(SceneSingleton<DynamicMap>.i, "Minimize"));
            CursorManager.SetFlag(CursorFlags.Map, false);
            CursorManager.SetFlag(CursorFlags.SelectionMenu, false);
            CursorManager.Refresh();
        }

        /// <summary>
        /// The eye over that seat: where the pilot's is over theirs, measured from the cockpit part around the seat. The bodies nod,
        /// and that isn't followed.
        /// </summary>
        private static void Place(Aircraft aircraft, int seat)
        {
            Transform view = aircraft.cockpitViewPoint, front = aircraft.pilots[0].transform, own = aircraft.pilots[seat].transform;
            _view = view;
            _hull = own.parent;
            _place = view.localPosition;
            _turn = view.localRotation;
            _eye = _hull.InverseTransformPoint(own.TransformPoint(front.InverseTransformPoint(view.position)));
            _looks = Quaternion.Inverse(_hull.rotation) * own.rotation * Quaternion.Inverse(front.rotation) * view.rotation;
            Hold();
        }

        private static void PutBack()
        {
            if (_view != null)
            {
                _view.localPosition = _place;
                _view.localRotation = _turn;
            }
            _view = _hull = null;
        }

        /// <summary>Every frame, before the game's camera looks.</summary>
        public static void Hold()
        {
            if (Aircraft == null || _view == null || _hull == null)
                return;
            Vector3 at = default;
            // Anything can have happened to the gun since the last frame.
            try { Outside = Outside && TryOutside(out at); }
            catch (Exception) { Outside = false; }
            if (Outside)
            {
                _view.SetPositionAndRotation(at, _aircraft!.transform.rotation);
                Hide(true);
                return;
            }
            Hide(false);
            _view.SetPositionAndRotation(_hull.TransformPoint(_eye), _hull.rotation * _looks);
        }

        private static float _nextStay, _nextLook, _sat;

        /// <summary>
        /// The camera has gone somewhere else by itself: back to this aircraft. The game leaves the cockpit view when the pilot is hit,
        /// and then it's the view from outside, so whoever has the stick now sees where they fly.
        /// </summary>
        public static void Stay()
        {
            CameraStateManager view = SceneSingleton<CameraStateManager>.i;
            if (Aircraft != null && Time.unscaledTime >= _nextLook)
            {
                _nextLook = Time.unscaledTime + 0.5f;
                Quietly("old markers", () => DropMarkers(_aircraft!));
                // One that was only just opening when they sat down. Later on it's their own wish.
                if (Time.unscaledTime - _sat < 3f && CloseMenus())
                {
                    CloseMap();
                    if (view != null)
                        view.SwitchState(view.cockpitState);
                }
                Quietly("the HUD's figures", () => Figures(_aircraft!));
            }
            // They're picking an aircraft of their own. That's theirs to do.
            if (view != null && view.currentState == view.selectionState)
                return;
            if (Aircraft == null || view == null || Time.unscaledTime < _nextStay || (view.followingUnit == _aircraft && view.currentState != view.freeState))
                return;
            _nextStay = Time.unscaledTime + 1f;
            bool hit = _aircraft!.pilots[0] == null || _aircraft.pilots[0].dead;
            if (view.followingUnit != _aircraft)
                view.SetFollowingUnit(_aircraft);
            view.SwitchState(hit ? (CameraBaseState)view.orbitState : view.cockpitState);
        }

        /// <summary>The cockpit isn't drawn around an eye that's on the gun.</summary>
        private static void Hide(bool hide)
        {
            if (hide == _hidden || Aircraft == null)
                return;
            _hidden = hide;
            _aircraft!.SetCockpitRenderers(!hide);
        }

        /// <summary>Out to the gun that's picked, or to the target camera's place, and back.</summary>
        public static void Toggle()
        {
            Outside = !Outside;
            if (Outside && !TryOutside(out _))
            {
                Outside = false;
                CrewClient.Say("NO CAMERA HERE");
            }
            else
                Mod.Log.LogInfo(Outside ? $"Full-screen view: {(Station != null && Station.HasTurret() ? "along the gun" : "out of the target camera")}." : "Full-screen view: back in the seat.");
        }

        /// <summary>In metres, from the barrel to the eye.</summary>
        private const float AboveGun = 0.35f;

        private static CrewStations.Spot Of(Vector3 at) => new CrewStations.Spot(at.x, at.y, at.z);

        /// <summary>The end of the barrel, or the middle of all of them.</summary>
        private static bool TryMuzzle(Weapon? weapon, out Vector3 end)
        {
            end = default;
            if (!(weapon is Gun gun) || gun == null || !(Muzzles(gun) is Transform[] muzzles) || muzzles.Length == 0)
                return false;
            foreach (Transform muzzle in muzzles)
            {
                if (muzzle == null)
                    return false;
                end += muzzle.position * (1f / muzzles.Length);
            }
            return true;
        }

        private static bool TryOutside(out Vector3 at)
        {
            at = default;
            Aircraft aircraft = _aircraft!;
            if (Station != null && Station.HasTurret() && Station.Turrets.Find(one => one != null) is Turret turret)
            {
                Weapon weapon = turret.GetWeapon();
                Transform from = weapon != null ? weapon.transform : turret.transform;
                Vector3 along = turret.GetDirection().normalized, up = aircraft.transform.up;
                if (!TryMuzzle(weapon, out Vector3 end))
                {
                    at = from.position + along * 1.2f + up * AboveGun;
                    return true;
                }
                CrewStations.Spot eye = CrewStations.GunEye.At(Of(end), Of(along), Of(up), Of(aircraft.transform.forward), AboveGun);
                at = new Vector3(eye.X, eye.Y, eye.Z);
                return true;
            }
            if (aircraft.targetCam == null || !(aircraft.targetCam.GetCamMount() is Transform mount) || mount == null)
                return false;
            at = mount.position;
            return true;
        }

        /// <summary>
        /// Another weapon on this player's HUD. The pilot's own choice isn't touched. With none left of their own, the panel goes on
        /// with the pilot's, and doesn't keep one that was taken back.
        /// </summary>
        public static void Show(WeaponStation? station)
        {
            // Nothing before and nothing now: the panel is the pilot's, and stays as it is. The game plays a click with every change.
            if (Station == null && station == null)
                return;
            bool lost = Station != null && station == null;
            Station = station;
            _onPanel = null;
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            if (!IsHud(hud))
                return;
            HudTargets(hud) = Targets;
            WeaponStation? shown = lost ? _aircraft!.weaponManager.currentWeaponStation : station;
            if (shown == null)
                return;
            _onPanel = shown;
            hud.ShowWeaponStation(shown);
        }

        /// <summary>What was put on the panel last.</summary>
        private static WeaponStation? _onPanel;

        /// <summary>What belongs on the panel: this crew member's own pick, and while they have nothing, the pilot's. Null when there's neither.</summary>
        public static WeaponStation? OnPanel => Station ?? (_aircraft != null && _aircraft.weaponManager != null ? _aircraft.weaponManager.currentWeaponStation : null);

        /// <summary>
        /// Somebody who has been given nothing sees what the pilot has picked, also when that changes. The game doesn't put anything there
        /// for a crew member by itself, and what's left is an example: a missile and two flares that this aircraft may never have had.
        /// </summary>
        public static void Follow()
        {
            if (Station != null || !(OnPanel is WeaponStation theirs) || ReferenceEquals(theirs, _onPanel))
                return;
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            if (!IsHud(hud))
                return;
            _onPanel = theirs;
            hud.ShowWeaponStation(theirs);
        }

        /// <summary>
        /// The game only starts the target camera and the cockpit's screen for whoever flies. Here both are started for the crew
        /// member too, on their own PC.
        /// </summary>
        private static void StartScreens(Aircraft aircraft)
        {
            Quietly("the cockpit", () => aircraft.SetCockpitRenderers(true));
            Quietly("the target camera", () =>
            {
                Starting = true;
                try
                {
                    if (CrewCam.For(aircraft) is TargetCam camera && camera != null && TargetEye(camera) == null)
                        camera.Initialize();
                }
                finally { Starting = false; }
            });
            Quietly("the cockpit's screen", () =>
            {
                Cockpit cockpit = aircraft.cockpit == null ? aircraft.GetComponentInChildren<Cockpit>(true) : aircraft.cockpit.GetComponentInChildren<Cockpit>(true);
                if (cockpit == null)
                    return;
                // The game's own way may start it right along, so what counts is how it was before.
                bool ours = FrontScreen(cockpit) == null;
                if (ours)
                    Call(cockpit, "Cockpit_OnAircraftInitialize");
                TacScreen screen = FrontScreen(cockpit);
                if (screen == null)
                    return;
                if (FrontPicture(screen) == null)
                    screen.Initialize(aircraft, cockpit);
                else if (Resting.TryGetValue(screen, out bool drew))
                {
                    Resting.Remove(screen);
                    screen.enabled = true;
                    if (Picture(screen) is Camera camera && camera != null)
                        camera.enabled = drew;
                }
                else if (!ours)
                    return;
                _begunScreen = screen;
            });
        }

        /// <summary>The cockpit's screen that was only started for this seat. It rests while nobody here looks at it, or each aircraft that was left would go on drawing one.</summary>
        private static TacScreen? _begunScreen;

        /// <summary>Those that rest, with whether their camera was on.</summary>
        private static readonly Dictionary<TacScreen, bool> Resting = new Dictionary<TacScreen, bool>();

        private static Camera? Picture(TacScreen screen) => AccessTools.Field(typeof(TacScreen), "cam")?.GetValue(screen) as Camera;

        private static void StopScreens(Aircraft? aircraft)
        {
            TacScreen? screen = _begunScreen;
            _begunScreen = null;
            if (screen != null)
                Quietly("the cockpit's screen", () =>
                {
                    foreach (TacScreen gone in Resting.Keys.Where(one => one == null).ToList())
                        Resting.Remove(gone);
                    Camera? camera = Picture(screen);
                    Resting[screen] = camera != null && camera.enabled;
                    screen.enabled = false;
                    if (camera != null)
                        camera.enabled = false;
                });
            if (aircraft != null)
                Quietly("the target camera", () =>
                {
                    if (CrewStations.Screens.StartedCamera(aircraft) is TargetCam camera)
                        CrewStations.Screens.SetTargets(camera, new List<Unit>(), null);
                });
            Quietly("the target camera", CrewCam.Leave);
        }

        /// <param name="look">Whether this player goes on looking at the aircraft from outside, or has another seat already.</param>
        public static void Leave(string why, bool look = true)
        {
            if (_aircraft is null)
                return;
            Aircraft? aircraft = Aircraft;
            Quietly("the seat", PutBack);
            Quietly("the cockpit", () => Hide(false));
            StopScreens(aircraft);
            Outside = _hidden = false;
            _aircraft = null;
            _seat = -1;
            Station = null;
            if (_status != null)
            {
                // The display listens to the aircraft until that's gone. One that's thrown away earlier has to be taken off, or it fails there.
                Quietly("the damage display", () => Unhook(aircraft, "onDisableUnit", _status.GetComponent<StatusDisplay>(), "StatusDisplay_OnDisable"));
                Quietly("the damage display", () => UnityEngine.Object.Destroy(_status));
                _status = null;
            }
            Quietly("the laser", () =>
            {
                if (aircraft != null && aircraft.GetLaserDesignator() is LaserDesignator laser && laser != null && _laser != null)
                    LaserTargets(laser) = _laser;
            });
            _laser = null;
            Quietly("the HUD's figures", DropFigures);
            var had = new List<Unit>(Targets);
            Targets.Clear();
            if (aircraft != null)
                Quietly("old markers", () => Mod.Run(DropMarkersSoon(aircraft)));
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            if (hud != null && hud.aircraft != null && !ReferenceEquals(hud.aircraft, aircraft))
                // It has an aircraft of this player's own by now, and that one keeps it. Only what still listens to the last one goes.
            {
                Quietly("the last aircraft", () => Unhook(Threats(hud), aircraft));
                Quietly("the last aircraft's jamming", () => Unhook(aircraft, "onJam", hud, "CombatHUD_OnJam"));
                Quietly("the last aircraft's alarms", () => Threats(hud)?.Clear());
            }
            else
            {
                if (hud != null)
                    Quietly("the HUD", () =>
                    {
                        // The list that was this seat's isn't left behind on the HUD, for the next aircraft of this player's own.
                        HudTargets(hud) = new List<Unit>();
                        Clean(hud);
                    });
                Quietly("the flight HUD", () => FlightHud.EnableCanvas(false));
            }
            Quietly("the marks on the map", () => Unmark(had, hud));
            CameraStateManager view = SceneSingleton<CameraStateManager>.i;
            Quietly("the blackout", Strain.Leave);
            // Somebody who is picking an aircraft of their own right now goes on with that.
            if (look && view != null && view.currentState != view.selectionState && Game.Own == null)
                Quietly("the view", () =>
                {
                    bool there = aircraft != null && !aircraft.disabled;
                    view.SetFollowingUnit(there ? aircraft : null);
                    view.SwitchState(there ? (CameraBaseState)view.orbitState : view.freeState);
                    CursorManager.Refresh();
                    bool high = there && !Game.CanBoard(aircraft!);
                    if (high)
                        Mod.Run(CrewExit.Watch(aircraft!));
                    Mod.Run(ShowMap(high ? 8f : there ? 0.5f : 3f));
                });
            Mod.Log.LogInfo($"Left the crew seat: {why}.");
        }

        private static GameObject? _figures, _solid;
        private static PhysicalHUDAppManager? _begun;
        private static string _toldFigures = "";

        /// <summary>
        /// The game draws the HUD in one of two ways, and each has figures of its own. The solid ones may come by themselves with
        /// the others. If they haven't after a moment, they're added here. One line in the log says what's there.
        /// </summary>
        private static void Figures(Aircraft aircraft)
        {
            if (Time.unscaledTime - _sat < 0.7f)
                return;
            PhysicalHUDAppManager solid = SceneSingleton<PhysicalHUDAppManager>.i;
            PhysicalHUDCenter center = SceneSingleton<PhysicalHUDCenter>.i;
            AircraftParameters parameters = aircraft.GetAircraftParameters();
            HUDModeManager mode = SceneSingleton<HUDModeManager>.i;
            // With the flat HUD the solid figures sleep. One that never wakes up wouldn't let go of the aircraft either when it's thrown away.
            bool flat = mode != null && !mode.IsPhysical3D;
            if (!flat && solid == null && _solid == null && center != null && parameters != null && parameters.physicalHUDExtras != null)
            {
                _solid = UnityEngine.Object.Instantiate(parameters.physicalHUDExtras, center.GetHUDCenter());
                solid = _solid.GetComponent<PhysicalHUDAppManager>();
            }
            // It has started without an aircraft, or with the last one. Once for each is enough, whatever it says after that.
            if (!flat && solid != null && solid.Aircraft != aircraft && !ReferenceEquals(solid, _begun))
            {
                _begun = solid;
                solid.Initialize(aircraft);
            }
            string told = $"{(_figures == null ? "none" : "there")}, solid {(solid == null ? "none" : $"{(solid.Apps == null ? 0 : solid.Apps.Length)}{(_solid == null ? "" : ", added here")}{(solid.gameObject.activeInHierarchy ? "" : ", off")}")}, drawn as {(mode == null ? "?" : mode.CurrentMode.ToString())}";
            if (told == _toldFigures)
                return;
            _toldFigures = told;
            Mod.Log.LogInfo($"The HUD's figures in this seat: {told}.");
        }

        private static void DropFigures()
        {
            PhysicalHUDAppManager solid = SceneSingleton<PhysicalHUDAppManager>.i;
            // Those that came with ours go with them. Somebody who has an aircraft of their own by now keeps theirs.
            if (solid != null && Game.Own == null)
            {
                // A figure that still listens to the aircraft after it's gone fails there with every step of the game.
                foreach (PhysicalHUDApp figure in solid.Apps ?? Array.Empty<PhysicalHUDApp>())
                    if (figure != null && AccessTools.DeclaredMethod(figure.GetType(), "Unsubscribe") is MethodInfo off)
                        Quietly("a figure of the HUD", () => off.Invoke(figure, null));
                UnityEngine.Object.Destroy(solid.gameObject);
            }
            foreach (GameObject? one in new[] { _figures, _solid })
                if (one != null)
                    UnityEngine.Object.Destroy(one);
            _figures = _solid = null;
            _begun = null;
            _toldFigures = "";
        }

        /// <summary>Back to the map after a moment, unless they sit somewhere again by then.</summary>
        private static IEnumerator ShowMap(float after)
        {
            yield return new WaitForSeconds(after);
            CameraStateManager view = SceneSingleton<CameraStateManager>.i;
            bool picking = view != null && view.currentState == view.selectionState;
            if (Aircraft == null && !picking && Game.Own == null && Game.Me is NuclearOption.Networking.Player me)
                me.ShowMap(0f);
        }

        private static readonly (Type Of, string Name)[] Listened = { (typeof(Aircraft), "onSetGear"), (typeof(Unit), "onDisableUnit"), (typeof(Unit), "onChangeFaction") };

        /// <summary>
        /// Before somebody sits down, the aircraft has a marker on their HUD like any other. The game takes its picture away with the
        /// new aircraft and leaves it listening, because that never happens to an aircraft of one's own. The next time the gear moves,
        /// it fails there, and on the host the pilot's order is lost with it. So those without a picture are taken off.
        /// </summary>
        private static void DropMarkers(Aircraft aircraft)
        {
            foreach ((Type of, string name) in Listened)
                if (AccessTools.Field(of, name)?.GetValue(aircraft) is Delegate all)
                    foreach (Delegate one in all.GetInvocationList())
                        if (one.Target is HUDUnitMarker marker && marker.image == null)
                            of.GetEvent(name, Any).GetRemoveMethod(true).Invoke(aircraft, new object[] { one });
        }

        /// <summary>
        /// The big map keeps its own marks for what's locked, and only takes them off one by one. Without this, the last seat's would stay on it. What
        /// an aircraft of this player's own has locked by now keeps its mark.
        /// </summary>
        private static void Unmark(List<Unit> had, CombatHUD? hud)
        {
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            if (map == null)
                return;
            foreach (Unit unit in had)
                if (unit != null && (hud == null || !HudTargets(hud).Contains(unit)))
                    map.DeselectIcon(unit);
        }

        private static IEnumerator DropMarkersSoon(Aircraft aircraft)
        {
            yield return new WaitForSeconds(0.2f);
            if (aircraft != null)
                Quietly("old markers", () => DropMarkers(aircraft));
        }

        /// <summary>Takes an aircraft off the HUD with everything that listens to it: the missile alarms would sound on otherwise.</summary>
        private static void Clean(CombatHUD hud)
        {
            Aircraft had = hud.aircraft;
            ThreatList threats = Threats(hud);
            if (had == null)
            {
                // Gone before anything could be taken off it. An alarm that was sounding would never stop.
                if (threats != null)
                    Quietly("the threats", threats.Clear);
                return;
            }
            if (threats != null)
            {
                Quietly("the alarms", () => Call(threats, "ThreatList_OnAircraftDisable", had));
                Quietly("the threats", threats.Clear);
                Unhook(threats, had);
            }
            hud.RemoveAircraft();
        }

        private static void Unhook(ThreatList threats, Aircraft? had)
        {
            if (threats == null || had == null)
                return;
            MissileWarning warning = had.GetMissileWarningSystem();
            Quietly("the missile warning", () => Unhook(warning, "onMissileWarning", threats, "ThreatList_OnMissileWarning"));
            Quietly("the missile warning", () => Unhook(warning, "offMissileWarning", threats, "ThreatList_OffMissileWarning"));
            Quietly("the aircraft", () => Unhook(had, "onDisableUnit", threats, "ThreatList_OnAircraftDisable"));
        }

        private static object? Call(object on, string name, params object[] with)
        {
            if (on == null || (on is UnityEngine.Object thing && thing == null))
                return null;
            MethodInfo method = AccessTools.GetDeclaredMethods(on.GetType()).FirstOrDefault(one => one.Name == name && one.GetParameters().Length == with.Length) ?? throw new MissingMethodException(on.GetType().Name, name);
            return method.Invoke(on, with);
        }

        private static void Unhook(object? from, string happening, object listener, string method)
        {
            if (from == null || listener == null || (listener is UnityEngine.Object thing && thing == null))
                return;
            EventInfo what = from.GetType().GetEvent(happening, Any | BindingFlags.FlattenHierarchy);
            MethodInfo how = AccessTools.Method(listener.GetType(), method);
            if (what != null && how != null)
                what.GetRemoveMethod(true).Invoke(from, new object[] { Delegate.CreateDelegate(what.EventHandlerType, listener, how) });
        }

        /// <summary>One thing that fails here must not keep anybody in a seat, or out of one.</summary>
        private static void Quietly(string what, Action action)
        {
            try { action(); }
            catch (Exception e) { Mod.Log.LogWarning($"Crew seat, {what}: {(e is TargetInvocationException inner && inner.InnerException != null ? inner.InnerException : e)}"); }
        }
    }
}
