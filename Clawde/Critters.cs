// Ants: on warm dry days a little trail of them now and then marches along the taskbar or the top of a window,
// following the leader. They're physical: off the end of a ledge they drop, tumbling, drift on the wind and land on
// whatever is below (a lower window, the taskbar) and walk on; a flick of the pointer knocks them off; a window that
// moves carries them. They leave when they fall off the screen. They are this spider's own (not the hub's), drawn small and
// dark with flickering legs. Jumping spiders stalk them and pounce; house spiders and daddy long-legs run them down.
// Orb weavers leave them be: a web spider doesn't go hunting on foot.
using System;
using System.Collections;
using System.Collections.Generic;
using SpiderShared;

namespace DeskSpider
{
    class Ant { public float X, Y, VX, VY, Dir, Phase, Delay, Life, Spin; public IntPtr Hwnd; public int Side; public float A, B; public bool Gone, Falling; }

    partial class Game
    {
        public readonly List<Ant> Ants = new List<Ant>();
        float antT = 240, antSegT;
        struct Ledge { public float A, B, C; public IntPtr H; public int Side; }
        readonly List<Ledge> ledges = new List<Ledge>();

        // everything an ant can stand on: the tops of windows, and the top of the taskbar (not the screen's bottom
        // edge hidden behind it)
        void FindLedges()
        {
            ledges.Clear();
            foreach (var s in World.Segs) if (s.Hz && s.N.Y < 0 && !UnderTaskbar(s)) ledges.Add(new Ledge { A = s.A, B = s.B, C = s.C, H = s.Hwnd, Side = s.Side });
            foreach (var w in World.Wins) if (w.Cls != null && w.Cls.EndsWith("TrayWnd")) ledges.Add(new Ledge { A = w.R.L, B = w.R.R, C = w.R.T, H = w.H, Side = 0 });
        }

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
            if (Ants.Count == 0) return;
            FindLedges();
            // keep each walker on its ledge as windows move; if the ledge goes from under it, it falls
            antSegT -= dt;
            bool track = antSegT <= 0; if (track) antSegT = 0.2f;
            float wind = Online ? Wind : 0;
            foreach (var a in Ants)
            {
                if (a.Delay > 0) { a.Delay -= dt; continue; }
                a.Life += dt; if (a.Life > 900) { a.Gone = true; continue; }
                a.Phase += dt * 18;
                if (!a.Falling)
                {
                    if (track)
                    {
                        bool found = false;
                        foreach (var l in ledges) if (l.H == a.Hwnd && l.Side == a.Side && a.X >= l.A - 30 && a.X <= l.B + 30 && Math.Abs(l.C - a.Y) < 400) { a.Y = l.C; a.A = l.A; a.B = l.B; found = true; break; }
                        if (!found) { a.Falling = true; a.VX = 0; a.VY = 0; if (Debug) M.Log("ant's ledge went at " + (int)a.X + "," + (int)a.Y); }
                    }
                    if (!a.Falling)
                    {
                        a.X += a.Dir * (38 + 6 * (float)Math.Sin(a.Phase * 0.31f)) * dt;
                        // off the end of the ledge: over it goes
                        if (a.X < a.A - 3 || a.X > a.B + 3) { a.Falling = true; a.VX = a.Dir * 35; a.VY = -20; }
                        // flicked off by a fast pointer
                        else if (CursorVel.Len > 300 && V2.Dist(CursorPos, new V2(a.X, a.Y - 3)) < 14)
                        {
                            a.Falling = true; V2 v = CursorVel * 0.35f; if (v.Len > 700) v = v.Norm() * 700; a.VX = v.X; a.VY = Math.Min(v.Y, 0) - 120;
                        }
                    }
                }
                else
                {
                    // light enough that the air slows it a lot and the wind carries it
                    a.VY += 900 * dt; a.VX += (wind * 0.8f - a.VX) * Math.Min(1, dt * 1.5f); a.VY -= a.VY * Math.Min(1, dt * 1.6f);
                    a.Spin += dt * (6 + a.VX * 0.02f);
                    float ny = a.Y + a.VY * dt, nx = a.X + a.VX * dt;
                    if (a.VY > 0)
                        foreach (var l in ledges)
                            if (nx >= l.A && nx <= l.B && a.Y <= l.C + 0.5f && ny >= l.C)
                            {
                                if (Debug) M.Log("ant landed at " + (int)nx + "," + (int)l.C + (l.H != IntPtr.Zero && l.B - l.A > 1500 ? " (taskbar or wide window)" : ""));
                                ny = l.C; a.Falling = false; a.Hwnd = l.H; a.Side = l.Side; a.A = l.A; a.B = l.B; a.Spin = 0;
                                float room = a.Dir > 0 ? l.B - nx : nx - l.A;
                                if (room < 200 && (a.Dir > 0 ? nx - l.A : l.B - nx) > room) a.Dir = -a.Dir;   // little ledge left that way: turn and take the long way
                                break;
                            }
                    a.X = nx; a.Y = ny;
                    if (a.Y > World.V.B + 20 || a.X < World.V.L - 40 || a.X > World.V.R + 40) { a.Gone = true; if (Debug) M.Log("ant fell off the screen at " + (int)a.X + "," + (int)a.Y); }
                }
            }
            int gone = Ants.RemoveAll(a => a.Gone);
            if (Debug && gone > 0) M.Log("ants: " + Ants.Count + " left (" + gone + " gone)");
        }

