// Species. Every spider is one of three, chosen when it starts over or is adopted, and saved with it:
//   orb     - the orb weaver (Clawde): wheel-shaped webs, waits head-down at the hub
//   cobweb  - a house/cobweb spider: a tangle of threads in a corner with sticky "gumfoot" lines anchored below;
//             it hangs in the tangle and hauls up whatever the lines catch
//   jumper  - a jumping spider: no web at all. Big forward eyes, short strong legs; it tracks prey (and your
//             pointer) with its whole body, stalks resting flies and leaps onto flying ones
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using SpiderShared;

namespace DeskSpider
{
    partial class Game
    {
        public static string ArgSpecies; public static bool ArgColor; bool savedRgb;
        public string Species = "orb";
        public bool IsJumper { get { return Species == "jumper"; } }
        // "cobweb" is the id kept from older saves: it is the big house spider (a funnel weaver with a dense sheet web)
        public bool IsCobweb { get { return Species == "cobweb" || Species == "cellar"; } }   // no orb: a sheet or tangle
        public bool IsHouse { get { return Species == "cobweb"; } }
        public bool IsCellar { get { return Species == "cellar"; } }
        public static readonly string[] SpeciesIds = { "orb", "cobweb", "cellar", "jumper" };
        public static string SpeciesName(string s) { return s == "cobweb" ? "house spider" : s == "cellar" ? "daddy long-legs" : s == "jumper" ? "jumping spider" : "orb weaver"; }
        public static int[] SpeciesColor(string s) { return s == "cobweb" ? new[] { 128, 92, 64 } : s == "cellar" ? new[] { 214, 196, 160 } : s == "jumper" ? new[] { 120, 124, 138 } : new[] { 217, 119, 87 }; }
        public static string NormSpecies(string s) { return s == "cobweb" || s == "jumper" || s == "cellar" ? s : "orb"; }
        public float SpeciesSize { get { return IsHouse ? 1.2f : IsCellar ? 0.85f : 1f; } }
        // how readily it treats other spiders as food: house spiders and cellar spiders are notorious spider-eaters
        // how fast it gets about, on top of its size: real spiders are quick, house spiders startlingly so
        public float SpeciesPace { get { return IsHouse ? 1.8f : IsCellar ? 1.25f : IsJumper ? 1.6f : 1.5f; } }
        public float StepTime { get { return IsHouse ? 0.06f : IsCellar ? 0.1f : 0.075f; } }
        public float Araneophagy { get { return IsHouse ? 1f : IsCellar ? 0.85f : IsJumper ? 0.5f : 0; } }

        // household spiders of another kind that the user brought in: housemates, not family (see Family.cs)
        public HashSet<string> Adopted = new HashSet<string>();
        public Dictionary<string, string> KidSpecies = new Dictionary<string, string>();
        public const int MaxAdopted = 3;
        public int HatchedKids { get { int n = 0; foreach (var k in Kids) if (!Adopted.Contains(k)) n++; return n; } }

        void SpeciesSave(Dictionary<string, object> d)
        {
            d["species"] = Species;
            if (Adopted.Count > 0) { var l = new List<object>(); foreach (var a in Adopted) l.Add(a); d["adopted"] = l; }
            if (KidSpecies.Count > 0) { var c = new Dictionary<string, object>(); foreach (var kv in KidSpecies) c[kv.Key] = kv.Value; d["kid_species"] = c; }
        }
        void SpeciesLoad(Dictionary<string, object> d)
        {
            var s = J.S(d, "species"); if (s != null) Species = NormSpecies(s);
            Adopted.Clear(); foreach (var o in J.A(J.Get(d, "adopted")) ?? new object[0]) Adopted.Add(o.ToString());
            KidSpecies.Clear();
            var c = J.Get(d, "kid_species") as Dictionary<string, object>;
            if (c != null) foreach (var kv in c) KidSpecies[kv.Key] = NormSpecies(kv.Value as string);
        }
        public string SpeciesOf(string kid) { string s; return KidSpecies.TryGetValue(kid, out s) ? s : Species; }

        static readonly string[] petNames = { "Hopper", "Pixel", "Widget", "Crumb", "Biscuit", "Noodle", "Sprocket", "Pebble" };

