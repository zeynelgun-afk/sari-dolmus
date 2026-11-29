using System;
using System.IO;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// In-game shop ("Sanayi"): performance levels and cosmetic options for the dolmuş, the persistent wallet,
    /// and applying both to BusController / BusModel / BusAudio / Mission. Design notes: docs/MAGAZA_ARASTIRMA.md.
    /// Save file: Application.persistentDataPath/garaj.json (not written during AutoShot runs, see Persist).
    /// The screen itself is UI/ShopScreen.cs (text-free 3D; names and step texts here are for code and docs only).
    /// </summary>
    public class Shop : MonoBehaviour
    {
        // ---------- catalog ----------
        public class Perf
        {
            public string name, desc;
            public string[] steps;     // steps[0] = factory, steps[1..3] = bought levels
            public int[] price;        // price[k] buys level k+1
        }

        public class Option
        {
            public string name; public int price; public Color color; public float smooth, metal;
            public Option(string n, int p, int hex = -1, float s = 0, float m = 0) { name = n; price = p; color = hex >= 0 ? MatLib.Hex(hex) : Color.clear; smooth = s; metal = m; }
            public bool HasSwatch => color.a > 0;
        }

        public class Cosmetic { public string name; public Option[] opts; }

        public const int MaxLevel = 3;
        public const int Engine = 0, Tyres = 1, Brakes = 2, Suspension = 3, Comfort = 4;

        // Prices grow ×2.3–2.4 per level (exponential cost, roughly linear benefit): the first level of anything
        // costs about two or three runs (~100 TL each), a full tier about 1–2 hours of play. See the research note.
        public static readonly Perf[] Perfs =
        {
            new Perf { name = "Motor yazılımı", desc = "ECU ayarı: aynı motordan daha çok tork. Dolu dolmuşla kalkış ve yokuş kolaylaşır.",
                steps = new[] { "Fabrika ayarı (240 Nm)", "Kademe 1 · +%8 tork", "Kademe 2 · +%16 tork", "Kademe 3 · +%25 tork" }, price = new[] { 400, 950, 2200 } },
            new Perf { name = "Lastikler", desc = "Yumuşak hamur ve yağmur oluğu: virajda ve frende daha çok tutuş, ıslak yolda daha az kayıp.",
                steps = new[] { "Standart hafif ticari", "Kademe 1 · +%5 tutuş", "Kademe 2 · +%9 tutuş", "Kademe 3 · +%14 tutuş" }, price = new[] { 300, 700, 1600 } },
            new Perf { name = "Frenler", desc = "Delikli disk ve seramik balata: daha güçlü fren. ABS yine tekerleği kilitlemez.",
                steps = new[] { "Fabrika balata", "Kademe 1 · +%10 fren gücü", "Kademe 2 · +%20 fren gücü", "Kademe 3 · +%30 fren gücü" }, price = new[] { 250, 600, 1400 } },
            new Perf { name = "Süspansiyon", desc = "Kalın viraj denge çubuğu ve sert amortisör: virajda daha az yatma, daha az savrulma.",
                steps = new[] { "Fabrika", "Kademe 1 · +%25 denge çubuğu", "Kademe 2 · +%50 denge çubuğu", "Kademe 3 · +%80 çubuk, sert amortisör" }, price = new[] { 250, 600, 1400 } },
            new Perf { name = "Yolcu konforu", desc = "Memnun yolcu bahşiş bırakır. Her binişte ücretin üstüne eklenir.",
                steps = new[] { "Standart", "Klima bakımı · +%10 bahşiş", "Yeni koltuk kılıfları · +%20 bahşiş", "Müzik sistemi ve oda kokusu · +%30 bahşiş" }, price = new[] { 500, 1200, 2800 } },
        };

        // effect per level (index = level)
        static readonly float[] TorqueMul = { 1f, 1.08f, 1.16f, 1.25f };
        static readonly float[] GripAdd = { 0f, .04f, .08f, .12f };       // on top of mu 0.85
        static readonly float[] WetLoss = { .25f, .21f, .18f, .15f };
        static readonly float[] BrakeMul = { 1f, 1.1f, 1.2f, 1.3f };
        static readonly float[] AntiRollMul = { 1f, 1.25f, 1.5f, 1.8f };
        static readonly float[] DamperMul = { 1f, 1.1f, 1.2f, 1.3f };
        static readonly float[] TipRate = { 0f, .1f, .2f, .3f };

        public const int Paint = 0, DashMat = 1, Rims = 2, Fringe = 3, Board = 4, Sticker = 5, Horn = 6;
        public static readonly Cosmetic[] Looks =
        {
            new Cosmetic { name = "Boya", opts = new[] {
                // the Karsan J10 leaves the factory white; yellow is a repaint (added last so saved picks keep their index)
                new Option("Fabrika beyazı", 0, 0xf2f2ef), new Option("Limon sarısı", 500, 0xf7d417), new Option("Hardal", 600, 0xc99a06),
                new Option("Turuncu", 800, 0xe8730c), new Option("Krem", 900, 0xede3c8), new Option("Turkuaz", 1200, 0x1fa6a0),
                new Option("Klasik dolmuş sarısı", 300, 0xf2ab00) } },
            new Cosmetic { name = "Torpido halısı (ve saçak)", opts = new[] {
                new Option("Bordo kadife", 0, 0x5e1220), new Option("Zümrüt", 200, 0x0f5a35), new Option("Lacivert", 200, 0x1a2552),
                new Option("Siyah", 250, 0x141416), new Option("Mor", 250, 0x4a1a5e) } },
            new Cosmetic { name = "Jantlar", opts = new[] {
                new Option("Gümüş", 0, 0x9aa0a8, .7f, .85f), new Option("Krom", 450, 0xe4e8ee, .95f, 1f),
                new Option("Mat siyah", 400, 0x1c1d20, .3f, .4f), new Option("Altın", 900, 0xd4a42a, .75f, 1f) } },
            new Cosmetic { name = "Ön cam saçağı", opts = new[] { new Option("Yok", 0), new Option("Püsküllü saçak", 350) } },
            new Cosmetic { name = "Güzergâh tabelası", opts = new[] { new Option("Klasik beyaz", 0, 0xffffff), new Option("Sarı-siyah", 300, 0xf5c400), new Option("LED turuncu", 600, 0xffa020) } },
            new Cosmetic { name = "Arka cam yazısı", opts = new[] {
                new Option("Yok", 0), new Option("ANAMIN DUASI", 250), new Option("MAŞALLAH", 250), new Option("KADER YOLCUSU", 300) } },
            new Cosmetic { name = "Korna", opts = new[] { new Option("Klasik", 0), new Option("Havalı korna", 600), new Option("Melodili", 700), new Option("Tiz bip", 200) } },
        };

        /// <summary>Vehicles (VehicleSpec.All order): the J10 comes with the game, the electric e-JEST is the big goal.</summary>
        public static readonly int[] VehiclePrice = { 0, 12000 };

        // ---------- save ----------
        [Serializable]
        class SaveData
        {
            public int version = 1;
            public int money;
            public int[] perf = new int[Perfs.Length];
            public int[] pick = new int[Looks.Length];
            public int[] owned = new int[Looks.Length];   // bit mask per cosmetic; bit 0 (the default) is always owned
            public int vehicles = 1;                      // bit mask of owned vehicles; bit 0 (J10) always
        }

        /// <summary>
        /// False during AutoShot runs: the test project copy shares this product's persistentDataPath and must
        /// neither read the player's save (telemetry would drift) nor overwrite it.
        /// </summary>
        public static readonly bool Persist = Array.IndexOf(Environment.GetCommandLineArgs(), "-sdShots") < 0;

        Game game;
        SaveData data = new SaveData();
        readonly int[] shown = new int[Looks.Length];   // option currently on the bus (differs from pick while previewing)
        string path;

        public int Money => game.mission.Money;
        /// <summary>Vehicles: the saved choice must be owned (a deleted / older save falls back to the J10 next start).</summary>
        void CheckVehicle() { if (!OwnsVehicle(GameSettings.Vehicle)) GameSettings.Vehicle = 0; }
        public int Level(int p) => data.perf[p];
        public bool Owns(int c, int o) => o == 0 || (data.owned[c] & (1 << o)) != 0;
        public int Picked(int c) => data.pick[c];
        public int Shown(int c) => shown[c];
        /// <summary>Price of the next level, or -1 when maxed.</summary>
        public int NextPrice(int p) => data.perf[p] >= MaxLevel ? -1 : Perfs[p].price[data.perf[p]];

        public void Init(Game g)
        {
            game = g;
            path = Path.Combine(Application.persistentDataPath, "garaj.json");
            Load();
            game.mission.Money = data.money;
            CheckVehicle();
            ApplyPerformance();
            for (int c = 0; c < Looks.Length; c++) { shown[c] = data.pick[c]; ApplyLook(c, shown[c]); }
        }

        void Load()
        {
            data = new SaveData();
            if (!Persist) return;
            try
            {
                if (File.Exists(path))
                {
                    var d = JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
                    if (d != null)
                    {
                        data.money = d.money;
                        data.vehicles = d.vehicles | 1;
                        for (int i = 0; i < Perfs.Length && d.perf != null && i < d.perf.Length; i++) data.perf[i] = Mathf.Clamp(d.perf[i], 0, MaxLevel);
                        for (int i = 0; i < Looks.Length && d.owned != null && i < d.owned.Length; i++) data.owned[i] = d.owned[i];
                        for (int i = 0; i < Looks.Length && d.pick != null && i < d.pick.Length; i++)
                        {
                            int o = Mathf.Clamp(d.pick[i], 0, Looks[i].opts.Length - 1);
                            data.pick[i] = Owns(i, o) ? o : 0;
                        }
                    }
                }
            }
            catch (Exception e) { Debug.LogWarning("[Shop] save could not be read, starting fresh: " + e.Message); data = new SaveData(); }
        }

        void Save()
        {
            data.money = game.mission.Money;
            if (!Persist) return;
            try
            {
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(data, true));
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
            }
            catch (Exception e) { Debug.LogWarning("[Shop] save failed: " + e.Message); }
        }

        /// <summary>The wallet persists: write whenever fares or fines change it (a few times a minute at most).</summary>
        void LateUpdate()
        {
            if (game != null && game.mission.Money != data.money) Save();
        }

        void OnApplicationQuit() { if (game != null) Save(); }

        // ---------- vehicles ----------
        public bool OwnsVehicle(int v) => v == 0 || (data.vehicles & (1 << v)) != 0;
        public int CurrentVehicle => game.bus.Spec.Id;

        /// <summary>Owned → drive it (the scene is rebuilt around it); not owned → buy it if the till allows, then drive it.</summary>
        public bool ChooseVehicle(int v)
        {
            if (v == CurrentVehicle) return true;
            if (!OwnsVehicle(v))
            {
                if (Money < VehiclePrice[v]) return false;
                game.mission.Money -= VehiclePrice[v];
                data.vehicles |= 1 << v;
            }
            Save();
            game.SwitchVehicle(v);
            return true;
        }

        // ---------- buying ----------
        public bool BuyLevel(int p)
        {
            int price = NextPrice(p);
            if (price < 0 || Money < price) return false;
            game.mission.Money -= price;
            data.perf[p]++;
            ApplyPerformance();
            Save();
            return true;
        }

        /// <summary>Click on an option: owned → fit it; not owned → preview it until bought or the shop closes.</summary>
        public void Select(int c, int o)
        {
            shown[c] = o;
            if (Owns(c, o)) { data.pick[c] = o; Save(); }
            ApplyLook(c, o);
            if (c == Horn) game.audioFx.Horn();
        }

        public bool BuyOption(int c, int o)
        {
            int price = Looks[c].opts[o].price;
            if (Owns(c, o) || Money < price) return false;
            game.mission.Money -= price;
            data.owned[c] |= 1 << o;
            data.pick[c] = o; shown[c] = o;
            ApplyLook(c, o);
            Save();
            return true;
        }

        /// <summary>Closing the shop puts back whatever was only being previewed.</summary>
        public void EndPreview()
        {
            for (int c = 0; c < Looks.Length; c++)
                if (shown[c] != data.pick[c]) { shown[c] = data.pick[c]; ApplyLook(c, shown[c]); }
        }

        // ---------- applying ----------
        void ApplyPerformance() => ApplyLevels(data.perf[Engine], data.perf[Tyres], data.perf[Brakes], data.perf[Suspension], data.perf[Comfort]);

        void ApplyLevels(int engine, int tyres, int brakes, int susp, int comfort)
        {
            var b = game.bus;
            b.TorqueMul = TorqueMul[engine];
            b.GripAdd = GripAdd[tyres]; b.WetLoss = WetLoss[tyres];
            b.BrakeMul = BrakeMul[brakes];
            b.AntiRollMul = AntiRollMul[susp]; b.DamperMul = DamperMul[susp];
            game.mission.TipRate = TipRate[comfort];
        }

        void ApplyLook(int c, int o)
        {
            var m = game.bus.model; var opt = Looks[c].opts[o];
            switch (c)
            {
                case Paint: m.SetPaint(o == 0 ? m.Spec.FactoryPaint : opt.color); break;   // factory: J10 white, e-JEST blue
                case DashMat: m.SetVelvet(opt.color); break;
                case Rims: m.SetRims(opt.color, opt.smooth, opt.metal); break;
                case Fringe: m.SetFringe(o == 1); break;
                case Board: m.SetBoardStyle(o); break;
                case Sticker: m.SetSticker(o == 0 ? null : opt.name); break;
                case Horn: game.audioFx.SetHorn(o); break;
            }
        }

        // ---------- tests (AutoShot): change what is fitted without money or saving ----------
        public void TestSetAllPerformance(int level) { level = Mathf.Clamp(level, 0, MaxLevel); ApplyLevels(level, level, level, level, level); }
        public void TestRestorePerformance() => ApplyPerformance();
        public void TestShow(int c, int o) { shown[c] = o; ApplyLook(c, o); }
        /// <summary>Forget everything bought in a test run (never touches the file: Persist is false there).</summary>
        public void TestResetSave()
        {
            data = new SaveData { money = game.mission.Money };
            ApplyPerformance();
            for (int c = 0; c < Looks.Length; c++) { shown[c] = 0; ApplyLook(c, 0); }
        }
    }
}
