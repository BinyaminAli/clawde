// Growth and moulting: a spider grows only by shedding its exoskeleton. Meals eaten while well fed build toward the
// next moult; at the moult it hangs from a thread, splits the old skin and pulls free, larger, with lost legs regrown,
// then stays pale and soft (slow, cautious) while the new cuticle hardens. The empty skin stays hanging.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using SpiderShared;

namespace DeskSpider
{
    // A cast skin is a light, hollow ragdoll: verlet points for the body and every leg joint, held together by stick
    // constraints. It hangs from its silk thread, swings and twists in the breeze, can be batted by the pointer, and
    // once its thread is cut it tumbles down, catches on window ledges and settles in a heap.
    class Exuvia
    {
        public V2 Anchor; public float S, T, Rope, RestT, GroundT; public bool Falling, Landed;
        public IntPtr OnH; float airT; bool touching;      // the window it is lying on, so it rides along when that moves
        public V2[] P, Prev;                  // 0 = front of the body (cephalothorax), 1 = abdomen, then 4 joints per leg
        public List<int[]> Sticks = new List<int[]>(); public List<float> Rest = new List<float>(), Stiff = new List<float>();
        public int Legs { get { return (P.Length - 2) / 4; } }

        void Stick(int i, int j, float k) { Sticks.Add(new int[] { i, j }); Rest.Add(V2.Dist(P[i], P[j])); Stiff.Add(k); }

        // stick lengths come from the pose itself, so a saved skin is rebuilt exactly as it was
        public void Rig()
        {
            Sticks.Clear(); Rest.Clear(); Stiff.Clear();
            Prev = (V2[])P.Clone();
            Stick(0, 1, 1);
            for (int l = 0; l < Legs; l++)
            {
                int h = 2 + l * 4;
                Stick(h, 0, 1); Stick(h, 1, 1);                        // the hip is part of the hard body
                Stick(h, h + 1, 1); Stick(h + 1, h + 2, 1); Stick(h + 2, h + 3, 1);
                Stick(h, h + 2, 0.06f); Stick(h + 1, h + 3, 0.06f);    // stiff-ish joints: the legs keep a bit of their bend
                Stick(0, h + 1, 0.03f);
            }
        }

        public void Cut() { if (Falling) return; Falling = true; for (int i = 0; i < P.Length; i++) Prev[i] = P[i] - new V2(0, 0.5f); }

        public void Step(float dt, float wind, World world, V2 cur, V2 curV)
        {
            dt = Math.Min(dt, 1 / 30f);
            if (Landed) { GroundT += dt; return; }
            float g = 260, drag = Falling ? 0.985f : 0.95f;       // so light that the air holds it back
            float gust = wind * (0.55f + 0.45f * (float)Math.Sin(T * 1.7f + P[0].X * 0.01f)) * 1.4f;
            for (int i = 0; i < P.Length; i++)
            {
                V2 v = (P[i] - Prev[i]) * drag; Prev[i] = P[i];
                // feet and body catch the wind unevenly, which makes it twist
                V2 acc = new V2(gust * (i < 2 ? 0.7f : 1.1f) + (float)Math.Sin(T * 3.1f + i * 1.3f) * 14, g + (float)Math.Cos(T * 2.3f + i) * 10);
                if (curV.Len > 60 && V2.Dist(cur, P[i]) < 14 * S + 4) acc += curV * 6;    // batted by the pointer
                P[i] += v + acc * (dt * dt);
            }
            for (int it = 0; it < 6; it++)
            {
                for (int k = 0; k < Sticks.Count; k++)
                {
                    int a = Sticks[k][0], b = Sticks[k][1];
                    V2 d = P[b] - P[a]; float len = d.Len; if (len < 1e-4f) continue;
                    V2 corr = d * ((len - Rest[k]) / len * 0.5f * Stiff[k]);
                    P[a] += corr; P[b] -= corr;
                }
                if (!Falling)
                {
                    V2 d = P[1] - Anchor; float len = d.Len;                 // the silk thread: a rope, not a rod
                    if (len > Rope) P[1] = Anchor + d * (Rope / len);
                }
                else Collide(world);
            }
            airT = touching ? 0 : airT + dt; touching = false;
            if (airT > 0.3f) OnH = IntPtr.Zero;
            if (Falling)
            {
                float mv = 0; for (int i = 0; i < P.Length; i++) mv = Math.Max(mv, (P[i] - Prev[i]).Len);
                RestT = mv < 0.15f ? RestT + dt : 0;
                if (RestT > 1.5f) Landed = true;
            }
        }

