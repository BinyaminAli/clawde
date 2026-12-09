// Ants: a colony moves in under the taskbar and builds an anthill on top of it, a little dome of dug-out dirt that
// stays put (saved with the spider) and grows as the colony brings food home. On warm dry days it sends out foragers;
// now and then a lone scout. A scout or forager that finds a husk carries it home and, if there's more lying about,
// a recruit trail marches straight out to it. A spider that comes too close to the hill gets swarmed by soldiers and
// bitten until it backs off. At night and in the rain everyone goes in. When there's no taskbar, a trail opens a
// temporary nest crack at the end of a window top instead.
// Foragers They wander along the ledge in stop-start bursts, touch antennae when they meet, mostly turn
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
        public bool Soldier, Scout, HasGoal; public float GoalX;
        // the colony's work: a share of a load, a climb up a flower stem, a grain of dug-out dirt, a call for help
        public Load Haul; public GFlower Stem; public float Climb, ClimbV, Sip, Tug, Groom, FoodX, DigX, MarkT, TrailT; public bool Nectar, Grain, Follow, HasFood; public Load Recruit;
    }

    // something too big for one ant: a leaf, a wrapped prey bundle. Ants gather round it and carry it together.
    class Load
    {
        public float X, Y, VX, VY, Size, Dir = 1, MoveT, Wait, Life, Spin, Ang, Wob, Value = 1, MarkT; public IntPtr Hwnd; public int Side; public float A, B;
        public int Need; public bool Falling, Gone, Moving, Called; public Husk H; public string Kind; public uint Col;
        public readonly List<Ant> Crew = new List<Ant>();
    }
    class GFlower { public int Id; public V2 Base, Head; public string Stage; public float Nectar; public bool Seen; }
    class GLitter { public int Id; public string Kind; public V2 P; public float Size; public uint Col; }
    class Mark { public IntPtr H; public int Side; public float X, Y, S; }

    partial class Game
    {
        public readonly List<Ant> Ants = new List<Ant>();
        float antT = 240, antSegT;
        struct Ledge { public float A, B, C; public IntPtr H; public int Side; public string Cls; }
        readonly List<Ledge> ledges = new List<Ledge>();
        // the nest: a crack at one end of a ledge, kept relative to that ledge so it rides with its window
        IntPtr nestH; int nestSide; float nestOff, nestX, nestY, nestT; bool nestOpen, nestLost;
        // the anthill on the taskbar: which taskbar (its class), how far along it, how big it has grown
        string hillCls; float hillOff, hillFood, scoutT = 45, defendCd, biteCd; bool hillHere;
        float HillSize { get { return Math.Min(2.2f, 1 + hillFood * 0.06f); } }
        public readonly List<Load> Loads = new List<Load>();
        readonly List<Ant> antsBorn = new List<Ant>();             // sent out while the colony is being updated: they join after
        readonly Dictionary<int, GFlower> gFlowers = new Dictionary<int, GFlower>();
        readonly List<GLitter> gLitter = new List<GLitter>();
        readonly List<Mark> marks = new List<Mark>();
        readonly List<float[]> crumbs = new List<float[]>();         // dug-out grains by the hill: offset from the entrance, age
        float forageT = 40, digT = 8, markDecayT;

        // everything an ant can stand on: the tops of windows, and the top of the taskbar (not the screen's bottom
        // edge hidden behind it)
        void FindLedges()
        {
            ledges.Clear();
            var trays = new HashSet<IntPtr>(); foreach (var w in World.Wins) if (w.Cls != null && w.Cls.EndsWith("TrayWnd")) trays.Add(w.H);
            foreach (var s in World.Segs) if (s.Hz && s.N.Y < 0 && !trays.Contains(s.Hwnd) && !UnderTaskbar(s)) ledges.Add(new Ledge { A = s.A, B = s.B, C = s.C, H = s.Hwnd, Side = s.Side });
            foreach (var w in World.Wins) if (w.Cls != null && w.Cls.EndsWith("TrayWnd")) ledges.Add(new Ledge { A = w.R.L, B = w.R.R, C = w.R.T, H = w.H, Side = 0, Cls = w.Cls });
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
            if (hillCls == null && nestOpen && Ants.Count == 0) { nestT -= dt; if (nestT <= 0) nestOpen = false; }    // the crack closes up
            if (Ants.Count == 0 && hillCls == null && Loads.Count == 0) return;
            antSegT -= dt;
            bool track = antSegT <= 0; if (track) { antSegT = 0.2f; FindLedges(); }
            if (track && hillCls != null)
            {
                // the hill rides along with its taskbar (which can move, or be on another screen)
                hillHere = false;
                foreach (var l in ledges)
                    if (l.Cls == hillCls) { nestH = l.H; nestSide = 0; nestY = l.C; nestX = l.A + Math.Min(hillOff, l.B - l.A - 10); nestOff = nestX - l.A; nestOpen = true; nestLost = false; hillHere = true; break; }
                if (!hillHere) nestLost = true;
            }
            if (hillHere) HillLife(dt, weather);
            UpdateLoads(dt, track);
            UpdateMarks(dt);
            if (Ants.Count == 0) return;
            if (track && nestOpen && hillCls == null)
            {
                bool found = false;
                foreach (var l in ledges) if (l.H == nestH && l.Side == nestSide && Math.Abs(l.C - nestY) < 400 && nestOff <= l.B - l.A + 30) { nestX = l.A + Math.Min(nestOff, l.B - l.A); nestY = l.C; found = true; break; }
                if (!found && !nestLost) { nestLost = true; if (Debug) M.Log("ants: the nest's ledge went"); }
            }
            // rain or rush hour: everyone heads home
            if (Rain > 0.15f || (Online && Light < 0.3f)) foreach (var a in Ants) { if (!a.Home && !a.Soldier && Debug) M.Log("ant heads home: " + (Rain > 0.15f ? "rain" : "dark")); if (!a.Soldier) a.Home = true; }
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
                    a.MetT -= dt;
                    if (a.Stem != null) { ClimbStem(a, dt); continue; }
                    if (a.Soldier && !a.Home && Soldier(a, dt)) continue;
                    // a spider close by: scatter, away from it, fast (a carrying crew lets go of its load)
                    float ds = V2.Dist(spider, new V2(a.X, a.Y));
                    if (ds < fearR && Math.Abs(spider.Y - a.Y) < 40 && a.Panic <= 0) { LeaveCrew(a); a.Panic = M.R(1.2f, 2.2f); a.Dir = a.X < spider.X ? -1 : 1; a.Pause = 0; }
                    if (a.Haul != null && CrewAnt(a, dt)) continue;
                    if (a.Grain && Math.Abs(a.X - nestX) > a.DigX && OnNestLedge(a))
                    {
                        // a grain of dirt from the digging inside, dropped on the heap
                        if (crumbs.Count > 40) crumbs.RemoveAt(0);
                        crumbs.Add(new float[] { a.X - nestX + M.R(-1, 1), 0 }); a.Grain = false; a.Home = true; a.Pause = M.R(0.3f, 0.8f); a.Dir = -a.Dir;
                    }
                    if (a.Groom > 0) { a.Groom -= dt; a.Phase += dt * 3; continue; }
                    if (a.Panic > 0) a.Panic -= dt;
                    if (a.Pause > 0) { a.Pause -= dt; a.Phase += dt * 3; continue; }     // stopped: only the antennae move
                    // heading home: turn toward the nest when it's on this ledge
                    if (a.Home && OnNestLedge(a))
                    {
                        if (Math.Abs(a.X - nestX) < 3)
                        {
                            a.Gone = true; if (Debug) M.Log("ant went into the nest after " + (int)a.Life + "s");
                            if (a.Carry != null) { Husks.Remove(a.Carry); a.Carry = null; FoodHome(1, a.FoodX); }
                            else if (a.Nectar) FoodHome(0.25f, a.FoodX);
                            if (a.Recruit != null) SendRecruits(a.Recruit);
                            continue;
                        }
                        if (a.Panic <= 0) a.Dir = nestX > a.X ? 1 : -1;
                    }
                    else if (a.HasGoal && !a.Home && a.Panic <= 0)
                    {
                        // a recruit: straight out to where the food was reported, then forage there
                        a.Dir = a.GoalX > a.X ? 1 : -1;
                        if (Math.Abs(a.GoalX - a.X) < 6) { a.HasGoal = false; a.Pause = M.R(0.3f, 0.8f); }
                    }
                    if (!a.Home && a.Panic <= 0 && !a.HasGoal && !a.Grain)
                    {
                        // a scent trail underfoot: follow it outward, steadily, no dithering
                        a.TrailT -= dt;
                        if (a.TrailT <= 0) { a.TrailT = 0.3f; bool was = a.Follow; a.Follow = MarkNear(a, 8) > 0.15f; if (a.Follow && !was && OnNestLedge(a)) a.Dir = a.X >= nestX ? 1 : -1; }
                        // foraging: stop-start, the odd change of mind, a wash now and then
                        if (M.Chance(dt * (a.Follow ? 0.08f : 0.25f))) { a.Pause = M.R(0.3f, 1.3f); if (M.Chance(0.25f)) a.Groom = M.R(1, 2.5f); }
                        else if (!a.Follow && M.Chance(dt * (a.Leader ? 0.06f : 0.03f))) a.Dir = -a.Dir;
                        if (a.Carry == null && a.Haul == null && Forage(a, dt)) continue;
                        // a husk lying on this ledge: take it home
                        if (a.Carry == null)
                            foreach (var h in Husks)
                                if (h.Landed && Math.Abs(h.P.X - a.X) < 6 && Math.Abs(h.P.Y - a.Y) < 7 && !Carried(h))
                                {
                                    if (h.Bundle || h.Kind == "moth" || h.Kind == "bee" || h.Kind == "butterfly")
                                    {
                                        // too heavy for one: she starts a load and tugs at it
                                        var L = NewLoad(a, h.Kind, 2 + (h.Kind == "moth" && h.Bundle ? 1 : 0), 1.4f, Canvas.Col(255, 150, 130, 100)); L.H = h; L.Value = 1.5f;
                                        JoinCrew(a, L); M.Log("an ant found a " + h.Kind + " husk too big to carry alone");
                                        break;
                                    }
                                    a.Carry = h; a.Home = true; a.Pause = 0.8f; a.Scout = false; a.FoodX = a.X;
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
                                // one coming home fed tells the other where: off she goes that way
                                if (o.HasFood && !a.Home && !a.HasGoal && a.Haul == null && M.Chance(0.55f)) { a.HasGoal = true; a.GoalX = o.FoodX; }
                                else if (a.HasFood && !o.Home && !o.HasGoal && o.Haul == null && M.Chance(0.55f)) { o.HasGoal = true; o.GoalX = a.FoodX; }
                                else if (o.Home && !a.Home && !a.HasFood && M.Chance(0.3f)) a.Home = true;          // news from home travels
                                break;
                            }
                    a.Phase += dt * 18;
                    float speed = (a.Panic > 0 ? 95 : a.Carry != null || a.Grain ? 24 : a.HasGoal || a.Recruit != null ? 46 : a.Follow ? 42 : 36) * a.Stride + 6 * (float)Math.Sin(a.Phase * 0.31f);
                    a.X += a.Dir * speed * dt;
                    // going home with news of food: lay a scent trail behind her
                    if (a.Home && (a.HasFood || a.Recruit != null)) { a.MarkT -= dt; if (a.MarkT <= 0) { a.MarkT = 0.18f; AddMark(a); } }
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
                                foreach (var L in Loads) if (!L.Gone && !L.Falling && Math.Abs(L.Y - ny) < 3 && Math.Abs(L.X - nx) < 150) { a.HasGoal = true; a.GoalX = L.X; a.Home = false; break; }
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
            Ants.AddRange(antsBorn); antsBorn.Clear();
            AntsInSilk(dt);
            // lost the way home (the nest's window closed): after a long while they just slip away
            foreach (var a in Ants) if (a.Home && !a.Falling && (nestLost || !nestOpen) && a.Life > a.HomeT + 60) a.Gone = true;
            foreach (var a in Ants) if (a.Gone && a.Carry != null) { a.Carry.Landed = false; a.Carry.Vel = new V2(0, 0); a.Carry = null; }
            foreach (var a in Ants) if ((a.Gone || a.Falling) && a.Haul != null) LeaveCrew(a);
            int gone = Ants.RemoveAll(a => a.Gone);
            if (Ants.Count == 0 && gone > 0) { nestT = 20; if (Debug) M.Log("the ants have all gone home"); }
            if (Debug && gone > 0) M.Log("ants: " + Ants.Count + " left (" + gone + " gone)");
        }

        // ---- the anthill's own life: founding, scouts, defence
        void HillLife(float dt, bool weather)
        {
            defendCd -= dt; biteCd -= dt;
            bool mild = Rain < 0.05f && Temp > 0.35f && Light > 0.4f;
            scoutT -= dt;
            if (scoutT <= 0)
            {
                scoutT = M.R(70, 200) * (weather ? 1 : 1.8f);
                if (mild && Ants.Count < 3 && !IsChild) { var a = NewAnt(M.Chance(0.5f) ? 1 : -1); a.Scout = true; a.HomeT = M.R(30, 70); a.Leader = true; Ants.Add(a); if (Debug) M.Log("a scout ant comes out of the hill"); }
            }
            // foragers go out in little waves on a good day, more when there's food about; the diggers bring out dirt
            forageT -= dt;
            if (forageT <= 0)
            {
                forageT = M.R(60, 160) * (weather ? 1 : 2.5f);
                float fx; bool food = FoodNearHill(out fx);
                if (mild && Ants.Count < 22 && !IsChild)
                {
                    int n = 2 + M.Rng.Next(0, 3) + (food ? 2 : 0);
                    for (int i = 0; i < n; i++) { var a = NewAnt(food && M.Chance(0.7f) ? (fx > nestX ? 1 : -1) : (M.Chance(0.5f) ? 1 : -1)); a.Delay = i * M.R(0.6f, 1.6f); a.HomeT = M.R(60, 150); Ants.Add(a); }
                    M.Log("ants: " + n + " foragers come out" + (food ? " (there's food about)" : ""));
                }
            }
            digT -= dt;
            if (digT <= 0)
            {
                digT = M.R(6, 16) * (mild ? 1 : 3);
                if (mild && Ants.Count < 26 && !IsChild) { var a = NewAnt(M.Chance(0.5f) ? 1 : -1); a.Grain = true; a.HomeT = 999; a.DigX = M.R(4, 9) + HillSize * 4; Ants.Add(a); }
            }
            for (int i = crumbs.Count - 1; i >= 0; i--) { crumbs[i][1] += dt; if (crumbs[i][1] > 900) crumbs.RemoveAt(i); }
            // a spider right by the hill: the soldiers pour out
            float d = V2.Dist(Sp.Pos, new V2(nestX, nestY));
            if (d < 130 && Sp.Mode == SMode.Walk && defendCd <= 0 && !IsChild && Light > 0.2f)
            {
                defendCd = M.R(35, 60);
                int n = 4 + (int)(HillSize * 2) + M.Rng.Next(0, 3);
                for (int i = 0; i < n; i++) { var a = NewAnt(Sp.Pos.X > nestX ? 1 : -1); a.Soldier = true; a.Delay = i * M.R(0.15f, 0.4f); a.HomeT = M.R(14, 24); Ants.Add(a); }
                M.Log("the ants pour out of their hill to see the spider off (" + n + ")");
                Think(M.Chance(0.5f) ? "uh oh, ants" : "ants!", 2);
            }
        }

        public bool HillAt(out V2 at) { at = new V2(nestX, nestY); return hillHere; }

        Ant NewAnt(float dir)
        {
            return new Ant { Dir = dir, Hwnd = nestH, Side = nestSide, Y = nestY, X = nestX, Phase = M.R(0, 6), Stride = M.R(0.85f, 1.15f), A = nestX - 1, B = nestX + 1, HomeT = M.R(60, 140) };
        }

        // a soldier runs at the spider and bites; returns true when it has handled this frame
        bool Soldier(Ant a, float dt)
        {
            a.Phase += dt * 24;
            V2 me = new V2(a.X, a.Y - 2);
            float dx = Sp.Pos.X - a.X, dist = V2.Dist(me, Sp.Pos);
            if (dist < 14 * Sp.S + 8)
            {
                a.Pause = 0.3f;
                if (biteCd <= 0)
                {
                    biteCd = M.R(2.5f, 4f);
                    a.Soldier = false; a.Home = true;                    // one bite, then back to the hill
                    // a jumper is quick and strong enough for one ant at a time: she snatches the biter
                    if (IsJumper && !IsChild)
                    {
                        int near = 0; foreach (var o in Ants) if (o.Soldier && !o.Gone && V2.Dist(new V2(o.X, o.Y), Sp.Pos) < 40 * Sp.S) near++;
                        if (near < 3 && M.Chance(0.65f))
                        {
                            a.Gone = true; Sp.Flinch = 0.15f; Sp.HasFocus = false;
                            Think(M.Chance(0.5f) ? "nope" : "not today", 1.6f);
                            Journal.Count("ants_fought"); M.Log("a soldier ant bit, and the jumper snatched it");
                            return true;
                        }
                    }
                    foreach (var L in Sp.Legs) if (M.Chance(0.4f)) L.Twitch = 0.3f;
                    Sp.Flinch = 0.3f;
                    Think(M.Chance(0.5f) ? "ow! ants!" : "ow ow ow", 2);
                    Journal.Count("ant_bites"); Journal.Milestone("ant_bite", "Got bitten by ants");
                    M.Log("bitten by a soldier ant, backing off");
                    Br.AntBitten(new V2(nestX, nestY));
                }
                return true;
            }
            // they see her off, they don't chase her across the screen
            if (V2.Dist(Sp.Pos, new V2(nestX, nestY)) > 220) { a.Soldier = false; a.Home = true; return false; }
            if (Math.Abs(dx) > 3) a.Dir = Math.Sign(dx);
            float sp = 78 * a.Stride;
            float nx = a.X + a.Dir * sp * dt;
            if (nx < a.A || nx > a.B) { a.Dir = -a.Dir; a.Pause = 0.5f; return true; }  // the spider is beyond reach: wait at the edge, rearing
            a.X = nx;
            return true;
        }

        // food reaches the hill: it grows a little, and if there's more lying about a trail goes out for it
        void FoodHome(float amount, float fromX)
        {
            if (hillCls == null) return;
            hillFood += amount;
            if (amount < 0.5f) return;
            if (Debug) M.Log("food reached the anthill (" + hillFood + ")");
            Husk best = null; float bd = 700;
            foreach (var h in Husks) if (h.Landed && !Carried(h) && Math.Abs(h.P.Y - nestY) < 8) { float d = Math.Abs(h.P.X - nestX); if (d < bd) { bd = d; best = h; } }
            if (best == null) return;
            int n = M.Rng.Next(3, 6);
            for (int i = 0; i < n; i++) { var a = NewAnt(best.P.X > nestX ? 1 : -1); a.HasGoal = true; a.GoalX = best.P.X; a.Delay = i * M.R(0.5f, 1.1f); a.HomeT = M.R(50, 90); antsBorn.Add(a); }
            M.Log("ants: " + n + " recruits march out after more food");
        }

        void HillSave(Dictionary<string, object> d)
        {
            if (hillCls == null) return;
            d["anthill"] = new Dictionary<string, object> { { "cls", hillCls }, { "off", Math.Round(hillOff, 1) }, { "food", Math.Round(hillFood, 1) } };
        }
        void HillLoad(Dictionary<string, object> d)
        {
            var h = J.Get(d, "anthill") as Dictionary<string, object>;
            if (h == null) return;
            hillCls = J.S(h, "cls"); hillOff = (float)J.D(h, "off", 300); hillFood = (float)J.D(h, "food", 0);
        }

        bool LedgeBelow(float x, float y)
        {
            foreach (var l in ledges) if (x >= l.A + 2 && x <= l.B - 2 && l.C > y + 4) return true;
            return false;
        }

        bool Carried(Husk h) { foreach (var o in Ants) if (o.Carry == h) return true; foreach (var L in Loads) if (L.H == h && !L.Gone) return true; return false; }

        void Fall(Ant a, float vx, float vy)
        {
            a.Falling = true; a.VX = vx; a.VY = vy; a.Pause = 0;
            if (Debug) M.Log("an ant went over the edge at " + (int)a.X + "," + (int)a.Y);
        }

        void SpawnTrail()
        {
            FindLedges();
            // the colony lives under the taskbar: found the hill the first time, then trails come from it
            if (hillCls == null && !IsChild)
            {
                Ledge tb = new Ledge(); bool any = false; float bd = float.MaxValue;
                foreach (var l in ledges) if (l.Cls != null && l.B - l.A > 300) { float dd = Math.Abs(M.Clamp(Sp.Pos.X, l.A, l.B) - Sp.Pos.X); if (dd < bd) { bd = dd; tb = l; any = true; } }
                if (any)
                {
                    hillCls = tb.Cls; hillOff = M.R(0.12f, 0.88f) * (tb.B - tb.A); hillFood = 0;
                    M.Log("ANTS: a colony has moved in under the taskbar and built a hill"); Think("ants moved in", 3);
                    Journal.Milestone("anthill", "Ants built a hill on the taskbar"); SaveSelf();
                    antSegT = 0; foreach (var l in ledges) if (l.Cls == hillCls) { nestH = l.H; nestSide = 0; nestY = l.C; nestX = l.A + hillOff; nestOpen = true; nestLost = false; hillHere = true; }
                }
            }
            if (hillCls != null && hillHere && !nestLost && (M.Chance(0.8f) || IsChild))
            {
                float d0 = M.Chance(0.5f) ? 1 : -1; int m = 3 + (int)(3 * HillSize) + M.Rng.Next(0, 4);
                float stay0 = M.R(70, 160);
                for (int i = 0; i < m; i++) { var a = NewAnt(i % 3 == 2 ? -d0 : d0); a.Delay = i * M.R(0.7f, 1.8f); a.HomeT = stay0 + M.R(-15, 25); a.Leader = i == 0; Ants.Add(a); }
                M.Log("a trail of " + m + " ants comes out of the anthill");
                return;
            }
            // a long ledge somewhere near: a window top
            var c = new List<Ledge>();
            foreach (var l in ledges) if (l.B - l.A > 400 && V2.Dist(new V2(M.Clamp(Sp.Pos.X, l.A, l.B), l.C), Sp.Pos) < 1400) c.Add(l);
            if (c.Count == 0) return;
            var seg = c[M.Rng.Next(c.Count)];
            float dir = M.Chance(0.5f) ? 1 : -1; int n = M.Rng.Next(5, 12);
            // the nest crack opens a little in from the end they set out from
            nestH = seg.H; nestSide = seg.Side; nestOff = dir > 0 ? M.R(8, 40) : seg.B - seg.A - M.R(8, 40);
            nestX = seg.A + nestOff; nestY = seg.C; nestOpen = true; nestLost = false; if (hillCls != null) return;   // (the hill's own ledge is gone; wait for it)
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
        // an ant walking into silk where a web comes down to its ledge can get stuck in it, and then it's prey like
        // any other: struggling, shaking the web, waiting for the spider
        void AntsInSilk(float dt)
        {
            if (ActiveSprings.Count == 0) return;
            foreach (var a in Ants)
            {
                if (a.Gone || a.Falling || a.Delay > 0 || a.Home) continue;
                V2 p = new V2(a.X, a.Y - 2);
                foreach (var s in ActiveSprings)
                {
                    if (s.Kind == 3 || s.W.Dragline) continue;
                    float t, d = M.SegDist(p, s.A.P, s.B.P, out t);
                    if (d > 2.5f) continue;
                    float stick = (s.Kind == 2 ? 0.9f * s.W.Stick : 0.12f) * (a.Soldier ? 0.6f : 1);
                    if (!M.Chance(stick * dt * 3)) continue;
                    var f = new Fly { Kind = "ant", P = p, Sp = s, St = t, Struggle = 0.2f };
                    Flies.Add(f); a.Gone = true;
                    if (a.Carry != null) { a.Carry.Landed = false; a.Carry.Vel = new V2(0, 0); a.Carry = null; }
                    if (Debug) M.Log("an ant got stuck in the silk at " + (int)p.X + "," + (int)p.Y);
                    break;
                }
            }
        }

        void DrawAnts(uint halo)
        {
            uint body = Canvas.Col(255, 62, 30, 20), leg = Canvas.Col(230, 55, 28, 18);
            if (hillCls != null && hillHere) DrawHill(halo);
            else if (nestOpen && !nestLost)
            {
                // the nest: a dark crack with a few grains of dug-out dirt either side
                uint dirt = Canvas.Col(220, 96, 70, 48), hole = Canvas.Col(255, 24, 16, 12);
                Cv.Ellipse(new V2(nestX, nestY - 0.6f), new V2(1, 0), new V2(0, -1), 2.6f, 1.1f, 10, hole, halo);
                for (int i = 0; i < 4; i++) { float o = (i < 2 ? -1 : 1) * (3.5f + 1.6f * (i % 2)); Cv.Ellipse(new V2(nestX + o, nestY - 0.8f), new V2(1, 0), new V2(0, -1), 0.9f, 0.7f, 6, dirt, halo); }
            }
            const float z = 0.75f;
            DrawAntsOnly(halo, z, body, leg);
            DrawLoads(halo, z);
        }

        // the anthill: a little dome of dug-out grains sitting on the taskbar, with a dark entrance on top and
        // spilled crumbs either side; it gets bigger as the colony is fed
        void DrawHill(uint halo)
        {
            float s = HillSize, W = 8 + 5 * s, H = 4 + 2.4f * s;
            uint dirt = Canvas.Col(255, 120, 88, 58), dark = Canvas.Col(255, 84, 60, 40), light = Canvas.Col(255, 156, 120, 82), hole = Canvas.Col(255, 22, 14, 10);
            for (int y = 0; y <= (int)H; y++)
            {
                float f = y / H, hw = W * (float)Math.Sqrt(Math.Max(0, 1 - f * f));
                Cv.Line(new V2(nestX - hw, nestY - y), new V2(nestX + hw, nestY - y), y < H * 0.35f ? dark : dirt, halo);
            }
            var r = new Random(7);
            for (int i = 0; i < (int)(10 * s); i++)
            {
                float u = (float)(r.NextDouble() * 2 - 1), v = (float)r.NextDouble();
                float hw = W * (float)Math.Sqrt(Math.Max(0, 1 - v * v));
                Cv.Dot(new V2(nestX + u * hw * 0.9f, nestY - v * H * 0.9f), i % 3 == 0 ? dark : light, 0);
            }
            for (int i = 0; i < 6; i++) { float o = (i % 2 == 0 ? -1 : 1) * (W + 1.5f + 2.2f * (i / 2)); Cv.Dot(new V2(nestX + o, nestY - 0.5f), dirt, halo); }
            foreach (var c in crumbs) Cv.Dot(new V2(nestX + c[0], nestY - 0.5f), c[1] < 300 ? light : dirt, halo);     // freshly dug grains
            Cv.Ellipse(new V2(nestX, nestY - H + 0.6f), new V2(1, 0), new V2(0, -1), 1.6f + 0.3f * s, 0.9f, 8, hole, 0);
            Cv.Line(new V2(nestX - 1.2f, nestY - H + 0.6f), new V2(nestX + 1.2f, nestY - H + 0.6f), hole, 0);
        }

        // an ant side-on: head with elbowed antennae, a narrow-waisted body and a big gaster; three legs a side moving in
        // alternating tripods (the far side's drawn fainter). Climbing a stem she's turned along it; carrying, the load
        // is held up over her head.
        void DrawAntsOnly(uint halo, float z, uint body, uint leg)
        {
            uint legFar = Canvas.Col(150, 70, 36, 24), grain = Canvas.Col(255, 156, 120, 82), nectar = Canvas.Col(255, 150, 82, 36);
            foreach (var a in Ants)
            {
                if (a.Delay > 0) continue;
                V2 f, u, p;
                if (a.Stem != null)
                {
                    V2 sd = (a.Stem.Head - a.Stem.Base).Norm(); f = a.ClimbV < 0 ? -sd : sd; u = f.Right(); if (u.X < 0) u = -u;
                    p = new V2(a.X, a.Y) + u * (2.4f * z);
                }
                else if (a.Falling) { f = new V2((float)Math.Cos(a.Spin), (float)Math.Sin(a.Spin)) * a.Dir; u = f.Right(); p = new V2(a.X, a.Y - 3.2f * z); }
                else { f = new V2(a.Dir, 0); u = new V2(0, -1); p = new V2(a.X, a.Y - 3.2f * z + 0.25f * (float)Math.Sin(a.Phase * 0.5f)); }
                bool moving = a.Falling || (a.Pause <= 0 && a.Groom <= 0 && (a.Haul == null || (a.Haul.Moving && a.Haul.Crew.Count >= a.Haul.Need)) && (a.Stem == null || a.Sip <= 0));
                bool tugging = a.Haul != null && a.Haul.Crew.Count < a.Haul.Need;
                if (!Cv.Halo || halo != 0)
                    for (int side = 1; side >= 0; side--)
                        for (int k = 0; k < 3; k++)
                        {
                            float ph = a.Phase + (k == 1 ? 3.14159f : 0) + (side == 1 ? 3.14159f : 0);
                            float sw = moving ? (float)Math.Sin(ph) * 1.4f : tugging ? (float)Math.Sin(ph) * 0.5f : 0;
                            float lift = moving ? Math.Max(0, (float)Math.Cos(ph)) * 1.0f : 0;
                            if (a.Falling) { sw = (float)Math.Sin(ph * 2) * 1.6f; lift = 1.2f; }
                            V2 hip = p + f * ((0.9f - k * 0.9f) * z) - u * (0.3f * z);
                            float reach = k == 0 ? 2.5f : k == 1 ? 0.3f : -2.6f;
                            V2 foot = hip + f * ((reach + sw + (side == 1 ? 0.4f : 0)) * z) - u * ((3.3f - lift) * z);
                            V2 knee = V2.Lerp(hip, foot, 0.42f) + u * (1.4f * z) + f * ((k == 0 ? 0.6f : k == 2 ? -0.6f : 0) * z);
                            uint lc = side == 1 ? legFar : leg;
                            Cv.Line(hip, knee, lc, side == 0 ? halo : 0); Cv.Line(knee, foot, lc, side == 0 ? halo : 0);
                        }
                // antennae: a long scape up from the head, then the elbow and the feeling tip
                float feel = (a.Pause > 0 || a.Sip > 0 || tugging || a.Groom > 0) ? (float)Math.Sin(a.Phase * 6) * 0.9f : (float)Math.Sin(a.Phase * 0.7f) * 0.3f;
                V2 head = p + f * (3.9f * z);
                for (int k = 0; k < 2; k++)
                {
                    V2 sc = head + f * (0.8f * z) + u * (0.6f * z), el = sc + f * ((0.5f + k * 0.3f) * z) + u * (1.7f * z);
                    V2 tip = el + f * ((2.0f - k * 0.3f) * z) + u * ((-0.2f + feel * (k == 0 ? 1 : -0.7f)) * z);
                    if (a.Groom > 0 && k == 0) tip = el + f * (0.4f * z) - u * (1.2f * z);       // drawn down through the forelegs
                    Cv.Line(sc, el, leg, k == 0 ? halo : 0); Cv.Line(el, tip, leg, k == 0 ? halo : 0);
                }
                Cv.Ellipse(head, f, u, 1.5f * z, 1.35f * z, 8, body, halo);
                Cv.Line(head + f * (1.3f * z), head + f * (2.4f * z) - u * (0.5f * z), leg, 0);                 // mandibles
                Cv.Ellipse(p + f * (1.2f * z), f, u, 1.9f * z, 1.05f * z, 8, body, halo);                      // thorax
                Cv.Dot(p - f * (1.1f * z) + u * (0.2f * z), body, halo);                                     // the waist
                bool full = a.Nectar;
                Cv.Ellipse(p - f * ((full ? 3.3f : 3.0f) * z) + u * (0.5f * z), f, u, (full ? 3.0f : 2.6f) * z, (full ? 2.4f : 2.0f) * z, 10, full ? nectar : body, halo);
                if (full && !Cv.Halo) Cv.Dot(p - f * (3.3f * z) + u * (1.0f * z), Canvas.Col(255, 220, 160, 90), 0);   // a shine on the swollen gaster
                if (a.Grain && !Cv.Halo) Cv.Dot(head + f * (2.6f * z) - u * (0.3f * z), grain, 0);
            }
        }
    }

    partial class Brain
    {
        float antCd;

        // soldier ants biting: back off, away from their hill
        public void AntBitten(V2 hill)
        {
            if (Prio >= 4 || State == "flee") return;
            Cleanup(); stack.Clear(); waiting = false;
            stack.Push(Wrap(AntRetreat(hill), 4, "flee"));
            antCd = g.Time + 60;                                   // and leave the ants alone for a while
        }

        // bitten: get well clear of the hill (not just a step or two), then stop and clean the bite off;
        // only once she's safe does she go back to whatever else she was going to do
        IEnumerator AntRetreat(V2 hill)
        {
            for (int k = 0; k < 4 && V2.Dist(sp.Pos, hill) < 330; k++)
            {
                State = "flee";
                var s = g.NearestSeg(sp.Pos, 14);
                if (s == null || s.Len < 40) break;
                float a = s.Along(sp.Pos), dir = a >= s.Along(hill) ? 1 : -1;
                float target = a + dir * M.R(160, 260);
                if (target < s.A + 10 || target > s.B - 10) target = a - dir * M.R(160, 260);
                target = M.Clamp(target, s.A + 10, s.B - 10);
                yield return GoSurf(s, target, 260);
                if (sp.Interrupted) yield break;
                yield return Still(M.R(0.3f, 0.8f));                 // a glance back
            }
            State = "groom";
            g.Think(M.Chance(0.5f) ? "ouch" : "stupid ants", 1.6f);
            sp.Wiggle = true; sp.HasFocus = true; sp.Focus = sp.Pos + sp.F * (6 * sp.S);
            yield return Wait(M.R(1.5f, 3f));
            sp.Wiggle = false; sp.HasFocus = false;
        }

        // still near a hill that has just bitten her: move off before settling to anything
        public bool NearAngryHill(out V2 hill)
        {
            return g.HillAt(out hill) && g.Time < antCd && V2.Dist(sp.Pos, hill) < 330;
        }

        // ants within reach of a spider that hunts on foot
        Ant AntTarget(float r)
        {
            if (g.Time < antCd || !(g.IsJumper || g.IsCobweb) || g.Energy > 92 || sp.Mode != SMode.Walk) return null;
            var a = g.NearAnt(sp.Pos, r);
            // a jumper is clever about it: she picks off stragglers, never one right by the hill
            V2 h;
            if (a != null && g.IsJumper && g.HillAt(out h) && (V2.Dist(new V2(a.X, a.Y), h) < 170 || V2.Dist(sp.Pos, h) < 140)) return null;
            return a;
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
