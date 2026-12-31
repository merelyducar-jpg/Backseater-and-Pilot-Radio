using System.Collections;
using HarmonyLib;
using UnityEngine;

namespace CrewCore
{
    /// <summary>
    /// One crew member out of a flying aircraft, alone: the game's own way for one seat, which it goes through seat by seat when
    /// everyone ejects. The canopy stays, because for the game that may be the sign that the whole aircraft is given up. Not from an aircraft where that isn't possible, such as one with a rotor
    /// over the canopy or an escape capsule for all: there they're only gone from their seat.
    /// </summary>
    internal static class CrewExit
    {
        private static readonly AccessTools.FieldRef<Pilot, PilotIndex> Number = AccessTools.FieldRefAccess<Pilot, PilotIndex>("pilotNumber");

        private static bool Alone(string vehicle) => vehicle != "AttackHelo1" && vehicle != "FastBomber1";

        /// <summary>On the host.</summary>
        public static void Out(Aircraft aircraft, int seat)
        {
            if (Game.CanBoard(aircraft) || seat >= aircraft.pilots.Length || !(aircraft.pilots[seat] is Pilot pilot) || pilot == null || pilot.dead || pilot.ejected || !Alone(Game.Vehicle(aircraft)))
                return;
            aircraft.SpawnEjectingPilot(Number(pilot));
            Mod.Log.LogInfo($"One crew member ejected. For the game the aircraft {(aircraft.HasEjected() ? "is given up" : "flies on")}.");
        }

        /// <summary>For whoever left: the way down of the parachute that's nearest to the aircraft, if there is one.</summary>
        public static IEnumerator Watch(Aircraft aircraft)
        {
            Vector3 from = aircraft.transform.position;
            yield return new WaitForSeconds(1.2f);
            CameraStateManager view = SceneSingleton<CameraStateManager>.i;
            if (view == null || SeatView.Aircraft != null || Game.Own != null)
                yield break;
            PilotDismounted? nearest = null;
            foreach (PilotDismounted one in Object.FindObjectsByType<PilotDismounted>(FindObjectsSortMode.None))
                // Never somebody who's dead already. The game's camera hangs on whatever it follows, and lets go when that dies. Tied to somebody after
                // that, it would be cleared away together with them a minute later, and the game has no other.
                if (!one.disabled && (nearest == null || (one.transform.position - from).sqrMagnitude < (nearest.transform.position - from).sqrMagnitude))
                    nearest = one;
            if (nearest == null || (nearest.transform.position - from).magnitude > 1500f)
                yield break;
            view.SetFollowingUnit(nearest);
            view.SwitchState(view.orbitState);
        }
    }
}
