using System.Collections.Generic;
using NuclearOption.Networking;
using UnityEngine;

namespace CrewStations
{
    /// <summary>
    /// One targeting camera for the whole aircraft. Every PC draws its own target picture, and shows each player what they have
    /// locked themselves. With this it shows everyone the targets that come first aboard: the pilot's, and while the pilot has
    /// none the WSO's, and then those of any other seat. Everyone keeps their own list of targets, and shoots at that. Only the
    /// picture is shared, and a crew member's cockpit screen is on the same page as the pilot's when their PC tells which one that is.
    /// </summary>
    internal static class SharedCamera
    {
        /// <summary>What whoever leads has locked, in a list of this plugin's own. The game may take things out of it without touching theirs.</summary>
        private static readonly List<Unit> Leads = new List<Unit>();
        private static readonly List<uint> Ids = new List<uint>();
        private static Follower _follower = new Follower();
        private static Aircraft? _aircraft;

        /// <summary>The camera that has somebody else's targets now, and the list it had before: this player's own.</summary>
        private static TargetCam? _changed;
        private static List<Unit>? _own;
        private static string _told = "", _pages = "";

        /// <summary>The cockpit's own screen follows the pilot's page, or on the pilot's PC it had to be turned to the picture.</summary>
        private static bool _turned, _forced;

        /// <summary>This player had a target of their own on the camera until then.</summary>
        private static float _ownAt = float.MinValue;

        /// <summary>The camera is this plugin's now, and doesn't go by this player's own list.</summary>
        public static bool On { get; private set; }

        /// <summary>Whose targets are on the camera: the seat's number and name. Seat -1 while there are none.</summary>
        public static (int Seat, string Word) Whose { get; private set; } = (-1, "");

        /// <summary>Every frame, before the display looks at the picture.</summary>
        public static void Tick()
        {
            Aircraft? aircraft = Aboard.Ours(out bool flies);
            if (!ReferenceEquals(aircraft, _aircraft))
            {
                Release();
                _aircraft = aircraft;
            }
            // Before the engine's first start the camera isn't there yet. With some other mods it never is.
            if (aircraft == null || aircraft.disabled || aircraft.definition == null || !(CrewMod.Crew is object crew) || !GameManager.GetLocalPlayer(out Player me) || me == null
                || !(Screens.StartedCamera(aircraft) is TargetCam camera))
                return;
            string? own = OnePicture.OwnBecause(flies ? Settings.CrewTargets : Settings.SharedTarget, !flies && CrewMod.AtGun);
            // A pilot who lands keeps the landing picture, whatever the crew locks meanwhile.
            Showing? page = own != null ? null : !flies ? PilotPage.Of(aircraft, crew) : Screens.Shows(camera) == Showing.Landing ? Showing.Landing : (Showing?)null;
            List<Holder> order = Aboard.Order(aircraft);
            bool any = TargetOrder.TryLead(order, out Holder lead), other = any && lead.Player != me.NetId, mine = any ? !other : Mine(aircraft, camera) > 0;
            Holder shown = own == null && any ? lead : order.Find(one => one.Player == me.NetId);
            Whose = shown.Locked != null && shown.Locked.Count > 0 ? (shown.Seat, shown.Word) : (-1, "");
            string now = own != null ? $"this seat's own, because {own}" : other ? $"those of {lead.Word}" : mine ? "this player's own, because nobody comes before them" : "nobody has any";
            if (now != _told)
                Plugin.Log.LogInfo($"Targets on the camera: {now}.");
            _told = now;
            if (own == null && OnePicture.Follows(other, mine, page == Showing.Landing, On, flies))
                Follow(aircraft, camera, page, other ? Aboard.UnitsOf(lead.Player) : new List<Unit>());
            else if (On)
                GiveBack(page);
            if (flies)
                Turned(aircraft, camera);
            else
                Match(aircraft, camera, page, own == null);
        }

        /// <summary>This player left, changed seats, or has nobody else aboard any more, or this plugin stops.</summary>
        public static void Release()
        {
            if (On)
                GiveBack(null);
            if ((_turned || _forced) && _aircraft != null && Screens.StartedCamera(_aircraft) is TargetCam camera)
                Screens.Turn(_aircraft, Screens.Shows(camera));
            _turned = _forced = false;
            _aircraft = null;
            _told = _pages = "";
            _ownAt = float.MinValue;
            Whose = (-1, "");
        }

        /// <summary>
        /// On the pilot's PC the game turns the cockpit's screen by itself when the camera gets a target. Should it not do that for
        /// somebody else's, it's turned here, and back again after.
        /// </summary>
        private static void Turned(Aircraft aircraft, TargetCam camera)
        {
            Showing shows = Screens.Shows(camera);
            if (On && Leads.Count > 0 && shows == Showing.Targets)
            {
                if (Screens.PageNow(aircraft) is Showing on && on != Showing.Targets)
                {
                    Screens.Turn(aircraft, Showing.Targets);
                    _forced = true;
                }
            }
            else if (_forced)
            {
                Screens.Turn(aircraft, shows);
                _forced = false;
            }
        }

