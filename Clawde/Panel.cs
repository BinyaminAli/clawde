// The status card: a little pixel panel in the top right of the main screen, drawn on the same layer as the
// spider, as if it were part of the wallpaper. Any window over it hides it (it's behind everything), so it
// only shows on a clear desktop. Several Clawdes stack their cards down the right-hand edge.

using System;
using System.Collections.Generic;
using System.IO;
using SpiderShared;

namespace DeskSpider
{
    partial class Game
    {
        static string NoPanelFlag { get { return Path.Combine(Plat.DataDir, "nopanel.flag"); } }
        public bool ShowPanel = !File.Exists(NoPanelFlag);
        public void SetStatusPanel(bool on)
        {
            if (on != ShowPanel) try { if (on) File.Delete(NoPanelFlag); else File.WriteAllText(NoPanelFlag, ""); } catch { }
            ShowPanel = on;
        }

        static readonly uint cBarHp = Canvas.Col(255, 214, 96, 84), cBarSt = Canvas.Col(255, 120, 175, 225);
        readonly List<RC> panelCover = new List<RC>();
        int panelSlotT; int panelSlot;

        // a pixel of the panel, unless a window is over that spot
        void PPut(int x, int y, uint c)
        {
            for (int i = 0; i < panelCover.Count; i++) { var r = panelCover[i]; if (x >= r.L && x < r.R && y >= r.T && y < r.B) return; }
            Cv.Put(x, y, c);
        }
        void PBlock(int x, int y, int w, int h, uint c) { for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) PPut(x + i, y + j, c); }
        void PText(int x, int y, string s, int P, uint ink)
        {
            foreach (char ch0 in s)
            {
                char ch = char.ToUpperInvariant(ch0); int[] g;
                if (font.TryGetValue(ch, out g) || font.TryGetValue('?', out g))
                    for (int row = 0; row < 5; row++) for (int col = 0; col < 3; col++)
                        if ((g[row] & (4 >> col)) != 0) PBlock(x + col * P, y + row * P, P, P, ink);
                x += 4 * P;
            }
        }

