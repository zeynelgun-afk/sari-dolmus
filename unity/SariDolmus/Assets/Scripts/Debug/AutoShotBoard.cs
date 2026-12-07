using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// -sdBoardShots (real map, then quit): watch the boarding at a stop frame by frame. Three cases: a group waiting
    /// at a stop, a passenger hailing on the kerb, and a stop where riders get off and others get on (Mission.Both).
    /// The van is driven in by scripted keys from 32 m back (approach → stop → door → queue → boarding → door shut),
    /// a fixed camera on the sidewalk looks at the people, fixed Yüksek (people as the People.fbx models), overcast
    /// day. Every second frame is saved as board_&lt;case&gt;_&lt;nnn&gt;.jpg (the game's dt is capped at 50 ms, so with the
    /// capture cost that is ~10 frames per game second) and logged: phase, door, speed, per person role / drawn pose /
    /// primitive arm pitch, and the closest two people (`gap`, pairs with one of the stop's people) with the number of pairs closer than 0.45 m.
    /// -sdBoardOnly stop|hail|both runs one case; -sdBoardChase uses the chase camera instead.
    /// </summary>
    public partial class AutoShot
    {
        IEnumerator BoardShots(Game game)
        {
            var m = game.mission;
            if (!game.Started) game.StartGame();
            QualityMenu.SetMode(1); yield return Wait(.5f);
            game.atmosphere.SetTime(Atmosphere.TimeOfDay.Day, true); game.atmosphere.SetWeather(Atmosphere.Weather.Overcast, true);
            game.SetMotionBlur(false);
            game.PedestrianHitEnabled = false;
            string only = Arg("-sdBoardOnly");
            Pedestrians.SidestepOff = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sdNoSidestep") >= 0;
            int fails = 0;
            if (only == null || only == "stop") { m.TestNewPickup(false); yield return BoardRun(game, "stop", r => fails += r); }
            if (only == null || only == "hail") { m.TestNewPickup(true); yield return BoardRun(game, "hail", r => fails += r); }
            if (only == null || only == "both")
            {
                if (m.Aboard == 0) { m.TestNewPickup(false); yield return BoardRun(game, "fill", r => { }, false); }
                for (int k = 0; k < 8 && (m.Pickup || m.Aboard == 0); k++)
                {   // serve stops (no camera) until the target is a drop
                    var s0 = m.Target; game.bus.Teleport(s0.px, s0.pz, Mathf.Atan2(s0.fz, -s0.fx));
                    float tt = Time.realtimeSinceStartup;
                    while (m.Target == s0 && Time.realtimeSinceStartup - tt < 30f) yield return null;
                }
                if (!m.Both) m.TestMakeBoth();
                yield return BoardRun(game, "both", r => fails += r);
            }
            Log($"board shots done (cases with overlapping people: {fails})");
        }

        static bool IsStopPerson(List<(Person p, string role)> people, Person q)
        {
            foreach (var (p, _) in people) if (p == q) return true;
            return false;
        }

        IEnumerator BoardRun(Game game, string tag, System.Action<int> result, bool shots = true)
        {
            var m = game.mission; var bus = game.bus; var rig = game.rig; var cam = rig.GetComponent<Camera>();
            var st = m.Target;
            var T = new Vector2(st.fz, -st.fx); var F = new Vector2(st.fx, st.fz);   // along the kerb (bus forward), kerb → road
            bus.Teleport(st.px - T.x * 32, st.pz - T.y * 32, Mathf.Atan2(T.x, T.y));
            bool chase = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sdBoardChase") >= 0;
            var sign = new Vector3(st.sx, 0, st.sz);
            bool fixedCam = shots && !chase;
            // above the kerb just ahead of the van's nose (the shelter's advert panel blocks the sidewalk side)
            var cp = sign + new Vector3(T.x, 0, T.y) * 5.2f + new Vector3(F.x, 0, F.y) * 2.2f + Vector3.up * 3.0f;
            var look = sign + new Vector3(F.x, 0, F.y) * .9f - new Vector3(T.x, 0, T.y) * .8f + Vector3.up * .9f;
            var camRot = Quaternion.LookRotation(look - cp);
            if (fixedCam) { rig.enabled = false; cam.transform.SetPositionAndRotation(cp, camRot); }
            else { rig.enabled = true; rig.mode = CameraRig.Chase; rig.SetOrbit(-.5f, .3f, 1f); }
            // two sidewalk walkers sent through the stop from both sides (they should step round the people)
            var w1 = shots ? game.pedestrians.TestWalkThrough(new Vector2(st.sx, st.sz), 9f, 1) : null;
            var w2 = shots ? game.pedestrians.TestWalkThrough(new Vector2(st.sx, st.sz), 13f, -1) : null;
            int turns0 = Pedestrians.SidestepTurns;
            Log($"board {tag}: walkers sent through the stop: {(w1 != null ? w1.Id.ToString() : "none")}, {(w2 != null ? w2.Id.ToString() : "none")}");
            RenderTexture rt = null; Texture2D tex = null;
            if (shots) { rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32); tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); cam.targetTexture = rt; }
            var people = new List<(Person p, string role)>();
            var near = new List<Person>();
            var sb = new System.Text.StringBuilder();
            bool approaching = true; float clock = 0, tEnd = -1, seqStart = -1; int frame = 0, shot = 0, overlapFrames = 0, walkerFrames = 0; float minGapAll = 9;
            int boarded0 = m.Aboard;
            float r0 = Time.realtimeSinceStartup;
            Log($"board {tag}: stop '{st.name}' pickup={m.Pickup} hailing={m.Hailing} both={m.Both} aboard={m.Aboard} camera={(chase ? "chase" : "sidewalk")}");
            while (Time.realtimeSinceStartup - r0 < 150f)
            {
                float along = Vector2.Dot(new Vector2(st.px - bus.X, st.pz - bus.Z), T);
                if (approaching)
                {   // drive in: v = sqrt(2·a·d), a ≈ 2 m/s², top 8 m/s
                    float want = Mathf.Min(8f, Mathf.Sqrt(2 * 2f * Mathf.Max(0, along - .4f)));
                    Inp.Auto.up = bus.V < want - .4f; Inp.Auto.down = bus.V > want + .4f || along < .3f;
                    if (along < 1.5f && Mathf.Abs(bus.V) < .3f) { approaching = false; Inp.Auto = default; }
                }
                if (seqStart < 0 && m.TestPhase.StartsWith("Open")) seqStart = clock;
                if (m.Target != st && tEnd < 0) tEnd = clock;
                if (tEnd >= 0 && clock - tEnd > 1.2f) break;
                yield return null;
                if (fixedCam) cam.transform.SetPositionAndRotation(cp, camRot);   // Game ticks the rig itself every frame
                clock += Mathf.Min(.05f, Time.deltaTime);
                frame++;
                // everyone around the stop (mission roles; others are walkers)
                m.TestPeople(people);
                near.Clear();
                foreach (var p in Person.All)
                {
                    if (p == null || !p.gameObject.activeInHierarchy || p.transform.IsChildOf(bus.transform)) continue;
                    var q = p.transform.position;
                    if (new Vector2(q.x - st.sx, q.z - st.sz).sqrMagnitude < 18f * 18f) near.Add(p);
                }
                // pairs with at least one of the stop's people (two sidewalk walkers meeting each other are counted apart)
                float gap = 9; int close = 0, closeWW = 0;
                for (int i = 0; i < near.Count; i++)
                    for (int j = i + 1; j < near.Count; j++)
                    {
                        var a = near[i].transform.position; var b = near[j].transform.position;
                        float d = new Vector2(a.x - b.x, a.z - b.z).magnitude;
                        bool stopPair = IsStopPerson(people, near[i]) || IsStopPerson(people, near[j]);
                        if (!stopPair) { if (d < .45f) closeWW++; continue; }
                        gap = Mathf.Min(gap, d); if (d < .45f) close++;
                    }
                if (close > 0) overlapFrames++;
                if (closeWW > 0) walkerFrames++;
                minGapAll = Mathf.Min(minGapAll, gap);
                if (frame % 2 != 0) continue;
                sb.Clear();
                sb.Append($"board {tag} #{shot:000} t={clock:F2} {m.TestPhase} door={m.DoorT:F2} v={bus.V:F1} d={along:F1} gap={gap:F2} close={close} |");
                foreach (var (p, role) in people)
                {
                    var q = p.transform.position;
                    sb.Append($" {p.Id}:{role}:{p.TestPose}:aR{p.TestArmR:F0}:aL{p.TestArmL:F0}@{Vector2.Dot(new Vector2(q.x - st.sx, q.z - st.sz), T):F2},{Vector2.Dot(new Vector2(q.x - st.sx, q.z - st.sz), F):F2}");
                }
                foreach (var p in near)
                {
                    bool known = false; foreach (var (pp, _) in people) if (pp == p) { known = true; break; }
                    if (!known) { var q = p.transform.position; sb.Append($" {p.Id}:ped:{p.TestPose}@{Vector2.Dot(new Vector2(q.x - st.sx, q.z - st.sz), T):F2},{Vector2.Dot(new Vector2(q.x - st.sx, q.z - st.sz), F):F2}"); }
                }
                Log(sb.ToString());
                if (shots)
                {
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
                    RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(dir, $"board_{tag}_{shot:000}.jpg"), tex.EncodeToJPG(88));
                }
                shot++;
            }
            Inp.Auto = default;
            if (shots) { cam.targetTexture = null; Destroy(rt); Destroy(tex); }
            rig.enabled = true;
            float seqLen = tEnd >= 0 && seqStart >= 0 ? tEnd - seqStart : -1;
            Log($"board {tag} walkers: turned round in front of the stop's people {Pedestrians.SidestepTurns - turns0} times");
            Log($"board {tag} summary: frames={shot} sequence (door open → next target)={seqLen:F1} s boarded={m.Aboard - boarded0:+0;-0;0} min gap={minGapAll:F2} m frames with people < 0.45 m apart={overlapFrames}/{frame} (pairs with a stop person; two sidewalk walkers: {walkerFrames}) {(tEnd < 0 ? "TIMEOUT" : "")}");
            result(overlapFrames > 0 ? 1 : 0);
        }
    }
}
