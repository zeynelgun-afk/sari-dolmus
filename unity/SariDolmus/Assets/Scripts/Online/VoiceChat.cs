using System;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Push-to-talk driver radio (hold V) over the same Supabase Realtime channel as the positions (Online.cs):
    /// microphone → 8 kHz mono (any device rate, averaged fractional resampling) → automatic gain → G.711 μ-law
    /// (64 kbit/s, "telsiz" quality) → 100 ms chunks (800 bytes, base64) as broadcast "v". Receivers play each driver
    /// mostly in 2D (slight pan / distance cue), past the cab low-pass and the ducking, through a small jitter buffer;
    /// the rest of the game is ducked while someone is on the radio.
    /// No peer-to-peer connection: works behind any home router, no native plugin.
    /// Budget: a talking driver adds 10 messages/s (free tier ≈ 100/s for the whole project).
    /// </summary>
    public class VoiceChat : MonoBehaviour
    {
        public const int Rate = 8000, Chunk = 800;
        public static VoiceChat Instance;
        public bool Talking;
        public int SentChunks, ReceivedChunks;
        /// <summary>HUD line: who is talking (cached, rebuilt on change).</summary>
        public string Line = "";
        /// <summary>Tests / HUD: current automatic gain and the last raw (pre-gain) peak envelope.</summary>
        public float Gain = 4f, RawEnv;

        // automatic gain (measured 2026-12-06: real speech arrived at peak 0.115 after the old fixed ×1.6)
        const float Target = .55f, MaxGain = 16f, NoiseFloor = .02f;
        const float EnvRelease = .999875f;          // peak envelope: instant attack, ~1 s release (at 8 kHz)
        const float GainAttack = .02f;              // gain falls within ~6 ms when the voice gets louder
        const float GainRelease = 1.0000866f;       // gain rises slowly: ×2 per second at most
        const float SilenceLevel = .002f;           // raw |sample| below this for >1 s while V is held: "no mic signal"
        // ducking: the rest of the game (AudioListener.volume) while a driver is on the radio
        const float DuckLevel = .3f;

        Game game;
        AudioClip mic;
        int micFreq, lastPos;
        float[] block;                      // one 10 ms read from the microphone
        readonly byte[] chunk = new byte[Chunk];
        int chunkN, seq;
        bool noMic;
        string lastLine = "";
        // resampler: averages the device samples that fall into each 8 kHz output sample
        float acc, held; int accN, phase;
        float env;
        // silent-mic hint
        bool heard, warned; float silentFor;
        // ducking state (1 = full volume)
        float duck = 1f, duckApplied = 1f;

        public static void Create(Game g) { Instance = g.gameObject.AddComponent<VoiceChat>(); Instance.game = g; }

        /// <summary>Full game volume at once (scene reload, pause, voice/online off). Nothing else sets AudioListener.volume.</summary>
        public static void ResetDuck()
        {
            AudioListener.volume = GameSettings.MasterVolume;
            if (Instance != null) { Instance.duck = 1f; Instance.duckApplied = 1f; Instance.masterApplied = GameSettings.MasterVolume; }
        }

        void OnDestroy() { AudioListener.volume = GameSettings.MasterVolume; if (Instance == this) Instance = null; }
        float masterApplied = -1f;

        void Update()
        {
            var online = Online.Instance;
            bool live = GameSettings.Voice && online != null && online.Connected && game.Started && !game.Paused;
            bool want = live && Inp.TalkHeld && !noMic;
            if (want && mic == null) StartMic();
            heard = false;
            if (mic != null) ReadMic(want);
            if (Talking && !want && chunkN > 0) Flush();
            Talking = want && mic != null;

            // a muted / blocked microphone delivers (near) silence: say so once per key press
            if (Talking)
            {
                if (heard) silentFor = 0;
                else if ((silentFor += Time.unscaledDeltaTime) > 1f && !warned) { warned = true; Hud.Toast("Mikrofon sesi gelmiyor", urgent: true); }
            }
            else { silentFor = 0; warned = false; }

            // ducking: lower the rest of the game while I talk or a remote driver is heard
            if (!live) duck = 1f;   // switched off, offline, menu or paused: restore at once
            else
            {
                float target = Talking || online.VoiceActive(.5f) ? DuckLevel : 1f;
                duck = Mathf.MoveTowards(duck, target, Time.unscaledDeltaTime * (target < duck ? 3.5f : 1.2f));   // ~0.2 s down, ~0.6 s up
            }
            // the settings' master volume (Ayarlar → Ses) scales everything, the ducking included
            float master = GameSettings.MasterVolume;
            if (duck != duckApplied || master != masterApplied) { duckApplied = duck; masterApplied = master; AudioListener.volume = duck * master; }

            // HUD line: me talking, or the most recent remote talker
            string who = Talking ? "Konuşuyorsun (V)" : online != null ? online.TalkerLine() : "";
            if (who != lastLine) { lastLine = who; Line = who; }
        }

#if UNITY_ANDROID
        // Unity adds the microphone permission to the app as soon as the Microphone class is referenced; the phone
        // version has no voice chat (Game.Mobile never creates this component), so the class stays out of the build
        void StartMic() { noMic = true; }
        void ReadMic(bool keep) { }
#else
        void StartMic()
        {
            if (Microphone.devices.Length == 0) { noMic = true; Hud.Toast("Mikrofon bulunamadı", urgent: true); return; }
            Microphone.GetDeviceCaps(null, out int min, out int max);
            micFreq = min == 0 && max == 0 ? 16000 : Mathf.Clamp(16000, min, max);
            block = new float[Mathf.Max(1, micFreq / 100)];   // 10 ms
            mic = Microphone.Start(null, true, 1, micFreq);
            lastPos = 0; acc = 0; accN = 0; phase = 0;
            silentFor = -1f;   // the device may need a moment to start: one extra second before the "no signal" hint
        }

        void ReadMic(bool keep)
        {
            int pos = Microphone.GetPosition(null), len = mic.samples;
            int avail = (pos - lastPos + len) % len;
            while (avail >= block.Length)
            {
                mic.GetData(block, lastPos);                   // wraps around the looping clip
                lastPos = (lastPos + block.Length) % len; avail -= block.Length;
                if (!keep) continue;
                for (int i = 0; i < block.Length; i++)
                {
                    float x = block[i];
                    if (x > SilenceLevel || x < -SilenceLevel) heard = true;
                    acc += x; accN++;
                    phase += Rate;                              // exact Rate/micFreq ratio for any device rate
                    if (phase < micFreq) continue;
                    if (accN > 0) { held = acc / accN; acc = 0; accN = 0; }
                    while (phase >= micFreq) { phase -= micFreq; Emit(held); }   // >1 only if the device is slower than 8 kHz
                }
            }
        }

#endif

        /// <summary>One 8 kHz sample: automatic gain (peak envelope → gain 1…16, fast attack, slow release, held below the noise floor), μ-law.</summary>
        void Emit(float x)
        {
            float a = x < 0 ? -x : x;
            env = a > env ? a : env * EnvRelease;
            RawEnv = env;
            float want = env > NoiseFloor ? Mathf.Clamp(Target / env, 1f, MaxGain) : Gain;   // background noise alone: don't pump it up
            Gain = want < Gain ? Gain + (want - Gain) * GainAttack : Mathf.Min(want, Gain * GainRelease);
            float y = x * Gain;
            if (y > .98f) y = .98f; else if (y < -.98f) y = -.98f;   // transients before the gain has come down
            chunk[chunkN++] = Encode(y);
            if (chunkN == Chunk) Flush();
        }

        void Flush()
        {
            if (chunkN == 0) return;
            var online = Online.Instance;
            if (online != null) { online.SendVoice(Convert.ToBase64String(chunk, 0, chunkN), seq++); SentChunks++; }
            chunkN = 0;
        }

        // ---------- G.711 μ-law ----------
        public static byte Encode(float f)
        {
            int pcm = Mathf.RoundToInt(f * 32767f);
            int sign = pcm < 0 ? 0x80 : 0;
            if (pcm < 0) pcm = -pcm;
            if (pcm > 32635) pcm = 32635;
            pcm += 0x84;
            int exponent = 7;
            for (int mask = 0x4000; (pcm & mask) == 0 && exponent > 0; exponent--, mask >>= 1) { }
            int mantissa = (pcm >> (exponent + 3)) & 0x0F;
            return (byte)~(sign | (exponent << 4) | mantissa);
        }

        static float[] decodeTable;
        public static float[] DecodeTable
        {
            get
            {
                if (decodeTable != null) return decodeTable;
                decodeTable = new float[256];
                for (int i = 0; i < 256; i++)
                {
                    int u = ~i & 0xFF;
                    int sign = u & 0x80, exponent = (u >> 4) & 7, mantissa = u & 0x0F;
                    int sample = (((mantissa << 3) + 0x84) << exponent) - 0x84;
                    decodeTable[i] = (sign != 0 ? -sample : sample) / 32768f;
                }
                return decodeTable;
            }
        }
    }

    /// <summary>
    /// One remote driver's voice: a jitter buffer read by OnAudioFilterRead on a clip-less AudioSource (documented
    /// generator mode, pulled every ~20 ms) with linear 8 kHz → output-rate interpolation. The old streamed 8 kHz
    /// AudioClip was read in large, undocumented blocks: tones arrived ~0.8 s late and bursts played as
    /// 200 ms / gap / 800 ms. The source is 2D, bypasses the listener low-pass (cab) and AudioListener.volume
    /// (ducking), and gets a slight pan and distance cue computed here.
    /// </summary>
    public class VoicePlayback : MonoBehaviour
    {
        const int Prime = VoiceChat.Chunk * 3 / 2;        // start once 150 ms are queued (i.e. after the 2nd chunk)
        const int Starve = VoiceChat.Rate * 3 / 10;       // 300 ms of continuous underrun = talker stopped: wait for a new cushion
        const int MaxQueued = VoiceChat.Rate * 6 / 10;    // > 600 ms queued (after a burst): skip back to the cushion

        readonly float[] ring = new float[VoiceChat.Rate * 2];
        int readPos, writePos, count, starved;
        bool primed;
        readonly object gate = new object();
        // audio thread interpolation state
        float prev, cur, frac;
        // written on the main thread, read on the audio thread (single float writes)
        float step = VoiceChat.Rate / 48000f, gainL = 1f, gainR = 1f;
        Transform listener;
        public float LastVoice = -99;   // unscaled time of the last chunk (the shop / map freeze Time.time)

        public static VoicePlayback Create(Transform parent)
        {
            var go = new GameObject("Voice");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0, 1.6f, 1.5f);   // roughly the driver's seat
            var src = go.AddComponent<AudioSource>();                    // before the script: its filter feeds this source
            src.playOnAwake = false;
            src.spatialBlend = 0; src.dopplerLevel = 0; src.priority = 0;   // 2D, never culled by the voice limit
            src.bypassListenerEffects = true;   // not muffled by the in-cab listener low-pass (BusAudio)
            src.bypassReverbZones = true;
            src.ignoreListenerVolume = true;    // exempt from the ducking (AudioListener.volume)
            src.ignoreListenerPause = true;     // radio stays live in the pause menu (no stale backlog afterwards)
            src.volume = 1f;
            var vp = go.AddComponent<VoicePlayback>();
            vp.src = src;
            var l = FindAnyObjectByType<AudioListener>();
            if (l != null) vp.listener = l.transform;
            vp.step = VoiceChat.Rate / (float)Mathf.Max(VoiceChat.Rate, AudioSettings.outputSampleRate);
            src.Play();
            return vp;
        }

        AudioSource src;

        void Update()
        {
            if (src != null && src.volume != GameSettings.MasterVolume) src.volume = GameSettings.MasterVolume;   // exempt from ducking, not from the master
            step = VoiceChat.Rate / (float)Mathf.Max(VoiceChat.Rate, AudioSettings.outputSampleRate);
            // mostly 2D: a slight pan towards the talker's dolmuş and at most −3 dB with distance
            float pan = 0, gain = 1f;
            if (listener != null)
            {
                var d = transform.position - listener.position;
                float dist = d.magnitude;
                if (dist > .5f) pan = Vector3.Dot(listener.right, d / dist) * .35f * Mathf.InverseLerp(2f, 10f, dist);
                gain = Mathf.Lerp(1f, .7f, Mathf.InverseLerp(15f, 150f, dist));
            }
            gainL = gain * (1f - Mathf.Max(0, pan));
            gainR = gain * (1f + Mathf.Min(0, pan));
        }

        public void Push(byte[] ulaw)
        {
            var table = VoiceChat.DecodeTable;
            lock (gate)
            {
                foreach (var b in ulaw)
                {
                    if (count == ring.Length) { readPos = (readPos + 1) % ring.Length; count--; }   // overflow: drop oldest
                    ring[writePos] = table[b]; writePos = (writePos + 1) % ring.Length; count++;
                }
                if (primed && count > MaxQueued)   // latency cap after a burst of late chunks
                {
                    int skip = count - Prime;
                    readPos = (readPos + skip) % ring.Length; count -= skip;
                }
            }
            LastVoice = Time.unscaledTime;
        }

        /// <summary>Next 8 kHz sample (under the lock). Short underruns stay primed; only real starvation re-primes.</summary>
        float Next()
        {
            if (!primed)
            {
                if (count < Prime) return 0;
                primed = true; starved = 0;
            }
            if (count == 0)
            {
                if (++starved > Starve) primed = false;
                return 0;
            }
            starved = 0;
            float v = ring[readPos]; readPos = (readPos + 1) % ring.Length; count--;
            return v;
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            float st = step, gl = gainL, gr = gainR, gm = (gl + gr) * .5f;
            lock (gate)
            {
                for (int i = 0; i < data.Length; i += channels)
                {
                    float s = prev + (cur - prev) * frac;
                    frac += st;
                    while (frac >= 1f) { frac -= 1f; prev = cur; cur = Next(); }
                    if (channels == 1) { data[i] = s * gm; continue; }
                    data[i] = s * gl; data[i + 1] = s * gr;
                    for (int c = 2; c < channels; c++) data[i + c] = 0;
                }
            }
        }
    }
}
