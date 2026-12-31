using System;
using System.Collections.Generic;
using UnityEngine;

namespace CrewStations
{
    /// <summary>
    /// The parts that this plugin runs on every frame, each on its own: when one of them keeps failing, what it has on the cockpit
    /// is taken off, it rests for half a minute, and it's tried again. The others go on meanwhile. After three rests on one aircraft
    /// it stays off until the next one.
    /// </summary>
    internal sealed class Part
    {
        private const int Rests = 3;
        private static readonly List<Part> All = new List<Part>();

        public static readonly Part Map = new Part("The key for the big map", () => { }), Letters = new Part("The game's lettering for our screens", () => Art.Give(null)), Picture = new Part("The shared target picture", () => SharedCamera.Release()),
            TakeOver = new Part("Taking over targets", () => { }), Missiles = new Part("The missile key", () => { }), Seat = new Part("The screens at this seat", () => Station.Leave(Why)),
            Look = new Part("The solo look", () => BackSeat.Leave(Why)), Specialist = new Part("The specialist's screens", () => CrewStations.Specialist.Leave(Why)), Mouse = new Part("The mouse pointer", () => SeatMouse.End()),
            Copies = new Part("The others' screens", () => SeatCopy.End(Why)), Pilot = new Part("News of the pilot's screen", () => { }), Glances = new Part("Looking around with the pointer out", () => Glance.Drop()),
            Figures = new Part("Hiding the HUD's figures", () => HudFigures.Restore()), Clean = new Part("Keeping the HUD off the screens", () => Cover.Leave()), Holder = new Part("The line about the countermeasures", () => HolderLine.Remove());

        private const string Why = "it failed too often";

        private readonly string _name;
        private readonly Action _end;
        private readonly Guard _guard = new Guard(Rests);

        private Part(string name, Action end)
        {
            _name = name;
            _end = end;
            All.Add(this);
        }

        public void Run(Action action)
        {
            float now = Time.unscaledTime;
            if (!Plugin.On || !_guard.MayRun(now))
                return;
            try { action(); }
            catch (Exception e)
            {
                Plugin.Log.LogError($"{_name}: {e}");
                if (!_guard.Failed(now))
                    return;
                Plugin.Log.LogError($"{_name}: too many errors. {(_guard.Over ? "Off until the next aircraft" : $"Off for {Guard.Rest:0} seconds, and then it's tried again")}. Everything else goes on.");
                End();
            }
        }

        /// <summary>Takes away what it has made. Every part can begin anew after that.</summary>
        private void End()
        {
            try { _end(); }
            catch (Exception e) { Plugin.Log.LogError($"{_name}: {e}"); }
        }

        /// <summary>Another aircraft: what failed on the last one is tried again.</summary>
        public static void Fresh()
        {
            foreach (Part part in All)
                part._guard.Fresh();
        }

        public static void EndAll()
        {
            foreach (Part part in All)
                part.End();
        }
    }
}
