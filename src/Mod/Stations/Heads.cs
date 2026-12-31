using UnityEngine;

namespace CrewStations
{
    /// <summary>
    /// The game moves a pilot's head up to 20 cm to the side they look to, and swings it with the aircraft. From a seat that's close
    /// to a window that takes it so near that the frame is out of sight, and it looks as if one had left the aircraft. Close to a
    /// monitor of ours the head would go into it. So all of it together goes no further from the seat's own eye point than there's
    /// room in this seat. The game sets the head's place anew in every frame, so there's nothing to put back.
    /// </summary>
    internal static class Heads
    {
        /// <param name="told">Whether it has been in the log already.</param>
        public static void Stay(Aircraft aircraft, Transform head, Room room, ref bool told)
        {
            Transform rest = aircraft.cockpitViewPoint;
            if (rest == null)
                return;
            Vector3 at = Quaternion.Inverse(rest.rotation) * (head.position - rest.position), kept = Wing.Of(room.Keep((at.x, at.y, at.z)));
            if ((kept - at).sqrMagnitude < 1e-8f)
                return;
            head.position = rest.position + rest.rotation * kept;
            // The first one that anybody could notice goes in the log, not the tenth of a millimetre before it.
            if (told || (kept - at).sqrMagnitude < 1e-4f)
                return;
            told = true;
            Plugin.Log.LogInfo($"The head stays inside the cockpit: the game had it at ({at.x:0.000}, {at.y:0.000}, {at.z:0.000}) m from its rest, now ({kept.x:0.000}, {kept.y:0.000}, {kept.z:0.000}).");
        }
    }
}
