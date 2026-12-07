using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// -sdExtrasShots (real map, then quit): the mosques, playgrounds, pitches and front-garden walls (World/OsmExtras.cs)
    /// seen from the street and from above. Fixed Yüksek, overcast day (and night for the mosques); the camera placed by
    /// hand (CameraRig off), the dolmuş parked on the nearest street so traffic and people come along; every view waits
    /// until LazyCells has built the cells around it. Files: extra_cami_&lt;n&gt;_{gunduz,ust,gece}, extra_park_&lt;n&gt;_{goz,ust},
    /// extra_saha_&lt;kind&gt;, extra_bahce_&lt;case&gt;_{sokak,ust}. -sdExtrasOnly cami|park|saha|bahce limits the set.
    /// </summary>
    public partial class AutoShot
    {
        IEnumerator ExtrasShots(Game game)
        {
            var oc = game.osmCity; var rig = game.rig; var cam = rig.GetComponent<Camera>();
            if (!game.Started) game.StartGame();
            game.PedestrianHitEnabled = false;
            QualityMenu.SetMode(1); yield return Wait(.5f);
            var atm = game.atmosphere;
            atm.SetTime(Atmosphere.TimeOfDay.Day, true); atm.SetWeather(Atmosphere.Weather.Overcast, true);
            string only = Arg("-sdExtrasOnly");
            bool Want(string k) => only == null || only.Contains(k);
            Log($"extras: mosques={oc.MosqueInfo.Count} parts={oc.MosqueParts} tris={oc.MosqueTris} missing={oc.MosqueMissing}; playgrounds={oc.Playgrounds} (made-up {oc.VirtualPlaygrounds}) items={oc.PlayItems} pitches={oc.Pitches} park lamps={oc.ParkLamps} fitness={oc.FitItems}; " +
                $"garden buildings={oc.GardenBuildings} bays={oc.WallBays} gates={oc.WallGates} car gates={oc.CarGates} returns={oc.WallReturns} hedges={oc.Hedges} beds={oc.Flowerbeds} colliders={oc.ExtraColliders}");

            var views = new List<(string name, Vector3 pos, Vector3 look, bool night, Vector2 near)>();
            // mosques: the portal from the street, the whole from above, the portal at night
            if (Want("cami"))
                for (int i = 0; i < oc.MosqueInfo.Count; i++)
                {
                    var mi = oc.MosqueInfo[i];
                    var f = mi.fwd; var right = new Vector3(f.z, 0, -f.x);
                    var c3 = new Vector3(mi.centre.x, 0, mi.centre.y);
                    var target = mi.door + f * 1.5f + Vector3.up * 5f;
                    Vector3 eye = Vector3.zero;
                    foreach (float dist in new[] { 32f, 24f, 18f, 44f })
                    {   // ClearView falls back to a blocked spot when none is clear: try nearer / farther
                        eye = ClearView(target, dist, 2.2f, f + right * .35f);
                        if (!Physics.CheckSphere(eye, .5f) && !Physics.Linecast(eye, target + (eye - target).normalized * .6f)) break;
                    }
                    views.Add(($"cami_{i + 1}_gunduz", eye, (target + c3 + Vector3.up * 9f) / 2, false, new Vector2(eye.x, eye.z)));
                    views.Add(($"cami_{i + 1}_ust", c3 + f * 42f + right * 22f + Vector3.up * 36f, c3 + Vector3.up * 8f, false, mi.centre));
                    views.Add(($"cami_{i + 1}_gece", eye, (target + c3 + Vector3.up * 9f) / 2, true, new Vector2(eye.x, eye.z)));
                    Log($"extras mosque {i + 1}: '{mi.name}' door {mi.door.x:F0},{mi.door.z:F0} faces {Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg:F0}°, centre {mi.centre.x:F0},{mi.centre.y:F0}, top {mi.top:F1} m");
                }
            foreach (var (name, part, clear) in oc.MosqueStreetClearance())
                Log($"extras mosque street clearance: '{name}' nearest part {part} {clear:F1} m from carriageway / sidewalk {(clear >= .3f ? "PASS" : "FAIL")}");
            // playgrounds (the real ones first: ParkInfo lists them before the pitches and the made-up ones) and pitches
            int real = oc.Playgrounds - oc.VirtualPlaygrounds, pg = 0, virt = 0;
            var pitchSeen = new HashSet<string>();
            for (int i = 0; i < oc.ParkInfo.Count; i++)
            {
                var (kind, c, u, hu, hv) = oc.ParkInfo[i];
                var v = new Vector2(-u.y, u.x);
                // look from the side nearest a street
                var e = RoadNet.Current.Nearest(c, out float s, out _);
                var rp = e != null ? RoadNet.PointAt(e, s, out _) : c - v * 20f;
                var away = (rp - c).sqrMagnitude > .01f ? (rp - c).normalized : -v;
                var c3 = new Vector3(c.x, 0, c.y); var a3 = new Vector3(away.x, 0, away.y);
                if (kind == "playground")
                {
                    bool isReal = i < real;
                    if (!Want("park") || (isReal ? pg >= 5 : virt >= 2)) continue;
                    if (isReal) pg++; else virt++;
                    string nm = isReal ? $"park_{pg}" : $"park_uydurma_{virt}";
                    float d = Mathf.Max(hu, hv) + 7f;
                    var eye = ClearView(c3 + Vector3.up * 1f, d, 2.3f, a3);
                    views.Add(($"{nm}_goz", eye, c3 + Vector3.up * .8f, false, c));
                    views.Add(($"{nm}_ust", c3 + a3 * (Mathf.Max(hu, hv) + 10f) + Vector3.up * 15f, c3, false, c));
                    Log($"extras {nm}: centre {c.x:F0},{c.y:F0} {hu * 2:F0}x{hv * 2:F0} m");
                }
                else
                {
                    if (!Want("saha") || pitchSeen.Contains(kind) && pitchSeen.Count >= 3) continue;
                    pitchSeen.Add(kind);
                    var eye = c3 + a3 * (hv + 9f) + Vector3.up * 5.5f;
                    views.Add(($"saha_{kind}_{i}", eye, c3, false, c));
                    views.Add(($"saha_{kind}_{i}_ust", c3 + a3 * (hv + 6f) + Vector3.up * 22f, c3, false, c));
                    Log($"extras pitch {kind} #{i}: centre {c.x:F0},{c.y:F0} {hu * 2:F0}x{hv * 2:F0} m");
                }
            }
            // front gardens: a narrow side street, a main road, a corner block, a wall next to a shop front, a mosque courtyard
            if (Want("bahce") && oc.GardenInfo.Count > 0)
            {
                var start = new Vector2(game.bus.X, game.bus.Z);
                int Pick(System.Func<int, bool> ok)
                {
                    int best = -1; float bd = float.MaxValue;
                    for (int i = 0; i < oc.GardenInfo.Count; i++)
                    {
                        var g = oc.GardenInfo[i]; if ((g.b - g.a).magnitude < 14f || !ok(i)) continue;
                        float d = (((g.a + g.b) / 2) - start).magnitude; if (d < bd) { bd = d; best = i; }
                    }
                    return best;
                }
                RoadNet.Edge EdgeOf(int i) { var g = oc.GardenInfo[i]; return RoadNet.Current.Nearest((g.a + g.b) / 2 + g.n * 4f, out _, out _); }
                var picks = new List<(string, int)>
                {
                    ("dar_sokak", Pick(i => { var e = EdgeOf(i); return e != null && !e.Major && e.width < 9f; })),
                    ("ana_yol", Pick(i => { var e = EdgeOf(i); return e != null && e.Major; })),
                    ("kose", Pick(i => { var g = oc.GardenInfo[i]; foreach (var h in oc.GardenInfo) if (h.bi == g.bi && Vector2.Angle(h.n, g.n) > 50f) return true; return false; })),
                    ("dukkan", Pick(i => { var g = oc.GardenInfo[i]; foreach (var sg in CityBuilder.ShopSigns) { var p = new Vector2(sg.pos.x, sg.pos.z); if ((p - g.a).magnitude < 9f || (p - g.b).magnitude < 9f) return true; } return false; })),
                    ("cami_avlusu", Pick(i => { var g = oc.GardenInfo[i]; if (g.type != 1) return false; foreach (var mi in oc.MosqueInfo) if ((mi.centre - (g.a + g.b) / 2).magnitude < 45f) return true; return false; })),
                };
                foreach (var (label, i) in picks)
                {
                    if (i < 0) { Log($"extras garden {label}: none"); continue; }
                    var g = oc.GardenInfo[i];
                    var mid = (g.a + g.b) / 2; var along = (g.b - g.a).normalized; var n = g.n;
                    var m3 = new Vector3(mid.x, 0, mid.y); var al3 = new Vector3(along.x, 0, along.y); var n3 = new Vector3(n.x, 0, n.y);
                    views.Add(($"bahce_{label}_sokak", m3 + n3 * 4.2f - al3 * 9f + Vector3.up * 1.7f, m3 + al3 * 3f + Vector3.up * .8f, false, mid + n * 6f));
                    views.Add(($"bahce_{label}_ust", m3 + n3 * 12f - al3 * 7f + Vector3.up * 9f, m3 - n3 * 2f, false, mid + n * 6f));
                    Log($"extras garden {label}: building {g.bi} type {"abcd"[g.type]} {(g.b - g.a).magnitude:F0} m at {mid.x:F0},{mid.y:F0}");
                }
            }

            rig.enabled = false; Game.TestFreeze = true;   // frozen: Game would tick the rig (and the chase camera) every frame
            foreach (var v in views)
            {
                atm.SetTime(v.night ? Atmosphere.TimeOfDay.Night : Atmosphere.TimeOfDay.Day, true);
                // the dolmuş on the nearest lane (traffic and walkers live in a bubble around it)
                var e = RoadNet.Current.Nearest(v.near, out float s, out _);
                if (e != null)
                {
                    var p = RoadNet.PointAt(e, Mathf.Clamp(s - 14f, 1f, e.len - 1f), out var t);
                    var lane = p + RoadNet.Right(t) * e.DriveLane;
                    if ((lane - new Vector2(game.bus.X, game.bus.Z)).sqrMagnitude > 400f) { game.bus.Teleport(lane.x, lane.y, Mathf.Atan2(t.x, t.y)); Inp.Auto = default; }
                }
                cam.transform.SetPositionAndRotation(v.pos, Quaternion.LookRotation(v.look - v.pos));
                yield return SettleCells(2.5f, 25f);
                yield return Shot(game, "extra_" + v.name);
            }
            rig.enabled = true; Game.TestFreeze = false;
            atm.SetTime(Atmosphere.TimeOfDay.Day, true);
            Log("extras shots done");
        }

        /// <summary>Waits until LazyCells has built / swapped every cell the camera now wants (at least `min` s, at most `max`).</summary>
        IEnumerator SettleCells(float min, float max)
        {
            var lz = LazyCells.Instance; float t0 = Time.realtimeSinceStartup; int quiet = 0;
            while (Time.realtimeSinceStartup - t0 < max)
            {
                int b0 = lz != null ? lz.BusyFrames : 0;
                yield return null;
                quiet = lz != null && lz.BusyFrames != b0 ? 0 : quiet + 1;
                if (Time.realtimeSinceStartup - t0 >= min && quiet > 20) break;
            }
        }
    }
}
