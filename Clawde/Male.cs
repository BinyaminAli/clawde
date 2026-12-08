// Breeding, part 2: the male. A small, darker male abseils in from above, homes in on a mature female's web, and
// waits at its edge drumming a courtship rhythm on the threads: front legs reaching out and tickling a strand in quick
// bursts that run through the web to her, with pauses and the odd wave of his legs. A willing female plucks back from
// the hub (an unwilling one goes ominously still), and he inches closer between bursts. If she is receptive she stays still at the hub and he
// creeps in to mate, then hurries off. If she is hungry, already carrying eggs, or just not in the mood, she rushes
// him, and he runs for it. Sometimes she catches him.
using System;
using System.Collections;
using System.Collections.Generic;
using SpiderShared;

namespace DeskSpider
{
    partial class Game
    {
        public Spider Male;
        const int MApproach = 0, MCourt = 1, MEnter = 2, MMate = 3, MFlee = 4;
        int mBurst, mInch; float mSign = 1, mWaveT, mAnswerT; bool mWilling; Node mTickle;
        int ms, mTries; float mt, mPluckT, mDecideT, maleCd = M.R(90, 240), mInviteT = -1; Node mTarget; bool mDecided, mForce, mInvited;
        uint cMale = Canvas.Col(255, 175, 98, 52), cMaleDim = Canvas.Col(150, 175, 98, 52);

        public bool MaleBusy { get { return Male != null && ms >= MCourt && ms <= MMate; } }

        // the menu's "Invite a mate": the request waits (up to 10 minutes) until a male could find her
        public void InviteMate()
        {
            if (Male != null) { Notify("A male is already on his way."); return; }
            mInviteT = 600;
            string why = MateBlocker();
            if (why == null) { mForce = true; return; }
            Notify("A male will come once " + why + ".");
        }
        string MateBlocker()
        {
            if (Rain > 0.1f) return "the rain stops";
            if (Br.Moulting || Br.State == "harden") return "she has finished moulting";
            if (IsJumper) return Sp.Mode == SMode.Walk ? null : "she is back on her feet";
            var w = Br.MyWeb;
            if (w == null || !w.Complete || !Br.Usable(w)) return "she has finished a web";
            if (Br.Moulting || Br.State == "harden") return "she has finished moulting";
            return null;
        }

        bool CanSpawnMale()
        {
            if (IsJumper) return Rain <= 0.1f && Sp.Mode == SMode.Walk && g_NearSeg() != null && !Br.Moulting && (mForce || (Stage >= AdultStage - 1 && SacsLeft <= 0 && Gravid <= 0.01f));
            var w = Br.MyWeb;
            if (w == null || !w.Complete || !Br.Usable(w) || Rain > 0.1f) return false;
            return mForce || (Stage >= AdultStage - 1 && SacsLeft <= 0 && Gravid <= 0.01f);   // subadult females already draw suitors
        }

        void SpawnMale()
        {
            var w = Br.MyWeb; RC pm = World.Mons[0];
            V2 her = IsJumper || w == null ? Sp.Pos : w.Hub.P;
            foreach (var m in World.Mons) if (m.Contains((int)her.X, (int)her.Y)) pm = m;
            float side = M.Chance(0.5f) ? 1 : -1, x = her.X + side * M.R(350, 800);
            if (x < pm.L + 30 || x > pm.R - 30) x = her.X - side * M.R(350, 800);
            x = M.Clamp(x, pm.L + 30, pm.R - 30);
            Male = new Spider(this, BodyScale * 0.7f, new V2(x, pm.T + 20));
            Male.Mode = SMode.Fall; Male.Rope = true; Male.RopeP = new V2(x, pm.T); Male.RopeH = IntPtr.Zero; Male.RopeSide = 10; Male.RopeLen = 15; Male.RopeMode = 1;
            ms = MApproach; mt = 0; mTries = 0; mDecided = false; mTarget = null; mInvited = mForce; mForce = false; mInviteT = -1;
            M.Log(IsJumper ? "MATE: a male jumping spider drops in, he has spotted her" : "MATE: a male abseils down, following the scent of her silk"); Think("a visitor?");
        }

