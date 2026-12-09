// Advanced orb design and repair. The original design (MakeWeb / Repair) is kept as "legacy webs".
//
// Design, following real araneid orbs:
//  - the hub sits above the centre, so the lower half is larger (spiders run down faster than up);
//  - radials are spaced by length: denser where they are long, so the gaps at the rim stay even;
//  - a tight non-sticky hub mesh, then an open free zone, then the sticky capture spiral;
//  - a widely spaced temporary (auxiliary) spiral laid inside-out as scaffolding, eaten as the sticky
//    spiral is laid outside-in;
//  - sticky rows follow the frame's shape, so where the web is taller below the hub the thread swings
//    back and forth in turn-backs instead of completing loops.
// Repair rebuilds in construction order: frame, then each broken radial from the hub outward (fallen pieces put
// back where they were), then the hub mesh, then the sticky spiral outside-in. Repaired strands replace the broken
// ones in the web's structure, so the web is whole again afterwards.
using System;
using System.Collections;
using System.Collections.Generic;
using SpiderShared;

namespace DeskSpider
{
    partial class Web
    {
        public bool Advanced, Tangle; public string Variant = "orb";
        public List<Spring[]> Chords = new List<Spring[]>();    // cobweb: [A-M, M-B] pairs laid as one thread, in build order
        public List<Spring> HubLines = new List<Spring>(), Gumfoot = new List<Spring>();
        // Silk ages: the glue on the capture spiral dries and picks up dust, so an old web catches less and looks
        // greyer. Real orb weavers eat and rebuild theirs most evenings for exactly this reason.
        public float Wear;
        public float Stick { get { return 1 - 0.65f * Wear; } }
        public List<Spring> HubLoops = new List<Spring>(), Aux = new List<Spring>();
        // house spider: the order she walks the funnel and the sheet in, weaving as she goes, and the threads of both
        public List<Node> SheetPath = new List<Node>(); public List<Spring> SheetS = new List<Spring>();
        public List<List<Node>> SheetRows = new List<List<Node>>(); public HashSet<Node> SheetSet = new HashSet<Node>();
        public Node SheetMouth; public List<Node> SheetEnds = new List<Node>(); public List<Node> RimPath = new List<Node>(); public Dictionary<Spring, float> SheetTension = new Dictionary<Spring, float>();
        public Dictionary<Node, Spring> SheetNext = new Dictionary<Node, Spring>(), SheetX = new Dictionary<Node, Spring>();
    }

    partial class Game
    {
        // the sheet's fine silk between the threads, drawn as a faint haze over each intact cell of the weave
        void DrawSheetHaze(Web w)
        {
            int al = w.Abandoned ? 12 : (int)(34 * (1 - 0.5f * w.Wear));
            uint haze = Canvas.Col(al, 225, 230, 236);
            foreach (var t in w.Tris)                                   // a grown sheet: every closed triangle of silk
                if (t[0].Active && t[1].Active && t[2].Active) FillTri(t[0].P, t[1].P, t[2].P, haze);
            if (w.SheetRows.Count < 2) return;
            foreach (var rad in w.SheetRows)
                for (int k = 0; k + 1 < rad.Count; k++)
                {
                    Node a = rad[k], b = rad[k + 1]; Spring ab, xa, xb;
                    if (!w.SheetNext.TryGetValue(a, out ab) || !ab.Active) continue;
                    if (!w.SheetX.TryGetValue(a, out xa) || !xa.Active || !w.SheetX.TryGetValue(b, out xb) || !xb.Active) continue;
                    FillTri(a.P, b.P, xb.B.P, haze);
                    if (xa.B != xb.B) FillTri(a.P, xa.B.P, xb.B.P, haze);
                }
        }

        void FillTri(V2 a, V2 b, V2 c, uint col)
        {
            if (a.Y > b.Y) { var t = a; a = b; b = t; } if (b.Y > c.Y) { var t = b; b = c; c = t; } if (a.Y > b.Y) { var t = a; a = b; b = t; }
            int y0 = (int)Math.Ceiling(a.Y), y1 = (int)Math.Floor(c.Y);
            if (y1 - y0 > 120) return;
            for (int y = y0; y <= y1; y++)
            {
                float xa = c.Y - a.Y < 1e-3f ? a.X : a.X + (c.X - a.X) * (y - a.Y) / (c.Y - a.Y);
                float xb = y < b.Y ? (b.Y - a.Y < 1e-3f ? a.X : a.X + (b.X - a.X) * (y - a.Y) / (b.Y - a.Y)) : (c.Y - b.Y < 1e-3f ? b.X : b.X + (c.X - b.X) * (y - b.Y) / (c.Y - b.Y));
                if (xa > xb) { var t = xa; xa = xb; xb = t; }
                for (int x = (int)Math.Ceiling(xa); x <= (int)Math.Floor(xb); x++) Cv.Put(x, y, col);
            }
        }

