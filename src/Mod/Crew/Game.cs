using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.Networking;
using UnityEngine;

namespace CrewCore
{
    /// <summary>What the crews need to know about the game's own aircraft and players.</summary>
    internal static class Game
    {
        /// <summary>The Medusa has two back seats, and only the left one is playable: its screens are made for one person.</summary>
        public static bool Open(string vehicle, int seat) => seat >= 0 && !(vehicle == "EW1" && seat > 2);

        /// <summary>What a seat is called.</summary>
        public static string SeatName(string vehicle, int seat) =>
            seat <= 0 ? "PILOT"
            : vehicle == "AttackHelo1" ? "GUNNER"
            : vehicle == "UtilityHelo1" ? "COPILOT"
            : vehicle == "QuadVTOL1" ? seat == 1 ? "COPILOT" : "WSO"
            : vehicle == "CargoJet1" ? seat == 1 ? "COPILOT" : "LOADMASTER"
            : vehicle == "EW1" && seat >= 2 ? "SPECIALIST"
            : seat == 1 ? "WSO" : "SEAT " + (seat + 1);

        public static string SeatName(Aircraft aircraft, int seat) => SeatName(Vehicle(aircraft), seat);

        public static string Vehicle(Aircraft aircraft) => aircraft == null || aircraft.definition == null ? "" : aircraft.definition.jsonKey ?? "";

        public static bool HasSeats(Aircraft aircraft) => aircraft != null && !aircraft.disabled && aircraft.pilots != null && aircraft.pilots.Length > 1;

        public static Aircraft? Find(uint aircraft) =>
            aircraft != 0 && new PersistentID { Id = aircraft }.TryGetUnit(out Unit unit) && unit is Aircraft found && found != null ? found : null;

        public static Player? Me => GameManager.GetLocalPlayer(out Player me) && me != null ? me : null;

        public static uint MyId => Me is Player me ? me.NetId : 0;

        public static Player? PlayerOf(uint player) => player == 0 ? null : UnitRegistry.playerLookup.Values.FirstOrDefault(one => one != null && one.NetId == player);

        public static string NameOf(uint player) => PlayerOf(player) is Player one ? one.GetDisplayName(default) : "";

        /// <summary>The aircraft this player flies, or null.</summary>
        public static Aircraft? Own => GameManager.GetLocalAircraft(out Aircraft own) && own != null && !own.disabled ? own : null;

        /// <summary>On the ground, or on a ship that takes it along, and slow enough to climb aboard.</summary>
        public static bool CanBoard(Aircraft aircraft) => HasSeats(aircraft) && !aircraft.HasEjected() && (aircraft.IsLanded() || (aircraft.radarAlt < 12f && aircraft.speed < 8f));

        private static readonly Dictionary<uint, (float At, List<Fitted> Jobs)> Known = new Dictionary<uint, (float, List<Fitted>)>();

        /// <summary>Everything in this aircraft that can be handed to somebody. Looked up once a second at most.</summary>
        public static List<Fitted> JobsOf(Aircraft aircraft)
        {
            uint id = aircraft.persistentID.Id;
            if (Known.TryGetValue(id, out (float At, List<Fitted> Jobs) known) && Time.unscaledTime - known.At < 1f)
                return known.Jobs;
            var jobs = new List<Fitted> { new Fitted(Job.Flight, "FLIGHT") };
            if (aircraft.countermeasureManager != null && aircraft.countermeasureManager.StationCount > 0)
                jobs.Add(new Fitted(Job.Flares, "COUNTERMEASURES"));
            if (aircraft.weaponStations.Exists(IsJammer))
                jobs.Add(new Fitted(Job.Jammer, "JAMMER"));
            if (aircraft.radar != null)
                jobs.Add(new Fitted(Job.Radar, "RADAR"));
            foreach (WeaponStation station in aircraft.weaponStations)
                // Cargo and sling loads stay the pilot's: nobody else can let them go yet.
                if (station != null && station.Weapons.Count > 0 && !IsJammer(station) && station.Number < 200 && !station.Cargo && (station.WeaponInfo == null || !station.WeaponInfo.sling))
                    jobs.Add(new Fitted(Job.Weapon(station.Number), NameOf(station), station.HasTurret()));
            if (Known.Count > 60)
                Known.Clear();
            Known[id] = (Time.unscaledTime, jobs);
            return jobs;
        }

        public static bool IsJammer(WeaponStation station) => station != null && station.Weapons.Count > 0 && station.Weapons.TrueForAll(one => one is JammingPod);

        /// <summary>The job that a weapon station belongs to.</summary>
        public static byte JobOf(WeaponStation station) => IsJammer(station) ? Job.Jammer : Job.Weapon(station.Number);

        public static string NameOf(WeaponStation station)
        {
            WeaponInfo info = station.WeaponInfo;
            string name = info == null ? "" : !string.IsNullOrWhiteSpace(info.shortName) ? info.shortName : info.weaponName;
            return CrewStations.Letters.Plain(name, "WEAPON " + (station.Number + 1), 22).ToUpperInvariant();
        }

        public static WeaponStation? StationOf(Aircraft aircraft, byte number) => aircraft.weaponStations.Find(one => one != null && one.Number == number);
    }
}
