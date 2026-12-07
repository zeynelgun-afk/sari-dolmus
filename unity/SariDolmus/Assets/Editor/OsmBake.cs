using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace SariDolmus.EditorTools
{
    /// <summary>
    /// Light bake for the real map (Huzurevleri scene). Unlike CityBake the geometry is NOT saved: the city is
    /// built temporarily from the same map file, marked static, the Adaptive Probe Volume is baked against it and
    /// the geometry is deleted again. At runtime OsmCity rebuilds identical geometry in code, and it is lit by the
    /// baked probes (indirect light, alley darkening). No 270 MB of mesh assets; the APV cells are a few MB.
    /// Re-run after changing the map file or OsmCity's output:
    ///   Unity.exe -batchmode -quit -force-d3d12 -projectPath unity/SariDolmus -executeMethod SariDolmus.EditorTools.OsmBake.Bake
    ///   (Linux: -force-vulkan). Bakes the whole-neighbourhood map (Game.FullMapFile).
    /// </summary>
    public static class OsmBake
    {
        const string Gen = "Assets/Generated/Osm";
        const string TempName = "OsmBakeTemp";

        [MenuItem("Sarı Dolmuş/Gerçek haritanın ışığını bake et")]
        public static void Bake()
        {
            if (Application.isPlaying) { Debug.LogWarning("[SariDolmus] Stop Play mode first"); return; }
            RenderSetup.Apply();
            var scene = EditorSceneManager.OpenScene(MapScene.Path, OpenSceneMode.Single);
            foreach (var name in new[] { TempName, "AdaptiveProbeVolume" })
            {
                var old = GameObject.Find(name);
                if (old) Object.DestroyImmediate(old);
            }
            if (AssetDatabase.IsValidFolder(Gen)) AssetDatabase.DeleteAsset(Gen);
            Directory.CreateDirectory(Gen);
            AssetDatabase.Refresh();

            // 1) lighting as at runtime (overcast day), the sun gives baked indirect light
            Rng.Reset();
            var sun = Game.ApplyLighting(false);
            sun.lightmapBakeType = LightmapBakeType.Mixed;
            var sky = RenderSettings.skybox;
            if (sky != null && !EditorUtility.IsPersistent(sky))
            {
                var tex = sky.GetTexture("_MainTex");
                if (tex != null && !EditorUtility.IsPersistent(tex)) AssetDatabase.CreateAsset(tex, Gen + "/SkyGradient.asset");
                AssetDatabase.CreateAsset(sky, Gen + "/OvercastSky.mat");
            }

            // 2) temporary city geometry from the same map file the game loads
            var root = new GameObject(TempName);
            var city = root.AddComponent<OsmCity>();
            city.Build(MapData.Load(Game.FullMapFile));
            Object.DestroyImmediate(city);
            int renderers = 0;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.ContributeGI);
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true)) { r.receiveGI = ReceiveGI.LightProbes; renderers++; }
            foreach (var p in root.GetComponentsInChildren<ReflectionProbe>(true)) Object.DestroyImmediate(p);
            Debug.Log($"[SariDolmus] osm bake: {renderers} static renderers");

            // 3) global APV
            var pvGo = new GameObject("AdaptiveProbeVolume");
            pvGo.AddComponent<ProbeVolume>().mode = ProbeVolume.Mode.Global;

            // 4) lighting settings (same as the grid city)
            var ls = new LightingSettings
            {
                name = "OsmLighting", bakedGI = true, realtimeGI = false,
                lightmapper = LightingSettings.Lightmapper.ProgressiveCPU,
                mixedBakeMode = MixedLightingMode.IndirectOnly,
                directSampleCount = 16, indirectSampleCount = 256, environmentSampleCount = 256, maxBounces = 2,
                lightmapResolution = 4,
            };
            AssetDatabase.CreateAsset(ls, Gen + "/OsmLighting.lighting");
            Lightmapping.lightingSettings = ls;

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            // probe spacing: 3 m on the 1 km map (~22 min, ~200 MB of cell data). The whole neighbourhood (0.7.3) is ~3.4x
            // that area: 4.5 m keeps the probe count, the bake time and the APV memory about the same (APV bricks are
            // 3D: 1.5x the spacing = 1/3.4 the probes). SD_APV_SPACING overrides.
            float spacing = float.TryParse(System.Environment.GetEnvironmentVariable("SD_APV_SPACING"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sp) ? sp : 4.5f;
            Debug.Log($"[SariDolmus] osm bake: map {Game.FullMapFile}, probe spacing {spacing} m");
            CityBake.SetupBakingSet(AssetDatabase.AssetPathToGUID(MapScene.Path), Gen, "Huzurevleri Baking Set", "OsmBakingSet.asset", spacing);

            System.Threading.Timer watchdog = null;
            if (Application.isBatchMode)
                watchdog = new System.Threading.Timer(_ => { System.Console.Error.WriteLine("[SariDolmus] bake watchdog: giving up"); System.Environment.Exit(4); },
                    null, 120 * 60 * 1000, System.Threading.Timeout.Infinite);
            var bakeClock = System.Diagnostics.Stopwatch.StartNew();
            bool ok = Lightmapping.Bake();
            Debug.Log($"[SariDolmus] osm bake took {bakeClock.Elapsed.TotalMinutes:F1} min");
            watchdog?.Dispose();
            int apvFiles = 0;
            foreach (var g in AssetDatabase.FindAssets("t:TextAsset", new[] { "Assets/Scenes", Gen }))
            {
                var p = AssetDatabase.GUIDToAssetPath(g);
                if (p.EndsWith(".bytes") && (p.StartsWith(Gen) || p.Contains(Game.OsmScene))) apvFiles++;
            }
            Debug.Log($"[SariDolmus] osm Lightmapping.Bake = {ok}, APV data files = {apvFiles}");
            ok &= apvFiles > 0;

            // 5) the geometry was only needed for the bake; the game builds it itself
            Object.DestroyImmediate(GameObject.Find(TempName));
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 3);
        }
    }
}
