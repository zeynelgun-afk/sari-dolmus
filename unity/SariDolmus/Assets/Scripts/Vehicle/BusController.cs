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
        public static bool ArcadeAssist;   // Y key: more grip, stronger ESC

        // ---- shop upgrades (set by Shop.ApplyPerformance; 1/0 = factory) ----
        public float TorqueMul = 1f;       // ECU remap
        public float GripAdd = 0f;         // added to the tyre friction coefficient
        public float WetLoss = .25f;       // fraction of grip lost on a fully wet road
        public float BrakeMul = 1f;        // pads/discs: more clamping force (ABS still caps at the grip limit)
        public float AntiRollMul = 1f, DamperMul = 1f;   // stiffer bars + dampers: less body roll, same ride height

        // ---- vehicle data (Karsan J10 class) ----
        const float EmptyMass = 2700f, PassengerMass = 75f;              // J10 curb weight 2634–2749 kg
        // physics follows the visible Blender wheel (r 0.42 m) and its axle positions; the model's wheelbase is
        // ~0.5 m longer than the J10 long version (3.86 m)
        const float WheelBase = 4.325f, Track = 1.76f, WheelR = .42f;
        const float FrontZ = 2.35f, RearZ = -2.05f;                      // wheel positions in the model (sum = wheelbase-ish)
        const float MaxSteerDeg = 33f;
        const float FinalDrive = 4.18f, DriveEff = .9f;                  // (est.)
        static readonly float[] Gears = { 5.375f, 2.79f, 1.67f, 1.0f, .79f };   // light-truck 5-speed (est.)
        const float ReverseGear = -5.0f;
        const float IdleRpm = 750, CutRpm = 4000, UpRpm = 3200, DownRpm = 1200;
        const float PeakTorque = 240f;                                   // Nm, for EngineLoad
        // flat-fronted box: Cd ~0.45 (est.) x 1.95 m x 2.47 m frontal area (~0.9 fill)
        const float CdA = .45f * 4.3f, AirRho = 1.2f, RollRes = .012f;
        const float SpringK = 62000f, DamperC = 5200f, RestLen = .30f, AntiRoll = 22000f;
        const float MaxBrakeForce = 26000f;   // total, ≈ 0.75 g at 3.5 t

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
        public float Mass => rb ? rb.mass : EmptyMass;

        public void Init(float x, float z)
        {
            model = BusModel.Create(transform);
            transform.SetPositionAndRotation(new Vector3(x, .05f, z), Quaternion.identity);
            rb = gameObject.AddComponent<Rigidbody>();
            rb.mass = EmptyMass;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearDamping = 0; rb.angularDamping = .05f;
            var col = gameObject.AddComponent<BoxCollider>();
            col.center = new Vector3(0, 1.55f, -.15f);    // flat nose: body z -3.55 .. +3.29 (bumper)
            col.size = new Vector3(2.0f, 2.2f, 6.8f);
            var pm = new PhysicsMaterial("BusBody") { dynamicFriction = .3f, staticFriction = .3f, bounciness = .1f, frictionCombine = PhysicsMaterialCombine.Minimum };
            col.sharedMaterial = pm;
            rb.ResetInertiaTensor();
            rb.centerOfMass = new Vector3(0, .9f, .1f);    // CoG ≈ 0.9 m (est.), slightly forward (engine)
            float hx = Track / 2;
            mounts[0] = new Vector3(-hx, WheelR + RestLen * .6f, FrontZ); mounts[1] = new Vector3(hx, WheelR + RestLen * .6f, FrontZ);
            mounts[2] = new Vector3(-hx, WheelR + RestLen * .6f, RearZ); mounts[3] = new Vector3(hx, WheelR + RestLen * .6f, RearZ);
            skids = SkidMarks.Create(transform.parent);
            smoke = Fx.Smoke(transform.parent);
            ReadState();
        }

        /// <summary>Per-frame: input smoothing and visuals. Physics runs in FixedUpdate.</summary>
        public void Tick(float dt)
        {
            if (dt <= 0) return;
            float steerIn = Locked || !InputEnabled ? 0 : ((Inp.Right ? 1 : 0) - (Inp.Left ? 1 : 0));
            // speed-sensitive steering rate & range (heavy van: slower at speed)
            float speed = Mathf.Abs(V);
            float range = Mathf.Lerp(1f, .35f, Mathf.InverseLerp(5, 30, speed));
            steerSmooth = Mathf.MoveTowards(steerSmooth, steerIn * range, dt * (steerIn == 0 ? 3.5f : 2.2f));
            Steer = steerSmooth * MaxSteerDeg * Mathf.Deg2Rad;
            ReadState();
            Visuals(dt);
        }

        void FixedUpdate()
        {
            if (rb == null) return;
            float dt = Time.fixedDeltaTime;
            bool up = InputEnabled && Inp.Up && !Locked;
            bool dn = InputEnabled && Inp.Down && !Locked;
            bool hb = (InputEnabled && Inp.Brake) || Locked;
            rb.mass = EmptyMass + (FindAnyMission()?.Aboard ?? 0) * PassengerMass;

            var fwd = transform.forward; var right = transform.right; var upV = transform.up;
            float vLong = Vector3.Dot(rb.linearVelocity, fwd);

            // ---- gear selection: S held near standstill engages reverse, W drives forward ----
            if (Gear > 0 && dn && vLong < .5f) Gear = -1;
            else if (Gear < 0 && up && vLong > -.5f) Gear = 1;
            float throttle = Gear > 0 ? (up ? 1 : 0) : (dn ? 1 : 0);
            float brakeIn = Gear > 0 ? (dn ? 1 : 0) : (up ? 1 : 0);
            Throttle = Mathf.MoveTowards(Throttle, throttle, dt * 3f);

            // ---- engine & gearbox (automatic) ----
            float rearSpin = Mathf.Abs(vLong) / WheelR;                       // rad/s, no wheelspin model
            float ratio = Gear > 0 ? Gears[Gear - 1] : ReverseGear;
            float wheelRpm = rearSpin * 60f / (2 * Mathf.PI);
            float targetRpm = Mathf.Max(IdleRpm + Throttle * 900f * Mathf.Clamp01(1 - rearSpin / 3f), wheelRpm * Mathf.Abs(ratio) * FinalDrive);
            Rpm = Mathf.Lerp(Rpm, Mathf.Min(targetRpm, CutRpm + 100), dt * 10f);
            shiftTimer -= dt;
            if (Gear > 0 && shiftTimer <= 0)
            {
                float up_ = Throttle > .5f ? UpRpm : 2100f;
                if (Rpm > up_ && Gear < Gears.Length) { Gear++; shiftTimer = .45f; }
                else if (Rpm < DownRpm && Gear > 1) { Gear--; shiftTimer = .35f; }
            }
            float engineTorque = TorqueCurve(Rpm) * TorqueMul * Throttle * (shiftTimer > .25f ? .25f : 1f) * (Rpm > CutRpm ? 0 : 1);
            float driveForce = engineTorque * ratio * FinalDrive * DriveEff / WheelR;   // total at the rear axle
            EngineLoad = Mathf.Clamp01(engineTorque / PeakTorque);

            // ---- suspension ----
            var load = loadBuf;   // reused buffer: FixedUpdate runs 100x/s, no per-step garbage
            for (int i = 0; i < 4; i++)
            {
                var origin = transform.TransformPoint(mounts[i]);
                float maxLen = RestLen + WheelR;
                if (Physics.Raycast(origin, -upV, out var hit, maxLen + .25f, ~0, QueryTriggerInteraction.Ignore) && hit.collider.attachedRigidbody != rb)
                {
                    grounded[i] = true;
                    lastCompression[i] = compression[i];
                    compression[i] = Mathf.Clamp(maxLen - hit.distance, 0, RestLen);
                    float vel = (compression[i] - lastCompression[i]) / dt;
                    load[i] = Mathf.Max(0, SpringK * compression[i] + DamperC * DamperMul * vel);
                }
                else { grounded[i] = false; compression[i] = Mathf.MoveTowards(compression[i], 0, dt); load[i] = 0; }
            }
            // anti-roll bars (front pair 0/1, rear pair 2/3)
            for (int a = 0; a < 2; a++)
            {
                int l = a * 2, r = l + 1;
                float diff = (compression[l] - compression[r]) * AntiRoll * AntiRollMul * (a == 0 ? 1.1f : .9f);
                if (grounded[l]) load[l] += diff;
                if (grounded[r]) load[r] -= diff;
            }

            // ---- tyres ----
            // dry asphalt, van tyres (est.); wet roads lose ~25 % grip
            float wet = Atmosphere.Current != null ? Atmosphere.Current.wetness : 0;
            float snow = Atmosphere.Current != null ? Atmosphere.Current.snow : 0;
            // packed snow takes about twice the wet-road loss (stock tyres: −50 %; shop tyres L3: −30 %)
            float mu = ((ArcadeAssist ? 1.1f : .85f) + GripAdd) * (1 - WetLoss * wet) * (1 - Mathf.Min(.6f, WetLoss * 2f) * snow);
            float steerL = Steer, steerR = Steer;
            if (Mathf.Abs(Steer) > 1e-3f)   // Ackermann: inner wheel turns more
            {
                float R = WheelBase / Mathf.Tan(Mathf.Abs(Steer));
                float inner = Mathf.Atan(WheelBase / (R - Track / 2)), outer = Mathf.Atan(WheelBase / (R + Track / 2));
                if (Steer > 0) { steerR = inner; steerL = outer; } else { steerL = -inner; steerR = -outer; }
            }
            float maxRearLat = 0;
            for (int i = 0; i < 4; i++)
            {
                if (!grounded[i]) continue;
                var p = transform.TransformPoint(mounts[i] - new Vector3(0, RestLen + WheelR - compression[i], 0));
                rb.AddForceAtPosition(upV * load[i], transform.TransformPoint(mounts[i]));
                bool front = i < 2;
                float sa = front ? (i == 0 ? steerL : steerR) : 0;
                var wFwd = Quaternion.AngleAxis(sa * Mathf.Rad2Deg, upV) * fwd;
                var wRight = Vector3.Cross(upV, wFwd);
                var pv = rb.GetPointVelocity(p);
                float vl = Vector3.Dot(pv, wFwd), vt = Vector3.Dot(pv, wRight);
                float fz = Mathf.Max(load[i], 0);
                float grip = mu * fz;
                bool handbrake = hb && !front && !Locked;
                if (handbrake) grip *= .55f;

                // lateral: brush-like saturation on slip angle
                // small floor on |vl| keeps standstill stable without killing low-speed steering
                float alpha = Mathf.Atan2(vt, Mathf.Abs(vl) + .35f);
                float fy = -grip * Tanh(alpha * 9f);

                // longitudinal: drive (rear), brakes (all, ABS caps at the grip limit), rolling resistance
                float fx = 0;
                if (!front) fx += driveForce / 2f;
                float brake = brakeIn * MaxBrakeForce * BrakeMul * (front ? .32f : .18f) + (Locked ? 4000f : 0);
                if (handbrake) brake += 6000f;
                float brakeF = Mathf.Min(brake, handbrake ? grip : grip * .95f);   // ABS: never past the limit
                if (Mathf.Abs(vl) > .2f) fx -= Mathf.Sign(vl) * brakeF;
                else if (brake > 0 && Mathf.Abs(throttle) < .1f) fx -= vl * fz * .8f;  // hold still
                fx -= vl * fz * RollRes * .05f;

                // friction circle
                float mag = Mathf.Sqrt(fx * fx + fy * fy);
                if (mag > grip && mag > 1e-3f) { fx *= grip / mag; fy *= grip / mag; }
                rb.AddForceAtPosition(wFwd * fx + wRight * fy, p);
                if (!front) maxRearLat = Mathf.Max(maxRearLat, Mathf.Abs(vt));
                wheelSpin[i] += vl / WheelR * dt;
            }

            // ---- aero + rolling resistance (body) ----
            var v = rb.linearVelocity;
            rb.AddForce(-v * v.magnitude * .5f * AirRho * CdA);
            rb.AddForce(-v.normalized * rb.mass * 9.81f * RollRes * Mathf.Clamp01(v.magnitude));

            // ---- ESC: counter yaw when yaw rate exceeds what the steering asks for ----
            float yawRate = Vector3.Dot(rb.angularVelocity, upV);
            float wanted = vLong * Mathf.Tan(Steer) / WheelBase;
            float err = yawRate - wanted;
            float escGain = ArcadeAssist ? 2.5f : 1.2f;
            if (!hb && Mathf.Abs(vLong) > 4 && Mathf.Abs(err) > .25f)
                rb.AddTorque(-upV * err * rb.mass * escGain, ForceMode.Force);

            Slide = Mathf.Lerp(Slide, Mathf.Clamp01((maxRearLat - 1.2f) / 3f), dt * 8f);
            Braking = brakeIn > 0 || hb;
        }

        /// <summary>Place the bus at rest (tests, respawn).</summary>
        public void Teleport(float x, float z, float heading)
        {
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            var p = new Vector3(x, .05f, z); var r = Quaternion.Euler(0, heading * Mathf.Rad2Deg, 0);
            rb.position = p; rb.rotation = r; transform.SetPositionAndRotation(p, r);
            Gear = 1; Rpm = IdleRpm; Throttle = 0; steerSmooth = 0; Steer = 0;
            ReadState();
        }

        public float YawRate => rb ? Vector3.Dot(rb.angularVelocity, transform.up) : 0;

        static float Tanh(float x) { float e = Mathf.Exp(2 * x); return (e - 1) / (e + 1); }

        /// <summary>J10 2.3 L: 240 Nm (plateau 1800–2600 rpm, est.), 71 kW @ 3600 rpm (≈ 188 Nm), cut ~4000.</summary>
        static float TorqueCurve(float rpm)
        {
            if (rpm < 1000) return Mathf.Lerp(120, 175, Mathf.InverseLerp(700, 1000, rpm));
            if (rpm < 1800) return Mathf.Lerp(175, 240, Mathf.InverseLerp(1000, 1800, rpm));
            if (rpm < 2600) return 240;
            if (rpm < 3600) return Mathf.Lerp(240, 188, Mathf.InverseLerp(2600, 3600, rpm));
            return Mathf.Lerp(188, 130, Mathf.InverseLerp(3600, 4000, rpm));
        }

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
            for (int i = 0; i < model.wheels.Count && i < 4; i++)
            {
                var w = model.wheels[i];
                int k = WheelIndex(w.spin.name);
                var lp = w.pivot.localPosition;
                lp.y = mounts[k].y - RestLen + compression[k];   // wheel centre follows the suspension
                w.pivot.localPosition = lp;
                w.spin.Rotate(Vector3.right, (wheelSpin[k] - shownSpin[k]) * Mathf.Rad2Deg, Space.Self);   // keeps the imported rest rotation
                shownSpin[k] = wheelSpin[k];
                if (w.front) w.pivot.localRotation = Quaternion.Euler(0, Steer * Mathf.Rad2Deg, 0);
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
                    for (int i = 2; i < 4; i++)
                    {
                        var wp = transform.TransformPoint(new Vector3(mounts[i].x, 0, mounts[i].z));
                        skids.Add(wp.x, wp.z, Mathf.Atan2(Vx, Vz));
                        if (Random.value < .35f) smoke.Emit(new ParticleSystem.EmitParams { position = wp + Vector3.up * .4f, velocity = Vector3.up * .8f }, 1);
                    }
                }
            }
        }

        /// <summary>Model wheels are named Wheel_FL/FR/RL/RR; vehicle left = -x in Unity.</summary>
        static int WheelIndex(string n) => n.Contains("FL") ? 0 : n.Contains("FR") ? 1 : n.Contains("RL") ? 2 : 3;

        void OnCollisionEnter(Collision c)
        {
            float rel = c.relativeVelocity.magnitude;
            var tag = c.collider.GetComponentInParent<TrafficCarRef>();
            if (tag != null) { tag.car.stun = 1.5f; tag.car.v = 0; }
            if (rel > 6) { Hud.Toast("Dikkat! Çarptın."); LastImpact = rel; }
        }
    }

    /// <summary>Links a traffic car's collider back to its simulation record.</summary>
    public class TrafficCarRef : MonoBehaviour { public Traffic.Car car; }
}
