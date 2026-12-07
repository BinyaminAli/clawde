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
    class Exuvia
    {
        public V2 Anchor, P; public V2 F, U; public float S, T; public List<V2[]> Legs = new List<V2[]>();
    }

    partial class Game
    {
        // stage 1..5; 5 = adult (full size = the user's chosen Scale)
        public int Stage = 4; public float Growth, SoftT; bool selfLoaded;
        public List<Exuvia> Skins = new List<Exuvia>();
        public const int AdultStage = 5;
        static readonly float[] StageSize = { 0, 0.6f, 0.7f, 0.8f, 0.9f, 1f };

        string SelfPath { get { return Path.Combine(BaseDir, "clawde_self_" + Name + ".json"); } }

        public float BodyScale { get { return Scale * StageSize[Math.Max(1, Math.Min(AdultStage, Stage))]; } }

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
                BroodLoad(d); FamilyLoad(d); TraitsLoad(d); SpeciesLoad(d);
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
                BroodSave(d); FamilySave(d); if (traitsSet) TraitsSave(d); SpeciesSave(d);
                if (savedRgb) d["rgb"] = Rgb;
                File.WriteAllText(SelfPath, J.Str(d));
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
                e.P = e.Anchor + new V2((float)Math.Sin(e.T * 0.9f) * 1.5f, 10 * e.S);   // sways on its thread
                if (e.T > 900) Skins.RemoveAt(i);
            }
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
                int a = e.T > 840 ? (int)(150 * (900 - e.T) / 60) : 150; if (a <= 0) continue;
                uint c = Canvas.Col(a, 215, 200, 175), th = Canvas.Col(a / 2, 220, 220, 225);
                Cv.Line(e.Anchor, e.P - e.U * (6 * e.S), th, 0);
                V2 d = e.P - e.Anchor;
                Cv.Ellipse(e.P + e.F * (4 * e.S) + d * 0, e.F, e.U, 5 * e.S, 4 * e.S, 12, c, 0);
                Cv.Ellipse(e.P - e.F * (8 * e.S), e.F, e.U, 8.5f * e.S, 6 * e.S, 16, c, 0);
                foreach (var l in e.Legs) for (int k = 1; k < l.Length; k++) Cv.Line(e.P + l[k - 1], e.P + l[k], c, 0);
            }
        }

        public void LeaveSkin(V2 anchor)
        {
            var e = new Exuvia(); e.Anchor = anchor; e.P = Sp.Pos; e.F = Sp.F; e.U = Sp.U; e.S = Sp.S;
            foreach (var l in Sp.Legs)
            {
                if (l.Lost) continue;
                // legs of a cast skin hang limp and slightly drawn in
                e.Legs.Add(new V2[] { (l.Hip - Sp.Pos) * 0.9f, (l.Knee - Sp.Pos) * 0.8f, (l.Ankle - Sp.Pos) * 0.75f + new V2(0, 3), (l.Tip - Sp.Pos) * 0.7f + new V2(0, 6) });
            }
            Skins.Add(e);
            if (Skins.Count > 4) Skins.RemoveAt(0);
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
