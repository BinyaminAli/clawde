// The garden: plants that grow along the top of the taskbar (or a bare screen bottom), shared by every spider.
// Tufts of grass, wildflowers that bud, bloom, set seed and wither, and now and then a small tree. Bees and
// butterflies come by day to drink from the flowers and carry pollen between flowers of one colour; a pollinated
// flower goes to seed, and its seeds drift on the wind and sprout where they land on the ground. The tree drops its
// old leaves (more in a gust, most in autumn). They tumble down, catch in webs for a while, lie on window tops and
// the taskbar, get kicked up by a quick pointer, crumble away, or get carried off by the ants. Saved between runs.
using System;
using System.Collections.Generic;
using System.IO;
using SpiderShared;

namespace SpiderArena
{
    class TSeg { public float AX, AY, BX, BY, W, Born, Span; }
    class TSlot { public float X, Y, Ang, Born, Size; public bool Has; public double Age, Life; }
    class Plant
    {
        public int Id, Seed, Hue; public string Kind, Stage = "grow";
        public double X, Y, H, Lean, Grow, StageT, Nectar, Age, Wilt, StageAge; public bool Here, Pollinated; public int SeedsLeft; public string LastStage;
        public List<TSeg> Segs; public List<TSlot> Slots;
        public double HX, HY;              // where the flower head is this frame
    }
    class HLeaf
    {
        public int Id, Hue = -1, R, G, B; public string Kind = "leaf", State = "fall";
        public double X, Y, VX, VY, Ang, Spin, Ph, T, Life, Size = 1, WebT, St; public int Owner = -1, Spring = -1; public string Web;
    }

    static partial class Hub
    {
        static List<Plant> plants = new List<Plant>();
        static List<HLeaf> leaves = new List<HLeaf>();
        static List<double[]> grounds = new List<double[]>();     // x0, x1, y: where plants can root
        static int nextPlant = 1, nextLeaf = 1;
        static bool gardenLoaded; static double gardenSaveT = 60, gardenMsgT, polT = 20;

        // petal and centre colours: white, yellow (a dandelion: it goes to a puff), pink, violet, red, blue
        static readonly int[][] petalRgb = { new[] { 246, 246, 240 }, new[] { 250, 212, 50 }, new[] { 242, 140, 182 }, new[] { 168, 116, 222 }, new[] { 222, 62, 52 }, new[] { 104, 144, 236 } };
        static readonly int[][] centreRgb = { new[] { 232, 190, 40 }, new[] { 214, 150, 30 }, new[] { 250, 220, 96 }, new[] { 250, 232, 120 }, new[] { 40, 30, 30 }, new[] { 64, 60, 126 } };
        static uint cStem = Canvas.Col(255, 74, 128, 58), cStemDk = Canvas.Col(255, 54, 98, 44), cBark = Canvas.Col(255, 98, 70, 48), cBarkDk = Canvas.Col(255, 70, 50, 34),
            cDead = Canvas.Col(255, 132, 104, 64), cPlantHalo = Canvas.Col(60, 255, 255, 255), cFluff = Canvas.Col(220, 250, 250, 246);

        static string GardenFile { get { return Path.Combine(Plat.DataDir, Rules.Port == 47800 ? "garden.json" : "garden_" + Rules.Port + ".json"); } }

        // ---------------------------------------------------------------- the ground
        static void FindGround()
        {
            var g = new List<double[]>();
            foreach (var m in mons)
            {
                bool any = false;
#if !MAC
                for (int i = 0; i < occluders.Count; i++)
                {
                    var t = occluders[i]; if (!trayRects.Contains(t)) continue;
                    double cx = (t[0] + t[2]) / 2;
                    if (cx < m[0] || cx >= m[2] || t[1] < (m[1] + m[3]) / 2 || t[2] - t[0] < (t[3] - t[1]) * 2) continue;   // a bottom taskbar on this screen
                    bool covered = false; for (int j = 0; j < i; j++) if (Inside(occluders[j], cx, t[1] + 4, 0)) covered = true;   // a fullscreen window over it
                    any = true; if (!covered) g.Add(new double[] { Math.Max(t[0], m[0]), Math.Min(t[2], m[2]), Math.Min(t[1], m[3] - 2) });
                }
#endif
                if (any) continue;
                bool full = false; foreach (var r in occluders) if (r[0] <= m[0] + 1 && r[1] <= m[1] + 1 && r[2] >= m[2] - 1 && r[3] >= m[3] - 1) full = true;
                if (!full) g.Add(new double[] { m[0], m[2], m[3] - 1 });
            }
            grounds = g;
        }
        static bool GroundAt(double x, out double y)
        {
            foreach (var g in grounds) if (x >= g[0] + 6 && x <= g[1] - 6) { y = g[2]; return true; }
            y = 0; return false;
        }

        // ---------------------------------------------------------------- planting
        static Plant NewPlant(string kind, double x, int hue)
        {
            var p = new Plant(); p.Id = nextPlant++; p.Kind = kind; p.X = x; p.Seed = rng.Next(1, 1 << 30); p.Hue = hue;
            p.Lean = R(-0.18, 0.18);
            p.H = kind == "tree" ? R(150, 200) : kind == "grass" ? R(12, 24) : R(34, 86);
            if (kind == "tree") BuildTree(p);
            plants.Add(p); return p;
        }

        static void PlantGarden()
        {
            double longest = 0; double[] main = null; foreach (var g in grounds) if (g[1] - g[0] > longest) { longest = g[1] - g[0]; main = g; }
            foreach (var g in grounds)
            {
                double L = g[1] - g[0]; if (L < 300) continue;
                if (g == main && L > 800)
                {
                    double x = rng.Next(2) == 0 ? g[0] + L * R(0.06, 0.2) : g[1] - L * R(0.06, 0.2);
                    var t = NewPlant("tree", x, 0); t.Grow = R(0.7, 0.85);
                    foreach (var s in t.Slots) if (s.Born <= t.Grow && rng.NextDouble() < SeasonLeaves()) { s.Has = true; s.Life = LeafLife(); s.Age = R(0, s.Life * 0.8); }
                }
                int nf = (int)Math.Max(3, Math.Min(9, L / 220)), favourite = rng.Next(petalRgb.Length);
                for (int i = 0; i < nf; i++)
                {
                    var p = NewPlant("flower", R(g[0] + 30, g[1] - 30), rng.NextDouble() < 0.4 ? favourite : rng.Next(petalRgb.Length));
                    double r = rng.NextDouble();
                    if (r < 0.25) { p.Grow = R(0.3, 0.9); }
                    else if (r < 0.4) { p.Grow = 1; p.Stage = "bud"; p.StageT = R(20, 120); }
                    else { p.Grow = 1; p.Stage = "bloom"; p.StageT = R(300, 1100); p.Nectar = R(0.5, 1); }
                }
                int ng = (int)Math.Max(3, Math.Min(14, L / 150));
                for (int i = 0; i < ng; i++) { var p = NewPlant("grass", R(g[0] + 20, g[1] - 20), 0); p.Grow = R(0.5, 1); }
            }
            Log("garden planted: " + plants.Count + " plants");
        }

