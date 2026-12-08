// Phase 1 of the adaptive web work (see ADAPTIVE-WEBS.md): what the spider knows, what it wants, what it can afford.
//
//   Surface memory - only the stretches of window and screen edges it has actually been near count as places it
//                    could anchor silk. It finds out about the rest by exploring.
//   Window stability - learned per window class: how often windows of that kind move or vanish while watched.
//                    Kept between runs, so it learns that the browser is a poor anchor and the taskbar a good one.
//   Ambition       - how big a web it wants right now: personality, silk, energy, age, hunger, competition.
//   Silk           - a finite reserve. Strands cost silk by length and type, eaten silk comes mostly back,
//                    feeding and time refill it. Building pauses when it runs dry.
//   Site search    - corners, facing gaps, and spans between unrelated surfaces (a window and a screen edge,
//                    two windows, across adjacent monitors), sized from the ambition and the room, never from a
//                    fixed template; scored on fit, anchor stability, memory of the place and what it'll cost.
//   Diagnostics    - "Show what it knows": remembered surfaces, the candidates and their scores, and why it chose.

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using SpiderShared;

namespace DeskSpider
{
    class KnownSurf { public float A = float.MaxValue, B = float.MinValue; public float SeenT; }
    class WinStat { public float Obs, Moves, Gone; }
    class SiteNote { public V2[] Poly; public V2 Hub; public float Score; public string Kind; public bool Chosen; }

    partial class Game
    {
        // ---------------- surface memory
        readonly Dictionary<string, KnownSurf> known = new Dictionary<string, KnownSurf>();
        float surveyT;

        static string SurfKey(IntPtr h, int side) { return h.ToInt64() + ":" + side; }
        // positions along a window's edge are kept relative to the window, so they stay right when it moves
        float SurfBase(IntPtr h, bool hz)
        {
            if (h == IntPtr.Zero) return 0;
            foreach (var w in World.Wins) if (w.H == h) return hz ? w.R.L : w.R.T;
            return float.NaN;
        }
        public float SightRange { get { return IsJumper ? 430 : IsHouse ? 300 : IsCellar ? 220 : 260; } }

        // windows changing: as soon as they settle, it re-checks whatever it was planning against the new layout
        bool quietSite; long winSig; float winMovedT = -1; bool winPending;
        void WatchWindows()
        {
            long sig = World.Wins.Count;                        // (the same windows in a different stacking order don't count)
            foreach (var w in World.Wins) sig += ((long)w.R.L * 7 + w.R.T * 13 + w.R.R * 17 + w.R.B * 19) * 1000003L ^ w.H.ToInt64();
            if (sig != winSig) { winSig = sig; winPending = true; winMovedT = Time; return; }
            if (!winPending || Time - winMovedT < 0.25f || Br == null) return;
            winPending = false;
            var bw = Br.BuildingWeb;
            if (bw != null && !PlanClear(bw))
            {
                bool laid = bw.ActiveCount() > 0;
                M.Log("SITE: a window has come over where it meant to build; " + (laid ? "leaving that start and " : "") + "rethinking");
                Br.Restart();                                   // (aborts the build)
                if (Br.MyWeb == bw && !bw.Grows) { Abandon(bw); Br.MyWeb = null; }
                else if (!laid) { Webs.Remove(bw); if (Br.MyWeb == bw) Br.MyWeb = null; }
                Br.ReplanNow = true;
                if (bw.Target > 0) ProjectTarget = bw.Target;      // same ambition, somewhere else
            }
            // what it's thinking of shown fresh at once, not whenever it next gets round to it
            if (Br.MyWeb != null && Br.MyWeb.Complete && Br.MyWeb.Hub != null) { var pr = Propose(Br.MyWeb, Br.MyWeb.Grows); GrowProps = pr.Count > 40 ? pr.GetRange(0, 40) : pr; }
            else if (Br.BuildingWeb == null && Br.MyWeb == null && ShowKnow) { float keep = Project; quietSite = true; try { FindSite(Sp); } finally { quietSite = false; } ProjectTarget = keep; }
        }

        // nothing it hasn't built yet now lies under a window
        public bool PlanClear(Web w)
        {
            foreach (var n in w.Nodes) if (!n.Active && Covered(n.P, n.Hwnd)) return false;   // (silk already laid stays where it is)
            return true;
        }
        // is there a window over this spot? Only windows above the one it's anchored to count (they come in z-order,
        // top first): an edge that's on show is not covered just because a bigger window lies behind it
        public bool Covered(V2 p) { return Covered(p, IntPtr.Zero); }
        public bool Covered(V2 p, IntPtr on)
        {
            foreach (var win in World.Wins)
            {
                if (on != IntPtr.Zero && win.H == on) break;
                if (win.Cls == "Shell_TrayWnd" || win.Cls == "Shell_SecondaryTrayWnd") continue;
                var R = win.R;
                if (p.X > R.L + 3 && p.X < R.R - 3 && p.Y > R.T + 3 && p.Y < R.B - 3) return true;
            }
            return false;
        }

        void UpdateSurvey(float dt)
        {
            WatchWindows();
            surveyT -= dt; if (surveyT > 0) return; surveyT = 0.5f;
            float R = SightRange * (0.7f + 0.3f * Sp.S);
            foreach (var s in World.Segs)
            {
                float a = M.Clamp(s.Along(Sp.Pos), s.A, s.B);
                float d = V2.Dist(s.At(a), Sp.Pos); if (d > R) continue;
                float half = (float)Math.Sqrt(R * R - d * d);
                float b0 = SurfBase(s.Hwnd, s.Hz); if (float.IsNaN(b0)) continue;
                string k = SurfKey(s.Hwnd, s.Side); KnownSurf ks;
                if (!known.TryGetValue(k, out ks)) { ks = new KnownSurf(); known[k] = ks; }
                ks.A = Math.Min(ks.A, Math.Max(s.A, a - half) - b0); ks.B = Math.Max(ks.B, Math.Min(s.B, a + half) - b0); ks.SeenT = Time;
            }
            UpdateWinStats(0.5f);
        }

