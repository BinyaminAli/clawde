// ArenaHub - neutral simulation service for desktop spiders (see PROTOCOL.md).
// Owns: simulation clock, biology (health/stamina/energy/KO), combat & web-cut arbitration, prey (flies),
//       perception (what each spider is allowed to know) and the drawing of free-flying prey.
// It never decides anything on behalf of a spider and never reads a spider's private state.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
#if !MAC
using System.Windows.Forms;
#endif
using SpiderShared;

namespace SpiderArena
{
    class HWeb
    {
        public string Id; public int Owner; public double[][] Nodes = new double[0][];
        public Dictionary<int, int[]> Springs = new Dictionary<int, int[]>(); // sid -> [a, b, kind]
        public int Hub = -1; public double Silk; public int Version; public double Wear;
    }

    class Client
    {
        public int Id; public TcpClient Tcp; public StreamWriter W; public volatile bool Dead;
        public bool Hello; public string Name = "?", Impl = "?"; public object Color;
        public Dictionary<string, object> State; public double StateT = -99;
        public double X, Y, VX, VY, FX = 1, FY;
        public int OnWebOwner = -1; public string OnWeb;
        public double Health = Rules.MaxHealth, Stamina = Rules.MaxStamina, Energy = 80, KoUntil = -1, LastAttack = -99, LastCut = -99, FedOnT = -999, SnackT = -99;
        public Dictionary<string, HWeb> Webs = new Dictionary<string, HWeb>();
        public Dictionary<string, int> KnownWebs = new Dictionary<string, int>();   // "owner:web" -> version last delivered
        public Dictionary<int, string> Sensing = new Dictionary<int, string>();     // peer id -> current sense
        public bool Ko { get { return KoUntil > 0; } }
        public double Speed { get { return Math.Sqrt(VX * VX + VY * VY); } }
    }

    class HFly
    {
        public int Id; public double X, Y, VX, VY, GX, GY, GoalT, Age, StuckT, ClaimT;
        public string Kind = "fly"; public string State = "free"; public int WebOwner = -1; public string Web; public int Spring = -1; public double St; public int Claimant = -1;
        public bool Wrapped, Gone, Lured, Landing; public double NoCatchT, LandT, LandCd, Face = 1, ShuffleT;
        public double Life = 70, Pollen, Load; public int Visit = -1, PolHue = -1, LastFlower = -1, Prev2 = -1, Visits, VisitMax, Hue;   // bees and butterflies   // wrapped prey is dead: it cannot escape, and it falls instead of flying off
    }

#if MAC
    class FlyLayer { public IntPtr Handle; }
#else
    class FlyLayer : Form
    {
        public FlyLayer() { FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Text = "Arena prey"; AutoScaleMode = AutoScaleMode.None; }
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x80 | 0x08000000 | 0x8 | 0x20; return cp; } }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x02E0) return;
            if (m.Msg == 0x0021) { m.Result = (IntPtr)3; return; }
            base.WndProc(ref m);
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }
    }
#endif

    static partial class Hub
    {
        static ConcurrentQueue<KeyValuePair<Client, Dictionary<string, object>>> inbox = new ConcurrentQueue<KeyValuePair<Client, Dictionary<string, object>>>();
        static ConcurrentQueue<Client> joins = new ConcurrentQueue<Client>();
        static List<Client> clients = new List<Client>();
        static List<HFly> flies = new List<HFly>();
        static List<double[]> mons = new List<double[]>();
        static List<double[]> occluders = new List<double[]>();   // window rects, top of z-order first
        static int nextClient = 1, nextFly = 1;
        static double T; static long Tick; static double flyTimer = 4, scanT, webSeeT;
        static Random rng = new Random();
        static double R(double a, double b) { return a + rng.NextDouble() * (b - a); }

        static void Log(string s) { try { File.AppendAllText(Path.Combine(Plat.DataDir, Rules.Port == 47800 ? "arenahub.log" : "arenahub_" + Rules.Port + ".log"), DateTime.Now.ToString("HH:mm:ss ") + s + "\r\n"); } catch { } }

        static double Speed = 1, lastWeatherTest = -99;   // time scale for accelerated testing; every client follows it
#if MAC
        static IntPtr macLayer;
        // macOS: the hub lives on a background thread inside the app; its prey layer is created here, on the main thread
        public static void StartInProcess(string[] args)
        {
            macLayer = MacPlat.CreateOverlay();
            var t = new Thread(delegate () { try { Run(args); } catch (Exception e) { Log("hub: " + e); } });
            t.IsBackground = true; t.Start();
        }
#else
        [STAThread]
        static void Main(string[] args)
        {
            try { if (!Native.SetProcessDpiAwarenessContext(new IntPtr(-4))) Native.SetProcessDPIAware(); } catch { }
            Run(args);
        }
#endif

        static void Run(string[] args)
        {
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "--speed") double.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out Speed);
            Speed = Math.Max(0.25, Math.Min(8, Speed));
            bool created;
            using (var mtx = new Mutex(true, Rules.Port == 47800 ? "SpiderArenaHub_v1" : "SpiderArenaHub_v1_" + Rules.Port, out created))
            {
                if (!created) return;
                TcpListener listener;
                try { listener = new TcpListener(IPAddress.Loopback, Rules.Port); listener.Start(); }
                catch (Exception e) { Log("listen failed: " + e.Message); return; }
                Log("hub up on " + Rules.Port);
                var acc = new Thread(delegate ()
                {
                    while (true)
                    {
                        try
                        {
                            var tc = listener.AcceptTcpClient(); tc.NoDelay = true;
                            var c = new Client(); c.Tcp = tc; c.W = new StreamWriter(tc.GetStream(), new UTF8Encoding(false));
                            joins.Enqueue(c);
                            var rt = new Thread(ReadLoop); rt.IsBackground = true; rt.Start(c);
                        }
                        catch { Thread.Sleep(100); }
                    }
                });
                acc.IsBackground = true; acc.Start();
                Scan();
                SetupLayer();
                try { Loop(); } catch (Exception e) { Log("loop: " + e); }
                SaveGarden();
                Log("hub exiting");
            }
        }

        static void ReadLoop(object o)
        {
            var c = (Client)o;
            try
            {
                var r = new StreamReader(c.Tcp.GetStream(), Encoding.UTF8);
                string line;
                while ((line = r.ReadLine()) != null)
                {
                    var m = J.Parse(line);
                    if (m != null) inbox.Enqueue(new KeyValuePair<Client, Dictionary<string, object>>(c, m));
                }
            }
            catch { }
            c.Dead = true;
        }

        static void Send(Client c, object msg)
        {
            if (c.Dead || !c.Hello) return;
            try { c.W.Write(J.Str(msg)); c.W.Write('\n'); } catch { c.Dead = true; }
        }
        static void Broadcast(object msg, Client except)
        {
            string s = J.Str(msg);
            foreach (var c in clients) if (c != except && c.Hello && !c.Dead) { try { c.W.Write(s); c.W.Write('\n'); } catch { c.Dead = true; } }
        }
        static Client ById(int id) { foreach (var c in clients) if (c.Id == id && c.Hello && !c.Dead) return c; return null; }
        static void Reject(Client c, string type, string why) { Send(c, new Dictionary<string, object> { { "type", "reject" }, { "ref", type }, { "reason", why } }); }

        static void Loop()
        {
            var sw = Stopwatch.StartNew(); double last = 0, idle = 0; bool ever = false;
            while (true)
            {
#if !MAC
                Application.DoEvents();
#endif
                double now = sw.Elapsed.TotalSeconds; double dt = now - last;
                if (dt < 1 / 60.0) { Thread.Sleep(1); continue; }
                if (dt > 0.2) dt = 0.2;
                last = now; double rdt = dt; dt *= Speed; T += dt; Tick++;
                Client j;
                while (joins.TryDequeue(out j)) { j.Id = nextClient++; clients.Add(j); ever = true; }
                KeyValuePair<Client, Dictionary<string, object>> kv;
                while (inbox.TryDequeue(out kv)) { try { Handle(kv.Key, kv.Value); } catch (Exception e) { Log("handle: " + e.Message); } }
                for (int i = clients.Count - 1; i >= 0; i--)
                    if (clients[i].Dead)
                    {
                        var c = clients[i]; clients.RemoveAt(i);
                        try { c.Tcp.Close(); } catch { }
                        foreach (var f in flies) { if (f.WebOwner == c.Id) FreeFly(f); if (f.Claimant == c.Id) f.Claimant = -1; }
                        if (c.Hello) { Broadcast(new Dictionary<string, object> { { "type", "peer_left" }, { "id", c.Id } }, null); Log("left " + c.Id + " " + c.Name); }
                    }
                scanT -= dt; if (scanT <= 0) { scanT = 0.5; Scan(); }
                Biology(dt);
                Flies(dt);
                Fauna(dt);
                Weather(dt);
                Garden(dt);
                webSeeT -= dt; if (webSeeT <= 0) { webSeeT = 0.4; WebVisibility(); }
                if (Tick % 2 == 0) World();
                DrawFlies();
                foreach (var c in clients) if (!c.Dead) try { c.W.Flush(); } catch { c.Dead = true; }
                if (clients.Count == 0) { idle += rdt; if (idle > (ever ? 20 : 60)) return; } else idle = 0;
            }
        }

        // ------------------------------------------------------------ environment (the hub looks at the desktop itself)
        static StringBuilder sb = new StringBuilder(256);
        static List<double[]> tmpOcc, tmpMon, tmpTray, trayRects = new List<double[]>();
        static Native.EnumWindowsProc winCb = OnWin;
        static Native.MonitorEnumProc monCb = OnMon;
        static bool OnMon(IntPtr h, IntPtr dc, ref Native.RECT r, IntPtr d) { tmpMon.Add(new double[] { r.L, r.T, r.R, r.B }); return true; }
        static bool OnWin(IntPtr h, IntPtr l)
        {
            if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) return true;
            int cloaked; if (Native.DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
            sb.Length = 0; Native.GetClassName(h, sb, 256); string cls = sb.ToString();
            bool tray = cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd";
            int ex = Native.GetWindowLong(h, -20);
            if (!tray)
            {
                if ((ex & 0x80) != 0 || (ex & 0x20) != 0) return true;
                if (cls == "Progman" || cls == "WorkerW") return true;
                if (Native.GetWindowTextLength(h) == 0) return true;
            }
            Native.RECT r; if (Native.DwmGetWindowAttribute(h, 9, out r, 16) != 0) Native.GetWindowRect(h, out r);
            if (Native.IsZoomed(h))
            {
                double cx = (r.L + r.R) / 2.0, cy = (r.T + r.B) / 2.0;
                foreach (var m in tmpMon) if (cx >= m[0] && cx < m[2] && cy >= m[1] && cy < m[3]) { r.L = Math.Max(r.L, (int)m[0]); r.T = Math.Max(r.T, (int)m[1]); r.R = Math.Min(r.R, (int)m[2]); r.B = Math.Min(r.B, (int)m[3]); break; }
            }
            if (r.R - r.L < 40 || r.B - r.T < 24) return true;
            var rr = new double[] { r.L, r.T, r.R, r.B }; tmpOcc.Add(rr); if (tray) tmpTray.Add(rr);
            return true;
        }
        static void Scan()
        {
#if MAC
            var ms = MacPlat.Screens(); if (ms.Count > 0) mons = ms;
            var occ = new List<double[]>();
            foreach (var w in MacPlat.Windows()) if (w.R - w.L >= 40 && w.B - w.T >= 24) occ.Add(new double[] { w.L, w.T, w.R, w.B });
            occluders = occ;
#else
            tmpMon = new List<double[]>(); Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, monCb, IntPtr.Zero);
            if (tmpMon.Count > 0) mons = tmpMon;
            tmpOcc = new List<double[]>(); tmpTray = new List<double[]>(); Native.EnumWindows(winCb, IntPtr.Zero); occluders = tmpOcc; trayRects = tmpTray;
