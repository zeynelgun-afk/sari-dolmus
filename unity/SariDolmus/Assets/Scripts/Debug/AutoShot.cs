using System.Collections;
using System.IO;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Automated smoke test: drives the bus with scripted input, switches cameras and saves PNG screenshots,
    /// and logs handedness checks ("[AutoShot]" lines). Only active when the editor/player is started with
    /// "-sdShots &lt;dir&gt;" (see BatchTools.PlaySnapshots). Exits the editor when done.
    /// </summary>
    public partial class AutoShot : MonoBehaviour
    {
        string dir;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-sdShots" || args[i] == "-sdTouchShots" || args[i] == "-sdCamShots" || (args[i] == "-sdSweep" && System.Array.IndexOf(args, "-sdShots") < 0))
                {
                    var go = new GameObject("AutoShot");
                    go.AddComponent<AutoShot>().dir = args[i + 1];
                    DontDestroyOnLoad(go);
                }
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(dir);
            Game game = null;
            while ((game = FindAnyObjectByType<Game>()) == null) yield return null;
            yield return Wait(1f);
            if (Arg("-sdTouchShots") != null) { yield return TouchShots(game); Quit(); yield break; }   // phone interface (AutoShotTouch.cs)
            if (Arg("-sdCamShots") != null) { yield return CamShots(game); Quit(); yield break; }   // start swing, lamps by the lens, snow (AutoShotCam.cs)
            string sweepDir = Arg("-sdSweep");
            if (sweepDir != null)
            {   // map sweep: top-down tiles of the real map, then quit (no other tests)
                if (!Game.Osm)
                {
                    UnityEngine.SceneManagement.SceneManager.LoadScene(Game.OsmScene);
                    yield return null;
                    while ((game = FindAnyObjectByType<Game>()) == null || !Game.Osm) yield return null;
                    yield return Wait(1f);
                }
                yield return Sweep(game, sweepDir);
                Quit(); yield break;
            }
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sdPerf") >= 0)
            {   // perf-only run on the real map (PerfBench.cs), then quit
                if (!Game.Osm)
                {
                    UnityEngine.SceneManagement.SceneManager.LoadScene(Game.OsmScene);
                    yield return null;
                    while ((game = FindAnyObjectByType<Game>()) == null || !Game.Osm) yield return null;
                    yield return Wait(1f);
                }
                yield return PerfBench(game);
                Quit(); yield break;
            }
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sdKitShots") >= 0)
            {   // Blender kit close-ups, kit on and off (AutoShotKit.cs), then quit
                if (!Game.Osm)
                {
                    UnityEngine.SceneManagement.SceneManager.LoadScene(Game.OsmScene);
                    yield return null;
                    while ((game = FindAnyObjectByType<Game>()) == null || !Game.Osm) yield return null;
                    yield return Wait(1f);
                }
                yield return KitShots(game);
                Quit(); yield break;
            }
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sdExtrasShots") >= 0)
            {   // mosques, playgrounds, pitches, front gardens (AutoShotExtras.cs), then quit
                if (!Game.Osm)
                {
                    UnityEngine.SceneManagement.SceneManager.LoadScene(Game.OsmScene);
                    yield return null;
                    while ((game = FindAnyObjectByType<Game>()) == null || !Game.Osm) yield return null;
                    yield return Wait(1f);
                }
                yield return ExtrasShots(game);
                Quit(); yield break;
            }
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sdMirrorsOnly") >= 0)
            {   // quick check: mirrors from the cab + subtitle layout, then quit
                game.StartGame(); yield return Wait(1f);
                yield return SubtitleTest(game);
                yield return MirrorShots(game, "mirrors");
                Quit(); yield break;
            }
            Log($"vehicle: {game.bus.Spec.Name} electric={game.bus.Spec.Electric} mass={game.bus.Mass:F0} kg model={(game.bus.model.body != null && game.bus.model.steeringWheel != null ? "ok" : "MISSING")} seats={game.bus.model.seats.Count} (expect 14)");
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sdAudioAB") >= 0)
            {   // paired audio A/B only (old ambience hiss vs new hum), then quit
                game.StartGame(); yield return Wait(1f);
                yield return AudioAB(game);
                Quit(); yield break;
            }
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sdSignalShots") >= 0) { game.StartGame(); yield return Wait(1f); yield return SignalShots(game); Quit(); yield break; }
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sdSteerTest") >= 0) { game.StartGame(); yield return Wait(1f); yield return SteerTest(game); Quit(); yield break; }   // AutoShotDrive.cs
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sdBoardShots") >= 0)
            {   // boarding frame by frame (AutoShotBoard.cs), real map, then quit
                if (!Game.Osm)
                {
                    UnityEngine.SceneManagement.SceneManager.LoadScene(Game.OsmScene);
                    yield return null;
                    while ((game = FindAnyObjectByType<Game>()) == null || !Game.Osm) yield return null;
                    yield return Wait(1f);
                }
                yield return BoardShots(game);
                Quit(); yield break;
            }
            yield return IntroShots();   // the game's opening (never at boot in tests): a few frames drawn over the start screen
            if (Game.Courier) { yield return CourierRun(game); Quit(); yield break; }   // kurye mode (-sdMode Kurye): AutoShotCourier.cs
            yield return UiShots(game);   // start screen, pages, small window, the ignition key; ends driving (IMGUI only in players)
            if (!game.Started) game.StartGame();
            if (Game.Osm) { yield return OsmShots(game); yield return OverShot(game); Quit(); yield break; }
            var rig = game.rig; var bus = game.bus;
            Log("start bus=" + bus.transform.position + " fwd=" + bus.Fwd + " right=" + bus.RightV);
            if (bus.model.door) Log("door local x=" + bus.model.door.localPosition.x.ToString("F2") + " (world side dot right=" +
                Vector3.Dot(bus.model.door.GetComponentInChildren<Renderer>().bounds.center - bus.transform.position, bus.RightV).ToString("F2") + ", expect > 0)");
            LogTraffic();
            yield return PhysicsTests(game);
            yield return Shot(game, "01_chase_start");
            if (GameSettings.Online && Online.Instance != null)   // -sdOnline: tools/online-bot.ps1 drives a circle ~22 m ahead
            {
                float tw = Time.realtimeSinceStartup;
                while (Online.Instance.PeerCount == 0 && Time.realtimeSinceStartup - tw < 15f) yield return null;
                Log($"online: status={Online.Instance.Status} peers={Online.Instance.PeerCount} hud=\"{Online.Instance.HudLine}\"");
                float tv = Time.realtimeSinceStartup;   // the bot talks for 1 s every 5 s
                while (VoiceChat.Instance.ReceivedChunks == 0 && Time.realtimeSinceStartup - tv < 8f) yield return null;
                Log($"voice: received chunks={VoiceChat.Instance.ReceivedChunks} talker=\"{Online.Instance.TalkerLine()}\" (expect > 0)");
                rig.mode = CameraRig.Chase; rig.SetOrbit(0, .35f, 1.3f); yield return Wait(1.5f);
                yield return Shot(game, "22_online_peer");
            }
            yield return ShopTests(game);

            Inp.Auto.up = true; yield return Wait(3f);
            Inp.Auto.right = true; yield return Wait(1.0f);
            Log("turning right: H=" + bus.H.ToString("F2") + " steer=" + bus.Steer.ToString("F2") + " roll=" + bus.Roll.ToString("F3"));
            yield return Shot(game, "02_chase_turn_right");
            rig.mode = CameraRig.Interior; yield return null;
            yield return Shot(game, "03_driver_turning");
            rig.SetOrbit(0, .98f, 1); yield return null;     // glance down at the gauges while moving
            Log($"cluster glance: {bus.V * 3.6f:F0} km/h rpm={bus.Rpm:F0} (needles should read about this)");
            yield return Shot(game, "03b_cluster");
            rig.SetOrbit(0, .58f, 1);
            Inp.Auto = default; Inp.Auto.brake = true; yield return Wait(2.5f);
            Inp.Auto = default;
            rig.mode = CameraRig.Interior; yield return Wait(.2f);
            yield return Shot(game, "04_driver_straight");
            game.mission.Aboard = 9; yield return Wait(.2f);
            rig.mode = CameraRig.Passenger; yield return Wait(.2f);
            yield return Shot(game, "05_passenger_view");
            rig.mode = CameraRig.Chase; rig.SetOrbit(Mathf.PI / 2, .35f, .8f); yield return Wait(1.2f);
            yield return Shot(game, "06_chase_left_side");
            rig.SetOrbit(-Mathf.PI / 2, .35f, .8f); yield return Wait(1.2f);
            yield return Shot(game, "07_chase_right_side_door");
            rig.mode = CameraRig.Top; rig.SetOrbit(0, .58f, 2.2f); yield return Wait(1f);
            yield return Shot(game, "08_top");
            LogTraffic();

            // Faz 8: CPU frame cost (vsync/frame cap off for the measurement), GC and memory
            rig.mode = CameraRig.Chase; rig.SetOrbit(0, .58f, 1f);
            int vs = QualitySettings.vSyncCount, tfr = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            var gcRec = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame");
            Inp.Auto = default; Inp.Auto.up = true;
            float sum = 0, worst = 0; int frames = 0; long gcSum = 0, gcWorst = 0; float t0 = Time.realtimeSinceStartup, tl = t0;
            while (Time.realtimeSinceStartup - t0 < 4f)
            {
                yield return null;
                float now = Time.realtimeSinceStartup, ft = now - tl; tl = now;
                sum += ft; worst = Mathf.Max(worst, ft); frames++;
                long gc = gcRec.LastValue; gcSum += gc; gcWorst = System.Math.Max(gcWorst, gc);
            }
            gcRec.Dispose();
            Log($"perf: {frames} frames, avg {sum / frames * 1000:F1} ms ({frames / sum:F0} fps uncapped), worst {worst * 1000:F1} ms, quality={QualityMenu.Name}, screen {Screen.width}x{Screen.height} render scale {QualityMenu.RenderScale:F2}");
            // A/B: what do the swaying trees and the articulated walkers cost?
            Atmosphere.SwayEnabled = false;
            yield return MeasureFrames("perf no-tree-sway");
            Atmosphere.SwayEnabled = true;
            game.pedestrians.gameObject.SetActive(false);
            yield return MeasureFrames("perf no-walkers");
            game.atmosphere.enabled = false;
            yield return MeasureFrames("perf no-walkers no-atmosphere (machine baseline)");
            game.atmosphere.enabled = true;
            game.pedestrians.gameObject.SetActive(true);
            QualitySettings.vSyncCount = vs; Application.targetFrameRate = tfr;
            Inp.Auto = default; Inp.Auto.brake = true;
            Log($"gc: avg {gcSum / frames / 1024f:F1} KB/frame, worst {gcWorst / 1024f:F1} KB");
            yield return Wait(3f);   // bus at rest (braking skid marks allocate on their own)
            yield return MeasureGc("gc at rest");
            if (Online.Instance != null && GameSettings.Online)
            {
                var o = Online.Instance; float up = Time.realtimeSinceStartup;
                Log($"online rx: {o.RxMessages} msgs, {o.RxCalls} receive calls, {o.RxBytes / 1024} KB in {up:F0} s; peers={o.PeerCount}");
                yield return MeasureGc("gc at rest, online on");
                foreach (var vp in FindObjectsByType<VoicePlayback>()) Destroy(vp.gameObject);   // its own "Voice" child with the AudioSource
                yield return MeasureGc("gc at rest, voice playback removed");
                o.SetEnabled(false);
                yield return MeasureGc("gc at rest, online off");
                o.SetEnabled(true);
            }
            Log($"memory: total used {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1048576f:F0} MB, " +
                $"reserved {UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() / 1048576f:F0} MB, " +
                $"managed heap {UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() / 1048576f:F0} MB, " +
                $"graphics driver {UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver() / 1048576f:F0} MB");
            yield return Wait(2f);
            Inp.Auto = default;

            // signals: overhead heads should be visible from the driver's lane
            bus.Teleport(City.RoadC(2) + 3.4f, City.RoadC(1) - 40, 0);
            rig.mode = CameraRig.Interior; yield return Wait(.6f);
            yield return Shot(game, "13_signal_from_driver");
            rig.mode = CameraRig.Chase; rig.SetOrbit(0, .4f, 1f); yield return Wait(1.2f);
            yield return Shot(game, "14_signal_chase");
            var rd = game.roadDetails;
            Log($"road details: manholes={rd.Manholes} grates={rd.Grates} patches={rd.Patches} puddles={rd.Puddles}");
            rig.mode = CameraRig.Chase; rig.SetOrbit(Mathf.PI, .22f, 1.1f); yield return Wait(1.2f);   // looking back down the road
            yield return Shot(game, "23_road_details");
            var fl = game.facadeLife;
            Log($"facades: sign texts={fl.Signs} of {CityBuilder.ShopSigns.Count} boards, laundry={fl.Laundry} dishes={fl.Dishes} pots={fl.Pots} of {CityBuilder.Balconies.Count} balconies");
            rig.SetOrbit(-1.15f, .28f, 1.25f); yield return Wait(1.2f);   // the shops and balconies on the kerb side
            yield return Shot(game, "25_facades");
            rig.SetOrbit(1.3f, .45f, 1.1f); yield return Wait(1.2f);
            yield return Shot(game, "25b_facades_left");

            // Faz 7: sunset, night, full moon; rain, snow, wind
            var atm = game.atmosphere;
            rig.mode = CameraRig.Chase; rig.SetOrbit(.5f, .45f, 1f);
            atm.SetTime(Atmosphere.TimeOfDay.Sunset, true); rig.SetOrbit(.96f, .12f, 1f); yield return Wait(1f);   // look towards the low sun (azimuth ≈ 55°)
            yield return Shot(game, "09_sunset");
            atm.SetTime(Atmosphere.TimeOfDay.Night, true); rig.SetOrbit(.5f, .45f, 1f); yield return Wait(1f);
            yield return Shot(game, "10_night_chase");
            if (game.signals != null)
            {   // indicators: flashing, self-cancel after a right turn, hazard picture at night
                var sg = game.signals;
                sg.SetSide(1); int f0 = sg.Flashes; yield return Wait(2.2f);
                int flashes = sg.Flashes - f0;
                sg.Step(.01f, .35f); sg.Step(.01f, .0f);   // wheel turned right, then straightened
                Log($"signals: flashes in 2.2 s={flashes} (expect 3-4) side after the turn={sg.Side} auto-cancels={sg.AutoCancels} (expect 0 1)");
                sg.ToggleHazard(); rig.SetOrbit(-.45f, .25f, .9f);
                float tSig = Time.realtimeSinceStartup;
                while (!sg.Lit && Time.realtimeSinceStartup - tSig < 2f) yield return null;
                sg.Freeze = true; yield return Wait(.6f);
                Log($"hazard: left lit={sg.LeftLit} right lit={sg.RightLit} (expect True True)");
                yield return Shot(game, "26_hazard_night");
                sg.Freeze = false; sg.ToggleHazard(); rig.SetOrbit(.5f, .45f, 1f); yield return Wait(.3f);
            }
            rig.mode = CameraRig.Interior; yield return Wait(.3f);
            yield return Shot(game, "11_night_driver");
            // moon down the street ahead (azimuth ≈ -10°, 20° up), seen from a low chase camera
            atm.SetTime(Atmosphere.TimeOfDay.FullMoon, true); rig.mode = CameraRig.Chase; rig.SetOrbit(-.17f, .02f, 1.2f); yield return Wait(1.2f);
            yield return Shot(game, "10b_full_moon");
            atm.SetTime(Atmosphere.TimeOfDay.Day, true);
            atm.SetWeather(Atmosphere.Weather.Rain, true); atm.wetness = .95f; rig.mode = CameraRig.Chase; rig.SetOrbit(-.4f, .4f, 1f);
            yield return Wait(1.5f);
            Log($"rain: umbrellas={CountUmbrellas()} of {Person.All.Count} people");
            yield return Shot(game, "12_rain");
            Log($"puddles visible in rain: {game.roadDetails.transform.Find("Puddles").gameObject.activeSelf} (expect True)");
            if (game.windscreen != null)
            {   // driver's view in the rain: drops on the glass, wipers sweeping
                rig.mode = CameraRig.Interior; rig.SetOrbit(0, .58f, 1); yield return Wait(2.5f);
                Log($"windscreen: drops={game.windscreen.Drops} wiper angle={game.windscreen.WiperAngle:F0}deg (expect drops > 0)");
                yield return Shot(game, "11c_rain_windscreen");
                float tw = Time.realtimeSinceStartup;   // catch the wipers mid-sweep for a second picture
                while (Mathf.Abs(game.windscreen.WiperAngle - 60f) > 12f && Time.realtimeSinceStartup - tw < 4f) yield return null;
                yield return Shot(game, "11d_rain_wipers");
                rig.mode = CameraRig.Chase;
            }
            rig.SetOrbit(Mathf.PI, .22f, 1.1f); yield return Wait(1f);
            yield return Shot(game, "23b_road_wet");
            {   // close-up: put a lane puddle between the bus and the camera in front of it
                float bx = bus.X, bz = bus.Z, bh = bus.H; var sp = game.roadDetails.SamplePuddle;
                bus.Teleport(sp.x, sp.z - 8f, 0); rig.SetOrbit(Mathf.PI, .3f, 1f); yield return Wait(1f);
                Log($"puddle close-up at {sp}");
                yield return Shot(game, "23c_puddle");
                bus.Teleport(bx, bz, bh); yield return Wait(.5f);
            }
            // camera over the road: from the pavement side (yaw -.4) it sat on a street-lamp arm (6.2 m) or behind its pole
            atm.SetWeather(Atmosphere.Weather.Snow, true); atm.wetness = 0; atm.snow = .95f; rig.SetOrbit(.35f, .35f, 1f);
            yield return Wait(2.5f);
            Log($"snow: cover={atm.snow:F2} umbrellas={CountUmbrellas()}");
            yield return Shot(game, "12b_snow");
            atm.SetWeather(Atmosphere.Weather.Windy, true); atm.snow = 0; atm.wind = 1f;
            rig.SetOrbit(.9f, .3f, 1.1f);
            yield return Wait(1.5f);
            Log($"wind: trees={atm.TreeCount} max tilt={atm.MaxTreeTilt():F1}deg (expect > 1)");
            yield return Shot(game, "12c_wind");
            int vs2 = QualitySettings.vSyncCount, tfr2 = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            yield return MeasureFrames("perf windy (trees swaying, leaves)");
            Atmosphere.SwayEnabled = false;
            yield return MeasureFrames("perf windy, sway off");
            Atmosphere.SwayEnabled = true; Atmosphere.LeavesEnabled = false;
            yield return MeasureFrames("perf windy, leaves off");
            Atmosphere.LeavesEnabled = true;
            QualitySettings.vSyncCount = vs2; Application.targetFrameRate = tfr2;
            atm.SetWeather(Atmosphere.Weather.Overcast, true); atm.wind = .12f;

            // chase camera on the pavement side: used to sit on a lamp head (white band) or right behind a pole
            rig.mode = CameraRig.Chase;
            foreach (var (el, name) in new[] { (.4f, "21_cam_pavement_high"), (.3f, "21b_cam_pavement_low") })
            {
                rig.SetOrbit(-.4f, el, 1f); yield return Wait(1.5f);
                Log($"camera vs poles ({name}): obstacles={CamObstacles.Segments.Count} clearance={CamObstacles.Nearest(rig.transform.position):F2} m (expect > 0)");
                yield return Shot(game, name);
            }

            // seasons + sunny weather, and a blended (non-instant) change: the sun must pass through in-between values
            atm.SetSeason(Atmosphere.Season.Autumn, true);
            atm.SetWeather(Atmosphere.Weather.Sunny, true);
            rig.mode = CameraRig.Chase; rig.SetOrbit(2.6f, .3f, 1.1f); yield return Wait(1.5f);
            yield return Shot(game, "12d_autumn_sunny");
            var sunL = RenderSettings.sun != null ? RenderSettings.sun : FindAnyObjectByType<Light>();
            float i0 = sunL.intensity;
            atm.SetTime(Atmosphere.TimeOfDay.Sunset);            // 2.5 s blend
            yield return Wait(1.25f);
            float iMid = sunL.intensity;
            yield return Wait(2f);
            Log($"blend: sun intensity {i0:F2} → {iMid:F2} (mid) → {sunL.intensity:F2} (expect mid strictly between)");
            atm.SetTime(Atmosphere.TimeOfDay.Day, true); atm.SetWeather(Atmosphere.Weather.Overcast, true); atm.SetSeason(Atmosphere.Season.Summer, true);

            yield return PeopleShot(game);

            // traffic variety: pull up behind the first van and the first pickup
            game.PedestrianHitEnabled = false;
            foreach (var (kind, name) in new[] { (1, "24_traffic_van"), (2, "24b_traffic_pickup") })
            {
                var tc = Traffic.Cars.Find(c => c.kind == kind);
                if (tc == null) { Log($"WARNING: no traffic vehicle of kind {kind}"); continue; }
                tc.stun = 4f; tc.v = 0;   // hold it still for the picture
                bus.Teleport(tc.x - Mathf.Sin(tc.h) * 10f, tc.z - Mathf.Cos(tc.h) * 10f, tc.h);
                rig.mode = CameraRig.Chase; rig.SetOrbit(.35f, .3f, .9f); yield return Wait(1.8f);
                Log($"{name}: vehicle at ({tc.x:F1}, {tc.z:F1}) h={tc.h:F2}, bus at ({bus.X:F1}, {bus.Z:F1}) H={bus.H:F2}");
                yield return Shot(game, name);
            }

            // pedestrian on the road ahead: driving into them must end the game
            // an earlier teleport may have parked the bus at a stop: boarding locks it until the door closes
            float tLock = Time.realtimeSinceStartup;
            while (bus.Locked && Time.realtimeSinceStartup - tLock < 30f) yield return null;
            if (bus.Locked) Log("WARNING: bus still locked by a boarding sequence before the pedestrian test");
            // clear the test stretch: a car caught at the teleport spot waits for the bus while blocking it (deadlock)
            var testAt = new Vector2(City.RoadC(2) + 3.4f, City.RoadC(1) - 40);
            foreach (var c in Traffic.Cars) if ((new Vector2(c.x, c.z) - testAt).magnitude < 30) c.g.SetActive(false);
            bus.Teleport(City.RoadC(2) + 3.4f, City.RoadC(1) - 40, 0);
            yield return Wait(.5f);
            var victim = Person.Create(game.transform);
            victim.transform.position = new Vector3(bus.X, .02f, bus.Z + 18);
            if (game.IsOver) Log("WARNING: game was already over before the pedestrian test (" + game.OverReason + ")");
            game.PedestrianHitEnabled = true;
            Inp.Auto = default; Inp.Auto.up = true;
            float tp = Time.unscaledTime;
            while (!game.IsOver && Time.unscaledTime - tp < 8f) yield return null;
            Inp.Auto = default;
            Log($"pedestrian hit → game over: {game.IsOver} ({game.OverReason}) at {bus.V * 3.6f:F0} km/h");
            rig.mode = CameraRig.Chase; rig.SetOrbit(.6f, .45f, .9f);
            for (int i = 0; i < 30; i++) { rig.Tick(.05f, false); yield return null; }   // game is frozen; move the camera by hand
            yield return Shot(game, "15_game_over");
            Log($"street sounds played (gulls, horns): {BusAudio.StreetSounds} (expect > 0)");
            Log("done");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(0);
#else
            Application.Quit();
#endif
        }

        /// <summary>
        /// Telemetry for the Faz 2 physics. Karsan J10 class (96 hp, ~2.7 t; est.): 0–60 km/h ≈ 9–12 s.
        /// Older Sprinter reference (319 CDI): 0–60 km/h ≈ 5–7 s,
        /// 60→0 braking ≈ 18–22 m, full-lock turning radius ≈ 8 m.
        /// </summary>
        IEnumerator PhysicsTests(Game game)
        {
            var bus = game.bus;
            float sx = bus.X, sz = bus.Z, sh = bus.H;
            // the straight-line runs cross a crosswalk (the J10 needs ~85 m to reach 60 km/h): a random pedestrian
            // there ended the game and froze every later test; the dedicated pedestrian test switches this back on
            game.PedestrianHitEnabled = false;
            yield return Wait(1f);   // settle on the springs
            Log($"rest: y={bus.transform.position.y:F3} roll={bus.Roll * Mathf.Rad2Deg:F1}deg pitch={bus.Pitch * Mathf.Rad2Deg:F1}deg");

            // passenger mood rides along: three riders should stay quiet while accelerating and grumble at the full stop
            var ms = game.mission; int aboard0 = ms.Aboard; ms.Aboard = 3; ms.RoughEvents = 0;
            float t0 = Time.unscaledTime; Inp.Auto = default; Inp.Auto.up = true;
            while (bus.V * 3.6f < 60 && Time.unscaledTime - t0 < 20) yield return null;
            float t60 = Time.unscaledTime - t0;
            Log($"0-60 km/h: {t60:F1}s gear={bus.Gear} rpm={bus.Rpm:F0}");
            int roughAccel = ms.RoughEvents;
            Inp.Auto = default; Inp.Auto.down = true;
            var p0 = bus.transform.position; float tb = Time.unscaledTime;
            while (bus.V > .3f && Time.unscaledTime - tb < 10) yield return null;
            Log($"60-0 braking: {(bus.transform.position - p0).magnitude:F1} m in {Time.unscaledTime - tb:F1}s");
            Log($"mood: rough events while accelerating={roughAccel} (expect 0), after the full 60-0 stop={ms.RoughEvents} (expect >= 1)");
            ms.Aboard = aboard0; ms.RoughEvents = 0;
            Inp.Auto = default;
            yield return Wait(.5f);

            // same run with every shop performance upgrade at the top level (no money or save involved)
            bus.Teleport(sx, sz, sh);
            game.shop.TestSetAllPerformance(Shop.MaxLevel);
            yield return Wait(1f);
            t0 = Time.unscaledTime; Inp.Auto = default; Inp.Auto.up = true;
            while (bus.V * 3.6f < 60 && Time.unscaledTime - t0 < 20) yield return null;
            float t60up = Time.unscaledTime - t0;
            Inp.Auto = default; Inp.Auto.down = true;
            p0 = bus.transform.position; tb = Time.unscaledTime;
            while (bus.V > .3f && Time.unscaledTime - tb < 10) yield return null;
            Log($"shop all perf L{Shop.MaxLevel} (torque x{bus.TorqueMul:F2}, mu +{bus.GripAdd:F2}, brake x{bus.BrakeMul:F2}): " +
                $"0-60 km/h: {t60up:F1}s (stock {t60:F1}s), 60-0 braking: {(bus.transform.position - p0).magnitude:F1} m in {Time.unscaledTime - tb:F1}s");
            Inp.Auto = default;
            game.shop.TestRestorePerformance();
            yield return Wait(.5f);

            bus.Teleport(sx, sz, sh);
            // walls off: an 8 m circle from the right lane would hit the kerb within a few metres
            var walls = game.transform.Find("Colliders");
            foreach (var bc in walls.GetComponentsInChildren<BoxCollider>()) if (bc.size.y > 2f) bc.enabled = false;   // keep the ground (1 m thick)
            game.PedestrianHitEnabled = false;   // the circle crosses sidewalks
            yield return Wait(.5f);
            // radius from geometry: path length / heading change over the measuring window
            Inp.Auto.right = true;
            float tt = Time.unscaledTime;
            while (Time.unscaledTime - tt < 1.5f) { Inp.Auto.up = bus.V < 3f; yield return null; }   // reach full lock
            float h0 = bus.H, path = 0; var last = bus.transform.position;
            while (Time.unscaledTime - tt < 4.5f)
            {
                Inp.Auto.up = bus.V < 3f; yield return null;
                path += (bus.transform.position - last).magnitude; last = bus.transform.position;
            }
            float dh = Mathf.DeltaAngle(h0 * Mathf.Rad2Deg, bus.H * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            Log($"full lock @ ~3 m/s: heading change={dh * Mathf.Rad2Deg:F0}deg (expect > 0, right) radius={(Mathf.Abs(dh) > 1e-3f ? path / Mathf.Abs(dh) : 0):F1} m (Sprinter ≈ 8 m) steer={bus.Steer * Mathf.Rad2Deg:F0}deg");
            Inp.Auto = default; Inp.Auto.brake = true;
            yield return Wait(1.5f);
            Inp.Auto = default;
            foreach (var bc in walls.GetComponentsInChildren<BoxCollider>()) bc.enabled = true;
            // stays off for the scenic drive: a random pedestrian on the first crosswalk used to end the game there
            // and freeze every later shot; the dedicated pedestrian test below switches it on
            bus.Teleport(sx, sz, sh);
            yield return Wait(.6f);
        }

        /// <summary>
        /// Shop: buying with the wallet, open/close freezing the game, the showroom camera, and the cosmetics
        /// (paint, dash mat, rims, fringe, board, rear sticker) in three shots. Leaves the bus stock afterwards.
        /// </summary>
        IEnumerator ShopTests(Game game)
        {
            var shop = game.shop; var bus = game.bus; var rig = game.rig;
            Log("shop persist=" + Shop.Persist + " (expect False in tests)");
            int before = game.mission.Money;
            game.mission.Money = 1000;
            bool a = shop.BuyLevel(Shop.Engine), b = shop.BuyOption(Shop.Paint, 1), c = shop.BuyLevel(Shop.Engine);
            Log($"shop buy: engine L1={a} paint={b} engine L2 with {game.mission.Money} TL left={c} (expect True True False), " +
                $"level={shop.Level(Shop.Engine)} torque x{bus.TorqueMul:F2} money={game.mission.Money}");
            game.mission.Money = before;
            shop.TestResetSave();
            Log($"shop reset: torque x{bus.TorqueMul:F2} paint pick={shop.Picked(Shop.Paint)}");

            game.SetShopOpen(true);
            yield return RealWait(.1f);
            Log($"shop open: ShopOpen={game.ShopOpen} timeScale={Time.timeScale} input={bus.InputEnabled} (expect True 0 False)");
            // 3D shop (no text): click the engine icon through the real screen-point → ray picking
            var screen = game.shopScreen;
            game.mission.Money = 3000;
            yield return null;
            bool clicked = screen.TestClickPerf(Shop.Engine);
            Log($"shop3d: visible={screen.Visible} icons={screen.IconCount} click engine={clicked} level={shop.Level(Shop.Engine)} money={game.mission.Money} (expect True 40 True 1 2600)");
            ShowCustomLook(shop);
            yield return RealWait(2f);   // showroom camera swings to the front-right three-quarter view
            yield return Shot(game, "16_shop_showroom");
            screen.TestShowTab(1);
            yield return RealWait(.3f);
            yield return Shot(game, "16b_shop_looks");
            screen.TestShowTab(2);
            yield return RealWait(.4f);
            yield return Shot(game, "16c_shop_vehicles");
            Log($"shop vehicles: current={shop.CurrentVehicle} owns e-JEST={shop.OwnsVehicle(1)} price={Shop.VehiclePrice[1]} (expect 0 False 12000)");
            game.mission.Money = before;
            shop.TestResetSave();
            screen.TestShowTab(0);
            game.SetShopOpen(false);
            yield return RealWait(.1f);
            Log($"shop closed: ShopOpen={game.ShopOpen} timeScale={Time.timeScale} paint reverted={shop.Shown(Shop.Paint) == shop.Picked(Shop.Paint)}");

            ShowCustomLook(shop);
            rig.mode = CameraRig.Chase; rig.SetOrbit(.35f, .25f, .62f); yield return Wait(1.5f);
            yield return Shot(game, "17_shop_rear");
            rig.mode = CameraRig.Interior; rig.SetOrbit(0, .2f, 1); yield return Wait(.3f);   // look up at the windscreen top
            yield return Shot(game, "18_shop_fringe");
            shop.EndPreview();
            // route board from the street: must read left-to-right from in front of the bus
            rig.mode = CameraRig.Chase; rig.SetOrbit(Mathf.PI, .15f, .45f); yield return Wait(1.5f);
            yield return Shot(game, "19_front_board");
            rig.SetOrbit(0, .58f, 1);
        }

        static void ShowCustomLook(Shop shop)
        {
            shop.TestShow(Shop.Paint, 5); shop.TestShow(Shop.DashMat, 1); shop.TestShow(Shop.Rims, 3);
            shop.TestShow(Shop.Fringe, 1); shop.TestShow(Shop.Board, 2); shop.TestShow(Shop.Sticker, 1);
        }

        /// <summary>GC per frame, uncapped like the perf loop (with the 60 fps cap the batch editor's own idle work dominates).</summary>
        static IEnumerator MeasureGc(string label)
        {
            int vs = QualitySettings.vSyncCount, tfr = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            yield return null;
            var rec = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame");
            long g = 0; int f = 0; float t = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t < 2f) { yield return null; g += rec.LastValue; f++; }
            rec.Dispose();
            QualitySettings.vSyncCount = vs; Application.targetFrameRate = tfr;
            Log($"{label}: avg {g / Mathf.Max(1, f) / 1024f:F1} KB/frame over {f} frames");
        }

        static IEnumerator MeasureFrames(string label)
        {
            yield return null;
            float sum = 0, worst = 0; int frames = 0; float t0 = Time.realtimeSinceStartup, tl = t0;
            double gpu = 0, cpu = 0; int timed = 0;
            var ft1 = new FrameTiming[1];
            while (Time.realtimeSinceStartup - t0 < 2f)
            {
                yield return null;
                float now = Time.realtimeSinceStartup, ft = now - tl; tl = now;
                sum += ft; worst = Mathf.Max(worst, ft); frames++;
                // GPU vs CPU split (needs Frame Timing Stats: on in builds via BuildWindows)
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, ft1) > 0 && ft1[0].gpuFrameTime > 0) { gpu += ft1[0].gpuFrameTime; cpu += ft1[0].cpuMainThreadFrameTime; timed++; }
            }
            Log($"{label}: {frames} frames, avg {sum / frames * 1000:F1} ms, worst {worst * 1000:F1} ms" + (timed > 0 ? $" (GPU {gpu / timed:F1} ms, CPU main {cpu / timed:F1} ms)" : ""));
        }

        static int CountUmbrellas()
        {
            int n = 0, bodies = 0;
            foreach (var p in Person.All)
            {
                if (p == null) continue;
                if (p.transform.Find("Body") != null) bodies++;
                if (p.transform.Find("Body/Umbrella") != null) n++;
            }
            Log($"umbrella check: people={Person.All.Count} with Body={bodies} wet={Atmosphere.Current?.Wet}");
            return n;
        }

        /// <summary>A person walks straight at a parked car from 4 m behind to 4 m in front: must go round it.</summary>
        IEnumerator WalkAroundCarTest(Game game)
        {
            if (CityBuilder.ParkedCars.Count == 0) { Log("walk vs parked car: no parked cars"); yield break; }
            var r = CityBuilder.ParkedCars[0];
            float cx = (r.x0 + r.x1) / 2, cz = (r.z0 + r.z1) / 2; bool alongZ = r.z1 - r.z0 > r.x1 - r.x0;
            var from = alongZ ? new Vector2(cx, r.z0 - 3f) : new Vector2(r.x0 - 3f, cz);
            var to = alongZ ? new Vector2(cx, r.z1 + 3f) : new Vector2(r.x1 + 3f, cz);
            var p = Person.Create(game.transform);
            p.transform.position = new Vector3(from.x, .02f, from.y);
            int inside = 0; bool arrived = false; float t0 = Time.realtimeSinceStartup;
            while (!arrived && Time.realtimeSinceStartup - t0 < 15f)
            {
                arrived = p.WalkTo(to.x, to.y, Mathf.Min(.05f, Time.deltaTime), 1.4f);
                var q = p.transform.position;
                if (q.x > r.x0 + .05f && q.x < r.x1 - .05f && q.z > r.z0 + .05f && q.z < r.z1 - .05f) inside++;
                yield return null;
            }
            Log($"walk vs parked car: arrived={arrived} frames inside the car={inside} (expect True 0)");
            Destroy(p.gameObject);
        }

        static void Quit()
        {
            Log("done");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(0);
#else
            Application.Quit();
#endif
        }

        /// <summary>Real map (Huzurevleri): build stats, views of streets, a junction, a stop, driving, night, frame cost.</summary>
        IEnumerator OsmShots(Game game)
        {
            var rig = game.rig; var bus = game.bus; var oc = game.osmCity; var net = RoadNet.Current;
            game.PedestrianHitEnabled = false;
            int maxDeg = 0; RoadNet.Node hub = null;
            foreach (var n in net.Nodes) if (n.edges.Count > maxDeg || (n.signal && hub != null && !hub.signal && n.edges.Count >= 3)) { maxDeg = n.edges.Count; hub = n; }
            Log($"osm roads vs buildings: buildings left out of the lanes={oc.SkippedBuildings} side streets without parking strip={net.ParkingDropped} dead ends joined={oc.Map.DeadEndsJoined} turning circles={oc.TurningCircles} stop colliders={StopModel.StopColliders}");
            Log($"osm kerbs: sidewalk cut off the carriageway={oc.WalkCutArea:F0} m² sidewalk pieces={oc.WalkPieces} kerb faces={oc.KerbFaces} edge faces={oc.EdgeFaces} " +
                $"junction/bend fills={oc.JointFills} outer-bend arcs={oc.ReflexJoints} short-link spikes filled={oc.SpikesFilled} zebras moved={oc.ZebrasMoved} left out={oc.ZebrasDropped}");
            Log($"osm map: nodes={net.Nodes.Count} edges={net.Edges.Count} buildings={oc.BuildingPolys.Count} windows={oc.Windows} balconies={oc.BalconyCount} " +
                $"trees={oc.Trees} lamps={oc.Lamps} zebras={oc.Zebras.Count} stops={game.mission.Stops.Count} signs={CityBuilder.ShopSigns.Count}");
            Log($"osm region: polygon={oc.Map.IsPolygon} bounds x {oc.Map.Min.x:F0}..{oc.Map.Max.x:F0} z {oc.Map.Min.y:F0}..{oc.Map.Max.y:F0} edge walls={oc.EdgeWallCount} boundary nodes={CountBoundary(net)} " +
                $"real stops={game.mission.RealStops} of {oc.Map.stops.Length} line length={game.mission.LineLength:F0} m line points={game.mission.LinePts.Count}");
            Log($"osm bus start ({bus.X:F1}, {bus.Z:F1}) H={bus.H:F2}; target stop '{game.mission.Target.name}' at ({game.mission.Target.px:F0}, {game.mission.Target.pz:F0}); İTİMAT 4 line stops={game.mission.LineStops} of {game.mission.Stops.Count}");
            yield return Wait(1f);
            rig.mode = CameraRig.Chase; rig.SetOrbit(0, .45f, 1f); yield return Wait(1.2f);
            yield return Shot(game, "osm_01_chase");
            rig.mode = CameraRig.Interior; rig.SetOrbit(0, .58f, 1); yield return Wait(.5f);
            yield return Shot(game, "osm_02_driver");
            Log($"windscreen from the cab: mean brightness {lastShotWindscreen:F0} (expect > 70; ~38 when the rain layer drew black)");
            yield return HandShots(game, "osm_40_hands");
            rig.mode = CameraRig.Interior; rig.SetOrbit(0, .58f, 1); yield return Wait(.3f);
            yield return MirrorShots(game, "osm_30_mirror");
            yield return SubtitleTest(game);
            rig.mode = CameraRig.Top; rig.SetOrbit(0, .58f, 3.5f); yield return Wait(1f);
            yield return Shot(game, "osm_03_top");
            rig.mode = CameraRig.Chase; rig.SetOrbit(-1.2f, .3f, 1.3f); yield return Wait(1.2f);
            yield return Shot(game, "osm_04_kerb_side");
            rig.SetOrbit(1.2f, .3f, 1.3f); yield return Wait(1.2f);
            yield return Shot(game, "osm_05_other_side");
            yield return OsmNavAndObstacles(game);

            // drive along the boulevard
            rig.SetOrbit(0, .45f, 1f);
            Inp.Auto = default; Inp.Auto.up = true; yield return Wait(4f);
            Log($"osm drive: {bus.V * 3.6f:F0} km/h at ({bus.X:F1}, {bus.Z:F1})");
            Log("osm traffic: " + game.traffic.OsmStats());
            yield return Shot(game, "osm_06_driving");
            int vs = QualitySettings.vSyncCount, tfr = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            yield return MeasureFrames($"osm perf driving ({QualityMenu.Name}, {Screen.width}x{Screen.height}, render scale {QualityMenu.RenderScale:F2})");
            // every level at this screen size (the automatic mode picks among these)
            foreach (int mode in new[] { 1, 3 })
            {
                QualityMenu.SetMode(mode); yield return Wait(.5f);
                yield return MeasureFrames($"osm perf {QualityMenu.Name} (render scale {QualityMenu.RenderScale:F2})");
            }
            // where does the GPU time go on Düşük? upscaler (STP vs FSR 1) and alpha-clipped tree shadows
            var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            if (urp != null)
            {
                var up = urp.upscalingFilter;
                urp.upscalingFilter = UnityEngine.Rendering.Universal.UpscalingFilterSelection.FSR; yield return Wait(.5f);
                yield return MeasureFrames("osm perf Düşük + FSR upscaler");
                urp.upscalingFilter = up;
                var treeR = new System.Collections.Generic.List<Renderer>();
                foreach (Transform t in oc.transform) if (t.name.StartsWith("Tree_")) treeR.AddRange(t.GetComponentsInChildren<Renderer>());
                foreach (var r in treeR) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                yield return Wait(.5f);
                yield return MeasureFrames($"osm perf Düşük, {treeR.Count} tree renderers without shadows");
                foreach (var r in treeR) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            yield return PerfHeadroom(game);
            QualityMenu.SetMode(2);
            QualitySettings.vSyncCount = vs; Application.targetFrameRate = tfr;
            Inp.Auto = default; Inp.Auto.brake = true; yield return Wait(2f); Inp.Auto = default;

            // approach a traffic light (OSM tags them on the approach)
            var se = net.Edges.Find(x => x.signals.Count > 0);
            if (se != null)
            {
                var p = RoadNet.PointAt(se, Mathf.Max(0, se.signals[0] - 22), out var t);
                var lane = p + RoadNet.Right(t) * se.DriveLane;
                bus.Teleport(lane.x, lane.y, Mathf.Atan2(t.x, t.y));
                rig.mode = CameraRig.Chase; rig.SetOrbit(0, .4f, 1.2f); yield return Wait(1.5f);
                Log($"osm signal approach on '{se.name}' (light {se.signals[0]:F0} m along)");
                yield return Shot(game, "osm_07_junction");
            }
            // buildings that follow the map: the real shops (pharmacy, döner…), the school, the supermarket, the named site
            Log($"osm buildings: real shop boards={oc.RealShops} of {oc.Map.shops.Length} map shops");
            var ph = System.Array.Find(oc.Map.shops, x => x.kind == "pharmacy");
            if (ph != null) yield return ShotNear(game, new Vector2(ph.x, ph.z), "osm_10_pharmacy");
            var fd = System.Array.Find(oc.Map.shops, x => x.kind == "fast_food");
            if (fd != null) yield return ShotNear(game, new Vector2(fd.x, fd.z), "osm_11_doner");
            foreach (var (kind, name) in new[] { ("school", "osm_12_school"), ("supermarket", "osm_13_market") })
            {
                var b = System.Array.Find(oc.Map.buildings, x => x.kind == kind);
                if (b != null) yield return ShotNear(game, Centroid(b.pts), name);
            }
            var site = System.Array.Find(oc.Map.buildings, x => !string.IsNullOrEmpty(x.name));
            if (site != null) yield return ShotNear(game, Centroid(site.pts), "osm_14_named_site");
            Log($"osm trees: total={oc.Trees} turunç={oc.Turunc} kızılçam={oc.Pines}");
            if (oc.Turunc > 0) yield return ShotNear(game, oc.SampleTurunc, "osm_15_turunc_street");
            if (oc.Pines > 0) yield return ShotNear(game, oc.SamplePine, "osm_16_pines_park");
            if (oc.TurningCircleAt.Count > 0)
            {   // a street that used to end abruptly: now a turning circle (from above, a little behind)
                var tc = oc.TurningCircleAt[0].c;
                bus.Teleport(tc.x, tc.y - 14, 0);
                rig.mode = CameraRig.Top; rig.SetOrbit(0, .58f, 2.2f); yield return Wait(1f);
                yield return Shot(game, "osm_19_turning_circle");
            }
            if (Game.OsmBig) yield return PlaceShots(game);
            // the first stop
            var st = game.mission.Target;
            var dir = new Vector2(st.fz, -st.fx);
            bus.Teleport(st.px - dir.x * 8, st.pz - dir.y * 8, Mathf.Atan2(dir.x, dir.y));   // inside the stop's car-free kerb
            rig.mode = CameraRig.Chase; rig.SetOrbit(-.6f, .35f, 1.1f); yield return Wait(1.5f);
            yield return Shot(game, "osm_08_stop");

            var atm = game.atmosphere;
            atm.SetTime(Atmosphere.TimeOfDay.Night, true); rig.SetOrbit(.3f, .4f, 1.1f); yield return Wait(1.2f);
            yield return Shot(game, "osm_09_night");
            atm.SetTime(Atmosphere.TimeOfDay.Day, true);
            yield return MeasureGc("osm gc at rest");
            yield return RideLoop(game);
            yield return BothStopTest(game);
            Log("osm traffic at the end: " + game.traffic.OsmStats());
            Log($"osm bubble: car moves={game.traffic.BubbleMoves} walker moves={game.pedestrians.BubbleMoves}");
            var lz = LazyCells.Instance;
            if (lz != null) Log($"osm lazy cells: live {lz.LiveCells} of {lz.CellCount} cells, {lz.LiveMeshes} meshes, built {lz.BuiltTotal} dropped {lz.DroppedTotal} so far, last frame {lz.LastMs:F2} ms, radius {LazyCells.Radius:F0} m");
            { var o = game.osmCity; Log($"osm extras: mosques={o.MosqueInfo.Count} parts={o.MosqueParts} missing={o.MosqueMissing}; playgrounds={o.Playgrounds} (made-up {o.VirtualPlaygrounds}) items={o.PlayItems} pitches={o.Pitches}; garden buildings={o.GardenBuildings} bays={o.WallBays} gates={o.WallGates} colliders={o.ExtraColliders}"); }
            Log($"osm pedestrians: people={Person.All.Count} street crossings so far={game.pedestrians.OsmCrossings}; red-light fines={Traffic.RedLightFines}");
            int inside = 0;
            foreach (var p in Person.All)
            {
                if (p == null || !p.gameObject.activeInHierarchy || p.transform.IsChildOf(game.bus.transform)) continue;
                var q = new Vector2(p.transform.position.x, p.transform.position.z);
                foreach (var poly in oc.BuildingPolys) if (RoadNet.Inside(poly, q)) { inside++; Log($"  person inside a footprint at ({q.x:F1}, {q.y:F1})"); break; }
            }
            Log($"osm street: parked cars={oc.Parked} sidewalk corners={oc.Corners_}; people inside buildings={inside} (expect 0)");
            {   // which parts of the city hold the geometry (vertices per top-level group under OsmCity)
                var groups = new System.Collections.Generic.Dictionary<string, long>();
                foreach (var mf in oc.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null) continue;
                    var t = mf.transform; while (t.parent != null && t.parent != oc.transform) t = t.parent;
                    // cell meshes are named "<group>_<material>_<cx>_<cz>": drop the cell
                    string key = t == oc.transform ? "(root)" : System.Text.RegularExpressions.Regex.Replace(mf.name, @"(_-?\d+)+$|\(Clone\)", "");
                    groups.TryGetValue(key, out long v); groups[key] = v + mf.sharedMesh.vertexCount;
                }
                var sb = new System.Text.StringBuilder("osm vertices by group:");
                long all = 0; foreach (var kv in groups) all += kv.Value;
                sb.Append($" total={all / 1000}k;");
                foreach (var kv in groups) if (kv.Value > 100000) sb.Append($" {kv.Key}={kv.Value / 1000}k");
                Log(sb.ToString());
                long tex = 0; foreach (var tx in Resources.FindObjectsOfTypeAll<Texture>()) tex += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(tx);
                long mesh = 0; foreach (var m in Resources.FindObjectsOfTypeAll<Mesh>()) mesh += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(m);
                Log($"osm memory by type: textures {tex / 1048576} MB, meshes {mesh / 1048576} MB");
            }
            Log($"osm memory: total used {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1048576f:F0} MB, " +
                $"graphics driver {UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver() / 1048576f:F0} MB");
            LogMeshBytes();
        }

        /// <summary>
        /// Real map: GPS route to the first stop (length vs straight line, the minimap and big map saved as PNG), and
        /// solid tree trunks (drive at one from 9 m: the van must stop in front of it, not end up past it).
        /// </summary>
        IEnumerator OsmNavAndObstacles(Game game)
        {
            var bus = game.bus; var oc = game.osmCity; var route = game.mapRoute; var hud = FindAnyObjectByType<Hud>();
            yield return Wait(1.2f);
            var st = game.mission.Target;
            float straight = new Vector2(st.px - bus.X, st.pz - bus.Z).magnitude;
            Log($"nav: route={route != null && route.HasRoute} length={(route != null ? route.Length : 0):F0} m straight={straight:F0} m (expect route, length >= straight) obstacles={game.ObstacleColliders}");
            yield return ScreenWithHud("00b_hud_driving");
            game.SetPaused(true); yield return RealWait(.3f);
            yield return ScreenWithHud("00c_menu_pause");
            game.SetPaused(false); yield return RealWait(.2f);
            if (hud != null)
            {
                game.MapOpen = true; yield return RealWait(.4f);
                yield return ScreenWithHud("00d_bigmap_hud");
                game.MapOpen = false; yield return RealWait(.2f);
                SaveRT(hud.MapTexture(false), "osm_17_minimap");
                game.MapOpen = true; yield return RealWait(.4f);
                SaveRT(hud.MapTexture(true), "osm_18_bigmap");
                game.MapOpen = false; yield return RealWait(.2f);
            }
            // a tree with 12 m of open ground south of it
            Vector3 tree = default; bool found = false;
            foreach (var t in CityBuilder.TreeCanopies)
            {
                bool clear = true;
                for (float d = 2; d <= 12 && clear; d += 1.5f)
                    if (oc.InsideBuildingPad(new Vector2(t.x, t.y - d), 1.6f)) clear = false;
                foreach (var o in CityBuilder.TreeCanopies) if (o != t && Mathf.Abs(o.x - t.x) < 2f && o.y < t.y && o.y > t.y - 12) clear = false;
                if (clear) { tree = t; found = true; break; }
            }
            float sx = bus.X, sz = bus.Z, sh = bus.H;
            if (found)
            {
                bus.Teleport(tree.x, tree.y - 9, 0);
                yield return Wait(.3f);
                Inp.Auto = default; Inp.Auto.up = true; yield return Wait(3.5f); Inp.Auto = default; Inp.Auto.brake = true; yield return Wait(.6f); Inp.Auto = default;
                float front = bus.Z + bus.Spec.HitFrontZ - .1f;
                Log($"tree trunk: tree at ({tree.x:F1}, {tree.y:F1}), van front z={front:F1} → {(front < tree.y + .5f ? "stopped by the trunk" : "DROVE THROUGH")} (expect stopped)");
            }
            else Log("tree trunk: no clear tree found");
            bus.Teleport(sx, sz, sh); yield return Wait(.5f);   // back to the start street for the driving shots
        }

        /// <summary>Whole window incl. the IMGUI HUD / menus (players only; batch editors have no back buffer).</summary>
        IEnumerator ScreenWithHud(string name)
        {
            if (Application.isBatchMode) yield break;
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
            yield return RealWait(.5f);
            Log("screen " + name);
        }

        /// <summary>
        /// Real map: serve eight stops in a row by parking the van at each target (the dolmuş rhythm: more fares on the
        /// way, every group off at its own stop). Logs aboard / groups / next target kind after every stop.
        /// </summary>
        IEnumerator RideLoop(Game game)
        {
            var m = game.mission; var bus = game.bus;
            int maxAboard = 0, drops = 0, pickups = 0; var seen = new System.Collections.Generic.HashSet<Mission.Stop>();
            for (int k = 0; k < 8; k++)
            {
                var st = m.Target; bool wasPickup = m.Pickup; seen.Add(st);
                bus.Teleport(st.px, st.pz, Mathf.Atan2(st.fz, -st.fx));
                float t0 = Time.realtimeSinceStartup;
                while (m.Target == st && Time.realtimeSinceStartup - t0 < 30f) yield return null;
                if (m.Target == st) { Log($"ride loop: stuck at stop {k} (pickup={wasPickup})"); break; }
                if (wasPickup) pickups++; else drops++;
                maxAboard = Mathf.Max(maxAboard, m.Aboard);
                Log($"ride {k}: {(wasPickup ? "picked up" : "dropped")} → aboard={m.Aboard} groups={m.Rides.Count} next={(m.Pickup ? "pickup" : "drop")} {new Vector2(m.Target.px - bus.X, m.Target.pz - bus.Z).magnitude:F0} m away");
            }
            Log($"ride loop: pickups={pickups} drops={drops} max aboard={maxAboard} different stops={seen.Count} (expect max aboard > 4, both kinds)");
        }

        /// <summary>
        /// A stop where riders get off AND waiting people get on (2026-12-07): serve stops until the target is a drop,
        /// make sure people wait there too, park the van and watch: first the riders leave, then the others board.
        /// </summary>
        IEnumerator BothStopTest(Game game)
        {
            var m = game.mission; var bus = game.bus; var rig = game.rig;
            for (int k = 0; k < 8 && (m.Pickup || m.Aboard == 0); k++)
            {
                var s0 = m.Target; bus.Teleport(s0.px, s0.pz, Mathf.Atan2(s0.fz, -s0.fx));
                float tt = Time.realtimeSinceStartup;
                while (m.Target == s0 && Time.realtimeSinceStartup - tt < 30f) yield return null;
            }
            bool natural = m.Both;
            if (!m.Both) m.TestMakeBoth();
            var st = m.Target; int before = m.BothStops, aboard0 = m.Aboard;
            Log($"both stop: target '{st.name}' drop={!m.Pickup} both={m.Both} (natural={natural}) aboard={aboard0} line dests so far={m.LineDests}");
            // approaching it: the HUD shows both tasks
            var dir = new Vector2(st.fz, -st.fx);
            bus.Teleport(st.px - dir.x * 25, st.pz - dir.y * 25, Mathf.Atan2(dir.x, dir.y));
            rig.mode = CameraRig.Chase; rig.SetOrbit(0, .45f, 1f); yield return Wait(1.2f);
            yield return ScreenWithHud("00m_hud_stop_off_and_on");
            bus.Teleport(st.px, st.pz, Mathf.Atan2(dir.x, dir.y));
            rig.SetOrbit(-1.1f, .3f, 1.05f);   // door (kerb) side
            float t0 = Time.realtimeSinceStartup;
            while (!m.BoardingAfterDrop && Time.realtimeSinceStartup - t0 < 30f) yield return null;
            yield return Wait(.9f);   // the first boarder walks to the door, the riders walk away
            yield return Shot(game, "osm_41_stop_off_and_on");
            while (m.BothStops == before && Time.realtimeSinceStartup - t0 < 40f) yield return null;
            Log($"both stop: '{st.name}' off={m.LastBothOff} then on={m.LastBothOn} (expect ≥1 ≥1) aboard {aboard0} → {m.Aboard}, next target {(m.Pickup ? "pickup" : "drop")} '{m.Target?.name}' " +
                $"{(m.BothStops > before && m.LastBothOff >= 1 && m.LastBothOn >= 1 ? "PASS" : "FAIL")}");
        }

        void SaveRT(RenderTexture rt, string name)
        {
            if (rt == null) return;
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            RenderTexture.active = prev; Destroy(tex);
            Log("saved " + name);
        }

        static Vector2 Centroid(float[] pts)
        {
            var c = Vector2.zero; int n = pts.Length / 2;
            for (int i = 0; i < n; i++) c += new Vector2(pts[2 * i], pts[2 * i + 1]);
            return c / Mathf.Max(1, n);
        }

        /// <summary>Park the bus in the lane of the street nearest to p and look sideways at p.</summary>
        IEnumerator ShotNear(Game game, Vector2 p, string name)
        {
            var net = RoadNet.Current; var bus = game.bus; var rig = game.rig;
            var e = net.Nearest(p, out var s, out var lat);
            if (e == null) yield break;
            var q = RoadNet.PointAt(e, s, out var t);
            int side = lat >= 0 ? 1 : -1;
            var lane = q + RoadNet.Right(t) * side * e.DriveLane;   // the traffic lane, not the parking strip
            var head = side > 0 ? t : -t;                 // drive on the right: face so that p is on the kerb side
            bus.Teleport(lane.x - head.x * 6, lane.y - head.y * 6, Mathf.Atan2(head.x, head.y));
            rig.mode = CameraRig.Chase; rig.SetOrbit(1.25f, .28f, 1.5f); yield return Wait(1.5f);   // from the road side, looking at the kerb
            Log($"{name}: target ({p.x:F0}, {p.y:F0}) from '{e.name}'");
            yield return Shot(game, name);
        }

        /// <summary>Close-up of the articulated pedestrians: a line-up in front of the bus in different poses.</summary>
        IEnumerator PeopleShot(Game game)
        {
            yield return WalkAroundCarTest(game);
            var bus = game.bus; var rig = game.rig;
            bus.Teleport(City.RoadC(2) + 3.4f, City.RoadC(1) - 40, 0);
            yield return Wait(.4f);
            var lineup = new System.Collections.Generic.List<Person>();
            for (int k = 0; k < 7; k++)
            {
                var p = Person.Create(game.transform);
                p.transform.SetPositionAndRotation(new Vector3(bus.X - 3f + k * 1.0f, .02f, bus.Z + 6.5f + (k % 2) * .8f), Quaternion.Euler(0, (k - 3) * -12, 0));   // face the camera (in front of the bus)
                p.phase = k * .9f;
                lineup.Add(p);
            }
            game.PedestrianHitEnabled = false;
            rig.mode = CameraRig.Chase; rig.SetOrbit(Mathf.PI, .12f, .78f);
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 1.6f)
            {
                for (int k = 0; k < lineup.Count; k++)
                {
                    if (k % 3 == 0) lineup[k].Animate(Time.deltaTime, 6f);   // walking in place
                    else if (k == 4) lineup[k].RaiseArm(Time.time);           // hailing
                    else if (k == 5) { lineup[k].StandStill(); lineup[k].CheckWatch(1.1f - lineup[k].Id * 2.3f); }   // impatient: wristwatch
                    else lineup[k].StandStill();                             // idle
                }
                yield return null;
            }
            yield return Shot(game, "20_people");
            foreach (var p in lineup) Destroy(p.gameObject);
            rig.SetOrbit(0, .58f, 1);
        }

        static string Arg(string name)
        {
            var a = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        /// <summary>
        /// Real map, van stopped: Yüksek with its pixel budget vs larger budgets up to native (how much headroom has
        /// this GPU?), the mirrors' cost from the driver's seat (on / off), and the vsync cadence of this display.
        /// </summary>
        IEnumerator PerfHeadroom(Game game)
        {
            var rig = game.rig;
            Inp.Auto = default; Inp.Auto.brake = true; yield return Wait(2f);
            rig.mode = CameraRig.Chase; rig.SetOrbit(0, .45f, 1f);
            foreach (float mul in new[] { 1f, 1.6f, 100f })
            {
                QualityMenu.HighBudgetMul = mul; QualityMenu.SetMode(1); yield return Wait(.8f);
                yield return MeasureFrames($"osm perf stopped Yüksek budget x{mul:F1} (render scale {QualityMenu.RenderScale:F2}, {Mathf.RoundToInt(Screen.width * QualityMenu.RenderScale)}x{Mathf.RoundToInt(Screen.height * QualityMenu.RenderScale)})");
            }
            QualityMenu.HighBudgetMul = 1f; QualityMenu.SetMode(1); yield return Wait(.5f);
            rig.mode = CameraRig.Interior; rig.SetOrbit(0, .58f, 1); yield return Wait(.8f);
            int r0 = Mirrors.Renders;
            yield return MeasureFrames("osm perf stopped Yüksek driver's seat, mirrors on");
            Log($"mirror renders during that: {Mirrors.Renders - r0}");
            Mirrors.Enabled = false; yield return Wait(.5f);
            yield return MeasureFrames("osm perf stopped Yüksek driver's seat, mirrors off");
            Mirrors.Enabled = true;
            // the display's vsync cadence (the automatic quality judges 4 s windows of this)
            int vs = QualitySettings.vSyncCount, tfr = Application.targetFrameRate;
            foreach (int v in new[] { 1, 2 })
            {
                QualitySettings.vSyncCount = v; Application.targetFrameRate = 60; yield return Wait(.5f);
                yield return MeasureFrames($"osm capped vSyncCount={v} (display {Screen.currentResolution.refreshRateRatio.value:F0} Hz)");
            }
            QualitySettings.vSyncCount = vs; Application.targetFrameRate = tfr;
            rig.mode = CameraRig.Chase; Inp.Auto = default;
        }

        /// <summary>
        /// Mirrors from the driver's seat: the normal view (left mirror at its edge), then a glance at each mirror;
        /// the three mirror textures are also saved as PNG (sRGB) with their mean brightness (black = broken).
        /// </summary>
        IEnumerator MirrorShots(Game game, string prefix)
        {
            var rig = game.rig; var mi = game.mirrors;
            if (mi == null) { Log("mirrors: MISSING"); yield break; }
            rig.mode = CameraRig.Interior; rig.SetOrbit(0, .58f, 1); yield return Wait(.6f);
            Log($"mirrors: live={mi.Live} renders={Mirrors.Renders} on screen (normal view) centre={mi.TestOnScreen(0)} left={mi.TestOnScreen(1)} right={mi.TestOnScreen(2)}");
            yield return Shot(game, prefix + "_0_cab");
            yield return MeasureGc("gc driver's seat, mirrors live");
            string[] names = { "centre", "left", "right" };
            for (int i = 0; i < 3; i++)
            {
                // turn the head towards the glass (CameraRig: pitch = 10° + (el - .58) · 57°, yaw in radians)
                rig.SetOrbit(mi.Azimuth(i) * Mathf.Deg2Rad * .85f, .58f + (-mi.Elevation(i) - 10f) / 57f, 1); yield return Wait(.5f);
                yield return Shot(game, $"{prefix}_{i + 1}_{names[i]}");
                var rt = mi.TestRender(i);
                Log($"mirror {names[i]}: {rt.width}x{rt.height} mean={SaveRTsRGB(rt, $"{prefix}_rt_{names[i]}"):F3} (sRGB 0..1, expect > 0.05: not black) az={mi.Azimuth(i):F0} el={mi.Elevation(i):F0}");
            }
            rig.mode = CameraRig.Chase; yield return Wait(.3f);
            Log($"mirrors outside: live={mi.Live} (expect False: chrome)");
            rig.SetOrbit(0, .58f, 1);
        }

        /// <summary>HDR render texture → sRGB PNG; returns the mean brightness.</summary>
        float SaveRTsRGB(RenderTexture rt, string name)
        {
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBAFloat, false, true);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
            RenderTexture.active = prev;
            var px = tex.GetPixels(); float sum = 0;
            var o = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            var op = new Color[px.Length];
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                c = new Color(Mathf.LinearToGammaSpace(Mathf.Clamp01(c.r)), Mathf.LinearToGammaSpace(Mathf.Clamp01(c.g)), Mathf.LinearToGammaSpace(Mathf.Clamp01(c.b)), 1);
                op[i] = c; sum += (c.r + c.g + c.b) / 3f;
            }
            o.SetPixels(op); o.Apply();
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), o.EncodeToPNG());
            Destroy(tex); Destroy(o);
            return sum / Mathf.Max(1, px.Length);
        }

        /// <summary>
        /// Subtitles: box size, lines and time for the longest strings in the code (HUD units, 720 high), the queue
        /// (duplicates collapse, cap 3, an urgent line jumps ahead and the interrupted one resumes), a full-window
        /// screenshot with the longest line, and the widths of the other HUD lines that used to clip.
        /// </summary>
        IEnumerator SubtitleTest(Game game)
        {
            var hud = FindAnyObjectByType<Hud>();
            string[] lines =
            {
                "3 yolcu indi · \"Ellerine sağlık kaptan, rahat geldik!\" +15 TL bahşiş",
                "4 yolcu bindi · ücretler elden ele öne geldi: +132 TL",
                "Yolcu: Şehit Jandarma Sefa İzbudak Sokak durağında inecek var!",
                "Yolcu: \"Nerede kaldın kaptan, yarım saattir bekliyorum!\"",
                "Yolcu arkandan seslendi: \"Hay aksi, bu da durmadı!\"",
                "Dikkat! Çarptın.",
            };
            foreach (var s in lines)
            {
                Hud.TestClearToasts(); Hud.Toast(s); yield return null; yield return null;
                Log($"subtitle: {s.Length} chars → box {Hud.ToastBox.width:F0}x{Hud.ToastBox.height:F0} ({Hud.ToastLines} lines), {Hud.ToastSeconds(s):F1} s, HUD width {Screen.width / (Screen.height / 720f):F0}: \"{s}\"");
            }
            Hud.TestClearToasts(); Hud.Toast(lines[2]); yield return RealWait(.3f);
            yield return ScreenWithHud("00e_subtitle_long");
            Hud.TestClearToasts();
            Hud.Toast(lines[0]); Hud.Toast(lines[1]); Hud.Toast(lines[1]); Hud.Toast(lines[3]); Hud.Toast(lines[4]);
            int q1 = Hud.ToastQueued; string s1 = Hud.ToastShown;
            Hud.Toast(lines[5], urgent: true);
            Log($"subtitle queue: after 5 toasts (one duplicate) shown=\"{s1}\" queued={q1} (expect the first line, 3); urgent → shown=\"{Hud.ToastShown}\" queued={Hud.ToastQueued} next=\"{Hud.TestQueued(0)}\" (expect Dikkat…, 3, the interrupted first line next)");
            Hud.TestClearToasts();
            if (hud != null)
            {
                Log($"hud widths: mission bar texts {hud.MissionTextWidth("Turuncu durakta yolcuları indir"):F0} / {hud.MissionTextWidth("Yeşil durağa git, yolcu al"):F0} (bar 420); " +
                    $"nav line \"Şehit Jandarma Sefa İzbudak Sokak · yolcu indir\" {hud.NavLineWidth("Şehit Jandarma Sefa İzbudak Sokak · yolcu indir"):F0} (old box 300)");
            }
        }

        /// <summary>
        /// Whole-neighbourhood map: street views (chase camera, behind the van) in the parts the 1 km map did not
        /// have, a roundabout and the three places where a bridge / tunnel was cut out (tools/osm_convert.py
        /// --cut-grade) from above. Traffic and walkers follow the van there (bubble).
        /// </summary>
        IEnumerator PlaceShots(Game game)
        {
            var bus = game.bus; var rig = game.rig; var net = RoadNet.Current;
            var places = new (string name, Vector2 p, bool top)[]
            {
                ("osm_50_north_kurttepe", new Vector2(-300, 1230), false),
                ("osm_51_northwest", new Vector2(-640, 1000), false),
                ("osm_52_east_alparslan", new Vector2(420, -300), false),
                ("osm_53_south", new Vector2(250, -1180), false),
                ("osm_54_west", new Vector2(-600, 400), false),
                ("osm_55_northeast", new Vector2(200, 600), false),
                ("osm_56_roundabout_turgutozal", new Vector2(-905, 915), true),
                ("osm_57_roundabout_kasimener", new Vector2(12, -1022), true),
                ("osm_62_roundabout_80yil", new Vector2(-28, -592), true),
                ("osm_58_cut_turkmenbasi_tunnel", new Vector2(-700, -755), true),
                ("osm_59_cut_alparslan_bridge", new Vector2(690, -840), true),
                ("osm_60_cut_mavi_bulvar", new Vector2(905, -1140), true),
                ("osm_61_old_motorway", new Vector2(300, -1110), true),
            };
            foreach (var (name, p, top) in places)
            {
                var e = net.Nearest(p, out var s, out var lat);
                if (e == null) continue;
                var q = RoadNet.PointAt(e, s, out var t);
                bool fwd = e.oneway || lat >= 0;
                var head = fwd ? t : -t;
                var lane = q + RoadNet.Right(head) * e.DriveLane;
                bus.Teleport(lane.x - head.x * 10, lane.y - head.y * 10, Mathf.Atan2(head.x, head.y));
                game.traffic.ScatterAround(lane); game.pedestrians.ScatterAround(lane);   // the bubble follows a drive, not a jump
                if (top) { rig.mode = CameraRig.Top; rig.SetOrbit(0, .58f, 3.2f); }
                else { rig.mode = CameraRig.Chase; rig.SetOrbit(0, .42f, 1.1f); }
                yield return Wait(2.5f);
                int cars = 0, people = 0;
                foreach (var c in Traffic.Cars) if ((new Vector2(c.x, c.z) - lane).sqrMagnitude < 200f * 200f) cars++;
                foreach (var pp in Person.All) if (pp != null && (new Vector2(pp.transform.position.x, pp.transform.position.z) - lane).sqrMagnitude < 200f * 200f) people++;
                Log($"{name}: target ({p.x:F0}, {p.y:F0}) on '{e.name}' ({e.kind}) at ({lane.x:F0}, {lane.y:F0}); within 200 m: cars={cars} people={people}");
                yield return Shot(game, name);
            }
            rig.mode = CameraRig.Chase; rig.SetOrbit(0, .45f, 1f);
        }

        static int CountBoundary(RoadNet net) { int n = 0; foreach (var x in net.Nodes) if (x.boundary) n++; return n; }

        // ---------- map sweep (-sdSweep <dir>) ----------
        /// <summary>
        /// Top-down orthographic tiles of the real map for checking road / kerb geometry by eye: 100 m tiles every
        /// 85 m (15 m overlap), 1600 px (6 cm per pixel), north (+z) up, daylight, no fog, no post effects, no shadows,
        /// moving traffic, people and (unless -sdSweepTrees) trees hidden; buildings stay. Tiles without any road are
        /// skipped. Files: tile_x+0123_z-0456.png (tile centre in metres, the game's coordinates) and index.txt.
        /// </summary>
        IEnumerator Sweep(Game game, string outDir)
        {
            Directory.CreateDirectory(outDir);
            var net = RoadNet.Current; var oc = game.osmCity;
            // -sdSweepTile <m>: tile size (default 100 m, 6 cm/px; 400 m gives an overview of the whole neighbourhood);
            // -sdSweepBox x0,z0,x1,z1: only that area
            float Tile = float.TryParse(Arg("-sdSweepTile"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var tl) ? tl : 100f;
            float Step = Tile * .85f; const int Px = 1600;
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
            foreach (var n in net.Nodes) { x0 = Mathf.Min(x0, n.p.x); x1 = Mathf.Max(x1, n.p.x); z0 = Mathf.Min(z0, n.p.y); z1 = Mathf.Max(z1, n.p.y); }
            var box = Arg("-sdSweepBox")?.Split(',');
            if (box != null && box.Length == 4)
            {
                float F(string v) => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture);
                x0 = Mathf.Max(x0, F(box[0])); z0 = Mathf.Max(z0, F(box[1])); x1 = Mathf.Min(x1, F(box[2])); z1 = Mathf.Min(z1, F(box[3]));
            }
            FarCull.Enabled = false;   // it culls by the main camera, far from most tiles
            if (LazyCells.Instance != null)
            {   // -sdSweepKit: the near band (Blender kits, park equipment, garden walls) in the swept box instead of the far one
                LazyCells.Enabled = false;
                if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sdSweepKit") >= 0)
                {
                    LazyCells.ForceNear = true;
                    if (box != null && box.Length == 4) LazyCells.Only = Rect.MinMaxRect(x0 - Tile, z0 - Tile, x1 + Tile, z1 + Tile);
                }
                LazyCells.Instance.BuildAll();
            }
            // road samples every 5 m with their names: which tiles have roads, and the index's street list
            var samples = new System.Collections.Generic.List<(Vector2 p, string name)>();
            foreach (var e in net.Edges)
                for (int i = 0; i + 1 < e.pts.Length; i++)
                {
                    float len = (e.pts[i + 1] - e.pts[i]).magnitude; int k = Mathf.Max(1, Mathf.CeilToInt(len / 5f));
                    for (int j = 0; j <= k; j++) samples.Add((Vector2.Lerp(e.pts[i], e.pts[i + 1], j / (float)k), string.IsNullOrEmpty(e.name) ? "(isimsiz " + e.kind + ")" : e.name));
                }

            var atm = game.atmosphere;
            atm.SetSeason(Atmosphere.Season.Summer, true); atm.SetTime(Atmosphere.TimeOfDay.Day, true); atm.SetWeather(Atmosphere.Weather.Overcast, true);
            atm.wetness = 0; atm.snow = 0;
            bool trees = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sdSweepTrees") >= 0;
            int hiddenTrees = 0;
            if (!trees) foreach (Transform t in oc.transform) if (t.name.StartsWith("Tree_") && t.gameObject.activeSelf) { t.gameObject.SetActive(false); hiddenTrees++; }
            game.traffic.gameObject.SetActive(false); game.pedestrians.gameObject.SetActive(false);
            yield return Wait(1f);

            var go = new GameObject("SweepCamera");
            var cam = go.AddComponent<Camera>();
            cam.enabled = false; cam.cameraType = CameraType.Reflection;   // URP: no render scale / upscaler / TAA
            cam.orthographic = true; cam.orthographicSize = Tile / 2; cam.aspect = 1;
            cam.nearClipPlane = 1; cam.farClipPlane = 500;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.25f, .05f, .25f);   // purple = nothing there
            cam.cullingMask = ~((1 << 30) | (1 << 31));
            cam.allowMSAA = false; cam.useOcclusionCulling = false;
            var data = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam);
            data.renderPostProcessing = false; data.renderShadows = false;
            data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.None;
            var rt = new RenderTexture(Px, Px, 24, RenderTextureFormat.ARGB32) { name = "SweepRT", antiAliasing = 1 };
            rt.Create();
            cam.targetTexture = rt;
            var req = new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            var tex = new Texture2D(Px, Px, TextureFormat.RGB24, false);
            var index = new System.Text.StringBuilder();
            index.AppendLine($"# Huzurevleri map sweep: {Tile:F0} m tiles every {Step:F0} m, {Px} px ({Tile / Px * 100:F1} cm/px), north (+z) up, east (+x) right.");
            index.AppendLine("# File names: tile centre in game metres (x = east, z = north; origin = map centre). Trees " + (trees ? "shown" : $"hidden ({hiddenTrees})") + ", traffic and people hidden, no fog / shadows / post.");
            index.AppendLine("# file\tcentre_x\tcentre_z\tstreets");
            int written = 0, skipped = 0;
            var names = new System.Collections.Generic.SortedSet<string>();
            for (float cz = z1 - Tile / 2 + 10; cz > z0 - Tile / 2 + 10 - Step; cz -= Step)
                for (float cx = x0 + Tile / 2 - 10; cx < x1 + Tile / 2 - 10 + Step; cx += Step)
                {
                    names.Clear();
                    foreach (var (p, nm) in samples)
                        if (Mathf.Abs(p.x - cx) < Tile / 2 && Mathf.Abs(p.y - cz) < Tile / 2) names.Add(nm);
                    if (names.Count == 0) { skipped++; continue; }
                    go.transform.SetPositionAndRotation(new Vector3(cx, 300f, cz), Quaternion.Euler(90, 0, 0));
                    bool fog = RenderSettings.fog; RenderSettings.fog = false;
                    UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req);
                    RenderSettings.fog = fog;
                    var prev = RenderTexture.active; RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, Px, Px), 0, 0); tex.Apply();
                    RenderTexture.active = prev;
                    string file = $"tile_x{Mathf.RoundToInt(cx):+0000;-0000}_z{Mathf.RoundToInt(cz):+0000;-0000}.png";
                    File.WriteAllBytes(Path.Combine(outDir, file), tex.EncodeToPNG());
                    index.Append(file).Append('\t').Append(Mathf.RoundToInt(cx)).Append('\t').Append(Mathf.RoundToInt(cz)).Append('\t').AppendLine(string.Join(", ", names));
                    written++;
                    yield return null;   // keep the window responsive
                }
            File.WriteAllText(Path.Combine(outDir, "index.txt"), index.ToString());
            Log($"sweep: {written} tiles written, {skipped} without roads skipped, map nodes x {x0:F0}..{x1:F0} z {z0:F0}..{z1:F0}, trees hidden={hiddenTrees} → {outDir}");
            cam.targetTexture = null; Destroy(rt); Destroy(tex); Destroy(go);
        }

        static IEnumerator RealWait(float s) { float r0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - r0 < s) yield return null; }

        // real-time cap: if the game freezes (game over / pause) a scaled wait would never end
        static IEnumerator Wait(float s) { float t = 0, r0 = Time.realtimeSinceStartup; while (t < s && Time.realtimeSinceStartup - r0 < s * 4 + 5) { t += Time.deltaTime; yield return null; } }

        void LogTraffic()
        {
            // right-hand traffic check: on straight pieces the car should be right of the road centre line
            int right = 0, left = 0;
            foreach (var c in Traffic.Cars)
            {
                if (c.piece.turn) continue;
                float roadX = City.RoadC(Mathf.RoundToInt((c.x - City.RoadC(0)) / (City.B + City.RD)));
                float roadZ = City.RoadC(Mathf.RoundToInt((c.z - City.RoadC(0)) / (City.B + City.RD)));
                var rightV = new Vector2(Mathf.Cos(c.h), -Mathf.Sin(c.h));
                float off = c.piece.dx != 0 ? (c.z - roadZ) * rightV.y : (c.x - roadX) * rightV.x;
                if (off > 0) right++; else left++;
            }
            Log("traffic right-lane=" + right + " left-lane=" + left + " (expect left-lane=0)");
            int vans = 0, pickups = 0;
            foreach (var c in Traffic.Cars) { if (c.kind == 1) vans++; else if (c.kind == 2) pickups++; }
            Log($"traffic mix: {Traffic.Cars.Count} vehicles, vans={vans} pickups={pickups} (expect both > 0); left-turn yields so far={FindAnyObjectByType<Traffic>()?.LeftYields} signalling now={FindAnyObjectByType<Traffic>()?.SignallingCars} (expect > 0 once cars move)");
        }

        /// <summary>
        /// Captures what the REAL game camera renders in the normal player loop (culling, GPU Resident Drawer,
        /// STP history and all), by redirecting it into a RenderTexture for a few frames. An earlier version used
        /// a fresh camera + Camera.Render(), which hid a bug where the main camera's GPU occlusion culling dropped
        /// the whole city. Motion blur is off for captures (the test teleports the camera).
        /// </summary>
        IEnumerator Shot(Game game, string name)
        {
            game.SetMotionBlur(false);
            var cam = game.rig.GetComponent<Camera>();
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            // let temporal effects settle at the new size; the RT then holds the last rendered frame
            // (WaitForEndOfFrame never fires in batch mode, so read it on the next frame instead)
            for (int i = 0; i < 4; i++) yield return null;
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            {   // mean of the windscreen area in the driver's view (x 600–1000, y 180–320 from the top)
                float sum = 0; int cnt = 0;
                for (int y = 720 - 320; y < 720 - 180; y += 4) for (int x = 600; x < 1000; x += 4) { var c = tex.GetPixel(x, y); sum += (c.r + c.g + c.b) / 3f; cnt++; }
                lastShotWindscreen = sum / cnt * 255f;
            }
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            Destroy(rt); Destroy(tex);
            Log("shot " + name + " cam=" + cam.transform.position.ToString("F1") + " bus=" + game.bus.transform.position.ToString("F1") +
                " H=" + game.bus.H.ToString("F2"));
        }

        float lastShotWindscreen;
        static void Log(string s) => Debug.Log("[AutoShot] " + s);
    }
}
