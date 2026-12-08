// Phases 2 and 3 of the adaptive web work (ADAPTIVE-WEBS.md): webs that grow by local decisions.
//
// A web is never finished in its owner's head. At any moment it can propose strands from the silk it already has:
//   support - from a node of the web, out to a surface it knows that the line can physically reach (nothing in the
//             way), valued for new ground covered, prey seen passing nearby, how far the web is from what it set out
//             to build, and how much it trusts the anchor;
//   fill    - between two nearby nodes of a sheet, valued for how open that spot still is (densest near the retreat).
// It ponders the best few, lays the one it likes (walking the line out and tying it), and carries on until it runs
// short of silk, gets hungry or nothing is worth the silk. Every strand gets junction knots along it, so later
// threads can tie on anywhere. The shape of the web is just the history of those choices in that place.
//
// The house spider's sheet is grown entirely this way from its retreat; every web keeps growing in later sessions.

using System;
using System.Collections;
using System.Collections.Generic;
using SpiderShared;

namespace DeskSpider
{
    class Prop { public Node From, To; public V2 ToP, FromP; public Seg Seg, FromSeg; public List<Node[]> Pairs; public string Kind; public float Value, Cost, Score; public string Why; }

    partial class Web
    {
        public bool Grows;                       // a sheet grown strand by strand rather than laid out in advance
        public float Target = 200;               // the size of web it set out to build here
        public float NextGrowT;
        public int GrownN, Struct, LineN;                     // strands grown; load-bearing lines laid; line ids handed out
        public HashSet<Node> Tube = new HashSet<Node>();      // the retreat
        public float GrowR; public int Phase, PhaseN; public string SiteKind;           // the sheet's working radius, and where it is in the cycle there
        public Dictionary<Node, int> LineOf = new Dictionary<Node, int>();
        public Dictionary<int, List<Node>> Lines = new Dictionary<int, List<Node>>();   // load-bearing lines, knot by knot
        public List<Node[]> Tris = new List<Node[]>();
        public Dictionary<Node, List<Node>> Adj = new Dictionary<Node, List<Node>>();
        public void Link(Node a, Node b)
        {
            List<Node> la, lb;
            if (!Adj.TryGetValue(a, out la)) { la = new List<Node>(); Adj[a] = la; }
            if (!Adj.TryGetValue(b, out lb)) { lb = new List<Node>(); Adj[b] = lb; }
            if (la.Contains(b)) return;
            foreach (var c in la) if (lb.Contains(c)) Tris.Add(new Node[] { a, b, c });
            la.Add(b); lb.Add(a);
        }
        public float Extent()
        {
            if (Hub == null) return 0; float r = 0;
            foreach (var n in Nodes) if (n.Active) r = Math.Max(r, V2.Dist(n.P, Hub.P));
            return r;
        }
    }

    partial class Game
    {
        public List<Prop> GrowProps = new List<Prop>();
        // debugging the droop: is silk overstretched (the solver isn't keeping up) or slack (rest lengths too long)?
        float sagT;
        public string SagReport(Web w)
        {
            int n = 0, over = 0, slack = 0; double strain = 0; float worst = 0;
            foreach (var s in w.Springs)
            {
                if (!s.Active) continue; n++;
                float L = V2.Dist(s.A.P, s.B.P), e = L / Math.Max(0.01f, s.Rest) - 1;
                strain += e; if (e > 0.1f) over++; if (e < -0.02f) slack++; if (e > worst) worst = e;
            }
            float drop = 0; int hn = 0;
            foreach (var nd in w.Nodes) if (nd.Active && !nd.Pinned && nd.HasHome) { drop += nd.P.Y - nd.Home.Y; hn++; }
            return "SAG: " + n + " springs, mean strain " + (n > 0 ? (strain / n * 100).ToString("0.0") : "-") + "%, " + over + " over 10%, " + slack + " slack, worst " + (worst * 100).ToString("0") + "%, nodes sit " + (hn > 0 ? (drop / hn).ToString("0.0") : "-") + "px below home";
        }
        void UpdateSag(float dt)
        {
            if (!Debug || Br == null || Br.MyWeb == null) return;
            sagT += dt; if (sagT < 20) return; sagT = 0;
            M.Log(SagReport(Br.MyWeb));
        }
        public string GrowWhy = "";

        // the first surface a line from H in direction d would meet within reach (and the face must face back at H)
        public bool RayHit(V2 H, V2 d, float reach, out Seg hit, out float best)
        {
            hit = null; best = reach;
            foreach (var s in World.Segs)
            {
                float tt;
                if (s.Hz) { if (Math.Abs(d.Y) < 1e-3f) continue; tt = (s.C - H.Y) / d.Y; if (tt <= 0 || tt >= best) continue; float x = H.X + d.X * tt; if (x < s.A || x > s.B) continue; }
                else { if (Math.Abs(d.X) < 1e-3f) continue; tt = (s.C - H.X) / d.X; if (tt <= 0 || tt >= best) continue; float y = H.Y + d.Y * tt; if (y < s.A || y > s.B) continue; }
                best = tt; hit = V2.Dot(s.N, d) < 0 ? s : null;   // the back of a surface blocks the line but can't take it
            }
            return hit != null;
        }

