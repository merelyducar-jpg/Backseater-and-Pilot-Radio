using System;

namespace CrewCore
{
    /// <summary>
    /// How gray it gets under G, in words for the log. The pilot's PC and the crew's write the same lines, so two logs side by side
    /// show whether everybody aboard grayed out together. It only watches, and changes nothing.
    /// </summary>
    internal sealed class Daze
    {
        /// <summary>From here on it's hard for a body.</summary>
        public const float Hard = 5f;

        /// <summary>Of the blood pressure at rest: gray below the one, clear above the other.</summary>
        private const float Gray = 0.8f, Clear = 0.95f;

        private float _rest, _low = 1f, _most = 1f, _hard, _last = float.NaN, _outAt;
        private bool _gray, _out;

        /// <summary>One step of the game's blackout. Gives a line when something has changed.</summary>
        public string? Step(float blood, bool awake, float g, float now)
        {
            if (float.IsNaN(blood) || float.IsInfinity(blood) || float.IsNaN(g))
                return null;
            float passed = now - _last;
            _last = now;
            if (g >= Hard && passed > 0f && passed < 0.5f)
                _hard += passed;
            _most = Math.Max(_most, g);
            _rest = Math.Max(_rest, blood);
            float left = _rest > 0f ? blood / _rest : 1f;
            _low = Math.Min(_low, left);
            if (!awake && !_out)
            {
                (_out, _gray, _outAt) = (true, true, now);
                return $"Blacked out at {g:0.0} G";
            }
            if (awake && _out)
            {
                _out = false;
                return $"Awake again after {now - _outAt:0.0} s";
            }
            if (!_gray && left < Gray)
            {
                _gray = true;
                return $"Going gray at {g:0.0} G";
            }
            if (_gray && !_out && left > Clear)
            {
                _gray = false;
                return "Clear again";
            }
            return null;
        }

        /// <summary>The whole flight in one line, and a fresh start. Nothing when there was nothing to feel.</summary>
        public string? Sum()
        {
            string? line = _most > 1.5f
                ? $"at most {_most:0.0} G, {_hard:0.0} s of it at {Hard:0} G or more, blood pressure down to {Math.Max(0f, _low) * 100f:0} %"
                : null;
            (_rest, _low, _most, _hard, _last, _outAt, _gray, _out) = (0f, 1f, 1f, 0f, float.NaN, 0f, false, false);
            return line;
        }
    }
}
