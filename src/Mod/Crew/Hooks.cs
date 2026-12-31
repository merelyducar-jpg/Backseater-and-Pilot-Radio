using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using NuclearOption.PhysicalHUD;
using UnityEngine;

namespace CrewCore
{
    /// <summary>
    /// Where the crews reach into the game. Each one on its own: when an update changes one, the log says which, and what it
    /// means. The ones for a second list of targets on one HUD are after Multicrew Nuclear Option (bslie, public domain).
    /// </summary>
    internal static class Hooks
    {
        /// <summary>Everything that has to be there for crews to work at all, and what's only missed.</summary>
        public static readonly (Type Patch, string What, bool Needed)[] All =
        {
            (typeof(Meeting), "meeting other players", true),
            (typeof(OwnAircraft), "the HUD in a crew seat", true),
            (typeof(StaysAboard), "staying in the crew seat", true),
            (typeof(ShowStation), "weapons on a crew member's HUD", true),
            (typeof(Selecting), "a list of targets for each crew member", true),
            (typeof(ListAdd), "a list of targets for each crew member", true),
            (typeof(ListGet), "a list of targets for each crew member", true),
            (typeof(ListRemove), "a list of targets for each crew member", true),
            (typeof(ListClear), "a list of targets for each crew member", true),
            (typeof(ListSet), "a list of targets for each crew member", true),
            (typeof(ListChanged), "a list of targets for each crew member", true),
            (typeof(FireStation), "handing over weapons", true),
            (typeof(FireSalvo), "handing over weapons", true),
            (typeof(StationActive), "handing over guns", true),
            (typeof(TurretTurns), "handing over guns", true),
            (typeof(StationTargets), "handing over guns", true),
            (typeof(TurretVector), "handing over guns", true),
            (typeof(NextStation), "skipping weapons that the crew has", false),
            (typeof(CountermeasuresKey), "handing over countermeasures", false),
            (typeof(Stick), "handing over the stick", false),
            (typeof(Strain.Own), "sharing the G with the crew", false),
            (typeof(Authority), "the target camera in a crew seat", false),
            (typeof(CrewCam.Step), "the target camera in a crew seat", false),
            (typeof(CrewCam.Whose), "the target camera in a crew seat", false),
            (typeof(PartsStart), "the figures on a crew member's HUD", false),
            (typeof(RotorGauges), "no false alarm of the rotor in a crew seat", false),
            (typeof(AskedAircraft), "the figures on a crew member's HUD", false),
            (typeof(Claimed), "pay for hits on what isn't locked", false),
            (typeof(CrewPay.ForKill), "sharing the pay", false),
        };

        [HarmonyPatch(typeof(NetworkManagerNuclearOption))]
        internal static class Meeting
        {
            [HarmonyPostfix, HarmonyPatch("OnServerStarted")]
            private static void Server(NetworkManagerNuclearOption __instance) => Mod.Try("Meeting other players", () => CrewNet.ServerStarted(__instance.Server));

            [HarmonyPostfix, HarmonyPatch("OnServerAuthenticated")]
            private static void Accepted(INetworkPlayer player) => Mod.Try("Meeting other players", () => CrewNet.PlayerAccepted(player));

            [HarmonyPostfix, HarmonyPatch("ClientStarted")]
            private static void Client(NetworkManagerNuclearOption __instance) => Mod.Try("Meeting other players", () => CrewNet.ClientStarted(__instance.Client));
        }

        /// <summary>For the HUD, the aircraft somebody is crew in is theirs.</summary>
        [HarmonyPatch(typeof(GameManager), nameof(GameManager.IsLocalAircraft), typeof(Aircraft))]
        internal static class OwnAircraft
        {
            private static void Postfix(Aircraft aircraftToCheck, ref bool __result)
            {
                if (!__result && aircraftToCheck != null && ReferenceEquals(aircraftToCheck, SeatView.Aircraft))
                    __result = true;
            }
        }