        public bool LegacyWebs;

        Web Design(V2[] V, IntPtr[] vh, int[] vs, bool[] surf, IntPtr[] eh, int[] es, V2 hub)
        {
            if (IsCobweb) return MakeTangle(V, vh, vs, surf, eh, es, hub);
            return LegacyWebs ? MakeWeb(V, vh, vs, surf, eh, es, hub) : MakeWebAdvanced(V, vh, vs, surf, eh, es, hub);
        }

        static float RayToPoly(V2 o, V2 dir, V2[] V, out int edge, out float u)
        {
            float best = float.MaxValue; edge = -1; u = 0; int m = V.Length;
            for (int j = 0; j < m; j++)
            {
                float t, uu;
                if (M.SegInt(o, o + dir * 4000, V[j], V[(j + 1) % m], out t, out uu) && t < best) { best = t; edge = j; u = uu; }
            }
            return best == float.MaxValue ? -1 : best * 4000;
        }

        Web MakeWebAdvanced(V2[] V, IntPtr[] vh, int[] vs, bool[] surf, IntPtr[] eh, int[] es, V2 hub0)
        {
            var w = new Web(); w.Advanced = true; int m = V.Length;
            // hub raised toward the top of the frame
            float top = float.MaxValue, bot = float.MinValue; foreach (var p in V) { top = Math.Min(top, p.Y); bot = Math.Max(bot, p.Y); }
            // every web a little different: hub height, spoke count, mesh, and now and then an open sector
            float raise = M.R(0.15f, 0.38f), radMul = M.R(0.8f, 1.2f), spcMul = M.R(0.9f, 1.2f) * (1.15f - 0.3f * Tidy);
            bool sector = M.Chance(0.25f);
            w.Variant = "orb";
            V2 hub = new V2(hub0.X, hub0.Y - (hub0.Y - top) * raise);
            if (!InPoly(V, hub) || hub.Y - top < 30) hub = hub0;

            w.Verts = new List<Node>();
            for (int i = 0; i < m; i++) { var nd = w.AddNode(V[i]); nd.Pinned = true; nd.Hwnd = vh[i]; nd.Side = vs[i]; w.Verts.Add(nd); }
            w.SurfEdge = surf; w.Frame = new List<Spring>[m];
            w.Hub = w.AddNode(hub);

            // radial directions: equal shares of rim length, so long (lower) radials are packed closer
            const int S = 360;
            var L = new float[S]; float total = 0, maxR = 0;
            for (int i = 0; i < S; i++)
            {
                int e; float u; L[i] = Math.Max(0, RayToPoly(hub, V2.FromAngle(i * 6.2832f / S), V, out e, out u));
                total += L[i]; maxR = Math.Max(maxR, L[i]);
            }
            float rim = total * 6.2832f / S;
            int N = (int)M.Clamp(rim / 30f * radMul, 12, 34 + (int)(CaptureR / 40));
            var ang = new List<float>();
            float step = total / N, acc = M.R(0, step), run = 0;
            for (int i = 0; i < S && ang.Count < N; i++)
            {
                run += L[i];
                while (run >= acc && ang.Count < N) { ang.Add((i + M.R(-0.3f, 0.3f)) * 6.2832f / S); acc += step; }
            }
            N = ang.Count;
            var hitEdge = new int[N]; var hitU = new float[N]; var hitP = new V2[N]; var ok = new bool[N]; var len = new float[N]; var dirs = new V2[N];
            for (int k = 0; k < N; k++)
            {
                dirs[k] = V2.FromAngle(ang[k]);
                float d = RayToPoly(hub, dirs[k], V, out hitEdge[k], out hitU[k]);
                ok[k] = d > 30; len[k] = d; hitP[k] = hub + dirs[k] * d;
            }

            // frame (as in the original design), with the radial anchor points threaded onto it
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

            // where each kind of thread crosses each radial
            // the capture area is sized to the spider and its ambition; a big frame just means long support lines around it
            float capR = Math.Min(maxR, CaptureR);
            float spc = M.Clamp(capR / 17f, 6.5f, 16f) * spcMul, stickyMin = 24, auxSpc = spc * 3.3f;
            if (Stage <= 2) spc *= 0.8f;                                   // youngsters spin small, fine-meshed webs
            // the open sector faces the nearest upper corner, where a spider of this habit would keep its retreat
            float secAng = 0, secHalf = 0.42f;
            if (sector)
            {
                V2 corner = V[0]; foreach (var p in V) if (p.Y - Math.Abs(p.X - hub.X) * 0.3f < corner.Y - Math.Abs(corner.X - hub.X) * 0.3f) corner = p;
                secAng = (float)Math.Atan2(corner.Y - hub.Y, corner.X - hub.X); w.Variant = "orb with an open sector";
            }
            Func<float, bool> inSector = delegate (float a) { if (!sector) return false; float d = Math.Abs((float)Math.IEEERemainder(a - secAng, 6.2832)); return d < secHalf; };
            // the outline the capture rows follow: an egg fitted inside the frame (its own radius up, down, left and
            // right of the hub), clipped by the frame. Corners beyond it stay open, crossed only by radials.
            int eE; float uE;
            float rxR = Math.Max(20, RayToPoly(hub, new V2(1, 0), V, out eE, out uE)), rxL = Math.Max(20, RayToPoly(hub, new V2(-1, 0), V, out eE, out uE));
            float ryD = Math.Max(20, RayToPoly(hub, new V2(0, 1), V, out eE, out uE)), ryU = Math.Max(20, RayToPoly(hub, new V2(0, -1), V, out eE, out uE));
            Func<V2, float> egg = delegate (V2 d) {
                float rx = d.X >= 0 ? rxR : rxL, ry = d.Y >= 0 ? ryD : ryU;
                return 1f / (float)Math.Sqrt(d.X * d.X / (rx * rx) + d.Y * d.Y / (ry * ry));
            };
            float[] hubR = { 5, 8.5f, 12 };
            int auxTurns = (int)M.Clamp((capR - stickyMin) / auxSpc + 1, 2, 9);
            var hubNode = new Dictionary<long, Node>(); var auxNode = new Dictionary<long, Node>(); var stickNode = new Dictionary<long, Node>();
            var radIdx = new List<int>();
            for (int k = 0; k < N; k++)
            {
                if (!ok[k] || radEnd[k] == null) continue;
                float Lk = len[k], margin = M.Clamp(Lk * 0.06f, 6, 14), outline = Math.Min(Lk, egg(dirs[k]) * 1.04f) - margin;
                if (Stage <= 2) outline = Math.Min(outline, 90 + 45 * Stage);
                outline = Math.Min(outline, CaptureR * M.R(0.92f, 1.05f));
                var marks = new List<KeyValuePair<float, long>>();     // radius -> tag (kind*1e6 + index)
                for (int h = 0; h < hubR.Length; h++) if (hubR[h] < Lk * 0.5f) marks.Add(new KeyValuePair<float, long>(hubR[h], 0 * 1000000L + h));
                // Auxiliary spiral, laid first and inside out. Each turn sits a fixed proportion further out than the
                // last along this radial (a geometric spiral, as in real Araneus webs), and the same number of turns
                // fits every radial - so in a narrow or lopsided frame the aux spiral squeezes or stretches to the
                // frame, the adjustment Krink & Vollrath (2000) saw spiders make in narrowed frames.
                var auxR = new List<float>();
                float a0 = stickyMin - 2, aEnd = Math.Max(a0 + 6, outline - 4);
                float qk = (float)Math.Pow(aEnd / a0, 1.0 / auxTurns);
                for (int j = 0; ; j++)
                {
                    float r = a0 * (float)Math.Pow(qk, j + (float)k / N);
                    if (r > aEnd) break;
                    auxR.Add(r); marks.Add(new KeyValuePair<float, long>(r, 1 * 1000000L + j));
                }
                // Capture spiral, outside in, one attachment at a time. Nothing here is a pre-drawn ring: each
                // attachment is placed by what the spider can feel at that moment - the previous turn on this radial
                // (the outer cue, its outer leg on the last sticky turn) and the aux spiral just inside (the inner cue).
                // Where the aux turns are far apart it steps further; where they close up toward the hub it steps less.
                // When the next step would run into the free zone round the hub, that radial is finished, and the
                // spiral turns back short of it - so where the hub sits off-centre the turn-backs and the up-down
                // asymmetry emerge rather than being drawn. (Cues as documented by Vollrath & Krink 2020; the exact
                // spacing function is our approximation.)
                float rc = outline - spc * (float)k / N;
                for (int i = 0; ; i++)
                {
                    if (i > 0)
                    {
                        float inner = 0, outer = rc;
                        foreach (float ar in auxR) { if (ar < rc) inner = ar; else { outer = ar; break; } }
                        float gapA = outer > rc ? outer - inner : rc * (qk - 1);     // the aux mesh where it stands
                        rc -= spc * (0.75f + 0.25f * M.Clamp(gapA / auxSpc, 0, 2));
                    }
                    if (rc < stickyMin) break;
                    marks.Add(new KeyValuePair<float, long>(rc, 2 * 1000000L + i));
                }
                marks.Sort(delegate (KeyValuePair<float, long> a, KeyValuePair<float, long> b) { return a.Key.CompareTo(b.Key); });
                var chainN = new List<Node>(); var rad = new List<float>();
                chainN.Add(w.Hub); rad.Add(0);
                float lastR = 0;
                foreach (var mk in marks)
                {
                    float r = mk.Key; if (r - lastR < 2.5f) r = lastR + 2.5f;      // keep crossings apart
                    if (r > Lk - 3) continue;
                    var nd = w.AddNode(hub + dirs[k] * r); nd.U = r / Lk;
                    long kind = mk.Value / 1000000L, idx = mk.Value % 1000000L, key = idx * 64 + k;
                    if (kind == 0) hubNode[key] = nd; else if (kind == 1) auxNode[key] = nd; else stickNode[key] = nd;
                    chainN.Add(nd); rad.Add(r); lastR = r;
                }
                chainN.Add(radEnd[k]); rad.Add(Lk);
                var springs = new List<Spring>();
                for (int c = 0; c < chainN.Count - 1; c++)
                {
                    float gap = rad[c + 1] - rad[c];
                    int n = Math.Max(1, (int)Math.Ceiling(gap / 22f));
                    Node prev = chainN[c];
                    for (int q = 1; q < n; q++)
                    {
                        float rr = rad[c] + gap * q / n;
                        var nd = w.AddNode(hub + dirs[k] * rr); nd.U = rr / Lk;
                        springs.Add(w.AddSpring(prev, nd, 1)); prev = nd;
                    }
                    springs.Add(w.AddSpring(prev, chainN[c + 1], 1));
                }
                w.RadEnd.Add(radEnd[k]); w.Radials.Add(springs); radIdx.Add(k);
            }
            Func<Dictionary<long, Node>, int, int, Node> at = delegate (Dictionary<long, Node> d, int idx, int k) { Node n; return d.TryGetValue((long)idx * 64 + k, out n) ? n : null; };

            // hub mesh: closed loops round the hub
            for (int h = 0; h < hubR.Length; h++)
                for (int k = 0; k < N; k++)
                {
                    Node a = at(hubNode, h, k), b = at(hubNode, h, (k + 1) % N);
                    if (a != null && b != null) w.HubLoops.Add(w.AddSpring(a, b, 1));
                }
            // auxiliary spiral, inside out
            for (int j = 0; j < 200; j++)
            {
                bool any = false;
                for (int k = 0; k < N; k++)
                {
                    Node a = at(auxNode, j, k), b = k < N - 1 ? at(auxNode, j, k + 1) : at(auxNode, j + 1, 0);
                    if (a != null) any = true;
                    if (a != null && b != null) w.Aux.Add(w.AddSpring(a, b, 1));
                }
                if (!any) break;
            }
            // sticky spiral, outside in, ring by ring; partial rings are swung back and forth (turn-backs)
            var spl = new List<Spring>(); bool forward = true;
            for (int i = 0; i < 400; i++)
            {
                var segOk = new bool[N]; int cnt = 0; bool anyNode = false;
                for (int k = 0; k < N; k++)
                {
                    Node a = at(stickNode, i, k), b = k < N - 1 ? at(stickNode, i, k + 1) : at(stickNode, i + 1, 0);
                    if (a != null) anyNode = true;
                    segOk[k] = a != null && b != null && !inSector(ang[k] + (k < N - 1 ? (float)Math.IEEERemainder(ang[k + 1] - ang[k], 6.2832) : (float)Math.IEEERemainder(ang[0] - ang[k], 6.2832)) * 0.5f);
                    if (segOk[k]) cnt++;
                }
                if (!anyNode) break;
                if (cnt == 0) continue;
                // runs of consecutive segments (circular)
                int start = 0; if (cnt < N) { while (segOk[start]) start = (start + 1) % N; }
                var runs = new List<List<int>>(); List<int> cur = null;
                for (int q = 0; q < N; q++)
                {
                    int k = (start + q) % N;
                    if (segOk[k]) { if (cur == null) { cur = new List<int>(); runs.Add(cur); } cur.Add(k); } else cur = null;
                }
                foreach (var r in runs)
                {
                    if (cnt == N || forward)
                        foreach (int k in r) spl.Add(w.AddSpring(at(stickNode, i, k), k < N - 1 ? at(stickNode, i, k + 1) : at(stickNode, i + 1, 0), 2));
                    else
                        for (int q = r.Count - 1; q >= 0; q--) { int k = r[q]; spl.Add(w.AddSpring(k < N - 1 ? at(stickNode, i, k + 1) : at(stickNode, i + 1, 0), at(stickNode, i, k), 2)); }
                }
                if (cnt < N) forward = !forward;
            }
            w.Spiral = spl;
            return w;
        }
    }