        // a little tree, grown from its seed: a trunk forking into branches, leaves at the twigs
        static void BuildTree(Plant p)
        {
            var r = new Random(p.Seed); p.Segs = new List<TSeg>(); p.Slots = new List<TSlot>();
            Branch(r, p, 0, 0, -Math.PI / 2 + p.Lean * 0.6, (float)(p.H * 0.36), 5.5f, 0, 0);
        }
        static void Branch(Random r, Plant p, float x, float y, double ang, float len, float w, int depth, float born)
        {
            float bx = x + (float)Math.Cos(ang) * len, by = y + (float)Math.Sin(ang) * len, span = 0.16f + 0.05f * depth;
            p.Segs.Add(new TSeg { AX = x, AY = y, BX = bx, BY = by, W = w, Born = born, Span = span });
            if (depth >= 2)
                for (int k = 0; k < 2; k++)
                {
                    float u = (float)(0.35 + 0.5 * r.NextDouble());
                    p.Slots.Add(new TSlot { X = x + (bx - x) * u + (float)(r.NextDouble() * 6 - 3), Y = y + (by - y) * u + (float)(r.NextDouble() * 4 - 3), Ang = (float)(r.NextDouble() * 6.28), Born = Math.Min(0.97f, born + span), Size = (float)(0.9 + 0.35 * r.NextDouble()) });
                }
            if (depth >= 4 || len < 9)
            {
                int n = 3 + r.Next(3);
                for (int k = 0; k < n; k++)
                    p.Slots.Add(new TSlot { X = bx + (float)(r.NextDouble() * 10 - 5), Y = by + (float)(r.NextDouble() * 8 - 5), Ang = (float)(r.NextDouble() * 6.28), Born = Math.Min(0.97f, born + span), Size = (float)(0.9 + 0.4 * r.NextDouble()) });
                return;
            }
            int kids = depth == 0 ? 3 : 2 + (r.NextDouble() < 0.45 ? 1 : 0);
            for (int k = 0; k < kids; k++)
            {
                double spread = kids == 1 ? 0 : (k / (double)(kids - 1) - 0.5) * (depth == 0 ? 1.5 : 1.2);
                double a = ang + spread + (r.NextDouble() - 0.5) * 0.5;
                a += (-Math.PI / 2 - a) * 0.18;                       // branches reach for the light
                Branch(r, p, bx, by, a, len * (float)(0.66 + 0.14 * r.NextDouble()), Math.Max(1, w * 0.66f), depth + 1, born + span * 0.75f);
            }
        }

        static double SeasonLeaves() { var s = SeasonName; return s == "winter" ? 0.6 : s == "autumn" ? 0.75 : 1; }
        static double LeafLife() { var s = SeasonName; return R(500, 1400) * (s == "autumn" ? 0.45 : s == "winter" ? 0.7 : 1); }

        // ---------------------------------------------------------------- the garden's day
        static void Garden(double dt)
        {
            if (mons.Count == 0) return;
            if (!gardenLoaded) { gardenLoaded = true; LoadGarden(); }
            if (plants.Count == 0 && grounds.Count > 0 && clients.Count > 0) PlantGarden();
            gardenSaveT -= dt; if (gardenSaveT <= 0) { gardenSaveT = 60; SaveGarden(); }
            double windNow = wind + gust;
            int flowersHere = 0;
            for (int i = plants.Count - 1; i >= 0; i--)
            {
                var p = plants[i]; double gy;
                p.Here = GroundAt(p.X, out gy); if (p.Here) p.Y = gy;
                p.Age += dt;
                if (p.Kind == "grass") { p.Grow = Math.Min(1, p.Grow + dt / 600); continue; }
                if (p.Kind == "tree") { TreeLife(p, dt, windNow); continue; }
                if (p.Here) flowersHere++;
                // a flower's life: grow, bud, bloom (making nectar), then seed if it was pollinated, then wither away
                p.StageT -= dt; p.StageAge += dt;
                if (p.Stage != p.LastStage) { if (p.LastStage != null) p.StageAge = 0; p.LastStage = p.Stage; }
                if (p.Stage == "grow") { p.Grow = Math.Min(1, p.Grow + dt / (500 + p.Seed % 400) * (rain > 0.2 ? 1.6 : 1)); if (p.Grow >= 1) { p.Stage = "bud"; p.StageT = R(90, 200); } }
                else if (p.Stage == "bud") { if (p.StageT <= 0) { p.Stage = "bloom"; p.StageT = R(600, 1200); p.Nectar = 0.6; } }
                else if (p.Stage == "bloom")
                {
                    p.Nectar = Math.Min(1, p.Nectar + dt * 0.012 * (Light > 0.3 ? 1 : 0.3));
                    if (p.StageT <= 0)
                    {
                        DropPetals(p, 5 + p.Seed % 3);
                        if (p.Pollinated || rng.NextDouble() < 0.25) { p.Stage = "seed"; p.StageT = R(240, 480); p.SeedsLeft = 4 + rng.Next(5); }
                        else { p.Stage = "wither"; p.StageT = R(120, 240); }
                    }
                }
                else if (p.Stage == "seed")
                {
                    // the seeds go one by one, sooner in a breeze
                    if (p.SeedsLeft > 0 && rng.NextDouble() < dt * (0.012 + Math.Abs(windNow) * 0.0012) && p.Here) { p.SeedsLeft--; ReleaseSeed(p); }
                    if (p.StageT <= 0 || p.SeedsLeft <= 0) { p.Stage = "wither"; p.StageT = R(120, 240); }
                }
                else if (p.Stage == "wither")
                {
                    p.Wilt = Math.Min(1, p.Wilt + dt / 90);
                    if (p.StageT <= 0) { plants.RemoveAt(i); if (rng.NextDouble() < 0.5 && p.Here) Fallen(p.X, p.Y - p.H * 0.4, "leaf", 132, 110, 70, 0.8); continue; }
                }
                FlowerHead(p, windNow);
            }
            // a ground with hardly any flowers gets a seed blown in from somewhere now and then
            if (flowersHere < 3 && grounds.Count > 0 && rng.NextDouble() < dt / 300)
            {
                var g = grounds[rng.Next(grounds.Count)]; var p = NewPlant("flower", R(g[0] + 30, g[1] - 30), rng.Next(petalRgb.Length)); p.Grow = 0.05;
            }
            Leaves(dt, windNow);
            Pollinators(dt);
            gardenMsgT -= dt;
            if (gardenMsgT <= 0) { gardenMsgT = 1; GardenMsg(); }
        }

