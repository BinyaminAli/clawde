// Ants: on warm dry days a little colony opens a nest crack at the end of a ledge (the taskbar, a window top) and
// sends out foragers. They wander along the ledge in stop-start bursts, touch antennae when they meet, mostly turn
// back at a ledge's end (now and then one goes over and drops), scatter from a spider that comes close, and pick up
// the husks the spider has dropped and carry them home. After a while they all head back and vanish into the nest,
// which closes up behind them. They're physical: one that goes over the edge tumbles, drifts on the wind and lands on
// whatever is below; a flick of the pointer knocks them off; a window that moves carries them. They are this spider's
// own (not the hub's). Jumping spiders stalk them and pounce; house spiders run them down. Orb weavers leave them be.
using System;
using System.Collections;
using System.Collections.Generic;
using SpiderShared;

namespace DeskSpider
{
    class Ant
    {
        public float X, Y, VX, VY, Dir, Phase, Delay, Life, Spin, Pause, Panic, MetT, HomeT, Stride;
        public IntPtr Hwnd; public int Side; public float A, B; public bool Gone, Falling, Home; public Husk Carry; public bool Leader;
    }

    partial class Game
    {
        public readonly List<Ant> Ants = new List<Ant>();
        float antT = 240, antSegT;
        struct Ledge { public float A, B, C; public IntPtr H; public int Side; }
        readonly List<Ledge> ledges = new List<Ledge>();
        // the nest: a crack at one end of a ledge, kept relative to that ledge so it rides with its window
        IntPtr nestH; int nestSide; float nestOff, nestX, nestY, nestT; bool nestOpen, nestLost;

        // everything an ant can stand on: the tops of windows, and the top of the taskbar (not the screen's bottom
        // edge hidden behind it)
        void FindLedges()
        {
            ledges.Clear();
            foreach (var s in World.Segs) if (s.Hz && s.N.Y < 0 && !UnderTaskbar(s)) ledges.Add(new Ledge { A = s.A, B = s.B, C = s.C, H = s.Hwnd, Side = s.Side });
            foreach (var w in World.Wins) if (w.Cls != null && w.Cls.EndsWith("TrayWnd")) ledges.Add(new Ledge { A = w.R.L, B = w.R.R, C = w.R.T, H = w.H, Side = 0 });
        }

        bool OnNestLedge(Ant a) { return nestOpen && !nestLost && a.Hwnd == nestH && a.Side == nestSide && Math.Abs(a.Y - nestY) < 2; }

