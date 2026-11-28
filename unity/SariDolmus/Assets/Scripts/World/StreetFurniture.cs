using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Faz 6 Turkish street details (KGM-inspired, simplified):
    /// - B-14a "Yaya Geçidi" signs (blue square, white triangle, walking figure) ~0.5 m before every zebra
    /// - yellow/black painted curb segments at block corners
    /// - simit carts and büfe kiosks on the sidewalks
    /// Placement uses MatLib.Hash (not Rng), so the city layout and mission sequence do not shift.
    /// </summary>
    public class StreetFurniture : MonoBehaviour
    {
        public void Build()
        {
            var batch = new MeshBatch();
            var pole = MatLib.Flat(MatLib.Hex(0x9aa0a6), .5f, .7f);
            var signMat = MatLib.Make(Color.white, .3f, 0f, CrossingSignTexture());
            signMat.name = "SignB14a";
            var yellow = MatLib.Flat(MatLib.Hex(0xf2c200), .3f);
            var black = MatLib.Flat(MatLib.Hex(0x1c1c1c), .3f);

            int n = City.N + 1;
            int[][] dirs = { new[] { 1, 0 }, new[] { -1, 0 }, new[] { 0, 1 }, new[] { 0, -1 } };
            for (int a = 0; a < n; a++)
                for (int b = 0; b < n; b++)
                    foreach (var d in dirs)
                    {
                        int na = a + d[0], nb = b + d[1];
                        if (na < 0 || nb < 0 || na > City.N || nb > City.N) continue;
                        // traffic arriving from neighbour d travels in -d; sign on its right, before the zebra
                        var dir = new Vector3(-d[0], 0, -d[1]);
                        var right = new Vector3(dir.z, 0, -dir.x);
                        var c = new Vector3(City.RoadC(a), 0, City.RoadC(b));
                        var p = c - dir * (City.RD / 2 + 2 + 1.7f + .5f) + right * (City.RD / 2 + .5f);
                        batch.Add(MeshBatch.Cyl, p + Vector3.up * 1.4f, Quaternion.identity, new Vector3(.08f, 1.4f, .08f), pole);
                        batch.Add(MeshBatch.Quad, p + Vector3.up * 2.55f - dir * .05f, Quaternion.LookRotation(dir), new Vector3(.6f, .6f, 1), signMat, false);
                        batch.Add(MeshBatch.Cube, p + Vector3.up * 2.55f, Quaternion.LookRotation(dir), new Vector3(.62f, .62f, .03f), pole);
                    }

            // yellow-black curb paint, 6 m from every block corner along both edges
            for (int i = 0; i < City.N; i++)
                for (int j = 0; j < City.N; j++)
                {
                    float cx = City.BlockC(i), cz = City.BlockC(j), h = City.B / 2;
                    foreach (var (sx, sz) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                        for (int k = 0; k < 12; k++)
                        {
                            float o = h - .25f - k * .5f;
                            var m = k % 2 == 0 ? yellow : black;
                            batch.Box(new Vector3(cx + sx * o, .105f, cz + sz * (h + .01f)), Quaternion.identity, new Vector3(.5f, .215f, .06f), m, false, detail: true);
                            batch.Box(new Vector3(cx + sx * (h + .01f), .105f, cz + sz * o), Quaternion.identity, new Vector3(.06f, .215f, .5f), m, false, detail: true);
                        }
                }
            batch.Flush(transform, "Furniture");

            // simit carts + büfe kiosks at hashed sidewalk spots (avoid stops at offset +6)
            int carts = 0, kiosks = 0;
            for (int i = 0; i < City.N; i++)
                for (int j = 0; j < City.N; j++)
                {
                    float r = MatLib.Hash(i, j, 77);
                    int side = (int)(MatLib.Hash(i, j, 78) * 4);
                    float off = -12f + MatLib.Hash(i, j, 79) * 6f;
                    int sx = side == 2 ? -1 : side == 3 ? 1 : 0, sz = side == 0 ? -1 : side == 1 ? 1 : 0;
                    float cx = City.BlockC(i), cz = City.BlockC(j), e = City.B / 2 - 1.6f;
                    var pos = new Vector3(cx + (sx != 0 ? sx * e : off), .2f, cz + (sz != 0 ? sz * e : off));
                    var face = Quaternion.LookRotation(new Vector3(sx, 0, sz));
                    if (r < .45f && carts < 6) { SimitCart(pos, face); carts++; }
                    else if (r > .7f && kiosks < 5) { Kiosk(pos, face); kiosks++; }
                }
        }

        void SimitCart(Vector3 pos, Quaternion rot)
        {
            var g = new GameObject("SimitArabasi");
            g.transform.SetParent(transform, false);
            g.transform.SetPositionAndRotation(pos, rot);
            var red = MatLib.Flat(MatLib.Hex(0xb3261e), .5f, .2f);
            var glass = MatLib.Flat(MatLib.Hex(0xcfe3ef), .95f, .2f);
            var simit = MatLib.Flat(MatLib.Hex(0x9a5a22), .35f);
            var dark = MatLib.Flat(MatLib.Hex(0x222222), .2f);
            SimpleCar.Part(g, PrimitiveType.Cube, new Vector3(0, .75f, 0), new Vector3(1.3f, .5f, .7f), red);
            SimpleCar.Part(g, PrimitiveType.Cube, new Vector3(0, 1.25f, 0), new Vector3(1.2f, .5f, .6f), glass);
            for (int k = 0; k < 6; k++)
            {
                var s = SimpleCar.Part(g, PrimitiveType.Cylinder, new Vector3(-.42f + k * .17f, 1.08f + (k % 2) * .08f, 0), new Vector3(.15f, .02f, .15f), simit);
                s.transform.localRotation = Quaternion.Euler(90, 0, 0);
            }
            foreach (int s in new[] { -1, 1 })
            {
                var w = SimpleCar.Part(g, PrimitiveType.Cylinder, new Vector3(s * .5f, .22f, 0), new Vector3(.4f, .03f, .4f), dark);
                w.transform.localRotation = Quaternion.Euler(0, 0, 90);
                w.transform.localPosition = new Vector3(s * .5f, .22f, .38f);
            }
            SimpleCar.Part(g, PrimitiveType.Cylinder, new Vector3(.55f, 1.8f, 0), new Vector3(.04f, .6f, .04f), dark);
            var umb = SimpleCar.Part(g, PrimitiveType.Cylinder, new Vector3(.55f, 2.42f, 0), new Vector3(1.6f, .04f, 1.6f), MatLib.Flat(MatLib.Hex(0xe8e2d4), .3f));
            // solar panel lid on the roof of the cart (Istanbul's new cart design)
            SimpleCar.Part(g, PrimitiveType.Cube, new Vector3(0, 1.52f, 0), new Vector3(1.22f, .03f, .62f), MatLib.Flat(MatLib.Hex(0x1f3550), .85f, .5f));
        }

        void Kiosk(Vector3 pos, Quaternion rot)
        {
            var g = new GameObject("Bufe");
            g.transform.SetParent(transform, false);
            g.transform.SetPositionAndRotation(pos, rot);
            var wall = MatLib.Flat(MatLib.Hex(0x2f6b4f), .4f, .2f);
            var glass = MatLib.Flat(MatLib.Hex(0x2a3a44), .95f, .4f);
            SimpleCar.Part(g, PrimitiveType.Cube, new Vector3(0, 1.25f, -.2f), new Vector3(2.2f, 2.5f, 1.6f), wall);
            SimpleCar.Part(g, PrimitiveType.Cube, new Vector3(0, 1.4f, .61f), new Vector3(1.8f, 1.0f, .02f), glass);
            SimpleCar.Part(g, PrimitiveType.Cube, new Vector3(0, 2.62f, .1f), new Vector3(2.5f, .12f, 2.2f), MatLib.Flat(MatLib.Hex(0xd9d4c7), .3f));
            var awn = SimpleCar.Part(g, PrimitiveType.Cube, new Vector3(0, 2.25f, .9f), new Vector3(2.3f, .05f, .7f), MatLib.Flat(MatLib.Hex(0xc8452f), .3f));
            awn.transform.localRotation = Quaternion.Euler(18, 0, 0);
            Label(g.transform, "BÜFE", new Vector3(0, 2.4f, .63f), .09f, Color.white);
            // newspaper rack + drinks fridge glow
            SimpleCar.Part(g, PrimitiveType.Cube, new Vector3(-.75f, .5f, .75f), new Vector3(.5f, 1f, .2f), MatLib.Flat(MatLib.Hex(0xe9e2cf), .2f));
            SimpleCar.Part(g, PrimitiveType.Cube, new Vector3(.6f, 1f, .62f), new Vector3(.5f, 1.4f, .03f), MatLib.Emissive(MatLib.Hex(0xd8f0ff), MatLib.Hex(0xcfe8ff), .6f));
        }

        /// <summary>3D text using Unity's built-in font (has Turkish glyphs).</summary>
        public static TextMesh Label(Transform parent, string text, Vector3 localPos, float size, Color col)
        {
            var go = new GameObject("Label_" + text);
            go.transform.SetParent(parent, false);
            // reads correctly when seen from the parent's -z side (looking along +z); from +z it is mirrored
            // (AutoShot 17_shop_rear / 19_front_board, 2026-11-27). Turn it 180° about y to face +z viewers.
            go.transform.localPosition = localPos;
            var tm = go.AddComponent<TextMesh>();
            tm.text = text; tm.characterSize = size; tm.fontSize = 64; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = col;
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font != null) { tm.font = font; go.GetComponent<MeshRenderer>().sharedMaterial = DepthTestedFontMaterial(font); }
            return tm;
        }

        static Material fontMat;
        /// <summary>
        /// The built-in "GUI/Text Shader" draws with ZTest [unity_GUIZTestMode]. That is a GLOBAL which IMGUI (the
        /// HUD) sets to Always every frame, so setting it on a material copy did not stick and world text showed
        /// through walls, roofs and the bus (seen 2026-11-28: road "DURAK" over the dolmuş, shop names through walls).
        /// Resources/Shaders/Text3D always depth-tests; the font atlas is re-assigned when Unity rebuilds it.
        /// </summary>
        static Material DepthTestedFontMaterial(Font font)
        {
            if (fontMat == null)
            {
                var sh = Resources.Load<Shader>("Shaders/Text3D");
                fontMat = sh != null ? new Material(sh) { name = "FontDepthTested", mainTexture = font.material.mainTexture }
                                     : new Material(font.material) { name = "FontDepthTested" };
                if (sh != null) Font.textureRebuilt += f => { if (f == font && fontMat != null) fontMat.mainTexture = f.material.mainTexture; };
            }
            return fontMat;
        }

        /// <summary>B-14a: blue square, white triangle, black pedestrian on a zebra.</summary>
        static Texture2D CrossingSignTexture() => MatLib.Tex(64, 64, (x, y) =>
        {
            var blue = MatLib.Hex(0x1f4fb5);
            if (x < 3 || y < 3 || x > 60 || y > 60) return Color.white;               // white border
            // triangle (apex up): |x-32| < (y-10)*0.62 for y in [10,52]
            bool tri = y >= 10 && y <= 52 && Mathf.Abs(x - 32) < (52 - y) * .62f + 0 && y <= 52;
            tri = y >= 10 && y <= 50 && Mathf.Abs(x - 32) <= (50 - y) * .65f;
            if (!tri) return blue;
            // zebra stripes at the bottom, stick figure above
            if (y < 16 && (x / 4) % 2 == 0) return Color.black;
            float dx = x - 32, dy = y - 34;
            bool head = (x - 33) * (x - 33) + (y - 38) * (y - 38) < 6;
            bool body = Mathf.Abs(dx - (34 - y) * .15f) < 1.4f && y > 22 && y < 36;
            bool legs = y >= 16 && y <= 23 && (Mathf.Abs(dx - (22 - y) * .6f) < 1.3f || Mathf.Abs(dx + (22 - y) * .6f) < 1.3f);
            bool arms = y > 29 && y < 32 && Mathf.Abs(dx) < 5;
            return head || body || legs || arms ? Color.black : Color.white;
        });
    }
}