        static void TreeLife(Plant p, double dt, double windNow)
        {
            p.Grow = Math.Min(1, p.Grow + dt / 7200);
            double cap = SeasonLeaves(), regrow = SeasonName == "spring" ? 2 : SeasonName == "winter" ? 0.3 : 1;
            int has = 0, can = 0; foreach (var s in p.Slots) if (s.Born <= p.Grow) { can++; if (s.Has) has++; }
            for (int k = 0; k < p.Slots.Count; k++)
            {
                var s = p.Slots[k]; if (s.Born > p.Grow) continue;
                if (!s.Has)
                {
                    if (has < can * cap && rng.NextDouble() < dt / 90 * regrow) { s.Has = true; s.Age = 0; s.Life = LeafLife(); has++; }
                    continue;
                }
                s.Age += dt;
                bool drop = s.Age > s.Life;
                if (!drop && Math.Abs(windNow) > 45 && s.Age > s.Life * 0.55 && rng.NextDouble() < dt * 0.06 * (Math.Abs(windNow) - 40) / 30) drop = true;   // a gust takes the old ones
                if (!drop && rng.NextDouble() < dt / 3000) drop = true;          // now and then a green one, for no reason
                if (drop && p.Here)
                {
                    s.Has = false; has--;
                    int r, g, b; LeafRgb(s.Age / s.Life, p.Seed + k, out r, out g, out b);
                    V2 w = TreePoint(p, s.X, s.Y, windNow);
                    var l = Fallen(w.X, w.Y, "leaf", r, g, b, s.Size); l.Ang = s.Ang;
                }
            }
        }

        // a leaf's colour with age: green, then (the last part of its life) yellow, orange, brown
        static void LeafRgb(double age, int seed, out int r, out int g, out int b)
        {
            double k = Math.Max(0, Math.Min(1, (age - 0.75) / 0.25));
            int v = seed % 3; r = 80 + v * 12; g = 146 + v * 8; b = 58;
            bool autumn = SeasonName == "autumn" && seed % 4 == 0;
            int tr = autumn ? 206 : 222, tg = autumn ? 92 : (seed % 2 == 0 ? 178 : 132), tb = 46;
            r = (int)(r + (tr - r) * k); g = (int)(g + (tg - g) * k); b = (int)(b + (tb - b) * k);
        }

        static V2 TreePoint(Plant p, float lx, float ly, double windNow)
        {
            double h = Math.Max(0, -ly / p.H);
            double sway = windNow * 0.06 + Math.Sin(T * 1.3 + p.Seed % 100) * (0.4 + Math.Abs(windNow) / 50);
            return new V2((float)(p.X + lx + sway * Math.Pow(h, 1.6)), (float)(p.Y + ly));
        }

        // the stem bows with the breeze and its own lean; a withering flower droops its head
        static V2 StemPoint(Plant p, double t, double windNow)
        {
            double h = p.H * Math.Min(1, 0.15 + 0.85 * p.Grow);
            double sway = windNow * 0.05 * (p.H / 60) + Math.Sin(T * 1.7 + p.Seed % 100) * (0.3 + Math.Abs(windNow) / 70);
            double x = p.X + (p.Lean * h + sway) * t * t, y = p.Y - h * t;
            if (p.Wilt > 0) { x += p.Wilt * h * 0.45 * Math.Pow(t, 3) * (p.Lean >= 0 ? 1 : -1); y += p.Wilt * h * 0.35 * t * t; }
            return new V2((float)x, (float)y);
        }
        static void FlowerHead(Plant p, double windNow) { var hd = StemPoint(p, 1, windNow); p.HX = hd.X; p.HY = hd.Y; }

        static HLeaf Fallen(double x, double y, string kind, int r, int g, int b, double size)
        {
            if (leaves.Count > 140) { for (int i = 0; i < leaves.Count; i++) if (leaves[i].State == "rest") { leaves.RemoveAt(i); break; } }
            var l = new HLeaf(); l.Id = nextLeaf++; l.Kind = kind; l.X = x; l.Y = y; l.R = r; l.G = g; l.B = b; l.Size = size;
            l.Ph = R(0, 6.28); l.Spin = R(-3, 3); l.VX = R(-10, 10); l.VY = kind == "fluff" ? -R(5, 20) : 0;
            leaves.Add(l); return l;
        }
        static void DropPetals(Plant p, int n)
        {
            if (!p.Here) return;
            var c = petalRgb[p.Hue % petalRgb.Length];
            for (int i = 0; i < n; i++) { var l = Fallen(p.HX + R(-2, 2), p.HY + R(-2, 1), "petal", c[0], c[1], c[2], 1); l.Life = R(60, 150); }
        }
        static void ReleaseSeed(Plant p)
        {
            bool puff = p.Hue == 1;
            var l = Fallen(p.HX, p.HY, puff ? "fluff" : "seed", 90, 70, 40, 1); l.Hue = p.Hue;
            if (rng.NextDouble() < 0.08) l.Hue = rng.Next(petalRgb.Length);   // the odd sport
            if (!puff) { l.VX = R(-30, 30); l.VY = -R(10, 40); }
        }

