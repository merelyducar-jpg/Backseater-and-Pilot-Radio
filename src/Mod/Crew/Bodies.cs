using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace CrewCore
{
    /// <summary>
    /// Everybody aboard has a body in their seat, for all who look. The game only knows the pilot, and hides the others from the
    /// cockpit view, so this goes over them all the time: a taken seat has its body, a free one doesn't, and nobody sees their own
    /// from inside. When the crew is over, each is as it was found.
    /// </summary>
    internal static class Bodies
    {
        private static readonly AccessTools.FieldRef<Pilot, SkinnedMeshRenderer> Skin = AccessTools.FieldRefAccess<Pilot, SkinnedMeshRenderer>("skinnedMeshRenderer");

        private static readonly Dictionary<Pilot, bool> Found = new Dictionary<Pilot, bool>();
        private static string _told = "";

        /// <summary>Every frame, after the game has set up its view. It only does something when a body isn't as it should be.</summary>
        public static void Tick()
        {
            if (Found.Count == 0 && !CrewNet.All.Any())
                return;
            uint me = Game.MyId;
            var seen = new HashSet<Pilot>();
            foreach (Crew crew in CrewNet.All)
            {
                if (!crew.Members.Any() || !(Game.Find(crew.Aircraft) is Aircraft aircraft) || aircraft.disabled || aircraft.pilots == null)
                    continue;
                for (int seat = 0; seat < aircraft.pilots.Length; seat++)
                {
                    Pilot pilot = aircraft.pilots[seat];
                    uint who = seat < crew.Seats.Length ? crew.Seats[seat] : 0;
                    // The pilot's own body is the game's business on their PC, and so is anybody's who has left through the canopy.
                    if (pilot == null || pilot.ejected || (seat == 0 && who == me) || !(Skin(pilot) is SkinnedMeshRenderer skin) || skin == null)
                        continue;
                    seen.Add(pilot);
                    if (!Found.ContainsKey(pilot))
                        // Out of the cockpit the game has just hidden them all, so there it doesn't say how they were. They're there by nature.
                        Found[pilot] = seat == 0 || skin.enabled || CrewStations.Screens.InCockpitView(aircraft);
                    Set(pilot, skin, who != 0 && !(who == me && SeatView.InCockpit && !SeatView.Outside));
                }
                if (crew.SeatOf(me) >= 0)
                    Tell(aircraft, crew);
            }
            foreach (Pilot pilot in Found.Keys.Where(one => one == null || !seen.Contains(one)).ToList())
            {
                if (pilot != null && !pilot.ejected && Skin(pilot) is SkinnedMeshRenderer skin && skin != null)
                    Set(pilot, skin, Found[pilot] && !Inside(pilot));
                Found.Remove(pilot!);
            }
        }

        /// <summary>This player looks out of that cockpit, where the game shows no bodies. It brings them back itself when they look from outside.</summary>
        private static bool Inside(Pilot pilot) => pilot.aircraft is Aircraft aircraft && aircraft != null && CrewStations.Screens.InCockpitView(aircraft);

        private static void Set(Pilot pilot, SkinnedMeshRenderer skin, bool show)
        {
            if (skin.enabled == show && (!show || skin.gameObject.activeInHierarchy))
                return;
            pilot.TogglePilotVisibility(show);
            skin.enabled = show;
            if (show && !skin.gameObject.activeSelf)
                skin.gameObject.SetActive(true);
        }

        /// <summary>One line for the log whenever it changes: whose bodies can be seen here, and what keeps one from it.</summary>
        private static void Tell(Aircraft aircraft, Crew crew)
        {
            string told = string.Join(", ", aircraft.pilots.Select((pilot, seat) => pilot == null || !(Skin(pilot) is SkinnedMeshRenderer skin) || skin == null ? $"{seat}: none"
                : $"{seat}: {(skin.enabled && skin.gameObject.activeInHierarchy ? "shown" : "hidden")}{(seat < crew.Seats.Length && crew.Seats[seat] != 0 ? " (taken)" : "")}"));
            if (told == _told)
                return;
            _told = told;
            Mod.Log.LogInfo($"Bodies in the seats: {told}.");
        }

        public static void Forget()
        {
            foreach (KeyValuePair<Pilot, bool> one in Found)
                if (one.Key != null && Skin(one.Key) is SkinnedMeshRenderer skin && skin != null)
                    Set(one.Key, skin, one.Value && !Inside(one.Key));
            Found.Clear();
        }
    }
}