        // the part of a seg it knows about, or null
        public Seg KnownPartOf(Seg s) { return KnownPart(s); }
        Seg KnownPart(Seg s)
        {
            KnownSurf ks; if (!known.TryGetValue(SurfKey(s.Hwnd, s.Side), out ks)) return null;
            float b0 = SurfBase(s.Hwnd, s.Hz); if (float.IsNaN(b0)) return null;
            int a = (int)Math.Max(s.A, ks.A + b0), b = (int)Math.Min(s.B, ks.B + b0);
            if (b - a < 30) return null;
            return new Seg { Hz = s.Hz, C = s.C, A = a, B = b, N = s.N, Hwnd = s.Hwnd, Side = s.Side };
        }
        public float KnownFrac(Seg s)
        {
            var k = KnownPart(s); return k == null ? 0 : M.Clamp(k.Len / Math.Max(1f, s.Len), 0, 1);
        }
        public float KnownLength { get { float t = 0; foreach (var s in World.Segs) { var k = KnownPart(s); if (k != null) t += k.Len; } return t; } }

        // ---------------- window stability, learned per window class
        readonly Dictionary<string, WinStat> winStats = new Dictionary<string, WinStat>();
        readonly Dictionary<IntPtr, RC> lastRects = new Dictionary<IntPtr, RC>();
        readonly Dictionary<IntPtr, string> lastCls = new Dictionary<IntPtr, string>();
        readonly Dictionary<IntPtr, float> movedAt = new Dictionary<IntPtr, float>();

        void UpdateWinStats(float dt)
        {
            var now = new HashSet<IntPtr>();
            foreach (var w in World.Wins)
            {
                if (w.Cls == null || w.Cls.EndsWith("TrayWnd")) continue;
                now.Add(w.H);
                WinStat st; if (!winStats.TryGetValue(w.Cls, out st)) { st = new WinStat(); winStats[w.Cls] = st; }
                st.Obs += dt / 3600f;
                RC old;
                if (lastRects.TryGetValue(w.H, out old) && (old.L != w.R.L || old.T != w.R.T || old.R != w.R.R || old.B != w.R.B))
                {
                    float last; if (!movedAt.TryGetValue(w.H, out last) || Time - last > 4)
                    {
                        st.Moves++;   // one drag counts once
                        if (Debug) M.Log("WINDOW: a " + w.Cls + " moved; it now trusts that kind " + (int)(100 / (1 + (st.Moves * 0.4f + st.Gone) / (st.Obs + 0.3f) * 0.25f)) + "%");
                    }
                    movedAt[w.H] = Time;
                }
                lastRects[w.H] = w.R; lastCls[w.H] = w.Cls;
            }
            var gone = new List<IntPtr>();
            foreach (var h in lastRects.Keys) if (!now.Contains(h)) gone.Add(h);
            foreach (var h in gone)
            {
                string c; WinStat st;
                if (lastCls.TryGetValue(h, out c) && winStats.TryGetValue(c, out st)) st.Gone++;
                lastRects.Remove(h); lastCls.Remove(h); movedAt.Remove(h);
            }
        }

        // 0..1: how much it trusts this window to stay put (screen edges and the taskbar: completely)
        public float Stability(IntPtr h)
        {
            if (h == IntPtr.Zero) return 1;
            string cls = null; foreach (var w in World.Wins) if (w.H == h) cls = w.Cls;
            if (cls == null) return 0.5f;
            if (cls.EndsWith("TrayWnd")) return 1;
            float f = 1;
            WinStat st; if (winStats.TryGetValue(cls, out st)) f = 1 / (1 + (st.Moves * 0.4f + st.Gone) / (st.Obs + 0.3f) * 0.25f);
            float mv; if (movedAt.TryGetValue(h, out mv) && Time - mv < 120) f *= 0.4f;   // it's being moved about right now
            return M.Clamp(f, 0.05f, 1);
        }

        // ---------------- silk
        public float Silk = -1; float lastEnergyForSilk = -1;
        public float SilkCap { get { return 12000 + 5000 * Math.Min(Stage, AdultStage); } }
        public bool SilkResting;
        public bool SilkLow { get { return Silk >= 0 && Silk < SilkCap * 0.05f; } }
        static float SilkCost(Spring s) { return V2.Dist(s.A.P, s.B.P) * (s.Kind == 2 ? 1.2f : s.Kind == 3 ? 0.5f : 1f); }

