using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SessionLogs
{
    /// <summary>What a line looks like in the file. No game code here, so all of it can be tested.</summary>
    internal sealed class LogText
    {
        private const int InFull = 5;

        private static readonly Regex SteamId = new Regex(@"(?<!\d)7656119\d{10}(?!\d)");
        private static readonly Regex Address = new Regex(@"\b\d{1,3}(\.\d{1,3}){3}:\d{1,5}\b");
        /// <summary>The same without a port. A version number looks like one, but its parts are all small.</summary>
        private static readonly Regex Bare = new Regex(@"(?<![\d.])\d{1,3}(\.\d{1,3}){3}(?![\d.])");
        private static readonly Regex Home = new Regex(@"([\\/]+Users[\\/]+)[^\\/\r\n""]+", RegexOptions.IgnoreCase);

        private readonly Dictionary<string, int> _seen = new Dictionary<string, int>();

        /// <summary>Takes out Steam ids, network addresses and the Windows account name. Names used in the game stay.</summary>
        public static string Mask(string text) =>
            Home.Replace(Bare.Replace(Address.Replace(SteamId.Replace(text, "(steam id)"), "(address)"), one => Array.Exists(one.Value.Split('.'), part => int.Parse(part) > 31) ? "(address)" : one.Value), "$1(user)");

        /// <summary>The finished line, or null for one that has been repeated so often that it only adds noise.</summary>
        /// <param name="always">Written every time, such as one line for each call on the radio.</param>
        public string? Line(DateTime utc, string level, string source, string text, bool always = false)
        {
            if (always)
                return $"{utc:HH:mm:ss.fff} {level,-7} {source}: {Mask(text).TrimEnd()}";
            string key = level + source + text;
            _seen.TryGetValue(key, out int before);
            // A mission can bring thousands of different lines. Forgetting them all only means some are written in full again.
            if (_seen.Count > 5000)
                _seen.Clear();
            int count = _seen[key] = before + 1;
            if (count > InFull && !IsRound(count))
                return null;
            string repeated = count > InFull ? $" (seen {count} times)" : "";
            return $"{utc:HH:mm:ss.fff} {level,-7} {source}: {Mask(text).TrimEnd()}{repeated}";
        }

        /// <summary>10, 100, 1000 and so on.</summary>
        private static bool IsRound(int count)
        {
            while (count > 1 && count % 10 == 0)
                count /= 10;
            return count == 1;
        }
    }
}