        // ---------------------------------------------------------------- things that fall: leaves, petals, seeds
        static void Leaves(double dt, double windNow)
        {
            for (int i = leaves.Count - 1; i >= 0; i--)
            {
                var l = leaves[i]; l.T += dt;
                if (l.State == "fall")
                {
                    bool fluff = l.Kind == "fluff", seed = l.Kind == "seed";
                    double term = fluff ? 14 : seed ? 90 : l.Kind == "petal" ? 32 : 46;
                    l.Ph += dt * (fluff ? 1.2 : 2.6);
                    double tvx = windNow * (fluff ? 1.1 : 0.85) + Math.Sin(l.Ph) * (fluff ? 12 : seed ? 4 : 34);
                    double tvy = term * (seed || fluff ? 1 : 0.55 + 0.75 * Math.Abs(Math.Cos(l.Ph)));
                    if (fluff && Math.Abs(windNow) > 30) tvy -= Math.Abs(windNow) * 0.25 * (0.5 + 0.5 * Math.Sin(l.Ph * 0.7));   // carried up on a gust
                    double k = Math.Min(1, dt * 2.2);
                    l.VX += (tvx - l.VX) * k; l.VY += (tvy - l.VY) * k;
                    if (seed || fluff) l.Ang += l.Spin * dt; else l.Ang = Math.Sin(l.Ph) * 0.9 + l.Spin * 0.1;
                    double cd = Dist(l.X, l.Y, curX, curY);
                    if (cd < 45 && curSpeed > 150 && cd > 0.5) { double push = (1 - cd / 45) * Math.Min(2, curSpeed / 400) * 900 * dt; l.VX += (l.X - curX) / cd * push; l.VY += (l.Y - curY) / cd * push; }
                    double px = l.X, py = l.Y;
                    l.X += l.VX * dt; l.Y += l.VY * dt;
                    if (LeafInWeb(l, px, py)) continue;
                    double ly;
                    if (l.VY > 0 && LandLedge(l.X, py, l.Y, out ly))
                    {
                        l.State = "rest"; l.Y = ly; l.T = 0; l.VX = 0; l.VY = 0;
                        l.Ang = (seed || fluff) ? 0 : (rng.Next(2) == 0 ? 0.12 : -0.12);
                        if (l.Life <= 0) l.Life = l.Kind == "leaf" ? R(300, 600) : R(60, 140);
                        double gy; if ((seed || fluff) && GroundAt(l.X, out gy) && Math.Abs(gy - ly) < 3) Sprout(l);
                        continue;
                    }
                    if (l.Y > lmB + 30 || l.X < lmL - 200 || l.X > lmR + 200 || l.Y < lmT - 400 || l.T > 240) leaves.RemoveAt(i);
                }
                else if (l.State == "rest")
                {
                    if (l.T > l.Life) { leaves.RemoveAt(i); continue; }
                    double gy; bool onGround = GroundAt(l.X, out gy) && Math.Abs(gy - l.Y) < 3;
                    if (!onGround && !PerchOk(l.X, l.Y - 1)) { l.State = "fall"; l.VY = 10; continue; }   // its window moved away
                    // a strong wind skitters it along; a quick pointer kicks it up
                    if (Math.Abs(windNow) > 45 && l.Kind != "seed") { l.X += Math.Sign(windNow) * (Math.Abs(windNow) - 45) * 0.4 * dt; l.Ang = Math.Sin(T * 9 + l.Id) * 0.2; }
                    if (Dist(l.X, l.Y, curX, curY) < 16 && curSpeed > 350) { l.State = "fall"; l.VX = (l.X - curX >= 0 ? 1 : -1) * R(60, 160); l.VY = -R(90, 180); l.Ph = 0; }
                }
                else if (l.State == "web")
                {
                    l.WebT -= dt;
                    var owner = ById(l.Owner); HWeb w; int[] s;
                    if (l.WebT > 0 && owner != null && owner.Webs.TryGetValue(l.Web, out w) && w.Springs.TryGetValue(l.Spring, out s))
                    {
                        var a = w.Nodes[s[0]]; var b = w.Nodes[s[1]];
                        l.X = a[0] + (b[0] - a[0]) * l.St; l.Y = a[1] + (b[1] - a[1]) * l.St + 1.5;
                        l.Ang = Math.Sin(T * 3 + l.Id) * 0.25;
                    }
                    else { l.State = "fall"; l.VY = 8; l.VX = windNow * 0.3; l.T = 0; }
                }
            }
        }

        // silk stops a falling leaf (sticky spiral best); it hangs there a while, then the breeze shakes it loose
        static bool LeafInWeb(HLeaf l, double px, double py)
        {
            foreach (var c in clients)
                foreach (var w in c.Webs.Values)
                    foreach (var kv in w.Springs)
                    {
                        int kind = kv.Value[2]; if (kind == 3) continue;
                        var a = w.Nodes[kv.Value[0]]; var b = w.Nodes[kv.Value[1]]; double u;
                        if (!SegInt(px, py, l.X, l.Y, a[0], a[1], b[0], b[1], out u)) continue;
                        double stick = (kind == 2 ? 0.8 : 0.3) * (l.Kind == "fluff" ? 1.1 : l.Kind == "seed" ? 0.4 : 1);
                        if (rng.NextDouble() > stick) continue;
                        l.State = "web"; l.Owner = c.Id; l.Web = w.Id; l.Spring = kv.Key; l.St = u; l.WebT = R(6, 30) * (l.Kind == "fluff" ? 2 : 1);
                        return true;
                    }
            return false;
        }

        // the first exposed ledge crossed between y0 and y1 at x: a window top not covered by another window, or the ground
        static bool LandLedge(double x, double y0, double y1, out double ly)
        {
            ly = 0; bool hit = false; double best = 1e9;
            foreach (var g in grounds) if (x >= g[0] && x <= g[1] && g[2] - 1 >= y0 && g[2] - 1 <= y1 && g[2] < best) { best = g[2]; hit = true; }
            for (int i = 0; i < occluders.Count; i++)
            {
                var r = occluders[i];
                if (x < r[0] + 1 || x > r[2] - 1 || r[1] - 1 < y0 || r[1] - 1 > y1 || r[1] >= best) continue;
                bool covered = false; for (int j = 0; j < i; j++) if (Inside(occluders[j], x, r[1] - 1, 0)) { covered = true; break; }
                if (covered || !InMon(x, r[1] - 1)) continue;
                best = r[1]; hit = true;
            }
            if (hit) ly = best - 1;
            return hit;
        }

        static void Sprout(HLeaf l)
        {
            if (rng.NextDouble() > 0.55) return;
            int n = 0; double len = 0;
            foreach (var g in grounds) if (l.X >= g[0] && l.X <= g[1]) len = g[1] - g[0];
            foreach (var p in plants) { if (p.Kind != "flower") continue; if (Math.Abs(p.X - l.X) < 14) return; if (Math.Abs(p.Y - l.Y) < 4) n++; }
            if (n >= Math.Max(4, Math.Min(16, len / 90))) return;
            var np = NewPlant("flower", l.X, l.Hue < 0 ? rng.Next(petalRgb.Length) : l.Hue); np.Grow = 0.02;
            l.Life = Math.Min(l.Life, l.T + 2);
            Log("a seed took root at " + (int)l.X);
        }

        // ---------------------------------------------------------------- bees and butterflies
        static bool IsPol(HFly f) { return f.Kind == "bee" || f.Kind == "butterfly"; }
        static Plant PlantById(int id) { foreach (var p in plants) if (p.Id == id) return p; return null; }

