using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Version shown in the menus and used by the updater. Single source of truth: BuildWindows copies it into
    /// PlayerSettings.bundleVersion, tools/make-installer.ps1 and tools/release.ps1 read it from this file.
    /// </summary>
    public static class GameVersion
    {
        public const string Current = "1.0.2";
        /// <summary>GitHub "owner/name" whose latest release the in-game updater checks; empty = updates off.</summary>
        public const string UpdateRepo = "zeynelgun-afk/sari-dolmus";
    }

    /// <summary>Player settings (PlayerPrefs, separate from the shop save): weather/season automation and updates.</summary>
    public static class GameSettings
    {
        public enum SeasonMode { Auto, Spring, Summer, Autumn, Winter }

        public static bool AutoTime { get => Get("AutoTime", 1) == 1; set => Set("AutoTime", value ? 1 : 0); }
        public static bool AutoWeather { get => Get("AutoWeather", 1) == 1; set => Set("AutoWeather", value ? 1 : 0); }
        public static SeasonMode Season { get => (SeasonMode)Mathf.Clamp(Get("Season", 0), 0, 4); set => Set("Season", (int)value); }
        /// <summary>0 slow, 1 normal, 2 fast: how long a time-of-day / weather phase lasts.</summary>
        public static int Speed { get => Mathf.Clamp(Get("Speed", 1), 0, 2); set => Set("Speed", value); }
        public static bool CheckUpdates { get => Get("CheckUpdates", 1) == 1; set => Set("CheckUpdates", value ? 1 : 0); }
        /// <summary>Online play (Online.cs): share your dolmuş and name, see the other drivers. Tests: off unless -sdOnline.</summary>
        public static bool Online { get => Get("Online", 1) == 1; set => Set("Online", value ? 1 : 0); }
        /// <summary>Driver radio: hold V to talk, hear other drivers (VoiceChat.cs).</summary>
        public static bool Voice { get => Get("Voice", 1) == 1; set => Set("Voice", value ? 1 : 0); }
        /// <summary>Graphics: 0 automatic (starts at the highest level), 1 high, 2 medium, 3 low (QualityMenu).</summary>
        public static int Quality { get => Mathf.Clamp(Get("Quality", 0), 0, 3); set => Set("Quality", value); }
        /// <summary>Map: 0 Adana · Huzurevleri (real, OpenStreetMap), 1 the made-up grid city. Each is its own scene.</summary>
        public static int Map { get => Mathf.Clamp(Get("Map", 0), 0, 1); set => Set("Map", value); }
        public static string MapScene => Map == 0 ? Game.OsmScene : "SampleScene";
        public static readonly string[] MapNames = { "Adana · Huzurevleri (gerçek harita)", "Hayali şehir" };
        /// <summary>Vehicle: 0 Karsan J10 (diesel dolmuş), 1 Karsan e-JEST (electric). Bought and chosen in the shop
        /// (Shop owns the ownership flags); read at scene start (VehicleSpec.Current). Tests: -sdVehicle EJest.</summary>
        public static int Vehicle { get => Mathf.Clamp(Get("Vehicle", 0), 0, VehicleSpec.All.Length - 1); set => Set("Vehicle", value); }
        /// <summary>Game mode: 0 dolmuş (passengers and stops), 1 kurye (courier scooter: parcels from shops to doors,
        /// People/Courier.cs). The wallet and the shop upgrades are shared (garaj.json). A new key: older saves read 0.
        /// Tests: -sdMode Kurye.</summary>
        public static int Mode { get => Mathf.Clamp(Get("Mode", 0), 0, 1); set => Set("Mode", value); }
        public static bool Courier => Mode == 1;
        public static readonly string[] ModeNames = { "Dolmuş", "Kurye" };
        /// <summary>Master volume 0..100 % (AudioListener.volume; VoiceChat's ducking multiplies it).</summary>
        public static float MasterVolume { get => Mathf.Clamp(Get("MasterVol", 100), 0, 100) / 100f; set => Set("MasterVol", Mathf.RoundToInt(Mathf.Clamp01(value) * 100)); }
        /// <summary>Street ambience 0..100 % (city hum, gulls, crickets, distant honks); 0 = silent.</summary>
        public static float AmbienceVolume { get => Mathf.Clamp(Get("AmbVol", 60), 0, 100) / 100f; set => Set("AmbVol", Mathf.RoundToInt(Mathf.Clamp01(value) * 100)); }
        /// <summary>How eagerly the on-screen wheel answers the thumb (phones): 0 soft, 1 normal, 2 sharp
        /// (TouchControls.SteerReachBy / SteerCurveBy).</summary>
        public static int SteerFeel { get => Mathf.Clamp(Get("SteerFeel", 1), 0, 2); set => Set("SteerFeel", value); }
        /// <summary>First-play tips already shown (bit per Hints.Tip); kept across sessions.</summary>
        public static int HintsSeen { get => Get("Hints", 0); set => Set("Hints", value); }
        /// <summary>Tests open their scene themselves (BatchTools.PlaySnapshots -sdMap); never switch it.</summary>
        public static bool IsTest => Test;

        /// <summary>Driver name typed on the start screen (also the online name). Tests: "Test".</summary>
        public static string PlayerName
        {
            get { if (playerName == null) playerName = Test ? "Test" : PlayerPrefs.GetString("sd.PlayerName", Game.Mobile ? DefaultName : ""); return playerName; }
            set { playerName = (value ?? "").Trim(); if (!Test) { PlayerPrefs.SetString("sd.PlayerName", playerName); PlayerPrefs.Save(); } }
        }
        static string playerName;
        /// <summary>Phones do not ask for a name before the first ride (no online play there); it can be changed in Ayarlar → Oyun.</summary>
        public const string DefaultName = "Kaptan";

        /// <summary>Seconds per phase for Speed (slow / normal / fast).</summary>
        public static float PhaseSeconds => Speed == 0 ? 420f : Speed == 2 ? 75f : 180f;

        /// <summary>AutoShot runs must not depend on (or change) the player's settings.</summary>
        static readonly bool Test = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sdShots") >= 0
                                    || System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sdSweep") >= 0   // map sweep (AutoShot)
                                    || System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sdTouchShots") >= 0   // phone interface (AutoShotTouch)
                                    || System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sdCamShots") >= 0;   // camera and snow (AutoShotCam)
        // read every frame (Atmosphere.AutoTick): cached, PlayerPrefs only on first read and on change (no per-frame garbage)
        static readonly System.Collections.Generic.Dictionary<string, int> cache = new System.Collections.Generic.Dictionary<string, int>();
        static int Get(string k, int def)
        {
            if (cache.TryGetValue(k, out int v)) return v;
            v = Test ? TestValue(k, def) : PlayerPrefs.GetInt("sd." + k, def);
            cache[k] = v;
            return v;
        }
        static void Set(string k, int v) { cache[k] = v; if (!Test) { PlayerPrefs.SetInt("sd." + k, v); PlayerPrefs.Save(); } }
        // tests: everything manual and fixed, so screenshots stay deterministic
        static int TestValue(string k, int def) => k == "AutoTime" || k == "AutoWeather" || k == "CheckUpdates" ? 0 : k == "Season" ? (int)SeasonMode.Summer
                                                   : k == "Quality" ? (Game.Mobile ? 3 : 2)   // (phones start on Düşük)
                                                   // tests stay on fixed "Orta" (comparable telemetry)
                                                   : k == "Vehicle" ? (TestArg("-sdVehicle") == "EJest" ? 1 : 0)
                                                   : k == "Mode" ? (TestArg("-sdMode") == "Kurye" ? 1 : 0)
                                                   : k == "Online" ? (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sdOnline") >= 0 ? 1 : 0) : def;

        static string TestArg(string name)
        {
            var a = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        public static readonly string[] SeasonNames = { "Rastgele (otomatik)", "İlkbahar", "Yaz", "Sonbahar", "Kış" };
        public static readonly string[] SpeedNames = { "Yavaş (7 dk)", "Normal (3 dk)", "Hızlı (75 sn)" };
    }
}
