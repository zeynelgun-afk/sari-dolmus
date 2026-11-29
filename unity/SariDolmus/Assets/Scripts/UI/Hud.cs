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
        static string toast; static float toastT;
        public static void Toast(string s) { toast = s; toastT = 2.4f; }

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
            mapRT = new RenderTexture(512, 512, 16) { name = "MapRT" };
            bigRT = new RenderTexture(1024, 1024, 16) { name = "MapRTBig" };
            var go = new GameObject("MapCamera");
            go.transform.SetParent(transform, false);
            mapCam = go.AddComponent<Camera>();
            mapCam.orthographic = true; mapCam.orthographicSize = 70;
            mapCam.targetTexture = mapRT; mapCam.clearFlags = CameraClearFlags.SolidColor; mapCam.backgroundColor = MatLib.Hex(0x3b4048);
            mapCam.nearClipPlane = 1; mapCam.farClipPlane = 300; mapCam.depth = -10;
            white = Texture2D.whiteTexture;
            // the map is a top-down render 200 m up: the city's distance fog washed it out to pale grey
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += MapFogOff;
            UnityEngine.Rendering.RenderPipelineManager.endCameraRendering += MapFogOn;
        }

        bool fogWas;
        void MapFogOff(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera c) { if (c == mapCam) { fogWas = RenderSettings.fog; RenderSettings.fog = false; } }
        void MapFogOn(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera c) { if (c == mapCam) RenderSettings.fog = fogWas; }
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
            toastS = new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Ink } };
            btn = new GUIStyle(GUI.skin.button) { fontSize = 24, fontStyle = FontStyle.Bold };
            btn.normal.textColor = Y; btn.hover.textColor = Y;
            btn.normal.background = Solid(Ink); btn.hover.background = Solid(new Color(.2f, .22f, .26f));
        }

        static Texture2D Solid(Color c) { var t = new Texture2D(1, 1); t.SetPixel(0, 0, c); t.Apply(); return t; }

        void Box(Rect r, Color c) { var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, white); GUI.color = o; }

        void LateUpdate()
        {
            if (toastT > 0) toastT -= Time.unscaledDeltaTime;
            var b = game.bus;
            bool full = game.MapOpen;
            mapCam.orthographicSize = full ? (Game.Osm && RoadNet.Current != null ? RoadNet.Current.Half + 40 : City.T / 2 + 30) : 70;
            if (full) mapCam.transform.SetPositionAndRotation(new Vector3(0, 200, 0), Quaternion.Euler(90, 0, 0));
            else mapCam.transform.SetPositionAndRotation(new Vector3(b.X + b.Fwd.x * 18, 200, b.Z + b.Fwd.z * 18), Quaternion.Euler(90, b.H * Mathf.Rad2Deg, 0));
            var rt = full ? bigRT : mapRT;
            if (mapCam.targetTexture != rt) mapCam.targetTexture = rt;
            if (game.mapRoute != null) game.mapRoute.SetZoom(mapCam.orthographicSize);
        }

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
                string line = m.Target.name + (m.Pickup ? " · yolcu al" : " · yolcu indir");
                Box(new Rect(c.x - 150, c.y + 60, 300, 26), new Color(.11f, .12f, .14f, .78f));
                GUI.Label(new Rect(c.x - 150, c.y + 61, 300, 24), line, navName ??= new GUIStyle(navS) { fontSize = 15 });
            }
        }
        GUIStyle navName, mapLegend;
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
            if (online != null && online.HudLine.Length > 0) GUI.Label(new Rect(16, 96, 420, 20), online.HudLine, small);
            var voice = VoiceChat.Instance;
            if (voice != null && voice.Line.Length > 0) { Box(new Rect(14, 116, 220, 26), Y); GUI.Label(new Rect(22, 118, 210, 22), voice.Line, small); }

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
            GUI.Label(new Rect(W - 188, H - 140, 170, 20), "Kalite: " + QualityMenu.Label + " (G)", small);
            SignalArrows(W, H);

            if (toastT > 0 && !string.IsNullOrEmpty(toast))
            {
                float tw = 420; Box(new Rect(W / 2 - tw / 2, H - 80, tw, 48), Y);
                GUI.Label(new Rect(W / 2 - tw / 2, H - 80, tw, 48), toast, toastS);
            }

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

            if (toastT > 0 && !string.IsNullOrEmpty(toast) && (!game.Started || game.Paused))   // cheat feedback over the menus
            {
                float tw = 420; Box(new Rect(W / 2 - tw / 2, H - 80, tw, 48), Y);
                GUI.Label(new Rect(W / 2 - tw / 2, H - 80, tw, 48), toast, toastS);
            }
        }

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
                Toast("Hile kodu: kasaya +10.000 TL");
            }
            else if (c.Length > 0) Toast("Kod geçersiz");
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
