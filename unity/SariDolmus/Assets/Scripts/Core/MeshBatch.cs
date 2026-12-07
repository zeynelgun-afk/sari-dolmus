using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SariDolmus
{
    /// <summary>
    /// Collects many small primitive placements and merges them into one mesh per (material, shadow, cell, layer)
    /// bucket. Performance:
    /// - spatial cells (CellSize metres): each chunk has tight bounds, so frustum culling skips what is behind
    ///   the camera instead of drawing the whole city every frame
    /// - "detail" parts (window frames, sills, rails, AC units, roof clutter, bollards…) go to <see cref="DetailLayer"/>,
    ///   which the camera culls beyond a short distance (QualityMenu)
    /// - at runtime the CPU copy of the combined mesh is released after upload
    /// </summary>
    public class MeshBatch
    {
        public const int DetailLayer = 8;   // unnamed user layer; Camera.layerCullDistances[8] limits its draw distance
        public float CellSize = 60f;       // = block + road; 0 disables chunking
        /// <summary>Play mode, polygon map: buckets go to LazyCells (merged only near the camera) instead of now.</summary>
        public bool Lazy;
        /// <summary>
        /// Level of detail band for LazyCells: 0 always, 1 only near the camera (the Blender kit parts, within
        /// QualityMenu.KitRadius), 2 only beyond it (the code-built stand-ins of the same things). Without LazyCells
        /// (bake, the 1 km map, the grid city) band 1 is dropped and band 2 is built: the old light look.
        /// </summary>
        public int Band;

        static Mesh cube, quad, cyl, sphere;
        public static Mesh Cube => cube ? cube : cube = Prim(PrimitiveType.Cube);
        public static Mesh Quad => quad ? quad : quad = Prim(PrimitiveType.Quad);
        public static Mesh Cyl => cyl ? cyl : cyl = Prim(PrimitiveType.Cylinder);
        public static Mesh Sphere => sphere ? sphere : sphere = Prim(PrimitiveType.Sphere);

        static Mesh Prim(PrimitiveType t)
        {
            var go = GameObject.CreatePrimitive(t);
            var m = go.GetComponent<MeshFilter>().sharedMesh;
            Kill(go);
            return m;
        }

        /// <summary>Destroy that also works in edit mode (city baking runs outside Play).</summary>
        public static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o);
        }

        class Bucket { public Material mat; public bool shadows, detail; public int cx, cz; public List<CombineInstance> items = new List<CombineInstance>(); }
        readonly Dictionary<(Material, bool, int, int, bool), Bucket> buckets = new Dictionary<(Material, bool, int, int, bool), Bucket>();

        public void Add(Mesh mesh, Vector3 pos, Quaternion rot, Vector3 scale, Material mat, bool castShadows = true, bool detail = false)
        {
            int cx = CellSize > 0 ? Mathf.FloorToInt(pos.x / CellSize) : 0, cz = CellSize > 0 ? Mathf.FloorToInt(pos.z / CellSize) : 0;
            var key = (mat, castShadows, cx, cz, detail);
            if (!buckets.TryGetValue(key, out var b)) { b = new Bucket { mat = mat, shadows = castShadows, detail = detail, cx = cx, cz = cz }; buckets[key] = b; }
            b.items.Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(pos, rot, scale) });
        }

        public void Box(Vector3 pos, Quaternion rot, Vector3 size, Material mat, bool cast = true, bool detail = false) => Add(Cube, pos, rot, size, mat, cast, detail);

        /// <summary>One sub-mesh of a (readable) model mesh with a full matrix, e.g. a parked car's body part.</summary>
        public void AddSub(Mesh mesh, int subMesh, Matrix4x4 m, Material mat, bool castShadows = true, bool detail = false)
        {
            var p = m.GetColumn(3);
            int cx = CellSize > 0 ? Mathf.FloorToInt(p.x / CellSize) : 0, cz = CellSize > 0 ? Mathf.FloorToInt(p.z / CellSize) : 0;
            var key = (mat, castShadows, cx, cz, detail);
            if (!buckets.TryGetValue(key, out var b)) { b = new Bucket { mat = mat, shadows = castShadows, detail = detail, cx = cx, cz = cz }; buckets[key] = b; }
            b.items.Add(new CombineInstance { mesh = mesh, subMeshIndex = subMesh, transform = m });
        }

        /// <summary>Merge everything under `parent`. Splits large buckets so no single mesh gets huge.</summary>
        public void Flush(Transform parent, string name)
        {
            bool lazy = Lazy && Application.isPlaying && CellSize > 0;
            if (Band == 1 && !lazy) { buckets.Clear(); return; }
            foreach (var b in buckets.Values)
            {
                // kit parts (near band) in smaller pieces: LazyCells builds them a piece at a time within its frame budget
                int chunk = Band == 1 && lazy ? 400 : 4000;
                for (int start = 0; start < b.items.Count; start += chunk)
                {
                    int n = Mathf.Min(chunk, b.items.Count - start);
                    if (lazy)
                    {
                        LazyCells.Get().Add(b.items.GetRange(start, n).ToArray(), b.mat, b.shadows, b.detail, b.cx, b.cz, parent, $"{name}_{b.mat.name}_{b.cx}_{b.cz}", Band);
                        continue;
                    }
                    var mesh = new Mesh { indexFormat = IndexFormat.UInt32, name = $"{name}_{b.cx}_{b.cz}" };
                    mesh.CombineMeshes(b.items.GetRange(start, n).ToArray(), true, true);
                    mesh.RecalculateBounds();
                    if (Application.isPlaying) mesh.UploadMeshData(true);   // free the CPU copy (CityBake needs it in edit mode)
                    var go = new GameObject($"{name}_{b.mat.name}_{b.cx}_{b.cz}");
                    go.transform.SetParent(parent, false);
                    go.layer = b.detail ? DetailLayer : 0;
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterial = b.mat;
                    r.shadowCastingMode = b.shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    go.isStatic = true;
                }
            }
            buckets.Clear();
        }
    }
}
