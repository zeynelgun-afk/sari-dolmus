using System.Collections.Generic;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Runtime material + procedural texture factory. No external assets:
    /// textures are generated here (Unity counterpart of ctex() in index.html).
    /// Uses URP/Lit when the URP pipeline is active, Standard otherwise.
    /// </summary>
    public static class MatLib
    {
        static Shader lit;
        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();

        static Shader Lit
        {
            get
            {
                if (lit == null) lit = Shader.Find("Universal Render Pipeline/Lit");
                if (lit == null) lit = Shader.Find("Standard");
                return lit;
            }
        }

        public static Material Make(Color c, float smooth = 0.2f, float metal = 0f, Texture2D tex = null, Vector2? tiling = null)
        {
            var m = new Material(Lit);
            m.enableInstancing = true;
            SetColor(m, c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            if (tex != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
                var t = tiling ?? Vector2.one;
                if (m.HasProperty("_BaseMap")) m.SetTextureScale("_BaseMap", t);
                if (m.HasProperty("_MainTex")) m.SetTextureScale("_MainTex", t);
            }
            return m;
        }

        /// <summary>Cached flat-colour material (same colour+params → same material, better batching).</summary>
        public static Material Flat(Color c, float smooth = 0.2f, float metal = 0f)
        {
            string key = ColorUtility.ToHtmlStringRGBA(c) + smooth.ToString("F2") + metal.ToString("F2");
            if (!cache.TryGetValue(key, out var m)) { m = Make(c, smooth, metal); cache[key] = m; }
            return m;
        }

        public static Material Emissive(Color c, Color e, float intensity)
        {
            var m = Make(c, 0.8f);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", e * intensity);
            return m;
        }

        /// <summary>
        /// Opaque "screen" showing a texture at its own brightness (mirror glass with a camera's HDR render texture):
        /// black Lit with the texture as emission map. Lit + _EMISSION (instanced) is a variant the player already
        /// ships (indicator lamps, shader keep list); URP/Unlit may not be in the build at all.
        /// </summary>
        public static Material Screen(Texture tex, float gain)
        {
            var m = Make(Color.black, 0f);
            m.EnableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.white * gain);
            if (m.HasProperty("_EmissionMap")) m.SetTexture("_EmissionMap", tex);
            return m;
        }

        public static void SetColor(Material m, Color c)
        {
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        /// <summary>Switch a URP/Lit material to alpha-blended transparency (used for window glass).</summary>
        public static void MakeTransparent(Material m, float alpha, float smooth = 0.95f)
        {
            if (m.HasProperty("_Surface"))
            {
                m.SetFloat("_Surface", 1);
                m.SetFloat("_Blend", 0);
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
                m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0);
                // No "preserve specular" premultiply: URP's material validation adds _ALPHAPREMULTIPLY_ON to saved
                // materials when it is on, so the build only kept that variant; runtime materials (without the
                // keyword) fell back to the opaque one in the player and drew black (windscreen rain layer, 2026-11-29)
                if (m.HasProperty("_BlendModePreserveSpecular")) m.SetFloat("_BlendModePreserveSpecular", 0);
                m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                m.SetOverrideTag("RenderType", "Transparent");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.DisableKeyword("_ALPHATEST_ON");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            Color c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : (m.HasProperty("_Color") ? m.GetColor("_Color") : Color.black);
            c.a = alpha;
            SetColor(m, c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        }

        public static void SetEmission(Material m, Color e)
        {
            m.EnableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", e);
        }

        public static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);

        // ---------- normal maps (Faz 4) ----------
        // Height functions use Perlin + an integer hash, NOT Rng, so adding them does not shift the city layout.

        /// <summary>Deterministic white noise in [0,1) from integer coordinates.</summary>
        public static float Hash(int x, int y, int seed = 0)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777216f;
            }
        }

        public delegate float HeightFn(int x, int y);

        /// <summary>
        /// Tangent-space normal map from a tileable height function. Encoded for URP's UnpackNormalRGorAG
        /// (R = x, G = y, A = 1) in a linear texture.
        /// </summary>
        public static Texture2D NormalMap(int w, int h, HeightFn height, float strength)
        {
            if (DryRun) return FlatNormal;   // height functions are Rng-free, nothing to consume
            var hs = new float[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) hs[y * w + x] = height(x, y);
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true, true) { wrapMode = TextureWrapMode.Repeat, anisoLevel = 8, name = "Normal" };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float l = hs[y * w + (x - 1 + w) % w], r = hs[y * w + (x + 1) % w];
                    float d = hs[((y - 1 + h) % h) * w + x], u = hs[((y + 1) % h) * w + x];
                    var n = new Vector3((l - r) * strength, (d - u) * strength, 1f).normalized;
                    px[y * w + x] = new Color(n.x * .5f + .5f, n.y * .5f + .5f, 1f, 1f);
                }
            t.SetPixels(px); Finish(t);
            return t;
        }

        // ---------- memory ----------
        /// <summary>
        /// When true (baked city present: geometry comes from the scene), texture generators still evaluate their
        /// pixel functions so Rng is consumed identically, but allocate nothing and return a 1x1 placeholder.
        /// </summary>
        public static bool DryRun;
        static Texture2D flatNormal, white;
        static Texture2D FlatNormal => flatNormal ? flatNormal : flatNormal = Solid1(new Color(.5f, .5f, 1f, 1f), true);
        static Texture2D White => white ? white : white = Solid1(Color.white, false);
        static Texture2D Solid1(Color c, bool linear) { var t = new Texture2D(1, 1, TextureFormat.RGBA32, false, linear); t.SetPixel(0, 0, c); t.Apply(false, true); return t; }

        /// <summary>
        /// Upload to the GPU; at runtime also drop the CPU copy (halves texture RAM). In edit mode the copy is kept,
        /// because CityBake saves these textures as assets.
        /// </summary>
        static void Finish(Texture2D t) => t.Apply(true, Application.isPlaying);

        public static void SetNormal(Material m, Texture2D normal, float scale = 1f)
        {
            if (!m.HasProperty("_BumpMap")) return;
            m.SetTexture("_BumpMap", normal);
            m.SetFloat("_BumpScale", scale);
            m.EnableKeyword("_NORMALMAP");
        }

        public static Texture2D AsphaltNormal() => NormalMap(256, 256, (x, y) =>
            Hash(x, y, 1) * .6f + Mathf.PerlinNoise(x * .09f, y * .09f) * .8f + (Hash(x / 3, y / 3, 2) > .93f ? .5f : 0f), 2.2f);

        /// <summary>Slab joints recessed, slight per-slab tilt.</summary>
        public static Texture2D SidewalkNormal() => NormalMap(128, 128, (x, y) =>
        {
            bool joint = x % 64 < 2 || y % 64 < 2;
            float slab = Hash(x / 64, y / 64, 3) * (x % 64) / 64f * .4f;
            return joint ? 0f : 1f + slab + Hash(x, y, 4) * .08f;
        }, 3f);

        public static Texture2D PlasterNormal() => NormalMap(256, 256, (x, y) =>
            Mathf.PerlinNoise(x * .05f, y * .05f) * .8f + Mathf.PerlinNoise(x * .21f + 7, y * .21f) * .3f + Hash(x, y, 5) * .25f, 1.6f);

        public static Texture2D StoneNormal() => NormalMap(256, 256, (x, y) =>
        {
            bool joint = y % 64 < 3 || (x + (y / 64 % 2) * 64) % 128 < 3;
            return joint ? 0f : 1f + Mathf.PerlinNoise(x * .08f, y * .08f) * .6f + Hash(x, y, 6) * .15f;
        }, 3.5f);

        // ---------- procedural textures ----------
        public delegate Color PixelFn(int x, int y);

        public static Texture2D Tex(int w, int h, PixelFn fn)
        {
            if (DryRun)
            {
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) fn(x, y);   // keep the Rng sequence
                return White;
            }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = fn(x, y);
            t.SetPixels(px);
            Finish(t);
            return t;
        }

        /// <summary>Speckled asphalt.</summary>
        public static Texture2D Asphalt() => Tex(256, 256, (x, y) =>
        {
            float n = Mathf.PerlinNoise(x * 0.08f, y * 0.08f) * 0.06f + Rng.Next() * 0.12f;
            float v = 0.30f + n;
            return new Color(v, v, v + 0.01f);
        });

        /// <summary>Square paving slabs.</summary>
        public static Texture2D Sidewalk() => Tex(128, 128, (x, y) =>
        {
            bool joint = x % 64 < 2 || y % 64 < 2;
            float v = joint ? 0.68f : 0.82f + (Rng.Next() - 0.5f) * 0.04f;
            return new Color(v, v * 0.97f, v * 0.92f);
        });

        public static Texture2D Grass() => Tex(128, 128, (x, y) =>
        {
            float n = Mathf.PerlinNoise(x * 0.15f, y * 0.15f);
            float r = Rng.Next();
            return Color.Lerp(Hex(0x5f9c40), Hex(0x82c05a), n * 0.6f + r * 0.4f);
        });

        /// <summary>Weathered plaster with soft blotches and vertical dirt streaks.</summary>
        public static Texture2D Plaster(Color baseCol) => Tex(256, 512, (x, y) =>
        {
            float blot = Mathf.PerlinNoise(x * 0.02f + 3.1f, y * 0.015f) - 0.5f;
            float streak = Mathf.PerlinNoise(x * 0.35f, 7.7f) > 0.72f ? (1f - y / 512f) * 0.0f + (y / 512f) * 0.08f : 0f;
            float grain = (Rng.Next() - 0.5f) * 0.05f;
            float k = 1f + blot * 0.08f + grain - streak;
            return new Color(baseCol.r * k, baseCol.g * k, baseCol.b * k);
        });

        public static Texture2D Stone() => Tex(256, 256, (x, y) =>
        {
            bool joint = y % 64 < 2 || (x + (y / 64 % 2) * 64) % 128 < 2;
            float v = joint ? 0.25f : 0.55f + Mathf.PerlinNoise(x * 0.05f, y * 0.05f) * 0.12f + (Rng.Next() - 0.5f) * 0.04f;
            float grime = Mathf.Clamp01((y / 256f - 0.6f) / 0.4f) * 0.0f + Mathf.Clamp01((0.4f - y / 256f) / 0.4f) * 0.25f;
            v *= 1f - grime;
            return new Color(v, v * 0.97f, v * 0.9f);
        });
    }
}
