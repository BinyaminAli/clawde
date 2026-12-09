// The spider and the person at the desk. It can't know what a mouse pointer is, but it can learn from experience:
// a pointer that lingers nearby and never lunges becomes part of the furniture (and the flies seem to come with it),
// while one that swipes at it or picks it up is remembered as a threat. It also feels the desk: typing is a
// vibration that makes it freeze until it gets used to it, and a long quiet spell makes it bolder.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using SpiderShared;

namespace DeskSpider
{
    partial class Game
    {
        public float Trust = 0.15f;                 // 0 wary .. 1 tame; saved with the spider
        public float UserIdle;                      // seconds since the last keyboard or mouse input
        public bool Typing;                         // input arriving while the pointer stays put
        public float TypingStartT = -99, ReturnedT = -99, AwayFor;
        float typingT, quietT = 999, trustSaveT, trustSaved = -1, statusT;
        V2 idleCursor;

#if MAC
        [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
        static extern double CGEventSourceSecondsSinceLastEventType(int stateId, uint eventType);
        static double SystemIdle() { try { return CGEventSourceSecondsSinceLastEventType(0, 0xFFFFFFFF); } catch { return 0; } }
#else
        [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize, dwTime; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);
        static double SystemIdle()
        {
            var li = new LASTINPUTINFO(); li.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            if (!GetLastInputInfo(ref li)) return 0;
            return Math.Max(0, (uint)Environment.TickCount - li.dwTime) / 1000.0;
        }
#endif

        void UpdateBond(float dt)
        {
            float idle = (float)SystemIdle();
            bool moved = V2.Dist(cursor, idleCursor) > 1; idleCursor = cursor;
            if (idle < 0.4f && !moved && !MouseBusy) typingT = 1.5f; else typingT -= dt;   // keys, not the mouse
            bool was = Typing; Typing = typingT > 0;
            if (Typing && !was) { if (quietT > 20) TypingStartT = Time; quietT = 0; }
            if (!Typing) quietT += dt;
            if (UserIdle > 150 && idle < 1)
            {
                AwayFor = UserIdle; ReturnedT = Time;
                M.Log("you're back after " + (int)(AwayFor / 60) + " min");
            }
            UserIdle = idle;

            // a pointer that hangs around nearby, slow and harmless, slowly stops being frightening
            if (!MouseBusy && V2.Dist(cursor, Sp.Pos) < 170 && cursorVel.Len < 160 && Br.Prio < 2) Trust = Math.Min(1, Trust + dt * 0.0008f);
            trustSaveT -= dt;
            if (trustSaveT <= 0 && selfLoaded) { trustSaveT = 60; if (Math.Abs(Trust - trustSaved) > 0.01f) { trustSaved = Trust; SaveSelf(); } }
#if !MAC
            statusT -= dt;
            if (statusT <= 0 && tray != null) { statusT = 2; string s = Status(); if (tray.Text != s) tray.Text = s; }
#endif
        }

        public void Betrayed(float amt, string why)
        {
            float old = Trust; Trust = Math.Max(0, Trust - amt);
            if (old - Trust > 0.01f) Journal.Count("scares");
            if (old - Trust > 0.01f) M.Log("trust " + (int)(old * 100) + "% -> " + (int)(Trust * 100) + "% (" + why + ")");
        }

        // flies the user releases: food turns up when the hand is around
        public void HandFed(int n) { Trust = Math.Min(1, Trust + 0.015f * Math.Min(n, 10)); }

        public string Status()
        {
            string st = Br.State, doing;
            if (st == "moult" || st == "premoult" || st == "harden") doing = "moulting";
            else if (st == "stalk" || st == "creep" || st == "pounce" || st == "hunt") doing = "hunting";
            else if (st == "feed") doing = "eating";
            else if (st.StartsWith("build") || st == "survey") doing = "building";
            else if (st == "greet") doing = "checking you out";
            else if (st == "repair") doing = "mending the web";
            else if (Male != null) doing = "courting";
            else if (st == "day-retreat") doing = "resting";
            else if (st == "dangle" || st == "climb") doing = "hanging around";
            else if (st == "inspect" || st == "patrol" || st == "pluck") doing = "checking the web";
            else if (st == "visit-sac" || st == "tend-sac" || st == "guard" || st == "egg-site" || st == "spin-sac") doing = "tending eggs";
            else if (st == "groom") doing = "grooming";
            else if (st == "decorate") doing = "decorating";
            else if (st == "drink") doing = "drinking dew";
            else if (st == "wander") doing = "exploring";
            else doing = "waiting";
            string hunger = Energy < 30 ? "hungry" : Energy > 85 ? "full" : "fed";
            string s = Name + ": " + doing + ", " + hunger + ", stage " + Stage + "/5, trusts you " + (int)(Trust * 100) + "%";
            if (Gravid > 0.05f || SacsLeft > 0) s = Name + ": " + doing + ", " + (SacsLeft > 0 ? "carrying eggs" : hunger) + ", trusts you " + (int)(Trust * 100) + "%";
            return s.Length > 63 ? s.Substring(0, 63) : s;
        }
    }

