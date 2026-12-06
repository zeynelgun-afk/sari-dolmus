using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Everything that differs between the drivable vehicles: the Blender model, physics data, and the body-space
    /// positions other systems attach things at (windscreen rain layer, indicator lamps, headlights, route board,
    /// door, collision box). Body space = the bus root (Unity: +Z forward, +X right, y up from the road).
    /// J10: the values the game used before (2026-11-29). e-JEST: Karsan e-JEST catalogue (Zeynel's PDF,
    /// "e-jest-catalog-15-6-26-tr"): 5.845 × 2.055 × 2.85 m, wheelbase 3.75, overhangs 1.20 / 0.895,
    /// 135 kW / 290 Nm BMW motor, single speed, 70 km/h, turning radius 6.99 m, 215/75 R16C, GVW 5.0–5.2 t.
    /// The model is blender/make_ejest.py; positions here must follow it.
    /// </summary>
    public sealed class VehicleSpec
    {
        public int Id; public string Model, Name;
        public bool Electric;
        // physics
        public float EmptyMass, WheelBase, Track, WheelR, FrontZ, RearZ, MaxSteerDeg, FinalDrive, DriveEff = .9f;
        public float[] Gears; public float ReverseGear, IdleRpm, CutRpm, UpRpm, DownRpm, PeakTorque;
        public float CdA, SpringK, DamperC, RestLen = .30f, AntiRoll, MaxBrakeForce;
        public System.Func<float, float> Torque;
        public Vector3 ColCenter, ColSize;
        // pedestrian hit box (local) and the walk-round point ahead of the nose
        public float HitHalfX, HitRearZ, HitFrontZ, AroundAhead, AroundSide;
        // door: centre z, slide (out, back) when open
        public float DoorZ, DoorOut = .12f, DoorBack = -1.1f;
        // windscreen outer face: z(y) = WsZ0 - (y - WsY0) * tan(WsLean); glass from WsY0 to WsY1, WsWidth wide
        public float WsLean, WsY0, WsY1, WsWidth, WsZ0; public float[] WiperX; public float WiperLen;
        // things mounted behind / on the glass (y from the road)
        public Vector3 Board, Fringe, Sticker, CabinLight; public float BoardTilt = -12f;
        // indicator lamps (x = +right side, mirrored for the left) and their sizes; headlight spot position
        public Vector3 IndFront, IndFrontSize, IndSide, IndSideSize, IndRear, IndRearSize, Headlight;
        public float GaugeMaxKmh, GaugeMaxRpm;
        public Color FactoryPaint;
        // mirrors (Vehicle/Mirrors.cs): glass centre (y from the road) and glass size (w, h) of the interior rear-view
        // mirror and of the right outside mirror (behind the model's "Mirror" head; the left one is mirrored). The
        // glass is angled towards Eye_Driver. The interior mirror hangs on an arm from MirrorCentreMount (the model's
        // "RearViewMirror" box under the roof, covered by a mount block): ahead of the driver and only ~12–18° up, in
        // the normal driving view (on the box itself it was 51° right / 39° up, off screen, 2026-12-06).
        // MirrorSideSkirt: the outside mirror's housing reaches this far below the glass (covers the model's head).
        public Vector3 MirrorCentre, MirrorCentreMount, MirrorSide; public Vector2 MirrorCentreSize, MirrorSideSize; public float MirrorSideSkirt;

        public static readonly VehicleSpec J10 = new VehicleSpec
        {
            Id = 0, Model = "Dolmus", Name = "Karsan J10",
            EmptyMass = 2700f, WheelBase = 4.325f, Track = 1.76f, WheelR = .42f, FrontZ = 2.35f, RearZ = -2.05f, MaxSteerDeg = 33f,
            FinalDrive = 4.18f, Gears = new[] { 5.375f, 2.79f, 1.67f, 1.0f, .79f }, ReverseGear = -5.0f,
            IdleRpm = 750, CutRpm = 4000, UpRpm = 3200, DownRpm = 1200, PeakTorque = 240f,
            CdA = .45f * 4.3f, SpringK = 62000f, DamperC = 5200f, AntiRoll = 22000f, MaxBrakeForce = 26000f,
            Torque = J10Torque,
            ColCenter = new Vector3(0, 1.55f, -.15f), ColSize = new Vector3(2.0f, 2.2f, 6.8f),
            HitHalfX = 1.25f, HitRearZ = -3.7f, HitFrontZ = 3.4f, AroundAhead = 4.0f, AroundSide = 1.9f,
            DoorZ = -.15f,
            WsLean = 14.74f, WsY0 = 1.67f, WsY1 = 2.52f, WsWidth = 1.7f, WsZ0 = 3.067f - (1.67f - 1.625f) * (.25f / .95f),
            WiperX = new[] { -.72f, -.02f }, WiperLen = .74f,
            Board = new Vector3(0, 2.36f, 2.74f), Fringe = new Vector3(0, 2.50f, 2.775f), Sticker = new Vector3(0, 2.36f, -3.562f),
            CabinLight = new Vector3(0, 2.55f, -.8f),
            IndFront = new Vector3(.68f, .88f, 3.131f), IndFrontSize = new Vector3(.31f, .075f, .006f),
            IndSide = new Vector3(1.028f, .92f, 2.88f), IndSideSize = new Vector3(.006f, .055f, .125f),
            IndRear = new Vector3(.87f, 1.0f, -3.603f), IndRearSize = new Vector3(.135f, .185f, .006f),
            Headlight = new Vector3(.68f, 1.05f, 3.2f),
            GaugeMaxKmh = 200f, GaugeMaxRpm = 5000f,
            FactoryPaint = MatLib.Hex(0xf2f2ef),
            // make_dolmus.py: RearViewMirror box (0, 2.48, 1.56 + CAB_DZ 0.45) 0.28 × 0.08 × 0.02; Mirror head
            // (±1.24, 1.7, 2.72) 0.08 × 0.5 × 0.22 with the chrome MirrorGlass fin (y 1.48–1.92) reaching back to z 2.515.
            // The glass sits in the head's upper part: at y 1.70 the cab door hid the right mirror from the driver's
            // eye (sight line meets the door at y ≈ 1.73, window sill 1.72); the housing skirt covers the rest of the fin.
            // The interior glass hangs 0.4 m ahead of the box, low enough that the nazar boncuğu hanging from the box
            // (y 2.22–2.29 at z 2.01) stays out of its picture (its view runs back at y ≈ 2.14 there).
            MirrorCentre = new Vector3(0, 2.16f, 2.42f), MirrorCentreMount = new Vector3(0, 2.48f, 2.01f), MirrorCentreSize = new Vector2(.30f, .085f),
            MirrorSide = new Vector3(1.24f, 1.84f, 2.48f), MirrorSideSize = new Vector2(.22f, .33f), MirrorSideSkirt = .2f,
        };

        // e-JEST: single reduction so that the 8000 rpm motor limit is the 70 km/h top speed:
        // 70 km/h = 19.44 m/s → 53.3 rad/s at r 0.365 → ×15.7 = 837 rad/s ≈ 8000 rpm
        public static readonly VehicleSpec EJest = new VehicleSpec
        {
            Id = 1, Model = "EJest", Name = "Karsan e-JEST", Electric = true,
            // curb weight not in the catalogue: GVW 5.0–5.2 t minus 20 passengers ≈ 3.65 t (est.)
            EmptyMass = 3650f, WheelBase = 3.75f, Track = 1.74f, WheelR = .365f, FrontZ = 1.725f, RearZ = -2.025f,
            MaxSteerDeg = 34f,   // turning radius 6.99 m with a 3.75 m wheelbase ≈ 32–34°
            FinalDrive = 15.7f, Gears = new[] { 1f }, ReverseGear = -1f,
            IdleRpm = 0, CutRpm = 8000, UpRpm = 99999, DownRpm = 0, PeakTorque = 290f,
            CdA = .40f * 4.8f, SpringK = 84000f, DamperC = 7000f, AntiRoll = 30000f, MaxBrakeForce = 35000f,
            Torque = EJestTorque,
            ColCenter = new Vector3(0, 1.47f, 0f), ColSize = new Vector3(2.06f, 2.3f, 5.85f),
            HitHalfX = 1.28f, HitRearZ = -3.05f, HitFrontZ = 3.05f, AroundAhead = 3.6f, AroundSide = 1.95f,
            DoorZ = -.76f, DoorOut = .12f, DoorBack = -1.4f,
            WsLean = 17.5f, WsY0 = 1.30f, WsY1 = 2.42f, WsWidth = 1.86f, WsZ0 = 2.862f,
            WiperX = new[] { -.80f, .02f }, WiperLen = .80f,
            Board = new Vector3(0, 2.28f, 2.42f), Fringe = new Vector3(0, 2.40f, 2.45f), Sticker = new Vector3(0, 2.05f, -2.935f),
            CabinLight = new Vector3(0, 2.45f, -.5f),
            IndFront = new Vector3(.74f, .80f, 2.94f), IndFrontSize = new Vector3(.22f, .06f, .006f),
            IndSide = new Vector3(1.035f, .80f, 2.35f), IndSideSize = new Vector3(.006f, .05f, .12f),
            IndRear = new Vector3(.86f, 1.05f, -2.935f), IndRearSize = new Vector3(.12f, .16f, .006f),
            Headlight = new Vector3(.72f, 1.02f, 2.95f),
            GaugeMaxKmh = 100f, GaugeMaxRpm = 8000f,
            FactoryPaint = MatLib.Hex(0x2f6fc4),
            // make_ejest.py: RearViewMirror box (0, 2.40, ws_outer_z(2.4) - 0.2 = 2.315) 0.3 × 0.08 × 0.02; Mirror head
            // (±1.27, 1.95, 2.66) 0.06 × 0.34 × 0.2 (no glass part in the model)
            MirrorCentre = new Vector3(0, 2.17f, 2.30f), MirrorCentreMount = new Vector3(0, 2.40f, 2.315f), MirrorCentreSize = new Vector2(.30f, .085f),
            MirrorSide = new Vector3(1.27f, 1.95f, 2.52f), MirrorSideSize = new Vector2(.20f, .30f),
        };

        public static readonly VehicleSpec[] All = { J10, EJest };
        public static VehicleSpec Current = J10;
        public static VehicleSpec ById(int id) => id >= 0 && id < All.Length ? All[id] : J10;

        /// <summary>J10 2.3 L: 240 Nm (plateau 1800–2600 rpm, est.), 71 kW @ 3600 rpm (≈ 188 Nm), cut ~4000.</summary>
        static float J10Torque(float rpm)
        {
            if (rpm < 1000) return Mathf.Lerp(120, 175, Mathf.InverseLerp(700, 1000, rpm));
            if (rpm < 1800) return Mathf.Lerp(175, 240, Mathf.InverseLerp(1000, 1800, rpm));
            if (rpm < 2600) return 240;
            if (rpm < 3600) return Mathf.Lerp(240, 188, Mathf.InverseLerp(2600, 3600, rpm));
            return Mathf.Lerp(188, 130, Mathf.InverseLerp(3600, 4000, rpm));
        }

        /// <summary>Electric motor: full 290 Nm from standstill up to the 135 kW corner (~4450 rpm), then constant power.</summary>
        static float EJestTorque(float rpm)
        {
            float w = Mathf.Max(1f, rpm * 2f * Mathf.PI / 60f);
            return Mathf.Min(290f, 135000f / w);
        }

        public float WsOuterZ(float y) => WsZ0 - (y - WsY0) * Mathf.Tan(WsLean * Mathf.Deg2Rad);
    }
}
