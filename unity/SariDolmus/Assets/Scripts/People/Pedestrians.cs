using System.Collections.Generic;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Faz 6 pedestrians: walk the sidewalk loop of a block (3.4 m in from the curb) and at corners sometimes
    /// continue straight across the road on the zebra — only while the traffic they cross has RED.
    /// Pedestrians on a crossing are published in <see cref="Crossing"/> so traffic (IDM) yields to them.
    /// </summary>
    public partial class Pedestrians : MonoBehaviour
    {
        class Walker
        {
            public Person p; public int bi, bj; public float t; public int dir; public float sp;
            public int edge, side; public float s;   // real map (Pedestrians.Osm.cs)
            public int state;            // 0 loop, 1 waiting at corner, 2 crossing
            public Vector2 target; public int nbi, nbj; public float targetT, wait; public int crossAxis, sa, sb;
            public int lastCorner = -1;
            public float off;            // sideways step round the people at the dolmuş stop (Pedestrians.Osm Sidestep)
        }

        public static readonly List<Vector2> Crossing = new List<Vector2>();
        readonly List<Walker> walkers = new List<Walker>();
        Traffic traffic;
        static readonly float L = (City.B - 6.8f) / 2;
        static readonly Vector2[] Corners = { new Vector2(-L, -L), new Vector2(L, -L), new Vector2(L, L), new Vector2(-L, L) };

        public void Build(Traffic t, int count)
        {
            traffic = t;
            if (Game.Osm) { BuildOsm(count); return; }
            for (int k = 0; k < count; k++)
            {
                var p = Person.Create(transform);
                int bi = Rng.Int(City.N), bj = Rng.Int(City.N);
                walkers.Add(new Walker { p = p, bi = bi, bj = bj, t = Rng.Next() * 4, dir = Rng.Next() < .5f ? 1 : -1, sp = 1.1f + Rng.Next() * .5f });
            }
        }

        static Vector2 BlockCentre(int i, int j) => new Vector2(City.BlockC(i), City.BlockC(j));

        static Vector2 RectPt(int i, int j, float t)
        {
            t = ((t % 4) + 4) % 4; int s = Mathf.FloorToInt(t); float f = t - s;
            if (s > 3) { s = 0; f = 0; }   // t % 4 = -1e-8 → (+4) % 4 rounds to exactly 4.0f (IndexOutOfRange, seen 2026-11-29)
            return BlockCentre(i, j) + Vector2.Lerp(Corners[s], Corners[(s + 1) % 4], f);
        }

        public void Tick(float dt)
        {
            Crossing.Clear();
            if (Game.Osm) { TickOsm(dt); return; }
            float perim = City.B - 6.8f;
            var cm = Camera.main; var cam = cm != null ? cm.transform.position : Vector3.zero;
            foreach (var w in walkers)
            {
                if (w.state == 0)
                {
                    float prevT = w.t;
                    w.t += w.dir * w.sp / perim * dt;
                    // reached a corner?
                    int c0 = Mathf.FloorToInt(prevT), c1 = Mathf.FloorToInt(w.t);
                    if (c0 != c1)
                    {
                        int corner = ((w.dir > 0 ? c1 : c0) % 4 + 4) % 4;
                        if (corner != w.lastCorner && Random.value < .35f && PlanCrossing(w, corner)) { w.lastCorner = -1; continue; }
                        w.lastCorner = corner;
                    }
                    var a = RectPt(w.bi, w.bj, w.t); var a2 = RectPt(w.bi, w.bj, w.t + w.dir * .01f);
                    w.p.transform.SetPositionAndRotation(new Vector3(a.x, .2f, a.y), Quaternion.Euler(0, Mathf.Atan2(a2.x - a.x, a2.y - a.y) * Mathf.Rad2Deg, 0));
                    // gait phase matched to the walking speed (no foot sliding); limbs only animate near the camera
                    if ((a.x - cam.x) * (a.x - cam.x) + (a.y - cam.z) * (a.y - cam.z) < 70f * 70f) w.p.Animate(dt, 4.6f * w.sp);
                }
                else if (w.state == 1)
                {
                    w.wait += dt;
                    var wp = w.p.transform.position;
                    if ((wp.x - cam.x) * (wp.x - cam.x) + (wp.z - cam.z) * (wp.z - cam.z) < 70f * 70f) w.p.StandStill();
                    if (Traffic.Signals[w.sa, w.sb].State(w.crossAxis, traffic.SimTime) == 2 && TimeLeftRed(w) > 6f) w.state = 2;
                    else if (w.wait > 30) w.state = 0;   // gives up, keeps walking around the block
                }
                else
                {
                    var p = w.p.transform.position;
                    Crossing.Add(new Vector2(p.x, p.z));
                    if (w.p.WalkTo(w.target.x, w.target.y, dt, 1.45f))
                    {
                        w.bi = w.nbi; w.bj = w.nbj; w.t = w.targetT; w.state = 0; w.wait = 0;
                    }
                }
            }
        }

        /// <summary>Seconds of red left for the crossed axis (pedestrians only start with enough time).</summary>
        float TimeLeftRed(Walker w)
        {
            float t = 0; while (t < 30 && Traffic.Signals[w.sa, w.sb].State(w.crossAxis, traffic.SimTime + t) == 2) t += .5f;
            return t;
        }

        /// <summary>Continue straight across the road ahead of this corner, if there is a block on the other side.</summary>
        bool PlanCrossing(Walker w, int corner)
        {
            // direction the walker arrives from (perimeter order SW→SE→NE→NW is counter-clockwise)
            var from = Corners[(corner - w.dir + 4) % 4]; var at = Corners[corner];
            var d = (at - from).normalized;                       // heading along the edge
            int di = Mathf.RoundToInt(d.x), dj = Mathf.RoundToInt(d.y);
            int ni = w.bi + di, nj = w.bj + dj;
            if (ni < 0 || nj < 0 || ni >= City.N || nj >= City.N) return false;
            if (City.Parks.Contains(ni + "," + nj) && Random.value < .5f) { }   // parks are fine to walk into
            // mirrored corner on the neighbour block
            var nc = new Vector2(di != 0 ? -at.x : at.x, dj != 0 ? -at.y : at.y);
            int nCorner = System.Array.IndexOf(Corners, nc);
            w.nbi = ni; w.nbj = nj; w.targetT = nCorner;
            var tgt = BlockCentre(ni, nj) + nc;
            w.target = tgt;
            // the intersection next to this corner and the axis of the traffic being crossed
            w.sa = w.bi + (at.x > 0 ? 1 : 0); w.sb = w.bj + (at.y > 0 ? 1 : 0);
            if (Traffic.Signals[w.sa, w.sb] == null) return false;   // only cross at signalised junctions
            w.crossAxis = di != 0 ? 0 : 1;    // walking along x crosses the N-S road
            w.state = 1; w.wait = 0;
            return true;
        }
    }
}
