// Clawde - arena integration: network client, perception, biology, combat and rival behaviour.
// Everything Clawde knows about another spider arrives through the ArenaHub, which only forwards what
// Clawde's own senses could pick up (sight with occlusion, web vibration, touch). See ..\Arena\PROTOCOL.md.
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using SpiderShared;

namespace DeskSpider
{
    // ------------------------------------------------------------------ transport
    class NetClient
    {
        public volatile bool Connected;
        public string HubPath;
        public ConcurrentQueue<Dictionary<string, object>> Inbox = new ConcurrentQueue<Dictionary<string, object>>();
        TcpClient tcp; StreamWriter w; readonly object wl = new object(); volatile bool stop;

        public void Start() { var th = new Thread(Run); th.IsBackground = true; th.Start(); }
        public void Stop() { stop = true; try { if (tcp != null) tcp.Close(); } catch { } }

        void Run()
        {
            int fails = 0;
            while (!stop)
            {
                try
                {
                    var t = new TcpClient();
                    var ar = t.BeginConnect("127.0.0.1", Rules.Port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(800)) { try { t.Close(); } catch { } throw new Exception("timeout"); }
                    t.EndConnect(ar); t.NoDelay = true;
                    tcp = t;
                    lock (wl) w = new StreamWriter(t.GetStream(), new UTF8Encoding(false));
                    Connected = true; fails = 0;
                    Inbox.Enqueue(new Dictionary<string, object> { { "type", "_connected" } });
                    var r = new StreamReader(t.GetStream(), Encoding.UTF8); string line;
                    while (!stop && (line = r.ReadLine()) != null) { var m = J.Parse(line); if (m != null) Inbox.Enqueue(m); }
                }
                catch { }
                if (Connected) { Connected = false; Inbox.Enqueue(new Dictionary<string, object> { { "type", "_disconnected" } }); }
                try { if (tcp != null) tcp.Close(); } catch { }
                tcp = null;
                fails++;
                if (fails == 1 || fails % 6 == 0) LaunchHub();
                Thread.Sleep(fails < 4 ? 700 : 3000);
            }
        }

        // quitting the main spider takes the hub down with it (its children close themselves when it goes)
        public void StopHub()
        {
            if (HubPath == null) return;
            foreach (var p in Process.GetProcessesByName("ArenaHub"))
            {
                try { if (string.Equals(Path.GetFullPath(p.MainModule.FileName), HubPath, StringComparison.OrdinalIgnoreCase)) p.Kill(); } catch { }
            }
        }

        void LaunchHub()
        {
            try
            {
                if (HubPath == null || !File.Exists(HubPath)) return;
                var psi = new ProcessStartInfo(HubPath); psi.UseShellExecute = false; psi.WorkingDirectory = Path.GetDirectoryName(HubPath);
                Process.Start(psi);
            }
            catch { }
        }

        public void Send(object msg)
        {
            if (!Connected) return;
            string s = J.Str(msg);
            lock (wl) { try { w.Write(s); w.Write('\n'); w.Flush(); } catch { } }
        }
    }

    // ------------------------------------------------------------------ what Clawde knows about others
    class RivalMemory
    {
        public string Name;
        public int Encounters, Fights, Wins, Losses, TheyStarted, WeStarted, Peaceful;
        public int RaidsByThem, RaidsByUs, AmbushTries, AmbushWins, Displays, DisplaysWon, TheyFled, WeFled;
        public double DmgDealt, DmgTaken, StrikeDistSum; public int StrikeDistN;
        public double Grudge;          // grows when they hurt us or our webs, decays slowly
        public string LastMet;
    }

    class Rival
    {
        public int Id; public string Name = "?", Impl = "?";
        public V2 Pos, Vel, Fwd = new V2(1, 0), LastPos; public float SeenT = -999, Radius = 11, Scale = 1, Condition = 1;
        public string Sense, Mode = "?"; public bool Ko, Display;
        public int OnWebOwner = -1; public string OnWeb;
        public float Dist = 9999, Closing;
        // current encounter
        public bool InEnc; public float EncStart, EncDealt, EncTaken; public bool EncTheyStarted, EncWeStarted, EncAmbush, EncFled, EncTheyFled, EncDisplay;
        public float LastHitMeT = -999, LastWeHitT = -999, CalmUntil = -999, NoReachUntil = -999;
        public RivalMemory Mem;
        public bool Visible(float t) { return Sense != null && t - SeenT < 0.4f; }
    }

    class ForeignWeb
    {
        public int Owner; public string Id; public V2[] Nodes = new V2[0];
        public Dictionary<int, int[]> Springs = new Dictionary<int, int[]>();
        public int Hub = -1; public float SeenT; public V2 Center; public float Radius;
        public string Key { get { return Owner + ":" + Id; } }
    }

    class Creature { public int Id; public string Kind, State, Sense; public V2 Pos, Vel; public float SeenT; }

    class PFly { public string Kind = "fly"; public int Id; public V2 Pos; public string State, Sense, Web; public int Owner = -1, Spring = -1, Claimant = -1; public float St, T; public V2 Vel; }

    // ------------------------------------------------------------------ game side
    partial class Game
    {
        public NetClient Net;
        public ForeignWeb Trespassing;   // the rival web I'm currently walking on, if any
        public bool ProvokeTest, RaidTest, PilferTest;   // debug: raid_<name>.flag forces an immediate raid on any known foreign web   // debug: provoke.flag makes Clawde pick fights with anything it can see
        public bool Online; public int MyId = -1; public int TimeScale = 1;
        public string Name = "Clawde"; public int[] Rgb = { 217, 119, 87 };
        public float Health = 100, Stamina = 100, Energy = 80; public bool Ko;
        public Dictionary<int, Rival> Rivals = new Dictionary<int, Rival>();
        public Dictionary<string, ForeignWeb> Foreign = new Dictionary<string, ForeignWeb>();
        public Dictionary<int, PFly> SeenFlies = new Dictionary<int, PFly>();
        public Dictionary<int, PFly> PreyMemory = new Dictionary<int, PFly>();   // prey glimpsed in other spiders' webs
        public Dictionary<int, Creature> Creatures = new Dictionary<int, Creature>();
        public float LastStungT = -999; int lastWaspSeen = -1;
        public float Rain, Wind, Light = 1, Hour = 12, Dew, Temp = 0.6f; public string Season = "";
        public Dictionary<int, int> ClaimResults = new Dictionary<int, int>();   // fly -> 1 ok, 0 refused
        Dictionary<string, RivalMemory> memories = new Dictionary<string, RivalMemory>();
        HashSet<string> published = new HashSet<string>();
        Dictionary<string, int> pubHash = new Dictionary<string, int>();
        float stateT, webT, pubForceT, hudT; int nextWebNet = 1; bool wasKo;
        public static string BaseDir { get { return Plat.DataDir; } }

        public float Vigor
        {
            get
            {
                float v = 0.6f + 0.4f * Stamina / (float)Rules.MaxStamina;
                if (Energy < 15) v *= 0.8f;
                if (Health < 30) v *= 0.85f;
                v *= 1 - 0.07f * Sp.LostLegs;
                v *= 1 - 0.4f * SoftFactor;           // freshly moulted: soft and slow
                v *= 1 - 0.35f * Chill;               // cold-blooded: sluggish in the cold
                return Math.Max(0.4f, v);
            }
        }

        void NetStart()
        {
            Net = new NetClient();
            foreach (var p in new string[] { Path.Combine(BaseDir, "ArenaHub.exe"), Path.Combine(BaseDir, @"..\Arena\ArenaHub.exe"),
                                             Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ArenaHub.exe"), Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\Arena\ArenaHub.exe") })
                if (File.Exists(p)) { Net.HubPath = Path.GetFullPath(p); break; }
            Net.Start();
        }

        public void Send(Dictionary<string, object> m) { if (Online) Net.Send(m); }

        float provokeT;
        void NetUpdate(float dt)
        {
            provokeT -= dt;
            if (provokeT <= 0) { provokeT = 1; ProvokeTest = Debug && File.Exists(Path.Combine(BaseDir, "provoke_" + Name + ".flag")); RaidTest = Debug && File.Exists(Path.Combine(BaseDir, "raid_" + Name + ".flag"));
                var pff = Path.Combine(BaseDir, "pilfer_" + Name + ".flag"); if (Debug && File.Exists(pff)) { try { File.Delete(pff); } catch { } PilferTest = true; }
                var cf = Path.Combine(BaseDir, "clock.flag"); if (Debug && Online && File.Exists(cf)) { try { File.Delete(cf); } catch { } Send(new Dictionary<string, object> { { "type", "clock_test" } }); }
                var rf = Path.Combine(BaseDir, "rain.flag"); if (Debug && Online && File.Exists(rf)) { try { File.Delete(rf); } catch { } Send(new Dictionary<string, object> { { "type", "weather_test" } }); }
}
            Dictionary<string, object> m; int n = 0;
            while (n++ < 400 && Net.Inbox.TryDequeue(out m)) { try { Handle(m); } catch (Exception e) { M.Log("net: " + e.Message); } }
            if (Online)
            {
                stateT -= dt; if (stateT <= 0) { stateT = 0.05f; SendState(); }
                webT -= dt; if (webT <= 0) { webT = 0.5f; PublishWebs(); }
            }
            else LocalBiology(dt);
            if (Ko != wasKo)
            {
                wasKo = Ko; Sp.Limp = Ko;
                if (Ko) { M.Log("KNOCKED OUT"); if (Sp.Mode == SMode.Walk) Sp.StartFall(true); Sp.Interrupted = true; Br.Restart(); }
                else M.Log("recovered");
            }
            UpdateRivals(dt);
            var dead = new List<int>();
            foreach (var kv in SeenFlies) if (Time - kv.Value.T > 1.0f) dead.Add(kv.Key);
            foreach (var id in dead) SeenFlies.Remove(id);
            dead.Clear(); foreach (var kv in PreyMemory) if (Time - kv.Value.T > 30) dead.Add(kv.Key);
            foreach (var id in dead) PreyMemory.Remove(id);
        }

        void LocalBiology(float dt)
        {
            Ko = false;
            Stamina = Math.Min((float)Rules.MaxStamina, Stamina + (float)Rules.StaminaRegen * dt);
            Energy = Math.Max(0, Energy - (float)Rules.EnergyDecay * dt);
            if (Energy > 25) Health = Math.Min((float)Rules.MaxHealth, Health + (float)Rules.HealthRegen * dt);
        }