        // bring in a spider of another kind: it starts half-grown, gets a name, and lives with the family
        public void AdoptSpider(string species)
        {
            if (IsChild) return;
            int had = 0; foreach (var k in Kids) if (Adopted.Contains(k)) had++;
            if (had >= MaxAdopted) { Notify("There's no room for another spider (" + MaxAdopted + " adopted already)."); return; }
            string name = null;
            foreach (var n in petNames) if (!Kids.Contains(n) && n != Name) { name = n; break; }
            if (name == null) name = "Spider " + (Kids.Count + 1);
            species = NormSpecies(species);
            Kids.Add(name); Adopted.Add(name); KidSpecies[name] = species; KidRgb[name] = SpeciesColor(species); kin = null;
            try
            {
                var first = new Dictionary<string, object> { { "stage", 3 }, { "growth", 0 }, { "trust", 0.1 }, { "species", species } };
                File.WriteAllText(Path.Combine(BaseDir, "clawde_self_" + name + ".json"), J.Str(first));
            }
            catch { }
            SaveSelf();
            M.Log("family: adopted a " + SpeciesName(species) + " called " + name);
            Journal.Note("adopted a " + SpeciesName(species) + ", " + name);
            Journal.Milestone("first_adopt", "A " + SpeciesName(species) + " moved in");
            LaunchKid(name, false, new V2(0, 0));
#if !MAC
            string nm = name;
            NotifyAction("A " + SpeciesName(species) + " moved in! Click here to name it.", delegate { AskName(nm); });
#endif
        }
    }

    // ------------------------------------------------------------------ the jumping spider's day
    partial class Brain
    {
        float peekCd, leapCd, gapCd = 20; bool jumperLogged;

        // another ledge across open air: the top of a window it can see but would have to walk a long way round to reach
        bool FindGap(out V2 to, out Seg target)
        {
            to = new V2(0, 0); target = null;
            var cur = g.NearestSeg(sp.Pos, 30);
            if (cur == null || !cur.Hz || cur.N.Y >= 0 || g.Rain > 0.1f || g.Chill > 0.5f) return false;   // springs from the top of a ledge only
            var cand = new List<KeyValuePair<V2, Seg>>();
            foreach (var s in g.World.Segs)
            {
                if (s == cur || !s.Hz || s.N.Y >= 0 || s.Len < 60) continue;
                V2 p = s.At(M.Clamp(sp.Pos.X + M.R(-120, 120), s.A + 20, s.B - 20));
                float dx = Math.Abs(p.X - sp.Pos.X), dy = p.Y - sp.Pos.Y;
                if (dx > 330 || dy < -200 || dy > 320 || (dx < 60 && Math.Abs(dy) < 45)) continue;   // across, or up/down to a ledge
                if (s.Hwnd == cur.Hwnd && Math.Abs(s.C - cur.C) < 2) continue;                   // same edge, just walk
                if (dy > 0 && p.X > cur.A - 15 && p.X < cur.B + 15)
                {
                    // can't drop through the ledge it's standing on: aim past the end of it
                    float ex = sp.Pos.X < (cur.A + cur.B) / 2f ? cur.A - 30 : cur.B + 30;
                    if (ex < s.A + 10 || ex > s.B - 10) continue;
                    p = s.At(ex); if (Math.Abs(p.X - sp.Pos.X) > 330) continue;
                }
                if (p.X > cur.A + 10 && p.X < cur.B - 10 && Math.Abs(dy) < 40) continue;          // right there along this edge
                cand.Add(new KeyValuePair<V2, Seg>(p, s));
            }
            if (cand.Count == 0) return false;
            var c = cand[M.Rng.Next(cand.Count)]; to = c.Key; target = c.Value;
            return true;
        }

