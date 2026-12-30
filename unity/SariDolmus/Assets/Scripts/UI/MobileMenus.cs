using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Phone versions of the menus (see MobileHud.cs): start screen, break card, game over, Ayarlar and Nasıl oynanır.
    /// Nothing depends on hovering, targets are finger sized (about 9 mm on a 6.5" phone, 90–100 HUD units with their
    /// margins), what a setting does is written under its name, and what phones do not have (window mode, online play,
    /// voice, updater, keys) is not mentioned.
    /// </summary>
    public partial class Hud
    {
        // ---------- start ----------
        void MobileStart(float W, float H)
        {
            openPage = page;
            float L = TouchControls.InL, R = TouchControls.InR, T = TouchControls.InT, B = TouchControls.InB;
            Ui.Shade(new Rect(0, 0, W, 230), Color.black, .5f, 0f);
            Ui.Shade(new Rect(0, H - 260, W, 260), Color.black, 0f, .6f);
            key.Hovered = false;
            if (page != Page.None)
            {
                key.Place(new Vector2(.5f, -1f), .09f);   // off screen while a page is open
                MobilePage(W, H);
                return;
            }
            bool narrow = W < 1100;   // tablets: a smaller sign between the corners, mode over vehicle
            var full = GUI.matrix; float ls = narrow ? .86f : 1;
            GUI.matrix = full * Matrix4x4.TRS(new Vector3(W / 2 * (1 - ls), 0, 0), Quaternion.identity, new Vector3(ls, ls, 1));
            Logo(W / 2, (T + 34) / ls);
            GUI.matrix = full;
            Ui.Shadowed(new Rect(0, T + (narrow ? 150 : 166), W, 24), (Game.Courier ? "Kurye modu · " : "") + (Game.Osm ? "Adana · Çukurova · Huzurevleri" : "Hayali şehir"), 19, new Color(1, 1, 1, .92f), true, 1);

            var kc = new Vector2(W / 2, H - B - 172); const float kr = 78;
            key.Place(new Vector2(kc.x / W, 1 - kc.y / H), kr / H);
            var kRect = new Rect(kc.x - kr - 12, kc.y - kr - 8, kr * 2 + 24, kr * 2 + 40);
            if (game.IgnitionT < 0)
            {
                key.Hovered = Ui.Hover(kRect);
                if (Ui.Tap(kRect)) TryIgnite();
                Ui.Shadowed(new Rect(0, kc.y + kr + 6, W, 24), "Kontak için anahtara dokun", 20, new Color(1, 1, 1, .95f), true, 1);
            }

            // corner: help and settings, named under the button (no hover on a touch screen)
            const float s = 68;
            for (int i = 0; i < 2; i++)
            {
                var rc = new Rect(W - R - 26 - s - i * (s + 40), T + 22, s, s);
                bool h = Ui.Hover(rc);
                Ui.Plate(rc, h ? Ui.Yellow : new Color(Dark.r, Dark.g, Dark.b, .72f), s / 2);
                Ui.DrawIcon(Inset(rc, s * .24f), i == 0 ? Ui.Icon.Gear : Ui.Icon.Help, h ? Ui.Ink : Ui.Text);
                Ui.Shadowed(new Rect(rc.x - 30, rc.yMax + 5, s + 60, 20), i == 0 ? "Ayarlar" : "Nasıl oynanır", 16, Ui.Text, true, 1);
                if (Ui.Tap(Inset(rc, -10))) page = i == 0 ? Page.Settings : Page.HowTo;
            }
            Ui.Shadowed(new Rect(L + 26, T + 22, 200, 20), VersionText, 14, new Color(1, 1, 1, .75f));

            // mode and vehicle on the left, map on the right; the key stays free in the middle
            // side by side only where the pair ends clear of the hint under the key (16:9 and squarer screens: it ran into it)
            string modeName = GameSettings.ModeNames[Game.Courier ? 1 : 0];
            bool stack = narrow || L + 26 + ChipWidth("Mod", modeName, true) + 12 + ChipWidth("Araç", game.bus.Spec.Name, true) > W / 2 - 160;
            const float ch = 74; float low = H - B - 26 - ch, y = stack ? low - ch - 12 : low, x = L + 26;
            if (MobileChip(ref x, y, ch, Game.Courier ? Ui.Icon.Box : Ui.Icon.Bus, "Mod", modeName, true, false))
            { GameSettings.Mode = Game.Courier ? 0 : 1; game.Restart(); }
            if (stack) { x = L + 26; y = low; } else x += 12;
            if (Game.Courier)
            {
                if (MobileChip(ref x, y, ch, Ui.Icon.Moto, "Araç", game.bus.Spec.Name, false, false)) Toast("Kuryede paketler 125 cc motosikletle gider", urgent: true);
            }
            else
            {
                int cur = game.bus.Spec.Id, next = -1;
                for (int k = 1; k < VehicleSpec.All.Length && next < 0; k++) { int id = (cur + k) % VehicleSpec.All.Length; if (game.shop.OwnsVehicle(id)) next = id; }
                if (MobileChip(ref x, y, ch, Ui.Icon.Bus, "Araç", game.bus.Spec.Name, next >= 0, false))
                {
                    if (next >= 0) game.SwitchVehicle(next);
                    else Toast("Elektrikli dolmuş seni sanayide bekliyor: " + Shop.VehiclePrice[1].ToString("N0", Tr) + " TL", urgent: true);
                }
            }
            x = W - R - 26;
            if (MobileChip(ref x, y, ch, Ui.Icon.Map, "Harita", Game.Osm ? "Huzurevleri" : "Hayali şehir", true, true)) { GameSettings.Map = 1 - GameSettings.Map; game.LoadMap(); }
            if (Game.Osm) Ui.Label(new Rect(0, H - B - 24, W, 18), "Harita © OpenStreetMap katkıda bulunanlar", 14, new Color(1, 1, 1, .75f), false, 1);
        }

        static float ChipWidth(string head, string value, bool swap) => Mathf.Max(Ui.Width(value, 20, true), Ui.Width(head, 15, true)) + 74 + (swap ? 30 : 12);

        /// <summary>A choice on the start screen; `swap` shows the small arrow of the ones a tap changes.</summary>
        static bool MobileChip(ref float x, float y, float h, Ui.Icon icon, string head, string value, bool swap, bool fromRight)
        {
            float w = ChipWidth(head, value, swap);
            if (fromRight) x -= w;
            var rc = new Rect(x, y, w, h);
            if (!fromRight) x += w;
            bool on = Ui.Hover(rc);
            Ui.Round(rc, on ? new Color(.2f, .21f, .23f, .92f) : new Color(Dark.r, Dark.g, Dark.b, .76f), 17);
            Ui.DrawIcon(new Rect(rc.x + 16, rc.y + (h - 32) / 2, 32, 32), icon, on ? Ui.Yellow : Ui.Text);
            Ui.Label(new Rect(rc.x + 60, rc.y + 12, w - 64, 20), head, 15, Ui.Sub, true);
            Ui.Label(new Rect(rc.x + 60, rc.y + 33, w - 64, 28), value, 20, Ui.Text, true);
            if (swap) Ui.DrawIcon(new Rect(rc.xMax - 32, rc.y + (h - 20) / 2, 20, 20), Ui.Icon.Turn, Ui.Yellow);
            return Ui.Tap(rc);
        }

        // ---------- break / game over ----------
        void MobilePause(float W, float H)
        {
            openPage = page;
            Ui.Rect(new Rect(0, 0, W, H), new Color(.02f, .03f, .04f, .6f));
            if (page != Page.None) { MobilePage(W, H); return; }
            var m = game.mission;
            int second = game.courier != null ? game.courier.Delivered * 100 + game.courier.Carried : m.Aboard;
            if (m.Money != pauseMoney || second != pauseAboard)
            {
                pauseMoney = m.Money; pauseAboard = second;
                pauseLine = "Kasa " + m.Money.ToString("N0", Tr) + " TL · " + (game.courier != null ? "Teslim " + game.courier.Delivered + " · Paket " + game.courier.Carried + "/" + Courier.MaxOrders : "Yolcu " + m.Aboard + "/" + Mission.Cap);
            }
            const float w = 560, h = 424, p = 34;
            var r = new Rect(W / 2 - w / 2, H / 2 - h / 2, w, h);
            Ui.Card(r);
            Ui.DrawIcon(new Rect(r.x + p, r.y + 26, 72, 72), Ui.Icon.Tea, Ui.Yellow);   // a break has a glass of tea
            Ui.Label(new Rect(r.x + p + 90, r.y + 28, w - 160, 40), "Mola", 32, Ui.Text, true);
            Ui.Label(new Rect(r.x + p + 90, r.y + 68, w - 160, 24), pauseLine, 19, Ui.Sub);
            float y = r.y + 122, bw = w - 2 * p, half = (bw - 14) / 2;
            if (Ui.Button(new Rect(r.x + p, y, bw, 82), "Devam et", Ui.Kind.Primary, 24)) { game.SetPaused(false); return; }
            y += 96;
            if (Ui.Button(new Rect(r.x + p, y, half, 74), "Ayarlar", Ui.Kind.Secondary, 19)) page = Page.Settings;
            if (Ui.Button(new Rect(r.x + p + half + 14, y, half, 74), "Nasıl oynanır", Ui.Kind.Secondary, 19)) page = Page.HowTo;
            y += 88;
            if (Ui.Button(new Rect(r.x + p, y, bw, 74), "Çıkış", Ui.Kind.Secondary, 19)) Quit();
        }

        void MobileOver(float W, float H)
        {
            openPage = Page.None;
            Ui.Rect(new Rect(0, 0, W, H), new Color(.12f, .02f, .02f, .5f));
            var m = game.mission;
            if (m.Money != overMoneyFor) { overMoneyFor = m.Money; overMoney = "Kasa: " + m.Money.ToString("N0", Tr) + " TL"; }
            const float w = 560, h = 340, p = 34;
            var r = new Rect(W / 2 - w / 2, H / 2 - h / 2, w, h);
            Ui.Card(r, false);
            Ui.Round(new Rect(r.x + 22, r.y, w - 44, 4), Ui.Red, 2);
            Ui.Label(new Rect(r.x, r.y + 28, w, 42), "Oyun bitti", 34, Ui.Text, true, 1);
            Ui.Label(new Rect(r.x + p, r.y + 78, w - 2 * p, 40), game.OverReason ?? "", 20, Ui.Text, false, 1, true);
            Ui.Label(new Rect(r.x, r.y + 122, w, 32), overMoney, 24, Ui.Yellow, true, 1);
            Ui.Label(new Rect(r.x + p, r.y + 160, w - 2 * p, 26), "Yayalara yol verince mahalle seni sever.", 18, Ui.Sub, false, 1);
            float bw = (w - 2 * p - 14) * .64f;
            if (Ui.Button(new Rect(r.x + p, r.yMax - p - 82, bw, 82), "Yeniden başla", Ui.Kind.Primary, 23)) game.Restart();
            if (Ui.Button(new Rect(r.x + p + bw + 14, r.yMax - p - 82, w - 2 * p - 14 - bw, 82), "Çıkış", Ui.Kind.Secondary, 19)) Quit();
        }

        // ---------- pages ----------
        void MobilePage(float W, float H)
        {
            Ui.Rect(new Rect(0, 0, W, H), new Color(.02f, .03f, .04f, .5f));
            float L = TouchControls.InL, R = TouchControls.InR, top = TouchControls.InT + 16, bottom = H - TouchControls.InB - 16;
            float w = Mathf.Min(1120, W - L - R - 32), cx = L + (W - L - R) / 2;
            var r = new Rect(cx - w / 2, top, w, bottom - top);
            Ui.Card(r);
            var close = new Rect(r.xMax - 24 - 64, r.y + 18, 64, 64);
            CloseDisc(close);
            if (page == Page.Settings) MobileSettings(r, close.x); else MobileHowTo(r, W, H);
            if (Ui.Tap(Inset(close, -12))) page = Page.None;
        }

        static readonly string[] MobileTabs = { "Görüntü ve ses", "Dünya", "Oyun" };
        static readonly string[] SteerFeels = { "Yumuşak", "Normal", "Keskin" };
        static readonly string[] MobileTimes = { "Otomatik", "Gündüz", "Gün batımı", "Gece", "Dolunay" };
        static readonly string[] MobileWeathers = { "Otomatik", "Bulutlu", "Güneşli", "Yağmur", "Kar", "Rüzgâr", "Fırtına" };
        static readonly Atmosphere.Weather[] MobileWeatherOf = { Atmosphere.Weather.Overcast, Atmosphere.Weather.Sunny, Atmosphere.Weather.Rain, Atmosphere.Weather.Snow, Atmosphere.Weather.Windy, Atmosphere.Weather.Storm };
        float mRowY, mRowH, mRowX, mRowW;

        /// <summary>A settings row: name with its one-line explanation under it; returns the control's place.</summary>
        Rect MobileRow(int i, string name, string what)
        {
            float y = mRowY + i * mRowH, left = mRowW > 1000 ? 372 : mRowW * .3f;
            if (i > 0) Ui.Rect(new Rect(mRowX, y, mRowW, 1), new Color(1, 1, 1, .07f));
            float th = Ui.Height(what, 16, left), block = 28 + th, y0 = y + (mRowH - block) / 2;
            Ui.Label(new Rect(mRowX, y0, left, 26), name, 21, Ui.Text, true);
            Ui.Label(new Rect(mRowX, y0 + 28, left, th + 2), what, 16, Ui.Sub, false, 0, true);
            float ch = Mathf.Min(66, mRowH - 22);
            return new Rect(mRowX + left + 22, y + (mRowH - ch) / 2, mRowW - left - 22, ch);
        }

        void MobileSettings(Rect r, float closeX)
        {
            settingsTab = Mathf.Min(settingsTab, MobileTabs.Length - 1);
            Ui.Label(new Rect(r.x + 32, r.y + 18, 160, 64), "Ayarlar", 28, Ui.Text, true);
            float tx = r.x + 170;
            settingsTab = Ui.Segmented(new Rect(tx, r.y + 18, closeX - tx - 28, 64), MobileTabs, settingsTab, 18);
            int rows = settingsTab == 0 ? 3 : 5;
            mRowX = r.x + 32; mRowW = r.width - 64; mRowY = r.y + 100; mRowH = Mathf.Min(112, (r.height - 100 - 34) / rows);
            Ui.Label(new Rect(r.x + 32, r.yMax - 32, r.width - 64, 20), VersionText, 15, Ui.Sub, false, 2);
            var atm = game.atmosphere; bool world = false;
            if (settingsTab == 0)
            {
                int q = Ui.Segmented(MobileRow(0, "Görüntü kalitesi", "Otomatik, telefonuna göre kendisi ayarlar."), Qualities, GameSettings.Quality, 17);
                if (q != GameSettings.Quality) QualityMenu.SetMode(q);
                float mv = Ui.Slider(MobileRow(1, "Genel ses", "Motor, sokak, yolcular: hepsi."), GameSettings.MasterVolume, Percent[Mathf.RoundToInt(GameSettings.MasterVolume * 100)]);
                if (Mathf.Abs(mv - GameSettings.MasterVolume) > .004f) { GameSettings.MasterVolume = mv; AudioListener.volume = GameSettings.MasterVolume; }   // no VoiceChat here to apply it
                float av = Ui.Slider(MobileRow(2, "Ortam sesi", "Şehrin uğultusu, martılar, uzak kornalar."), GameSettings.AmbienceVolume, Percent[Mathf.RoundToInt(GameSettings.AmbienceVolume * 100)]);
                if (Mathf.Abs(av - GameSettings.AmbienceVolume) > .004f) GameSettings.AmbienceVolume = av;
            }
            else if (settingsTab == 1)
            {
                int mp = Ui.Segmented(MobileRow(0, "Harita", "Oyun seçtiğin haritada yeniden açılır."), Maps, GameSettings.Map, 17);
                if (mp != GameSettings.Map) { GameSettings.Map = mp; page = Page.None; game.LoadMap(); return; }
                int t0 = GameSettings.AutoTime ? 0 : 1 + (int)atm.timeOfDay;
                int t = Ui.Segmented(MobileRow(1, "Gün saati", "Otomatikte gün kendi akar."), MobileTimes, t0, 17);
                if (t != t0) { GameSettings.AutoTime = t == 0; if (t > 0) atm.SetTime((Atmosphere.TimeOfDay)(t - 1)); world = true; }
                int w0 = GameSettings.AutoWeather ? 0 : 1 + System.Array.IndexOf(MobileWeatherOf, atm.weather);
                int wt = Ui.Segmented(MobileRow(2, "Hava durumu", "Otomatikte mevsime uyar."), MobileWeathers, w0, mRowW > 1000 ? 16 : 15);
                if (wt != w0) { GameSettings.AutoWeather = wt == 0; if (wt > 0) atm.SetWeather(MobileWeatherOf[wt - 1]); world = true; }
                int se = Ui.Segmented(MobileRow(3, "Mevsim", "Yaprakların rengi, havanın huyu."), Seasons, (int)GameSettings.Season, 17);
                if (se != (int)GameSettings.Season) { GameSettings.Season = (GameSettings.SeasonMode)se; world = true; }
                int sp = Ui.Segmented(MobileRow(4, "Değişim hızı", "Günün ve havanın dönme hızı."), Speeds, GameSettings.Speed, 17);
                if (sp != GameSettings.Speed) { GameSettings.Speed = sp; world = true; }
            }
            else
            {
                int sf = Ui.Segmented(MobileRow(0, "Direksiyon", "Parmağına ne kadar çabuk karşılık versin?"), SteerFeels, GameSettings.SteerFeel, 17);
                if (sf != GameSettings.SteerFeel) GameSettings.SteerFeel = sf;
                bool ar = Ui.Switch(MobileRow(1, "Arcade yardımı", "Daha çok yol tutuşu, daha az kayma."), BusController.ArcadeAssist);
                if (ar != BusController.ArcadeAssist) BusController.ArcadeAssist = ar;
                var hr = MobileRow(2, "İpuçları", "İlk oynayıştaki kısa ipuçları.");
                if (Ui.Button(new Rect(hr.x, hr.y, 250, hr.height), GameSettings.HintsSeen == 0 ? "Hepsi gösterilecek" : "Yeniden göster", Ui.Kind.Secondary, 17) && GameSettings.HintsSeen != 0)
                { GameSettings.HintsSeen = 0; driveTime = 0; Toast("İpuçları yeniden gösterilecek", urgent: true); }
                string name = string.IsNullOrEmpty(GameSettings.PlayerName) ? GameSettings.DefaultName : GameSettings.PlayerName;
                var nr = MobileRow(3, "Şoför adı", "Sana nasıl seslenelim?");
                if (PhoneText(new Rect(nr.x, nr.y, 330, nr.height), 1, name, "Adını yaz", out string typed)) GameSettings.PlayerName = string.IsNullOrWhiteSpace(typed) ? GameSettings.DefaultName : typed;
                var cr = MobileRow(4, "Hile kodu", "Bildiğin bir kod varsa.");
                if (PhoneText(new Rect(cr.x, cr.y, 330, cr.height), 2, "", "Kodu yaz", out string c)) { code = c; TryCode(); }
            }
            if (world && atm != null) atm.OnSettingsChanged();
        }

        // ---------- typing on a phone ----------
        TouchScreenKeyboard phoneKeys; int phoneKeysFor;

        /// <summary>A text box that opens the phone's own keyboard. True once, when the typing is finished.</summary>
        bool PhoneText(Rect rc, int id, string value, string hint, out string typed)
        {
            typed = null;
            bool open = phoneKeys != null && phoneKeysFor == id, done = false;
            string show = open ? phoneKeys.text : value;
            Ui.Round(rc, new Color(1, 1, 1, open || Ui.Hover(rc) ? .2f : .1f), 12);
            if (open) Ui.Round(new Rect(rc.x + 10, rc.yMax - 4, rc.width - 20, 3), Ui.Yellow, 1);
            bool empty = string.IsNullOrEmpty(show);
            Ui.Label(new Rect(rc.x + 18, rc.y, rc.width - 36, rc.height), empty ? hint : show, 19, empty ? Ui.Sub : Ui.Text, !empty);
            if (open && phoneKeys.status != TouchScreenKeyboard.Status.Visible)
            {
                done = phoneKeys.status != TouchScreenKeyboard.Status.Canceled;
                if (done) { typed = phoneKeys.text.Trim(); if (typed.Length > 16) typed = typed.Substring(0, 16); }
                phoneKeys = null;
            }
            else if (!open && Ui.Tap(rc) && TouchScreenKeyboard.isSupported)
            {
                phoneKeys = TouchScreenKeyboard.Open(value, TouchScreenKeyboardType.Default, false, false, false, false, hint, 16);
                phoneKeysFor = id;
            }
            return done;
        }

        // ---------- how to play ----------
        static readonly (Ui.Icon icon, string text)[] TouchHelp =
        {
            (Ui.Icon.Turn, "Direksiyonda parmağını kaydır; kaydırdıkça daha çok kırar"),
            (Ui.Icon.Pedals, "Uzun pedal gaz, geniş pedal fren. Dururken fren geri vitestir"),
            (Ui.Icon.HandBrake, "El freni; hızlıyken arka tarafı kaydırır"),
            (Ui.Icon.Signal, "Sinyal, ortada dörtlü. Dönüş bitince kendisi söner"),
            (Ui.Icon.Horn, "Korna"),
            (Ui.Icon.Camera, "Görüş: dıştan, üstten, şoför ya da yolcu koltuğundan"),
            (Ui.Icon.Wrench, "Sanayi: yükseltme, boya, yeni araç"),
            (Ui.Icon.Expand, "Mini haritaya dokun: büyük harita ve rota"),
            (Ui.Icon.Swipe, "Boş yerde sürükle: etrafa bak. İki parmakla yakınlaş"),
        };
        static readonly (Ui.Icon icon, string text)[] TouchHelpCourier =
        {
            (Ui.Icon.Turn, "Gidonda parmağını kaydır; kaydırdıkça daha çok kırar"),
            (Ui.Icon.Pedals, "Uzun pedal gaz, geniş pedal fren. Dururken fren geri iter"),
            (Ui.Icon.HandBrake, "İki fren birden"),
            (Ui.Icon.Signal, "Sinyal, ortada dörtlü. Dönüş bitince kendisi söner"),
            (Ui.Icon.Horn, "Korna"),
            (Ui.Icon.Next, "Siparişlerin yanında: sıradakini hedef yap"),
            (Ui.Icon.Camera, "Görüş: dıştan, üstten, kasktan"),
            (Ui.Icon.Expand, "Mini haritaya dokun: siparişler ve rota"),
            (Ui.Icon.Swipe, "Boş yerde sürükle: etrafa bak. İki parmakla yakınlaş"),
        };

        void MobileHowTo(Rect r, float W, float H)
        {
            bool cr = Game.Courier;
            Ui.Label(new Rect(r.x + 32, r.y + 16, r.width - 180, 40), "Nasıl oynanır", 28, Ui.Text, true);
            Ui.Label(new Rect(r.x + 32, r.y + 54, r.width - 150, 26), cr ? "Dükkândan paketi al, müşterinin kapısına götür, paket başı para kazan."
                                                                        : "Duraktaki yolcuyu al, gideceği durağa bırak, kasayı doldur.", 19, Ui.Sub);
            // left: this very screen in small, drawn by the same code as the real controls
            float x = r.x + 32, y = r.y + 100, lw = r.width * .46f - 32, s = lw / W, lh = Mathf.Min(H * s, 300);
            s = lh / H; float sw = W * s;
            string rule1 = cr ? "Yeşil halkalı dükkânın önünde dur: paket kutuya konur. En çok 3 paket." : "Yeşil halkada dur: kapı kendiliğinden açılır, yolcular biner.";
            string rule2 = cr ? "Turuncu halkalı kapıda teslim et. Erken gelene bahşiş; geç kalınca ya da çarpınca kesinti." : "Turuncu halkada yolcu iner. Sarsmadan sürersen bahşiş var.";
            const string rule3 = "Kırmızı ışıkta geçmek −50 TL. Yayaya çarpınca oyun biter.";
            float block = lh + 24 + Ui.Height(rule1, 18, lw - 28) + Ui.Height(rule2, 18, lw - 28) + Ui.Height(rule3, 18, lw - 28) + 28;
            y += Mathf.Max(0, (r.yMax - 28 - y - block) / 2);   // in the middle of the column
            var screen = new Rect(x + (lw - sw) / 2, y, sw, lh);
            Ui.Plate(Inset(screen, -5), new Color(0, 0, 0, .55f), 20);
            Ui.Plate(Inset(screen, -5), new Color(1, 1, 1, .22f), 20, 2);
            Ui.Shade(screen, new Color(.32f, .4f, .5f), .55f, .1f);
            var old = GUI.matrix;
            GUI.matrix = old * Matrix4x4.TRS(new Vector3(screen.x, screen.y, 0), Quaternion.identity, new Vector3(s, s, 1));
            MobileMiniMap(true); DrawPads(true); Cluster(W, H, true);
            GUI.matrix = old;
            // the rules under it
            float ry = screen.yMax + 24;
            ry = MobileRule(x, ry, lw, Ui.Green, rule1);
            ry = MobileRule(x, ry, lw, Orange, rule2);
            MobileRule(x, ry, lw, Ui.Red, rule3);
            // right: what each control does
            var help = cr ? TouchHelpCourier : TouchHelp;
            float hx = r.x + r.width * .46f + 28, hw = r.xMax - 28 - hx, hy = r.y + 96, step = (r.yMax - 18 - hy) / help.Length;
            for (int i = 0; i < help.Length; i++)
            {
                float cy = hy + (i + .5f) * step;
                Ui.Plate(new Rect(hx, cy - 22, 44, 44), new Color(1, 1, 1, .09f), 22);
                float ics = help[i].icon == Ui.Icon.Pedals ? 32 : 26;
                Ui.DrawIcon(new Rect(hx + 22 - ics / 2, cy - ics / 2, ics, ics), help[i].icon, help[i].icon == Ui.Icon.Signal ? Amber : Ui.Yellow);
                float th = Ui.Height(help[i].text, 18, hw - 62);
                Ui.Label(new Rect(hx + 60, cy - th / 2, hw - 62, th + 2), help[i].text, 18, Ui.Text, false, 0, true);
            }
        }

        static float MobileRule(float x, float y, float w, Color c, string s)
        {
            float h = Ui.Height(s, 18, w - 28);
            Ui.Plate(new Rect(x, y + 4, 14, 14), c, 7);
            Ui.Label(new Rect(x + 28, y, w - 28, h + 2), s, 18, Ui.Text, false, 0, true);
            return y + h + 14;
        }
    }
}
