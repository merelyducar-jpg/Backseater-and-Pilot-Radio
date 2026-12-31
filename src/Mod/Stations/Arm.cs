using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CrewStations
{
    /// <summary>
    /// The arm that the screens beside a seat hang on: the art team's shape, in materials of its own that start as copies of the
    /// cockpit's plain black one. It hangs on the cockpit part itself, so it moves and breaks off with it. It has no pictures, and
    /// nothing of the game's changes for it.
    /// </summary>
    internal sealed class Arm : IDisposable
    {
        private static readonly int Colour = Shader.PropertyToID("_BaseColor"), Metal = Shader.PropertyToID("_Metallic"), Smooth = Shader.PropertyToID("_Smoothness");

        private readonly List<Object> _made = new List<Object>();

        /// <param name="moved">How far from where it was drawn.</param>
        public Arm(Renderer inside, string name, Spot moved = default)
        {
            ArmShape shape = ArmShape.Load(name);
            try
            {
                var mesh = Keep(new Mesh { name = "CrewStations arm", vertices = Array.ConvertAll(shape.Points, point => Wing.Of(point + moved)), normals = Array.ConvertAll(shape.Ways, Wing.Of), subMeshCount = shape.Parts.Count });
                var looks = new Material[shape.Parts.Count];
                for (int i = 0; i < looks.Length; i++)
                {
                    ArmPart part = shape.Parts[i];
                    mesh.SetTriangles(part.Corners, i);
                    Material look = looks[i] = Keep(new Material(inside.sharedMaterials[0]) { name = "CrewStations arm " + part.Name });
                    if (look.HasProperty(Colour))
                        look.SetColor(Colour, new Color(part.Red, part.Green, part.Blue).gamma);
                    if (look.HasProperty(Metal))
                        look.SetFloat(Metal, part.Metal);
                    if (look.HasProperty(Smooth))
                        look.SetFloat(Smooth, part.Smooth);
                }
                mesh.RecalculateBounds();
                GameObject arm = Keep(new GameObject("CrewStations arm") { layer = inside.gameObject.layer });
                arm.transform.SetParent(inside.transform, false);
                arm.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = arm.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = looks;
                renderer.shadowCastingMode = inside.shadowCastingMode;
                Wing.Like(renderer, inside);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            foreach (Object made in _made)
                if (made != null)
                    Object.Destroy(made);
            _made.Clear();
        }

        private T Keep<T>(T made) where T : Object
        {
            _made.Add(made);
            return made;
        }
    }
}
