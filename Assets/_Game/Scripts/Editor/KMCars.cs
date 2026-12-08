using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace KurdiMart.EditorTools
{
    /// <summary>
    /// Generated cars (no brands): a smooth lofted body (slices along the length, each a rounded
    /// cross-section that narrows above the window line), tinted glass, black trim, alloy wheels with
    /// tires, lights and plates. Five body types; the paint is a separate material slot so the city
    /// can give every parked car its own color.
    /// </summary>
    static class KMCars
    {
        const string k_Meshes = "Assets/_Game/Art/Realistic/Vehicles";
        const string k_Prefabs = "Assets/_Game/Prefabs/Props/Cars";

        public enum Body { Sedan, Hatchback, Suv, Pickup, Taxi }

        // Common car colors in the region (white and silver most of all).
        static readonly string[] s_Paints =
        {
            "#F1F1EC", "#F1F1EC", "#A7ABB0", "#A7ABB0", "#17191C", "#5A5F66", "#C9B898", "#1E2C46", "#5C1B23", "#2F3C33",
        };

        static readonly Dictionary<Body, GameObject> s_Prefabs = new Dictionary<Body, GameObject>();
        static readonly Dictionary<int, Material> s_PaintMaterials = new Dictionary<int, Material>();

        public static int PaintCount => s_Paints.Length;

        public static void Reset()
        {
            s_Prefabs.Clear();
            s_PaintMaterials.Clear();
        }

        /// <summary>Places a car with the given body and paint; returns its root.</summary>
        public static GameObject Place(Transform parent, Vector3 localPosition, float yaw, Body body, int paint)
        {
            var prefab = Prefab(body);
            var car = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            car.transform.SetLocalPositionAndRotation(localPosition, Quaternion.Euler(0f, yaw, 0f));
            if (body != Body.Taxi)
            {
                var renderer = car.transform.Find("Body").GetComponent<MeshRenderer>();
                var slots = renderer.sharedMaterials;
                slots[0] = Paint(paint);
                renderer.sharedMaterials = slots;
            }
            return car;
        }

        /// <summary>A body type that fits a random number: mostly sedans, then SUVs, hatchbacks, taxis, pickups.</summary>
        public static Body PickBody(int roll)
        {
            var r = Mathf.Abs(roll) % 20;
            if (r < 7) return Body.Sedan;
            if (r < 11) return Body.Suv;
            if (r < 14) return Body.Hatchback;
            if (r < 17) return Body.Taxi;
            return Body.Pickup;
        }

        static GameObject Prefab(Body body)
        {
            if (s_Prefabs.TryGetValue(body, out var prefab) && prefab != null)
                return prefab;
            prefab = Build(body);
            s_Prefabs[body] = prefab;
            return prefab;
        }

        static Material Paint(int index)
        {
            index = Mathf.Abs(index) % s_Paints.Length;
            if (s_PaintMaterials.TryGetValue(index, out var material) && material != null)
                return material;
            var color = KMUtil.Hex(s_Paints[index]);
            // Light paints look chalky when metallic; darker ones get a metallic flake.
            var metallic = color.grayscale > 0.6f ? 0.08f : 0.45f;
            material = KMMaterials.Solid("car_paint_" + s_Paints[index].TrimStart('#').ToLowerInvariant(), color, 0.86f, metallic);
            s_PaintMaterials[index] = material;
            return material;
        }

        // ---------- body shapes ----------

        sealed class Spec
        {
            public float Length, Width, WheelRadius, WheelBase, Track, Belt, Bottom, Exponent;
            public Vector2[] Top;           // (z, height of the top surface)
            public float GlassRear, GlassFront; // z range of the cabin glass
            public float BPillar;
            public bool Bed;                // pickup: open load bed behind the cab
            public float BedFront;
        }

        static Spec SpecFor(Body body)
        {
            switch (body)
            {
                case Body.Hatchback:
                    return new Spec
                    {
                        Length = 4.05f, Width = 1.76f, WheelRadius = 0.31f, WheelBase = 2.55f, Track = 1.5f, Belt = 0.95f, Bottom = 0.2f, Exponent = 4f,
                        Top = new[] { V(-2.02f, 0.6f), V(-1.98f, 0.95f), V(-1.9f, 1.18f), V(-1.6f, 1.42f), V(-1.0f, 1.47f), V(0.25f, 1.47f), V(0.95f, 1.0f), V(1.55f, 0.9f), V(1.98f, 0.78f), V(2.02f, 0.55f) },
                        GlassRear = -1.85f, GlassFront = 0.92f, BPillar = -0.35f,
                    };
                case Body.Suv:
                    return new Spec
                    {
                        Length = 4.85f, Width = 1.92f, WheelRadius = 0.39f, WheelBase = 2.85f, Track = 1.64f, Belt = 1.18f, Bottom = 0.3f, Exponent = 5f,
                        Top = new[] { V(-2.42f, 0.75f), V(-2.38f, 1.2f), V(-2.3f, 1.72f), V(-2.05f, 1.78f), V(0.45f, 1.8f), V(1.2f, 1.25f), V(1.85f, 1.16f), V(2.38f, 1.05f), V(2.43f, 0.72f) },
                        GlassRear = -2.25f, GlassFront = 1.15f, BPillar = -0.25f,
                    };
                case Body.Pickup:
                    return new Spec
                    {
                        Length = 5.25f, Width = 1.86f, WheelRadius = 0.38f, WheelBase = 3.1f, Track = 1.58f, Belt = 1.12f, Bottom = 0.32f, Exponent = 5f,
                        Top = new[] { V(-2.62f, 0.7f), V(-2.58f, 1.05f), V(-0.55f, 1.08f), V(-0.45f, 1.72f), V(0.65f, 1.76f), V(1.35f, 1.2f), V(2.05f, 1.1f), V(2.58f, 1.0f), V(2.63f, 0.7f) },
                        GlassRear = -0.42f, GlassFront = 1.3f, BPillar = 0.12f, Bed = true, BedFront = -0.55f,
                    };
                default: // sedan and taxi
                    return new Spec
                    {
                        Length = 4.6f, Width = 1.8f, WheelRadius = 0.32f, WheelBase = 2.72f, Track = 1.54f, Belt = 0.97f, Bottom = 0.2f, Exponent = 4f,
                        Top = new[] { V(-2.3f, 0.62f), V(-2.26f, 0.88f), V(-2.05f, 0.99f), V(-1.4f, 1.02f), V(-0.8f, 1.41f), V(0.3f, 1.45f), V(1.0f, 1.0f), V(1.6f, 0.92f), V(2.25f, 0.8f), V(2.3f, 0.56f) },
                        GlassRear = -1.35f, GlassFront = 1.0f, BPillar = -0.2f,
                    };
            }
        }

        static Vector2 V(float z, float y) => new Vector2(z, y);

        static float TopAt(Spec spec, float z)
        {
            var points = spec.Top;
            if (z <= points[0].x)
                return points[0].y;
            for (var i = 0; i < points.Length - 1; i++)
            {
                if (z <= points[i + 1].x)
                {
                    var t = Mathf.InverseLerp(points[i].x, points[i + 1].x, z);
                    t = t * t * (3f - 2f * t);
                    return Mathf.Lerp(points[i].y, points[i + 1].y, t);
                }
            }
            return points[points.Length - 1].y;
        }

        static GameObject Build(Body body)
        {
            var spec = SpecFor(body);
            KMUtil.EnsureFolder(k_Meshes);
            KMUtil.EnsureFolder(k_Prefabs);
            var name = body.ToString().ToLowerInvariant();

            var root = new GameObject("Car_" + body);
            var bodyGo = new GameObject("Body");
            bodyGo.transform.SetParent(root.transform, false);
            var bodyMesh = SaveMesh(BodyMesh(spec), $"{k_Meshes}/car_{name}_body.asset");
            bodyGo.AddComponent<MeshFilter>().sharedMesh = bodyMesh;
            var paint = body == Body.Taxi ? KMMaterials.Solid("car_paint_taxi", KMUtil.Hex("#E9902A"), 0.84f, 0.1f) : Paint(0);
            bodyGo.AddComponent<MeshRenderer>().sharedMaterials = new[] { paint, Glass, Trim };

            var wheelMesh = SaveMesh(WheelMesh(spec.WheelRadius, 0.23f), $"{k_Meshes}/car_wheel_{Mathf.RoundToInt(spec.WheelRadius * 100)}.asset");
            var halfBase = spec.WheelBase / 2f;
            var rearOffset = (spec.Length / 2f - halfBase) * 0.15f;
            foreach (var side in new[] { -1f, 1f })
            {
                foreach (var end in new[] { -1f, 1f })
                {
                    var wheel = new GameObject(end > 0 ? "WheelFront" : "WheelRear");
                    wheel.transform.SetParent(root.transform, false);
                    wheel.transform.localPosition = new Vector3(side * spec.Track / 2f, spec.WheelRadius, end * halfBase - rearOffset);
                    wheel.transform.localRotation = Quaternion.Euler(0f, side > 0 ? 0f : 180f, 0f);
                    wheel.AddComponent<MeshFilter>().sharedMesh = wheelMesh;
                    wheel.AddComponent<MeshRenderer>().sharedMaterials = new[] { Tire, Rim };
                }
            }

            var details = new GameObject("Details");
            details.transform.SetParent(root.transform, false);
            details.AddComponent<MeshFilter>().sharedMesh = SaveMesh(DetailMesh(spec), $"{k_Meshes}/car_{name}_details.asset");
            details.AddComponent<MeshRenderer>().sharedMaterials = new[] { HeadLight, TailLight, Plate, Trim };

            if (body == Body.Taxi)
            {
                var sign = new GameObject("TaxiSign");
                sign.transform.SetParent(root.transform, false);
                sign.transform.localPosition = new Vector3(0f, TopAt(spec, -0.25f) + 0.09f, -0.25f);
                sign.AddComponent<MeshFilter>().sharedMesh = SaveMesh(Box(new Vector3(0.62f, 0.17f, 0.24f)), $"{k_Meshes}/car_taxi_sign.asset");
                sign.AddComponent<MeshRenderer>().sharedMaterial = KMMaterials.Emissive("car_taxi_sign", KMUtil.Hex("#FFF4D6"), 0.6f);
            }

            var collider = root.AddComponent<BoxCollider>();
            var height = TopAt(spec, 0f);
            collider.center = new Vector3(0f, (height + 0.15f) / 2f, 0f);
            collider.size = new Vector3(spec.Width, height - 0.15f, spec.Length);

            var renderers = root.GetComponentsInChildren<Renderer>();
            var lod = root.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(0.018f, renderers) });
            lod.RecalculateBounds();

            var prefab = KMUtil.SavePrefab(root, $"{k_Prefabs}/Car_{body}.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        // ---------- meshes ----------

        static Mesh BodyMesh(Spec spec)
        {
            const int slices = 64, ring = 40;
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var paint = new List<int>();
            var glass = new List<int>();
            var trim = new List<int>();
            var half = spec.Length / 2f;
            var wheelZ = new[] { spec.WheelBase / 2f - (half - spec.WheelBase / 2f) * 0.15f, -spec.WheelBase / 2f - (half - spec.WheelBase / 2f) * 0.15f };
            var arch = spec.WheelRadius + 0.07f;

            for (var i = 0; i <= slices; i++)
            {
                // Denser slices near the ends, where the shape bends.
                var u = i / (float)slices;
                var z = -half + (0.5f - 0.5f * Mathf.Cos(u * Mathf.PI)) * spec.Length;
                var top = TopAt(spec, z);
                var bottom = spec.Bottom;
                // Wheel arches: the body's lower edge follows a circle above each wheel.
                foreach (var wz in wheelZ)
                {
                    var dz = z - wz;
                    if (Mathf.Abs(dz) < arch)
                        bottom = Mathf.Max(bottom, spec.WheelRadius + Mathf.Sqrt(arch * arch - dz * dz) * 0.92f);
                }
                // Ends: rounded in plan view.
                var endT = Mathf.Clamp01((half - Mathf.Abs(z)) / 0.25f);
                var halfWidth = spec.Width / 2f * Mathf.Lerp(0.9f, 1f, Mathf.Sqrt(endT));
                var lowerEnd = Mathf.Lerp(0.07f, 0f, endT);
                bottom += lowerEnd;
                var cy = (top + bottom) / 2f;
                var hh = Mathf.Max(0.02f, (top - bottom) / 2f);
                for (var k = 0; k <= ring; k++)
                {
                    // Start at the bottom so the seam is underneath.
                    var angle = -Mathf.PI / 2f + k / (float)ring * Mathf.PI * 2f;
                    var c = Mathf.Cos(angle);
                    var s = Mathf.Sin(angle);
                    var e = 2f / spec.Exponent;
                    var x = halfWidth * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), e);
                    var y = cy + hh * Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), e);
                    // Cabin narrows above the window line (tumblehome).
                    if (y > spec.Belt && top > spec.Belt + 0.15f)
                        x *= Mathf.Lerp(1f, 0.8f, Mathf.Clamp01((y - spec.Belt) / (top - spec.Belt)));
                    vertices.Add(new Vector3(x, y, z));
                    uvs.Add(new Vector2(k / (float)ring, u));
                }
            }

            var row = ring + 1;
            for (var i = 0; i < slices; i++)
            {
                for (var k = 0; k < ring; k++)
                {
                    int a = i * row + k, b = a + 1, c = a + row, d = c + 1;
                    var center = (vertices[a] + vertices[b] + vertices[c] + vertices[d]) / 4f;
                    ClassifyQuad(spec, center, paint, glass, trim).AddRange(new[] { a, b, c, b, d, c });
                }
            }

            // End caps.
            foreach (var front in new[] { false, true })
            {
                var start = front ? slices * row : 0;
                var center = Vector3.zero;
                for (var k = 0; k < ring; k++)
                    center += vertices[start + k];
                center /= ring;
                var centerIndex = vertices.Count;
                vertices.Add(center);
                uvs.Add(new Vector2(0.5f, front ? 1f : 0f));
                for (var k = 0; k < ring; k++)
                {
                    int a = start + k, b = start + k + 1;
                    var target = vertices[a].y < spec.Bottom + 0.3f ? trim : paint;
                    if (front)
                        target.AddRange(new[] { centerIndex, a, b });
                    else
                        target.AddRange(new[] { centerIndex, b, a });
                }
            }

            var mesh = new Mesh { name = "car_body" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 3;
            mesh.SetTriangles(paint, 0);
            mesh.SetTriangles(glass, 1);
            mesh.SetTriangles(trim, 2);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        static List<int> ClassifyQuad(Spec spec, Vector3 p, List<int> paint, List<int> glass, List<int> trim)
        {
            var top = TopAt(spec, p.z);
            var half = spec.Length / 2f;
            // Bumpers and side skirts in black plastic.
            if (p.y < spec.Bottom + 0.11f || (Mathf.Abs(p.z) > half - 0.12f && p.y < spec.Bottom + 0.3f))
                return trim;
            if (spec.Bed && p.z < spec.BedFront && p.y > top - 0.04f)
                return trim; // the load bed floor
            if (p.y <= spec.Belt + 0.03f || p.z < spec.GlassRear || p.z > spec.GlassFront)
                return paint;
            var halfWidth = spec.Width / 2f;
            var side = Mathf.Abs(p.x) / halfWidth;
            var roofFlat = top > spec.Belt + 0.3f && p.y > top - 0.035f && Mathf.Abs(TopAt(spec, p.z + 0.1f) - TopAt(spec, p.z - 0.1f)) < 0.05f;
            if (roofFlat && side < 0.72f)
                return paint;
            // Pillars at the cabin corners and between the doors.
            if (side > 0.55f && side < 0.68f && p.y > spec.Belt + 0.08f)
                return paint;
            if (side >= 0.68f && Mathf.Abs(p.z - spec.BPillar) < 0.06f)
                return paint;
            if (p.y > top - 0.03f && side >= 0.55f)
                return paint;
            return glass;
        }

        static Mesh WheelMesh(float radius, float width)
        {
            const int segments = 28;
            var vertices = new List<Vector3>();
            var tire = new List<int>();
            var rim = new List<int>();
            // Tire: a lathe profile around the X axis (outside face at +x).
            var profile = new[]
            {
                new Vector2(-width / 2f, radius * 0.66f), new Vector2(-width / 2f, radius * 0.88f), new Vector2(-width / 2f + 0.03f, radius * 0.99f),
                new Vector2(0f, radius), new Vector2(width / 2f - 0.03f, radius * 0.99f), new Vector2(width / 2f, radius * 0.88f), new Vector2(width / 2f, radius * 0.66f),
            };
            Lathe(vertices, tire, profile, segments);

            // Rim: a dish on the outside with five spokes and a hub.
            var rimRadius = radius * 0.66f;
            var face = width / 2f - 0.015f;
            var rimProfile = new[] { new Vector2(face, rimRadius), new Vector2(face + 0.008f, rimRadius * 0.93f), new Vector2(face - 0.03f, rimRadius * 0.86f) };
            Lathe(vertices, rim, rimProfile, segments);
            var disc = new[] { new Vector2(face - 0.05f, rimRadius * 0.87f), new Vector2(face - 0.05f, 0.001f) };
            Lathe(vertices, tire, disc, segments); // dark inner disc behind the spokes
            for (var s = 0; s < 5; s++)
            {
                var angle = s / 5f * Mathf.PI * 2f;
                AddSpoke(vertices, rim, angle, rimRadius * 0.88f, face);
            }
            var hub = new[] { new Vector2(face - 0.01f, radius * 0.17f), new Vector2(face + 0.012f, radius * 0.14f), new Vector2(face + 0.012f, 0.001f) };
            Lathe(vertices, rim, hub, 16);

            var mesh = new Mesh { name = "car_wheel" };
            mesh.SetVertices(vertices);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(tire, 0);
            mesh.SetTriangles(rim, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Revolves (x, r) points around the X axis; triangles face outward.</summary>
        static void Lathe(List<Vector3> vertices, List<int> triangles, Vector2[] profile, int segments)
        {
            var start = vertices.Count;
            for (var s = 0; s <= segments; s++)
            {
                var angle = s / (float)segments * Mathf.PI * 2f;
                foreach (var p in profile)
                    vertices.Add(new Vector3(p.x, Mathf.Cos(angle) * p.y, Mathf.Sin(angle) * p.y));
            }
            var row = profile.Length;
            for (var s = 0; s < segments; s++)
            {
                for (var j = 0; j < row - 1; j++)
                {
                    int a = start + s * row + j, b = a + 1, c = a + row, d = c + 1;
                    triangles.AddRange(new[] { a, c, b, b, c, d });
                }
            }
        }

        static void AddSpoke(List<Vector3> vertices, List<int> triangles, float angle, float length, float face)
        {
            var dir = new Vector3(0f, Mathf.Cos(angle), Mathf.Sin(angle));
            var side = new Vector3(0f, -Mathf.Sin(angle), Mathf.Cos(angle));
            const float w0 = 0.035f, w1 = 0.022f, depth = 0.02f;
            var start = vertices.Count;
            var inner = dir * 0.03f;
            var outer = dir * length;
            var corners = new[]
            {
                inner - side * w0, inner + side * w0, outer + side * w1, outer - side * w1,
            };
            foreach (var x in new[] { face, face - depth })
            {
                foreach (var c in corners)
                    vertices.Add(new Vector3(x, c.y, c.z));
            }
            // Front face, then the two long sides.
            triangles.AddRange(new[] { start, start + 2, start + 1, start, start + 3, start + 2 });
            triangles.AddRange(new[] { start + 1, start + 2, start + 6, start + 1, start + 6, start + 5 });
            triangles.AddRange(new[] { start, start + 7, start + 3, start, start + 4, start + 7 });
        }

        static Mesh DetailMesh(Spec spec)
        {
            var vertices = new List<Vector3>();
            var head = new List<int>();
            var tail = new List<int>();
            var plate = new List<int>();
            var trim = new List<int>();
            var half = spec.Length / 2f;
            var lightY = Mathf.Lerp(spec.Bottom, TopAt(spec, half - 0.05f), 0.72f);
            var rearY = Mathf.Lerp(spec.Bottom, TopAt(spec, -half + 0.05f), 0.78f);
            var capHalf = spec.Width / 2f * 0.86f;
            foreach (var x in new[] { -1f, 1f })
            {
                Quad(vertices, head, new Vector3(x * (capHalf - 0.22f), lightY, half + 0.004f), 0.34f, 0.12f, true);
                Quad(vertices, tail, new Vector3(x * (capHalf - 0.18f), rearY, -half - 0.004f), 0.3f, 0.12f, false);
            }
            // Grille between the headlights, plates front and back.
            Quad(vertices, trim, new Vector3(0f, lightY - 0.02f, half + 0.003f), capHalf * 2f - 0.9f, 0.14f, true);
            Quad(vertices, plate, new Vector3(0f, spec.Bottom + 0.2f, half + 0.006f), 0.52f, 0.11f, true);
            Quad(vertices, plate, new Vector3(0f, spec.Bottom + 0.3f, -half - 0.006f), 0.52f, 0.11f, false);

            var mesh = new Mesh { name = "car_details" };
            mesh.SetVertices(vertices);
            mesh.subMeshCount = 4;
            mesh.SetTriangles(head, 0);
            mesh.SetTriangles(tail, 1);
            mesh.SetTriangles(plate, 2);
            mesh.SetTriangles(trim, 3);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static void Quad(List<Vector3> vertices, List<int> triangles, Vector3 center, float width, float height, bool facingFront)
        {
            var start = vertices.Count;
            var w = width / 2f;
            var h = height / 2f;
            vertices.Add(center + new Vector3(-w, -h, 0f));
            vertices.Add(center + new Vector3(w, -h, 0f));
            vertices.Add(center + new Vector3(w, h, 0f));
            vertices.Add(center + new Vector3(-w, h, 0f));
            if (facingFront)
                triangles.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
            else
                triangles.AddRange(new[] { start, start + 2, start + 1, start, start + 3, start + 2 });
        }

        static Mesh Box(Vector3 size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var mesh = Object.Instantiate(go.GetComponent<MeshFilter>().sharedMesh);
            Object.DestroyImmediate(go);
            var vertices = mesh.vertices;
            for (var i = 0; i < vertices.Length; i++)
                vertices[i] = Vector3.Scale(vertices[i], size);
            mesh.vertices = vertices;
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh SaveMesh(Mesh mesh, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            existing.Clear();
            existing.SetVertices(mesh.vertices);
            existing.SetNormals(mesh.normals);
            existing.SetUVs(0, mesh.uv);
            existing.subMeshCount = mesh.subMeshCount;
            for (var i = 0; i < mesh.subMeshCount; i++)
                existing.SetTriangles(mesh.GetTriangles(i), i);
            existing.RecalculateBounds();
            if (mesh.uv != null && mesh.uv.Length == mesh.vertexCount)
                existing.RecalculateTangents();
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(mesh);
            return existing;
        }

        // ---------- materials ----------

        static Material Glass => KMMaterials.Solid("car_glass_tinted", KMUtil.Hex("#0D1317"), 0.96f, 0.35f);
        static Material Trim => KMMaterials.Solid("car_trim", KMUtil.Hex("#141516"), 0.35f);
        static Material Tire => KMMaterials.Solid("car_tire", KMUtil.Hex("#1A1B1D"), 0.22f);
        static Material Rim => KMMaterials.Solid("car_rim", KMUtil.Hex("#B8BDC3"), 0.78f, 1f);
        static Material HeadLight => KMMaterials.Emissive("car_headlight", KMUtil.Hex("#F4F6FF"), 0.35f);
        static Material TailLight => KMMaterials.Emissive("car_taillight", KMUtil.Hex("#B3121B"), 0.5f);
        static Material Plate => KMMaterials.Solid("car_plate", KMUtil.Hex("#F3F3EE"), 0.4f);
    }
}
