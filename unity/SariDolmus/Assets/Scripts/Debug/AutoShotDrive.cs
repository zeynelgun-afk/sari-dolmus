using System.Collections;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// -sdSteerTest (then quit): how much the van slides. On a flat pad far outside the map (no traffic, no walls,
    /// traffic and walkers paused), for dry / rain / snow and empty / full (14 riders): full steering held for 3 s at
    /// 30, 50 and 70 km/h (speed held with W like a player would; the e-JEST tops out at 70, it runs at 66),
    /// a 50 km/h lane change (0.6 s left, 0.6 s right, then hands off), and the handbrake (Space) pulled at 50 km/h
    /// for 1.5 s: wheel straight (dry, rain) and with full steering (dry).
    /// Lines `steer|…` / `lane|…` / `handbrake …|…`: peak body slip angle (between the body and its velocity), peak
    /// Slide (rear slip read-out: skid marks / sound), steady lateral acceleration v·ω, turning radius (path / heading
    /// change over 1–3 s), end speed, mu. Also dry 0–60 km/h, 60–0 m and the full-lock radius at ~3 m/s.
    /// Vehicle: -sdVehicle EJest. -sdSteerLegacy: the 0.8.1 steering range, ESC and handbrake (BusController.LegacySteer).
    /// </summary>
    public partial class AutoShot
    {
        IEnumerator SteerTest(Game game)
        {
            var bus = game.bus; var atm = game.atmosphere; var m = game.mission;
            if (!game.Started) game.StartGame();
            game.PedestrianHitEnabled = false; Game.TestSkip = 3;
            var pad = GameObject.CreatePrimitive(PrimitiveType.Cube); pad.name = "SteerPad";
            pad.transform.SetPositionAndRotation(new Vector3(20000, -.5f, 20000), Quaternion.identity);
            pad.transform.localScale = new Vector3(4000, 1, 4000);
            Vector2 at = new Vector2(19000, 18800);
            int aboard0 = m.Aboard;
            BusController.LegacySteer = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sdSteerLegacy") >= 0;
            if (float.TryParse(Arg("-sdGripUse"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var gu)) BusController.GripUse = gu;
            Log($"steer test: grip use {BusController.GripUse:F2}");
            Log($"steer test: {(BusController.LegacySteer ? "LEGACY 0.8.1 steering/ESC/handbrake, " : "")}{bus.Spec.Name} max steer {bus.Spec.MaxSteerDeg:F0}deg wheelbase {bus.Spec.WheelBase:F2} m");
            // dry straight-line references
            SetCond(atm, "dry"); bus.Teleport(at.x, at.y, 0); yield return Wait(.8f);
            float t0 = Time.time; Inp.Auto = default; Inp.Auto.up = true;
            while (bus.V * 3.6f < 60 && Time.time - t0 < 25) yield return null;
            float t60 = Time.time - t0;
            Inp.Auto = default; Inp.Auto.down = true; var p0 = bus.transform.position; float tb = Time.time;
            while (bus.V > .3f && Time.time - tb < 10) yield return null;
            Log($"steer ref: 0-60 km/h {t60:F1} s, 60-0 {(bus.transform.position - p0).magnitude:F1} m");
            Inp.Auto = default;
            at.x += 300; bus.Teleport(at.x, at.y, 0); yield return Wait(.6f);
            Inp.Auto.right = true; float tt = Time.time;
            while (Time.time - tt < 1.5f) { Inp.Auto.up = bus.V < 3f; yield return null; }
            float h0 = bus.H, path = 0; var last = bus.transform.position;
            while (Time.time - tt < 4.5f) { Inp.Auto.up = bus.V < 3f; yield return null; path += (bus.transform.position - last).magnitude; last = bus.transform.position; }
            float dh = Mathf.Abs(Mathf.DeltaAngle(h0 * Mathf.Rad2Deg, bus.H * Mathf.Rad2Deg) * Mathf.Deg2Rad);
            Log($"steer ref: full lock @ ~3 m/s radius {(dh > 1e-3f ? path / dh : 0):F1} m");
            Inp.Auto = default;

            foreach (int load in new[] { 0, 14 })
                foreach (var cond in new[] { "dry", "rain", "snow" })
                {
                    m.Aboard = load;
                    foreach (float kmh in new[] { 30f, 50f, 70f })
                    {
                        at.x += 300; if (at.x > 21500) { at.x = 18600; at.y += 400; }
                        yield return SteadyTurn(game, cond, load, Mathf.Min(kmh, bus.Spec.Electric ? 66f : kmh), at);
                    }
                    at.x += 300; if (at.x > 21500) { at.x = 18600; at.y += 400; }
                    yield return LaneChange(game, cond, load, at);
                }
            m.Aboard = 0;
            at.x += 300; if (at.x > 21500) { at.x = 18600; at.y += 400; }
            yield return SteadyTurn(game, "dry", 0, 50f, at, true, false);   // handbrake pulled at 50 km/h, wheel straight
            at.x += 300; if (at.x > 21500) { at.x = 18600; at.y += 400; }
            yield return SteadyTurn(game, "dry", 0, 50f, at, true, true);    // ... and with full steering
            at.x += 300; if (at.x > 21500) { at.x = 18600; at.y += 400; }
            yield return SteadyTurn(game, "rain", 0, 50f, at, true, false);
            m.Aboard = aboard0; Game.TestSkip = 0; SetCond(atm, "dry");
            Destroy(pad);
            Log("steer test done");
        }

        static void SetCond(Atmosphere atm, string cond)
        {
            if (atm == null) return;
            atm.SetWeather(cond == "rain" ? Atmosphere.Weather.Rain : cond == "snow" ? Atmosphere.Weather.Snow : Atmosphere.Weather.Overcast, true);
            atm.wetness = cond == "rain" ? 1 : 0; atm.snow = cond == "snow" ? 1 : 0;
        }

        /// <summary>Per frame: keep the road state fixed (Atmosphere drifts wetness / snow towards the weather).</summary>
        static void HoldCond(Atmosphere atm, string cond)
        {
            if (atm == null) return;
            atm.wetness = cond == "rain" ? 1 : 0; atm.snow = cond == "snow" ? 1 : 0;
        }

        /// <summary>Slip angle of the rear axle (deg): the angle between the body and the rear axle's velocity, i.e. how
        /// far the tail steps out. Body slip at the centre of mass also holds the geometric b/R part of any turn.</summary>
        static float RearSlip(BusController bus)
        {
            var v = new Vector3(bus.Vx, 0, bus.Vz); if (v.magnitude < 2f) return 0;
            var right = new Vector3(bus.Fwd.z, 0, -bus.Fwd.x);
            var vr = v + right * (bus.YawRate * (bus.Spec.RearZ - .1f));   // ω × r, r = rear axle from the centre of mass
            return Vector3.SignedAngle(bus.Fwd, vr, Vector3.up);
        }

        static float BodySlip(BusController bus)
        {
            var v = new Vector3(bus.Vx, 0, bus.Vz); if (v.magnitude < 2f) return 0;
            return Vector3.SignedAngle(bus.Fwd, v, Vector3.up);
        }

        IEnumerator AccelTo(BusController bus, float v, Atmosphere atm, string cond)
        {
            bus.TestLaunch(v);   // straight to speed (driving up to 70 km/h took the J10 ~15 s a run), then settle
            float t1 = Time.time;
            while (Time.time - t1 < .8f) { HoldCond(atm, cond); Inp.Auto.up = bus.V < v; yield return null; }
            float t0 = Time.time;
            while (bus.V < v - .3f && Time.time - t0 < 40) { HoldCond(atm, cond); Inp.Auto.up = true; yield return null; }
            Inp.Auto.up = false;
        }

        IEnumerator SteadyTurn(Game game, string cond, int load, float kmh, Vector2 at, bool handbrake = false, bool steer = true)
        {
            var bus = game.bus; var atm = game.atmosphere;
            SetCond(atm, cond); bus.Teleport(at.x, at.y, 0); Inp.Auto = default; yield return Wait(.6f);
            float tgt = kmh / 3.6f;
            yield return AccelTo(bus, tgt, atm, cond);
            Inp.Auto.right = steer; Inp.Auto.brake = handbrake; var pStart = bus.transform.position;
            float ts = Time.time, maxSlip = 0, slide = 0, aLatSum = 0, path = 0, h0 = 0, rearMax = 0; int n = 0; bool hSet = false;
            var last = bus.transform.position; float spin = 0, hPrev = bus.H;
            while (Time.time - ts < (handbrake ? 1.5f : 3f))
            {
                HoldCond(atm, cond);
                Inp.Auto.up = !handbrake && bus.V < tgt;
                yield return null;
                float t = Time.time - ts;
                maxSlip = Mathf.Max(maxSlip, Mathf.Abs(BodySlip(bus))); slide = Mathf.Max(slide, bus.Slide); rearMax = Mathf.Max(rearMax, Mathf.Abs(RearSlip(bus)));
                spin += Mathf.DeltaAngle(hPrev * Mathf.Rad2Deg, bus.H * Mathf.Rad2Deg); hPrev = bus.H;
                if (t >= 1f)
                {
                    if (!hSet) { hSet = true; h0 = spin; last = bus.transform.position; }
                    else path += (bus.transform.position - last).magnitude;
                    last = bus.transform.position;
                    aLatSum += Mathf.Abs(new Vector2(bus.Vx, bus.Vz).magnitude * bus.YawRate); n++;
                }
            }
            float dhR = Mathf.Abs(spin - h0) * Mathf.Deg2Rad, travelled = (bus.transform.position - pStart).magnitude;
            float vEnd = new Vector2(bus.Vx, bus.Vz).magnitude * 3.6f;
            Inp.Auto = default;
            // after the release: how long until it runs straight again
            float tr = Time.time, maxSlipAfter = 0, settle = -1;
            while (Time.time - tr < 3f)
            {
                HoldCond(atm, cond); yield return null;
                float s = Mathf.Abs(BodySlip(bus)); maxSlipAfter = Mathf.Max(maxSlipAfter, s);
                if (settle < 0 && Mathf.Abs(bus.YawRate) < .05f && s < 1f) settle = Time.time - tr;
            }
            Log($"{(handbrake ? (steer ? "handbrake+steer" : "handbrake straight") : "steer")}|{bus.Spec.Name}|load {load}|{cond}|{kmh:F0} km/h|slip max {maxSlip:F1}deg|rear slip max {rearMax:F1}deg|Slide {slide:F2}|aLat {(n > 0 ? aLatSum / n : 0):F1} m/s2|radius {(dhR > 1e-3f ? path / dhR : 0):F0} m|turned {spin:F0}deg in {(handbrake ? 1.5f : 3f):F1} s|v end {vEnd:F0} km/h|{travelled:F1} m|mu {bus.Mu:F2}|after release: slip max {maxSlipAfter:F1}deg straight in {(settle < 0 ? ">3" : settle.ToString("F2"))} s");
            Inp.Auto.down = true; float tb = Time.time;
            while (bus.V > .5f && Time.time - tb < 8) yield return null;
            Inp.Auto = default;
        }

        IEnumerator LaneChange(Game game, string cond, int load, Vector2 at)
        {
            var bus = game.bus; var atm = game.atmosphere;
            SetCond(atm, cond); bus.Teleport(at.x, at.y, 0); Inp.Auto = default; yield return Wait(.6f);
            float tgt = 50f / 3.6f;
            yield return AccelTo(bus, tgt, atm, cond);
            float h0 = bus.H; var p0 = new Vector2(bus.X, bus.Z); var f0 = new Vector2(Mathf.Sin(h0), Mathf.Cos(h0)); var r0 = new Vector2(f0.y, -f0.x);
            float ts = Time.time, maxSlip = 0, maxYaw = 0, settle = -1, slide = 0, rearMax = 0;
            while (Time.time - ts < 5.2f)
            {
                HoldCond(atm, cond);
                float t = Time.time - ts;
                Inp.Auto.left = t < .6f; Inp.Auto.right = t >= .6f && t < 1.2f;
                Inp.Auto.up = bus.V < tgt;
                yield return null;
                float s = Mathf.Abs(BodySlip(bus)); maxSlip = Mathf.Max(maxSlip, s); slide = Mathf.Max(slide, bus.Slide); rearMax = Mathf.Max(rearMax, Mathf.Abs(RearSlip(bus)));
                if (t > 1.2f)
                {
                    maxYaw = Mathf.Max(maxYaw, Mathf.Abs(bus.YawRate));
                    bool calm = Mathf.Abs(bus.YawRate) < .05f && s < 1f;
                    if (calm && settle < 0) settle = t - 1.2f; else if (!calm) settle = -1;
                }
            }
            float dHead = Mathf.DeltaAngle(h0 * Mathf.Rad2Deg, bus.H * Mathf.Rad2Deg);
            float lat = Vector2.Dot(new Vector2(bus.X, bus.Z) - p0, r0);
            Log($"lane|{bus.Spec.Name}|load {load}|{cond}|50 km/h|slip max {maxSlip:F1}deg|rear slip max {rearMax:F1}deg|Slide {slide:F2}|after release: yaw max {maxYaw:F2} rad/s, straight in {(settle < 0 ? ">4" : settle.ToString("F2"))} s|heading off {dHead:F1}deg|sideways {lat:F1} m|mu {bus.Mu:F2}");
            Inp.Auto = default; Inp.Auto.down = true; float tb = Time.time;
            while (bus.V > .5f && Time.time - tb < 8) yield return null;
            Inp.Auto = default;
        }
    }
}
