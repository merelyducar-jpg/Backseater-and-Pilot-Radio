using UnityEngine.UI;

namespace RadarsLayer
{
    /// <summary>What the side knows about the unit behind a map symbol, and nothing beyond that.</summary>
    internal static class Contacts
    {
        public static bool Hostile(Unit unit, FactionHQ side)
        {
            FactionHQ theirs = unit.NetworkHQ;
            return theirs != null && theirs != side;
        }

        /// <summary>
        /// The game's own answer to "current or remembered". It goes by when the contact was last reported, not by where it
        /// really is.
        /// </summary>
        public static Track TrackOf(Unit unit, FactionHQ side)
        {
            TrackingInfo track = side.GetTrackingData(unit.persistentID);
            return track == null ? Track.None : track.Observed() ? Track.Observed : Track.Remembered;
        }

        public static bool Shown(UnitMapIcon icon)
        {
            Image symbol = icon.iconImage;
            return symbol != null && symbol.isActiveAndEnabled;
        }

        /// <summary>The map has a symbol for it, even if the map itself is closed at the moment.</summary>
        public static bool HasSymbol(UnitMapIcon icon) =>
            icon != null && icon.gameObject.activeSelf && icon.iconImage != null && icon.iconImage.enabled;

        /// <summary>
        /// Only asked about a building without a track. The stock map takes the symbol away when a unit is destroyed. Other
        /// mods can keep it as a wreck, which shouldn't be ringed as a radar.
        /// </summary>
        public static bool Standing(Unit unit, in TypeFacts type) => type.Platform == Platform.Building && !unit.disabled;
    }
}