        void SpawnTrail()
        {
            // a long ledge somewhere near: a window top, or the taskbar
            FindLedges();
            var c = new List<Ledge>();
            foreach (var l in ledges) if (l.B - l.A > 400 && V2.Dist(new V2(M.Clamp(Sp.Pos.X, l.A, l.B), l.C), Sp.Pos) < 1400) c.Add(l);
            if (c.Count == 0) return;
            var seg = c[M.Rng.Next(c.Count)];
            float dir = M.Chance(0.5f) ? 1 : -1; int n = M.Rng.Next(4, 10);
            for (int i = 0; i < n; i++)
            {
                var a = new Ant { Dir = dir, Hwnd = seg.H, Side = seg.Side, A = seg.A, B = seg.B, Y = seg.C, Phase = M.R(0, 6) };
                a.X = dir > 0 ? seg.A + 2 : seg.B - 2;
                a.Delay = i * M.R(0.6f, 1.2f);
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

        // drawn with the same contrast outline as the spider, so a trail shows up on dark title bars and the taskbar
        void DrawAnts(uint halo)
        {
            uint body = Canvas.Col(255, 70, 34, 22), leg = Canvas.Col(230, 60, 30, 20);
            foreach (var a in Ants)
            {
                if (a.Delay > 0) continue;
                V2 f = a.Falling ? new V2((float)Math.Cos(a.Spin), (float)Math.Sin(a.Spin)) * a.Dir : new V2(a.Dir, 0), u = a.Falling ? f.Right() : new V2(0, -1);
                V2 p = new V2(a.X, a.Y - 3.5f + 0.4f * (float)Math.Sin(a.Phase * 0.5f));
                float s = (float)Math.Sin(a.Phase);
                for (int k = -1; k <= 1; k++)
                {
                    V2 hip = p + f * (k * 1.6f);
                    float sw = s * (k == 0 ? -1 : 1) * 2f;
                    Cv.Line(hip, hip + f * (k * 1.5f + sw) + new V2(0, 3.5f), leg, halo);
                }
                Cv.Ellipse(p + f * 4.2f, f, u, 1.6f, 1.4f, 8, body, halo);        // head
                Cv.Line(p + f * 5.5f + u * 1, p + f * 7.5f + u * 2.5f, leg, halo);  // antenna
                Cv.Ellipse(p + f * 1.2f, f, u, 1.8f, 1.1f, 8, body, halo);        // thorax
                Cv.Ellipse(p - f * 3f + u * 0.5f, f, u, 2.6f, 2f, 10, body, halo); // gaster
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
