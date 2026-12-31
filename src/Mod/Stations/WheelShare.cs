using System;

namespace CrewStations
{
    /// <summary>
    /// How much of the wheel goes to the view while the mouse is out, in the game's own measure. No game code here, so it's tested without the game.
    /// </summary>
    internal sealed class WheelShare
    {
        /// <summary>Until the player has zoomed once without the pointer, it isn't known what one step of the wheel is to the game.</summary>
        public const float Guess = 0.3f;

        private float _waiting;

        /// <summary>What one step is. It can be less than nothing for somebody who has turned the wheel around in the game.</summary>
        public float Step { get; private set; } = Guess;

        public bool Known { get; private set; }

        /// <summary>What the game got from the wheel by itself, beside what the wheel did.</summary>
        /// <returns>Whether that's news.</returns>
        public bool Learn(float got, float wheel)
        {
            if (Known || wheel == 0f || got == 0f || float.IsNaN(got) || float.IsInfinity(got) || Math.Abs(got / wheel) > 100f || Math.Abs(got / wheel) < 0.001f)
                return false;
            Step = got / wheel;
            return Known = true;
        }

        /// <param name="over">The pointer is on a screen that has a use for the wheel itself.</param>
        /// <param name="turning">The right button is held and the mouse turns the head, so it points at nothing.</param>
        public void Turn(float wheel, bool over, bool turning)
        {
            if (wheel != 0f && (turning || !over))
                _waiting += wheel;
        }

        /// <summary>For the view, once.</summary>
        public float Take()
        {
            float all = _waiting * Step;
            _waiting = 0f;
            return all;
        }
    }
}