        static void Pollinators(double dt)
        {
            int bloom = 0; foreach (var p in plants) if (p.Here && p.Kind == "flower" && p.Stage == "bloom") bloom++;
            polT -= dt;
            if (polT > 0) return;
            polT = R(20, 60) / Math.Max(1, bloom * 0.3);
            if (bloom == 0 || Light < 0.5 || Temp < 0.38 || rain > 0.1 || clients.Count == 0) return;
            int bees = 0, bflies = 0; foreach (var f in flies) { if (f.Kind == "bee") bees++; if (f.Kind == "butterfly") bflies++; }
            string kind = null;
            if (bees < Math.Min(3, 1 + bloom / 3) && rng.NextDouble() < 0.75) kind = "bee";
            else if (bflies < 2 && rng.NextDouble() < 0.5) kind = "butterfly";
            if (kind == null) return;
            var g = grounds.Count > 0 ? grounds[rng.Next(grounds.Count)] : null; if (g == null) return;
            var f2 = new HFly(); f2.Id = nextFly++; f2.Kind = kind; f2.Life = kind == "bee" ? R(120, 260) : R(150, 300);
            f2.VisitMax = kind == "bee" ? rng.Next(5, 13) : rng.Next(3, 8); f2.Hue = rng.Next(4);
            bool left = rng.Next(2) == 0; double[] m = NearestMon(left ? g[0] + 5 : g[1] - 5, g[2] - 10);
            f2.X = left ? m[0] + 2 : m[2] - 3; f2.Y = Math.Max(m[1] + 40, g[2] - R(120, 420)); f2.VX = left ? 90 : -90; f2.Face = left ? 1 : -1;
            flies.Add(f2);
            Log("a " + kind + " comes to the flowers (" + bloom + " in bloom)");
        }

        // choose where to go next: a bee keeps to flowers of the colour it started on
        static void PolGoal(HFly f)
        {
            f.GoalT = R(4, 8);
            bool leaving = f.Age > f.Life || f.Visits >= f.VisitMax || Light < 0.35 || rain > 0.2;
            if (leaving)
            {
                double vl = 1e9, vr = -1e9; foreach (var r in mons) { vl = Math.Min(vl, r[0]); vr = Math.Max(vr, r[2]); }
                f.GX = f.X - vl < vr - f.X ? vl - 200 : vr + 200; f.GY = f.Y - 200; f.Visit = -1; f.GoalT = 99; return;
            }
            Plant best = null; double bw = 0;
            foreach (var p in plants)
            {
                if (!p.Here || p.Kind != "flower" || p.Stage != "bloom" || p.Nectar < 0.2 || p.Id == f.LastFlower || p.Id == f.Prev2) continue;
                bool taken = false; foreach (var o in flies) if (o != f && o.Visit == p.Id) taken = true;
                if (taken) continue;
                double w = Math.Exp(-Dist(f.X, f.Y, p.HX, p.HY) / 500) * (0.3 + p.Nectar);
                if (f.Kind == "bee" && f.PolHue >= 0) w *= p.Hue == f.PolHue ? 4 : 0.25;
                w *= R(0.5, 1.5);
                if (w > bw) { bw = w; best = p; }
            }
            if (best != null) { f.Visit = best.Id; f.GX = best.HX; f.GY = best.HY - 3; return; }
            f.Visit = -1; var m = mons[rng.Next(mons.Count)]; OpenSpot(m, out f.GX, out f.GY);
            if (grounds.Count > 0) { var g = grounds[rng.Next(grounds.Count)]; f.GX = R(g[0], g[1]); f.GY = g[2] - R(60, 200); }
        }

        // sitting on a flower head drinking; returns false when it takes off
        static void PolVisit(HFly f, double dt)
        {
            var p = PlantById(f.Visit);
            if (p == null || !p.Here || p.Stage != "bloom") { PolLeave(f); return; }
            f.X = p.HX + f.Face * 0.5; f.Y = p.HY - (f.Kind == "bee" ? 2.5 : 3); f.VX = 0; f.VY = 0;
            f.LandT -= dt; p.Nectar = Math.Max(0, p.Nectar - dt * (f.Kind == "bee" ? 0.06 : 0.04));
            if (f.Pollen > 0 && f.PolHue == p.Hue && !p.Pollinated) { p.Pollinated = true; Log(f.Kind + " " + f.Id + " pollinated flower " + p.Id); }
            if (Dist(f.X, f.Y, curX, curY) < 70 && curSpeed > 40) { PolLeave(f); return; }
            foreach (var c in clients) if (c.Hello && Fresh(c) && Dist(f.X, f.Y, c.X, c.Y) < 50 && c.Speed > 30) { PolLeave(f); return; }
            if (f.LandT <= 0 || p.Nectar <= 0.02) { if (f.Kind == "bee") { f.Pollen = 1; f.PolHue = p.Hue; f.Load = Math.Min(1, f.Load + 0.12); } else { f.Pollen = 0.5; f.PolHue = p.Hue; } PolLeave(f); }
        }
        static void PolLeave(HFly f)
        {
            if (f.Visit >= 0) { f.Prev2 = f.LastFlower; f.LastFlower = f.Visit; f.Visits++; }
            f.State = "free"; f.Visit = -1; f.VY = -R(50, 90); f.VX = f.Face * R(20, 50); f.GoalT = R(0.3, 1.2); f.GX = f.X + f.Face * 40; f.GY = f.Y - 60;
        }

        // ---------------------------------------------------------------- messages
        static void GardenMsg()
        {
            var fl = new List<object>(); var lt = new List<object>();
            foreach (var p in plants)
                if (p.Here && p.Kind == "flower" && p.Grow > 0.5 && p.Wilt < 0.3)
                    fl.Add(new Dictionary<string, object> { { "id", p.Id }, { "base", J.V(p.X, p.Y) }, { "head", J.V(p.HX, p.HY) }, { "stage", p.Stage }, { "nectar", Math.Round(p.Nectar, 2) } });
            foreach (var l in leaves)
                if (l.State == "rest" && l.T < l.Life - 10)
                    lt.Add(new Dictionary<string, object> { { "id", l.Id }, { "kind", l.Kind }, { "pos", J.V(l.X, l.Y) }, { "size", Math.Round(l.Size, 2) }, { "rgb", new int[] { l.R, l.G, l.B } } });
            Broadcast(new Dictionary<string, object> { { "type", "garden" }, { "flowers", fl }, { "litter", lt } }, null);
        }
        // the ants (a spider's own) picked something up: it's theirs to draw from now on
        static void TakeLitter(Client c, Dictionary<string, object> m)
        {
            int id = J.I(m, "id", -1);
            for (int i = 0; i < leaves.Count; i++) if (leaves[i].Id == id && leaves[i].State == "rest") { leaves.RemoveAt(i); return; }
            Reject(c, "take_litter", "gone");
        }

