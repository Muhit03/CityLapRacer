using System.Collections.Generic;
using UnityEngine;

namespace RacingGame
{
    /// <summary>
    /// Builds all scenery around the track: grassland, trees, houses, buildings, street lights,
    /// lake + bridge, grandstand and a mountain range. Every object type has its own creation function
    /// tagged with its Object ID.
    /// </summary>
    public class EnvironmentBuilder
    {
        readonly TrackBuilder track;
        readonly System.Random rng = new System.Random(2026);
        readonly List<Vector4> occupied = new List<Vector4>(); // x, z, radius
        Transform root, staticRoot;

        public readonly List<Light> StreetLights = new List<Light>();
        public Material WaterMaterial { get; private set; }

        public static readonly Vector3 LakeCentre = new Vector3(0f, 0f, -12f);
        public const float LakeRadiusX = 48f, LakeRadiusZ = 30f;

        // shared materials
        Material trunkMat, leafMat, leafMat2, pineMat, doorMat, poleMat, woodMat, rockMat, snowMat, concreteMat, sandMat, seatMat;
        Material houseWindowMat, lampMat;
        Material[] wallMats, roofMats;

        public EnvironmentBuilder(TrackBuilder track) { this.track = track; }

        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        public void Build(Transform parent)
        {
            root = new GameObject("Environment").transform;
            root.SetParent(parent, false);
            staticRoot = new GameObject("StaticScenery").transform;
            staticRoot.SetParent(root, false);

            CreateMaterials();
            CreateGround();
            CreateLake(LakeCentre);
            CreateBridge(LakeCentre);
            CreateGrandstand();
            PlaceStreetLights();
            PopulateRoadside();
            ScatterForest();
            CreateMountainRange();

            // Combine static meshes into large batches for performance
            StaticBatchingUtility.Combine(staticRoot.gameObject);
        }

        void CreateMaterials()
        {
            trunkMat = Mats.Lit(new Color(0.36f, 0.24f, 0.14f));
            leafMat = Mats.Lit(new Color(0.20f, 0.50f, 0.18f));
            leafMat2 = Mats.Lit(new Color(0.33f, 0.58f, 0.20f));
            pineMat = Mats.Lit(new Color(0.10f, 0.36f, 0.20f));
            doorMat = Mats.Lit(new Color(0.35f, 0.20f, 0.10f));
            poleMat = Mats.Lit(new Color(0.25f, 0.26f, 0.28f), 0.5f, 0.6f);
            woodMat = Mats.Lit(new Color(0.55f, 0.38f, 0.22f));
            rockMat = Mats.Lit(new Color(0.42f, 0.40f, 0.40f));
            snowMat = Mats.Lit(new Color(0.95f, 0.96f, 1f), 0.4f);
            concreteMat = Mats.Lit(new Color(0.55f, 0.55f, 0.55f));
            sandMat = Mats.Lit(new Color(0.78f, 0.70f, 0.50f));
            seatMat = Mats.Lit(new Color(0.15f, 0.35f, 0.75f));

            wallMats = new[]
            {
                Mats.Lit(new Color(0.93f, 0.88f, 0.76f)), Mats.Lit(new Color(0.85f, 0.65f, 0.55f)),
                Mats.Lit(new Color(0.75f, 0.82f, 0.88f)), Mats.Lit(new Color(0.95f, 0.95f, 0.95f)),
            };
            roofMats = new[]
            {
                Mats.Lit(new Color(0.62f, 0.18f, 0.12f)), Mats.Lit(new Color(0.25f, 0.27f, 0.32f)), Mats.Lit(new Color(0.45f, 0.28f, 0.15f)),
            };

            houseWindowMat = Mats.Emissive(new Color(0.25f, 0.32f, 0.4f));
            Mats.RegisterNightGlow(houseWindowMat, new Color(1f, 0.75f, 0.4f) * 1.6f);
            lampMat = Mats.Emissive(new Color(0.9f, 0.9f, 0.85f));
            Mats.RegisterNightGlow(lampMat, new Color(1f, 0.85f, 0.6f) * 3f);
        }

        // ------------------------------------------------------------------ placement helpers

        bool IsFree(Vector3 p, float radius, float roadClearance)
        {
            if (track.DistanceToCentre(p) < track.HalfWidth + roadClearance + radius) return false;
            if (InLake(p, radius + 4f)) return false;
            for (int i = 0; i < occupied.Count; i++)
            {
                Vector4 o = occupied[i];
                float dx = o.x - p.x, dz = o.y - p.z, r = o.z + radius;
                if (dx * dx + dz * dz < r * r) return false;
            }
            return true;
        }