        void UpdateAnts(float dt)
        {
            antT -= dt;
            bool weather = Rain < 0.05f && Temp > 0.45f && Light > 0.5f;
            if (antT <= 0)
            {
                antT = M.R(360, 900) * (weather ? 1 : 0.3f);
                if (weather && Ants.Count == 0 && !IsChild) SpawnTrail();
            }
            var fl = System.IO.Path.Combine(Plat.DataDir, "ants.flag");
            if (Debug && FrameNo % 30 == 7 && System.IO.File.Exists(fl)) { try { System.IO.File.Delete(fl); } catch { } SpawnTrail(); }
            if (nestOpen && Ants.Count == 0) { nestT -= dt; if (nestT <= 0) nestOpen = false; }    // the crack closes up
            if (Ants.Count == 0) return;
            FindLedges();
            antSegT -= dt;
            bool track = antSegT <= 0; if (track) antSegT = 0.2f;
            if (track && nestOpen)
            {
                bool found = false;
                foreach (var l in ledges) if (l.H == nestH && l.Side == nestSide && Math.Abs(l.C - nestY) < 400 && nestOff <= l.B - l.A + 30) { nestX = l.A + Math.Min(nestOff, l.B - l.A); nestY = l.C; found = true; break; }
                if (!found && !nestLost) { nestLost = true; if (Debug) M.Log("ants: the nest's ledge went"); }
            }
            // rain or rush hour: everyone heads home
            if (Rain > 0.15f) foreach (var a in Ants) { if (!a.Home && Debug) M.Log("ant heads home: rain " + Rain.ToString("0.00")); a.Home = true; }
            float wind = Online ? Wind : 0;
            V2 spider = Sp.Pos; float fearR = 75 * Sp.S;
            foreach (var a in Ants)
            {
                if (a.Delay > 0) { a.Delay -= dt; continue; }
                a.Life += dt; if (a.Life > 900) { a.Gone = true; continue; }
                if (!a.Home && a.Life > a.HomeT) a.Home = true;
                if (!a.Falling)
                {
                    if (track)
                    {
                        bool found = false;
                        foreach (var l in ledges) if (l.H == a.Hwnd && l.Side == a.Side && a.X >= l.A - 30 && a.X <= l.B + 30 && Math.Abs(l.C - a.Y) < 400) { a.Y = l.C; a.A = l.A; a.B = l.B; found = true; break; }
                        if (!found) { Fall(a, 0, 0); if (Debug) M.Log("ant's ledge went at " + (int)a.X + "," + (int)a.Y); }
                    }
                    if (a.Falling) continue;
                    // a spider close by: scatter, away from it, fast
                    float ds = V2.Dist(spider, new V2(a.X, a.Y));
                    if (ds < fearR && Math.Abs(spider.Y - a.Y) < 40 && a.Panic <= 0) { a.Panic = M.R(1.2f, 2.2f); a.Dir = a.X < spider.X ? -1 : 1; a.Pause = 0; }
                    if (a.Panic > 0) a.Panic -= dt;
                    a.MetT -= dt;
                    if (a.Pause > 0) { a.Pause -= dt; a.Phase += dt * 3; continue; }     // stopped: only the antennae move
                    // heading home: turn toward the nest when it's on this ledge
                    if (a.Home && OnNestLedge(a))
                    {
                        if (Math.Abs(a.X - nestX) < 3) { a.Gone = true; if (Debug) M.Log("ant went into the nest after " + (int)a.Life + "s"); if (a.Carry != null) { Husks.Remove(a.Carry); a.Carry = null; } continue; }
                        if (a.Panic <= 0) a.Dir = nestX > a.X ? 1 : -1;
                    }
                    else if (!a.Home && a.Panic <= 0)
                    {
                        // foraging: stop-start, the odd change of mind
                        if (M.Chance(dt * 0.25f)) a.Pause = M.R(0.3f, 1.3f);
                        else if (M.Chance(dt * (a.Leader ? 0.06f : 0.03f))) a.Dir = -a.Dir;
                        // a husk lying on this ledge: take it home
                        if (a.Carry == null)
                            foreach (var h in Husks)
                                if (h.Landed && Math.Abs(h.P.X - a.X) < 6 && Math.Abs(h.P.Y - a.Y) < 7 && !Carried(h))
                                {
                                    a.Carry = h; a.Home = true; a.Pause = 0.8f;
                                    M.Log("an ant found a husk and is carrying it off");
                                    break;
                                }
                    }
                    // meeting another ant coming the other way: a quick touch of antennae
                    if (a.MetT <= 0)
                        foreach (var o in Ants)
                            if (o != a && !o.Falling && o.Delay <= 0 && o.Dir != a.Dir && o.Hwnd == a.Hwnd && Math.Abs(o.Y - a.Y) < 2 && Math.Abs(o.X - a.X) < 6 && o.MetT <= 0)
                            {
                                a.Pause = o.Pause = M.R(0.25f, 0.6f); a.MetT = o.MetT = 3;
                                if (o.Home && !a.Home && M.Chance(0.3f)) a.Home = true;          // news from home travels
                                break;
                            }
                    a.Phase += dt * 18;
                    float speed = (a.Panic > 0 ? 95 : a.Carry != null ? 24 : 36) * a.Stride + 6 * (float)Math.Sin(a.Phase * 0.31f);
                    a.X += a.Dir * speed * dt;
                    if (a.X < a.A - 2 || a.X > a.B + 2)
                    {
                        // the end of the ledge: foragers usually turn back; homeward ants off the nest's ledge, and
                        // panicking ones, go over
                        // only where there's something below to land on: the end of the taskbar is a sheer drop off the screen
                        bool over = (a.Panic > 0 || (a.Home && !OnNestLedge(a)) || a.B - a.A < 30 || M.Chance(0.12f)) && LedgeBelow(a.X + a.Dir * 8, a.Y);
                        if (over) Fall(a, a.Dir * 35, -20);
                        else { a.X = M.Clamp(a.X, a.A - 1, a.B + 1); a.Dir = -a.Dir; a.Pause = M.R(0.2f, 0.6f); }
                    }
                    else if (CursorVel.Len > 300 && V2.Dist(CursorPos, new V2(a.X, a.Y - 2)) < 12)
                    {
                        V2 v = CursorVel * 0.35f; if (v.Len > 700) v = v.Norm() * 700; Fall(a, v.X, Math.Min(v.Y, 0) - 120);
                    }
                }
                else
                {
                    // light enough that the air slows it a lot and the wind carries it
                    a.VY += 900 * dt; a.VX += (wind * 0.8f - a.VX) * Math.Min(1, dt * 1.5f); a.VY -= a.VY * Math.Min(1, dt * 1.6f);
                    a.Spin += dt * (6 + a.VX * 0.02f); a.Phase += dt * 30;              // legs flailing
                    float ny = a.Y + a.VY * dt, nx = a.X + a.VX * dt;
                    if (a.VY > 0)
                        foreach (var l in ledges)
                            if (nx >= l.A && nx <= l.B && a.Y <= l.C + 0.5f && ny >= l.C)
                            {
                                if (Debug) M.Log("ant landed at " + (int)nx + "," + (int)l.C + (l.H != IntPtr.Zero && l.B - l.A > 1500 ? " (taskbar or wide window)" : ""));
                                ny = l.C; a.Falling = false; a.Hwnd = l.H; a.Side = l.Side; a.A = l.A; a.B = l.B; a.Spin = 0;
                                a.Pause = M.R(0.5f, 1.2f);                                             // dazed for a moment
                                float room = a.Dir > 0 ? l.B - nx : nx - l.A;
                                if (room < 200 && (a.Dir > 0 ? nx - l.A : l.B - nx) > room) a.Dir = -a.Dir;   // little ledge left that way: turn and take the long way
                                if (a.Carry == null)                                                    // it might land right by its husk
                                    foreach (var h in Husks) if (h.Landed && V2.Dist(h.P, new V2(nx, ny)) < 30 && !Carried(h)) { a.Dir = h.P.X > nx ? 1 : -1; break; }
                                break;
                            }
                    a.X = nx; a.Y = ny;
                    if (a.Y > World.V.B + 20 || a.X < World.V.L - 40 || a.X > World.V.R + 40) { a.Gone = true; if (Debug) M.Log("ant fell off the screen at " + (int)a.X + "," + (int)a.Y); }
                }
                if (a.Carry != null)
                {
                    if (a.Falling) { a.Carry.Landed = false; a.Carry.Vel = new V2(a.VX, a.VY); a.Carry = null; }   // drops it as it falls
                    else { a.Carry.P = new V2(a.X + a.Dir * 4.5f, a.Y - 4.5f); a.Carry.T = Math.Min(a.Carry.T, 40); a.Carry.Landed = true; }
                }
            }
            // lost the way home (the nest's window closed): after a long while they just slip away
            foreach (var a in Ants) if (a.Home && !a.Falling && (nestLost || !nestOpen) && a.Life > a.HomeT + 60) a.Gone = true;
            foreach (var a in Ants) if (a.Gone && a.Carry != null) { a.Carry.Landed = false; a.Carry.Vel = new V2(0, 0); a.Carry = null; }
            int gone = Ants.RemoveAll(a => a.Gone);
            if (Ants.Count == 0 && gone > 0) { nestT = 20; M.Log("the ants have all gone home"); }
            if (Debug && gone > 0) M.Log("ants: " + Ants.Count + " left (" + gone + " gone)");
        }