        void MaleGo(Node n, float speed)
        {
            var r = Plan(Male, n, IntPtr.Zero, 0, new V2(0, 0));
            if (r != null) Male.SetRoute(r, speed, false);
            mTries++;
        }

        void MaleLeave()
        {
            ms = MFlee; mt = 0; Male.Wiggle = false; Male.Display = false; Male.HasFocus = false; mTickle = null;
            // run along the nearest surface, away from her
            var w = Br.MyWeb; V2 from = w != null && w.Hub != null ? w.Hub.P : Sp.Pos;
            Seg best = null; float bs = -1, ba = 0;
            foreach (var s in World.Segs)
            {
                if (s.Len < 60) continue;
                float a = M.R(s.A + 10, s.B - 10); V2 p = s.At(a);
                float dm = V2.Dist(p, Male.Pos), dh = V2.Dist(p, from);
                if (dm > 700) continue;
                float score = dh - 0.5f * dm;
                if (score > bs) { bs = score; best = s; ba = a; }
            }
            if (best != null) { var r = Plan(Male, null, best.Hwnd, best.Side, best.At(ba)); if (r != null) Male.SetRoute(r, 150, false); }
        }

        public void MaleEaten()
        {
            if (Male == null) return;
            DropHusk(Male.Pos, "moth", true);
            Energy = Math.Min(100, Energy + 25);
            M.Log("MATE: she caught the male and is feeding on him"); Think("snack.");
            Male = null;
        }

