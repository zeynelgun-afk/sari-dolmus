using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SariDolmus
{
    /// <summary>
    /// Start screen ignition (2026-12-07, "marşa bas kısmı yazı yerine animasyonlu bir anahtar olabilirdi"): a small 3D
    /// stage far below the city — a round dash plate with a chrome ignition barrel, four tell-tale lamps and the key
    /// with a nazar boncuğu on its ring — drawn by an overlay camera stacked on the game camera (like ShopScreen).
    /// Idle: the key wobbles a little, the charm swings, a light glints across the chrome and a ring pulses. Turned
    /// (Game.IgnitionT): OFF → ON (lamps light) → START (held while the starter cranks) → back to ON when the engine
    /// catches, lamps go out, then the whole thing shrinks away. Hud places it (Place) and handles the click.
    /// </summary>
    public class IgnitionKey : MonoBehaviour
    {
        const int Layer = ShopScreen.Layer;   // the game camera culls it; the shop stage is never open at the same time
        static readonly Vector3 StageOrigin = new Vector3(0, -700, 0);
        const float Fov = 24f, PlateR = .13f;
        public const float OnDeg = -55f, StartDeg = -88f;   // clockwise as seen by the player

        Game game; Camera baseCam, cam;
        Transform stage, group, key, charmPivot, keyLight, fillLight;
        Renderer[] lamps; Material[] lampOn, lampOff; Material ringMat;
        Color ringCol;
        bool visible, lampsLit, turned;
        float swing, swingV, hover, fadeOut = -1, shake;
        Vector2 vp = new Vector2(.5f, .2f); float vpRadius = .09f;

        /// <summary>Tests: the key's current angle (deg) and whether the tell-tales are lit.</summary>
        public float KeyAngle { get; private set; }
        public bool LampsLit => lampsLit;
        public bool Visible => visible;

        public static IgnitionKey Create(Game g, Camera gameCam)
        {
            var k = new GameObject("IgnitionKey").AddComponent<IgnitionKey>();
            k.transform.SetParent(g.transform, false);
            k.Build(g, gameCam);
            return k;
        }

        void Build(Game g, Camera gameCam)
        {
            game = g; baseCam = gameCam;
            stage = new GameObject("KeyStage").transform;
            stage.SetParent(transform, false);
            stage.position = StageOrigin;
            var cgo = new GameObject("KeyCamera");
            cgo.transform.SetParent(stage, false);
            cam = cgo.AddComponent<Camera>();
            cam.cullingMask = 1 << Layer; cam.fieldOfView = Fov; cam.nearClipPlane = .05f; cam.farClipPlane = 20f;
            var d = cam.GetUniversalAdditionalCameraData();
            d.renderType = CameraRenderType.Overlay; d.renderShadows = false; d.renderPostProcessing = false;
            baseCam.cullingMask &= ~(1 << Layer);
            cam.enabled = false;

            // lights ride with the key (LateUpdate): warm key light from the upper left, cool fill from the lower right.
            // Point lights fall off with the square of the distance: keep them ~0.5 m away (a light 0.2 m off the
            // plate burned it white in the first build).
            Light L(string n, float i, Color c)
            {
                var go = new GameObject(n); go.transform.SetParent(stage, false);
                var l = go.AddComponent<Light>(); l.type = LightType.Point; l.range = 3f; l.intensity = i; l.color = c; l.shadows = LightShadows.None;
                return l;
            }
            keyLight = L("KeyLight", .55f, MatLib.Hex(0xfff1dc)).transform;
            fillLight = L("KeyFill", .22f, MatLib.Hex(0xdfe8ff)).transform;

            group = new GameObject("Ignition").transform;
            group.SetParent(stage, false);

            var dark = MatLib.Make(MatLib.Hex(0x15171a), .25f);
            var rim = MatLib.Make(MatLib.Hex(0x3a3d43), .55f, .5f);
            var chrome = MatLib.Make(MatLib.Hex(0xb9bec6), .8f, 1f);
            var black = MatLib.Make(MatLib.Hex(0x0b0c0e), .3f);
            var keyBody = MatLib.Make(MatLib.Hex(0x2b2f36), .5f);
            var white = MatLib.Make(MatLib.Hex(0xe8e8e2), .4f);
            var red = MatLib.Make(MatLib.Hex(0xd63a2a), .4f);
            ringCol = MatLib.Hex(0xffb800);
            ringMat = MatLib.Emissive(MatLib.Hex(0x3a2a00), ringCol, 1.2f);

            // parts face the camera (−z); y up, x right
            Part(MeshBatch.Cyl, group, new Vector3(0, 0, .03f), Quaternion.Euler(90, 0, 0), new Vector3(PlateR * 2 + .03f, .01f, PlateR * 2 + .03f), rim);
            Part(MeshBatch.Cyl, group, new Vector3(0, 0, .022f), Quaternion.Euler(90, 0, 0), new Vector3(PlateR * 2, .01f, PlateR * 2), dark);
            Part(MeshBatch.Cyl, group, new Vector3(0, 0, .012f), Quaternion.Euler(90, 0, 0), new Vector3(.134f, .006f, .134f), ringMat);   // glowing ring
            Part(MeshBatch.Cyl, group, new Vector3(0, 0, .0f), Quaternion.Euler(90, 0, 0), new Vector3(.118f, .02f, .118f), chrome);       // bezel
            Part(MeshBatch.Cyl, group, new Vector3(0, 0, -.017f), Quaternion.Euler(90, 0, 0), new Vector3(.092f, .006f, .092f), black);   // barrel face
            // position marks on the bezel: OFF (top), ON, START (red)
            foreach (var (deg, m) in new[] { (90f, white), (90f + OnDeg, white), (90f + StartDeg, red) })
            {
                float a = deg * Mathf.Deg2Rad;
                Part(MeshBatch.Cube, group, new Vector3(Mathf.Cos(a) * .052f, Mathf.Sin(a) * .052f, -.021f), Quaternion.Euler(0, 0, deg - 90), new Vector3(.004f, .011f, .002f), m);
            }
            // tell-tales above the barrel: battery (red), check engine (amber), oil (red), glow plug / ready (green)
            Color[] lc = { MatLib.Hex(0xff3b2a), MatLib.Hex(0xffa10a), MatLib.Hex(0xff3b2a), MatLib.Hex(0x3cff6a) };
            lamps = new Renderer[4]; lampOn = new Material[4]; lampOff = new Material[4];
            for (int i = 0; i < 4; i++)
            {
                float a = (215f + i * 36.7f) * Mathf.Deg2Rad;   // lower arc: the key head covers the top
                lampOn[i] = MatLib.Emissive(lc[i] * .6f, lc[i], 2.2f);
                lampOff[i] = MatLib.Make(Color.Lerp(lc[i], Color.black, .78f), .7f);
                lamps[i] = Part(MeshBatch.Cyl, group, new Vector3(Mathf.Cos(a) * .098f, Mathf.Sin(a) * .098f, .012f), Quaternion.Euler(90, 0, 0), new Vector3(.02f, .004f, .02f), lampOff[i]).GetComponent<Renderer>();
            }

            // the key: the blade goes into the barrel, the flat head sticks out towards the player (a paddle standing
            // upright at OFF, lying flat at START); the plate is seen from the side so the head's face shows
            key = new GameObject("Key").transform; key.SetParent(group, false); key.localPosition = new Vector3(0, 0, -.02f);
            Part(MeshBatch.Cube, key, new Vector3(0, 0, -.0035f), Quaternion.identity, new Vector3(.006f, .036f, .002f), MatLib.Make(MatLib.Hex(0x050506), .2f));   // keyway
            Part(MeshBatch.Cyl, key, new Vector3(0, 0, -.006f), Quaternion.Euler(90, 0, 0), new Vector3(.03f, .004f, .03f), chrome);    // collar
            Part(MeshBatch.Cube, key, new Vector3(0, 0, -.017f), Quaternion.identity, new Vector3(.004f, .015f, .022f), chrome);       // blade
            Part(MeshBatch.Sphere, key, new Vector3(0, .006f, -.056f), Quaternion.identity, new Vector3(.022f, .072f, .08f), keyBody);   // rubber head
            Part(MeshBatch.Cube, key, new Vector3(0, .004f, -.052f), Quaternion.identity, new Vector3(.018f, .058f, .06f), keyBody);
            foreach (float sx in new[] { -.0085f, .0085f })   // yellow badge on both faces
                Part(MeshBatch.Cyl, key, new Vector3(sx * 1.13f, .008f, -.056f), Quaternion.Euler(0, 0, 90), new Vector3(.03f, .0015f, .03f), MatLib.Make(Ui.Yellow, .6f));
            Part(MeshBatch.Cyl, key, new Vector3(0, .028f, -.092f), Quaternion.Euler(0, 0, 90), new Vector3(.018f, .01f, .018f), chrome);   // ring eye
            // key ring and the charm: hangs from the eye, always downwards (gravity), swings
            charmPivot = new GameObject("Charm").transform; charmPivot.SetParent(key, false); charmPivot.localPosition = new Vector3(0, .028f, -.095f);
            for (int i = 0; i < 5; i++)
                Part(MeshBatch.Sphere, charmPivot, new Vector3(0, -.008f - i * .009f, 0), Quaternion.identity, Vector3.one * .007f, chrome);
            // nazar boncuğu: dark blue disc, white ring, light blue ring, black pupil
            var blue = MatLib.Make(MatLib.Hex(0x1446a8), .85f); var lblue = MatLib.Make(MatLib.Hex(0x7fc3f0), .85f);
            float cy = -.068f;
            Part(MeshBatch.Cyl, charmPivot, new Vector3(0, cy, 0), Quaternion.Euler(90, 0, 0), new Vector3(.04f, .006f, .04f), blue);
            Part(MeshBatch.Cyl, charmPivot, new Vector3(0, cy, -.004f), Quaternion.Euler(90, 0, 0), new Vector3(.025f, .004f, .025f), white);
            Part(MeshBatch.Cyl, charmPivot, new Vector3(0, cy, -.006f), Quaternion.Euler(90, 0, 0), new Vector3(.017f, .004f, .017f), lblue);
            Part(MeshBatch.Cyl, charmPivot, new Vector3(0, cy, -.008f), Quaternion.Euler(90, 0, 0), new Vector3(.008f, .004f, .008f), black);

            foreach (var t in stage.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            stage.gameObject.SetActive(false);
        }

        static Transform Part(Mesh mesh, Transform parent, Vector3 p, Quaternion r, Vector3 s, Material m)
        {
            var go = new GameObject("P");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = p; go.transform.localRotation = r; go.transform.localScale = s;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = m;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            return go.transform;
        }

        /// <summary>Hud: where the plate's centre is (viewport 0..1, y up) and its radius as a fraction of the screen height.</summary>
        public void Place(Vector2 viewport, float radiusOfHeight) { vp = viewport; vpRadius = radiusOfHeight; }

        public void SetVisible(bool v)
        {
            if (v == visible) return;
            visible = v;
            stage.gameObject.SetActive(v);
            cam.enabled = v;
            var stack = baseCam.GetUniversalAdditionalCameraData().cameraStack;
            if (v && !stack.Contains(cam)) stack.Add(cam);
            else if (!v) stack.Remove(cam);
        }

        /// <summary>Hud: the mouse is over the key (it grows a little).</summary>
        public bool Hovered;
        /// <summary>Hud: the player tried to start without a name: the key shakes "no".</summary>
        public void Refuse() => shake = .45f;

        void LateUpdate()
        {
            // shown on the start screen; after the engine caught it springs back to ON, the lamps go out, it shrinks away
            if (game.IgnitionT >= 0) turned = true;
            if (game.Started && fadeOut < 0) fadeOut = turned ? 0 : 9f;   // started by the key: shrink away; otherwise (tests, vehicle swap) gone at once
            bool want = !game.Started || fadeOut < .55f;
            if (!want) { SetVisible(false); return; }
            SetVisible(true);
            float dt = Mathf.Min(.05f, Time.unscaledDeltaTime), t = Time.unscaledTime;
            if (fadeOut >= 0) fadeOut += dt;

            // place the group so the plate sits at the Hud's spot with the Hud's size
            float tanHalf = Mathf.Tan(Fov * .5f * Mathf.Deg2Rad);
            float depth = PlateR / (vpRadius * 2f * tanHalf);
            float aspect = Mathf.Max(.1f, baseCam.aspect);
            var local = new Vector3((vp.x - .5f) * 2f * depth * tanHalf * aspect, (vp.y - .5f) * 2f * depth * tanHalf, depth);
            group.localPosition = local;
            cam.fieldOfView = Fov;
            // seen a little from below right: the barrel's depth shows
            group.localRotation = Quaternion.Euler(-14f, 32f, 0) * Quaternion.Euler(0, 0, Mathf.Sin(t * 1.3f) * .6f);
            hover = Mathf.MoveTowards(hover, Hovered && game.IgnitionT < 0 ? 1 : 0, dt * 6);
            float shrink = fadeOut >= 0 ? Mathf.Clamp01(1f - Mathf.SmoothStep(0, 1, (fadeOut - .15f) / .4f)) : 1f;
            group.localScale = Vector3.one * (1f + .06f * hover) * shrink;

            // key angle from the ignition clock
            float it = game.IgnitionT, ang;
            if (fadeOut >= 0) ang = Mathf.Lerp(StartDeg, OnDeg, Mathf.SmoothStep(0, 1, fadeOut / .18f));
            else if (it < 0) ang = Mathf.Sin(t * 2.1f) * 2.2f * (1 - hover) + hover * -7f;   // idle wobble; hover: a hint of a turn
            else if (it < Game.KeyOnT) ang = Mathf.Lerp(0, OnDeg, EaseOut(it / Game.KeyOnT));
            else if (it < Game.KeyStartT) ang = Mathf.Lerp(OnDeg, StartDeg, EaseOut((it - Game.KeyOnT) / (Game.KeyStartT - Game.KeyOnT)));
            else ang = StartDeg + Mathf.Sin(it * 40f) * .6f;   // held against the spring while cranking
            if (shake > 0) { shake = Mathf.Max(0, shake - dt); ang += Mathf.Sin(shake * 60f) * 6f * shake / .45f; }
            float prev = KeyAngle; KeyAngle = ang;
            key.localRotation = Quaternion.Euler(0, 0, ang);

            // the charm hangs straight down and swings; the key's turn kicks it
            float kick = (ang - prev) / Mathf.Max(dt, 1e-3f);
            swingV += (-swing * 38f - swingV * 2.2f) * dt - kick * dt * 1.6f;
            swing += swingV * dt;
            charmPivot.localRotation = Quaternion.Euler(0, 0, -ang + Mathf.Clamp(swing, -40f, 40f) + Mathf.Sin(t * 1.7f) * 4f);

            // tell-tales: on from ON until the engine has caught
            bool lit = it >= Game.KeyOnT && fadeOut < 0;
            if (lit != lampsLit) { lampsLit = lit; for (int i = 0; i < 4; i++) lamps[i].sharedMaterial = lit ? lampOn[i] : lampOff[i]; }
            // the glowing ring pulses while it waits; the glint sweeps across the chrome every few seconds
            float pulse = it < 0 && fadeOut < 0 ? .55f + .45f * Mathf.Sin(t * 3.2f) : .15f;
            ringMat.SetColor("_EmissionColor", ringCol * (.4f + 1.6f * pulse + 1.2f * hover));
            keyLight.localPosition = local + new Vector3(-.3f + .08f * Mathf.Sin(t * .7f), .35f, -.45f);   // drifts a little: the chrome glints
            fillLight.localPosition = local + new Vector3(.35f, -.15f, -.35f);
        }

        static float EaseOut(float x) { x = Mathf.Clamp01(x); return 1 - (1 - x) * (1 - x) * (1 - x); }
    }
}
