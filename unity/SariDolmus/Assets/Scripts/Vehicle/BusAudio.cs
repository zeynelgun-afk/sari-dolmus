using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Faz 3 audio, all synthesized (no sound files):
    /// - engine: an ON-load and an OFF-load loop recorded at a reference rpm, pitched by BusController.Rpm and
    ///   crossfaded by EngineLoad (the standard loop-based approach), plus a turbo whistle under load
    /// - tyre roll (speed), wind (speed²), squeal (slide), door, coins, horn
    /// - interior filter: low-pass on the listener when the camera is inside the bus
    /// - traffic: one 3D engine hum per car with Doppler
    /// - street life (2026-11-28): passenger murmur inside (scales with the people aboard), the open door lets the
    ///   street in (listener low-pass opens up), gulls by day, crickets on warm nights, other drivers honking
    ///   (now and then, and when they are stuck behind the stopped dolmuş, see Traffic)
    /// </summary>
    public class BusAudio : MonoBehaviour
    {
        const int Rate = 44100;
        const float RefRpm = 1200f;           // rpm the engine loops were synthesized at
        AudioSource engOn, engOff, turbo, roll, wind, squeal, horn, door, coin, ambience, murmur, crickets, crank;
        /// <summary>Tests (AutoShot audio A/B): rebuild the 0.7.1 ambience (brown noise at a fixed 0.12 / 0.07 at night).</summary>
        public static bool LegacyAmbience;
        /// <summary>Tests (audio A/B): no random gulls / distant honks (they would land in one phase only).</summary>
        public static bool StreetLifeOff;
        static AudioClip legacyClip, humClip;
        bool snapAmb;

        /// <summary>Tests: switch between the 0.7.1 ambience and the new one at once (paired A/B in one run).</summary>
        public void TestLegacyAmbience(bool on)
        {
            LegacyAmbience = on;
            ambience.clip = on ? (legacyClip ??= NoiseClip(7, .9f, 0f, brown: true)) : (humClip ??= CityHumClip());
            ambience.Play();
            snapAmb = true;
        }
        /// <summary>Engine sound on (after the ignition key's crank, or at once when a test starts the game).</summary>
        public bool EngineRunning;
        float catchT = -1;   // > 0: seconds since the engine caught (a short rev flare)
        AudioLowPassFilter listenerLp;
        Transform listenerT;
        BusController bus;
        float doorPrev;
        readonly AudioSource[] street = new AudioSource[4];
        int streetNext;
        float nextGull = 10f, nextHonk = 6f;
        static AudioClip[] gullClips, carHornClips;
        static BusAudio instance;
        /// <summary>Tests: how many street one-shots (gulls, horns) have played.</summary>
        public static int StreetSounds;

        public void Init(BusController b)
        {
            bus = b;
            instance = this; StreetSounds = 0;
            electric = b.Spec.Electric; bike = b.Spec.Bike;
            engOn = Src(bike ? ScooterClip(true) : electric ? MotorClip(true) : EngineClip(true), true, 0f, .7f);
            engOff = Src(bike ? ScooterClip(false) : electric ? MotorClip(false) : EngineClip(false), true, 0f, .7f);
            turbo = Src(ToneClip(1, 0f), true, 0f, .6f);
            roll = Src(NoiseClip(3, .08f, 0f), true, 0f, .5f);
            wind = Src(NoiseClip(4, .35f, 0f), true, 0f, .2f);
            squeal = Src(NoiseClip(5, .25f, 1250f), true, 0f, .6f);
            horn = Src(bike ? (scooterHorn ??= ScooterHornClip()) : HornClip(0), false, .6f, .6f);
            door = Src(DoorClip(), false, .5f, .7f);
            coin = Src(CoinClip(), false, .5f, .3f);
            foreach (var s in new[] { engOn, engOff, turbo, roll, wind, squeal }) s.Play();
            crank = Src(electric ? ReadyChimeClip() : StarterClip(), false, .55f, .6f);
            if (bike) { crank.pitch = 1.9f; crank.volume = .4f; }   // the small electric starter of a 125: higher, shorter
            EngineRunning = false;   // the start screen's ignition key starts it (Crank); tests call StartGame directly

            // distant city hum, non-spatial. Until 0.7.1 this was brown noise at 0.12 whose hard-clamped random walk
            // reached up into the treble: players heard a constant hiss, standing still too (2026-12-07). Now a low,
            // slowly swelling rumble (two-pole low-pass ~200 Hz) on the "Ortam sesi" slider; 0 = silent.
            var amb = new GameObject("CityAmbience");
            amb.transform.SetParent(transform.parent, false);
            ambience = amb.AddComponent<AudioSource>();
            ambience.clip = LegacyAmbience ? (legacyClip ??= NoiseClip(7, .9f, 0f, brown: true)) : (humClip ??= CityHumClip()); ambience.loop = true; ambience.volume = 0; ambience.spatialBlend = 0; ambience.Play();
            crickets = amb.AddComponent<AudioSource>();
            crickets.clip = CricketClip(); crickets.loop = true; crickets.volume = 0; crickets.spatialBlend = 0; crickets.Play();

            // passengers talking among themselves: heard inside, or through the open door
            murmur = Src(BabbleClip(), true, 0f, 0f);
            murmur.time = Random.Range(0f, murmur.clip.length * .9f);
            murmur.Play();

            // pooled 3D one-shots out in the street
            if (gullClips == null) gullClips = new[] { GullClip(0), GullClip(1) };
            if (carHornClips == null) carHornClips = new[] { CarHornClip(0), CarHornClip(1), CarHornClip(2) };
            var sfx = new GameObject("StreetSfx");
            sfx.transform.SetParent(transform.parent, false);
            for (int i = 0; i < street.Length; i++)
            {
                var go = new GameObject("Sfx" + i);
                go.transform.SetParent(sfx.transform, false);
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false; s.spatialBlend = 1; s.dopplerLevel = 0;
                s.minDistance = 6; s.maxDistance = 140; s.rolloffMode = AudioRolloffMode.Logarithmic;
                street[i] = s;
            }

            var listener = FindAnyObjectByType<AudioListener>();
            if (listener) { listenerLp = listener.gameObject.AddComponent<AudioLowPassFilter>(); listenerT = listener.transform; }
        }

        void PlayStreet(AudioClip clip, Vector3 at, float volume, float pitch)
        {
            var s = street[streetNext]; streetNext = (streetNext + 1) % street.Length;
            s.transform.position = at; s.clip = clip; s.volume = volume; s.pitch = pitch;
            s.Play();
            StreetSounds++;
        }

        /// <summary>A traffic car leans on its horn (Traffic: stuck behind the dolmuş).</summary>
        public static void CarHonk(Vector3 at, int seed)
        {
            if (instance == null) return;
            instance.PlayStreet(carHornClips[seed % carHornClips.Length], at, .55f, .95f + (seed % 5) * .03f);
        }

        /// <summary>Gulls by day (not in rain/snow), random honks from nearby cars (fewer at night).</summary>
        void StreetLife()
        {
            if (StreetLifeOff) return;
            float now = Time.time;
            var atm = Atmosphere.Current;
            bool night = atm != null && (atm.timeOfDay == Atmosphere.TimeOfDay.Night || atm.timeOfDay == Atmosphere.TimeOfDay.FullMoon);
            bool fair = atm == null || (atm.weather != Atmosphere.Weather.Rain && atm.weather != Atmosphere.Weather.Storm && atm.weather != Atmosphere.Weather.Snow);
            Vector3 lp = listenerT ? listenerT.position : transform.position;
            if (now >= nextGull)
            {
                nextGull = now + Random.Range(16f, 40f);
                if (!night && fair)
                {
                    float a = Random.Range(0f, Mathf.PI * 2), r = Random.Range(22f, 45f);
                    if (GameSettings.AmbienceVolume > 0) PlayStreet(gullClips[Random.Range(0, gullClips.Length)], lp + new Vector3(Mathf.Cos(a) * r, Random.Range(14f, 24f), Mathf.Sin(a) * r), .45f * GameSettings.AmbienceVolume, Random.Range(.92f, 1.08f));
                }
            }
            if (now >= nextHonk)
            {
                nextHonk = now + (night ? Random.Range(40f, 90f) : Random.Range(12f, 32f));
                var cars = Traffic.Cars;
                if (cars.Count > 0)
                {
                    int start = Random.Range(0, cars.Count);
                    for (int k = 0; k < cars.Count; k++)
                    {
                        var c = cars[(start + k) % cars.Count];
                        float dx = c.x - lp.x, dz = c.z - lp.z;
                        if (dx * dx + dz * dz > 18 * 18 && dx * dx + dz * dz < 80 * 80)
                        {
                            if (GameSettings.AmbienceVolume > 0) PlayStreet(carHornClips[Random.Range(0, carHornClips.Length)], new Vector3(c.x, 1f, c.z), .4f * GameSettings.AmbienceVolume, Random.Range(.92f, 1.08f));
                            break;
                        }
                    }
                }
            }
        }

        AudioSource Src(AudioClip c, bool loop, float vol, float spatial)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.clip = c; s.loop = loop; s.volume = vol; s.spatialBlend = spatial; s.dopplerLevel = 0; s.playOnAwake = false;
            s.minDistance = 4; s.maxDistance = 80; s.rolloffMode = AudioRolloffMode.Logarithmic;
            return s;
        }

        public void Horn() => horn.Play();

        /// <summary>Ignition key at START: the starter turns the diesel over, then it catches (EngineCatch). e-JEST: ready chime.</summary>
        public void Crank() { crank.Play(); }

        /// <summary>The engine runs from now on (a short rev flare on the diesel).</summary>
        public void EngineCatch() { if (EngineRunning) return; EngineRunning = true; if (!electric) catchT = 0; }

        /// <summary>Seconds from Crank() to the moment the engine should catch.</summary>
        public float CrankSeconds => electric ? .35f : bike ? .55f : .95f;

        /// <summary>
        /// Starter motor: a geared whine (~180 Hz, rising as it spins up) with the four cylinders' compression strokes
        /// slowing it rhythmically (~9 Hz), then the first firings. ~1.1 s.
        /// </summary>
        static AudioClip StarterClip()
        {
            int n = (int)(Rate * 1.15f); var d = new float[n]; var rnd = new System.Random(77);
            double ph = 0, cph = 0; float lp = 0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float spin = Mathf.Clamp01(t / .25f);
                float comp = (float)(.5 + .5 * System.Math.Sin(cph));             // compression load per cylinder
                cph += 2 * System.Math.PI * (7.5f + 2.5f * spin) / Rate;
                float f = (120f + 70f * spin) * (1f - .12f * comp);
                ph += 2 * System.Math.PI * f / Rate;
                float whine = (float)(System.Math.Sin(ph) * .5 + System.Math.Sin(2 * ph + .3) * .25 + System.Math.Sin(3 * ph) * .1);
                lp += (((float)rnd.NextDouble() - .5f) - lp) * .12f;
                float chug = Mathf.Pow(comp, 6) * (lp * 2.2f + .35f * Mathf.Sin(2 * Mathf.PI * 55 * t));
                float env = Mathf.Clamp01(t / .03f) * Mathf.Clamp01((1.15f - t) / .1f);
                // the last ~0.2 s: first firings, the engine takes over
                float fire = t > .9f ? Mathf.Pow(Mathf.Abs(Mathf.Sin(2 * Mathf.PI * 13 * t)), 8) * .6f : 0;
                d[i] = (whine * .32f * (1f - .5f * Mathf.Clamp01((t - .85f) / .3f)) + chug * .45f + fire) * env * .5f;
            }
            return Make("Starter", d);
        }

        /// <summary>e-JEST "ready": two soft rising tones.</summary>
        static AudioClip ReadyChimeClip()
        {
            int n = (int)(Rate * .6f); var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate; int k = t < .18f ? 0 : 1; float lt = t - k * .18f;
                float f = k == 0 ? 880f : 1318.5f;
                d[i] = Mathf.Sin(2 * Mathf.PI * f * t) * Mathf.Clamp01(lt / .01f) * Mathf.Exp(-lt * 7f) * .3f;
            }
            return Make("Ready", d);
        }

        /// <summary>
        /// Distant city: a deep rumble (white noise through two one-pole low-passes, ~200 Hz) that swells and fades
        /// slowly (three incommensurate LFOs, 0.05–0.17 Hz), 14 s long and cross-faded into its own start so the loop
        /// has no seam or dip. Nothing above ~1 kHz is audible: no hiss.
        /// </summary>
        static AudioClip CityHumClip()
        {
            int n = Rate * 14, fade = Rate * 2; var g = new float[n + fade];
            var rnd = new System.Random(707); float a = 0, b = 0, c = 0;
            const float k1 = .028f, k2 = .028f;
            for (int i = 0; i < g.Length; i++)
            {
                float w = (float)rnd.NextDouble() - .5f;
                a += (w - a) * k1; b += (a - b) * k2;
                c += (b - c) * .5f;
                float t = (float)i / Rate;
                float swell = .62f + .2f * Mathf.Sin(2 * Mathf.PI * .05f * t) + .12f * Mathf.Sin(2 * Mathf.PI * .113f * t + 1.3f) + .06f * Mathf.Sin(2 * Mathf.PI * .171f * t + 2.1f);
                g[i] = c * swell;
            }
            float peak = 1e-4f; for (int i = 0; i < g.Length; i++) peak = Mathf.Max(peak, Mathf.Abs(g[i]));
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float v = g[i];
                if (i < fade) { float x = (float)i / fade; v = g[i] * Mathf.Sin(x * Mathf.PI / 2) + g[n + i] * Mathf.Cos(x * Mathf.PI / 2); }   // equal-power seam
                d[i] = v / peak * .7f;
            }
            return Make("CityHum", d);
        }

        static readonly AudioClip[] HornClips = new AudioClip[4];
        /// <summary>Shop horn: 0 classic, 1 air horn, 2 melody, 3 small beep. Clips are synthesized once and cached.</summary>
        public void SetHorn(int variant)
        {
            if (bike) return;   // the scooter keeps its own little horn (the shop's horns are for the dolmuş)
            variant = Mathf.Clamp(variant, 0, HornClips.Length - 1);
            if (HornClips[variant] == null) HornClips[variant] = HornClip(variant);
            horn.Stop(); horn.clip = HornClips[variant];
        }
        public void Coins() => coin.Play();

        public void Tick(bool cameraInside, float doorT, int aboard)
        {
            float dt = Time.deltaTime;
            float load = Mathf.Clamp01(bus.EngineLoad);
            float master = cameraInside ? 1.15f : 1f;
            float flare = 1f;
            if (catchT >= 0) { catchT += dt; flare = 1f + .55f * Mathf.Exp(-catchT * 3.5f) * Mathf.Clamp01(catchT * 12f); if (catchT > 2f) catchT = -1; }
            if (!EngineRunning) master = 0;
            if (bike)
            {   // single-cylinder scooter: buzzy, rises with the CVT's engine speed, a little louder under throttle
                engOn.pitch = engOff.pitch = Mathf.Clamp(bus.Rpm * flare / ScooterRefRpm, .22f, 1.75f);
                engOn.volume = Mathf.Lerp(engOn.volume, (.08f + .30f * load) * master, dt * 10);
                engOff.volume = Mathf.Lerp(engOff.volume, (.20f - .12f * load) * master, dt * 10);
                turbo.volume = 0;
            }
            else if (electric)
            {   // e-JEST: silent at a standstill; the motor/gear whine rises with speed, louder under power
                float moving = Mathf.Clamp01(Mathf.Abs(bus.V) / 2f);
                engOn.pitch = engOff.pitch = Mathf.Clamp(bus.Rpm / MotorRefRpm, .12f, 3f);
                engOn.volume = Mathf.Lerp(engOn.volume, (.05f + .2f * load) * moving * master, dt * 10);
                engOff.volume = Mathf.Lerp(engOff.volume, .06f * moving * master, dt * 10);
                turbo.volume = 0;
            }
            else
            {
                engOn.pitch = engOff.pitch = Mathf.Clamp(bus.Rpm * flare / RefRpm, .5f, 3.6f);
                engOn.volume = Mathf.Lerp(engOn.volume, (.12f + .38f * load + (flare - 1f) * .3f) * master, dt * 10);
                engOff.volume = Mathf.Lerp(engOff.volume, (.30f - .22f * load) * master, dt * 10);
                turbo.pitch = Mathf.Clamp(bus.Rpm / 2500f, .3f, 1.8f);
                turbo.volume = Mathf.Lerp(turbo.volume, load * Mathf.InverseLerp(1500, 3500, bus.Rpm) * .05f, dt * 4);
            }

            float sp = Mathf.Abs(bus.V);
            roll.volume = Mathf.Lerp(roll.volume, Mathf.Clamp01(sp / 25f) * .25f, dt * 6);
            roll.pitch = .7f + sp * .02f;
            wind.volume = Mathf.Lerp(wind.volume, Mathf.Clamp01(sp * sp / 900f) * (bike ? (cameraInside ? .42f : .3f) : cameraInside ? .12f : .3f), dt * 4);   // in a helmet the wind roars
            squeal.volume = Mathf.Lerp(squeal.volume, bus.Slide > .3f && sp > 4 ? .25f * bus.Slide : 0, dt * 10);
            squeal.pitch = .9f + sp * .01f;

            // inside: the cabin muffles the street, the open door lets it in
            if (listenerLp)
                listenerLp.cutoffFrequency = Mathf.Lerp(listenerLp.cutoffFrequency, cameraInside && !bike ? Mathf.Lerp(2600f, 9000f, doorT) : bike && cameraInside ? 9000f : 22000f, dt * 6);

            float people = Mathf.Min(aboard, 6);
            float talk = cameraInside ? people * .03f : people * .014f * doorT;
            murmur.volume = Mathf.Lerp(murmur.volume, talk, dt * 2);

            var atm = Atmosphere.Current;
            bool night = atm != null && (atm.timeOfDay == Atmosphere.TimeOfDay.Night || atm.timeOfDay == Atmosphere.TimeOfDay.FullMoon);
            bool warm = atm != null && (atm.season == Atmosphere.Season.Summer || atm.season == Atmosphere.Season.Spring);
            bool dry = atm == null || (atm.wetness < .1f && atm.snow < .1f && atm.wind < .5f);
            float amb = GameSettings.AmbienceVolume;
            crickets.volume = Mathf.Lerp(crickets.volume, night && warm && dry ? (cameraInside ? .05f : .09f) * amb : 0f, dt * .5f);
            if (LegacyAmbience) ambience.volume = night ? .07f : .12f;
            else ambience.volume = amb <= 0 ? 0 : Mathf.Lerp(ambience.volume, (night ? .05f : .08f) * amb, snapAmb ? 1f : dt * .5f);
            snapAmb = false;
            StreetLife();

            // door: play once when it starts moving
            if ((doorT > .02f && doorPrev <= .02f) || (doorT < .98f && doorPrev >= .98f)) door.Play();
            doorPrev = doorT;
        }

        static readonly AudioClip[] HumClips = new AudioClip[5];

        /// <summary>Attach a quiet 3D engine hum with Doppler to a traffic car.</summary>
        public static void AddCarHum(GameObject car, int seed)
        {
            var s = car.AddComponent<AudioSource>();
            int k = seed % HumClips.Length;
            if (HumClips[k] == null) HumClips[k] = HumClip(k);   // 5 shared clips instead of one per car
            s.clip = HumClips[k]; s.loop = true; s.volume = .18f; s.spatialBlend = 1; s.dopplerLevel = 1.2f;
            s.minDistance = 3; s.maxDistance = 45; s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.pitch = .9f + (seed % 7) * .04f;
            s.time = (seed * .137f) % 1f;
            s.Play();
        }

        // ---------- synthesis ----------
        static AudioClip Make(string name, float[] d) { var c = AudioClip.Create(name, d.Length, 1, Rate, false); c.SetData(d, 0); return c; }

        /// <summary>4-cyl diesel at RefRpm: firing = rpm/60*2 Hz. ON-load adds harmonics + combustion noise.</summary>
        static AudioClip EngineClip(bool onLoad)
        {
            int n = Rate; var d = new float[n];
            var rnd = new System.Random(onLoad ? 3 : 4);
            float f0 = RefRpm / 60f * 2f;                 // 40 Hz firing
            // integer number of cycles in 1 s → seamless loop
            float lp = 0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate, ph = 2 * Mathf.PI * f0 * t;
                float pulse = Mathf.Pow(Mathf.Abs(Mathf.Sin(ph * .5f)), onLoad ? 10 : 4);
                float v = .55f * Mathf.Sin(ph) + .28f * Mathf.Sin(2 * ph + 1) + .14f * Mathf.Sin(3 * ph + .5f) + .07f * Mathf.Sin(4 * ph);
                if (onLoad) v += .18f * Mathf.Sin(6 * ph + 2) + .1f * Mathf.Sin(8 * ph);
                lp += (((float)rnd.NextDouble() - .5f) - lp) * (onLoad ? .5f : .15f);
                v = v * (.5f + .5f * pulse) + lp * (onLoad ? .5f : .2f) * pulse;
                d[i] = v * .45f;
            }
            return Make(onLoad ? "EngineOn" : "EngineOff", d);
        }

        bool electric;
        const float MotorRefRpm = 3000f;   // rpm the electric motor loops were synthesized at

        bool bike;
        static AudioClip scooterHorn;
        const float ScooterRefRpm = 6000f;   // rpm the scooter loops were synthesized at: 50 firings/s

        /// <summary>
        /// 125 cc single-cylinder four-stroke at ScooterRefRpm: one firing every second turn = 50 Hz. Each firing is a
        /// sharp exhaust pulse ringing in the small silencer (~380 and ~760 Hz), on top of a buzzy series of 50 Hz
        /// harmonics; ON-load adds intake roar and more pulse. Integer cycles in 1 s → seamless loop.
        /// </summary>
        static AudioClip ScooterClip(bool onLoad)
        {
            int n = Rate; var d = new float[n];
            var rnd = new System.Random(onLoad ? 23 : 24);
            const float f0 = ScooterRefRpm / 60f / 2f;   // 50 Hz
            float lp = 0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float ph = t * f0 - Mathf.Floor(t * f0), since = ph / f0;   // seconds since the last firing
                float w = 2 * Mathf.PI * f0 * t;
                float buzz = 0;
                for (int h = 1; h <= 14; h++) buzz += Mathf.Sin(w * h + h * 1.7f) / Mathf.Pow(h, onLoad ? .75f : 1.1f);
                float ring = (Mathf.Sin(2 * Mathf.PI * 380f * since) * .7f + Mathf.Sin(2 * Mathf.PI * 760f * since + 1f) * .3f) * Mathf.Exp(-since * (onLoad ? 70f : 110f));
                lp += (((float)rnd.NextDouble() - .5f) - lp) * (onLoad ? .45f : .2f);
                float pulse = Mathf.Exp(-since * 160f);
                d[i] = (buzz * (onLoad ? .16f : .12f) + ring * (onLoad ? .55f : .35f) + lp * pulse * (onLoad ? .9f : .4f)) * .42f;
            }
            return Make(onLoad ? "ScooterOn" : "ScooterOff", d);
        }

        /// <summary>Scooter horn: a small electric "meep", two buzzing tones (~420 / 510 Hz), 0.4 s.</summary>
        static AudioClip ScooterHornClip()
        {
            int n = (int)(Rate * .4f); var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate, env = Mathf.Clamp01(t / .01f) * Mathf.Clamp01((.4f - t) / .04f);
                float a = Mathf.Sin(2 * Mathf.PI * 420f * t), b = Mathf.Sin(2 * Mathf.PI * 510f * t);
                float sq = Mathf.Clamp(a * 3f, -1, 1) * .5f + Mathf.Clamp(b * 3f, -1, 1) * .5f;   // diaphragm buzz
                d[i] = sq * env * .32f;
            }
            return Make("ScooterHorn", d);
        }

        /// <summary>
        /// Electric drive at MotorRefRpm: the motor's electrical whine (4 pole pairs → 200 Hz and harmonics), the
        /// reduction gear mesh (~1150 Hz) and a little inverter hiss. ON-load is brighter. Integer Hz → seamless 1 s loop.
        /// </summary>
        static AudioClip MotorClip(bool onLoad)
        {
            int n = Rate; var d = new float[n];
            var rnd = new System.Random(onLoad ? 13 : 14);
            float hp = 0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate, w = 2 * Mathf.PI * t;
                float v = .35f * Mathf.Sin(w * 200) + .18f * Mathf.Sin(w * 400 + 1) + .08f * Mathf.Sin(w * 800 + 2)
                        + (onLoad ? .22f : .08f) * Mathf.Sin(w * 1150) + (onLoad ? .07f : .02f) * Mathf.Sin(w * 2300 + .5f);
                float nz = (float)rnd.NextDouble() - .5f; hp = nz - hp * .6f;   // thin high hiss
                d[i] = (v + hp * (onLoad ? .05f : .03f)) * .4f;
            }
            return Make(onLoad ? "MotorOn" : "MotorOff", d);
        }

        static AudioClip ToneClip(int seed, float _)
        {
            int n = Rate; var d = new float[n];
            for (int i = 0; i < n; i++) { float t = (float)i / Rate; d[i] = .3f * Mathf.Sin(2 * Mathf.PI * 2200 * t) + .1f * Mathf.Sin(2 * Mathf.PI * 4400 * t); }
            return Make("Turbo", d);
        }

        static AudioClip NoiseClip(int seed, float smooth, float toneHz, bool brown = false)
        {
            int n = Rate * 2; var d = new float[n]; var rnd = new System.Random(seed); float lp = 0, br = 0;
            for (int i = 0; i < n; i++)
            {
                float w = (float)rnd.NextDouble() - .5f;
                lp += (w - lp) * smooth;
                br = Mathf.Clamp(br + w * .04f, -1, 1) * .998f;
                float v = brown ? br * 2f : lp;
                if (toneHz > 0) v = v * .6f + .25f * Mathf.Sin(2 * Mathf.PI * toneHz * i / Rate);
                // fade edges for a click-free loop
                float e = Mathf.Min(1, Mathf.Min(i, n - i) / 2000f);
                d[i] = v * e;
            }
            return Make("Noise" + seed, d);
        }

        static AudioClip HumClip(int seed)
        {
            int n = Rate; var d = new float[n]; var rnd = new System.Random(seed); float lp = 0;
            float f = 50 + seed % 5 * 6;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                lp += (((float)rnd.NextDouble() - .5f) - lp) * .08f;
                d[i] = (.4f * Mathf.Sin(2 * Mathf.PI * f * t) + .2f * Mathf.Sin(4 * Mathf.PI * f * t) + lp * .6f) * .4f;
            }
            return Make("Hum" + seed, d);
        }

        static AudioClip HornClip(int variant)
        {
            if (variant == 1)   // air horn: two low detuned saws, slow attack, long body
            {
                int n1 = (int)(Rate * .8f); var a = new float[n1];
                for (int i = 0; i < n1; i++)
                {
                    float t = (float)i / Rate, env = Mathf.Clamp01(t / .05f) * Mathf.Clamp01((.78f - t) / .08f);
                    float v = 0;
                    foreach (float f in new[] { 155f, 196f, 233f }) v += 2 * (t * f - Mathf.Floor(t * f + .5f));
                    a[i] = Mathf.Clamp(v * .3f, -.8f, .8f) * env * .45f;
                }
                return Make("HornAir", a);
            }
            if (variant == 2)   // melody: a short rising four-note arpeggio on a square-ish tone
            {
                float[] notes = { 392f, 494f, 587f, 784f }; const float step = .13f;
                int n2 = (int)(Rate * (step * notes.Length + .12f)); var m = new float[n2];
                for (int i = 0; i < n2; i++)
                {
                    float t = (float)i / Rate; int k = Mathf.Min(notes.Length - 1, (int)(t / step));
                    float lt = t - k * step, env = Mathf.Clamp01(lt / .01f) * (k == notes.Length - 1 ? Mathf.Exp(-lt * 6f) : Mathf.Clamp01((step - lt) / .015f));
                    float s = Mathf.Sin(2 * Mathf.PI * notes[k] * t);
                    m[i] = (Mathf.Sign(s) * .6f + s * .4f) * env * .22f;
                }
                return Make("HornMelody", m);
            }
            if (variant == 3)   // small car beep: high, short, two pulses
            {
                int n3 = (int)(Rate * .42f); var b = new float[n3];
                for (int i = 0; i < n3; i++)
                {
                    float t = (float)i / Rate; bool on = t < .16f || (t > .22f && t < .4f);
                    float saw(float f) => 2 * (t * f - Mathf.Floor(t * f + .5f));
                    b[i] = on ? (saw(523) + saw(659)) * .16f : 0;
                }
                return Make("HornBeep", b);
            }
            int n = Rate / 2; var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate, env = Mathf.Exp(-t * 7f) * .9f + .1f;
                float saw(float f) => 2 * (t * f - Mathf.Floor(t * f + .5f));
                d[i] = (saw(392) + saw(494)) * .18f * env * (t > .45f ? 0 : 1);
            }
            return Make("Horn", d);
        }

        static AudioClip DoorClip()
        {
            int n = (int)(Rate * .9f); var d = new float[n]; var rnd = new System.Random(9); float lp = 0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                lp += (((float)rnd.NextDouble() - .5f) - lp) * (.05f + .25f * t);   // rolling rail, brightening
                float clunk = t > .88f ? Mathf.Sin(2 * Mathf.PI * 90 * i / Rate) * Mathf.Exp(-(t - .88f) * 60) : 0;
                d[i] = (lp * .8f * Mathf.Sin(Mathf.PI * Mathf.Min(1, t / .88f)) + clunk * .6f) * .6f;
            }
            return Make("Door", d);
        }

        static AudioClip CoinClip()
        {
            int n = (int)(Rate * .6f); var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate; float v = 0;
                foreach (var (at, f) in new[] { (0f, 3100f), (.09f, 3700f), (.2f, 2900f) })
                    if (t >= at) v += Mathf.Sin(2 * Mathf.PI * f * (t - at)) * Mathf.Exp(-(t - at) * 18);
                d[i] = v * .25f;
            }
            return Make("Coins", d);
        }

        /// <summary>Herring gull: a few nasal "kee-ow" calls, a quick rise then a long falling glide.</summary>
        static AudioClip GullClip(int v)
        {
            var rnd = new System.Random(20 + v);
            int calls = 3 + v; const float callLen = .3f, gap = .11f;
            int n = (int)(Rate * (calls * (callLen * 1.4f + gap) + .2f)); var d = new float[n];
            double ph = 0; float noise = 0, t0 = 0;
            for (int c = 0; c < calls; c++)
            {
                float len = callLen * (c == 0 ? 1.4f : .75f + (float)rnd.NextDouble() * .3f);
                float fBase = 1050 + (float)rnd.NextDouble() * 200 + v * 140;
                int i0 = (int)(t0 * Rate), i1 = Mathf.Min(n, i0 + (int)(len * Rate));
                for (int i = i0; i < i1; i++)
                {
                    float t = (float)(i - i0) / (i1 - i0);
                    float f = fBase * (t < .18f ? 1f + t * 3.3f : 1.6f - (t - .18f) * .85f);
                    ph += 2 * System.Math.PI * f / Rate;
                    float env = Mathf.Clamp01(t / .05f) * Mathf.Clamp01((1 - t) / .3f);
                    noise += (((float)rnd.NextDouble() - .5f) - noise) * .35f;
                    float s = (float)(System.Math.Sin(ph) * .55 + System.Math.Sin(2 * ph + .4) * .32 + System.Math.Sin(3 * ph + 1.1) * .18);
                    s = Mathf.Clamp(s * 1.7f, -1, 1) * .65f + noise * .45f;   // nasal edge + breath
                    d[i] += s * env * .32f;
                }
                t0 += len + gap + (float)rnd.NextDouble() * .05f;
            }
            return Make("Gull" + v, d);
        }

        /// <summary>Other cars: 0 short double beep, 1 long annoyed blast, 2 light single tap.</summary>
        static AudioClip CarHornClip(int v)
        {
            float len = v == 1 ? .75f : v == 0 ? .5f : .22f;
            float fa = v == 2 ? 470f : 405f, fb = v == 2 ? 590f : 505f;
            int n = (int)(Rate * len); var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                bool on = v != 0 || t < .14f || t > .22f;
                if (!on) continue;
                float env = Mathf.Clamp01(t / .012f) * Mathf.Clamp01((len - t) / .03f);
                float sa = 2 * (t * fa - Mathf.Floor(t * fa + .5f)), sb = 2 * (t * fb - Mathf.Floor(t * fb + .5f));
                d[i] = Mathf.Clamp((sa + sb) * .5f, -.7f, .7f) * env * .4f;
            }
            return Make("CarHorn" + v, d);
        }

        /// <summary>
        /// Passenger murmur: three voices, each a sawtooth "glottis" through a resonator whose formant jumps per
        /// syllable, in phrases separated by pauses, then muffled. No words, just the sound of people chatting.
        /// </summary>
        static AudioClip BabbleClip()
        {
            int n = Rate * 7; var d = new float[n]; var rnd = new System.Random(31);
            for (int v = 0; v < 3; v++)
            {
                float f0 = 100 + v * 55 + (float)rnd.NextDouble() * 15;
                double ph = 0; float y1 = 0, y2 = 0;
                int i = (int)(rnd.NextDouble() * Rate * 1.5);
                while (i < n)
                {
                    int syl = 4 + rnd.Next(8);
                    for (int s = 0; s < syl && i < n; s++)
                    {
                        int len = (int)(Rate * (.1f + rnd.NextDouble() * .15f));
                        float formant = 420 + (float)rnd.NextDouble() * 1200, pitch = f0 * (.88f + (float)rnd.NextDouble() * .28f);
                        float w = 2 * Mathf.PI * formant / Rate, r = .985f, a1 = 2 * r * Mathf.Cos(w), a2 = -r * r;
                        for (int k = 0; k < len && i < n; k++, i++)
                        {
                            float t = (float)k / len;
                            ph += pitch * (1 + .06f * (1 - t)) / Rate;
                            float src = (float)(ph - System.Math.Floor(ph)) * 2 - 1;
                            float y = src * .02f + a1 * y1 + a2 * y2; y2 = y1; y1 = y;
                            d[i] += y * Mathf.Sin(Mathf.PI * t);
                        }
                    }
                    i += (int)(Rate * (.35f + rnd.NextDouble() * 1.3f));
                }
            }
            float lp = 0, peak = .001f;
            for (int i = 0; i < n; i++) { lp += (d[i] - lp) * .22f; d[i] = lp; peak = Mathf.Max(peak, Mathf.Abs(lp)); }
            for (int i = 0; i < n; i++) d[i] = d[i] / peak * .55f * Mathf.Min(1, Mathf.Min(i, n - i) / 3000f);
            return Make("Babble", d);
        }

        /// <summary>Two field crickets: trains of three 4.6/5.1 kHz pulses at slightly different rates.</summary>
        static AudioClip CricketClip()
        {
            int n = Rate * 4; var d = new float[n];
            for (int c = 0; c < 2; c++)
            {
                float f = c == 0 ? 4600f : 5100f, period = c == 0 ? .4f : .5f, off = c * .17f;
                for (int i = 0; i < n; i++)
                {
                    float t = (float)i / Rate, u = Mathf.Repeat(t - off, period);
                    if (u > .1f) continue;
                    float p = Mathf.Repeat(u, .033f);
                    if (p > .02f) continue;
                    float env = Mathf.Sin(Mathf.PI * p / .02f);
                    d[i] += Mathf.Sin(2 * Mathf.PI * f * t) * env * (c == 0 ? .25f : .16f);
                }
            }
            return Make("Crickets", d);
        }
    }
}
