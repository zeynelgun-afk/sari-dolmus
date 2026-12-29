using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// IMGUI HUD (quick to iterate; can move to UI Toolkit later): money, passengers, mission text,
    /// speedometer, toast, start screen, pause screen and a heading-up minimap / full map (M)
    /// rendered by an orthographic camera into a RenderTexture.
    /// </summary>
    public partial class Hud : MonoBehaviour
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
            game = g; current = this;
            if (Game.Mobile) useGUILayout = false;   // everything is placed by hand: skip IMGUI's layout pass on phones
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
            key = IgnitionKey.Create(g, g.rig.GetComponent<Camera>());   // start screen: the 3D ignition key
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
            TickHints(Time.unscaledDeltaTime);
            var b = game.bus;
            bool full = game.MapOpen;
            var md = Game.Osm && RoadNet.Current != null ? RoadNet.Current.Map : null;
            mapCam.orthographicSize = full ? (md != null ? md.Extent + 40 : City.T / 2 + 30) : 70;
            if (full) mapCam.transform.SetPositionAndRotation(md != null ? new Vector3(md.Centre.x, 200, md.Centre.y) : new Vector3(0, 200, 0), Quaternion.Euler(90, 0, 0));
            else mapCam.transform.SetPositionAndRotation(new Vector3(b.X + b.Fwd.x * 18, 200, b.Z + b.Fwd.z * 18), Quaternion.Euler(90, b.H * Mathf.Rad2Deg, 0));
            var rt = full ? bigRT : mapRT;
            if (mapCam.targetTexture != rt) mapCam.targetTexture = rt;
            if (game.mapRoute != null) game.mapRoute.SetZoom(mapCam.orthographicSize);
            MapOrtho = mapCam.orthographicSize; MapUpDeg = full ? 0 : b.H * Mathf.Rad2Deg;
            // The map camera draws the city a second time (measured 2026-12-06, Radeon 890M, power-saver: ~1.5 ms GPU
            // and up to ~4 ms main thread). While the world runs the minimap is redrawn every second frame (30 Hz at
            // 60 fps; it moves < 1 px per frame); while it stands still (pause, big map, shop, game over) only for two
            // frames after a change, so the big map (M) is drawn once instead of every frame.
            bool still = game.Paused || game.MapOpen || game.ShopOpen || game.IsOver;
            if (still != mapStill || full != mapFull) { mapStill = still; mapFull = full; mapFresh = 2; }
            bool draw = MapEveryFrame || mapFresh > 0 || (!still && (Game.Mobile ? Time.frameCount % 3 == 0 : (Time.frameCount & 1) == 0));
            if (mapFresh > 0) mapFresh--;
            if (mapCam.enabled != draw) mapCam.enabled = draw;
        }

        bool mapStill, mapFull; int mapFresh = 2;
        /// <summary>The map camera's half height (m) and the minimap's heading-up turn (deg; 0 on the big map): map
        /// markers outside MapRoute (the courier's order pins) scale and turn with them.</summary>
        public static float MapOrtho = 70, MapUpDeg;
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
            if (busIcon == null) busIcon = Game.Courier ? MakeMotoIcon() : MakeBusIcon();
            var old = GUI.matrix;
            GUI.matrix = old * Matrix4x4.TRS(c, Quaternion.Euler(0, 0, deg), Vector3.one) * Matrix4x4.TRS(-c, Quaternion.identity, Vector3.one);
            GUI.DrawTexture(new Rect(c.x - len / 4, c.y - len / 2, len / 2, len), busIcon);
            GUI.matrix = old;
        }

        /// <summary>Kurye map marker: the scooter from above, nose up — red body, dark seat, the yellow top box at the
        /// back and the handlebar across the front (same 32 × 64 frame as the dolmuş icon; drawn narrower by its shape).</summary>
        static Texture2D MakeMotoIcon()
        {
            const int Wd = 32, Ht = 64;
            var t = new Texture2D(Wd, Ht, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var ink = new Color(.07f, .08f, .1f, 1); var paint = MatLib.Hex(0xd23a30); var seat = new Color(.12f, .12f, .13f, 1); var box = MatLib.Hex(0xf5b400);
            for (int y = 0; y < Ht; y++)
                for (int x = 0; x < Wd; x++)
                {
                    float u = x + .5f, v = y + .5f;   // v: 0 = rear (bottom), Ht = nose (top)
                    float cx = Mathf.Clamp(u, 13, 19), cy = Mathf.Clamp(v, 12, 56);
                    float d = Mathf.Sqrt((u - cx) * (u - cx) + (v - cy) * (v - cy)) - 4.5f;          // slim body
                    float bx = Mathf.Max(Mathf.Abs(u - 16) - 9.5f, Mathf.Abs(v - 11) - 8.5f);           // top box
                    float bar = Mathf.Max(Mathf.Abs(u - 16) - 12.5f, Mathf.Abs(v - 49) - 1.6f);         // handlebar
                    Color c = Color.clear;
                    if (bx < 0) c = bx > -1.4f ? ink : box;
                    else if (d < 0) c = d > -1.4f ? ink : (v > 22 && v < 40 ? seat : paint);
                    else if (bar < 0) c = ink;
                    else if (Mathf.Min(Mathf.Min(d, bx), bar) < 1.2f) c = new Color(0, 0, 0, .35f * (1 - Mathf.Min(Mathf.Min(d, bx), bar) / 1.2f));
                    t.SetPixel(x, y, c);
                }
            t.Apply(false, true);
            return t;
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
                if (!ReferenceEquals(m.Target.name, navFor) || m.Pickup != navPickup || m.Both != navBoth)
                {
                    navFor = m.Target.name; navPickup = m.Pickup; navBoth = m.Both;
                    navLine = navFor + (Game.Courier ? (navPickup ? " · paketi al" : " · teslim et") : navBoth ? " · yolcu indir, sonra al" : navPickup ? " · yolcu al" : " · yolcu indir");
                    measureC.text = navLine; navLineW = Mathf.Max(300, navName.CalcSize(measureC).x + 24);
                }
                float lw = Mathf.Min(navLineW, W - 40);
                Box(new Rect(c.x - lw / 2, c.y + 60, lw, 26), new Color(.11f, .12f, .14f, .78f));
                GUI.Label(new Rect(c.x - lw / 2, c.y + 61, lw, 24), navLine, navName);
            }
        }
        GUIStyle navName, mapLegend;
        string navFor, navLine; bool navPickup, navBoth; float navLineW;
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
            hudScale = sc; hudW = W;
            // a click anywhere drops the text cursor (a text field that is clicked takes it back right after)
            if (Event.current.type == EventType.MouseDown) GUIUtility.keyboardControl = 0;
            if (Game.Mobile) { MobileGUI(W, H); return; }   // phones: own layout around the on-screen controls (MobileHud.cs)
            if (!game.Started)
            {   // start screen: no driving HUD under it
                StartScreen(W, H);
                DrawToast(W, H);
                typing = GUIUtility.keyboardControl != 0;
                return;
            }

            // stats
            Box(new Rect(14, 14, 100, 62), new Color(1, 1, 1, .92f));
            GUI.Label(new Rect(24, 16, 90, 20), "Kasa", small);
            GUI.Label(new Rect(24, 34, 100, 40), m.Money + " TL", big);   // default font has no ₺ glyph
            Box(new Rect(122, 14, 100, 62), new Color(1, 1, 1, .92f));
            var cr = game.courier;
            if (cr != null)
            {   // kurye: parcels in the top box
                int carried = cr.Carried;
                if (carried != shownCarried) { shownCarried = carried; carriedText = carried + "/" + Courier.MaxOrders; }
                GUI.Label(new Rect(132, 16, 90, 20), "Paket", small);
                GUI.Label(new Rect(132, 34, 100, 40), carriedText, big);
            }
            else
            {
                GUI.Label(new Rect(132, 16, 90, 20), "Yolcu", small);
                GUI.Label(new Rect(132, 34, 100, 40), m.Aboard + "/" + Mission.Cap, big);
            }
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
            string mt = cr != null ? (m.Target == null ? "Sipariş bekleniyor…" : m.Pickup ? "Yeşil dükkâna git, paketi al" : "Turuncu kapıya git, paketi teslim et")
                      : m.Both ? "Turuncu-yeşil durak: önce inen, sonra binen" : m.Pickup ? "Yeşil durağa git, yolcu al" : "Turuncu durakta yolcuları indir";
            float mw = 420; Box(new Rect(W / 2 - mw / 2, 14, mw, 40), Ink);
            GUI.Label(new Rect(W / 2 - mw / 2, 14, mw, 40), mt, mission);
            if (game.Started && !game.MapOpen) NavArrow(W);
            if (cr != null && !game.MapOpen) OrderList(cr);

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
                    ? (cr != null ? (m.Pickup ? "Yeşil yol: dükkâna rota" : "Turuncu yol: teslim adresine rota") + " · numaralı noktalar siparişler"
                                  : m.Both ? "Turuncu yol: inecekler ve binecekler aynı durakta" : m.Pickup ? "Yeşil yol: yolcuya giden rota" : "Turuncu yol: ineceği durağa rota") + " · " + RouteKm(game.mapRoute.Length) + " · Kapatmak için M"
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
                DrawBus(new Vector2(W - s - 14 + s / 2, 14 + s / 2 + 18 * k), 0, Mathf.Max(22, (cr != null ? 2.2f : 7) * k * 1.6f));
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

            if (game.IsOver) { page = Page.None; OverScreen(W, H); }
            else if (game.Paused) PauseScreen(W, H);
            else { page = Page.None; DrawHint(W, H); }
            typing = GUIUtility.keyboardControl != 0;

            if (!game.IsOver || toastUrgent) DrawToast(W, H);   // last: over the menus too (cheat feedback); passengers' chatter not over the game-over card
        }

        // ---------- kurye: the order list (left, under the stats) ----------
        int shownCarried = -1; string carriedText = "";
        /// <summary>Bottom of the order list (HUD units): the first-play tip card goes below it.</summary>
        public float OrderListBottom;
        readonly string[] rowText = new string[Courier.MaxOrders], rowTime = new string[Courier.MaxOrders];
        readonly int[] rowNo = new int[Courier.MaxOrders], rowSec = new int[Courier.MaxOrders];
        readonly bool[] rowPicked = new bool[Courier.MaxOrders];
        GUIStyle rowS, rowTimeS, rowHeadS;

        /// <summary>Up to three rows: number badge (green = collect, orange = deliver, outline = the target), shop →
        /// address, pay, time left (red when under 30 s or late). Strings are rebuilt only when a row changes.</summary>
        void OrderList(Courier cr)
        {
            rowS ??= new GUIStyle(small) { fontSize = 14, wordWrap = false, clipping = TextClipping.Clip, normal = { textColor = Color.white } };
            rowTimeS ??= new GUIStyle(rowS) { alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold };
            rowHeadS ??= new GUIStyle(rowS) { fontSize = 12, normal = { textColor = new Color(.8f, .82f, .85f) } };
            float x = 14, y = 186, w = 420, rh = 34;   // under the nav street line (ends at y 178), clear of it on narrow screens
            int n = Mathf.Min(cr.Orders.Count, Courier.MaxOrders);
            float h = 26 + Mathf.Max(1, n) * rh + 6;
            Box(new Rect(x, y, w, h), new Color(.11f, .12f, .14f, .82f));
            GUI.Label(new Rect(x + 10, y + 4, w - 20, 20), n == 0 ? "SİPARİŞLER · yeni sipariş bekleniyor" : "SİPARİŞLER · Tab: sonraki hedef", rowHeadS);
            for (int i = 0; i < n; i++)
            {
                var o = cr.Orders[i]; float ry = y + 26 + i * rh;
                int sec = Mathf.CeilToInt(o.Left);
                if (rowNo[i] != o.no || rowPicked[i] != o.picked || rowText[i] == null)
                {
                    rowNo[i] = o.no; rowPicked[i] = o.picked;
                    rowText[i] = (o.picked ? "Teslim: " + o.dest.name : o.shop.name + " → " + o.dest.name) + " · " + o.pay + " TL";
                    rowSec[i] = int.MinValue;
                }
                if (rowSec[i] != sec) { rowSec[i] = sec; rowTime[i] = o.Late ? "GEÇ " + Courier.Clock(-o.Left) : Courier.Clock(o.Left); }
                var col = o.picked ? MatLib.Hex(0xff8a1f) : MatLib.Hex(0x37c26b);
                if (o == cr.Focus) Box(new Rect(x + 6, ry, w - 12, rh - 4), new Color(1, 1, 1, .12f));
                Box(new Rect(x + 10, ry + 5, 22, 22), col);
                GUI.Label(new Rect(x + 10, ry + 5, 22, 22), o.no.ToString(), badgeS ??= new GUIStyle(rowS) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, normal = { textColor = Ink } });
                GUI.Label(new Rect(x + 40, ry + 5, w - 136, 22), rowText[i], rowS);
                var tc = o.Late || o.Left < 30 ? MatLib.Hex(0xff5a4a) : Color.white;
                rowTimeS.normal.textColor = tc;
                GUI.Label(new Rect(x + w - 94, ry + 5, 84, 22), rowTime[i], rowTimeS);
            }
            OrderListBottom = y + h;
        }
        GUIStyle badgeS;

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

        /// <summary>Leave the game (the wallet and upgrades are saved by Shop.OnApplicationQuit).</summary>
        public static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

    }
}
