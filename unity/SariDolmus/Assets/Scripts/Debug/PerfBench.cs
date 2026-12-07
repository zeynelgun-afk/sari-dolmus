using System.Collections;
using System.Collections.Generic;
using System.IO;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SariDolmus
{
    /// <summary>
    /// Perf-only run (-sdShots &lt;dir&gt; -sdPerf, real map, fixed "Yüksek", vsync off). Repeatable views (street,
    /// cab, boulevard, junction, night, rain). Per view: GPU / CPU main / render-thread time (FrameTimingManager,
    /// mean, median, p10/p90 over ~2 s) and the render counters (draw calls, SetPass, triangles, vertices, shadow
    /// casters): "base" with the world running, "base frozen" (Game.TestFreeze: traffic and people stand still, so
    /// GPU A/B deltas are not drowned by moving content), then GPU toggles (frozen, each feature off → delta), then
    /// CPU toggles (running). Static full-resolution screenshots of every view with a fixed line-up of people and
    /// cars, world frozen, HUD / grain / motion blur off, taken twice (noise floor).
    /// Lines start with "[AutoShot] PERF|view|what|…" (machine readable).
    /// Options: -sdPerfQuick (views + shots, no toggles), -sdPerfNoShots, -sdPerfViews street,cab,…, -sdPerfGrd
    /// (adds a GPU Resident Drawer off A/B at the very end: switching it rebuilds the pipeline).
    /// </summary>
    public partial class AutoShot
    {
        ProfilerRecorder rDraw, rSetPass, rTris, rVerts, rCasters, rMain, rWaitRT, rWaitPresent, rWaitLast, rWaitFps, rUpdate, rLate, rBrg;
        Game pg; Camera pcam; UniversalRenderPipelineAsset purp; Light psun; VolumeProfile ppost;

        struct PerfView { public string name; public Vector2 pos; public float heading; public int mode; public float yaw, el, zoom; public bool night, rain; }

        static bool HasArg(string a) => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), a) >= 0;

        IEnumerator PerfBench(Game game)
        {
            pg = game; pcam = game.rig.GetComponent<Camera>();
            purp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            foreach (var l in FindObjectsByType<Light>()) if (l.type == LightType.Directional) { psun = l; break; }
            foreach (var v in FindObjectsByType<Volume>()) if (v.priority == 50 && v.sharedProfile != null) ppost = v.sharedProfile;
            bool quick = HasArg("-sdPerfQuick"), noShots = HasArg("-sdPerfNoShots");
            string only = Arg("-sdPerfViews");

            game.StartGame(); game.PedestrianHitEnabled = false;
            yield return Wait(1f);
            QualityMenu.SetMode(1);   // fixed Yüksek (tests never save it)
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            yield return Wait(1f);
            LogSetup(game);

            rDraw = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            rSetPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            rTris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            rVerts = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Vertices Count");
            rCasters = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shadow Casters Count");
            // main thread work = "Main Thread" minus its waits (render thread, GPU present, frame cap)
            rMain = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread");
            rWaitRT = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Gfx.WaitForRenderThread");
            rWaitPresent = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Gfx.WaitForPresentOnGfxThread");
            rWaitLast = ProfilerRecorder.StartNew(ProfilerCategory.Render, "WaitForLastPresentation");
            rWaitFps = ProfilerRecorder.StartNew(new ProfilerCategory("VSync"), "WaitForTargetFPS");
            rUpdate = ProfilerRecorder.StartNew(new ProfilerCategory("PlayerLoop"), "Update.ScriptRunBehaviourUpdate");
            rLate = ProfilerRecorder.StartNew(new ProfilerCategory("PlayerLoop"), "PreLateUpdate.ScriptRunBehaviourLateUpdate");
            rBrg = ProfilerRecorder.StartNew(ProfilerCategory.Render, "BRG Draw Calls Count");
            Log($"perf cpu recorders valid: main={rMain.Valid} waitRT={rWaitRT.Valid} waitPresent={rWaitPresent.Valid} waitLast={rWaitLast.Valid} waitFps={rWaitFps.Valid} update={rUpdate.Valid} late={rLate.Valid} brg={rBrg.Valid}");

            var views = PerfViews(game);
            if (only != null) views.RemoveAll(v => System.Array.IndexOf(only.Split(','), v.name) < 0);

            if (HasArg("-sdPerfBoostTest"))
            {   // the sharper-Yüksek steps in play conditions (vsync, 60 fps cap; needs -sdBoost): street, then the cab
                QualitySettings.vSyncCount = 1; Application.targetFrameRate = 60;
                foreach (var name in new[] { "street2", "cab", "street2" })
                {
                    var bv = views.Find(x => x.name == name); yield return GoView(game, bv);
                    QualityMenu.SetMode(1);
                    for (int i = 0; i < 12; i++)
                    {
                        yield return RealWait(4f);
                        Log($"boost test {name} t={i * 4 + 4}s: step {QualityMenu.BoostStep} scale {QualityMenu.RenderScale:F2} window {QualityMenu.LastWindowFps:F0} fps work {QualityMenu.LastWindowWorkMs:F1} ms");
                    }
                }
                QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
                yield break;
            }
            if (HasArg("-sdPerfStress"))
            {   // the toggles that the run of 2026-12-06 23:05 was doing when the GPU hung (ring timeout): repeat them
                var sv = views.Find(x => x.name == "street2"); yield return GoView(game, sv);
                var trees = TreeRenderers(game);
                for (int i = 0; i < 30; i++)
                {
                    foreach (var r in trees) r.shadowCastingMode = i % 2 == 0 ? ShadowCastingMode.Off : ShadowCastingMode.On;
                    yield return RealWait(.25f);
                    if (i % 6 == 5) Log($"stress: tree shadow toggles {i + 1}");
                }
                for (int i = 0; i < 12; i++) { QualityMenu.SetMode(1 + i % 3); yield return RealWait(.4f); }
                QualityMenu.SetMode(1);
                for (int i = 0; i < 20; i++) { FarCull.Enabled = i % 2 == 1; yield return RealWait(.2f); }
                yield return PerfMeasure("street2", "after stress");
                Log("stress done (no hang)");
                yield break;
            }
            // 1) static screenshots (frozen world, deterministic line-up)
            if (!noShots) yield return PerfShots(game, views);

            // 2) every view: base (running), base frozen, GPU toggles (frozen), CPU toggles (running), base again
            foreach (var v in views)
            {
                yield return GoView(game, v);
                yield return PerfMeasure(v.name, "base");
                Game.TestFreeze = true; yield return RealWait(.5f);
                yield return PerfMeasure(v.name, "base frozen");
                if (!quick)
                {
                    // paired: every toggle right after its own base (the laptop's power limit drifts by several ms
                    // over a minute, so a single base per view is not a fair reference)
                    var toggles = Toggles(game, v);
                    var onlyT = Arg("-sdPerfOnly");   // e.g. "lazy|parked": only toggles whose name contains one of these
                    if (onlyT != null) toggles.RemoveAll(x => System.Array.FindIndex(onlyT.Split('|'), k => x.name.Contains(k)) < 0);
                    int reps = int.TryParse(Arg("-sdPerfReps"), out int rr) ? rr : 1;
                    foreach (var t in toggles)
                    {
                        if (HasArg("-sdPerfCpuOnly") && !t.live) continue;
                        string tag = t.live ? "" : " [frozen]";
                        Game.TestFreeze = !t.live; yield return RealWait(.3f);
                        for (int rep = 0; rep < reps; rep++)
                        {
                            yield return PerfMeasure(v.name, "~base" + tag, 1.5f);
                            t.on(); yield return RealWait(t.settle);
                            yield return PerfMeasure(v.name, t.name + tag, 1.5f);
                            t.off(); yield return RealWait(Mathf.Max(.4f, t.settle));   // LazyCells swaps back within its budget
                        }
                    }
                    Game.TestFreeze = false; yield return RealWait(.3f);
                    yield return PerfMeasure(v.name, "base again");
                }
                Game.TestFreeze = false;
            }
            // 3) the other levels (reference) and larger Yüksek pixel budgets
            int si = views.FindIndex(x => x.name == "street"), ci = views.FindIndex(x => x.name == "cab");
            if (si >= 0)
            {
                foreach (int mode in new[] { 2, 3 })
                {
                    QualityMenu.SetMode(mode);
                    yield return GoView(game, views[si]); yield return PerfMeasure("street", "level " + QualityMenu.Name);
                    if (ci >= 0) { yield return GoView(game, views[ci]); yield return PerfMeasure("cab", "level " + QualityMenu.Name); }
                }
                QualityMenu.SetMode(1);
                yield return GoView(game, views[si]);
                foreach (float mul in new[] { 1.6f, 100f })
                {
                    QualityMenu.HighBudgetMul = mul; QualityMenu.SetMode(1); yield return Wait(1f);
                    yield return PerfMeasure("street", $"Yüksek budget x{mul:F1} ({Mathf.RoundToInt(Screen.width * QualityMenu.RenderScale)}x{Mathf.RoundToInt(Screen.height * QualityMenu.RenderScale)})");
                }
                QualityMenu.HighBudgetMul = 1f; QualityMenu.SetMode(1);
                if (HasArg("-sdPerfGrd")) yield return FinalAB(game, views);
            }
            rDraw.Dispose(); rSetPass.Dispose(); rTris.Dispose(); rVerts.Dispose(); rCasters.Dispose();
            rMain.Dispose(); rWaitRT.Dispose(); rWaitPresent.Dispose(); rWaitLast.Dispose(); rWaitFps.Dispose(); rUpdate.Dispose(); rLate.Dispose(); rBrg.Dispose();
            Log("perf bench done");
        }

        // ---------- views ----------
        List<PerfView> PerfViews(Game game)
        {
            var list = new List<PerfView>();
            var net = RoadNet.Current; var oc = game.osmCity;
            oc.SpawnOn(Game.OsmStartRoad, out var sp, out var sh);
            list.Add(new PerfView { name = "street", pos = sp, heading = sh, mode = CameraRig.Chase, yaw = 0, el = .45f, zoom = 1f });
            list.Add(new PerfView { name = "cab", pos = sp, heading = sh, mode = CameraRig.Interior, yaw = 0, el = .58f, zoom = 1f });
            // the widest major street, in the middle (the boulevards)
            RoadNet.Edge wide = null;
            foreach (var e in net.Edges) if (e.len > 60 && e.Major && (wide == null || e.width > wide.width + .01f || (Mathf.Abs(e.width - wide.width) < .01f && e.len > wide.len))) wide = e;
            if (wide != null)
            {
                var p = RoadNet.PointAt(wide, wide.len / 2, out var t);
                var lane = p + RoadNet.Right(t) * wide.DriveLane;
                list.Add(new PerfView { name = "boulevard", pos = lane, heading = Mathf.Atan2(t.x, t.y), mode = CameraRig.Chase, yaw = 0, el = .45f, zoom = 1f });
                Log($"perf view boulevard: '{wide.name}' width {wide.width:F1} m");
            }
            // the busiest junction (most arms, signals preferred), 25 m before it on its longest arm
            RoadNet.Node hub = null;
            foreach (var n in net.Nodes) if (hub == null || n.edges.Count > hub.edges.Count || (n.edges.Count == hub.edges.Count && n.signal && !hub.signal)) hub = n;
            RoadNet.Edge arm = null;
            foreach (int ei in hub.edges) { var e = net.Edges[ei]; if (arm == null || e.len > arm.len) arm = e; }
            if (arm != null && arm.len > 30)
            {
                bool atA = arm.a == hub.id;
                var p = RoadNet.PointAt(arm, atA ? 25 : arm.len - 25, out var t);
                var dir = atA ? -t : t;   // drive towards the hub
                var lane = p + RoadNet.Right(dir) * arm.DriveLane;
                var jv = new PerfView { name = "junction", pos = lane, heading = Mathf.Atan2(dir.x, dir.y), mode = CameraRig.Chase, yaw = 0, el = .45f, zoom = 1f };
                list.Add(jv);
                var nv = jv; nv.name = "night"; nv.night = true; list.Add(nv);
                Log($"perf view junction: {hub.edges.Count} arms signal={hub.signal} on '{arm.name}'");
            }
            // 40 m further along the start street: the start view itself has the chase camera inside a tree crown
            var s2 = list[0]; s2.name = "street2"; s2.pos = sp + new Vector2(Mathf.Sin(sh), Mathf.Cos(sh)) * 40f; list.Insert(1, s2);
            var rv = s2; rv.name = "rain"; rv.rain = true; list.Add(rv);
            // the extras (OsmExtras.cs): the mosque nearest the start, the biggest playground, the side street with the
            // most front-garden walls near the start; each seen from 25 m back along its street
            PerfView Along(string name, Vector2 target, float back)
            {
                var e = net.Nearest(target, out float s, out _);
                var p = RoadNet.PointAt(e, Mathf.Clamp(s - back, 1f, e.len - 1f), out var t);
                if (s - back < 1f) { p = RoadNet.PointAt(e, Mathf.Clamp(s + back, 1f, e.len - 1f), out t); t = -t; }
                Log($"perf view {name}: '{e.name}' near {target.x:F0},{target.y:F0}");
                return new PerfView { name = name, pos = p + RoadNet.Right(t) * e.DriveLane, heading = Mathf.Atan2(t.x, t.y), mode = CameraRig.Chase, yaw = 0, el = .45f, zoom = 1f };
            }
            if (oc.MosqueInfo.Count > 0)
            {
                var best = oc.MosqueInfo[0];
                foreach (var mi in oc.MosqueInfo) if ((mi.centre - sp).sqrMagnitude < (best.centre - sp).sqrMagnitude) best = mi;
                list.Add(Along("mosque", new Vector2(best.door.x + best.fwd.x * 10f, best.door.z + best.fwd.z * 10f), 30f));
            }
            int bigPg = -1; float bigA = 0;
            for (int i = 0; i < oc.ParkInfo.Count; i++) if (oc.ParkInfo[i].kind == "playground" && oc.ParkInfo[i].hu * oc.ParkInfo[i].hv > bigA) { bigA = oc.ParkInfo[i].hu * oc.ParkInfo[i].hv; bigPg = i; }
            if (bigPg >= 0) list.Add(Along("park", oc.ParkInfo[bigPg].c, 25f));
            if (oc.GardenInfo.Count > 0)
            {   // the garden piece with the most other pieces within 50 m, among those within 600 m of the start
                int bestG = -1, bestN = -1;
                for (int i = 0; i < oc.GardenInfo.Count; i += 3)
                {
                    var gi = oc.GardenInfo[i]; var m = (gi.a + gi.b) / 2; if ((m - sp).magnitude > 600f) continue;
                    int n = 0; foreach (var h in oc.GardenInfo) if (((h.a + h.b) / 2 - m).sqrMagnitude < 2500f) n++;
                    if (n > bestN) { bestN = n; bestG = i; }
                }
                if (bestG >= 0) { var g = oc.GardenInfo[bestG]; list.Add(Along("garden", (g.a + g.b) / 2 + g.n * 6f, 25f)); }
            }
            return list;
        }

        IEnumerator GoView(Game game, PerfView v)
        {
            Game.TestFreeze = false;
            var atm = game.atmosphere;
            atm.SetTime(v.night ? Atmosphere.TimeOfDay.Night : Atmosphere.TimeOfDay.Day, true);
            atm.SetWeather(v.rain ? Atmosphere.Weather.Rain : Atmosphere.Weather.Overcast, true);
            Inp.Auto = default;
            game.bus.Teleport(v.pos.x, v.pos.y, v.heading);
            game.rig.mode = v.mode; game.rig.SetOrbit(v.yaw, v.el, v.zoom);
            yield return Wait(2.5f);   // camera springs, lamp distance check, temporal history
        }

        // ---------- measurement ----------
        static readonly List<float> gpuL = new List<float>(), mainL = new List<float>(), rtL = new List<float>(), cpuL = new List<float>();

        IEnumerator PerfMeasure(string view, string what, float seconds = 2f)
        {
            yield return null; yield return null;
            gpuL.Clear(); mainL.Clear(); rtL.Clear(); cpuL.Clear();
            double dc = 0, spc = 0, tr = 0, vx = 0, cs = 0, work = 0, scr = 0, brg = 0, tTraffic = 0, tPeople = 0, tBus = 0, tFar = 0; int n = 0, frames = 0;
            var workL = new List<float>();
            var ft = new FrameTiming[1];
            float t0 = Time.realtimeSinceStartup, tl = t0, sum = 0;
            while (Time.realtimeSinceStartup - t0 < seconds)
            {
                yield return null;
                float now = Time.realtimeSinceStartup; sum += now - tl; tl = now; frames++;
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, ft) > 0 && ft[0].gpuFrameTime > 0)
                {
                    gpuL.Add((float)ft[0].gpuFrameTime);
                    mainL.Add((float)System.Math.Max(0, ft[0].cpuMainThreadFrameTime - ft[0].cpuMainThreadPresentWaitTime));
                    rtL.Add((float)ft[0].cpuRenderThreadFrameTime);
                    cpuL.Add((float)ft[0].cpuFrameTime);
                }
                dc += rDraw.LastValue; spc += rSetPass.LastValue; tr += rTris.LastValue; vx += rVerts.LastValue; cs += rCasters.LastValue; n++;
                double w = (rMain.LastValue - rWaitRT.LastValue - rWaitPresent.LastValue - rWaitLast.LastValue - rWaitFps.LastValue) * 1e-6;
                work += w; workL.Add((float)w); scr += (rUpdate.LastValue + rLate.LastValue) * 1e-6; brg += rBrg.LastValue;
                tTraffic += Game.TestMsTraffic; tPeople += Game.TestMsPeople; tBus += Game.TestMsBusMission; tFar += FarCull.LastMs;
            }
            n = Mathf.Max(1, n);
            Log($"PERF|{view}|{what}|frames={frames}|fps={frames / sum:F1}|gpu={Avg(gpuL):F2}|gpuMed={Pct(gpuL, .5f):F2}|gpuP10={Pct(gpuL, .1f):F2}|gpuP90={Pct(gpuL, .9f):F2}" +
                $"|main={Avg(mainL):F2}|mainMed={Pct(mainL, .5f):F2}|render={Avg(rtL):F2}|cpu={Avg(cpuL):F2}|work={work / n:F2}|workMed={Pct(workL, .5f):F2}|scripts={scr / n:F2}|tTraffic={tTraffic / n:F2}|tPeople={tPeople / n:F2}|tBus={tBus / n:F2}|tFar={tFar / n:F2}|brgDraws={brg / n:F0}" +
                $"|draws={dc / n:F0}|setpass={spc / n:F0}|tris={tr / n / 1000:F0}k|verts={vx / n / 1000:F0}k|casters={cs / n:F0}" +
                $"|scale={QualityMenu.RenderScale:F2}|screen={Screen.width}x{Screen.height}");
        }

        static float Avg(List<float> l) { if (l.Count == 0) return -1; double s = 0; foreach (var x in l) s += x; return (float)(s / l.Count); }
        static float Pct(List<float> l, float q) { if (l.Count == 0) return -1; var a = l.ToArray(); System.Array.Sort(a); return a[Mathf.Clamp(Mathf.RoundToInt(q * (a.Length - 1)), 0, a.Length - 1)]; }

        // ---------- A/B toggles ----------
        struct Toggle { public string name; public System.Action on, off; public float settle; public bool live; }

        List<Toggle> Toggles(Game game, PerfView v)
        {
            var list = new List<Toggle>();
            void Gpu(string n, System.Action on, System.Action off, float settle = .6f) => list.Add(new Toggle { name = n, on = on, off = off, settle = settle });
            void Cpu(string n, System.Action on, System.Action off, float settle = .6f) => list.Add(new Toggle { name = n, on = on, off = off, settle = settle, live = true });
            var camData = pcam.GetUniversalAdditionalCameraData();
            bool cab = v.mode == CameraRig.Interior;
            bool full = v.name == "street2" || v.name == "cab" || v.name == "junction";

            if (LazyCells.Instance != null)
            {   // the Blender kits (buildings, street furniture) off: every cell shows its far band, the extra dressing hidden
                Gpu("KIT OFF (old buildings, street, people)", () => { LazyCells.KitOff = true; StreetKit.TestOff(true); Person.ModelsOff = true; }, () => { LazyCells.KitOff = false; StreetKit.TestOff(false); Person.ModelsOff = false; }, 3f);
                Cpu("KIT OFF (old buildings, street, people), running", () => { LazyCells.KitOff = true; StreetKit.TestOff(true); Person.ModelsOff = true; }, () => { LazyCells.KitOff = false; StreetKit.TestOff(false); Person.ModelsOff = false; }, 3f);
                Gpu("building kit off only", () => LazyCells.KitOff = true, () => LazyCells.KitOff = false, 3f);
                Gpu("people models off", () => Person.ModelsOff = true, () => Person.ModelsOff = false, 1f);
                Cpu("people models off, running", () => Person.ModelsOff = true, () => Person.ModelsOff = false, 1f);
            }
            var ocx = game.osmCity;
            if (ocx != null && (ocx.MosqueRoot != null || ocx.ParkRoot != null || ocx.GardenRoot != null))
            {   // the extras (OsmExtras.cs) off: their roots hidden (meshes, ground, mosque hall; colliders stay)
                var roots = new List<GameObject>();
                void Root(string label, GameObject r)
                {
                    if (r == null) return;
                    roots.Add(r);
                    Gpu(label, () => r.SetActive(false), () => r.SetActive(true), 1f);
                    Cpu(label + ", running", () => r.SetActive(false), () => r.SetActive(true), 1f);
                }
                Root("GARDEN OFF", ocx.GardenRoot); Root("PARK OFF", ocx.ParkRoot); Root("MOSQUE OFF", ocx.MosqueRoot);
                Gpu("EXTRAS OFF (garden, park, mosque)", () => { foreach (var r in roots) r.SetActive(false); }, () => { foreach (var r in roots) r.SetActive(true); }, 1f);
                Cpu("EXTRAS OFF (garden, park, mosque), running", () => { foreach (var r in roots) r.SetActive(false); }, () => { foreach (var r in roots) r.SetActive(true); }, 1f);
            }
            if (LazyCells.Instance != null)
            {   // whole-neighbourhood map: every detail cell built (as without LazyCells) vs only those near the camera
                Gpu("lazy cells off (all built)", () => LazyCells.Enabled = false, () => LazyCells.Enabled = true, 4f);
                Cpu("lazy cells off (all built), running", () => LazyCells.Enabled = false, () => LazyCells.Enabled = true, 4f);
            }
            var parkedRoot = game.osmCity != null ? game.osmCity.transform.Find("ParkedCars") : null;
            if (parkedRoot != null) Cpu("parked cars off, running", () => parkedRoot.gameObject.SetActive(false), () => parkedRoot.gameObject.SetActive(true));
            Gpu("far cull off (old behaviour)", () => FarCull.Enabled = false, () => FarCull.Enabled = true, 1f);
            Gpu("detail cull 140 m", () => QualityMenu.TestDetailCull = 140, () => QualityMenu.TestDetailCull = 0, 1f);
            float lodT = QualitySettings.meshLodThreshold;
            Gpu("mesh LOD off (threshold 0)", () => QualitySettings.meshLodThreshold = 0, () => QualitySettings.meshLodThreshold = lodT, 1f);
            var people = new List<Renderer>();
            foreach (var p in Person.All) if (p != null && !p.transform.IsChildOf(game.bus.transform)) people.AddRange(p.GetComponentsInChildren<Renderer>());
            Gpu("LEGACY (v0.7.0 behaviour)", () => Legacy(true), () => Legacy(false), 1.2f);
            Cpu("LEGACY (v0.7.0 behaviour), running", () => Legacy(true), () => Legacy(false), 1.2f);
            if (!HasArg("-sdPerfContent")) goto Features;
            // --- content (what holds the vertices / draws) ---
            var trees = TreeRenderers(game);
            Gpu($"trees off ({trees.Count})", () => { foreach (var r in trees) r.enabled = false; }, () => { foreach (var r in trees) r.enabled = true; });
            if (!v.night) Gpu("tree shadows off", () => { foreach (var r in trees) r.shadowCastingMode = ShadowCastingMode.Off; }, () => { foreach (var r in trees) r.shadowCastingMode = ShadowCastingMode.On; });
            var parked = game.osmCity.transform.Find("ParkedCars");
            if (parked != null) Gpu("parked cars off", () => parked.gameObject.SetActive(false), () => parked.gameObject.SetActive(true));
            Gpu("detail layer off", () => SetDetailCull(.01f), () => SetDetailCull(0f));
            Gpu($"people hidden ({people.Count} r)", () => { foreach (var r in people) if (r) r.enabled = false; }, () => { foreach (var r in people) if (r) r.enabled = true; });
            var cars = new List<Renderer>();
            foreach (var c in Traffic.Cars) if (c.g != null) foreach (var r in c.g.GetComponentsInChildren<Renderer>()) if (r.enabled) cars.Add(r);
            Gpu($"traffic hidden ({cars.Count} r)", () => { foreach (var r in cars) if (r) r.enabled = false; }, () => { foreach (var r in cars) if (r) r.enabled = true; });
            var busR = new List<Renderer>();
            foreach (var r in game.bus.GetComponentsInChildren<Renderer>()) if (r.enabled) busR.Add(r);
            Gpu($"dolmus hidden ({busR.Count} r)", () => { foreach (var r in busR) if (r) r.enabled = false; }, () => { foreach (var r in busR) if (r) r.enabled = true; });
            if (full)
            {
                var signs = new List<Renderer>(); var facade = new List<Renderer>();
                foreach (var r in game.facadeLife.GetComponentsInChildren<Renderer>()) (r.GetComponent<TextMesh>() != null ? signs : facade).Add(r);
                Gpu($"facade life parts off ({facade.Count})", () => { foreach (var r in facade) r.enabled = false; }, () => { foreach (var r in facade) r.enabled = true; });
                Gpu($"shop sign texts off ({signs.Count})", () => { foreach (var r in signs) r.enabled = false; }, () => { foreach (var r in signs) r.enabled = true; });
                var texts = new List<Renderer>();
                foreach (var tm in FindObjectsByType<TextMesh>()) { var r = tm.GetComponent<Renderer>(); if (r != null && r.enabled && !signs.Contains(r)) texts.Add(r); }
                Gpu($"other text meshes off ({texts.Count})", () => { foreach (var r in texts) r.enabled = false; }, () => { foreach (var r in texts) r.enabled = true; });
                var cells = new List<Renderer>(); var parts = new List<Renderer>(); var lampParts = new List<Renderer>();
                foreach (Transform c in game.osmCity.transform)
                {
                    if (c.name.StartsWith("OsmParts_")) parts.AddRange(c.GetComponents<Renderer>());
                    else if (c.name.StartsWith("Osm_")) cells.AddRange(c.GetComponents<Renderer>());
                }
                Gpu($"city cell meshes off ({cells.Count})", () => { foreach (var r in cells) r.enabled = false; }, () => { foreach (var r in cells) r.enabled = true; });
                Gpu($"city part meshes off ({parts.Count})", () => { foreach (var r in parts) r.enabled = false; }, () => { foreach (var r in parts) r.enabled = true; });
                var stops = new List<Renderer>();
                foreach (var r in game.mission.GetComponentsInChildren<Renderer>()) if (r.enabled && r.GetComponentInParent<Person>() == null) stops.Add(r);
                Gpu($"stops off ({stops.Count} r)", () => { foreach (var r in stops) r.enabled = false; }, () => { foreach (var r in stops) r.enabled = true; });
                var mapCam = GameObject.Find("MapCamera")?.GetComponent<Camera>();
                if (mapCam != null)
                {
                    Gpu("minimap camera off", () => mapCam.enabled = false, () => mapCam.enabled = true);
                    var md = mapCam.GetUniversalAdditionalCameraData();
                    Gpu("minimap: SSAO as before", () => Hud.MapSsao = true, () => Hud.MapSsao = false);
                    Gpu("minimap: shadows as before", () => md.renderShadows = true, () => md.renderShadows = false);
                    Gpu("minimap: no detail layer", () => mapCam.cullingMask &= ~(1 << MeshBatch.DetailLayer), () => mapCam.cullingMask |= 1 << MeshBatch.DetailLayer);
                }
            }
            Features:
            // --- pipeline features ---
            Gpu("opaque copy on (as before)", () => camData.requiresColorOption = CameraOverrideOption.On, () => camData.requiresColorOption = CameraOverrideOption.Off);
            if (!HasArg("-sdPerfFeatures")) goto Cpu;
            Gpu("all shadows off (main cam)", () => camData.renderShadows = false, () => camData.renderShadows = true);
            if (!v.night)
            {
                Gpu("sun shadows hard", () => psun.shadows = LightShadows.Hard, () => psun.shadows = LightShadows.Soft);
                var sunData = psun.GetUniversalAdditionalLightData();
                Gpu("sun soft shadows Medium", () => sunData.softShadowQuality = SoftShadowQuality.Medium, () => sunData.softShadowQuality = SoftShadowQuality.UsePipelineSettings);
                Gpu("shadow cascades 2", () => purp.shadowCascadeCount = 2, () => purp.shadowCascadeCount = 4);
                Gpu("shadow res 2048", () => purp.mainLightShadowmapResolution = 2048, () => purp.mainLightShadowmapResolution = 4096);
                Gpu("shadow distance 80", () => purp.shadowDistance = 80, () => purp.shadowDistance = 150);
            }
            Gpu("ssao off", () => QualityMenu.TestSsao(false), () => QualityMenu.TestSsao(true));
            if (full)
            {
                Gpu("ssao half-res", () => QualityMenu.TestSsaoDownsample(true), () => QualityMenu.TestSsaoDownsample(false));
                foreach (var (label, field, value) in SsaoVariants)
                {
                    int old = 0;
                    Gpu("ssao " + label, () => { old = QualityMenu.TestSsaoGet(field); QualityMenu.TestSsaoSet(field, value); if (field == "Source") QualityMenu.TestSsaoSet("NormalSamples", 2); }, () => { QualityMenu.TestSsaoSet(field, old); if (field == "Source") QualityMenu.TestSsaoSet("NormalSamples", 1); }, 1f);
                }
                Gpu("upscaler FSR1", () => purp.upscalingFilter = UpscalingFilterSelection.FSR, () => purp.upscalingFilter = UpscalingFilterSelection.STP, 1f);
                Gpu("upscaler bilinear (no STP)", () => purp.upscalingFilter = UpscalingFilterSelection.Linear, () => purp.upscalingFilter = UpscalingFilterSelection.STP, 1f);
                Gpu("post-processing off", () => camData.renderPostProcessing = false, () => camData.renderPostProcessing = true, 1f);
                Gpu("bloom off", () => SetPost<Bloom>(false), () => SetPost<Bloom>(true));
                Gpu("motion blur off", () => SetPost<MotionBlur>(false), () => SetPost<MotionBlur>(true));
                Gpu("film grain off", () => SetPost<FilmGrain>(false), () => SetPost<FilmGrain>(true));
                Gpu("vignette off", () => SetPost<Vignette>(false), () => SetPost<Vignette>(true));
                Gpu("reflection probes off", () => SetAll<ReflectionProbe>(false), () => SetAll<ReflectionProbe>(true));
                Gpu("far plane 310", () => pcam.farClipPlane = 310, () => pcam.farClipPlane = 600);
            }
            if (v.night)
            {
                var lamps = GameObject.Find("StreetLampLights");
                if (lamps != null) Gpu("street lamp lights off", () => lamps.SetActive(false), () => lamps.SetActive(true));
                Gpu("headlight shadow off", () => { foreach (var l in game.bus.GetComponentsInChildren<Light>()) if (l.name == "Headlight") l.shadows = LightShadows.None; },
                                            () => { foreach (var l in game.bus.GetComponentsInChildren<Light>()) if (l.name == "Headlight") { l.shadows = LightShadows.Soft; break; } });
            }
            if (v.rain)
            {
                var rain = game.atmosphere.transform.Find("Rain");
                if (rain != null) Cpu("rain particles hidden", () => rain.GetComponent<Renderer>().enabled = false, () => rain.GetComponent<Renderer>().enabled = true);
            }
            Cpu:
            // --- CPU side (world running) ---
            if (full)
            {
                Cpu($"people hidden, running", () => { foreach (var r in people) if (r) r.enabled = false; }, () => { foreach (var r in people) if (r) r.enabled = true; });
                Cpu("pedestrian system off", () => game.pedestrians.gameObject.SetActive(false), () => game.pedestrians.gameObject.SetActive(true));
                Cpu("fogged movers placed every frame (as before)", () => FarCull.MoverSkip = false, () => FarCull.MoverSkip = true);
                Cpu("traffic tick skipped", () => Game.TestSkip = 1, () => Game.TestSkip = 0);
                Cpu("pedestrian tick skipped", () => Game.TestSkip = 2, () => Game.TestSkip = 0);
                Cpu("physics off", () => Physics.simulationMode = SimulationMode.Script, () => Physics.simulationMode = SimulationMode.FixedUpdate);
                Cpu("atmosphere script off", () => game.atmosphere.enabled = false, () => game.atmosphere.enabled = true);
                Cpu("audio off", () => AudioListener.pause = true, () => AudioListener.pause = false);
                Cpu("far cull off, running", () => FarCull.Enabled = false, () => FarCull.Enabled = true, 1f);
                var hud = FindAnyObjectByType<Hud>();
                if (hud != null) Cpu("HUD (IMGUI) off", () => hud.enabled = false, () => hud.enabled = true);
                var mapCam = GameObject.Find("MapCamera")?.GetComponent<Camera>();
                if (mapCam != null) Cpu("minimap every frame (as before), running", () => Hud.MapEveryFrame = true, () => Hud.MapEveryFrame = false);
            }
            if (cab) Cpu("driver arms off", () => DriverArms.TestOff = true, () => DriverArms.TestOff = false);
            if (cab) Cpu("mirrors off", () => Mirrors.Enabled = false, () => Mirrors.Enabled = true);
            if (cab) Cpu("mirrors without SSAO", () => Mirrors.NoSsao = true, () => Mirrors.NoSsao = false);
            return list;
        }

        /// <summary>
        /// Before / after in one run: per view, the current build vs LEGACY + GPU Resident Drawer on (the 0.7.0 setup;
        /// switching the drawer rebuilds the pipeline, so this runs last), paired, running and frozen, twice.
        /// </summary>
        IEnumerator FinalAB(Game game, List<PerfView> views)
        {
            foreach (var v in views)
            {
                if (v.rain || v.name == "street") continue;
                yield return GoView(game, v);
                for (int rep = 0; rep < 2; rep++)
                    foreach (bool old in new[] { false, true })
                    {
                        Legacy(old);
                        purp.gpuResidentDrawerMode = old ? GPUResidentDrawerMode.InstancedDrawing : GPUResidentDrawerMode.Disabled;
                        yield return RealWait(1.5f);
                        string m = old ? "FINAL before (0.7.0: GRD on, legacy)" : "FINAL after";
                        yield return PerfMeasure(v.name, m + ", running", 2f);
                        Game.TestFreeze = true; yield return RealWait(.5f);
                        yield return PerfMeasure(v.name, m + " [frozen]", 2f);
                        Game.TestFreeze = false;
                    }
                Legacy(false); purp.gpuResidentDrawerMode = GPUResidentDrawerMode.Disabled;
            }
        }

        /// <summary>Switches the runtime-revertible optimisations of 2026-12-06 off (= the 0.7.0 behaviour) for a paired A/B.
        /// Not covered: the coarser FacadeLife spheres (built once).</summary>
        void Legacy(bool on)
        {
            FarCull.Enabled = !on; FarCull.MoverSkip = !on;
            Hud.MapSsao = on; Hud.MapEveryFrame = on;
            var mapCam = GameObject.Find("MapCamera")?.GetComponent<Camera>();
            if (mapCam != null)
            {
                var md = mapCam.GetUniversalAdditionalCameraData();
                md.renderShadows = on;
                md.requiresColorOption = on ? CameraOverrideOption.UsePipelineSettings : CameraOverrideOption.Off;
                md.requiresDepthOption = on ? CameraOverrideOption.UsePipelineSettings : CameraOverrideOption.Off;
            }
            pcam.GetUniversalAdditionalCameraData().requiresColorOption = on ? CameraOverrideOption.UsePipelineSettings : CameraOverrideOption.Off;
            LegacyHook?.Invoke(on);
        }
        /// <summary>Further optimisations register their own legacy switch here.</summary>
        public static System.Action<bool> LegacyHook;

        void SetPost<T>(bool on) where T : VolumeComponent { if (ppost != null && ppost.TryGet<T>(out var c)) c.active = on; }
        static void SetAll<T>(bool on) where T : Behaviour { foreach (var b in FindObjectsByType<T>()) b.enabled = on; }
        void SetDetailCull(float d) { var a = pcam.layerCullDistances; a[MeshBatch.DetailLayer] = d; pcam.layerCullDistances = a; }

        static List<Renderer> TreeRenderers(Game game)
        {
            var l = new List<Renderer>();
            foreach (Transform t in game.osmCity.transform) if (t.name.StartsWith("Tree_")) l.AddRange(t.GetComponentsInChildren<Renderer>());
            return l;
        }

        /// <summary>
        /// Mesh buffer bytes of every distinct mesh in the scene (vertex streams + index buffer), by top-level group:
        /// what the city's geometry costs in (GPU / shared) memory. Also used by the normal AutoShot run.
        /// </summary>
        void LogMeshBytes()
        {
            var seen = new HashSet<Mesh>(); var bytes = new Dictionary<string, long>(); long total = 0; int meshes = 0;
            foreach (var mf in FindObjectsByType<MeshFilter>())
            {
                var m = mf.sharedMesh; if (m == null || !seen.Add(m)) continue;
                long b = 0;
                for (int st = 0; st < m.vertexBufferCount; st++) b += (long)m.GetVertexBufferStride(st) * m.vertexCount;
                long idx = 0; for (int sm = 0; sm < m.subMeshCount; sm++) idx += (long)m.GetIndexCount(sm);
                b += idx * (m.indexFormat == UnityEngine.Rendering.IndexFormat.UInt32 ? 4 : 2);
                var t = mf.transform; while (t.parent != null && t.parent.parent != null && t.parent.name != "OsmCity") t = t.parent;
                string key = (t.parent != null && t.parent.name == "OsmCity") ? "OsmCity/" + System.Text.RegularExpressions.Regex.Replace(t.name, @"(_-?\d+)+$|\(Clone\)|_.*", "") : t.root.name + "/" + (t == mf.transform ? "" : t.name);
                bytes.TryGetValue(key, out var v); bytes[key] = v + b; total += b; meshes++;
            }
            var sb = new System.Text.StringBuilder($"mesh bytes: total {total / 1048576f:F0} MB in {meshes} meshes;");
            foreach (var kv in bytes) if (kv.Value > 1 << 20) sb.Append($" {kv.Key}={kv.Value / 1048576f:F0} MB;");
            Log(sb.ToString());
        }

        // ---------- setup / scene statistics ----------
        void LogSetup(Game game)
        {
            var a = purp;
            Log($"perf setup: screen {Screen.width}x{Screen.height} scale {QualityMenu.RenderScale:F2} upscaler {a.upscalingFilter} msaa {a.msaaSampleCount} hdr {a.supportsHDR} srpBatcher {a.useSRPBatcher} " +
                $"GRD {a.gpuResidentDrawerMode} shadows {a.shadowDistance} m/{a.shadowCascadeCount} casc/{a.mainLightShadowmapResolution} addShadows {a.supportsAdditionalLightShadows}/{a.additionalLightsShadowmapResolution} " +
                $"depthTex {a.supportsCameraDepthTexture} opaqueTex {a.supportsCameraOpaqueTexture} far {pcam.farClipPlane} api {SystemInfo.graphicsDeviceType} gpu '{SystemInfo.graphicsDeviceName}'");
            var f = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (f?.GetValue(a) is ScriptableRendererData[] list)
                foreach (var d in list)
                {
                    var sb = new System.Text.StringBuilder($"perf renderer '{d?.name}'");
                    if (d is UniversalRendererData u) sb.Append($" mode {u.renderingMode} depthPriming {u.depthPrimingMode} copyDepth {u.copyDepthMode}");
                    if (d != null) foreach (var feat in d.rendererFeatures) if (feat != null) sb.Append($" feature {feat.name}({feat.GetType().Name}) active={feat.isActive}");
                    Log(sb.ToString());
                }
            // renderers by top-level group, shadow casters, materials
            var groups = new Dictionary<string, int[]>();   // count, enabled, casting, vertices
            var mats = new HashSet<Material>();
            foreach (var r in FindObjectsByType<Renderer>())
            {
                var t = r.transform; while (t.parent != null && t.parent.parent != null && t.parent.name != "OsmCity") t = t.parent;
                string key = (t.parent != null && t.parent.name == "OsmCity") ? "OsmCity/" + System.Text.RegularExpressions.Regex.Replace(t.name, @"(_-?\d+)+$|\(Clone\)", "") : t.root.name + "/" + (t == r.transform ? "" : t.name);
                if (key.StartsWith("OsmCity/Osm_") || key.StartsWith("OsmCity/OsmParts_")) key = key.Substring(0, key.IndexOf('_', 8));
                if (r is MeshRenderer && r.GetComponent<TextMesh>() != null) key += "(text)";
                if (!groups.TryGetValue(key, out var g)) groups[key] = g = new int[4];
                g[0]++; if (r.enabled && r.gameObject.activeInHierarchy) g[1]++; if (r.shadowCastingMode != ShadowCastingMode.Off) g[2]++;
                var mf = r.GetComponent<MeshFilter>(); if (mf != null && mf.sharedMesh != null) g[3] += mf.sharedMesh.vertexCount;
                foreach (var m in r.sharedMaterials) if (m != null) mats.Add(m);
            }
            var sb2 = new System.Text.StringBuilder("perf renderers by group (count/enabled/casting/vertices):");
            foreach (var kv in groups) if (kv.Value[0] >= 5 || kv.Value[3] > 20000) sb2.Append($" {kv.Key}={kv.Value[0]}/{kv.Value[1]}/{kv.Value[2]}/{kv.Value[3] / 1000}k;");
            Log(sb2.ToString());
            LogMeshBytes();
            Log($"perf mesh LOD threshold {QualitySettings.meshLodThreshold}; materials in use: {mats.Count}; lights: {FindObjectsByType<Light>().Length}; reflection probes: {FindObjectsByType<ReflectionProbe>().Length}; cameras: {Camera.allCamerasCount}");
            foreach (var n in new[] { "Tree_Plane", "Tree_Turunc", "Tree_Palm", "Tree_Pine", "Tree_Cypress", "Car", "Van", "Pickup", "Dolmus" })
            {
                var pf = Resources.Load<GameObject>("Models/" + n); if (pf == null) continue;
                var sb = new System.Text.StringBuilder($"perf model {n}:");
                foreach (var mf in pf.GetComponentsInChildren<MeshFilter>(true))
                    if (mf.sharedMesh != null) sb.Append($" {mf.name}={mf.sharedMesh.vertexCount}v/{mf.sharedMesh.subMeshCount}sm/{TriCount(mf.sharedMesh)}t/{mf.sharedMesh.lodCount}lod");
                Log(sb.ToString());
            }
            int pv = 0, pr = 0, pc = 0;
            foreach (var p in Person.All) if (p != null) { pc++; foreach (var mf in p.GetComponentsInChildren<MeshFilter>()) { pr++; if (mf.sharedMesh != null) pv += mf.sharedMesh.vertexCount; } }
            Log($"perf people: {pc} persons, {pr} renderers, {pv / Mathf.Max(1, pc)} vertices each");
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            var names = new System.Text.StringBuilder($"perf recorder handles: {handles.Count};");
            int shown = 0;
            foreach (var h in handles)
            {
                var d = ProfilerRecorderHandle.GetDescription(h);
                string n = d.Name;
                if (shown < 120 && (n.Contains("Wait") || n.Contains("Present") || n.Contains("PlayerLoop") || n.Contains("Thread") || n.Contains("Cull") || n.StartsWith("Update.") || n.StartsWith("PreLateUpdate") || n.Contains("RenderLoop") || n.Contains("GPUResident") || n.Contains("BRG")))
                { names.Append($" [{d.Category.Name}] {n};"); shown++; }
            }
            Log(names.ToString());
            int tv = 0, tn = 0;
            foreach (var r in game.facadeLife.GetComponentsInChildren<MeshFilter>()) if (r.GetComponent<TextMesh>() != null && r.sharedMesh != null) { tn++; tv += r.sharedMesh.vertexCount; }
            Log($"perf shop sign texts: {tn}, {tv / Mathf.Max(1, tn)} vertices each");
            if (FarCull.Instance != null) Log($"perf far cull: {FarCull.Instance.Registered} renderers in {FarCull.Instance.CellCount} cells");
        }

        static int TriCount(Mesh m) { long n = 0; for (int i = 0; i < m.subMeshCount; i++) n += m.GetIndexCount(i); return (int)(n / 3); }

        // ---------- screenshots ----------
        IEnumerator PerfShots(Game game, List<PerfView> views)
        {
            var hud = FindAnyObjectByType<Hud>();
            // deterministic line-up in front of the start position: people at 7–40 m, cars at 14–60 m (opposite lane)
            var v0 = views[0];
            var fwd = new Vector2(Mathf.Sin(v0.heading), Mathf.Cos(v0.heading)); var right = new Vector2(fwd.y, -fwd.x);
            Rng.Reset(4242);   // test only: the city is built already
            var lineup = new List<GameObject>();
            float[] pd = { 7, 9, 11, 20, 24, 40 };
            for (int k = 0; k < pd.Length; k++)
            {
                var p = Person.Create(game.transform);
                var at = v0.pos + fwd * pd[k] + right * ((k % 3) - 1) * 1.1f;
                p.transform.SetPositionAndRotation(new Vector3(at.x, .02f, at.y), Quaternion.Euler(0, v0.heading * Mathf.Rad2Deg + 180 + (k - 3) * 15, 0));
                p.StandStill();
                lineup.Add(p.gameObject);
            }
            string[] models = { "Models/Car", "Models/Van", "Models/Pickup" };
            float[] cd = { 14, 30, 60 };
            for (int k = 0; k < 3; k++)
            {
                var pf = Resources.Load<GameObject>(models[k]); if (pf == null) continue;
                var g = SimpleCar.FromPrefab(pf, game.transform, MatLib.Hex(k == 0 ? 0xa33a32 : k == 1 ? 0xf0f0f0 : 0x3a6ea5), false, out _);
                var at = v0.pos + fwd * cd[k] - right * 3.4f;
                g.transform.SetPositionAndRotation(new Vector3(at.x, 0, at.y), Quaternion.Euler(0, v0.heading * Mathf.Rad2Deg + 180, 0));
                lineup.Add(g);
            }
            // moving traffic and walkers hidden (their positions depend on frame timing)
            var hidden = new List<Renderer>();
            foreach (var c in Traffic.Cars) if (c.g != null) foreach (var r in c.g.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; hidden.Add(r); }
            foreach (var p in Person.All)
            {
                if (p == null || p.transform.IsChildOf(game.bus.transform) || lineup.Contains(p.gameObject)) continue;
                foreach (var r in p.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; hidden.Add(r); }
            }
            yield return FlowerCheck();
            SetPost<FilmGrain>(false); game.SetMotionBlur(false);
            foreach (var v in views)
            {
                if (v.rain) continue;   // particles are random
                yield return GoView(game, v);
                Game.TestFreeze = true; if (hud) hud.enabled = false;   // frozen world (timeScale 0), no HUD
                yield return RealWait(1.5f);
                yield return Capture("perf_" + v.name + "_a");
                yield return RealWait(.5f);
                yield return Capture("perf_" + v.name + "_b");
                // candidate changes, same frozen frame: perf_<view>__<candidate>.png (compare with _a; _a vs _b = noise)
                if (!HasArg("-sdPerfNoCandidates"))
                    foreach (var c in ShotCandidates(v))
                    {
                        c.on(); yield return RealWait(1f);
                        yield return Capture("perf_" + v.name + "__" + c.name);
                        c.off(); yield return RealWait(.3f);
                    }
                if (v.mode == CameraRig.Interior && game.mirrors != null)
                {   // the three mirror textures, with and without SSAO
                    for (int i = 0; i < 3; i++)
                    {
                        SaveRT(game.mirrors.TestRender(i), $"perf_mirror{i}_a"); yield return null;
                        SaveRT(game.mirrors.TestRender(i), $"perf_mirror{i}_b"); yield return null;
                        Mirrors.NoSsao = true; SaveRT(game.mirrors.TestRender(i), $"perf_mirror{i}__nossao"); Mirrors.NoSsao = false; yield return null;
                    }
                }
                if (v.name == "street2" && hud != null)
                {   // the minimap texture (its own render), with and without SSAO
                    Game.TestFreeze = false; hud.enabled = true; yield return RealWait(.5f); Game.TestFreeze = true; yield return RealWait(.5f);
                    SaveRT(hud.MapTexture(false), "perf_minimap_a"); yield return RealWait(.3f);
                    SaveRT(hud.MapTexture(false), "perf_minimap_b");
                    Hud.MapSsao = true; yield return RealWait(.5f);
                    SaveRT(hud.MapTexture(false), "perf_minimap__ssao_as_before");
                    Hud.MapSsao = false; yield return RealWait(.3f);
                }
                Game.TestFreeze = false; if (hud) hud.enabled = true;
            }
            foreach (var r in hidden) if (r) r.enabled = true;
            foreach (var g in lineup) Destroy(g);
            SetPost<FilmGrain>(true); game.SetMotionBlur(true);
            yield return null;
        }

        // SSAO settings (ScreenSpaceAmbientOcclusionSettings): Source 0 Depth / 1 DepthNormals, BlurQuality 0 High / 1 Medium / 2 Low,
        // AOMethod 0 BlueNoise / 1 InterleavedGradient, Samples 0 High / 1 Medium / 2 Low
        static readonly (string, string, int)[] SsaoVariants = { ("depth source", "Source", 0), ("blur medium", "BlurQuality", 1), ("blur low", "BlurQuality", 2), ("IGN", "AOMethod", 1), ("samples low", "Samples", 2) };

        /// <summary>
        /// FacadeLife geraniums with the old 117-vertex spheres vs the coarser Sphere10 / Sphere8, three pots each,
        /// built the FacadeLife way 300 m up and seen from 3, 6 and 12 m by a plain camera (no TAA, no post):
        /// perf_fl&lt;d&gt;_a / _b (new, twice) and perf_fl&lt;d&gt;__old_spheres.
        /// </summary>
        IEnumerator FlowerCheck()
        {
            var pot = MatLib.Flat(MatLib.Hex(0xb5643c), .2f); var leaf = MatLib.Flat(MatLib.Hex(0x3f7a35), .15f);
            var bloomA = MatLib.Flat(MatLib.Hex(0xd2232a), .2f); var bloomB = MatLib.Flat(MatLib.Hex(0xe86a9a), .2f);
            var roots = new GameObject[2];
            for (int v = 0; v < 2; v++)
            {
                var batch = new MeshBatch();
                Mesh lm = v == 0 ? Person.Sphere10 : Person.LowSphere, fm = v == 0 ? Person.Sphere8 : Person.LowSphere;
                for (int k = 0; k < 3; k++)
                {
                    var p = new Vector3(4000 + (k - 1) * .5f, 300, 4000);
                    batch.Box(p, Quaternion.identity, new Vector3(.34f, .2f, .2f), pot, false, true);
                    batch.Add(lm, p + Vector3.up * .17f, Quaternion.identity, new Vector3(.36f, .2f, .22f), leaf, false, true);
                    for (int f = 0; f < 3; f++) batch.Add(fm, p + Vector3.up * (.26f + f * .02f) + Vector3.right * ((f - 1) * .1f), Quaternion.identity, Vector3.one * .085f, k == 1 ? bloomB : bloomA, false, true);
                }
                roots[v] = new GameObject("FlowerCheck" + v);
                batch.Flush(roots[v].transform, "Flowers");
                roots[v].SetActive(false);
            }
            var go = new GameObject("FlowerCam"); var cam = go.AddComponent<Camera>();
            cam.enabled = false; cam.cameraType = CameraType.Reflection; cam.fieldOfView = 60; cam.nearClipPlane = .1f; cam.farClipPlane = 100;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.75f, .78f, .82f);
            var data = cam.GetUniversalAdditionalCameraData(); data.renderPostProcessing = false; data.antialiasing = AntialiasingMode.None;
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 }; rt.Create(); cam.targetTexture = rt;
            var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            foreach (float d in new[] { 3f, 6f, 12f })
                foreach (var (v, suffix) in new[] { (0, "_a"), (0, "_b"), (1, "__old_spheres") })
                {
                    roots[0].SetActive(v == 0); roots[1].SetActive(v == 1);
                    yield return null;
                    go.transform.SetPositionAndRotation(new Vector3(4000, 300.3f + d * .25f, 4000 + d), Quaternion.LookRotation(new Vector3(0, -d * .25f, -d)));
                    bool fog = RenderSettings.fog; RenderSettings.fog = false;
                    RenderPipeline.SubmitRenderRequest(cam, req);
                    RenderSettings.fog = fog;
                    var prev = RenderTexture.active; RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = prev;
                    File.WriteAllBytes(Path.Combine(dir, $"perf_fl{d:F0}{suffix}.png"), tex.EncodeToPNG());
                }
            cam.targetTexture = null; Destroy(rt); Destroy(tex); Destroy(go); Destroy(roots[0]); Destroy(roots[1]);
            Log("perf flower check written");
        }

        /// <summary>Settings whose look is in question, captured next to the base shot of every view.</summary>
        List<Toggle> ShotCandidates(PerfView v)
        {
            var l = new List<Toggle>();
            void Add(string n, System.Action on, System.Action off) => l.Add(new Toggle { name = n, on = on, off = off });
            if (HasArg("-sdPerfGrd"))   // the whole 0.7.0 setup (GPU Resident Drawer on, every runtime optimisation off)
                Add("before_0_7_0", () => { Legacy(true); purp.gpuResidentDrawerMode = GPUResidentDrawerMode.InstancedDrawing; },
                                    () => { Legacy(false); purp.gpuResidentDrawerMode = GPUResidentDrawerMode.Disabled; });
            Add("farcull_off", () => FarCull.Enabled = false, () => FarCull.Enabled = true);
            Add("detail140", () => QualityMenu.TestDetailCull = 140, () => QualityMenu.TestDetailCull = 0);
            Add("far310", () => pcam.farClipPlane = 310, () => pcam.farClipPlane = 600);
            float lodT = QualitySettings.meshLodThreshold;
            Add("meshlod_off", () => QualitySettings.meshLodThreshold = 0, () => QualitySettings.meshLodThreshold = lodT);
            Add("ssao_half", () => QualityMenu.TestSsaoDownsample(true), () => QualityMenu.TestSsaoDownsample(false));
            Add("ssao_off", () => QualityMenu.TestSsao(false), () => QualityMenu.TestSsao(true));
            foreach (var (label, field, value) in SsaoVariants)
            {
                int old = 0;
                Add("ssao_" + label.Replace(' ', '_'), () => { old = QualityMenu.TestSsaoGet(field); QualityMenu.TestSsaoSet(field, value); if (field == "Source") QualityMenu.TestSsaoSet("NormalSamples", 2); },
                                                       () => { QualityMenu.TestSsaoSet(field, old); if (field == "Source") QualityMenu.TestSsaoSet("NormalSamples", 1); });
            }
            if (!v.night)
            {
                var sunData = psun.GetUniversalAdditionalLightData();
                Add("soft_medium", () => sunData.softShadowQuality = SoftShadowQuality.Medium, () => sunData.softShadowQuality = SoftShadowQuality.UsePipelineSettings);
            }
            return l;
        }

        IEnumerator Capture(string name)
        {
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
            Log($"perf shot {name} cam={pcam.transform.position:F2}");
        }
    }
}