    partial class Brain
    {
        float greetCd = 60, typeHabit, stillT, freezeCd, boldCd, stuckT; V2 stuckP;
        static readonly HashSet<string> easyStates = new HashSet<string> { "hub", "wander", "day-retreat", "groom", "patrol", "pluck", "rest", "bask" };

        // called from Mind (4x a second): the person at the desk
        bool BondMind()
        {
            typeHabit = Math.Max(0, typeHabit - 0.25f / 600f);
            g.KinNotice();
            if (g.CursorVel.Len < 8) stillT += 0.25f; else stillT = 0;
            // watchdog: whatever the reason, a spider that hasn't shifted in a couple of minutes goes and does something
            if (V2.Dist(sp.Pos, stuckP) > 25 || Moulting || State == "harden" || State == "spin-sac" || State == "feed" || g.Male != null) { stuckP = sp.Pos; stuckT = g.Time; }
            else if (g.Time - stuckT > 150 && BuildingWeb == null && Prio < 4)
            {
                M.Log("WATCHDOG: hadn't moved in " + (int)(g.Time - stuckT) + "s (state " + State + ", mood " + Mood + "), going for a walk");
                stuckP = sp.Pos; stuckT = g.Time;
                Cleanup(); stack.Clear(); waiting = false;
                g.Explore(60); g.Think("bored. let's go");
                stack.Push(Wander());
                return true;
            }
            if (Prio > 0 || BuildingWeb != null || !easyStates.Contains(State)) return false;

            // typing starts after a quiet spell: a buzz through the desk; it freezes, less so each time
            if (g.Time - g.TypingStartT < 0.3f && g.Time > freezeCd)
            {
                freezeCd = g.Time + 20;
                if (typeHabit < 1.5f)
                {
                    sp.PauseT = M.R(0.8f, 2.2f) * (1 - typeHabit / 2f); sp.HasFocus = false;
                    typeHabit += 0.35f;
                    M.Log("felt the desk vibrate (typing), froze");
                }
                return false;
            }
            // you came back
            if (g.Time - g.ReturnedT < 0.3f)
            {
                g.ReturnedT = -99;
                Cleanup(); stack.Clear(); waiting = false;
                if (g.Trust > 0.7f - 0.3f * g.Bold) { stack.Push(Wrap(Greet(true), 1, "greet")); }
                else { M.Log("you're back: it goes still and watches"); stack.Push(Wrap(Still(M.R(2f, 5f)), 1, "wary")); }
                return true;
            }
            // a quiet room makes it bold: it ranges further while nobody is at the desk
            if (g.UserIdle > 180 && !g.Exploring && g.Time > boldCd)
            {
                boldCd = g.Time + 300; g.Explore(240);
                M.Log("the desk has gone quiet; it ventures further");
            }
            // a pointer held still near an edge looks a lot like a fly resting there: it stalks it and pounces, finds
            // nothing to bite, skitters back, and tries again - for as long as you keep the pointer still
            if (stillT > pounceStill && g.Time > pounceCd && !g.MouseBusy && g.Fear < 0.5f && V2.Dist(g.CursorPos, boredAt) > 20)   // (not a pointer it has already given up on)
            {
                pounceStill = M.R(3, 6); pounceCd = g.Time + 10;
                float d = V2.Dist(g.CursorPos, sp.Pos);
                bool overWeb = WebNodeNear(g.CursorPos, 45) != null;
                if (d > 50 && d < 380 && (overWeb || g.NearestSeg(g.CursorPos, 90) != null) && M.Chance(0.35f + 0.4f * g.Bold + 0.3f * g.Hunger + 0.2f * g.Curiosity))
                {
                    Cleanup(); stack.Clear(); waiting = false;
                    stack.Push(Wrap(overWeb ? PouncePointerWeb() : PouncePointer(), 1, "play"));
                    return true;
                }
            }
            // a trusted pointer resting nearby: worth a closer look
            if (g.Trust > 0.65f - 0.3f * g.Bold && stillT > 2 && g.Time > greetCd && !g.MouseBusy)
            {
                float d = V2.Dist(g.CursorPos, sp.Pos);
                if (d > 40 && d < 300 && M.Chance(0.25f + 0.5f * (g.Trust - 0.5f)))
                {
                    Cleanup(); stack.Clear(); waiting = false;
                    stack.Push(Wrap(Greet(false), 1, "greet"));
                    return true;
                }
                greetCd = g.Time + 8;
            }
            return false;
        }

