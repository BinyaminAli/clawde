// Individual life: defence against looming threats (the mouse cursor), prey remains, silk recycling and web renewal.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using SpiderShared;

namespace DeskSpider
{
    class Husk
    {
        public V2 P, Vel; public float T, Ang, Spin; public bool Landed, Bundle; public string Kind;
    }

    partial class Game
    {
        public V2 CursorPos { get { return fakeLoomT > 0 ? fakeC : tickleT > 0 ? tickleC + tickleDir * (float)Math.Sin(Time * 9) * 5 : cursor; } }
        public V2 CursorVel { get { return fakeLoomT > 0 ? fakeV : tickleT > 0 ? tickleDir * (float)Math.Cos(Time * 9) * 45 : cursorVel; } }
        float tickleT; V2 tickleC, tickleDir;
        public float Gossamer; public V2 BalloonDir;
        void DrawGossamer(uint sh)
        {
            // fine threads streaming up and downwind from the spinnerets
            V2 o = Sp.Pos;
            for (int k = 0; k < 5; k++)
            {
                V2 d = new V2(BalloonDir.X * (0.6f + 0.25f * k), -1).Norm();
                float len = Gossamer * (70 + 28 * k); V2 perp = d.Right(), prev = o;
                for (int i = 1; i <= 8; i++)
                {
                    float s = i / 8f;
                    V2 q = o + d * (len * s) + perp * ((float)Math.Sin(s * 5 + Time * (3 + k) + k) * 4 * s);

                    Cv.Line(prev, q, cDrag, sh); prev = q;
                }
            }
        }
        // debug: loom_<name>.flag swoops a phantom cursor at the spider
        float fakeLoomT, loomCheckT, carryT; V2 fakeC, fakeV, carryFrom, carryTo;
        void FakeLoom(float dt)
        {
            if (fakeLoomT > 0) { fakeLoomT -= dt; fakeC += fakeV * dt; }
            if (tickleT > 0) tickleT -= dt;
            if (carryT > 0)
            {
                carryT -= dt; Sp.GrabTarget = V2.Lerp(carryTo, carryFrom, Math.Max(0, carryT / 1.5f));
                if (carryT <= 0 && Sp.Mode == SMode.Grab) { Sp.Release(new V2(0, 0)); DisplacedT = Time; }
            }
            loomCheckT -= dt; if (loomCheckT > 0 || !Debug) return; loomCheckT = 1;
            string bf = System.IO.Path.Combine(BaseDir, "build_" + Name + ".flag");
            if (System.IO.File.Exists(bf)) { try { System.IO.File.Delete(bf); } catch { } M.Log("debug: menu 'Build a web now'"); Br.ForceBuild = true; Br.Restart(); }
            string tf = System.IO.Path.Combine(BaseDir, "tickle_" + Name + ".flag");
            if (System.IO.File.Exists(tf) && Br.MyWeb != null)
            {
                try { System.IO.File.Delete(tf); } catch { }
                var cand = new List<Spring>(); foreach (var s in Br.MyWeb.Springs) if (s.Active && s.Kind == 2) cand.Add(s);
                if (cand.Count > 0) { var s = cand[M.Rng.Next(cand.Count)]; tickleC = V2.Lerp(s.A.P, s.B.P, 0.5f); tickleDir = (s.B.P - s.A.P).Norm(); tickleT = 4; M.Log("debug: phantom cursor rubbing the web"); }
            }
            string blf = System.IO.Path.Combine(BaseDir, "balloon_" + Name + ".flag");
            if (System.IO.File.Exists(blf)) { try { System.IO.File.Delete(blf); } catch { } M.Log("debug: go ballooning"); if (Br.MyWeb != null) { Abandon(Br.MyWeb); } Br.ForceBalloon = true; Br.Restart(); }
            string mtf = System.IO.Path.Combine(BaseDir, "mate_" + Name + ".flag");
            if (System.IO.File.Exists(mtf)) { try { System.IO.File.Delete(mtf); } catch { } SacsLeft = 2; Gravid = 1; M.Log("debug: mated and full of eggs"); }
            string htf = System.IO.Path.Combine(BaseDir, "hatch_" + Name + ".flag");
            if (System.IO.File.Exists(htf)) { try { System.IO.File.Delete(htf); } catch { } foreach (var s in Sacs) if (!s.Hatched && s.Build >= 1) s.T = s.HatchT; M.Log("debug: hatch now"); }
            string mlf = System.IO.Path.Combine(BaseDir, "male_" + Name + ".flag");
            if (System.IO.File.Exists(mlf)) { try { System.IO.File.Delete(mlf); } catch { } M.Log("debug: send a male"); InviteMate(); }
            string kf = System.IO.Path.Combine(BaseDir, "carry_" + Name + ".flag");
            if (System.IO.File.Exists(kf) && carryT <= 0)
            {
                // debug: pick the spider up and carry it ~900 px away, like a user drag
                try { System.IO.File.Delete(kf); } catch { }
                carryFrom = Sp.Pos; carryTo = new V2(Sp.Pos.X > World.V.L + (World.V.R - World.V.L) / 2 ? Sp.Pos.X - 900 : Sp.Pos.X + 900, World.V.T + 400);
                carryT = 1.5f; Sp.GrabTarget = Sp.Pos; Sp.StartGrab(); M.Log("debug: carried off");
            }
            string skf = System.IO.Path.Combine(BaseDir, "cutskin_" + Name + ".flag");
            if (System.IO.File.Exists(skf)) { try { System.IO.File.Delete(skf); } catch { } foreach (var e in Skins) e.Cut(); M.Log("debug: cut the skins loose"); }
            string mf = System.IO.Path.Combine(BaseDir, "moult_" + Name + ".flag");
            if (System.IO.File.Exists(mf)) { try { System.IO.File.Delete(mf); } catch { } if (Stage < AdultStage) { Growth = 1; M.Log("debug: ready to moult"); } }
            string cf = System.IO.Path.Combine(BaseDir, "cut_" + Name + ".flag");
            string ff = System.IO.Path.Combine(BaseDir, "cutframe_" + Name + ".flag");
            bool frameOnly = System.IO.File.Exists(ff);
            if (frameOnly) { try { System.IO.File.Delete(ff); } catch { } }
            if ((frameOnly || System.IO.File.Exists(cf)) && Br.MyWeb != null)
            {
                // debug: snap a structural strand, like a user dragging through the web
                try { System.IO.File.Delete(cf); } catch { }
                var cands = new List<Spring>(); foreach (var s in Br.MyWeb.Springs) if (s.Active && (frameOnly ? s.Kind == 0 : s.Kind <= 1)) cands.Add(s);
                if (cands.Count > 0) { var s = cands[M.Rng.Next(cands.Count)]; Break(s); M.Log("debug: cut a " + (s.Kind == 0 ? "frame" : "radial") + " strand"); }
            }
            string fl = System.IO.Path.Combine(BaseDir, "loom_" + Name + ".flag");
            if (!System.IO.File.Exists(fl)) return;
            try { System.IO.File.Delete(fl); } catch { }
            V2 dir = V2.FromAngle(M.R(0, 6.28f));
            fakeC = Sp.Pos + dir * 150; fakeV = -dir * 900; fakeLoomT = 0.15f;
            M.Log("debug: phantom cursor swoop");
        }
        public bool MouseBusy { get { return dragSpider || dragNode != null || LDown(); } }
        public float DisplacedT = -999;

