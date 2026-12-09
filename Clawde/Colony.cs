// The ant colony's work, beyond wandering: carrying things together, scent trails, calling for help, nectar runs up
// flower stems, and the diggers' dirt heap.
// A forager that finds something too big for one (a leaf off the hub's tree, a wrapped prey bundle the spider
// dropped) starts tugging at it. If no one comes she hurries home laying a scent trail and brings out recruits, who
// follow the trail out; ants passing by on the same ledge come straight over. Once enough have hold of it they carry
// it home together in stop-start heaves: half of them walking backwards, the odd tug-of-war wobble. A load that
// reaches the end of a window top goes over the edge, and the crew climbs down after it. Foragers coming home fed
// lay trail too, and tell whoever they meet where the food was. Small things (a petal, a seed) one ant carries.
// Foragers climb the stems of flowers in bloom to drink, then come home with swollen gasters.
using System;
using System.Collections.Generic;
using SpiderShared;

namespace DeskSpider
{
    partial class Game
    {
        readonly HashSet<int> takenLitter = new HashSet<int>();

        // ---- what the hub says is growing and lying about
        public void GardenMsg(Dictionary<string, object> m)
        {
            foreach (var f in gFlowers.Values) f.Seen = false;
            foreach (var o in J.A(J.Get(m, "flowers")) ?? new object[0])
            {
                var d = o as Dictionary<string, object>; if (d == null) continue;
                int id = J.I(d, "id", -1); GFlower f;
                if (!gFlowers.TryGetValue(id, out f)) { f = new GFlower(); f.Id = id; gFlowers[id] = f; }
                double x, y; J.Vec(J.Get(d, "base"), out x, out y); f.Base = new V2((float)x, (float)y);
                J.Vec(J.Get(d, "head"), out x, out y); f.Head = new V2((float)x, (float)y);
                f.Stage = J.S(d, "stage"); f.Nectar = (float)J.D(d, "nectar", 0); f.Seen = true;
            }
            var gone = new List<int>(); foreach (var kv in gFlowers) if (!kv.Value.Seen) gone.Add(kv.Key);
            foreach (var id in gone) gFlowers.Remove(id);
            gLitter.Clear();
            var live = new HashSet<int>();
            foreach (var o in J.A(J.Get(m, "litter")) ?? new object[0])
            {
                var d = o as Dictionary<string, object>; if (d == null) continue;
                int id = J.I(d, "id", -1); live.Add(id); if (takenLitter.Contains(id)) continue;
                var g = new GLitter(); g.Id = id; g.Kind = J.S(d, "kind") ?? "leaf"; g.Size = (float)J.D(d, "size", 1);
                double x, y; J.Vec(J.Get(d, "pos"), out x, out y); g.P = new V2((float)x, (float)y);
                var c = J.A(J.Get(d, "rgb")); g.Col = c != null && c.Length >= 3 ? Canvas.Col(255, (int)J.Num(c[0], 120), (int)J.Num(c[1], 120), (int)J.Num(c[2], 60)) : Canvas.Col(255, 120, 140, 60);
                gLitter.Add(g);
            }
            takenLitter.RemoveWhere(id => !live.Contains(id));
        }

        // ---- loads
        bool OnNest(Load L) { return nestOpen && !nestLost && L.Hwnd == nestH && L.Side == nestSide && Math.Abs(L.Y - nestY) < 2; }
        float HomeDir(float x, IntPtr h, int side, float A, float B)
        {
            if (nestOpen && !nestLost && h == nestH && side == nestSide) return nestX > x ? 1 : -1;
            // off the nest's ledge: toward whichever end is nearer the nest (over that edge it goes)
            if (nestOpen && !nestLost) { if (nestX < A) return -1; if (nestX > B) return 1; return nestX > x ? 1 : -1; }
            return x - A < B - x ? -1 : 1;
        }
        Load NewLoad(Ant a, string kind, int need, float size, uint col)
        {
            var L = new Load { X = a.X, Y = a.Y, Hwnd = a.Hwnd, Side = a.Side, A = a.A, B = a.B, Kind = kind, Need = need, Size = size, Col = col };
            L.Dir = HomeDir(L.X, L.Hwnd, L.Side, L.A, L.B);
            Loads.Add(L); return L;
        }
        void JoinCrew(Ant a, Load L)
        {
            if (a.Haul == L) return;
            LeaveCrew(a); L.Crew.Add(a); a.Haul = L; a.Tug = 0; a.HasGoal = false; a.Pause = 0; a.Scout = false; a.FoodX = L.X; a.Follow = false; a.Home = false;
        }
        void LeaveCrew(Ant a) { if (a.Haul == null) return; a.Haul.Crew.Remove(a); a.Haul = null; a.Tug = 0; }

