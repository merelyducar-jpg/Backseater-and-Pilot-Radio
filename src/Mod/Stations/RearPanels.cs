using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CrewStations
{
    /// <summary>
    /// Pictures on the screens of a back seat. The game only makes those glow. Here each has a black plate a little before its
    /// glass, and before that one of the front screens' own live pictures: the radar scope on the large ones, and the target
    /// camera on those above. A <see cref="Wing"/> can turn a panel towards the seat or hang it on the arm.
    /// </summary>
    internal sealed class RearPanels : IDisposable
    {
        private const float Plate = 0.002f, Front = 0.004f;
        private static readonly int EmissionMap = Shader.PropertyToID("_EmissionMap"), EmissionColour = Shader.PropertyToID("_EmissionColor"), BaseMap = Shader.PropertyToID("_BaseMap"), BaseColour = Shader.PropertyToID("_BaseColor");

        private readonly Aircraft _aircraft;
        private readonly Renderer _inside, _front;
        private readonly Material _black, _scope, _target;
        private readonly List<Object> _made = new List<Object>();

        public RearPanels(Aircraft aircraft, Renderer inside, Renderer front, SeatPlan plan)
        {
            (_aircraft, _inside, _front) = (aircraft, inside, front);
            try
            {
                _black = Keep(new Material(front.sharedMaterial) { name = "Crew screen, off" });
                _black.SetTexture(EmissionMap, Texture2D.blackTexture);
                _black.SetColor(BaseColour, Color.black);
                _scope = Lit("scope");
                _target = Lit("target");
                Panel("Crew screen left bottom", plan.Map, _scope);
                Panel("Crew screen left top", plan.Card, _target);
                for (int i = 0; i < plan.Beside.Length; i++)
                    Panel(plan.Beside[i].Panel, plan.Beside[i].Face, i == 0 ? _scope : _target);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        /// <summary>The pictures are live by themselves. This only keeps up with new ones, the brightness and the power.</summary>
        public void Tick(bool power)
        {
            Material theirs = _front.sharedMaterial;
            Put(_scope, power ? Screens.ScopePicture(_aircraft) : null, theirs);
            Put(_target, power && theirs != null && theirs.HasProperty(EmissionMap) ? theirs.GetTexture(EmissionMap) : null, theirs);
        }

        private static void Put(Material on, Texture? picture, Material? like)
        {
            Texture now = picture != null ? picture : Texture2D.blackTexture;
            if (on.GetTexture(EmissionMap) != now)
                on.SetTexture(EmissionMap, now);
            if (like != null && like.HasProperty(EmissionColour) && on.GetColor(EmissionColour) != like.GetColor(EmissionColour))
                on.SetColor(EmissionColour, like.GetColor(EmissionColour));
        }

        private Material Lit(string name)
        {
            Material lit = Keep(new Material(_front.sharedMaterial) { name = "Crew screen, " + name });
            lit.SetTexture(EmissionMap, Texture2D.blackTexture);
            lit.SetTextureScale(BaseMap, Vector2.one);
            lit.SetTextureOffset(BaseMap, Vector2.zero);
            return lit;
        }

        private void Panel(string name, Face face, Material picture)
        {
            (GameObject plate, Mesh shape) = Wing.Case(_inside, _black, name, face.Corners(Plate));
            Keep(shape);
            Keep(plate);
            Vector3 At(float x, float y) => Wing.Of(face.At(x, y, Front));
            Mesh mesh = Keep(new Mesh { name = name + " picture" });
            mesh.vertices = new[] { At(0f, face.Height), At(face.Width, face.Height), At(face.Width, 0f), At(0f, 0f) };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            mesh.triangles = new[] { 0, 3, 2, 0, 2, 1 };
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            var surface = new GameObject(name + " picture") { layer = plate.layer };
            surface.transform.SetParent(plate.transform, false);
            surface.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = surface.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = picture;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            Wing.Like(renderer, _inside);
        }

        private T Keep<T>(T made) where T : Object
        {
            _made.Add(made);
            return made;
        }

        public void Dispose()
        {
            foreach (Object made in _made)
                if (made != null)
                    Object.Destroy(made);
            _made.Clear();
        }
    }
}
