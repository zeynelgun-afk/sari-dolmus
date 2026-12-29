using System.Collections.Generic;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Faz 5 camera. Modes (C cycles): chase, top, driver's seat, rear passenger seat.
    /// - chase: under-damped spring (lags on acceleration, overshoots slightly on braking), look-ahead along the
    ///   velocity, FOV widens with speed, avoids buildings (incl. balconies) and, near the lens,
    ///   street-lamp and signal poles/arms (CamObstacles); tree crowns in the way are hidden (Atmosphere.ClearCrowns)
    /// - start screen: a slow swing around the van on its clearest side (BeginIntro / EndIntro)
    /// - trauma shake from impacts (BusController.LastImpact), Perlin based
    /// - interior: rides the rigidbody; the head leans against lateral/longitudinal g with a lagged spring
    /// Free look: mouse drag, wheel zoom (Q / E are the indicators), R resets.
    /// </summary>
    public class CameraRig : MonoBehaviour
    {
        public BusController bus;
        public int mode;
        float yaw, el = .58f, zoom = 1, idle = 9;
        Vector3 pos, vel, look, lookVel;
        Vector3 head, headVel;
        float trauma, lastV;
        Camera cam;

        public const int Chase = 0, Top = 1, Interior = 2, Passenger = 3, Modes = 4;
        public bool InsideBus => mode == Interior || mode == Passenger;

        public void Init(BusController b)
        {
            bus = b; cam = GetComponent<Camera>();
            cam.fieldOfView = 55; cam.nearClipPlane = .1f; cam.farClipPlane = 600;
            pos = new Vector3(b.X, 8, b.Z - 12); look = new Vector3(b.X, 1.2f, b.Z);
        }

        /// <summary>
        /// Start screen: a slow orbit around the parked van (chase mode, low and close). EndIntro glides back to the
        /// normal chase position behind the van over ~1.5 s.
        /// </summary>
        public bool Intro;
        bool returning, snapped;
        public void BeginIntro(float yawRad)
        {
            Intro = true; returning = false; mode = Chase; el = .3f; zoom = Phone.On ? .9f : .8f; snapped = false; introT = 0;
            // the orbit swings around the clearest side: a wall or a pole pulled the camera onto the van's roof
            // (first try, 2026-12-07: the start street's kerb side). Score each of 24 directions by how much of the
            // camera distance stays free, preferring the asked-for three-quarter front view.
            float best = -1; introCentre = yawRad;
            float k = 13.1f * zoom * bus.Spec.CamScale, ce = Mathf.Cos(el), se = Mathf.Sin(el);
            var from = new Vector3(bus.X, AvoidFromY, bus.Z);
            for (int i = 0; i < 24; i++)
            {
                float y = yawRad + i * Mathf.PI * 2 / 24, a = bus.H + y;
                float free = 0;
                for (int j = -2; j <= 2; j++)   // the whole swing (±0.5 rad) must be clear
                {
                    float aj = a + j * .25f;
                    var want = new Vector3(bus.X - Mathf.Sin(aj) * k * ce, bus.Spec.CamLookY + k * se, bus.Z - Mathf.Cos(aj) * k * ce);
                    free += (AvoidObstacles(from, want) - from).magnitude / (want - from).magnitude / 5f;
                }
                // a tree trunk between the lens and the van's nose or tail (crowns are hidden, trunks would be too)
                float trunks = 0;
                for (int j = -2; j <= 2; j += 2)
                {
                    float aj = a + j * .25f;
                    var cam = new Vector3(bus.X - Mathf.Sin(aj) * k * ce, 0, bus.Z - Mathf.Cos(aj) * k * ce);
                    foreach (var end in new[] { new Vector3(bus.X + Mathf.Sin(bus.H) * 2.5f, 0, bus.Z + Mathf.Cos(bus.H) * 2.5f), new Vector3(bus.X - Mathf.Sin(bus.H) * 2.5f, 0, bus.Z - Mathf.Cos(bus.H) * 2.5f) })
                        foreach (var t in CityBuilder.TreeCanopies)
                            if (CamObstacles.SqrDistance(new Vector3(t.x, 0, t.y), cam, end) < 1f) trunks += .15f;
                }
                float score = free - trunks + .08f * Mathf.Cos(y - yawRad);
                if (score > best) { best = score; introCentre = y; }
            }
            yaw = introCentre;
            IntroClear = best;
        }
        float introCentre, introT, introDrop;
        /// <summary>Tests: how much of the start orbit's camera distance is free (1 = nothing in the way).</summary>
        public float IntroClear;
        public void EndIntro() { if (!Intro) return; Intro = false; returning = true; yaw = Mathf.DeltaAngle(0, yaw * Mathf.Rad2Deg) * Mathf.Deg2Rad; }
        /// <summary>Tests: the orbit angle of the start screen.</summary>
        public float IntroYaw => yaw;

        /// <summary>Set the free-orbit state directly (tests / scripted shots). Suppresses auto-recentre for a while.</summary>
        public void SetOrbit(float yawRad, float elevation, float zoomK) { yaw = yawRad; el = elevation; zoom = zoomK; idle = -30; returning = false; }

        public void Tick(float dt, bool inputOn)
        {
            if (dt <= 0) return;
            if (inputOn)
            {
                if (Inp.CamModeDown) { mode = (mode + 1) % (bus.Spec.Bike ? Passenger : Modes); yaw = 0; el = .58f; }   // the scooter has no passenger seat view
                if (Inp.ResetCamDown) { yaw = 0; el = .58f; zoom = 1; }
                if (Inp.CamL) yaw -= 1.9f * dt;
                if (Inp.CamR) yaw += 1.9f * dt;
                if (Inp.CamL || Inp.CamR) idle = 0;
                bool drag = Inp.MouseHeld;
                if (drag)
                {
                    var d = Inp.MouseDelta;
                    yaw += d.x * .006f;
                    el = Mathf.Clamp(el - d.y * .004f, .06f, 1.35f);
                    if (d.sqrMagnitude > 0) idle = 0;
                }
                float sc = Inp.Scroll;
                if (Mathf.Abs(sc) > .01f) { zoom = Mathf.Clamp(zoom * Mathf.Exp(-sc * .12f), .45f, 2.3f); idle = 0; }
                idle += dt;
                if (!drag && idle > 1.5f && Mathf.Abs(bus.V) > 3)
                {
                    yaw -= yaw * Mathf.Min(1, dt * 1.2f);
                    el += (.58f - el) * Mathf.Min(1, dt * 1.2f);
                }
            }

            if (Intro) { introT += dt; yaw = introCentre + .5f * Mathf.Sin(introT * .11f); }   // start screen: slow swing around the van
            else if (returning)
            {
                if (Inp.MouseHeld) returning = false;
                else
                {
                    float k = Mathf.Min(1, dt * 2.2f);
                    yaw -= yaw * k; el += (.58f - el) * k; zoom += (1f - zoom) * k;
                    if (Mathf.Abs(yaw) < .01f && Mathf.Abs(el - .58f) < .01f && Mathf.Abs(zoom - 1f) < .01f) { yaw = 0; el = .58f; zoom = 1; returning = false; }
                }
            }

            // trauma: impacts + harsh deceleration
            if (bus.LastImpact > 0) { trauma = Mathf.Min(1, trauma + bus.LastImpact / 14f); bus.LastImpact = 0; }
            float accel = (bus.V - lastV) / dt; lastV = bus.V;
            trauma = Mathf.Max(0, trauma - dt * 1.4f);

            float fx = Mathf.Sin(bus.H), fz = Mathf.Cos(bus.H);
            float a = bus.H + yaw, ox = Mathf.Sin(a), oz = Mathf.Cos(a);
            float speed = Mathf.Abs(bus.V);

            if (InsideBus)
            {
                var m = bus.model;
                Vector3 eye = mode == Interior ? m.DriverEye : m.PassengerEye;
                // head lags against lateral and longitudinal g (spring, local to the bus)
                float aLat = bus.V * bus.YawRate;
                var headTarget = new Vector3(Mathf.Clamp(-aLat * .010f, -.07f, .07f), 0, Mathf.Clamp(-accel * .006f, -.05f, .05f));
                headVel += ((headTarget - head) * 90f - headVel * 12f) * dt;
                head += headVel * dt;
                eye += bus.transform.TransformVector(head);
                // driver: real eye point, looking 10 deg down so the road fills the middle and the top of the wheel
                // plus the instrument cluster sit at the bottom edge (a 0.3 m forward lean hid the gauges entirely)
                // scooter: the rider's helmet, looking 27° down over the bars, the speedometer and the gloves; the horizon tilts
                // with about half of the lean (the eye point itself leans with the model)
                bool bike = bus.Spec.Bike;
                float pitch = (mode == Interior ? (bike ? 27f : 10f) : 6f) + (el - .58f) * 57f;
                var rot = bus.transform.rotation * (bike ? Quaternion.AngleAxis(-bus.Lean * Mathf.Rad2Deg * .5f, Vector3.forward) : Quaternion.identity)
                          * Quaternion.Euler(pitch, yaw * Mathf.Rad2Deg, 0);
                rot *= ShakeRot(.6f);
                pos = eye; look = eye + rot * Vector3.forward * 20; vel = Vector3.zero;
                transform.SetPositionAndRotation(eye, rot);
                Atmosphere.Current?.ClearCrowns(null, default);
                cam.nearClipPlane = .03f;
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, mode == Interior ? (bike ? 76f : 74f) : 60f, dt * 3);
                return;
            }

            Vector3 want, lk;
            if (mode == Chase)
            {
                float k = (13.1f + speed * .12f) * zoom * bus.Spec.CamScale, ce = Mathf.Cos(el), se = Mathf.Sin(el);   // scooter: about half as far
                float ly = bus.Spec.CamLookY;
                want = new Vector3(bus.X - ox * k * ce, ly + k * se, bus.Z - oz * k * ce);
                // look-ahead along the actual velocity (shows where the van is going while drifting)
                var v = new Vector3(bus.Vx, 0, bus.Vz);
                float f = 5 * Mathf.Max(0, Mathf.Cos(yaw));
                lk = new Vector3(bus.X + fx * f, ly, bus.Z + fz * f) + Vector3.ClampMagnitude(v * .35f, 6f);
                // phones, start screen: the ignition key sits at the bottom centre and covered the van's nose; a little
                // further away and looking lower, the van stands between the sign and the key
                if (Phone.On) { introDrop = Mathf.MoveTowards(introDrop, Intro ? .75f : 0f, dt * 1.5f); lk.y -= introDrop; }
                want = AvoidObstacles(new Vector3(bus.X, AvoidFromY, bus.Z), want);
            }
            else
            {
                float tk = bus.Spec.Bike ? .6f : 1f;
                want = new Vector3(bus.X - ox * 5 * zoom * tk, 15 * zoom * tk, bus.Z - oz * 5 * zoom * tk);
                lk = new Vector3(bus.X + ox * 3, 0, bus.Z + oz * 3);
            }
            cam.nearClipPlane = .1f;
            if (!snapped) { snapped = true; pos = want; vel = Vector3.zero; look = lk; lookVel = Vector3.zero; }   // first frame: no flight from a default spot
            if (Inp.MouseHeld) { pos = want; vel = Vector3.zero; }
            else
            {
                // under-damped spring (zeta ≈ 0.75): lags on acceleration, small overshoot when braking
                const float K = 26f, C = 7.6f;
                vel += ((want - pos) * K - vel * C) * dt;
                pos += vel * dt;
            }
            lookVel += ((lk - look) * 60f - lookVel * 14f) * dt;
            look += lookVel * dt;
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, 55f + Mathf.Clamp(speed, 0, 30) * .33f, dt * 2);
            transform.position = pos + ShakePos(.35f);
            transform.rotation = Quaternion.LookRotation(look - transform.position, Vector3.up) * Quaternion.Euler(0, -FrameShiftDeg, 0) * ShakeRot(1f);
            // leaves between the lens and the van: hide those crowns (Atmosphere keeps their shadows)
            Atmosphere.Current?.ClearCrowns(transform.position, new Vector3(bus.X, 2.0f, bus.Z));
        }

        /// <summary>Height the chase camera's obstacle ray starts at (above the dolmuş roof / the scooter rider's head).</summary>
        float AvoidFromY => bus.Spec.Bike ? 1.7f : 2.2f;

        /// <summary>Turns the camera left of its target so the bus sits right of centre (shop panel covers the left).</summary>
        public float FrameShiftDeg;

        Vector3 ShakePos(float amp)
        {
            float s = trauma * trauma * amp, t = Time.time * 22f;
            return new Vector3(Mathf.PerlinNoise(t, 0) - .5f, Mathf.PerlinNoise(0, t) - .5f, Mathf.PerlinNoise(t, t) - .5f) * 2 * s;
        }

        Quaternion ShakeRot(float amp)
        {
            float s = trauma * trauma * amp * 3f, t = Time.time * 20f;
            return Quaternion.Euler((Mathf.PerlinNoise(t, 3) - .5f) * 2 * s, (Mathf.PerlinNoise(5, t) - .5f) * 2 * s, (Mathf.PerlinNoise(t, 7) - .5f) * 2 * s);
        }

        /// <summary>
        /// Pull the chase camera in along the bus→camera ray so it never ends inside a building footprint
        /// (1.7 m clearance covers balconies 1.24 m and awnings 1.45 m) or on a pole. Tree crowns are hidden instead.
        /// </summary>
        static Vector3 AvoidObstacles(Vector3 from, Vector3 to)
        {
            var d = to - from; float len = d.magnitude;
            if (len < .01f) return to;
            var dir = d / len;
            const float pad = 1.7f;
            // street-lamp and signal poles/arms near the camera end only: one far down the view is a thin line,
            // one at the lens fills the screen (a lamp head at 6.2 m showed up as a white band)
            const float poleReach = 4.5f;
            nearPoles.Clear();
            var segs = CamObstacles.Segments;
            for (int i = 0; i < segs.Count; i++)
            {
                var (a, b, r) = segs[i];
                float mx = Mathf.Min(a.x, b.x) - r, Mx = Mathf.Max(a.x, b.x) + r, mz = Mathf.Min(a.z, b.z) - r, Mz = Mathf.Max(a.z, b.z) + r;
                if (to.x + poleReach < mx || to.x - poleReach > Mx || to.z + poleReach < mz || to.z - poleReach > Mz) continue;
                nearPoles.Add(segs[i]);
            }
            // real map: rotated building outlines → sphere-cast against their wall colliders instead of the grid footprints
            float wallAt = float.MaxValue;
            if (Game.Osm && Physics.SphereCast(from, .35f, dir, out var wallHit, len, 1 << OsmCity.BuildingLayer, QueryTriggerInteraction.Ignore))
                wallAt = wallHit.distance;
            for (float s = 1f; s <= len; s += .25f)
            {
                var p = from + dir * s;
                bool blocked = s >= wallAt - .4f;
                foreach (var f in CityBuilder.Footprints)
                    if (Mathf.Abs(p.x - f.x) < f.z / 2 + pad && Mathf.Abs(p.z - f.y) < f.w / 2 + pad) { blocked = true; break; }
                // tree crowns no longer pull the camera in (that put it on the roof next to street trees): Atmosphere
                // hides a crown the camera is inside of or looks through (ClearCrowns, 2026-12-07)
                if (!blocked && len - s < poleReach)
                    for (int i = 0; i < nearPoles.Count; i++)
                    {
                        var (a, b, r) = nearPoles[i];
                        if (CamObstacles.SqrDistance(p, a, b) < r * r) { blocked = true; break; }
                    }
                if (blocked) return from + dir * Mathf.Max(1.5f, s - .25f) + Vector3.up * Mathf.Clamp(len - s, 0, 4f) * .5f;
            }
            return to;
        }

        static readonly List<(Vector3 a, Vector3 b, float r)> nearPoles = new List<(Vector3, Vector3, float)>();
    }

    /// <summary>
    /// Thin street obstacles the chase camera must not sit on or right behind: street-lamp poles with their heads
    /// (CityBuilder) and signal poles with their mast arms (Traffic). Segments with a clearance radius.
    /// </summary>
    public static class CamObstacles
    {
        public static readonly List<(Vector3 a, Vector3 b, float r)> Segments = new List<(Vector3, Vector3, float)>();

        public static float SqrDistance(Vector3 p, Vector3 a, Vector3 b)
        {
            var ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            return (a + ab * t - p).sqrMagnitude;
        }

        /// <summary>Tests: distance from `p` to the closest obstacle surface (negative = inside the clearance).</summary>
        public static float Nearest(Vector3 p)
        {
            float best = float.MaxValue;
            foreach (var (a, b, r) in Segments) best = Mathf.Min(best, Mathf.Sqrt(SqrDistance(p, a, b)) - r);
            return best;
        }
    }
}
