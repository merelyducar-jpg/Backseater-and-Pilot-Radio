using BepInEx.Configuration;

namespace CrewStations
{
    internal static class Settings
    {
        private static ConfigEntry<Page> _start = null!;
        private static ConfigEntry<bool> _nose = null!, _grid = null!, _solo = null!, _shared = null!, _crewTargets = null!, _screens = null!, _arm = null!, _holder = null!, _gunner = null!, _gun = null!, _lower = null!, _monitors = null!, _pages = null!, _figures = null!, _look = null!, _follow = null!, _letters = null!, _clean = null!;
        private static ConfigEntry<float> _lookSpeed = null!;
        private static ConfigEntry<int> _rate = null!, _beside = null!, _gunRate = null!;

        public static void Bind(ConfigFile config)
        {
            _start = config.Bind("Display", "StartPage", Page.Stock, "What the right-hand display shows when you sit down: Stock is the game's own picture, or Map, Targets, Flight or Systems. In the back of the FS-41 Eclipse, Stock begins with the map.");
            _screens = config.Bind("Display", "SharedScreens", true, "On: every screen in the cockpit shows the same to everyone aboard. The pilot sees what you have on your display, and you see the page the pilot has on theirs. It needs the same version on each PC and on the host's. Off: this PC tells nothing and only shows its own.");
            _beside = config.Bind("Display", "ScreensBeside", 18, new ConfigDescription("In the specialist's seat of the Medusa: how far the two screens to the right are turned towards you, in degrees. In the seat, press the pointing key and turn the mouse wheel over one of them to change it. 0: as they are in the cockpit.", new AcceptableValueRange<int>(0, 30)));
            _arm = config.Bind("Display", "Arm", true, "In the specialist's seat of the Medusa: the two screens to the right hang on an arm close to you, side by side with your own. Off, or while somebody sits in the other back seat: they stay in their places in the cockpit, turned by ScreensBeside.");
            _gunner = config.Bind("Display", "GunnerMonitor", true, "In the gunner's seat of the Chicane: a monitor ahead of you with your own map, the flight instruments and who runs what. CAM on it shows what the gun can reach. The full-screen gun view keeps its own key and works the same without it. Off: the cockpit stays as it is.");
            _lower = config.Bind("Display", "TargetMonitor", true, "In every crew seat but the Medusa's back seat: a second monitor under the first one or beside it, with the list of targets, TGT. It shows every hostile contact on your own map, to lock them without opening the big map. In the back of the FS-41 Eclipse the list is on the plane's own lower screen. Off: the list opens from the MAP page instead.");
            _monitors = config.Bind("Display", "CrewMonitors", true, "A monitor for the crew seats that have no screen: the back seats of the Compass, the Vagrant and the Cricket, the Tarantula's WSO and the Mercator's loadmaster. It has your own map with the list of targets, the target picture or the gun page, the flight instruments and who runs what. Off: those cockpits stay as they are.");
            _pages = config.Bind("Display", "CrewPages", true, "The same pages on the aircraft's own screen: for the WSO in the front of the Medusa and in the Darkreach, and for the copilots of the Ibis, the Tarantula and the Mercator. In the back of the FS-41 Eclipse, if you have that plane, on its upper screen. Press the pointing key and the keys come up along the lower edge of the screen. It starts with the game's own picture, and a lit key brings that back. Off: those screens only have the game's own picture.");
            _figures = config.Bind("Display", "HideFigures", true, "In the Medusa's back seat nothing of the pilot's HUD is drawn. In the back of the Compass and the Vagrant: the HUD's figures for speed, height and so on aren't drawn, because the panel has all of them itself. Warnings stay, and so do all sounds. Off: they float over it as they do elsewhere.");
            _clean = config.Bind("Display", "CleanScreens", true, "In a crew seat with our screens: the HUD's marks for units, targets and the like aren't drawn where a screen is, so they don't lie on your map and lists. Next to the screens they're as always. Off: they shine through the screens.");
            _letters = config.Bind("Display", "GameLetters", true, "On: our screens are written in the lettering of the game's own cockpit screens. Off: in the lettering that this plugin brings along. It counts from the next start of the game.");
            _look = config.Bind("Mouse", "LookAround", true, "On: you can look around while the mouse pointer is out in a crew seat. When you put the pointer away, the view goes back to straight ahead. Off: the view stands still while the pointer is out.");
            _follow = config.Bind("Mouse", "ViewFollows", true, "On: while the mouse pointer is out in a crew seat, your view turns to where you point, and the wheel zooms in on that. Hold the right button to keep the view still. Put the pointer away and you look straight ahead again, with the zoom you had. Off: the view only turns while you hold the right button and move the mouse.");
            _lookSpeed = config.Bind("Mouse", "LookSpeed", 1f, new ConfigDescription("How fast that turns your view. 2 is twice as fast.", new AcceptableValueRange<float>(0.2f, 5f)));
            _holder = config.Bind("Display", "CountermeasureHolder", true, "On: beside the countermeasures on the HUD it says who has them, such as WSO CONTROL, for everyone aboard an aircraft with a crew.");
            _shared = config.Bind("Camera", "SharedTarget", true, "As crew in any aircraft. On: your target picture shows the targets that come first aboard: the pilot's, or while the pilot has none the WSO's or copilot's, and then those of any other seat. At a gun and in the full-screen target view it's always your own. Everyone keeps their own list of targets either way, and shoots at that. Off: always your own.");
            _crewTargets = config.Bind("Camera", "CrewTargets", true, "As the pilot with a crew. On: while you have nothing locked, your target picture shows what your crew has locked. Lock something yourself, and it's yours again. Off: only ever your own.");
            _nose = config.Bind("Camera", "NosePicture", false, "ON HOLD, leave it off until the test grid has passed. On: CAM draws a picture from the nose window, which costs some frame rate while it's open. Off: CAM only has the target picture.");
            _rate = config.Bind("Camera", "PicturesPerSecond", 20, new ConfigDescription("How often the nose picture is drawn.", new AcceptableValueRange<int>(5, 30)));
            _gun = config.Bind("Camera", "GunPicture", true, "On the Chicane gunner's monitor, CAM opens the gun page: where the gun can point, where it can't, and whether the target is clear. On: with a live picture along the barrel above that, which costs some frame rate while the page is open. Off: the page without the picture.");
            _gunRate = config.Bind("Camera", "GunPicturesPerSecond", 15, new ConfigDescription("How often the gun's picture is drawn. Fewer cost less.", new AcceptableValueRange<int>(5, 30)));
            _grid = config.Bind("Test", "Grid", false, "Shows a grid instead of the pages, to see whether the display sits right: nothing mirrored, cut off or flickering. The CAM key takes the grid off the cockpit and puts it back.");
            _solo = config.Bind("Test", "Solo", false, "To try the displays without a second player: the Alkyon's also comes on when you fly it yourself, and in the other aircraft with crew pages the BackSeat key takes your view from one crew seat to the next and back. Single-player missions only.");
            Keys.Bind(config);
        }

