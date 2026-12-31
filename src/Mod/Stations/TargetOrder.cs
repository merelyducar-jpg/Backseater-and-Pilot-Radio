using System.Collections.Generic;

namespace CrewStations
{
    /// <summary>Somebody aboard and what they have locked, newest first.</summary>
    internal readonly struct Holder
    {
        /// <summary>For somebody without a seat of their own in the cockpit, such as a door gunner: they come after everyone who has one.</summary>
        public const int NoSeat = 1000;

        public readonly uint Player;

        /// <summary>0 is the pilot's, and then as the aircraft counts them.</summary>
        public readonly int Seat;

        /// <summary>What the seat is called, in capitals.</summary>
        public readonly string Word;
        public readonly List<uint> Locked;

        public Holder(uint player, int seat, string word, List<uint> locked) { Player = player; Seat = seat; Word = word; Locked = locked; }
    }

    /// <summary>
    /// The aircraft's targets, in one order for everyone aboard and in every aircraft: the pilot's first, then the WSO's or
    /// copilot's, then those of any other seat. Everybody keeps a list of their own and shoots at that. This only says whose
    /// comes first on the target camera and in the lists. No game types.
    /// </summary>
    internal static class TargetOrder
    {
        public static List<Holder> Sort(IEnumerable<Holder> aboard)
        {
            var order = new List<Holder>(aboard);
            order.Sort((a, b) => a.Seat != b.Seat ? a.Seat.CompareTo(b.Seat) : a.Player.CompareTo(b.Player));
            return order;
        }

        /// <summary>Whose targets lead: the first in the order who has any.</summary>
        public static bool TryLead(List<Holder> order, out Holder lead) => TryFirst(order, 0, out lead);

        /// <summary>Whose targets somebody takes over: the first in the order who has any and isn't them.</summary>
        /// <param name="me">Never 0, which is nobody.</param>
        public static bool TryFrom(List<Holder> order, uint me, out Holder from) => TryFirst(order, me, out from);

        private static bool TryFirst(List<Holder> order, uint without, out Holder first)
        {
            int at = order.FindIndex(one => one.Locked.Count > 0 && (without == 0 || one.Player != without));
            first = at < 0 ? default : order[at];
            return at >= 0;
        }

        /// <summary>What's still missing on a list of one's own, in the order to pick it: each pick goes to the front, so theirs is the same way round after the last.</summary>
        public static List<uint> ToTake(Holder from, List<uint> own)
        {
            List<uint> take = from.Locked.FindAll(id => !own.Contains(id));
            take.Reverse();
            return take;
        }
    }

    /// <summary>Everything that's locked aboard, for one of them to look at: where it comes in the order, and who else has it.</summary>
    internal sealed class Locks
    {
        public static readonly Locks None = new Locks(new List<Holder>(), 0);

        private readonly Dictionary<uint, (int Place, string By)> _all = new Dictionary<uint, (int, string)>();

        /// <param name="order">From <see cref="TargetOrder.Sort"/>.</param>
        /// <param name="viewer">Whose screen it's for. What they have themselves has its own mark there.</param>
        public Locks(List<Holder> order, uint viewer)
        {
            foreach (Holder one in order)
                foreach (uint id in one.Locked)
                {
                    bool known = _all.TryGetValue(id, out (int Place, string By) had);
                    string by = one.Player == viewer || (known && had.By.Length > 0) ? known ? had.By : "" : one.Word;
                    _all[id] = (known ? had.Place : _all.Count + 1, by);
                }
        }

        public int Count => _all.Count;

        /// <summary>From 1, or 0 for one that nobody aboard has.</summary>
        public int PlaceOf(uint id) => _all.TryGetValue(id, out (int Place, string By) one) ? one.Place : 0;

        /// <summary>The seat of the first one in the order who has it and isn't the viewer, or nothing.</summary>
        public string By(uint id) => _all.TryGetValue(id, out (int Place, string By) one) ? one.By : "";
    }
}
