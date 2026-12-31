using System;

namespace CrewStations
{
    /// <summary>What a contact is called where there's little room.</summary>
    internal static class Codes
    {
        /// <summary>How much room there is for one, and how large it's written, in pixels of a page.</summary>
        public const float Room = 192f, Size = 18f;

        /// <summary>
        /// The type's short code when this player's own map names the type, otherwise only that it's a contact, and always the
        /// number, which no other one has. It's never cut short.
        /// </summary>
        /// <param name="told">What this player's own map says about it.</param>
        /// <param name="type">The name and the short code of its type.</param>
        public static string Of(string? told, string? type, string? code, uint id)
        {
            string name = Letters.Plain(type, "", 60), known = Letters.Plain(told, "", 60), brief = (code ?? "").Trim().ToUpperInvariant();
            string coded = brief + " " + id, plain = "CONTACT " + id;
            // A code with letters that the display doesn't have would come out as another one.
            bool whole = brief.Length > 0 && Letters.Plain(brief, "", 60) == brief;
            return whole && name.Length > 0 && known.StartsWith(name, StringComparison.Ordinal) && HasRoom(coded) ? coded : HasRoom(plain) ? plain : "";
        }

        private static bool HasRoom(string text) => Art.Now.Letters.Measure(text, Size) <= Room;
    }
}
