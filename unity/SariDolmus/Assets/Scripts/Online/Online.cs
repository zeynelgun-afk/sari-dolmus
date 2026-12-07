using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace SariDolmus
{
    /// <summary>
    /// Online play without a game server of our own: every game joins one Supabase Realtime channel (Phoenix
    /// protocol over a WebSocket, project "sari-dolmus-online", Frankfurt) and broadcasts its dolmuş 8 times a
    /// second: id, driver name, x/z/heading/speed and paint. The others appear as full dolmuş models with a name tag
    /// and spinning wheels, interpolated 150 ms behind (extrapolated on gaps), with a kinematic collider so you
    /// cannot drive through them. Players who stay silent for 6 s (or say "bye") disappear.
    /// Free-tier budget: ~100 messages/s per project, i.e. about 10 drivers at 8 Hz.
    /// The publishable key is meant to ship in clients; the channel carries only positions and names.
    /// Off in AutoShot runs unless -sdOnline is given (tools/online-bot.ps1 plays the other side in tests).
    /// </summary>
    public class Online : MonoBehaviour
    {
        const string Ref = "hdnqxfjvjekwehtnhdjg";
        const string Key = "sb_publishable_bV9cE4i-4JG_Dvx1Xw6p-Q_eHpqS4B0";
        // one channel per map: drivers in Huzurevleri must not appear in the made-up city (positions are map-local).
        // The grid city keeps the old name so it still meets players on 0.2–0.3.
        // one channel per map; the whole-neighbourhood map (0.7.3) has new coordinates (another origin), so it must not
        // meet 0.7.2 players on the old Huzurevleri channel
        readonly string Topic = !Game.Osm ? "realtime:sari-dolmus-v1" : Game.OsmBig ? "realtime:sari-dolmus-huzurevleri-tam-v1" : "realtime:sari-dolmus-huzurevleri-v1";
        const float SendHz = 8f, Delay = .15f, Timeout = 6f;

        public static Online Instance;
        public string Status = "Kapalı";
        public readonly string MyId = Guid.NewGuid().ToString("N").Substring(0, 10);
        public int PeerCount => peers.Count;
        public bool Connected => joined && ws != null;
        /// <summary>Cached "Online: 3 şoför (Ali, Ayşe…)" line for the HUD (rebuilt only when the list changes).</summary>
        public string HudLine = "";

        class Snap { public float t, x, z, h, v; }
        class Peer
        {
            public string id, name; public int paint = -1;
            public GameObject go; public BusModel model; public TextMesh tag;
            public Snap a = new Snap(), b = new Snap(); public int count; public float lastSeen;
            public VoicePlayback voice;
            public float lastH, lean;   // scooter: lean from the turn rate (the message carries no attitude)
            public Renderer[][] lamps; public int lit = -1;   // indicators (TurnSignals.BuildLamps), lit bits from "i"
        }

        // "pos": id, n(ame), x, z, h(eading), v(speed), p(aint) · "v" (voice): id, s(eq), d(ata, base64 μ-law)
        [Serializable] class Pos { public string id; public string n; public float x, z, h, v; public int p; public int s; public string d; public int k; public int i; }   // k: vehicle (0 J10, 1 e-JEST, 2 kurye scooter since 0.8; old clients omit it, and draw unknown ids as a J10)
        [Serializable] class Inner { public string type; public string @event; public string status; public Pos payload; }
        [Serializable] class Env { public string topic; public string @event; public Inner payload; }

        Game game;
        ClientWebSocket ws;
        CancellationTokenSource cts;
        bool joined;
        int refN = 1;
        float sendTimer, hbTimer, retryTimer;
        readonly Dictionary<string, Peer> peers = new Dictionary<string, Peer>();
        readonly List<string> drop = new List<string>();
        // Send side, shared with the send loop on a thread-pool thread (guarded by outLock):
        readonly object outLock = new object();
        readonly Queue<string> outbox = new Queue<string>();     // join / heartbeat / voice: never dropped, in order
        string pendingPos;                                       // latest position: replaced, not queued (sent after the outbox)
        bool sending; int sendGen;                               // one SendAsync at a time; gen invalidates a loop of an old socket
        readonly StringBuilder sb = new StringBuilder(256);

        public static void Create(Game g)
        {
            Instance = g.gameObject.AddComponent<Online>();
            Instance.game = g;
        }

        void Start() { if (GameSettings.Online) Connect(); }

        /// <summary>Settings toggle.</summary>
        public void SetEnabled(bool on)
        {
            GameSettings.Online = on;
            if (on) { if (ws == null) Connect(); }
            else Disconnect();
        }

        // ---------- connection ----------
        async void Connect()
        {
            Disconnect();
            cts = new CancellationTokenSource();
            ws = new ClientWebSocket();
            Status = "Bağlanıyor..."; RebuildHud();
            var token = cts.Token;
            try
            {
                await ws.ConnectAsync(new Uri("wss://" + Ref + ".supabase.co/realtime/v1/websocket?apikey=" + Key + "&vsn=1.0.0"), token);
                Enqueue("{\"topic\":\"" + Topic + "\",\"event\":\"phx_join\",\"payload\":{\"config\":{\"broadcast\":{\"self\":false,\"ack\":false},\"presence\":{\"key\":\"\"},\"private\":false}},\"ref\":\"1\",\"join_ref\":\"1\"}");
                Kick();
                await Receive(ws, token);
            }
            catch (Exception e) { if (!token.IsCancellationRequested) Debug.Log("[Online] " + e.Message); }
            if (!token.IsCancellationRequested) { Status = "Bağlantı yok, tekrar denenecek"; joined = false; retryTimer = 5f; ws = null; RebuildHud(); }
        }

        void Disconnect()
        {
            joined = false;
            if (ws != null && ws.State == WebSocketState.Open) { try { SendNow(Bye()); } catch { } }
            if (cts != null) cts.Cancel();
            var old = ws; ws = null; cts = null;
            if (old != null) { try { old.Abort(); old.Dispose(); } catch { } }
            foreach (var p in peers.Values) if (p.go) Destroy(p.go);
            peers.Clear();
            lock (outLock) { outbox.Clear(); pendingPos = null; sending = false; sendGen++; }
            Status = "Kapalı"; RebuildHud();
        }

        void OnDestroy() => Disconnect();
        void OnApplicationQuit() => Disconnect();

        async Task Receive(ClientWebSocket socket, CancellationToken token)
        {
            // small buffer: Mono's WebSocket allocated per receive in proportion to it (16 KB → ~0.9 MB/s of garbage);
            // messages are 0.4–1.2 KB, longer ones arrive in parts (EndOfMessage)
            var buf = new byte[2048];
            var msg = new StringBuilder(2048);
            while (socket.State == WebSocketState.Open && !token.IsCancellationRequested)
            {
                var seg = new ArraySegment<byte>(buf);
                var r = await socket.ReceiveAsync(seg, token);   // continues on Unity's main thread
                RxCalls++;
                if (r.MessageType == WebSocketMessageType.Close) break;
                msg.Append(Encoding.UTF8.GetString(buf, 0, r.Count));
                if (!r.EndOfMessage) continue;
                Handle(msg.ToString());
                msg.Length = 0;
            }
        }

        /// <summary>Tests: messages / bytes received and receive calls since start.</summary>
        public int RxMessages, RxCalls; public long RxBytes;

        void Handle(string json)
        {
            RxMessages++; RxBytes += json.Length;
            Env env;
            try { env = JsonUtility.FromJson<Env>(json); } catch { return; }
            if (env == null || env.payload == null) return;
            if (env.@event == "phx_reply" && env.topic == Topic)
            {
                bool ok = env.payload.status == "ok";
                joined = ok; Status = ok ? "Bağlı" : "Kanala katılamadı";
                RebuildHud();
                return;
            }
            if (env.@event != "broadcast" || env.payload.payload == null) return;
            var pos = env.payload.payload;
            if (string.IsNullOrEmpty(pos.id) || pos.id == MyId) return;
            if (env.payload.@event == "bye") { RemovePeer(pos.id); return; }
            if (env.payload.@event == "v")
            {
                if (!GameSettings.Voice || string.IsNullOrEmpty(pos.d) || !peers.TryGetValue(pos.id, out var talker)) return;
                if (talker.voice == null) talker.voice = VoicePlayback.Create(talker.go.transform);
                try { talker.voice.Push(Convert.FromBase64String(pos.d)); } catch (FormatException) { return; }
                if (VoiceChat.Instance != null) VoiceChat.Instance.ReceivedChunks++;
                return;
            }
            if (env.payload.@event != "pos") return;
            if (peers.TryGetValue(pos.id, out var old) && old.model.Spec.Id != VehicleSpec.ById(pos.k).Id) { Destroy(old.go); peers.Remove(pos.id); }   // switched vehicle
            if (!peers.TryGetValue(pos.id, out var peer)) { peer = Spawn(pos); peers[pos.id] = peer; RebuildHud(); }
            if (peer.name != pos.n) { peer.name = string.IsNullOrEmpty(pos.n) ? "Şoför" : pos.n; peer.tag.text = peer.name; RebuildHud(); }
            if (peer.paint != pos.p && pos.p >= 0 && pos.p < Shop.Looks[Shop.Paint].opts.Length) { peer.paint = pos.p; peer.model.SetPaint(pos.p == 0 ? peer.model.Spec.FactoryPaint : Shop.Looks[Shop.Paint].opts[pos.p].color); }
            if (peer.lamps != null && peer.lit != pos.i)
            {   // the other driver's indicators flash as they flash there (state sent 8×/s; one flash ≈ 0.36 s)
                peer.lit = pos.i;
                for (int side = 0; side < 2; side++) foreach (var r in peer.lamps[side]) if (r != null) r.enabled = (pos.i & (1 << side)) != 0;
            }
            // keep the last two snapshots
            var s = peer.a; peer.a = peer.b; peer.b = s;
            s.t = Time.time; s.x = pos.x; s.z = pos.z; s.h = pos.h; s.v = pos.v;
            peer.count++; peer.lastSeen = Time.time;
        }

        // ---------- sending ----------
        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (ws == null)
            {
                if (GameSettings.Online && retryTimer > 0 && (retryTimer -= dt) <= 0) Connect();
                return;
            }
            if (!joined) return;
            hbTimer += dt;
            if (hbTimer > 25f) { hbTimer = 0; Enqueue("{\"topic\":\"phoenix\",\"event\":\"heartbeat\",\"payload\":{},\"ref\":\"" + (++refN) + "\"}"); }
            // positions: a steady 8 Hz tick (the remainder is kept, not reset to 0 as before), independent of the voice
            // traffic; an unsent position is replaced by the newer one, so at most 8 per second go out
            sendTimer += dt;
            const float period = 1f / SendHz;
            if (game.Started && sendTimer >= period)
            {
                sendTimer = Mathf.Min(sendTimer - period, period);
                var msg = PosMessage();
                lock (outLock) pendingPos = msg;
            }
            Kick();
            UpdatePeers();
        }

        void Enqueue(string msg) { lock (outLock) outbox.Enqueue(msg); }

        /// <summary>
        /// Starts the send loop if there is something to send and no loop is running (main thread; no allocation when idle).
        /// ClientWebSocket allows one send at a time, so a single loop sends everything in order.
        /// </summary>
        void Kick()
        {
            var socket = ws;
            if (socket == null || cts == null || socket.State != WebSocketState.Open) return;
            int gen;
            lock (outLock)
            {
                if (sending || (outbox.Count == 0 && pendingPos == null)) return;
                sending = true; gen = sendGen;
            }
            SendLoop(socket, cts.Token, gen);
        }

        /// <summary>
        /// Sends queued messages, then the latest position. Continues on a thread-pool thread (ConfigureAwait(false)):
        /// awaiting on Unity's SynchronizationContext resumed only in the next frame's Update tick, so every message
        /// cost at least one frame (plus the frame in which Update still saw it busy), and positions were only queued
        /// on a frame with an empty queue and no send in flight. With 10 voice chunks/s at a low frame rate that leaves
        /// few such frames: the likely cause of own positions arriving at ~2/s instead of 8 and of voice arriving in
        /// bursts (measured 2026-12-06; the frame rate during that run is not known).
        /// </summary>
        async void SendLoop(ClientWebSocket socket, CancellationToken token, int gen)
        {
            try
            {
                while (true)
                {
                    string next;
                    lock (outLock)
                    {
                        if (gen != sendGen) return;   // Disconnect: a new loop may own the new socket
                        if (socket.State != WebSocketState.Open || (outbox.Count == 0 && pendingPos == null)) { sending = false; return; }
                        if (outbox.Count > 0) next = outbox.Dequeue();
                        else { next = pendingPos; pendingPos = null; }
                    }
                    var bytes = Encoding.UTF8.GetBytes(next);
                    await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, token).ConfigureAwait(false);
                }
            }
            catch (Exception e)
            {
                if (!token.IsCancellationRequested) Debug.Log("[Online] send: " + e.Message);
                lock (outLock) if (gen == sendGen) sending = false;
            }
        }

        void SendNow(string s)
        {
            var bytes = Encoding.UTF8.GetBytes(s);
            ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None).Wait(500);
        }

        string PosMessage()
        {
            var b = game.bus; var inv = CultureInfo.InvariantCulture;
            sb.Length = 0;
            sb.Append("{\"topic\":\"").Append(Topic).Append("\",\"event\":\"broadcast\",\"payload\":{\"type\":\"broadcast\",\"event\":\"pos\",\"payload\":{\"id\":\"")
              .Append(MyId).Append("\",\"n\":\"");
            Escape(sb, GameSettings.PlayerName);
            sb.Append("\",\"x\":").Append(b.X.ToString("F2", inv)).Append(",\"z\":").Append(b.Z.ToString("F2", inv))
              .Append(",\"h\":").Append(b.H.ToString("F3", inv)).Append(",\"v\":").Append(b.V.ToString("F2", inv))
              .Append(",\"p\":").Append(game.shop != null ? game.shop.Picked(Shop.Paint) : 0)
              .Append(",\"k\":").Append(b.Spec.Id)
              .Append(",\"i\":").Append(game.signals != null ? game.signals.NetState : 0)   // indicators lit now (bit 0 left, 1 right); old clients ignore it
              .Append("}},\"ref\":\"").Append(++refN).Append("\",\"join_ref\":\"1\"}");
            return sb.ToString();
        }

        /// <summary>VoiceChat: one 100 ms μ-law chunk. Queued like the reliable messages (never dropped while sending).</summary>
        public void SendVoice(string base64, int seqN)
        {
            if (!Connected) return;
            Enqueue("{\"topic\":\"" + Topic + "\",\"event\":\"broadcast\",\"payload\":{\"type\":\"broadcast\",\"event\":\"v\",\"payload\":{\"id\":\"" + MyId
                    + "\",\"s\":" + seqN + ",\"d\":\"" + base64 + "\"}},\"ref\":\"" + (++refN) + "\",\"join_ref\":\"1\"}");
            Kick();   // don't wait for the next Online.Update
        }

        /// <summary>VoiceChat ducking: a remote driver's voice arrived within the last <paramref name="window"/> seconds (unscaled).</summary>
        public bool VoiceActive(float window)
        {
            float now = Time.unscaledTime;
            foreach (var p in peers.Values)
                if (p.voice != null && now - p.voice.LastVoice < window) return true;
            return false;
        }

        /// <summary>"Konuşan: Ali" while a remote driver's voice arrived in the last 0.6 s, else empty.</summary>
        public string TalkerLine()
        {
            Peer best = null;
            float now = Time.unscaledTime;
            foreach (var p in peers.Values)
                if (p.voice != null && now - p.voice.LastVoice < .6f && (best == null || p.voice.LastVoice > best.voice.LastVoice)) best = p;
            if (best == null) return "";
            if (best != lastTalker) { lastTalker = best; lastTalkerLine = "Konuşan: " + best.name; }
            return lastTalkerLine;
        }
        Peer lastTalker; string lastTalkerLine = "";

        string Bye() => "{\"topic\":\"" + Topic + "\",\"event\":\"broadcast\",\"payload\":{\"type\":\"broadcast\",\"event\":\"bye\",\"payload\":{\"id\":\"" + MyId + "\"}},\"ref\":\"" + (++refN) + "\",\"join_ref\":\"1\"}";

        static void Escape(StringBuilder sb, string s)
        {
            foreach (char c in s ?? "")
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < ' ') sb.Append(' ');
                else sb.Append(c);
            }
        }

        // ---------- remote dolmuşes ----------
        Peer Spawn(Pos pos)
        {
            var p = new Peer { id = pos.id, name = string.IsNullOrEmpty(pos.n) ? "Şoför" : pos.n };
            p.go = new GameObject("Online_" + pos.id);
            p.go.transform.SetParent(transform, false);
            var spec = VehicleSpec.ById(pos.k);   // the other driver's vehicle (J10, e-JEST or the kurye scooter)
            p.model = BusModel.Create(p.go.transform, spec);
            if (p.model.body != null) p.lamps = TurnSignals.BuildLamps(p.model.body, spec);
            var col = p.go.AddComponent<BoxCollider>();
            col.center = spec.ColCenter; col.size = spec.ColSize;
            var rb = p.go.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.None;
            var tagT = new GameObject("NameTag").transform;
            tagT.SetParent(p.go.transform, false);
            tagT.localPosition = new Vector3(0, spec.TagY, 0);
            p.tag = StreetFurniture.Label(tagT, p.name, Vector3.zero, .09f, MatLib.Hex(0xffd23a));
            p.tag.fontStyle = FontStyle.Bold;
            p.go.transform.position = new Vector3(pos.x, .02f, pos.z);
            return p;
        }

        void RemovePeer(string id)
        {
            if (!peers.TryGetValue(id, out var p)) return;
            if (p.go) Destroy(p.go);
            peers.Remove(id);
            RebuildHud();
        }

        void UpdatePeers()
        {
            float now = Time.time, renderT = now - Delay;
            var cam = game.rig != null ? game.rig.transform : null;
            drop.Clear();
            foreach (var kv in peers)
            {
                var p = kv.Value;
                if (now - p.lastSeen > Timeout) { drop.Add(kv.Key); continue; }
                Snap a = p.a, b = p.b;
                float x, z, h, v;
                if (p.count < 2 || b.t <= a.t) { x = b.x; z = b.z; h = b.h; v = b.v; }
                else
                {
                    float u = Mathf.Clamp((renderT - a.t) / (b.t - a.t), 0, 1.6f);   // >1: short extrapolation over gaps
                    x = Mathf.LerpUnclamped(a.x, b.x, u); z = Mathf.LerpUnclamped(a.z, b.z, u);
                    h = a.h + Mathf.DeltaAngle(a.h * Mathf.Rad2Deg, b.h * Mathf.Rad2Deg) * Mathf.Deg2Rad * u; v = b.v;
                }
                var t = p.go.transform;
                t.SetPositionAndRotation(new Vector3(x, .02f, z), Quaternion.Euler(0, h * Mathf.Rad2Deg, 0));
                if (p.model.Spec.Bike && Time.deltaTime > 0)
                {   // a remote scooter leans into its turns like ours (tan lean = v · yaw rate / g)
                    float yaw = Mathf.DeltaAngle(p.lastH * Mathf.Rad2Deg, h * Mathf.Rad2Deg) * Mathf.Deg2Rad / Time.deltaTime;
                    float target = Mathf.Clamp(Mathf.Atan(v * yaw / 9.81f) * Mathf.Clamp01(Mathf.Abs(v) / 2.5f), -.7f, .7f);
                    p.lean = Mathf.Lerp(p.lean, target, 1f - Mathf.Exp(-Time.deltaTime * 5f));
                    p.model.transform.localRotation = Quaternion.Euler(0, 0, -p.lean * Mathf.Rad2Deg);
                }
                p.lastH = h;
                float spin = v / (p.model.Spec.Bike ? p.model.Spec.WheelR : BusModel.WheelRadius) * Time.deltaTime * Mathf.Rad2Deg;
                foreach (var w in p.model.wheels) w.spin.Rotate(Vector3.right, spin, Space.Self);
                if (cam != null) p.tag.transform.rotation = Quaternion.LookRotation(p.tag.transform.position - cam.position);   // face the camera
            }
            foreach (var id in drop) RemovePeer(id);
        }

        void RebuildHud()
        {
            if (!joined) { HudLine = GameSettings.Online ? "Online: " + Status : ""; return; }
            var s = new StringBuilder("Online: ");
            if (peers.Count == 0) s.Append("başka şoför yok");
            else
            {
                s.Append(peers.Count).Append(" şoför (");
                int i = 0;
                foreach (var p in peers.Values) { if (i++ > 0) s.Append(", "); if (i > 4) { s.Append("..."); break; } s.Append(p.name); }
                s.Append(')');
            }
            HudLine = s.ToString();
        }
    }
}