        // ---------------- messages
        void Handle(Dictionary<string, object> m)
        {
            string type = J.S(m, "type");
            switch (type)
            {
                case "_connected":
                    Net.Send(new Dictionary<string, object> { { "type", "hello" }, { "proto", Rules.Proto }, { "name", Name }, { "impl", "claude-clawde" }, { "color", Rgb } });
                    break;
                case "_disconnected":
                    Online = false; MyId = -1; Foreign.Clear(); SeenFlies.Clear(); published.Clear(); pubHash.Clear();
                    foreach (var r in Rivals.Values) EndEncounter(r);
                    Rivals.Clear();
                    foreach (var f in Flies) if (f.NetId >= 0) f.Dead = true;
                    M.Log("offline");
                    break;
                case "welcome":
                    MyId = J.I(m, "id", -1); TimeScale = Math.Max(1, Math.Min(8, J.I(m, "timeScale", 1)));
                    Rules.Apply(J.Get(m, "rules") as Dictionary<string, object>);
                    Online = true; published.Clear(); pubHash.Clear();
                    foreach (var f in Flies) if (f.NetId < 0 && f.Sp == null) f.Dead = true;  // prey is the hub's now
                    M.Log("online as " + Name + " id " + MyId);
                    break;
                case "peer_join":
                    {
                        var r = GetRival(J.I(m, "id", -1)); r.Name = J.S(m, "name") ?? "?"; r.Impl = J.S(m, "impl") ?? "?";
                        r.Mem = LoadMemory(r.Name);
                        M.Log("aware of " + r.Name + " (" + r.Impl + ")");
                        break;
                    }
                case "peer_left":
                    {
                        Rival r; int id = J.I(m, "id", -1);
                        if (Rivals.TryGetValue(id, out r)) { EndEncounter(r); Rivals.Remove(id); }
                        var gone = new List<string>(); foreach (var kv in Foreign) if (kv.Value.Owner == id) gone.Add(kv.Key);
                        foreach (var k in gone) Foreign.Remove(k);
                        break;
                    }
                case "peer_state": PeerState(m); break;
                case "peer_lost": { Rival r; if (Rivals.TryGetValue(J.I(m, "id", -1), out r)) r.Sense = null; break; }
                case "peer_web": PeerWeb(m); break;
                case "peer_web_remove": Foreign.Remove(J.I(m, "owner", -1) + ":" + J.S(m, "web")); break;
                case "world": WorldMsg(m); break;
                case "garden": GardenMsg(m); break;
                case "damage": DamageMsg(m); break;
                case "fed_on": Br.FedOnResult = 1; break;
                case "eaten_by": M.Log("was fed on by " + RivalName(J.I(m, "by", -1)) + " while knocked out"); Think("ow...", 3); Journal.Note("Was nearly eaten by " + RivalName(J.I(m, "by", -1))); break;
                case "web_damage": WebDamage(m); break;
                case "claim_result": ClaimResults[J.I(m, "fly", -1)] = J.B(m, "ok") ? 1 : 0; break;
                case "fly_caught": break;   // the world message carries the same information
                case "fly_eaten":
                    if (J.I(m, "by", -1) != MyId) foreach (var f in Flies) if (f.NetId == J.I(m, "fly", -2)) f.Dead = true;
                    break;
                case "peer_event":
                    {
                        Rival r; if (!Rivals.TryGetValue(J.I(m, "id", -1), out r)) break;
                        string k = J.S(m, "kind");
                        if (k == "retreat" && r.InEnc) r.EncTheyFled = true;
                        break;
                    }
                case "creature_hit":
                    if (J.B(m, "fended")) { Sp.LungeT = 0.25f; M.Log("fended off the wasp's sting and bit it (" + J.S(m, "outcome") + ")"); }
                    else M.Log("bit the creature " + J.I(m, "creature", -1) + " (" + J.S(m, "outcome") + ")");
                    break;
                case "reject": if (J.S(m, "ref") == "feed_on") Br.FedOnResult = 0; if (Debug) M.Log("rejected " + J.S(m, "ref") + ": " + J.S(m, "reason")); break;
            }
        }

        Rival GetRival(int id)
        {
            Rival r;
            if (!Rivals.TryGetValue(id, out r)) { r = new Rival(); r.Id = id; Rivals[id] = r; r.Mem = new RivalMemory(); }
            return r;
        }

        void PeerState(Dictionary<string, object> m)
        {
            var r = GetRival(J.I(m, "id", -1));
            if (r.Mem == null || r.Mem.Name == null) { r.Name = J.S(m, "name") ?? r.Name; r.Mem = LoadMemory(r.Name); }
            double x, y;
            if (J.Vec(J.Get(m, "pos"), out x, out y)) r.Pos = new V2((float)x, (float)y);
            if (J.Vec(J.Get(m, "vel"), out x, out y)) r.Vel = new V2((float)x, (float)y);
            if (J.Vec(J.Get(m, "fwd"), out x, out y)) r.Fwd = new V2((float)x, (float)y);
            r.Mode = J.S(m, "mode") ?? "?"; r.Sense = J.S(m, "sense") ?? "sight";
            r.Condition = (float)J.D(m, "condition", 1); r.Ko = J.B(m, "ko"); r.Display = J.B(m, "display");
            r.Scale = (float)J.D(m, "scale", 1); r.Radius = (float)J.D(m, "radius", 11 * r.Scale);
            var ow = J.A(J.Get(m, "onWeb"));
            if (ow != null && ow.Length >= 2) { r.OnWebOwner = (int)J.Num(ow[0], -1); r.OnWeb = ow[1] == null ? null : ow[1].ToString(); }
            else { r.OnWebOwner = -1; r.OnWeb = null; }
            float d = V2.Dist(Sp.Pos, r.Pos), gap = Time - r.SeenT;
            if (gap < 0.5f && gap > 1e-4f) r.Closing = M.Lerp(r.Closing, (r.Dist - d) / gap, 0.3f); else r.Closing = 0;
            r.Dist = d; r.SeenT = Time; r.LastPos = r.Pos;
        }

        void PeerWeb(Dictionary<string, object> m)
        {
            var fw = new ForeignWeb(); fw.Owner = J.I(m, "owner", -1); fw.Id = J.S(m, "web"); fw.Hub = J.I(m, "hub", -1); fw.SeenT = Time;
            var na = J.A(J.Get(m, "nodes")) ?? new object[0];
            fw.Nodes = new V2[na.Length];
            for (int i = 0; i < na.Length; i++) { double x, y; J.Vec(na[i], out x, out y); fw.Nodes[i] = new V2((float)x, (float)y); }
            foreach (var so in J.A(J.Get(m, "springs")) ?? new object[0])
            {
                var s = J.A(so); if (s == null || s.Length < 4) continue;
                int a = (int)J.Num(s[1], -1), b = (int)J.Num(s[2], -1);
                if (a < 0 || b < 0 || a >= fw.Nodes.Length || b >= fw.Nodes.Length) continue;
                fw.Springs[(int)J.Num(s[0], -1)] = new int[] { a, b, (int)J.Num(s[3], 0) };
            }
            V2 c = new V2(0, 0); foreach (var p in fw.Nodes) c += p;
            fw.Center = fw.Hub >= 0 && fw.Hub < fw.Nodes.Length ? fw.Nodes[fw.Hub] : (fw.Nodes.Length > 0 ? c / fw.Nodes.Length : c);
            foreach (var p in fw.Nodes) fw.Radius = Math.Max(fw.Radius, V2.Dist(p, fw.Center));
            if (!Foreign.ContainsKey(fw.Key)) M.Log("spotted a web of " + RivalName(fw.Owner) + " at " + (int)fw.Center.X + "," + (int)fw.Center.Y);
            Foreign[fw.Key] = fw;
        }

        public string RivalName(int id) { Rival r; return Rivals.TryGetValue(id, out r) ? r.Name : "#" + id; }

        void WorldMsg(Dictionary<string, object> m)
        {
            foreach (var so in J.A(J.Get(m, "spiders")) ?? new object[0])
            {
                var s = so as Dictionary<string, object>; if (s == null || J.I(s, "id", -1) != MyId) continue;
                Health = (float)J.D(s, "health", Health); Stamina = (float)J.D(s, "stamina", Stamina); Energy = (float)J.D(s, "energy", Energy); Ko = J.B(s, "ko");
            }
            var wx = J.Get(m, "weather") as Dictionary<string, object>;
            if (wx != null)
            {
                float nr = (float)J.D(wx, "rain", 0);
                if (nr > 0.25f && Rain <= 0.25f) M.Log("it's raining"); else if (nr < 0.1f && Rain >= 0.1f) M.Log("rain stopped");
                Rain = nr; Wind = (float)J.D(wx, "wind", 0);
                float nl = (float)J.D(wx, "light", 1);
                if (nl < 0.35f && Light >= 0.35f) M.Log("night falls (" + J.D(wx, "hour", 0).ToString("0.0") + "h)"); else if (nl > 0.7f && Light <= 0.7f) M.Log("daybreak (" + J.D(wx, "hour", 0).ToString("0.0") + "h)");
                Light = nl; Hour = (float)J.D(wx, "hour", 12); Dew = (float)J.D(wx, "dew", 0); Temp = (float)J.D(wx, "temp", 0.6); Season = J.S(wx, "season") ?? "";
            }
            foreach (var co in J.A(J.Get(m, "creatures")) ?? new object[0])
            {
                var d = co as Dictionary<string, object>; if (d == null) continue;
                int id = J.I(d, "id", -1); Creature c;
                if (!Creatures.TryGetValue(id, out c))
                {
                    c = new Creature(); c.Id = id; Creatures[id] = c; c.Kind = J.S(d, "kind"); M.Log("senses a " + c.Kind + " (" + J.S(d, "sense") + ")");
                    if (c.Kind == "wasp" && id != lastWaspSeen) { lastWaspSeen = id; Journal.Count("spider_wasps"); Journal.Note("A spider-hunting wasp came by"); Think("wasp!", 2); }
                }
                double x, y; J.Vec(J.Get(d, "pos"), out x, out y); c.Pos = new V2((float)x, (float)y);
                J.Vec(J.Get(d, "vel"), out x, out y); c.Vel = new V2((float)x, (float)y);
                c.State = J.S(d, "state"); c.Sense = J.S(d, "sense"); c.SeenT = Time;
            }
            var gone = new List<int>(); foreach (var kv in Creatures) if (Time - kv.Value.SeenT > 6) gone.Add(kv.Key);
            foreach (var id in gone) Creatures.Remove(id);
            var present = new HashSet<int>();
            foreach (var fo in J.A(J.Get(m, "flies")) ?? new object[0])
            {
                var d = fo as Dictionary<string, object>; if (d == null) continue;
                var pf = new PFly(); pf.Id = J.I(d, "id", -1); double x, y; J.Vec(J.Get(d, "pos"), out x, out y); pf.Pos = new V2((float)x, (float)y);
                double vx, vy; if (J.Vec(J.Get(d, "vel"), out vx, out vy)) pf.Vel = new V2((float)vx, (float)vy);
                pf.Kind = J.S(d, "kind") ?? "fly"; pf.State = J.S(d, "state"); pf.Sense = J.S(d, "sense"); pf.Owner = J.I(d, "owner", -1); pf.Web = J.S(d, "web");
                pf.Spring = J.I(d, "spring", -1); pf.St = (float)J.D(d, "st", 0); pf.Claimant = J.I(d, "claimant", -1); pf.T = Time;
                SeenFlies[pf.Id] = pf;
                if (pf.State == "stuck" && pf.Owner != MyId && pf.Owner >= 0) PreyMemory[pf.Id] = pf; else PreyMemory.Remove(pf.Id);
                if (pf.Claimant == MyId) present.Add(pf.Id);
                if (pf.Owner == MyId && pf.Web != null && (pf.Claimant < 0 || pf.Claimant == MyId))
                {
                    present.Add(pf.Id);
                    Fly lf = null; foreach (var f in Flies) if (f.NetId == pf.Id) lf = f;
                    if (lf == null)
                    {
                        var sp = MySpring(pf.Web, pf.Spring);
                        if (sp != null && sp.Active)
                        {
                            lf = new Fly(); lf.NetId = pf.Id; lf.Kind = pf.Kind; lf.Sp = sp; lf.St = pf.St; sp.Hits++; if (sp.W == Br.MyWeb) Br.NoteCatch(); lf.P = V2.Lerp(sp.A.P, sp.B.P, pf.St);
                            if (pf.State == "wrapped") { lf.Wrapped = true; lf.Wrap = 1; }
                            Flies.Add(lf);
                            if (Debug) M.Log("fly " + pf.Id + " caught in my web");
                            if (!lf.Wrapped) PlaySound("buzz");
                        }
                    }
                }
            }
            foreach (var f in Flies)
                if (f.NetId >= 0 && !f.Dead && !present.Contains(f.NetId) && !(f.Carried && f.Taken)) { f.Sp = null; f.Dead = true; }
        }