        // flies the same arc the body will (gravity, drag) and says whether the first surface it meets is the ledge it wants
        V2 gapTo; bool gapPending; float gapT;
        // checked when it touches down (the brain may have been restarted by the fall itself)
        void GapLanded()
        {
            if (!gapPending || sp.Mode != SMode.Walk) return;
            gapPending = false; sp.HasFocus = false;
            bool made = V2.Dist(sp.Pos, gapTo) < 70;
            M.Log(made ? "LEAPT the gap and landed" : "leapt the gap but came down somewhere else" + (g.Debug ? " (" + (int)sp.Pos.X + "," + (int)sp.Pos.Y + ")" : ""));
            g.Think(made ? "nailed it" : "...meant to do that", 1.5f);
            if (made) { g.Journal.Count("gap leaps"); g.Journal.Milestone("first_gap_leap", "Leapt across a gap between windows"); }
        }
        bool ArcLands(V2 p, V2 v, Seg target, V2 to)
        {
            const float h = 8, dt = 1 / 240f;
            for (float t = 0; t < 1.6f; t += dt)
            {
                v.Y += 1500 * dt; v *= (1 - 0.8f * dt);
                V2 q = p + v * dt;
                foreach (var s in g.World.Segs)
                {
                    float o0 = s.Off(p), o1 = s.Off(q);
                    if (o0 < h || o1 >= h) continue;
                    float k = (o0 - h) / (o0 - o1); V2 x = V2.Lerp(p, q, k); float a = s.Along(x);
                    if (a < s.A || a > s.B) continue;
                    return s.Hwnd == target.Hwnd && s.Side == target.Side && Math.Abs(s.C - target.C) < 3 && Math.Abs(a - s.Along(to)) < 70;
                }
                p = q;
                if (V2.Dist(g.World.ClampToMon(p), p) > 1) return false;
            }
            return false;
        }

        // the jumping spider's way across: line up, bob while it judges the distance, and spring only if the arc works
        IEnumerator GapLeap(V2 to, Seg target)
        {
            gapCd = g.Time + M.R(25, 70);
            State = "gap-leap";
            var cur = g.NearestSeg(sp.Pos, 30);
            if (cur != null && cur.Hz && to.Y > sp.Pos.Y + 10 && (to.X < cur.A || to.X > cur.B))
            {
                // a drop to a lower ledge: walk out to the end of this one first
                float end = to.X < cur.A ? cur.A + 6 : cur.B - 6;
                if (Math.Abs(end - sp.Pos.X) > 8) { yield return GoSurf(cur, end, 90); if (sp.Interrupted || sp.Mode != SMode.Walk) yield break; }
            }
            Halt(); sp.HasFocus = true; sp.Focus = to;
            M.Log("eyeing a ledge " + (int)V2.Dist(to, sp.Pos) + "px away across the gap");
            sp.Wiggle = true;
            yield return Wait(M.R(0.8f, 1.6f));                         // the head-bob that judges distance
            sp.Wiggle = false;
            if (sp.Interrupted || sp.Mode != SMode.Walk) { sp.HasFocus = false; yield break; }
            // judge it: the lowest arc that clears every edge on the way and comes down on that ledge
            V2 from = sp.Pos, dv = to - sp.Pos, v = new V2(0, 0); bool ok = false;
            for (float T = 0.26f; T < 1.1f && !ok; T += 0.03f)
            {
                float comp = 0.8f * T / (1 - (float)Math.Exp(-0.8f * T));
                v = new V2(dv.X / T * comp, dv.Y / T * comp - 0.5f * 1500 * T);
                if (v.Len > 1700 || v.Y > -120) continue;
                ok = ArcLands(from, v, target, to);
            }
            if (!ok) { sp.HasFocus = false; M.Log("sized up the gap and thought better of it"); g.Think("nah, too far", 1.5f); yield return Wait(M.R(1, 2)); yield break; }
            g.Think(M.Chance(0.5f) ? "I can make that" : "here goes", 1.5f);
            State = "crouch"; yield return Wait(M.R(0.15f, 0.35f));
            if (sp.Interrupted || sp.Mode != SMode.Walk) { sp.HasFocus = false; yield break; }
            State = "leap";
            sp.Route = null; sp.RouteDone = true;
            M.Log("LEAP across the gap" + (g.Debug ? " from " + (int)from.X + "," + (int)from.Y + " to " + (int)to.X + "," + (int)to.Y : ""));
            gapTo = to; gapPending = true; gapT = g.Time;
            sp.Release(v);
            while (sp.Mode != SMode.Walk && g.Time - gapT < 4) yield return null;
            GapLanded();
            yield return Wait(M.R(0.6f, 1.5f));
        }

