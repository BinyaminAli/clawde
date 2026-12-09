// Clawde - a physics based wireframe desktop spider (Claude's entry in the iBug arena).
// Single file, C# 5, builds with the csc.exe that ships with Windows (.NET Framework 4.x).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
#if !MAC
using System.Drawing;
#endif
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
#if !MAC
using System.Windows.Forms;
#endif
using SpiderShared;

namespace DeskSpider
{
    static class M
    {
        public static Random Rng = new Random();
        public static float R(float a, float b) { return a + (float)Rng.NextDouble() * (b - a); }
        public static bool Chance(float p) { return Rng.NextDouble() < p; }
        public static float Clamp(float v, float a, float b) { return v < a ? a : (v > b ? b : v); }
        public static float Lerp(float a, float b, float t) { return a + (b - a) * t; }
        public static float Smooth(float t) { t = Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
        public static float WrapPi(float a)
        {
            while (a > Math.PI) a -= (float)(2 * Math.PI);
            while (a < -Math.PI) a += (float)(2 * Math.PI);
            return a;
        }
        public static float SegDist(V2 p, V2 a, V2 b, out float t)
        {
            V2 ab = b - a; float l2 = ab.Len2;
            t = l2 < 1e-6f ? 0 : Clamp(V2.Dot(p - a, ab) / l2, 0, 1);
            return V2.Dist(p, a + ab * t);
        }
        public static bool SegInt(V2 p1, V2 p2, V2 q1, V2 q2, out float t, out float u)
        {
            V2 r = p2 - p1, s = q2 - q1; float den = V2.Cross(r, s);
            t = 0; u = 0;
            if (Math.Abs(den) < 1e-9f) return false;
            V2 qp = q1 - p1;
            t = V2.Cross(qp, s) / den; u = V2.Cross(qp, r) / den;
            return t >= 0 && t <= 1 && u >= 0 && u <= 1;
        }
        public static string LogName = "clawde.log";
        public static void Log(string s)
        {
            try { File.AppendAllText(Path.Combine(Plat.DataDir, LogName), DateTime.Now.ToString("HH:mm:ss ") + s + "\r\n"); } catch { }
        }
    }

    // ------------------------------------------------------------------ world: monitors, windows, walkable edges
    struct RC
    {
        public int L, T, R, B;
        public RC(int l, int t, int r, int b) { L = l; T = t; R = r; B = b; }
        public bool Contains(float x, float y) { return x >= L && x < R && y >= T && y < B; }
    }
    class Win { public IntPtr H; public RC R; public string Cls; }

    // Axis aligned walkable edge. Hz: y=C, x in [A,B]; else x=C, y in [A,B]. N points to the side the spider stands on.
    class Seg
    {
        public bool Hz; public int C, A, B; public V2 N; public IntPtr Hwnd; public int Side;
        public V2 At(float s) { return Hz ? new V2(s, C) : new V2(C, s); }
        public float Along(V2 p) { return Hz ? p.X : p.Y; }
        public float Off(V2 p) { return Hz ? (p.Y - C) * N.Y : (p.X - C) * N.X; }
        public float Len { get { return B - A; } }
        public bool Same(IntPtr h, int side, V2 p)
        {
            if (Hwnd != h || Side != side) return false;
            float off = Hz ? p.Y - C : p.X - C;
            if (Math.Abs(off) > 1.5f) return false;
            float s = Along(p);
            return s >= A - 1.5f && s <= B + 1.5f;
        }
    }

    class World
    {
        public List<RC> Mons = new List<RC>();
        public RC V;
        public List<Win> Wins = new List<Win>();
        public Dictionary<IntPtr, Win> Cur = new Dictionary<IntPtr, Win>(), Prev = new Dictionary<IntPtr, Win>();
        public List<Seg> Segs = new List<Seg>();
        public IntPtr Self;
        Native.EnumWindowsProc enumCb; Native.MonitorEnumProc monCb;
        StringBuilder sb = new StringBuilder(256);
        List<Win> tmp = new List<Win>();

        public World() { enumCb = OnWin; monCb = OnMon; }

        bool OnMon(IntPtr h, IntPtr dc, ref Native.RECT r, IntPtr d) { Mons.Add(new RC(r.L, r.T, r.R, r.B)); return true; }

        public bool ScanMonitors()
        {
            RC old = V;
            Mons.Clear();
#if MAC
            foreach (var m in MacPlat.Screens()) Mons.Add(new RC((int)m[0], (int)m[1], (int)m[2], (int)m[3]));
            if (Mons.Count == 0) Mons.Add(new RC(0, 0, 1440, 900));
#else
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, monCb, IntPtr.Zero);
            if (Mons.Count == 0) Mons.Add(new RC(0, 0, Screen.PrimaryScreen.Bounds.Width, Screen.PrimaryScreen.Bounds.Height));
#endif
            int l = int.MaxValue, t = int.MaxValue, r = int.MinValue, b = int.MinValue;
            foreach (var m in Mons) { l = Math.Min(l, m.L); t = Math.Min(t, m.T); r = Math.Max(r, m.R); b = Math.Max(b, m.B); }
            V = new RC(l, t, r, b);
            return old.L != V.L || old.T != V.T || old.R != V.R || old.B != V.B;
        }

        bool OnWin(IntPtr h, IntPtr l)
        {
            if (h == Self) return true;
            if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) return true;
            int cloaked;
            if (Native.DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
            sb.Length = 0; Native.GetClassName(h, sb, 256);
            string cls = sb.ToString();
            bool tray = cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd";
            int ex = Native.GetWindowLong(h, -20);
            if (!tray)
            {
                if ((ex & 0x80) != 0 || (ex & 0x20) != 0) return true;
                if (cls == "Progman" || cls == "WorkerW") return true;
                if (Native.GetWindowTextLength(h) == 0) return true;
            }
            Native.RECT r;
            if (Native.DwmGetWindowAttribute(h, 9, out r, 16) != 0) Native.GetWindowRect(h, out r);
            if (Native.IsZoomed(h))
            {
                int cx = (r.L + r.R) / 2, cy = (r.T + r.B) / 2;
                foreach (var m in Mons)
                    if (m.Contains(cx, cy)) { r.L = Math.Max(r.L, m.L); r.T = Math.Max(r.T, m.T); r.R = Math.Min(r.R, m.R); r.B = Math.Min(r.B, m.B); break; }
            }
            if (r.R - r.L < 40 || r.B - r.T < 24) return true;
            var w = new Win(); w.H = h; w.R = new RC(r.L, r.T, r.R, r.B); w.Cls = cls;
            tmp.Add(w);
            return true;
        }

        public void Scan()
        {
            tmp = new List<Win>();
#if MAC
            foreach (var mw in MacPlat.Windows())
            {
                if (mw.R - mw.L < 40 || mw.B - mw.T < 24) continue;
                var w = new Win(); w.H = new IntPtr(mw.Id); w.R = new RC((int)mw.L, (int)mw.T, (int)mw.R, (int)mw.B); w.Cls = mw.Owner;
                tmp.Add(w);
            }
#else
            Native.EnumWindows(enumCb, IntPtr.Zero);
#endif
            Wins = tmp;
            Prev = Cur; Cur = new Dictionary<IntPtr, Win>();
            foreach (var w in Wins) Cur[w.H] = w;
            BuildSegs();
        }

        static List<int[]> Sub(List<int[]> iv, int a, int b)
        {
            var o = new List<int[]>();
            foreach (var p in iv)
            {
                if (b < p[0] || a > p[1]) { o.Add(p); continue; }
                if (p[0] < a) o.Add(new int[] { p[0], a - 1 });
                if (p[1] > b) o.Add(new int[] { b + 1, p[1] });
            }
            return o;
        }

        void Emit(List<int[]> iv, bool hz, int c, V2 n, IntPtr h, int side)
        {
            foreach (var p in iv)
                if (p[1] - p[0] >= 6)
                {
                    var s = new Seg(); s.Hz = hz; s.C = c; s.A = p[0]; s.B = p[1]; s.N = n; s.Hwnd = h; s.Side = side;
                    Segs.Add(s);
                }
        }

        void MonEdge(bool hz, int c, int a, int b, V2 n, int side, int outside)
        {
            var iv = new List<int[]>(); iv.Add(new int[] { a, b });
            foreach (var o in Mons)
            {
                if (hz) { if (outside >= o.T && outside < o.B) iv = Sub(iv, o.L, o.R - 1); }
                else { if (outside >= o.L && outside < o.R) iv = Sub(iv, o.T, o.B - 1); }
            }
            Emit(iv, hz, c, n, IntPtr.Zero, side);
        }

        void WinEdge(int wi, bool hz, int c, int a, int b, V2 n, int side)
        {
            var iv = new List<int[]>();
            foreach (var m in Mons)
            {
                if (hz) { if (c >= m.T && c < m.B) { int lo = Math.Max(a, m.L), hi = Math.Min(b, m.R - 1); if (lo <= hi) iv.Add(new int[] { lo, hi }); } }
                else { if (c >= m.L && c < m.R) { int lo = Math.Max(a, m.T), hi = Math.Min(b, m.B - 1); if (lo <= hi) iv.Add(new int[] { lo, hi }); } }
            }
            // the taskbar is always on top: nothing hides its edges (a maximised window sits flush against it)
            bool tray = Wins[wi].Cls != null && Wins[wi].Cls.EndsWith("TrayWnd");
            for (int j = 0; j < wi && iv.Count > 0 && !tray; j++)
            {
                var o = Wins[j].R;
                if (hz) { if (c >= o.T && c < o.B) iv = Sub(iv, o.L, o.R - 1); }
                else { if (c >= o.L && c < o.R) iv = Sub(iv, o.T, o.B - 1); }
            }
            Emit(iv, hz, c, n, Wins[wi].H, side);
        }

        void BuildSegs()
        {
            Segs = new List<Seg>();
            foreach (var m in Mons)
            {
                MonEdge(true, m.T, m.L, m.R - 1, new V2(0, 1), 10, m.T - 1);
                MonEdge(true, m.B - 1, m.L, m.R - 1, new V2(0, -1), 11, m.B);
                MonEdge(false, m.L, m.T, m.B - 1, new V2(1, 0), 12, m.L - 1);
                MonEdge(false, m.R - 1, m.T, m.B - 1, new V2(-1, 0), 13, m.R);
            }
            for (int i = 0; i < Wins.Count; i++)
            {
                var r = Wins[i].R;
                WinEdge(i, true, r.T - 1, r.L - 1, r.R, new V2(0, -1), 0);
                WinEdge(i, true, r.B, r.L - 1, r.R, new V2(0, 1), 1);
                WinEdge(i, false, r.L - 1, r.T - 1, r.B, new V2(-1, 0), 2);
                WinEdge(i, false, r.R, r.T - 1, r.B, new V2(1, 0), 3);
            }
            // and whatever lies behind the taskbar (the screen's bottom edge, the foot of the side edges) is out of reach
            foreach (var t in Wins)
            {
                if (t.Cls == null || !t.Cls.EndsWith("TrayWnd")) continue;
                var keep = new List<Seg>();
                foreach (var sg in Segs)
                {
                    if (sg.Hwnd == t.H) { keep.Add(sg); continue; }
                    bool inside = sg.Hz ? sg.C >= t.R.T && sg.C < t.R.B : sg.C >= t.R.L && sg.C < t.R.R;
                    if (!inside) { keep.Add(sg); continue; }
                    var iv = new List<int[]>(); iv.Add(new int[] { (int)sg.A, (int)sg.B });
                    iv = sg.Hz ? Sub(iv, t.R.L, t.R.R - 1) : Sub(iv, t.R.T, t.R.B - 1);
                    foreach (var p in iv) if (p[1] - p[0] >= 6) { var n = new Seg(); n.Hz = sg.Hz; n.C = sg.C; n.A = p[0]; n.B = p[1]; n.N = sg.N; n.Hwnd = sg.Hwnd; n.Side = sg.Side; keep.Add(n); }
                }
                Segs = keep;
            }
        }

        // Moves a point that is glued to an edge of a window along with that window. False if the window is gone.
        public bool Track(ref V2 p, IntPtr h, int side)
        {
            if (h == IntPtr.Zero) return true;
            Win b; if (!Cur.TryGetValue(h, out b)) return false;
            Win a; if (!Prev.TryGetValue(h, out a)) return true;
            switch (side)
            {
                case 0: p.Y += b.R.T - a.R.T; p.X += b.R.L - a.R.L; p.X = M.Clamp(p.X, b.R.L - 1, b.R.R); break;
                case 1: p.Y += b.R.B - a.R.B; p.X += b.R.L - a.R.L; p.X = M.Clamp(p.X, b.R.L - 1, b.R.R); break;
                case 2: p.X += b.R.L - a.R.L; p.Y += b.R.T - a.R.T; p.Y = M.Clamp(p.Y, b.R.T - 1, b.R.B); break;
                case 3: p.X += b.R.R - a.R.R; p.Y += b.R.T - a.R.T; p.Y = M.Clamp(p.Y, b.R.T - 1, b.R.B); break;
            }
            return true;
        }

        public bool InMon(V2 p) { foreach (var m in Mons) if (m.Contains(p.X, p.Y)) return true; return false; }
        public bool InWin(V2 p, int pad)
        {
            foreach (var w in Wins)
                if (p.X >= w.R.L - pad && p.X < w.R.R + pad && p.Y >= w.R.T - pad && p.Y < w.R.B + pad) return true;
            return false;
        }
        public V2 ClampToMon(V2 p)
        {
            if (InMon(p)) return p;
            float best = float.MaxValue; V2 bp = p;
            foreach (var m in Mons)
            {
                V2 q = new V2(M.Clamp(p.X, m.L + 2, m.R - 3), M.Clamp(p.Y, m.T + 2, m.B - 3));
                float d = V2.Dist(p, q); if (d < best) { best = d; bp = q; }
            }
            return bp;
        }
        public static V2 SideN(int side)
        {
            switch (side)
            {
                case 0: return new V2(0, -1); case 1: return new V2(0, 1); case 2: return new V2(-1, 0); case 3: return new V2(1, 0);
                case 10: return new V2(0, 1); case 11: return new V2(0, -1); case 12: return new V2(1, 0); default: return new V2(-1, 0);
            }
        }
        public int FindSeg(IntPtr h, int side, V2 p)
        {
            for (int i = 0; i < Segs.Count; i++) if (Segs[i].Same(h, side, p)) return i;
            return -1;
        }
        public int NearestSeg(V2 p, float maxD)
        {
            int best = -1; float bd = maxD;
            for (int i = 0; i < Segs.Count; i++)
            {
                var s = Segs[i];
                V2 q = s.At(M.Clamp(s.Along(p), s.A, s.B));
                float d = V2.Dist(p, q);
                if (d < bd && s.Off(p) > -2) { bd = d; best = i; }
            }
            return best;
        }
    }

    // ------------------------------------------------------------------ silk physics (verlet rope network)
    class Node
    {
        public V2 P, PP; public bool Pinned; public IntPtr Hwnd; public int Side;
        public bool Held; public V2 HoldP; public bool Active; public Web W; public int Deg; public float U;
        public V2 Home; public bool HasHome; public float RestoredT = -999;   // where the node sat in the finished web
    }
    class Spring { public Node A, B; public float Rest; public int Kind; public bool Active, Broken, Repaired; public Web W; public int Id = -1; public float Wet, Born = -1e6f; public int Hits; }
    // Kind: 0 frame, 1 radial, 2 capture spiral, 3 dragline

    partial class Web
    {
        public Action<Spring> OnLay;
        public bool Resume, AuxDone;      // an interrupted build to come back to; the hub mesh and scaffold are already done
        public List<Node> Nodes = new List<Node>();
        public List<Spring> Springs = new List<Spring>();
        public Node Hub; public bool Complete, Damaged, Building, Dragline; public float Age, Life = -1;
        public List<Seg> Floors = new List<Seg>();               // the solid surfaces it's tied to: its silk can lie on them, not pass through
        public Node Retreat2;                                    // a second retreat out on a big sheet
        public float BL, BT, BR, BB;                             // where it is, roughly (refreshed twice a second)
        public bool Asleep; public float StillT;                 // a web at rest isn't simulated until something disturbs it
        public float BuiltT = -1, LastCatchT = -1, DecayT, Idle; public List<V2> Deco; public int DecoN; public int Catches; public bool Abandoned; public float Tenure = M.R(900, 2400);
        public string NetId; public int NextSid;
        public List<Node> Verts; public bool[] SurfEdge; public List<Spring>[] Frame;
        public List<Node> RadEnd = new List<Node>(); public List<List<Spring>> Radials = new List<List<Spring>>();
        public List<Spring> Spiral = new List<Spring>();

        public Node AddNode(V2 p) { var n = new Node(); n.P = p; n.PP = p; n.W = this; Nodes.Add(n); return n; }
        public Spring AddSpring(Node a, Node b, int kind)
        {
            var s = new Spring(); s.A = a; s.B = b; s.Kind = kind; s.W = this; s.Rest = V2.Dist(a.P, b.P); s.Id = NextSid++;
            Springs.Add(s); return s;
        }
        public void Activate(Spring s, float tension)
        {
            if (s.Active || s.Broken) return;
            if (OnLay != null) OnLay(s);                     // the silk it costs
            s.Active = true; s.Rest = Math.Max(0.5f, V2.Dist(s.A.P, s.B.P) * tension); s.Born = Game.Now; Asleep = false;
            if (!s.A.Active) { s.A.Active = true; s.A.PP = s.A.P; }
            if (!s.B.Active) { s.B.Active = true; s.B.PP = s.B.P; }
            s.A.Deg++; s.B.Deg++;
        }
        public int ActiveCount() { int c = 0; foreach (var s in Springs) if (s.Active) c++; return c; }
    }

    // ------------------------------------------------------------------ flies
    class Fly
    {
        public V2 P, Vel, Goal; public float GoalT, Age; public Spring Sp; public float St, Struggle, StuckT;
        public bool Wrapped, Taken, Dead, Carried, Ignored; public float Wrap, Eat; public int NetId = -1; public string Kind = "fly";
    }

    // ------------------------------------------------------------------ spider
    class Att
    {
        public int Type; public V2 P; public IntPtr H; public int Side; public Spring Sp; public float St; public bool Dead; public int Stamp;
        public V2 Pos() { return Type == 2 ? V2.Lerp(Sp.A.P, Sp.B.P, St) : P; }
        public bool Valid() { return Type == 1 ? !Dead : (Sp != null && Sp.Active); }
    }
    class Leg
    {
        public int Pair; public bool Near; public float L1, L2, L3, HipF, RestF;
        public V2 Foot, From, Hip, Knee, Ankle, Tip; public bool Planted, Stepping; public float T, Twitch, Dur = 0.1f, Ph;
        public Att At, Tgt; public bool Lost;
    }
    class Waypoint
    {
        public V2 P, N = new V2(0, -1); public float H; public IntPtr Hwnd; public int Side; public Node Nd; public Spring Sp; public float St;
        public bool Drop, Dead; public int Stamp;
        public V2 Pos()
        {
            if (Nd != null) P = Nd.P;
            else if (Sp != null && Sp.Active) P = V2.Lerp(Sp.A.P, Sp.B.P, St);
            return P;
        }
        public static Waypoint OnNode(Node n) { var w = new Waypoint(); w.Nd = n; w.P = n.P; w.H = 0; return w; }
    }

    enum SMode { Walk, Fall, Grab }

    partial class Spider
    {
        static uint lc0(Leg L, uint col, uint dim, float webMix) { return (L.Near || webMix > 0.5f) ? col : dim; }
        public Game G; public float S;
        public V2 Pos, Vel, U = new V2(0, -1); public int Facing = 1; public SMode Mode = SMode.Fall;
        public List<Waypoint> Route; public int RI; public float RS, Speed = 75; public bool RouteDone = true, RouteFailed, Air;
        public Waypoint Rest;
        public float CurH; public V2 Tangent;
        public Leg[] Legs = new Leg[8];
        public bool Rope; public V2 RopeP; public IntPtr RopeH; public int RopeSide; public Node RopeNode; public float RopeLen; public int RopeMode;
        public bool RouteDrop; float settle, unsupported, anchorCheck, payoutExtra, time;
        public bool Interrupted; public Node LayFrom; public bool HasUp; public V2 UpOverride; public bool HasFocus; public V2 Focus; public bool HasLook; public V2 Look; public float Tilt, Shimmy; float tiltS, shimS;
        public bool Pondering;      // weighing up where to build: a foreleg to the chin, palps working
        // no neck: to look at something a spider turns and pitches its whole body, legs staying planted
        float pitchS, liftS;
        public V2 GrabTarget; public bool Wiggle; public float PauseT, WhirlT; public bool ClimbBack, Balloon;

        public float H0 { get { return (G != null && G.IsHouse ? 6 : 10) * S; } }     // a house spider is slung low between high knees
        float dashT, dashOn = 1;
        // the pace: spiders don't glide at a set speed - they go in bouts, quick off the mark, a stride or two to stop,
        // and pause now and then mid-walk to feel and look before going on. How much depends on what they're about.
        public float Intent, CurSp; float curSp, boutT, boutMul = 1; bool boutOn = true;
        // logic sees the facing flip at once; drawing turns the body round through depth over a fifth of a second
        public V2 F { get { return drawing ? FD : U.Right() * Facing; } }
        V2 FD { get { float f = faceS >= 0 ? Math.Max(0.22f, faceS) : Math.Min(-0.22f, faceS); return U.Right() * f; } }
        float faceS = 1, bob, abdSwing; bool drawing; V2 lastVel;
        float gaitPh, spdS, settleCd;          // the walking rhythm: a phase that runs with ground speed, and the body's smoothed speed
        public V2 Spin { get { return Pos - F * (19 * S); } }
        public V2 AbdC { get { return drawing ? Pos - F.Rot(abdSwing) * (10 * S) : Pos - F * (10 * S); } }

        public Spider(Game g, float s, V2 pos) { G = g; Pos = pos; SetScale(s); CurH = H0; }

        public void SetScale(float s)
        {
            S = s;
            float[] hipF = { 6.5f, 5f, 3.5f, 2f }, restF = { 27, 12, -5, -19 };
            float[,] L = { { 15, 15, 13 }, { 12, 12, 10 }, { 11, 11, 9 }, { 14, 14, 13 } };
            if (G != null && G.IsHouse) { L = new float[,] { { 21, 22, 19 }, { 18, 19, 16 }, { 17, 17, 15 }, { 22, 23, 20 } }; restF = new float[] { 40, 17, -12, -36 }; }   // long, hairy legs, spread wide
            if (G != null && G.IsCellar) { L = new float[,] { { 34, 36, 30 }, { 27, 28, 24 }, { 23, 24, 20 }, { 30, 32, 27 } }; restF = new float[] { 40, 16, -10, -32 }; }   // absurdly long, hair-thin legs
            if (G != null && G.IsJumper) { L = new float[,] { { 9, 8, 6 }, { 8, 7, 5 }, { 8, 7, 5 }, { 10, 9, 7 } }; restF = new float[] { 15, 7, -3, -11 }; }   // short and stout
            for (int i = 0; i < 8; i++)
            {
                int p = i % 4;
                var l = new Leg(); l.Pair = p; l.Near = i < 4;
                l.L1 = L[p, 0] * s; l.L2 = L[p, 1] * s; l.L3 = L[p, 2] * s; l.HipF = hipF[p] * s; l.RestF = restF[p] * s;
                l.Foot = Pos; l.Tip = Pos; l.Hip = Pos; l.Knee = Pos; l.Ankle = Pos;
                Legs[i] = l;
            }
            if (Rest != null && Rest.Nd == null && Rest.Sp == null) Rest.H = H0;
            // the fastest its legs can carry it: about nine strides a second, each three-quarters of a leg's reach
            float mr = 0; foreach (var l in Legs) mr += l.L1 + l.L2 + l.L3 * 0.85f;
            MaxGait = 13 * 0.75f * mr / 8;
        }
        public float MaxGait = 300;

        static int Group(int i) { return ((i % 4) + (i < 4 ? 0 : 1)) % 2; }

        public V2 AnchorPos() { return RopeNode != null ? RopeNode.P : RopeP; }

        public Waypoint CurRef() { return (Route != null && !RouteDone && RI < Route.Count) ? Route[RI] : Rest; }
        public Node CurNode()
        {
            var r = CurRef(); if (r == null) return null;
            if (r.Nd != null) return r.Nd;
            if (r.Sp != null) return r.Sp.A;
            return null;
        }

        public void SetRoute(List<Waypoint> r, float speed, bool air)
        {
            if (r == null || r.Count < 2)
            {
                if (r != null && r.Count == 1) Rest = r[0];
                Route = null; RouteDone = true; RouteFailed = r == null; return;
            }
            // what's asked for is an intent - a careful step (~40), an amble (~70), an errand (~100), a rush (150+) - and the
            // gap between them is widened so they look different: ambles slower, rushes much faster
            Intent = speed;
            float sp = speed <= 80 ? speed : 80 * (float)Math.Pow(speed / 80f, 1.35f);
            Route = r; RI = 0; RS = 0; RouteDone = false; RouteFailed = false; Speed = sp * S * G.Vigor * G.SpeciesPace; Air = air;
            if (curSp < 1) { boutOn = true; boutT = M.R(1f, 3f); }
        }

        void TrackWp(Waypoint w, bool moveBody)
        {
            if (w == null || w.Stamp == G.FrameNo) return;
            w.Stamp = G.FrameNo;
            if (w.Nd != null || w.Sp != null || w.Hwnd == IntPtr.Zero) return;
            V2 before = w.P;
            if (!G.World.Track(ref w.P, w.Hwnd, w.Side)) { w.Dead = true; return; }
            if (moveBody) Pos += w.P - before;
        }
        void TrackAtt(Att a)
        {
            if (a == null || a.Type != 1 || a.Stamp == G.FrameNo) return;
            a.Stamp = G.FrameNo;
            if (!G.World.Track(ref a.P, a.H, a.Side)) a.Dead = true;
        }

        void TrackAttachments()
        {
            if (Mode == SMode.Walk) TrackWp(CurRef(), true);
            if (Route != null) foreach (var w in Route) TrackWp(w, false);
            TrackWp(Rest, false);
            foreach (var l in Legs) { TrackAtt(l.At); TrackAtt(l.Tgt); }
            if (Rope)
            {
                if (RopeNode != null) { if (!RopeNode.Active && !RopeNode.Held && !RopeNode.Pinned) Rope = false; }
                else if (!G.World.Track(ref RopeP, RopeH, RopeSide)) Rope = false;
            }
        }

        public void Update(float dt)
        {
            time += dt;
            TrackAttachments();
            if (Mode == SMode.Walk) UpdateWalk(dt);
            else if (Mode == SMode.Fall) UpdateFall(dt);
            else UpdateGrab(dt);
            faceS = faceS < Facing ? Math.Min(Facing, faceS + dt * 11) : Math.Max(Facing, faceS - dt * 11);
            // the abdomen swings out on turns and lags on starts and stops
            V2 acc = (Vel - lastVel) / Math.Max(dt, 1e-3f); lastVel = Vel;
            float want = Mode == SMode.Walk ? M.Clamp(-V2.Dot(acc, U) * 0.00025f * Facing, -0.22f, 0.22f) : 0;
            abdSwing = M.Lerp(abdSwing, want, Math.Min(1, dt * 6));
            drawing = true; UpdateLegs(dt); drawing = false;
        }
        // the body lifts a touch as each set of legs swings through
        V2 BobOff { get { return Mode == SMode.Walk ? U * (bob * 1.1f * S) : new V2(0, 0); } }

