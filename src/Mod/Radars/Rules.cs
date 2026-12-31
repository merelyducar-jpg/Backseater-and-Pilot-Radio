namespace RadarsLayer
{
    /// <summary>What kind of thing a unit type is. Anything the layer never marks is Other.</summary>
    internal enum Platform { Other, Vehicle, Building, Ship, Aircraft }

    /// <summary>Facts about a unit TYPE, the same for every unit of that type. Nothing here comes from a unit in the world.</summary>
    internal readonly struct TypeFacts
    {
        public readonly Platform Platform;

        /// <summary>The game's own class for this type is RDR (VehicleType.RDR or BuildingType.RDR).</summary>
        public readonly bool ClassedAsRadar;

        /// <summary>TypeIdentity.radar, the game's rating of how much this type counts as a radar.</summary>
        public readonly float RadarIdentity;

        /// <summary>The type's template has a radar on it.</summary>
        public readonly bool CarriesRadar;

        public TypeFacts(Platform platform, bool classedAsRadar, float radarIdentity, bool carriesRadar)
        {
            Platform = platform;
            ClassedAsRadar = classedAsRadar;
            RadarIdentity = radarIdentity;
            CarriesRadar = carriesRadar;
        }
    }

    /// <summary>Why a contact counts as a radar source. None of these say that it is transmitting now.</summary>
    internal enum Evidence
    {
        None,

        /// <summary>The game classes the type as a radar.</summary>
        RadarPlatform,

        /// <summary>A vehicle, building or ship of a type that carries a radar.</summary>
        RadarCarrier,

        /// <summary>The stock map showed this player a radar line from this contact while the side was tracking it.</summary>
        ReportedEmitter,

        /// <summary>An aircraft of a type that carries a radar, with no report. Off unless the player asks for it.</summary>
        CapableAircraft
    }

    internal enum Track { None, Observed, Remembered }

    internal enum Ring
    {
        None,
        Solid,
        Dashed,

        /// <summary>The stock map shows it, but there's no track to tell current from remembered.</summary>
        Neutral
    }

    internal enum View
    {
        /// <summary>The player's own side's map.</summary>
        Team,
        NoMission,

        /// <summary>No side, or another side than the player's: the map may show everything.</summary>
        Unrestricted,

        /// <summary>The HUD belongs to an aircraft someone else flies.</summary>
        CrewSeat
    }

    /// <summary>Every decision the layer makes, without any game or Unity types, so it can be tested outside the game.</summary>
    internal static class Rules
    {
        /// <summary>Half of the scale the game uses. Public code for an older build reads it the same way.</summary>
        public const float RadarIdentityThreshold = 0.5f;

        public static Evidence Judge(in TypeFacts type, bool reportedEmitter, bool includeCapableAircraft)
        {
            if (type.Platform == Platform.Other)
                return Evidence.None;
            if (type.ClassedAsRadar || type.RadarIdentity > RadarIdentityThreshold)
                return Evidence.RadarPlatform;
            if (reportedEmitter)
                return Evidence.ReportedEmitter;
            if (!type.CarriesRadar)
                return Evidence.None;
            if (type.Platform != Platform.Aircraft)
                return Evidence.RadarCarrier;
            return includeCapableAircraft ? Evidence.CapableAircraft : Evidence.None;
        }

        /// <param name="iconShown">The stock map is drawing the contact's symbol.</param>
        /// <param name="standing">A building that hasn't been destroyed. It can't move, so its symbol can't mislead.</param>
        public static Ring RingFor(Evidence evidence, bool hostile, bool iconShown, Track track, bool standing)
        {
            if (evidence == Evidence.None || !hostile || !iconShown)
                return Ring.None;
            return track switch
            {
                Track.Observed => Ring.Solid,
                Track.Remembered => Ring.Dashed,
                // The stock map draws a unit without a track where it really is, so anything that moves stays unmarked.
                _ => standing ? Ring.Neutral : Ring.None
            };
        }

        /// <summary>
        /// A radar line only counts for a contact the side is tracking at that moment and that has a symbol to attach to.
        /// Otherwise it's a direction, and tying it to a contact later would be a guess.
        /// </summary>
        public static bool AcceptReport(bool hostile, bool iconShown, Track track) =>
            hostile && iconShown && track == Track.Observed;

        public static View ViewFor(bool inMission, bool mapHasSide, bool sideIsOurs, bool someoneElsesHud)
        {
            if (!inMission)
                return View.NoMission;
            if (!mapHasSide || !sideIsOurs)
                return View.Unrestricted;
            return someoneElsesHud ? View.CrewSeat : View.Team;
        }

        public static bool MayShow(View view, bool allowInCrewSeat) =>
            view == View.Team || (view == View.CrewSeat && allowInCrewSeat);
    }

    /// <summary>
    /// Whether the layer is on, and for which map, side and sortie. Keys are compared by reference, and a destroyed object
    /// has to be passed as null.
    /// </summary>
    internal sealed class Session
    {
        private object? _map;
        private object? _side;
        private object? _sortie;

        public bool On { get; private set; }

        public void Toggle() => On = !On;

        /// <summary>
        /// Call with what is true now. Returns true if everything remembered belongs to an earlier map, side or sortie and has
        /// to go. Taking off after switching the layer on in the hangar is the start of a sortie, not the end of one.
        /// </summary>
        public bool Sync(object? map, object? side, object? sortie)
        {
            bool ended = (_map != null && !ReferenceEquals(_map, map))
                         || (_side != null && !ReferenceEquals(_side, side))
                         || (_sortie != null && !ReferenceEquals(_sortie, sortie));
            _map = map;
            _side = side;
            _sortie = sortie;
            if (ended)
                On = false;
            return ended;
        }
    }
}