        // no window edge crosses the straight line between a and b (ignoring its ends)
        public bool LineFree(V2 a, V2 b)
        {
            V2 d = b - a; float L = d.Len; if (L < 1) return true;
            V2 u = d / L, a2 = a + u * 3, b2 = b - u * 3;
            foreach (var s in World.Segs)
            {
                float t, uu;
                if (M.SegInt(a2, b2, s.At(s.A), s.At(s.B), out t, out uu)) return false;
            }
            return true;
        }

        int PreyNear(V2 a, V2 b, float r)
        {
            int n = 0;
            foreach (var p in preyMap)
            {
                V2 ab = b - a; float t = M.Clamp(V2.Dot(p.P - a, ab) / Math.Max(1, V2.Dot(ab, ab)), 0, 1);
                if (V2.Dist(p.P, a + ab * t) < r) n += p.Miss ? 2 : 1;   // prey slipping past the web counts double
            }
            return n;
        }

        // which knots are actually held: pinned to a surface, or pulled from at least two sides by taut silk
        public Dictionary<Node, int> TautMap(Web w)
        {
            var m = new Dictionary<Node, int>();
            foreach (var s in w.Springs)
            {
                if (!s.Active || V2.Dist(s.A.P, s.B.P) < s.Rest * 0.997f) continue;
                int c; m.TryGetValue(s.A, out c); m[s.A] = c + 1; m.TryGetValue(s.B, out c); m[s.B] = c + 1;
            }
            return m;
        }
        public float SlackFrac(Web w)
        {
            int n = 0, sl = 0;
            foreach (var s in w.Springs) { if (!s.Active || s.Kind == 3) continue; n++; if (V2.Dist(s.A.P, s.B.P) < s.Rest * 0.98f) sl++; }
            return n == 0 ? 0 : sl / (float)n;
        }
        static bool Firm(Node n, Dictionary<Node, int> tm) { int c; return n.Pinned || (!n.Held && tm.TryGetValue(n, out c) && c >= 2); }

        // points on surfaces it knows, within reach of H, whose face looks back towards H
        List<KeyValuePair<V2, Seg>> AnchorCands(V2 H, float reach)
        {
            var l = new List<KeyValuePair<V2, Seg>>();
            foreach (var s in World.Segs)
            {
                var kp = KnownPart(s); if (kp == null) continue;
                for (float a = kp.A + 6; a <= kp.B - 6; a += 22)
                {
                    V2 p = s.At(a); if (V2.Dist(p, H) > reach || V2.Dot(s.N, H - p) <= 0) continue;
                    l.Add(new KeyValuePair<V2, Seg>(s.At(a + M.R(-8, 8)), s));
                }
            }
            return l;
        }

        static float DistToLine(V2 p, V2 a, V2 b) { V2 ab = b - a; float t = M.Clamp(V2.Dot(p - a, ab) / Math.Max(1, V2.Dot(ab, ab)), 0, 1); return V2.Dist(p, a + ab * t); }