    partial class Brain
    {
        // radials laid alternately on opposite sides, keeping the hub balanced
        static int RadialOrder(int k0, int kk, int n) { return kk % 2 == 0 ? (k0 + kk / 2) % n : (k0 + (n + 1) / 2 + kk / 2) % n; }

        IEnumerator BuildHubAndAux(Web w)
        {
            State = "build-hub";
            foreach (var s in w.HubLoops)
            {
                if (sp.Interrupted) yield break;
                if (s.Broken || !s.A.Active || !s.B.Active) continue;
                yield return GoNode(s.A, 80);
                if (sp.Interrupted) yield break;
                if (!goOk) continue;
                sp.LayFrom = s.A; yield return Straight(Two(Waypoint.OnNode(s.A), Waypoint.OnNode(s.B)), 70); sp.LayFrom = null;
                if (sp.Interrupted) yield break;
                w.Activate(s, 0.97f);
            }
            State = "build-aux";
            foreach (var s in w.Aux)
            {
                if (sp.Interrupted) yield break;
                if (s.Broken || !s.A.Active || !s.B.Active) continue;
                yield return GoNode(s.A, 105);
                if (sp.Interrupted) yield break;
                if (!goOk) continue;
                sp.LayFrom = s.A; yield return Straight(Two(Waypoint.OnNode(s.A), Waypoint.OnNode(s.B)), 105); sp.LayFrom = null;
                if (sp.Interrupted) yield break;
                w.Activate(s, 0.98f);
            }
        }