        // falls past window faces, but lands on the top edge of a window (or the bottom of the screen)
        void Collide(World world)
        {
            for (int i = 0; i < P.Length; i++)
            {
                // the top of the taskbar is a floor too (the screen edge behind it isn't)
                foreach (var w in world.Wins)
                {
                    if (w.Cls == null || !w.Cls.EndsWith("TrayWnd") || P[i].X < w.R.L || P[i].X > w.R.R) continue;
                    float c = w.R.T;
                    if (Prev[i].Y <= c + 0.5f && P[i].Y >= c - 0.01f) { touching = true; OnH = IntPtr.Zero; }
                    if (Prev[i].Y <= c + 0.5f && P[i].Y > c) { P[i].Y = c; Prev[i].X = P[i].X - (P[i].X - Prev[i].X) * 0.5f; Prev[i].Y = P[i].Y + (P[i].Y - Prev[i].Y) * 0.2f; }
                }
                foreach (var s in world.Segs)
                {
                    if (!s.Hz || s.N.Y > -0.5f || P[i].X < s.A || P[i].X > s.B) continue;
                    bool hidden = false;
                    foreach (var w in world.Wins) if (w.Cls != null && w.Cls.EndsWith("TrayWnd") && s.C >= w.R.T - 2 && s.C <= w.R.B + 2 && P[i].X >= w.R.L && P[i].X <= w.R.R) hidden = true;
                    if (hidden) continue;
                    if (Prev[i].Y <= s.C + 0.5f && P[i].Y >= s.C - 0.01f) { touching = true; OnH = s.Hwnd; }
                    if (Prev[i].Y <= s.C + 0.5f && P[i].Y > s.C) { P[i].Y = s.C; Prev[i].X = P[i].X - (P[i].X - Prev[i].X) * 0.5f; Prev[i].Y = P[i].Y + (P[i].Y - Prev[i].Y) * 0.2f; }
                }
                if (P[i].Y > world.V.B - 1) { touching = true; P[i].Y = world.V.B - 1; Prev[i].X = P[i].X - (P[i].X - Prev[i].X) * 0.5f; }
            }
        }
    }

    partial class Game
    {
        // stage 1..5; 5 = adult (full size = the user's chosen Scale)
        public int Stage = 4; public float Growth, SoftT; bool selfLoaded;
        public List<Exuvia> Skins = new List<Exuvia>();
        public const int AdultStage = 5;
        static readonly float[] StageSize = { 0, 0.6f, 0.7f, 0.8f, 0.9f, 1f };

        string SelfPath { get { return Path.Combine(BaseDir, "clawde_self_" + Name + ".json"); } }

        public float BodyScale { get { return Scale * StageSize[Math.Max(1, Math.Min(AdultStage, Stage))] * SpeciesSize; } }

        public void LoadSelf()
        {
            selfLoaded = true;
            try
            {
                if (!File.Exists(SelfPath)) { EnsureTraits(); if (IsChild || Plat.Profile != null) Stage = 1; Growth = 0; SaveSelf(); return; }
                var d = J.Parse(File.ReadAllText(SelfPath));
                Stage = Math.Max(1, Math.Min(AdultStage, J.I(d, "stage", 4)));
                Growth = (float)J.D(d, "growth", 0);
                Trust = (float)J.D(d, "trust", 0.15);
                LegacyWebs = J.B(d, "legacy_webs");
                BroodLoad(d); PlacesLoad(d); HillLoad(d); FamilyLoad(d); SkinsLoad(d); TraitsLoad(d); SpeciesLoad(d); SurveyLoad(d);
                var rc = J.A(J.Get(d, "rgb")); if (rc != null && rc.Length == 3 && !ArgColor) { Rgb = new int[] { (int)J.Num(rc[0], 0), (int)J.Num(rc[1], 0), (int)J.Num(rc[2], 0) }; savedRgb = true; ApplyColor(); }
                if (J.Get(d, "traits") == null) SaveSelf();
            }
            catch { }
        }

