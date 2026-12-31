using HarmonyLib;

namespace RadarsLayer
{
    /// <summary>Where the plugin listens to the game. All are postfixes or read-only prefixes: no game method is skipped or changed.</summary>
    internal static class Patches
    {
        [HarmonyPatch(typeof(VirtualMFD), "Start")]
        internal static class MapPanelStarts
        {
            private static void Postfix(VirtualMFD __instance) => RadarsController.AttachTo(__instance);
        }

        [HarmonyPatch(typeof(VirtualMFD), nameof(VirtualMFD.SetupButtons))]
        internal static class MapPanelRelabels
        {
            private static void Postfix(VirtualMFD __instance) => RadarsController.Of(__instance)?.RefreshSoon();
        }

        /// <summary>The stock map draws a line for a radar that looks at this player's aircraft.</summary>
        [HarmonyPatch(typeof(DynamicMap), nameof(DynamicMap.ShowRadarPing))]
        internal static class RadarLineShown
        {
            private static void Postfix(DynamicMap __instance, Aircraft.OnRadarWarning source) =>
                EmitterReports.Note(__instance, source.emitter);
        }

        [HarmonyPatch(typeof(UnitMapIcon), nameof(UnitMapIcon.SetIcon))]
        internal static class IconReused
        {
            private static void Postfix(UnitMapIcon __instance) => RingLayer.Forget(__instance);
        }

        [HarmonyPatch(typeof(MapIcon), nameof(MapIcon.RemoveIcon))]
        internal static class IconRemoved
        {
            private static void Prefix(MapIcon __instance)
            {
                if (__instance is UnitMapIcon icon)
                    RingLayer.Forget(icon);
            }
        }
    }
}
