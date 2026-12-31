using System;
using System.Collections.Generic;

namespace PilotRadio
{
    /// <summary>
    /// One person's call as it comes in from the network: puts the packets in order and waits a moment, so that ones that take
    /// longer still fit in. Written by the game's thread, read by the sound's.
    /// </summary>
    internal sealed class Incoming
    {
        /// <summary>Packets of 40 ms to wait for at first, and the most that may pile up before one is left out.</summary>
        private const int Head = 2, Most = 6;
        /// <summary>More than this are never kept. There's room for them from the start, so the sound's thread never has to make any.</summary>
        private const int Room = 40;
        /// <summary>After this long without a packet the call is over.</summary>
        private const int Patience = Sound.Rate * 45 / 100;

        private readonly object _lock = new object();
        private readonly Dictionary<ushort, float[]> _packets = new Dictionary<ushort, float[]>(Room + 2);
        private readonly Stack<float[]> _spare = new Stack<float[]>(Room + 2);
        private ushort _next, _last;
        private bool _started, _ending, _over, _dry;
        private int _at, _waited;

        /// <summary>Packets that never came, and those that came after their turn, of all calls since the start. For the log.</summary>
        public static int Lost, Late;

        /// <summary>How often a voice stood still in the middle of a call because the next packet wasn't there yet, and went on afterwards. That's a hole that the other two don't show.</summary>
        public static int Holes;

        public Incoming(uint talker, ushort first) { Talker = talker; _next = _last = first; }

        public uint Talker { get; }

        /// <summary>From 0 to 1, how well this person is heard here. The game's side sets it.</summary>
        public volatile float Clarity = 1f;

        /// <summary>How loud the player at this PC wants this person, where 1 is as usual.</summary>
        public volatile float Volume = 1f;

        public bool Over { get { lock (_lock) return _over; } }

        /// <summary>Whoever talked has let go.</summary>
        public bool Ended { get { lock (_lock) return _ending; } }

        /// <summary>A newer call of the same person is here. This one is left out if none of it was heard yet, or the two would be heard at once.</summary>
        public void Skip()
        {
            lock (_lock)
                _over |= !_started;
        }

        public void Add(ushort number, byte[] bytes, bool end)
        {
            lock (_lock)
            {
                if (_over)
                    return;
                // One that's further ahead than anything could be kept isn't from this call, and would hold it open for minutes.
                bool far = Ahead(number, _next) >= Room;
                if (!far && Ahead(number, _last) > 0)
                    _last = number;
                if (end)
                    _ending = true;
                if (_started && Ahead(number, _next) < 0 && !end)
                    System.Threading.Interlocked.Increment(ref Late);
                if (far || Ahead(number, _next) < 0 || _packets.ContainsKey(number) || _packets.Count >= Room)
                    return;
                float[] samples = _spare.Count > 0 ? _spare.Pop() : new float[Codec.Samples];
                if (Codec.Unpack(bytes, samples))
                    _packets[number] = samples;
            }
        }

        /// <returns>True while there's a voice, false for a gap or the end.</returns>
        public bool Read(float[] output, int count)
        {
            lock (_lock)
            {
                Array.Clear(output, 0, count);
                if (_over)
                    return false;
                if (!_started)
                {
                    if (_packets.Count < Head && !_ending)
                    {
                        _waited += count;
                        _over = _waited > Patience;
                        return false;
                    }
                    _started = true;
                }
                bool any = false;
                for (int done = 0; done < count && !_over;)
                {
                    if (!_packets.TryGetValue(_next, out float[]? packet))
                    {
                        if (_packets.Count == 0)
                        {
                            // Nothing more yet. It may only be late.
                            _dry = true;
                            _waited += count - done;
                            _over = (_ending && Ahead(_next, _last) > 0) || _waited > Patience;
                            return any;
                        }
                        // The ones after it are here, so it's lost.
                        if (_at == 0)
                            System.Threading.Interlocked.Increment(ref Lost);
                        int gap = Math.Min(count - done, Codec.Samples - _at);
                        done += gap;
                        Move(gap);
                        continue;
                    }
                    _waited = 0;
                    if (_dry)
                        System.Threading.Interlocked.Increment(ref Holes);
                    _dry = false;
                    int part = Math.Min(count - done, Codec.Samples - _at);
                    Array.Copy(packet, _at, output, done, part);
                    done += part;
                    any = true;
                    Move(part);
                    if (_at == 0 && _packets.Count > Most)
                        Drop();
                }
                return any;
            }
        }

        private void Move(int by)
        {
            _at += by;
            if (_at >= Codec.Samples)
                Drop();
        }

        private void Drop()
        {
            if (_packets.TryGetValue(_next, out float[]? packet))
            {
                _packets.Remove(_next);
                _spare.Push(packet);
            }
            _at = 0;
            _next++;
            if (_ending && Ahead(_next, _last) > 0)
                _over = true;
        }

        /// <summary>How far one number is ahead of another, also across the turn from 65535 to 0.</summary>
        public static int Ahead(ushort one, ushort other) => (short)(ushort)(one - other);
    }
}