        void Occupy(Vector3 p, float radius) => occupied.Add(new Vector4(p.x, p.z, radius, 0f));

        static bool InLake(Vector3 p, float margin)
        {
            float dx = (p.x - LakeCentre.x) / (LakeRadiusX + margin);
            float dz = (p.z - LakeCentre.z) / (LakeRadiusZ + margin);
            return dx * dx + dz * dz < 1f;
        }

        Quaternion FaceRoad(Vector3 p)
        {
            Vector3 c = track.Points[track.FindNearest(p)];
            Vector3 d = c - p; d.y = 0f;
            return d.sqrMagnitude > 0.01f ? Quaternion.LookRotation(d.normalized) : Quaternion.identity;
        }

        Transform NewObject(string name, Vector3 pos, Quaternion rot)
        {
            var t = new GameObject(name).transform;
            t.SetParent(staticRoot, false);
            t.SetPositionAndRotation(pos, rot);
            return t;
        }

        // ------------------------------------------------------------------ population

        void PopulateRoadside()
        {
            for (int i = 0; i < track.Count; i += 4)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 dir = track.Rights[i] * side;
                    Vector3 basePos = track.Points[i];
                    bool infield = track.IsInfield(basePos + dir * 25f);

                    // near band: trees and houses close to the road
                    Vector3 near = basePos + dir * (track.HalfWidth + R(9f, 15f)) + track.Tangents[i] * R(-3f, 3f);
                    double roll = rng.NextDouble();
                    if (!infield && roll < 0.30) TryHouse(near);
                    else if (roll < (infield ? 0.75 : 0.80)) TryTree(near);

                    // far band (outside only): city buildings
                    if (!infield && rng.NextDouble() < 0.55)
                    {
                        Vector3 far = basePos + dir * (track.HalfWidth + R(32f, 60f)) + track.Tangents[i] * R(-6f, 6f);
                        TryBuilding(far);
                    }
                }
            }
        }

        void ScatterForest()
        {
            Bounds b = track.Bounds;
            // infield trees
            for (int i = 0; i < 260; i++)
            {
                var p = new Vector3(R(b.min.x, b.max.x), 0f, R(b.min.z, b.max.z));
                if (track.IsInfield(p)) TryTree(p);
            }
            // outer forest ring beyond the buildings
            for (int i = 0; i < 700; i++)
            {
                var p = new Vector3(R(-480f, 480f), 0f, R(-380f, 380f));
                if (track.IsInfield(p) || track.DistanceToCentre(p) < 75f) continue;
                TryTree(p);
            }
        }

        void TryTree(Vector3 p)
        {
            float s = R(0.8f, 1.35f);
            if (!IsFree(p, 2.5f * s, 3f)) return;
            Occupy(p, 2.5f * s);
            if (rng.NextDouble() < 0.5) CreatePineTree(p, s);
            else CreateRoundTree(p, s);
        }

        void TryHouse(Vector3 p)
        {
            if (!IsFree(p, 7f, 4f)) return;
            Occupy(p, 7f);
            CreateHouse(p, FaceRoad(p), wallMats[rng.Next(wallMats.Length)], roofMats[rng.Next(roofMats.Length)]);
        }

        void TryBuilding(Vector3 p)
        {
            float w = R(12f, 20f), d = R(12f, 20f), h = R(18f, 55f);
            float r = Mathf.Max(w, d) * 0.75f;
            if (!IsFree(p, r, 10f)) return;
            Occupy(p, r);
            CreateBuilding(p, FaceRoad(p), w, d, h);
        }

        // ------------------------------------------------------------------ objects

        // OBJ-01  Ground / grassland
        void CreateGround()
        {
            var grass = Mats.Noise(256, new Color(0.22f, 0.42f, 0.16f), new Color(0.36f, 0.56f, 0.22f), 12f, 3, 0.2f);
            var mat = Mats.Textured(grass, new Vector2(250f, 250f), 0.05f);
            var g = Shapes.Prim(PrimitiveType.Plane, staticRoot, Vector3.zero, new Vector3(250f, 1f, 250f), mat, false, null, "Ground");
            g.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // OBJ-06  Pine tree (trunk + three stacked cones)
        void CreatePineTree(Vector3 pos, float s)
        {
            var t = NewObject("PineTree", pos, Quaternion.Euler(0f, R(0f, 360f), 0f));
            t.localScale = Vector3.one * s;
            Shapes.Prim(PrimitiveType.Cylinder, t, new Vector3(0f, 1.2f, 0f), new Vector3(0.5f, 1.2f, 0.5f), trunkMat, true);
            Shapes.MeshObject("Cone1", Shapes.Cone, pineMat, t, new Vector3(0f, 1.6f, 0f), new Vector3(2.6f, 3.4f, 2.6f));
            Shapes.MeshObject("Cone2", Shapes.Cone, pineMat, t, new Vector3(0f, 3.3f, 0f), new Vector3(2.1f, 3.0f, 2.1f));
            Shapes.MeshObject("Cone3", Shapes.Cone, pineMat, t, new Vector3(0f, 4.9f, 0f), new Vector3(1.5f, 2.6f, 1.5f));
        }

        // OBJ-07  Round (broadleaf) tree
        void CreateRoundTree(Vector3 pos, float s)
        {
            var t = NewObject("RoundTree", pos, Quaternion.Euler(0f, R(0f, 360f), 0f));
            t.localScale = Vector3.one * s;
            var leaves = rng.NextDouble() < 0.5 ? leafMat : leafMat2;
            Shapes.Prim(PrimitiveType.Cylinder, t, new Vector3(0f, 1.5f, 0f), new Vector3(0.6f, 1.5f, 0.6f), trunkMat, true);
            Shapes.Prim(PrimitiveType.Sphere, t, new Vector3(0f, 4.4f, 0f), new Vector3(4.2f, 3.8f, 4.2f), leaves);
            Shapes.Prim(PrimitiveType.Sphere, t, new Vector3(0.9f, 5.4f, 0.4f), new Vector3(2.8f, 2.6f, 2.8f), leaves);
        }

        // OBJ-08  House (walls, prism roof, door, glowing windows, chimney)
        void CreateHouse(Vector3 pos, Quaternion rot, Material wall, Material roof)
        {
            var t = NewObject("House", pos, rot);
            Shapes.Prim(PrimitiveType.Cube, t, new Vector3(0f, 2.25f, 0f), new Vector3(8f, 4.5f, 7f), wall, true);
            Shapes.MeshObject("Roof", Shapes.Prism, roof, t, new Vector3(0f, 4.5f, 0f), new Vector3(8.8f, 3f, 7.8f), Quaternion.Euler(0f, 90f, 0f));
            Shapes.Prim(PrimitiveType.Cube, t, new Vector3(0f, 1.2f, 3.51f), new Vector3(1.4f, 2.4f, 0.12f), doorMat);
            Shapes.Prim(PrimitiveType.Cube, t, new Vector3(-2.5f, 2.6f, 3.51f), new Vector3(1.4f, 1.2f, 0.12f), houseWindowMat);
            Shapes.Prim(PrimitiveType.Cube, t, new Vector3(2.5f, 2.6f, 3.51f), new Vector3(1.4f, 1.2f, 0.12f), houseWindowMat);
            Shapes.Prim(PrimitiveType.Cube, t, new Vector3(-2.5f, 2.6f, -3.51f), new Vector3(1.4f, 1.2f, 0.12f), houseWindowMat);
            Shapes.Prim(PrimitiveType.Cube, t, new Vector3(2.2f, 6.2f, -1.5f), new Vector3(0.8f, 2f, 0.8f), concreteMat);
        }

        // OBJ-09  Building (multi-storey tower with window facade that lights up at night)
        void CreateBuilding(Vector3 pos, Quaternion rot, float w, float d, float h)
        {
            var t = NewObject("Building", pos, rot);
            var facade = Mats.Windows(rng.Next(), out Texture2D emission);
            Color tint = Color.Lerp(new Color(0.65f, 0.7f, 0.78f), new Color(0.9f, 0.85f, 0.75f), (float)rng.NextDouble());
            var mat = Mats.Emissive(tint, emission);
            mat.mainTexture = facade;
            int bays = Mathf.Max(4, Mathf.RoundToInt(w / 3.5f)), floors = Mathf.Max(4, Mathf.RoundToInt(h / 3.5f));
            mat.mainTextureScale = new Vector2(bays / 4f, floors / 4f);   // texture holds a 4x4 block of windows
            Mats.SetSmoothness(mat, 0.35f);
            Mats.RegisterNightGlow(mat, Color.white * 1.3f);

            Shapes.Prim(PrimitiveType.Cube, t, new Vector3(0f, h * 0.5f, 0f), new Vector3(w, h, d), mat, true);
            Shapes.Prim(PrimitiveType.Cube, t, new Vector3(0f, h + 0.3f, 0f), new Vector3(w + 0.6f, 0.6f, d + 0.6f), concreteMat);
            Shapes.Prim(PrimitiveType.Cube, t, new Vector3(w * 0.2f, h + 1.4f, -d * 0.15f), new Vector3(3f, 1.8f, 2.5f), concreteMat);
            if (h > 35f)
                Shapes.Prim(PrimitiveType.Cylinder, t, new Vector3(-w * 0.25f, h + 4f, d * 0.2f), new Vector3(0.2f, 3.5f, 0.2f), poleMat);
        }

        // OBJ-10  Street light (pole, arm, lamp head and a real point light)
        Light CreateStreetLight(Vector3 pos, Quaternion rot)
        {
            var t = NewObject("StreetLight", pos, rot);
            Shapes.Prim(PrimitiveType.Cylinder, t, new Vector3(0f, 3.5f, 0f), new Vector3(0.25f, 3.5f, 0.25f), poleMat, true);
            Shapes.Prim(PrimitiveType.Cube, t, new Vector3(0f, 6.95f, 1.2f), new Vector3(0.15f, 0.15f, 2.4f), poleMat);
            Shapes.Prim(PrimitiveType.Cube, t, new Vector3(0f, 6.8f, 2.3f), new Vector3(0.6f, 0.2f, 0.9f), lampMat);

            var lightGo = new GameObject("Lamp");
            lightGo.transform.SetParent(t, false);
            lightGo.transform.localPosition = new Vector3(0f, 6.3f, 2.6f);
            var l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = 28f;
            l.intensity = 0f;
            l.color = new Color(1f, 0.83f, 0.58f);
            l.shadows = LightShadows.None;
            l.enabled = false;
            return l;
        }

        void PlaceStreetLights()
        {
            for (int i = 6; i < track.Count; i += 14)
            {
                // put the lamp on the outside of the loop, facing the road
                int side = track.IsInfield(track.Points[i] + track.Rights[i] * 20f) ? -1 : 1;
                Vector3 p = track.Points[i] + track.Rights[i] * side * (track.HalfWidth + 2.4f);
                if (InLake(p, 2f)) continue;
                Occupy(p, 1.5f);
                StreetLights.Add(CreateStreetLight(p, Quaternion.LookRotation(-track.Rights[i] * side)));
            }
        }

        // OBJ-11  Lake (water surface with sandy shore)
        void CreateLake(Vector3 centre)
        {
            var water = Mats.Noise(128, new Color(0.08f, 0.28f, 0.45f), new Color(0.18f, 0.45f, 0.62f), 6f, 11, 0.05f);
            WaterMaterial = Mats.Textured(water, new Vector2(6f, 4f), 0.92f);
            var shore = Shapes.Prim(PrimitiveType.Cylinder, staticRoot, centre + new Vector3(0f, 0.02f, 0f),
                new Vector3(LakeRadiusX * 2f + 8f, 0.02f, LakeRadiusZ * 2f + 8f), sandMat, false, null, "LakeShore");
            shore.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // the water is NOT static, because its texture is animated (ANI-19)
            var lake = Shapes.Prim(PrimitiveType.Cylinder, root, centre + new Vector3(0f, 0.04f, 0f),
                new Vector3(LakeRadiusX * 2f, 0.02f, LakeRadiusZ * 2f), WaterMaterial, false, null, "Lake");
            lake.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lake.AddComponent<WaterAnimator>().Init(WaterMaterial);
        }

        // OBJ-12  Wooden foot bridge across the lake
        void CreateBridge(Vector3 lakeCentre)
        {
            float len = LakeRadiusZ * 2f + 14f;
            var t = NewObject("Bridge", lakeCentre + new Vector3(8f, 0f, 0f), Quaternion.identity);
            Shapes.Prim(PrimitiveType.Cube, t, new Vector3(0f, 1.6f, 0f), new Vector3(4f, 0.3f, len), woodMat, true);
            for (int s = -1; s <= 1; s += 2)
            {
                Shapes.Prim(PrimitiveType.Cube, t, new Vector3(s * 1.9f, 2.6f, 0f), new Vector3(0.12f, 0.12f, len), woodMat);
                for (float z = -len * 0.5f; z <= len * 0.5f + 0.1f; z += 4f)
                    Shapes.Prim(PrimitiveType.Cube, t, new Vector3(s * 1.9f, 2.15f, z), new Vector3(0.15f, 1f, 0.15f), woodMat);
            }
            for (float z = -len * 0.5f + 6f; z < len * 0.5f - 4f; z += 10f)
                for (int s = -1; s <= 1; s += 2)
                    Shapes.Prim(PrimitiveType.Cylinder, t, new Vector3(s * 1.5f, 0.75f, z), new Vector3(0.4f, 0.8f, 0.4f), rockMat);
            // ramps at both ends
            Shapes.Prim(PrimitiveType.Cube, t, new Vector3(0f, 0.8f, len * 0.5f + 2.6f), new Vector3(4f, 0.3f, 5.6f), woodMat, false, Quaternion.Euler(16f, 0f, 0f));
            Shapes.Prim(PrimitiveType.Cube, t, new Vector3(0f, 0.8f, -len * 0.5f - 2.6f), new Vector3(4f, 0.3f, 5.6f), woodMat, false, Quaternion.Euler(-16f, 0f, 0f));
            Occupy(t.position + new Vector3(0f, 0f, len * 0.5f + 4f), 4f);
            Occupy(t.position - new Vector3(0f, 0f, len * 0.5f + 4f), 4f);
        }

        // OBJ-18  Grandstand beside the start / finish straight
        void CreateGrandstand()
        {
            int i0 = 0;
            // the grandstand sits on the outside of the main straight, facing the road
            int side = track.IsInfield(track.Points[i0] + track.Rights[i0] * 20f) ? -1 : 1;
            Vector3 dir = track.Rights[i0] * side;
            Vector3 pos = track.Points[i0] + dir * (track.HalfWidth + 10f) - track.Tangents[i0] * 18f;
            var t = NewObject("Grandstand", pos, Quaternion.LookRotation(-dir));
            const float width = 50f;
            for (int k = 0; k < 6; k++)
            {
                Shapes.Prim(PrimitiveType.Cube, t, new Vector3(0f, 0.5f + k * 0.9f, -k * 1.6f), new Vector3(width, 1f + k * 1.8f, 1.6f), concreteMat, k == 0);
                Shapes.Prim(PrimitiveType.Cube, t, new Vector3(0f, 1.1f + k * 1.8f, -k * 1.6f + 0.3f), new Vector3(width - 1f, 0.25f, 0.6f), seatMat);
            }
            Shapes.Prim(PrimitiveType.Cube, t, new Vector3(0f, 0.5f + 6 * 0.9f, -6 * 1.6f), new Vector3(width, 1f + 6 * 1.8f, 1.6f), concreteMat, true);
            for (int c = -2; c <= 2; c++)
                Shapes.Prim(PrimitiveType.Cylinder, t, new Vector3(c * 12f, 7f, -10f), new Vector3(0.4f, 7f, 0.4f), poleMat);
            Shapes.Prim(PrimitiveType.Cube, t, new Vector3(0f, 14f, -5f), new Vector3(width + 2f, 0.4f, 13f), roofMats[1], false, Quaternion.Euler(-8f, 0f, 0f));
            for (int k = -2; k <= 2; k++) Occupy(pos + track.Tangents[i0] * (k * 11f) - dir * 6f, 9f);
        }

        // OBJ-13  Mountain (low-poly cone with snow cap) — placed as a ring on the horizon
        void CreateMountain(Vector3 pos, float radius, float height)
        {
            var t = NewObject("Mountain", pos, Quaternion.Euler(0f, R(0f, 360f), 0f));
            Shapes.MeshObject("Rock", Shapes.Cone, rockMat, t, Vector3.zero, new Vector3(radius, height, radius));
            Shapes.MeshObject("Snow", Shapes.Cone, snowMat, t, new Vector3(0f, height * 0.68f, 0f), new Vector3(radius * 0.33f, height * 0.33f, radius * 0.33f));
        }

        void CreateMountainRange()
        {
            const int count = 18;
            for (int i = 0; i < count; i++)
            {
                float a = (i + R(-0.3f, 0.3f)) * Mathf.PI * 2f / count;
                float dist = R(620f, 760f);
                CreateMountain(new Vector3(Mathf.Cos(a) * dist, 0f, Mathf.Sin(a) * dist), R(110f, 170f), R(90f, 190f));
            }
        }
    }

    /// <summary>Scrolls the water texture to create a gentle ripple animation.</summary>
    public class WaterAnimator : MonoBehaviour
    {
        Material mat;
        public void Init(Material m) { mat = m; }

        void Update() { AnimateWater(); }

        // ANI-19  Water ripple animation (texture offset scrolling)
        void AnimateWater()
        {
            if (mat == null) return;
            float t = Time.time;
            mat.mainTextureOffset = new Vector2(t * 0.012f, Mathf.Sin(t * 0.4f) * 0.03f);
        }
    }
}
