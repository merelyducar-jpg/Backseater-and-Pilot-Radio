using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace CrewCore
{
    /// <summary>
    /// Host only. The game pays a kill to the pilot, whoever aboard fired. Here it's remembered what each crew member fires at. Of a
    /// kill among those, if the host has switched sharing on, the pilot gets their share from the settings, and the rest is split evenly over the whole crew: also the one at
    /// the jammer or the radar had a part in it. Nothing is made or lost by it.
    /// </summary>
    internal static class CrewPay
    {
        /// <summary>Seconds a shot at something counts for. A missile can be under way for a while.</summary>
        private const float Counts = 90f;

        /// <summary>One shot of the crew's, with everybody who was aboard. By the pilot and not by the aircraft, which may be lost before it hits.</summary>
        private readonly struct Shot
        {
            public readonly uint Member;
            public readonly uint[] Crew;
            public readonly float At;

            public Shot(uint member, uint[] crew, float at) { Member = member; Crew = crew; At = at; }
        }

        private static readonly Dictionary<(uint Pilot, uint Target), Shot> Shots = new Dictionary<(uint, uint), Shot>();
        private static bool _paying;

        /// <summary>For a new match, where the players' numbers start again.</summary>
        public static void Forget() => Shots.Clear();

        /// <summary>From a crew member's hands as they pass through the host.</summary>
        public static void Note(Crew crew, uint member, Hands hands)
        {
            if (!hands.Fire || hands.Station == Hands.NoStation || !(Game.Find(crew.Aircraft) is Aircraft aircraft) || !(Game.StationOf(aircraft, hands.Station) is WeaponStation station) || !crew.Runs(member, Game.JobOf(station)))
                return;
            uint[] targets = CrewNet.TargetsOf(member, crew.Aircraft);
            // Only missiles go to one target after the other. Anything else is at the first, and the rest may be the pilot's to shoot.
            bool each = station.WeaponInfo != null && !station.WeaponInfo.gun && station.WeaponInfo.fireInterval != 0f;
            for (int i = 0; i < targets.Length && (i == 0 || each); i++)
                // Only what there is. A made-up number would fill this up.
                if (UnitRegistry.TryGetUnit(new PersistentID { Id = targets[i] }, out _))
                    Keep(crew, member, targets[i]);
        }

        /// <summary>A bullet of theirs that hit something they hadn't locked.</summary>
        public static void Hit(Aircraft from, uint target, byte station)
        {
            if (target != 0 && CrewNet.Of(from.persistentID.Id) is Crew crew && Game.StationOf(from, station) is WeaponStation gun && crew.HolderOf(Game.JobOf(gun)) is int seat && seat > 0)
                Keep(crew, crew.Seats[seat], target);
        }

        private static void Keep(Crew crew, uint member, uint target)
        {
            float now = Time.unscaledTime;
            if (Shots.Count > 400)
                foreach ((uint, uint) old in Shots.Where(one => now - one.Value.At > Counts).Select(one => one.Key).ToList())
                    Shots.Remove(old);
            // With the trigger held this comes many times a second, and nothing about it has changed.
            if (crew.Pilot != 0 && !(Shots.TryGetValue((crew.Pilot, target), out Shot had) && had.Member == member && now - had.At < 0.5f))
                Shots[(crew.Pilot, target)] = new Shot(member, crew.Members.ToArray(), now);
        }

        /// <summary>Whoever is paid for it as crew: the one who fired, and everybody who sat there with them. Nobody when it was the pilot's own.</summary>
        private static List<Player> Paid(FactionHQ side, Player pilot, Unit target)
        {
            var paid = new List<Player>();
            if (!CrewNet.Hosting || !HostRules.Rewards || pilot == null || target == null || !Shots.TryGetValue((pilot.NetId, target.persistentID.Id), out Shot shot) || Time.unscaledTime - shot.At > Counts)
                return paid;
            foreach (uint member in new[] { shot.Member }.Concat(shot.Crew))
                if (member != pilot.NetId && Game.PlayerOf(member) is Player one && one.HQ == side && !paid.Contains(one))
                    paid.Add(one);
            return paid;
        }

        [HarmonyPatch(typeof(FactionHQ), nameof(FactionHQ.ReportKillAction))]
        internal static class ForKill
        {
            private static void Prefix(FactionHQ __instance, Player player, Unit target, ref float factor, out (List<Player>? Mates, float Each, Aircraft? Aircraft, float Before, float Pilot) __state)
            {
                (List<Player>? Mates, float Each, Aircraft? Aircraft, float Before, float Pilot) rest = default;
                float mine = factor;
                if (!_paying)
                    Mod.Try("Sharing the pay", () =>
                    {
                        List<Player> mates = Paid(__instance, player, target);
                        if (mates.Count == 0)
                            return;
                        (float pilot, float crew) = CrewSync.PayRules.Share(mine, CrewSync.SharedPay.PilotShare());
                        mine = pilot;
                        Aircraft? flown = player.Aircraft == null ? null : player.Aircraft;
                        rest = (mates, CrewSync.PayRules.Each(crew, mates.Count), flown, flown == null ? 0f : flown.sortieScore, pilot);
                    });
                factor = mine;
                __state = rest;
            }

            private static void Postfix(FactionHQ __instance, Unit target, (List<Player>? Mates, float Each, Aircraft? Aircraft, float Before, float Pilot) __state)
            {
                if (__state.Mates == null || __state.Each <= 0f)
                    return;
                Mod.Try("Sharing the pay", () =>
                {
                    // The bonus for landing safely goes by what the aircraft did, whoever is paid for it, so the crew's part counts there as well.
                    float added = __state.Aircraft == null ? 0f : __state.Aircraft.sortieScore - __state.Before;
                    if (added > 0f && __state.Pilot > 0f)
                        __state.Aircraft!.NetworksortieScore = __state.Aircraft.sortieScore + added * (__state.Each * __state.Mates.Count / __state.Pilot);
                    _paying = true;
                    try
                    {
                        foreach (Player mate in __state.Mates)
                            __instance.ReportKillAction(mate, target, __state.Each);
                    }
                    finally { _paying = false; }
                    Mod.Log.LogInfo($"Pay: a kill by the crew, {CrewSync.SharedPay.PilotShare():P0} of it to the pilot, and the rest to {__state.Mates.Count} of the crew in equal parts.");
                });
            }
        }
    }
}
