using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SariDolmus
{
    /// <summary>
    /// Time of day (N) and weather (K).
    /// - N: day → sunset → night → full-moon night. Sunset and both nights get their own generated sky (HDR
    ///   lat-long textures for Skybox/Panoramic: horizon glow and sun disc, stars, a glowing moon with a halo); the
    ///   directional light follows (low orange sun / dim night / blue moonlight with shadows). APV indirect is
    ///   scaled with ProbeVolumesOptions.intensityMultiplier (baked lighting is daytime only), street lamps become
    ///   spot lights, a share of apartment windows light up, the dolmuş headlights switch on.
    /// - K: overcast → sunny → rain → snow → windy → storm (rain + wind).
    ///   Sunny: generated blue sky with a sun disc, brighter sun. Rain: stretched particles, audio, wet roads
    ///   (darker, glossy) in ~20 s. Snow: drifting flakes, roads and pavements turn white in ~40 s, leaves frost,
    ///   much less grip (BusController reads `snow`). Wind: trees lean and sway from their trunk base with gusts,
    ///   leaves blow past the camera, rain/snow slant, wind noise. Fog closes in with heavy weather. Pedestrians
    ///   open umbrellas in rain and storms.
    /// - Every change blends: sun, ambient, fog, APV, windows and lamps move from the current look to the target
    ///   (2.5 s on a key press, 25 s for automatic changes); a different sky texture swaps at the darkest point of a
    ///   short exposure dip. Rain and snow fade in and out.
    /// - Seasons (spring/summer/autumn/winter) tint leaves and grass, weight the weather draw and let autumn leaves
    ///   fall even in a light wind. With the settings (GameSettings) time of day, weather and the season advance on
    ///   their own: day → sunset → night or full-moon night, weather drawn per season, a random new season every few
    ///   phases, all with the same smooth transitions.
    /// Asset materials of the baked city are cloned at start, so play mode never edits project assets.
    /// </summary>
    public class Atmosphere : MonoBehaviour
    {
        public enum TimeOfDay { Day, Sunset, Night, FullMoon }
        public enum Weather { Overcast, Rain, Snow, Windy, Storm, Sunny }
        public enum Season { Spring, Summer, Autumn, Winter }
        public TimeOfDay timeOfDay = TimeOfDay.Day;
        public Weather weather = Weather.Overcast;
        public Season season = Season.Summer;
        public float wetness, snow, wind;
        public bool Wet => weather == Weather.Rain || weather == Weather.Storm;
        public bool Snowing => weather == Weather.Snow;

        Game game;
        Light sun;
        float sunBase;
        Material sky;
        Texture dayTex;
        Texture2D sunsetTex, nightTex, moonTex, sunnyTex;
        ProbeVolumesOptions apv;
        ParticleSystem rain, snowFx, leaves;
        AudioSource rainAudio, windAudio;
        readonly List<(Material m, Color col, float smooth, bool grass)> wetMats = new List<(Material, Color, float, bool)>();
        readonly List<(Material m, Color col, bool evergreen)> leafMats = new List<(Material, Color, bool)>();
        readonly List<Material> windowMats = new List<Material>();
        readonly List<Light> lampLights = new List<Light>();
        readonly List<(Transform t, Quaternion rest, int kind, float ph, float f)> trees = new List<(Transform, Quaternion, int, float, float)>();
        Light[] headlights;
        Vector3 windDir = new Vector3(.8f, 0, .6f);
        float fxTimer;

        public static Atmosphere Current;
        /// <summary>Tests: switch the tree sway off to measure its cost.</summary>
        public static bool SwayEnabled = true, LeavesEnabled = true;
        bool lampsOn;
        public bool LampsOn => lampsOn;   // street lamps / headlights are on (dusk and night)
        float lampTimer;

        // light directions: sunset sun low in the west-south-west; the moon 20° up along the north-south street
        // axis (slightly left of the start heading), where the street walls leave the sky open
        static readonly Quaternion DaySun = Quaternion.Euler(55, -125, 0), SunsetSun = Quaternion.Euler(6, -125, 0), MoonLight = Quaternion.Euler(20, 170, 0);

        public void Init(Game g, Light sunLight, VolumeProfile post)
        {
            Current = this;
            game = g; sun = sunLight; sunBase = sun.intensity;
            if (RenderSettings.skybox != null)
            {
                sky = new Material(RenderSettings.skybox); RenderSettings.skybox = sky;
                if (sky.HasProperty("_MainTex")) dayTex = sky.GetTexture("_MainTex");
            }
            apv = post.Add<ProbeVolumesOptions>(true);
            apv.intensityMultiplier.Override(1f);
            CollectMaterials();
            CollectTrees();
            BuildRain();
            BuildSnow();
            BuildLeaves();
            BuildLamps();
            BuildHeadlights();
            // season and weather from the settings (tests: fixed summer, overcast, everything manual)
            var mode = GameSettings.Season;
            season = mode == GameSettings.SeasonMode.Auto ? (Season)Random.Range(0, 4) : (Season)((int)mode - 1);
            leafTint = LeafTint(season); grassTint = GrassTint(season);
            if (GameSettings.AutoWeather) weather = PickWeather(season);
            timeTimer = Phase(TimeLength(timeOfDay)); weatherTimer = Phase(1f); seasonTimer = Phase(5f);
            ApplyWeather(true);
            cur = Target();
            Retarget(0, refreshProbes: false);
            SurfaceMaterials();
        }

        /// <summary>
        /// Real map: every building glass material glows at night and its emission map picks the lit windows
        /// (OsmCity.Glass, per window and the same near and far); balcony glass (9fb6c8) never.
        /// </summary>
        static bool PerWindow(string n) => OsmCity.PerWindowLights && n.Length == 11 && n.StartsWith("Glass") && n != "Glass9fb6c8";   // "Glass" + hex: buildings only (car glass is "Glass")

        void CollectMaterials()
        {
            var cloned = new Dictionary<Material, Material>();
            foreach (var r in FindObjectsByType<MeshRenderer>())
            {
                if (r.GetComponentInParent<BusController>() != null) continue;
                var mats = r.sharedMaterials; bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i]; if (m == null) continue;
                    string n = m.name;
                    bool ground = n.StartsWith("Asphalt") || n.StartsWith("Sidewalk") || n.StartsWith("Grass");   // wet / snow-covered
                    // apartment windows only: skip traffic and parked car bodies (Blender car mesh is named "Body")
                    bool window = n.StartsWith("Glass") && r.GetComponentInParent<Traffic>() == null && r.gameObject.name != "Body";
                    bool leaf = n.StartsWith("Leaf") || n.StartsWith("Frond");
                    if (!ground && !window && !leaf) continue;
                    if (!cloned.TryGetValue(m, out var c))
                    {
                        c = new Material(m) { name = m.name };
                        cloned[m] = c;
                        if (ground) wetMats.Add((c, c.HasProperty("_BaseColor") ? c.GetColor("_BaseColor") : Color.white, c.HasProperty("_Smoothness") ? c.GetFloat("_Smoothness") : .1f, n.StartsWith("Grass")));
                        else if (leaf) leafMats.Add((c, c.HasProperty("_BaseColor") ? c.GetColor("_BaseColor") : Color.white,
                                                     n.Contains("Evergreen") || n.Contains("Cypress") || n.StartsWith("Frond")));   // no autumn colours
                        else if (PerWindow(n)) windowMats.Add(c);
                        else if (!OsmCity.PerWindowLights && MatLib.Hash(windowMats.Count, 3, 11) < .45f) windowMats.Add(c);   // ~45 % of window colours light up at night
                    }
                    mats[i] = c; changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
            // the whole-neighbourhood map builds most detail meshes later, near the camera (LazyCells): clone their
            // materials now too and hand the clones over
            if (LazyCells.Instance != null)
            {
                foreach (var m in LazyCells.Instance.Materials())
                {
                    if (m == null || cloned.ContainsKey(m)) continue;
                    string n = m.name;
                    bool ground = n.StartsWith("Asphalt") || n.StartsWith("Sidewalk") || n.StartsWith("Grass");
                    bool window = n.StartsWith("Glass"), leaf = n.StartsWith("Leaf") || n.StartsWith("Frond");
                    if (!ground && !window && !leaf) continue;
                    var c = new Material(m) { name = m.name };
                    cloned[m] = c;
                    if (ground) wetMats.Add((c, c.HasProperty("_BaseColor") ? c.GetColor("_BaseColor") : Color.white, c.HasProperty("_Smoothness") ? c.GetFloat("_Smoothness") : .1f, n.StartsWith("Grass")));
                    else if (leaf) leafMats.Add((c, c.HasProperty("_BaseColor") ? c.GetColor("_BaseColor") : Color.white, n.Contains("Evergreen") || n.Contains("Cypress") || n.StartsWith("Frond")));
                    else if (PerWindow(n)) windowMats.Add(c);
                    else if (!OsmCity.PerWindowLights && MatLib.Hash(windowMats.Count, 3, 11) < .45f) windowMats.Add(c);
                }
                LazyCells.Remap = m => m != null && cloned.TryGetValue(m, out var c) ? c : m;
            }
            else LazyCells.Remap = null;
        }

        /// <summary>Tree instances (Blender prefabs "Tree_Plane/Cypress/Palm", also inside the baked city) sway from their base.</summary>
        void CollectTrees()
        {
            foreach (var t in FindObjectsByType<Transform>())
            {
                if (!t.name.StartsWith("Tree_") || (t.parent != null && t.parent.name.StartsWith("Tree_"))) continue;
                int kind = t.name.Contains("Cypress") ? 1 : t.name.Contains("Palm") ? 2 : 0;
                int k = trees.Count;
                trees.Add((t, t.localRotation, kind, MatLib.Hash(k, 5, 41) * 6.283f, (kind == 1 ? 1.1f : kind == 2 ? .75f : .55f) * (.85f + MatLib.Hash(k, 6, 41) * .3f)));
            }
            Debug.Log("[SariDolmus] swaying trees: " + trees.Count);
        }

        public int TreeCount => trees.Count;

        readonly List<Renderer> treeRenderers = new List<Renderer>();
        bool treeShadows = true;
        /// <summary>QualityMenu: trees stop casting shadows on Düşük (alpha-clipped leaf shadows are costly).</summary>
        public void SetTreeShadows(bool on)
        {
            if (treeRenderers.Count == 0) foreach (var tr in trees) if (tr.t != null) treeRenderers.AddRange(tr.t.GetComponentsInChildren<Renderer>());
            if (on == treeShadows) return;
            treeShadows = on;
            foreach (var r in treeRenderers) if (r != null) r.shadowCastingMode = on ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            for (int i = 0; i < camHidden.Count; i++) HideTree(camHidden[i].tree, true);   // keep the camera's hidden crowns hidden
        }

        // ---------- crowns in front of the chase camera (2026-12-07) ----------
        // At the start the chase camera sat inside a street tree's crown (half the screen leaves, "00b_hud_driving").
        // A trunk right on the line to the van counts too.
        // Pulling the camera in did not help (the boulevard trees stand right next to the lanes). Instead a crown that
        // the camera is inside of, or that hangs across the line from the camera to the van, is hidden while it does:
        // its renderers switch to "shadows only" (the shade on the road stays), or off when tree shadows are off (Düşük).
        struct Crown { public float x, z, r, y0, y1, tx, tz; public Renderer[] rs; }
        Crown[] crowns;
        readonly List<(int tree, float until)> camHidden = new List<(int, float)>();
        /// <summary>Tests: crowns hidden for the camera right now.</summary>
        public int CameraHiddenTrees => camHidden.Count;

        void BuildCrowns()
        {
            crowns = new Crown[trees.Count];
            for (int i = 0; i < trees.Count; i++)
            {
                var (t, _, kind, _, _) = trees[i];
                if (t == null) continue;
                var rs = t.GetComponentsInChildren<Renderer>();
                if (rs.Length == 0) continue;
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                float h = b.size.y;
                // where the leaves start: palms carry them on top, cypresses almost from the ground
                float k = kind == 2 ? .62f : kind == 1 ? .12f : .3f;
                crowns[i] = new Crown { x = b.center.x, z = b.center.z, r = Mathf.Max(b.extents.x, b.extents.z) * .92f + .3f, y0 = b.min.y + h * k, y1 = b.max.y + .3f, tx = t.position.x, tz = t.position.z, rs = rs };
            }
        }

        void HideTree(int i, bool hide)
        {
            foreach (var r in crowns[i].rs)
            {
                if (r == null) continue;
                if (treeShadows) { r.enabled = true; r.shadowCastingMode = hide ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.On; }
                else { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.enabled = !hide; }
            }
        }

        /// <summary>
        /// Chase / top / shop / start-screen camera at `cam` looking at `focus` (the van): hide every crown the camera is
        /// inside of or that crosses the line between them; show them again ~0.4 s after they are clear. `cam` null:
        /// everything back (cab views).
        /// </summary>
        public void ClearCrowns(Vector3? camPos, Vector3 focus, Vector3 nose = default, Vector3 tail = default)
        {
            int lines = nose != tail ? 3 : 1;   // the van's ends as well: a palm trunk stood in front of its tail on the start screen
            if (crowns == null) { if (trees.Count == 0) return; BuildCrowns(); }
            float now = Time.unscaledTime;
            if (camPos is Vector3 cam)
            {
                float mnx = Mathf.Min(cam.x, focus.x) - 7, mxx = Mathf.Max(cam.x, focus.x) + 7, mnz = Mathf.Min(cam.z, focus.z) - 7, mxz = Mathf.Max(cam.z, focus.z) + 7;
                for (int i = 0; i < crowns.Length; i++)
                {
                    ref var c = ref crowns[i];
                    if (c.rs == null || c.x < mnx || c.x > mxx || c.z < mnz || c.z > mxz) continue;
                    bool hit = false;
                    for (int q = 0; q < 21 * lines && !hit; q++)   // every ~0.6 m: at 1.2 m a trunk slipped between two samples
                    {
                        int line = q / 21, s = q % 21;
                        var p = Vector3.Lerp(cam, line == 0 ? focus : line == 1 ? nose : tail, s / 20f);
                        float pad = s == 0 ? .8f : 0f;   // the lens itself gets a margin (near-plane leaves)
                        if (p.y > c.y1 + pad) continue;
                        // under the crown only the trunk is in the way (a palm trunk standing between the lens and the van)
                        bool low = p.y < c.y0 - pad;
                        float dx = p.x - (low ? c.tx : c.x), dz = p.z - (low ? c.tz : c.z);
                        float rr = low ? (s < 18 ? .7f : 0f) : c.r + pad;
                        hit = dx * dx + dz * dz < rr * rr;
                    }
                    if (!hit) continue;
                    int k = -1; for (int j = 0; j < camHidden.Count; j++) if (camHidden[j].tree == i) { k = j; break; }   // no closure: no garbage
                    if (k >= 0) camHidden[k] = (i, now + .4f);
                    else { camHidden.Add((i, now + .4f)); HideTree(i, true); }
                }
            }
            for (int k = camHidden.Count - 1; k >= 0; k--)
                if (camPos == null || camHidden[k].until < now) { HideTree(camHidden[k].tree, false); camHidden.RemoveAt(k); }
        }
        public void ResetTrees() { foreach (var tr in trees) if (tr.t != null) tr.t.localRotation = tr.rest; treesAtRest = true; }
        /// <summary>Tests: largest current tree tilt in degrees (0 when calm).</summary>
        public float MaxTreeTilt()
        {
            float m = 0;
            foreach (var tr in trees) if (tr.t != null) m = Mathf.Max(m, Quaternion.Angle(tr.t.localRotation, tr.rest));
            return m;
        }

        ParticleSystem Particles(string name, int max, out ParticleSystemRenderer pr)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.loop = true; main.playOnAwake = false; main.maxParticles = max; main.simulationSpace = ParticleSystemSimulationSpace.World;
            // never pause off screen (2026-12-30): an empty world-space system has its bounds at the world origin, and
            // "automatic" culling kept the rain from ever starting unless the origin happened to be in view (it was in
            // the made-up city; on the real map the bus starts ~380 m from it: no rain at all, on every platform)
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            pr = go.GetComponent<ParticleSystemRenderer>();
            pr.shadowCastingMode = ShadowCastingMode.Off;
            var smoke = Fx.Smoke(transform);   // reuse the transparent URP particle material setup
            pr.sharedMaterial = smoke.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            Destroy(smoke.gameObject);
            return ps;
        }

        void BuildRain()
        {
            rain = Particles("Rain", 6000, out var pr);
            var main = rain.main; main.startLifetime = .9f; main.startSpeed = 0; main.startSize = .045f;
            main.startColor = new Color(.82f, .87f, .93f, .55f);
            var em = rain.emission; em.rateOverTime = 4500;
            var sh = rain.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(44, 1, 44);
            var vel = rain.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-1.2f); vel.y = new ParticleSystem.MinMaxCurve(-24f); vel.z = new ParticleSystem.MinMaxCurve(.6f);
            pr.renderMode = ParticleSystemRenderMode.Stretch; pr.velocityScale = .06f; pr.lengthScale = 1.5f;
            if (Phone.On)
            {   // phones (2026-12-30): a drop passing the lens was a thick grey bar across the small screen. Thin, shorter
                // streaks, and none within 5 m of the camera: a ring around it instead of a box ahead of it. Clamping
                // maxParticleSize instead shrank the stretched streaks to dots (no visible rain at all), and 1.6 cm wide
                // streaks fell under one pixel of the low internal resolution (none visible either): 3 cm it is.
                main.startSize = .03f; pr.velocityScale = .05f;
                sh.shapeType = ParticleSystemShapeType.Circle; sh.scale = Vector3.one; sh.rotation = new Vector3(90, 0, 0);
                sh.radius = 22f; sh.radiusThickness = 1f - 5f / 22f; sh.arc = 360f;
            }
            rainAudio = rain.gameObject.AddComponent<AudioSource>();
            rainAudio.clip = NoiseLoop("Rain", 21, .55f, .0015f); rainAudio.loop = true; rainAudio.volume = 0; rainAudio.spatialBlend = 0; rainAudio.Play();
        }

        void BuildSnow()
        {
            snowFx = Particles("Snow", 9000, out var pr);
            var main = snowFx.main; main.startLifetime = 8f; main.startSpeed = 0;
            main.startSize = new ParticleSystem.MinMaxCurve(.06f, .13f);
            main.startColor = new Color(.97f, .98f, 1f, 1f);
            main.prewarm = true;
            // spawn through the whole volume around the camera: a thin spawn layer showed up as a white band
            var em = snowFx.emission; em.rateOverTime = 1100;
            var sh = snowFx.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(50, 18, 50);
            var vel = snowFx.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(.3f); vel.y = new ParticleSystem.MinMaxCurve(-1.5f); vel.z = new ParticleSystem.MinMaxCurve(.2f);
            var noise = snowFx.noise; noise.enabled = true; noise.strength = .6f; noise.frequency = .4f; noise.scrollSpeed = .3f;
            pr.renderMode = ParticleSystemRenderMode.Billboard;
            pr.maxParticleSize = .0075f;   // a flake passing the lens filled the frame with a white band
            // round, soft-edged flakes (2026-12-30): the shared particle material has no texture, every flake was a
            // hard white square. A disc covers ~60 % of its quad, hence the slightly larger sizes above.
            var m = new Material(pr.sharedMaterial) { name = "SnowFlake" };
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", FlakeTexture()); else m.mainTexture = FlakeTexture();
            pr.sharedMaterial = m;
        }

        static Texture2D flakeTex;
        /// <summary>White disc, opaque to 55 % of its radius, fading to nothing at the rim (mip-mapped: far flakes are 2–3 pixels).</summary>
        static Texture2D FlakeTexture()
        {
            if (flakeTex) return flakeTex;
            const int S = 32;
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = (x + .5f) / S * 2 - 1, dy = (y + .5f) / S * 2 - 1;
                    float a = 1f - Mathf.SmoothStep(.55f, .97f, Mathf.Sqrt(dx * dx + dy * dy));
                    px[y * S + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255));
                }
            flakeTex = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = "SnowFlake", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            flakeTex.SetPixels32(px); flakeTex.Apply(true, true);
            return flakeTex;
        }

        void BuildLeaves()
        {
            leaves = Particles("Leaves", 400, out var pr);
            var main = leaves.main; main.startLifetime = 6f; main.startSpeed = 0;
            main.startSize = new ParticleSystem.MinMaxCurve(.08f, .16f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(.55f, .38f, .16f, 1f), new Color(.36f, .48f, .2f, 1f));
            main.startRotation = new ParticleSystem.MinMaxCurve(0, 6.28f);
            var em = leaves.emission; em.rateOverTime = 45;
            var sh = leaves.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(40, 7, 40);
            var vel = leaves.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(6f); vel.y = new ParticleSystem.MinMaxCurve(-.6f); vel.z = new ParticleSystem.MinMaxCurve(4f);
            var noise = leaves.noise; noise.enabled = true; noise.strength = 2f; noise.frequency = .6f;
            var rot = leaves.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
            pr.renderMode = ParticleSystemRenderMode.Billboard;
            pr.maxParticleSize = .02f;
            windAudio = leaves.gameObject.AddComponent<AudioSource>();
            windAudio.clip = NoiseLoop("Wind", 33, .03f, 0); windAudio.loop = true; windAudio.volume = 0; windAudio.spatialBlend = 0; windAudio.Play();
        }

        void BuildLamps()
        {
            var root = new GameObject("StreetLampLights");
            root.transform.SetParent(transform, false);
            foreach (var p in CityBuilder.StreetLamps)
            {
                var go = new GameObject("Lamp");
                go.transform.SetParent(root.transform, false);
                go.transform.SetPositionAndRotation(p, Quaternion.Euler(90, 0, 0));
                var l = go.AddComponent<Light>();
                l.type = LightType.Spot; l.spotAngle = 120; l.innerSpotAngle = 60; l.range = 18; l.intensity = 0;
                l.color = MatLib.Hex(0xffd8a0); l.shadows = LightShadows.None;
                l.enabled = false;
                lampLights.Add(l);
            }
        }

        void BuildHeadlights()
        {
            int lamps = game.bus.Spec.Bike ? 1 : 2;   // the scooter has one headlamp, on the bar cowl
            headlights = new Light[lamps];
            for (int i = 0; i < lamps; i++)
            {
                var go = new GameObject("Headlight");
                go.transform.SetParent(game.bus.model.body, false);
                var hp = game.bus.Spec.Headlight;
                go.transform.localPosition = new Vector3(i == 0 ? -hp.x : hp.x, hp.y - BusModel.BodyPivotY, hp.z);   // VehicleSpec
                if (lamps == 1) { go.transform.SetParent(game.bus.model.handlebar != null ? game.bus.model.handlebar : game.bus.model.body, true); }   // turns with the bars
                go.transform.localRotation = Quaternion.Euler(6, 0, 0);
                var l = go.AddComponent<Light>();
                l.type = LightType.Spot; l.spotAngle = 55; l.innerSpotAngle = 25; l.range = 45; l.intensity = 0;
                l.color = MatLib.Hex(0xfff2dc); l.shadows = i == 0 ? LightShadows.Soft : LightShadows.None;
                l.enabled = false;
                headlights[i] = l;
            }
        }

        // ---------- switching ----------
        public static readonly string[] SeasonNames = { "İlkbahar", "Yaz", "Sonbahar", "Kış" };
        static readonly Weather[] KeyOrder = { Weather.Overcast, Weather.Sunny, Weather.Rain, Weather.Snow, Weather.Windy, Weather.Storm };
        const float ManualBlend = 2.5f, AutoBlend = 25f;

        public void CycleTime() => SetTime((TimeOfDay)(((int)timeOfDay + 1) % 4));
        /// <summary>Key N / tests. `instant` skips the blend (AutoShot captures right after switching).</summary>
        public void SetTime(TimeOfDay t, bool instant = false)
        {
            timeOfDay = t; timeTimer = Phase(TimeLength(t));
            Retarget(instant ? 0 : ManualBlend);   // no on-screen text: the sky itself shows the change
        }
        public void CycleWeather() => SetWeather(KeyOrder[(System.Array.IndexOf(KeyOrder, weather) + 1) % KeyOrder.Length]);
        /// <summary>Old API (tests): rain on/off.</summary>
        public void ToggleRain() => SetWeather(weather == Weather.Rain ? Weather.Overcast : Weather.Rain, true);
        public void SetWeather(Weather w, bool instant = false)
        {
            weather = w; weatherTimer = Phase(1f);
            ApplyWeather(instant); Retarget(instant ? 0 : ManualBlend);
        }
        public void SetSeason(Season s, bool instant = false)
        {
            season = s; seasonTimer = Phase(5f);
            if (instant) { leafTint = LeafTint(s); grassTint = GrassTint(s); SurfaceMaterials(); }
            // no toast: the season should just drift in (user request); the Settings page shows the current one
        }

        /// <summary>Settings changed in the menu: a fixed season applies right away (with the usual tint fade).</summary>
        public void OnSettingsChanged()
        {
            var mode = GameSettings.Season;
            if (mode != GameSettings.SeasonMode.Auto && (int)mode - 1 != (int)season) SetSeason((Season)((int)mode - 1));
            timeTimer = Mathf.Min(timeTimer, Phase(TimeLength(timeOfDay))); weatherTimer = Mathf.Min(weatherTimer, Phase(1f));
        }

        float fogStartTarget = 90, fogEndTarget = 300;
        float rainAmt, snowAmt;
        /// <summary>Falling rain / snow right now (0..1, fades in and out); Windscreen reads it.</summary>
        public float RainAmount => rainAmt;
        public float SnowAmount => snowAmt;

        void ApplyWeather(bool instant)
        {
            bool wet = Wet;
            foreach (var p in Person.All) if (p != null) p.SetUmbrella(wet);
            // visibility closes in with heavy weather, opens up on a sunny day
            fogStartTarget = 90; fogEndTarget = 300;
            if (weather == Weather.Rain) { fogStartTarget = 70; fogEndTarget = 230; }
            else if (weather == Weather.Snow) { fogStartTarget = 35; fogEndTarget = 150; }
            else if (weather == Weather.Storm) { fogStartTarget = 50; fogEndTarget = 185; }
            else if (weather == Weather.Sunny) { fogStartTarget = 120; fogEndTarget = 420; }
            if (instant)
            {
                RenderSettings.fogStartDistance = fogStartTarget; RenderSettings.fogEndDistance = fogEndTarget;
                rainAmt = wet ? 1 : 0; snowAmt = Snowing ? 1 : 0;
            }
        }

        // ---------- look (lighting state) and blending ----------
        struct Look
        {
            public float sunI, apv, windows, lamps, skyExp;
            public Color sunC, ambSky, ambEq, ambGround, fog;
            public Quaternion sunR;
            public static Look Lerp(Look a, Look b, float t) => new Look
            {
                sunI = Mathf.Lerp(a.sunI, b.sunI, t), apv = Mathf.Lerp(a.apv, b.apv, t), windows = Mathf.Lerp(a.windows, b.windows, t),
                lamps = Mathf.Lerp(a.lamps, b.lamps, t), skyExp = Mathf.Lerp(a.skyExp, b.skyExp, t),
                sunC = Color.Lerp(a.sunC, b.sunC, t), ambSky = Color.Lerp(a.ambSky, b.ambSky, t), ambEq = Color.Lerp(a.ambEq, b.ambEq, t),
                ambGround = Color.Lerp(a.ambGround, b.ambGround, t), fog = Color.Lerp(a.fog, b.fog, t), sunR = Quaternion.Slerp(a.sunR, b.sunR, t),
            };
        }

        Look cur, from, to;
        float blendT = 1, blendDur = 1, giTimer, lastWindows = -1;
        Texture skyTo;
        bool skyPending, skyDip;

        /// <summary>Target lighting for the current time of day, modified by the weather.</summary>
        Look Target()
        {
            var t = timeOfDay;
            bool night = t == TimeOfDay.Night, moon = t == TimeOfDay.FullMoon, sunset = t == TimeOfDay.Sunset, dark = night || moon;
            var L = new Look
            {
                sunI = sunBase * (night ? .04f : moon ? .22f : sunset ? .6f : 1f),
                sunC = night ? MatLib.Hex(0x9fb3ff) : moon ? MatLib.Hex(0xaec4ff) : sunset ? MatLib.Hex(0xff9a50) : MatLib.Hex(0xeeeeea),
                sunR = moon ? MoonLight : sunset ? SunsetSun : DaySun,
                apv = night ? .07f : moon ? .16f : sunset ? .55f : 1f,
                ambSky = night ? MatLib.Hex(0x0c1020) : moon ? MatLib.Hex(0x1e2a40) : sunset ? MatLib.Hex(0x8a7290) : MatLib.Hex(0xdfe5ec) * 1.1f,
                ambEq = night ? MatLib.Hex(0x0a0c12) : moon ? MatLib.Hex(0x161c28) : sunset ? MatLib.Hex(0x9a6a58) : MatLib.Hex(0xb8bec6),
                ambGround = dark ? MatLib.Hex(0x050505) : sunset ? MatLib.Hex(0x4a3a34) : MatLib.Hex(0x7a7268),
                fog = night ? MatLib.Hex(0x10141c) : moon ? MatLib.Hex(0x1a2232) : sunset ? MatLib.Hex(0xc0907c) : MatLib.Hex(0xc4ccd5),
                windows = dark ? 1.4f : sunset ? .5f : 0,
                lamps = dark ? 1f : sunset ? .45f : 0,
                skyExp = 1,
            };
            // clouds dim the light, a clear sky brightens it
            float k = weather == Weather.Sunny ? 1.45f : weather == Weather.Rain ? .65f : weather == Weather.Storm ? .45f : weather == Weather.Snow ? .8f : 1f;
            L.sunI *= dark ? Mathf.Min(1, k) : k;
            float a = weather == Weather.Sunny ? 1.08f : weather == Weather.Rain ? .85f : weather == Weather.Storm ? .7f : 1f;
            L.ambSky *= a; L.ambEq *= a; L.apv *= a;
            if (!dark && !sunset)
            {
                if (weather == Weather.Sunny) { L.ambSky = MatLib.Hex(0xe6eefc) * 1.15f; L.fog = MatLib.Hex(0xc9d7e6); L.sunC = MatLib.Hex(0xfff6e6); }
                else if (weather == Weather.Rain) L.fog = MatLib.Hex(0xaab3bd);
                else if (weather == Weather.Storm) { L.fog = MatLib.Hex(0x8f98a3); L.skyExp = .75f; }
                else if (weather == Weather.Snow) L.fog = MatLib.Hex(0xd9dee5);
            }
            if ((dark || sunset) && (Wet || Snowing)) L.skyExp = .5f;   // clouds hide the stars / the glow
            return L;
        }

        Texture SkyFor()
        {
            switch (timeOfDay)
            {
                case TimeOfDay.Sunset: return sunsetTex != null ? sunsetTex : (sunsetTex = SkyTexture(SunsetSky));
                case TimeOfDay.Night: return nightTex != null ? nightTex : (nightTex = SkyTexture(NightSky));
                case TimeOfDay.FullMoon: return moonTex != null ? moonTex : (moonTex = SkyTexture(MoonSky));
                default: return weather == Weather.Sunny ? (sunnyTex != null ? sunnyTex : (sunnyTex = SkyTexture(SunnySky))) : dayTex;
            }
        }

        /// <summary>Start blending from the current look to the target (dur 0 = apply now).</summary>
        void Retarget(float dur, bool refreshProbes = true)
        {
            from = cur; to = Target();
            skyTo = SkyFor();
            skyPending = sky != null && skyTo != null && sky.GetTexture("_MainTex") != skyTo;
            skyDip = skyPending;
            if (sky != null && sky.HasProperty("_Tint")) sky.SetColor("_Tint", MatLib.Hex(0x808080));
            blendDur = Mathf.Max(.01f, dur); blendT = 0;
            if (dur <= 0)
            {
                blendT = 1; cur = to;
                if (skyPending) { sky.SetTexture("_MainTex", skyTo); skyPending = false; }
                ApplyLook(cur, 1);
                FinishBlend(refreshProbes);
            }
        }

        void StepBlend(float dt)
        {
            if (blendT >= 1) return;
            blendT = Mathf.Min(1, blendT + dt / blendDur);
            cur = Look.Lerp(from, to, Mathf.SmoothStep(0, 1, blendT));
            float dip = 1;
            if (skyDip)
            {
                dip = 1 - .6f * Mathf.Sin(blendT * Mathf.PI);                      // fade the sky down and up again
                if (skyPending && blendT >= .5f) { sky.SetTexture("_MainTex", skyTo); skyPending = false; }   // swap at the dimmest point
            }
            ApplyLook(cur, dip);
            giTimer -= dt;
            if (giTimer <= 0) { giTimer = .5f; DynamicGI.UpdateEnvironment(); }
            if (blendT >= 1) FinishBlend(true);
        }

        void ApplyLook(Look L, float skyDipK)
        {
            sun.intensity = L.sunI; sun.color = L.sunC; sun.transform.rotation = L.sunR;
            if (sky != null) sky.SetFloat("_Exposure", L.skyExp * skyDipK);
            apv.intensityMultiplier.Override(L.apv);
            RenderSettings.ambientSkyColor = L.ambSky; RenderSettings.ambientEquatorColor = L.ambEq; RenderSettings.ambientGroundColor = L.ambGround;
            RenderSettings.fogColor = L.fog;
            lampsOn = L.lamps > .05f;
            foreach (var l in lampLights) l.intensity = 7f * L.lamps;                // enabled by distance in Update
            foreach (var l in headlights) { l.enabled = lampsOn; l.intensity = 18f * L.lamps; }
            if (game != null && game.bus != null && game.bus.model != null) game.bus.model.SetNightGlow(L.lamps);   // dashboard backlight
            if (Mathf.Abs(L.windows - lastWindows) > .01f)
            {
                lastWindows = L.windows;
                foreach (var m in windowMats) MatLib.SetEmission(m, MatLib.Hex(0xffc98a) * L.windows);
            }
        }

        void FinishBlend(bool refreshProbes)
        {
            sun.shadows = timeOfDay == TimeOfDay.Night ? LightShadows.None : LightShadows.Soft;
            DynamicGI.UpdateEnvironment();
            if (refreshProbes) GetComponent<ReflectionProbeWarmup>()?.Refresh();   // street reflections follow the sky
        }

        // ---------- automatic time / weather / season ----------
        float timeTimer, weatherTimer, seasonTimer;

        static float Phase(float mult) => GameSettings.PhaseSeconds * mult * Random.Range(.8f, 1.25f);
        /// <summary>Relative lengths: a long day, a short sunset, a medium night.</summary>
        static float TimeLength(TimeOfDay t) => t == TimeOfDay.Day ? 2f : t == TimeOfDay.Sunset ? .6f : 1.2f;

        void AutoTick(float dt)
        {
            if (!game.Started || game.IsOver) return;
            if (GameSettings.AutoTime && (timeTimer -= dt) <= 0)
            {
                var next = timeOfDay == TimeOfDay.Day ? TimeOfDay.Sunset
                         : timeOfDay == TimeOfDay.Sunset ? (Random.value < .3f ? TimeOfDay.FullMoon : TimeOfDay.Night) : TimeOfDay.Day;
                timeOfDay = next; timeTimer = Phase(TimeLength(next));
                Retarget(AutoBlend);
            }
            var mode = GameSettings.Season;
            if (mode != GameSettings.SeasonMode.Auto)
            {
                if ((int)mode - 1 != (int)season) SetSeason((Season)((int)mode - 1));
            }
            else if ((seasonTimer -= dt) <= 0)
            {
                var s = (Season)((int)(season + 1 + Random.Range(0, 3)) % 4);   // any other season
                SetSeason(s);
                weatherTimer = Mathf.Min(weatherTimer, 10f);                      // let the weather follow soon
            }
            if (GameSettings.AutoWeather && (weatherTimer -= dt) <= 0)
            {
                weatherTimer = Phase(1f);
                var w = PickWeather(season);
                if (w != weather) { weather = w; ApplyWeather(false); Retarget(AutoBlend); }
            }
        }

        static Weather PickWeather(Season s)
        {
            float r = Random.value;
            switch (s)
            {
                case Season.Spring: return r < .3f ? Weather.Overcast : r < .55f ? Weather.Sunny : r < .85f ? Weather.Rain : Weather.Windy;
                case Season.Summer: return r < .55f ? Weather.Sunny : r < .8f ? Weather.Overcast : r < .92f ? Weather.Windy : Weather.Storm;
                case Season.Autumn: return r < .3f ? Weather.Overcast : r < .55f ? Weather.Rain : r < .8f ? Weather.Windy : r < .9f ? Weather.Storm : Weather.Sunny;
                default: return r < .45f ? Weather.Snow : r < .8f ? Weather.Overcast : r < .9f ? Weather.Windy : Weather.Sunny;
            }
        }

        // ---------- season tints (multiplied into the leaf / grass materials) ----------
        Color leafTint = Color.white, grassTint = Color.white;
        static Color LeafTint(Season s) => s == Season.Spring ? new Color(.95f, 1.12f, .85f) : s == Season.Summer ? Color.white
                                          : s == Season.Autumn ? new Color(1.75f, 1f, .35f) : new Color(.85f, .78f, .62f);
        static Color GrassTint(Season s) => s == Season.Spring ? new Color(.95f, 1.1f, .9f) : s == Season.Summer ? new Color(1.1f, 1.02f, .8f)
                                           : s == Season.Autumn ? new Color(1.2f, .95f, .55f) : new Color(.85f, .85f, .72f);
        static Color Toward(Color a, Color b, float d) => new Color(Mathf.MoveTowards(a.r, b.r, d), Mathf.MoveTowards(a.g, b.g, d), Mathf.MoveTowards(a.b, b.b, d), 1);

        // ---------- generated skies (HDR lat-long for Skybox/Panoramic, values are linear) ----------
        delegate Color SkyFn(Vector3 dir, int x, int y);

        /// <summary>Unity's panoramic mapping: u = 0.5 - atan2(z, x) / 2π, v = 1 - acos(y) / π.</summary>
        static Texture2D SkyTexture(SkyFn f)
        {
            const int W = 1024, H = 512;
            var tex = new Texture2D(W, H, TextureFormat.RGBAHalf, false) { wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, name = "GeneratedSky" };
            var px = new Color[W * H];
            for (int y = 0; y < H; y++)
            {
                float lat = (1 - (y + .5f) / H) * Mathf.PI, sl = Mathf.Sin(lat), cl = Mathf.Cos(lat);
                for (int x = 0; x < W; x++)
                {
                    float lon = (.5f - (x + .5f) / W) * 2 * Mathf.PI;
                    px[y * W + x] = f(new Vector3(sl * Mathf.Cos(lon), cl, sl * Mathf.Sin(lon)), x, y);
                }
            }
            tex.SetPixels(px); tex.Apply(false, true);
            return tex;
        }

        static Color Lin(int hex) => MatLib.Hex(hex).linear;

        static Color Gradient(Vector3 d, Color below, Color horizon, Color zenith)
        {
            float e = d.y;
            return e < 0 ? Color.Lerp(horizon, below, Mathf.SmoothStep(0, 1, -e / .25f)) : Color.Lerp(horizon, zenith, Mathf.Pow(e, .45f));
        }

        static Color Stars(Vector3 d, int x, int y, float threshold, float gain)
        {
            if (d.y < .04f) return Color.clear;
            float h = MatLib.Hash(x, y, 99);
            if (h < threshold) return Color.clear;
            float b = (h - threshold) / (1 - threshold);
            return new Color(.9f, .93f, 1f) * (.15f + b * .7f) * gain * Mathf.Clamp01((d.y - .04f) * 6);   // under the bloom threshold
        }

        static Color SunsetSky(Vector3 d, int x, int y)
        {
            var toSun = -(SunsetSun * Vector3.forward);
            var hs = new Vector2(toSun.x, toSun.z).normalized;
            var hd = new Vector2(d.x, d.z); float hl = hd.magnitude;
            float az = hl > 1e-4f ? Mathf.Max(0, Vector2.Dot(hd / hl, hs)) : 0;
            Color horizon = Color.Lerp(Lin(0xb48a9c), Lin(0xff8436), az * az);
            Color c = Gradient(d, Lin(0x4a3c3c), horizon, Lin(0x34497a));
            float ang = Mathf.Acos(Mathf.Clamp(Vector3.Dot(d, toSun), -1, 1)) * Mathf.Rad2Deg;
            c += Lin(0xff9a40) * Mathf.Exp(-ang / 9f) * .9f;                       // glow around the sun
            if (ang < 1.6f) c = Lin(0xfff0c8) * 7f;                                  // sun disc (blooms)
            return c;
        }

        /// <summary>Clear summer day: deep blue zenith, pale hazy horizon, the sun disc where the day sun stands.</summary>
        static Color SunnySky(Vector3 d, int x, int y)
        {
            var toSun = -(DaySun * Vector3.forward);
            Color c = Gradient(d, Lin(0x9a9c9e), Lin(0xd6e4f0), Lin(0x4a86d0));
            float ang = Mathf.Acos(Mathf.Clamp(Vector3.Dot(d, toSun), -1, 1)) * Mathf.Rad2Deg;
            c += Lin(0xfff4dc) * Mathf.Exp(-ang / 12f) * .5f;                      // bright haze around the sun
            if (ang < 1.4f) c = Lin(0xfffbf0) * 9f;                                  // sun disc (blooms)
            return c;
        }

        static Color NightSky(Vector3 d, int x, int y)
            => Gradient(d, Lin(0x07080a), Lin(0x1a2030), Lin(0x05081a)) + Stars(d, x, y, .9972f, 1f);

        static Color MoonSky(Vector3 d, int x, int y)
        {
            var toMoon = -(MoonLight * Vector3.forward);
            Color c = Gradient(d, Lin(0x0a0c10), Lin(0x2a3246), Lin(0x0e1630)) + Stars(d, x, y, .9988f, .7f);
            float ang = Mathf.Acos(Mathf.Clamp(Vector3.Dot(d, toMoon), -1, 1)) * Mathf.Rad2Deg;
            c += Lin(0x9fb6e0) * Mathf.Exp(-ang / 5f) * .35f;                      // halo
            const float R = 2.2f;
            if (ang < R + .4f)
            {
                // maria: a few soft darker patches across the disc; the rim is anti-aliased (≈ 3 texels per degree)
                float mare = Mathf.PerlinNoise(d.x * 60f + 7, d.y * 60f + 3) * .35f + Mathf.PerlinNoise(d.z * 140f, d.y * 140f) * .15f;
                float limb = Mathf.Sqrt(Mathf.Max(0, 1 - Mathf.Pow(Mathf.Min(ang, R) / R, 2)));
                float cover = Mathf.SmoothStep(1, 0, (ang - (R - .4f)) / .8f);
                c = Color.Lerp(c, Lin(0xf2efe4) * (2.2f - mare * 1.4f) * (.75f + .25f * limb), cover);
            }
            return c;
        }

        // ---------- per frame ----------
        void Update()
        {
            float dt = Time.deltaTime;
            if (game.Started && !game.Paused && !game.ShopOpen)
            {
                if (Inp.TimeOfDayDown) CycleTime();
                if (Inp.RainDown) CycleWeather();
            }
            AutoTick(dt);
            StepBlend(dt);
            RenderSettings.fogStartDistance = Mathf.MoveTowards(RenderSettings.fogStartDistance, fogStartTarget, dt * 12f);
            // never past the camera's far plane (lower quality levels shorten it): objects would pop instead of fading
            float fogEnd = Mathf.Min(fogEndTarget, game.rig.GetComponent<Camera>().farClipPlane - 10f);
            RenderSettings.fogEndDistance = Mathf.MoveTowards(RenderSettings.fogEndDistance, fogEnd, dt * 30f);
            // season tints fade over ~25 s
            var lt = LeafTint(season); var gt = GrassTint(season);
            if (leafTint != lt || grassTint != gt)
            {
                leafTint = Toward(leafTint, lt, dt / 25f); grassTint = Toward(grassTint, gt, dt / 25f);
                tintDirty = true;
            }
            var cam = game.rig.transform;
            // street lamp lights only near the camera (QualityMenu radius); checked twice a second
            lampTimer -= dt;
            if (lampTimer <= 0)
            {
                lampTimer = .5f;
                float r2 = QualityMenu.LampLightRadius * QualityMenu.LampLightRadius;
                foreach (var l in lampLights) l.enabled = lampsOn && (l.transform.position - cam.position).sqrMagnitude < r2;
            }

            // wind: target per weather, slow direction drift, Perlin gusts
            float target = weather == Weather.Windy ? 1f : weather == Weather.Storm ? 1.25f : weather == Weather.Rain ? .3f : weather == Weather.Snow ? .25f : .12f;
            wind = Mathf.MoveTowards(wind, target, dt * .35f);
            float t = Time.time;
            float dirA = (35f + (Mathf.PerlinNoise(t * .02f, 1.7f) - .5f) * 70f) * Mathf.Deg2Rad;
            windDir = new Vector3(Mathf.Sin(dirA), 0, Mathf.Cos(dirA));
            float gust = wind * (.55f + .9f * Mathf.PerlinNoise(t * .25f, 3.1f));
            if (SwayEnabled) SwayTrees(t, gust, cam.position);

            // precipitation and leaves follow the camera; slant with the wind (module values refreshed 5×/s)
            rain.transform.position = cam.position + Vector3.up * 14f + (Phone.On ? Vector3.zero : cam.forward * 6f);
            snowFx.transform.position = cam.position + Vector3.up * 4f + cam.forward * 4f - windDir * gust * 6f;
            leaves.transform.position = cam.position + Vector3.up * 3.5f + cam.forward * 4f - windDir * 12f;
            // rain and snow fade in / out over ~6 s; autumn drops leaves even in a light breeze
            rainAmt = Mathf.MoveTowards(rainAmt, Wet ? 1 : 0, dt / 6f);
            snowAmt = Mathf.MoveTowards(snowAmt, Snowing ? 1 : 0, dt / 6f);
            bool fall = season == Season.Autumn && gust > .1f;
            Run(rain, rainAmt > .01f);
            Run(snowFx, snowAmt > .01f);
            Run(leaves, LeavesEnabled && !Snowing && (gust > .55f || fall));
            fxTimer -= dt;
            if (fxTimer <= 0)
            {
                fxTimer = .2f;
                var re = rain.emission; re.rateOverTime = 4500f * rainAmt * (weather == Weather.Storm ? 1.3f : 1f);
                // unlit drops glared white at night: dimmer when the scene is dark (cur.apv: 1 by day, .07 at night)
                var rm = rain.main; rm.startColor = new Color(.82f, .87f, .93f, .55f * Mathf.Lerp(.4f, 1f, cur.apv));
                var se = snowFx.emission; se.rateOverTime = 1100f * snowAmt;
                var le = leaves.emission; le.rateOverTime = gust > .55f ? 45f : 14f;
                var rv = rain.velocityOverLifetime; rv.x = new ParticleSystem.MinMaxCurve(windDir.x * gust * 7f); rv.z = new ParticleSystem.MinMaxCurve(windDir.z * gust * 7f);
                var sv = snowFx.velocityOverLifetime; sv.x = new ParticleSystem.MinMaxCurve(windDir.x * gust * 3f); sv.z = new ParticleSystem.MinMaxCurve(windDir.z * gust * 3f);
                var lv = leaves.velocityOverLifetime; lv.x = new ParticleSystem.MinMaxCurve(windDir.x * gust * 9f); lv.z = new ParticleSystem.MinMaxCurve(windDir.z * gust * 9f);
            }
            bool inside = game.rig.InsideBus;
            rainAudio.volume = Mathf.MoveTowards(rainAudio.volume, rainAmt * (inside ? .5f : .3f) * (weather == Weather.Storm ? 1.3f : 1f), dt * .3f);
            // Until 1.0.1 this was 0.45 outside (0.18 in the cab) whatever the ambience setting: in windy weather a steady
            // -26 dBFS of noise, 16 dB over the city hum and louder than everything but the engine (Zeynel on the phone,
            // 2026-12-30: "arkadaki rüzgar sesi çok rahatsız ediyor"). Now a third of that at the default 60 % ambience,
            // and it follows the "Ortam sesi" slider down to silence.
            windAudio.volume = Mathf.MoveTowards(windAudio.volume, Mathf.Clamp01(gust - .2f) * (inside ? .1f : .25f) * GameSettings.AmbienceVolume, dt * .5f);
            windAudio.pitch = .8f + gust * .35f;

            // road surface: wet in 20 s / dry in 60 s; snow settles in 40 s / melts in 120 s
            float before = wetness + snow;
            wetness = Mathf.MoveTowards(wetness, Wet ? 1 : 0, dt / (Wet ? 20f : 60f));
            snow = Mathf.MoveTowards(snow, Snowing ? 1 : 0, dt / (Snowing ? 40f : 120f));
            if (tintDirty || Mathf.Abs(wetness + snow - before) > 1e-4f || Time.frameCount % 120 == 0) { SurfaceMaterials(); tintDirty = false; }
        }

        bool tintDirty;

        static void Run(ParticleSystem ps, bool on)
        {
            if (on && !ps.isPlaying) ps.Play();
            if (!on && ps.isPlaying) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        // the ground tint multiplies a grey texture, so lerping it towards white changes nothing; snow pushes the
        // tint well above 1 (cool white) instead
        static readonly Color SnowGain = new Color(2.6f, 2.7f, 2.9f);
        // the grass texture is green: per-channel gains that bring it to a cool white instead of neon green
        static readonly Color GrassSnowGain = new Color(2.7f, 2.1f, 3.1f);   // stronger red/blue turned shaded snow pink

        /// <summary>Smoothness of soaked ground. Phones render ~720p and upscale: at .82 the asphalt's normal map broke
        /// every light into white glitter (the wet road looked like crumpled foil, worst at night).</summary>
        static float WetSmooth => Phone.On ? .62f : .82f;

        void SurfaceMaterials()
        {
            float s = Mathf.SmoothStep(0, 1, snow);
            foreach (var (m, col, smooth, grass) in wetMats)
            {
                var b = grass ? new Color(col.r * grassTint.r, col.g * grassTint.g, col.b * grassTint.b, col.a) : col;   // season
                var c = Color.Lerp(b, b * (grass ? .8f : .55f), wetness);
                var g = grass ? GrassSnowGain : SnowGain;
                MatLib.SetColor(m, Color.Lerp(c, new Color(c.r * g.r, c.g * g.g, c.b * g.b, c.a), s));
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", Mathf.Lerp(Mathf.Lerp(smooth, WetSmooth, wetness), .3f, s));
            }
            foreach (var (m, col, evergreen) in leafMats)
            {
                var tint = evergreen ? Color.white : leafTint;   // pines, turunç, cypress, palms keep their green
                var b = new Color(col.r * tint.r, col.g * tint.g, col.b * tint.b, col.a);   // season colour
                MatLib.SetColor(m, Color.Lerp(b, new Color(b.r * 1.9f, b.g * 1.9f, b.b * 2.1f, b.a), s * .6f));   // frosted leaves
            }
        }

        // cost control (moving ~120 tree instances every frame cost ~10 ms in AutoShot): still when calm, only
        // within 90 m of the camera, half of the trees per frame
        bool treesAtRest = true;

        /// <summary>Trees lean downwind from the trunk base and sway; cypresses whip faster, palms lean the most.</summary>
        void SwayTrees(float t, float gust, Vector3 cam)
        {
            if (gust < .2f)
            {
                if (!treesAtRest) { foreach (var tr in trees) if (tr.t != null) tr.t.localRotation = tr.rest; treesAtRest = true; }
                return;
            }
            treesAtRest = false;
            var axis = new Vector3(windDir.z, 0, -windDir.x);   // tilts the top towards windDir
            int half = Time.frameCount & 1;
            for (int i = half; i < trees.Count; i += 2)
            {
                var (tr, rest, kind, ph, f) = trees[i];
                if (tr == null) continue;
                var p = tr.position;
                if ((p.x - cam.x) * (p.x - cam.x) + (p.z - cam.z) * (p.z - cam.z) > 90f * 90f) continue;
                float amp = kind == 1 ? 3.2f : kind == 2 ? 4.5f : 2.4f;
                float lean = gust * amp * (.6f + .4f * Mathf.Sin(t * f * 3.1f + ph));
                float flutter = gust * amp * .22f * Mathf.Sin(t * f * 9.7f + ph * 2f);
                tr.localRotation = Quaternion.AngleAxis(lean + flutter, axis) * rest;
            }
        }

        /// <summary>3 s of filtered noise (rain: with drops) that loops without a seam: its end is cross-faded into its own
        /// start (equal power). Until 1.0.1 both ends faded to silence, a dip every 3 s that made the wind pulse.</summary>
        static AudioClip NoiseLoop(string name, int seed, float smooth, float drops)
        {
            int rate = 44100, n = rate * 3, fade = rate / 4; var g = new float[n + fade]; var rnd = new System.Random(seed); float lp = 0, lp2 = 0;
            for (int i = 0; i < g.Length; i++)
            {
                float w = (float)rnd.NextDouble() - .5f;
                lp += (w - lp) * smooth;
                lp2 += (lp - lp2) * smooth;
                float drop = drops > 0 && rnd.NextDouble() < drops ? ((float)rnd.NextDouble() - .5f) * 1.4f : 0;
                g[i] = (drops > 0 ? lp * .5f + drop : lp2 * 9f) * .6f;
            }
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float v = g[i];
                if (i < fade) { float x = (float)i / fade; v = g[i] * Mathf.Sin(x * Mathf.PI / 2) + g[n + i] * Mathf.Cos(x * Mathf.PI / 2); }
                d[i] = v;
            }
            var c = AudioClip.Create(name, n, 1, rate, false); c.SetData(d, 0); return c;
        }
    }
}