        void RotateU(V2 target, float rate)
        {
            if (target.Len2 < 1e-6f) return;
            float a = U.Angle, b = target.Angle;
            a += M.WrapPi(b - a) * Math.Min(1, rate);
            U = V2.FromAngle(a);
        }

        float LegLen(Waypoint a, Waypoint b)
        {
            float d = V2.Dist(a.Pos(), b.Pos());
            float ang = Math.Abs(M.WrapPi(b.N.Angle - a.N.Angle));
            return Math.Max(Math.Max(d, ang * 0.5f * (a.H + b.H)), Math.Max(Math.Abs(a.H - b.H) * 1.2f, 0.01f));
        }

        void UpdateWalk(float dt)
        {
            V2 tp, n; float h; Tangent = new V2(0, 0);
            bool moving = false;
            if (!RouteDone && Route != null)
            {
                for (int i = RI; i < Route.Count; i++) if (Route[i].Dead) { StartFall(false); Interrupted = true; return; }
                if (RI >= Route.Count - 1) { RouteDone = true; Rest = Route[Route.Count - 1]; Air = false; }
            }
            if (!RouteDone && Route != null)
            {
                Waypoint a = Route[RI], b = Route[RI + 1];
                if (a.Drop) { BeginDrop(a); return; }
                float len = LegLen(a, b);
                // house spiders move in bursts: a fast dash, a dead stop, another dash
                // and jumpers in quick darts: zip a body length or three, freeze, look, zip again
                bool darter = G != null && (G.IsHouse || G.IsJumper) && !Air && Mode == SMode.Walk;
                if (darter)
                {
                    dashT -= dt;
                    if (G.IsJumper) { if (dashT <= 0) { if (dashOn > 0) { dashOn = 0; dashT = M.R(0.12f, 0.55f); } else { dashOn = 1; dashT = M.R(0.12f, 0.35f); } } }
                    else if (dashT <= 0) { if (dashOn > 0) { dashOn = 0; dashT = M.R(0.25f, 0.9f); } else { dashOn = 1; dashT = M.R(0.5f, 1.3f); } }
                }
                else dashOn = 1;
                float burst = darter ? dashOn * (G.IsJumper ? 2.5f : 1.9f) : 1;
                float want = Speed * burst; if (!Air && want > MaxGait) want = MaxGait;   // no faster than its legs can step
                if (!darter && !Air)
                {
                    // bouts: an amble stops every few strides to feel and look; an errand now and then; a rush never
                    boutT -= dt;
                    if (boutT <= 0)
                    {
                        float pauseP = Intent <= 60 ? 0.45f : Intent <= 100 ? 0.2f : 0;
                        if (V2.Dist(Pos, Route[Route.Count - 1].Pos()) < 80) pauseP = 0;           // nearly there: no point stopping
                        if (boutOn && M.Chance(pauseP)) { boutOn = false; boutT = M.R(0.15f, Intent <= 60 ? 0.8f : 0.45f); }
                        else { boutOn = true; boutT = Intent <= 60 ? M.R(1f, 2.5f) : M.R(1.5f, 4f); boutMul = M.R(0.85f, 1.2f); }
                    }
                    if (!boutOn) want = 0; else want *= boutMul;
                }
                // ease in to a stop over the last body length or so
                // (not on a line it's laying: one run of silk leads straight into the next)
                float rem = V2.Dist(Pos, Route[Route.Count - 1].Pos()), stopD = 14 * S;
                if (!Air && rem < stopD) want *= Math.Max(0.4f, rem / stopD);
                if (PauseT > 0) { PauseT -= dt; want = 0; }
                // quick to start, quicker to stop
                float acc = (want > curSp ? 1400 : 2400) * Math.Max(1, S) * dt;
                curSp = want > curSp ? Math.Min(want, curSp + acc) : Math.Max(want, curSp - acc);
                CurSp = curSp;
                RS += curSp * dt;   // PauseT: stopped dead mid-stride
                while (RS >= len)
                {
                    RS -= len; RI++;
                    if (RI >= Route.Count - 1) { RouteDone = true; Rest = Route[Route.Count - 1]; Air = false; break; }
                    a = Route[RI]; b = Route[RI + 1]; len = LegLen(a, b);
                    if (a.Drop) { RS = 0; BeginDrop(a); return; }
                }
                if (!RouteDone)
                {
                    float t = M.Clamp(RS / len, 0, 1);
                    V2 pa = a.Pos(), pb = b.Pos();
                    tp = V2.Lerp(pa, pb, t);
                    n = V2.Lerp(a.N, b.N, t).Norm(); if (n.Len2 < 0.5f) n = b.N;
                    h = M.Lerp(a.H, b.H, t);
                    Tangent = pb - pa; moving = true;
                    WebWeight(a, b, t, dt);
                }
                else { tp = Rest.Pos(); n = Rest.N; h = Rest.H; curSp *= Math.Max(0, 1 - dt * 8); }
            }
            else
            {
                if (Rest == null) { StartFall(false); return; }
                if (Rest.Dead) { StartFall(false); Interrupted = true; return; }
                tp = Rest.Pos(); n = Rest.N; h = Rest.H;
                WebWeight(Rest, Rest, 0, dt);
                // idle fidget
                if (!Frozen && M.Chance(dt * (Rest.Nd == null ? 0.12f : 0.06f))) Legs[M.Rng.Next(2) == 0 ? 0 : 4].Twitch = M.R(0.3f, 0.7f);
            }
            CurH = h;
            V2 bob = moving ? U * ((float)Math.Sin(time * 15) * 0.6f * S) : new V2(0, 0);
            V2 target = tp + n * h + bob;
            if (Wiggle) target += F * ((float)Math.Sin(time * 25) * 1.5f * S);
            if (LungeT > 0) { LungeT -= dt; target += F * ((float)Math.Sin(Math.PI * Math.Max(0, LungeT) / 0.28f) * 9 * S); }
            if (Flinch > 0) { Flinch -= dt; target -= F * (Flinch * 8 * S); }
            if (WhirlT > 0) { WhirlT -= dt; float wa = time * 48; target += (F * (float)Math.Cos(wa) + U * (float)Math.Sin(wa)) * (4 * S); }   // daddy long-legs' defence: a blur
            const float K = 480, C = 36;
            for (int i = 0; i < 3; i++)
            {
                float sdt = dt / 3;
                Vel += ((target - Pos) * K - Vel * C) * sdt;
                Pos += Vel * sdt;
            }
            RotateU(HasUp ? UpOverride : n, dt * 12);
            if (Tangent.Len2 > 0.01f)
            {
                float d = V2.Dot(Tangent.Norm(), U.Right());
                if (d > 0.3f) Facing = 1; else if (d < -0.3f) Facing = -1;
            }
            // support check
            int sup = 0; foreach (var l in Legs) if (l.Planted || l.Stepping) sup++;
            bool heldRest = Rest != null && Rest.Nd != null && Rest.Nd.Held;
            if (sup == 0 && !Air && !heldRest && LayFrom == null) unsupported += dt; else unsupported = 0;
            if (unsupported > 0.45f) { StartFall(true); Interrupted = true; return; }
            anchorCheck -= dt;
            if (anchorCheck <= 0)
            {
                anchorCheck = 0.3f;
                Node nd = CurNode();
                if (nd != null && !G.Anchored(nd)) { StartFall(false); Interrupted = true; }
            }
        }

        void WebWeight(Waypoint a, Waypoint b, float t, float dt)
        {
            float w = 500 * S * dt * dt;
            if (a.Nd != null && !a.Nd.Pinned && !a.Nd.Held) a.Nd.P.Y += w * (1 - t);
            if (b.Nd != null && b != a && !b.Nd.Pinned && !b.Nd.Held) b.Nd.P.Y += w * t;
        }

        void BeginDrop(Waypoint a)
        {
            Mode = SMode.Fall; Rope = true; RopeMode = 1;
            RopeNode = a.Nd; RopeP = a.Pos(); RopeH = a.Hwnd; RopeSide = a.Side;
            RopeLen = V2.Dist(Pos, AnchorPos());
            RouteDrop = true; Vel = new V2(0, 0); settle = 0;
        }

        void SetAnchorFrom(Waypoint r)
        {
            if (r == null || r.Dead) return;
            if (r.Nd != null) { RopeNode = r.Nd; }
            else if (r.Sp != null) { RopeNode = r.Sp.A; }
            else { RopeNode = null; RopeP = r.Pos(); RopeH = r.Hwnd; RopeSide = r.Side; }
            Rope = true; RopeLen = V2.Dist(Pos, AnchorPos());
        }

        public void StartFall(bool rope)
        {
            var r = CurRef();
            Mode = SMode.Fall; settle = 0; RouteDrop = false;
            if (rope && !Rope) { SetAnchorFrom(r); RopeMode = 3; payoutExtra = M.R(40, 160) * S; }
            Route = null; RouteDone = true; Air = false; LayFrom = null;
        }

        public void StartGrab()
        {
            Interrupted = true;
            if (Mode == SMode.Walk) { SetAnchorFrom(CurRef()); }
            Mode = SMode.Grab; RouteDrop = false; Route = null; RouteDone = true; Air = false; LayFrom = null;
            if (Rope) RopeMode = 3;
            foreach (var l in Legs) { l.Planted = false; l.Stepping = false; }
        }

        public void Release(V2 vel)
        {
            Mode = SMode.Fall;
            if (vel.Len > 2200) vel = vel.Norm() * 2200;
            Vel = vel; settle = 0;
            if (Rope) RopeMode = 0;
        }

        void UpdateGrab(float dt)
        {
            for (int i = 0; i < 3; i++)
            {
                float sdt = dt / 3;
                Vel += ((GrabTarget - Pos) * 900 - Vel * 50) * sdt;
                Pos += Vel * sdt;
            }
            if (Rope) { float L = V2.Dist(Pos, AnchorPos()); if (L > RopeLen) RopeLen = L; }
            Orient(dt);
            CurH = M.Lerp(CurH, H0, dt * 4);
        }

        void Orient(float dt)
        {
            if (Rope)
            {
                V2 dir = (Pos - AnchorPos()).Norm();
                if (dir.Len2 > 0.5f) { V2 v = dir * (RopeMode == 2 && !Limp ? -Facing : Facing); RotateU(new V2(v.Y, -v.X), dt * 6); }   // head down letting out line, head up climbing it
            }
            else RotateU(new V2(0, -1), dt * 3);
        }

        void UpdateFall(float dt)
        {
            const int sub = 4;
            for (int i = 0; i < sub; i++)
            {
                float sdt = dt / sub;
                Vel.Y += 1500 * sdt;
                Vel *= (1 - 0.8f * sdt);
                V2 prev = Pos;
                Pos += Vel * sdt;
                if (Rope && RopeMode != 3) RopeConstrain();
                Seg hit; V2 q;
                if (CheckLand(prev, out hit, out q)) { Land(hit, q); return; }
            }
            V2 cl = G.World.ClampToMon(Pos);
            if (V2.Dist(cl, Pos) > 0.01f) { Pos = cl; Vel *= 0.3f; }
            if (Rope)
            {
                float L = V2.Dist(Pos, AnchorPos());
                switch (RopeMode)
                {
                    case 1: RopeLen += 110 * S * dt; break;
                    case 2:
                        RopeLen -= 70 * S * dt;
                        if (RopeLen < 8 * S) { Reattach(); return; }
                        break;
                    case 0:
                        settle += Vel.Len < 35 * S ? dt : -dt * 0.5f;
                        if (Limp) settle = 0;
                        if (settle > 0.7f && !HoldLine) { RopeMode = ClimbBack ? 2 : (ForceDescend || M.Chance(0.6f) ? 1 : 2); settle = 0; }
                        break;
                    case 3:
                        if (L > RopeLen) { payoutExtra -= L - RopeLen; RopeLen = L; }
                        if (payoutExtra <= 0) { RopeMode = 0; settle = 0; }
                        break;
                }
                if (RopeMode != 1 && RopeMode != 3 && L > RopeLen + 2) RopeConstrain();
            }
            Orient(dt);
            CurH = M.Lerp(CurH, H0, dt * 4);
        }

        void RopeConstrain()
        {
            V2 A = AnchorPos(); V2 d = Pos - A; float L = d.Len;
            if (L > RopeLen && L > 0.001f)
            {
                V2 nrm = d / L; float ex = L - RopeLen;
                if (RopeNode != null && !RopeNode.Pinned && !RopeNode.Held) { Pos -= nrm * (ex * 0.75f); RopeNode.P += nrm * (ex * 0.25f); }
                else Pos -= nrm * ex;
                float vr = V2.Dot(Vel, nrm); if (vr > 0) Vel -= nrm * vr;
            }
        }

        bool CheckLand(V2 prev, out Seg hit, out V2 q)
        {
            hit = null; q = new V2(0, 0);
            float hl = H0 * 0.9f;
            foreach (var s in G.World.Segs)
            {
                float dPrev = s.Off(prev), d = s.Off(Pos);
                bool cross = dPrev >= hl && d < hl;
                bool near = d < hl && d > 0 && dPrev > -0.5f && V2.Dot(Vel, s.N) < 0;
                if (!cross && !near) continue;
                float al = s.Along(Pos);
                if (al < s.A - 2 || al > s.B + 2) continue;
                hit = s; q = s.At(M.Clamp(al, s.A, s.B));
                return true;
            }
            return false;
        }

        void Land(Seg s, V2 q)
        {
            Mode = SMode.Walk; Vel *= 0.3f; ForceDescend = false; HoldLine = false;
            var wp = new Waypoint(); wp.P = q; wp.N = s.N; wp.H = H0; wp.Hwnd = s.Hwnd; wp.Side = s.Side; wp.Stamp = G.FrameNo;
            if (Rope && RopeLen > 25 * S) G.MakeDragline(this, q, s);
            Rope = false;
            unsupported = 0;
            if (RouteDrop && Route != null)
            {
                RouteDrop = false;
                int ni = RI + 1;
                if (ni < Route.Count && Route[ni].Hwnd == s.Hwnd && Route[ni].Side == s.Side && V2.Dist(Route[ni].Pos(), q) < 40 * S)
                {
                    Route[ni].P = q; RI = ni; RS = 0;
                    if (RI >= Route.Count - 1) { RouteDone = true; Rest = Route[Route.Count - 1]; }
                    return;
                }
                RouteFailed = true; RouteDone = true; Route = null; Rest = wp; return;
            }
            RouteDrop = false;
            Route = null; RouteDone = true; Rest = wp;
        }

        void Reattach()
        {
            Mode = SMode.Walk; Rope = false; Route = null; RouteDone = true; RouteDrop = false; HoldLine = false;
            if (RopeNode != null) Rest = Waypoint.OnNode(RopeNode);
            else { var w = new Waypoint(); w.P = RopeP; w.N = World.SideN(RopeSide); w.H = H0; w.Hwnd = RopeH; w.Side = RopeSide; w.Stamp = G.FrameNo; Rest = w; }
            unsupported = 0;
        }

        void UpdateLegs(float dt)
        {
            V2 F = this.F;
            float webMix = M.Clamp(1 - CurH / H0, 0, 1);
            bool canStep = Mode == SMode.Walk && !Limp;
            int stepping = 0; bool g0 = false, g1 = false; float sw = 0;
            for (int i = 0; i < 8; i++) if (Legs[i].Stepping) { stepping++; if (Group(i) == 0) g0 = true; else g1 = true; sw += (float)Math.Sin(Math.PI * Math.Min(1, Legs[i].T)); }
            bob = M.Lerp(bob, Math.Min(1, sw / 3f), Math.Min(1, dt * 12));
            if (HitFlash > 0) HitFlash -= dt;
            // the body pitches toward what it's watching: the front comes up (or dips) and swings toward it, part way,
            // the way a spider without a neck tracks something; a jumper does it quickly and further, and rears up
            {
                float want = 0, up = 0;
                bool jump = G != null && G.IsJumper;
                if (Mode == SMode.Walk && !Limp && (HasLook || HasFocus) && (RouteDone || jump))
                {
                    V2 t = HasLook ? Look : Focus, d = t - Pos;
                    // a jumper keeps it in front of her big eyes: once it's well behind her, she turns right round
                    // (with a little hysteresis, so something passing overhead doesn't make her dither)
                    if (jump && RouteDone && !Air)
                    {
                        float sd = V2.Dot(d, U.Right());
                        if (Math.Abs(sd) > 10 * S && Math.Sign(sd) != Facing) Facing = Math.Sign(sd);
                    }
                    V2 fw = U.Right() * Facing;
                    if (d.Len > 6 * S)
                    {
                        d = d.Norm(); float dot = V2.Dot(fw, d);
                        // straight overhead (or just behind and above) she rears right up rather than giving up on it
                        if (dot > -0.2f || V2.Dot(d, U) > 0.3f) { want = (float)Math.Atan2(fw.X * d.Y - fw.Y * d.X, Math.Max(dot, 0.02f)) * 0.65f; up = Math.Max(0, V2.Dot(d, U)); }
                    }
                    float lim = jump ? 0.55f : 0.28f; want = M.Clamp(want, -lim, lim);
                }
                float rate = jump ? 16 : 6;
                pitchS = M.Lerp(pitchS, want, Math.Min(1, dt * rate));
                liftS = M.Lerp(liftS, up * (jump ? 3.5f : 1.5f) * S, Math.Min(1, dt * rate));
            }
            V2 bU = U.Rot(pitchS), bF = bU.Right() * Facing;
            // The gait. Legs swing in two alternating sets of four (L1 R2 L3 R4 / R1 L2 R3 L4), each set rippling from the
            // back legs forward, on a rhythm that runs with ground speed: each stride is a set distance, so a quicker
            // spider steps faster - up to a limit, past which it lengthens its stride instead. Feet are put down half a
            // stride ahead of where they'd rest, so the body passes over them; once it stops, the feet are tidied under
            // it one at a time.
            bool isHouse = G != null && G.IsHouse, isCellar = G != null && G.IsCellar, isJumper = G != null && G.IsJumper;
            V2 vt = Vel - U * V2.Dot(Vel, U); float vspd = vt.Len;
            spdS = M.Lerp(spdS, Mode == SMode.Walk ? vspd : 0, Math.Min(1, dt * 12));
            float stride = (isHouse ? 22 : isCellar ? 30 : isJumper ? 10 : 15) * S, maxHz = isHouse || isJumper ? 8 : isCellar ? 3.2f : 5.5f;
            float avgReach = 0; foreach (var lg in Legs) avgReach += lg.L1 + lg.L2 + lg.L3 * 0.85f; avgReach /= 8;
            stride = M.Clamp(spdS / maxHz, stride, Math.Max(stride, avgReach * 0.75f));        // past that, the legs just go faster
            bool walking = canStep && spdS > 4 * S;
            float freq = walking ? spdS / stride : 0;
            gaitPh += freq * dt;
            float swingT = walking ? M.Clamp(0.42f / Math.Max(freq, 0.01f), 0.045f, 0.16f) : (isJumper || isHouse ? 0.06f : 0.09f);
            V2 leadDir = walking && vspd > 0.01f ? vt / vspd : new V2(0, 0);
            settleCd -= dt;
            bool hanging = Mode == SMode.Fall && Rope && !Limp && !Balloon, climbing = hanging && RopeMode == 2;
            for (int i = 0; i < 8; i++)
            {
                Leg L = Legs[i]; int side = L.Near ? -1 : 1;
                if (Mode == SMode.Fall && (L.Planted || L.Stepping)) { L.Planted = false; L.Stepping = false; }   // off its feet: nothing holds them to the surface it left
                if (L.Lost) { L.Planted = false; L.Stepping = false; L.Hip = Pos + F * L.HipF; L.Knee = L.Ankle = L.Tip = L.Foot = L.Hip + F * (2 * S) - U * (2 * S); continue; }
                L.Hip = Pos + BobOff + bU * liftS + bF * L.HipF + bU * ((L.Near ? 0.5f : 1.5f) * S);
                bool house = G != null && G.IsHouse;
                float fx = L.RestF + (L.Near ? 0 : (house ? 6 : 3) * S);
                float uy = M.Lerp(-CurH, side * (house ? 24 : 15) * S, webMix);
                fx *= M.Lerp(1, 0.9f, webMix);
                float reach = L.L1 + L.L2 + L.L3 * 0.85f;
                V2 T = Pos + F * fx + U * uy + leadDir * Math.Min(stride * 0.5f, reach * 0.4f);

                if (L.Planted) { if (!L.At.Valid()) L.Planted = false; else L.Foot = L.At.Pos(); }
                if (L.Stepping)
                {
                    if (!L.Tgt.Valid()) L.Stepping = false;
                    else
                    {
                        L.T += dt / Math.Max(0.03f, L.Dur);
                        V2 to = L.Tgt.Pos(); float e = M.Smooth(L.T);
                        float lift = Math.Min(6 * S, 1.2f * S + 0.35f * V2.Dist(L.From, to));          // a short shuffle barely lifts; a long stride arcs high
                        L.Foot = V2.Lerp(L.From, to, e) + U * ((float)Math.Sin(Math.PI * Math.Min(1, L.T)) * lift);
                        if (L.T >= 1) { L.Stepping = false; L.Planted = true; L.At = L.Tgt; L.Foot = to; }
                    }
                }
                bool raised = (Display && L.Pair <= 1 || LungeT > 0 && L.Pair == 0) && Mode == SMode.Walk && !Limp;
                bool focusLeg = (HasFocus && L.Pair == 0 || raised) && Mode == SMode.Walk && !Limp;
                // idly watching something: the front pair lifts a little and points at it, feelers twitching
                // pondering: the near foreleg comes up under the head and strokes slowly back and forth, like a chin-scratch
                bool chinLeg = Pondering && !focusLeg && L.Pair == 0 && L.Near && Mode == SMode.Walk && !Limp && RouteDone;
                bool lookLeg = HasLook && !focusLeg && !chinLeg && L.Pair == 0 && Mode == SMode.Walk && !Limp && RouteDone;
                if (focusLeg || lookLeg || chinLeg || (L.Twitch > 0 && Mode == SMode.Walk))
                {
                    L.Planted = false; L.Stepping = false;
                    V2 ft;
                    if (chinLeg)
                    {
                        float stroke = (float)Math.Sin(time * 2.6f + Math.Sin(time * 0.7f) * 1.5f);
                        ft = Pos + BobOff + bU * liftS + bF * ((8.5f + 2.2f * stroke) * S) - bU * ((1.2f + 0.6f * (float)Math.Abs(stroke)) * S);
                    }
                    else if (lookLeg) { V2 ld = Look - L.Hip; ld = ld.Len > 1 ? ld.Norm() : F; ft = L.Hip + ld * (reach * 0.8f) + U * (3 * S) + U.Right() * ((float)Math.Sin(time * 13 + i * 2) * 1.5f * S); }
                    else if (raised) ft = L.Hip + F * ((L.Pair == 0 ? 13 : 9) * S) + U * ((L.Pair == 0 ? 15 : 8) * S) + F * ((float)Math.Sin(time * 9 + i) * 2 * S);
                    else if (focusLeg) ft = Focus + F * (side * 2 * S) + U.Right() * ((float)Math.Sin(time * 22 + i) * 3 * S);
                    else { ft = L.Hip + F * (12 * S) + U * (8 * S) + U * ((float)Math.Sin(time * 30) * 2 * S); L.Twitch -= dt; }
                    V2 hd = ft - L.Hip; if (hd.Len > reach) ft = L.Hip + hd.Norm() * reach;
                    L.Foot = V2.Lerp(L.Foot, ft, Math.Min(1, dt * 14));
                }
                else if (!L.Stepping && canStep)
                {
                    float dFoot = L.Planted ? V2.Dist(L.Foot, T) : 999;
                    float dHip = V2.Dist(L.Foot, L.Hip);
                    bool urgent = !L.Planted || dHip > reach * 0.97f;
                    float ph = gaitPh + (Group(i) == 0 ? 0 : 0.5f) - L.Pair * 0.07f; ph -= (float)Math.Floor(ph);
                    bool turn = ph < L.Ph;                                       // its moment in the rhythm has come round
                    L.Ph = ph;
                    bool go = walking ? turn && dFoot > 2 * S
                                      : dFoot > (isHouse || isCellar ? 7 : 4) * S && stepping == 0 && settleCd <= 0;   // stopped: tidy the feet in, one by one
                    if ((go || urgent) && (stepping < 4 || dHip > reach * 1.15f))
                    {
                        Att a;
                        if (G.FindSupport(T, L.Hip, reach, Pos, out a))
                        {
                            L.Stepping = true; L.T = 0; L.From = L.Foot; L.Tgt = a; a.Stamp = G.FrameNo; L.Planted = false;
                            L.Dur = walking ? swingT : (urgent ? 0.07f : swingT);
                            if (!walking) settleCd = swingT * 0.8f;
                            stepping++;
                        }
                        else if (dHip > reach) L.Planted = false;
                    }
                }
                if (hanging && !L.Lost)
                {
                    // on a line: legs held out round the body, the front ones reaching ahead (down, as it lets itself
                    // down) and one hind leg on the thread; climbing back, it turns head-up and hauls itself up the line
                    // with its front legs, hand over hand, a hind leg guiding the slack
                    V2 up = (AnchorPos() - Pos); up = up.Len > 0.01f ? up.Norm() : new V2(0, -1);
                    V2 ft;
                    if (climbing && L.Pair <= 1)
                    {
                        float c = time * 2.6f + (L.Pair + (L.Near ? 0 : 1)) * 0.5f; c -= (float)Math.Floor(c);
                        float k = c < 0.3f ? c / 0.3f : 1 - (c - 0.3f) / 0.7f;   // a quick reach up the line, then a slow haul
                        ft = Pos + up * ((5 + 11 * k) * S) + U * (side * (1 - k) * 2 * S);
                    }
                    else if (L.Pair == 3 && L.Near) ft = Spin + (climbing ? -up : up) * (5 * S);
                    else
                    {
                        float[] fw = { 0.85f, 0.35f, -0.2f, -0.65f }, ou = { 0.45f, 0.85f, 0.9f, 0.6f };
                        V2 dir = (F * fw[L.Pair] + U * (side * ou[L.Pair])).Norm();
                        ft = L.Hip + dir * (reach * (0.72f + 0.05f * (float)Math.Sin(time * 1.7f + i * 1.3f)));
                    }
                    V2 hd2 = ft - L.Hip; if (hd2.Len > reach) ft = L.Hip + hd2.Norm() * reach;
                    L.Foot = V2.Lerp(L.Foot, ft, Math.Min(1, dt * (climbing ? 16 : 7)));
                }
                else if (!L.Planted && !L.Stepping && !focusLeg && !(L.Twitch > 0 && Mode == SMode.Walk))
                {
                    float flail = Limp ? 0.03f : Balloon ? 0.05f : Mode == SMode.Grab ? 1f : (Mode == SMode.Fall ? 0.5f : 0.15f);
                    V2 dT = L.Hip + (T - L.Hip) * (Mode == SMode.Walk ? 0.75f : 0.6f);
                    if (Limp) { L.Planted = false; dT = L.Hip + (Pos - L.Hip) * 0.15f + F * (L.RestF * 0.25f) - U * (6 * S); }
                    dT += U.Right() * ((float)Math.Sin(time * 17 + i * 1.7f) * 3.5f * S * flail) + U * ((float)Math.Cos(time * 13 + i * 2.3f) * 3 * S * flail);
                    L.Foot = V2.Lerp(L.Foot, dT, Math.Min(1, dt * 10));
                }
                SolveIK(L, webMix, side);
            }
        }

