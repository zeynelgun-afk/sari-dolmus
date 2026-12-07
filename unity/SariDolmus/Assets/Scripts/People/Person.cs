using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// A pedestrian / passenger. Uses a Blender prefab Resources/Models/Person when present, otherwise an
    /// articulated figure built from primitives:
    /// - hips → thighs → knees → shins + shoes; chest → shoulders → elbows → forearms + hands; neck → head
    /// - varied height and build, men and women, faces (eyes, brows, nose, mouth, ears), hair styles, headscarves,
    ///   moustaches, jackets, skirts, shoulder bags
    /// - gait with knee bend in the swing phase, counter-swinging arms with bent elbows, body bob and hip/chest
    ///   twist; idle weight shift and looking around while standing; umbrella in the rain (Atmosphere)
    /// Variation beyond the original four colour picks comes from MatLib.Hash, never from Rng (the city layout and
    /// mission order depend on Rng's call sequence).
    /// </summary>
    public class Person : MonoBehaviour
    {
        static readonly int[] Skins = { 0xf0c8a0, 0xd9a57a, 0xb57a52, 0x8d5a3a };
        static readonly int[] Shirts = { 0x2f3b4c, 0xffffff, 0x9c2f2f, 0x3a7d5c, 0xe0b040, 0x5b4b8a, 0x2a5f9e };
        static readonly int[] Pants = { 0x23262b, 0x3b4a66, 0x6b5a46, 0x2f3238 };
        static readonly int[] Hair = { 0x2a1d14, 0x6b4a2f, 0x999999, 0x111111, 0x8a5a2a };
        static readonly int[] Jackets = { 0x2b2d31, 0x4a3b2c, 0x6b6f75, 0x1f2c45, 0x5c1f24, 0x8a7a5a };
        static readonly int[] Scarves = { 0x7a1f3d, 0x2c4f7a, 0xc9a26b, 0x3d6b4f, 0x6b3f8a, 0xd8d2c4 };
        static readonly int[] Umbrellas = { 0x111214, 0x9c1f24, 0x1f2c55, 0x2f5f3a, 0x6b6f75 };

        /// <summary>Every active person (walkers, waiting/alighting passengers) — used for the bus hit test.</summary>
        public static readonly System.Collections.Generic.List<Person> All = new System.Collections.Generic.List<Person>();
        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);
        static int serial;

        /// <summary>Knocked down by the bus: lie on the road.</summary>
        public void Fall(Vector3 away)
        {
            var yaw = Quaternion.LookRotation(new Vector3(away.x, 0, away.z).normalized + Vector3.forward * 1e-4f);
            transform.SetPositionAndRotation(transform.position + away.normalized * 1.2f + Vector3.up * .05f, yaw * Quaternion.Euler(-88, 0, 0));
            fallen = true;
            ShowModel(false);
            SetUmbrella(false);
            StandStill();
        }

        // joints (null for the prefab path)
        readonly Transform[] legs = new Transform[2], knees = new Transform[2], arms = new Transform[2], elbows = new Transform[2];
        Transform body, hips, chest, head;
        float hipY = .93f;
        public float phase;
        public Vector2[] waypoints;
        public bool atDoorQueue;
        bool seated, fallen;
        int id;
        public int Id => id;
        /// <summary>Built as a woman (the voice lines are one male voice: a woman's line is shown as text only).</summary>
        public bool Female { get; private set; }
        GameObject umbrella;

        public static Person Create(Transform parent)
        {
            var go = new GameObject("Person");
            go.transform.SetParent(parent, false);
            var p = go.AddComponent<Person>();
            p.id = serial++;
            p.phase = Rng.Next() * 6;
            var prefab = Resources.Load<GameObject>("Models/Person");
            if (prefab != null) { Instantiate(prefab, go.transform); return p; }

            // the original four Rng picks, same order (shirt, pants, skin, hair)
            int shirtHex = Shirts[Rng.Int(Shirts.Length)], pantsHex = Pants[Rng.Int(Pants.Length)];
            int skinHex = Skins[Rng.Int(Skins.Length)], hairHex = Hair[Rng.Int(Hair.Length)];
            p.Build(shirtHex, pantsHex, skinHex, hairHex);
            if (Atmosphere.Current != null && Atmosphere.Current.Wet) p.SetUmbrella(true);
            return p;
        }

        float H(int k) => MatLib.Hash(id, k, 7717);

        // ---------- near the camera: a Blender-baked Quaternius character (blender/make_people.py) ----------
        // Five CC0 bodies, each as 8 walk-cycle poses + 1 idle pose (static meshes; the pose follows the gait phase,
        // no skinning). Within QualityMenu.PeopleRadius the primitive figure's renderers are switched off and the
        // model shown, painted with this person's colours; seated, fallen, hailing (raised arm) and headscarf people
        // keep the primitive figure (the bodies have no headscarf, no sitting or hailing pose).
        static readonly string[] Variants = { "Man", "ManSuit", "Woman", "WomanCasual", "WomanDress" };
        static Mesh[][] walkMeshes; static Mesh[] idleMeshes; static string[][] variantRoles; static bool modelsLoaded;
        /// <summary>Tests: A/B, every person as the primitive figure.</summary>
        public static bool ModelsOff;
        /// <summary>Tests: people showing the model now.</summary>
        public static int ModelsShown;
        static Vector3 camPos; static int camFrame = -1;
        int variant = -1; float modelScale = 1; MeshRenderer modelR; MeshFilter modelF; Renderer[] prim; bool modelOn; int shownFrame = -1;
        System.Collections.Generic.Dictionary<string, Material> roleMats;

        static void LoadModels()
        {
            modelsLoaded = true;
            var go = Resources.Load<GameObject>("Models/People");
            if (go == null) return;
            walkMeshes = new Mesh[Variants.Length][]; idleMeshes = new Mesh[Variants.Length]; variantRoles = new string[Variants.Length][];
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                int us = mf.name.LastIndexOf('_'); if (us < 0) continue;
                int v = System.Array.IndexOf(Variants, mf.name.Substring(0, us)); if (v < 0) continue;
                string f = mf.name.Substring(us + 1);
                if (f == "Idle")
                {
                    idleMeshes[v] = mf.sharedMesh;
                    var ms = mf.GetComponent<MeshRenderer>().sharedMaterials;
                    variantRoles[v] = new string[ms.Length];
                    for (int i = 0; i < ms.Length; i++) { var n = ms[i] != null ? ms[i].name : ""; int sp = n.IndexOf(' '); variantRoles[v][i] = sp > 0 ? n.Substring(0, sp) : n; }
                }
                else if (f.Length > 1 && f[0] == 'W' && int.TryParse(f.Substring(1), out int k) && k < 8) (walkMeshes[v] ??= new Mesh[8])[k] = mf.sharedMesh;
            }
            for (int v = 0; v < Variants.Length; v++)
                if (idleMeshes[v] == null || walkMeshes[v] == null || System.Array.IndexOf(walkMeshes[v], null) >= 0) { walkMeshes = null; return; }
        }

        void UpdateModel(bool walking)
        {
            if (variant < 0 || seated || fallen || ModelsOff) { ShowModel(false); return; }
            if (camFrame != Time.frameCount) { camFrame = Time.frameCount; var c = Camera.main; camPos = c != null ? c.transform.position : new Vector3(1e6f, 0, 0); }
            float r = QualityMenu.PeopleRadius;
            bool near = r > 0 && (transform.position - camPos).sqrMagnitude < r * r;
            ShowModel(near);
            if (!near) return;
            int k = ((int)Mathf.Floor(phase / (2 * Mathf.PI) * 8f) % 8 + 8) % 8;
            var m = walking ? walkMeshes[variant][k] : idleMeshes[variant];
            if (modelF.sharedMesh != m) modelF.sharedMesh = m;
        }

        void ShowModel(bool on)
        {
            if (on == modelOn) return;
            if (on && modelR == null)
            {
                var go = new GameObject("Model"); go.transform.SetParent(transform, false);
                go.transform.localScale = Vector3.one * modelScale;
                modelF = go.AddComponent<MeshFilter>(); modelF.sharedMesh = idleMeshes[variant];
                modelR = go.AddComponent<MeshRenderer>();
                var roles = variantRoles[variant]; var mats = new Material[roles.Length];
                for (int i = 0; i < roles.Length; i++) mats[i] = roleMats.TryGetValue(roles[i], out var mm) ? mm : roleMats["PDetail"];
                modelR.sharedMaterials = mats;
            }
            modelOn = on;
            if (modelR != null) modelR.enabled = on;
            if (prim != null) foreach (var r in prim) if (r != null) r.enabled = !on;
            ModelsShown += on ? 1 : -1;
        }

        void OnDestroyModel() { if (modelOn) ModelsShown--; }

        /// <summary>Tests: what is drawn ("prim" or the model mesh name) and the primitive right / left arm's pitch.</summary>
        public string TestPose => modelOn && modelF != null ? modelF.sharedMesh.name : "prim";
        public float TestArmR => arms[1] != null ? Mathf.DeltaAngle(0, arms[1].localEulerAngles.x) : 0;
        public float TestArmL => arms[0] != null ? Mathf.DeltaAngle(0, arms[0].localEulerAngles.x) : 0;

        /// <summary>Far from the camera (no Animate / StandStill calls there): show the primitive figure again.</summary>
        public void ModelOff() { if (modelOn) ShowModel(false); }

        static GameObject Part(Transform parent, PrimitiveType t, Vector3 pos, Vector3 scale, Material m, Vector3 euler = default)
        {
            var g = SimpleCar.Part(parent.gameObject, t, pos, scale, m);
            if (euler != default) g.transform.localRotation = Quaternion.Euler(euler);
            // Unity's sphere/capsule have ~520 vertices; a figure uses ~25 of them, merged per joint below
            if (t == PrimitiveType.Sphere) g.GetComponent<MeshFilter>().sharedMesh = LowSphere;
            else if (t == PrimitiveType.Capsule) g.GetComponent<MeshFilter>().sharedMesh = LowCapsule;
            return g;
        }

        static Mesh lowSphere, lowCapsule;
        /// <summary>Low-poly unit-diameter sphere (12 × 8), also used by FacadeLife instead of Unity's 515-vertex sphere.</summary>
        public static Mesh LowSphere => lowSphere != null ? lowSphere : (lowSphere = Ellipsoid("PersonSphere", 0));
        static Mesh LowCapsule => lowCapsule != null ? lowCapsule : (lowCapsule = Ellipsoid("PersonCapsule", .5f));

        static Mesh sphere8, sphere10;
        /// <summary>Coarser unit spheres for parts a few centimetres to a few decimetres across that are only ever seen
        /// from metres away (FacadeLife geraniums: 8 × 5 = 54 vertices, leaf clumps: 10 × 6 = 77; LowSphere has 117).</summary>
        public static Mesh Sphere8 => sphere8 != null ? sphere8 : (sphere8 = Ellipsoid("Sphere8", 0, 8, 5));
        public static Mesh Sphere10 => sphere10 != null ? sphere10 : (sphere10 = Ellipsoid("Sphere10", 0, 10, 6));

        /// <summary>UV sphere of radius 0.5 (12 × 8); with `stretch` the hemispheres move apart like Unity's capsule (height 2).</summary>
        static Mesh Ellipsoid(string name, float stretch, int seg = 12, int rings = 8)
        {
            var v = new Vector3[(seg + 1) * (rings + 1)]; var n = new Vector3[v.Length]; var uv = new Vector2[v.Length];
            for (int r = 0; r <= rings; r++)
            {
                float th = Mathf.PI * r / rings, y = Mathf.Cos(th) * .5f, rr = Mathf.Sin(th) * .5f;
                for (int s = 0; s <= seg; s++)
                {
                    float ph = 2 * Mathf.PI * s / seg;
                    var p = new Vector3(Mathf.Cos(ph) * rr, y, Mathf.Sin(ph) * rr);
                    int i = r * (seg + 1) + s;
                    n[i] = p.normalized;
                    v[i] = p + Vector3.up * (y > 0 ? stretch : y < 0 ? -stretch : 0);
                    uv[i] = new Vector2((float)s / seg, (float)r / rings);
                }
            }
            var tri = new int[seg * rings * 6]; int k = 0;
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < seg; s++)
                {
                    int a = r * (seg + 1) + s, b = a + seg + 1;
                    tri[k++] = a; tri[k++] = a + 1; tri[k++] = b;
                    tri[k++] = a + 1; tri[k++] = b + 1; tri[k++] = b;
                }
            var m = new Mesh { name = name, vertices = v, normals = n, uv = uv, triangles = tri };
            m.RecalculateBounds();
            return m;
        }

        static readonly System.Collections.Generic.List<Material> mats = new System.Collections.Generic.List<Material>();
        static readonly System.Collections.Generic.List<System.Collections.Generic.List<CombineInstance>> groups = new System.Collections.Generic.List<System.Collections.Generic.List<CombineInstance>>();
        static readonly System.Collections.Generic.List<MeshRenderer> parts = new System.Collections.Generic.List<MeshRenderer>();

        /// <summary>
        /// Merge the primitives hanging directly off `joint` into one mesh (one submesh per material): ~11 renderers
        /// per figure instead of ~45, which matters because every walker moves every frame.
        /// </summary>
        static void Merge(Transform joint)
        {
            parts.Clear();
            foreach (Transform c in joint)
            {
                var r = c.GetComponent<MeshRenderer>();
                if (r != null && c.childCount == 0) parts.Add(r);
            }
            if (parts.Count < 2) return;
            mats.Clear();
            var toJoint = joint.worldToLocalMatrix;
            int used = 0;
            foreach (var r in parts)
            {
                int gi = mats.IndexOf(r.sharedMaterial);
                if (gi < 0) { gi = mats.Count; mats.Add(r.sharedMaterial); if (groups.Count <= gi) groups.Add(new System.Collections.Generic.List<CombineInstance>()); groups[gi].Clear(); }
                groups[gi].Add(new CombineInstance { mesh = r.GetComponent<MeshFilter>().sharedMesh, transform = toJoint * r.transform.localToWorldMatrix });
                used = Mathf.Max(used, gi + 1);
            }
            var subs = new CombineInstance[used];
            for (int i = 0; i < used; i++)
            {
                var sm = new Mesh();
                sm.CombineMeshes(groups[i].ToArray(), true, true);
                subs[i] = new CombineInstance { mesh = sm, transform = Matrix4x4.identity };
            }
            var merged = new Mesh { name = "PersonPart" };
            merged.CombineMeshes(subs, false, true);
            foreach (var s in subs) Destroy(s.mesh);
            merged.UploadMeshData(true);
            var go = new GameObject("Mesh");
            go.transform.SetParent(joint, false);
            go.AddComponent<MeshFilter>().sharedMesh = merged;
            go.AddComponent<MeshRenderer>().sharedMaterials = mats.ToArray();
            foreach (var r in parts) { r.gameObject.SetActive(false); Destroy(r.gameObject); }
        }

        void OnDestroy()
        {
            OnDestroyModel();
            // merged meshes are per person
            foreach (var mf in GetComponentsInChildren<MeshFilter>(true))
                if (mf != null && mf.sharedMesh != null && mf.sharedMesh.name == "PersonPart") Destroy(mf.sharedMesh);
        }

        static Transform Joint(Transform parent, string name, Vector3 pos)
        {
            var t = new GameObject(name).transform; t.SetParent(parent, false); t.localPosition = pos; return t;
        }

        void Build(int shirtHex, int pantsHex, int skinHex, int hairHex)
        {
            bool female = H(1) < .48f;
            Female = female;
            bool elderly = hairHex == 0x999999;
            float h = (female ? .93f : 1f) * (.95f + H(2) * .1f) * (elderly ? .97f : 1f);   // ~1.58–1.83 m
            float w = (female ? .9f : 1f) * (.92f + H(3) * .18f);
            hipY = .93f * h;

            var skin = MatLib.Flat(MatLib.Hex(skinHex), .35f);
            var hairM = MatLib.Flat(MatLib.Hex(hairHex), .25f);
            var shirt = MatLib.Flat(MatLib.Hex(shirtHex), .1f);
            var pants = MatLib.Flat(MatLib.Hex(pantsHex), .1f);
            bool jacket = H(4) < .45f;
            var top = jacket ? MatLib.Flat(MatLib.Hex(Jackets[(int)(H(5) * Jackets.Length)]), .2f) : shirt;
            bool skirt = female && H(6) < .45f;
            bool scarf = female && !elderly && H(7) < .3f || female && elderly && H(7) < .6f;
            bool longSleeves = jacket || H(8) < .6f;
            var shoeM = MatLib.Flat(MatLib.Hex(H(9) < .7f ? 0x1e1c1a : 0x5a3a24), .45f);
            var dark = MatLib.Flat(MatLib.Hex(0x1a1410), .6f);

            body = Joint(transform, "Body", Vector3.zero);
            hips = Joint(body, "Hips", new Vector3(0, hipY, 0));
            Part(hips, PrimitiveType.Capsule, new Vector3(0, .02f, 0), new Vector3(.36f * w, .13f, .24f * w), skirt ? MatLib.Flat(MatLib.Hex(Scarves[(int)(H(10) * Scarves.Length)]), .1f) : pants);

            // legs: thigh pivot at the hip joint, shin pivot at the knee
            var legM = skirt ? MatLib.Flat(MatLib.Hex(0x2a2224), .3f) : pants;   // dark tights under a skirt
            for (int i = 0; i < 2; i++)
            {
                int s = i == 0 ? -1 : 1;
                var th = Joint(hips, i == 0 ? "ThighL" : "ThighR", new Vector3(s * .1f * w, 0, 0));
                Part(th, PrimitiveType.Capsule, new Vector3(0, -.23f * h, 0), new Vector3(.17f * w, .25f * h, .18f * w), legM);
                var kn = Joint(th, "Knee", new Vector3(0, -.45f * h, 0));
                Part(kn, PrimitiveType.Capsule, new Vector3(0, -.21f * h, 0), new Vector3(.13f * w, .23f * h, .14f * w), legM);
                Part(kn, PrimitiveType.Cube, new Vector3(0, -.44f * h, .05f), new Vector3(.11f, .07f, .27f), shoeM);
                Part(kn, PrimitiveType.Sphere, new Vector3(0, -.43f * h, .16f), new Vector3(.11f, .07f, .09f), shoeM);   // rounded toe
                legs[i] = th; knees[i] = kn;
            }
            if (skirt)   // flared skirt to just above the knee
                Part(hips, PrimitiveType.Cylinder, new Vector3(0, -.18f * h, 0), new Vector3(.44f * w, .2f * h, .34f * w), MatLib.Flat(MatLib.Hex(Scarves[(int)(H(10) * Scarves.Length)]), .1f));

            // torso
            chest = Joint(hips, "Chest", new Vector3(0, .08f * h, 0));
            float sh = female ? .85f : 1f;
            Part(chest, PrimitiveType.Capsule, new Vector3(0, .24f * h, 0), new Vector3(.4f * w * sh, .28f * h, .25f * w), top);
            if (jacket)   // open jacket: shirt visible down the front
                Part(chest, PrimitiveType.Cube, new Vector3(0, .26f * h, .115f * w), new Vector3(.1f * w, .42f * h, .03f), shirt);
            if (H(11) < .25f)   // shoulder bag: strap across the chest, bag on the hip
            {
                int bs = H(12) < .5f ? -1 : 1;
                var bagM = MatLib.Flat(MatLib.Hex(H(13) < .5f ? 0x3a2a1e : 0x1d1f24), .35f);
                Part(chest, PrimitiveType.Cube, new Vector3(0, .26f * h, 0), new Vector3(.03f, .62f * h, .27f * w), bagM, new Vector3(0, 0, bs * 38));
                Part(chest, PrimitiveType.Cube, new Vector3(bs * .24f * w * sh, -.06f * h, .02f), new Vector3(.07f, .22f, .28f), bagM);
            }

            // arms: shoulder → elbow → hand
            float shoulderX = .22f * w * sh;
            for (int i = 0; i < 2; i++)
            {
                int s = i == 0 ? -1 : 1;
                var ar = Joint(chest, i == 0 ? "ArmL" : "ArmR", new Vector3(s * shoulderX, .44f * h, 0));
                Part(ar, PrimitiveType.Capsule, new Vector3(0, -.14f * h, 0), new Vector3(.1f * w, .16f * h, .11f * w), top);
                var el = Joint(ar, "Elbow", new Vector3(0, -.28f * h, 0));
                Part(el, PrimitiveType.Capsule, new Vector3(0, -.12f * h, 0), new Vector3(.085f * w, .14f * h, .09f * w), longSleeves ? top : skin);
                Part(el, PrimitiveType.Sphere, new Vector3(0, -.27f * h, .01f), new Vector3(.08f, .1f, .06f), skin);
                arms[i] = ar; elbows[i] = el;
            }

            // neck + head with face
            Part(chest, PrimitiveType.Cylinder, new Vector3(0, .52f * h, 0), new Vector3(.1f, .05f * h, .1f), skin);
            head = Joint(chest, "Head", new Vector3(0, .66f * h, 0));
            Part(head, PrimitiveType.Sphere, Vector3.zero, new Vector3(.2f, .245f, .22f), skin);
            Part(head, PrimitiveType.Sphere, new Vector3(0, -.075f, .045f), new Vector3(.15f, .1f, .14f), skin);   // jaw
            foreach (int s in new[] { -1, 1 })
            {
                Part(head, PrimitiveType.Sphere, new Vector3(s * .045f, .02f, .098f), new Vector3(.034f, .026f, .02f), MatLib.Flat(MatLib.Hex(0xf2efe8), .5f));   // eye white
                Part(head, PrimitiveType.Sphere, new Vector3(s * .045f, .02f, .107f), new Vector3(.018f, .02f, .012f), dark);                                     // iris
                Part(head, PrimitiveType.Cube, new Vector3(s * .046f, .052f, .1f), new Vector3(.042f, .009f, .012f), hairM, new Vector3(0, 0, s * -8));          // brow
                Part(head, PrimitiveType.Sphere, new Vector3(s * .102f, 0, 0), new Vector3(.03f, .06f, .045f), skin);                                            // ear
            }
            Part(head, PrimitiveType.Cube, new Vector3(0, -.012f, .113f), new Vector3(.03f, .055f, .04f), skin, new Vector3(-12, 0, 0));                         // nose
            Part(head, PrimitiveType.Cube, new Vector3(0, -.066f, .1f), new Vector3(.055f, .012f, .012f), MatLib.Flat(MatLib.Hex(0x8a4a40), .4f));                // mouth
            if (!female && H(14) < .45f)
                Part(head, PrimitiveType.Cube, new Vector3(0, -.044f, .108f), new Vector3(.075f, .018f, .02f), hairM);                                           // moustache

            if (scarf)
            {
                var sc = MatLib.Flat(MatLib.Hex(Scarves[(int)(H(15) * Scarves.Length)]), .15f);
                Part(head, PrimitiveType.Sphere, new Vector3(0, .02f, -.03f), new Vector3(.235f, .275f, .235f), sc);
                Part(head, PrimitiveType.Sphere, new Vector3(0, -.11f, -.01f), new Vector3(.22f, .12f, .2f), sc);       // wrapped under the chin
                Part(chest, PrimitiveType.Cube, new Vector3(0, .5f * h, -.05f), new Vector3(.26f, .14f, .16f), sc);       // over the shoulders
            }
            else
            {
                float style = H(16);
                if (elderly && !female && style < .4f) { }                                                               // bald
                else if (female && style < .65f)                                                                         // long hair
                {
                    Part(head, PrimitiveType.Sphere, new Vector3(0, .04f, -.02f), new Vector3(.215f, .22f, .23f), hairM);
                    Part(head, PrimitiveType.Cube, new Vector3(0, -.11f, -.07f), new Vector3(.2f, .26f, .07f), hairM);
                }
                else if (female)                                                                                         // bun
                {
                    Part(head, PrimitiveType.Sphere, new Vector3(0, .04f, -.02f), new Vector3(.212f, .2f, .225f), hairM);
                    Part(head, PrimitiveType.Sphere, new Vector3(0, .07f, -.12f), Vector3.one * .09f, hairM);
                }
                else Part(head, PrimitiveType.Sphere, new Vector3(0, .055f, -.015f), new Vector3(.21f, .16f, .225f), hairM);   // short
                if (!female && H(17) < .15f)                                                                             // flat cap
                    Part(head, PrimitiveType.Cylinder, new Vector3(0, .1f, .02f), new Vector3(.23f, .025f, .26f), MatLib.Flat(MatLib.Hex(0x4a4238), .2f));
            }
            Merge(hips); Merge(chest); Merge(head);
            for (int i = 0; i < 2; i++) { Merge(legs[i]); Merge(knees[i]); Merge(arms[i]); Merge(elbows[i]); }
            // the near-camera model: body by gender and clothes, painted with this person's colours
            if (!modelsLoaded) LoadModels();
            if (walkMeshes != null && !scarf)
            {
                variant = female ? (skirt ? 4 : H(30) < .5f ? 2 : 3) : (jacket ? 1 : 0);
                modelScale = h;
                roleMats = new System.Collections.Generic.Dictionary<string, Material>
                {
                    ["PSkin"] = skin, ["PHair"] = hairM, ["PDark"] = dark, ["PShirt"] = variant == 0 ? top : shirt, ["PTop"] = top,
                    ["PPants"] = pants, ["PShoes"] = shoeM, ["PDress"] = MatLib.Flat(MatLib.Hex(Scarves[(int)(H(10) * Scarves.Length)]), .1f),
                    ["PDetail"] = MatLib.Flat(MatLib.Hex(0x8a2a2a), .3f),
                };
                prim = GetComponentsInChildren<MeshRenderer>(true);
            }
            StandStill();
        }

        /// <summary>Walking cycle; `rate` in rad/s of the gait phase (≈ 4.5 × speed in m/s).</summary>
        public void Animate(float dt, float rate = 8f)
        {
            phase += dt * rate;
            UpdateModel(true);
            if (legs[0] == null || seated || fallen) return;
            for (int i = 0; i < 2; i++)
            {
                float ph = phase + i * Mathf.PI, sn = Mathf.Sin(ph), cs = Mathf.Cos(ph);
                legs[i].localRotation = Quaternion.Euler(-26f * sn, 0, 0);                                    // thigh swing
                float swing = Mathf.Max(0, cs);
                knees[i].localRotation = Quaternion.Euler(6f + 55f * swing * swing, 0, 0);                    // knee bends while the leg swings through
                if (i == 1 && umbrella != null) { arms[1].localRotation = Quaternion.Euler(-42, 0, -8); elbows[1].localRotation = Quaternion.Euler(-62, 0, 0); continue; }
                arms[i].localRotation = Quaternion.Euler(20f * sn, 0, (i == 0 ? -1 : 1) * 4f);                // opposite to the same-side leg
                elbows[i].localRotation = Quaternion.Euler(-(14f + 18f * Mathf.Max(0, -sn)), 0, 0);
            }
            float s0 = Mathf.Sin(phase);
            body.localPosition = new Vector3(0, .028f * (1 - Mathf.Abs(s0)) - .014f, 0);                     // up at mid-stance
            hips.localRotation = Quaternion.Euler(0, 5f * s0, 2f * Mathf.Cos(phase));
            chest.localRotation = Quaternion.Euler(4f, -8f * s0, 0);                                           // slight forward lean, counter-twist
            head.localRotation = Quaternion.Euler(-3f, 4f * s0, 0);
            if (umbrella != null) umbrella.transform.localRotation = Quaternion.Euler(Mathf.Sin(phase * .5f) * 2f, 0, Mathf.Cos(phase) * 2f);
        }

        /// <summary>Seat this person with the hips on `seat` (an empty from the Blender model), facing bus-forward.</summary>
        public void SitOn(Transform seat)
        {
            var parent = seat.parent;
            transform.SetParent(parent, false);
            transform.localRotation = Quaternion.identity;
            seated = true;
            ShowModel(false);
            SetUmbrella(false);
            if (legs[0] == null) { transform.localPosition = parent.InverseTransformPoint(seat.position) + new Vector3(0, -.84f, 0); return; }
            transform.localPosition = parent.InverseTransformPoint(seat.position) + new Vector3(0, -(hipY - .06f), -.04f);
            body.localPosition = Vector3.zero;
            hips.localRotation = Quaternion.identity; chest.localRotation = Quaternion.Euler(-4, 0, 0); head.localRotation = Quaternion.Euler(4, 0, 0);
            for (int i = 0; i < 2; i++)
            {
                int s = i == 0 ? -1 : 1;
                legs[i].localRotation = Quaternion.Euler(-86, 0, s * 4);
                knees[i].localRotation = Quaternion.Euler(84, 0, 0);
                // hands resting on the thighs, elbows in, so window-seat passengers stay inside the body shell
                arms[i].localRotation = Quaternion.Euler(-28, 0, s * -6);
                elbows[i].localRotation = Quaternion.Euler(-48, 0, 0);
            }
        }

        /// <summary>Hailing a dolmuş: right arm raised high, hand waving.</summary>
        public void RaiseArm(float time)
        {
            if (arms[1] == null) return;
            ShowModel(false);   // the bodies have no hailing pose
            if (umbrella != null) { arms[0].localRotation = Quaternion.Euler(-165 + Mathf.Sin(time * 6) * 10, 0, 10); elbows[0].localRotation = Quaternion.Euler(-15, 0, 0); return; }
            arms[1].localRotation = Quaternion.Euler(-165 + Mathf.Sin(time * 6) * 10, 0, -10);
            elbows[1].localRotation = Quaternion.Euler(-15 - Mathf.Sin(time * 6) * 10, 0, 0);
        }

        /// <summary>
        /// Impatient waiting (call after StandStill): every ~8 s the left forearm comes up across the chest and the
        /// head drops to look at the wristwatch for two seconds.
        /// </summary>
        public void CheckWatch(float time)
        {
            if (legs[0] == null || seated || fallen || modelOn) return;
            float u = Mathf.Repeat(time + id * 2.3f, 8f);
            if (u > 2.2f) return;
            float k = Mathf.SmoothStep(0, 1, Mathf.Min(u / .35f, (2.2f - u) / .35f));
            arms[0].localRotation = Quaternion.Slerp(arms[0].localRotation, Quaternion.Euler(-38, 0, 18), k);
            elbows[0].localRotation = Quaternion.Slerp(elbows[0].localRotation, Quaternion.Euler(-108, 0, 0), k);
            head.localRotation = Quaternion.Slerp(head.localRotation, Quaternion.Euler(24, -14, 0), k);
        }

        /// <summary>Standing: weight shifts, breathing and an occasional look around (per-person timing).</summary>
        public void StandStill()
        {
            if (legs[0] == null) return;
            UpdateModel(false);
            float t = Time.time + id * 1.7f;
            float shift = Mathf.Sin(t * .7f);
            body.localPosition = new Vector3(shift * .015f, 0, 0);
            hips.localRotation = Quaternion.Euler(0, 0, shift * 2.5f);
            legs[0].localRotation = Quaternion.Euler(0, 0, -1.5f); legs[1].localRotation = Quaternion.Euler(0, 0, 1.5f);
            knees[0].localRotation = Quaternion.Euler(shift > 0 ? 9 : 2, 0, 0); knees[1].localRotation = Quaternion.Euler(shift > 0 ? 2 : 9, 0, 0);
            chest.localRotation = Quaternion.Euler(1.5f + Mathf.Sin(t * 1.9f) * 1.2f, 0, -shift * 1.5f);
            float look = Mathf.Clamp(Mathf.Sin(t * .23f) * 2.2f, -1, 1) * 35f;                                  // holds, then turns
            head.localRotation = Quaternion.Euler(Mathf.Sin(t * .31f) * 4f, look, 0);
            for (int i = 0; i < 2; i++)
            {
                if (i == 1 && umbrella != null) { arms[1].localRotation = Quaternion.Euler(-42, 0, -8); elbows[1].localRotation = Quaternion.Euler(-62, 0, 0); continue; }
                arms[i].localRotation = Quaternion.Euler(2, 0, (i == 0 ? -1 : 1) * 5f);
                elbows[i].localRotation = Quaternion.Euler(-10, 0, 0);
            }
        }

        /// <summary>Open umbrella held in the right hand (rain / storm), for about 60 % of standing or walking people.</summary>
        public void SetUmbrella(bool on)
        {
            if (legs[0] == null) return;
            on = on && !seated && !fallen && H(20) < .6f;
            if (on && umbrella == null)
            {
                umbrella = new GameObject("Umbrella");
                umbrella.transform.SetParent(body, false);
                var canopy = MatLib.Flat(MatLib.Hex(Umbrellas[(int)(H(21) * Umbrellas.Length)]), .55f);
                var rod = MatLib.Flat(MatLib.Hex(0x2a2a2a), .5f, .6f);
                var u = umbrella.transform;
                float top = hipY * 2.3f;
                Part(u, PrimitiveType.Cylinder, new Vector3(.2f, top - .5f, .22f), new Vector3(.02f, .52f, .02f), rod);
                Part(u, PrimitiveType.Sphere, new Vector3(.2f, top, .22f), new Vector3(1.05f, .3f, 1.05f), canopy);
                Part(u, PrimitiveType.Cylinder, new Vector3(.2f, top + .16f, .22f), new Vector3(.025f, .04f, .025f), rod);   // tip
            }
            if (umbrella != null) umbrella.SetActive(on);
            if (!on && umbrella != null) { Destroy(umbrella); umbrella = null; }
        }

        bool arrived;
        /// <summary>The last WalkTo reached its target (standing there).</summary>
        public bool Arrived => arrived;

        /// <summary>Walk towards (tx,tz). Returns true on arrival. The arrival frame keeps the walking pose: a caller
        /// that goes straight on to its next waypoint walks on without a one-frame flash of the standing pose (arms
        /// snapping down and back); one that stays calls again and stands from the next frame.</summary>
        public bool WalkTo(float tx, float tz, float dt, float speed = 1.6f)
        {
            var p = transform.position;
            float dx = tx - p.x, dz = tz - p.z, d = Mathf.Sqrt(dx * dx + dz * dz);
            if (d < .12f) { if (arrived) StandStill(); arrived = true; return true; }
            arrived = false;
            float s = Mathf.Min(d, speed * dt);
            p.x += dx / d * s; p.z += dz / d * s;
            WalkObstacles.PushOut(ref p.x, ref p.z, dx / d, dz / d);   // slide around parked and traffic cars instead of through them
            p.y = City.GroundY(p.x, p.z);
            // turn smoothly instead of snapping to the new heading
            var want = Quaternion.Euler(0, Mathf.Atan2(dx, dz) * Mathf.Rad2Deg, 0);
            transform.SetPositionAndRotation(p, Quaternion.RotateTowards(transform.rotation, want, 360f * dt));
            Animate(dt, 4.6f * speed);
            return false;
        }
    }
}