        float pounceCd = 20, pounceStill = 4; V2 boredAt = new V2(-9999, -9999);
        IEnumerator PouncePointer()
        {
            V2 c0 = g.CursorPos;
            var seg = g.NearestSeg(c0, 90); if (seg == null) yield break;
            Func<bool> moved = () => V2.Dist(g.CursorPos, c0) > 8 || g.CursorVel.Len > 40 || g.MouseBusy;
            float at = M.Clamp(seg.Along(c0), seg.A + 4, seg.B - 4);
            State = "stalk"; M.Log("the pointer has been still a while: stalking it like a resting fly");
            g.Think(M.Chance(0.5f) ? "...a fly?" : "what's that", 2);
            sp.HasFocus = true; sp.Focus = c0;
            yield return Wait(M.R(0.4f, 1f));
            int tries = 0;
            int maxTries = M.Rng.Next(5, 12);
            while (!moved() && tries < maxTries)
            {
                if (sp.Interrupted) yield break;
                // walk to a spot short of it on the same edge, coming from whichever side it's on now
                float side = seg.Along(sp.Pos) < at ? -1 : 1;
                float stand = M.Clamp(at + side * M.R(60, 90), seg.A + 6, seg.B - 6);
                if (V2.Dist(sp.Pos, seg.At(stand)) > 14)
                {
                    yield return GoSurf(seg, stand, tries == 0 ? 80 : 55);
                    if (!goOk || sp.Interrupted) { sp.HasFocus = false; yield break; }
                }
                if (moved()) break;
                // the creep
                State = "creep";
                for (int step = 0; step < 30 && !moved(); step++)
                {
                    float d = Math.Abs(seg.Along(sp.Pos) - at), dir = Math.Sign(at - seg.Along(sp.Pos));
                    sp.HasFocus = true; sp.Focus = g.CursorPos;
                    if (d <= 32) break;
                    yield return GoSurf(seg, M.Clamp(seg.Along(sp.Pos) + dir * Math.Min(d - 28, M.R(6, 14)), seg.A + 4, seg.B - 4), M.R(10, 17));
                    if (!goOk || sp.Interrupted) { sp.HasFocus = false; yield break; }
                    yield return Wait(M.R(0.3f, 1.2f));
                }
                if (moved()) break;
                // the pounce
                State = "pounce"; tries++;
                sp.LungeT = 0.28f;
                yield return GoSurf(seg, at, 280);
                if (sp.Interrupted) yield break;
                g.Think(M.Chance(0.5f) ? "missed!?" : "huh?", 1.5f);
                if (tries == 1) { M.Log("pounced on the pointer - nothing to bite"); g.Journal.Milestone("first_pointer_pounce", "Pounced on your mouse pointer"); }
                g.Journal.Count("pointer_pounces");
                yield return Wait(M.R(0.3f, 0.7f));
                if (moved()) break;
                // and skitters back, turns, and watches it
                State = "skitter";
                float back = M.Clamp(at + side * M.R(70, 130), seg.A + 6, seg.B - 6);      // back the way it came
                yield return GoSurf(seg, back, 160);
                if (sp.Interrupted) yield break;
                State = "watch";
                float w = 0, wd = M.R(1.5f, 4f);
                while (w < wd && !moved()) { sp.HasFocus = true; sp.Focus = g.CursorPos; Fidget(); w += g.Dt; yield return null; }
                sp.Wiggle = false;
            }
            sp.HasFocus = false; sp.HasLook = false;
            if (moved()) { M.Log("the pointer moved - " + (tries > 0 ? "it was alive after all" : "it backs off")); sp.LungeT = 0; }
            else { M.Log("loses interest in the pointer after " + tries + " pounces"); boredAt = c0; }   // it won't fall for that one again until it moves
            pounceCd = g.Time + M.R(20, 45);
            stillT = 0;
        }