        // while laying the sticky spiral: the scaffold outside the current row is no longer needed, eat it
        // whatever temporary spiral is left when the sticky spiral is done: she walks to it, cuts it and eats it,
        // a stretch at a time. Nothing just vanishes.
        IEnumerator ClearScaffold(Web w)
        {
            string was = State; State = "clear-scaffold";
            for (int guard = 0; guard < 80; guard++)
            {
                Spring near = null; float bd = float.MaxValue;
                foreach (var a in w.Aux) if (a.Active) { float d = V2.Dist((a.A.P + a.B.P) * 0.5f, sp.Pos); if (d < bd) { bd = d; near = a; } }
                if (near == null) break;
                Node to = V2.Dist(near.A.P, sp.Pos) < V2.Dist(near.B.P, sp.Pos) ? near.A : near.B;
                if (bd > 30 * sp.S) { yield return GoNode(to, 70); if (sp.Interrupted) { State = was; yield break; } if (!goOk) { g.EatSilk(near); continue; } }
                sp.Wiggle = true;
                var bite = new List<Spring>(); foreach (var a in w.Aux) if (a.Active && V2.Dist((a.A.P + a.B.P) * 0.5f, sp.Pos) < 40 * sp.S) bite.Add(a);
                if (bite.Count == 0) bite.Add(near);
                foreach (var a in bite) { g.EatSilk(a); yield return Wait(0.12f); if (sp.Interrupted) { sp.Wiggle = false; State = was; yield break; } }
                sp.Wiggle = false;
            }
            State = was;
        }

