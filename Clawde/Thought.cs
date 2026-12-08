// A little pixel-art thought bubble over the spider: what it is up to right now, shown for a few seconds whenever
// its behaviour changes (or something happens to it). Drawn with a tiny 3x5 bitmap font, each font pixel 2x2.
using System;
using System.Collections.Generic;
using SpiderShared;

namespace DeskSpider
{
    partial class Game
    {
        public bool ShowThoughts = true;
        string thought; float thoughtT, thoughtDur; string lastThought; float lastThoughtT = -99;

        public void Think(string text, float secs = 3f)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (text == lastThought && Time - lastThoughtT < 12) return;     // no nagging
            thought = text.ToUpperInvariant(); thoughtT = 0; thoughtDur = secs;
            lastThought = text; lastThoughtT = Time;
        }

        static readonly Dictionary<string, string> stateThoughts = new Dictionary<string, string>
        {
            { "pluck", "testing the lines" }, { "build-tangle", "spinning a tangle" }, { "build-gumfoot", "sticky lines down" }, { "build-retreat", "making a retreat" },
            { "track", "eyes on it..." }, { "watch-male", "who's this?" }, { "defend-sac", "get away!" }, { "huddle", "brr, cold" }, { "brace", "holding on tight" }, { "wait-wind", "too windy to spin" }, { "clear-skin", "tidying up" }, { "bask", "basking" }, { "patrol", "patrolling" }, { "groom", "cleaning up" },
            { "decorate", "decorating!" }, { "drink", "sip sip" }, { "shake", "shaking it dry" }, { "hunt", "food!" }, { "wander", "exploring" },
            { "day-retreat", "too bright. nap" }, { "survey", "nice spot?" }, { "build-frame", "building a web" },
            { "build-radials", "laying spokes" }, { "build-spiral", "sticky spiral" }, { "repair", "fixing that" }, { "tighten", "pulling it taut" }, { "whirl", "can't see me!" }, { "bolt", "nope!" }, { "drag", "dragging it home" }, { "feed-spider", "spider for dinner" }, { "hide", "..." }, { "prowl", "night prowl" }, { "gap-leap", "sizing up the jump" }, { "rest", "zzz" }, { "warn", "my web!" }, { "cling", "hold on!" }, { "hunt-ant", "ant!" },
            { "investigate", "what's that?" }, { "stalk", "a fly... shh" }, { "creep", "shhh..." }, { "pounce", "got you!" },
            { "feed", "nom nom" }, { "premoult", "feeling tight" }, { "moult", "shedding my skin" }, { "harden", "new skin!" },
            { "egg-site", "need a safe spot" }, { "spin-sac", "laying eggs" }, { "guard", "guarding my eggs" },
            { "tend-sac", "more silk for the sac" }, { "greet", "hello, hand" }, { "clear-site", "tidying old silk" },
            { "cleanup", "eating loose silk" }, { "takedown", "time for a new web" },
            { "dangle", "hanging around" }, { "build-hub", "weaving the hub" }, { "build-aux", "scaffolding" }, { "climb", "back up i go" }, { "inspect", "checking the frame" }, { "visit-sac", "off to see my eggs" },
        };
        static readonly HashSet<string> quietStates = new HashSet<string> { "hub", "init", "twitch", "turn", "build-goto" };

        string seenState = "init";
        void UpdateThought(float dt)
        {
            if (thought != null) { thoughtT += dt; if (thoughtT > thoughtDur) thought = null; }
            string st = Br.State;
            if (st == seenState) return;
            string prev = seenState; seenState = st;
            string t;
            if (stateThoughts.TryGetValue(st, out t)) Think(t);
            else if (st == "hub" && (prev == "wander" || prev == "day-retreat" || prev == "greet" || prev.StartsWith("build"))) Think("home");
            else if (!quietStates.Contains(st) && Br.Mood != "calm") Think(MoodThought(Br.Mood));
        }

