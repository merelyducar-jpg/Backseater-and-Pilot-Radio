using System;
using System.Collections.Generic;

namespace CrewSync
{
    /// <summary>What a crew member last wanted from the jamming pods of an aircraft. No game code here, so all of it can be tested.</summary>
    internal sealed class JamOrder
    {
        /// <summary>Seconds without news after which the pods stop. While someone sits at the jammer, there's news at least twice a second.</summary>
        public const float Fresh = 3f;

        /// <summary>Who wants it, or 0 for the pilot alone in the aircraft.</summary>
        public readonly uint Player;

        /// <summary>Jam. Otherwise the pods are only asked what they do.</summary>
        public readonly bool On;

        /// <summary>The most important one first.</summary>
        public readonly uint[] Targets;

        private readonly float _at;

        public JamOrder(uint player, bool on, uint[] targets, float now) { Player = player; On = on; Targets = targets; _at = now; }

        public bool Holds(float now) => now - _at <= Fresh && now >= _at;
    }

    internal static class Pods
    {
        /// <summary>
        /// Which target each pod gets. With one target they all work on it, with as many targets as pods each has its own, and
        /// with something in between the pods that are left over start again at the first.
        /// </summary>
        /// <returns>The place in the list of targets, or -1 when there's nothing to jam.</returns>
        public static int Share(int pod, int targets) => targets <= 0 || pod < 0 ? -1 : pod % targets;
    }

    /// <summary>Lets a message through when it says something new, and otherwise only so often.</summary>
    internal sealed class Repeated
    {
        private readonly float _soonest, _every;
        private bool _flag;
        private uint[]? _sent;
        private float _at = float.NegativeInfinity;

        /// <param name="soonest">Seconds between two different ones.</param>
        /// <param name="every">Seconds between two of the same.</param>
        public Repeated(float soonest, float every) { _soonest = soonest; _every = every; }

        public bool Due(bool flag, uint[] list, float now)
        {
            bool same = _sent != null && flag == _flag && Same(list, _sent);
            if (now - _at < (same ? _every : _soonest))
                return false;
            _flag = flag;
            _sent = (uint[])list.Clone();
            _at = now;
            return true;
        }

        public void Again() => (_sent, _at) = (null, float.NegativeInfinity);

        public static bool Same(IReadOnlyList<uint> a, IReadOnlyList<uint> b)
        {
            if (a.Count != b.Count)
                return false;
            for (int i = 0; i < a.Count; i++)
                if (a[i] != b[i])
                    return false;
            return true;
        }
    }

    /// <summary>For the log of a test: whether the game leaves each pod its own target, or whether something keeps taking it away.</summary>
    internal sealed class Kept
    {
        /// <summary>Seconds that are counted together.</summary>
        public const float Span = 5f;

        private float _from = float.NaN;
        private int _looks, _off;

        /// <summary>Once for each pod and frame while they have different targets.</summary>
        /// <param name="same">It still has the target it was given.</param>
        /// <returns>What to write down, or null when it's too early.</returns>
        public string? Look(bool same, float now)
        {
            if (float.IsNaN(_from) || now - _from > 2f * Span)
                (_from, _looks, _off) = (now, 0, 0);
            _looks++;
            if (!same)
                _off++;
            if (now - _from < Span)
                return null;
            string told = $"{_looks - _off} of {_looks} looks found a pod still on its own target";
            _from = float.NaN;
            return told;
        }
    }

    /// <summary>What the pods of one aircraft are doing, as the PC that flies it says.</summary>
    internal sealed class PodNews
    {
        private uint _aircraft;
        private uint[]? _pods;
        private float _at;

        public void Put(uint aircraft, uint[] pods, float now) => (_aircraft, _pods, _at) = (aircraft, pods, now);

        /// <returns>For each pod the target it's jamming now, or 0. Null when nothing is known about that aircraft.</returns>
        public uint[]? Get(uint aircraft, float now, out float age)
        {
            bool known = _pods != null && aircraft == _aircraft;
            age = known ? now - _at : float.PositiveInfinity;
            return known ? (uint[])_pods!.Clone() : null;
        }

        public void Clear() => _pods = null;
    }
}
