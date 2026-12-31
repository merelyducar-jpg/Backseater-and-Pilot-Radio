using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;

namespace CrewSync
{
    /// <summary>
    /// Host only. The game pays for jamming to the pilot alone, and nothing to the crew member at the jammer. Here it's shared,
    /// once the host has switched that on.
    /// Kills are shared in CrewPay.
    /// </summary>
    internal static class SharedPay
    {
        /// <summary>The pilot's share, from the settings on the host's PC. 0 gives all of it to whoever did it.</summary>
        public static Func<float> PilotShare = () => 0.5f;

        private static bool _paying;
        private static float _jammed, _said = float.NegativeInfinity;

        public static void Patch(Harmony harmony) => harmony.CreateClassProcessor(typeof(ForJamming)).Patch();

        [HarmonyPatch(typeof(FactionHQ), nameof(FactionHQ.RewardPlayer))]
        private static class ForJamming
        {
            private struct Rest { public Player? Mate; public Aircraft? Aircraft; public float Money, Score, Before; }

            [HarmonyPrefix]
            private static void Before(FactionHQ __instance, Player player, ref float rewardAllocation, ref float rewardScore, FactionHQ.RewardType missionType, out Rest __state)
            {
                var rest = new Rest();
                if (missionType == FactionHQ.RewardType.Jamming && !_paying)
                {
                    float money = rewardAllocation, score = rewardScore;
                    Plugin.Try(Plugin.Pay, () =>
                    {
                        float share = PilotShare();
                        if (share >= 1f || player == null || !CrewMod.HostRunning || !CrewMod.SharesRewards || !(player.Aircraft is Aircraft aircraft) || aircraft == null)
                            return;
                        uint at = CrewMod.JammerOf(aircraft.persistentID.Id);
                        Player? mate = at == 0 || at == player.NetId ? null : UnitRegistry.playerLookup.Values.FirstOrDefault(p => p != null && p.NetId == at);
                        if (mate == null || mate.HQ != __instance)
                            return;
                        (float Pilot, float Crew) paid = PayRules.Share(money, share), scored = PayRules.Share(score, share);
                        rest = new Rest { Mate = mate, Aircraft = aircraft, Money = paid.Crew, Score = scored.Crew, Before = aircraft.sortieScore };
                        money = paid.Pilot;
                        score = scored.Pilot;
                    });
                    rewardAllocation = money;
                    rewardScore = score;
                }
                __state = rest;
            }

            [HarmonyPostfix]
            private static void After(FactionHQ __instance, Unit target, float rewardAllocation, FactionHQ.RewardType missionType, Rest __state)
            {
                if (__state.Mate == null)
                    return;
                Plugin.Try(Plugin.Pay, () =>
                {
                    // Whatever the pilot's share has just added to the landing bonus, the other share adds too, so that bonus stays as big as it was.
                    float added = __state.Aircraft == null ? 0f : __state.Aircraft.sortieScore - __state.Before;
                    if (added > 0f && rewardAllocation > 0f)
                        __state.Aircraft!.NetworksortieScore = __state.Aircraft.sortieScore + added * (__state.Money / rewardAllocation);
                    _paying = true;
                    try { __instance.RewardPlayer(__state.Mate, target, __state.Money, __state.Score, missionType); }
                    finally { _paying = false; }
                    _jammed += rewardAllocation + __state.Money;
                    float now = UnityEngine.Time.unscaledTime;
                    if (now - _said < 30f)
                        return;
                    _said = now;
                    Plugin.Log.LogInfo($"Pay: jamming by crew has earned {_jammed:0.##} so far, shared with the pilot.");
                });
            }
        }
    }
}
