using System;
using System.Collections.Generic;
using CrewCore;
using UnityEngine;

namespace CrewSync
{
    /// <summary>
    /// What the others aboard have locked, on this player's own HUD: brackets in one strong colour that none of the game's markers
    /// have, and no text. Each is where this side knows the target to be, and one nobody sees any more stays where it was seen last.
    /// </summary>
    internal static class CrewLocks
    {
        /// <summary>Not close to any of the game's: its own locks are yellow and green, its units blue, red and grey.</summary>
        public static readonly Color Usual = new Color(1f, 0.25f, 1f);

        public static Func<bool> Wanted = () => true;
        public static Func<Color> Colour = () => Usual;

        private const int Most = 60;

        private static readonly Vector3[] Corners = new Vector3[4];
        private static readonly Dictionary<uint, bool> Locked = new Dictionary<uint, bool>();
        private static readonly CrewStations.Guard Safe = new CrewStations.Guard(int.MaxValue - 1);
        private static int _told;

        /// <summary>From the part's own OnGUI. If it fails again and again it rests, and then it's tried again.</summary>
        public static void OnGui()
        {
            if (!Safe.MayRun(Time.unscaledTime) || !Wanted() || Event.current.type != EventType.Repaint)
                return;
            Color before = GUI.color;
            try { Draw(); }
            catch (Exception e)
            {
                Safe.Failed(Time.unscaledTime);
                Plugin.Log.LogWarning($"Brackets around what the others aboard have locked: {e}");
            }
            finally { GUI.color = before; }
        }

        /// <summary>Everything the others have, once each, and whether it's the first on somebody's list.</summary>
        private static void Gather(Crew crew)
        {
            Locked.Clear();
            uint me = Game.MyId;
            foreach (uint aboard in crew.Seats)
            {
                if (aboard == 0 || aboard == me)
                    continue;
                uint[] theirs = CrewNet.TargetsOf(aboard, crew.Aircraft);
                for (int i = 0; i < theirs.Length && Locked.Count < Most; i++)
                    Locked[theirs[i]] = i == 0 || (Locked.TryGetValue(theirs[i], out bool first) && first);
            }
        }

        private static void Draw()
        {
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            CameraStateManager looks = SceneSingleton<CameraStateManager>.i;
            if (!(CrewNet.Mine is Crew crew) || GameplayUI.UIHidden || DynamicMap.mapMaximized || BoardWindow.Open || hud == null || hud.aircraft == null || looks == null || looks.mainCamera == null
                || hud.aircraft.persistentID.Id != crew.Aircraft || !hud.aircraft.Ignition || !hud.isActiveAndEnabled || looks.followingUnit != hud.aircraft)
                return;
            Gather(crew);
            FactionHQ side = hud.aircraft.NetworkHQ;
            Color ink = Colour();
            var shade = new Color(0f, 0f, 0f, 0.75f * ink.a);
            foreach (KeyValuePair<uint, bool> one in Locked)
            {
                if (side == null || !new PersistentID { Id = one.Key }.TryGetUnit(out Unit unit) || unit == null || !(side.GetKnownPosition(unit) is GlobalPosition place))
                    continue;
                Vector3 seen = looks.mainCamera.WorldToScreenPoint(place.ToLocalPosition());
                float reach = Brackets.Reach(Marker(hud, unit), Screen.height), thick = Brackets.Thick(one.Value, Screen.height);
                // Behind the player, or on one of the cockpit's screens, where a mark of something outside would only be in the way.
                if (seen.z <= 0f || CrewStations.Cover.Hides(seen.x, seen.y, reach))
                    continue;
                float down = Screen.height - seen.y;
                Fill(Brackets.Bars(seen.x, down, reach, thick, Math.Max(1f, Screen.height / 1080f)), shade);
                Fill(Brackets.Bars(seen.x, down, reach, thick, 0f), ink);
            }
            if (Locked.Count == _told)
                return;
            _told = Locked.Count;
            Plugin.Log.LogInfo($"Locks of the others aboard on this HUD: {_told}.");
        }

        private static void Fill((float X, float Y, float Wide, float High)[] bars, Color ink)
        {
            GUI.color = ink;
            foreach ((float x, float y, float wide, float tall) in bars)
                GUI.DrawTexture(new Rect(x, y, wide, tall), Texture2D.whiteTexture);
        }

        /// <summary>How large the game's marker of that unit is on the screen, or 0.</summary>
        private static float Marker(CombatHUD hud, Unit unit)
        {
            if (!hud.TryGetMarker(unit, out HUDUnitMarker marker) || marker?.image == null || !marker.image.isActiveAndEnabled || marker.image.canvas == null)
                return 0f;
            Canvas canvas = marker.image.canvas.rootCanvas;
            Camera? through = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            marker.image.rectTransform.GetWorldCorners(Corners);
            Vector2 size = RectTransformUtility.WorldToScreenPoint(through, Corners[2]) - RectTransformUtility.WorldToScreenPoint(through, Corners[0]);
            return Math.Max(Math.Abs(size.x), Math.Abs(size.y));
        }
    }
}