        bool LedgeBelow(float x, float y)
        {
            foreach (var l in ledges) if (x >= l.A + 2 && x <= l.B - 2 && l.C > y + 4) return true;
            return false;
        }

        bool Carried(Husk h) { foreach (var o in Ants) if (o.Carry == h) return true; return false; }

        void Fall(Ant a, float vx, float vy)
        {
            a.Falling = true; a.VX = vx; a.VY = vy; a.Pause = 0;
            if (Debug) M.Log("an ant went over the edge at " + (int)a.X + "," + (int)a.Y);
        }

        void SpawnTrail()
        {
            // a long ledge somewhere near: a window top, or the taskbar
            FindLedges();
            var c = new List<Ledge>();
            foreach (var l in ledges) if (l.B - l.A > 400 && V2.Dist(new V2(M.Clamp(Sp.Pos.X, l.A, l.B), l.C), Sp.Pos) < 1400) c.Add(l);
            if (c.Count == 0) return;
            var seg = c[M.Rng.Next(c.Count)];
            float dir = M.Chance(0.5f) ? 1 : -1; int n = M.Rng.Next(5, 12);
            // the nest crack opens a little in from the end they set out from
            nestH = seg.H; nestSide = seg.Side; nestOff = dir > 0 ? M.R(8, 40) : seg.B - seg.A - M.R(8, 40);
            nestX = seg.A + nestOff; nestY = seg.C; nestOpen = true; nestLost = false;
            float stay = M.R(70, 160);
            for (int i = 0; i < n; i++)
            {
                var a = new Ant { Dir = dir, Hwnd = seg.H, Side = seg.Side, A = seg.A, B = seg.B, Y = seg.C, Phase = M.R(0, 6), X = nestX, Leader = i == 0 };
                a.Delay = i * M.R(0.8f, 2f); a.HomeT = stay + M.R(-15, 25); a.Stride = M.R(0.85f, 1.15f);
                Ants.Add(a);
            }
            M.Log("a trail of " + n + " ants along the " + (seg.H == IntPtr.Zero ? "bottom of the screen" : "top of a window") + (Debug ? " at y=" + seg.C + " x " + seg.A + "-" + seg.B : ""));
        }

