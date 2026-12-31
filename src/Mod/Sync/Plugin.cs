using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using CrewStations;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;

namespace CrewSync
{
    internal sealed class Plugin : CrewCore.Part
    {
        public const string Id = CrewCore.Mod.Id + ".sync";

        internal static ManualLogSource Log { get; private set; } = null!;

        private static bool _on;

        /// <summary>One for each part, so a fault in one doesn't cost the others.</summary>
        private static readonly Dictionary<string, Guard> Guards = new Dictionary<string, Guard>();

        public const string Resources = "Sharing resources", Screens = "Sharing screens", Jam = "The jammer's page", Pay = "Sharing the pay", Joining = "Meeting other players";

        private void Awake()
        {
            Log = Source("sync");
            try
            {
                Messages.Register();
                var harmony = new Harmony(Id);
                harmony.CreateClassProcessor(typeof(NetworkStarts)).Patch();
                AddJammer(harmony);
                AddPay(harmony);
                AddLocks();
                _on = true;
                Log.LogInfo("Resources, screens, the jammer and the pay are shared with the crew.");
            }
            catch (Exception e)
            {
                Log.LogError($"Off: it doesn't fit this version of the game. {e}");
            }
        }

        /// <summary>On its own: if an update changes the jammer, resources and screens are still shared.</summary>
        private static void AddJammer(Harmony harmony)
        {
            try
            {
                Jammer.Patch(harmony);
            }
            catch (Exception e)
            {
                Log.LogWarning($"The jammer's page can't be used: it doesn't fit this version of the game. {e}");
            }
        }

        /// <summary>On its own as well: without it, pay goes as the game has it.</summary>
        private void AddPay(Harmony harmony)
        {
            ConfigEntry<float> share = Config.Bind("Pay", "PilotShare", 0.5f, new ConfigDescription(
                "Only counts on the host's PC, and only with SharedRewards under [Host] on. How much of the money and score for a crew member's kills and jamming goes to the pilot. 0.5 is half each. 0 gives a kill to whoever fired, as without this.",
                new AcceptableValueRange<float>(0f, 1f)));
            SharedPay.PilotShare = () => share.Value;
            try
            {
                SharedPay.Patch(harmony);
                Log.LogInfo($"Pay for a crew member's kills and jamming: {share.Value:P0} to the pilot, when this PC is the host and shares rewards.");
            }
            catch (Exception e)
            {
                Log.LogWarning($"Pay isn't shared with the pilot: it doesn't fit this version of the game. {e}");
            }
        }

        /// <summary>What the others aboard have locked, on this player's own HUD.</summary>
        private void AddLocks()
        {
            ConfigEntry<bool> brackets = Config.Bind("Locks", "Brackets", true, "On: what the others aboard have locked has brackets around it on your HUD, in a colour of its own. Off: it has nothing.");
            ConfigEntry<UnityEngine.Color> colour = Config.Bind("Locks", "Color", CrewLocks.Usual, "The brackets' colour, as RRGGBBAA. The game's own locks are yellow and green, and its units blue, red and grey.");
            CrewLocks.Wanted = () => brackets.Value;
            CrewLocks.Colour = () => colour.Value;
        }

        private void OnGUI() => CrewLocks.OnGui();

        private void Update()
        {
            Try(Resources, Sync.Apply);
            Try(Jam, Sync.TickJammer);
            Try(Screens, Sync.TickScreens);
            Try(Resources, Sync.TickResources);
        }

        private void FixedUpdate() => Try(Resources, Sync.Apply);

        /// <summary>
        /// A fault here must never cost anyone their flight: a part that fails again and again rests for half a minute, and then it's
        /// tried again. Everything the network calls goes through this too, because an error there can get a player disconnected.
        /// </summary>
        internal static void Try(string part, Action action)
        {
            if (!_on)
                return;
            if (!Guards.TryGetValue(part, out Guard guard))
                Guards[part] = guard = new Guard(int.MaxValue - 1);
            float now = UnityEngine.Time.unscaledTime;
            if (!guard.MayRun(now))
                return;
            try { action(); }
            catch (Exception e)
            {
                Log.LogError($"{part}: {e}");
                if (guard.Failed(now))
                    Log.LogError($"{part}: too many errors, off for {Guard.Rest:0} seconds, and then it's tried again. Everything else goes on.");
            }
        }
    }

    /// <summary>Where the game registers its own messages.</summary>
    [HarmonyPatch(typeof(NetworkManagerNuclearOption))]
    internal static class NetworkStarts
    {
        [HarmonyPostfix, HarmonyPatch("OnServerStarted")]
        private static void Server(NetworkManagerNuclearOption __instance) => Plugin.Try(Plugin.Joining, () => Sync.ServerStarted(__instance.Server));

        [HarmonyPostfix, HarmonyPatch("OnServerAuthenticated")]
        private static void Accepted(INetworkPlayer player) => Plugin.Try(Plugin.Joining, () => Sync.PlayerAccepted(player));

        [HarmonyPostfix, HarmonyPatch("ClientStarted")]
        private static void Client(NetworkManagerNuclearOption __instance) => Plugin.Try(Plugin.Joining, () => Sync.ClientStarted(__instance.Client));
    }
}
