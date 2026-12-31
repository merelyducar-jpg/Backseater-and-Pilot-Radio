using System;
using System.Collections.Generic;
using NuclearOption.PhysicalHUD;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CrewStations
{
    /// <summary>
    /// Keeps the HUD off a crew member's screens. The game draws all of its HUD with a camera of its own and lays that picture
    /// over everything, so the marks of units far outside would lie on a map or a list. Here that camera also gets a surface
    /// with the outlines of the screens, which it draws last and which leaves nothing where it is. No mark is changed or
    /// switched off, and next to the screens all of them are as ever.
    /// </summary>
    internal static class Cover
    {
        private static readonly List<(Transform On, Spot[] Corners)> _screens = new List<(Transform, Spot[])>();
        private static readonly List<(float X, float Y)[]> _seen = new List<(float, float)[]>();
        private static readonly List<Vector3> _points = new List<Vector3>();
        private static readonly List<int> _order = new List<int>();

        private static GameObject? _surface;
        private static MeshRenderer? _drawn;
        private static Mesh? _shape;
        private static Material? _nothing;
        private static bool _hooked, _off, _told;
        private static float _since = -1f;
        private static bool _warned;
        private static int _frame;

        /// <summary>For this frame: a screen that somebody on this PC sits at. Everything has to be named anew on each frame.</summary>
        /// <param name="on">In whose space it was measured.</param>
        /// <param name="rim">How much of its frame goes with it, in metres.</param>
        public static void Add(Transform on, Face face, float rim)
        {
            Fresh();
            float across = rim / face.Wide * face.Width, down = rim / face.High * face.Height;
            _screens.Add((on, new[] { face.At(-across, face.Height + down), face.At(face.Width + across, face.Height + down), face.At(face.Width + across, -down), face.At(-across, -down) }));
        }

        private static void Fresh()
        {
            if (_frame == Time.frameCount)
                return;
            _frame = Time.frameCount;
            _screens.Clear();
        }

        /// <summary>Whether something this large around a place on the screen would lie on one of them. In pixels from the lower left. CrewSync asks this for its brackets.</summary>
        public static bool Hides(float x, float y, float reach)
        {
            if (_drawn == null || !_drawn.enabled)
                return false;
            foreach ((float X, float Y)[] one in _seen)
                if (Outline.Touches(one, x, y, reach, Screen.width, Screen.height))
                    return true;
            return false;
        }

        /// <summary>After everything that has a screen has named it.</summary>
        public static void Tick()
        {
            Fresh();
            PhysicalHUDRoot root = SceneSingleton<PhysicalHUDRoot>.i;
            Camera? eye = root == null ? null : root.HUDOverlayCamera;
            CameraStateManager view = SceneSingleton<CameraStateManager>.i;
            if (_off || _screens.Count == 0 || !Settings.CleanScreens || eye == null || root!.HMDCenter == null || view == null || view.cockpitCamRender == null || view.mainCamera == null)
            {
                Hide();
                return;
            }
            int layer = root.HMDCenter.gameObject.layer, only = 1 << layer;
            // Anywhere else this surface would be a black patch. The game sets its cameras up a moment after somebody has sat down.
            if ((eye.cullingMask & only) == 0 || (view.mainCamera.cullingMask & only) != 0 || (view.cockpitCamRender.cullingMask & only) != 0)
            {
                Hide();
                if (_since < 0f)
                    _since = Time.unscaledTime;
                if (_warned || Time.unscaledTime - _since < 10f)
                    return;
                _warned = true;
                Plugin.Log.LogWarning($"The HUD isn't drawn the way this knows it (layer {layer}; HUD {eye.cullingMask:X}{(eye.enabled ? "" : " off")}, outside {view.mainCamera.cullingMask:X}, cockpit {view.cockpitCamRender.cullingMask:X}), so its marks are on the crew's screens for now.");
                return;
            }
            _since = -1f;
            if (_surface == null && !Make())
                return;
            _surface!.layer = layer;
            _drawn!.enabled = true;
            if (!_hooked)
            {
                RenderPipelineManager.beginCameraRendering += Began;
                _hooked = true;
            }
            Place(view.cockpitCamRender, eye);
            if (_told)
                return;
            _told = true;
            Plugin.Log.LogInfo($"The HUD's marks stay off {_screens.Count} screens in this seat.");
        }

        public static void Leave()
        {
            Hide();
            foreach (Object? made in new Object?[] { _surface, _shape, _nothing })
                if (made != null)
                    Object.Destroy(made);
            _surface = null;
            _drawn = null;
            _shape = null;
            _nothing = null;
        }

        private static void Hide()
        {
            _told = false;
            _seen.Clear();
            if (_hooked)
                RenderPipelineManager.beginCameraRendering -= Began;
            _hooked = false;
            if (_drawn != null)
                _drawn.enabled = false;
        }

        /// <summary>The cockpit and the view have their places for this frame only now.</summary>
        private static void Began(ScriptableRenderContext context, Camera camera)
        {
            CameraStateManager view = SceneSingleton<CameraStateManager>.i;
            PhysicalHUDRoot root = SceneSingleton<PhysicalHUDRoot>.i;
            if (view != null && root != null && camera == root.HUDOverlayCamera && view.cockpitCamRender != null)
                Part.Clean.Run(() => Place(view.cockpitCamRender, camera));
        }

        /// <summary>The outlines as the cockpit's camera sees them, laid out where the HUD's camera has the same places on the screen.</summary>
        private static void Place(Camera eyes, Camera hud)
        {
            if (_shape == null || _surface == null)
                return;
            // The outlines are laid out from the middle of the world. The game moves everything in it back there as the aircraft flies
            // away, this surface too, and a few minutes after take-off it was far beside the view.
            _surface.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _seen.Clear();
            _points.Clear();
            _order.Clear();
            Matrix4x4 to = eyes.worldToCameraMatrix, widens = eyes.projectionMatrix;
            float ahead = Mathf.Lerp(hud.nearClipPlane, hud.farClipPlane, 0.1f);
            Spot Sees(Transform on, Spot at)
            {
                Vector3 there = to.MultiplyPoint3x4(on.TransformPoint(Wing.Of(at)));
                return new Spot(there.x, there.y, -there.z);
            }
            foreach ((Transform on, Spot[] corners) in _screens)
            {
                if (on == null)
                    continue;
                (float X, float Y)[] outline = Outline.Of(Array.ConvertAll(corners, corner => Sees(on, corner)), widens.m00, widens.m11);
                if (outline.Length == 0)
                    continue;
                _seen.Add(outline);
                int first = _points.Count;
                foreach ((float x, float y) in outline)
                    _points.Add(hud.ViewportToWorldPoint(new Vector3(Mathf.Clamp(x, -Beside, 1f + Beside), Mathf.Clamp(y, -Beside, 1f + Beside), ahead)));
                for (int i = 2; i < outline.Length; i++)
                    _order.AddRange(new[] { first, first + i - 1, first + i });
            }
            _shape.Clear();
            _shape.SetVertices(_points);
            _shape.SetTriangles(_order, 0, false);
            // Never left out as being beside the view.
            _shape.bounds = new Bounds(hud.transform.position, Vector3.one * 100000f);
        }

        /// <summary>So many screens to the side a corner can be. Cut off nearer than that, the edges between two corners would lean.</summary>
        private const float Beside = 100f;

        private static bool Make()
        {
            Shader plain = Shader.Find("Hidden/Internal-Colored");
            if (plain == null)
            {
                _off = true;
                Plugin.Log.LogWarning("Unity's plain shader isn't there, so the HUD's marks stay on the crew's screens.");
                return false;
            }
            // A new mission takes the surface with it, and leaves these.
            foreach (Object? old in new Object?[] { _shape, _nothing })
                if (old != null)
                    Object.Destroy(old);
            _nothing = new Material(plain) { name = "CrewStations cover", hideFlags = HideFlags.HideAndDontSave, renderQueue = 5000 };
            // Whatever has been drawn there is multiplied by nothing.
            _nothing.SetInt("_SrcBlend", (int)BlendMode.Zero);
            _nothing.SetInt("_DstBlend", (int)BlendMode.Zero);
            _nothing.SetInt("_Cull", (int)CullMode.Off);
            _nothing.SetInt("_ZWrite", 0);
            _nothing.SetInt("_ZTest", (int)CompareFunction.Always);
            _shape = new Mesh { name = "CrewStations cover" };
            _shape.MarkDynamic();
            _surface = new GameObject("CrewStations cover");
            _surface.AddComponent<MeshFilter>().sharedMesh = _shape;
            MeshRenderer drawn = _drawn = _surface.AddComponent<MeshRenderer>();
            drawn.sharedMaterial = _nothing;
            drawn.shadowCastingMode = ShadowCastingMode.Off;
            drawn.receiveShadows = false;
            drawn.lightProbeUsage = LightProbeUsage.Off;
            drawn.reflectionProbeUsage = ReflectionProbeUsage.Off;
            // After everything else on the HUD.
            SortingLayer[] layers = SortingLayer.layers;
            if (layers.Length > 0)
                drawn.sortingLayerID = layers[layers.Length - 1].id;
            drawn.sortingOrder = short.MaxValue;
            return true;
        }
    }
}
