using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CrewStations
{
    /// <summary>
    /// One page of ours in front of a screen in a crew seat, or on a monitor of ours where there's none. In the Medusa's rear
    /// cockpit the screens are only glowing parts of the interior, and RearPanels has the front screens' pictures a few
    /// millimetres before them. Ours hangs before those, on the interior itself, so it moves and breaks off with it. Nothing of
    /// the game's is changed: with ours off, everything is as it was.
    /// </summary>
    internal sealed class Pane : IDisposable
    {
        private static readonly int EmissionMap = Shader.PropertyToID("_EmissionMap"), EmissionColour = Shader.PropertyToID("_EmissionColor"), BaseMap = Shader.PropertyToID("_BaseMap"), BaseColour = Shader.PropertyToID("_BaseColor");

        private readonly Renderer _inside, _front;
        private readonly Face _face;
        private readonly float _lift;
        private readonly List<Object> _made = new List<Object>();
        private readonly GameObject _root;
        private readonly Renderer _page;
        private readonly Renderer? _tab;
        private readonly Material _lit;
        private readonly RenderTexture _picture;
        private readonly Texture2D _drawn;

        /// <param name="inside">The rear cockpit's interior, in whose space the face is measured.</param>
        /// <param name="front">The game's own screen in the front. Ours glows with its material.</param>
        /// <param name="tab">A part of the page that can be shown without the rest: from the left, from the top, width and height.</param>
        /// <param name="lift">How far in front of the glass it hangs, in metres.</param>
        /// <param name="rim">How much wider than the page its case is on each side, where it has one.</param>
        /// <param name="paint">The case's colour, or null for the finish of the cockpit around it.</param>
        public Pane(Renderer inside, Renderer front, Face face, float lift, string name, (float X, float Y, float Wide, float High)? tab = null, float rim = 0.012f, Color? paint = null)
        {
            _inside = inside;
            _front = front;
            _face = face;
            _lift = lift;
            name = "CrewStations " + name;
            try
            {
                _picture = Keep(new RenderTexture(face.Width, face.Height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                {
                    name = name, useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Trilinear, anisoLevel = 4, wrapMode = TextureWrapMode.Clamp,
                });
                _drawn = Keep(new Texture2D(face.Width, face.Height, TextureFormat.RGBA32, false) { name = name + " drawing", wrapMode = TextureWrapMode.Clamp });
                _lit = Keep(new Material(front.sharedMaterial) { name = name });
                _lit.SetTexture(EmissionMap, _picture);
                _lit.SetTextureScale(BaseMap, Vector2.one);
                _lit.SetTextureOffset(BaseMap, Vector2.zero);
                _root = Keep(new GameObject(name) { layer = inside.gameObject.layer });
                _root.transform.SetParent(inside.transform, false);
                _page = Surface("page", 0f, 0f, face.Width, face.Height);
                if (tab is (float x, float y, float wide, float high))
                    _tab = Surface("tab", x, y, x + wide, y + high);
                if (face.Deep > 0f)
                {
                    Material shell = inside.sharedMaterials[0];
                    if (paint is Color colour)
                    {
                        shell = Keep(new Material(front.sharedMaterial) { name = name + " case" });
                        shell.SetTexture(EmissionMap, Texture2D.blackTexture);
                        shell.SetColor(BaseColour, colour);
                    }
                    // A thin case lies closer behind its page than the usual one.
                    (GameObject made, Mesh shape) = Wing.Case(inside, shell, name + " case", face.Case(null, rim, paint == null ? _lift - 0.001f : 0f));
                    Keep(made);
                    Keep(shape);
                }
                Black();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Show(bool page, bool tab)
        {
            _page.enabled = page;
            if (_tab != null)
                _tab.enabled = tab;
        }

        /// <summary>As bright as the game has its own screens now, which it dims at night.</summary>
        public void Match()
        {
            Material theirs = _front.sharedMaterial;
            if (theirs != null && theirs.HasProperty(EmissionColour) && _lit.GetColor(EmissionColour) != theirs.GetColor(EmissionColour))
                _lit.SetColor(EmissionColour, theirs.GetColor(EmissionColour));
        }

        public void Black()
        {
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = Ready();
            GL.Clear(true, true, Color.black);
            RenderTexture.active = before;
            _picture.GenerateMips();
        }

        /// <summary>A finished page, with the map's ground or nothing under it.</summary>
        /// <param name="under">Draws in the page's pixels from the top left.</param>
        public void Put(byte[] page, Action? under)
        {
            _drawn.LoadRawTextureData(page);
            _drawn.Apply(false);
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = Ready();
            GL.PushMatrix();
            GL.LoadPixelMatrix(0f, _face.Width, _face.Height, 0f);
            try
            {
                GL.Clear(true, true, Color.black);
                under?.Invoke();
                Glass.Draw(new Rect(0f, 0f, _face.Width, _face.Height), _drawn, new Rect(0f, 0f, 1f, 1f), Color.white);
            }
            finally
            {
                GL.PopMatrix();
                RenderTexture.active = before;
            }
            _picture.GenerateMips();
        }

        /// <summary>A picture that fills the page.</summary>
        public void Put(Texture picture)
        {
            RenderTexture before = RenderTexture.active;
            Graphics.Blit(picture, Ready());
            RenderTexture.active = before;
            _picture.GenerateMips();
        }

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

        /// <summary>A part of the page where it is on the glass, given in the page's pixels.</summary>
        private Renderer Surface(string name, float left, float top, float right, float bottom)
        {
            Vector3 At(float x, float y) => Wing.Of(_face.At(x, y, _lift));
            Vector2 Of(float x, float y) => new Vector2(x / _face.Width, 1f - y / _face.Height);
            Mesh mesh = Keep(new Mesh { name = "CrewStations " + name });
            mesh.vertices = new[] { At(left, bottom), At(right, bottom), At(right, top), At(left, top) };
            mesh.uv = new[] { Of(left, bottom), Of(right, bottom), Of(right, top), Of(left, top) };
            mesh.triangles = new[] { 0, 3, 2, 0, 2, 1 };
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();

            var surface = new GameObject("CrewStations " + name) { layer = _root.layer };
            surface.transform.SetParent(_root.transform, false);
            surface.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = surface.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _lit;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            Wing.Like(renderer, _inside);
            renderer.enabled = false;
            return renderer;
        }
    }
}
