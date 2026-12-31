using UnityEngine;

namespace CrewStations
{
    /// <summary>
    /// A small camera at the end of a gun's barrel, looking where the barrel points. So what's in front of the gun is in the
    /// picture, whether that's a hill or the aircraft itself. It goes along with the gun and has no say in where that points.
    /// </summary>
    internal sealed class GunCamera : OwnCamera
    {
        /// <summary>Degrees from the bottom to the top. The picture is wide and low, so that's about 60 across.</summary>
        public const float Upright = 18f;
        public const int Width = 512, Height = 141;

        /// <summary>In metres. A little above the barrel, and nothing nearer than this is drawn, so the barrel's own tip isn't in the way.</summary>
        private const float Over = 0.25f, Near = 0.5f;

        private readonly GunSight _gun;
        private readonly Turret _turret;
        private int _zoom;

        private GunCamera(GunSight gun, Turret turret, Aircraft aircraft, CameraStateManager view, float rate)
            : base("gun", aircraft, turret.GetComponentInParent<UnitPart>(), Width, Height, Upright, Pages.GunPicture.Wide / Pages.GunPicture.High, Near, rate, view)
        {
            _gun = gun;
            _turret = turret;
        }

        /// <returns>Null when there's no gun to look along.</returns>
        public static GunCamera? Open(GunSight gun, Aircraft aircraft, float rate) =>
            View is CameraStateManager view && gun.Turret is Turret turret && turret != null ? new GunCamera(gun, turret, aircraft, view, rate) : null;

        /// <summary>It's for the gun that's on the page now, which is still on the aircraft.</summary>
        protected override bool Mounted => _turret != null && ReferenceEquals(_gun.Turret, _turret);

        public void Tick(int zoom)
        {
            _zoom = zoom;
            if (Due())
                Place();
        }

        protected override void Place()
        {
            if (!_gun.TryGetBarrel(out Vector3 end, out Vector3 along))
                return;
            // Upright as the aircraft is, whatever the mount does. Straight up or down there's no such thing, and then its nose is at the top.
            Vector3 up = Aircraft.transform.up;
            Quaternion way = Quaternion.LookRotation(along, Mathf.Abs(Vector3.Dot(along, up)) > 0.98f ? Aircraft.transform.forward : up);
            Look(end + way * Vector3.up * Over, way, _zoom);
        }
    }
}
