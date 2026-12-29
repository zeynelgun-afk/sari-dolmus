using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SariDolmus
{
    /// <summary>
    /// Builds a real neighbourhood from an OpenStreetMap extract (docs/HARITA_OSM.md): roads (asphalt strips, junction
    /// fills, raised sidewalks with kerbs, lane and edge lines, zebras), apartment blocks from the building outlines
    /// (textured walls with glass panes, balconies, shop fronts with signs on street-facing sides, roof water heaters),
    /// parks, trees and street lamps; wall colliders for the bus and the camera.
    /// Placement variety comes from MatLib.Hash (by building / edge index), never Rng.
    /// Fills the same static lists the grid city fills (StreetLamps, TreeCanopies, CamObstacles, ShopSigns,
    /// Balconies, City.Rects for the map edge), so Atmosphere, FacadeLife and the camera work unchanged.
    /// </summary>
    public partial class OsmCity : MonoBehaviour
    {
        public const int BuildingLayer = 9;   // wall colliders: the chase camera sphere-casts against these
        const float SW = 2.8f, Kerb = .2f, GF = 3.6f, FH = 3.0f, Bay = 3.4f;
        // Huzurevleri's blocks are painted: salmon, peach, butter yellow, mint, sky blue, terracotta, lilac… with
        // some cream and stone ones left (all beige before; the player noticed every building looked the same)
        static readonly int[] Walls = { 0xe8dcc4, 0xd9c2a0, 0xf1e6d2, 0xc9a98a,
                                        0xe8a492, 0xf0bd8c, 0xefd585, 0xb3d3ae, 0xa7c6dc, 0xd08867, 0xcbb4d4, 0xc9d19c, 0xe78f74, 0xe5bd74, 0x9fcfc6, 0xf3c6c0 };
        static readonly int[] GlassCols = { 0x5d6f82, 0x5d6f82, 0x6a7f94, 0x4e5d6d, 0xa8997f, 0x8d9ba8 };
        static readonly int[] SignCols = { 0xc8452f, 0x2f7d5b, 0x2b5fa8, 0xe0a020, 0x7a2f5c, 0x2a2d33, 0xf0f0f0 };

        public MapData Map;
        /// <summary>Tests (-sdNoKit): build without the Blender building kit.</summary>
        public static bool NoKit;
        public RoadNet Net;
        public readonly List<Vector2[]> BuildingPolys = new List<Vector2[]>();
        public readonly List<float> BuildingHeights = new List<float>();
        /// <summary>Tests.</summary>
        public int Windows, BalconyCount, Trees, Lamps, Turunc, Pines;
        /// <summary>Tests: map buildings left out because they stand in a road's traffic lanes.</summary>
        public int SkippedBuildings;
        public Vector2 SampleTurunc, SamplePine;

        CellMeshes cells;
        MeshBatch batch;
        // buildings' level of detail (LazyCells bands): the Blender kit near the camera, code-built stand-ins beyond
        MeshBatch farBatch, nearBatch;
        Kit kit; Kit.Palette pal;
        /// <summary>Tests: kit parts placed / their triangles (whole map), buildings dressed with the kit.</summary>
        public int KitParts, KitBuildings; public long KitTris;
        Material asph, side, kerb, paint, lot, grass, soil, stone, roof, cornice, slab, frame, sill, acM, shopFrame;
        readonly Dictionary<int, Material> glassCache = new Dictionary<int, Material>();
        readonly Material[] wallMats = new Material[Walls.Length];

        public static OsmCity Current;

        public void Build(MapData m)
        {
            Current = this;
            Map = m;
            Net = RoadNet.Build(m);
            RoadNet.Current = Net;
            City.Rects.Clear(); City.Blocks.Clear();
            CityBuilder.Footprints.Clear(); CityBuilder.TreeCanopies.Clear(); CityBuilder.StreetLamps.Clear();
            CityBuilder.ShopSigns.Clear(); CityBuilder.Balconies.Clear(); CityBuilder.ParkedCars.Clear(); CityBuilder.ShopSignNames.Clear();
            CamObstacles.Segments.Clear();

            cells = new CellMeshes();
            batch = new MeshBatch { Lazy = Game.OsmBig };   // polygon map: merged near the camera only (LazyCells)
            farBatch = new MeshBatch { Lazy = Game.OsmBig, Band = 2 };
            nearBatch = new MeshBatch { Lazy = Game.OsmBig, Band = 1 };
            // the kit only where LazyCells swaps bands (play mode, polygon map); the bake and the 1 km map get the far band
            kit = Game.OsmBig && Application.isPlaying && !NoKit ? Kit.Load("BuildingKit") : null;
            PerWindowLights = Application.isPlaying;
            RecordGardens = kit != null;   // front gardens / parks are kit (near band) work: BuildExtras after the stops
            StreetKit.Begin(Game.OsmBig && Application.isPlaying);
            Materials();
            Ground();
            Roads();
            Areas();
            CollectPois();
            LoadMosques();   // real mosques replace their apartment-block look (OsmExtras.cs)
            for (int i = 0; i < m.buildings.Length; i++) Building(i, m.buildings[i]);
            BuildMosques();
            DeadEnds();
            // the carriageway is complete now (strips, junction fills, turning circles): markings and crossings are
            // checked against it, and the sidewalks are cut where they would lie on any of it
            foreach (var ed in Net.Edges) { float s0 = Trim(ed, true), s1 = ed.len - Trim(ed, false); if (s1 - s0 >= .3f) Markings(ed, s0, s1); }
            Sidewalks();
            TreesAndLamps();
            StreetDressing();
            // with the front gardens / parks to come (BuildExtras, after the stops) their ground joins these cell meshes:
            // the lawn behind the walls shares the park grass buckets instead of adding a draw call per 60 m cell
            if (!RecordGardens) cells.Flush(transform, "Osm");
            batch.Flush(transform, "OsmParts");
            farBatch.Flush(transform, "OsmFar");
            nearBatch.Flush(transform, "OsmKit");
            if (kit != null) { KitParts = kit.Placed; KitTris = kit.Tris; }

            // keep the bus inside the extract: walls a little beyond the playable square / polygon
            if (m.IsPolygon) EdgeWalls(m, 45f);
            else
            {
                float big = 1e4f, e = m.half + 45;
                City.Rects.Add(new Rect2(-big, big, -big, -e));
                City.Rects.Add(new Rect2(-big, big, e, big));
                City.Rects.Add(new Rect2(-big, -e, -big, big));
                City.Rects.Add(new Rect2(e, big, -big, big));
            }

            // no bake yet: one realtime reflection probe so glass and paint pick up the sky and the blocks
            if (Application.isPlaying)
            {
                var probeGo = new GameObject("ReflectionProbe");
                probeGo.transform.SetParent(transform, false);
                var c = m.Centre;
                probeGo.transform.position = new Vector3(c.x, 14, c.y);
                var probe = probeGo.AddComponent<ReflectionProbe>();
                probe.mode = ReflectionProbeMode.Realtime;
                probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
                probe.size = new Vector3(m.Max.x - m.Min.x + 200, 160, m.Max.y - m.Min.y + 200);
                probe.resolution = 256;
                probe.RenderProbe();
            }
        }

        /// <summary>Tests: wall pieces around a polygon map.</summary>
        public int EdgeWallCount;

        /// <summary>
        /// Polygon maps: a ring of wall boxes `beyond` metres outside the region (boundary + buffer), where the roads
        /// leave the map (they run on ~15 m past it, like the square maps' walls at half + 45). The ring is the
        /// boundary offset outwards; pieces of the offset that come closer to the boundary than intended (inside
        /// concave bends, where the naive offset folds over) are dropped.
        /// </summary>
        void EdgeWalls(MapData m, float beyond)
        {
            var root = new GameObject("MapEdge"); root.transform.SetParent(transform, false);
            float d = m.buffer + beyond;
            var ring = m.Ring; int n = ring.Length;
            bool ccw = RoadNet.SignedArea(ring) > 0;
            // resample the ring every ~8 m and push each point out along the averaged normal
            var pts = new List<Vector2>();
            for (int i = 0; i < n; i++)
            {
                Vector2 a = ring[i], b = ring[(i + 1) % n];
                int k = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude / 8f));
                for (int j = 0; j < k; j++) pts.Add(Vector2.Lerp(a, b, j / (float)k));
            }
            var nrms = new List<Vector2>();
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2 prev = pts[(i - 1 + pts.Count) % pts.Count], next = pts[(i + 1) % pts.Count];
                var t = (next - prev).normalized; nrms.Add(ccw ? RoadNet.Right(t) : -RoadNet.Right(t));   // outwards
            }
            // between samples whose normals turn a lot (convex corners) add points along the arc, so every chord of
            // the offset stays ~d from the boundary
            var outP = new List<Vector2>();
            for (int i = 0; i < pts.Count; i++)
            {
                int j = (i + 1) % pts.Count;
                int k = Mathf.Clamp(Mathf.CeilToInt(Vector2.Angle(nrms[i], nrms[j]) / 6f), 1, 30);
                for (int q = 0; q < k; q++)
                {
                    float u = q / (float)k;
                    outP.Add(Vector2.Lerp(pts[i], pts[j], u) + Vector2.Lerp(nrms[i], nrms[j], u).normalized * d);
                }
            }
            var wall = new PhysicsMaterial("Wall") { dynamicFriction = .2f, staticFriction = .2f, bounciness = .05f, frictionCombine = PhysicsMaterialCombine.Minimum };
            for (int i = 0; i < outP.Count; i++)
            {
                Vector2 a = outP[i], b = outP[(i + 1) % outP.Count];
                float len = (b - a).magnitude; if (len < .5f) continue;
                var mid = (a + b) / 2;
                if (m.RingDist(mid) < d - 6f) continue;   // folded back inside a concave bend
                var go = new GameObject("EdgeWall"); go.transform.SetParent(root.transform, false);
                go.transform.SetPositionAndRotation(new Vector3(mid.x, 1.5f, mid.y), Quaternion.LookRotation(new Vector3(b.x - a.x, 0, b.y - a.y)));
                var bc = go.AddComponent<BoxCollider>(); bc.size = new Vector3(2f, 3f, len + 2f); bc.sharedMaterial = wall;
                EdgeWallCount++;
            }
        }

        // ---------- materials ----------
        void Materials()
        {
            asph = MatLib.Make(Color.white, .08f, 0f, MatLib.Asphalt()); asph.name = "Asphalt";
            MatLib.SetNormal(asph, MatLib.AsphaltNormal(), .6f);
            side = MatLib.Make(Color.white, .15f, 0f, MatLib.Sidewalk()); side.name = "Sidewalk";
            MatLib.SetNormal(side, MatLib.SidewalkNormal(), .8f);
            grass = MatLib.Make(Color.white, .05f, 0f, MatLib.Grass()); grass.name = "Grass";
            lot = MatLib.Make(Color.white, .05f, 0f, LotTexture()); lot.name = "GrassLot";   // "Grass…": seasons + snow
            soil = MatLib.Make(MatLib.Hex(0xb49a78), .05f); soil.name = "Soil";
            kerb = MatLib.Flat(MatLib.Hex(0xbdb6aa), .2f);
            paint = MatLib.Flat(MatLib.Hex(0xf2f2ec), .3f);
            stone = MatLib.Make(Color.white, .12f, 0f, MatLib.Stone(), new Vector2(6, 1)); stone.name = "Stone";
            MatLib.SetNormal(stone, MatLib.StoneNormal(), 1f);
            roof = MatLib.Flat(MatLib.Hex(0x8d8a86), .1f);
            cornice = MatLib.Flat(MatLib.Hex(0x9b9488), .15f);
            slab = MatLib.Flat(MatLib.Hex(0xbdb7ac), .1f);
            frame = MatLib.Flat(MatLib.Hex(0x2d3035), .6f, .6f);
            sill = MatLib.Flat(MatLib.Hex(0xd8d2c6), .3f);
            acM = MatLib.Flat(MatLib.Hex(0xe9e9e6), .5f);
            shopFrame = MatLib.Flat(MatLib.Hex(0x2a2d33), .5f, .3f);
            for (int i = 0; i < Walls.Length; i++)
            {
                wallMats[i] = MatLib.Make(Color.white, .05f, 0f, FacadeTexture(MatLib.Hex(Walls[i]), i));
                wallMats[i].name = "Plaster" + i;
                MatLib.SetNormal(wallMats[i], MatLib.PlasterNormal(), .5f);
            }
            if (Game.OsmBig && Application.isPlaying && !NoKit) KitMaterials();
        }

        // kit materials (near band): plain plaster per wall colour, the shell's stone at the kit's UV scale, PVC frames…
        readonly Material[] plainMats = new Material[Walls.Length];
        Material kitStone, frameWhite, metalM, darkM, kepenkM, blueM, tankM, tankBlackM, solarM, plainSchool;
        readonly Material[] shutterMats = new Material[3], doorMats = new Material[3];

        void KitMaterials()
        {
            var bump = wallMats[0].GetTexture("_BumpMap") as Texture2D;
            for (int i = 0; i < Walls.Length; i++)
            {
                plainMats[i] = MatLib.Make(Color.white, .05f, 0f, PlainTexture(MatLib.Hex(Walls[i]), i));
                plainMats[i].name = "PlasterKit" + i;
                if (bump != null) MatLib.SetNormal(plainMats[i], bump, .5f);
            }
            kitStone = MatLib.Make(Color.white, .12f, 0f, stone.GetTexture("_BaseMap") as Texture2D, new Vector2(2, 1)); kitStone.name = "StoneKit";
            var sb = stone.GetTexture("_BumpMap") as Texture2D; if (sb != null) MatLib.SetNormal(kitStone, sb, 1f);
            frameWhite = MatLib.Flat(MatLib.Hex(0xeeeeea), .45f);
            metalM = MatLib.Flat(MatLib.Hex(0x6e7378), .4f, .7f);
            darkM = MatLib.Flat(MatLib.Hex(0x303236), .3f);
            kepenkM = MatLib.Flat(MatLib.Hex(0xa7abb0), .5f, .6f);
            blueM = MatLib.Flat(MatLib.Hex(0x1e5fb4), .45f);
            tankM = MatLib.Flat(MatLib.Hex(0xeeeeee), .6f, .3f);
            tankBlackM = MatLib.Flat(MatLib.Hex(0x222326), .3f);
            solarM = MatLib.Flat(MatLib.Hex(0x1f3550), .85f, .5f);
            shutterMats[0] = MatLib.Flat(MatLib.Hex(0xe6e3db), .35f); shutterMats[1] = MatLib.Flat(MatLib.Hex(0xcdbb98), .35f); shutterMats[2] = MatLib.Flat(MatLib.Hex(0xb7babd), .4f, .3f);
            doorMats[0] = MatLib.Flat(MatLib.Hex(0x5a3e2b), .35f); doorMats[1] = MatLib.Flat(MatLib.Hex(0x3b3f45), .45f, .5f); doorMats[2] = MatLib.Flat(MatLib.Hex(0x7a4a2a), .35f);
        }

        /// <summary>The facade texture's plaster without the window: the kit's plain wall, tiled every 3.6 m.</summary>
        static Texture2D PlainTexture(Color baseCol, int seed) => MatLib.Tex(128, 128, (x, y) =>
        {
            float blot = (Mathf.PerlinNoise(x * .05f + seed * 7.3f, y * .04f) - .5f) * .08f + (MatLib.Hash(x, y, 90 + seed) - .5f) * .04f;
            float k = 1 + blot;
            return new Color(baseCol.r * k, baseCol.g * k, baseCol.b * k);
        });

        Material Glass(int hex)
        {
            if (!glassCache.TryGetValue(hex, out var m))
            {
                m = MatLib.Make(MatLib.Hex(hex) * .55f, .96f, .7f);
                m.name = "Glass" + hex.ToString("x6");
                // night lights per window, not per material: the emission map is dark on its left half and lit on its
                // right half; a pane's UV (all four corners at u .25 or .75) decides whether it glows when Atmosphere
                // turns the material's emission on at night (QuadLit / QuadDark, Kit lit / dark variants)
                if (hex != 0x9fb6c8 && m.HasProperty("_EmissionMap")) m.SetTexture("_EmissionMap", WindowEmission);
                glassCache[hex] = m;
            }
            return m;
        }

        /// <summary>
        /// The building glass lights windows one by one (true while an OsmCity is built in play mode): Atmosphere then
        /// puts every "Glass…" building material on its night list instead of lighting ~45 % of the colours whole.
        /// </summary>
        public static bool PerWindowLights;
        static Texture2D windowEmission;
        static Texture2D WindowEmission
        {
            get
            {
                if (windowEmission != null) return windowEmission;
                windowEmission = new Texture2D(2, 1, TextureFormat.RGBA32, false, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "WindowEmission" };
                windowEmission.SetPixel(0, 0, Color.black); windowEmission.SetPixel(1, 0, Color.white);
                windowEmission.Apply(false, true);
                return windowEmission;
            }
        }
        static Mesh quadLit, quadDark;
        /// <summary>Unity's quad with every UV at (0.75, 0.5): a pane that lights up at night.</summary>
        public static Mesh QuadLit => quadLit != null ? quadLit : quadLit = ConstUvQuad(.75f, "QuadLit");
        /// <summary>Unity's quad with every UV at (0.25, 0.5): a pane that stays dark.</summary>
        public static Mesh QuadDark => quadDark != null ? quadDark : quadDark = ConstUvQuad(.25f, "QuadDark");
        static Mesh ConstUvQuad(float u, string name)
        {
            var m = Object.Instantiate(MeshBatch.Quad); m.name = name;
            var uv = new Vector2[m.vertexCount]; for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(u, .5f);
            m.uv = uv;
            return m;
        }

        /// <summary>Night light of upper-floor / ground-floor window (bay b, floor fl) of the current wall: about a third, same in both bands.</summary>
        static bool WindowLit(float h) => h < .32f;

        /// <summary>One bay × one floor of plastered wall with a white-framed window opening (glass is a separate quad).</summary>
        static Texture2D FacadeTexture(Color baseCol, int seed) => MatLib.Tex(128, 128, (x, y) =>
        {
            float u = x / 128f, v = y / 128f;
            // window opening (glass quad covers u .31–.69, v .34–.82), white frame 2 % around it, sill below
            bool frameZone = u > .29f && u < .71f && v > .32f && v < .84f;
            bool sillZone = u > .27f && u < .73f && v > .29f && v <= .32f;
            float blot = (Mathf.PerlinNoise(x * .05f + seed * 7.3f, y * .04f) - .5f) * .08f + (MatLib.Hash(x, y, 90 + seed) - .5f) * .04f;
            if (frameZone) return new Color(.93f, .93f, .9f);
            if (sillZone) return new Color(.84f, .82f, .78f);
            float streak = v < .3f && u > .3f && u < .7f ? (.3f - v) * .25f : 0;    // dirt run below the sill
            float k = 1 + blot - streak;
            return new Color(baseCol.r * k, baseCol.g * k, baseCol.b * k);
        });

        /// <summary>Bare lot between the blocks: dusty soil with grass tufts.</summary>
        static Texture2D LotTexture() => MatLib.Tex(128, 128, (x, y) =>
        {
            float g = Mathf.PerlinNoise(x * .06f, y * .06f) + (MatLib.Hash(x, y, 77) - .5f) * .3f;
            var dirt = new Color(.62f, .55f, .44f); var grassC = new Color(.45f, .55f, .3f);
            return Color.Lerp(dirt, grassC, Mathf.Clamp01((g - .45f) * 2.5f)) * (.92f + MatLib.Hash(x, y, 78) * .12f);
        });

        // ---------- ground, roads ----------
        void Ground()
        {
            float s = (Map.Extent + 300) * 2;
            var g = GameObject.CreatePrimitive(PrimitiveType.Plane);
            g.name = "Ground"; g.transform.SetParent(transform, false);
            g.transform.localPosition = new Vector3(Map.Centre.x, 0, Map.Centre.y);
            g.transform.localScale = new Vector3(s / 10, 1, s / 10);
            var m = new Material(lot); m.name = "GrassLot"; m.SetTextureScale("_BaseMap", Vector2.one * (s / 9f));
            g.GetComponent<MeshRenderer>().sharedMaterial = m;
            MeshBatch.Kill(g.GetComponent<Collider>());
        }

        static Vector3 V(Vector2 p, float y) => new Vector3(p.x, y, p.y);
        static Vector2 UvW(Vector2 p, float tile) => p / tile;

        /// <summary>
        /// Carriageway (asphalt strips between the junctions, junction fills) is drawn here and recorded as convex
        /// pieces; the sidewalk bands are only recorded (each edge's full length, node to node, both sides) and drawn
        /// later by Sidewalks(), cut by every piece of carriageway. That one rule replaces the old per-case corner
        /// slabs: corners close by themselves, shallow merges get a clean nose, no sidewalk lies across a lane.
        /// </summary>
        void Roads()
        {
            foreach (var e in Net.Edges)
            {
                float s0 = Trim(e, true), s1 = e.len - Trim(e, false);
                float hw = e.width / 2;
                if (s1 - s0 >= .3f)
                {
                    var samples = Samples(e, s0, s1);
                    Strip(samples, -hw, hw, .02f, asph, 5.7f);
                    Register(samples, -hw, hw, asphaltPolys, asphaltGrid, e.id);
                }
                var full = Samples(e, 0, e.len);
                Register(full, hw, hw + SW, walkPolys, walkGrid, e.id);
                Register(full, -hw - SW, -hw, walkPolys, walkGrid, e.id);
            }
            foreach (var n in Net.Nodes) if (n.edges.Count >= 2) Joint(n);
            ShortLinks();
        }

        /// <summary>
        /// How far the asphalt strip of e stays back from its node (the junction fill covers the rest): the node's
        /// radius, shared out in proportion when the edge is shorter than both radii (two junctions a few metres
        /// apart: the fills then meet at the same arm end instead of overlapping past each other's centre).
        /// </summary>
        float Trim(RoadNet.Edge e, bool atA)
        {
            float ra = Net.Nodes[e.a].radius, rb = Net.Nodes[e.b].radius;
            if (ra + rb > e.len - .3f && ra + rb > 0) { float k = e.len / (ra + rb); ra *= k; rb *= k; }   // no strip: fills meet
            return atA ? ra : rb;
        }

        /// <summary>After the buildings (the circle checks the walls), before trees and lamps (they avoid it).</summary>
        void DeadEnds()
        {
            foreach (var n in Net.Nodes)
                if (n.edges.Count == 1 && Map.InPlay(n.p, -5)) TurningCircle(n);
        }

        /// <summary>Tests: dead ends inside the map finished with a turning circle.</summary>
        public int TurningCircles;
        /// <summary>Turning circles (centre, outer radius): no trees or lamps there.</summary>
        public readonly List<(Vector2 c, float r)> TurningCircleAt = new List<(Vector2, float)>();
        bool InTurningCircle(Vector2 p) { foreach (var (c, r) in TurningCircleAt) if ((p - c).sqrMagnitude < r * r) return true; return false; }

        /// <summary>
        /// A street that still ends inside the map (MapData.ConnectDeadEnds could not join it without crossing a
        /// building) gets a round turning area with a kerb and sidewalk ring instead of a cut-off end.
        /// </summary>
        void TurningCircle(RoadNet.Node n)
        {
            var e = Net.Edges[n.edges[0]];
            bool atA = e.a == n.id;
            RoadNet.PointAt(e, atA ? 0 : e.len, out var t);
            if (atA) t = -t;                                   // t: along the road, out past the end
            float hw = e.width / 2, R = Mathf.Max(hw + 1.5f, 6f);
            var c = n.p + t * (R - hw);                        // the circle overlaps the last metres of the road
            if (InsideBuildingPad(c, R + SW)) { R = hw + .3f; c = n.p; }   // tight spot: a small rounded end only
            TurningCircleAt.Add((c, R + SW));
            float inAng = Mathf.Atan2(-t.y, -t.x), gap = Mathf.Asin(Mathf.Clamp01((hw + SW) / R)) + .05f;
            const int Seg = 28;
            var disc = new Vector2[Seg];
            for (int i = 0; i < Seg; i++)
            {
                float a0 = i * Mathf.PI * 2 / Seg, a1 = (i + 1) * Mathf.PI * 2 / Seg;
                Vector2 pa = c + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * R, pb = c + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * R;
                disc[i] = pa;
                cells.Tri(asph, V(c, .021f), V(pb, .021f), V(pa, .021f), UvW(c, 5.7f), UvW(pb, 5.7f), UvW(pa, 5.7f));
                // sidewalk ring (drawn with the other sidewalks, kerb faces from the cut), except where the road comes in
                float mid = (a0 + a1) / 2;
                if (Mathf.Abs(Mathf.DeltaAngle(mid * Mathf.Rad2Deg, inAng * Mathf.Rad2Deg)) < gap * Mathf.Rad2Deg) continue;
                Vector2 qa = c + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * (R + SW), qb = c + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * (R + SW);
                AddPoly(walkPolys, walkGrid, new[] { pa, pb, qb, qa }, -1 - n.id);
            }
            AddPoly(asphaltPolys, asphaltGrid, disc, -1 - n.id);
            TurningCircles++;
        }

        /// <summary>Tests: sidewalk corners closed at junctions (pairs of neighbouring streets).</summary>
        public int Corners_;

        // ---------- walkable sidewalk width (pedestrians stay out of buildings that stand close to the kerb) ----------
        readonly List<Rect> buildingBounds = new List<Rect>();
        readonly Dictionary<(int, int), float[]> walkInset = new Dictionary<(int, int), float[]>();
        const float WalkStep = 3f;

        bool NearBuilding(Vector2 p, float pad) => buildingGrid.InsidePad(p, pad);
        /// <summary>The footprints (same order as BuildingPolys) on a grid: point-in-building queries ask only nearby ones.</summary>
        readonly PolyGrid buildingGrid = new PolyGrid();

        /// <summary>How far from the kerb a pedestrian can walk on this sidewalk (≤ 1.4 m; less where a wall is close).</summary>
        public float WalkInset(RoadNet.Edge e, int side, float s)
        {
            if (!walkInset.TryGetValue((e.id, side), out var tab))
            {
                int n = Mathf.Max(2, Mathf.CeilToInt(e.len / WalkStep) + 1);
                tab = new float[n];
                for (int i = 0; i < n; i++)
                {
                    var c = RoadNet.PointAt(e, i * WalkStep, out var t); var r = RoadNet.Right(t) * side;
                    float ok = .4f;
                    for (float o = .4f; o <= 1.4f + 1e-3f; o += .25f) { if (NearBuilding(c + r * (e.width / 2 + o), .45f)) break; ok = o; }
                    // a footprint over the whole sidewalk (OSM passages, odd tagging): negative = blocked, walkers turn back
                    if (InsideBuildingPad(c + r * (e.width / 2 + ok), .1f)) ok = -ok;
                    // the same where another street's carriageway lies over this sidewalk (shallow merges: the band is cut
                    // there and walkers would stroll in that street's lanes); the junction ends stay walkable
                    float si = i * WalkStep;
                    if (ok > 0 && si > Net.Nodes[e.a].radius + 1 && si < e.len - Net.Nodes[e.b].radius - 1 && OnAsphalt(c + r * (e.width / 2 + ok), 0f, e.id)) ok = -ok;
                    tab[i] = ok;
                }
                walkInset[(e.id, side)] = tab;
            }
            float f = Mathf.Clamp(s / WalkStep, 0, tab.Length - 1);
            int i0 = Mathf.FloorToInt(f), i1 = Mathf.Min(tab.Length - 1, i0 + 1);
            return Mathf.Lerp(Mathf.Abs(tab[i0]), Mathf.Abs(tab[i1]), f - i0);
        }

        /// <summary>A building covers the sidewalk here (see WalkInset): pedestrians do not walk on.</summary>
        public bool WalkBlocked(RoadNet.Edge e, int side, float s)
        {
            WalkInset(e, side, s);   // builds the table
            var tab = walkInset[(e.id, side)];
            int i = Mathf.Clamp(Mathf.RoundToInt(s / WalkStep), 0, tab.Length - 1);
            return tab[i] < 0;
        }

        /// <summary>Polyline samples (point, unit tangent) between s0 and s1, including interior vertices.</summary>
        List<(Vector2 p, Vector2 t)> Samples(RoadNet.Edge e, float s0, float s1)
        {
            var l = new List<(Vector2, Vector2)>();
            var p0 = RoadNet.PointAt(e, s0, out var t0); l.Add((p0, t0));
            for (int k = 1; k < e.pts.Length - 1; k++)
                if (e.cum[k] > s0 + .2f && e.cum[k] < s1 - .2f)
                {
                    var tin = (e.pts[k] - e.pts[k - 1]).normalized; var tout = (e.pts[k + 1] - e.pts[k]).normalized;
                    // mitre: the bisector, lengthened so the offsets keep their width through the bend
                    var b = (tin + tout).normalized;
                    l.Add((e.pts[k], b / Mathf.Max(.6f, Vector2.Dot(b, tin))));
                }
            var p1 = RoadNet.PointAt(e, s1, out var t1); l.Add((p1, t1));
            return l;
        }

        void Strip(List<(Vector2 p, Vector2 t)> s, float off0, float off1, float y, Material m, float tile)
        {
            for (int i = 1; i < s.Count; i++)
            {
                var a = s[i - 1]; var b = s[i];
                var ra = RoadNet.Right(a.t); var rb = RoadNet.Right(b.t);
                Vector2 a0 = a.p + ra * off0, a1 = a.p + ra * off1, b0 = b.p + rb * off0, b1 = b.p + rb * off1;
                // seen from above: left(a0) → left(b0) → right(b1) → right(a1) is clockwise
                cells.Quad(m, V(a0, y), V(b0, y), V(b1, y), V(a1, y), UvW(a0, tile), UvW(b0, tile), UvW(b1, tile), UvW(a1, tile), false);
            }
        }

        /// <summary>
        /// Junction fill (and the joint where two ways meet at an angle): asphalt from the node out to each arm's
        /// strip, as a fan over the arms' kerb points sorted round the node. Between two neighbouring arms less than
        /// ~180° apart the kerb is the straight chord (the sidewalk bands, cut by it, make the corner). On the outer
        /// side of a bend (more than 180° between the arms) both kerbs run back to the node and round it on an arc,
        /// with a sidewalk wedge outside: before, the fan triangle there turned inside out and left a bare notch.
        /// </summary>
        void Joint(RoadNet.Node n)
        {
            var arms = new List<(float ang, float ang0, Vector2 L, Vector2 R, Vector2 K0L, Vector2 K0R, float hw, int edge, Vector2 Lf, Vector2 Rf, Vector2 nf, Vector2 n0)>();
            foreach (var ei in n.edges)
            {
                var e = Net.Edges[ei]; bool atA = e.a == n.id;
                float tr = Trim(e, atA);
                var p = RoadNet.PointAt(e, atA ? tr : e.len - tr, out var t); if (!atA) t = -t;    // away from the node
                RoadNet.PointAt(e, atA ? 0 : e.len, out var t0); if (!atA) t0 = -t0;
                // a little further out (at least 4 m): where a corner's outer sidewalk edge tapers to
                float sf = Mathf.Min(e.len / 2, Mathf.Max(tr, 4f));
                var pf = RoadNet.PointAt(e, atA ? sf : e.len - sf, out var tf); if (!atA) tf = -tf;
                float hw = e.width / 2; var d = p - n.p;
                float ang0 = Mathf.Atan2(t0.y, t0.x);
                arms.Add((d.sqrMagnitude > .01f ? Mathf.Atan2(d.y, d.x) : ang0, ang0, p - RoadNet.Right(t) * hw, p + RoadNet.Right(t) * hw,
                          n.p - RoadNet.Right(t0) * hw, n.p + RoadNet.Right(t0) * hw, hw, ei,
                          pf - RoadNet.Right(tf) * hw, pf + RoadNet.Right(tf) * hw, RoadNet.Right(tf), RoadNet.Right(t0)));
            }
            arms.Sort((a, b) => a.ang.CompareTo(b.ang));
            if (arms.Count == 2 && Mathf.Abs(Mathf.Repeat(arms[1].ang0 - arms[0].ang0, Mathf.PI * 2) - Mathf.PI) < .03f && Mathf.Abs(arms[0].hw - arms[1].hw) < .05f)
                return;   // a way simply continues: nothing to fill
            // the outline, walked round in arm order: each arm's mouth (right kerb → left kerb), then to the next arm
            var pts = new List<Vector2>();
            var armAt = new int[arms.Count];
            const float Step = 12f * Mathf.Deg2Rad;
            for (int i = 0; i < arms.Count; i++)
            {
                var A = arms[i]; var B = arms[(i + 1) % arms.Count];
                armAt[i] = pts.Count;
                pts.Add(A.R); pts.Add(A.L);
                float gap = Mathf.Repeat(B.ang - A.ang, Mathf.PI * 2);
                // the corner's sidewalk: the hull of both bands' ends (A's left, B's right), cut by the asphalt later;
                // its outer edge runs straight from one street's sidewalk edge to the other's, so two streets of
                // different width meet without a step (as the old corner slabs did)
                float a0 = A.ang0 + Mathf.PI / 2, span = Mathf.Repeat(B.ang0 - Mathf.PI / 2 - a0, Mathf.PI * 2);
                if (span > Mathf.PI * 1.6f) span = 0;   // a hair below zero
                if (gap > 60f * Mathf.Deg2Rad && (gap < Mathf.PI - .05f || span < 3f * Mathf.Deg2Rad))
                    AddPoly(walkPolys, walkGrid, Hull(new[] { A.Lf, A.Lf - A.nf * SW, A.K0L - A.n0 * SW, B.Rf, B.Rf + B.nf * SW, B.K0R + B.n0 * SW }), -1 - n.id);
                if (gap < Mathf.PI - .05f) { if (n.edges.Count >= 3) Corners_++; continue; }   // straight chord to B
                // the outside of a bend: A's left kerb and B's right kerb back to the node, an arc between them
                pts.Add(A.K0L);
                if (span >= .02f)
                {
                    int steps = Mathf.Max(1, Mathf.CeilToInt(span / Step));
                    Vector2 Dir(float a) => new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    for (int k = 0; k < steps; k++)
                    {
                        float u0 = k / (float)steps, u1 = (k + 1) / (float)steps;
                        float r0 = Mathf.Lerp(A.hw, B.hw, u0), r1 = Mathf.Lerp(A.hw, B.hw, u1);
                        Vector2 d0 = Dir(a0 + span * u0), d1 = Dir(a0 + span * u1);
                        if (k > 0) pts.Add(n.p + d0 * r0);
                        AddPoly(walkPolys, walkGrid, new[] { n.p + d0 * r0, n.p + d1 * r1, n.p + d1 * (r1 + SW), n.p + d0 * (r0 + SW) }, -1 - n.id);
                    }
                    ReflexJoints++;
                }
                pts.Add(B.K0R);
            }
            // each arm's mouth with the outline points either side of it (ShortLinks joins two fills over a short edge)
            for (int i = 0; i < arms.Count; i++)
            {
                int ri = armAt[i], m = pts.Count;
                Vector2 R = pts[ri], L = pts[ri + 1], X = R, Y = L;
                for (int k = 1; k < m && (X - R).sqrMagnitude < 1e-4f; k++) X = pts[(ri - k + m) % m];
                for (int k = 2; k < m + 1 && (Y - L).sqrMagnitude < 1e-4f; k++) Y = pts[(ri + k) % m];
                mouths[(n.id, arms[i].edge)] = (X, R, L, Y);
            }
            var ring = new List<Vector2>();
            foreach (var q in pts) if (ring.Count == 0 || (q - ring[ring.Count - 1]).sqrMagnitude > 1e-4f) ring.Add(q);
            if (ring.Count > 1 && (ring[0] - ring[ring.Count - 1]).sqrMagnitude < 1e-4f) ring.RemoveAt(ring.Count - 1);
            if (ring.Count < 3) return;
            // fan from the node. Where arms overlap (shallow angles) the outline doubles back on itself; those fan
            // triangles are turned the right way up and drawn anyway: the overlap is road either way. (Sorting the
            // points by angle instead, as before, mixed up points on the same ray: holes at kerb steps, slivers.)
            bool star = true; float turn = 0;
            for (int i = 0; i < ring.Count; i++)
            {
                Vector2 a = ring[i] - n.p, b = ring[(i + 1) % ring.Count] - n.p;
                float cr = a.x * b.y - a.y * b.x;
                if (cr <= 1e-4f) star = false;
                turn += Mathf.Atan2(cr, Vector2.Dot(a, b));
            }
            bool convex = star && Mathf.Abs(turn - Mathf.PI * 2) < .01f && IsConvex(ring);
            if (convex) AddPoly(asphaltPolys, asphaltGrid, ring, -1 - n.id);
            for (int i = 0; i < ring.Count; i++)
            {
                var a = ring[i]; var b = ring[(i + 1) % ring.Count];
                float cr = (a.x - n.p.x) * (b.y - n.p.y) - (a.y - n.p.y) * (b.x - n.p.x);
                if (Mathf.Abs(cr) < 1e-3f) continue;
                if (cr < 0) (a, b) = (b, a);
                // (centre, b, a) is clockwise from above
                cells.Tri(asph, V(n.p, .021f), V(b, .021f), V(a, .021f), UvW(n.p, 5.7f), UvW(b, 5.7f), UvW(a, 5.7f));
                if (!convex) AddPoly(asphaltPolys, asphaltGrid, new[] { n.p, a, b }, -1 - n.id);
            }
            JointFills++;
        }
        /// <summary>Tests: junction / bend fills, and bends whose outer side got the kerb arc + sidewalk wedge.</summary>
        public int JointFills, ReflexJoints;

        /// <summary>Per (node, edge): the outline point before the arm's right kerb, the right and left kerb points, the point after.</summary>
        readonly Dictionary<(int, int), (Vector2 X, Vector2 R, Vector2 L, Vector2 Y)> mouths = new Dictionary<(int, int), (Vector2, Vector2, Vector2, Vector2)>();

        /// <summary>
        /// Two junctions a few metres apart (an edge too short for a strip of its own): both fills end at the same
        /// mouth, and on each side the two corner chords meet at that kerb point. Where they meet at a sharp inward
        /// angle the sidewalk ended in a spike reaching into the junction; that notch is filled with asphalt so the
        /// kerb runs straight from one junction's corner to the other's.
        /// </summary>
        void ShortLinks()
        {
            foreach (var e in Net.Edges)
            {
                if (e.len - Trim(e, true) - Trim(e, false) >= .3f) continue;      // has a strip
                if (!mouths.TryGetValue((e.a, e.id), out var m1) || !mouths.TryGetValue((e.b, e.id), out var m2)) continue;
                Spike(m1.X, m1.R, m2.Y, e.a);    // right side of a→b: a's outline arrives at the kerb point, b's leaves it
                Spike(m2.X, m2.R, m1.Y, e.b);    // left side
            }
        }

        public int SpikesFilled;

        void Spike(Vector2 x, Vector2 k, Vector2 y, int node)
        {
            var xy = y - x; float len = xy.magnitude;
            if (len < .3f || len > 16f) return;
            float cr = xy.x * (k.y - x.y) - xy.y * (k.x - x.x);
            if (cr <= 1e-3f || cr / len > 3f) return;                  // the kerb bends outwards there (a normal corner) / a deep one: leave it
            // the sidewalk's angle at k (between the two kerbs, on the sidewalk side): only sharp spikes
            if (Vector2.Angle(x - k, y - k) > 75f) return;
            cells.Tri(asph, V(x, .021f), V(k, .021f), V(y, .021f), UvW(x, 5.7f), UvW(k, 5.7f), UvW(y, 5.7f));   // clockwise from above
            AddPoly(asphaltPolys, asphaltGrid, new[] { x, k, y }, -1 - node);
            SpikesFilled++;
        }

        // ---------- carriageway and sidewalk pieces (convex polygons, CCW in x/z, on an 8 m grid) ----------
        class Poly2 { public Vector2[] p; public Vector2 mn, mx; public int owner; }
        readonly List<Poly2> asphaltPolys = new List<Poly2>(), walkPolys = new List<Poly2>();
        readonly Dictionary<long, List<int>> asphaltGrid = new Dictionary<long, List<int>>(), walkGrid = new Dictionary<long, List<int>>();
        const float GridCell = 8f;
        static long CellKey(int x, int z) => ((long)x << 32) ^ (uint)z;

        /// <summary>Records a convex polygon (any winding; owner = edge id, or -1 - node id for fills and circles).</summary>
        void AddPoly(List<Poly2> list, Dictionary<long, List<int>> grid, IList<Vector2> pts, int owner)
        {
            var a = new Vector2[pts.Count]; for (int i = 0; i < a.Length; i++) a[i] = pts[i];
            float area = RoadNet.SignedArea(a);
            if (Mathf.Abs(area) < 1e-4f) return;
            if (area < 0) System.Array.Reverse(a);
            Vector2 mn = a[0], mx = a[0]; foreach (var q in a) { mn = Vector2.Min(mn, q); mx = Vector2.Max(mx, q); }
            int id = list.Count; list.Add(new Poly2 { p = a, mn = mn, mx = mx, owner = owner });
            for (int x = Mathf.FloorToInt(mn.x / GridCell); x <= Mathf.FloorToInt(mx.x / GridCell); x++)
                for (int z = Mathf.FloorToInt(mn.y / GridCell); z <= Mathf.FloorToInt(mx.y / GridCell); z++)
                {
                    var k = CellKey(x, z);
                    if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>();
                    l.Add(id);
                }
        }

        /// <summary>Records a strip (offsets off0..off1 along the samples) quad by quad; a quad that a sharp bend made non-convex goes in as two triangles.</summary>
        void Register(List<(Vector2 p, Vector2 t)> s, float off0, float off1, List<Poly2> list, Dictionary<long, List<int>> grid, int owner)
        {
            for (int i = 1; i < s.Count; i++)
            {
                var a = s[i - 1]; var b = s[i];
                var ra = RoadNet.Right(a.t); var rb = RoadNet.Right(b.t);
                var q = new[] { a.p + ra * off0, b.p + rb * off0, b.p + rb * off1, a.p + ra * off1 };
                if (IsConvex(q)) AddPoly(list, grid, q, owner);
                else { AddPoly(list, grid, new[] { q[0], q[1], q[2] }, owner); AddPoly(list, grid, new[] { q[0], q[2], q[3] }, owner); }
            }
        }

        /// <summary>Convex hull (monotone chain), CCW.</summary>
        static Vector2[] Hull(Vector2[] pts)
        {
            var p = (Vector2[])pts.Clone();
            System.Array.Sort(p, (a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            var h = new List<Vector2>();
            float Cr(Vector2 o, Vector2 a, Vector2 b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);
            for (int pass = 0; pass < 2; pass++)
            {
                int start = h.Count;
                for (int k = 0; k < p.Length; k++)
                {
                    var q = pass == 0 ? p[k] : p[p.Length - 1 - k];
                    while (h.Count >= start + 2 && Cr(h[h.Count - 2], h[h.Count - 1], q) <= 1e-6f) h.RemoveAt(h.Count - 1);
                    h.Add(q);
                }
                h.RemoveAt(h.Count - 1);
            }
            return h.ToArray();
        }

        static bool IsConvex(IList<Vector2> q)
        {
            int n = q.Count, sign = 0;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = q[i], b = q[(i + 1) % n], c = q[(i + 2) % n];
                float cr = (b.x - a.x) * (c.y - b.y) - (b.y - a.y) * (c.x - b.x);
                if (Mathf.Abs(cr) < 1e-6f) continue;
                int sg = cr > 0 ? 1 : -1;
                if (sign == 0) sign = sg; else if (sg != sign) return false;
            }
            return sign != 0;
        }

        static bool InConvex(Vector2[] p, Vector2 q)
        {
            for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
                if ((p[i].x - p[j].x) * (q.y - p[j].y) - (p[i].y - p[j].y) * (q.x - p[j].x) < -1e-5f) return false;
            return true;
        }

        static float DistConvex(Vector2[] p, Vector2 q)
        {
            if (InConvex(p, q)) return 0;
            float best = float.MaxValue;
            for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
            {
                var d = p[i] - p[j]; float l2 = d.sqrMagnitude;
                var c = l2 > 1e-8f ? p[j] + d * Mathf.Clamp01(Vector2.Dot(q - p[j], d) / l2) : p[j];
                best = Mathf.Min(best, (q - c).sqrMagnitude);
            }
            return Mathf.Sqrt(best);
        }

        readonly List<int> query = new List<int>();
        int[] stamp = new int[0]; int stampId;
        /// <summary>Pieces whose cells touch the box [mn, mx] (each once).</summary>
        List<int> Query(List<Poly2> list, Dictionary<long, List<int>> grid, Vector2 mn, Vector2 mx)
        {
            if (stamp.Length < Mathf.Max(asphaltPolys.Count, walkPolys.Count)) stamp = new int[Mathf.Max(asphaltPolys.Count, walkPolys.Count) * 2];
            stampId++; query.Clear();
            for (int x = Mathf.FloorToInt(mn.x / GridCell); x <= Mathf.FloorToInt(mx.x / GridCell); x++)
                for (int z = Mathf.FloorToInt(mn.y / GridCell); z <= Mathf.FloorToInt(mx.y / GridCell); z++)
                    if (grid.TryGetValue(CellKey(x, z), out var l))
                        foreach (int i in l)
                        {
                            if (stamp[i] == stampId) continue;
                            stamp[i] = stampId;
                            var P = list[i];
                            if (P.mx.x < mn.x || P.mn.x > mx.x || P.mx.y < mn.y || P.mn.y > mx.y) continue;
                            query.Add(i);
                        }
            return query;
        }

        /// <summary>
        /// On the carriageway (a road strip, junction fill or turning circle), or within `pad` metres of it.
        /// `notOwner`: ignore that edge's own strip (int.MinValue: ignore nothing).
        /// </summary>
        public bool OnAsphalt(Vector2 p, float pad, int notOwner = int.MinValue)
        {
            var v = new Vector2(pad + .01f, pad + .01f);
            foreach (int i in Query(asphaltPolys, asphaltGrid, p - v, p + v))
            {
                var P = asphaltPolys[i];
                if (P.owner == notOwner) continue;
                if (pad <= 0 ? InConvex(P.p, p) : DistConvex(P.p, p) <= pad) return true;
            }
            return false;
        }

        /// <summary>On a drawn sidewalk (inside some sidewalk band and on no carriageway).</summary>
        public bool OnWalk(Vector2 p)
        {
            if (OnAsphalt(p, 0f)) return false;
            foreach (int i in Query(walkPolys, walkGrid, p, p)) if (InConvex(walkPolys[i].p, p)) return true;
            return false;
        }

        /// <summary>Tests: sidewalk area cut off the carriageway (m²), sidewalk pieces drawn, kerb faces (road side) and edge faces (outer side, ends).</summary>
        public float WalkCutArea; public int WalkPieces, KerbFaces, EdgeFaces;

        /// <summary>
        /// Draws the sidewalks: every band / wedge piece minus every carriageway piece it overlaps (convex difference,
        /// so the result stays convex pieces), raised to the kerb height. Then the vertical faces, found from the
        /// result: along each piece edge, where the ground just outside is carriageway → kerb face towards the road;
        /// where it is neither carriageway nor sidewalk → a face down to the ground (outer edge, ends at the map edge
        /// and dead ends: the slab is closed instead of hollow); between two sidewalk pieces → nothing.
        /// </summary>
        void Sidewalks()
        {
            var pieces = new List<Vector2[]>();
            var cur = new List<Vector2[]>(); var next = new List<Vector2[]>();
            var cand = new List<int>();
            foreach (var w in walkPolys)
            {
                cur.Clear(); cur.Add(w.p);
                float before = Mathf.Abs(Area(w.p)), after = 0;
                cand.Clear(); cand.AddRange(Query(asphaltPolys, asphaltGrid, w.mn, w.mx));
                foreach (int ci in cand)
                {
                    var C = asphaltPolys[ci].p;
                    next.Clear();
                    foreach (var q in cur)
                    {
                        if (!Overlap(q, C)) next.Add(q);
                        else Subtract(q, C, next);
                    }
                    (cur, next) = (next, cur);
                    if (cur.Count == 0) break;
                }
                foreach (var q in cur)
                {
                    float a = Area(q);
                    if (a < .002f) continue;
                    after += a;
                    pieces.Add(q);
                    for (int i = 1; i + 1 < q.Length; i++)   // CCW → (0, i+1, i) is clockwise from above
                        cells.Tri(side, V(q[0], Kerb), V(q[i + 1], Kerb), V(q[i], Kerb), UvW(q[0], 4.2f), UvW(q[i + 1], 4.2f), UvW(q[i], 4.2f));
                }
                WalkCutArea += Mathf.Max(0, before - after);
            }
            WalkPieces = pieces.Count;
            // vertical faces
            const float Sub = 1.5f;
            foreach (var q in pieces)
                for (int i = 0; i < q.Length; i++)
                {
                    Vector2 a = q[i], b = q[(i + 1) % q.Length];
                    float len = (b - a).magnitude; if (len < .02f) continue;
                    var outw = RoadNet.Right((b - a) / len);              // CCW: the outside is on the right
                    int n = Mathf.Max(1, Mathf.CeilToInt(len / Sub));
                    int runClass = -1; float runStart = 0;
                    for (int k = 0; k <= n; k++)
                    {
                        int c = k < n ? Classify(Vector2.Lerp(a, b, (k + .5f) / n) + outw * .05f) : -2;
                        if (c == runClass) continue;
                        if (runClass == 0 || runClass == 1)
                        {
                            Vector2 pa = Vector2.Lerp(a, b, runStart), pb = Vector2.Lerp(a, b, k / (float)n);
                            // seen from outside, a is on the left
                            cells.Quad(kerb, V(pa, 0), V(pa, Kerb), V(pb, Kerb), V(pb, 0), Vector2.zero, Vector2.up, Vector2.one, Vector2.right, false);
                            if (runClass == 1) KerbFaces++; else EdgeFaces++;
                        }
                        runClass = c; runStart = k / (float)n;
                    }
                }
        }

        /// <summary>0 bare ground, 1 carriageway, 2 sidewalk.</summary>
        int Classify(Vector2 p)
        {
            if (OnAsphalt(p, 0f)) return 1;
            foreach (int i in Query(walkPolys, walkGrid, p, p)) if (InConvex(walkPolys[i].p, p)) return 2;
            return 0;
        }

        /// <summary>Separating-axis test for two convex polygons (touching counts as apart).</summary>
        static bool Overlap(Vector2[] a, Vector2[] b)
        {
            return !Separated(a, b) && !Separated(b, a);
            static bool Separated(Vector2[] p, Vector2[] q)
            {
                for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
                {
                    var d = p[i] - p[j]; float l = d.magnitude;
                    if (l < 1e-3f) continue;                 // a degenerate edge has no direction (it once hid an overlap)
                    var n = RoadNet.Right(d / l);            // CCW: outward, unit
                    float min = float.MaxValue;
                    foreach (var v in q) min = Mathf.Min(min, Vector2.Dot(n, v - p[j]));
                    if (min >= -1e-4f) return true;
                }
                return false;
            }
        }

        /// <summary>P minus convex C (both CCW): the parts of P outside each edge of C in turn; adds them to `outList`.</summary>
        static void Subtract(Vector2[] P, Vector2[] C, List<Vector2[]> outList)
        {
            var rest = P;
            for (int i = 0, j = C.Length - 1; i < C.Length; j = i++)
            {
                var outside = Clip(rest, C[j], C[i], false);
                if (outside != null) outList.Add(outside);
                rest = Clip(rest, C[j], C[i], true);
                if (rest == null) return;
            }
            // what is left lies inside C: dropped
        }

        static readonly List<Vector2> clipBuf = new List<Vector2>();
        /// <summary>Convex polygon cut by the line a→b: the part on its left (keepLeft) or right. Null when (almost) empty.</summary>
        static Vector2[] Clip(Vector2[] p, Vector2 a, Vector2 b, bool keepLeft)
        {
            clipBuf.Clear();
            var d = b - a;
            float Side(Vector2 v) { float s = d.x * (v.y - a.y) - d.y * (v.x - a.x); return keepLeft ? s : -s; }
            void Add(Vector2 q) { if (clipBuf.Count == 0 || (q - clipBuf[clipBuf.Count - 1]).sqrMagnitude > 1e-8f) clipBuf.Add(q); }
            for (int i = 0; i < p.Length; i++)
            {
                Vector2 u = p[i], v = p[(i + 1) % p.Length];
                float su = Side(u), sv = Side(v);
                if (su >= 0) Add(u);
                if ((su > 0 && sv < 0) || (su < 0 && sv > 0)) Add(u + (v - u) * (su / (su - sv)));
            }
            if (clipBuf.Count > 1 && (clipBuf[0] - clipBuf[clipBuf.Count - 1]).sqrMagnitude <= 1e-8f) clipBuf.RemoveAt(clipBuf.Count - 1);
            if (clipBuf.Count < 3) return null;
            var r = clipBuf.ToArray();
            return Area(r) > 1e-4f ? r : null;
        }

        /// <summary>Signed area measured from the first vertex (keeps float precision 500 m from the origin).</summary>
        static float Area(Vector2[] p)
        {
            float a = 0; var o = p[0];
            for (int i = 1; i + 1 < p.Length; i++) { Vector2 u = p[i] - o, v = p[i + 1] - o; a += u.x * v.y - u.y * v.x; }
            return a / 2;
        }

        void Markings(RoadNet.Edge e, float s0, float s1)
        {
            float hw = e.width / 2;
            // dashed divider between the directions (or between the lanes of a one-way road)
            bool divider = !e.oneway || e.lanesF >= 2;
            float c = e.oneway ? 0 : (e.lanesB - e.lanesF) * RoadNet.LaneW / 2;
            if (divider)
                for (float s = s0 + 2; s + 3 < s1 - 2; s += 7)
                    Dash(e, s, s + 3, c, .14f);
            // solid edge lines on major roads
            if (e.Major) { Dash(e, s0 + .5f, s1 - .5f, hw - .35f, .14f); Dash(e, s0 + .5f, s1 - .5f, -hw + .35f, .14f); }
            // zebras: at junction approaches of major roads / signals, and at tagged mid-block crossings; each one only
            // where it runs kerb to kerb on this street's own asphalt (shifted away from the junction a little if the
            // kerb there is still inside another road, as at shallow merges), never two on top of each other
            var na = Net.Nodes[e.a]; var nb = Net.Nodes[e.b];
            float za = float.NaN, zb = float.NaN;
            if (na.edges.Count >= 3 && (e.Major || na.signal || na.crossing)) za = ZebraSpot(e, s0, s1, s0 + 2f, 1f, 10f);
            if (nb.edges.Count >= 3 && (e.Major || nb.signal || nb.crossing)) zb = ZebraSpot(e, s0, s1, s1 - 2f, -1f, 10f);
            if (!float.IsNaN(za) && !float.IsNaN(zb) && zb - za < 6f) zb = float.NaN;
            if (!float.IsNaN(za)) Zebra(e, za);
            if (!float.IsNaN(zb)) Zebra(e, zb);
            foreach (var cs in e.crossings)
            {
                if (cs <= s0 + 4 || cs >= s1 - 4) continue;
                float z = ZebraSpot(e, s0, s1, cs, 1f, 0f);
                for (float d = 1; float.IsNaN(z) && d <= 4; d++) { z = ZebraSpot(e, s0, s1, cs + d, 1f, 0f); if (float.IsNaN(z)) z = ZebraSpot(e, s0, s1, cs - d, 1f, 0f); }
                bool near = false; foreach (var q in Zebras) if ((q.p - RoadNet.PointAt(e, float.IsNaN(z) ? cs : z, out _)).sqrMagnitude < 25f) near = true;
                if (!float.IsNaN(z) && !near) Zebra(e, z);
                else ZebrasDropped++;
            }
        }

        /// <summary>Tests: zebras moved off a kerb that lay in another road / left out (no kerb-to-kerb spot).</summary>
        public int ZebrasMoved, ZebrasDropped;

        /// <summary>
        /// First distance from `s` (stepping 1 m along `dir`, at most `reach` m) where a zebra fits: its stripes on this
        /// edge's strip and on no other asphalt, both ends on a sidewalk (no carriageway just beyond either kerb). NaN: none.
        /// </summary>
        float ZebraSpot(RoadNet.Edge e, float s0, float s1, float s, float dir, float reach)
        {
            float hw = e.width / 2;
            for (float d = 0; d <= reach + .01f; d += 1f)
            {
                float z = s + dir * d;
                if (z - 1.6f < s0 || z + 1.6f > s1) break;
                var p = RoadNet.PointAt(e, z, out var t); var r = RoadNet.Right(t);
                bool ok = true;
                for (int side = -1; side <= 1 && ok; side += 2)
                {
                    if (OnAsphalt(p + r * side * (hw + .5f), 0f, int.MinValue)) ok = false;           // kerb end in a road
                    for (int k = -1; k <= 1 && ok; k += 2)
                        if (OnAsphalt(p + t * 1.5f * k + r * side * (hw - .5f), 0f, e.id)) ok = false;    // stripes over another road
                }
                if (ok) { if (d > 0) ZebrasMoved++; return z; }
            }
            if (reach > 0) ZebrasDropped++;
            return float.NaN;
        }

        /// <summary>A painted line along the edge, left out where it would cross another road's asphalt or a junction fill.</summary>
        void Dash(RoadNet.Edge e, float sa, float sb, float off, float w)
        {
            if (sb - sa < .3f) return;
            float run = float.NaN;
            const float St = .75f;
            int n = Mathf.Max(1, Mathf.CeilToInt((sb - sa) / St));
            for (int i = 0; i <= n; i++)
            {
                float s = Mathf.Lerp(sa, sb, i / (float)n);
                var p = RoadNet.PointAt(e, s, out var t) + RoadNet.Right(t) * off;
                bool free = !OnAsphalt(p, 0f, e.id);
                if (free && float.IsNaN(run)) run = s;
                if ((!free || i == n) && !float.IsNaN(run))
                {
                    float end = free ? s : Mathf.Max(run, s - St / 2);
                    if (end - run >= .3f) Strip(Samples(e, run, end), off - w / 2, off + w / 2, .03f, paint, 10f);
                    run = float.NaN;
                }
            }
        }

        void Zebra(RoadNet.Edge e, float s)
        {
            var p = RoadNet.PointAt(e, s, out var t); var r = RoadNet.Right(t);
            float hw = e.width / 2 - .5f;
            for (float o = -hw + .3f; o <= hw - .2f; o += 1.1f)
            {
                Vector2 a = p - t * 1.5f + r * (o - .28f), b = p + t * 1.5f + r * (o - .28f), c = p + t * 1.5f + r * (o + .28f), d = p - t * 1.5f + r * (o + .28f);
                cells.Quad(paint, V(a, .031f), V(b, .031f), V(c, .031f), V(d, .031f), Vector2.zero, Vector2.up, Vector2.one, Vector2.right, false);
            }
            Zebras.Add((p, t, e.width));
        }

        /// <summary>Zebra crossings (centre, road direction, road width): pedestrians cross here.</summary>
        public readonly List<(Vector2 p, Vector2 t, float width)> Zebras = new List<(Vector2, Vector2, float)>();

        // ---------- areas (parks, grass, parking…) ----------
        void Areas()
        {
            for (int i = 0; i < Map.areas.Length; i++)
            {
                var a = Map.areas[i];
                var poly = MapData.Poly(a.pts);
                var m = a.kind == "parking" ? asph : a.kind == "construction" || a.kind == "farmland" ? soil : grass;
                // under the asphalt (0.02): OSM grass / park polygons often reach the road centreline, and drawn at
                // 0.04 they covered the carriageway (green on the road, 2026-11-29); the road now hides the overlap
                float y = a.kind == "parking" ? .012f : .006f + (i % 4) * .0015f;
                var tris = RoadNet.Triangulate(poly);
                for (int k = 0; k < tris.Count; k += 3)
                {
                    Vector2 p0 = poly[tris[k]], p1 = poly[tris[k + 1]], p2 = poly[tris[k + 2]];
                    cells.Tri(m, V(p0, y), V(p2, y), V(p1, y), UvW(p0, 6f), UvW(p2, 6f), UvW(p1, 6f));   // CCW → clockwise from above
                }
                if (a.kind == "park" || a.kind == "grass" || a.kind == "playground") parkPolys.Add(poly);
                if (a.kind == "pitch" && Map.IsPolygon) pitchPolys.Add(poly);   // trees keep off the courts (whole neighbourhood only)
            }
        }
        readonly List<Vector2[]> parkPolys = new List<Vector2[]>();

        // ---------- buildings ----------
        void Building(int bi, MapPoly b)
        {
            var poly = MapData.Poly(b.pts);
            if (poly.Length < 3) return;
            if (Net.BlocksLanes(poly)) { SkippedBuildings++; return; }   // across the traffic lanes (e.g. the metro station box on the boulevard)
            if (RoadNet.SignedArea(poly) < 0) System.Array.Reverse(poly);   // CCW: outward = right of each edge
            float area = RoadNet.SignedArea(poly);
            if (mosqueOf != null && mosqueOf.TryGetValue(bi, out var mosque))
            {   // the mosque's own parts (BuildMosques); the footprint stays for walkers, parking strips, couriers
                BuildingPolys.Add(poly); BuildingHeights.Add(mosque.hallH); buildingGrid.Add(poly);
                mosques.Add((bi, mosque, poly));
                return;
            }
            float H(int k) => MatLib.Hash(bi, k, 4242);
            // building type from the map: school, supermarket / shop building, or housing
            var kind = Kind.Housing;
            if (b.kind == "school" || b.kind == "university" || b.kind == "kindergarten") kind = Kind.School;
            else if (b.kind == "supermarket" || b.kind == "retail" || b.kind == "commercial" || b.kind == "kiosk") kind = Kind.Market;
            bool small = area < 60 && kind == Kind.Housing;
            // floors: the map's own count when it has one; otherwise from the footprint, as in Huzurevleri the big
            // footprints are the 10–14 storey site towers and the small ones older 3–6 storey blocks
            int floors = b.levels > 0 ? b.levels
                       : kind == Kind.School ? 3 + (int)(H(1) * 2)
                       : kind == Kind.Market ? 0
                       : small ? 1 + (int)(H(1) * 2)
                       : area >= 450 ? 10 + (int)(H(1) * 5)
                       : area >= 200 ? 7 + (int)(H(1) * 6)
                       : 3 + (int)(H(1) * 4);
            float top = small ? floors * 3.2f : kind == Kind.Market ? 5.4f : GF + floors * FH + .6f;
            BuildingPolys.Add(poly); BuildingHeights.Add(top); buildingGrid.Add(poly);
            var wall = kind == Kind.School ? SchoolWall() : wallMats[(int)(H(2) * wallMats.Length) % wallMats.Length];
            int glassHex = GlassCols[(int)(H(3) * GlassCols.Length) % GlassCols.Length];
            float balStyle = kind == Kind.Housing ? H(4) : 1f;   // < .35 solid panels, < .7 glass, else no balconies
            string label = !string.IsNullOrEmpty(b.name) ? b.name : kind == Kind.School ? "OKUL" : null;
            bool nameDone = label == null;

            if (kit != null && UsesKit(small, kind)) SetPalette(bi, wall, glassHex, kind);
            var col = new GameObject("BuildingWalls"); col.layer = BuildingLayer; col.transform.SetParent(transform, false);
            for (int i = 0; i < poly.Length; i++)
            {
                Vector2 p0 = poly[i], p1 = poly[(i + 1) % poly.Length];
                float len = (p1 - p0).magnitude; if (len < .3f) continue;
                var t = (p1 - p0) / len; var n = RoadNet.Right(t);
                // one rotated child collider per wall, for the bus and the chase camera
                var mid = (p0 + p1) / 2 - n * .3f;
                var wgo = new GameObject("Wall"); wgo.layer = BuildingLayer; wgo.transform.SetParent(col.transform, false);
                wgo.transform.SetPositionAndRotation(new Vector3(mid.x, top / 2, mid.y), Quaternion.LookRotation(new Vector3(n.x, 0, n.y)));
                var bc = wgo.AddComponent<BoxCollider>(); bc.size = new Vector3(len + .3f, top, .6f);

                bool facesStreet = Facade(bi, i, p0, p1, len, t, n, floors, top, small, kind, wall, glassHex, balStyle);
                // the map's name for the building (a site): lettering over the entrance on its first street side
                if (!nameDone && facesStreet && len > 6) { nameDone = true; NameSign(label, p0, p1, t, n, kind); }
            }
            // roof cap + parapet
            var tris = RoadNet.Triangulate(poly);
            for (int k = 0; k < tris.Count; k += 3)
            {
                Vector2 a = poly[tris[k]], bb = poly[tris[k + 1]], c = poly[tris[k + 2]];
                cells.Tri(roof, V(a, top), V(c, top), V(bb, top), a / 4, c / 4, bb / 4);
            }
            bool kitted = UsesKit(small, kind);
            for (int i = 0; i < poly.Length; i++)
            {
                Vector2 p0 = poly[i], p1 = poly[(i + 1) % poly.Length]; float len = (p1 - p0).magnitude; if (len < .3f) continue;
                var t = (p1 - p0) / len; var n = RoadNet.Right(t); var mid = (p0 + p1) / 2;
                var rot = Quaternion.LookRotation(new Vector3(n.x, 0, n.y));
                (kitted ? farBatch : batch).Box(new Vector3(mid.x, top + .25f, mid.y), rot, new Vector3(len + .3f, .5f, .3f), cornice);
                if (kitted && kit != null)
                {
                    // cornice: frieze over the last floor, projecting moulding, parapet (1.1 m from top - 0.6)
                    kit.Add(nearBatch, "K_Cornice", Matrix4x4.TRS(new Vector3(mid.x, top - .6f, mid.y), rot, new Vector3(len + .3f, 1, 1)), pal, castFor: KitCasts);
                    // corner pilaster at the start vertex, square to the mean of the two walls' normals
                    Vector2 pp = poly[(i - 1 + poly.Length) % poly.Length];
                    var tp = (p0 - pp).normalized; var nm = (RoadNet.Right(tp) + n).normalized;
                    if ((p0 - pp).magnitude >= .3f && nm.sqrMagnitude > .01f)
                    {
                        var prot = Quaternion.LookRotation(new Vector3(nm.x, 0, nm.y));
                        kit.Add(nearBatch, "C_PilasterStone", Matrix4x4.TRS(V(p0, 0), prot, new Vector3(1, GF, 1)), pal);
                        kit.Add(nearBatch, "C_Pilaster", Matrix4x4.TRS(V(p0, GF), prot, new Vector3(1, top + .5f - GF, 1)), pal);
                    }
                }
            }
            if (!small && kind == Kind.Housing) RoofClutter(bi, poly, top, area);
            if (kitted && kit != null) KitBuildings++;
        }

        bool UsesKit(bool small, Kind kind) => !small && kind != Kind.Market;

        // kit parts that cast shadows (overhangs and things standing out); wall panels, frames, glass do not (the shell does)
        static bool KitCasts(string role) => role == "KSlab" || role == "KTrim" || role == "KBalPanel" || role == "KAwning" || role == "KAC"
                                            || role == "KSolar" || role == "KTank" || role == "KTankBlack";

        enum Kind { Housing, School, Market }

        Material schoolWall;
        Material SchoolWall()
        {
            if (schoolWall == null) { schoolWall = MatLib.Make(Color.white, .05f, 0f, FacadeTexture(MatLib.Hex(0xe9b25a), 11)); schoolWall.name = "PlasterSchool"; }
            return schoolWall;
        }

        /// <summary>Raised lettering on the facade (site names from the map, "OKUL", "MARKET").</summary>
        void NameSign(string text, Vector2 p0, Vector2 p1, Vector2 t, Vector2 n, Kind kind)
        {
            var mid = (p0 + p1) / 2;
            float len = (p1 - p0).magnitude;
            float y = kind == Kind.Market ? 4.5f : GF + .55f;
            var holder = new GameObject("BinaAdi").transform;
            holder.SetParent(transform, false);
            // a TextMesh reads correctly from its parent's -z side: face the parent into the wall
            holder.SetPositionAndRotation(new Vector3(mid.x + n.x * .2f, y, mid.y + n.y * .2f), Quaternion.LookRotation(new Vector3(-n.x, 0, -n.y)));
            string up = text.ToUpper(new System.Globalization.CultureInfo("tr-TR"));
            float size = Mathf.Min(kind == Kind.Housing ? .045f : kind == Kind.School ? .13f : .08f, .8f * len / (4.35f * up.Length));
            var tm = StreetFurniture.Label(holder, up, Vector3.zero, size, kind == Kind.School ? Color.white : kind == Kind.Market ? Color.white : MatLib.Hex(0x3a2f26));
            if (kind == Kind.School)   // white letters on a navy board, like Turkish school name boards
                batch.Box(new Vector3(mid.x + n.x * .12f, y, mid.y + n.y * .12f), Quaternion.LookRotation(new Vector3(n.x, 0, n.y)), new Vector3(Mathf.Min(len * .8f, up.Length * size * 30f + 1f), size * 9f, .1f), MatLib.Flat(MatLib.Hex(0x1d3d7a), .4f));
            tm.fontStyle = FontStyle.Bold;
            if (kind == Kind.Market)   // a red board behind the white letters
                batch.Box(new Vector3(mid.x + n.x * .12f, y, mid.y + n.y * .12f), Quaternion.LookRotation(new Vector3(n.x, 0, n.y)), new Vector3(Mathf.Min(len * .8f, up.Length * 1.2f), .9f, .1f), MatLib.Flat(MatLib.Hex(0xc8302a), .4f));
        }

        // ---------- real shops (OpenStreetMap shop/amenity points) ----------
        readonly List<(Vector2 p, string label, bool pharmacy)> pois = new List<(Vector2, string, bool)>();
        readonly HashSet<int> poiUsed = new HashSet<int>();

        static string ShopLabel(string kind)
        {
            switch (kind)
            {
                case "pharmacy": return "ECZANE";
                case "supermarket": return "MARKET";
                case "convenience": return "BAKKAL";
                case "pastry": case "bakery": return "PASTANE";
                case "clothes": return "GİYİM";
                case "shoes": return "AYAKKABI";
                case "fast_food": return "DÖNER";
                case "ice_cream": return "DONDURMA";
                case "alcohol": return "TEKEL";
                case "cafe": return "KAFE";
                case "restaurant": return "LOKANTA";
                case "hairdresser": return "KUAFÖR";
                case "butcher": return "KASAP";
                case "greengrocer": return "MANAV";
                case "bank": return "BANKA";
                default: return null;
            }
        }

        void CollectPois()
        {
            pois.Clear(); poiUsed.Clear();
            if (Map.shops == null) return;
            foreach (var s in Map.shops)
            {
                var l = ShopLabel(s.kind);
                if (l != null) pois.Add((new Vector2(s.x, s.z), l, s.kind == "pharmacy"));
            }
        }

        /// <summary>Real shops whose point lies in front of this wall (within 16 m): bay index → (label, pharmacy).</summary>
        List<(int bay, string label, bool pharmacy)> PoisOn(Vector2 p0, Vector2 t, Vector2 n, float len, int bays, bool facesStreet)
        {
            List<(int, string, bool)> l = null;
            if (bays < 1) return null;
            float s0 = len / 2 - bays * Bay / 2;   // where bay 0 starts along the wall
            for (int i = 0; i < pois.Count; i++)
            {
                if (poiUsed.Contains(i)) continue;
                var d = pois[i].p - p0;
                float along = Vector2.Dot(d, t), outw = Vector2.Dot(d, n);
                if (along < -1 || along > len + 1 || outw > 16) continue;
                // OSM often puts the shop's point inside its building: take it on the street side wall (up to 20 m in)
                if (outw < -3 && !(facesStreet && outw > -20)) continue;
                poiUsed.Add(i);
                (l ??= new List<(int, string, bool)>()).Add((Mathf.Clamp(Mathf.FloorToInt((along - s0) / Bay), 0, bays - 1), pois[i].label, pois[i].pharmacy));
            }
            return l;
        }

        /// <summary>Turkish pharmacy sign: a white box with a red "E", standing out from the wall.</summary>
        void PharmacySign(Vector3 at, Vector2 t, Vector2 n)
        {
            var rot = Quaternion.LookRotation(new Vector3(t.x, 0, t.y));   // board plane across the wall: seen along the street
            batch.Box(at, rot, new Vector3(.7f, .7f, .08f), MatLib.Flat(Color.white, .4f));                 // thin along the street
            batch.Box(at - new Vector3(n.x, 0, n.y) * .5f, Quaternion.LookRotation(new Vector3(n.x, 0, n.y)), new Vector3(.05f, .05f, .5f), frame);   // arm to the wall
            foreach (int s in new[] { -1, 1 })
            {
                // the letter on each face, readable from that side (a TextMesh reads from its parent's -z side)
                var h = new GameObject("EczaneE").transform; h.SetParent(transform, false);
                h.SetPositionAndRotation(at + new Vector3(t.x, 0, t.y) * s * .05f, Quaternion.LookRotation(new Vector3(t.x, 0, t.y) * -s));
                var tm = StreetFurniture.Label(h, "E", Vector3.zero, .09f, MatLib.Hex(0xd21f26));
                tm.fontStyle = FontStyle.Bold;
            }
        }

        /// <summary>Faces a road within 24 m; `major` = that road is a main road (shops line those).</summary>
        bool FacesStreet(Vector2 mid, Vector2 n, out bool major)
        {
            major = false;
            var probe = mid + n * 9f;
            var e = Net.Nearest(probe, out var s, out var lat);
            if (e == null) return false;
            var p = RoadNet.PointAt(e, s, out _);
            major = e.Major;
            return (p - mid).magnitude < 24f && Vector2.Dot(p - mid, n) > 2f;
        }

        /// <returns>whether this wall faces a street</returns>
        bool Facade(int bi, int ei, Vector2 p0, Vector2 p1, float len, Vector2 t, Vector2 n, int floors, float top, bool small,
                    Kind kind, Material wall, int glassHex, float balStyle)
        {
            var n3 = new Vector3(n.x, 0, n.y);
            var rot = Quaternion.LookRotation(n3); var glassRot = Quaternion.LookRotation(-n3);
            Vector3 P(float u, float y, float o) { var q = (p0 + p1) / 2 + t * u + n * o; return new Vector3(q.x, y, q.y); }
            float H(int k) => MatLib.Hash(bi * 64 + ei, k, 5151);
            var glass = Glass(glassHex);
            int bays = Mathf.Max(1, Mathf.FloorToInt(len / Bay));
            float sp = len / bays;
            if (small)
            {
                // kiosk / garage / shed: plain wall, one door-window
                WallQuad(p0, p1, 0, top, wall, sp, 0, true);
                return false;
            }
            bool facesStreet = FacesStreet((p0 + p1) / 2, n, out bool major);
            if (kind == Kind.Market)
            {
                var realM = PoisOn(p0, t, n, len, bays, facesStreet);
                if (realM != null) RealShops += realM.Count;   // the supermarket in its own building: the MARKET board
                // supermarket / shop building: one tall glazed storey, the "MARKET" board is the name sign
                for (int b = 0; b < bays; b++)
                {
                    float u = -len / 2 + sp * (b + .5f);
                    batch.Box(P(u, 1.7f, .05f), rot, new Vector3(sp * .9f, 3.2f, .1f), shopFrame);
                    if (facesStreet) batch.Add(QuadLit, P(u, 1.7f, .106f), glassRot, new Vector3(sp * .82f, 3f, 1), Glass(0x8d9ba8), false);
                }
                WallQuad(p0, p1, 3.3f, top, wall, sp, 3.3f, true);
                if (facesStreet && len > 8 && !marketSigned.Contains(bi)) { marketSigned.Add(bi); NameSign("MARKET", p0, p1, t, n, Kind.Market); }
                return facesStreet;
            }
            // Fixed-width bays (Bay = the kit's module width) centred on the wall; what no bay fits into is plain wall
            // at both ends (the old layout stretched the bays to the wall instead; kit parts cannot stretch).
            int kb = Mathf.Max(0, Mathf.FloorToInt((len - 2 * KitEnd) / Bay));
            float u0 = -kb * Bay / 2;
            float U(int b) => u0 + Bay * (b + .5f);
            float endW = (len - kb * Bay) / 2;   // plain width at each end
            var real = PoisOn(p0, t, n, len, kb, facesStreet);      // real shops of the map in front of / behind this wall
            bool useKit = kit != null;
            Matrix4x4 M(float u, float y, float sx = 1, float sy = 1) => Matrix4x4.TRS(P(u, y, 0), rot, new Vector3(sx, sy, 1));
            void Part(string name, float u, float y, float sx = 1, float sy = 1, bool lit = false) { if (useKit) kit.Add(nearBatch, name, M(u, y, sx, sy), pal, castFor: KitCasts, lit: lit); }

            Shell(p0, p1, len, top, wall, kb, floors);
            // shops line the main roads; on side streets only some blocks have them; a real shop opens one anyway
            bool street = kind == Kind.Housing && (real != null || facesStreet && (major || H(90) < .3f));
            // the block's entrance: on its first street side, the bay nearest the middle without a real shop
            int entrance = -1;
            if (kind == Kind.Housing && facesStreet && !entranceDone.Contains(bi) && kb >= (street ? 2 : 1))
            {
                for (int k = 0; k < kb && entrance < 0; k++)
                {
                    int b = (kb - 1) / 2 + ((k & 1) == 0 ? k / 2 : -(k + 1) / 2);
                    if (b < 0 || b >= kb) continue;
                    bool isReal = false; if (real != null) foreach (var r in real) if (r.bay == b) isReal = true;
                    if (!isReal) entrance = b;
                }
                if (entrance >= 0) entranceDone.Add(bi);
            }
            if (RecordGardens && kind == Kind.Housing && facesStreet)
                gardenFaces.Add(new GardenFace { bi = bi, p0 = p0, p1 = p1, t = t, n = n, shop = street, wall = wall,
                                                 entrance = entrance >= 0 ? (Vector2?)((p0 + p1) / 2 + t * U(entrance)) : null });

            // ground floor: stone band (far) / stone parts (near); shops with signs on the street side
            farBatch.Box(P(0, GF / 2, -.05f), rot, new Vector3(len + .12f, GF, .22f), stone);
            farBatch.Box(P(0, GF + .07f, .02f), rot, new Vector3(len + .12f, .14f, .3f), sill);
            Part("K_Band", 0, GF - .02f, len + .3f);
            if (endW > .01f) { Part("P_Stone", -len / 2 + endW / 2, 0, endW, GF); Part("P_Stone", len / 2 - endW / 2, 0, endW, GF); }
            for (int b = 0; b < kb; b++)
            {
                float u = U(b);
                if (b == entrance)
                {
                    farBatch.Box(P(u, 1.4f, .07f), rot, new Vector3(1.7f, 2.8f, .1f), shopFrame);
                    farBatch.Box(P(u, 1.25f, .13f), rot, new Vector3(1.4f, 2.5f, .02f), doorMats[0] ?? shopFrame);
                    Part("G_Entrance", u, 0, lit: true);
                    Entrances++;
                }
                else if (street)
                {
                    var shopGlass = Glass(GlassCols[(int)(H(b) * GlassCols.Length) % GlassCols.Length]);
                    farBatch.Box(P(u, 1.45f, .07f), rot, new Vector3(Bay * .84f, 2.7f, .1f), shopFrame);
                    bool shut = H(43 + b) < .16f, shopLit = !shut && H(44 + b) < .8f;   // most shops lit in the evening
                    farBatch.Add(shopLit ? QuadLit : QuadDark, P(u, 1.45f, .126f), glassRot, new Vector3(Bay * .76f, 2.5f, 1), shopGlass, false);
                    string realLabel = null; bool pharmacy = false;
                    if (real != null) foreach (var r in real) if (r.bay == b) { realLabel = r.label; pharmacy = r.pharmacy; }
                    int sc = pharmacy ? 0xf0f0f0 : SignCols[(int)(H(20 + b) * SignCols.Length) % SignCols.Length];
                    var signM = MatLib.Flat(MatLib.Hex(sc), .55f);
                    farBatch.Box(P(u, 3.25f, .1f), rot, new Vector3(Bay * .86f, .55f, .16f), signM);
                    if (realLabel != null) CityBuilder.ShopSignNames[CityBuilder.ShopSigns.Count] = realLabel;
                    CityBuilder.ShopSigns.Add((P(u, 3.25f, .18f), rot, Bay * .86f, sc));
                    bool awning = !pharmacy && H(40 + b) < .3f;
                    var awnM = MatLib.Flat(MatLib.Hex(SignCols[(int)(H(41 + b) * SignCols.Length) % SignCols.Length]), .2f);
                    if (pharmacy) PharmacySign(P(u - Bay * .45f, 3.1f, .75f), t, n);
                    else if (awning) farBatch.Box(P(u, 2.85f, .72f), rot * Quaternion.Euler(10f, 0, 0), new Vector3(Bay * .8f, .08f, 1.4f), awnM);
                    if (useKit)
                    {
                        pal["KShopPane"] = shopGlass; pal["KSign"] = signM; pal["KAwning"] = awnM;
                        Part("G_Shop", u, 0, lit: shopLit); Part("X_Sign", u, 0);
                        if (awning) Part("X_Awning", u, 0);
                        else if (realLabel == null && shut) { Part("X_Kepenk", u, 0); Kepenks++; }   // closed for the day
                    }
                    if (realLabel != null) RealShops++;
                }
                else
                {
                    // the stone band's face is at +.06 (centre -.05, depth .22): the glass used to sit exactly on it and
                    // z-fought (ground-floor windows flickering, 2026-11-29); the frame was buried inside the stone
                    farBatch.Box(P(u, 1.9f, .08f), rot, new Vector3(1.36f, 1.46f, .04f), sill, false, true);   // proud frame .06–.10
                    bool gl = WindowLit(H(79 + b * 16));
                    farBatch.Add(gl ? QuadLit : QuadDark, P(u, 1.9f, .106f), glassRot, new Vector3(1.2f, 1.3f, 1), glass, false);
                    Part("G_Window", u, 0, lit: gl);
                }
            }
            // upper floors: windows (far: a glass pane on the shell's painted window; near: recessed kit windows)
            bool balcCol = balStyle < .7f && len > 6;
            string rail = balStyle < .35f ? "X_RailSolid" : balStyle < .55f ? "X_RailGlass" : "X_RailIron";
            for (int fl = 0; fl < floors; fl++)
            {
                float fy = GF + fl * FH;
                if (endW > .01f) { Part("P_Wall", -len / 2 + endW / 2, fy, endW, FH); Part("P_Wall", len / 2 - endW / 2, fy, endW, FH); }
            }
            for (int b = 0; b < kb; b++)
            {
                float u = U(b);
                bool bal = balcCol && (kb < 3 || b % 2 == 1);
                for (int fl = 0; fl < floors; fl++)
                {
                    float fy = GF + fl * FH;
                    Windows++;
                    float h = H(60 + b * 16 + fl);
                    // lit at night: a third of the windows, never one behind a fully closed shutter (h > .86 below)
                    bool lit = WindowLit(H(80 + b * 16 + fl)) && !(h >= .1f && h > .86f);
                    if (!bal)
                    {
                        farBatch.Add(lit ? QuadLit : QuadDark, P(u, fy + FH * .58f, .012f), glassRot, new Vector3(Bay * .38f, FH * .48f, 1), glass, false);
                        if (h < .1f)
                        {   // AC outdoor unit: the kit puts it at x +1.18 in the part's frame, which is −t along the wall
                            farBatch.Box(P(u - 1.18f, fy + 1.43f, .27f), rot, new Vector3(.76f, .54f, .3f), acM, true, true);
                            Part("U_Window", u, fy, lit: lit); Part("X_AC", u, fy);
                        }
                        else
                        {
                            Part("U_Window", u, fy, lit: lit);
                            if (h > .86f) Part("X_ShutterClosed", u, fy);
                            else if (h > .68f) Part("X_Shutter", u, fy);
                        }
                        continue;
                    }
                    float bw = Bay * .88f;
                    farBatch.Box(P(u, fy + .02f, .62f), rot, new Vector3(bw, .18f, 1.24f), slab);
                    if (balStyle < .35f)
                    {
                        farBatch.Box(P(u, fy + .6f, 1.2f), rot, new Vector3(bw, 1f, .1f), SolidPanel(wall));
                    }
                    else
                    {
                        farBatch.Box(P(u, fy + 1.13f, 1.22f), rot, new Vector3(bw, .05f, .07f), frame, true, true);
                        farBatch.Box(P(u, fy + .62f, 1.22f), rot, new Vector3(bw, .95f, .02f), Glass(0x9fb6c8));
                    }
                    Part("U_Balcony", u, fy, lit: lit); Part(rail, u, fy);
                    CityBuilder.Balconies.Add((P(u, fy + .11f, 1.22f), rot, bw, balStyle < .35f));
                    BalconyCount++;
                }
            }
            return facesStreet;
        }

        const float KitEnd = .3f;   // at least this much plain wall at each end of a wall (room for the corner pilaster)
        readonly HashSet<int> entranceDone = new HashSet<int>();
        /// <summary>Tests: apartment entrances and closed shop shutters (kepenk) laid out.</summary>
        public int Entrances, Kepenks;

        /// <summary>
        /// The building's shell wall (always drawn, the skyline and what far buildings show): the facade texture with a
        /// painted window per bay and floor over the bays, plain plaster (the texture's window-free strip) at the
        /// ends, under the first floor and over the last one. The kit parts stand 0.12 m in front of it near the camera.
        /// </summary>
        void Shell(Vector2 p0, Vector2 p1, float len, float top, Material m, int bays, int floors)
        {
            var t = (p1 - p0) / len;
            if (bays == 0) { PlainQuad(p0, p1, 0, top, m); return; }
            float sa = len / 2 - bays * Bay / 2, sb = len / 2 + bays * Bay / 2;
            Vector2 A = p0 + t * sa, B = p0 + t * sb;
            if (sa > .01f) { PlainQuad(p0, A, 0, top, m); PlainQuad(B, p1, 0, top, m); }
            PlainQuad(A, B, 0, GF, m);
            PlainQuad(A, B, top - .6f, top, m);
            // seen from outside: p0 is on the left
            float y1 = top - .6f;
            cells.Quad(m, V(A, GF), V(A, y1), V(B, y1), V(B, GF), new Vector2(0, 0), new Vector2(0, floors), new Vector2(bays, floors), new Vector2(bays, 0), true);
        }

        /// <summary>Wall without windows: the facade texture's plain strip (u .03–.25) stretched over it.</summary>
        void PlainQuad(Vector2 a, Vector2 b, float y0, float y1, Material m)
        {
            cells.Quad(m, V(a, y0), V(a, y1), V(b, y1), V(b, y0), new Vector2(.03f, y0 / FH), new Vector2(.03f, y1 / FH), new Vector2(.25f, y1 / FH), new Vector2(.25f, y0 / FH), true);
        }

        /// <summary>The kit materials of building bi (its plaster, glass, frames, shutters…); per-bay ones are set by Facade.</summary>
        void SetPalette(int bi, Material wall, int glassHex, Kind kind)
        {
            float H(int k) => MatLib.Hash(bi, k, 6363);
            pal ??= new Kit.Palette(kit, frameWhite);
            int wi = System.Array.IndexOf(wallMats, wall);
            if (kind == Kind.School && plainSchool == null)
            {
                plainSchool = MatLib.Make(Color.white, .05f, 0f, PlainTexture(MatLib.Hex(0xe9b25a), 11)); plainSchool.name = "PlasterKitSchool";
            }
            pal["KWall"] = wi >= 0 ? plainMats[wi] : plainSchool;
            pal["KStone"] = kitStone;
            pal["KPane"] = Glass(glassHex);
            pal["KFrame"] = H(1) < .75f ? frameWhite : frame;       // white PVC mostly, some anthracite aluminium
            pal["KSill"] = sill;
            pal["KTrim"] = SolidPanel(wall);
            pal["KShutter"] = shutterMats[(int)(H(2) * 3) % 3];
            pal["KRail"] = frame;
            pal["KSlab"] = slab;
            pal["KBalPanel"] = SolidPanel(wall);
            pal["KBalGlass"] = Glass(0x9fb6c8);
            pal["KAC"] = acM;
            pal["KDark"] = darkM;
            pal["KMetal"] = metalM;
            pal["KShopFrame"] = shopFrame;
            pal["KShopPane"] = Glass(0x8d9ba8);
            pal["KSign"] = MatLib.Flat(MatLib.Hex(SignCols[0]), .55f);
            pal["KAwning"] = pal["KSign"];
            pal["KKepenk"] = kepenkM;
            pal["KDoor"] = doorMats[(int)(H(3) * 3) % 3];
            pal["KBlue"] = blueM;
            pal["KRoof"] = roof;
            pal["KSolar"] = solarM;
            pal["KTank"] = tankM;
            pal["KTankBlack"] = tankBlackM;
        }

        readonly HashSet<int> marketSigned = new HashSet<int>();
        /// <summary>Tests: shop boards that carry a real shop's type from the map.</summary>
        public int RealShops;

        readonly Dictionary<Material, Material> panelCache = new Dictionary<Material, Material>();
        Material SolidPanel(Material wall)
        {
            if (!panelCache.TryGetValue(wall, out var m))
            {
                int wi = Mathf.Max(0, System.Array.IndexOf(wallMats, wall));
                Color.RGBToHSV(MatLib.Hex(Walls[wi]), out var h, out var s, out var v);
                m = MatLib.Flat(Color.HSVToRGB(h, s, Mathf.Min(1, v + .06f)), .1f);
                panelCache[wall] = m;
            }
            return m;
        }

        /// <summary>Wall face from y0 to y1; UV: one texture tile per bay (sp) and floor (FH) above `vBase`.</summary>
        void WallQuad(Vector2 p0, Vector2 p1, float y0, float y1, Material m, float sp, float vBase, bool plain)
        {
            float len = (p1 - p0).magnitude;
            float u1 = plain ? len / 3f : len / sp, v0 = plain ? y0 / 3f : (y0 - vBase) / FH, v1 = plain ? y1 / 3f : (y1 - vBase) / FH;
            // seen from outside: p0 is on the left
            cells.Quad(m, V(p0, y0), V(p0, y1), V(p1, y1), V(p1, y0), new Vector2(0, v0), new Vector2(0, v1), new Vector2(u1, v1), new Vector2(u1, v0), true);
        }

        void RoofClutter(int bi, Vector2[] poly, float top, float area)
        {
            var c = Vector2.zero; foreach (var p in poly) c += p; c /= poly.Length;
            var solar = MatLib.Flat(MatLib.Hex(0x1f3550), .85f, .5f);
            var tank = MatLib.Flat(MatLib.Hex(0xeeeeee), .6f, .3f);
            var south = Quaternion.Euler(0, 180, 0);   // all solar heaters face south
            // near: a stair / lift housing on bigger roofs (where a 4 x 4.4 m square around the centre fits)
            bool house = false;
            if (kit != null && area > 140 && MatLib.Hash(bi, 29, 4242) < .7f)
            {
                house = true;
                foreach (var d in new[] { new Vector2(-2, -2.2f), new Vector2(2, -2.2f), new Vector2(2, 2.2f), new Vector2(-2, 2.2f) })
                    if (!RoadNet.Inside(poly, c + d)) house = false;
                if (house) kit.Add(nearBatch, "R_Penthouse", Matrix4x4.TRS(new Vector3(c.x, top, c.y), Quaternion.identity, Vector3.one), pal, castFor: KitCasts);
            }
            int n = 2 + (int)(MatLib.Hash(bi, 30, 4242) * 4);
            for (int k = 0; k < n; k++)
            {
                var p = c + new Vector2(MatLib.Hash(bi, 31 + k, 4242) - .5f, MatLib.Hash(bi, 41 + k, 4242) - .5f) * 10f;
                if (!RoadNet.Inside(poly, p)) continue;
                farBatch.Box(new Vector3(p.x, top + .9f, p.y), south * Quaternion.Euler(-34f, 0, 0), new Vector3(1.1f, .06f, 2), solar, true, true);
                farBatch.Add(MeshBatch.Cyl, new Vector3(p.x, top + 1.6f, p.y + 1.1f), Quaternion.Euler(0, 0, 90), new Vector3(1f, .6f, 1f), tank, true, true);
                if (kit == null) continue;
                if (house && Mathf.Abs(p.x - c.x) < 3.4f && Mathf.Abs(p.y - c.y) < 3.6f) continue;   // inside the housing
                float h = MatLib.Hash(bi, 51 + k, 4242);
                string part = h < .62f ? "R_Solar" : h < .86f ? "R_Tank" : "R_Antenna";
                var rot = part == "R_Solar" ? south : Quaternion.Euler(0, h * 720f, 0);
                kit.Add(nearBatch, part, Matrix4x4.TRS(new Vector3(p.x, top, p.y), rot, Vector3.one), pal, castFor: KitCasts);
            }
            // near: a terrace railing on the parapet of some roofs (2 m segments)
            if (kit != null && MatLib.Hash(bi, 28, 4242) < .3f)
                for (int i = 0; i < poly.Length; i++)
                {
                    Vector2 a = poly[i], b = poly[(i + 1) % poly.Length]; float len = (b - a).magnitude; if (len < 1.5f) continue;
                    var t = (b - a) / len; var nn = RoadNet.Right(t); var rot = Quaternion.LookRotation(new Vector3(nn.x, 0, nn.y));
                    int segs = Mathf.Max(1, Mathf.RoundToInt(len / 2f)); float sl = len / segs;
                    for (int s = 0; s < segs; s++)
                    {
                        var q = a + t * (sl * (s + .5f));
                        kit.Add(nearBatch, "R_Rail", Matrix4x4.TRS(new Vector3(q.x, top + .56f, q.y), rot, new Vector3(sl / 2f, 1, 1)), pal);
                    }
                }
        }

        // ---------- trees and lamps ----------
        void TreesAndLamps()
        {
            var plane = Resources.Load<GameObject>("Models/Tree_Plane");
            var cypress = Resources.Load<GameObject>("Models/Tree_Cypress");
            var palm = Resources.Load<GameObject>("Models/Tree_Palm");
            var turunc = Resources.Load<GameObject>("Models/Tree_Turunc");   // Adana's street tree (bitter orange)
            var pine = Resources.Load<GameObject>("Models/Tree_Pine");       // kızılçam, the region's pine
            // kinds: 0 çınar, 1 servi, 2 palmiye, 3 turunç, 4 kızılçam
            var spots = new List<(Vector2 p, int kind, float s)>();
            for (int i = 0; i + 1 < Map.trees.Length; i += 2) spots.Add((new Vector2(Map.trees[i], Map.trees[i + 1]), 0, 1.1f));
            // park trees on a jittered grid
            for (int pi = 0; pi < parkPolys.Count; pi++)
            {
                var poly = parkPolys[pi];
                Vector2 mn = poly[0], mx = poly[0]; foreach (var p in poly) { mn = Vector2.Min(mn, p); mx = Vector2.Max(mx, p); }
                for (float x = mn.x + 4; x < mx.x - 2; x += 9)
                    for (float z = mn.y + 4; z < mx.y - 2; z += 9)
                    {
                        int hx = Mathf.RoundToInt(x), hz = Mathf.RoundToInt(z);
                        if (MatLib.Hash(hx, hz, 61) > .45f) continue;
                        var p = new Vector2(x + (MatLib.Hash(hx, hz, 62) - .5f) * 5, z + (MatLib.Hash(hx, hz, 63) - .5f) * 5);
                        // parks: kızılçam groves, çınar, some servi
                        float hk = MatLib.Hash(hx, hz, 64);
                        if (RoadNet.Inside(poly, p)) spots.Add((p, hk < .4f ? 4 : hk < .8f ? 0 : 1, (hk < .4f ? .85f : 1f) + MatLib.Hash(hx, hz, 65) * .4f));
                    }
            }
            // street trees on the sidewalks (palms on the boulevard), lamps on the kerb
            var pole = MatLib.Flat(MatLib.Hex(0x3b4048), .6f, .5f);
            var lampM = MatLib.Emissive(Color.white, MatLib.Hex(0xfff3c8), .4f);
            lampHeadM = lampM;
            StreetKit.Set("KLampLens", lampM);
            foreach (var e in Net.Edges)
            {
                float s0 = Net.Nodes[e.a].radius + 8, s1 = e.len - Net.Nodes[e.b].radius - 8;
                float hw = e.width / 2;
                for (float s = s0; s < s1; s += 11)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        int hs = e.id * 1000 + (int)s * 2 + (side > 0 ? 1 : 0);
                        if (MatLib.Hash(hs, 1, 71) > (e.Major ? .65f : .55f)) continue;
                        var p = RoadNet.PointAt(e, s, out var t) + RoadNet.Right(t) * side * (hw + 1.5f);
                        // boulevards: palms and çınar; side streets: rows of turunç (some çınar)
                        float hk = MatLib.Hash(hs, 2, 71);
                        int kind = e.Major ? (hk < .5f ? 2 : 0) : (hk < .8f ? 3 : 0);
                        spots.Add((p, kind, kind == 3 ? .9f + MatLib.Hash(hs, 3, 71) * .25f : .85f + MatLib.Hash(hs, 3, 71) * .3f));
                    }
                float step = e.Major ? 26 : 34;
                for (float s = s0 - 4; s < s1 + 4; s += step)
                {
                    int side = e.Major || ((int)(s / step) % 2 == 0) ? 1 : -1;
                    for (int k = 0; k < (e.Major ? 2 : 1); k++, side = -side)
                    {
                        var p = RoadNet.PointAt(e, s, out var t); var r = RoadNet.Right(t) * side;
                        var at = p + r * (hw + .5f);
                        if (InsideBuilding(at) || OnCarriageway(at) || OnAsphalt(at, .3f)) continue;   // a lamp once stood in the middle of a road
                        var basePos = new Vector3(at.x, Kerb, at.y);
                        var head = basePos + Vector3.up * 6.6f - new Vector3(r.x, 0, r.y) * 1.2f;
                        // far / Düşük: the old pole and boxes; near: the Blender lamp (swan-neck arm, LED head)
                        farBatch.Add(MeshBatch.Cyl, basePos + Vector3.up * 3.3f, Quaternion.identity, new Vector3(.16f, 3.3f, .16f), pole);
                        farBatch.Box((basePos + Vector3.up * 6.6f + head) / 2, Quaternion.LookRotation(new Vector3(r.x, 0, r.y)), new Vector3(.08f, .08f, 1.25f), pole);
                        farBatch.Box(head - Vector3.up * .05f, Quaternion.LookRotation(new Vector3(r.x, 0, r.y)), new Vector3(.32f, .14f, .7f), lampM);
                        StreetKit.Add(nearBatch, "Lamp", basePos, Quaternion.LookRotation(new Vector3(-r.x, 0, -r.y)));
                        lampSpots.Add((at, r, e.Major));
                        CityBuilder.StreetLamps.Add(head - Vector3.up * .2f);
                        CamObstacles.Segments.Add((new Vector3(at.x, 0, at.y), basePos + Vector3.up * 6.8f, .55f));
                        CamObstacles.Segments.Add((basePos + Vector3.up * 6.6f, head, .6f));
                        Lamps++;
                    }
                }
            }
            foreach (var (p, kind, s) in spots)
            {
                // (OnRoad sees only the nearest street: at a shallow merge a tree stood in the other street's lanes)
                if (InsideBuilding(p) || OnRoad(p, 1.2f) || InTurningCircle(p) || OnAsphalt(p, 1f)) continue;
                if (InMosqueYard(p) || OnCourt(p)) continue;   // şadırvan / minaret bases, sports pitches (OsmExtras.cs)
                var prefab = kind == 0 ? plane : kind == 1 ? cypress : kind == 2 ? palm : kind == 3 ? (turunc ?? plane) : (pine ?? plane);
                if (prefab == null) continue;
                if (kind == 3) { Turunc++; if (Turunc == 12) SampleTurunc = p; }
                else if (kind == 4) { Pines++; if (Pines == 5) SamplePine = p; }
                var go = Instantiate(prefab, new Vector3(p.x, OnSidewalk(p) ? Kerb : .04f, p.y), Quaternion.Euler(0, MatLib.Hash(Mathf.RoundToInt(p.x * 7), Mathf.RoundToInt(p.y * 7), 66) * 360, 0), transform);
                // no two alike: a little taller or squatter per tree
                float hy = .88f + MatLib.Hash(Mathf.RoundToInt(p.x * 5), Mathf.RoundToInt(p.y * 5), 67) * .3f;
                go.transform.localScale = new Vector3(s, s * hy, s);
                // camera keep-out: only the crown's core, the boulevard median trees stand right next to the lanes
                // (the grid's 2.6 m radius pulled the chase camera onto the dolmuş roof all along 80. Yıl Caddesi)
                CityBuilder.TreeCanopies.Add(new Vector3(p.x, p.y, (kind == 1 ? .7f : kind == 3 ? 1.1f : 1.6f) * s));
                Trees++;
            }
        }

        bool InsideBuilding(Vector2 p) => buildingGrid.Inside(p);

        readonly List<(Vector2 at, Vector2 r, bool major)> lampSpots = new List<(Vector2, Vector2, bool)>();

        /// <summary>
        /// Street dressing from the Blender kit that the code-built street never had (near band only, so Düşük and
        /// the far distance stay as before): litter bins by some lamps, benches along the park edges, a pedestrian
        /// crossing sign before every zebra on the right-hand kerb, concrete electricity poles with three wires along
        /// side streets. Placement by MatLib.Hash, never Rng; nothing on asphalt, in a building or a turning circle.
        /// </summary>
        void StreetDressing()
        {
            if (StreetKit.K == null) return;
            // always there (no old version to stand in), on the detail layer (Orta 80 m, Düşük 45 m); own root so
            // tests can switch it off with the rest of the kit (StreetKit.TestOff)
            var root = new GameObject("StreetDressing"); root.transform.SetParent(transform, false);
            StreetKit.DressRoot = root;
            var dress = new MeshBatch { Lazy = Game.OsmBig };
            bool Free(Vector2 p, float pad) => !InsideBuilding(p) && !OnCarriageway(p) && !OnAsphalt(p, pad) && !InTurningCircle(p);
            // bins: beside a quarter of the lamps, 1.3 m along the kerb
            for (int i = 0; i < lampSpots.Count; i++)
            {
                var (at, r, major) = lampSpots[i];
                if (MatLib.Hash(i, 1, 9301) > .25f) continue;
                var along = new Vector2(-r.y, r.x);
                var p = at + along * 1.3f + r * .15f;
                if (!Free(p, .3f)) continue;
                StreetKit.Add(dress, "Bin", V(p, Kerb), Quaternion.LookRotation(new Vector3(-r.x, 0, -r.y)), detail: true);
                CamObstacles.Segments.Add((V(p, 0), V(p, 1.1f), .3f));
                StreetKit.Bins++;
            }
            // benches: along the park edges, facing into the park
            foreach (var poly in parkPolys)
            {
                bool ccw = RoadNet.SignedArea(poly) > 0;
                for (int i = 0; i < poly.Length; i++)
                {
                    Vector2 a = poly[i], b = poly[(i + 1) % poly.Length]; float len = (b - a).magnitude; if (len < 8) continue;
                    var t = (b - a) / len; var inward = ccw ? -RoadNet.Right(t) : RoadNet.Right(t);
                    for (float s = 6; s < len - 4; s += 22)
                    {
                        if (MatLib.Hash(Mathf.RoundToInt(a.x + t.x * s), Mathf.RoundToInt(a.y + t.y * s), 9302) > .5f) continue;
                        var p = a + t * s + inward * 1.6f;
                        if (!RoadNet.Inside(poly, p) || !Free(p, 1f)) continue;
                        // the bench's front (+z) faces into the park, its back to the street
                        StreetKit.Add(dress, "Bench", V(p, .04f), Quaternion.LookRotation(new Vector3(inward.x, 0, inward.y)), detail: true);
                        benchSpots.Add(p);
                        StreetKit.Benches++;
                    }
                }
            }
            // crossing signs: before each zebra, on the right-hand kerb of both approaches, facing the drivers
            foreach (var (zp, zt, w) in Zebras)
                for (int d = -1; d <= 1; d += 2)
                {
                    var dir = zt * d;                                   // traffic heading along dir drives on its right
                    var p = zp + RoadNet.Right(dir) * (w / 2 + .45f) - dir * 2.2f;
                    if (!Free(p, .2f)) continue;
                    StreetKit.Add(dress, "Sign_Crossing", V(p, Kerb), Quaternion.LookRotation(new Vector3(-dir.x, 0, -dir.y)), detail: true);
                    CamObstacles.Segments.Add((V(p, 0), V(p, 3f), .3f));
                    StreetKit.CrossingSigns++;
                }
            // electricity poles: side streets, left kerb (lamps alternate sides there), every ~36 m, wires between them
            var wireM = MatLib.Flat(MatLib.Hex(0x1a1b1d), .3f);
            foreach (var e in Net.Edges)
            {
                if (e.Major || e.len < 60) continue;
                float s0 = Net.Nodes[e.a].radius + 10, s1 = e.len - Net.Nodes[e.b].radius - 10;
                Vector3? last = null;
                for (float s = s0; s <= s1; s += 36)
                {
                    var p0 = RoadNet.PointAt(e, s, out var t); var r = -RoadNet.Right(t);
                    var p = p0 + r * (e.width / 2 + 1.9f);
                    if (!Free(p, .4f) || InsideBuilding(p + r * .6f)) { last = null; continue; }
                    var basePos = V(p, Kerb);
                    StreetKit.Add(dress, "PowerPole", basePos, Quaternion.LookRotation(new Vector3(t.x, 0, t.y)), detail: true);
                    CamObstacles.Segments.Add((V(p, 0), V(p, 9f), .4f));
                    StreetKit.Poles++;
                    // three wires from the insulators (cross-arm across the street: x = ±0.75, 0) to the last pole, sagging 0.4 m
                    var across = new Vector3(r.x, 0, r.y);
                    if (last.HasValue)
                        foreach (float x in new[] { -.75f, 0f, .75f })
                        {
                            // the cross-arm runs along the pole's local x = up × t = -right(t) … the street side
                            var a = last.Value + Vector3.up * 8.6f - across * x; var b = basePos + Vector3.up * 8.6f - across * x;
                            var m = (a + b) / 2 + Vector3.down * .4f;
                            foreach (var (u, v) in new[] { (a, m), (m, b) })
                            {
                                float l = (v - u).magnitude;
                                dress.Box((u + v) / 2, Quaternion.LookRotation(v - u), new Vector3(.025f, .025f, l), wireM, false, true);
                            }
                            StreetKit.Wires++;
                        }
                    last = basePos;
                }
            }
            dress.Flush(root.transform, "Dress");
        }

        /// <summary>Free ground for a street object: not in a building, on asphalt or in a turning circle.</summary>
        public bool FreeSpot(Vector2 p, float pad) => !InsideBuilding(p) && !OnCarriageway(p) && !OnAsphalt(p, pad) && !InTurningCircle(p);

        // ---------- parked cars ----------
        readonly List<(Vector2 p, float r)> reserved = new List<(Vector2, float)>();
        /// <summary>No parked car within r of p (stop kerbs, the bus start).</summary>
        public void ReserveKerb(Vector2 p, float r) => reserved.Add((p, r));
        public int Parked;

        /// <summary>
        /// Cars, vans and pickups parked along both kerbs of two-way side streets (the parking strips), with gaps,
        /// clear of junctions, crossings and stops. Merged per material into a few meshes (they never move);
        /// one plain box collider each so the dolmuş can scrape them.
        /// </summary>
        public void BuildParking(Vector2 busStart)
        {
            ReserveKerb(busStart, 15f);
            string[] names = { "Models/Car", "Models/Van", "Models/Pickup" };
            // One renderer per model part, all sharing the model's meshes: the GPU Resident Drawer instances them.
            // (Merging copied every car's vertices: 1288 cars = 10 M vertices, ~0,5 GB on the 1 km map.)
            var parts = new List<(Mesh mesh, Matrix4x4 m, Material[] mats)>[3];
            var dims = new[] { new Vector3(1.85f, 1.5f, 4.4f), new Vector3(1.9f, 1.95f, 4.7f), new Vector3(1.9f, 1.85f, 5.1f) };
            for (int k = 0; k < 3; k++)
            {
                var pf = Resources.Load<GameObject>(names[k]);
                parts[k] = new List<(Mesh, Matrix4x4, Material[])>();
                if (pf == null) continue;
                var root = pf.transform.worldToLocalMatrix;
                foreach (var mf in pf.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mr = mf.GetComponent<MeshRenderer>(); var mesh = mf.sharedMesh;
                    if (mr == null || mesh == null) continue;
                    parts[k].Add((mesh, root * mf.transform.localToWorldMatrix, mr.sharedMaterials));
                }
            }
            if (parts[0].Count == 0) return;
            int[] cols = { 0xd7dde3, 0x2e3440, 0xa33a32, 0x3a6ea5, 0xf0f0f0, 0x4d5a45, 0x8a8f96, 0x1f2a44, 0x6b1f2a, 0xf2f2ef };
            var paintCache = new Dictionary<(Material, int), Material>();
            Material Paint(Material src, int hex)
            {
                if (!paintCache.TryGetValue((src, hex), out var m)) { m = new Material(src) { name = src.name }; MatLib.SetColor(m, MatLib.Hex(hex)); paintCache[(src, hex)] = m; }
                return m;
            }
            // per (model part, colour) material arrays, shared by every car of that colour
            var matCache = new Dictionary<(Material[], int), Material[]>();
            Material[] Mats(Material[] src, int hex)
            {
                if (matCache.TryGetValue((src, hex), out var a)) return a;
                a = new Material[src.Length];
                for (int i = 0; i < src.Length; i++)
                    a[i] = src[i] != null && src[i].name.ToLowerInvariant().StartsWith("paint") ? Paint(src[i], hex) : src[i];
                return matCache[(src, hex)] = a;
            }
            var carRoot = new GameObject("ParkedCars").transform; carRoot.SetParent(transform, false);
            var colRoot = new GameObject("ParkedColliders").transform; colRoot.SetParent(transform, false);
            // whole-neighbourhood map: ~4200 cars = 21 000 part renderers, most of them far away; their renderers are
            // made per 60 m cell only near the camera (LazyCells); the colliders stay
            bool lazy = Game.OsmBig && Application.isPlaying;
            var lazyCars = new Dictionary<(int, int), List<(int kind, Matrix4x4 M, int col)>>();
            void Spawn(Transform parent, int kind, Matrix4x4 M, int col)
            {
                foreach (var part in parts[kind])
                {
                    var pm = M * part.m;
                    var pg = new GameObject("ParkedPart") { layer = MeshBatch.DetailLayer };   // culled with the other detail
                    pg.transform.SetParent(parent, false);
                    pg.transform.SetPositionAndRotation(pm.GetPosition(), pm.rotation);
                    pg.transform.localScale = pm.lossyScale;
                    pg.AddComponent<MeshFilter>().sharedMesh = part.mesh;
                    var mats = Mats(part.mats, col);
                    if (LazyCells.Remap != null) { var rm = new Material[mats.Length]; for (int i = 0; i < mats.Length; i++) rm[i] = LazyCells.Remap(mats[i]); mats = rm; }
                    pg.AddComponent<MeshRenderer>().sharedMaterials = mats;
                }
            }
            foreach (var e in Net.Edges)
            {
                if (e.parking <= 0) continue;
                float s0 = Net.Nodes[e.a].radius + 7, s1 = e.len - Net.Nodes[e.b].radius - 7;
                for (int side = -1; side <= 1; side += 2)
                    for (float s = s0; s < s1; s += 5.8f)
                    {
                        int h = e.id * 4096 + (int)(s * 2) * 2 + (side > 0 ? 1 : 0);
                        if (MatLib.Hash(h, 1, 5353) > .42f) continue;                       // gaps
                        var c = RoadNet.PointAt(e, s, out var t);
                        var dir = side > 0 ? t : -t;                                        // parked facing that side's traffic
                        var p = c + RoadNet.Right(t) * side * (e.width / 2 - 1.15f);
                        bool skip = false;
                        foreach (var r in reserved) if ((r.p - p).sqrMagnitude < r.r * r.r) { skip = true; break; }
                        foreach (var z in Zebras) if ((z.p - p).sqrMagnitude < 7f * 7f) { skip = true; break; }
                        if (skip) continue;
                        float hk = MatLib.Hash(h, 2, 5353);
                        int kind = hk < .12f && parts[1].Count > 0 ? 1 : hk < .2f && parts[2].Count > 0 ? 2 : 0;
                        int col = cols[(int)(MatLib.Hash(h, 3, 5353) * cols.Length) % cols.Length];
                        var rot = Quaternion.Euler(0, Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg + (MatLib.Hash(h, 4, 5353) - .5f) * 4f, 0);
                        var M = Matrix4x4.TRS(new Vector3(p.x, .02f, p.y), rot, Vector3.one);
                        if (lazy)
                        {
                            var key = (Mathf.FloorToInt(p.x / 60f), Mathf.FloorToInt(p.y / 60f));
                            if (!lazyCars.TryGetValue(key, out var lst)) lazyCars[key] = lst = new List<(int, Matrix4x4, int)>();
                            lst.Add((kind, M, col));
                        }
                        else Spawn(carRoot, kind, M, col);
                        var go = new GameObject("Parked"); go.transform.SetParent(colRoot, false);
                        go.transform.SetPositionAndRotation(new Vector3(p.x, .05f + dims[kind].y / 2, p.y), rot);
                        go.AddComponent<BoxCollider>().size = dims[kind];
                        Parked++;
                    }
            }
            foreach (var kv in lazyCars)
            {
                var list = kv.Value;
                LazyCells.Get().AddSpawner(parent =>
                {
                    var cell = new GameObject("ParkedCell").transform; cell.SetParent(parent, false);
                    foreach (var (kind, M, col) in list) Spawn(cell, kind, M, col);
                    return cell.gameObject;
                }, new Vector2((kv.Key.Item1 + .5f) * 60f, (kv.Key.Item2 + .5f) * 60f), carRoot, "ParkedCell");
            }
        }

        /// <summary>Inside a building or within `pad` metres of one of its walls.</summary>
        public bool InsideBuildingPad(Vector2 p, float pad) => buildingGrid.InsidePad(p, pad);

        bool OnRoad(Vector2 p, float pad)
        {
            var e = Net.Nearest(p, out _, out var lat);
            return e != null && Mathf.Abs(lat) < e.width / 2 + pad;
        }

        /// <summary>On some road's asphalt (another edge passing close by) or inside a junction's filled area.</summary>
        bool OnCarriageway(Vector2 p)
        {
            if (OnRoad(p, -.15f) || InTurningCircle(p)) return true;
            Net.EdgesNear(p, 30f, nearBuf);   // junction fills are at most ~15 m across
            foreach (int ei in nearBuf)
            {
                var e = Net.Edges[ei];
                var na = Net.Nodes[e.a]; if (na.radius > 0 && (p - na.p).sqrMagnitude < na.radius * na.radius) return true;
                var nb = Net.Nodes[e.b]; if (nb.radius > 0 && (p - nb.p).sqrMagnitude < nb.radius * nb.radius) return true;
            }
            return false;
        }

        readonly List<int> nearBuf = new List<int>();
        bool OnSidewalk(Vector2 p) => OnWalk(p);

        /// <summary>Bus spawn: right lane of the longest stretch of the named road, mid-way, facing a→b.</summary>
        public void SpawnOn(string road, out Vector2 pos, out float heading) => SpawnOn(road, Map.StartNear, out pos, out heading);

        public void SpawnOn(string road, Vector2 near, out Vector2 pos, out float heading)
        {
            // the named road's segment (at least 40 m long) whose middle is closest to `near` (the map centre; on the
            // whole-neighbourhood map the old 1 km map's centre): the longest segment sat at the edge of the 1 km
            // extract, in empty fields
            RoadNet.Edge best = null; float bestD = float.MaxValue;
            foreach (var e in Net.Edges)
            {
                if (e.name != road || e.len < 40) continue;
                float d = (RoadNet.PointAt(e, e.len / 2, out _) - near).sqrMagnitude;
                if (d < bestD) { bestD = d; best = e; }
            }
            if (best == null) best = Net.Edges[0];
            // mid-way, unless driving dead straight from there leaves the asphalt within the first 45 m (the road
            // bends or narrows after a junction: a first-time player rode up the kerb into a sign pole, 2026-12-30);
            // then the spot on the same stretch with the longest clear run ahead, the one nearest the middle on a tie
            float sBest = best.len / 2, clearBest = ClearAhead(best, sBest);
            if (clearBest < 45f)
                for (float s = 12f; s <= best.len - 12f; s += 4f)
                {
                    float c = ClearAhead(best, s);
                    if (c > clearBest + .5f || (c > clearBest - .5f && Mathf.Abs(s - best.len / 2) < Mathf.Abs(sBest - best.len / 2))) { clearBest = Mathf.Max(c, clearBest); sBest = s; }
                }
            SpawnClear = clearBest;
            var p = RoadNet.PointAt(best, sBest, out var t);
            pos = p + RoadNet.Right(t) * best.DriveLane;
            heading = Mathf.Atan2(t.x, t.y);
        }

        /// <summary>Tests: metres of asphalt straight ahead of the spawn point (capped at 70).</summary>
        public float SpawnClear;

        /// <summary>How far the dolmuş stays on asphalt driving straight from s metres along e in its lane (both sides of the body), up to 70 m.</summary>
        float ClearAhead(RoadNet.Edge e, float s)
        {
            var p = RoadNet.PointAt(e, s, out var t); var r = RoadNet.Right(t);
            var from = p + r * e.DriveLane;
            for (float d = 0; d <= 70f; d += 2f)
            {
                var q = from + t * d;
                if (!OnAsphalt(q + r * 1.2f, 0f) || !OnAsphalt(q - r * 1.2f, 0f)) return d;
            }
            return 70f;
        }
    }

    /// <summary>Hand-built meshes merged per (material, 60 m cell), like MeshBatch but for arbitrary quads/triangles.</summary>
    public class CellMeshes
    {
        const float Cell = 60f;
        class B { public Material m; public bool shadows; public int cx, cz; public readonly List<Vector3> v = new List<Vector3>(); public readonly List<Vector2> uv = new List<Vector2>(); public readonly List<int> t = new List<int>(); }
        readonly Dictionary<(Material, int, int, bool), B> map = new Dictionary<(Material, int, int, bool), B>();

        B Get(Material m, Vector3 at, bool shadows)
        {
            int cx = Mathf.FloorToInt(at.x / Cell), cz = Mathf.FloorToInt(at.z / Cell);
            var k = (m, cx, cz, shadows);
            if (!map.TryGetValue(k, out var b)) { b = new B { m = m, shadows = shadows, cx = cx, cz = cz }; map[k] = b; }
            return b;
        }

        /// <summary>a→b→c→d clockwise as seen from the front.</summary>
        public void Quad(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, bool shadows)
        {
            var B = Get(m, (a + c) / 2, shadows); int i = B.v.Count;
            B.v.Add(a); B.v.Add(b); B.v.Add(c); B.v.Add(d);
            B.uv.Add(ua); B.uv.Add(ub); B.uv.Add(uc); B.uv.Add(ud);
            B.t.Add(i); B.t.Add(i + 1); B.t.Add(i + 2); B.t.Add(i); B.t.Add(i + 2); B.t.Add(i + 3);
        }

        /// <summary>a→b→c clockwise as seen from the front.</summary>
        public void Tri(Material m, Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc)
        {
            var B = Get(m, (a + b + c) / 3, false); int i = B.v.Count;
            B.v.Add(a); B.v.Add(b); B.v.Add(c); B.uv.Add(ua); B.uv.Add(ub); B.uv.Add(uc);
            B.t.Add(i); B.t.Add(i + 1); B.t.Add(i + 2);
        }

        public void Flush(Transform parent, string name)
        {
            foreach (var b in map.Values)
            {
                var mesh = new Mesh { indexFormat = IndexFormat.UInt32, name = $"{name}_{b.m.name}_{b.cx}_{b.cz}" };
                mesh.SetVertices(b.v); mesh.SetUVs(0, b.uv); mesh.SetTriangles(b.t, 0);
                mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
                if (Application.isPlaying) mesh.UploadMeshData(true);
                var go = new GameObject(mesh.name);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = b.m;
                r.shadowCastingMode = b.shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                go.isStatic = true;
            }
            map.Clear();
        }
    }
}
