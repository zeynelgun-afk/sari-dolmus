using System.Collections;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// AutoShot for the phone interface (-sdTouch -sdTouchShots &lt;dir&gt; [-sdMap Huzurevleri] [-sdMode Kurye]): every
    /// touch screen with the live HUD in three window shapes (16:9, 20:9 with a camera cut-out on the left, 4:3 tablet),
    /// then real driving with fingers placed from code through the same path as a touch screen (TouchControls.TestTouch):
    /// gas, steering, sliding between controls, looking around, pinch, and the menus by tapping. "touch:" lines.
    /// </summary>
    public partial class AutoShot
    {
        static readonly (int w, int h, string name, Vector4 insets)[] TouchScreens =
        {
            (1920, 1080, "16x9", Vector4.zero),
            (2400, 1080, "20x9", new Vector4(96, 0, 0, 0)),   // cut-out on the left, as phones report it in landscape
            (2048, 1536, "4x3", Vector4.zero),
        };

        IEnumerator TouchWindow(int i)
        {
            var (w, h, name, insets) = TouchScreens[i];
            TouchControls.TestInsets = insets;
            Screen.SetResolution(w, h, FullScreenMode.Windowed);
            float t0 = Time.realtimeSinceStartup;
            while ((Screen.width != w || Screen.height != h) && Time.realtimeSinceStartup - t0 < 4f) yield return null;
            yield return RealWait(.8f);
            Log($"touch: window {Screen.width}x{Screen.height} (asked {w}x{h}) control size {TouchControls.K:F2} insets L{TouchControls.InL:F0} R{TouchControls.InR:F0}");
        }

        IEnumerator TapAt(Vector2 hud, float hold = .09f)
        {
            TouchControls.TestTouch(3, hud); yield return RealWait(hold);
            TouchControls.TestLift(3); yield return null; yield return null; yield return null;
        }
        IEnumerator TapPad(Pad p) => TapAt(TouchControls.Box[(int)p].center);

        IEnumerator TouchShots(Game game)
        {
            string pre = Game.Courier ? "k_" : "";
            var hud = FindAnyObjectByType<Hud>();
            Log($"touch: mobile={Game.Mobile} online={(Online.Instance != null)} voice={(VoiceChat.Instance != null)} updater={(Updater.Instance != null)} quality={QualityMenu.Label} version={GameVersion.Current} (expect True False False False)");
            for (int i = 0; i < TouchScreens.Length; i++)
            {
                yield return TouchWindow(i);
                string n = pre + TouchScreens[i].name;
                yield return RealWait(.8f);
                yield return ScreenWithHud(n + "_01_start");
                if (!Game.Courier)
                    for (int t = 0; t < 3; t++) { hud.TestPage(1, t); yield return RealWait(.25f); yield return ScreenWithHud(n + "_02_settings_" + t); }
                hud.TestPage(2); yield return RealWait(.25f);
                yield return ScreenWithHud(n + "_03_howto");
                hud.TestPage(0);
            }
            yield return TouchWindow(0);
            // the key, by a finger
            yield return TapAt(new Vector2(TouchControls.W / 2, 720 - 172));
            float tw = Time.realtimeSinceStartup;
            while (!game.Started && Time.realtimeSinceStartup - tw < 5f) yield return null;
            Log($"touch: key tapped, started={game.Started} (expect True)");
            if (!game.Started) game.StartGame();
            yield return RealWait(2.4f);
            game.PedestrianHitEnabled = false;
            var bus = game.bus; var rig = game.rig;

            // ---------- driving with fingers ----------
            Vector2 start = default; float sh = 0;
            if (Game.Osm) { start = PickStraight(out sh); HideTraffic(start, 400f, true); bus.Teleport(start.x, start.y, sh); }
            yield return Wait(1f);
            float h0 = bus.H; var p0 = bus.transform.position;
            TouchControls.TestTouch(0, Pad.Gas); yield return Wait(3f);
            Log($"touch: gas 3 s: {bus.V * 3.6f:F0} km/h, moved {(bus.transform.position - p0).magnitude:F1} m (expect > 15 km/h)");
            TouchControls.TestTouch(1, Pad.Right); yield return Wait(.6f);
            Log($"touch: gas + right: heading {Mathf.DeltaAngle(h0 * Mathf.Rad2Deg, bus.H * Mathf.Rad2Deg):F0} deg, steer {bus.Steer * Mathf.Rad2Deg:F0} deg, up={Inp.Up} right={Inp.Right} left={Inp.Left} (expect > 0, True True False)");
            TouchControls.TestTouch(1, Pad.Left); yield return Wait(.6f);   // slid across without lifting
            Log($"touch: slid to the left half: steer {bus.Steer * Mathf.Rad2Deg:F0} deg, right={Inp.Right} left={Inp.Left} (expect < 0, False True)");
            // proportional steering: a finger that lands on the hub and is not lifted again
            var wheel = TouchControls.Wheel; var hub = wheel.center;
            TouchControls.TestLift(1); yield return null; yield return null;
            TouchControls.TestTouch(1, hub); yield return null; yield return null;
            Log($"touch: analog middle: axis {TouchControls.SteerAxis:F2}, held={TouchControls.SteerHeld} left={Inp.Left} right={Inp.Right} (expect 0.00, True False False)");
            TouchControls.TestTouch(1, hub + new Vector2(wheel.width * .5f, 0)); yield return null; yield return null;
            Log($"touch: analog right rim: axis {TouchControls.SteerAxis:F2} (expect 1.00)");
            TouchControls.TestTouch(1, hub + new Vector2(wheel.width * .25f * .92f, 0)); yield return null; yield return null;
            Log($"touch: analog half way right: axis {TouchControls.SteerAxis:F2} (expect {Mathf.Pow(Mathf.InverseLerp(.06f, 1f, .5f), 1.4f):F2})");
            // the same thumb with the wheel set soft and sharp (Settings > Oyun > Direksiyon)
            for (int f = 0; f < 3; f += 2)
            {
                GameSettings.SteerFeel = f; yield return null; yield return null;
                float uf = .5f * .92f / TouchControls.SteerReachBy[f];
                Log($"touch: analog half way right, feel {f}: axis {TouchControls.SteerAxis:F2} (expect {Mathf.Pow(Mathf.InverseLerp(.06f, 1f, uf), TouchControls.SteerCurveBy[f]):F2})");
            }
            GameSettings.SteerFeel = 1; yield return null; yield return null;
            TouchControls.TestTouch(1, hub + new Vector2(400, -200)); yield return null; yield return null;
            Log($"touch: analog far off the wheel, right: axis {TouchControls.SteerAxis:F2} look={Inp.MouseHeld} (expect 1.00 False)");
            TouchControls.TestTouch(1, new Vector2(2, hub.y)); yield return null; yield return null;
            Log($"touch: analog past the left rim: axis {TouchControls.SteerAxis:F2} (expect -1.00)");
            yield return Wait(.5f);
            Log($"touch: analog left for 0.5 s: steer {bus.Steer * Mathf.Rad2Deg:F1} deg (expect < 0)");
            // a thumb that lands a little beside the hub: that spot is "straight"; one that lands on the rim steers at once
            TouchControls.TestLift(1); yield return null; yield return null;
            TouchControls.TestTouch(1, hub + new Vector2(wheel.width * .1f, 0)); yield return null; yield return null;
            Log($"touch: analog landed beside the hub: axis {TouchControls.SteerAxis:F2}, held={TouchControls.SteerHeld} (expect 0.00, True)");
            TouchControls.TestTouch(1, hub + new Vector2(wheel.width * (.1f + .25f * .92f), 0)); yield return null; yield return null;
            Log($"touch: analog slid half way from there: axis {TouchControls.SteerAxis:F2} (expect {Mathf.Pow(Mathf.InverseLerp(.06f, 1f, .5f), 1.4f):F2})");
            TouchControls.TestLift(1); yield return null; yield return null;
            TouchControls.TestTouch(1, hub - new Vector2(wheel.width * .5f, 0)); yield return null; yield return null;
            Log($"touch: analog landed on the left rim: axis {TouchControls.SteerAxis:F2} (expect -1.00)");
            TouchControls.TestLift(1);
            TouchControls.TestTouch(0, Pad.Brake); yield return Wait(.3f);   // rolled from the gas onto the brake
            Log($"touch: rolled onto the brake: up={Inp.Up} down={Inp.Down} (expect False True)");
            float v0 = bus.V; yield return Wait(1.2f);
            Log($"touch: braking {v0 * 3.6f:F0} -> {bus.V * 3.6f:F0} km/h");
            TouchControls.TestTouch(0, new Vector2(TouchControls.W / 2, 360)); yield return null; yield return null;
            Log($"touch: finger slid off the pedals: up={Inp.Up} down={Inp.Down} look={Inp.MouseHeld} (expect False False False)");
            TouchControls.TestLift(0);
            if (Game.Osm) bus.Teleport(start.x, start.y, sh);
            yield return Wait(.5f);
            // look around with one finger, zoom with two (their effect on the camera is read from its position)
            var c0 = rig.transform.position - bus.transform.position;
            var mid = new Vector2(TouchControls.W / 2, 330);
            TouchControls.TestTouch(2, mid); yield return null; yield return null;
            for (int k = 1; k <= 20; k++) { TouchControls.TestTouch(2, mid + new Vector2(9 * k, 0)); yield return null; }
            var c1 = rig.transform.position - bus.transform.position;
            Log($"touch: dragged 180 units: camera turned {Vector3.SignedAngle(new Vector3(c0.x, 0, c0.z), new Vector3(c1.x, 0, c1.z), Vector3.up):F0} deg, look={Inp.MouseHeld}");
            TouchControls.TestTouch(3, mid - new Vector2(60, 0)); yield return null; yield return null;
            for (int k = 1; k <= 20; k++) { TouchControls.TestTouch(3, mid - new Vector2(60 + 8 * k, 0)); yield return null; }
            TouchControls.TestLift(2); TouchControls.TestLift(3);
            yield return RealWait(.6f);
            var c2 = rig.transform.position - bus.transform.position;
            Log($"touch: spread two fingers: camera distance {c1.magnitude:F1} -> {c2.magnitude:F1} m (expect closer)");
            rig.SetOrbit(0, .58f, 1); yield return Wait(1f);

            // buttons and menus by tapping
            int mode0 = rig.mode; yield return TapPad(Pad.Camera);
            Log($"touch: camera {mode0} -> {rig.mode} (expect {mode0 + 1})");
            rig.mode = CameraRig.Interior; rig.SetOrbit(0, .58f, 1); yield return Wait(1f);
            yield return ScreenWithHud(pre + "16x9_10_driver_seat");
            rig.mode = CameraRig.Chase; rig.SetOrbit(0, .58f, 1); yield return Wait(.6f);
            yield return TapPad(Pad.SignalLeft);
            Log($"touch: signal side={game.signals.Side} (expect -1)");
            yield return TapPad(Pad.SignalLeft);
            Log($"touch: tapped again: side={game.signals.Side} (expect 0)");
            yield return TapPad(Pad.Hazard); Log($"touch: hazard={game.signals.Hazard} (expect True)"); yield return TapPad(Pad.Hazard);
            yield return TapPad(Pad.Map); Log($"touch: map open={game.MapOpen} (expect True)");
            yield return TapAt(new Vector2(200, 400)); Log($"touch: tapped the map: open={game.MapOpen} input={bus.InputEnabled} (expect False True)");
            yield return TapPad(Pad.Shop); Log($"touch: shop open={game.ShopOpen} (expect True)");
            yield return RealWait(.4f);
            yield return TapAt(new Vector2(TouchControls.W * .44f, 720 * .08f)); Log($"touch: shop cross tapped: open={game.ShopOpen} (expect False)");
            if (game.ShopOpen) game.SetShopOpen(false);
            yield return TapPad(Pad.Pause); Log($"touch: paused={game.Paused} (expect True)");
            yield return TapAt(new Vector2(TouchControls.W / 2 - 120, 360 - 212 + 122 + 96 + 37)); Log($"touch: Ayarlar tapped: page closed by back={Hud.ClosePage()} (expect True)");
            yield return TapAt(new Vector2(TouchControls.W / 2, 360 - 212 + 122 + 41)); Log($"touch: Devam et tapped: paused={game.Paused} (expect False)");
            game.SendMessage("OnApplicationPause", true); yield return null; Log($"touch: sent to the background: paused={game.Paused} (expect True)");
            game.SetPaused(false); yield return Wait(.3f);
            if (Game.Courier)
            {
                tw = Time.realtimeSinceStartup;
                while (game.courier.Orders.Count < 2 && Time.realtimeSinceStartup - tw < 30f) yield return null;
                var f0 = game.courier.Focus; yield return TapPad(Pad.Next);
                Log($"touch: orders={game.courier.Orders.Count} next: #{f0?.no} -> #{game.courier.Focus?.no} (expect another)");
            }

            // ---------- pictures ----------
            if (Game.Osm) HideTraffic(start, 400f, false);
            for (int i = 0; i < TouchScreens.Length; i++)
            {
                yield return TouchWindow(i);
                string n = pre + TouchScreens[i].name;
                if (Game.Osm) bus.Teleport(start.x, start.y, sh);
                rig.mode = CameraRig.Chase; rig.SetOrbit(0, .58f, 1); Hud.TestClearToasts();
                yield return Wait(1.2f);
                yield return ScreenWithHud(n + "_20_drive_idle");
                TouchControls.TestTouch(0, Pad.Gas); TouchControls.TestTouch(1, Pad.Right); yield return Wait(.9f);
                TouchControls.TestTouch(2, Pad.Horn); yield return Wait(.25f);
                yield return ScreenWithHud(n + "_21_drive_pressed");
                TouchControls.TestTouch(1, Pad.Left); TouchControls.TestTouch(0, Pad.Brake); TouchControls.TestLift(2); yield return null; yield return null;
                TouchControls.TestTouch(2, Pad.Hand); yield return Wait(.7f);
                Log($"touch: three fingers: down={Inp.Down} left={Inp.Left} hand brake={Inp.Brake} (expect True True True)");
                yield return ScreenWithHud(n + "_22_brake_left");
                TouchControls.TestLift(0); TouchControls.TestLift(1); TouchControls.TestLift(2);
                if (Game.Osm) bus.Teleport(start.x, start.y, sh);
                yield return Wait(.8f);   // wheels straight, or the indicator cancels itself
                if (game.signals.Side != -1) game.signals.SetSide(-1);   // the same side again would switch it off
                tw = Time.realtimeSinceStartup;
                while (!game.signals.LeftLit && Time.realtimeSinceStartup - tw < 2f) yield return null;
                game.signals.Freeze = true; yield return null;
                hud.TestShowTip(Game.Courier ? 9 : 0);
                Hud.Toast("Yolcu: \"Nerede kaldın kaptan, yarım saattir bekliyorum!\"", urgent: true);
                yield return RealWait(.7f);
                yield return ScreenWithHud(n + "_23_signal_tip_toast");
                game.signals.Freeze = false; if (game.signals.Side != 0) game.signals.SetSide(game.signals.Side); hud.TestShowTip(-1); Hud.TestClearToasts();
                game.SetPaused(true); yield return RealWait(.4f);
                yield return ScreenWithHud(n + "_24_pause");
                game.SetPaused(false); yield return Wait(.2f);
                game.MapOpen = true; yield return RealWait(.5f);
                yield return ScreenWithHud(n + "_25_map");
                game.MapOpen = false; yield return Wait(.2f);
                game.SetShopOpen(true); yield return RealWait(.6f);
                yield return ScreenWithHud(n + "_26_shop");
                if (i > 0) { yield return TapAt(new Vector2(TouchControls.W * .14f, 720 * .08f)); yield return RealWait(.3f); yield return ScreenWithHud(n + "_27_shop_looks"); }
                game.SetShopOpen(false); yield return Wait(.3f);
            }
            game.GameOver("Bir yayaya çarptın.");
            for (int i = 0; i < TouchScreens.Length; i++) { yield return TouchWindow(i); yield return ScreenWithHud(pre + TouchScreens[i].name + "_30_over"); }
            yield return TapAt(new Vector2(TouchControls.W / 2 - 80, 360 + 170 - 34 - 41));   // Yeniden başla
            tw = Time.realtimeSinceStartup;
            while ((game != null || FindAnyObjectByType<Game>() == null) && Time.realtimeSinceStartup - tw < 20f) yield return null;
            var again = FindAnyObjectByType<Game>();
            Log($"touch: restarted by tap={(again != null && !again.Started)} (expect True)");
            TouchControls.TestInsets = Vector4.zero;
        }
    }
}