        // ---------------------------------------------------------------- saving
        static void SaveGarden()
        {
            if (!gardenLoaded) return;
            try
            {
                var pl = new List<object>();
                foreach (var p in plants)
                {
                    int has = 0; if (p.Slots != null) foreach (var s in p.Slots) if (s.Has) has++;
                    pl.Add(new Dictionary<string, object> { { "kind", p.Kind }, { "x", Math.Round(p.X, 1) }, { "h", Math.Round(p.H, 1) }, { "lean", Math.Round(p.Lean, 3) }, { "grow", Math.Round(p.Grow, 4) },
                        { "stage", p.Stage }, { "st", Math.Round(p.StageT, 1) }, { "hue", p.Hue }, { "seed", p.Seed }, { "nectar", Math.Round(p.Nectar, 2) }, { "poll", p.Pollinated },
                        { "seeds", p.SeedsLeft }, { "wilt", Math.Round(p.Wilt, 2) }, { "leaves", has } });
                }
                File.WriteAllText(GardenFile, J.Str(new Dictionary<string, object> { { "plants", pl } }));
            }
            catch (Exception e) { Log("garden save: " + e.Message); }
        }
        static void LoadGarden()
        {
            try
            {
                if (!File.Exists(GardenFile)) return;
                var d = J.Parse(File.ReadAllText(GardenFile));
                foreach (var o in J.A(J.Get(d, "plants")) ?? new object[0])
                {
                    var m = o as Dictionary<string, object>; if (m == null) continue;
                    var p = new Plant(); p.Id = nextPlant++; p.Kind = J.S(m, "kind") ?? "grass"; p.X = J.D(m, "x", 0); p.H = J.D(m, "h", 40); p.Lean = J.D(m, "lean", 0);
                    p.Grow = J.D(m, "grow", 1); p.Stage = J.S(m, "stage") ?? "grow"; p.StageT = J.D(m, "st", 60); p.Hue = J.I(m, "hue", 0); p.Seed = J.I(m, "seed", 1);
                    p.Nectar = J.D(m, "nectar", 0.5); p.Pollinated = J.B(m, "poll"); p.SeedsLeft = J.I(m, "seeds", 0); p.Wilt = J.D(m, "wilt", 0);
                    if (p.Kind == "tree")
                    {
                        BuildTree(p); int n = J.I(m, "leaves", 0);
                        var open = new List<TSlot>(); foreach (var s in p.Slots) if (s.Born <= p.Grow) open.Add(s);
                        for (int k = 0; k < n && open.Count > 0; k++) { int j = rng.Next(open.Count); var s = open[j]; open.RemoveAt(j); s.Has = true; s.Life = LeafLife(); s.Age = R(0, s.Life * 0.85); }
                    }
                    plants.Add(p);
                }
                Log("garden loaded: " + plants.Count + " plants");
            }
            catch (Exception e) { Log("garden load: " + e.Message); }
        }

        // ---------------------------------------------------------------- drawing
        static void Thick(V2 a, V2 b, float w, uint col, uint halo)
        {
            V2 n = (b - a).Norm().Right(); int k = Math.Max(1, (int)Math.Round(w));
            for (int i = 0; i < k; i++) { float o = (i - (k - 1) / 2f) * 0.85f; cv.Line(a + n * o, b + n * o, col, i == 0 || i == k - 1 ? halo : 0); }
        }
        static uint Rgb(int a, int[] c) { return Canvas.Col(a, c[0], c[1], c[2]); }

        static void DrawGarden()
        {
            double windNow = wind + gust;
            for (int pass = 0; pass < 2; pass++)
            {
                cv.Halo = pass == 0;
                foreach (var p in plants) { if (!p.Here) continue; if (p.Kind == "tree") DrawTree(p, windNow); }
                foreach (var p in plants) { if (!p.Here) continue; if (p.Kind == "grass") DrawGrass(p, windNow); else if (p.Kind == "flower") DrawFlower(p, windNow); }
                foreach (var l in leaves) DrawLeaf(l);
            }
            cv.Halo = false;
        }

        static void DrawTree(Plant p, double windNow)
        {
            foreach (var s in p.Segs)
            {
                if (p.Grow < s.Born) continue;
                float f = (float)Math.Min(1, (p.Grow - s.Born) / s.Span);
                V2 a = TreePoint(p, s.AX, s.AY, windNow), b = TreePoint(p, s.AX + (s.BX - s.AX) * f, s.AY + (s.BY - s.AY) * f, windNow);
                float w = s.W * (float)(0.45 + 0.55 * p.Grow);
                Thick(a, b, w, w > 2.5f ? cBark : cBarkDk, cPlantHalo);
            }
            if (cv.Halo) return;
            // roots flaring into the ground
            V2 g = new V2((float)p.X, (float)p.Y);
            cv.Line(g + new V2(-1, -2), g + new V2(-5, 0), cBarkDk, 0); cv.Line(g + new V2(1, -2), g + new V2(5, 0), cBarkDk, 0);
            for (int k = 0; k < p.Slots.Count; k++)
            {
                var s = p.Slots[k]; if (!s.Has) continue;
                V2 c = TreePoint(p, s.X, s.Y, windNow);
                float fl = (float)(Math.Sin(T * (5 + k % 3) + k) * (0.15 + Math.Abs(windNow) / 120));
                V2 ax = V2.FromAngle(s.Ang + fl), ay = ax.Right();
                int r, gg, b; LeafRgb(s.Age / s.Life, p.Seed + k, out r, out gg, out b);
                cv.FillEllipse(c, ax, ay, 3.3f * s.Size, 1.6f * s.Size, Canvas.Col(255, r, gg, b));
                cv.Ellipse(c, ax, ay, 3.3f * s.Size, 1.6f * s.Size, 8, Canvas.Col(255, r * 3 / 4, gg * 3 / 4, b * 3 / 4), 0);
            }
        }

        static void DrawGrass(Plant p, double windNow)
        {
            var r = new Random(p.Seed); int n = 5 + p.Seed % 5;
            for (int i = 0; i < n; i++)
            {
                float bx = (float)((i / (double)(n - 1) - 0.5) * 8 + r.NextDouble() * 2 - 1);
                double hb = p.H * (0.5 + 0.5 * r.NextDouble()) * (0.3 + 0.7 * p.Grow);
                double tip = p.Lean * hb * 1.2 + (r.NextDouble() - 0.5) * hb * 0.6 + (windNow * 0.05 + Math.Sin(T * 2.1 + i + p.Seed % 50) * (0.3 + Math.Abs(windNow) / 60)) * hb / 18;
                int v = r.Next(3); uint col = v == 0 ? Canvas.Col(255, 92, 152, 62) : v == 1 ? Canvas.Col(255, 72, 128, 52) : Canvas.Col(255, 118, 160, 72);
                if (SeasonName == "winter" && v == 2) col = Canvas.Col(255, 150, 150, 86);
                V2 prev = new V2((float)p.X + bx, (float)p.Y);
                for (int k = 1; k <= 3; k++)
                {
                    double t = k / 3.0; V2 q = new V2((float)(p.X + bx + tip * t * t), (float)(p.Y - hb * t));
                    cv.Line(prev, q, col, cPlantHalo); prev = q;
                }
            }
        }

