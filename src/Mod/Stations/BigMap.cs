using NuclearOption.MissionEditorScripts;
using Rewired;

namespace CrewStations
{
    /// <summary>
    /// The game's own map key for the crew. The game doesn't always answer it for someone who isn't the pilot, and not while the
    /// mouse pointer of this plugin is out. It gets one frame to do so. When the map is still as it was after that, it's opened
    /// or closed here, by the game's own functions. The big map is the only way to order units on the ground about.
    /// </summary>
    internal static class BigMap
    {
        private const string Action = "Map";

        private static readonly MapKey _key = new MapKey();

        /// <summary>Every frame, before the seats, which put the pointer away as soon as the map is open.</summary>
        public static void Tick()
        {
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            Aircraft? aircraft = CrewMod.Boarded;
            bool open = DynamicMap.mapMaximized;
            if (map == null || (!Pointer.On && (aircraft == null || aircraft.disabled)))
            {
                _key.Forget(open);
                return;
            }
            Rewired.Player? input = ReInput.isReady && !CrewCore.Typing.On ? GameManager.playerInput : null;
            bool pressed = input != null && ReInput.mapping.GetAction(Action) != null && input.GetButtonDown(Action);
            if (!_key.Unanswered(pressed, open))
                return;
            string state = $"the game allows it: {(DynamicMap.AllowedToOpen ? "yes" : "no")}, cursor flags {(int)CursorManager.GetFlags()}, pointer {(Pointer.On ? "out" : "away")}";
            if (!Keys.FreeOnMap)
            {
                Plugin.Log.LogInfo($"Map key: not answered by the game, and left at that because a menu or window is open ({state}).");
                return;
            }
            if (open)
                map.Minimize();
            else
            {
                DynamicMap.AllowedToOpen = true;
                map.Maximize();
            }
            Plugin.Log.LogInfo($"Map key: not answered by the game, so the big map is {(DynamicMap.mapMaximized ? "open" : "closed")} now ({state}).");
        }
    }
}
