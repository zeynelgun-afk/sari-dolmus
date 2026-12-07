using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Lived-in facades (docs/GERCEKCILIK_ARASTIRMA_2.md step 2), built at runtime on top of the baked city from the
    /// positions CityBuilder records (ShopSigns, Balconies), so no rebake is needed:
    /// - shop names on the sign boards (bakkal, berber, eczane, fırın…); a few boards stay blank
    /// - laundry lines with hanging clothes on some balconies
    /// - satellite dishes on balcony rails, all aimed the same way (as they are at one satellite)
    /// - geranium pots hanging on balcony rails
    /// Choices come from MatLib.Hash, never Rng. Small parts are merged per material on the detail layer (culled
    /// at a distance by QualityMenu) and cast no shadows; the sign text is TextMesh on the detail layer too.
    /// Round parts use Person.LowSphere (dishes) and the coarser Person.Sphere10 / Sphere8 (leaf clumps, 8.5 cm
    /// flowers): Unity's sphere (515 vertices) × thousands of flowers cost ~2 ms and ~200 MB of GPU memory in the
    /// first version; the 117-vertex sphere on every flower still made FacadeLife 4.4 M vertices (2026-12-06).
    /// </summary>
    public class FacadeLife : MonoBehaviour
    {
        static readonly string[] ShopNames =
        {
            "BAKKAL", "BERBER", "ECZANE", "FIRIN", "KASAP", "MANAV", "TERZİ", "KIRTASİYE", "ÇAY OCAĞI", "LOKANTA",
            "KUAFÖR", "NALBUR", "OPTİK", "PASTANE", "BÖREKÇİ", "DÖNERCİ", "EMLAK", "KUYUMCU", "TEKEL", "KAHVEHANE",
            "ZÜCCACİYE", "TUHAFİYE", "ELEKTRİKÇİ", "SÜTÇÜ", "ŞARKÜTERİ", "MARKET", "PİDECİ", "TELEFONCU", "AKTAR", "LOSTRA",
        };
        static readonly int[] ClothCols = { 0xf4f4f0, 0xf4f4f0, 0x9cc3e6, 0xe7a1b8, 0xf2d35b, 0x22325a, 0xc83c32, 0x6fa86a, 0xd9d0c1, 0x4a4a4f };
        static readonly Vector3 DishAim = new Vector3(.35f, .45f, -1f).normalized;   // every dish at the same satellite

        /// <summary>
        /// The name on sign board i (CityBuilder.ShopSigns): the real shop's type on the real map, otherwise a made-up
        /// shop from ShopNames; null for the ~12 % blank boards. The courier's shops use the same names.
        /// </summary>
        public static string SignName(int i)
        {
            if (CityBuilder.ShopSignNames.TryGetValue(i, out var realName)) return realName;
            if (MatLib.Hash(i, 1, 707) < .12f) return null;
            return ShopNames[(int)(MatLib.Hash(i, 2, 707) * ShopNames.Length) % ShopNames.Length];
        }

        /// <summary>Tests: what was placed.</summary>
        public int Signs, Laundry, Dishes, Pots;

        public void Build()
        {
            var batch = new MeshBatch { Lazy = Game.OsmBig };
            var textRoot = new GameObject("ShopSignText").transform;
            textRoot.SetParent(transform, false);

            var signs = CityBuilder.ShopSigns;
            for (int i = 0; i < signs.Count; i++)
            {
                var s = signs[i];
                string name = SignName(i);
                if (name == null) continue;   // an old blank board here and there
                bool lightBoard = s.color == 0xf0f0f0 || s.color == 0xe0a020;
                Color tc = lightBoard ? MatLib.Hex(0x1d1f24) : MatLib.Hash(i, 3, 707) < .3f ? MatLib.Hex(0xffe08a) : Color.white;
                Vector3 n = s.rot * Vector3.forward;
                var holder = new GameObject("Tabela").transform;
                holder.SetParent(textRoot, false);
                // a TextMesh reads correctly from its parent's -z side: face the parent into the wall
                holder.SetPositionAndRotation(s.pos + n * .006f, Quaternion.LookRotation(-n));
                float size = Mathf.Min(.046f, .88f * s.width / (4.35f * name.Length));
                var tm = StreetFurniture.Label(holder, name, Vector3.zero, size, tc);
                tm.fontStyle = FontStyle.Bold;
                tm.gameObject.layer = MeshBatch.DetailLayer;
                tm.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Signs++;
            }

            var sphere = Person.LowSphere;
            var line = MatLib.Flat(MatLib.Hex(0x9a9a96), .3f);
            var dishM = MatLib.Flat(MatLib.Hex(0xe4e4e0), .45f, .2f);
            var dark = MatLib.Flat(MatLib.Hex(0x2a2c30), .4f);
            var pot = MatLib.Flat(MatLib.Hex(0xb5643c), .2f);
            var leaf = MatLib.Flat(MatLib.Hex(0x3f7a35), .15f);
            var bloomA = MatLib.Flat(MatLib.Hex(0xd2232a), .2f);
            var bloomB = MatLib.Flat(MatLib.Hex(0xe86a9a), .2f);
            var bals = CityBuilder.Balconies;
            for (int j = 0; j < bals.Count; j++)
            {
                var b = bals[j];
                Vector3 n = b.rot * Vector3.forward, t = b.rot * Vector3.right, up = Vector3.up;
                float H(int k) => MatLib.Hash(j, k, 808);

                if (H(1) < .16f)   // laundry line inside the balcony, clothes pegged along it
                {
                    float len = b.width * .86f, y = 1.85f;
                    var c0 = b.pos + up * y - n * .35f;
                    batch.Box(c0, b.rot, new Vector3(len, .01f, .01f), line, false, true);
                    float u = -len / 2 + .1f;
                    for (int k = 0; u < len / 2 - .15f && k < 8; k++)
                    {
                        float kind = H(10 + k);
                        float w = kind < .35f ? .45f : kind < .6f ? .55f : kind < .8f ? .34f : .2f;
                        float h = kind < .35f ? .55f : kind < .6f ? .75f : kind < .8f ? .8f : .26f;
                        if (u + w > len / 2) break;
                        var col = MatLib.Flat(MatLib.Hex(ClothCols[(int)(H(20 + k) * ClothCols.Length) % ClothCols.Length]), .05f);
                        var r = b.rot * Quaternion.Euler(0, (H(30 + k) - .5f) * 16f, 0);
                        batch.Box(c0 + t * (u + w / 2) - up * (h / 2), r, new Vector3(w, h, .012f), col, false, true);
                        u += w + .06f + H(40 + k) * .12f;
                    }
                    Laundry++;
                }
                if (H(2) < .18f)   // satellite dish clamped to the rail
                {
                    float side = H(3) < .5f ? -1 : 1;
                    var p = b.pos + up * 1.28f + t * side * (b.width / 2 - .3f) + n * .12f;
                    var aim = Quaternion.LookRotation(DishAim);
                    batch.Box(p - up * .14f, b.rot, new Vector3(.04f, .32f, .04f), dark, false, true);       // clamp arm
                    batch.Add(sphere, p, aim, new Vector3(.55f, .5f, .1f), dishM, false, true);
                    batch.Box(p + DishAim * .28f, aim, new Vector3(.05f, .05f, .1f), dark, false, true);      // LNB
                    batch.Box(p + DishAim * .14f, aim, new Vector3(.015f, .015f, .3f), dark, false, true);    // feed arm
                    Dishes++;
                }
                if (!b.solid && H(4) < .22f)   // geraniums in pots hooked over the rail
                {
                    int np = 2 + (int)(H(5) * 3);
                    for (int k = 0; k < np; k++)
                    {
                        float u = (k - (np - 1) / 2f) * Mathf.Min(.5f, b.width / (np + 1));
                        var p = b.pos + up * .98f + t * u + n * .16f;
                        batch.Box(p, b.rot, new Vector3(.34f, .2f, .2f), pot, false, true);
                        batch.Add(Person.Sphere10, p + up * .17f, b.rot, new Vector3(.36f, .2f, .22f), leaf, false, true);
                        for (int f = 0; f < 3; f++)
                            batch.Add(Person.Sphere8, p + up * (.26f + H(50 + k * 3 + f) * .06f) + t * ((f - 1) * .1f), b.rot, Vector3.one * .085f, H(60 + k) < .6f ? bloomA : bloomB, false, true);
                    }
                    Pots += np;
                }
            }
            batch.Flush(transform, "Facade");
        }
    }
}