        Node WebNodeNear(V2 p, float r)
        {
            var w = MyWeb; if (w == null || !Usable(w)) return null;
            Node best = null; float bd = r;
            foreach (var n in w.Nodes) if (n.Active) { float d = V2.Dist(n.P, p); if (d < bd) { bd = d; best = n; } }
            return best;
        }
        // the same game on its own web: it feels its way across the silk toward the still pointer, freezes, rushes it,
        // finds nothing, and backs off toward the hub to watch
        IEnumerator PouncePointerWeb()
        {
            V2 c0 = g.CursorPos;
            Func<bool> moved = () => V2.Dist(g.CursorPos, c0) > 8 || g.CursorVel.Len > 40 || g.MouseBusy;
            var w = MyWeb; var target = WebNodeNear(c0, 45); if (target == null) yield break;
            State = "stalk"; M.Log("the pointer has been still over the web a while: stalking it");
            g.Think(M.Chance(0.5f) ? "...something in my web?" : "what's that", 2);
            sp.HasFocus = true; sp.Focus = c0;
            yield return Wait(M.R(0.4f, 1f));
            int tries = 0, maxTries = M.Rng.Next(4, 10);
            while (!moved() && tries < maxTries && Usable(w))
            {
                if (sp.Interrupted) yield break;
                // creep: node by node toward it, stopping a little short
                State = "creep";
                for (int step = 0; step < 12 && !moved(); step++)
                {
                    if (V2.Dist(sp.Pos, c0) < 40) break;
                    Node next = null; float bd = V2.Dist(sp.Pos, c0) - 4;
                    foreach (var n in w.Nodes) if (n.Active && V2.Dist(n.P, sp.Pos) < 45 && V2.Dist(n.P, sp.Pos) > 6) { float dd = V2.Dist(n.P, c0); if (dd < bd && dd > 30) { bd = dd; next = n; } }
                    if (next == null) break;
                    yield return GoNode(next, M.R(14, 22));
                    if (!goOk || sp.Interrupted) { sp.HasFocus = false; yield break; }
                    sp.HasFocus = true; sp.Focus = c0;
                    yield return Wait(M.R(0.3f, 1.1f));
                }
                if (moved()) break;
                State = "pounce"; tries++;
                g.FlexWeb(w, sp.U, 0.4f);
                yield return GoNode(target, 260); sp.LungeT = 0.28f;
                if (sp.Interrupted) yield break;
                g.Think(M.Chance(0.5f) ? "missed!?" : "huh?", 1.5f);
                if (tries == 1) { M.Log("pounced on the pointer in the web - nothing there"); g.Journal.Milestone("first_pointer_pounce", "Pounced on your mouse pointer"); }
                g.Journal.Count("pointer_pounces");
                yield return Wait(M.R(0.3f, 0.7f));
                if (moved()) break;
                State = "skitter";
                Node back = null; float bb = 0;
                foreach (var n in w.Nodes) if (n.Active) { float dd = V2.Dist(n.P, c0); float dh = V2.Dist(n.P, sp.Pos); if (dh < 140 && dd > bb && dd < 160) { bb = dd; back = n; } }
                if (back != null) { yield return GoNode(back, 150); if (sp.Interrupted) yield break; }
                State = "watch";
                float tw = 0, wd = M.R(1.5f, 4f);
                while (tw < wd && !moved()) { sp.HasFocus = true; sp.Focus = g.CursorPos; Fidget(); tw += g.Dt; yield return null; }
            }
            sp.HasFocus = false;
            if (moved()) M.Log("the pointer moved - " + (tries > 0 ? "it was alive after all" : "it backs off"));
            else { M.Log("loses interest in the pointer after " + tries + " pounces"); boredAt = c0; }
            pounceCd = g.Time + M.R(20, 45);
            stillT = 0;
            if (w != null && w.Hub != null && Usable(w)) yield return GoNode(w.Hub, 60);    // and back to the hub
        }

        IEnumerator Greet(bool welcome)
        {
            State = "greet";
            greetCd = g.Time + M.R(60, 150);
            g.Journal.Count("greets"); g.Journal.Milestone("first_greet", "Came over to say hello to you");
            V2 c = g.CursorPos;
            M.Log((welcome ? "you're back; " : "") + "it trusts you (" + (int)(g.Trust * 100) + "%) and comes over to inspect the pointer");
            sp.HasFocus = true; sp.Focus = c;
            yield return Wait(M.R(0.4f, 1f));
            var w = MyWeb; Node best = null; float bd = float.MaxValue;
            if (w != null && Usable(w)) foreach (var n in w.Nodes) if (n.Active) { float d = V2.Dist(n.P, c); if (d < bd) { bd = d; best = n; } }
            if (best != null && bd < 110) { if (V2.Dist(best.P, sp.Pos) > 15) yield return GoNode(best, 45); }
            else
            {
                var s = g.NearestSeg(c, 170);
                if (s == null) { sp.HasFocus = false; yield break; }
                yield return GoSurf(s, M.Clamp(s.Along(c), s.A + 8, s.B - 8), 55);
            }
            if (sp.Interrupted) yield break;
            // forelegs up toward it, now and then a careful tap
            float t = 0, dur = M.R(3f, 7f);
            while (t < dur)
            {
                if (sp.Interrupted) yield break;
                if (g.CursorVel.Len > 450) { M.Log("the pointer jerked; it backs off a little"); break; }
                sp.HasFocus = true; sp.Focus = g.CursorPos;
                if (V2.Dist(g.CursorPos, sp.Pos) < 45 * sp.S && M.Chance(g.Dt * 1.2f)) sp.LungeT = 0.12f;
                t += g.Dt; yield return null;
            }
            sp.HasFocus = false;
            g.Trust = Math.Min(1, g.Trust + 0.01f);
        }
    }
}
