using System;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Push-to-talk driver radio (hold V) over the same Supabase Realtime channel as the positions (Online.cs):
    /// microphone → 8 kHz mono → G.711 μ-law (64 kbit/s, "telsiz" quality) → 100 ms chunks (800 bytes, base64) as
    /// broadcast "v". Receivers play each driver from their dolmuş (3D, louder when close) through a small jitter
    /// buffer. No peer-to-peer connection: works behind any home router, no native plugin.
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

        Game game;
        AudioClip mic;
        int micFreq, decim, lastPos;
        float[] block;                      // one 10 ms read from the microphone
        readonly byte[] chunk = new byte[Chunk];
        int chunkN, seq;
        bool noMic;
        string lastLine = "";

        public static void Create(Game g) { Instance = g.gameObject.AddComponent<VoiceChat>(); Instance.game = g; }

        void Update()
        {
            var online = Online.Instance;
            bool want = GameSettings.Voice && online != null && online.Connected && game.Started && !game.Paused && Inp.TalkHeld && !noMic;
            if (want && mic == null) StartMic();
            if (mic != null) ReadMic(want);
            if (Talking && !want && chunkN > 0) Flush();
            Talking = want && mic != null;
            // HUD line: me talking, or the most recent remote talker
            string who = Talking ? "Konuşuyorsun (V)" : online != null ? online.TalkerLine() : "";
            if (who != lastLine) { lastLine = who; Line = who; }
        }

        void StartMic()
        {
            if (Microphone.devices.Length == 0) { noMic = true; Hud.Toast("Mikrofon bulunamadı"); return; }
            Microphone.GetDeviceCaps(null, out int min, out int max);
            micFreq = min == 0 && max == 0 ? 16000 : Mathf.Clamp(16000, min, max);
            decim = Mathf.Max(1, Mathf.RoundToInt(micFreq / (float)Rate));
            block = new float[decim * 80];   // 10 ms
            mic = Microphone.Start(null, true, 1, micFreq);
            lastPos = 0;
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
                for (int i = 0; i < block.Length; i += decim)
                {
                    float s = 0; for (int k = 0; k < decim; k++) s += block[i + k];
                    chunk[chunkN++] = Encode(Mathf.Clamp(s / decim * 1.6f, -1f, 1f));   // a little gain
                    if (chunkN == Chunk) Flush();
                }
            }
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

    /// <summary>One remote driver's voice: a jitter buffer feeding a streaming 8 kHz clip on their dolmuş.</summary>
    public class VoicePlayback : MonoBehaviour
    {
        readonly float[] ring = new float[VoiceChat.Rate * 2];
        int readPos, writePos, count;
        bool primed;
        readonly object gate = new object();
        public float LastVoice = -99;

        void Start()
        {
            var src = gameObject.AddComponent<AudioSource>();
            src.clip = AudioClip.Create("Voice", VoiceChat.Rate, 1, VoiceChat.Rate, true, OnRead);
            src.loop = true; src.spatialBlend = .55f;   // mostly positional, still audible across the block
            src.minDistance = 8; src.maxDistance = 150; src.rolloffMode = AudioRolloffMode.Logarithmic; src.dopplerLevel = 0;
            src.volume = 1f;
            src.Play();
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
                if (count >= VoiceChat.Chunk * 2) primed = true;   // 200 ms cushion before playing
            }
            LastVoice = Time.time;
        }

        void OnRead(float[] data)
        {
            lock (gate)
            {
                for (int i = 0; i < data.Length; i++)
                {
                    if (primed && count > 0) { data[i] = ring[readPos]; readPos = (readPos + 1) % ring.Length; count--; }
                    else { data[i] = 0; primed = false; }
                }
            }
        }
    }
}
