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
                V2 angry; if (NearAngryHill(out angry)) { yield return AntRetreat(angry); continue; }
                // a moving pointer is the most interesting thing on the screen
                if (g.Time > peekCd && V2.Dist(g.CursorPos, sp.Pos) < 420 && !g.MouseBusy) { yield return Peek(); continue; }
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

        // The pointer is the most fascinating thing on the screen. She turns her whole front to keep it in her big
        // eyes, cocks her head this way and that when it stops, edges closer along the surface, and if it holds still
        // within reach she crouches, wiggles her bum, and jumps at it. She's not scared of it, only of being swatted.
        float pointerJumpCd; int headSide = 1;
        IEnumerator Peek()
        {
            State = "peek";
            peekCd = g.Time + M.R(6, 18);
            if (M.Chance(0.6f)) g.Think(M.Chance(0.5f) ? "?" : M.Chance(0.5f) ? "ooh, what's that?" : "hello!", 2.2f);
            float t = 0, dur = M.R(6, 14), tiltT = 0, stillT = 0, stepT = 0;
            while (t < dur)
            {
                if (sp.Interrupted || JumpTarget(250) != null || g.MouseBusy) break;
                V2 c = g.CursorPos; float d = V2.Dist(c, sp.Pos), v = g.CursorVel.Len;
                if (d > 800) break;
                sp.HasFocus = d < 60 * sp.S; sp.Focus = c;                         // close: forelegs reach for it
                sp.HasLook = true; sp.Look = c;
                // (turning round to keep it in front of her is now the body's own doing, in Spider.Update)
                // when it stops, the head cocks one way, then the other: trying to work it out
                if (v < 30) stillT += g.Dt; else stillT = 0;
                tiltT -= g.Dt;
                if (stillT > 0.4f && tiltT <= 0) { headSide = -headSide; sp.Tilt = 0.32f * headSide; tiltT = M.R(0.7f, 1.6f); }
                else if (stillT <= 0.4f) sp.Tilt = M.Clamp(V2.Dot((c - sp.Pos).Norm(), sp.U) * 0.25f, -0.25f, 0.25f);   // eyes up to follow it
                if (v > 2500) { g.Think("!", 1.2f); sp.Flinch = 0.2f; break; }   // a swat
                // close enough and still enough: the shimmy, and a jump
                if (d < 190 && d > 28 && v < 260 && g.Time > pointerJumpCd && sp.Mode == SMode.Walk)
                {
                    yield return PointerJump();
                    break;
                }
                // otherwise edge a little closer along the surface, in short stop-start bursts
                stepT -= g.Dt;
                if (stepT <= 0 && d > 150 && sp.RouteDone)
                {
                    stepT = M.R(0.6f, 1.4f);
                    var seg = g.NearestSeg(sp.Pos, 20);
                    if (seg != null)
                    {
                        float here = seg.Along(sp.Pos), to = M.Clamp(seg.Along(c), seg.A + 6, seg.B - 6);
                        to = here + M.Clamp(to - here, -45, 45);
                        if (Math.Abs(to - here) > 8) { var r = g.Plan(sp, null, seg.Hwnd, seg.Side, seg.At(to)); if (r != null) sp.SetRoute(r, 95, false); }
                    }
                }
                t += g.Dt; yield return null;
            }
            sp.HasFocus = false; sp.HasLook = false; sp.Tilt = 0;
        }

        IEnumerator PointerJump()
        {
            pointerJumpCd = g.Time + M.R(10, 25);
            State = "crouch"; Halt(); sp.Tilt = 0;
            // the wind-up: low, staring, bum wiggling
            float t = 0, wind = M.R(0.7f, 1.2f);
            while (t < wind)
            {
                if (sp.Interrupted) { sp.Shimmy = 0; yield break; }
                sp.HasFocus = true; sp.Focus = g.CursorPos; sp.HasLook = true; sp.Look = g.CursorPos; sp.Shimmy = 1;
                t += g.Dt; yield return null;
            }
            sp.Shimmy = 0; sp.HasLook = false;
            if (sp.Mode != SMode.Walk) yield break;
            V2 aim = g.CursorPos + g.CursorVel * 0.15f, dv = aim - sp.Pos;
            float T = M.Clamp(dv.Len / 520f, 0.24f, 0.45f);
            var vel = new V2(dv.X / T, dv.Y / T - 0.5f * 1500 * T); if (vel.Len > 1400) vel = vel.Norm() * 1400;
            State = "leap"; sp.HasFocus = false; sp.Route = null; sp.RouteDone = true; sp.Release(vel);
            M.Log("jumped at the pointer");
            g.Journal.Count("pointer_pounces"); g.Journal.Milestone("pointer_pounce", "Jumped at the pointer");
            float lt = 0; bool got = false;
            while (sp.Mode != SMode.Walk && lt < 3)
            {
                if (!got && V2.Dist(sp.Pos, g.CursorPos) < 18 * sp.S) { got = true; g.Think(M.Chance(0.5f) ? "got you!" : "gotcha!", 2); g.Trust = Math.Min(1, g.Trust + 0.02f); }
                lt += g.Dt; yield return null;
            }
            if (!got && M.Chance(0.5f)) g.Think(M.Chance(0.5f) ? "missed!" : "hehe", 1.5f);
            State = "groom"; yield return Wait(M.R(0.4f, 0.9f));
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
        // ---- the house spider's funnel web, for a corner: built entirely from solid points.
        // 1. a tube out of the corner, every ring of it tied to the floor (or ceiling) and the wall, so it holds its
        //    shape; she lives in the middle of it
        // 2. a rim line, taut between a far point on the floor and a far point up the wall: the sheet's open edge
        // 3. radials from the funnel mouth to points along the floor, the rim and the wall: the whole quadrant
        // 4. cross-threads woven ring by ring from the outside in
        // Nothing is anchored to free-hanging silk, and nothing is let go until it is tied at both ends.
        Web MakeFunnel(V2[] V, IntPtr[] vh, int[] vs, IntPtr[] eh, int[] es)
        {
            var w = new Web(); w.Tangle = true; w.Advanced = true; w.Variant = "sheet";
            int m = V.Length; w.Verts = new List<Node>();
            for (int i = 0; i < m; i++) { var nd = w.AddNode(V[i]); nd.Pinned = true; nd.Hwnd = vh[i]; nd.Side = vs[i]; w.Verts.Add(nd); }
            w.SurfEdge = new bool[m]; w.Frame = new List<Spring>[m];
            for (int i = 0; i < m; i++) { w.SurfEdge[i] = true; w.Frame[i] = new List<Spring>(); }    // no orb frame to cast
            V2 C = V[0], ex = (V[1] - C).Norm(), ey = (V[2] - C).Norm();
            float a = V2.Dist(V[1], C), b = V2.Dist(V[2], C);
            Func<float, Node> OnFloor = d => { var n = w.AddNode(C + ex * d); n.Pinned = true; n.Hwnd = eh[0]; n.Side = es[0]; return n; };
            Func<float, Node> OnWall = d => { var n = w.AddNode(C + ey * d); n.Pinned = true; n.Hwnd = eh[2]; n.Side = es[2]; return n; };
            // in a floor corner gravity presses the sheet back into the corner instead of hanging it out of it,
            // so she pulls every thread tighter there: the sheet holds its shape rather than slumping
            V2 up0 = (ex + ey).Norm(); float tight = up0.Y < -0.3f ? 0.94f : up0.Y < 0.3f ? 0.97f : 1f;
            Func<Node, Node, int, float, Spring> S = (p, q, kind, taut) => { var sp = w.AddSpring(p, q, kind); w.SheetS.Add(sp); w.Spiral.Add(sp); w.SheetTension[sp] = taut * tight; return sp; };
            Func<V2, float> Fx = v => V2.Dot(v - C, ex); Func<V2, float> Fy = v => V2.Dot(v - C, ey);

            // 1. the tube, along the bisector of the corner
            V2 u = (ex + ey).Norm(), side = (ex - ey).Norm();
            float Lf = 0.4f * Math.Min(a, b); const int K = 5;
            var F = new List<Node>(); var Wl = new List<Node>();
            for (int k = 0; k <= K; k++)
            {
                float f = k / (float)K, sd = 14 + Lf * f, hw = 4 + 9 * (float)Math.Pow(f, 1.3);
                F.Add(w.AddNode(C + u * sd + side * hw)); Wl.Add(w.AddNode(C + u * sd - side * hw));
            }
            var ties = new Dictionary<Node, Node>();
            for (int k = 0; k <= K; k++)
            {
                // every thread of the tube laid under the same light tension, the ties to the surfaces a little harder:
                // (laid at its natural length, the tube went slack as soon as the ties pulled it into shape)
                S(F[k], Wl[k], 2, 0.97f);
                if (k > 0) { S(F[k - 1], F[k], 1, 0.97f); S(Wl[k - 1], Wl[k], 1, 0.97f); S(F[k - 1], Wl[k], 2, 0.97f); S(Wl[k - 1], F[k], 2, 0.97f); }
                var tf = OnFloor(Math.Max(3, Fx(F[k].P) - 3)); S(tf, F[k], 1, 0.95f); ties[F[k]] = tf;
                var tw = OnWall(Math.Max(3, Fy(Wl[k].P) - 3)); S(tw, Wl[k], 1, 0.95f); ties[Wl[k]] = tw;
            }
            // her station is at the mouth of the tube, facing out over the sheet (the tube behind is the retreat),
            // slung from both surfaces directly so her weight doesn't drag the tube down into the corner
            int mid = K - 1;
            w.Hub = w.AddNode(C + u * (14 + Lf * (mid + 0.5f) / K));
            S(w.Hub, F[mid], 1, 0.97f); S(w.Hub, Wl[mid], 1, 0.97f); S(w.Hub, F[mid + 1], 1, 0.97f); S(w.Hub, Wl[mid + 1], 1, 0.97f);
            S(OnFloor(Math.Max(3, Fx(w.Hub.P) - 2)), w.Hub, 1, 0.95f); S(OnWall(Math.Max(3, Fy(w.Hub.P) - 2)), w.Hub, 1, 0.95f);
            var mo = w.AddNode(C + u * (14 + Lf + 7)); w.SheetMouth = mo;
            S(F[K], mo, 1, 0.97f); S(Wl[K], mo, 1, 0.97f);
            // the order she lays the tube: from the corner outward, a ring at a time, her retreat once it's enclosed
            w.SheetPath.Add(ties[F[0]]);
            for (int k = 0; k <= K; k++) { w.SheetPath.Add(F[k]); w.SheetPath.Add(Wl[k]); if (k == mid + 1) w.SheetPath.Add(w.Hub); }
            w.SheetPath.Add(mo);

            // the sheet itself isn't planned: it's grown from the mouth strand by strand (Grow.cs), as far and in
            // whatever directions the surroundings, her silk and her ambition allow
            w.Grows = true;
            foreach (var n in w.Nodes) if (!n.Pinned) { w.SheetSet.Add(n); w.Tube.Add(n); }
            foreach (var sg in w.SheetS) w.Link(sg.A, sg.B);
            if (Debug) M.Log("WEB design: funnel retreat, tube " + (K + 1) + " rings; the sheet will be grown");
            if (w.Grows) return w;

            // 2. the rim
            float fa = a - 6, fb = b - 6;
            var r0 = OnFloor(fa); var r1 = OnWall(fb);
            float rl = V2.Dist(r0.P, r1.P); int rn = Math.Max(2, (int)(rl / 22));
            w.RimPath.Add(r0); Node prev = r0;
            for (int i = 1; i < rn; i++) { var n = w.AddNode(V2.Lerp(r0.P, r1.P, i / (float)rn)); S(prev, n, 0, 0.975f); w.RimPath.Add(n); prev = n; }
            S(prev, r1, 0, 0.975f); w.RimPath.Add(r1);

            // 3. radials to the floor, the rim and the wall, in order of angle round the mouth
            V2 mp = mo.P;
            var ends = new List<Node>();
            for (float d = Fx(F[K].P) + 16; d < fa - 10; d += 22) ends.Add(OnFloor(d));
            foreach (var n in w.RimPath) ends.Add(n);
            for (float d = Fy(Wl[K].P) + 16; d < fb - 10; d += 22) ends.Add(OnWall(d));
            Func<Node, double> Ang = n => Math.Atan2(Fy(n.P) - Fy(mp), Fx(n.P) - Fx(mp));
            ends.Sort((p, q) => Ang(p).CompareTo(Ang(q)));
            var keep = new List<Node>(); double last = -9;
            foreach (var e in ends) { if (V2.Dist(e.P, mp) < 30) continue; double an = Ang(e); if (an - last < 0.075) continue; keep.Add(e); last = an; }
            const float step = 10;
            foreach (var e in keep)
            {
                var rad = new List<Node>(); float L = V2.Dist(e.P, mp); int n = Math.Max(2, (int)(L / step));
                Node pv = mo;
                for (int k = 1; k < n; k++) { var nd = w.AddNode(V2.Lerp(mp, e.P, k / (float)n)); rad.Add(nd); w.SheetNext[pv] = S(pv, nd, 1, 0.99f); pv = nd; }
                w.SheetNext[pv] = S(pv, e, 1, 0.99f);
                w.SheetRows.Add(rad); w.SheetEnds.Add(e);
            }
            // 4. the weave between neighbouring radials, a touch irregular
            for (int i = 0; i + 1 < w.SheetRows.Count; i++)
            {
                var ra = w.SheetRows[i]; var rb = w.SheetRows[i + 1];
                if (Ang(w.SheetEnds[i + 1]) - Ang(w.SheetEnds[i]) > 0.9) continue;
                for (int k = 1; k < ra.Count; k++)
                {
                    int kb = Math.Max(1, Math.Min(rb.Count - 1, k + (M.Chance(0.2f) ? (M.Chance(0.5f) ? 1 : -1) : 0)));
                    if (kb >= rb.Count || V2.Dist(ra[k].P, rb[kb].P) > 62) continue;
                    w.SheetX[ra[k]] = S(ra[k], rb[kb], 2, 0.995f);
                }
            }
            foreach (var n in w.Nodes) if (!n.Pinned) w.SheetSet.Add(n);
            if (Debug) M.Log("WEB design: funnel, tube " + (K + 1) + " rings, rim " + rn + " knots, " + keep.Count + " radials, " + w.SheetX.Count + " cross-threads");
            return w;
        }

        Web MakeTangle(V2[] V, IntPtr[] vh, int[] vs, bool[] surf, IntPtr[] eh, int[] es, V2 hub0)
        {
            if (IsHouse && V.Length == 3) return MakeFunnel(V, vh, vs, eh, es);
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
            float sheetY = top + hgt * 0.62f, sheetH = Math.Max(house ? 26 : 16, hgt * (house ? 0.24f : 0.16f));
            // she lives in the middle of the funnel: the tube runs back from her into the corner and opens out ahead
            if (house) { bool left = hub0.X - lft < rgt - hub0.X; float back = 12 + M.Clamp((rgt - lft) * 0.2f, 34, 70) * 0.5f; hp = new V2(left ? lft + back : rgt - back, sheetY - 6); }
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
            int want = house ? 0 : IsCellar ? (int)M.Clamp(area / 1800f, 18, 40) : (int)M.Clamp(area / 2600f, 8, 22), tries = 0;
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
                    // only the scaffold of knock-down threads above the sheet; the sheet itself is woven below
                    if (mp.Y > sheetY - sheetH * 0.6f) continue;
                    scaffold++;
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
            if (house)
            {
                // a house spider ties every line of its sheet to something solid: points along the surfaces the site
                // touches (never to the free-hanging frame threads, which would just sag into dangling strands)
                var solid = new List<Node>();
                foreach (var a in anchors) if (a.Pinned) solid.Add(a);
                for (int e = 0; e < V.Length; e++)
                {
                    if (!surf[e] || eh == null) continue;
                    V2 p0 = V[e], p1 = V[(e + 1) % V.Length]; float L = V2.Dist(p0, p1);
                    for (float d = 14; d < L - 10; d += 28)
                    {
                        var nd = w.AddNode(V2.Lerp(p0, p1, d / L)); nd.Pinned = true; nd.Hwnd = eh[e]; nd.Side = es[e]; solid.Add(nd);
                    }
                }
                WeaveSheet(w, V, solid, hp, sheetY, sheetH, lft, rgt, hub0.X - lft < rgt - hub0.X);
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
            if (Debug) M.Log("WEB design: " + w.Variant + ", " + w.HubLines.Count + " retreat lines, " + w.Chords.Count + " threads, " + w.Gumfoot.Count + " gumfoot lines, " + w.SheetS.Count + " sheet threads");
            return w;
        }

        // A house spider's web: a woven tube (the funnel) running from her retreat in the corner out to its mouth, and
        // from the mouth a fan-shaped sheet: radial threads spread out to anchor points around the space, then dense
        // cross-threads woven ring by ring from the outside in, sweeping back and forth across the radials. Every
        // thread is real and under tension, so it sags, shivers and tears like silk.
        void WeaveSheet(Web w, V2[] V, List<Node> anchors, V2 hp, float sheetY, float sheetH, float lft, float rgt, bool left)
        {
            float dir = left ? 1 : -1, width = rgt - lft;
            float Lf = M.Clamp(width * 0.2f, 34, 70) * 0.7f;
            Func<Node, Node, int, Spring> S = (a, b, kind) => { var sp = w.AddSpring(a, b, kind); w.SheetS.Add(sp); w.Spiral.Add(sp); return sp; };
            // the funnel: stations out from the retreat to a wide mouth, top and bottom edges woven across
            var T = new List<Node>(); var B = new List<Node>();
            int ns = 5; float cy = sheetY - 4;
            for (int i = 1; i <= ns; i++)
            {
                float f = i / (float)ns, x = hp.X + dir * Lf * f, hh = 7 + 10 * (float)Math.Pow(f, 1.3);
                V2 pt = new V2(x, cy - hh + (hp.Y - cy) * (1 - f)), pb = new V2(x, cy + hh * 0.75f + (hp.Y - cy) * (1 - f));
                if (!InPoly(V, pt) || !InPoly(V, pb)) break;
                T.Add(w.AddNode(pt)); B.Add(w.AddNode(pb));
            }
            for (int i = 0; i < T.Count; i++)
            {
                Node pt = i == 0 ? w.Hub : T[i - 1], pb = i == 0 ? w.Hub : B[i - 1];
                S(pt, T[i], 1); S(pb, B[i], 1); S(T[i], B[i], 2);
                if (i > 0) { S(pt, B[i], 2); S(pb, T[i], 2); }
                Node up = null; float bu = 160; foreach (var a in anchors) if (a.P.Y < T[i].P.Y - 10) { float d = V2.Dist(a.P, T[i].P); if (d < bu) { bu = d; up = a; } }
                if (up != null && i % 2 == 1) S(up, T[i], 1);              // the tube slung from above
            }
            // behind her the tube narrows into the corner, tied off there
            var BT = new List<Node>(); var BB = new List<Node>();
            for (int i = 1; i <= 3; i++)
            {
                float f = i / 3f, x = hp.X - dir * (Lf * 0.75f) * f, hh = 7 - 4.5f * f;
                V2 pt = new V2(x, hp.Y - hh), pb = new V2(x, hp.Y + hh * 0.75f);
                if (!World.V.Contains(pt.X, pt.Y)) break;
                BT.Add(w.AddNode(pt)); BB.Add(w.AddNode(pb));
            }
            for (int i = 0; i < BT.Count; i++)
            {
                Node pt = i == 0 ? w.Hub : BT[i - 1], pb = i == 0 ? w.Hub : BB[i - 1];
                S(pt, BT[i], 1); S(pb, BB[i], 1); S(BT[i], BB[i], 2);
                if (i > 0) { S(pt, BB[i], 2); S(pb, BT[i], 2); }
            }
            if (BT.Count > 0)
                foreach (var e in new[] { BT[BT.Count - 1], BB[BB.Count - 1] })
                {
                    var near = new List<Node>(anchors); near.Sort((a, b) => V2.Dist(a.P, e.P).CompareTo(V2.Dist(b.P, e.P)));
                    int c = 0; foreach (var a in near) { if (V2.Dist(a.P, e.P) < 8) continue; S(e, a, 1); if (++c >= 2) break; }
                }
            w.SheetPath.Add(w.Hub);
            for (int i = 0; i < BT.Count; i++) { w.SheetPath.Add(BT[i]); w.SheetPath.Add(BB[i]); }
            w.SheetPath.Add(w.Hub);
            foreach (var n in T) w.SheetPath.Add(n);
            for (int i = 0; i < B.Count; i++) w.SheetPath.Add(B[i]);
            // the mouth
            V2 mp = T.Count > 0 ? (T[T.Count - 1].P + B[B.Count - 1].P) * 0.5f + new V2(dir * 6, 0) : hp + new V2(dir * 10, 0);
            var mo = w.AddNode(mp); w.SheetMouth = mo;
            if (T.Count > 0) { S(T[T.Count - 1], mo, 1); S(B[B.Count - 1], mo, 1); } else S(w.Hub, mo, 1);
            // the mouth is guyed out to its surroundings, above, below and behind, so it holds its shape against the
            // pull of the fan
            var guys = new List<Spring>();
            foreach (var q in new[] { mo, T.Count > 0 ? T[T.Count - 1] : mo, B.Count > 0 ? B[B.Count - 1] : mo, T.Count > 2 ? T[T.Count / 2] : mo })
            {
                Node up = null, dn = null, bk = null; float bu = 300, bdn = 300, bb = 300;
                foreach (var a in anchors)
                {
                    float d = V2.Dist(a.P, q.P); if (d < 10) continue;
                    if (a.P.Y < q.P.Y - 8 && (a.P.X - q.P.X) * dir < 30 && d < bu) { bu = d; up = a; }
                    if (a.P.Y > q.P.Y + 8 && d < bdn) { bdn = d; dn = a; }
                    if ((a.P.X - q.P.X) * dir < -20 && d < bb) { bb = d; bk = a; }
                }
                if (up != null) guys.Add(S(q, up, 1));
                if (dn != null && (q == mo || q == (B.Count > 0 ? B[B.Count - 1] : mo))) guys.Add(S(q, dn, 1));
                if (bk != null && q == mo) guys.Add(S(q, bk, 1));
            }
            w.SheetPath.Add(mo);
            // the radials: out to anchors across the space, spread evenly round the fan
            var cand = new List<Node>();
            foreach (var a in anchors)
            {
                V2 d = a.P - mp; float L = d.Len;
                if (L < 50 || L > 430) continue;
                if (d.X * dir < -0.15f * L) continue;                         // not back behind the funnel
                cand.Add(a);
            }
            cand.Sort((a, b) => Math.Atan2(a.P.Y - mp.Y, (a.P.X - mp.X) * dir).CompareTo(Math.Atan2(b.P.Y - mp.Y, (b.P.X - mp.X) * dir)));
            var ends = new List<Node>(); double lastA = -9;
            foreach (var a in cand)
            {
                double ang = Math.Atan2(a.P.Y - mp.Y, (a.P.X - mp.X) * dir);
                if (ang - lastA < 0.13) continue;
                ends.Add(a); lastA = ang;
                if (ends.Count >= 18) break;
            }
            if (Debug) { string es = ""; foreach (var e in ends) es += " (" + (int)e.P.X + "," + (int)e.P.Y + (e.Pinned ? " pin" : " free") + ")"; M.Log("SHEET: mouth " + (int)mp.X + "," + (int)mp.Y + " dir " + dir + ", " + ends.Count + " radial ends:" + es); }
            const float step = 12;
            foreach (var e in ends)
            {
                var rad = new List<Node>(); float L = V2.Dist(e.P, mp); int n = Math.Max(2, (int)(L / step));
                Node prev = mo;
                for (int k = 1; k < n; k++)
                {
                    var nd = w.AddNode(V2.Lerp(mp, e.P, k / (float)n)); rad.Add(nd);
                    w.SheetNext[prev] = S(prev, nd, 1); prev = nd;
                }
                w.SheetNext[prev] = S(prev, e, 1);
                w.SheetRows.Add(rad); w.SheetEnds.Add(e);
            }
            // cross-threads between neighbouring radials, ring by ring (a touch irregular, the way real ones are)
            for (int i = 0; i + 1 < w.SheetRows.Count; i++)
            {
                var a = w.SheetRows[i]; var b = w.SheetRows[i + 1];
                double ga = Math.Atan2(w.SheetEnds[i + 1].P.Y - mp.Y, (w.SheetEnds[i + 1].P.X - mp.X) * dir) - Math.Atan2(w.SheetEnds[i].P.Y - mp.Y, (w.SheetEnds[i].P.X - mp.X) * dir);
                if (ga > 1.1) continue;                                        // too wide a gap to bridge
                for (int k = 1; k < a.Count; k++)
                {
                    int kb = Math.Max(1, Math.Min(b.Count - 1, k + (M.Chance(0.25f) ? (M.Chance(0.5f) ? 1 : -1) : 0)));
                    if (kb >= b.Count) continue;
                    if (V2.Dist(a[k].P, b[kb].P) > 60) continue;
                    w.SheetX[a[k]] = S(a[k], b[kb], 2);
                }
            }
            foreach (var r in w.SheetRows) foreach (var n in r) w.SheetSet.Add(n);
            foreach (var n in w.SheetPath) if (n != w.Hub) w.SheetSet.Add(n);
            // how taut each kind of thread is laid: guys pulled hard so the mouth holds against the fan, radials firm,
            // the weave just snug, the tube itself at its natural length
            foreach (var sp in w.SheetS) w.SheetTension[sp] = 1f;
            foreach (var g in guys) w.SheetTension[g] = 0.92f;
            foreach (var kv in w.SheetNext) w.SheetTension[kv.Value] = 0.97f;
            foreach (var kv in w.SheetX) w.SheetTension[kv.Value] = 0.985f;
        }
    }

    partial class Brain
    {
        // Lays the house spider's web in the order the design describes: the tube, the rim, the radials, the weave.
        IEnumerator WeaveSheet(Web w)
        {
            LetGoAll();
            var down = new HashSet<Node>(); foreach (var n in w.Nodes) if (n.Pinned || n.Active) down.Add(n);
            Action<Node> Arrive = n =>
            {
                down.Add(n);
                foreach (var s in w.SheetS) if (!s.Active && !s.Broken && down.Contains(s.A) && down.Contains(s.B)) w.Activate(s, Taut(w, s));
                Settle(w);
            };
            // 1. the tube, ring by ring out of the corner
            State = "build-funnel";
            Node prev = w.SheetPath[0];
            yield return GoNode(prev, 80);
            if (sp.Interrupted) yield break;
            if (!goOk) { Abort(w); yield break; }
            for (int i = 1; i < w.SheetPath.Count; i++)
            {
                var n = w.SheetPath[i];
                if (sp.Interrupted) yield break;
                if (TornApart(w)) { LetGoAll(); yield return RestartBuild(w); yield break; } if (g.SilkLow) { yield return SilkPause(); if (sp.Interrupted) yield break; }
                yield return LayTo(w, prev, n, 60);
                if (sp.Interrupted) yield break;
                Arrive(n); prev = n;
                if (i % 2 == 0) yield return Wait(0.15f);          // combing the tube wall
            }
            var mo = w.SheetMouth;
            // 2. the rim: a bridge line from the far floor point to the far wall point
            State = "build-sheet";
            if (w.RimPath.Count > 1)
            {
                yield return GoNode(w.RimPath[0], 90);
                if (sp.Interrupted) yield break;
                if (goOk)
                {
                    Node at = w.RimPath[0];
                    for (int i = 1; i < w.RimPath.Count; i++) { var n = w.RimPath[i]; yield return LayTo(w, at, n, 80); if (sp.Interrupted) yield break; at = n; }
                    for (int i = 1; i < w.RimPath.Count; i++) Arrive(w.RimPath[i]);
                }
            }
            // 3. radials, from the middle of the fan outward alternately
            int R = w.SheetRows.Count; var order = new List<int>();
            for (int d = 0; d < R; d++) { int i = R / 2 + ((d % 2 == 0) ? d / 2 : -(d / 2 + 1)); if (i >= 0 && i < R) order.Add(i); }
            foreach (int i in order)
            {
                if (sp.Interrupted) yield break;
                if (TornApart(w)) { LetGoAll(); yield return RestartBuild(w); yield break; } if (g.SilkLow) { yield return SilkPause(); if (sp.Interrupted) yield break; }
                var end = w.SheetEnds[i];
                if (!mo.Active || (!end.Pinned && !end.Active)) continue;
                yield return GoNode(mo, 90);
                if (sp.Interrupted) yield break;
                if (!goOk) continue;
                Node at = mo;
                foreach (var n in w.SheetRows[i]) { yield return LayTo(w, at, n, 85); if (sp.Interrupted) yield break; down.Add(n); at = n; }
                yield return Straight(Two(Waypoint.OnNode(at), Waypoint.OnNode(end)), 85);
                if (sp.Interrupted) yield break;
                Spring tail; if (w.SheetNext.TryGetValue(at, out tail)) w.Activate(tail, Taut(w, tail));
                Settle(w);
            }
            // 4. the weave: ring by ring from the outside in, back and forth across the fan
            int maxK = 0; foreach (var r in w.SheetRows) maxK = Math.Max(maxK, r.Count);
            bool fwd = true; int laid = 0;
            for (int k = maxK - 1; k >= 1; k--)
            {
                var ring = new List<Node>();
                for (int i = 0; i < R; i++) if (k < w.SheetRows[i].Count) ring.Add(w.SheetRows[i][k]);
                if (!fwd) ring.Reverse(); fwd = !fwd;
                Node cur = null;
                foreach (var n in ring)
                {
                    if (sp.Interrupted) yield break;
                    if (!n.Active || n.Held) { cur = null; continue; }
                    Spring c = null, x;
                    if (cur != null && w.SheetX.TryGetValue(cur, out x) && x.B == n) c = x;
                    else if (cur != null && w.SheetX.TryGetValue(n, out x) && x.B == cur) c = x;
                    if (c == null) { yield return GoNode(n, 90); if (sp.Interrupted) yield break; if (!goOk) { cur = null; continue; } }
                    else
                    {
                        yield return Straight(Two(Waypoint.OnNode(cur), Waypoint.OnNode(n)), 90);
                        if (sp.Interrupted) yield break;
                        w.Activate(c, Taut(w, c));
                        if (++laid % 12 == 0 && TornApart(w)) { LetGoAll(); yield return RestartBuild(w); yield break; }
                    }
                    cur = n;
                }
                foreach (var kv in w.SheetX) if (!kv.Value.Active && kv.Key.Active && kv.Value.B.Active && !kv.Key.Held && !kv.Value.B.Held && V2.Dist(kv.Key.P, sp.Pos) < 30) w.Activate(kv.Value, Taut(w, kv.Value));
            }
            foreach (var kv in w.SheetX) if (!kv.Value.Active && kv.Key.Active && kv.Value.B.Active) w.Activate(kv.Value, Taut(w, kv.Value));
            Settle(w);
            LetGoAll();                                     // (anything still not tied in is a loose end, trimmed next)
            if (w.Grows)
            {
                State = "build-sheet";
                yield return GrowSession(w, 25 + (int)(25 * g.Ambition()), "laying out the first of the sheet from the retreat");
            }
        }

        // loose ends: a thread that ends in mid-air (tied to nothing) is reeled in and eaten, the way a spider tidies
        // up stray lines; repeated, since eating one can leave another hanging
        IEnumerator TrimLooseEnds(Web w)
        {
            int eaten = 0;
            for (int pass = 0; pass < 8; pass++)
            {
                var loose = new List<Spring>();
                foreach (var s in w.Springs)
                {
                    if (!s.Active) continue;
                    bool a = !s.A.Pinned && !s.A.Held && s.A.Deg <= 1 && s.A != w.Hub, b = !s.B.Pinned && !s.B.Held && s.B.Deg <= 1 && s.B != w.Hub;
                    if (a || b) loose.Add(s);
                }
                if (loose.Count == 0) break;
                foreach (var s in loose) { if (s.Active) { g.EatSilk(s); eaten++; } }
                yield return Wait(0.05f);
            }
            if (eaten > 0 && g.Debug) M.Log("BUILD: tidied up " + eaten + " loose threads");
        }

        static float Taut(Web w, Spring s) { float t; return w.SheetTension.TryGetValue(s, out t) ? t : 1f; }

        IEnumerator LayTo(Web w, Node from, Node n, float speed)
        {
            n.Held = true; n.HoldP = n.P;
            foreach (var s in w.SheetS) if (!s.Active && ((s.A == from && s.B == n) || (s.B == from && s.A == n))) w.Activate(s, Taut(w, s));
            yield return Straight(Two(Waypoint.OnNode(from), Waypoint.OnNode(n)), speed);
        }

        // A spider never lets go of a line with a free end. After each thread, everything that isn't tied at both
        // ends to solid structure (found by repeatedly stripping away knots with only one thread) stays held where
        // she is working; a knot that is properly tied in is let go, and never held again (so a web torn later
        // falls apart naturally).
        readonly HashSet<Node> sheetHeld = new HashSet<Node>(), sheetTied = new HashSet<Node>();
        void Settle(Web w)
        {
            var adj = new Dictionary<Node, List<Node>>();
            foreach (var s in w.Springs)
            {
                if (!s.Active) continue;
                List<Node> l;
                if (!adj.TryGetValue(s.A, out l)) adj[s.A] = l = new List<Node>(); l.Add(s.B);
                if (!adj.TryGetValue(s.B, out l)) adj[s.B] = l = new List<Node>(); l.Add(s.A);
            }
            var deg = new Dictionary<Node, int>(); var q = new Queue<Node>(); var loose = new HashSet<Node>();
            foreach (var kv in adj) { deg[kv.Key] = kv.Value.Count; if (kv.Value.Count <= 1 && !kv.Key.Pinned) { q.Enqueue(kv.Key); loose.Add(kv.Key); } }
            while (q.Count > 0)
            {
                var n = q.Dequeue();
                foreach (var o in adj[n]) { if (o.Pinned || loose.Contains(o)) continue; if (--deg[o] <= 1) { loose.Add(o); q.Enqueue(o); } }
            }
            foreach (var n in w.SheetSet)
            {
                if (!n.Active || sheetTied.Contains(n)) continue;
                if (loose.Contains(n)) { if (!n.Held) { n.Held = true; n.HoldP = n.P; } sheetHeld.Add(n); }
                else { n.Held = false; sheetHeld.Remove(n); sheetTied.Add(n); }
            }
        }
        void LetGoAll() { foreach (var n in sheetHeld) n.Held = false; sheetHeld.Clear(); sheetTied.Clear(); }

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
            if (w.SheetPath.Count > 1) { yield return WeaveSheet(w); if (sp.Interrupted || !w.Building) yield break; }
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
            yield return TrimLooseEnds(w);
            if (sp.Interrupted) yield break;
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