        /// <summary>The game looks now and then whether there's something better to follow. Not from a seat.</summary>
        [HarmonyPatch(typeof(CameraStateManager), "FollowCheck")]
        internal static class StaysAboard
        {
            private static bool Prefix(CameraStateManager __instance) => SeatView.Aircraft == null || __instance.followingUnit != SeatView.Aircraft;
        }

        private static int _selecting, _binding;

        [HarmonyPatch(typeof(CombatHUD), nameof(CombatHUD.ShowWeaponStation))]
        internal static class ShowStation
        {
            /// <summary>In a crew seat only what this player has picked is shown, whatever the pilot switches to.</summary>
            private static bool Prefix(CombatHUD __instance, WeaponStation weaponStation, out bool __state)
            {
                __state = SeatView.IsHud(__instance);
                if (__state && SeatView.Station != null && !ReferenceEquals(weaponStation, SeatView.Station))
                    return __state = false;
                if (__state)
                    _binding++;
                return true;
            }

            private static void Finalizer(bool __state)
            {
                if (__state && _binding > 0)
                    _binding--;
            }
        }

        [HarmonyPatch]
        internal static class Selecting
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                foreach (string name in new[] { "TargetSelect", nameof(CombatHUD.SelectUnit), nameof(CombatHUD.DeSelectUnit), nameof(CombatHUD.DeselectAll), nameof(CombatHUD.DeselectLast) })
                    yield return AccessTools.Method(typeof(CombatHUD), name) ?? throw new MissingMethodException(nameof(CombatHUD), name);
            }

            private static void Prefix(CombatHUD __instance, out bool __state)
            {
                __state = SeatView.IsHud(__instance);
                if (__state)
                    _selecting++;
            }

