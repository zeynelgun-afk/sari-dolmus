using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace SariDolmus.EditorTools
{
    /// <summary>
    /// Faz 1: builds the procedural city INTO SampleScene (meshes/materials/textures saved under
    /// Assets/Generated/City), marks it static, adds a global Adaptive Probe Volume with sky occlusion and
    /// box-projected reflection probes per street segment, then bakes lighting.
    /// At runtime Game sees "CityBaked" and only rebuilds gameplay data (CityBuilder.Build(false)).
    /// Batch: tools/unity-test.ps1 method SariDolmus.EditorTools.CityBake.BuildAndBake  (or the menu).
    /// Re-run it whenever CityBuilder output changes.
    /// </summary>
    public static class CityBake
    {
        const string ScenePath = "Assets/Scenes/SampleScene.unity";
        const string Gen = "Assets/Generated/City";

        [MenuItem("Sarı Dolmuş/Şehri sahneye kur ve ışığı bake et")]
        public static void BuildAndBake()
        {
            if (Application.isPlaying) { Debug.LogWarning("[SariDolmus] Stop Play mode first"); return; }
            RenderSetup.Apply();   // APV must be enabled before baking (delayCall may not have run yet in batch mode)
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            foreach (var name in new[] { Game.BakedCityName, "AdaptiveProbeVolume", "StreetProbes" })
            {
                var old = GameObject.Find(name);
                if (old) Object.DestroyImmediate(old);
            }
            if (AssetDatabase.IsValidFolder(Gen)) AssetDatabase.DeleteAsset(Gen);
            Directory.CreateDirectory(Gen);
            AssetDatabase.Refresh();

            // 1) lighting environment identical to runtime, sun contributes baked indirect light
            Rng.Reset();
            var sun = Game.ApplyLighting(false);
            sun.lightmapBakeType = LightmapBakeType.Mixed;

            // 2) city geometry
            var root = new GameObject(Game.BakedCityName);
            var cb = root.AddComponent<CityBuilder>();
            cb.Build(true);
            Object.DestroyImmediate(cb);
            Persist(root);
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject,
                    StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                r.receiveGI = ReceiveGI.LightProbes;   // lit by APV, no lightmap UVs needed

            // skybox material + gradient texture must be assets to survive in the scene
            var sky = RenderSettings.skybox;
            if (sky != null && !EditorUtility.IsPersistent(sky))
            {
                var tex = sky.GetTexture("_MainTex");
                if (tex != null && !EditorUtility.IsPersistent(tex)) AssetDatabase.CreateAsset(tex, Gen + "/SkyGradient.asset");
                AssetDatabase.CreateAsset(sky, Gen + "/OvercastSky.mat");
            }

            // 3) Adaptive Probe Volume covering the whole city
            var pvGo = new GameObject("AdaptiveProbeVolume");
            var pv = pvGo.AddComponent<ProbeVolume>();
            pv.mode = ProbeVolume.Mode.Global;

            // 4) box-projected reflection probes, one per street segment
            CreateStreetProbes();

            // 5) lighting settings
            var ls = new LightingSettings
            {
                name = "CityLighting",
                bakedGI = true,
                realtimeGI = false,
                lightmapper = LightingSettings.Lightmapper.ProgressiveCPU,   // GPU path timed out in batch mode
                mixedBakeMode = MixedLightingMode.IndirectOnly,
                directSampleCount = 16,
                indirectSampleCount = 256,
                environmentSampleCount = 256,
                maxBounces = 2,
                lightmapResolution = 4,
            };
            AssetDatabase.CreateAsset(ls, Gen + "/CityLighting.lighting");
            Lightmapping.lightingSettings = ls;

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            SetupBakingSet(AssetDatabase.AssetPathToGUID(ScenePath));

            // Lightmapping.Bake() retries a failing APV step forever (seen in 6.6); never hang a batch run
            System.Threading.Timer watchdog = null;
            if (Application.isBatchMode)
                watchdog = new System.Threading.Timer(_ => { System.Console.Error.WriteLine("[SariDolmus] bake watchdog: giving up"); System.Environment.Exit(4); },
                    null, 40 * 60 * 1000, System.Threading.Timeout.Infinite);
            bool ok = Lightmapping.Bake();
            watchdog?.Dispose();
            // Bake() can return true even when APV failed; check that cell data was written
            var cells = AssetDatabase.FindAssets("t:TextAsset", new[] { "Assets/Scenes", Gen });
            int apvFiles = 0;
            foreach (var g in cells) if (AssetDatabase.GUIDToAssetPath(g).EndsWith(".bytes")) apvFiles++;
            Debug.Log($"[SariDolmus] Lightmapping.Bake = {ok}, APV data files = {apvFiles}");
            ok &= apvFiles > 0;
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 3);
        }

        /// <summary>Save every in-memory mesh / material / texture under the city as assets.</summary>
        static void Persist(GameObject root)
        {
            var done = new Dictionary<Object, bool>();
            int i = 0;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var m = mf.sharedMesh;
                if (m == null || EditorUtility.IsPersistent(m) || done.ContainsKey(m)) continue;
                done[m] = true;
                AssetDatabase.CreateAsset(m, $"{Gen}/Mesh_{i++:000}.asset");
            }
            i = 0;
            int ti = 0;   // own counter: two same-sized textures of one material used to get the same path and overwrite each other
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                foreach (var mat in r.sharedMaterials)
                {
                    if (mat == null || EditorUtility.IsPersistent(mat) || done.ContainsKey(mat)) continue;
                    done[mat] = true;
                    foreach (var id in mat.GetTexturePropertyNameIDs())
                    {
                        var tex = mat.GetTexture(id);
                        if (tex == null || EditorUtility.IsPersistent(tex) || done.ContainsKey(tex)) continue;
                        done[tex] = true;
                        AssetDatabase.CreateAsset(tex, $"{Gen}/Tex_{ti++:000}_{tex.width}x{tex.height}.asset");
                    }
                    var safe = string.IsNullOrEmpty(mat.name) ? "Mat" : mat.name;
                    foreach (var c in Path.GetInvalidFileNameChars()) safe = safe.Replace(c, '_');
                    safe = safe.Replace(' ', '_');
                    AssetDatabase.CreateAsset(mat, $"{Gen}/{safe}_{i++:000}.mat");
                }
        }

        static void CreateStreetProbes()
        {
            var parent = new GameObject("StreetProbes");
            float len = City.B + City.RD, width = City.RD + 2 * City.SW + 8;
            for (int r = 0; r <= City.N; r++)
                for (int b = 0; b < City.N; b++)
                {
                    float road = City.RoadC(r), along = City.BlockC(b);
                    Probe(parent.transform, new Vector3(road, 6, along), new Vector3(width, 30, len));   // N-S street
                    Probe(parent.transform, new Vector3(along, 6, road), new Vector3(len, 30, width));   // E-W street
                }
        }

        static void Probe(Transform parent, Vector3 pos, Vector3 size)
        {
            var go = new GameObject("Probe");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var p = go.AddComponent<ReflectionProbe>();
            // Realtime + rendered once at startup by ReflectionProbeWarmup: baking 40 probes in batch mode hit
            // D3D12 fence timeouts (≈10 min per probe), and the city is static anyway.
            p.mode = ReflectionProbeMode.Realtime;
            p.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            p.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            p.boxProjection = true;
            p.size = size;
            p.center = new Vector3(0, size.y / 2 - 6, 0);
            p.resolution = 128;
            p.blendDistance = 4;
        }

        /// <summary>
        /// Single-scene APV baking set with sky occlusion. The relevant ProbeVolumeBakingSet members
        /// (SetDefaults, AddScene, singleSceneMode) are internal in URP 17.6, hence reflection.
        /// </summary>
        static void SetupBakingSet(string sceneGuid) => SetupBakingSet(sceneGuid, Gen, "SampleScene Baking Set", "CityBakingSet.asset", 2f);

        internal static void SetupBakingSet(string sceneGuid, string folder, string setName, string file, float minProbeDistance)
        {
            var set = ScriptableObject.CreateInstance<ProbeVolumeBakingSet>();
            const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var t = typeof(ProbeVolumeBakingSet);
            t.GetMethod("SetDefaults", F, null, System.Type.EmptyTypes, null)?.Invoke(set, null);
            t.GetField("singleSceneMode", F)?.SetValue(set, true);
            // Sky occlusion uses GPU ray tracing: under D3D11 its .urtshader fails to load, under batch D3D12 it
            // triggers a GPU timeout (device removed). Environment light baked into the probes is already
            // occluded by the buildings, which is what darkens the alleys; sky occlusion only matters for a
            // sky that changes at runtime.
            set.skyOcclusion = false;
            set.minDistanceBetweenProbes = minProbeDistance;   // 1 m default is overkill for 3 m-wide streets; 8x fewer probes at 2 m
            // Virtual Offset also runs on GPU ray tracing (same failure); probes stuck in geometry are handled by
            // dilation instead. `settings` is an internal struct field → reflection.
            var sf = t.GetField("settings", F);
            if (sf != null)
            {
                object s = sf.GetValue(set);                                   // boxed struct (internal type)
                var vf = s.GetType().GetField("virtualOffsetSettings", F);
                object vo = vf.GetValue(s);
                vo.GetType().GetField("useVirtualOffset", F).SetValue(vo, false);
                vf.SetValue(s, vo);
                sf.SetValue(set, s);
            }
            else Debug.LogWarning("[SariDolmus] ProbeVolumeBakingSet.settings not found; virtual offset stays on");
            set.name = setName;
            AssetDatabase.CreateAsset(set, folder + "/" + file);
            var add = t.GetMethod("AddScene", F);
            if (add == null) { Debug.LogError("[SariDolmus] ProbeVolumeBakingSet.AddScene not found (URP API changed?)"); return; }
            var ps = add.GetParameters();
            add.Invoke(set, ps.Length == 1 ? new object[] { sceneGuid } : new object[] { sceneGuid, null });
            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssets();
        }
    }
}