        static void DrawFlower(Plant p, double windNow)
        {
            bool dead = p.Stage == "wither";
            uint stem = dead ? cDead : cStem;
            V2 prev = StemPoint(p, 0, windNow);
            for (int k = 1; k <= 6; k++) { V2 q = StemPoint(p, k / 6.0, windNow); cv.Line(prev, q, stem, cPlantHalo); prev = q; }
            // leaves on the stem, alternate sides
            int nl = 2 + p.Seed % 2;
            for (int k = 0; k < nl; k++)
            {
                double t = 0.18 + k * 0.2; float side = (k + p.Seed) % 2 == 0 ? 1 : -1;
                V2 at = StemPoint(p, t, windNow), d = new V2(side, -0.9f - (float)p.Wilt * -1.4f).Norm();
                float len = (float)(4.4 * (0.4 + 0.6 * p.Grow));
                cv.FillEllipse(at + d * len, d, d.Right(), len, 1.5f, dead ? cDead : cStemDk);
                cv.Ellipse(at + d * len, d, d.Right(), len, 1.5f, 8, dead ? cDead : cStemDk, cPlantHalo);
            }
            if (p.Grow < 1 && p.Stage == "grow") { cv.Dot(new V2((float)p.HX, (float)p.HY), cStemDk, cPlantHalo); return; }
            V2 h = new V2((float)p.HX, (float)p.HY);
            float size = 3.7f + (p.Seed % 3) * 0.7f;
            var pc = petalRgb[p.Hue % petalRgb.Length]; var cc = centreRgb[p.Hue % centreRgb.Length];
            if (p.Stage == "bud")
            {
                cv.FillEllipse(h, new V2(0, 1), new V2(1, 0), 3.2f, 2.0f, cStemDk);
                cv.Ellipse(h, new V2(0, 1), new V2(1, 0), 3.2f, 2.0f, 8, cStemDk, cPlantHalo);
                cv.Line(h + new V2(-0.6f, -2.6f), h + new V2(0.6f, -2.6f), Rgb(255, pc), 0); cv.Dot(h + new V2(0, -3.2f), Rgb(255, pc), 0);
            }
            else if (p.Stage == "bloom")
            {
                // opens over its first half-minute
                float open = (float)Math.Min(1, 0.4 + 0.6 * p.StageAge / 30);
                float r = size * Math.Max(0.5f, open);
                int n = 5 + p.Seed % 4; float a0 = p.Seed % 7;
                for (int i = 0; i < n; i++)
                {
                    float a = a0 + i * 6.2832f / n; V2 dir = new V2((float)Math.Cos(a), (float)Math.Sin(a) * 0.62f);
                    V2 pcn = h + dir * (r * 0.85f), ax = dir.Norm();
                    cv.FillEllipse(pcn, ax, ax.Right(), r * 0.62f, r * 0.34f, Rgb(255, pc));
                    cv.Ellipse(pcn, ax, ax.Right(), r * 0.62f, r * 0.34f, 8, Rgb(255, new[] { pc[0] * 4 / 5, pc[1] * 4 / 5, pc[2] * 4 / 5 }), cPlantHalo);
                }
                cv.FillEllipse(h, new V2(1, 0), new V2(0, 1), r * 0.42f + 0.4f, r * 0.3f + 0.4f, Rgb(255, cc));
                cv.Dot(h, Rgb(255, cc), 0);
            }
            else if (p.Stage == "seed")
            {
                if (p.Hue == 1)
                {
                    // a clock of seeds: a white puff that thins as they blow away
                    int n = 3 + p.SeedsLeft * 2;
                    for (int i = 0; i < n; i++) { V2 d = V2.FromAngle(i * 6.2832f / n + (float)p.Seed); cv.Line(h, h + d * 5.6f, cFluff, cPlantHalo); cv.Dot(h + d * 6.1f, cFluff, 0); }
                    cv.Dot(h, cDead, 0);
                }
                else
                {
                    cv.FillEllipse(h, new V2(0, 1), new V2(1, 0), 3.4f, 2.4f, Canvas.Col(255, 140, 112, 62));
                    cv.Ellipse(h, new V2(0, 1), new V2(1, 0), 3.4f, 2.4f, 8, Canvas.Col(255, 104, 82, 46), cPlantHalo);
                }
            }
            else if (dead) cv.Dot(h, cDead, cPlantHalo);
        }

