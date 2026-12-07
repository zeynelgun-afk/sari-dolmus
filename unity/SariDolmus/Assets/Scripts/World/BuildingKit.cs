using System.Collections.Generic;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Blender-made modular parts (blender/make_building_kit.py → Resources/Models/BuildingKit.fbx, make_street_kit.py →
    /// StreetKit.fbx). Each part is one mesh whose sub-meshes carry a role ("KWall", "KPane", "KSign"…, the FBX material
    /// names); placing a part adds every sub-mesh to a MeshBatch with the material the caller gives for that role
    /// (the building's plaster colour, its glass tint, the shop's sign colour…). The meshes stay readable (import rule)
    /// because MeshBatch / LazyCells merge them with CombineMeshes.
    /// Part frame: x along the wall, +z out of the wall, y up, origin at the bottom centre on the footprint line.
    /// </summary>
    public sealed class Kit
    {
        public sealed class Part { public string name; public Mesh mesh; public Matrix4x4 local; public int[] roles; public Bounds bounds; public int tris; public Mesh lit, dark; public bool hasPane; }

        public readonly Dictionary<string, Part> Parts = new Dictionary<string, Part>();
        public readonly List<string> Roles = new List<string>();

        static readonly Dictionary<string, Kit> loaded = new Dictionary<string, Kit>();

        /// <summary>null when the FBX is missing (callers keep their code-built look).</summary>
        public static Kit Load(string model)
        {
            if (loaded.TryGetValue(model, out var k)) return k;
            var go = Resources.Load<GameObject>("Models/" + model);
            k = go == null ? null : new Kit(go);
            if (k != null && k.Parts.Count == 0) k = null;
            loaded[model] = k;
            return k;
        }

        Kit(GameObject root)
        {
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mr = mf.GetComponent<MeshRenderer>();
                if (mf.sharedMesh == null || mr == null) continue;
                if (!mf.sharedMesh.isReadable) { Debug.LogWarning("[SariDolmus] kit part not readable: " + mf.name); continue; }
                var mats = mr.sharedMaterials;
                var roles = new int[mats.Length];
                for (int i = 0; i < mats.Length; i++) roles[i] = RoleIndex(mats[i] != null ? mats[i].name : "");
                bool pane = false; foreach (int r in roles) if (Roles[r] == "KPane" || Roles[r] == "KShopPane") pane = true;
                Parts[mf.name] = new Part
                {
                    name = mf.name, mesh = mf.sharedMesh, roles = roles, bounds = mf.sharedMesh.bounds, tris = mf.sharedMesh.triangles.Length / 3, hasPane = pane,
                    local = root.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix,
                };
            }
        }

        public int RoleIndex(string name)
        {
            int sp = name.IndexOf(' ');   // "KWall (Instance)"
            if (sp > 0) name = name.Substring(0, sp);
            int i = Roles.IndexOf(name);
            if (i < 0) { Roles.Add(name); i = Roles.Count - 1; }
            return i;
        }

        /// <summary>A material per role (index = RoleIndex); unset roles fall back to `fallback`.</summary>
        public sealed class Palette
        {
            readonly Kit kit; public Material[] m; public Material fallback;
            public Palette(Kit k, Material fallback) { kit = k; this.fallback = fallback; m = new Material[64]; }
            public Material this[string role] { set => m[kit.RoleIndex(role)] = value; get => m[kit.RoleIndex(role)]; }
            public Material Get(int i) => i < m.Length && m[i] != null ? m[i] : fallback;
        }

        /// <summary>
        /// Night lights per window: parts with glass ("KPane", "KShopPane") come in two copies whose pane vertices all
        /// have UV (0.75, 0.5) (lit) or (0.25, 0.5) (dark); the building glass's emission map is dark on the left half
        /// and lit on the right (OsmCity.Glass), so one material lights only the chosen windows.
        /// </summary>
        Mesh PaneVariant(Part p, bool lit)
        {
            if (lit ? p.lit != null : p.dark != null) return lit ? p.lit : p.dark;
            var m = Object.Instantiate(p.mesh); m.name = p.name + (lit ? "_Lit" : "_Dark");
            var uv = m.uv;
            for (int sm = 0; sm < m.subMeshCount && sm < p.roles.Length; sm++)
            {
                string r = Roles[p.roles[sm]];
                if (r != "KPane" && r != "KShopPane") continue;
                foreach (int v in m.GetTriangles(sm)) uv[v] = new Vector2(lit ? .75f : .25f, .5f);
            }
            m.uv = uv;
            if (lit) p.lit = m; else p.dark = m;
            return m;
        }

        /// <summary>Adds part `name` at `world` (TRS of the placement; scale stretches the part); `lit`: its windows glow at night.</summary>
        public bool Add(MeshBatch mb, string name, Matrix4x4 world, Palette pal, bool shadows = false, bool detail = false, System.Func<string, bool> castFor = null, bool lit = false)
        {
            if (!Parts.TryGetValue(name, out var p)) return false;
            var m = world * p.local;
            var mesh = p.hasPane ? PaneVariant(p, lit) : p.mesh;
            for (int i = 0; i < p.roles.Length && i < mesh.subMeshCount; i++)
            {
                bool cast = castFor != null ? castFor(Roles[p.roles[i]]) : shadows;
                mb.AddSub(mesh, i, m, pal.Get(p.roles[i]), cast, detail);
            }
            Placed++;
            Tris += p.tris;
            return true;
        }

        /// <summary>Tests: parts placed and their triangles (whole map, not only what is built).</summary>
        public int Placed; public long Tris;
    }
}
