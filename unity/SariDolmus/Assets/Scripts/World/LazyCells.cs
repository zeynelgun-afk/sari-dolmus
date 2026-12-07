using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SariDolmus
{
    /// <summary>
    /// Cell-by-cell residency for the merged detail meshes of the whole-neighbourhood map (OsmCity's parts batch:
    /// window frames, sills, balconies, cornices, roof clutter, lamps; FacadeLife). On the 3 km map these merged
    /// meshes were ~15 M vertices, most of them kilometres away and only ever drawn as flat fog colour (FarCull).
    /// Here each MeshBatch bucket keeps only its CombineInstance list (mesh reference + matrix, a few dozen bytes
    /// per part) and the merged mesh exists only while its 60 m cell is within <see cref="Radius"/> of the camera
    /// (the fog end + a margin; everything beyond is fully fogged). Cells are built nearest first within a small
    /// time budget per frame and destroyed again beyond Radius + 60 m. <see cref="Prime"/> builds the cells around
    /// the start synchronously. Renderers made later join FarCull (detail distance, fog) and get Atmosphere's
    /// material clones (<see cref="Remap"/>: wet asphalt, lit windows), exactly like the ones built at start.
    /// Only on polygon maps (MeshBatch.Lazy); the 1 km map and the grid city flush everything at once as before.
    /// </summary>
    public class LazyCells : MonoBehaviour
    {
        public static LazyCells Instance;
        /// <summary>Tests: A/B (false = every cell stays built, as before).</summary>
        public static bool Enabled = true;
        /// <summary>Atmosphere's clones of shared materials (set once it has collected them).</summary>
        public static System.Func<Material, Material> Remap;

        const float CellSize = 60f, HalfDiag = 43f, Hysteresis = 60f, BudgetMs = 2.5f;

        sealed class Entry
        {
            public CombineInstance[] items; public Material mat; public bool shadows, detail; public string name;
            public Transform parent; public GameObject go; public Mesh mesh;
            public System.Func<Transform, GameObject> spawn;   // instead of a merged mesh: builds its own objects
        }
        sealed class Cell { public Vector2 c; public readonly List<Entry> es = new List<Entry>(); public bool live; public float d; }
        readonly Dictionary<(int, int), Cell> map = new Dictionary<(int, int), Cell>();
        readonly List<Cell> cells = new List<Cell>();
        readonly List<Cell> want = new List<Cell>();
        static readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();

        /// <summary>Tests: cells built now / in all, entries (meshes) live, cells built and dropped so far, last frame's ms.</summary>
        public int LiveCells, LiveMeshes, BuiltTotal, DroppedTotal; public float LastMs;
        public int CellCount => cells.Count;

        public static LazyCells Get()
        {
            if (Instance == null) Instance = new GameObject("LazyCells").AddComponent<LazyCells>();
            return Instance;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>Residency radius (m, planar from the camera): fog end (rain 230 … sunny 420) + 70, at least 370.</summary>
        public static float Radius => Mathf.Max(300f, RenderSettings.fog ? RenderSettings.fogEndDistance : 600f) + 70f;

        public void Add(CombineInstance[] items, Material mat, bool shadows, bool detail, int cx, int cz, Transform parent, string name)
        {
            if (!map.TryGetValue((cx, cz), out var c))
            {
                c = new Cell { c = new Vector2((cx + .5f) * CellSize, (cz + .5f) * CellSize) };
                map[(cx, cz)] = c; cells.Add(c);
            }
            c.es.Add(new Entry { items = items, mat = mat, shadows = shadows, detail = detail, name = name, parent = parent });
        }

        /// <summary>A cell's own objects (e.g. its parked cars): spawn(parent) builds them, the cell destroys them again.</summary>
        public void AddSpawner(System.Func<Transform, GameObject> spawn, Vector2 at, Transform parent, string name)
        {
            int cx = Mathf.FloorToInt(at.x / CellSize), cz = Mathf.FloorToInt(at.y / CellSize);
            if (!map.TryGetValue((cx, cz), out var c))
            {
                c = new Cell { c = new Vector2((cx + .5f) * CellSize, (cz + .5f) * CellSize) };
                map[(cx, cz)] = c; cells.Add(c);
            }
            c.es.Add(new Entry { spawn = spawn, parent = parent, name = name });
        }

        /// <summary>Every material the lazy meshes use (Atmosphere clones the weather / window ones up front).</summary>
        public IEnumerable<Material> Materials()
        {
            var seen = new HashSet<Material>();
            foreach (var c in cells) foreach (var e in c.es) if (e.mat != null && seen.Add(e.mat)) yield return e.mat;
        }

        Vector2 CamXZ()
        {
            var cam = Camera.main;
            var p = cam != null ? cam.transform.position : Vector3.zero;
            return new Vector2(p.x, p.z);
        }

        /// <summary>Builds every cell within the radius of p now (start of the scene, before FarCull / Atmosphere).</summary>
        public void Prime(Vector2 p)
        {
            float r = Radius;
            foreach (var c in cells) if (!c.live && (c.c - p).magnitude - HalfDiag < r) Build(c);
        }

        /// <summary>Tests (map sweep): build everything.</summary>
        public void BuildAll() { foreach (var c in cells) if (!c.live) Build(c); }

        void LateUpdate()
        {
            clock.Restart();
            var p = CamXZ();
            float r = Radius;
            if (!Enabled) { foreach (var c in cells) if (!c.live) Build(c); LastMs = (float)clock.Elapsed.TotalMilliseconds; return; }
            want.Clear();
            for (int i = 0; i < cells.Count; i++)
            {
                var c = cells[i];
                float d = (c.c - p).magnitude - HalfDiag;
                if (c.live) { if (d > r + Hysteresis) Drop(c); }
                else if (d < r) { c.d = d; want.Add(c); }
            }
            if (want.Count > 0)
            {
                want.Sort((a, b) => a.d.CompareTo(b.d));
                // nearest first; at least one cell per frame, then until the budget is spent
                for (int i = 0; i < want.Count; i++)
                {
                    Build(want[i]);
                    if (clock.Elapsed.TotalMilliseconds > BudgetMs) break;
                }
            }
            LastMs = (float)clock.Elapsed.TotalMilliseconds;
        }

        void Build(Cell c)
        {
            foreach (var e in c.es)
            {
                if (e.spawn != null)
                {
                    e.go = e.spawn(e.parent);
                    if (e.go != null && FarCull.Instance != null) foreach (var sr in e.go.GetComponentsInChildren<Renderer>()) FarCull.Instance.Add(sr);
                    LiveMeshes++;
                    continue;
                }
                var mesh = new Mesh { indexFormat = IndexFormat.UInt32, name = e.name };
                mesh.CombineMeshes(e.items, true, true);
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true);
                var go = new GameObject(e.name);
                go.transform.SetParent(e.parent, false);
                go.layer = e.detail ? MeshBatch.DetailLayer : 0;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = Remap != null ? Remap(e.mat) : e.mat;
                r.shadowCastingMode = e.shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                go.isStatic = true;
                e.go = go; e.mesh = mesh;
                if (FarCull.Instance != null) FarCull.Instance.Add(r);
                LiveMeshes++;
            }
            c.live = true; LiveCells++; BuiltTotal++;
        }

        void Drop(Cell c)
        {
            foreach (var e in c.es)
            {
                if (e.go != null) Destroy(e.go);
                if (e.mesh != null) Destroy(e.mesh);
                e.go = null; e.mesh = null;
                LiveMeshes--;
            }
            c.live = false; LiveCells--; DroppedTotal++;
        }
    }
}
