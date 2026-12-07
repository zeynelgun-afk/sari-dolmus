using System.Collections;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// AutoShot for the kurye mode (-sdMode Kurye, 2026-12-07): start screen with the mode chip, the scooter's
    /// physics (0–50 / 0–60 km/h, top speed, 60→0, turning radius, lean), pictures (chase, helmet camera, lean, model
    /// close-ups, night, order list, big map with the order pins) and an end-to-end delivery: an order comes in, the
    /// scooter rides to the shop's kerb and stops (parcel collected), then to the door (delivered) — the money must
    /// grow by exactly the logged pay + tip. Also a crash (parcel damaged), a late delivery (half pay) and the
    /// pedestrian-hit game over. "[AutoShot] courier …" lines.
    /// </summary>
    public partial class AutoShot
    {
        IEnumerator CourierRun(Game game)
        {
            var hud = FindAnyObjectByType<Hud>();
            var bus = game.bus; var rig = game.rig; var cr = game.courier; var m = game.mission;
            var played = new System.Collections.Generic.List<string>();
            Voice.Played = c => { played.Add(c); Log($"courier voice played: {c} (subtitle now: \"{Hud.ToastShown}\")"); };
            Log($"courier: mode={GameSettings.Mode} courier={(cr != null)} vehicle={bus.Spec.Name} bike={bus.Spec.Bike} mass={bus.Mass:F0} kg " +
                $"model handlebar={(bus.model.handlebar != null)} rider={(bus.model.rider != null)} eye={(bus.model.eyeDriver != null)} wheels={bus.model.wheels.Count} (expect True True True 2)");
            if (cr == null) yield break;
            Log($"courier places: shops={cr.Shops.Count} stops (shelters)={m.Stops.Count} passengers waiting target={(m.Target == null ? "none" : m.Target.name)} (expect none)");
            // start screen: the mode chip, then the how-to page in kurye wording
            yield return RealWait(1.5f);
            yield return ScreenWithHud("k00_menu_start_kurye");
            hud.TestPage(2); yield return RealWait(.3f);
            yield return ScreenWithHud("k00h_howto_kurye");
            hud.TestPage(0);
            game.BeginIgnition();
            float tw = Time.realtimeSinceStartup;
            while (!game.Started && Time.realtimeSinceStartup - tw < 5f) yield return null;
            Log($"courier ignition: started={game.Started} engine={game.audioFx.EngineRunning} crank {game.audioFx.CrankSeconds:F2} s");
            yield return RealWait(2.2f);
            yield return ScreenWithHud("k00l_drive_start_kurye");
            game.PedestrianHitEnabled = false;

            yield return BikePhysics(game);

            // pictures at the start street
            var start = PickStraight(out var startH);
            bus.Teleport(start.x, start.y, startH); yield return Wait(1f);
            rig.mode = CameraRig.Chase; rig.SetOrbit(0, .45f, 1f); yield return Wait(1.2f);
            yield return Shot(game, "k01_chase");
            rig.mode = CameraRig.Interior; rig.SetOrbit(0, .58f, 1); yield return Wait(.6f);
            Log($"courier helmet camera: rider hidden={(bus.model.rider != null && !bus.model.rider.gameObject.activeSelf)} fov={rig.GetComponent<Camera>().fieldOfView:F0}");
            yield return Shot(game, "k02_helmet");
            yield return ScreenWithHud("k02b_helmet_hud");
            rig.mode = CameraRig.Top; rig.SetOrbit(0, .58f, 2f); yield return Wait(1f);
            yield return Shot(game, "k04_top");
            // model close-ups (standing still)
            Inp.Auto = default; Inp.Auto.brake = true; yield return Wait(.5f);
            rig.mode = CameraRig.Chase;
            rig.SetOrbit(-2.3f, .22f, .5f); yield return Wait(1.4f);
            yield return Shot(game, "k10_model_front_right");
            rig.SetOrbit(2.5f, .28f, .5f); yield return Wait(1.4f);
            yield return Shot(game, "k10b_model_rear_left");
            rig.SetOrbit(-1.57f, .12f, .45f); yield return Wait(1.4f);
            yield return Shot(game, "k10c_model_side");
            Inp.Auto = default;

            // lean: a steady turn at speed, seen from behind
            bus.Teleport(start.x, start.y, startH); yield return Wait(.5f);
            rig.mode = CameraRig.Chase; rig.SetOrbit(0, .3f, .9f);
            Inp.Auto = default; Inp.Auto.up = true; yield return Wait(3f);
            Inp.Auto.right = true;
            float tl = Time.realtimeSinceStartup, maxLean = 0;
            while (Time.realtimeSinceStartup - tl < 2.5f) { maxLean = Mathf.Max(maxLean, bus.Lean * Mathf.Rad2Deg); if (bus.Lean * Mathf.Rad2Deg > 22f) break; yield return null; }
            Log($"courier lean: {bus.Lean * Mathf.Rad2Deg:F0}° (max {maxLean:F0}°) at {bus.V * 3.6f:F0} km/h, yaw rate {bus.YawRate * Mathf.Rad2Deg:F0}°/s, radius {Mathf.Abs(bus.V / Mathf.Max(.01f, bus.YawRate)):F1} m (expect lean > 15° to the right)");
            yield return Shot(game, "k03_lean_turn");
            rig.mode = CameraRig.Interior; yield return null; yield return null;
            yield return Shot(game, "k03b_lean_helmet");
            rig.mode = CameraRig.Chase;
            Inp.Auto = default; Inp.Auto.brake = true; yield return Wait(2f); Inp.Auto = default;

            yield return CourierE2E(game);

            // three orders: the list and the map
            cr.TestHoldOffers(true);
            while (cr.Orders.Count < Courier.MaxOrders) if (cr.TestOffer() == null) break;
            yield return Wait(.6f);
            Log($"courier orders: {cr.Orders.Count} (expect {Courier.MaxOrders}); " + string.Join("; ", cr.Orders.ConvertAll(o => $"#{o.no} {o.shop.name} → {o.dest.name} {o.pay} TL {o.limit:F0} s route {o.route:F0} m")));
            rig.mode = CameraRig.Chase; rig.SetOrbit(0, .45f, 1f); yield return Wait(.8f);
            yield return ScreenWithHud("k07_hud_orders");
            if (hud != null)
            {
                game.MapOpen = true; yield return RealWait(.5f);
                yield return ScreenWithHud("k08_bigmap_orders");
                SaveRT(hud.MapTexture(true), "k08b_bigmap_rt");
                game.MapOpen = false; yield return RealWait(.3f);
                SaveRT(hud.MapTexture(false), "k08c_minimap_rt");
            }

            // night ride
            var atm = game.atmosphere;
            atm.SetTime(Atmosphere.TimeOfDay.Night, true);
            bus.Teleport(start.x, start.y, startH); yield return Wait(.3f);
            Inp.Auto = default; Inp.Auto.up = true; yield return Wait(1.5f); Inp.Auto = default;
            rig.mode = CameraRig.Chase; rig.SetOrbit(.35f, .32f, 1f); yield return Wait(1.2f);
            Log($"courier night: lamps on={atm.LampsOn}");
            yield return Shot(game, "k09_night");
            rig.mode = CameraRig.Interior; yield return Wait(.4f);
            yield return Shot(game, "k09b_night_helmet");
            atm.SetTime(Atmosphere.TimeOfDay.Day, true);
            rig.mode = CameraRig.Chase;

            // frame time while riding (sanity; the paired street-view numbers come from -sdPerf)
            bus.Teleport(start.x, start.y, startH); yield return Wait(.3f);
            int vs = QualitySettings.vSyncCount, tfr = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            Inp.Auto = default; Inp.Auto.up = true;
            yield return MeasureFrames($"courier perf riding ({QualityMenu.Name}, {Screen.width}x{Screen.height})");
            QualitySettings.vSyncCount = vs; Application.targetFrameRate = tfr;
            Inp.Auto = default; Inp.Auto.brake = true; yield return Wait(2f); Inp.Auto = default;

            {   // dolmuş passengers' lines must never play in kurye mode (2026-12-07: a delivery played "para")
                string[] dolmusOnly = { "inecek", "para", "selam", "selamadana", "hey", "yavas", "hiz", "durmadi", "rahat", "gec_1", "kolay_1" };
                int bad = played.FindAll(c => System.Array.Exists(dolmusOnly, k => c == k || c.StartsWith(k + "_") && (k != "selam" || !c.StartsWith("selamadana")))).Count;
                Log($"courier voices: {played.Count} played [{string.Join(", ", played)}], dolmuş-only lines {bad} (expect 0) {(bad == 0 ? "PASS" : "FAIL")}");
            }
            Log($"courier totals: offered={cr.Offered} picked up={cr.PickedUp} delivered={cr.Delivered} earned={cr.Earned} TL cancelled={cr.Cancelled} red-light fines={cr.Fines} money={m.Money}");
            yield return MeasureGc("courier gc at rest");

            // a pedestrian in the scooter's way: game over as with the dolmuş
            bus.Teleport(start.x, start.y, startH); yield return Wait(.5f);
            var victim = Person.Create(game.transform);
            victim.transform.position = new Vector3(bus.X + Mathf.Sin(startH) * 14f, .02f, bus.Z + Mathf.Cos(startH) * 14f);
            game.PedestrianHitEnabled = true;
            Inp.Auto = default; Inp.Auto.up = true;
            float tp = Time.unscaledTime;
            while (!game.IsOver && Time.unscaledTime - tp < 8f) yield return null;
            Inp.Auto = default;
            Log($"courier pedestrian hit → game over: {game.IsOver} ({game.OverReason}) at {bus.V * 3.6f:F0} km/h");
            yield return RealWait(.6f);
            yield return ScreenWithHud("k11_game_over");
        }

        /// <summary>A long straight lane (the longest main road), facing along it, away from its ends.</summary>
        Vector2 PickStraight(out float heading)
        {
            var net = RoadNet.Current; heading = 0;
            if (net == null) return new Vector2(City.RoadC(2) + 2f, City.RoadC(1) - 40);
            RoadNet.Edge best = null; float bl = 0;
            foreach (var e in net.Edges)
            {
                if (e.oneway || e.pts.Length > 4 || !e.Major) continue;
                var mid = RoadNet.PointAt(e, e.len / 2, out _);
                if (!OsmCity.Current.Map.InPlay(mid, -60f)) continue;
                float straight = (e.pts[e.pts.Length - 1] - e.pts[0]).magnitude;
                if (straight > bl && straight > e.len * .97f) { bl = straight; best = e; }
            }
            if (best == null) best = net.Edges[0];
            var p = RoadNet.PointAt(best, Mathf.Min(40f, best.len * .2f), out var t);
            var lane = p + RoadNet.Right(t) * best.DriveLane;
            heading = Mathf.Atan2(t.x, t.y);
            Log($"courier test street: '{best.name}' {best.len:F0} m, lane at ({lane.x:F0}, {lane.y:F0})");
            return lane;
        }

        /// <summary>Traffic out of the way of the measurement (hidden, colliders off) and back.</summary>
        static void HideTraffic(Vector2 near, float r, bool hide)
        {
            foreach (var c in Traffic.Cars)
                if (!hide) { if (!c.g.activeSelf) c.g.SetActive(true); }
                else if ((new Vector2(c.x, c.z) - near).magnitude < r) c.g.SetActive(false);
        }

        /// <summary>0–50 / 0–60 km/h, top speed in 15 s, 60→0, full-lock radius at walking pace.</summary>
        IEnumerator BikePhysics(Game game)
        {
            var bus = game.bus; var rig = game.rig;
            var p = PickStraight(out float h);
            HideTraffic(p, 700f, true);
            bus.Teleport(p.x, p.y, h); yield return Wait(.8f);
            rig.mode = CameraRig.Chase; rig.SetOrbit(0, .45f, 1f);
            Inp.Auto = default; Inp.Auto.up = true;
            float t0 = Time.time, t50 = -1, t60 = -1, vmax = 0; var p0 = new Vector2(bus.X, bus.Z);
            while (Time.time - t0 < 15f)
            {
                float kmh = bus.V * 3.6f; vmax = Mathf.Max(vmax, kmh);
                if (t50 < 0 && kmh >= 50) t50 = Time.time - t0;
                if (t60 < 0 && kmh >= 60) t60 = Time.time - t0;
                if (t60 > 0 && Time.time - t0 > t60 + 1.5f && (new Vector2(bus.X, bus.Z) - p0).magnitude > 250f) break;
                yield return null;
            }
            Log($"courier physics: 0–50 km/h {t50:F1} s, 0–60 km/h {t60:F1} s, top seen {vmax:F0} km/h in {Time.time - t0:F1} s, rpm {bus.Rpm:F0} (dolmuş J10 0–60 ≈ 10 s)");
            // 60 → 0
            bus.Teleport(p.x, p.y, h); yield return Wait(.3f);
            Inp.Auto = default; Inp.Auto.up = true;
            float tt = Time.time;
            while (bus.V * 3.6f < 60f && Time.time - tt < 10f) yield return null;
            Inp.Auto = default; Inp.Auto.down = true;   // the brake lever (S); Space would be both brakes too
            var b0 = new Vector2(bus.X, bus.Z); float v0 = bus.V * 3.6f; tt = Time.time;
            while (bus.V > .3f && Time.time - tt < 6f) yield return null;
            Log($"courier brake: {v0:F0}→0 km/h in {(new Vector2(bus.X, bus.Z) - b0).magnitude:F1} m, {Time.time - tt:F1} s");
            Inp.Auto = default; yield return Wait(.3f);
            // full lock at walking pace (~8 km/h): radius from speed / yaw rate
            bus.Teleport(p.x, p.y, h); yield return Wait(.3f);
            Inp.Auto = default; Inp.Auto.up = true; tt = Time.time;
            while (bus.V * 3.6f < 9f && Time.time - tt < 3f) yield return null;
            Inp.Auto.left = true;
            float tk = Time.time;
            float h0 = bus.H, dist = 0; var last = new Vector2(bus.X, bus.Z); float tr = 0;
            while (Time.time - tk < 2.2f)
            {
                Inp.Auto.up = bus.V < 2.2f;   // no brake: braking uses the grip the turn needs
                var now = new Vector2(bus.X, bus.Z);
                if (Time.time - tk > .7f) { dist += (now - last).magnitude; tr += Mathf.Abs(Mathf.DeltaAngle(h0 * Mathf.Rad2Deg, bus.H * Mathf.Rad2Deg)) * Mathf.Deg2Rad; }
                else tr = 0;
                h0 = bus.H; last = now;
                yield return null;
            }
            Log($"courier full lock (path): {dist:F1} m driven while turning {tr * Mathf.Rad2Deg:F0}° → radius {dist / Mathf.Max(.01f, tr):F1} m; yaw rate now {bus.YawRate * Mathf.Rad2Deg:F0}°/s, speed {bus.V:F2} m/s, steer {bus.Steer * Mathf.Rad2Deg:F0}°");
            float r = Mathf.Abs(bus.V / Mathf.Max(.01f, Mathf.Abs(bus.YawRate)));
            Log($"courier full lock: steer {bus.Steer * Mathf.Rad2Deg:F0}° at {bus.V * 3.6f:F1} km/h → radius {r:F1} m (dolmuş J10 ≈ 8 m), lean {bus.Lean * Mathf.Rad2Deg:F0}°");
            Inp.Auto = default; Inp.Auto.brake = true; yield return Wait(1.5f); Inp.Auto = default;
            HideTraffic(p, 0, false);
        }

        /// <summary>
        /// End to end: take the first order, ride to its shop (teleport ~35 m back along the street, then the test's
        /// own steering, throttle and brake: the game decides when it was "stopped at the shop"), collect, ride to the
        /// door the same way, deliver; money must grow by the logged pay + tip. Then a crash and a late delivery.
        /// </summary>
        IEnumerator CourierE2E(Game game)
        {
            var bus = game.bus; var cr = game.courier; var m = game.mission; var rig = game.rig;
            cr.TestHoldOffers(true);
            float tw = Time.realtimeSinceStartup;
            while (cr.Orders.Count == 0 && Time.realtimeSinceStartup - tw < 3f) yield return null;
            if (cr.Orders.Count == 0) cr.TestOffer();
            var o = cr.Orders[0];
            int money0 = m.Money;
            Log($"courier e2e order #{o.no}: {o.shop.name} → {o.dest.name}, {o.pay} TL, limit {o.limit:F0} s, route {o.route:F0} m; target={(m.Target != null ? m.Target.name : "none")} pickup={m.Pickup}; HUD route={(game.mapRoute != null && game.mapRoute.HasRoute)} {(game.mapRoute != null ? game.mapRoute.Length : 0):F0} m");
            // focus this order (Tab-equivalent) so the GPS and the ring point at it
            for (int k = 0; k < 4 && cr.Focus != o; k++) cr.NextFocus();
            yield return RideTo(game, o.shop.stop, () => o.picked, "shop", "k05_pickup_shop");
            Log($"courier pickup: picked={o.picked} carried={cr.Carried} target now '{(m.Target != null ? m.Target.name : "none")}' pickup={m.Pickup} (expect True ≥1 … False)");
            yield return RideTo(game, o.dest.stop, () => !cr.Orders.Contains(o), "door", "k06_deliver_door");
            bool delivered = !cr.Orders.Contains(o);
            int gained = m.Money - money0;
            Log($"courier e2e: picked={o.picked} delivered={delivered} money {money0} → {m.Money} (+{gained} = pay {cr.LastPay} + tip {cr.LastTip}) " +
                $"{(delivered && gained > 0 && gained == cr.LastPay + cr.LastTip ? "PASS" : "FAIL")}");
            if (game.osmCity != null) Log($"courier e2e door: garden wall bays within 10 m of the door = {game.osmCity.GardenBaysNear(o.dest.front, 10f)}, nearest garden gate {game.osmCity.GardenGateDist(o.dest.front):F1} m (the kerb stop stays on the road)");
            yield return ScreenWithHud("k06b_deliver_hud");

            // the same with a door behind a front-garden wall (OsmExtras): the customer waits inside the garden, the
            // scooter stops at the kerb outside it
            if (game.osmCity != null && game.osmCity.WallBays > 0)
            {
                Courier.TestDoorFilter = pl => game.osmCity.GardenBaysNear(pl.front, 10f) >= 2;
                var g = cr.TestOffer();
                Courier.TestDoorFilter = null;
                if (g != null)
                {
                    for (int k = 0; k < 4 && cr.Focus != g; k++) cr.NextFocus();
                    int moneyG = m.Money;
                    Log($"courier e2e garden: order #{g.no} {g.shop.name} → {g.dest.name}; garden wall bays within 10 m of the door = {game.osmCity.GardenBaysNear(g.dest.front, 10f)}, nearest garden gate {game.osmCity.GardenGateDist(g.dest.front):F1} m");
                    yield return RideTo(game, g.shop.stop, () => g.picked, "shop (garden test)", null);
                    yield return RideTo(game, g.dest.stop, () => !cr.Orders.Contains(g), "door behind a garden wall", "k06c_deliver_garden_door");
                    bool okG = !cr.Orders.Contains(g); int gainG = m.Money - moneyG;
                    Log($"courier e2e garden: picked={g.picked} delivered={okG} money +{gainG} (pay {cr.LastPay} + tip {cr.LastTip}) {(okG && gainG > 0 ? "PASS" : "FAIL")}");
                }
                else Log("courier e2e garden: no order to a walled door FAIL");
            }

            // crash while carrying: the parcel is damaged (a quarter off at the door)
            var c = cr.TestOffer();
            if (c != null)
            {
                for (int k = 0; k < 4 && cr.Focus != c; k++) cr.NextFocus();
                yield return RideTo(game, c.shop.stop, () => c.picked, "shop (crash test)", null);
                // ride straight into the nearest building wall
                var wall = new Vector2(c.shop.front.x, c.shop.front.y) - c.shop.n * 1.5f;
                var from = wall + c.shop.n * 22f;
                bus.Teleport(from.x, from.y, Mathf.Atan2(-c.shop.n.x, -c.shop.n.y)); yield return Wait(.4f);
                Inp.Auto = default; Inp.Auto.up = true;
                float tc = Time.time;
                while (!c.damaged && Time.time - tc < 4f) yield return null;
                Inp.Auto = default; Inp.Auto.brake = true; yield return Wait(1f); Inp.Auto = default;
                Log($"courier crash: damaged={c.damaged} (expect True) speed at the wall ~{bus.V * 3.6f:F0} km/h now");
                // late as well: the clock is past the limit
                c.age = c.limit + 5f;
                int before = m.Money;
                yield return RideTo(game, c.dest.stop, () => !cr.Orders.Contains(c), "door (late + damaged)", null);
                Log($"courier late+damaged: pay {cr.LastPay} TL of {c.pay} (expect {Mathf.RoundToInt(Mathf.RoundToInt(c.pay * (1 - Courier.LateCut)) * (1 - Courier.DamageCut))}) tip {cr.LastTip} (expect 0) money +{m.Money - before}");
            }
        }

        /// <summary>Teleport ~35 m before a kerb spot (right-hand traffic, kerb on the right) and ride there: steer at it,
        /// throttle while far, brake (Space) within 6 m, until `done` or 25 s. Optionally a shot right at the handover.</summary>
        IEnumerator RideTo(Game game, Mission.Stop st, System.Func<bool> done, string what, string shot)
        {
            var bus = game.bus; var rig = game.rig;
            var tgt = new Vector2(st.px, st.pz);
            // run-up: 35 m back along the street in its kerb-side traffic lane (the parking strip is full of cars)
            Vector2 from, dirT;
            var net = RoadNet.Current;
            if (net != null)
            {
                var e = net.Nearest(tgt, out float s0, out float lat);
                int side = lat >= 0 ? 1 : -1;            // the kerb spot lies right of the travel direction
                var q = RoadNet.PointAt(e, Mathf.Clamp(s0 - side * 35f, 0, e.len), out var tq);
                dirT = side > 0 ? tq : -tq;
                from = q + RoadNet.Right(dirT) * e.DriveLane;
            }
            else { dirT = new Vector2(st.fz, -st.fx); from = tgt - dirT * 35f; }
            HideTraffic(tgt, 60f, true);
            bus.Teleport(from.x, from.y, Mathf.Atan2(dirT.x, dirT.y)); yield return Wait(.4f);
            rig.mode = CameraRig.Chase; rig.SetOrbit(0, .42f, 1f);
            float t0 = Time.time; bool shotTaken = false;
            float stuckT = 0; int rescues = 0;
            while (!done() && Time.time - t0 < 25f)
            {
                var d = tgt - new Vector2(bus.X, bus.Z); float dist = d.magnitude;
                stuckT = Mathf.Abs(bus.V) < .3f && dist > 6f ? stuckT + Time.deltaTime : 0;
                if (stuckT > 1.5f && rescues < 2)
                {   // blocked (a parked car, a pole): start again 12 m before the spot, in the lane
                    rescues++; stuckT = 0;
                    var re = tgt - dirT * 12f + RoadNet.Right(dirT) * -1.2f;
                    bus.Teleport(re.x, re.y, Mathf.Atan2(dirT.x, dirT.y)); yield return Wait(.3f);
                    continue;
                }
                float ang = Mathf.DeltaAngle(bus.H * Mathf.Rad2Deg, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg);
                Inp.Auto = default;
                if (dist > 2.5f) { Inp.Auto.left = ang < -5f; Inp.Auto.right = ang > 5f; }
                Inp.Auto.up = dist > 6f && bus.V < (dist > 20 ? 9f : 4f);
                Inp.Auto.brake = dist <= 6f || bus.V > (dist > 20 ? 11f : 6f);
                if (dist < 9f && !shotTaken && shot != null) rig.SetOrbit(1.05f, .3f, 1.15f);   // swing round to the kerb side for the handover
                yield return null;
            }
            Inp.Auto = default;
            Log($"courier ride to {what}: done={done()} in {Time.time - t0:F1} s, restarts {rescues}, stopped {(new Vector2(bus.X, bus.Z) - tgt).magnitude:F1} m from the spot, speed {bus.V * 3.6f:F1} km/h");
            if (shot != null) { yield return null; yield return Shot(game, shot); }
            HideTraffic(tgt, 0, false);
        }

        /// <summary>
        /// -sdSignalShots: indicators seen from behind and from the front (left, right, hazard; day and night), the
        /// lamp boxes' positions against the model's lamp parts. For the dolmuşes and the scooter (-sdVehicle / -sdMode).
        /// </summary>
        IEnumerator SignalShots(Game game)
        {
            var bus = game.bus; var rig = game.rig; var sg = game.signals;
            game.PedestrianHitEnabled = false;
            var p = PickStraight(out float h);
            HideTraffic(p, 200f, true);
            bus.Teleport(p.x, p.y, h); yield return Wait(1f);
            string v = bus.Spec.Model.ToLowerInvariant();
            Log($"signals {v}: lamp boxes {sg.TestLampReport()}");
            foreach (var (night, tag) in new[] { (false, "day"), (true, "night") })
            {
                game.atmosphere.SetTime(night ? Atmosphere.TimeOfDay.Night : Atmosphere.TimeOfDay.Day, true);
                foreach (var (side, name) in new[] { (-1, "left"), (1, "right"), (0, "hazard") })
                {
                    if (side == 0) sg.ToggleHazard(); else sg.SetSide(side);
                    float t0 = Time.realtimeSinceStartup;
                    while (!sg.Lit && Time.realtimeSinceStartup - t0 < 2f) yield return null;
                    sg.Freeze = true;
                    Inp.Auto = default; Inp.Auto.brake = true;
                    rig.mode = CameraRig.Chase; rig.SetOrbit(0f, .18f, .55f); yield return Wait(1.2f);   // yaw 0 = behind
                    Log($"signals {v} {tag} {name}: left lit={sg.LeftLit} right lit={sg.RightLit} brake={bus.Braking}");
                    yield return Shot(game, $"sig_{v}_{tag}_rear_{name}");
                    if (!night) { rig.SetOrbit(Mathf.PI, .18f, .55f); yield return Wait(1.0f); yield return Shot(game, $"sig_{v}_{tag}_front_{name}"); }
                    sg.Freeze = false;
                    if (side == 0) sg.ToggleHazard(); else sg.SetSide(side);   // off again
                    yield return Wait(.3f);
                }
                if (game.mirrors != null && !night)
                {   // the left / right outside mirror while the indicator flashes (the side repeater is in view)
                    sg.SetSide(-1); float t1 = Time.realtimeSinceStartup; while (!sg.Lit && Time.realtimeSinceStartup - t1 < 2f) yield return null; sg.Freeze = true;
                    rig.mode = CameraRig.Interior; rig.SetOrbit(-.68f, .5f, 1); yield return Wait(.8f);
                    yield return Shot(game, $"sig_{v}_mirror_left");
                    sg.Freeze = false; sg.SetSide(-1); rig.mode = CameraRig.Chase;
                }
            }
            Inp.Auto = default;
            game.atmosphere.SetTime(Atmosphere.TimeOfDay.Day, true);
            HideTraffic(p, 0, false);
        }
    }
}