        // ---------------- prey remains: sucked-dry husks are cut loose and dropped; wrapped bundles fall when their strand goes
        public List<Husk> Husks = new List<Husk>();

        public void DropHusk(V2 p, string kind, bool bundle)
        {
            var h = new Husk(); h.P = p; h.Kind = kind; h.Bundle = bundle;
            h.Vel = new V2(M.R(-25, 25), M.R(-20, 10)); h.Ang = M.R(0, 6.28f); h.Spin = M.R(-6, 6);
            Husks.Add(h);
            if (Husks.Count > 24) Husks.RemoveAt(0);
        }

        void UpdateHusks(float dt)
        {
            FakeLoom(dt); NotePrey(dt); DecayAbandoned(dt);
            // fishing time only counts while the weather lets insects fly
            var mw = Br.MyWeb; if (mw != null && mw.Complete && Rain < 0.1f) mw.Idle += dt;
            for (int i = Husks.Count - 1; i >= 0; i--)
            {
                var h = Husks[i]; h.T += dt;
                if (!h.Landed)
                {
                    h.Vel.Y += 700 * dt; h.Vel *= (1 - 1.8f * dt);           // light and papery: lots of drag
                    h.Vel.X += (float)Math.Sin(h.T * 5 + h.Ang) * 40 * dt;   // flutters as it falls
                    V2 prev = h.P; h.P += h.Vel * dt; h.Ang += h.Spin * dt;
                    foreach (var s in World.Segs)
                    {
                        if (!s.Hz || s.N.Y > -0.5f || h.P.X < s.A || h.P.X > s.B || UnderTaskbar(s)) continue;
                        if (prev.Y <= s.C - 1 && h.P.Y > s.C - 1.5f) { h.P.Y = s.C - 1.5f; h.Landed = true; break; }
                    }
                    if (!h.Landed)                                                // or on top of the taskbar
                        foreach (var w in World.Wins)
                            if (w.Cls != null && w.Cls.EndsWith("TrayWnd") && h.P.X >= w.R.L && h.P.X <= w.R.R && prev.Y <= w.R.T - 1 && h.P.Y > w.R.T - 1.5f) { h.P.Y = w.R.T - 1.5f; h.Landed = true; break; }
                    if (h.P.Y > World.V.B + 20) h.T = 999;
                }
                if (h.T > 90) Husks.RemoveAt(i);
            }
        }

