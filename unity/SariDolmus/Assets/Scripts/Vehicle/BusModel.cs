using System.Collections.Generic;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Visual minibus. Loads the Blender model Resources/Models/Dolmus (exported by blender/make_dolmus.py)
    /// and finds its parts by name: "Body", "Door", "Wheel_FL/FR/RL/RR", "TailLights".
    /// Falls back to a primitive placeholder when the model is missing.
    /// Hierarchy: root (yaw, position) → body (roll/pitch) ; wheels stay on root.
    /// </summary>
    public class BusModel : MonoBehaviour
    {
        public Transform body;
        public Transform door;
        public Vector3 doorClosedPos;
        public readonly List<(Transform pivot, Transform spin, bool front)> wheels = new List<(Transform, Transform, bool)>();
        public readonly List<Material> tailMats = new List<Material>();
        public Transform steeringWheel, eyeDriver, eyePassenger, seatDriver;
        /// <summary>Scooter (VehicleSpec.Bike): the turning handlebar group and the rider's body + helmet (hidden in the
        /// rider's own camera; his arms, "RiderArms", stay).</summary>
        public Transform handlebar, rider;
        Quaternion handlebarRest;
        /// <summary>The scooter's handlebar and front wheel show this share of the physics steering angle: at walking
        /// pace the full 38° lock would pull the grips out of the rider's (static) hands.</summary>
        public const float BikeSteerShown = .6f;
        public readonly List<Transform> seats = new List<Transform>();
        Quaternion steeringRest;
        Transform needleSpeed, needleRpm, dashFan;
        Quaternion speedRest, rpmRest, fanRest;
        float shownKmh, shownRpm, fanAngle;
        // cluster faces the driver along the column axis; a positive angle about it turns the needles clockwise
        static readonly Vector3 DialAxis = new Vector3(0, .423f, -.906f).normalized;
        // dash fan aims at the driver (JS (1.12, 0.28, -0.55) with Unity x = -JS x)
        static readonly Vector3 FanAxis = new Vector3(-1.12f, .28f, -.55f).normalized;
        public const float GaugeSweep = 270f;
        [System.NonSerialized] public VehicleSpec Spec = VehicleSpec.J10;   // which model / mount points (VehicleSpec)
        float GaugeMaxKmh => Spec.GaugeMaxKmh;
        float GaugeMaxRpm => Spec.GaugeMaxRpm;
        Person driver;
        readonly List<Person> seated = new List<Person>();
        public const float BodyPivotY = 0.75f;
        public const float WheelRadius = 0.42f;
        // steering column axis in bus space (Unity x = -JS x; this axis has no x)
        static readonly Vector3 ColumnAxis = new Vector3(0, .42f, -.9f).normalized;

        public static BusModel Create(Transform parent, VehicleSpec spec = null)
        {
            var go = new GameObject("Dolmus");
            go.transform.SetParent(parent, false);
            var m = go.AddComponent<BusModel>();
            m.Spec = spec ?? VehicleSpec.J10;
            var prefab = Resources.Load<GameObject>("Models/" + m.Spec.Model);
            if (prefab != null) m.FromModel(prefab); else m.Placeholder();
            return m;
        }

        void FromModel(GameObject prefab)
        {
            var inst = Instantiate(prefab, transform);
            inst.name = "Model";
            body = new GameObject("BodyPivot").transform;
            body.SetParent(transform, false);
            body.localPosition = new Vector3(0, BodyPivotY, 0);
            foreach (var t in inst.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("Wheel_"))
                {
                    bool front = t.name.EndsWith("FL") || t.name.EndsWith("FR") || t.name.EndsWith("_F");   // scooter: Wheel_F / Wheel_R
                    var piv = new GameObject(t.name + "_Pivot").transform;
                    piv.SetParent(transform, false);
                    piv.position = t.position;
                    t.SetParent(piv, true);
                    wheels.Add((piv, t, front));
                }
            }
            // everything that is not a wheel rides on the sprung body
            var keep = new List<Transform>();
            foreach (Transform c in inst.transform) if (!c.name.StartsWith("Wheel_")) keep.Add(c);
            foreach (var c in keep) c.SetParent(body, true);
            door = FindDeep(body, "Door");
            if (door) doorClosedPos = door.localPosition;
            steeringWheel = FindDeep(body, "SteeringWheel");
            if (steeringWheel) steeringRest = steeringWheel.localRotation;
            needleSpeed = FindDeep(body, "Needle_Speed"); if (needleSpeed) speedRest = needleSpeed.localRotation;
            needleRpm = FindDeep(body, "Needle_Rpm"); if (needleRpm) rpmRest = needleRpm.localRotation;
            dashFan = FindDeep(body, "DashFan"); if (dashFan) fanRest = dashFan.localRotation;
            eyeDriver = FindDeep(body, "Eye_Driver");
            eyePassenger = FindDeep(body, "Eye_Passenger");
            seatDriver = FindDeep(body, "Seat_Driver");
            for (int i = 0; i < 32; i++) { var s = FindDeep(body, "Seat_" + i.ToString("00")); if (s) seats.Add(s); }
            handlebar = FindDeep(body, "Handlebar"); if (handlebar) handlebarRest = handlebar.localRotation;
            rider = FindDeep(body, "Rider");

            foreach (var r in body.GetComponentsInChildren<Renderer>())
                foreach (var mat in r.materials)
                {
                    string n = mat.name.ToLower();
                    if (n.Contains("tail")) { tailMats.Add(mat); MatLib.SetEmission(mat, Color.red * .3f); }
                    else if (n.Contains("glass")) MatLib.MakeTransparent(mat, .28f);
                    else if (n.Contains("interiorlight")) MatLib.SetEmission(mat, MatLib.Hex(0xfff6e0) * 1.5f);
                    else if (n.Contains("dialmarks")) MatLib.SetEmission(mat, MatLib.Hex(0xf2e7c9) * .9f);   // backlit gauge ticks
                    else if (n.Contains("needle")) MatLib.SetEmission(mat, MatLib.Hex(0xff5a1a) * 1.4f);
                    else if (n.Contains("gauges")) MatLib.SetEmission(mat, MatLib.Hex(0x9fd8c8) * .35f);     // cluster LCDs
                    else if (n.Contains("displaytext")) MatLib.SetEmission(mat, MatLib.Hex(0x8feaff) * 1.2f); // radio + LCD digits
                    else if (n.Contains("ledgreen")) MatLib.SetEmission(mat, MatLib.Hex(0x3cff6a) * 1f);      // A/C indicator
                    else if (n.StartsWith("amber"))
                    {   // indicator lenses (and the other amber trim) unlit: TurnSignals' lamp boxes do the flashing; a glowing
                        // lens looked "on" all the time and hid the flashing rear indicator by day (2026-12-07)
                        MatLib.SetColor(mat, MatLib.Hex(0x8a4a10)); MatLib.SetEmission(mat, Color.black);
                    }
                    else if (n.Contains("headlight") && Spec.Bike) MatLib.SetEmission(mat, MatLib.Hex(0xfff4da) * 1.6f);   // scooters ride with the lamp on
                    else if (n.Contains("woodtrim")) Textured(mat, WoodGrain != null ? WoodGrain : (WoodGrain = MakeWood()));                    // J10 burl trim
                    else if (n.Contains("seatfabric")) Textured(mat, SeatCloth != null ? SeatCloth : (SeatCloth = MakeSeatCloth()));             // speckled seat cloth
                }
            foreach (var r in GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            CollectShopMaterials();
            if (Spec.Bike) return;   // the scooter has no cabin light, seated driver or route board

            // soft cabin light so the interior is readable under the roof's shadow
            var lightGo = new GameObject("CabinLight");
            lightGo.transform.SetParent(body, false);
            lightGo.transform.localPosition = Spec.CabinLight - new Vector3(0, BodyPivotY, 0);
            var l = lightGo.AddComponent<Light>();
            l.type = LightType.Point; l.range = 5.5f; l.intensity = 1.6f; l.color = MatLib.Hex(0xfff1dc); l.shadows = LightShadows.None;

            if (seatDriver)
            {
                driver = Person.Create(body);
                driver.SitOn(seatDriver);
            }
            RouteBoard();
        }

        // ---------- procedural interior textures (UVs: make_dolmus.py box projection, 4 tiles per metre) ----------
        static Texture2D WoodGrain, SeatCloth;   // Unity null check (a scene reload can unload them)

        static void Textured(Material m, Texture2D t)
        {
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", t);
            MatLib.SetColor(m, Color.white);   // the texture carries the colour
        }

        static Texture2D NewTex(int n, System.Func<int, int, Color> f)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) px[y * n + x] = f(x, y);
            t.SetPixels(px); t.Apply(true, true);
            return t;
        }

        /// <summary>Burl walnut: dark knots and wavy reddish-brown rings (Perlin warped), tiles seamlessly enough at 25 cm.</summary>
        static Texture2D MakeWood() => NewTex(256, (x, y) =>
        {
            float u = x / 256f, v = y / 256f;
            float warp = Mathf.PerlinNoise(u * 6f, v * 6f) * 2.2f + Mathf.PerlinNoise(u * 17f + 3, v * 17f + 7) * .6f;
            float ring = Mathf.Sin((v * 9f + warp) * Mathf.PI * 2f) * .5f + .5f;
            float knot = Mathf.Clamp01((Mathf.PerlinNoise(u * 11f + 40, v * 11f + 40) - .62f) * 5f);
            float k = Mathf.Lerp(.72f, 1.1f, ring) * (1 - knot * .55f);
            var light = new Color(.62f, .27f, .12f); var dark = new Color(.25f, .09f, .04f);
            var c = Color.Lerp(dark, light, k * .9f);
            c.a = 1; return c;
        });

        /// <summary>Mid-grey seat cloth with dark squiggles and small yellow / red flecks (Karsan J10 front seats).</summary>
        static Texture2D MakeSeatCloth() => NewTex(128, (x, y) =>
        {
            float u = x / 128f, v = y / 128f;
            float weave = ((x + y) % 2 == 0 ? .03f : -.03f) + (MatLib.Hash(x, y, 501) - .5f) * .06f;
            float sw = Mathf.Abs(Mathf.Sin((u * 5f + Mathf.PerlinNoise(u * 4f, v * 4f) * 1.5f) * Mathf.PI * 2f + v * 9f));
            float g = .47f + weave - (sw < .12f ? .16f : 0);
            var c = new Color(g, g * 1.01f, g * 1.04f);
            float h = MatLib.Hash(x / 6, y / 6, 502);
            if (h > .93f && (x % 6) < 2 && (y % 6) < 2) c = MatLib.Hash(x / 6, y / 6, 503) > .5f ? new Color(.92f, .74f, .16f) : new Color(.78f, .2f, .16f);
            c.a = 1; return c;
        });

        // ---------- night: instrument lighting ----------
        Light dashGlow;
        readonly List<(Material m, Color e)> glowMats = new List<(Material, Color)>();
        float glowShown = -1;

        /// <summary>
        /// With the headlights on (Atmosphere, 0..1): the cluster's backlight comes up — a small warm light over the
        /// gauges and brighter dial marks, needles and LCDs, like a real dashboard at night.
        /// </summary>
        public void SetNightGlow(float k)
        {
            if (Mathf.Abs(k - glowShown) < .02f || body == null) return;
            glowShown = k;
            if (glowMats.Count == 0)
                foreach (var r in body.GetComponentsInChildren<Renderer>())
                    foreach (var m in r.sharedMaterials)
                    {
                        if (m == null) continue;
                        string n = m.name.ToLower();
                        if ((n.Contains("dialmarks") || n.Contains("needle") || n.Contains("gauges") || n.Contains("displaytext") || n.Contains("ledgreen")) && m.HasProperty("_EmissionColor"))
                            glowMats.Add((m, m.GetColor("_EmissionColor")));
                    }
            foreach (var (m, e) in glowMats) MatLib.SetEmission(m, e * (1f + 1.6f * k));
            if (dashGlow == null && eyeDriver != null)
            {
                var go = new GameObject("DashGlow");
                go.transform.SetParent(body, false);
                // just above the cluster, between the driver's eyes and the gauges
                go.transform.position = eyeDriver.position + eyeDriver.forward * .55f - eyeDriver.up * .3f;
                dashGlow = go.AddComponent<Light>();
                dashGlow.type = LightType.Point; dashGlow.range = .9f; dashGlow.color = MatLib.Hex(0xffb070); dashGlow.shadows = LightShadows.None;
            }
            if (dashGlow != null) { dashGlow.intensity = .45f * k; /* at .9 the dash top lit up red-orange */ dashGlow.enabled = k > .05f; }
        }

        Material boardMat;
        TextMesh boardMain, boardSub;

        /// <summary>Dolmuş route board behind the top of the windscreen (destination and main stop).</summary>
        void RouteBoard()
        {
            var board = new GameObject("GuzergahTabelasi").transform;
            board.SetParent(body, false);
            board.localPosition = Spec.Board - new Vector3(0, BodyPivotY, 0);   // J10: just behind the near-upright screen (inner face z ≈ 2.86)
            board.localRotation = Quaternion.Euler(Spec.BoardTilt, 0, 0);
            boardMat = MatLib.Make(Color.white, .3f);   // own material: the shop recolours it
            SimpleCar.Part(board.gameObject, PrimitiveType.Cube, Vector3.zero, new Vector3(1.25f, .26f, .015f), boardMat);
            // real map: Adana's İTİMAT 4 line (Çarşı – Tellidere – Huzurevi – Esentepe – Kurttepe, docs/HARITA_OSM.md)
            boardMain = StreetFurniture.Label(board, Game.Osm ? "İTİMAT 4" : "TAKSİM - BEŞİKTAŞ", new Vector3(0, .02f, .012f), .022f, MatLib.Hex(0xc0281e));
            boardSub = StreetFurniture.Label(board, Game.Osm ? "Çarşı · Huzurevi · Kurttepe" : "Kabataş · Dolmabahçe", new Vector3(0, -.075f, .012f), .013f, MatLib.Hex(0x1d1f24));
            // a TextMesh reads correctly from its -z side; turn both so people outside, in front, can read them
            // (unturned they read correctly only from the cab, mirrored from the street)
            boardMain.transform.localRotation = boardSub.transform.localRotation = Quaternion.Euler(0, 180, 0);
        }

        /// <summary>
        /// The board's lettering faces the street. The 3D text still draws through the board itself, so from the
        /// cab it would show mirrored; inside cameras hide it (the cab sees the board's blank back).
        /// </summary>
        public void SetBoardTextVisible(bool v)
        {
            if (boardMain == null || boardMain.gameObject.activeSelf == v) return;
            boardMain.gameObject.SetActive(v); boardSub.gameObject.SetActive(v);
        }

        // ---------- shop cosmetics (Shop.ApplyLook) ----------
        readonly List<Material> paintMats = new List<Material>(), velvetMats = new List<Material>(), rimMats = new List<Material>();
        Transform fringe, sticker;
        TextMesh stickerText;

        /// <summary>Per-instance copies of the materials the shop recolours: body paint, dash velvet, wheel rims.</summary>
        void CollectShopMaterials()
        {
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                foreach (var mat in r.materials)   // instances: never touch the imported asset
                {
                    string n = mat.name.ToLower();
                    if (n.StartsWith("paint")) paintMats.Add(mat);
                    else if (n.StartsWith("dashvelvet")) velvetMats.Add(mat);
                    else if (n.StartsWith("rim")) rimMats.Add(mat);
                }
            }
        }

        public void SetPaint(Color c) { foreach (var m in paintMats) MatLib.SetColor(m, c); }

        /// <summary>Dash mat, its pompoms and the windscreen fringe share this colour.</summary>
        public void SetVelvet(Color c) { velvetColor = c; foreach (var m in velvetMats) MatLib.SetColor(m, c); }
        Color velvetColor = MatLib.Hex(0x5e1220);   // make_dolmus.py DashVelvet

        public void SetRims(Color c, float smooth, float metal)
        {
            foreach (var m in rimMats)
            {
                MatLib.SetColor(m, c);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            }
        }

        /// <summary>Route board style: 0 white/red (classic), 1 yellow/black, 2 dark board with amber "LED" text.</summary>
        public void SetBoardStyle(int style)
        {
            if (boardMat == null) return;
            Color bg = style == 1 ? MatLib.Hex(0xf5c400) : style == 2 ? MatLib.Hex(0x111214) : Color.white;
            Color main = style == 1 ? MatLib.Hex(0x111214) : style == 2 ? MatLib.Hex(0xffa020) : MatLib.Hex(0xc0281e);
            Color sub = style == 1 ? MatLib.Hex(0x2a2a2a) : style == 2 ? MatLib.Hex(0xff8a10) : MatLib.Hex(0x1d1f24);
            MatLib.SetColor(boardMat, bg);
            MatLib.SetEmission(boardMat, Color.black);
            boardMain.color = main; boardSub.color = sub;
        }

        /// <summary>
        /// Classic dolmuş fringe (saçak) across the top of the windscreen, inside the glass: a velvet band with
        /// gold-tipped tassels. Glass inner face at y 2.50 (make_dolmus.py WS_C/WS_UP) ≈ z 2.79; the band hangs just
        /// behind it, in front of the route board, and the tassels stop above the board's lettering.
        /// </summary>
        public void SetFringe(bool on)
        {
            if (Spec.Bike) return;
            if (on && fringe == null && body != null)
            {
                fringe = new GameObject("Sacak").transform;
                fringe.SetParent(body, false);
                fringe.localPosition = Spec.Fringe - new Vector3(0, BodyPivotY, 0);
                var velvet = MatLib.Make(velvetColor, .05f);
                velvetMats.Add(velvet);
                var gold = MatLib.Flat(MatLib.Hex(0xd4a42a), .6f, .6f);
                var g = fringe.gameObject;
                Shadowless(SimpleCar.Part(g, PrimitiveType.Cube, new Vector3(0, .015f, 0), new Vector3(1.62f, .05f, .012f), velvet));
                Shadowless(SimpleCar.Part(g, PrimitiveType.Cube, new Vector3(0, -.01f, 0), new Vector3(1.62f, .008f, .014f), gold));
                const int n = 27;
                for (int i = 0; i < n; i++)
                {
                    float x = -.78f + 1.56f * i / (n - 1);
                    Shadowless(SimpleCar.Part(g, PrimitiveType.Cube, new Vector3(x, -.035f, 0), new Vector3(.018f, .045f, .01f), velvet));
                    Shadowless(SimpleCar.Part(g, PrimitiveType.Sphere, new Vector3(x, -.062f, 0), new Vector3(.016f, .016f, .016f), gold));
                }
            }
            if (fringe) fringe.gameObject.SetActive(on);
        }

        static void Shadowless(GameObject go) => go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        /// <summary>Rear-window lettering (null = none). Rear glass: centre y 2.03, outer face z ≈ -3.55.</summary>
        public void SetSticker(string text)
        {
            if (Spec.Bike) return;
            if (!string.IsNullOrEmpty(text) && sticker == null && body != null)
            {
                sticker = new GameObject("ArkaCamYazisi").transform;
                sticker.SetParent(body, false);
                // no flip: a TextMesh reads correctly from its -z side, i.e. from behind the bus here
                // (AutoShot 17_shop_rear showed it mirrored with a 180° turn)
                sticker.localPosition = Spec.Sticker - new Vector3(0, BodyPivotY, 0);
                stickerText = StreetFurniture.Label(sticker, text, Vector3.zero, .028f, MatLib.Hex(0xf4f1e8));
                stickerText.fontStyle = FontStyle.Bold;
            }
            if (sticker)
            {
                sticker.gameObject.SetActive(!string.IsNullOrEmpty(text));
                if (!string.IsNullOrEmpty(text) && stickerText.text != text) stickerText.text = text;
            }
        }

        /// <summary>Show `n` seated passengers (fills seats in order).</summary>
        public void SetPassengers(int n)
        {
            while (seated.Count < Mathf.Min(n, seats.Count))
            {
                var p = Person.Create(body);
                p.SitOn(seats[seated.Count]);
                seated.Add(p);
            }
            for (int i = 0; i < seated.Count; i++) seated[i].gameObject.SetActive(i < n);
        }

        public void SetDriverVisible(bool v)
        {
            if (driver) driver.gameObject.SetActive(v);
            if (rider && rider.gameObject.activeSelf != v) rider.gameObject.SetActive(v);
        }

        /// <summary>Turn the steering wheel about its column; ~8:1 ratio to the road wheels.</summary>
        public void SetSteer(float steerRad)
        {
            if (handlebar) handlebar.localRotation = Quaternion.AngleAxis(steerRad * Mathf.Rad2Deg * BikeSteerShown, Spec.SteerAxis) * handlebarRest;
            if (!steeringWheel) return;
            steeringWheel.localRotation = Quaternion.AngleAxis(-steerRad * Mathf.Rad2Deg * 8f, ColumnAxis) * steeringRest;
        }

        /// <summary>Speedometer and rev counter needles (smoothed like real gauges) and the spinning dash fan.</summary>
        public void SetGauges(float kmh, float rpm, float dt)
        {
            float k = 1f - Mathf.Exp(-dt * 8f);
            shownKmh += (kmh - shownKmh) * k;
            shownRpm += (rpm - shownRpm) * k;
            if (needleSpeed)
                needleSpeed.localRotation = Quaternion.AngleAxis(Mathf.Clamp01(shownKmh / GaugeMaxKmh) * GaugeSweep, DialAxis) * speedRest;
            if (needleRpm)
                needleRpm.localRotation = Quaternion.AngleAxis(Mathf.Clamp01(shownRpm / GaugeMaxRpm) * GaugeSweep, DialAxis) * rpmRest;
            if (dashFan)
            {
                fanAngle = (fanAngle + dt * 1100f) % 360f;
                dashFan.localRotation = Quaternion.AngleAxis(fanAngle, FanAxis) * fanRest;
            }
        }

        /// <summary>Interior eye points in world space; falls back to fixed offsets for the placeholder van.</summary>
        public Vector3 DriverEye => eyeDriver ? eyeDriver.position : body.TransformPoint(new Vector3(-.5f, 1.95f - BodyPivotY, 1.1f));
        public Vector3 PassengerEye => eyePassenger ? eyePassenger.position : body.TransformPoint(new Vector3(.22f, 1.81f - BodyPivotY, -2.85f));

        static Transform FindDeep(Transform t, string name)
        {
            foreach (var c in t.GetComponentsInChildren<Transform>(true)) if (c.name == name) return c;
            return null;
        }

        /// <summary>Primitive stand-in with the same proportions as the JS van (L 7.0, W 2.0, H 2.85).</summary>
        void Placeholder()
        {
            body = new GameObject("BodyPivot").transform;
            body.SetParent(transform, false);
            body.localPosition = new Vector3(0, BodyPivotY, 0);
            var b = body.gameObject;
            float y0 = -BodyPivotY;
            var paint = MatLib.Make(MatLib.Hex(0xf2ab00), .85f, .05f); paint.name = "Paint"; paintMats.Add(paint);
            var black = MatLib.Flat(MatLib.Hex(0x1b1c1f), .4f);
            var glass = MatLib.Flat(MatLib.Hex(0x0c0d0f), .95f, .5f);
            var head = MatLib.Emissive(Color.white, MatLib.Hex(0xfff3d6), .7f);
            var tail = MatLib.Emissive(MatLib.Hex(0x8a0b08), MatLib.Hex(0xff1a10), .3f); tailMats.Add(tail);

            SimpleCar.Part(b, PrimitiveType.Cube, new Vector3(0, y0 + 1.62f, -.35f), new Vector3(2f, 2.25f, 6.2f), paint);   // box
            SimpleCar.Part(b, PrimitiveType.Cube, new Vector3(0, y0 + 1.0f, 3.05f), new Vector3(2f, 1f, 1f), paint);           // bonnet
            var ws = SimpleCar.Part(b, PrimitiveType.Cube, new Vector3(0, y0 + 2.0f, 2.62f), new Vector3(1.8f, .04f, 1.3f), glass);
            ws.transform.localRotation = Quaternion.Euler(-48, 0, 0);
            foreach (int s in new[] { -1, 1 })
            {
                SimpleCar.Part(b, PrimitiveType.Cube, new Vector3(s * 1.005f, y0 + 2.15f, -1.2f), new Vector3(.02f, .76f, 4.2f), glass);
                SimpleCar.Part(b, PrimitiveType.Cube, new Vector3(s * .72f, y0 + 1.1f, 3.56f), new Vector3(.38f, .16f, .04f), head);
                SimpleCar.Part(b, PrimitiveType.Cube, new Vector3(s * .87f, y0 + 1.38f, -3.46f), new Vector3(.13f, .5f, .04f), tail);
            }
            SimpleCar.Part(b, PrimitiveType.Cube, new Vector3(0, y0 + .6f, -3.5f), new Vector3(2.06f, .3f, .36f), black);
            SimpleCar.Part(b, PrimitiveType.Cube, new Vector3(0, y0 + .62f, 3.55f), new Vector3(2.06f, .36f, .34f), black);
            SimpleCar.Part(b, PrimitiveType.Cube, new Vector3(0, y0 + 2.86f, -.62f), new Vector3(1.26f, .24f, 1.46f), black); // roof A/C

            // sliding door on the curb (right, +x) side
            var d = new GameObject("Door");
            d.transform.SetParent(body, false);
            SimpleCar.Part(d, PrimitiveType.Cube, new Vector3(1.02f, y0 + 1.56f, -.15f), new Vector3(.05f, 1.96f, 1.12f), paint);
            SimpleCar.Part(d, PrimitiveType.Cube, new Vector3(1.05f, y0 + 2.15f, -.12f), new Vector3(.02f, .76f, 1.06f), glass);
            door = d.transform; doorClosedPos = door.localPosition;

            var tyre = MatLib.Flat(MatLib.Hex(0x161617), .08f);
            var rim = MatLib.Make(MatLib.Hex(0x9aa0a8), .7f, .85f); rimMats.Add(rim);   // own copy: the shop recolours it
            foreach (var (x, z, front, n) in new[] { (-.88f, 2.35f, true, "FL"), (.88f, 2.35f, true, "FR"), (-.88f, -2.05f, false, "RL"), (.88f, -2.05f, false, "RR") })
            {
                var piv = new GameObject("Wheel_" + n + "_Pivot").transform;
                piv.SetParent(transform, false);
                piv.localPosition = new Vector3(x, WheelRadius, z);
                var spin = new GameObject("Wheel_" + n).transform;
                spin.SetParent(piv, false);
                var t = SimpleCar.Part(spin.gameObject, PrimitiveType.Cylinder, Vector3.zero, new Vector3(.84f, .12f, .84f), tyre);
                t.transform.localRotation = Quaternion.Euler(0, 0, 90);
                var r = SimpleCar.Part(spin.gameObject, PrimitiveType.Cylinder, new Vector3(Mathf.Sign(x) * .02f, 0, 0), new Vector3(.5f, .115f, .5f), rim);
                r.transform.localRotation = Quaternion.Euler(0, 0, 90);
                wheels.Add((piv, spin, front));
            }
        }

        /// <summary>Door animation, t in 0..1: first steps out 12 cm, then slides back 1.1 m.</summary>
        public void SetDoor(float t)
        {
            if (!door) return;
            float o1 = Mathf.Min(1, t / .25f), o2 = Mathf.Max(0, (t - .25f) / .75f);
            door.localPosition = doorClosedPos + new Vector3(Spec.DoorOut * o1, 0, Spec.DoorBack * o2 * (2 - o2));
        }

        public void SetBrakeLights(bool on)
        {
            foreach (var m in tailMats) MatLib.SetEmission(m, MatLib.Hex(0xff1a10) * (on ? 2.2f : .35f));
        }
    }
}
