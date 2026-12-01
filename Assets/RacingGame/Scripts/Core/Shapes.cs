using System.Collections.Generic;
using UnityEngine;

namespace RacingGame
{
    /// <summary>
    /// Low-level geometry helpers: primitive placement and custom procedural meshes
    /// (cone, triangular prism) built vertex-by-vertex.
    /// </summary>
    public static class Shapes
    {
        static Mesh cone, prism;

        /// <summary>Creates a Unity primitive, parents it, transforms it and applies a material.</summary>
        public static GameObject Prim(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localScale,
                                      Material mat, bool keepCollider = false, Quaternion? localRot = null, string name = null)
        {
            var go = GameObject.CreatePrimitive(type);
            if (name != null) go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot ?? Quaternion.identity;
            go.transform.localScale = localScale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            if (!keepCollider)
            {
                var col = go.GetComponent<Collider>();
                if (col != null) Object.DestroyImmediate(col);
            }
            return go;
        }

        /// <summary>Creates a GameObject that renders a custom mesh.</summary>
        public static GameObject MeshObject(string name, Mesh mesh, Material mat, Transform parent,
                                            Vector3 localPos, Vector3 localScale, Quaternion? localRot = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot ?? Quaternion.identity;
            go.transform.localScale = localScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        /// <summary>Unit cone: base radius 1 on y = 0, apex at y = 1. Flat shaded (low-poly look).</summary>
        public static Mesh Cone
        {
            get
            {
                if (cone != null) return cone;
                const int seg = 10;
                var b = new MeshBuilder(new Vector3(0f, 0.3f, 0f));
                Vector3 apex = Vector3.up;
                for (int i = 0; i < seg; i++)
                {
                    float a0 = i * Mathf.PI * 2f / seg, a1 = (i + 1) * Mathf.PI * 2f / seg;
                    var p0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                    var p1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                    b.Tri(apex, p0, p1);
                    b.Tri(Vector3.zero, p1, p0, Vector3.down);
                }
                cone = b.ToMesh("Cone");
                return cone;
            }
        }

        /// <summary>Unit triangular prism (house roof): base x in [-0.5,0.5], y in [0,1], z in [-0.5,0.5].</summary>
        public static Mesh Prism
        {
            get
            {
                if (prism != null) return prism;
                var b = new MeshBuilder(new Vector3(0f, 0.35f, 0f));
                Vector3 lf = new Vector3(-0.5f, 0f, 0.5f), rf = new Vector3(0.5f, 0f, 0.5f), tf = new Vector3(0f, 1f, 0.5f);
                Vector3 lb = new Vector3(-0.5f, 0f, -0.5f), rb = new Vector3(0.5f, 0f, -0.5f), tb = new Vector3(0f, 1f, -0.5f);
                b.Tri(lf, rf, tf);              // front gable
                b.Tri(lb, rb, tb);              // back gable
                b.Quad(lf, tf, tb, lb);         // left slope
                b.Quad(rf, tf, tb, rb);         // right slope
                b.Quad(lf, rf, rb, lb, Vector3.down);
                prism = b.ToMesh("Prism");
                return prism;
            }
        }
    }

    /// <summary>
    /// Builds flat-shaded meshes. Each triangle is automatically wound so that its face normal
    /// points away from a reference centre (or along an explicit direction), which avoids
    /// back-face culling mistakes.
    /// </summary>
    public class MeshBuilder
    {
        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int> tris = new List<int>();
        readonly Vector3 centre;

        public MeshBuilder(Vector3 centre) { this.centre = centre; }

        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3? outward = null)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            Vector3 dir = outward ?? ((a + b + c) / 3f - centre);
            if (Vector3.Dot(n, dir) < 0f) { var t = b; b = c; c = t; }
            int s = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(1f, 0f)); uvs.Add(new Vector2(0.5f, 1f));
            tris.Add(s); tris.Add(s + 1); tris.Add(s + 2);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3? outward = null)
        {
            Tri(a, b, c, outward);
            Tri(a, c, d, outward);
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name };
            m.SetVertices(verts);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
