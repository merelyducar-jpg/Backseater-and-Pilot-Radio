using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace CrewCore
{
    /// <summary>
    /// The crew's guns, weapons, countermeasures and stick, on the PC that flies the aircraft. The game only fires and steers there.
    /// Aiming a turret for somebody else, and firing a station with a list of targets that isn't the pilot's, go the way that
    /// Multicrew Nuclear Option does it (by bslie, after SimpleWSO by ItsBongus, both in the public domain).
    /// </summary>
    internal static class CrewArms
    {
        private const float VectorEvery = 0.2f;

        private static readonly AccessTools.FieldRef<Turret, Unit> TurretTarget = AccessTools.FieldRefAccess<Turret, Unit>("target");
        private static readonly AccessTools.FieldRef<Turret, WeaponStation> TurretStation = AccessTools.FieldRefAccess<Turret, WeaponStation>("currentWeaponStation");
        private static readonly MethodInfo Swing = AccessTools.Method(typeof(Turret), "AimTurret", new[] { typeof(Vector3) });

        /// <summary>Turrets that somebody else's hands are on now.</summary>
        private static readonly HashSet<Turret> Manned = new HashSet<Turret>();
        private static readonly Dictionary<(uint, byte), float> Sent = new Dictionary<(uint, byte), float>();
        private static readonly HashSet<WeaponStation> Salvos = new HashSet<WeaponStation>();
        /// <summary>Stations with a turret that are the crew's now, whether somebody has them picked or not.</summary>
        private static readonly HashSet<WeaponStation> Theirs = new HashSet<WeaponStation>();
        private static readonly Dictionary<uint, bool> Flaring = new Dictionary<uint, bool>();
        /// <summary>The last target that was sent for each turret, and when. The game only takes a few of those a second.</summary>
        private static readonly Dictionary<Turret, (uint Target, float At)> Pointed = new Dictionary<Turret, (uint, float)>();
        private static int _allowed, _run;
        private static Aircraft? _on;
        private static float _nextSkip;

        /// <summary>The shot or the aim that's just being made is a crew member's own.</summary>
        public static bool Allowed => _allowed > 0;

        /// <summary>A crew member holds the countermeasures' key now.</summary>
        public static bool Flares => Flaring.ContainsValue(true);

        /// <summary>Null when this version of the game has everything that's needed.</summary>
        public static string? Missing => Swing == null ? "Turret.AimTurret" : null;

        /// <summary>The crew aboard this player's own aircraft, with the aircraft. Null without anybody aboard.</summary>
        public static Crew? Aboard(out Aircraft aircraft)
        {
            aircraft = null!;
            if (!(CrewNet.Mine is Crew crew) || crew.Pilot != Game.MyId || !(Game.Find(crew.Aircraft) is Aircraft own) || own.disabled || !own.LocalSim)
                return null;
            aircraft = own;
            return crew;
        }

        /// <summary>Whether a crew member has that station, so the pilot's own trigger and weapon keys leave it alone.</summary>
        public static bool IsCrews(Aircraft aircraft, WeaponStation station) =>
            aircraft != null && station != null && CrewNet.Of(aircraft.persistentID.Id) is Crew crew && crew.HolderOf(Game.JobOf(station)) > 0;

        /// <summary>Who has picked this station and runs it, on the pilot's PC.</summary>
        private static bool TryGunner(Crew crew, WeaponStation station, out uint gunner, out Hands hands)
        {
            float now = Time.unscaledTime;
            foreach (uint member in crew.Members)
                if (CrewNet.Hands.TryGet(member, now, out hands) && hands.Station == station.Number && crew.Runs(member, Game.JobOf(station)))
                {
                    gunner = member;
                    return true;
                }
            gunner = 0;
            hands = default;
            return false;
        }

        /// <summary>Every physics step on the pilot's PC.</summary>
        public static void Tick()
        {
            if (!(Aboard(out Aircraft aircraft) is Crew crew))
            {
                if (_on is Aircraft)
                    Forget();
                return;
            }
            if (!ReferenceEquals(aircraft, _on))
            {
                Forget();
                _on = aircraft;
            }
            var manned = new HashSet<Turret>();
            foreach (WeaponStation station in aircraft.weaponStations)
            {
                if (station == null || !TryGunner(crew, station, out uint gunner, out Hands hands))
                    continue;
                List<Unit> targets = Units(CrewNet.TargetsOf(gunner, crew.Aircraft));
                Unit? first = targets.Count > 0 ? targets[0] : null;
                if (station.HasTurret())
                {
                    foreach (Turret turret in station.Turrets)
                        if (turret != null)
                            manned.Add(turret);
                    Aim(aircraft, station, first, Look(aircraft, hands), true);
                }
                if (hands.Fire)
                    Mod.Try("A crew member's weapon " + station.Number, () => Fire(aircraft, station, first, targets, gunner));
            }
            foreach (Turret turret in Manned)
                if (turret != null && !manned.Contains(turret))
                    Release(aircraft, turret);
            Manned.Clear();
            Manned.UnionWith(manned);
            Back(aircraft);
            Countermeasures(aircraft, crew);
            Skip(aircraft);
        }

        /// <summary>A turret that nobody's hands are on any more: without their last target, and the pilot's again if they have it picked.</summary>
        private static void Release(Aircraft aircraft, Turret turret)
        {
            Pointed.Remove(turret);
            TurretTarget(turret) = null!;
            turret.SetManual(false);
            WeaponStation station = aircraft.weaponStations.Find(one => one != null && one.Turrets != null && one.Turrets.Contains(turret));
            if (station == null)
                return;
            foreach (Weapon weapon in station.Weapons)
                if (weapon != null)
                    weapon.SetTarget(null!);
            if (ReferenceEquals(aircraft.weaponManager.currentWeaponStation, station) && !IsCrews(aircraft, station))
                station.SetStationActive(aircraft, true);
        }

        /// <summary>
        /// What the crew no longer has is the pilot's again as if it had never been away: under their hands if they have it picked, and
        /// with the game's own gunner if not.
        /// </summary>
        private static void Back(Aircraft aircraft)
        {
            foreach (WeaponStation station in aircraft.weaponStations)
                if (station != null && station.HasTurret())
                {
                    if (IsCrews(aircraft, station))
                        Theirs.Add(station);
                    else if (Theirs.Remove(station))
                        station.SetStationActive(aircraft, ReferenceEquals(aircraft.weaponManager.currentWeaponStation, station));
                }
        }

        /// <summary>The pilot had something picked that's a crew member's now: on to the next that's still theirs, if there is one.</summary>
        private static void Skip(Aircraft aircraft)
        {
            if (Time.unscaledTime < _nextSkip)
                return;
            _nextSkip = Time.unscaledTime + 0.5f;
            WeaponStation now = aircraft.weaponManager.currentWeaponStation;
            if (now != null && IsCrews(aircraft, now) && aircraft.weaponStations.Exists(one => one != null && one.Weapons.Count > 0 && !IsCrews(aircraft, one)))
                aircraft.weaponManager.NextWeaponStation();
        }

        /// <summary>This turret goes where a crew member looks now, so the game mustn't turn it as well. With a target locked it does that, and does it better.</summary>
        public static bool ByHand(Turret turret) => Manned.Contains(turret) && TurretTarget(turret) == null;

        public static Vector3 Look(Aircraft aircraft, Hands hands)
        {
            var way = new Vector3(hands.X, hands.Y, hands.Z);
            return aircraft.transform.TransformDirection(way.sqrMagnitude < 0.01f ? Vector3.forward : way.normalized);
        }

        /// <summary>
        /// Points a station's turrets: at the target, which the game then follows by itself with lead and all, or without one where
        /// the gunner looks.
        /// </summary>
        /// <param name="flown">This PC flies the aircraft, so the others have to hear of it.</param>
        public static void Aim(Aircraft aircraft, WeaponStation station, Unit? target, Vector3 way, bool flown)
        {
            byte index = 0;
            foreach (Turret turret in station.Turrets)
            {
                if (turret == null)
                {
                    index++;
                    continue;
                }
                turret.SetManual(true);
                TurretStation(turret) = station;
                if (TurretTarget(turret) != target)
                {
                    if (target == null)
                        TurretTarget(turret) = null!;
                    uint id = target == null ? 0 : target.persistentID.Id;
                    if (flown && (!Pointed.TryGetValue(turret, out (uint Target, float At) sent) || sent.Target != id || Time.unscaledTime - sent.At >= 0.5f))
                    {
                        Pointed[turret] = (id, Time.unscaledTime);
                        aircraft.SetStationTurretTarget(station.Number, index, target == null ? PersistentID.None : target.persistentID);
                    }
                    else if (flown)
                    {
                        // On its way. Until it's back the turret stays as it is.
                    }
                    else
                        turret.SetTarget(target == null ? PersistentID.None : target.persistentID, station.Number);
                }
                if (target == null)
                {
                    turret.SetVector(way);
                    Swing.Invoke(turret, new object[] { way });
                }
                index++;
            }
            foreach (Weapon weapon in station.Weapons)
                if (weapon != null)
                    weapon.SetTarget(target!);
            if (target != null)
                return;
            station.SetTurretVector(way);
            (uint, byte) key = (aircraft.persistentID.Id, station.Number);
            if (!flown || (Sent.TryGetValue(key, out float at) && Time.unscaledTime - at < VectorEvery))
                return;
            Sent[key] = Time.unscaledTime;
            _allowed++;
            try { aircraft.SetTurretVector(station.Number, way); }
            finally { _allowed--; }
        }

        private static void Fire(Aircraft aircraft, WeaponStation station, Unit? target, List<Unit> targets, uint gunner)
        {
            WeaponInfo info = station.WeaponInfo;
            if (info == null || info.sling || station.Cargo || !station.Ready())
                return;
            // A station with a gun on each side, such as the Ibis's, holds back the side that can't see the target by itself.
            bool sides = info.gun && station.Turrets.Count > 1;
            if (!sides && station.SafetyIsOn(aircraft))
                return;
            if (info.gun || info.fireInterval == 0f)
            {
                foreach (Weapon weapon in station.Weapons)
                    if (weapon != null)
                    {
                        weapon.SetTarget(target!);
                        if (info.gun && !sides)
                            weapon.Safety = false;
                    }
                Allow(() => station.Fire(aircraft, target!));
                return;
            }
            if (targets.Count <= 1)
                Launch(aircraft, station, target);
            else if (!station.SalvoInProgress)
            {
                station.SalvoInProgress = true;
                Salvos.Add(station);
                Mod.Run(Salvo(aircraft, station, targets, info.fireInterval * 1.1f, _run, gunner));
            }
        }

        /// <summary>One missile for each target, one after the other, as the game does it for the pilot.</summary>
        private static IEnumerator Salvo(Aircraft aircraft, WeaponStation station, List<Unit> targets, float every, int run, uint gunner)
        {
            try
            {
                foreach (Unit target in targets)
                {
                    if (run != _run || aircraft == null || aircraft.disabled || !(CrewNet.Of(aircraft.persistentID.Id) is Crew crew && crew.Runs(gunner, Game.JobOf(station))))
                        break;
                    if (target != null && !target.disabled && station.Ready() && !station.SafetyIsOn(aircraft))
                        Launch(aircraft, station, target);
                    yield return new WaitForSeconds(every);
                }
            }
            finally
            {
                if (run == _run)
                {
                    station.SalvoInProgress = false;
                    Salvos.Remove(station);
                }
            }
        }

        private static void Launch(Aircraft aircraft, WeaponStation station, Unit? target)
        {
            foreach (Weapon weapon in station.Weapons)
                if (weapon != null)
                    weapon.SetTarget(target!);
            Allow(() => station.LaunchMount(aircraft, target!, aircraft.GlobalPosition() + aircraft.transform.forward * 50000f));
        }

        /// <summary>A shot that a crew member makes on this PC by another way, such as the jammer's page.</summary>
        public static void AsCrew(Action shot) => Allow(shot);

        private static void Allow(Action shot)
        {
            _allowed++;
            try { shot(); }
            finally { _allowed--; }
        }

        private static void Countermeasures(Aircraft aircraft, Crew crew)
        {
            float now = Time.unscaledTime;
            // Whoever held the key has gone, perhaps in the middle of it.
            foreach (uint gone in Flaring.Keys.Where(one => crew.SeatOf(one) <= 0).ToList())
            {
                if (Flaring[gone])
                    Allow(() => aircraft.Countermeasures(false, aircraft.countermeasureManager.activeIndex));
                Flaring.Remove(gone);
            }
            foreach (uint member in crew.Members.OrderBy(one => crew.Runs(one, Job.Flares)))
            {
                bool had = Flaring.TryGetValue(member, out bool was) && was;
                bool wants = crew.Runs(member, Job.Flares) && CrewNet.Hands.TryGet(member, now, out Hands hands) && hands.Flares;
                if (wants)
                {
                    CrewNet.Hands.TryGet(member, now, out hands);
                    byte kind = hands.Kind < aircraft.countermeasureManager.StationCount ? hands.Kind : (byte)0;
                    if (aircraft.countermeasureManager.activeIndex != kind)
                        aircraft.countermeasureManager.activeIndex = kind;
                }
                if (wants == had)
                    continue;
                Flaring[member] = wants;
                Allow(() => aircraft.Countermeasures(wants, aircraft.countermeasureManager.activeIndex));
            }
        }

        /// <summary>What the crew member who has the stick does with it, on the pilot's PC.</summary>
        public static bool TryStick(Aircraft aircraft, out Hands stick)
        {
            stick = default;
            return CrewNet.Of(aircraft.persistentID.Id) != null && Aboard(out Aircraft own) is Crew crew && ReferenceEquals(own, aircraft) && crew.HolderOf(Job.Flight) is int seat && seat > 0
                && CrewNet.Hands.TryGet(crew.Seats[seat], Time.unscaledTime, out stick) && stick.Flies;
        }

        public static List<Unit> Units(IEnumerable<uint> ids)
        {
            var units = new List<Unit>();
            foreach (uint id in ids)
                if (new PersistentID { Id = id }.TryGetUnit(out Unit unit) && unit != null && !unit.disabled)
                    units.Add(unit);
            return units;
        }

        public static void Forget()
        {
            _run++;
            Aircraft? on = _on;
            _on = null;
            if (on != null && !on.disabled)
            {
                foreach (Turret turret in Manned)
                    if (turret != null)
                        Release(on, turret);
                Back(on);
                if (Flares && on.countermeasureManager != null)
                    Allow(() => on.Countermeasures(false, on.countermeasureManager.activeIndex));
            }
            Manned.Clear();
            Theirs.Clear();
            Pointed.Clear();
            foreach (WeaponStation station in Salvos.ToList())
                station.SalvoInProgress = false;
            Salvos.Clear();
            Sent.Clear();
            Flaring.Clear();
        }
    }
}
