using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CrewStations
{
    /// <summary>
    /// Our surface in front of the right-hand glass, and the lettering on the keys below it. They hang on the game's own
    /// screen object, so they move, tilt and break off with the cockpit. The game's mesh, material, texture and texture
    /// coordinates stay as they are: the left glass uses the same ones, and with our surface off the right one looks as ever.
    /// </summary>
    internal sealed class Glass : IDisposable
    {
        private static readonly int EmissionMap = Shader.PropertyToID("_EmissionMap"), EmissionColour = Shader.PropertyToID("_EmissionColor"),
            BaseColour = Shader.PropertyToID("_BaseColor"), BaseMap = Shader.PropertyToID("_BaseMap"), Smoothness = Shader.PropertyToID("_Smoothness");

        /// <summary>Graphics.DrawTexture doubles its colour.</summary>
        /// <summary>Lettering that's lit from behind, against a screen.</summary>
        private const float Behind = 0.55f;

        private static readonly Color Plain = new Color(0.5f, 0.5f, 0.5f, 0.5f);

        private readonly Renderer _front, _carrier;
        private readonly List<Object> _made = new List<Object>();
        private readonly GameObject _root;
        private readonly Renderer _page, _cue, _keys;

        /// <summary>On a glass of the aircraft's own: dark behind the page, where the game's picture would look out beside it.</summary>
        private readonly Renderer? _dark;
        private readonly Material _lit, _caps;
        private readonly RenderTexture _picture;
        private readonly Texture2D _drawn, _lettering;

        /// <param name="front">The game's own screen, for its material and its brightness.</param>
        /// <param name="carrier">What a monitor of ours stands in. Without one, our surfaces go in front of that screen.</param>
        public Glass(Renderer front, Renderer? carrier = null, Stand? stand = null)
        {
            _front = front;
            _carrier = carrier == null ? front : carrier;
            try
            {
                _picture = Keep(new RenderTexture(Pages.Width, Pages.Height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                {
                    name = "CrewStations page", useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Trilinear, anisoLevel = 4, wrapMode = TextureWrapMode.Clamp,
                });
                _drawn = Keep(new Texture2D(Pages.Width, Pages.Height, TextureFormat.RGBA32, false) { name = "CrewStations drawing", wrapMode = TextureWrapMode.Clamp });
                _lettering = Keep(new Texture2D(KeyCaps.Width * KeyCaps.Count, KeyCaps.Height, TextureFormat.RGBA32, true)
                {
                    name = "CrewStations keys", filterMode = FilterMode.Trilinear, anisoLevel = 4, wrapMode = TextureWrapMode.Clamp,
                });
                _lit = Copy("CrewStations page", _picture);
                _caps = Copy("CrewStations keys", _lettering);
                _caps.SetColor(BaseColour, new Color(0.035f, 0.04f, 0.04f));
                _caps.SetFloat(Smoothness, 0.35f);
                // From the start, and not only once the game changes how bright its screens are.
                if (_caps.HasProperty(EmissionColour))
                    _caps.SetColor(EmissionColour, _caps.GetColor(EmissionColour) * Behind);

                _root = Keep(new GameObject("CrewStations") { layer = _carrier.gameObject.layer });
                _root.transform.SetParent(_carrier.transform, false);
                _page = Surface("page", stand == null ? Sheet(1f) : Flat(stand.Page, 1f), _lit);
                _cue = Surface("cue", stand == null ? Sheet((float)Pages.Foot / Pages.Height) : Flat(stand.Page, (float)Pages.Foot / Pages.Height), _lit);
                if (stand?.Own != null)
                    _dark = Surface("dark", Flat(stand.Own, 1f, Stand.DarkLift), Copy("CrewStations dark", Texture2D.blackTexture));
                _keys = Surface("keys", stand == null ? Caps() : Lettering(stand.Letters, stand.Own == null ? Stand.LetterLift : Stand.PageLift), _caps);
                Black();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        /// <summary>The game's screen is there and on, or what a monitor of ours stands in.</summary>
        public bool FrontOn => _front != null && _carrier != null && _carrier.enabled && _carrier.gameObject.activeInHierarchy;

        public void Show(bool page, bool cue, bool keys)
        {
            _page.enabled = page;
            _cue.enabled = cue;
            _keys.enabled = keys;
            if (_dark != null)
                _dark.enabled = page;
        }

        /// <summary>As bright as the game has its own screens now, which it dims at night.</summary>
        public void Match()
        {
            Material theirs = _front.sharedMaterial;
            if (theirs == null || !theirs.HasProperty(EmissionColour))
                return;
            Color bright = theirs.GetColor(EmissionColour);
            if (_lit.GetColor(EmissionColour) == bright)
                return;
            _lit.SetColor(EmissionColour, bright);
            // Lettering lit from behind, less bright than a screen.
            _caps.SetColor(EmissionColour, bright * Behind);
        }

        /// <summary>At once, so a picture that's gone can't stand still on the glass.</summary>
        public void Black()
        {
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = Ready();
            GL.Clear(true, true, Color.black);
            RenderTexture.active = before;
            _picture.GenerateMips();
        }

        public void Take(byte[] page)
        {
            _drawn.LoadRawTextureData(page);
            _drawn.Apply(false);
        }

        public void TakeKeys(byte[] keys)
        {
            _lettering.SetPixelData(keys, 0);
            _lettering.Apply(true);
        }

        /// <summary>A picture or the map's ground, and the drawn page over it.</summary>
        /// <param name="picture">Fills the glass, whatever is see-through in it.</param>
        /// <param name="scale">Which part of the picture that is, as in Graphics.Blit.</param>
        /// <param name="under">Draws in the page's pixels from the top left, under the page.</param>
        public void Compose(Texture? picture, Vector2 scale, Vector2 offset, Action? under)
        {
            RenderTexture before = RenderTexture.active, page = Ready();
            if (picture != null)
                Graphics.Blit(picture, page, scale, offset);
            RenderTexture.active = page;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0f, Pages.Width, Pages.Height, 0f);
            try
            {
                if (picture == null)
                    GL.Clear(true, true, Color.black);
                under?.Invoke();
                Draw(new Rect(0f, 0f, Pages.Width, Pages.Height), _drawn, new Rect(0f, 0f, 1f, 1f), Color.white);
            }
            finally
            {
                GL.PopMatrix();
                RenderTexture.active = before;
            }
            page.GenerateMips();
        }

        public static void Draw(Rect where, Texture picture, Rect part, Color colour) => Graphics.DrawTexture(where, picture, part, 0, 0, 0, 0, colour * Plain);

        public void Dispose()
        {
            if (_picture != null)
                _picture.Release();
            foreach (Object made in _made)
                if (made != null)
                    Object.Destroy(made);
        }

        /// <summary>Its contents are lost when the graphics device resets, such as after a driver restart.</summary>
        private RenderTexture Ready()
        {
            if (!_picture.IsCreated())
                _picture.Create();
            return _picture;
        }

        private T Keep<T>(T made) where T : Object
        {
            _made.Add(made);
            return made;
        }

        /// <summary>The game's own screen material, with a picture of ours that fills it.</summary>
        private Material Copy(string name, Texture picture)
        {
            Material copy = Keep(new Material(_front.sharedMaterial) { name = name });
            copy.SetTexture(EmissionMap, picture);
            copy.SetTextureScale(BaseMap, Vector2.one);
            copy.SetTextureOffset(BaseMap, Vector2.zero);
            return copy;
        }

        private Renderer Surface(string name, Mesh mesh, Material material)
        {
            var surface = new GameObject("CrewStations " + name) { layer = _root.layer };
            surface.transform.SetParent(_root.transform, false);
            surface.AddComponent<MeshFilter>().sharedMesh = Keep(mesh);
            MeshRenderer renderer = surface.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = _carrier.receiveShadows;
            renderer.lightProbeUsage = _carrier.lightProbeUsage;
            renderer.reflectionProbeUsage = _carrier.reflectionProbeUsage;
            renderer.renderingLayerMask = _carrier.renderingLayerMask;
            renderer.enabled = false;
            return renderer;
        }

        /// <param name="up">How much of the glass, from the bottom. It shows the same part of the page.</param>
        private static Mesh Sheet(float up)
        {
            float[] at = Shape.Glass(up);
            var corners = new Vector3[4];
            for (int i = 0; i < 4; i++)
                corners[i] = new Vector3(at[i * 3], at[i * 3 + 1], at[i * 3 + 2]);
            var mesh = new Mesh { name = "CrewStations glass" };
            mesh.vertices = corners;
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, up), new Vector2(0f, up) };
            mesh.triangles = new[] { 0, 3, 2, 0, 2, 1 };
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>The page of a crew seat, or its lower part.</summary>
        private static Mesh Flat(Face page, float up, float lift = Stand.PageLift)
        {
            float top = page.Height * (1f - up);
            return Quads("CrewStations glass", new[] { page.At(0f, page.Height, lift), page.At(page.Width, page.Height, lift), page.At(page.Width, top, lift), page.At(0f, top, lift) }, up);
        }

        /// <summary>The lettering on its keys, side by side in one picture. Where the dark plate is behind it, it's as far out as the page, or the two would flicker far from the middle of the world.</summary>
        private static Mesh Lettering(Face[] keys, float lift)
        {
            var corners = new List<Spot>();
            foreach (Face key in keys)
                corners.AddRange(key.Corners(lift));
            return Quads("CrewStations keys", corners.ToArray(), 1f);
        }

        /// <summary>Flat pieces with four corners each from the lower left, that share a picture from left to right.</summary>
        private static Mesh Quads(string name, Spot[] corners, float up)
        {
            int many = corners.Length / 4;
            var places = new Vector2[corners.Length];
            var order = new int[many * 6];
            for (int i = 0; i < many; i++)
            {
                float from = (float)i / many, to = (i + 1f) / many;
                (places[i * 4], places[i * 4 + 1], places[i * 4 + 2], places[i * 4 + 3]) = (new Vector2(from, 0f), new Vector2(to, 0f), new Vector2(to, up), new Vector2(from, up));
                new[] { i * 4, i * 4 + 3, i * 4 + 2, i * 4, i * 4 + 2, i * 4 + 1 }.CopyTo(order, i * 6);
            }
            var mesh = new Mesh { name = name, vertices = Array.ConvertAll(corners, Wing.Of), uv = places, triangles = order };
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Six caps with a face and four sides each, over the keys the cockpit already has.</summary>
        private static Mesh Caps()
        {
            var points = new List<Vector3>();
            var places = new List<Vector2>();
            var order = new List<int>();
            void Side(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 low, Vector2 high)
            {
                int first = points.Count;
                points.AddRange(new[] { a, b, c, d });
                places.AddRange(new[] { low, new Vector2(high.x, low.y), high, new Vector2(low.x, high.y) });
                order.AddRange(new[] { first, first + 3, first + 2, first, first + 2, first + 1 });
            }
            for (int i = 0; i < Shape.Keys.Length; i++)
            {
                float left = Shape.Keys[i].From - Shape.KeySide, right = Shape.Keys[i].To + Shape.KeySide;
                Vector3 a = new Vector3(left, Shape.KeyBottom, Shape.KeyBottomAway), b = new Vector3(right, Shape.KeyBottom, Shape.KeyBottomAway);
                Vector3 c = new Vector3(right, Shape.KeyTop, Shape.KeyTopAway), d = new Vector3(left, Shape.KeyTop, Shape.KeyTopAway);
                Vector3 Back(Vector3 point) => new Vector3(point.x, point.y, Shape.KeyBack);
                float from = (float)i / KeyCaps.Count, to = (i + 1f) / KeyCaps.Count;
                Side(a, b, c, d, new Vector2(from, 0f), new Vector2(to, 1f));
                // The sides show the dark edge of the lettering's background.
                Vector2 dark = new Vector2(from + 0.002f, 0.01f), end = new Vector2(from + 0.004f, 0.03f);
                Side(d, c, Back(c), Back(d), dark, end);
                Side(Back(a), Back(b), b, a, dark, end);
                Side(Back(a), a, d, Back(d), dark, end);
                Side(b, Back(b), Back(c), c, dark, end);
            }
            var mesh = new Mesh { name = "CrewStations keys" };
            mesh.SetVertices(points);
            mesh.SetUVs(0, places);
            mesh.SetTriangles(order, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