        // one of a crew: stands at her place round the load; while there aren't enough of them she tugs at it
        bool CrewAnt(Ant a, float dt)
        {
            var L = a.Haul;
            if (L.Gone || L.Falling) { LeaveCrew(a); return false; }
            int idx = L.Crew.IndexOf(a), n = L.Crew.Count;
            float off = n <= 1 ? (L.Need == 1 ? 0 : -L.Dir * 2.5f) : (idx - (n - 1) / 2f) * 3.4f;
            a.X = L.X + off; a.Y = L.Y; a.Hwnd = L.Hwnd; a.Side = L.Side; a.A = L.A; a.B = L.B;
            a.Dir = idx % 2 == 0 ? L.Dir : -L.Dir;                 // half of them walk backwards, pulling
            if (n >= L.Need) { a.Phase += dt * (L.Moving ? 15 : 2); a.Tug = 0; return true; }
            a.Phase += dt * 5; a.Tug += dt;
            if (!L.Called && idx == 0 && a.Tug > 3) { L.Called = true; CallForHelp(a, L); return false; }
            if (a.Tug > 50) { LeaveCrew(a); a.Home = true; return false; }
            return true;
        }

        void CallForHelp(Ant a, Load L)
        {
            LeaveCrew(a);
            int local = 0;
            foreach (var o in Ants)
                if (o != a && !o.Falling && o.Delay <= 0 && o.Haul == null && o.Stem == null && !o.Soldier && !o.Grain && o.Carry == null && o.Recruit == null
                    && o.Hwnd == L.Hwnd && o.Side == L.Side && Math.Abs(o.Y - L.Y) < 2 && Math.Abs(o.X - L.X) < 260) { o.HasGoal = true; o.GoalX = L.X; o.Home = false; local++; }
            if (OnNest(L))
            {
                a.Recruit = L; a.Home = true; a.HasFood = true; a.FoodX = L.X; a.Pause = 0;
                M.Log("ants: one hurries home to fetch help with a " + L.Kind + (local > 0 ? " (" + local + " nearby come over)" : ""));
            }
            else
            {
                // too far from the hill to fetch anyone: she goes back and keeps at it with whoever's about
                JoinCrew(a, L); a.Tug = -40;
                if (local == 0) L.Need = Math.Max(1, L.Need - 1);
                M.Log("ants: a " + L.Kind + " out on a window top; " + (local > 0 ? local + " come to help" : "she'll drag it"));
            }
        }

        void SendRecruits(Load L)
        {
            if (L.Gone || !hillHere && hillCls != null) return;
            int n = Math.Max(1, L.Need - L.Crew.Count) + M.Rng.Next(0, 2);
            for (int i = 0; i < n; i++) { var a = NewAnt(L.X > nestX ? 1 : -1); a.HasGoal = true; a.GoalX = L.X; a.Follow = true; a.Delay = 0.4f + i * M.R(0.4f, 0.9f); a.HomeT = M.R(80, 140); antsBorn.Add(a); }
            M.Log("ants: " + n + " recruits follow the trail out to the " + L.Kind);
        }

