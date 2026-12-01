using System.Collections.Generic;
using UnityEngine;

namespace RacingGame
{
    /// <summary>
    /// Generates the race circuit from a closed Catmull-Rom spline through the control points below,
    /// then builds the road, markings, kerbs and start/finish line as custom meshes.
    /// The sampled centre-line (Points / Tangents / Rights) is also used by the opponent cars, lap counting and minimap.
    /// </summary>
    public class TrackBuilder
    {
        /// <summary>Track control points in world coordinates (x, 0, z) — see "Project Graph" in the report.</summary>
        public static readonly Vector3[] ControlPoints =
        {
            new Vector3(   0f, 0f, -112f), // P0  start / finish straight
            new Vector3( 150f, 0f, -100f), // P1
            new Vector3( 225f, 0f,  -40f), // P2  turn 1
            new Vector3( 235f, 0f,   45f), // P3
            new Vector3( 185f, 0f,  115f), // P4  turn 2
            new Vector3(  95f, 0f,  125f), // P5
            new Vector3(  45f, 0f,   75f), // P6  chicane entry
            new Vector3( -20f, 0f,   65f), // P7  chicane apex
            new Vector3( -85f, 0f,  125f), // P8  chicane exit
            new Vector3(-175f, 0f,  115f), // P9  turn 4
            new Vector3(-225f, 0f,   35f), // P10
            new Vector3(-215f, 0f,  -60f), // P11 turn 5
            new Vector3(-150f, 0f, -100f), // P12
        };

        public const float RoadWidth = 14f;
        public const float SampleSpacing = 3f;
        public float HalfWidth => RoadWidth * 0.5f;

        public Vector3[] Points;    // centre line samples (equal spacing)
        public Vector3[] Tangents;  // driving direction at each sample
        public Vector3[] Rights;    // unit vector pointing to the right-hand side of the road
        public float[] Distance;    // distance along the track from the start line
        public int Count;
        public float Length;
        public Bounds Bounds;

        public Material RoadMaterial { get; private set; }
        public Transform Root { get; private set; }

        public Transform Build(Transform parent)
        {
            Root = new GameObject("Track").transform;
            Root.SetParent(parent, false);
            GenerateSpline();
            CreateRoad();
            CreateRoadMarkings();
            CreateKerbs();
            CreateStartFinish();
            return Root;
        }

        public int Wrap(int i) => ((i % Count) + Count) % Count;

        // ------------------------------------------------------------------ spline

        static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        void GenerateSpline()
        {
            // 1) dense sampling of the closed spline
            var dense = new List<Vector3>();
            int n = ControlPoints.Length;
            const int steps = 80;
            for (int i = 0; i < n; i++)
            {
                Vector3 p0 = ControlPoints[(i - 1 + n) % n], p1 = ControlPoints[i], p2 = ControlPoints[(i + 1) % n], p3 = ControlPoints[(i + 2) % n];
                for (int s = 0; s < steps; s++) dense.Add(CatmullRom(p0, p1, p2, p3, s / (float)steps));
            }

            float total = 0f;
            var cum = new float[dense.Count + 1];
            for (int i = 0; i < dense.Count; i++)
            {
                cum[i] = total;
                total += Vector3.Distance(dense[i], dense[(i + 1) % dense.Count]);
            }
            cum[dense.Count] = total;

            // 2) re-sample at equal arc-length spacing
            Count = Mathf.RoundToInt(total / SampleSpacing);
            float spacing = total / Count;
            Length = total;
            Points = new Vector3[Count];
            Distance = new float[Count];
            int k = 0;
            for (int i = 0; i < Count; i++)
            {
                float d = i * spacing;
                while (k < dense.Count - 1 && cum[k + 1] < d) k++;
                float segLen = cum[k + 1] - cum[k];
                float t = segLen > 0.0001f ? (d - cum[k]) / segLen : 0f;
                Points[i] = Vector3.Lerp(dense[k], dense[(k + 1) % dense.Count], t);
                Distance[i] = d;
            }

            // 3) frame vectors
            Tangents = new Vector3[Count];
            Rights = new Vector3[Count];
            Bounds = new Bounds(Points[0], Vector3.zero);
            for (int i = 0; i < Count; i++)
            {
                Tangents[i] = (Points[Wrap(i + 1)] - Points[Wrap(i - 1)]).normalized;
                Rights[i] = Vector3.Cross(Vector3.up, Tangents[i]).normalized;
                Bounds.Encapsulate(Points[i]);
            }
        }

