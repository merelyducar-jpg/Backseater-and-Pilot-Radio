using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace CrewCore
{
    /// <summary>
    /// The game's own panel with the weapon and the countermeasures, on a crew member's HUD. It works as it does for somebody who
    /// flies: always there, except while the big map is open, and it shows what they have picked of what's theirs.
    /// </summary>
    internal static class SeatHud
    {
        private static readonly AccessTools.FieldRef<CombatHUD, GameObject> Panel = AccessTools.FieldRefAccess<CombatHUD, GameObject>("topRightPanel");
        private static readonly AccessTools.FieldRef<CombatHUD, GameObject> Counters = AccessTools.FieldRefAccess<CombatHUD, GameObject>("countermeasureBackground");
        private static readonly AccessTools.FieldRef<CombatHUD, WeaponStatus> Status = AccessTools.FieldRefAccess<CombatHUD, WeaponStatus>("weaponStatus");
        private static readonly AccessTools.FieldRef<WeaponStatus, GameObject> Weapon = AccessTools.FieldRefAccess<WeaponStatus, GameObject>("weaponPanel");

        private static readonly HudReturn Back = new HudReturn();
        private static readonly List<string> Off = new List<string>();
        private static readonly List<Transform> Parts = new List<Transform>();
        private static Aircraft? _aircraft;
        private static float _nextWord;
        private static int _times;

        private static bool _flares;
        private static int _kind = -1, _count = -1;
        private static float _nextCount;

        public static void Tick()
        {
            Aircraft? aircraft = SeatView.Aircraft;
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            bool open = DynamicMap.mapMaximized;
            if (aircraft == null || hud == null || map == null || !ReferenceEquals(aircraft, _aircraft))
            {
                _aircraft = aircraft;
                _flares = false;
                _kind = -1;
                Back.Forget(open);
                return;
            }
            Parts.Clear();
            Add(Panel(hud));
            if (Parts.Count == 0)
                return;
            // An aircraft without one of them has nothing to show there.
            if (aircraft.countermeasureManager != null && aircraft.countermeasureManager.StationCount > 0)
                Add(Counters(hud));
            else
                Empty(Counters(hud));
            if (Status(hud) is WeaponStatus status && status != null)
                if (SeatView.OnPanel != null)
                    Add(Weapon(status));
                else
                    Empty(Weapon(status));
            // The game has a setting for films, without a HUD. That's the player's own wish.
            if (!Back.Due(open, SeatView.InCockpit && !GameplayUI.GameIsPaused && !PlayerSettings.cinematicMode, Parts.TrueForAll(Shown), Time.unscaledDeltaTime))
                return;
            // Only where the small map belongs, and never the map itself: it could still lie in the big one's frame.
            Transform? small = map.hudMapAnchor;
            if (Parts.TrueForAll(Shown) && (small == null || Shown(small)))
                return;
            if (small != null)
                Parts.Add(small);
            Off.Clear();
            Parts.ForEach(Name);
            // The game's own way first, as for somebody who flies. Whatever that leaves off is switched on by hand.
            FlightHud.EnableCanvas(true);
            DynamicMap.EnableCanvas(true);
            Parts.ForEach(Raise);
            if (SeatView.OnPanel is WeaponStation picked)
                hud.ShowWeaponStation(picked);
            _times++;
            if (Time.unscaledTime < _nextWord)
                return;
            _nextWord = Time.unscaledTime + 20f;
            Mod.Log.LogInfo($"The HUD's panel and small map are back{(_times > 1 ? $", {_times} times since the last word on it" : "")}. The game had switched off: {string.Join(", ", Off)}.");
            _times = 0;
        }

        /// <summary>
        /// The countermeasures on the panel are the ones that this crew member would use, from the moment they get them, with as many
        /// as are left. Otherwise the pilot's last choice would stay there, or come back with the next flare. While they don't have them,
        /// it's what the pilot has picked, and nothing in the aircraft is changed for that.
        /// </summary>
        /// <param name="mine">This player has them now.</param>
        /// <param name="kind">The kind they've picked. In the moment they get them it's the one that's picked in the aircraft.</param>
        /// <param name="next">They've just pressed the key for the next one.</param>
        public static void Countermeasures(Aircraft aircraft, bool mine, ref byte kind, bool next)
        {
            CountermeasureManager all = aircraft.countermeasureManager;
            if (all == null || all.StationCount == 0)
            {
                _flares = false;
                return;
            }
            if (!mine)
            {
                _flares = false;
                if (!(all.activeIndex is byte theirs) || (theirs == _kind && Time.unscaledTime < _nextCount))
                    return;
                _nextCount = Time.unscaledTime + 0.25f;
                int left = CrewSync.Stock.Left(aircraft, theirs);
                if (theirs == _kind && left == _count)
                    return;
                (_kind, _count) = (theirs, left);
                all.UpdateHUD();
                return;
            }
            if (!_flares)
            {
                kind = all.activeIndex ?? 0;
                _kind = -1;
            }
            _flares = true;
            if (next)
                kind = (byte)((kind + 1) % all.StationCount);
            if (kind >= all.StationCount)
                kind = 0;
            bool other = kind != _kind || all.activeIndex != kind;
            if (!other && Time.unscaledTime < _nextCount)
                return;
            _nextCount = Time.unscaledTime + 0.25f;
            int count = CrewSync.Stock.Left(aircraft, kind);
            if (!other && count == _count)
                return;
            (_kind, _count) = (kind, count);
            all.activeIndex = kind;
            all.UpdateHUD();
        }

        private static void Empty(GameObject? part)
        {
            if (part != null && part.activeSelf)
                part.SetActive(false);
        }

        private static void Add(GameObject? part)
        {
            if (part != null)
                Parts.Add(part.transform);
        }

        private static bool Shown(Transform from)
        {
            if (!from.gameObject.activeInHierarchy)
                return false;
            for (Transform? one = from; one != null; one = one.parent)
                if ((one.TryGetComponent(out Canvas canvas) && !canvas.enabled) || (one.TryGetComponent(out CanvasGroup group) && group.alpha <= 0f))
                    return false;
            return true;
        }

        /// <summary>What's off of this and all it lies in, for the log.</summary>
        private static void Name(Transform from)
        {
            for (Transform? one = from; one != null; one = one.parent)
                if (!Off.Contains(one.name) && (!one.gameObject.activeSelf || (one.TryGetComponent(out Canvas canvas) && !canvas.enabled) || (one.TryGetComponent(out CanvasGroup group) && group.alpha <= 0f)))
                    Off.Add(one.name);
        }

        /// <summary>This and all it lies in.</summary>
        private static void Raise(Transform from)
        {
            for (Transform? one = from; one != null; one = one.parent)
            {
                if (!one.gameObject.activeSelf)
                    one.gameObject.SetActive(true);
                if (one.TryGetComponent(out Canvas canvas) && !canvas.enabled)
                    canvas.enabled = true;
                if (one.TryGetComponent(out CanvasGroup group) && group.alpha <= 0f)
                    group.alpha = 1f;
            }
        }
    }
}
