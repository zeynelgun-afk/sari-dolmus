using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Pedestrians on the real map (docs/HARITA_OSM.md): they walk the sidewalk of a road edge (1.4 m in from the
    /// kerb), and at its end either turn the corner onto the next street's sidewalk on the same side or cross that
    /// street to the far sidewalk (published in Crossing, so cars yield). Dead ends and the map edge: turn back.
    /// Choices use MatLib.Hash for the start and UnityEngine.Random while walking (not Rng).
    /// </summary>
    public partial class Pedestrians
    {
        const float Inset = 1.4f;
        int stateCrossed;
        public int OsmCrossings => stateCrossed;   // tests

        // whole-neighbourhood map: walkers live within BubbleR of the dolmuş; one farther away is moved to a sidewalk
        // RingMin–RingMax away (beyond the fog end), like the cars (Traffic.Osm.cs)
        const float BubbleR = 440f, RingMin = 310f, RingMax = 420f;
        Vector2[] edgeMid;
        readonly System.Collections.Generic.List<int> ringBuf = new System.Collections.Generic.List<int>();
        int bubbleNext;
        public int BubbleMoves;   // tests

        Vector2 BusPos => traffic != null && traffic.Bus != null ? new Vector2(traffic.Bus.X, traffic.Bus.Z) : Vector2.zero;

        void BuildOsm(int count)
        {
            var net = RoadNet.Current; if (net == null) return;
            edgeMid = new Vector2[net.Edges.Count];
            for (int i = 0; i < net.Edges.Count; i++) edgeMid[i] = RoadNet.PointAt(net.Edges[i], net.Edges[i].len / 2, out _);
            var pool = new System.Collections.Generic.List<RoadNet.Edge>();
            var b0 = BusPos;
            foreach (var e0 in net.Edges) if (!Game.OsmBig || (edgeMid[e0.id] - b0).magnitude < BubbleR - 60) pool.Add(e0);
            if (pool.Count == 0) pool.AddRange(net.Edges);
            for (int k = 0, tries = 0; walkers.Count < count && tries < count * 5; k++, tries++)
            {
                var e = pool[(int)(MatLib.Hash(k, 1, 2727) * pool.Count) % pool.Count];
                if (e.len < 15) continue;
                var w = new Walker { edge = e.id, side = MatLib.Hash(k, 2, 2727) < .5f ? 1 : -1, s = Mathf.Lerp(5, e.len - 5, MatLib.Hash(k, 3, 2727)),
                                     dir = MatLib.Hash(k, 4, 2727) < .5f ? 1 : -1, sp = 1.05f + MatLib.Hash(k, 5, 2727) * .5f };
                var p = SidewalkPoint(e, w.side, w.s, out _);
                if (OsmCity.Current != null && (OsmCity.Current.InsideBuildingPad(p, .3f) || OsmCity.Current.WalkBlocked(e, w.side, w.s))) continue;
                w.p = Person.Create(transform);
                walkers.Add(w);
            }
        }

        static Vector2 SidewalkPoint(RoadNet.Edge e, int side, float s, out Vector2 t)
        {
            var p = RoadNet.PointAt(e, s, out t);
            // closer to the kerb where a building stands near it (OSM footprints can reach into the sidewalk)
            float inset = OsmCity.Current != null ? OsmCity.Current.WalkInset(e, side, s) : Inset;
            return p + RoadNet.Right(t) * side * (e.width / 2 + inset);
        }

        /// <summary>Tests (teleports): every walker to a sidewalk 30 m – RingMax around p.</summary>
        public void ScatterAround(Vector2 p)
        {
            var net = RoadNet.Current; if (net == null || edgeMid == null) return;
            foreach (var w in walkers) { w.state = 0; Relocate(net, w, p, 30f, RingMax); }
        }

        void RelocateFar(RoadNet net)
        {
            if (!Game.OsmBig || walkers.Count == 0) return;
            var b = BusPos;
            for (int k = 0; k < 4; k++)
            {
                var w = walkers[bubbleNext++ % walkers.Count];
                if (w.state == 2) continue;
                var q = w.p.transform.position;
                if ((new Vector2(q.x, q.z) - b).sqrMagnitude < BubbleR * BubbleR) continue;
                Relocate(net, w, b, RingMin, RingMax);
            }
        }

        void Relocate(RoadNet net, Walker w, Vector2 b, float rMin, float rMax)
        {
            ringBuf.Clear();
            for (int i = 0; i < edgeMid.Length; i++)
            {
                float dm = (edgeMid[i] - b).magnitude;
                if (dm > rMin && dm < rMax && net.Edges[i].len >= 15) ringBuf.Add(i);
            }
            if (ringBuf.Count == 0) return;
            for (int tries = 0; tries < 6; tries++)
            {
                var e = net.Edges[ringBuf[Random.Range(0, ringBuf.Count)]];
                int side = Random.value < .5f ? 1 : -1; float s = Random.Range(5f, e.len - 5f);
                var p = SidewalkPoint(e, side, s, out var t);
                if (OsmCity.Current != null && (OsmCity.Current.InsideBuildingPad(p, .3f) || OsmCity.Current.WalkBlocked(e, side, s))) continue;
                w.edge = e.id; w.side = side; w.s = s; w.dir = Random.value < .5f ? 1 : -1; w.state = 0; w.off = 0;
                w.p.transform.SetPositionAndRotation(new Vector3(p.x, .2f, p.y), Quaternion.Euler(0, Mathf.Atan2(t.x, t.y) * Mathf.Rad2Deg, 0));
                BubbleMoves++;
                return;
            }
        }

        void TickOsm(float dt)
        {
            var net = RoadNet.Current; if (net == null) return;
            RelocateFar(net);
            var cm = Camera.main; var cam = cm != null ? cm.transform.position : Vector3.zero;
            foreach (var w in walkers)
            {
                var e = net.Edges[w.edge];
                if (w.state == 2)
                {
                    var q = w.p.transform.position;
                    Crossing.Add(new Vector2(q.x, q.z));
                    if (w.p.WalkTo(w.target.x, w.target.y, dt, 1.45f)) w.state = 0;
                    continue;
                }
                w.s += w.dir * w.sp * dt;
                float lo = net.Nodes[e.a].radius > 0 ? net.Nodes[e.a].radius - 1 : 0, hi = e.len - (net.Nodes[e.b].radius > 0 ? net.Nodes[e.b].radius - 1 : 0);
                if (w.s < lo || w.s > hi) { NextStreet(w, net, w.s > hi ? e.b : e.a); continue; }
                if (OsmCity.Current != null && OsmCity.Current.WalkBlocked(e, w.side, w.s + w.dir * 1.5f))
                {   // a building stands over the sidewalk ahead: turn round
                    w.dir = -w.dir; w.s += w.dir * w.sp * dt;
                }
                var p = SidewalkPoint(e, w.side, w.s, out var t);
                if (FarCull.CanSkipWalker(p.x, p.y, w.p.Id)) continue;   // far or fully fogged: the transform may wait (FarCull)
                if (w.dir < 0) t = -t;
                if ((w.off != 0 || Mission.CrowdPts.Count > 0) && !SidestepOff) p = Sidestep(w, p, t, dt);
                w.p.transform.SetPositionAndRotation(new Vector3(p.x, .2f, p.y), Quaternion.Euler(0, Mathf.Atan2(t.x, t.y) * Mathf.Rad2Deg, 0));
                if ((p.x - cam.x) * (p.x - cam.x) + (p.y - cam.z) * (p.y - cam.z) < 70f * 70f) w.p.Animate(dt, 4.6f * w.sp);
                else w.p.ModelOff();   // moved away (bubble, camera jump): back to the light figure
            }
        }

        /// <summary>
        /// Walking past the people at the dolmuş stop (Mission.CrowdPts: waiting, queueing, alighting): the walker
        /// eases sideways off its sidewalk line so it passes everyone within 1.8 m ahead at least 0.6 m apart (to the
        /// side it is already on), at most 1.3 m off the line; when that is not enough (a queue across the
        /// sidewalk) it turns round. Only near the stop; 2026-12-07, walkers went straight through the waiting line.
        /// </summary>
        Vector2 Sidestep(Walker w, Vector2 p, Vector2 t, float dt)
        {
            const float Clear = .6f, MaxSide = 1.3f;
            var n = new Vector2(t.y, -t.x);   // right of the walking direction
            float want = 0;
            var pts = Mission.CrowdPts;
            float reach = Mission.CrowdR + 3f;
            if (pts.Count > 0 && (p - Mission.CrowdCentre).sqrMagnitude < reach * reach)
            {
                // people beside or up to 1.8 m ahead block the lateral band [l − Clear, l + Clear]; the walker takes
                // the free lateral spot (its line, where it is now, or a band edge) closest to where it is now
                bool any = false;
                for (int i = 0; i < pts.Count; i++)
                {
                    var rel = pts[i] - p; float a = Vector2.Dot(rel, t);
                    if (a > -.6f && a < 1.8f) { any = true; break; }
                }
                if (any)
                {
                    float best = float.MaxValue; want = float.NaN;
                    for (int c = -2; c < pts.Count * 2; c++)
                    {
                        float cand;
                        if (c == -2) cand = 0; else if (c == -1) cand = w.off;
                        else
                        {
                            var rel = pts[c >> 1] - p; float a = Vector2.Dot(rel, t);
                            if (a <= -.6f || a >= 1.8f) continue;
                            cand = Vector2.Dot(rel, n) + ((c & 1) == 0 ? -Clear - .01f : Clear + .01f);
                        }
                        if (Mathf.Abs(cand) > MaxSide) continue;
                        bool free = true;
                        for (int i = 0; i < pts.Count && free; i++)
                        {
                            var rel = pts[i] - p; float a = Vector2.Dot(rel, t);
                            if (a > -.6f && a < 1.8f && Mathf.Abs(Vector2.Dot(rel, n) - cand) < Clear) free = false;
                        }
                        float cost = Mathf.Abs(cand - w.off) + Mathf.Abs(cand) * .1f;
                        if (free && cost < best) { best = cost; want = cand; }
                    }
                    if (float.IsNaN(want))
                    {   // no way past (a queue across the sidewalk): turn round; n flips with the direction
                        float keep = w.off; w.dir = -w.dir; w.off = -keep; SidestepTurns++;
                        return p + n * keep;
                    }
                }
            }
            w.off = Mathf.MoveTowards(w.off, want, dt * 1.5f);
            return p + n * w.off;
        }

        /// <summary>Tests: the walker nearest to p goes onto p's sidewalk, `back` metres before it, walking through
        /// p (dir +1 along the street, −1 against it).</summary>
        Walker lastSent;
        public Person TestWalkThrough(Vector2 p, float back, int dir)
        {
            var net = RoadNet.Current; if (net == null || walkers.Count == 0) return null;
            var e = net.Nearest(p, out var s, out var lat); if (e == null) return null;
            Walker best = null; float bd = float.MaxValue;
            foreach (var w in walkers)
            {
                if (w.state == 2 || w == lastSent) continue;
                var q = w.p.transform.position; float d = (new Vector2(q.x, q.z) - p).sqrMagnitude;
                if (d < bd && d > 25f) { bd = d; best = w; }
            }
            if (best == null) return null;
            best.edge = e.id; best.side = lat >= 0 ? 1 : -1; best.dir = dir; best.s = Mathf.Clamp(s - dir * back, 1f, e.len - 1f); best.state = 0; best.off = 0;
            var sp = SidewalkPoint(e, best.side, best.s, out _);
            best.p.transform.position = new Vector3(sp.x, .2f, sp.y);
            lastSent = best;   // a second call picks another walker
            return best.p;
        }
        /// <summary>Tests (-sdNoSidestep): walkers go through the stop's people as before 2026-12-07.</summary>
        public static bool SidestepOff;
        /// <summary>Tests: walkers that turned round in front of the stop's people.</summary>
        public static int SidestepTurns;

        /// <summary>At the end of the sidewalk: round the corner onto the next street (same side), or cross it.</summary>
        void NextStreet(Walker w, RoadNet net, int nodeId)
        {
            var node = net.Nodes[nodeId];
            var cur = net.Edges[w.edge];
            var here = SidewalkPoint(cur, w.side, Mathf.Clamp(w.s, 0, cur.len), out _);
            if (node.boundary || node.edges.Count < 2) { w.dir = -w.dir; w.s = Mathf.Clamp(w.s, 1, cur.len - 1); return; }
            int pick = node.edges[Random.Range(0, node.edges.Count)];
            if (pick == cur.id) pick = node.edges[(node.edges.IndexOf(pick) + 1) % node.edges.Count];
            var ne = net.Edges[pick];
            bool fromA = ne.a == nodeId;
            float s0 = fromA ? node.radius + .5f : ne.len - node.radius - .5f;
            // the two sidewalk starts of the next street; the nearer one is on this corner
            var pr = SidewalkPoint(ne, 1, s0, out _); var pl = SidewalkPoint(ne, -1, s0, out _);
            int near = (pr - here).sqrMagnitude < (pl - here).sqrMagnitude ? 1 : -1;
            bool cross = Random.value < .3f && node.edges.Count >= 3;
            int side = cross ? -near : near;
            var target = side == 1 ? pr : pl;
            var oc = OsmCity.Current;
            if (oc != null && (oc.WalkBlocked(ne, side, s0) || oc.InsideBuildingPad(Vector2.Lerp(here, target, .25f), .2f)
                               || oc.InsideBuildingPad((here + target) / 2, .2f) || oc.InsideBuildingPad(Vector2.Lerp(here, target, .75f), .2f)))
            {   // the way round this corner goes through a building: back along the street we came
                w.dir = -w.dir; w.s = Mathf.Clamp(w.s, 1, cur.len - 1);
                return;
            }
            w.edge = ne.id; w.side = side; w.s = s0; w.dir = fromA ? 1 : -1;
            if (cross || (target - here).sqrMagnitude > 9f)
            {
                // walk over (a crossing, or a wide corner) instead of jumping
                w.target = target; w.state = 2;
                if (cross) stateCrossed++;
            }
        }
    }
}
