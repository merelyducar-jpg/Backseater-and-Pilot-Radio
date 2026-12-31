using System;
using UnityEngine;

namespace CrewStations
{
    /// <summary>
    /// A second look through the aircraft's own nose window, from the place the crew system uses for its full-screen view. The
    /// game has no picture of its own from there. On hold, and off unless its setting is on.
    /// </summary>
    internal sealed class NoseCamera : OwnCamera
    {
        public const float Upright = 45f;
        public const int Width = 512, Height = 300;

        private readonly Transform _mount;
        private readonly Func<float, float, (float Yaw, float Pitch)> _limit;
        private CameraMemory? _look;

        private NoseCamera(Aircraft aircraft, Transform mount, float near, Func<float, float, (float, float)> limit, CameraStateManager view, float rate)
            : base("nose", aircraft, mount.GetComponentInParent<UnitPart>(), Width, Height, Upright, (float)Pages.Width / Pages.Height, near, rate, view)
        {
            _mount = mount;
            _limit = limit;
        }

        /// <returns>Null when there's nowhere to look from.</returns>
        public static NoseCamera? Open(Aircraft aircraft, float rate) =>
            !(View is CameraStateManager view) || !CrewMod.TryGetMount(aircraft, out Transform mount, out float near, out Func<float, float, (float, float)> limit)
                ? null : new NoseCamera(aircraft, mount, near, limit, view, rate);

        /// <summary>The way this camera can look that is nearest to the one asked for.</summary>
        public (float Yaw, float Pitch) Limit(float yaw, float pitch) => _limit(yaw, pitch);

        protected override bool Mounted => _mount != null;

        public void Tick(CameraMemory look)
        {
            _look = look;
            if (Due())
                Place();
        }

        protected override void Place()
        {
            if (_look == null)
                return;
            (float yaw, float pitch) = _limit(_look.Yaw, _look.Pitch);
            Look(_mount.position, Aircraft.transform.rotation * Quaternion.Euler(pitch, yaw, 0f), _look.Zoom);
        }
    }
}
