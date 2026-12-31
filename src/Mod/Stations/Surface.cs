using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace CrewStations
{
    /// <summary>
    /// A reviewed test surface from the art team: one page and six key caps as PNG files, with a list of them in JSON. Only the
    /// test grid shows it. Every file has to be the one the list names, down to the last byte, and have the right size.
    /// Otherwise none of them is used. No game or Unity types, so all of it can be tested.
    /// </summary>
    internal sealed class Surface
    {
        public const string Format = "alkyon-right-glass/1", ListName = "surface.json";
        public const int MostList = 64 * 1024, MostPicture = 4 * 1024 * 1024;

        /// <summary>Windows opens a device instead of a file by these names, whatever comes after the dot.</summary>
        private static readonly HashSet<string> Devices = new HashSet<string>(
            new[] { "CON", "PRN", "AUX", "NUL" }.Concat(Enumerable.Range(0, 10).SelectMany(n => new[] { "COM" + n, "LPT" + n })), StringComparer.OrdinalIgnoreCase);

        /// <summary>From left to right.</summary>
        public static readonly string[] Caps = { "MAP", "CAM", "FLT", "SYS", "MINUS", "PLUS" };

        /// <summary>What a cap can look like. The test shows plain ones, and checks the others if they come along.</summary>
        public static readonly string[] States = { "plain", "lit", "refused", "pointer", "held", "dark" };

        public readonly string Revision;

        /// <summary>The start of the list's SHA-256, which stands for everything in it.</summary>
        public readonly string Id;

        /// <summary>Red, green, blue and alpha, the bottom row first: the page, and the six plain caps side by side.</summary>
        public readonly byte[] PagePixels, CapPixels;

        private Surface(string revision, string id, byte[] page, byte[] caps) { Revision = revision; Id = id; PagePixels = page; CapPixels = caps; }

        /// <param name="file">The contents of a file beside the list, or null when there is none.</param>
        /// <returns>Null without a list. Anything wrong with it is an <see cref="InvalidDataException"/> that says what.</returns>
        public static Surface? Read(Func<string, byte[]?> file)
        {
            byte[]? list = file(ListName);
            if (list == null)
                return null;
            if (list.Length > MostList)
                throw new InvalidDataException($"{ListName} is too large");
            string text;
            try { text = new UTF8Encoding(false, true).GetString(list).TrimStart('\uFEFF'); }
            catch (DecoderFallbackException) { throw new InvalidDataException($"{ListName} isn't UTF-8"); }
            Dictionary<string, object?> top = Named(Json.Read(text), ListName);
            if (!(top.TryGetValue("format", out object? format) && format is string says && says == Format))
                throw new InvalidDataException($"{ListName} has to say \"format\": \"{Format}\"");
            string revision = Text(top, "revision", ListName);
            if (revision.Length > 40 || !revision.All(c => c < 128 && (char.IsLetterOrDigit(c) || c == '.' || c == '_' || c == '-')))
                throw new InvalidDataException("the revision may only have letters, digits, dots, dashes and underscores, 40 at most");

            byte[] page = Picture(file, Named(Of(top, "page", ListName), "page"), "page", Pages.Width, Pages.Height);
            Dictionary<string, object?> states = Named(Of(top, "caps", ListName), "caps");
            if (!states.ContainsKey(States[0]))
                throw new InvalidDataException("caps has no \"plain\"");
            byte[] strip = new byte[KeyCaps.Width * KeyCaps.Count * KeyCaps.Height * 4];
            foreach (KeyValuePair<string, object?> state in states)
            {
                if (!States.Contains(state.Key))
                    throw new InvalidDataException($"caps has an unknown state \"{state.Key}\"");
                if (!(state.Value is List<object?> six) || six.Count != KeyCaps.Count)
                    throw new InvalidDataException($"caps \"{state.Key}\" has to be a list of six");
                for (int cap = 0; cap < KeyCaps.Count; cap++)
                {
                    string what = $"caps {state.Key} {cap + 1}";
                    Dictionary<string, object?> one = Named(six[cap], what);
                    if (Text(one, "key", what) != Caps[cap])
                        throw new InvalidDataException($"{what} has to be {Caps[cap]}, in the order {string.Join(", ", Caps)}");
                    byte[] pixels = Picture(file, one, what, KeyCaps.Width, KeyCaps.Height);
                    if (state.Key == States[0])
                        for (int row = 0; row < KeyCaps.Height; row++)
                            Buffer.BlockCopy(pixels, row * KeyCaps.Width * 4, strip, (row * KeyCaps.Count + cap) * KeyCaps.Width * 4, KeyCaps.Width * 4);
                }
            }
            return new Surface(revision, Hash(list).Substring(0, 12), page, strip);
        }

        private static byte[] Picture(Func<string, byte[]?> file, Dictionary<string, object?> entry, string what, int width, int height)
        {
            string name = Text(entry, "file", what), hash = Text(entry, "sha256", what);
            // Only a plain name: nothing outside the folder, and no stream or device that Windows would open by name.
            if (name.Length > 64 || !name.EndsWith(".png", StringComparison.Ordinal) || !char.IsLetterOrDigit(name[0]) || name.Contains("..") || Devices.Contains(name.Substring(0, name.IndexOf('.')))
                || !name.All(c => c < 128 && (char.IsLetterOrDigit(c) || c == '.' || c == '_' || c == '-')))
                throw new InvalidDataException($"{what} has a file name that isn't allowed");
            byte[] data = file(name) ?? throw new InvalidDataException($"{name} is missing");
            if (data.Length > MostPicture)
                throw new InvalidDataException($"{name} is too large");
            if (!string.Equals(Hash(data), hash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"{name} isn't the file the list means, its SHA-256 is another");
            try { return Png.Read(data, width, height); }
            catch (InvalidDataException e) { throw new InvalidDataException($"{name} {e.Message}"); }
        }

        private static string Hash(byte[] data)
        {
            using SHA256 sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }

        private static Dictionary<string, object?> Named(object? value, string what) => value as Dictionary<string, object?> ?? throw new InvalidDataException($"{what} has to be an object");

        private static object? Of(Dictionary<string, object?> from, string name, string what) => from.TryGetValue(name, out object? value) ? value : throw new InvalidDataException($"{what} has no \"{name}\"");

        private static string Text(Dictionary<string, object?> from, string name, string what) =>
            Of(from, name, what) is string text && text.Length > 0 ? text : throw new InvalidDataException($"{what} has no text for \"{name}\"");
    }

    /// <summary>What the test grid shows: the art team's surface when there is a sound one beside the plugin, and our own drawing otherwise.</summary>
    internal static class TestSurface
    {
        private static Lazy<(Surface? Surface, string Told)> _found = new Lazy<(Surface?, string)>(() => (null, "Not looked for."));
        private static bool _told;

        public static void LookIn(string folder)
        {
            _told = false;
            _found = new Lazy<(Surface?, string)>(() => Load(folder));
        }

        /// <summary>Reads the files the first time, so this is for the drawing thread.</summary>
        public static Surface? Now => _found.Value.Surface;

        /// <summary>What came of it, once, after it was read.</summary>
        public static string? News()
        {
            if (_told || !_found.IsValueCreated)
                return null;
            _told = true;
            return _found.Value.Told;
        }

        private static (Surface?, string) Load(string folder)
        {
            try
            {
                Surface? surface = Surface.Read(name =>
                {
                    var file = new FileInfo(Path.Combine(folder, name));
                    if (!file.Exists)
                        return null;
                    return file.Length > Surface.MostPicture ? throw new InvalidDataException($"{name} is too large") : File.ReadAllBytes(file.FullName);
                });
                return surface == null ? (null, "Test grid: our own drawing. There is no surface of the art team beside the plugin.")
                    : (surface, $"Test grid: the art team's surface {surface.Revision}, list {surface.Id}.");
            }
            catch (Exception e) when (e is InvalidDataException || e is IOException || e is UnauthorizedAccessException)
            {
                return (null, $"Test grid: our own drawing. The art team's surface was refused: {e.Message}.");
            }
        }
    }
}
