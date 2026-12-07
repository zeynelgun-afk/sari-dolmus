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
                w.edge = e.id; w.side = side; w.s = s; w.dir = Random.value < .5f ? 1 : -1; w.state = 0;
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
                w.p.transform.SetPositionAndRotation(new Vector3(p.x, .2f, p.y), Quaternion.Euler(0, Mathf.Atan2(t.x, t.y) * Mathf.Rad2Deg, 0));
                if ((p.x - cam.x) * (p.x - cam.x) + (p.y - cam.z) * (p.y - cam.z) < 70f * 70f) w.p.Animate(dt, 4.6f * w.sp);
                else w.p.ModelOff();   // moved away (bubble, camera jump): back to the light figure
            }
        }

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