        // Everything it could add next, valued. The house spider works foundation first: bridge lines between solid
        // points around the retreat, braces tying the retreat and any slack spots into them, and only then the sheet,
        // knitted between knots that are actually held taut. An orb weaver only ever adds supports to its frame.
        public List<Prop> Propose(Web w, bool sheet)
        {
            var props = new List<Prop>();
            if (w == null || w.Hub == null) return props;
            var act = new List<Node>(); V2 cen = new V2(0, 0);
            foreach (var n in w.Nodes) if (n.Active && !n.Held) { act.Add(n); cen += n.P; }
            if (act.Count == 0) return props;
            cen = cen / act.Count;
            var tm = TautMap(w);
            float extent = w.Extent(), want = Math.Max(120, w.Target);
            // it reaches out a step at a time: a little beyond what it has, never straight to the far side of the desk
            float step = sheet && w.GrowR > 0 ? w.GrowR : Math.Min(want, extent * 1.3f + 110);
            float reach = Math.Min(Math.Max(120, step * 0.8f), Math.Max(80, Silk * 0.25f));
            Func<V2, float> nearest = p => { float bd = float.MaxValue; foreach (var n in act) { float d = V2.Dist(n.P, p); if (d < bd) bd = d; } return bd; };
            // still short of what it set out to build? past it, the urge fades but never quite goes: a web that feeds
            // it well keeps growing for as long as it lives there
            float grow = extent < want ? 1.4f : Math.Max(0.25f, 0.9f * want / Math.Max(1, extent)) * (0.7f + 0.6f * Math.Min(1, w.Catches / 6f));
            int need = sheet ? 2 + (int)(want / 220) : 0;                             // load-bearing lines it wants before any sheet
            bool founded = w.Struct >= need;

            // bridges (sheet builders): a line strung between two surfaces, passing within reach of the retreat
            if (sheet)
            {
                // anchors around the retreat and around wherever the web has got to: it spreads from its edges
                float ar = Math.Min(Math.Max(140, step * 0.9f), Math.Max(100, Silk * 0.2f));
                var cands = AnchorCands(w.Hub.P, ar);
                for (int f = 0; f < 3; f++) { Node o = act[M.Rng.Next(act.Count)]; Node o2 = act[M.Rng.Next(act.Count)]; if (V2.Dist(o2.P, cen) > V2.Dist(o.P, cen)) o = o2; cands.AddRange(AnchorCands(o.P, ar * 0.8f)); }
                for (int i = 0; i < 70 && cands.Count > 1; i++)
                {
                    var ka = cands[M.Rng.Next(cands.Count)]; var kb = cands[M.Rng.Next(cands.Count)];
                    if (ka.Value == kb.Value) continue;
                    V2 a = ka.Key, b = kb.Key; float L = V2.Dist(a, b);
                    if (L < 50 || L > Math.Max(120, Math.Min(step * 1.6f, Silk * 0.2f))) continue;
                    if (V2.Dot(ka.Value.N, b - a) < 0.25f * L || V2.Dot(kb.Value.N, a - b) < 0.25f * L) continue;   // not grazing a surface
                    if (!LineFree(a, b)) continue;
                    // it has to pass near enough the silk it already has to be tied in
                    float dh = float.MaxValue; for (int q = 0; q < act.Count; q += 1 + act.Count / 120) dh = Math.Min(dh, DistToLine(act[q].P, a, b));
                    if (dh > (founded ? 55 : Math.Max(70, want * 0.5f))) continue;
                    int k = Math.Max(3, (int)(L / 20)), crowd = 0;
                    for (int q = 1; q < k; q++) if (nearest(V2.Lerp(a, b, q / (float)k)) < 14) crowd++;
                    float fresh = 1 - crowd / (float)(k - 1); if (fresh < 0.5f) continue;
                    float fit = 1 - Math.Min(1, Math.Abs(L - want) / want);
                    int prey = PreyNear(a, b, 50);
                    var pr = new Prop { FromP = a, FromSeg = ka.Value, ToP = b, Seg = kb.Value, Kind = "bridge" };
                    pr.Value = (0.4f + 0.7f * fresh + 0.5f * fit + 0.4f * (1 - Math.Min(1, dh / 70))) * (founded ? grow * 0.6f : 2.2f)
                        + 0.1f * Math.Min(6, prey) + 0.25f * (Stability(ka.Value.Hwnd) + Stability(kb.Value.Hwnd));
                    pr.Cost = L;
                    pr.Why = founded ? "a new bridge line, " + (int)L + "px" : "a bridge line for the foundation, " + (int)L + "px";
                    props.Add(pr);
                }
            }

            // supports: from a knot of the web out to a surface (for a slack knot: something to hang it from)
            // an orb weaver only ever moors its frame: extra anchor lines from the frame threads, running on outward
            // from the hub the way the frame already pulls (never from the capture spiral or the radials)
            var src = new List<Node>();
            if (sheet) { foreach (var n in act) if (!n.Pinned || n == w.Hub) src.Add(n); }
            else if (w.Frame != null) { var seen = new HashSet<Node>(); foreach (var fl in w.Frame) if (fl != null) foreach (var fs in fl) foreach (var n in new Node[] { fs.A, fs.B }) if (n.Active && !n.Pinned && seen.Add(n)) src.Add(n); }
            if (src.Count == 0) { if (!sheet) goto doneSupports; src.Add(w.Hub); }
            for (int i = 0; i < 16; i++)
            {
                Node n = src[M.Rng.Next(src.Count)]; Node n2 = src[M.Rng.Next(src.Count)];
                if (V2.Dist(n2.P, cen) > V2.Dist(n.P, cen) || !Firm(n2, tm)) n = n2;   // the outer and the slack are likeliest
                bool slack = !Firm(n, tm);
                V2 outw = n.P - cen; outw = outw.Len > 4 ? outw.Norm() : V2.FromAngle(M.R(0, 6.28f));
                if (slack) outw = (outw + new V2(0, -1.2f)).Norm();                     // a slack knot wants holding up
                if (!sheet) { V2 fromHub = n.P - w.Hub.P; if (fromHub.Len > 4) outw = fromHub.Norm(); }
                float spread = sheet ? 1.2f : 0.6f;
                for (int j = 0; j < 4; j++)
                {
                    V2 d = outw.Rot(M.R(-spread, spread)); Seg s; float t;
                    if (!RayHit(n.P, d, reach, out s, out t) || t < 25) continue;
                    V2 p = n.P + d * t;
                    var kp = KnownPart(s); if (kp == null) continue;
                    float al = s.Along(p); if (al < kp.A || al > kp.B) continue;    // a surface it hasn't seen there
                    float nov = Math.Min(1, nearest(p) / 110f), novM = Math.Min(1, nearest((p + n.P) * 0.5f) / 70f);
                    if (nov < 0.15f && !slack) continue;
                    int prey = PreyNear(n.P, p, 60);
                    var pr = new Prop { From = n, ToP = p, Seg = s, Kind = "support" };
                    pr.Value = (0.25f + 0.9f * nov + 0.5f * novM) * grow * (sheet && !founded ? 1.2f : 1) + 0.12f * Math.Min(6, prey) + 0.35f * Stability(s.Hwnd) + (slack ? 1.1f : 0);
                    pr.Cost = t;
                    pr.Why = !sheet ? "mooring the frame to " + (s.Hwnd == IntPtr.Zero ? "the screen edge" : "a window") + ", " + (int)t + "px" : slack ? "holding up a slack part of the web" : "support line " + (int)t + "px" + (prey > 1 ? ", flies pass here" : "") + (nov > 0.8f ? ", new ground" : "");
                    props.Add(pr);
                }
            }
            doneSupports:
            if (sheet)
            {
                // braces: web knot to firm web knot on another line, spreading the load (and tying the retreat in)
                bool tubeTied = false; foreach (var n in w.Tube) { List<Node> nb; if (w.Adj.TryGetValue(n, out nb)) foreach (var c in nb) if (!w.Tube.Contains(c) && !c.Pinned && c != w.Hub) tubeTied = true; }
                for (int i = 0; i < 40; i++)
                {
                    Node a = act[M.Rng.Next(act.Count)]; if (a.Pinned) continue;
                    Node b = act[M.Rng.Next(act.Count)]; if (b == a || b.Pinned || !Firm(b, tm)) continue;
                    float L = V2.Dist(a.P, b.P); if (L < 30 || L > 150) continue;
                    int la, lb; w.LineOf.TryGetValue(a, out la); w.LineOf.TryGetValue(b, out lb);
                    if (la == lb && la != 0) continue;
                    List<Node> nb; if (w.Adj.TryGetValue(a, out nb) && nb.Contains(b)) continue;
                    if (!LineFree(a.P, b.P)) continue;
                    bool slack = !Firm(a, tm), tube = w.Tube.Contains(a) && !w.Tube.Contains(b);
                    float open = Math.Min(1, nearest((a.P + b.P) * 0.5f) / 25f);
                    var pr = new Prop { From = a, To = b, ToP = b.P, Kind = "brace" };
                    pr.Value = 0.3f + 0.5f * open + (slack ? 1.2f : 0) + (tube && !tubeTied ? 2.4f : 0) + (founded ? 0.2f : 0);
                    pr.Cost = L * 1.1f;
                    pr.Why = tube && !tubeTied ? "tying the retreat into the frame" : slack ? "bracing a slack spot" : "a brace across the frame";
                    props.Add(pr);
                }
                // weaves: zig-zagging threads between two load-bearing lines that meet or nearly meet, knot i on one to
                // knot n-i on the other - straight threads whose crossings trace a curve, like string art
                var ids = new List<int>(w.Lines.Keys);
                for (int i = 0; i < 24 && ids.Count > 1; i++)
                {
                    var A = new List<Node>(w.Lines[ids[M.Rng.Next(ids.Count)]]); var B = new List<Node>(w.Lines[ids[M.Rng.Next(ids.Count)]]);
                    if (A == B || A.Count < 4 || B.Count < 4 || A[0] == B[0] && A[A.Count - 1] == B[B.Count - 1]) continue;
                    // orient both from the ends where they come closest
                    float best = float.MaxValue; int oa = 0, ob = 0;
                    for (int x = 0; x < 2; x++) for (int y = 0; y < 2; y++) { float d = V2.Dist(A[x == 0 ? 0 : A.Count - 1].P, B[y == 0 ? 0 : B.Count - 1].P); if (d < best) { best = d; oa = x; ob = y; } }
                    if (best > 70) continue;
                    if (oa == 1) A.Reverse(); if (ob == 1) B.Reverse();
                    V2 da = (A[A.Count - 1].P - A[0].P).Norm(), db = (B[B.Count - 1].P - B[0].P).Norm();
                    float cos = V2.Dot(da, db); if (cos > 0.85f || cos < -0.3f) continue;               // they need an angle between them
                    int k = Math.Min(A.Count, B.Count) - 1; if (k > 12) k = 12;
                    int s0 = M.Rng.Next(1, Math.Max(2, k / 3));                                      // starting a little way out
                    var pairs = new List<Node[]>(); float len = 0, cover = 0;
                    for (int q = s0; q <= k - s0; q++)
                    {
                        Node a = A[Math.Min(A.Count - 1, q)], b = B[Math.Min(B.Count - 1, k - q + s0 - 1 + 1)];
                        if (a == b || !Firm(a, tm) || !Firm(b, tm)) continue;
                        List<Node> nb; if (w.Adj.TryGetValue(a, out nb) && nb.Contains(b)) continue;
                        if (!LineFree(a.P, b.P)) continue;
                        float L = V2.Dist(a.P, b.P); if (L < 15 || L > 260) continue;
                        pairs.Add(new Node[] { a, b }); len += L; cover += Math.Min(1, nearest((a.P + b.P) * 0.5f) / 16f);
                    }
                    if (pairs.Count < 3) continue;
                    cover /= pairs.Count; if (cover < 0.35f) continue;
                    V2 mid = (pairs[pairs.Count / 2][0].P + pairs[pairs.Count / 2][1].P) * 0.5f;
                    float dens = (float)Math.Exp(-V2.Dist(mid, w.Hub.P) / (150 + 0.6f * want));
                    var pr = new Prop { From = pairs[0][0], To = pairs[0][1], ToP = mid, Kind = "weave", Pairs = pairs };
                    pr.Value = (0.5f + 1.6f * cover * (0.4f + dens) + 0.1f * Math.Min(8, PreyNear(pairs[0][0].P, pairs[pairs.Count - 1][1].P, 60))) * (founded ? 1 : 0.15f) * (0.8f + 0.08f * pairs.Count);
                    pr.Cost = len * 0.45f;                                                           // many strands, but one trip
                    pr.Why = "weaving " + pairs.Count + " threads across between two lines";
                    props.Add(pr);
                }
                // fills: knitting the sheet between neighbouring knots - only between knots that are held taut
                for (int i = 0; i < 60; i++)
                {
                    Node a = act[M.Rng.Next(act.Count)]; if (a.Pinned || !Firm(a, tm)) continue;
                    List<Node> nb; w.Adj.TryGetValue(a, out nb);
                    Node b = null; float bd = float.MaxValue;
                    foreach (var c in act)
                    {
                        if (c == a || (nb != null && nb.Contains(c)) || !Firm(c, tm)) continue;
                        float d = V2.Dist(a.P, c.P); if (d < 12 || d > 45) continue;
                        float score = d + M.R(0, 18); if (score < bd) { bd = score; b = c; }
                    }
                    if (b == null || !LineFree(a.P, b.P)) continue;
                    V2 mid = (a.P + b.P) * 0.5f; float open = 99;
                    foreach (var c in act) if (c != a && c != b) open = Math.Min(open, V2.Dist(c.P, mid));
                    float openF = Math.Min(1, open / 18f);
                    if (openF < 0.25f) continue;
                    float dens = (float)Math.Exp(-V2.Dist(mid, w.Hub.P) / (120 + 0.5f * want));
                    var pr = new Prop { From = a, To = b, ToP = b.P, Kind = "fill" };
                    pr.Value = (0.1f + 0.9f * openF * (0.35f + dens)) * (founded ? 1 : 0.12f);
                    pr.Cost = V2.Dist(a.P, b.P) * 1.3f;
                    pr.Why = "knitting the sheet";
                    props.Add(pr);
                }
            }
            foreach (var p in props)
                p.Score = p.Value / (1 + p.Cost / 300f) * (p.Kind == "fill" ? 0.7f + 0.6f * Tidy : 0.7f + 0.6f * Restless);
            props.Sort((x, y) => y.Score.CompareTo(x.Score));
            return props;
        }
    }

