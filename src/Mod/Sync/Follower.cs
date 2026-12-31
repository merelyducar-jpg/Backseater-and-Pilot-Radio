using System;
using UnityEngine;

namespace CrewSync
{
    /// <summary>One aircraft that another PC simulates, kept level with that PC.</summary>
    internal sealed class Follower
    {
        private const float ReportEvery = 10f;

        private readonly uint _id;
        private readonly RemoteLevel _charge = new RemoteLevel();
        private readonly Mismatch _weapons = new Mismatch(), _dispensers = new Mismatch(), _fuel = new Mismatch();
        private float _lastShown = float.NaN, _heardShown, _nextReport, _triggerAt = float.NegativeInfinity;
        private int _updates;
        private float _comparedAt = float.NegativeInfinity;
        private bool _following, _toldCapacity;

        public readonly CrewStations.Guard Safe = new CrewStations.Guard(int.MaxValue - 1);

        public Follower(uint id) => _id = id;

        public void Hear(SyncPower power, float now)
        {
            if (!Stock.TryGetAircraft(_id, out Aircraft aircraft) || aircraft.LocalSim || !Stock.TryReadPower(aircraft, out _, out float shown))
                return;
            if (!_charge.Hear(power.Charge, power.Sequence, now))
                return;
            if (!_following)
            {
                Plugin.Log.LogInfo($"Power: this PC had {shown:0.###}, the pilot's PC has {power.Shown:0.###}. Following the pilot's from here on.");
                _following = true;
                _nextReport = now + ReportEvery;
            }
            _heardShown = power.Shown;
            _updates++;
        }

        /// <summary>Every frame and every physics step, because this PC's own simulation keeps moving the charge.</summary>
        public void Apply(float now)
        {
            if (!Stock.TryGetAircraft(_id, out Aircraft aircraft))
                return;
            if (aircraft.countermeasureTrigger)
                _triggerAt = now;
            if (!_following)
                return;
            // After a takeover this PC is the one that decides, and starts from the level it just followed.
            if (aircraft.LocalSim || !_charge.TryGet(now, out float charge))
            {
                Plugin.Log.LogInfo(aircraft.LocalSim ? "Power: this PC flies the aircraft now." : "Power: no updates any more. This PC goes by its own estimate.");
                _following = false;
                return;
            }
            Stock.WritePower(aircraft, charge, ref _lastShown);
            if (now < _nextReport || !Stock.TryReadPower(aircraft, out _, out float shown))
                return;
            _nextReport = now + ReportEvery;
            Plugin.Log.LogInfo($"Power: here {shown:0.###}, pilot's PC {_heardShown:0.###}, {_updates} updates in {ReportEvery:0} s.");
            _updates = 0;
        }

        /// <summary>Compares the counts and corrects what stays different.</summary>
        /// <returns>The gun stations whose counts the host should send again.</returns>
        public uint Compare(SyncStock theirs, float now, bool isHost)
        {
            // After a pause of the line many arrive at once. They're one look at it and not many, or all the tries would be used up in one frame.
            if (now - _comparedAt < 0.5f || !Stock.TryGetAircraft(_id, out Aircraft aircraft) || aircraft.LocalSim)
                return 0;
            _comparedAt = now;
            SyncStock ours = Stock.Read(aircraft, now - _triggerAt > 1.5f);
            uint quiet = ours.Quiet & theirs.Quiet, resend = 0;

            // The game sends the fuel level itself, so this should never find anything. The host's copy is the game's to keep.
            if (_fuel.Check(0, true, Math.Abs(ours.Fuel - theirs.Fuel) <= 0.01f))
            {
                bool correct = !isHost && theirs.Fuel >= 0f && theirs.Fuel <= 1f;
                Plugin.Log.LogWarning($"Fuel: here {ours.Fuel:P1}, pilot's PC {theirs.Fuel:P1}." + (correct ? " Corrected." : ""));
                if (correct)
                    aircraft.fuelLevel = theirs.Fuel;
            }

            for (int i = 0; i < ours.Weapons.Length && i < Messages.CountermeasureBit; i++)
            {
                int[] their = i < theirs.Weapons.Length ? theirs.Weapons[i] : Array.Empty<int>();
                if (!_weapons.Check(i, (quiet & 1u << i) != 0, Counts.Same(ours.Weapons[i], their)))
                    continue;
                WeaponStation station = aircraft.weaponStations[i];
                bool guns = Stock.IsGuns(station) && ours.Weapons[i].Length == their.Length;
                if (guns)
                    resend |= 1u << i;
                Plugin.Log.LogWarning($"Ammunition: {Stock.NameOf(station)} has {Counts.Show(ours.Weapons[i])} here and {Counts.Show(their)} on the pilot's PC."
                    + (guns ? " Having the host send it again." : " Only noted: this kind can't be corrected safely.")
                    + (_weapons.GaveUp(i) ? " That was the last try." : ""));
            }

            for (int i = 0; i < ours.Countermeasures.Length; i++)
            {
                int[] their = i < theirs.Countermeasures.Length ? theirs.Countermeasures[i] : Array.Empty<int>();
                if (!_dispensers.Check(i, (quiet & 1u << Messages.CountermeasureBit) != 0, Counts.Same(ours.Countermeasures[i], their)))
                    continue;
                bool fits = ours.Countermeasures[i].Length == their.Length;
                if (fits)
                    Stock.WriteCountermeasures(aircraft, i, their);
                Plugin.Log.LogWarning($"Countermeasures {i + 1}: {Counts.Show(ours.Countermeasures[i])} here, {Counts.Show(their)} on the pilot's PC." + (fits ? " Corrected." : " Not the same dispensers, so left alone."));
            }

            if (!_toldCapacity && Math.Abs(ours.ExtraCapacity - theirs.ExtraCapacity) > 0.5f)
            {
                _toldCapacity = true;
                Plugin.Log.LogWarning($"Power: extra capacity is {ours.ExtraCapacity:0.#} here and {theirs.ExtraCapacity:0.#} on the pilot's PC, so the gauges can read differently.");
            }
            return resend;
        }
    }
}