        void UpdateMale(float dt)
        {
            if (Male == null)
            {
                maleCd -= dt;
                if (mInviteT > 0)
                {
                    mInviteT -= dt;
                    if (MateBlocker() == null) { mForce = true; mInviteT = -1; }
                    else if (mInviteT <= 0) M.Log("MATE: the invitation lapsed");
                }
                if (maleCd <= 0 || mForce)
                {
                    maleCd = M.R(240, 540);
                    if (CanSpawnMale()) SpawnMale();
                    else { if (mForce) M.Log("MATE: a male needs a finished web (and dry weather) to find her"); mForce = false; }
                }
                return;
            }
            Male.Update(dt); mt += dt;
            if (IsJumper) { UpdateJumperMale(dt); return; }
            var w = Br.MyWeb;
            if (ms < MFlee && (w == null || !Br.Usable(w))) { M.Log("MATE: her web is gone, the male wanders off"); MaleLeave(); }
            switch (ms)
            {
                case MApproach:
                    if (Male.Mode != SMode.Walk) break;
                    if (mTarget == null)
                    {
                        Node best = null; float bd = float.MaxValue;
                        foreach (var v in w.Verts) if (v.Active && V2.Dist(v.P, Male.Pos) < bd) { bd = V2.Dist(v.P, Male.Pos); best = v; }
                        mTarget = best; if (best == null) { MaleLeave(); break; }
                        MaleGo(mTarget, 75);
                    }
                    else if (Male.RouteDone)
                    {
                        if (V2.Dist(Male.Pos, mTarget.P) < 20 * Male.S) { ms = MCourt; mt = 0; mDecideT = M.R(12, 20); StartCourting(); Track("courtship", () => Male != null && ms == MCourt && !mDecided ? mt / mDecideT : -1); M.Log("MATE: the male reaches the edge of her web and starts plucking a courtship rhythm"); }
                        else if (mTries > 4 || mt > 120) { M.Log("MATE: the male can't find a way onto her web"); MaleLeave(); }
                        else MaleGo(mTarget, 75);
                    }
                    break;
                case MCourt:
                    Court(w, dt);
                    if (!mDecided && mt > mDecideT)
                    {
                        if (!Br.AtHub) { if (mt > (mInvited ? 150 : 70)) { M.Log("MATE: no answer from the female, the male gives up"); MaleLeave(); } break; }
                        mDecided = true;
                        // an invited male is welcome unless she is starving; a chance visitor has to be lucky
                        bool receptive = mWilling && (mInvited ? Energy > 20 : Energy > 40 && SacsLeft <= 0);
                        Male.HasFocus = false; Male.Display = false;
                        if (!receptive)
                        {
                            Think("go away!"); M.Log("MATE: she isn't receptive and rushes at him" + (Energy <= 40 ? " (hungry)" : ""));
                            MaleLeave(); Br.ChaseMale();
                        }
                        else
                        {
                            M.Log("MATE: she answers, keeping still; the male creeps in toward the hub");
                            Node n = w.Hub;
                            if (w.Radials.Count > 0)
                            {
                                var ch = w.Radials[M.Rng.Next(w.Radials.Count)];
                                if (ch.Count > 1 && ch[1].Active) n = ch[1].A; else if (ch.Count > 0 && ch[0].Active) n = ch[0].B;
                            }
                            ms = MEnter; mt = 0; mTries = 0; Male.Wiggle = false; mTarget = n; MaleGo(n, 40);
                        }
                    }
                    break;
                case MEnter:
                    mPluckT -= dt;                                     // he keeps signalling as he creeps in, so she knows it's him
                    if (mPluckT <= 0) { mPluckT = M.R(0.9f, 1.5f); PluckAt(w, Male.Pos + Male.F * (8 * Male.S), Male.F.Right() * mSign, 1.2f * Male.S, 35); mSign = -mSign; }
                    if (Male.RouteDone)
                    {
                        if (V2.Dist(Male.Pos, mTarget.P) < 22 * Male.S || V2.Dist(Male.Pos, Sp.Pos) < 30 * Sp.S) { ms = MMate; mt = 0; M.Log("MATE: mating"); Track("mating", () => Male != null && ms == MMate ? mt / 22f : -1); }
                        else if (mTries > 3 || mt > 60) MaleLeave();
                        else MaleGo(mTarget, 40);
                    }
                    break;
                case MMate:
                    Male.Wiggle = ((int)(mt * 3)) % 2 == 0;
                    if (mt > 22)
                    {
                        SacsLeft = 2; Gravid = 0; SaveSelf();
                        Journal.Count("matings"); Journal.Milestone("first_mate", "Found a mate");
                        M.Log("MATE: mating done, she will carry eggs; the male hurries away");
                        MaleLeave();
                        if (M.Chance(0.15f)) Br.ChaseMale();
                    }
                    break;
                case MFlee:
                    {
                        float far = w != null && w.Hub != null ? V2.Dist(Male.Pos, w.Hub.P) : 999;
                        if (mt > 45 || (far > 380 && Male.RouteDone && Male.Mode == SMode.Walk)) { M.Log("MATE: the male is gone"); Male = null; }
                        else if (Male.RouteDone && Male.Mode == SMode.Walk) { float keep = mt; MaleLeave(); mt = keep; }   // keep running until well clear of her
                    }
                    break;
            }
        }

        void StartCourting()
        {
            // whether she'll have him is settled now, so her answer (or her silence) during the courtship is honest
            mWilling = mInvited ? Energy > 20 : !M.Chance(0.25f + 0.25f * Araneophagy);
            mBurst = 0; mPluckT = 0.6f; mInch = 0; mTickle = null; mAnswerT = M.R(3, 5); mWaveT = 0;
        }