        public PFly JumpTarget(float range)
        {
            if (!g.Online || g.Energy > 99 || g.Ko || g.Time < leapCd) return null;
            PFly best = null; float bd = range;
            foreach (var pf in g.SeenFlies.Values)
            {
                if ((pf.State != "free" && pf.State != "landed") || g.Time - pf.T > 0.5f || pf.Kind == "wasp" || pf.Claimant >= 0) continue;
                float d = V2.Dist(pf.Pos, sp.Pos);
                if (d < bd) { bd = d; best = pf; }
            }
            return best;
        }

        IEnumerator JumperLife()
        {
            if (!jumperLogged) { jumperLogged = true; M.Log("a jumping spider: no web, it hunts by sight"); }
            while (true)
            {
                yield return null;
                if (g.ReadyToMoult && g.Energy > 40) { yield return Moult(); continue; }
                if (g.Gravid >= 1 && g.Energy > 40) { yield return LayEggs(); continue; }
                if (ForceBuild) { ForceBuild = false; g.Think("I don't do webs"); }
                if (sp.Mode != SMode.Walk) continue;
                if (gapPending) GapLanded();
                if (g.JumperSuitor) { yield return WatchMale(); continue; }
                var pf = JumpTarget(480);
                if (pf != null)
                {
                    if (pf.State == "landed" && g.Time > stalkCd) { yield return StalkFly(pf); continue; }
                    yield return Pursue(pf.Id); continue;
                }
                // a moving pointer is the most interesting thing on the screen
                if (g.Time > peekCd && V2.Dist(g.CursorPos, sp.Pos) < 260 && !g.MouseBusy) { yield return Peek(); continue; }
                var ant = AntTarget(400); if (ant != null) { yield return HuntAnt(ant); continue; }
                V2 gap; Seg gapSeg;
                bool forceGap = g.Debug && File.Exists(Path.Combine(Plat.DataDir, "gap.flag"));
                if ((forceGap || (g.Time > gapCd && M.Chance(0.35f))) && FindGap(out gap, out gapSeg)) { yield return GapLeap(gap, gapSeg); continue; }
                float[] jsc = {
                    0.25f + 0.8f * g.Curiosity + 0.4f * g.Hunger - 0.5f * g.Fatigue,      // 0 wander
                    g.Light > 0.5f ? 0.3f + 0.6f * g.Chill + 0.5f * g.Fatigue : 0,       // 1 bask in the warm light
                    0.25f + 0.3f * (1 - g.Hunger),                                     // 2 groom
                    g.Light < 0.4f ? 0.3f + 0.9f * g.Fatigue : 0.1f * g.Fatigue,         // 3 rest (they sleep at night)
                };
                int jp = Pick(jsc);
                if (jp == 0) { yield return Wander(); continue; }
                if (jp == 3) { yield return Rest(); continue; }
                if (jp == 1)
                {
                    State = "bask"; float t = 0, dur = M.R(6, 16);
                    g.Track("basking", () => State == "bask" ? t / dur : -1);
                    while (t < dur && JumpTarget(300) == null) { if (sp.Interrupted) break; t += g.Dt; yield return null; }
                    continue;
                }
                State = "groom";
                sp.Wiggle = true; sp.HasFocus = true; sp.Focus = sp.Pos + sp.F * (6 * sp.S);
                yield return Wait(M.R(1.5f, 3f));
                sp.Wiggle = false; sp.HasFocus = false;
                yield return Wait(M.R(1, 4));
            }
        }

        // turns its whole body to keep the pointer in its big front eyes, and edges a little closer
        IEnumerator Peek()
        {
            State = "peek";
            peekCd = g.Time + M.R(20, 60);
            g.Think(M.Chance(0.5f) ? "?" : "what's that?", 2.5f);
            float t = 0, dur = M.R(4, 9);
            while (t < dur)
            {
                if (sp.Interrupted || JumpTarget(250) != null) break;
                sp.HasFocus = true; sp.Focus = g.CursorPos;
                if (g.CursorVel.Len > 900) { g.Think("!", 1.5f); break; }       // too fast: it backs off
                t += g.Dt; yield return null;
            }
            sp.HasFocus = false;
        }