        // ------------------------------------------------------------------ queries

        /// <summary>Nearest centre-line sample. Searches a window around 'hint' (fast) or the whole track.</summary>
        public int FindNearest(Vector3 pos, int hint = -1, int window = 30)
        {
            int best = 0;
            float bestD = float.MaxValue;
            if (hint < 0)
            {
                for (int i = 0; i < Count; i++)
                {
                    float d = FlatSqr(Points[i], pos);
                    if (d < bestD) { bestD = d; best = i; }
                }
                return best;
            }
            for (int o = -window; o <= window; o++)
            {
                int i = Wrap(hint + o);
                float d = FlatSqr(Points[i], pos);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        public float DistanceToCentre(Vector3 pos)
        {
            return Mathf.Sqrt(FlatSqr(Points[FindNearest(pos)], pos));
        }

        /// <summary>True if pos is inside the closed track loop (infield).</summary>
        public bool IsInfield(Vector3 pos)
        {
            bool inside = false;
            for (int i = 0, j = Count - 1; i < Count; j = i++)
            {
                Vector3 a = Points[i], b = Points[j];
                if ((a.z > pos.z) != (b.z > pos.z) && pos.x < (b.x - a.x) * (pos.z - a.z) / (b.z - a.z) + a.x)
                    inside = !inside;
            }
            return inside;
        }

        static float FlatSqr(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return dx * dx + dz * dz;
        }

        // ------------------------------------------------------------------ mesh helper

        /// <summary>
        /// Builds a ribbon mesh that follows the centre line between lateral offsets offA..offB (offA &lt; offB).
        /// Only segments where include(i) is true are generated.
        /// </summary>
        Mesh BuildStrip(string name, float offA, float offB, float height, System.Func<int, bool> include, float uvScaleAlong)
        {
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var tri = new List<int>();
            Vector3 up = Vector3.up * height;
            for (int i = 0; i < Count; i++)
            {
                if (!include(i)) continue;
                int j = Wrap(i + 1);
                float d0 = Distance[i], d1 = j == 0 ? Length : Distance[j];
                int s = v.Count;
                v.Add(Points[i] + Rights[i] * offA + up);
                v.Add(Points[i] + Rights[i] * offB + up);
                v.Add(Points[j] + Rights[j] * offA + up);
                v.Add(Points[j] + Rights[j] * offB + up);
                if (uvScaleAlong > 0f)
                {
                    uv.Add(new Vector2(0f, d0 / uvScaleAlong)); uv.Add(new Vector2(1f, d0 / uvScaleAlong));
                    uv.Add(new Vector2(0f, d1 / uvScaleAlong)); uv.Add(new Vector2(1f, d1 / uvScaleAlong));
                }
                else
                {
                    uv.Add(new Vector2(0f, 0f)); uv.Add(new Vector2(1f, 0f));
                    uv.Add(new Vector2(0f, 1f)); uv.Add(new Vector2(1f, 1f));
                }
                // clockwise when seen from above => faces up
                tri.Add(s); tri.Add(s + 2); tri.Add(s + 3);
                tri.Add(s); tri.Add(s + 3); tri.Add(s + 1);
            }
            var m = new Mesh { name = name };
            if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.SetTriangles(tri, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        GameObject StripObject(string name, Mesh mesh, Material mat)
        {
            var go = Shapes.MeshObject(name, mesh, mat, Root, Vector3.zero, Vector3.one);
            go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        bool IsCorner(int i)
        {
            return Vector3.Angle(Tangents[Wrap(i - 4)], Tangents[Wrap(i + 4)]) > 9f;
        }

        // ------------------------------------------------------------------ objects

        // OBJ-02  Road (asphalt race track)
        void CreateRoad()
        {
            var asphalt = Mats.Noise(256, new Color(0.17f, 0.17f, 0.18f), new Color(0.30f, 0.30f, 0.31f), 24f, 7, 0.35f);
            RoadMaterial = Mats.Textured(asphalt, Vector2.one, 0.15f);
            var mesh = BuildStrip("RoadMesh", -HalfWidth, HalfWidth, 0.03f, i => true, RoadWidth);
            StripObject("Road", mesh, RoadMaterial);
        }

        // OBJ-03  Road markings (dashed centre line + solid edge lines)
        void CreateRoadMarkings()
        {
            var paint = Mats.Lit(new Color(0.95f, 0.95f, 0.92f), 0.3f);
            StripObject("CentreLine", BuildStrip("CentreLine", -0.15f, 0.15f, 0.06f, i => i % 6 < 3, 0f), paint);
            StripObject("EdgeLineLeft", BuildStrip("EdgeLineLeft", -HalfWidth + 0.4f, -HalfWidth + 0.65f, 0.06f, i => true, 0f), paint);
            StripObject("EdgeLineRight", BuildStrip("EdgeLineRight", HalfWidth - 0.65f, HalfWidth - 0.4f, 0.06f, i => true, 0f), paint);
        }

        // OBJ-04  Kerbs (red/white rumble strips on corners)
        void CreateKerbs()
        {
            var red = Mats.Lit(new Color(0.85f, 0.1f, 0.1f), 0.3f);
            var white = Mats.Lit(new Color(0.95f, 0.95f, 0.95f), 0.3f);
            float w = 1.4f;
            StripObject("KerbRedL", BuildStrip("KerbRedL", -HalfWidth - w, -HalfWidth, 0.05f, i => IsCorner(i) && i % 2 == 0, 0f), red);
            StripObject("KerbWhiteL", BuildStrip("KerbWhiteL", -HalfWidth - w, -HalfWidth, 0.05f, i => IsCorner(i) && i % 2 == 1, 0f), white);
            StripObject("KerbRedR", BuildStrip("KerbRedR", HalfWidth, HalfWidth + w, 0.05f, i => IsCorner(i) && i % 2 == 0, 0f), red);
            StripObject("KerbWhiteR", BuildStrip("KerbWhiteR", HalfWidth, HalfWidth + w, 0.05f, i => IsCorner(i) && i % 2 == 1, 0f), white);
        }

        // OBJ-05  Start / finish line with overhead gantry
        void CreateStartFinish()
        {
            var checkerMat = Mats.Textured(Mats.Checker(14, 3), Vector2.one, 0.2f);
            StripObject("StartLine", BuildStrip("StartLine", -HalfWidth, HalfWidth, 0.07f, i => i == 0, 0f), checkerMat);

            var gantry = new GameObject("StartGantry").transform;
            gantry.SetParent(Root, false);
            gantry.position = Points[0] + Tangents[0] * 1.5f;
            gantry.rotation = Quaternion.LookRotation(Tangents[0]);

            var steel = Mats.Lit(new Color(0.75f, 0.75f, 0.78f), 0.6f, 0.8f);
            float x = HalfWidth + 1.8f;
            Shapes.Prim(PrimitiveType.Cube, gantry, new Vector3(-x, 3.75f, 0f), new Vector3(0.6f, 7.5f, 0.6f), steel, true);
            Shapes.Prim(PrimitiveType.Cube, gantry, new Vector3(x, 3.75f, 0f), new Vector3(0.6f, 7.5f, 0.6f), steel, true);
            Shapes.Prim(PrimitiveType.Cube, gantry, new Vector3(0f, 7.6f, 0f), new Vector3(2f * x + 0.6f, 0.5f, 0.6f), steel);
            var banner = Mats.Textured(Mats.Checker(16, 2), Vector2.one, 0.2f);
            Shapes.Prim(PrimitiveType.Cube, gantry, new Vector3(0f, 6.6f, 0f), new Vector3(2f * x - 1f, 1.4f, 0.15f), banner);
        }
    }
}
