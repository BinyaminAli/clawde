// Breeding, part 1: eggs and the nursery. A mated adult female that keeps feeding swells with eggs; when ready she
// finds cover near her web, spins a silk cushion, lays, wraps the eggs in a fluffy sac and guards it for a while.
// Much later the sac hatches into a golden ball of spiderlings that cling together, scatter when disturbed and
// regroup, and finally drift away one by one on threads of gossamer.
using System;
using System.Collections;
using System.Collections.Generic;
using SpiderShared;

namespace DeskSpider
{
    class Spiderling { public V2 P, V, Home, Dest; public bool Flying, Gone, Kid; public float T; }

    class EggSac
    {
        public V2 Anchor, P; public float T, HatchT, Build = 1, BallT; public bool Hatched, KidPicked;
        public List<Spiderling> Babies = new List<Spiderling>();
        public float[] Fuzz;
    }

    partial class Game
    {
        public int SacsLeft; public float Gravid;               // eggs left from one mating, and how far the next batch has developed
        public List<EggSac> Sacs = new List<EggSac>();
        float scatterLogT;

        public EggSac NewSac(V2 anchor, V2 p, float hatch)
        {
            var s = new EggSac(); s.Anchor = anchor; s.P = p; s.HatchT = hatch;
            s.Fuzz = new float[18]; for (int i = 0; i < s.Fuzz.Length; i++) s.Fuzz[i] = M.R(0.6f, 1.25f);
            Sacs.Add(s); return s;
        }

        // feeding while carrying eggs develops the next batch
        void FeedEggs(float meal)
        {
            if (SacsLeft <= 0 || Gravid >= 1.2f) return;
            float before = Gravid;
            Gravid = Math.Min(1.2f, Gravid + meal / 3f);
            if (before < 1 && Gravid >= 1) M.Log("BROOD: swollen with eggs, ready to lay");
            SaveSelf();
        }

        void BroodSave(Dictionary<string, object> d)
        {
            d["sacs_left"] = SacsLeft; d["gravid"] = Math.Round(Gravid, 3);
            var l = new List<object>();
            foreach (var s in Sacs) if (!s.Hatched && s.Build >= 1) { l.Add(Math.Round(s.Anchor.X)); l.Add(Math.Round(s.Anchor.Y)); l.Add(Math.Round(s.P.X)); l.Add(Math.Round(s.P.Y)); l.Add(Math.Round(s.HatchT - s.T)); }
            d["sacs"] = l;
        }

        void BroodLoad(Dictionary<string, object> d)
        {
            SacsLeft = J.I(d, "sacs_left", 0); Gravid = (float)J.D(d, "gravid", 0);
            object o; if (!d.TryGetValue("sacs", out o) || !(o is System.Collections.IEnumerable)) return;
            var v = new List<float>(); foreach (var x in (System.Collections.IEnumerable)o) v.Add(Convert.ToSingle(x));
            for (int i = 0; i + 4 < v.Count; i += 5) NewSac(new V2(v[i], v[i + 1]), new V2(v[i + 2], v[i + 3]), Math.Max(30, v[i + 4]));
        }

