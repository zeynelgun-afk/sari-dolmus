using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// A Turkish city bus/dolmuş stop (both maps):
    /// - glass shelter with rear posts, roof and a blue name strip with the stop's name (street) along its front edge
    /// - bench, lit advertising panel (citylight) at one end, side glass at the other, a litter bin
    /// - "DURAK" sign on a pole facing the oncoming traffic, with the line's plate under it on the real map (İTİMAT 4)
    /// - yellow kerb along the stop, a yellow stopping box in the kerb lane and "DURAK" painted on the road
    /// Local frame: x along the kerb in the travel direction, z from the sidewalk towards the road (kerb at z = 1.4),
    /// y up from the sidewalk top (the road surface is 0.2 m below). Static parts go into the shared MeshBatch.
    /// </summary>
    public static class StopModel
    {
        static Material post, roofM, blue, glassM, wood, bin, yellow, adLight, white, adA, adB, adC;

        static void Mats()
        {
            if (post != null) return;
            post = MatLib.Flat(MatLib.Hex(0x3b4048), .55f, .6f);
            roofM = MatLib.Flat(MatLib.Hex(0xd9dcdf), .4f, .3f);
            blue = MatLib.Flat(MatLib.Hex(0x1e5fb4), .45f);
            glassM = MatLib.Make(MatLib.Hex(0x9fb6c8), .95f, .3f); glassM.name = "StopGlass";
            MatLib.MakeTransparent(glassM, .32f, .95f);
            wood = MatLib.Flat(MatLib.Hex(0x8a5a35), .3f);
            bin = MatLib.Flat(MatLib.Hex(0x2f5a3a), .4f, .2f);
            yellow = MatLib.Flat(MatLib.Hex(0xf2c200), .35f);
            white = MatLib.Flat(MatLib.Hex(0xf4f4f0), .4f);
            adLight = MatLib.Emissive(MatLib.Hex(0xf4f6f8), MatLib.Hex(0xfdfbf2), .9f);
            adA = MatLib.Emissive(MatLib.Hex(0xd23a2a), MatLib.Hex(0xd23a2a), .5f);
            adB = MatLib.Emissive(MatLib.Hex(0x2b7fd0), MatLib.Hex(0x2b7fd0), .5f);
            adC = MatLib.Emissive(MatLib.Hex(0xf2b500), MatLib.Hex(0xf2b500), .5f);
        }

        /// <param name="far">shelter and sign as boxes (LazyCells far band; everything without the kit)</param>
        /// <param name="near">the Blender shelter (StreetKit "BusStop", near band), when the street kit is in use</param>
        public static void Build(MeshBatch mb, MeshBatch far, MeshBatch near, Transform parent, Mission.Stop s, string route, int seed)
        {
            Mats();
            var ad = seed % 3 == 0 ? adA : seed % 3 == 1 ? adB : adC;
            var T = new Vector3(s.fz, 0, -s.fx);      // along the kerb = travel direction (kerb on the right)
            var F = new Vector3(s.fx, 0, s.fz);       // sidewalk → road
            var o = new Vector3(s.sx, .2f, s.sz);
            var rot = Quaternion.LookRotation(F);     // local x = T, local z = F
            Vector3 L(float x, float y, float z) => o + T * x + Vector3.up * y + F * z;
            void Box(float x, float y, float z, float sx, float sy, float sz, Material m, bool shadow = true) => far.Add(MeshBatch.Cube, L(x, y, z), rot, new Vector3(sx, sy, sz), m, shadow, true);
            void Paint(float x, float y, float z, float sx, float sy, float sz, Material m) => mb.Add(MeshBatch.Cube, L(x, y, z), rot, new Vector3(sx, sy, sz), m, false, true);
            if (near != null && StreetKit.K != null)
            {
                StreetKit.Set("KPost", post); StreetKit.Set("KRoofM", roofM); StreetKit.Set("KBlue", blue); StreetKit.Set("KStopGlass", glassM);
                StreetKit.Set("KWood", wood); StreetKit.Set("KBin", bin); StreetKit.Set("KAdLight", adLight); StreetKit.Set("KAd", ad); StreetKit.Set("KWhite", white);
                StreetKit.Add(near, "BusStop", o, rot, null, true);
                if (route != null) StreetKit.Add(near, "BusStopRoute", o, rot, null, true);
                StreetKit.Set("KPost", MatLib.Flat(MatLib.Hex(0x3b4048), .45f, .6f));
            }

            // shelter (x .4 … 4.0, back at z −1.3)
            foreach (float x in new[] { .45f, 2.2f, 3.95f }) Box(x, 1.2f, -1.3f, .08f, 2.4f, .08f, post);
            far.Add(MeshBatch.Cube, L(2.2f, 2.45f, -.5f), rot * Quaternion.Euler(-4, 0, 0), new Vector3(3.8f, .08f, 1.8f), roofM, true, false);
            Box(2.2f, 2.33f, .4f, 3.8f, .28f, .06f, blue);                             // name strip
            foreach (float x in new[] { 1.32f, 3.08f }) Box(x, 1.3f, -1.32f, 1.7f, 1.9f, .02f, glassM, false);
            Box(.45f, 1.3f, -.7f, .02f, 1.9f, 1.15f, glassM, false);                    // side glass
            Box(3.98f, 1.25f, -.7f, .14f, 1.9f, 1.25f, post);                          // citylight frame
            Box(3.98f, 1.25f, -.7f, .16f, 1.7f, 1.1f, adLight, false);
            foreach (int sd in new[] { -1, 1 }) Box(3.98f + sd * .085f, 1.1f, -.7f, .01f, .9f, .8f, ad, false);
            Box(2.2f, .45f, -1.05f, 2.2f, .05f, .42f, wood);                           // bench
            Box(2.2f, .75f, -1.25f, 2.2f, .35f, .04f, wood);
            foreach (float x in new[] { 1.3f, 3.1f }) Box(x, .22f, -1.05f, .06f, .44f, .36f, post);
            far.Add(MeshBatch.Cyl, L(-1.1f, .35f, -.6f), rot, new Vector3(.36f, .35f, .36f), bin, true, true);   // bin

            // sign pole near the kerb, the board facing oncoming traffic (−x)
            Box(-.4f, 1.35f, .9f, .08f, 2.7f, .08f, post);
            var boardRot = Quaternion.LookRotation(-T);
            far.Add(MeshBatch.Cube, L(-.4f, 2.55f, .9f), boardRot, new Vector3(.6f, .5f, .04f), blue, true, true);
            Label(parent, "DURAK", L(-.4f - .03f, 2.55f, .9f), T, .05f, Color.white);   // readable for drivers coming along +x
            if (route != null)
            {
                far.Add(MeshBatch.Cube, L(-.4f, 2.12f, .9f), boardRot, new Vector3(.6f, .24f, .03f), white, true, true);
                Label(parent, route, L(-.4f - .03f, 2.12f, .9f), T, .028f, MatLib.Hex(0xc0281e));
            }
            // the stop's name on the strip, readable from the road
            if (!string.IsNullOrEmpty(s.name)) Label(parent, s.name.ToUpper(new System.Globalization.CultureInfo("tr-TR")), L(2.2f, 2.33f, .44f), -F, Mathf.Min(.03f, 3.4f / (4.35f * s.name.Length)), Color.white);

            // yellow kerb, the stopping box in the kerb lane, "DURAK" on the road for the approaching driver
            Paint(1f, .005f, 1.33f, 14f, .03f, .16f, yellow);
            float ry = -.165f;                                                          // road paint, 3.5 cm above the asphalt
            foreach (float z in new[] { 1.55f, 4.35f }) Paint(1f, ry, z, 14f, .01f, .12f, yellow);
            foreach (float x in new[] { -6f, 8f }) Paint(x, ry, 2.95f, .12f, .01f, 2.9f, yellow);

            // a büfe (kiosk) beside some stops on the whole-neighbourhood map, where the pavement behind is free
            if (near != null && StreetKit.K != null && StreetKit.DressRoot != null && OsmCity.Current != null && MatLib.Hash(seed, 7, 5353) < .14f)
            {
                var kc = L(7.6f, 0, -1.4f); bool free = true;
                foreach (var (dx, dz) in new[] { (-1.4f, -1.1f), (1.4f, -1.1f), (1.4f, 1.1f), (-1.4f, 1.1f), (0f, 0f) })
                {
                    var q = kc + T * dx + F * dz;
                    if (!OsmCity.Current.FreeSpot(new Vector2(q.x, q.z), .2f)) free = false;
                }
                if (free)
                {
                    StreetKit.Set("KSign", MatLib.Flat(MatLib.Hex(seed % 2 == 0 ? 0xc8302a : 0x2f7d5b), .5f));
                    StreetKit.Add(mb, "Kiosk", kc, rot, null, true);
                    var lab = new GameObject("BufeYazi").transform; lab.SetParent(StreetKit.DressRoot.transform, false);
                    lab.SetPositionAndRotation(kc + Vector3.up * 3.04f + F * .06f, Quaternion.LookRotation(-F));
                    var tm = StreetFurniture.Label(lab, "BÜFE", Vector3.zero, .06f, Color.white);
                    tm.fontStyle = FontStyle.Bold; tm.gameObject.layer = MeshBatch.DetailLayer;
                    var kb = new GameObject("BufeCarpisma").transform; kb.SetParent(StreetKit.DressRoot.transform, false);
                    kb.SetPositionAndRotation(kc + Vector3.up * 1.4f, rot);
                    kb.gameObject.AddComponent<BoxCollider>().size = new Vector3(2.6f, 2.8f, 2f);
                    CamObstacles.Segments.Add((kc, kc + Vector3.up * 2.7f, 1.2f));
                    StreetKit.Kiosks++;
                }
            }
            RoadText(parent, "DURAK", L(-3.2f, ry + .006f, 2.95f), T);

            // solid shelter and sign pole: the dolmuş used to drive straight through stops (2026-11-29)
            var sh = new GameObject("DurakCarpisma").transform;
            sh.SetParent(parent, false);
            sh.SetPositionAndRotation(L(2.2f, 1.25f, -.5f), rot);
            sh.gameObject.AddComponent<BoxCollider>().size = new Vector3(3.9f, 2.5f, 1.9f);
            var pole = new GameObject("DurakDirek").transform;
            pole.SetParent(parent, false);
            pole.position = L(-.4f, 1.35f, .9f);
            var pc = pole.gameObject.AddComponent<CapsuleCollider>(); pc.radius = .1f; pc.height = 2.7f; pc.direction = 1;
            StopColliders++;
        }

        /// <summary>Tests: stops built with shelter + pole colliders.</summary>
        public static int StopColliders;

        /// <summary>Upright 3D text whose readable side faces −`faceAway` (a TextMesh reads from its parent's −z side).</summary>
        static void Label(Transform parent, string text, Vector3 at, Vector3 faceAway, float size, Color col)
        {
            var h = new GameObject("DurakYazi").transform;
            h.SetParent(parent, false);
            h.SetPositionAndRotation(at, Quaternion.LookRotation(faceAway));
            var tm = StreetFurniture.Label(h, text, Vector3.zero, size, col);
            tm.fontStyle = FontStyle.Bold;
            tm.gameObject.layer = MeshBatch.DetailLayer;
        }

        /// <summary>Lettering painted flat on the road, its top towards `travel`, readable by a driver going that way.</summary>
        static void RoadText(Transform parent, string text, Vector3 at, Vector3 travel)
        {
            var h = new GameObject("YolYazisi").transform;
            h.SetParent(parent, false);
            h.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.down, travel));   // +z down: read from above
            h.localScale = new Vector3(1f, 1.8f, 1f);                                       // stretched along the road
            var tm = StreetFurniture.Label(h, text, Vector3.zero, .13f, MatLib.Hex(0xf2c200));
            tm.fontStyle = FontStyle.Bold;
            tm.gameObject.layer = MeshBatch.DetailLayer;
        }
    }
}