        void DrawHusks()
        {
            float s = Math.Max(1f, Scale * 0.85f);
            foreach (var h in Husks)
            {
                int a = h.T > 75 ? (int)(255 * (90 - h.T) / 15) : 255; if (a <= 0) continue;
                V2 d = V2.FromAngle(h.Ang), r = d.Right();
                if (h.Bundle)
                {
                    uint c = Canvas.Col(a * 3 / 4, 225, 225, 230);
                    Cv.Ellipse(h.P, d, r, 4.5f * s, 3f * s, 10, c, 0);
                    Cv.Line(h.P - d * (3 * s), h.P + d * (3 * s), c, 0);
                }
                else
                {
                    uint c = Canvas.Col(a * 2 / 3, 140, 120, 95);                // dried, hollow exoskeleton
                    Cv.Ellipse(h.P, d, r, (h.Kind == "moth" ? 3f : 2.2f) * s, 1.3f * s, 8, c, 0);
                    Cv.Line(h.P, h.P + (r * 1.2f - d * 0.5f) * (3 * s), c, 0);   // crumpled wing
                    if (h.Kind == "moth") Cv.Line(h.P, h.P - (r * 1.2f + d * 0.5f) * (3 * s), c, 0);
                }
            }
        }

        // ---------------- silk recycling: eating a strand returns part of its protein (hub-verified)
        public float LastOwnBreakT = -999; bool eatingSilk;
        public void EatSilk(Spring s)
        {
            if (!s.Active) return;
            RefundSilk(s);                                   // most of the protein goes back into the glands
            eatingSilk = true; Break(s); eatingSilk = false;
            if (Online && s.W.NetId != null)
                Send(new Dictionary<string, object> { { "type", "silk_eaten" }, { "web", s.W.NetId }, { "springs", new int[] { s.Id } } });
            else if (!Online) Energy = Math.Min((float)Rules.MaxEnergy, Energy + V2.Dist(s.A.P, s.B.P) * (float)(Rules.SilkEnergyPerPx * Rules.SilkRecycle));
        }

        // ---------------- web flexing: a startled orb weaver shakes its web so hard it blurs
        public void FlexWeb(Web w, V2 dir, float amp)
        {
            if (w == null || w.Hub == null) return;
            w.Asleep = false;
            foreach (var n in w.Nodes)
            {
                if (!n.Active || n.Pinned || n.Held) continue;
                float d = V2.Dist(n.P, w.Hub.P); if (d > 70) continue;
                n.P += dir * (amp * (1 - d / 70));
            }
        }

        // a local pluck: threads within r of a point are flicked sideways, and the verlet carries the shiver outward;
        // the hub feels a faint echo of it
        public void PluckAt(Web w, V2 at, V2 dir, float amp, float r)
        {
            if (w == null) return;
            foreach (var n in w.Nodes)
            {
                if (!n.Active || n.Pinned || n.Held) continue;
                float d = V2.Dist(n.P, at); if (d > r) continue;
                n.P += dir * (amp * (1 - d / r));
            }
            FlexWeb(w, dir, amp * 0.18f);
        }

        // ---------------- site memory: places that gave nothing are avoided for a while
        class Avoid { public V2 P; public float Until; }
        List<Avoid> avoids = new List<Avoid>();
        float exploreUntil = -1;
        public void AvoidSite(V2 p, float secs) { var a = new Avoid(); a.P = p; a.Until = Time + secs; avoids.Add(a); avoids.RemoveAll(x => x.Until < Time); }
        public void Explore(float secs) { exploreUntil = Time + secs; }
        // the home range: centred on where it has lived, drifting toward each new web, wider for a spider that wanders
        V2 homeC; float homeR;
        public void SetHome(V2 p)
        {
            if (homeR <= 0) { homeC = p; homeR = 450 + 500 * Restless; return; }
            float d = V2.Dist(p, homeC);
            homeC = V2.Lerp(homeC, p, d > homeR ? 0.6f : 0.3f);
            if (d > homeR) M.Log("HOME: its range moves with it (" + (int)d + "px from the old centre)");
        }
        public void HomeSave(Dictionary<string, object> d) { if (homeR > 0) d["home"] = new object[] { Math.Round(homeC.X), Math.Round(homeC.Y), Math.Round(homeR) }; }
        public void HomeLoad(Dictionary<string, object> d)
        {
            var a = J.A(J.Get(d, "home")); if (a == null || a.Length < 3) return;
            homeC = new V2((float)J.Num(a[0], 0), (float)J.Num(a[1], 0)); homeR = (float)J.Num(a[2], 0);
        }
        public bool Exploring { get { return Time < exploreUntil; } }

