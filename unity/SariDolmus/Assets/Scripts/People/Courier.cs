using System.Collections.Generic;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Kurye mode (GameSettings.Mode 1, 2026-12-07; Zeynel: "motosiklet ile kullanıcı kurye olarak paket dağıtsın,
    /// dükkanlardan paket alıp evlere teslim etsin ve paket başı para kazansın"):
    /// - orders come in by themselves (up to MaxOrders at once): a parcel from one of the map's shop fronts (the same
    ///   sign boards FacadeLife letters: the real OSM shops and the made-up ones) to a door of a real building;
    /// - the nearest open step is the target (Tab picks the next order): green ring + GPS to the shop, orange to the
    ///   door; stopping at the kerb there (or on the pavement by the door) collects / delivers;
    /// - pay grows with the route length (shop leg + delivery leg); fast delivery earns a tip, a late one half pay, a
    ///   hard crash while carrying costs a quarter of the pay; an order far past its time is cancelled;
    /// - a shopkeeper waits at the shop and the customer at the door; the parcel flies between them and the top box.
    /// Choices use their own System.Random (fixed seed in tests), never Rng (it lays out the city).
    /// The money is Mission.Money, so the wallet and the shop are shared with the dolmuş mode.
    /// </summary>
    public class Courier : MonoBehaviour
    {
        /// <summary>A place on the map: the facade point people stand at and the kerb spot the scooter halts at.</summary>
        public class Place
        {
            public Mission.Stop stop;   // px/pz: kerb spot in the road; sx/sz: shop front / door; fx/fz: pavement → road
            public Vector2 front, n;    // front point on the pavement and the facade's outward normal
            public string name;         // "DÖNERCİ" / "80. Yıl Caddesi No: 14"
        }

        public class Order
        {
            public int no;              // shown on the HUD and the map
            public Place shop, dest;
            public int pay; public float limit, age, route;
            public bool picked, damaged;
            public bool Late => age > limit;
            public float Left => limit - age;
        }

        // ---- tuning (chosen for the game, not from data; docs: unity/CLAUDE.md → Kurye modu) ----
        public const int MaxOrders = 3;
        public const float ShopMin = 120f, ShopMax = 450f, DoorMin = 200f, DoorMax = 650f;   // straight-line bands
        public const int PayBase = 25; public const float PayPerM = .08f;                     // TL, TL per route metre
        public const float LimitSpeed = 7f, LimitExtra = 45f;                                 // m/s average, + seconds
        public const float TipFrom = .4f;                                                      // share of the time still left
        public const float LateCut = .5f, DamageCut = .25f;                                    // share of the pay lost
        public const int CancelFine = 15;                                                      // TL, cancelled after 2 × limit
        public const float StopRadius = 5.5f, DoorRadius = 4f, StopSpeed = 1.5f;              // m, m, m/s
        public const float OfferMin = 22f, OfferMax = 38f;                                     // s between new orders

        public readonly List<Order> Orders = new List<Order>();
        public readonly List<Place> Shops = new List<Place>();
        public Order Focus;
        /// <summary>Tests / HUD: totals of this session.</summary>
        public int Delivered, PickedUp, Earned, Cancelled, Fines, Offered;
        public int LastPay, LastTip;
        public int Carried { get { int n = 0; foreach (var o in Orders) if (o.picked) n++; return n; } }

        Game game; BusController bus; Mission mission;
        System.Random rnd;
        float nextOffer = 1.5f, holdT, refocusT;
        int serial;
        bool manualFocus;
        readonly List<Vector2> routeTmp = new List<Vector2>();
        readonly List<Vector2> buildingCentres = new List<Vector2>();
        readonly Dictionary<int, Place> doorCache = new Dictionary<int, Place>();
        readonly List<Place> recentShops = new List<Place>();
        readonly List<int> recentDoors = new List<int>();

        public void Build(Game g)
        {
            game = g; bus = g.bus; mission = g.mission;
            rnd = GameSettings.IsTest ? new System.Random(4242) : new System.Random();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            if (Game.Osm && RoadNet.Current != null && OsmCity.Current != null)
            {
                for (int i = 0; i < CityBuilder.ShopSigns.Count; i++)
                {
                    string nm = FacadeLife.SignName(i); if (nm == null) continue;
                    var s = CityBuilder.ShopSigns[i]; var n3 = s.rot * Vector3.forward;
                    var nrm = new Vector2(n3.x, n3.z).normalized;
                    var pl = KerbPlace(new Vector2(s.pos.x, s.pos.z) + nrm * 1.3f, nrm, nm, false);
                    if (pl != null) Shops.Add(pl);
                }
                foreach (var poly in OsmCity.Current.BuildingPolys)
                {
                    var c = Vector2.zero; foreach (var q in poly) c += q;
                    buildingCentres.Add(c / Mathf.Max(1, poly.Length));
                }
            }
            else
            {   // grid city: shops on the block fronts, doors on the building footprints facing the street
                for (int i = 0; i < CityBuilder.ShopSigns.Count; i++)
                {
                    string nm = FacadeLife.SignName(i); if (nm == null) continue;
                    var s = CityBuilder.ShopSigns[i]; var n3 = s.rot * Vector3.forward;
                    var pl = GridPlace(new Vector2(s.pos.x, s.pos.z), new Vector2(n3.x, n3.z).normalized, nm, 1.3f);
                    if (pl != null) Shops.Add(pl);
                }
                foreach (var f in CityBuilder.Footprints) buildingCentres.Add(new Vector2(f.x, f.y));
            }
            bus.Crashed += OnCrash;
            BuildPins();
            Debug.Log($"[SariDolmus] courier: {Shops.Count} shops of {CityBuilder.ShopSigns.Count} boards, {buildingCentres.Count} buildings, {clock.Elapsed.TotalMilliseconds:F0} ms");
        }

        // ---------- places ----------
        /// <summary>Real map: the kerb spot in front of a facade point (the nearest street within ~28 m, on the facade's
        /// side), or null when there is no street, it is off the playable map, or a building is in the way.</summary>
        Place KerbPlace(Vector2 front, Vector2 nrm, string name, bool door)
        {
            var net = RoadNet.Current; var city = OsmCity.Current;
            var e = net.Nearest(front + nrm * 6f, out float s, out _);
            if (e == null) return null;
            var p = RoadNet.PointAt(e, s, out var t);
            var toFront = front - p;
            if (toFront.magnitude > 28f || Vector2.Dot(toFront, nrm) > -1f) return null;   // the street must lie in front of the facade
            var r = RoadNet.Right(t) * (Vector2.Dot(toFront, RoadNet.Right(t)) >= 0 ? 1 : -1);   // road centre → this kerb
            // halt at the kerb; with a parking strip at the outer edge of the traffic lane (the strip is full of cars)
            var at = p + r * (e.parking > 0 ? e.DriveLane + 1f : e.KerbStop);
            if (!city.Map.InPlay(at, -15f) || !city.Map.InPlay(front, -15f)) return null;
            if (city.InsideBuildingPad(at, .5f) || city.InsideBuildingPad(front, .1f)) return null;
            if (door) name = (string.IsNullOrEmpty(e.name) ? "Sokak" : e.name) + " No: " + (1 + (int)(MatLib.Hash((int)front.x, (int)front.y, 9191) * 58));
            return new Place
            {
                front = front, n = nrm, name = name,
                stop = new Mission.Stop { px = at.x, pz = at.y, sx = front.x, sz = front.y, fx = -r.x, fz = -r.y, name = name },
            };
        }

        /// <summary>Grid city: the facade's block edge, the kerb lane just beyond it.</summary>
        Place GridPlace(Vector2 facade, Vector2 nrm, string name, float outward)
        {
            if (City.Blocks.Count == 0) return null;
            var bc = City.Blocks[0]; float bd = float.MaxValue;
            foreach (var b in City.Blocks) { float d = (b - facade).sqrMagnitude; if (d < bd) { bd = d; bc = b; } }
            nrm = Mathf.Abs(nrm.x) > Mathf.Abs(nrm.y) ? new Vector2(Mathf.Sign(nrm.x), 0) : new Vector2(0, Mathf.Sign(nrm.y));
            float edge = City.B / 2 - Mathf.Abs(Vector2.Dot(facade - bc, nrm));
            if (edge < 0 || edge > City.B / 2) return null;
            // the backdrop buildings beyond the edge roads line up with the block columns: their side walls passed the
            // test above and gave addresses out in the void, behind the city's edge (an order nobody could deliver)
            if (Mathf.Abs(Vector2.Dot(facade - bc, new Vector2(nrm.y, nrm.x))) > City.B / 2) return null;
            var front = facade + nrm * outward;
            var at = facade + nrm * (edge + 2.6f);
            return new Place
            {
                front = front, n = nrm, name = name,
                stop = new Mission.Stop { px = at.x, pz = at.y, sx = front.x, sz = front.y, fx = nrm.x, fz = nrm.y, name = name },
            };
        }

        /// <summary>A door of building bi (cached): the street-facing wall closest to its street, at its middle.</summary>
        Place Door(int bi)
        {
            if (doorCache.TryGetValue(bi, out var cached)) return cached;
            Place best = null; float bestD = float.MaxValue;
            if (Game.Osm && OsmCity.Current != null)
            {
                var poly = OsmCity.Current.BuildingPolys[bi];
                for (int i = 0; i < poly.Length; i++)
                {
                    Vector2 a = poly[i], b = poly[(i + 1) % poly.Length]; float len = (b - a).magnitude;
                    if (len < 5f) continue;
                    var t = (b - a) / len; var nrm = RoadNet.Right(t);   // footprints are counter-clockwise: right = out
                    var front = (a + b) / 2 + nrm * .7f;
                    var pl = KerbPlace(front, nrm, null, true);
                    if (pl == null) continue;
                    float d = (new Vector2(pl.stop.px, pl.stop.pz) - front).magnitude - (pl.name.StartsWith("Sokak") ? 0 : 3f);   // named streets first
                    if (d < bestD) { bestD = d; best = pl; }
                }
            }
            else if (bi < CityBuilder.Footprints.Count)
            {
                var f = CityBuilder.Footprints[bi];
                var c = new Vector2(f.x, f.y);
                foreach (var dir in new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down })
                {
                    float half = Mathf.Abs(dir.x) > 0 ? f.z / 2 : f.w / 2;
                    var pl = GridPlace(c + dir * half, dir, null, .7f);
                    if (pl == null) continue;
                    float d = (new Vector2(pl.stop.px, pl.stop.pz) - pl.front).magnitude;
                    if (d < bestD) { bestD = d; best = pl; best.name = best.stop.name = GridStreet(pl.stop) + " No: " + (1 + bi % 47); }
                }
            }
            doorCache[bi] = best;
            return best;
        }

        static string GridStreet(Mission.Stop s)
        {
            // the grid city has no street names: number the streets like a new neighbourhood ("3. Sokak")
            int ix = Mathf.RoundToInt((s.px - City.RoadC(0)) / (City.B + City.RD)), iz = Mathf.RoundToInt((s.pz - City.RoadC(0)) / (City.B + City.RD));
            bool alongX = Mathf.Abs(s.fx) < Mathf.Abs(s.fz);   // kerb faces ±z: the street runs along x
            return alongX ? (iz + 1) + ". Cadde" : (ix + 1) + ". Sokak";
        }

        // ---------- orders ----------
        float R() => (float)rnd.NextDouble();

        /// <summary>A new order: a shop 120–450 m away, a door 200–650 m beyond it; pay and time from the route.</summary>
        public Order Offer()
        {
            if (Shops.Count == 0 || buildingCentres.Count == 0) return null;
            var me = new Vector2(bus.X, bus.Z);
            Place shop = null;
            var cand = new List<Place>();
            for (int pass = 0; pass < 3 && shop == null; pass++)
            {
                cand.Clear();
                float lo = pass == 2 ? 40f : ShopMin, hi = pass == 0 ? ShopMax : pass == 1 ? ShopMax * 2 : 1e9f;
                foreach (var p in Shops)
                {
                    float d = (p.front - me).magnitude;
                    if (d >= lo && d <= hi && (pass > 0 || !recentShops.Contains(p))) cand.Add(p);
                }
                if (cand.Count > 0) shop = cand[(int)(R() * cand.Count) % cand.Count];
            }
            if (shop == null) return null;
            Place dest = null; int destBi = -1;
            var idx = new List<int>();
            for (int pass = 0; pass < 3 && dest == null; pass++)
            {
                idx.Clear();
                float lo = pass == 2 ? 60f : DoorMin, hi = pass == 0 ? DoorMax : pass == 1 ? DoorMax * 1.6f : 1e9f;
                for (int i = 0; i < buildingCentres.Count; i++)
                {
                    float d = (buildingCentres[i] - shop.front).magnitude;
                    if (d >= lo && d <= hi && !recentDoors.Contains(i)) idx.Add(i);
                }
                for (int tries = 0; tries < 40 && idx.Count > 0 && dest == null; tries++)
                {
                    int k = (int)(R() * idx.Count) % idx.Count;
                    var pl = Door(idx[k]);
                    if (pl != null && (TestDoorFilter == null || TestDoorFilter(pl))) { dest = pl; destBi = idx[k]; }
                    else idx.RemoveAt(k);
                }
            }
            if (dest == null) return null;
            recentShops.Add(shop); if (recentShops.Count > 6) recentShops.RemoveAt(0);
            recentDoors.Add(destBi); if (recentDoors.Count > 12) recentDoors.RemoveAt(0);
            float leg1 = RouteLength(me, new Vector2(bus.Fwd.x, bus.Fwd.z), shop.stop);
            var sp = new Vector2(shop.stop.px, shop.stop.pz); var dp = new Vector2(dest.stop.px, dest.stop.pz);
            float leg2 = RouteLength(sp, (dp - sp).normalized, dest.stop);
            float route = leg1 + leg2;
            var o = new Order
            {
                no = ++serial, shop = shop, dest = dest, route = route,
                pay = Mathf.Max(30, Mathf.RoundToInt((PayBase + route * PayPerM) / 5f) * 5),
                limit = Mathf.Ceil((route / LimitSpeed + LimitExtra) / 5f) * 5f,
            };
            Orders.Add(o); Offered++;
            Hud.Toast($"Yeni sipariş #{o.no}: {shop.name} → {dest.name} · {o.pay} TL · {Clock(o.limit)}");
            Chime();
            Debug.Log($"[SariDolmus] courier order #{o.no}: {shop.name} ({shop.stop.px:F0}, {shop.stop.pz:F0}) → {dest.name} ({dest.stop.px:F0}, {dest.stop.pz:F0}) route {leg1:F0}+{leg2:F0} m, {o.pay} TL, {o.limit:F0} s");
            Refocus(true);
            return o;
        }

        float RouteLength(Vector2 from, Vector2 fwd, Mission.Stop to)
        {
            var dst = new Vector2(to.px, to.pz);
            var net = RoadNet.Current;
            if (net != null && net.Route(from, fwd, dst, routeTmp, out float len))
                return len + (routeTmp.Count > 0 ? (routeTmp[0] - from).magnitude : 0) + (routeTmp.Count > 0 ? (routeTmp[routeTmp.Count - 1] - dst).magnitude : 0);
            return (dst - from).magnitude * 1.35f;   // grid city: no road graph
        }

        public static string Clock(float s)
        {
            s = Mathf.Max(0, s);
            int m = (int)(s / 60), ss = (int)s % 60;
            return m + ":" + (ss < 10 ? "0" : "") + ss;
        }

        /// <summary>Point the ring / arrow / GPS at the focused order's next step (the nearest one unless the player
        /// picked another with Tab).</summary>
        void Refocus(bool force)
        {
            if (Orders.Count == 0) { Focus = null; manualFocus = false; mission.SetTarget(null, true); return; }
            if (!Orders.Contains(Focus)) { Focus = null; manualFocus = false; }
            if (Focus == null || (!manualFocus && force))
            {
                var me = new Vector2(bus.X, bus.Z); float bd = float.MaxValue; Order best = null;
                foreach (var o in Orders)
                {
                    var s = o.picked ? o.dest.stop : o.shop.stop;
                    float d = (new Vector2(s.px, s.pz) - me).sqrMagnitude * (o.Late ? .6f : 1f);   // late ones a little first
                    if (d < bd) { bd = d; best = o; }
                }
                Focus = best;
            }
            var st = Focus.picked ? Focus.dest.stop : Focus.shop.stop;
            if (mission.Target != st || mission.Pickup != !Focus.picked) mission.SetTarget(st, !Focus.picked);
        }

        /// <summary>Tab: the next order becomes the target (kept until its step is done).</summary>
        public void NextFocus()
        {
            if (Orders.Count == 0) return;
            int i = Orders.IndexOf(Focus);
            Focus = Orders[(i + 1) % Orders.Count]; manualFocus = true;
            Refocus(false);
            Hud.Toast($"Hedef: #{Focus.no} {(Focus.picked ? Focus.dest.name + " (teslim)" : Focus.shop.name + " (paketi al)")}", urgent: true);
        }

        void OnCrash(float rel)
        {
            bool any = false;
            foreach (var o in Orders) if (o.picked && !o.damaged) { o.damaged = true; any = true; }
            if (any) Hud.Toast($"Paket hasar gördü! Teslimde %{Mathf.RoundToInt(DamageCut * 100)} kesinti.", urgent: true);
        }

        public void Tick(float dt, bool running)
        {
            TickFx(dt);
            UpdatePins();
            if (!running) return;
            if (Inp.NextTargetDown) NextFocus();
            foreach (var o in Orders) o.age += dt;
            // new orders now and then while there is room (the first right after the start)
            nextOffer -= dt;
            if (nextOffer <= 0)
            {
                nextOffer = Orders.Count == 0 ? 8f : OfferMin + R() * (OfferMax - OfferMin);
                if (Orders.Count < MaxOrders) Offer();
                if (Orders.Count == 1 && Offered == 1) nextOffer = 8f;   // a second one soon: two parcels to plan with
            }
            // cancelled: far past the time
            for (int i = Orders.Count - 1; i >= 0; i--)
            {
                var o = Orders[i];
                if (o.age <= o.limit * 2f) continue;
                Orders.RemoveAt(i); Cancelled++;
                mission.Money -= CancelFine;
                Hud.Toast($"Müşteri #{o.no} siparişi iptal etti (çok geç kaldın): −{CancelFine} TL", urgent: true);
                Release(o.shop); Release(o.dest);
                Refocus(true);
            }
            refocusT -= dt;
            if (refocusT <= 0) { refocusT = 1f; Refocus(true); }

            // stopping at a shop collects every parcel waiting there; at a door delivers its parcel
            var me = new Vector2(bus.X, bus.Z);
            bool still = Mathf.Abs(bus.V) < StopSpeed;
            Order pick = null, drop = null;
            foreach (var o in Orders)
            {
                var pl = o.picked ? o.dest : o.shop;
                bool near = (new Vector2(pl.stop.px, pl.stop.pz) - me).magnitude < StopRadius || (pl.front - me).magnitude < DoorRadius;
                if (!near) continue;
                if (o.picked) drop ??= o; else pick ??= o;
            }
            if (still && (pick != null || drop != null)) holdT += dt; else holdT = 0;
            if (holdT < .4f) return;
            holdT = 0;
            if (drop != null) Deliver(drop);
            else if (pick != null) Collect(pick.shop);
            Refocus(true);
        }

        void Collect(Place shop)
        {
            int n = 0; string to = null;
            foreach (var o in Orders)
                if (!o.picked && o.shop == shop) { o.picked = true; n++; PickedUp++; to = o.dest.name; Fly(PersonAt(shop), shop, true); }
            string said = Say(PersonAt(shop), null, ShopkeeperLine);
            Hud.Toast(n > 1 ? $"{shop.name}: {n} paket alındı · Esnaf: \"{said}\"" : $"{shop.name}: paket alındı · Esnaf: \"{said}\" · teslim: {to}");
            Debug.Log($"[SariDolmus] courier picked up {n} at {shop.name}; carrying {Carried}");
            Wave(shop);
        }

        void Deliver(Order o)
        {
            int pay = o.pay;
            if (o.Late) pay = Mathf.RoundToInt(pay * (1 - LateCut));
            if (o.damaged) pay = Mathf.RoundToInt(pay * (1 - DamageCut));
            float frac = o.Left / o.limit;
            int tip = frac >= TipFrom ? Mathf.Max(5, Mathf.RoundToInt(o.pay * (.10f + .25f * (frac - TipFrom) / (1 - TipFrom)) / 5f) * 5) : 0;
            if (o.damaged) tip = 0;
            mission.Earn(pay + tip);
            Orders.Remove(o); Delivered++; Earned += pay + tip; LastPay = pay; LastTip = tip;
            Fly(PersonAt(o.dest), o.dest, false);
            Wave(o.dest);
            string how = o.Late ? " (geç: yarı ücret)" : o.damaged ? " (hasarlı paket: kesinti)" : tip > 0 ? $" + {tip} TL bahşiş" : "";
            // the customer's words: a recorded line (male voice) only where its text fits; otherwise text only
            var who = PersonAt(o.dest);
            string said = o.Late ? Say(who, LateVoice, LateText)
                        : o.damaged ? Say(who, null, DamagedText)
                        : Say(who, ThanksVoice[Delivered % ThanksVoice.Length], ThanksText);
            Hud.Toast($"#{o.no} teslim edildi: +{pay} TL{how} · Müşteri: \"{said}\"");
            Debug.Log($"[SariDolmus] courier delivered #{o.no} to {o.dest.name}: pay {pay} TL tip {tip} TL (late={o.Late} damaged={o.damaged}, {o.age:F0}/{o.limit:F0} s); money {mission.Money}");
            Release(o.shop);
        }

        // ---------- what people say ----------
        // The voice lines are generated on Windows (tools/make-voices.ps1, "Tolga", one male voice) and the courier has
        // none of its own yet. Only existing recordings whose words fit the moment are played, and the subtitle quotes
        // exactly those words; everything else (the shopkeeper, women, a damaged parcel) is text only. Until 2026-12-07
        // a delivery played "para" ("Şu parayı öne uzatır mısınız?", a dolmuş passenger) under a different subtitle.
        static readonly (string clip, string text)[] ThanksVoice = { ("kolay_3", "Teşekkürler, kolay gelsin."), ("kolay_2", "Sağ ol abi, iyi çalışmalar.") };
        static readonly (string clip, string text) LateVoice = ("gec_2", "Hele şükür, geldin sonunda.");
        const string ThanksText = "Teşekkürler, eline sağlık.", LateText = "Nerede kaldın, yemek soğudu!", DamagedText = "Bu paket ezilmiş ama…", ShopkeeperLine = "Sipariş hazır, kolay gelsin.";

        /// <summary>The words to show: the voiced line when `p` is a man and the clip plays, else `text` as text only.</summary>
        string Say(Person p, (string clip, string text)? voiced, string text)
        {
            if (voiced.HasValue && p != null && !p.Female && Voice.PlayExact(voiced.Value.clip, p.transform.position + Vector3.up * 1.6f))
            {
                Debug.Log($"[SariDolmus] courier line: voice {voiced.Value.clip} \"{voiced.Value.text}\"");
                return voiced.Value.text;
            }
            Debug.Log($"[SariDolmus] courier line: text only \"{text}\"");
            return text;
        }

        AudioSource chime;
        /// <summary>New order: a short two-note phone chime (no voice).</summary>
        void Chime()
        {
            if (chime == null)
            {
                chime = gameObject.AddComponent<AudioSource>();
                chime.playOnAwake = false; chime.spatialBlend = 0; chime.volume = .35f;
                const int rate = 44100; int n = (int)(rate * .42f); var d = new float[n];
                for (int i = 0; i < n; i++)
                {
                    float t = (float)i / rate, lt = t < .14f ? t : t - .14f, f = t < .14f ? 1318.5f : 1760f;
                    d[i] = Mathf.Sin(2 * Mathf.PI * f * t) * Mathf.Clamp01(lt / .005f) * Mathf.Exp(-lt * 9f) * .5f;
                }
                chime.clip = AudioClip.Create("OrderChime", n, 1, rate, false); chime.clip.SetData(d, 0);
            }
            chime.Play();
        }

        // ---------- people and parcels ----------
        readonly Dictionary<Place, (Person p, float until)> people = new Dictionary<Place, (Person, float)>();
        readonly List<(Transform t, Vector3 a, Vector3 b, float k, bool toBox)> flying = new List<(Transform, Vector3, Vector3, float, bool)>();
        Mesh parcelMesh; Material parcelMat, tapeMat;

        /// <summary>The shopkeeper / customer at a place (created when the scooter is near).</summary>
        Person PersonAt(Place pl) => people.TryGetValue(pl, out var e) ? e.p : null;

        void Release(Place pl) { if (people.TryGetValue(pl, out var e)) people[pl] = (e.p, Time.time + 3f); }
        void Wave(Place pl) { if (people.TryGetValue(pl, out var e)) people[pl] = (e.p, Time.time + 3.5f); }

        Vector3 BoxPoint => bus.transform.TransformPoint(new Vector3(0, 1.1f, -.86f));

        void Fly(Person from, Place pl, bool toBox)
        {
            var hand = new Vector3(pl.front.x, 1.0f, pl.front.y);
            if (from != null) hand = from.transform.position + from.transform.forward * .35f + Vector3.up * 1.0f;
            var go = new GameObject("Paket");
            go.transform.SetParent(transform, false);
            parcelMesh ??= Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            parcelMat ??= MatLib.Flat(MatLib.Hex(0xb88a52), .15f);
            tapeMat ??= MatLib.Flat(MatLib.Hex(0xd9cfa8), .4f);
            var a = SimpleCar.Part(go, PrimitiveType.Cube, Vector3.zero, new Vector3(.32f, .22f, .26f), parcelMat);
            var b = SimpleCar.Part(go, PrimitiveType.Cube, new Vector3(0, .112f, 0), new Vector3(.06f, .004f, .265f), tapeMat);
            a.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            b.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            flying.Add((go.transform, toBox ? hand : BoxPoint, toBox ? BoxPoint : hand, 0f, toBox));
        }

        void TickFx(float dt)
        {
            float now = Time.time;
            // parcels in the air: a short arc (0.6 s)
            for (int i = flying.Count - 1; i >= 0; i--)
            {
                var f = flying[i];
                f.k += dt / .6f;
                var b = f.toBox ? BoxPoint : f.b;
                var p = Vector3.Lerp(f.a, b, f.k) + Vector3.up * Mathf.Sin(Mathf.Clamp01(f.k) * Mathf.PI) * .8f;
                if (f.t != null) f.t.SetPositionAndRotation(p, Quaternion.Euler(0, f.k * 300f, f.k * 40f));
                if (f.k >= 1f) { if (f.t != null) Destroy(f.t.gameObject); flying.RemoveAt(i); }
                else flying[i] = f;
            }
            // shopkeepers / customers: appear when the scooter comes within 70 m of an open step, stand by the door,
            // wave when it is close; leave a few seconds after the handover
            var me = new Vector2(bus.X, bus.Z);
            foreach (var o in Orders)
            {
                var pl = o.picked ? o.dest : o.shop;
                if ((pl.front - me).sqrMagnitude > 70f * 70f || people.ContainsKey(pl)) continue;
                var p = Person.Create(transform);
                p.transform.SetPositionAndRotation(new Vector3(pl.front.x, .02f, pl.front.y), Quaternion.LookRotation(new Vector3(pl.n.x, 0, pl.n.y)));
                people[pl] = (p, -1f);
            }
            toDrop.Clear();
            foreach (var kv in people)
            {
                var (p, until) = kv.Value;
                if (p == null) { toDrop.Add(kv.Key); continue; }
                bool far = (kv.Key.front - me).sqrMagnitude > 120f * 120f;
                if ((until > 0 && now > until) || (until < 0 && far && !Wanted(kv.Key))) { Destroy(p.gameObject); toDrop.Add(kv.Key); continue; }
                p.StandStill();
                var pos = p.transform.position; pos.y = .02f; p.transform.position = pos;
                if (until > 0 || (kv.Key.front - me).sqrMagnitude < 30f * 30f) p.RaiseArm(now);   // waves the courier in / goodbye
            }
            foreach (var k in toDrop) people.Remove(k);
        }
        readonly List<Place> toDrop = new List<Place>();

        bool Wanted(Place pl) { foreach (var o in Orders) if ((o.picked ? o.dest : o.shop) == pl) return true; return false; }

        // ---------- map pins (map camera only, MapRoute.Layer) ----------
        const int PinCount = MaxOrders * 2;
        readonly Transform[] pins = new Transform[PinCount];
        readonly MeshRenderer[] pinR = new MeshRenderer[PinCount];
        readonly TextMesh[] pinText = new TextMesh[PinCount];
        Material pinShop, pinDest, pinDestWait, pinRim;

        void BuildPins()
        {
            pinShop = MatLib.Emissive(MatLib.Hex(0x1fa64f), MatLib.Hex(0x1fa64f), .3f);
            pinDest = MatLib.Emissive(MatLib.Hex(0xf07010), MatLib.Hex(0xf07010), .3f);
            pinDestWait = MatLib.Emissive(MatLib.Hex(0x8a5a35), MatLib.Hex(0x8a5a35), .15f);
            pinRim = MatLib.Emissive(Color.white, Color.white, .3f);
            var disc = Disc(20);
            for (int i = 0; i < PinCount; i++)
            {
                var go = new GameObject("CourierPin" + i) { layer = MapRoute.Layer };
                go.transform.SetParent(transform, false);
                var rim = new GameObject("Rim") { layer = MapRoute.Layer };
                rim.transform.SetParent(go.transform, false); rim.transform.localPosition = new Vector3(0, -.1f, 0); rim.transform.localScale = new Vector3(1.25f, 1, 1.25f);
                rim.AddComponent<MeshFilter>().sharedMesh = disc; var rr = rim.AddComponent<MeshRenderer>(); rr.sharedMaterial = pinRim; Quiet(rr);
                go.AddComponent<MeshFilter>().sharedMesh = disc; pinR[i] = go.AddComponent<MeshRenderer>(); Quiet(pinR[i]);
                var lab = new GameObject("No") { layer = MapRoute.Layer };
                lab.transform.SetParent(go.transform, false); lab.transform.localPosition = new Vector3(0, .3f, 0);
                lab.transform.localRotation = Quaternion.Euler(90, 0, 0);
                pinText[i] = StreetFurniture.Label(lab.transform, "1", Vector3.zero, .1f, Color.white);
                pinText[i].gameObject.layer = MapRoute.Layer; pinText[i].fontStyle = FontStyle.Bold;
                pins[i] = go.transform; go.SetActive(false);
            }
            var cam = Camera.main;
            if (cam != null) cam.cullingMask &= ~(1 << MapRoute.Layer);
        }

        static void Quiet(MeshRenderer r)
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }

        static Mesh Disc(int seg)
        {
            var m = new Mesh { name = "CourierPin" };
            var v = new Vector3[seg + 1]; var ix = new int[seg * 3];
            for (int i = 0; i < seg; i++)
            {
                float a = i * Mathf.PI * 2 / seg;
                v[i + 1] = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                ix[3 * i] = 0; ix[3 * i + 1] = 1 + (i + 1) % seg; ix[3 * i + 2] = 1 + i;
            }
            m.vertices = v; m.triangles = ix; m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        readonly int[] pinNo = new int[PinCount];

        void UpdatePins()
        {
            if (pins[0] == null) return;
            float r = Mathf.Max(4.5f, Hud.MapOrtho * .055f);
            for (int i = 0; i < PinCount; i++)
            {
                int k = i / 2; bool shopPin = (i & 1) == 0;
                bool on = k < Orders.Count && !(shopPin && Orders[k].picked);
                if (pins[i].gameObject.activeSelf != on) pins[i].gameObject.SetActive(on);
                if (!on) continue;
                var o = Orders[k]; var pl = shopPin ? o.shop : o.dest;
                pins[i].localPosition = new Vector3(pl.front.x, 119.5f + (o == Focus ? .4f : 0), pl.front.y);
                float sc = r * (o == Focus ? 1.2f : 1f);
                pins[i].localScale = new Vector3(sc, 1, sc);
                // heading-up minimap: keep the number upright on screen
                pins[i].localRotation = Quaternion.Euler(0, Hud.MapUpDeg, 0);
                pinR[i].sharedMaterial = shopPin ? pinShop : o.picked ? pinDest : pinDestWait;
                if (pinNo[i] != o.no) { pinNo[i] = o.no; pinText[i].text = o.no.ToString(); }
            }
        }

        // ---------- tests ----------
        /// <summary>Tests: an order now (ignores the offer clock).</summary>
        public Order TestOffer() { nextOffer = 999f; return Offer(); }
        /// <summary>Tests: only doors this accepts become delivery addresses (e.g. one behind a front-garden wall).</summary>
        public static System.Func<Place, bool> TestDoorFilter;
        /// <summary>Tests: stop new offers (keep the list as it is).</summary>
        public void TestHoldOffers(bool hold) { nextOffer = hold ? 1e6f : 5f; }
    }
}
