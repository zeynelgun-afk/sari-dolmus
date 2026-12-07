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
    /// Level of detail (2026-12-07, the Blender building kit): entries carry a band (MeshBatch.Band). A built cell
    /// within <see cref="NearRadius"/> holds its band-1 entries (kit parts: recessed windows, balconies, shop fronts…),
    /// beyond it the band-2 ones (the old code-built stand-ins at the same places); band 0 is always there. The swap
    /// builds the new band before it destroys the old one in the same frame (no gap), 20 m hysteresis.
    /// </summary>
    public class LazyCells : MonoBehaviour
    {
        public static LazyCells Instance;
        /// <summary>Tests: A/B (false = every cell stays built, as before).</summary>
        public static bool Enabled = true;
        /// <summary>Atmosphere's clones of shared materials (set once it has collected them).</summary>
        public static System.Func<Material, Material> Remap;

        const float CellSize = 60f, HalfDiag = 43f, Hysteresis = 60f, BudgetMs = 2.5f, NearHysteresis = 20f;
        /// <summary>Tests: A/B, the kit off everywhere (every cell shows its far band).</summary>
        public static bool KitOff;
        /// <summary>Kit radius (m) now: QualityMenu's per level, 0 = never.</summary>
        public static float NearRadius => ForceNear ? 1e6f : KitOff ? 0f : QualityMenu.KitRadius;
        /// <summary>Tests (-sdSweepKit): every cell in its near band; Only: build only the cells whose centre is in this rect.</summary>
        public static bool ForceNear; public static Rect? Only;

        sealed class Entry
        {
            public CombineInstance[] items; public Material mat; public bool shadows, detail; public string name;
            public Transform parent; public GameObject go; public Mesh mesh;
            public System.Func<Transform, GameObject> spawn;   // instead of a merged mesh: builds its own objects
            public int band;
        }
        sealed class Cell { public Vector2 c; public readonly List<Entry> es = new List<Entry>(); public bool live, near, partial; public float d; }
        readonly Dictionary<(int, int), Cell> map = new Dictionary<(int, int), Cell>();
        readonly List<Cell> cells = new List<Cell>();
        readonly List<Cell> want = new List<Cell>(), swap = new List<Cell>();
        static readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();

        /// <summary>Tests: cells built now / in all, entries (meshes) live, cells built and dropped so far, last frame's ms.</summary>
        public int LiveCells, LiveMeshes, BuiltTotal, DroppedTotal, NearCells, Swaps; public float LastMs;
        public int CellCount => cells.Count;

        public static LazyCells Get()
        {
            if (Instance == null) Instance = new GameObject("LazyCells").AddComponent<LazyCells>();
            return Instance;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>Residency radius (m, planar from the camera): fog end (rain 230 … sunny 420) + 70, at least 370.</summary>
        public static float Radius => Mathf.Max(300f, RenderSettings.fog ? RenderSettings.fogEndDistance : 600f) + 70f;

        public void Add(CombineInstance[] items, Material mat, bool shadows, bool detail, int cx, int cz, Transform parent, string name, int band = 0)
        {
            if (!map.TryGetValue((cx, cz), out var c))
            {
                c = new Cell { c = new Vector2((cx + .5f) * CellSize, (cz + .5f) * CellSize) };
                map[(cx, cz)] = c; cells.Add(c);
            }
            c.es.Add(new Entry { items = items, mat = mat, shadows = shadows, detail = detail, name = name, parent = parent, band = band });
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
            foreach (var c in cells)
            {
                float d = (c.c - p).magnitude - HalfDiag;
                if (!c.live && d < r) Build(c, d < NearRadius);
            }
        }

        /// <summary>Tests (map sweep): build everything.</summary>
        public void BuildAll() { foreach (var c in cells) if (!c.live && (Only == null || Only.Value.Contains(c.c))) Build(c, ForceNear); }

        void LateUpdate()
        {
            clock.Restart();
            var p = CamXZ();
            float r = Radius;
            float nr = NearRadius;
            want.Clear(); swap.Clear();
            for (int i = 0; i < cells.Count; i++)
            {
                var c = cells[i];
                float d = (c.c - p).magnitude - HalfDiag;
                if (c.live)
                {
                    if (Enabled && d > r + Hysteresis) { Drop(c); continue; }
                    bool near = nr > 0 && (c.near ? d < nr + NearHysteresis : d < nr);
                    if (near != c.near) { c.d = d; swap.Add(c); }
                    else if (c.partial) CancelSwap(c);
                }
                else if ((d < r || !Enabled) && (Only == null || Only.Value.Contains(c.c))) { c.d = d; want.Add(c); }
            }
            // nearest first, swaps before new cells; at least one per frame, then until the budget is spent
            if (swap.Count > 0)
            {
                swap.Sort((a, b) => a.d.CompareTo(b.d));
                for (int i = 0; i < swap.Count; i++)
                {
                    Swap(swap[i]);
                    if (clock.Elapsed.TotalMilliseconds > BudgetMs) break;
                }
                ActiveSwaps = swap.Count;
            }
            if (want.Count > 0 && (swap.Count == 0 || clock.Elapsed.TotalMilliseconds <= BudgetMs || !Enabled))
            {
                want.Sort((a, b) => a.d.CompareTo(b.d));
                for (int i = 0; i < want.Count; i++)
                {
                    Build(want[i], want[i].d < nr);
                    if (Enabled && clock.Elapsed.TotalMilliseconds > BudgetMs) break;
                }
            }
            LastMs = (float)clock.Elapsed.TotalMilliseconds;
            if (LastMs > MaxMs) MaxMs = LastMs;
            if (swap.Count > 0 || want.Count > 0) { BusyFrames++; BusyMs += LastMs; }
        }

        /// <summary>Tests: worst frame (ms) and frames / total ms spent building or swapping, since the last reset.</summary>
        public float MaxMs, BusyMs; public int BusyFrames;
        public void ResetStats() { MaxMs = BusyMs = 0; BusyFrames = 0; }

        /// <summary>
        /// Near ↔ far: build the other band's entries (one merged piece at a time; a big cell continues next frame
        /// when the budget is spent), then destroy this band's in the same frame as the last piece.
        /// </summary>
        void Swap(Cell c)
        {
            int oldBand = c.near ? 1 : 2, newBand = c.near ? 2 : 1;
            // the kit's plaster / stone panels last: they hide the shell's painted windows, so a half-built cell
            // must not show them before the kit's windows (the far glass sits behind them)
            for (int pass = 0; pass < 2; pass++)
                foreach (var e in c.es)
                    if (e.band == newBand && e.go == null && e.mesh == null && IsPanel(e) == (pass == 1))
                    {
                        BuildEntry(e); c.partial = true;
                        if (clock.Elapsed.TotalMilliseconds > BudgetMs) return;
                    }
            foreach (var e in c.es) if (e.band == oldBand) DropEntry(e);
            c.near = !c.near; c.partial = false;
            NearCells += c.near ? 1 : -1; Swaps++;
        }

        static bool IsPanel(Entry e) => e.band == 1 && e.mat != null && (e.mat.name.StartsWith("PlasterKit") || e.mat.name.StartsWith("StoneKit"));

        /// <summary>A swap given up half way (the camera turned back): drop the other band's pieces built so far.</summary>
        void CancelSwap(Cell c)
        {
            int other = c.near ? 2 : 1;
            foreach (var e in c.es) if (e.band == other) DropEntry(e);
            c.partial = false;
        }

        /// <summary>Tests: cells waiting to swap bands (last frame).</summary>
        public int ActiveSwaps;

        void Build(Cell c, bool near)
        {
            c.near = near;
            int band = near ? 1 : 2;
            foreach (var e in c.es) if (e.band == 0 || e.band == band) BuildEntry(e);
            c.live = true; LiveCells++; BuiltTotal++;
            if (near) NearCells++;
        }

        void BuildEntry(Entry e)
        {
            {
                if (e.spawn != null)
                {
                    e.go = e.spawn(e.parent);
                    if (e.go != null && FarCull.Instance != null) foreach (var sr in e.go.GetComponentsInChildren<Renderer>()) FarCull.Instance.Add(sr);
                    LiveMeshes++;
                    return;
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
        }

        void DropEntry(Entry e)
        {
            if (e.go == null && e.mesh == null) return;
            if (e.go != null) Destroy(e.go);
            if (e.mesh != null) Destroy(e.mesh);
            e.go = null; e.mesh = null;
            LiveMeshes--;
        }

        void Drop(Cell c)
        {
            foreach (var e in c.es) DropEntry(e);
            if (c.near) NearCells--;
            c.live = false; c.near = false; c.partial = false; LiveCells--; DroppedTotal++;
        }
    }
}