        public static Page Start => _start.Value;
        public static bool SharedScreens => _screens.Value;
        public static bool SharedTarget => _shared.Value;
        public static bool CrewTargets => _crewTargets.Value;
        public static bool Arm => _arm.Value;
        public static bool GunnerMonitor => _gunner.Value;
        public static bool TargetMonitor => _lower.Value;
        public static bool CrewMonitors => _monitors.Value;
        public static bool CrewPages => _pages.Value;
        public static bool CleanScreens => _clean.Value;
        public static bool GameLetters => _letters?.Value ?? true;
        public static bool HideFigures => _figures.Value;
        public static bool LookAround => _look.Value;
        public static bool ViewFollows => _follow.Value;
        public static float LookSpeed => _lookSpeed.Value;
        public static bool Holder => _holder.Value;
        public static bool Nose => _nose.Value;
        public static float Rate => _rate.Value;
        public static bool GunPicture => _gun.Value;
        public static float GunRate => _gunRate.Value;
        public static bool Grid => _grid.Value;
        public static bool Solo => _solo.Value;

        /// <summary>Only written when it's another one: every change goes to the settings file.</summary>
        public static int Beside
        {
            get => _beside.Value;
            set
            {
                if (_beside.Value != value)
                    _beside.Value = value;
            }
        }
    }
}
