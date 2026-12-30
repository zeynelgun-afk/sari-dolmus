using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Faz 2 vehicle physics (replaces the kinematic arcade model ported from index.html).
    /// Rigidbody + 4 raycast spring-damper wheels, brush-style saturating tyre forces with a friction circle,
    /// diesel torque curve + 9-speed automatic, Ackermann steering, ABS and a simple ESC.
    /// Numbers: Karsan J10 class dolmuş (2.3 L Iveco diesel 96 hp / 240 Nm, 5 speeds, RWD, ~2.7 t; Wikipedia
    /// "Karsan J10"); gear ratios and final drive are estimates. Earlier versions used a Sprinter 319 CDI.
    /// The gearbox shifts by itself (the real J10 is a 5-speed manual).
    /// Vehicle data comes from VehicleSpec.Current (J10 diesel or the electric e-JEST: flat 290 Nm to the 135 kW
    /// corner, one fixed reduction, the motor's 8000 rpm limit is the 70 km/h top speed).
    /// Public read-outs (X, Z, H, V, Steer, Slide, Roll, Pitch, Braking) keep the old contract for
    /// Mission / CameraRig / Hud. Heading convention: forward = (sin H, cos H), +H turns right.
    /// </summary>
    public class BusController : MonoBehaviour
    {
        // ---- public read-outs (same names as the old controller) ----
        public float X, Z, H, V, Vx, Vz, Steer, Slide, Roll, RollV, Pitch, PitchV;
        public bool Braking;
        public bool Locked;            // passengers boarding/alighting: hold brakes, no throttle
        public bool InputEnabled;      // false on the start screen / pause
        public BusModel model;
        public float Rpm = 800, Throttle, EngineLoad;
        public int Gear = 1;           // 1..5, -1 = reverse
        public float LastImpact;       // m/s of the last hard hit, consumed by camera shake
        /// <summary>Hard hit (m/s): the courier's parcels take damage (Courier).</summary>
        public event System.Action<float> Crashed;
        /// <summary>Two-wheeler only: how far the model leans into the corner (rad, + = right). Physics stays upright.</summary>
        public float Lean;
        public static bool ArcadeAssist;   // Y key: more grip, stronger ESC
        /// <summary>Tyre friction coefficient of the last physics step (dry, wet, snow, shop tyres, arcade assist).</summary>
        public float Mu { get; private set; } = .85f;

        // ---- shop upgrades (set by Shop.ApplyPerformance; 1/0 = factory) ----
        public float TorqueMul = 1f;       // ECU remap
        public float GripAdd = 0f;         // added to the tyre friction coefficient
        public float WetLoss = .25f;       // fraction of grip lost on a fully wet road
        public float BrakeMul = 1f;        // pads/discs: more clamping force (ABS still caps at the grip limit)
        public float AntiRollMul = 1f, DamperMul = 1f;   // stiffer bars + dampers: less body roll, same ride height

        // ---- vehicle data: VehicleSpec.Current (Karsan J10 or e-JEST), fixed at Init ----
        public VehicleSpec Spec { get; private set; } = VehicleSpec.J10;
        VehicleSpec S => Spec;
        const float PassengerMass = 75f, AirRho = 1.2f, RollRes = .012f;

        Rigidbody rb;
        readonly Vector3[] mounts = new Vector3[4];        // local suspension top points
        readonly float[] compression = new float[4], lastCompression = new float[4];
        readonly bool[] grounded = new bool[4];
        readonly float[] wheelSpin = new float[4], shownSpin = new float[4], loadBuf = new float[4];
        float shiftTimer, skT, steerSmooth;
        SkidMarks skids;
        ParticleSystem smoke;

        public Vector3 Fwd => new Vector3(Mathf.Sin(H), 0, Mathf.Cos(H));
        public Vector3 RightV => new Vector3(Mathf.Cos(H), 0, -Mathf.Sin(H));
        public float Mass => rb ? rb.mass : S.EmptyMass;

        public void Init(float x, float z)
        {
            Spec = VehicleSpec.Current;
            model = BusModel.Create(transform, Spec);
            transform.SetPositionAndRotation(new Vector3(x, .05f, z), Quaternion.identity);
            rb = gameObject.AddComponent<Rigidbody>();
            rb.mass = S.EmptyMass;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearDamping = 0; rb.angularDamping = .05f;
            var col = gameObject.AddComponent<BoxCollider>();
            col.center = S.ColCenter; col.size = S.ColSize;   // J10 flat nose: body z -3.55 .. +3.29 (bumper)
            var pm = new PhysicsMaterial("BusBody") { dynamicFriction = .3f, staticFriction = .3f, bounciness = .1f, frictionCombine = PhysicsMaterialCombine.Minimum };
            col.sharedMaterial = pm;
            rb.ResetInertiaTensor();
            rb.centerOfMass = new Vector3(0, .9f, .1f);    // CoG ≈ 0.9 m (est.), slightly forward (engine)
            // the scooter cannot fall: roll and pitch are frozen and only the model leans (Visuals); arcade by design
            if (S.Bike) { rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ; rb.centerOfMass = new Vector3(0, .55f, 0); }
            float hx = S.Track / 2;
            mounts[0] = new Vector3(-hx, S.WheelR + S.RestLen * .6f, S.FrontZ); mounts[1] = new Vector3(hx, S.WheelR + S.RestLen * .6f, S.FrontZ);
            mounts[2] = new Vector3(-hx, S.WheelR + S.RestLen * .6f, S.RearZ); mounts[3] = new Vector3(hx, S.WheelR + S.RestLen * .6f, S.RearZ);
            skids = SkidMarks.Create(transform.parent);
            smoke = Fx.Smoke(transform.parent);
            ReadState();
        }

        /// <summary>Per-frame: input smoothing and visuals. Physics runs in FixedUpdate.</summary>
        public void Tick(float dt)
        {
            if (dt <= 0) return;
            bool deaf = Locked || !InputEnabled;
            float steerIn = deaf ? 0 : Inp.Steer;
            // speed-sensitive steering rate & range (heavy van: slower at speed)
            float speed = Mathf.Abs(V);
            float range = S.Bike ? BikeSteerRange(speed) : Mathf.Lerp(1f, .35f, Mathf.InverseLerp(5, 30, speed));
            if (!S.Bike && !LegacySteer) range = Mathf.Min(range, VanSteerRange(speed));
            // a thumb on the on-screen wheel is proportional: the lock has to follow it, also back to the middle (the keys' 2.2/s felt like lag)
            float rate = !deaf && Inp.SteerAnalog ? (S.Bike ? 3.4f : 4.5f) : steerIn == 0 ? (S.Bike ? 5f : 3.5f) : (S.Bike ? 3.4f : 2.2f);
            steerSmooth = Mathf.MoveTowards(steerSmooth, steerIn * range, dt * rate);
            Steer = steerSmooth * S.MaxSteerDeg * Mathf.Deg2Rad;
            ReadState();
            Visuals(dt);
        }

        /// <summary>
        /// Scooter steering: at walking pace the full 38° lock (tight U-turns), at speed only as much as the lateral
        /// grip a leaning rider can use (~7.5 m/s², ~37° lean; arcade assist 8.5): the bike carves instead of sliding.
        /// </summary>
        float BikeSteerRange(float v)
        {
            float aMax = ArcadeAssist ? 8.5f : 7.5f;
            return Mathf.Min(1f, Mathf.Atan(S.WheelBase * aMax / Mathf.Max(v * v, .01f)) / (S.MaxSteerDeg * Mathf.Deg2Rad));
        }

        /// <summary>
        /// Van steering at speed (2026-12-07, Zeynel: "otobüs çok fazla kayıyor"): a held arrow key turned the wheels
        /// as far as the old speed curve allowed (50 km/h: ~25°, asking for ~20 m/s² of cornering; the tyres give
        /// mu·g ≈ 8 m/s², less in rain and snow), so every keyboard corner saturated the front tyres and swung the rear
        /// out. Now the lock is capped at the angle that asks for GripUse × mu·g (today's mu: wet, snow, shop tyres,
        /// arcade assist): at walking pace still the full lock (radius test unchanged), at 50 km/h ~8.5° dry (radius ~30 m).
        /// </summary>
        float VanSteerRange(float v)
        {
            float aMax = GripUse * Mu * 9.81f;
            return Mathf.Min(1f, Mathf.Atan(S.WheelBase * aMax / Mathf.Max(v * v, .01f)) / (S.MaxSteerDeg * Mathf.Deg2Rad));
        }
        /// <summary>Share of the tyres' lateral grip a full steering input asks for (van; tests: -sdGripUse). 0.8: at 0.9–1.05 the
        /// tail still stepped out 10–20° at 50 km/h with the throttle held (AutoShotDrive, 2026-12-07).</summary>
        public static float GripUse = .8f;
        /// <summary>Tests (-sdSteerLegacy): the 0.8.1 steering, ESC and handbrake, for paired before/after runs.</summary>
        public static bool LegacySteer;

        /// <summary>
        /// CVT scooter drive force (N at the rear wheel): constant power PowerW up to the traction cap MaxDriveForce,
        /// cut towards TopSpeed; in "reverse" the rider walks it back (slow). Also sets the engine speed for the sound:
        /// the centrifugal clutch holds ~5000 rpm from a standstill and the variator lets it climb with speed.
        /// </summary>
        float BikeDrive(float vLong, float dt)
        {
            float v = Mathf.Abs(vLong);
            float f = Gear > 0
                ? Throttle * Mathf.Min(S.MaxDriveForce, S.PowerW / Mathf.Max(v, 1f)) * TorqueMul * Mathf.Clamp01((S.TopSpeed - v) / 2f)
                : Throttle * 260f * Mathf.Clamp01((1.6f - v) / .6f) * -1f;
            float k = Mathf.Clamp01(v / S.TopSpeed);
            float target = Throttle > .05f ? Mathf.Lerp(5200f, 8800f, Mathf.Sqrt(k)) + 600f * Throttle : S.IdleRpm + 5200f * k;
            Rpm = Mathf.Lerp(Rpm, target, dt * (Throttle > .05f ? 7f : 3f));
            EngineLoad = Throttle * (1f - .4f * k);
            return f;
        }

        void FixedUpdate()
        {
            if (rb == null) return;
            float dt = Time.fixedDeltaTime;
            bool up = InputEnabled && Inp.Up && !Locked;
            bool dn = InputEnabled && Inp.Down && !Locked;
            bool hb = (InputEnabled && Inp.Brake) || Locked;
            rb.mass = S.EmptyMass + (FindAnyMission()?.Aboard ?? 0) * PassengerMass;

            var fwd = transform.forward; var right = transform.right; var upV = transform.up;
            float vLong = Vector3.Dot(rb.linearVelocity, fwd);

            // ---- gear selection: S held near standstill engages reverse, W drives forward ----
            if (Gear > 0 && dn && vLong < .5f) Gear = -1;
            else if (Gear < 0 && up && vLong > -.5f) Gear = 1;
            float throttle = Gear > 0 ? (up ? 1 : 0) : (dn ? 1 : 0);
            float brakeIn = Gear > 0 ? (dn ? 1 : 0) : (up ? 1 : 0);
            Throttle = Mathf.MoveTowards(Throttle, throttle, dt * (S.Bike ? 5f : 3f));
            if (S.Bike && hb) brakeIn = 1f;   // Space: both scooter brakes (no handbrake slide on two wheels)

            // ---- engine & gearbox (automatic) ----
            float driveForce = 0;
            if (S.Bike) driveForce = BikeDrive(vLong, dt);
            else {
            float rearSpin = Mathf.Abs(vLong) / S.WheelR;                       // rad/s, no wheelspin model
            float ratio = Gear > 0 ? S.Gears[Gear - 1] : S.ReverseGear;
            float wheelRpm = rearSpin * 60f / (2 * Mathf.PI);
            float rev = S.Electric ? 0f : Throttle * 900f * Mathf.Clamp01(1 - rearSpin / 3f);   // a diesel revs up before the clutch bites
            float targetRpm = Mathf.Max(S.IdleRpm + rev, wheelRpm * Mathf.Abs(ratio) * S.FinalDrive);
            Rpm = Mathf.Lerp(Rpm, Mathf.Min(targetRpm, S.CutRpm + 100), dt * 10f);
            shiftTimer -= dt;
            if (Gear > 0 && shiftTimer <= 0)
            {
                float up_ = Throttle > .5f ? S.UpRpm : 2100f;
                if (Rpm > up_ && Gear < S.Gears.Length) { Gear++; shiftTimer = .45f; }
                else if (Rpm < S.DownRpm && Gear > 1) { Gear--; shiftTimer = .35f; }
            }
            float engineTorque = S.Torque(Rpm) * TorqueMul * Throttle * (shiftTimer > .25f ? .25f : 1f) * (Rpm > S.CutRpm ? 0 : 1);
            driveForce = engineTorque * ratio * S.FinalDrive * S.DriveEff / S.WheelR;   // total at the rear axle
            EngineLoad = Mathf.Clamp01(engineTorque / S.PeakTorque);
            }

            // ---- suspension ----
            var load = loadBuf;   // reused buffer: FixedUpdate runs 100x/s, no per-step garbage
            for (int i = 0; i < 4; i++)
            {
                var origin = transform.TransformPoint(mounts[i]);
                float maxLen = S.RestLen + S.WheelR;
                if (Physics.Raycast(origin, -upV, out var hit, maxLen + .25f, ~0, QueryTriggerInteraction.Ignore) && hit.collider.attachedRigidbody != rb)
                {
                    grounded[i] = true;
                    lastCompression[i] = compression[i];
                    compression[i] = Mathf.Clamp(maxLen - hit.distance, 0, S.RestLen);
                    float vel = (compression[i] - lastCompression[i]) / dt;
                    load[i] = Mathf.Max(0, S.SpringK * compression[i] + S.DamperC * DamperMul * vel);
                }
                else { grounded[i] = false; compression[i] = Mathf.MoveTowards(compression[i], 0, dt); load[i] = 0; }
            }
            // anti-roll bars (front pair 0/1, rear pair 2/3)
            for (int a = 0; a < 2; a++)
            {
                int l = a * 2, r = l + 1;
                float diff = (compression[l] - compression[r]) * S.AntiRoll * AntiRollMul * (a == 0 ? 1.1f : .9f);
                if (grounded[l]) load[l] += diff;
                if (grounded[r]) load[r] -= diff;
            }

            // ---- tyres ----
            // dry asphalt, van tyres (est.); wet roads lose ~25 % grip
            float wet = Atmosphere.Current != null ? Atmosphere.Current.wetness : 0;
            float snow = Atmosphere.Current != null ? Atmosphere.Current.snow : 0;
            // packed snow takes about twice the wet-road loss (stock tyres: −50 %; shop tyres L3: −30 %)
            float mu = ((ArcadeAssist ? 1.1f : .85f) + GripAdd) * (1 - WetLoss * wet) * (1 - Mathf.Min(.6f, WetLoss * 2f) * snow);
            Mu = mu;
            float steerL = Steer, steerR = Steer;
            if (Mathf.Abs(Steer) > 1e-3f)   // Ackermann: inner wheel turns more
            {
                float R = S.WheelBase / Mathf.Tan(Mathf.Abs(Steer));
                float inner = Mathf.Atan(S.WheelBase / (R - S.Track / 2)), outer = Mathf.Atan(S.WheelBase / (R + S.Track / 2));
                if (Steer > 0) { steerR = inner; steerL = outer; } else { steerL = -inner; steerR = -outer; }
            }
            float maxRearLat = 0;
            for (int i = 0; i < 4; i++)
            {
                if (!grounded[i]) continue;
                var p = transform.TransformPoint(mounts[i] - new Vector3(0, S.RestLen + S.WheelR - compression[i], 0));
                rb.AddForceAtPosition(upV * load[i], transform.TransformPoint(mounts[i]));
                bool front = i < 2;
                float sa = front ? (i == 0 ? steerL : steerR) : 0;
                var wFwd = Quaternion.AngleAxis(sa * Mathf.Rad2Deg, upV) * fwd;
                var wRight = Vector3.Cross(upV, wFwd);
                var pv = rb.GetPointVelocity(p);
                float vl = Vector3.Dot(pv, wFwd), vt = Vector3.Dot(pv, wRight);
                float fz = Mathf.Max(load[i], 0);
                float grip = mu * fz;
                bool handbrake = hb && !front && !Locked && !S.Bike;
                if (handbrake && LegacySteer) grip *= .55f;   // 0.8.1: a made-up rear grip cut for handbrake slides

                // lateral: brush-like saturation on slip angle
                // small floor on |vl| keeps standstill stable without killing low-speed steering
                float alpha = Mathf.Atan2(vt, Mathf.Abs(vl) + .35f);
                float fy = -grip * Tanh(alpha * 9f);

                // longitudinal: drive (rear), brakes (all, ABS caps at the grip limit), rolling resistance
                float fx = 0;
                if (!front) fx += driveForce / 2f;
                float brake = brakeIn * S.MaxBrakeForce * BrakeMul * (front ? .32f : .18f) + (Locked ? 4000f : 0);
                if (handbrake) brake += 6000f;
                float brakeF = Mathf.Min(brake, handbrake ? grip : grip * .95f);   // ABS: never past the limit
                if (Mathf.Abs(vl) > .2f) fx -= Mathf.Sign(vl) * brakeF;
                else if (brake > 0 && Mathf.Abs(throttle) < .1f) fx -= vl * fz * .8f;  // hold still
                else if (Mathf.Abs(throttle) < .1f && Mathf.Abs(vl) < .5f) fx -= vl * fz * .5f;   // auto hold: the settling bounce used to leave the van creeping (e-JEST ~0.2 m/s)
                fx -= vl * fz * RollRes * .05f;
                if (S.Bike && !front && throttle < .1f && Mathf.Abs(vl) > 1f) fx -= Mathf.Sign(vl) * 45f;   // CVT engine braking
                // traction control (the ESC's ASR, 2026-12-07): in a corner the drive force only gets what the rear tyre
                // has left after the side force; before, the friction circle scaled both down and full throttle
                // through a bend took the side grip away from the rear axle (power oversteer)
                if (!front && !S.Bike && !LegacySteer && !handbrake && Mathf.Abs(vl) > 4f && fx * vl > 0)
                {
                    float room = Mathf.Sqrt(Mathf.Max(0, grip * grip - fy * fy)) * .9f;
                    if (Mathf.Abs(fx) > room) fx = Mathf.Sign(fx) * room;
                }

                // handbrake (2026-12-07): a real one, no drift helper. The lever brakes the rear wheels (6000 N
                // each); when that is more than the tyre can take the wheel locks and slides: sliding friction
                // (0.8 × grip) against the tyre's own velocity, so the locked axle keeps almost no side grip while it
                // skids and the rear comes round only if the van is already turning
                if (handbrake && !LegacySteer && brake >= grip && (vl * vl + vt * vt) > .04f)
                {
                    float sv = Mathf.Sqrt(vl * vl + vt * vt), slideF = grip * .8f;
                    fx = -vl / sv * slideF; fy = -vt / sv * slideF;
                }
                // friction circle
                float mag = Mathf.Sqrt(fx * fx + fy * fy);
                if (mag > grip && mag > 1e-3f) { fx *= grip / mag; fy *= grip / mag; }
                rb.AddForceAtPosition(wFwd * fx + wRight * fy, p);
                if (!front) maxRearLat = Mathf.Max(maxRearLat, Mathf.Abs(vt));
                wheelSpin[i] += vl / S.WheelR * dt;
            }

            // ---- aero + rolling resistance (body) ----
            var v = rb.linearVelocity;
            rb.AddForce(-v * v.magnitude * .5f * AirRho * S.CdA);
            rb.AddForce(-v.normalized * rb.mass * 9.81f * RollRes * Mathf.Clamp01(v.magnitude));

            // ---- ESC: counter yaw when yaw rate exceeds what the steering asks for ----
            float yawRate = Vector3.Dot(rb.angularVelocity, upV);
            float wanted = vLong * Mathf.Tan(Steer) / S.WheelBase;
            float err = yawRate - wanted;
            float escGain = ArcadeAssist ? 2.5f : 1.2f;
            if (S.Bike)
            {   // arcade scooter: the yaw follows the handlebar (bicycle geometry, capped by the corner's grip). At walking
                // pace the tyre model alone barely turned it (radius 7–20 m at full lock, AutoShot 2026-12-07): the
                // 38° front wheels mostly braked and the rear tyres were busy with the drive force
                float lim = (ArcadeAssist ? 8.5f : 7.5f) / Mathf.Max(Mathf.Abs(vLong), .5f);
                float want = Mathf.Clamp(wanted, -lim, lim);
                rb.AddTorque(upV * (want - yawRate) * rb.inertiaTensor.y * 8f, ForceMode.Force);
            }
            else if (LegacySteer)
            {
                if (!hb && Mathf.Abs(vLong) > 4 && Mathf.Abs(err) > .25f) rb.AddTorque(-upV * err * rb.mass * escGain, ForceMode.Force);
            }
            else if (!Locked && Mathf.Abs(vLong) > 4)
            {   // ESC (2026-12-07): the yaw the tyres can actually carry is at most mu·g / v; past a small dead band the
                // excess yaw is damped (time constant ~0.2 s, arcade ~0.12 s) with at most the yaw moment that braking
                // single wheels gives (≈ ¼ of mu·m·g at half the track). The old one (mass × 1.2 per rad/s, ~0.1 rad/s²)
                // was too weak to notice. It stays on with the handbrake, as a real ESC does.
                float cap = Mu * 9.81f / Mathf.Abs(vLong);
                float target = Mathf.Clamp(wanted, -cap, cap), e = yawRate - target;
                float dead = .04f;
                if (Mathf.Abs(e) > dead)
                {
                    float iy = rb.inertiaTensor.y, k = ArcadeAssist ? 8f : 5f;
                    float tq = Mathf.Clamp((Mathf.Abs(e) - dead) * iy * k, 0, .25f * Mu * rb.mass * 9.81f * S.Track * .5f);
                    rb.AddTorque(-upV * Mathf.Sign(e) * tq, ForceMode.Force);
                }
            }

            Slide = Mathf.Lerp(Slide, Mathf.Clamp01((maxRearLat - 1.2f) / 3f), dt * 8f);
            Braking = brakeIn > 0 || hb;
        }

        /// <summary>Place the bus at rest (tests, respawn).</summary>
        public void Teleport(float x, float z, float heading)
        {
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            var p = new Vector3(x, .05f, z); var r = Quaternion.Euler(0, heading * Mathf.Rad2Deg, 0);
            rb.position = p; rb.rotation = r; transform.SetPositionAndRotation(p, r);
            Gear = 1; Rpm = S.IdleRpm; Throttle = 0; steerSmooth = 0; Steer = 0; Lean = 0;
            ReadState();
        }

        public float YawRate => rb ? Vector3.Dot(rb.angularVelocity, transform.up) : 0;

        /// <summary>Tests: rolling straight ahead at v m/s right away (gear picked for that speed).</summary>
        public void TestLaunch(float v)
        {
            rb.linearVelocity = transform.forward * v;
            if (S.Bike || S.Gears == null) return;
            float wheelRpm = v / S.WheelR * 60f / (2 * Mathf.PI);
            Gear = S.Gears.Length;
            for (int g = 1; g <= S.Gears.Length; g++) if (wheelRpm * S.Gears[g - 1] * S.FinalDrive < S.UpRpm * .9f) { Gear = g; break; }
            Rpm = wheelRpm * S.Gears[Gear - 1] * S.FinalDrive; shiftTimer = 0;
        }

        static float Tanh(float x) { float e = Mathf.Exp(2 * x); return (e - 1) / (e + 1); }

        Mission missionCache;
        Mission FindAnyMission() { if (missionCache == null) missionCache = FindAnyObjectByType<Mission>(); return missionCache; }

        void ReadState()
        {
            var p = transform.position; var f = transform.forward;
            X = p.x; Z = p.z; H = Mathf.Atan2(f.x, f.z);
            var v = rb != null ? rb.linearVelocity : Vector3.zero;
            Vx = v.x; Vz = v.z; V = Vector3.Dot(v, f);
            // body attitude for camera / HUD (the rigidbody itself rolls and pitches now)
            Roll = -Mathf.Asin(Mathf.Clamp(Vector3.Dot(transform.right, Vector3.up), -1, 1));
            Pitch = Mathf.Asin(Mathf.Clamp(Vector3.Dot(f, Vector3.up), -1, 1));
        }

        void Visuals(float dt)
        {
            if (model == null) return;
            model.body.localRotation = Quaternion.identity;   // real roll/pitch comes from the rigidbody
            if (S.Bike)
            {   // lean into the corner like a rider: tan(lean) = lateral acceleration / g; upright at walking pace
                float target = Mathf.Atan(V * YawRate / 9.81f) * Mathf.Clamp01(Mathf.Abs(V) / 2.5f);
                float lim = S.LeanMaxDeg * Mathf.Deg2Rad;
                Lean = Mathf.Lerp(Lean, Mathf.Clamp(target, -lim, lim), 1f - Mathf.Exp(-dt * 7f));
                model.transform.localRotation = Quaternion.Euler(0, 0, -Lean * Mathf.Rad2Deg);   // about the ground line
            }
            for (int i = 0; i < model.wheels.Count && i < 4; i++)
            {
                var w = model.wheels[i];
                int k = WheelIndex(w.spin.name);
                var lp = w.pivot.localPosition;
                lp.y = mounts[k].y - S.RestLen + compression[k];   // wheel centre follows the suspension
                w.pivot.localPosition = lp;
                w.spin.Rotate(Vector3.right, (wheelSpin[k] - shownSpin[k]) * Mathf.Rad2Deg, Space.Self);   // keeps the imported rest rotation
                shownSpin[k] = wheelSpin[k];
                if (w.front) w.pivot.localRotation = Quaternion.Euler(0, Steer * Mathf.Rad2Deg * (S.Bike ? BusModel.BikeSteerShown : 1f), 0);
            }
            model.SetBrakeLights(Braking || Gear < 0);
            model.SetSteer(Steer);
            model.SetGauges(Mathf.Abs(V) * 3.6f, Rpm, dt);

            // skid marks + smoke from the rear wheels while sliding or under hard braking
            bool skid = Slide > .35f || (Braking && Mathf.Abs(V) > 8 && Inp.Brake);
            if (skid)
            {
                skT += dt;
                if (skT > .025f)
                {
                    skT = 0;
                    for (int i = 2; i < (S.Bike ? 3 : 4); i++)
                    {
                        var wp = transform.TransformPoint(new Vector3(mounts[i].x, 0, mounts[i].z));
                        skids.Add(wp.x, wp.z, Mathf.Atan2(Vx, Vz));
                        if (Random.value < .35f) smoke.Emit(new ParticleSystem.EmitParams { position = wp + Vector3.up * .4f, velocity = Vector3.up * .8f }, 1);
                    }
                }
            }
        }

        /// <summary>Model wheels are named Wheel_FL/FR/RL/RR; vehicle left = -x in Unity.</summary>
        static int WheelIndex(string n) => n.Contains("FL") ? 0 : n.Contains("FR") ? 1 : n.Contains("RL") ? 2 : n.EndsWith("_F") ? 0 : n.EndsWith("_R") ? 2 : 3;   // scooter: Wheel_F / Wheel_R

        void OnCollisionEnter(Collision c)
        {
            float rel = c.relativeVelocity.magnitude;
            var tag = c.collider.GetComponentInParent<TrafficCarRef>();
            if (tag != null) { tag.car.stun = 1.5f; tag.car.v = 0; }
            if (rel > 6) { Hud.Toast("Dikkat! Çarptın.", urgent: true); LastImpact = rel; Crashed?.Invoke(rel); }
        }
    }

    /// <summary>Links a traffic car's collider back to its simulation record.</summary>
    public class TrafficCarRef : MonoBehaviour { public Traffic.Car car; }
}