        void UpdateBrood(float dt)
        {
            var V = World.V;
            for (int si = Sacs.Count - 1; si >= 0; si--)
            {
                var s = Sacs[si]; s.T += dt;
                if (!s.Hatched)
                {
                    if (s.Build >= 1 && s.T > s.HatchT)
                    {
                        s.Hatched = true; int n = M.Rng.Next(26, 42);
                        Journal.Count("hatches"); Journal.Note(n + " spiderlings hatched"); Journal.Milestone("first_hatch", "First babies hatched");
                        for (int i = 0; i < n; i++)
                        {
                            var b = new Spiderling(); float a = M.R(0, 6.283f), r = M.R(2, 11);
                            b.Home = new V2((float)Math.Cos(a) * r, (float)Math.Sin(a) * r * 0.8f + 6);
                            b.P = s.P + b.Home * 0.3f; s.Babies.Add(b);
                        }
                        M.Log("BROOD: the egg sac hatched, " + n + " spiderlings cluster in a ball"); Think("my babies!", 4);
                        SaveSelf();
                    }
                    continue;
                }
                s.BallT += dt;
                V2 c = CursorPos; float cv = CursorVel.Len;
                int alive = 0;
                foreach (var b in s.Babies)
                {
                    if (b.Gone) continue; alive++; b.T += dt;
                    if (b.Flying && b.Kid)
                    {
                        // the one that stays in the family: it rides the breeze to a spot of its own, then settles
                        V2 to = b.Dest - b.P; float dl = to.Len;
                        V2 want = to.Norm() * Math.Min(70, 20 + dl * 0.5f) + new V2(Wind * 0.3f, (float)Math.Sin(b.T * 1.3f) * 12);
                        b.V += (want - b.V) * Math.Min(1, dt * 1.5f);
                        b.P += b.V * dt;
                        if (dl < 14 || b.T > 75) { b.Gone = true; AdoptKid(b.P); }
                        continue;
                    }
                    if (b.Flying)
                    {
                        b.V += new V2(M.R(-20, 20), M.R(-12, 8)) * dt;
                        b.P += b.V * dt;
                        if (b.P.X < V.L - 40 || b.P.X > V.R + 40 || b.P.Y < V.T - 40 || b.T > 60) b.Gone = true;
                        continue;
                    }
                    V2 home = s.P + b.Home;
                    // a hand sweeping near the ball: the whole brood bursts outward on draglines, then creeps back
                    if (V2.Dist(c, b.P) < 55 && cv > 150)
                    {
                        b.V += (b.P - c).Norm() * M.R(150, 300);
                        if (Time > scatterLogT) { scatterLogT = Time + 5; M.Log("BROOD: the spiderlings scatter"); }
                    }
                    b.V += ((home - b.P) * 2.5f - b.V * 2.2f) * dt + new V2(M.R(-25, 25), M.R(-25, 25)) * dt;
                    b.P += b.V * dt;
                    // after a few days of clustering (minutes here) they disperse, each on its own thread
                    if (s.BallT > 120 && M.Chance(dt / 50f))
                    {
                        if (!s.KidPicked && WantsKid)
                        {
                            // this one doesn't balloon off: it stays and becomes a spider of its own
                            s.KidPicked = true;
                            V2 dest; if (KidSettleSpot(b.P, out dest))
                            {
                                b.Kid = true; b.Flying = true; b.T = 0; b.Dest = dest; b.V = new V2(0, -40);
                                M.Log("BROOD: one spiderling floats off on a silk thread to find a place of its own (" + (int)dest.X + "," + (int)dest.Y + ")");
                                Think("off you go, little one", 4);
                            }
                            else { b.Gone = true; AdoptKid(b.P); Think("stay close, little one", 4); }
                            continue;
                        }
                        b.Flying = true; b.T = 0;
                        float dir = Math.Abs(Rain) < 0.1f && Math.Abs(Wind) > 1 ? Math.Sign(Wind) : (M.Chance(0.5f) ? 1 : -1);
                        b.V = new V2(dir * M.R(20, 55), M.R(-55, -25));
                    }
                }
                if (alive == 0 && s.BallT > 60) { if (s.T > s.HatchT + 900) Sacs.RemoveAt(si); }
            }
        }

        // somewhere to start out: the top of a window a fair way off (but not miles), clear of mum's web
        bool KidSettleSpot(V2 from, out V2 dest)
        {
            dest = from;
            if (M.Chance(0.25f)) return false;                     // some still settle right beside her
            var cand = new List<V2>();
            foreach (var s in World.Segs)
            {
                if (!s.Hz || s.N.Y > -0.5f || s.Len < 80) continue;      // the upward-facing top edge of a window
                V2 p = s.At(M.R(s.A + 30, s.B - 30)); float d = V2.Dist(p, from);
                if (d < 350 || d > 1300) continue;
                if (p.X < World.V.L + 40 || p.X > World.V.R - 40 || p.Y < World.V.T + 40) continue;
                cand.Add(p - new V2(0, 4));
            }
            if (cand.Count == 0) return false;
            dest = cand[M.Rng.Next(cand.Count)];
            return true;
        }

