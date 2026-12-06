using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// IMGUI HUD (quick to iterate; can move to UI Toolkit later): money, passengers, mission text,
    /// speedometer, toast, start screen, pause screen and a heading-up minimap / full map (M)
    /// rendered by an orthographic camera into a RenderTexture.
    /// </summary>
    public class Hud : MonoBehaviour
    {
        // ---------- subtitles (toasts) ----------
        // One line on screen at a time with a short queue behind it, so a passenger's sentence is not wiped by the
        // next message. Display time grows with the length. Urgent short feedback (crash, red-light fine, key
        // toggles) jumps the queue; the line it interrupts comes back right after it with the time it had left.
        const int QueueCap = 3;
        static readonly string[] queue = new string[QueueCap];
        static readonly float[] queueT = new float[QueueCap];
        static int queued;
        static string toast; static float toastT; static bool toastUrgent;

        /// <summary>Reading time: 2.5 s minimum, about 0.06 s per character, at most 7 s.</summary>
        public static float ToastSeconds(string s) => Mathf.Clamp(1.2f + .06f * s.Length, 2.5f, 7f);

        public static void Toast(string s, bool urgent = false)
        {
            if (string.IsNullOrEmpty(s)) return;
            float dur = ToastSeconds(s);
            if (toastT > 0 && s == toast) { toastT = Mathf.Max(toastT, dur); return; }   // same line again: keep it up
            for (int i = 0; i < queued; i++) if (queue[i] == s) return;                    // already waiting
            if (toastT <= 0) { ShowToast(s, dur, urgent); return; }
            if (urgent)
            {
                if (!toastUrgent && toastT > .8f) Enqueue(toast, toastT, front: true);    // resume the interrupted line
                ShowToast(s, dur, true);
                return;
            }
            Enqueue(s, dur, front: false);
        }

        static void ShowToast(string s, float dur, bool urgent) { toast = s; toastT = dur; toastUrgent = urgent; }

        static void Enqueue(string s, float dur, bool front)
        {
            if (queued == QueueCap)
            {   // full: an interrupted line pushes out the newest waiting one, a new line the oldest
                if (front) queued--;
                else { for (int i = 1; i < queued; i++) { queue[i - 1] = queue[i]; queueT[i - 1] = queueT[i]; } queued--; }
            }
            if (front)
            {
                for (int i = queued; i > 0; i--) { queue[i] = queue[i - 1]; queueT[i] = queueT[i - 1]; }
                queue[0] = s; queueT[0] = dur;
            }
            else { queue[queued] = s; queueT[queued] = dur; }
            queued++;
        }

        static void NextToast()
        {
            toast = null; toastUrgent = false;
            if (queued == 0) return;
            ShowToast(queue[0], queueT[0], false);
            for (int i = 1; i < queued; i++) { queue[i - 1] = queue[i]; queueT[i - 1] = queueT[i]; }
            queue[--queued] = null;
        }

        public static void TestClearToasts() => ClearToasts();
        static void ClearToasts() { toast = null; toastT = 0; queued = 0; for (int i = 0; i < QueueCap; i++) queue[i] = null; }

        /// <summary>Tests: the line on screen, how many wait, and the box it was laid out in (HUD units, 720 high).</summary>
        public static string ToastShown => toastT > 0 ? toast : null;
        public static int ToastQueued => queued;
        public static string TestQueued(int i) => i < queued ? queue[i] : null;
        public static Rect ToastBox;
        public static int ToastLines;

        public Game game;
        Camera mapCam; RenderTexture mapRT, bigRT;   // minimap 512², big map (M) 1024²
        GUIStyle speedS, unitS;
        int lastKmh = -1; string kmhText = "0";
        GUIStyle big, small, title, body, btn, mission, toastS;
        Texture2D white;
        static readonly Color Y = MatLib.Hex(0xf5b400), Ink = MatLib.Hex(0x1d1f24);

        public void Init(Game g)
        {
            game = g;
            ClearToasts();   // statics outlive a scene reload
            mapRT = new RenderTexture(512, 512, 16) { name = "MapRT" };
            bigRT = new RenderTexture(1024, 1024, 16) { name = "MapRTBig" };
            var go = new GameObject("MapCamera");
            go.transform.SetParent(transform, false);
            mapCam = go.AddComponent<Camera>();
            mapCam.orthographic = true; mapCam.orthographicSize = 70;
            mapCam.targetTexture = mapRT; mapCam.clearFlags = CameraClearFlags.SolidColor; mapCam.backgroundColor = MatLib.Hex(0x3b4048);
            mapCam.nearClipPlane = 1; mapCam.farClipPlane = 300; mapCam.depth = -10;
            // the map renders every frame: skip what it never shows. Shadows: the camera is 200 m up, beyond the 150 m
            // shadow distance, so its four 4096² cascades were drawn and cleared for nothing; no opaque / depth copies
            // (nothing reads them); SSAO is switched off around its render (MapFogOff / MapFogOn). Measured 2026-12-06.
            var md = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(mapCam);
            md.renderShadows = false; md.renderPostProcessing = false;
            md.requiresColorOption = UnityEngine.Rendering.Universal.CameraOverrideOption.Off;
            md.requiresDepthOption = UnityEngine.Rendering.Universal.CameraOverrideOption.Off;
            md.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.None;
            md.stopNaN = false; md.dithering = false;
            white = Texture2D.whiteTexture;
            // the map is a top-down render 200 m up: the city's distance fog washed it out to pale grey
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += MapFogOff;
            UnityEngine.Rendering.RenderPipelineManager.endCameraRendering += MapFogOn;
        }

        bool fogWas;
        /// <summary>Tests (PerfBench): render the map with SSAO as before.</summary>
        public static bool MapSsao;
        void MapFogOff(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera c) { if (c == mapCam) { fogWas = RenderSettings.fog; RenderSettings.fog = false; if (!MapSsao) QualityMenu.SuspendSsao(true); } }
        void MapFogOn(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera c) { if (c == mapCam) { RenderSettings.fog = fogWas; QualityMenu.SuspendSsao(false); } }
        void OnDestroy()
        {
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= MapFogOff;
            UnityEngine.Rendering.RenderPipelineManager.endCameraRendering -= MapFogOn;
        }

        void Styles()
        {
            if (big != null) return;
            big = new GUIStyle(GUI.skin.label) { fontSize = 30, fontStyle = FontStyle.Bold, normal = { textColor = Ink } };
            small = new GUIStyle(GUI.skin.label) { fontSize = 14, normal = { textColor = new Color(.36f, .37f, .4f) } };
            title = new GUIStyle(GUI.skin.label) { fontSize = 46, fontStyle = FontStyle.Bold, normal = { textColor = Ink } };
            body = new GUIStyle(GUI.skin.label) { fontSize = 16, wordWrap = true, normal = { textColor = new Color(.24f, .25f, .28f) } };
            mission = new GUIStyle(GUI.skin.label) { fontSize = 22, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
            toastS = new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = true, clipping = TextClipping.Overflow, normal = { textColor = Ink } };
            lineS = new GUIStyle(small) { wordWrap = false, clipping = TextClipping.Overflow };
            btn = new GUIStyle(GUI.skin.button) { fontSize = 24, fontStyle = FontStyle.Bold };
            btn.normal.textColor = Y; btn.hover.textColor = Y;
            btn.normal.background = Solid(Ink); btn.hover.background = Solid(new Color(.2f, .22f, .26f));
        }

        static Texture2D Solid(Color c) { var t = new Texture2D(1, 1); t.SetPixel(0, 0, c); t.Apply(); return t; }

        void Box(Rect r, Color c) { var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, white); GUI.color = o; }

        void LateUpdate()
        {
            if (toastT > 0) toastT -= Time.unscaledDeltaTime;
            if (toastT <= 0 && queued > 0) NextToast();
            var b = game.bus;
            bool full = game.MapOpen;
            mapCam.orthographicSize = full ? (Game.Osm && RoadNet.Current != null ? RoadNet.Current.Half + 40 : City.T / 2 + 30) : 70;
            if (full) mapCam.transform.SetPositionAndRotation(new Vector3(0, 200, 0), Quaternion.Euler(90, 0, 0));
            else mapCam.transform.SetPositionAndRotation(new Vector3(b.X + b.Fwd.x * 18, 200, b.Z + b.Fwd.z * 18), Quaternion.Euler(90, b.H * Mathf.Rad2Deg, 0));
            var rt = full ? bigRT : mapRT;
            if (mapCam.targetTexture != rt) mapCam.targetTexture = rt;
            if (game.mapRoute != null) game.mapRoute.SetZoom(mapCam.orthographicSize);
            // The map camera draws the city a second time (measured 2026-12-06, Radeon 890M, power-saver: ~1.5 ms GPU
            // and up to ~4 ms main thread). While the world runs the minimap is redrawn every second frame (30 Hz at
            // 60 fps; it moves < 1 px per frame); while it stands still (pause, big map, shop, game over) only for two
            // frames after a change, so the big map (M) is drawn once instead of every frame.
            bool still = game.Paused || game.MapOpen || game.ShopOpen || game.IsOver;
            if (still != mapStill || full != mapFull) { mapStill = still; mapFull = full; mapFresh = 2; }
            bool draw = MapEveryFrame || mapFresh > 0 || (!still && (Time.frameCount & 1) == 0);
            if (mapFresh > 0) mapFresh--;
            if (mapCam.enabled != draw) mapCam.enabled = draw;
        }

        bool mapStill, mapFull; int mapFresh = 2;
        /// <summary>Tests (PerfBench legacy A/B): redraw the map every frame as before.</summary>
        public static bool MapEveryFrame;

        /// <summary>Tests: the minimap / big map render target.</summary>
        public RenderTexture MapTexture(bool big) => big ? bigRT : mapRT;

        Texture2D busIcon;

        /// <summary>
        /// Map marker: a dolmuş seen from above, nose up — white body with a dark outline, tinted windscreen at the
        /// front, the yellow roof "DOLMUŞ" sign and mirrors, so it reads as our van and not as a yellow box.
        /// </summary>
        static Texture2D MakeBusIcon()
        {
            const int Wd = 32, Ht = 64;
            var t = new Texture2D(Wd, Ht, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var ink = new Color(.07f, .08f, .1f, 1); var body = new Color(.97f, .97f, .95f, 1);
            var glass = new Color(.18f, .3f, .42f, 1); var sign = MatLib.Hex(0xf5b400); var roof = new Color(.86f, .87f, .88f, 1);
            for (int y = 0; y < Ht; y++)
                for (int x = 0; x < Wd; x++)
                {
                    float u = x + .5f, v = y + .5f;   // v: 0 = rear (bottom), Ht = nose (top)
                    // rounded body rectangle x 5..27, y 3..61, corner radius 5
                    float cx = Mathf.Clamp(u, 10, 22), cy = Mathf.Clamp(v, 8, 56);
                    float d = Mathf.Sqrt((u - cx) * (u - cx) + (v - cy) * (v - cy)) - 5f;   // < 0 inside
                    Color c = Color.clear;
                    if (d < 0)
                    {
                        c = d > -1.6f ? ink : body;
                        if (d <= -1.6f)
                        {
                            if (v > 47 && v < 57 && u > 7.5f && u < 24.5f) c = glass;                               // windscreen
                            else if (v > 8 && v < 46 && u > 9 && u < 23) c = roof;                                  // roof panel
                            if (v > 33 && v < 41 && u > 11 && u < 21) c = sign;                                     // roof sign
                            if (v > 5 && v < 7.5f && u > 8 && u < 24) c = glass;                                    // rear glass
                        }
                    }
                    else if (v > 47 && v < 51 && (u < 5 && u > 1.5f || u > 27 && u < 30.5f)) c = ink;             // mirrors
                    else if (d < 1.2f) c = new Color(0, 0, 0, .35f * (1 - d / 1.2f));                              // soft shadow edge
                    t.SetPixel(x, y, c);
                }
            t.Apply(false, true);
            return t;
        }

        /// <summary>Bus marker centred on `c` (HUD units), rotated `deg` clockwise (0 = nose up).</summary>
        void DrawBus(Vector2 c, float deg, float len)
        {
            if (busIcon == null) busIcon = MakeBusIcon();
            var old = GUI.matrix;
            GUI.matrix = old * Matrix4x4.TRS(c, Quaternion.Euler(0, 0, deg), Vector3.one) * Matrix4x4.TRS(-c, Quaternion.identity, Vector3.one);
            GUI.DrawTexture(new Rect(c.x - len / 4, c.y - len / 2, len / 2, len), busIcon);
            GUI.matrix = old;
        }

        Texture2D arrowTex;

        /// <summary>White up-pointing arrow, tinted per use.</summary>
        static Texture2D MakeArrow()
        {
            var t = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float u = (x - 31.5f) / 32f, v = (63 - y) / 63f;            // v: 0 = tip (top), 1 = bottom
                    bool head = v < .55f && Mathf.Abs(u) < v / .55f * .95f;
                    bool shaft = v >= .55f && Mathf.Abs(u) < .28f;
                    t.SetPixel(x, y, head || shaft ? Color.white : Color.clear);
                }
            t.Apply(false, true);
            return t;
        }

        /// <summary>Navigation: arrow towards the target relative to the bus heading + distance (works in every camera).</summary>
        void NavArrow(float W)
        {
            var b = game.bus; var m = game.mission;
            if (m.Target == null) return;
            if (arrowTex == null) arrowTex = MakeArrow();
            float dx = m.Target.px - b.X, dz = m.Target.pz - b.Z;
            float dist = Mathf.Sqrt(dx * dx + dz * dz);
            var route = game.mapRoute;
            if (route != null && route.HasRoute)
            {   // real map: aim at the route ~25 m ahead (turn here), and show the driving distance
                dx = route.Ahead.x - b.X; dz = route.Ahead.y - b.Z;
                dist = route.Length;
            }
            float bearing = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
            float rel = Mathf.DeltaAngle(b.H * Mathf.Rad2Deg, bearing);
            var c = new Vector2(W / 2, 92);
            Box(new Rect(c.x - 44, c.y - 34, 88, 92), new Color(.11f, .12f, .14f, .78f));
            var old = GUI.matrix;
            // rotate in the scaled HUD space (GUIUtility.RotateAroundPivot expects unscaled screen coordinates)
            GUI.matrix = old * Matrix4x4.TRS(c, Quaternion.Euler(0, 0, rel), Vector3.one) * Matrix4x4.TRS(-c, Quaternion.identity, Vector3.one);
            var oc = GUI.color; GUI.color = m.Pickup ? MatLib.Hex(0x37c26b) : MatLib.Hex(0xff8a1f);
            GUI.DrawTexture(new Rect(c.x - 22, c.y - 26, 44, 44), arrowTex);
            GUI.color = oc; GUI.matrix = old;
            GUI.Label(new Rect(c.x - 44, c.y + 22, 88, 30), dist < 1000 ? Mathf.RoundToInt(dist / 5) * 5 + " m" : (dist / 1000f).ToString("F1") + " km", navS);
            // real map: the stop's street under the arrow ("80. Yıl Caddesi · yolcu al")
            if (!string.IsNullOrEmpty(m.Target.name))
            {
                // built and measured only when the target changes ("Şehit Jandarma Sefa İzbudak Sokak · yolcu indir"
                // is ~400 px: it ran out of the old fixed 300 px box)
                navName ??= new GUIStyle(navS) { fontSize = 15, wordWrap = false, clipping = TextClipping.Overflow };
                if (!ReferenceEquals(m.Target.name, navFor) || m.Pickup != navPickup)
                {
                    navFor = m.Target.name; navPickup = m.Pickup;
                    navLine = navFor + (navPickup ? " · yolcu al" : " · yolcu indir");
                    measureC.text = navLine; navLineW = Mathf.Max(300, navName.CalcSize(measureC).x + 24);
                }
                float lw = Mathf.Min(navLineW, W - 40);
                Box(new Rect(c.x - lw / 2, c.y + 60, lw, 26), new Color(.11f, .12f, .14f, .78f));
                GUI.Label(new Rect(c.x - lw / 2, c.y + 61, lw, 24), navLine, navName);
            }
        }
        GUIStyle navName, mapLegend;
        string navFor, navLine; bool navPickup; float navLineW;
        static string RouteKm(float m) => m < 1000 ? Mathf.RoundToInt(m / 10) * 10 + " m" : (m / 1000f).ToString("F1") + " km";

        /// <summary>Indicator tell-tales above the speedometer: green arrows flashing with the lamps (Q / E / F).</summary>
        void SignalArrows(float W, float H)
        {
            var s = game.signals;
            if (s == null || (s.Side == 0 && !s.Hazard)) return;
            if (arrowTex == null) arrowTex = MakeArrow();
            Box(new Rect(W - 168, H - 186, 150, 40), new Color(.11f, .12f, .14f, .78f));
            var old = GUI.matrix; var oc = GUI.color;
            for (int i = 0; i < 2; i++)
            {
                bool active = s.Hazard || (i == 0 ? s.Side < 0 : s.Side > 0);
                if (!active) continue;
                bool lit = i == 0 ? s.LeftLit : s.RightLit;
                var c = new Vector2(i == 0 ? W - 138 : W - 48, H - 166);
                GUI.matrix = old * Matrix4x4.TRS(c, Quaternion.Euler(0, 0, i == 0 ? -90 : 90), Vector3.one) * Matrix4x4.TRS(-c, Quaternion.identity, Vector3.one);
                GUI.color = lit ? MatLib.Hex(0x3cff6a) : new Color(.2f, .32f, .22f, .9f);
                GUI.DrawTexture(new Rect(c.x - 15, c.y - 15, 30, 30), arrowTex);
                GUI.matrix = old;
            }
            GUI.color = oc;
            if (s.Hazard) GUI.Label(new Rect(W - 120, H - 178, 54, 24), "DÖRTLÜ", hazS ??= new GUIStyle(small) { fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = MatLib.Hex(0xff5a4a) } });
        }
        GUIStyle hazS;

        GUIStyle navS;

        void OnGUI()
        {
            Styles();
            if (navS == null) navS = new GUIStyle(mission) { fontSize = 20, fontStyle = FontStyle.Bold };
            if (game.ShopOpen) return;   // ShopScreen draws its own panel (with the wallet)
            // scale the 720p layout to any resolution (QHD made it tiny before)
            float sc = Screen.height / 720f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(sc, sc, 1));
            var b = game.bus; var m = game.mission;
            float W = Screen.width / sc, H = 720f;

            // stats
            Box(new Rect(14, 14, 100, 62), new Color(1, 1, 1, .92f));
            GUI.Label(new Rect(24, 16, 90, 20), "Kasa", small);
            GUI.Label(new Rect(24, 34, 100, 40), m.Money + " TL", big);   // default font has no ₺ glyph
            Box(new Rect(122, 14, 100, 62), new Color(1, 1, 1, .92f));
            GUI.Label(new Rect(132, 16, 90, 20), "Yolcu", small);
            GUI.Label(new Rect(132, 34, 100, 40), m.Aboard + "/" + Mission.Cap, big);
            if (game.Started) GUI.Label(new Rect(16, 78, 220, 20), "B: Sanayi (mağaza)", small);
            var online = Online.Instance;
            // both lines are as wide as their text (measured only when it changes): five 16-letter driver names ran
            // past the old 420 px online line, a long name past the 220 px voice box
            if (online != null && online.HudLine.Length > 0) GUI.Label(new Rect(16, 96, Mathf.Min(W - 250, Measure(online.HudLine, ref onlineTxt, ref onlineW, lineS)), 20), online.HudLine, lineS);
            var voice = VoiceChat.Instance;
            if (voice != null && voice.Line.Length > 0)
            {
                float vw = Mathf.Max(206, Measure(voice.Line, ref voiceTxt, ref voiceW, lineS));
                Box(new Rect(14, 116, vw + 14, 26), Y); GUI.Label(new Rect(22, 118, vw, 22), voice.Line, lineS);
            }

            // mission
            string mt = m.Pickup ? "Yeşil durağa git, yolcu al" : "Turuncu durakta yolcuları indir";
            float mw = 420; Box(new Rect(W / 2 - mw / 2, 14, mw, 40), Ink);
            GUI.Label(new Rect(W / 2 - mw / 2, 14, mw, 40), mt, mission);
            if (game.Started && !game.MapOpen) NavArrow(W);

            // minimap (heading-up) / big map
            if (game.MapOpen)
            {
                float s = Mathf.Min(W * .92f, H * .85f);
                Box(new Rect(0, 0, W, H), new Color(.08f, .1f, .12f, .6f));
                GUI.DrawTexture(new Rect(W / 2 - s / 2, H / 2 - s / 2, s, s), bigRT);
                // where we are: north-up map centred on the origin
                float half = mapCam.orthographicSize;
                var at = new Vector2(W / 2 + b.X / half * s / 2, H / 2 - b.Z / half * s / 2);
                if (at.x > W / 2 - s / 2 && at.x < W / 2 + s / 2 && at.y > H / 2 - s / 2 && at.y < H / 2 + s / 2) DrawBus(at, b.H * Mathf.Rad2Deg, 44);
                string legend = game.mapRoute != null && game.mapRoute.HasRoute
                    ? (m.Pickup ? "Yeşil yol: yolcuya giden rota" : "Turuncu yol: ineceği durağa rota") + " · " + RouteKm(game.mapRoute.Length) + " · Kapatmak için M"
                    : "Kapatmak için M";
                GUI.Label(new Rect(W / 2 - s / 2, H / 2 + s / 2 + 4, s, 24), legend, mapLegend ??= new GUIStyle(body) { normal = { textColor = Color.white }, fontStyle = FontStyle.Bold });
            }
            else
            {
                float s = Mathf.Min(200, W * .25f);
                Box(new Rect(W - s - 18, 10, s + 8, s + 8), Color.white);
                GUI.DrawTexture(new Rect(W - s - 14, 14, s, s), mapRT);
                // dolmuş marker at map centre offset (camera is 18 m ahead of the bus); the van is ~7 m long
                float k = s / (2 * 70f);
                DrawBus(new Vector2(W - s - 14 + s / 2, 14 + s / 2 + 18 * k), 0, Mathf.Max(22, 7 * k * 1.6f));
            }

            // speedometer
            Box(new Rect(W - 168, H - 120, 150, 100), b.Slide > .5f ? MatLib.Hex(0xff4b3a) : Y);
            Box(new Rect(W - 164, H - 116, 142, 92), Ink);
            if (speedS == null)   // cached: OnGUI runs several times per frame
            {
                speedS = new GUIStyle(big) { fontSize = 50, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
                unitS = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(.79f, .8f, .82f) } };
            }
            int kmh = Mathf.RoundToInt(Mathf.Abs(b.V) * 3.6f);
            if (kmh != lastKmh) { lastKmh = kmh; kmhText = kmh.ToString(); }
            GUI.Label(new Rect(W - 164, H - 114, 142, 60), kmhText, speedS);
            GUI.Label(new Rect(W - 164, H - 58, 142, 24), "km/s", unitS);
            // "Kalite: Otomatik: Yüksek (G)" did not fit the old 170 px box: right-aligned to the speedometer edge
            string ql = QualityMenu.Label;
            if (!ReferenceEquals(ql, qualityFor)) { qualityFor = ql; qualityText = "Kalite: " + ql + " (G)"; }
            GUI.Label(new Rect(W - 318, H - 140, 300, 20), qualityText, qualityS ??= new GUIStyle(lineS) { alignment = TextAnchor.UpperRight });
            SignalArrows(W, H);

            if (game.Started && !game.Paused) settingsOpen = false;   // leaving the menu closes the settings page
            if (!game.Started) Dialog("Sarı Dolmuş",
                "Bulutlu bir günde şehirde dolmuş sürüyorsun. Duraktaki yolcuları al, gitmek istedikleri durağa bırak, kasayı doldur.\n\n" +
                "• Yeşil halkalı durağa yanaş ve dur: sürgülü kapı açılır, yolcular biner.\n" +
                "• Turuncu halkalı durağa götür ve dur: ücreti alırsın.\n" +
                "• Hızlı girdiğin virajda minibüs kayar. Boşlukla el frenini çekip drift atabilirsin.\n" +
                "• W A S D sür (S durunca geri vites) · Boşluk el freni · C kamera (dış / üst / sürücü / yolcu) · H korna\n" +
                "• Q sol sinyal · E sağ sinyal (direksiyon düzelince kendi söner) · F dörtlü\n" +
                "• N gündüz / gün batımı / gece / dolunay · K bulutlu / güneşli / yağmur / kar / rüzgâr / fırtına (karda yol kayar). Ayarlar'dan mevsim ve otomatik hava.\n" +
                "• Y arcade yardımı · G kalite · fareyle sürükle: etrafa bak · M harita (gerçek haritada rota çizer) · Esc duraklat\n" +
                "• B sanayi (mağaza): kasadaki parayla motor, lastik, fren, süspansiyon, konfor ve görünüm yükseltmeleri. Kasa kaydedilir.\n" +
                "• Kırmızı ışıkta geçme: −50 TL. Yayaya çarparsan oyun biter! Bazı yolcular kaldırımda el kaldırarak bekler.",
                "Kontağı çevir", () => game.StartGame(), W, withCode: true);
            else if (game.IsOver) Dialog("Oyun bitti",
                game.OverReason + "\n\nKasa: " + m.Money + " TL\n\nSürücü olarak yayalara her zaman yol vermelisin. Yeniden denemek için düğmeye bas (ya da Enter).",
                "Yeniden başla", () => game.Restart(), W);
            else if (game.Paused) Dialog("Durduruldu", "Oyun donduruldu. Esc ya da aşağıdaki düğmeyle devam et.", "Devam et", () => game.SetPaused(false), W, withCode: true);

            DrawToast(W, H);   // last: over the menus too (cheat feedback)
        }

        // ---------- subtitle box: sized to its text, laid out only when the text or the HUD width changes ----------
        readonly GUIContent toastC = new GUIContent(), measureC = new GUIContent();
        string toastLaid; float toastLaidW; Rect toastTextR;
        string onlineTxt, voiceTxt, qualityFor, qualityText = "";
        float onlineW, voiceW;
        GUIStyle lineS, qualityS;

        void DrawToast(float W, float H)
        {
            if (toastT <= 0 || string.IsNullOrEmpty(toast)) return;
            if (!ReferenceEquals(toast, toastLaid) || W != toastLaidW) LayoutToast(W, H);
            Box(ToastBox, Y);
            GUI.Label(toastTextR, toast, toastS);
        }

        /// <summary>One line as wide as the text; longer text wraps inside ~70 % of the screen (clear of the
        /// speedometer) and the box grows to the wrapped height.</summary>
        void LayoutToast(float W, float H)
        {
            toastLaid = toast; toastLaidW = W;
            const float padX = 20, padY = 9;
            float maxW = Mathf.Max(320, Mathf.Min(W * .7f, W - 2 * 190));
            toastC.text = toast;
            float one = toastS.CalcSize(toastC).x + 2 * padX + 4;   // CalcSize ignores wrapping: the single-line width
            float w = Mathf.Clamp(one, 200, maxW);
            float textH = toastS.CalcHeight(toastC, w - 2 * padX);
            float h = Mathf.Max(48, textH + 2 * padY);
            ToastBox = new Rect(W / 2 - w / 2, H - 32 - h, w, h);
            toastTextR = new Rect(ToastBox.x + padX, ToastBox.y + padY, w - 2 * padX, h - 2 * padY);
            ToastLines = Mathf.Max(1, Mathf.RoundToInt(textH / Mathf.Max(1, toastS.lineHeight)));
        }

        /// <summary>Width of a one-line label, recomputed only when its text changes.</summary>
        float Measure(string s, ref string last, ref float w, GUIStyle st)
        {
            if (!ReferenceEquals(s, last)) { last = s; measureC.text = s; w = st.CalcSize(measureC).x + 6; }
            return w;
        }

        /// <summary>Tests: width of a text in the mission-bar style (the bar is 420 wide).</summary>
        public float MissionTextWidth(string s) { if (mission == null) return -1; measureC.text = s; return mission.CalcSize(measureC).x; }
        /// <summary>Tests: width of the street line under the nav arrow.</summary>
        public float NavLineWidth(string s) { if (navName == null) return -1; measureC.text = s; return navName.CalcSize(measureC).x; }

        // ---------- driver name (start screen) ----------
        /// <summary>Space/Enter may start the game: a driver name is set and no text field has the focus.</summary>
        public static bool CanStart => !typing && !string.IsNullOrEmpty(GameSettings.PlayerName);
        static bool typing;
        string nameDraft;

        void NameRow(Rect r)
        {
            if (nameDraft == null) nameDraft = GameSettings.PlayerName;
            GUI.Label(new Rect(r.x, r.y, 92, r.height), "Adın", codeLabel);
            GUI.SetNextControlName("name");
            string n = GUI.TextField(new Rect(r.x + 96, r.y, r.width - 96, r.height), nameDraft, 16, codeField);
            if (n != nameDraft) { nameDraft = n; GameSettings.PlayerName = n; }
            if (string.IsNullOrEmpty(GameSettings.PlayerName))
                GUI.Label(new Rect(r.x + 104, r.y, r.width - 110, r.height), "Şoför adını yaz...", small);
        }

        // ---------- cheat code (start and pause menus) ----------
        string code = "";
        GUIStyle codeField, codeBtn, codeLabel;
        public const int CheatMoney = 10000;

        /// <summary>Menu cheat: "123" (or "hileolsun123") puts 10 000 TL into the till (saved like any fare).</summary>
        void TryCode()
        {
            string c = code.Trim().ToLowerInvariant().Replace(" ", "");
            if (c == "123" || c == "hileolsun123")
            {
                game.mission.Money += CheatMoney;
                Toast("Hile kodu: kasaya +10.000 TL", urgent: true);
            }
            else if (c.Length > 0) Toast("Kod geçersiz", urgent: true);
            code = "";
        }

        void CodeRow(Rect r)
        {
            if (codeField == null)
            {
                codeField = new GUIStyle(GUI.skin.textField) { fontSize = 18, alignment = TextAnchor.MiddleLeft };
                codeBtn = new GUIStyle(btn) { fontSize = 16 };
                codeLabel = new GUIStyle(body) { alignment = TextAnchor.MiddleLeft };
            }
            GUI.Label(new Rect(r.x, r.y, 92, r.height), "Hile kodu", codeLabel);
            GUI.SetNextControlName("cheat");
            code = GUI.TextField(new Rect(r.x + 96, r.y, r.width - 96 - 128, r.height), code, 16, codeField);
            bool enter = Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter)
                         && GUI.GetNameOfFocusedControl() == "cheat";
            if (GUI.Button(new Rect(r.x + r.width - 120, r.y, 120, r.height), "Uygula", codeBtn) || enter) TryCode();
        }

        static readonly string VersionText = "Sürüm " + GameVersion.Current;
        GUIStyle versionS, smallBtn, rowS;
        bool settingsOpen;

        /// <summary>Start / pause / game-over card. Menus (withCode) also get Ayarlar, the update button and the cheat code.</summary>
        void Dialog(string head, string text, string button, System.Action onClick, float W, bool withCode = false)
        {
            if (versionS == null)
            {
                versionS = new GUIStyle(small) { alignment = TextAnchor.UpperRight };
                smallBtn = new GUIStyle(btn) { fontSize = 16 };
                rowS = new GUIStyle(body) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold };
            }
            if (withCode && settingsOpen) { SettingsDialog(W); return; }
            bool start = !game.Started;
            // The card grows with its text: the old fixed 290 px text box overflowed into the name / settings / cheat
            // rows on the start screen (the help text is ~25 lines in a 520 px card). The start card is wide instead.
            float H = 720f, w = Mathf.Min(start ? 880 : 560, W - 32);
            float textTop = Game.Osm ? 104 : 84;
            float below = withCode ? (start ? 236 : 188) : 84;     // controls under the text, from the card's bottom
            if (text != dlgText || w != dlgW) { dlgText = text; dlgW = w; dlgTextH = body.CalcHeight(new GUIContent(text), w - 48); }
            float textH = Mathf.Min(dlgTextH, H - 16 - textTop - below);
            float h = textTop + textH + below;
            Box(new Rect(0, 0, W, H), new Color(.08f, .1f, .12f, .45f));
            var r = new Rect(W / 2 - w / 2, H / 2 - h / 2, w, h);
            Box(r, Color.white); Box(new Rect(r.x, r.y, w, 10), Y);
            GUI.Label(new Rect(r.x + 24, r.y + 18, w - 220, 56), head, title);
            GUI.Label(new Rect(r.x + w - 174, r.y + 18, 150, 20), VersionText, versionS);
            // real map: where we are, and the OpenStreetMap credit the ODbL licence requires (own line under the title)
            if (Game.Osm) GUI.Label(new Rect(r.x + 24, r.y + 76, w - 48, 20), start ? "Adana · Çukurova · Huzurevleri — harita © OpenStreetMap katkıda bulunanlar" : "Huzurevleri, Adana · harita © OpenStreetMap katkıda bulunanlar", creditS ??= new GUIStyle(small) { alignment = TextAnchor.UpperLeft });
            var textR = new Rect(r.x + 24, r.y + textTop, w - 48, textH);
            if (dlgTextH <= textH + .5f) GUI.Label(textR, text, body);
            else
            {   // very small windows: the help text scrolls instead of running under the buttons
                dlgScroll = GUI.BeginScrollView(textR, dlgScroll, new Rect(0, 0, w - 66, dlgTextH));
                GUI.Label(new Rect(0, 0, w - 66, dlgTextH), text, body);
                GUI.EndScrollView();
            }
            if (withCode)
            {
                float bw = (w - 48 - 8) / 2;
                if (GUI.Button(new Rect(r.x + 24, r.y + h - 176, bw, 40), "Ayarlar", smallBtn)) settingsOpen = true;
                var up = Updater.Instance;
                if (up != null && up.Available != null)
                {
                    string label = up.Progress >= 0 ? (up.Status ?? "") + (up.Progress < 1 ? " %" + Mathf.RoundToInt(up.Progress * 100) : "") : "Güncelle: " + up.Available;
                    if (GUI.Button(new Rect(r.x + 32 + bw, r.y + h - 176, bw, 40), label, smallBtn)) up.Install();
                }
                else GUI.Label(new Rect(r.x + 32 + bw, r.y + h - 176, bw, 40), string.IsNullOrEmpty(GameVersion.UpdateRepo) ? "" : "Oyun güncel", rowS);
                CodeRow(new Rect(r.x + 24, r.y + h - 124, w - 48, 40));
                if (start) NameRow(new Rect(r.x + 24, r.y + h - 224, w - 48, 40));
            }
            typing = GUIUtility.keyboardControl != 0;   // a text field has the keyboard: Space/Enter must not start the game
            bool needName = start && withCode && string.IsNullOrEmpty(GameSettings.PlayerName);
            // main action + quit (the game had no way out besides closing the window)
            float qw = Mathf.Min(170, (w - 48) * .32f), mw = w - 48 - qw - 8;
            if (GUI.Button(new Rect(r.x + 24, r.y + h - 72, mw, 52), needName ? "Önce adını yaz" : button, btn) && !needName) onClick();
            if (GUI.Button(new Rect(r.x + 32 + mw, r.y + h - 72, qw, 52), "Çıkış", quitS ??= new GUIStyle(btn) { fontSize = 20 })) Quit();
        }

        string dlgText; float dlgW, dlgTextH; Vector2 dlgScroll;
        GUIStyle creditS, quitS;

        /// <summary>Leave the game (the wallet and upgrades are saved by Shop.OnApplicationQuit).</summary>
        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// <summary>Settings: automatic time of day / weather, season (random or fixed), change speed, update check.</summary>
        void SettingsDialog(float W)
        {
            float H = 720f, w = Mathf.Min(560, W - 32), h = 700;
            Box(new Rect(0, 0, W, H), new Color(.08f, .1f, .12f, .45f));
            var r = new Rect(W / 2 - w / 2, H / 2 - h / 2, w, h);
            Box(r, Color.white); Box(new Rect(r.x, r.y, w, 10), Y);
            GUI.Label(new Rect(r.x + 24, r.y + 20, w - 48, 56), "Ayarlar", title);
            GUI.Label(new Rect(r.x + w - 174, r.y + 18, 150, 20), VersionText, versionS);
            float y = r.y + 92, lw = 230, bx = r.x + 24 + lw, bw = w - 48 - lw;
            bool changed = false;
            bool Row(string name, string value)
            {
                GUI.Label(new Rect(r.x + 24, y, lw, 44), name, rowS);
                bool c = GUI.Button(new Rect(bx, y + 2, bw, 40), value, smallBtn);
                y += 54;
                return c;
            }
            if (Row("Gün saati", GameSettings.AutoTime ? "Kendiliğinden ilerler" : "Elle (N tuşu)")) { GameSettings.AutoTime = !GameSettings.AutoTime; changed = true; }
            if (Row("Hava durumu", GameSettings.AutoWeather ? "Mevsime göre rastgele" : "Elle (K tuşu)")) { GameSettings.AutoWeather = !GameSettings.AutoWeather; changed = true; }
            if (Row("Mevsim", GameSettings.SeasonNames[(int)GameSettings.Season])) { GameSettings.Season = (GameSettings.SeasonMode)(((int)GameSettings.Season + 1) % 5); changed = true; }
            if (Row("Değişim hızı", GameSettings.SpeedNames[GameSettings.Speed])) { GameSettings.Speed = (GameSettings.Speed + 1) % 3; changed = true; }
            if (Row("Harita", GameSettings.MapNames[GameSettings.Map]))
            {
                GameSettings.Map = 1 - GameSettings.Map;   // loads the other map's scene (a fresh start)
                settingsOpen = false; game.LoadMap();
                return;
            }
            if (Row("Görüntü kalitesi", QualityMenu.ModeNames[GameSettings.Quality])) QualityMenu.SetMode((GameSettings.Quality + 1) % 4);
            if (Row("Online oyun", GameSettings.Online ? "Açık (diğer şoförleri gör)" : "Kapalı") && Online.Instance != null) Online.Instance.SetEnabled(!GameSettings.Online);
            if (Row("Sesli sohbet", GameSettings.Voice ? "Açık (V: bas-konuş)" : "Kapalı")) GameSettings.Voice = !GameSettings.Voice;
            if (Row("Güncellemeleri denetle", GameSettings.CheckUpdates ? "Açık (açılışta)" : "Kapalı")) { GameSettings.CheckUpdates = !GameSettings.CheckUpdates; }
            var atm = game.atmosphere;
            if (atm != null)
                GUI.Label(new Rect(r.x + 24, y + 4, w - 48, 24),
                    "Şu an: " + Atmosphere.SeasonNames[(int)atm.season] + " · geçişler yumuşak, ayarlar kaydedilir", small);
            if (changed && atm != null) atm.OnSettingsChanged();
            if (GUI.Button(new Rect(r.x + 24, r.y + h - 72, w - 48, 52), "Geri", btn)) settingsOpen = false;
        }
    }
}
