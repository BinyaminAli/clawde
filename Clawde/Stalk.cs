using System;
using System.Collections;
using System.Collections.Generic;
using SpiderShared;

namespace DeskSpider
{
    // Off-web hunting: flies settle on window edges and the taskbar to rest and groom. A spider that spots one walks
    // over, then creeps the last stretch in short stop-start steps (a fly's eyes catch fast motion, not a slow creep)
    // and finishes with a lunge. Rush too early and the fly is gone.
    partial class Brain
    {
        float stalkCd = 30;

        // A wasp in the web is more danger than dinner: she edges up, sizes it up from a leg's length away, and
        // snips the thread it hangs from so it drops free, then goes back to mend the hole.
        IEnumerator CutLoose(Fly f)
        {
            State = "cut-wasp";
            g.Think("a wasp! cutting it loose", 3.5f);
            float t = 0;
            g.Track("cutting the wasp free", () => State == "cut-wasp" ? t / 2.2f : -1);
            while (t < 2.2f)
            {
                if (f.Sp == null || sp.Interrupted) { f.Taken = false; sp.HasFocus = false; sp.Wiggle = false; yield break; }
                sp.HasFocus = true; sp.Focus = f.P; sp.Wiggle = t > 0.8f;
                t += g.Dt; yield return null;
            }
            sp.Wiggle = false; sp.HasFocus = false;
            var s = f.Sp;
            f.Ignored = true; f.Taken = false; f.Dead = true; f.Sp = null;
            if (s != null && s.Kind == 2) g.CutStrand(s);              // only the sticky thread: never a spoke or the frame
            g.Journal.Count("wasps_cut"); g.Journal.Milestone("first_wasp", "Cut a wasp out of the web");
            M.Log("cut a wasp loose from the web");
            if (g.Online && f.NetId >= 0) g.Send(new Dictionary<string, object> { { "type", "free_prey" }, { "fly", f.NetId } });
            sp.LungeT = 0; yield return Wait(M.R(0.6f, 1.2f));      // backs off a step while it buzzes away
        }

        public PFly LandedPrey(float range)
        {
            if (!g.Online || g.Time < stalkCd || g.Energy > 99 || g.Ko) return null;
            PFly best = null; float bd = range;
            foreach (var pf in g.SeenFlies.Values)
            {
                if (pf.State != "landed" || g.Time - pf.T > 0.6f || pf.Kind == "wasp") continue;
                float d = V2.Dist(pf.Pos, sp.Pos);
                if (d < bd) { bd = d; best = pf; }
            }
            return best;
        }

        // null while it is still sitting there (or simply out of view); otherwise why it is no longer a target
        string PreyGone(int id, out PFly pf)
        {
            if (!g.SeenFlies.TryGetValue(id, out pf)) return "gone";
            if (pf.State != "landed" && g.Time - pf.T < 1f) return "flew off";
            return null;
        }

