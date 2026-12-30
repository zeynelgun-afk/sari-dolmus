using System.Collections.Generic;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Faz 5 camera. Modes (C cycles): chase, top, driver's seat, rear passenger seat.
    /// - chase: under-damped spring (lags on acceleration, overshoots slightly on braking), look-ahead along the
    ///   velocity, FOV widens with speed, avoids buildings (incl. balconies) and, near the lens,
    ///   street-lamp and signal poles/arms (CamObstacles); while the van stands it also steps back or aside from a pole
    ///   or lamp head that would sit in the picture right ahead of the lens (ClearLens); trees between the lens and the van
    ///   (centre, nose, tail) are hidden (Atmosphere.ClearCrowns)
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
            // (first try, 2026-12-07: the start street's kerb side). A ring of 72 camera spots is measured once: how
            // much of the camera distance stays free, whether a pole or a trunk stands in front of the van, and how much
            // poles and trunks near the lens bother the picture (Bother). The swing is the stretch of that ring with the
            // best mean; the asked-for three-quarter front view weighs a lot (from behind, the ignition key covers the
            // van's tail: the far side only when this one is covered). Where no ±30° stretch is clean it swings less.
            // (2026-12-30: the old test looked at two lines to points 2.5 m from the centre, the tail is 3.7 m out: a
            // palm trunk stood in front of it, and lamp poles a few metres from the lens crossed the picture.)
            const int N = 72; const float Step = Mathf.PI * 2 / N;
            float k = 13.1f * zoom * bus.Spec.CamScale, ce = Mathf.Cos(el), se = Mathf.Sin(el);
            var from = new Vector3(bus.X, AvoidFromY, bus.Z);
            var focus = new Vector3(bus.X, bus.Spec.CamLookY - (Phone.On ? .75f : 0f), bus.Z);
            introSegs.Clear();
            foreach (var t in CityBuilder.TreeCanopies)
                if ((t.x - bus.X) * (t.x - bus.X) + (t.y - bus.Z) * (t.y - bus.Z) < 24f * 24f)
                    introSegs.Add((new Vector3(t.x, 0, t.y), new Vector3(t.x, 6f, t.y), .35f));
            int trees = introSegs.Count;
            foreach (var sg in CamObstacles.Segments)
                if ((sg.a.x - bus.X) * (sg.a.x - bus.X) + (sg.a.z - bus.Z) * (sg.a.z - bus.Z) < 26f * 26f) introSegs.Add(sg);
            float tanV = Mathf.Tan(55f / 2 * Mathf.Deg2Rad), tanH = tanV * (cam ? cam.aspect : 16f / 9f);
            for (int i = 0; i < N; i++)
            {
                float a = bus.H + yawRad + i * Step;
                var want = new Vector3(bus.X - Mathf.Sin(a) * k * ce, bus.Spec.CamLookY + k * se, bus.Z - Mathf.Cos(a) * k * ce);
                var eye = AvoidObstacles(from, want);
                ringFree[i] = (eye - from).magnitude / (want - from).magnitude;
                ringCover[i] = VanCovered(eye, trees);
                ringNear[i] = Bother(eye, focus, tanH, tanV, introSegs);
            }
            float best = float.MinValue; int bi = 0, bw = 6;
            for (int hw = 6; hw >= 2; hw -= 2)
                for (int i = 0; i < N; i++)
                {
                    float free = 0, cover = 0, near = 0; int n = 2 * hw + 1;
                    for (int j = -hw; j <= hw; j++) { int q = (i + j + N) % N; free += ringFree[q]; cover += ringCover[q]; near += ringNear[q]; }
                    float score = free / n - 2f * cover / n - (cover > 0 ? .15f : 0f) - .5f * near / n - .35f * (1f - Mathf.Cos(i * Step)) + .01f * hw;
                    if (score > best) { best = score; bi = i; bw = hw; IntroClear = free / n; IntroCovered = cover; IntroNear = near / n; }
                }
            introCentre = yawRad + bi * Step; introSwing = bw * Step;
            yaw = introCentre;
        }

        /// <summary>
        /// Start screen: does something thin stand between a camera at `eye` and the van? A pole counts 1 (it cannot be
        /// taken away), a tree trunk 0.35 (Atmosphere hides a tree in front of the van, but the street is prettier with
        /// it). The first `trees` entries of introSegs are trunks.
        /// </summary>
        float VanCovered(Vector3 eye, int trees)
        {
            float fx = Mathf.Sin(bus.H), fz = Mathf.Cos(bus.H);
            float cx = bus.X - eye.x, cz = bus.Z - eye.z, dist = Mathf.Sqrt(cx * cx + cz * cz);
            if (dist < 1f) return 0;
            float ux = cx / dist, uz = cz / dist;
            // the van's four corners as angles around the direction to its centre
            float lo = 0, hi = 0; var sp = bus.Spec;
            for (int c = 0; c < 4; c++)
            {
                float along = c < 2 ? sp.HitFrontZ : sp.HitRearZ, side = (c & 1) == 0 ? sp.HitHalfX : -sp.HitHalfX;
                float px = cx + fx * along + fz * side, pz = cz + fz * along - fx * side;
                float ang = Mathf.Atan2(ux * pz - uz * px, ux * px + uz * pz);
                lo = Mathf.Min(lo, ang); hi = Mathf.Max(hi, ang);
            }
            float worst = 0;
            for (int i = 0; i < introSegs.Count; i++)
            {
                var (a, b, r) = introSegs[i];
                if (Mathf.Abs(a.x - b.x) > .05f || Mathf.Abs(a.z - b.z) > .05f) continue;   // arms and lamp heads hang above this view of the van
                float ox = a.x - eye.x, oz = a.z - eye.z, along = ox * ux + oz * uz;
                if (along < .5f || along > dist - .3f) continue;
                if (Mathf.Max(a.y, b.y) < eye.y + (.2f - eye.y) * along / dist) continue;   // lower than the line to the wheels (a bin by the lens)
                float vis = i < trees ? .35f : r > 1f ? r * .8f : r < .4f ? .25f : .1f;   // trunk, kiosk, bin, pole
                float pad = Mathf.Asin(Mathf.Min(1f, (vis + .6f) / Mathf.Sqrt(ox * ox + oz * oz)));
                float ang = Mathf.Atan2(ux * oz - uz * ox, along);
                if (ang + pad > lo && ang - pad < hi) worst = Mathf.Max(worst, i < trees ? .35f : 1f);
            }
            return worst;
        }
        static readonly List<(Vector3 a, Vector3 b, float r)> introSegs = new List<(Vector3, Vector3, float)>();
        static readonly float[] ringFree = new float[72], ringCover = new float[72], ringNear = new float[72];
        float introCentre, introSwing = .5f, introT, introDrop;
        /// <summary>Tests: how much of the start orbit's camera distance is free (1 = nothing in the way).</summary>
        public float IntroClear;
        /// <summary>Tests: poles / trunks in front of the van over the start swing (0 = none), mean bother from thin things near the lens (0 = none within 7 m), and the swing in radians.</summary>
        public float IntroCovered, IntroNear;
        public float IntroSwing => introSwing;
        /// <summary>Tests: how many of the 72 measured sides have a pole or a trunk in front of the van / one within ~6 m of the lens.</summary>
        public string IntroRing
        {
            get { int c = 0, n = 0; for (int i = 0; i < 72; i++) { if (ringCover[i] > 0) c++; if (ringNear[i] > LensBother) n++; } return $"covered {c}/72, bothered {n}/72"; }
        }
        /// <summary>Tests: jump to a point of the start swing (-1 one end, 0 the middle, 1 the other end).</summary>
        public void TestIntroPhase(float u) { introT = Mathf.Asin(Mathf.Clamp(u, -1f, 1f)) / .11f; snapped = false; }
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

            if (Intro) { introT += dt; yaw = introCentre + introSwing * Mathf.Sin(introT * .11f); }   // start screen: slow swing around the van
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
                var roof = new Vector3(bus.X, AvoidFromY, bus.Z);
                want = AvoidObstacles(roof, want);
                // standing (or rolling to a halt, under 9 km/h): a lamp head or a pole top a few metres ahead of the lens
                // fills a corner of the picture for as long as the van stays (at every stop under a lamp). Not on the
                // move: there they pass in a blink, and a camera that swung aside for each one never rested (measured
                // at 9 km/h through a junction: 7 moves in 11 s). Not while the player turns the camera (it would move
                // under the finger), not on the start screen (BeginIntro picks a clean side).
                float clear = Intro || Inp.MouseHeld ? 0f : 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.5f, 2.5f, speed));
                want = GlideLens(roof, want, lk, clear, dt);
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
            // (and trees in front of its nose or its tail: seen from the side the centre line misses them)
            var mid = new Vector3(bus.X, 2.0f, bus.Z); var along = new Vector3(fx, 0, fz);
            Atmosphere.Current?.ClearCrowns(transform.position, mid, mid + along * (bus.Spec.HitFrontZ * .85f), mid + along * (bus.Spec.HitRearZ * .85f));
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

        /// <summary>Chase camera, standing: from this much "bother" (see Bother) it looks for a better spot.</summary>
        public const float LensBother = .3f;
        /// <summary>Tests: switch the lens clearing off to compare.</summary>
        public static bool LensClearing = true;
        bool lensPulled;
        float lensYaw, lensBack;   // the spot it moved to: degrees around the van, metres further out
        static readonly List<(Vector3 a, Vector3 b, float r)> lensSegs = new List<(Vector3, Vector3, float)>();

        /// <summary>
        /// How much the poles, arms and lamp heads in `segs` bother a camera at `eye` looking at `look`: 0 = none in the
        /// picture within 7 m ahead of the lens, 1 = one within 3 m in the middle of it. Depth along the view sets the
        /// size on screen (a pole at the edge of a wide picture is as thick as one in the middle); towards the sides it
        /// counts down to 0.55, there the van is not. `tanH` / `tanV`: half the field of view.
        /// </summary>
        static float Bother(Vector3 eye, Vector3 look, float tanH, float tanV, List<(Vector3 a, Vector3 b, float r)> segs)
        {
            var f = look - eye; float fl = f.magnitude;
            var right = new Vector3(f.z, 0, -f.x); float rl = right.magnitude;
            if (fl < .01f || rl < 1e-4f) return 0;
            f /= fl; right /= rl;
            var up = Vector3.Cross(f, right);
            float worst = 0;
            for (int i = 0; i < segs.Count; i++)
            {
                var (a, b, _) = segs[i];
                var ab = b - a; int n = Mathf.Max(1, Mathf.CeilToInt(ab.magnitude / .5f));
                for (int j = 0; j <= n; j++)
                {
                    var v = a + ab * ((float)j / n) - eye;
                    float z = Vector3.Dot(v, f);
                    if (z < .15f || z > 7f) continue;
                    float x = Mathf.Abs(Vector3.Dot(v, right)) / (z * tanH), y = Mathf.Abs(Vector3.Dot(v, up)) / (z * tanV);
                    if (x > 1f + .3f / (z * tanH) || y > 1f + .3f / (z * tanV)) continue;   // 0.3 m: a lamp head reaches that far from its arm
                    float w = Mathf.Clamp01((7f - z) / 4f) * Mathf.Lerp(1f, .55f, Mathf.Clamp01((x - .35f) / .65f));
                    if (w > worst) worst = w;
                }
            }
            return worst;
        }

        /// <summary>
        /// The chase camera at `at` (already clear of walls and of poles on its line to the van): if a pole, an arm or a
        /// lamp head bothers it there (Bother × `strength` from LensBother up), take the spot that is bothered least for
        /// the least change: a few degrees to either side, or 2 m further out. Not closer in, as AvoidObstacles does
        /// for a pole on the line: that cuts the van's tail off at the bottom of the picture; and not just further
        /// out: a lamp head under the lens then comes up into the picture. It stays on the spot it took until the
        /// usual one is clearly fine again or another is clearly better: no flicking between two.
        /// </summary>
        Vector3 ClearLens(Vector3 from, Vector3 at, Vector3 look, float strength)
        {
            bool was = lensPulled; lensPulled = false; LensBothered = 0;
            if (!LensClearing || strength < .05f) return at;
            const float box = 17f;
            lensSegs.Clear();
            var segs = CamObstacles.Segments;
            for (int i = 0; i < segs.Count; i++)
            {
                var (a, b, _) = segs[i];
                if (Mathf.Max(a.x, b.x) < at.x - box || Mathf.Min(a.x, b.x) > at.x + box || Mathf.Max(a.z, b.z) < at.z - box || Mathf.Min(a.z, b.z) > at.z + box) continue;
                lensSegs.Add(segs[i]);
            }
            if (lensSegs.Count == 0) return at;
            float tanV = Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad), tanH = tanV * cam.aspect;
            float usual = Bother(at, look, tanH, tanV, lensSegs) * strength;
            LensBothered = usual;
            if (usual < (was ? LensBother - .1f : LensBother)) return at;
            var arm = at - from; float len = arm.magnitude;
            if (len < 1f) return at;
            float best = float.MaxValue, held = float.MaxValue, bestYaw = 0, bestBack = 0; Vector3 bestP = at, heldP = at;
            for (int i = 0; i < LensSpots.Length; i++)
            {
                var (yawDeg, back) = LensSpots[i];
                var p = from + Quaternion.AngleAxis(yawDeg, Vector3.up) * arm * (1f + back / len);
                if ((AvoidObstacles(from, p) - p).sqrMagnitude > .01f) continue;   // a wall, or a pole on its line to the van
                float t = Bother(p, look, tanH, tanV, lensSegs) * strength + .0125f * Mathf.Abs(yawDeg) + .12f * back;
                if (was && yawDeg == lensYaw && back == lensBack) { held = t; heldP = p; }
                if (t < best) { best = t; bestP = p; bestYaw = yawDeg; bestBack = back; }
            }
            if (was && held <= best + .12f) { lensPulled = true; return heldP; }
            if (best > usual - .05f) return at;
            lensPulled = true; lensYaw = bestYaw; lensBack = bestBack;
            return bestP;
        }
        /// <summary>
        /// ClearLens, reached at a walking pace: the camera swings to the spot it chose (and back to the usual one) at
        /// 30° a second and 2.5 m/s instead of jumping there on its spring (measured: 16 m/s against the van).
        /// </summary>
        Vector3 GlideLens(Vector3 from, Vector3 at, Vector3 look, float strength, float dt)
        {
            ClearLens(from, at, look, strength);
            float yawTo = lensPulled ? lensYaw : 0f, backTo = lensPulled ? lensBack : 0f;
            if (!snapped) { lensYawNow = yawTo; lensBackNow = backTo; }
            else { lensYawNow = Mathf.MoveTowards(lensYawNow, yawTo, 30f * dt); lensBackNow = Mathf.MoveTowards(lensBackNow, backTo, 2.5f * dt); }
            if (lensYawNow == 0f && lensBackNow == 0f) return at;
            var arm = at - from; float len = arm.magnitude;
            if (len < 1f) return at;
            return AvoidObstacles(from, from + Quaternion.AngleAxis(lensYawNow, Vector3.up) * arm * (1f + lensBackNow / len));
        }
        float lensYawNow, lensBackNow;

        static readonly (float yawDeg, float back)[] LensSpots =
        {
            (8, 0), (-8, 0), (16, 0), (-16, 0), (24, 0), (-24, 0), (32, 0), (-32, 0),
            (0, 2f), (12, 2f), (-12, 2f), (24, 2f), (-24, 2f),
        };
        /// <summary>Tests: the usual spot's bother in the last frame (× the speed fade).</summary>
        public float LensBothered;

        /// <summary>
        /// Tests: the chase camera's resting spot behind the van as it stands now (default view), with or without the
        /// lens clearing, and how much poles, arms and lamp heads bother it there (Bother, 0..1).
        /// </summary>
        public string TestFix;
        public float TestLens(bool clearing, out Vector3 at)
        {
            float k = 13.1f * bus.Spec.CamScale, ce = Mathf.Cos(.58f), se = Mathf.Sin(.58f), fx = Mathf.Sin(bus.H), fz = Mathf.Cos(bus.H);
            var roof = new Vector3(bus.X, AvoidFromY, bus.Z);
            var lk = new Vector3(bus.X + fx * 5, bus.Spec.CamLookY, bus.Z + fz * 5);
            at = AvoidObstacles(roof, new Vector3(bus.X - fx * k * ce, bus.Spec.CamLookY + k * se, bus.Z - fz * k * ce));
            bool keep = LensClearing; LensClearing = clearing; lensPulled = false;
            at = ClearLens(roof, at, lk, 1f);
            LensClearing = keep; TestFix = LensFix; lensPulled = false;
            float tanV = Mathf.Tan(55f / 2 * Mathf.Deg2Rad), tanH = tanV * cam.aspect;
            lensSegs.Clear();
            foreach (var sg in CamObstacles.Segments)
                if (Mathf.Abs(sg.a.x - at.x) < 17f && Mathf.Abs(sg.a.z - at.z) < 17f) lensSegs.Add(sg);
            return Bother(at, lk, tanH, tanV, lensSegs);
        }
        /// <summary>Tests: where the lens clearing last put the camera ("usual", "3.0 m out", "12° round" …).</summary>
        public string LensFix => !lensPulled ? "usual" : (lensBack > 0 ? $"{lensBack:F1} m out" : "") + (lensYaw != 0 ? $"{(lensBack > 0 ? ", " : "")}{lensYaw:F0}° round" : "");
        /// <summary>Tests: the camera jumps to its target on the next frame (after a teleport across the map).</summary>
        public void TestSnap() { snapped = false; lensPulled = false; }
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
