using System.Collections;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// -sdKitShots (real map, then quit): close-ups of the Blender kits, each view twice in the same run, kit on
    /// (kit_&lt;view&gt;.png) and off (kit_&lt;view&gt;__old.png: LazyCells.KitOff + StreetKit off = the code-built look).
    /// Fixed Yüksek (kit radius 150 m), overcast day (night view at night), the world frozen (Game.TestFreeze), the
    /// camera placed by hand (CameraRig off) except the cab view. Views are picked near the start: a shop front, a
    /// balcony floor, a roof, a building corner, the bus stop, a street lamp, a traffic light, pedestrians, the street
    /// from above and from the cab, the street at night.
    /// </summary>
    public partial class AutoShot
    {
        IEnumerator KitShots(Game game)
        {
            var oc = game.osmCity; var rig = game.rig; var cam = rig.GetComponent<Camera>();
            if (!game.Started) game.StartGame();
            QualityMenu.SetMode(1); yield return Wait(.5f);
            var atm = game.atmosphere;
            atm.SetTime(Atmosphere.TimeOfDay.Day, true); atm.SetWeather(Atmosphere.Weather.Overcast, true);
            var start = new Vector2(game.bus.X, game.bus.Z);
            Log($"kit: building parts placed={oc.KitParts} triangles={oc.KitTris} buildings={oc.KitBuildings} entrances={oc.Entrances} closed shutters={oc.Kepenks} " +
                $"windows={oc.Windows} balconies={oc.BalconyCount} signs={CityBuilder.ShopSigns.Count}; street kit parts={StreetKit.Placed} lamps={oc.Lamps}");

            // pick the views near the start
            int bestSign = -1; float bd = 1e9f;
            for (int i = 0; i < CityBuilder.ShopSigns.Count; i++)
            {
                var s = CityBuilder.ShopSigns[i]; float d = (new Vector2(s.pos.x, s.pos.z) - start).magnitude;
                if (d < bd && FacadeLife.SignName(i) != null) { bd = d; bestSign = i; }
            }
            int bestBal = -1; bd = 1e9f;
            for (int i = 0; i < CityBuilder.Balconies.Count; i++)
            {
                var b = CityBuilder.Balconies[i]; if (b.pos.y < 9 || b.pos.y > 13 || b.solid) continue;
                float d = (new Vector2(b.pos.x, b.pos.z) - start).magnitude; if (d < bd) { bd = d; bestBal = i; }
            }
            int bestRoof = -1; bd = 1e9f;
            for (int i = 0; i < oc.BuildingPolys.Count; i++)
            {
                float h = oc.BuildingHeights[i]; if (h < 12 || h > 26) continue;
                var c = PolyCentre(oc.BuildingPolys[i]); float d = (c - start).magnitude; if (d < bd && d > 25) { bd = d; bestRoof = i; }
            }

            var views = new System.Collections.Generic.List<(string name, Vector3 pos, Vector3 look, bool night, bool cab)>();
            if (bestSign >= 0)
            {
                var s = CityBuilder.ShopSigns[bestSign]; var n = s.rot * Vector3.forward;
                views.Add(("shop", s.pos + n * 7.5f + Vector3.down * 1.6f + s.rot * Vector3.right * 2.5f, s.pos + Vector3.down * 1.4f, false, false));
            }
            if (bestBal >= 0)
            {
                var b = CityBuilder.Balconies[bestBal]; var n = b.rot * Vector3.forward;
                views.Add(("balcony", b.pos + n * 10f + Vector3.up * 1.5f + b.rot * Vector3.right * 4f, b.pos + Vector3.up * .8f, false, false));
            }
            if (bestRoof >= 0)
            {
                var poly = oc.BuildingPolys[bestRoof]; var c = PolyCentre(poly); float top = oc.BuildingHeights[bestRoof];
                var away = (c - start).normalized;
                views.Add(("roof", new Vector3(c.x - away.x * 22, top + 12, c.y - away.y * 22), new Vector3(c.x, top + 1, c.y), false, false));
                // the corner of that building nearest the start, seen along its bisector
                int vi = 0; float vd = 1e9f;
                for (int i = 0; i < poly.Length; i++) { float d = (poly[i] - start).magnitude; if (d < vd) { vd = d; vi = i; } }
                Vector2 v0 = poly[vi], vp = poly[(vi - 1 + poly.Length) % poly.Length], vn = poly[(vi + 1) % poly.Length];
                var bis = (RoadNet.Right((v0 - vp).normalized) + RoadNet.Right((vn - v0).normalized)).normalized;
                views.Add(("corner", new Vector3(v0.x + bis.x * 26, 6f, v0.y + bis.y * 26), new Vector3(v0.x, top * .4f, v0.y), false, false));
            }
            var st = game.mission.Stops.Count > 0 ? game.mission.Target : null;
            if (st != null)
            {
                var T = new Vector3(st.fz, 0, -st.fx); var F = new Vector3(st.fx, 0, st.fz); var o = new Vector3(st.sx, .2f, st.sz);
                views.Add(("stop", o + F * 6.5f - T * 3.5f + Vector3.up * 1.6f, o + T * 1.4f + Vector3.up * 1.2f - F * .4f, false, false));
            }
            Vector3 lamp = Vector3.zero; bd = 1e9f;
            foreach (var l in CityBuilder.StreetLamps) { float d = (new Vector2(l.x, l.z) - start).magnitude; if (d < bd && d > 12) { bd = d; lamp = l; } }
            if (bd < 1e8f)
            {
                var toStart = new Vector3(start.x - lamp.x, 0, start.y - lamp.z).normalized;
                views.Add(("lamp", ClearView(lamp + Vector3.down * 2.5f, 7f, 2.2f, toStart), lamp + Vector3.down * 2.2f, false, false));
            }
            Transform tl = null; bd = 1e9f;
            foreach (var t in game.traffic.GetComponentsInChildren<Transform>())
                if (t.name == "TrafikIsigi") { float d = (new Vector2(t.position.x, t.position.z) - start).magnitude; if (d < bd) { bd = d; tl = t; } }
            if (tl != null) views.Add(("traffic_light", ClearView(tl.position + Vector3.up * 3f, 5.5f, 2.4f, tl.forward + tl.right * .3f), tl.position + Vector3.up * 3f, false, false));
            Person ped = null; bd = 1e9f;
            foreach (var p in Person.All)
            {
                if (p == null || !p.gameObject.activeInHierarchy || p.transform.IsChildOf(game.bus.transform)) continue;
                float d = (new Vector2(p.transform.position.x, p.transform.position.z) - start).magnitude; if (d < bd && d > 6) { bd = d; ped = p; }
            }
            // people: a line-up on the open ground beside the start (half walking in place, half standing)
            var fwd0 = new Vector3(Mathf.Sin(game.bus.H), 0, Mathf.Cos(game.bus.H)); var right0 = new Vector3(fwd0.z, 0, -fwd0.x);
            var lineAt = new Vector3(start.x, 0, start.y) + right0 * 9f + fwd0 * 6f;
            views.Add(("people", lineAt - fwd0 * 5.5f + Vector3.up * 1.6f, lineAt + Vector3.up * .9f, false, false));
            var fwd = new Vector3(Mathf.Sin(game.bus.H), 0, Mathf.Cos(game.bus.H));
            var sp3 = new Vector3(start.x, 0, start.y);
            views.Add(("street", sp3 - fwd * 9f + Vector3.up * 3.2f, sp3 + fwd * 30f + Vector3.up * 4f, false, false));
            views.Add(("birdseye", sp3 - fwd * 70f + Vector3.up * 55f, sp3 + fwd * 20f, false, false));
            views.Add(("night", sp3 - fwd * 9f + Vector3.up * 3.2f, sp3 + fwd * 30f + Vector3.up * 4f, true, false));
            // a main road at night, looking along it (the widest major street, as PerfBench's "boulevard")
            RoadNet.Edge wide = null;
            foreach (var e in RoadNet.Current.Edges) if (e.len > 80 && e.Major && (wide == null || e.width > wide.width + .01f || (Mathf.Abs(e.width - wide.width) < .01f && e.len > wide.len))) wide = e;
            if (wide != null)
            {
                var p0 = RoadNet.PointAt(wide, wide.len * .2f, out var wt); var p1 = RoadNet.PointAt(wide, wide.len * .9f, out _);
                var side = RoadNet.Right(wt) * (wide.width / 2 - 2f);
                views.Add(("night_avenue", new Vector3(p0.x + side.x, 4.5f, p0.y + side.y), new Vector3(p1.x, 8f, p1.y), true, false));
            }
            views.Add(("cab", Vector3.zero, Vector3.zero, false, true));

            Game.TestFreeze = true;
            foreach (var v in views)
            {
                atm.SetTime(v.night ? Atmosphere.TimeOfDay.Night : Atmosphere.TimeOfDay.Day, true);
                if (v.cab) { Game.TestFreeze = false; rig.enabled = true; rig.mode = CameraRig.Interior; rig.SetOrbit(0, .58f, 1); }
                else { rig.enabled = false; cam.transform.SetPositionAndRotation(v.pos, Quaternion.LookRotation(v.look - v.pos)); }
                System.Collections.Generic.List<Person> lineup = null;
                if (v.name == "people")
                {
                    lineup = new System.Collections.Generic.List<Person>();
                    var f = (v.look - v.pos); f.y = 0; f.Normalize(); var rr = new Vector3(f.z, 0, -f.x);
                    for (int k = 0; k < 8; k++)
                    {
                        var p = Person.Create(game.transform);
                        var at = v.look - Vector3.up * .9f + rr * ((k - 3.5f) * .9f) + f * ((k % 2) * .9f);
                        p.transform.SetPositionAndRotation(new Vector3(at.x, City.GroundY(at.x, at.z), at.z), Quaternion.LookRotation(-f) * Quaternion.Euler(0, (k - 3.5f) * 10f, 0));
                        p.phase = k * .8f; lineup.Add(p);
                    }
                }
                for (int pass = 0; pass < 2; pass++)
                {
                    bool old = pass == 1;
                    LazyCells.KitOff = old; StreetKit.TestOff(old); Person.ModelsOff = old;
                    float tw = Time.realtimeSinceStartup;
                    while (Time.realtimeSinceStartup - tw < 2.5f)   // LazyCells swaps near ↔ far within its frame budget
                    {
                        if (lineup != null) for (int k = 0; k < lineup.Count; k++) { if (k % 2 == 0) lineup[k].Animate(.016f, 7f); else lineup[k].StandStill(); }
                        yield return null;
                    }
                    yield return Shot(game, "kit_" + v.name + (old ? "__old" : ""));
                    var lz = LazyCells.Instance;
                    if (lz != null) Log($"kit view {v.name}{(old ? " (old)" : "")}: near cells={lz.NearCells} live={lz.LiveCells} swaps={lz.Swaps} meshes={lz.LiveMeshes} people models={Person.ModelsShown} worst frame={lz.MaxMs:F1} ms busy frames={lz.BusyFrames} ({lz.BusyMs:F0} ms)");
                    lz?.ResetStats();
                }
                LazyCells.KitOff = false; StreetKit.TestOff(false); Person.ModelsOff = false;
                if (lineup != null) foreach (var p in lineup) Destroy(p.gameObject);
            }
            rig.enabled = true; Game.TestFreeze = false;
            atm.SetTime(Atmosphere.TimeOfDay.Day, true);
            Log("kit shots done");
        }

        /// <summary>A camera spot `dist` from `target` at height `h` with a clear line of sight (no collider in between),
        /// trying 16 directions starting from `pref`.</summary>
        static Vector3 ClearView(Vector3 target, float dist, float h, Vector3 pref)
        {
            pref.y = 0; if (pref.sqrMagnitude < 1e-4f) pref = Vector3.forward; pref.Normalize();
            for (int k = 0; k < 16; k++)
            {
                float a = (k % 2 == 0 ? 1 : -1) * ((k + 1) / 2) * 22.5f;
                var d = Quaternion.Euler(0, a, 0) * pref;
                var c = target + d * dist; c.y = h;
                if (!Physics.Linecast(c, target + (c - target).normalized * .6f) && !Physics.CheckSphere(c, .5f)) return c;
            }
            var c0 = target + pref * dist; c0.y = h; return c0;
        }

        static Vector2 PolyCentre(Vector2[] p) { var c = Vector2.zero; foreach (var q in p) c += q; return c / p.Length; }
    }
}
