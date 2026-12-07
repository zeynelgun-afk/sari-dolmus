using UnityEditor;
using UnityEngine;

namespace SariDolmus.EditorTools
{
    /// <summary>
    /// Batch-mode entry points. Compile errors stop Unity before -executeMethod runs and it exits non-zero,
    /// so reaching CompileCheck means all scripts compiled.
    ///   Unity.exe -batchmode -nographics -quit -projectPath unity/SariDolmus -executeMethod SariDolmus.EditorTools.BatchTools.CompileCheck -logFile unity/Logs/batch.log
    /// </summary>
    public static class BatchTools
    {
        public static void CompileCheck()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            bool failed = EditorUtility.scriptCompilationFailed;
            Debug.Log(failed ? "[SariDolmus] COMPILE FAILED" : "[SariDolmus] COMPILE OK");
            EditorApplication.Exit(failed ? 1 : 0);
        }

        /// <summary>
        /// Plays SampleScene and lets AutoShot drive the bus and save screenshots. Run WITHOUT -quit and -nographics:
        ///   Unity.exe -batchmode -projectPath unity/SariDolmus -executeMethod SariDolmus.EditorTools.BatchTools.PlaySnapshots -sdShots &lt;absDir&gt; -logFile unity/Logs/play.log
        /// AutoShot exits the editor when finished; a 4-minute watchdog exits with code 2 if it hangs.
        /// </summary>
        public static void PlaySnapshots()
        {
            // -sdMap Huzurevleri: test the real-map scene instead of the grid city
            var args = System.Environment.GetCommandLineArgs();
            int mi = System.Array.IndexOf(args, "-sdMap");
            string scene = mi >= 0 && mi + 1 < args.Length ? "Assets/Scenes/" + args[mi + 1] + ".unity" : "Assets/Scenes/SampleScene.unity";
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scene);
            EditorApplication.isPlaying = true;
        }

        /// <summary>
        /// One-time MCP for Unity setup (EditorPrefs are per machine): HTTP Local on port 8090, because 8080 is taken
        /// by another program on this PC, and auto-start the server + bridge when the project opens.
        /// Claude Code side: claude mcp add UnityMCP -s local --transport http http://127.0.0.1:8090/mcp
        /// The same prefs can be written without the editor: HKCU\Software\Unity Technologies\Unity Editor 5.x,
        /// value names "&lt;key&gt;_h&lt;hash&gt;" where hash = djb2-xor (h = h*33 ^ c, seed 5381, uint32), e.g.
        /// MCPForUnity.HttpUrl_h1802602754 (binary UTF-8 + NUL), MCPForUnity.AutoStartOnLoad_h2539145689 (DWORD 1).
        /// </summary>
        [MenuItem("Sarı Dolmuş/MCP ayarlarını uygula (port 8090, otomatik başlat)")]
        public static void SetupMcp()
        {
            EditorPrefs.SetBool("MCPForUnity.UseHttpTransport", true);
            EditorPrefs.SetString("MCPForUnity.HttpUrl", "http://127.0.0.1:8090");
            EditorPrefs.SetBool("MCPForUnity.AutoStartOnLoad", true);
            Debug.Log("[SariDolmus] MCP prefs: http://127.0.0.1:8090, auto-start on load");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        [MenuItem("Sarı Dolmuş/Modelleri yeniden içe aktar")]
        public static void ReimportModels()
        {
            AssetDatabase.ImportAsset("Assets/Resources/Models", ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
            Debug.Log("[SariDolmus] Models reimported");
        }
    }

    /// <summary>Watchdog for PlaySnapshots; re-registered after the play-mode domain reload.</summary>
    [InitializeOnLoad]
    static class SnapshotWatchdog
    {
        static SnapshotWatchdog()
        {
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sdShots") < 0) return;
            EditorApplication.update += () =>
            {
                if (EditorApplication.timeSinceStartup > 600) { Debug.LogError("[SariDolmus] PlaySnapshots timeout"); EditorApplication.Exit(2); }
            };
        }
    }

    /// <summary>
    /// Import rules for Blender exports in Assets/Resources/Models: metre scale, axis conversion baked
    /// into the mesh (no -90° X on the root), materials from the FBX material description.
    /// </summary>
    public class ModelImportRules : AssetPostprocessor
    {
        // bump when the rules change: Unity then reimports the models with them (2: opaque alpha-clipped foliage)
        public override uint GetVersion() => 6;

        void OnPreprocessModel()
        {
            if (!assetPath.Replace('\\', '/').Contains("/Resources/Models/")) return;
            var mi = (ModelImporter)assetImporter;
            mi.globalScale = 1f;
            mi.useFileScale = true;
            mi.bakeAxisConversion = true;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.importAnimation = assetPath.Contains("Person");
            // the driver's arms are skinned: keep the skeleton as plain transforms (DriverArms.cs bends them by IK)
            if (assetPath.Contains("DriverArms")) { mi.animationType = ModelImporterAnimationType.Generic; mi.optimizeGameObjects = false; mi.importAnimation = false; }
            // vehicles stay readable: OsmCity merges parked cars into a few combined meshes (CombineMeshes needs CPU data);
            // so do the Blender kits (5: building and street parts merged per 60 m cell, World/BuildingKit.cs; 6: mosques,
            // parks, front gardens, World/OsmExtras.cs)
            string file = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            mi.isReadable = file == "Car" || file == "Van" || file == "Pickup" || file == "BuildingKit" || file == "StreetKit"
                            || file == "Mosque" || file == "ParkKit" || file == "GardenKit";
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.importNormals = ModelImporterNormals.Import;
        }

        /// <summary>
        /// Blender material names drive the URP setup: Leaf*/Frond* → alpha-clipped, double-sided foliage;
        /// Glass → alpha-blended. (Runtime code may still tweak colours per instance.)
        /// </summary>
        void OnPostprocessMaterial(Material m)
        {
            if (!assetPath.Replace('\\', '/').Contains("/Resources/Models/")) return;
            string n = m.name.ToLowerInvariant();
            if (n.StartsWith("leaf") && !n.Contains("inner") || n.StartsWith("frond"))
            {
                // opaque + alpha clip: the importer makes textured-alpha materials Transparent/Premultiply, which keeps
                // specular on fully clear texels → ghostly glossy rectangles around glossy leaves (turunç, 2026-11-28)
                m.SetFloat("_Surface", 0); m.SetFloat("_Blend", 0); m.SetFloat("_ZWrite", 1);
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One); m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
                m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.DisableKeyword("_ALPHAPREMULTIPLY_ON"); m.DisableKeyword("_ALPHAMODULATE_ON");
                m.SetOverrideTag("RenderType", "TransparentCutout");
                m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", .45f); m.EnableKeyword("_ALPHATEST_ON");
                m.SetFloat("_Cull", 0);   // double-sided
                m.SetFloat("_Smoothness", .15f); m.SetFloat("_Metallic", 0);
                // no specular / sky reflection on leaf cards: with the crown normals facing the sky whole cards lit up as
                // pale sheets (turunç); foliage reads better matte, and it is cheaper
                m.SetFloat("_SpecularHighlights", 0); m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                m.SetFloat("_EnvironmentReflections", 0); m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            }
            else if (n.Contains("glass"))
            {
                SariDolmus.MatLib.MakeTransparent(m, .4f);
            }
        }
    }
}