    partial class Brain
    {
        static readonly string[] PhaseName = { "laying the frame", "tying the retreat into the frame", "weaving across the frame", "knitting the sheet" };
        static bool InPhase(Prop p, int ph)
        {
            return ph == 0 ? p.Kind == "bridge" || p.Kind == "support" : ph == 1 ? p.Kind == "brace" : ph == 2 ? p.Kind == "weave" : p.Kind == "fill";
        }
        static float Far(Prop p, V2 hub)
        {
            V2 a = p.From != null ? p.From.P : p.FromP, b = p.To != null ? p.To.P : p.ToP;
            return Math.Max(V2.Dist(a, hub), V2.Dist(b, hub));
        }

        // A stretch of building. An orb weaver just adds the best supports it can see. The house spider works in a
        // fixed order, ring by ring out from its retreat: within its present reach it lays the frame (bridges and
        // supports), ties the retreat and any slack spots into it, weaves across between the frame lines, knits the
        // gaps - and only then reaches further out and starts the cycle again. Within each stage it takes the nearest
        // job worth doing, so it works its way across the web rather than darting about.
        IEnumerator GrowSession(Web w, int maxStrands, string why)
        {
            if (w == null || w.Hub == null) yield break;
            string was = State; State = "grow";
            if (w.OnLay == null) w.OnLay = g.ChargeSilk;
            bool sheet = w.Grows;
            if (sheet && w.GrowR <= 0) w.GrowR = Math.Max(110, w.Extent() + 70);
            M.Log("GROW: " + why + " (web " + (int)w.Extent() + "px of " + (int)w.Target + (sheet ? ", working out to " + (int)w.GrowR + "px, " + PhaseName[w.Phase] : "") + ", silk " + (int)g.Silk + ")");
            int laid = 0, fails = 0, idle = 0;
            while (laid < maxStrands && fails < 6)
            {
                if (sp.Interrupted) break;
                if (g.Silk < g.SilkCap * 0.2f) { M.Log("GROW: keeping the rest of its silk in reserve"); break; }
                if (g.Hunger > 0.8f) break;
                var all = g.Propose(w, sheet);
                var props = all;
                if (sheet)
                {
                    // what belongs to this stage, within this ring
                    props = new List<Prop>();
                    float lim = w.GrowR * (w.Phase == 0 ? 1.35f : 1.1f);
                    foreach (var p0 in all) if (InPhase(p0, w.Phase) && Far(p0, w.Hub.P) <= lim) props.Add(p0);
                    int quota = w.Phase == 0 ? 2 + (int)(w.GrowR / 140) : w.Phase == 1 ? 2 + w.Struct / 3 : w.Phase == 2 ? 2 + w.Struct / 2 : 6 + (int)(w.GrowR / 25);
                    float floor = w.Phase == 1 ? 0.6f : 0.3f;
                    if (props.Count == 0 || props[0].Score < floor || w.PhaseN >= quota)
                    {
                        w.PhaseN = 0;
                        if (w.Phase < 3) { w.Phase++; M.Log("GROW: " + PhaseName[w.Phase]); }
                        else
                        {
                            float want = Math.Max(150, w.Target), nr = w.GrowR * M.R(1.3f, 1.6f);
                            if (w.GrowR >= want * 1.6f && M.Chance(0.6f)) { M.Log("GROW: as far as it means to go for now"); break; }
                            w.GrowR = Math.Min(Math.Min(nr, Math.Max(want * 1.6f, w.GrowR + 60)), Math.Max(110, w.Extent() + 200)); w.Phase = 0;   // never far past what's actually there
                            M.Log("GROW: reaching further out, to " + (int)w.GrowR + "px; " + PhaseName[0]);
                        }
                        if (++idle > 8) { M.Log("GROW: nothing more worth the silk here"); break; }
                        continue;
                    }
                    idle = 0;
                    // nearest first (with what it's worth): it works across the web, not back and forth over it
                    foreach (var p0 in props) { V2 a = p0.From != null ? p0.From.P : p0.FromP; p0.Score /= 1 + V2.Dist(a, sp.Pos) / 220f; }
                    props.Sort((x, y) => y.Score.CompareTo(x.Score));
                }
                g.GrowProps = all.Count > 40 ? all.GetRange(0, 40) : all;
                if (props.Count == 0 || props[0].Score < 0.3f) { M.Log("GROW: nothing more worth the silk here"); break; }
                // weigh up the options at the start of each stage
                if (laid == 0 || (sheet && w.PhaseN == 0))
                {
                    var opts = new List<V2>(); for (int i = 0; i < Math.Min(3, props.Count); i++) opts.Add(props[i].ToP);
                    yield return Ponder(opts, 0.8f + 0.3f * opts.Count);
                    if (sp.Interrupted) break;
                }
                // mostly the best; now and then the next one (two spiders in one place won't build the same web)
                int pick = 0; if (props.Count > 1 && M.Chance(0.15f)) pick = 1;
                var p = props[pick];
                g.GrowWhy = p.Why;
                bool ok = false;
                IEnumerator lay = LayProp(w, p, r => ok = r);
                while (lay.MoveNext()) yield return lay.Current;
                if (sp.Interrupted) break;
                if (ok) { laid++; w.GrownN++; w.PhaseN++; } else fails++;
                if (ok && laid % 10 == 0) { yield return Inspect(w, 3); if (sp.Interrupted) break; }
            }
            if (!sp.Interrupted && laid > 0) yield return Inspect(w, 4);
            if (sheet && !sp.Interrupted && w.GrownN > 60 && M.Chance(0.5f)) yield return Prune(w, 6);
            if (sheet && !sp.Interrupted && laid > 0 && w.Retreat2 == null && w.Extent() > 300 && g.Silk > g.SilkCap * 0.35f) yield return SecondRetreat(w);
            if (w.Grows) Settle(w);
            M.Log("GROW: laid " + laid + " strand" + (laid == 1 ? "" : "s") + "; web now " + (int)w.Extent() + "px");
            w.NextGrowT = g.Time + M.R(40, 140) * (1.6f - g.Restless);
            State = was;
        }

