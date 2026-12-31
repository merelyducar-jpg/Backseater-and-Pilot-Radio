namespace CrewSync
{
    /// <summary>How the pay for what a crew member did is shared with the pilot who took them there. No game code here, so all of it can be tested.</summary>
    internal static class PayRules
    {
        /// <summary>One payment to the pilot, for something a crew member did.</summary>
        public static (float Pilot, float Crew) Share(float whole, float pilotShare)
        {
            float pilot = whole * Within(pilotShare);
            return (pilot, whole - pilot);
        }

        /// <summary>The crew's part, evenly over everybody it goes to.</summary>
        public static float Each(float crew, int members) => members > 0 ? crew / members : 0f;

        private static float Within(float share) => float.IsNaN(share) ? 0.5f : share < 0f ? 0f : share > 1f ? 1f : share;
    }
}