        void UpdateLoads(float dt, bool track)
        {
            float wind = Online ? Wind : 0;
            for (int i = Loads.Count - 1; i >= 0; i--)
            {
                var L = Loads[i]; L.Life += dt;
                L.Crew.RemoveAll(c => c.Gone || c.Haul != L);
                if (L.Gone) { foreach (var c in L.Crew) c.Haul = null; L.Crew.Clear(); Loads.RemoveAt(i); continue; }
                if (L.Life > 480 && !OnNest(L) || L.Life > 900) { L.Gone = true; foreach (var c in L.Crew) { c.Haul = null; c.Home = true; } if (L.H != null) L.H.Landed = true; continue; }
                if (L.Falling)
                {
                    bool leaf = L.Kind == "leaf" || L.Kind == "petal" || L.Kind == "fluff";
                    L.VY += 900 * dt; L.VX += (wind * 0.8f - L.VX) * Math.Min(1, dt * 1.5f); L.VY -= L.VY * Math.Min(1, dt * (leaf ? 3.2f : 1.6f)); L.Spin += dt * 5;
                    float nx = L.X + L.VX * dt, ny = L.Y + L.VY * dt;
                    if (L.VY > 0)
                        foreach (var l in ledges)
                            if (nx >= l.A && nx <= l.B && L.Y <= l.C + 0.5f && ny >= l.C)
                            {
                                ny = l.C; L.Falling = false; L.Hwnd = l.H; L.Side = l.Side; L.A = l.A; L.B = l.B; L.Wait = 0; L.Spin = 0; L.Called = false;
                                L.Dir = HomeDir(nx, l.H, l.Side, l.A, l.B); if (Debug) M.Log("a " + L.Kind + " the ants dropped landed at " + (int)nx + "," + (int)l.C);
                                break;
                            }
                    L.X = nx; L.Y = ny;
                    if (L.Y > World.V.B + 20 || L.X < World.V.L - 40 || L.X > World.V.R + 40) L.Gone = true;
                    SyncHusk(L); continue;
                }
                if (track)
                {
                    bool found = false;
                    foreach (var l in ledges) if (l.H == L.Hwnd && l.Side == L.Side && L.X >= l.A - 30 && L.X <= l.B + 30 && Math.Abs(l.C - L.Y) < 400) { L.Y = l.C; L.A = l.A; L.B = l.B; found = true; break; }
                    if (!found) { TipOver(L, 0); SyncHusk(L); continue; }
                }
                int n = L.Crew.Count;
                if (n >= L.Need && n > 0)
                {
                    L.Wait = 0; L.MoveT -= dt; if (L.Wob > 0) L.Wob -= dt;
                    if (L.MoveT <= 0)
                    {
                        // heave, stop to get a better grip, heave again
                        L.Moving = !L.Moving; L.MoveT = L.Moving ? M.R(0.7f, 2f) : M.R(0.25f, 0.8f);
                        if (L.Moving && n > 1 && M.Chance(0.15f)) L.Wob = M.R(0.3f, 0.7f);    // someone pulling the wrong way
                        if (!L.Moving) L.Dir = HomeDir(L.X, L.Hwnd, L.Side, L.A, L.B);
                    }
                    if (L.Moving)
                    {
                        float sp = L.Need == 1 ? 22 : 10 + 4 * (n - L.Need + 1);
                        L.X += L.Dir * (L.Wob > 0 ? -0.5f : 1) * sp * dt;
                        L.MarkT -= dt; if (L.MarkT <= 0) { L.MarkT = 0.25f; AddMarkAt(L.Hwnd, L.Side, L.X, L.Y); }
                    }
                    L.Ang = L.Moving ? (float)Math.Sin(L.Life * 7) * 0.12f : 0;
                    if (OnNest(L) && Math.Abs(L.X - nestX) < 4) { Deliver(L); continue; }
                    if (L.X < L.A - 1 || L.X > L.B + 1)
                    {
                        if (LedgeBelow(L.X + L.Dir * 8, L.Y)) TipOver(L, L.Dir);
                        else { L.X = M.Clamp(L.X, L.A - 1, L.B + 1); L.Dir = -L.Dir; }    // a sheer drop: back the other way
                    }
                }
                else if (n > 0) { L.Wait += dt; L.Moving = false; if (L.Wait > 25 && L.Need > 1 && L.Called) { L.Need--; L.Wait = 0; M.Log("ants: they'll manage the " + L.Kind + " with " + n); } }
                SyncHusk(L);
            }
        }

        // over the edge with it: the load drops, the crew lets go and climbs down after it
        void TipOver(Load L, float dir)
        {
            L.Falling = true; L.VX = dir * 25; L.VY = -10; L.Moving = false;
            foreach (var c in L.Crew.ToArray()) { LeaveCrew(c); Fall(c, dir * 20 + M.R(-10, 10), -15); }
            M.Log("ants: the " + L.Kind + " goes over the edge");
        }

