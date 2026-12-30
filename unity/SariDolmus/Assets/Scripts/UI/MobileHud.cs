using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// The phone interface (Game.Mobile): the driving HUD laid out around the on-screen controls, and touch-sized
    /// versions of the menus. Same dark rounded plates and dolmuş yellow as the menus (UiKit). The controls look like
    /// what they are: a steering wheel that follows the thumb (the front wheels when keys steer), ribbed pedals that
    /// sink when pressed, a dashboard with green tell-tales between them. Faint while idle, clear under a finger.
    /// Taps come from TouchControls (Ui.Tap), so everything here is drawn and handled in the repaint event only.
    /// </summary>
    public partial class Hud
    {
        static readonly Color Dark = new Color(.055f, .062f, .072f, .92f), PadFill = new Color(.05f, .056f, .066f, .5f), PadRim = new Color(1, 1, 1, .3f), PadInk = new Color(1, 1, 1, .9f);
        static readonly Color Amber = MatLib.Hex(0xffa21a), Tell = MatLib.Hex(0x3cff6a), Orange = MatLib.Hex(0xff8a1f), HazRed = MatLib.Hex(0xff5a4a);
        float padAlpha;

        void MobileGUI(float W, float H)
        {
            typing = false;
            if (Event.current.type != EventType.Repaint) return;
            float dt = Time.unscaledDeltaTime;
            if (!game.Started)
            {
                padAlpha = 0;
                MobileStart(W, H);
                MobileToast(W, H, TouchControls.InT + 204, true);
                return;
            }
            if (game.MapOpen) { padAlpha = 0; MobileMap(W, H); return; }

            float statsRight = MobileStats();
            MobileNav(W, statsRight);
            if (game.courier != null) MobileOrders(game.courier);
            MobileMiniMap(true);
            padAlpha = Mathf.MoveTowards(padAlpha, TouchControls.Active ? 1 : 0, dt * 6);
            if (padAlpha > 0)
            {
                Ui.Alpha = padAlpha;
                DrawPads(false);
                Cluster(W, H, false);
                Ui.Alpha = 1;
            }
            if (game.IsOver) { page = Page.None; MobileOver(W, H); }
            else if (game.Paused) MobilePause(W, H);
            else { page = openPage = Page.None; MobileTip(W); }
            if ((!game.IsOver && !game.Paused) || toastUrgent) MobileToast(W, H, H - TouchControls.InB - (game.Paused || game.IsOver ? 14 : 96), false);
        }

        // ---------- the controls ----------
        static Texture2D wheelTex;

        /// <summary>A dolmuş steering wheel: thin rim, three spokes, hub.</summary>
        static Texture2D MakeWheel()
        {
            const int N = 440;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, name = "UiWheel" };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + .5f) / N * 2 - 1, v = (y + .5f) / N * 2 - 1, r = Mathf.Sqrt(u * u + v * v);
                    float rim = Mathf.Abs(r - .93f) - .055f, hub = r - .17f;
                    float spokes = Mathf.Max(Mathf.Min(Mathf.Abs(v) - .035f, Mathf.Max(Mathf.Abs(u) - .04f, v)), r - .92f);
                    float d = Mathf.Min(rim, Mathf.Min(hub, spokes));
                    float a = Mathf.Clamp01(.5f - d * N / 2f);
                    if (r > .93f - .012f && r < .93f + .012f) a *= .62f;   // a seam along the rim
                    px[y * N + x] = new Color32(255, 255, 255, (byte)(255 * a));
                }
            t.SetPixels32(px); t.Apply(true, true);
            return t;
        }

        /// <summary>All driving controls. `sketch`: for the how-to page (every control at rest, no live state).</summary>
        void DrawPads(bool sketch)
        {
            // steering
            var wr = TouchControls.Wheel; float d = wr.width;
            Ui.Plate(wr, PadFill, d / 2);
            // whichever is further: at speed the front wheels turn only a little, the drawn wheel still follows the thumb
            float byThumb = TouchControls.SteerShown * 100f, byWheels = Mathf.Clamp(game.bus.Steer * Mathf.Rad2Deg * 2.6f, -110, 110);
            float turn = sketch ? 0 : Mathf.Abs(byThumb) > Mathf.Abs(byWheels) ? byThumb : byWheels;
            if (Game.Courier)
            {   // the scooter has handlebars
                Ui.Plate(wr, PadRim, d / 2, 2);
                Bars(wr, turn * .3f);
            }
            else Ui.Turned(wr, wheelTex != null ? wheelTex : wheelTex = MakeWheel(), new Color(1, 1, 1, .42f), turn);
            for (int i = 0; i < 2; i++)
            {
                float k = sketch ? 0 : TouchControls.Press[(int)(i == 0 ? Pad.Left : Pad.Right)], s = d * .36f;
                var c = new Rect(wr.x + d * (i == 0 ? .27f : .73f) - s / 2, wr.center.y - s / 2 - d * .02f, s, s);
                Ui.Plate(c, new Color(Ui.Yellow.r, Ui.Yellow.g, Ui.Yellow.b, k * .95f), s / 2);
                var ink = Color.Lerp(PadInk, Ui.Ink, k); var ic = Inset(c, s * .1f);
                if (i == 0) Ui.DrawIconFlipped(ic, Ui.Icon.Turn, ink); else Ui.DrawIcon(ic, Ui.Icon.Turn, ink);
            }
            // indicators: amber, flashing with the lamps
            var sg = sketch ? null : game.signals;
            Lamp(Pad.SignalLeft, Ui.Icon.Signal, true, Amber, sg != null && (sg.Hazard || sg.Side < 0), sg != null && sg.LeftLit);
            Lamp(Pad.SignalRight, Ui.Icon.Signal, false, Amber, sg != null && (sg.Hazard || sg.Side > 0), sg != null && sg.RightLit);
            Lamp(Pad.Hazard, Ui.Icon.Hazard, false, HazRed, sg != null && sg.Hazard, sg != null && sg.Hazard && sg.Lit);
            // pedals
            bool back = !sketch && game.bus.V < -.3f;
            Pedal(Pad.Gas, "GAZ", 6, sketch); Pedal(Pad.Brake, back ? "GERİ" : "FREN", 4, sketch);
            RoundPad(Pad.Horn, Ui.Icon.Horn, Ui.Yellow, Ui.Ink, sketch);
            RoundPad(Pad.Hand, Ui.Icon.HandBrake, Ui.Red, Color.white, sketch);
            RoundPad(Pad.Shop, Ui.Icon.Wrench, Ui.Yellow, Ui.Ink, sketch);
            RoundPad(Pad.Camera, Ui.Icon.Camera, Ui.Yellow, Ui.Ink, sketch);
            RoundPad(Pad.Pause, Ui.Icon.Pause, Ui.Yellow, Ui.Ink, sketch);
            if (!sketch && game.courier != null && game.courier.Orders.Count > 1) RoundPad(Pad.Next, Ui.Icon.Next, Ui.Yellow, Ui.Ink, false);
        }

        static Rect Inset(Rect r, float by) => new Rect(r.x + by, r.y + by, r.width - 2 * by, r.height - 2 * by);

        static void Bars(Rect wr, float deg)
        {
            var old = GUI.matrix; Vector3 at = wr.center; float d = wr.width;
            GUI.matrix = old * Matrix4x4.TRS(at, Quaternion.Euler(0, 0, deg), Vector3.one) * Matrix4x4.Translate(-at);
            var c = new Color(1, 1, 1, .42f);
            Ui.Plate(new Rect(at.x - d * .36f, at.y - d * .3f, d * .72f, d * .05f), c, d * .025f);
            Ui.Plate(new Rect(at.x - d * .46f, at.y - d * .315f, d * .2f, d * .08f), c, d * .04f);
            Ui.Plate(new Rect(at.x + d * .26f, at.y - d * .315f, d * .2f, d * .08f), c, d * .04f);
            Ui.Plate(new Rect(at.x - d * .025f, at.y - d * .3f, d * .05f, d * .62f), c, d * .02f);
            GUI.matrix = old;
        }

        static void RoundPad(Pad p, Ui.Icon icon, Color on, Color onInk, bool sketch)
        {
            float k = sketch ? 0 : TouchControls.Press[(int)p];
            var r = Inset(TouchControls.Box[(int)p], 2.5f * k); float rad = TouchControls.Box[(int)p].width / 2;
            var full = TouchControls.Box[(int)p];
            Ui.Plate(full, Color.Lerp(PadFill, new Color(on.r, on.g, on.b, .96f), k), rad);
            Ui.Plate(full, Color.Lerp(PadRim, new Color(on.r, on.g, on.b, 1), k), rad, 2);
            Ui.DrawIcon(Inset(r, r.width * (icon == Ui.Icon.Horn ? .17f : .22f)), icon, Color.Lerp(PadInk, onInk, k));
        }

        static void Lamp(Pad p, Ui.Icon icon, bool flip, Color c, bool active, bool lit)
        {
            var r = TouchControls.Box[(int)p]; float rad = r.width / 2, k = active ? 0 : TouchControls.Press[(int)p];
            Ui.Plate(r, lit ? new Color(c.r, c.g, c.b, .95f) : Color.Lerp(PadFill, new Color(c.r, c.g, c.b, .5f), k), rad);
            Ui.Plate(r, active ? c : new Color(c.r, c.g, c.b, .45f), rad, 2);
            var ink = lit ? Ui.Ink : new Color(c.r, c.g, c.b, active ? 1 : .85f);
            var ic = Inset(r, r.width * (icon == Ui.Icon.Hazard ? .17f : .22f));
            if (flip) Ui.DrawIconFlipped(ic, icon, ink); else Ui.DrawIcon(ic, icon, ink);
        }

        /// <summary>A ribbed pedal plate: sinks a little and its ribs light up while pressed.</summary>
        static void Pedal(Pad p, string name, int ribs, bool sketch)
        {
            float k = sketch ? 0 : TouchControls.Press[(int)p], u = TouchControls.K;
            var r = TouchControls.Box[(int)p]; r.y += 4 * u * k;
            float rad = 24 * u;
            Ui.Plate(r, Color.Lerp(PadFill, new Color(.05f, .056f, .066f, .78f), k), rad);
            Ui.Plate(r, Color.Lerp(PadRim, Ui.Yellow, k), rad, 3);
            float foot = 32 * u, top = r.y + 20 * u, area = r.height - 20 * u - foot - 4 * u, step = area / ribs, rh = 9 * u;
            var rib = Color.Lerp(new Color(1, 1, 1, .5f), Ui.Yellow, k);
            for (int i = 0; i < ribs; i++) Ui.Plate(new Rect(r.x + 20 * u, top + i * step + (step - rh) / 2 - 2 * u, r.width - 40 * u, rh), rib, rh / 2);
            Ui.Label(new Rect(r.x, r.yMax - foot - 4 * u, r.width, foot - 6 * u), name, Mathf.RoundToInt(16 * Mathf.Lerp(1, u, .7f)), Color.Lerp(PadInk, Ui.Yellow, k), true, 1);
        }

        /// <summary>The little dashboard between the wheel and the pedals: speed and the green indicator tell-tales.</summary>
        void Cluster(float W, float H, bool sketch)
        {
            const float w = 232, h = 66;
            var b = game.bus;
            var r = new Rect((W + TouchControls.InL - TouchControls.InR) / 2 - w / 2, H - TouchControls.InB - 18 - h, w, h);
            Ui.Plate(r, new Color(Dark.r, Dark.g, Dark.b, .82f), h / 2);
            if (!sketch && b.Slide > .5f) Ui.Plate(r, Ui.Red, h / 2, 3);   // tyres sliding
            int kmh = sketch ? 0 : Mathf.RoundToInt(Mathf.Abs(b.V) * 3.6f);
            if (kmh != lastKmh) { lastKmh = kmh; kmhText = kmh.ToString(); }
            Ui.Label(new Rect(r.x + 60, r.y + 3, w - 120, 42), kmhText, 36, Color.white, true, 1);
            Ui.Label(new Rect(r.x + 60, r.y + 42, w - 120, 18), "km/s", 15, Ui.Sub, true, 1);
            var s = sketch ? null : game.signals;
            var off = new Color(1, 1, 1, .13f);
            Ui.DrawIconFlipped(new Rect(r.x + 18, r.y + 15, 36, 36), Ui.Icon.Signal, s != null && s.LeftLit ? Tell : off);
            Ui.DrawIcon(new Rect(r.xMax - 54, r.y + 15, 36, 36), Ui.Icon.Signal, s != null && s.RightLit ? Tell : off);
        }

        // ---------- driving HUD ----------
        string mMoney = "", mSecond = ""; int mMoneyFor = int.MinValue, mSecondFor = int.MinValue;

        float MobileStats()
        {
            var m = game.mission; var cr = game.courier;
            if (m.Money != mMoneyFor) { mMoneyFor = m.Money; mMoney = m.Money.ToString("N0", Tr) + " TL"; }
            int sec = cr != null ? cr.Carried : m.Aboard;
            if (sec != mSecondFor) { mSecondFor = sec; mSecond = sec + "/" + (cr != null ? Courier.MaxOrders : Mission.Cap); }
            float x = TouchControls.InL + 14, y = TouchControls.InT + 14, a = Mathf.Max(92, Ui.Width(mMoney, 24, true)) + 30, b = Mathf.Max(56, Ui.Width(mSecond, 24, true)) + 30;
            var r = new Rect(x, y, a + b, 62);
            Ui.Round(r, Dark, 15);
            Ui.Rect(new Rect(x + a, y + 13, 1, 36), new Color(1, 1, 1, .14f));
            Ui.Label(new Rect(x + 16, y + 6, a, 20), "Kasa", 15, Ui.Sub, true);
            Ui.Label(new Rect(x + 16, y + 25, a, 30), mMoney, 24, m.Money < 0 ? HazRed : Ui.Yellow, true);
            Ui.Label(new Rect(x + a + 15, y + 6, b, 20), cr != null ? "Paket" : "Yolcu", 15, Ui.Sub, true);
            Ui.Label(new Rect(x + a + 15, y + 25, b, 30), mSecond, 24, Ui.Text, true);
            return r.xMax;
        }

        string mNav = ""; string mNavFor; int mNavM = -1;

        /// <summary>Largest size from `size` down to 13 at which the text fits.</summary>
        static int Fit(string s, int size, float w, bool bold) { while (size > 13 && Ui.Width(s, size, bold) > w) size--; return size; }

        /// <summary>Top centre: the arrow to the next stop, what to do there, how far and on which street.</summary>
        void MobileNav(float W, float statsRight)
        {
            var m = game.mission; var b = game.bus; bool cr = game.courier != null;
            float x0 = statsRight + 12, x1 = TouchControls.MiniMap.x - 15, half = Mathf.Min(W / 2 - x0, x1 - W / 2);
            float w = Mathf.Min(470, 2 * half), cx = W / 2;
            if (w < 400) { w = Mathf.Min(470, x1 - x0); cx = Mathf.Clamp(W / 2, x0 + w / 2, x1 - w / 2); }
            var r = new Rect(cx - w / 2, TouchControls.InT + 14, w, 62);
            Ui.Round(r, Dark, 15);
            string what = cr ? (m.Target == null ? "Sipariş bekleniyor…" : m.Pickup ? "Yeşil dükkâna git, paketi al" : "Turuncu kapıya git, paketi teslim et")
                             : m.Both ? "Turuncu-yeşil durak: önce inen, sonra binen" : m.Pickup ? "Yeşil durağa git, yolcu al" : "Turuncu durakta yolcuları indir";
            if (m.Target == null) { Ui.Label(r, what, 20, Ui.Text, true, 1); return; }
            float dx = m.Target.px - b.X, dz = m.Target.pz - b.Z, dist = Mathf.Sqrt(dx * dx + dz * dz);
            var route = game.mapRoute;
            if (route != null && route.HasRoute) { dx = route.Ahead.x - b.X; dz = route.Ahead.y - b.Z; dist = route.Length; }
            float rel = Mathf.DeltaAngle(b.H * Mathf.Rad2Deg, Mathf.Atan2(dx, dz) * Mathf.Rad2Deg);
            if (arrowTex == null) arrowTex = MakeArrow();
            Ui.Round(new Rect(r.x + 6, r.y + 6, 50, 50), new Color(1, 1, 1, .07f), 11);
            Ui.Turned(new Rect(r.x + 13, r.y + 13, 36, 36), arrowTex, m.Pickup ? MatLib.Hex(0x37c26b) : Orange, rel);
            int step = Mathf.RoundToInt(dist / 5);
            if (step != mNavM || !ReferenceEquals(mNavFor, m.Target.name))
            {
                mNavM = step; mNavFor = m.Target.name;
                mNav = (dist < 1000 ? step * 5 + " m" : (dist / 1000f).ToString("F1", Tr) + " km") + (string.IsNullOrEmpty(mNavFor) ? "" : " · " + mNavFor);
            }
            float tw = w - 66 - 14;
            Ui.Label(new Rect(r.x + 66, r.y + 7, tw, 26), what, Fit(what, 20, tw, true), Ui.Text, true);
            Ui.Label(new Rect(r.x + 66, r.y + 33, tw, 22), mNav, Fit(mNav, 17, tw, false), Ui.Sub);
        }

        void MobileMiniMap(bool badge)
        {
            var r = TouchControls.MiniMap; float k = TouchControls.Press[(int)Pad.Map];
            Ui.Round(r, Dark, 15);
            var inner = Inset(r, 5);
            float cut = inner.height / inner.width;   // the square map, cropped top and bottom
            GUI.DrawTextureWithTexCoords(inner, mapRT, new Rect(0, .5f - cut / 2, 1, cut));
            float s = inner.width / 140f;              // units per metre (70 m half width); the camera looks 18 m ahead
            DrawBus(new Vector2(inner.center.x, inner.center.y + 18 * s), 0, Mathf.Max(24, (game.courier != null ? 2.2f : 7) * s * 1.6f));
            if (k > .02f) Ui.Round(inner, new Color(Ui.Yellow.r, Ui.Yellow.g, Ui.Yellow.b, k * .35f), 10);
            if (!badge) return;
            var c = new Rect(inner.x + 5, inner.yMax - 37, 32, 32);
            Ui.Plate(c, new Color(Dark.r, Dark.g, Dark.b, .78f), 9);
            Ui.DrawIcon(Inset(c, 5), Ui.Icon.Expand, PadInk);
        }

        string mLegend; float mLegendM = -1;

        /// <summary>The big map: a tap anywhere goes back to driving.</summary>
        void MobileMap(float W, float H)
        {
            var b = game.bus; var m = game.mission; bool cr = game.courier != null;
            float s = H - TouchControls.InT - TouchControls.InB - 78, top = TouchControls.InT + 16;
            Ui.Rect(new Rect(0, 0, W, H), new Color(.03f, .035f, .042f, .82f));
            var r = new Rect(W / 2 - s / 2, top, s, s);
            Ui.Round(Inset(r, -6), Dark, 16);
            GUI.DrawTexture(r, bigRT);
            float half = mapCam.orthographicSize;
            var at = new Vector2(W / 2 + b.X / half * s / 2, r.center.y - b.Z / half * s / 2);
            if (r.Contains(at)) DrawBus(at, b.H * Mathf.Rad2Deg, 44);
            bool route = game.mapRoute != null && game.mapRoute.HasRoute;
            float len = route ? Mathf.Round(game.mapRoute.Length / 10) : 0;
            if (mLegend == null || len != mLegendM)
            {
                mLegendM = len;
                mLegend = route ? (cr ? (m.Pickup ? "Yeşil yol: dükkâna rota" : "Turuncu yol: teslim adresine rota") + " · numaralı noktalar siparişler"
                                      : m.Both ? "Turuncu yol: inecekler ve binecekler aynı durakta" : m.Pickup ? "Yeşil yol: yolcuya giden rota" : "Turuncu yol: ineceği durağa rota") + " · " + RouteKm(game.mapRoute.Length) : "";
            }
            Ui.Label(new Rect(0, r.yMax + 12, W, 28), mLegend, 18, Ui.Text, true, 1);
            var close = new Rect(W - TouchControls.InR - 26 - 76, top, 76, 76);
            CloseDisc(close);
            Ui.Label(new Rect(close.x - 40, close.yMax + 8, 156, 20), "Yola dön", 17, Ui.Sub, true, 1);
            if (Ui.Tap(new Rect(0, 0, W, H))) { game.MapOpen = false; b.InputEnabled = true; mLegend = null; }
        }

        static void CloseDisc(Rect c)
        {
            bool h = Ui.Hover(c);
            Ui.Plate(c, h ? Ui.Yellow : new Color(1, 1, 1, .12f), c.width / 2);
            Ui.DrawIcon(Inset(c, c.width * .29f), Ui.Icon.Close, h ? Ui.Ink : Ui.Text);
        }

        void MobileOrders(Courier cr)
        {
            float x = TouchControls.InL + 14, y = TouchControls.InT + 88, w = TouchControls.OrdersWidth, rh = 34;
            int n = Mathf.Min(cr.Orders.Count, Courier.MaxOrders);
            float h = n == 0 ? 40 : n * rh + 12;
            Ui.Round(new Rect(x, y, w, h), Dark, 14);
            if (n == 0) Ui.Label(new Rect(x + 16, y, w - 20, h), "Yeni sipariş birazdan düşer", 17, Ui.Sub);
            for (int i = 0; i < n; i++)
            {
                var o = cr.Orders[i]; float ry = y + 6 + i * rh;
                int sec = Mathf.CeilToInt(o.Left);
                if (rowNo[i] != o.no || rowPicked[i] != o.picked || rowText[i] == null || rowWidth[i] != w)
                {
                    rowNo[i] = o.no; rowPicked[i] = o.picked; rowWidth[i] = w; rowSec[i] = int.MinValue;
                    int no = o.picked ? -1 : o.dest.name.IndexOf(" No", System.StringComparison.Ordinal);   // the door number matters once the parcel is on board
                    rowText[i] = (o.picked ? "Teslim: " + o.dest.name : o.shop.name + " → " + (no > 0 ? o.dest.name.Substring(0, no) : o.dest.name)) + " · " + o.pay + " TL";
                    rowSize[i] = Fit(rowText[i], 17, w - 44 - 86, false);
                    rowBadge[i] = o.no.ToString();
                }
                if (rowSec[i] != sec) { rowSec[i] = sec; rowTime[i] = o.Late ? "Geç " + Courier.Clock(-o.Left) : Courier.Clock(o.Left); }
                if (o == cr.Focus) Ui.Round(new Rect(x + 5, ry, w - 10, rh), new Color(1, 1, 1, .11f), 9);
                Ui.Round(new Rect(x + 11, ry + 5, 24, 24), o.picked ? Orange : MatLib.Hex(0x37c26b), 8);
                Ui.Label(new Rect(x + 11, ry + 5, 24, 24), rowBadge[i], 14, Ui.Ink, true, 1);
                var st = Ui.Style(rowSize[i]); st.clipping = TextClipping.Clip;
                Ui.Label(new Rect(x + 44, ry, w - 44 - 86, rh), rowText[i], rowSize[i], Ui.Text);
                st.clipping = TextClipping.Overflow;
                Ui.Label(new Rect(x + w - 86, ry, 74, rh), rowTime[i], 17, o.Late || o.Left < 30 ? HazRed : Ui.Text, true, 2);
            }
            OrderListBottom = y + h;
        }
        readonly string[] rowBadge = new string[Courier.MaxOrders]; readonly int[] rowSize = new int[Courier.MaxOrders]; readonly float[] rowWidth = new float[Courier.MaxOrders];

        // ---------- subtitles ----------
        float mToastH, mToastW;

        /// <summary>The yellow line, between the wheel and the pedals (edge = its bottom, or its top on the start screen).</summary>
        void MobileToast(float W, float H, float edge, bool fromTop)
        {
            if (toastT <= 0 || string.IsNullOrEmpty(toast)) return;
            const int fs = 21; const float padX = 20, padY = 10;
            if (!ReferenceEquals(toast, toastLaid) || W != toastLaidW)
            {
                toastLaid = toast; toastLaidW = W;
                float room = W - TouchControls.InL - TouchControls.InR - 2 * (26 + 290 * TouchControls.K);
                float maxW = Mathf.Clamp(room, 360, 760);
                mToastW = Mathf.Clamp(Ui.Width(toast, fs, true) + 2 * padX + 4, 160, maxW);
                toastC.text = toast;
                mToastH = Mathf.Max(44, Ui.Style(fs, true, 1, true).CalcHeight(toastC, mToastW - 2 * padX) + 2 * padY);
            }
            float cx = (W + TouchControls.InL - TouchControls.InR) / 2;
            ToastBox = new Rect(cx - mToastW / 2, fromTop ? edge : edge - mToastH, mToastW, mToastH);
            Ui.Round(ToastBox, new Color(Ui.Yellow.r, Ui.Yellow.g, Ui.Yellow.b, .95f), 14);
            Ui.Label(new Rect(ToastBox.x + padX, ToastBox.y + padY - 1, mToastW - 2 * padX, mToastH - 2 * padY + 2), toast, fs, Ui.Ink, true, 1, true);
        }

        // ---------- first-play tips ----------
        static readonly string[] MobileTipText =
        {
            "Sağdaki uzun pedal gaz, yanındaki fren. Direksiyon solda: parmağını ne kadar yana kaydırırsan o kadar kırar.",
            "Üstteki ok yolcunun durağını gösterir. Mini haritaya dokununca büyük harita ve rota açılır.",
            "Yeşil halkanın içinde dur: kapı kendiliğinden açılır, yolcular biner.",
            "Yolcuyu turuncu halkalı durağa götür ve dur. Halka turuncu-yeşilse önce inen iner, sonra bekleyen biner.",
            "Dönerken direksiyonun üstündeki okla sinyal ver. Direksiyon düzelince kendisi söner.",
            "Kasada para birikti! İngiliz anahtarı seni sanayiye götürür: motor, lastik, boya…",
            "Kamera düğmesi görüşü değiştirir: dışarıdan, üstten, şoför ya da yolcu koltuğundan. Boş yerde parmağını sürükleyince etrafa bakarsın.",
            "Yeşil halkalı dükkânın önünde dur: paket arkadaki kutuya konur.",
            "Paketi turuncu halkalı kapıya götür ve dur. Hızlı gelirsen bahşiş var; çarparsan paket hasar görür.",
            "Soldaki listede siparişlerin ve kalan süre. Aynı anda 3 paket taşıyabilirsin; yanındaki düğme hedefi değiştirir.",
        };
        static readonly Ui.Icon[] MobileTipIcon = { Ui.Icon.Turn, Ui.Icon.Expand, Ui.Icon.Bus, Ui.Icon.Bus, Ui.Icon.Signal, Ui.Icon.Wrench, Ui.Icon.Camera, Ui.Icon.Box, Ui.Icon.Box, Ui.Icon.Next };

        void MobileTip(float W)
        {
            if (tipShown < 0) return;
            float a = Mathf.Clamp01(tipT / .35f) * Mathf.Clamp01((7.5f - tipT) / .5f), old = Ui.Alpha;
            string text = Game.Courier && tipShown == (int)Tip.Arrow ? "Üstteki ok sıradaki dükkânı ya da teslim adresini gösterir. Mini haritaya dokununca büyük harita açılır."
                        : Game.Courier && tipShown == (int)Tip.Camera ? "Kamera düğmesi görüşü değiştirir: dışarıdan, üstten, kasktan. Boş yerde parmağını sürükleyince etrafa bakarsın."
                        : MobileTipText[tipShown];
            float w = Mathf.Min(450, W * .42f), textH = Ui.Height(text, 19, w - 96), h = Mathf.Max(76, textH + 28);
            var r = new Rect(TouchControls.InL + 14 - (1 - a) * 24, game.courier != null ? OrderListBottom + 10 : TouchControls.InT + 88, w, h);
            Ui.Alpha = a;
            Ui.Round(r, new Color(Dark.r, Dark.g, Dark.b, .95f), 15);
            Ui.Plate(new Rect(r.x + 14, r.y + (h - 48) / 2, 48, 48), Ui.Yellow, 24);
            Ui.DrawIcon(new Rect(r.x + 25, r.y + (h - 26) / 2, 26, 26), MobileTipIcon[tipShown], Ui.Ink);
            Ui.Label(new Rect(r.x + 78, r.y + (h - textH) / 2, w - 96, textH + 2), text, 19, Ui.Text, false, 0, true);
            Ui.Alpha = old;
        }
    }
}