        // the bottom edge of a screen is usually hidden behind the taskbar, where nobody would see them
        bool UnderTaskbar(Seg s)
        {
            foreach (var w in World.Wins)
                if (w.Cls != null && w.Cls.EndsWith("TrayWnd") && s.C >= w.R.T - 2 && s.C <= w.R.B + 2 && s.B > w.R.L && s.A < w.R.R) return true;
            return false;
        }

        public Ant NearAnt(V2 p, float r)
        {
            Ant best = null; float bd = r;
            foreach (var a in Ants) { if (a.Delay > 0 || a.Falling) continue; float d = V2.Dist(new V2(a.X, a.Y), p); if (d < bd) { bd = d; best = a; } }
            return best;
        }

        public void EatAnt(Ant a)
        {
            a.Gone = true;
            if (Online) Send(new Dictionary<string, object> { { "type", "eat_snack" }, { "kind", "ant" } });
            else Energy = Math.Min(100, Energy + 8);
            AddGrowth(0.3f); Journal.Ate("ant");
        }

        // drawn small, with the same contrast outline as the spider, so a trail shows up on dark title bars and the taskbar
        void DrawAnts(uint halo)
        {
            uint body = Canvas.Col(255, 62, 30, 20), leg = Canvas.Col(230, 55, 28, 18);
            if (nestOpen && !nestLost)
            {
                // the nest: a dark crack with a few grains of dug-out dirt either side
                uint dirt = Canvas.Col(220, 96, 70, 48), hole = Canvas.Col(255, 24, 16, 12);
                Cv.Ellipse(new V2(nestX, nestY - 0.6f), new V2(1, 0), new V2(0, -1), 2.6f, 1.1f, 10, hole, halo);
                for (int i = 0; i < 4; i++) { float o = (i < 2 ? -1 : 1) * (3.5f + 1.6f * (i % 2)); Cv.Ellipse(new V2(nestX + o, nestY - 0.8f), new V2(1, 0), new V2(0, -1), 0.9f, 0.7f, 6, dirt, halo); }
            }
            const float z = 0.62f;
            foreach (var a in Ants)
            {
                if (a.Delay > 0) continue;
                V2 f = a.Falling ? new V2((float)Math.Cos(a.Spin), (float)Math.Sin(a.Spin)) * a.Dir : new V2(a.Dir, 0), u = a.Falling ? f.Right() : new V2(0, -1);
                V2 p = new V2(a.X, a.Y - 3.5f * z + 0.3f * (float)Math.Sin(a.Phase * 0.5f));
                float s = (float)Math.Sin(a.Phase);
                for (int k = -1; k <= 1; k++)
                {
                    V2 hip = p + f * (k * 1.6f * z);
                    float sw = s * (k == 0 ? -1 : 1) * 2f * z;
                    Cv.Line(hip, hip + f * (k * 1.5f * z + sw) + new V2(0, 3.5f * z), leg, halo);
                }
                float ant = a.Pause > 0 ? (float)Math.Sin(a.Phase * 6) * 1.2f : 0;                 // antennae feeling about
                Cv.Ellipse(p + f * (4.2f * z), f, u, 1.6f * z, 1.4f * z, 8, body, halo);        // head
                Cv.Line(p + f * (5.5f * z) + u * z, p + f * (7.5f * z) + u * ((2.5f + ant) * z), leg, halo);  // antenna
                Cv.Ellipse(p + f * (1.2f * z), f, u, 1.8f * z, 1.1f * z, 8, body, halo);        // thorax
                Cv.Ellipse(p - f * (3f * z) + u * (0.5f * z), f, u, 2.6f * z, 2f * z, 10, body, halo); // gaster
            }
        }
    }