        void Deliver(Load L)
        {
            L.Gone = true; int n = L.Crew.Count;
            foreach (var c in L.Crew) { c.Gone = true; c.Haul = null; }
            L.Crew.Clear();
            if (L.H != null) Husks.Remove(L.H);
            FoodHome(L.Value, L.X);
            M.Log("ants: " + (n > 1 ? n + " of them" : "one") + " carried a " + L.Kind + " into the hill");
            if (n > 1) Journal.Milestone("ant_team", "Saw ants carry something home together");
        }

        void SyncHusk(Load L)
        {
            if (L.H == null) return;
            L.H.P = new V2(L.X, L.Y - (L.Crew.Count > 0 && !L.Falling ? 5.5f : 1.5f)); L.H.T = Math.Min(L.H.T, 40); L.H.Landed = true;
        }

        // ---- foraging finds: a load to help with, litter from the garden, a flower to climb
        bool Forage(Ant a, float dt)
        {
            foreach (var L in Loads)
                if (!L.Gone && !L.Falling && L.Hwnd == a.Hwnd && L.Side == a.Side && Math.Abs(L.Y - a.Y) < 2 && Math.Abs(L.X - a.X) < 6 && L.Crew.Count < L.Need + 1)
                { JoinCrew(a, L); return true; }
            for (int i = gLitter.Count - 1; i >= 0; i--)
            {
                var g = gLitter[i];
                if (Math.Abs(g.P.X - a.X) > 5 || Math.Abs(g.P.Y - a.Y) > 4) continue;
                gLitter.RemoveAt(i); takenLitter.Add(g.Id);
                int need = g.Kind == "leaf" ? (g.Size > 1.12f ? 3 : 2) : 1;
                var L = NewLoad(a, g.Kind, need, g.Size, g.Col); L.X = g.P.X; L.Value = g.Kind == "leaf" ? 0.8f : g.Kind == "seed" || g.Kind == "fluff" ? 0.5f : 0.3f;
                if (Online) Send(new Dictionary<string, object> { { "type", "take_litter" }, { "id", g.Id } });
                JoinCrew(a, L);
                M.Log("ants: one found a " + g.Kind + (need > 1 ? ", too big to carry alone" : " and picks it up"));
                return true;
            }
            foreach (var f in gFlowers.Values)
                if (f.Stage == "bloom" && f.Nectar > 0.15f && Math.Abs(f.Base.X - a.X) < 2.5f && Math.Abs(f.Base.Y - a.Y) < 4 && !StemBusy(f) && a.Life > 3)
                {
                    a.Stem = f; a.Climb = 0; a.ClimbV = 1; a.Pause = 0;
                    if (Debug) M.Log("an ant climbs a flower stem for nectar");
                    return true;
                }
            // the scent of a flower in bloom close by draws her over
            if (!a.Follow && M.Chance(dt * 0.4f))
                foreach (var f in gFlowers.Values)
                    if (f.Stage == "bloom" && f.Nectar > 0.3f && Math.Abs(f.Base.Y - a.Y) < 4 && Math.Abs(f.Base.X - a.X) < 90 && Math.Abs(f.Base.X - a.X) > 3 && !StemBusy(f)) { a.HasGoal = true; a.GoalX = f.Base.X; break; }
            return false;
        }
        bool StemBusy(GFlower f) { foreach (var o in Ants) if (o.Stem == f) return true; return false; }

        void ClimbStem(Ant a, float dt)
        {
            var f = a.Stem;
            if (!f.Seen) { a.Stem = null; Fall(a, 0, 0); return; }               // the flower's gone: she drops off
            float len = Math.Max(8, V2.Dist(f.Base, f.Head));
            if (a.Sip > 0) { a.Sip -= dt; a.Phase += dt * 1.5f; if (a.Sip <= 0) a.ClimbV = -1; }
            else { a.Climb += a.ClimbV * 17 * a.Stride / len * dt; a.Phase += dt * 15; }
            if (a.Climb >= 0.92f && a.ClimbV > 0) { a.Climb = 0.92f; a.ClimbV = 0; a.Sip = M.R(3, 8); }
            V2 p = V2.Lerp(f.Base, f.Head, a.Climb); a.X = p.X; a.Y = p.Y;
            if (a.Climb <= 0 && a.ClimbV < 0)
            {
                a.Stem = null; a.X = f.Base.X; a.Y = f.Base.Y; a.Nectar = true; a.HasFood = true; a.FoodX = f.Base.X; a.Home = true; a.Pause = M.R(0.2f, 0.5f);
                if (Debug) M.Log("an ant drank at a flower and heads home");
            }
        }

