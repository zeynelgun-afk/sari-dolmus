using System.Reflection;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SariDolmus.EditorTools
{
    /// <summary>
    /// Faz 0 render settings as code (see docs/GERCEKCILIK_PLANI.md). Applied idempotently on every editor
    /// domain load, so the open editor and the test mirror converge to the same settings without
    /// hand-editing .asset YAML. Change a value here, not in the inspector.
    /// </summary>
    [InitializeOnLoad]
    public static class RenderSetup
    {
        static RenderSetup() => EditorApplication.delayCall += Apply;

        [MenuItem("Sarı Dolmuş/Render ayarlarını uygula")]
        public static void Apply()
        {
            bool changed = false;
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset", new[] { "Assets/Settings" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var a = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
                if (a == null || !path.Contains("PC_")) continue;   // the Mobile asset keeps its cheap defaults
                changed |= Set(a.shadowDistance, 120f, v => a.shadowDistance = v);
                changed |= Set(a.shadowCascadeCount, 4, v => a.shadowCascadeCount = v);
                changed |= Set(a.mainLightShadowmapResolution, 4096, v => a.mainLightShadowmapResolution = v);
                changed |= Set(a.upscalingFilter, UpscalingFilterSelection.STP, v => a.upscalingFilter = v);
                changed |= Set(a.renderScale, .77f, v => a.renderScale = v);
                // GPU Resident Drawer OFF (2026-12-07): on the Radeon 890M (Vulkan) the same frame drew 4.4 ms GPU and
                // ~3 ms main thread faster without it (paired A/B in PerfBench, street view, Yüksek), and it ignores
                // Camera.layerCullDistances. FarCull does the distance culling either way. SRP Batcher stays on.
                changed |= Set(a.gpuResidentDrawerMode, GPUResidentDrawerMode.Disabled, v => a.gpuResidentDrawerMode = v);
                // GPU occlusion culling OFF: in the interactive editor it culled the whole city for the main camera
                // (only TextMesh and the minimap camera still drew). Re-test with AutoShot before enabling again.
                changed |= Set(a.gpuResidentDrawerEnableOcclusionCullingInCameras, false, v => a.gpuResidentDrawerEnableOcclusionCullingInCameras = v);
                changed |= Set(a.supportsHDR, true, v => a.supportsHDR = v);
                // Faz 1: Adaptive Probe Volumes (setter is internal → serialized property)
                var so = new SerializedObject(a);
                var lps = so.FindProperty("m_LightProbeSystem");
                if (lps != null && lps.intValue != (int)LightProbeSystem.ProbeVolumes)
                { lps.intValue = (int)LightProbeSystem.ProbeVolumes; so.ApplyModifiedPropertiesWithoutUndo(); changed = true; }
                if (changed) EditorUtility.SetDirty(a);
            }

            // (former) GPU Resident Drawer prerequisites, kept so it can be switched back on: all BRG shader variants, no static batching
            // (EditorGraphicsSettings.batchRendererGroupShaderStrippingMode is read-only, so go through the serialized asset)
            if (EditorGraphicsSettings.batchRendererGroupShaderStrippingMode != BatchRendererGroupStrippingMode.KeepAll)
            {
                var gs = new SerializedObject(GraphicsSettings.GetGraphicsSettings());
                var brg = gs.FindProperty("m_BrgStripping");
                if (brg != null) { brg.intValue = (int)BatchRendererGroupStrippingMode.KeepAll; gs.ApplyModifiedPropertiesWithoutUndo(); changed = true; }
            }
            changed |= DisableStaticBatching(BuildTarget.StandaloneWindows64);

            // Depth priming Auto on the PC renderer (recommended with GRD + Forward+)
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRendererData", new[] { "Assets/Settings" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.Contains("PC_")) continue;
                var so = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(path));
                var dp = so.FindProperty("m_DepthPrimingMode");
                if (dp != null && dp.intValue != 1) { dp.intValue = 1; so.ApplyModifiedPropertiesWithoutUndo(); changed = true; }
            }

            if (changed)
            {
                AssetDatabase.SaveAssets();
                Debug.Log("[SariDolmus] Render settings applied (Faz 0)");
            }
        }

        static bool Set<T>(T current, T wanted, System.Action<T> setter)
        {
            if (Equals(current, wanted)) return false;
            setter(wanted);
            return true;
        }

        /// <summary>PlayerSettings.SetBatchingForPlatform is internal; reach it by reflection (no public API in 6.6).</summary>
        internal static bool DisableStaticBatching(BuildTarget target)
        {
            var t = typeof(PlayerSettings);
            var get = t.GetMethod("GetBatchingForPlatform", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            var set = t.GetMethod("SetBatchingForPlatform", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (get == null || set == null) { Debug.LogWarning("[SariDolmus] Could not reach PlayerSettings batching API; disable Static Batching by hand."); return false; }
            var args = new object[] { target, 0, 0 };
            get.Invoke(null, args);
            int stat = (int)args[1], dyn = (int)args[2];
            if (stat == 0) return false;
            set.Invoke(null, new object[] { target, 0, dyn });
            return true;
        }
    }
}