        // An abandoned web isn't magicked away: it hangs there, collecting dust and tearing bit by bit.
        public void Abandon(Web w)
        {
            if (w == null || w.Dragline) return;
            if (Br.MyWeb == w && !w.Abandoned) NoteWebOutcome(w);
            w.Abandoned = true; w.Building = false;
            if (Br.MyWeb == w) Br.MyWeb = null;
        }
        void DecayAbandoned(float dt)
        {
            foreach (var w in Webs)
            {
                if (!w.Abandoned) continue;
                w.DecayT -= dt; if (w.DecayT > 0) continue;
                w.DecayT = M.R(3, 9);
                var live = new List<Spring>(); foreach (var s in w.Springs) if (s.Active) live.Add(s);
                if (live.Count > 0) Break(live[M.Rng.Next(live.Count)]);
            }
        }
        float SiteFactor(V2 hub)
        {
            float f = 1f;
            foreach (var a in avoids) if (Time < a.Until && V2.Dist(hub, a.P) < 260) f *= 0.03f;
            // restless: a new place far away appeals more than one nearby (cancels the usual preference for short trips)
            if (Time < exploreUntil) { float d = V2.Dist(Sp.Pos, hub); f *= (1 + d / 900) * (1 + d / 900); }
            // prefer flight paths: places where flying prey has been seen recently
            int n = 0; foreach (var p in preyMap) if (V2.Dist(p.P, hub) < 250) n++;
            // its home range: once it has one, it settles within it unless it's set on moving away
            if (homeR > 0 && Time >= exploreUntil) { float dh = V2.Dist(hub, homeC); f *= dh < homeR ? 1.25f : Math.Max(0.45f, 1 - (dh - homeR) / 1500f); }
            return f * (1 + Math.Min(1.5f, n * 0.12f)) * PlaceScore(hub);   // and what it remembers of the place
        }

        // ---------------- prey map: where flying insects have been seen (only what the spider actually sensed)
        class Sighting { public V2 P; public float T; public bool Miss; }     // Miss: it flew past its own web, uncaught
        List<Sighting> preyMap = new List<Sighting>();
        float preyNoteT;
        void NotePrey(float dt)
        {
            preyNoteT -= dt; if (preyNoteT > 0) return; preyNoteT = 2;
            var mw = Br != null ? Br.MyWeb : null; float mr = mw != null && mw.Hub != null ? mw.Extent() + 150 : 0;
            Action<V2> see = p => { var s = new Sighting(); s.P = p; s.T = Time; s.Miss = mr > 0 && V2.Dist(p, mw.Hub.P) < mr; preyMap.Add(s); };
            foreach (var pf in SeenFlies.Values)
                if (pf.State == "free" && Time - pf.T < 1) see(pf.Pos);
            if (!Online) foreach (var f in Flies) if (!f.Dead && f.Sp == null && !f.Carried && V2.Dist(f.P, Sp.Pos) < SightRange * 1.5f) see(f.P);
            preyMap.RemoveAll(x => Time - x.T > 1800);
            if (preyMap.Count > 300) preyMap.RemoveRange(0, preyMap.Count - 300);
        }

        // Hungry spiders invest in bigger capture areas; sated ones build small; starving ones can't afford the silk.
        float WebSizeFactor()
        {
            float k = IsHouse ? 1.6f : IsCellar ? 1.8f : 1f;     // sheet and tangle weavers take over a much bigger space
            if (Energy < 25) return 0.7f * k;
            if (Energy < 70) return 1.15f * k;
            if (Energy > 88) return 0.8f * k;
            return k;
        }

        public Fly CaughtFresh(Web w)
        {
            foreach (var f in Flies) if (!f.Dead && !f.Taken && !f.Wrapped && !f.Ignored && f.Sp != null && f.Sp.W == w) return f;   // (not prey it has already decided to leave)
            return null;
        }
    }

    partial class Brain
    {
        float startle = 1f, startleCd, flinchCd;

        int Larder(Web w) { int n = 0; foreach (var f in g.Flies) if (!f.Dead && f.Wrapped && !f.Taken && f.Sp != null && f.Sp.W == w) n++; return n; }

        // A fast-approaching object (the mouse cursor) is a looming predator. Spiders feel the air it pushes and see the
        // shadow grow; repeated harmless passes habituate them.
        // ---------------- curiosity: a slow cursor rubbing the silk feels like struggling prey
        float buzz, buzzSt, investigateCd, falseAlarms; Spring buzzS;
        static readonly HashSet<string> calmStates = new HashSet<string> { "hub", "pluck", "patrol", "groom", "day-retreat", "twitch", "turn" };
        void Feel(float dt)
        {
            var w = MyWeb;
            falseAlarms = Math.Max(0, falseAlarms - dt / 150f);
            PluckFood = Math.Max(0, PluckFood - dt / 1800f);       // an association that isn't kept up fades   // fooled too often, it stops taking the bait for a while
            if (w == null || !w.Complete || g.MouseBusy || Prio >= 2 || BuildingWeb != null || !calmStates.Contains(State)) { buzz = Math.Max(0, buzz - dt); return; }
            V2 c = g.CursorPos; float speed = g.CursorVel.Len;
            Spring hit = null; float hs = 0, best = 7;
            if (speed > 8 && speed < 600)
                foreach (var s in w.Springs)
                {
                    if (!s.Active || s.Broken || s.Kind == 3) continue;
                    float t; float d = M.SegDist(c, s.A.P, s.B.P, out t);
                    if (d < best) { best = d; hit = s; hs = t; }
                }
            if (hit != null) { buzz += dt; buzzS = hit; buzzSt = hs; }
            else buzz = Math.Max(0, buzz - dt * 0.5f);
            if (buzz < 0.35f + 0.5f * falseAlarms || g.Time < investigateCd) return;
            buzz = 0; investigateCd = g.Time + 6 + 10 * falseAlarms;
            if (falseAlarms > 2.5f) { sp.HasFocus = true; sp.Focus = V2.Lerp(buzzS.A.P, buzzS.B.P, buzzSt); M.Log("ignoring the buzz, it has been fooled before"); return; }
            Cleanup(); stack.Clear(); waiting = false;
            stack.Push(Wrap(Investigate(buzzS, buzzSt), 1, "curious"));
        }