        // Pruning: sheet threads that have been up a long time and never held anything, in a part of the sheet where
        // nothing's been caught either, are taken up and eaten - the silk goes back into the glands for somewhere
        // that pays. Only where taking one out leaves both its knots still held by others.
        IEnumerator Prune(Web w, int max)
        {
            var hot = new List<V2>();
            foreach (var s in w.Springs) if (s.Active && s.Hits > 0) hot.Add((s.A.P + s.B.P) * 0.5f);
            var cands = new List<Spring>();
            foreach (var s in w.Springs)
            {
                if (!s.Active || s.Kind != 2 || s.Hits > 0 || Game.Now - s.Born < 1800) continue;
                if (s.A.Deg < 3 || s.B.Deg < 3 || w.Tube.Contains(s.A) || w.Tube.Contains(s.B) || s.A == w.Retreat2 || s.B == w.Retreat2) continue;
                V2 m = (s.A.P + s.B.P) * 0.5f; bool near = false;
                foreach (var h in hot) if (V2.Dist(h, m) < 70) { near = true; break; }
                if (!near) cands.Add(s);
            }
            if (cands.Count < 3) yield break;
            cands.Sort((x, y) => x.Born.CompareTo(y.Born));                   // the oldest first
            State = "prune"; int n = 0;
            M.Log("PRUNE: " + cands.Count + " threads have never caught anything; taking some up");
            foreach (var s in cands)
            {
                if (n >= max || sp.Interrupted) break;
                if (!s.Active || s.A.Deg < 3 || s.B.Deg < 3) continue;
                yield return GoNode(s.A, 70);
                if (sp.Interrupted || !goOk) break;
                sp.Wiggle = true; yield return Wait(0.3f); sp.Wiggle = false;
                g.EatSilk(s); n++;
            }
            if (n > 0) M.Log("PRUNE: ate " + n + " idle threads (silk " + (int)g.Silk + ")");
        }

