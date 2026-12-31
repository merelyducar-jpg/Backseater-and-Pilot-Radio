using System;
using System.Reflection;
using NuclearOption.Networking;
using RadarsLayer;
using UnityEngine;

namespace CrewStations
{
    /// <summary>
    /// Reads one gun turret of the aircraft: where it points, what the game lets it reach, what it's after and what lies
    /// between. It only reads. Nothing here takes a gun, turns it, gives it a target or fires it, and the target is where the
    /// player's own side knows it to be, or last saw it.
    /// </summary>
    internal sealed class GunSight
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        // The game's limits for a gun aren't public. Without one of these there's no gun page, and everything else goes on.
        private static readonly FieldInfo? _pivot = typeof(Turret).GetField("elevationTransform", Private), _cones = typeof(Turret).GetField("firingCones", Private),
            _lowest = typeof(Turret).GetField("minElevation", Private), _highest = typeof(Turret).GetField("maxElevation", Private), _alignment = typeof(Turret).GetField("alignmentType", Private),
            _keepsOut = typeof(FiringCone).GetField("exclusion", Private), _muzzles = typeof(Gun).GetField("muzzles", Private);

        private static readonly RaycastHit[] Hits = new RaycastHit[64];

        private readonly Aircraft _aircraft;
        private Turret? _turret;
        private GunBox? _box;
        private GunLimits _limits;
        private FiringCone[] _around = Array.Empty<FiringCone>();
        private float _nextLook, _nextGround;
        private bool _hidden;
        private Unit? _asked;

        public GunSight(Aircraft aircraft) => _aircraft = aircraft;

        /// <returns>What's missing in this version of the game, or null.</returns>
        public static string? Missing => _pivot == null ? "Turret.elevationTransform" : _cones == null ? "Turret.firingCones" : _lowest == null ? "Turret.minElevation" : _highest == null ? "Turret.maxElevation"
            : _alignment == null ? "Turret.alignmentType" : _keepsOut == null ? "FiringCone.exclusion" : _muzzles == null ? "Gun.muzzles" : null;

        /// <summary>The gun that the page is about, or null. All its limits are given from its mount, so without that there's nothing to say.</summary>
        public Turret? Turret => _turret != null && _turret.transform.parent != null ? _turret : null;

        /// <summary>This player has it, and not only a look at it.</summary>
        public bool Held { get; private set; }

        /// <summary>There's a gun on the aircraft to show.</summary>
        public bool Has => Turret != null;

        public string Name => Turret?.GetWeaponStation()?.WeaponInfo is WeaponInfo info && info != null ? Letters.Plain(info.weaponName, "GUN", 28) : "GUN";

        /// <summary>Picks the gun, twice a second or at once: the one this player has, and otherwise the aircraft's first.</summary>
        /// <returns>Whether it's another one than before.</returns>
        public bool Look(object? crew, uint me, bool now = false)
        {
            if (!now && Time.unscaledTime < _nextLook)
                return false;
            _nextLook = Time.unscaledTime + 0.5f;
            Turret? held = crew == null || Missing != null ? null : CrewMod.GunOf(me);
            if (held != null && !Attached(held))
                held = null;
            Turret? next = held != null ? held : Missing != null ? null : First();
            // Alone aboard, it's the pilot's, who is this player.
            Held = next != null && (crew == null || held != null);
            if (ReferenceEquals(next, _turret))
                return false;
            _turret = next;
            _box = null;
            _asked = null;
            _hidden = false;
            if (next == null)
                return true;
            _around = _cones!.GetValue(next) as FiringCone[] ?? Array.Empty<FiringCone>();
            _limits = new GunLimits((float)_lowest!.GetValue(next), (float)_highest!.GetValue(next), next.GetTraverseRange(), Convert.ToInt32(_alignment!.GetValue(next)) == 1);
            // One that faces the side or the tail has its map around that.
            _box = new GunBox(next.HasFiringCone(out Vector3 facing, out _) && At(Seen(next, facing)) == Reach.Free ? GunBox.Angles(Seen(next, facing)).Turn : 0f);
            return true;
        }

        private Turret? First()
        {
            foreach (WeaponStation station in _aircraft.weaponStations)
                if (station.HasTurret())
                    foreach (Turret turret in station.Turrets)
                        if (turret != null && turret.GetAttachedUnit() == _aircraft && Attached(turret))
                            return turret;
            return null;
        }

        /// <summary>A turret lives on when its part has been shot off, but its gun knows.</summary>
        private static bool Attached(Turret turret) => turret.transform.parent != null && (!(turret.GetWeapon() is Weapon weapon) || weapon == null || weapon.IsAttached());

        /// <summary>Works out some more of the gun's map, a little in each frame.</summary>
        public void Measure()
        {
            if (Turret != null && _box is GunBox box && !box.Done)
                box.Measure(10, At);
        }

