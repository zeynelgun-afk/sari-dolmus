using System.Collections.Generic;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// The street furniture of the real map from Blender (blender/make_street_kit.py → Resources/Models/StreetKit.fbx):
    /// street lamps, traffic signal heads, the bus stop shelter, plus dressing the code-built street never had (litter
    /// bins, park benches, pedestrian crossing signs, concrete electricity poles with wires, büfe kiosks at some stops).
    /// Merged parts go into the near band of LazyCells (within QualityMenu.KitRadius; the old boxes stand in beyond and
    /// on Düşük); traffic heads are their own objects (their lenses switch material). Only on the whole-neighbourhood
    /// map in play mode (the bake and the 1 km map keep the boxes).
    /// </summary>
    public static class StreetKit
    {
        /// <summary>null when the kit is not used (missing FBX, bake, -sdNoKit, other maps).</summary>
        public static Kit K;
        /// <summary>Tests: parts placed (merged + traffic heads), extra dressing by kind.</summary>
        public static int Placed, Bins, Benches, CrossingSigns, Poles, Wires, Kiosks, Heads;
        static readonly List<(GameObject kit, GameObject old)> pairs = new List<(GameObject, GameObject)>();
        static Kit.Palette pal;
        /// <summary>Root of the extra dressing (bins, benches, signs, poles, kiosks): tests switch it off for the old look.</summary>
        public static GameObject DressRoot;

        public static void Begin(bool use)
        {
            K = use && !OsmCity.NoKit ? Kit.Load("StreetKit") : null;
            Placed = Bins = Benches = CrossingSigns = Poles = Wires = Kiosks = Heads = 0;
            pairs.Clear(); DressRoot = null;
            pal = K != null ? new Kit.Palette(K, MatLib.Flat(MatLib.Hex(0x3b4048), .45f, .6f)) : null;
            if (pal == null) return;
            pal["KPole"] = MatLib.Flat(MatLib.Hex(0x3b4048), .45f, .6f);
            pal["KPost"] = pal["KPole"];
            pal["KLampHead"] = MatLib.Flat(MatLib.Hex(0x5a6068), .45f, .5f);
            pal["KTLPole"] = MatLib.Flat(MatLib.Hex(0x2b2e33), .5f, .6f);
            pal["KTLHousing"] = MatLib.Flat(MatLib.Hex(0x16181b), .4f);
            pal["KWood"] = MatLib.Flat(MatLib.Hex(0x8a5a35), .3f);
            pal["KBin"] = MatLib.Flat(MatLib.Hex(0x2f5a3a), .4f, .2f);
            pal["KBlue"] = MatLib.Flat(MatLib.Hex(0x1e5fb4), .45f);
            pal["KWhite"] = MatLib.Flat(MatLib.Hex(0xf4f4f0), .4f);
            pal["KDark"] = pal["KTLHousing"];
            pal["KConcrete"] = MatLib.Flat(MatLib.Hex(0xb8b4aa), .1f);
            pal["KMetal"] = pal["KPole"];                 // fewer materials = fewer draw calls per cell
            pal["KInsul"] = pal["KWhite"];
            pal["KKiosk"] = MatLib.Flat(MatLib.Hex(0xf2efe6), .25f);
            pal["KSign"] = MatLib.Flat(MatLib.Hex(0xc8302a), .5f);
            pal["KAwning"] = MatLib.Flat(MatLib.Hex(0x2b5fa8), .2f);
            pal["KPane"] = MatLib.Flat(MatLib.Hex(0x4e5d6d), .9f, .6f);
        }

        /// <summary>Sets the material for a role (the bus stop's glass, ad light, lamp lens… come from their owners).</summary>
        public static void Set(string role, Material m) { if (pal != null) pal[role] = m; }

        static bool Casts(string role) => role != "KLampLens" && role != "KLens" && role != "KAdLight" && role != "KAd" && role != "KStopGlass";

        /// <summary>Merged part (near band) at a TRS.</summary>
        public static bool Add(MeshBatch near, string part, Vector3 pos, Quaternion rot, Vector3? scale = null, bool detail = false)
        {
            if (K == null) return false;
            bool ok = K.Add(near, part, Matrix4x4.TRS(pos, rot, scale ?? Vector3.one), pal, castFor: Casts, detail: detail);
            if (ok) Placed++;
            return ok;
        }

        /// <summary>
        /// Traffic signal head from the kit under `go` (its frame: lenses towards +z): body + three lenses with the
        /// group's switching materials. Returns false without the kit (the caller builds the old primitives).
        /// In tests the caller's old version is kept too, inactive (TestOff A/B).
        /// </summary>
        public static bool TrafficHead(GameObject go, Material[] lamps)
        {
            if (K == null) return false;
            var root = new GameObject("Kit").transform; root.SetParent(go.transform, false);
            Part(root, "TL_Body", null);
            string[] lens = { "TL_R", "TL_Y", "TL_G" };
            for (int k = 0; k < 3; k++) Part(root, lens[k], lamps[k]);
            Heads++; Placed++;
            return true;
        }

        static void Part(Transform parent, string name, Material only)
        {
            if (!K.Parts.TryGetValue(name, out var p)) return;
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = p.mesh;
            var mats = new Material[p.roles.Length];
            for (int i = 0; i < mats.Length; i++) mats[i] = only ?? pal.Get(p.roles[i]);
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterials = mats;
            r.shadowCastingMode = only != null ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
        }

        /// <summary>Tests: a kit object and the old one it replaced (A/B by switching them).</summary>
        public static void Pair(GameObject kit, GameObject old) { pairs.Add((kit, old)); old.SetActive(false); }

        /// <summary>Tests: old street furniture (true) or the kit (false). The merged parts follow LazyCells.KitOff.</summary>
        public static void TestOff(bool old)
        {
            foreach (var (k, o) in pairs) { if (k != null) k.SetActive(!old); if (o != null) o.SetActive(old); }
            if (DressRoot != null) DressRoot.SetActive(!old);
        }
    }
}
