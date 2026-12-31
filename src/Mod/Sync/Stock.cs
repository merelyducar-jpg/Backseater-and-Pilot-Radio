using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace CrewSync
{
    /// <summary>Reads and writes one aircraft's resources on this PC.</summary>
    internal static class Stock
    {
        private const float QuietAfter = 1.5f;

        private static readonly AccessTools.FieldRef<PowerSupply, float> Charge = AccessTools.FieldRefAccess<PowerSupply, float>("charge");
        private static readonly AccessTools.FieldRef<PowerSupply, float> Extra = AccessTools.FieldRefAccess<PowerSupply, float>("extraCapacitance");
        private static readonly AccessTools.FieldRef<PowerSupply, Action<PowerSupply>?> ChargeChanged = AccessTools.FieldRefAccess<PowerSupply, Action<PowerSupply>?>("onChargeChanged");
        private static readonly FieldInfo Dispensers = AccessTools.Field(typeof(CountermeasureManager), "countermeasureStations");
        private static readonly Type DispenserStation = AccessTools.Inner(typeof(CountermeasureManager), "CountermeasureStation");
        private static readonly FieldInfo InStation = AccessTools.Field(DispenserStation, "countermeasures");
        private static readonly MethodInfo Recount = AccessTools.Method(DispenserStation, "CountAmmo");

        public static bool TryGetAircraft(uint id, out Aircraft aircraft)
        {
            aircraft = CrewCore.Game.Find(id)!;
            if (aircraft != null && aircraft.disabled)
                aircraft = null!;
            return aircraft != null;
        }

        public static bool TryReadPower(Aircraft aircraft, out float charge, out float shown)
        {
            PowerSupply power = aircraft.GetPowerSupply();
            charge = shown = 0f;
            if (power == null)
                return false;
            charge = Charge(power);
            shown = power.GetCharge();
            return true;
        }

        /// <summary>Sets the charge. The gauges only look when they're told, so they're told when it has moved enough to see.</summary>
        public static void WritePower(Aircraft aircraft, float charge, ref float lastShown)
        {
            PowerSupply power = aircraft.GetPowerSupply();
            if (power == null)
                return;
            Charge(power) = charge;
            if (Math.Abs(charge - lastShown) <= Math.Max(charge, 1f) * 0.002f)
                return;
            lastShown = charge;
            ChargeChanged(power)?.Invoke(power);
        }

        public static SyncStock Read(Aircraft aircraft, bool countermeasuresQuiet)
        {
            var stock = new SyncStock { Aircraft = aircraft.persistentID.Id, Fuel = aircraft.fuelLevel, Quiet = countermeasuresQuiet ? 1u << Messages.CountermeasureBit : 0u };
            PowerSupply power = aircraft.GetPowerSupply();
            if (power != null)
                stock.ExtraCapacity = Extra(power);
            stock.Weapons = aircraft.weaponStations.Select(Rounds).ToArray();
            for (int i = 0; i < aircraft.weaponStations.Count && i < Messages.CountermeasureBit; i++)
                if (IsQuiet(aircraft.weaponStations[i]))
                    stock.Quiet |= 1u << i;
            stock.Countermeasures = DispensersOf(aircraft).Select(list => list.Select(c => c == null ? -1 : c.ammo).ToArray()).ToArray();
            return stock;
        }

        private static int[] Rounds(WeaponStation station) => station.Weapons.Select(w => w == null ? -1 : w.ammo).ToArray();

        private static bool IsQuiet(WeaponStation station) =>
            !station.Reloading && !station.SalvoInProgress && Time.timeSinceLevelLoad - station.LastFiredTime > QuietAfter;

        /// <summary>The game can only be asked to send counts again for guns safely. A missile's count is tied to the missile on the rail.</summary>
        public static bool IsGuns(WeaponStation station) => station.Weapons.Count > 0 && station.Weapons.All(w => w is Gun);

        public static string NameOf(WeaponStation station) => station.WeaponInfo != null ? station.WeaponInfo.weaponName : "station " + station.Number;

        private static List<Countermeasure>[] DispensersOf(Aircraft aircraft) =>
            aircraft.countermeasureManager == null ? Array.Empty<List<Countermeasure>>()
                : ((IEnumerable)Dispensers.GetValue(aircraft.countermeasureManager)).Cast<object>().Select(s => (List<Countermeasure>)InStation.GetValue(s)).ToArray();

        /// <summary>How many are left of one kind of countermeasure.</summary>
        public static int Left(Aircraft aircraft, int station)
        {
            List<Countermeasure>[] all = DispensersOf(aircraft);
            return station < 0 || station >= all.Length ? 0 : all[station].Sum(one => one == null ? 0 : one.ammo);
        }

        /// <summary>Flares and chaff: sets each dispenser's count, and has the game add them up again.</summary>
        public static void WriteCountermeasures(Aircraft aircraft, int station, int[] counts)
        {
            object group = ((IEnumerable)Dispensers.GetValue(aircraft.countermeasureManager)).Cast<object>().ElementAt(station);
            var dispensers = (List<Countermeasure>)InStation.GetValue(group);
            for (int i = 0; i < dispensers.Count; i++)
                if (dispensers[i] != null && counts[i] >= 0)
                    dispensers[i].ammo = counts[i];
            Recount.Invoke(group, new object[] { aircraft });
        }
    }
}
