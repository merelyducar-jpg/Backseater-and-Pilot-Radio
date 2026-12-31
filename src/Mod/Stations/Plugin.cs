using System;
using System.IO;
using BepInEx;
using BepInEx.Logging;

namespace CrewStations
{
    internal sealed class Plugin : CrewCore.Part
    {
        public const string Id = CrewCore.Mod.Id, Version = CrewCore.Mod.Version;

        internal static ManualLogSource Log { get; private set; } = null!;

        private static bool _on;
        private static uint _aircraft;

        /// <summary>Everything it needs is there, and it hasn't been unloaded.</summary>
        internal static bool On => _on;

        private void Awake()
        {
            Log = Source("screens");
            try
            {
                Settings.Bind(Config);
                string here = CrewCore.Mod.Folder;
                TestSurface.LookIn(Path.Combine(here, "surface"));
                if (Screens.Find() is string missing)
                {
                    Log.LogError($"Off: there is no {missing} in this version of the game. Crews work as before, without the screens in their seats.");
                    return;
                }
                _on = true;
                // Without this one, looking around with the pointer out stays off, and everything else works.
                try { Glance.Hook(); }
                catch (Exception e) { Log.LogError($"Looking around with the right mouse button isn't possible in this version of the game. {e}"); }
                Log.LogInfo("The screens in the crew seats are ready.");
            }
            catch (Exception e)
            {
                Log.LogError($"Off: it doesn't fit this version of the game. {e}");
            }
        }

        /// <summary>The mouse comes back whatever happens to the rest, so this isn't part of what gets switched off.</summary>
        private void Update() => Pointer.Tick();

        private void LateUpdate()
        {
            Pointer.Tick();
            if (!_on)
                return;
            Anew();
            Part.Letters.Run(GameFace.Tick);
            Part.Map.Run(BigMap.Tick);
            Part.Picture.Run(SharedCamera.Tick);
            Part.Missiles.Run(Missiles.Tick);
            Part.Seat.Run(Station.Tick);
            Part.Look.Run(BackSeat.Tick);
            Part.Specialist.Run(Specialist.Tick);
            Part.Mouse.Run(SeatMouse.Tick);
            Part.Copies.Run(SeatCopy.Tick);
            Part.TakeOver.Run(TakeOver.Tick);
            Part.Pilot.Run(PilotPage.Tick);
            Part.Pilot.Run(PilotWatch.Tick);
            Part.Glances.Run(Glance.Tick);
            Part.Glances.Run(ViewZoom.Tick);
            Part.Figures.Run(HudFigures.Tick);
            Part.Clean.Run(Cover.Tick);
            if (Settings.Holder)
                Part.Holder.Run(HolderLine.Tick);
        }

        /// <summary>A part that failed too often on one aircraft gets another chance on the next.</summary>
        private static void Anew()
        {
            uint aircraft = 0;
            try
            {
                Aircraft? aboard = CrewMod.Boarded;
                if (aboard == null && GameManager.GetLocalAircraft(out Aircraft own))
                    aboard = own;
                aircraft = aboard == null ? 0 : aboard.persistentID.Id;
            }
            catch (Exception)
            {
                // Then it's as if nothing had changed. The parts say for themselves what's wrong.
                return;
            }
            if (aircraft == 0 || aircraft == _aircraft)
                return;
            _aircraft = aircraft;
            Part.Fresh();
            Part.Letters.Run(GameFace.Look);
        }

        private void OnDestroy() => Stop("the plugin was unloaded");

        private static void Stop(string why)
        {
            _on = false;
            Part.EndAll();
            try { Glance.Unhook(); }
            catch (Exception e) { Log.LogError(e); }
            foreach (Action end in new Action[] { () => Log.LogInfo($"The screens in the crew seats are off: {why}.") })
                try { end(); }
                catch (Exception e) { Log.LogError(e); }
            Pointer.Force();
        }
    }
}
