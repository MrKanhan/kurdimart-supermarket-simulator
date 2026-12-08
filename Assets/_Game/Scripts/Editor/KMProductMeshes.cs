using System.Collections.Generic;
using UnityEngine;

namespace KurdiMart.EditorTools
{
    /// <summary>
    /// Generated product meshes with label UVs: lathe shapes (bottles, cans, jars, tubs), pillow bags
    /// and printed cartons. All meshes go into the shared mesh library (see <see cref="KMMeshes"/>).
    /// Product fronts face +Z (towards the shop aisle); Unity front faces wind clockwise.
    /// </summary>
    internal static class KMProductMeshes
    {
        static readonly Dictionary<string, Mesh> s_Cache = new Dictionary<string, Mesh>();

        public static void Reset() => s_Cache.Clear();

        static Mesh Cached(string key, System.Func<Mesh> build)
        {
            if (s_Cache.TryGetValue(key, out var mesh) && mesh != null)
                return mesh;
            mesh = build();
            mesh.name = key;
            KMMeshes.AddToLibrary(mesh);
            s_Cache[key] = mesh;
            return mesh;
        }

        static string F(float value) => value.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);

        // ---------- lathe (surface of revolution) ----------

        /// <summary>
        /// Revolves a profile of (radius, height) points, listed from bottom to top, around the Y axis.
        /// u wraps once around (u = 0.25 faces +Z); v goes from vMin to vMax in height.
        /// A point listed twice in a row makes a hard edge.
        /// </summary>
        public static Mesh Lathe(string key, IList<Vector2> profile, int segments, float vMin, float vMax)
        {
            return Cached("Lathe_" + key, () => BuildLathe(profile, segments, vMin, vMax));
        }

