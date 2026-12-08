// Place memory: a coarse map of the desktop (160 px cells) that the spider keeps between runs. Each cell remembers
// how much prey was caught there, how often something hurt or frightened it there, how often it got rained on
// there, and how often it has been there at all. It fades over a few days, so a changed desktop is relearned.
// Web sites are scored with it (good hunting, safe, dry), and strolls lean towards the familiar home range unless
// the spider is curious, when the unvisited cells pull instead.
using System;
using System.Collections.Generic;
using SpiderShared;

namespace DeskSpider
{
    class Place { public float Catch, Danger, Wet, Visit; public double T; }

    partial class Game
    {
        const int Cell = 160;
        readonly Dictionary<long, Place> places = new Dictionary<long, Place>();
        float placeT, placeWetT;

        static long CellKey(V2 p) { return ((long)Math.Floor(p.X / Cell) << 32) ^ (uint)(int)Math.Floor(p.Y / Cell); }
        static double Days { get { return DateTime.UtcNow.Subtract(new DateTime(2024, 1, 1)).TotalDays; } }

        Place PlaceAt(V2 p, bool make)
        {
            Place c; long k = CellKey(p);
            if (places.TryGetValue(k, out c))
            {
                // fade with real time: half of everything is forgotten in about three days
                double age = Days - c.T;
                if (age > 0.01) { float f = (float)Math.Pow(0.5, age / 3); c.Catch *= f; c.Danger *= f; c.Wet *= f; c.Visit *= f; c.T = Days; }
                return c;
            }
            if (!make) return null;
            c = new Place(); c.T = Days; places[k] = c; return c;
        }

        public void NotePlace(V2 p, string what, float amt = 1)
        {
            var c = PlaceAt(p, true);
            if (what == "catch") c.Catch += amt; else if (what == "danger") c.Danger += amt; else if (what == "wet") c.Wet += amt; else c.Visit += amt;
        }

        // how good a spot looks from what it has lived through there (1 = no opinion)
        public float PlaceScore(V2 p)
        {
            float catches = 0, danger = 0, wet = 0;
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    var c = PlaceAt(p + new V2(dx * Cell, dy * Cell), false); if (c == null) continue;
                    float w = dx == 0 && dy == 0 ? 1 : 0.4f;
                    catches += c.Catch * w; danger += c.Danger * w; wet += c.Wet * w;
                }
            return (1 + 0.3f * Math.Min(6, catches)) / (1 + 0.8f * Math.Min(6, danger) * (1.2f - 0.6f * Bold)) / (1 + 0.15f * Math.Min(6, wet));
        }

        // how known a spot is: 0 never been, 1 home ground
        public float Familiar(V2 p) { var c = PlaceAt(p, false); return c == null ? 0 : M.Clamp(c.Visit / 20f, 0, 1); }

        void UpdatePlaces(float dt)
        {
            placeT -= dt;
            if (placeT <= 0 && Sp.Mode == SMode.Walk) { placeT = 10; NotePlace(Sp.Pos, "visit"); }
            placeWetT -= dt;
            if (placeWetT <= 0 && Rain > 0.3f) { placeWetT = 8; if (!Sheltered(Sp.Pos)) NotePlace(Sp.Pos, "wet", Rain); }
            // anything that hurt or scared it marks the spot
            if (Fear > 0.6f && Time - lastDangerNoteT > 20) { lastDangerNoteT = Time; NotePlace(Sp.Pos, "danger", Fear); }
        }
        float lastDangerNoteT = -999;

        // the best web of its life so far gets its photo taken for the album
        int bestStrands;
        public void BestWebCheck(Web w)
        {
            int n = 0; foreach (var s in w.Springs) if (s.Active) n++;
            if (n <= bestStrands || n < 40) return;
            bool first = bestStrands == 0; bestStrands = n;
            if (!first) Think("my best web yet!", 3);
            M.Log("best web so far: " + n + " strands");
#if !MAC
            SaveWebPhoto(true, w);
#endif
        }

        void PlacesSave(Dictionary<string, object> d)
        {
            d["best_web"] = bestStrands;
            var l = new List<object>();
            foreach (var kv in places)
            {
                var c = kv.Value; if (c.Catch + c.Danger + c.Wet + c.Visit < 0.2f) continue;
                l.Add(new object[] { (double)(kv.Key >> 32), (double)(int)(uint)(kv.Key & 0xffffffff), Math.Round(c.Catch, 2), Math.Round(c.Danger, 2), Math.Round(c.Wet, 2), Math.Round(c.Visit, 2), Math.Round(c.T, 3) });
                if (l.Count >= 600) break;
            }
            d["places"] = l;
        }
        void PlacesLoad(Dictionary<string, object> d)
        {
            places.Clear();
            bestStrands = (int)J.D(d, "best_web", 0);
            foreach (var o in J.A(J.Get(d, "places")) ?? new object[0])
            {
                var a = J.A(o); if (a == null || a.Length < 7) continue;
                long k = ((long)(int)J.Num(a[0], 0) << 32) ^ (uint)(int)J.Num(a[1], 0);
                places[k] = new Place { Catch = (float)J.Num(a[2], 0), Danger = (float)J.Num(a[3], 0), Wet = (float)J.Num(a[4], 0), Visit = (float)J.Num(a[5], 0), T = J.Num(a[6], Days) };
            }
        }
    }
}