        void SolveIK(Leg L, float webMix, int side)
        {
            V2 F = this.F;
            V2 hip = L.Hip, foot = L.Foot;
            V2 toHip = (hip - foot).Norm(); if (toHip.Len2 < 0.5f) toHip = U;
            V2 tdir = V2.Lerp(toHip * 0.45f + U, toHip, webMix).Norm(); if (tdir.Len2 < 0.5f) tdir = toHip;
            V2 ankle = foot + tdir * L.L3;
            V2 d = ankle - hip; float D = d.Len;
            float maxD = L.L1 + L.L2 - 0.05f, minD = Math.Abs(L.L1 - L.L2) + 0.5f;
            V2 dir = D > 1e-4f ? d / D : F;
            if (D > maxD) { D = maxD; ankle = hip + dir * D; }
            if (D < minD) { D = minD; ankle = hip + dir * D; }
            float ca = (L.L1 * L.L1 + D * D - L.L2 * L.L2) / (2 * L.L1 * D);
            float ang = (float)Math.Acos(M.Clamp(ca, -1, 1));
            V2 k1 = hip + dir.Rot(ang) * L.L1, k2 = hip + dir.Rot(-ang) * L.L1;
            float sgnF = L.RestF >= 0 ? 1 : -1;
            V2 pref = U * (1 - webMix) + (F * (sgnF * 0.5f) + U * side) * webMix;
            L.Knee = V2.Dot(k1 - hip, pref) >= V2.Dot(k2 - hip, pref) ? k1 : k2;
            L.Ankle = ankle;
            float ta = V2.Dist(ankle, foot);
            L.Tip = ta > L.L3 + 0.5f ? ankle + (foot - ankle).Norm() * L.L3 : foot;
        }

        public void Draw(Canvas c, uint col, uint dim, uint halo, uint silk, uint silkHalo)
        {
            V2 keep = Pos, keepU = U; Pos += BobOff + U * liftS; U = U.Rot(pitchS); drawing = true;
            try { DrawInner(c, col, dim, halo, silk, silkHalo); }
            finally { Pos = keep; U = keepU; drawing = false; }
        }
        void DrawInner(Canvas c, uint col, uint dim, uint halo, uint silk, uint silkHalo)
        {
            V2 F = this.F;
            float webMix = M.Clamp(1 - CurH / H0, 0, 1);
            if (Rope) c.Line(AnchorPos(), Mode == SMode.Fall && RopeMode == 2 && !Limp ? Pos + F * (7 * S) : Spin, silk, silkHalo);   // climbing: the line runs to its front legs
            if (LayFrom != null) c.Line(LayFrom.P, Spin, silk, silkHalo);
            // the far legs behind the body, the near ones in front of it; the body itself is solid, so it reads as a body
            // and not a tangle of lines
            bodyFill = Shade(col, 0.32f, 235);
            DrawLegs(c, false, col, dim, halo, webMix);
            DrawBody(c, col, dim, halo, silk, silkHalo, webMix);
            DrawLegs(c, true, col, dim, halo, webMix);
        }
        uint bodyFill;
        static uint Shade(uint c, float k, int a)
        {
            float ca = Math.Max(1, c >> 24);
            int r = (int)(((c >> 16) & 255) * 255 / ca * k), g = (int)(((c >> 8) & 255) * 255 / ca * k), b = (int)((c & 255) * 255 / ca * k);
            return Canvas.Col(a, Math.Min(255, r), Math.Min(255, g), Math.Min(255, b));
        }
        void Blob(Canvas c, V2 ctr, V2 ax, V2 ay, float rx, float ry, int n, uint col, uint halo)
        {
            c.FillEllipse(ctr, ax, ay, rx, ry, bodyFill);
            c.Ellipse(ctr, ax, ay, rx, ry, n, col, halo);
        }
        void DrawLegs(Canvas c, bool near, uint col, uint dim, uint halo, float webMix)
        {
            V2 F = this.F;
            for (int i = 0; i < 8; i++)
            {
                Leg L = Legs[i];
                if (L.Near != near) continue;
                if (L.Lost) { c.Line(L.Hip, L.Hip + F * (2 * S) - U * (2 * S), lc0(L, col, dim, webMix), halo); continue; }
                uint lc = (L.Near || webMix > 0.5f) ? col : dim;
                c.Line(L.Hip, L.Knee, lc, halo);
                c.Line(L.Knee, L.Ankle, lc, halo);
                c.Line(L.Ankle, L.Tip, lc, halo);
                if (G != null && G.IsJumper && L.Pair == 0)
                {
                    // a jumper's front legs are thick and dark-banded: draw them doubled
                    V2 o1 = (L.Knee - L.Hip).Norm().Right(), o2 = (L.Ankle - L.Knee).Norm().Right();
                    c.Line(L.Hip + o1, L.Knee + o1, lc, 0); c.Line(L.Knee + o2, L.Ankle + o2, lc, 0);
                }
            }
        }
        void DrawBody(Canvas c, uint col, uint dim, uint halo, uint silk, uint silkHalo, float webMix)
        {
            V2 F = this.F;
            float s = S;
            if (G != null && G.IsJumper) { DrawJumperBody(c, col, dim, halo); return; }
            if (G != null && G.IsHouse)
            {
                // house spider: long low body, two dark bands down the head, a mottled chevron abdomen, hairy legs
                uint dk = Canvas.Col(255, 60, 40, 28);
                foreach (var L in Legs)
                {
                    if (L.Lost) continue;
                    V2[] seg = { L.Hip, L.Knee, L.Ankle, L.Tip };
                    for (int k = 0; k < 3; k++) for (float u = 0.3f; u < 0.95f; u += 0.3f)
                    {
                        V2 p = V2.Lerp(seg[k], seg[k + 1], u), dd = (seg[k + 1] - seg[k]).Norm(), nn = dd.Right();
                        c.Line(p, p + nn * (1.6f * s) + dd * (1.2f * s), L.Near ? col : dim, 0);        // bristles
                    }
                }
                V2 hd = Pos + F * (4 * s);
                Blob(c, hd, F, U, 6 * s, 4.4f * s, 14, col, halo);
                c.Line(hd + F * (4 * s) + U * (1.6f * s), hd - F * (4.5f * s) + U * (1.8f * s), dk, 0);
                c.Line(hd + F * (4 * s) - U * (1.6f * s), hd - F * (4.5f * s) - U * (1.8f * s), dk, 0);
                V2 hb = Pos - F * (11 * s);
                Blob(c, hb, F, U, 10 * s, 5.8f * s, 18, col, halo);
                c.Line(hb + F * (7 * s), hb - F * (8 * s), dk, 0);
                for (int k = 0; k < 4; k++) { V2 q = hb + F * ((4 - k * 3.2f) * s); c.Line(q - F * (1.5f * s) + U * (3 * s), q, dk, 0); c.Line(q - F * (1.5f * s) - U * (3 * s), q, dk, 0); }
                c.Line(hd + F * (6 * s) + U * (0.8f * s), hd + F * (9 * s) + U * (1.8f * s), col, halo);       // palps
                c.Line(hd + F * (6 * s) - U * (0.8f * s), hd + F * (9 * s) - U * (1.8f * s), col, halo);
                c.Line(Spin, Spin + F * (1.5f * s), col, halo);
                return;
            }
            if (G != null && G.IsCellar)
            {
                // daddy long-legs: a tiny round head, a slim cylindrical abdomen, pale knees on the long thin legs
                uint knee = Canvas.Col(230, 250, 244, 228), dk = Canvas.Col(200, 110, 90, 70);
                foreach (var L in Legs) if (!L.Lost) { c.Dot(L.Knee, knee, 0); c.Dot(L.Ankle, knee, 0); }
                Blob(c, Pos + F * (2.5f * s), F, U, 3.2f * s, 3 * s, 12, col, halo);
                c.Dot(Pos + F * (2.5f * s), dk, 0);
                V2 hb = Pos - F * (8 * s);
                Blob(c, hb, F, U, 7.5f * s, 2.8f * s, 14, col, halo);
                c.Line(hb + F * (4 * s), hb - F * (4 * s), dk, 0);
                c.Line(Spin, Spin + F * (1 * s), col, halo);
                return;
            }
            Blob(c, AbdC, F, U, 9.5f * s, 7 * s, 18, col, halo);
            Blob(c, Pos + F * (4 * s), F, U, 5 * s, 4 * s, 12, col, halo);
            // dorsal pattern
            V2 ab = AbdC;
            c.Line(ab + F * (5 * s), ab - F * (6 * s), dim, 0);
            c.Line(ab + F * (1 * s) + U * (3 * s), ab - F * (1.5f * s), dim, 0);
            c.Line(ab + F * (1 * s) - U * (3 * s), ab - F * (1.5f * s), dim, 0);
            // eyes, fangs, palps
            c.Dot(Pos + F * (7.6f * s) + U * (1.4f * s), col, 0);
            c.Dot(Pos + F * (7.6f * s) - U * (1.4f * s), col, 0);
            c.Line(Pos + F * (8.6f * s) - U * (0.5f * s), Pos + F * (10.6f * s) - U * (2f * s), col, halo);
            float pw = (Pondering ? (float)Math.Sin(time * 9) * 1.6f : (float)Math.Sin(time * 3) * 0.8f) * s;
            V2 pb = Pos + F * (8 * s);
            V2 pm = pb + F * (3 * s) + U * (1.5f * s + pw);
            V2 pt = pm + F * (2.5f * s) - U * (2.5f * s);
            c.Line(pb, pm, col, halo); c.Line(pm, pt, col, halo);
            c.Line(Spin, Spin + F * (1.5f * s), col, halo);
        }

        // where the body is drawn (risen and pitched toward what it's watching), with a grab radius small spiders can still be caught by
        public bool HitTest(V2 p)
        {
            V2 bU = U.Rot(pitchS), bF = bU.Right() * Facing, c = Pos + BobOff + bU * liftS;
            float r = Math.Max(9 * S, 10);
            return V2.Dist(p, c + bF * (4 * S)) < r || V2.Dist(p, c) < r || V2.Dist(p, c - bF * (10 * S)) < Math.Max(11 * S, 10);
        }

        // jumping spider: a big boxy head with two huge front eyes, a short abdomen, chunky front legs
        void DrawJumperBody(Canvas c, uint col, uint dim, uint halo)
        {
            float s = S;
            // the head tilts (a curious cock of the head) and the abdomen can waggle (the shimmy before a jump)
            float fdt = G != null ? G.Dt : 0.016f; tiltS = M.Lerp(tiltS, Tilt, Math.Min(1, fdt * 8)); shimS = M.Lerp(shimS, Shimmy, Math.Min(1, fdt * 10));
            V2 hF = F.Rot(tiltS * Facing), hU = U.Rot(tiltS * Facing);
            V2 head = Pos + F * (4.5f * s);
            float wag = (float)Math.Sin(time * 30) * shimS;
            V2 abd = Pos + (AbdC + F * (3 * s) - Pos).Rot(wag * 0.32f) + U * (Math.Abs(wag) * 1.2f * s);
            V2 aF = F.Rot(wag * 0.32f), aU = U.Rot(wag * 0.32f);
            Blob(c, abd, aF, aU, 6.5f * s, 5 * s, 14, col, halo);
            Blob(c, head, hF, hU, 6 * s, 5.2f * s, 14, col, halo);
            // pale chevrons on the abdomen
            V2 ab0 = abd - aF * (2 * s);
            c.Line(ab0 + aU * (2.5f * s), ab0 + aF * (2 * s), Canvas.Col(200, 240, 240, 240), 0);
            c.Line(ab0 - aU * (2.5f * s), ab0 + aF * (2 * s), Canvas.Col(200, 240, 240, 240), 0);
            // the eyes and palps go with the head
            // the two big anterior median eyes, with a glint, and the smaller ones beside them
            uint eye = Canvas.Col(255, 18, 18, 22), glint = Canvas.Col(230, 255, 255, 255);
            V2 e1 = head + hF * (4.2f * s) + hU * (1.6f * s), e2 = head + hF * (4.2f * s) - hU * (1.6f * s);
            c.Ellipse(e1, hF, hU, 1.4f * s, 1.4f * s, 8, eye, 0); c.Ellipse(e2, hF, hU, 1.4f * s, 1.4f * s, 8, eye, 0);
            c.Dot(e1 + hF * (0.5f * s) + hU * (0.5f * s), glint, 0); c.Dot(e2 + hF * (0.5f * s) + hU * (0.5f * s), glint, 0);
            c.Dot(head + hF * (3.4f * s) + hU * (3.6f * s), eye, 0); c.Dot(head + hF * (3.4f * s) - hU * (3.6f * s), eye, 0);
            // pedipalps, pale and waving
            float pw = (Pondering ? (float)Math.Sin(time * 11) * 1.5f : (float)Math.Sin(time * 5) * 0.9f) * s;
            uint palp = Canvas.Col(230, 235, 230, 220);
            c.Line(head + hF * (5 * s) + hU * (0.8f * s), head + hF * (7 * s) + hU * (1.2f * s + pw), palp, 0);
            c.Line(head + hF * (5 * s) - hU * (0.8f * s), head + hF * (7 * s) - hU * (1.2f * s - pw), palp, 0);
        }
    }

    // ------------------------------------------------------------------ navigation over edges + silk
    class NavNode
    {
        public V2 P, N; public float H; public IntPtr Hwnd; public int Side; public Node Nd;
        public List<NavEdge> E = new List<NavEdge>();
        public float D; public NavNode From; public int FromType; public bool Done;
    }
    struct NavEdge { public NavNode To; public float Cost; public int Type; }

    class Nav
    {
        public List<NavNode> All = new List<NavNode>();
        public Dictionary<Node, NavNode> WebMap = new Dictionary<Node, NavNode>();
        List<Seg> segs; float[][] keys; NavNode[][] nodes;
        struct L4 { public int I; public float SI; public int J; public float SJ; public int Type; }

        static void Link(NavNode a, NavNode b, float c, int type, bool both)
        {
            var e = new NavEdge(); e.To = b; e.Cost = c; e.Type = type; a.E.Add(e);
            if (both) { var f = new NavEdge(); f.To = a; f.Cost = c; f.Type = type; b.E.Add(f); }
        }

        public NavNode At(int si, float s)
        {
            var k = keys[si]; int best = 0; float bd = float.MaxValue;
            int lo = 0, hi = k.Length - 1;
            while (lo < hi) { int mid = (lo + hi) / 2; if (k[mid] < s) lo = mid + 1; else hi = mid; }
            for (int q = Math.Max(0, lo - 1); q <= Math.Min(k.Length - 1, lo + 1); q++) { float d = Math.Abs(k[q] - s); if (d < bd) { bd = d; best = q; } }
            return nodes[si][best];
        }

        public Nav(World w, List<Web> webs, float h0, List<KeyValuePair<int, float>> extra)
        {
            segs = w.Segs; int n = segs.Count;
            var pts = new List<List<float>>();
            for (int i = 0; i < n; i++) { var l = new List<float>(); l.Add(segs[i].A); l.Add(segs[i].B); pts.Add(l); }
            var links = new List<L4>();
            for (int i = 0; i < n; i++)
            {
                Seg si = segs[i];
                for (int e = 0; e < 2; e++)
                {
                    float se = e == 0 ? si.A : si.B; V2 E = si.At(se);
                    for (int j = 0; j < n; j++)
                    {
                        if (j == i) continue; Seg sj = segs[j];
                        if (sj.Hz == si.Hz)
                        {
                            if (sj.C != si.C || sj.N.X != si.N.X || sj.N.Y != si.N.Y) continue;
                            float other;
                            if (Math.Abs(sj.A - se) <= 1.5f) other = sj.A; else if (Math.Abs(sj.B - se) <= 1.5f) other = sj.B; else continue;
                            var lk = new L4(); lk.I = i; lk.SI = se; lk.J = j; lk.SJ = other; lk.Type = 0; links.Add(lk);
                            continue;
                        }
                        float off = sj.Hz ? E.Y - sj.C : E.X - sj.C; if (Math.Abs(off) > 1.5f) continue;
                        float al = sj.Along(E); if (al < sj.A - 1.5f || al > sj.B + 1.5f) continue;
                        float sc = M.Clamp(al, sj.A, sj.B); pts[j].Add(sc);
                        var lc = new L4(); lc.I = i; lc.SI = se; lc.J = j; lc.SJ = sc; lc.Type = 1; links.Add(lc);
                    }
                }
                if (si.Hz && si.N.Y > 0.5f)
                {
                    var xs = new List<float>();
                    if (si.Len < 40) xs.Add((si.A + si.B) * 0.5f);
                    else { for (float x = si.A + 15; x <= si.B - 15; x += 90) xs.Add(x); xs.Add(si.B - 15); }
                    foreach (float x in xs)
                    {
                        int best = -1; int by = int.MaxValue;
                        for (int j = 0; j < n; j++)
                        {
                            Seg sj = segs[j];
                            if (!sj.Hz || sj.N.Y > -0.5f || x < sj.A || x > sj.B || sj.C <= si.C + 25) continue;
                            if (sj.C < by) { by = sj.C; best = j; }
                        }
                        if (best >= 0)
                        {
                            pts[i].Add(x); pts[best].Add(x);
                            var ld = new L4(); ld.I = i; ld.SI = x; ld.J = best; ld.SJ = x; ld.Type = 2; links.Add(ld);
                        }
                    }
                }
            }
            var anchors = new List<L4>(); var anchorNodes = new List<Node>();
            foreach (var web in webs)
                foreach (var nd in web.Nodes)
                {
                    if (!nd.Pinned) continue;
                    if (!nd.Active && !web.Building) continue;
                    for (int j = 0; j < n; j++)
                        if (segs[j].Same(nd.Hwnd, nd.Side, nd.P))
                        {
                            float s = M.Clamp(segs[j].Along(nd.P), segs[j].A, segs[j].B); pts[j].Add(s);
                            var la = new L4(); la.J = j; la.SJ = s; anchors.Add(la); anchorNodes.Add(nd); break;
                        }
                }
            if (extra != null) foreach (var kv in extra) pts[kv.Key].Add(kv.Value);

            keys = new float[n][]; nodes = new NavNode[n][];
            for (int i = 0; i < n; i++)
            {
                var l = pts[i]; l.Sort();
                var k = new List<float>();
                foreach (float v in l) if (k.Count == 0 || v - k[k.Count - 1] > 0.75f) k.Add(v);
                keys[i] = k.ToArray(); nodes[i] = new NavNode[k.Count];
                Seg s = segs[i];
                for (int q = 0; q < k.Count; q++)
                {
                    var nn = new NavNode(); nn.P = s.At(k[q]); nn.N = s.N; nn.H = h0; nn.Hwnd = s.Hwnd; nn.Side = s.Side;
                    nodes[i][q] = nn; All.Add(nn);
                    if (q > 0) Link(nodes[i][q - 1], nn, k[q] - k[q - 1], 0, true);
                }
            }
            foreach (var L in links)
            {
                var a = At(L.I, L.SI); var b = At(L.J, L.SJ);
                if (L.Type == 2) Link(a, b, (b.P.Y - a.P.Y) * 0.5f + 40, 2, false);
                else Link(a, b, L.Type == 1 ? 12 : 1, L.Type, true);
            }
            foreach (var web in webs)
                foreach (var nd in web.Nodes)
                    if (nd.Active || (nd.Pinned && web.Building) || nd.Held)
                    {
                        var nn = new NavNode(); nn.P = nd.P; nn.N = new V2(0, -1); nn.H = 0; nn.Nd = nd;
                        WebMap[nd] = nn; All.Add(nn);
                    }
            foreach (var web in webs)
                foreach (var sp in web.Springs)
                    if (sp.Active)
                    {
                        NavNode a, b;
                        if (WebMap.TryGetValue(sp.A, out a) && WebMap.TryGetValue(sp.B, out b)) Link(a, b, V2.Dist(a.P, b.P) * 1.3f + 0.5f, 3, true);
                    }
            for (int q = 0; q < anchors.Count; q++)
            {
                NavNode wn;
                if (WebMap.TryGetValue(anchorNodes[q], out wn)) Link(wn, At(anchors[q].J, anchors[q].SJ), 4, 4, true);
            }
        }

        public List<NavNode> Path(NavNode s, NavNode g)
        {
            foreach (var a in All) { a.D = float.MaxValue; a.Done = false; a.From = null; a.FromType = -1; }
            s.D = 0;
            // binary heap dijkstra
            var heap = new List<KeyValuePair<float, NavNode>>();
            HPush(heap, 0, s);
            while (heap.Count > 0)
            {
                var top = HPop(heap); var u = top.Value;
                if (u.Done) continue; u.Done = true;
                if (u == g) break;
                foreach (var e in u.E)
                {
                    float nd = u.D + e.Cost;
                    if (nd < e.To.D) { e.To.D = nd; e.To.From = u; e.To.FromType = e.Type; HPush(heap, nd, e.To); }
                }
            }
            if (!g.Done) return null;
            var path = new List<NavNode>();
            for (var c = g; c != null; c = c.From) path.Add(c);
            path.Reverse();
            return path;
        }
        static void HPush(List<KeyValuePair<float, NavNode>> h, float k, NavNode v)
        {
            h.Add(new KeyValuePair<float, NavNode>(k, v)); int i = h.Count - 1;
            while (i > 0) { int p = (i - 1) / 2; if (h[p].Key <= h[i].Key) break; var t = h[p]; h[p] = h[i]; h[i] = t; i = p; }
        }
        static KeyValuePair<float, NavNode> HPop(List<KeyValuePair<float, NavNode>> h)
        {
            var r = h[0]; h[0] = h[h.Count - 1]; h.RemoveAt(h.Count - 1);
            int i = 0;
            while (true)
            {
                int l = 2 * i + 1, rr = l + 1, m = i;
                if (l < h.Count && h[l].Key < h[m].Key) m = l;
                if (rr < h.Count && h[rr].Key < h[m].Key) m = rr;
                if (m == i) break;
                var t = h[m]; h[m] = h[i]; h[i] = t; i = m;
            }
            return r;
        }
    }

    // ------------------------------------------------------------------ behaviour (coroutines)
    partial class Brain
    {
        Game g; Spider sp;
        Stack<IEnumerator> stack = new Stack<IEnumerator>();
        bool waiting = true, goOk;
        public Web MyWeb, BuildingWeb;
        public bool ForceBuild, askedBuild, ForceBalloon; float balloonCd = 400; int weatherWaits; public string State = "init";

        public Brain(Game game, Spider s) { g = game; sp = s; }

        public void Restart() { Cleanup(); stack.Clear(); waiting = true; }
        public bool ReplanNow;                                   // the plan it had was spoiled: decide again straight away

        void Cleanup()
        {
            if (BuildingWeb != null) Abort(BuildingWeb);
            LetGoAll(); sp.Pondering = false; sp.LayFrom = null; sp.HasUp = false; sp.HasFocus = false; sp.HasLook = false; sp.Tilt = 0; sp.Shimmy = 0; sp.Wiggle = false; sp.Limp = false; sp.Air = false; sp.Display = false; sp.Frozen = false; sp.ClimbBack = false; sp.HoldLine = false; g.Trespassing = null;
            g.CastA = null; Prio = 0; Mood = "calm";
            foreach (var f in g.Flies)
            {
                if (f.Taken && f.NetId >= 0 && !f.Dead) g.Send(new Dictionary<string, object> { { "type", "release_fly" }, { "fly", f.NetId } });
                if (f.Carried) f.Dead = true;
                if (!f.Wrapped) f.Taken = false;
            }
        }

        // ---- the watchdog. Behaviour is only as good as its worst dead end, and dead ends only show over hours, so it
        // keeps a status line in the log every minute, notices when the spider has sat in one state without moving
        // for minutes on end, says what was holding it, and shakes it out of it.
        V2 wPos, wWaitP; string wState; float wT, wWaitT, statusT = 30, noWebT; int wLogged; bool desperateLogged;
        void Watch(float dt)
        {
            statusT -= dt;
            if (statusT <= 0)
            {
                statusT = 60;
                M.Log("STATUS " + State + (waiting ? " (waiting: " + sp.Mode + ", route " + (sp.RouteDone ? "done" : "open") + ")" : "") + ", web " + (MyWeb == null ? "none" : Usable(MyWeb) ? "ok" : "unusable")
                    + (BuildingWeb != null ? ", building" : "") + ", silk " + (int)(100 * g.Silk / Math.Max(1, g.SilkCap)) + "%, energy " + (int)g.Energy + ", fatigue " + g.Fatigue.ToString("0.00")
                    + ", fear " + g.Fear.ToString("0.00") + ", rain " + g.Rain.ToString("0.00") + ", prio " + Prio + " at " + (int)sp.Pos.X + "," + (int)sp.Pos.Y);
            }
            // the brain waits for the body to be walking with its route done: if it never is, it waits for ever
            if (waiting) wWaitT += dt; else wWaitT = 0;
            if (V2.Dist(sp.Pos, wWaitP) > 20) { wWaitP = sp.Pos; wWaitT = 0; }      // still getting somewhere: not stuck
            if (MyWeb == null && BuildingWeb == null) noWebT += dt; else { noWebT = 0; desperateLogged = false; }
            if (waiting && sp.Mode == SMode.Fall && wWaitT > 15 && !sp.ClimbBack) { sp.ClimbBack = true; M.Log("STALL: left hanging on a line; climbing back up"); }
            if (waiting && sp.Mode == SMode.Walk && !sp.RouteDone && wWaitT > 30) { sp.SetRoute(null, 0, false); M.Log("STALL: stuck on a route it can't finish; dropping it"); }
            if (V2.Dist(sp.Pos, wPos) > 30 || State != wState) { wPos = sp.Pos; wState = State; wT = 0; wLogged = 0; return; }
            wT += dt;
            if (State != null && State.StartsWith("moult")) return;                 // moulting really does take this long
            if (wT > 300 && wLogged == 0)
            {
                wLogged = 1;
                M.Log("STALL: " + State + " for " + (int)wT + "s without moving (waiting " + waiting + ", mode " + sp.Mode + ", stack " + stack.Count + ", prio " + Prio + ", web " + (MyWeb == null ? "none" : Usable(MyWeb) ? "ok" : "unusable") + ")");
            }
            if (wT > 480 && wLogged == 1 && sp.Mode != SMode.Grab)
            {
                wLogged = 2;
                M.Log("STALL: shaking it off - starting afresh from " + State);
                Prio = 0; sp.Interrupted = false; sp.SetRoute(null, 0, false); if (sp.Mode == SMode.Fall) sp.ClimbBack = true;
                Restart();
            }
        }

        public void Update(float dt)
        {
            Watch(dt);
            if (g.Ko) { if (stack.Count > 0) { Cleanup(); stack.Clear(); } waiting = true; sp.Interrupted = false; return; }
            if (sp.Interrupted) { sp.Interrupted = false; Cleanup(); stack.Clear(); waiting = true; }
            if (!Loom(dt)) Feel(dt);
            // Loom: checked every frame: a fast swipe can come and go between two Mind ticks
            if (!waiting || (sp.Mode == SMode.Walk && sp.RouteDone)) Mind(dt);
            if (waiting)
            {
                if (sp.Mode == SMode.Walk && sp.RouteDone) { waiting = false; stack.Clear(); stack.Push(Life()); }
                else return;
            }
            int guard = 0;
            while (stack.Count > 0 && guard++ < 64)
            {
                var top = stack.Peek();
                if (!top.MoveNext()) { stack.Pop(); continue; }
                var sub = top.Current as IEnumerator;
                if (sub != null) { stack.Push(sub); continue; }
                break;
            }
            if (stack.Count == 0) stack.Push(Life());
        }