        static void DrawLeaf(HLeaf l)
        {
            V2 p = new V2((float)l.X, (float)l.Y);
            float fade = l.State == "rest" ? (float)Math.Max(0, Math.Min(1, (l.Life - l.T) / 20)) : 1;
            if (fade <= 0.02f) return;
            int a = (int)(255 * fade);
            uint col = Canvas.Col(a, l.R, l.G, l.B), dk = Canvas.Col(a, l.R * 3 / 4, l.G * 3 / 4, l.B * 3 / 4), halo = fade > 0.5f ? cPlantHalo : 0;
            if (l.Kind == "fluff")
            {
                V2 d = V2.FromAngle((float)l.Ang);
                cv.Line(p, p + new V2(0, -3.5f), Canvas.Col(a, 230, 230, 224), 0);
                for (int i = -2; i <= 2; i++) cv.Line(p + new V2(0, -3.5f), p + new V2(i * 1.4f + d.X * 0.5f, -5.5f + Math.Abs(i) * 0.6f), Canvas.Col(a, 250, 250, 246), cv.Halo ? halo : 0);
                cv.Dot(p, Canvas.Col(a, 90, 70, 40), 0);
                return;
            }
            if (l.Kind == "seed") { cv.Dot(p, Canvas.Col(a, 80, 60, 36), halo); cv.Dot(p + V2.FromAngle((float)l.Ang), Canvas.Col(a, 80, 60, 36), 0); return; }
            if (l.Kind == "petal")
            {
                V2 ax = V2.FromAngle((float)l.Ang);
                cv.FillEllipse(p, ax, ax.Right(), 1.6f, 0.9f, col);
                cv.Ellipse(p, ax, ax.Right(), 1.6f, 0.9f, 6, col, halo);
                return;
            }
            // a leaf: rocking as it falls, the near edge flipping over; lying flat once it lands
            V2 lx = V2.FromAngle((float)l.Ang); float flat = l.State == "fall" ? 0.35f + 0.65f * Math.Abs((float)Math.Cos(l.Ph * 0.5)) : 1;
            float rx = 3.3f * (float)l.Size, ry = 1.6f * (float)l.Size * flat;
            if (l.State == "rest") { ry = 1.0f * (float)l.Size; p = p + new V2(0, -0.8f); }
            cv.FillEllipse(p, lx, lx.Right(), rx, Math.Max(0.6f, ry), col);
            cv.Ellipse(p, lx, lx.Right(), rx, Math.Max(0.6f, ry), 8, dk, halo);
            if (!cv.Halo) cv.Line(p - lx * rx, p - lx * (rx + 1.4f), dk, 0);        // the stalk
        }
            // ---------------------------------------------------------------- drawing the pollinators
        static uint cBee = Canvas.Col(255, 228, 172, 44), cBeeDk = Canvas.Col(255, 44, 32, 20), cPollen = Canvas.Col(255, 252, 196, 30), cBeeWing = Canvas.Col(140, 220, 228, 240);
        static readonly int[][] wingRgb = { new[] { 236, 124, 36 }, new[] { 246, 246, 236 }, new[] { 112, 152, 240 }, new[] { 244, 222, 92 } };
        static void DrawPollinator(HFly f, float s)
        {
            V2 p = new V2((float)f.X, (float)f.Y); bool sit = f.State == "visit";
            float fx = sit ? (float)f.Face : (Math.Abs(f.VX) > 8 ? Math.Sign((float)f.VX) : (float)f.Face);
            if (!sit && Math.Abs(f.VX) > 8) f.Face = fx;
            if (f.Kind == "bee")
            {
                s *= 1.25f;
                // a furry little honeybee: amber abdomen with dark bands, pollen packed on its hind legs
                V2 dir = sit ? new V2(fx, 0.25f).Norm() : new V2((float)f.VX, (float)f.VY * 0.4f).Norm(); if (dir.Len2 < 0.5f) dir = new V2(fx, 0);
                V2 up = dir.Right(); if (up.Y > 0) up = -up;
                V2 bob = sit ? new V2(0, 0) : up * (0.4f * (float)Math.Sin(T * 30 + f.Id));
                V2 ab = p + bob - dir * (1.4f * s), th = p + bob + dir * (0.9f * s), hd = p + bob + dir * (2.5f * s);
                float pump = sit ? 0.15f * (float)Math.Sin(T * 9 + f.Id) : 0;
                cv.FillEllipse(ab, dir, up, (2.5f + pump) * s, 1.7f * s, cBee);
                cv.Ellipse(ab, dir, up, (2.5f + pump) * s, 1.7f * s, 10, cBeeDk, cHalo);
                cv.FillEllipse(th, dir, up, 1.3f * s, 1.3f * s, Canvas.Col(255, 120, 84, 40));
                cv.Ellipse(th, dir, up, 1.3f * s, 1.3f * s, 8, cBeeDk, cHalo);
                cv.Dot(hd, cBeeDk, cHalo);
                if (cv.Halo) return;
                for (int k = 0; k < 2; k++) { V2 c = ab - dir * ((0.2f + k * 1.1f) * s); cv.Line(c + up * (1.5f * s), c - up * (1.5f * s), cBeeDk, 0); }
                cv.Line(ab - dir * (2.5f * s), ab - dir * (3.2f * s), cBeeDk, 0);
                cv.Line(hd, hd + dir * (1.4f * s) + up * (1.6f * s), cBeeDk, 0);                    // antenna
                for (int k = 0; k < 3; k++) { V2 hip = th - up * (0.9f * s) + dir * ((0.6f - k * 0.7f) * s); cv.Line(hip, hip - up * (1.6f * s) - dir * ((k - 0.5f) * 0.6f * s), cBeeDk, 0); }
                if (f.Load > 0) { V2 pl = th - up * (2.2f * s) - dir * (1.2f * s); cv.Dot(pl, cPollen, 0); if (f.Load > 0.4) cv.Dot(pl + new V2(1, 0), cPollen, 0); if (f.Load > 0.7) cv.Dot(pl + new V2(0, -1), cPollen, 0); }
                if (sit) cv.Line(th + up * (1f * s), ab - dir * (1.4f * s) + up * (1.9f * s), cBeeWing, 0);
                else { float wa = (Tick & 1) == 0 ? 0.5f : 1.3f; cv.Line(th + up * s, th + up * s + (-dir).Rot(-wa * Math.Sign(fx)) * (4.2f * s), cBeeWing, 0); cv.Line(th + up * s, th + up * s + (-dir).Rot(-(wa + 0.5f) * Math.Sign(fx)) * (3.4f * s), cBeeWing, 0); }
                return;
            }
            // a butterfly, seen from above: four broad wings round a slim body, beating so the pair narrows and spreads
            // again; resting on a flower it holds them up together and fans them now and then
            var wc = wingRgb[f.Hue % wingRgb.Length];
            s *= 1.35f;
            V2 d2 = new V2(fx, 0), u2 = new V2(0, -1);
            float beat = sit ? 0.35f + 0.25f * (float)Math.Max(0, Math.Sin(T * 1.4 + f.Id)) : Math.Abs((float)Math.Cos(T * 11 + f.Id));
            float ext = 5.2f * s * (0.2f + 0.8f * beat);
            uint wf = Canvas.Col(255, wc[0], wc[1], wc[2]), we = Canvas.Col(255, wc[0] * 3 / 4, wc[1] * 3 / 4, wc[2] * 3 / 4), edge = Canvas.Col(255, 40, 30, 24);
            for (int sd = -1; sd <= 1; sd += 2)
            {
                if (sit && sd > 0) continue;                         // folded up together over its back: one side shows
                V2 o = u2 * sd;
                V2 hc = p - d2 * (1.0f * s) + o * (ext * 0.42f), fc = p + d2 * (0.7f * s) + o * (ext * 0.55f);
                V2 fa = (o * 1f + d2 * 0.35f).Norm(), ha = (o * 1f - d2 * 0.3f).Norm();
                cv.FillEllipse(hc, ha, ha.Right(), Math.Max(0.8f, ext * 0.42f), 1.7f * s, we);
                cv.Ellipse(hc, ha, ha.Right(), Math.Max(0.8f, ext * 0.42f), 1.7f * s, 10, edge, cHalo);
                cv.FillEllipse(fc, fa, fa.Right(), Math.Max(0.8f, ext * 0.55f), 2.1f * s, wf);
                cv.Ellipse(fc, fa, fa.Right(), Math.Max(0.8f, ext * 0.55f), 2.1f * s, 12, edge, cHalo);
                if (!cv.Halo && ext > 3) { cv.Dot(fc + o * (ext * 0.3f), edge, 0); cv.Dot(fc + o * (ext * 0.3f) + d2, edge, 0); }    // dark wingtips
            }
            cv.Line(p - d2 * (2.6f * s), p + d2 * (1.8f * s), edge, cHalo);
            cv.Dot(p + d2 * (2.2f * s), edge, cHalo);
            if (!cv.Halo) { V2 hd = p + d2 * (2.2f * s); for (int k = -1; k <= 1; k += 2) { V2 tp = hd + d2 * (2.2f * s) + u2 * (k * 1.4f * s); cv.Line(hd, tp, edge, 0); cv.Dot(tp, edge, 0); } }
        }
    }
}
