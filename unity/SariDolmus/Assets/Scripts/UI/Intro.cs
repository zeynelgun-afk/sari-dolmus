using System.Collections;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// The game's own opening (2026-12-07, Zeynel: "oyun açılırken unity logosu geliyor o gelmesin oyuna özgü bir logo
    /// yapalım oraya ya da animasyon daha güzel olur"). The Unity splash is off (BuildWindows); the player starts in a
    /// tiny generated "Boot" scene, so this shows from the first frames while the chosen map's scene loads in the
    /// background (LoadSceneAsync, activated at the end):
    /// - dark background; the two-row taxi checker band slides in from both sides,
    /// - the yellow "SARI DOLMUŞ" sign (the start screen's logo) drops in with a small overshoot,
    /// - a little dolmuş drives in from the left along a kerb line under the sign, "düt düt" (master volume),
    /// - "Adana · Çukurova" fades in; then the scene activates (the map is built behind the last frame of the logo,
    ///   never a black frame) and the logo fades out over the start screen.
    /// Any key / click skips to the end. Tests (-sdShots) never run it at boot; AutoShot draws it with TestT.
    /// -sdIntroBoot &lt;dir&gt; runs the real boot path and saves frames there (then quits on the start screen).
    /// </summary>
    public class Intro : MonoBehaviour
    {
        public const string BootScene = "Boot";
        public const float Length = 2.8f;   // the animation; the fade-out follows once the game is up
        public static Intro Instance;
        public static bool Done;

        float t, fade = -1;
        AsyncOperation load;
        Camera cam;
        AudioSource audioSrc;
        bool honked1, honked2, test;
        /// <summary>Tests: draw the frame of this time (seconds) over everything; &lt; 0 = off.</summary>
        public float TestT = -1;
        string bootDir, sceneName;
        int frames; bool finished;
        int shotN;

        /// <summary>Boot scene: start the opening and load `scene` in the background.</summary>
        public static void Begin(string scene)
        {
            if (Instance != null) return;
            var go = new GameObject("Intro");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<Intro>();
            Instance.Init(scene);
        }

        /// <summary>Tests: an intro overlay that only draws TestT frames (no loading, no camera).</summary>
        public static Intro CreateForTest()
        {
            var go = new GameObject("IntroTest");
            var i = go.AddComponent<Intro>(); i.test = true; i.TestT = 0;
            return i;
        }

        void Init(string scene)
        {
            Application.targetFrameRate = 60; QualitySettings.vSyncCount = 1;
            cam = gameObject.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Bg; cam.cullingMask = 0; cam.depth = 100;
            gameObject.AddComponent<AudioListener>();
            AudioListener.volume = GameSettings.MasterVolume;
            audioSrc = gameObject.AddComponent<AudioSource>();
            audioSrc.playOnAwake = false; audioSrc.spatialBlend = 0; audioSrc.volume = .5f;
            audioSrc.clip = Toot();
            sceneName = scene;   // loading starts after the first frames are on screen (Update): started here, at boot,
                                 // the load activated at once and built the map before the opening had drawn anything
            var a = System.Environment.GetCommandLineArgs();
            int k = System.Array.IndexOf(a, "-sdIntroBoot");
            if (k >= 0 && k + 1 < a.Length) { bootDir = a[k + 1]; System.IO.Directory.CreateDirectory(bootDir); }
            Debug.Log($"[SariDolmus] intro: boot scene, loading '{scene}' in the background; Unity splash finished={UnityEngine.Rendering.SplashScreen.isFinished} at {Time.realtimeSinceStartup:F2} s");
        }

        static readonly Color Bg = new Color(.075f, .08f, .09f, 1);

        /// <summary>"Düt düt": the classic dolmuş horn's two notes, short (synthesised like BusAudio's).</summary>
        static AudioClip Toot()
        {
            const int rate = 44100; int n = (int)(rate * .26f); var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float tt = (float)i / rate, env = Mathf.Clamp01(tt / .012f) * Mathf.Clamp01((.26f - tt) / .05f);
                float a = Mathf.Sin(2 * Mathf.PI * 370f * tt), b = Mathf.Sin(2 * Mathf.PI * 466f * tt);
                d[i] = (Mathf.Clamp(a * 2.2f, -1, 1) + Mathf.Clamp(b * 2.2f, -1, 1)) * .22f * env;
            }
            var c = AudioClip.Create("IntroToot", n, 1, rate, false); c.SetData(d, 0);
            return c;
        }

        void Update()
        {
            if (test || finished) return;
            float dt = Mathf.Min(.05f, Time.unscaledDeltaTime);
            if (load == null && sceneName != null && ++frames >= 3)
            {
                load = UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(sceneName);
                if (load != null) load.allowSceneActivation = false;
                Debug.Log($"[SariDolmus] intro: background load of '{sceneName}' started at {Time.realtimeSinceStartup:F2} s");
            }
            if (fade < 0)
            {
                t += dt;
                if (!honked1 && t > 1.15f) { honked1 = true; audioSrc.Play(); }
                if (!honked2 && t > 1.45f) { honked2 = true; audioSrc.PlayOneShot(audioSrc.clip); }
                bool skip = t > .25f && AnyNewInput();
                if (bootDir != null) Capture();
                if (t >= Length || skip)
                {
                    t = Length; fade = 0;
                    if (load != null) load.allowSceneActivation = true;   // the map builds behind the last logo frame
                    else { sceneName = null; Game.SpawnAfterIntro(); }
                    Debug.Log($"[SariDolmus] intro: {(skip ? "skipped" : "done")} at {Time.realtimeSinceStartup:F2} s, scene load {(load != null ? load.progress : 1f) * 100:F0} %");
                }
                return;
            }
            // wait for the game (its start screen) under the logo, then fade out
            var game = FindAnyObjectByType<Game>();
            if (game == null) return;
            if (cam != null && cam.enabled) { cam.enabled = false; Destroy(GetComponent<AudioListener>()); }   // the game's camera and listener take over
            fade += dt / .9f;
            if (bootDir != null) Capture();
            if (fade >= 1f)
            {
                Done = true; Instance = null; finished = true;
                Debug.Log($"[SariDolmus] intro: faded out over the start screen at {Time.realtimeSinceStartup:F2} s");
                if (bootDir != null) StartCoroutine(QuitSoon());
                else Destroy(gameObject);
            }
        }

        static bool AnyNewInput()
        {
#if ENABLE_INPUT_SYSTEM
            if (Game.Mobile && TouchControls.UiBegan) return true;
            var k = UnityEngine.InputSystem.Keyboard.current; var m = UnityEngine.InputSystem.Mouse.current;
            return (k != null && k.anyKey.wasPressedThisFrame) || (m != null && m.leftButton.wasPressedThisFrame);
#else
            return Input.anyKeyDown;   // legacy input builds only
#endif
        }

        // -sdIntroBoot: a few frames of the real boot (start, middle, end, the fade over the start screen)
        static readonly float[] ShotAt = { .35f, 1.3f, 2.6f };
        void Capture()
        {
            if (fade < 0)
            {
                if (shotN < ShotAt.Length && t >= ShotAt[shotN]) { ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(bootDir, $"intro_boot_{shotN}_{t:F1}s.png")); Debug.Log($"[SariDolmus] intro shot {shotN} at {t:F2} s"); shotN++; }
            }
            else if (shotN == ShotAt.Length && fade > .4f) { ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(bootDir, "intro_boot_3_fade.png")); Debug.Log("[SariDolmus] intro shot fade"); shotN++; }
        }

        IEnumerator QuitSoon()
        {
            float r = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - r < 2f) yield return null;
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(bootDir, "intro_boot_4_start_screen.png"));
            r = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - r < 1f) yield return null;
            Debug.Log("[SariDolmus] intro boot test: done");
            Application.Quit();
        }

        static float EaseOutBack(float x) { x = Mathf.Clamp01(x); const float c1 = 1.70158f, c3 = c1 + 1; return 1 + c3 * Mathf.Pow(x - 1, 3) + c1 * Mathf.Pow(x - 1, 2); }
        static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, x));

        void OnGUI()
        {
            if (test && TestT < 0) return;
            GUI.depth = -1000;   // over the start screen
            float time = test ? TestT : t;
            // the fade: background, band and dolmuş go first while the sign glides onto the start screen's own logo
            // (same size and place: Hud.Logo at y 34, 56 px text) and only then fades, so the hand-over is seamless
            float f = test || fade < 0 ? 0f : Mathf.Clamp01(fade);
            float alpha = 1f - Mathf.Clamp01(f * 2f), glide = Mathf.SmoothStep(0, 1, Mathf.Clamp01(f * 1.6f)), signA = 1f - Mathf.Clamp01((f - .65f) / .35f);
            float sc = Screen.height / 720f;
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(sc, sc, 1));
            float W = Screen.width / sc, H = 720f;
            Ui.Alpha = alpha;
            Ui.Rect(new Rect(0, 0, W, H), Bg);
            Ui.Shade(new Rect(0, H * .55f, W, H * .45f), Color.black, 0f, .45f);
            float cx = W / 2, top = Mathf.Lerp(150, 26, glide);   // sign 150–290, the dolmuş drives on the band at 410

            // checker band: two rows of squares sliding in from both sides, meeting under the sign
            const float cs = 14;
            float band = Smooth(0f, .55f, time);
            int cols = Mathf.CeilToInt(W / cs) + 2;
            float yb = 410;
            for (int row = 0; row < 2; row++)
            {
                float shift = (1 - band) * W * (row == 0 ? -1 : 1);
                for (int col = 0; col < cols; col++)
                    if (((row + col) & 1) == 0) Ui.Rect(new Rect(col * cs - cs + shift, yb + row * cs, cs, cs), Ui.Yellow);
            }

            // the sign: drops in and settles (scale with overshoot)
            float raw = EaseOutBack(Mathf.InverseLerp(.3f, .95f, time)), s = raw * Mathf.Lerp(1f, .875f, glide);
            if (s > .01f)
            {
                Ui.Alpha = signA;
                const string text = "SARI DOLMUŞ"; const int fs = 64;
                float tw = Ui.Width(text, fs, true), w0 = tw + 96, h0 = 128;
                float w = w0 * s, h = h0 * s, y = top - (1 - Mathf.Clamp01(raw)) * 40;
                var r = new Rect(cx - w / 2, y + (h0 - h) / 2, w, h);
                Ui.Round(new Rect(r.x + 4, r.y + 10, w, h), new Color(0, 0, 0, .4f), 22 * s);
                Ui.Round(new Rect(r.x - 6 * s, r.y - 6 * s, w + 12 * s, h + 12 * s), Ui.Ink, 24 * s);
                Ui.Round(r, Ui.Yellow, 18 * s);
                Ui.Shade(new Rect(r.x + 14 * s, r.y + 3, w - 28 * s, h * .42f), Color.white, .3f, 0f);
                if (raw > .55f)
                {
                    var m = GUI.matrix;
                    GUI.matrix = m * Matrix4x4.TRS(new Vector3(cx, r.y + h * .42f, 0), Quaternion.identity, new Vector3(s, s, 1)) * Matrix4x4.TRS(new Vector3(-cx, -(r.y + h * .42f), 0), Quaternion.identity, Vector3.one);
                    Ui.Label(new Rect(cx - w0 / 2, r.y + h * .42f - 40, w0, 80), text, fs, Ui.Ink, true, 1);
                    GUI.matrix = m;
                }
                // the sign's own checker strip, as on the start screen
                if (raw > .9f)
                {
                    const float c2 = 11; int n2 = Mathf.FloorToInt((w - 48) / c2); float x0 = cx - n2 * c2 / 2, yb2 = r.yMax - 32;
                    for (int row = 0; row < 2; row++) for (int col = 0; col < n2; col++) if (((row + col) & 1) == 0) Ui.Rect(new Rect(x0 + col * c2, yb2 + row * c2, c2, c2), Ui.Ink);
                }
            }

            Ui.Alpha = alpha;
            // the little dolmuş: drives in from the left along the band, slows down and stops in the middle (honks)
            float drive = Smooth(.75f, 1.9f, time);
            if (time > .7f)
            {
                float bx = Mathf.Lerp(-120, cx - 34, 1 - (1 - drive) * (1 - drive));
                float bob = Mathf.Sin(time * 22f) * (drive < .98f ? 1.2f : 0);
                Ui.DrawIcon(new Rect(bx, yb - 62 + bob, 68, 68), Ui.Icon.Bus, Ui.Yellow);
                if (time > 1.15f && time < 1.75f)   // horn waves
                {
                    float k = (time - 1.15f) / .6f;
                    Ui.Label(new Rect(bx + 70, yb - 76 - k * 12, 120, 30), "düt düt", 18, new Color(1, 1, 1, 1 - k), true);
                }
            }
            float sub = Smooth(1.9f, 2.5f, time);
            if (sub > 0)
            {
                Ui.Alpha = alpha * sub;
                Ui.Label(new Rect(0, yb + 50, W, 30), "Adana · Çukurova", 20, Ui.Text, true, 1);
            }
            Ui.Alpha = 1;
            GUI.matrix = old;
        }
    }
}
