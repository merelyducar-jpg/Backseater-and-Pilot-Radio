using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CrewStations
{
    /// <summary>
    /// A screen beside the seat: turned towards it as if on a swivel, with a case of ours behind it, or taken off and hung on the
    /// seat's arm. The panel and the pictures on it are RearPanels'. Only its place changes, only on this PC, and in the end it's put back.
    /// </summary>
    internal sealed class Wing : IDisposable
    {
        /// <summary>That mod has its pictures this far in front of the glass, and a black plate of its own behind them.</summary>
        private const float Front = 0.004f, Plate = 0.002f;

        private readonly Transform _panel;
        private readonly Vector3 _place, _size;
        private readonly Quaternion _turn;
        private readonly Renderer _inside;
        private readonly Material _black;
        private readonly Face _flat;
        private readonly Face? _near;
        private Mesh? _shape;
        private GameObject? _case;

        /// <summary>Where the screen is now, for the pointer.</summary>
        public Face Face { get; private set; }

        /// <summary>That mod has taken it away.</summary>
        public bool Gone => _panel == null;

        /// <summary>It's the only panel of its name there, as large as was measured and where that mod puts it, so it can go on the arm.</summary>
        public bool Fits { get; private set; }

        private Wing(Renderer inside, Transform panel, Material black, Face flat, Face? near)
        {
            _inside = inside;
            _panel = panel;
            _black = black;
            _place = panel.localPosition;
            _turn = panel.localRotation;
            _size = panel.localScale;
            _flat = Face = flat;
            _near = near;
        }

        /// <summary>That mod's panel by its name and by where it is, or null while there is none.</summary>
        public static Wing? On(Renderer inside, Beside one)
        {
            Vector3 middle = Of(one.Face.At(one.Face.Width / 2f, one.Face.Height / 2f));
            Transform cockpit = inside.transform;
            Wing? found = null;
            for (int i = 0; i < cockpit.childCount; i++)
            {
                Transform child = cockpit.GetChild(i);
                if (!child.name.StartsWith(one.Panel, StringComparison.Ordinal) || !child.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null
                    || !child.TryGetComponent(out Renderer plate) || plate.sharedMaterial == null || (filter.sharedMesh.bounds.center - middle).magnitude >= 0.02f)
                    continue;
                if (found != null)
                {
                    found.Fits = false;
                    break;
                }
                found = new Wing(inside, child, plate.sharedMaterial, one.Face, one.Near) { Fits = one.Near != null && AtHome(child) && Sized(filter.sharedMesh.bounds.size, one.Face) };
            }
            return found;
        }

        private static bool AtHome(Transform panel) => panel.localPosition == Vector3.zero && panel.localRotation == Quaternion.identity && panel.localScale == Vector3.one;

        /// <summary>To a centimetre. On the arm another shape would leave a gap or stand out over the rim.</summary>
        private static bool Sized(Vector3 size, Face face)
        {
            Vector3 one = Of(face.At(0f, face.Height)) - Of(face.At(face.Width, 0f));
            return Mathf.Abs(size.x - Mathf.Abs(one.x)) < 0.01f && Mathf.Abs(size.y - Mathf.Abs(one.y)) < 0.01f && Mathf.Abs(size.z - Mathf.Abs(one.z)) < 0.01f;
        }

        /// <summary>Off its glass and onto the arm, as a whole. Its old glass and the new one are black behind it.</summary>
        public void Hang()
        {
            Clear();
            if (_panel == null || _near == null)
                return;
            Face = _near;
            Hold hold = _flat.Onto(_near, Front);
            _panel.localPosition = Of(hold.Place);
            _panel.localRotation = new Quaternion(hold.X, hold.Y, hold.Z, hold.W);
            _panel.localScale = Vector3.one * hold.Scale;
            var all = new Spot[8];
            _flat.Corners(Plate).CopyTo(all, 0);
            _near.Corners(hold.Scale * (Plate - Front) - 0.0005f).CopyTo(all, 4);
            (_case, _shape) = Case(_inside, _black, "CrewStations cover", all);
        }

        /// <param name="degrees">0 for as it is in the cockpit.</param>
        public void Turn(float degrees)
        {
            Clear();
            Face = _flat.Turned(degrees, out Spot pivot, out Spot shift);
            if (_panel == null)
                return;
            Quaternion turned = Quaternion.AngleAxis(degrees, Vector3.up);
            _panel.localPosition = Of(pivot) + turned * (_place - Of(pivot)) + Of(shift);
            _panel.localRotation = turned * _turn;
            _panel.localScale = _size;
            if (degrees == 0f)
                return;
            // The cockpit's own glass glows, and that mod's black plate has gone from it with the picture. A plate of ours takes its place.
            Spot[] box = Face.Case(_flat, 0.012f, 0.001f), all = new Spot[box.Length + 4];
            box.CopyTo(all, 0);
            _flat.Corners(Plate).CopyTo(all, box.Length);
            (_case, _shape) = Case(_inside, _black, "CrewStations case", all);
        }

        public void Dispose()
        {
            Clear();
            if (_panel == null)
                return;
            _panel.localPosition = _place;
            _panel.localRotation = _turn;
            _panel.localScale = _size;
        }

        private void Clear()
        {
            if (_case != null)
                Object.Destroy(_case);
            if (_shape != null)
                Object.Destroy(_shape);
            _case = null;
            _shape = null;
        }

        /// <summary>Plain flat pieces in the cockpit's own material, four corners each.</summary>
        public static (GameObject, Mesh) Case(Renderer inside, Material black, string name, Spot[] corners)
        {
            var points = new Vector3[corners.Length];
            var places = new Vector2[corners.Length];
            var order = new int[corners.Length / 4 * 6];
            for (int i = 0; i < corners.Length; i++)
            {
                points[i] = Of(corners[i]);
                places[i] = new Vector2(i % 4 == 1 || i % 4 == 2 ? 1f : 0f, i % 4 >= 2 ? 1f : 0f);
            }
            for (int i = 0; i < corners.Length / 4; i++)
                (order[i * 6], order[i * 6 + 1], order[i * 6 + 2], order[i * 6 + 3], order[i * 6 + 4], order[i * 6 + 5]) = (i * 4, i * 4 + 3, i * 4 + 2, i * 4, i * 4 + 2, i * 4 + 1);
            var shape = new Mesh { name = name, vertices = points, uv = places, triangles = order };
            shape.RecalculateNormals();
            shape.RecalculateTangents();
            shape.RecalculateBounds();
            var made = new GameObject(name) { layer = inside.gameObject.layer };
            made.transform.SetParent(inside.transform, false);
            made.AddComponent<MeshFilter>().sharedMesh = shape;
            MeshRenderer renderer = made.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = black;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            Like(renderer, inside);
            return (made, shape);
        }

        /// <summary>Lit the way the cockpit around it is.</summary>
        public static void Like(Renderer ours, Renderer inside)
        {
            ours.receiveShadows = inside.receiveShadows;
            ours.lightProbeUsage = inside.lightProbeUsage;
            ours.reflectionProbeUsage = inside.reflectionProbeUsage;
            ours.renderingLayerMask = inside.renderingLayerMask;
        }

        public static Vector3 Of(Spot at) => new Vector3(at.X, at.Y, at.Z);
    }
}
