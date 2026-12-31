using System.Collections.Generic;
using NuclearOption.Networking;
using RadarsLayer;
using UnityEngine;

namespace CrewStations
{
    /// <summary>
    /// Missiles, for the crew member who jams: marked on the display's map, and on a key that works in any crewed aircraft. It
    /// goes by what the game tells this player anyway, which is the aircraft's own missile warning and the symbols on their
    /// map. The key only locks. Picking the jammer and pulling the trigger stay with the player.
    /// </summary>
    internal static class Missiles
    {
        /// <summary>For the missile key and the AUTO mode, while the host has it off.</summary>
        public const string NotAllowed = "Auto jamming is off on this host";

        private static Aircraft? _aircraft;
        private static uint _last;
        private static float _pressed = float.MinValue, _nextCount, _nextTold;
        private static int _counted;

        /// <summary>The missile key's name for a hint, or nothing while it does nothing.</summary>
        public static string Key => CrewMod.AutoJamming ? Keys.Name(Control.Missile) : "";

        /// <summary>What the aircraft's own warning has.</summary>
        public static List<Threat> Warned(Aircraft aircraft)
        {
            var found = new List<Threat>();
            FactionHQ? side = GameView.Read().Side;
            foreach (Missile missile in Known(aircraft))
                found.Add(Of(missile, aircraft, side, true));
            return found;
        }

        /// <summary>The missile key, wherever this player is crew. In single-player with the solo test on, for the pilot as well.</summary>
        public static void Tick()
        {
            object? crew = CrewMod.Crew;
            Aircraft? aircraft = CrewMod.Boarded;
            bool solo = aircraft == null;
            if (solo)
                aircraft = Station.Alone(crew);
            if (!ReferenceEquals(aircraft, _aircraft))
            {
                _aircraft = aircraft;
                _last = 0;
                _counted = 0;
                if (aircraft != null)
                    Keys.Check();
            }
            if (aircraft == null || aircraft.disabled)
                return;
            Count(aircraft);
            if (Keys.Down(Control.Missile) && Keys.FreeOnMap)
                Take(crew, aircraft);
        }

        /// <summary>Locks the nearest radar-guided missile, or the next one after that. By the key, or by the button on the specialist's page.</summary>
        /// <param name="crew">Null for a pilot without one.</param>
        public static void Take(object? crew, Aircraft aircraft)
        {
            if (!CrewMod.AutoJamming)
            {
                Say(crew, NotAllowed, "Lock it yourself", "the host hasn't switched it on");
                return;
            }
            bool solo = CrewMod.Boarded == null;
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            if (hud == null || hud.aircraft != aircraft || BootHandler.IsBooting || (!solo && CrewMod.Dark))
            {
                Say(crew, "Can't lock now", "", "the targeting isn't ready");
                return;
            }

            GameView view = GameView.Read();
            var missiles = new Dictionary<uint, Missile>();
            var known = new List<Threat>();
            foreach (Missile missile in Known(aircraft))
            {
                missiles[missile.persistentID.Id] = missile;
                known.Add(Of(missile, aircraft, view.Side, true));
            }
            int warned = known.Count;
            foreach (Missile missile in OnMap(view))
            {
                if (missiles.ContainsKey(missile.persistentID.Id))
                    continue;
                missiles[missile.persistentID.Id] = missile;
                known.Add(Of(missile, aircraft, view.Side, false));
            }
            string counted = $"{warned} in the missile warning, {known.Count - warned} more on the map";
            float now = Time.unscaledTime;
            bool any = Threats.TryNext(Threats.ToJam(known), _last, now - _pressed, out Threat next);
            _pressed = now;
            if (!any)
            {
                _last = 0;
                if (Threats.TryLead(known, out Threat other))
                    Say(crew, "Missile isn't radar-guided", Threats.Hint(other, "", false, true, true, true), counted + ", none of them radar-guided");
                else
                    Say(crew, "No missile to jam", "", counted + ", none of them radar-guided");
                return;
            }

            _last = next.Id;
            Missile wanted = missiles[next.Id];
            // The game's own target key only picks what has a marker on the HUD, so this doesn't either.
            if (!hud.MarkerExists(wanted))
            {
                Say(crew, "Can't lock that missile yet", "", $"{counted}. Missile {next.Id} has no marker on the HUD");
                return;
            }
            // The jammer goes for the newest target, so an older one is let go and locked again.
            if (hud.IsTargetSelected(wanted) && Newest(hud) != wanted)
                hud.DeSelectUnit(wanted);
            if (!hud.IsTargetSelected(wanted))
                hud.SelectUnit(wanted);
            bool locked = hud.IsTargetSelected(wanted);
            Say(crew, locked ? "Missile locked" + Far(next) : "Can't lock that missile", locked ? Hint(next, aircraft, crew) : "",
                $"{counted}. Missile {next.Id}, {(next.Warned ? "in the warning" : "on the map")}, {(!locked ? "was refused by the game" : Newest(hud) == wanted ? "is the newest target" : "is locked, but not the newest target")}");
        }