        // A second retreat: on a big sheet, a small tube of silk at a well-tied anchor out on the far side, where it can
        // wait closer to prey that lands far from the first retreat.
        IEnumerator SecondRetreat(Web w)
        {
            float ext = w.Extent(); Node best = null; float bs = 0;
            foreach (var n in w.Nodes)
            {
                if (!n.Pinned || !n.Active || n.Deg < 1) continue;
                float d = V2.Dist(n.P, w.Hub.P); if (d < ext * 0.55f) continue;
                int around = 0; foreach (var m in w.Nodes) if (m.Active && !m.Pinned && V2.Dist(m.P, n.P) < 70) around++;
                float sc = around * (0.5f + d / ext);
                if (sc > bs) { bs = sc; best = n; }
            }
            if (best == null || bs < 6) yield break;
            // the tube points from the anchor into the sheet
            V2 into = new V2(0, 0); int k = 0;
            foreach (var m in w.Nodes) if (m.Active && !m.Pinned && V2.Dist(m.P, best.P) < 70) { into += m.P - best.P; k++; }
            if (k == 0) yield break;
            into = into.Norm(); V2 side = new V2(-into.Y, into.X);
            State = "retreat2";
            M.Log("RETREAT: spinning a second retreat out on the far side of the sheet");
            yield return GoNode(best, 75);
            if (sp.Interrupted || !goOk) yield break;
            var ring = new List<Node>();
            for (int r = 0; r < 2; r++)
            {
                float dd = 10 + 12 * r, hw = 5 + 3 * r;
                ring.Add(w.AddNode(best.P + into * dd + side * hw)); ring.Add(w.AddNode(best.P + into * dd - side * hw));
            }
            var c = w.AddNode(best.P + into * 16);
            var tie = new List<Spring>();
            tie.Add(w.AddSpring(best, ring[0], 1)); tie.Add(w.AddSpring(best, ring[1], 1));
            tie.Add(w.AddSpring(ring[0], ring[1], 2)); tie.Add(w.AddSpring(ring[2], ring[3], 2));
            tie.Add(w.AddSpring(ring[0], ring[2], 1)); tie.Add(w.AddSpring(ring[1], ring[3], 1));
            tie.Add(w.AddSpring(ring[0], ring[3], 2)); tie.Add(w.AddSpring(ring[1], ring[2], 2));
            for (int q = 0; q < 4; q++) tie.Add(w.AddSpring(c, ring[q], 2));
            // and the mouth tied into the sheet round it, to the nearest knots that are themselves held
            foreach (var r in new[] { ring[2], ring[3] })
            {
                var near = new List<Node>();
                foreach (var m in w.Nodes) if (m.Active && m.Deg >= 2 && !ring.Contains(m) && m != c && m != best && V2.Dist(m.P, r.P) < 60) near.Add(m);
                near.Sort((x, y) => V2.Dist(x.P, r.P).CompareTo(V2.Dist(y.P, r.P)));
                for (int q = 0; q < Math.Min(2, near.Count); q++) tie.Add(w.AddSpring(r, near[q], 1));
            }
            foreach (var s in tie)
            {
                if (sp.Interrupted) break;
                w.Activate(s, 0.96f); w.Link(s.A, s.B); if (w.Grows) w.SheetS.Add(s);
                if (!s.A.Pinned) { s.A.Home = s.A.P; s.A.HasHome = true; w.SheetSet.Add(s.A); }
                if (!s.B.Pinned) { s.B.Home = s.B.P; s.B.HasHome = true; w.SheetSet.Add(s.B); }
                sp.Wiggle = true; yield return Wait(0.25f); sp.Wiggle = false;
            }
            if (c.Active && c.Deg >= 2) { w.Retreat2 = c; M.Log("RETREAT: second retreat done"); }
        }

