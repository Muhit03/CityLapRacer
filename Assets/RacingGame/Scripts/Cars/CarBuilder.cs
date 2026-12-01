using UnityEngine;

namespace RacingGame
{
    /// <summary>Builds a complete race car (body, cabin, wheels, lights, physics) from primitives.</summary>
    public static class CarBuilder
    {
        // OBJ-14  Race car (player car and opponent cars use the same function with a different paint colour)
        public static CarController CreateCar(string name, Color paint, bool isPlayer, Transform parent)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);

            var body = new GameObject("Body").transform;
            body.SetParent(root.transform, false);

            var paintMat = Mats.Lit(paint, 0.8f, 0.35f);
            var darkMat = Mats.Lit(new Color(0.08f, 0.08f, 0.09f), 0.3f);
            var glassMat = Mats.Lit(new Color(0.06f, 0.09f, 0.13f), 0.95f, 0.2f);
            var stripeMat = Mats.Lit(new Color(0.95f, 0.95f, 0.95f), 0.7f);
            var headMat = Mats.Emissive(new Color(0.95f, 0.95f, 0.85f));
            var brakeMat = Mats.Emissive(new Color(0.55f, 0.02f, 0.02f));
            var flameMat = Mats.Unlit(new Color(0.3f, 0.65f, 1f, 0.85f));

            // chassis and body panels
            Shapes.Prim(PrimitiveType.Cube, body, new Vector3(0f, 0.62f, 0f), new Vector3(1.9f, 0.55f, 4.3f), paintMat);
            Shapes.Prim(PrimitiveType.Cube, body, new Vector3(0f, 0.95f, 1.25f), new Vector3(1.8f, 0.14f, 1.5f), paintMat, false, Quaternion.Euler(-4f, 0f, 0f));
            Shapes.Prim(PrimitiveType.Cube, body, new Vector3(0f, 1.12f, -0.35f), new Vector3(1.6f, 0.5f, 2.1f), glassMat);
            Shapes.Prim(PrimitiveType.Cube, body, new Vector3(0f, 1.39f, -0.4f), new Vector3(1.5f, 0.06f, 1.8f), paintMat);
            Shapes.Prim(PrimitiveType.Cube, body, new Vector3(0f, 0.9f, 0f), new Vector3(0.35f, 0.02f, 4.31f), stripeMat);
            Shapes.Prim(PrimitiveType.Cube, body, new Vector3(0f, 0.45f, 2.15f), new Vector3(1.95f, 0.3f, 0.25f), darkMat);
            Shapes.Prim(PrimitiveType.Cube, body, new Vector3(0f, 0.45f, -2.15f), new Vector3(1.95f, 0.3f, 0.25f), darkMat);

            // rear spoiler
            Shapes.Prim(PrimitiveType.Cube, body, new Vector3(-0.6f, 1.05f, -1.95f), new Vector3(0.1f, 0.35f, 0.15f), darkMat);
            Shapes.Prim(PrimitiveType.Cube, body, new Vector3(0.6f, 1.05f, -1.95f), new Vector3(0.1f, 0.35f, 0.15f), darkMat);
            Shapes.Prim(PrimitiveType.Cube, body, new Vector3(0f, 1.25f, -2.0f), new Vector3(1.9f, 0.08f, 0.5f), paintMat);

            // head and tail lights (emissive)
            for (int s = -1; s <= 1; s += 2)
            {
                Shapes.Prim(PrimitiveType.Cube, body, new Vector3(s * 0.62f, 0.72f, 2.16f), new Vector3(0.45f, 0.16f, 0.05f), headMat);
                Shapes.Prim(PrimitiveType.Cube, body, new Vector3(s * 0.62f, 0.74f, -2.16f), new Vector3(0.45f, 0.14f, 0.05f), brakeMat);
            }

            // nitro exhaust flames (hidden until boost)
            var flames = new GameObject[2];
            for (int s = 0; s < 2; s++)
                flames[s] = Shapes.Prim(PrimitiveType.Cube, body, new Vector3(s == 0 ? -0.45f : 0.45f, 0.45f, -2.6f), new Vector3(0.18f, 0.18f, 0.7f), flameMat, false, null, "NitroFlame");

            // wheels
            var pivots = new Transform[4];
            var spinners = new Transform[4];
            Vector3[] wheelPos =
            {
                new Vector3(-0.98f, 0.38f, 1.35f), new Vector3(0.98f, 0.38f, 1.35f),
                new Vector3(-0.98f, 0.38f, -1.35f), new Vector3(0.98f, 0.38f, -1.35f),
            };
            for (int i = 0; i < 4; i++)
                CreateWheel(root.transform, wheelPos[i], out pivots[i], out spinners[i]);

            // real headlight beams (spot lights), enabled at night / in rain
            var beams = new Light[2];
            for (int s = 0; s < 2; s++)
            {
                var lg = new GameObject("Headlight");
                lg.transform.SetParent(root.transform, false);
                lg.transform.localPosition = new Vector3(s == 0 ? -0.6f : 0.6f, 0.8f, 2.3f);
                lg.transform.localRotation = Quaternion.Euler(7f, 0f, 0f);
                var l = lg.AddComponent<Light>();
                l.type = LightType.Spot;
                l.range = isPlayer ? 60f : 40f;
                l.spotAngle = 60f;
                l.intensity = isPlayer ? 4f : 2.5f;
                l.color = new Color(1f, 0.96f, 0.85f);
                l.shadows = LightShadows.None;
                l.enabled = false;
                beams[s] = l;
            }

            // physics: one box collider on the root, kept above the ground (planar driving)
            var col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0.85f, 0f);
            col.size = new Vector3(1.95f, 1.1f, 4.4f);

            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 1200f;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            rb.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;

            var car = root.AddComponent<CarController>();
            car.Setup(name, paint, isPlayer, body, pivots, spinners, beams, headMat, brakeMat, flames);
            return car;
        }

        // OBJ-15  Wheel (tyre, rim and spokes; pivot for steering, spinner for rolling)
        static void CreateWheel(Transform carRoot, Vector3 localPos, out Transform pivot, out Transform spinner)
        {
            var tyreMat = Mats.Lit(new Color(0.06f, 0.06f, 0.06f), 0.2f);
            var rimMat = Mats.Lit(new Color(0.75f, 0.75f, 0.78f), 0.8f, 0.9f);

            pivot = new GameObject("WheelPivot").transform;
            pivot.SetParent(carRoot, false);
            pivot.localPosition = localPos;

            spinner = new GameObject("WheelSpinner").transform;
            spinner.SetParent(pivot, false);

            var axis = Quaternion.Euler(0f, 0f, 90f);
            Shapes.Prim(PrimitiveType.Cylinder, spinner, Vector3.zero, new Vector3(0.76f, 0.16f, 0.76f), tyreMat, false, axis, "Tyre");
            Shapes.Prim(PrimitiveType.Cylinder, spinner, Vector3.zero, new Vector3(0.5f, 0.17f, 0.5f), rimMat, false, axis, "Rim");
            Shapes.Prim(PrimitiveType.Cube, spinner, Vector3.zero, new Vector3(0.36f, 0.5f, 0.08f), tyreMat, false, null, "Spoke");
            Shapes.Prim(PrimitiveType.Cube, spinner, Vector3.zero, new Vector3(0.36f, 0.08f, 0.5f), tyreMat, false, null, "Spoke");
        }
    }
}