        // the user plucked a thread: to a spider that is exactly what a struggling insect feels like
        public float PluckFood; float lastPluckT = -99;
        // Something got caught in its web: if you'd plucked it just before, it links the two. Plucks that keep being
        // followed by food stop being false alarms - it comes running instead of learning to ignore you.
        public void NoteCatch()
        {
            if (g.Time - lastPluckT > 25) return;
            lastPluckT = -99; float was = PluckFood;
            PluckFood = Math.Min(5, PluckFood + 1); falseAlarms = Math.Max(0, falseAlarms - 1.5f);
            if (was < 1.5f && PluckFood >= 1.5f) M.Log("LEARN: a pluck, then food - it has started to come when you pluck the web");
            else M.Log("LEARN: a pluck, then food (" + PluckFood.ToString("0.0") + ")");
        }
        public void Plucked(Spring s, float st)
        {
            if (s == null || s.W != MyWeb || Prio >= 2 || !calmStates.Contains(State)) return;
            lastPluckT = g.Time;
            if (g.Time < investigateCd && PluckFood < 1.5f) return;
            if (PluckFood >= 1.5f) M.Log("felt the pluck - last time that meant food");
            else if (falseAlarms > 2.5f) { sp.HasFocus = true; sp.Focus = V2.Lerp(s.A.P, s.B.P, st); M.Log("felt the pluck but has learned it is nothing"); return; }
            investigateCd = g.Time + 4 + 6 * falseAlarms;
            Cleanup(); stack.Clear(); waiting = false;
            stack.Push(Wrap(Investigate(s, st), 1, "curious"));
        }
        float investigateEndT = -99; float shakeCd;

        IEnumerator Investigate(Spring s, float st)
        {
            State = "investigate";
            var w = MyWeb; if (w == null) yield break;
            V2 p = V2.Lerp(s.A.P, s.B.P, st);
            M.Log("felt something buzzing on the web, turning to it");
            sp.HasFocus = true; sp.Focus = p;
            yield return Wait(M.R(0.3f, 0.8f));
            // a probe first: pluck the line and feel for an answer
            float pt = 0; int sg = 1;
            while (pt < 0.4f) { if (sp.Interrupted) { sp.Wiggle = false; sp.HasFocus = false; yield break; } sp.Wiggle = true; sg = -sg; g.FlexWeb(w, sp.U, sg * 0.5f); pt += g.Dt; yield return null; }
            sp.Wiggle = false;
            bool still = V2.Dist(g.CursorPos, p) < 30 && g.CursorVel.Len > 5;
            if (!s.Active || (!still && M.Chance(0.5f))) { M.Log("it went quiet, settling back"); sp.HasFocus = false; yield break; }
            Node n = V2.Dist(sp.Pos, s.A.P) < V2.Dist(sp.Pos, s.B.P) ? s.A : s.B;
            yield return GoNode(n, 45);
            if (!goOk || sp.Interrupted || !s.Active) { sp.HasFocus = false; yield break; }
            var wp = new Waypoint(); wp.Sp = s; wp.H = 0;
            float len = Math.Max(1, V2.Dist(s.A.P, s.B.P)), back = 12 * sp.S / len;
            wp.St = n == s.A ? Math.Max(0, st - back) : Math.Min(1, st + back);
            wp.P = V2.Lerp(s.A.P, s.B.P, wp.St);
            yield return Straight(Two(Waypoint.OnNode(n), wp), 35);   // creeping, not rushing
            if (sp.Interrupted) { sp.HasFocus = false; yield break; }
            sp.HasFocus = true; sp.Focus = p;
            yield return Wait(M.R(0.4f, 1.2f));
            investigateEndT = g.Time;
            if (V2.Dist(g.CursorPos, sp.Pos) < 30 + 12 * sp.S) { sp.LungeT = 0.25f; falseAlarms += 1 / (1 + PluckFood); M.Log("lunged at the buzz, nothing to bite"); yield return Wait(0.6f); }
            else { falseAlarms += 0.5f / (1 + PluckFood); M.Log("nothing there"); }
            sp.HasFocus = false;
            yield return Wait(M.R(0.5f, 1.5f));
        }

