// Reactions to the world around it.
// Territory: with "Housemates get along" on, spiders don't bite each other, but a housemate who wanders up to the
// edge of a web still gets warned off: the owner turns, raises its front legs and plucks its web hard. The visitor
// sees the display and backs away. Squabbles without the bloodshed.
// Your windows: dragging a window right next to its web shakes the whole thing. It rushes to the hub and clings on,
// less each time as it learns that a moving window never actually hurts it.
using System;
using System.Collections;
using System.Collections.Generic;
using SpiderShared;

namespace DeskSpider
{
    partial class Game
    {
        public bool RealKin(int id) { Rival r; return Rivals.TryGetValue(id, out r) && Kin.Contains(r.Name); }
        public bool Housemate(Rival r) { return r.Impl == "claude-clawde" && !Kin.Contains(r.Name); }

        float shakeHabit, windowShookT = -999, backOffT = -999;

        // ---- glances: when idle, she notices things moving nearby (an ant, a falling husk, a visitor, the pointer
        // drifting past, a fly buzzing about) and lifts her forelegs toward them for a moment; ground spiders turn to
        // look. Then her attention drifts back.
        float glanceT, glanceCd = 3; V2 glanceAt; string glanceWhat;
        static readonly HashSet<string> idleStates = new HashSet<string> { "hub", "rest", "bask", "guard", "day-retreat", "hide", "watch", "groom" };
        void UpdateGlance(float dt)
        {
            if (glanceT > 0)
            {
                glanceT -= dt;
                // follow a moving target
                if (glanceWhat == "pointer")
                {
                    glanceAt = CursorPos;
                    // a jumper doesn't lose interest in something that keeps moving about near her
                    if (IsJumper && CursorVel.Len > 40 && V2.Dist(CursorPos, Sp.Pos) < 800) glanceT = Math.Max(glanceT, 1.2f);
                }
                else if (glanceWhat == "male" && Male != null) glanceAt = Male.Pos;
                else if (glanceWhat == "ant") { Ant best = NearAnt(glanceAt, 30); if (best != null) glanceAt = new V2(best.X, best.Y - 2); }
                bool ok = idleStates.Contains(Br.State) && Sp.Mode == SMode.Walk && Sp.RouteDone && !Sp.HasFocus;
                if (glanceT <= 0 || !ok) { glanceT = 0; Sp.HasLook = false; if (IsJumper) Sp.Tilt = 0; glanceCd = IsJumper ? M.R(0.8f, 3f) : M.R(2.5f, 7f); return; }
                Sp.HasLook = true; Sp.Look = glanceAt;
                if (IsJumper) Sp.Tilt = M.Clamp(V2.Dot((glanceAt - Sp.Pos).Norm(), Sp.U) * 0.3f, -0.3f, 0.3f);   // eyes up (or down) to it
                // a jumper (and a house spider on the floor) turns its whole front toward it
                if (IsHouse && Br.MyWeb == null)
                {
                    float side = V2.Dot(glanceAt - Sp.Pos, Sp.U.Right());
                    if (Math.Abs(side) > 25 && Math.Sign(side) != Sp.Facing) Sp.Facing = Math.Sign(side);
                }
                return;
            }
            Sp.HasLook = false;
            glanceCd -= dt; if (glanceCd > 0) return;
            glanceCd = 0.5f;
            if (!idleStates.Contains(Br.State) || Sp.Mode != SMode.Walk || !Sp.RouteDone || Sp.HasFocus) return;
            V2 p = Sp.Pos; float bd = float.MaxValue; string what = null; V2 at = p;
            float obs = IsJumper ? 1.7f : 1;                                       // a jumper sees far more, and misses nothing
            Action<V2, float, string> consider = (q, r, w) => { float d = V2.Dist(q, p); if (d < r && d > 12 * Sp.S && d / r < bd) { bd = d / r; at = q; what = w; } };
            foreach (var a in Ants) if (a.Delay <= 0) consider(new V2(a.X, a.Y - 2), 260 * obs, "ant");
            foreach (var h in Husks) if (!h.Landed) consider(h.P, 220 * obs, "husk");
            if (Male != null) consider(Male.Pos, 320 * obs, "male");
            float cv = CursorVel.Len; if (cv > 40 && cv < 700) consider(CursorPos, 200 * obs, "pointer");
            if (what == null) return;
            if (!M.Chance(IsJumper ? 0.95f : what == "male" ? 0.9f : what == "ant" ? 0.45f : 0.35f)) { glanceCd = M.R(1, 3); return; }
            glanceAt = at; glanceWhat = what; glanceT = M.R(0.8f, 2.4f);
            if (Debug) M.Log("glance: " + what);
        }