        void EatAuxOutside(Web w, float r)
        {
            foreach (var a in w.Aux)
                if (a.Active && V2.Dist(a.A.P, w.Hub.P) > r + 3 && V2.Dist(a.B.P, w.Hub.P) > r + 3 && V2.Dist((a.A.P + a.B.P) * 0.5f, sp.Pos) < 60 * sp.S)
                    g.EatSilk(a);
        }

        // ---------------- repair, the way it was built
        public bool NeedsRelay(Web w)
        {
            if (w.Frame != null) foreach (var l in w.Frame) if (l != null) foreach (var s in l) if (s.Broken && !s.Repaired) return true;
            foreach (var l in w.Radials) foreach (var s in l) if (s.Broken && !s.Repaired) return true;
            foreach (var s in w.HubLoops) if (s.Broken && !s.Repaired) return true;
            foreach (var s in w.Spiral) if (s.Broken && !s.Repaired) return true;
            return false;
        }

        IEnumerator RepairAdvanced(Web w)
        {
            State = "repair";
            var lists = new List<List<Spring>>();
            if (w.Frame != null) foreach (var l in w.Frame) if (l != null) lists.Add(l);
            foreach (var l in w.Radials) lists.Add(l);          // each radial from the hub outward
            lists.Add(w.HubLoops);
            lists.Add(w.Spiral);                               // outside in
            int total = 0, done = 0;
            foreach (var l in lists) foreach (var s in l) if (s.Broken && !s.Repaired) total++;
            if (total == 0) yield break;
            M.Log("REPAIR: " + total + " broken strands; rebuilding frame, then spokes, then spiral");
            g.Track("mending the web", () => State == "repair" ? done / (float)Math.Max(1, total) : -1);
            foreach (var l in lists)
                for (int i = 0; i < l.Count; i++)
                {
                    if (!l[i].Broken || l[i].Repaired) continue;
                    yield return Relay(w, l, i);
                    if (sp.Interrupted) yield break;
                    done++;
                }
            yield return Tighten(w);
            M.Log("REPAIR: done, the web is whole again");
            g.Journal.Count("repairs");
            g.Think("good as new");
        }

