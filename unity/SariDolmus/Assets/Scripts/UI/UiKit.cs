using System.Collections.Generic;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Small IMGUI kit for the menus (2026-12-07 redesign): rounded panels (9-sliced generated textures), text styles
    /// cached per size, code-drawn icons (gear, question mark, power, back), buttons, pill switches, segmented choices,
    /// sliders and key caps. Everything is laid out in the HUD's 720-high space (Hud scales GUI.matrix), so the same
    /// numbers fit 1280×720 and 2880×1800. No per-frame allocations: styles and textures are made once.
    /// </summary>
    public static class Ui
    {
        public static readonly Color Yellow = MatLib.Hex(0xffc800), YellowHi = MatLib.Hex(0xffd84a), Ink = MatLib.Hex(0x1d1f24);
        public static readonly Color Panel = new Color(.075f, .082f, .095f, .93f), PanelLine = new Color(1, 1, 1, .07f);
        public static readonly Color Text = new Color(.95f, .95f, .96f), Sub = new Color(.66f, .68f, .72f), Faint = new Color(1, 1, 1, .1f);
        public static readonly Color Red = MatLib.Hex(0xe5483a), Green = MatLib.Hex(0x3cc46b);
        /// <summary>Opacity multiplier for everything drawn (fading cards).</summary>
        public static float Alpha = 1f;
        // The project renders in linear space and IMGUI treats GUI.color / text colours as linear values: an sRGB colour
        // came out much lighter (the first panels were mid-grey, the yellow pale). Convert, so the hex values mean what
        // they say. Alpha stays as it is.
        static readonly bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
        static Color A(Color c) { var l = linear ? c.linear : c; return new Color(l.r, l.g, l.b, c.a * Alpha); }
        // Text is different: the font shader takes the colour as sRGB already, so converting it darkens it (grey captions
        // nearly black, yellow turns orange). The phone screens use the true colour; the PC look stays as it was.
        static Color T(Color c) => Phone.On ? new Color(c.r, c.g, c.b, c.a * Alpha) : A(c);

        // ---------- rounded rectangles ----------
        static readonly Dictionary<int, GUIStyle> rounds = new Dictionary<int, GUIStyle>();

        static GUIStyle RoundStyle(int r)
        {
            if (rounds.TryGetValue(r, out var st)) return st;
            int n = 2 * r + 2;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "UiRound" + r, hideFlags = HideFlags.DontUnloadUnusedAsset };   // only a GUIStyle holds it: IL2CPP dropped it with the Boot scene (Android)
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float cx = Mathf.Clamp(x + .5f, r, n - r), cy = Mathf.Clamp(y + .5f, r, n - r);
                    float d = Mathf.Sqrt((x + .5f - cx) * (x + .5f - cx) + (y + .5f - cy) * (y + .5f - cy)) - r;   // < 0 inside
                    t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(.5f - d)));
                }
            t.Apply(false, true);
            st = new GUIStyle { border = new RectOffset(r, r, r, r), normal = { background = t } };
            rounds[r] = st;
            return st;
        }

        /// <summary>Filled rounded rectangle (radius in HUD units; clamped to half the shorter side).</summary>
        public static void Round(Rect rc, Color c, float radius)
        {
            if (Event.current.type != EventType.Repaint || c.a <= 0) return;
            int r = Mathf.Clamp(Mathf.RoundToInt(Mathf.Min(radius, Mathf.Min(rc.width, rc.height) / 2f)), 1, 40);
            var o = GUI.color; GUI.color = A(c);
            RoundStyle(r).Draw(rc, false, false, false, false);
            GUI.color = o;
        }

        public static void Rect(Rect rc, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            var o = GUI.color; GUI.color = A(c); GUI.DrawTexture(rc, Texture2D.whiteTexture); GUI.color = o;
        }

        static Texture2D grad;
        /// <summary>Vertical shade: `top` alpha at the top edge fading to `bottom` alpha.</summary>
        public static void Shade(Rect rc, Color c, float top, float bottom)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (grad == null)
            {
                grad = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "UiGrad" };
                for (int y = 0; y < 64; y++) grad.SetPixel(0, y, new Color(1, 1, 1, Mathf.SmoothStep(0, 1, y / 63f)));   // y 0 = bottom row
                grad.Apply(false, true);
            }
            var o = GUI.color;
            // texture alpha 0 at the bottom, 1 at the top: draw it twice to get any top/bottom pair
            GUI.color = new Color(c.r, c.g, c.b, top); GUI.DrawTexture(rc, grad);
            GUI.color = new Color(c.r, c.g, c.b, bottom); GUI.DrawTextureWithTexCoords(rc, grad, new Rect(0, 1, 1, -1));
            GUI.color = o;
        }

        // ---------- crisp shapes (touch controls): any rounded plate or outline, drawn once at twice the HUD size ----------
        static readonly Dictionary<long, Texture2D> plates = new Dictionary<long, Texture2D>();

        /// <summary>Rounded plate of rc's size (line 0 = filled, else an outline that thick). Unlike Round it has no
        /// radius limit (circles) and stays sharp when the HUD is scaled up on a phone screen.</summary>
        public static void Plate(Rect rc, Color c, float radius, int line = 0)
        {
            if (Event.current.type != EventType.Repaint || c.a <= 0) return;
            int w = Mathf.Clamp(Mathf.RoundToInt(rc.width), 2, 1000), h = Mathf.Clamp(Mathf.RoundToInt(rc.height), 2, 1000);
            int r = Mathf.Clamp(Mathf.RoundToInt(radius), 1, Mathf.Min(w, h) / 2);
            long key = (((long)w * 1024 + h) * 1024 + r) * 32 + Mathf.Clamp(line, 0, 31);
            if (!plates.TryGetValue(key, out var t) || t == null) plates[key] = t = MakePlate(w, h, r, line);
            var o = GUI.color; GUI.color = A(c); GUI.DrawTexture(rc, t); GUI.color = o;
        }

        static Texture2D MakePlate(int w, int h, int r, int line)
        {
            const int S = 2;
            var t = new Texture2D(w * S, h * S, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, name = "UiPlate" };
            var px = new Color32[w * S * h * S];
            for (int y = 0; y < h * S; y++)
                for (int x = 0; x < w * S; x++)
                {
                    float u = (x + .5f) / S, v = (y + .5f) / S;
                    float dx = u - Mathf.Clamp(u, r, w - r), dy = v - Mathf.Clamp(v, r, h - r);
                    float d = (dx == 0 || dy == 0) ? Mathf.Max(Mathf.Max(-u, u - w), Mathf.Max(-v, v - h)) : Mathf.Sqrt(dx * dx + dy * dy) - r;   // < 0 inside
                    if (line > 0) d = Mathf.Max(d, -line - d);
                    px[y * w * S + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(.25f - d * S)));
                }
            t.SetPixels32(px); t.Apply(true, true);
            return t;
        }

        /// <summary>Tinted texture turned by `deg` clockwise about its centre.</summary>
        public static void Turned(Rect rc, Texture t, Color c, float deg)
        {
            if (Event.current.type != EventType.Repaint) return;
            var old = GUI.matrix; var o = GUI.color; Vector3 at = rc.center;
            GUI.matrix = old * Matrix4x4.TRS(at, Quaternion.Euler(0, 0, deg), Vector3.one) * Matrix4x4.Translate(-at);
            GUI.color = A(c); GUI.DrawTexture(rc, t); GUI.color = o; GUI.matrix = old;
        }

        /// <summary>A tap or click on rc. Phones: the menu finger landed and was lifted on it (TouchControls), whatever
        /// IMGUI itself hears of touches; elsewhere the plain invisible IMGUI button as before.</summary>
        public static bool Tap(Rect rc)
        {
            if (!Phone.On) return GUI.Button(rc, GUIContent.none, GUIStyle.none);
            return Event.current.type == EventType.Repaint && TouchControls.UiUp && rc.Contains(TouchControls.UiStart) && rc.Contains(TouchControls.UiPos);
        }

        // ---------- text ----------
        static readonly Dictionary<int, GUIStyle> texts = new Dictionary<int, GUIStyle>();

        /// <summary>Cached label style: size, bold, alignment (0 left, 1 centre, 2 right), wrap.</summary>
        public static GUIStyle Style(int size, bool bold = false, int align = 0, bool wrap = false)
        {
            int key = size * 16 + (bold ? 8 : 0) + align * 2 + (wrap ? 1 : 0);
            if (texts.TryGetValue(key, out var st)) return st;
            st = new GUIStyle(GUI.skin.label)
            {
                fontSize = size, fontStyle = bold ? FontStyle.Bold : FontStyle.Normal, wordWrap = wrap, richText = false,
                alignment = align == 0 ? TextAnchor.MiddleLeft : align == 1 ? TextAnchor.MiddleCenter : TextAnchor.MiddleRight,
                clipping = wrap ? TextClipping.Clip : TextClipping.Overflow, padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0),
            };
            texts[key] = st;
            return st;
        }

        public static void Label(Rect rc, string s, int size, Color c, bool bold = false, int align = 0, bool wrap = false)
        {
            var st = Style(size, bold, align, wrap);
            st.normal.textColor = T(c);
            GUI.Label(rc, s, st);
        }

        /// <summary>Text over the 3D world: a soft dark copy under it keeps it readable on bright sky and pale walls.</summary>
        public static void Shadowed(Rect rc, string s, int size, Color c, bool bold = false, int align = 0)
        {
            var st = Style(size, bold, align);
            st.normal.textColor = new Color(0, 0, 0, .55f * c.a * Alpha);
            GUI.Label(new Rect(rc.x + 1.2f, rc.y + 1.5f, rc.width, rc.height), s, st);
            st.normal.textColor = T(c);
            GUI.Label(rc, s, st);
        }

        static readonly GUIContent measure = new GUIContent();
        public static float Width(string s, int size, bool bold = false) { measure.text = s; return Style(size, bold).CalcSize(measure).x; }
        public static float Height(string s, int size, float width) { measure.text = s; return Style(size, false, 0, true).CalcHeight(measure, width); }

        // ---------- icons (64², white on clear, tinted when drawn) ----------
        public enum Icon { Gear, Help, Power, Back, Close, Bus, Map, Box, Moto,
                           // phones (touch controls)
                           Turn, Signal, Hazard, Pause, Camera, Wrench, Horn, HandBrake, Expand, Tea, Swipe, Next, Pedals }
        static readonly Texture2D[] icons = new Texture2D[22];

        public static void DrawIcon(Rect rc, Icon i, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            var t = icons[(int)i] ??= MakeIcon(i);
            var o = GUI.color; GUI.color = A(c); GUI.DrawTexture(rc, t); GUI.color = o;
        }

        /// <summary>The icon mirrored left to right (left arrows).</summary>
        public static void DrawIconFlipped(Rect rc, Icon i, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            var t = icons[(int)i] ??= MakeIcon(i);
            var o = GUI.color; GUI.color = A(c); GUI.DrawTextureWithTexCoords(rc, t, new Rect(1, 0, -1, 1)); GUI.color = o;
        }

        static Texture2D MakeIcon(Icon i)
        {
            int N = i >= Icon.Turn ? 160 : 64;   // the touch controls are drawn large on dense phone screens
            var t = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, name = "UiIcon" + i };
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + .5f) / N * 2 - 1, v = (y + .5f) / N * 2 - 1;   // -1..1, v up
                    float d = IconSdf(i, u, v);                                    // < 0 inside, in units of the half size
                    t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(.5f - d * N / 2f)));
                }
            t.Apply(true, true);
            return t;
        }

        static float Seg(float px, float py, float ax, float ay, float bx, float by)
        {
            float vx = bx - ax, vy = by - ay, wx = px - ax, wy = py - ay;
            float h = Mathf.Clamp01((wx * vx + wy * vy) / (vx * vx + vy * vy));
            float dx = wx - vx * h, dy = wy - vy * h;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        static float IconSdf(Icon i, float u, float v)
        {
            float r = Mathf.Sqrt(u * u + v * v), a = Mathf.Atan2(v, u);
            switch (i)
            {
                case Icon.Gear:
                {
                    // ring with eight teeth and a hole
                    float teeth = .62f + .16f * Mathf.Clamp(Mathf.Cos(a * 8) * 2.2f, -1, 1) * .5f + .08f;
                    float outer = r - teeth, hole = .27f - r;
                    return Mathf.Max(outer, hole);
                }
                case Icon.Help:
                {
                    // question mark: an arc, a short stem and a dot
                    float arc = Mathf.Abs(Mathf.Sqrt(u * u + (v - .28f) * (v - .28f)) - .3f) - .1f;
                    float ang = Mathf.Atan2(v - .28f, u) * Mathf.Rad2Deg;   // open lower-left part of the ring
                    if (ang < -60 && ang > -180) arc = 9;
                    float stem = Seg(u, v, 0f, -.03f, 0f, -.28f) - .1f;
                    float hook = Seg(u, v, .15f, .02f, 0f, -.03f) - .1f;
                    float dot = Mathf.Sqrt(u * u + (v + .6f) * (v + .6f)) - .12f;
                    return Mathf.Min(Mathf.Min(arc, stem), Mathf.Min(hook, dot));
                }
                case Icon.Power:
                {
                    float ring = Mathf.Abs(r - .55f) - .1f;
                    float deg = a * Mathf.Rad2Deg;
                    if (deg > 55 && deg < 125) ring = Mathf.Max(ring, .2f);   // gap at the top
                    float bar = Seg(u, v, 0, .1f, 0, .78f) - .1f;
                    return Mathf.Min(ring, bar);
                }
                case Icon.Back: return Mathf.Min(Seg(u, v, .25f, .6f, -.3f, 0f), Seg(u, v, -.3f, 0f, .25f, -.6f)) - .11f;
                case Icon.Close: return Mathf.Min(Seg(u, v, -.5f, -.5f, .5f, .5f), Seg(u, v, -.5f, .5f, .5f, -.5f)) - .11f;
                case Icon.Bus:
                {
                    // side view of a van: rounded body, a window band cut out, two wheels
                    float bx = Mathf.Abs(u) - .78f, by = Mathf.Abs(v - .12f) - .4f;
                    float body = Mathf.Min(Mathf.Max(bx, by), 0) + Mathf.Sqrt(Mathf.Max(bx, 0) * Mathf.Max(bx, 0) + Mathf.Max(by, 0) * Mathf.Max(by, 0)) - .1f;
                    float win = Mathf.Max(Mathf.Abs(u + .04f) - .64f, Mathf.Abs(v - .26f) - .13f);
                    float wheel = Mathf.Min(Mathf.Sqrt((u + .45f) * (u + .45f) + (v + .36f) * (v + .36f)), Mathf.Sqrt((u - .45f) * (u - .45f) + (v + .36f) * (v + .36f))) - .19f;
                    return Mathf.Min(Mathf.Max(body, -win), wheel);
                }
                case Icon.Box:
                {
                    // parcel: a box, the lid's fold line cut across it and the tape's two edges cut down from the top
                    float bx = Mathf.Max(Mathf.Abs(u) - .62f, Mathf.Abs(v + .05f) - .5f);
                    float fold = Mathf.Abs(v - .2f) - .045f;
                    float tape = Mathf.Max(Mathf.Abs(Mathf.Abs(u) - .13f) - .04f, .2f - v);
                    return Mathf.Max(bx, -Mathf.Min(fold, tape));
                }
                case Icon.Moto:
                {
                    // side view of a scooter: two wheels, a low floor, the leg shield and bars, the top box at the back
                    float wheel = Mathf.Min(Mathf.Sqrt((u + .55f) * (u + .55f) + (v + .45f) * (v + .45f)), Mathf.Sqrt((u - .55f) * (u - .55f) + (v + .45f) * (v + .45f))) - .24f;
                    float body = Seg(u, v, -.62f, -.1f, .05f, -.25f) - .13f;
                    float rear = Mathf.Max(Mathf.Abs(u + .38f) - .3f, Mathf.Abs(v + .02f) - .14f);
                    float shield = Seg(u, v, .3f, -.28f, .42f, .38f) - .09f;
                    float bars = Seg(u, v, .3f, .45f, .55f, .45f) - .06f;
                    float box = Mathf.Max(Mathf.Abs(u + .62f) - .2f, Mathf.Abs(v - .3f) - .2f);
                    return Mathf.Min(Mathf.Min(Mathf.Min(wheel, body), Mathf.Min(rear, shield)), Mathf.Min(bars, box));
                }
                case Icon.Turn: return Mathf.Min(Seg(u, v, -.24f, .56f, .3f, 0f), Seg(u, v, .3f, 0f, -.24f, -.56f)) - .16f;   // chevron to the right
                case Icon.Signal:
                {   // indicator arrow to the right
                    float head = Mathf.Max(-.02f - u, (Mathf.Abs(v) - (.78f - u) * .86f) * .76f);
                    float shaft = Mathf.Max(Mathf.Abs(v) - .27f, Mathf.Max(-.72f - u, u - .1f));
                    return Mathf.Min(head, shaft);
                }
                case Icon.Hazard:
                {   // the dashboard's double triangle
                    float tri = Mathf.Max(-(v + .2f), .866f * Mathf.Abs(u) + .5f * (v + .2f));
                    return Mathf.Min(Mathf.Abs(tri - .44f) - .075f, Mathf.Abs(tri - .19f) - .065f);
                }
                case Icon.Pause: return Mathf.Max(Mathf.Abs(Mathf.Abs(u) - .27f) - .13f, Mathf.Abs(v) - .54f);
                case Icon.Camera:
                {
                    float bx = Mathf.Max(Mathf.Abs(u) - .66f, 0), by = Mathf.Max(Mathf.Abs(v + .1f) - .38f, 0);
                    float body = Mathf.Min(Mathf.Sqrt(bx * bx + by * by) - .12f, Mathf.Max(Mathf.Abs(u) - .27f, Mathf.Abs(v - .45f) - .17f));
                    float lens = Mathf.Abs(Mathf.Sqrt(u * u + (v + .1f) * (v + .1f)) - .29f) - .065f;
                    return Mathf.Max(body, -lens);
                }
                case Icon.Wrench:
                {   // open-end spanner, jaw to the upper right
                    float head = Mathf.Sqrt((u - .36f) * (u - .36f) + (v - .36f) * (v - .36f)) - .39f;
                    float jaw = Seg(u, v, .42f, .42f, .9f, .9f) - .17f;
                    float grip = Seg(u, v, -.55f, -.55f, .2f, .2f) - .17f;
                    float eye = .07f - Mathf.Sqrt((u + .54f) * (u + .54f) + (v + .54f) * (v + .54f));
                    return Mathf.Max(Mathf.Min(Mathf.Max(head, -jaw), grip), eye);
                }
                case Icon.Horn:
                {   // the bugle of a steering-wheel horn button
                    float k = Mathf.Clamp01((u + .1f) / .75f);
                    float bell = Mathf.Max((Mathf.Abs(v - .1f) - (.09f + .42f * k * k)) * .8f, Mathf.Max(-.12f - u, u - .66f));
                    float tube = Seg(u, v, -.7f, .1f, -.05f, .1f) - .09f;
                    float mouth = Mathf.Max(Mathf.Abs(u + .74f) - .06f, Mathf.Abs(v - .1f) - .19f);
                    float lx = u + .27f, coil = Mathf.Sqrt(lx * lx * .55f + (v + .1f) * (v + .1f));
                    coil = Mathf.Max(Mathf.Abs(coil - .22f) - .065f, v - .1f);
                    return Mathf.Min(Mathf.Min(bell, tube), Mathf.Min(mouth, coil));
                }
                case Icon.HandBrake:
                {   // the dashboard's (P)
                    float ring = Mathf.Abs(r - .52f) - .06f;
                    float shoe = Mathf.Max(Mathf.Abs(r - .8f) - .065f, (Mathf.Abs(v) - Mathf.Abs(u) * .8f) * .7f);
                    float stem = Seg(u, v, -.13f, -.26f, -.13f, .26f) - .07f;
                    float bx = u + .02f, bowl = Mathf.Max(Mathf.Abs(Mathf.Sqrt(bx * bx + (v - .11f) * (v - .11f)) - .15f) - .068f, -.12f - u);
                    return Mathf.Min(Mathf.Min(ring, shoe), Mathf.Min(stem, bowl));
                }
                case Icon.Expand:
                {   // the four corners of a frame: opens to the full map
                    float au = Mathf.Abs(u), av = Mathf.Abs(v);
                    return Mathf.Min(Seg(au, av, .6f, .6f, .6f, .24f), Seg(au, av, .6f, .6f, .24f, .6f)) - .12f;
                }
                case Icon.Tea:
                {   // a tulip-shaped tea glass on its saucer, steaming: time for a break
                    float y = Mathf.Clamp(v, -.62f, .34f), k = (y + .62f) / .96f;   // 0 foot .. 1 rim
                    float half = .25f + .1f * Mathf.Sin(Mathf.Clamp01(k / .62f) * Mathf.PI) + .15f * Mathf.SmoothStep(0, 1, (k - .55f) / .45f);
                    float glass = Mathf.Max(Mathf.Abs(u) - half, Mathf.Abs(v + .14f) - .48f);
                    float air = Mathf.Max(Mathf.Abs(u) - half + .075f, Mathf.Max(.17f - v, v - .5f));   // empty above the tea
                    float saucer = Seg(u, v, -.52f, -.74f, .52f, -.74f) - .065f;
                    float wave = Mathf.Abs(Mathf.Abs(u + .05f * Mathf.Sin(v * 14f)) - .13f) - .035f;
                    float steam = Mathf.Max(wave, Mathf.Max(.48f - v, v - .88f));
                    return Mathf.Min(Mathf.Min(Mathf.Max(glass, -air), saucer), steam);
                }
                case Icon.Swipe:
                {   // a fingertip sliding left and right
                    float dot = r - .2f, au = Mathf.Abs(u);
                    return Mathf.Min(dot, Mathf.Min(Seg(au, v, .82f, 0, .56f, .26f), Seg(au, v, .82f, 0, .56f, -.26f)) - .075f);
                }
                case Icon.Next:
                {   // a sight: aim at another order
                    float ring = Mathf.Abs(r - .55f) - .075f, au = Mathf.Abs(u), av = Mathf.Abs(v);
                    float ticks = Mathf.Min(Seg(au, v, .5f, 0, .86f, 0), Seg(u, av, 0, .5f, 0, .86f)) - .075f;
                    return Mathf.Min(Mathf.Min(ring, ticks), r - .17f);
                }
                case Icon.Pedals:
                {   // brake and gas as on the screen: a wide low plate and a narrow tall one, ribbed
                    float bx = Mathf.Max(Mathf.Abs(u + .4f) - .3f, 0), by = Mathf.Max(Mathf.Abs(v + .3f) - .28f, 0);
                    float gx = Mathf.Max(Mathf.Abs(u - .54f) - .16f, 0), gy = Mathf.Max(Mathf.Abs(v) - .58f, 0);
                    float plates = Mathf.Min(Mathf.Abs(Mathf.Sqrt(bx * bx + by * by) - .14f), Mathf.Abs(Mathf.Sqrt(gx * gx + gy * gy) - .14f)) - .055f;
                    float ribB = Seg(u, Mathf.Abs(v + .3f), -.6f, .12f, -.2f, .12f), ribG = Mathf.Min(Seg(u, Mathf.Abs(v), .44f, .32f, .64f, .32f), Seg(u, v, .44f, 0, .64f, 0));
                    return Mathf.Min(plates, Mathf.Min(ribB, ribG) - .06f);
                }
                case Icon.Map:
                {
                    // location pin
                    float head = Mathf.Sqrt(u * u + (v - .2f) * (v - .2f)) - .42f;
                    float tip = Mathf.Max(Mathf.Abs(u) - (v + .75f) * .45f, -(v + .75f));
                    tip = Mathf.Max(tip, v - .2f);
                    float hole = .16f - Mathf.Sqrt(u * u + (v - .2f) * (v - .2f));
                    return Mathf.Max(Mathf.Min(head, tip), hole);
                }
            }
            return 1;
        }

        // ---------- controls ----------
        /// <summary>The mouse is over it; phones: the finger that landed on it is still there.</summary>
        public static bool Hover(Rect rc) => Phone.On ? TouchControls.UiDown && rc.Contains(TouchControls.UiStart) && rc.Contains(TouchControls.UiPos) : rc.Contains(Event.current.mousePosition);

        public enum Kind { Primary, Secondary, Danger }

        /// <summary>Rounded button; Primary = dolmuş yellow with dark text.</summary>
        public static bool Button(Rect rc, string text, Kind kind = Kind.Secondary, int size = 18)
        {
            bool h = Hover(rc);
            Color bg = kind == Kind.Primary ? (h ? YellowHi : Yellow) : kind == Kind.Danger ? (h ? new Color(.85f, .3f, .26f) : new Color(.62f, .2f, .18f, .95f)) : (h ? new Color(1, 1, 1, .2f) : new Color(1, 1, 1, .1f));
            Round(rc, bg, Mathf.Min(12, rc.height / 2));
            Label(rc, text, size, kind == Kind.Primary ? Ink : Text, true, 1);
            return Tap(rc);
        }

        /// <summary>Round icon button (corner menu).</summary>
        public static bool IconButton(Rect rc, Icon icon, bool active = false)
        {
            bool h = Hover(rc);
            Round(rc, h || active ? Yellow : new Color(.08f, .09f, .1f, .78f), rc.height / 2);
            float p = rc.height * .24f;
            DrawIcon(new Rect(rc.x + p, rc.y + p, rc.width - 2 * p, rc.height - 2 * p), icon, h || active ? Ink : Text);
            return Tap(rc);
        }

        /// <summary>Pill switch (52×28) with "Açık / Kapalı" next to it; returns the new value.</summary>
        public static bool Switch(Rect rc, bool on)
        {
            var track = new Rect(rc.x, rc.y + (rc.height - 28) / 2, 52, 28);
            bool h = Hover(new Rect(rc.x, rc.y, 160, rc.height));
            Round(track, on ? Yellow : (h ? new Color(1, 1, 1, .28f) : new Color(1, 1, 1, .18f)), 14);
            float kx = on ? track.xMax - 25 : track.x + 3;
            Round(new Rect(kx, track.y + 3, 22, 22), on ? Ink : Text, 11);
            Label(new Rect(track.xMax + 12, rc.y, 100, rc.height), on ? "Açık" : "Kapalı", 16, on ? Text : Sub, true);
            return Tap(new Rect(rc.x, rc.y, 160, rc.height)) ? !on : on;
        }

        /// <summary>Options side by side; the chosen one is yellow. Returns the (new) index.</summary>
        public static int Segmented(Rect rc, string[] opts, int sel, int size = 15)
        {
            Round(rc, new Color(1, 1, 1, .08f), 10);
            float w = rc.width / opts.Length;
            int res = sel;
            for (int i = 0; i < opts.Length; i++)
            {
                var c = new Rect(rc.x + i * w + 3, rc.y + 3, w - 6, rc.height - 6);
                bool h = Hover(c);
                if (i == sel) Round(c, Yellow, 8);
                else if (h) Round(c, new Color(1, 1, 1, .1f), 8);
                Label(c, opts[i], size, i == sel ? Ink : Text, i == sel, 1);
                if (Tap(c)) res = i;
            }
            return res;
        }

        static int dragId;
        /// <summary>0..1 slider: track, yellow fill and knob; drag or click anywhere on it. The value in % on the right.</summary>
        public static float Slider(Rect rc, float v, string valueText)
        {
            int id = GUIUtility.GetControlID(FocusType.Passive);
            var track = new Rect(rc.x, rc.y + rc.height / 2 - 4, rc.width - 64, 8);
            var hit = new Rect(track.x - 8, rc.y, track.width + 16, rc.height);
            var e = Event.current;
            bool grabbed = Phone.On && TouchControls.UiDown && hit.Contains(TouchControls.UiStart);   // the finger landed on it: follow it anywhere
            if (grabbed) { if (e.type == EventType.Repaint) v = Mathf.Clamp01((TouchControls.UiPos.x - track.x) / track.width); }
            else if (!Phone.On) switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown:
                    if (hit.Contains(e.mousePosition) && e.button == 0) { GUIUtility.hotControl = id; dragId = id; v = Mathf.Clamp01((e.mousePosition.x - track.x) / track.width); GUI.changed = true; e.Use(); }
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl == id) { v = Mathf.Clamp01((e.mousePosition.x - track.x) / track.width); GUI.changed = true; e.Use(); }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == id) { GUIUtility.hotControl = 0; dragId = 0; e.Use(); }
                    break;
            }
            bool h = Phone.On ? grabbed : hit.Contains(e.mousePosition) || GUIUtility.hotControl == id;
            Round(track, new Color(1, 1, 1, .16f), 4);
            Round(new Rect(track.x, track.y, Mathf.Max(8, track.width * v), track.height), Yellow, 4);
            float kx = track.x + track.width * v;
            Round(new Rect(kx - 11, track.y - 7, 22, 22), h ? YellowHi : Text, 11);
            Label(new Rect(track.xMax + 14, rc.y, 50, rc.height), valueText, 16, Text, true, 2);
            return v;
        }

        /// <summary>A keyboard key cap with its label (auto width for longer labels).</summary>
        public static float KeyCap(float x, float y, string key, float h = 30, int size = 15)
        {
            float w = Mathf.Max(h, Width(key, size, true) + 16);
            var rc = new Rect(x, y, w, h);
            Round(new Rect(rc.x, rc.y + 2, rc.width, rc.height), new Color(0, 0, 0, .45f), 7);   // key side
            Round(rc, new Color(.93f, .93f, .9f), 7);
            Label(new Rect(rc.x, rc.y - 1, rc.width, rc.height), key, size, Ink, true, 1);
            return w;
        }

        /// <summary>Panel with a soft drop shadow and a thin yellow strip on top.</summary>
        public static void Card(Rect rc, bool strip = true)
        {
            Round(new Rect(rc.x - 2, rc.y + 4, rc.width + 4, rc.height + 4), new Color(0, 0, 0, .3f), 18);
            Round(rc, Phone.On ? new Color(Panel.r, Panel.g, Panel.b, .985f) : Panel, 16);
            if (strip) Round(new Rect(rc.x + 22, rc.y, rc.width - 44, 4), Yellow, 2);
        }
    }
}
