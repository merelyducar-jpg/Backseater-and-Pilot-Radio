using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace RadarsLayer
{
    internal sealed class Plugin : CrewCore.Part
    {
        public const string Id = CrewCore.Mod.Id + ".radars";

        internal static ManualLogSource Log { get; private set; } = null!;
        internal static ConfigEntry<bool> AllowInCrewSeat { get; private set; } = null!;
        internal static ConfigEntry<bool> IncludeCapableAircraft { get; private set; } = null!;
        internal static ConfigEntry<bool> TestLog { get; private set; } = null!;

        private Harmony? _harmony;

        private void Awake()
        {
            Log = Source("radars");
            AllowInCrewSeat = Config.Bind("Layer", "AllowInCrewSeat", false,
                "Allow the layer while you sit in an aircraft someone else flies as crew. Off until a private test has shown that the map in a crew seat is your own side's map and nothing more.");
            IncludeCapableAircraft = Config.Bind("Layer", "IncludeRadarCapableAircraft", false,
                "Also ring every known enemy aircraft whose type carries a radar, such as ordinary fighters. This says nothing about whether the radar is on.");
            TestLog = Config.Bind("Testing", "TestLog", true,
                "Write what the layer decided to BepInEx/LogOutput.log each time it is switched on, plus one list of unit types. Stays on this PC.");

            Log.LogInfo($"The radar rings are ready on game {Application.version}, Unity {Application.unityVersion}.");
            _harmony = new Harmony(Id);
            bool button = Patch(typeof(Patches.MapPanelStarts), "the map button");
            Patch(typeof(Patches.MapPanelRelabels), "keeping the button's label");
            Patch(typeof(Patches.RadarLineShown), "radar warning reports");
            Patch(typeof(Patches.IconReused), "clearing reused symbols");
            Patch(typeof(Patches.IconRemoved), "clearing removed symbols");
            if (!button)
                Log.LogError("The layer can't start on this game version. The game itself isn't affected.");
        }

        /// <summary>One at a time, so a renamed game method costs one feature and says which.</summary>
        private bool Patch(Type patch, string what)
        {
            try
            {
                _harmony!.CreateClassProcessor(patch).Patch();
                return true;
            }
            catch (Exception e)
            {
                Log.LogError($"Not available on this game version: {what}. {e.GetType().Name}: {e.Message}");
                return false;
            }
        }

        private void OnDestroy()
        {
            _harmony?.UnpatchSelf();
            RadarsController.RemoveAll();
        }
    }
}