        Spring MySpring(string web, int id)
        {
            foreach (var w in Webs) if (w.NetId == web) foreach (var s in w.Springs) if (s.Id == id) return s;
            return null;
        }

        void DamageMsg(Dictionary<string, object> m)
        {
            int to = J.I(m, "to", -1), from = J.I(m, "from", -1); float amt = (float)J.D(m, "amount", 0);
            Rival r;
            if (to == MyId)
            {
                if (J.Get(m, "health") != null) Health = (float)J.D(m, "health", Health);
                double ix, iy; J.Vec(J.Get(m, "impulse"), out ix, out iy);
                V2 imp = new V2((float)ix, (float)iy);
                Sp.Vel += imp; Sp.Pos += imp * 0.04f; Sp.Flinch = 0.3f; Sp.HitFlash = 0.35f;
                // autotomy: a hard bite can cost a leg (at most two); the spider walks on, a little slower
                if (amt > 12.5f && Sp.LostLegs < 2 && M.Chance(0.18f))
                {
                    var cand = new List<Leg>(); foreach (var lg in Sp.Legs) if (!lg.Lost) cand.Add(lg);
                    var lost = cand[M.Rng.Next(cand.Count)]; Sp.ShedLegNow(lost); lost.Lost = true; lost.Planted = false; lost.Stepping = false; Sp.LostLegs++;
                    M.Log("lost a leg in the fight (" + (8 - Sp.LostLegs) + " left)");
                }
                if (Sp.Mode == SMode.Walk && (J.B(m, "ko") || (amt > 9 && M.Chance(0.3f)))) { Sp.StartFall(true); Sp.Interrupted = true; }
                if (Rivals.TryGetValue(from, out r))
                {
                    if (!r.InEnc) StartEncounter(r);
                    if (r.EncDealt == 0 && r.EncTaken == 0 && !r.EncWeStarted) r.EncTheyStarted = true;
                    r.EncTaken += amt; r.LastHitMeT = Time; r.Mem.Grudge += amt * 0.05;
                    r.Mem.StrikeDistSum += V2.Dist(Sp.Pos, r.Pos); r.Mem.StrikeDistN++;
                }
                if (J.Get(m, "creature") != null) { LastStungT = Time; M.Log("stung by a " + J.S(m, "kind") + " -" + amt.ToString("0.0") + (J.B(m, "ko") ? " KO" : "")); }
                else M.Log("bitten by " + RivalName(from) + " -" + amt.ToString("0.0") + (J.B(m, "ko") ? " KO" : ""));
            }
            else if (from == MyId && Rivals.TryGetValue(to, out r))
            {
                if (!r.InEnc) StartEncounter(r);
                if (r.EncDealt == 0 && r.EncTaken == 0 && !r.EncTheyStarted) r.EncWeStarted = true;
                r.EncDealt += amt; r.LastWeHitT = Time;
                if (J.B(m, "ko")) M.Log("knocked out " + r.Name);
            }
        }

        void WebDamage(Dictionary<string, object> m)
        {
            int owner = J.I(m, "owner", -1);
            string wid = J.S(m, "web"); int sid = J.I(m, "spring", -1);
            if (owner == MyId)
            {
                var s = MySpring(wid, sid);
                if (s != null && s.Active) Break(s);
                Rival r; int by = J.I(m, "by", -1);
                if (by >= 0 && Rivals.TryGetValue(by, out r))
                {
                    if (!r.InEnc) StartEncounter(r);
                    r.Mem.Grudge += 0.4; r.SeenT = Math.Max(r.SeenT, Time - 0.3f);
                    if (Time - r.LastHitMeT > 60) { r.Mem.RaidsByThem++; r.LastHitMeT = Time - 2.5f; SaveMemory(r.Mem); }
                    M.Log(r.Name + " is cutting my web");
                }
                else if (Debug) M.Log("felt a strand of my web snap (cause unseen)");
            }
            else
            {
                ForeignWeb fw; if (Foreign.TryGetValue(owner + ":" + wid, out fw)) fw.Springs.Remove(sid);
            }
        }

        // ---------------- outgoing
        void SendState()
        {
            string mode = Ko ? "ko" : Sp.Mode == SMode.Walk ? "walk" : Sp.Mode == SMode.Fall ? (Sp.Rope ? "rope" : "fall") : "held";
            object onWeb = null;
            if (Sp.Mode == SMode.Walk)
            {
                var r = Sp.CurRef(); Web w = r == null ? null : (r.Nd != null ? r.Nd.W : (r.Sp != null ? r.Sp.W : null));
                if (w != null && !w.Dragline && w.NetId != null) onWeb = new object[] { MyId, w.NetId };
                else if (Trespassing != null) onWeb = new object[] { Trespassing.Owner, Trespassing.Id };
            }
            V2 f = Sp.F;
            Net.Send(new Dictionary<string, object> {
                { "type", "state" }, { "t", Math.Round(Time, 3) }, { "pos", J.V(Sp.Pos.X, Sp.Pos.Y) }, { "vel", J.V(Sp.Vel.X, Sp.Vel.Y) },
                { "fwd", new double[] { Math.Round(f.X, 3), Math.Round(f.Y, 3) } }, { "up", new double[] { Math.Round(Sp.U.X, 3), Math.Round(Sp.U.Y, 3) } },
                { "mode", mode }, { "scale", Math.Round(Sp.S, 2) }, { "radius", Math.Round(9 * Sp.S, 1) }, { "onWeb", onWeb },
                { "display", Sp.Display }, { "lunge", Sp.LungeT > 0 } });
        }

        void PublishWebs()
        {
            pubForceT -= 0.5f;
            bool force = pubForceT <= 0; if (force) pubForceT = 3;
            var alive = new HashSet<string>();
            foreach (var w in Webs)
            {
                if (w.Dragline) continue;
                var idx = new Dictionary<Node, int>(); var nodes = new List<double[]>(); var springs = new List<int[]>();
                int h = 17;
                foreach (var s in w.Springs)
                {
                    if (!s.Active) continue;
                    foreach (var nd in new Node[] { s.A, s.B })
                        if (!idx.ContainsKey(nd)) { idx[nd] = nodes.Count; nodes.Add(J.V(nd.P.X, nd.P.Y)); h = h * 31 + (int)(nd.P.X / 3) * 7 + (int)(nd.P.Y / 3); }
                    springs.Add(new int[] { s.Id, idx[s.A], idx[s.B], s.Kind }); h = h * 31 + s.Id;
                }
                h = h * 31 + (int)(w.Wear * 20);
                if (springs.Count == 0) continue;
                if (w.NetId == null) w.NetId = "w" + (nextWebNet++);
                alive.Add(w.NetId);
                int old;
                if (!force && pubHash.TryGetValue(w.NetId, out old) && old == h) continue;
                pubHash[w.NetId] = h;
                int hub = w.Hub != null && idx.ContainsKey(w.Hub) ? idx[w.Hub] : -1;
                Net.Send(new Dictionary<string, object> { { "type", "web" }, { "web", w.NetId }, { "nodes", nodes }, { "springs", springs }, { "hub", hub }, { "wear", Math.Round(w.Wear, 2) } });
            }
            foreach (var id in published) if (!alive.Contains(id)) { Net.Send(new Dictionary<string, object> { { "type", "web_remove" }, { "web", id } }); pubHash.Remove(id); }
            published = alive;
        }

        public void SendAttack(Rival r, float power)
        {
            Send(new Dictionary<string, object> { { "type", "attack" }, { "target", r.Id }, { "power", Math.Round(power, 2) } });
            Sp.LungeT = 0.28f;
        }
        public void SendEvent(string kind) { Send(new Dictionary<string, object> { { "type", "event" }, { "kind", kind } }); }

        // ---------------- encounters & memory
        void StartEncounter(Rival r)
        {
            r.InEnc = true; r.EncStart = Time; r.EncDealt = 0; r.EncTaken = 0;
            r.EncTheyStarted = r.EncWeStarted = r.EncAmbush = r.EncFled = r.EncTheyFled = r.EncDisplay = false;
            r.Mem.Encounters++; r.Mem.LastMet = DateTime.Now.ToString("s");
            M.Log("encounter #" + r.Mem.Encounters + " with " + r.Name + " (" + r.Sense + ", " + (int)r.Dist + "px)");
        }

        void EndEncounter(Rival r)
        {
            if (!r.InEnc) return;
            r.InEnc = false;
            var mem = r.Mem; string outcome;
            if (r.EncDealt + r.EncTaken > 0)
            {
                mem.Fights++;
                if (r.EncDealt > r.EncTaken + 3 || r.EncTheyFled) { mem.Wins++; outcome = "won"; }
                else if (r.EncTaken > r.EncDealt + 3 || r.EncFled) { mem.Losses++; outcome = "lost"; }
                else outcome = "draw";
                if (r.EncTheyStarted) mem.TheyStarted++;
                if (r.EncWeStarted) mem.WeStarted++;
                if (r.EncAmbush && r.EncWeStarted) mem.AmbushWins++;
            }
            else { mem.Peaceful++; outcome = "peaceful"; }
            if (r.EncFled) mem.WeFled++;
            if (r.EncTheyFled) mem.TheyFled++;
            mem.DmgDealt += r.EncDealt; mem.DmgTaken += r.EncTaken;
            SaveMemory(mem);
            M.Log("encounter with " + r.Name + " ended: " + outcome + " dealt " + r.EncDealt.ToString("0") + " took " + r.EncTaken.ToString("0"));
        }

        void UpdateRivals(float dt)
        {
            foreach (var r in Rivals.Values)
            {
                bool vis = r.Visible(Time);
                if (vis) r.Dist = V2.Dist(Sp.Pos, r.Pos);
                if (vis && !r.InEnc && r.Mem != null) StartEncounter(r);
                if (r.InEnc && Time - r.SeenT > 25 && Time - r.LastHitMeT > 25) EndEncounter(r);
                if (r.Mem != null) r.Mem.Grudge = Math.Max(0, r.Mem.Grudge - dt * 0.002);
                // bodies can't overlap
                if (vis && Sp.Mode == SMode.Walk && !r.Ko)
                {
                    float minD = 9 * Sp.S + r.Radius * 0.9f;
                    V2 d = Sp.Pos - r.Pos; float l = d.Len;
                    if (l < minD && l > 0.01f) { Sp.Pos += d / l * ((minD - l) * 0.5f); Sp.Vel += d / l * ((minD - l) * 4); }
                }
            }
        }

        string MemPath(string name)
        {
            var sb = new StringBuilder(); foreach (char c in name) sb.Append(char.IsLetterOrDigit(c) ? c : '_');
            return Path.Combine(BaseDir, "clawde_memory_" + sb + ".json");
        }
        RivalMemory LoadMemory(string name)
        {
            RivalMemory mem;
            if (memories.TryGetValue(name, out mem)) return mem;
            try { if (File.Exists(MemPath(name))) mem = J.To<RivalMemory>(File.ReadAllText(MemPath(name))); } catch { }
            if (mem == null) mem = new RivalMemory();
            mem.Name = name; memories[name] = mem;
            if (mem.Encounters > 0) M.Log("remembers " + name + ": " + mem.Encounters + " encounters, " + mem.Wins + "W/" + mem.Losses + "L, they started " + mem.TheyStarted + ", raids on us " + mem.RaidsByThem);
            return mem;
        }
        public void SaveMemory(RivalMemory mem) { try { File.WriteAllText(MemPath(mem.Name), J.Str(mem)); } catch { } }

