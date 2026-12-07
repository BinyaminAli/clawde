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
            { "pluck", "testing the lines" }, { "patrol", "patrolling" }, { "groom", "cleaning up" },
            { "decorate", "decorating!" }, { "drink", "sip sip" }, { "hunt", "food!" }, { "wander", "exploring" },
            { "day-retreat", "too bright. nap" }, { "survey", "nice spot?" }, { "build-frame", "building a web" },
            { "build-radials", "laying spokes" }, { "build-spiral", "sticky spiral" }, { "repair", "fixing that" },
            { "investigate", "what's that?" }, { "stalk", "a fly... shh" }, { "creep", "shhh..." }, { "pounce", "got you!" },
            { "feed", "nom nom" }, { "premoult", "feeling tight" }, { "moult", "shedding my skin" }, { "harden", "new skin!" },
            { "egg-site", "need a safe spot" }, { "spin-sac", "laying eggs" }, { "guard", "guarding my eggs" },
            { "tend-sac", "more silk for the sac" }, { "greet", "hello, hand" }, { "clear-site", "tidying old silk" },
            { "cleanup", "eating loose silk" }, { "takedown", "time for a new web" },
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

        void DrawThought()
        {
            if (!ShowThoughts || thought == null || Sp == null) return;
            float a = Math.Min(1, thoughtT / 0.15f) * Math.Min(1, (thoughtDur - thoughtT) / 0.4f);
            if (a <= 0.02f) return;
            int A = (int)(255 * a);
            uint ink = Canvas.Col(A, 58, 40, 30), paper = Canvas.Col((int)(A * 0.94f), 255, 251, 242), edge = Canvas.Col(A, 58, 40, 30);
            const int P = 2;                                   // screen pixels per font pixel
            int tw = thought.Length * 4 * P - P, th = 5 * P, pad = 3 * P;
            int bw = tw + pad * 2, bh = th + pad * 2;
            // place it above the spider, or below when it is hugging the top of the screen
            if (World.Mons.Count == 0) return;
            RC mon = World.Mons[0];
            foreach (var m in World.Mons) if (m.Contains((int)Sp.Pos.X, (int)Sp.Pos.Y)) mon = m;
            float lift = 26 * Sp.S + 14;
            bool below = Sp.Pos.Y - lift - bh < mon.T + 4;
            int bx = (int)Sp.Pos.X - bw / 2, by = below ? (int)(Sp.Pos.Y + lift - 6) : (int)(Sp.Pos.Y - lift - bh);
            bx = Math.Max(mon.L + 4, Math.Min(mon.R - bw - 4, bx));
            bx -= bx % P; by -= by % P;                       // snap to the pixel grid for a crisp look
            // cloud body: a rectangle with notched (pixel-rounded) corners and a 2px outline
            Block(bx + P, by, bw - 2 * P, bh, edge);
            Block(bx, by + P, bw, bh - 2 * P, edge);
            Block(bx + 2 * P, by + P, bw - 4 * P, bh - 2 * P, paper);
            Block(bx + P, by + 2 * P, bw - 2 * P, bh - 4 * P, paper);
            // the trail of little bubbles down to its head
            int sx = (int)Sp.Pos.X, sy = (int)Sp.Pos.Y;
            int tx = Math.Max(bx + 3 * P, Math.Min(bx + bw - 4 * P, sx)), ty = below ? by : by + bh;
            for (int k = 0; k < 2; k++)
            {
                float f = (k + 1) / 3f; int r = k == 0 ? 3 * P / 2 + 1 : P;
                int cx = (int)(tx + (sx - tx) * f), cy = (int)(ty + (sy - ty) * f * 0.7f) + (below ? -P : P);
                Block(cx - r, cy - r + 1, 2 * r, 2 * r - 2, edge); Block(cx - r + 1, cy - r, 2 * r - 2, 2 * r, edge);
                if (r > P) Block(cx - r + 2, cy - r + 2, 2 * r - 4, 2 * r - 4, paper);
            }
            // the words
            int x = bx + pad, y = by + pad;
            foreach (char ch in thought)
            {
                int[] g; if (!font.TryGetValue(ch, out g)) g = font['?'];
                for (int row = 0; row < 5; row++)
                    for (int col = 0; col < 3; col++)
                        if ((g[row] & (4 >> col)) != 0) Block(x + col * P, y + row * P, P, P, ink);
                x += 4 * P;
            }
        }
    }
}
