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
    class SiteNote { public V2[] Poly; public float Score; public string Kind; public bool Chosen; }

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

        void UpdateSurvey(float dt)
        {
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
                    float last; if (!movedAt.TryGetValue(w.H, out last) || Time - last > 4) st.Moves++;   // one drag counts once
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
        public float SilkCap { get { return 9000 + 4000 * Math.Min(Stage, AdultStage); } }
        public bool SilkResting;
        public bool SilkLow { get { return Silk >= 0 && Silk < SilkCap * 0.05f; } }
        static float SilkCost(Spring s) { return V2.Dist(s.A.P, s.B.P) * (s.Kind == 2 ? 1.6f : s.Kind == 3 ? 0.5f : 1f); }

        void UpdateSilk(float dt)
        {
            if (Silk < 0) Silk = SilkCap * 0.8f;
            // the glands refill slowly (about two hours from empty), faster at rest, barely at all when starving
            float regen = SilkCap / 7200f * (SilkResting ? 4 : 1) * (Energy > 30 ? 1 : 0.3f);
            // and a meal goes partly into silk
            if (lastEnergyForSilk >= 0 && Energy > lastEnergyForSilk + 0.5f) Silk += (Energy - lastEnergyForSilk) * SilkCap / 160f;
            lastEnergyForSilk = Energy;
            Silk = Math.Min(SilkCap, Silk + regen * dt);
        }
        public void ChargeSilk(Spring s) { if (Silk >= 0) Silk = Math.Max(0, Silk - SilkCost(s)); }
        public void RefundSilk(Spring s) { if (Silk >= 0) Silk = Math.Min(SilkCap, Silk + 0.7f * SilkCost(s)); }
        public float WebCost(Web w) { float c = 0; foreach (var s in w.Springs) if (!s.Active) c += SilkCost(s); return c; }

        // ---------------- ambition: how big a web it wants now
        public float Ambition()
        {
            float a = 0.55f + 0.7f * Bold + 0.55f * Restless;                    // personality: 0.55 .. 1.8
            float silkF = M.Clamp(Silk / (SilkCap * 0.6f), 0.25f, 1.25f);        // what it has to spend
            float eF = Energy < 25 ? 0.6f : Energy > 90 ? 0.8f : Energy < 70 ? 1.15f : 1f;   // hungry spiders invest in capture area; sated ones build small
            float ageF = 0.45f + 0.11f * Math.Min(Stage, AdultStage);
            float compF = 1; foreach (var r in Rivals.Values) if (V2.Dist(r.Pos, Sp.Pos) < 600) compF *= 0.85f;
            return M.Clamp(a * silkF * eF * ageF * compF * (IsHouse ? 1.4f : IsCellar ? 1.5f : 1), 0.3f, 4f);
        }
        float grandUntil;
        public float TargetSpan()
        {
            float t = 190 * Ambition();
            // now and then a bold, restless spider sets its heart on something huge
            if (Time > grandUntil && Bold > 0.6f && Restless > 0.55f && Silk > SilkCap * 0.8f && M.Chance(0.12f)) { grandUntil = Time + 1800; M.Log("AMBITION: setting out to build something big"); }
            if (Time < grandUntil) t *= 2.4f;
            return t;
        }

        // ---------------- the site search
        public List<SiteNote> SiteNotes = new List<SiteNote>();
        public string SiteWhy = "";
        public bool ShowKnow = File.Exists(Path.Combine(Plat.DataDir, "know.flag"));

        class Cand { public V2[] Poly; public IntPtr[] Vh, Eh; public int[] Vs, Es; public bool[] Surf; public V2 Hub; public string Kind; public float Size, Score; public string Why; }

        public Web FindSite(Spider sp, bool anywhere = false, bool omniscient = false)
        {
            float target = TargetSpan();
            var segs = new List<Seg>();
            foreach (var s in World.Segs) { var k = omniscient ? s : KnownPart(s); if (k != null) segs.Add(k); }
            var cands = new List<Cand>();
            float wf = WebSizeFactor();

            for (int i = 0; i < segs.Count; i++)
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
                    c.Size = (float)Math.Sqrt(Math.Max(1, (a - h0) * (b - v0))); c.Score = corner ? 4 : 2.2f;
                    cands.Add(c);
                }
            }
            // facing parallel surfaces: ceiling over floor, wall facing wall - any windows, any distance it can span
            float maxGap = Math.Max(IsCobweb ? 420 : 240, target * 2.2f);
            for (int i = 0; i < segs.Count; i++)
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
                    c.Size = (float)Math.Sqrt(D * hw * 2); c.Score = 0.4f + (p.Hwnd != IntPtr.Zero && q.Hwnd != IntPtr.Zero ? 0.6f : 0.3f);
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
                c.Score *= (0.3f + fit) * (0.15f + stab) * SiteFactor(c.Hub);
                if (IsHouse) c.Score *= DarkSpot(c.Hub);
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
                CaptureR = 60 + 120 * Ambition() * (Time < grandUntil ? 1.6f : 1);
                var w = Design(c.Poly, c.Vh, c.Vs, c.Surf, c.Eh, c.Es, c.Hub);
                if (w == null || w.Hub == null) continue;
                float cost = WebCost(w);
                if (Silk >= 0 && cost > Silk * 1.15f) { c.Score *= 0.15f; c.Why += ", more silk than it has (" + (int)cost + "/" + (int)Silk + ")"; }
                designed.Add(new KeyValuePair<Cand, Web>(c, w)); total += c.Score;
            }
            foreach (var c in cands) SiteNotes.Add(new SiteNote { Poly = c.Poly, Score = c.Score, Kind = c.Kind });
            if (Debug) M.Log("SITE: " + cands.Count + " candidates from " + segs.Count + " known surfaces, target " + (int)target + "px, silk " + (int)Silk + "/" + (int)SilkCap);
            if (total <= 0) { SiteWhy = "nothing good enough"; return null; }
            float pick = M.R(0, total);
            foreach (var kv in designed)
            {
                pick -= kv.Key.Score;
                if (pick <= 0)
                {
                    SiteWhy = kv.Key.Why;
                    foreach (var n in SiteNotes) if (n.Poly == kv.Key.Poly) n.Chosen = true;
                    M.Log("SITE chosen: " + SiteWhy + " at " + (int)kv.Key.Hub.X + "," + (int)kv.Key.Hub.Y);
                    return kv.Value;
                }
            }
            return designed[designed.Count - 1].Value;
        }
        public float CaptureR = 210;     // how far the capture spiral reaches from the hub in the web being designed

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
            foreach (var n in SiteNotes)
            {
                float q = best > 0 ? n.Score / best : 0;
                uint col = n.Chosen ? Canvas.Col(255, 217, 119, 87) : Canvas.Col((int)(70 + 150 * q), (int)(120 - 60 * q), (int)(140 + 90 * q), (int)(140 - 40 * q));
                for (int i = 0; i < n.Poly.Length; i++) Cv.Line(n.Poly[i], n.Poly[(i + 1) % n.Poly.Length], col, nc);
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
            if (SiteWhy.Length > 0 && Br != null && Br.MyWeb != null && Br.MyWeb.Hub != null)
                Text((int)Br.MyWeb.Hub.P.X + 14, (int)Br.MyWeb.Hub.P.Y - 30, SiteWhy.ToUpperInvariant(), 2, ink);
        }

        // ---------------- saved with the spider
        void SurveySave(Dictionary<string, object> d)
        {
            d["silk"] = Math.Round(Silk);
            var ws = new Dictionary<string, object>();
            foreach (var kv in winStats) if (kv.Value.Obs > 0.02f) ws[kv.Key] = new object[] { Math.Round(kv.Value.Obs, 3), Math.Round(kv.Value.Moves, 1), Math.Round(kv.Value.Gone, 1) };
            d["windows"] = ws;
        }
        void SurveyLoad(Dictionary<string, object> d)
        {
            Silk = (float)J.D(d, "silk", -1);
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
        // out of silk mid-build: stop, rest and let the glands refill, then carry on where it left off
        IEnumerator SilkPause()
        {
            string was = State;
            State = "out-of-silk";
            M.Log("SILK: out of silk (" + (int)g.Silk + "), resting until it has enough to carry on");
            g.Think(M.Chance(0.5f) ? "out of silk..." : "need a rest", 2);
            g.SilkResting = true;
            while (g.Silk < g.SilkCap * 0.3f) { if (sp.Interrupted) { g.SilkResting = false; yield break; } yield return null; }
            g.SilkResting = false;
            M.Log("SILK: refilled, back to work");
            State = was;
        }
    }
}
