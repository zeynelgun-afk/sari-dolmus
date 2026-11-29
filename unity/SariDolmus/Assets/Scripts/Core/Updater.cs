using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace SariDolmus
{
    /// <summary>
    /// In-game updater for the installed Windows build. At start it asks GitHub for the latest release of
    /// GameVersion.UpdateRepo; if its tag (vX.Y.Z) is newer than GameVersion.Current and it has a
    /// "*Kurulum*.exe" asset, the menus offer "Güncelle". The click downloads the setup to %TEMP% and starts it
    /// quietly (/Q: reinstalls over the old version and starts the game again), then quits.
    /// Off in the editor, in AutoShot runs, on non-Windows players, when the repo is empty or the setting is off.
    /// </summary>
    public class Updater : MonoBehaviour
    {
        [Serializable] class Asset { public string name; public string browser_download_url; public long size; }
        [Serializable] class Release { public string tag_name; public Asset[] assets; }

        public static Updater Instance;
        public string Available;          // newer version, null when none
        public float Progress = -1;       // download progress 0..1, -1 idle
        public string Status;             // short Turkish status for the menu
        string url; long size;

        public static void Create(GameObject host)
        {
            Instance = host.AddComponent<Updater>();
        }

        IEnumerator Start()
        {
            if (Application.isEditor || string.IsNullOrEmpty(GameVersion.UpdateRepo) || !GameSettings.CheckUpdates) yield break;
            // the update asset is the Windows setup exe; other players (Linux) are updated by rebuilding
            if (Application.platform != RuntimePlatform.WindowsPlayer) yield break;
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-sdShots") >= 0) yield break;
            using (var req = UnityWebRequest.Get("https://api.github.com/repos/" + GameVersion.UpdateRepo + "/releases/latest"))
            {
                req.SetRequestHeader("User-Agent", "SariDolmus-Updater");
                req.SetRequestHeader("Accept", "application/vnd.github+json");
                req.timeout = 10;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { Debug.Log("[Updater] check failed: " + req.error); yield break; }
                Release rel;
                try { rel = JsonUtility.FromJson<Release>(req.downloadHandler.text); } catch (Exception e) { Debug.Log("[Updater] bad json: " + e.Message); yield break; }
                if (rel == null || string.IsNullOrEmpty(rel.tag_name) || rel.assets == null) yield break;
                string tag = rel.tag_name.TrimStart('v', 'V');
                if (Compare(tag, GameVersion.Current) <= 0) yield break;
                foreach (var a in rel.assets)
                    if (a.name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && a.name.IndexOf("Kurulum", StringComparison.OrdinalIgnoreCase) >= 0)
                    { url = a.browser_download_url; size = a.size; break; }
                if (url == null) yield break;
                Available = tag;
                Hud.Toast("Yeni sürüm var: " + tag + " (menüden güncelle)");
            }
        }

        /// <summary>Semantic version compare of "1.2.3" style strings.</summary>
        public static int Compare(string a, string b)
        {
            var pa = a.Split('.'); var pb = b.Split('.');
            for (int i = 0; i < Mathf.Max(pa.Length, pb.Length); i++)
            {
                int x = i < pa.Length && int.TryParse(pa[i], out var xa) ? xa : 0, y = i < pb.Length && int.TryParse(pb[i], out var yb) ? yb : 0;
                if (x != y) return x.CompareTo(y);
            }
            return 0;
        }

        public void Install() { if (Available != null && Progress < 0) StartCoroutine(Download()); }

        IEnumerator Download()
        {
            string path = Path.Combine(Path.GetTempPath(), "SariDolmus_Kurulum_" + Available + ".exe");
            Progress = 0; Status = "İndiriliyor...";
            using (var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbGET))
            {
                req.downloadHandler = new DownloadHandlerFile(path) { removeFileOnAbort = true };
                req.SetRequestHeader("User-Agent", "SariDolmus-Updater");
                var op = req.SendWebRequest();
                while (!op.isDone) { Progress = req.downloadProgress; yield return null; }
                if (req.result != UnityWebRequest.Result.Success) { Status = "İndirme başarısız: " + req.error; Progress = -1; yield break; }
            }
            Progress = 1; Status = "Kuruluyor, oyun yeniden açılacak...";
            yield return null;
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path, "/Q") { UseShellExecute = true });
                Application.Quit();
            }
            catch (Exception e) { Status = "Kurulum başlatılamadı: " + e.Message; Progress = -1; }
        }
    }
}
