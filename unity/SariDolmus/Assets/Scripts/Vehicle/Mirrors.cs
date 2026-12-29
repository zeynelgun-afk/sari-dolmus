using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SariDolmus
{
    /// <summary>
    /// Working mirrors: the interior rear-view mirror and the two outside mirrors. Each is a glass quad (plus a black
    /// housing) built over the model's mirror parts, angled so the driver's eye (Eye_Driver) sees along a fixed
    /// rear view; a small camera at the glass renders that view into a render texture and the glass shows it
    /// left-right flipped, like a real mirror.
    /// Cost control:
    /// - only from the driver's seat (CameraRig.Interior) and not while the game is frozen; elsewhere the glass is
    ///   static chrome (the outside mirrors are seen from the chase camera)
    /// - at most one mirror per frame, only the ones inside the main camera's view, each at most every second frame
    /// - small textures, no post-processing, no MSAA, no render scale / upscaler (camera type Reflection), shadows
    ///   only for the cabin mirror (its view is the cabin under the roof), short far plane, no shop (30) / GPS (31)
    ///   layers, short draw distance for the detail layer
    /// - rendered with RenderPipeline.SubmitRenderRequest + UniversalRenderPipeline.SingleCameraRequest (the URP 17
    ///   way to render a disabled camera into a texture; the cameras never render on their own)
    /// Positions: VehicleSpec.MirrorCentre / MirrorSide.
    /// </summary>
    public class Mirrors : MonoBehaviour
    {
        /// <summary>Tests: A/B switch (off = chrome everywhere, no mirror rendering).</summary>
        public static bool Enabled = true;
        /// <summary>Tests: mirror renders so far.</summary>
        public static int Renders;
        /// <summary>Render the mirrors without SSAO (the renderer feature is shared with the main camera).</summary>
        public static bool NoSsao;
        /// <summary>Frames between two renders of the same mirror; phones: half as often (a guess, not measured).</summary>
        static int Every => Game.Mobile ? 4 : 2;

        sealed class Glass
        {
            public string name;
            public Camera cam;
            public RenderTexture rt;
            public MeshRenderer glass;
            public Material live;
            public float azimuth, elevation;   // from the driver's eye, degrees (tests / log)
            public Vector3 top;                 // top centre of the housing (mount frame)
            public int lastFrame = -100;
        }

        readonly Glass[] glasses = new Glass[3];   // 0 centre, 1 left, 2 right
        Game game;
        Camera main;
        Material chrome;
        bool live;
        readonly Plane[] planes = new Plane[6];
        UniversalRenderPipeline.SingleCameraRequest request;

        public static Mirrors Create(Game g, Camera mainCam)
        {
            var b = g.bus;
            if (b.model == null || b.model.body == null) return null;
            var m = b.model.gameObject.AddComponent<Mirrors>();
            m.Init(g, mainCam);
            return m;
        }

        void Init(Game g, Camera mainCam)
        {
            game = g; main = mainCam;
            var model = g.bus.model; var sp = g.bus.Spec;
            // mount points are given "y from the road"; the body pivot sits BodyPivotY up
            var root = new GameObject("Mirrors").transform;
            root.SetParent(model.body, false);
            root.localPosition = new Vector3(0, -BusModel.BodyPivotY, 0);
            Vector3 eye = model.eyeDriver != null ? root.InverseTransformPoint(model.eyeDriver.position) : new Vector3(-.5f, 1.95f, 1.55f);
            chrome = MatLib.Make(new Color(.62f, .64f, .66f), .93f, 1f);
            chrome.name = "MirrorChrome";
            var housing = MatLib.Flat(MatLib.Hex(0x141516), .35f);
            // the view each mirror gives the driver: straight back (cabin), back and ~3.5° out along the sides (the van's flank fills the inner fifth)
            glasses[0] = Build(root, "Centre", sp.MirrorCentre, sp.MirrorCentreSize, eye, new Vector3(0, -.05f, -1f), 384, 32f, true, .03f, housing);
            // the interior mirror hangs ahead of the model's own mirror box (VehicleSpec.MirrorCentreMount), which a
            // mount block covers (no second, dead mirror at the roof; the J10's nazar boncuğu and tespih hang from it);
            // an arm runs under the roof from the block to above the glass and down to the housing
            var mount = sp.MirrorCentreMount;
            if (mount != Vector3.zero)
            {
                Bar(root, "MirrorMount", mount - new Vector3(0, 0, .025f), mount + new Vector3(0, 0, .025f), new Vector2(.32f, .1f), housing, 0f);
                var top = glasses[0].top; var bend = new Vector3(top.x, mount.y + .02f, top.z);
                if (Mathf.Abs(bend.z - mount.z) > .04f) Bar(root, "MirrorArm", new Vector3(mount.x, bend.y, mount.z), bend, new Vector2(.035f, .025f), housing);
                Bar(root, "MirrorStem", bend, top, new Vector2(.025f, .025f), housing);
            }
            var side = sp.MirrorSide;
            glasses[1] = Build(root, "Left", new Vector3(-side.x, side.y, side.z), sp.MirrorSideSize, eye, new Vector3(-.06f, -.04f, -1f), 256, 0f, false, .10f, housing, sp.MirrorSideSkirt);
            glasses[2] = Build(root, "Right", side, sp.MirrorSideSize, eye, new Vector3(.06f, -.04f, -1f), 256, 0f, false, .10f, housing, sp.MirrorSideSkirt);
            request = new UniversalRenderPipeline.SingleCameraRequest();
            SetLive(false);
            Debug.Log($"[SariDolmus] mirrors: eye {eye.ToString("F2")}; " +
                $"centre az {glasses[0].azimuth:F0} el {glasses[0].elevation:F0}, left az {glasses[1].azimuth:F0} el {glasses[1].elevation:F0}, right az {glasses[2].azimuth:F0} el {glasses[2].elevation:F0} (deg from the eye)");
        }

        /// <summary>
        /// Glass quad at `c` (size w × h) whose normal bisects "towards the eye" and the wanted view direction, so the
        /// eye sees `view` reflected; housing behind it; disabled camera at the glass looking along `view`.
        /// `px` = texture width (height from the glass aspect); `hFov` 0 = vertical 30° (outside mirrors).
        /// </summary>
        Glass Build(Transform root, string name, Vector3 c, Vector2 size, Vector3 eye, Vector3 view, int px, float hFov, bool shadows, float depth, Material housingMat, float skirt = 0f)
        {
            var gl = new Glass { name = name };
            view = view.normalized;
            var n = ((eye - c).normalized + view).normalized;
            var t = Vector3.Cross(n, Vector3.up).normalized;      // glass "right" as the driver sees it (≈ +x)
            var up = Vector3.Cross(t, n);
            var toGlass = c - eye;
            gl.azimuth = Mathf.Atan2(toGlass.x, toGlass.z) * Mathf.Rad2Deg;
            gl.elevation = Mathf.Atan2(toGlass.y, new Vector2(toGlass.x, toGlass.z).magnitude) * Mathf.Rad2Deg;

            // glass quad (built in the mount frame); u runs right-to-left: the camera looks backwards, so its image
            // already has the vehicle's left on the right — showing it flipped gives the mirror picture
            var go = new GameObject("MirrorGlass" + name);
            go.transform.SetParent(root, false);
            float hw = size.x / 2, hh = size.y / 2;
            var mesh = new Mesh { name = "MirrorGlass" + name };
            mesh.vertices = new[] { c - t * hw - up * hh, c + t * hw - up * hh, c - t * hw + up * hh, c + t * hw + up * hh };
            mesh.uv = new[] { new Vector2(1, 0), new Vector2(0, 0), new Vector2(1, 1), new Vector2(0, 1) };
            mesh.normals = new[] { n, n, n, n };
            mesh.triangles = new[] { 0, 2, 3, 0, 3, 1 };
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            gl.glass = go.AddComponent<MeshRenderer>();
            gl.glass.shadowCastingMode = ShadowCastingMode.Off;
            gl.glass.receiveShadows = false;

            // housing: a black box behind the glass (covers the model's chrome fin on the J10)
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = "MirrorHousing" + name;
            DestroyImmediate(box.GetComponent<Collider>());
            box.transform.SetParent(root, false);
            box.transform.localPosition = c - n * (depth / 2 + .002f) - up * (skirt / 2);
            box.transform.localRotation = Quaternion.LookRotation(n, up);
            box.transform.localScale = new Vector3(size.x + .03f, size.y + .03f + skirt, depth);
            gl.top = box.transform.localPosition + up * (box.transform.localScale.y / 2 - .005f);
            var br = box.GetComponent<MeshRenderer>();
            br.sharedMaterial = housingMat;
            br.shadowCastingMode = ShadowCastingMode.Off;

            // camera + texture (aspect of the glass)
            int pw = px, ph = Mathf.Max(32, Mathf.RoundToInt(px * size.y / size.x));
            gl.rt = new RenderTexture(pw, ph, 24, RenderTextureFormat.DefaultHDR) { name = "MirrorRT" + name, antiAliasing = 1, useMipMap = false, wrapMode = TextureWrapMode.Clamp };
            gl.rt.Create();
            var cg = new GameObject("MirrorCamera" + name);
            cg.transform.SetParent(root, false);
            cg.transform.localPosition = c + n * .03f;
            cg.transform.localRotation = Quaternion.LookRotation(view, Vector3.up);
            var cam = cg.AddComponent<Camera>();
            cam.enabled = false;                       // rendered on demand only
            cam.cameraType = CameraType.Reflection;    // URP: no render scale / upscaler / TAA for this camera
            cam.targetTexture = gl.rt;
            cam.aspect = (float)pw / ph;
            cam.fieldOfView = hFov > 0 ? Camera.HorizontalToVerticalFieldOfView(hFov, cam.aspect) : 30f;
            cam.nearClipPlane = .05f;
            cam.farClipPlane = shadows ? 35f : 140f;
            cam.cullingMask = ~((1 << 30) | (1 << 31) | (1 << DriverArms.Layer));   // shop showroom, GPS overlay, the driver's arms (no body to go with them)
            // no shorter detail distance of its own: with the GPU Resident Drawer (until 2026-12-07) it was ignored and
            // the mirrors always showed the detail out to their far plane; keep that look
            var cull = new float[32];
            cam.layerCullDistances = cull;
            cam.allowMSAA = false; cam.allowHDR = true; cam.useOcclusionCulling = false;
            cam.clearFlags = CameraClearFlags.Skybox;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.renderShadows = shadows;              // the cabin mirror sees under the roof: without shadows it glowed
            data.antialiasing = AntialiasingMode.None;
            data.requiresDepthOption = CameraOverrideOption.Off;
            data.requiresColorOption = CameraOverrideOption.Off;
            data.stopNaN = false; data.dithering = false;
            gl.cam = cam;
            gl.live = MatLib.Screen(gl.rt, .88f);      // a real mirror reflects ~85–90 %
            gl.live.name = "MirrorLive" + name;
            return gl;
        }

        /// <summary>A dark bar from a to b (mount frame), cross-section `section` (width, height), reaching `overlap` (default: its height) past the ends.</summary>
        static void Bar(Transform root, string name, Vector3 a, Vector3 b, Vector2 section, Material m, float overlap = -1f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(root, false);
            var d = b - a;
            go.transform.localPosition = (a + b) / 2;
            go.transform.localRotation = d.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(d, Mathf.Abs(d.normalized.y) > .9f ? Vector3.forward : Vector3.up) : Quaternion.identity;
            go.transform.localScale = new Vector3(section.x, section.y, d.magnitude + (overlap < 0 ? section.y : overlap));
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off;
        }

        void SetLive(bool on)
        {
            live = on;
            foreach (var g in glasses) if (g != null) g.glass.sharedMaterial = on ? g.live : chrome;
        }

        void LateUpdate()
        {
            if (game == null || main == null) return;
            bool want = Enabled && game.rig != null && game.rig.mode == CameraRig.Interior && !game.ShopOpen && !game.MapOpen;
            if (!want) { if (live) SetLive(false); return; }
            bool first = !live;
            if (first) SetLive(true);
            else if (Time.timeScale == 0) return;      // frozen (pause): the picture cannot change
            GeometryUtility.CalculateFrustumPlanes(main, planes);
            if (first)
            {   // fresh views of everything on screen at once, then one per frame
                for (int i = 0; i < glasses.Length; i++) if (OnScreen(glasses[i])) Render(glasses[i]);
                return;
            }
            // the on-screen mirror waiting longest, but each at most every second frame: one visible mirror ~30 Hz,
            // two alternate (30 Hz each), three take turns (20 Hz each). Measured: one mirror render ≈ +1.4 ms CPU
            // main, +0.6 ms GPU (Radeon 890M, Yüksek, 2026-12-06)
            int best = -1, frame = Time.frameCount;
            for (int i = 0; i < glasses.Length; i++)
            {
                var g = glasses[i];
                if (frame - g.lastFrame < Every || !OnScreen(g)) continue;
                if (best < 0 || g.lastFrame < glasses[best].lastFrame) best = i;
            }
            if (best >= 0) Render(glasses[best]);
        }

        bool OnScreen(Glass g) => GeometryUtility.TestPlanesAABB(planes, g.glass.bounds);

        void Render(Glass g)
        {
            g.lastFrame = Time.frameCount;
            request.destination = g.rt;
            if (!RenderPipeline.SupportsRenderRequest(g.cam, request)) return;
            if (NoSsao) QualityMenu.SuspendSsao(true);
            RenderPipeline.SubmitRenderRequest(g.cam, request);
            if (NoSsao) QualityMenu.SuspendSsao(false);
            Renders++;
        }

        /// <summary>Tests: render every mirror now (also the ones off screen) and return the textures.</summary>
        public RenderTexture TestRender(int i) { Render(glasses[i]); return glasses[i].rt; }
        public bool TestOnScreen(int i) { GeometryUtility.CalculateFrustumPlanes(main, planes); return OnScreen(glasses[i]); }
        public bool Live => live;
        /// <summary>Tests: direction of mirror i (0 centre, 1 left, 2 right) from the driver's eye, degrees (+ = right / up).</summary>
        public float Azimuth(int i) => glasses[i].azimuth;
        public float Elevation(int i) => glasses[i].elevation;

        void OnDestroy()
        {
            foreach (var g in glasses)
                if (g != null && g.rt != null) { g.cam.targetTexture = null; g.rt.Release(); Destroy(g.rt); }
        }
    }
}