        // the drumming: pick a strand just ahead of him, reach out to it and pluck it in quick bursts
        void Court(Web w, float dt)
        {
            if (mTickle == null || !mTickle.Active || V2.Dist(mTickle.P, Male.Pos) > 45 * Male.S)
            {
                V2 hub = w.Hub != null ? w.Hub.P : Male.Pos; Node best = null; float bs = float.MaxValue;
                foreach (var n in w.Nodes)
                {
                    if (!n.Active) continue;
                    float d = V2.Dist(n.P, Male.Pos); if (d < 10 * Male.S || d > 40 * Male.S) continue;
                    float sc = d + 0.6f * V2.Dist(n.P, hub);                       // close to him, and toward her
                    if (sc < bs) { bs = sc; best = n; }
                }
                mTickle = best;
            }
            V2 at = mTickle != null ? mTickle.P : Male.Pos + Male.F * (12 * Male.S);
            V2 along = (at - Male.Pos).Len > 1 ? (at - Male.Pos).Norm() : Male.F;
            Male.HasFocus = mWaveT <= 0 && Male.RouteDone; Male.Focus = at;                           // front legs out on the thread
            mWaveT -= dt; Male.Display = mWaveT > 0;                                 // or held up and waving
            mPluckT -= dt;
            if (mPluckT <= 0)
            {
                if (mBurst > 0)
                {
                    mBurst--; mPluckT = M.R(0.09f, 0.15f);
                    PluckAt(w, at, along.Right() * mSign, 1.7f * Male.S, 50); mSign = -mSign;
                    if (mBurst == 0) { mPluckT = M.R(0.7f, 1.5f); if (M.Chance(0.35f)) mWaveT = M.R(0.5f, 0.9f); }
                }
                else
                {
                    mBurst = M.Rng.Next(3, 8); mPluckT = 0;
                    // every few bursts he risks a step closer
                    if (M.Chance(0.3f) && mInch < 2 && mTickle != null && Male.RouteDone) { mInch++; mBurst = 0; mPluckT = 1.2f; MaleGo(mTickle, 22); mTickle = null; }
                }
            }
            Male.Wiggle = mBurst > 0;                                                 // the body judders with the drumming
            // her side of it: a willing female answers from the hub with a few plucks of her own
            if (Br.AtHub)
            {
                mAnswerT -= dt;
                if (mAnswerT <= 0)
                {
                    mAnswerT = M.R(2.2f, 4f);
                    if (mWilling)
                    {
                        FlexWeb(w, Sp.U, 0.9f); foreach (var L in Sp.Legs) if (L.Pair == 0) L.Twitch = 0.35f;
                        if (mt < 6) { Think(M.Chance(0.5f) ? "...hello?" : "oh?", 2); M.Log("MATE: she plucks back from the hub"); }
                    }
                    else if (mt < 6) M.Log("MATE: she stays very still");
                }
            }
        }

        void DrawMale(uint sh, uint hh)
        {
            if (Male == null) return;
            if (IsJumper) Male.Draw(Cv, Canvas.Col(255, 38, 36, 44), Canvas.Col(150, 38, 36, 44), hh, cSilk, sh);   // jumper males: near-black
            else Male.Draw(Cv, cMale, cMaleDim, hh, cSilk, sh);
        }

        Seg g_NearSeg() { return NearestSeg(Sp.Pos, 20); }

        // ---- jumping spiders court by sight, not by touch: the male stops a few body lengths away, in full view,
        // and dances - side-steps back and forth with his front legs raised and waving. She watches; if she likes it
        // she stays put and lets him come close. If not, she pounces.
        public bool MaleDancing { get { return IsJumper && Male != null && ms == MCourt; } }
        public bool JumperSuitor { get { return IsJumper && Male != null && ms < MFlee && Male.Mode == SMode.Walk && V2.Dist(Male.Pos, Sp.Pos) < 340; } }
        Seg mSeg; float mStepT, mStepDir = 1;
        void JumperMaleGoNear(float gap)
        {
            mSeg = NearestSeg(Sp.Pos, 20); if (mSeg == null) { MaleLeave(); return; }
            float here = mSeg.Along(Sp.Pos), side = Male.Pos.X < Sp.Pos.X ? -1 : 1;
            float a = M.Clamp(here + side * gap, mSeg.A + 6, mSeg.B - 6);
            if (Math.Abs(a - here) < gap * 0.5f) a = M.Clamp(here - side * gap, mSeg.A + 6, mSeg.B - 6);
            var r = Plan(Male, null, mSeg.Hwnd, mSeg.Side, mSeg.At(a));
            if (r != null) Male.SetRoute(r, gap > 30 ? 85 : 35, false);
            mTries++;
        }

