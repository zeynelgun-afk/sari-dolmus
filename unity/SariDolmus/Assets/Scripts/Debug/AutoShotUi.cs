using System.Collections;
using System.IO;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// AutoShot for the 2026-12-07 interface and sound pack: start screen (idle, settings tabs, how-to, small window),
    /// the ignition key turning, a first-play tip, game over, the driver's hands on the wheel, and the paired audio A/B
    /// of the old ambience hiss against the new city hum (-sdAudioAB, measured on the listener's own mix).
    /// </summary>
    public partial class AutoShot
    {
        /// <summary>Start screen pictures, then the key: ends with the game started (as game.StartGame() did before).</summary>
        IEnumerator UiShots(Game game)
        {
            var hud = FindAnyObjectByType<Hud>();
            yield return RealWait(1.5f);   // the orbiting camera settles, the key appears
            var atm = game.atmosphere;
            Log($"start screen: intro={game.rig.Intro} key visible={(hud.Key != null && hud.Key.Visible)} crowns hidden for the camera={atm.CameraHiddenTrees} engine running={game.audioFx.EngineRunning} (expect True True n False)");
            yield return ScreenWithHud("00_menu_start");
            for (int t = 0; t < 4; t++)
            {
                hud.TestPage(1, t); yield return RealWait(.3f);
                yield return ScreenWithHud("00g_settings_" + t + "_" + new[] { "goruntu", "ses", "dunya", "oyun" }[t]);
            }
            hud.TestPage(2); yield return RealWait(.3f);
            yield return ScreenWithHud("00h_howto");
            hud.TestPage(0);
            // a small window: the same layout must fit 1280×720
            if (!Application.isBatchMode)
            {
                int w0 = Screen.width, h0 = Screen.height; var mode = Screen.fullScreenMode;
                Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
                float t0 = Time.realtimeSinceStartup;
                while ((Screen.width != 1280 || Screen.height != 720) && Time.realtimeSinceStartup - t0 < 4f) yield return null;
                yield return RealWait(.6f);
                Log($"small window: {Screen.width}x{Screen.height} (asked 1280x720)");
                yield return ScreenWithHud("00k_small_start");
                hud.TestPage(1, 2); yield return RealWait(.3f);
                yield return ScreenWithHud("00k_small_settings_dunya");
                hud.TestPage(1, 3); yield return RealWait(.3f);
                yield return ScreenWithHud("00k_small_settings_oyun");
                hud.TestPage(2); yield return RealWait(.3f);
                yield return ScreenWithHud("00k_small_howto");
                hud.TestPage(0);
                Screen.SetResolution(w0, h0, mode);
                t0 = Time.realtimeSinceStartup;
                while ((Screen.width != w0 || Screen.height != h0) && Time.realtimeSinceStartup - t0 < 4f) yield return null;
                yield return RealWait(.6f);
                Log($"window back: {Screen.width}x{Screen.height}");
            }
            // the key: turning, ON (lamps), START (cranking), then the engine runs and the camera glides behind the van
            game.BeginIgnition();
            string[] names = { "00f_key_0_turning", "00f_key_1_on", "00f_key_2_start" };
            float[] at = { .12f, Game.KeyOnT + .08f, Game.KeyStartT + .25f };
            for (int i = 0; i < 3; i++)
            {
                while (game.IgnitionT < at[i] && !game.Started) yield return null;
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, names[i] + ".png"));
                Log($"key {names[i]}: t={game.IgnitionT:F2} angle={hud.Key.KeyAngle:F0} lamps={hud.Key.LampsLit} engine={game.audioFx.EngineRunning}");
                yield return null;
            }
            float tw = Time.realtimeSinceStartup;
            while (!game.Started && Time.realtimeSinceStartup - tw < 5f) yield return null;
            Log($"ignition: started={game.Started} engine={game.audioFx.EngineRunning} after {Time.realtimeSinceStartup - tw:F2} s more (expect True True)");
            yield return null; yield return null;
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "00f_key_3_running.png"));
            yield return RealWait(2.2f);
            Log($"driving start: camera intro={game.rig.Intro} crowns hidden={atm.CameraHiddenTrees} key visible={hud.Key.Visible} (expect False n False)");
            yield return ScreenWithHud("00l_drive_start");
            hud.TestShowTip(2); yield return RealWait(.6f);
            yield return ScreenWithHud("00i_tip");
            hud.TestShowTip(-1);
        }

        /// <summary>The opening animation (UI/Intro.cs) at its start, middle and end: drawn by a test overlay.</summary>
        IEnumerator IntroShots()
        {
            if (Application.isBatchMode) yield break;
            var intro = Intro.CreateForTest();
            foreach (var (tt, name) in new[] { (.35f, "00a_intro_0_start"), (1.3f, "00a_intro_1_middle"), (2.0f, "00a_intro_2_drive"), (2.75f, "00a_intro_3_end") })
            {
                intro.TestT = tt; yield return RealWait(.25f);
                yield return ScreenWithHud(name);
            }
            Destroy(intro.gameObject);
            Log("intro: test frames saved (boot path: -sdIntroBoot)");
        }

        /// <summary>Game over card (end of the run: it locks the van).</summary>
        IEnumerator OverShot(Game game)
        {
            game.GameOver("Bir yayaya çarptın.");
            yield return RealWait(.6f);
            yield return ScreenWithHud("00j_game_over");
        }

        /// <summary>Driver's seat: hands straight, full left / right lock, indicator reach, horn; fist-to-rim distances.</summary>
        IEnumerator HandShots(Game game, string prefix)
        {
            var rig = game.rig; var arms = game.arms;
            if (arms == null) { Log("hands: MISSING (no DriverArms)"); yield break; }
            rig.mode = CameraRig.Interior; rig.SetOrbit(0, .58f, 1);
            Inp.Auto = default; Inp.Auto.brake = true; yield return Wait(.8f);
            Log($"hands straight: {arms.TestReport()} layer={DriverArms.Layer} visible={arms.gameObject.activeInHierarchy}");
            yield return Shot(game, prefix + "_straight");
            yield return ScreenWithHud(prefix + "_straight_hud");
            foreach (var (left, name) in new[] { (true, "left"), (false, "right") })
            {
                Inp.Auto = default; Inp.Auto.brake = true; if (left) Inp.Auto.left = true; else Inp.Auto.right = true;
                yield return Wait(1.3f);
                Log($"hands full {name}: steer={game.bus.Steer * Mathf.Rad2Deg:F0}deg {arms.TestReport()}");
                yield return Shot(game, prefix + "_" + name);
            }
            Inp.Auto = default; Inp.Auto.brake = true; yield return Wait(1.2f);
            arms.TestPose = 1; yield return Wait(.5f);
            Log($"hands signal: {arms.TestReport()}");
            yield return Shot(game, prefix + "_signal");
            arms.TestPose = 2; yield return Wait(.5f);
            Log($"hands horn: {arms.TestReport()}");
            yield return Shot(game, prefix + "_horn");
            arms.TestPose = -1; yield return Wait(.4f);
            // outside: no arms (only the driver's seat view draws them)
            rig.mode = CameraRig.Chase; rig.SetOrbit(.9f, .35f, .8f); yield return Wait(1f);
            Log($"hands outside: active={arms.gameObject.activeInHierarchy} (expect False)");
            yield return Shot(game, prefix + "_outside");
            rig.mode = CameraRig.Passenger; yield return Wait(.4f);
            yield return Shot(game, prefix + "_passenger_seat");
            rig.mode = CameraRig.Chase; rig.SetOrbit(0, .58f, 1); Inp.Auto = default;
        }

        // ---------- audio A/B ----------
        /// <summary>
        /// Van at rest with the engine idling, chase camera, no rain, no voice: 8 s of each ambience on the listener's
        /// final mix (a filter on the AudioListener). Logs RMS and the 2 kHz+ high-pass energy per phase with the wall
        /// clock (to cut a PipeWire monitor recording) and writes the mix to audio_ab.wav.
        /// </summary>
        IEnumerator AudioAB(Game game)
        {
            BusAudio.StreetLifeOff = true;
            game.rig.mode = CameraRig.Chase; game.rig.SetOrbit(0, .58f, 1);
            Inp.Auto = default; Inp.Auto.brake = true;
            var listener = FindAnyObjectByType<AudioListener>();
            var tap = listener.gameObject.AddComponent<AudioTap>();
            yield return RealWait(3f);
            Log($"audio setup: engine={game.audioFx.EngineRunning} weather={game.atmosphere.weather} wetness={game.atmosphere.wetness:F2} voice live={(VoiceChat.Instance != null && VoiceChat.Instance.Talking)} online={GameSettings.Online} listener volume={AudioListener.volume:F2} rate={AudioSettings.outputSampleRate}");
            var phases = new (string name, bool legacy, float amb)[] { ("legacy 0.7.1", true, .6f), ("new hum 60%", false, .6f), ("ambience 0", false, 0f), ("new hum 100%", false, 1f), ("legacy 0.7.1 again", true, .6f) };
            tap.Record = true;
            for (int i = 0; i < phases.Length; i++)
            {
                GameSettings.AmbienceVolume = phases[i].amb;
                game.audioFx.TestLegacyAmbience(phases[i].legacy);
                yield return RealWait(1.2f);   // settle (the old clip starts, filters fill)
                string t0 = System.DateTime.Now.ToString("HH:mm:ss.fff");
                tap.Phase = i + 1;
                yield return RealWait(8f);
                tap.Phase = 0;
                string t1 = System.DateTime.Now.ToString("HH:mm:ss.fff");
                tap.Stats(i + 1, out float rms, out float hf, out int n);
                Log($"audio phase {i + 1} '{phases[i].name}': wall {t0}–{t1} rms={Db(rms):F1} dBFS hf>2kHz={Db(hf):F1} dBFS samples={n}");
            }
            tap.Record = false;
            tap.WriteWav(Path.Combine(dir, "audio_ab.wav"));
            GameSettings.AmbienceVolume = .6f; game.audioFx.TestLegacyAmbience(false);
            BusAudio.StreetLifeOff = false; Inp.Auto = default;
        }

        static float Db(float x) => 20f * Mathf.Log10(Mathf.Max(1e-7f, x));
    }

    /// <summary>Tests: taps the listener's final mix (OnAudioFilterRead on the AudioListener's object).</summary>
    public class AudioTap : MonoBehaviour
    {
        public volatile int Phase;
        public volatile bool Record;
        readonly double[] sumSq = new double[8], hfSq = new double[8]; readonly int[] count = new int[8];
        readonly System.Collections.Generic.List<float> wav = new System.Collections.Generic.List<float>(48000 * 2 * 60);
        int channels = 2, rate = 48000;
        // 2nd-order Butterworth high-pass at 2 kHz (RBJ biquad)
        float b0, b1, b2, a1, a2, x1, x2, y1, y2;
        readonly object gate = new object();

        void Awake()
        {
            rate = AudioSettings.outputSampleRate;
            float w = 2 * Mathf.PI * 2000f / rate, cw = Mathf.Cos(w), al = Mathf.Sin(w) / (2 * .7071f), a0 = 1 + al;
            b0 = (1 + cw) / 2 / a0; b1 = -(1 + cw) / a0; b2 = (1 + cw) / 2 / a0; a1 = -2 * cw / a0; a2 = (1 - al) / a0;
        }

        void OnAudioFilterRead(float[] data, int ch)
        {
            channels = ch;
            int p = Phase;
            lock (gate)
            {
                for (int i = 0; i + ch - 1 < data.Length; i += ch)
                {
                    float m = 0; for (int c = 0; c < ch; c++) m += data[i + c]; m /= ch;
                    float y = b0 * m + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2; x2 = x1; x1 = m; y2 = y1; y1 = y;
                    if (p > 0) { sumSq[p] += m * m; hfSq[p] += y * y; count[p]++; }
                    if (Record) { wav.Add(data[i]); wav.Add(ch > 1 ? data[i + 1] : data[i]); }
                }
            }
        }

        public void Stats(int p, out float rms, out float hf, out int n)
        {
            lock (gate) { n = count[p]; rms = n > 0 ? (float)System.Math.Sqrt(sumSq[p] / n) : 0; hf = n > 0 ? (float)System.Math.Sqrt(hfSq[p] / n) : 0; }
        }

        public void WriteWav(string path)
        {
            float[] d; lock (gate) d = wav.ToArray();
            using var f = new BinaryWriter(File.Create(path));
            int bytes = d.Length * 2;
            f.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); f.Write(36 + bytes); f.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
            f.Write(16); f.Write((short)1); f.Write((short)2); f.Write(rate); f.Write(rate * 4); f.Write((short)4); f.Write((short)16);
            f.Write(System.Text.Encoding.ASCII.GetBytes("data")); f.Write(bytes);
            foreach (var v in d) f.Write((short)Mathf.Clamp(Mathf.RoundToInt(v * 32767f), -32768, 32767));
        }
    }
}
