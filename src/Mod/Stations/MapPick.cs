using System;
using System.Collections.Generic;

namespace CrewStations
{
    /// <summary>Which contact a click on a map is for, and when a press becomes a drag. In the page's own pixels. No game types.</summary>
    internal static class MapPick
    {
        /// <summary>How far from the middle of a symbol a click still counts for it.</summary>
        public const float Reach = 26f;

        /// <summary>
        /// How far the mouse has to go with the button down before it moves the map. Up to 0.18.1 it was 5, which is 3 to 7 pixels on
        /// the screen, and a hand that wasn't quite still moved the map instead of locking.
        /// </summary>
        public const float Slip = 16f;

        /// <summary>The nearest hostile contact within reach, and only without one the nearest of any other. Or 0.</summary>
        /// <param name="x">Where the click was, and where the page has the middle of the map.</param>
        public static uint At(List<Mark> marks, float x, float y, float middleX, float middleY, float east, float north, float scale)
        {
            float foe = Reach * Reach, other = foe;
            uint hostile = 0, found = 0;
            foreach (Mark mark in marks)
            {
                float across = middleX + (mark.East - east) * scale - x, down = middleY - (mark.North - north) * scale - y, away = across * across + down * down;
                if (mark.Hostile && away < foe)
                    (foe, hostile) = (away, mark.Id);
                else if (!mark.Hostile && away < other)
                    (other, found) = (away, mark.Id);
            }
            return hostile != 0 ? hostile : found;
        }

        /// <summary>The mouse has gone far enough for a drag.</summary>
        public static bool Drags(float across, float down) => across * across + down * down >= Slip * Slip;
    }
}