#endif
            FindGround();
        }

        // ------------------------------------------------------------ perception
        static bool Inside(double[] r, double x, double y, double m) { return x > r[0] - m && x < r[2] + m && y > r[1] - m && y < r[3] + m; }
        static bool SegHitsRect(double ax, double ay, double bx, double by, double[] r, double shrink)
        {
            double x0 = r[0] + shrink, y0 = r[1] + shrink, x1 = r[2] - shrink, y1 = r[3] - shrink;
            if (x1 <= x0 || y1 <= y0) return false;
            double t0 = 0, t1 = 1, dx = bx - ax, dy = by - ay;
            double[] p = { -dx, dx, -dy, dy }, q = { ax - x0, x1 - ax, ay - y0, y1 - ay };
            for (int i = 0; i < 4; i++)
            {
                if (Math.Abs(p[i]) < 1e-9) { if (q[i] < 0) return false; continue; }
                double t = q[i] / p[i];
                if (p[i] < 0) { if (t > t1) return false; if (t > t0) t0 = t; }
                else { if (t < t0) return false; if (t < t1) t1 = t; }
            }
            return t1 > t0;
        }
        // An opaque window blocks the line between two points unless one of the points is in front of it
        // (a spider standing on a window that overlaps a lower one is in front of the lower one).
        static bool LineOfSight(double ax, double ay, double bx, double by)
        {
            foreach (var r in occluders)
            {
                if (Inside(r, ax, ay, 2) || Inside(r, bx, by, 2)) continue;
                if (SegHitsRect(ax, ay, bx, by, r, 3)) return false;
            }
            return true;
        }
        static bool Sees(Client o, double x, double y, double targetSpeed, double baseRange)
        {
            if (o.State == null || o.Ko) return false;
            double dx = x - o.X, dy = y - o.Y, d = Math.Sqrt(dx * dx + dy * dy);
            if (d <= Rules.FeelRange) return true;
            double range = baseRange;
            if (targetSpeed < Rules.StillSpeed) range *= Rules.StillFactor;
            double fl = Math.Sqrt(o.FX * o.FX + o.FY * o.FY);
            if (fl > 1e-6 && d > 1e-6 && (dx * o.FX + dy * o.FY) / (d * fl) < Math.Cos(Rules.SightHalfAngle * Math.PI / 180)) range *= Rules.SightRearFactor;
            return d <= range && LineOfSight(o.X, o.Y, x, y);
        }
        // How (if at all) observer o currently senses spider t.
        static string Sense(Client o, Client t)
        {
            if (o == t || t.State == null || o.State == null) return null;
            if (o.Ko) return Dist(o.X, o.Y, t.X, t.Y) <= Rules.BodyRadius * 2.5 ? "touch" : null;
            if (Dist(o.X, o.Y, t.X, t.Y) <= Rules.FeelRange) return "touch";
            if (t.OnWebOwner == o.Id && t.OnWeb != null && o.Webs.ContainsKey(t.OnWeb)) return "vibration";       // walking on my silk
            if (o.OnWeb != null && o.OnWebOwner == t.OnWebOwner && o.OnWeb == t.OnWeb && t.Speed > 3) return "vibration"; // same web
            if (Sees(o, t.X, t.Y, t.Speed, Rules.SightRange)) return "sight";
            return null;
        }
        static bool SeesPoint(Client o, double x, double y, double range) { return Sees(o, x, y, 999, range); }
        static bool SeesWeb(Client o, HWeb w)
        {
            if (w.Owner == o.Id) return true;
            if (o.OnWebOwner == w.Owner && o.OnWeb == w.Id) return true;
            int n = w.Nodes.Length; if (n == 0) return false;
            int step = Math.Max(1, n / 20);
            for (int i = 0; i < n; i += step) if (SeesPoint(o, w.Nodes[i][0], w.Nodes[i][1], Rules.WebSightRange)) return true;
            return false;
        }
        static string Key(int owner, string web) { return owner + ":" + web; }
        static void DeliverWeb(Client o, Client owner, HWeb w)
        {
            o.KnownWebs[Key(owner.Id, w.Id)] = w.Version;
            Send(o, PeerWeb(owner, w));
        }
        static void WebVisibility()
        {
            foreach (var o in clients)
            {
                if (!o.Hello || o.State == null) continue;
                foreach (var c in clients)
                {
                    if (c == o || !c.Hello) continue;
                    foreach (var w in c.Webs.Values)
                    {
                        int v; bool known = o.KnownWebs.TryGetValue(Key(c.Id, w.Id), out v);
                        if (known && v == w.Version) continue;
                        if (SeesWeb(o, w)) DeliverWeb(o, c, w);
                    }
                }
            }
        }

        // ------------------------------------------------------------ messages
        static void Handle(Client c, Dictionary<string, object> m)
        {
            string type = J.S(m, "type");
            if (type == "hello")
            {
                c.Hello = true; c.Name = J.S(m, "name") ?? "spider"; c.Impl = J.S(m, "impl") ?? "?"; c.Color = J.Get(m, "color");
                var ml = new List<object>(); foreach (var mm in mons) ml.Add(new int[] { (int)mm[0], (int)mm[1], (int)mm[2], (int)mm[3] });
                Send(c, new Dictionary<string, object> { { "type", "welcome" }, { "proto", Rules.Proto }, { "id", c.Id }, { "t", T }, { "rules", Rules.ToDict() }, { "monitors", ml }, { "timeScale", Speed } });
                foreach (var o in clients)
                {
                    if (o == c || !o.Hello) continue;
                    Send(c, new Dictionary<string, object> { { "type", "peer_join" }, { "id", o.Id }, { "name", o.Name }, { "impl", o.Impl }, { "color", o.Color } });
                }
                Broadcast(new Dictionary<string, object> { { "type", "peer_join" }, { "id", c.Id }, { "name", c.Name }, { "impl", c.Impl }, { "color", c.Color } }, c);
                Log("hello " + c.Id + " " + c.Name + " (" + c.Impl + ")");
                return;
            }
            if (!c.Hello) return;
            switch (type)
            {
                case "env": break; // accepted for compatibility; the hub scans the desktop itself
                case "state":
                    {
                        double x, y;
                        if (J.Vec(J.Get(m, "pos"), out x, out y))
                        {
                            double dtS = T - c.StateT;
                            if (c.State != null && dtS > 0 && dtS < 1 && Dist(x, y, c.X, c.Y) / dtS > Rules.MaxSpeed)
                                c.LastAttack = T + 1.0; // teleport: no attacks for a second
                            c.X = x; c.Y = y;
                        }
                        J.Vec(J.Get(m, "vel"), out c.VX, out c.VY);
                        double fx, fy; if (J.Vec(J.Get(m, "fwd"), out fx, out fy)) { c.FX = fx; c.FY = fy; }
                        var ow = J.A(J.Get(m, "onWeb"));
                        if (ow != null && ow.Length >= 2) { c.OnWebOwner = (int)J.Num(ow[0], -1); c.OnWeb = ow[1] == null ? null : ow[1].ToString(); }
                        else { c.OnWebOwner = -1; c.OnWeb = null; }
                        c.State = m; c.StateT = T;
                        foreach (var o in clients)
                        {
                            if (o == c || !o.Hello) continue;
                            string s = Sense(o, c), prev;
                            o.Sensing.TryGetValue(c.Id, out prev);
                            if (s != null) { var d = PeerState(c); d["sense"] = s; Send(o, d); o.Sensing[c.Id] = s; }
                            else if (prev != null) { o.Sensing.Remove(c.Id); Send(o, new Dictionary<string, object> { { "type", "peer_lost" }, { "id", c.Id }, { "t", T } }); }
                        }
                        break;
                    }
                case "web":
                    {
                        string id = J.S(m, "web"); if (id == null) break;
                        var w = new HWeb(); w.Id = id; w.Owner = c.Id; w.Hub = J.I(m, "hub", -1); w.Wear = Math.Max(0, Math.Min(1, J.D(m, "wear", 0)));
                        var na = J.A(J.Get(m, "nodes")) ?? new object[0];
                        w.Nodes = new double[na.Length][];
                        for (int i = 0; i < na.Length; i++) { double x, y; J.Vec(na[i], out x, out y); w.Nodes[i] = new double[] { x, y }; }
                        var sa = J.A(J.Get(m, "springs")) ?? new object[0];
                        foreach (var so in sa)
                        {
                            var s = J.A(so); if (s == null || s.Length < 4) continue;
                            int sid = (int)J.Num(s[0], -1), a = (int)J.Num(s[1], -1), b = (int)J.Num(s[2], -1), k = (int)J.Num(s[3], 0);
                            if (a < 0 || b < 0 || a >= w.Nodes.Length || b >= w.Nodes.Length) continue;
                            w.Springs[sid] = new int[] { a, b, k };
                            w.Silk += Dist(w.Nodes[a][0], w.Nodes[a][1], w.Nodes[b][0], w.Nodes[b][1]);
                        }
                        HWeb old; double newSilk = 0;
                        bool had = c.Webs.TryGetValue(id, out old);
                        if (had) w.Version = old.Version + 1;
                        foreach (var kv in w.Springs)   // silk costs energy once, when a strand first appears
                            if (!had || !old.Springs.ContainsKey(kv.Key))
                                newSilk += Dist(w.Nodes[kv.Value[0]][0], w.Nodes[kv.Value[0]][1], w.Nodes[kv.Value[1]][0], w.Nodes[kv.Value[1]][1]);
                        c.Energy = Math.Max(0, c.Energy - newSilk * Rules.SilkEnergyPerPx);
                        if (w.Springs.Count == 0) { RemoveWeb(c, id); break; }
                        c.Webs[id] = w;
                        foreach (var f in flies) if (f.WebOwner == c.Id && f.Web == id && !w.Springs.ContainsKey(f.Spring)) FreeFly(f);
                        foreach (var o in clients) if (o != c && o.Hello && o.State != null && SeesWeb(o, w)) DeliverWeb(o, c, w);
                        break;
                    }
                case "web_remove": RemoveWeb(c, J.S(m, "web")); break;
                case "attack": if (J.Get(m, "creature") != null) AttackCreature(c, m); else Attack(c, m); break;
                case "web_cut": Cut(c, m); break;
                case "claim_fly": Claim(c, m); break;
                case "eat_fly": Eat(c, m); break;
                case "eat_snack":   // a small meal the client found for itself (an ant): a third of a fly, at most every few seconds
                    if (T - c.SnackT > 4 && !c.Ko) { c.SnackT = T; c.Energy = Math.Min(Rules.MaxEnergy, c.Energy + Rules.FlyEnergy * 0.35); }
                    break;
                case "release_fly":
                    {
                        var f = FlyById(J.I(m, "fly", -1));
                        if (f != null && f.Claimant == c.Id)
                        {
                            f.Claimant = -1;
                            if (f.Web == null && f.Wrapped) f.Gone = true;
                            else f.State = f.Web != null ? (f.Wrapped ? "wrapped" : "stuck") : "free";
                        }
                        break;
                    }
                case "free_prey":
                    {
                        // the web's owner cuts unwanted prey (a wasp) out of its own web
                        var f = FlyById(J.I(m, "fly", -1));
                        if (f != null && f.WebOwner == c.Id && !f.Wrapped && f.Claimant < 0) { FreeFly(f); f.NoCatchT = 8; Log(c.Name + " cut a " + f.Kind + " loose"); }
                        break;
                    }
                case "wrap_fly":
                    {
                        // prey wrapped and left on the web for later: a larder item that no longer escapes
                        var f = FlyById(J.I(m, "fly", -1));
                        if (f != null && f.Claimant == c.Id && f.Web != null) { f.Wrapped = true; f.Claimant = -1; f.State = "wrapped"; f.StuckT = 0; }
                        break;
                    }
                case "carry_fly":
                    {
                        // cut out of the web and carried in the chelicerae (it follows the claimant from now on)
                        var f = FlyById(J.I(m, "fly", -1));
                        if (f != null && f.Claimant == c.Id) { f.Wrapped = true; f.Web = null; f.WebOwner = -1; f.Spring = -1; f.X = c.X; f.Y = c.Y; }
                        break;
                    }
                case "silk_eaten":
                    {
                        // recycling: an owner eating its own old silk gets part of the protein back
                        string id = J.S(m, "web"); HWeb w;
                        if (id == null || !c.Webs.TryGetValue(id, out w)) break;
                        double px = 0;
                        foreach (var so in J.A(J.Get(m, "springs")) ?? new object[0])
                        {
                            int sid = (int)J.Num(so, -1); int[] sp;
                            if (!w.Springs.TryGetValue(sid, out sp)) continue;
                            px += Dist(w.Nodes[sp[0]][0], w.Nodes[sp[0]][1], w.Nodes[sp[1]][0], w.Nodes[sp[1]][1]);
                            w.Springs.Remove(sid);
                        }
                        c.Energy = Math.Min(Rules.MaxEnergy, c.Energy + px * Rules.SilkEnergyPerPx * Rules.SilkRecycle);
                        break;
                    }
                case "event":
                    foreach (var o in clients)
                    {
                        if (o == c || !o.Hello) continue;
                        string s = Sense(o, c); if (s == null) continue;
                        var d = Copy(m, "peer_event", c.Id); d["sense"] = s; Send(o, d);
                    }
                    break;
                case "feed_on": FeedOn(c, J.I(m, "victim", -1)); break;
                case "spawn_fly": flyTimer = 0; break;
                case "spawn_flies":
                    {
                        int n = Math.Max(1, Math.Min(50, J.I(m, "count", 10))), free = 0;
                        foreach (var f in flies) if (f.State == "free") free++;
                        n = Math.Min(n, 60 - free);                              // a cap so a forgotten stream can't flood the desktop
                        string want = J.S(m, "kind");                            // optional: "gnat", "moth", "wasp", "fly"
                        if (mons.Count > 0) for (int i = 0; i < n; i++) { SpawnFly(0.5); if (want != null && want != "wasp") flies[flies.Count - 1].Kind = want; }
                        if (n > 1) Log("released " + n + " flies");
                    }
                    break;
                case "clock_test": if (T - lastWeatherTest > 2) { lastWeatherTest = T; hourOffset += 6; Log("clock shifted: now " + Math.Round(Hour, 1) + "h"); } break;
                case "weather_set": SetWeather(m); break;
                case "take_litter": TakeLitter(c, m); break;
                case "garden_test":   // testing: shake some leaves down over a stretch of the ground
                    { double gx = J.D(m, "x", 600); int gn = Math.Min(30, J.I(m, "n", 8)); double gy; if (!GroundAt(gx, out gy)) gy = 900;
                      for (int k = 0; k < gn; k++) { int r, g, b; LeafRgb(R(0.8, 1), rng.Next(), out r, out g, out b); Fallen(gx + R(-150, 150), gy - R(150, 300), "leaf", r, g, b, R(0.9, 1.3)); } }
                    break;
                case "weather_test": if (T - lastWeatherTest > 5) { lastWeatherTest = T; weatherT = 0; } break;
                case "spawn_creature": break;   // (the only creature was the spider wasp, removed for good)
                case "ping": Send(c, new Dictionary<string, object> { { "type", "pong" }, { "t", T }, { "echo", J.Get(m, "t") } }); break;
            }
        }

        static Dictionary<string, object> Copy(Dictionary<string, object> m, string type, int id)
        {
            var d = new Dictionary<string, object>(m); d["type"] = type; d["id"] = id; d["t"] = T; return d;
        }
        static Dictionary<string, object> PeerState(Client c)
        {
            var d = Copy(c.State, "peer_state", c.Id); d["name"] = c.Name;
            d["condition"] = Math.Round(c.Health / Rules.MaxHealth * 4) / 4;   // visible injury, coarse
            d["ko"] = c.Ko;
            return d;
        }
        static Dictionary<string, object> PeerWeb(Client c, HWeb w)
        {
            var springs = new List<int[]>();
            foreach (var kv in w.Springs) springs.Add(new int[] { kv.Key, kv.Value[0], kv.Value[1], kv.Value[2] });
            return new Dictionary<string, object> { { "type", "peer_web" }, { "owner", c.Id }, { "web", w.Id }, { "nodes", w.Nodes }, { "springs", springs }, { "hub", w.Hub }, { "t", T } };
        }
        static void RemoveWeb(Client c, string id)
        {
            if (id == null || !c.Webs.Remove(id)) return;
            foreach (var f in flies) if (f.WebOwner == c.Id && f.Web == id) FreeFly(f);
            var msg = new Dictionary<string, object> { { "type", "peer_web_remove" }, { "owner", c.Id }, { "web", id } };
            foreach (var o in clients) if (o.KnownWebs.Remove(Key(c.Id, id))) Send(o, msg);
        }

        static double Dist(double ax, double ay, double bx, double by) { double dx = ax - bx, dy = ay - by; return Math.Sqrt(dx * dx + dy * dy); }
        static double SegDist(double px, double py, double ax, double ay, double bx, double by)
        {
            double abx = bx - ax, aby = by - ay, l2 = abx * abx + aby * aby;
            double t = l2 < 1e-9 ? 0 : Math.Max(0, Math.Min(1, ((px - ax) * abx + (py - ay) * aby) / l2));
            return Dist(px, py, ax + abx * t, ay + aby * t);
        }
        static bool Fresh(Client c) { return c.State != null && T - c.StateT < 1.0; }

        static void Attack(Client c, Dictionary<string, object> m)
        {
            var tgt = ById(J.I(m, "target", -1));
            double power = Math.Max(0, Math.Min(1, J.D(m, "power", 1)));
            if (tgt == null || tgt == c) { Reject(c, "attack", "no target"); return; }
            if (c.Ko) { Reject(c, "attack", "ko"); return; }
            if (tgt.Ko) { Reject(c, "attack", "target ko"); return; }
            if (T - c.LastAttack < Rules.AttackCooldown) { Reject(c, "attack", "cooldown"); return; }
            if (c.Stamina < Rules.AttackStamina * power) { Reject(c, "attack", "stamina"); return; }
            if (!Fresh(c) || !Fresh(tgt)) { Reject(c, "attack", "stale state"); return; }
            double d = Dist(c.X, c.Y, tgt.X, tgt.Y);
            if (d > Rules.AttackReach * 1.15) { Reject(c, "attack", "out of reach"); return; }
            double dmg = Rules.BaseDamage * power * (0.6 + 0.4 * c.Stamina / Rules.MaxStamina);
            c.Stamina -= Rules.AttackStamina * power; c.LastAttack = T;
            tgt.Health -= dmg;
            double nx = tgt.X - c.X, ny = tgt.Y - c.Y, nl = Math.Max(1e-6, Math.Sqrt(nx * nx + ny * ny));
            bool ko = false;
            if (tgt.Health <= 0) { tgt.Health = 0; tgt.KoUntil = T + Rules.KoTime; ko = true; }
            var msg = new Dictionary<string, object> {
                { "type", "damage" }, { "to", tgt.Id }, { "from", c.Id }, { "amount", Math.Round(dmg, 2) },
                { "impulse", J.V(nx / nl * Rules.Knockback * power, ny / nl * Rules.Knockback * power) },
                { "pos", J.V(tgt.X, tgt.Y) }, { "ko", ko }, { "t", T } };
            foreach (var o in clients)
            {
                if (!o.Hello) continue;
                if (o == c || o == tgt || Sense(o, c) != null || Sense(o, tgt) != null)
                {
                    var d2 = new Dictionary<string, object>(msg);
                    if (o == tgt) d2["health"] = Math.Round(tgt.Health, 1);
                    Send(o, d2);
                }
            }
            Log("attack " + c.Name + " -> " + tgt.Name + " " + Math.Round(dmg, 1) + (ko ? " KO" : ""));
        }

        static void Cut(Client c, Dictionary<string, object> m)
        {
            var owner = ById(J.I(m, "owner", -1)); string wid = J.S(m, "web"); int sid = J.I(m, "spring", -1);
            HWeb w; int[] s;
            if (owner == null || wid == null || !owner.Webs.TryGetValue(wid, out w) || !w.Springs.TryGetValue(sid, out s)) { Reject(c, "web_cut", "no such strand"); return; }
            if (c.Ko || !Fresh(c)) { Reject(c, "web_cut", "not able"); return; }
            if (T - c.LastCut < Rules.CutCooldown || c.Stamina < Rules.CutStamina) { Reject(c, "web_cut", "cooldown"); return; }
            var a = w.Nodes[s[0]]; var b = w.Nodes[s[1]];
            if (SegDist(c.X, c.Y, a[0], a[1], b[0], b[1]) > Rules.CutReach * 1.2 + Rules.BodyRadius) { Reject(c, "web_cut", "out of reach"); return; }
            c.LastCut = T; c.Stamina -= Rules.CutStamina;
            w.Springs.Remove(sid); w.Version++;
            foreach (var f in flies) if (f.WebOwner == owner.Id && f.Web == wid && f.Spring == sid) FreeFly(f);
            double mx = (a[0] + b[0]) / 2, my = (a[1] + b[1]) / 2;
            var msg = new Dictionary<string, object> { { "type", "web_damage" }, { "owner", owner.Id }, { "web", wid }, { "spring", sid }, { "pos", J.V(mx, my) }, { "t", T } };
            foreach (var o in clients)
            {
                if (!o.Hello) continue;
                bool feels = o == owner || o == c, sees = o.KnownWebs.ContainsKey(Key(owner.Id, wid)) && SeesPoint(o, mx, my, Rules.SightRange);
                if (!feels && !sees) continue;
                var d = new Dictionary<string, object>(msg);
                // the owner feels the strand go; it learns who did it only if it can sense the cutter
                if (o == c || Sense(o, c) != null) d["by"] = c.Id;
                Send(o, d);
                if (o != owner && o != c) o.KnownWebs[Key(owner.Id, wid)] = -1; // stale: will be re-sent when visible
            }
        }

        static HFly FlyById(int id) { foreach (var f in flies) if (f.Id == id) return f; return null; }

        static void Claim(Client c, Dictionary<string, object> m)
        {
            int id = J.I(m, "fly", -1); var f = FlyById(id);
            bool ok = f != null && f.Claimant < 0 && !c.Ko && Fresh(c) && Dist(c.X, c.Y, f.X, f.Y) <= Rules.ClaimReach * 1.2 + Rules.BodyRadius;
            if (ok) { f.Claimant = c.Id; f.State = "claimed"; f.ClaimT = T; }
            Send(c, new Dictionary<string, object> { { "type", "claim_result" }, { "fly", id }, { "ok", ok } });
        }

        static void Eat(Client c, Dictionary<string, object> m)
        {
            var f = FlyById(J.I(m, "fly", -1));
            if (f == null || f.Claimant != c.Id || T - f.ClaimT < Rules.EatTime * 0.9) { Reject(c, "eat_fly", "not yours yet"); return; }
            flies.Remove(f);
            double gain = Rules.FlyEnergy * PreyMeal(f.Kind);
            c.Energy = Math.Min(Rules.MaxEnergy, c.Energy + gain);
            var msg = new Dictionary<string, object> { { "type", "fly_eaten" }, { "fly", f.Id }, { "by", c.Id }, { "energy", gain } };
            foreach (var o in clients) if (o == c || (o.Hello && f.WebOwner == o.Id) || (o.Hello && Sense(o, c) != null)) Send(o, msg);
        }

        // A spider that has knocked another out may feed on it (house spiders, cellar spiders and jumpers all eat
        // spiders). The victim isn't killed - it's somebody's program - but it stays down a good while longer.
        static void FeedOn(Client c, int victim)
        {
            var v = ById(victim);
            if (v == null || v == c || !v.Ko || c.Ko) { Reject(c, "feed_on", "not down"); return; }
            if (Dist(c.X, c.Y, v.X, v.Y) > Rules.AttackReach * 1.6) { Reject(c, "feed_on", "out of reach"); return; }
            if (T - v.FedOnT < Rules.KoTime * 2) { Reject(c, "feed_on", "already eaten"); return; }
            v.FedOnT = T; v.KoUntil = Math.Max(v.KoUntil, T) + 15;
            double gain = Rules.FlyEnergy * 2.5;
            c.Energy = Math.Min(Rules.MaxEnergy, c.Energy + gain);
            Send(c, new Dictionary<string, object> { { "type", "fed_on" }, { "victim", v.Id }, { "energy", gain } });
            Send(v, new Dictionary<string, object> { { "type", "eaten_by" }, { "by", c.Id } });
            Log(c.Name + " feeds on " + v.Name);
        }

        // ------------------------------------------------------------ biology
        static void Biology(double dt)
        {
            foreach (var c in clients)
            {
                if (!c.Hello) continue;
                if (c.Ko)
                {
                    if (T >= c.KoUntil) { c.KoUntil = -1; c.Health = Rules.KoRecoverHealth; }
                    else continue;
                }
                c.Stamina += Rules.StaminaRegen * dt;
                if (Fresh(c) && c.Speed > Rules.WalkSpeed * 1.9) c.Stamina -= Rules.RushDrain * dt;
                c.Energy -= Rules.EnergyDecay * dt;
                if (c.Energy > 25) c.Health += Rules.HealthRegen * dt;
                if (c.Energy <= 0) { c.Energy = 0; c.Health -= Rules.StarveDamage * dt; if (c.Health <= 0) { c.Health = 0; c.KoUntil = T + Rules.KoTime; } }
                c.Health = Math.Min(Rules.MaxHealth, c.Health);
                c.Stamina = Math.Max(0, Math.Min(Rules.MaxStamina, c.Stamina));
                c.Energy = Math.Min(Rules.MaxEnergy, c.Energy);
            }
        }

        // ------------------------------------------------------------ prey
        static bool InMon(double x, double y) { foreach (var m in mons) if (x >= m[0] && x < m[2] && y >= m[1] && y < m[3]) return true; return false; }

        static void FreeFly(HFly f)
        {
            if (f.Wrapped) { f.Gone = true; return; }
            f.State = "free"; f.Web = null; f.WebOwner = -1; f.Spring = -1; f.Claimant = -1; f.VY = -100; f.StuckT = 0;
            // a fly that tore free bolts away from the web and cannot blunder straight back in
            f.NoCatchT = 5; f.VX = R(-1, 1) * 150; f.GoalT = 4;
            if (mons.Count > 0) { var m = mons[rng.Next(mons.Count)]; OpenSpot(m, out f.GX, out f.GY); }
        }

        // a perch is the top edge of a window (or the taskbar) that is not covered by a window above it
        static bool PerchOk(double x, double y)
        {
            for (int i = 0; i < occluders.Count; i++)
            {
                var r = occluders[i];
                if (x < r[0] + 6 || x > r[2] - 6 || Math.Abs(r[1] - (y + 2)) > 3) continue;
                bool covered = false;
                for (int j = 0; j < i; j++) if (Inside(occluders[j], x, y, 1)) { covered = true; break; }
                return !covered && InMon(x, y);
            }
            return false;
        }
        static void PickPerch(HFly f)
        {
            // flies settle where they settle - but a sunny window edge near a spider out on the prowl is as likely a
            // spot as any, and that's where the stalk-and-pounce happens: most landings pick a perch in sight of one
            var prowl = new List<Client>();
            foreach (var c in clients) if (c.Hello && Fresh(c) && !c.Ko && c.OnWeb == null) prowl.Add(c);
            if (prowl.Count > 0 && rng.NextDouble() < 0.6)
            {
                var c = prowl[rng.Next(prowl.Count)];
                for (int tries = 0; tries < 12 && occluders.Count > 0; tries++)
                {
                    var r = occluders[rng.Next(occluders.Count)];
                    if (r[2] - r[0] < 60) continue;
                    double x = Math.Max(r[0] + 15, Math.Min(r[2] - 15, c.X + R(-380, 380))), y = r[1] - 2;
                    double d = Dist(x, y, c.X, c.Y);
                    if (d < 110 || d > 400 || !PerchOk(x, y) || Dist(x, y, f.X, f.Y) > 1400) continue;
                    f.GX = x; f.GY = y; f.GoalT = 10; f.Landing = true; return;
                }
            }
            for (int tries = 0; tries < 6 && occluders.Count > 0; tries++)
            {
                var r = occluders[rng.Next(occluders.Count)];
                if (r[2] - r[0] < 80) continue;
                double x = R(r[0] + 20, r[2] - 20), y = r[1] - 2;
                if (!PerchOk(x, y) || Dist(x, y, f.X, f.Y) > 900) continue;
                f.GX = x; f.GY = y; f.GoalT = 8; f.Landing = true; return;
            }
        }
        static int landLog;
        static void TakeOff(HFly f)
        {
            f.State = "free"; f.VX = f.Face * R(60, 140); f.VY = -R(120, 200); f.GoalT = 0; f.LandCd = R(2, 4);
            f.GX = f.X + f.Face * 200; f.GY = f.Y - 150;
        }

        static bool SegInt(double p1x, double p1y, double p2x, double p2y, double q1x, double q1y, double q2x, double q2y, out double u)
        {
            double rx = p2x - p1x, ry = p2y - p1y, sx = q2x - q1x, sy = q2y - q1y;
            double den = rx * sy - ry * sx; u = 0;
            if (Math.Abs(den) < 1e-9) return false;
            double qpx = q1x - p1x, qpy = q1y - p1y;
            double t = (qpx * sy - qpy * sx) / den; u = (qpx * ry - qpy * rx) / den;
            return t >= 0 && t <= 1 && u >= 0 && u <= 1;
        }

        // what blunders past: flies and gnats by day (now and then a wasp), mostly moths after dark
        static string PickKind()
        {
            double r = rng.NextDouble();
            if (Light < 0.35) return r < 0.75 ? "moth" : r < 0.9 ? "gnat" : "fly";
            if (Hour > 17 && Temp > 0.5) return r < 0.45 ? "moth" : r < 0.75 ? "gnat" : "fly";   // warm evenings bring the moths out
            return r < 0.7 ? "fly" : r < 0.88 ? "gnat" : "moth";   // (no wasps: removed for good)
        }
        public static double PreyMeal(string kind) { return kind == "bee" ? 1.2 : kind == "butterfly" ? 0.9 : kind == "moth" ? 1.4 : kind == "gnat" ? 0.4 : kind == "wasp" ? 1.6 : 1; }

        // Flies keep to the open air between windows - that's where webs are strung and where a jumping spider on a
        // window edge can reach them. A window that fills (nearly) its whole screen is ignored: there's no open air
        // left, so they fly over it as before.
        static bool Floating(double[] r)
        {
            foreach (var m in mons)
                if (r[0] < m[2] && r[2] > m[0] && r[1] < m[3] && r[3] > m[1])
                    return (r[2] - r[0]) * (r[3] - r[1]) < 0.85 * (m[2] - m[0]) * (m[3] - m[1]);
            return true;
        }
        static double[] OverWindow(double x, double y)
        {
            foreach (var r in occluders) if (Inside(r, x, y, 0) && r[3] - r[1] > 60 && Floating(r)) return r;
            return null;
        }
        static void OpenSpot(double[] m, out double x, out double y)
        {
            x = R(m[0] + 30, m[2] - 30); y = R(m[1] + 30, m[3] - 80);
            for (int t = 0; t < 16 && OverWindow(x, y) != null; t++) { x = R(m[0] + 30, m[2] - 30); y = R(m[1] + 30, m[3] - 80); }
        }
        static void SpawnFly(double lured)
        {
            var m = mons[rng.Next(mons.Count)];
            var f = new HFly(); f.Id = nextFly++;
            f.Lured = rng.NextDouble() < lured;                                   // some insects are drawn to the glint of silk
            f.Kind = PickKind();
            f.X = R(m[0] + 20, m[2] - 20); f.Y = m[1] + 3;
            if (rng.Next(2) == 0) { f.X = rng.Next(2) == 0 ? m[0] + 3 : m[2] - 4; f.Y = R(m[1] + 20, m[3] - 80); }
            double cx = (m[0] + m[2]) / 2 - f.X, cy = (m[1] + m[3]) / 2 - f.Y, cl = Math.Max(1, Math.Sqrt(cx * cx + cy * cy));
            f.VX = cx / cl * 100; f.VY = cy / cl * 100;
            flies.Add(f);
        }

        // the hand: flies shy away from the mouse pointer, so they can be herded toward a web
        static double curX = -1e6, curY = -1e6, curSpeed;
        static void ReadCursor(double dt)
        {
            double x, y;
#if MAC
            MacPlat.Cursor(out x, out y);
#else
            Native.POINT p; Native.GetCursorPos(out p); x = p.X; y = p.Y;
#endif
            if (dt > 0 && curX > -1e5) curSpeed = curSpeed * 0.7 + 0.3 * Math.Sqrt((x - curX) * (x - curX) + (y - curY) * (y - curY)) / Math.Max(dt, 1e-3);
            curX = x; curY = y;
        }

        static void Flies(double dt)
        {
            if (mons.Count == 0) return;
            ReadCursor(dt / Math.Max(0.01, Speed));
            flyTimer -= dt;
            int freeCount = 0; foreach (var f in flies) if ((f.State == "free" || f.State == "landed") && !IsPol(f)) freeCount++;
            if (flyTimer <= 0 && clients.Count > 0 && rng.NextDouble() > rain * 0.85)
            {
                flyTimer = R(Rules.FlySpawnMin, Rules.FlySpawnMax) * (Temp < 0.3 ? 1.8 : Temp > 0.6 ? 0.75 : 1);   // insects are sluggish in the cold
                if (freeCount < Rules.MaxFlies) SpawnFly(0.2);
            }
            for (int i = flies.Count - 1; i >= 0; i--)
            {
                var f = flies[i]; f.Age += dt;
                if (f.Gone) { flies.RemoveAt(i); Broadcast(new Dictionary<string, object> { { "type", "fly_gone" }, { "fly", f.Id } }, null); continue; }
                if (f.State == "free")
                {
                    f.GoalT -= dt;
                    if (IsPol(f))
                    {
                        // bees and butterflies go from flower to flower
                        var vp = f.Visit >= 0 ? PlantById(f.Visit) : null;
                        if (vp != null && (vp.Stage != "bloom" || !vp.Here)) { f.Visit = -1; vp = null; f.GoalT = 0; }
                        if (vp != null) { f.GX = vp.HX; f.GY = vp.HY - 3; }
                        if (f.GoalT <= 0 || (vp == null && Dist(f.X, f.Y, f.GX, f.GY) < 20)) PolGoal(f);
                        if (vp != null && Dist(f.X, f.Y, f.GX, f.GY) < 5)
                        {
                            f.State = "visit"; f.LandT = f.Kind == "bee" ? R(2.5, 6) : R(4, 10); f.Face = f.VX >= 0 ? 1 : -1;
                            continue;
                        }
                    }
                    else if (f.GoalT <= 0 || (!f.Landing && Dist(f.X, f.Y, f.GX, f.GY) < 20))
                    {
                        f.GoalT = R(1, 3);
                        var hubs = new List<double[]>();
                        foreach (var c in clients) foreach (var w in c.Webs.Values) if (w.Hub >= 0 && w.Hub < w.Nodes.Length) hubs.Add(w.Nodes[w.Hub]);
                        if (hubs.Count > 0 && f.Lured && rng.NextDouble() < 0.35) { var h = hubs[rng.Next(hubs.Count)]; f.GX = h[0] + R(-90, 90); f.GY = h[1] + R(-90, 90); }
                        else { var m = mons[rng.Next(mons.Count)]; OpenSpot(m, out f.GX, out f.GY); }
                        f.Landing = false; f.LandCd -= 1;
                        if (f.Age < f.Life + 5 && f.LandCd <= 0 && rain < 0.3 && f.Kind != "wasp" && rng.NextDouble() < (f.Kind == "moth" ? 0.25 : f.Kind == "gnat" ? 0.22 : 0.55)) PickPerch(f);   // flies settle often
                        if (f.Age > f.Life) { f.GX = f.X; f.GY = -5000; f.Landing = false; }
                    }
                    if (f.Landing && Dist(f.X, f.Y, f.GX, f.GY) < 16 && PerchOk(f.GX, f.GY))
                    {
                        // touches down on the edge: wings folded, it will groom and wander a little
                        f.State = "landed"; f.X = f.GX; f.Y = f.GY; f.Face = f.VX >= 0 ? 1 : -1; f.VX = 0; f.VY = 0;
                        f.LandT = R(15, 40); f.ShuffleT = R(1, 3); f.Landing = false;
                        if (landLog++ < 200) Log("fly " + f.Id + " landed at " + (int)f.X + "," + (int)f.Y);
                        continue;
                    }
                    double dx = f.GX - f.X, dy = f.GY - f.Y, dl = Math.Max(1e-6, Math.Sqrt(dx * dx + dy * dy));
                    double k = Math.Min(1, dt * 2.5);
                    bool moth = f.Kind == "moth";
                    double cruise = moth ? 85 : 120, jit = moth ? 1500 : 900, vmax = moth ? 150 : 190;   // moths flutter: slow, erratic
                    if (f.Kind == "gnat") { cruise = 70; jit = 2200; vmax = 130; }       // gnats: tiny, dancing, going nowhere fast
                    else if (f.Kind == "bee") { cruise = 120; jit = 700; vmax = 190; }   // bees: busy, direct, a little wobble
                    else if (f.Kind == "butterfly") { cruise = 65; jit = 1500; vmax = 125; f.VY += Math.Sin(T * 8 + f.Id) * 380 * dt; }   // butterflies: a lazy, bobbing flight
                    else if (f.Kind == "wasp") { cruise = 150; jit = 500; vmax = 230; }  // wasps: purposeful and quick
                    if (f.Landing && dl < 70) { cruise *= Math.Max(0.3, dl / 70); jit *= 0.25; }   // slows and steadies to touch down
                    if (f.Visit >= 0 && dl < 60) { cruise *= Math.Max(0.25, dl / 60); jit *= 0.2; }   // hovers in to the flower
                    f.VX += (dx / dl * cruise - f.VX) * k + R(-1, 1) * jit * dt;
                    f.VY += (dy / dl * cruise - f.VY) * k + R(-1, 1) * jit * dt;
                    // drifted in over a window: veer back out the nearest side (not while settling on its edge)
                    var ow = f.Landing || (f.Visit >= 0 && dl < 150) ? null : OverWindow(f.X, f.Y);
                    if (ow != null)
                    {
                        double el = f.X - ow[0], er = ow[2] - f.X, et = f.Y - ow[1], eb = ow[3] - f.Y, em = Math.Min(Math.Min(el, er), Math.Min(et, eb));
                        double ex = em == el ? -1 : em == er ? 1 : 0, ey = ex != 0 ? 0 : em == et ? -1 : 1;
                        f.VX += ex * 700 * dt; f.VY += ey * 700 * dt;
                    }
                    double cdx = f.X - curX, cdy = f.Y - curY, cd = Math.Sqrt(cdx * cdx + cdy * cdy);
                    if (cd < Rules.FlyShyRadius && cd > 0.5)
                    {
                        double push = (1 - cd / Rules.FlyShyRadius) * (0.5 + Math.Min(1.0, curSpeed / 500));
                        f.VX += cdx / cd * push * 1600 * dt; f.VY += cdy / cd * push * 1600 * dt;
                        if (cd < Rules.FlyShyRadius * 0.6) { f.GX = f.X + cdx / cd * 220; f.GY = f.Y + cdy / cd * 220; f.GoalT = 0.7; }   // keeps fleeing that way
                        vmax *= 1.7;
                    }
                    double sp = Math.Sqrt(f.VX * f.VX + f.VY * f.VY); if (sp > vmax) { f.VX *= vmax / sp; f.VY *= vmax / sp; }
                    double px = f.X, py = f.Y;
                    f.X += f.VX * dt; f.Y += f.VY * dt;
                    if (!InMon(f.X, f.Y))
                    {
                        if (f.Age > f.Life || (IsPol(f) && f.GoalT > 50)) { flies.RemoveAt(i); Broadcast(new Dictionary<string, object> { { "type", "fly_gone" }, { "fly", f.Id } }, null); continue; }
                        f.X = px; f.Y = py; f.VX = -f.VX * 0.5; f.VY = -f.VY * 0.5; f.GoalT = 0;
                    }
                    // capture by any published web (identical rule for every owner)
                    bool caught = false;
                    if (f.NoCatchT > 0) { f.NoCatchT -= dt; caught = true; }
                    foreach (var c in clients)
                    {
                        if (caught) break;
                        foreach (var w in c.Webs.Values)
                        {
                            foreach (var kv in w.Springs)
                            {
                                int kind = kv.Value[2]; if (kind == 3) continue;
                                var a = w.Nodes[kv.Value[0]]; var b = w.Nodes[kv.Value[1]]; double u;
                                if (!SegInt(px, py, f.X, f.Y, a[0], a[1], b[0], b[1], out u)) continue;
                                double stick = kind == 2 ? 1 - 0.65 * w.Wear : kind == 1 ? 0.55 : 0.25;   // old, dusty silk holds less
                                if (rng.NextDouble() > stick) continue;
                                f.State = "stuck"; f.WebOwner = c.Id; f.Web = w.Id; f.Spring = kv.Key; f.St = u; f.StuckT = 0;
                                var msg = new Dictionary<string, object> { { "type", "fly_caught" }, { "fly", f.Id }, { "owner", c.Id }, { "web", w.Id }, { "spring", kv.Key }, { "st", Math.Round(u, 3) }, { "pos", J.V(f.X, f.Y) } };
                                foreach (var o in clients) if (o == c || (o.Hello && SeesPoint(o, f.X, f.Y, Rules.FlySightRange))) Send(o, msg);
                                caught = true; break;
                            }
                            if (caught) break;
                        }
                        if (caught) break;
                    }
                }
                else if (f.State == "visit") PolVisit(f, dt);
                else if (f.State == "landed")
                {
                    f.LandT -= dt; f.ShuffleT -= dt;
                    if (f.ShuffleT <= 0) { f.ShuffleT = R(1.5, 5); if (rng.NextDouble() < 0.5) f.Face = -f.Face; else { double nx = f.X + f.Face * R(4, 18); if (PerchOk(nx, f.Y)) f.X = nx; } }
                    string why = null;
                    if (f.LandT <= 0) why = "bored";
                    else if (!PerchOk(f.X, f.Y)) why = "perch gone";
                    else if (Dist(f.X, f.Y, curX, curY) < 90 && curSpeed > 30) why = "hand";
                    else
                    {
                        // a fly's eyes are tuned to motion: a slow creep goes unnoticed, a rush does not
                        foreach (var c in clients)
                        {
                            if (!c.Hello || !Fresh(c)) continue;
                            double d = Dist(f.X, f.Y, c.X, c.Y), v = c.Speed;
                            double p = 0;
                            if (d < 140 && v > 45) p = 1.2;
                            if (d < 60 && v > 25) p = 2.5;
                            if (d < 22) p = 0.6;                          // already in reach: too late for most
                            if (p > 0 && rng.NextDouble() < p * dt) { why = "spider"; break; }
                        }
                    }
                    if (why != null) { TakeOff(f); if (landLog < 200) Log("fly " + f.Id + " took off (" + why + ")"); }
                }
                else
                {
                    var owner = ById(f.WebOwner);
                    HWeb w; int[] s;
                    if (f.Web != null && owner != null && owner.Webs.TryGetValue(f.Web, out w) && w.Springs.TryGetValue(f.Spring, out s))
                    {
                        var a = w.Nodes[s[0]]; var b = w.Nodes[s[1]];
                        f.X = a[0] + (b[0] - a[0]) * f.St; f.Y = a[1] + (b[1] - a[1]) * f.St;
                    }
                    else if (f.Web != null) { FreeFly(f); continue; }
                    if (f.State == "stuck") { f.StuckT += dt; if (f.StuckT > Rules.FlyEscapeTime * (f.Kind == "wasp" ? 0.5 : f.Kind == "bee" ? 0.7 : f.Kind == "moth" || f.Kind == "butterfly" ? 0.85 : f.Kind == "gnat" ? 1.5 : 1)) FreeFly(f); }
                    if (f.State == "claimed")
                    {
                        var cl = ById(f.Claimant);
                        if (f.Web == null && cl != null) { f.X = cl.X; f.Y = cl.Y; }
                        if (T - f.ClaimT > 40 || cl == null)
                        {
                            f.Claimant = -1;
                            if (f.Web == null && f.Wrapped) f.Gone = true;
                            else f.State = f.Web != null ? (f.Wrapped ? "wrapped" : "stuck") : "free";
                        }
                    }
                }
            }
        }

        // Each spider receives its own condition, the names of the other spiders, and only the prey it can sense.
        static void World()
        {
            foreach (var o in clients)
            {
                if (!o.Hello || o.Dead) continue;
                var sp = new List<object>();
                foreach (var c in clients)
                {
                    if (!c.Hello || c.Dead) continue;
                    var d = new Dictionary<string, object> { { "id", c.Id }, { "name", c.Name }, { "impl", c.Impl } };
                    if (c == o) { d["health"] = Math.Round(c.Health, 1); d["stamina"] = Math.Round(c.Stamina, 1); d["energy"] = Math.Round(c.Energy, 1); d["ko"] = c.Ko; }
                    sp.Add(d);
                }
                var fl = new List<object>();
                foreach (var f in flies)
                {
                    string sense = null;
                    if (f.Claimant == o.Id) sense = "held";
                    else if (f.WebOwner == o.Id) sense = "vibration";
                    else if (Sees(o, f.X, f.Y, f.State == "free" || f.State == "landed" || f.State == "visit" ? 120 : (f.State == "stuck" ? 30 : 0), f.State == "landed" ? Rules.FlySightRange * 1.5 : Rules.FlySightRange)) sense = "sight";
                    if (sense == null) continue;
                    var d = new Dictionary<string, object> { { "id", f.Id }, { "kind", f.Kind }, { "pos", J.V(f.X, f.Y) }, { "vel", J.V(f.VX, f.VY) }, { "state", f.State == "visit" ? "free" : f.State }, { "sense", sense } };
                    if (f.Web != null) { d["owner"] = f.WebOwner; d["web"] = f.Web; d["spring"] = f.Spring; d["st"] = Math.Round(f.St, 3); }
                    if (f.Claimant >= 0) d["claimant"] = f.Claimant;
                    fl.Add(d);
                }
                Send(o, new Dictionary<string, object> { { "type", "world" }, { "t", Math.Round(T, 3) }, { "tick", Tick }, { "spiders", sp }, { "flies", fl }, { "creatures", CreaturesFor(o) }, { "weather", WeatherMsg() } });
            }
        }

        // ------------------------------------------------------------ neutral rendering of free-flying prey
        static FlyLayer layer; static Canvas cv; static double lmL, lmT, lmR, lmB;
        static uint cMoth = Canvas.Col(255, 110, 92, 70), cMothWing = Canvas.Col(230, 205, 190, 160), cFly = Canvas.Col(255, 24, 24, 24), cWasp = Canvas.Col(255, 225, 180, 30), cGnat = Canvas.Col(255, 60, 60, 52), cWing = Canvas.Col(150, 200, 212, 232), cHalo = Canvas.Col(115, 255, 255, 255);
        static void SetupLayer()
        {
            layer = new FlyLayer(); cv = new Canvas();
#if MAC
            layer.Handle = macLayer;
            FitLayer();
#else
            FitLayer();
            layer.Show();
#endif
        }
        static void FitLayer()
        {
            double l = 1e9, t = 1e9, r = -1e9, b = -1e9;
            foreach (var m in mons) { l = Math.Min(l, m[0]); t = Math.Min(t, m[1]); r = Math.Max(r, m[2]); b = Math.Max(b, m[3]); }
            if (l == lmL && t == lmT && r == lmR && b == lmB) return;
            lmL = l; lmT = t; lmR = r; lmB = b;
            cv.Create((int)l, (int)t, (int)(r - l), (int)(b - t));
#if MAC
            MacPlat.SetFrame(layer.Handle, l, t, r, b);
#else
            Native.SetWindowPos(layer.Handle, new IntPtr(-1), (int)l, (int)t, (int)(r - l), (int)(b - t), 0x0010);
#endif
        }
        static void DrawFlies()
        {
            if (layer == null) return;
            FitLayer();
            cv.BeginFrame();
            DrawGarden();
            float s = 1.1f;
            for (int pass = 0; pass < 2; pass++)
            {
                cv.Halo = pass == 0;
                foreach (var f in flies)
                {
                    if (f.State != "free" && f.State != "landed" && f.State != "visit") continue;   // stuck prey is drawn by the web owner, held prey by its claimant
                    if (IsPol(f)) { DrawPollinator(f, s); continue; }
                    V2 p = new V2((float)f.X, (float)f.Y), dir = new V2((float)f.VX, (float)f.VY).Norm();
                    if (dir.Len2 < 0.5f) dir = new V2((float)f.Face, 0);
                    if (f.State == "landed")
                    {
                        // sitting on the edge: body level, wings folded back over the abdomen, rubbing its legs now and then
                        V2 lp = p + new V2(0, -1.2f * s); V2 ld = new V2((float)f.Face, 0);
                        bool m = f.Kind == "moth";
                        cv.Ellipse(lp - ld * (0.5f * s), ld, new V2(0, 1), (m ? 3.2f : 2.4f) * s, (m ? 1.4f : 1.5f) * s, 8, m ? cMoth : cFly, cHalo);
                        cv.Dot(lp + ld * ((m ? 3.2f : 2.6f) * s), m ? cMoth : cFly, cHalo);
                        if (!cv.Halo)
                        {
                            uint wc = m ? cMothWing : cWing;
                            cv.Line(lp, lp - ld * (5 * s) + new V2(0, -1.4f * s), wc, 0);
                            if (m) cv.Line(lp, lp - ld * (5 * s) + new V2(0, 0.6f * s), wc, 0);
                            if (((int)(T * 3 + f.Id)) % 5 == 0) cv.Line(lp + ld * (2 * s), lp + ld * (4.5f * s) + new V2(0, (Tick & 2) == 0 ? -1 : 1) * s, cFly, 0);
                        }
                        continue;
                    }
                    V2 pr = dir.Right();
                    if (f.Kind == "gnat")
                    {
                        cv.Dot(p, cGnat, cHalo);
                        if (!cv.Halo) { float wa = (Tick & 1) == 0 ? 0.8f : 1.6f; cv.Line(p, p + (-dir).Rot(wa) * (2.2f * s), cWing, 0); cv.Line(p, p + (-dir).Rot(-wa) * (2.2f * s), cWing, 0); }
                        continue;
                    }
                    if (f.Kind == "wasp")
                    {
                        // yellow and black, narrow-waisted, legs dangling
                        cv.Ellipse(p - dir * (2.2f * s), dir, pr, 2.8f * s, 1.5f * s, 8, cWasp, cHalo);
                        cv.Ellipse(p + dir * (1.4f * s), dir, pr, 1.3f * s, 1.1f * s, 6, cFly, cHalo);
                        cv.Dot(p + dir * (3f * s), cWasp, cHalo);
                        if (!cv.Halo)
                        {
                            cv.Line(p - dir * (1.6f * s) + pr * (1.4f * s), p - dir * (1.6f * s) - pr * (1.4f * s), cFly, 0);
                            cv.Line(p - dir * (3f * s) + pr * (1.1f * s), p - dir * (3f * s) - pr * (1.1f * s), cFly, 0);
                            float wa = (Tick & 1) == 0 ? 0.6f : 1.3f;
                            cv.Line(p + dir * (1f * s), p + dir * (1f * s) + (-dir).Rot(wa) * (5f * s), cWing, 0);
                            cv.Line(p + dir * (1f * s), p + dir * (1f * s) + (-dir).Rot(-wa) * (5f * s), cWing, 0);
                        }
                        continue;
                    }
                    if (f.Kind == "moth")
                    {
                        // soft, broad-winged moth: wings open and close slowly
                        float open = 0.5f + 0.5f * (float)Math.Sin(T * 14 + f.Id);
                        V2 up = pr.Y > 0 ? -pr : pr;
                        cv.Ellipse(p, dir, up, 3.2f * s, 1.4f * s, 8, cMoth, cHalo);
                        for (int sd = -1; sd <= 1; sd += 2)
                        {
                            V2 tip = p + up * (sd * (2 + 5 * open) * s) - dir * (1.5f * s);
                            V2 back = p - dir * (4.5f * s) + up * (sd * (1 + 3 * open) * s);
                            cv.Line(p + dir * (1.5f * s), tip, cMothWing, cv.Halo ? cHalo : 0); cv.Line(tip, back, cMothWing, cv.Halo ? cHalo : 0); cv.Line(back, p - dir * (1 * s), cMothWing, 0);
                        }
                        continue;
                    }
                    cv.Ellipse(p - dir * (0.5f * s), dir, pr, 2.4f * s, 1.5f * s, 8, cFly, cHalo);
                    cv.Dot(p + dir * (2.6f * s), cFly, cHalo);
                    if (!cv.Halo)
                    {
                        float wa = (Tick & 1) == 0 ? 0.7f : 1.5f;
                        cv.Line(p, p + (-dir).Rot(wa) * (4.5f * s), cWing, 0);
                        cv.Line(p, p + (-dir).Rot(-wa) * (4.5f * s), cWing, 0);
                    }
                }
            }
            DrawWeather();
            DrawFauna();
            cv.Halo = false;
            cv.Present(layer.Handle);
        }
    }
}