        IEnumerator StalkFly(PFly prey)
        {
            int id = prey.Id; string kind = prey.Kind ?? "fly";
            stalkCd = g.Time + M.R(12, 30);
            var seg = g.NearestSeg(prey.Pos, 14);
            if (seg == null || !seg.Hz || seg.N.Y > -0.5f) yield break;
            State = "stalk"; M.Log("spotted a " + kind + " resting on a window edge, stalking it");
            sp.HasFocus = true; sp.Focus = prey.Pos;
            yield return Wait(M.R(0.3f, 0.9f));                       // locks on before moving

            // 1. the approach: an ordinary walk to a spot well short of it on the same edge
            float from = sp.Pos.X < prey.Pos.X ? -1 : 1;
            float stand = M.Clamp(prey.Pos.X + from * M.R(70, 95), seg.A + 6, seg.B - 6);
            var route = g.Plan(sp, null, seg.Hwnd, seg.Side, seg.At(stand));
            if (route == null) { M.Log("no way over to the " + kind); sp.HasFocus = false; yield break; }
            sp.SetRoute(route, 80, false);
            PFly pf; string why;
            while (!sp.RouteDone)
            {
                if (sp.Interrupted) yield break;
                if ((why = PreyGone(id, out pf)) != null) { Halt(); M.Log("the " + kind + " " + why + " before I got there"); g.Think("it got away"); sp.HasFocus = false; yield break; }
                yield return null;
            }
            if (sp.RouteFailed || V2.Dist(sp.Pos, seg.At(stand)) > 30) { M.Log("couldn't reach the " + kind + " (" + (sp.RouteFailed ? "route failed" : (int)V2.Dist(sp.Pos, seg.At(stand)) + "px short") + ")"); sp.HasFocus = false; yield break; }

            // 2. the creep: a few pixels at a time, freezing in between, legs drawn in
            State = "creep";
            float lastSeen = g.Time;
            for (int step = 0; step < 40; step++)
            {
                if (sp.Interrupted) yield break;
                if ((why = PreyGone(id, out pf)) != null) { M.Log("the " + kind + " " + why + " (it saw me)"); g.Think("it saw me..."); sp.HasFocus = false; yield break; }
                if (g.Time - pf.T < 0.6f) lastSeen = g.Time;
                if (g.Time - lastSeen > 4) { M.Log("lost sight of the " + kind); sp.HasFocus = false; yield break; }
                float d = Math.Abs(sp.Pos.X - pf.Pos.X), dir = Math.Sign(pf.Pos.X - sp.Pos.X);
                sp.HasFocus = true; sp.Focus = pf.Pos;
                if (d <= 34) break;
                float stepLen = Math.Min(d - 30, M.R(6, 15));
                yield return GoSurf(seg, M.Clamp(sp.Pos.X + dir * stepLen, seg.A + 4, seg.B - 4), M.R(10, 17));
                if (!goOk) { M.Log("lost my footing creeping up on the " + kind); sp.HasFocus = false; yield break; }
                sp.HasFocus = true; sp.Focus = pf.Pos;
                yield return Wait(M.R(0.3f, 1.4f));                   // freeze
            }

            // 3. the lunge
            if ((why = PreyGone(id, out pf)) != null) { M.Log("the " + kind + " " + why + " just before the lunge"); sp.HasFocus = false; yield break; }
            State = "pounce";
            float tx = pf.Pos.X - Math.Sign(pf.Pos.X - sp.Pos.X) * 4;
            sp.LungeT = 0.28f;
            yield return GoSurf(seg, M.Clamp(tx, seg.A + 3, seg.B - 3), 280);
            if (sp.Interrupted) yield break;
            yield return ClaimFly(id);
            if (!claimOk)
            {
                M.Log("pounced at the " + kind + " and missed"); g.Think("missed!");
                sp.HasFocus = false;
                yield return Still(M.R(1f, 2.5f));                    // sits a moment, as if surprised
                yield break;
            }

            // 4. bite, a quick wrap, and feed right there on the edge
            M.Log("caught a " + kind + " on the window edge");
            g.Journal.Count("stalks");
            yield return FeedOn(id, kind);
        }

        // after a successful claim off the web: bite, a quick wrap, and feed where it is
        IEnumerator FeedOn(int id, string kind)
        {
            State = "feed";
            var f = new Fly(); f.NetId = id; f.Kind = kind; f.P = sp.Pos; f.Carried = true; f.Taken = true;
            g.Flies.Add(f);
            float t = 0, wrapT = g.IsJumper ? 0.3f : 1.2f;                   // jumping spiders just bite and hold on
            while (t < wrapT)
            {
                if (sp.Interrupted) yield break;
                sp.HasFocus = true; sp.Focus = f.P; sp.Wiggle = true; f.Wrap = g.IsJumper ? 0 : t / wrapT;
                t += g.Dt; yield return null;
            }
            f.Wrapped = !g.IsJumper; f.Wrap = g.IsJumper ? 0 : 1; sp.Wiggle = false;
            t = 0; float eatT = Math.Max(2.4f, (float)Rules.EatTime + 0.8f - wrapT) + (kind == "moth" ? 1.5f : kind == "gnat" ? -0.6f : 0);
            g.Track("eating the " + kind, () => State == "feed" ? t / eatT : -1);
            while (t < eatT)
            {
                if (sp.Interrupted) yield break;
                sp.HasFocus = true; sp.Focus = f.P; f.Eat = t / eatT * 0.9f;
                t += g.Dt; yield return null;
            }
            yield return HubMealWait(id); if (sp.Interrupted) yield break;
            g.Send(new Dictionary<string, object> { { "type", "eat_fly" }, { "fly", id } });
            f.Dead = true; sp.HasFocus = false;
            g.DropHusk(f.P, kind, false);
            g.AddGrowth(Game.PreyMeal(kind));
            g.Journal.Ate(kind);
            M.Log("ate the " + kind + " and dropped the husk");
            State = "groom";
            sp.Wiggle = true; sp.HasFocus = true; sp.Focus = sp.Pos + sp.F * (6 * sp.S);
            yield return Wait(M.R(1.2f, 2.5f));
            sp.Wiggle = false; sp.HasFocus = false;
        }
    }
}
