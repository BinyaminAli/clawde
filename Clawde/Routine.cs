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
        int[] recentOut = { -1, -1 };
        IEnumerator Outing()
        {
            var w = MyWeb;
            EggSac sac = null; float sd = 900;
            foreach (var s in g.Sacs) if (!s.Hatched && s.Build >= 1 && V2.Dist(s.P, sp.Pos) < sd) { sd = V2.Dist(s.P, sp.Pos); sac = s; }
            float r = M.R(0, 1);
            // weather moods: cold keeps it tucked in at home, a gale has it clinging to the hub
            if (g.Chill > 0.5f && M.Chance(0.4f + 0.6f * g.Chill)) { yield return Huddle(); yield break; }
            if (g.Windy && M.Chance(0.7f)) { yield return Brace(); yield break; }
            var skin = OldSkin(); if (skin != null && M.Chance(0.5f)) { yield return ClearSkin(skin); yield break; }
            var ant = g.Hunger > 0.15f ? AntTarget(380) : null;
            if (ant != null) { yield return HuntAnt(ant); yield break; }
            // everything else is weighed against what it wants right now
            var kw = g.Energy > 40 ? KinWeb(1100) : null;
            bool usable = w != null && Usable(w);
            float[] sc = {
                (g.Light > 0.7f ? 0.35f : 0.1f) + 1.1f * g.Fatigue + 0.6f * g.Fear,                                  // 0 rest in a retreat
                sac != null ? 0.55f + 0.3f * g.Fear : 0,                                                             // 1 check the eggs
                kw != null ? (0.15f + 0.5f * g.Social) * (1 - g.Hunger) : 0,                                         // 2 visit family
                g.IsHouse && g.Light < 0.4f ? 0.5f + 0.7f * g.Curiosity + 0.4f * g.Hunger : 0,                     // 3 night prowl
                !g.Windy && !g.IsHouse ? 0.55f * (1 - g.Fatigue) * (1 - g.Fear) + 0.2f * g.Curiosity : 0,          // 4 dangle
                usable ? 0.35f + 0.35f * g.Tidy : 0,                                                                 // 5 inspect the frame
                0.2f + 0.8f * g.Curiosity + 0.25f * g.Hunger - 0.4f * g.Fatigue - 0.4f * g.Fear,                    // 6 stroll
            };
            // variety: whatever it did the last couple of outings appeals less now
            foreach (int k in recentOut) if (k >= 0 && k < sc.Length) sc[k] *= 0.3f;
            int pick = Pick(sc);
            recentOut[1] = recentOut[0]; recentOut[0] = pick;
            switch (pick)
            {
                case 0: if (g.Light > 0.5f && !g.IsHouse) yield return DayRest(); else yield return Rest(); break;   // (a house spider's retreat is its funnel)
                case 1: yield return VisitSac(sac); break;
                case 2: yield return VisitKin(kw); break;
                case 3: State = "prowl"; g.Explore(15); yield return Wander(); break;
                case 4: yield return Dangle(); break;
                case 5: yield return Inspect(w); break;
                default: yield return Wander(); break;
            }
        }

        // debug: anim.flag - the same few moves over and over, for watching how they look
        IEnumerator AnimDemo()
        {
            M.Log("ANIM demo");
            g.Stage = Game.AdultStage; g.Scale = 1.8f; sp.SetScale(g.BodyScale);
            while (true)
            {
                yield return null;
                if (sp.Mode != SMode.Walk) continue;
                var seg = g.NearestSeg(sp.Pos, 40); if (seg == null) { yield return Wait(1); continue; }
                float a0 = seg.Along(sp.Pos), a1 = M.Clamp(a0 + (a0 < (seg.A + seg.B) / 2 ? 1 : -1) * 260, seg.A + 10, seg.B - 10);
                State = "walk"; M.Log("ANIM walk"); yield return GoSurf(seg, a1, 75); sp.Interrupted = false;
                State = "look"; sp.HasLook = true; sp.Look = sp.Pos + new V2(0, 120); yield return Wait(2); sp.HasLook = false;
                State = "walk"; yield return GoSurf(seg, a0, 140); sp.Interrupted = false;
                yield return Wait(1.5f);
                if (!seg.Hz || seg.N.Y < 0.5f)                               // dangling needs open air below: go round to an underside
                {
                    Seg us = null; float ud = 700;
                    foreach (var s2 in g.World.Segs) if (s2.Hz && s2.N.Y > 0.5f && s2.Len > 200 && s2.Hwnd != IntPtr.Zero) { float d2 = V2.Dist(s2.At(M.Clamp(s2.Along(sp.Pos), s2.A, s2.B)), sp.Pos); if (d2 < ud) { ud = d2; us = s2; } }
                    if (us == null) continue;
                    M.Log("ANIM to underside"); State = "walk";
                    yield return GoSurf(us, (us.A + us.B) / 2, 90); sp.Interrupted = false;
                    if (!goOk) continue;
                    yield return Wait(1);
                }
                M.Log("ANIM dangle"); yield return Dangle(); sp.Interrupted = false;
                yield return Wait(2);
            }
        }

        // lets itself down on a dragline from the hub, hangs and turns in the air, then reels itself back up
        IEnumerator Dangle()
        {
            if (sp.Mode != SMode.Walk) yield break;
            State = "dangle";
            // a short drop, then lets itself down a bit further, stops, hangs turning on the line, and climbs back
            sp.ForceDescend = true; sp.StartFall(true);
            float t = 0, hang = M.R(5, 12), depth = M.R(60, 180) * sp.S;
            g.Track("hanging around", () => State == "dangle" ? t / hang : -1);
            while (t < hang)
            {
                if (sp.Interrupted || sp.Mode == SMode.Walk) { sp.ForceDescend = false; sp.HoldLine = false; yield break; }
                if (!sp.HoldLine && sp.Rope && sp.RopeMode == 1 && sp.RopeLen > depth) { sp.HoldLine = true; sp.RopeMode = 0; sp.ForceDescend = false; }
                if (sp.HoldLine) t += g.Dt;
                else if ((t -= g.Dt) < -15) break;                         // never got going: don't hang about forever
                yield return null;
            }
            sp.ForceDescend = false; sp.HoldLine = false;
            State = "climb"; sp.ClimbBack = true;
            if (sp.Rope && sp.Mode == SMode.Fall) sp.RopeMode = 2;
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
            yield return Tighten(w);
        }
    
        IEnumerator Huddle()
        {
            yield return Linger("huddle", "keeping warm", M.R(12, 30), null);
        }

        // Waiting is never standing frozen: it grooms its legs and palps, shifts its feet, turns to look about - and
        // anything struggling in its web ends the wait at once. Every pause in its day goes through here.
        float lingerT, lingerDur, groomT, glanceT, fidgetNext;
        IEnumerator Linger(string state, string label, float dur, Func<bool> keep)
        {
            State = state; lingerT = 0; lingerDur = dur; fidgetNext = M.R(1.5f, 4);
            g.Track(label, () => State == state ? lingerT / Math.Max(0.1f, lingerDur) : -1);
            while (lingerT < dur && (keep == null || keep()))
            {
                if (sp.Interrupted) break;
                if (MyWeb != null && g.CaughtFresh(MyWeb) != null) { M.Log("felt prey in the web - the wait's over"); break; }
                Fidget();
                lingerT += g.Dt; yield return null;
            }
            sp.Wiggle = false; sp.HasLook = false; sp.HasFocus = false; groomT = glanceT = 0;
        }
        void Fidget()
        {
            if (groomT > 0) { groomT -= g.Dt; if (groomT <= 0) { sp.Wiggle = false; sp.HasFocus = false; } }
            if (glanceT > 0) { glanceT -= g.Dt; if (glanceT <= 0) sp.HasLook = false; }
            fidgetNext -= g.Dt; if (fidgetNext > 0) return;
            fidgetNext = M.R(2.5f, 7);
            float r = M.R(0, 1);
            if (r < 0.35f) { sp.HasFocus = true; sp.Focus = sp.Pos + sp.F * (6 * sp.S); sp.Wiggle = true; groomT = M.R(1, 2.2f); }          // grooming
            else if (r < 0.7f) { for (int k = 0; k < 2; k++) { var lg = sp.Legs[M.Rng.Next(8)]; if (!lg.Lost) lg.Twitch = M.R(0.3f, 0.7f); } }   // shifting its feet
            else { sp.HasLook = true; sp.Look = sp.Pos + V2.FromAngle(M.R(0, 6.28f)) * 80; glanceT = M.R(0.8f, 1.8f); }                   // a look round
        }

        IEnumerator Brace()
        {
            yield return Linger("brace", "holding on in the wind", M.R(8, 20), () => g.Windy);
        }

        // an old cast skin dangling near home: cut its thread and let it drop
        Exuvia OldSkin()
        {
            foreach (var e in g.Skins) if (!e.Falling && e.T > 300 && V2.Dist(e.Anchor, sp.Pos) < 260) return e;
            return null;
        }

        IEnumerator ClearSkin(Exuvia e)
        {
            State = "clear-skin";
            var w = MyWeb;
            if (w != null && Usable(w))
            {
                Node best = null; float bd = 70;
                foreach (var n in w.Nodes) if (n.Active || n.Pinned) { float d = V2.Dist(n.P, e.Anchor); if (d < bd) { bd = d; best = n; } }
                if (best != null) { yield return GoNode(best, 60); if (sp.Interrupted || !goOk) yield break; }
            }
            else
            {
                var s = g.NearestSeg(e.Anchor, 30);
                if (s == null) yield break;
                yield return GoSurf(s, M.Clamp(s.Along(e.Anchor), s.A + 6, s.B - 6), 60);
                if (sp.Interrupted || !goOk) yield break;
            }
            if (V2.Dist(sp.Pos, e.Anchor) > 90) yield break;
            sp.HasFocus = true; sp.Focus = e.Anchor; sp.Wiggle = true;
            yield return Wait(M.R(1.2f, 2.2f));
            sp.Wiggle = false; sp.HasFocus = false;
            if (sp.Interrupted) yield break;
            e.Cut();
            M.Log("cut away an old moult skin; it drops"); g.Journal.Note("Tidied away an old skin");
        }
}

    partial class Game
    {
        // ---- weather moods. Spiders are cold-blooded: chill slows everything and keeps them home; a strong wind makes
        // spinning impossible and dangling a bad idea; a warm evening brings out the moths and the spider waits keenly.
        public float Chill { get { return Online ? M.Clamp((0.38f - Temp) / 0.38f, 0, 1) : 0; } }
        public bool Windy { get { return Online && windy; } }
        bool windy; float windAvg;
        public bool WarmEvening { get { return Online && Hour > 17 && Temp > 0.5f && Rain < 0.1f; } }
        public float HubStay { get { return 1 + Chill + (Windy ? 0.5f : 0) + (WarmEvening ? 0.6f : 0); } }
        public string WeatherMood { get { return Chill > 0.5f ? "cold" : Windy ? "windy" : Chill > 0.15f ? "chilly" : WarmEvening ? "warm evening" : null; } }
        string lastMood = "", pendMood = ""; float moodT, pendT;
        void UpdateWeatherMood(float dt)
        {
            // gusts come and go: judge the wind on its average, with a gap between "gets windy" and "calms down"
            windAvg += (Math.Abs(Wind) - windAvg) * Math.Min(1, dt / 6);
            if (!windy && windAvg > 55) windy = true; else if (windy && windAvg < 42) windy = false;
            moodT -= dt; if (moodT > 0) return; moodT = 1;
            string m = WeatherMood ?? "";
            if (m != pendMood) { pendMood = m; pendT = 0; }
            pendT += 1;
            if (m == lastMood || pendT < 8) return;                 // a mood has to settle before it counts
            string was = lastMood; lastMood = m;
            if (m == "") { if (was != "") M.Log("WEATHER: back to normal"); return; }
            M.Log("WEATHER: " + m + " (temp " + Temp.ToString("0.00") + ", wind " + (int)Wind + ")");
            if (m == "cold") { Think("brr...", 3); Journal.Note("A cold spell; stayed tucked in"); }
            else if (m == "windy") { Think("hold on tight!", 3); Journal.Note("A blustery spell"); }
            else if (m == "warm evening") { Think("moths tonight...", 3); Journal.Note("A warm evening, moths about"); }
        }

        // ---- dew: at dawn the beads glint in the low sun, and the heaviest ones drip off
        class Drip { public V2 P; public float VY; }
        readonly List<Drip> drips = new List<Drip>();
        float dewNoteDay = -1;
        public float WetShare(Web w)
        {
            int n = 0, wet = 0;
            foreach (var s in w.Springs) if (s.Active && s.Kind != 3) { n++; if (s.Wet > 0.4f) wet++; }
            return n == 0 ? 0 : wet / (float)n;
        }
        public void ShakeWeb(Web w, float k)
        {
            foreach (var n in w.Nodes) if (n.Active && !n.Pinned) n.PP = n.P - new V2(M.R(-1.5f, 1.5f), M.R(-2.5f, 2.5f)) * k;
            foreach (var s in w.Springs)
                if (s.Active && s.Wet > 0.2f)
                {
                    if (drips.Count < 80 && M.Chance(0.5f)) { var d = new Drip(); d.P = V2.Lerp(s.A.P, s.B.P, M.R(0.2f, 0.8f)); d.VY = M.R(20, 80); drips.Add(d); }
                    s.Wet *= 0.55f;
                }
        }
        // night: the secondary eyes catch the light, a pinprick of green-white
        void DrawEyeshine()
        {
            if (Light > 0.35f || Cv.Halo || Sp.Mode == SMode.Fall) return;
            float a = M.Clamp((0.35f - Light) / 0.25f, 0, 1);
            V2 F = Sp.F, U = Sp.U; float s = Sp.S;
            float fw = IsJumper ? 8.7f : IsHouse ? 9f : 7.6f, side = IsJumper ? 1.6f : 1.4f;
            uint glow = Canvas.Col((byte)(90 * a), 170, 255, 190), core = Canvas.Col((byte)(255 * a), 230, 255, 235);
            foreach (int sg in new[] { 1, -1 })
            {
                V2 e = Sp.Pos + F * (fw * s) + U * (sg * side * s);
                Cv.Ellipse(e, F, U, 1.6f * s, 1.6f * s, 8, glow, 0);
                Cv.Dot(e, core, 0);
            }
        }
        void UpdateDrips(float dt)
        {
            for (int i = drips.Count - 1; i >= 0; i--) { var d = drips[i]; d.VY += 900 * dt; d.P.Y += d.VY * dt; if (d.P.Y > World.V.B + 10 || d.VY > 1400) drips.RemoveAt(i); }
            if (Rain > 0.05f) return;
            int wet = 0, n = 0;
            foreach (var s in ActiveSprings)
            {
                if (s.Kind == 3) continue; n++;
                if (s.Wet > 0.4f) wet++;
                // a heavy bead lets go now and then; a gust shakes many loose
                float p = (s.Wet > 0.6f ? 0.004f : 0) + (Math.Abs(Wind) > 40 && s.Wet > 0.2f ? 0.03f : 0);
                if (p > 0 && M.Chance(p * dt * 10))
                {
                    var d = new Drip(); d.P = V2.Lerp(s.A.P, s.B.P, M.R(0.2f, 0.8f)); drips.Add(d);
                    s.Wet = Math.Max(0, s.Wet - 0.08f);
                    if (drips.Count > 60) drips.RemoveAt(0);
                }
            }
            int day = DateTime.Now.DayOfYear;
            if (Dew > 0 && n > 20 && wet > n / 2 && day != (int)dewNoteDay)
            {
                dewNoteDay = day;
                M.Log("DEW: the web is beaded with dew"); Think("sparkly", 3);
                Journal.Note("A dewy morning; the web sparkled"); Journal.Milestone("first_dew", "First dewy web");
            }
        }
        void DrawDrips()
        {
            uint c = Canvas.Col(200, 215, 232, 255);
            foreach (var d in drips) { Cv.Dot(d.P, c, 0); Cv.Dot(d.P + new V2(0, 1), c, 0); }
        }
        // the low morning sun catches some of the beads
        bool Glinting { get { return Online && Hour > 5 && Hour < 10.5f && Light > 0.15f && Rain < 0.05f; } }
    }
}
