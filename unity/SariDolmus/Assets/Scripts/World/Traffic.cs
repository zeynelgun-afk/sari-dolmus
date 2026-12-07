using System.Collections.Generic;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Faz 6 traffic. Cars run on quadratic-Bezier lane pieces (straight segments + intersection turns) and
    /// follow the Intelligent Driver Model (IDM, traffic-simulation.de): a = a0[1 − (v/v0)^4 − (s*/s)^2],
    /// s* = s0 + vT + vΔv/(2√(a0 b)). Leaders are the next car / the bus / a crossing pedestrian, and a RED or
    /// YELLOW signal acts as a stopped virtual leader at the stop line. Every intersection has a two-phase
    /// signal (N-S / E-W) with yellow and all-red clearance, so crossing flows never overlap.
    /// Right-hand traffic: lane offset sign flipped vs. the JS version (three.js is right-handed).
    /// </summary>
    public partial class Traffic : MonoBehaviour
    {
        public class Piece { public Vector2[] p; public float len; public bool turn; public int na, nb, a, b, dx, dz; }
        public class Car
        {
            public GameObject g; public Material tail; public Piece piece;
            public float t, v, vmax, stuck, ghost, stun, x, z, h;
            public float behindBus, honkCd;   // waiting right behind the stopped dolmuş → honks (BusAudio.CarHonk)
            public float len = 4.4f;          // body length (car 4.4, van 4.7, pickup 5.1): following gaps, walkers
            public int kind;                  // 0 car, 1 van, 2 pickup (taxis are cars)
            public Piece pendingPiece;        // grid: chosen left turn, waiting for the oncoming lane to clear
            public int pEdge = -1, pDir;      // real map: the same for a pending left turn
            // real map (Traffic.Osm.cs): on edge `edge` travelling dir (+1 a→b, −1 b→a), s metres from the entry end,
            // in lane `lane`; between edges a quadratic turn curve t0→t1→t2 to (nEdge, nDir, nLane)
            public int edge, dir, lane, nEdge, nDir, nLane;
            public float s, turnS, turnLen;
            public bool turning;
            public Vector2 t0, t1, t2;
            public int brakeShown = -1;   // last tail-light state pushed to the material
            // indicators: the next turn is chosen ~30 m before the junction, so the car signals before it turns
            public int sig;                       // -1 left, 0 none, +1 right
            public int sigShown = 99;
            public Renderer[] ind;                // [0,1] left front/rear, [2,3] right front/rear
            public int[] nextG;                   // grid: pre-chosen exit direction (dx, dz)
            public int nextE = -1, nextD;         // real map: pre-chosen next edge (-2 = nothing to choose)
        }

        static Material indMat;
        public int SignallingCars { get; private set; }   // tests: cars with an indicator on right now

        /// <summary>Four small amber lamps at the car's corners, off until it signals.</summary>
        static void AddIndicators(Car c)
        {
            if (indMat == null) { indMat = MatLib.Emissive(MatLib.Hex(0xff8a00), MatLib.Hex(0xff6a00), 3f); indMat.name = "CarIndicatorOn"; }
            float hz = c.len / 2 + .01f, x = .8f;
            c.ind = new Renderer[4];
            for (int i = 0; i < 4; i++)
            {
                float sx = i < 2 ? -x : x, sz = i % 2 == 0 ? hz : -hz, y = i % 2 == 0 ? .66f : .8f;
                var go = SimpleCar.Part(c.g, PrimitiveType.Cube, new Vector3(sx, y, sz), new Vector3(.16f, .08f, .05f), indMat);
                var r = go.GetComponent<MeshRenderer>();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.enabled = false;
                c.ind[i] = r;
            }
        }

        /// <summary>Blink the car's indicator for side `sig` (≈ 85/min, each car slightly out of step).</summary>
        void ShowIndicator(Car c, int k)
        {
            if (c.ind == null) return;
            if (c.sig != 0) SignallingCars++;
            bool lit = c.sig != 0 && Mathf.Repeat(simTime + k * .137f, .7f) < .35f;
            int state = lit ? c.sig : 0;
            if (state == c.sigShown) return;
            c.sigShown = state;
            for (int i = 0; i < 4; i++) c.ind[i].enabled = state != 0 && (i < 2 ? state < 0 : state > 0);
        }

        /// <summary>Two-phase signal. Phase 0: N-S green, phase 1: E-W green.</summary>
        public class Signal
        {
            public float offset;
            public readonly Material[,] lamps = new Material[2, 3];   // [axis 0=NS,1=EW][red,yellow,green]
            public readonly int[] shown = { -1, -1 };                 // last state pushed to the lamp materials
            public const float Green = 14f, Yellow = 3f, AllRed = 1f, Cycle = 2 * (Green + Yellow + AllRed);
            /// <summary>0 = green, 1 = yellow, 2 = red for the given axis (0 = N-S, 1 = E-W).</summary>
            public int State(int axis, float time)
            {
                float t = Mathf.Repeat(time + offset, Cycle), half = Green + Yellow + AllRed;
                int greenAxis = t < half ? 0 : 1;
                float u = t < half ? t : t - half;
                if (axis != greenAxis) return 2;
                return u < Green ? 0 : u < Green + Yellow ? 1 : 2;
            }
        }

        public static readonly List<Car> Cars = new List<Car>();
        public static Signal[,] Signals;
        const float LANE = -3.4f;                 // negative = drive on the right in Unity's frame
        static readonly float EDGE = City.RD / 2 + 1.5f;
        static readonly int[][] DIRS = { new[] { 1, 0 }, new[] { -1, 0 }, new[] { 0, 1 }, new[] { 0, -1 } };
        static readonly int[] Cols = { 0xd7dde3, 0x2e3440, 0xa33a32, 0x3a6ea5, 0xf0f0f0, 0x4d5a45, 0x8a8f96, 0x1f2a44, 0x6b1f2a };

        // IDM parameters (city): T 1.5 s, s0 2 m, comfortable decel 2 m/s², max accel 1.6 m/s²
        const float IdmT = 1.5f, IdmS0 = 2f, IdmA = 1.6f, IdmB = 2f, StopLineBack = 3f;

        BusController bus;
        public BusController Bus => bus;
        float simTime;
        int redRunCooldownFrames;

        static List<int[]> Nbrs(int a, int b)
        {
            var l = new List<int[]>();
            foreach (var d in DIRS) if (a + d[0] >= 0 && a + d[0] <= City.N && b + d[1] >= 0 && b + d[1] <= City.N) l.Add(d);
            return l;
        }

        static Vector2 Bez(Vector2[] p, float t) { float u = 1 - t; return u * u * p[0] + 2 * u * t * p[1] + t * t * p[2]; }
        static Vector2 BezD(Vector2[] p, float t) => 2 * (1 - t) * (p[1] - p[0]) + 2 * t * (p[2] - p[1]);
        static float PLen(Vector2[] p) { float l = 0; var q = Bez(p, 0); for (int i = 1; i <= 10; i++) { var r = Bez(p, i / 10f); l += (r - q).magnitude; q = r; } return Mathf.Max(l, .1f); }

        static Piece SegPiece(int a, int b, int dx, int dz)
        {
            float rx = -dz, rz = dx;
            var s = new Vector2(City.RoadC(a) + dx * EDGE + rx * LANE, City.RoadC(b) + dz * EDGE + rz * LANE);
            var e = new Vector2(City.RoadC(a + dx) - dx * EDGE + rx * LANE, City.RoadC(b + dz) - dz * EDGE + rz * LANE);
            var p = new[] { s, (s + e) / 2, e };
            return new Piece { p = p, len = PLen(p), turn = false, na = a + dx, nb = b + dz, dx = dx, dz = dz };
        }

        static Piece TurnPiece(int a, int b, int dx, int dz, int ex, int ez)
        {
            float X = City.RoadC(a), Z = City.RoadC(b);
            var s = new Vector2(X - dx * EDGE - dz * LANE, Z - dz * EDGE + dx * LANE);
            var e = new Vector2(X + ex * EDGE - ez * LANE, Z + ez * EDGE + ex * LANE);
            var c = dx == ex && dz == ez ? (s + e) / 2 : new Vector2(X - dz * LANE - ez * LANE, Z + dx * LANE + ex * LANE);
            var p = new[] { s, c, e };
            return new Piece { p = p, len = PLen(p), turn = true, a = a, b = b, dx = ex, dz = ez };
        }

        public void Build(BusController b)
        {
            bus = b;
            Cars.Clear();
            Signals = null;
            if (Game.Osm) { BuildOsm(); return; }   // real map: road-graph traffic (OsmTraffic)
            BuildSignals();
            var prefab = Resources.Load<GameObject>("Models/Car");
            var vanPrefab = Resources.Load<GameObject>("Models/Van");
            var pickupPrefab = Resources.Load<GameObject>("Models/Pickup");
            for (int k = 0; k < 26; k++)
            {
                int a, bb, tries = 0; int[] d;
                do
                {
                    a = Rng.Int(City.N + 1); bb = Rng.Int(City.N + 1);
                    var nb = Nbrs(a, bb); d = nb[Rng.Int(nb.Count)]; tries++;
                } while (tries < 20 && new Vector2(City.RoadC(a) - bus.X, City.RoadC(bb) - bus.Z).magnitude < 30);
                bool taxi = Rng.Next() < .25f;
                var tail = MatLib.Emissive(MatLib.Hex(0x7a0a0a), MatLib.Hex(0xff2010), .3f);
                var col = taxi ? MatLib.Hex(0xf2b500) : MatLib.Hex(Cols[Rng.Int(Cols.Length)]);
                // light commercials (Hash, not Rng: the Rng sequence above stays as it was): ~14 % panel vans,
                // mostly white; ~10 % pickups ("kamyonet"), often in the classic blue
                float hk = MatLib.Hash(k, 1, 6060), hc = MatLib.Hash(k, 2, 6060);
                int kind = taxi ? 0 : hk < .14f && vanPrefab != null ? 1 : hk < .24f && pickupPrefab != null ? 2 : 0;
                if (kind == 1 && hc < .7f) col = MatLib.Hex(0xf2f2f0);
                if (kind == 2 && hc < .5f) col = MatLib.Hex(0x2f5fa8);
                var pf = kind == 1 ? vanPrefab : kind == 2 ? pickupPrefab : prefab;
                var g = pf != null ? SimpleCar.FromPrefab(pf, transform, col, taxi, out tail) : SimpleCar.Build(transform, col, taxi, tail);
                float len = kind == 1 ? 4.7f : kind == 2 ? 5.1f : 4.4f, height = kind == 1 ? 1.95f : kind == 2 ? 1.85f : 1.5f;
                var car = new Car { g = g, tail = tail, piece = SegPiece(a, bb, d[0], d[1]), t = Rng.Next() * .8f, v = 6, vmax = 10 + Rng.Next() * 4, len = len, kind = kind };
                if (kind != 0) car.vmax *= .9f;   // loaded commercials drive a little slower
                Cars.Add(car);
                AddIndicators(car);
                // kinematic body so the physical bus collides with traffic
                var crb = g.AddComponent<Rigidbody>(); crb.isKinematic = true;
                var cc = g.AddComponent<BoxCollider>(); cc.center = new Vector3(0, .05f + height / 2, 0); cc.size = new Vector3(1.85f, height, len);
                g.AddComponent<TrafficCarRef>().car = car;
            }
            Tick(0);
        }

        // ---------- signals ----------
        void BuildSignals()
        {
            int n = City.N + 1;
            Signals = new Signal[n, n];
            var root = new GameObject("Signals");
            root.transform.SetParent(transform, false);
            var pole = MatLib.Flat(MatLib.Hex(0x2b2e33), .5f, .6f);
            var housing = MatLib.Flat(MatLib.Hex(0x16181b), .4f);
            for (int a = 0; a < n; a++)
                for (int b = 0; b < n; b++)
                {
                    // only the 9 inner junctions are signalised (edge T-junctions stay free-flowing)
                    if (!IsSignalised(a, b)) continue;
                    // green wave: offset grows with distance at ~10 m/s, so driving straight tends to catch greens
                    var s = new Signal { offset = -(a + b) * (City.B + City.RD) / 10f };
                    for (int axis = 0; axis < 2; axis++)
                        for (int k = 0; k < 3; k++)
                            s.lamps[axis, k] = MatLib.Emissive(MatLib.Hex(k == 0 ? 0x3a0a08 : k == 1 ? 0x3a2a05 : 0x0a2a12), Color.black, 0);
                    Signals[a, b] = s;
                    float X = City.RoadC(a), Z = City.RoadC(b);
                    foreach (var d in Nbrs(a, b))
                    {
                        // a head for traffic arriving FROM neighbour d, i.e. travelling in direction -d
                        var dir = new Vector3(-d[0], 0, -d[1]);
                        var right = new Vector3(dir.z, 0, -dir.x);
                        var p = new Vector3(X, 0, Z) - dir * (City.RD / 2 + 1.2f) + right * (City.RD / 2 + 1.2f);
                        var go = new GameObject("SignalHead");
                        go.transform.SetParent(root.transform, false);
                        go.transform.SetPositionAndRotation(p, Quaternion.LookRotation(-dir));
                        int axis = d[0] != 0 ? 1 : 0;
                        // pole on the near-right corner + a mast arm reaching over the lane (visible above street trees)
                        SimpleCar.Part(go, PrimitiveType.Cylinder, new Vector3(0, 2.9f, 0), new Vector3(.16f, 2.9f, .16f), pole);
                        // the head faces the driver, so its local +x points to the driver's LEFT = over the lane
                        var arm = SimpleCar.Part(go, PrimitiveType.Cylinder, new Vector3(2.6f, 5.6f, 0), new Vector3(.1f, 2.6f, .1f), pole);
                        arm.transform.localRotation = Quaternion.Euler(0, 0, 90);
                        Head(go, new Vector3(0, 3.2f, .1f), s, axis, housing);         // pedestrian-height head on the pole
                        Head(go, new Vector3(4.6f, 5.0f, .1f), s, axis, housing);      // overhead head above the lane
                        // chase camera clearance: pole, and the arm with the overhead head hanging under it
                        var gt = go.transform;
                        CamObstacles.Segments.Add((p, gt.TransformPoint(new Vector3(0, 5.8f, 0)), .55f));
                        CamObstacles.Segments.Add((gt.TransformPoint(new Vector3(0, 5.4f, 0)), gt.TransformPoint(new Vector3(5.2f, 5.4f, 0)), .75f));
                    }
                }
        }

        static void Head(GameObject parent, Vector3 at, Signal s, int axis, Material housing)
        {
            SimpleCar.Part(parent, PrimitiveType.Cube, at, new Vector3(.4f, 1.1f, .28f), housing);
            for (int k = 0; k < 3; k++)
            {
                var lamp = SimpleCar.Part(parent, PrimitiveType.Sphere, at + new Vector3(0, .34f - k * .34f, .15f), new Vector3(.25f, .25f, .06f), s.lamps[axis, k]);
                lamp.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        public static bool IsSignalised(int a, int b) => a > 0 && b > 0 && a < City.N && b < City.N;

        void UpdateSignalLamps()
        {
            int n = City.N + 1;
            for (int a = 0; a < n; a++)
                for (int b = 0; b < n; b++)
                {
                    var s = Signals[a, b];
                    if (s == null) continue;
                    for (int axis = 0; axis < 2; axis++)
                    {
                        int st = s.State(axis, simTime);
                        if (st == s.shown[axis]) continue;   // only touch materials when the light changes
                        s.shown[axis] = st;
                        MatLib.SetEmission(s.lamps[axis, 0], st == 2 ? MatLib.Hex(0xff2a1a) * 3f : Color.black);
                        MatLib.SetEmission(s.lamps[axis, 1], st == 1 ? MatLib.Hex(0xffb020) * 3f : Color.black);
                        MatLib.SetEmission(s.lamps[axis, 2], st == 0 ? MatLib.Hex(0x30ff70) * 2.5f : Color.black);
                    }
                }
        }

        /// <summary>Signal state for traffic moving along (dx,dz) into intersection (a,b).</summary>
        public static int StateFor(int a, int b, int dx, int dz, float time) => Signals[a, b] == null ? 0 : Signals[a, b].State(dx != 0 ? 1 : 0, time);
        public float SimTime => simTime;

        // ---------- simulation ----------
        static float Idm(float v, float v0, float gap, float dv)
        {
            float sStar = IdmS0 + Mathf.Max(0, v * IdmT + v * dv / (2 * Mathf.Sqrt(IdmA * IdmB)));
            float free = 1 - Mathf.Pow(v / Mathf.Max(v0, .1f), 4);
            float inter = gap < 99 ? (sStar / Mathf.Max(gap, .1f)) * (sStar / Mathf.Max(gap, .1f)) : 0;
            return IdmA * (free - inter);
        }

        public void Tick(float dt)
        {
            simTime += dt;
            if (Game.Osm) { TickOsm(dt); return; }
            UpdateSignalLamps();
            SignallingCars = 0;
            int ci = 0;
            foreach (var c in Cars)
            {
                var pc = c.piece;
                // choose the exit ~30 m before the junction and signal it (the choice used to be made at the line)
                if (!pc.turn && c.nextG == null && c.pendingPiece == null && (1 - c.t) * pc.len < 30f)
                {
                    var opts0 = Nbrs(pc.na, pc.nb).FindAll(o => !(o[0] == -pc.dx && o[1] == -pc.dz));
                    c.nextG = opts0.Count > 0 ? opts0[Rng.Int(opts0.Count)] : new[] { -pc.dx, -pc.dz };
                    c.sig = c.nextG[0] == -pc.dz && c.nextG[1] == pc.dx ? -1 : c.nextG[0] == pc.dz && c.nextG[1] == -pc.dx ? 1 : 0;
                }
                ShowIndicator(c, ci++);
                float v0 = pc.turn ? 5.5f : c.vmax;
                float fx = Mathf.Sin(c.h), fz = Mathf.Cos(c.h);
                float gap = 99, leadV = 0; bool byCar = false;

                void Consider(float ox, float oz, float len, float ov)
                {
                    float rx = ox - c.x, rz = oz - c.z, f = rx * fx + rz * fz;
                    if (f <= 0 || f > 30) return;
                    if (Mathf.Abs(rx * fz - rz * fx) > 2.2f) return;
                    float g = f - len;
                    if (g < gap) { gap = g; leadV = ov; }
                }
                Consider(bus.X, bus.Z, 5.9f + (c.len - 4.4f) / 2, Mathf.Max(0, bus.V));
                float busGap = gap; bool redAhead = false;
                if (c.ghost <= 0)
                    foreach (var o in Cars)
                    {
                        if (o == c) continue;
                        float before = gap; Consider(o.x, o.z, (c.len + o.len) / 2 + .2f, o.v);
                        if (gap < before) byCar = true;
                    }
                foreach (var w in Pedestrians.Crossing) Consider(w.x, w.y, 1.2f, 0);

                // signal at the end of a straight segment = stopped virtual leader at the stop line
                if (!pc.turn)
                {
                    int st = StateFor(pc.na, pc.nb, pc.dx, pc.dz, simTime);
                    if (st != 0)
                    {
                        redAhead = true;
                        float toEnd = (1 - c.t) * pc.len - StopLineBack;
                        bool canStop = toEnd > c.v * c.v / (2 * 3.5f) - .5f;   // on yellow: go if we can't stop comfortably
                        if (st == 2 ? toEnd > -1f : canStop)
                            if (toEnd + 2f < gap) { gap = Mathf.Max(toEnd + 2f, .05f); leadV = 0; byCar = false; }
                    }
                }

                float acc = Idm(c.v, v0, gap, c.v - leadV);
                if (c.stun > 0) { c.stun -= dt; acc = -8; }
                c.v = Mathf.Max(0, c.v + Mathf.Clamp(acc, -8f, IdmA) * dt);
                if (c.v < .15f && byCar) { c.stuck += dt; if (c.stuck > 6) { c.ghost = 2.5f; c.stuck = 0; } } else c.stuck = 0;
                if (c.ghost > 0) c.ghost -= dt;
                // stuck behind the stopped dolmuş (not at a red light): impatient drivers honk
                c.honkCd -= dt;
                if (busGap < 8f && gap >= busGap - .01f && c.v < .3f && !redAhead) c.behindBus += dt; else c.behindBus = 0;
                if (c.behindBus > 4f && c.honkCd <= 0) { c.honkCd = 9f; BusAudio.CarHonk(new Vector3(c.x, 1f, c.z), (int)(c.vmax * 10)); }
                int brake = (acc < -.8f || c.v < .3f) ? 1 : 0;
                if (brake != c.brakeShown) { c.brakeShown = brake; MatLib.SetEmission(c.tail, MatLib.Hex(0xff2010) * (brake == 1 ? 2.2f : .3f)); }

                // waiting at the junction entry to turn left: go once the oncoming lane is clear
                if (c.pendingPiece != null)
                {
                    c.v = 0;
                    if (!OncomingGrid(pc, c)) { c.piece = c.pendingPiece; c.pendingPiece = null; c.t = 0; }
                    var wp = Bez(c.piece.p, c.t); var wd = BezD(c.piece.p, c.t);
                    c.x = wp.x; c.z = wp.y; c.h = Mathf.Atan2(wd.x, wd.y);
                    c.g.transform.SetPositionAndRotation(new Vector3(c.x, 0, c.z), Quaternion.Euler(0, c.h * Mathf.Rad2Deg, 0));
                    continue;
                }
                c.t += c.v * dt / pc.len;
                if (c.t >= 1)
                {
                    c.t -= 1;
                    if (!pc.turn)
                    {
                        int[] e = c.nextG;
                        if (e == null)
                        {
                            var opts = Nbrs(pc.na, pc.nb).FindAll(o => !(o[0] == -pc.dx && o[1] == -pc.dz));
                            e = opts.Count > 0 ? opts[Rng.Int(opts.Count)] : new[] { -pc.dx, -pc.dz };
                        }
                        c.nextG = null;
                        var next = TurnPiece(pc.na, pc.nb, pc.dx, pc.dz, e[0], e[1]);
                        // left turn (right-hand traffic): give way to oncoming traffic, waiting at the end of the street
                        bool left = e[0] == -pc.dz && e[1] == pc.dx;
                        if (left && OncomingGrid(pc, c)) { c.pendingPiece = next; c.t = .999f; c.v = 0; LeftYields++; continue; }
                        c.piece = next;
                    }
                    else { c.piece = SegPiece(pc.a, pc.b, pc.dx, pc.dz); c.sig = 0; }   // out of the turn: indicator off
                    c.t = Mathf.Min(c.t * pc.len / c.piece.len, .99f);
                }
                var pos = Bez(c.piece.p, c.t); var dd = BezD(c.piece.p, c.t);
                c.x = pos.x; c.z = pos.y; c.h = Mathf.Atan2(dd.x, dd.y);
                c.g.transform.SetPositionAndRotation(new Vector3(c.x, 0, c.z), Quaternion.Euler(0, c.h * Mathf.Rad2Deg, 0));
            }
            CheckBusRedLight();
        }

        /// <summary>Tests: how often a car waited to turn left.</summary>
        public int LeftYields;

        /// <summary>
        /// Grid: is anything coming the other way into this junction (a car on the opposite approach within 28 m, or
        /// already crossing straight from it), or the dolmuş approaching from the front?
        /// </summary>
        bool OncomingGrid(Piece pc, Car self)
        {
            float jx = City.RoadC(pc.na), jz = City.RoadC(pc.nb);
            foreach (var o in Cars)
            {
                if (o == self) continue;
                var op = o.piece;
                if (!op.turn && op.na == pc.na && op.nb == pc.nb && op.dx == -pc.dx && op.dz == -pc.dz)
                {
                    float toEnd = (1 - o.t) * op.len;
                    if (toEnd < 28f && (o.v > .5f || toEnd < 6f) && o.pendingPiece == null) return true;
                }
                // in the junction, heading out the way this car came in (i.e. went straight across from the opposite side)
                if (op.turn && op.a == pc.na && op.b == pc.nb && op.dx == -pc.dx && op.dz == -pc.dz) return true;
            }
            // the player's bus coming the other way
            float bx = bus.X - jx, bz = bus.Z - jz, d = Mathf.Sqrt(bx * bx + bz * bz);
            if (d < 30f && Mathf.Abs(bus.V) > 1f)
            {
                var f = bus.Fwd;
                bool towards = f.x * -bx + f.z * -bz > 0;                       // heading to the junction
                bool opposite = f.x * -pc.dx + f.z * -pc.dz > .7f;               // against this car's direction
                if (towards && opposite) return true;
            }
            return false;
        }

        // ---------- the player and the lights ----------
        int lastA = -1, lastB = -1;
        /// <summary>Fines the bus once when it enters an intersection box against a red light (axis from heading).</summary>
        void CheckBusRedLight()
        {
            if (Signals == null) return;   // real map: OsmTraffic checks its own signals
            if (redRunCooldownFrames > 0) { redRunCooldownFrames--; return; }
            int a = Mathf.RoundToInt((bus.X - City.RoadC(0)) / (City.B + City.RD)), b = Mathf.RoundToInt((bus.Z - City.RoadC(0)) / (City.B + City.RD));
            if (a < 0 || b < 0 || a > City.N || b > City.N) return;
            bool inside = Mathf.Abs(bus.X - City.RoadC(a)) < City.RD / 2 && Mathf.Abs(bus.Z - City.RoadC(b)) < City.RD / 2;
            if (!inside) { lastA = lastB = -1; return; }
            if (a == lastA && b == lastB) return;
            lastA = a; lastB = b;
            if (Mathf.Abs(bus.V) < 3 || Signals[a, b] == null) return;
            var f = bus.Fwd;
            int axis = Mathf.Abs(f.x) > Mathf.Abs(f.z) ? 1 : 0;
            if (Signals[a, b].State(axis, simTime) == 2)
            {
                RedLightFines++;
                Hud.Toast("Kırmızı ışıkta geçtin! −50 TL", urgent: true);
                redRunCooldownFrames = 60;
            }
        }

        public static int RedLightFines;
    }
}