        static Mesh BuildLathe(IList<Vector2> profile, int segments, float vMin, float vMax)
        {
            // Split the profile into smooth runs at repeated points (hard edges).
            var runs = new List<List<Vector2>>();
            var current = new List<Vector2> { profile[0] };
            for (var i = 1; i < profile.Count; i++)
            {
                if ((profile[i] - profile[i - 1]).sqrMagnitude < 1e-12f)
                {
                    if (current.Count > 1)
                        runs.Add(current);
                    current = new List<Vector2> { profile[i] };
                }
                else
                {
                    current.Add(profile[i]);
                }
            }
            if (current.Count > 1)
                runs.Add(current);

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            var range = Mathf.Max(1e-5f, vMax - vMin);

            foreach (var run in runs)
            {
                var start = vertices.Count;
                for (var i = 0; i < run.Count; i++)
                {
                    // Profile normal (outward) from the neighbouring segments.
                    var n = Vector2.zero;
                    if (i > 0)
                        n += SegmentNormal(run[i - 1], run[i]);
                    if (i < run.Count - 1)
                        n += SegmentNormal(run[i], run[i + 1]);
                    n = n.sqrMagnitude > 0f ? n.normalized : Vector2.up;

                    for (var j = 0; j <= segments; j++)
                    {
                        var u = (float)j / segments;
                        var angle = u * Mathf.PI * 2f;
                        var c = Mathf.Cos(angle);
                        var s = Mathf.Sin(angle);
                        vertices.Add(new Vector3(run[i].x * c, run[i].y, run[i].x * s));
                        normals.Add(new Vector3(n.x * c, n.y, n.x * s));
                        uvs.Add(new Vector2(u, (run[i].y - vMin) / range));
                    }
                }

                var stride = segments + 1;
                for (var i = 0; i < run.Count - 1; i++)
                {
                    for (var j = 0; j < segments; j++)
                    {
                        var a = start + i * stride + j;      // lower ring, this column
                        var b = a + 1;                       // lower ring, next column
                        var d = a + stride;                  // upper ring, this column
                        var c = d + 1;                       // upper ring, next column
                        triangles.Add(a); triangles.Add(d); triangles.Add(c);
                        triangles.Add(a); triangles.Add(c); triangles.Add(b);
                    }
                }
            }

            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        // Outward normal of a profile segment in the (radius, height) plane.
        static Vector2 SegmentNormal(Vector2 a, Vector2 b)
        {
            var d = b - a;
            return new Vector2(d.y, -d.x).normalized;
        }

        /// <summary>Scales a unit profile (radius 1, height 1) to a product's radius and height.</summary>
        public static Vector2[] Scale(Vector2[] unitProfile, float radius, float height)
        {
            var result = new Vector2[unitProfile.Length];
            for (var i = 0; i < unitProfile.Length; i++)
                result[i] = new Vector2(unitProfile[i].x * radius, unitProfile[i].y * height);
            return result;
        }

        // ---------- pillow bag ----------

        /// <summary>
        /// A puffy bag w wide, h tall (bottom at y = 0) and up to d thick, front facing +Z.
        /// Front UVs fill u 0..0.5, back UVs fill u 0.5..1.
        /// </summary>
        public static Mesh Pillow(float w, float h, float d)
        {
            return Cached($"Pillow_{F(w)}x{F(h)}x{F(d)}", () =>
            {
                const int nx = 10;
                const int ny = 12;
                var vertices = new List<Vector3>();
                var uvs = new List<Vector2>();
                var triangles = new List<int>();

                for (var side = 0; side < 2; side++)
                {
                    var front = side == 0;
                    var start = vertices.Count;
                    for (var j = 0; j <= ny; j++)
                    {
                        var tv = (float)j / ny;
                        for (var i = 0; i <= nx; i++)
                        {
                            var tu = (float)i / nx;
                            // Front: screen left (+X) to right (-X). Back: -X to +X.
                            var x = front ? Mathf.Lerp(w * 0.5f, -w * 0.5f, tu) : Mathf.Lerp(-w * 0.5f, w * 0.5f, tu);
                            var y = tv * h;
                            var px = 2f * tu - 1f;
                            var py = 2f * tv - 1f;
                            var puff = Mathf.Sqrt(Mathf.Max(0f, (1f - Mathf.Pow(Mathf.Abs(px), 4f)) * (1f - Mathf.Pow(Mathf.Abs(py), 3f))));
                            var z = (front ? 1f : -1f) * d * 0.5f * puff;
                            vertices.Add(new Vector3(x, y, z));
                            uvs.Add(new Vector2((front ? 0f : 0.5f) + tu * 0.5f, tv));
                        }
                    }
                    var stride = nx + 1;
                    for (var j = 0; j < ny; j++)
                    {
                        for (var i = 0; i < nx; i++)
                        {
                            var bl = start + j * stride + i;
                            var br = bl + 1;
                            var tl = bl + stride;
                            var tr = tl + 1;
                            triangles.Add(bl); triangles.Add(tl); triangles.Add(tr);
                            triangles.Add(bl); triangles.Add(tr); triangles.Add(br);
                        }
                    }
                }

                var mesh = new Mesh();
                mesh.SetVertices(vertices);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                return mesh;
            });
        }

        // ---------- printed carton ----------

        /// <summary>
        /// A box (bottom at y = 0) with label UVs. Upright: the front and back faces show the front panel
        /// (u 0..split), the sides show the side panel. Flat: the top shows the front panel, readable from +Z.
        /// </summary>
        public static Mesh Carton(Vector3 size, float split, bool flat)
        {
            return Cached($"Carton_{F(size.x)}x{F(size.y)}x{F(size.z)}_{F(split)}_{(flat ? "flat" : "up")}", () =>
            {
                var hx = size.x * 0.5f;
                var hz = size.z * 0.5f;
                var h = size.y;
                var vertices = new List<Vector3>();
                var normals = new List<Vector3>();
                var uvs = new List<Vector2>();
                var triangles = new List<int>();

                void Face(Vector3 normal, Vector3 bl, Vector3 tl, Vector3 tr, Vector3 br, Rect uv)
                {
                    var start = vertices.Count;
                    vertices.Add(bl); vertices.Add(tl); vertices.Add(tr); vertices.Add(br);
                    for (var i = 0; i < 4; i++)
                        normals.Add(normal);
                    uvs.Add(new Vector2(uv.xMin, uv.yMin));
                    uvs.Add(new Vector2(uv.xMin, uv.yMax));
                    uvs.Add(new Vector2(uv.xMax, uv.yMax));
                    uvs.Add(new Vector2(uv.xMax, uv.yMin));
                    triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
                    triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
                }

                var frontPanel = Rect.MinMaxRect(0f, 0f, split, 1f);
                var sidePanel = Rect.MinMaxRect(split, 0f, 1f, 1f);
                var brandStrip = Rect.MinMaxRect(0.08f * split, 0.8f, 0.92f * split, 0.95f);
                var sideBrand = Rect.MinMaxRect(split, 0.84f, 1f, 0.96f);

                var front = flat ? sideBrand : frontPanel;
                var sides = sidePanel;
                var top = flat ? frontPanel : brandStrip;

                Face(Vector3.forward, new Vector3(hx, 0f, hz), new Vector3(hx, h, hz), new Vector3(-hx, h, hz), new Vector3(-hx, 0f, hz), front);
                Face(Vector3.back, new Vector3(-hx, 0f, -hz), new Vector3(-hx, h, -hz), new Vector3(hx, h, -hz), new Vector3(hx, 0f, -hz), front);
                Face(Vector3.right, new Vector3(hx, 0f, -hz), new Vector3(hx, h, -hz), new Vector3(hx, h, hz), new Vector3(hx, 0f, hz), sides);
                Face(Vector3.left, new Vector3(-hx, 0f, hz), new Vector3(-hx, h, hz), new Vector3(-hx, h, -hz), new Vector3(-hx, 0f, -hz), sides);
                Face(Vector3.up, new Vector3(hx, h, hz), new Vector3(hx, h, -hz), new Vector3(-hx, h, -hz), new Vector3(-hx, h, hz), top);
                Face(Vector3.down, new Vector3(hx, 0f, -hz), new Vector3(hx, 0f, hz), new Vector3(-hx, 0f, hz), new Vector3(-hx, 0f, -hz), sides);

                var mesh = new Mesh();
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                return mesh;
            });
        }

        // ---------- flat sticker (label on the shipping box) ----------

        /// <summary>A w x h quad facing +Z (or -Z when back) showing the given part of the label.</summary>
        public static Mesh Quad(float w, float h, Rect uv, bool back)
        {
            return Cached($"Quad_{F(w)}x{F(h)}_{F(uv.xMin)}_{F(uv.xMax)}_{(back ? "b" : "f")}", () =>
            {
                var hw = w * 0.5f;
                var hh = h * 0.5f;
                Vector3[] vertices = back
                    ? new[] { new Vector3(-hw, -hh, 0f), new Vector3(-hw, hh, 0f), new Vector3(hw, hh, 0f), new Vector3(hw, -hh, 0f) }
                    : new[] { new Vector3(hw, -hh, 0f), new Vector3(hw, hh, 0f), new Vector3(-hw, hh, 0f), new Vector3(-hw, -hh, 0f) };
                var normal = back ? Vector3.back : Vector3.forward;
                var mesh = new Mesh();
                mesh.SetVertices(vertices);
                mesh.SetNormals(new[] { normal, normal, normal, normal });
                mesh.SetUVs(0, new[]
                {
                    new Vector2(uv.xMin, uv.yMin), new Vector2(uv.xMin, uv.yMax), new Vector2(uv.xMax, uv.yMax), new Vector2(uv.xMax, uv.yMin)
                });
                mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                return mesh;
            });
        }
    }
}