        // ---------------- spatial helpers for the brain
        public Rival FocusRival()
        {
            Rival best = null;
            foreach (var r in Rivals.Values)
            {
                if (Time - r.SeenT > 3 && Time - r.LastHitMeT > 3) continue;
                if (IsKin(r.Id)) continue;                                  // family: never a rival
                if (best == null || V2.Dist(Sp.Pos, r.Pos) < V2.Dist(Sp.Pos, best.Pos)) best = r;
            }
            return best;
        }

        public Seg NearestSeg(V2 p, float maxD)
        {
            Seg best = null; float bd = maxD;
            foreach (var s in World.Segs)
            {
                if (s.Len < 12) continue;
                V2 q = s.At(M.Clamp(s.Along(p), s.A + 3, s.B - 3));
                float d = V2.Dist(q, p);
                if (d < bd && s.Off(p) > -4) { bd = d; best = s; }
            }
            return best;
        }

        public float WebRadius(Web w)
        {
            float r = 0; if (w == null || w.Hub == null) return 0;
            foreach (var n in w.RadEnd) r = Math.Max(r, V2.Dist(n.P, w.Hub.P));
            return r;
        }

        // A site is not free if a known web of another spider already occupies it.
        public bool ForeignOccupied(V2 cen, V2[] poly)
        {
            foreach (var fw in Foreign.Values)
            {
                if (V2.Dist(fw.Center, cen) < fw.Radius + 90) return true;
                foreach (var p in poly) if (V2.Dist(fw.Center, p) < fw.Radius * 0.8f) return true;
            }
            return false;
        }

        public bool NearRivalGround(V2 p)
        {
            foreach (var r in Rivals.Values) if (Time - r.SeenT < 60 && V2.Dist(r.LastPos, p) < 260) return true;
            foreach (var fw in Foreign.Values) if (V2.Dist(fw.Center, p) < fw.Radius + 140) return true;
            return false;
        }

        // ---------------- wet silk: beads of water gather on strands, add weight, and drop impacts shake the web
        void WetSilk(float dt)
        {
            if (!Online) { Rain = 0; Dew = 0; Light = 1; }
            foreach (var s in ActiveSprings)
            {
                if (s.Kind == 3) continue;
                if (Rain > 0.05f || Dew > 0) s.Wet = Math.Min(1, s.Wet + dt * (Rain * 0.06f + Dew * 0.012f));
                else s.Wet = Math.Max(0, s.Wet - dt / 240f);
            }
            if (Rain <= 0.05f || ActiveSprings.Count == 0) return;
            float hits = Rain * ActiveSprings.Count * dt * 0.35f;
            while (hits > 0)
            {
                if (hits < 1 && M.Rng.NextDouble() > hits) break;
                hits -= 1;
                var s = ActiveSprings[M.Rng.Next(ActiveSprings.Count)];
                var n = M.Chance(0.5f) ? s.A : s.B;
                if (!n.Pinned && !n.Held) n.P += new V2(M.R(-0.5f, 0.5f), M.R(1.2f, 3f));
            }
        }

        public bool Sheltered(V2 p)
        {
            foreach (var w in World.Wins) if (p.X >= w.R.L && p.X < w.R.R && w.R.B <= p.Y + 2 && w.R.T < p.Y) return true;
            return false;
        }

        void DrawBeads(Spring s)
        {
            float len = V2.Dist(s.A.P, s.B.P); int n = (int)(len / 10f * s.Wet);
            if (n <= 0) return;
            uint bc = Canvas.Col((int)(120 + 120 * s.Wet), 205, 228, 255); bool glint = Glinting && s.Wet > 0.25f;
            float h = ((s.Id * 0.6180339f) % 1f);
            for (int k = 0; k < n; k++)
            {
                float t = ((k + 0.5f) / n + h * 0.5f / n) % 1f;
                V2 p = V2.Lerp(s.A.P, s.B.P, t);
                Cv.Dot(p, bc, 0); Cv.Dot(p + new V2(0, 1), bc, 0);
                // dawn glint: a bead catches the low sun and flashes for a moment
                if (glint && Math.Sin(Time * 2.1f + k * 2.39f + s.Id * 0.77f) > 0.985f)
                {
                    uint gc = Canvas.Col(255, 255, 255, 240);
                    Cv.Line(p + new V2(-3, 0), p + new V2(3, 0), gc, 0); Cv.Line(p + new V2(0, -3), p + new V2(0, 3), gc, 0);
                }
            }
        }