        void UpdateJumperMale(float dt)
        {
            switch (ms)
            {
                case MApproach:
                    if (Male.Mode != SMode.Walk) break;
                    if (mSeg == null || mTries == 0) { JumperMaleGoNear(70 * Sp.S); break; }
                    if (Male.RouteDone)
                    {
                        if (V2.Dist(Male.Pos, Sp.Pos) < 110 * Sp.S) { ms = MCourt; mt = 0; mDecideT = M.R(10, 18); mStepT = 0; Track("courtship dance", () => Male != null && ms == MCourt && !mDecided ? mt / mDecideT : -1); M.Log("MATE: the male stops in front of her and starts to dance"); }
                        else if (mTries > 5 || mt > 120) { M.Log("MATE: the male can't reach her"); MaleLeave(); }
                        else JumperMaleGoNear(70 * Sp.S);
                    }
                    break;
                case MCourt:
                    Male.HasFocus = true; Male.Focus = Sp.Pos;
                    Male.Wiggle = true;                                        // front legs up and waving
                    mStepT -= dt;
                    if (mStepT <= 0 && Male.RouteDone && mSeg != null)
                    {
                        // the zig-zag: quick little side-steps, pausing between them
                        mStepT = M.R(0.5f, 0.9f); mStepDir = -mStepDir;
                        float here = mSeg.Along(Male.Pos), to = M.Clamp(here + mStepDir * M.R(6, 12) * Sp.S, mSeg.A + 4, mSeg.B - 4);
                        var r = Plan(Male, null, mSeg.Hwnd, mSeg.Side, mSeg.At(to)); if (r != null) Male.SetRoute(r, 60, false);
                    }
                    if (!mDecided && mt > mDecideT)
                    {
                        if (Br.State != "watch-male") { if (mt > (mInvited ? 90 : 40)) { M.Log("MATE: she isn't watching; the male gives up"); MaleLeave(); } break; }
                        mDecided = true;
                        bool receptive = mInvited ? Energy > 20 : (Energy > 40 && SacsLeft <= 0 && !M.Chance(0.25f));
                        if (!receptive) { Think("no!"); M.Log("MATE: she isn't impressed and pounces at him"); MaleLeave(); Br.ChaseMale(); }
                        else
                        {
                            M.Log("MATE: she crouches low and stays still; the male creeps up to her");
                            ms = MEnter; mt = 0; mTries = 0; Male.Wiggle = false;
                            var r = Plan(Male, null, mSeg.Hwnd, mSeg.Side, mSeg.At(M.Clamp(mSeg.Along(Sp.Pos) + (Male.Pos.X < Sp.Pos.X ? -8 : 8) * Sp.S, mSeg.A + 4, mSeg.B - 4)));
                            if (r != null) Male.SetRoute(r, 30, false);
                        }
                    }
                    break;
                case MEnter:
                    Male.HasFocus = true; Male.Focus = Sp.Pos;
                    if (V2.Dist(Male.Pos, Sp.Pos) < 24 * Sp.S) { ms = MMate; mt = 0; M.Log("MATE: mating"); Track("mating", () => Male != null && ms == MMate ? mt / 18f : -1); }
                    else if (Male.RouteDone) { if (mTries > 3 || mt > 40) MaleLeave(); else JumperMaleGoNear(6 * Sp.S); }
                    break;
                case MMate:
                    Male.Wiggle = ((int)(mt * 3)) % 2 == 0;
                    if (mt > 18)
                    {
                        SacsLeft = 2; Gravid = 0; SaveSelf();
                        Journal.Count("matings"); Journal.Milestone("first_mate", "Found a mate");
                        M.Log("MATE: mating done, she will carry eggs; the male hurries away");
                        Male.HasFocus = false; MaleLeave();
                        if (M.Chance(0.15f)) Br.ChaseMale();
                    }
                    break;
                case MFlee:
                    Male.HasFocus = false;
                    if (mt > 40 || (V2.Dist(Male.Pos, Sp.Pos) > 380 && Male.RouteDone && Male.Mode == SMode.Walk)) { M.Log("MATE: the male is gone"); Male = null; mSeg = null; }
                    else if (Male.RouteDone && Male.Mode == SMode.Walk) { float keep = mt; MaleLeave(); mt = keep; }
                    break;
            }
        }
    }

