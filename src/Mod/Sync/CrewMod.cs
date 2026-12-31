using System;
using System.Collections.Generic;
using System.Linq;
using CrewCore;

namespace CrewSync
{
    /// <summary>Who is aboard one aircraft, by player id.</summary>
    internal readonly struct Aboard
    {
        public readonly uint Aircraft, Pilot;
        public readonly uint[] Crew;

        public Aboard(uint aircraft, uint pilot, uint[] crew) { Aircraft = aircraft; Pilot = pilot; Crew = crew; }
    }

    /// <summary>What the shared resources, screens and jammer ask of the crews.</summary>
    internal static class CrewMod
    {
        public static bool HostRunning => CrewNet.Hosting;

        /// <summary>The host has switched on that what a crew earns is shared.</summary>
        public static bool SharesRewards => HostRules.Rewards;

        /// <summary>Whether the pilot has handed this person the jammer of that aircraft.</summary>
        public static bool Jams(uint player, uint aircraft) => player != 0 && CrewNet.Of(aircraft) is Crew crew && crew.Runs(player, Job.Jammer);

        /// <summary>Host: the crew member who has the jammer of that aircraft, or 0 when it's the pilot's.</summary>
        public static uint JammerOf(uint aircraft) => CrewNet.Of(aircraft) is Crew crew && crew.HolderOf(Job.Jammer) is int seat && seat > 0 ? crew.Seats[seat] : 0;

        /// <summary>A crew member's shot, which the pilot's own trigger can't make while they have that station.</summary>
        public static void ForCrew(Action shot) => CrewArms.AsCrew(shot);

        /// <summary>Host: every aircraft that has crew aboard now.</summary>
        public static List<Aboard> All() => CrewNet.All.Select(Read).Where(a => a.Crew.Length > 0).ToList();

        /// <summary>The crew this player is in, as the pilot or not.</summary>
        public static Aboard? Mine() => CrewNet.Mine is Crew crew ? Read(crew) : (Aboard?)null;

        /// <summary>Which seat someone has in that aircraft, from 0 for the pilot, or -1.</summary>
        public static int SeatOf(uint player, uint aircraft) => CrewNet.Of(aircraft) is Crew crew ? crew.SeatOf(player) : -1;

        private static Aboard Read(Crew crew) => new Aboard(crew.Aircraft, crew.Pilot, crew.Members.ToArray());
    }
}
