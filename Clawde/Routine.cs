// Between stints at the hub: the small outings that fill a spider's day. Without them it spent nearly half its time
// motionless at the hub. Dangling on a dragline, checking the egg sac, walking the frame of the web, a daytime nap,
// or a stroll.
using System;
using System.Collections;
using System.Collections.Generic;
using SpiderShared;

namespace DeskSpider
{
    partial class Brain
    {
        IEnumerator Outing()
        {
            var w = MyWeb;
            EggSac sac = null; float sd = 900;
            foreach (var s in g.Sacs) if (!s.Hatched && s.Build >= 1 && V2.Dist(s.P, sp.Pos) < sd) { sd = V2.Dist(s.P, sp.Pos); sac = s; }
            float r = M.R(0, 1);
            if (g.Light > 0.7f && r < 0.18f) { yield return DayRest(); yield break; }
            if (sac != null && r < 0.45f) { yield return VisitSac(sac); yield break; }
            var kw = M.Chance(0.08f + 0.3f * g.Social) ? KinWeb(1100) : null;
            if (kw != null && g.Energy > 40) { yield return VisitKin(kw); yield break; }
            if (r < 0.62f) { yield return Dangle(); yield break; }
            if (r < 0.8f && w != null && Usable(w)) { yield return Inspect(w); yield break; }
            yield return Wander();
        }

        // lets itself down on a dragline from the hub, hangs and turns in the air, then reels itself back up
        IEnumerator Dangle()
        {
            if (sp.Mode != SMode.Walk) yield break;
            State = "dangle";
            sp.StartFall(true);
            float t = 0, hang = M.R(5, 12);
            g.Track("hanging around", () => State == "dangle" ? t / hang : -1);
            while (t < hang)
            {
                if (sp.Interrupted) yield break;
                if (M.Chance(g.Dt * 0.6f)) { var lg = sp.Legs[M.Rng.Next(8)]; if (!lg.Lost) lg.Twitch = M.R(0.3f, 0.7f); }
                t += g.Dt; yield return null;
            }
            State = "climb"; sp.ClimbBack = true;
            t = 0; while (sp.Mode != SMode.Walk && t < 25) { if (sp.Interrupted) break; t += g.Dt; yield return null; }
            sp.ClimbBack = false;
        }

        IEnumerator VisitSac(EggSac sac)
        {
            State = "visit-sac";
            var s = g.NearestSeg(sac.Anchor, 16);
            if (s == null) yield break;
            yield return GoSurf(s, M.Clamp(s.Along(sac.Anchor), s.A + 6, s.B - 6), 70);
            if (!goOk || sp.Interrupted) yield break;
            State = "tend-sac";
            float t = 0, dur = M.R(4, 8);
            g.Track("checking my eggs", () => State == "tend-sac" ? t / dur : -1);
            while (t < dur)
            {
                if (sp.Interrupted) { sp.Wiggle = false; yield break; }
                sp.HasFocus = true; sp.Focus = sac.P; sp.Wiggle = t > 1 && t < dur - 1;
                t += g.Dt; yield return null;
            }
            sp.Wiggle = false; sp.HasFocus = false;
        }

        // a round of the frame: out to each anchor, a tug on the line, and on to the next
        IEnumerator Inspect(Web w)
        {
            State = "inspect";
            var verts = new List<Node>(); foreach (var v in w.Verts) if (v.Active || v.Pinned) verts.Add(v);
            int done = 0;
            g.Track("checking the frame", () => State == "inspect" ? done / (float)Math.Max(1, verts.Count) : -1);
            foreach (var v in verts)
            {
                if (!Usable(w)) yield break;
                yield return GoNode(v, 75);
                if (sp.Interrupted) yield break;
                if (goOk) { g.FlexWeb(w, sp.U, 0.6f); yield return Wait(M.R(0.4f, 1.1f)); }
                done++;
            }
        }
    }
}