        bool Loom(float dt)
        {
            startle = Math.Min(1f, startle + dt / 90f);
            if (Moulting) return true;                       // half out of its old skin it cannot run: it just has to sit it out
            if (g.MouseBusy || sp.Mode != SMode.Walk) return false;
            V2 c = g.CursorPos, v = g.CursorVel;
            float d = V2.Dist(c, sp.Pos);
            // only the house spider is truly skittish about the pointer (the scurry and the dead stop); a jumper
            // finds it fascinating, and the web spiders just flinch when it brushes right past
            if (g.IsJumper) return false;
            float closing = V2.Dot(v, (sp.Pos - c).Norm());
            // anything brushing past right next to it always gets a flinch, whatever it is doing
            // while it is checking out a buzz (and just after) the pointer is "prey": only a real swipe scares it
            bool curious = State == "investigate" || g.Time - investigateEndT < 4;
            if (d < 35 && v.Len > (curious ? 1200 : 600) * (1 + g.Trust) && g.Time > flinchCd) { flinchCd = g.Time + 2f; sp.Flinch = 0.25f; }
            if (Prio >= 4 || g.Time < startleCd) return false;
            if (!g.IsHouse) return false;
            if (curious && v.Len < 1400) return false;
            if (d > (40 + 90 * startle) * (1 - 0.5f * g.Trust) * (1.4f - 0.8f * g.Bold)) return false;   // a trusted pointer has to come much closer                     // only a real lunge at it counts, not ordinary mouse traffic
            if (closing < (550 + (1 - startle) * 600) * (1 + g.Trust) * (0.7f + 0.6f * g.Bold)) return false;
            startleCd = g.Time + 4f;
            g.Betrayed(0.08f, "lunged at");
            if (BuildingWeb != null)
            {
                // mid-construction: it stops dead, holds still, then carries on
                sp.PauseT = M.R(1.5f, 3.5f); sp.Flinch = 0.3f; startle = Math.Max(0.2f, startle * 0.65f);
                M.Log("STARTLE: stops dead mid-build");
                return false;
            }
            bool onSilk = sp.Rest != null && (sp.Rest.Nd != null || sp.Rest.Sp != null);
            IEnumerator beh; string mood;
            if (onSilk && MyWeb != null && g.IsCellar && d < 140) { beh = Whirl(); mood = "whirl"; }
            else if (g.IsHouse && MyWeb != null && Usable(MyWeb) && V2.Dist(sp.Pos, MyWeb.Hub.P) < 400) { beh = Bolt(MyWeb); mood = "bolt"; }
            else if (onSilk && MyWeb != null && State == "hub")
            {
                if (d < 70) { beh = DropAway(); mood = "drop"; }
                else { beh = Shake(MyWeb, c); mood = "web-flex"; }
            }
            else if (onSilk) { beh = DropAway(); mood = "drop"; }
            else if (d < 90) { beh = Flee(c); mood = "flee"; }
            else { beh = Still(M.R(1f, 2.5f)); mood = "freeze"; }
            startle = Math.Max(0.3f, startle * 0.8f);
            Cleanup(); stack.Clear(); waiting = false;
            stack.Push(Wrap(beh, 4, mood));
            M.Log("STARTLE " + mood + ": cursor " + (int)d + "px closing at " + (int)closing + "px/s (sensitivity " + startle.ToString("0.00") + ")");
            return true;
        }

        // a cellar spider's answer to danger: whirl round and round on its legs so fast it becomes a blur
        IEnumerator Whirl()
        {
            State = "whirl";
            float dur = M.R(2.5f, 5f); sp.WhirlT = dur;
            float t = 0;
            while (t < dur) { if (sp.Interrupted) { sp.WhirlT = 0; yield break; } if (MyWeb != null && M.Chance(g.Dt * 6)) g.FlexWeb(MyWeb, sp.U, 0.4f); t += g.Dt; yield return null; }
            sp.WhirlT = 0;
        }

        // a house spider doesn't drop on a line: it sprints back into the mouth of its funnel and freezes there
        IEnumerator Bolt(Web w)
        {
            State = "bolt";
            if (V2.Dist(sp.Pos, w.Hub.P) > 12 * sp.S) { yield return GoNode(w.Hub, 260); if (sp.Interrupted) yield break; }
            State = "hide";
            yield return Still(M.R(2f, 5f));
        }

        IEnumerator Shake(Web w, V2 from)
        {
            State = "web-flex";
            V2 dir = (sp.Pos - from).Norm(); if (dir.Len2 < 0.5f) dir = new V2(0, 1);
            float t = 0, dur = M.R(1.2f, 2.4f), tick = 0; int sign = 1;
            while (t < dur)
            {
                if (sp.Interrupted || !Usable(w)) yield break;
                tick -= g.Dt;
                if (tick <= 0) { tick = 0.055f; sign = -sign; g.FlexWeb(w, dir, sign * 3.5f * (1 - t / dur * 0.6f)); }
                t += g.Dt; yield return null;
            }
            yield return Still(M.R(1, 2.5f));
        }

        // Let go and drop on a safety line, hang motionless, then carry on (the rope brings it back up).
        IEnumerator DropAway()
        {
            State = "drop";
            if (sp.Mode == SMode.Walk) sp.StartFall(true);       // lets go: a short drop on the safety line
            sp.Limp = true;                                         // hangs dead still, legs drawn in
            float t = 0, hang = M.R(3, 7);
            while (t < hang && sp.Mode != SMode.Walk) { if (sp.Interrupted) { sp.Limp = false; yield break; } t += g.Dt; yield return null; }
            sp.Limp = false; sp.ClimbBack = true;                   // then hauls itself back up the line
            t = 0; while (sp.Mode != SMode.Walk && t < 25) { if (sp.Interrupted) break; t += g.Dt; yield return null; }
            sp.ClimbBack = false;
        }

