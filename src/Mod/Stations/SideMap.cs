using System.Collections.Generic;
using RadarsLayer;
using UnityEngine;

namespace CrewStations
{
    /// <summary>One unit that this player's side knows of, and where they know it to be.</summary>
    internal readonly struct Known
    {
        public readonly Unit Unit;

        /// <summary>Its symbol on the game's own map, or null while that has none.</summary>
        public readonly UnitMapIcon? Icon;

        /// <summary>The game's map draws that symbol now. The small one leaves out whatever lies beyond its edge.</summary>
        public readonly bool Drawn;
        public readonly bool Hostile;
        public readonly Track Track;
        public readonly float East, North;

        /// <summary>Clockwise from north, in degrees.</summary>
        public readonly float Turn;

        public uint Id => Unit.persistentID.Id;

        public Known(Unit unit, UnitMapIcon? icon, bool drawn, bool hostile, Track track, float east, float north, float turn) =>
            (Unit, Icon, Drawn, Hostile, Track, East, North, Turn) = (unit, icon, drawn, hostile, track, east, north, turn);
    }

    /// <summary>
    /// Everything this player's side knows of right now. Up to 0.17.0 this went by the symbols that the game's map draws at the
    /// moment, and the small map only draws what lies within its edge: on 28 December 2026 a specialist's list stayed empty while
    /// the HUD marked an enemy. Now a hostile contact counts when the side has a track of it, which is the list that the game's
    /// own map and HUD go by. A lost one stays where it was last reported. Nothing here asks a lost contact where it is.
    /// </summary>
    internal static class SideMap
    {
        private static readonly HashSet<uint> _had = new HashSet<uint>();
        private static (int, int, int, int) _told;
        private static float _next;

        public static List<Known> Read(GameView view, Aircraft? but = null)
        {
            var known = new List<Known>();
            if (view.Map is null || view.Side is null || !Rules.MayShow(view.View, true) || view.Map.mapDisplayFactor <= 0f)
                return known;
            _had.Clear();
            int drawn = 0, hidden = 0, bare = 0, own = 0;
            foreach (MapIcon icon in view.Map.mapIcons)
            {
                if (!(icon is UnitMapIcon symbol) || symbol == null || symbol.unit == null || symbol.unit == but || !TryRead(view, symbol.unit, symbol, out Known one) || !_had.Add(one.Id))
                    continue;
                known.Add(one);
                if (!one.Hostile)
                    own++;
                else if (one.Drawn)
                    drawn++;
                else
                    hidden++;
            }
            foreach (KeyValuePair<PersistentID, TrackingInfo> track in view.Side.trackingDatabase)
            {
                if (_had.Contains(track.Key.Id) || !track.Key.TryGetUnit(out Unit unit) || unit == null || unit == but || !TryRead(view, unit, null, out Known one) || !_had.Add(one.Id))
                    continue;
                known.Add(one);
                bare++;
            }
            Tell((drawn, hidden, bare, own));
            return known;
        }

        /// <summary>One contact by its number, by the same rule.</summary>
        public static bool TryFind(GameView view, uint id, out Known known)
        {
            known = default;
            if (id == 0 || view.Map is null || view.Side is null || !Rules.MayShow(view.View, true) || view.Map.mapDisplayFactor <= 0f)
                return false;
            foreach (MapIcon icon in view.Map.mapIcons)
                if (icon is UnitMapIcon symbol && symbol != null && symbol.unit != null && symbol.unit.persistentID.Id == id)
                    return TryRead(view, symbol.unit, symbol, out known);
            foreach (KeyValuePair<PersistentID, TrackingInfo> track in view.Side.trackingDatabase)
                if (track.Key.Id == id)
                    return track.Key.TryGetUnit(out Unit unit) && unit != null && TryRead(view, unit, null, out known);
            return false;
        }

        private static bool TryRead(GameView view, Unit unit, UnitMapIcon? icon, out Known known)
        {
            known = default;
            FactionHQ side = view.Side!;
            if (unit.definition == null || unit.disabled)
                return false;
            bool drawn = icon != null && Contacts.HasSymbol(icon), hostile = Contacts.Hostile(unit, side), own = unit.NetworkHQ == side;
            Track track = hostile ? Contacts.TrackOf(unit, side) : Track.None;
            if (!KnownRules.Counts(hostile, own, track != Track.None, drawn))
                return false;
            float east, north, turn = 0f;
            if (drawn)
            {
                Transform place = icon!.iconImage.transform;
                Vector3 at = place.localPosition / view.Map!.mapDisplayFactor;
                (east, north, turn) = (at.x, at.y, -place.localEulerAngles.z);
            }
            else
            {
                TrackingInfo? info = hostile ? side.GetTrackingData(unit.persistentID) : null;
                // Where it is only while the side sees it. After that, where it was reported last.
                GlobalPosition at = info == null ? unit.GlobalPosition() : track == Track.Observed ? info.GetPosition() : info.lastKnownPosition;
                (east, north) = (at.x, at.z);
                if ((own || track == Track.Observed) && !(unit.definition is BuildingDefinition) && (unit is Aircraft || unit is Missile || unit.definition is ShipDefinition))
                    turn = unit.transform.eulerAngles.y;
            }
            known = new Known(unit, icon, drawn, hostile, track, east, north, turn);
            return true;
        }

        /// <summary>For the log, so a list that's too short can be told from a quiet sky: at most every 20 seconds, and only when it has changed.</summary>
        private static void Tell((int Drawn, int Hidden, int Bare, int Own) now)
        {
            if (now == _told || Time.unscaledTime < _next)
                return;
            _told = now;
            _next = Time.unscaledTime + 20f;
            Plugin.Log.LogInfo($"Contacts: {now.Drawn + now.Hidden + now.Bare} hostile on our side's list. The game's map draws {now.Drawn} of them now, leaves out {now.Hidden}, and has no symbol for {now.Bare}. {now.Own} others.");
        }
    }
}