        void DrawBrood(uint sh)
        {
            foreach (var s in Sacs)
            {
                float S = Sp.S, r = 6.5f * S * Math.Max(0.15f, s.Build);
                int a = s.Hatched ? 120 : 220;
                uint cs = Canvas.Col(a, 238, 228, 200), th = Canvas.Col(110, 230, 230, 235);
                Cv.Line(s.Anchor, s.P, th, sh);
                Cv.Ellipse(s.P, new V2(1, 0), new V2(0, 1), r, r * 0.85f, 14, cs, sh);
                for (int i = 0; i < s.Fuzz.Length; i++)
                {
                    float an = i * 6.283f / s.Fuzz.Length + s.Fuzz[i];
                    V2 d = new V2((float)Math.Cos(an), (float)Math.Sin(an) * 0.85f);
                    Cv.Line(s.P + d * (r * 0.35f), s.P + d * (r * s.Fuzz[i]), cs, 0);
                }
                foreach (var b in s.Babies)
                {
                    if (b.Gone) continue;
                    uint cb = Canvas.Col(235, 240, 200, 60), cl = Canvas.Col(170, 90, 70, 30);
                    Cv.Dot(b.P, cb, 0); Cv.Dot(b.P + new V2(1, 0), cb, 0);
                    float w = (float)Math.Sin(b.T * 25 + b.Home.X) * 0.6f;
                    Cv.Line(b.P + new V2(-1, -1), b.P + new V2(-3, -2 + w), cl, 0); Cv.Line(b.P + new V2(2, -1), b.P + new V2(4, -2 - w), cl, 0);
                    Cv.Line(b.P + new V2(-1, 1), b.P + new V2(-3, 2 - w), cl, 0); Cv.Line(b.P + new V2(2, 1), b.P + new V2(4, 2 + w), cl, 0);
                    if (b.Flying) Cv.Line(b.P, b.P + new V2(-b.V.X * 0.3f, -30), Canvas.Col(70, 236, 236, 242), 0);
                    if (b.Kid) { Cv.Line(b.P, b.P + new V2(-b.V.X * 0.4f - 6, -42), Canvas.Col(110, 240, 240, 246), 0); Cv.Line(b.P, b.P + new V2(-b.V.X * 0.4f + 5, -38), Canvas.Col(80, 240, 240, 246), 0); }
                }
            }
        }
    }