        // Finishing: a newly built web hangs slack where gravity and her own weight have pulled it. She goes round the
        // frame, hauling in line at each anchor, which shortens the strands nearest it (frame and spokes most, the
        // stretchy capture spiral a little), then tests the result from the hub. Real rest lengths change.
        IEnumerator FinishTension(Web w)
        {
            if (w == null || w.Hub == null || w.Tangle) yield break;
            string was = State; State = "tension";
            M.Log("FINISH: going round the web pulling it taut");
            var stops = new List<Node>();
            foreach (var v in w.Verts) if (v.Active || v.Pinned) stops.Add(v);
            if (stops.Count > 6) { var keep = new List<Node>(); for (int i = 0; i < 6; i++) keep.Add(stops[i * stops.Count / 6]); stops = keep; }
            // each strand belongs to the stop nearest its middle
            var share = new Dictionary<Node, List<Spring>>(); foreach (var st in stops) share[st] = new List<Spring>();
            foreach (var sg in w.Springs)
            {
                if (!sg.Active || sg.Kind == 3 || w.Aux.Contains(sg)) continue;
                V2 mid = (sg.A.P + sg.B.P) * 0.5f; Node best = null; float bd = float.MaxValue;
                foreach (var st in stops) { float d = V2.Dist(st.P, mid); if (d < bd) { bd = d; best = st; } }
                if (best != null) share[best].Add(sg);
            }
            foreach (var st in stops)
            {
                yield return GoNode(st, 85);
                if (sp.Interrupted) { State = was; yield break; }
                if (!goOk) continue;
                var list = share[st]; float[] from = new float[list.Count], to = new float[list.Count];
                for (int i = 0; i < list.Count; i++)
                {
                    var sg = list[i]; float L = V2.Dist(sg.A.P, sg.B.P);
                    from[i] = sg.Rest; to[i] = Math.Min(sg.Rest, L * (sg.Kind == 2 ? 0.99f : 0.96f));
                }
                sp.Wiggle = true; float t = 0, dur = 0.7f;
                while (t < dur)
                {
                    if (sp.Interrupted) { sp.Wiggle = false; State = was; yield break; }
                    float k = t / dur; k = k * k * (3 - 2 * k);
                    for (int i = 0; i < list.Count; i++) if (list[i].Active) list[i].Rest = from[i] + (to[i] - from[i]) * k;
                    t += g.Dt; yield return null;
                }
                sp.Wiggle = false;
            }
            yield return GoNode(w.Hub, 70);
            if (sp.Interrupted) { State = was; yield break; }
            yield return Wait(0.6f);                                   // let it settle
            g.FlexWeb(w, sp.U, 0.35f);                                 // and test it
            yield return Wait(0.8f);
            State = was;
        }