        void DrawPanel()
        {
            if (!ShowPanel || Sp == null || World.Mons.Count == 0) return;
            RC mon = World.Mons[0]; foreach (var m in World.Mons) if (m.L == 0 && m.T == 0) mon = m;

            // which card am I, among the Clawdes on this desktop (re-checked now and then)
            if (--panelSlotT <= 0)
            {
                panelSlotT = 60; panelSlot = 0;
                if (Online) foreach (var r in Rivals.Values) if (r.Id < MyId && r.Impl != null && r.Impl.Contains("clawde")) panelSlot++;
            }

            // what it's doing, and how far along
            var rows = new List<Row>();
            float p = -1; try { if (actFn != null) p = actFn(); } catch { p = -1; }
            bool busy = p >= 0 && p <= 1.05f && actLabel != null;
            rows.Add(new Row { Text = (busy ? actLabel : Doing()).ToUpperInvariant(), Bar = busy ? Math.Min(1, p) : -1, Col = cBarAct, Under = true });
            string mood = Br != null && Br.Mood != null ? Br.Mood.ToUpperInvariant() : "";
            if (TopDrive != null && DriveWords(TopDrive) != null) mood = DriveWords(TopDrive);
            else if (WeatherMood != null) mood = "FEELS " + WeatherMood.ToUpperInvariant();
            if (mood.Length > 0) rows.Add(new Row { Text = mood, Bar = -1 });
            rows.Add(new Row { Text = "HEALTH", Bar = Health / 100f, Col = Health < 35 ? cBarLow : cBarHp });
            rows.Add(new Row { Text = "STAMINA", Bar = Stamina / 100f, Col = cBarSt });
            rows.Add(new Row { Text = "FOOD", Bar = Energy / 100f, Col = Energy < 30 ? cBarLow : cBarFood });
            if (Silk >= 0) rows.Add(new Row { Text = "SILK", Bar = Silk / SilkCap, Col = Silk < SilkCap * 0.15f ? cBarLow : cBarWeb });
            if (ShowKnow && SiteWhy.Length > 0) rows.Add(new Row { Text = SiteWhy.ToUpperInvariant(), Bar = -1 });
            if (Stage < AdultStage) rows.Add(new Row { Text = "GROW " + Stage + "/5", Bar = Math.Min(1, Growth), Col = cBarGrow });
            if (SacsLeft > 0) rows.Add(new Row { Text = "EGGS", Bar = Math.Min(1, Gravid), Col = cBarEggs });
            if (Br != null && Br.MyWeb != null && Br.MyWeb.Complete) rows.Add(new Row { Text = "WEB", Bar = 1 - Br.MyWeb.Wear, Col = Br.MyWeb.Wear > 0.6f ? cBarLow : cBarWeb });
            rows.Add(new Row { Text = "TRUST", Bar = Trust, Col = cBarTrust });

            const int P = 2, W = 176, barW = 84, lineH = 5 * P, gap = 3 * P, pad = 5 * P;
            int h = pad + 7 * P + gap + 5 * P + gap * 2;                      // name, species
            foreach (var r in rows) h += (r.Under && r.Bar >= 0 ? lineH + gap + 3 * P : lineH) + gap;
            h += pad - gap;
            int bx = mon.R - W - 20, by = mon.T + 20 + panelSlot * (h + 12);
            if (Debug) { var f = Path.Combine(Plat.DataDir, "panelxy.flag"); if (File.Exists(f)) try { var xy = File.ReadAllText(f).Split(' '); bx = int.Parse(xy[0]); by = int.Parse(xy[1]); } catch { } }
            bx -= bx % P; by -= by % P;

            panelCover.Clear();
            var me = new RC { L = bx, T = by, R = bx + W, B = by + h };
            foreach (var w in World.Wins)
                if (w.R.R > me.L && w.R.L < me.R && w.R.B > me.T && w.R.T < me.B) panelCover.Add(w.R);

            uint ink = Canvas.Col(255, 58, 40, 30), paper = Canvas.Col(225, 255, 251, 242), trough = Canvas.Col(230, 222, 210, 195),
                 accent = Canvas.Col(255, Rgb[0], Rgb[1], Rgb[2]), soft = Canvas.Col(255, 130, 112, 98);
            PBlock(bx + P, by, W - 2 * P, h, ink); PBlock(bx, by + P, W, h - 2 * P, ink);
            PBlock(bx + 2 * P, by + P, W - 4 * P, h - 2 * P, paper); PBlock(bx + P, by + 2 * P, W - 2 * P, h - 4 * P, paper);
            PBlock(bx + 2 * P, by + P, W - 4 * P, 2 * P, accent);                // a stripe of the spider's colour

            int x = bx + pad, y = by + pad + P, iw = W - 2 * pad;
            // the name, a size up
            PText(x, y, Name, P + 1, ink); y += 5 * (P + 1) + gap;
            string sp = SpeciesName(Species) + (Stage < AdultStage ? "" : " - ADULT") + (Season.Length > 0 ? " - " + Season : "");
            if (TextW(sp, P) > iw) sp = SpeciesName(Species);
            PText(x, y, sp, P, soft); y += 5 * P + gap * 2;
            foreach (var r in rows)
            {
                string t = r.Text; while (t.Length > 1 && TextW(t, P) > (r.Under || r.Bar < 0 ? iw : iw - barW - 2 * P)) t = t.Substring(0, t.Length - 1);
                PText(x, y, t, P, ink);
                if (r.Bar >= 0)
                {
                    int bxx, byy, ww;
                    if (r.Under) { bxx = x; byy = y + lineH + gap; ww = iw; } else { bxx = x + iw - barW; byy = y + P; ww = barW; }
                    PBlock(bxx, byy, ww, 3 * P, ink);
                    PBlock(bxx + 1, byy + 1, ww - 2, 3 * P - 2, trough);
                    int fw = (int)((ww - 2) * Math.Max(0, Math.Min(1, r.Bar)));
                    if (fw > 0) PBlock(bxx + 1, byy + 1, fw, 3 * P - 2, r.Col);
                    y += r.Under ? lineH + gap + 3 * P : lineH;
                }
                else y += lineH;
                y += gap;
            }
        }
    }
}
