using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SariDolmus.EditorTools
{
    /// <summary>
    /// The real-map scene (docs/HARITA_OSM.md): an empty scene named after the map; Game builds the OpenStreetMap
    /// neighbourhood into it at runtime (scene name == Game.OsmScene). Kept separate from SampleScene so the grid
    /// city's baked lighting (APV, reflection probes) never lights the other map.
    ///   Unity.exe -batchmode -quit -projectPath unity/SariDolmus -executeMethod SariDolmus.EditorTools.MapScene.Create
    /// </summary>
    public static class MapScene
    {
        public const string Path = "Assets/Scenes/" + Game.OsmScene + ".unity";
        public const string GridPath = "Assets/Scenes/SampleScene.unity";

        [MenuItem("Sarı Dolmuş/Huzurevleri sahnesini oluştur")]
        public static void Create()
        {
            if (!File.Exists(Path))
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
                EditorSceneManager.SaveScene(scene, Path);
            }
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (var p in new[] { GridPath, Path })
                if (!list.Exists(s => s.path == p)) list.Add(new EditorBuildSettingsScene(p, true));
            EditorBuildSettings.scenes = list.ToArray();
            AssetDatabase.SaveAssets();
            Debug.Log("[SariDolmus] map scene ready: " + Path + " (build list: " + list.Count + " scenes)");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
    }
}