    partial class Brain
    {
        float antCd;

        // ants within reach of a spider that hunts on foot
        Ant AntTarget(float r)
        {
            if (g.Time < antCd || !(g.IsJumper || g.IsCobweb) || g.Energy > 92 || sp.Mode != SMode.Walk) return null;
            return g.NearAnt(sp.Pos, r);
        }

        IEnumerator HuntAnt(Ant a)
        {
            antCd = g.Time + M.R(8, 20);
            State = "hunt-ant";
            M.Log("spotted an ant, going after it");
            g.Think(M.Chance(0.5f) ? "ant!" : "snack", 1.5f);
            float t = 0;
            while (t < 14 && !a.Gone)
            {
                if (sp.Interrupted) yield break;
                V2 ap = new V2(a.X, a.Y - 4);
                sp.HasFocus = true; sp.Focus = ap;
                float d = V2.Dist(ap, sp.Pos);
                if (d < 16 * sp.S) { a.Gone = true; break; }
                if (g.IsJumper && d < 110 && d > 30 && sp.Mode == SMode.Walk)
                {
                    // a short pounce, leading the ant
                    State = "crouch"; Halt(); yield return Wait(M.R(0.2f, 0.4f));
                    if (a.Gone || sp.Mode != SMode.Walk) break;
                    ap = new V2(a.X + a.Dir * 14, a.Y - 4);
                    V2 dv = ap - sp.Pos; float T = 0.3f;
                    var v = new V2(dv.X / T * 1.1f, dv.Y / T * 1.1f - 0.5f * 1500 * T);
                    State = "leap"; sp.Route = null; sp.RouteDone = true; sp.Release(v);
                    float lt = 0; while (sp.Mode != SMode.Walk && lt < 2) { lt += g.Dt; yield return null; }
                    if (!a.Gone && V2.Dist(new V2(a.X, a.Y - 4), sp.Pos) < 24 * sp.S) { a.Gone = true; break; }
                    State = "hunt-ant"; t += lt; continue;
                }
                if (sp.RouteDone || ((int)(t * 2)) != ((int)((t - g.Dt) * 2)))
                {
                    var seg = g.NearestSeg(ap, 20);
                    if (seg != null) { var route = g.Plan(sp, null, seg.Hwnd, seg.Side, seg.At(M.Clamp(seg.Along(ap) + a.Dir * 10, seg.A + 3, seg.B - 3))); if (route != null) sp.SetRoute(route, g.IsJumper ? 120 : 170, false); }
                }
                t += g.Dt; yield return null;
            }
            sp.HasFocus = false;
            if (!a.Gone || V2.Dist(new V2(a.X, a.Y), sp.Pos) > 40 * sp.S) { if (t >= 14) M.Log("the ant got away"); yield break; }
            Halt();
            g.EatAnt(a);
            M.Log("caught an ant");
            g.Journal.Milestone("first_ant", "Caught an ant");
            State = "feed"; float et = 0, dur = M.R(2, 3.5f);
            g.Track("eating an ant", () => State == "feed" ? et / dur : -1);
            while (et < dur) { if (sp.Interrupted) yield break; sp.HasFocus = true; sp.Focus = sp.Pos + sp.F * (8 * sp.S); et += g.Dt; yield return null; }
            sp.HasFocus = false;
            State = "groom"; sp.Wiggle = true; yield return Wait(M.R(1, 2)); sp.Wiggle = false;
        }
    }
}
