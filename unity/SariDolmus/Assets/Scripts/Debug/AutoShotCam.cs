using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// AutoShot for the camera and snow fixes of 2026-12-30 (-sdCamShots &lt;dir&gt; [-sdMap Huzurevleri] [-sdTouch]):
    /// the start screen's swing (nothing in front of the van, nothing right at the lens) where the game opens and at
    /// spots all over the map, the chase camera's resting place behind the van along every street with the lens
    /// clearing off and on, one slow pass under the worst lamp (no camera move expected), the glide while standing, and snow flakes from near and far. "cam:" lines.
    /// </summary>
    public partial class AutoShot
    {
        IEnumerator CamShots(Game game)
        {
            var rig = game.rig; var bus = game.bus; var atm = game.atmosphere;
            game.PedestrianHitEnabled = false;
            atm.SetWeather(Atmosphere.Weather.Overcast, true); atm.snow = 0; atm.wetness = 0;
            // ---------- start screen, as the game opened ----------
            yield return RealWait(1f);
            Log($"cam: start screen yaw={rig.IntroYaw:F2} swing={rig.IntroSwing:F2} free={rig.IntroClear:F2} covered={rig.IntroCovered:F2} bother={rig.IntroNear:F2}; ring: {rig.IntroRing} (expect swing 0.52, covered 0.00, bother < 0.15)");
            foreach (var (u, name) in new[] { (-1f, "cam_01_start_left"), (0f, "cam_02_start_mid"), (1f, "cam_03_start_right") })
            {
                rig.TestIntroPhase(u); yield return RealWait(.8f);
                Log($"cam: {name}: trees hidden for the camera={atm.CameraHiddenTrees}");
                yield return Shot(game, name);
                if (u == 0f) { Log("cam: hold start"); yield return RealWait(3f); }
            }
            // ---------- the same swing everywhere ----------
            var spots = CamSpots(24f);
            float x0 = bus.X, z0 = bus.Z, h0 = bus.H;
            int covered = 0, close = 0, narrow = 0, blocked = 0, behind = 0; float worstClose = 0;
            for (int i = 0; i < spots.Count; i++)
            {
                bus.Teleport(spots[i].x, spots[i].y, spots[i].z);
                rig.BeginIntro(-2.3f);
                if (rig.IntroCovered > 0) covered++;
                if (rig.IntroNear > .15f) close++;
                if (Mathf.Abs(Mathf.DeltaAngle(-2.3f * Mathf.Rad2Deg, rig.IntroYaw * Mathf.Rad2Deg)) > 90f) behind++;
                if (rig.IntroSwing < .5f) narrow++;
                if (rig.IntroClear < .85f) blocked++;
                worstClose = Mathf.Max(worstClose, rig.IntroNear);
                if (i % 40 == 39) yield return null;
            }
            Log($"cam: start swing at {spots.Count} spots: something in front of the van at {covered}, mean bother over 0.15 at {close} (worst {worstClose:F2}), narrower swing at {narrow}, camera pulled in at {blocked}, more than 90° from the asked side at {behind} (expect 0, few…)");
            bus.Teleport(x0, z0, h0); rig.BeginIntro(-2.3f);
            yield return RealWait(.5f);
            atm.SetWeather(Atmosphere.Weather.Overcast, true); atm.snow = 0; atm.wetness = 0;

            // ---------- chase camera at rest, every 3 m of every street ----------
            game.StartGame(); yield return Wait(2.5f);
            rig.mode = CameraRig.Chase; rig.SetOrbit(0, .58f, 1f);
            spots = CamSpots(3f);
            int nOff = 0, nOn = 0, out_ = 0, round = 0; float minOff = 0, minOn = 0, maxPull = 0, sumOff = 0, sumOn = 0;
            var worst = new List<(float d, Vector3 spot)>();
            for (int i = 0; i < spots.Count; i++)
            {
                bus.Teleport(spots[i].x, spots[i].y, spots[i].z);
                float dOff = rig.TestLens(false, out var atOff), dOn = rig.TestLens(true, out var atOn);
                if (dOff >= CameraRig.LensBother) { nOff++; worst.Add((-dOff, spots[i])); }
                if (dOn >= CameraRig.LensBother) nOn++;
                sumOff += dOff; sumOn += dOn;
                if (rig.TestFix.Contains("out")) out_++; else if (rig.TestFix.Contains("round")) round++;
                minOff = Mathf.Max(minOff, dOff); minOn = Mathf.Max(minOn, dOn);
                maxPull = Mathf.Max(maxPull, (atOn - atOff).magnitude);
                if (i % 300 == 299) yield return null;
            }
            Log($"cam: chase at rest, {spots.Count} spots, {CamObstacles.Segments.Count} poles and arms: bothered ({CameraRig.LensBother:F1} or more) at {nOff} spots without the clearing (worst {minOff:F2}, mean {sumOff / spots.Count:F3}), at {nOn} with it (worst {minOn:F2}, mean {sumOn / spots.Count:F3}); stepped aside at {round} spots, back at {out_}, {maxPull:F1} m at most (expect many, few)");
            worst.Sort((a, b) => a.d.CompareTo(b.d));
            var shown = new List<Vector3>();
            foreach (var (d, sp) in worst)
            {
                bool far = true; foreach (var q in shown) if ((new Vector2(q.x, q.y) - new Vector2(sp.x, sp.y)).magnitude < 40f) far = false;
                if (!far) continue;
                shown.Add(sp); if (shown.Count == 3) break;
            }
            HideTraffic(new Vector2(bus.X, bus.Z), 5000f, true);
            for (int i = 0; i < shown.Count; i++)
            {
                var sp = shown[i];
                bus.Teleport(sp.x, sp.y, sp.z);
                foreach (var on in new[] { false, true })
                {
                    CameraRig.LensClearing = on; rig.SetOrbit(0, .58f, 1f); rig.TestSnap(); yield return Wait(1.6f);
                    Log($"cam: lamp spot {i} ({sp.x:F0}, {sp.y:F0}) clearing={on}: camera {(rig.transform.position - bus.transform.position).magnitude:F1} m from the van, {rig.transform.position.y:F1} m up, {rig.LensFix}");
                    yield return Shot(game, $"cam_1{i}_lamp_{(on ? "b_cleared" : "a_before")}");
                    if (i == 0) { Log($"cam: hold lamp {(on ? "on" : "off")}"); yield return RealWait(3f); }
                }
            }
            // one slow pass (9 km/h) through the worst spot: how fast the camera moves against the van, off and on
            if (shown.Count > 0)
            {
                var sp = shown[0]; float fx = Mathf.Sin(sp.z), fz = Mathf.Cos(sp.z);
                foreach (var on in new[] { false, true })
                {
                    CameraRig.LensClearing = on;
                    bus.Teleport(sp.x - fx * 14f, sp.y - fz * 14f, sp.z); rig.SetOrbit(0, .58f, 1f); rig.TestSnap(); yield return Wait(1.5f);
                    var last = rig.transform.position - bus.transform.position; float top = 0, t0 = Time.time, seen = 0; int moves = 0; string fix = rig.LensFix;
                    while (Time.time - t0 < 12.5f)
                    {
                        bus.TestLaunch(2.5f); yield return null;
                        var rel = rig.transform.position - bus.transform.position;
                        if (Time.time - t0 > 1.5f && Time.deltaTime > 1e-4f) top = Mathf.Max(top, (rel - last).magnitude / Time.deltaTime);   // after the camera has caught up with the launch
                        last = rel; seen = Mathf.Max(seen, rig.LensBothered);
                        if (rig.LensFix != fix) { fix = rig.LensFix; moves++; }
                    }
                    Log($"cam: slow pass under the lamp (9 km/h, 11 s), clearing={on}: camera moved against the van at {top:F1} m/s at most, changed its spot {moves} times (expect 0: it only clears the lens while the van stands)");
                }
                // standing there: the camera glides to the clear spot, it does not jump
                {
                    bus.Teleport(sp.x, sp.y, sp.z); CameraRig.LensClearing = false; rig.SetOrbit(0, .58f, 1f); rig.TestSnap(); yield return Wait(1.2f);
                    CameraRig.LensClearing = true;
                    var last = rig.transform.position - bus.transform.position; float top = 0, t0 = Time.time, done = -1;
                    while (Time.time - t0 < 4f)
                    {
                        yield return null;
                        var rel = rig.transform.position - bus.transform.position;
                        float v = Time.deltaTime > 1e-4f ? (rel - last).magnitude / Time.deltaTime : 0;
                        top = Mathf.Max(top, v); last = rel;
                        if (v > .05f) done = Time.time - t0;
                    }
                    Log($"cam: standing under the lamp, clearing switched on: {rig.LensFix}, camera glided at {top:F1} m/s at most, at rest after {done:F1} s");
                }
            }
            CameraRig.LensClearing = true;
            HideTraffic(new Vector2(bus.X, bus.Z), 5000f, false);

            // ---------- snow ----------
            bus.Teleport(x0, z0, h0);
            atm.SetWeather(Atmosphere.Weather.Snow, true); atm.snow = .9f;
            rig.SetOrbit(0, .58f, 1f); rig.TestSnap(); yield return Wait(4f);
            yield return Shot(game, "cam_30_snow_chase");
            Log("cam: hold snow"); yield return RealWait(3f);
            rig.SetOrbit(.9f, .22f, .6f); yield return Wait(1.5f);
            yield return Shot(game, "cam_31_snow_low");
            atm.SetTime(Atmosphere.TimeOfDay.Night, true); yield return Wait(1.5f);
            yield return Shot(game, "cam_32_snow_night");
            Log("cam: hold snow night"); yield return RealWait(3f);
            rig.mode = CameraRig.Interior; rig.SetOrbit(0, .58f, 1f); yield return Wait(1.5f);
            yield return Shot(game, "cam_33_snow_cab");
        }

        /// <summary>Places a parked van could stand: the driving lane of every street, both ways, every `step` metres (x, z, heading).</summary>
        static List<Vector3> CamSpots(float step)
        {
            var list = new List<Vector3>();
            var net = RoadNet.Current;
            if (net == null)
            {   // the made-up city: its five north-south and five east-west streets, right-hand lane
                for (int i = 0; i <= City.N; i++)
                    for (float s = City.H0 + 12; s < -City.H0 - 12; s += step)
                    {
                        list.Add(new Vector3(City.RoadC(i) + 3.4f, s, 0)); list.Add(new Vector3(City.RoadC(i) - 3.4f, s, Mathf.PI));
                        list.Add(new Vector3(s, City.RoadC(i) - 3.4f, Mathf.PI / 2)); list.Add(new Vector3(s, City.RoadC(i) + 3.4f, -Mathf.PI / 2));
                    }
                return list;
            }
            foreach (var e in net.Edges)
            {
                if (e.len < 30f) continue;
                for (float s = 12f; s < e.len - 12f; s += step)
                {
                    var p = RoadNet.PointAt(e, s, out var t); var r = RoadNet.Right(t);
                    if (OsmCity.Current != null && !OsmCity.Current.Map.InPlay(p, -20f)) continue;
                    var a = p + r * e.DriveLane; list.Add(new Vector3(a.x, a.y, Mathf.Atan2(t.x, t.y)));
                    if (e.oneway) continue;
                    var b = p - r * e.DriveLane; list.Add(new Vector3(b.x, b.y, Mathf.Atan2(-t.x, -t.y)));
                }
            }
            return list;
        }
    }
}