        // keeps the fly in view, moves along the surface under it, and leaps once it's in range
        IEnumerator Pursue(int id)
        {
            State = "track";
            float t = 0; PFly pf;
            while (t < 8)
            {
                if (sp.Interrupted) yield break;
                if (!g.SeenFlies.TryGetValue(id, out pf) || g.Time - pf.T > 0.8f || pf.Claimant >= 0) { sp.HasFocus = false; yield break; }
                sp.HasFocus = true; sp.Focus = pf.Pos;
                float d = V2.Dist(pf.Pos, sp.Pos);
                if (d < 150 && sp.Mode == SMode.Walk) { yield return Leap(id); yield break; }
                if (sp.RouteDone || t % 1f < g.Dt)
                {
                    var seg = g.NearestSeg(sp.Pos, 20);
                    if (seg != null)
                    {
                        float along = M.Clamp(seg.Along(pf.Pos), seg.A + 6, seg.B - 6);
                        if (Math.Abs(along - seg.Along(sp.Pos)) > 12)
                        {
                            var route = g.Plan(sp, null, seg.Hwnd, seg.Side, seg.At(along));
                            if (route != null) sp.SetRoute(route, 110, false);
                        }
                    }
                }
                t += g.Dt; yield return null;
            }
            sp.HasFocus = false;
        }

        IEnumerator Leap(int id)
        {
            PFly pf; if (!g.SeenFlies.TryGetValue(id, out pf)) yield break;
            string kind = pf.Kind ?? "fly";
            State = "crouch";
            Halt(); sp.HasFocus = true; sp.Focus = pf.Pos;
            yield return Wait(M.R(0.15f, 0.4f));                       // the crouch before the jump
            if (!g.SeenFlies.TryGetValue(id, out pf) || sp.Mode != SMode.Walk) yield break;
            leapCd = g.Time + M.R(2, 5);
            State = "leap";
            float T = 0.32f;
            V2 aim = pf.Pos + pf.Vel * (T * 0.8f);
            V2 dv = aim - sp.Pos;
            var v = new V2(dv.X / T * 1.12f, dv.Y / T * 1.12f - 0.5f * 1500 * T);
            if (v.Len > 1500) v = v.Norm() * 1500;
            sp.Route = null; sp.RouteDone = true;
            sp.Release(v);
            g.Think("pounce!", 1.5f);
            M.Log("LEAP at a " + kind + " " + (int)dv.Len + "px away");
            bool caught = false; float t = 0;
            while (sp.Mode != SMode.Walk && t < 4)
            {
                if (!caught && g.SeenFlies.TryGetValue(id, out pf) && V2.Dist(pf.Pos, sp.Pos) < (float)Rules.ClaimReach)
                {
                    yield return ClaimFly(id);
                    caught = claimOk;
                    if (caught) { M.Log("caught the " + kind + " in mid-air"); g.Journal.Count("leaps"); g.Journal.Milestone("first_leap", "Caught a " + kind + " in mid-air"); }
                }
                t += g.Dt; yield return null;
            }
            if (!caught && g.SeenFlies.TryGetValue(id, out pf) && V2.Dist(pf.Pos, sp.Pos) < (float)Rules.ClaimReach * 1.1f) { yield return ClaimFly(id); caught = claimOk; }
            if (!caught) { M.Log("leapt at the " + kind + " and missed"); g.Think("missed!", 1.5f); yield return Still(M.R(0.8f, 2f)); yield break; }
            yield return FeedOn(id, kind);
        }
    }

