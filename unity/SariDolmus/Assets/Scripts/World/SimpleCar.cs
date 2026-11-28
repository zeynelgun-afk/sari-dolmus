using UnityEngine;

namespace SariDolmus
{
    /// <summary>Placeholder car built from primitives (used until a Blender "Car" model exists).</summary>
    public static class SimpleCar
    {
        /// <summary>
        /// Instantiate the Blender car (Resources/Models/Car) tinted with `paint`; returns its tail-light material
        /// (instanced, so brake lights work per car). Taxis get a roof sign.
        /// </summary>
        public static GameObject FromPrefab(GameObject prefab, Transform parent, Color paint, bool taxi, out Material tail)
        {
            var g = Object.Instantiate(prefab, parent);
            tail = null;
            foreach (var r in g.GetComponentsInChildren<Renderer>())
            {
                var mats = r.materials;   // per-instance copies
                foreach (var m in mats)
                {
                    string n = m.name.ToLowerInvariant();
                    if (n.StartsWith("paint")) MatLib.SetColor(m, paint);
                    else if (n.StartsWith("taillight")) tail = m;
                }
                r.materials = mats;
            }
            if (taxi) Part(g, PrimitiveType.Cube, new Vector3(0, 1.62f, -.2f), new Vector3(.7f, .2f, .26f), MatLib.Emissive(Color.white, MatLib.Hex(0xfff4c0), .4f));
            if (tail == null) tail = MatLib.Emissive(MatLib.Hex(0x7a0a0a), MatLib.Hex(0xff2010), .3f);
            return g;
        }

        public static GameObject Build(Transform parent, Color paint, bool taxi, Material tailOut = null)
        {
            var root = new GameObject(taxi ? "Taxi" : "Car");
            root.transform.SetParent(parent, false);
            var paintM = MatLib.Make(paint, 0.85f, 0.35f);
            var glass = MatLib.Flat(MatLib.Hex(0x141a20), .95f, .6f);
            var tyre = MatLib.Flat(MatLib.Hex(0x151515), .1f);
            var hub = MatLib.Flat(MatLib.Hex(0xb0b5bc), .7f, .9f);
            var head = MatLib.Emissive(Color.white, MatLib.Hex(0xfff4da), .6f);
            var tail = tailOut != null ? tailOut : MatLib.Emissive(MatLib.Hex(0x7a0a0a), MatLib.Hex(0xff2010), .3f);

            Part(root, PrimitiveType.Cube, new Vector3(0, .68f, 0), new Vector3(1.8f, .72f, 4.3f), paintM);
            Part(root, PrimitiveType.Cube, new Vector3(0, 1.25f, -.25f), new Vector3(1.62f, .6f, 2.3f), glass);
            Part(root, PrimitiveType.Cube, new Vector3(0, 1.56f, -.25f), new Vector3(1.5f, .05f, 1.8f), paintM);
            foreach (int s in new[] { -1, 1 })
            {
                Part(root, PrimitiveType.Cube, new Vector3(s * .6f, .78f, 2.14f), new Vector3(.4f, .14f, .05f), head);
                Part(root, PrimitiveType.Cube, new Vector3(s * .62f, .8f, -2.14f), new Vector3(.4f, .14f, .05f), tail);
            }
            foreach (var w in new[] { new Vector2(-.82f, 1.35f), new Vector2(.82f, 1.35f), new Vector2(-.82f, -1.35f), new Vector2(.82f, -1.35f) })
            {
                var t = Part(root, PrimitiveType.Cylinder, new Vector3(w.x, .34f, w.y), new Vector3(.68f, .12f, .68f), tyre);
                t.transform.localRotation = Quaternion.Euler(0, 0, 90);
                var h = Part(root, PrimitiveType.Cylinder, new Vector3(w.x, .34f, w.y), new Vector3(.36f, .13f, .36f), hub);
                h.transform.localRotation = Quaternion.Euler(0, 0, 90);
            }
            if (taxi) Part(root, PrimitiveType.Cube, new Vector3(0, 1.7f, -.25f), new Vector3(.7f, .2f, .26f), MatLib.Flat(Color.white, .5f));
            return root;
        }

        public static GameObject Part(GameObject parent, PrimitiveType t, Vector3 pos, Vector3 scale, Material m)
        {
            var go = GameObject.CreatePrimitive(t);
            // immediately: a primitive's collider left for one frame under the bus rigidbody (windscreen drops quad) is a
            // concave MeshCollider on a dynamic body, which Unity rejects ("make the Mesh Collider convex…")
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
            return go;
        }
    }
}
