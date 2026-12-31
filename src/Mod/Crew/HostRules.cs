using BepInEx.Configuration;

namespace CrewCore
{
    /// <summary>
    /// What's paid to a crew and what works by itself changes a match for everyone in it, so only its host can switch it on: in the
    /// crew window or in the settings. Everybody else's PC goes by what the host says, and by nothing being allowed until it has.
    /// </summary>
    internal static class HostRules
    {
        private static ConfigEntry<bool> _rewards = null!, _jamming = null!;

        public static void Bind(ConfigFile config)
        {
            _rewards = config.Bind("Host", "SharedRewards", false, "Only counts on the host's PC, and is also a button in the crew window. On: the money and score for a crew's kills and jamming are shared, as PilotShare under [Pay] says. Off: the pilot gets all of it, as in the game without this mod.");
            _jamming = config.Bind("Host", "AutomaticJamming", false, "Only counts on the host's PC, and is also a button in the crew window. On: crews can use the jammer's AUTO mode, which goes for missiles by itself, and the key that locks the nearest one. Off: they lock every target themselves.");
        }

        /// <summary>What this PC would allow as the host.</summary>
        public static Allow Mine => (_rewards.Value ? Allow.Rewards : Allow.None) | (_jamming.Value ? Allow.AutoJamming : Allow.None);

        /// <summary>By the host's click. It's kept for their next matches too.</summary>
        public static void Switch(Allow what)
        {
            if (!CrewNet.Hosting)
                return;
            if (what == Allow.Rewards)
                _rewards.Value = !_rewards.Value;
            else if (what == Allow.AutoJamming)
                _jamming.Value = !_jamming.Value;
        }

        public static bool Rewards => CrewNet.Allowed.Has(Allow.Rewards);

        public static bool AutoJamming => CrewNet.Allowed.Has(Allow.AutoJamming);
    }
}