        public void SaveSelf()
        {
            try
            {
                var d = new Dictionary<string, object> { { "stage", Stage }, { "growth", Math.Round(Growth, 3) }, { "trust", Math.Round(Trust, 3) }, { "legacy_webs", LegacyWebs } };
                BroodSave(d); PlacesSave(d); HillSave(d); FamilySave(d); SkinsSave(d); if (traitsSet) TraitsSave(d); SpeciesSave(d); SurveySave(d);
                if (savedRgb) d["rgb"] = Rgb;
                File.WriteAllText(SelfPath, J.Str(d));
                if (webLoaded) SaveWeb();
            }
            catch { }
        }

        // meals needed to reach the next moult grow with each stage
        public void AddGrowth(float meal)
        {
            FeedEggs(meal);
            if (Stage >= AdultStage || Energy < 25) return;
            Growth = Math.Min(1.2f, Growth + meal / (1.5f + 0.5f * Stage));   // 2-3.5 meals a stage
            SaveSelf();
            if (Growth >= 1) M.Log("well fed and ready to moult (stage " + Stage + ")");
        }
        public bool ReadyToMoult { get { return Stage < AdultStage && Growth >= 1; } }

        // the new, soft cuticle: pale and slow for a while after moulting
        public float SoftFactor { get { return SoftT > 0 ? Math.Min(1, SoftT / 120f) : 0; } }

        void UpdateGrowth(float dt)
        {
            if (!selfLoaded) { if (ArgSpecies != null) Species = ArgSpecies; LoadSelf(); Sp.SetScale(BodyScale); }
            if (SoftT > 0) SoftT -= dt;
            for (int i = Skins.Count - 1; i >= 0; i--)
            {
                var e = Skins[i]; e.T += dt;
                // lying on a window that moves: carried along, lagging a little so it wobbles; if the window goes, it drops
                if (e.OnH != IntPtr.Zero)
                {
                    Win a, b;
                    if (!World.Cur.TryGetValue(e.OnH, out b)) { e.OnH = IntPtr.Zero; e.Landed = false; e.RestT = 0; }
                    else if (World.Prev.TryGetValue(e.OnH, out a) && (a.R.L != b.R.L || a.R.T != b.R.T))
                    {
                        V2 d = new V2(b.R.L - a.R.L, b.R.T - a.R.T);
                        for (int k = 0; k < e.P.Length; k++) { e.P[k] += d; e.Prev[k] += d * 0.8f; }
                        e.Landed = false; e.RestT = 0;
                    }
                }
                if (e.Landed && CursorVel.Len > 60) foreach (var q in e.P) if (V2.Dist(q, CursorPos) < 14 * e.S + 4) { e.Landed = false; e.RestT = 0; break; }
                if (e != dragSkin) e.Step(dt, Online ? Wind : 0, World, CursorPos, CursorVel);
                bool off = e.P[1].Y > World.V.B + 60;
                // after half an hour or so it is brittle and crumbles to dust that drifts off on the air
                if (!off && e != dragSkin && e.T > 1800 + 600 * (i % 3) && (e.Landed || e.T > 2700)) { Crumble(e); off = true; }
                if (off) { Skins.RemoveAt(i); SaveSelf(); }
            }
            UpdateDust(dt);
        }

        uint BodyColor(uint normal)
        {
            float k = SoftFactor; if (k <= 0) return normal;
            int r = (int)(Rgb[0] + (235 - Rgb[0]) * k * 0.75f), g = (int)(Rgb[1] + (225 - Rgb[1]) * k * 0.75f), b = (int)(Rgb[2] + (210 - Rgb[2]) * k * 0.75f);
            return Canvas.Col(255, r, g, b);
        }

        void DrawSkins()
        {
            foreach (var e in Skins)
            {
                float fade = 1 - 0.35f * M.Clamp((e.T - 1200) / 600f, 0, 1);    // greying as it dries out
                int a = (int)(150 * fade); if (a <= 0) continue;
                uint c = Canvas.Col(a, 215, 200, 175), th = Canvas.Col(a / 2, 220, 220, 225);
                V2 f = (e.P[0] - e.P[1]).Norm(); if (f.Len2 < 0.5f) f = new V2(1, 0); V2 u = f.Right();
                if (!e.Falling) Cv.Line(e.Anchor, e.P[1], th, 0);
                Cv.Ellipse(e.P[0], f, u, 5 * e.S, 4 * e.S, 12, c, 0);
                Cv.Ellipse(e.P[1], f, u, 8.5f * e.S, 6 * e.S, 16, c, 0);
                for (int l = 0; l < e.Legs; l++) { int h = 2 + l * 4; for (int k = 0; k < 3; k++) Cv.Line(e.P[h + k], e.P[h + k + 1], c, 0); }
            }
        }