    partial class Brain
    {
        static readonly HashSet<string> hubStates = new HashSet<string> { "hub", "pluck", "patrol", "groom", "turn", "twitch", "investigate", "decorate" };
        public bool AtHub { get { return MyWeb != null && hubStates.Contains(State) && MyWeb.Hub != null && V2.Dist(sp.Pos, MyWeb.Hub.P) < 40 * sp.S; } }

        public void ChaseMale()
        {
            if (Prio >= 4) return;
            Cleanup(); stack.Clear(); waiting = false;
            stack.Push(Wrap(g.IsJumper ? PounceMale() : Chase(), 3, "chase"));
        }

        // a jumper watches the dancing male, body turned square to him
        IEnumerator WatchMale()
        {
            State = "watch-male";
            Halt();
            while (g.JumperSuitor)
            {
                if (sp.Interrupted) { sp.HasFocus = false; yield break; }
                sp.HasFocus = true; sp.Focus = g.Male.Pos;
                yield return null;
            }
            sp.HasFocus = false;
        }

        IEnumerator PounceMale()
        {
            State = "chase";
            if (g.Male == null || sp.Mode != SMode.Walk) yield break;
            sp.HasFocus = true; sp.Focus = g.Male.Pos;
            yield return Wait(0.25f);
            if (g.Male == null || sp.Mode != SMode.Walk) yield break;
            float T = 0.3f; V2 dv = g.Male.Pos - sp.Pos;
            var v = new V2(dv.X / T, dv.Y / T - 0.5f * 1500 * T); if (v.Len > 1300) v = v.Norm() * 1300;
            sp.Route = null; sp.RouteDone = true; sp.Release(v);
            float t = 0;
            while (sp.Mode != SMode.Walk && t < 3)
            {
                if (g.Male != null && V2.Dist(sp.Pos, g.Male.Pos) < 16 * sp.S) { if (M.Chance(0.3f + 0.4f * g.Araneophagy)) { g.MaleEaten(); break; } }
                t += g.Dt; yield return null;
            }
            sp.HasFocus = false;
            if (g.Male != null) M.Log("MATE: he got away");
        }

        IEnumerator Chase()
        {
            State = "chase";
            var w = MyWeb; float t = 0;
            while (t < 7 && g.Male != null && w != null)
            {
                Node best = null; float bd = float.MaxValue;
                foreach (var s in w.Springs)
                {
                    if (!s.Active) continue;
                    float d = V2.Dist(s.A.P, g.Male.Pos); if (d < bd) { bd = d; best = s.A; }
                    d = V2.Dist(s.B.P, g.Male.Pos); if (d < bd) { bd = d; best = s.B; }
                }
                if (best == null || bd > 120) break;                       // he's off her web: she won't follow onto the walls
                var route = g.Plan(sp, best, IntPtr.Zero, 0, new V2(0, 0));
                if (route == null) break;
                sp.SetRoute(route, 150, false);
                float leg = 0;
                while (!sp.RouteDone && leg < 0.6f) { if (sp.Interrupted) yield break; leg += g.Dt; t += g.Dt; yield return null; }
                if (g.Male != null && V2.Dist(sp.Pos, g.Male.Pos) < 16 * sp.S)
                {
                    sp.LungeT = 0.25f;
                    if (M.Chance(0.3f + 0.4f * g.Araneophagy)) { g.MaleEaten(); yield return Wait(1.5f); yield break; }
                }
                t += g.Dt; yield return null;
            }
            M.Log("MATE: he got away");
        }
    }
}
