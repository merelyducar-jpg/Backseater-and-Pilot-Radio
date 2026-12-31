using System;

namespace CrewCore
{
    /// <summary>What a host can allow in their match. Each is off until the host switches it on.</summary>
    [Flags]
    internal enum Allow : byte { None = 0, Rewards = 1, AutoJamming = 2 }

    /// <summary>The rules for that, without any game types, so all of it can be checked outside the game.</summary>
    internal static class Allowance
    {
        /// <summary>The first version that is told what the host allows. An older one doesn't know the message, and is left alone.</summary>
        private static readonly Version Since = new Version(0, 3, 0);

        public static readonly (Allow What, string Name)[] All = { (Allow.Rewards, "SHARED REWARDS"), (Allow.AutoJamming, "AUTO JAMMING") };

        public static bool Has(this Allow now, Allow what) => (now & what) == what && what != Allow.None;

        /// <summary>From the network, where anything can come: only what there is.</summary>
        public static Allow Read(byte sent) => (Allow)sent & (Allow.Rewards | Allow.AutoJamming);

        public static bool Hears(string version) => Version.TryParse(version, out Version theirs) && theirs >= Since;

        /// <summary>For the crew window: "SHARED REWARDS ON".</summary>
        public static string Said(Allow now, Allow what, string name) => name + (now.Has(what) ? " ON" : " OFF");

        /// <summary>For the log.</summary>
        public static string Told(Allow now) => string.Join(", ", Array.ConvertAll(All, one => Said(now, one.What, one.Name).ToLowerInvariant()));
    }
}