        void UpdateReactions(float dt)
        {
            shakeHabit = Math.Max(0, shakeHabit - dt / 600f);
            // a window being dragged right beside the web
            var w = Br.MyWeb;
            if (w != null && w.Complete && w.Hub != null && Time - windowShookT > 4 && Sp.Mode == SMode.Walk)
            {
                float rad = 0; foreach (var n in w.RadEnd) rad = Math.Max(rad, V2.Dist(n.P, w.Hub.P));
                foreach (var kv in World.Cur)
                {
                    Win a; if (!World.Prev.TryGetValue(kv.Key, out a)) continue;
                    var b = kv.Value.R;
                    int mv = Math.Abs(b.L - a.R.L) + Math.Abs(b.T - a.R.T) + Math.Abs(b.R - a.R.R) + Math.Abs(b.B - a.R.B);
                    if (mv < 6) continue;
                    float dx = Math.Max(Math.Max(b.L - w.Hub.P.X, w.Hub.P.X - b.R), 0), dy = Math.Max(Math.Max(b.T - w.Hub.P.Y, w.Hub.P.Y - b.B), 0);
                    if ((float)Math.Sqrt(dx * dx + dy * dy) > rad + 120) continue;
                    windowShookT = Time;
                    Br.WindowShook(shakeHabit);
                    shakeHabit = Math.Min(6, shakeHabit + 1);
                    break;
                }
            }
            // a housemate putting up a display right at us while we're on its patch: back off
            if (Peace && Time - backOffT > 10 && Br.State == "visit-kin")
                foreach (var r in Rivals.Values)
                    if (r.Display && Housemate(r) && r.Visible(Time) && V2.Dist(r.Pos, Sp.Pos) < 220)
                    {
                        backOffT = Time; M.Log("TERRITORY: " + r.Name + " warned me off, backing away");
                        Think(M.Chance(0.5f) ? "ok ok, going" : "sorry!", 2); Journal.Count("warned_off");
                        Br.Restart(); break;
                    }
        }
    }

    partial class Brain
    {
        float warnCd;

        // a housemate at the edge of the web: warn it off
        Rival Intruder(Web w)
        {
            if (!g.Peace || w == null || w.Hub == null || g.Time < warnCd) return null;
            float rad = g.WebRadius(w);
            foreach (var r in g.Rivals.Values)
                if (g.Housemate(r) && r.Visible(g.Time) && !r.Ko && V2.Dist(r.Pos, w.Hub.P) < rad + 60) return r;
            return null;
        }

        IEnumerator WarnOff(Web w, Rival r)
        {
            warnCd = g.Time + M.R(25, 50);
            State = "warn";
            M.Log("TERRITORY: " + r.Name + " is at the edge of my web, warning it off");
            g.Think(M.Chance(0.5f) ? "my web!" : "back off", 2);
            g.Journal.Count("squabbles"); g.Journal.Milestone("first_squabble", "Warned " + r.Name + " away from the web");
            sp.HasFocus = true; sp.Focus = r.Pos; sp.Display = true;
            for (int k = 0; k < 3; k++)
            {
                if (sp.Interrupted) break;
                sp.Focus = r.Pos;
                g.ShakeWeb(w, 0.7f);                                       // hard plucks: felt all over the web
                yield return Wait(M.R(0.5f, 0.8f));
                if (V2.Dist(r.Pos, w.Hub.P) > g.WebRadius(w) + 140) break;  // it's going
            }
            sp.Display = false; sp.HasFocus = false;
            State = "hub";
        }

        // the web lurches as a window is dragged beside it
        public void WindowShook(float habit)
        {
            if (MyWeb == null || Prio >= 2 || BuildingWeb != null || g.MouseBusy) return;
            if (habit > 4 && M.Chance(0.7f)) { sp.HasFocus = false; M.Log("felt the window move, used to that by now"); return; }
            Cleanup(); stack.Clear(); waiting = false;
            stack.Push(Wrap(Cling(habit), 1, "startled"));
        }
        IEnumerator Cling(float habit)
        {
            State = "cling";
            M.Log("a window moved right by the web, clinging on");
            g.Think(habit < 1 ? "whoa!" : habit < 3 ? "hey!" : "again?", 1.5f);
            var w = MyWeb;
            if (w != null && w.Hub != null && V2.Dist(sp.Pos, w.Hub.P) > 25) yield return GoNode(w.Hub, 150);
            float t = 0, dur = M.R(1.5f, 3.5f) / (1 + habit * 0.4f);
            while (t < dur) { if (sp.Interrupted) yield break; t += g.Dt; yield return null; }
            State = "hub";
        }
    }
}