        void UpdateSilk(float dt)
        {
            if (Silk < 0) Silk = SilkCap * 0.8f;
            if (Debug && Time > 1)
            {
                // test hooks: silk.flag "0.2" sets the reserve to that fraction; grand.flag sets it on a big project
                string sf = Path.Combine(Plat.DataDir, "silk.flag"), gf = Path.Combine(Plat.DataDir, "grand.flag");
                if (File.Exists(sf)) { float v; if (float.TryParse(File.ReadAllText(sf).Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) Silk = SilkCap * v; try { File.Delete(sf); } catch { } M.Log("debug: silk set to " + (int)Silk); }
                if (File.Exists(gf)) { grandUntil = Time + 3600 * 3; grandMul = M.R(4, 8); try { File.Delete(gf); } catch { } M.Log("debug: grand ambition"); }
                // tear.flag: something tears through the web being built (a third of its laid lines) and startles the spider
                string tf = Path.Combine(Plat.DataDir, "tear.flag");
                if (File.Exists(tf) && Br.BuildingWeb != null)
                {
                    float frac = 0.33f; try { float.TryParse(File.ReadAllText(tf).Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out frac); if (frac <= 0) frac = 0.33f; File.Delete(tf); } catch { }
                    var act = new List<Spring>(); foreach (var sp2 in Br.BuildingWeb.Springs) if (sp2.Active) act.Add(sp2);
                    int nb = 0; foreach (var sp2 in act) if (M.Chance(frac)) { Break(sp2); nb++; }
                    M.Log("debug: tore " + nb + " strands"); Br.Restart();
                }
            }
            // the glands refill slowly (about two hours from empty), faster at rest, barely at all when starving
            float regen = SilkCap / 2400f * (SilkResting ? 4 : 1) * (Energy > 30 ? 1 : 0.3f);
            // and a meal goes partly into silk
            if (lastEnergyForSilk >= 0 && Energy > lastEnergyForSilk + 0.5f) Silk += (Energy - lastEnergyForSilk) * SilkCap / 160f;
            lastEnergyForSilk = Energy;
            Silk = Math.Min(SilkCap, Silk + regen * dt);
        }
        public void ChargeSilk(Spring s) { if (Silk >= 0) Silk = Math.Max(0, Silk - SilkCost(s)); }
        public void RefundSilk(Spring s) { if (Silk >= 0) Silk = Math.Min(SilkCap, Silk + 0.7f * SilkCost(s)); }
        public float WebCost(Web w) { float c = 0; foreach (var s in w.Springs) if (!s.Active) c += SilkCost(s); return c; }

        // ---------------- ambition: how big a web it wants now
        // Aspire is life history: webs that caught well make it bolder next time, failures make it more modest.
        public float Aspire = 1;
        // what it has learned of each kind of site: hours spent in webs of that kind and what they caught
        readonly Dictionary<string, float[]> kindStats = new Dictionary<string, float[]>();
        float KindFactor(string kind)
        {
            float[] k; if (kind == null || !kindStats.TryGetValue(kind, out k) || k[0] < 0.3f) return 1;
            float tot = 0, hrs = 0; foreach (var v in kindStats.Values) { tot += v[1]; hrs += v[0]; }
            float mine = k[1] / k[0], all = (tot + 1) / (hrs + 0.5f);
            return M.Clamp((float)Math.Sqrt((mine + 0.2f) / (all + 0.2f)), 0.5f, 1.8f);   // a kind that has fed it well pulls
        }
        void NoteWebOutcome(Web w)
        {
            if (!w.Complete) { Aspire = M.Clamp(Aspire * 0.92f, 0.5f, 8); return; }
            float hrs = w.Age / 3600f, rate = w.Catches / (hrs + 0.15f);
            if (w.SiteKind != null)
            {
                float[] k; if (!kindStats.TryGetValue(w.SiteKind, out k)) { k = new float[2]; kindStats[w.SiteKind] = k; }
                k[0] += hrs; k[1] += w.Catches;
                M.Log("LEARN: " + w.SiteKind + " sites: " + k[1] + " catches in " + k[0].ToString("0.0") + "h (pull x" + KindFactor(w.SiteKind).ToString("0.00") + ")");
            }
            float was = Aspire;
            if (rate > 3) Aspire *= 1.25f; else if (rate > 1) Aspire *= 1.08f; else if (hrs > 0.3f) Aspire *= 0.88f;
            Aspire = M.Clamp(Aspire, 0.5f, 8);
            M.Log("ASPIRE: web caught " + w.Catches + " in " + hrs.ToString("0.0") + "h; aspiration " + was.ToString("0.00") + " -> " + Aspire.ToString("0.00"));
        }
        public float Ambition()
        {
            float a = 0.55f + 0.7f * Bold + 0.55f * Restless;                    // personality: 0.55 .. 1.8
            float silkF = M.Clamp(Silk / (SilkCap * 0.6f), 0.25f, 1.25f);        // what it has to spend
            float eF = Energy < 25 ? 0.6f : Energy > 90 ? 0.8f : Energy < 70 ? 1.15f : 1f;   // hungry spiders invest in capture area; sated ones build small
            float ageF = 0.45f + 0.11f * Math.Min(Stage, AdultStage);
            float compF = 1; foreach (var r in Rivals.Values) if (V2.Dist(r.Pos, Sp.Pos) < 600) compF *= 0.85f;
            return M.Clamp(a * silkF * eF * ageF * compF * Aspire * (IsHouse ? 1.4f : IsCellar ? 1.5f : 1), 0.25f, 12f);
        }
        float grandUntil, grandMul = 1;
        // Not a size class: a wide, heavy-tailed spread around what this spider, with this history, wants. Most webs are
        // modest; established hunters build bigger; now and then one sets its heart on something enormous.
        public float TargetSpan()
        {
            float g1 = (float)(Math.Sqrt(-2 * Math.Log(M.R(1e-4f, 1))) * Math.Cos(6.2832 * M.R(0, 1)));
            float t = 200 * Ambition() * (float)Math.Exp(0.5f * g1);
            if (Time > grandUntil && Silk > SilkCap * 0.6f && Energy > 45 && M.Chance(0.03f + 0.1f * Bold * Restless * Math.Min(1.5f, Aspire)))
            {
                grandUntil = Time + 3600 * 3; grandMul = M.R(3, 8);
                M.Log("AMBITION: setting out to build something big (x" + grandMul.ToString("0.0") + ")");
            }
            if (Time < grandUntil) t *= grandMul;
            return Math.Min(t, 6000);
        }

        // ---------------- the site search
        public List<SiteNote> SiteNotes = new List<SiteNote>();
        public string SiteWhy = "";
        public bool ShowKnow = File.Exists(Path.Combine(Plat.DataDir, "know.flag"));

        class Cand { public V2[] Poly; public IntPtr[] Vh, Eh; public int[] Vs, Es; public bool[] Surf; public V2 Hub; public string Kind; public float Size, Score; public string Why; }

        // the size of web it's set on for this project (chosen once, when it starts looking; lowered if nothing fits)
        public float ProjectTarget = -1, LastFit = 1;
        public float Project { get { if (ProjectTarget < 0) { ProjectTarget = TargetSpan(); M.Log("PROJECT: wants a web of about " + (int)ProjectTarget + "px"); } return ProjectTarget; } }

        public Web FindSite(Spider sp, bool anywhere = false, bool omniscient = false)
        {
            // a house spider isn't looking for a space its web will fit: only a corner for the retreat, with room around
            // it to grow into - the web is whatever it makes of the surroundings, over however long it lives there
            float target = IsHouse ? Math.Min(Project, 150) : Project;
            var segs = new List<Seg>();
            foreach (var s in World.Segs) { var k = omniscient ? s : KnownPart(s); if (k != null) segs.Add(k); }
            var cands = new List<Cand>();
            float wf = WebSizeFactor();
            if (!IsHouse) Frameworks(sp, segs, target, cands);
            bool templates = IsHouse || cands.Count == 0;

            for (int i = 0; i < segs.Count && templates; i++)
            {
                Seg h = segs[i]; if (!h.Hz) continue;
                for (int j = 0; j < segs.Count; j++)
                {
                    Seg v = segs[j]; if (v.Hz) continue;
                    float dx = v.N.X, dy = h.N.Y;
                    // where the two lines cross, and how far each surface reaches from there (into the open side)
                    V2 C = new V2(v.C, h.C);
                    float h0 = dx > 0 ? h.A - C.X : C.X - h.B, h1 = dx > 0 ? h.B - C.X : C.X - h.A;   // distance range along h, away from v
                    float v0 = dy > 0 ? v.A - C.Y : C.Y - v.B, v1 = dy > 0 ? v.B - C.Y : C.Y - v.A;   // along v, away from h
                    if (h1 < 60 || v1 < 60) continue;
                    h0 = Math.Max(0, h0); v0 = Math.Max(0, v0);
                    if (h0 > target * 1.5f || v0 > target * 1.5f) continue;             // the surfaces are too far apart to span
                    bool corner = h0 < 2 && v0 < 2;
                    if (IsHouse && !corner) continue;                                   // (a funnel needs a real corner, for now)
                    float want = target * M.R(0.8f, 1.25f);
                    float a = Math.Min(h1 - 5, h0 + want), b = Math.Min(v1 - 5, v0 + want);
                    V2[] poly = null; V2 A = new V2(), B = new V2();
                    for (int tries = 0; tries < 5; tries++)
                    {
                        A = new V2(C.X + dx * a, C.Y); B = new V2(C.X, C.Y + dy * b);
                        if (corner) poly = new V2[] { C, A, B };
                        else poly = new V2[] { new V2(C.X + dx * h0, C.Y), A, B, new V2(C.X, C.Y + dy * v0) };
                        if (RegionFree(poly)) break;
                        poly = null; a = h0 + (a - h0) * 0.75f; b = v0 + (b - v0) * 0.75f;
                        if (a - h0 < 70 || b - v0 < 70) break;
                    }
                    if (poly == null) continue;
                    var c = new Cand { Poly = poly, Kind = corner ? "corner" : "span" };
                    if (corner)
                    {
                        c.Vh = new IntPtr[] { h.Hwnd, h.Hwnd, v.Hwnd }; c.Vs = new int[] { h.Side, h.Side, v.Side };
                        c.Surf = new bool[] { true, false, true }; c.Eh = new IntPtr[] { h.Hwnd, IntPtr.Zero, v.Hwnd }; c.Es = new int[] { h.Side, 0, v.Side };
                        float la = V2.Dist(B, C), lb = V2.Dist(A, C), lc = V2.Dist(A, B);
                        V2 inc = (A * la + B * lb + C * lc) / (la + lb + lc);
                        c.Hub = V2.Lerp(inc, (A + B + C) / 3f, 0.5f);
                    }
                    else
                    {
                        c.Vh = new IntPtr[] { h.Hwnd, h.Hwnd, v.Hwnd, v.Hwnd }; c.Vs = new int[] { h.Side, h.Side, v.Side, v.Side };
                        c.Surf = new bool[] { true, false, true, false }; c.Eh = new IntPtr[] { h.Hwnd, IntPtr.Zero, v.Hwnd, IntPtr.Zero }; c.Es = new int[] { h.Side, 0, v.Side, 0 };
                        c.Hub = (poly[0] + poly[1] + poly[2] + poly[3]) / 4f;
                    }
                    c.Size = (float)Math.Sqrt(Math.Max(1, (a - h0) * (b - v0))); c.Score = corner ? 2.6f : 2.2f;
                    cands.Add(c);
                }
            }
            // facing parallel surfaces: ceiling over floor, wall facing wall - any windows, any distance it can span
            float maxGap = Math.Max(IsCobweb ? 420 : 240, target * 2.2f);
            for (int i = 0; i < segs.Count && templates; i++)
                for (int j = 0; j < segs.Count; j++)
                {
                    Seg p = segs[i], q = segs[j]; if (p.Hz != q.Hz || i == j || IsHouse) continue;
                    if (p.Hz ? !(p.N.Y > 0 && q.N.Y < 0) : !(p.N.X > 0 && q.N.X < 0)) continue;
                    float D = q.C - p.C; if (D < 60 || D > maxGap) continue;
                    float lo = Math.Max(p.A, q.A) + 4, hi = Math.Min(p.B, q.B) - 4;
                    if (hi - lo < 80) continue;
                    float hw = Math.Min((hi - lo) / 2, Math.Max(45, target * M.R(0.4f, 0.65f)));
                    float m = M.R(lo + hw, hi - hw);
                    V2[] poly;
                    if (p.Hz) poly = new V2[] { new V2(m - hw, p.C), new V2(m + hw, p.C), new V2(m + hw, q.C), new V2(m - hw, q.C) };
                    else poly = new V2[] { new V2(p.C, m + hw), new V2(p.C, m - hw), new V2(q.C, m - hw), new V2(q.C, m + hw) };
                    if (!RegionFree(poly)) continue;
                    var c = new Cand { Poly = poly, Kind = p.Hwnd == q.Hwnd ? "gap" : "gap between two surfaces" };
                    c.Vh = new IntPtr[] { p.Hwnd, p.Hwnd, q.Hwnd, q.Hwnd }; c.Vs = new int[] { p.Side, p.Side, q.Side, q.Side };
                    c.Surf = new bool[] { true, false, true, false }; c.Eh = new IntPtr[] { p.Hwnd, IntPtr.Zero, q.Hwnd, IntPtr.Zero }; c.Es = new int[] { p.Side, 0, q.Side, 0 };
                    c.Hub = p.Hz ? new V2(m, p.C + D * 0.45f) : new V2((p.C + q.C) / 2f, m);
                    c.Size = (float)Math.Sqrt(D * hw * 2); c.Score = 2.2f + (p.Hwnd != q.Hwnd ? 0.6f : 0);    // a gap between windows is a flight path
                    cands.Add(c);
                }

            SiteNotes.Clear();
            if (cands.Count == 0) { SiteWhy = known.Count == 0 ? "hasn't explored yet" : "nowhere it knows of fits a web"; return null; }

            // score: shape, fit to what it wants, anchors it trusts, what it remembers of the place, how far it is
            foreach (var c in cands)
            {
                float fit = (float)Math.Exp(-Math.Abs(Math.Log(c.Size / target)) * 1.1f);
                float stab = 1; foreach (var h in c.Vh) stab = Math.Min(stab, Stability(h));
                float d = V2.Dist(sp.Pos, c.Hub);
                c.Score *= (0.08f + fit * fit) * (0.15f + stab) * SiteFactor(c.Hub);
                c.Score *= KindFactor(c.Kind);                                       // what it has learned of places like this   // it wants what it set out to build
                if (IsHouse)
                {
                    c.Score *= DarkSpot(c.Hub);
                    // room to grow: how much surface it knows of within reach of this corner, for lines to tie to
                    float room = 0, R = Math.Max(200, Project);
                    foreach (var sg in segs) { float lo = sg.A, hi = sg.B; V2 m = sg.At((lo + hi) / 2); if (V2.Dist(m, c.Hub) < R) room += sg.Len; }
                    c.Score *= 0.4f + Math.Min(1.6f, room / (3 * R));
                }
                if (!anywhere) c.Score /= 1 + d / 900;
                c.Why = c.Kind + ", " + (int)c.Size + "px (wanted " + (int)target + ")" + (stab < 0.5f ? ", shaky anchors" : stab > 0.9f ? ", solid anchors" : "")
                      + (fit > 0.7f ? ", good fit" : "") + (PlaceScore(c.Hub) > 1.1f ? ", good hunting here before" : PlaceScore(c.Hub) < 0.7f ? ", bad memories here" : "");
            }
            cands.Sort((x, y) => y.Score.CompareTo(x.Score));
            // design only the most promising few, and weigh in what each would cost in silk
            var designed = new List<KeyValuePair<Cand, Web>>(); float total = 0;
            for (int i = 0; i < cands.Count && designed.Count < 6; i++)
            {
                var c = cands[i]; if (c.Score <= 0) break;
                // the capture area: what this spider can work and afford, whatever the span of its framework
                // the capture spiral fills most of the frame it has: an orb weaver doesn't hang a small spiral in a big frame
                CaptureR = Math.Min(c.Size * 0.9f, Math.Max(Project * 0.6f, 90 + 120 * (float)Math.Sqrt(Ambition()) * (Time < grandUntil ? (float)Math.Sqrt(grandMul) : 1)));
                var w = Design(c.Poly, c.Vh, c.Vs, c.Surf, c.Eh, c.Es, c.Hub);
                if (w == null || w.Hub == null) continue;
                float cost = WebCost(w);
                if (Silk >= 0 && cost > Silk * 1.15f) { c.Score *= 0.15f; c.Why += ", more silk than it has (" + (int)cost + "/" + (int)Silk + ")"; }
                designed.Add(new KeyValuePair<Cand, Web>(c, w)); total += c.Score;
            }
            foreach (var c in cands) SiteNotes.Add(new SiteNote { Poly = c.Poly, Hub = c.Hub, Score = c.Score, Kind = c.Kind });
            if (Debug && !quietSite) M.Log("SITE: " + cands.Count + " candidates from " + segs.Count + " known surfaces, target " + (int)target + "px, silk " + (int)Silk + "/" + (int)SilkCap);
            if (total <= 0) { SiteWhy = "nothing good enough"; return null; }
            float pick = M.R(0, total);
            foreach (var kv in designed)
            {
                pick -= kv.Key.Score;
                if (pick <= 0)
                {
                    kv.Value.Target = Project; kv.Value.SiteKind = kv.Key.Kind;
                    SiteWhy = kv.Key.Why; LastFit = (float)Math.Exp(-Math.Abs(Math.Log(kv.Key.Size / target)) * 1.1f);
                    foreach (var n in SiteNotes) if (n.Poly == kv.Key.Poly) n.Chosen = true;
                    if (!quietSite) M.Log("SITE chosen: " + SiteWhy + " at " + (int)kv.Key.Hub.X + "," + (int)kv.Key.Hub.Y);
                    return kv.Value;
                }
            }
            return designed[designed.Count - 1].Value;
        }
        public float CaptureR = 210;

        // ---- hub-centred frameworks: from a point in open space, support lines go out to whatever known surface
        // each direction reaches first. Obstacles block lines; the frame is whatever the surroundings allow.
        void Frameworks(Spider sp, List<Seg> knownSegs, float target, List<Cand> cands)
        {
            if (knownSegs.Count == 0) return;
            var all = World.Segs;
            for (int t = 0; t < 60; t++)
            {
                var ks = knownSegs[M.Rng.Next(knownSegs.Count)];
                float out0 = M.Chance(0.4f) ? M.R(25, 90) : target * M.R(0.25f, 1.1f);
                V2 H = ks.At(M.R(ks.A, ks.B)) + ks.N * out0 + new V2(M.R(-1, 1), M.R(-1, 1)) * Math.Min(out0, target * 0.3f);
                if (!World.InMon(H)) continue;
                bool inWin = false; foreach (var w in World.Wins) if (w.R.Contains(H.X, H.Y)) inWin = true;
                if (inWin) continue;
                int K = 16; float off = M.R(0, 6.2832f / K), reach = target * 1.7f + 120;
                var anc = new List<KeyValuePair<float, Node>>(); var info = new List<object[]>();
                for (int k = 0; k < K; k++)
                {
                    float an = off + k * 6.2832f / K; V2 d = V2.FromAngle(an);
                    Seg hit = null; float best = reach;
                    foreach (var s in all)
                    {
                        float tt;
                        if (s.Hz) { if (Math.Abs(d.Y) < 1e-3f) continue; tt = (s.C - H.Y) / d.Y; if (tt <= 0 || tt >= best) continue; float x = H.X + d.X * tt; if (x < s.A || x > s.B) continue; }
                        else { if (Math.Abs(d.X) < 1e-3f) continue; tt = (s.C - H.X) / d.X; if (tt <= 0 || tt >= best) continue; float y = H.Y + d.Y * tt; if (y < s.A || y > s.B) continue; }
                        if (V2.Dot(s.N, d) >= 0) continue;            // it can only anchor to a face that faces the hub
                        best = tt; hit = s;
                    }
                    if (hit == null || best < 35) continue;
                    V2 p = H + d * best;
                    var kp = KnownPart(hit); if (kp == null) continue;
                    float al = hit.Along(p); if (al < kp.A || al > kp.B) continue;   // a surface it hasn't seen there
                    info.Add(new object[] { an, p, hit, best });
                }
                if (info.Count < 3) continue;
                // the hub must be enclosed: no gap between support lines wider than ~150 degrees
                float maxGap = 0;
                for (int i = 0; i < info.Count; i++) { float a0 = (float)info[i][0], a1 = (float)info[(i + 1) % info.Count][0] + (i + 1 == info.Count ? 6.2832f : 0); maxGap = Math.Max(maxGap, a1 - a0); }
                if (maxGap > 2.6f) continue;
                // thin to at most 7 anchors, spread round the hub
                while (info.Count > 7)
                {
                    int worst = 0; float wg = 99;
                    for (int i = 0; i < info.Count; i++) { float a0 = (float)info[(i + info.Count - 1) % info.Count][0], a1 = (float)info[(i + 1) % info.Count][0]; float gsp = (float)Math.IEEERemainder(a1 - a0, 6.2832); if (gsp < 0) gsp += 6.2832f; if (gsp < wg) { wg = gsp; worst = i; } }
                    info.RemoveAt(worst);
                }
                int n = info.Count; var poly = new V2[n]; var vh = new IntPtr[n]; var vs = new int[n]; var surf = new bool[n]; var eh = new IntPtr[n]; var es = new int[n];
                float sum = 0; var hw = new HashSet<long>();
                for (int i = 0; i < n; i++) { var s = (Seg)info[i][2]; poly[i] = (V2)info[i][1]; vh[i] = s.Hwnd; vs[i] = s.Side; sum += (float)info[i][3]; hw.Add(s.Hwnd.ToInt64() * 16 + s.Side); }
                for (int i = 0; i < n; i++)
                {
                    var s0 = (Seg)info[i][2]; var s1 = (Seg)info[(i + 1) % n][2];
                    surf[i] = s0 == s1; eh[i] = surf[i] ? s0.Hwnd : IntPtr.Zero; es[i] = surf[i] ? s0.Side : 0;
                }
                if (!RegionFree(poly)) continue;
                var c = new Cand { Poly = poly, Vh = vh, Vs = vs, Surf = surf, Eh = eh, Es = es, Hub = H };
                c.Kind = hw.Count >= 3 ? "framework across " + hw.Count + " surfaces" : "framework";
                c.Size = sum / n; c.Score = 1.8f + 0.25f * Math.Min(4, hw.Count);
                cands.Add(c);
            }
        }     // how far the capture spiral reaches from the hub in the web being designed

        // ---------------- diagnostics overlay
        void DrawKnow()
        {
            if (!ShowKnow) return;
            uint kc = Canvas.Col(200, 255, 170, 60), nc = Canvas.Col(0, 0, 0, 0);
            foreach (var s in World.Segs)
            {
                var k = KnownPart(s); if (k == null) continue;
                V2 o = s.N * 3;
                Cv.Line(k.At(k.A) + o, k.At(k.B) + o, kc, nc); Cv.Line(k.At(k.A) + o * 1.5f, k.At(k.B) + o * 1.5f, kc, nc);
            }
            float best = 0; foreach (var n in SiteNotes) best = Math.Max(best, n.Score);
            var shown = new List<SiteNote>(SiteNotes); shown.Sort((x, y) => y.Score.CompareTo(x.Score));
            if (shown.Count > 8) shown.RemoveRange(8, shown.Count - 8);
            foreach (var n in SiteNotes) if (n.Chosen && !shown.Contains(n)) shown.Add(n);
            foreach (var n in shown)
            {
                float q = best > 0 ? n.Score / best : 0;
                uint col = n.Chosen ? Canvas.Col(255, 217, 119, 87) : Canvas.Col((int)(70 + 150 * q), (int)(120 - 60 * q), (int)(140 + 90 * q), (int)(140 - 40 * q));
                // a candidate as the spider would see it: a place to hang from, and the lines it could throw from there
                for (int i = 0; i < n.Poly.Length; i++)
                {
                    V2 a = n.Hub, b = n.Poly[i]; int steps = Math.Max(2, (int)(V2.Dist(a, b) / 6));
                    for (int k = 0; k < steps; k += 2) Cv.Line(V2.Lerp(a, b, k / (float)steps), V2.Lerp(a, b, (k + 1) / (float)steps), col, nc);   // dotted
                    Cv.Line(b + new V2(-2, 0), b + new V2(2, 0), col, nc); Cv.Line(b + new V2(0, -2), b + new V2(0, 2), col, nc);
                }
                if (n.Chosen) for (int i = 0; i < n.Poly.Length; i++) Cv.Line(n.Poly[i], n.Poly[(i + 1) % n.Poly.Length], col, nc);
            }
            // learned window stability, at each window's top left
            uint ink = Canvas.Col(230, 255, 210, 160);
            for (int i = 0; i < World.Wins.Count; i++)
            {
                var w = World.Wins[i];
                if (w.Cls == null || w.Cls.EndsWith("TrayWnd")) continue;
                bool hidden = false;                              // (windows are listed front to back)
                for (int j = 0; j < i; j++) if (World.Wins[j].R.Contains(w.R.L + 8, w.R.T + 8)) hidden = true;
                if (hidden) continue;
                Text(w.R.L + 6, w.R.T + 6, "STABLE " + (int)(Stability(w.H) * 100) + "%", 2, ink);
            }
            // what it's thinking of adding to its web: proposed strands growing out of the silk it has
            // bridges and supports bold, braces lighter, sheet fills faint; anchor points it would tie to ticked
            for (int i = GrowProps.Count - 1; i >= 0; i--)
            {
                var p = GrowProps[i];
                V2 a = p.From != null ? p.From.P : p.FromP, b = p.To != null ? p.To.P : p.ToP; int steps = Math.Max(2, (int)(V2.Dist(a, b) / 5));
                int al = (int)(220 - 120 * i / (float)Math.Max(1, GrowProps.Count));
                uint pc = p.Kind == "bridge" ? Canvas.Col(al, 120, 230, 140) : p.Kind == "support" ? Canvas.Col(al, 150, 220, 120)
                    : p.Kind == "brace" ? Canvas.Col(al * 2 / 3, 120, 200, 230) : Canvas.Col(al / 2, 200, 200, 200);
                if (p.Pairs != null)
                {
                    if (i > 6) continue;                                // only the likeliest weaves, or it's a blur
                    uint wc = Canvas.Col(al / 2, 230, 180, 120);
                    foreach (var q in p.Pairs) { V2 qa = q[0].P, qb = q[1].P; int st = Math.Max(2, (int)(V2.Dist(qa, qb) / 5)); for (int k = 0; k < st; k += 2) Cv.Line(V2.Lerp(qa, qb, k / (float)st), V2.Lerp(qa, qb, (k + 1) / (float)st), wc, nc); }
                    continue;
                }
                for (int k = 0; k < steps; k += 2) Cv.Line(V2.Lerp(a, b, k / (float)steps), V2.Lerp(a, b, (k + 1) / (float)steps), pc, nc);
                if (p.Kind == "support" || p.Kind == "bridge") { Cv.Line(b + new V2(-3, 0), b + new V2(3, 0), pc, nc); Cv.Line(b + new V2(0, -3), b + new V2(0, 3), pc, nc); }
                if (p.Kind == "bridge") { Cv.Line(a + new V2(-3, 0), a + new V2(3, 0), pc, nc); Cv.Line(a + new V2(0, -3), a + new V2(0, 3), pc, nc); }
            }
            if (SiteWhy.Length > 0 && Br != null && Br.MyWeb != null && Br.MyWeb.Hub != null)
                Text((int)Br.MyWeb.Hub.P.X + 14, (int)Br.MyWeb.Hub.P.Y - 30, SiteWhy.ToUpperInvariant(), 2, ink);
        }

        // ---------------- saved with the spider
        void SurveySave(Dictionary<string, object> d)
        {
            d["silk"] = Math.Round(Silk); d["aspire"] = Math.Round(Aspire, 3); HomeSave(d); if (Br != null) d["pluckfood"] = Math.Round(Br.PluckFood, 2);
            var ws = new Dictionary<string, object>();
            foreach (var kv in winStats) if (kv.Value.Obs > 0.02f) ws[kv.Key] = new object[] { Math.Round(kv.Value.Obs, 3), Math.Round(kv.Value.Moves, 1), Math.Round(kv.Value.Gone, 1) };
            d["windows"] = ws;
            var ks = new Dictionary<string, object>(); foreach (var kv in kindStats) ks[kv.Key] = new object[] { Math.Round(kv.Value[0], 3), Math.Round(kv.Value[1], 1) };
            d["sitekinds"] = ks;
        }
        void SurveyLoad(Dictionary<string, object> d)
        {
            Silk = (float)J.D(d, "silk", -1); Aspire = (float)J.D(d, "aspire", 1); HomeLoad(d); if (Br != null) Br.PluckFood = (float)J.D(d, "pluckfood", 0);
            object ko; if (d.TryGetValue("sitekinds", out ko) && ko is Dictionary<string, object>)
                foreach (var kv in (Dictionary<string, object>)ko)
                {
                    var arr = kv.Value as object[]; if (arr == null && kv.Value is System.Collections.ArrayList) arr = ((System.Collections.ArrayList)kv.Value).ToArray();
                    if (arr != null && arr.Length >= 2) kindStats[kv.Key] = new float[] { Convert.ToSingle(arr[0]), Convert.ToSingle(arr[1]) };
                }
            object o; if (d.TryGetValue("windows", out o) && o is Dictionary<string, object>)
                foreach (var kv in (Dictionary<string, object>)o)
                {
                    var arr = kv.Value as object[]; if (arr == null && kv.Value is System.Collections.ArrayList) arr = ((System.Collections.ArrayList)kv.Value).ToArray();
                    if (arr == null || arr.Length < 3) continue;
                    winStats[kv.Key] = new WinStat { Obs = Convert.ToSingle(arr[0]), Moves = Convert.ToSingle(arr[1]), Gone = Convert.ToSingle(arr[2]) };
                }
        }
    }

