#if UNITY_ANDROID
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SariDolmus.EditorTools
{
    /// <summary>
    /// Android player build (IL2CPP, arm64, Vulkan only) for Google Play. Run it through tools/build-android.sh, which
    /// works in a copy of the project so the main one keeps its desktop platform and settings:
    ///   Unity -batchmode -buildTarget Android -executeMethod SariDolmus.EditorTools.BuildAndroid.Build
    /// Environment:
    ///   SD_BUILD_OUT       output folder (default &lt;repo&gt;/Build/Android)
    ///   SD_ANDROID_APK=1   an APK (tests) instead of the signed App Bundle
    ///   SD_ANDROID_DEV=1   development player (profiler, readable stack traces)
    ///   SD_ANDROID_KEY     keystore.properties (default ~/Belgeler/sari-dolmus-anahtar/keystore.properties)
    ///   SD_REPO            repo root, for store/android-icon (default ~/Belgeler/sari-dolmus)
    /// The whole file sits under UNITY_ANDROID: editors without the Android module still compile.
    /// </summary>
    public static class BuildAndroid
    {
        const string PackageName = "com.zeynelgun.saridolmus";

        static string Env(string name, string fallback = null)
        {
            var v = Environment.GetEnvironmentVariable(name);
            return string.IsNullOrEmpty(v) ? fallback : v;
        }
        static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        static string Repo => Env("SD_REPO", Path.Combine(Home, "Belgeler/sari-dolmus"));
        internal static string KeyFile => Env("SD_ANDROID_KEY", Path.Combine(Home, "Belgeler/sari-dolmus-anahtar/keystore.properties"));
        static bool Apk => Env("SD_ANDROID_APK") == "1";
        static bool Dev => Env("SD_ANDROID_DEV") == "1";

        [MenuItem("Sarı Dolmuş/Android için derle")]
        public static void Build()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android) throw new BuildFailedException("start the editor with -buildTarget Android");
            RenderSetup.Apply();
            string outDir = Env("SD_BUILD_OUT", Path.Combine(Repo, "Build/Android"));
            Directory.CreateDirectory(outDir);

            var scenes = BuildWindows.PrepareCommon();
            MobilePipeline();
            Player();
            Icons();

            string ver = GameVersion.Current;
            string file = Path.Combine(outDir, $"SariDolmus-{ver}{(Dev ? "-dev" : "")}{(Apk ? ".apk" : ".aab")}");
            if (File.Exists(file)) File.Delete(file);
            EditorUserBuildSettings.buildAppBundle = !Apk;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes, target = BuildTarget.Android, targetGroup = BuildTargetGroup.Android, locationPathName = file,
                options = Dev ? BuildOptions.Development : BuildOptions.None,
            });
            var s = report.summary;
            Debug.Log($"[SariDolmus] ANDROID BUILD {s.result}: {file} {(File.Exists(file) ? new FileInfo(file).Length / 1048576f : 0):F1} MB version={ver} code={PlayerSettings.Android.bundleVersionCode} time={s.totalTime} errors={s.totalErrors} warnings={s.totalWarnings}");
            if (Application.isBatchMode) EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }

        static int VersionCode(string v)
        {
            var p = v.Split('.').Select(x => int.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            return p[0] * 10000 + (p.Length > 1 ? p[1] : 0) * 100 + (p.Length > 2 ? p[2] : 0);
        }

        static void Player()
        {
            var t = NamedBuildTarget.Android;
            PlayerSettings.SetApplicationIdentifier(t, PackageName);
            PlayerSettings.productName = "Sarı Dolmuş";
            PlayerSettings.Android.bundleVersionCode = VersionCode(GameVersion.Current);
            PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)29;
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)36;

            PlayerSettings.SetScriptingBackend(t, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetIl2CppCompilerConfiguration(t, Il2CppCompilerConfiguration.Release);
            // the game reads URP internals by reflection (QualityMenu.SetSsao): lowest stripping + Assets/link.xml
            PlayerSettings.SetManagedStrippingLevel(t, ManagedStrippingLevel.Low);
            // engine stripping dropped MeshCollider and SphereCollider (they only come in through GameObject.CreatePrimitive):
            // "Can't add component because class 'MeshCollider' doesn't exist!", walls and wheels without collision (2026-12-29)
            PlayerSettings.stripEngineCode = false;
            // this editor ships no x86_64 player: the emulator runs the arm64 one (android-35 images translate it)
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;

            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.enableFrameTimingStats = true;   // QualityMenu's automatic mode reads the GPU time
            PlayerSettings.Android.optimizedFramePacing = true;
            RenderSetup.DisableStaticBatching(BuildTarget.Android);   // like the desktop builds: SRP Batcher instead, less memory
            // the GPU Resident Drawer is off: its BatchRendererGroup variants would only double the shader build
            var gs = new SerializedObject(GraphicsSettings.GetGraphicsSettings());
            gs.FindProperty("m_BrgStripping").intValue = (int)BatchRendererGroupStrippingMode.StripAll;
            gs.ApplyModifiedPropertiesWithoutUndo();

            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.runInBackground = false;
            PlayerSettings.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);   // logcat: one line per message, no stack walk
            PlayerSettings.Android.startInFullscreen = true;
            PlayerSettings.Android.renderOutsideSafeArea = true;   // picture under the camera hole; the HUD keeps to Screen.safeArea

            PlayerSettings.Android.preferredInstallLocation = AndroidPreferredInstallLocation.Auto;
            PlayerSettings.Android.forceInternetPermission = false;
            PlayerSettings.Android.forceSDCardPermission = false;
            PlayerSettings.Android.textureCompressionFormats = new[] { TextureCompressionFormat.ASTC };
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            // one module: the whole download was 113 MB (2026-12-29), under Play's 200 MB base module limit. The split into an
            // asset pack also pulls in Play Core, which asks for foreground service, wake lock and boot permissions.
            PlayerSettings.Android.splitApplicationBinary = false;
            // signing is added to the Gradle project (AndroidGradle below), so Unity never writes the password anywhere
            PlayerSettings.Android.useCustomKeystore = false;
            UnityEditor.Android.UserBuildSettings.DebugSymbols.level = Unity.Android.Types.DebugSymbolLevel.SymbolTable;
            UnityEditor.Android.UserBuildSettings.DebugSymbols.format = Unity.Android.Types.DebugSymbolFormat.IncludeInBundle;
        }

        /// <summary>
        /// The template's Mobile pipeline assets lack what the game's look rests on. Baked light needs Adaptive Probe
        /// Volumes, the many street and head lamps need Forward+, and QualityMenu changes cascades / upscaler at runtime,
        /// so those shader variants must already be in the build. No SSAO, depth priming or opaque copy: tile GPUs pay
        /// bandwidth for them.
        /// </summary>
        static void MobilePipeline()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset", new[] { "Assets/Settings" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.Contains("Mobile_")) continue;
                var a = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
                a.supportsHDR = true;
                a.supportsCameraOpaqueTexture = false;
                a.supportsCameraDepthTexture = true;             // soft particles / fog read it like on the desktop
                a.renderScale = .77f;
                a.upscalingFilter = UpscalingFilterSelection.FSR;   // STP is a compute pass, too heavy here
                a.mainLightShadowmapResolution = 2048;
                a.shadowDistance = 60f; a.shadowCascadeCount = 2;   // > 1 keeps the cascade variants
                a.shadowDepthBias = .1f; a.shadowNormalBias = .5f;  // same as the PC asset
                a.gpuResidentDrawerMode = GPUResidentDrawerMode.Disabled;
                var so = new SerializedObject(a);
                void Int(string p, int v) { var sp = so.FindProperty(p); if (sp == null) Debug.LogWarning("[SariDolmus] mobile pipeline: no " + p); else if (sp.propertyType == SerializedPropertyType.Boolean) sp.boolValue = v != 0; else sp.intValue = v; }
                Int("m_LightProbeSystem", (int)LightProbeSystem.ProbeVolumes);
                // the neighbourhood's probes need 1148 pool chunks, the medium pool (67 MB) holds 512: GPU streaming keeps the
                // ones near the camera (about 500 m around) in the pool
                Int("m_ProbeVolumeMemoryBudget", (int)ProbeVolumeTextureMemoryBudget.MemoryBudgetMedium);
                Int("m_SupportProbeVolumeGPUStreaming", 1);
                // disk streaming stays off: a scene switch (other map, kurye mode, "Yeniden başla") while cells were still
                // being read left cancelled requests behind, and ProbeReferenceVolume.UpdateActiveRequests then threw a
                // NullReferenceException in every frame: a frozen picture until the app was killed (emulator, 2026-12-30).
                // The cost: the neighbourhood's L0/L1 probe data (~150 MB) sits in RAM instead of being read on demand
                Int("m_SupportProbeVolumeDiskStreaming", 0);
                Int("m_ProbeVolumeSHBands", (int)ProbeVolumeSHBands.SphericalHarmonicsL1);
                Int("m_SoftShadowsSupported", 1);
                Int("m_SoftShadowQuality", (int)SoftShadowQuality.Low);
                Int("m_AdditionalLightShadowsSupported", 0);
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(a);
                Debug.Log($"[SariDolmus] mobile pipeline: {path} probes={a.lightProbeSystem} cascades={a.shadowCascadeCount} upscaler={a.upscalingFilter}");
            }
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRendererData", new[] { "Assets/Settings" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.Contains("Mobile_")) continue;
                var r = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
                r.renderingMode = RenderingMode.ForwardPlus;
                r.depthPrimingMode = DepthPrimingMode.Disabled;
                EditorUtility.SetDirty(r);
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>Adaptive icon from store/android-icon/{foreground,background}.png (432²); without them the drawn icon of BuildWindows stays.</summary>
        static void Icons()
        {
            string dir = Path.Combine(Repo, "store/android-icon"), fg = Path.Combine(dir, "foreground.png"), bg = Path.Combine(dir, "background.png");
            if (!File.Exists(fg) || !File.Exists(bg)) { Debug.Log("[SariDolmus] adaptive icon: none in " + dir + ", using the drawn icon"); return; }
            Texture2D Load(string src, string name)
            {
                string path = BuildWindows.Gen + "/" + name;
                File.Copy(src, path, true);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                var imp = (TextureImporter)AssetImporter.GetAtPath(path);
                imp.textureType = TextureImporterType.Default; imp.alphaIsTransparency = true; imp.mipmapEnabled = false;
                imp.npotScale = TextureImporterNPOTScale.None; imp.maxTextureSize = 512;
                imp.textureCompression = TextureImporterCompression.Uncompressed; imp.SaveAndReimport();
                return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
            var back = Load(bg, "IconBack.png"); var front = Load(fg, "IconFront.png");
            var icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, AndroidPlatformIconKind.Adaptive);
            foreach (var i in icons) i.SetTextures(back, front);
            PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, AndroidPlatformIconKind.Adaptive, icons);
            Debug.Log($"[SariDolmus] adaptive icon: {icons.Length} sizes from {dir}");
        }
    }

    /// <summary>
    /// Last touches on the generated Gradle project: release signing (read from keystore.properties when Gradle runs; the
    /// password never enters a project file) and the manifests (no network / microphone permissions although the desktop
    /// code has online play and voice chat; Vulkan 1.1 required so Play filters unsupported devices).
    /// </summary>
    class AndroidGradle : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 1000;
        static readonly XNamespace A = "http://schemas.android.com/apk/res/android", T = "http://schemas.android.com/tools";
        static readonly string[] NoPermissions =
        {
            "android.permission.INTERNET", "android.permission.ACCESS_NETWORK_STATE", "android.permission.ACCESS_WIFI_STATE",
            "android.permission.CHANGE_WIFI_MULTICAST_STATE", "android.permission.RECORD_AUDIO", "android.permission.MODIFY_AUDIO_SETTINGS",
            "android.permission.BLUETOOTH", "android.permission.READ_PHONE_STATE", "android.permission.WRITE_EXTERNAL_STORAGE", "android.permission.READ_EXTERNAL_STORAGE",
        };

        public void OnPostGenerateGradleAndroidProject(string unityLibrary)
        {
            string launcher = Path.Combine(unityLibrary, "../launcher");
            Manifest(Path.Combine(unityLibrary, "src/main/AndroidManifest.xml"), false);
            Manifest(Path.Combine(launcher, "src/main/AndroidManifest.xml"), true);
            Sign(Path.Combine(launcher, "build.gradle"));
        }

        static void Manifest(string path, bool launcher)
        {
            var doc = XDocument.Load(path);
            var root = doc.Root;
            root.SetAttributeValue(XNamespace.Xmlns + "tools", T.NamespaceName);
            root.Elements("uses-permission").Where(e => NoPermissions.Contains((string)e.Attribute(A + "name"))).ToList().ForEach(e => e.Remove());
            root.Elements("uses-feature").Where(e => ((string)e.Attribute(A + "name") ?? "").StartsWith("android.hardware.vulkan.version") || (string)e.Attribute(A + "name") == "android.hardware.microphone").ToList().ForEach(e => e.Remove());
            if (launcher)
            {
                // the launcher manifest has the highest merge priority: "remove" also drops what a library asks for
                foreach (var p in NoPermissions)
                    root.AddFirst(new XElement("uses-permission", new XAttribute(A + "name", p), new XAttribute(T + "node", "remove")));
                root.AddFirst(new XElement("uses-feature", new XAttribute(A + "name", "android.hardware.vulkan.version"),
                    new XAttribute(A + "version", "0x401000"), new XAttribute(A + "required", "true"), new XAttribute(T + "replace", "android:required")));
            }
            doc.Save(path);
        }

        static void Sign(string gradle)
        {
            string key = BuildAndroid.KeyFile;
            if (!File.Exists(key)) { Debug.LogWarning("[SariDolmus] no keystore.properties: debug signature"); return; }
            var s = File.ReadAllText(gradle);
            string q = key.Replace("\\", "/");
            string cfg = $@"

    def sdKey = new Properties()
    file('{q}').withInputStream {{ sdKey.load(it) }}
    signingConfigs {{
        sdRelease {{
            def ks = new File(sdKey['storeFile'])
            storeFile ks.absolute ? ks : new File(file('{q}').parentFile, sdKey['storeFile'])
            storePassword sdKey['storePassword']
            keyAlias sdKey['keyAlias']
            keyPassword sdKey['keyPassword']
        }}
    }}";
            int at = s.IndexOf("\n    buildTypes {", StringComparison.Ordinal);
            if (at < 0) throw new BuildFailedException("launcher/build.gradle: no buildTypes block, signing not added");
            s = s.Insert(at, cfg);
            int n = 0;
            s = Regex.Replace(s, @"signingConfig\s*=?\s*signingConfigs\.debug", _ => { n++; return "signingConfig signingConfigs.sdRelease"; });
            if (n == 0) s = Regex.Replace(s, @"(\n        (debug|release) \{)", m => { n++; return m.Value + "\n            signingConfig signingConfigs.sdRelease"; });
            File.WriteAllText(gradle, s);
            Debug.Log($"[SariDolmus] gradle signing added ({n} build types)");
        }
    }
}
#endif