        static string MoodThought(string mood)
        {
            switch (mood)
            {
                case "drop": case "bail": return "nope!";
                case "flee": return "run!";
                case "freeze": case "wary": return "...";
                case "web-flex": return "back off!";
                case "shelter": return "rain! hide";
                case "chase": return "get out!";
                case "fight": case "fight-wasp": case "confront": return "fight!";
                case "curious": return "what's that?";
                default: return null;
            }
        }

        // ---- drawing
        // 3x5 glyphs, rows top to bottom, 3 bits each (bit 2 = left column)
        static readonly Dictionary<char, int[]> font = new Dictionary<char, int[]>
        {
            {'A',new[]{2,5,7,5,5}}, {'B',new[]{6,5,6,5,6}}, {'C',new[]{3,4,4,4,3}}, {'D',new[]{6,5,5,5,6}}, {'E',new[]{7,4,6,4,7}},
            {'F',new[]{7,4,6,4,4}}, {'G',new[]{3,4,5,5,3}}, {'H',new[]{5,5,7,5,5}}, {'I',new[]{7,2,2,2,7}}, {'J',new[]{1,1,1,5,2}},
            {'K',new[]{5,5,6,5,5}}, {'L',new[]{4,4,4,4,7}}, {'M',new[]{5,7,7,5,5}}, {'N',new[]{6,5,5,5,5}}, {'O',new[]{2,5,5,5,2}},
            {'P',new[]{6,5,6,4,4}}, {'Q',new[]{2,5,5,6,3}}, {'R',new[]{6,5,6,5,5}}, {'S',new[]{3,4,2,1,6}}, {'T',new[]{7,2,2,2,2}},
            {'U',new[]{5,5,5,5,7}}, {'V',new[]{5,5,5,5,2}}, {'W',new[]{5,5,7,7,5}}, {'X',new[]{5,5,2,5,5}}, {'Y',new[]{5,5,2,2,2}},
            {'Z',new[]{7,1,2,4,7}}, {'0',new[]{7,5,5,5,7}}, {'1',new[]{2,6,2,2,7}}, {'2',new[]{6,1,2,4,7}}, {'3',new[]{6,1,2,1,6}},
            {'4',new[]{5,5,7,1,1}}, {'5',new[]{7,4,6,1,6}}, {'6',new[]{3,4,7,5,7}}, {'7',new[]{7,1,2,2,2}}, {'8',new[]{7,5,7,5,7}},
            {'9',new[]{7,5,7,1,6}}, {'.',new[]{0,0,0,0,2}}, {',',new[]{0,0,0,2,4}}, {'!',new[]{2,2,2,0,2}}, {'?',new[]{6,1,2,0,2}},
            {'\'',new[]{2,2,0,0,0}}, {'-',new[]{0,0,7,0,0}}, {'%',new[]{5,1,2,4,5}}, {':',new[]{0,2,0,2,0}}, {' ',new[]{0,0,0,0,0}},
        };

