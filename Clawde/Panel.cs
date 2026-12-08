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
        public RC EyeRect, PanelRect; public bool EyeShown, HoverEye, PanelShown;          // the spider's-eye toggle on the card: see what it's thinking
        int panelSlotT; int panelSlot;

        // a pixel of the panel, unless a window is over that spot
        // the card keeps out of the way: it fades out when the pointer isn't near it, and back in when it comes over
        float panelVis = 1; int panelTick = Environment.TickCount, panelNearTick = Environment.TickCount;
        void PPut(int x, int y, uint c)
        {
            if (panelVis < 0.999f)
            {
                if (panelVis <= 0.01f) return;
                uint f = (uint)(panelVis * 256);
                c = ((((c & 0x00FF00FFu) * f) >> 8) & 0x00FF00FFu) | ((((c >> 8) & 0x00FF00FFu) * f) & 0xFF00FF00u);
            }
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
            EyeShown = false; PanelShown = false;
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
            // the gauges, short-labelled, two to a line
            var cells = new List<Row>();
            cells.Add(new Row { Text = "HP", Bar = Health / 100f, Col = Health < 35 ? cBarLow : cBarHp });
            cells.Add(new Row { Text = "STA", Bar = Stamina / 100f, Col = cBarSt });
            cells.Add(new Row { Text = "FOOD", Bar = Energy / 100f, Col = Energy < 30 ? cBarLow : cBarFood });
            if (Silk >= 0) cells.Add(new Row { Text = "SILK", Bar = Silk / SilkCap, Col = Silk < SilkCap * 0.15f ? cBarLow : cBarWeb });
            if (Br != null && Br.MyWeb != null && Br.MyWeb.Complete) cells.Add(new Row { Text = "WEB", Bar = 1 - Br.MyWeb.Wear, Col = Br.MyWeb.Wear > 0.6f ? cBarLow : cBarWeb });
            if (Stage < AdultStage) cells.Add(new Row { Text = "GRO" + Stage, Bar = Math.Min(1, Growth), Col = cBarGrow });
            if (SacsLeft > 0) cells.Add(new Row { Text = "EGG", Bar = Math.Min(1, Gravid), Col = cBarEggs });
            cells.Add(new Row { Text = "TRU", Bar = Trust, Col = cBarTrust });
            if (ShowKnow && SiteWhy.Length > 0) rows.Add(new Row { Text = SiteWhy.ToUpperInvariant(), Bar = -1 });

            const int P = 2, W = 156, lineH = 5 * P, gap = 2 * P, pad = 4 * P;
            int cellRows = (cells.Count + 1) / 2;
            int h = pad + 5 * P + gap * 2;                                     // name line
            foreach (var r in rows) h += (r.Under && r.Bar >= 0 ? lineH + gap + 2 * P : lineH) + gap;
            h += cellRows * (lineH + gap) + pad - gap;
            int bx = mon.R - W - 20, by = mon.T + 20 + panelSlot * (h + 10);
            if (Debug) { var f = Path.Combine(Plat.DataDir, "panelxy.flag"); if (File.Exists(f)) try { var xy = File.ReadAllText(f).Split(' '); bx = int.Parse(xy[0]); by = int.Parse(xy[1]); } catch { } }
            bx -= bx % P; by -= by % P;
            PanelRect = new RC { L = bx, T = by, R = bx + W, B = by + h };
            {
                int now = Environment.TickCount; float pdt = Math.Min(0.1f, (now - panelTick) / 1000f); panelTick = now;
                bool near = cursor.X > bx - 30 && cursor.X < bx + W + 30 && cursor.Y > by - 30 && cursor.Y < by + h + 30;
                if (near) panelNearTick = now;
                bool want = near || now - panelNearTick < 2500;                         // lingers a moment after the pointer leaves
                panelVis = M.Clamp(panelVis + (want ? 6 : -1.5f) * pdt, 0, 1);
            }
            PanelShown = panelVis > 0.5f;
            if (panelVis <= 0.01f) { EyeShown = false; return; }

            panelCover.Clear();
            var me = PanelRect;
            foreach (var w in World.Wins)
                if (w.R.R > me.L && w.R.L < me.R && w.R.B > me.T && w.R.T < me.B) panelCover.Add(w.R);

            uint ink = Canvas.Col(255, 58, 40, 30), paper = Canvas.Col(225, 255, 251, 242), trough = Canvas.Col(230, 222, 210, 195),
                 accent = Canvas.Col(255, Rgb[0], Rgb[1], Rgb[2]), soft = Canvas.Col(255, 130, 112, 98);
            PBlock(bx + P, by, W - 2 * P, h, ink); PBlock(bx, by + P, W, h - 2 * P, ink);
            PBlock(bx + 2 * P, by + P, W - 4 * P, h - 2 * P, paper); PBlock(bx + P, by + 2 * P, W - 2 * P, h - 4 * P, paper);
            PBlock(bx + 2 * P, by + P, W - 4 * P, P, accent);                    // a stripe of the spider's colour

            int x = bx + pad, y = by + pad, iw = W - 2 * pad;
            // the spider's-eye button, top right of the card: four eyes, lit when the thinking view is on
            {
                int ex = bx + W - pad - 11 * P, ey = y;
                EyeRect = new RC { L = ex - 2 * P, T = ey - 2 * P, R = ex + 13 * P, B = ey + 9 * P }; EyeShown = panelVis > 0.5f;
                foreach (var r in panelCover) if (ex >= r.L && ex < r.R && ey >= r.T && ey < r.B) EyeShown = false;
                uint lit = ShowKnow ? Canvas.Col(255, 120, 230, 140) : Canvas.Col(255, 150, 140, 130), rim = HoverEye ? accent : ink;
                PBlock(ex - P, ey - P, 13 * P, 8 * P, rim); PBlock(ex, ey, 11 * P, 6 * P, Canvas.Col(255, 40, 30, 26));
                PBlock(ex + P, ey + 2 * P, 3 * P, 3 * P, lit); PBlock(ex + 7 * P, ey + 2 * P, 3 * P, 3 * P, lit);          // the big pair
                PBlock(ex + 4 * P + P / 2, ey + P, P + 1, P + 1, lit); PBlock(ex + 5 * P + P / 2, ey + P, P + 1, P + 1, lit); // the small ones
                if (ShowKnow) { PBlock(ex + 2 * P, ey + 3 * P, P, P, Canvas.Col(255, 255, 255, 255)); PBlock(ex + 8 * P, ey + 3 * P, P, P, Canvas.Col(255, 255, 255, 255)); }
                else PBlock(ex + P, ey + 3 * P, 9 * P, P, Canvas.Col(255, 40, 30, 26));                                    // eyes shut
            }
            // name and kind on one line
            PText(x, y, Name, P, ink);
            int nx = x + TextW(Name, P) + 2 * P, room = iw - 14 * P - (nx - x);
            string sp = SpeciesName(Species) + (Stage < AdultStage ? "" : " ADULT");
            while (sp.Length > 1 && TextW(sp, P) > room) sp = sp.Substring(0, sp.Length - 1);
            if (room > 4 * P) PText(nx, y, sp, P, soft);
            y += 5 * P + gap * 2;
            foreach (var r in rows)
            {
                string t = r.Text; while (t.Length > 1 && TextW(t, P) > iw) t = t.Substring(0, t.Length - 1);
                PText(x, y, t, P, r.Under ? ink : soft);
                if (r.Under && r.Bar >= 0)
                {
                    int byy = y + lineH + gap;
                    PBlock(x, byy, iw, 2 * P, trough);
                    int fw = (int)(iw * Math.Max(0, Math.Min(1, r.Bar))); if (fw > 0) PBlock(x, byy, fw, 2 * P, r.Col);
                    y += lineH + gap + 2 * P;
                }
                else y += lineH;
                y += gap;
            }
            int cw = (iw - 3 * P) / 2;
            for (int k = 0; k < cells.Count; k++)
            {
                var r = cells[k]; int cx = x + (k % 2) * (cw + 3 * P), cy = y + (k / 2) * (lineH + gap);
                PText(cx, cy, r.Text, P, ink);
                int lx = cx + 17 * P, bw = cw - 17 * P;
                PBlock(lx, cy + P, bw, 3 * P, ink);
                PBlock(lx + 1, cy + P + 1, bw - 2, 3 * P - 2, trough);
                int fw = (int)((bw - 2) * Math.Max(0, Math.Min(1, r.Bar)));
                if (fw > 0) PBlock(lx + 1, cy + P + 1, fw, 3 * P - 2, r.Col);
            }
        }
    }
}
