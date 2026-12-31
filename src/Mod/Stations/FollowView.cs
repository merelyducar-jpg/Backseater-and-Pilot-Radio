using System;

namespace CrewStations
{
    /// <summary>
    /// The view goes with the mouse pointer while that is out: towards an edge of the screen the head turns that way, so everything around the seat can
    /// be reached without another button. Closer in, the same way of the mouse turns it less, and whatever the pointer is on stays under it while the
    /// view is zoomed. All of it hangs on where the pointer is and on nothing else, so the view stands still as soon as the mouse does.
    /// No game code here, so it's tested without the game. Angles are in degrees, to the right and down.
    /// </summary>
    internal sealed class FollowView
    {
        /// <summary>How far the head turns when the pointer is at the edge, without zoom.</summary>
        public const float Side = 32f, Down = 24f, Up = 12f;

        /// <summary>The larger, the quicker the view is where the pointer wants it: two thirds of the way after a 20th of a second.</summary>
        private const float Quick = 20f;

        private float _wide, _upright, _basePan, _baseTilt, _x, _y;
        private bool _on;

        /// <summary>The pointer has just come out.</summary>
        /// <param name="upright">The view's angle from top to bottom now.</param>
        public void Start(float upright)
        {
            (_wide, _upright, _basePan, _baseTilt, _x, _y) = (upright, upright, 0f, 0f, 0f, 0f);
            _on = true;
        }

        public void Stop() => _on = false;

        /// <summary>The right button has taken over what it had turned. How far the view is zoomed in still counts.</summary>
        public void Rest(float upright) => (_upright, _basePan, _baseTilt, _x, _y) = (upright, 0f, 0f, 0f, 0f);

        /// <param name="x">Where the pointer is, from -1 at the left edge to 1 at the right one.</param>
        /// <param name="y">And from -1 at the lower edge to 1 at the upper one.</param>
        /// <param name="aspect">How much wider than high the screen is.</param>
        /// <param name="still">The view stays where it is and only the pointer moves. After that it goes to the pointer again.</param>
        public (float Pan, float Tilt) Step(float x, float y, float upright, float aspect, float seconds, bool still = false)
        {
            if (!_on || float.IsNaN(x) || float.IsNaN(y) || !(upright > 1f) || !(aspect > 0.1f))
                return (0f, 0f);
            // Whoever zooms out further than at the start has that as their normal from then on.
            _wide = Math.Max(_wide, upright);
            // How far from the base the edge of the view gets when the pointer is there. The place under the pointer is its share of that,
            // so when a zoom changes it, the base makes up for the difference.
            float most = _y < 0f ? Down : Up;
            float was = _upright / _wide, will = upright / _wide;
            (float pan, float tilt) = Same(_basePan + _x * Side * was, _baseTilt - _y * most * was, still ? Within(x, 1f) : _x, still ? Within(y, 1f) : _y, _upright, upright, aspect);
            (_basePan, _baseTilt) = (pan - _x * Side * will, tilt + _y * most * will);
            _upright = upright;
            // Never further than without zoom. So with all of it gone, the view is where it would have been.
            float share = upright / _wide, closer = (_wide - upright) / 2f;
            _basePan = Within(_basePan, Side * (1f - share) + Half(_wide, aspect) - Half(upright, aspect));
            _baseTilt = Math.Max(-(Up * (1f - share) + closer), Math.Min(Down * (1f - share) + closer, _baseTilt));
            float quick = still ? 0f : 1f - (float)Math.Exp(-Quick * Math.Max(0f, Math.Min(seconds, 0.1f)));
            _x += (Within(x, 1f) - _x) * quick;
            _y += (Within(y, 1f) - _y) * quick;
            return (_basePan + _x * Side * share, _baseTilt - _y * (_y < 0f ? Down : Up) * share);
        }

        /// <summary>Where to look with another lens, so that the same thing is at the same place of the screen.</summary>
        private static (float Pan, float Tilt) Same(float pan, float tilt, float x, float y, float before, float after, float aspect)
        {
            if (before == after)
                return (pan, tilt);
            const double deg = Math.PI / 180.0;
            double tan = Math.Tan(before * deg / 2.0), a = x * tan * aspect, b = y * tan, t = tilt * deg, size = Math.Sqrt(a * a + b * b + 1.0);
            double high = (b * Math.Cos(t) - Math.Sin(t)) / size, side = pan * deg + Math.Atan2(a, b * Math.Sin(t) + Math.Cos(t));
            tan = Math.Tan(after * deg / 2.0);
            (a, b) = (x * tan * aspect, y * tan);
            t = Math.Atan(b) - Math.Asin(Math.Max(-1.0, Math.Min(1.0, high * Math.Sqrt(a * a + b * b + 1.0) / Math.Sqrt(1.0 + b * b))));
            return ((float)((side - Math.Atan2(a, b * Math.Sin(t) + Math.Cos(t))) / deg), (float)(t / deg));
        }

        /// <summary>From the middle to the side of the view.</summary>
        private static float Half(float upright, float aspect) => (float)(Math.Atan(Math.Tan(upright * Math.PI / 360.0) * aspect) * 180.0 / Math.PI);

        private static float Within(float at, float most) => Math.Max(-most, Math.Min(most, at));
    }
}