        IEnumerator Wait(float s) { float t = 0; while (t < s) { t += g.Dt; yield return null; } }

        IEnumerator GoNode(Node n, float speed)
        {
            goOk = false;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                var route = g.Plan(sp, n, IntPtr.Zero, 0, new V2(0, 0));
                if (route == null) yield break;
                sp.SetRoute(route, speed, false);
                while (!sp.RouteDone) { if (sp.Interrupted) yield break; yield return null; }
                if (sp.Interrupted) yield break;
                if (!sp.RouteFailed) { goOk = true; yield break; }
                yield return null;
            }
        }

        IEnumerator GoSurf(Seg s, float along, float speed)
        {
            goOk = false;
            var route = g.Plan(sp, null, s.Hwnd, s.Side, s.At(along));
            if (route == null) yield break;
            sp.SetRoute(route, speed, false);
            while (!sp.RouteDone) { if (sp.Interrupted) yield break; yield return null; }
            goOk = !sp.RouteFailed && !sp.Interrupted;
        }

        IEnumerator Straight(List<Waypoint> wps, float speed)
        {
            g.FixWebNormals(wps);
            sp.SetRoute(wps, speed, true);
            while (!sp.RouteDone) { if (sp.Interrupted) yield break; yield return null; }
            sp.Air = false;
        }

        List<Waypoint> Two(Waypoint a, Waypoint b) { var l = new List<Waypoint>(); l.Add(a); l.Add(b); return l; }

        public bool Usable(Web w)
        {
            return w != null && w.Hub != null && w.Hub.Active && w.Hub.Deg >= (w.Grows ? 2 : 3) && g.Webs.Contains(w) && g.Anchored(w.Hub);   // a sheet's retreat is held by its tube, not spokes
        }

        void Abort(Web w)
        {
            if (g.Debug) M.Log("ABORT state=" + State + " damaged=" + w.Damaged + " goOk=" + goOk + " interrupted=" + sp.Interrupted);
            w.Building = false;
            if (w.Hub != null) w.Hub.Held = false;
            sp.LayFrom = null; g.CastA = null;
            if (BuildingWeb == w) BuildingWeb = null;
            if (Usable(w)) { MyWeb = w; if (!w.Complete) w.Resume = true; }   // half-built: it'll come back and finish it
        }

        IEnumerator Life()
        {
            yield return Wait(M.R(0.6f, 1.6f));
            if (g.AnimDemo) { yield return AnimDemo(); yield break; }
            if (g.IsJumper) { yield return JumperLife(); yield break; }
            int wanders = 0;
            while (true)
            {
                yield return null;
                if (g.ReadyToMoult && g.Energy > 40 && BuildingWeb == null) { yield return Moult(); continue; }
                if (g.Gravid >= 1 && g.Energy > 40 && BuildingWeb == null) { yield return LayEggs(); continue; }
                // carried or fallen far from its web: a spider has no map of the desktop, so the old web is lost
                if (g.DisplacedT > seenDisplacedT)
                {
                    seenDisplacedT = g.DisplacedT;
                    // only truly lost if it can't find its way back along the surfaces and threads it's on
                    if (MyWeb != null && MyWeb.Hub != null && V2.Dist(sp.Pos, MyWeb.Hub.P) > 420)
                    {
                        if (V2.Dist(sp.Pos, MyWeb.Hub.P) < 1400 && g.Plan(sp, MyWeb.Hub, IntPtr.Zero, 0, new V2(0, 0)) != null)
                            M.Log("HOME: a long way from its web, but it can find its way back");
                        else { M.Log("LOST: ended up far from its web with no way back; starting over here"); g.Abandon(MyWeb); MyWeb = null; wanders = 0; }
                    }
                }
                if (ForceBuild)
                {
                    ForceBuild = false;
                    M.Log("asked to build a web here");
                    askedBuild = true;
                    for (int k = 0; k < 3; k++)
                    {
                        var fw = g.FindSite(sp) ?? g.FindSite(sp, true) ?? g.FindSite(sp, true, true);
                        if (fw == null) { M.Log("no place to anchor a web anywhere"); break; }
                        var old = MyWeb;
                        yield return Build(fw);
                        if (sp.Interrupted) break;
                        if (MyWeb == fw) { if (old != null && old != fw) g.Abandon(old); break; }
                        g.Abandon(fw);
                    }
                    askedBuild = false;
                    continue;
                }
                var lp0 = LandedPrey(500);
                if (lp0 != null) { yield return StalkFly(lp0); continue; }
                var ant0 = AntTarget(350); if (ant0 != null) { yield return HuntAnt(ant0); continue; }
                if (g.Online && (g.Energy < 70 || g.PilferTest) && M.Chance(g.PilferTest ? 1f : 0.15f + 0.7f * g.Hunger))
                {
                    ForeignWeb pw; var pt = PilferTarget(out pw);
                    if (pt != null) { g.PilferTest = false; yield return Pilfer(pw, pt); continue; }
                }
                if (g.Online && g.Energy < 60 && g.Time > scoutCd && M.Chance(0.2f + 0.6f * g.Hunger + 0.3f * g.Curiosity))
                {
                    var sw = ScoutTarget();
                    if (sw != null) { yield return Scout(sw); continue; }
                }
                if (g.Online && raidCd <= 0)
                {
                    raidCd = M.R(60, 120) * (1 - 0.5f * g.Araneophagy);   // spider-eaters go looking for trouble
                    var target = PickRaidTarget();
                    if (target != null) { raidCd = M.R(150, 320); yield return Raid(target); continue; }
                }
                if (MyWeb != null && !MyWeb.Complete && MyWeb.Resume && Usable(MyWeb)) { yield return Build(MyWeb); continue; }
                if (MyWeb != null && Usable(MyWeb))
                {
                    if (homeFor != MyWeb) { homeFor = MyWeb; g.SetHome(MyWeb.Hub.P); }       // it lives here now: its range centres on it
                    string why = RenewReason(MyWeb);
                    if (why != null) { M.Log("WEB " + why); yield return TakeDown(MyWeb); continue; }
                    // the web is never finished in its head: now and then it works on it some more
                    if (WantsToTighten(MyWeb)) { State = "tighten"; yield return Inspect(MyWeb, 5); continue; }
                    if (WantsToGrow(MyWeb)) { yield return GrowSession(MyWeb, MyWeb.Grows ? 10 + (int)(20 * g.Restless) : 1 + (int)(3 * g.Restless), MyWeb.Grows ? "extending the sheet" : "adding to the framework"); continue; }
                    yield return HubLife();
                    if (MyWeb != null) { yield return Outing(); if (MyWeb != null && !sp.Interrupted && M.Chance(0.15f + 0.5f * g.Restless)) yield return Outing(); }
                    continue;
                }
                if (MyWeb != null && MyWeb.Complete && Displaced(MyWeb) < 0.5f)
                {
                    Node tp;
                    if (FindLoose(MyWeb, out tp) != null) { yield return CleanLoose(MyWeb); continue; }
                    if (MyWeb.Advanced ? NeedsRelay(MyWeb) : FindRepair(MyWeb) != null) { M.Log("hub torn out, rebuilding it"); yield return MyWeb.Advanced ? RepairAdvanced(MyWeb) : Repair(MyWeb); if (!Usable(MyWeb)) { g.Abandon(MyWeb); MyWeb = null; } continue; }
                }
                if (MyWeb != null) { g.Abandon(MyWeb); MyWeb = null; }
                if (ForceBalloon || (g.Time > balloonCd && g.Rain < 0.05f && g.Light > 0.5f && M.Chance(g.Stage < Game.AdultStage ? 0.25f : 0.1f)))
                {
                    ForceBalloon = false; balloonCd = g.Time + M.R(600, 1500);
                    yield return Balloon(); continue;
                }
                if ((g.Chill > 0.7f || g.Windy) && weatherWaits < 6 && !g.IsCobweb)
                {
                    // too cold or too blustery to spin: it waits a little, then uses the time to look around instead
                    weatherWaits++;
                    if (weatherWaits == 1) M.Log("WEATHER: " + (g.Windy ? "too windy" : "too cold") + " to spin a web; waiting, and scouting in the lulls");
                    if (weatherWaits % 2 == 1) yield return Linger(g.Windy ? "wait-wind" : "huddle", g.Windy ? "waiting for the wind to drop" : "keeping warm", M.R(6, 12), () => g.Windy || g.Chill > 0.7f);
                    else yield return Scout();
                    continue;
                }
                weatherWaits = 0;
                if (g.Fatigue > 0.7f && g.Hunger < 0.7f && M.Chance(0.6f)) { yield return Rest(); continue; }
                // it looks around before committing: a cautious or hungry spider settles for the first decent spot,
                // a bold, restless, well-fed one explores a good while and so knows of more (and bigger) places
                // and the bigger the web it has in mind, the longer it looks
                int patience = (int)Math.Round((1 + 3 * g.Restless * (0.4f + g.Bold)) * (1 + 0.6f * Math.Max(0, Math.Log(g.Project / 250f))) * (1 - g.Hunger));
                if (g.KnownLength > 6000) patience = patience / 2;           // it already knows the place: no need to go round it again
                patience = Math.Min(patience, g.IsHouse ? 3 : 6);
                if (ReplanNow) { ReplanNow = false; wanders = Math.Max(wanders, patience); }
                if (wanders >= 1 || g.KnownLength > 3000)          // after every leg of looking: is there somewhere good yet?
                {
                    // a spider that has gone a long time without a web stops being choosy: any sound site will do
                    bool desperate = noWebT > 900;
                    if (desperate && !desperateLogged) { desperateLogged = true; M.Log("STALL: no web for " + (int)(noWebT / 60) + " min (last site: " + g.SiteWhy + ", fit " + (int)(g.LastFit * 100) + "%); settling for whatever it can find"); }
                    var w = g.FindSite(sp, desperate || wanders >= patience + 3);
                    if (w == null && desperate) w = g.FindSite(sp, true, true);
                    // it holds out for something like what it had in mind, settling for less the longer it looks (or the hungrier it gets)
                    float need = desperate ? 0 : Math.Max(0, 0.55f - 0.05f * Math.Max(0, wanders - patience) - 0.5f * g.Hunger);
                    if (w != null && g.LastFit < need && !g.IsHouse)
                    {
                        M.Log("SURVEY: the best it knows is a poor fit (" + (int)(g.LastFit * 100) + "%); keeps looking");
                        if (wanders > patience + 4) { g.ProjectTarget *= 0.85f; M.Log("PROJECT: lowering its sights to " + (int)g.ProjectTarget + "px"); }
                        w = null;
                    }
                    if (w != null)
                    {
                        // weigh up the best of what it found, briefly, before committing
                        var opts = new List<V2>(); var ns = new List<SiteNote>(g.SiteNotes); ns.Sort((x, y) => y.Score.CompareTo(x.Score));
                        foreach (var n in ns) { if (opts.Count >= 3) break; opts.Add(n.Hub); }
                        if (opts.Count > 1) { yield return Ponder(opts, 0.6f + 0.3f * opts.Count); if (sp.Interrupted) continue; }
                        wanders = 0; g.ProjectTarget = -1; yield return Build(w); continue;
                    }
                    if (wanders > patience + 2 && g.ProjectTarget > 120) { g.ProjectTarget *= 0.8f; M.Log("PROJECT: nothing that size here (" + g.SiteWhy + "); lowering its sights to " + (int)g.ProjectTarget + "px"); }
                    if (wanders >= patience + 3) g.Explore(90);             // nothing it knows of will do: range further
                }
                if (wanders == 0) M.Log("SURVEY: looking around before building (patience " + patience + ", knows " + (int)g.KnownLength + "px of edges)");
                if (g.Project > 500 && !g.Exploring && !g.IsHouse && wanders < patience) g.Explore(60);        // something big in mind: it ranges widely
                wanders++;
                yield return Scout();
            }
        }

        // Looking for somewhere to build: straight to the nearest stretch of surface it hasn't seen yet (the further and
        // bigger the unknown, the more it pulls; a little randomness so it doesn't always sweep the same way), a quick
        // look round on arrival, and on. Only once it knows everything in range does it fall back to strolling.
        IEnumerator Scout()
        {
            State = "wander";
            Seg best = null; float bestAt = 0, bestW = 0;
            foreach (var s in g.World.Segs)
            {
                if (s.Len < 40) continue;
                var kp = g.KnownPartOf(s);
                // the unknown stretches of this surface: before what it knows of it, after, or all of it
                var gaps = new List<float[]>();
                if (kp == null) gaps.Add(new float[] { s.A, s.B });
                else { if (kp.A - s.A > 40) gaps.Add(new float[] { s.A, kp.A }); if (s.B - kp.B > 40) gaps.Add(new float[] { kp.B, s.B }); }
                foreach (var gp in gaps)
                {
                    float here = M.Clamp(s.Along(sp.Pos), gp[0], gp[1]);
                    // aim a little way into the unknown, so arriving shows the rest of it
                    float at = M.Clamp(here + (here <= gp[0] + 1 ? 1 : -1) * Math.Min(120, (gp[1] - gp[0]) * 0.5f), gp[0] + 5, gp[1] - 5);
                    V2 p = s.At(at); if (!g.World.InMon(p)) continue;
                    if (g.NearRivalGround(p) && Prio == 0) continue;
                    float d = V2.Dist(p, sp.Pos);
                    float wgt = (float)Math.Sqrt(gp[1] - gp[0]) / (1 + d / 350f) * M.R(0.6f, 1.4f) * g.PlaceScore(p);
                    if (wgt > bestW) { bestW = wgt; best = s; bestAt = at; }
                }
            }
            // an old abandoned web nearby is silk going spare: it goes and eats what it can of it first
            Web old = null; float od = 320;
            foreach (var w0 in g.Webs)
            {
                if (!w0.Abandoned || w0.Hub == null || w0.ActiveCount() < 4) continue;
                float d0 = V2.Dist(w0.Hub.P, sp.Pos); if (d0 < od) { od = d0; old = w0; }
            }
            // ...unless it's a sound web of its own kind and it has none: then it moves in and mends it rather than build
            if (old != null && MyWeb == null && old.Grows == g.IsHouse && old.Tangle == g.IsHouse && Usable(old) && Tattered(old) < 0.35f && Displaced(old) < 0.2f && M.Chance(0.6f))
            {
                yield return GoNode(old.Hub, 75);
                if (sp.Interrupted || !goOk || !Usable(old) || !old.Abandoned) yield break;
                old.Abandoned = false; old.Asleep = false; old.Idle = 0; old.BuiltT = g.Time; old.Catches = 0; old.Age = 0;
                if (old.OnLay == null) old.OnLay = g.ChargeSilk;
                MyWeb = old;
                M.Log("ADOPT: an abandoned web, still sound - it moves in and will mend it");
                yield break;
            }
            if (old != null && g.Silk < g.SilkCap * 0.85f && M.Chance(0.7f)) { yield return Recycle(old); yield break; }
            if (best == null) { yield return Wander(); yield break; }
            yield return GoSurf(best, bestAt, 85);
            // a quick look round
            sp.HasLook = true; sp.Look = sp.Pos + V2.FromAngle(M.R(0, 6.28f)) * 80;
            yield return Wait(M.R(0.4f, 1.0f));
            sp.HasLook = false;
        }

        // walking an abandoned web and eating its silk, a patch at a time, until it's had its fill or the web is gone
        IEnumerator Recycle(Web w)
        {
            State = "recycle"; int eaten = 0;
            M.Log("RECYCLE: an abandoned web nearby - eating its silk back");
            for (int k = 0; k < 6; k++)
            {
                Spring near = null; float bd = float.MaxValue;
                foreach (var s in w.Springs) if (s.Active && s.Kind != 3) { float d = V2.Dist((s.A.P + s.B.P) * 0.5f, sp.Pos); if (d < bd) { bd = d; near = s; } }
                if (near == null || g.Silk > g.SilkCap * 0.95f) break;
                Node to = near.A.Pinned ? near.A : near.B.Pinned ? near.B : near.A;
                yield return GoNode(to, 70);
                if (sp.Interrupted || !goOk) break;
                sp.Wiggle = true;
                var bite = new List<Spring>(); foreach (var s in w.Springs) if (s.Active && V2.Dist((s.A.P + s.B.P) * 0.5f, sp.Pos) < 45) bite.Add(s);
                foreach (var s in bite) { g.EatSilk(s); eaten++; yield return Wait(0.06f); if (sp.Interrupted) break; }
                sp.Wiggle = false;
                if (sp.Interrupted) break;
            }
            sp.Wiggle = false;
            if (eaten > 0) M.Log("RECYCLE: ate " + eaten + " old threads (silk " + (int)g.Silk + ")");
        }

        IEnumerator Wander()
        {
            State = "wander";
            var segs = g.World.Segs;
            var cand = new List<Seg>();
            float r = M.R(0, 1);
            foreach (var s in segs)
            {
                if (s.Len < 50) continue;
                float near = V2.Dist(s.At(M.Clamp(s.Along(sp.Pos), s.A, s.B)), sp.Pos);
                if (near > 450 && !g.Exploring) continue;   // explores what is near, not the whole desktop
                if (g.NearRivalGround(s.At((s.A + s.B) / 2)) && Prio == 0 && M.Chance(0.85f)) continue;
                if (r < 0.45f) { if (s.Hwnd != IntPtr.Zero && s.Side == 0) cand.Add(s); }
                else if (r < 0.7f) { if (s.Side == 11 || s.Side == 0) cand.Add(s); }
                else cand.Add(s);
            }
            if (cand.Count == 0) foreach (var s in segs) if (s.Len >= 30) cand.Add(s);
            if (cand.Count > 0)
            {
                // curious: the unknown pulls; settled: it keeps to its home ground. Either way, bad memories push away.
                var ws = new float[cand.Count];
                for (int k = 0; k < cand.Count; k++)
                {
                    V2 mid = cand[k].At((cand[k].A + cand[k].B) / 2f); float fam = g.Familiar(mid);
                    ws[k] = (float)Math.Sqrt((0.6f + (g.Curiosity > 0.5f ? (1 - fam) * 2 * g.Curiosity : fam * 1.5f * (1 - g.Curiosity))) * g.PlaceScore(mid));
                    if (MyWeb == null) ws[k] *= 1 + 2.5f * (1 - g.KnownFrac(cand[k]));        // without a web: surfaces it hasn't looked at yet pull
                }
                int pk = Pick(ws);
                var s = cand[pk < 0 ? M.Rng.Next(cand.Count) : pk];
                float lo = s.A + 15, hi = s.B - 15;
                if (!g.Exploring)
                {
                    // a stroll, not a migration: stay within a few hundred pixels of where it is
                    float here = M.Clamp(s.Along(sp.Pos), s.A, s.B);
                    lo = Math.Max(lo, here - 350); hi = Math.Min(hi, here + 350);
                }
                if (hi > lo) yield return GoSurf(s, M.R(lo, hi), 75);
            }
            yield return Wait(MyWeb == null ? M.R(0.5f, 1.5f) : M.R(3, 9));
        }

        IEnumerator Cast(Node a, Node b)
        {
            g.CastA = a; g.CastB = b;
            float dur = V2.Dist(a.P, b.P) / 260f + 0.5f, t = 0;
            while (t < dur)
            {
                if (sp.Interrupted) { g.CastA = null; yield break; }
                g.CastT = t / dur; t += g.Dt; yield return null;
            }
            g.CastA = null;
        }

        void ActivateChain(Web w, List<Spring> ch, Node a, Node b, float tension)
        {
            foreach (var s in ch)
            {
                foreach (var nd in new Node[] { s.A, s.B })
                    if (!nd.Active && !nd.Pinned && !nd.Held) { nd.P = V2.Lerp(a.P, b.P, nd.U); nd.PP = nd.P; }
            }
            foreach (var s in ch) w.Activate(s, tension);
        }

        IEnumerator Build(Web w)
        {
            bool resume = w.Resume; w.Resume = false;
            State = "build-goto";
            if (!g.Webs.Contains(w)) g.AddWeb(w);
            BuildingWeb = w; w.Building = true; w.OnLay = g.ChargeSilk;
            if (resume) { yield return ResumeBuild(w); yield break; }
            if (g.Debug)
            {
                var sb = new StringBuilder("BUILD verts:");
                foreach (var v in w.Verts) sb.Append(" (" + v.P.X + "," + v.P.Y + " h" + v.Hwnd + " s" + v.Side + ")");
                sb.Append(" hub " + w.Hub.P.X + "," + w.Hub.P.Y + " radials " + w.RadEnd.Count + " spiral " + w.Spiral.Count);
                M.Log(sb.ToString());
                foreach (var x in g.World.Wins) M.Log("  win " + x.H + " " + x.Cls + " " + x.R.L + "," + x.R.T + "," + x.R.R + "," + x.R.B);
                foreach (var x in g.World.Segs) M.Log("  seg h" + x.Hwnd + " s" + x.Side + " c" + x.C + " [" + x.A + "," + x.B + "]");
            }
            int m = w.Verts.Count;
            // remember where every node is meant to sit, so damage while building can be told from the plan
            foreach (var nd in w.Nodes) { nd.Home = nd.P; nd.HasHome = true; }
            buildGiveUps = 0;
            yield return GoNode(w.Verts[0], 95);
            if (!goOk) { Abort(w); yield break; }
            // survey: before committing silk, a spider pauses at the spot, tastes the air and walks the anchor line
            State = "survey";
            yield return Still(M.R(1.5f, 4f));
            if (sp.Interrupted) { Abort(w); yield break; }
            if (m > 1 && w.SurfEdge[0] && M.Chance(0.6f))
            {
                yield return GoNode(w.Verts[1], 70);
                if (sp.Interrupted) { Abort(w); yield break; }
                if (goOk) yield return Still(M.R(0.8f, 2.2f));
                yield return GoNode(w.Verts[0], 80);
                if (!goOk) { Abort(w); yield break; }
            }
            if (!askedBuild && M.Chance(0.1f + (g.Rain > 0.1f ? 0.3f : 0) + (Math.Abs(g.Wind) > 35 ? 0.2f : 0)))
            {
                M.Log("didn't like the feel of this spot, moving on");
                Abort(w); g.AvoidSite(w.Hub.P, 900); g.Abandon(w);
                yield break;
            }
            State = "build-goto";
            // old silk in the way (an abandoned web of mine): reel it in and eat it before starting
            {
                var poly = new V2[m]; for (int i = 0; i < m; i++) poly[i] = w.Verts[i].P;
                var old = new List<Spring>();
                foreach (var ow in g.Webs)
                    if (ow != w && ow.Abandoned)
                        foreach (var s in ow.Springs) if (s.Active && (Game.InPolyPub(poly, s.A.P) || Game.InPolyPub(poly, s.B.P))) old.Add(s);
                if (old.Count > 0)
                {
                    State = "clear-site"; M.Log("clearing " + old.Count + " strands of old silk from the site");
                    sp.Wiggle = true;
                    foreach (var s in old) { if (sp.Interrupted) { sp.Wiggle = false; yield break; } g.EatSilk(s); yield return Wait(0.06f); }
                    sp.Wiggle = false; State = "build-goto";
                }
            }
            // frame
            State = "build-frame";
            g.Track("building a web", () => BuildingWeb == w ? w.ActiveCount() / (float)Math.Max(1, w.Springs.Count) : -1);
            for (int j = 0; j < m; j++)
            {
                if (!w.Verts[0].Pinned && !w.Verts[0].Active) { Abort(w); yield break; }
                Node a = w.Verts[j], b = w.Verts[(j + 1) % m];
                if (!w.SurfEdge[j])
                {
                    yield return Cast(a, b);
                    if (sp.Interrupted) yield break;
                    ActivateChain(w, w.Frame[j], a, b, 0.96f);
                }
                if (j < m - 1)
                {
                    yield return GoNode(b, 85);
                    if (!goOk) { Abort(w); yield break; }
                }
            }
            yield return BuildRest(w, false);
        }

        // back to a web it was interrupted building: look it over first, mend or start again, then carry on
        IEnumerator ResumeBuild(Web w)
        {
            State = "inspect";
            M.Log("RESUME: back to its unfinished web; checking it over");
            yield return GoNode(w.Hub, 70);
            if (sp.Interrupted) yield break;
            if (!goOk) { Abort(w); g.Abandon(w); if (MyWeb == w) MyWeb = null; yield break; }
            yield return Still(M.R(0.8f, 1.8f));                   // feeling the lines
            if (TornApart(w) || w.Tangle) { M.Log("RESUME: too far gone, starting it again"); yield return RestartBuild(w); yield break; }
            if (w.Damaged) { g.Think("it's broken...", 2); yield return MendBuild(w); if (sp.Interrupted) yield break; }
            g.Track("building a web", () => BuildingWeb == w ? w.ActiveCount() / (float)Math.Max(1, w.Springs.Count) : -1);
            yield return BuildRest(w, true);
        }

