using System;
using System.Collections.Generic;

namespace RadarsLayer
{
    /// <summary>
    /// Contacts the stock map has shown this player a radar line from. Kept while the layer is off as well, so that switching
    /// it on includes earlier ones. Says "was seen emitting", never "is emitting".
    /// </summary>
    internal static class EmitterReports
    {
        private static readonly HashSet<PersistentID> Reported = new HashSet<PersistentID>();
        private static readonly CrewStations.Guard Safe = new CrewStations.Guard(int.MaxValue - 1);

        public static int Count => Reported.Count;

        public static bool Has(Unit unit) => Reported.Contains(unit.persistentID);

        public static void Clear() => Reported.Clear();

        public static void Note(DynamicMap map, Unit emitter)
        {
            if (!Safe.MayRun(UnityEngine.Time.unscaledTime))
                return;
            try
            {
                if (emitter == null || map == null || map.HQ == null || Reported.Contains(emitter.persistentID))
                    return;
                bool symbol = map.TryGetIcon(emitter, out UnitMapIcon icon) && Contacts.HasSymbol(icon);
                if (Rules.AcceptReport(Contacts.Hostile(emitter, map.HQ), symbol, Contacts.TrackOf(emitter, map.HQ)))
                    Reported.Add(emitter.persistentID);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Radar warning reports: {e}");
                if (Safe.Failed(UnityEngine.Time.unscaledTime))
                    Plugin.Log.LogError($"Radar warning reports: too many errors, off for {CrewStations.Guard.Rest:0} seconds, and then it's tried again.");
            }
        }
    }
}
