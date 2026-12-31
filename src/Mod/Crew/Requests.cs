using System.Collections.Generic;
using System.Linq;

namespace CrewCore
{
    /// <summary>
    /// What the crew asks the pilot for, as one question for each person: all the jobs somebody wants are answered with one key.
    /// A yes only counts for what the pilot has had time to read. No game types, so it's tried outside the game.
    /// </summary>
    internal sealed class Requests
    {
        /// <summary>Seconds a job has to have been in the question before an answer is for it too.</summary>
        public const float Read = 0.4f;

        /// <summary>Seconds in which one that was answered isn't asked about again, until the host's word on it is here.</summary>
        public const float Answered = 2f;

        private readonly Dictionary<(byte Seat, byte Job), float> _seen = new Dictionary<(byte, byte), float>(), _done = new Dictionary<(byte, byte), float>();

        /// <summary>Whose question it is now, or 0 when nobody wants anything.</summary>
        public byte Seat { get; private set; }

        /// <summary>All that they want, the oldest first.</summary>
        public List<byte> Jobs { get; private set; } = new List<byte>();

        /// <param name="wanted">What the host has, the oldest first.</param>
        public void Look(List<(byte Seat, byte Job)> wanted, float now)
        {
            foreach ((byte, byte) gone in _seen.Keys.Where(one => !wanted.Contains(one)).ToList())
                _seen.Remove(gone);
            foreach ((byte, byte) old in _done.Where(one => now - one.Value > Answered || !wanted.Contains(one.Key)).Select(one => one.Key).ToList())
            {
                _done.Remove(old);
                _seen.Remove(old);
            }
            List<(byte Seat, byte Job)> open = wanted.FindAll(one => !_done.ContainsKey(one));
            foreach ((byte, byte) one in open)
                if (!_seen.ContainsKey(one))
                    _seen[one] = now;
            Seat = open.Count > 0 ? open[0].Seat : (byte)0;
            Jobs = open.Where(one => one.Seat == Seat).Select(one => one.Job).Distinct().ToList();
        }

        /// <returns>The jobs that this answer is for. One that has only just been added stays a question.</returns>
        public List<byte> Answer(float now)
        {
            List<byte> read = Jobs.FindAll(job => _seen.TryGetValue((Seat, job), out float at) && now - at >= Read);
            foreach (byte job in read)
                _done[(Seat, job)] = now;
            Jobs = Jobs.FindAll(job => !read.Contains(job));
            return read;
        }

        /// <summary>"RADAR", "RADAR and JAMMER", "RADAR, JAMMER and 3 more".</summary>
        /// <param name="most">For how many there's room, with the rest counted as one.</param>
        public static string Words(IReadOnlyList<string> names, int most = 4)
        {
            if (names.Count < 2)
                return names.Count == 0 ? "" : names[0];
            return names.Count > most ? $"{string.Join(", ", names.Take(most - 1))} and {names.Count - most + 1} more" : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[names.Count - 1]}";
        }
    }
}