    partial class Brain
    {
        // Weighing up options it has actually found: it stops, strokes its chin with a foreleg, palps working, and
        // turns its body from one candidate to the next (the best ones get the longest looks). Only when it really is
        // choosing: from the site search and from expansion planning, never at random.
        IEnumerator Ponder(List<V2> options, float secs)
        {
            if (options == null || options.Count == 0 || sp.Mode != SMode.Walk) yield break;
            string was = State; State = "ponder";
            Halt(); sp.Pondering = true;
            if (M.Chance(0.5f)) g.Think(M.Chance(0.5f) ? "hmm..." : options.Count > 2 ? "so many choices" : "now, where...", 2.2f);
            float t = 0, next = 0; int k = 0;
            while (t < secs)
            {
                if (sp.Interrupted) break;
                if (t >= next) { sp.HasLook = true; sp.Look = options[k % options.Count]; next = t + M.R(0.7f, 1.6f) / (1 + 0.3f * (k % options.Count == 0 ? 1 : 0)); k++; }
                t += g.Dt; yield return null;
            }
            sp.Pondering = false; sp.HasLook = false;
            State = was;
        }

        // out of silk mid-build: stop, rest and let the glands refill, then carry on where it left off
        IEnumerator SilkPause()
        {
            string was = State;
            State = "out-of-silk";
            M.Log("SILK: out of silk (" + (int)g.Silk + "), resting until it has enough to carry on");
            g.Think(M.Chance(0.5f) ? "out of silk..." : "need a rest", 2);
            // Silk is made from food. Waiting motionless for the glands to refill (slowly, and hardly at all when it's
            // hungry) left it sitting for minutes: instead it rests where it is but goes after anything edible nearby,
            // and eats back any old abandoned silk, while it waits.
            g.SilkResting = true; fidgetNext = M.R(1.5f, 4); float look = M.R(1, 3);
            while (g.Silk < g.SilkCap * 0.3f)
            {
                if (sp.Interrupted) { g.SilkResting = false; sp.Wiggle = false; sp.HasLook = false; sp.HasFocus = false; yield break; }
                look -= g.Dt;
                if (look <= 0)
                {
                    look = M.R(3, 6);
                    IEnumerator go = null;
                    var lp = LandedPrey(g.Energy < 50 ? 600 : 420); if (lp != null) go = StalkFly(lp);
                    if (go == null) { var an = AntTarget(g.Energy < 50 ? 450 : 320); if (an != null) go = HuntAnt(an); }
                    if (go == null)
                    {
                        Web old = null; float od = 450;
                        foreach (var w0 in g.Webs) if (w0.Abandoned && w0.Hub != null && w0 != BuildingWeb && w0.ActiveCount() >= 4) { float d0 = V2.Dist(w0.Hub.P, sp.Pos); if (d0 < od) { od = d0; old = w0; } }
                        if (old != null) go = Recycle(old);
                    }
                    if (go != null)
                    {
                        g.SilkResting = false; sp.Wiggle = false; sp.HasLook = false; sp.HasFocus = false;
                        while (go.MoveNext()) yield return go.Current;
                        if (sp.Interrupted) yield break;
                        g.SilkResting = true; State = "out-of-silk";
                        continue;
                    }
                }
                Fidget();
                yield return null;
            }
            sp.Wiggle = false; sp.HasLook = false; sp.HasFocus = false;
            g.SilkResting = false;
            M.Log("SILK: refilled, back to work");
            State = was;
        }
    }
}
