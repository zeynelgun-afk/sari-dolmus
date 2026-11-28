using UnityEditor;
using UnityEngine;

namespace SariDolmus.EditorTools
{
    /// <summary>Dumps the persisted ground materials of the baked city (shader, keywords, textures and their colour space).</summary>
    public static class BakeDiagnostics
    {
        public static void DumpMaterials()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Generated/City" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null || !(m.name.StartsWith("Asphalt") || m.name.StartsWith("Sidewalk") || m.name.StartsWith("Grass") || m.name.StartsWith("Plaster0"))) continue;
                Debug.Log($"[Diag] {m.name} shader={m.shader.name} kw=[{string.Join(",", m.shaderKeywords)}] base={m.GetColor("_BaseColor")} smooth={m.GetFloat("_Smoothness")} bumpScale={m.GetFloat("_BumpScale")}");
                foreach (var id in m.GetTexturePropertyNames())
                {
                    var t = m.GetTexture(id) as Texture2D;
                    if (t == null) continue;
                    Debug.Log($"[Diag]   {id}: {t.name} {t.width}x{t.height} fmt={t.format} gfx={t.graphicsFormat} sRGB={UnityEngine.Experimental.Rendering.GraphicsFormatUtility.IsSRGBFormat(t.graphicsFormat)} path={AssetDatabase.GetAssetPath(t)}");
                }
            }
            EditorApplication.Exit(0);
        }
    }
}
