using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using Finger = UnityEngine.InputSystem.EnhancedTouch.Touch;
#endif

namespace SariDolmus
{
    /// <summary>Phone / tablet build, or a desktop player started with -sdTouch (tests: the mouse is one finger).</summary>
    public static class Phone
    {
        public static readonly bool On = Application.isMobilePlatform || Has("-sdTouch") || Has("-sdTouchShots");
        static bool Has(string a) => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), a) >= 0;
    }

    /// <summary>On-screen controls. The first five are held, the rest fire once when the finger lands.</summary>
    public enum Pad { Gas, Brake, Left, Right, Hand, Horn, SignalLeft, SignalRight, Hazard, Camera, Shop, Map, Pause, Next, Count }

    /// <summary>
    /// Touch input for phones: which finger holds which on-screen control, plus the one finger that works the menus and
    /// the one(s) that look around. Raw touches (EnhancedTouch), not IMGUI events, for two reasons: gas + steering + horn
    /// must work at the same time, and with the new Input System alone IMGUI is not promised any touch events, so the
    /// menus (Ui.Tap) read the finger from here as well.
    /// Everything is worked out once per frame by whoever asks first (Game, TurnSignals, DriverArms and Courier read the
    /// same one-frame events). Positions are in HUD units: 720 high, origin top left. The Hud draws the controls
    /// (UI/MobileHud.cs) from the rectangles laid out here.
    /// </summary>
    public static class TouchControls
    {
        // what a finger does until it is lifted
        enum Role { Menu, Steer, Pedal, Hand, Tap, Look }

        struct Slot
        {
            public int id; public bool used, down, began, ended, seen;
            public Vector2 px, pos, delta, start;   // px: screen pixels (origin bottom left); the rest HUD units
            public Role role; public Pad pad;
        }

        const int Max = 10, MouseId = -10, PenId = -11, TestId = -100;
        static readonly Slot[] slots = new Slot[Max];
        static int frame = -1, held, down;
        static Game owner;

        // ---------- what the game reads ----------
        public static bool Held(Pad p) { if (!Phone.On) return false; Refresh(); return (held & (1 << (int)p)) != 0; }
        public static bool Down(Pad p) { if (!Phone.On) return false; Refresh(); return (down & (1 << (int)p)) != 0; }

        static bool lookHeld; static Vector2 lookDelta; static float pinch;
        public static bool LookHeld { get { Refresh(); return lookHeld; } }
        public static Vector2 LookDelta { get { Refresh(); return lookDelta; } }
        public static float PinchScroll { get { Refresh(); return pinch; } }

        static int ui = -1;
        /// <summary>The finger on a menu: down now, landed / lifted this frame, where it is and where it landed.</summary>
        public static bool UiDown { get { Refresh(); return ui >= 0 && slots[ui].down; } }
        public static bool UiBegan { get { Refresh(); return ui >= 0 && slots[ui].began; } }
        public static bool UiUp { get { Refresh(); return ui >= 0 && slots[ui].ended; } }
        public static Vector2 UiPos => ui >= 0 ? slots[ui].pos : new Vector2(-1, -1);
        public static Vector2 UiStart => ui >= 0 ? slots[ui].start : new Vector2(-1, -1);
        public static Vector2 UiPosPx { get { Refresh(); return ui >= 0 ? slots[ui].px : new Vector2(-1, -1); } }

        /// <summary>The driving controls are on screen: not in a menu, the map, the shop or after the game is over.</summary>
        public static bool Active => owner != null && owner.Started && !owner.Paused && !owner.MapOpen && !owner.ShopOpen && !owner.IsOver;

        public static void Attach(Game g) { owner = g; held = down = 0; ui = -1; for (int i = 0; i < Max; i++) slots[i] = default; laidW = 0; }

        // ---------- layout ----------
        public static readonly Rect[] Box = new Rect[(int)Pad.Count];     // drawn
        static readonly Rect[] hit = new Rect[(int)Pad.Count];            // touched: a little larger, out to the screen edge
        /// <summary>0..1 per control, eased: how far it is pressed (drawing only).</summary>
        public static readonly float[] Press = new float[(int)Pad.Count];
        public static float Sc = 1, W = 1280;
        public const float H = 720;
        /// <summary>Safe-area insets in HUD units (camera cut-out, rounded corners) and the size of the controls (1 on
        /// phones, less on tablets: there 720 units are twice as tall and full-size pedals would be as big as a hand).</summary>
        public static float InL, InR, InT, InB, K = 1;
        public static Rect Wheel, MiniMap;
        static int laidW, laidH; static Rect laidSafe; static bool laidCourier;
        /// <summary>Tests: insets in pixels (left, right, top, bottom) instead of the device's safe area.</summary>
        public static Vector4 TestInsets;

        static Rect SafePx => TestInsets != Vector4.zero
            ? new Rect(TestInsets.x, TestInsets.w, Screen.width - TestInsets.x - TestInsets.y, Screen.height - TestInsets.z - TestInsets.w) : Screen.safeArea;

        static void Layout()
        {
            var safe = SafePx;
            if (laidW == Screen.width && laidH == Screen.height && laidSafe == safe && laidCourier == Game.Courier) return;
            laidW = Screen.width; laidH = Screen.height; laidSafe = safe; laidCourier = Game.Courier;
            Sc = Screen.height / H; W = Screen.width / Sc;
            InL = Mathf.Max(0, safe.xMin / Sc); InR = Mathf.Max(0, W - safe.xMax / Sc);
            InT = Mathf.Max(0, H - safe.yMax / Sc); InB = Mathf.Max(0, safe.yMin / Sc);
            // physical height of the screen: known on devices; a desktop test guesses it from the shape
            float mm = Application.isMobilePlatform && Screen.dpi > 0 ? Screen.height / Screen.dpi * 25.4f : W / H < 1.5f ? 150f : 68f;
            K = Mathf.Clamp(76f / mm, .7f, 1f);
            float x0 = InL + 26, x1 = W - InR - 26, y1 = H - InB - 22;

            // left: the steering wheel (its halves steer), the indicators above it
            float d = 216 * K;
            Wheel = new Rect(x0, y1 - d, d, d);
            Box[(int)Pad.Left] = new Rect(x0, y1 - d, d / 2, d); Box[(int)Pad.Right] = new Rect(x0 + d / 2, y1 - d, d / 2, d);
            hit[(int)Pad.Left] = Rect.MinMaxRect(0, y1 - d - 6 * K, x0 + d / 2, H);
            hit[(int)Pad.Right] = Rect.MinMaxRect(x0 + d / 2, y1 - d - 6 * K, x0 + d + 34 * K, H);
            float s = 68 * K, sy = y1 - d - 18 * K - s;
            Put(Pad.SignalLeft, x0, sy, s, s, 8 * K); Put(Pad.SignalRight, x0 + d - s, sy, s, s, 8 * K); Put(Pad.Hazard, x0 + (d - s) / 2, sy, s, s, 3 * K);

            // right: gas at the edge, the wider and shorter brake beside it, horn and hand brake above them
            float gw = 106 * K, gh = 200 * K, bw = 132 * K, bh = 148 * K, gap = 16 * K, rs = 84 * K;
            Box[(int)Pad.Gas] = new Rect(x1 - gw, y1 - gh, gw, gh);
            Box[(int)Pad.Brake] = new Rect(x1 - gw - gap - bw, y1 - bh, bw, bh);
            float mid = x1 - gw - gap / 2;
            hit[(int)Pad.Gas] = Rect.MinMaxRect(mid, y1 - gh - 6 * K, W, H);
            hit[(int)Pad.Brake] = Rect.MinMaxRect(mid - gap - bw - 8 * K, y1 - bh - 6 * K, mid, H);
            Put(Pad.Horn, x1 - gw / 2 - rs / 2, y1 - gh - gap - rs, rs, rs, 8 * K);
            Put(Pad.Hand, x1 - gw - gap - bw / 2 - rs / 2, y1 - bh - gap - rs, rs, rs, 8 * K);

            // top right: the minimap (tap: big map) with three round buttons under it, one block
            float kb = Mathf.Lerp(1, K, .6f), b = 66 * kb, bg = 11 * kb, mw = 3 * b + 2 * bg, mh = 150 * kb;
            float mx = W - InR - 16 - mw, my = InT + 14;
            MiniMap = new Rect(mx, my, mw, mh);
            Box[(int)Pad.Map] = MiniMap; hit[(int)Pad.Map] = Rect.MinMaxRect(mx - 6, 0, W, my + mh + 2);
            for (int i = 0; i < 3; i++) Put(i == 0 ? Pad.Shop : i == 1 ? Pad.Camera : Pad.Pause, mx + i * (b + bg), my + mh + bg, b, b, bg / 2);

            // kurye: "next order" beside the order list
            float lw = OrdersWidth;
            Put(Pad.Next, InL + 14 + lw + 10, InT + 88, 70 * kb, 70 * kb, 8);
            if (!Game.Courier) Box[(int)Pad.Next] = hit[(int)Pad.Next] = default;
        }

        public static float OrdersWidth => Mathf.Min(400, W * .4f);

        static void Put(Pad p, float x, float y, float w, float h, float grow)
        {
            Box[(int)p] = new Rect(x, y, w, h);
            hit[(int)p] = new Rect(x - grow, y - grow, w + 2 * grow, h + 2 * grow);
        }

        static bool Shown(Pad p) => p != Pad.Next || (owner.courier != null && owner.courier.Orders.Count > 1);

        static bool HitTest(Vector2 at, out Pad p)
        {
            for (int i = (int)Pad.Count - 1; i >= 0; i--)   // the small round ones first
                if (hit[i].Contains(at) && Shown((Pad)i)) { p = (Pad)i; return true; }
            p = Pad.Count; return false;
        }

        static Rect Grow(Rect r, float by) => new Rect(r.x - by, r.y - by, r.width + 2 * by, r.height + 2 * by);

        // ---------- once per frame ----------
        static void Refresh()
        {
            if (!Phone.On || frame == Time.frameCount) return;
            frame = Time.frameCount;
            Layout();
            for (int i = 0; i < Max; i++)
            {
                if (slots[i].ended) slots[i] = default;
                slots[i].began = false; slots[i].seen = false; slots[i].delta = Vector2.zero;
            }
            Read();
            for (int i = 0; i < Max; i++)   // a touch that vanished without an end (app switched away): let go
                if (slots[i].used && !slots[i].seen && !slots[i].ended) { slots[i].down = false; slots[i].ended = true; }

            bool active = Active;
            int nowHeld = 0; down = 0; lookHeld = false; lookDelta = Vector2.zero; pinch = 0;
            int look1 = -1, look2 = -1;
            if (ui >= 0 && !slots[ui].used) ui = -1;
            for (int i = 0; i < Max; i++)
            {
                if (!slots[i].used) continue;
                if (slots[i].began) Land(i, active);
                if (slots[i].role == Role.Menu) { if (ui < 0) ui = i; continue; }
                if (!active || !slots[i].down) continue;
                var at = slots[i].pos;
                switch (slots[i].role)
                {
                    case Role.Steer:   // slide between the halves; off the wheel lets go
                        if (Grow(Wheel, 60 * K).Contains(at) || hit[(int)Pad.Left].Contains(at) || hit[(int)Pad.Right].Contains(at))
                            nowHeld |= 1 << (int)(at.x < Wheel.center.x ? Pad.Left : Pad.Right);
                        break;
                    case Role.Pedal:   // one thumb can roll from the gas onto the brake
                        if (Grow(hit[(int)Pad.Gas], 14 * K).Contains(at) && at.x >= hit[(int)Pad.Gas].x) nowHeld |= 1 << (int)Pad.Gas;
                        else if (Grow(hit[(int)Pad.Brake], 14 * K).Contains(at)) nowHeld |= 1 << (int)Pad.Brake;
                        break;
                    case Role.Hand: if (Grow(hit[(int)Pad.Hand], 14 * K).Contains(at)) nowHeld |= 1 << (int)Pad.Hand; break;
                    case Role.Look: if (look1 < 0) look1 = i; else if (look2 < 0) look2 = i; break;
                }
            }
            held = nowHeld;
            if (look1 >= 0)
            {
                lookHeld = true;
                if (look2 < 0) lookDelta = new Vector2(slots[look1].delta.x, -slots[look1].delta.y);   // y up, like the mouse
                else
                {   // two fingers: zoom by the ratio of their distance (CameraRig: zoom × e^(−0.12 · scroll))
                    float now = (slots[look1].pos - slots[look2].pos).magnitude;
                    float was = (slots[look1].pos - slots[look1].delta - slots[look2].pos + slots[look2].delta).magnitude;
                    if (now > 20 && was > 20) pinch = Mathf.Log(now / was) / .12f;
                }
            }
            float ease = Mathf.Min(1, Time.unscaledDeltaTime * 18f);
            for (int i = 0; i < Press.Length; i++)
            {
                bool on = (held & (1 << i)) != 0;
                if (!on && active && i > (int)Pad.Hand)
                    for (int f = 0; f < Max; f++) if (slots[f].down && slots[f].role == Role.Tap && (int)slots[f].pad == i) on = true;
                if ((down & (1 << i)) != 0) Press[i] = 1;
                else Press[i] += ((on ? 1 : 0) - Press[i]) * ease;
            }
        }

        static void Land(int i, bool active)
        {
            if (!active) { slots[i].role = Role.Menu; return; }
            if (!HitTest(slots[i].pos, out var p)) { slots[i].role = Role.Look; return; }
            slots[i].pad = p;
            if (p == Pad.Left || p == Pad.Right) slots[i].role = Role.Steer;
            else if (p == Pad.Gas || p == Pad.Brake) slots[i].role = Role.Pedal;
            else if (p == Pad.Hand) slots[i].role = Role.Hand;
            else { slots[i].role = Role.Tap; down |= 1 << (int)p; }
        }

        static void Feed(int id, Vector2 px, bool isDown)
        {
            int at = -1, free = -1;
            for (int i = 0; i < Max; i++) { if (slots[i].used && slots[i].id == id) { at = i; break; } if (free < 0 && !slots[i].used) free = i; }
            var pos = new Vector2(px.x / Sc, H - px.y / Sc);
            if (at < 0)
            {
                if (!isDown || free < 0) return;
                slots[free] = new Slot { id = id, used = true, down = true, began = true, seen = true, px = px, pos = pos, start = pos };
                return;
            }
            slots[at].seen = true; slots[at].delta = pos - slots[at].pos; slots[at].px = px; slots[at].pos = pos;
            if (!isDown && !slots[at].ended) { slots[at].down = false; slots[at].ended = true; }
        }

        static bool ready;
        static void Read()
        {
#if ENABLE_INPUT_SYSTEM
            if (!ready) { ready = true; if (!EnhancedTouchSupport.enabled) EnhancedTouchSupport.Enable(); }
            var touches = Finger.activeTouches;
            for (int i = 0; i < touches.Count; i++)
            {
                var t = touches[i];
                Feed(t.touchId, t.screenPosition, t.phase != UnityEngine.InputSystem.TouchPhase.Ended && t.phase != UnityEngine.InputSystem.TouchPhase.Canceled);
            }
            var m = Mouse.current; if (m != null) Feed(MouseId, m.position.ReadValue(), m.leftButton.isPressed);   // desktop test, tablets with a mouse
            var pen = Pen.current; if (pen != null) Feed(PenId, pen.position.ReadValue(), pen.tip.isPressed);
#else
            for (int i = 0; i < Input.touchCount; i++) { var t = Input.GetTouch(i); Feed(t.fingerId, t.position, t.phase != UnityEngine.TouchPhase.Ended && t.phase != UnityEngine.TouchPhase.Canceled); }
            if (Input.touchCount == 0) Feed(MouseId, Input.mousePosition, Input.GetMouseButton(0));
#endif
            for (int i = 0; i < test.Length; i++)
                if (test[i].on || test[i].was) { Feed(TestId - i, new Vector2(test[i].at.x * Sc, (H - test[i].at.y) * Sc), test[i].on); test[i].was = test[i].on; }
        }

        // ---------- tests: fingers from code, through the same path as real ones ----------
        struct Fake { public bool on, was; public Vector2 at; }
        static readonly Fake[] test = new Fake[4];
        public static void TestTouch(int finger, Vector2 hud) { test[finger].on = true; test[finger].at = hud; }
        public static void TestTouch(int finger, Pad p) => TestTouch(finger, Box[(int)p].center);
        public static void TestLift(int finger) => test[finger].on = false;
    }
}
