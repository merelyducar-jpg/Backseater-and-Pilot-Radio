namespace CrewCore
{
    /// <summary>
    /// When the HUD's panel with the weapon and the countermeasures is to be brought back for a crew member. The game takes it away
    /// for the big map, and afterwards only gives it back to somebody with an aircraft of their own. Whatever else makes it go, it
    /// doesn't stay away. No game types, so it's tried outside the game.
    /// </summary>
    internal sealed class HudReturn
    {
        /// <summary>Seconds after the big map, or in a new seat, in which it's back at once.</summary>
        public const float Long = 1f;

        /// <summary>Seconds that it may be gone at any other time. The game rebuilds its HUD now and then.</summary>
        public const float Gone = 0.25f;

        private bool _open;
        private float _left, _gone;

        /// <summary>Another seat, or none.</summary>
        public void Forget(bool open)
        {
            _open = open;
            _left = Long;
            _gone = 0f;
        }

        /// <param name="open">The big map is. That hides the HUD, as for everybody.</param>
        /// <param name="looks">The player looks out of their seat, with no menu open. Anywhere else it waits.</param>
        /// <param name="there">All of it is on the HUD now.</param>
        /// <returns>It has to be brought back now, if it isn't there.</returns>
        public bool Due(bool open, bool looks, bool there, float passed)
        {
            if (_open && !open)
                _left = Long;
            _open = open;
            if (open || !looks)
                return false;
            if (_left > 0f)
            {
                _left -= passed;
                return true;
            }
            // It counts down as slowly as up, so something that takes it away on every frame doesn't make it blink.
            _gone = there ? System.Math.Max(0f, _gone - passed) : System.Math.Min(Long, _gone + passed);
            return !there && _gone >= Gone;
        }
    }
}
