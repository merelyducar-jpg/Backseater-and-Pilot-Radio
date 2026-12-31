using System.Collections.Generic;

namespace PilotRadio
{
    /// <summary>
    /// How loud each player is for the one at this PC, on the radio and on the intercom. Like the mutes it's only for this PC, nobody is told, and it's
    /// kept in the settings.
    /// </summary>
    internal static class Volumes
    {
        private static VolumeList _list = new VolumeList("");
        private static string? _read;
        /// <summary>For each voice in this match, because a new call asks for it.</summary>
        private static readonly Dictionary<uint, float> Known = new Dictionary<uint, float>();

        private static VolumeList List
        {
            get
            {
                string now = Settings.Volumes.Value;
                if (now != _read)
                {
                    _read = now;
                    _list = new VolumeList(now);
                    Known.Clear();
                }
                return _list;
            }
        }

        public static float Of(ulong steam) => List.Of(steam);

        public static int Count => List.Count;

        public static float For(uint talker)
        {
            VolumeList list = List;
            if (list.Count == 0 || talker == Talk.Myself)
                return 1f;
            if (Known.TryGetValue(talker, out float volume))
                return volume;
            ulong steam = World.SteamOf(talker);
            // Not known yet, so it's asked again with the next call.
            return steam == 0 ? 1f : Known[talker] = list.Of(steam);
        }

        public static void Set(uint player, ulong steam, float volume)
        {
            VolumeList list = List;
            list.Set(steam, volume);
            Known.Clear();
            // In the middle of a word too.
            Air.Volume(player, list.Of(steam));
            Settings.Volumes.Value = _read = list.ToString();
        }

        /// <summary>The numbers of players begin again with every match.</summary>
        public static void Forget() => Known.Clear();
    }
}