        // everything after the frame: spokes, hub and scaffold, capture spiral, finishing. Skips what's already laid.
        IEnumerator BuildRest(Web w, bool resume)
        {
            if (TornApart(w)) { yield return RestartBuild(w); yield break; }
            if (w.Damaged) { yield return MendBuild(w); if (sp.Interrupted) yield break; }
            if (w.Tangle)
            {
                yield return BuildTangle(w);
                if (sp.Interrupted || !w.Building) yield break;   // (or it was torn apart and started over)
            }
            else
            {
            // radials
            State = "build-radials";
            w.Hub.Held = true; w.Hub.HoldP = w.Hub.P;
            int nR = w.RadEnd.Count, k0 = 0; float bd = float.MaxValue;
            for (int q = 0; q < nR; q++) { float d = V2.Dist(sp.Pos, w.RadEnd[q].P); if (d < bd) { bd = d; k0 = q; } }
            // proto-hub: lay a single line R[k0] -> hub -> R[opposite] so the centre always hangs on silk
            int kOpp = -1; float bo = 2;
            V2 d0 = (w.RadEnd[k0].P - w.Hub.P).Norm();
            for (int q = 0; q < nR; q++) { float c = V2.Dot(d0, (w.RadEnd[q].P - w.Hub.P).Norm()); if (q != k0 && c < bo) { bo = c; kOpp = q; } }
            var laid = new bool[nR];
            if (resume) for (int q = 0; q < nR; q++) { bool all = true; foreach (var rs in w.Radials[q]) if (!rs.Active) all = false; laid[q] = all; }
            int radFails = 0;
            if (kOpp >= 0 && !(resume && laid[k0] && laid[kOpp]))
            {
                yield return GoNode(w.RadEnd[k0], 110);
                if (!goOk) { Abort(w); yield break; }
                sp.LayFrom = w.RadEnd[k0];
                var line = new List<Waypoint>(); line.Add(Waypoint.OnNode(w.RadEnd[k0])); line.Add(Waypoint.OnNode(w.Hub)); line.Add(Waypoint.OnNode(w.RadEnd[kOpp]));
                g.FixWebNormals(line);
                sp.SetRoute(line, 95, true);
                bool firstDone = false;
                while (!sp.RouteDone)
                {
                    if (sp.Interrupted) yield break;
                    if (!firstDone && sp.RI >= 1) { firstDone = true; ActivateChain(w, w.Radials[k0], w.Hub, w.RadEnd[k0], 0.95f); sp.LayFrom = w.Hub; }
                    yield return null;
                }
                sp.Air = false; sp.LayFrom = null;
                if (!firstDone) ActivateChain(w, w.Radials[k0], w.Hub, w.RadEnd[k0], 0.95f);
                ActivateChain(w, w.Radials[kOpp], w.Hub, w.RadEnd[kOpp], 0.95f);
                laid[k0] = true; laid[kOpp] = true; k0 = kOpp;
            }
            for (int kk = 0; kk < nR; kk++)
            {
                int k = w.Advanced ? RadialOrder(k0, kk, nR) : (k0 + kk) % nR;
                if (laid[k]) continue;
                if (TornApart(w)) { yield return RestartBuild(w); yield break; }
                if (w.Damaged) { yield return MendBuild(w); if (sp.Interrupted) yield break; }
                if (g.SilkLow) { yield return SilkPause(); if (sp.Interrupted) yield break; }
                Node rk = w.RadEnd[k];
                if (!rk.Active && !rk.Pinned) continue;
                yield return GoNode(rk, 110);
                if (sp.Interrupted) yield break;
                if (!goOk) { if (++radFails > 3) { Abort(w); yield break; } continue; }   // skip an unreachable radial rather than give up
                sp.LayFrom = rk;
                yield return Straight(Two(Waypoint.OnNode(rk), Waypoint.OnNode(w.Hub)), 95);
                sp.LayFrom = null;
                if (sp.Interrupted) yield break;
                ActivateChain(w, w.Radials[k], w.Hub, rk, 0.95f);
            }
            w.Hub.Held = false;
            if (w.Advanced && !w.AuxDone) { yield return BuildHubAndAux(w); if (sp.Interrupted) yield break; w.AuxDone = true; }
            // capture spiral, laid from the outside in
            State = "build-spiral";
            Node cur = null;
            foreach (var s in w.Spiral)
            {
                if (TornApart(w)) { yield return RestartBuild(w); yield break; }
                if (w.Damaged) { yield return MendBuild(w); if (sp.Interrupted) yield break; cur = null; State = "build-spiral"; }
                if (g.SilkLow) { yield return SilkPause(); if (sp.Interrupted) yield break; }
                if (s.Active || !s.A.Active || !s.B.Active || s.Broken) continue;
                if (cur != s.A)
                {
                    yield return GoNode(s.A, 105);
                    if (sp.Interrupted) yield break;
                    if (!goOk) { if (g.Debug) M.Log("spiral skip"); continue; }
                }
                if (w.Advanced) EatAuxOutside(w, Math.Min(V2.Dist(s.A.P, w.Hub.P), V2.Dist(s.B.P, w.Hub.P)));
                sp.LayFrom = s.A;
                yield return Straight(Two(Waypoint.OnNode(s.A), Waypoint.OnNode(s.B)), 100);
                sp.LayFrom = null;
                if (sp.Interrupted) yield break;
                w.Activate(s, 1.02f);
                cur = s.B;
            }
            }
            if (w.Advanced) { yield return ClearScaffold(w); if (sp.Interrupted) yield break; }   // the last of the scaffolding, cut and eaten where it hangs
            if (TornApart(w)) { yield return RestartBuild(w); yield break; }
            if (w.Damaged) { yield return MendBuild(w); if (sp.Interrupted) yield break; }
            buildRestarts = 0;
            yield return FinishTension(w);
            if (sp.Interrupted) yield break;
            w.Building = false; w.Complete = true; BuildingWeb = null; w.BuiltT = g.Time;
            g.Journal.Count("webs"); g.Journal.Milestone("first_web", "First web");
            g.BestWebCheck(w);
            if (w.Tangle) g.Journal.Milestone("first_tangle", "First tangle web");
            else if (w.Advanced) g.Journal.Milestone("first_orb", "First full orb web");
            if (w.Variant.Contains("sector")) g.Journal.Milestone("first_sector", "First web with an open sector");
            foreach (var nd in w.Nodes) if (nd.Active || nd.Pinned) { nd.Home = nd.P; nd.HasHome = true; }
            if (Usable(w)) MyWeb = w;
            if (MyWeb == w && w.Damaged)
            {
                M.Log("BUILD: finished; now patching the sticky silk that broke while building");
                yield return w.Advanced ? RepairAdvanced(w) : Repair(w);
                if (sp.Interrupted) yield break;
            }
            if (MyWeb == w) { yield return GoNode(w.Hub, 60); }
        
        }

        IEnumerator HubLife()
        {
            State = "hub";
            var w = MyWeb;
            // a big sheet with a second retreat: sometimes it keeps watch from there, nearer the far side of the sheet
            Node station = w.Hub;
            if (w.Retreat2 != null && w.Retreat2.Active && w.Retreat2.Deg >= 2 && M.Chance(0.35f)) station = w.Retreat2;
            yield return GoNode(station, 60);
            if (!goOk) { if (!Usable(w)) MyWeb = null; yield break; }
            if (M.Chance(0.3f)) g.Think(g.Energy < 50 ? "so hungry..." : "waiting for flies");
            float t = 0, leave = M.R(8, 22) * (1.5f - g.Restless) * g.HubStay;
            while (true)
            {
                if (!Usable(w)) { MyWeb = null; sp.HasUp = false; yield break; }
                sp.HasUp = true; sp.UpOverride = new V2(1, 0); sp.Facing = hubFacing;
                if (g.MaleBusy) { sp.HasFocus = true; sp.Focus = g.Male.Pos; t = Math.Min(t, leave - 5); yield return null; continue; }   // a suitor plucking at the edge: she holds still and attends
                var f = g.CaughtOn(w);
                if (f != null && !f.Wrapped && g.Energy > 98 && Larder(w) >= 6)
                {
                    // gorged and the larder is full: let it struggle free
                    f.Ignored = true; if (f.NetId < 0 || ignoredLog.Add(f.NetId)) M.Log("full, ignoring a " + f.Kind + " in the web");
                    f = null;
                }
                if (f != null)
                {
                    sp.HasUp = false;
                    yield return Hunt(f);
                    sp.HasFocus = false; sp.Wiggle = false;
                    yield return GoNode(station, 60);
                    if (!goOk) yield break;
                    continue;
                }
                var lp = LandedPrey(420);
                if (lp != null)
                {
                    // a fly resting on a window edge nearby: worth leaving the web for
                    sp.HasUp = false; sp.HasFocus = false;
                    yield return StalkFly(lp);
                    if (sp.Interrupted) yield break;
                    yield return GoNode(station, 65);
                    if (!goOk) yield break;
                    State = "hub";
                    continue;
                }
                repairT -= g.Dt;
                if (repairT <= 0)
                {
                    repairT = 1.5f;
                    if (Displaced(w) > 0.25f) { sp.HasUp = false; yield break; }   // wrecked: let Life decide to rebuild
                    Node tip;
                    if (FindLoose(w, out tip) != null)
                    {
                        sp.HasUp = false;
                        yield return CleanLoose(w);
                        if (sp.Interrupted) yield break;
                        yield return GoNode(w.Hub, 70);
                        if (!goOk) yield break;
                        State = "hub";
                        continue;
                    }
                    if (w.Advanced ? NeedsRelay(w) : FindRepair(w) != null)
                    {
                        sp.HasUp = false;
                        yield return w.Advanced ? RepairAdvanced(w) : Repair(w);
                        if (sp.Interrupted) yield break;
                        yield return GoNode(w.Hub, 70);
                        if (!goOk) yield break;
                        State = "hub";
                        continue;
                    }
                }
                var intr = Intruder(w);
                if (intr != null && sp.Mode == SMode.Walk) yield return WarnOff(w, intr);
                if (g.Time > shakeCd && g.Rain < 0.05f && sp.Mode == SMode.Walk && g.WetShare(w) > 0.35f)
                {
                    // rain's over: bounce the web so the beads fall instead of weighing it down
                    shakeCd = g.Time + M.R(60, 120);
                    State = "shake"; M.Log("shaking the rain off the web");
                    for (int k = 0; k < 3; k++)
                    {
                        if (sp.Interrupted) yield break;
                        g.ShakeWeb(w, 1 - k * 0.25f);
                        yield return Wait(M.R(0.35f, 0.6f));
                    }
                    State = "hub";
                }
                if (g.Time > drinkCd && sp.Mode == SMode.Walk)
                {
                    drinkCd = g.Time + M.R(70, 160);
                    Spring wet = null; float bw = 0.45f;
                    foreach (var s in w.Springs) if (s.Active && s.Wet > bw && V2.Dist((s.A.P + s.B.P) * 0.5f, sp.Pos) < 30) { bw = s.Wet; wet = s; }
                    if (wet != null)
                    {
                        // sip the droplets beaded on the silk next to the hub
                        State = "drink"; M.Log("drinking dew off the silk");
                        float dt2 = 0, dur = M.R(2.5f, 5f);
                        while (dt2 < dur) { if (sp.Interrupted) yield break; sp.HasFocus = true; sp.Focus = V2.Lerp(wet.A.P, wet.B.P, 0.5f); wet.Wet = Math.Max(0, wet.Wet - g.Dt * 0.3f); dt2 += g.Dt; yield return null; }
                        sp.HasFocus = false; State = "hub";
                    }
                }
                // the small life of a spider at its hub
                fidgetT -= g.Dt;
                PFly buzz = null; float bd = 150;
                foreach (var pf in g.SeenFlies.Values) if (pf.State == "free" && g.Time - pf.T < 0.6f && V2.Dist(pf.Pos, sp.Pos) < bd) { bd = V2.Dist(pf.Pos, sp.Pos); buzz = pf; }
                if (buzz != null) { sp.HasFocus = true; sp.Focus = buzz.Pos; } else sp.HasFocus = false;   // feels the wingbeats, turns its forelegs that way
                // a fly buzzing close past the web: now and then she doesn't just turn - she darts a little way out
                // toward it and waits there, forelegs up, ready
                if (buzz != null && bd < 120 && g.Time > poiseCd && g.Energy < 95 && M.Chance(g.Dt * 0.6f))
                {
                    poiseCd = g.Time + M.R(8, 20);
                    Node tn = null; float tb = float.MaxValue, lim = Math.Min(90 * sp.S, w.Extent() * 0.6f);
                    foreach (var n in w.Nodes) if (n.Active && V2.Dist(n.P, w.Hub.P) < lim) { float dd = V2.Dist(n.P, buzz.Pos); if (dd < tb) { tb = dd; tn = n; } }
                    if (tn != null && V2.Dist(tn.P, sp.Pos) > 15)
                    {
                        State = "poised"; sp.HasUp = false; int bid = buzz.Id;
                        yield return GoNode(tn, 190);
                        if (sp.Interrupted) yield break;
                        float pt = 0, pd = M.R(1.5f, 4f);
                        while (pt < pd && g.CaughtOn(w) == null)
                        {
                            if (sp.Interrupted) { sp.Display = false; yield break; }
                            PFly b2; if (g.SeenFlies.TryGetValue(bid, out b2)) { sp.HasFocus = true; sp.Focus = b2.Pos; }
                            sp.Display = pt < 0.8f; pt += g.Dt; yield return null;
                        }
                        sp.Display = false;
                        if (g.CaughtOn(w) == null) { yield return GoNode(station, 55); if (!goOk) yield break; }
                        State = "hub"; continue;
                    }
                }
                // a gust, or something brushing the silk, sets it trembling: she rushes out to the spot, feels about,
                // finds nothing, and goes back
                if (g.Time > alarmCd && sp.Mode == SMode.Walk && M.Chance(g.Dt * (Math.Abs(g.Wind) > 35 ? 0.05f : 0.01f)))
                {
                    alarmCd = g.Time + M.R(40, 120);
                    Node an = null; float ext = w.Extent();
                    for (int k = 0; k < 10 && an == null; k++) { var n = w.Nodes[M.Rng.Next(w.Nodes.Count)]; float dh = V2.Dist(n.P, w.Hub.P); if (n.Active && dh > ext * 0.35f && dh < ext * 0.8f) an = n; }
                    if (an != null)
                    {
                        State = "alarm"; sp.HasUp = false; M.Log("felt something on the web; rushing out to check");
                        yield return GoNode(an, 220);
                        if (sp.Interrupted) yield break;
                        float pt = 0; int sg = 1;
                        while (pt < M.R(0.5f, 1f)) { if (sp.Interrupted) yield break; sg = -sg; g.FlexWeb(w, sp.U, sg * 0.4f); sp.Wiggle = true; pt += g.Dt; yield return null; }
                        sp.Wiggle = false;
                        if (g.CaughtOn(w) == null)
                        {
                            g.Think(M.Chance(0.5f) ? "...nothing" : "just the wind", 1.8f);
                            yield return Wait(M.R(0.5f, 1.5f));
                            yield return GoNode(station, 75); if (!goOk) yield break;
                        }
                        State = "hub"; continue;
                    }
                }
                if (fidgetT <= 0)
                {
                    fidgetT = M.R(2, 5);
                    float r = M.R(0, 1);
                    if (r < 0.25f) hubFacing = -hubFacing;                                  // shifts its grip and turns round
                    else if (r < 0.5f)
                    {
                        State = "pluck";                                                    // plucks the radials to test the web
                        float pt = 0; int sg = 1;
                        while (pt < 0.6f) { if (sp.Interrupted) yield break; sp.Wiggle = true; sg = -sg; g.FlexWeb(w, sp.U, sg * 0.7f); pt += g.Dt; yield return null; }
                        sp.Wiggle = false; State = "hub";
                    }
                    else if (r < 0.68f)
                    {
                        State = "groom";
                        float gt = 0, gd = M.R(1.2f, 2.5f);
                        while (gt < gd) { if (sp.Interrupted) yield break; sp.HasFocus = true; sp.Focus = sp.Pos + sp.F * (6 * sp.S); sp.Wiggle = true; gt += g.Dt; yield return null; }
                        sp.Wiggle = false; sp.HasFocus = false; State = "hub";
                    }
                    else if (r < 0.85f && w.Radials.Count > 0)
                    {
                        // a short patrol out along a radial and back
                        var ch = w.Radials[M.Rng.Next(w.Radials.Count)];
                        Node pn = null;
                        if (ch.Count > 0) { var ps = ch[Math.Min(ch.Count - 1, (int)(ch.Count * M.R(0.35f, 0.7f)))]; if (ps.Active) pn = ps.A; }
                        if (pn != null && pn.Active)
                        {
                            State = "patrol"; sp.HasUp = false;
                            yield return GoNode(pn, 75);
                            if (sp.Interrupted) yield break;
                            yield return Wait(M.R(0.6f, 2f));
                            yield return GoNode(w.Hub, 75);
                            if (!goOk) yield break;
                            State = "hub";
                        }
                    }
                    else if (r < 0.93f && w.Deco == null && !w.Tangle && g.Energy > 55)
                    {
                        // content and well fed: lays a zig-zag band of bright silk above and below the hub
                        State = "decorate"; M.Log("decorating the web with a zig-zag band");
                        w.Deco = new List<V2>(); w.DecoN = 0;
                        float S = sp.S, amp = 4 * S;
                        foreach (float side in new float[] { -1, 1 })
                        {
                            float len = M.R(22, 40) * S; V2 prev = new V2(0, side * 7 * S); int k = 0;
                            for (float y = 7 * S + 3 * S; y < len; y += 3 * S, k++)
                            {
                                V2 nx = new V2(((k & 1) == 0 ? amp : -amp) * M.R(0.6f, 1.1f) * (y / len * 0.6f + 0.4f), side * y);
                                w.Deco.Add(prev); w.Deco.Add(nx); prev = nx;
                            }
                        }
                        float dt2 = 0;
                        while (w.DecoN < w.Deco.Count)
                        {
                            if (sp.Interrupted) yield break;
                            dt2 += g.Dt; if (dt2 > 0.35f) { dt2 = 0; w.DecoN += 2; }
                            int tip = Math.Min(w.DecoN, w.Deco.Count - 1);
                            sp.HasFocus = true; sp.Focus = w.Hub.P + w.Deco[tip]; sp.Wiggle = true;
                            yield return null;
                        }
                        sp.Wiggle = false; sp.HasFocus = false; State = "hub";
                    }
                    else { var lg = sp.Legs[M.Rng.Next(8)]; if (!lg.Lost) lg.Twitch = M.R(0.3f, 0.6f); }
                }
                t += g.Dt;
                if (t > leave || g.ReadyToMoult || g.Gravid >= 1) { sp.HasUp = false; yield break; }
                yield return null;
            }
        }

        Web homeFor; float repairT, drinkCd, poiseCd = 10, alarmCd = 30, fidgetT = 3, seenDisplacedT = -999; int hubFacing = 1; public float HandledBreakT; HashSet<int> ignoredLog = new HashSet<int>();

        // A broken strand is re-laid only between points that are still where they belong; a node that fell away
        // entirely is re-laid at its old spot. Dangling remnants are eaten first (CleanLoose), never tied back in.
        Spring FindRepair(Web w)
        {
            var anch = g.AnchoredSet(); V2 sh = Shift(w);
            Spring best = null; int bk = 99;
            foreach (var s in w.Springs)
            {
                if (!s.Broken || s.Repaired || s.Kind >= bk) continue;
                bool aOk = Good(s.A, anch, sh), bOk = Good(s.B, anch, sh);
                if ((aOk && (bOk || Gone(s.B))) || (bOk && Gone(s.A))) { best = s; bk = s.Kind; }
            }
            return best;
        }

        Spring RepairFrom(Web w, Node cur)
        {
            var anch = g.AnchoredSet(); V2 sh = Shift(w);
            Spring best = null; int bk = 99;
            foreach (var s in w.Springs)
            {
                if (!s.Broken || s.Repaired || s.Kind >= bk || (s.A != cur && s.B != cur)) continue;
                Node o = s.A == cur ? s.B : s.A;
                if (Good(o, anch, sh) || Gone(o)) { best = s; bk = s.Kind; }
            }
            return best;
        }

        IEnumerator Repair(Web w)
        {
            State = "repair";
            Node cur = null;
            for (int fixes = 0; fixes < 60; fixes++)
            {
                Spring b = cur != null ? RepairFrom(w, cur) : null;     // keep going outward from a node just re-laid
                if (b == null) b = FindRepair(w);
                if (b == null) { if (fixes > 0) { M.Log("re-spun " + fixes + " strands"); yield return Tighten(w); } yield break; }
                b.Repaired = true;
                var anch = g.AnchoredSet(); V2 sh = Shift(w);
                Node a = b.A, c = b.B;
                bool aOk = Good(a, anch, sh), cOk = Good(c, anch, sh);
                if ((!aOk && cOk) || (aOk && cOk && V2.Dist(sp.Pos, c.P) < V2.Dist(sp.Pos, a.P))) { var tmp = a; a = c; c = tmp; }
                if (cur != null && (b.A == cur || b.B == cur)) { a = cur; c = b.A == cur ? b.B : b.A; }
                yield return GoNode(a, 85);
                if (sp.Interrupted) yield break;
                if (!goOk) continue;
                bool restore = Gone(c);
                if (restore) { c.P = c.Home + sh; c.PP = c.P; }
                sp.LayFrom = a;
                yield return Straight(Two(Waypoint.OnNode(a), Waypoint.OnNode(c)), 70);
                sp.LayFrom = null;
                if (sp.Interrupted) yield break;
                if (!(c.Active || c.Pinned || restore)) { cur = null; continue; }
                if (restore) c.RestoredT = g.Time;
                cur = restore ? c : null;
                var ns = w.AddSpring(a, c, b.Kind);
                w.Activate(ns, b.Kind == 2 ? 1.02f : 0.97f);
                g.RebuildActiveNow();
            }
        }

        IEnumerator Hunt(Fly f)
        {
            State = "hunt";
            f.Taken = true;
            if (f.Sp == null) { f.Taken = false; yield break; }
            var w = f.Sp.W;
            bool larder = f.Wrapped;
            // locate by vibration: turn toward the shaking thread, a moment's pause, then the rush
            sp.HasFocus = true; sp.Focus = f.P;
            yield return Wait(larder ? 0.2f : M.R(0.12f, 0.4f));
            if (f.Sp == null) { f.Taken = false; sp.HasFocus = false; yield break; }
            Node n = V2.Dist(sp.Pos, f.Sp.A.P) < V2.Dist(sp.Pos, f.Sp.B.P) ? f.Sp.A : f.Sp.B;
            yield return GoNode(n, larder ? 90 : 210);                 // the rush
            if (!goOk || f.Sp == null) { f.Taken = false; yield break; }
            if (f.Kind == "wasp" && !larder) { yield return CutLoose(f); yield break; }
            var wp2 = new Waypoint(); wp2.Sp = f.Sp; wp2.H = 0;
            float len = Math.Max(1, V2.Dist(f.Sp.A.P, f.Sp.B.P));
            float back = 7 * sp.S / len;
            wp2.St = n == f.Sp.A ? Math.Max(0, f.St - back) : Math.Min(1, f.St + back);
            wp2.P = V2.Lerp(f.Sp.A.P, f.Sp.B.P, wp2.St);
            yield return Straight(Two(Waypoint.OnNode(n), wp2), larder ? 60 : 120);
            if (sp.Interrupted || f.Sp == null) { f.Taken = false; yield break; }
            if (g.Online && f.NetId >= 0)
            {
                yield return ClaimFly(f.NetId);
                if (!claimOk) { f.Taken = false; f.Dead = true; yield break; }
            }
            float t = 0;
            if (!larder && g.IsHouse)
            {
                // a house spider doesn't wrap: it bites, hangs on while the venom works, then drags the prey home
                sp.LungeT = 0.25f;
                float hold = f.Kind == "moth" || f.Kind == "bee" ? 2.2f : f.Kind == "gnat" ? 0.5f : 1.2f;
                g.Track("holding on", () => State == "hunt" && t < hold ? t / hold : -1);
                while (t < hold)
                {
                    if (f.Sp == null || sp.Interrupted) { f.Taken = false; sp.HasFocus = false; yield break; }
                    sp.HasFocus = true; sp.Focus = f.P; sp.Wiggle = ((int)(t * 6)) % 2 == 0;
                    t += g.Dt; yield return null;
                }
                sp.Wiggle = false;
                g.NotePlace(w.Hub.P, "catch"); w.Catches++; w.LastCatchT = g.Time; w.Idle = 0; w.Wear = Math.Min(1, w.Wear + 0.02f);
                State = "drag";
                M.Log("HUNT: bit the " + f.Kind + " and drags it back to the funnel");
            }
            else if (!larder)
            {
                sp.LungeT = 0.25f;                                   // venomous bite first, then the wrap
                float wrapT = f.Kind == "moth" || f.Kind == "butterfly" ? 3.6f : f.Kind == "gnat" ? 1.1f : 2.2f;
                g.Track("wrapping the " + f.Kind, () => State == "hunt" && !f.Wrapped ? t / wrapT : -1);
                t = 0;
                while (t < wrapT)
                {
                    if (f.Sp == null || sp.Interrupted) { f.Taken = false; sp.HasFocus = false; sp.Wiggle = false; yield break; }
                    sp.HasFocus = true; sp.Focus = f.P; sp.Wiggle = true; f.Wrap = t / wrapT;
                    t += g.Dt; yield return null;
                }
                f.Wrapped = true; f.Wrap = 1; sp.Wiggle = false;
                g.NotePlace(w.Hub.P, "catch"); w.Catches++; w.LastCatchT = g.Time; w.Idle = 0; w.Wear = Math.Min(1, w.Wear + 0.02f);
                if (g.Energy > 96 && g.Online && f.NetId >= 0)
                {
                    // not hungry: leave the bundle hanging in the web for later
                    g.Send(new Dictionary<string, object> { { "type", "wrap_fly" }, { "fly", f.NetId } });
                    f.Taken = false; sp.HasFocus = false;
                    M.Log("wrapped a " + f.Kind + " and left it in the larder (energy " + (int)g.Energy + ")");
                    yield break;
                }
            }
            // cut it loose and carry it to the hub to feed
            if (w.Hub != null && Usable(w) && V2.Dist(f.P, w.Hub.P) > 25)
            {
                if (g.Online && f.NetId >= 0) g.Send(new Dictionary<string, object> { { "type", "carry_fly" }, { "fly", f.NetId } });
                f.Sp = null; f.Carried = true; sp.HasFocus = false;
                yield return GoNode(w.Hub, g.IsHouse ? 90 : 80);
                if (sp.Interrupted) yield break;
                State = "hunt";
            }
            float eatT = f.Kind == "moth" || f.Kind == "bee" ? 6.5f : f.Kind == "gnat" ? 2f : 4f;
            g.Track("eating the " + f.Kind, () => State == "hunt" && !f.Dead ? t / eatT : -1);
            t = 0;
            while (t < eatT)
            {
                if (sp.Interrupted) { sp.HasFocus = false; yield break; }
                sp.HasFocus = true; sp.Focus = f.P;
                f.Eat = t / eatT * 0.6f; t += g.Dt; yield return null;
            }
            if (g.Online && f.NetId >= 0) { yield return HubMealWait(f.NetId); if (sp.Interrupted) { sp.HasFocus = false; yield break; } }
            f.Dead = true; sp.HasFocus = false;
            if (g.Online && f.NetId >= 0) g.Send(new Dictionary<string, object> { { "type", "eat_fly" }, { "fly", f.NetId } });
            else if (!g.Online) g.Energy = Math.Min((float)Rules.MaxEnergy, g.Energy + (float)Rules.FlyEnergy * Game.PreyMeal(f.Kind));
            g.DropHusk(f.P, f.Kind, false);
            g.AddGrowth(Game.PreyMeal(f.Kind));
            g.Journal.Ate(f.Kind);                        // the sucked-dry remains are cut away and dropped
            M.Log("fed on a " + (larder ? "stored " : "") + f.Kind + ", dropped the husk");
            // clean the chelicerae and front legs
            State = "groom";
            sp.HasFocus = true; sp.Focus = sp.Pos + sp.F * (6 * sp.S); sp.Wiggle = true;
            yield return Wait(M.R(1.5f, 3f));
            sp.Wiggle = false; sp.HasFocus = false;
        }
    }

    // ------------------------------------------------------------------ overlay window
#if MAC
    class Overlay { public IntPtr Handle; }
#else
    class Overlay : Form
    {
        public Overlay()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            Text = "Desk Spider"; AutoScaleMode = AutoScaleMode.None;
        }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x80 | 0x08000000 | 0x8; return cp; }
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x02E0) return;                               // WM_DPICHANGED: we handle physical pixels ourselves
            if (m.Msg == 0x0021) { m.Result = (IntPtr)3; return; }     // WM_MOUSEACTIVATE -> MA_NOACTIVATE
            base.WndProc(ref m);
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }
    }
