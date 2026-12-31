using System.Collections.Generic;

namespace RadarsLayer
{
    /// <summary>
    /// Looks up a unit TYPE in the game's encyclopedia data. The template is the same for every unit of the type, so it can't
    /// give away what a particular unit is carrying, whether its radar works or whether it's on.
    /// </summary>
    internal static class UnitTypes
    {
        private static readonly Dictionary<UnitDefinition, TypeFacts> Known = new Dictionary<UnitDefinition, TypeFacts>();

        public static TypeFacts Of(UnitDefinition type)
        {
            if (!Known.TryGetValue(type, out TypeFacts facts))
                Known[type] = facts = Read(type);
            return facts;
        }

        private static TypeFacts Read(UnitDefinition type)
        {
            var (platform, radarClass) = type switch
            {
                VehicleDefinition vehicle => (Platform.Vehicle, vehicle.vehicleType == VehicleType.RDR),
                BuildingDefinition building => (Platform.Building, building.buildingType == BuildingType.RDR),
                ShipDefinition _ => (Platform.Ship, false),
                AircraftDefinition _ => (Platform.Aircraft, false),
                _ => (Platform.Other, false)
            };
            if (platform == Platform.Other)
                return default;
            bool carries = type.unitPrefab != null && type.unitPrefab.GetComponentInChildren<Radar>(true) != null;
            return new TypeFacts(platform, radarClass, type.typeIdentity.radar, carries);
        }
    }
}
