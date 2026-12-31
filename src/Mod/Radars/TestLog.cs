using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace RadarsLayer
{
    /// <summary>
    /// Evidence for the playtest, in BepInEx/LogOutput.log. Only about symbols this player's map already shows, at the place
    /// where the map shows them.
    /// </summary>
    internal static class TestLog
    {
        private static bool _typesWritten;

        internal sealed class Tally
        {
            private readonly StringBuilder _lines = new StringBuilder();
            private readonly Dictionary<Ring, int> _rings = new Dictionary<Ring, int>();
            private bool _anchorWritten;

            public void Add(DynamicMap map, UnitMapIcon icon, Unit unit, in TypeFacts type, Evidence evidence, Track track, Ring ring)
            {
                _rings.TryGetValue(ring, out int count);
                _rings[ring] = count + 1;
                if (ring == Ring.None)
                    return;
                if (!_anchorWritten)
                {
                    _anchorWritten = true;
                    Transform symbol = icon.iconImage.transform;
                    _lines.Append("\n  anchor: symbol is ").Append(symbol == icon.transform ? "the icon object itself" : "a child of the icon object")
                        .Append(", parents ").Append(Path(symbol, map.transform));
                }
                Vector3 at = icon.iconImage.transform.localPosition;
                float scale = map.mapDisplayFactor > 0f ? map.mapDisplayFactor : 1f;
                _lines.Append("\n  #").Append(unit.persistentID.Id).Append(' ').Append(unit.definition.unitName)
                    .Append(" | ").Append(type.Platform).Append(" | ").Append(evidence)
                    .Append(" | ").Append(track).Append(" -> ").Append(ring)
                    .Append(" | symbol at ").Append(Number(at.x / scale)).Append(", ").Append(Number(at.y / scale));
            }

            public void Write(View view)
            {
                var head = new StringBuilder("RADARS on. View ").Append(view)
                    .Append(", mission time ").Append(Number(Time.timeSinceLevelLoad)).Append(" s, radar lines noted from ")
                    .Append(EmitterReports.Count).Append(" contacts. Rings:");
                foreach (Ring ring in new[] { Ring.Solid, Ring.Dashed, Ring.Neutral })
                    head.Append(' ').Append(ring).Append(' ').Append(_rings.TryGetValue(ring, out int count) ? count : 0).Append(',');
                head.Append(" symbols of radar types left alone for want of a track ").Append(_rings.TryGetValue(Ring.None, out int none) ? none : 0).Append('.');
                Plugin.Log.LogInfo(head.Append(_lines).ToString());
            }

            private static string Path(Transform from, Transform top)
            {
                var names = new List<string>();
                for (Transform t = from; t != null && names.Count < 8; t = t.parent)
                {
                    names.Add(t.name);
                    if (t == top)
                        break;
                }
                return string.Join(" < ", names);
            }
        }

        /// <summary>Every unit type in the encyclopedia with a claim to being a radar, and what the layer makes of it.</summary>
        public static void TypesOnce()
        {
            if (_typesWritten)
                return;
            _typesWritten = true;
            Encyclopedia book = Encyclopedia.i;
            if (book == null)
                return;
            var lines = new StringBuilder("Unit types with a radar class, radar rating or radar on the template:");
            Add(lines, book.vehicles);
            Add(lines, book.buildings);
            Add(lines, book.ships);
            Add(lines, book.aircraft);
            Plugin.Log.LogInfo(lines.ToString());
        }

        private static void Add<T>(StringBuilder lines, List<T> types) where T : UnitDefinition
        {
            if (types == null)
                return;
            foreach (T type in types)
            {
                if (type == null)
                    continue;
                TypeFacts facts = UnitTypes.Of(type);
                if (!facts.ClassedAsRadar && facts.RadarIdentity <= 0f && !facts.CarriesRadar)
                    continue;
                lines.Append("\n  ").Append(facts.Platform).Append(" | ").Append(type.unitName).Append(" (").Append(type.code)
                    .Append(", bogey name \"").Append(type.bogeyName).Append("\") | RDR class ").Append(facts.ClassedAsRadar ? "yes" : "no")
                    .Append(" | radar rating ").Append(facts.RadarIdentity.ToString("0.##", CultureInfo.InvariantCulture))
                    .Append(" | radar on template ").Append(facts.CarriesRadar ? "yes" : "no")
                    .Append(" | ").Append(Rules.Judge(facts, false, false));
            }
        }

        private static string Number(float value) => value.ToString("0", CultureInfo.InvariantCulture);
    }
}