        IEnumerator Flee(V2 from)
        {
            State = "flee";
            var s = g.NearestSeg(sp.Pos, 14);
            if (s == null || s.Len < 40) { yield return Still(2); yield break; }
            float a = s.Along(sp.Pos), dir = a >= s.Along(from) ? 1 : -1;
            float target = a + dir * M.R(140, 260);
            if (target < s.A + 10 || target > s.B - 10) target = a - dir * M.R(140, 260);   // cornered: dash past
            target = M.Clamp(target, s.A + 10, s.B - 10);
            yield return GoSurf(s, target, 230);
            yield return Still(M.R(2, 5));
        }

        IEnumerator Still(float secs)
        {
            Halt(); sp.Frozen = true;
            float t = 0; while (t < secs) { if (sp.Interrupted) { sp.Frozen = false; yield break; } t += g.Dt; yield return null; }
            sp.Frozen = false;
        }

        // ---------------- web upkeep
        // How far the anchor points have moved with their windows since the web was finished.
        public V2 Shift(Web w)
        {
            V2 sum = new V2(0, 0); int n = 0;
            foreach (var v in w.Verts) if (v.Pinned && v.HasHome) { sum += v.P - v.Home; n++; }
            return n > 0 ? sum / n : new V2(0, 0);
        }
        bool InPlace(Node n, V2 sh, float tol) { return n.Pinned || !n.HasHome || V2.Dist(n.P, n.Home + sh) < tol; }
        bool Good(Node n, HashSet<Node> anch, V2 sh) { return (n.Active || n.Pinned) && anch.Contains(n) && InPlace(n, sh, 22); }
        bool Gone(Node n) { return !n.Active && !n.Pinned && !n.Held && n.HasHome; }

        float Displaced(Web w)
        {
            if (!w.Complete) return 0;
            V2 sh = Shift(w); int tot = 0, bad = 0;
            foreach (var n in w.Nodes) if (n.Active && !n.Pinned && n.HasHome) { tot++; if (!InPlace(n, sh, 30)) bad++; }
            return tot == 0 ? 0 : bad / (float)tot;
        }

        // A strand with a free, dangling end: the remains of a break.
        Spring FindLoose(Web w, out Node tip)
        {
            tip = null;
            if (!w.Complete) return null;
            foreach (var s in w.Springs)
            {
                if (!s.Active || s.Kind == 3) continue;
                foreach (var e in new Node[] { s.A, s.B })
                    if (e.Deg == 1 && !e.Pinned && !e.Held && e != w.Hub && g.Time - e.RestoredT > 90) { tip = e; return s; }
            }
            return null;
        }

        // Real spiders don't tie broken ends back in: they gather up the loose threads (and eat them) before re-spinning.
        IEnumerator CleanLoose(Web w)
        {
            State = "clean-up";
            int eaten = 0;
            for (int k = 0; k < 60; k++)
            {
                Node tip; var s = FindLoose(w, out tip);
                if (s == null) break;
                Node root = s.A == tip ? s.B : s.A;
                yield return GoNode(root, 80);
                if (sp.Interrupted) yield break;
                if (!goOk) break;
                sp.HasFocus = true; sp.Focus = tip.P; sp.Wiggle = true;
                yield return Wait(0.3f);
                sp.Wiggle = false; sp.HasFocus = false;
                if (!s.Active) continue;
                g.EatSilk(s); eaten++;
                g.RebuildActiveNow();
            }
            if (eaten > 0) M.Log("gathered up " + eaten + " loose strands");
        }

        // ---------------- web economics
        float Tattered(Web w)
        {
            if (w.Spiral.Count == 0) return 0;
            int b = 0; foreach (var s in w.Spiral) if (s.Broken) b++;
            return b / (float)w.Spiral.Count;
        }