    partial class Brain
    {
        IEnumerator LayEggs()
        {
            State = "egg-site";
            M.Log("BROOD: heavy with eggs, looking for a sheltered spot for the sac");
            V2 from = MyWeb != null && MyWeb.Hub != null ? MyWeb.Hub.P : sp.Pos;
            // Where to put it: somewhere sheltered - best under a window (a roof over the eggs), at a pinch against a
            // window's side - not right in the web, not far off, and away from sacs it has already laid. Several spots
            // are weighed and one picked with some chance in it, so the brood is spread about rather than piled in the
            // one spot nearest the hub.
            Seg best = null; float bd = float.MaxValue, along = 0;
            var cands = new List<KeyValuePair<float, KeyValuePair<Seg, float>>>(); float total = 0;
            foreach (var s in g.World.Segs)
            {
                bool roof = s.Hz && s.N.Y > 0.5f, wall = !s.Hz && s.Hwnd != IntPtr.Zero;
                if ((!roof && !wall) || s.Len < 40) continue;
                for (int k = 0; k < 10; k++)
                {
                    float a = M.R(s.A + 18, s.B - 18); V2 q = s.At(a);
                    if (!g.World.InMon(q)) continue;
                    float d = V2.Dist(q, from); if (d > 900) continue;
                    float sc = (roof ? 1f : 0.35f) * (float)Math.Exp(-d / 500f) * (d < 70 ? 0.3f : 1f);
                    foreach (var o in g.Sacs) { float od = V2.Dist(o.P, q); sc *= od < 60 ? 0 : 1 - 0.85f * (float)Math.Exp(-(od - 60) / 120f); }
                    sc *= M.R(0.6f, 1.4f);
                    if (sc <= 0.001f) continue;
                    sc *= sc;                                                    // favour the better spots, without being sure of it
                    cands.Add(new KeyValuePair<float, KeyValuePair<Seg, float>>(sc, new KeyValuePair<Seg, float>(s, a))); total += sc;
                }
            }
            if (cands.Count > 0)
            {
                float r = M.R(0, total);
                foreach (var c in cands) { r -= c.Key; if (r <= 0) { best = c.Value.Key; along = c.Value.Value; break; } }
                if (best == null) { best = cands[cands.Count - 1].Value.Key; along = cands[cands.Count - 1].Value.Value; }
                bd = V2.Dist(best.At(along), from);
                M.Log("BROOD: weighed " + cands.Count + " spots; going " + (int)bd + "px to " + (best.Hz ? "the underside of a window" : "the side of a window"));
            }
            if (best != null && bd < 900)
            {
                yield return GoSurf(best, along, 70);
                if (sp.Interrupted || !goOk) yield break;
            }
            State = "spin-sac";
            M.Log("BROOD: spinning a silk cushion and laying eggs");
            Halt();
            V2 p = sp.Pos + sp.F * (11 * sp.S) + sp.U * (3 * sp.S);
            V2 anchor = best != null && bd < 900 ? best.At(M.Clamp(best.Along(p), best.A, best.B)) : p - sp.U * (5 * sp.S);
            var sac = g.NewSac(anchor, p, M.R(300, 600));
            sac.Build = 0;
            float t = 0, spin = M.R(18, 26);
            g.Track("laying eggs", () => State == "spin-sac" ? t / spin : -1);
            while (t < spin)
            {
                if (sp.Interrupted) { if (sac.Build < 0.5f) g.Sacs.Remove(sac); else sac.Build = 1; sp.Wiggle = false; yield break; }
                sp.Wiggle = true; sp.HasFocus = true; sp.Focus = sac.P; sac.Build = t / spin;
                t += g.Dt; yield return null;
            }
            sac.Build = 1; sp.Wiggle = false;
            g.Gravid = 0; g.SacsLeft--; g.SaveSelf();
            g.Journal.Count("sacs"); g.Journal.Milestone("first_sac", "First egg sac");
            M.Log("BROOD: egg sac finished, guarding it" + (g.SacsLeft > 0 ? " (eggs for " + g.SacsLeft + " more)" : ""));
            // guarding: not a statue. She stands over the sac, adds silk, turns to check around her, and goes
            // back to her web early if she is hungry or feels prey hit it.
            State = "guard";
            t = 0; float guard = M.R(50, 100), next = M.R(3, 6), lungeAt = 0; bool warned = false;
            g.Track("guarding my eggs", () => State == "guard" || State == "tend-sac" ? t / guard : -1);
            var seg = g.NearestSeg(sp.Pos, 14);
            while (t < guard)
            {
                if (sp.Interrupted) { sp.HasFocus = false; yield break; }
                if (g.Energy < 40) { M.Log("BROOD: too hungry to keep guarding"); break; }
                if (MyWeb != null && g.CaughtFresh(MyWeb) != null) { M.Log("BROOD: felt prey hit the web, leaving the sac"); break; }
                sp.HasFocus = true; sp.Focus = sac.P;
                // anything that comes too close to the eggs gets a threat display and a lunge
                V2 threat; if (SacThreat(sac, 70, out threat))
                {
                    sp.Focus = threat; sp.Display = true;
                    if (g.Time > lungeAt) { lungeAt = g.Time + M.R(0.9f, 1.6f); sp.LungeT = 0.25f; if (!warned) { warned = true; g.Think("stay away from my eggs!", 3); g.Journal.Count("defends"); M.Log("BROOD: warning something off the egg sac"); } }
                    t += g.Dt; yield return null; continue;
                }
                sp.Display = false;
                next -= g.Dt;
                if (next <= 0)
                {
                    next = M.R(3, 7);
                    float r = M.R(0, 1);
                    if (r < 0.35f)
                    {
                        State = "tend-sac";                  // another layer of fluffy silk over the eggs
                        float tt = 0, dur = M.R(2f, 4f);
                        while (tt < dur) { if (sp.Interrupted) { sp.Wiggle = false; yield break; } sp.Wiggle = true; sp.HasFocus = true; sp.Focus = sac.P; tt += g.Dt; t += g.Dt; yield return null; }
                        sp.Wiggle = false; State = "guard";
                    }
                    else if (r < 0.7f && seg != null)
                    {
                        // a few steps round the sac to look the other way
                        float here = seg.Along(sp.Pos), to = M.Clamp(here + M.R(-28, 28), seg.A + 6, seg.B - 6);
                        yield return GoSurf(seg, to, 35);
                        if (sp.Interrupted) yield break;
                    }
                    else { sp.HasFocus = false; yield return Wait(M.R(0.8f, 1.6f)); }   // looks around
                }
                t += g.Dt; yield return null;
            }
            sp.HasFocus = false; sp.Display = false;
            M.Log("BROOD: leaving the sac to look after itself");
        }

