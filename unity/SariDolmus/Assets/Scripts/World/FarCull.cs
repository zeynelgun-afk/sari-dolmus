using System.Collections.Generic;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Distance culling for the static small stuff (trees, parked cars, lamp posts, window details, balconies, facade
    /// life, stops, signs). Needed because the GPU Resident Drawer ignores Camera.layerCullDistances: the "detail"
    /// layer that QualityMenu limits to 140 / 80 / 45 m was drawn out to the 600 m far plane (measured 2026-12-06:
    /// GRD on 12.6 M vertices per frame, GRD off 7.2 M; GPU −7 ms on the Radeon 890M).
    /// Rules (both on the planar view depth, like the fog and the layer distances):
    /// - everything registered is switched off where the distance fog has fully covered it (nearest point of its
    ///   group deeper than the fog end + a margin): such a renderer only ever drew flat fog colour, so the picture
    ///   does not change. Building shells and the ground are not registered (they stay as the skyline).
    /// - "detail" layer renderers additionally use QualityMenu's per-level detail distance (Orta 80, Düşük 45 m, as
    ///   designed; Yüksek keeps everything up to the fog).
    /// Renderers are grouped in 32 m grid cells (separately for the detail layer); per frame only the cells are
    /// tested and only renderers of cells whose state changed are touched (Renderer.forceRenderingOff, so other
    /// code that switches renderer.enabled is not disturbed). Off while the big map is open (it shows the whole city),
    /// for the first second (the reflection probe renders the whole city then) and in tests via <see cref="Enabled"/>.
    /// </summary>
    public class FarCull : MonoBehaviour
    {
        public static FarCull Instance;
        /// <summary>Tests (PerfBench): A/B switch.</summary>
        public static bool Enabled = true;
        const float CellSize = 32f, FogMargin = 4f;

        sealed class Cell { public Bounds b; public bool detail, off; public readonly List<Renderer> rs = new List<Renderer>(); }
        readonly List<Cell> cells = new List<Cell>();
        Game game; Camera cam;
        float startT;
        /// <summary>Tests: renderers / cells currently switched off, registered renderers.</summary>
        public int OffRenderers, OffCells, Registered;

        public static FarCull Create(Game g, Camera main)
        {
            var c = g.gameObject.AddComponent<FarCull>();
            c.game = g; c.cam = main; c.startT = Time.realtimeSinceStartup;
            Instance = c;
            return c;
        }

        /// <summary>Registers static renderers under `root` (call after the city / dressing is built). Skips building
        /// shells and ground (non-detail "Osm_" / "City_" cell meshes, "Ground"), people and anything that moves.</summary>
        public void Register(Transform root, bool includeCells = false)
        {
            if (root == null) return;
            var map = new Dictionary<(int, int, bool), Cell>();
            foreach (var c in cells) map[(Mathf.FloorToInt(c.b.center.x / CellSize), Mathf.FloorToInt(c.b.center.z / CellSize), c.detail)] = c;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is MeshRenderer)) continue;
                bool detail = r.gameObject.layer == MeshBatch.DetailLayer;
                string n = r.gameObject.name;
                if (!detail && !includeCells && (n.StartsWith("Osm_") || n.StartsWith("City_") || n == "Ground")) continue;
                if (r.GetComponentInParent<Person>() != null) continue;
                var b = r.bounds;
                if (b.size.x > 3 * CellSize || b.size.z > 3 * CellSize) continue;   // huge pieces stay (never fully fogged anyway)
                var key = (Mathf.FloorToInt(b.center.x / CellSize), Mathf.FloorToInt(b.center.z / CellSize), detail);
                if (!map.TryGetValue(key, out var cell)) { cell = new Cell { b = b, detail = detail }; map[key] = cell; cells.Add(cell); }
                else cell.b.Encapsulate(b);
                cell.rs.Add(r);
                Registered++;
            }
        }

        /// <summary>A renderer made after Register (LazyCells): joins its grid cell, switched off if the cell is.</summary>
        public void Add(Renderer r)
        {
            bool detail = r.gameObject.layer == MeshBatch.DetailLayer;
            var b = r.bounds;
            int kx = Mathf.FloorToInt(b.center.x / CellSize), kz = Mathf.FloorToInt(b.center.z / CellSize);
            if (!lazyIndex.TryGetValue((kx, kz, detail), out var cell))
            {
                cell = new Cell { b = b, detail = detail };
                lazyIndex[(kx, kz, detail)] = cell; cells.Add(cell);
            }
            else cell.b.Encapsulate(b);
            if (cell.rs.Count > 64 && cell.rs.Count % 64 == 0) cell.rs.RemoveAll(x => x == null);   // dropped cells leave nulls
            cell.rs.Add(r);
            if (cell.off) { r.forceRenderingOff = true; OffRenderers++; }
            Registered++;
        }
        readonly Dictionary<(int, int, bool), Cell> lazyIndex = new Dictionary<(int, int, bool), Cell>();

        // last frame's view, for movers that ask before the camera moves this frame (traffic / walkers tick in Update)
        static Vector3 lastPos, lastFwd; static float lastLimit = float.MaxValue;
        /// <summary>Tests (PerfBench legacy A/B): movers always place their transforms.</summary>
        public static bool MoverSkip = true;

        /// <summary>
        /// Moving traffic and walkers ask this before writing their transform: a point (with radius r) deeper in last
        /// frame's view than the fog end is drawn as flat fog colour, so its transform may wait. Callers still place it
        /// every 8th frame (staggered by `id`) so nothing is ever far from where it should be when the view turns. Every
        /// transform write is work for the GPU Resident Drawer (per renderer: a figure has 11, a car 6).
        /// </summary>
        public static bool CanSkip(float x, float y, float z, float r, int id)
        {
            if (!MoverSkip || ((Time.frameCount + id) & 7) == 0) return false;
            float depth = (x - lastPos.x) * lastFwd.x + (y - lastPos.y) * lastFwd.y + (z - lastPos.z) * lastFwd.z;
            return depth - r > lastLimit;
        }

        /// <summary>
        /// Walkers (1.4 m/s, 2–3 cm per frame) also skip by distance from last frame's camera: every 2nd frame beyond
        /// 120 m, every 4th beyond 240 m (one pixel is ~10 / 20 cm there at 2880×1800, so the at most 7 cm a
        /// figure lags behind is under half a pixel), on top of the fog rule above. Most walkers of the 1 km map are
        /// that far away. Not for cars (14 m/s would show as a step).
        /// </summary>
        public static bool CanSkipWalker(float x, float z, int id)
        {
            if (!MoverSkip) return false;
            float dx = x - lastPos.x, dz = z - lastPos.z, d2 = dx * dx + dz * dz;
            int f = Time.frameCount + id;
            if (d2 > 240f * 240f && (f & 3) != 0) return true;
            if (d2 > 120f * 120f && (f & 1) != 0) return true;
            return CanSkip(x, 1f, z, 1.5f, id);
        }

        /// <summary>Tests: main-thread time of the last LateUpdate (ms) and the number of cells.</summary>
        public static float LastMs; public int CellCount => cells.Count;
        static readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();

        void LateUpdate()
        {
            clock.Restart();
            Cull();
            LastMs = (float)clock.Elapsed.TotalMilliseconds;
        }

        void Cull()
        {
            if (cam == null) return;
            // the far limit: fully fogged beyond the fog end (linear fog on the view depth); none without fog
            float fogLimit = RenderSettings.fog && RenderSettings.fogMode == FogMode.Linear ? RenderSettings.fogEndDistance + FogMargin : float.MaxValue;
            bool on = Enabled && !game.MapOpen && Time.realtimeSinceStartup - startT > 1f;
            float detailLimit = Mathf.Min(fogLimit, QualityMenu.DetailCullDistance);
            var t = cam.transform; Vector3 p = t.position, f = t.forward;
            lastPos = p; lastFwd = f; lastLimit = on ? fogLimit + 2f : float.MaxValue;
            float ax = Mathf.Abs(f.x), ay = Mathf.Abs(f.y), az = Mathf.Abs(f.z);
            for (int i = 0; i < cells.Count; i++)
            {
                var c = cells[i];
                Vector3 cc = c.b.center, e = c.b.extents;
                // nearest view depth of the cell's box
                float depth = (cc.x - p.x) * f.x + (cc.y - p.y) * f.y + (cc.z - p.z) * f.z - (e.x * ax + e.y * ay + e.z * az);
                bool off = on && depth > (c.detail ? detailLimit : fogLimit);
                if (off == c.off) continue;
                c.off = off;
                var rs = c.rs;
                for (int k = 0; k < rs.Count; k++) if (rs[k] != null) rs[k].forceRenderingOff = off;
                OffRenderers += off ? rs.Count : -rs.Count; OffCells += off ? 1 : -1;
            }
        }
    }
}
