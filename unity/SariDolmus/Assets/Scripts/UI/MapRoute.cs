using System.Collections.Generic;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// GPS for the real map: the shortest drivable route from the dolmuş to the target stop (RoadNet.Route), drawn
    /// as a bright ribbon plus a stop pin that only the map camera sees (layer 31, high above the roofs), and the
    /// point ~25 m ahead on the route for the HUD arrow. Recomputed twice a second and whenever the target changes.
    /// Ribbon width follows the map zoom so it is about the same number of pixels on the minimap and the big map.
    /// </summary>
    public class MapRoute : MonoBehaviour
    {
        public const int Layer = 31;
        const float Y = 120f;   // above the tallest towers (14 floors ≈ 50 m), below the map camera (200 m)

        Game game;
        Mesh ribbon, pin, line;
        Material pickMat, dropMat, pinRing, lineMat;
        MeshRenderer ribbonR, pinR, ringR, lineR;
        Transform pinT, ringT;
        readonly List<Vector2> pts = new List<Vector2>();
        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<int> tris = new List<int>();
        float timer, width = -1;
        Mission.Stop lastTarget; bool lastPickup, lastBoth;

        /// <summary>Route found; its length (m) and the point the HUD arrow should aim at.</summary>
        public bool HasRoute; public float Length; public Vector2 Ahead;

        public static MapRoute Create(Game g)
        {
            var go = new GameObject("MapRoute");
            go.transform.SetParent(g.transform, false);
            var r = go.AddComponent<MapRoute>();
            r.game = g;
            r.Build();
            return r;
        }

        void Build()
        {
            pickMat = MatLib.Emissive(MatLib.Hex(0x1fa64f), MatLib.Hex(0x1fa64f), .3f);   // 1.4 blew out to pale cyan on the map
            dropMat = MatLib.Emissive(MatLib.Hex(0xf07010), MatLib.Hex(0xf07010), .3f);
            pinRing = MatLib.Emissive(Color.white, Color.white, .3f);
            ribbon = new Mesh { name = "RouteRibbon" }; ribbon.MarkDynamic();
            ribbonR = Part("Route", ribbon, out _);
            pin = Disc(24);
            ringR = Part("RouteStopRing", pin, out ringT);
            ringR.sharedMaterial = pinRing;
            pinR = Part("RouteStop", pin, out pinT);
            // the dolmuş line (İTİMAT 4, Mission.LinePts) as a thinner blue band under the GPS route
            lineMat = MatLib.Emissive(MatLib.Hex(0x2b6fd6), MatLib.Hex(0x2b6fd6), .3f);
            line = new Mesh { name = "LineRibbon" };
            lineR = Part("DolmusLine", line, out _);
            lineR.sharedMaterial = lineMat;
            // the main camera never draws the GPS layer
            var cam = Camera.main;
            if (cam != null) cam.cullingMask &= ~(1 << Layer);
        }

        MeshRenderer Part(string name, Mesh m, out Transform t)
        {
            var go = new GameObject(name) { layer = Layer };
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            t = go.transform;
            return r;
        }

        static Mesh Disc(int seg)
        {
            var m = new Mesh { name = "RouteDisc" };
            var v = new Vector3[seg + 1]; var ix = new int[seg * 3];
            for (int i = 0; i < seg; i++)
            {
                float a = i * Mathf.PI * 2 / seg;
                v[i + 1] = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                ix[3 * i] = 0; ix[3 * i + 1] = 1 + (i + 1) % seg; ix[3 * i + 2] = 1 + i;   // facing up
            }
            m.vertices = v; m.triangles = ix; m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        /// <summary>Called by the HUD with the map camera's orthographic size (zoom).</summary>
        public void SetZoom(float ortho)
        {
            float w = Mathf.Max(3.5f, ortho * .05f);
            if (Mathf.Abs(w - width) < .05f) return;
            width = w;
            RebuildRibbon();
            var lp = game.mission != null ? game.mission.LinePts : null;
            if (lp != null && lp.Count >= 2 && !Game.Courier) Ribbon(line, lp, width * .35f, Y - 1f, verts, tris);   // kurye: no dolmuş line
        }

        void LateUpdate()
        {
            var m = game.mission; var b = game.bus; var net = RoadNet.Current;
            bool show = net != null && m != null && m.Target != null && game.Started;
            ribbonR.enabled = pinR.enabled = ringR.enabled = show && HasRoute;
            if (net == null || m == null || m.Target == null) { HasRoute = false; return; }
            timer -= Time.unscaledDeltaTime;
            if (timer > 0 && m.Target == lastTarget && m.Pickup == lastPickup && m.Both == lastBoth) { UpdateAhead(new Vector2(b.X, b.Z)); return; }
            timer = .5f; lastTarget = m.Target; lastPickup = m.Pickup; lastBoth = m.Both;
            var from = new Vector2(b.X, b.Z);
            var fwd = new Vector2(b.Fwd.x, b.Fwd.z);
            var to = new Vector2(m.Target.px, m.Target.pz);
            HasRoute = net.Route(from, fwd, to, pts, out Length);
            if (!HasRoute) return;
            pts.Insert(0, from);   // from the van itself onto the street centre
            Length += (pts.Count > 1 ? (pts[1] - from).magnitude : 0);
            var mat = m.Pickup ? pickMat : dropMat;
            ribbonR.sharedMaterial = mat; pinR.sharedMaterial = mat;
            ringR.sharedMaterial = m.Both ? pickMat : pinRing;   // drop + board at the same stop: orange pin, green rim
            float r = Mathf.Max(5f, width * 1.7f);
            pinT.localPosition = new Vector3(to.x, Y + .2f, to.y); pinT.localScale = new Vector3(r, 1, r);
            ringT.localPosition = new Vector3(to.x, Y + .1f, to.y); ringT.localScale = new Vector3(r * 1.3f, 1, r * 1.3f);
            RebuildRibbon();
            UpdateAhead(from);
        }

        /// <summary>The route point ~25 m along the route from where the van is now (the HUD arrow aims at it).</summary>
        void UpdateAhead(Vector2 p)
        {
            if (!HasRoute || pts.Count < 2) return;
            // nearest segment to the van, then walk 25 m forward
            int bi = 0; float bd = float.MaxValue, bt = 0;
            for (int i = 0; i + 1 < pts.Count && i < 40; i++)
            {
                var a = pts[i]; var d = pts[i + 1] - a; float l2 = d.sqrMagnitude; if (l2 < 1e-4f) continue;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / l2);
                float dist = (a + d * t - p).sqrMagnitude;
                if (dist < bd) { bd = dist; bi = i; bt = t; }
            }
            float left = 25f;
            var q = Vector2.Lerp(pts[bi], pts[bi + 1], bt);
            for (int i = bi; i + 1 < pts.Count; i++)
            {
                var b = pts[i + 1]; float l = (b - q).magnitude;
                if (l >= left) { Ahead = q + (b - q) * (left / Mathf.Max(l, 1e-4f)); return; }
                left -= l; q = b;
            }
            Ahead = pts[pts.Count - 1];
        }

        void RebuildRibbon()
        {
            if (!HasRoute || pts.Count < 2 || width <= 0) { ribbon.Clear(); return; }
            Ribbon(ribbon, pts, width, Y, verts, tris);
        }

        static void Ribbon(Mesh mesh, List<Vector2> pts, float width, float Y, List<Vector3> verts, List<int> tris)
        {
            verts.Clear(); tris.Clear();
            float h = width / 2;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                var a = pts[i]; var b = pts[i + 1]; var d = b - a; float l = d.magnitude; if (l < .01f) continue;
                d /= l; var nrm = new Vector2(-d.y, d.x) * h;
                int k = verts.Count;
                verts.Add(new Vector3(a.x + nrm.x, Y, a.y + nrm.y)); verts.Add(new Vector3(a.x - nrm.x, Y, a.y - nrm.y));
                verts.Add(new Vector3(b.x + nrm.x, Y, b.y + nrm.y)); verts.Add(new Vector3(b.x - nrm.x, Y, b.y - nrm.y));
                tris.Add(k); tris.Add(k + 2); tris.Add(k + 1); tris.Add(k + 1); tris.Add(k + 2); tris.Add(k + 3);
                // round-ish joint: an octagon at each corner so bends have no gaps
                int c = verts.Count; verts.Add(new Vector3(b.x, Y, b.y));
                for (int j = 0; j < 8; j++) { float an = j * Mathf.PI / 4; verts.Add(new Vector3(b.x + Mathf.Cos(an) * h, Y, b.y + Mathf.Sin(an) * h)); }
                for (int j = 0; j < 8; j++) { tris.Add(c); tris.Add(c + 1 + (j + 1) % 8); tris.Add(c + 1 + j); }
            }
            mesh.Clear();
            if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
        }
    }
}