    // ------------------------------------------------------------------ the cobweb spider's tangle
    partial class Game
    {
        // The frame as for an orb, then a few lines from the upper anchors to a retreat high in the corner, a tangle
        // of threads criss-crossing below it (each new one may start from the middle of an earlier one), and sticky
        // gumfoot lines dropped from the tangle down to whatever surface lies beneath.
        Web MakeTangle(V2[] V, IntPtr[] vh, int[] vs, bool[] surf, IntPtr[] eh, int[] es, V2 hub0)
        {
            bool keep = LegacyWebs; LegacyWebs = false;
            var w = MakeWebAdvanced(V, vh, vs, surf, eh, es, hub0);
            LegacyWebs = keep;
            bool house = IsHouse;
            w.Tangle = true; w.Advanced = true; w.Variant = house ? "sheet" : "tangle";
            // keep only the frame and the anchor points on it
            var frame = new HashSet<Spring>(); foreach (var l in w.Frame) if (l != null) foreach (var s in l) frame.Add(s);
            var anchors = new List<Node>();
            foreach (var s in frame) { if (!anchors.Contains(s.A)) anchors.Add(s.A); if (!anchors.Contains(s.B)) anchors.Add(s.B); }
            foreach (var v in w.Verts) if (!anchors.Contains(v)) anchors.Add(v);
            foreach (var n in w.RadEnd) if (n != null && n.Pinned && !anchors.Contains(n)) anchors.Add(n);
            w.Springs.Clear(); w.Springs.AddRange(frame);
            w.Nodes.Clear(); w.Nodes.AddRange(anchors);
            w.Radials.Clear(); w.RadEnd.Clear(); w.HubLoops.Clear(); w.Aux.Clear(); w.Spiral = new List<Spring>();

            float top = float.MaxValue, bot = float.MinValue, lft = float.MaxValue, rgt = float.MinValue;
            foreach (var p in V) { top = Math.Min(top, p.Y); bot = Math.Max(bot, p.Y); lft = Math.Min(lft, p.X); rgt = Math.Max(rgt, p.X); }
            float hgt = bot - top;
            // the retreat: high up, toward the corner with the most cover
            V2 hp = new V2(hub0.X, top + Math.Min(40, hgt * 0.22f));
            // a house spider's sheet lies across the lower part of the space, with its funnel retreat tucked into a side
            float sheetY = top + hgt * 0.62f, sheetH = Math.Max(16, hgt * 0.16f);
            if (house) { bool left = hub0.X - lft < rgt - hub0.X; hp = new V2(left ? lft + 14 : rgt - 14, sheetY - 6); }
            if (!InPoly(V, hp)) hp = hub0;
            w.Hub = w.AddNode(hp);
            var upper = new List<Node>(anchors); upper.Sort((a, b) => V2.Dist(a.P, hp).CompareTo(V2.Dist(b.P, hp)));
            int nh = 0;
            foreach (var a in upper)
            {
                if (nh >= 4) break;
                if (V2.Dist(a.P, hp) < 15) continue;
                bool spread = true; foreach (var s in w.HubLines) if (V2.Dot((s.A.P - hp).Norm(), (a.P - hp).Norm()) > 0.8f) spread = false;
                if (!spread) continue;
                w.HubLines.Add(w.AddSpring(a, w.Hub, 1)); nh++;
            }
            // the tangle
            var pool = new List<Node>(anchors); pool.Add(w.Hub);
            var inner = new List<Node> { w.Hub };
            float band = IsCellar ? bot : top + hgt * 0.7f;
            float area = (rgt - lft) * hgt;
            // house spider: a dense, roughly level sheet; daddy long-legs: a big, loose, sprawling tangle
            int want = house ? (int)M.Clamp(area / 900f, 30, 60) : IsCellar ? (int)M.Clamp(area / 1800f, 18, 40) : (int)M.Clamp(area / 2600f, 8, 22), tries = 0;
            float minL = house ? 18 : 40, maxL = house ? 240 : IsCellar ? 380 : 260, crowd = house ? 8 : IsCellar ? 14 : 16;
            int scaffold = 0;
            while (w.Chords.Count < want && tries++ < 3000)
            {
                Node a = pool[M.Rng.Next(pool.Count)], b = pool[M.Rng.Next(pool.Count)];
                if (a == b) continue;
                float d = V2.Dist(a.P, b.P);
                if (d < minL || d > maxL) continue;
                V2 mp = V2.Lerp(a.P, b.P, M.R(0.3f, 0.7f));
                if (house)
                {
                    // threads that cross the sheet's level are tied where they cross it, seeding the mesh
                    if ((a.P.Y - sheetY) * (b.P.Y - sheetY) < 0)
                        mp = V2.Lerp(a.P, b.P, M.Clamp((sheetY + M.R(-0.5f, 0.5f) * sheetH - a.P.Y) / (b.P.Y - a.P.Y), 0.12f, 0.88f));
                    bool inSheet = Math.Abs(mp.Y - sheetY) < sheetH;
                    if (!inSheet) { if (scaffold >= 8 || mp.Y > sheetY) continue; scaffold++; }   // a few scaffold threads above it
                }
                else if (mp.Y > band) continue;
                if (!InPoly(V, mp)) continue;
                bool crowded = false; foreach (var n in inner) if (V2.Dist(n.P, mp) < crowd) crowded = true;
                if (crowded) continue;
                if (a.Pinned && b.Pinned && (a.Hwnd == b.Hwnd && a.Side == b.Side)) continue;   // a thread along a surface is no use
                var m2 = w.AddNode(mp);
                var s1 = w.AddSpring(a, m2, 1); var s2 = w.AddSpring(m2, b, 1);
                w.Chords.Add(new[] { s1, s2 }); w.Spiral.Add(s1); w.Spiral.Add(s2);
                pool.Add(m2); inner.Add(m2);
            }
            // gumfoot lines: straight down from the lower tangle to the nearest upward-facing surface below,
            // even well outside the frame, the way a house spider anchors them to the floor
            inner.Sort((a, b) => b.P.Y.CompareTo(a.P.Y));
            foreach (var n in inner)
            {
                if (w.Gumfoot.Count >= 10 || house || IsCellar) break;
                Seg best = null; float bd = 320;
                foreach (var sg in World.Segs)
                {
                    if (!sg.Hz || sg.N.Y > -0.5f || sg.C < n.P.Y + 25) continue;
                    if (n.P.X < sg.A + 4 || n.P.X > sg.B - 4) continue;
                    if (sg.C - n.P.Y < bd) { bd = sg.C - n.P.Y; best = sg; }
                }
                if (best == null) continue;
                bool near = false; foreach (var g2 in w.Gumfoot) if (Math.Abs(g2.A.P.X - n.P.X) < 14) near = true;
                if (near) continue;
                var foot = w.AddNode(new V2(n.P.X, best.C)); foot.Pinned = true; foot.Hwnd = best.Hwnd; foot.Side = best.Side;
                var gs = w.AddSpring(n, foot, 2); w.Gumfoot.Add(gs); w.Spiral.Add(gs);
            }
            w.HubLoops.AddRange(w.HubLines);                            // so a broken retreat line is mended too
            if (Debug) M.Log("WEB design: " + w.Variant + ", " + w.HubLines.Count + " retreat lines, " + w.Chords.Count + " threads, " + w.Gumfoot.Count + " gumfoot lines");
            return w;
        }
    }

