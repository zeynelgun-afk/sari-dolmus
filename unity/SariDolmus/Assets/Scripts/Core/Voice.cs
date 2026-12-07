using System.Collections.Generic;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Turkish voice lines. WAVs are generated offline by tools/make-voices.ps1 with the Windows "Tolga" (tr-TR)
    /// OneCore voice into Assets/Resources/Voice/&lt;key&gt;_&lt;n&gt;.wav. Play(key) picks a random variant;
    /// lines play 3D at the given position (e.g. inside the bus) and never overlap themselves.
    /// Missing files are silently ignored (the toast text still shows).
    /// </summary>
    public static class Voice
    {
        static Dictionary<string, List<AudioClip>> lines;
        static AudioSource src;

        static void Load()
        {
            lines = new Dictionary<string, List<AudioClip>>();
            foreach (var c in Resources.LoadAll<AudioClip>("Voice"))
            {
                int us = c.name.LastIndexOf('_');
                string key = us > 0 ? c.name.Substring(0, us) : c.name;
                if (!lines.TryGetValue(key, out var l)) lines[key] = l = new List<AudioClip>();
                l.Add(c);
            }
        }

        public static bool Has(string key) { if (lines == null) Load(); return lines.ContainsKey(key); }

        /// <summary>Every clip that starts playing (its file name, e.g. "kolay_3"); tests log them.</summary>
        public static System.Action<string> Played;

        /// <summary>
        /// One exact variant (file "&lt;key&gt;_&lt;n&gt;"), so the subtitle can quote what is said. False when the file is
        /// missing or another line is still playing (nothing is cut off or doubled; the subtitle still shows).
        /// </summary>
        public static bool PlayExact(string clipName, Vector3 at, float volume = 1f)
        {
            if (lines == null) Load();
            int us = clipName.LastIndexOf('_');
            if (us <= 0 || !lines.TryGetValue(clipName.Substring(0, us), out var l)) return false;
            var c = l.Find(x => x.name == clipName);
            if (c == null) return false;
            Ensure();
            if (src.isPlaying) return false;
            src.transform.position = at; src.clip = c; src.pitch = 1f; src.volume = volume; src.Play();
            Played?.Invoke(c.name);
            return true;
        }

        static void Ensure()
        {
            if (src != null) return;
            var go = new GameObject("VoiceLine");
            Object.DontDestroyOnLoad(go);
            src = go.AddComponent<AudioSource>();
            src.spatialBlend = .5f; src.minDistance = 4; src.maxDistance = 60; src.playOnAwake = false;
        }

        public static void Play(string key, Vector3 at, float volume = 1f)
        {
            if (lines == null) Load();
            if (!lines.TryGetValue(key, out var l) || l.Count == 0) return;
            if (src == null)
            {
                var go = new GameObject("VoiceLine");
                Object.DontDestroyOnLoad(go);
                src = go.AddComponent<AudioSource>();
                src.spatialBlend = .5f; src.minDistance = 4; src.maxDistance = 60; src.playOnAwake = false;
            }
            if (src.isPlaying) return;
            src.transform.position = at;
            src.clip = l[Random.Range(0, l.Count)];
            src.pitch = 1f;   // AudioSource.pitch also changes tempo; variety comes from the SSML pitch in make-voices.ps1
            src.volume = volume;
            src.Play();
            Played?.Invoke(src.clip.name);
        }
    }
}
