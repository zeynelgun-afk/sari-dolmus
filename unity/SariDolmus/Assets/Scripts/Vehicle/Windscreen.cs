using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Rain and snow on the windscreen, and the wipers that clear it (docs/GERCEKCILIK_ARASTIRMA_2.md step 7).
    /// - A 256×128 RGBA texture on a double-sided quad just outside the glass collects drops (more when driving
    ///   faster) or flakes while it rains/snows; they slowly dry off afterwards.
    /// - Two tandem wipers (runtime boxes; the Blender body has none) sweep 95° and back every 1.5 s while it rains
    ///   or snows; every pixel inside the swept sector is cleared, so the view clears in two fans.
    /// Glass geometry follows blender/make_dolmus.py (outer line z(y) = 3.067 − (y − 1.625)·0.25/0.95, leaning back
    /// atan(0.25/0.95) ≈ 14.7°, y 1.67–2.52); body space here is JS space with Unity x = −JS x.
    /// No per-frame allocations; nothing runs while the glass is dry and the weather is fair.
    /// </summary>
    public class Windscreen : MonoBehaviour
    {
        // glass geometry per vehicle (VehicleSpec: J10 from make_dolmus.py WS_*, e-JEST from make_ejest.py)
        VehicleSpec spec = VehicleSpec.J10;
        float Lean => spec.WsLean; float Y0 => spec.WsY0; float Y1 => spec.WsY1; float Width => spec.WsWidth;
        float BladeLen => spec.WiperLen; float[] PivotX => spec.WiperX;   // glass-local x of the two pivots; blades park pointing +x
        const int TW = 256, TH = 128;
        const float Sweep = 95f, Period = 1.5f, PivotUp = .05f;

        float OuterZ(float y) => spec.WsOuterZ(y);

        Texture2D tex;
        Color32[] px;
        bool dirty, wet;
        float applyT, dryT, dropAcc, cycleT = -1;
        readonly float[] angle = new float[2];
        readonly Transform[] pivots = new Transform[2];
        float height, scale;
        BusController bus;

        /// <summary>Tests: drops currently on the glass (approximate, counts stamps since the last full dry).</summary>
        public int Drops;
        public float WiperAngle => angle[0];

        public void Init(BusModel model, BusController b)
        {
            bus = b; spec = model.Spec;
            height = (Y1 - Y0) / Mathf.Cos(Lean * Mathf.Deg2Rad);
            scale = TW / Width;
            var glass = new GameObject("Windscreen").transform;
            glass.SetParent(model.body, false);
            // origin on the outer face at the bottom edge; +y up the glass, +z outward (forward-up)
            glass.localPosition = new Vector3(0, Y0 - BusModel.BodyPivotY, OuterZ(Y0) + .004f);
            glass.localRotation = Quaternion.Euler(-Lean, 0, 0);

            px = new Color32[TW * TH];
            tex = new Texture2D(TW, TH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "WindscreenDrops" };
            tex.SetPixels32(px); tex.Apply(false);
            var mat = MatLib.Make(Color.white, .95f, 0f, tex);
            mat.name = "WindscreenDrops";
            MatLib.MakeTransparent(mat, 1f, .95f);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);   // seen from the cab and from the street
            var q = SimpleCar.Part(glass.gameObject, PrimitiveType.Quad, new Vector3(0, height / 2, .002f), new Vector3(Width, height, 1), mat);
            q.name = "Drops";
            q.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var black = MatLib.Flat(MatLib.Hex(0x121315), .35f);
            for (int i = 0; i < 2; i++)
            {
                var p = new GameObject("WiperPivot" + i).transform;
                p.SetParent(glass, false);
                p.localPosition = new Vector3(PivotX[i], PivotUp, .018f);
                SimpleCar.Part(p.gameObject, PrimitiveType.Cube, new Vector3(BladeLen / 2, 0, -.006f), new Vector3(BladeLen, .014f, .012f), black);   // rubber blade
                SimpleCar.Part(p.gameObject, PrimitiveType.Cube, new Vector3(BladeLen * .45f, 0, .008f), new Vector3(BladeLen * .9f, .012f, .01f), black); // arm
                SimpleCar.Part(p.gameObject, PrimitiveType.Cylinder, new Vector3(0, 0, .006f), new Vector3(.04f, .012f, .04f), black).transform.localRotation = Quaternion.Euler(90, 0, 0);
                pivots[i] = p;
            }
        }

        void Update()
        {
            var atm = Atmosphere.Current;
            float rain = atm != null ? atm.RainAmount : 0, snow = atm != null ? atm.SnowAmount : 0;
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            bool falling = rain > .05f || snow > .05f;
            if (!falling && !wet && cycleT < 0) return;

            // new drops / flakes: more when driving into the rain
            if (falling)
            {
                float speed = bus != null ? Mathf.Abs(bus.V) : 0;
                dropAcc += dt * (rain * 160f + snow * 45f) * (1f + speed / 12f);
                while (dropAcc >= 1f) { dropAcc -= 1f; Stamp(snow > rain); }
                wet = true;
            }
            else
            {
                // drying: fade everything a little, four times a second
                dryT += dt;
                if (dryT > .25f)
                {
                    dryT = 0; bool any = false;
                    for (int i = 0; i < px.Length; i++)
                    {
                        var c = px[i];
                        if (c.a == 0) continue;
                        c.a = (byte)Mathf.Max(0, c.a - 7); px[i] = c; any = true;
                    }
                    dirty = true;
                    if (!any) { wet = false; Drops = 0; }
                }
            }

            // wipers: sweep 95° up and back in 80 % of the period, rest at the bottom for the remaining 20 %
            if (falling && cycleT < 0) cycleT = 0;
            if (cycleT >= 0)
            {
                cycleT += dt;
                if (cycleT >= Period) cycleT = falling ? cycleT - Period : -1;
                float p = cycleT < 0 ? 1 : cycleT / Period;
                float a = p < .8f ? Sweep * Mathf.Sin(Mathf.PI * p / .8f) : 0;
                for (int i = 0; i < 2; i++)
                {
                    float a0 = angle[i];
                    angle[i] = a;
                    pivots[i].localRotation = Quaternion.Euler(0, 0, a);
                    if (wet && Mathf.Abs(a - a0) > .01f) ClearSector(i, Mathf.Min(a0, a), Mathf.Max(a0, a));
                }
            }

            if (dirty && Time.time - applyT > 1f / 30f)
            {
                applyT = Time.time; dirty = false;
                tex.SetPixels32(px); tex.Apply(false);
            }
        }

        /// <summary>One drop (clear, dark rim, bright glint) or one snowflake (soft white blob) at a random spot.</summary>
        void Stamp(bool flake)
        {
            int cx = Random.Range(2, TW - 2), cy = Random.Range(2, TH - 2);
            float r = flake ? Random.Range(1.4f, 3f) : Random.Range(1.1f, 3.2f);
            int ri = Mathf.CeilToInt(r);
            for (int dy = -ri; dy <= ri; dy++)
                for (int dx = -ri; dx <= ri; dx++)
                {
                    int x = cx + dx, y = cy + dy;
                    if (x < 0 || y < 0 || x >= TW || y >= TH) continue;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / r;
                    if (d > 1f) continue;
                    Color32 c = flake ? new Color32(245, 248, 252, (byte)(230 * (1 - d * d)))
                                      : d > .6f ? new Color32(70, 80, 92, 185) : new Color32(215, 225, 235, 120);
                    int k = y * TW + x;
                    if (c.a > px[k].a) px[k] = c;
                }
            if (!flake && r > 1.4f)   // glint up-left
            {
                int k = Mathf.Clamp(cy + 1, 0, TH - 1) * TW + Mathf.Clamp(cx - 1, 0, TW - 1);
                px[k] = new Color32(255, 255, 255, 210);
            }
            Drops++; dirty = true;
        }

        /// <summary>Clear every pixel the blade of wiper i passed between angles a0..a1 (degrees).</summary>
        void ClearSector(int i, float a0, float a1)
        {
            float ox = (PivotX[i] + Width / 2) * scale, oy = PivotUp * scale, L = BladeLen * scale;
            float r0 = a0 * Mathf.Deg2Rad, r1 = a1 * Mathf.Deg2Rad;
            for (float r = 0; r <= L; r += .7f)
            {
                float step = r > 1 ? .6f / r : (r1 - r0);
                for (float t = r0; t <= r1 + step * .5f; t += step)
                {
                    int x = Mathf.RoundToInt(ox + Mathf.Cos(t) * r), y = Mathf.RoundToInt(oy + Mathf.Sin(t) * r);
                    if (x < 0 || y < 0 || x >= TW || y >= TH) continue;
                    px[y * TW + x] = default;
                }
            }
            dirty = true;
        }
    }
}
