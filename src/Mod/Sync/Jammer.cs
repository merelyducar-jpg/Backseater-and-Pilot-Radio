using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace CrewSync
{
    /// <summary>
    /// Has the jamming pods do what a crew member's page says, on the PC that flies the aircraft and on the host. It fires them
    /// the way the crew's own trigger does, by the game's own call and for the same person only. What's
    /// new is that it goes on without a finger on the trigger, and that each pod can have a target of its own.
    /// </summary>
    internal static class Jammer
    {
        /// <summary>A pod that was last fired longer ago than this isn't jamming any more.</summary>
        private const float Lately = 0.4f;

        private static readonly Dictionary<uint, JamOrder> Orders = new Dictionary<uint, JamOrder>();

        /// <summary>For as long as there's an order: the target each pod has to have, whatever else is told to it. Also while the switch is off, so a finger on the trigger jams the same targets.</summary>
        private static readonly Dictionary<Weapon, Unit> Assigned = new Dictionary<Weapon, Unit>();

        /// <summary>When each pod was last fired on this PC, in which frame, and at what.</summary>
        private static readonly Dictionary<Weapon, (float At, int Frame, uint Target)> Shots = new Dictionary<Weapon, (float, int, uint)>();

        private static readonly Dictionary<uint, Repeated> Told = new Dictionary<uint, Repeated>();
        private static readonly Dictionary<uint, string> Said = new Dictionary<uint, string>();
        private static readonly Kept Splits = new Kept();

        /// <summary>The game has the two calls that this needs. Without them everything else of CrewSync goes on.</summary>
        public static bool Works { get; private set; }

        public static void Patch(Harmony harmony)
        {
            harmony.CreateClassProcessor(typeof(EachPodItsOwn)).Patch();
            Works = true;
        }

        public static void Forget()
        {
            Orders.Clear();
            Assigned.Clear();
            Shots.Clear();
            Told.Clear();
            Said.Clear();
            SharedJammer.Forget();
        }

        /// <summary>Whether that person has the jammer of this aircraft now. Asked again on every frame, so the pilot can take it back at any time.</summary>
        public static bool May(uint player, uint id) =>
            player != 0 ? CrewMod.Jams(player, id) : GameManager.GetLocalAircraft(out Aircraft own) && own != null && own.persistentID.Id == id && !(CrewMod.Mine() is Aboard mine && mine.Crew.Length > 0);

        public static void Hear(SyncJam jam, float now)
        {
            if (Works && May(jam.Player, jam.Aircraft))
                Orders[jam.Aircraft] = new JamOrder(jam.Player, jam.On, jam.Targets, now);
        }

        /// <summary>Every frame. After a fault nothing is left half done. The part rests if it goes on, and starts anew after that.</summary>
        public static void Tick(float now)
        {
            try { Run(now); }
            catch
            {
                Orders.Clear();
                Assigned.Clear();
                throw;
            }
        }

        private static void Run(float now)
        {
            Assigned.Clear();
            if (Orders.Count == 0)
                return;
            foreach (KeyValuePair<uint, JamOrder> entry in Orders.ToArray())
            {
                if (!entry.Value.Holds(now) || !May(entry.Value.Player, entry.Key) || !Stock.TryGetAircraft(entry.Key, out Aircraft aircraft))
                {
                    Orders.Remove(entry.Key);
                    if (Said.ContainsKey(entry.Key))
                        Say(entry.Key, "over");
                    continue;
                }
                List<WeaponStation> stations = aircraft.weaponStations.Where(IsJammer).ToList();
                List<Weapon> pods = stations.SelectMany(station => station.Weapons).Where(pod => pod != null).ToList();
                List<Unit> targets = entry.Value.Targets.Select(Find).Where(unit => unit != null).Select(unit => unit!).ToList();
                for (int i = 0; i < pods.Count && targets.Count > 0; i++)
                    Assigned[pods[i]] = targets[Pods.Share(i, targets.Count)];
                if (entry.Value.On && targets.Count > 0)
                    Jam(aircraft, stations, pods, targets[0], Pods.Share(1, targets.Count) > 0 && pods.Count > 1, now);
                if (!aircraft.LocalSim)
                    continue;
                uint[] doing = pods.Take(Messages.MostPods).Select(pod => Doing(pod, now)).ToArray();
                if (!Told.TryGetValue(entry.Key, out Repeated told))
                    Told[entry.Key] = told = new Repeated(0.15f, 1f);
                if (told.Due(entry.Value.On, doing, now))
                    Sync.Tell(new SyncJammed { Aircraft = entry.Key, Pods = doing });
                Say(entry.Key, !entry.Value.On ? "off" : targets.Count == 0 ? "on, without a target" : $"on, {pods.Count} pods for {Mathf.Min(targets.Count, pods.Count)} targets");
            }
        }

        /// <param name="first">For the game's call, which wants one target. Each pod takes its own instead.</param>
        /// <param name="split">They have different ones.</param>
        private static void Jam(Aircraft aircraft, List<WeaponStation> stations, List<Weapon> pods, Unit first, bool split, float now)
        {
            foreach (Weapon pod in pods)
            {
                bool same = pod.GetTarget() == Assigned[pod];
                if (!same)
                    pod.SetTarget(Assigned[pod]);
                if (split && Splits.Look(same, now) is string kept)
                    Plugin.Log.LogInfo($"Jammer split: {kept}, {(aircraft.LocalSim ? "on the PC that flies" : "on the host")}.");
            }
            if (!aircraft.LocalSim)
                return;
            foreach (WeaponStation station in stations)
                if (station.Ready())
                    CrewMod.ForCrew(() => station.Fire(aircraft, first));
        }

        /// <summary>The crew system's own rule for it.</summary>
        private static bool IsJammer(WeaponStation station) => station != null && station.Weapons != null && station.Weapons.Count > 0 && station.Weapons[0] is JammingPod;

        private static Unit? Find(uint id) => id != 0 && UnitRegistry.TryGetUnit(new PersistentID { Id = id }, out Unit unit) && unit != null && !unit.disabled ? unit : null;

        private static uint Doing(Weapon pod, float now) => Shots.TryGetValue(pod, out (float At, int Frame, uint Target) shot) && now - shot.At <= Lately ? shot.Target : 0;

        private static void Say(uint aircraft, string what)
        {
            if (Said.TryGetValue(aircraft, out string last) && last == what)
                return;
            Said[aircraft] = what;
            Plugin.Log.LogInfo($"Jammer by the page: {what}.");
        }

        /// <summary>
        /// Whatever tells a pod its target or fires it, during an order it's the pod's own target, and only once a frame: a
        /// finger on the trigger at the same time doesn't make it jam twice.
        /// </summary>
        [HarmonyPatch(typeof(JammingPod))]
        private static class EachPodItsOwn
        {
            [HarmonyPrefix, HarmonyPatch(nameof(JammingPod.SetTarget))]
            private static void Target(JammingPod __instance, ref Unit __0)
            {
                if (Assigned.TryGetValue(__instance, out Unit own) && own != null)
                    __0 = own;
            }

            [HarmonyPrefix, HarmonyPatch(nameof(JammingPod.Fire))]
            private static bool Fire(JammingPod __instance, ref Unit __1)
            {
                bool ordered = Assigned.TryGetValue(__instance, out Unit own) && own != null;
                if (ordered)
                    __1 = own!;
                int frame = Time.frameCount;
                if (ordered && Shots.TryGetValue(__instance, out (float At, int Frame, uint Target) last) && last.Frame == frame)
                    return false;
                if (Shots.Count > 64)
                    Shots.Clear();
                Shots[__instance] = (Time.unscaledTime, frame, __1 == null ? 0 : __1.persistentID.Id);
                return true;
            }
        }
    }
}