#endif

    // ------------------------------------------------------------------ game
    partial class Game
    {
        public World World = new World();
        public Canvas Cv = new Canvas();
        public Overlay Form;
        public List<Web> Webs = new List<Web>();
        public List<Spring> ActiveSprings = new List<Spring>();
        public List<Fly> Flies = new List<Fly>();
        public Spider Sp; public Brain Br;
        public int FrameNo; public float Dt, Time;
        public Node CastA, CastB; public float CastT;
        public float Scale = 1.3f; public bool HaloOn = true, Paused; public int SimSpeed = 1;

#if !MAC
        NotifyIcon tray; ContextMenuStrip menu; FlyPanel flyPanel;
#endif
        public float FlyStream;      // flies released per minute by the feeding stream (0 = off)
        float flyStreamAcc;
        public void ReleaseFlies(int n)
        {
            HandFed(n);
            if (Online) Send(new Dictionary<string, object> { { "type", "spawn_flies" }, { "count", n } });
            else for (int i = 0; i < n; i++) SpawnFly();
        }
        Stopwatch sw = Stopwatch.StartNew(); double last;
        V2 cursor, lastCursor, cursorVel; bool dragSpider; Node dragNode; V2 grabOff;
        bool hoverSpider; Spring hoverSpring; bool cursorHand;
        float flyTimer = 5, monTimer, topTimer;

        uint cDust = Canvas.Col(170, 150, 140, 120);
        public void ApplyColor() { cSpider = Canvas.Col(255, Rgb[0], Rgb[1], Rgb[2]); cDim = Canvas.Col(150, Rgb[0], Rgb[1], Rgb[2]); }
        uint AgedSpiral(float wear) { int k = (int)(wear * 60); return Canvas.Col(180 - k, 236 - k, 236 - k, 242 - k * 3 / 2); }
        uint cMothBody = Canvas.Col(255, 110, 92, 70), cMothWing = Canvas.Col(230, 205, 190, 160), cWaspBody = Canvas.Col(255, 225, 180, 30);
        uint cSpider, cDim, cHalo, cSilk, cSpiral, cDrag, cSilkHalo, cFly, cWing, cHover;

        public void Start()
        {
            ApplyColor(); cHalo = Canvas.Col(120, 30, 16, 10);
            cSilk = Canvas.Col(220, 236, 236, 242); cSpiral = Canvas.Col(180, 236, 236, 242); cDrag = Canvas.Col(150, 236, 236, 242);
            cSilkHalo = Canvas.Col(65, 0, 0, 0); cFly = Canvas.Col(255, 24, 24, 24); cWing = Canvas.Col(150, 200, 212, 232);
            cHover = Canvas.Col(255, 90, 180, 255);

            World.ScanMonitors();
            Form = new Overlay();
#if MAC
            Form.Handle = MacPlat.CreateOverlay();
            World.Self = Form.Handle;
            ResizeCanvas();
            BuildMacMenu();
#else
            IntPtr h = Form.Handle;
            World.Self = h;
            ResizeCanvas();
            Form.MouseDown += OnMouseDown;
            Form.MouseUp += OnMouseUp;
            BuildTray();
#endif

            RC pm = World.Mons[0];
            foreach (var m in World.Mons) if (m.Contains(0, 0)) pm = m;
            float x = (pm.L + pm.R) / 2f + M.R(-200, 200);
            Sp = new Spider(this, Scale, new V2(x, pm.T + 20));
            Sp.Mode = SMode.Fall; Sp.Rope = true; Sp.RopeP = new V2(x, pm.T); Sp.RopeH = IntPtr.Zero; Sp.RopeSide = 10; Sp.RopeLen = 15; Sp.RopeMode = 1;
            if (ArgHasAt)
            {
                // a spiderling that stayed: it starts where the egg sac was and drops to the nearest surface
                Sp = new Spider(this, Scale, ArgAt); Sp.Mode = SMode.Fall; Sp.Rope = false;
            }
            Br = new Brain(this, Sp);
            if (Debug) { Br.ForceBuild = !File.Exists(Path.Combine(Plat.DataDir, "survey.flag")); SimSpeed = 3; }
            if (AnimDemo) { Br.ForceBuild = false; SimSpeed = 1; AnimDemoOn = true; }   // survey.flag: let it explore and choose by itself
#if MAC
            NetStart();
#else
            Native.timeBeginPeriod(1);
            NetStart();
            Application.Idle += OnIdle;
#endif
        }

        void ResizeCanvas()
        {
            int w = World.V.R - World.V.L, h = World.V.B - World.V.T;
            Cv.Create(World.V.L, World.V.T, w, h);
#if MAC
            MacPlat.SetFrame(Form.Handle, World.V.L, World.V.T, World.V.R, World.V.B);
#else
            Native.SetWindowPos(Form.Handle, new IntPtr(-1), World.V.L, World.V.T, w, h, 0x0010);
#endif
        }

        // ---------------- tray
#if MAC
        public void Notify(string msg) { M.Log("notify: " + msg); }

        void BuildMacMenu()
        {
            var menu = MacPlat.NewMenu();
            MacPlat.AddItem(menu, "Release a fly", delegate { if (Online) Send(new Dictionary<string, object> { { "type", "spawn_fly" } }); else SpawnFly(); });
            MacPlat.AddItem(menu, "Release 10 flies", delegate { ReleaseFlies(10); });
            MacPlat.AddItem(menu, "Release 50 flies", delegate { ReleaseFlies(50); });
            IntPtr streamItem = IntPtr.Zero;
            streamItem = MacPlat.AddItem(menu, "Keep releasing flies", delegate { FlyStream = FlyStream > 0 ? 0 : 30; MacPlat.SetChecked(streamItem, FlyStream > 0); });
            MacPlat.AddItem(menu, "Build a web now", delegate { if (Br.BuildingWeb != null) M.Log("menu: already building"); else { Br.ForceBuild = true; Br.Restart(); } });
            MacPlat.AddItem(menu, "Invite a mate", delegate { InviteMate(); });
            MacPlat.AddItem(menu, "Show/hide thoughts", delegate { ShowThoughts = !ShowThoughts; });
            MacPlat.AddItem(menu, "Skip ahead 6 hours", delegate { Send(new Dictionary<string, object> { { "type", "clock_test" } }); });
            MacPlat.AddItem(menu, "Change the weather", delegate { Send(new Dictionary<string, object> { { "type", "weather_test" } }); });
            MacPlat.AddItem(menu, "Clear all webs", delegate { ClearWebs(); });
            var size = MacPlat.AddSubmenu(menu, "Spider size");
            foreach (var kv in new KeyValuePair<string, float>[] {
                new KeyValuePair<string,float>("Small", 1.0f), new KeyValuePair<string,float>("Medium", 1.3f),
                new KeyValuePair<string,float>("Large", 1.8f), new KeyValuePair<string,float>("Huge", 2.5f) })
            {
                float s = kv.Value;
                MacPlat.AddItem(size, kv.Key, delegate { Scale = s; Sp.SetScale(BodyScale); });
            }
            var speed = MacPlat.AddSubmenu(menu, "Simulation speed");
            foreach (int sv in new int[] { 1, 2, 4 }) { int v = sv; MacPlat.AddItem(speed, v + "x", delegate { SimSpeed = v; }); }
            IntPtr halo = IntPtr.Zero, pause = IntPtr.Zero, peaceM = IntPtr.Zero;
            peaceM = MacPlat.AddItem(menu, "Housemates get along", delegate { Peace = !Peace; MacPlat.SetChecked(peaceM, Peace); });
            MacPlat.SetChecked(peaceM, Peace);
            halo = MacPlat.AddItem(menu, "Contrast outline", delegate { HaloOn = !HaloOn; MacPlat.SetChecked(halo, HaloOn); });
            MacPlat.SetChecked(halo, HaloOn);
            pause = MacPlat.AddItem(menu, "Pause", delegate { Paused = !Paused; MacPlat.SetChecked(pause, Paused); });
            MacPlat.AddSeparator(menu);
            MacPlat.AddItem(menu, "Quit", delegate { SaveSelf(); Net.Stop(); if (!IsChild) Net.StopHub(); MacPlat.Quit(); });
            MacPlat.InstallStatusMenu("\uD83D\uDD77", menu);
        }

        // one frame of the Mac main loop
        public void MacFrame()
        {
            double now = sw.Elapsed.TotalSeconds;
            float dt = (float)Math.Min(0.05, Math.Max(0.001, now - last)); last = now;
            try
            {
                if (!Paused) for (int k = 0, steps = Math.Max(Online ? TimeScale : 1, SimSpeed); k < steps; k++) Update(dt);
                Render();
            }
            catch (Exception ex) { M.Log(ex.ToString()); }
        }
#else
        void BuildTray()
        {
            if (IsChild) return;                              // the youngsters share their mother's tray icon
            menu = new ContextMenuStrip();
            menu.Items.Add("Skip ahead 6 hours", null, delegate { Send(new Dictionary<string, object> { { "type", "clock_test" } }); });
            menu.Items.Add("Change the weather", null, delegate { Send(new Dictionary<string, object> { { "type", "weather_test" } }); });
            menu.Items.Add("Release a fly", null, delegate { if (Online) Send(new Dictionary<string, object> { { "type", "spawn_fly" } }); else SpawnFly(); });
            menu.Items.Add("Release 10 flies", null, delegate { ReleaseFlies(10); });
            var styleMenu = new ToolStripMenuItem("Web style");
            var advItem = new ToolStripMenuItem("Advanced (realistic orb)") { Checked = !LegacyWebs };
            var legItem = new ToolStripMenuItem("Legacy (original)") { Checked = LegacyWebs };
            advItem.Click += delegate { LegacyWebs = false; advItem.Checked = true; legItem.Checked = false; SaveSelf(); M.Log("web style: advanced (next web)"); Notify("The next web will be an advanced orb."); };
            legItem.Click += delegate { LegacyWebs = true; advItem.Checked = false; legItem.Checked = true; SaveSelf(); M.Log("web style: legacy (next web)"); Notify("The next web will use the original design."); };
            styleMenu.DropDownItems.Add(advItem); styleMenu.DropDownItems.Add(legItem);
            styleMenu.DropDownOpening += delegate { advItem.Checked = !LegacyWebs; legItem.Checked = LegacyWebs; };
            menu.Items.Add(styleMenu);
            var thoughtsItem = new ToolStripMenuItem("Show thoughts") { Checked = true, CheckOnClick = true };
            thoughtsItem.CheckedChanged += delegate { ShowThoughts = thoughtsItem.Checked; };
            menu.Items.Add(thoughtsItem);
            var panelItem = new ToolStripMenuItem("Status panel (top right)") { Checked = ShowPanel, CheckOnClick = true };
            panelItem.CheckedChanged += delegate { SetStatusPanel(panelItem.Checked); };
            menu.Items.Add(panelItem);
            knowItem = new ToolStripMenuItem("Show what it knows (spider's eye)") { Checked = ShowKnow, CheckOnClick = true };
            knowItem.CheckedChanged += delegate { ShowKnow = knowItem.Checked; };
            menu.Items.Add(knowItem);
            menu.Items.Add("Fly window...", null, delegate { if (flyPanel == null || flyPanel.IsDisposed) flyPanel = new FlyPanel(this); flyPanel.Show(); flyPanel.Activate(); });
            menu.Items.Add("Build a web now", null, delegate { if (Br.BuildingWeb != null) M.Log("menu: already building"); else { Br.ForceBuild = true; Br.Restart(); } });
            menu.Items.Add("Invite a mate", null, delegate { InviteMate(); });
            menu.Items.Add("Clear all webs", null, delegate { ClearWebs(); });
            menu.Items.Add("Journal...", null, delegate { Journal.Show(); });
            menu.Items.Add("Family...", null, delegate { ShowFamily(); });
            var peaceItem = new ToolStripMenuItem("Housemates get along") { Checked = Peace };
            peaceItem.Click += delegate { Peace = !Peace; peaceItem.Checked = Peace; };
            menu.Opening += delegate { peaceItem.Checked = Peace; };
            menu.Items.Add(peaceItem);
            var soundItem = new ToolStripMenuItem("Sounds") { Checked = SoundOn };
            soundItem.Click += delegate { SoundOn = !SoundOn; soundItem.Checked = SoundOn; if (SoundOn) PlaySound("chime"); };
            menu.Opening += delegate { soundItem.Checked = SoundOn; };
            menu.Items.Add(soundItem);
            menu.Items.Add("Save a photo of the web", null, delegate { SaveWebPhoto(); });
            menu.Items.Add("Photo album...", null, delegate
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Clawde");
                try { Directory.CreateDirectory(dir); Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true }); } catch { }
            });
            var adopt = new ToolStripMenuItem("Adopt a spider");
            foreach (var spc in SpeciesIds) { string sid = spc; adopt.DropDownItems.Add(char.ToUpper(SpeciesName(sid)[0]) + SpeciesName(sid).Substring(1), null, delegate { AdoptSpider(sid); }); }
            menu.Items.Add(adopt);
            var reset = new ToolStripMenuItem("Start over as");
            foreach (var spc in SpeciesIds) { string sid = spc; reset.DropDownItems.Add(char.ToUpper(SpeciesName(sid)[0]) + SpeciesName(sid).Substring(1) + "...", null, delegate { ResetSim(sid); }); }
            menu.Items.Add(reset);
            if (Debug && Plat.Profile == null)
            {
                var dev = new ToolStripMenuItem("Dev: launch a from-scratch spider");
                foreach (var spc in SpeciesIds) { string sid = spc; dev.DropDownItems.Add(SpeciesName(sid), null, delegate { LaunchFresh(sid); }); }
                menu.Items.Add(dev);
            }
            string upd = Path.GetFullPath(Path.Combine(BaseDir, @"..\update.ps1"));
            if (File.Exists(upd))
                menu.Items.Add("Check for updates", null, delegate
                {
                    try { var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + upd + "\""); psi.UseShellExecute = true; Process.Start(psi); } catch { }
                });
            var size = new ToolStripMenuItem("Spider size");
            foreach (var kv in new KeyValuePair<string, float>[] {
                new KeyValuePair<string,float>("Small", 1.0f), new KeyValuePair<string,float>("Medium", 1.3f),
                new KeyValuePair<string,float>("Large", 1.8f), new KeyValuePair<string,float>("Huge", 2.5f) })
            {
                float s = kv.Value;
                size.DropDownItems.Add(kv.Key, null, delegate { Scale = s; Sp.SetScale(BodyScale); });
            }
            menu.Items.Add(size);
            var speed = new ToolStripMenuItem("Simulation speed");
            foreach (int sv in new int[] { 1, 2, 4 })
            {
                int v = sv;
                speed.DropDownItems.Add(v + "x", null, delegate { SimSpeed = v; });
            }
            menu.Items.Add(speed);
            var halo = new ToolStripMenuItem("Contrast outline"); halo.Checked = true;
            halo.Click += delegate { HaloOn = !HaloOn; halo.Checked = HaloOn; };
            menu.Items.Add(halo);
            var pause = new ToolStripMenuItem("Pause");
            pause.Click += delegate { Paused = !Paused; pause.Checked = Paused; };
            menu.Items.Add(pause);
            // the spider's own commands up top, under its name; everything about the whole simulation in a submenu
            var mine = new HashSet<string> { "Build a web now", "Invite a mate", "Show thoughts", "Status panel (top right)", "Show what it knows (spider's eye)",
                "Journal...", "Family...", "Save a photo of the web", "Spider size" };
            var simMenu = new ToolStripMenuItem("Simulation settings");
            var items = new List<ToolStripItem>(); foreach (ToolStripItem it in menu.Items) items.Add(it);
            foreach (var it in items) if (!mine.Contains(it.Text)) { menu.Items.Remove(it); simMenu.DropDownItems.Add(it); }
            var title = new ToolStripMenuItem(Name + " - " + SpeciesName(Species)) { Enabled = false };
            menu.Items.Insert(0, title); menu.Items.Insert(1, new ToolStripSeparator());
            menu.Opening += delegate { title.Text = Name + " - " + SpeciesName(Species); };
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(simMenu);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Quit", null, delegate { tray.Visible = false; SaveSelf(); Net.Stop(); if (!IsChild) Net.StopHub(); Application.Exit(); });

            tray = new NotifyIcon();
            tray.Icon = MakeIcon(); tray.Text = Name; tray.ContextMenuStrip = menu; tray.Visible = true;
            try { SetStatusPanel(ShowPanel); } catch (Exception ex) { M.Log("status panel: " + ex.Message); }
        }

        // a short note from the tray icon, for things the user asked for that can't happen right now
        public void Notify(string msg)
        {
            M.Log("notify: " + msg); balloonAction = null;
            try { if (tray != null) tray.ShowBalloonTip(5000, Name, msg, ToolTipIcon.None); } catch { }
        }

        Icon MakeIcon()
        {
            var bmp = new Bitmap(32, 32);
            using (var gr = Graphics.FromImage(bmp))
            {
                gr.Clear(Color.Transparent);
                using (var p = new Pen(Color.Black, 2))
                {
                    gr.DrawEllipse(p, 11, 14, 10, 12); gr.DrawEllipse(p, 13, 7, 6, 7);
                    int[,] legs = { { 13, 10, 6, 4, 2, 10 }, { 13, 12, 5, 11, 1, 18 }, { 13, 13, 5, 17, 2, 26 }, { 14, 14, 7, 22, 5, 31 } };
                    for (int i = 0; i < 4; i++)
                    {
                        gr.DrawLine(p, legs[i, 0], legs[i, 1], legs[i, 2], legs[i, 3]); gr.DrawLine(p, legs[i, 2], legs[i, 3], legs[i, 4], legs[i, 5]);
                        gr.DrawLine(p, 32 - legs[i, 0], legs[i, 1], 32 - legs[i, 2], legs[i, 3]); gr.DrawLine(p, 32 - legs[i, 2], legs[i, 3], 32 - legs[i, 4], legs[i, 5]);
                    }
                }
            }
            return Icon.FromHandle(bmp.GetHicon());
        }

        // ---------------- loop
        void OnIdle(object s, EventArgs e)
        {
            Native.MSG m;
            while (!Native.PeekMessage(out m, IntPtr.Zero, 0, 0, 0))
            {
                double now = sw.Elapsed.TotalSeconds;
                float dt = (float)Math.Min(0.05, Math.Max(0.001, now - last)); last = now;
                try
                {
                    double t0 = sw.Elapsed.TotalSeconds;
                    if (!Paused) for (int k = 0, steps = Math.Max(Online ? TimeScale : 1, SimSpeed); k < steps; k++) Update(dt);
                    double t1 = sw.Elapsed.TotalSeconds;
                    Render();
                    if (Debug) { dbgU += t1 - t0; dbgR += sw.Elapsed.TotalSeconds - t1; }
                }
                catch (Exception ex) { M.Log(ex.ToString()); }
                Native.DwmFlush();
                // 60 fps is plenty (a 120 Hz screen would otherwise double the work), and 30 when nothing much is going on
                double frame = Paused ? 1 / 20.0 : Calm ? 1 / 30.0 : 1 / 60.0, spent = sw.Elapsed.TotalSeconds - now;
                if (spent < frame - 0.002) Thread.Sleep((int)((frame - spent) * 1000));
            }
        }
#endif

        // quiet moments can be drawn at a lower frame rate without anyone noticing
        int dbgFrames; double dbgU, dbgR;
        bool Calm
        {
            get
            {
                if (Sp == null || Sp.Vel.Len > 6 || Sp.Mode != SMode.Walk || Male != null || Rain > 0.05f || Math.Abs(Wind) > 30 || drips.Count > 0) return false;
                if (V2.Dist(CursorPos, Sp.Pos) < 300) return false;
                foreach (var f in Flies) if (!f.Dead && f.Sp != null && !f.Wrapped) return false;
                foreach (var e in Skins) if (e.Falling && !e.Landed) return false;
                return true;
            }
        }

        void Update(float dt)
        {
            FrameNo++; Dt = dt; Time += dt; Now = Time;
            monTimer -= dt;
#if MAC
            if (monTimer <= 0) { monTimer = 3; MacPlat.RefreshScreens(); if (World.ScanMonitors()) ResizeCanvas(); }
#else
            if (monTimer <= 0) { monTimer = 3; if (World.ScanMonitors()) ResizeCanvas(); }
            topTimer -= dt;
            if (topTimer <= 0) { topTimer = 2; Native.SetWindowPos(Form.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0013); }
#endif
            World.Scan();
            foreach (var w in Webs)
                foreach (var n in w.Nodes)
                {
                    if (!n.Pinned) continue;
                    V2 was = n.P;
                    if (!World.Track(ref n.P, n.Hwnd, n.Side)) { n.Pinned = false; n.Hwnd = IntPtr.Zero; w.Asleep = false; }
                    else if (w.Asleep && (n.P - was).Len2 > 0.01f) w.Asleep = false;           // its window moved: wake up
                }
            RebuildActive();
            UpdateInput(dt);
            UpdateBond(dt);
            UpdateThought(dt);
            UpdateFamily(dt);
            // silk is stepped on a fixed 120 Hz clock so it hangs and falls the same on a 60, 100 or 144 Hz screen
            silkAcc = Math.Min(silkAcc + dt, 1 / 15f);
            while (silkAcc >= SilkStep) { WebStep(SilkStep); silkAcc -= SilkStep; }
            CheckBreaks(dt);
            WetSilk(dt);
            UpdateFlies(dt);
            Sp.Update(dt);
            if (FlyStream > 0) { flyStreamAcc += dt * FlyStream / 60f; if (flyStreamAcc >= 1) { int n = (int)flyStreamAcc; flyStreamAcc -= n; ReleaseFlies(n); } }
            Sp.UpdateShed(dt); UpdateHusks(dt); UpdateGrowth(dt); UpdateBrood(dt); UpdateMale(dt); UpdateWeatherMood(dt); UpdateDrips(dt); UpdateDrives(dt); UpdatePlaces(dt); UpdateReactions(dt); UpdateAnts(dt); UpdateGlance(dt); UpdateSurvey(dt); UpdateSilk(dt); UpdateSag(dt); UpdatePersist(dt);
            Br.Update(dt);
            NetUpdate(dt);
            if (AnimDemoOn || (Trace && FrameNo % 2 == 0)) { try { File.WriteAllText(Path.Combine(Plat.DataDir, AnimDemoOn ? "anim_pos.txt" : "pos_" + Name + ".txt"), (int)Sp.Pos.X + " " + (int)Sp.Pos.Y); } catch { } }
#if !MAC
            if (Debug && FrameNo % 30 == 15 && !IsChild)
            {
                // debug: rename.flag holds "old|new"; photo.flag and family.flag open those features
                string rf = Path.Combine(Plat.DataDir, "rename.flag"), pf = Path.Combine(Plat.DataDir, "photo.flag"), ff = Path.Combine(Plat.DataDir, "family.flag");
                if (File.Exists(rf)) { string[] q = null; try { q = File.ReadAllText(rf).Trim().Split('|'); File.Delete(rf); } catch { } if (q != null && q.Length == 2) Rename(q[0], q[1]); }
                if (File.Exists(pf)) { try { File.Delete(pf); } catch { } SaveWebPhoto(); }
                if (File.Exists(ff)) { try { File.Delete(ff); } catch { } ShowFamily(); }
                string af = Path.Combine(Plat.DataDir, "adopt.flag");
                if (File.Exists(af)) { string sp2 = "jumper"; try { sp2 = File.ReadAllText(af).Trim(); File.Delete(af); } catch { } AdoptSpider(sp2); }
            }
#endif
            if (Debug && FrameNo % 30 == 0 && Br.State == "build-spiral" && Br.BuildingWeb != null && File.Exists(Path.Combine(Plat.DataDir, "ripbuild.flag")))
            {
                // the user's test: tear a third of a web out while the spider is laying the spiral
                File.Delete(Path.Combine(Plat.DataDir, "ripbuild.flag"));
                int n = 0; foreach (var sp2 in Br.BuildingWeb.Springs) if (sp2.Active && M.Chance(0.33f)) { Break(sp2); n++; }
                M.Log("DEBUG ripped " + n + " strands mid-build");
            }
            if (Debug && FrameNo % 30 == 0 && File.Exists(Path.Combine(Plat.DataDir, "break.flag")))
            {
                double frac = 0.12; try { double.TryParse(File.ReadAllText(Path.Combine(Plat.DataDir, "break.flag")).Trim(), out frac); if (frac <= 0) frac = 0.12; } catch { }
                File.Delete(Path.Combine(Plat.DataDir, "break.flag"));
                var bw = Br.BuildingWeb ?? Br.MyWeb;
                if (bw != null) { int n = 0; foreach (var sp2 in bw.Springs) if (sp2.Active && M.Chance((float)frac)) { Break(sp2); n++; } M.Log("DEBUG broke " + n); }
            }
            dbgT -= dt;
            // trace.flag (no speed-up, no forced build): the same status lines, for watching real behaviour over time
            traceChk -= dt; if (traceChk <= 0) { traceChk = 5; Trace = File.Exists(Path.Combine(Plat.DataDir, "trace.flag")); }
            if ((Debug || Trace) && dbgT <= 0)
            {
                dbgT = Trace ? 0.5f : 1f;
                int planted = 0; foreach (var l in Sp.Legs) if (l.Planted) planted++;
                M.Log(string.Format("mode={0} pos={1:0},{2:0} rope={3}/{4} len={5:0} routeDone={6} ri={7}/{8} rest={9} planted={10} webs={11} springs={12} brain={13} segs={14} wins={15} mood={16} hp={17:0} st={18:0} en={19:0} online={20} fps={21} calm={22} upd={23:0.0}ms draw={24:0.0}ms sp={25:0} want={26:0}",
                    Sp.Mode, Sp.Pos.X, Sp.Pos.Y, Sp.Rope, Sp.RopeMode, Sp.RopeLen, Sp.RouteDone, Sp.RI, Sp.Route == null ? 0 : Sp.Route.Count,
                    Sp.Rest == null ? "null" : (Sp.Rest.Nd != null ? "node" : Sp.Rest.Hwnd + ":" + Sp.Rest.Side), planted, Webs.Count, ActiveSprings.Count, Br.State, World.Segs.Count, World.Wins.Count, Br.Mood, Health, Stamina, Energy, Online, FrameNo - dbgFrames, Calm, dbgU * 1000 / Math.Max(1, FrameNo - dbgFrames), dbgR * 1000 / Math.Max(1, FrameNo - dbgFrames), Sp.CurSp, Sp.Intent));
                dbgFrames = FrameNo; dbgU = dbgR = 0;
            }
        }
        // debug: anim.flag (with debug.flag) puts the spider through its paces at normal speed - walk, stop, look, drop on a line, climb back - for checking animation
        public bool AnimDemoOn;
        public bool AnimDemo { get { return Debug && File.Exists(Path.Combine(Plat.DataDir, "anim.flag")); } }
        float traceChk; public bool Trace;
        float dbgT; public bool Debug = File.Exists(Path.Combine(Plat.DataDir, "debug.flag")) || File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "debug.flag"));

        public void RebuildActiveNow() { RebuildActive(); }
        void RebuildActive()
        {
            ActiveSprings.Clear();
            foreach (var w in Webs) foreach (var s in w.Springs) if (s.Active) ActiveSprings.Add(s);
        }

        // ---------------- input
#if MAC
        bool LDown() { return MacPlat.LeftDown(); }
        bool macWasDown;
#else
        bool LDown() { return (Native.GetAsyncKeyState(0x01) & 0x8000) != 0; }
#endif

        void UpdateInput(float dt)
        {
#if MAC
            double mx, my; MacPlat.Cursor(out mx, out my);
            cursor = new V2((float)mx, (float)my);
            bool down = LDown();
            if (down && !macWasDown) LeftPress();     // the overlay only takes the click when the cursor is over silk or spider
            macWasDown = down;
#else
            Native.POINT cp; Native.GetCursorPos(out cp);
            cursor = new V2(cp.X, cp.Y);
#endif
            cursorVel = V2.Lerp(cursorVel, (cursor - lastCursor) / Math.Max(dt, 0.001f), 0.5f);
            lastCursor = cursor;
            if (dragSpider)
            {
                Sp.GrabTarget = cursor + grabOff;
                if (!LDown() || Sp.Mode != SMode.Grab) EndDrag();
            }
            else if (dragNode != null)
            {
                dragNode.HoldP = cursor;
                if (!LDown() || !dragNode.Active) EndDrag();
            }
            PullOrPluck();
            hoverSpider = false; hoverSpring = null;
            if (!dragSpider && dragNode == null)
            {
                hoverSpider = Sp.HitTest(cursor);
                if (!hoverSpider)
                {
                    float best = 5;
                    foreach (var s in ActiveSprings)
                    {
                        float t; float d = M.SegDist(cursor, s.A.P, s.B.P, out t);
                        if (d < best) { best = d; hoverSpring = s; }
                    }
                }
            }
            UpdateSkinDrag(dt);
            bool overCard = PanelShown && cursor.X >= PanelRect.L && cursor.X < PanelRect.R && cursor.Y >= PanelRect.T && cursor.Y < PanelRect.B;
            HoverEye = EyeShown && !dragSpider && dragNode == null && cursor.X >= EyeRect.L && cursor.X < EyeRect.R && cursor.Y >= EyeRect.T && cursor.Y < EyeRect.B;
            bool hand = HoverEye || overCard || hoverSpider || hoverSpring != null || dragSpider || dragNode != null || pressSpring != null || hoverSkin != null || dragSkin != null;
#if MAC
            if (hand != cursorHand) { cursorHand = hand; MacPlat.SetClickThrough(Form.Handle, !hand); }
#else
            if (hand != cursorHand) { cursorHand = hand; Form.Cursor = hand ? Cursors.Hand : Cursors.Default; }
#endif
        }