        /// <summary>The end of the barrel, or of all of them together, and the way it points. A gun without one has the point it tilts around.</summary>
        public bool TryGetBarrel(out Vector3 end, out Vector3 along)
        {
            end = along = default;
            if (!(Turret is Turret turret) || !(_pivot!.GetValue(turret) is Transform pivot) || pivot == null)
                return false;
            end = pivot.position;
            along = pivot.forward;
            if (!(turret.GetWeapon() is Gun gun) || gun == null || !(_muzzles!.GetValue(gun) is Transform[] muzzles) || muzzles.Length == 0)
                return true;
            Vector3 sum = Vector3.zero;
            foreach (Transform muzzle in muzzles)
            {
                if (muzzle == null)
                    return true;
                sum += muzzle.position;
            }
            end = sum / muzzles.Length;
            return true;
        }

        /// <summary>Everything the page shows, as of now.</summary>
        /// <param name="camera">The page has a place for the gun's picture.</param>
        public GunView Read(bool camera, bool live, int zoom)
        {
            var view = new GunView { Gun = Name, Held = Held, Camera = camera, Live = live, Zoom = zoom, Target = "" };
            if (!(Turret is Turret turret) || !(_box is GunBox box) || !TryGetBarrel(out _, out Vector3 along))
                return view;
            view.Box = box.Done && !box.Empty ? box : null;
            (view.Turn, view.Tilt) = Off(turret, box, along);
            view.Settled = turret.IsOnTarget();
            Transform hull = _aircraft.transform;
            view.Nose = Off(turret, box, hull.forward).Turn;
            view.RightSide = Off(turret, box, hull.right).Turn;
            view.LeftSide = Off(turret, box, -hull.right).Turn;

            Unit target = turret.GetTarget();
            FactionHQ side = _aircraft.NetworkHQ;
            if (target == null || target.disabled || side == null || !side.TryGetKnownPosition(target, out GlobalPosition known))
                return view;
            Vector3 from = ((Transform)_pivot!.GetValue(turret)).position, way = known.ToLocalPosition() - from;
            float metres = way.magnitude;
            (view.TargetTurn, view.TargetTilt) = Off(turret, box, way);
            view.Shot = Shots.Of(true, At(Seen(turret, way)), Hidden(target, from, way, metres), metres, turret.GetWeaponStation()?.WeaponInfo is WeaponInfo info && info != null ? info.targetRequirements.maxRange : 0f);
            view.Target = Letters.Plain(target.unitName, "TARGET", 28);
            view.Far = Reading.Of(UnitConverter.DistanceReading(metres));
            view.LastSeen = Contacts.TrackOf(target, side) == Track.Remembered;
            return view;
        }

        /// <summary>
        /// Whether the ground is between the gun and where the target is known to be, looked up five times a second. Whatever
        /// belongs to a unit doesn't count, not even as an unnamed thing in the way: one that nobody has found would be given away.
        /// </summary>
        private bool Hidden(Unit target, Vector3 from, Vector3 way, float metres)
        {
            if (ReferenceEquals(target, _asked) && Time.unscaledTime < _nextGround)
                return _hidden;
            _asked = target;
            _nextGround = Time.unscaledTime + 0.2f;
            _hidden = false;
            int count = metres < 1f ? 0 : Physics.RaycastNonAlloc(from, way / metres, Hits, metres, PhysicsLayers.AllTangible, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count && !_hidden; i++)
                _hidden = Shots.Hides(Hits[i].distance, metres, Hits[i].collider.GetComponentInParent<Unit>() != null || Hits[i].collider.GetComponentInParent<UnitPart>() != null);
            return _hidden;
        }

        /// <summary>What the gun can do in a direction, as its mount sees that. The limits are the game's own, and so is the check of its firing cones.</summary>
        private Reach At(Spot way)
        {
            if (!_limits.Allow(way))
                return Reach.Limits;
            Vector3 out_ = _turret!.transform.parent.rotation * new Vector3(way.X, way.Y, way.Z);
            if (FiringConeChecker.VectorWithinFiringCones(_around, out_, out _))
                return Reach.Free;
            // Which of them says no: one that keeps the gun off its own aircraft, or the edge of where it may point at all.
            foreach (FiringCone cone in _around)
                if ((bool)_keepsOut!.GetValue(cone) && !cone.VectorPermitted(out_, out _))
                    return Reach.Own;
            return Reach.Limits;
        }

        private static Spot Seen(Turret turret, Vector3 way)
        {
            Vector3 own = Quaternion.Inverse(turret.transform.parent.rotation) * way;
            return (own.x, own.y, own.z);
        }

        private static (float Turn, float Tilt) Off(Turret turret, GunBox box, Vector3 way)
        {
            (float turn, float tilt) = GunBox.Angles(Seen(turret, way));
            return (GunBox.Around(turn - box.Middle), tilt);
        }
    }
}