        // lay one proposed strand, physically: walk to where it starts, pay the line out on the way to where it ends,
        // pull it taut and tie it, then take up whatever slack that left in the silk around it
        IEnumerator LayProp(Web w, Prop p, Action<bool> done)
        {
            done(false);
            if ((p.Kind == "bridge" && g.Covered(p.FromP, p.FromSeg.Hwnd)) || (p.To == null && g.Covered(p.ToP, p.Seg.Hwnd))) yield break;   // a window's there now
            if (p.Kind == "weave") { IEnumerator wv = LayWeave(w, p, done); while (wv.MoveNext()) yield return wv.Current; yield break; }
            Node from = p.From, to = p.To;
            if (p.Kind == "bridge")
            {
                from = w.AddNode(p.FromP); from.Pinned = true; from.Hwnd = p.FromSeg.Hwnd; from.Side = p.FromSeg.Side;
            }
            else
            {
                if (!from.Active && !from.Pinned) yield break;
                if (to != null && !to.Active && !to.Pinned) yield break;
            }
            yield return GoNode(from, 85);
            if (sp.Interrupted || !goOk) { if (p.Kind == "bridge") w.Nodes.Remove(from); yield break; }
            if (to == null)
            {
                if (g.Covered(p.ToP, p.Seg.Hwnd)) yield break;
                to = w.AddNode(p.ToP); to.Pinned = true; to.Hwnd = p.Seg.Hwnd; to.Side = p.Seg.Side;
                sp.LayFrom = from;
                yield return GoNode(to, 80);                     // carrying the line round to the anchor
                sp.LayFrom = null;
                if (sp.Interrupted || !goOk) yield break;
            }
            else
            {
                sp.LayFrom = from;
                yield return Straight(Two(Waypoint.OnNode(from), Waypoint.OnNode(to)), 75);
                sp.LayFrom = null;
                if (sp.Interrupted) yield break;
            }
            // reel it in and tie it, with knots along the way that later threads can use
            sp.Wiggle = true; yield return Wait(0.2f + (p.Kind == "fill" ? 0 : 0.25f)); sp.Wiggle = false;
            bool load = p.Kind != "fill";
            // structural lines are pulled hard, the sheet just snug - but every thread is laid under some tension
            TieLine(w, from, to, load, p.Kind == "bridge" ? 0.94f : load ? 0.95f : 0.97f);
            if (load) w.Struct++;
            TakeUpSlack(w, from.P, 34); TakeUpSlack(w, to.P, 34);
            done(true);
        }