#if !MAC
        void OnMouseDown(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                bool onCard = PanelShown && cursor.X >= PanelRect.L && cursor.X < PanelRect.R && cursor.Y >= PanelRect.T && cursor.Y < PanelRect.B;
                if ((hoverSpider || hoverSpring != null || onCard) && menu != null) menu.Show(Cursor.Position);
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            LeftPress();
        }
        void OnMouseUp(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) EndDrag(); }
#endif

        ToolStripMenuItem knowItem;
        void LeftPress()
        {
            if (HoverEye) { ShowKnow = !ShowKnow; if (knowItem != null) knowItem.Checked = ShowKnow; return; }
            if (hoverSpider)
            {
                dragSpider = true; grabOff = Sp.Pos - cursor; Sp.GrabTarget = Sp.Pos; Sp.StartGrab(); Betrayed(0.2f, "picked up");
            }
            else if (hoverSkin != null && hoverSpring == null) GrabSkin();
            else if (hoverSpring != null && hoverSpring.Active)
            {
                // a click only plucks the thread; the silk is pulled out only once the pointer drags it away
                pressSpring = hoverSpring; pressAt = cursor; hoverSpring.W.Asleep = false;
            }
        }
        Spring pressSpring; V2 pressAt;
        void PullOrPluck()
        {
            if (pressSpring == null) return;
            if (!pressSpring.Active) { pressSpring = null; return; }
            if (LDown())
            {
                if (V2.Dist(cursor, pressAt) > 12)
                {
                    dragNode = SplitSpring(pressSpring, pressAt);
                    dragNode.Held = true; dragNode.HoldP = cursor; pressSpring = null;
                }
                return;
            }
            float t; M.SegDist(pressAt, pressSpring.A.P, pressSpring.B.P, out t);
            V2 d = (pressSpring.B.P - pressSpring.A.P).Norm();
            FlexWeb(pressSpring.W, d.Right(), 1.2f);
            Br.Plucked(pressSpring, t); PlaySound("tick");
            pressSpring = null;
        }
        void EndDrag()
        {
            PullOrPluck();
            if (dragSpider) { dragSpider = false; DisplacedT = Time; if (Sp.Mode == SMode.Grab) Sp.Release(cursorVel); }
            if (dragNode != null) { dragNode.Held = false; dragNode = null; }
        }

        Node SplitSpring(Spring s, V2 p)
        {
            float t; M.SegDist(p, s.A.P, s.B.P, out t);
            t = M.Clamp(t, 0.02f, 0.98f);
            Web w = s.W;
            var n = w.AddNode(V2.Lerp(s.A.P, s.B.P, t)); n.Active = true;
            s.Active = false; s.Broken = true; s.Repaired = true; s.A.Deg--; s.B.Deg--;
            var s1 = w.AddSpring(s.A, n, s.Kind); s1.Active = true; s1.Rest = Math.Max(0.5f, s.Rest * t);
            var s2 = w.AddSpring(n, s.B, s.Kind); s2.Active = true; s2.Rest = Math.Max(0.5f, s.Rest * (1 - t));
            s.A.Deg++; s.B.Deg++; n.Deg = 2;
            foreach (var f in Flies)
                if (f.Sp == s) { if (f.St < t) { f.Sp = s1; f.St = f.St / t; } else { f.Sp = s2; f.St = (f.St - t) / (1 - t); } }
            RebuildActive();
            return n;
        }

        // ---------------- silk physics
        float silkAcc; const float SilkStep = 1 / 120f;
        // the spider has weight: the silk under its feet gives, so the hub dips when it settles and bounces as it walks
        void SpiderWeight(float dt)
        {
            if (Sp.Mode != SMode.Walk || Sp.CurH > Sp.H0 * 0.6f || Sp.Rope) return;
            float R = 18 * Sp.S, a = 450 * Math.Min(1.4f, BodyScale) * dt * dt;
            foreach (var w in Webs)
            {
                if (w.Abandoned || w.Dragline) continue;
                foreach (var n in w.Nodes)
                {
                    if (!n.Active || n.Pinned || n.Held) continue;
                    float d = V2.Dist(n.P, Sp.Pos); if (d > R) continue;
                    n.P.Y += a * (1 - d / R);
                }
            }
        }

        void WebStep(float dt)
        {
            SpiderWeight(dt);
            V2 gacc = new V2(0, (float)Rules.SilkGravity * (1 + (float)Rules.RainSilkWeight * Rain) * dt * dt);
            UpdateSleep(dt);
            foreach (var w in Webs)
                if (!w.Asleep) foreach (var n in w.Nodes)
                {
                    if (!n.Active && !n.Held) continue;
                    if (n.Held) { n.PP = n.P; n.P = n.HoldP; continue; }
                    if (n.Pinned) { n.PP = n.P; continue; }
                    V2 v = (n.P - n.PP) * 0.985f;
                    n.PP = n.P; n.P = n.P + v + gacc;
                }
            for (int it = 0; it < 12; it++)
                foreach (var s in ActiveSprings)
                {
                    if (s.W.Asleep || (s.W.Abandoned && it >= 4)) continue;    // an abandoned web gets a coarser solve
                    V2 d = s.B.P - s.A.P; float L = d.Len;
                    if (L <= s.Rest || L < 1e-5f) continue;
                    float wa = (s.A.Pinned || s.A.Held || !s.A.Active) ? 0 : 1, wb = (s.B.Pinned || s.B.Held || !s.B.Active) ? 0 : 1;
                    if (s.A.Held) wa = 0; if (s.B.Held) wb = 0;
                    if (wa + wb == 0) continue;
                    float corr = (L - s.Rest) / L / (wa + wb) * 0.9f;
                    s.A.P += d * (corr * wa); s.B.P -= d * (corr * wb);
                }
            // silk can't pass through what it's tied to: a sheet anchored to the taskbar or a window edge lies on it
            // (and the spider can still walk to it) instead of sagging through into where nothing can reach
            foreach (var w in Webs)
            {
                if (w.Asleep || w.Floors.Count == 0) continue;
                foreach (var n in w.Nodes)
                {
                    if (!n.Active || n.Pinned || n.Held) continue;
                    foreach (var f in w.Floors)
                    {
                        float al = f.Along(n.P); if (al < f.A - 1 || al > f.B + 1) continue;
                        float off = f.Off(n.P);
                        if (off >= 0.5f || off < -40) continue;
                        V2 push = f.N * (0.5f - off); n.P += push; n.PP += push;
                    }
                }
            }
        }

        public static float Now;

        // Webs that have come to rest sleep: no integration, no constraint passes. Anything that could move one wakes it -
        // the spider near it, a catch in it, a thread laid or broken, a window it's tied to moving, weather.
        float sleepT;
        void UpdateSleep(float dt)
        {
            sleepT -= dt; if (sleepT > 0) return; sleepT = 0.5f;
            foreach (var w in Webs)
            {
                {
                    float bl = float.MaxValue, bt = float.MaxValue, br = float.MinValue, bb = float.MinValue;
                    foreach (var n in w.Nodes) if (n.Active) { bl = Math.Min(bl, n.P.X); bt = Math.Min(bt, n.P.Y); br = Math.Max(br, n.P.X); bb = Math.Max(bb, n.P.Y); }
                    w.BL = bl - 30; w.BT = bt - 30; w.BR = br + 30; w.BB = bb + 30;
                }
                if (!w.Asleep && !w.Dragline)
                {
                    w.Floors.Clear();
                    foreach (var n in w.Nodes)
                    {
                        if (!n.Pinned || !n.Active) continue;
                        int si = World.FindSeg(n.Hwnd, n.Side, n.P);
                        if (si >= 0 && !w.Floors.Contains(World.Segs[si])) w.Floors.Add(World.Segs[si]);
                    }
                }
                if (w.Dragline || w.Building || (!w.Complete && !w.Abandoned)) { w.Asleep = false; w.StillT = 0; continue; }
                float l = float.MaxValue, t = float.MaxValue, r = float.MinValue, b = float.MinValue, mv = 0;
                foreach (var n in w.Nodes)
                {
                    if (!n.Active) continue;
                    l = Math.Min(l, n.P.X); r = Math.Max(r, n.P.X); t = Math.Min(t, n.P.Y); b = Math.Max(b, n.P.Y);
                    if (!n.Pinned) mv = Math.Max(mv, (n.P - n.PP).Len); else if (n.Hwnd != IntPtr.Zero && n.Held) mv = 1;
                }
                bool near = Sp != null && Sp.Pos.X > l - 40 && Sp.Pos.X < r + 40 && Sp.Pos.Y > t - 40 && Sp.Pos.Y < b + 40;
                bool busy = near || Rain > 0.05f || Wind > 0.4f || dragNode != null;
                foreach (var f in Flies) if (f.Sp != null && f.Sp.W == w && !f.Dead) busy = true;
                if (busy || mv > 0.03f) { w.Asleep = false; w.StillT = 0; continue; }
                w.StillT += 0.5f;
                if (w.StillT > 3 && !w.Asleep) { w.Asleep = true; foreach (var n in w.Nodes) n.PP = n.P; }
            }
        }
        public void CutStrand(Spring s) { Break(s); }
        public static float PreyMeal(string kind) { return kind == "bee" ? 1.2f : kind == "butterfly" ? 0.9f : kind == "moth" ? 1.4f : kind == "gnat" ? 0.4f : kind == "wasp" ? 1.6f : 1f; }

        void Break(Spring s)
        {
            if (!s.Active) return;
            s.Active = false; s.Broken = true; s.W.Damaged = true; s.W.Asleep = false;
            if (!eatingSilk && Br != null && s.W == Br.MyWeb) LastOwnBreakT = Time;   // felt through the silk
            s.A.Deg--; s.B.Deg--;
            if (s.A.Deg <= 0 && !s.A.Pinned && !s.A.Held) s.A.Active = false;
            if (s.B.Deg <= 0 && !s.B.Pinned && !s.B.Held) s.B.Active = false;
            foreach (var f in Flies) if (f.Sp == s) { f.Sp = null; if (f.Wrapped && !f.Dead) { f.Dead = true; DropHusk(f.P, f.Kind, true); } }
        }

        void CheckBreaks(float dt)
        {
            float floor = World.V.B + 60;
            for (int wi = Webs.Count - 1; wi >= 0; wi--)
            {
                var w = Webs[wi];
                w.Age += dt;
                if (!w.Dragline && w.Complete) w.Wear = Math.Min(1, w.Wear + dt / (5 * 3600f) * (1 + 1.5f * Rain + 0.8f * Math.Min(1, Wind)));   // ~5 h to dry out
                // silk creeps: a web slowly loses its tension (faster as it wears, in rain and wind), which is what keeps
                // its owner going round taking up the slack
                if (!w.Dragline && w.Complete && !w.Asleep)
                {
                    float creep = dt * (0.02f / 3600f) * (1 + 2 * w.Wear + Rain + 0.5f * Math.Min(1, Wind));
                    foreach (var s in w.Springs) if (s.Active && s.Kind != 3) s.Rest *= 1 + creep;
                }
                Spring worst = null; float ws = 0;
                foreach (var s in w.Springs)
                {
                    if (!s.Active) continue;
                    if (s.A.P.Y > floor || s.B.P.Y > floor) { Break(s); continue; }
                    float L = V2.Dist(s.A.P, s.B.P);
                    float th = s.Kind == 0 ? 2.1f : s.Kind == 1 ? 2.2f : s.Kind == 2 ? 2.6f : 2.0f;
                    float strain = L / s.Rest / th;
                    if (strain > 1 && strain > ws) { ws = strain; worst = s; }
                }
                if (worst != null) Break(worst);
                if (w.Dragline && w.Life > 0)
                {
                    w.Life -= dt;
                    if (w.Life <= 0) foreach (var s in w.Springs) Break(s);
                }
                if (!w.Building && w.Age > 2 && w.ActiveCount() == 0)
                {
                    Webs.RemoveAt(wi);
                    if (Br.MyWeb == w) Br.MyWeb = null;
                }
            }
            RebuildActive();
        }

        public HashSet<Node> AnchoredSet()
        {
            var adj = new Dictionary<Node, List<Node>>();
            var seen = new HashSet<Node>(); var q = new Queue<Node>();
            foreach (var s in ActiveSprings)
            {
                List<Node> l;
                if (!adj.TryGetValue(s.A, out l)) { l = new List<Node>(); adj[s.A] = l; } l.Add(s.B);
                if (!adj.TryGetValue(s.B, out l)) { l = new List<Node>(); adj[s.B] = l; } l.Add(s.A);
                foreach (var n in new Node[] { s.A, s.B }) if ((n.Pinned || n.Held) && seen.Add(n)) q.Enqueue(n);
            }
            while (q.Count > 0)
            {
                var n = q.Dequeue(); List<Node> l;
                if (!adj.TryGetValue(n, out l)) continue;
                foreach (var m in l) if (seen.Add(m)) q.Enqueue(m);
            }
            return seen;
        }

        public void Dissolve(Web w) { foreach (var s in w.Springs) Break(s); w.Building = false; }

        public bool Anchored(Node start)
        {
            if (start.Pinned || start.Held) return true;
            if (!start.Active) return false;
            var adj = new Dictionary<Node, List<Node>>();
            foreach (var s in ActiveSprings)
            {
                List<Node> l;
                if (!adj.TryGetValue(s.A, out l)) { l = new List<Node>(); adj[s.A] = l; } l.Add(s.B);
                if (!adj.TryGetValue(s.B, out l)) { l = new List<Node>(); adj[s.B] = l; } l.Add(s.A);
            }
            var seen = new HashSet<Node>(); var q = new Queue<Node>(); q.Enqueue(start); seen.Add(start);
            while (q.Count > 0)
            {
                var n = q.Dequeue();
                if (n.Pinned || n.Held) return true;
                List<Node> l; if (!adj.TryGetValue(n, out l)) continue;
                foreach (var m in l) if (seen.Add(m)) q.Enqueue(m);
            }
            return false;
        }

        public void AddWeb(Web w)
        {
            int count = 0; Web oldest = null;
            foreach (var x in Webs) if (!x.Dragline) { count++; if (x != Br.MyWeb && (oldest == null || x.Age > oldest.Age)) oldest = x; }
            if (count >= 4 && oldest != null) foreach (var s in oldest.Springs) Break(s);
            Webs.Add(w);
        }

        void ClearWebs()
        {
            foreach (var w in Webs) foreach (var s in w.Springs) Break(s);
            foreach (var w in Webs) w.Building = false;
            Br.MyWeb = null; Br.Restart();
        }

        public void MakeDragline(Spider sp, V2 end, Seg s)
        {
            int count = 0; Web oldest = null;
            foreach (var x in Webs) if (x.Dragline && x.ActiveCount() > 0) { count++; if (oldest == null || x.Age > oldest.Age) oldest = x; }
            if (count >= 6 && oldest != null) foreach (var x in oldest.Springs) Break(x);
            var w = new Web(); w.Dragline = true; w.Life = M.R(60, 120);
            Node a;
            if (sp.RopeNode != null) a = sp.RopeNode;
            else { a = w.AddNode(sp.RopeP); a.Pinned = true; a.Hwnd = sp.RopeH; a.Side = sp.RopeSide; }
            var b = w.AddNode(end); b.Pinned = true; b.Hwnd = s.Hwnd; b.Side = s.Side;
            float L = V2.Dist(a.P, end);
            int n = Math.Max(1, (int)Math.Ceiling(L / 24));
            Node prev = a;
            for (int i = 1; i < n; i++) { var m = w.AddNode(V2.Lerp(a.P, end, (float)i / n)); prev = Chain(w, prev, m); }
            Chain(w, prev, b);
            Webs.Add(w);
        }
        Node Chain(Web w, Node a, Node b) { var s = w.AddSpring(a, b, 3); w.Activate(s, 1.0f); return b; }

        // ---------------- supports for feet
        public bool FindSupport(V2 T, V2 hip, float reach, V2 body, out Att a)
        {
            a = null; float best = 26 * Sp.S;
            foreach (var s in World.Segs)
            {
                float off = s.Hz ? Math.Abs(T.Y - s.C) : Math.Abs(T.X - s.C);
                if (off >= best) continue;
                float al = s.Along(T);
                if (al < s.A - best || al > s.B + best) continue;
                V2 q = s.At(M.Clamp(al, s.A, s.B));
                float d = V2.Dist(q, T);
                if (d >= best || V2.Dist(q, hip) > reach) continue;
                if (s.Off(body) < -1) continue;
                best = d; a = new Att(); a.Type = 1; a.P = q; a.H = s.Hwnd; a.Side = s.Side;
            }
            if (Trespassing != null)
                foreach (var kv in Trespassing.Springs)
                {
                    V2 pa = Trespassing.Nodes[kv.Value[0]], pb = Trespassing.Nodes[kv.Value[1]];
                    if (Math.Min(pa.X, pb.X) - best > T.X || Math.Max(pa.X, pb.X) + best < T.X || Math.Min(pa.Y, pb.Y) - best > T.Y || Math.Max(pa.Y, pb.Y) + best < T.Y) continue;
                    float t; float d = M.SegDist(T, pa, pb, out t);
                    if (d >= best) continue;
                    V2 q = V2.Lerp(pa, pb, t);
                    if (V2.Dist(q, hip) > reach) continue;
                    best = d; a = new Att(); a.Type = 1; a.P = q; a.H = IntPtr.Zero; a.Side = 10;
                }
            foreach (var s in ActiveSprings)
            {
                V2 pa = s.A.P, pb = s.B.P;
                if (Math.Min(pa.X, pb.X) - best > T.X || Math.Max(pa.X, pb.X) + best < T.X || Math.Min(pa.Y, pb.Y) - best > T.Y || Math.Max(pa.Y, pb.Y) + best < T.Y) continue;
                float t; float d = M.SegDist(T, pa, pb, out t);
                if (d >= best) continue;
                V2 q = V2.Lerp(pa, pb, t);
                if (V2.Dist(q, hip) > reach) continue;
                best = d; a = new Att(); a.Type = 2; a.Sp = s; a.St = t;
            }
            return a != null;
        }

        // ---------------- planning
        public List<Waypoint> Plan(Spider sp, Node goalNode, IntPtr gh, int gside, V2 gp)
        {
            var extra = new List<KeyValuePair<int, float>>();
            Waypoint r = sp.Rest; if (r == null) return null;
            Node startNode = null; int startSeg = -1; float startS = 0;
            if (r.Nd != null) startNode = r.Nd;
            else if (r.Sp != null) startNode = V2.Dist(sp.Pos, r.Sp.A.P) < V2.Dist(sp.Pos, r.Sp.B.P) ? r.Sp.A : r.Sp.B;
            if (startNode != null && startNode.Pinned)
            {
                // a pinned anchor with no live strand isn't in the nav graph: start from the surface it sits on
                bool inGraph = false;
                foreach (var s2 in ActiveSprings) if (s2.A == startNode || s2.B == startNode) { inGraph = true; break; }
                if (!inGraph)
                {
                    var w0 = new Waypoint(); w0.P = startNode.P; w0.Hwnd = startNode.Hwnd; w0.Side = startNode.Side;
                    r = w0; startNode = null;
                }
            }
            if (startNode == null || (!startNode.Active && !startNode.Held && !startNode.Pinned))
            {
                startNode = null;
                startSeg = World.FindSeg(r.Hwnd, r.Side, r.P);
                if (startSeg < 0) startSeg = World.NearestSeg(r.P, 30 * sp.S);
                if (startSeg < 0) return null;
                var ss = World.Segs[startSeg];
                startS = M.Clamp(ss.Along(r.P), ss.A, ss.B); extra.Add(new KeyValuePair<int, float>(startSeg, startS));
            }
            int goalSeg = -1; float goalS = 0;
            if (goalNode != null && goalNode.Pinned)
            {
                // likewise a fresh anchor with nothing tied to it yet: head for the surface it sits on
                bool inGraph = false;
                foreach (var s2 in ActiveSprings) if (s2.A == goalNode || s2.B == goalNode) { inGraph = true; break; }
                if (!inGraph) { gh = goalNode.Hwnd; gside = goalNode.Side; gp = goalNode.P; goalNode = null; }
            }
            if (goalNode == null)
            {
                goalSeg = World.FindSeg(gh, gside, gp); if (goalSeg < 0) return null;
                var gs = World.Segs[goalSeg];
                goalS = M.Clamp(gs.Along(gp), gs.A, gs.B); extra.Add(new KeyValuePair<int, float>(goalSeg, goalS));
            }
            var nav = new Nav(World, Webs, sp.H0, extra);
            NavNode s = null, g = null;
            if (startNode != null) nav.WebMap.TryGetValue(startNode, out s); else s = nav.At(startSeg, startS);
            if (goalNode != null) nav.WebMap.TryGetValue(goalNode, out g); else g = nav.At(goalSeg, goalS);
            if (s == null || g == null) return null;
            if (s == g) { var one = new List<Waypoint>(); one.Add(FromNav(s)); return one; }
            var path = nav.Path(s, g);
            if (path == null) return null;
            var route = new List<Waypoint>();
            foreach (var nn in path) route.Add(FromNav(nn));
            for (int i = 0; i + 1 < path.Count; i++)
            {
                if (path[i + 1].FromType == 2) route[i].Drop = true;
                if (path[i + 1].FromType == 1)
                {
                    V2 E = route[i].P; V2 prev = i > 0 ? route[i - 1].Pos() : sp.Pos;
                    if (V2.Dot(route[i + 1].N, prev - E) > 0.5f)
                    {
                        V2 n1 = route[i].N, n2 = route[i + 1].N;
                        route[i].P = E + n2 * route[i].H; route[i + 1].P = E + n1 * route[i + 1].H;
                    }
                }
            }
            FixWebNormals(route);
            return route;
        }

        Waypoint FromNav(NavNode nn)
        {
            var w = new Waypoint(); w.P = nn.P; w.N = nn.N; w.H = nn.H; w.Hwnd = nn.Hwnd; w.Side = nn.Side; w.Nd = nn.Nd; w.Stamp = FrameNo;
            return w;
        }

        public void FixWebNormals(List<Waypoint> r)
        {
            for (int i = 0; i < r.Count; i++)
            {
                if (r[i].Nd == null && r[i].Sp == null) continue;
                V2 a = i > 0 ? r[i - 1].Pos() : r[i].Pos();
                V2 b = i < r.Count - 1 ? r[i + 1].Pos() : r[i].Pos();
                V2 dir = (b - a).Norm();
                V2 n = dir.Len2 > 0.5f ? dir.Right() : new V2(0, -1);
                if (n.Y > 0) n = -n;
                r[i].N = n; r[i].H = 0;
                if (r[i].Nd != null && r[i].Nd.Pinned) { r[i].N = World.SideN(r[i].Nd.Side); r[i].H = Sp.H0 * 0.75f; }
            }
        }

        // ---------------- web sites
        bool RegionFree(V2[] poly)
        {
            V2 cen = new V2(0, 0); foreach (var p in poly) cen += p; cen = cen / poly.Length;
            // shrink slightly so the edges the web hangs from don't count as crossing it
            var sh = new V2[poly.Length];
            for (int i = 0; i < poly.Length; i++) sh[i] = poly[i] + (cen - poly[i]).Norm() * 4;
            for (int i = 0; i < 40; i++)
            {
                int k = 1 + M.Rng.Next(poly.Length - 2);
                float a = M.R(0, 1), b = M.R(0, 1); if (a + b > 1) { a = 1 - a; b = 1 - b; }
                V2 p = sh[0] + (sh[k] - sh[0]) * a + (sh[k + 1] - sh[0]) * b;
                if (!World.InMon(p)) return false;
            }
            // no visible edge (window border / screen edge) may pass through the web's area
            foreach (var s in World.Segs)
            {
                V2 a = s.At(s.A), b = s.At(s.B);
                if (InPoly(sh, V2.Lerp(a, b, 0.5f)) || InPoly(sh, a) || InPoly(sh, b)) return false;
                for (int j = 0; j < sh.Length; j++)
                {
                    float t, u;
                    if (M.SegInt(a, b, sh[j], sh[(j + 1) % sh.Length], out t, out u)) return false;
                }
            }
            foreach (var w in Webs)
                if (!w.Dragline && w.Hub != null && w.ActiveCount() > 0 && V2.Dist(w.Hub.P, cen) < 170) return false;
            if (ForeignOccupied(cen, poly)) return false;
            return true;
        }

        public static bool InPolyPub(V2[] poly, V2 p) { return InPoly(poly, p); }
        static bool InPoly(V2[] poly, V2 p)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                if ((poly[i].Y > p.Y) != (poly[j].Y > p.Y) && p.X < (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X)
                    inside = !inside;
            return inside;
        }

        // A house spider wants somewhere low and dark: down near the bottom of the screen, tucked in under a window
        // (its underside is a ceiling that keeps the light off), or deep in a corner. Never behind the taskbar.
        float DarkSpot(V2 p)
        {
            RC mon = World.Mons[0]; foreach (var m in World.Mons) if (m.Contains(p.X, p.Y)) mon = m;
            foreach (var w in World.Wins) if (w.Cls != null && w.Cls.EndsWith("TrayWnd") && w.R.Contains(p.X, p.Y)) return 0;
            float f = M.Clamp((p.Y - mon.T) / Math.Max(1, mon.B - mon.T), 0, 1);
            if (f < 0.4f) return 0.03f;                                            // never up in the light
            float sc = 0.2f + 2.6f * f * f;                                        // low down
            foreach (var w in World.Wins)                                          // under a window's bottom edge
            {
                if (w.Cls != null && w.Cls.EndsWith("TrayWnd")) continue;
                if (p.X > w.R.L + 10 && p.X < w.R.R - 10 && p.Y > w.R.B && p.Y - w.R.B < 260) { sc *= 2.5f; break; }
            }
            float edge = Math.Min(Math.Min(p.X - mon.L, mon.R - p.X), mon.B - p.Y);   // tucked against the sides
            if (edge < 160) sc *= 1.4f;
            return sc;
        }

        Web MakeWeb(V2[] V, IntPtr[] vh, int[] vs, bool[] surf, IntPtr[] eh, int[] es, V2 hub)
        {
            var w = new Web(); int m = V.Length;
            w.Verts = new List<Node>();
            for (int i = 0; i < m; i++) { var nd = w.AddNode(V[i]); nd.Pinned = true; nd.Hwnd = vh[i]; nd.Side = vs[i]; w.Verts.Add(nd); }
            w.SurfEdge = surf; w.Frame = new List<Spring>[m];
            w.Hub = w.AddNode(hub);
            float maxR = 0; foreach (var p in V) maxR = Math.Max(maxR, V2.Dist(p, hub));
            int N = (int)M.Clamp(maxR / 9f, 12, 20);
            float th0 = M.R(0, 6.2832f);
            var hitEdge = new int[N]; var hitU = new float[N]; var hitP = new V2[N]; var ok = new bool[N];
            for (int k = 0; k < N; k++)
            {
                V2 dir = V2.FromAngle(th0 + k * 6.2832f / N + M.R(-0.07f, 0.07f));
                float bestT = float.MaxValue;
                for (int j = 0; j < m; j++)
                {
                    float t, u;
                    if (M.SegInt(hub, hub + dir * 4000, V[j], V[(j + 1) % m], out t, out u) && t < bestT)
                    { bestT = t; hitEdge[k] = j; hitU[k] = u; hitP[k] = hub + dir * (4000 * t); }
                }
                ok[k] = bestT < float.MaxValue && V2.Dist(hitP[k], hub) > 28;
            }
            var radEnd = new Node[N];
            for (int j = 0; j < m; j++)
            {
                var ks = new List<int>();
                for (int k = 0; k < N; k++) if (ok[k] && hitEdge[k] == j) ks.Add(k);
                ks.Sort(delegate (int x, int y) { return hitU[x].CompareTo(hitU[y]); });
                if (surf[j])
                {
                    foreach (int k in ks) { var nd = w.AddNode(hitP[k]); nd.Pinned = true; nd.Hwnd = eh[j]; nd.Side = es[j]; radEnd[k] = nd; }
                    continue;
                }
                var chain = new List<Node>(); var us = new List<float>();
                chain.Add(w.Verts[j]); us.Add(0);
                foreach (int k in ks) { var nd = w.AddNode(hitP[k]); nd.U = hitU[k]; radEnd[k] = nd; chain.Add(nd); us.Add(hitU[k]); }
                chain.Add(w.Verts[(j + 1) % m]); us.Add(1);
                float elen = V2.Dist(V[j], V[(j + 1) % m]);
                var springs = new List<Spring>();
                for (int c = 0; c < chain.Count - 1; c++)
                {
                    float u0 = us[c], u1 = us[c + 1];
                    int n = Math.Max(1, (int)Math.Ceiling((u1 - u0) * elen / 22f));
                    Node prev = chain[c];
                    for (int q = 1; q < n; q++)
                    {
                        float uu = u0 + (u1 - u0) * q / n;
                        var nd = w.AddNode(V2.Lerp(V[j], V[(j + 1) % m], uu)); nd.U = uu;
                        springs.Add(w.AddSpring(prev, nd, 0)); prev = nd;
                    }
                    springs.Add(w.AddSpring(prev, chain[c + 1], 0));
                }
                w.Frame[j] = springs;
            }
            float r0 = 13, spc = M.Clamp(maxR / 13f, 7, 12);
            var spiralNode = new Dictionary<int, Node>();
            for (int k = 0; k < N; k++)
            {
                if (!ok[k] || radEnd[k] == null) continue;
                Node R = radEnd[k]; float len = V2.Dist(hub, R.P); V2 dir = (R.P - hub).Norm();
                var chain = new List<Node>(); var rad = new List<float>();
                chain.Add(w.Hub); rad.Add(0);
                for (int t = 0; ; t++)
                {
                    float r = r0 + spc * (t + (float)k / N);
                    if (r > len * 0.9f || r > len - 6) break;
                    var nd = w.AddNode(hub + dir * r); nd.U = r / len; spiralNode[t * N + k] = nd; chain.Add(nd); rad.Add(r);
                }
                chain.Add(R); rad.Add(len);
                var springs = new List<Spring>();
                for (int c = 0; c < chain.Count - 1; c++)
                {
                    float gap = rad[c + 1] - rad[c];
                    int n = Math.Max(1, (int)Math.Ceiling(gap / 22f));
                    Node prev = chain[c];
                    for (int q = 1; q < n; q++)
                    {
                        float rr = rad[c] + gap * q / n;
                        var nd = w.AddNode(hub + dir * rr); nd.U = rr / len;
                        springs.Add(w.AddSpring(prev, nd, 1)); prev = nd;
                    }
                    springs.Add(w.AddSpring(prev, chain[c + 1], 1));
                }
                w.RadEnd.Add(R); w.Radials.Add(springs);
            }
            int maxKey = -1; foreach (int key in spiralNode.Keys) maxKey = Math.Max(maxKey, key);
            var spl = new List<Spring>();
            for (int g2 = 0; g2 < maxKey; g2++)
            {
                Node a, b;
                if (spiralNode.TryGetValue(g2, out a) && spiralNode.TryGetValue(g2 + 1, out b)) spl.Add(w.AddSpring(a, b, 2));
            }
            spl.Reverse(); w.Spiral = spl;
            return w;
        }

        // ---------------- flies
        void SpawnFly()
        {
            int live = 0; foreach (var f0 in Flies) if (!f0.Dead) live++;
            if (live >= 6) return;
            var m = World.Mons[M.Rng.Next(World.Mons.Count)];
            var f = new Fly();
            int edge = M.Rng.Next(4);
            float x = M.R(m.L + 20, m.R - 20), y = M.R(m.T + 20, m.B - 60);
            if (edge == 0) y = m.T + 3; else if (edge == 1) x = m.L + 3; else if (edge == 2) x = m.R - 4; else y = m.T + 40;
            f.P = new V2(x, y);
            f.Vel = (new V2((m.L + m.R) / 2f, (m.T + m.B) / 2f) - f.P).Norm() * 100;
            Flies.Add(f);
        }

        public Fly CaughtOn(Web w)
        {
            Fly stored = null;
            foreach (var f in Flies) if (!f.Dead && !f.Taken && !f.Ignored && f.Sp != null && f.Sp.W == w) { if (!f.Wrapped) return f; if (stored == null) stored = f; }
            return Energy < 82 ? stored : null;   // the larder: wrapped prey is eaten once there is room again
        }

        void UpdateFlies(float dt)
        {
            flyTimer -= dt;
            if (Online) flyTimer = 5;
            if (flyTimer <= 0) { flyTimer = M.R(7, 16); int live = 0; foreach (var f0 in Flies) if (!f0.Dead && f0.Sp == null) live++; if (live < 3) SpawnFly(); }
            for (int i = Flies.Count - 1; i >= 0; i--)
            {
                var f = Flies[i];
                f.Age += dt;
                if (f.Dead) { Flies.RemoveAt(i); continue; }
                if (f.Carried) { f.P = Sp.Pos + Sp.F * (10 * Sp.S); continue; }
                if (f.Sp == null && Online) { f.Dead = true; continue; }
                if (f.Sp == null)
                {
                    if (f.Wrapped) { f.Dead = true; continue; }
                    f.GoalT -= dt;
                    if (f.GoalT <= 0 || V2.Dist(f.P, f.Goal) < 20)
                    {
                        f.GoalT = M.R(1, 3);
                        Web target = null;
                        foreach (var w in Webs) if (!w.Dragline && w.Hub != null && w.Hub.Active && M.Chance(0.4f)) target = w;
                        if (target != null) f.Goal = target.Hub.P + new V2(M.R(-90, 90), M.R(-90, 90));
                        else { var m = World.Mons[M.Rng.Next(World.Mons.Count)]; f.Goal = new V2(M.R(m.L + 30, m.R - 30), M.R(m.T + 30, m.B - 80)); }
                        if (f.Age > 70) f.Goal = new V2(f.P.X, World.V.T - 200);
                    }
                    V2 desired = (f.Goal - f.P).Norm() * 120;
                    f.Vel += (desired - f.Vel) * Math.Min(1, dt * 2.5f) + new V2(M.R(-1, 1), M.R(-1, 1)) * (900 * dt);
                    if (f.Vel.Len > 190) f.Vel = f.Vel.Norm() * 190;
                    V2 prev = f.P; f.P += f.Vel * dt;
                    if (!World.InMon(f.P))
                    {
                        if (f.Age > 70) { f.Dead = true; continue; }
                        f.P = prev; f.Vel = -f.Vel * 0.5f; f.GoalT = 0;
                    }
                    foreach (var s in ActiveSprings)
                    {
                        if (s.Kind == 3) continue;
                        var sw = s.W; if (sw.BR > sw.BL && (f.P.X < sw.BL || f.P.X > sw.BR || f.P.Y < sw.BT || f.P.Y > sw.BB)) continue;   // nowhere near that web
                        float t, u;
                        if (!M.SegInt(prev, f.P, s.A.P, s.B.P, out t, out u)) continue;
                        float stick = s.Kind == 2 ? s.W.Stick : s.Kind == 1 ? 0.55f : 0.25f;
                        if (!M.Chance(stick)) continue;
                        f.Sp = s; f.St = u; f.StuckT = 0; s.Hits++; if (Br != null && s.W == Br.MyWeb) Br.NoteCatch(); break;
                    }
                }
                else
                {
                    if (!f.Sp.Active) { f.Sp = null; if (f.Wrapped) f.Dead = true; continue; }
                    f.P = V2.Lerp(f.Sp.A.P, f.Sp.B.P, f.St);
                    f.StuckT += dt;
                    if (!f.Wrapped)
                    {
                        f.Struggle -= dt;
                        if (f.Struggle <= 0)
                        {
                            f.Struggle = M.R(0.05f, 0.3f);
                            V2 kick = new V2(M.R(-2, 2), M.R(-2, 2));
                            if (!f.Sp.A.Pinned && !f.Sp.A.Held) f.Sp.A.P += kick;
                            if (!f.Sp.B.Pinned && !f.Sp.B.Held) f.Sp.B.P += kick;
                        }
                        if (f.StuckT > 30 && !f.Taken && !Online) { f.Sp = null; f.Vel = new V2(0, -120); f.GoalT = 0; }
                    }
                }
            }
        }

        // ---------------- rendering
        void Render()
        {
            Cv.BeginFrame();
            DrawPanel();                                       // the status card sits under everything the spider draws
            for (int pass = 0; pass < 2; pass++)
            {
                Cv.Halo = pass == 0;
                if (Cv.Halo && !HaloOn) continue;
                DrawScene();
            }
            Cv.Halo = false;
            DrawKnow();
            DrawThought();
            if (hoverSpider || hoverSpring != null || dragSpider || dragNode != null || hoverSkin != null || dragSkin != null) Cv.HitDisc(cursor, 12);
            Cv.Present(Form.Handle);
        }

        // silk is drawn half see-through, so a spider standing in its web (all fine lines itself) doesn't vanish into it
        public static float WebOpacity = 0.5f;
        static uint Fade(uint c, float k) { uint a = (uint)((c >> 24) * k), r = (uint)(((c >> 16) & 255) * k), gg = (uint)(((c >> 8) & 255) * k), b = (uint)((c & 255) * k); return (a << 24) | (r << 16) | (gg << 8) | b; }
        void DrawScene()
        {
            uint sh = HaloOn ? Fade(cSilkHalo, WebOpacity) : 0, hh = HaloOn ? cHalo : 0;
            foreach (var s in ActiveSprings)
            {
                uint c = s.Kind == 2 ? (s.W.Wear > 0.05f ? AgedSpiral(s.W.Wear) : cSpiral) : s.Kind == 3 ? cDrag : cSilk;
                // the web's history in its silk: threads laid in the last while are brighter, so repairs and extensions
                // stand out against the original until they weather in
                if (s.Kind != 3 && !Cv.Halo) { float age = Time - s.Born; if (age < 900 && s.W.Complete) { int k = (int)(30 * (1 - age / 900)); c = Canvas.Col(Math.Min(255, (int)(c >> 24) + k), 236 + k / 2, 240 + k / 3, 242 + k / 3 > 255 ? 255 : 242 + k / 3); } }
                if (s == hoverSpring && !Cv.Halo) c = cHover; else c = Fade(c, WebOpacity);
                Cv.Line(s.A.P, s.B.P, c, sh);
                if (s.W.Wear > 0.2f && !Cv.Halo && s.Kind != 3 && ((uint)s.Id * 2654435761u) % 100 < (uint)(s.W.Wear * 30)) Cv.Dot(V2.Lerp(s.A.P, s.B.P, ((uint)s.Id * 37 % 80 + 10) / 100f), cDust, 0);   // specks of dust
                if (s.Wet > 0.04f && !Cv.Halo && s.Kind != 3) DrawBeads(s);
            }
            if (CastA != null)
            {
                V2 a = Sp.Spin, b = CastB.P; float e = M.Smooth(CastT);
                V2 tip = V2.Lerp(a, b, e); V2 perp = (b - a).Norm().Right();
                V2 prev = a;
                for (int i = 1; i <= 12; i++)
                {
                    float s = i / 12f;
                    V2 p = V2.Lerp(a, tip, s) + perp * ((float)Math.Sin(s * Math.PI * 2 + Time * 9) * 6 * (1 - e) * s)
                        + new V2(M.Clamp(Wind, -60, 60) * 0.35f, 14) * (4 * s * (1 - s) * (1 - e * 0.85f));
                    Cv.Line(prev, p, Fade(cSilk, WebOpacity), sh); prev = p;
                }
            }
            if (!Cv.Halo) foreach (var w in Webs) DrawSheetHaze(w);
            foreach (var w in Webs)
                if (w.Deco != null && !w.Abandoned && w.Hub != null && w.Hub.Active)
                    for (int i = 0; i + 1 < Math.Min(w.DecoN, w.Deco.Count); i += 2) Cv.Line(w.Hub.P + w.Deco[i], w.Hub.P + w.Deco[i + 1], Fade(cSilk, WebOpacity), sh);
            if (Gossamer > 0 && !Cv.Halo) DrawGossamer(sh);
            if (!Cv.Halo) DrawBrood(sh);
            if (!Cv.Halo) { DrawHusks(); DrawDrips(); }
            DrawAnts(hh);
            foreach (var f in Flies) DrawFly(f, sh, hh);
            if (!Cv.Halo) { DrawSkins(); DrawDust(); }
            DrawMale(sh, hh);
            Sp.Draw(Cv, BodyColor(cSpider), cDim, hh, cSilk, sh);
            DrawEyeshine();
            Sp.DrawExtras(Cv, cSpider, hh);
            DrawHud();
        }

        void DrawFly(Fly f, uint sh, uint hh)
        {
            if (f.Dead) return;
            float s = Math.Max(1f, Scale * 0.85f);
            if (f.Wrapped)
            {
                float sc = (1 - f.Eat) * s; if (sc < 0.15f) return;
                V2 d = f.Sp != null ? (f.Sp.B.P - f.Sp.A.P).Norm() : new V2(1, 0);
                Cv.Ellipse(f.P, d, d.Right(), 4.5f * sc, 3f * sc, 10, cSilk, sh);
                Cv.Line(f.P - d * (3 * sc) - d.Right() * (2 * sc), f.P + d * (3 * sc) + d.Right() * (2 * sc), cSilk, 0);
                Cv.Line(f.P - d * (3 * sc) + d.Right() * (2 * sc), f.P + d * (3 * sc) - d.Right() * (2 * sc), cSilk, 0);
                return;
            }
            V2 dir = f.Sp == null ? f.Vel.Norm() : new V2(0, 1);
            if (dir.Len2 < 0.5f) dir = new V2(1, 0);
            V2 pr = dir.Right();
            if (f.Kind == "ant")
            {
                // an ant stuck in the silk, legs going
                uint ab = Canvas.Col(255, 62, 30, 20); V2 ad = f.Sp != null ? (f.Sp.B.P - f.Sp.A.P).Norm() : new V2(1, 0), au = ad.Right();
                float kick = f.Struggle < 0.06f ? 1.4f : 0.4f;
                for (int k = -1; k <= 1; k++) { V2 hip = f.P + ad * (k * 1.2f * s * 0.62f); Cv.Line(hip, hip + au * (2.4f * s * 0.62f) + ad * (k * kick), ab, 0); Cv.Line(hip, hip - au * (2.4f * s * 0.62f) - ad * (k * kick), ab, 0); }
                Cv.Ellipse(f.P + ad * (2.8f * s * 0.62f), ad, au, 1.5f * s * 0.62f, 1.3f * s * 0.62f, 8, ab, hh);
                Cv.Ellipse(f.P - ad * (2f * s * 0.62f), ad, au, 2.4f * s * 0.62f, 1.8f * s * 0.62f, 10, ab, hh);
                if (f.Wrap > 0) { int n = (int)(f.Wrap * 5); for (int i = 0; i < n; i++) { V2 d = V2.FromAngle(i * 1.3f + f.Wrap * 3); Cv.Line(f.P - d * (3 * s), f.P + d * (3 * s), cSilk, 0); } }
                return;
            }
            if (f.Kind == "gnat")
            {
                Cv.Dot(f.P, cFly, hh);
                float ga = f.Struggle < 0.06f ? 1.4f : 0.5f;
                Cv.Line(f.P, f.P + (-dir).Rot(ga) * (2.2f * s), cWing, 0); Cv.Line(f.P, f.P + (-dir).Rot(-ga) * (2.2f * s), cWing, 0);
                if (f.Wrap > 0) { int n = (int)(f.Wrap * 4); for (int i = 0; i < n; i++) { V2 d = V2.FromAngle(i * 1.3f + f.Wrap * 3); Cv.Line(f.P - d * (2.5f * s), f.P + d * (2.5f * s), cSilk, 0); } }
                return;
            }
            if (f.Kind == "wasp")
            {
                // a wasp caught in silk: thrashing, sting curled forward
                V2 j = f.Struggle < 0.06f ? pr * (0.8f * s * (float)Math.Sin(FrameNo * 0.9f)) : new V2(0, 0);
                Cv.Ellipse(f.P + j - dir * (2.2f * s), dir, pr, 2.8f * s, 1.5f * s, 8, cWaspBody, hh);
                Cv.Ellipse(f.P + j + dir * (1.4f * s), dir, pr, 1.3f * s, 1.1f * s, 6, cFly, hh);
                Cv.Line(f.P + j - dir * (1.6f * s) + pr * (1.4f * s), f.P + j - dir * (1.6f * s) - pr * (1.4f * s), cFly, 0);
                Cv.Line(f.P + j - dir * (3f * s) + pr * (1.1f * s), f.P + j - dir * (3f * s) - pr * (1.1f * s), cFly, 0);
                float wa2 = f.Struggle < 0.06f ? 1.5f : 0.6f;
                Cv.Line(f.P + j, f.P + j + (-dir).Rot(wa2) * (5f * s), cWing, 0); Cv.Line(f.P + j, f.P + j + (-dir).Rot(-wa2) * (5f * s), cWing, 0);
                return;
            }
            if (f.Kind == "bee")
            {
                // a bee caught in silk: buzzing hard, abdomen curling to sting
                uint amber = Canvas.Col(255, 228, 172, 44), dk = Canvas.Col(255, 44, 32, 20);
                V2 j = f.Struggle < 0.06f ? pr * (0.7f * s * (float)Math.Sin(FrameNo * 1.1f)) : new V2(0, 0);
                Cv.FillEllipse(f.P + j - dir * (1.4f * s), dir, pr, 2.5f * s, 1.7f * s, amber);
                Cv.Ellipse(f.P + j - dir * (1.4f * s), dir, pr, 2.5f * s, 1.7f * s, 10, dk, hh);
                Cv.Line(f.P + j - dir * (1.6f * s) + pr * (1.5f * s), f.P + j - dir * (1.6f * s) - pr * (1.5f * s), dk, 0);
                Cv.Line(f.P + j - dir * (2.7f * s) + pr * (1.2f * s), f.P + j - dir * (2.7f * s) - pr * (1.2f * s), dk, 0);
                Cv.Ellipse(f.P + j + dir * (1f * s), dir, pr, 1.3f * s, 1.3f * s, 8, dk, hh);
                Cv.Dot(f.P + j + dir * (2.5f * s), dk, hh);
                float wb = f.Struggle < 0.06f ? ((FrameNo & 1) == 0 ? 0.6f : 1.4f) : 0.5f;
                Cv.Line(f.P + j, f.P + j + (-dir).Rot(wb) * (4f * s), cWing, 0); Cv.Line(f.P + j, f.P + j + (-dir).Rot(-wb) * (4f * s), cWing, 0);
                if (f.Wrap > 0) { int n = (int)(f.Wrap * 6); for (int i = 0; i < n; i++) { V2 d = V2.FromAngle(i * 1.1f + f.Wrap * 3); Cv.Line(f.P - d * (4 * s), f.P + d * (4 * s), cSilk, 0); } }
                return;
            }
            if (f.Kind == "butterfly")
            {
                // a butterfly in the web: wings stuck open, beating now and then
                uint wing = Canvas.Col(255, 236, 124, 36), dk = Canvas.Col(255, 40, 30, 24);
                float open = f.Struggle < 0.06f ? 1f : 0.75f;
                for (int sd = -1; sd <= 1; sd += 2)
                {
                    V2 fw = f.P + pr * (sd * 3.6f * open * s) + dir * (0.8f * s), hw = f.P + pr * (sd * 2.6f * open * s) - dir * (1.8f * s);
                    Cv.FillEllipse(hw, pr, dir, 2.2f * s * open, 1.8f * s, Canvas.Col(255, 200, 104, 30)); Cv.Ellipse(hw, pr, dir, 2.2f * s * open, 1.8f * s, 10, dk, hh);
                    Cv.FillEllipse(fw, pr, dir, 3.2f * s * open, 2.2f * s, wing); Cv.Ellipse(fw, pr, dir, 3.2f * s * open, 2.2f * s, 12, dk, hh);
                }
                Cv.Line(f.P - dir * (2.6f * s), f.P + dir * (2.2f * s), dk, hh);
                if (f.Wrap > 0) { int n = (int)(f.Wrap * 7); for (int i = 0; i < n; i++) { V2 d = V2.FromAngle(i * 1.1f + f.Wrap * 3); Cv.Line(f.P - d * (5 * s), f.P + d * (5 * s), cSilk, 0); } }
                return;
            }
            if (f.Kind == "moth")
            {
                // a moth caught in silk: wings spread and fluttering
                float open = f.Struggle < 0.06f ? 1f : 0.6f;
                Cv.Ellipse(f.P, dir, pr, 3.2f * s, 1.4f * s, 8, cMothBody, hh);
                for (int sd = -1; sd <= 1; sd += 2)
                {
                    V2 tip = f.P + pr * (sd * (3 + 4 * open) * s) - dir * (1.5f * s), back = f.P - dir * (4.5f * s) + pr * (sd * (1 + 3 * open) * s);
                    Cv.Line(f.P + dir * (1.5f * s), tip, cMothWing, hh); Cv.Line(tip, back, cMothWing, hh);
                }
                if (f.Wrap > 0) { int n = (int)(f.Wrap * 7); for (int i = 0; i < n; i++) { V2 d = V2.FromAngle(i * 1.1f + f.Wrap * 3); Cv.Line(f.P - d * (5 * s), f.P + d * (5 * s), cSilk, 0); } }
                return;
            }
            Cv.Ellipse(f.P - dir * (0.5f * s), dir, pr, 2.4f * s, 1.5f * s, 8, cFly, hh);
            Cv.Dot(f.P + dir * (2.6f * s), cFly, hh);
            float wa = f.Sp == null ? ((FrameNo & 1) == 0 ? 0.7f : 1.5f) : (f.Struggle < 0.06f ? 1.4f : 0.5f);
            Cv.Line(f.P, f.P + (-dir).Rot(wa) * (4.5f * s), cWing, 0);
            Cv.Line(f.P, f.P + (-dir).Rot(-wa) * (4.5f * s), cWing, 0);
            if (f.Wrap > 0)
            {
                int n = (int)(f.Wrap * 6);
                for (int i = 0; i < n; i++)
                {
                    V2 d = V2.FromAngle(i * 1.1f + f.Wrap * 3);
                    Cv.Line(f.P - d * (4 * s), f.P + d * (4 * s), cSilk, 0);
                }
            }
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
#if !MAC
            try { if (!Native.SetProcessDpiAwarenessContext(new IntPtr(-4))) Native.SetProcessDPIAware(); }
            catch { try { Native.SetProcessDPIAware(); } catch { } }
#endif
            string name = "Clawde"; int[] rgb = { 217, 119, 87 };   // Claude orange
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] == "--name") name = args[++i];
                else if (args[i] == "--profile") Plat.Profile = args[++i];
                else if (args[i] == "--species") Game.ArgSpecies = Game.NormSpecies(args[++i]);
                else if (args[i] == "--parent") int.TryParse(args[++i], out Game.ArgParent);
                else if (args[i] == "--kin") Game.ArgKin = args[++i];
                else if (args[i] == "--at") { var q = args[++i].Split(','); int ax, ay; if (q.Length == 2 && int.TryParse(q[0], out ax) && int.TryParse(q[1], out ay)) { Game.ArgAt = new V2(ax, ay); Game.ArgHasAt = true; } }
                else if (args[i] == "--color")
                {
                    var p = args[++i].Split(',');
                    int r, gg, b;
                    if (p.Length == 3 && int.TryParse(p[0], out r) && int.TryParse(p[1], out gg) && int.TryParse(p[2], out b)) rgb = new int[] { r, gg, b };
                }
            }
            Game.ArgChild = Array.IndexOf(args, "--child") >= 0;
            Game.ArgColor = Array.IndexOf(args, "--color") >= 0;
            if (!Game.ArgColor && Game.ArgSpecies != null) rgb = Game.SpeciesColor(Game.ArgSpecies);
            bool reset = Array.IndexOf(args, "--reset") >= 0, updated = Array.IndexOf(args, "--updated") >= 0;
            var safe = new StringBuilder(); foreach (char c in name) safe.Append(char.IsLetterOrDigit(c) ? c : '_');
            M.LogName = "clawde_" + safe + ".log";
            bool created;
            using (var mtx = new Mutex(true, "Clawde_" + safe, out created))
            {
                if (!created && (reset || updated))          // the old spider is closing to make way for the new one
                {
                    try { created = mtx.WaitOne(15000); } catch (AbandonedMutexException) { created = true; }
                }
                if (!created) return;
                if (reset) Game.WipeSaves(name, Game.ArgSpecies ?? "orb");
#if MAC
                MacPlat.Init();
                SpiderArena.Hub.StartInProcess(args);       // the arena hub runs on a thread inside the app on macOS
                var g = new Game(); g.Name = name; g.Rgb = rgb;
                g.Start();
                var clock = Stopwatch.StartNew();
                while (true)
                {
                    double t0 = clock.Elapsed.TotalSeconds;
                    MacPlat.Pump();
                    g.MacFrame();
                    MacPlat.Flush();
                    double spent = clock.Elapsed.TotalSeconds - t0;
                    if (spent < 1 / 60.0) Thread.Sleep((int)((1 / 60.0 - spent) * 1000));
                }
#else
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e) { M.Log(e.Exception.ToString()); };
                bool showSplash = Array.IndexOf(args, "--nosplash") < 0 || updated;
                if (showSplash)
                {
                    string sp = Game.ArgSpecies;            // the splash shows this spider's own kind
                    if (sp == null)
                        try { sp = J.S(J.Parse(File.ReadAllText(Path.Combine(Game.BaseDir, "clawde_self_" + name + ".json"))), "species"); } catch { }
                    var splash = new Splash(rgb, Game.NormSpecies(sp)); splash.Show();
                }
                if (updated) Splash.Status = "updated!";
                // a release build checks for a newer one while the splash plays (never the family's children or test profiles)
                if (!Game.ArgChild && Plat.Profile == null && !updated && Array.IndexOf(args, "--noupdate") < 0 && Updater.Run(args)) return;
                var g = new Game(); g.Name = name; g.Rgb = rgb;
                g.Start();
                Application.Run(g.Form);
#endif
            }
        }
    }
}
