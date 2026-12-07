// Personality: four traits rolled once per spider and saved with it. Children inherit their mother's, give or take.
//   Bold     - how close the pointer can come before it startles, and how soon it comes to say hello
//   Restless - how long it sits at the hub before an outing, how many outings, how soon it moves house
//   Tidy     - how much damage or old silk it puts up with before mending or rebuilding
//   Social   - how often it goes to visit its relatives' webs
using System;
using System.Collections.Generic;
using SpiderShared;

namespace DeskSpider
{
    partial class Game
    {
        public float Bold = 0.5f, Restless = 0.5f, Tidy = 0.5f, Social = 0.5f;
        bool traitsSet;

        void RollTraits()
        {
            Bold = Roll(); Restless = Roll(); Tidy = Roll(); Social = Roll(); traitsSet = true;
            M.Log("personality: " + TraitWords());
        }
        static float Roll() { return M.Clamp((M.R(0, 1) + M.R(0, 1) + M.R(0, 1)) / 3f * 1.3f - 0.15f, 0.05f, 0.95f); }   // mostly middling, some extremes
        static float Near(float v) { return M.Clamp(v + M.R(-0.2f, 0.2f), 0.05f, 0.95f); }

        // what a child starts with: its mother's temperament, slightly shuffled
        public Dictionary<string, object> ChildTraits()
        {
            return new Dictionary<string, object> { { "bold", Math.Round(Near(Bold), 2) }, { "restless", Math.Round(Near(Restless), 2) }, { "tidy", Math.Round(Near(Tidy), 2) }, { "social", Math.Round(Near(Social), 2) } };
        }

        void TraitsSave(Dictionary<string, object> d)
        {
            d["traits"] = new Dictionary<string, object> { { "bold", Math.Round(Bold, 2) }, { "restless", Math.Round(Restless, 2) }, { "tidy", Math.Round(Tidy, 2) }, { "social", Math.Round(Social, 2) } };
        }
        void TraitsLoad(Dictionary<string, object> d)
        {
            var t = J.Get(d, "traits") as Dictionary<string, object>;
            if (t == null) { RollTraits(); return; }
            Bold = (float)J.D(t, "bold", 0.5); Restless = (float)J.D(t, "restless", 0.5); Tidy = (float)J.D(t, "tidy", 0.5); Social = (float)J.D(t, "social", 0.5);
            traitsSet = true;
        }
        void EnsureTraits() { if (!traitsSet) RollTraits(); }

        public static string TraitWords(float bold, float restless, float tidy, float social)
        {
            var w = new List<string>();
            if (bold > 0.65f) w.Add("bold"); else if (bold < 0.35f) w.Add("shy");
            if (restless > 0.65f) w.Add("restless"); else if (restless < 0.35f) w.Add("homebody");
            if (tidy > 0.65f) w.Add("tidy"); else if (tidy < 0.35f) w.Add("scruffy");
            if (social > 0.65f) w.Add("sociable"); else if (social < 0.35f) w.Add("loner");
            return w.Count == 0 ? "easy-going" : string.Join(", ", w.ToArray());
        }
        public string TraitWords() { return TraitWords(Bold, Restless, Tidy, Social); }
    }
}
