using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SariDolmus
{
    /// <summary>
    /// Text-free 3D shop (user request: "no writing, everything from 3D visuals"). A small stage far below the city
    /// is drawn by an overlay camera stacked on the game camera, over the left of the showroom view.
    /// - Tabs: wrench = performance, paint brush = looks; red cross = close (B / Esc also close).
    /// - Performance: engine block, tyre, brake disc, coil spring, seat. Three lamps show the level, a coin stack the
    ///   next price (gold = affordable, grey = not). Click = buy the next level.
    /// - Looks: paint cans, dash mats, rims, fringe, route boards, rear windows, horns. A glowing base marks what is
    ///   fitted, coins mark what is not owned yet. First click on an unowned item tries it on the bus (its coins
    ///   bounce), the second click buys it. Owned items fit on one click.
    /// - The till is a row of gold bars (5000 TL) and coins (500 TL) along the bottom.
    /// Icons spin slowly, grow under the mouse, pulse on a purchase and shake when the till is short.
    /// </summary>
    public class ShopScreen : MonoBehaviour
    {
        public const int Layer = 30;                       // unused layer; the game camera culls it
        static readonly Vector3 StageOrigin = new Vector3(0, -500, 0);
        const float Depth = 6f, Fov = 30f;

        enum Kind { TabPerf, TabLook, Close, Perf, Option, TabCar, Vehicle }

        class Icon
        {
            public Kind kind; public int a, b;
            public Transform root, vis;                    // root: placed + collider; vis: spun/scaled
            public Vector2 vp; public float size;          // viewport anchor and world size
            public float spin, pulse, shake, hover;
            public Renderer[] pips;                        // performance level lamps
            public Transform coins; public Renderer[] coinR;
            public GameObject ring;                        // "fitted" base
            public int page;                               // -1 = always visible
        }

        Game game; Shop shop;
        Camera baseCam, cam;
        Transform stage, pagePerf, pageLook, pageCar, moneyRoot, backdrop, backdropEdge;
        readonly List<Icon> icons = new List<Icon>();
        readonly Dictionary<Collider, Icon> byCollider = new Dictionary<Collider, Icon>();
        readonly List<GameObject> moneyCoins = new List<GameObject>(), moneyBars = new List<GameObject>();
        int tab, laidW, laidH, moneyShown = int.MinValue;
        float laidAspect;
        bool visible;
        Icon hovered;
        Material pipOn, pipOff, gold, goldDim, ringMat;

        public bool Visible => visible;
        public int IconCount => icons.Count;

        public void Init(Game g, Shop s, Camera gameCam)
        {
            game = g; shop = s; baseCam = gameCam;
            stage = new GameObject("ShopStage").transform;
            stage.SetParent(transform, false);
            stage.position = StageOrigin;

            var cgo = new GameObject("ShopCamera");
            cgo.transform.SetParent(stage, false);
            cam = cgo.AddComponent<Camera>();
            cam.cullingMask = 1 << Layer; cam.fieldOfView = Fov; cam.nearClipPlane = .1f; cam.farClipPlane = 20f;
            var d = cam.GetUniversalAdditionalCameraData();
            d.renderType = CameraRenderType.Overlay; d.renderShadows = false; d.renderPostProcessing = false;
            // joins the game camera's stack only while the shop is open: a stacked camera makes URP switch off
            // TAA and STP upscaling ("Disabling TAA and STP because camera is stacked"), also while driving
            baseCam.cullingMask &= ~(1 << Layer);
            cam.enabled = false;

            var lgo = new GameObject("ShopLight");
            lgo.transform.SetParent(stage, false);
            lgo.transform.localPosition = new Vector3(-1.5f, 1.5f, 2.5f);
            var l = lgo.AddComponent<Light>(); l.type = LightType.Point; l.range = 12f; l.intensity = 3f; l.shadows = LightShadows.None;
            l.color = MatLib.Hex(0xfff3e0);
            // a fill from the other side: the stage also gets the world's sun, which is dim or gone at night, and the
            // single key light left dark items (black mat, black rims) as silhouettes
            var fgo = new GameObject("ShopFill");
            fgo.transform.SetParent(stage, false);
            fgo.transform.localPosition = new Vector3(1.2f, .4f, 1.2f);
            var f = fgo.AddComponent<Light>(); f.type = LightType.Point; f.range = 12f; f.intensity = 2.2f; f.shadows = LightShadows.None;
            f.color = MatLib.Hex(0xe8f0ff);

            pipOn = MatLib.Emissive(MatLib.Hex(0xffc21a), MatLib.Hex(0xffb000), 1.6f);
            pipOff = MatLib.Flat(MatLib.Hex(0x3a3d44), .3f);
            gold = MatLib.Flat(MatLib.Hex(0xe2b43a), .7f, .9f);
            goldDim = MatLib.Flat(MatLib.Hex(0x6d6f75), .3f, .2f);
            ringMat = MatLib.Emissive(MatLib.Hex(0xffd23a), MatLib.Hex(0xffc000), 1.2f);

            pagePerf = Child(stage, "Perf"); pageLook = Child(stage, "Look"); pageCar = Child(stage, "Car");
            moneyRoot = Child(stage, "Till");
            Build();
            SetLayer(stage.gameObject);
            stage.gameObject.SetActive(false);
        }

        static Transform Child(Transform p, string n) { var t = new GameObject(n).transform; t.SetParent(p, false); return t; }

        static void SetLayer(GameObject g)
        {
            foreach (var t in g.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            foreach (var r in g.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            }
        }

        // ---------- open / close ----------
        public void SetVisible(bool v)
        {
            visible = v;
            stage.gameObject.SetActive(v);
            cam.enabled = v;
            var stack = baseCam.GetUniversalAdditionalCameraData().cameraStack;
            if (v && !stack.Contains(cam)) stack.Add(cam);
            else if (!v) stack.Remove(cam);
            hovered = null;
            if (v) { tab = 0; Layout(); Refresh(); }
        }

        void Update()
        {
            if (!visible) return;
            if (Screen.width != laidW || Screen.height != laidH || Mathf.Abs(baseCam.aspect - laidAspect) > .005f) Layout();
            if (shop.Money != moneyShown) RefreshMoney();
            float dt = Mathf.Min(.05f, Time.unscaledDeltaTime);

            hovered = Pick(Inp.MousePos);
            if (hovered != null && Inp.ClickDown) Activate(hovered);
            Animate(dt);
        }

        Icon Pick(Vector2 screen)
        {
            if (screen.x < 0) return null;
            var ray = cam.ScreenPointToRay(screen);
            if (!Physics.Raycast(ray, out var hit, 30f, 1 << Layer, QueryTriggerInteraction.Collide)) return null;
            return byCollider.TryGetValue(hit.collider, out var ic) && (ic.page < 0 || ic.page == tab) ? ic : null;
        }

        void Activate(Icon ic)
        {
            switch (ic.kind)
            {
                case Kind.TabPerf: tab = 0; Refresh(); ic.pulse = 1; break;
                case Kind.TabLook: tab = 1; Refresh(); ic.pulse = 1; break;
                case Kind.TabCar: tab = 2; Refresh(); ic.pulse = 1; break;
                case Kind.Vehicle:
                    // owned → drive it, not owned → buy and drive it (the scene reloads around the new vehicle)
                    if (shop.ChooseVehicle(ic.a)) { ic.pulse = 1; if (ic.a != shop.CurrentVehicle) game.audioFx.Coins(); } else ic.shake = 1;
                    break;
                case Kind.Close: game.SetShopOpen(false); break;
                case Kind.Perf:
                    if (shop.BuyLevel(ic.a)) { ic.pulse = 1; game.audioFx.Coins(); } else ic.shake = 1;
                    Refresh(); break;
                case Kind.Option:
                    if (shop.Owns(ic.a, ic.b) || shop.Shown(ic.a) != ic.b) { shop.Select(ic.a, ic.b); ic.pulse = .6f; }
                    else if (shop.BuyOption(ic.a, ic.b)) { ic.pulse = 1; game.audioFx.Coins(); }
                    else ic.shake = 1;
                    Refresh(); break;
            }
        }

        void Animate(float dt)
        {
            float t = Time.unscaledTime;
            for (int i = 0; i < icons.Count; i++)
            {
                var ic = icons[i];
                if (ic.page >= 0 && ic.page != tab) continue;
                ic.hover = Mathf.MoveTowards(ic.hover, ic == hovered ? 1 : 0, dt * 6);
                ic.spin += dt * (20f + 70f * ic.hover);
                ic.pulse = Mathf.MoveTowards(ic.pulse, 0, dt * 2.5f);
                ic.shake = Mathf.MoveTowards(ic.shake, 0, dt * 2.5f);
                float s = ic.size * (1 + .18f * ic.hover + .35f * Mathf.Sin(ic.pulse * Mathf.PI));
                ic.vis.localScale = new Vector3(s, s, s);
                // sway instead of a full turn: flat items (mats, boards, stickers) would show their thin edge
                float yaw = ic.kind == Kind.Option || ic.kind == Kind.Perf ? Mathf.Sin(ic.spin * .03f) * 38f
                          : ic.kind == Kind.Vehicle ? 150f + ic.spin * .5f : 0;   // vehicles turn slowly on their stand
                ic.vis.localRotation = Quaternion.Euler(14f, yaw, 0);
                ic.vis.localPosition = new Vector3(Mathf.Sin(t * 40f) * .06f * ic.shake * ic.size * 4f, 0, 0);
                if (ic.coins != null && ic.coins.gameObject.activeSelf)
                {
                    bool bounce = ic.kind == Kind.Option && shop.Shown(ic.a) == ic.b && !shop.Owns(ic.a, ic.b);
                    ic.coins.localPosition = ic.coins.localPosition.x * Vector3.right + Vector3.up * (CoinY(ic) + (bounce ? Mathf.Abs(Mathf.Sin(t * 6f)) * ic.size * .3f : 0));
                }
            }
        }

        static float CoinY(Icon ic) => ic.kind == Kind.Option ? -ic.size * .85f : -ic.size * .1f;

        // ---------- state → visuals ----------
        void Refresh()
        {
            pagePerf.gameObject.SetActive(tab == 0);
            pageLook.gameObject.SetActive(tab == 1);
            pageCar.gameObject.SetActive(tab == 2);
            foreach (var ic in icons)
            {
                if (ic.kind == Kind.TabPerf || ic.kind == Kind.TabLook || ic.kind == Kind.TabCar)
                    ic.ring.SetActive(ic.kind == Kind.TabPerf ? tab == 0 : ic.kind == Kind.TabLook ? tab == 1 : tab == 2);
                else if (ic.kind == Kind.Vehicle)
                {
                    bool owned = shop.OwnsVehicle(ic.a);
                    ic.ring.SetActive(shop.CurrentVehicle == ic.a);
                    SetCoins(ic, owned ? 0 : 9, shop.Money >= Shop.VehiclePrice[ic.a]);
                }
                else if (ic.kind == Kind.Perf)
                {
                    int lvl = shop.Level(ic.a), price = shop.NextPrice(ic.a);
                    for (int k = 0; k < ic.pips.Length; k++) ic.pips[k].sharedMaterial = k < lvl ? pipOn : pipOff;
                    SetCoins(ic, price < 0 ? 0 : Mathf.Clamp(Mathf.CeilToInt(price / 250f), 1, 9), price >= 0 && shop.Money >= price);
                }
                else if (ic.kind == Kind.Option)
                {
                    var opt = Shop.Looks[ic.a].opts[ic.b];
                    bool owned = shop.Owns(ic.a, ic.b);
                    ic.ring.SetActive(shop.Picked(ic.a) == ic.b);
                    SetCoins(ic, owned ? 0 : Mathf.Clamp(Mathf.CeilToInt(opt.price / 200f), 1, 6), shop.Money >= opt.price);
                }
            }
            RefreshMoney();
        }

        void SetCoins(Icon ic, int n, bool affordable)
        {
            ic.coins.gameObject.SetActive(n > 0);
            for (int k = 0; k < ic.coinR.Length; k++)
            {
                ic.coinR[k].gameObject.SetActive(k < n);
                ic.coinR[k].sharedMaterial = affordable ? gold : goldDim;
            }
        }

        /// <summary>Till along the bottom: one gold bar per 5000 TL (max 8), one coin per further 500 TL (max 9).</summary>
        void RefreshMoney()
        {
            moneyShown = shop.Money;
            int m = Mathf.Max(0, moneyShown), bars = Mathf.Min(moneyBars.Count, m / 5000), coins = Mathf.Min(moneyCoins.Count, (m % 5000) / 500);
            for (int i = 0; i < moneyBars.Count; i++) moneyBars[i].SetActive(i < bars);
            for (int i = 0; i < moneyCoins.Count; i++) moneyCoins[i].SetActive(i < coins);
            // refresh affordability of the visible price stacks
            foreach (var ic in icons)
            {
                if (ic.coinR == null) continue;
                int price = ic.kind == Kind.Perf ? shop.NextPrice(ic.a) : ic.kind == Kind.Option ? Shop.Looks[ic.a].opts[ic.b].price
                          : ic.kind == Kind.Vehicle ? Shop.VehiclePrice[ic.a] : -1;
                var mat = price >= 0 && moneyShown >= price ? gold : goldDim;
                for (int k = 0; k < ic.coinR.Length; k++) ic.coinR[k].sharedMaterial = mat;
            }
        }

        // ---------- layout (viewport anchors; the stage camera has the game camera's aspect) ----------
        void Layout()
        {
            laidW = Screen.width; laidH = Screen.height; laidAspect = baseCam.aspect;
            cam.aspect = baseCam.aspect;
            foreach (var ic in icons) ic.root.position = cam.ViewportToWorldPoint(new Vector3(ic.vp.x, ic.vp.y, Depth));
            float unit = 2 * Depth * Mathf.Tan(Fov * .5f * Mathf.Deg2Rad);   // world height of the screen
            // dark backing slab over the left 48 % of the screen (the street behind made the icons hard to read)
            const float bd = Depth + 1.5f;
            float bh = 2 * bd * Mathf.Tan(Fov * .5f * Mathf.Deg2Rad), bw = bh * cam.aspect;
            backdrop.position = cam.ViewportToWorldPoint(new Vector3(.24f, .5f, bd));
            backdrop.localScale = new Vector3(bw * .48f, bh * 1.02f, .05f);
            backdropEdge.position = cam.ViewportToWorldPoint(new Vector3(.48f, .5f, bd - .05f));
            backdropEdge.localScale = new Vector3(bh * .012f, bh * 1.02f, .06f);
            moneyRoot.position = cam.ViewportToWorldPoint(new Vector3(.05f, .045f, Depth));
            for (int i = 0; i < moneyBars.Count; i++) moneyBars[i].transform.localPosition = new Vector3(i * unit * .045f, 0, 0);
            float x0 = moneyBars.Count * unit * .045f + unit * .02f;
            for (int i = 0; i < moneyCoins.Count; i++) moneyCoins[i].transform.localPosition = new Vector3(x0 + i * unit * .03f, 0, 0);
            Physics.SyncTransforms();
        }

        // ---------- building ----------
        float Unit => 2 * Depth * Mathf.Tan(Fov * .5f * Mathf.Deg2Rad);

        Icon Add(Transform page, Kind k, int a, int b, Vector2 vp, float sizeVp, int pageIndex)
        {
            var root = Child(page, k.ToString());
            float size = sizeVp * Unit;
            var col = root.gameObject.AddComponent<BoxCollider>();
            col.size = Vector3.one * size * (!Game.Mobile ? 1.15f : k == Kind.Option || k == Kind.Close ? 1.65f : 1.35f); col.isTrigger = true;   // phones: finger-sized
            var vis = Child(root, "Vis");
            var ic = new Icon { kind = k, a = a, b = b, root = root, vis = vis, vp = vp, size = size, page = pageIndex, spin = (a * 7 + b * 13) * 11f };
            byCollider[col] = ic;
            icons.Add(ic);
            return ic;
        }

        GameObject P(Transform parent, PrimitiveType t, Vector3 pos, Vector3 scale, Material m, Vector3 euler = default)
        {
            var g = SimpleCar.Part(parent.gameObject, t, pos, scale, m);
            g.transform.localRotation = Quaternion.Euler(euler);
            return g;
        }

        Material cardFace, cardEdge;
        /// <summary>A light card behind an icon (w × h in icon sizes, shifted xOff to the right), with a darker rim.</summary>
        void Card(Icon ic, float w, float h, float xOff)
        {
            if (cardFace == null)
            {
                cardFace = MatLib.Flat(MatLib.Hex(0xf6f3ec), .25f);
                cardEdge = MatLib.Flat(MatLib.Hex(0xb9ad97), .2f);
            }
            float s = ic.size, y = ic.kind == Kind.Option ? -.22f * s : 0;
            P(ic.root, PrimitiveType.Cube, new Vector3(xOff * s, y, s * .85f), new Vector3(w * s, h * s, s * .04f), cardFace);
            P(ic.root, PrimitiveType.Cube, new Vector3(xOff * s, y, s * .9f), new Vector3(w * s + s * .08f, h * s + s * .08f, s * .04f), cardEdge);
        }

        /// <summary>Sanayi workshop pegboard: warm light board with a grid of dark holes.</summary>
        static Texture2D PegboardTexture() => MatLib.Tex(64, 64, (x, y) =>
        {
            float dx = (x % 16) - 7.5f, dy = (y % 16) - 7.5f;
            if (dx * dx + dy * dy < 5.5f) return new Color(.32f, .29f, .25f);
            float n = MatLib.Hash(x, y, 91) * .04f + Mathf.PerlinNoise(x * .07f, y * .07f) * .05f;
            return new Color(.80f + n, .74f + n, .62f + n);
        });

        /// <summary>Pedestal ring under an icon (fitted item / active tab).</summary>
        GameObject Ring(Icon ic, float y)
        {
            var g = P(ic.root, PrimitiveType.Cylinder, new Vector3(0, y * ic.size, 0), new Vector3(ic.size * .95f, ic.size * .025f, ic.size * .95f), ringMat);
            return g;
        }

        void Coins(Icon ic, int max, float x)
        {
            ic.coins = Child(ic.root, "Coins");
            ic.coins.localPosition = new Vector3(x * ic.size, CoinY(ic), -ic.size * .1f);
            ic.coinR = new Renderer[max];
            for (int k = 0; k < max; k++)
            {
                float cs = ic.kind == Kind.Option ? .36f : .34f;
                var c = P(ic.coins, PrimitiveType.Cylinder, new Vector3(0, k * ic.size * .055f, 0), new Vector3(ic.size * cs, ic.size * .022f, ic.size * cs), gold);
                ic.coinR[k] = c.GetComponent<Renderer>();
            }
        }

        void Build()
        {
            // workshop pegboard (sanayi) instead of a flat dark slab: light, so dark items stay readable on their cards
            var peg = MatLib.Make(Color.white, .1f, 0f, PegboardTexture(), new Vector2(7, 11)); peg.name = "ShopPegboard";
            backdrop = P(stage, PrimitiveType.Cube, Vector3.zero, Vector3.one, peg).transform;
            backdropEdge = P(stage, PrimitiveType.Cube, Vector3.zero, Vector3.one, MatLib.Emissive(MatLib.Hex(0xf5b400), MatLib.Hex(0xf5b400), .4f)).transform;

            // tabs + close (always visible)
            var tp = Add(stage, Kind.TabPerf, 0, 0, new Vector2(.06f, .92f), .075f, -1); Wrench(tp.vis); tp.ring = Ring(tp, -.55f);
            var tl = Add(stage, Kind.TabLook, 0, 0, new Vector2(.14f, .92f), .075f, -1); Brush(tl.vis); tl.ring = Ring(tl, -.55f);
            var tc = Add(stage, Kind.TabCar, 0, 0, new Vector2(.22f, .92f), .075f, -1); MiniVan(tc.vis); tc.ring = Ring(tc, -.55f);
            var cl = Add(stage, Kind.Close, 0, 0, new Vector2(.44f, .92f), .06f, -1); Cross(cl.vis);

            // vehicles page: each vehicle as a turning scale model (the real game model), price coins under it
            for (int v = 0; v < VehicleSpec.All.Length; v++)
            {
                var ic = Add(pageCar, Kind.Vehicle, v, 0, new Vector2(.24f, .64f - v * .34f), .2f, 2);
                ScaleModel(ic.vis, VehicleSpec.All[v]);
                ic.ring = Ring(ic, -.42f);
                Coins(ic, 9, 1.05f);
                Card(ic, 2.0f, 1.45f, 0);
            }

            // performance page: five big icons in a column, level lamps and the next price to their right
            for (int p = 0; p < Shop.Perfs.Length; p++)
            {
                var ic = Add(pagePerf, Kind.Perf, p, 0, new Vector2(.09f, .76f - p * .145f), .1f, 0);
                switch (p)
                {
                    case Shop.Engine: Engine(ic.vis); break;
                    case Shop.Tyres: Tyre(ic.vis, MatLib.Hex(0x9aa0a8), .7f, .85f); break;
                    case Shop.Brakes: Brake(ic.vis); break;
                    case Shop.Suspension: Spring(ic.vis); break;
                    default: Seat(ic.vis); break;
                }
                ic.pips = new Renderer[Shop.MaxLevel];
                for (int k = 0; k < Shop.MaxLevel; k++)
                    ic.pips[k] = P(ic.root, PrimitiveType.Cube, new Vector3(ic.size * (.9f + k * .38f), 0, 0), Vector3.one * ic.size * .24f, pipOff).GetComponent<Renderer>();
                Coins(ic, 9, 2.25f);
                ic.coins.localPosition = new Vector3(ic.size * 2.25f, CoinY(ic) - ic.size * .2f, 0);
                Card(ic, 3.3f, 1.25f, 1.15f);   // one card per row: item, level lamps, price
            }

            // looks page: one row per group, options left to right (spacing shrinks so long rows stay on the board)
            for (int c = 0; c < Shop.Looks.Length; c++)
            {
                var opts = Shop.Looks[c].opts;
                float step = Mathf.Min(.066f, .355f / Mathf.Max(1, opts.Length - 1));   // last card stays clear of the divider
                for (int o = 0; o < opts.Length; o++)
                {
                    var ic = Add(pageLook, Kind.Option, c, o, new Vector2(.06f + o * step, .8f - c * .105f), .05f, 1);
                    LookIcon(ic.vis, c, o, opts[o]);
                    ic.ring = Ring(ic, -.62f);
                    Coins(ic, 6, .62f);
                    Card(ic, 1.3f, 1.55f, 0);
                }
            }
            foreach (var ic in icons) if (ic.kind == Kind.TabPerf || ic.kind == Kind.TabLook || ic.kind == Kind.TabCar || ic.kind == Kind.Close) Card(ic, 1.35f, 1.35f, 0);

            // till
            for (int i = 0; i < 8; i++)
                moneyBars.Add(P(moneyRoot, PrimitiveType.Cube, Vector3.zero, new Vector3(Unit * .038f, Unit * .014f, Unit * .02f), gold, new Vector3(0, 0, 0)));
            for (int i = 0; i < 9; i++)
                moneyCoins.Add(P(moneyRoot, PrimitiveType.Cylinder, Vector3.zero, new Vector3(Unit * .022f, Unit * .003f, Unit * .022f), gold, new Vector3(80, 0, 0)));
        }

        // ---------- icon models (unit size, centred) ----------
        void LookIcon(Transform v, int c, int o, Shop.Option opt)
        {
            switch (c)
            {
                case Shop.Paint: PaintCan(v, opt.color); break;
                case Shop.DashMat:
                    // velvet mat shown almost upright (a flat mat seen from the front is a sliver), gold border, pompoms
                    P(v, PrimitiveType.Cube, new Vector3(0, .08f, 0), new Vector3(.9f, .55f, .06f), MatLib.Flat(opt.color, .05f), new Vector3(-12, 0, 0));
                    P(v, PrimitiveType.Cube, new Vector3(0, -.2f, -.02f), new Vector3(.94f, .05f, .08f), MatLib.Flat(MatLib.Hex(0xd4a42a), .6f, .6f));
                    P(v, PrimitiveType.Cube, new Vector3(0, .36f, .04f), new Vector3(.94f, .05f, .08f), MatLib.Flat(MatLib.Hex(0xd4a42a), .6f, .6f), new Vector3(-12, 0, 0));
                    for (int k = -2; k <= 2; k++)
                        P(v, PrimitiveType.Sphere, new Vector3(k * .19f, -.3f, -.03f), Vector3.one * .12f, k % 2 == 0 ? MatLib.Flat(MatLib.Hex(0xd4a42a), .6f, .6f) : MatLib.Flat(opt.color, .05f));
                    break;
                case Shop.Rims: Tyre(v, opt.color, opt.smooth, opt.metal); break;
                case Shop.Fringe:
                    if (o == 0) { Nothing(v); break; }
                    P(v, PrimitiveType.Cube, new Vector3(0, .25f, 0), new Vector3(.95f, .2f, .06f), MatLib.Flat(MatLib.Hex(0x5e1220), .05f));
                    for (int k = 0; k < 9; k++)
                    {
                        float x = -.42f + k * .105f;
                        P(v, PrimitiveType.Cube, new Vector3(x, 0, 0), new Vector3(.05f, .3f, .04f), MatLib.Flat(MatLib.Hex(0x5e1220), .05f));
                        P(v, PrimitiveType.Sphere, new Vector3(x, -.18f, 0), Vector3.one * .08f, MatLib.Flat(MatLib.Hex(0xd4a42a), .6f, .6f));
                    }
                    break;
                case Shop.Board:
                {
                    Color bg = o == 1 ? MatLib.Hex(0xf5c400) : o == 2 ? MatLib.Hex(0x111214) : Color.white;
                    Color fg = o == 1 ? MatLib.Hex(0x111214) : o == 2 ? MatLib.Hex(0xffa020) : MatLib.Hex(0xc0281e);
                    P(v, PrimitiveType.Cube, Vector3.zero, new Vector3(1f, .36f, .06f), MatLib.Flat(bg, .3f));
                    var line = o == 2 ? MatLib.Emissive(fg, fg, 1.2f) : MatLib.Flat(fg, .3f);
                    P(v, PrimitiveType.Cube, new Vector3(0, .05f, -.04f), new Vector3(.8f, .09f, .02f), line);    // abstract lettering
                    P(v, PrimitiveType.Cube, new Vector3(0, -.09f, -.04f), new Vector3(.5f, .05f, .02f), line);
                    break;
                }
                case Shop.Sticker:
                    if (o == 0) { Nothing(v); break; }
                    P(v, PrimitiveType.Cube, Vector3.zero, new Vector3(.95f, .6f, .05f), MatLib.Flat(MatLib.Hex(0x1a2228), .9f));
                    P(v, PrimitiveType.Cube, new Vector3(0, -.32f, 0), new Vector3(1f, .08f, .07f), MatLib.Flat(MatLib.Hex(0xf2ab00), .3f));
                {
                    // one white stroke per word of the sticker (ANAMIN DUASI / MAŞALLAH / KADER YOLCUSU), no letters
                    var white = MatLib.Flat(MatLib.Hex(0xf4f1e8), .3f);
                    if (o == 2) P(v, PrimitiveType.Cube, new Vector3(0, .12f, -.035f), new Vector3(.7f, .1f, .02f), white);
                    else
                    {
                        float w0 = o == 1 ? .34f : .3f, w1 = o == 1 ? .3f : .44f;
                        P(v, PrimitiveType.Cube, new Vector3(-.4f + w0 / 2, .12f, -.035f), new Vector3(w0, .1f, .02f), white);
                        P(v, PrimitiveType.Cube, new Vector3(.4f - w1 / 2, .12f, -.035f), new Vector3(w1, .1f, .02f), white);
                    }
                    break;
                }
                default: Horn(v, o); break;
            }
        }

        void PaintCan(Transform v, Color col)
        {
            P(v, PrimitiveType.Cylinder, Vector3.zero, new Vector3(.62f, .4f, .62f), MatLib.Flat(MatLib.Hex(0xc9ccd1), .6f, .8f));
            P(v, PrimitiveType.Cylinder, new Vector3(0, .02f, 0), new Vector3(.64f, .22f, .64f), MatLib.Flat(col, .7f, .05f));   // label band
            P(v, PrimitiveType.Cylinder, new Vector3(0, .42f, 0), new Vector3(.5f, .03f, .5f), MatLib.Flat(col, .8f, .05f));    // paint on the lid
            P(v, PrimitiveType.Sphere, new Vector3(.18f, .46f, .05f), new Vector3(.22f, .1f, .22f), MatLib.Flat(col, .8f, .05f)); // drip
        }

        void Tyre(Transform v, Color rim, float smooth, float metal)
        {
            var tyre = MatLib.Flat(MatLib.Hex(0x161617), .08f);
            P(v, PrimitiveType.Cylinder, Vector3.zero, new Vector3(.95f, .17f, .95f), tyre, new Vector3(90, 0, 0));
            var rm = MatLib.Make(rim, smooth, metal);
            P(v, PrimitiveType.Cylinder, new Vector3(0, 0, -.02f), new Vector3(.6f, .18f, .6f), rm, new Vector3(90, 0, 0));
            for (int k = 0; k < 5; k++)
                P(v, PrimitiveType.Cube, new Vector3(0, 0, -.2f), new Vector3(.08f, .5f, .03f), rm, new Vector3(0, 0, k * 36f));
            P(v, PrimitiveType.Cylinder, new Vector3(0, 0, -.21f), new Vector3(.16f, .03f, .16f), MatLib.Flat(MatLib.Hex(0xe4e8ee), .9f, 1f), new Vector3(90, 0, 0));
        }

        void Engine(Transform v)
        {
            var metal = MatLib.Flat(MatLib.Hex(0x6d737b), .5f, .7f);
            P(v, PrimitiveType.Cube, new Vector3(0, -.08f, 0), new Vector3(.8f, .5f, .5f), metal);
            P(v, PrimitiveType.Cube, new Vector3(0, .25f, 0), new Vector3(.82f, .16f, .4f), MatLib.Flat(MatLib.Hex(0xc0281e), .6f, .2f));   // valve cover
            for (int k = 0; k < 4; k++)
                P(v, PrimitiveType.Cylinder, new Vector3(-.3f + k * .2f, .38f, 0), new Vector3(.06f, .06f, .06f), MatLib.Flat(MatLib.Hex(0xe8e8e8), .4f));
            P(v, PrimitiveType.Cylinder, new Vector3(.45f, -.05f, 0), new Vector3(.32f, .05f, .32f), MatLib.Flat(MatLib.Hex(0x2a2c30), .4f), new Vector3(0, 0, 90));   // pulley
            P(v, PrimitiveType.Cube, new Vector3(0, -.05f, -.3f), new Vector3(.7f, .1f, .1f), MatLib.Flat(MatLib.Hex(0x8a5a3a), .3f, .6f));     // manifold
        }

        void Brake(Transform v)
        {
            var disc = MatLib.Flat(MatLib.Hex(0xb8bcc2), .7f, .9f);
            P(v, PrimitiveType.Cylinder, Vector3.zero, new Vector3(.9f, .04f, .9f), disc, new Vector3(90, 0, 0));
            P(v, PrimitiveType.Cylinder, new Vector3(0, 0, -.03f), new Vector3(.35f, .05f, .35f), MatLib.Flat(MatLib.Hex(0x4a4d53), .5f, .5f), new Vector3(90, 0, 0));
            for (int k = 0; k < 8; k++)
            {
                float a = k * Mathf.PI / 4;
                P(v, PrimitiveType.Cylinder, new Vector3(Mathf.Cos(a) * .3f, Mathf.Sin(a) * .3f, -.025f), new Vector3(.05f, .03f, .05f), MatLib.Flat(MatLib.Hex(0x222326), .4f), new Vector3(90, 0, 0));
            }
            P(v, PrimitiveType.Cube, new Vector3(.32f, .2f, -.05f), new Vector3(.24f, .4f, .2f), MatLib.Flat(MatLib.Hex(0xd8261c), .6f), new Vector3(0, 0, -30));   // caliper
        }

        void Spring(Transform v)
        {
            var coil = MatLib.Flat(MatLib.Hex(0xf2ab00), .5f, .3f);
            const int n = 36;
            for (int k = 0; k < n; k++)
            {
                float a = k / (float)n * Mathf.PI * 2 * 4.5f, y = -.45f + .9f * k / n;
                P(v, PrimitiveType.Sphere, new Vector3(Mathf.Cos(a) * .28f, y, Mathf.Sin(a) * .28f), Vector3.one * .13f, coil);
            }
            P(v, PrimitiveType.Cylinder, Vector3.zero, new Vector3(.14f, .5f, .14f), MatLib.Flat(MatLib.Hex(0x2a2c30), .5f, .6f));   // damper
            P(v, PrimitiveType.Cylinder, new Vector3(0, .5f, 0), new Vector3(.7f, .03f, .7f), MatLib.Flat(MatLib.Hex(0x6d737b), .5f, .7f));
            P(v, PrimitiveType.Cylinder, new Vector3(0, -.5f, 0), new Vector3(.7f, .03f, .7f), MatLib.Flat(MatLib.Hex(0x6d737b), .5f, .7f));
        }

        void Seat(Transform v)
        {
            var fabric = MatLib.Flat(MatLib.Hex(0x27354a), .05f);
            P(v, PrimitiveType.Cube, new Vector3(0, -.2f, .05f), new Vector3(.7f, .16f, .6f), fabric);
            P(v, PrimitiveType.Cube, new Vector3(0, .2f, .33f), new Vector3(.7f, .7f, .14f), fabric, new Vector3(-10, 0, 0));
            P(v, PrimitiveType.Cube, new Vector3(0, .62f, .37f), new Vector3(.36f, .2f, .12f), fabric, new Vector3(-10, 0, 0));
            P(v, PrimitiveType.Cube, new Vector3(0, -.32f, .05f), new Vector3(.72f, .05f, .62f), MatLib.Flat(MatLib.Hex(0x1c1e22), .3f));
            // a snowflake-ish A/C vent above the seat: comfort
            for (int k = 0; k < 3; k++)
                P(v, PrimitiveType.Cube, new Vector3(-.42f, .55f, .1f), new Vector3(.04f, .3f, .04f), MatLib.Flat(MatLib.Hex(0x8fd8ff), .6f), new Vector3(0, 0, k * 60f));
        }

        void Horn(Transform v, int o)
        {
            if (o == 3)   // small beep: a round black button horn
            {
                P(v, PrimitiveType.Cylinder, Vector3.zero, new Vector3(.6f, .12f, .6f), MatLib.Flat(MatLib.Hex(0x1b1c1f), .4f), new Vector3(90, 0, 0));
                P(v, PrimitiveType.Cylinder, new Vector3(0, 0, -.07f), new Vector3(.25f, .03f, .25f), MatLib.Flat(MatLib.Hex(0xb8bcc2), .7f, .9f), new Vector3(90, 0, 0));
                return;
            }
            int count = o == 0 ? 1 : o == 1 ? 2 : 3;
            var mat = MatLib.Flat(o == 1 ? MatLib.Hex(0xe4e8ee) : o == 2 ? MatLib.Hex(0xd4a42a) : MatLib.Hex(0x9aa0a8), .8f, .9f);
            for (int h = 0; h < count; h++)
            {
                float y = (h - (count - 1) / 2f) * .32f, len = .95f - h * .18f;
                // trumpet seen from the side: a pipe along x widening into a bell on the right (stacked discs)
                for (int k = 0; k < 7; k++)
                {
                    float r = .05f + k * k * .009f;
                    P(v, PrimitiveType.Cylinder, new Vector3(-len / 2 + len * k / 6f, y, 0), new Vector3(r * 2, len / 12f, r * 2), mat, new Vector3(0, 0, 90));
                }
                P(v, PrimitiveType.Cube, new Vector3(-len / 2 - .06f, y, 0), new Vector3(.16f, .16f, .16f), MatLib.Flat(MatLib.Hex(0x1b1c1f), .4f));   // compressor end
            }
        }

        void Nothing(Transform v)
        {
            var red = MatLib.Flat(MatLib.Hex(0xc0392b), .4f);
            for (int k = 0; k < 16; k++)
            {
                float a = k / 16f * Mathf.PI * 2;
                P(v, PrimitiveType.Cube, new Vector3(Mathf.Cos(a) * .4f, Mathf.Sin(a) * .4f, 0), new Vector3(.17f, .09f, .09f), red, new Vector3(0, 0, a * Mathf.Rad2Deg + 90));
            }
            P(v, PrimitiveType.Cube, Vector3.zero, new Vector3(.8f, .09f, .09f), red, new Vector3(0, 0, 45));
        }

        /// <summary>The vehicle's own game model shrunk to icon size (unit size = ~1.5 icon widths long), in its factory colour.</summary>
        void ScaleModel(Transform v, VehicleSpec spec)
        {
            var prefab = Resources.Load<GameObject>("Models/" + spec.Model);
            if (prefab == null) { MiniVan(v); return; }
            var g = Instantiate(prefab, v);
            float k = 1.5f / 7f;
            g.transform.localScale = Vector3.one * k;
            g.transform.localPosition = new Vector3(0, -.3f, 0);
            foreach (var r in g.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.materials;   // instances: the imported asset stays untouched
                foreach (var m in mats)
                {
                    string n = m.name.ToLowerInvariant();
                    if (n.StartsWith("paint")) MatLib.SetColor(m, spec.FactoryPaint);
                    else if (n.Contains("glass")) MatLib.MakeTransparent(m, .35f);
                }
            }
        }

        /// <summary>Tab icon: a little boxy minibus (body, dark window band, wheels).</summary>
        void MiniVan(Transform v)
        {
            var paint = MatLib.Flat(MatLib.Hex(0xf2ab00), .35f); var dark = MatLib.Flat(MatLib.Hex(0x1d2a38), .6f); var tyre = MatLib.Flat(MatLib.Hex(0x1a1a1c), .3f);
            P(v, PrimitiveType.Cube, new Vector3(0, .05f, 0), new Vector3(1f, .5f, .4f), paint);
            P(v, PrimitiveType.Cube, new Vector3(-.02f, .15f, -.205f), new Vector3(.86f, .17f, .02f), dark);
            P(v, PrimitiveType.Cube, new Vector3(.51f, .12f, 0), new Vector3(.02f, .26f, .34f), dark);
            foreach (float x in new[] { -.3f, .3f })
                P(v, PrimitiveType.Cylinder, new Vector3(x, -.22f, -.2f), new Vector3(.2f, .03f, .2f), tyre, new Vector3(90, 0, 0));
        }

        void Wrench(Transform v)
        {
            var steel = MatLib.Flat(MatLib.Hex(0xb8bcc2), .7f, .9f);
            P(v, PrimitiveType.Cube, Vector3.zero, new Vector3(.16f, .9f, .08f), steel, new Vector3(0, 0, -35));
            P(v, PrimitiveType.Cylinder, new Vector3(.27f, .38f, 0), new Vector3(.36f, .05f, .36f), steel, new Vector3(90, 0, 0));
            P(v, PrimitiveType.Cube, new Vector3(.36f, .5f, -.01f), new Vector3(.16f, .2f, .12f), MatLib.Flat(MatLib.Hex(0x1d1f24), .3f), new Vector3(0, 0, -35));   // jaw gap
        }

        void Brush(Transform v)
        {
            P(v, PrimitiveType.Cylinder, new Vector3(-.18f, -.22f, 0), new Vector3(.12f, .32f, .12f), MatLib.Flat(MatLib.Hex(0x8a5a3a), .3f), new Vector3(0, 0, 35));
            P(v, PrimitiveType.Cube, new Vector3(.1f, .18f, 0), new Vector3(.3f, .14f, .14f), MatLib.Flat(MatLib.Hex(0xb8bcc2), .7f, .9f), new Vector3(0, 0, 35));
            P(v, PrimitiveType.Cube, new Vector3(.22f, .35f, 0), new Vector3(.28f, .24f, .12f), MatLib.Flat(MatLib.Hex(0xf2ab00), .3f), new Vector3(0, 0, 35));
        }

        void Cross(Transform v)
        {
            var red = MatLib.Emissive(MatLib.Hex(0xd8261c), MatLib.Hex(0xd8261c), .5f);
            P(v, PrimitiveType.Cube, Vector3.zero, new Vector3(1f, .2f, .2f), red, new Vector3(0, 0, 45));
            P(v, PrimitiveType.Cube, Vector3.zero, new Vector3(1f, .2f, .2f), red, new Vector3(0, 0, -45));
        }

        // ---------- tests ----------
        public void TestShowTab(int t) { tab = t; Refresh(); }

        /// <summary>AutoShot: click the performance icon `p` through the real picking path (screen point → ray).</summary>
        public bool TestClickPerf(int p)
        {
            foreach (var ic in icons)
                if (ic.kind == Kind.Perf && ic.a == p)
                {
                    tab = 0; Refresh();
                    var hit = Pick(cam.WorldToScreenPoint(ic.root.position));
                    if (hit != ic) return false;
                    Activate(ic);
                    return true;
                }
            return false;
        }
    }
}
