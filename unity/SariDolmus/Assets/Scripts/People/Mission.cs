using System.Collections.Generic;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Stops, pickup/drop missions and the door + boarding/alighting sequence
    /// (newPickup/newDrop/startSeq/updSeq in index.html). Also runs sidewalk walkers.
    /// </summary>
    public class Mission : MonoBehaviour
    {
        /// <summary>
        /// A stop: sign/shelter on the sidewalk (sx, sz), where the bus should halt in the lane (px, pz), and the unit
        /// direction from the sidewalk towards the road (fx, fz). The kerb runs along (fz, −fx). Name = street.
        /// </summary>
        public class Stop { public float sx, sz, px, pz, fx, fz; public string name; }

        public const int Cap = 14;
        public readonly List<Stop> Stops = new List<Stop>();
        public Stop Target, Origin;

        // ---- rides (2026-11-29): like a real dolmuş the van picks up more people on the way; every group has its own
        // stop. Before, one group of 1–4 boarded and all got off together, so the van was nearly always empty.
        public class Ride { public Stop dest; public int n; public int roughAtBoard; }
        public readonly List<Ride> Rides = new List<Ride>();
        Ride dropping;
        int roughTotal;                                    // monotonic count of rough moments (smooth-ride tip per group)
        readonly List<Stop> recent = new List<Stop>();     // last targets: not picked again for a while
        public int GroupsCarried, PickupsTotal;            // tests

        // the real map in normal play draws from a time-seeded generator (every game differs); the grid city and the
        // tests keep the seeded Rng (it also places later grid-city objects, and tests need a fixed sequence)
        static System.Random sysRnd;
        static bool Fresh => Game.Osm && !GameSettings.IsTest;
        static float R() { if (!Fresh) return Rng.Next(); sysRnd ??= new System.Random(); return (float)sysRnd.NextDouble(); }
        static int RInt(int n) => n <= 0 ? 0 : Mathf.Min(n - 1, (int)(R() * n));
        /// <summary>GPS route (real map only, set by Game).</summary>
        public MapRoute Route;
        public bool Pickup = true;
        public int Money, Aboard, Fare;
        /// <summary>Comfort upgrade (Shop): satisfied passengers add a tip, as a fraction of the fare.</summary>
        public float TipRate;
        public float DoorT => doorT;
        public event System.Action Paid;

        BusController bus;
        readonly List<Person> waiting = new List<Person>();
        readonly List<(Person p, List<Vector2> path, int k)> leavers = new List<(Person, List<Vector2>, int)>();
        readonly List<(Person p, Vector2 block, float t, int dir, float sp)> walkers = new List<(Person, Vector2, float, int, float)>();

        // sequence state
        enum Phase { None, Open, Move, Close }
        Phase phase = Phase.None;
        bool boarding, far;
        readonly List<Person> queue = new List<Person>();
        int seqN; float seqT, boardT, doorT; bool doorOpen;

        Transform ring; Material ringMat, ringMat2; Transform arrow; Material arrowMat;
        /// <summary>The target stop has riders to drop AND people waiting to board (2026-12-07, Zeynel: "durakta ya yolcu
        /// inmiyor ya da biniyor halbuki gerçek hatta inenler de olur binenler de"): the ring is orange and green,
        /// the riders get off first, then the waiting ones board.</summary>
        public bool Both;
        /// <summary>Tests: at the current stop the alighting has finished and the boarding has started.</summary>
        public bool BoardingAfterDrop;
        /// <summary>Tests: stops where people got off and on, and the last such stop's counts.</summary>
        public int BothStops, LastBothOff, LastBothOn;
        int offHere;
        static readonly Color Green = MatLib.Hex(0x37c26b), Orange = MatLib.Hex(0xff8a1f);

        public void Build(BusController b)
        {
            bus = b; CrowdPts.Clear();
            float B = City.B;
            if (Game.Osm) OsmStops();
            else
                foreach (var bc in City.Blocks)
                    foreach (var (sx, sz) in new[] { (0, -1), (0, 1), (-1, 0), (1, 0) })
                        Stops.Add(new Stop
                        {
                            sx = bc.x + sx * (B / 2 - 1.4f) + (sz != 0 ? 6 : 0), sz = bc.y + sz * (B / 2 - 1.4f) + (sx != 0 ? 6 : 0),
                            px = bc.x + sx * (B / 2 + 3.2f) + (sz != 0 ? 6 : 0), pz = bc.y + sz * (B / 2 + 3.2f) + (sx != 0 ? 6 : 0), fx = sx, fz = sz
                        });
            // shelters, signs and road paint (StopModel), merged per material
            // whole-neighbourhood map: the Blender shelter near the camera (StreetKit), the boxes beyond (LazyCells bands)
            bool kitStops = Game.OsmBig && StreetKit.K != null;
            var stopBatch = new MeshBatch { Lazy = kitStops };
            var stopFar = new MeshBatch { Lazy = kitStops, Band = 2 };
            var stopNear = kitStops ? new MeshBatch { Lazy = true, Band = 1 } : null;
            var stopRoot = new GameObject("Duraklar").transform;
            stopRoot.SetParent(transform, false);
            for (int i = 0; i < Stops.Count; i++) StopModel.Build(stopBatch, stopFar, stopNear, stopRoot, Stops[i], Game.Osm ? "İTİMAT 4" : null, i);
            stopBatch.Flush(stopRoot, "Durak");
            stopFar.Flush(stopRoot, "DurakEski");
            stopNear?.Flush(stopRoot, "DurakKit");

            ringMat = MatLib.Emissive(Green, Green, .8f);
            ringMat2 = MatLib.Emissive(Green, Green, .8f);   // every other segment: green when people board after the drop
            var r = new GameObject("TargetRing");
            r.transform.SetParent(transform, false);
            for (int i = 0; i < 32; i++)
            {
                float a = i / 32f * Mathf.PI * 2;
                var seg = SimpleCar.Part(r, PrimitiveType.Cube, new Vector3(Mathf.Sin(a) * 4, 0, Mathf.Cos(a) * 4), new Vector3(.44f, .2f, .85f), (i & 1) == 0 ? ringMat : ringMat2);
                seg.transform.localRotation = Quaternion.Euler(0, a * Mathf.Rad2Deg, 0);
                seg.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            ring = r.transform;
            arrowMat = MatLib.Emissive(Green, Green, .5f);
            var ar = new GameObject("Arrow");
            ar.transform.SetParent(transform, false);
            var tip = SimpleCar.Part(ar, PrimitiveType.Cube, new Vector3(0, 0, .3f), new Vector3(.9f, .25f, .9f), arrowMat);
            tip.transform.localRotation = Quaternion.Euler(0, 45, 0);
            SimpleCar.Part(ar, PrimitiveType.Cube, new Vector3(0, 0, -.5f), new Vector3(.45f, .25f, 1.1f), arrowMat);
            arrow = ar.transform;

            // kurye mode: no passengers at the stops (the shelters stay as street furniture); Courier sets the target
            NewPickup();   // sidewalk walkers moved to Pedestrians.cs (Faz 6)
            if (Game.Courier)
            {   // the first fare is drawn anyway (its Person.Create calls use the seeded Rng that later build steps share:
                // walkers and parked cars stay as in dolmuş mode), then sent away
                foreach (var g in waiting) if (g) Destroy(g.gameObject);
                waiting.Clear(); Target = null; Hailing = false;
                ring.localScale = new Vector3(.7f, 1, .7f); arrow.localScale = Vector3.one * .65f;
                ring.gameObject.SetActive(false); arrow.gameObject.SetActive(false);
            }
        }

        /// <summary>Kurye mode (Courier): point the ring, the 3D arrow, the HUD arrow and the GPS at `s` (null = none);
        /// green = collect at a shop, orange = deliver at a door.</summary>
        public void SetTarget(Stop s, bool pickup)
        {
            Target = s; Pickup = pickup; Both = false;
            ring.gameObject.SetActive(s != null);
            if (s != null) SetTargetFx();
        }

        /// <summary>Kurye mode: money for a delivery (coins sound via Paid).</summary>
        public void Earn(int amount) { Money += amount; if (amount > 0) Paid?.Invoke(); }

        /// <summary>
        /// Real map: the real bus stops from OpenStreetMap plus kerbside spots (Hash) on longer streets, on the right
        /// side of each travel direction; sign 1.4 m into the sidewalk, bus target in the kerb lane.
        /// </summary>
        void OsmStops()
        {
            var net = RoadNet.Current; var city = OsmCity.Current;
            bool big = Game.OsmBig;
            // whole neighbourhood: every real stop, but fewer made-up kerbside ones (≈ the 1 km map's density would
            // be ~400 shelters) and a little farther apart
            float spacing = big ? 45f : 30f, keep = big ? .38f : .6f;
            bool Add(RoadNet.Edge e, float s, int side, string name, float gap)
            {
                var p = RoadNet.PointAt(e, s, out var t);
                var r = RoadNet.Right(t) * side;                  // road centre → this kerb
                float hw = e.width / 2;
                var sign = p + r * (hw + 1.4f); var bus = p + r * e.KerbStop;
                if (city != null && city.InsideBuildingPad(sign, 1f)) return false;
                if (city != null && city.OnAsphalt(sign, .5f)) return false;   // that sidewalk is cut by another street (shallow merge, junction)
                foreach (var o in Stops) if (new Vector2(o.sx - sign.x, o.sz - sign.y).sqrMagnitude < gap * gap) return false;
                Stops.Add(new Stop { sx = sign.x, sz = sign.y, px = bus.x, pz = bus.y, fx = -r.x, fz = -r.y, name = name ?? (string.IsNullOrEmpty(e.name) ? null : e.name) });
                if (!big && e.Major) lineStops.Add(Stops[Stops.Count - 1]);   // the line runs along the main roads
                city?.ReserveKerb(bus, 11f);   // keep the stop's kerb free of parked cars (placed after the stops)
                return true;
            }
            // the real stops first (named after the stop itself when OSM has a name: "Alparslan Türkeş 10B")
            if (city != null)
                foreach (var st in city.Map.stops)
                {
                    var e = net.Nearest(new Vector2(st.x, st.z), out var s, out var lat);
                    if (e == null || (big && Mathf.Abs(lat) > e.width / 2 + 20f)) continue;   // no road of ours there (motorway)
                    // real stops come in pairs across the road (10A / 10B, 20–40 m apart): keep both
                    if (Add(e, s, lat >= 0 ? 1 : -1, big ? StopName(st.name) : null, big ? 12f : spacing)) RealStops++;
                }
            foreach (var e in net.Edges)
            {
                float a = net.Nodes[e.a].radius + 12, b = e.len - net.Nodes[e.b].radius - 12;
                if (b - a < 20 || net.Nodes[e.a].boundary || net.Nodes[e.b].boundary) continue;
                for (int side = 1; side >= (e.oneway ? 1 : -1); side -= 2)
                {
                    float h = MatLib.Hash(e.id, side + 5, 3131);
                    if (h > keep) continue;
                    Add(e, Mathf.Lerp(a, b, .3f + h * .6f), side, null, spacing);
                }
            }
            if (big) BuildLine(net);
        }

        /// <summary>Tests: OSM bus stops placed.</summary>
        public int RealStops;

        /// <summary>
        /// The dolmuş line on the whole-neighbourhood map: İTİMAT 4 (Çarşı – Tellidere – Huzurevi – Esentepe – Kurttepe,
        /// docs/HARITA_OSM.md). From the south-east (Çarşı side) along Kasım Ener Caddesi, up 80. Yıl Caddesi through
        /// the middle of the neighbourhood, north on 77174 / 77195 / 77114. Sokak to Turgut Özal Bulvarı, ending where
        /// Kurttepe Caddesi leaves towards Kurttepe. Main roads preferred (RoadNet.LineRoute). Stops within 22 m of the
        /// line (either carriageway) are its stops; passengers wait there half of the time (PickNear).
        /// </summary>
        public static readonly Vector2[] LineWaypoints =
        {
            new Vector2(700, -830), new Vector2(0, -900), new Vector2(-210, -330),
            new Vector2(-400, -40), new Vector2(-320, 270), new Vector2(-455, 740), new Vector2(-60, 870),
        };
        public readonly List<Vector2> LinePts = new List<Vector2>();
        public float LineLength;

        void BuildLine(RoadNet net)
        {
            if (!net.LineRoute(LineWaypoints, 3f, LinePts)) { LinePts.Clear(); return; }
            LineLength = 0; for (int i = 1; i < LinePts.Count; i++) LineLength += (LinePts[i] - LinePts[i - 1]).magnitude;
            // both carriageways of a divided road: their stops are up to ~20 m from the line
            foreach (var st in Stops) if (NearLine(LinePts, new Vector2(st.px, st.pz), 22f)) lineStops.Add(st);
        }

        /// <summary>
        /// Boarding on the line (within 25 m of it): the riders' stop is one of the line stops 150–800 m further along
        /// it in the direction the dolmuş is heading, on the kerb of that direction. Null off the line or when none.
        /// </summary>
        Stop LineAhead(Stop from)
        {
            if (LinePts.Count < 2 || lineStops.Count == 0) return null;
            if (!LineProject(new Vector2(from.px, from.pz), out float a0, out var t0, out float d0) || d0 > 25f) return null;
            float dir = Vector2.Dot(t0, new Vector2(bus.Fwd.x, bus.Fwd.z)) >= 0 ? 1f : -1f;
            near.Clear();
            foreach (var st in lineStops)
            {
                if (st == from || !LineProject(new Vector2(st.px, st.pz), out float a, out var t, out float d) || d > 25f) continue;
                float ahead = (a - a0) * dir;
                if (ahead < 150f || ahead > 800f) continue;
                var right = RoadNet.Right(t * dir);                      // the kerb side of this direction
                if (Vector2.Dot(right, new Vector2(st.fx, st.fz)) > 0) continue;   // (fx, fz) points from that kerb to the road
                near.Add(st);
            }
            if (near.Count == 0) return null;
            LineDests++;
            return near[RInt(near.Count)];
        }
        /// <summary>Tests: riders' stops chosen ahead on the line.</summary>
        public int LineDests;

        /// <summary>Closest point of the line polyline: distance along it, unit tangent there, distance off it.</summary>
        bool LineProject(Vector2 q, out float arc, out Vector2 tangent, out float dist)
        {
            arc = 0; tangent = Vector2.up; dist = float.MaxValue; float run = 0;
            for (int i = 1; i < LinePts.Count; i++)
            {
                var a = LinePts[i - 1]; var d = LinePts[i] - a; float l2 = d.sqrMagnitude, l = Mathf.Sqrt(l2);
                if (l2 < 1e-4f) continue;
                float u = Mathf.Clamp01(Vector2.Dot(q - a, d) / l2);
                float dd = (a + d * u - q).magnitude;
                if (dd < dist) { dist = dd; arc = run + u * l; tangent = d / l; }
                run += l;
            }
            return dist < float.MaxValue;
        }

        static bool NearLine(List<Vector2> pts, Vector2 q, float r)
        {
            for (int i = 1; i < pts.Count; i++)
            {
                var a = pts[i - 1]; var d = pts[i] - a; float l2 = d.sqrMagnitude; if (l2 < 1e-4f) continue;
                if ((a + d * Mathf.Clamp01(Vector2.Dot(q - a, d) / l2) - q).sqrMagnitude < r * r) return true;
            }
            return false;
        }

        /// <summary>OSM stop names are often stop codes in capitals ("ALPARSLAN TÜRKEŞ 10B"): Turkish title case.</summary>
        static string StopName(string n)
        {
            if (string.IsNullOrEmpty(n)) return null;
            bool upper = true; foreach (char ch in n) if (char.IsLetter(ch) && char.IsLower(ch)) { upper = false; break; }
            if (!upper) return n;
            var sb = new System.Text.StringBuilder(n.Length); bool start = true, digit = false;
            foreach (char ch in n)
            {
                char c = ch;
                if (!start && !digit && char.IsLetter(c)) c = c == 'I' ? 'ı' : c == 'İ' ? 'i' : char.ToLowerInvariant(c);   // "10B" stays
                sb.Append(c);
                start = !char.IsLetterOrDigit(ch); digit = char.IsDigit(ch) || (digit && char.IsLetter(ch));
            }
            return sb.ToString();
        }

        Vector2 RectPt(Vector2 b, float t)
        {
            float L = (City.B - 6.8f) / 2;
            t = ((t % 4) + 4) % 4; int s = Mathf.FloorToInt(t); float f = t - s;
            var c = new[] { new Vector2(-L, -L), new Vector2(L, -L), new Vector2(L, L), new Vector2(-L, L) };
            return b + Vector2.Lerp(c[s], c[(s + 1) % 4], f);
        }

        /// <summary>
        /// Next pickup: 60 % a blue "D" stop, 40 % a passenger hailing the dolmuş with a raised arm anywhere on the
        /// kerb (that is how dolmuş work outside the centre).
        /// </summary>
        void NewPickup(int force = -1)
        {
            Stop s;
            if (Game.Osm) s = PickNear(new Vector2(bus.X, bus.Z), PickupMin, PickupMax, Target);   // the next fare is nearby
            else do s = PickStop(); while (s == Target);
            Hailing = force >= 0 ? force == 1 : R() < .4f;
            if (Hailing)
            {
                // same kerb side as the chosen stop, shifted along the block edge away from the sign
                float shift = (R() < .5f ? -1 : 1) * (8 + R() * 8);
                float tx = s.fz * shift, tz = -s.fx * shift;   // along the kerb
                s = new Stop { sx = s.sx + tx, sz = s.sz + tz, px = s.px + tx, pz = s.pz + tz, fx = s.fx, fz = s.fz, name = s.name };
            }
            Remember(s);
            Target = s; Pickup = true; Both = false; waiting.Clear(); announced = false; hailCalled = false; greeted = false;
            waitT = 0; passedClose = false; calledAfter = false;
            int n = Mathf.Min(2 + RInt(5), Mathf.Max(1, Cap - Aboard));   // 2–6 people wait
            PickupsTotal++;
            SpawnWaiting(s, n);
            SetTargetFx();
        }

        /// <summary>`n` people waiting at stop s: a line along the kerb, half a step back.</summary>
        void SpawnWaiting(Stop s, int n)
        {
            for (int k = 0; k < n; k++)
            {
                var g = Person.Create(transform);
                g.transform.SetPositionAndRotation(
                    new Vector3(s.sx + (k - n / 2f) * .8f * s.fz - .5f * s.fx, .2f,
                                s.sz - (k - n / 2f) * .8f * s.fx - .5f * s.fz),   // a line along the kerb, half a step back
                    Quaternion.Euler(0, Mathf.Atan2(s.fx, s.fz) * Mathf.Rad2Deg, 0));
                waiting.Add(g);
            }
        }

        /// <summary>
        /// Next stop. Grid city: any stop (one Rng call, as always). Real map: like a real dolmuş line, 4 of 5 trips
        /// go to stops on the İTİMAT 4 route (the main roads); the rest to side streets.
        /// </summary>
        Stop PickStop()
        {
            if (!Game.Osm || lineStops.Count == 0 || lineStops.Count == Stops.Count) return Stops[RInt(Stops.Count)];
            return R() < .8f ? lineStops[RInt(lineStops.Count)] : Stops[RInt(Stops.Count)];
        }
        readonly List<Stop> lineStops = new List<Stop>();

        // Real map: trips across the whole 1 km map took too long and got boring (Zeynel, 2026-11-29). Straight-line
        // bands; the driving route is ~1.3–1.6× longer.
        public const float PickupMin = 100f, PickupMax = 300f, DropMin = 150f, DropMax = 380f;   // routes ran ~1.3–1.8× these
        readonly List<Stop> near = new List<Stop>();

        /// <summary>A stop between min and max metres from `from` (not `not`): İTİMAT 4 line stops 4 times in 5, as in
        /// PickStop; if the band is empty, the closest stop beyond min.</summary>
        Stop PickNear(Vector2 from, float min, float max, Stop not)
        {
            var pool = lineStops.Count > 0 && R() < .5f ? lineStops : Stops;   // 80 % on the line felt like the same stops
            for (int pass = 0; pass < 3; pass++)
            {
                near.Clear();
                foreach (var st in pool)
                {
                    float d = new Vector2(st.px - from.x, st.pz - from.y).magnitude;
                    if (st != not && d >= min && d <= max && (pass == 2 || !recent.Contains(st))) near.Add(st);
                }
                if (near.Count > 0) return near[RInt(near.Count)];
                pool = Stops;
            }
            Stop best = null; float bd = float.MaxValue;
            foreach (var st in Stops)
            {
                float d = new Vector2(st.px - from.x, st.pz - from.y).magnitude;
                if (st != not && d >= min && d < bd) { bd = d; best = st; }
            }
            return best ?? Stops[RInt(Stops.Count)];
        }
        public int LineStops => lineStops.Count;   // tests

        void Remember(Stop s) { recent.Add(s); if (recent.Count > 8) recent.RemoveAt(0); }

        /// <summary>Where the group that just boarded at `from` wants to get off.</summary>
        Stop DestFrom(Stop from)
        {
            Stop s;
            var ahead = Game.Osm ? LineAhead(from) : null;   // on the İTİMAT 4 line: a stop further along it
            if (ahead != null) return ahead;
            if (Game.Osm) s = PickNear(new Vector2(from.px, from.pz), DropMin, DropMax, from);
            else do s = PickStop(); while (new Vector2(s.px - from.px, s.pz - from.pz).magnitude < 70);
            return s;
        }

        /// <summary>
        /// After a stop: nobody aboard → the next fare; otherwise, while there is room, often one more fare on the way
        /// (more likely when few are aboard), else the nearest stop someone asked for.
        /// </summary>
        void ChooseNext()
        {
            if (Rides.Count == 0) { NewPickup(); return; }
            float more = Aboard < 5 ? .65f : Aboard < 10 ? .4f : 0f;
            if (Aboard <= Cap - 2 && R() < more) { NewPickup(); return; }
            Ride best = null; float bd = float.MaxValue;
            foreach (var r in Rides)
            {
                float d = new Vector2(r.dest.px - bus.X, r.dest.pz - bus.Z).sqrMagnitude;
                if (d < bd) { bd = d; best = r; }
            }
            // every group going to that stop gets off there (before 2026-12-07 only the nearest group did, and the van
            // was sent to the same stop again for the next one)
            dropping = best; Origin = Target; Fare = 0;
            foreach (var r in Rides) if (r.dest == best.dest) Fare += r.n;
            Remember(best.dest);
            Target = best.dest; Pickup = false; announced = false; greeted = false;
            // a real line: at a stop where riders get off, others are often waiting to get on (room permitting)
            int room = Cap - (Aboard - Fare);
            Both = room >= 2 && R() < BothChance;
            waiting.Clear(); waitT = 0; hailCalled = false; passedClose = false; calledAfter = false; Hailing = false;
            if (Both) { SpawnWaiting(Target, Mathf.Min(1 + RInt(4), room)); PickupsTotal++; }
            SetTargetFx();
        }

        /// <summary>Tests: replace the current fare with a new pickup, a hailing passenger or a group at a stop.</summary>
        public void TestNewPickup(bool hailing)
        {
            foreach (var g in waiting) if (g) Destroy(g.gameObject);
            NewPickup(hailing ? 1 : 0);
        }

        /// <summary>Tests: the sequence phase ("None/board", "Move/drop"…).</summary>
        public string TestPhase => phase + (boarding ? "/board" : "/drop");

        /// <summary>Tests: everyone around the stop with a role (wait, q&lt;i&gt; = queue, leave = alighted, walking away).</summary>
        public void TestPeople(List<(Person p, string role)> into)
        {
            into.Clear();
            foreach (var g in waiting) if (g && !queue.Contains(g)) into.Add((g, "wait"));
            if (boarding) for (int i = 0; i < queue.Count; i++) { var g = queue[i]; if (g && g.gameObject.activeSelf) into.Add((g, "q" + i)); }   // alighting riders are the leavers
            foreach (var l in leavers) if (l.p) into.Add((l.p, "leave"));
        }

        /// <summary>Share of drop stops where people are waiting too (they board after the riders got off).</summary>
        public const float BothChance = .6f;

        /// <summary>Tests: make the current drop stop one where people also wait (when it has none).</summary>
        public void TestMakeBoth()
        {
            if (Pickup || Both || Target == null) return;
            Both = true; SpawnWaiting(Target, Mathf.Max(1, Mathf.Min(3, Cap - (Aboard - Fare)))); PickupsTotal++; SetTargetFx();
        }

        public bool Hailing;
        bool announced, hailCalled, greeted;
        static readonly string[] AlightCalls = { "Yolcu: İnecek var!", "Yolcu: Müsait bir yerde inebilir miyim?", "Yolcu: Şurada inelim kaptan!" };

        // ---- passenger mood (2026-11-28) ----
        // Riders notice hard braking from speed, fast cornering and speeding: they grumble (toast + voice) and the
        // ride no longer earns the smooth-ride tip at the drop. Waiting passengers get impatient (wristwatch),
        // complain if the dolmuş took long, and call after it if it drives past a hailing passenger.
        public const float HardBrake = -5.5f, HardCorner = 4.5f, Speeding = 18f;   // m/s², m/s², m/s (65 km/h)
        public const int SmoothTipPerRider = 5;
        /// <summary>Rough moments on the current ride (tests read it).</summary>
        public int RoughEvents;
        public float WaitTime => waitT;
        float prevV, prevHead, accSm, latSm, roughCd, speedT, waitT, brakeFromV;
        bool passedClose, calledAfter;
        static readonly string[] BrakeCalls = { "Yolcu: Yavaş kaptan, yumurta taşımıyorsun!", "Yolcu: Kaptan, frene böyle basılır mı?" };
        static readonly string[] CornerCalls = { "Yolcu: Ağır ol abi, düşeceğiz!", "Yolcu: Aman kaptan, virajı yavaş al!" };
        static readonly string[] SpeedCalls = { "Yolcu: Kaptan, uçuyoruz ama!", "Yolcu: Biraz yavaş git kardeşim, acelemiz yok." };

        void TrackMood(float dt)
        {
            if (dt <= 0) return;
            float v = bus.V, head = Mathf.Atan2(bus.Fwd.x, bus.Fwd.z);
            float acc = (v - prevV) / dt, yaw = Mathf.DeltaAngle(prevHead * Mathf.Rad2Deg, head * Mathf.Rad2Deg) * Mathf.Deg2Rad / dt;
            prevV = v; prevHead = head;
            accSm = Mathf.Lerp(accSm, Mathf.Clamp(acc, -20, 20), Mathf.Min(1, dt * 6));
            latSm = Mathf.Lerp(latSm, Mathf.Clamp(v * yaw, -20, 20), Mathf.Min(1, dt * 6));
            roughCd -= dt;
            if (accSm > -1f) brakeFromV = Mathf.Abs(v);   // speed when the braking started
            if (Aboard <= 0 || phase != Phase.None) { speedT = 0; return; }
            speedT = Mathf.Abs(v) > Speeding ? speedT + dt : 0;
            bool hardBrake = accSm < HardBrake && brakeFromV > 11f, hardCorner = Mathf.Abs(latSm) > HardCorner;
            if ((hardBrake || hardCorner) && roughCd <= 0) Grumble(hardBrake ? BrakeCalls : CornerCalls, "yavas", 12f);
            else if (speedT > 4f && roughCd <= 0) { speedT = 0; Grumble(SpeedCalls, "hiz", 20f); }
        }

        void Grumble(string[] calls, string voice, float cooldown)
        {
            RoughEvents++; roughTotal++; roughCd = cooldown;
            Hud.Toast(calls[Random.Range(0, calls.Length)]);
            Voice.Play(voice, bus.transform.position + Vector3.up * 1.6f - bus.Fwd * 1.5f);
        }

        void SetTargetFx()
        {
            var c = Pickup ? Green : Orange;
            MatLib.SetColor(ringMat, c); MatLib.SetEmission(ringMat, c * .8f);
            var c2 = Both ? Green : c;
            MatLib.SetColor(ringMat2, c2); MatLib.SetEmission(ringMat2, c2 * .8f);
            MatLib.SetColor(arrowMat, c); MatLib.SetEmission(arrowMat, c * .5f);
            ring.position = new Vector3(Target.px, .15f, Target.pz);
        }

        // door is on the right (+lateral) side in Unity's frame
        Vector2 DoorPt(float outOff)
        {
            var f = bus.Fwd; var r = bus.RightV;
            float dz = bus.Spec.DoorZ;   // door centre along the body (J10 -0.15, e-JEST -0.76)
            return new Vector2(bus.X + r.x * outOff + f.x * dz, bus.Z + r.z * outOff + f.z * dz);
        }

        List<Vector2> Around()
        {
            var f = bus.Fwd; var r = bus.RightV; float a = bus.Spec.AroundAhead, sd = bus.Spec.AroundSide;
            return new List<Vector2>
            {
                // walk round the nose (J10 bumper at z ≈ 3.3, e-JEST 2.93)
                new Vector2(bus.X + f.x * a - r.x * sd, bus.Z + f.z * a - r.z * sd),
                new Vector2(bus.X + f.x * a + r.x * sd, bus.Z + f.z * a + r.z * sd),
            };
        }

        void StartSeq(bool board, bool farSide)
        {
            doorOpen = true; phase = Phase.Open; boarding = board; far = farSide; seqT = 0; seqN = 0; queue.Clear();
            if (board) FillQueue();
            else for (int k = 0; k < Fare; k++) { var g = Person.Create(transform); g.gameObject.SetActive(false); queue.Add(g); }
        }

        /// <summary>The waiting people line up at the door, the one nearest to it first (in the order they stood along
        /// the kerb, the far end of the line walked through the others to the head of the queue).</summary>
        void FillQueue()
        {
            for (int i = 0; i < waiting.Count && i < Cap - Aboard; i++)
            {
                var g = waiting[i]; g.atDoorQueue = false;
                g.waypoints = far ? Around().ToArray() : null;
                queue.Add(g);
            }
            var door = far ? Around()[0] : DoorPt(1.55f);
            queue.Sort((a, b) => DistSq(a, door).CompareTo(DistSq(b, door)));
        }

        static float DistSq(Person p, Vector2 q) { var t = p.transform.position; return (t.x - q.x) * (t.x - q.x) + (t.z - q.y) * (t.z - q.y); }

        // ---- personal space (2026-12-07, Zeynel: "yolcular birbirlerinin içinden geçiyor") ----
        // The people of the current stop (waiting, queueing, alighting) keep a person's width apart: after everyone
        // moved, overlapping pairs are pushed apart (one pass a frame; standing people give way less than walking
        // ones, the one stepping into the door not at all), with a small sideways part so two people meeting head-on
        // slide past each other instead of stalling. Walkers on the sidewalk step round them (Pedestrians.Sidestep).
        public const float PersonalSpace = .55f;
        readonly List<Person> crowd = new List<Person>();
        readonly List<float> crowdW = new List<float>();
        /// <summary>Positions of the current stop's people (this frame) and a circle around them, for the walkers.</summary>
        public static readonly List<Vector2> CrowdPts = new List<Vector2>();
        public static Vector2 CrowdCentre; public static float CrowdR;

        void Separate()
        {
            crowd.Clear(); crowdW.Clear(); CrowdPts.Clear();
            foreach (var g in waiting) if (g && g.gameObject.activeInHierarchy && !(boarding && phase != Phase.None && queue.Contains(g))) { crowd.Add(g); crowdW.Add(.25f); }
            if (boarding && phase != Phase.None)
                for (int i = 0; i < queue.Count; i++)
                {
                    var g = queue[i]; if (!g || !g.gameObject.activeInHierarchy) continue;
                    crowd.Add(g); crowdW.Add(i == 0 && g.atDoorQueue ? 0f : g.Arrived ? .25f : 1f);
                }
            foreach (var l in leavers) if (l.p) { crowd.Add(l.p); crowdW.Add(1f); }
            int n = crowd.Count; if (n == 0) return;
            float P = PersonalSpace, P2 = P * P;
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                {
                    float wi = crowdW[i], wj = crowdW[j]; if (wi + wj <= 0) continue;
                    var a = crowd[i].transform.position; var b = crowd[j].transform.position;
                    float dx = a.x - b.x, dz = a.z - b.z, d2 = dx * dx + dz * dz;
                    if (d2 >= P2) continue;
                    float d = Mathf.Sqrt(d2);
                    if (d < 1e-4f) { dx = 1; dz = 0; d = 1; }
                    float nx = dx / d, nz = dz / d, s = crowd[i].Id < crowd[j].Id ? .5f : -.5f;
                    float ux = nx - nz * s, uz = nz + nx * s, ul = Mathf.Sqrt(ux * ux + uz * uz);
                    ux /= ul; uz /= ul;
                    float push = (P - Mathf.Min(d, P)), ki = wi / (wi + wj), kj = wj / (wi + wj);
                    a.x += ux * push * ki; a.z += uz * push * ki; b.x -= ux * push * kj; b.z -= uz * push * kj;
                    crowd[i].transform.position = a; crowd[j].transform.position = b;
                }
            float cx = 0, cz = 0;
            for (int i = 0; i < n; i++) { var q = crowd[i].transform.position; CrowdPts.Add(new Vector2(q.x, q.z)); cx += q.x; cz += q.z; }
            CrowdCentre = new Vector2(cx / n, cz / n); CrowdR = 0;
            for (int i = 0; i < n; i++) CrowdR = Mathf.Max(CrowdR, (CrowdPts[i] - CrowdCentre).magnitude);
        }

        /// <summary>No alighting rider within 1.3 m of the queue's head spot: the boarding may start.</summary>
        bool DoorClear()
        {
            var q = DoorPt(1.55f);
            foreach (var l in leavers) { var t = l.p.transform.position; if ((t.x - q.x) * (t.x - q.x) + (t.z - q.y) * (t.z - q.y) < 1.3f * 1.3f) return false; }
            return true;
        }

        public void Tick(float dt, bool running)
        {
            float now = Time.time;
            if (Game.Courier) { TickCourier(dt, now); return; }
            if (running && Pickup && phase == Phase.None) waitT += dt;
            if (phase == Phase.None)
                for (int i = 0; i < waiting.Count; i++)
                {
                    var g = waiting[i];
                    var p = g.transform.position;
                    g.StandStill();   // idle: weight shift, looking around (the hailing arm is set right after)
                    p.y = .2f; g.transform.position = p;
                    float d = new Vector2(bus.X - p.x, bus.Z - p.z).magnitude;
                    // hailing passengers wave when the dolmuş is in sight
                    if (Hailing && i == 0 && d < 70)
                    {
                        g.RaiseArm(now);
                        if (!hailCalled && d < 35) { hailCalled = true; Voice.Play("hey", p); }
                        // drove right past without stopping: they call after it
                        if (d < 8f && Mathf.Abs(bus.V) > 6f) passedClose = true;
                        if (passedClose && !calledAfter && d > 22f && Pickup)
                        {
                            calledAfter = true;
                            Voice.Play("durmadi", p + Vector3.up * 1.6f);
                            Hud.Toast("Yolcu arkandan seslendi: \"Hay aksi, bu da durmadı!\"");
                        }
                    }
                    else if (waitT > 40f) g.CheckWatch(now);   // been waiting a while: glance at the watch
                }
            // passengers call their stop when it is close
            if (!Pickup && !announced && phase == Phase.None && new Vector2(bus.X - Target.px, bus.Z - Target.pz).magnitude < 60)
            {
                announced = true;
                // real map: the stop is a real street ("80. Yıl Caddesi durağında inecek var!")
                Hud.Toast((!string.IsNullOrEmpty(Target.name) ? "Yolcu: " + Target.name + " durağında inecek var!" : AlightCalls[Random.Range(0, AlightCalls.Length)])
                          + (Both ? " Durakta binecekler de bekliyor." : ""));
                Voice.Play("inecek", bus.transform.position + Vector3.up * 1.6f);
            }

            if (running)
            {
                if (phase == Phase.None)
                {
                    float d = new Vector2(bus.X - Target.px, bus.Z - Target.pz).magnitude;
                    if (d < 5.5f && Mathf.Abs(bus.V) < 1.2f)
                    {
                        boardT += dt;
                        if (boardT > .6f)
                        {
                            boardT = 0;
                            var r = bus.RightV;
                            bool farSide = (Target.sx - bus.X) * r.x + (Target.sz - bus.Z) * r.z < 0;
                            StartSeq(Pickup, farSide);
                            BoardingAfterDrop = false; offHere = 0;
                        }
                    }
                    else boardT = 0;
                }
                TrackMood(dt);
                UpdSeq(dt);
            }
            bus.Locked = phase != Phase.None;
            Separate();

            doorT = Mathf.Clamp01(doorT + (doorOpen ? 1 : -1) * dt * 1.4f);
            bus.model.SetDoor(doorT);

            ring.Rotate(0, dt * Mathf.Rad2Deg, 0);
            var rp = ring.position; rp.y = .15f + Mathf.Sin(now * 3.3f) * .08f; ring.position = rp;
            // real map: follow the GPS route (the straight line to the stop pointed through blocks of flats)
            float aimX = Target.px, aimZ = Target.pz;
            if (Route != null && Route.HasRoute) { aimX = Route.Ahead.x; aimZ = Route.Ahead.y; }
            arrow.SetPositionAndRotation(new Vector3(bus.X, 4.4f + Mathf.Sin(now * 4) * .15f, bus.Z),
                Quaternion.Euler(0, Mathf.Atan2(aimX - bus.X, aimZ - bus.Z) * Mathf.Rad2Deg, 0));
        }

        /// <summary>Riders got off: the smooth-ride tip, the goodbye, and the ride is done.</summary>
        void FinishDrop()
        {
            int smooth = 0;
            foreach (var r in Rides) if (dropping != null && r.dest == dropping.dest && roughTotal == r.roughAtBoard) smooth += r.n * SmoothTipPerRider;
            var at = bus.transform.position + bus.RightV * 2f + Vector3.up * 1.6f;
            if (smooth > 0)
            {
                Money += smooth; Paid?.Invoke();
                Hud.Toast(Fare + " yolcu indi · \"Ellerine sağlık kaptan, rahat geldik!\" +" + smooth + " TL bahşiş");
                Voice.Play("rahat", at);
            }
            else
            {
                Hud.Toast(Fare + " yolcu indi · \"Kolay gelsin kaptan!\"");
                Voice.Play("kolay", at);
            }
            if (dropping != null) { var d = dropping.dest; Rides.RemoveAll(r => r.dest == d); }
            dropping = null;
        }

        public void SetArrowVisible(bool v) => arrow.gameObject.SetActive(v && (!Game.Courier || Target != null));

        /// <summary>Kurye mode: no door, no boarding; only the target ring and the arrow over the scooter move.</summary>
        void TickCourier(float dt, float now)
        {
            bus.Locked = false;
            if (Target == null) return;
            ring.Rotate(0, dt * Mathf.Rad2Deg, 0);
            var rp = ring.position; rp.y = .15f + Mathf.Sin(now * 3.3f) * .08f; ring.position = rp;
            float aimX = Target.px, aimZ = Target.pz;
            if (Route != null && Route.HasRoute) { aimX = Route.Ahead.x; aimZ = Route.Ahead.y; }
            arrow.SetPositionAndRotation(new Vector3(bus.X, 2.9f + Mathf.Sin(now * 4) * .12f, bus.Z),
                Quaternion.Euler(0, Mathf.Atan2(aimX - bus.X, aimZ - bus.Z) * Mathf.Rad2Deg, 0));
        }

        void UpdSeq(float dt)
        {
            for (int i = leavers.Count - 1; i >= 0; i--)
            {
                var l = leavers[i];
                var t = l.path[l.k];
                if (l.p.WalkTo(t.x, t.y, dt, 1.4f)) { l.k++; leavers[i] = l; if (l.k >= l.path.Count) { Destroy(l.p.gameObject); leavers.RemoveAt(i); } }
            }
            if (phase == Phase.None) return;
            seqT += dt;
            if (phase == Phase.Open)
            {
                if (doorT >= 1)
                {
                    phase = Phase.Move; seqT = 0;
                    if (boarding && !greeted)
                    {
                        greeted = true; var d = DoorPt(1.5f);
                        if (waitT > 100f) { Voice.Play("gec", new Vector3(d.x, 1.6f, d.y)); Hud.Toast("Yolcu: \"Nerede kaldın kaptan, yarım saattir bekliyorum!\""); }
                        else Voice.Play(Game.Osm && Voice.Has("selamadana") ? "selamadana" : "selam", new Vector3(d.x, 1.6f, d.y));   // Adana: Çarşı, Kurttepe…
                    }
                }
                return;
            }
            if (phase == Phase.Move)
            {
                if (boarding)
                {
                    if (queue.Count == 0) { phase = Phase.Close; return; }
                    for (int i = 0; i < queue.Count; i++)
                    {
                        var g = queue[i];
                        if (i == 0 && g.atDoorQueue)
                        {
                            var ip = DoorPt(.45f);
                            if (g.WalkTo(ip.x, ip.y, dt, 1.1f)) { waiting.Remove(g); Destroy(g.gameObject); queue.RemoveAt(0); seqN++; Aboard++; i--; }
                            else { var p = g.transform.position; p.y = .32f; g.transform.position = p; }
                        }
                        else if (g.waypoints != null && g.waypoints.Length > 0)
                        {
                            if (g.WalkTo(g.waypoints[0].x, g.waypoints[0].y, dt, 2.3f))
                            {
                                var rest = new Vector2[g.waypoints.Length - 1];
                                System.Array.Copy(g.waypoints, 1, rest, 0, rest.Length);
                                g.waypoints = rest;
                            }
                        }
                        else
                        {
                            var q = DoorPt(1.55f + i * .75f);
                            if (g.WalkTo(q.x, q.y, dt) && i == 0) g.atDoorQueue = true;
                        }
                    }
                }
                else
                {
                    if (seqN < queue.Count && seqT > .9f * seqN)
                    {
                        var g = queue[seqN++];
                        var ip = DoorPt(.45f); var op = DoorPt(1.7f); var s = Target; int tg = R() < .5f ? 1 : -1;
                        g.gameObject.SetActive(true);
                        g.transform.position = new Vector3(ip.x, .32f, ip.y);
                        var path = new List<Vector2> { op };
                        if (far) { var a = Around(); a.Reverse(); path.AddRange(a); }
                        // away along the kerb in front of the waiting line (it stands 0.5 m behind the sign, the
                        // kerb is 1.4 m in front of it), then back onto the sidewalk past the shelter. Before
                        // 2026-12-07 the riders walked straight through the people waiting at the sign.
                        var T = new Vector2(s.fz, -s.fx); var F = new Vector2(s.fx, s.fz); var S0 = new Vector2(s.sx, s.sz);
                        float a1 = Vector2.Dot(path[path.Count - 1] - S0, T) + tg * 1.3f;
                        path.Add(S0 + T * a1 + F * .75f);
                        path.Add(S0 + T * (tg * Mathf.Max(7f, Mathf.Abs(a1) + 2f)) + F * .75f);
                        path.Add(S0 + T * (tg * 12f) - F * 2.2f);
                        leavers.Add((g, path, 0));
                        Aboard--;
                    }
                    else if (seqN >= queue.Count && seqT > .9f * seqN + .8f && (!Both || waiting.Count == 0 || DoorClear()))
                    {
                        if (Both && waiting.Count > 0)
                        {   // riders off (and out of the doorway): now the waiting people get on through the open door
                            offHere = queue.Count;
                            FinishDrop();
                            boarding = true; BoardingAfterDrop = true; Pickup = true;
                            seqT = 0; seqN = 0; queue.Clear();
                            FillQueue();
                            if (!greeted) { greeted = true; var dd = DoorPt(1.5f); Voice.Play(Game.Osm && Voice.Has("selamadana") ? "selamadana" : "selam", new Vector3(dd.x, 1.6f, dd.y)); }
                        }
                        else phase = Phase.Close;
                    }
                }
                return;
            }
            if (phase == Phase.Close)
            {
                doorOpen = false;
                if (doorT <= 0)
                {
                    if (boarding)
                    {
                        foreach (var g in waiting) if (g) Destroy(g.gameObject);
                        waiting.Clear();
                        RoughEvents = 0;   // a new ride starts
                        var dest = seqN > 0 ? DestFrom(Target) : null;
                        if (seqN > 0) { Rides.Add(new Ride { dest = dest, n = seqN, roughAtBoard = roughTotal }); GroupsCarried++; }
                        // dolmuş fares are paid on boarding and passed forward hand to hand
                        float dist = dest != null ? new Vector2(dest.px - Target.px, dest.pz - Target.pz).magnitude : 0;
                        int earn = Mathf.RoundToInt(seqN * (20 + dist * .15f));
                        int tip = Mathf.RoundToInt(earn * TipRate);
                        if (BoardingAfterDrop)
                        {
                            BothStops++; LastBothOff = offHere; LastBothOn = seqN;
                            Debug.Log($"[SariDolmus] stop '{Target.name}': {offHere} off, then {seqN} on (aboard {Aboard})");
                            BoardingAfterDrop = false; Both = false;
                        }
                        if (seqN > 0)
                        {
                            Money += earn + tip;
                            Paid?.Invoke();
                            Hud.Toast(tip > 0 ? seqN + " yolcu bindi: +" + earn + " TL ücret, +" + tip + " TL bahşiş"
                                              : seqN + " yolcu bindi · ücretler elden ele öne geldi: +" + earn + " TL");
                            Voice.Play("para", bus.transform.position + Vector3.up * 1.6f);
                        }
                        ChooseNext();
                    }
                    else
                    {
                        FinishDrop();
                        ChooseNext();
                    }
                    phase = Phase.None;
                }
            }
        }
    }
}
