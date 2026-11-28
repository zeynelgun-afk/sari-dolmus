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
        }
    }
}