        // ---------------- dust: what a crumbled skin turns into, drifting on the air and settling out
        class Mote { public V2 P, V; public float Life, Max; }
        readonly List<Mote> dust = new List<Mote>();
        void Crumble(Exuvia e)
        {
            M.Log("an old moult skin crumbled to dust");
            foreach (var st in e.Sticks)
            {
                V2 a = e.P[st[0]], b = e.P[st[1]];
                int n = Math.Max(1, (int)(V2.Dist(a, b) / 4));
                for (int k = 0; k < n && dust.Count < 400; k++)
                {
                    var m = new Mote(); m.P = V2.Lerp(a, b, M.R(0, 1)); m.V = new V2(M.R(-8, 8), M.R(-14, 2)); m.Max = m.Life = M.R(40, 110);
                    dust.Add(m);
                }
            }
        }
        void UpdateDust(float dt)
        {
            if (dust.Count == 0) return;
            float w = Online ? Wind : 0;
            foreach (var m in dust)
            {
                m.V += new V2(w * 0.25f - m.V.X * 0.4f + M.R(-20, 20), 3 - m.V.Y * 0.4f + M.R(-14, 14)) * dt;   // carried by the air, sinking slowly
                if (CursorVel.Len > 60 && V2.Dist(m.P, CursorPos) < 30) m.V += CursorVel * 0.05f * dt * 10;
                m.P += m.V * dt; m.Life -= dt;
            }
            dust.RemoveAll(m => m.Life <= 0 || m.P.Y > World.V.B + 10);
        }
        void DrawDust()
        {
            foreach (var m in dust)
            {
                float k = Math.Min(1, m.Life / 15f) * Math.Min(1, (m.Max - m.Life) / 2f + 0.3f);
                Cv.Dot(m.P, Canvas.Col((int)(120 * k), 205, 192, 170), 0);
            }
        }

        // ---------------- picking a skin up and flinging it
        Exuvia hoverSkin, dragSkin; int dragSkinPt;
        void UpdateSkinDrag(float dt)
        {
            if (dragSkin != null)
            {
                if (!LDown() || !Skins.Contains(dragSkin)) { dragSkin.Landed = false; dragSkin.RestT = 0; dragSkin = null; return; }
                var e = dragSkin;
                e.Prev[dragSkinPt] = e.P[dragSkinPt]; e.P[dragSkinPt] = cursor;     // the held point follows the pointer, so letting go throws it
                e.Landed = false; e.RestT = 0; e.OnH = IntPtr.Zero;
                e.Step(dt, Online ? Wind : 0, World, cursor, new V2(0, 0));
                e.P[dragSkinPt] = cursor;
                return;
            }
            hoverSkin = null;
            if (hoverSpider || hoverSpring != null || dragSpider || dragNode != null) return;
            float best = 9;
            foreach (var e in Skins) foreach (var q in e.P) { float d = V2.Dist(q, cursor); if (d < best) { best = d; hoverSkin = e; } }
        }
        bool GrabSkin()
        {
            if (hoverSkin == null) return false;
            dragSkin = hoverSkin; float best = float.MaxValue;
            for (int k = 0; k < dragSkin.P.Length; k++) { float d = V2.Dist(dragSkin.P[k], cursor); if (d < best) { best = d; dragSkinPt = k; } }
            Journal.Milestone("skin_toy", "Someone played with my old skin");
            return true;
        }

        public void LeaveSkin(V2 anchor)
        {
            var e = new Exuvia(); e.Anchor = anchor; e.S = Sp.S;
            var pts = new List<V2>();
            V2 c = Sp.Pos;
            pts.Add(c + Sp.F * (4 * Sp.S)); pts.Add(c - Sp.F * (8 * Sp.S));
            foreach (var l in Sp.Legs)
            {
                if (l.Lost) continue;
                // the empty legs, drawn in a little
                pts.Add(c + (l.Hip - c) * 0.9f); pts.Add(c + (l.Knee - c) * 0.8f); pts.Add(c + (l.Ankle - c) * 0.75f); pts.Add(c + (l.Tip - c) * 0.7f);
            }
            e.P = pts.ToArray(); e.Rope = Math.Max(4, V2.Dist(anchor, e.P[1])); e.Rig();
            e.Cut();                                      // let go at once: it drops, it isn't left hanging in the web
            Skins.Add(e);
            if (Skins.Count > 4) Skins.RemoveAt(0);
            SaveSelf();
        }

