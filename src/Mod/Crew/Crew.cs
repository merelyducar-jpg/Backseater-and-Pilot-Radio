using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewCore
{
    /// <summary>What can be handed to somebody aboard. From <see cref="Weapons"/> on it's the aircraft's weapon stations, by the game's own numbers.</summary>
    internal static class Job
    {
        public const byte Flight = 0, Flares = 1, Jammer = 2, Radar = 3, Weapons = 16;

        public static byte Weapon(byte station) => (byte)(Weapons + station);
        public static bool IsWeapon(byte job) => job >= Weapons;
        public static byte Station(byte job) => (byte)(job - Weapons);
    }

    /// <summary>One job that this aircraft has, as the crew window shows it.</summary>
    internal readonly struct Fitted
    {
        public readonly byte Id;
        public readonly string Name;

        /// <summary>A gun that somebody aims by hand. Whoever comes aboard first gets those, because the pilot can't aim them and fly.</summary>
        public readonly bool Turret;

        public Fitted(byte id, string name, bool turret = false) { Id = id; Name = name; Turret = turret; }
    }

    /// <summary>The quick ways to hand out everything at once.</summary>
    internal enum Split : byte { Pilot, Crew, Even }

    /// <summary>What somebody asks the host to do. Only the host decides, and everybody hears the outcome.</summary>
    internal enum Wish : byte
    {
        /// <summary>To come aboard, and to leave or take that back.</summary>
        Join, Leave,
        /// <summary>The pilot's answer to somebody who wants to come aboard, by their number.</summary>
        Let, Refuse,
        /// <summary>To another free seat.</summary>
        Move,
        /// <summary>The pilot hands a job to a seat.</summary>
        Give,
        /// <summary>The pilot hands out everything at once.</summary>
        Split,
        /// <summary>Somebody wants a job, or has one and doesn't want it any more.</summary>
        Want, Drop,
        /// <summary>The pilot turns that down.</summary>
        Keep,
        /// <summary>The pilot puts somebody out.</summary>
        Remove,
        /// <summary>Whoever has the radar switches it on or off.</summary>
        Switch,
        /// <summary>The pilot invites somebody into a seat. Taking that back is the second one, and so is their no.</summary>
        Invite, Uninvite,
    }

    /// <summary>
    /// Who sits where in one aircraft, and who runs what. The host has the only one that counts. Everybody else has a copy. No
    /// game types, so all of it is tested without the game.
    /// </summary>
    internal sealed class Crew
    {
        public const int MostSeats = 8, MostWaiting = 8;

        public readonly uint Aircraft;

        /// <summary>Who has each seat, by their number in the game, or 0. The first is the pilot's.</summary>
        public readonly uint[] Seats;

        /// <summary>Those who'd like to come aboard, oldest first.</summary>
        public readonly List<uint> Waiting = new List<uint>();

        /// <summary>Jobs that aren't the pilot's, and the seat that has them.</summary>
        public readonly SortedDictionary<byte, byte> Handed = new SortedDictionary<byte, byte>();

        /// <summary>Who would like which job, oldest first.</summary>
        public readonly List<(byte Seat, byte Job)> Wanted = new List<(byte, byte)>();

        /// <summary>One more with every change.</summary>
        public uint Turn;

        public Crew(uint aircraft, int seats)
        {
            Aircraft = aircraft;
            Seats = new uint[Math.Max(1, Math.Min(seats, MostSeats))];
        }

        public uint Pilot => Seats[0];

        /// <summary>Everyone aboard but the pilot, by their seats.</summary>
        public IEnumerable<uint> Members => Seats.Skip(1).Where(one => one != 0);

        public bool Empty => !Members.Any() && Waiting.Count == 0;

        /// <summary>From 0, or -1 for somebody who isn't aboard.</summary>
        public int SeatOf(uint player)
        {
            for (int seat = Seats.Length - 1; seat >= 0 && player != 0; seat--)
                if (Seats[seat] == player)
                    return seat;
            return -1;
        }

        /// <summary>The seat that has a job. What nobody was given is the pilot's.</summary>
        public int HolderOf(byte job) => Handed.TryGetValue(job, out byte seat) && seat < Seats.Length && Seats[seat] != 0 ? seat : 0;

        public bool Runs(uint player, byte job) => SeatOf(player) is int seat && seat >= 0 && HolderOf(job) == seat;
    }

    /// <summary>What the host lets happen. The rules about the aircraft itself come from outside.</summary>
    internal static class CrewRules
    {
        /// <summary>Seats with a stick. The rest never fly, whatever the pilot does.</summary>
        public static bool MayFly(int seat) => seat <= 1;

        /// <param name="open">Which seats somebody may sit in.</param>
        /// <param name="jobs">What this aircraft has now.</param>
        /// <returns>Null when it's done, or in a few words why it isn't.</returns>
        public static string? Do(Crew crew, Wish wish, uint who, uint whom, byte seat, byte job, Func<int, bool> open, IReadOnlyList<Fitted> jobs)
        {
            int at = crew.SeatOf(who);
            bool pilot = at == 0;
            string? why = Try(crew, wish, who, whom, seat, job, at, pilot, open, jobs);
            if (why == null)
                crew.Turn++;
            return why;
        }

        private static string? Try(Crew crew, Wish wish, uint who, uint whom, byte seat, byte job, int at, bool pilot, Func<int, bool> open, IReadOnlyList<Fitted> jobs)
        {
            bool Has(byte one) => jobs.Any(fitted => fitted.Id == one);
            switch (wish)
            {
                case Wish.Join:
                    if (who == 0 || at >= 0)
                        return "ALREADY ABOARD";
                    if (FreeSeat(crew, open) < 0)
                        return "NO FREE SEAT";
                    if (crew.Waiting.Contains(who))
                        return "ALREADY ASKED";
                    if (crew.Waiting.Count >= Crew.MostWaiting)
                        return "TOO MANY ARE WAITING";
                    crew.Waiting.Add(who);
                    return null;
                case Wish.Leave:
                    if (crew.Waiting.Remove(who))
                        return null;
                    if (at <= 0)
                        return "NOT ABOARD";
                    Vacate(crew, at);
                    return null;
                case Wish.Let:
                    if (!pilot)
                        return "ONLY THE PILOT CAN DO THAT";
                    if (!crew.Waiting.Contains(whom))
                        return "THEY DON'T ASK ANY MORE";
                    // Into the seat they were invited to, if nobody has sat down there meanwhile.
                    int free = seat > 0 && seat < crew.Seats.Length && crew.Seats[seat] == 0 && open(seat) ? seat : FreeSeat(crew, open);
                    if (free < 0)
                        return "NO FREE SEAT";
                    crew.Waiting.Remove(whom);
                    Sit(crew, whom, free, jobs);
                    return null;
                case Wish.Refuse:
                    return !pilot ? "ONLY THE PILOT CAN DO THAT" : crew.Waiting.Remove(whom) ? null : "THEY DON'T ASK ANY MORE";
                case Wish.Move:
                    if (at <= 0)
                        return "NOT IN A CREW SEAT";
                    if (seat == 0 || seat >= crew.Seats.Length || !open(seat) || crew.Seats[seat] != 0)
                        return "THAT SEAT ISN'T FREE";
                    crew.Seats[seat] = who;
                    crew.Seats[at] = 0;
                    // The jobs move along, but for the stick, which isn't in every seat.
                    foreach (byte one in crew.Handed.Where(pair => pair.Value == at).Select(pair => pair.Key).ToList())
                        if (one == Job.Flight && !MayFly(seat))
                            crew.Handed.Remove(one);
                        else
                            crew.Handed[one] = seat;
                    for (int i = 0; i < crew.Wanted.Count; i++)
                        if (crew.Wanted[i].Seat == at)
                            crew.Wanted[i] = (seat, crew.Wanted[i].Job);
                    return null;
                case Wish.Give:
                    if (!pilot)
                        return "ONLY THE PILOT CAN DO THAT";
                    return Hand(crew, seat, job, Has(job));
                case Wish.Split:
                    if (!pilot)
                        return "ONLY THE PILOT CAN DO THAT";
                    if (job > (byte)Split.Even)
                        return "NO SUCH SPLIT";
                    Deal(crew, (Split)job, jobs);
                    return null;
                case Wish.Want:
                    if (at <= 0)
                        return "NOT IN A CREW SEAT";
                    if (!Has(job))
                        return "THIS AIRCRAFT DOESN'T HAVE THAT";
                    if (job == Job.Flight && !MayFly(at))
                        return "THERE'S NO STICK HERE";
                    if (crew.HolderOf(job) == at)
                        return "IT'S YOURS ALREADY";
                    // A gun that nobody aims can be taken without asking.
                    if (crew.HolderOf(job) == 0 && jobs.First(one => one.Id == job).Turret)
                        return Hand(crew, (byte)at, job, true);
                    if (crew.Wanted.Contains(((byte)at, job)))
                        return "ALREADY ASKED";
                    crew.Wanted.Add(((byte)at, job));
                    return null;
                case Wish.Drop:
                    if (at <= 0 || crew.HolderOf(job) != at)
                        return crew.Wanted.Remove(((byte)Math.Max(at, 0), job)) ? null : "IT ISN'T YOURS";
                    crew.Handed.Remove(job);
                    return null;
                case Wish.Keep:
                    return !pilot ? "ONLY THE PILOT CAN DO THAT" : crew.Wanted.Remove((seat, job)) ? null : "THEY DON'T ASK ANY MORE";
                case Wish.Remove:
                    if (!pilot)
                        return "ONLY THE PILOT CAN DO THAT";
                    if (seat == 0 || seat >= crew.Seats.Length || crew.Seats[seat] == 0)
                        return "NOBODY SITS THERE";
                    Vacate(crew, seat);
                    return null;
                case Wish.Switch:
                    return job != Job.Radar || at < 0 || crew.HolderOf(job) != at ? "IT ISN'T YOURS" : null;
                default:
                    return "NOT KNOWN";
            }
        }

        public static int FreeSeat(Crew crew, Func<int, bool> open)
        {
            for (int seat = 1; seat < crew.Seats.Length; seat++)
                if (crew.Seats[seat] == 0 && open(seat))
                    return seat;
            return -1;
        }

        private static string? Hand(Crew crew, byte seat, byte job, bool fitted)
        {
            if (!fitted)
                return "THIS AIRCRAFT DOESN'T HAVE THAT";
            if (seat >= crew.Seats.Length || crew.Seats[seat] == 0)
                return "NOBODY SITS THERE";
            if (job == Job.Flight && !MayFly(seat))
                return "THERE'S NO STICK THERE";
            if (seat == 0)
                crew.Handed.Remove(job);
            else
                crew.Handed[job] = seat;
            crew.Wanted.RemoveAll(one => one.Job == job);
            return null;
        }

        /// <summary>Into a seat, with the guns that nobody has yet. The rest stays the pilot's until it's handed over.</summary>
        private static void Sit(Crew crew, uint player, int seat, IReadOnlyList<Fitted> jobs)
        {
            crew.Seats[seat] = player;
            foreach (Fitted job in jobs)
                if (job.Turret && crew.HolderOf(job.Id) == 0)
                    crew.Handed[job.Id] = (byte)seat;
        }

        private static void Vacate(Crew crew, int seat)
        {
            crew.Seats[seat] = 0;
            foreach (byte job in crew.Handed.Where(pair => pair.Value == seat).Select(pair => pair.Key).ToList())
                crew.Handed.Remove(job);
            crew.Wanted.RemoveAll(one => one.Seat == seat);
        }

        /// <summary>
        /// Pilot: everything back. Crew: the pilot flies and has the flares, and the crew has the rest, spread over the seats. Even:
        /// everything but flying is spread over all seats, the pilot's too. Nobody is given the stick by any of them.
        /// </summary>
        public static void Deal(Crew crew, Split split, IReadOnlyList<Fitted> jobs)
        {
            crew.Handed.Clear();
            crew.Wanted.Clear();
            List<byte> seats = Enumerable.Range(1, crew.Seats.Length - 1).Where(seat => crew.Seats[seat] != 0).Select(seat => (byte)seat).ToList();
            if (split == Split.Pilot || seats.Count == 0)
                return;
            // Those behind the front row get the jammer and the radar, because their screens are made for that.
            byte last = seats[seats.Count - 1];
            if (split == Split.Even)
                seats.Insert(0, 0);
            int next = 0;
            foreach (Fitted job in jobs)
            {
                if (job.Id == Job.Flight || (job.Id == Job.Flares && split == Split.Crew))
                    continue;
                byte seat = job.Id == Job.Jammer || job.Id == Job.Radar ? last : job.Turret ? seats.FirstOrDefault(one => one != 0) : job.Id == Job.Flares ? (byte)0 : seats[next++ % seats.Count];
                if (seat != 0)
                    crew.Handed[job.Id] = seat;
            }
        }

        /// <summary>The pilot is somebody else now, or nobody, or a player has gone. What they had falls back to the pilot.</summary>
        /// <returns>Whether anything changed.</returns>
        public static bool Clean(Crew crew, uint pilot, Func<uint, bool> here, IReadOnlyList<Fitted> jobs)
        {
            uint before = crew.Turn;
            if (crew.Seats[0] != pilot)
            {
                crew.Seats[0] = pilot;
                crew.Turn++;
            }
            for (int seat = 1; seat < crew.Seats.Length; seat++)
                if (crew.Seats[seat] != 0 && (!here(crew.Seats[seat]) || crew.Seats[seat] == pilot))
                {
                    Vacate(crew, seat);
                    crew.Turn++;
                }
            if (crew.Waiting.RemoveAll(one => !here(one) || one == pilot) > 0)
                crew.Turn++;
            foreach (byte job in crew.Handed.Keys.ToList())
                if (!jobs.Any(one => one.Id == job))
                {
                    crew.Handed.Remove(job);
                    crew.Turn++;
                }
            // Asked for, and not fitted any more. The pilot's yes would get stuck on it.
            if (crew.Wanted.RemoveAll(one => !jobs.Any(job => job.Id == one.Job)) > 0)
                crew.Turn++;
            return crew.Turn != before;
        }
    }
}