        // Should the current web be taken down? Returns a reason or null.
        string RenewReason(Web w)
        {
            if (!w.Complete || w.BuiltT < 0) return null;
            string fl = Path.Combine(Game.BaseDir, "renew_" + g.Name + ".flag");
            if (g.Debug && File.Exists(fl)) { try { File.Delete(fl); } catch { } return "renewal requested (debug)"; }
            float since = w.Idle;
            float patience = (360 + 90 * Math.Min(6, w.Catches)) * (0.5f + 0.5f * g.Energy / 100f);   // productive sites earn patience; hunger erodes it
            if (since > patience && g.Energy < 85) { g.AvoidSite(w.Hub.P, 1800); return "nothing caught here for " + (int)(since / 60) + " min, moving on"; }
            // a grown sheet is a lifetime's work: it is mended, tightened and added to, never replaced wholesale
            if (w.Grows)
            {
                if (Displaced(w) > 0.6f) return "the sheet is wrecked beyond mending, starting again";
                if (w.Age > w.Tenure * 4 * (1.5f - g.Restless) && g.Energy > 35 && w.Catches < 3)
                {
                    g.AvoidSite(w.Hub.P, 5400); g.Explore(600);
                    return "this sheet has caught too little in " + (int)(w.Age / 60) + " min, off to find somewhere better";
                }
                return null;
            }
            if (Displaced(w) > 0.25f) return "web is wrecked, taking it down to rebuild";
            // Orb weavers don't bolt new rings onto a finished orb: they eat it and spin a new one, and a spider that's
            // been catching well spins the next one bigger. So a web that's paying its way, once it's stood a while and
            // there's silk and appetite for it, is outgrown: taken down (its success raises the spider's aspiration)
            // and respun larger - usually right here, where the hunting was good.
            float hrs = Math.Max(0.05f, w.Age / 3600f), rate = w.Catches / hrs;
            float want = 200 * g.Ambition() * (rate > 3 ? 1.25f : 1.08f);
            if (w.Age > 240 * (1.6f - g.Restless) && want > 1.6f * w.Extent() && g.Silk > g.SilkCap * 0.45f && g.Energy > 15)
            {
                if (w.Catches >= 2 && rate > 1) return "this web has done well (" + w.Catches + " caught); taking it down to spin a bigger one";
                // hungry orb weavers invest in a bigger capture area (well documented); a small web and an empty belly say respin it
                if (g.Hunger > 0.5f && w.Age > 480 * (1.6f - g.Restless)) return "hungry, and this web is small; respinning it bigger";
            }
            if (w.Age > w.Tenure * (1.5f - g.Restless) && g.Energy > 35)
            {
                g.AvoidSite(w.Hub.P, 5400); g.Explore(600);
                return "restless after " + (int)(w.Age / 60) + " min here, off to explore somewhere new";
            }
            if (Tattered(w) > 0.65f - 0.3f * g.Tidy) return "web is more patch than web, renewing it";
            if ((w.Age > 4 * 3600 || w.Wear > 0.65f - 0.3f * g.Tidy) && g.Hour >= 17.5f && g.Hour < 22) return "evening: replacing yesterday's web (silk " + (int)((1 - w.Wear) * 100) + "% fresh)";
            if (w.Wear > 0.92f) return "the silk has lost its stick, building fresh";
            return null;
        }

        // Orb weavers eat their old web: spiral first, from the hub outwards, then reel in the scaffolding from a solid perch.
        IEnumerator TakeDown(Web w)
        {
            State = "take-down";
            // finish the larder first: nothing stored in this web goes to waste
            for (int k = 0; k < 4; k++)
            {
                Fly st = null;
                foreach (var f in g.Flies) if (!f.Dead && !f.Taken && f.Wrapped && f.Sp != null && f.Sp.W == w) { st = f; break; }
                if (st == null) break;
                yield return Hunt(st);
                if (sp.Interrupted) yield break;
                State = "take-down";
            }
            yield return GoNode(w.Hub, 70);
            if (goOk)
            {
                Node cur = w.Hub; int eaten = 0;
                for (int i = w.Spiral.Count - 1; i >= 0; i--)
                {
                    var s = w.Spiral[i]; if (!s.Active) continue;
                    if (sp.Interrupted) yield break;
                    if (cur != s.B)
                    {
                        yield return GoNode(s.B, 85);
                        if (sp.Interrupted) yield break;
                        if (!goOk) { g.EatSilk(s); continue; }
                    }
                    sp.HasFocus = true; sp.Focus = s.A.P;
                    yield return Straight(Two(Waypoint.OnNode(s.B), Waypoint.OnNode(s.A)), 75);
                    if (sp.Interrupted) yield break;
                    g.EatSilk(s); eaten++; cur = s.A;
                }
                sp.HasFocus = false;
                foreach (var s in w.Springs) if (s.Active && s.Kind == 2) g.EatSilk(s);   // repair patches
                // walk out to a vertex on a solid surface and reel the rest in from there
                Node perch = null; float bd = float.MaxValue;
                foreach (var v in w.Verts) if (v.Pinned && V2.Dist(v.P, sp.Pos) < bd) { bd = V2.Dist(v.P, sp.Pos); perch = v; }
                if (perch != null) yield return GoNode(perch, 80);
                M.Log("ate " + eaten + " spiral strands, reeling in the scaffolding");
            }
            var rest = new List<Spring>(); foreach (var s in w.Springs) if (s.Active) rest.Add(s);
            rest.Sort((x, y) => V2.Dist(y.A.P, sp.Pos).CompareTo(V2.Dist(x.A.P, sp.Pos)));   // farthest first
            sp.Wiggle = true; sp.HasFocus = true; sp.Focus = sp.Pos + sp.F * (8 * sp.S);
            foreach (var s in rest)
            {
                if (sp.Interrupted) break;
                g.EatSilk(s);
                yield return Wait(0.07f);
            }
            sp.Wiggle = false; sp.HasFocus = false;
            g.Dissolve(w);
            if (MyWeb == w) MyWeb = null;
        }
    }
}
