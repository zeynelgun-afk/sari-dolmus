using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SariDolmus
{
    /// <summary>
    /// Graphics quality Düşük / Orta / Yüksek. Trades detail for CPU/GPU load at runtime:
    /// render scale (STP upscales back), shadow distance/resolution/cascades, draw distance of the small
    /// "detail" layer, camera far plane, how far street-lamp lights stay on at night, and costly post effects.
    /// Mode (Settings → Görüntü kalitesi, saved): Otomatik (default) starts at Yüksek and steps down one level when
    /// the frame rate stays under ~42 fps, back up after a calm minute; or a fixed level. G cycles fixed levels.
    /// The pipeline asset is a project asset: original values are restored when play stops, so the editor
    /// settings (RenderSetup.cs) stay the source of truth.
    /// </summary>
    public static class QualityMenu
    {
        public enum Level { Dusuk, Orta, Yuksek }
        public static Level Current = Level.Yuksek;
        public static string Name => Current == Level.Dusuk ? "Düşük" : Current == Level.Orta ? "Orta" : "Yüksek";
        public static bool Auto => GameSettings.Quality == 0;
        /// <summary>HUD label: "Otomatik: Yüksek" or the fixed level.</summary>
        public static string Label => Auto ? AutoLabels[(int)Current] : Name;
        static readonly string[] AutoLabels = { "Otomatik: Düşük", "Otomatik: Orta", "Otomatik: Yüksek" };
        public static readonly string[] ModeNames = { "Otomatik (en yüksekten başlar)", "Yüksek", "Orta", "Düşük" };
        /// <summary>Street lamps further than this from the camera keep their light off (Atmosphere).</summary>
        public static float LampLightRadius => Current == Level.Dusuk ? 35f : Current == Level.Orta ? 70f : 120f;

        static UniversalRenderPipelineAsset asset;
        static (float scale, float shadowDist, int shadowRes, int cascades) original;
        static bool saved;
        static Camera lastCam; static MotionBlur lastBlur; static FilmGrain lastGrain;

        public static void Init()
        {
            asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset != null && !saved)
            {
                original = (asset.renderScale, asset.shadowDistance, asset.mainLightShadowmapResolution, asset.shadowCascadeCount);
                originalUpscaler = asset.upscalingFilter;
                saved = true;
                Application.quitting += Restore;
            }
            Current = LevelForMode(GameSettings.Quality);
            frames = 0; sum = 0; calm = 0;
        }

        static Level LevelForMode(int mode) => mode == 3 ? Level.Dusuk : mode == 2 ? Level.Orta : Level.Yuksek;   // 0 auto starts high
        static int ModeForLevel(Level l) => l == Level.Dusuk ? 3 : l == Level.Orta ? 2 : 1;

        /// <summary>G key: next fixed level (leaves the automatic mode), saved.</summary>
        public static void Cycle(Camera cam, MotionBlur blur, FilmGrain grain)
        {
            Current = (Level)(((int)Current + 1) % 3);
            GameSettings.Quality = ModeForLevel(Current);
            Apply(cam, blur, grain);
            Hud.Toast("Kalite: " + Name);
        }

        /// <summary>Settings menu: 0 Otomatik, 1 Yüksek, 2 Orta, 3 Düşük.</summary>
        public static void SetMode(int mode)
        {
            GameSettings.Quality = mode;
            Current = LevelForMode(mode);
            frames = 0; sum = 0; calm = 0;
            Apply(lastCam, lastBlur, lastGrain);
        }

        // ---------- automatic mode ----------
        static int frames; static float sum, calm, sinceDrop = 999f;

        /// <summary>Called every frame by Game (real time). Averages 4 s windows; ignores frozen menus.</summary>
        public static void Tick(float unscaledDt, bool running)
        {
            // window resized / fullscreen toggled: the pixel budget gives a different render scale
            if (asset != null && (Screen.width != shownW || Screen.height != shownH)) Apply(lastCam, lastBlur, lastGrain);
            if (!Auto || !running || unscaledDt <= 0 || unscaledDt > .5f) return;
            sinceDrop += unscaledDt;
            frames++; sum += unscaledDt;
            if (sum < 4f) return;
            float fps = frames / sum;
            frames = 0; sum = 0;
            if (fps < 42f && Current != Level.Dusuk)
            {
                Current--; sinceDrop = 0; calm = 0;
                Apply(lastCam, lastBlur, lastGrain);
                Hud.Toast("Kalite otomatik düşürüldü: " + Name);
            }
            else if (fps > 57f && Current != Level.Yuksek && sinceDrop > 60f)
            {
                calm += 4f;
                if (calm >= 20f) { Current++; calm = 0; sinceDrop = 0; Apply(lastCam, lastBlur, lastGrain); Hud.Toast("Kalite otomatik yükseltildi: " + Name); }
            }
            else calm = 0;
        }

        public static void Apply(Camera cam, MotionBlur blur, FilmGrain grain)
        {
            lastCam = cam; lastBlur = blur; lastGrain = grain;
            if (asset != null)
            {
                switch (Current)
                {
                    case Level.Dusuk: asset.renderScale = .6f; asset.shadowDistance = 60f; asset.mainLightShadowmapResolution = 1024; asset.shadowCascadeCount = 2; break;
                    case Level.Orta: asset.renderScale = .77f; asset.shadowDistance = 100f; asset.mainLightShadowmapResolution = 2048; asset.shadowCascadeCount = 3; break;
                    default: asset.renderScale = 1f; asset.shadowDistance = 150f; asset.mainLightShadowmapResolution = 4096; asset.shadowCascadeCount = 4; break;
                }
                // pixel budget: a high-resolution laptop screen (2880×1659 = 4.8 MP on an integrated GPU) rendered
                // at .77 was 3.7× the pixels of 720p. Cap the internal resolution per level; STP upscales to the screen.
                float budget = Current == Level.Dusuk ? 1280 * 720 : Current == Level.Orta ? 1600 * 900 : 1920 * 1080;
                float px = Mathf.Max(1, Screen.width * Screen.height);
                asset.renderScale = Mathf.Clamp(Mathf.Min(asset.renderScale, Mathf.Sqrt(budget / px)), .4f, 1f);
                shownW = Screen.width; shownH = Screen.height;
                // upscaler: STP looks best but is heavy on integrated GPUs; FSR 1 cut GPU time ~34 % on Düşük
                // (Iris Xe, 2880×1659, AutoShot A/B 2026-11-28). Yüksek keeps the project's STP.
                asset.upscalingFilter = Current == Level.Yuksek ? originalUpscaler : UpscalingFilterSelection.FSR;
                SetSsao(Current);
            }
            if (cam != null)
            {
                var d = new float[32];
                d[MeshBatch.DetailLayer] = Current == Level.Dusuk ? 45f : Current == Level.Orta ? 80f : 140f;
                cam.layerCullDistances = d;   // (layerCullSpherical is built-in-renderer only; URP uses planar distances)
                cam.farClipPlane = Current == Level.Dusuk ? 260f : Current == Level.Orta ? 400f : 600f;
                // fog distance itself is driven by Atmosphere (weather), clamped to this far plane there
            }
            if (blur != null) blur.active = Current != Level.Dusuk;
            if (grain != null) grain.active = Current == Level.Yuksek;
            // alpha-clipped leaf shadows are costly (≈17 % of GPU time on Düşük in the same A/B): trees stop casting there
            Atmosphere.Current?.SetTreeShadows(Current != Level.Dusuk);
        }

        static int shownW, shownH;
        static UpscalingFilterSelection originalUpscaler = UpscalingFilterSelection.STP;
        /// <summary>Tests / HUD: the render scale actually in use.</summary>
        public static float RenderScale => asset != null ? asset.renderScale : 1f;

        // ---------- SSAO (renderer feature): off on Düşük, half resolution on Orta ----------
        static ScriptableRendererFeature ssao; static bool ssaoSearched;
        static object ssaoSettings; static System.Reflection.FieldInfo ssaoDownsample;
        static bool ssaoOrigActive, ssaoOrigDown, ssaoSaved;

        static void SetSsao(Level l)
        {
            if (!ssaoSearched)
            {
                ssaoSearched = true;
                try
                {
                    // URP keeps the renderer's feature list non-public; the asset is ours (PC_Renderer), so look it up once
                    var renderer = asset.GetRenderer(0);
                    var prop = typeof(ScriptableRenderer).GetProperty("rendererFeatures", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    if (renderer != null && prop?.GetValue(renderer) is System.Collections.Generic.List<ScriptableRendererFeature> list)
                        foreach (var f in list) if (f != null && f.GetType().Name == "ScreenSpaceAmbientOcclusion") ssao = f;
                    if (ssao != null)
                    {
                        var sf = ssao.GetType().GetField("m_Settings", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                        ssaoSettings = sf?.GetValue(ssao);
                        ssaoDownsample = ssaoSettings?.GetType().GetField("Downsample", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                        ssaoOrigActive = ssao.isActive;
                        if (ssaoDownsample != null) ssaoOrigDown = (bool)ssaoDownsample.GetValue(ssaoSettings);
                        ssaoSaved = true;
                    }
                }
                catch (System.Exception e) { Debug.LogWarning("[SariDolmus] SSAO lookup: " + e.Message); }
            }
            if (ssao == null) return;
            ssao.SetActive(l != Level.Dusuk);
            if (ssaoDownsample != null) ssaoDownsample.SetValue(ssaoSettings, l != Level.Yuksek);   // the settings object is a class: no write-back
        }

        static void Restore()
        {
            if (asset == null || !saved) return;
            asset.renderScale = original.scale; asset.shadowDistance = original.shadowDist;
            asset.mainLightShadowmapResolution = original.shadowRes; asset.shadowCascadeCount = original.cascades;
            asset.upscalingFilter = originalUpscaler;
            if (ssaoSaved && ssao != null)
            {
                ssao.SetActive(ssaoOrigActive);
                if (ssaoDownsample != null) ssaoDownsample.SetValue(ssaoSettings, ssaoOrigDown);
            }
        }
    }
}