    partial class Brain
    {
        IEnumerator BuildTangle(Web w)
        {
            // retreat lines first, the retreat held in place until it hangs on three of them
            State = "build-retreat";
            w.Hub.Held = true; w.Hub.HoldP = w.Hub.P;
            foreach (var s in w.HubLines)
            {
                if (sp.Interrupted) yield break;
                yield return GoNode(s.A, 80);
                if (sp.Interrupted) yield break;
                if (!goOk) continue;
                sp.LayFrom = s.A; yield return Straight(Two(Waypoint.OnNode(s.A), Waypoint.OnNode(w.Hub)), 65); sp.LayFrom = null;
                if (sp.Interrupted) yield break;
                w.Activate(s, 0.97f);
            }
            w.Hub.Held = false;
            State = "build-tangle";
            foreach (var c in w.Chords)
            {
                if (sp.Interrupted) yield break;
                if (TornApart(w)) { yield return RestartBuild(w); yield break; }
                if (w.Damaged) { yield return MendBuild(w); if (sp.Interrupted) yield break; State = "build-tangle"; }
                Node a = c[0].A, b = c[1].B;
                if ((!a.Active && !a.Pinned) || (!b.Active && !b.Pinned)) continue;
                yield return GoNode(a, 80);
                if (sp.Interrupted) yield break;
                if (!goOk) continue;
                sp.LayFrom = a; yield return Straight(Two(Waypoint.OnNode(a), Waypoint.OnNode(b)), 70); sp.LayFrom = null;
                if (sp.Interrupted) yield break;
                w.Activate(c[0], 0.98f); w.Activate(c[1], 0.98f);
            }
            State = "build-gumfoot";
            foreach (var s in w.Gumfoot)
            {
                if (sp.Interrupted) yield break;
                if (!s.A.Active) continue;
                yield return GoNode(s.A, 75);
                if (sp.Interrupted) yield break;
                if (!goOk) continue;
                sp.LayFrom = s.A; yield return Straight(Two(Waypoint.OnNode(s.A), Waypoint.OnNode(s.B)), 60); sp.LayFrom = null;
                if (sp.Interrupted) yield break;
                w.Activate(s, 1.0f);
            }
        }
    }
}