        bool FoodNearHill(out float fx)
        {
            fx = nestX; float bd = 900; bool any = false;
            foreach (var f in gFlowers.Values) if (f.Stage == "bloom" && Math.Abs(f.Base.Y - nestY) < 4) { float d = Math.Abs(f.Base.X - nestX); if (d < bd) { bd = d; fx = f.Base.X; any = true; } }
            foreach (var g in gLitter) if (Math.Abs(g.P.Y - nestY) < 4) { float d = Math.Abs(g.P.X - nestX); if (d < bd) { bd = d; fx = g.P.X; any = true; } }
            foreach (var L in Loads) if (!L.Gone && OnNest(L)) { float d = Math.Abs(L.X - nestX); if (d < bd) { bd = d; fx = L.X; any = true; } }
            return any;
        }

        // ---- scent trails
        void AddMark(Ant a) { AddMarkAt(a.Hwnd, a.Side, a.X, a.Y); }
        void AddMarkAt(IntPtr h, int side, float x, float y) { if (marks.Count > 400) marks.RemoveAt(0); marks.Add(new Mark { H = h, Side = side, X = x, Y = y, S = 1 }); }
        float MarkNear(Ant a, float r)
        {
            float best = 0;
            foreach (var m in marks) if (m.H == a.Hwnd && m.Side == a.Side && Math.Abs(m.Y - a.Y) < 2 && Math.Abs(m.X - a.X) < r && m.S > best) best = m.S;
            return best;
        }
        void UpdateMarks(float dt) { for (int i = marks.Count - 1; i >= 0; i--) { marks[i].S -= dt / 150; if (marks[i].S <= 0) marks.RemoveAt(i); } }

        // ---- drawing the colony's things
        void DrawLoads(uint halo, float z)
        {
            foreach (var L in Loads)
            {
                if (L.H != null || L.Gone) continue;                   // a husk draws itself
                bool held = L.Crew.Count > 0 && !L.Falling;
                V2 p = new V2(L.X, L.Y - (held ? 6.6f * z : 1.0f));
                float ang = L.Falling ? L.Spin : L.Ang;
                V2 ax = V2.FromAngle(ang), ay = ax.Right();
                uint dk = Dim(L.Col, 0.72f);
                if (L.Kind == "leaf")
                {
                    float rx = 3.3f * L.Size, ry = (held ? 1.3f : 1.1f) * L.Size;
                    Cv.FillEllipse(p, ax, ay, rx, ry, L.Col);
                    Cv.Ellipse(p, ax, ay, rx, ry, 8, dk, halo);
                    if (!Cv.Halo) Cv.Line(p - ax * rx, p - ax * (rx + 1.4f), dk, 0);
                }
                else if (L.Kind == "petal") { Cv.FillEllipse(p, ax, ay, 1.6f, 0.9f, L.Col); Cv.Ellipse(p, ax, ay, 1.6f, 0.9f, 6, L.Col, halo); }
                else if (L.Kind == "fluff") { Cv.Dot(p, Canvas.Col(255, 90, 70, 40), halo); for (int i = -1; i <= 1; i++) Cv.Line(p, p + new V2(i * 1.3f, -2.5f), Canvas.Col(230, 250, 250, 246), 0); }
                else Cv.Dot(p, Canvas.Col(255, 80, 60, 36), halo);
            }
            if (Debug && !Cv.Halo) foreach (var m in marks) Cv.Dot(new V2(m.X, m.Y + 1), Canvas.Col((int)(90 * m.S), 255, 220, 120), 0);
        }
        static uint Dim(uint c, float k)
        {
            uint a = c >> 24, r = (c >> 16) & 255, g = (c >> 8) & 255, b = c & 255;
            return (a << 24) | ((uint)(r * k) << 16) | ((uint)(g * k) << 8) | (uint)(b * k);
        }
    }
}
