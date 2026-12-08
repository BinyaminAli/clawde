// Drives: what the spider wants right now, each 0..1, worked out from what is actually happening to it rather than
// rolled at random. Hunger follows its energy; fear spikes after a bite, a sting or being picked up and fades over a
// minute or two; discomfort is cold, rain on an exposed spot or a gale; curiosity builds while it stays put and is
// spent by exploring; fatigue builds with effort and follows the species' clock (jumpers hunt by day, house spiders
// by night). The brain scores its options against these, so the same spider makes different choices on a cold
// hungry night than on a warm full afternoon, and combinations nobody scripted fall out of it.
using System;
using System.Collections.Generic;
using SpiderShared;

namespace DeskSpider
{
    partial class Game
    {
        public float Hunger, Fear, Discomfort, Curiosity = 0.3f, Fatigue = 0.2f;
        string lastTopDrive; float driveVoiceT;

        void UpdateDrives(float dt)
        {
            Hunger = M.Clamp((80 - Energy) / 70f, 0, 1);

            // fear: the freshest scare, fading
            float hit = -999; foreach (var r in Rivals.Values) if (r.LastHitMeT > hit) hit = r.LastHitMeT;
            float f = 0;
            f = Math.Max(f, (float)Math.Exp(-(Time - hit) / 40f));
            f = Math.Max(f, 0.8f * (float)Math.Exp(-(Time - DisplacedT) / 60f));
            f = Math.Max(f, (float)Math.Exp(-(Time - LastStungT) / 90f));
            if (Health < 50) f = Math.Max(f, (50 - Health) / 60f);
            if (V2.Dist(CursorPos, Sp.Pos) < 140 && CursorVel.Len > 600) f = Math.Max(f, 0.5f * (1 - Trust));
            Fear = M.Lerp(Fear, M.Clamp(f * (1.2f - 0.4f * Bold), 0, 1), Math.Min(1, dt * 2));

            // discomfort: cold, wet, blown about
            float wet = Rain > 0.1f && !Sheltered(Sp.Pos) ? Rain : 0;
            Discomfort = M.Clamp(Math.Max(Math.Max(Chill, wet), Windy ? 0.55f : 0), 0, 1);

            // curiosity: builds while it stays put, spent by roaming
            string st = Br.State ?? "";
            bool roaming = st == "wander" || st == "prowl" || st == "explore" || st == "scout" || st == "gap-leap" || Exploring;
            if (roaming) Curiosity -= dt / 90f;
            else Curiosity += dt / 900f * (0.5f + Restless);
            Curiosity = M.Clamp(Curiosity, 0, 1);

            // fatigue: effort and the time of day
            bool busy = Sp.Vel.Len > 15 || st.StartsWith("build") || st == "fight" || st == "repair";
            bool resting = st == "hub" || st == "day-retreat" || st == "rest" || st == "huddle" || st == "bask" || st == "hide";
            float clock = IsJumper ? (Light < 0.35f ? 0.6f : 0) : IsHouse ? (Light > 0.7f ? 0.4f : 0) : 0;
            if (busy) Fatigue += dt / 700f;
            else if (resting) Fatigue -= dt / 240f;
            else Fatigue -= dt / 900f;
            Fatigue = M.Clamp(Math.Max(Fatigue, clock * 0.8f), 0, 1);

            // now and then it says what's on its mind when that changes
            string top = TopDrive;
            if (top != lastTopDrive && top != null && Time > driveVoiceT && ShowThoughts)
            {
                driveVoiceT = Time + 90;
                Think(top == "food" ? "hungry..." : top == "safety" ? "not safe here" : top == "warmth" ? "brr" : top == "explore" ? "what's over there?" : "sleepy", 2.5f);
            }
            lastTopDrive = top;
        }

        // the strongest want, if any is strong enough to matter
        public string TopDrive
        {
            get
            {
                string n = null; float v = 0.45f;
                if (Hunger > v) { v = Hunger; n = "food"; }
                if (Fear > v) { v = Fear; n = "safety"; }
                if (Discomfort > v) { v = Discomfort; n = "warmth"; }
                if (Curiosity > v) { v = Curiosity; n = "explore"; }
                if (Fatigue > v) { v = Fatigue; n = "rest"; }
                return n;
            }
        }
        public static string DriveWords(string d) { return d == "food" ? "WANTS FOOD" : d == "safety" ? "WANTS SAFETY" : d == "warmth" ? "WANTS SHELTER" : d == "explore" ? "WANTS TO EXPLORE" : d == "rest" ? "WANTS REST" : null; }
    }

    partial class Brain
    {
        // weighted pick: options with higher scores are much likelier, but nothing is certain
        static int Pick(float[] score)
        {
            float sum = 0; for (int i = 0; i < score.Length; i++) { if (score[i] < 0) score[i] = 0; score[i] *= score[i]; sum += score[i]; }
            if (sum <= 0) return -1;
            float r = M.R(0, sum);
            for (int i = 0; i < score.Length; i++) { r -= score[i]; if (r <= 0) return i; }
            return score.Length - 1;
        }

        // a tired spider without a web just tucks in somewhere for a while
        System.Collections.IEnumerator Rest()
        {
            State = "rest";
            float t = 0, dur = M.R(20, 45) * (0.5f + g.Fatigue);
            g.Track("resting", () => State == "rest" ? t / dur : -1);
            while (t < dur && g.Fatigue > 0.15f)
            {
                if (sp.Interrupted || g.Hunger > 0.85f || g.Fear > 0.6f) yield break;
                t += g.Dt; yield return null;
            }
        }
    }
}