        void Block(int x, int y, int w, int h, uint c) { for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) Cv.Put(x + i, y + j, c); }

        // ---- activities with a duration: a progress bar under the thought while it lasts
        string actLabel; Func<float> actFn; float actP = -1;
        public void Track(string label, Func<float> fn) { actLabel = label.ToUpperInvariant(); actFn = fn; }
        void UpdateActivity()
        {
            actP = -1;
            if (actFn == null) return;
            float p; try { p = actFn(); } catch { p = -1; }
            if (p < 0 || p > 1.05f) { actFn = null; return; }
            actP = Math.Min(1, p);
        }

        float hoverT;
        struct Row { public string Text; public float Bar; public uint Col; public bool Under; }

        void DrawThought()
        {
            if (Sp == null || World.Mons.Count == 0) return;
            UpdateActivity();
            hoverT = hoverSpider ? Math.Min(1, hoverT + Dt * 6) : Math.Max(0, hoverT - Dt * 2);
            var rows = new List<Row>();
            float a;
            if (hoverT > 0)
            {
                // hovering: a little status card
                a = hoverT;
                rows.Add(new Row { Text = Name.ToUpperInvariant(), Bar = -1 });
                rows.Add(new Row { Text = SpeciesName(Species).ToUpperInvariant() + (IsChild && ArgKin.Length == 0 ? " (HOUSEMATE)" : "") + (Season.Length > 0 ? " - " + Season.ToUpperInvariant() : ""), Bar = -1 });
                if (TopDrive != null) rows.Add(new Row { Text = DriveWords(TopDrive), Bar = -1 });
                if (WeatherMood != null) rows.Add(new Row { Text = "FEELS " + WeatherMood.ToUpperInvariant(), Bar = -1 });
                rows.Add(new Row { Text = (actP >= 0 ? actLabel : Doing()).ToUpperInvariant(), Bar = actP, Col = cBarAct, Under = true });
                rows.Add(new Row { Text = "FOOD", Bar = Energy / 100f, Col = Energy < 30 ? cBarLow : cBarFood });
                if (Stage < AdultStage) rows.Add(new Row { Text = "GROW " + Stage + "/5", Bar = Math.Min(1, Growth), Col = cBarGrow });
                else rows.Add(new Row { Text = "ADULT", Bar = -1 });
                if (SacsLeft > 0) rows.Add(new Row { Text = "EGGS", Bar = Math.Min(1, Gravid), Col = cBarEggs });
                foreach (var sac in Sacs) if (!sac.Hatched && sac.Build >= 1) { rows.Add(new Row { Text = "HATCH", Bar = Math.Min(1, sac.T / Math.Max(1, sac.HatchT)), Col = cBarEggs }); break; }
                if (Br.MyWeb != null && Br.MyWeb.Complete) rows.Add(new Row { Text = "WEB", Bar = 1 - Br.MyWeb.Wear, Col = Br.MyWeb.Wear > 0.6f ? cBarLow : cBarWeb });
                rows.Add(new Row { Text = "TRUST", Bar = Trust, Col = cBarTrust });
            }
            else
            {
                if (!ShowThoughts) return;
                if (actP >= 0) { a = 1; rows.Add(new Row { Text = actLabel, Bar = actP, Col = cBarAct, Under = true }); }
                else
                {
                    if (thought == null) return;
                    a = Math.Min(1, thoughtT / 0.15f) * Math.Min(1, (thoughtDur - thoughtT) / 0.4f);
                    rows.Add(new Row { Text = thought, Bar = -1 });
                }
            }
            if (a <= 0.02f) return;
            DrawCard(rows, a);
        }

        static readonly uint cBarFood = Canvas.Col(255, 120, 190, 90), cBarLow = Canvas.Col(255, 220, 80, 60), cBarGrow = Canvas.Col(255, 110, 170, 230),
                             cBarEggs = Canvas.Col(255, 235, 200, 120), cBarTrust = Canvas.Col(255, 217, 119, 87), cBarWeb = Canvas.Col(255, 200, 215, 230), cBarAct = Canvas.Col(255, 217, 119, 87);

        string Doing()
        {
            string s = Status(); int i = s.IndexOf(": "); if (i < 0) return s;
            s = s.Substring(i + 2); int j = s.IndexOf(','); return j > 0 ? s.Substring(0, j) : s;
        }

        static int TextW(string s, int P) { return s.Length * 4 * P - P; }
        void Text(int x, int y, string s, int P, uint ink)
        {
            foreach (char ch in s)
            {
                int[] g; if (!font.TryGetValue(ch, out g)) g = font['?'];
                for (int row = 0; row < 5; row++)
                    for (int col = 0; col < 3; col++)
                        if ((g[row] & (4 >> col)) != 0) Block(x + col * P, y + row * P, P, P, ink);
                x += 4 * P;
            }
        }

        void DrawCard(List<Row> rows, float a)
        {
            int A = (int)(255 * a);
            uint ink = Canvas.Col(A, 58, 40, 30), paper = Canvas.Col((int)(A * 0.94f), 255, 251, 242), edge = ink, trough = Canvas.Col((int)(A * 0.9f), 222, 210, 195);
            const int P = 2, barW = 64;
            int pad = 3 * P, lineH = 5 * P, gap = 2 * P;
            // width: plain text rows, or label + bar rows
            int w = 0;
            foreach (var r in rows) w = Math.Max(w, r.Bar >= 0 && !r.Under ? TextW("GROW 5/5", P) + 3 * P + barW : Math.Max(TextW(r.Text, P), r.Under && r.Bar >= 0 ? barW : 0));
            int h = 0;
            foreach (var r in rows) h += (r.Under && r.Bar >= 0 ? lineH + gap + 3 * P : lineH) + gap;
            h -= gap;
            int bw = w + pad * 2, bh = h + pad * 2;
            RC mon = World.Mons[0];
            foreach (var m in World.Mons) if (m.Contains((int)Sp.Pos.X, (int)Sp.Pos.Y)) mon = m;
            float lift = 26 * Sp.S + 14;
            bool below = Sp.Pos.Y - lift - bh < mon.T + 4;
            int bx = (int)Sp.Pos.X - bw / 2, by = below ? (int)(Sp.Pos.Y + lift - 6) : (int)(Sp.Pos.Y - lift - bh);
            bx = Math.Max(mon.L + 4, Math.Min(mon.R - bw - 4, bx));
            bx -= bx % P; by -= by % P;
            Block(bx + P, by, bw - 2 * P, bh, edge);
            Block(bx, by + P, bw, bh - 2 * P, edge);
            Block(bx + 2 * P, by + P, bw - 4 * P, bh - 2 * P, paper);
            Block(bx + P, by + 2 * P, bw - 2 * P, bh - 4 * P, paper);
            int sx = (int)Sp.Pos.X, sy = (int)Sp.Pos.Y;
            int tx = Math.Max(bx + 3 * P, Math.Min(bx + bw - 4 * P, sx)), ty = below ? by : by + bh;
            for (int k = 0; k < 2; k++)
            {
                float f = (k + 1) / 3f; int r = k == 0 ? 3 * P / 2 + 1 : P;
                int cx = (int)(tx + (sx - tx) * f), cy = (int)(ty + (sy - ty) * f * 0.7f) + (below ? -P : P);
                Block(cx - r, cy - r + 1, 2 * r, 2 * r - 2, edge); Block(cx - r + 1, cy - r, 2 * r - 2, 2 * r, edge);
                if (r > P) Block(cx - r + 2, cy - r + 2, 2 * r - 4, 2 * r - 4, paper);
            }
            int x = bx + pad, y = by + pad;
            foreach (var r in rows)
            {
                Text(x, y, r.Text, P, ink);
                if (r.Bar >= 0)
                {
                    int byy, bxx, ww;
                    if (r.Under) { bxx = x; byy = y + lineH + gap; ww = w; }
                    else { bxx = x + w - barW; byy = y + P; ww = barW; }
                    int bh2 = 3 * P;
                    Block(bxx, byy, ww, bh2, ink);
                    Block(bxx + 1, byy + 1, ww - 2, bh2 - 2, trough);
                    int fw = (int)((ww - 2) * Math.Max(0, Math.Min(1, r.Bar)));
                    if (fw > 0) Block(bxx + 1, byy + 1, fw, bh2 - 2, Canvas.Col(A, (int)((r.Col >> 16) & 255), (int)((r.Col >> 8) & 255), (int)(r.Col & 255)));
                    y += r.Under ? lineH + gap + 3 * P : lineH;
                }
                else y += lineH;
                y += gap;
            }
        }
    }
}
