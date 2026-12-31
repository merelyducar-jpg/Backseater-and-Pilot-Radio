using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace CrewStations
{
    /// <summary>
    /// A small extra camera on the aircraft that draws into a page of ours and nowhere else. It can't point a sensor, light a
    /// target, turn a gun or be seen by anyone: it only looks. It draws while its picture is up and not a frame longer.
    /// </summary>
    internal abstract class OwnCamera : IDisposable
    {
        protected readonly Aircraft Aircraft;

        /// <summary>The part of the aircraft it's on, or null when it isn't on a single one.</summary>
        private readonly UnitPart? _part;
        private readonly Camera _camera;
        private readonly RenderTexture _picture;
        private readonly float _upright, _every, _opened;
        private Pulse _pulse;
        private float _next;

        // What it costs: how long frames took with and without the extra picture.
        private float _with, _without;
        private int _withCount, _withoutCount;
        private bool _drewLast;

        /// <summary>A picture has come in that wasn't shown yet.</summary>
        public bool Fresh { get; private set; }

        public int Drawn { get; private set; }

        public Texture Picture => _picture;

        /// <param name="upright">Degrees from the bottom to the top of its picture.</param>
        /// <param name="shape">How wide the picture is on the page for its height.</param>
        protected OwnCamera(string name, Aircraft aircraft, UnitPart? part, int width, int height, float upright, float shape, float near, float rate, CameraStateManager view)
        {
            Aircraft = aircraft;
            _part = part;
            _upright = upright;
            _every = 1f / rate;
            _picture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "CrewStations " + name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var holder = new GameObject("CrewStations " + name + " camera");
            _camera = holder.AddComponent<Camera>();
            _camera.enabled = false;
            Set(view, near, shape);
            _opened = Time.unscaledTime;
            _pulse.Beat(Time.unscaledTime, Time.frameCount);
        }

        /// <summary>The player's own view, or null while there is none to take the settings from.</summary>
        protected static CameraStateManager? View
        {
            get
            {
                CameraStateManager view = SceneSingleton<CameraStateManager>.i;
                return view == null || view.mainCamera == null ? null : view;
            }
        }

        /// <summary>What it's on is still there.</summary>
        protected abstract bool Mounted { get; }

        /// <summary>Broken off, or no new picture for a while.</summary>
        public bool Lost => !Mounted || _camera == null || (!(_part is null) && (_part == null || _part.IsDetached() || _part.parentUnit != Aircraft)) || _pulse.Stopped(Time.unscaledTime, Time.frameCount);

        /// <summary>Once a frame, after everything has moved.</summary>
        /// <returns>Whether it draws a picture in this one, and has to be put in its place.</returns>
        protected bool Due()
        {
            if (Drawn > 1)
            {
                if (_drewLast) { _with += Time.unscaledDeltaTime; _withCount++; }
                else { _without += Time.unscaledDeltaTime; _withoutCount++; }
            }
            bool due = Time.unscaledTime >= _next;
            _drewLast = due;
            _camera.enabled = due;
            if (due)
                _next = Math.Max(_next + _every, Time.unscaledTime);
            return due;
        }

        /// <summary>
        /// The graphics pipeline is about to draw a camera. The game moves everybody else's aircraft late in a frame, perhaps after
        /// this camera was put on one. In a crew seat it was up to a metre behind the gun then, with the barrels in its picture. So it's
        /// put there again now that nothing moves any more.
        /// </summary>
        public void Began(Camera camera)
        {
            if (ReferenceEquals(camera, _camera))
                Place();
        }

        /// <summary>To where it belongs now.</summary>
        protected abstract void Place();

        protected void Look(Vector3 from, Quaternion along, int zoom)
        {
            _camera.transform.SetPositionAndRotation(from, along);
            _camera.fieldOfView = Sight.Zoomed(_upright, zoom);
        }

        /// <summary>The graphics pipeline has just finished a camera.</summary>
        /// <returns>Whether it was this one.</returns>
        public bool Ended(Camera camera)
        {
            if (!ReferenceEquals(camera, _camera))
                return false;
            Drawn++;
            Fresh = true;
            _pulse.Beat(Time.unscaledTime, Time.frameCount);
            return true;
        }

        public void Used() => Fresh = false;

        public string Told() =>
            $"{Drawn} pictures in {Time.unscaledTime - _opened:0.0} s"
            + (_withCount > 0 && _withoutCount > 0 ? $", frames with one took {_with / _withCount * 1000f:0.0} ms and the others {_without / _withoutCount * 1000f:0.0} ms" : "");

        public void Dispose()
        {
            if (_camera != null)
            {
                _camera.enabled = false;
                _camera.targetTexture = null;
                Object.Destroy(_camera.gameObject);
            }
            _picture.Release();
            Object.Destroy(_picture);
        }

        /// <summary>
        /// As the player's own view sees the world, through the light renderer the game keeps for pictures on cockpit
        /// screens, without shadows and without the HUD.
        /// </summary>
        private void Set(CameraStateManager view, float near, float shape)
        {
            Camera main = view.mainCamera;
            _camera.CopyFrom(main);
            _camera.enabled = false;
            _camera.targetTexture = _picture;
            _camera.rect = new Rect(0f, 0f, 1f, 1f);
            _camera.cullingMask = main.cullingMask & ~((1 << PhysicsLayers.UI) | (1 << PhysicsLayers.HUD));
            _camera.nearClipPlane = near;
            _camera.depth = main.depth - 10f;
            _camera.fieldOfView = _upright;
            _camera.aspect = shape;

            UniversalAdditionalCameraData ours = _camera.GetUniversalAdditionalCameraData(), theirs = main.GetUniversalAdditionalCameraData();
            Camera? target = Screens.TargetCamera(Aircraft);
            UniversalAdditionalCameraData light = target != null ? target.GetUniversalAdditionalCameraData() : theirs;
            ours.renderType = CameraRenderType.Base;
            ours.SetRenderer(Screens.RendererOf(light));
            ours.renderPostProcessing = true;
            // The world's brightness is set on the camera that comes last in the player's own view.
            LayerMask looks = theirs.renderPostProcessing ? theirs.volumeLayerMask : default(LayerMask);
            foreach (Camera over in theirs.cameraStack)
                if (over != null && over.GetUniversalAdditionalCameraData() is UniversalAdditionalCameraData last && last.renderPostProcessing)
                    looks |= last.volumeLayerMask;
            ours.volumeLayerMask = looks;
            ours.renderShadows = false;
            ours.antialiasing = AntialiasingMode.None;
            ours.requiresDepthOption = light.requiresDepthOption;
            ours.requiresColorOption = light.requiresColorOption;
            ours.stopNaN = light.stopNaN;
            ours.dithering = light.dithering;
        }
    }
}
