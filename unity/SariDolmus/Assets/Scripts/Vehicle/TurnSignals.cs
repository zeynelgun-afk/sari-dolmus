using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Indicators (sinyal): Q left, E right, F hazard (dörtlü).
    /// - Amber lamps light on the body (front, side repeater, rear) over the model's lenses, bright enough for bloom;
    ///   at night a small light per side spills onto the road.
    /// - Relay tick on, tock off (synthesised), from the dashboard.
    /// - Like a real stalk the indicator cancels itself once the wheel has been turned that way and comes back.
    /// - Hazard overrides both and blinks the two sides together.
    /// </summary>
    public class TurnSignals : MonoBehaviour
    {
        public const float Period = .72f;   // ≈ 83 flashes per minute (legal range 60–120)

        public int Side { get; private set; }          // -1 left, 0 off, +1 right
        public bool Hazard { get; private set; }
        public bool Lit { get; private set; }          // the current flash phase
        public bool LeftLit => Lit && (Hazard || Side < 0);
        public bool RightLit => Lit && (Hazard || Side > 0);
        public int Flashes { get; private set; }       // tests
        public int AutoCancels { get; private set; }   // tests
        public bool Freeze;                            // tests: hold the current flash phase for a screenshot
        /// <summary>Online: lit lamps this instant (bit 0 left, bit 1 right); other drivers' copies follow it.</summary>
        public int NetState => (LeftLit ? 1 : 0) | (RightLit ? 2 : 0);

        Game game;
        BusController bus;
        float phase;
        bool armed;
        readonly Renderer[][] lamps = new Renderer[2][];   // [0] left, [1] right
        readonly Light[] spill = new Light[2];
        AudioSource src;
        AudioClip tick, tock;
        bool shownL, shownR;

        public void Init(Game g, BusController b)
        {
            game = g; bus = b;
            var body = b.model != null ? b.model.body : null;
            var sp = b.Spec;
            var built = BuildLamps(body != null ? body : transform, sp);
            float y0 = -BusModel.BodyPivotY;
            for (int i = 0; i < 2; i++)
            {
                float u = i == 0 ? -1 : 1;   // Unity +x = right (Blender JS x is the left: Unity x = -JS x)
                lamps[i] = built[i];
                var lg = new GameObject(i == 0 ? "IndicatorLightL" : "IndicatorLightR");
                lg.transform.SetParent(body != null ? body : transform, false);
                lg.transform.localPosition = new Vector3(u * (sp.Bike ? .45f : 1.15f), .7f + y0, 0);
                var l = lg.AddComponent<Light>();
                l.type = LightType.Point; l.color = MatLib.Hex(0xff9a2a); l.range = 4.5f; l.intensity = 1.6f; l.shadows = LightShadows.None;
                l.enabled = false;
                spill[i] = l;
            }
            Show(false, false);

            src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false; src.spatialBlend = 1f; src.minDistance = 1.2f; src.maxDistance = 14f;
            src.rolloffMode = AudioRolloffMode.Linear; src.volume = .55f; src.dopplerLevel = 0;
            tick = Click("SignalTick", 2300f, .9f); tock = Click("SignalTock", 1700f, .7f);
        }

        static Material lampMat;

        /// <summary>
        /// The six lamp boxes (per side: front, side repeater, rear) on a vehicle body (BusModel.body), off; also used
        /// for other drivers' vans online. They sit just proud of the model's amber lenses (VehicleSpec.Ind*).
        /// 2026-12-07 ("arka ışığında sinyaller çalışmıyor"): the e-JEST's rear and side boxes were inside the model's
        /// lenses (never seen), and in daylight the lit boxes (pale yellow, HDR ×3.2) barely differed from the model's
        /// own always-glowing amber; now the lenses are dark amber when off (BusModel) and the lit lamp a saturated
        /// orange (emission (1, 0.16, 0) × 3.6: still orange-yellow after tonemapping, ×6 white was the old failure).
        /// </summary>
        public static Renderer[][] BuildLamps(Transform body, VehicleSpec sp)
        {
            if (lampMat == null) { lampMat = MatLib.Emissive(MatLib.Hex(0xff7a00), new Color(1f, .16f, 0f), 3.6f); lampMat.name = "IndicatorOn"; }
            var res = new Renderer[2][];
            float y0 = -BusModel.BodyPivotY;
            for (int i = 0; i < 2; i++)
            {
                var m = new Vector3(i == 0 ? -1 : 1, 1, 1);
                res[i] = new[]
                {
                    Lamp(body, lampMat, Vector3.Scale(sp.IndFront, m) + Vector3.up * y0, sp.IndFrontSize),   // front, under the headlamp
                    Lamp(body, lampMat, Vector3.Scale(sp.IndSide, m) + Vector3.up * y0, sp.IndSideSize),     // side repeater
                    Lamp(body, lampMat, Vector3.Scale(sp.IndRear, m) + Vector3.up * y0, sp.IndRearSize),     // rear cluster
                };
                foreach (var r in res[i]) r.enabled = false;
            }
            return res;
        }

        static Renderer Lamp(Transform parent, Material m, Vector3 pos, Vector3 size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "IndicatorLamp";
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        /// <summary>Relay click: a short noise burst through a decaying resonance (no audio files).</summary>
        static AudioClip Click(string name, float freq, float gain)
        {
            const int rate = 44100; int n = rate * 30 / 1000;
            var d = new float[n];
            float y1 = 0, y2 = 0, r = .985f, w = 2 * Mathf.PI * freq / rate, c = 2 * r * Mathf.Cos(w);
            for (int i = 0; i < n; i++)
            {
                float exc = i < 40 ? (MatLib.Hash(i, 1, name.Length * 31) * 2 - 1) * (1 - i / 40f) : 0;
                float y = exc + c * y1 - r * r * y2; y2 = y1; y1 = y;
                d[i] = Mathf.Clamp(y * .35f * gain * Mathf.Exp(-i / (rate * .006f)), -1, 1);
            }
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(d, 0);
            return clip;
        }

        public void SetSide(int side) { Side = Side == side ? 0 : side; armed = false; if (Side != 0 || Hazard) Restart(); }
        /// <summary>Tests: where the lamp boxes sit (body space) and whether they are drawn.</summary>
        public string TestLampReport()
        {
            var sb = new System.Text.StringBuilder();
            string[] part = { "front", "side", "rear" };
            for (int i = 0; i < 2; i++)
                for (int k = 0; k < lamps[i].Length; k++)
                {
                    var r = lamps[i][k]; if (r == null) continue;
                    var lp = bus.transform.InverseTransformPoint(r.transform.position);
                    sb.Append(i == 0 ? "L-" : "R-").Append(part[k]).Append(' ').Append(lp.ToString("F3")).Append(" size ").Append(r.transform.localScale.ToString("F3")).Append(r.enabled ? " on" : " off").Append("; ");
                }
            return sb.ToString();
        }

        public void ToggleHazard() { Hazard = !Hazard; if (Hazard || Side != 0) Restart(); }
        void Restart() { phase = 0; Lit = false; }

        void Update()
        {
            if (game == null || bus == null) return;
            bool driving = game.Started && !game.Paused && !game.ShopOpen && !game.IsOver;
            if (driving)
            {
                if (Inp.SignalLeftDown) SetSide(-1);
                if (Inp.SignalRightDown) SetSide(1);
                if (Inp.HazardDown) ToggleHazard();
            }
            Step(Time.deltaTime, bus.Steer);
        }

        /// <summary>Blink + self-cancel; public so the test can drive it with a fake steering angle.</summary>
        public void Step(float dt, float steer)
        {
            if (Side != 0)
            {
                float s = steer * Side;                 // steer > 0 is a right turn
                if (s > .2f) armed = true;              // wheel turned the signalled way (~11° at the wheels)
                else if (armed && s < .04f) { Side = 0; armed = false; AutoCancels++; }
            }
            bool on = Side != 0 || Hazard;
            if (!on) { if (Lit) { Lit = false; src.PlayOneShot(tock); } Show(false, false); phase = 0; return; }
            if (dt > 0 && !Freeze)
            {
                bool was = Lit;
                phase = (phase + dt) % Period;
                Lit = phase < Period * .5f;
                if (Lit != was)
                {
                    src.PlayOneShot(Lit ? tick : tock);
                    if (Lit) Flashes++;
                }
            }
            Show(LeftLit, RightLit);
        }

        void Show(bool l, bool r)
        {
            if (l == shownL && r == shownR && lamps[0] != null && lamps[0][0] != null && lamps[0][0].enabled == l) return;
            shownL = l; shownR = r;
            bool night = Atmosphere.Current != null && Atmosphere.Current.LampsOn;
            for (int i = 0; i < 2; i++)
            {
                bool on = i == 0 ? l : r;
                if (lamps[i] != null) foreach (var x in lamps[i]) if (x != null) x.enabled = on;
                if (spill[i] != null) spill[i].enabled = on && night;
            }
        }
    }
}