        // cast skins are kept across restarts until they fall away or are cleared
        void SkinsSave(Dictionary<string, object> d)
        {
            var l = new List<object>();
            foreach (var e in Skins)
            {
                if (e.Falling && !e.Landed) continue;
                var v = new List<object> { Math.Round(e.Anchor.X, 1), Math.Round(e.Anchor.Y, 1), Math.Round(e.S, 3), Math.Round(e.T), Math.Round(e.Rope, 1), e.Landed ? 1 : 0, Math.Round(e.GroundT) };
                foreach (var q in e.P) { v.Add(Math.Round(q.X, 1)); v.Add(Math.Round(q.Y, 1)); }
                l.Add(v);
            }
            d["skins2"] = l;
        }
        void SkinsLoad(Dictionary<string, object> d)
        {
            Skins.Clear();
            foreach (var o in J.A(J.Get(d, "skins2")) ?? new object[0])
            {
                var a = J.A(o); if (a == null || a.Length < 11) continue;
                var f = new float[a.Length]; for (int i = 0; i < a.Length; i++) f[i] = (float)J.Num(a[i], 0);
                var e = new Exuvia(); e.Anchor = new V2(f[0], f[1]); e.S = f[2]; e.T = f[3]; e.Rope = f[4]; e.Landed = f[5] > 0; e.Falling = e.Landed; e.GroundT = f[6];
                var pts = new List<V2>(); for (int i = 7; i + 1 < f.Length; i += 2) pts.Add(new V2(f[i], f[i + 1]));
                if (pts.Count < 2 || (pts.Count - 2) % 4 != 0) continue;
                e.P = pts.ToArray(); e.Rig();
                if (!e.Falling) e.Cut();
                Skins.Add(e);
            }
        }
    }

    partial class Brain
    {
        public bool Moulting { get { return State == "premoult" || State == "moult"; } }

        IEnumerator Moult()
        {
            State = "premoult";
            M.Log("MOULT: stops feeding and settles where it is (stage " + g.Stage + ")");
            yield return Still(M.R(3, 6));
            if (sp.Interrupted) { State = "hub"; yield break; }
            State = "moult";
            V2 anchor = sp.Pos - sp.U * (10 * sp.S);   // moults where it hangs, on its own silk
            sp.Limp = true; sp.Frozen = true;
            float t = 0;
            M.Log("MOULT: hanging still, the old skin splits");
            g.Track("shedding my skin", () => State == "moult" ? t / 16f : -1);
            while (t < 16)
            {
                if (sp.Interrupted) { sp.Limp = false; sp.Frozen = false; State = "hub"; yield break; }
                sp.Wiggle = t > 5 && t < 13;           // working itself free
                t += g.Dt; yield return null;
            }
            sp.Wiggle = false;
            g.LeaveSkin(anchor);
            g.Stage++; g.Growth = 0; g.SoftT = 240; g.SaveSelf();
            g.Journal.Count("moults"); g.Journal.Milestone("first_moult", "First moult");
            if (g.Stage >= Game.AdultStage) g.Journal.Milestone("adult", "Grew up: adult at last");
            foreach (var l in sp.Legs) l.Lost = false;
            sp.LostLegs = 0;
            sp.SetScale(g.BodyScale);
            M.Log("MOULT: free of the old skin. Now stage " + g.Stage + (g.Stage >= Game.AdultStage ? " (adult)" : "") + ", soft and pale for a while");
            t = 0;
            State = "harden";
            g.Track("new skin hardening", () => State == "harden" ? t / 8f : -1);
            sp.Limp = false;                                 // legs back under it, but it stays put a little while
            while (t < 8) { if (sp.Interrupted) break; t += g.Dt; yield return null; }   // let the new cuticle harden a little
            sp.Frozen = false;
        }
    }
}
