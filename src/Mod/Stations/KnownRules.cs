namespace CrewStations
{
    /// <summary>The object in a cockpit that its screens are drawn on, by its name in the installed files of 0.35.4.</summary>
    internal static class Front
    {
        /// <summary>What it's called where the game's own cockpit script points to something else.</summary>
        public static readonly string[] Names = { "targetScreen", "tacScreen" };

        public static bool IsScreen(string name) => name.IndexOf("screen", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>Who goes on a crew member's map and lists. Kept without the game in it, so it can be tried outside.</summary>
    internal static class KnownRules
    {
        /// <param name="tracked">This player's side has a report of it, new or old.</param>
        /// <param name="drawn">The game's own map shows its symbol to this player now.</param>
        /// <returns>What this player's side doesn't know of never counts, unless the game's own map shows it to them anyway, as it does with buildings.</returns>
        public static bool Counts(bool hostile, bool own, bool tracked, bool drawn) => drawn || own || (hostile && tracked);
    }
}