        // After a repair the old strands around the damage are still sagging, and new strands were tied at the sagged
        // length. A spider takes up that slack: it hauls on the lines until every strand is pulled back to the length
        // it had in the finished web. Done gradually, so the web visibly draws taut rather than snapping.
        public IEnumerator Tighten(Web w)
        {
            if (w == null || !Usable(w)) yield break;
            V2 sh = Shift(w);
            var todo = new List<Spring>(); var from = new List<float>(); var to = new List<float>();
            foreach (var s in w.Springs)
            {
                if (!s.Active || s.Kind == 3) continue;
                if (!(s.A.HasHome || s.A.Pinned) || !(s.B.HasHome || s.B.Pinned)) continue;
                V2 a = s.A.Pinned ? s.A.P : s.A.Home + sh, b = s.B.Pinned ? s.B.P : s.B.Home + sh;
                float target = V2.Dist(a, b) * (s.Kind == 2 ? 0.995f : 0.975f);
                if (target < 0.5f || s.Rest <= target + 0.3f) continue;
                todo.Add(s); from.Add(s.Rest); to.Add(target);
            }
            if (todo.Count == 0) yield break;
            State = "tighten";
            M.Log("REPAIR: taking up the slack in " + todo.Count + " strands");
            if (w.Hub != null) { yield return GoNode(w.Hub, 70); if (sp.Interrupted) yield break; }
            float t = 0, dur = 1.6f;
            while (t < dur)
            {
                if (sp.Interrupted || !Usable(w)) yield break;
                float k = t / dur; k = k * k * (3 - 2 * k);
                for (int i = 0; i < todo.Count; i++) if (todo[i].Active) todo[i].Rest = from[i] + (to[i] - from[i]) * k;
                sp.Wiggle = true;                                       // hauling in line
                t += g.Dt; yield return null;
            }
            for (int i = 0; i < todo.Count; i++) if (todo[i].Active) todo[i].Rest = to[i];
            sp.Wiggle = false;
            g.FlexWeb(w, sp.U, 0.5f);
        }

        // Something tore the web while it was still going up. A spider notices through its feet: before adding more it
        // goes back and re-lays the structural lines that broke (frame, spokes, retreat lines), so it never builds on
        // top of a hole. Broken bits of sticky spiral are left for the normal repair once the web is finished.
        IEnumerator MendBuild(Web w)
        {
            var lists = new List<List<Spring>>();
            if (w.Frame != null) foreach (var l in w.Frame) if (l != null) lists.Add(l);
            foreach (var l in w.Radials) lists.Add(l);
            lists.Add(w.HubLines);
            int n = 0; string was = State;
            foreach (var l in lists)
                for (int i = 0; i < l.Count; i++)
                {
                    if (!l[i].Broken || l[i].Repaired) continue;
                    if (n++ == 0) { M.Log("BUILD: a line broke while building; mending it before carrying on"); g.Think("hey, my web!", 2); State = "repair"; }
                    yield return Relay(w, l, i);
                    if (sp.Interrupted) yield break;
                }
            bool left = false;
            foreach (var s in w.Spiral) if (s.Broken && !s.Repaired) left = true;
            foreach (var c in w.Chords) foreach (var s in c) if (s.Broken && !s.Repaired) left = true;
            w.Damaged = left;
            if (n > 0) M.Log("BUILD: mended " + n + " line" + (n == 1 ? "" : "s") + ", carrying on");
            State = was;
        }

        // ---------------- torn apart mid-build
        int buildGiveUps, buildRestarts;