        /// <summary>The cockpit's own screen, on the page the pilot has on theirs. Without news of that it's left to the game.</summary>
        private static void Match(Aircraft aircraft, TargetCam camera, Showing? page, bool same)
        {
            Showing shows = Screens.Shows(camera);
            if (page is Showing theirs)
                Screens.Turn(aircraft, OnePicture.PageFor(theirs, shows, same));
            else if (_turned)
                Screens.Turn(aircraft, shows);
            _turned = page != null;
            string pages = page == null ? "" : $"{Screens.Name(page)} on the pilot's, {Screens.PageOf(aircraft)} here";
            if (pages != _pages)
                Plugin.Log.LogInfo("Cockpit screen: " + (page == null ? "no news of the pilot's page any more, so it's left to the game" : pages) + ".");
            _pages = pages;
        }

        /// <param name="units">What whoever leads has locked, or nothing when nobody else does.</param>
        private static void Follow(Aircraft aircraft, TargetCam camera, Showing? page, List<Unit> units)
        {
            if (!On)
            {
                On = true;
                _follower = new Follower();
                Leads.Clear();
            }
            // One that's destroyed is told from one that was let go: its picture may stay for a moment.
            bool destroyed = Leads.Exists(Gone);
            Leads.Clear();
            Ids.Clear();
            foreach (Unit unit in units)
                if (!Gone(unit))
                {
                    Leads.Add(unit);
                    Ids.Add(unit.persistentID.Id);
                }
            float now = Time.unscaledTime;
            Hand(camera);
            CameraCall call = _follower.Next(now, Ids, destroyed, Own(aircraft), Screens.Shows(camera), page);
            Do(camera, call);
            // The game makes the lettering over the picture with the first call that needs it, so it may only be there now.
            Hand(camera);
            _follower.Done(now, call, Screens.Shows(camera));
        }

        /// <summary>
        /// With a target of somebody who comes first, the camera has theirs. Without one it keeps this player's own list, because
        /// the game turns that camera to every pick of theirs, and has to find something in it.
        /// </summary>
        private static void Hand(TargetCam camera)
        {
            if (_changed != null && _changed != camera)
                TakeBack();
            if (Leads.Count == 0)
            {
                TakeBack();
                return;
            }
            List<Unit>? has = Screens.TargetsOf(camera);
            if (!ReferenceEquals(has, Leads))
                _own = has;
            _changed = camera;
            Screens.SetTargets(camera, Leads, null);
        }

        private static void TakeBack()
        {
            if (_changed != null && _own != null)
                Screens.SetTargets(_changed, _own, Leads);
            _changed = null;
            _own = null;
        }

        /// <summary>From here on the camera shows this player's own targets again, as if this plugin weren't there.</summary>
        /// <param name="page">What the pilot has on, if that's known.</param>
        private static void GiveBack(Showing? page)
        {
            On = false;
            TakeBack();
            Leads.Clear();
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            if (_aircraft == null || _aircraft.disabled || hud == null || hud.aircraft != _aircraft || !(Screens.StartedCamera(_aircraft) is TargetCam camera))
                return;
            Showing shows = Screens.Shows(camera);
            if (Own(_aircraft) > 0)
                Do(camera, OnePicture.Back(shows, page));
            else if (shows == Showing.Targets)
                Do(camera, CameraCall.Cancel);
        }

        private static void Do(TargetCam camera, CameraCall call)
        {
            if (call == CameraCall.Targets)
                camera.SetTargetCam();
            else if (call == CameraCall.Landing)
                camera.SetLandingCam();
            else if (call == CameraCall.Cancel)
                camera.CancelTarget();
        }

        /// <summary>How many targets this player has locked for themselves.</summary>
        public static int Own(Aircraft aircraft) => OwnIds(aircraft).Count;

        /// <summary>Those targets, newest first.</summary>
        public static List<uint> OwnIds(Aircraft aircraft)
        {
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            return hud != null && hud.aircraft == aircraft && hud.GetTargetList() is List<Unit> own ? own.FindAll(unit => !Gone(unit)).ConvertAll(unit => unit.persistentID.Id) : new List<uint>();
        }

        /// <summary>The same number, but the last one counts for a moment longer when it's destroyed, for as long as the game stays on it.</summary>
        private static int Mine(Aircraft aircraft, TargetCam camera)
        {
            int own = Own(aircraft);
            if (own > 0 && !On)
                _ownAt = Time.unscaledTime;
            return own == 0 && !On && Time.unscaledTime - _ownAt < Follower.Linger && Screens.Shows(camera) == Showing.Targets ? 1 : own;
        }

        /// <summary>The camera has a target to show, or will have in a moment: that of whoever leads.</summary>
        public static bool Due(Aircraft aircraft) => Screens.StartedCamera(aircraft) is TargetCam camera && Screens.Shows(camera) != Showing.Landing && Whose.Seat >= 0;

        /// <summary>The newest of the targets it has on, or 0.</summary>
        public static uint Watched(Aircraft aircraft) => On ? Ids.Count > 0 ? Ids[0] : 0u : OwnIds(aircraft) is List<uint> own && own.Count > 0 ? own[0] : 0u;

        private static bool Gone(Unit unit) => unit == null || unit.disabled;
    }
}