        // the pointer resting near the sac, or a strange spider closing in on it
        bool SacThreat(EggSac sac, float range, out V2 at)
        {
            at = g.CursorPos;
            if (V2.Dist(g.CursorPos, sac.P) < range) return true;
            foreach (var r in g.Rivals.Values)
                if (r.Visible(g.Time) && !g.IsKin(r.Id) && V2.Dist(r.Pos, sac.P) < range + 60) { at = r.Pos; return true; }
            return false;
        }

        float sacPokeT, defendCd;
        // from the hub (or wherever she is), she notices trouble at a nearby sac and rushes over
        bool SacAlarm()
        {
            if (Prio >= 3 || BuildingWeb != null || g.Time < defendCd || State == "guard" || State == "tend-sac" || State == "spin-sac") return false;
            EggSac sac = null;
            foreach (var s in g.Sacs) if (!s.Hatched && s.Build >= 1 && V2.Dist(s.P, sp.Pos) < 650) sac = s;
            if (sac == null) { sacPokeT = 0; return false; }
            V2 at;
            if (!SacThreat(sac, 45, out at)) { sacPokeT = 0; return false; }
            sacPokeT += 0.25f;
            if (sacPokeT < 1) return false;
            sacPokeT = 0; defendCd = g.Time + 25;
            Cleanup(); stack.Clear(); waiting = false;
            stack.Push(Wrap(DefendSac(sac), 3, "defend"));
            M.Log("BROOD: something is at the egg sac, rushing over to defend it");
            return true;
        }

        IEnumerator DefendSac(EggSac sac)
        {
            State = "defend-sac";
            g.Think("my eggs!", 2);
            if (V2.Dist(sp.Pos, sac.P) > 40 * sp.S)
            {
                var s = g.NearestSeg(sac.Anchor, 16);
                if (s != null) { yield return GoSurf(s, M.Clamp(s.Along(sac.Anchor), s.A + 6, s.B - 6), 150); if (sp.Interrupted) yield break; }
            }
            g.Journal.Count("defends");
            float t = 0, lungeAt = 0, calm = 0;
            while (t < 12 && calm < 2.5f)
            {
                if (sp.Interrupted) break;
                V2 at; bool th = SacThreat(sac, 110, out at);
                calm = th ? 0 : calm + g.Dt;
                if (th)
                {
                    sp.HasFocus = true; sp.Focus = at; sp.Display = true;
                    if (g.Time > lungeAt && V2.Dist(at, sp.Pos) < 80 * sp.S) { lungeAt = g.Time + M.R(0.8f, 1.4f); sp.LungeT = 0.25f; }
                }
                else { sp.Display = false; sp.Focus = sac.P; }
                t += g.Dt; yield return null;
            }
            sp.Display = false; sp.HasFocus = false;
            if (calm >= 2.5f) { g.Think("that's better", 2); M.Log("BROOD: the sac is safe again"); }
        }
    }
}
