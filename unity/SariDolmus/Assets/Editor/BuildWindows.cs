using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SariDolmus.EditorTools
{
    /// <summary>
    /// Windows / Linux player build (64-bit, Mono). Batch:
    ///   tools/unity-test.ps1 method SariDolmus.EditorTools.BuildWindows.Build   (output: -sdBuildOut &lt;absDir&gt;, default &lt;repo&gt;/Build/SariDolmus)
    /// Then tools/make-installer.ps1 packs the folder into a single setup exe.
    /// Before building it generates, under Assets/Generated/Build:
    /// - Resources/ShaderKeep/*.mat: materials with the keyword sets the game only switches on at runtime
    ///   (MatLib: emission, transparency, normal maps; particle smoke/rain/snow), so the build keeps those shader
    ///   variants (otherwise glass and lamps can render wrong in the player)
    /// - AppIcon.png: a yellow dolmuş front drawn in code (no external assets)
    /// </summary>
    public static class BuildWindows
    {
        internal const string Gen = "Assets/Generated/Build";
        const string Keep = Gen + "/Resources/ShaderKeep";

        [MenuItem("Sarı Dolmuş/Windows için derle")]
        public static void Build() => Run(BuildTarget.StandaloneWindows64, "SariDolmus.exe", "SariDolmus");

        /// <summary>Linux x86_64 player (Mono, Vulkan; OpenGL Core listed as fallback). Output: SD_BUILD_OUT / -sdBuildOut,
        /// default &lt;repo&gt;/Build/SariDolmus-Linux; run it with ./SariDolmus.x86_64.</summary>
        [MenuItem("Sarı Dolmuş/Linux için derle")]
        public static void BuildLinux() => Run(BuildTarget.StandaloneLinux64, "SariDolmus.x86_64", "SariDolmus-Linux");

        static void Run(BuildTarget target, string exeName, string defaultDir)
        {
            RenderSetup.Apply();   // batch builds: the delayCall that applies it on domain load may not have run yet
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
            // the project usually builds from its mirror copy (%TEMP%), so the real repo path comes from outside:
            // SD_BUILD_OUT (set by tools/release.ps1 / the caller) or -sdBuildOut <dir>
            string outDir = System.Environment.GetEnvironmentVariable("SD_BUILD_OUT");
            if (string.IsNullOrEmpty(outDir)) outDir = Arg("-sdBuildOut") ?? Path.Combine(repo, "Build", defaultDir);
            var scenes = PrepareCommon();
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultIsNativeResolution = true;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = false;
            PlayerSettings.enableFrameTimingStats = true;   // AutoShot reads GPU vs CPU frame time (FrameTimingManager)
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            // D3D11 first, like the editor and the AutoShot runs: the D3D12 player measured ~2× slower frames here
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { UnityEngine.Rendering.GraphicsDeviceType.Direct3D11, UnityEngine.Rendering.GraphicsDeviceType.Direct3D12 });
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneLinux64, false);
            // Vulkan first. OpenGL Core must stay in the list even though it is never picked here: a Vulkan-only player
            // hung at window creation under X11/XWayland (KDE Wayland session). The build reports one shader error for
            // it (URP Lit exceeds GL Core's 14 constant buffer slots, X4567); that only affects the unused GL fallback.
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneLinux64, new[] { UnityEngine.Rendering.GraphicsDeviceType.Vulkan, UnityEngine.Rendering.GraphicsDeviceType.OpenGLCore });

            if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
            var opts = new BuildPlayerOptions
            {
                scenes = scenes,
                target = target,
                locationPathName = Path.Combine(outDir, exeName),
                options = BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(opts);
            var s = report.summary;
            Debug.Log($"[SariDolmus] splash screen: show={PlayerSettings.SplashScreen.show} unity logo={PlayerSettings.SplashScreen.showUnityLogo} (expect False False)");
            Debug.Log($"[SariDolmus] BUILD {s.result}: {s.outputPath} size={s.totalSize / 1048576f:F0} MB time={s.totalTime} errors={s.totalErrors} warnings={s.totalWarnings}");
            if (Application.isBatchMode) EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }

        /// <summary>
        /// The part every platform shares (also BuildAndroid): shader keep materials, icon, no Unity splash, version,
        /// Boot scene. Returns the scene list.
        /// </summary>
        internal static string[] PrepareCommon()
        {
            if (AssetDatabase.IsValidFolder(Gen)) AssetDatabase.DeleteAsset(Gen);   // regenerated every build
            Directory.CreateDirectory(Keep);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            MakeShaderKeep();
            var icon = MakeIcon();

            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            // no Unity splash (allowed without Pro since Unity 6); the game's own opening plays instead (UI/Intro.cs)
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SplashScreen.showUnityLogo = false;
            string boot = MakeBootScene();
            PlayerSettings.bundleVersion = GameVersion.Current;   // Application.version == the menu / updater version
            // the tiny Boot scene first: the opening shows at once and loads the chosen map behind it (Intro)
            return System.IO.File.Exists(MapScene.Path) ? new[] { boot, "Assets/Scenes/SampleScene.unity", MapScene.Path } : new[] { boot, "Assets/Scenes/SampleScene.unity" };
        }

        /// <summary>
        /// An empty scene (no camera, no light) saved under Assets/Generated/Build every build: the player's first scene,
        /// so the window shows the game's opening (Intro) at once instead of black while the big map scene loads.
        /// </summary>
        static string MakeBootScene()
        {
            string path = Gen + "/" + SariDolmus.Intro.BootScene + ".unity";
            // (an additive new scene is refused next to the batch editor's untitled scene: make it alone, then reopen
            // whatever was open in an interactive editor)
            var setup = UnityEditor.SceneManagement.EditorSceneManager.GetSceneManagerSetup();
            var sc = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(sc, path);
            if (setup != null && setup.Length > 0 && System.Array.TrueForAll(setup, x => !string.IsNullOrEmpty(x.path)))
                UnityEditor.SceneManagement.EditorSceneManager.RestoreSceneManagerSetup(setup);
            return path;
        }

        static string Arg(string name)
        {
            var a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == name) return a[i + 1];
            return null;
        }

        // ---------- shader variants used only at runtime ----------
        static void MakeShaderKeep()
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var particles = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            int k = 0;
            void Save(Material m) { AssetDatabase.CreateAsset(m, $"{Keep}/Keep{k++:00}.mat"); }

            // MatLib.Make turns GPU instancing on, so every set is kept with and without INSTANCING_ON: without the
            // instanced transparent variant the player fell back to the opaque one (alpha forced to 1) and the
            // windscreen's rain layer, puddles and stop glass drew solid black (Linux build, 2026-11-29)
            foreach (bool instanced in new[] { false, true })
                foreach (bool emission in new[] { false, true })
                    foreach (bool normal in new[] { false, true })
                        foreach (bool transparent in new[] { false, true })
                        {
                            var m = new Material(lit) { enableInstancing = instanced };
                            if (emission) m.EnableKeyword("_EMISSION");
                            if (normal) m.EnableKeyword("_NORMALMAP");
                            if (transparent) MatLib.MakeTransparent(m, .5f);
                            Save(m);
                        }
            foreach (bool instanced in new[] { false, true })
            { var cut = new Material(lit) { enableInstancing = instanced }; cut.SetFloat("_AlphaClip", 1); cut.EnableKeyword("_ALPHATEST_ON"); cut.SetFloat("_Cull", 0); Save(cut); }
            if (particles != null)
            {
                // same setup as Fx.Smoke (smoke, rain, snow, leaves)
                var p = new Material(particles);
                p.SetFloat("_Surface", 1); p.SetFloat("_Blend", 0); p.SetOverrideTag("RenderType", "Transparent");
                p.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); p.renderQueue = 3000;
                Save(p);
            }
            var sky = Shader.Find("Skybox/Panoramic");
            if (sky != null) Save(new Material(sky));
            AssetDatabase.SaveAssets();
            // what the build will really see after URP's material validation (the keyword sets must match runtime)
            for (int i = 0; i < k; i++)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>($"{Keep}/Keep{i:00}.mat");
                if (m != null) Debug.Log($"[SariDolmus] keep {i:00}: {m.shader.name} inst={m.enableInstancing} kw=[{string.Join(",", m.shaderKeywords)}]");
            }
            Debug.Log($"[SariDolmus] shader keep materials: {k}");
        }

        // ---------- icon ----------
        /// <summary>256² icon: a yellow dolmuş seen from the front on a dark rounded tile.</summary>
        static Texture2D MakeIcon()
        {
            const int N = 256;
            var px = new Color32[N * N];
            Color bg = new Color(.11f, .12f, .14f), yellow = new Color(.96f, .7f, .05f), glass = new Color(.16f, .22f, .28f),
                  black = new Color(.07f, .07f, .08f), light = new Color(1f, .97f, .86f), white = Color.white, red = new Color(.75f, .16f, .12f);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = x + .5f, v = N - 1 - y + .5f;    // v: 0 at the top
                    var c = new Color(0, 0, 0, 0);
                    c = Over(c, bg, Box(u, v, 128, 128, 120, 120, 40));                 // tile
                    c = Over(c, black, Box(u, v, 128, 214, 98, 20, 8));                // bumper
                    c = Over(c, yellow, Box(u, v, 128, 132, 92, 80, 18));              // body
                    c = Over(c, glass, Box(u, v, 128, 100, 76, 38, 8));                // windscreen
                    c = Over(c, white, Box(u, v, 128, 74, 46, 9, 3));                  // route board
                    c = Over(c, red, Box(u, v, 128, 74, 34, 3, 1.5f));                 // its lettering
                    c = Over(c, black, Box(u, v, 128, 172, 34, 12, 3));                // grille
                    c = Over(c, light, Box(u, v, 74, 172, 16, 10, 4));                 // headlamps
                    c = Over(c, light, Box(u, v, 182, 172, 16, 10, 4));
                    c = Over(c, black, Box(u, v, 70, 228, 14, 12, 5));                 // wheels
                    c = Over(c, black, Box(u, v, 186, 228, 14, 12, 5));
                    px[y * N + x] = c;
                }
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
            tex.SetPixels32(px); tex.Apply();
            string path = Gen + "/AppIcon.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default; imp.alphaIsTransparency = true; imp.mipmapEnabled = false;
            imp.textureCompression = TextureImporterCompression.Uncompressed; imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Coverage (0..1, anti-aliased) of a rounded box centred at (cx, cy) with half extents (hx, hy).</summary>
        static float Box(float u, float v, float cx, float cy, float hx, float hy, float r)
        {
            float dx = Mathf.Abs(u - cx) - (hx - r), dy = Mathf.Abs(v - cy) - (hy - r);
            float outside = new Vector2(Mathf.Max(dx, 0), Mathf.Max(dy, 0)).magnitude + Mathf.Min(Mathf.Max(dx, dy), 0) - r;
            return Mathf.Clamp01(.5f - outside);
        }

        static Color Over(Color dst, Color src, float a)
        {
            if (a <= 0) return dst;
            float outA = a + dst.a * (1 - a);
            var rgb = (src * a + dst * dst.a * (1 - a)) / Mathf.Max(outA, 1e-5f);
            rgb.a = outA;
            return rgb;
        }
    }
}
