using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SariDolmus
{
    /// <summary>
    /// Entry point. Auto-spawns in any scene on Play (no scene wiring needed), builds the overcast
    /// lighting, the city, the bus, traffic, missions and HUD, then drives everything from Update
    /// in a fixed order (same order as frame() in index.html).
    /// </summary>
    public class Game : MonoBehaviour
    {
        public BusController bus;
        public Mission mission;
        public Traffic traffic;
        public Pedestrians pedestrians;
        public Atmosphere atmosphere;
        public RoadDetails roadDetails;
        /// <summary>Real-map mode: the active scene is the OpenStreetMap neighbourhood.</summary>
        public static bool Osm;
        public const string OsmScene = "Huzurevleri", OsmStartRoad = "80. Yıl Caddesi";
        /// <summary>
        /// Map files of the real-map scene (Resources/Map): the whole Huzurevleri neighbourhood (since 0.7.3, OSM
        /// boundary polygon, light bake made for it) and the old ~1 km core of 0.5.0–0.7.2 (other origin; only for
        /// tests and comparisons: -sdOsmMap Huzurevleri; its lighting no longer matches the scene's bake).
        /// </summary>
        public const string FullMapFile = "HuzurevleriTam", CoreMapFile = "Huzurevleri";
        public static string OsmMapFile
        {
            get
            {
                var args = System.Environment.GetCommandLineArgs();
                int i = System.Array.IndexOf(args, "-sdOsmMap");
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : FullMapFile;
            }
        }
        /// <summary>The loaded real map is a polygon map (the whole neighbourhood): traffic and walkers live in a
        /// bubble around the dolmuş, the online channel differs.</summary>
        public static bool OsmBig;
        /// <summary>Phone / tablet interface: on-screen controls, touch menus, no online play, voice or updater
        /// (Android, or a desktop player with -sdTouch). Everything mobile hangs on this one flag.</summary>
        public static bool Mobile => Phone.On;
        public OsmCity osmCity;
        /// <summary>Kurye mode (GameSettings.Mode 1): the courier scooter (VehicleSpec.Moto) delivers parcels from shops
        /// to doors (People/Courier.cs); the dolmuş passengers and stops are off. Fixed for the scene's lifetime.</summary>
        public static bool Courier;
        public Courier courier;   // kurye mode only
        public Windscreen windscreen;
        public Mirrors mirrors;
        public DriverArms arms;
        public TurnSignals signals;
        public MapRoute mapRoute;   // real map only
        public FacadeLife facadeLife;
        VolumeProfile postProfile;
        int finesSeen;
        public CameraRig rig;
        public BusAudio audioFx;
        public bool Started, Paused, MapOpen, ShopOpen;
        public Shop shop;
        public ShopScreen shopScreen;
        int camModeBeforeShop; float shopYaw;
        Light sun;

        public bool IsOver;
        public string OverReason;
        /// <summary>Tests switch this off while they drive across sidewalks on purpose.</summary>
        public bool PedestrianHitEnabled = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoStart()
        {
            Spawn();
            // restarting reloads the scene; spawn again for every load (AfterSceneLoad only fires once)
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, m) => Spawn();
        }

        static void Spawn()
        {
            if (FindAnyObjectByType<Game>() != null) return;
            // the chosen map lives in its own scene: switch first (the scene load spawns the game again)
            string want = GameSettings.MapScene;
            // tests: the scene named by -sdMap (the editor's PlaySnapshots opens it already; a built game switches here)
            var args = System.Environment.GetCommandLineArgs();
            int mi = System.Array.IndexOf(args, "-sdMap");
            string active = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (GameSettings.IsTest) want = mi >= 0 && mi + 1 < args.Length ? args[mi + 1] : active == Intro.BootScene ? "SampleScene" : active;
            // players start in the tiny generated Boot scene: the game's own opening plays while the map loads (Intro)
            if (active == Intro.BootScene && !GameSettings.IsTest && !Intro.Done && Application.CanStreamedLevelBeLoaded(want)) { Intro.Begin(want); return; }
            if (active != want && Application.CanStreamedLevelBeLoaded(want))
            {
                UnityEngine.SceneManagement.SceneManager.LoadScene(want);
                return;
            }
            new GameObject("SariDolmus").AddComponent<Game>();
        }

        /// <summary>Intro: the opening ended without a scene to activate (fallback); build the game now.</summary>
        public static void SpawnAfterIntro() { Intro.Done = true; Spawn(); }

        /// <summary>Reload the scene: rebuilds everything from scratch (statics are reset in Awake).</summary>
        public void Restart()
        {
            Time.timeScale = 1; AudioListener.pause = false; VoiceChat.ResetDuck(); Inp.Auto = default;
            var s = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            UnityEngine.SceneManagement.SceneManager.LoadScene(s.name);
        }

        /// <summary>Settings → Harita: load the chosen map's scene (Spawn builds the game there).</summary>
        public void LoadMap()
        {
            Time.timeScale = 1; AudioListener.pause = false; VoiceChat.ResetDuck(); Inp.Auto = default;
            UnityEngine.SceneManagement.SceneManager.LoadScene(GameSettings.MapScene);
        }

        /// <summary>Pedestrian under the moving bus: knocked down, game over.</summary>
        void CheckPedestrianHit()
        {
            if (!Started || IsOver || !PedestrianHitEnabled || Mathf.Abs(bus.V) < 1.2f) return;
            var t = bus.transform;
            foreach (var p in Person.All)
            {
                if (p == null || p.transform.IsChildOf(t)) continue;        // driver / seated passengers
                var local = t.InverseTransformPoint(p.transform.position);
                var sp = bus.Spec;
                if (Mathf.Abs(local.x) < sp.HitHalfX && local.z > sp.HitRearZ && local.z < sp.HitFrontZ && local.y < 1.2f)
                {
                    p.Fall(p.transform.position - t.position);
                    GameOver("Bir yayaya çarptın.");
                    return;
                }
            }
        }

        public void GameOver(string reason)
        {
            IsOver = true; OverReason = reason;
            bus.InputEnabled = false; bus.Locked = true;
            audioFx.Horn();
            Voice.Play("eyvah", bus.transform.position);
        }

        void Awake()
        {
            Rng.Reset(); StopModel.StopColliders = 0;
            AudioListener.volume = GameSettings.MasterVolume;   // static across scene loads: never start ducked (VoiceChat)
            Traffic.RedLightFines = 0;
            QualityMenu.Init();
            // 60 fps with vsync: drawing faster than the display only burns CPU/GPU (and battery)
            QualitySettings.vSyncCount = Mobile ? 0 : 1;   // phones: only the 60 below counts (vsync 1 would mean 120 on a 120 Hz screen)
            Application.targetFrameRate = 60;
            // builds pause when the window loses focus (saves CPU/GPU); in the editor that froze Play mode
            // whenever the editor window was not focused, so keep running there
            // tests (-sdShots) too: a built game's AutoShot stalled whenever its window lost focus
            Application.runInBackground = Application.isEditor || GameSettings.IsTest;
            bool baked = GameObject.Find(BakedCityName) != null;   // scene saved by CityBake (Faz 1)
            sun = ApplyLighting(baked);

            // real map (OpenStreetMap, docs/HARITA_OSM.md) in its own scene; the made-up grid city elsewhere
            Courier = GameSettings.Courier;
            VehicleSpec.Current = Courier ? VehicleSpec.Moto : VehicleSpec.ById(GameSettings.Vehicle);   // J10 or e-JEST (chosen in the shop); kurye: the scooter
            RoadNet.Current = null;
            Osm = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == OsmScene;
            OsmBig = false;
            OsmCity.PerWindowLights = false;
            if (LazyCells.Instance != null) Destroy(LazyCells.Instance.gameObject);
            LazyCells.Enabled = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sdNoLazy") < 0;   // tests: all cells built
            OsmCity.NoKit = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sdNoKit") >= 0;    // tests: no Blender kits
            LazyCells.KitOff = false;
            var setupClock = System.Diagnostics.Stopwatch.StartNew();
            float mapSeconds = 0;
            if (Osm)
            {
                osmCity = new GameObject("OsmCity").AddComponent<OsmCity>();
                osmCity.transform.SetParent(transform, false);
                string file = OsmMapFile;
                var md = MapData.Load(file);
                if (md == null && file != FullMapFile) { file = FullMapFile; md = MapData.Load(file); }
                OsmBig = md != null && md.IsPolygon;
                osmCity.Build(md);
                mapSeconds = (float)setupClock.Elapsed.TotalSeconds;
                Debug.Log($"[SariDolmus] map: {file} (OpenStreetMap) buildings={osmCity.BuildingPolys.Count} roads={osmCity.Net.Edges.Count} nodes={osmCity.Net.Nodes.Count} polygon={OsmBig} build {mapSeconds:F2} s");
            }
            else
            {
                var city = new GameObject("City").AddComponent<CityBuilder>();
                city.transform.SetParent(transform, false);
                city.Build(emitGeometry: !baked);
            }
            Time.fixedDeltaTime = 1f / 100f;     // stable raycast suspension
            BuildColliders();

            var busGo = new GameObject("Bus");
            busGo.transform.SetParent(transform, false);
            bus = busGo.AddComponent<BusController>();
            if (Osm)
            {
                osmCity.SpawnOn(OsmStartRoad, out var sp, out var sh);
                bus.Init(sp.x, sp.y); bus.Teleport(sp.x, sp.y, sh);
                Debug.Log($"[SariDolmus] spawn: ({sp.x:F1}, {sp.y:F1}) heading {sh * Mathf.Rad2Deg:F0} deg, {osmCity.SpawnClear:F0} m of asphalt straight ahead");
            }
            else bus.Init(City.RoadC(2) + 3.4f, City.RoadC(1) + 8);

            traffic = new GameObject("Traffic").AddComponent<Traffic>();
            traffic.transform.SetParent(transform, false);
            traffic.Build(bus);

            mission = new GameObject("Mission").AddComponent<Mission>();
            mission.transform.SetParent(transform, false);
            mission.Build(bus);
            if (Osm) osmCity.BuildExtras(mission);   // playgrounds, pitches, front-garden walls: after the stops (shelters, kiosks)
            if (Osm) osmCity.BuildParking(new Vector2(bus.X, bus.Z));   // after the stops: their kerbs stay free

            pedestrians = new GameObject("Pedestrians").AddComponent<Pedestrians>();
            pedestrians.transform.SetParent(transform, false);
            // walkers: 70 on the 600 m extract, growing with the map's side up to 2× (the 1 km map: 119); the whole
            // neighbourhood keeps the 1 km map's number, in a bubble around the dolmuş (Pedestrians.Osm.cs)
            pedestrians.Build(traffic, Osm ? Mathf.RoundToInt(70 * Mathf.Clamp((RoadNet.Current != null ? (OsmBig ? 500f : RoadNet.Current.Half) : 300) / 300f, 1f, 2f)) : 40);

            if (!Osm)   // grid-only street dressing (the real map brings its own)
            {
                var furniture = new GameObject("StreetFurniture").AddComponent<StreetFurniture>();
                furniture.transform.SetParent(transform, false);
                furniture.Build();

                roadDetails = new GameObject("RoadDetails").AddComponent<RoadDetails>();   // manholes, patches, puddles
                roadDetails.transform.SetParent(transform, false);
                roadDetails.Build();
            }

            facadeLife = new GameObject("FacadeLife").AddComponent<FacadeLife>();         // shop names, laundry, dishes, geraniums
            facadeLife.transform.SetParent(transform, false);
            facadeLife.Build();
            if (LazyCells.Instance != null)
            {   // polygon map: the detail meshes around the start now, the rest as the camera comes near (LazyCells)
                LazyCells.Instance.transform.SetParent(transform, false);
                LazyCells.Instance.Prime(new Vector2(bus.X, bus.Z));
            }
            BuildObstacleColliders();   // tree trunks, lamp and signal poles (after Traffic: it adds the signal poles)

            var cam = Camera.main;
            if (cam == null) { cam = new GameObject("Main Camera").AddComponent<Camera>(); cam.tag = "MainCamera"; cam.gameObject.AddComponent<AudioListener>(); }
            rig = cam.gameObject.AddComponent<CameraRig>();
            rig.Init(bus);
            var camData = cam.GetUniversalAdditionalCameraData();
            camData.renderPostProcessing = true;
            camData.renderShadows = true;
            // no shader samples the opaque colour copy (_CameraOpaqueTexture): skip that full-screen copy every frame
            camData.requiresColorOption = CameraOverrideOption.Off;
            SetupPostFx();

            audioFx = busGo.AddComponent<BusAudio>();
            audioFx.Init(bus);
            mission.Paid += audioFx.Coins;
            signals = busGo.AddComponent<TurnSignals>(); signals.Init(this, bus);   // Q / E / F indicators
            for (int i = 0; i < Traffic.Cars.Count; i++) BusAudio.AddCarHum(Traffic.Cars[i].g, i);

            gameObject.AddComponent<ReflectionProbeWarmup>();
            atmosphere = gameObject.AddComponent<Atmosphere>();
            atmosphere.Init(this, sun, postProfile);
            if (!bus.Spec.Bike)   // the scooter has no windscreen, cab mirrors or steering wheel (its rider is in the model)
            {
                if (bus.model.body != null) { windscreen = bus.model.gameObject.AddComponent<Windscreen>(); windscreen.Init(bus.model, bus); }   // rain + wipers
                mirrors = Mirrors.Create(this, cam);   // working rear-view and side mirrors (driver's seat only)
                arms = DriverArms.Create(this, bus);   // hands on the wheel in the driver's-seat view
            }
            // distance culling the GPU Resident Drawer does not do itself (fully fogged small stuff, detail distance)
            var far = FarCull.Create(this, cam);
            var cityRoot = Osm ? osmCity.transform : (GameObject.Find(BakedCityName)?.transform ?? transform.Find("City"));
            far.Register(cityRoot); far.Register(facadeLife.transform); far.Register(mission.transform.Find("Duraklar"));   // not the moving ring / arrow
            if (roadDetails != null) far.Register(roadDetails.transform);
            var dressing = transform.Find("StreetFurniture"); if (dressing != null) far.Register(dressing);

            // shop after bus/mission/audio: loads the save (wallet, upgrades) and applies it
            shop = gameObject.AddComponent<Shop>();
            shop.Init(this);
            shopScreen = gameObject.AddComponent<ShopScreen>();
            shopScreen.Init(this, shop, cam);

            if (Osm) { mapRoute = MapRoute.Create(this); mission.Route = mapRoute; }   // GPS route on the map (real road graph)
            if (Courier) { courier = new GameObject("Courier").AddComponent<Courier>(); courier.transform.SetParent(transform, false); courier.Build(this); }
            TouchControls.Attach(this);
            gameObject.AddComponent<Hud>().Init(this);
            if (!Mobile)
            {
                Updater.Create(gameObject);   // checks GitHub for a newer release (installed builds only)
                Online.Create(this);          // other drivers via Supabase Realtime (Settings → Online)
                VoiceChat.Create(this);       // hold V: driver radio over the same channel
            }
            QualityMenu.Apply(cam, motionBlur, filmGrain);
            Debug.Log($"[SariDolmus] setup: {(Osm ? "map " + mapSeconds.ToString("F2") + " s, " : "")}total {setupClock.Elapsed.TotalSeconds:F2} s (Awake), since start {Time.realtimeSinceStartup:F1} s");
            if (StartOnLoad) { StartOnLoad = false; StartGame(); }   // came from the shop's vehicle swap: no start screen
            else rig.BeginIntro(-2.3f);   // start screen: the camera circles the parked van (front-right, door side first)
        }

        public const string BakedCityName = "CityBaked";

        /// <summary>Tests: solid trunks / poles the dolmuş can hit.</summary>
        public int ObstacleColliders;

        /// <summary>
        /// Solid tree trunks and street-lamp / signal poles: the dolmuş used to drive straight through them. Built from
        /// the lists both maps already fill for the chase camera (CityBuilder.TreeCanopies: x, z, crown radius;
        /// vertical CamObstacles segments standing on the ground). Static capsules, no rigidbody.
        /// </summary>
        void BuildObstacleColliders()
        {
            var root = new GameObject("ObstacleColliders").transform;
            root.SetParent(transform, false);
            var pm = new PhysicsMaterial("Trunk") { dynamicFriction = .25f, staticFriction = .25f, bounciness = .05f, frictionCombine = PhysicsMaterialCombine.Minimum };
            void Add(Vector3 at, float r, float h)
            {
                var go = new GameObject("Obstacle");
                go.transform.SetParent(root, false);
                go.transform.position = at + Vector3.up * h / 2;
                var c = go.AddComponent<CapsuleCollider>();
                c.radius = r; c.height = h; c.direction = 1; c.sharedMaterial = pm;
                ObstacleColliders++;
            }
            foreach (var t in CityBuilder.TreeCanopies) Add(new Vector3(t.x, 0, t.y), t.z < 1f ? .22f : .32f, 3.2f);   // trunk, servi thinner
            foreach (var (a, b, _) in CamObstacles.Segments)
                if (a.y < .5f && Mathf.Abs(a.x - b.x) < .01f && Mathf.Abs(a.z - b.z) < .01f && b.y > 2f)   // poles standing on the street
                {
                    // phones: the thin crossing-sign posts (3 m, 0.45 m behind the kerb) are not solid. With a thumb on
                    // a touch wheel the dolmuş brushes the kerb all the time, and a sign post stopped it dead each time
                    if (Phone.On && b.y < 3.05f) continue;
                    Add(new Vector3(a.x, 0, a.z), .15f, Mathf.Min(b.y, 4f));
                }
        }

        /// <summary>Physics world: flat ground + a wall box for every collision rect (blocks/curbs, parked cars, city edge).</summary>
        void BuildColliders()
        {
            var root = new GameObject("Colliders");
            root.transform.SetParent(transform, false);
            var ground = root.AddComponent<BoxCollider>();
            ground.center = new Vector3(0, -.5f, 0);
            ground.size = new Vector3(4000, 1, 4000);
            var asphalt = new PhysicsMaterial("Asphalt") { dynamicFriction = .9f, staticFriction = 1f };
            ground.sharedMaterial = asphalt;
            var wall = new PhysicsMaterial("Wall") { dynamicFriction = .2f, staticFriction = .2f, bounciness = .05f, frictionCombine = PhysicsMaterialCombine.Minimum };
            foreach (var r in City.Rects)
            {
                var go = new GameObject("Wall");
                go.transform.SetParent(root.transform, false);
                var b = go.AddComponent<BoxCollider>();
                float w = Mathf.Min(r.x1 - r.x0, 4000), d = Mathf.Min(r.z1 - r.z0, 4000);
                // city-edge rects are "infinite" (±1e4) on some sides: anchor the finite side, cap the size
                static float Centre(float a0, float a1, float size) =>
                    a0 < -5000 && a1 > 5000 ? 0 : a0 < -5000 ? a1 - size / 2 : a1 > 5000 ? a0 + size / 2 : (a0 + a1) / 2;
                float cx = Centre(r.x0, r.x1, w), cz = Centre(r.z0, r.z1, d);
                b.center = new Vector3(cx, 1.5f, cz);
                b.size = new Vector3(w, 3f, d);
                b.sharedMaterial = wall;
            }
        }

        /// <summary>
        /// Overcast day: soft grey sky, low-contrast sun, linear fog. Also called by CityBake in edit mode so the
        /// baked lighting matches the runtime one. With a baked scene the existing sun/skybox are kept.
        /// </summary>
        public static Light ApplyLighting(bool keepBakedSky = false)
        {
            Light sun = null;
            foreach (var l in FindObjectsByType<Light>())
                if (l.type == LightType.Directional) { sun = l; break; }
            if (sun == null) { sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; }
            if (keepBakedSky && RenderSettings.skybox != null && RenderSettings.skybox.shader.name == "Skybox/Panoramic") return sun;
            sun.color = MatLib.Hex(0xeeeeea);
            sun.intensity = 1.25f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = .7f;
            sun.transform.rotation = Quaternion.Euler(55, -125, 0);

            // Overcast sky: a generated lat-long gradient (the procedural skybox turned the horizon yellow)
            var sky = Shader.Find("Skybox/Panoramic");
            if (sky != null)
            {
                var grad = new Texture2D(4, 256, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                Color zenith = MatLib.Hex(0x9aa6b4), horizon = MatLib.Hex(0xd3d8de), below = MatLib.Hex(0x9a9c9e);
                for (int y = 0; y < 256; y++)
                {
                    float v = y / 255f;                      // 0 = straight down, 0.5 = horizon, 1 = zenith
                    Color c = v < .5f ? Color.Lerp(below, horizon, Mathf.SmoothStep(0, 1, v / .5f))
                                      : Color.Lerp(horizon, zenith, Mathf.Pow((v - .5f) / .5f, .6f));
                    for (int x = 0; x < 4; x++) grad.SetPixel(x, y, c);
                }
                grad.Apply();
                var m = new Material(sky);
                m.SetTexture("_MainTex", grad);
                m.SetFloat("_Exposure", 1f);
                RenderSettings.skybox = m;
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = MatLib.Hex(0xdfe5ec) * 1.1f;
            RenderSettings.ambientEquatorColor = MatLib.Hex(0xb8bec6);
            RenderSettings.ambientGroundColor = MatLib.Hex(0x7a7268);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = MatLib.Hex(0xc4ccd5);
            RenderSettings.fogStartDistance = 90;
            RenderSettings.fogEndDistance = 300;
            RenderSettings.reflectionIntensity = 1f;
            return sun;
        }

        /// <summary>
        /// Faz 0 grade for an overcast day: Neutral tonemapping (so we grade by hand), slightly cool and
        /// desaturated, soft bloom for lamps/emissives, light vignette and grain, and motion blur with
        /// per-object vectors (the bus moves with the camera, so it stays sharp).
        /// Overrides the template's global volume via a higher priority.
        /// </summary>
        MotionBlur motionBlur;
        FilmGrain filmGrain;

        /// <summary>Tests capture single frames from teleported cameras; motion vectors would smear them.</summary>
        public void SetMotionBlur(bool on) { if (motionBlur != null) motionBlur.active = on; }

        void SetupPostFx()
        {
            var go = new GameObject("PostFX");
            go.transform.SetParent(transform, false);
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 50;
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            var tm = p.Add<Tonemapping>(true); tm.mode.Override(TonemappingMode.Neutral);
            var ca = p.Add<ColorAdjustments>(true);
            ca.postExposure.Override(.2f); ca.contrast.Override(12f); ca.saturation.Override(-14f);
            var wb = p.Add<WhiteBalance>(true); wb.temperature.Override(-6f); wb.tint.Override(2f);
            var smh = p.Add<ShadowsMidtonesHighlights>(true);
            smh.shadows.Override(new Vector4(.96f, .98f, 1.04f, 0f));     // cool shadows
            smh.highlights.Override(new Vector4(1.02f, 1.01f, .99f, 0f));  // barely warm highlights
            var bl = p.Add<Bloom>(true); bl.intensity.Override(.25f); bl.threshold.Override(1.05f); bl.scatter.Override(.65f);
            // lens dirt: only shows where bloom is (headlights, lamps, sun) — faint smudges and dust specks
            bl.dirtTexture.Override(LensDirtTexture()); bl.dirtIntensity.Override(1.2f);
            var vg = p.Add<Vignette>(true); vg.intensity.Override(.2f); vg.smoothness.Override(.45f);
            motionBlur = p.Add<MotionBlur>(true);
            motionBlur.mode.Override(MotionBlurMode.CameraAndObjects); motionBlur.intensity.Override(.12f); motionBlur.quality.Override(MotionBlurQuality.Medium);
            motionBlur.clamp.Override(.03f);
            var fg = p.Add<FilmGrain>(true); fg.type.Override(FilmGrainLookup.Thin1); fg.intensity.Override(.12f); fg.response.Override(.8f);
            filmGrain = fg;
            vol.sharedProfile = p;
            postProfile = p;
        }

        /// <summary>
        /// Procedural lens-dirt texture (no Rng: MatLib.Hash): a few large soft smudges, many small dust specks and
        /// a faint streak, stronger towards the edges like a real lens. Black = clean.
        /// </summary>
        static Texture2D LensDirtTexture()
        {
            const int W = 320, H = 180;
            var px = new Color[W * H];
            void Blob(float cx, float cy, float r, float a)
            {
                int x0 = Mathf.Max(0, (int)(cx - r)), x1 = Mathf.Min(W - 1, (int)(cx + r));
                int y0 = Mathf.Max(0, (int)(cy - r)), y1 = Mathf.Min(H - 1, (int)(cy + r));
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / r;
                        if (d >= 1) continue;
                        float k = a * (1 - d * d) * (1 - d * d);
                        px[y * W + x].r += k; px[y * W + x].g += k * .96f; px[y * W + x].b += k * .9f;
                    }
            }
            for (int i = 0; i < 14; i++)   // smudges
                Blob(MatLib.Hash(i, 1, 7101) * W, MatLib.Hash(i, 2, 7101) * H, 18 + 34 * MatLib.Hash(i, 3, 7101), .10f + .12f * MatLib.Hash(i, 4, 7101));
            for (int i = 0; i < 160; i++)  // dust specks
                Blob(MatLib.Hash(i, 1, 7102) * W, MatLib.Hash(i, 2, 7102) * H, 1.2f + 3.5f * MatLib.Hash(i, 3, 7102), .18f + .4f * MatLib.Hash(i, 4, 7102));
            for (int i = 0; i < 40; i++)   // a wiped streak across the upper left
                Blob(40 + i * 4.5f, 40 + i * 1.6f + 6 * Mathf.Sin(i * .4f), 7, .05f);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float ex = (x / (float)W - .5f) * 2, ey = (y / (float)H - .5f) * 2;
                    float edge = .45f + .55f * Mathf.Clamp01(ex * ex + ey * ey);   // cleaner centre
                    var c = px[y * W + x] * edge; c.a = 1; px[y * W + x] = c;
                }
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "LensDirt", wrapMode = TextureWrapMode.Clamp };
            t.SetPixels(px); t.Apply(false, true);
            return t;
        }

        /// <summary>Drive: input on, engine running, the camera glides from the start screen's orbit to behind the van.</summary>
        public void StartGame() { Started = true; IgnitionT = -1; bus.InputEnabled = true; audioFx.EngineCatch(); rig.EndIntro(); }

        /// <summary>
        /// Start screen key (click / Enter / Space): seconds since the key started to turn, -1 = not turning. The key
        /// reaches ON (tell-tales light up) at KeyOnT, START at KeyStartT (the starter cranks), the engine catches after
        /// the crank and the game starts. The Hud draws the key from this clock.
        /// </summary>
        public float IgnitionT = -1;
        public const float KeyOnT = .28f, KeyStartT = .5f;
        bool cranked;
        public float EngineCatchT => KeyStartT + (audioFx != null ? audioFx.CrankSeconds : .9f);
        public void BeginIgnition() { if (Started || IgnitionT >= 0) return; IgnitionT = 0; cranked = false; }

        void TickIgnition()
        {
            if (IgnitionT < 0 || Started) return;
            IgnitionT += Mathf.Min(.05f, Time.unscaledDeltaTime);
            if (!cranked && IgnitionT >= KeyStartT) { cranked = true; audioFx.Crank(); }
            if (IgnitionT >= EngineCatchT) StartGame();
        }

        /// <summary>Tests (PerfBench): the world stands still (timeScale 0) while the HUD keeps drawing as in play.</summary>
        public static bool TestFreeze;
        /// <summary>Tests (PerfBench): skip a system's per-frame update to measure its CPU cost (1 traffic, 2 pedestrians).</summary>
        public static int TestSkip;
        /// <summary>Tests (PerfBench): this frame's main-thread time of the bus + mission, traffic and walker ticks (ms).</summary>
        public static float TestMsBusMission, TestMsTraffic, TestMsPeople;
        static readonly System.Diagnostics.Stopwatch TestClock = System.Diagnostics.Stopwatch.StartNew();
        static readonly double TickMs = 1000.0 / System.Diagnostics.Stopwatch.Frequency;

        /// <summary>Set before reloading the scene to skip the start screen once (vehicle swap in the shop).</summary>
        public static bool StartOnLoad;

        /// <summary>Shop → Araç: switch to another (owned) vehicle. The whole scene is rebuilt around it.</summary>
        public void SwitchVehicle(int id)
        {
            if (id == GameSettings.Vehicle) return;
            GameSettings.Vehicle = id;
            StartOnLoad = Started;
            Restart();
        }

        public void SetPaused(bool v)
        {
            if (!Started) return;
            Paused = v; bus.InputEnabled = !v && !MapOpen;
            AudioListener.pause = v;
            VoiceChat.ResetDuck();   // full volume in the menu; VoiceChat ducks again after resuming if someone talks
        }

        /// <summary>
        /// Shop (B): freezes the game like the map, swaps to a slowly orbiting showroom camera, and on close
        /// reverts any cosmetic that was only being previewed.
        /// </summary>
        public void SetShopOpen(bool v)
        {
            if (v == ShopOpen || !Started || IsOver || (v && (Paused || MapOpen))) return;
            ShopOpen = v; bus.InputEnabled = !v;
            shopScreen.SetVisible(v);
            if (v)
            {
                camModeBeforeShop = rig.mode; rig.mode = CameraRig.Chase; shopYaw = -2.3f;   // front-right three-quarter view (door side)
                rig.FrameShiftDeg = 14f;
            }
            else
            {
                shop.EndPreview();
                rig.mode = camModeBeforeShop; rig.FrameShiftDeg = 0; rig.SetOrbit(0, .58f, 1);
            }
        }

        // ---------- phones ----------
        /// <summary>Android's back key: closes what is on top. Returns true when it did something other than the
        /// usual Esc (which opens / closes the break).</summary>
        bool BackHandled()
        {
            if (!Started) { if (IgnitionT < 0 && !Hud.ClosePage()) Hud.Quit(); return true; }
            if (IsOver) { Restart(); return true; }   // back to the start screen
            return Paused && Hud.ClosePage();
        }

        /// <summary>Phones: the app went to the background (call, home, screen off): come back to the break card, not
        /// into moving traffic.</summary>
        void OnApplicationPause(bool away)
        {
            if (!Mobile || !away || !Started || IsOver || Paused) return;
            if (ShopOpen) return;   // the world is frozen there already
            MapOpen = false; SetPaused(true);
        }

        bool awake;
        /// <summary>The screen stays on while driving (a thumb held still on the gas is no touch event).</summary>
        void KeepAwake(bool on)
        {
            if (on == awake) return;
            awake = on; Screen.sleepTimeout = on ? SleepTimeout.NeverSleep : SleepTimeout.SystemSetting;
        }

        void Update()
        {
            if (Mobile)
            {
                KeepAwake(Started && !Paused && !IsOver);
                if (Inp.BackDown && BackHandled()) return;
            }
            if (Started)
            {
                if (Inp.ShopDown && !Paused && !MapOpen && !IsOver) SetShopOpen(!ShopOpen);
                else if (Inp.MapDown && !Paused && !ShopOpen) { MapOpen = !MapOpen; bus.InputEnabled = !MapOpen; }
                else if (Inp.PauseDown)
                {
                    if (ShopOpen) SetShopOpen(false);
                    else if (MapOpen) { MapOpen = false; bus.InputEnabled = true; }
                    else SetPaused(!Paused);
                }
                bool driving = !Paused && !ShopOpen;
                if (Inp.HornDown && driving) audioFx.Horn();
                if (Inp.AssistDown && driving)
                {
                    BusController.ArcadeAssist = !BusController.ArcadeAssist;
                    Hud.Toast(BusController.ArcadeAssist ? "Arcade yardımı açık" : "Gerçekçi sürüş", urgent: true);
                }
                if (Inp.QualityDown && driving) QualityMenu.Cycle(rig.GetComponent<Camera>(), motionBlur, filmGrain);
                if (IsOver && Inp.AnyStartDown) { Restart(); return; }
            }
            else
            {
                if (Inp.AnyStartDown && Hud.CanStart) BeginIgnition();   // not while typing, and only with a driver name
                TickIgnition();
            }

            CheckPedestrianHit();
            bool frozen = Paused || MapOpen || IsOver || ShopOpen || TestFreeze;
            QualityMenu.Tick(Time.unscaledDeltaTime, Started && !frozen);   // automatic quality watches the frame rate
            Time.timeScale = frozen ? 0 : 1;   // freezes the rigidbody simulation too
            float dt = frozen ? 0 : Mathf.Min(.05f, Time.deltaTime);
            long t0 = TestClock.ElapsedTicks;
            if (Started && !frozen) bus.Tick(dt);
            mission.Tick(dt, Started && !frozen);
            if (courier != null) courier.Tick(dt, Started && !frozen && !IsOver);
            long t1 = TestClock.ElapsedTicks;
            if (!frozen && (TestSkip & 1) == 0) traffic.Tick(dt);
            long t2 = TestClock.ElapsedTicks;
            if (!frozen && (TestSkip & 2) == 0) pedestrians.Tick(dt);
            long t3 = TestClock.ElapsedTicks;
            TestMsBusMission = (float)((t1 - t0) * TickMs); TestMsTraffic = (float)((t2 - t1) * TickMs); TestMsPeople = (float)((t3 - t2) * TickMs);
            while (finesSeen < Traffic.RedLightFines) { finesSeen++; mission.Money -= 50; if (courier != null) courier.Fines++; }
            if (ShopOpen)
            {
                // showroom: slow orbit in real time while the world is frozen
                float udt = Mathf.Min(.05f, Time.unscaledDeltaTime);
                shopYaw += udt * .16f;
                rig.SetOrbit(shopYaw, .3f, .72f);
                rig.Tick(udt, false);
            }
            else rig.Tick(dt, Started && !Paused && !MapOpen);
            mission.SetArrowVisible(!rig.InsideBus);
            bus.model.SetDriverVisible(rig.mode != CameraRig.Interior);   // don't render the driver's own head in the cockpit view
            if (arms != null) arms.SetVisible(rig.mode == CameraRig.Interior);   // ...but his hands on the wheel
            bus.model.SetBoardTextVisible(!rig.InsideBus);                // route board lettering faces the street
            bus.model.SetPassengers(mission.Aboard);
            audioFx.Tick(rig.InsideBus, mission.DoorT, mission.Aboard);
        }
    }
}
