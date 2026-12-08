using UnityEngine;

namespace KurdiMart.EditorTools
{
    /// <summary>Builds level geometry out of generated boxes and Unity's built-in cylinders.</summary>
    internal static class KMShapes
    {
        public static GameObject Group(Transform parent, string name, Vector3 localPosition, float yaw = 0f)
        {
            var go = new GameObject(name);
            if (parent != null)
                go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            return go;
        }

        /// <summary>Axis-aligned box between two corners (local space of the parent).</summary>
        public static GameObject Box(Transform parent, string name, Vector3 min, Vector3 max, Material side,
            Material top = null, bool collider = true)
        {
            var lo = Vector3.Min(min, max);
            var hi = Vector3.Max(min, max);
            return BoxAt(parent, name, (lo + hi) * 0.5f, hi - lo, Quaternion.identity, side, top, collider);
        }

        public static GameObject BoxAt(Transform parent, string name, Vector3 center, Vector3 size, Quaternion rotation,
            Material side, Material top = null, bool collider = true)
        {
            size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
            var go = new GameObject(name);
            if (parent != null)
                go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localRotation = rotation;

            go.AddComponent<MeshFilter>().sharedMesh = KMMeshes.Box(size);
            go.AddComponent<MeshRenderer>().sharedMaterials = new[] { side, top != null ? top : side };
            if (collider)
                go.AddComponent<BoxCollider>().size = size;
            return go;
        }

        /// <summary>Upright cylinder standing on bottomCenter (Unity's built-in cylinder mesh).</summary>
        public static GameObject Cylinder(Transform parent, string name, Vector3 bottomCenter, float diameter, float height,
            Material material, bool collider = false)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (!collider && col != null)
                Object.DestroyImmediate(col);
            if (parent != null)
                go.transform.SetParent(parent, false);
            go.transform.localPosition = bottomCenter + Vector3.up * (height * 0.5f);
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = new Vector3(diameter, height * 0.5f, diameter);
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        /// <summary>Cylinder lying along the local x axis (wheels, pipes).</summary>
        public static GameObject CylinderX(Transform parent, string name, Vector3 center, float diameter, float length,
            Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            if (parent != null)
                go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            go.transform.localScale = new Vector3(diameter, length * 0.5f, diameter);
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        /// <summary>A box-shaped trigger or solid collider without a renderer.</summary>
        public static GameObject InvisibleBox(Transform parent, string name, Vector3 center, Vector3 size, bool trigger = false)
        {
            var go = new GameObject(name);
            if (parent != null)
                go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            var box = go.AddComponent<BoxCollider>();
            box.size = size;
            box.isTrigger = trigger;
            return go;
        }
    }
}
