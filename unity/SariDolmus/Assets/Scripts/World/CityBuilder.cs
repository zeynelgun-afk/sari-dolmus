using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SariDolmus
{
    /// <summary>
    /// Builds the whole city procedurally at startup: ground, blocks, parks, apartments,
    /// trees, street furniture, road markings, outer ring and parked cars.
    /// If a Blender-made prefab exists under Resources/Models (e.g. "Tree_Plane"), it is used instead
    /// of the placeholder geometry.
    /// </summary>
    public class CityBuilder : MonoBehaviour
    {
        const float FH = 3.2f, GF = 3.8f, BY = 0.2f;

        static readonly int[] Walls = { 0xe8dcc4, 0xd9c2a0, 0xf1e6d2, 0xc9a98a, 0xe4d6bd, 0xd7cbb8, 0xbfae95 };
        static readonly int[] GlassCols = { 0x5d6f82, 0x5d6f82, 0x6a7f94, 0x4e5d6d, 0xa8997f, 0x8d9ba8, 0xc9bea8, 0x7a8a76 };
        static readonly int[] SignCols = { 0xc8452f, 0x2f7d5b, 0x2b5fa8, 0xe0a020, 0x7a2f5c, 0x2a2d33, 0xf0f0f0 };
        static readonly int[] CarCols = { 0xd7dde3, 0x2e3440, 0xa33a32, 0x3a6ea5, 0xf0f0f0, 0x4d5a45 };

        /// <summary>Building footprints (x, z, w, d) for the minimap.</summary>
        public static readonly List<Vector4> Footprints = new List<Vector4>();
        /// <summary>Tree canopies (x, z, radius) for camera avoidance.</summary>
        public static readonly List<Vector3> TreeCanopies = new List<Vector3>();
        /// <summary>Street lamp heads (world positions) for night lighting.</summary>
        public static readonly List<Vector3> StreetLamps = new List<Vector3>();
        /// <summary>
        /// Recorded for FacadeLife (runtime, not baked): shop sign boards (centre, outward rotation, width, colour)
        /// and balconies (centre of the front rail at slab level, outward rotation, width, railing style). Recording
        /// does not touch Rng, so the layout and the baked scene stay the same.
        /// </summary>
        public static readonly List<(Vector3 pos, Quaternion rot, float width, int color)> ShopSigns = new List<(Vector3, Quaternion, float, int)>();
        public static readonly List<(Vector3 pos, Quaternion rot, float width, bool solid)> Balconies = new List<(Vector3, Quaternion, float, bool)>();
        /// <summary>Real map: sign index → the shop's real type name from OpenStreetMap (ECZANE, DÖNER…); FacadeLife uses it.</summary>
        public static readonly Dictionary<int, string> ShopSignNames = new Dictionary<int, string>();

        MeshBatch batch;
        Material[] plasters;
        Material stoneMat, roofMat, curbMat, sideMat, grassMat, corniceMat;

        bool emit = true;

        /// <summary>
        /// Builds the city. With emitGeometry=false only the gameplay data (collision rects, blocks, footprints)
        /// is produced — used when the scene already contains the baked city ("CityBaked", see CityBake.cs).
        /// Rng is consumed identically in both modes, so missions/traffic stay deterministic.
        /// </summary>
        public void Build(bool emitGeometry = true)
        {
            emit = emitGeometry;
            MatLib.DryRun = !emitGeometry;   // baked scene: consume Rng, allocate no textures
            try { BuildInner(); } finally { MatLib.DryRun = false; }
        }

        void BuildInner()
        {
            batch = new MeshBatch();
            City.Rects.Clear(); City.Blocks.Clear(); Footprints.Clear(); TreeCanopies.Clear(); StreetLamps.Clear(); CamObstacles.Segments.Clear();
            ShopSigns.Clear(); Balconies.Clear(); ShopSignNames.Clear();

            var asph = MatLib.Make(Color.white, 0.08f, 0f, MatLib.Asphalt(), new Vector2(90, 90));
            asph.name = "Asphalt";
            sideMat = MatLib.Make(Color.white, 0.15f, 0f, MatLib.Sidewalk(), new Vector2(11, 11)); sideMat.name = "Sidewalk";
            grassMat = MatLib.Make(Color.white, 0.05f, 0f, MatLib.Grass(), new Vector2(8, 8)); grassMat.name = "Grass";
            curbMat = MatLib.Flat(MatLib.Hex(0xbdb6aa), 0.2f);
            roofMat = MatLib.Flat(MatLib.Hex(0x8d8a86), 0.1f);
            corniceMat = MatLib.Flat(MatLib.Hex(0x9b9488), 0.15f);
            stoneMat = MatLib.Make(Color.white, 0.12f, 0f, MatLib.Stone(), new Vector2(6, 1)); stoneMat.name = "Stone";
            plasters = new Material[Walls.Length];
            for (int i = 0; i < Walls.Length; i++)
            {
                plasters[i] = MatLib.Make(Color.white, 0.05f, 0f, MatLib.Plaster(MatLib.Hex(Walls[i])), new Vector2(3, 2));
                plasters[i].name = "Plaster" + i;
            }
            // Faz 4: surface relief (normal maps are Rng-free, so the layout does not move)
            MatLib.SetNormal(asph, MatLib.AsphaltNormal(), .6f);
            MatLib.SetNormal(sideMat, MatLib.SidewalkNormal(), .8f);
            MatLib.SetNormal(stoneMat, MatLib.StoneNormal(), 1f);
            var plasterN = MatLib.PlasterNormal();
            foreach (var p in plasters) MatLib.SetNormal(p, plasterN, .5f);

            // ground
            if (emit)
            {
                var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.name = "Ground";
                ground.transform.SetParent(transform, false);
                ground.transform.localScale = Vector3.one * (City.T + 260f) / 10f;
                ground.GetComponent<MeshRenderer>().sharedMaterial = asph;
                MeshBatch.Kill(ground.GetComponent<Collider>());
            }

            var trees = new List<Vector4>();   // x, z, rotY, scale
            var bollards = new List<Vector3>();
            var lamps = new List<Vector3>();

            for (int i = 0; i < City.N; i++)
                for (int j = 0; j < City.N; j++)
                {
                    float cx = City.BlockC(i), cz = City.BlockC(j);
                    bool park = City.Parks.Contains(i + "," + j);
                    City.Blocks.Add(new Vector2(cx, cz));
                    City.Rects.Add(new Rect2(cx - City.B / 2, cx + City.B / 2, cz - City.B / 2, cz + City.B / 2));
                    // raised sidewalk slab (curb)
                    batch.Box(new Vector3(cx, 0.1f, cz), Quaternion.identity, new Vector3(City.B, 0.2f, City.B), sideMat, false);

                    if (park)
                    {
                        float inner = City.B - 2 * City.SW;
                        batch.Box(new Vector3(cx, 0.2f, cz), Quaternion.identity, new Vector3(inner, 0.3f, inner), grassMat, false);
                        for (int k = 0; k < 14; k++)
                            trees.Add(new Vector4(cx + (Rng.Next() - .5f) * (inner - 6), cz + (Rng.Next() - .5f) * (inner - 6), Rng.Next() * 360f, 1f + Rng.Next() * .5f));
                        var bench = MatLib.Flat(MatLib.Hex(0x8a5a35), 0.3f);
                        batch.Box(new Vector3(cx, .55f, cz + 4), Quaternion.identity, new Vector3(4, .5f, 1.2f), bench);
                        batch.Box(new Vector3(cx, .55f, cz - 4), Quaternion.identity, new Vector3(4, .5f, 1.2f), bench);
                    }
                    else
                    {
                        float inner = City.B - 2 * City.SW, half = inner / 2;
                        int split = Rng.Next() < .35f ? 1 : 2;
                        for (int a = 0; a < split; a++)
                            for (int b2 = 0; b2 < 2; b2++)
                            {
                                float w = split == 1 ? inner - 1 : half - 1, d = half - 1;
                                float x = split == 1 ? cx : cx - half / 2 + a * half, z = cz - half / 2 + b2 * half;
                                MakeBuilding(x, z, w, d, 2 + (int)(Rng.Next() * 6), new Vector2(cx, cz), inner, null, false);
                            }
                    }

                    // sidewalk props
                    var sides = new[] { (0, -1, false), (0, 1, false), (-1, 0, true), (1, 0, true) };
                    foreach (var (sx, sz, rot) in sides)
                    {
                        for (float s = -City.B / 2 + 6; s <= City.B / 2 - 6; s += 11)
                        {
                            var p = rot ? new Vector2(cx + sx * (City.B / 2 - 2), cz + s) : new Vector2(cx + s, cz + sz * (City.B / 2 - 2));
                            if (Rng.Next() < .75f) trees.Add(new Vector4(p.x, p.y, Rng.Next() * 360f, .8f + Rng.Next() * .3f));
                        }
                        if (Rng.Next() < .55f)
                            for (float s = -City.B / 4; s <= City.B / 4; s += 2.3f)
                                bollards.Add(rot ? new Vector3(cx + sx * (City.B / 2 - .6f), .2f, cz + s) : new Vector3(cx + s, .2f, cz + sz * (City.B / 2 - .6f)));
                    }
                    foreach (var (sx, sz) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) })
                        lamps.Add(new Vector3(cx + sx * (City.B / 2 - 1.2f), .2f, cz + sz * (City.B / 2 - 1.2f)));
                }

            BuildTrees(trees);
            foreach (var l in lamps)
            {
                StreetLamps.Add(l + Vector3.up * 5.85f);
                // pole 0..6 m + head box (.4 × .9) at 6.2 m: clearance covers the head
                CamObstacles.Segments.Add((new Vector3(l.x, 0, l.z), new Vector3(l.x, 6.4f, l.z), .65f));
            }
            BuildStreetFurniture(bollards, lamps);
            BuildRoadMarkings();

            // outer ring of buildings so the city feels closed
            for (float s = City.H0 - 10; s < City.T / 2 + 10; s += 22)
            {
                var ring = new[]
                {
                    (s, City.H0 - 14, new Vector2(0, 1)), (s, City.T / 2 + 14, new Vector2(0, -1)),
                    (City.H0 - 14, s, new Vector2(1, 0)), (City.T / 2 + 14, s, new Vector2(-1, 0)),
                };
                foreach (var (x, z, f) in ring)
                {
                    bool vert = f.x != 0;
                    MakeBuilding(x, z, vert ? 14 : 20, vert ? 20 : 14, 3 + (int)(Rng.Next() * 5), null, 0, new[] { f }, true);
                }
            }
            float big = 1e4f;
            City.Rects.Add(new Rect2(-big, big, -big, City.H0));
            City.Rects.Add(new Rect2(-big, big, City.T / 2, big));
            City.Rects.Add(new Rect2(-big, City.H0, -big, big));
            City.Rects.Add(new Rect2(City.T / 2, big, -big, big));

            BuildParkedCars();
            if (!emit) return;
            batch.Flush(transform, "City");
            if (!Application.isPlaying) return;   // baked city gets baked box-projected probes from CityBake

            // one realtime reflection probe so glass and car paint pick up the sky/city
            var probeGo = new GameObject("ReflectionProbe");
            probeGo.transform.SetParent(transform, false);
            probeGo.transform.position = new Vector3(0, 12, 0);
            var probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.size = new Vector3(City.T + 120, 120, City.T + 120);
            probe.resolution = 256;
            probe.RenderProbe();
        }

        // ---------- apartments ----------
        void MakeBuilding(float x, float z, float w, float d, int floors, Vector2? blockC, float inner, Vector2[] faces, bool noRoof)
        {
            Footprints.Add(new Vector4(x, z, w, d));
            float h = GF + floors * FH + .7f;
            int col = Rng.Int(Walls.Length);
            batch.Box(new Vector3(x, h / 2 + BY, z), Quaternion.identity, new Vector3(w, h, d), plasters[col]);
            batch.Box(new Vector3(x, GF / 2 + BY, z), Quaternion.identity, new Vector3(w + .12f, GF, d + .12f), stoneMat);
            batch.Box(new Vector3(x, BY + GF + .07f, z), Quaternion.identity, new Vector3(w + .12f, .14f, d + .12f), MatLib.Flat(MatLib.Hex(0xcfc8bb)));
            batch.Box(new Vector3(x, h + BY + .27f, z), Quaternion.identity, new Vector3(w + .35f, .55f, d + .35f), corniceMat);
            batch.Box(new Vector3(x, h + BY + .01f, z), Quaternion.identity, new Vector3(w - .2f, .02f, d - .2f), roofMat);

            var frameC = MatLib.Hex(Rng.Pick(new[] { 0xf2f2ee, 0xf2f2ee, 0xf2f2ee, 0x3b3f45, 0x6b4a32 }));
            string style = Rng.Next() < .7f ? Rng.Pick(new[] { "bars", "bars", "glass", "solid" }) : null;
            var frameM = MatLib.Flat(frameC, 0.5f);
            var sillM = MatLib.Flat(MatLib.Hex(0xd8d2c6), 0.3f);
            var railM = MatLib.Flat(MatLib.Hex(0x2d3035), 0.6f, 0.6f);
            Color.RGBToHSV(MatLib.Hex(Walls[col]), out var hh, out var ss, out var vv);
            var solidM = MatLib.Flat(Color.HSVToRGB(hh, ss, Mathf.Min(1, vv + .06f)), 0.1f);
            var slabM = MatLib.Flat(MatLib.Hex(0xbdb7ac), 0.1f);
            var acM = MatLib.Flat(MatLib.Hex(0xe9e9e6), 0.5f);

            var faceList = faces ?? new[] { new Vector2(0, 1), new Vector2(0, -1), new Vector2(1, 0), new Vector2(-1, 0) };
            foreach (var f in faceList)
            {
                float nx = f.x, nz = f.y;
                float fw = nx != 0 ? d : w, half = nx != 0 ? w / 2 : d / 2;
                var n = new Vector3(nx, 0, nz);
                var tdir = new Vector3(nz, 0, -nx);
                var rot = Quaternion.LookRotation(n);          // local +z = outward normal
                var glassRot = Quaternion.LookRotation(-n);    // Unity quads face -z
                Vector3 P(float u, float y, float outOff) => new Vector3(x, y, z) + tdir * u + n * (half + outOff);
                bool street = !blockC.HasValue || (nx * (x - blockC.Value.x) + nz * (z - blockC.Value.y) + half > inner / 2 - 1.5f);
                int bays = Mathf.Max(1, Mathf.FloorToInt(fw / 3.4f));
                float sp = fw / bays;
                for (int b = 0; b < bays; b++)
                {
                    float u = -fw / 2 + sp * (b + .5f);
                    if (street)
                    {
                        batch.Box(P(u, BY + 1.45f, .1f), rot, new Vector3(sp * .84f, 2.7f, .1f), MatLib.Flat(MatLib.Hex(0x2a2d33), .5f, .3f));
                        batch.Add(MeshBatch.Quad, P(u, BY + 1.45f, .156f), glassRot, new Vector3(sp * .76f, 2.5f, 1), GlassMat(Rng.Pick(GlassCols)), false);
                        int signCol = Rng.Pick(SignCols);
                        batch.Box(P(u, BY + 3.3f, .13f), rot, new Vector3(sp * .86f, .55f, .16f), MatLib.Flat(MatLib.Hex(signCol), .55f));
                        ShopSigns.Add((P(u, BY + 3.3f, .21f), rot, sp * .86f, signCol));
                        if (Rng.Next() < .35f)
                            batch.Box(P(u, BY + 2.9f, .75f), rot * Quaternion.Euler(10f, 0, 0), new Vector3(sp * .8f, .08f, 1.4f), MatLib.Flat(MatLib.Hex(Rng.Pick(SignCols)), .2f));
                    }
                    else
                    {
                        batch.Box(P(u, BY + 2, .06f), rot, new Vector3(1.46f, 1.46f, .12f), frameM, false);
                        batch.Add(MeshBatch.Quad, P(u, BY + 2, .121f), glassRot, new Vector3(1.3f, 1.3f, 1), GlassMat(Rng.Pick(GlassCols)), false);
                    }
                    bool balCol = style != null && (bays < 3 || b % 2 == 0);
                    for (int fl = 0; fl < floors; fl++)
                    {
                        float fy = BY + GF + fl * FH;
                        bool bal = balCol;
                        float ww = bal ? 1.2f : 1.3f, wh = bal ? 2.3f : 1.45f, cy = bal ? fy + 1.3f : fy + 1.75f;
                        batch.Box(P(u, cy, .06f), rot, new Vector3(ww + .16f, wh + .16f, .12f), frameM, false, detail: true);
                        batch.Box(P(u, cy, .125f), rot, new Vector3(.05f, wh, .02f), frameM, false, detail: true);
                        batch.Add(MeshBatch.Quad, P(u, cy, .122f), glassRot, new Vector3(ww, wh, 1), GlassMat(Rng.Pick(GlassCols)), false);
                        if (!bal) batch.Box(P(u, cy - wh / 2 - .08f, .14f), rot, new Vector3(ww + .34f, .07f, .28f), sillM, false, detail: true);
                        if (Rng.Next() < .13f) batch.Box(P(u + (bal ? -1 : 1) * (ww / 2 + .55f), cy - .25f, .18f), rot, new Vector3(.8f, .55f, .34f), acM, true, detail: true);
                        if (bal)
                        {
                            float bw = sp * .9f;
                            batch.Box(P(u, fy + .02f, .62f), rot, new Vector3(bw, .18f, 1.24f), slabM);
                            Balconies.Add((P(u, fy + .11f, 1.22f), rot, bw, style == "solid"));
                            if (style == "solid")
                            {
                                batch.Box(P(u, fy + .6f, 1.2f), rot, new Vector3(bw, 1, .1f), solidM);
                                foreach (int s in new[] { -1, 1 }) batch.Box(P(u + s * bw / 2, fy + .6f, .62f), rot, new Vector3(.1f, 1, 1.2f), solidM);
                            }
                            else
                            {
                                // railing: top bar + vertical balusters
                                batch.Box(P(u, fy + 1.13f, 1.22f), rot, new Vector3(bw, .05f, .07f), railM, true, detail: true);
                                batch.Box(P(u, fy + .14f, 1.22f), rot, new Vector3(bw, .04f, .04f), railM, true, detail: true);
                                int nb = Mathf.Max(2, (int)(bw / .14f));
                                if (style == "glass")
                                    batch.Box(P(u, fy + .62f, 1.22f), rot, new Vector3(bw, .95f, .02f), GlassMat(0x9fb6c8));
                                else
                                    for (int k = 0; k <= nb; k += 1)
                                        batch.Box(P(u - bw / 2 + bw * k / nb, fy + .62f, 1.22f), rot, new Vector3(.025f, 1f, .025f), railM, false, detail: true);
                                foreach (int s in new[] { -1, 1 }) batch.Box(P(u + s * bw / 2, fy + 1.13f, .62f), rot, new Vector3(.05f, .05f, 1.2f), railM, true, detail: true);
                            }
                        }
                    }
                }
            }

            if (!noRoof)
            {
                int nr = 1 + Rng.Int(3);
                var solarM = MatLib.Flat(MatLib.Hex(0x1f3550), .85f, .5f);
                var tankM = MatLib.Flat(MatLib.Hex(0xeeeeee), .6f, .3f);
                for (int k = 0; k < nr; k++)
                {
                    float px = x + (Rng.Next() - .5f) * (w - 4), pz = z + (Rng.Next() - .5f) * (d - 4), ry = Rng.Next() * 360f, top = h + BY;
                    var r = Quaternion.Euler(0, ry, 0);
                    batch.Box(new Vector3(px, top + .9f, pz), r * Quaternion.Euler(-34f, 0, 0), new Vector3(1.1f, .06f, 2), solarM, true, detail: true);
                    var back = r * Vector3.back * 1.1f;
                    batch.Add(MeshBatch.Cyl, new Vector3(px, top + 1.6f, pz) + back, r * Quaternion.Euler(0, 0, 90), new Vector3(1f, .6f, 1f), tankM, true, detail: true);
                }
                if (Rng.Next() < .7f)
                    batch.Add(MeshBatch.Cyl, new Vector3(x + (Rng.Next() - .5f) * (w - 3), h + BY + .9f, z + (Rng.Next() - .5f) * (d - 3)),
                        Quaternion.Euler(60f, Rng.Next() * 360f, 0), new Vector3(.8f, .03f, .8f), MatLib.Flat(MatLib.Hex(0xdddddd), .5f), true, detail: true);
            }
        }

        static bool NearJunction(float x, float z, float r)
        {
            for (int a = 0; a <= City.N; a++)
                for (int b = 0; b <= City.N; b++)
                    if (Mathf.Abs(x - City.RoadC(a)) < r && Mathf.Abs(z - City.RoadC(b)) < r) return true;
            return false;
        }

        static readonly Dictionary<int, Material> glassCache = new Dictionary<int, Material>();
        static Material GlassMat(int hex)
        {
            if (!glassCache.TryGetValue(hex, out var m))
            {
                m = MatLib.Make(MatLib.Hex(hex) * 0.55f, 0.96f, 0.7f);
                m.name = "Glass" + hex.ToString("x6");
                glassCache[hex] = m;
            }
            return m;
        }

        // ---------- trees (placeholder until Blender trees exist) ----------
        void BuildTrees(List<Vector4> trees)
        {
            var plane = Resources.Load<GameObject>("Models/Tree_Plane");
            var cypress = Resources.Load<GameObject>("Models/Tree_Cypress");
            var palm = Resources.Load<GameObject>("Models/Tree_Palm");
            var turunc = Resources.Load<GameObject>("Models/Tree_Turunc");
            var pine = Resources.Load<GameObject>("Models/Tree_Pine");
            var bark = MatLib.Flat(MatLib.Hex(0x5b4636), 0.05f);
            var leafA = MatLib.Flat(MatLib.Hex(0x3f7f2e), 0.05f);
            var leafB = MatLib.Flat(MatLib.Hex(0x548f38), 0.05f);
            var leafC = MatLib.Flat(MatLib.Hex(0x2b4b20), 0.05f);
            var palmBark = MatLib.Flat(MatLib.Hex(0x7a6450), 0.05f);
            foreach (var t in trees)
            {
                float r = Rng.Next();
                bool park = t.w > 1.05f;
                int kind = park ? (r < .75f ? 0 : 1) : (r < .55f ? 0 : r < .85f ? 2 : 1);
                var pos = new Vector3(t.x, City.GroundY(t.x, t.y), t.y);
                var rot = Quaternion.Euler(0, t.z, 0);
                float s = t.w;
                var prefab = kind == 0 ? plane : kind == 1 ? cypress : palm;
                // keep junction approaches clear so drivers can see the signals (Rng already consumed above)
                if (NearJunction(t.x, t.y, 15f)) continue;
                // Mediterranean mix (Hash, so the Rng sequence and layout stay as they were): some street plane trees
                // become bitter-orange (turunç) trees, some park plane trees become Turkish red pines (kızılçam).
                float canopy = kind == 1 ? 1.2f : 2.6f;
                if (kind == 0)
                {
                    float h = MatLib.Hash(Mathf.RoundToInt(t.x * 4), Mathf.RoundToInt(t.y * 4), 8181);
                    if (!park && h < .35f && turunc != null) { prefab = turunc; canopy = 1.7f; }
                    else if (park && h < .3f && pine != null) { prefab = pine; canopy = 2.4f; }
                }
                TreeCanopies.Add(new Vector3(t.x, t.y, canopy * s));
                if (!emit) continue;
                if (prefab != null)
                {
                    var go = Instantiate(prefab, pos, rot, transform);
                    go.transform.localScale = Vector3.one * s;
                    continue;
                }
                Vector3 L(float x, float y, float z) => pos + rot * new Vector3(x, y, z) * s;
                if (kind == 0) // plane tree (çınar)
                {
                    batch.Add(MeshBatch.Cyl, L(0, 1.65f, 0), rot, new Vector3(.5f, 1.65f, .5f) * s, bark);
                    batch.Add(MeshBatch.Sphere, L(0, 4.9f, 0), rot, new Vector3(4.2f, 3f, 4.2f) * s, leafA);
                    batch.Add(MeshBatch.Sphere, L(1.3f, 4.2f, .6f), rot, new Vector3(2.6f, 2.2f, 2.6f) * s, leafB);
                    batch.Add(MeshBatch.Sphere, L(-1.1f, 4.3f, -.8f), rot, new Vector3(2.6f, 2.2f, 2.6f) * s, leafB);
                    batch.Add(MeshBatch.Sphere, L(.7f, 5.6f, -.7f), rot, new Vector3(2.4f, 2f, 2.4f) * s, leafA);
                }
                else if (kind == 1) // cypress (servi)
                {
                    batch.Add(MeshBatch.Cyl, L(0, .8f, 0), rot, new Vector3(.25f, .8f, .25f) * s, bark);
                    batch.Add(MeshBatch.Sphere, L(0, 4.3f, 0), rot, new Vector3(1.4f, 7f, 1.4f) * s, leafC);
                }
                else // palm
                {
                    batch.Add(MeshBatch.Cyl, L(0, 3.5f, 0), rot, new Vector3(.4f, 3.5f, .4f) * s, palmBark);
                    for (int k = 0; k < 9; k++)
                    {
                        var fr = Quaternion.Euler(25f, k * 40f, 0);
                        batch.Add(MeshBatch.Cube, L(0, 7f, 0) + rot * fr * Vector3.forward * 1.5f * s, rot * fr, new Vector3(.6f, .05f, 3.2f) * s, leafB);
                    }
                }
            }
        }

        void BuildStreetFurniture(List<Vector3> bollards, List<Vector3> lamps)
        {
            var white = MatLib.Flat(MatLib.Hex(0xf4f4f0), .4f);
            var red = MatLib.Flat(MatLib.Hex(0xd23a2a), .5f);
            var pole = MatLib.Flat(MatLib.Hex(0x3b4048), .6f, .5f);
            var lampM = MatLib.Emissive(Color.white, MatLib.Hex(0xfff3c8), .4f);
            foreach (var p in bollards)
            {
                batch.Add(MeshBatch.Cyl, p + Vector3.up * .45f, Quaternion.identity, new Vector3(.22f, .45f, .22f), white, true, detail: true);
                batch.Add(MeshBatch.Cyl, p + Vector3.up * .62f, Quaternion.identity, new Vector3(.23f, .08f, .23f), red, false, detail: true);
            }
            foreach (var p in lamps)
            {
                batch.Add(MeshBatch.Cyl, p + Vector3.up * 3f, Quaternion.identity, new Vector3(.18f, 3f, .18f), pole);
                batch.Box(p + Vector3.up * 6f, Quaternion.identity, new Vector3(.4f, .18f, .9f), lampM);
            }
        }

        void BuildRoadMarkings()
        {
            var paint = MatLib.Flat(MatLib.Hex(0xf2f2ec), .3f);
            var flat = Quaternion.Euler(90, 0, 0);
            var flat90 = Quaternion.Euler(90, 90, 0);
            for (int r = 0; r <= City.N; r++)
            {
                float c = City.RoadC(r);
                for (float s = City.H0; s < City.T / 2; s += 6)
                {
                    bool near = false;
                    for (int k = 0; k <= City.N; k++) if (Mathf.Abs(s + 1.5f - City.RoadC(k)) < City.RD / 2 + 4) near = true;
                    if (near) continue;
                    batch.Add(MeshBatch.Quad, new Vector3(c, .02f, s + 1.5f), flat, new Vector3(.22f, 3, 1), paint, false);
                    batch.Add(MeshBatch.Quad, new Vector3(s + 1.5f, .02f, c), flat90, new Vector3(.22f, 3, 1), paint, false);
                }
            }
            for (int a = 0; a <= City.N; a++)
                for (int b = 0; b <= City.N; b++)
                {
                    float x = City.RoadC(a), z = City.RoadC(b);
                    for (float k = -5; k <= 5; k += 1.4f)
                    {
                        batch.Add(MeshBatch.Quad, new Vector3(x + k, .02f, z - City.RD / 2 - 2), flat, new Vector3(.7f, 3.4f, 1), paint, false);
                        batch.Add(MeshBatch.Quad, new Vector3(x + k, .02f, z + City.RD / 2 + 2), flat, new Vector3(.7f, 3.4f, 1), paint, false);
                        batch.Add(MeshBatch.Quad, new Vector3(x - City.RD / 2 - 2, .02f, z + k), flat90, new Vector3(.7f, 3.4f, 1), paint, false);
                        batch.Add(MeshBatch.Quad, new Vector3(x + City.RD / 2 + 2, .02f, z + k), flat90, new Vector3(.7f, 3.4f, 1), paint, false);
                    }
                }
        }

        public static readonly List<Rect2> ParkedCars = new List<Rect2>();

        void BuildParkedCars()
        {
            ParkedCars.Clear();
            var prefab = Resources.Load<GameObject>("Models/Car");
            for (int k = 0; k < 14; k++)
            {
                var bc = City.Blocks[Rng.Int(City.N * City.N)];
                int side = Rng.Int(4);
                float off = (Rng.Next() - .5f) * (City.B - 14);
                bool vert = side > 1;
                int sx = side == 2 ? -1 : 1, sz = side == 0 ? -1 : 1;
                float x = vert ? bc.x + sx * (City.B / 2 + 1.7f) : bc.x + off, z = vert ? bc.y + off : bc.y + sz * (City.B / 2 + 1.7f);
                if (Mathf.Abs(off - 6) < 8) continue;
                var rot = Quaternion.Euler(0, vert ? 0 : 90, 0);
                var col = MatLib.Hex(Rng.Pick(CarCols));
                float hw = vert ? 1 : 2.2f, hd = vert ? 2.2f : 1;
                City.Rects.Add(new Rect2(x - hw, x + hw, z - hd, z + hd));
                ParkedCars.Add(new Rect2(x - hw, x + hw, z - hd, z + hd));   // walkers steer around these (WalkObstacles)
                if (!emit) continue;
                var car = prefab != null ? SimpleCar.FromPrefab(prefab, transform, col, false, out _) : SimpleCar.Build(transform, col, false);
                car.transform.SetPositionAndRotation(new Vector3(x, 0, z), rot);
            }
        }
    }
}