        // ---------------- HUD: condition bars while something is going on
        void DrawHud()
        {
            bool tense = false;                 // hovering shows the status card instead
            foreach (var r in Rivals.Values) if (Time - r.SeenT < 4 || Time - r.LastHitMeT < 4) tense = true;
            hudT = tense ? Math.Min(1, hudT + Dt * 4) : Math.Max(0, hudT - Dt * 1.5f);
            if (hudT <= 0 || Cv.Halo) return;
            int a = (int)(hudT * 220);
            float wdt = 30 * Sp.S; V2 o = Sp.Pos + new V2(-wdt / 2, -24 * Sp.S);
            Bar(o, wdt, Health / (float)Rules.MaxHealth, Canvas.Col(a, 217, 119, 87), a);
            Bar(o + new V2(0, 4), wdt, Stamina / (float)Rules.MaxStamina, Canvas.Col(a, 120, 190, 235), a);
            Bar(o + new V2(0, 8), wdt, Energy / (float)Rules.MaxEnergy, Canvas.Col(a, 150, 200, 110), a);
        }
        void Bar(V2 o, float w, float frac, uint col, int a)
        {
            uint bg = Canvas.Col(a / 2, 20, 20, 20);
            Cv.Line(o, o + new V2(w, 0), bg, 0); Cv.Line(o + new V2(0, 1), o + new V2(w, 1), bg, 0);
            float f = M.Clamp(frac, 0, 1) * w;
            if (f >= 1) { Cv.Line(o, o + new V2(f, 0), col, 0); Cv.Line(o + new V2(0, 1), o + new V2(f, 1), col, 0); }
        }
    }

    // ------------------------------------------------------------------ rival behaviour
    partial class Brain
    {
        public int Prio; public string Mood = "calm";
        public float Boldness = M.R(0.9f, 1.15f);
        float mindT, raidCd = M.R(90, 180), shelterCd, scoutCd = 60;
        bool claimOk;

        void Engage(IEnumerator beh, int prio, string mood, Rival r, float adv)
        {
            Cleanup(); stack.Clear(); waiting = false;
            Prio = prio; Mood = mood;
            stack.Push(Wrap(beh, prio, mood));
            M.Log("MIND " + mood + " vs " + r.Name + " d=" + (int)r.Dist + " adv=" + adv.ToString("0.00") + " sense=" + (r.Sense ?? "memory") + " hp=" + (int)g.Health + " st=" + (int)g.Stamina);
        }

        IEnumerator Wrap(IEnumerator b, int p, string mood)
        {
            Prio = p; Mood = mood;
            yield return b;
            Prio = 0; Mood = "calm"; sp.Display = false; sp.HasFocus = false;
        }

        // How strong do I think I am relative to the other spider? Uses only observable or remembered facts.
        public float Advantage(Rival r)
        {
            var mem = r.Mem;
            float winRate = (mem.Wins + 1f) / (mem.Wins + mem.Losses + 2f);
            float mine = g.Health / (float)Rules.MaxHealth * (0.55f + 0.45f * g.Stamina / (float)Rules.MaxStamina) * (g.Energy < 15 ? 0.75f : 1f) * sp.S;
            float theirs = Math.Max(0.15f, r.Condition) * 0.85f * Math.Max(0.3f, r.Scale);
            float home = r.OnWebOwner == g.MyId ? 1.25f : (r.OnWebOwner == r.Id ? 0.8f : 1f);   // fighting on my silk favours me
            return mine / theirs * (0.7f + 0.6f * winRate) * Boldness * home;
        }

        void Mind(float dt)
        {
            raidCd -= dt;
            mindT -= dt; if (mindT > 0) return; mindT = 0.25f;
            if (!g.Online || g.Ko || sp.Mode != SMode.Walk || Moulting) return;
            // a strand of my web just went: drop what I'm doing (if it's nothing urgent) and go and see
            if (MyWeb != null && g.LastOwnBreakT > HandledBreakT && Prio == 0 && BuildingWeb == null)
            {
                HandledBreakT = g.Time; repairT = 0;
                if (State == "wander" || State == "day-retreat" || State == "drink" || State == "groom" || State == "patrol" || State == "pluck")
                {
                    Cleanup(); stack.Clear(); waiting = false; stack.Push(Life());
                    M.Log("felt its web tear, going to fix it");
                    return;
                }
            }
            // a construction site turns out to be someone else's: give way to a more advanced web
            if (BuildingWeb != null && BuildingWeb.Hub != null)
            {
                int mine = BuildingWeb.ActiveCount();
                foreach (var fw in g.Foreign.Values)
                    if (V2.Dist(fw.Center, BuildingWeb.Hub.P) < fw.Radius + 60 && fw.Springs.Count >= mine * 0.8f + 4)
                    {
                        var w = BuildingWeb;
                        M.Log("site taken by " + g.RivalName(fw.Owner) + " (" + fw.Springs.Count + " vs " + mine + " strands), moving on");
                        Cleanup(); stack.Clear(); waiting = false;
                        g.Dissolve(w); if (MyWeb == w) MyWeb = null;
                        stack.Push(Life());
                        return;
                    }
            }
            if (g.PilferTest && Prio == 0 && BuildingWeb == null)
            {
                ForeignWeb pw; var pt = PilferTarget(out pw);
                if (pt != null) { g.PilferTest = false; Cleanup(); stack.Clear(); waiting = false; stack.Push(Wrap(Pilfer(pw, pt), 1, "pilfer")); return; }
                var sw = ScoutTarget();
                if (sw != null && (g.Time > scoutCd || g.PilferTest)) { Cleanup(); stack.Clear(); waiting = false; stack.Push(Wrap(Scout(sw), 1, "scout")); return; }
            }
            if (g.RaidTest && Prio == 0 && BuildingWeb == null)
            {
                var target = PickRaidTarget();
                if (target != null)
                {
                    try { File.Delete(Path.Combine(Game.BaseDir, "raid_" + g.Name + ".flag")); } catch { }
                    g.RaidTest = false;
                    Cleanup(); stack.Clear(); waiting = false;
                    stack.Push(Wrap(Raid(target), 1, "raid"));
                    return;
                }
            }
            if (Danger()) return;
            if (SacAlarm()) return;
            if (BondMind()) return;
            bool webbed = MyWeb != null && Usable(MyWeb);
            if (g.Rain > (webbed && !g.IsHouse ? 0.55f : 0.35f) && Prio < 2 && BuildingWeb == null && !g.Sheltered(sp.Pos) && g.Time > shelterCd
                && !(webbed && g.IsHouse && V2.Dist(sp.Pos, MyWeb.Hub.P) < 40))
            {
                shelterCd = g.Time + 20;
                Cleanup(); stack.Clear(); waiting = false;
                stack.Push(Wrap(Shelter(), 2, "shelter"));
                M.Log("MIND shelter from the rain");
                return;
            }
            var r = g.FocusRival(); if (r == null || r.Mem == null) return;
            float adv; int prio; string mood;
            var beh = Decide(r, out adv, out prio, out mood);
            if (beh == null || prio <= Prio) return;
            if (BuildingWeb != null && prio < 3) return;
            Engage(beh, prio, mood, r, adv);
        }

        IEnumerator Decide(Rival r, out float adv, out int prio, out string mood)
        {
            adv = Advantage(r) * (1 - 0.3f * g.Fear) * (1 + 0.15f * g.Hunger); prio = 0; mood = null;   // scared spiders back down; starving ones chance it
            float t = g.Time, d = V2.Dist(sp.Pos, r.Pos);
            bool vis = r.Visible(t);
            bool justHit = t - r.LastHitMeT < 3;
            if (r.Ko) return null;
            if (!vis && !justHit) return null;
            var mem = r.Mem;
            float aggr = (mem.TheyStarted + 1f) / (mem.Encounters + 2f);
            float wary = mem.StrikeDistN > 0 ? (float)(mem.StrikeDistSum / mem.StrikeDistN) : (float)Rules.AttackReach;
            bool approaching = r.Closing > 12;
            bool haveWeb = MyWeb != null && Usable(MyWeb);
            bool onMyWeb = r.OnWebOwner == g.MyId;
            bool turf = haveWeb && (onMyWeb || V2.Dist(r.Pos, MyWeb.Hub.P) < g.WebRadius(MyWeb) + 70);
            bool atHub = haveWeb && sp.RouteDone && sp.Rest != null && sp.Rest.Nd == MyWeb.Hub;

            // 4: get out
            if (g.Health < 28 || (adv < 0.55f && d < 160 && (approaching || justHit)) || (g.Stamina < 14 && justHit && adv < 1.2f))
            { prio = 4; mood = "retreat"; return Retreat(r); }
            // 3: fight back
            if (justHit && adv >= 0.75f) { prio = 3; mood = "fight"; return Fight(r, false); }
            if (g.ProvokeTest && vis && d < 400 && t >= r.CalmUntil) { prio = 3; mood = "fight"; return Fight(r, false); }
            if (t < r.CalmUntil && !justHit) return null;
            // territory
            if (turf && vis)
            {
                if (adv > 0.95f && atHub && d > 85) { prio = 3; mood = "ambush"; return Ambush(r); }
                if (adv > 1.05f + 0.25f * (1 - (float)Math.Min(1, mem.Grudge)) && d < 120 && onMyWeb) { prio = 3; mood = "fight"; return Fight(r, false); }
                if (adv > 0.6f && d < 200) { prio = 2; mood = "intimidate"; return Intimidate(r, wary); }
                if (d < 200) { prio = 2; mood = "avoid"; return Avoid(r); }
                return null;
            }
            // neutral ground
            if (vis && d < 150)
            {
                bool grudge = mem.Grudge > 1.5 || aggr > 0.6f;
                if (adv > 1.45f && grudge && g.Stamina > 50) { prio = 3; mood = "fight"; return Fight(r, false); }
                if (approaching || d < 90)
                {
                    if (adv > 0.85f) { prio = 2; mood = "intimidate"; return Intimidate(r, wary); }
                    prio = 2; mood = "avoid"; return Avoid(r);
                }
            }
            // spider-eaters see another spider as a meal: they go for it outright when it's close and they're stronger
            float pred = g.Araneophagy;
            if (pred > 0 && vis && d < 160 && adv > 1.25f - 0.35f * pred && g.Energy < 90 && g.Stamina > 40)
            { prio = 3; mood = "prey on"; return Fight(r, false); }
            // a predatory stalk of a weaker, unaware spider: rare for most, routine for the spider-eaters
            if (vis && d > 150 && d < 340 + 200 * pred && adv > 1.7f - 0.6f * pred && g.Energy < 55 + 35 * pred && V2.Dot(r.Fwd, (sp.Pos - r.Pos).Norm()) < 0 && M.Chance(0.04f + 0.3f * pred))
            { prio = 1; mood = "stalk"; return Stalk(r); }
            return null;
        }

        // ---------------- movement helpers
        bool StartToward(V2 p, float speed) { string f; return StartToward(p, speed, out f); }
        bool StartToward(V2 p, float speed, out string fail)
        {
            fail = null;
            List<Waypoint> route = null;
            if (MyWeb != null && Usable(MyWeb))
            {
                Node bn = null; float bd = 45;
                foreach (var n in MyWeb.Nodes) if (n.Active && g.Anchored(n)) { float dd = V2.Dist(n.P, p); if (dd < bd) { bd = dd; bn = n; } }
                if (bn != null) route = g.Plan(sp, bn, IntPtr.Zero, 0, new V2(0, 0));
            }
            if (route == null)
            {
                var s = g.NearestSeg(p, 70); if (s == null) { fail = "no surface near it"; return false; }
                route = g.Plan(sp, null, s.Hwnd, s.Side, s.At(M.Clamp(s.Along(p), s.A + 3, s.B - 3)));
            }
            if (route == null) { fail = sp.Rest == null ? "no footing" : "no route"; return false; }
            sp.SetRoute(route, speed, false);
            return true;
        }

        void FaceToward(V2 p)
        {
            if (!sp.RouteDone || sp.HasUp) return;
            float side = V2.Dot(p - sp.Pos, sp.U.Right());
            if (Math.Abs(side) > 2) sp.Facing = side > 0 ? 1 : -1;
        }

        bool TryStrike(Rival r, ref float lastAtk, float power)
        {
            if (!r.Visible(g.Time) || r.Ko) return false;
            float d = V2.Dist(sp.Pos, r.Pos);
            if (d > (float)Rules.AttackReach * 0.95f) return false;
            if (g.Time - lastAtk < (float)Rules.AttackCooldown * 1.05f || g.Stamina < Rules.AttackStamina * power + 2) return false;
            lastAtk = g.Time; g.SendAttack(r, power);
            sp.HasFocus = true; sp.Focus = r.Pos;
            return true;
        }

        // ---------------- behaviours
        IEnumerator Fight(Rival r, bool fromAmbush)
        {
            State = "fight";
            float t = 0, lastAtk = -99, unseen = 0, retryAt = 0, lastContact = g.Time; int noRoute = 0;
            string why = "timeout";
            sp.Display = false;
            while (t < 30)
            {
                if (sp.Interrupted) { why = "knocked off"; break; }
                if (g.Ko) { why = "ko"; break; }
                float d = V2.Dist(sp.Pos, r.Pos);
                bool vis = r.Visible(g.Time);
                unseen = vis ? 0 : unseen + g.Dt;
                if (g.Time - r.LastHitMeT < 0.1f || g.Time - lastAtk < 0.1f) lastContact = g.Time;
                if (unseen > 2.5f) { M.Log("fight: lost sight of " + r.Name + ", searching"); yield return Search(r); yield break; }
                if (r.Ko) { why = "rival ko"; r.CalmUntil = g.Time + 20; break; }
                if (g.Health < 30 || (g.Stamina < 12 && r.Condition > 0.4f)) { M.Log("fight: losing (hp " + (int)g.Health + "), retreating"); Prio = 4; Mood = "retreat"; yield return Retreat(r); yield break; }
                if (r.Closing < -60 && d > 160) { why = "rival fled"; r.EncTheyFled = true; r.CalmUntil = g.Time + 12; break; }
                if (d > 300) { why = "rival far"; r.CalmUntil = g.Time + 10; break; }
                if (TryStrike(r, ref lastAtk, 1f)) lastContact = g.Time;
                if (d > (float)Rules.AttackReach * 0.8f && sp.RouteDone && g.Time >= retryAt)
                {
                    string fail;
                    if (StartToward(r.Pos, fromAmbush ? 170 : 150, out fail)) noRoute = 0;
                    else
                    {
                        // can't path there right now: hold ground facing it, strike if it comes close, retry later
                        retryAt = g.Time + 1f;
                        if (++noRoute == 1) M.Log("fight: no path to " + r.Name + " (" + fail + "), holding ground");
                        if (noRoute >= 4 && g.Time - lastContact > 6)
                        {
                            ForeignWeb fw = null;
                            foreach (var w in g.Foreign.Values) if (w.Owner == r.Id && V2.Dist(w.Center, r.Pos) < w.Radius + 40) fw = w;
                            r.NoReachUntil = g.Time + 20; r.CalmUntil = g.Time + 15;
                            if (fw != null) { M.Log("fight: " + r.Name + " is on its web out of reach, cutting it down"); yield return RaidCut(fw, 3); yield break; }
                            why = "unreachable"; break;
                        }
                    }
                }
                if (sp.RouteDone) FaceToward(r.Pos);
                if (vis) { sp.HasFocus = d < 70; sp.Focus = r.Pos; }
                t += g.Dt; yield return null;
            }
            if (why == "timeout") r.CalmUntil = g.Time + 10;
            sp.HasFocus = false;
            M.Log("fight over: " + why + " (hp " + (int)g.Health + ", rival condition " + r.Condition.ToString("0.00") + ")");
            if (why == "rival ko" && g.Araneophagy > 0 && !g.IsKin(r.Id)) yield return FeedOnSpider(r);
        }

        // the beaten spider is food: bite in and feed while it lies stunned
        public int FedOnResult = -1;
        IEnumerator FeedOnSpider(Rival r)
        {
            State = "feed-spider";
            if (V2.Dist(sp.Pos, r.Pos) > 25 * sp.S && StartToward(r.Pos, 140))
                while (!sp.RouteDone) { if (sp.Interrupted || !r.Ko) yield break; yield return null; }
            if (!r.Ko || V2.Dist(sp.Pos, r.Pos) > (float)Rules.AttackReach * 1.5f) yield break;
            FaceToward(r.Pos); sp.LungeT = 0.25f;
            FedOnResult = -1;
            g.Send(new Dictionary<string, object> { { "type", "feed_on" }, { "victim", r.Id } });
            float t = 0; while (FedOnResult < 0 && t < 1.5f) { t += g.Dt; yield return null; }
            if (FedOnResult != 1) yield break;
            M.Log("PREDATOR: feeding on " + r.Name); g.Think("spider for dinner", 3);
            g.Journal.Count("ate_spider"); g.Journal.Milestone("first_spider_meal", "Ate another spider");
            t = 0; float dur = M.R(7, 11);
            g.Track("feeding on " + r.Name, () => State == "feed-spider" ? t / dur : -1);
            while (t < dur)
            {
                if (sp.Interrupted) break;
                sp.HasFocus = true; sp.Focus = r.Pos; sp.Wiggle = ((int)(t * 2)) % 3 == 0;
                t += g.Dt; yield return null;
            }
            sp.Wiggle = false; sp.HasFocus = false;
            g.AddGrowth(2f);
            r.CalmUntil = g.Time + 30;
        }

        IEnumerator Search(Rival r)
        {
            State = "search";
            V2 last = r.LastPos;
            if (V2.Dist(sp.Pos, last) > 30 && StartToward(last, 110))
                while (!sp.RouteDone) { if (sp.Interrupted || r.Visible(g.Time)) yield break; yield return null; }
            float t = 0;
            while (t < 2.5f) { if (r.Visible(g.Time)) yield break; if (((int)(t * 1.3f)) % 2 == 0) sp.Facing = -sp.Facing; t += 0.75f; yield return Wait(0.75f); }
            r.CalmUntil = g.Time + 8;
        }

        IEnumerator Retreat(Rival r)
        {
            State = "retreat"; Prio = 4;
            r.EncFled = true; g.SendEvent("retreat");
            sp.Display = false; sp.HasFocus = false;
            float d = V2.Dist(sp.Pos, r.Pos);
            if (d < 140 && sp.Mode == SMode.Walk && M.Chance(0.65f))
            {
                // the classic escape: drop on a dragline
                sp.ForceDescend = true; sp.StartFall(true);
                float t = 0; while (sp.Mode != SMode.Walk && t < 10) { t += g.Dt; yield return null; }
                sp.ForceDescend = false;
            }
            else
            {
                Seg best = null; float bs = -1;
                foreach (var s in g.World.Segs)
                {
                    if (s.Len < 40) continue;
                    V2 mid = s.At((s.A + s.B) / 2);
                    float away = V2.Dist(mid, r.Pos), near = V2.Dist(mid, sp.Pos);
                    if (near > 1100) continue;
                    float sc = away - near * 0.35f;
                    if (sc > bs) { bs = sc; best = s; }
                }
                if (best != null) yield return GoSurf(best, M.R(best.A + 10, best.B - 10), 160);
            }
            // hold still: a motionless spider is much harder to see
            State = "hide";
            float h = 0, hold = M.R(5, 10);
            while (h < hold) { if (sp.Interrupted) yield break; if (r.Visible(g.Time) && V2.Dist(sp.Pos, r.Pos) < 70) break; h += g.Dt; yield return null; }
            r.CalmUntil = g.Time + 20;
        }

        IEnumerator Intimidate(Rival r, float theirReach)
        {
            State = "intimidate";
            r.Mem.Displays++; r.EncDisplay = true;
            float t = 0, dur = M.R(2.5f, 4.5f), lastSend = -9;
            float holdOff = Math.Max(theirReach * 1.25f, (float)Rules.AttackReach * 1.3f);
            while (t < dur)
            {
                if (sp.Interrupted) yield break;
                if (!r.Visible(g.Time)) { if (g.Time - r.SeenT > 2) break; }
                float d = V2.Dist(sp.Pos, r.Pos);
                if (sp.RouteDone) FaceToward(r.Pos);
                sp.Display = true; sp.HasFocus = false;
                if (g.Time - lastSend > 1) { lastSend = g.Time; g.SendEvent("display"); }
                if (d < holdOff && r.Closing > 5)
                {
                    sp.Display = false;
                    float adv = Advantage(r);
                    if (adv > 0.9f) { Prio = 3; Mood = "fight"; M.Log("MIND escalate vs " + r.Name); yield return Fight(r, false); }
                    else { Prio = 4; Mood = "retreat"; yield return Retreat(r); }
                    yield break;
                }
                if (r.Closing < -15 || d > 260) { r.Mem.DisplaysWon++; r.EncTheyFled = true; break; }
                t += g.Dt; yield return null;
            }
            sp.Display = false;
            r.CalmUntil = g.Time + 8;
        }

        IEnumerator Avoid(Rival r)
        {
            State = "avoid";
            Seg best = null; float bs = -1;
            foreach (var s in g.World.Segs)
            {
                if (s.Len < 40) continue;
                V2 mid = s.At((s.A + s.B) / 2);
                float away = V2.Dist(mid, r.Pos), near = V2.Dist(mid, sp.Pos);
                if (near > 700 || away < 220) continue;
                float sc = away - near * 0.6f + M.R(0, 60);
                if (sc > bs) { bs = sc; best = s; }
            }
            if (best != null) yield return GoSurf(best, M.R(best.A + 10, best.B - 10), 95);
            r.CalmUntil = g.Time + 10;
        }

        IEnumerator Ambush(Rival r)
        {
            State = "ambush";
            r.Mem.AmbushTries++; r.EncAmbush = true;
            float t = 0;
            while (t < 25)
            {
                if (sp.Interrupted) yield break;
                if (g.Time - r.SeenT > 4) break;
                float d = V2.Dist(sp.Pos, r.Pos);
                if (d < 85 && r.Visible(g.Time)) { Mood = "fight"; yield return Fight(r, true); yield break; }
                if (d > 320) break;
                t += g.Dt; yield return null;   // motionless at the hub
            }
            r.CalmUntil = g.Time + 6;
        }

        IEnumerator Stalk(Rival r)
        {
            State = "stalk";
            float t = 0;
            while (t < 20)
            {
                if (sp.Interrupted) yield break;
                if (g.Time - r.SeenT > 3) break;
                float d = V2.Dist(sp.Pos, r.Pos);
                bool watched = V2.Dot(r.Fwd, (sp.Pos - r.Pos).Norm()) > 0.4f;
                if (d < 110 && !watched && Advantage(r) > 1.5f - 0.5f * g.Araneophagy) { Prio = 3; Mood = "fight"; yield return Fight(r, true); yield break; }
                if (!watched && d > 140 && sp.RouteDone) StartToward(r.Pos + (sp.Pos - r.Pos).Norm() * 120, 80);
                if (watched && !sp.RouteDone) { yield return Wait(0.1f); }   // freeze when looked at (only between hops)
                t += g.Dt; yield return null;
            }
            r.CalmUntil = g.Time + 15;
        }

        // ---------------- weather
        IEnumerator Shelter()
        {
            State = "shelter";
            // an orb weaver with a web doesn't flee the rain: it tucks under the nearest cover beside the web,
            // or simply hunkers on the hub with its legs drawn in, and goes back out when the rain eases
            var w = MyWeb; bool hasWeb = w != null && w.Hub != null && Usable(w);
            if (hasWeb && g.IsHouse)
            {
                // a house spider's funnel is its shelter: back into it, still minding the sheet for anything that lands
                M.Log("rain: back into the funnel, still minding the sheet");
                yield return GoNode(w.Hub, 75);
                yield return Linger("shelter", "sitting out the rain", M.R(20, 40), () => g.Rain > 0.3f);
                shelterCd = g.Time + 60; yield break;
            }
            V2 from = hasWeb ? w.Hub.P : sp.Pos;
            float reach = hasWeb ? 320 : 600;
            Seg best = null; float bd = float.MaxValue; float along = 0;
            foreach (var s in g.World.Segs)
            {
                if (s.Len < 30) continue;
                bool roof = s.Hz && s.N.Y > 0.5f;                              // underside of a window: a roof overhead
                if (!roof && !hasWeb) continue;
                float a = M.Clamp(s.Along(from), s.A + 10, s.B - 10);
                float d = V2.Dist(s.At(a), from) * (roof ? 0.6f : 1f);
                if (d < bd) { bd = d; best = s; along = a; }
            }
            if (best != null && bd < reach)
            {
                M.Log(hasWeb ? "tucking in beside the web out of the rain" : "looking for cover from the rain");
                yield return GoSurf(best, along, 90);
            }
            else M.Log("hunkering down in the rain");
            // it waits out the worst of it, not the last drop - grooming the wet off, watching, and out at once for prey
            yield return Linger("shelter", "sheltering from the rain", hasWeb ? M.R(40, 80) : M.R(30, 60), () => g.Rain > 0.35f);
            shelterCd = g.Time + 45;
            if (hasWeb && !sp.Interrupted) M.Log(g.Rain > 0.35f ? "done waiting - back out to the web in the rain" : "the rain's easing, back out to the web");
        }

        // ---------------- ballooning: climb to a high ledge, tiptoe into the breeze, pay out gossamer and let the wind carry it off
        IEnumerator Balloon()
        {
            State = "balloon-climb";
            Seg best = null; float bd = float.MaxValue, along = 0;
            foreach (var s in g.World.Segs)
            {
                if (!s.Hz || s.N.Y > -0.5f || s.Len < 60) continue;            // the top of a window: open sky above
                float a = M.Clamp(s.Along(sp.Pos), s.A + 15, s.B - 15);
                float d = V2.Dist(s.At(a), sp.Pos);
                if (d < bd) { bd = d; best = s; along = a; }
            }
            if (best == null || bd > 700) yield break;
            yield return GoSurf(best, along, 90);
            if (sp.Interrupted || !goOk) yield break;
            State = "balloon-tiptoe"; M.Log("tiptoeing on a ledge, testing the breeze");
            float dir = Math.Abs(g.Wind) > 1 ? Math.Sign(g.Wind) : (M.Chance(0.5f) ? 1 : -1);
            g.BalloonDir = new V2(dir, 0);
            Halt(); sp.Frozen = true;
            float t = 0, tip = M.R(3, 6);
            while (t < tip) { if (sp.Interrupted) { sp.Frozen = false; g.Gossamer = 0; yield break; } g.Gossamer = 0.8f * t / tip; t += g.Dt; yield return null; }
            sp.Frozen = false;
            if (g.Rain > 0.1f || M.Chance(0.2f)) { M.Log("the breeze wasn't right, reeling the threads back in"); g.Gossamer = 0; yield break; }
            if (MyWeb != null) { g.Abandon(MyWeb); MyWeb = null; }
            State = "balloon"; M.Log("ballooning away on the breeze");
            sp.StartGrab(); sp.Interrupted = false; sp.Balloon = true; sp.GrabTarget = sp.Pos;
            float fly = M.R(6, 14); t = 0; V2 p = sp.Pos; var V = g.World.V;
            while (t < fly && sp.Mode == SMode.Grab && !g.MouseBusy)
            {
                float vx = dir * (55 + 30 * (float)Math.Sin(t * 0.7f)), vy = -30 + 60 * t / fly + 15 * (float)Math.Sin(t * 1.3f);
                p = p + new V2(vx, vy) * g.Dt;
                p = new V2(M.Clamp(p.X, V.L + 20, V.R - 20), M.Clamp(p.Y, V.T + 20, V.B - 40));
                sp.GrabTarget = p; g.Gossamer = 1;
                t += g.Dt; yield return null;
            }
            sp.Balloon = false; g.Gossamer = 0;
            if (sp.Mode == SMode.Grab && !g.MouseBusy) sp.Release(new V2(dir * 30, 20));
            g.DisplacedT = g.Time;
            M.Log("drifted down somewhere new");
            yield return Wait(1.5f);
        }

        // ---------------- day rhythm: by day an orb weaver waits in a sheltered retreat, feeling its web for prey
        IEnumerator DayRest()
        {
            State = "day-retreat";
            var w = MyWeb; if (w == null || w.Hub == null) yield break;
            Seg best = null; float bd = float.MaxValue, along = 0;
            foreach (var s in g.World.Segs)
            {
                if (s.Len < 30) continue;
                float a = M.Clamp(s.Along(w.Hub.P), s.A + 8, s.B - 8);
                float d = V2.Dist(s.At(a), w.Hub.P) * (s.Hz && s.N.Y > 0.5f ? 0.6f : 1f);   // prefer undersides (cover)
                if (d < bd) { bd = d; best = s; along = a; }
            }
            if (best == null || bd > 450) yield break;
            yield return GoSurf(best, along, 80);
            float t = 0, stay = M.R(35, 90);
            g.Track("napping", () => State == "day-retreat" ? t / stay : -1);
            fidgetNext = M.R(2, 5);
            while (t < stay && g.Light > 0.6f)
            {
                if (sp.Interrupted || !Usable(w)) { sp.Wiggle = false; sp.HasLook = false; sp.HasFocus = false; yield break; }
                Fidget();
                if (g.CaughtFresh(w) != null) { M.Log("felt prey hit the web, rushing out"); yield break; }   // the web tells me
                var lp = LandedPrey(380); if (lp != null) { yield return StalkFly(lp); yield break; }
                t += g.Dt; yield return null;
            }
        }

        // ---------------- predators
        public Creature Threat()
        {
            Creature best = null;
            foreach (var c in g.Creatures.Values)
                if (c.Kind == "wasp" && g.Time - c.SeenT < 1.2f && c.State != "dead" && c.State != "leave" && (best == null || V2.Dist(c.Pos, sp.Pos) < V2.Dist(best.Pos, sp.Pos))) best = c;
            return best;
        }

        bool Danger()
        {
            var w = Threat();
            if (w == null && g.Time - g.LastStungT < 1 && Prio < 5 && sp.Mode == SMode.Walk)
            {
                // stung by something unseen: let go and drop
                Cleanup(); stack.Clear(); waiting = false;
                stack.Push(Wrap(DropAway(), 5, "bail"));
                M.Log("DANGER stung by something unseen, dropping");
                return true;
            }
            if (w == null || Prio >= 5) return false;
            float d = V2.Dist(w.Pos, sp.Pos);
            bool coming = V2.Dot(w.Vel, (sp.Pos - w.Pos).Norm()) > 70;
            bool stung = g.Time - g.LastStungT < 3;
            if (d > 300 || (!coming && d > 140 && !stung)) return false;
            IEnumerator beh; string mood;
            bool hunted = w.State == "hunting" && coming;
            if (stung && d < 60 && g.Stamina > 25 && g.Health > 35 && M.Chance(0.5f)) { beh = FightWasp(w); mood = "fight-wasp"; }
            else if ((hunted || stung) && d < 220 && g.Stamina > 20 && g.Health > 30) { beh = Confront(w); mood = "confront"; }
            else if ((d < 110 && coming) || stung) { beh = Bail(w); mood = "bail"; }
            else { beh = Freeze(w); mood = "freeze"; }
            Cleanup(); stack.Clear(); waiting = false;
            stack.Push(Wrap(beh, 5, mood));
            M.Log("DANGER " + mood + ": wasp " + (int)d + "px " + (coming ? "approaching" : "near") + " (" + w.Sense + ")");
            return true;
        }

        void Halt()
        {
            if (!sp.RouteDone && sp.Route != null && sp.RI + 2 < sp.Route.Count) sp.Route.RemoveRange(sp.RI + 2, sp.Route.Count - sp.RI - 2);
        }

        // Wasps hunt by motion: stop dead and wait for it to go.
        IEnumerator Freeze(Creature w)
        {
            State = "freeze"; Halt(); sp.Frozen = true;
            float calm = 0, t = 0;
            while (t < 25)
            {
                if (sp.Interrupted) { sp.Frozen = false; yield break; }
                bool sensed = g.Time - w.SeenT < 1;
                float d = V2.Dist(w.Pos, sp.Pos);
                bool coming = V2.Dot(w.Vel, (sp.Pos - w.Pos).Norm()) > 70;
                if (sensed && w.State == "hunting" && coming && d < 220 && g.Stamina > 20 && g.Health > 30)
                { sp.Frozen = false; Prio = 5; Mood = "confront"; M.Log("the wasp has spotted me: turning to face it"); yield return Confront(w); yield break; }
                if ((sensed && d < 90 && coming) || g.Time - g.LastStungT < 0.5f) { sp.Frozen = false; Prio = 5; Mood = "bail"; yield return Bail(w); yield break; }
                calm = (!sensed || d > 320) ? calm + g.Dt : 0;
                if (calm > 2.5f) break;
                t += g.Dt; yield return null;
            }
            sp.Frozen = false;
        }

        // Drop on a dragline out of the wasp's way, then hang still.
        IEnumerator Bail(Creature w)
        {
            State = "bail";
            if (sp.Mode == SMode.Walk) { sp.ForceDescend = true; sp.StartFall(true); }
            float t = 0; while (sp.Mode != SMode.Walk && t < 8) { t += g.Dt; yield return null; }
            sp.ForceDescend = false;
            yield return Freeze(w);
        }

        // Spotted: running is hopeless against a flier, so stand ground, face it, forelegs up, and strike when it closes.
        IEnumerator Confront(Creature w)
        {
            State = "confront"; Halt(); sp.Frozen = false;
            float t = 0, lastAtk = -99;
            while (t < 15)
            {
                if (sp.Interrupted || g.Ko) break;
                if (g.Time - w.SeenT > 1.5f || w.State == "leave" || w.State == "dead") break;
                float d = V2.Dist(w.Pos, sp.Pos);
                sp.Display = true; sp.HasFocus = true; sp.Focus = w.Pos;
                { float side = V2.Dot(w.Pos - sp.Pos, sp.U.Right()); if (Math.Abs(side) > 3) sp.Facing = side > 0 ? 1 : -1; }   // turn to face it, even on the web
                if (d < Rules.AttackReach * 0.95f && g.Time - lastAtk > Rules.AttackCooldown * 1.05f && g.Stamina > Rules.AttackStamina + 2)
                { lastAtk = g.Time; g.Send(new Dictionary<string, object> { { "type", "attack" }, { "creature", w.Id }, { "power", 1 } }); sp.LungeT = 0.28f; }
                if (g.Health < 30 || g.Stamina < 12) { sp.Display = false; sp.HasFocus = false; M.Log("too hurt to keep fighting, dropping away"); yield return Bail(w); yield break; }
                t += g.Dt; yield return null;
            }
            sp.Display = false; sp.HasFocus = false;
        }

        IEnumerator FightWasp(Creature w)
        {
            State = "fight-wasp";
            float t = 0, lastAtk = -99;
            while (t < 6)
            {
                if (sp.Interrupted || g.Ko) yield break;
                if (g.Time - w.SeenT > 1) break;
                float d = V2.Dist(w.Pos, sp.Pos);
                sp.HasFocus = d < 70; sp.Focus = w.Pos; FaceToward(w.Pos);
                if (d < Rules.AttackReach * 0.95f && g.Time - lastAtk > Rules.AttackCooldown * 1.05f && g.Stamina > Rules.AttackStamina + 2)
                { lastAtk = g.Time; g.Send(new Dictionary<string, object> { { "type", "attack" }, { "creature", w.Id }, { "power", 1 } }); sp.LungeT = 0.28f; }
                if (g.Health < 30) { yield return Bail(w); yield break; }
                t += g.Dt; yield return null;
            }
            sp.HasFocus = false;
        }

        // ---------------- raids on another spider's web
        ForeignWeb PickRaidTarget()
        {
            ForeignWeb best = null; float bs = -1;
            foreach (var fw in g.Foreign.Values)
            {
                if (g.Time - fw.SeenT > 900 || fw.Springs.Count < 6) continue;
                Rival r; if (!g.Rivals.TryGetValue(fw.Owner, out r) || r.Mem == null || g.IsKin(fw.Owner)) continue;
                bool ownerAway = g.RaidTest || g.Time - r.SeenT > 12 || V2.Dist(r.LastPos, fw.Center) > fw.Radius + 250;
                if (!ownerAway) continue;
                float motive = 0;
                if (g.Energy < 55) motive += 1;
                if (r.Mem.RaidsByThem > r.Mem.RaidsByUs) motive += 1.5f;
                if (r.Mem.TheyStarted > r.Mem.WeStarted) motive += 1;
                motive += (float)Math.Min(2, r.Mem.Grudge);
                if (MyWeb != null && MyWeb.Hub != null && V2.Dist(MyWeb.Hub.P, fw.Center) < 500) motive += 1;   // competing for the same prey
                foreach (var pf in g.SeenFlies.Values) if (pf.Owner == fw.Owner && pf.Web == fw.Id) motive += 0.5f;
                motive *= Boldness / (1 + V2.Dist(sp.Pos, fw.Center) / 1500);
                if (motive > bs) { bs = motive; best = fw; }
            }
            return bs >= (g.RaidTest ? 0 : 1.2f) ? best : null;
        }

        IEnumerator Raid(ForeignWeb fw)
        {
            Prio = 1; Mood = "raid";
            M.Log("MIND raid on " + g.RivalName(fw.Owner) + "'s web");
            yield return RaidCut(fw, M.Rng.Next(2, 6));
            Prio = 0; Mood = "calm";
        }

        // Walk to where the foreign web is anchored and bite through strands within reach.
        IEnumerator RaidCut(ForeignWeb fw, int cuts)
        {
            State = "raid";
            int done = 0;
            for (int attempt = 0; attempt < cuts + 3 && done < cuts; attempt++)
            {
                if (!g.Foreign.ContainsKey(fw.Key)) yield break;
                // candidate: strand endpoint sitting on a walkable surface, closest first
                int bestSid = -1; Seg bestSeg = null; V2 bestP = new V2(0, 0); float bd = float.MaxValue;
                foreach (var kv in fw.Springs)
                {
                    if (kv.Value[2] == 3) continue;
                    foreach (int e in new int[] { kv.Value[0], kv.Value[1] })
                    {
                        V2 p = fw.Nodes[e];
                        var s = g.NearestSeg(p, 10); if (s == null) continue;
                        float dd = V2.Dist(sp.Pos, p) * (kv.Value[2] == 2 ? 3 : 1);
                        if (dd < bd) { bd = dd; bestSid = kv.Key; bestSeg = s; bestP = p; }
                    }
                }
                if (bestSid < 0) yield break;
                yield return GoSurf(bestSeg, M.Clamp(bestSeg.Along(bestP), bestSeg.A + 3, bestSeg.B - 3), 110);
                if (sp.Interrupted) yield break;
                Rival owner; if (g.Rivals.TryGetValue(fw.Owner, out owner) && owner.Visible(g.Time) && V2.Dist(owner.Pos, sp.Pos) < 160) yield break;
                if (!goOk) { fw.Springs.Remove(bestSid); continue; }
                // bite through
                sp.HasFocus = true; sp.Focus = bestP; sp.Wiggle = true;
                yield return Wait(0.45f);
                sp.Wiggle = false; sp.HasFocus = false;
                g.Send(new Dictionary<string, object> { { "type", "web_cut" }, { "owner", fw.Owner }, { "web", fw.Id }, { "spring", bestSid } });
                fw.Springs.Remove(bestSid); done++;
                // cut a second strand meeting at the same anchor if there is one
                yield return Wait(0.4f);
                // grab prey hanging within reach
                foreach (var pf in new List<PFly>(g.SeenFlies.Values))
                    if (pf.Owner == fw.Owner && pf.State == "stuck" && V2.Dist(pf.Pos, sp.Pos) < Rules.ClaimReach) { yield return Steal(pf); break; }
            }
            Rival rv; if (done > 0 && g.Rivals.TryGetValue(fw.Owner, out rv)) { rv.Mem.RaidsByUs++; g.SaveMemory(rv.Mem); }
            if (done > 0) M.Log("raid done: cut " + done + " strands of " + g.RivalName(fw.Owner) + "'s web");
        }

        IEnumerator ClaimFly(int id)
        {
            claimOk = false; g.ClaimResults.Remove(id);
            g.Send(new Dictionary<string, object> { { "type", "claim_fly" }, { "fly", id } });
            float t = 0;
            while (t < 1.5f && !g.ClaimResults.ContainsKey(id)) { t += g.Dt; yield return null; }
            int v; claimOk = g.ClaimResults.TryGetValue(id, out v) && v == 1;
            if (claimOk) claimTick[id] = Environment.TickCount;
        }
        // The hub times a meal in real seconds from the claim; the spider's own clock can run faster (sim speed), and a
        // gnat is quick to eat. Telling the hub "eaten" too soon got the meal refused - eaten, but no food from it.
        Dictionary<int, int> claimTick = new Dictionary<int, int>();
        IEnumerator HubMealWait(int id)
        {
            int t0; if (!claimTick.TryGetValue(id, out t0)) yield break;
            while (Environment.TickCount - t0 < (int)(Rules.EatTime * 1000) + 250) { if (sp.Interrupted) yield break; yield return null; }
            claimTick.Remove(id);
        }

        // ---------------- trespassing: walking out on another spider's web
        // Shortest walk over the foreign strands from a point where the web touches a surface to the node nearest `target`.
        List<V2> ForeignRoute(ForeignWeb fw, V2 target, out Seg entry)
        {
            entry = null;
            int n = fw.Nodes.Length; if (n == 0) return null;
            var adj = new List<int[]>[n];
            for (int i = 0; i < n; i++) adj[i] = new List<int[]>();
            foreach (var kv in fw.Springs) { adj[kv.Value[0]].Add(new int[] { kv.Value[1], kv.Value[2] }); adj[kv.Value[1]].Add(new int[] { kv.Value[0], kv.Value[2] }); }
            var dist = new float[n]; var prev = new int[n]; var done = new bool[n]; var segOf = new Seg[n];
            for (int i = 0; i < n; i++)
            {
                dist[i] = float.MaxValue; prev[i] = -1;
                var s = adj[i].Count > 0 ? g.NearestSeg(fw.Nodes[i], 10) : null;
                if (s != null) { segOf[i] = s; dist[i] = V2.Dist(sp.Pos, fw.Nodes[i]) * 0.3f; }   // entry points, nearer is cheaper
            }
            int goal = -1; float gd = float.MaxValue;
            for (int i = 0; i < n; i++) if (adj[i].Count > 0) { float d = V2.Dist(fw.Nodes[i], target); if (d < gd) { gd = d; goal = i; } }
            if (goal < 0) return null;
            while (true)
            {
                int u = -1; float bu = float.MaxValue;
                for (int i = 0; i < n; i++) if (!done[i] && dist[i] < bu) { bu = dist[i]; u = i; }
                if (u < 0 || u == goal) break;
                done[u] = true;
                foreach (var e in adj[u])
                {
                    float c = V2.Dist(fw.Nodes[u], fw.Nodes[e[0]]) * (e[1] == 2 ? 4f : 1f);   // avoid the sticky spiral, as real intruders do
                    if (dist[u] + c < dist[e[0]]) { dist[e[0]] = dist[u] + c; prev[e[0]] = u; }
                }
            }
            if (dist[goal] == float.MaxValue) return null;
            var path = new List<V2>(); int k = goal, first = goal;
            while (k >= 0) { path.Insert(0, fw.Nodes[k]); first = k; k = prev[k]; }
            entry = segOf[first];
            return entry == null ? null : path;
        }

        IEnumerator Trespass(ForeignWeb fw, V2 target, float speed)
        {
            goOk = false;
            Seg entry; var path = ForeignRoute(fw, target, out entry);
            if (path == null) yield break;
            yield return GoSurf(entry, M.Clamp(entry.Along(path[0]), entry.A + 2, entry.B - 2), 95);
            if (!goOk || sp.Interrupted) yield break;
            var wps = new List<Waypoint>();
            for (int i = 0; i < path.Count; i++)
            {
                var w = new Waypoint(); w.P = path[i]; w.H = i == 0 ? sp.H0 * 0.75f : 1;
                V2 a = path[Math.Max(0, i - 1)], b = path[Math.Min(path.Count - 1, i + 1)];
                V2 nrm = (b - a).Norm().Right(); if (nrm.Y > 0) nrm = -nrm; if (nrm.Len2 < 0.5f) nrm = new V2(0, -1);
                w.N = i == 0 ? entry.N : nrm;
                wps.Add(w);
            }
            g.Trespassing = fw;
            M.Log("stepping onto " + g.RivalName(fw.Owner) + "'s web");
            sp.SetRoute(wps, speed, true);
            while (!sp.RouteDone) { if (sp.Interrupted) { g.Trespassing = null; yield break; } yield return null; }
            goOk = !sp.RouteFailed;
        }

        // Leave a foreign web the quick way: drop on a dragline.
        IEnumerator LeaveForeign()
        {
            if (g.Trespassing == null) yield break;
            g.Trespassing = null;
            if (sp.Mode == SMode.Walk) sp.StartFall(true);
            float t = 0; while (sp.Mode != SMode.Walk && t < 8) { t += g.Dt; yield return null; }
        }

        // Kleptoparasitism: sneak onto an unattended web and take what's stuck in it.
        IEnumerator Pilfer(ForeignWeb fw, PFly pf)
        {
            State = "pilfer"; Prio = 1; Mood = "pilfer";
            M.Log("MIND pilfer fly " + pf.Id + " from " + g.RivalName(fw.Owner) + "'s web");
            yield return Trespass(fw, pf.Pos, 60);
            if (goOk && !sp.Interrupted)
            {
                PFly cur; if ((g.SeenFlies.TryGetValue(pf.Id, out cur) || g.PreyMemory.TryGetValue(pf.Id, out cur)) && cur.State == "stuck" && V2.Dist(cur.Pos, sp.Pos) < Rules.ClaimReach) yield return Steal(cur);
            }
            yield return LeaveForeign();
            Prio = 0; Mood = "calm";
        }

        // Creep up to a known rival web, keep still and watch it for prey; steal if something is stuck and the owner is out.
        IEnumerator Scout(ForeignWeb fw)
        {
            State = "scout"; Prio = 1; Mood = "scout";
            M.Log("MIND scouting " + g.RivalName(fw.Owner) + "'s web");
            Seg best = null; float bd = float.MaxValue, along = 0;
            foreach (var s in g.World.Segs)
            {
                if (s.Len < 20) continue;
                float a = M.Clamp(s.Along(fw.Center), s.A + 5, s.B - 5);
                float d = V2.Dist(s.At(a), fw.Center);
                if (d < fw.Radius * 0.5f) continue;                       // don't stand right at the anchors
                if (d < bd) { bd = d; best = s; along = a; }
            }
            if (best != null && bd < 400)
            {
                yield return GoSurf(best, along, 85);
                if (goOk && !sp.Interrupted)
                {
                    FaceToward(fw.Center);
                    float t = 0;
                    while (t < 8)
                    {
                        if (sp.Interrupted) break;
                        ForeignWeb pw; var pt = PilferTarget(out pw);
                        if (pt != null && pw == fw) { Prio = 0; yield return Pilfer(pw, pt); break; }
                        t += g.Dt; yield return null;
                    }
                    if (g.PilferTest && !sp.Interrupted)
                    {
                        // debug: walk out to the hub even with nothing to steal, to exercise trespassing
                        g.PilferTest = false;
                        yield return Trespass(fw, fw.Center, 60);
                        if (goOk) M.Log("reached the hub of " + g.RivalName(fw.Owner) + "'s web");
                        yield return Wait(2);
                        yield return LeaveForeign();
                    }
                }
            }
            scoutCd = g.Time + M.R(90, 200);
            Prio = 0; Mood = "calm";
        }

        ForeignWeb ScoutTarget()
        {
            ForeignWeb best = null; float bd = 1600;
            foreach (var fw in g.Foreign.Values)
            {
                if (fw.Springs.Count < 10 || g.IsKin(fw.Owner)) continue;
                Rival r; if (!g.PilferTest && g.Rivals.TryGetValue(fw.Owner, out r) && g.Time - r.SeenT < 10 && V2.Dist(r.LastPos, fw.Center) < fw.Radius + 60) continue;
                float d = V2.Dist(sp.Pos, fw.Center);
                if (d < bd) { bd = d; best = fw; }
            }
            return best;
        }

        PFly PilferTarget(out ForeignWeb web)
        {
            web = null; PFly best = null; float bd = 1400;
            foreach (var pf in g.PreyMemory.Values)
            {
                if (pf.State != "stuck" || pf.Owner == g.MyId || pf.Web == null || g.IsKin(pf.Owner)) continue;
                ForeignWeb fw; if (!g.Foreign.TryGetValue(pf.Owner + ":" + pf.Web, out fw)) continue;
                Rival r; if (!g.PilferTest && g.Rivals.TryGetValue(pf.Owner, out r) && g.Time - r.SeenT < 8 && V2.Dist(r.LastPos, pf.Pos) < 250) continue;  // owner is home
                float d = V2.Dist(sp.Pos, pf.Pos);
                if (d < bd) { bd = d; best = pf; web = fw; }
            }
            return best;
        }

        IEnumerator Steal(PFly pf)
        {
            State = "steal";
            yield return ClaimFly(pf.Id);
            if (!claimOk) yield break;
            var f = new Fly(); f.NetId = pf.Id; f.P = pf.Pos; f.Carried = true; f.Wrapped = true; f.Taken = true;
            g.Flies.Add(f);
            float t = 0, dur = (float)Rules.EatTime + 0.6f;
            while (t < dur) { sp.HasFocus = true; sp.Focus = f.P; f.Eat = t / dur * 0.9f; t += g.Dt; yield return null; }
            yield return HubMealWait(pf.Id);
            g.Send(new Dictionary<string, object> { { "type", "eat_fly" }, { "fly", pf.Id } });
            f.Dead = true; sp.HasFocus = false;
            M.Log("stole and ate fly " + pf.Id);
        }
    }

    class ShedLeg { public V2 C, Vel; public V2[] Off; public float T, Ang, Spin; public bool Landed; }

    partial class Spider
    {
        public bool Display, Limp, ForceDescend, Frozen, HoldLine; public float LungeT, Flinch, HitFlash; public int LostLegs;
        public List<ShedLeg> Shed = new List<ShedLeg>();

        public void ShedLegNow(Leg L)
        {
            var sl = new ShedLeg();
            var pts = new V2[] { L.Hip, L.Knee, L.Ankle, L.Tip };
            sl.C = (pts[0] + pts[1] + pts[2] + pts[3]) / 4;
            sl.Off = new V2[4]; for (int k = 0; k < 4; k++) sl.Off[k] = pts[k] - sl.C;
            sl.Vel = Vel * 0.3f + new V2(M.R(-50, 50), M.R(-160, -60)); sl.Spin = M.R(-5, 5);
            Shed.Add(sl);
        }

        // A shed leg is a rigid piece: it tumbles down, lands on the first ledge below it and twitches for a while.
        public void UpdateShed(float dt)
        {
            for (int i = Shed.Count - 1; i >= 0; i--)
            {
                var sl = Shed[i]; sl.T += dt;
                if (!sl.Landed)
                {
                    sl.Vel.Y += 900 * dt; sl.Vel *= (1 - 0.6f * dt);
                    float prevB = Bottom(sl);
                    sl.C += sl.Vel * dt; sl.Ang += sl.Spin * dt;
                    float b = Bottom(sl);
                    foreach (var s in G.World.Segs)
                    {
                        if (!s.Hz || s.N.Y > -0.5f) continue;            // only surfaces facing up (window tops, screen bottoms)
                        if (sl.C.X < s.A || sl.C.X > s.B) continue;
                        if (prevB <= s.C + 0.5f && b > s.C) { sl.C.Y -= b - s.C; sl.Landed = true; sl.Vel = new V2(0, 0); sl.Spin = 0; break; }
                    }
                    if (!G.World.InMon(sl.C) && sl.C.Y > G.World.V.B) sl.T = 99;
                }
                if (sl.T > 30) Shed.RemoveAt(i);
            }
        }
        float Bottom(ShedLeg sl) { float b = float.MinValue; foreach (var p in Pts(sl)) b = Math.Max(b, p.Y); return b; }
        V2[] Pts(ShedLeg sl)
        {
            var o = new V2[4]; o[0] = sl.C + sl.Off[0].Rot(sl.Ang);
            for (int k = 1; k < 4; k++)
            {
                float tw = sl.T < 10 ? (float)Math.Sin(sl.T * (22 + k * 5) + k) * 0.35f * (1 - sl.T / 10) * (k - 0.5f) : 0;
                o[k] = o[k - 1] + (sl.Off[k] - sl.Off[k - 1]).Rot(sl.Ang + tw);
            }
            return o;
        }

        public void DrawExtras(Canvas c, uint col, uint halo)
        {
            foreach (var sl in Shed)
            {
                var p = Pts(sl); uint cc = sl.T > 25 ? Canvas.Col((int)(255 * (30 - sl.T) / 5), 150, 150, 150) : col;
                c.Line(p[0], p[1], cc, halo); c.Line(p[1], p[2], cc, halo); c.Line(p[2], p[3], cc, halo);
            }
            if (HitFlash > 0 && !c.Halo)
            {
                float k = HitFlash / 0.35f; uint fc = Canvas.Col((int)(230 * k), 255, 245, 230);
                for (int i = 0; i < 8; i++)
                {
                    V2 d = V2.FromAngle(i * 0.785f + 0.3f);
                    c.Line(Pos + d * ((6 + 6 * (1 - k)) * S), Pos + d * ((10 + 9 * (1 - k)) * S), fc, 0);
                }
            }
        }
    }
}