        // how wrecked a web under construction is: the share of its laid structure (frame, spokes, hub, retreat
        // lines) that is broken, or of its silk that has been dragged out of place, plus anything it couldn't re-tie
        float BuildWreck(Web w)
        {
            int laid = 0, broken = 0;
            var lists = new List<List<Spring>>();
            if (w.Frame != null) foreach (var l in w.Frame) if (l != null) lists.Add(l);
            foreach (var l in w.Radials) lists.Add(l);
            lists.Add(w.HubLines);
            foreach (var l in lists) foreach (var s in l) { if (s.Active || s.Broken) laid++; if (s.Broken && !s.Repaired) broken++; }
            if (laid < 4) return 0;
            int all = 0, allBroken = 0;
            foreach (var s in w.Springs) { if (s.Active || s.Broken) all++; if (s.Broken && !s.Repaired) allBroken++; }
            V2 sh = Shift(w); int tot = 0, bad = 0;
            foreach (var n in w.Nodes) if (n.Active && !n.Pinned && !n.Held && n.HasHome && !w.SheetSet.Contains(n)) { tot++; if (!InPlace(n, sh, 40)) bad++; }   // (a sheet settles and sags as it goes: only its breaks count)
            float moved = tot < 6 ? 0 : bad / (float)tot;
            bool cornerGone = !w.Verts[0].Pinned && !w.Verts[0].Active;
            if (g.Debug && Math.Max(Math.Max(broken / (float)laid, 0.8f * allBroken / Math.Max(1, all)), moved) > 0.22f)
            {
                string mv = ""; int c = 0; foreach (var n in w.Nodes) if (n.Active && !n.Pinned && !n.Held && n.HasHome && !w.SheetSet.Contains(n) && !InPlace(n, sh, 40) && c++ < 4) mv += " [" + (w.SheetSet.Contains(n) ? "sheet" : w.Hub == n ? "hub" : "other") + " " + (int)V2.Dist(n.P, n.Home + sh) + "px]";
                M.Log("WRECK: struct " + broken + "/" + laid + " all " + allBroken + "/" + all + " moved " + bad + "/" + tot + mv);
            }
            return Math.Max(Math.Max(broken / (float)laid, 0.8f * allBroken / Math.Max(1, all)), moved) + 0.12f * buildGiveUps + (cornerGone ? 1 : 0);
        }
        bool TornApart(Web w) { return BuildWreck(w) > 0.22f; }

        // eat what's left of the wreck and start a fresh web (here if the site still works, or somewhere near)
        IEnumerator RestartBuild(Web w)
        {
            M.Log("BUILD: the web was torn apart while building (" + (int)(BuildWreck(w) * 100) + "% wrecked); clearing it and starting again");
            g.Think(M.Chance(0.5f) ? "ugh, start again" : "it's ruined!", 2.5f);
            g.Journal.Count("restarts");
            State = "clear-site"; sp.Wiggle = true;
            var live = new List<Spring>(); foreach (var s in w.Springs) if (s.Active) live.Add(s);
            foreach (var s in live) { if (sp.Interrupted) { sp.Wiggle = false; yield break; } g.EatSilk(s); yield return Wait(0.03f); }
            sp.Wiggle = false;
            Abort(w); if (MyWeb == w) MyWeb = null; g.Abandon(w);
            if (++buildRestarts > 2) { M.Log("BUILD: wrecked three times, leaving it for a while"); g.AvoidSite(w.Hub.P, 900); buildRestarts = 0; yield break; }
            yield return Wait(M.R(1, 2.5f));
            var nw = g.FindSite(sp) ?? g.FindSite(sp, true) ?? g.FindSite(sp, true, true);
            if (nw != null) yield return Build(nw);
        }

        IEnumerator Relay(Web w, List<Spring> list, int idx)
        {
            var b = list[idx];
            var anch = g.AnchoredSet(); V2 sh = Shift(w);
            Node a = b.A, c = b.B;
            bool aOk = Good(a, anch, sh), cOk = Good(c, anch, sh);
            if (!aOk && cOk) { var t = a; a = c; c = t; bool x = aOk; aOk = cOk; cOk = x; }
            if (!aOk) { b.Repaired = true; if (BuildingWeb == w) buildGiveUps++; yield break; }      // nothing solid to tie from: give this one up
            if (!cOk && !c.HasHome) { b.Repaired = true; if (BuildingWeb == w) buildGiveUps++; yield break; }
            yield return GoNode(a, 85);
            if (sp.Interrupted) yield break;
            if (!goOk) { b.Repaired = true; if (BuildingWeb == w) buildGiveUps++; yield break; }
            // a fallen or sagging end is carried back to where it belongs before the strand is tied
            bool restore = !cOk && !c.Pinned;
            if (restore) { c.P = c.Home + sh; c.PP = c.P; }
            sp.LayFrom = a;
            yield return Straight(Two(Waypoint.OnNode(a), Waypoint.OnNode(c)), 70);
            sp.LayFrom = null;
            if (sp.Interrupted) yield break;
            if (restore) c.RestoredT = g.Time;
            var ns = w.AddSpring(a, c, b.Kind);
            w.Activate(ns, b.Kind == 2 ? 1.0f : 0.97f);
            b.Repaired = true; list[idx] = ns;
            g.RebuildActiveNow();
        }
    }
}
