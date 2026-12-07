using System.Collections.Generic;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Whole-neighbourhood map extras from three Blender kits (2026-12-07, Zeynel: "gerçek haritada camiler vardı ama oyunda
    /// yok", "apartmanlara bahçe duvarları", "çocuk park alanları da sadece yeşil boş alan olarak duruyor", "blender ile çiz"):
    /// - Mosques (Mosque.fbx, docs/CAMI_MODELI.md): the real mosques of the map (side file Resources/Map/HuzurevleriTamCamiler.json,
    ///   tools/osm_mosques.py) replace their apartment-block look: hall box always (band 0, also in the light bake), far domes
    ///   and minarets (band 2), the full kit near the camera (band 1); box colliders, lit windows, the name over the door.
    /// - Parks (ParkKit.fbx, docs/PARK_TAKIMI.md): rubber ground, fence, gate, play equipment, benches, bins and lamps on
    ///   the playgrounds (and a made-up one in big parks without one), courts with lines, goals / hoops / net and a wire
    ///   fence on the pitches, lamps and some outdoor fitness in big parks.
    /// - Front gardens (GardenKit.fbx, docs/BAHCE_DUVARI.md): a wall at the back of the sidewalk, parallel to the street, in
    ///   front of the apartment blocks (not shop fronts), a gate at the block's entrance, short returns at free ends, grass
    ///   and some hedges / flower beds behind it; the mosques get a stone courtyard wall the same way.
    /// Parks and gardens: near band only (LazyCells, QualityMenu.KitRadius), built after the stops (BuildExtras) so they keep
    /// clear of shelters and kiosks; ground (rubber, court, garden grass) in always-built cell meshes; cheap box colliders
    /// (off where the kit is never shown: Düşük). Placement by MatLib.Hash, never Rng.
    /// </summary>
    public partial class OsmCity
    {
        // ================================================================== mosques
        [System.Serializable] public class MosqueFile { public string name, map, source; public float qibla, qiblaX, qiblaZ; public MosqueData[] mosques; }
        [System.Serializable] public class MosqueData { public string osm, name; public int building, minarets; public bool inMap, sadirvan; public float area, fx, fz, hallH, domeR; public float[] check, pts; public MosquePart[] parts; public MosqueBox[] boxes; }
        [System.Serializable] public class MosquePart { public string p; public float x, y, z, yaw, sx, sy, sz; public int band; }
        [System.Serializable] public class MosqueBox { public string kind; public float x, z, yaw, sx, sz, h; }

        Dictionary<int, MosqueData> mosqueOf;
        readonly List<(int bi, MosqueData m, Vector2[] poly)> mosques = new List<(int, MosqueData, Vector2[])>();
        readonly List<(Vector2 c, float r)> yardBlocks = new List<(Vector2, float)>();
        /// <summary>Tests: each mosque (name, door, its outward direction, footprint centre, tallest minaret top).</summary>
        public readonly List<(string name, Vector3 door, Vector3 fwd, Vector2 centre, float top)> MosqueInfo = new List<(string, Vector3, Vector3, Vector2, float)>();
        /// <summary>Tests: mosque parts placed / their triangles (all bands) / parts the FBX does not have.</summary>
        public int MosqueParts, MosqueMissing; public long MosqueTris;
        /// <summary>Roots of the three extras (PerfBench A/B switches them off).</summary>
        public GameObject MosqueRoot, ParkRoot, GardenRoot;

        void LoadMosques()
        {
            mosqueOf = null; mosques.Clear(); yardBlocks.Clear(); MosqueInfo.Clear();
            if (Map == null || !Map.IsPolygon) return;   // the whole neighbourhood only (the 1 km map has another origin)
            var ta = Resources.Load<TextAsset>("Map/" + Game.FullMapFile + "Camiler");
            if (ta == null) return;
            var f = JsonUtility.FromJson<MosqueFile>(ta.text);
            if (f == null || f.mosques == null) return;
            mosqueOf = new Dictionary<int, MosqueData>();
            foreach (var mq in f.mosques)
            {
                if (!mq.inMap || mq.building < 0 || mq.building >= Map.buildings.Length || mq.check == null || mq.check.Length < 4 || mq.parts == null) continue;
                var bp = Map.buildings[mq.building].pts;
                bool ok = bp != null && bp.Length >= 4;
                for (int k = 0; ok && k < 4; k++) if (Mathf.Abs(bp[k] - mq.check[k]) > .05f) ok = false;
                if (!ok) { Debug.LogWarning($"[SariDolmus] mosque '{mq.name}': building {mq.building} does not match the side file (map regenerated? run tools/osm_mosques.py)"); continue; }
                mosqueOf[mq.building] = mq;
            }
        }

        static bool MosqueCasts(string part) =>
            part.StartsWith("Mosque_Hall") || part.StartsWith("Mosque_Dome") || part.StartsWith("Mosque_HalfDome") || part.StartsWith("Mosque_Minaret")
            || part == "Mosque_Portico" || part == "Mosque_Turret" || part == "Mosque_SmallDome" || part == "Mosque_Sadirvan";

        /// <summary>The mosques' own parts, colliders and name plates (after all buildings, before the trees).</summary>
        void BuildMosques()
        {
            if (mosques.Count == 0) return;
            var mk = Kit.Load("Mosque");
            MosqueRoot = new GameObject("OsmMosques"); MosqueRoot.transform.SetParent(transform, false);
            var mb0 = new MeshBatch { Lazy = Game.OsmBig }; var mb1 = new MeshBatch { Lazy = Game.OsmBig, Band = 1 }; var mb2 = new MeshBatch { Lazy = Game.OsmBig, Band = 2 };
            Kit.Palette mp = null;
            if (mk != null)
            {
                mp = new Kit.Palette(mk, MatLib.Flat(MatLib.Hex(0xede4d3), .1f));
                mp["MWall"] = MatLib.Flat(MatLib.Hex(0xede4d3), .1f);
                mp["MTrim"] = MatLib.Flat(MatLib.Hex(0xcdbe9c), .2f);
                mp["MAccent"] = MatLib.Flat(MatLib.Hex(0x2e7a86), .5f);
                mp["MLead"] = MatLib.Flat(MatLib.Hex(0x8c979f), .55f, .6f);
                mp["MRoof"] = roof;
                mp["KPane"] = Glass(0x4e5d6d);                    // one of the building glass colours: lit window by window at night
                mp["MWood"] = MatLib.Flat(MatLib.Hex(0x5a3e2b), .35f);
                mp["MGold"] = MatLib.Flat(MatLib.Hex(0xd8b13c), .6f, .9f);
                mp["MMarble"] = MatLib.Flat(MatLib.Hex(0xf1eee7), .5f);
                mp["MIron"] = MatLib.Flat(MatLib.Hex(0x2d3035), .6f, .6f);   // = the facades' frame material
            }
            else Debug.LogWarning("[SariDolmus] Mosque.fbx missing: mosques drawn as plain halls");
            var colRoot = new GameObject("CamiCarpisma") { layer = BuildingLayer }; colRoot.transform.SetParent(MosqueRoot.transform, false);
            var wallPm = new PhysicsMaterial("Wall") { dynamicFriction = .2f, staticFriction = .2f, bounciness = .05f, frictionCombine = PhysicsMaterialCombine.Minimum };
            var tr = new System.Globalization.CultureInfo("tr-TR");
            foreach (var (bi, mq, poly) in mosques)
            {
                Vector3 door = Vector3.zero, fwd = Vector3.forward; bool hasDoor = false; float top = mq.hallH;
                for (int i = 0; i < mq.parts.Length; i++)
                {
                    var p = mq.parts[i];
                    var rot = Quaternion.Euler(0, p.yaw, 0);
                    var at = new Vector3(p.x, p.y, p.z);
                    if (p.p == "Mosque_Door") { door = at; fwd = rot * Vector3.forward; hasDoor = true; }
                    if (p.p == "Mosque_Sadirvan") yardBlocks.Add((new Vector2(p.x, p.z), 3.2f));
                    if (p.p.StartsWith("Mosque_Minaret") && p.band == 1) top = Mathf.Max(top, p.p == "Mosque_Minaret2" ? 47.45f : 35.9f);
                    if (mk == null) continue;
                    var mb = p.band == 1 ? mb1 : p.band == 2 ? mb2 : mb0;
                    bool lit = MatLib.Hash(bi, i, 7171) < .85f;   // most mosque windows glow at night
                    if (mk.Add(mb, p.p, Matrix4x4.TRS(at, rot, new Vector3(p.sx, p.sy, p.sz)), mp, shadows: MosqueCasts(p.p), lit: lit))
                    {
                        MosqueParts++;
                        if (mk.Parts.TryGetValue(p.p, out var kp)) MosqueTris += kp.tris;
                    }
                    else MosqueMissing++;
                }
                if (mq.boxes != null)
                    foreach (var b in mq.boxes)
                    {
                        var rot = Quaternion.Euler(0, b.yaw, 0);
                        if (mk == null && b.kind != "minaret") mb0.Box(new Vector3(b.x, b.h / 2, b.z), rot, new Vector3(b.sx, b.h, b.sz), MatLib.Flat(MatLib.Hex(0xede4d3), .1f));
                        var go = new GameObject("Cami_" + b.kind) { layer = BuildingLayer };
                        go.transform.SetParent(colRoot.transform, false);
                        go.transform.SetPositionAndRotation(new Vector3(b.x, b.h / 2, b.z), rot);
                        var bc = go.AddComponent<BoxCollider>(); bc.size = new Vector3(b.sx, b.h, b.sz); bc.sharedMaterial = wallPm;
                        if (b.kind == "minaret") yardBlocks.Add((new Vector2(b.x, b.z), 2.6f));
                    }
                foreach (var p in mq.parts)
                    if (p.p == "Mosque_Sadirvan")
                    {   // the fountain is solid too (eaves 2.5 m; columns inside ~2 m)
                        var go = new GameObject("Cami_sadirvan"); go.transform.SetParent(colRoot.transform, false);
                        go.transform.position = new Vector3(p.x, 1.5f, p.z);
                        var cc = go.AddComponent<CapsuleCollider>(); cc.radius = 2.1f; cc.height = 3f; cc.direction = 1;
                    }
                if (hasDoor)
                {
                    yardBlocks.Add((new Vector2(door.x, door.z) + new Vector2(fwd.x, fwd.z) * 1.2f, 2f));
                    // the name on the portal's inscription plate (Mosque_Door: plate 1.8 x 0.34 m, centre 4.73 m, face 0.1 out)
                    string up = (mq.name ?? "CAMİ").ToUpper(tr);
                    var holder = new GameObject("CamiAdi").transform; holder.SetParent(MosqueRoot.transform, false);
                    holder.SetPositionAndRotation(door + fwd * .115f + Vector3.up * 4.726f, Quaternion.LookRotation(-fwd));   // a TextMesh reads from its parent's -z
                    var tm = StreetFurniture.Label(holder, up, Vector3.zero, Mathf.Min(.03f, 1.66f / (4.35f * up.Length)), MatLib.Hex(0xf6dc8a));
                    tm.fontStyle = FontStyle.Bold; tm.gameObject.layer = MeshBatch.DetailLayer;
                }
                var c = Vector2.zero; foreach (var q in poly) c += q; c /= poly.Length;
                MosqueInfo.Add((mq.name, door, fwd, c, top));
            }
            mb0.Flush(MosqueRoot.transform, "Cami");
            mb1.Flush(MosqueRoot.transform, "CamiKit");
            mb2.Flush(MosqueRoot.transform, "CamiFar");
        }

        /// <summary>
        /// Tests: how far each mosque's nearest part (its ground outline at 9 points, collider boxes too) stays from the
        /// carriageway and the sidewalks, as the game drew them (0 = on them; at most 3 m is measured).
        /// </summary>
        public List<(string name, string part, float clear)> MosqueStreetClearance()
        {
            var res = new List<(string, string, float)>();
            var mk = Kit.Load("Mosque");
            float Clear(Vector2 p)
            {
                if (OnAsphalt(p, 3f) == false && !OnWalkPad(p, 3f)) return 3f;
                for (float d = 0; d < 3f; d += .1f)
                    if (OnAsphalt(p, d) || OnWalk(p) || (d > 0 && OnWalkPad(p, d))) return d;
                return 3f;
            }
            foreach (var (bi, mq, poly) in mosques)
            {
                float best = 3f; string which = "-";
                foreach (var p in mq.parts)
                {
                    if (mk == null || !mk.Parts.TryGetValue(p.p, out var kp)) continue;
                    var M = Matrix4x4.TRS(new Vector3(p.x, p.y, p.z), Quaternion.Euler(0, p.yaw, 0), new Vector3(p.sx, p.sy, p.sz)) * kp.local;
                    var b = kp.bounds;
                    for (int i = 0; i < 3; i++)
                        for (int k = 0; k < 3; k++)
                        {
                            var w = M.MultiplyPoint3x4(new Vector3(Mathf.Lerp(b.min.x, b.max.x, i / 2f), 0, Mathf.Lerp(b.min.z, b.max.z, k / 2f)));
                            float c = Clear(new Vector2(w.x, w.z)); if (c < best) { best = c; which = p.p; }
                        }
                }
                if (mq.boxes != null)
                    foreach (var bx in mq.boxes)
                        for (int i = -1; i <= 1; i += 2)
                            for (int k = -1; k <= 1; k += 2)
                            {
                                var w = Quaternion.Euler(0, bx.yaw, 0) * new Vector3(i * bx.sx / 2, 0, k * bx.sz / 2);
                                float c = Clear(new Vector2(bx.x + w.x, bx.z + w.z)); if (c < best) { best = c; which = "box " + bx.kind; }
                            }
                res.Add((mq.name, which, best));
            }
            return res;
        }

        bool InMosqueYard(Vector2 p) { foreach (var (c, r) in yardBlocks) if ((p - c).sqrMagnitude < r * r) return true; return false; }

        // ================================================================== shared
        /// <summary>Set by Build (kit in use): Facade records the street sides of the blocks for the front gardens.</summary>
        bool RecordGardens;
        class GardenFace { public int bi; public Vector2 p0, p1, t, n; public bool shop; public Material wall; public Vector2? entrance; }
        readonly List<GardenFace> gardenFaces = new List<GardenFace>();
        readonly List<Vector2> benchSpots = new List<Vector2>();
        readonly List<Vector2[]> pitchPolys = new List<Vector2[]>();
        Material lampHeadM;
        GameObject extrasCols; bool extrasColsOn = true;

        bool OnCourt(Vector2 p) { foreach (var q in pitchPolys) if (RoadNet.Inside(q, p) || DistEdges(q, p) < 1f) return true; return false; }

        static float DistEdges(Vector2[] poly, Vector2 p)
        {
            float best = float.MaxValue;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                var a = poly[j]; var d = poly[i] - a; float l2 = d.sqrMagnitude;
                var q = l2 > 1e-8f ? a + d * Mathf.Clamp01(Vector2.Dot(p - a, d) / l2) : a;
                best = Mathf.Min(best, (p - q).sqrMagnitude);
            }
            return Mathf.Sqrt(best);
        }

        /// <summary>Minimum-area rectangle around a polygon: centre, unit long axis u, half long / short sides.</summary>
        static void MinRect(Vector2[] poly, out Vector2 c, out Vector2 u, out float hu, out float hv)
        {
            var h = Hull(poly);
            c = poly[0]; u = Vector2.right; hu = hv = 0; float best = float.MaxValue;
            for (int i = 0; i < h.Length; i++)
            {
                var d = h[(i + 1) % h.Length] - h[i]; float L = d.magnitude; if (L < 1e-4f) continue;
                var a = d / L; var b = new Vector2(-a.y, a.x);
                float u0 = float.MaxValue, u1 = float.MinValue, v0 = float.MaxValue, v1 = float.MinValue;
                foreach (var q in h) { float x = Vector2.Dot(q - h[i], a), y = Vector2.Dot(q - h[i], b); u0 = Mathf.Min(u0, x); u1 = Mathf.Max(u1, x); v0 = Mathf.Min(v0, y); v1 = Mathf.Max(v1, y); }
                float ar = (u1 - u0) * (v1 - v0);
                if (ar < best)
                {
                    best = ar; c = h[i] + a * ((u0 + u1) / 2) + b * ((v0 + v1) / 2);
                    if (u1 - u0 >= v1 - v0) { u = a; hu = (u1 - u0) / 2; hv = (v1 - v0) / 2; } else { u = b; hu = (v1 - v0) / 2; hv = (u1 - u0) / 2; }
                }
            }
        }

        /// <summary>Rotation whose local +x runs along d (2D) and +z to its left.</summary>
        static Quaternion AlongX(Vector2 d) => Quaternion.LookRotation(new Vector3(-d.y, 0, d.x));
        static Quaternion Facing(Vector2 f) => Quaternion.LookRotation(new Vector3(f.x, 0, f.y));

        // obstacles the extras keep clear of: tree trunks, poles, bins, signs, kiosks (vertical CamObstacles), stop
        // shelters, park benches, mosque yards; 8 m grid
        readonly List<(Vector2 c, float r)> obst = new List<(Vector2, float)>();
        readonly Dictionary<long, List<int>> obstGrid = new Dictionary<long, List<int>>();
        const float ObstCell = 8f;

        void AddObstacle(Vector2 c, float r)
        {
            int id = obst.Count; obst.Add((c, r));
            for (int x = Mathf.FloorToInt((c.x - r) / ObstCell); x <= Mathf.FloorToInt((c.x + r) / ObstCell); x++)
                for (int z = Mathf.FloorToInt((c.y - r) / ObstCell); z <= Mathf.FloorToInt((c.y + r) / ObstCell); z++)
                {
                    if (!obstGrid.TryGetValue(CellKey(x, z), out var l)) obstGrid[CellKey(x, z)] = l = new List<int>();
                    l.Add(id);
                }
        }

        bool ObstacleNear(Vector2 p, float r)
        {
            for (int x = Mathf.FloorToInt((p.x - r) / ObstCell); x <= Mathf.FloorToInt((p.x + r) / ObstCell); x++)
                for (int z = Mathf.FloorToInt((p.y - r) / ObstCell); z <= Mathf.FloorToInt((p.y + r) / ObstCell); z++)
                    if (obstGrid.TryGetValue(CellKey(x, z), out var l))
                        foreach (int i in l) { var (c, rr) = obst[i]; float d = rr + r; if ((c - p).sqrMagnitude < d * d) return true; }
            return false;
        }

        void BuildObstacles(Mission mission)
        {
            obst.Clear(); obstGrid.Clear();
            foreach (var t in CityBuilder.TreeCanopies) AddObstacle(new Vector2(t.x, t.y), .4f);   // trunk
            foreach (var (a, b, r) in CamObstacles.Segments)
                if (a.y < .5f && Mathf.Abs(a.x - b.x) < .01f && Mathf.Abs(a.z - b.z) < .01f)          // things standing on the ground
                    AddObstacle(new Vector2(a.x, a.z), r >= 1f ? r + .55f : Mathf.Min(r, .45f));       // kiosks: their 2.6 x 2 m box
            foreach (var p in benchSpots) AddObstacle(p, 1.1f);
            foreach (var yb in yardBlocks) AddObstacle(yb.c, yb.r);
            if (mission != null)
                foreach (var s in mission.Stops)
                {   // shelter x 0 … 4.2 along the kerb, z −1.5 … 0.5 (StopModel), the sign pole at x −0.4
                    var T = new Vector2(s.fz, -s.fx); var F = new Vector2(s.fx, s.fz); var o = new Vector2(s.sx, s.sz);
                    for (float x = .3f; x <= 4.2f; x += 1.3f) AddObstacle(o + T * x - F * .6f, 1.1f);
                    AddObstacle(o - T * .4f + F * .9f, .3f);
                }
        }

        bool OnWalkPad(Vector2 p, float r)
        {
            if (OnWalk(p)) return true;
            return OnWalk(p + new Vector2(r, 0)) || OnWalk(p - new Vector2(r, 0)) || OnWalk(p + new Vector2(0, r)) || OnWalk(p - new Vector2(0, r));
        }

        /// <summary>Open ground for a park object of radius r: no building, carriageway, sidewalk, turning circle or obstacle.</summary>
        bool GroundFree(Vector2 p, float r) => !InsideBuildingPad(p, r + .3f) && !OnAsphalt(p, r + .2f) && !OnWalkPad(p, r + .15f) && !InTurningCircle(p) && !ObstacleNear(p, r) && Map.InPlay(p, -2f);

        Kit parkKit, gardenKit; Kit.Palette parkPal, gardenPal;
        MeshBatch parkNear, parkAlways, gardenNear;
        CellMeshes parkCells, gardenCells;
        Material rubberM, courtGreenM, courtBlueM, netM, flowerM;
        readonly Material[] playCols = new Material[4];

        /// <summary>
        /// Parks and front gardens (whole-neighbourhood map, play mode, the Blender kits in use). Called by Game after the
        /// stops are built (they keep clear of shelters and kiosks) and before the parked cars.
        /// </summary>
        public void BuildExtras(Mission mission)
        {
            if (kit == null || !Game.OsmBig || !Application.isPlaying) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            parkKit = Kit.Load("ParkKit"); gardenKit = Kit.Load("GardenKit");
            BuildObstacles(mission);
            parkCells = gardenCells = cells;   // the city's own cell meshes (flushed below): ground shares their buckets
            extrasCols = new GameObject("ExtrasColliders"); extrasCols.transform.SetParent(transform, false);
            float tParks = 0;
            try
            {
                if (parkKit != null) BuildParks(); else Debug.LogWarning("[SariDolmus] ParkKit.fbx missing: no playgrounds");
                tParks = (float)clock.Elapsed.TotalMilliseconds;
                if (gardenKit != null) BuildGardens(); else Debug.LogWarning("[SariDolmus] GardenKit.fbx missing: no front gardens");
            }
            finally
            {   // ground (rubber, courts, garden grass): always built, in the city's cell meshes (Build left them unflushed)
                cells.Flush(transform, "Osm");
            }
            Debug.Log($"[SariDolmus] extras: mosques={mosques.Count} parts={MosqueParts} (missing {MosqueMissing}); playgrounds={Playgrounds} (made-up {VirtualPlaygrounds}) play items={PlayItems} pitches={Pitches} park lamps={ParkLamps} fitness={FitItems}; " +
                      $"garden buildings={GardenBuildings} wall bays={WallBays} gates={WallGates} car gates={CarGates} returns={WallReturns} hedges={Hedges} beds={Flowerbeds} colliders={ExtraColliders}; parks {tParks:F0} ms, total {clock.Elapsed.TotalMilliseconds:F0} ms");
        }

        void Update()
        {
            // the kit (and with it every park fence and garden wall) is never shown on Düşük: no invisible walls there
            if (extrasCols == null) return;
            bool want = QualityMenu.KitRadius > 0;
            if (want != extrasColsOn) { extrasColsOn = want; extrasCols.SetActive(want); }
        }

        void WallCollider(Vector2 a, Vector2 b, float h, float thick)
        {
            var d = b - a; float len = d.magnitude; if (len < .05f) return;
            var go = new GameObject("Duvar"); go.transform.SetParent(extrasCols.transform, false);
            var m = (a + b) / 2;
            go.transform.SetPositionAndRotation(new Vector3(m.x, h / 2, m.y), AlongX(d / len));
            go.AddComponent<BoxCollider>().size = new Vector3(len, h, thick);
            ExtraColliders++;
        }

        /// <summary>Clockwise-from-above ground triangles of a polygon at height y (CellMeshes, 6 m texture tiles).</summary>
        void GroundPoly(CellMeshes cm, Vector2[] poly, float y, Material m)
        {
            var p = poly; if (RoadNet.SignedArea(p) < 0) { p = (Vector2[])poly.Clone(); System.Array.Reverse(p); }
            var tris = RoadNet.Triangulate(p);
            for (int k = 0; k + 2 < tris.Count; k += 3)
            {
                Vector2 p0 = p[tris[k]], p1 = p[tris[k + 1]], p2 = p[tris[k + 2]];
                cm.Tri(m, V(p0, y), V(p2, y), V(p1, y), UvW(p0, 6f), UvW(p2, 6f), UvW(p1, 6f));
            }
        }

        /// <summary>Tests: extras laid out (whole map).</summary>
        public int Playgrounds, VirtualPlaygrounds, PlayItems, Pitches, ParkLamps, FitItems, ExtraColliders;
        public int GardenBuildings, WallBays, WallGates, CarGates, WallReturns, Hedges, Flowerbeds;
        /// <summary>Tests: playgrounds and pitches (kind, centre, long axis, half sides).</summary>
        public readonly List<(string kind, Vector2 c, Vector2 u, float hu, float hv)> ParkInfo = new List<(string, Vector2, Vector2, float, float)>();
        /// <summary>Tests: front garden walls (piece: building, start, end, outward normal, type).</summary>
        public readonly List<(int bi, Vector2 a, Vector2 b, Vector2 n, int type)> GardenInfo = new List<(int, Vector2, Vector2, Vector2, int)>();

        // ================================================================== parks
        readonly List<Vector2[]> fenced = new List<Vector2[]>();   // playgrounds and courts (+ their fences): gardens keep out
        readonly PolyGrid fencedGrid = new PolyGrid();
        void AddFenced(Vector2[] p) { fenced.Add(p); fencedGrid.Add(p); }

        static bool PartCasts(string role) => role != "PNet" && role != "PLine" && role != "PRubber" && role != "PCourt" && role != "PSand" && role != "PLamp";

        void ParkPart(string name, Vector2 at, float y, Quaternion rot, Vector3? scale = null, MeshBatch mb = null)
        {
            parkKit.Add(mb ?? parkNear, name, Matrix4x4.TRS(V(at, y), rot, scale ?? Vector3.one), parkPal, detail: mb == null, castFor: PartCasts);
        }

        void BuildParks()
        {
            ParkRoot = new GameObject("OsmParks"); ParkRoot.transform.SetParent(transform, false);
            parkNear = new MeshBatch { Lazy = true, Band = 1 };
            parkAlways = new MeshBatch { Lazy = true };
            rubberM = MatLib.Flat(MatLib.Hex(0xb5523f), .05f); rubberM.name = "Rubber";
            courtGreenM = MatLib.Flat(MatLib.Hex(0x3f8a46), .08f); courtGreenM.name = "CourtGreen";
            courtBlueM = MatLib.Flat(MatLib.Hex(0x2f6f8a), .25f); courtBlueM.name = "CourtBlue";
            netM = NetMaterial();
            int[] cols = { 0xd8342c, 0xf2b705, 0x1f6fc0, 0x2e9a4a };
            for (int i = 0; i < 4; i++) playCols[i] = MatLib.Flat(MatLib.Hex(cols[i]), .45f);
            parkPal = new Kit.Palette(parkKit, MatLib.Flat(MatLib.Hex(0x9ea4a8), .4f, .7f));
            parkPal["PPlastic"] = MatLib.Flat(MatLib.Hex(0xf6c324), .55f);
            parkPal["PSteel"] = metalM;
            parkPal["PWhite"] = MatLib.Flat(MatLib.Hex(0xf4f4f0), .4f);
            parkPal["PDark"] = darkM;
            parkPal["PWood"] = MatLib.Flat(MatLib.Hex(0x8a5a35), .3f);
            parkPal["PConcrete"] = MatLib.Flat(MatLib.Hex(0xb8b4aa), .1f);
            parkPal["PSand"] = MatLib.Flat(MatLib.Hex(0xe2cf9f), .02f);
            parkPal["PRubber"] = rubberM;
            parkPal["PCourt"] = courtGreenM;
            parkPal["PNet"] = netM;
            parkPal["PLine"] = paint;
            parkPal["PLamp"] = lampHeadM != null ? lampHeadM : MatLib.Emissive(Color.white, MatLib.Hex(0xfff3c8), .4f);
            ParkColours(0);

            // 1) playgrounds of the map
            var pgPolys = new List<Vector2[]>();
            for (int i = 0; i < Map.areas.Length; i++)
            {
                var a = Map.areas[i]; if (a.kind != "playground") continue;
                var poly = MapData.Poly(a.pts); if (poly.Length < 3) continue;
                if (RoadNet.SignedArea(poly) < 0) System.Array.Reverse(poly);
                pgPolys.Add(poly);
                Playground(poly, i, -1);
                Playgrounds++;
            }
            // 2) pitches
            for (int i = 0; i < Map.areas.Length; i++)
            {
                var a = Map.areas[i]; if (a.kind != "pitch") continue;
                var poly = MapData.Poly(a.pts); if (poly.Length < 3) continue;
                if (RoadNet.SignedArea(poly) < 0) System.Array.Reverse(poly);
                Pitch(poly, i, a.name);
            }
            // 3) parks: a made-up playground in the big ones without one, lamps, some outdoor fitness
            for (int i = 0; i < Map.areas.Length; i++)
            {
                var a = Map.areas[i]; if (a.kind != "park") continue;
                var poly = MapData.Poly(a.pts); if (poly.Length < 3) continue;
                if (RoadNet.SignedArea(poly) < 0) System.Array.Reverse(poly);
                float area = RoadNet.SignedArea(poly);
                MinRect(poly, out var c, out var u, out var hu, out var hv);
                bool hasPg = false;
                foreach (var pg in pgPolys) { var pc = Vector2.zero; foreach (var q in pg) pc += q; pc /= pg.Length; if (RoadNet.Inside(poly, pc)) hasPg = true; }
                string nm = a.name ?? "";
                bool kids = nm.IndexOf("Çocuk", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (!hasPg && (area >= 1000 && hv * 2 >= 15 || kids))
                {
                    var rect = FindSpot(poly, c, u, hu, hv, 6f, 5f, true) ?? FindSpot(poly, c, u, hu, hv, 4.5f, 3.5f, true);
                    if (rect != null) { Playground(rect, 10000 + i, 2); Playgrounds++; VirtualPlaygrounds++; }
                }
                if (area >= 1500) ParkLampRing(poly, i);
                if (area >= 3000)
                {
                    var spot = FindSpot(poly, c, u, hu, hv, 4f, 2f, false);
                    if (spot != null)
                    {
                        var sc = (spot[0] + spot[2]) / 2; var su = (spot[1] - spot[0]).normalized;
                        string[] fit = { "Park_FitWalker", "Park_FitBars", "Park_FitWalker" };
                        for (int k = 0; k < 3; k++)
                        {
                            var p = sc + su * ((k - 1) * 2.6f);
                            if (!GroundFree(p, 1f)) continue;
                            ParkPart(fit[k], p, .02f, AlongX(su)); FitItems++;
                            AddObstacle(p, 1.2f);
                        }
                        AddFenced(spot);
                    }
                }
            }
            parkNear.Flush(ParkRoot.transform, "ParkKit");
            parkAlways.Flush(ParkRoot.transform, "ParkLines");
        }

        void ParkColours(int seed)
        {
            int r = (int)(MatLib.Hash(seed, 1, 8181) * 4);
            string[] roles = { "PPaintA", "PPaintB", "PPaintC", "PPaintD" };
            for (int k = 0; k < 4; k++) parkPal[roles[k]] = playCols[(k + r) % 4];
        }

        /// <summary>
        /// A free rectangle (half sides ha × hb, + 1 m margin) inside a park, axis u, as close to a road as possible
        /// (playgrounds sit by the entrance), away from trees and benches. Null when none fits.
        /// </summary>
        Vector2[] FindSpot(Vector2[] poly, Vector2 c, Vector2 u, float hu, float hv, float ha, float hb, bool nearRoad)
        {
            var v = new Vector2(-u.y, u.x);
            Vector2[] best = null; float bestScore = float.MaxValue;
            for (float a = -hu + ha + 1; a <= hu - ha - 1 + 1e-3f; a += 2.5f)
                for (float b = -hv + hb + 1; b <= hv - hb - 1 + 1e-3f; b += 2.5f)
                {
                    var q = c + u * a + v * b;
                    bool ok = RoadNet.Inside(poly, q) && DistEdges(poly, q) >= Mathf.Min(ha, hb) + 1f && !ObstacleNear(q, Mathf.Min(ha, hb) * .7f)
                              && !InFenced(q, Mathf.Max(ha, hb) + 2f);
                    // no tree, bench or pole inside the rectangle (cheap), then its corners and sides on open park ground
                    for (float x = -ha - .5f; ok && x <= ha + .5f; x += 1.5f)
                        for (float y = -hb - .5f; ok && y <= hb + .5f; y += 1.5f)
                            if (ObstacleNear(q + u * x + v * y, .3f)) ok = false;
                    for (int k = 0; ok && k < 9; k++)
                    {
                        var p = q + u * ((k % 3 - 1) * (ha + 1)) + v * ((k / 3 - 1) * (hb + 1));
                        if (!RoadNet.Inside(poly, p) || !GroundFree(p, .2f)) ok = false;
                    }
                    if (!ok) continue;
                    float score;
                    if (nearRoad) { var e = Net.Nearest(q, out _, out float lat); score = e == null ? 1e6f : Mathf.Abs(lat) - e.width / 2; }
                    else score = (q - c).magnitude;
                    score += MatLib.Hash(Mathf.RoundToInt(q.x), Mathf.RoundToInt(q.y), 8282) * .8f;
                    if (score < bestScore) { bestScore = score; best = new[] { q - u * ha - v * hb, q + u * ha - v * hb, q + u * ha + v * hb, q - u * ha + v * hb }; }
                }
            return best;
        }

        struct PlayItem { public string part; public float r, off; public Vector3 scale; }
        static PlayItem Item(string p, float r, float off = 0, float s = 1) => new PlayItem { part = p, r = r, off = off, scale = new Vector3(s, 1, s) };

        /// <summary>
        /// A playground (poly CCW): rubber ground, low colourful fence with a gate on the side nearest a road, play
        /// equipment by size (1.5 m clear of the fence where it fits, 1.5 m apart), benches / bins / lamps outside the
        /// gate side. group −1 = by area.
        /// </summary>
        void Playground(Vector2[] poly, int seed, int group)
        {
            float A = RoadNet.SignedArea(poly);
            MinRect(poly, out var c, out var u, out var hu, out var hv);
            var v = new Vector2(-u.y, u.x);
            ParkColours(seed);
            GroundPoly(parkCells, poly, .0125f, rubberM);
            AddFenced(poly);
            ParkInfo.Add(("playground", c, u, hu, hv));
            if (group < 0) group = A < 60 ? 0 : A < 150 ? 1 : A < 500 ? 2 : 3;
            // fence and gate
            int gateEdge = -1; float gateD = float.MaxValue;
            if (group > 0)
                for (int i = 0; i < poly.Length; i++)
                {
                    Vector2 a = poly[i], b = poly[(i + 1) % poly.Length]; if ((b - a).magnitude < 2.6f) continue;
                    var m = (a + b) / 2; var e = Net.Nearest(m, out _, out float lat);
                    float d = e == null ? 1e6f : Mathf.Abs(lat) - e.width / 2;
                    if (d < gateD) { gateD = d; gateEdge = i; }
                }
            Vector2 gatePos = c, gateOut = -v;
            if (group > 0)
                for (int i = 0; i < poly.Length; i++)
                {
                    Vector2 a = poly[i], b = poly[(i + 1) % poly.Length]; float len = (b - a).magnitude; if (len < .3f) continue;
                    var t = (b - a) / len; var n = RoadNet.Right(t);
                    if (i == gateEdge)
                    {
                        float g = len / 2;
                        gatePos = a + t * g; gateOut = n;
                        if (FenceFree(gatePos)) ParkPart("Park_FenceGate", gatePos, .0125f, AlongX(t), mb: null);
                        FenceRun(a, t, n, 0, g - .6f, false);
                        FenceRun(a, t, n, g + .6f, len, true);
                    }
                    else FenceRun(a, t, n, 0, len, true);
                }
            // equipment
            var items = new List<PlayItem>();
            float h1 = MatLib.Hash(seed, 3, 8181);
            var tower = Item("Park_PlayTower", 2.75f, 1.0f); var swing = Item("Park_Swing", 2.1f); var seesaw = Item("Park_Seesaw", 1.7f);
            var spring = Item("Park_SpringRider", .75f); var round = Item("Park_Roundabout", 1.15f); var sand = Item("Park_Sandpit", 1.8f, 0, 2.6f);
            if (group == 0) { items.Add(spring); items.Add(spring); items.Add(Item("Park_Bench", 1f)); }
            else if (group == 1) { items.Add(h1 < .5f ? tower : swing); items.Add(seesaw); items.Add(spring); items.Add(spring); }
            else if (group == 2) { items.Add(tower); items.Add(swing); items.Add(seesaw); items.Add(round); items.Add(sand); items.Add(spring); items.Add(spring); }
            else { items.Add(tower); items.Add(swing); items.Add(swing); items.Add(seesaw); items.Add(round); items.Add(sand); items.Add(spring); items.Add(spring); }
            var placed = new List<(Vector2 p, float r)>();
            float margin = group >= 2 ? 1.2f : .6f;
            for (int k = 0; k < items.Count; k++)
            {
                var it = items[k];
                bool alongU = MatLib.Hash(seed, 10 + k, 8181) < .5f || it.r > 2f;   // big pieces along the long side
                var ax = alongU ? u : v; if (MatLib.Hash(seed, 20 + k, 8181) < .5f) ax = -ax;
                Vector2 best = Vector2.zero; float bestS = float.MinValue; bool found = false;
                for (float a = -hu; a <= hu; a += .6f)
                    for (float b = -hv; b <= hv; b += .6f)
                    {
                        var q = c + u * a + v * b;
                        if (!RoadNet.Inside(poly, q) || DistEdges(poly, q) < it.r + margin) continue;
                        bool ok = true;
                        foreach (var (pp, rr) in placed) if ((pp - q).magnitude < rr + it.r + 1.2f) { ok = false; break; }
                        if (!ok || ObstacleNear(q, it.r * .8f) || InsideBuildingPad(q, it.r) || OnAsphalt(q, it.r) || OnWalk(q)) continue;
                        float s = placed.Count == 0 ? -(q - c).magnitude : float.MaxValue;
                        foreach (var (pp, rr) in placed) s = Mathf.Min(s, (pp - q).magnitude - rr);
                        if (placed.Count > 0) s -= .25f * (q - c).magnitude;
                        s += MatLib.Hash(Mathf.RoundToInt(q.x * 3), Mathf.RoundToInt(q.y * 3), 8383) * .5f;
                        if (s > bestS) { bestS = s; best = q; found = true; }
                    }
                if (!found) continue;
                placed.Add((best, it.r));
                ParkPart(it.part, best - ax * it.off, .0125f, AlongX(ax), it.scale);
                PlayItems++;
            }
            foreach (var (pp, rr) in placed) AddObstacle(pp, rr * .8f);
            if (group == 0) return;
            // benches (facing the play area), a bin by every second, outside the gate side (inside when there is no room)
            var gt = new Vector2(gateOut.y, -gateOut.x);
            int nb = group >= 2 ? 3 : 2, made = 0;
            for (int k = 0; k < 6 && made < nb; k++)
            {
                float along = (k % 2 == 0 ? 1 : -1) * (1.9f + (k / 2) * 2.5f);
                foreach (float o in new[] { 1.3f, -1.1f })
                {
                    var p = gatePos + gt * along + gateOut * o;
                    if (o < 0 && (!RoadNet.Inside(poly, p) || ObstacleNear(p, .9f))) continue;
                    if (o > 0 && !GroundFree(p, .9f)) continue;
                    ParkPart("Park_Bench", p, o > 0 ? .02f : .0125f, Facing(-gateOut));
                    AddObstacle(p, 1f); made++;
                    if (made % 2 == 1)
                    {
                        var pb = p + gt * Mathf.Sign(along) * 1.35f;
                        if ((o > 0 ? GroundFree(pb, .3f) : !ObstacleNear(pb, .3f))) { ParkPart("Park_Bin", pb, o > 0 ? .02f : .0125f, Facing(-gateOut)); AddObstacle(pb, .4f); }
                    }
                    break;
                }
            }
            // lamps at two corners, just outside the fence
            int lamps = 0;
            for (int i = 0; i < poly.Length && lamps < (group >= 2 ? 2 : 1); i++)
            {
                int j = (i * 2 + (int)(MatLib.Hash(seed, 5, 8181) * poly.Length)) % poly.Length;
                Vector2 pv = poly[(j - 1 + poly.Length) % poly.Length], p0 = poly[j], pn = poly[(j + 1) % poly.Length];
                var bis = (RoadNet.Right((p0 - pv).normalized) + RoadNet.Right((pn - p0).normalized)).normalized;
                var p = p0 + bis * .9f;
                if (!GroundFree(p, .35f)) continue;
                ParkPart("Park_Lamp", p, .02f, Quaternion.identity); AddObstacle(p, .4f); lamps++; ParkLamps++;
            }
            // outdoor fitness beside the big ones
            if (group == 3)
                for (int i = 0, f = 0; i < poly.Length && f < 3; i++)
                {
                    if (i == gateEdge) continue;
                    Vector2 a = poly[i], b = poly[(i + 1) % poly.Length]; float len = (b - a).magnitude; if (len < 6) continue;
                    var t = (b - a) / len; var n = RoadNet.Right(t);
                    var p = (a + b) / 2 + n * 3f;
                    if (!GroundFree(p, 1.1f)) continue;
                    ParkPart(f == 1 ? "Park_FitBars" : "Park_FitWalker", p, .02f, AlongX(t)); AddObstacle(p, 1.2f); f++; FitItems++;
                }
        }

        bool FenceFree(Vector2 p) => !InsideBuildingPad(p, .2f) && !OnAsphalt(p, .3f) && !OnWalk(p) && !InTurningCircle(p) && !ObstacleNear(p, .05f);

        /// <summary>Low playground fence from a + t·s0 to a + t·s1 (2 m panels, a post at each run start), one collider per run.</summary>
        void FenceRun(Vector2 a, Vector2 t, Vector2 n, float s0, float s1, bool postAtEnd)
        {
            float L = s1 - s0; if (L < .3f) return;
            int segs = Mathf.Max(1, Mathf.RoundToInt(L / 2f)); float sl = L / segs;
            float runStart = -1;
            for (int k = 0; k <= segs; k++)
            {
                bool ok = k < segs && FenceFree(a + t * (s0 + sl * (k + .5f))) && FenceFree(a + t * (s0 + sl * k)) && FenceFree(a + t * (s0 + sl * (k + 1)));
                if (ok)
                {
                    if (runStart < 0) { runStart = s0 + sl * k; ParkPart("Park_FencePost", a + t * runStart, .0125f, AlongX(t)); }
                    // the panel's post is at its local x = -1: local x runs along -t, so that post closes its far end
                    ParkPart("Park_Fence", a + t * (s0 + sl * (k + .5f)), .0125f, AlongX(-t), new Vector3(sl / 2f, 1, 1));
                }
                else if (runStart >= 0)
                {
                    WallCollider(a + t * runStart, a + t * (s0 + sl * k), 1f, .12f);
                    runStart = -1;
                }
            }
        }

        /// <summary>Lamps around the inside of a big park, every ~25 m, 3 m in from the edge.</summary>
        void ParkLampRing(Vector2[] poly, int seed)
        {
            int made = 0;
            for (int i = 0; i < poly.Length && made < 12; i++)
            {
                Vector2 a = poly[i], b = poly[(i + 1) % poly.Length]; float len = (b - a).magnitude; if (len < 10) continue;
                var t = (b - a) / len; var inward = -RoadNet.Right(t);
                for (float s = 8 + MatLib.Hash(seed, i, 8484) * 8; s < len - 6 && made < 12; s += 25)
                {
                    var p = a + t * s + inward * 3f;
                    if (!RoadNet.Inside(poly, p) || !GroundFree(p, .4f)) continue;
                    if (InFenced(p, 1.5f)) continue;
                    ParkPart("Park_Lamp", p, .02f, Quaternion.identity); AddObstacle(p, .4f); made++; ParkLamps++;
                }
            }
        }

        // ---------- sports pitches ----------
        void Pitch(Vector2[] poly, int index, string name)
        {
            float A = RoadNet.SignedArea(poly);
            MinRect(poly, out var c, out var u, out var hu, out var hv);
            var v = new Vector2(-u.y, u.x);
            float ratio = hu / Mathf.Max(.1f, hv);
            string nm = (name ?? "").ToLowerInvariant();
            string kind = nm.Contains("basket") ? "basketball"
                        : A >= 600 && ratio >= 1.25f && ratio <= 2.1f ? "soccer"
                        : A >= 250 && A < 600 && ratio >= 1.4f && ratio <= 2.3f ? "tennis"
                        : A >= 80 && A < 250 ? "basketball" : null;
            if (kind == null) return;   // chess tables, tiny unnamed bits
            Pitches++;
            ParkInfo.Add((kind, c, u, hu, hv));
            AddFenced(new[] { c - u * (hu + 1.5f) - v * (hv + 1.5f), c + u * (hu + 1.5f) - v * (hv + 1.5f), c + u * (hu + 1.5f) + v * (hv + 1.5f), c - u * (hu + 1.5f) + v * (hv + 1.5f) });
            GroundPoly(parkCells, poly, .0125f, kind == "tennis" ? courtBlueM : courtGreenM);
            float lu = hu - .5f, lv = hv - .5f;
            void Line(Vector2 a, Vector2 b) { var d = b - a; float l = d.magnitude; if (l < .05f) return; parkKit.Add(parkAlways, "Park_Line", Matrix4x4.TRS(V((a + b) / 2, .0125f), AlongX(d / l), new Vector3(l, 1, .08f)), parkPal); }
            Vector2 P(float a, float b) => c + u * a + v * b;
            if (kind == "tennis")
            {   // a doubles court of real size where it fits, scaled down where it does not
                float L = Mathf.Min(11.885f, lu), W = Mathf.Min(5.485f, lv), k = L / 11.885f, sw = W > 4.5f ? W - 1.37f : W;
                Line(P(-L, -W), P(L, -W)); Line(P(-L, W), P(L, W)); Line(P(-L, -W), P(-L, W)); Line(P(L, -W), P(L, W));
                if (sw < W) { Line(P(-L, -sw), P(L, -sw)); Line(P(-L, sw), P(L, sw)); }
                float sv = 6.4f * k;
                Line(P(-sv, -sw), P(-sv, sw)); Line(P(sv, -sw), P(sv, sw)); Line(P(-sv, 0), P(sv, 0));
                // net: the wire fence panel at a third of its height, posts at both ends
                var nr = AlongX(v);
                ParkPart("Park_WireFence", c, .0125f, nr, new Vector3((2 * W + 1f) / 3f, .31f, 1));
                ParkPart("Park_WirePost", c - v * (W + .5f), .0125f, nr, new Vector3(1, .35f, 1));
                ParkPart("Park_WirePost", c + v * (W + .5f), .0125f, nr, new Vector3(1, .35f, 1));
            }
            else
            {
                Line(P(-lu, -lv), P(lu, -lv)); Line(P(-lu, lv), P(lu, lv)); Line(P(-lu, -lv), P(-lu, lv)); Line(P(lu, -lv), P(lu, lv));
                Line(P(0, -lv), P(0, lv));
                float cr = Mathf.Min(kind == "soccer" ? 3f : 1.8f, lv * .45f);
                for (int i = 0; i < 16; i++)
                {
                    float a0 = i * Mathf.PI / 8, a1 = (i + 1) * Mathf.PI / 8;
                    Line(c + (u * Mathf.Cos(a0) + v * Mathf.Sin(a0)) * cr, c + (u * Mathf.Cos(a1) + v * Mathf.Sin(a1)) * cr);
                }
                foreach (int s in new[] { -1, 1 })
                {
                    float bd = kind == "soccer" ? Mathf.Min(4f, lu * .25f) : Mathf.Min(4.2f, lu * .35f), bw = kind == "soccer" ? Mathf.Min(lv * .6f, 6f) : Mathf.Min(lv * .55f, 2.45f);
                    Line(P(s * lu, -bw), P(s * (lu - bd), -bw)); Line(P(s * lu, bw), P(s * (lu - bd), bw)); Line(P(s * (lu - bd), -bw), P(s * (lu - bd), bw));
                    // goal mouth / hoop board (+z) towards the middle; the net / pole behind must not stand on a sidewalk or
                    // the road (OSM courts often reach the street): moved in along the court until it is clear
                    float back = kind == "soccer" ? 1.1f : 1.2f, at = kind == "soccer" ? lu : lu - 1.2f;
                    for (int k = 0; k < 8 && (OnWalkPad(P(s * (at + back), 0), .7f) || OnAsphalt(P(s * (at + back), 0), .7f) || InsideBuildingPad(P(s * (at + back), 0), .3f)); k++) at -= .5f;
                    ParkPart(kind == "soccer" ? "Park_Goal" : "Park_Hoop", P(s * at, 0), .0125f, Facing(-u * s));
                }
            }
            // wire fence 1 m outside the court, 3 m panels, a gate in the long side nearest a road
            float fu = hu + 1f, fv = hv + 1f;
            Vector2[] corner = { P(-fu, -fv), P(fu, -fv), P(fu, fv), P(-fu, fv) };
            int gateSide = -1; float gd = float.MaxValue;
            for (int i = 0; i < 4; i += 2)
            {   // the two long sides (0: -v, 2: +v)
                var m = (corner[i] + corner[i + 1]) / 2; var e = Net.Nearest(m, out _, out float lat);
                float d = e == null ? 1e6f : Mathf.Abs(lat) - e.width / 2; if (d < gd) { gd = d; gateSide = i; }
            }
            for (int i = 0; i < 4; i++)
            {
                Vector2 a = corner[i], b = corner[(i + 1) % 4]; float len = (b - a).magnitude;
                var t = (b - a) / len; var n = RoadNet.Right(t);
                if (i == gateSide)
                {
                    float g = len / 2 + (MatLib.Hash(index, 7, 8585) - .5f) * len * .4f;
                    var gp = a + t * g;
                    if (GroundFree(gp, .2f) || FenceFree(gp)) ParkPart("Park_WireGate", gp, .0125f, AlongX(t));
                    WireRun(a, t, 0, g - .65f);
                    WireRun(a, t, g + .65f, len);
                }
                else WireRun(a, t, 0, len);
            }
        }

        void WireRun(Vector2 a, Vector2 t, float s0, float s1)
        {
            float L = s1 - s0; if (L < .3f) return;
            int segs = Mathf.Max(1, Mathf.RoundToInt(L / 3f)); float sl = L / segs;
            float runStart = -1;
            for (int k = 0; k <= segs; k++)
            {
                bool ok = k < segs && FenceFree(a + t * (s0 + sl * (k + .5f))) && FenceFree(a + t * (s0 + sl * k)) && FenceFree(a + t * (s0 + sl * (k + 1)));
                if (ok)
                {
                    if (runStart < 0) { runStart = s0 + sl * k; ParkPart("Park_WirePost", a + t * runStart, .0125f, AlongX(t)); }
                    ParkPart("Park_WireFence", a + t * (s0 + sl * (k + .5f)), .0125f, AlongX(-t), new Vector3(sl / 3f, 1, 1));
                }
                else if (runStart >= 0) { WallCollider(a + t * runStart, a + t * (s0 + sl * k), 3f, .1f); runStart = -1; }
            }
        }

        /// <summary>
        /// Wire mesh / goal net: grey diamonds cut out (alpha clip, a variant the build keeps: BuildWindows' shader keep
        /// list has Lit + _ALPHATEST_ON with and without instancing). Smaller mips are dithered at the same coverage
        /// instead of averaged: an averaged mip turns the mesh into a solid grey sheet once alpha passes the cut-off.
        /// </summary>
        static Material NetMaterial()
        {
            const int N = 64;   // one texture = 1 m (the kit's UVs are in metres): 8 diamonds across
            var t = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, anisoLevel = 4, name = "WireMesh" };
            var col = new Color(.78f, .8f, .82f, 1f);
            var px = new Color[N * N]; int on = 0;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int a = (x + y) % 8, b = (x - y + 64) % 8;
                    bool wire = a == 0 || b == 0;
                    px[y * N + x] = wire ? col : new Color(col.r, col.g, col.b, 0f);
                    if (wire) on++;
                }
            t.SetPixels(px, 0);
            float cover = on / (float)(N * N) * .8f;
            for (int mip = 1, s = N / 2; mip < t.mipmapCount; mip++, s /= 2)
            {
                var mp = new Color[s * s];
                for (int y = 0; y < s; y++) for (int x = 0; x < s; x++)
                        mp[y * s + x] = new Color(col.r, col.g, col.b, MatLib.Hash(x, y, 9090 + mip) < cover ? 1f : 0f);
                t.SetPixels(mp, mip);
            }
            t.Apply(false, true);
            var m = MatLib.Make(Color.white, .3f, .6f, t);
            m.name = "WireNet";
            m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", .5f); m.EnableKeyword("_ALPHATEST_ON");
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            return m;
        }

        // ================================================================== front gardens
        class WallPiece { public RoadNet.Edge e; public int side, bi, type; public float s0, s1, gap; public bool mosque, joinStart, joinEnd; public Material wall; public float? gateS; public string name; }
        static readonly string[] WallPart = { "Garden_WallRail", "Garden_WallStone", "Garden_WallSolid", "Garden_WallLow" };
        static readonly string[] PierPart = { "Garden_Pier", "Garden_PierStone", "Garden_Pier", "Garden_PierLow" };
        static readonly float[] WallH = { 1.5f, 1.6f, 1.6f, .55f };
        // placed wall segments (bays, returns) on an 8 m grid: new ones may not cross or touch other pieces'
        readonly List<(Vector2 a, Vector2 b, int piece)> wallSegs = new List<(Vector2, Vector2, int)>();
        readonly Dictionary<long, List<int>> wallGrid = new Dictionary<long, List<int>>();

        static float ProjectS(RoadNet.Edge e, Vector2 p, out float lat)
        {
            float best = float.MaxValue, bs = 0; lat = 0;
            for (int k = 1; k < e.pts.Length; k++)
            {
                var a = e.pts[k - 1]; var d = e.pts[k] - a; float l2 = d.sqrMagnitude; if (l2 < 1e-8f) continue;
                float tt = Mathf.Clamp01(Vector2.Dot(p - a, d) / l2);
                var q = a + d * tt; float dist = (p - q).sqrMagnitude;
                if (dist < best) { best = dist; bs = e.cum[k - 1] + Mathf.Sqrt(l2) * tt; lat = Vector2.Dot(p - q, RoadNet.Right(d.normalized)); }
            }
            return bs;
        }

        static float SegDist(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            float Pd(Vector2 p, Vector2 s0, Vector2 s1) { var q = s1 - s0; float l2 = q.sqrMagnitude; var r = l2 > 1e-8f ? s0 + q * Mathf.Clamp01(Vector2.Dot(p - s0, q) / l2) : s0; return (p - r).magnitude; }
            float Cr(Vector2 o, Vector2 p, Vector2 q) => (p.x - o.x) * (q.y - o.y) - (p.y - o.y) * (q.x - o.x);
            if (Cr(a, b, c) * Cr(a, b, d) < 0 && Cr(c, d, a) * Cr(c, d, b) < 0) return 0;
            return Mathf.Min(Mathf.Min(Pd(a, c, d), Pd(b, c, d)), Mathf.Min(Pd(c, a, b), Pd(d, a, b)));
        }

        bool WallClash(Vector2 a, Vector2 b, int piece, float clear)
        {
            var mn = Vector2.Min(a, b) - Vector2.one * clear; var mx = Vector2.Max(a, b) + Vector2.one * clear;
            for (int x = Mathf.FloorToInt(mn.x / ObstCell); x <= Mathf.FloorToInt(mx.x / ObstCell); x++)
                for (int z = Mathf.FloorToInt(mn.y / ObstCell); z <= Mathf.FloorToInt(mx.y / ObstCell); z++)
                    if (wallGrid.TryGetValue(CellKey(x, z), out var l))
                        foreach (int i in l)
                        {
                            var w = wallSegs[i]; if (w.piece == piece) continue;
                            if (SegDist(a, b, w.a, w.b) < clear) return true;
                        }
            return false;
        }

        void AddWallSeg(Vector2 a, Vector2 b, int piece)
        {
            int id = wallSegs.Count; wallSegs.Add((a, b, piece));
            var mn = Vector2.Min(a, b); var mx = Vector2.Max(a, b);
            for (int x = Mathf.FloorToInt(mn.x / ObstCell); x <= Mathf.FloorToInt(mx.x / ObstCell); x++)
                for (int z = Mathf.FloorToInt(mn.y / ObstCell); z <= Mathf.FloorToInt(mx.y / ObstCell); z++)
                {
                    if (!wallGrid.TryGetValue(CellKey(x, z), out var l)) wallGrid[CellKey(x, z)] = l = new List<int>();
                    l.Add(id);
                }
        }

        readonly List<Vector2> gardenGates = new List<Vector2>();
        /// <summary>Tests: garden wall bays (and returns) with an end within r of p.</summary>
        public int GardenBaysNear(Vector2 p, float r) { int n = 0; foreach (var w in wallSegs) if ((w.a - p).sqrMagnitude < r * r || (w.b - p).sqrMagnitude < r * r) n++; return n; }
        /// <summary>Tests: distance from p to the nearest garden gate (pedestrian or car).</summary>
        public float GardenGateDist(Vector2 p) { float d = float.MaxValue; foreach (var g in gardenGates) d = Mathf.Min(d, (g - p).magnitude); return d; }

        bool InFenced(Vector2 p, float pad) => fencedGrid.InsidePad(p, pad);
        PolyGrid publicParks;
        bool InPublicPark(Vector2 p) => publicParks.Inside(p);

        /// <summary>Ground where a garden wall may stand: behind the sidewalk, clear of buildings (≥ 1.4 m), roads, parks, obstacles.</summary>
        bool WallFree(Vector2 p, float buildingPad) => !OnWalk(p) && !OnAsphalt(p, .35f) && !InsideBuildingPad(p, buildingPad) && !InTurningCircle(p)
                                                      && !ObstacleNear(p, .2f) && !InFenced(p, 1f) && !InPublicPark(p) && Map.InPlay(p, -2f);

        /// <summary>How far the garden reaches in from the wall (to the building, a sidewalk, a road …), at most 9 m.</summary>
        float GardenDepth(Vector2 p, Vector2 inward)
        {
            float d = 0;
            for (float s = .5f; s <= 9f; s += .5f)
            {
                var q = p + inward * s;
                if (InsideBuildingPad(q, .15f) || OnWalk(q) || OnAsphalt(q, .1f) || InFenced(q, .2f) || InPublicPark(q)) break;
                d = s;
            }
            return d;
        }

        void BuildGardens()
        {
            GardenRoot = new GameObject("OsmGardens"); GardenRoot.transform.SetParent(transform, false);
            gardenNear = new MeshBatch { Lazy = true, Band = 1 };
            flowerM = MatLib.Flat(MatLib.Hex(0xd9435b), .45f);
            gardenPal = new Kit.Palette(gardenKit, plainMats[0]);
            gardenPal["GStone"] = kitStone; gardenPal["GCoping"] = sill; gardenPal["GIron"] = frame;
            var hedge = MatLib.Make(new Color(.5f, .62f, .44f), .05f, 0f, grass.GetTexture("_BaseMap") as Texture2D, new Vector2(.5f, .5f));
            hedge.name = "GrassHedge";   // "Grass…": wet / snowy with the weather (Atmosphere)
            gardenPal["GLeaf"] = hedge; gardenPal["GSoil"] = hedge;   // soil under the flowers: hidden by the plants, one material less
            gardenPal["GFlower"] = flowerM; gardenPal["GPlate"] = blueM;
            // one plaster for every garden wall (the buildings' 16 colours made up to 16 extra draw calls per cell)
            gardenPal["GPaint"] = plainMats[2];
            publicParks = new PolyGrid();
            foreach (var a in Map.areas) if (a.kind == "park" || a.kind == "playground" || a.kind == "pitch" || a.kind == "cemetery") publicParks.Add(MapData.Poly(a.pts));

            // 1) candidate pieces per (street, side): the facade's projection on the street, ±3 m; shop fronts block
            var pieces = new Dictionary<(int, int), List<WallPiece>>();
            var blocks = new Dictionary<(int, int), List<(float, float)>>();
            void Candidate(int bi, Vector2 p0, Vector2 p1, Vector2 n, bool shop, Material wall, Vector2? gateAt, bool mosque, string name)
            {
                var mid = (p0 + p1) / 2;
                var e = Net.Nearest(mid + n * 9f, out _, out _);
                if (e == null) return;
                float sm = ProjectS(e, mid, out float latMid);
                int side = latMid >= 0 ? 1 : -1;
                RoadNet.PointAt(e, sm, out var et);
                var toRoad = -RoadNet.Right(et) * side;
                if (Vector2.Dot(n, toRoad) < .55f) return;                       // the facade does not face this street
                float off = e.width / 2 + SW + .3f, gap = Mathf.Abs(latMid) - off;
                float s0 = ProjectS(e, p0, out _), s1 = ProjectS(e, p1, out _); if (s0 > s1) { var tmp = s0; s0 = s1; s1 = tmp; }
                var key = (e.id, side);
                if (shop) { if (!blocks.TryGetValue(key, out var bl)) blocks[key] = bl = new List<(float, float)>(); bl.Add((s0 - .3f, s1 + .3f)); return; }
                if (gap < 1.5f) return;                                          // block at the sidewalk: no front garden
                float lo = Net.Nodes[e.a].radius + 2f, hi = e.len - Net.Nodes[e.b].radius - 2f;
                float a = Mathf.Max(lo, s0 - 3f), b = Mathf.Min(hi, s1 + 3f);
                if (b - a < 1.5f) return;
                float? gs = null;
                if (gateAt.HasValue) { float g = ProjectS(e, gateAt.Value, out _); if (g > a + 1.4f && g < b - 1.4f) gs = g; }
                if (!pieces.TryGetValue(key, out var list)) pieces[key] = list = new List<WallPiece>();
                float h = MatLib.Hash(bi, 1, 7373);
                int type = mosque ? 1 : gap < 3f ? (h < .6f ? 3 : 0) : gap < 8f ? (h < .45f ? 0 : h < .7f ? 1 : h < .85f ? 2 : 3) : (h < .55f ? 0 : 1);
                list.Add(new WallPiece { e = e, side = side, bi = bi, s0 = a, s1 = b, gap = gap, type = type, wall = wall, gateS = gs, mosque = mosque, name = name });
            }
            foreach (var f in gardenFaces)
                Candidate(f.bi, f.p0, f.p1, f.n, f.shop, f.wall, f.entrance ?? (Vector2?)((f.p0 + f.p1) / 2), false, Map.buildings[f.bi].name);
            foreach (var (bi, mq, poly) in mosques)
            {   // courtyard wall: stone + wrought iron along the mosque's street sides, the car gate in front of the portal
                Vector2? door = null; foreach (var mi in MosqueInfo) if (mi.name == mq.name) door = new Vector2(mi.door.x, mi.door.z);
                for (int i = 0; i < poly.Length; i++)
                {
                    Vector2 p0 = poly[i], p1 = poly[(i + 1) % poly.Length]; float len = (p1 - p0).magnitude; if (len < 4) continue;
                    var t = (p1 - p0) / len; var n = RoadNet.Right(t);
                    if (!FacesStreet((p0 + p1) / 2, n, out _)) continue;
                    bool doorSide = door.HasValue && Mathf.Abs(Vector2.Dot(door.Value - p0, n)) < 9f && Vector2.Dot(door.Value - p0, t) > -2 && Vector2.Dot(door.Value - p0, t) < len + 2;
                    Candidate(bi, p0, p1, n, false, null, doorSide ? door : (p0 + p1) / 2, true, null);
                }
            }
            // 2) per street side: sort, no overlaps (the earlier piece keeps the shared stretch), cut out shop fronts
            var final = new List<WallPiece>();
            foreach (var kv in pieces)
            {
                var list = kv.Value; list.Sort((x, y) => x.s0.CompareTo(y.s0));
                blocks.TryGetValue(kv.Key, out var bl);
                WallPiece prev = null;
                foreach (var p in list)
                {
                    if (prev != null && p.s0 < prev.s1) p.s0 = prev.s1;
                    if (p.s1 - p.s0 < 1.2f) continue;
                    // shop fronts on this street side cut the piece
                    var parts = new List<(float, float)> { (p.s0, p.s1) };
                    if (bl != null)
                        foreach (var (b0, b1) in bl)
                        {
                            var next = new List<(float, float)>();
                            foreach (var (x0, x1) in parts)
                            {
                                if (b1 <= x0 || b0 >= x1) { next.Add((x0, x1)); continue; }
                                if (b0 - x0 >= 1.2f) next.Add((x0, b0));
                                if (x1 - b1 >= 1.2f) next.Add((b1, x1));
                            }
                            parts = next;
                        }
                    foreach (var (x0, x1) in parts)
                    {
                        var q = new WallPiece { e = p.e, side = p.side, bi = p.bi, type = p.type, gap = p.gap, wall = p.wall, mosque = p.mosque, name = p.name, s0 = x0, s1 = x1 };
                        if (p.gateS.HasValue && p.gateS.Value > x0 + 1.4f && p.gateS.Value < x1 - 1.4f) q.gateS = p.gateS;
                        if (prev != null && prev.e == q.e && Mathf.Abs(prev.s1 - q.s0) < .05f) { prev.joinEnd = true; q.joinStart = true; }
                        final.Add(q); prev = q;
                    }
                }
            }
            // 3) lay out the walls
            var done = new HashSet<int>();
            for (int i = 0; i < final.Count; i++) { LayWalls(final[i], i, done); }
            GardenBuildings = done.Count;
            gardenNear.Flush(GardenRoot.transform, "Garden");
        }

        void GardenPart(string name, Vector2 at, float y, Quaternion rot, Vector3 scale, bool detail = false)
        {
            gardenKit.Add(gardenNear, name, Matrix4x4.TRS(V(at, y), rot, scale), gardenPal, detail: detail, shadows: false);   // no shadow casters: the walls in every cascade cost ~0.3–0.5 ms on the garden streets (A/B 2026-12-07)
        }

        void LayWalls(WallPiece w, int pid, HashSet<int> done)
        {
            var e = w.e; int side = w.side;
            float off = e.width / 2 + SW + .3f;
            Vector2 Off(float s) { var p = RoadNet.PointAt(e, s, out var t); return p + RoadNet.Right(t) * side * off; }
            Vector2 Out(float s) { RoadNet.PointAt(e, s, out var t); return -RoadNet.Right(t) * side; }   // towards the street
            int type = w.type;
            bool carGate = !w.mosque && w.gap >= 5f && w.s1 - w.s0 >= 12f && MatLib.Hash(w.bi, 2, 7373) < .5f;
            if (w.mosque) carGate = false;
            // openings: (centre s, half width, part)
            var gates = new List<(float s, float hw, string part)>();
            if (w.gateS.HasValue)
            {
                float g = w.gateS.Value;
                if (w.mosque && w.s1 - w.s0 >= 6f) gates.Add((Mathf.Clamp(g, w.s0 + 1.9f, w.s1 - 1.9f), 1.5f, "Garden_GateCar"));
                else gates.Add((g, .55f, "Garden_Gate"));
            }
            if (carGate)
            {   // the car gate at the end of the piece farther from the entrance
                float g = w.gateS.HasValue && w.gateS.Value - w.s0 < w.s1 - w.gateS.Value ? w.s1 - 2.4f : w.s0 + 2.4f;
                bool clash = false; foreach (var gg in gates) if (Mathf.Abs(gg.s - g) < 3.5f) clash = true;
                if (!clash) gates.Add((g, 1.5f, "Garden_GateCar"));
            }
            gates.Sort((x, y) => x.s.CompareTo(y.s));
            // runs between the openings
            var runs = new List<(float a, float b, bool startJoined, bool endJoined)>();
            float cur = w.s0; bool curJoined = w.joinStart;
            var placedGates = new List<(float s, float hw, string part)>();
            foreach (var g in gates)
            {
                var gp = Off(g.s);
                if (!WallFree(gp, 1.2f) || WallClash(Off(g.s - g.hw), Off(g.s + g.hw), pid, .3f)) continue;   // no opening here: the run goes on
                runs.Add((cur, g.s - g.hw - .2f, curJoined, false));
                placedGates.Add(g);
                cur = g.s + g.hw + .2f; curJoined = false;
            }
            runs.Add((cur, w.s1, curJoined, w.joinEnd));
            bool any = false;
            string pier = PierPart[type];
            foreach (var (ra, rb, sj, ej) in runs)
            {
                float L = rb - ra; if (L < .6f) continue;
                int n = Mathf.Max(1, Mathf.RoundToInt(L / 2f)); float bl = L / n;
                var ok = new bool[n];
                for (int k = 0; k < n; k++)
                {
                    Vector2 A = Off(ra + bl * k), B = Off(ra + bl * (k + 1)), M = Off(ra + bl * (k + .5f));
                    ok[k] = WallFree(A, 1.4f) && WallFree(B, 1.4f) && WallFree(M, 1.4f) && !WallClash(A, B, pid, .35f);
                }
                int k0 = 0;
                while (k0 < n)
                {
                    if (!ok[k0]) { k0++; continue; }
                    int k1 = k0; while (k1 + 1 < n && ok[k1 + 1]) k1++;
                    // stretch k0..k1
                    bool joinedA = k0 == 0 && sj, joinedB = k1 == n - 1 && ej;
                    Vector2 first = Off(ra + bl * k0), last = Off(ra + bl * (k1 + 1));
                    // one garden depth for the whole stretch (the median of its bays, at most 6 m): even lawn instead of steps
                    var depths = new List<float>();
                    for (int k = k0; k <= k1; k++) { var Am = Off(ra + bl * (k + .5f)); depths.Add(GardenDepth(Am, -Out(ra + bl * (k + .5f)))); }
                    depths.Sort();
                    float stretchDepth = Mathf.Min(6f, depths[depths.Count / 2]);
                    for (int k = k0; k <= k1; k++)
                    {
                        Vector2 A = Off(ra + bl * k), B = Off(ra + bl * (k + 1)); var d = B - A; float len = d.magnitude; if (len < .05f) continue;
                        var o = Out(ra + bl * (k + .5f));
                        var rot = Facing(o);
                        GardenPart(WallPart[type], (A + B) / 2, 0, rot, new Vector3(len / 2f, 1, 1));
                        AddWallSeg(A, B, pid); WallBays++; any = true;
                        // piers: every joint for (a)/(b), ends and every third joint for (c)/(d); the joined end belongs to the earlier piece
                        bool atStart = k == k0, every = type <= 1 || (k - k0) % 3 == 0;
                        if ((atStart && !joinedA) || (!atStart && every)) GardenPart(pier, A, 0, rot, Vector3.one);
                        if (k == k1) GardenPart(pier, B, 0, rot, Vector3.one);
                        // ground behind the wall: grass strip up to the building; hedge behind low walls
                        var inward = -o;
                        float depth = stretchDepth;
                        if (depth >= 1f)
                        {
                            Vector2 a0 = A + inward * .12f, b0 = B + inward * .12f, a1 = A + inward * depth, b1 = B + inward * depth;
                            var quad = new[] { a0, b0, b1, a1 };
                            GroundPoly(gardenCells, quad, .009f, grass);
                            if (type == 3 && depth >= 1.3f && MatLib.Hash(w.bi, k, 7474) < .8f)
                            { GardenPart("Garden_Hedge", (A + B) / 2 + inward * .55f, 0, rot, new Vector3(len / 2f, 1, 1), true); Hedges++; }
                            if (w.gap >= 5f && depth >= 3f && MatLib.Hash(w.bi, k + 50, 7474) < .12f && !ObstacleNear((A + B) / 2 + inward * 2.2f, .9f))
                            { GardenPart("Garden_Flowerbed", (A + B) / 2 + inward * 2.2f, 0, rot, Vector3.one, true); Flowerbeds++; }
                        }
                    }
                    WallCollider(first, last, WallH[type], .3f);
                    // short returns towards the building at free ends of the piece
                    if (k0 == 0 && !sj && ra <= w.s0 + .01f) Return(first, -Out(ra), Out(ra), type, pid, w.bi);
                    if (k1 == n - 1 && !ej && rb >= w.s1 - .01f) Return(last, -Out(rb), Out(rb), type, pid, w.bi);
                    k0 = k1 + 1;
                }
            }
            foreach (var g in placedGates)
            {
                var gp = Off(g.s); var rot = Facing(Out(g.s));
                GardenPart(g.part, gp, 0, rot, Vector3.one);
                if (g.part == "Garden_GateCar") CarGates++; else WallGates++;
                gardenGates.Add(gp);
                WallCollider(Off(g.s - g.hw), Off(g.s + g.hw), 1.5f, .1f);
                // the site's name on the right-hand pier, facing the street
                if (!string.IsNullOrEmpty(w.name) && g.part == "Garden_Gate")
                {
                    var o = Out(g.s); var right = new Vector2(-o.y, o.x);   // the right hand of someone on the street facing the gate
                    var pp = gp + right * (g.hw + .2f) + o * .2f;
                    GardenPart("Garden_NamePlate", pp, .95f, rot, Vector3.one, true);
                    var holder = new GameObject("BahceAdi").transform; holder.SetParent(GardenRoot.transform, false);
                    holder.SetPositionAndRotation(V(pp + o * .034f, 1.12f), Quaternion.LookRotation(new Vector3(-o.x, 0, -o.y)));
                    string up = w.name.ToUpper(new System.Globalization.CultureInfo("tr-TR"));
                    var tm = StreetFurniture.Label(holder, up, Vector3.zero, Mathf.Min(.012f, .55f / (4.35f * up.Length)), Color.white);
                    tm.gameObject.layer = MeshBatch.DetailLayer;
                }
            }
            if (any)
            {
                done.Add(w.bi);
                GardenInfo.Add((w.bi, Off(w.s0), Off(w.s1), Out((w.s0 + w.s1) / 2), type));
            }
        }

        /// <summary>A short wall from the end of a street wall back towards the building (2 m bays, up to 4 m, stops 0.6 m short of it).</summary>
        void Return(Vector2 from, Vector2 inward, Vector2 street, int type, int pid, int bi)
        {
            float depth = GardenDepth(from, inward) - .6f;
            float L = Mathf.Min(4f, depth); if (L < 1f) return;
            int n = Mathf.Max(1, Mathf.RoundToInt(L / 2f)); float bl = L / n;
            int made = 0; Vector2 end = from;
            // its outward side: away from the garden it closes, along the street
            for (int k = 0; k < n; k++)
            {
                Vector2 A = from + inward * (bl * k + .2f), B = from + inward * (bl * (k + 1));
                if (!WallFree(B, .5f) || !WallFree((A + B) / 2, .5f) || WallClash(A, B, pid, .3f)) break;
                var rot = AlongX(inward);
                GardenPart(WallPart[type], (A + B) / 2, 0, rot, new Vector3((B - A).magnitude / 2f, 1, 1));
                AddWallSeg(A, B, pid); made++; end = B;
            }
            if (made == 0) return;
            GardenPart(PierPart[type], end, 0, AlongX(inward), Vector3.one);
            WallCollider(from, end, WallH[type], .3f);
            WallReturns++;
        }
    }
}
