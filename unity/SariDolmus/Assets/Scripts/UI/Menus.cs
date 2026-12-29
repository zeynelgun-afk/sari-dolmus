using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Menus (2026-12-07 redesign; "giriş ekranında çok fazla açıklama var… bir oyun açılış ekranı gibi değil"):
    /// - start screen: the live city with the camera circling the van, the "SARI DOLMUŞ" sign-board logo, the 3D
    ///   ignition key (IgnitionKey) with a one-line hint, the driver name box, vehicle / map chips and round corner
    ///   buttons (Ayarlar, Nasıl oynanır, Çıkış);
    /// - pause and game-over cards in the same style;
    /// - Ayarlar: tabs Görüntü / Ses / Dünya / Oyun, switches, side-by-side choices, sliders and a one-line
    ///   description of the setting under the mouse;
    /// - Nasıl oynanır: every key on one page;
    /// - first-play tips: one short card the first time a situation comes up (HintsSeen bits, kept in the settings).
    /// </summary>
    public partial class Hud
    {
        enum Page { None, Settings, HowTo }
        Page page;
        static Page openPage;   // CanStart (static) must know a page is open
        int settingsTab;
        float hudScale = 1, hudW = 1280;
        IgnitionKey key;
        /// <summary>Tests: the start screen's ignition key.</summary>
        public IgnitionKey Key => key;

        static readonly string VersionText = "Sürüm " + GameVersion.Current;

        /// <summary>Tests: open a page (0 none, 1 Ayarlar, 2 Nasıl oynanır) on a settings tab.</summary>
        public void TestPage(int p, int tab = 0) { page = (Page)p; settingsTab = tab; }
        static Hud current;
        /// <summary>Android's back key: close the open page (Ayarlar, Nasıl oynanır). False when none is open.</summary>
        public static bool ClosePage()
        {
            if (current == null || current.page == Page.None) return false;
            current.page = Page.None; return true;
        }

        // ---------- start ----------
        /// <summary>Space/Enter may start the game: a driver name is set, no text field has the focus, no page is open.</summary>
        public static bool CanStart => !typing && openPage == Page.None && !string.IsNullOrEmpty(GameSettings.PlayerName);
        static bool typing;

        void TryIgnite()
        {
            if (!Game.Mobile && string.IsNullOrEmpty(GameSettings.PlayerName)) { key.Refuse(); focusName = true; return; }
            game.BeginIgnition();
        }
        bool focusName;

        void StartScreen(float W, float H)
        {
            openPage = page;
            // keep text readable over the world: darker towards the top and bottom edges
            Ui.Shade(new Rect(0, 0, W, 230), Color.black, .5f, 0f);
            Ui.Shade(new Rect(0, H - 260, W, 260), Color.black, 0f, .6f);
            key.Hovered = false;
            if (page != Page.None)
            {
                key.Place(new Vector2(.5f, -1f), .09f);   // off screen while a page is open
                DrawPage(W, H);
                return;
            }
            // Esc / Enter with an empty name
            var e = Event.current;
            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.keyCode == KeyCode.Space)
                && GUIUtility.keyboardControl == 0 && string.IsNullOrEmpty(GameSettings.PlayerName)) { key.Refuse(); focusName = true; }

            Logo(W / 2, 34);
            Ui.Shadowed(new Rect(0, 166, W, 24), (Game.Courier ? "Kurye modu · " : "") + (Game.Osm ? "Adana · Çukurova · Huzurevleri" : "Hayali şehir"), 17, new Color(1, 1, 1, .92f), true, 1);

            // the key: bottom centre
            var kc = new Vector2(W / 2, H - 178); const float kr = 70;
            key.Place(new Vector2(kc.x / W, 1 - kc.y / H), kr / H);
            var kRect = new Rect(kc.x - kr, kc.y - kr, kr * 2, kr * 2);
            bool igniting = game.IgnitionT >= 0;
            if (!igniting)
            {
                key.Hovered = Ui.Hover(kRect);
                if (e.type == EventType.MouseDown && e.button == 0 && kRect.Contains(e.mousePosition)) { TryIgnite(); e.Use(); }
                string hint = string.IsNullOrEmpty(GameSettings.PlayerName) ? "Önce aşağıya şoför adını yaz" : "Kontağı çevir: anahtara tıkla ya da Enter";
                Ui.Shadowed(new Rect(0, kc.y + kr + 6, W, 22), hint, 15, new Color(1, 1, 1, key.Hovered ? 1f : .8f), key.Hovered, 1);
            }

            CornerButtons(W);
            NameCard(new Rect(22, H - 102, 300, 80));
            Chips(W, H);
            if (Game.Osm) Ui.Label(new Rect(0, H - 20, W, 16), "Harita © OpenStreetMap katkıda bulunanlar", 11, new Color(1, 1, 1, .5f), false, 1);
        }

        /// <summary>The roof-sign logo: dark-edged yellow plate, "SARI DOLMUŞ", a two-row taxi checker band.</summary>
        void Logo(float cx, float y)
        {
            const string t = "SARI DOLMUŞ"; const int fs = 56;
            float tw = Ui.Width(t, fs, true), w = tw + 84, h = 114;
            var r = new Rect(cx - w / 2, y, w, h);
            Ui.Round(new Rect(r.x + 3, r.y + 9, w, h), new Color(0, 0, 0, .35f), 20);   // drop shadow
            Ui.Round(new Rect(r.x - 5, r.y - 5, w + 10, h + 10), Ui.Ink, 21);              // dark rim
            Ui.Round(r, Ui.Yellow, 16);
            Ui.Shade(new Rect(r.x + 12, r.y + 3, w - 24, h * .42f), Color.white, .3f, 0f);  // gloss
            Ui.Label(new Rect(r.x, r.y + 10, w, 68), t, fs, Ui.Ink, true, 1);
            const float cs = 10;
            int cols = Mathf.FloorToInt((w - 44) / cs);
            float x0 = cx - cols * cs / 2, yb = r.yMax - 30;
            for (int row = 0; row < 2; row++)
                for (int col = 0; col < cols; col++)
                    if (((row + col) & 1) == 0) Ui.Rect(new Rect(x0 + col * cs, yb + row * cs, cs, cs), Ui.Ink);
            Ui.Rect(new Rect(x0, yb - 1, cols * cs, 1), new Color(0, 0, 0, .5f));
        }

        void CornerButtons(float W)
        {
            const float s = 46, gap = 10, top = 22;
            string tip = null; float tipX = 0;
            for (int i = 0; i < 3; i++)
            {
                var rc = new Rect(W - 22 - s - i * (s + gap), top, s, s);
                var icon = i == 0 ? Ui.Icon.Power : i == 1 ? Ui.Icon.Help : Ui.Icon.Gear;
                if (Ui.IconButton(rc, icon))
                {
                    if (i == 0) Quit();
                    else page = i == 1 ? Page.HowTo : Page.Settings;
                }
                if (Ui.Hover(rc)) { tip = i == 0 ? "Çıkış" : i == 1 ? "Nasıl oynanır" : "Ayarlar"; tipX = rc.xMax; }
            }
            if (tip != null) Ui.Shadowed(new Rect(tipX - 300, top + s + 6, 300, 20), tip, 14, Ui.Text, true, 2);
            else Ui.Shadowed(new Rect(W - 322, top + s + 6, 300, 20), VersionText, 12, new Color(1, 1, 1, .6f), false, 2);
        }

        // ---------- driver name ----------
        string nameDraft;
        GUIStyle nameStyle;

        void NameField(Rect rc)
        {
            if (nameDraft == null) nameDraft = GameSettings.PlayerName;
            if (nameStyle == null)
            {
                nameStyle = new GUIStyle(GUI.skin.textField) { fontSize = 18, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(10, 10, 0, 0), border = new RectOffset(0, 0, 0, 0) };
                nameStyle.normal.background = nameStyle.hover.background = nameStyle.focused.background = nameStyle.active.background = null;
                nameStyle.onNormal.background = nameStyle.onHover.background = nameStyle.onFocused.background = nameStyle.onActive.background = null;
                nameStyle.normal.textColor = nameStyle.hover.textColor = nameStyle.focused.textColor = nameStyle.active.textColor = Ui.Text;
                GUI.skin.settings.cursorColor = Ui.Yellow;
            }
            bool focused = GUI.GetNameOfFocusedControl() == "name";
            Ui.Round(rc, focused ? new Color(1, 1, 1, .2f) : new Color(1, 1, 1, Ui.Hover(rc) ? .15f : .1f), 9);
            if (focused) Ui.Round(new Rect(rc.x + 8, rc.yMax - 3, rc.width - 16, 2), Ui.Yellow, 1);
            var e = Event.current;
            if (focused && e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)) { GUIUtility.keyboardControl = 0; e.Use(); }
            GUI.SetNextControlName("name");
            string n = GUI.TextField(rc, nameDraft, 16, nameStyle);
            if (n != nameDraft) { nameDraft = n; GameSettings.PlayerName = n; }
            if (focusName) { focusName = false; GUI.FocusControl("name"); }
            if (string.IsNullOrEmpty(nameDraft) && !focused) Ui.Label(new Rect(rc.x + 10, rc.y, rc.width - 20, rc.height), "Adını yaz…", 16, Ui.Sub);
        }

        void NameCard(Rect r)
        {
            Ui.Round(r, new Color(.06f, .07f, .08f, .72f), 14);
            Ui.Label(new Rect(r.x + 14, r.y + 6, r.width - 28, 22), "Şoför adı (online adın)", 13, Ui.Sub, true);
            NameField(new Rect(r.x + 12, r.y + 32, r.width - 24, 36));
        }

        // ---------- vehicle / map / update chips ----------
        void Chips(float W, float H)
        {
            float x = W - 22, y = H - 64;
            // map: the other map's scene loads (a fresh start screen there)
            string map = Game.Osm ? "Adana · Huzurevleri" : "Hayali şehir";
            if (Chip(ref x, y, Ui.Icon.Map, "Harita", map, true, out bool hm)) { GameSettings.Map = 1 - GameSettings.Map; game.LoadMap(); }
            if (hm) ChipTip(W, y, Game.Osm ? "Tıkla: hayali şehre geç" : "Tıkla: Adana haritasına geç");
            // vehicle: cycle through the owned ones (the scene is rebuilt around it); kurye mode rides the scooter
            x -= 10;
            if (Game.Courier)
            {
                Chip(ref x, y, Ui.Icon.Moto, "Araç", game.bus.Spec.Name, false, out bool hb);
                if (hb) ChipTip(W, y, "Kurye modunda 125 cc motosikletle dağıtım yaparsın");
            }
            else
            {
                int cur = game.bus.Spec.Id, next = -1;
                for (int k = 1; k < VehicleSpec.All.Length && next < 0; k++) { int id = (cur + k) % VehicleSpec.All.Length; if (game.shop.OwnsVehicle(id)) next = id; }
                if (Chip(ref x, y, Ui.Icon.Bus, "Araç", game.bus.Spec.Name, next >= 0, out bool hv) && next >= 0) game.SwitchVehicle(next);
                if (hv) ChipTip(W, y, next >= 0 ? "Tıkla: " + VehicleSpec.All[next].Name + " ile çık" : "e-JEST sanayide (B tuşu) " + Shop.VehiclePrice[1].ToString("N0", Tr) + " TL");
            }
            // mode: dolmuş (passengers) or kurye (parcels on a scooter); the same wallet. The scene restarts in the other mode.
            x -= 10;
            if (Chip(ref x, y, Game.Courier ? Ui.Icon.Box : Ui.Icon.Bus, "Mod", GameSettings.ModeNames[Game.Courier ? 1 : 0], true, out bool hmo))
            {
                GameSettings.Mode = Game.Courier ? 0 : 1;
                game.Restart();
            }
            if (hmo) ChipTip(W, y, Game.Courier ? "Tıkla: dolmuş moduna geç (yolcu taşı)" : "Tıkla: kurye moduna geç (motosikletle paket dağıt, aynı kasa)");
            var up = Updater.Instance;
            if (up != null && up.Available != null)
            {
                string label = up.Progress >= 0 ? (up.Status ?? "") + (up.Progress < 1 ? " %" + Mathf.RoundToInt(up.Progress * 100) : "") : "Güncelle: " + up.Available;
                float uw = Ui.Width(label, 15, true) + 32;
                if (Ui.Button(new Rect(W - 22 - uw, y - 50, uw, 38), label, Ui.Kind.Primary, 15)) up.Install();
            }
        }

        static readonly System.Globalization.CultureInfo Tr = new System.Globalization.CultureInfo("tr-TR");

        bool Chip(ref float right, float y, Ui.Icon icon, string head, string value, bool clickable, out bool hover)
        {
            float w = Mathf.Max(Ui.Width(value, 16, true), Ui.Width(head, 12, true)) + 66;
            var rc = new Rect(right - w, y, w, 46);
            right -= w;
            hover = Ui.Hover(rc);
            Ui.Round(rc, hover && clickable ? new Color(.16f, .17f, .19f, .9f) : new Color(.06f, .07f, .08f, .72f), 14);
            Ui.DrawIcon(new Rect(rc.x + 12, rc.y + 11, 24, 24), icon, hover && clickable ? Ui.Yellow : Ui.Text);
            Ui.Label(new Rect(rc.x + 46, rc.y + 4, w - 50, 16), head, 12, Ui.Sub, true);
            Ui.Label(new Rect(rc.x + 46, rc.y + 20, w - 50, 22), value, 16, Ui.Text, true);
            return clickable && Ui.Tap(rc);
        }

        static void ChipTip(float W, float y, string s) => Ui.Shadowed(new Rect(W - 622, y - 26, 600, 20), s, 14, Ui.Text, true, 2);

        // ---------- pause / game over ----------
        string pauseLine; int pauseMoney = int.MinValue, pauseAboard = -1;

        void PauseScreen(float W, float H)
        {
            openPage = page;
            Ui.Rect(new Rect(0, 0, W, H), new Color(.02f, .03f, .04f, .55f));
            if (page != Page.None) { DrawPage(W, H); return; }
            var m = game.mission;
            int second = game.courier != null ? game.courier.Delivered * 100 + game.courier.Carried : m.Aboard;
            if (m.Money != pauseMoney || second != pauseAboard)
            {
                pauseMoney = m.Money; pauseAboard = second;
                pauseLine = "Kasa " + m.Money.ToString("N0", Tr) + " TL · " + (game.courier != null ? "Teslim " + game.courier.Delivered + " · Paket " + game.courier.Carried + "/" + Courier.MaxOrders : "Yolcu " + m.Aboard + "/" + Mission.Cap);
            }
            float w = 400, h = 374;
            var r = new Rect(W / 2 - w / 2, H / 2 - h / 2, w, h);
            Ui.Card(r);
            Ui.Label(new Rect(r.x, r.y + 26, w, 40), "Mola", 30, Ui.Text, true, 1);
            Ui.Label(new Rect(r.x, r.y + 64, w, 22), pauseLine, 15, Ui.Sub, false, 1);
            float y = r.y + 108, bw = w - 64;
            if (Ui.Button(new Rect(r.x + 32, y, bw, 52), "Devam et", Ui.Kind.Primary, 20)) game.SetPaused(false);
            y += 64;
            if (Ui.Button(new Rect(r.x + 32, y, bw, 46), "Ayarlar")) page = Page.Settings;
            y += 56;
            if (Ui.Button(new Rect(r.x + 32, y, bw, 46), "Nasıl oynanır")) page = Page.HowTo;
            y += 56;
            if (Ui.Button(new Rect(r.x + 32, y, bw, 46), "Çıkış")) Quit();
            Ui.Label(new Rect(r.x, r.yMax - 34, w, 20), "Esc: devam", 13, Ui.Sub, false, 1);
        }

        string overMoney; int overMoneyFor = int.MinValue;

        void OverScreen(float W, float H)
        {
            openPage = Page.None;
            Ui.Rect(new Rect(0, 0, W, H), new Color(.12f, .02f, .02f, .5f));
            var m = game.mission;
            if (m.Money != overMoneyFor) { overMoneyFor = m.Money; overMoney = "Kasa: " + m.Money.ToString("N0", Tr) + " TL"; }
            float w = 470, h = 330;
            var r = new Rect(W / 2 - w / 2, H / 2 - h / 2, w, h);
            Ui.Card(r, false);
            Ui.Round(new Rect(r.x + 22, r.y, w - 44, 4), Ui.Red, 2);
            Ui.Label(new Rect(r.x, r.y + 28, w, 40), "Oyun bitti", 32, Ui.Text, true, 1);
            Ui.Label(new Rect(r.x + 32, r.y + 78, w - 64, 50), game.OverReason ?? "", 19, Ui.Text, false, 1, true);
            Ui.Label(new Rect(r.x, r.y + 130, w, 30), overMoney, 22, Ui.Yellow, true, 1);
            Ui.Label(new Rect(r.x + 32, r.y + 166, w - 64, 24), "Yayalara her zaman yol ver.", 15, Ui.Sub, false, 1);
            float bw = (w - 64 - 12) * .62f;
            if (Ui.Button(new Rect(r.x + 32, r.yMax - 96, bw, 52), "Yeniden başla", Ui.Kind.Primary, 20)) game.Restart();
            if (Ui.Button(new Rect(r.x + 44 + bw, r.yMax - 96, w - 76 - bw, 52), "Çıkış")) Quit();
            Ui.Label(new Rect(r.x, r.yMax - 34, w, 20), "Enter: yeniden başla", 13, Ui.Sub, false, 1);
        }

        // ---------- pages ----------
        void DrawPage(float W, float H)
        {
            var e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape && !game.Started) { page = Page.None; e.Use(); return; }
            Ui.Rect(new Rect(0, 0, W, H), new Color(.02f, .03f, .04f, .45f));
            if (page == Page.Settings) SettingsPage(W, H); else HowToPage(W, H);
        }

        Rect PageCard(float W, float H, float maxW, float maxH, string title)
        {
            float w = Mathf.Min(maxW, W - 40), h = Mathf.Min(maxH, H - 40);
            var r = new Rect(W / 2 - w / 2, H / 2 - h / 2, w, h);
            Ui.Card(r);
            Ui.Label(new Rect(r.x + 32, r.y + 22, w - 200, 42), title, 30, Ui.Text, true);
            if (Ui.IconButton(new Rect(r.xMax - 60, r.y + 22, 38, 38), Ui.Icon.Close)) page = Page.None;
            return r;
        }

        // --- Ayarlar ---
        static readonly string[] Tabs = { "Görüntü", "Ses", "Dünya", "Oyun" };
        static readonly string[] Qualities = { "Otomatik", "Yüksek", "Orta", "Düşük" };
        static readonly string[] Screens = { "Tam ekran", "Pencere" };
        static readonly string[] Maps = { "Adana · Huzurevleri", "Hayali şehir" };
        static readonly string[] Times = { "Kendiliğinden", "Elle (N tuşu)" };
        static readonly string[] Weathers = { "Mevsime göre", "Elle (K tuşu)" };
        static readonly string[] Seasons = { "Rastgele", "İlkbahar", "Yaz", "Sonbahar", "Kış" };
        static readonly string[] Speeds = { "Yavaş", "Normal", "Hızlı" };
        static readonly string[] Percent = MakePercent();
        static string[] MakePercent() { var a = new string[101]; for (int i = 0; i <= 100; i++) a[i] = "%" + i; return a; }

        string desc; Rect rowsArea;

        /// <summary>A settings row: bold name on the left, returns the control's rect on the right. The row under the
        /// mouse lights up and its description goes to the line at the bottom.</summary>
        Rect Row(int i, string name, string d)
        {
            var rc = new Rect(rowsArea.x, rowsArea.y + i * 60, rowsArea.width, 52);
            if (Ui.Hover(rc)) { desc = d; Ui.Round(new Rect(rc.x - 12, rc.y, rc.width + 24, rc.height), new Color(1, 1, 1, .04f), 10); }
            Ui.Label(new Rect(rc.x, rc.y, 240, rc.height), name, 17, Ui.Text, true);
            return new Rect(rc.x + 250, rc.y + 5, rc.width - 250, rc.height - 10);
        }

        string code = "";
        GUIStyle codeStyle;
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

        void SettingsPage(float W, float H)
        {
            var r = PageCard(W, H, 900, 620, "Ayarlar");
            Ui.Label(new Rect(r.xMax - 280, r.y + 30, 205, 24), VersionText, 13, Ui.Sub, false, 2);
            settingsTab = Ui.Segmented(new Rect(r.x + 32, r.y + 80, r.width - 64, 46), Tabs, settingsTab, 17);
            rowsArea = new Rect(r.x + 44, r.y + 148, r.width - 88, r.height - 240);
            desc = null;
            var atm = game.atmosphere;
            bool worldChanged = false;
            switch (settingsTab)
            {
                case 0:
                {
                    int q = Ui.Segmented(Row(0, "Görüntü kalitesi", "Otomatik: kare hızı düşünce kaliteyi kendisi azaltır, toparlanınca geri çıkar. Oyunda G tuşu da kademeyi değiştirir."), Qualities, GameSettings.Quality);
                    if (q != GameSettings.Quality) QualityMenu.SetMode(q);
                    int full = Screen.fullScreenMode == FullScreenMode.Windowed ? 1 : 0;
                    int f2 = Ui.Segmented(Row(1, "Ekran", "Tam ekran ya da pencere. Pencere ekranın dörtte üçü boyutunda açılır, kenarından büyütülebilir."), Screens, full);
                    if (f2 != full)
                    {
                        int dw = Display.main.systemWidth, dh = Display.main.systemHeight;
                        if (f2 == 0) Screen.SetResolution(dw, dh, FullScreenMode.FullScreenWindow);
                        else Screen.SetResolution(dw * 3 / 4, dh * 3 / 4, FullScreenMode.Windowed);
                    }
                    break;
                }
                case 1:
                {
                    float mv = Ui.Slider(Row(0, "Genel ses", "Oyunun bütün sesleri (motor, sokak, yolcular, sesli sohbet)."), GameSettings.MasterVolume, Percent[Mathf.RoundToInt(GameSettings.MasterVolume * 100)]);
                    if (Mathf.Abs(mv - GameSettings.MasterVolume) > .004f) GameSettings.MasterVolume = mv;
                    float av = Ui.Slider(Row(1, "Ortam sesi", "Uzaktan gelen şehir uğultusu, martılar, cırcır böcekleri ve uzak kornalar. En solda tamamen sessiz."), GameSettings.AmbienceVolume, Percent[Mathf.RoundToInt(GameSettings.AmbienceVolume * 100)]);
                    if (Mathf.Abs(av - GameSettings.AmbienceVolume) > .004f) GameSettings.AmbienceVolume = av;
                    bool v = Ui.Switch(Row(2, "Sesli sohbet", "Online oyunda V tuşunu basılı tutup diğer şoförlerle konuş, onları duy."), GameSettings.Voice);
                    if (v != GameSettings.Voice) GameSettings.Voice = v;
                    break;
                }
                case 2:
                {
                    int mp = Ui.Segmented(Row(0, "Harita", "Adana Huzurevleri mahallesinin gerçek sokakları ya da hayali ızgara şehir. Değiştirince oyun o haritada yeniden açılır."), Maps, GameSettings.Map);
                    if (mp != GameSettings.Map) { GameSettings.Map = mp; page = Page.None; game.LoadMap(); return; }
                    int t = Ui.Segmented(Row(1, "Gün saati", "Kendiliğinden: gündüz, gün batımı ve gece sırayla gelir. Elle: N tuşuyla değişir."), Times, GameSettings.AutoTime ? 0 : 1);
                    if ((t == 0) != GameSettings.AutoTime) { GameSettings.AutoTime = t == 0; worldChanged = true; }
                    int wt = Ui.Segmented(Row(2, "Hava durumu", "Mevsime göre: hava kendiliğinden değişir (kışın kar, yazın güneş). Elle: K tuşuyla."), Weathers, GameSettings.AutoWeather ? 0 : 1);
                    if ((wt == 0) != GameSettings.AutoWeather) { GameSettings.AutoWeather = wt == 0; worldChanged = true; }
                    int se = Ui.Segmented(Row(3, "Mevsim", "Yaprakların ve çimin rengi, havanın olasılıkları. Rastgele: her oyunda başka bir mevsim."), Seasons, (int)GameSettings.Season, 14);
                    if (se != (int)GameSettings.Season) { GameSettings.Season = (GameSettings.SeasonMode)se; worldChanged = true; }
                    int sp = Ui.Segmented(Row(4, "Değişim hızı", "Gün saati ve havanın ne kadar sürede değiştiği: yavaş 7 dakika, normal 3 dakika, hızlı 75 saniye."), Speeds, GameSettings.Speed);
                    if (sp != GameSettings.Speed) { GameSettings.Speed = sp; worldChanged = true; }
                    break;
                }
                default:
                {
                    bool on = Ui.Switch(Row(0, "Online oyun", "Diğer şoförlerin dolmuşlarını şehirde gör, onlar da seni görsün. Adın üstünde yazar."), GameSettings.Online);
                    if (on != GameSettings.Online && Online.Instance != null) Online.Instance.SetEnabled(on);
                    bool ar = Ui.Switch(Row(1, "Arcade yardımı", "Daha çok yol tutuşu, daha az kayma. Oyunda Y tuşu da açıp kapatır."), BusController.ArcadeAssist);
                    if (ar != BusController.ArcadeAssist) BusController.ArcadeAssist = ar;
                    bool upd = Ui.Switch(Row(2, "Güncellemeler", "Açılışta yeni sürüm var mı diye bakar; varsa menüde Güncelle düğmesi çıkar."), GameSettings.CheckUpdates);
                    if (upd != GameSettings.CheckUpdates) GameSettings.CheckUpdates = upd;
                    var hr = Row(3, "İpuçları", "İlk oynayışta çıkan kısa ipuçlarını baştan bir kez daha göster.");
                    if (Ui.Button(new Rect(hr.x, hr.y, 220, hr.height), GameSettings.HintsSeen == 0 ? "Hepsi gösterilecek" : "Yeniden göster", Ui.Kind.Secondary, 15) && GameSettings.HintsSeen != 0)
                    { GameSettings.HintsSeen = 0; driveTime = 0; Toast("İpuçları yeniden gösterilecek", urgent: true); }
                    NameField(new Rect(Row(4, "Şoför adı", "Online oyunda dolmuşunun üstünde görünen ad.").x, rowsArea.y + 4 * 60 + 5, 300, 42));
                    var cr = Row(5, "Hile kodu", "Kodu yaz, Uygula'ya bas.");
                    codeStyle ??= new GUIStyle(nameStyle);
                    Ui.Round(new Rect(cr.x, cr.y, 200, cr.height), new Color(1, 1, 1, .1f), 9);
                    GUI.SetNextControlName("cheat");
                    code = GUI.TextField(new Rect(cr.x, cr.y, 200, cr.height), code, 16, codeStyle);
                    var e = Event.current;
                    bool enter = e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && GUI.GetNameOfFocusedControl() == "cheat";
                    if (Ui.Button(new Rect(cr.x + 212, cr.y, 120, cr.height), "Uygula", Ui.Kind.Secondary, 15) || enter) { TryCode(); if (enter) e.Use(); }
                    break;
                }
            }
            if (worldChanged && atm != null) atm.OnSettingsChanged();
            // footer: description of the setting under the mouse, and Tamam
            Ui.Rect(new Rect(r.x + 32, r.yMax - 86, r.width - 64, 1), new Color(1, 1, 1, .08f));
            Ui.Label(new Rect(r.x + 32, r.yMax - 76, r.width - 64 - 190, 56), desc ?? "Bir ayarın üstüne gel: ne işe yaradığı burada yazar.", 15, desc != null ? Ui.Text : Ui.Sub, false, 0, true);
            if (Ui.Button(new Rect(r.xMax - 32 - 170, r.yMax - 70, 170, 48), "Tamam", Ui.Kind.Primary, 19)) page = Page.None;
        }

        // --- Nasıl oynanır ---
        static readonly (string[] keys, string text)[] DriveKeys =
        {
            (new[] { "W", "S" }, "Gaz · fren (dururken S geri vites)"),
            (new[] { "A", "D" }, "Direksiyon"),
            (new[] { "Boşluk" }, "El freni, drift"),
            (new[] { "Q", "E" }, "Sol / sağ sinyal (kendisi söner)"),
            (new[] { "F" }, "Dörtlü"),
            (new[] { "H" }, "Korna"),
            (new[] { "Y" }, "Arcade yardımı"),
        };
        static readonly (string[] keys, string text)[] GameKeys =
        {
            (new[] { "C" }, "Kamera: dış / üst / sürücü / yolcu"),
            (new[] { "Fare" }, "Sürükle: etrafa bak · teker: yakınlaş"),
            (new[] { "M" }, "Büyük harita ve rota"),
            (new[] { "B" }, "Sanayi: yükseltme, boya, araç"),
            (new[] { "N", "K" }, "Gün saati · hava durumu"),
            (new[] { "G" }, "Görüntü kalitesi"),
            (new[] { "V" }, "Bas-konuş (online)"),
            (new[] { "Esc" }, "Mola"),
        };

        static readonly (string[] keys, string text)[] RideKeys =
        {
            (new[] { "W", "S" }, "Gaz · fren (dururken S geri)"),
            (new[] { "A", "D" }, "Gidon: virajda yatarak döner"),
            (new[] { "Boşluk" }, "İki fren birden"),
            (new[] { "Q", "E" }, "Sol / sağ sinyal"),
            (new[] { "F" }, "Dörtlü"),
            (new[] { "H" }, "Korna"),
            (new[] { "Y" }, "Arcade yardımı"),
        };
        static readonly (string[] keys, string text)[] CourierKeys =
        {
            (new[] { "C" }, "Kamera: dış / üst / kask"),
            (new[] { "Fare" }, "Sürükle: etrafa bak · teker: yakınlaş"),
            (new[] { "M" }, "Büyük harita: siparişler ve rota"),
            (new[] { "Tab" }, "Sonraki siparişi hedef yap"),
            (new[] { "B" }, "Sanayi: yükseltme, boya"),
            (new[] { "N", "K" }, "Gün saati · hava durumu"),
            (new[] { "V" }, "Bas-konuş (online)"),
            (new[] { "Esc" }, "Mola"),
        };

        void HowToPage(float W, float H)
        {
            var r = PageCard(W, H, 940, 640, "Nasıl oynanır");
            bool cr = Game.Courier;
            Ui.Label(new Rect(r.x + 32, r.y + 70, r.width - 64, 24), cr ? "Dükkândan paketi al, müşterinin kapısına götür, paket başı para kazan."
                                                                        : "Duraktaki yolcuyu al, gideceği durağa bırak, kasayı doldur.", 17, Ui.Sub);
            float colW = (r.width - 64 - 40) / 2, y0 = r.y + 112;
            KeyColumn(r.x + 32, y0, colW, "SÜRÜŞ", cr ? RideKeys : DriveKeys);
            KeyColumn(r.x + 32 + colW + 40, y0, colW, "KAMERA VE OYUN", cr ? CourierKeys : GameKeys);
            // rules
            float ry = r.yMax - 86 - 104;
            Ui.Round(new Rect(r.x + 24, ry, r.width - 48, 96), new Color(1, 1, 1, .05f), 12);
            if (cr)
            {
                Rule(r.x + 44, ry + 10, Ui.Green, "Yeşil halkalı dükkânın önünde dur: paket kutuya konur. Aynı anda 3 paket taşıyabilirsin.");
                Rule(r.x + 44, ry + 38, MatLib.Hex(0xff8a1f), "Turuncu halkalı kapıda dur: teslim et. Erken gelirsen bahşiş, geç kalırsan ya da çarparsan kesinti.");
            }
            else
            {
                Rule(r.x + 44, ry + 10, Ui.Green, "Yeşil halkalı durakta dur: kapı kendiliğinden açılır, yolcular biner, ücret elden gelir.");
                Rule(r.x + 44, ry + 38, MatLib.Hex(0xff8a1f), "Turuncu halkada yolcu iner (turuncu-yeşilde önce inen, sonra binen). Sarsmazsan bahşiş var.");
            }
            Rule(r.x + 44, ry + 66, Ui.Red, "Kırmızı ışıkta geçmek −50 TL. Yayaya çarpmak oyunu bitirir.");
            if (Ui.Button(new Rect(r.xMax - 32 - 170, r.yMax - 70, 170, 48), "Tamam", Ui.Kind.Primary, 19)) page = Page.None;
        }

        void KeyColumn(float x, float y, float w, string head, (string[] keys, string text)[] rows)
        {
            Ui.Label(new Rect(x, y, w, 20), head, 13, Ui.Yellow, true);
            y += 28;
            foreach (var (keys, text) in rows)
            {
                float kx = x;
                for (int i = 0; i < keys.Length; i++) kx += Ui.KeyCap(kx, y, keys[i], 28, 14) + 6;
                Ui.Label(new Rect(Mathf.Max(kx + 8, x + 118), y - 1, w - 118, 30), text, 16, Ui.Text);
                y += 36;
            }
        }

        static void Rule(float x, float y, Color c, string s)
        {
            Ui.Round(new Rect(x, y + 6, 14, 14), c, 7);
            Ui.Label(new Rect(x + 26, y, 840, 26), s, 15, Ui.Text);
        }

        // ---------- first-play tips ----------
        // new tips go at the end: the seen-bits (HintsSeen) of older saves keep their meaning
        enum Tip { Drive, Arrow, Stop, Drop, Signal, Shop, Camera, Collect, Deliver, Orders, Count }
        static readonly string[][] TipKeys = { new[] { "W", "A", "S", "D" }, new[] { "M" }, new string[0], new string[0], new[] { "Q", "E" }, new[] { "B" }, new[] { "C" },
                                               new string[0], new string[0], new[] { "Tab" } };
        static readonly string[] TipText =
        {
            "W gaz, S fren, A ile D direksiyon. Boşluk el freni.",
            "Üstteki ok yolcunun durağını gösterir. M: büyük harita ve rota.",
            "Yeşil halkanın içinde dur: kapı kendiliğinden açılır, yolcular biner.",
            "Yolcuyu turuncu halkalı durağa götür ve dur. Halka turuncu-yeşilse önce inen iner, sonra bekleyen biner.",
            "Dönerken sinyal ver: Q sol, E sağ. Direksiyon düzelince kendisi söner.",
            "Kasada para birikti: B ile sanayiye git, motoru, lastikleri ya da boyayı yenile.",
            "C ile kamerayı değiştir: dışarıdan, üstten, şoför koltuğundan, yolcu koltuğundan.",
            "Yeşil halkalı dükkânın önünde dur: paket arkadaki kutuya konur.",
            "Paketi turuncu halkalı kapıya götür ve dur. Hızlı gelirsen bahşiş var; çarparsan paket hasar görür.",
            "Soldaki listede siparişlerin ve kalan süre. Aynı anda 3 paket taşıyabilirsin; Tab ile hedefi değiştir.",
        };
        int tipShown = -1; float tipT, driveTime;
        /// <summary>Tests: show a tip even though tests never show them on their own.</summary>
        public void TestShowTip(int tip) { tipShown = tip; tipT = .8f; }
        /// <summary>Tests: the tip on screen (-1 none).</summary>
        public int TipShown => tipShown;

        bool TipDue(Tip t)
        {
            var b = game.bus; var m = game.mission;
            switch (t)
            {
                case Tip.Drive: return driveTime > 1.5f;
                case Tip.Arrow: return driveTime > 12f;
                case Tip.Stop: return !Game.Courier && m.Pickup && m.Target != null && new Vector2(m.Target.px - b.X, m.Target.pz - b.Z).sqrMagnitude < 45f * 45f;
                case Tip.Drop: return !Game.Courier && !m.Pickup && m.Aboard > 0 && m.DoorT < .05f;
                case Tip.Collect: return Game.Courier && m.Pickup && m.Target != null && new Vector2(m.Target.px - b.X, m.Target.pz - b.Z).sqrMagnitude < 45f * 45f;
                case Tip.Deliver: return Game.Courier && game.courier.Carried > 0;
                case Tip.Orders: return Game.Courier && game.courier.Orders.Count >= 2;
                case Tip.Signal: return driveTime > 20f && Mathf.Abs(b.Steer) > .25f && Mathf.Abs(b.V) > 2f && game.signals != null && game.signals.Side == 0;
                case Tip.Shop: return driveTime > 30f && m.Money >= 400;
                case Tip.Camera: return driveTime > 75f;
            }
            return false;
        }

        static readonly Tip[] TipOrder = { Tip.Stop, Tip.Drop, Tip.Collect, Tip.Deliver, Tip.Drive, Tip.Orders, Tip.Arrow, Tip.Signal, Tip.Shop, Tip.Camera };

        void TickHints(float dt)
        {
            if (tipShown >= 0)
            {   // the card stays ~7 s; the clock waits while the game is frozen
                if (!game.Paused && !game.MapOpen && !game.ShopOpen) tipT += dt;
                if (tipT > 7.5f) tipShown = -1;
                return;
            }
            if (GameSettings.IsTest || !game.Started || game.Paused || game.MapOpen || game.ShopOpen || game.IsOver) return;
            driveTime += dt;
            int seen = GameSettings.HintsSeen;
            foreach (var t in TipOrder)
            {
                if ((seen & (1 << (int)t)) != 0 || !TipDue(t)) continue;
                GameSettings.HintsSeen = seen | (1 << (int)t);
                tipShown = (int)t; tipT = 0;
                return;
            }
        }

        void DrawHint(float W, float H)
        {
            if (tipShown < 0) return;
            float a = Mathf.Clamp01(tipT / .35f) * Mathf.Clamp01((7.5f - tipT) / .5f);
            Ui.Alpha = a;
            float w = Mathf.Min(430, W * .4f), slide = (1 - a) * -24;
            string text = Game.Courier && tipShown == (int)Tip.Arrow ? "Üstteki ok sıradaki dükkânı ya da teslim adresini gösterir. M: büyük harita ve rota."
                        : Game.Courier && tipShown == (int)Tip.Camera ? "C ile kamerayı değiştir: dışarıdan, üstten, kasktan."
                        : TipText[tipShown];   // kurye: no stops / passenger seats in the wording
            var keys = TipKeys[tipShown];
            float textH = Ui.Height(text, 16, w - 44);
            float h = 40 + (keys.Length > 0 ? 38 : 0) + textH + 12;
            var r = new Rect(16 + slide, game.courier != null ? OrderListBottom + 10 : 196, w, h);   // under the stats and level with nothing: the nav street line ends at y 178 (kurye: under the order list)
            Ui.Round(new Rect(r.x + 2, r.y + 4, w, h), new Color(0, 0, 0, .25f), 14);
            Ui.Round(r, Ui.Panel, 14);
            Ui.Round(new Rect(r.x, r.y + 12, 4, h - 24), Ui.Yellow, 2);
            Ui.Label(new Rect(r.x + 22, r.y + 10, w - 40, 20), "İPUCU", 12, Ui.Yellow, true);
            float y = r.y + 36;
            if (keys.Length > 0)
            {
                float kx = r.x + 22;
                foreach (var k in keys) kx += Ui.KeyCap(kx, y, k, 28, 14) + 6;
                y += 38;
            }
            Ui.Label(new Rect(r.x + 22, y, w - 44, textH), text, 16, Ui.Text, false, 0, true);
            Ui.Alpha = 1;
        }
    }
}
