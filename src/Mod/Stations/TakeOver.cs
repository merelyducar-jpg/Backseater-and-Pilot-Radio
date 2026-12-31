using System.Collections.Generic;
using NuclearOption.Networking;

namespace CrewStations
{
    /// <summary>
    /// One key for everyone aboard any aircraft: it takes over the targets of whoever comes first in the order and has some, onto
    /// this player's own list. For the pilot that's mostly the WSO's, and for the crew the pilot's. What they had locked stays
    /// locked. It fires nothing, lets go of nothing, and changes nobody else's list.
    /// </summary>
    internal static class TakeOver
    {
        private static Aircraft? _aircraft;
        private static bool _held;

        /// <summary>Every frame.</summary>
        public static void Tick()
        {
            Aircraft? aircraft = Aboard.Ours(out bool flies);
            if (!ReferenceEquals(aircraft, _aircraft))
            {
                _aircraft = aircraft;
                _held = true;
                if (aircraft == null)
                    return;
                Keys.Check();
                string key = Keys.Name(Control.Take), button = StickButton.Check();
                Plugin.Log.LogInfo($"Taking over the targets of the others aboard, as {(flies ? "the pilot" : "crew")}: {(key.Length > 0 ? "key " + key : "no key")}, {button}.");
            }
            if (aircraft == null || aircraft.disabled)
                return;
            bool free = Keys.FreeOnMap;
            if (free && StickButton.Listen() is string learned)
            {
                Plugin.Log.LogInfo(learned + " " + StickButton.Check() + ".");
                CrewMod.Show(learned);
            }
            bool stick = StickButton.Down, held = stick || Keys.Held(Control.Take), pressed = held && !_held;
            _held = held;
            if (!pressed || !free || !GameManager.GetLocalPlayer(out Player me) || me == null)
                return;
            // Bindings can have changed since the last look at them.
            if ((stick ? StickButton.Owner() : Keys.Owner(Control.Take)) is string owner)
            {
                Plugin.Log.LogWarning($"Nothing taken over: that is {owner} by now.");
                CrewMod.Show($"Nothing taken over: that is {owner} now.");
                Keys.Check();
                StickButton.Check();
                return;
            }
            CrewMod.Show(Take(aircraft, me.NetId));
        }

        /// <returns>What to tell the player.</returns>
        private static string Take(Aircraft aircraft, uint me)
        {
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            if (hud == null || hud.aircraft != aircraft || BootHandler.IsBooting)
                return "The targeting isn't ready yet.";
            List<Holder> order = Aboard.Order(aircraft);
            if (!TargetOrder.TryFrom(order, me, out Holder from))
                return "Nobody else aboard has a target locked.";
            List<uint> own = SharedCamera.OwnIds(aircraft), take = TargetOrder.ToTake(from, own);
            List<Unit> theirs = Aboard.UnitsOf(from.Player);
            int taken = 0;
            foreach (uint id in take)
            {
                Unit? unit = theirs.Find(one => one != null && one.persistentID.Id == id);
                // The game's own target key only picks what has a marker on the HUD, and a missile without one can't be locked.
                if (unit == null || unit.disabled || hud.IsTargetSelected(unit) || (unit is Missile && !hud.MarkerExists(unit)))
                    continue;
                hud.SelectUnit(unit);
                if (hud.IsTargetSelected(unit))
                    taken++;
            }
            Plugin.Log.LogInfo($"Taken over from {from.Word}: {taken} of {from.Locked.Count}, with {own.Count} of this player's own before.");
            return take.Count == 0 ? $"You have {from.Word}'s targets locked already." : taken == 0 ? $"{from.Word}'s targets can't be locked now." : taken == 1 ? $"Locked: 1 target of {from.Word}." : $"Locked: {taken} targets of {from.Word}.";
        }
    }
}
