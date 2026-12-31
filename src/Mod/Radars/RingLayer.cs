using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RadarsLayer
{
    /// <summary>
    /// The rings. Each one hangs from the stock symbol itself, so wherever the game puts, moves, freezes, hides or removes the
    /// symbol, the ring goes too. This class never works out or sets a position on the map.
    /// </summary>
    internal static class RingLayer
    {
        private const string Name = "RadarsLayer.Ring";

        /// <summary>Ring width compared with the symbol's longest side.</summary>
        private const float Scale = 1.9f;

        private static readonly Color Tint = new Color(1f, 0.78f, 0.2f, 1f);

        private sealed class Mark
        {
            public Image Image = null!;
            public Ring Ring;
            public int Pass;
        }

        private static readonly Dictionary<UnitMapIcon, Mark> Marks = new Dictionary<UnitMapIcon, Mark>();
        private static readonly List<UnitMapIcon> Gone = new List<UnitMapIcon>();
        private static readonly Sprite?[] Sprites = new Sprite?[4];
        private static int _pass;

        public static int Count => Marks.Count;

        /// <summary>Goes through the symbols already on the map once. Anything that no longer qualifies loses its ring.</summary>
        public static void Draw(DynamicMap map, FactionHQ side, bool includeCapableAircraft, TestLog.Tally? tally)
        {
            _pass++;
            List<MapIcon> icons = map.mapIcons;
            for (int i = 0; i < icons.Count; i++)
            {
                if (!(icons[i] is UnitMapIcon icon) || icon == null)
                    continue;
                Unit unit = icon.unit;
                if (unit == null || unit.definition == null)
                    continue;
                TypeFacts type = UnitTypes.Of(unit.definition);
                Evidence evidence = Rules.Judge(type, EmitterReports.Has(unit), includeCapableAircraft);
                if (evidence == Evidence.None || !Contacts.Hostile(unit, side))
                    continue;
                Track track = Contacts.TrackOf(unit, side);
                bool standing = track == Track.None && Contacts.Standing(unit, type);
                bool shown = Contacts.Shown(icon);
                Ring ring = Rules.RingFor(evidence, true, shown, track, standing);
                // What the map isn't showing stays out of the log too, even as a number.
                if (shown)
                    tally?.Add(map, icon, unit, type, evidence, track, ring);
                if (ring != Ring.None)
                    Put(icon, ring);
            }

            foreach (KeyValuePair<UnitMapIcon, Mark> pair in Marks)
            {
                if (pair.Value.Pass != _pass)
                    Gone.Add(pair.Key);
            }
            foreach (UnitMapIcon icon in Gone)
                Forget(icon);
            Gone.Clear();
        }

        public static void Clear()
        {
            if (Marks.Count == 0)
                return;
            foreach (Mark mark in Marks.Values)
                Remove(mark);
            Marks.Clear();
        }

        public static void Forget(UnitMapIcon icon)
        {
            // By reference: the symbol may already be destroyed, and Unity then calls it null.
            if (icon is null || !Marks.TryGetValue(icon, out Mark mark))
                return;
            Marks.Remove(icon);
            Remove(mark);
        }

        private static void Remove(Mark mark)
        {
            if (mark.Image == null)
                return;
            // Destroy waits for the end of the frame, and the ring should be gone in this one.
            mark.Image.enabled = false;
            Object.Destroy(mark.Image.gameObject);
        }

        private static void Put(UnitMapIcon icon, Ring ring)
        {
            Image symbol = icon.iconImage;
            if (!Marks.TryGetValue(icon, out Mark mark) || mark.Image == null || mark.Image.transform.parent != symbol.transform)
            {
                if (mark != null)
                    Remove(mark);
                Marks[icon] = mark = new Mark { Image = Create(symbol) };
            }
            mark.Pass = _pass;
            if (mark.Ring != ring)
            {
                mark.Ring = ring;
                mark.Image.sprite = SpriteFor(ring);
            }

            // As faint as the symbol, in case the game or another mod fades it.
            Color tint = Tint;
            tint.a = symbol.color.a;
            if (mark.Image.color != tint)
                mark.Image.color = tint;
            Fit(symbol.rectTransform, mark.Image.rectTransform);
        }

        private static Image Create(Image symbol)
        {
            Transform old = symbol.transform.Find(Name);
            if (old != null)
            {
                old.gameObject.SetActive(false);
                Object.Destroy(old.gameObject);
            }
            var ring = new GameObject(Name, typeof(RectTransform)) { layer = symbol.gameObject.layer };
            ring.transform.SetParent(symbol.transform, false);
            Image image = ring.AddComponent<Image>();
            image.raycastTarget = false;
            image.maskable = symbol.maskable;
            return image;
        }

        /// <summary>
        /// Keeps the ring round where the game stretches a symbol, as it can to a ship's true shape. Uses the symbol's own size
        /// and scale only. A new child sits in the middle of its parent, so there's no position to set.
        /// </summary>
        private static void Fit(RectTransform symbol, RectTransform ring)
        {
            Vector2 size = symbol.rect.size;
            Vector3 scale = symbol.lossyScale;
            float x = Mathf.Abs(scale.x), y = Mathf.Abs(scale.y);
            if (x < 1e-9f || y < 1e-9f)
                return;
            float across = Mathf.Max(size.x * x, size.y * y) * Scale;
            var fitted = new Vector2(across / x, across / y);
            if ((ring.sizeDelta - fitted).sqrMagnitude > 0.01f)
                ring.sizeDelta = fitted;
        }

        private static Sprite SpriteFor(Ring ring)
        {
            Sprite? sprite = Sprites[(int)ring];
            if (sprite == null)
                Sprites[(int)ring] = sprite = Pictures.Make(RingArt.Render(ring), RingArt.Size, 0f);
            return sprite;
        }
    }

    internal static class Pictures
    {
        public static Sprite Make(byte[] pixels, int size, float border)
        {
            var colours = new Color32[size * size];
            for (int i = 0; i < colours.Length; i++)
                colours[i] = new Color32(pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2], pixels[i * 4 + 3]);
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, border <= 0f)
            {
                name = "RadarsLayer",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = border <= 0f ? FilterMode.Trilinear : FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels32(colours);
            texture.Apply(true, true);
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, Vector4.one * border);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }
    }
}