            private static void Finalizer(bool __state)
            {
                if (__state && _selecting > 0)
                    _selecting--;
            }
        }

        [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.AddTargetList))]
        internal static class ListAdd
        {
            private static bool Prefix(WeaponManager __instance, Unit target)
            {
                if (_selecting == 0 || !SeatView.IsWeapons(__instance))
                    return true;
                if (target != null && !SeatView.Targets.Contains(target))
                    SeatView.Targets.Insert(0, target);
                return false;
            }
        }

        [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.GetTargetList))]
        internal static class ListGet
        {
            private static bool Prefix(WeaponManager __instance, ref List<Unit> __result)
            {
                if ((_binding + _selecting == 0 && !SeatView.Starting) || !SeatView.IsWeapons(__instance))
                    return true;
                __result = SeatView.Targets;
                return false;
            }
        }

        [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.RemoveTargetList))]
        internal static class ListRemove
        {
            private static bool Prefix(WeaponManager __instance, Unit target)
            {
                if (_selecting == 0 || !SeatView.IsWeapons(__instance))
                    return true;
                SeatView.Targets.Remove(target);
                return false;
            }
        }

        [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.ClearTargetList))]
        internal static class ListClear
        {
            private static bool Prefix(WeaponManager __instance)
            {
                if (_selecting == 0 || !SeatView.IsWeapons(__instance))
                    return true;
                SeatView.Targets.Clear();
                return false;
            }
        }

        /// <summary>The pilot's list as the game sends it. In a crew seat it would replace what this player has on the HUD.</summary>
        [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.SetTargetList))]
        internal static class ListSet
        {
            private static bool Prefix(WeaponManager __instance) => !SeatView.IsWeapons(__instance);
        }

        [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.TargetListChanged))]
        internal static class ListChanged
        {
            private static bool Prefix(WeaponManager __instance) => _selecting == 0 || !SeatView.IsWeapons(__instance);
        }

        /// <summary>By far the most aircraft have no crew, and then nothing else has to be looked up.</summary>
        private static bool Nobody(Aircraft aircraft) => aircraft == null || CrewNet.Of(aircraft.persistentID.Id) == null;

        private static bool Free(Aircraft? aircraft, WeaponStation? station) => CrewArms.Allowed || aircraft == null || station == null || !CrewArms.IsCrews(aircraft, station);

        /// <summary>The pilot's trigger, and the game's own gunner, leave what a crew member has alone.</summary>
        [HarmonyPatch(typeof(WeaponStation), nameof(WeaponStation.Fire), typeof(Unit), typeof(Unit))]
        internal static class FireStation
        {
            /// <summary>Only on the PC that flies the aircraft. On the others this may be a shot from there that's only being shown.</summary>
            private static bool Prefix(WeaponStation __instance, Unit owner) => !(owner is Aircraft aircraft) || !aircraft.LocalSim || Free(aircraft, __instance);
        }

        [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.Fire))]
        internal static class FireSalvo
        {
            private static bool Prefix(WeaponManager __instance, Aircraft ___aircraft) => ___aircraft == null || !___aircraft.LocalSim || Free(___aircraft, __instance.currentWeaponStation);
        }

        [HarmonyPatch(typeof(WeaponStation), nameof(WeaponStation.SetStationActive))]
        internal static class StationActive
        {
            private static bool Prefix(WeaponStation __instance, Aircraft aircraft) => aircraft == null || !aircraft.LocalSim || Free(aircraft, __instance) || !__instance.HasTurret();
        }

        /// <summary>On the pilot's PC. Otherwise the game would turn the same turret a second time in the same step, and towards something else.</summary>
        [HarmonyPatch(typeof(Turret), "FixedUpdate")]
        internal static class TurretTurns
        {
            private static bool Prefix(Turret __instance) => !CrewArms.ByHand(__instance);
        }

        [HarmonyPatch(typeof(Aircraft), nameof(Aircraft.SetStationTargets))]
        internal static class StationTargets
        {
            private static bool Prefix(Aircraft __instance, byte stationIndex) => Nobody(__instance) || Free(__instance, Game.StationOf(__instance, stationIndex));
        }

        [HarmonyPatch(typeof(Aircraft), nameof(Aircraft.SetTurretVector))]
        internal static class TurretVector
        {
            private static bool Prefix(Aircraft __instance, byte weaponStationIndex) => Nobody(__instance) || Free(__instance, Game.StationOf(__instance, weaponStationIndex));
        }

        /// <summary>The pilot's weapon keys go past what the crew has.</summary>
        [HarmonyPatch(typeof(WeaponManager))]
        internal static class NextStation
        {
            private static bool _again;

            [HarmonyPostfix, HarmonyPatch(nameof(WeaponManager.NextWeaponStation))]
            private static void Next(WeaponManager __instance, Aircraft ___aircraft) => Past(__instance, ___aircraft, __instance.NextWeaponStation);

            [HarmonyPostfix, HarmonyPatch(nameof(WeaponManager.PreviousWeaponStation))]
            private static void Previous(WeaponManager __instance, Aircraft ___aircraft) => Past(__instance, ___aircraft, __instance.PreviousWeaponStation);

            private static void Past(WeaponManager weapons, Aircraft aircraft, Action on)
            {
                if (_again || aircraft == null || !GameManager.IsLocalAircraft(aircraft) || SeatView.Aircraft != null)
                    return;
                _again = true;
                try
                {
                    for (int i = 0; i < aircraft.weaponStations.Count && weapons.currentWeaponStation != null && CrewArms.IsCrews(aircraft, weapons.currentWeaponStation); i++)
                        on();
                }
                finally { _again = false; }
            }
        }

        [HarmonyPatch(typeof(Aircraft), nameof(Aircraft.Countermeasures))]
        internal static class CountermeasuresKey
        {
            /// <summary>Letting go works for the pilot too, so nothing is left running when the crew member gets them in the middle of it. Only not while that one holds them.</summary>
            private static bool Prefix(Aircraft __instance, bool active) =>
                CrewArms.Allowed || !(CrewNet.Of(__instance.persistentID.Id) is Crew crew) || crew.HolderOf(Job.Flares) == 0 || (!active && !CrewArms.Flares);
        }

        /// <summary>Just before the game works the controls: the stick of whoever flies.</summary>
        [HarmonyPatch(typeof(Aircraft), nameof(Aircraft.FilterInputs))]
        internal static class Stick
        {
            private static void Prefix(Aircraft __instance)
            {
                if (!CrewArms.TryStick(__instance, out Hands stick))
                    return;
                ControlInputs inputs = __instance.GetInputs();
                (inputs.pitch, inputs.roll, inputs.yaw, inputs.throttle, inputs.brake, inputs.customAxis1) = (stick.Pitch, stick.Roll, stick.Yaw, stick.Throttle, stick.Brake, stick.Axis);
                // The pilot's own lever goes along, so the engines stay as they are when they take the stick back.
                StickReader.Follow(__instance, stick);
            }
        }

        [HarmonyPatch(typeof(NetworkIdentity), nameof(NetworkIdentity.HasAuthority), MethodType.Getter)]
        internal static class Authority
        {
            private static void Postfix(ref bool __result)
            {
                if (SeatView.Starting)
                    __result = true;
            }
        }

        /// <summary>
        /// Only the PC that flies a helicopter works out how fast its rotor turns. Everywhere else it seems to stand still, and in a crew seat the
        /// gauge would show that, tell them to reduce the collective, and sound the alarm all the time. So it isn't there.
        /// </summary>
        [HarmonyPatch]
        internal static class RotorGauges
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                foreach (Type gauge in new[] { typeof(RPMGauge), typeof(PhysicalRPMGauge), typeof(VRSWarning) })
                    yield return AccessTools.Method(gauge, "Refresh") ?? throw new MissingMethodException(gauge.Name, "Refresh");
            }

            private static bool Prefix(MonoBehaviour __instance)
            {
                if (SeatView.Aircraft == null || Game.Own != null)
                    return true;
                if (__instance.gameObject.activeSelf)
                    __instance.gameObject.SetActive(false);
                return false;
            }
        }

        /// <summary>
        /// The parts of the HUD look for the player's own aircraft once, as they start. A crew member has none, so for that moment, and
        /// for these parts only, it's the one they sit in.
        /// </summary>
        [HarmonyPatch]
        internal static class PartsStart
        {
            internal static int Asking;

            private static IEnumerable<MethodBase> TargetMethods()
            {
                foreach (Type part in new[] { typeof(HUDAppManager), typeof(PhysicalHUDAppManager), typeof(PylonIndicator), typeof(EngineTelemetry), typeof(RadarWarning), typeof(HeadMountedDisplay), typeof(MFDAppManager) })
                    yield return AccessTools.DeclaredMethod(part, "Start") ?? throw new MissingMethodException(part.Name, "Start");
            }

            private static void Prefix(out bool __state)
            {
                __state = SeatView.Aircraft != null;
                if (__state)
                    Asking++;
            }

            private static void Finalizer(bool __state)
            {
                if (__state && Asking > 0)
                    Asking--;
            }
        }

        [HarmonyPatch(typeof(GameManager), nameof(GameManager.GetLocalAircraft))]
        internal static class AskedAircraft
        {
            private static void Postfix(ref Aircraft localAircraft, ref bool __result)
            {
                if (PartsStart.Asking == 0 || (__result && localAircraft != null) || !(SeatView.Aircraft is Aircraft aircraft))
                    return;
                localAircraft = aircraft;
                __result = true;
            }
        }

        [HarmonyPatch(typeof(Unit), "UserCode_CmdClaimHit_-1122942669")]
        internal static class Claimed
        {
            private static void Postfix(Unit __instance, PersistentID hitID, byte weaponStationIndex)
            {
                if (__instance is Aircraft aircraft)
                    Mod.Try("Sharing the pay", () => CrewPay.Hit(aircraft, hitID.Id, weaponStationIndex));
            }
        }
    }
}
