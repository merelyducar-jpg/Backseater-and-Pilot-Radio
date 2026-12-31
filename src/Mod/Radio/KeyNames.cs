using System.Collections.Generic;
using System.Text;

namespace PilotRadio
{
    /// <summary>What's written on a key, from the name that Unity has for it. No game types.</summary>
    internal static class KeyNames
    {
        private static readonly Dictionary<string, string> Signs = new Dictionary<string, string>
        {
            ["None"] = "NO KEY", ["BackQuote"] = "`", ["Minus"] = "-", ["Equals"] = "=", ["LeftBracket"] = "[", ["RightBracket"] = "]", ["Semicolon"] = ";", ["Quote"] = "'",
            ["Comma"] = ",", ["Period"] = ".", ["Slash"] = "/", ["Backslash"] = "\\", ["Return"] = "ENTER", ["Alpha"] = "", ["Keypad"] = "NUM ",
        };

        public static string Of(string key)
        {
            if (Signs.TryGetValue(key, out string? sign))
                return sign;
            // Counted from one, as it's printed on the box of a mouse.
            if (key.Length == 6 && key.StartsWith("Mouse", System.StringComparison.Ordinal))
                return "MOUSE " + (char)(key[5] + 1);
            foreach (string kind in new[] { "Alpha", "Keypad" })
                if (key.Length > kind.Length && key.StartsWith(kind, System.StringComparison.Ordinal))
                    return Signs[kind] + Of(key.Substring(kind.Length));
            var words = new StringBuilder();
            for (int i = 0; i < key.Length; i++)
            {
                if (i > 0 && char.IsUpper(key[i]) && !char.IsUpper(key[i - 1]))
                    words.Append(' ');
                words.Append(char.ToUpperInvariant(key[i]));
            }
            return words.ToString();
        }
    }
}
