namespace CrewStations
{
    /// <summary>
    /// Where an eye goes that looks along a gun: past the end of its barrel and a little above it, square to the way it points. So
    /// the barrel is behind the eye however far up or down the gun is turned. Measured from the gun's back end, it came into the
    /// picture as soon as the gunner aimed at the ground.
    /// </summary>
    internal static class GunEye
    {
        /// <summary>In metres, past the muzzle: the barrel's own end is a little ahead of where the shells start.</summary>
        public const float Ahead = 0.1f;

        /// <param name="end">The end of the barrel.</param>
        /// <param name="along">The way it points, one metre long.</param>
        /// <param name="up">The aircraft's, one metre long.</param>
        /// <param name="nose">The aircraft's as well, for a gun that points straight up or down.</param>
        /// <param name="over">How far above the barrel.</param>
        public static Spot At(Spot end, Spot along, Spot up, Spot nose, float over)
        {
            Spot above = up - along * Spot.Dot(up, along);
            if (above.Length < 0.2f)
                above = nose - along * Spot.Dot(nose, along);
            float length = above.Length;
            return end + along * Ahead + (length > 0.001f ? above * (over / length) : default);
        }
    }
}