        /// <summary>What this player can do about it next.</summary>
        public static string Hint(Threat threat, Aircraft aircraft, object? crew)
        {
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            bool ready = hud != null && hud.aircraft == aircraft;
            Unit? newest = ready ? Newest(hud!) : null;
            bool mine = crew == null || CrewMod.Boarded == null || (GameManager.GetLocalPlayer(out Player me) && me != null && CrewMod.Jams(crew, me.NetId));
            return Threats.Hint(threat, Key, newest != null && newest.persistentID.Id == threat.Id, HasJammer(aircraft), mine, ready && IsJammer(hud!.GetWeaponStation()));
        }

        public static bool HasJammer(Aircraft aircraft) => aircraft.weaponStations.Exists(IsJammer);

        /// <summary>How many jamming pods it has, in the order that CrewSync counts them.</summary>
        public static int Pods(Aircraft aircraft)
        {
            int pods = 0;
            foreach (WeaponStation station in aircraft.weaponStations)
                if (IsJammer(station))
                    pods += station.Weapons.FindAll(pod => pod != null).Count;
            return pods;
        }

        /// <summary>This player's trigger has the jammer.</summary>
        public static bool Picked(Aircraft aircraft)
        {
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            return hud != null && hud.aircraft == aircraft && IsJammer(hud.GetWeaponStation());
        }

        /// <summary>With a space before it, or nothing when the player's side doesn't know.</summary>
        public static string Far(Threat threat) => threat.Away < float.MaxValue ? " " + Reading.Of(UnitConverter.DistanceReading(threat.Away)).Told : "";

        /// <summary>For the log of a test: whether this PC gets the aircraft's missile warnings at all. Not on every missile of a big fight.</summary>
        private static void Count(Aircraft aircraft)
        {
            float now = Time.unscaledTime;
            if (now < _nextCount)
                return;
            _nextCount = now + 0.25f;
            int count = 0;
            foreach (Missile _ in Known(aircraft))
                count++;
            if (count > _counted && now >= _nextTold)
            {
                _nextTold = now + 5f;
                Plugin.Log.LogInfo($"Missile warning on this PC: {count} now.");
            }
            _counted = count;
        }

        /// <summary>On the display when the player can see it. Otherwise with the crew system's own messages, or the game's for someone without a crew.</summary>
        private static void Say(object? crew, string text, string hint, string happened)
        {
            Plugin.Log.LogInfo($"Missile key: {text}{(hint.Length > 0 ? ", " + hint : "")} ({happened}).");
            Tell(crew, text, hint);
        }

        /// <summary>The same without the log.</summary>
        public static void Tell(object? crew, string text, string hint)
        {
            if (Station.TrySay(text, hint) || Specialist.TrySay(text, hint))
                return;
            string line = hint.Length > 0 ? $"{text}. {hint}." : text + ".";
            if (crew != null && CrewMod.Boarded != null)
                CrewMod.Show(line);
            else if (SceneSingleton<AircraftActionsReport>.i is AircraftActionsReport report && report != null)
                report.ReportText(line, 4f);
        }

        /// <summary>Each missile once. In every flight with a crew so far, the warning on a crew member's PC had all of them twice.</summary>
        private static IEnumerable<Missile> Known(Aircraft aircraft)
        {
            MissileWarning warning = aircraft.GetMissileWarningSystem();
            if (warning == null || warning.knownMissiles == null)
                yield break;
            var had = new HashSet<uint>();
            foreach (Missile missile in warning.knownMissiles)
                if (missile != null && !missile.disabled && had.Add(missile.persistentID.Id))
                    yield return missile;
        }

        /// <summary>Hostile missiles that this player's side sees right now.</summary>
        private static IEnumerable<Missile> OnMap(GameView view)
        {
            foreach (Known one in SideMap.Read(view))
                if (one.Hostile && one.Track == Track.Observed && one.Unit is Missile missile)
                    yield return missile;
        }

        /// <summary>How far off it is by what the player's side knows. When it knows nothing, it goes to the end of the line.</summary>
        private static Threat Of(Missile missile, Aircraft aircraft, FactionHQ? side, bool warned)
        {
            float away = float.MaxValue;
            if (side is object && side.TryGetKnownPosition(missile, out GlobalPosition at))
            {
                GlobalPosition own = aircraft.GlobalPosition();
                away = new Vector3(at.x - own.x, at.y - own.y, at.z - own.z).magnitude;
            }
            // Only these two are thrown off by a jammer in the game.
            MissileSeeker seeker = missile.GetComponentInChildren<MissileSeeker>(true);
            return new Threat(missile.persistentID.Id, away, seeker is ARHSeeker || seeker is SARHSeeker, seeker is IRSeeker, warned);
        }

        private static Unit? Newest(CombatHUD hud)
        {
            List<Unit> targets = hud.GetTargetList();
            return targets != null && targets.Count > 0 ? targets[0] : null;
        }

        /// <summary>The crew system's own rule for it.</summary>
        private static bool IsJammer(WeaponStation? station) => station != null && station.Weapons != null && station.Weapons.Count > 0 && station.Weapons[0] is JammingPod;
    }
}