        // a thread from one knot to another, with knots along it that later threads can use
        void TieLine(Web w, Node from, Node to, bool load, float tension)
        {
            float L = V2.Dist(from.P, to.P); int n = Math.Max(1, (int)(L / (load ? 24 : 20)));
            var chain = new List<Spring>(); Node prev = from; int line = ++w.LineN; var knots = new List<Node> { from };
            for (int k = 1; k <= n; k++)
            {
                Node nd = k == n ? to : w.AddNode(V2.Lerp(from.P, to.P, k / (float)n));
                if (k < n) { nd.U = k / (float)n; w.LineOf[nd] = line; }
                var s = w.AddSpring(prev, nd, load ? 1 : 2);
                if (w.Grows) w.SheetS.Add(s);
                chain.Add(s); prev = nd; knots.Add(nd);
            }
            ActivateChain(w, chain, from, to, tension);
            if (load) w.Lines[line] = knots;
            foreach (var s in chain) { w.Link(s.A, s.B); if (!s.A.Pinned) { s.A.Home = s.A.P; s.A.HasHome = true; } if (!s.B.Pinned) { s.B.Home = s.B.P; s.B.HasHome = true; } }
            if (w.Grows) foreach (var s in chain) { if (!s.A.Pinned) w.SheetSet.Add(s.A); if (!s.B.Pinned) w.SheetSet.Add(s.B); }
        }

        // the weave: across to the other line, a step along it, back across, a step along the first... each thread
        // pulled snug as it goes
        IEnumerator LayWeave(Web w, Prop p, Action<bool> done)
        {
            int laid = 0; Node at = null;
            foreach (var pr in p.Pairs)
            {
                if (sp.Interrupted) break;
                Node a = pr[0], b = pr[1];
                if (!a.Active && !a.Pinned || !b.Active && !b.Pinned) continue;
                if (at == b) { var t = a; a = b; b = t; }                         // lay it from whichever end it's at
                else if (at != a && at != null && V2.Dist(at.P, b.P) < V2.Dist(at.P, a.P)) { var t = a; a = b; b = t; }
                yield return GoNode(a, 85);
                if (sp.Interrupted || !goOk) break;
                sp.LayFrom = a;
                yield return Straight(Two(Waypoint.OnNode(a), Waypoint.OnNode(b)), 80);
                sp.LayFrom = null;
                if (sp.Interrupted) break;
                TieLine(w, a, b, false, 0.97f);
                TakeUpSlack(w, b.P, 26);
                laid++; at = b;
                yield return Wait(0.1f);
            }
            if (laid > 0) w.GrownN += laid - 1;
            done(laid > 0);
        }

        // reeling in: a thread near here that hangs genuinely loose is shortened until it just pulls again. Not where
        // the knots at its ends are already strained: there it's slack only because its neighbours pull harder, and
        // shortening it would just ratchet the whole web tighter until something snaps.
        int TakeUpSlack(Web w, V2 at, float r)
        {
            var strain = new Dictionary<Node, float>();
            foreach (var s in w.Springs)
            {
                if (!s.Active) continue;
                float e = V2.Dist(s.A.P, s.B.P) / Math.Max(0.5f, s.Rest) - 1, o;
                if (!strain.TryGetValue(s.A, out o) || e > o) strain[s.A] = e;
                if (!strain.TryGetValue(s.B, out o) || e > o) strain[s.B] = e;
            }
            int n = 0;
            foreach (var s in w.Springs)
            {
                if (!s.Active || s.Kind == 3) continue;
                if (V2.Dist(s.A.P, at) > r && V2.Dist(s.B.P, at) > r) continue;
                float L = V2.Dist(s.A.P, s.B.P), ea, eb;
                if (L > s.Rest * 0.97f) continue;
                strain.TryGetValue(s.A, out ea); strain.TryGetValue(s.B, out eb);
                if (Math.Max(ea, eb) > 0.08f) continue;
                s.Rest = Math.Max(0.5f, L * 0.99f); n++;
            }
            return n;
        }

        // going over the web: find where the silk hangs slack, go there, pluck it, take it up
        IEnumerator Inspect(Web w, int stops)
        {
            int total = 0;
            for (int k = 0; k < stops; k++)
            {
                Spring worst = null; float ws = 0;
                foreach (var s in w.Springs)
                {
                    if (!s.Active || s.Kind == 3) continue;
                    float L = V2.Dist(s.A.P, s.B.P), e = 1 - L / Math.Max(0.5f, s.Rest);
                    if (e > 0.03f) { float v = e * s.Rest * M.R(0.7f, 1.3f); if (v > ws) { ws = v; worst = s; } }
                }
                if (worst == null) break;
                Node at = worst.A.Pinned ? worst.B : worst.A;
                yield return GoNode(at, 80);
                if (sp.Interrupted) yield break;
                sp.HasFocus = true; sp.Focus = (worst.A.P + worst.B.P) * 0.5f;
                sp.Wiggle = true; yield return Wait(0.5f); sp.Wiggle = false;          // plucking it, feeling how it gives
                total += TakeUpSlack(w, sp.Pos, 45);
                yield return Wait(0.3f);
                sp.HasFocus = false;
            }
            if (total > 0) M.Log("TENSION: took up the slack in " + total + " threads");
        }

        float tensionT;
        bool WantsToTighten(Web w)
        {
            if (w == null || !w.Complete || w.Abandoned || g.Time < tensionT || Prio != 0 || g.Fear > 0.3f) return false;
            tensionT = g.Time + M.R(40, 90);
            return g.SlackFrac(w) > 0.2f;
        }

        // is it time to work on the web again?
        bool WantsToGrow(Web w)
        {
            if (w != null && !w.Grows && w.GrownN >= 2 + (int)(3 * g.Restless)) return false;     // an orb: a few moorings, no more
            return w != null && w.Complete && !w.Abandoned && g.Time > w.NextGrowT && g.Silk > g.SilkCap * 0.3f
                && g.Hunger < 0.75f && g.Fear < 0.3f && Prio == 0;
        }
    }
}
