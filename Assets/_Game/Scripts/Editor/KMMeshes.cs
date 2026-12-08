using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace KurdiMart.EditorTools
{
    /// <summary>
    /// Generated meshes, stored as sub-assets of one library asset so prefabs and scenes can use them.
    /// Box meshes have UVs in meters (textures tile by world size) and two sub-meshes:
    /// 0 = sides and bottom, 1 = top.
    /// </summary>
    internal static class KMMeshes
    {
        static Mesh s_Library;
        static readonly Dictionary<string, Mesh> s_Boxes = new Dictionary<string, Mesh>();
        static int s_Counter;

        /// <summary>Clears the library. Call once at the start of a build.</summary>
        public static void Begin()
        {
            s_Boxes.Clear();
            s_Counter = 0;
            KMUtil.EnsureFolder(KMPaths.Generated);

            s_Library = AssetDatabase.LoadAssetAtPath<Mesh>(KMPaths.MeshLibrary);
            if (s_Library == null)
            {
                s_Library = new Mesh { name = "KM_Meshes" };
                AssetDatabase.CreateAsset(s_Library, KMPaths.MeshLibrary);
                return;
            }

            foreach (var asset in AssetDatabase.LoadAllAssetRepresentationsAtPath(KMPaths.MeshLibrary))
            {
                if (asset != null && asset != s_Library)
                    Object.DestroyImmediate(asset, true);
            }
        }

        public static void End()
        {
            if (s_Library != null)
                EditorUtility.SetDirty(s_Library);
            AssetDatabase.SaveAssets();
            s_Boxes.Clear();
            s_Library = null;
        }

        internal static void AddToLibrary(Mesh mesh)
        {
            if (s_Library == null)
                Begin();
            AssetDatabase.AddObjectToAsset(mesh, s_Library);
        }

        /// <summary>A box of this size centered on its origin.</summary>
        public static Mesh Box(Vector3 size)
        {
            size = new Vector3(Round(size.x), Round(size.y), Round(size.z));
            var key = $"{size.x:0.###}x{size.y:0.###}x{size.z:0.###}";
            if (s_Boxes.TryGetValue(key, out var cached))
                return cached;

            var mesh = BuildBox(size);
            mesh.name = "Box_" + key;
            AddToLibrary(mesh);
            s_Boxes[key] = mesh;
            return mesh;
        }

        static float Round(float value) => Mathf.Max(0.001f, Mathf.Round(value * 1000f) / 1000f);

        static Mesh BuildBox(Vector3 size)
        {
            var h = size * 0.5f;
            var vertices = new List<Vector3>(24);
            var normals = new List<Vector3>(24);
            var uvs = new List<Vector2>(24);
            var sides = new List<int>(30);
            var top = new List<int>(6);

            // UVs start at the box's min corner, so window rows on facades line up with the ground.
            void Face(Vector3 normal, Vector3 a, Vector3 b, Vector3 c, Vector3 d, List<int> indices, int uAxis, int vAxis)
            {
                var start = vertices.Count;
                foreach (var v in new[] { a, b, c, d })
                {
                    vertices.Add(v);
                    normals.Add(normal);
                    uvs.Add(new Vector2(v[uAxis] + h[uAxis], v[vAxis] + h[vAxis]));
                }
                indices.Add(start);
                indices.Add(start + 1);
                indices.Add(start + 2);
                indices.Add(start);
                indices.Add(start + 2);
                indices.Add(start + 3);
            }

            // Corners are listed clockwise as seen from outside (Unity front faces).
            Face(Vector3.up,
                new Vector3(-h.x, h.y, -h.z), new Vector3(-h.x, h.y, h.z), new Vector3(h.x, h.y, h.z), new Vector3(h.x, h.y, -h.z),
                top, 0, 2);
            Face(Vector3.down,
                new Vector3(-h.x, -h.y, h.z), new Vector3(-h.x, -h.y, -h.z), new Vector3(h.x, -h.y, -h.z), new Vector3(h.x, -h.y, h.z),
                sides, 0, 2);
            Face(Vector3.back,
                new Vector3(-h.x, -h.y, -h.z), new Vector3(-h.x, h.y, -h.z), new Vector3(h.x, h.y, -h.z), new Vector3(h.x, -h.y, -h.z),
                sides, 0, 1);
            Face(Vector3.forward,
                new Vector3(h.x, -h.y, h.z), new Vector3(h.x, h.y, h.z), new Vector3(-h.x, h.y, h.z), new Vector3(-h.x, -h.y, h.z),
                sides, 0, 1);
            Face(Vector3.left,
                new Vector3(-h.x, -h.y, h.z), new Vector3(-h.x, h.y, h.z), new Vector3(-h.x, h.y, -h.z), new Vector3(-h.x, -h.y, -h.z),
                sides, 2, 1);
            Face(Vector3.right,
                new Vector3(h.x, -h.y, -h.z), new Vector3(h.x, h.y, -h.z), new Vector3(h.x, h.y, h.z), new Vector3(h.x, -h.y, h.z),
                sides, 2, 1);

            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(sides, 0);
            mesh.SetTriangles(top, 1);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Collects flat rectangles (road markings, crosswalks) into one mesh.</summary>
        public sealed class QuadBatch
        {
            readonly List<Vector3> m_Vertices = new List<Vector3>();
            readonly List<int> m_Indices = new List<int>();

            public int Count => m_Indices.Count / 6;

            /// <summary>Axis-aligned rectangle at height y.</summary>
            public void Add(float minX, float minZ, float maxX, float maxZ, float y)
            {
                var start = m_Vertices.Count;
                m_Vertices.Add(new Vector3(minX, y, minZ));
                m_Vertices.Add(new Vector3(minX, y, maxZ));
                m_Vertices.Add(new Vector3(maxX, y, maxZ));
                m_Vertices.Add(new Vector3(maxX, y, minZ));
                m_Indices.Add(start);
                m_Indices.Add(start + 1);
                m_Indices.Add(start + 2);
                m_Indices.Add(start);
                m_Indices.Add(start + 2);
                m_Indices.Add(start + 3);
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = $"{name}_{s_Counter++}" };
                if (m_Vertices.Count > 65000)
                    mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(m_Vertices);
                var normals = new Vector3[m_Vertices.Count];
                var uvs = new Vector2[m_Vertices.Count];
                for (var i = 0; i < normals.Length; i++)
                {
                    normals[i] = Vector3.up;
                    uvs[i] = new Vector2(m_Vertices[i].x, m_Vertices[i].z);
                }
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(m_Indices, 0);
                mesh.RecalculateBounds();
                AddToLibrary(mesh);
                return mesh;
            }
        }
    }
}
