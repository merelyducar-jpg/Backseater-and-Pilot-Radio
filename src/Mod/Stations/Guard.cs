using System.Collections.Generic;

namespace CrewStations
{
    /// <summary>
    /// Looks after one part of a mod. A fault now and then costs nothing but itself. A part that fails again and again gets a rest
    /// and is tried again, while everything else goes on. Up to CrewStations 0.18.1 and CrewSync 0.5.1, five faults in all, of any
    /// part and however far apart, switched the whole mod off until the game was restarted. No game types.
    /// </summary>
    internal sealed class Guard
    {
        /// <summary>This many faults in this many seconds, and the part rests for so long.</summary>
        public const int Most = 5;
        public const float Within = 10f, Rest = 30f;

        private readonly Queue<float> _faults = new Queue<float>();
        private readonly int _rests;
        private float _until = float.NegativeInfinity;
        private int _rested;

        /// <param name="rests">After as many rests it's off for good, until it's told that something new has begun.</param>
        public Guard(int rests) => _rests = rests;

        /// <summary>It has had all its rests.</summary>
        public bool Over => _rested > _rests;

        public bool MayRun(float now) => !Over && now >= _until;

        /// <summary>The part has failed just now.</summary>
        /// <returns>Whether it rests from here on.</returns>
        public bool Failed(float now)
        {
            while (_faults.Count > 0 && now - _faults.Peek() > Within)
                _faults.Dequeue();
            _faults.Enqueue(now);
            if (_faults.Count < Most)
                return false;
            _faults.Clear();
            _until = now + Rest;
            _rested++;
            return true;
        }

        /// <summary>Another aircraft or another match: nothing is held against it any more.</summary>
        public void Fresh()
        {
            _faults.Clear();
            _until = float.NegativeInfinity;
            _rested = 0;
        }
    }
}
