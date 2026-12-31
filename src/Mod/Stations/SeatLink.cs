using CrewSync;

namespace CrewStations
{
    /// <summary>
    /// The way to the others aboard: a few bytes for each seat, which the host only takes from whoever sits there. Without a host
    /// who has this mod, everyone's screens stay their own.
    /// </summary>
    internal static class SeatLink
    {
        /// <summary>After this many seconds without news, nothing is known about a screen any more. While someone sits there, there's news every second.</summary>
        public const float Stale = 3f;

        /// <summary>What's told here reaches the others who can use it.</summary>
        public static bool On => Settings.SharedScreens && SharedScreens.Connected;

        /// <summary>For the seat this player has. The host drops it for any other.</summary>
        public static void Share(uint aircraft, int seat, byte[] told) => SharedScreens.Share(aircraft, seat, told);

        /// <summary>The last news of the screen at someone else's seat, and from whom, or null when there's none that still counts.</summary>
        public static byte[]? Latest(uint aircraft, int seat, out uint player)
        {
            player = 0;
            float age = 0f;
            byte[]? told = On ? SharedScreens.Latest(aircraft, seat, out player, out age) : null;
            return age <= Stale ? told : null;
        }
    }

    /// <summary>
    /// The way to the jamming pods: the PC that flies the aircraft does what the specialist's page says, and tells what each pod is
    /// really doing there.
    /// </summary>
    internal static class JamLink
    {
        /// <summary>After this many seconds without news from the pilot's PC, nothing is known about the pods any more. There's news every second.</summary>
        public const float Stale = 3f;

        /// <summary>Orders get as far as the host.</summary>
        public static bool On => SharedJammer.Connected;

        /// <summary>The host and the pilot's PC only go by it for whoever has the jammer.</summary>
        public static void Order(uint aircraft, bool on, uint[] targets) => SharedJammer.Order(aircraft, on, targets);

        /// <summary>For each pod the target it's jamming now, or 0. Null while the pilot's PC says nothing.</summary>
        public static uint[]? Latest(uint aircraft)
        {
            uint[]? doing = SharedJammer.Latest(aircraft, out float age);
            return age <= Stale ? doing : null;
        }
    }
}
