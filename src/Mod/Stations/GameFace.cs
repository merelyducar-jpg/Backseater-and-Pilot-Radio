using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;
using Object = UnityEngine.Object;

namespace CrewStations
{
    /// <summary>
    /// Gives our pages the lettering of the game's own instruments. The game has it in memory anyway; this reads it there once,
    /// and changes nothing about it. If it isn't found, or looks wrong, the pages keep their own.
    /// </summary>
    internal static class GameFace
    {
        /// <summary>The same letters with less and less room between them. The game writes most of its cockpit in the first two.</summary>
        private static readonly string[] Names = { "Brass Mono Regular", "Brass Mono Comfortable", "Brass Mono Cozy" };

        private static int _tries;
        private static Task<Letters?>? _work;

        /// <summary>Whenever there's another aircraft, until it has worked.</summary>
        public static void Look()
        {
            if (!Settings.GameLetters || Art.Given || _work != null || _tries >= 3)
                return;
            _tries++;
            var found = new Dictionary<string, TMP_FontAsset>();
            foreach (TMP_FontAsset one in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
                if (one != null && Array.IndexOf(Names, one.name) >= 0)
                    found[one.name] = one;
            TMP_FontAsset? font = null;
            foreach (string name in Names)
                if (font == null && found.TryGetValue(name, out TMP_FontAsset one))
                    font = one;
            if (font == null)
            {
                CrewCore.Mod.Log.LogInfo("Lettering: the game's own isn't loaded yet, so the pages have theirs.");
                return;
            }
            float step = Step(font), close = step;
            foreach (TMP_FontAsset one in found.Values)
                close = Math.Min(close, Step(one));
            LetterTable table = Of(font, step, close);
            string which = font.name;
            _work = Task.Run(() => table.Read(Art.Now.Letters));
            _which = which;
        }

        private static string _which = "";

        /// <summary>Every frame: the letters are cut on another thread, and used from the next page on.</summary>
        public static void Tick()
        {
            if (_work == null || !_work.IsCompleted)
                return;
            Task<Letters?> done = _work;
            _work = null;
            Letters? made = done.GetAwaiter().GetResult();
            if (made != null)
                Art.Give(made);
            CrewCore.Mod.Log.LogInfo(made != null ? $"Lettering: the pages have the game's own, {_which}." : $"Lettering: {_which} didn't look right, so the pages keep theirs.");
        }

        private static float Step(TMP_FontAsset font)
        {
            Glyph? tall = One(font, 'H');
            return tall == null || !(tall.metrics.height > 0f) ? 0f : tall.metrics.horizontalAdvance / tall.metrics.height;
        }

        private static Glyph? One(TMP_FontAsset font, char letter) => font.characterLookupTable.TryGetValue(letter, out TMP_Character found) && found != null ? found.glyph : null;

        private static LetterTable Of(TMP_FontAsset font, float step, float close)
        {
            Texture2D sheet = font.atlasTexture;
            var cuts = new Dictionary<char, LetterTable.Cut>();
            for (char letter = '!'; letter <= '~'; letter++)
                if (One(font, letter) is Glyph glyph && glyph.atlasIndex == 0)
                {
                    GlyphRect at = glyph.glyphRect;
                    GlyphMetrics size = glyph.metrics;
                    cuts[letter] = new LetterTable.Cut(at.x, at.y, at.width, at.height, size.width, size.height, size.horizontalBearingX, size.horizontalBearingY);
                }
            return new LetterTable(Points(sheet), sheet.width, sheet.height, font.atlasPadding + 1f, cuts, step, close);
        }

        /// <summary>The game keeps the table on the graphics card only, so it's drawn into a picture of ours and read back.</summary>
        private static byte[] Points(Texture2D sheet)
        {
            RenderTexture before = RenderTexture.active, large = RenderTexture.GetTemporary(sheet.width, sheet.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var copy = new Texture2D(sheet.width, sheet.height, TextureFormat.RGBA32, false, true);
            try
            {
                Graphics.Blit(sheet, large);
                RenderTexture.active = large;
                copy.ReadPixels(new Rect(0f, 0f, sheet.width, sheet.height), 0, 0, false);
                byte[] four = copy.GetRawTextureData(), one = new byte[sheet.width * sheet.height];
                for (int i = 0; i < one.Length; i++)
                    one[i] = four[i * 4 + 3];
                return one;
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(large);
                Object.Destroy(copy);
            }
        }
    }
}
