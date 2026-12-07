using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// The driver's forearms and hands in the cab view (2026-12-07, "içeriden bakarken şoförün eli direksiyonda olsun").
    /// Model: Resources/Models/DriverArms (blender/make_driver_arms.py: Quaternius CC0 body posed with the "Driving_Loop"
    /// clip, arms only, shirt sleeves). Only in the driver's-seat camera; layer 29, which the mirror cameras skip.
    /// Each frame both upper-arm bones are put at the shoulders (fixed to Eye_Driver) and a two-bone IK bends the arm so
    /// the fist closes on the rim at its grip angle; the grip turns with the wheel. Past a comfortable range a hand lets
    /// go and takes the rim again further back (hand over hand). Q / E / F: the left hand reaches for the indicator
    /// stalk; H: the right hand presses the hub. Works for both vehicles (rim radius 0.19 m, column axis from BusModel).
    /// </summary>
    public class DriverArms : MonoBehaviour
    {
        public const int Layer = 29;
        const float RimR = .19f;
        static readonly Vector3 ColumnAxis = new Vector3(0, .42f, -.9f).normalized;   // BusModel.ColumnAxis (towards the driver)
        static readonly string[] Finger = { "index", "middle", "ring", "pinky" };

        class Arm
        {
            public int side;                    // -1 left, +1 right
            public Transform upper, lower, hand;
            public Quaternion upperRest, lowerRest, handRest;
            public float l1, l2;
            // the fist at rest, in arms-root space: hole centre, wrist offset, frame (fist axis, back of hand)
            public Vector3 grip0, wrist0, axis0, back0; public Quaternion handRot0;
            public float grip;                   // grip angle on the rim, in wheel coordinates (deg, clockwise from 12)
            public float baseDeg;                // where it takes the rim again after letting go (screen angle)
            public float moveT = 1;              // 0..1 while moving to a new grip
            public Vector3 fromPos; public Quaternion fromRot;
            public float reach, reachTarget;     // 0 = on the rim, 1 = at the stalk / hub
            public Vector3 lastPos; public Quaternion lastRot;
        }

        BusController bus; BusModel model; Game game;
        Transform root;
        readonly Arm[] arms = new Arm[2];
        float reachTimer, hornTimer;
        public bool Ready { get; private set; }
        /// <summary>Tests: the reach poses held regardless of keys (0 none, 1 stalk, 2 horn).</summary>
        public int TestPose = -1;

        public static DriverArms Create(Game g, BusController b)
        {
            var prefab = Resources.Load<GameObject>("Models/DriverArms");
            if (prefab == null || b.model == null || b.model.steeringWheel == null || b.model.eyeDriver == null) return null;
            var go = new GameObject("DriverArms");
            go.transform.SetParent(b.model.body, false);
            var a = go.AddComponent<DriverArms>();
            a.game = g; a.bus = b; a.model = b.model;
            a.Build(prefab);
            return a;
        }

        static Transform Find(Transform t, string n)
        {
            if (t.name == n) return t;
            foreach (Transform c in t) { var r = Find(c, n); if (r != null) return r; }
            return null;
        }

        void Build(GameObject prefab)
        {
            var inst = Instantiate(prefab, transform);
            inst.name = "Model";
            root = inst.transform;
            var skin = MatLib.Make(MatLib.Hex(0xc8946e), .32f);
            var sleeve = MatLib.Make(MatLib.Hex(0xdbe3ec), .12f);
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = mats[i] != null && mats[i].name.ToLower().Contains("sleeve") ? sleeve : skin;
                r.sharedMaterials = mats;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (r is SkinnedMeshRenderer sm) sm.updateWhenOffscreen = true;
            }
            foreach (var t in inst.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;

            for (int k = 0; k < 2; k++)
            {
                string s = k == 0 ? "_l" : "_r";
                var a = new Arm { side = k == 0 ? -1 : 1 };
                a.upper = Find(root, "upperarm" + s); a.lower = Find(root, "lowerarm" + s); a.hand = Find(root, "hand" + s);
                if (a.upper == null || a.lower == null || a.hand == null) { Debug.LogWarning("[SariDolmus] DriverArms: bones missing"); return; }
                a.upperRest = a.upper.localRotation; a.lowerRest = a.lower.localRotation; a.handRest = a.hand.localRotation;
                a.l1 = Vector3.Distance(a.upper.position, a.lower.position);
                a.l2 = Vector3.Distance(a.lower.position, a.hand.position);
                // the fist's hole: between the knuckles and the curled finger tips
                Vector3 c = Vector3.zero; int n = 0;
                foreach (var f in Finger)
                    foreach (var j in new[] { "_01", "_03" })
                    { var b = Find(a.hand, f + j + s); if (b != null) { c += b.position; n++; } }
                c /= Mathf.Max(1, n);
                var idx = Find(a.hand, "index_01" + s); var pky = Find(a.hand, "pinky_01" + s);
                var ax = (idx.position - pky.position).normalized;
                var bk = Vector3.ProjectOnPlane(a.hand.position - c, ax).normalized;
                a.grip0 = root.InverseTransformPoint(c); a.wrist0 = root.InverseTransformPoint(a.hand.position);
                a.axis0 = root.InverseTransformDirection(ax); a.back0 = root.InverseTransformDirection(bk);
                a.handRot0 = Quaternion.Inverse(root.rotation) * a.hand.rotation;
                a.baseDeg = a.side * 62f;
                a.grip = a.baseDeg;
                arms[k] = a;
            }
            Ready = true;
        }

        /// <summary>Tests (PerfBench A/B): no arms at all.</summary>
        public static bool TestOff;
        public void SetVisible(bool v) { v &= !TestOff; if (gameObject.activeSelf != v) gameObject.SetActive(v); }

        // wheel frame in world space
        Vector3 hub, ax, up, right; float wheelDeg;

        void WheelFrame()
        {
            var sw = model.steeringWheel; var p = sw.parent;
            hub = sw.position;
            ax = p.TransformDirection(ColumnAxis).normalized;
            up = Vector3.ProjectOnPlane(p.up, ax).normalized;
            right = Vector3.Cross(ax, up);
            wheelDeg = bus.Steer * Mathf.Rad2Deg * 8f;   // BusModel.SetSteer: ~8:1, clockwise for a right turn
        }

        Vector3 Rim(float deg, float r = RimR) { float a = deg * Mathf.Deg2Rad; return hub + (up * Mathf.Cos(a) + right * Mathf.Sin(a)) * r; }
        Vector3 Tangent(float deg) { float a = deg * Mathf.Deg2Rad; return -up * Mathf.Sin(a) + right * Mathf.Cos(a); }
        Vector3 Outward(float deg) { float a = deg * Mathf.Deg2Rad; return up * Mathf.Cos(a) + right * Mathf.Sin(a); }

        /// <summary>Hand pose (wrist position, hand rotation) that puts the fist's hole at `at` with its axis along
        /// `axisW` and the back of the hand towards `backW`.</summary>
        void FistAt(Arm a, Vector3 at, Vector3 axisW, Vector3 backW, out Vector3 wrist, out Quaternion rot)
        {
            var f0 = Quaternion.LookRotation(root.TransformDirection(a.axis0), root.TransformDirection(a.back0));
            var f1 = Quaternion.LookRotation(axisW, Vector3.ProjectOnPlane(backW, axisW));
            var d = f1 * Quaternion.Inverse(f0);
            wrist = at + d * (root.TransformPoint(a.wrist0) - root.TransformPoint(a.grip0));
            rot = d * (root.rotation * a.handRot0);
        }

        void GripPose(Arm a, float worldDeg, out Vector3 wrist, out Quaternion rot)
        {
            // fist axis from the little finger to the index: up the rim (thumb side up on both hands)
            var t = Tangent(worldDeg) * (a.side < 0 ? 1 : -1);
            const float beta = 32f * Mathf.Deg2Rad;   // the wrist sits behind the rim (driver side), a little outside it
            var back = ax * Mathf.Cos(beta) + Outward(worldDeg) * Mathf.Sin(beta);
            FistAt(a, Rim(worldDeg), t, back, out wrist, out rot);
        }

        void ReachPose(Arm a, out Vector3 wrist, out Quaternion rot)
        {
            if (a.side < 0)
            {   // indicator stalk: left of the column, behind the rim (towards the dash), fingers up against it
                var at = hub - right * .15f - ax * .06f - up * .03f;
                FistAt(a, at, up, ax * .7f - right * .7f, out wrist, out rot);
            }
            else
            {   // horn: the fist on the hub, knuckles forward
                var at = hub + ax * .045f + right * .01f;
                FistAt(a, at, up, ax, out wrist, out rot);
            }
        }

        void LateUpdate()
        {
            if (!Ready) return;
            float dt = Mathf.Min(.05f, Time.deltaTime);
            WheelFrame();
            bool live = game.Started && !game.Paused && !game.ShopOpen && !game.MapOpen && bus.InputEnabled;
            if (live && dt > 0)
            {
                if (Inp.SignalLeftDown || Inp.SignalRightDown || Inp.HazardDown) reachTimer = .55f;
                if (Inp.HornDown) hornTimer = .45f;
            }
            reachTimer = Mathf.Max(0, reachTimer - dt); hornTimer = Mathf.Max(0, hornTimer - dt);
            arms[0].reachTarget = TestPose == 1 || (TestPose < 0 && reachTimer > 0) ? 1 : 0;
            arms[1].reachTarget = TestPose == 2 || (TestPose < 0 && hornTimer > 0) ? 1 : 0;

            // shoulders: fixed to the eye, pushed forward if the rim would be out of reach (shoulders are off screen)
            var eye = model.DriverEye; var bt = model.body;
            for (int k = 0; k < 2; k++)
            {
                var a = arms[k];
                var sh = eye + bt.right * (.185f * a.side) - bt.up * .25f - bt.forward * .04f;
                float reachMax = (a.l1 + a.l2) * .9f;
                var gripPt = Rim(a.baseDeg);
                float d = Vector3.Distance(sh, gripPt);
                if (d > reachMax) sh += (gripPt - sh).normalized * (d - reachMax);
                Solve(a, sh, dt);
            }
        }

        void Solve(Arm a, Vector3 shoulder, float dt)
        {
            // hand over hand: keep each hand in a comfortable window on its own side
            float world = a.grip + wheelDeg;
            float lo = a.side < 0 ? -165f : -25f, hi = a.side < 0 ? 25f : 165f;
            if (a.moveT >= 1 && (world < lo || world > hi))
            {
                a.fromPos = a.lastPos; a.fromRot = a.lastRot; a.moveT = 0;
                a.grip = a.baseDeg - wheelDeg;   // take the rim again at the usual spot
                world = a.grip + wheelDeg;
            }
            GripPose(a, world, out var wrist, out var rot);
            if (a.moveT < 1)
            {
                a.moveT = Mathf.Min(1, a.moveT + dt / .24f);
                float s = Mathf.SmoothStep(0, 1, a.moveT);
                wrist = Vector3.Lerp(a.fromPos, wrist, s) + ax * (.06f * Mathf.Sin(s * Mathf.PI));   // lifted off the rim on the way
                rot = Quaternion.Slerp(a.fromRot, rot, s);
            }
            a.reach = Mathf.MoveTowards(a.reach, a.reachTarget, dt / .18f);
            if (a.reach > 0)
            {
                ReachPose(a, out var rw, out var rr);
                float s = Mathf.SmoothStep(0, 1, a.reach);
                wrist = Vector3.Lerp(wrist, rw, s) + ax * (.04f * Mathf.Sin(s * Mathf.PI));
                rot = Quaternion.Slerp(rot, rr, s);
            }
            a.lastPos = wrist; a.lastRot = rot;

            // two-bone IK from the rest pose
            a.upper.localRotation = a.upperRest; a.lower.localRotation = a.lowerRest; a.hand.localRotation = a.handRest;
            a.upper.position = shoulder;
            var toW = wrist - shoulder; float dist = toW.magnitude;
            dist = Mathf.Clamp(dist, Mathf.Abs(a.l1 - a.l2) + 1e-3f, a.l1 + a.l2 - 1e-3f);
            var dir = toW.normalized;
            var target = shoulder + dir * dist;
            // elbow down and out, a little back
            var bt = model.body;
            var pole = Vector3.ProjectOnPlane(-bt.up + bt.right * (.55f * a.side) - bt.forward * .2f, dir).normalized;
            float along = (a.l1 * a.l1 - a.l2 * a.l2 + dist * dist) / (2 * dist);
            float h = Mathf.Sqrt(Mathf.Max(0, a.l1 * a.l1 - along * along));
            var elbow = shoulder + dir * along + pole * h;
            a.upper.rotation = Quaternion.FromToRotation(a.lower.position - shoulder, elbow - shoulder) * a.upper.rotation;
            a.lower.rotation = Quaternion.FromToRotation(a.hand.position - a.lower.position, target - a.lower.position) * a.lower.rotation;
            // forearm roll: take over part of the hand's twist so the wrist does not wring
            var fore = (target - a.lower.position).normalized;
            var restRel = Quaternion.Inverse(a.lower.rotation) * a.hand.rotation;   // current relation (= rest; nothing turned it)
            var ideal = rot * Quaternion.Inverse(restRel);
            var delta = ideal * Quaternion.Inverse(a.lower.rotation);
            var twist = new Quaternion(0, 0, 0, delta.w);
            var proj = Vector3.Project(new Vector3(delta.x, delta.y, delta.z), fore);
            twist.x = proj.x; twist.y = proj.y; twist.z = proj.z;
            float mag = Mathf.Sqrt(twist.x * twist.x + twist.y * twist.y + twist.z * twist.z + twist.w * twist.w);
            if (mag > 1e-5f)
            {
                twist = new Quaternion(twist.x / mag, twist.y / mag, twist.z / mag, twist.w / mag);
                a.lower.rotation = Quaternion.Slerp(Quaternion.identity, twist, .6f) * a.lower.rotation;
            }
            a.hand.rotation = rot;
        }

        /// <summary>Tests: distance (m) from each fist's hole to the rim tube centre line, and the shoulder push.</summary>
        public string TestReport()
        {
            if (!Ready) return "not ready";
            var sb = new System.Text.StringBuilder();
            for (int k = 0; k < 2; k++)
            {
                var a = arms[k];
                var g = HoleWorld(a);
                // nearest point of the rim circle
                var v = Vector3.ProjectOnPlane(g - hub, ax); var onRim = hub + v.normalized * RimR;
                sb.Append(k == 0 ? "L" : "R").Append($" grip={a.grip + wheelDeg:F0}deg hole-to-rim={Vector3.Distance(g, onRim) * 100:F1}cm reach={a.reach:F2}; ");
            }
            return sb.ToString();
        }

        Vector3 HoleWorld(Arm a)
        {
            // the hole moves with the hand: rest offset (hand space) applied to the current hand transform
            var restHandW = root.rotation * a.handRot0; var restWrist = root.TransformPoint(a.wrist0);
            var local = Quaternion.Inverse(restHandW) * (root.TransformPoint(a.grip0) - restWrist);
            return a.hand.position + a.hand.rotation * local;
        }
    }
}
