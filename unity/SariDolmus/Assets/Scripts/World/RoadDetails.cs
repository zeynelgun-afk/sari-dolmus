using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Close-up road realism (docs/GERCEKCILIK_ARASTIRMA_2.md step 3), built at runtime on top of the baked city:
    /// - cast-iron manhole covers in the lanes, kerbside storm-drain grates
    /// - cut-and-filled asphalt patches (some fresh and dark, some old and grey)
    /// - puddles along the kerb and in wheel-worn dips that only show (dark, mirror-smooth) while the road is wet
    /// Every placement comes from MatLib.Hash, not Rng, so the city layout and missions do not move.
    /// All pieces are flat quads/discs a few millimetres above the asphalt, merged per material (MeshBatch).
    /// </summary>
    public class RoadDetails : MonoBehaviour
    {
        Material puddleMat;
        GameObject puddles;
        float shownWet = -1;
        static readonly Color PuddleCol = new Color(.07f, .08f, .09f, 1f);
        /// <summary>Tests: how many pieces of each kind were placed.</summary>
        public int Manholes, Grates, Patches, Puddles;
        /// <summary>Tests: an in-lane puddle on a north-south road, for a close-up shot.</summary>
        public Vector3 SamplePuddle;

        public void Build()
        {
            var batch = new MeshBatch();
            var wetBatch = new MeshBatch();
            // names start with "Asphalt" so Atmosphere wets them in the rain and covers them with snow like the road
            var manhole = MatLib.Make(Color.white, .42f, .55f, ManholeTexture()); manhole.name = "AsphaltManhole";
            var grate = MatLib.Make(Color.white, .3f, .45f, GrateTexture()); grate.name = "AsphaltDrainGrate";
            var patchTex = PatchTexture();
            var patchNew = MatLib.Make(MatLib.Hex(0x7c7c80), .14f, 0f, patchTex); patchNew.name = "AsphaltPatchNew";
            var patchOld = MatLib.Make(MatLib.Hex(0xc3c1bd), .06f, 0f, patchTex); patchOld.name = "AsphaltPatchOld";
            puddleMat = MatLib.Make(PuddleCol, .97f, 0f, PuddleTexture()); puddleMat.name = "Puddle";
            MatLib.MakeTransparent(puddleMat, 0f, .97f);

            for (int b = 0; b <= City.N; b++)          // road line (constant coordinate = RoadC(b))
                for (int a = 0; a < City.N; a++)       // segment between intersections a and a + 1
                    for (int axis = 0; axis < 2; axis++)
                    {
                        int key = (b * 10 + a) * 2 + axis;
                        float c = City.RoadC(b);
                        float u0 = City.RoadC(a) + City.RD / 2 + 4.5f, u1 = City.RoadC(a + 1) - City.RD / 2 - 4.5f;
                        Vector3 P(float u, float lat, float y) => axis == 0 ? new Vector3(u, y, c + lat) : new Vector3(c + lat, y, u);
                        float yawBase = axis == 0 ? 0 : 90;   // quad x along the road
                        float H(int k) => MatLib.Hash(key, k, 9311);

                        // manhole: in a lane, between the wheel paths
                        if (H(0) < .8f)
                        {
                            float lat = (H(1) < .5f ? -1 : 1) * (2.6f + H(2) * 1.4f);
                            batch.Add(MeshBatch.Cyl, P(Mathf.Lerp(u0, u1, .2f + H(3) * .6f), lat, .006f), Quaternion.Euler(0, H(4) * 360, 0), new Vector3(.72f, .006f, .72f), manhole, false, true);
                            Manholes++;
                        }
                        // storm drains against both kerbs
                        for (int s = 0; s < 2; s++)
                            if (H(5 + s) < .65f)
                            {
                                float lat = (s == 0 ? -1 : 1) * (City.RD / 2 - .32f);
                                batch.Add(MeshBatch.Quad, P(Mathf.Lerp(u0, u1, .1f + H(7 + s) * .8f), lat, .014f), Quaternion.Euler(90, yawBase, 0), new Vector3(1f, .42f, 1), grate, false, true);
                                Grates++;
                            }
                        // patches: rectangular repairs, slightly skewed
                        int np = (int)(H(10) * 3.2f);
                        for (int k = 0; k < np; k++)
                        {
                            float w = 1.2f + H(11 + k * 5) * 2.4f, d = .8f + H(12 + k * 5) * 1.8f;
                            float lat = (H(13 + k * 5) - .5f) * (City.RD - d - 1.2f);
                            var m = H(14 + k * 5) < .45f ? patchNew : patchOld;
                            batch.Add(MeshBatch.Quad, P(Mathf.Lerp(u0, u1, H(15 + k * 5)), lat, .008f + k * .001f), Quaternion.Euler(90, yawBase + (H(16 + k) - .5f) * 6, 0), new Vector3(w, d, 1), m, false);
                            Patches++;
                        }
                        // puddles: mostly along the kerb (the camber drains there), some in lane dips
                        int nq = 1 + (int)(H(30) * 2.2f);
                        for (int k = 0; k < nq; k++)
                        {
                            bool kerb = H(31 + k * 4) < .65f;
                            float side = H(32 + k * 4) < .5f ? -1 : 1;
                            float lat = kerb ? side * (City.RD / 2 - 1.1f - H(33 + k * 4) * .5f) : side * (1.9f + H(33 + k * 4) * 3f);
                            float w = 1.4f + H(34 + k * 4) * 2.4f, d = .9f + H(35 + k * 4) * 1.1f;
                            var pp = P(Mathf.Lerp(u0, u1, .05f + H(36 + k) * .9f), lat, .026f);
                            wetBatch.Add(MeshBatch.Quad, pp, Quaternion.Euler(90, yawBase + (H(40 + k) - .5f) * 50, 0), new Vector3(w, d, 1), puddleMat, false);
                            Puddles++;
                            if (axis == 1 && !kerb && SamplePuddle == Vector3.zero) SamplePuddle = pp;
                        }
                    }
            batch.Flush(transform, "RoadDetail");
            puddles = new GameObject("Puddles");
            puddles.transform.SetParent(transform, false);
            wetBatch.Flush(puddles.transform, "Puddle");
            puddles.SetActive(false);
        }

        void Update()
        {
            var atm = Atmosphere.Current;
            float w = atm != null ? atm.wetness * (1 - atm.snow) : 0;
            if (Mathf.Abs(w - shownWet) < .01f) return;
            shownWet = w;
            var c = PuddleCol; c.a = Mathf.Clamp01(w) * .9f;
            MatLib.SetColor(puddleMat, c);
            puddles.SetActive(w > .02f);
        }

        // ---------- textures (procedural, Rng-free) ----------

        /// <summary>Round cast-iron cover: raised rim, concentric ring, diamond tread, rust and wear.</summary>
        static Texture2D ManholeTexture() => MatLib.Tex(128, 128, (x, y) =>
        {
            float dx = (x - 63.5f) / 63.5f, dy = (y - 63.5f) / 63.5f, r = Mathf.Sqrt(dx * dx + dy * dy);
            float v = .3f;
            if (r > .9f) v = .42f;                                  // polished rim
            else if (r > .84f) v = .16f;                            // gap to the frame
            else if (Mathf.Abs(r - .55f) < .03f) v = .4f;           // ring
            else if (((x + y) / 6 + (x - y + 128) / 6) % 2 == 0) v = .36f;   // diamond tread
            float rust = Mathf.PerlinNoise(x * .07f + 3, y * .07f) * .5f;
            float wear = Mathf.PerlinNoise(x * .03f, y * .03f + 9) > .62f ? .08f : 0;
            v += MatLib.Hash(x, y, 41) * .04f + wear;
            return new Color(v + rust * .1f, v + rust * .05f, v);
        });

        /// <summary>Storm-drain grate: dark slots between iron bars, a little leaf litter.</summary>
        static Texture2D GrateTexture() => MatLib.Tex(128, 64, (x, y) =>
        {
            if (x < 5 || x > 122 || y < 5 || y > 58) return new Color(.36f, .35f, .33f);   // frame
            bool slot = x % 12 < 7;
            if (!slot) return new Color(.33f, .32f, .3f) * (1 + MatLib.Hash(x, y, 42) * .1f);
            bool litter = Mathf.PerlinNoise(x * .15f, y * .15f) > .7f;
            return litter ? new Color(.25f, .19f, .11f) : new Color(.04f, .04f, .045f);
        });

        /// <summary>Patch asphalt: finer and smoother than the road, darker cut edges with a bit of sealant.</summary>
        static Texture2D PatchTexture() => MatLib.Tex(128, 128, (x, y) =>
        {
            int e = Mathf.Min(Mathf.Min(x, 127 - x), Mathf.Min(y, 127 - y));
            float v = .36f + Mathf.PerlinNoise(x * .11f, y * .11f) * .05f + MatLib.Hash(x, y, 43) * .07f;
            if (e < 3) v *= .55f;                                   // sealed joint
            else if (e < 6) v *= .85f + MatLib.Hash(x, y, 44) * .1f;
            return new Color(v, v, v * 1.02f);
        });

        /// <summary>Puddle mask: an irregular blob (noise-warped ellipse) with soft edges in alpha.</summary>
        static Texture2D PuddleTexture()
        {
            var t = MatLib.Tex(128, 128, (x, y) =>
            {
                float dx = (x - 63.5f) / 63.5f, dy = (y - 63.5f) / 63.5f;
                float warp = (Mathf.PerlinNoise(x * .045f + 11, y * .045f) - .5f) * .7f + (Mathf.PerlinNoise(x * .13f, y * .13f + 5) - .5f) * .18f;
                float r = Mathf.Sqrt(dx * dx + dy * dy) + warp;
                float a = Mathf.Clamp01((.78f - r) / .12f);
                return new Color(1, 1, 1, a);
            });
            t.wrapMode = TextureWrapMode.Clamp;
            return t;
        }
    }
}
