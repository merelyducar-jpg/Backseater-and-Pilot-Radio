using System.Collections.Generic;

namespace PilotRadio
{
    /// <summary>
    /// Who the player at this PC doesn't want to hear, on the radio or on the intercom. It's only for this PC: the others go on hearing them,
    /// and nobody is told. It's kept in the settings, so it lasts from match to match.
    /// </summary>
    internal static class Mutes
    {
        private static MuteList _list = new MuteList("");
        private static string? _read;
        /// <summary>For each voice in this match, because it's asked for every packet.</summary>
        private static readonly Dictionary<uint, bool> Known = new Dictionary<uint, bool>();

        private static MuteList List
        {
            get
            {
                string now = Settings.Muted.Value;
                if (now != _read)
                {
                    _read = now;
                    _list = new MuteList(now);
                    Known.Clear();
                }
                return _list;
            }
        }

        public static bool Has(ulong steam) => List.Has(steam);

        public static int Count => List.Count;

        public static bool Silent(uint talker)
        {
            MuteList list = List;
            if (Known.TryGetValue(talker, out bool muted))
                return muted;
            ulong steam = World.SteamOf(talker);
            // Not known yet, so it's asked again with the next packet.
            return steam != 0 && (Known[talker] = list.Has(steam));
        }

        public static void Set(uint player, ulong steam, bool muted)
        {
            MuteList list = List;
            list.Set(steam, muted);
            Known.Clear();
            // In the middle of a word too.
            if (muted)
                Air.Silence(player);
            Settings.Muted.Value = _read = list.ToString();
            Plugin.Log.LogInfo($"Player {player} is {(muted ? "muted" : "heard again")}.");
        }

        /// <summary>The numbers of players begin again with every match.</summary>
        public static void Forget() => Known.Clear();
    }
}
