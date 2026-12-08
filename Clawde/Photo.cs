// Photo: saves a picture of the spider's current web (and the spider on it) to Pictures\Clawde as a PNG,
// drawn large and smooth on a dark background, like a web caught by a torch at night.
using System;
using System.IO;
#if !MAC
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
#endif
using SpiderShared;

namespace DeskSpider
{
    partial class Game
    {
#if !MAC
        public void SaveWebPhoto() { SaveWebPhoto(false); }
        public void SaveWebPhoto(bool auto, Web web = null)
        {
            var w = web ?? Br.MyWeb ?? Br.BuildingWeb;
            if (w == null) { if (!auto) Notify("No web to photograph right now."); return; }
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue; int n = 0;
            foreach (var s in w.Springs)
            {
                if (!s.Active) continue; n++;
                foreach (var p in new V2[] { s.A.P, s.B.P }) { x0 = Math.Min(x0, p.X); y0 = Math.Min(y0, p.Y); x1 = Math.Max(x1, p.X); y1 = Math.Max(y1, p.Y); }
            }
            if (n == 0) { if (!auto) Notify("No web to photograph right now."); return; }
            const float pad = 40;
            float k = M.Clamp(1400f / Math.Max(x1 - x0, y1 - y0), 2f, 6f);       // big enough to look good as a wallpaper crop
            int W = (int)((x1 - x0 + 2 * pad) * k), H = (int)((y1 - y0 + 2 * pad) * k);
            Func<V2, PointF> P = v => new PointF((v.X - x0 + pad) * k, (v.Y - y0 + pad) * k);
            try
            {
                using (var bmp = new Bitmap(W, H))
                using (var gr = Graphics.FromImage(bmp))
                {
                    gr.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var b = new LinearGradientBrush(new Rectangle(0, 0, W, H), Color.FromArgb(18, 20, 28), Color.FromArgb(6, 6, 9), 90f)) gr.FillRectangle(b, 0, 0, W, H);
                    if (w.Hub != null)
                    {
                        // a soft pool of torchlight around the hub
                        var h = P(w.Hub.P); float r = Math.Max(W, H) * 0.45f;
                        using (var path = new GraphicsPath())
                        {
                            path.AddEllipse(h.X - r, h.Y - r, 2 * r, 2 * r);
                            using (var glow = new PathGradientBrush(path) { CenterColor = Color.FromArgb(34, 255, 236, 210), SurroundColors = new[] { Color.FromArgb(0, 255, 236, 210) }, CenterPoint = h })
                                gr.FillPath(glow, path);
                        }
                    }
                    foreach (var s in w.Springs)
                    {
                        if (!s.Active || s.Kind == 3) continue;
                        int a = s.Kind == 2 ? (int)(200 - 90 * w.Wear) : s.Kind == 1 ? 230 : 210;
                        float th = (s.Kind == 2 ? 0.55f : s.Kind == 1 ? 0.8f : 1f) * k * 0.55f;
                        int grey = s.Kind == 2 ? (int)(240 - 50 * w.Wear) : 240;
                        using (var pen = new Pen(Color.FromArgb(a, grey, grey, Math.Min(255, grey + 8)), th)) gr.DrawLine(pen, P(s.A.P), P(s.B.P));
                        if (s.Kind == 2 && s.Wet > 0.04f)
                            using (var dew = new SolidBrush(Color.FromArgb(220, 220, 235, 255)))
                                for (float u = 0.15f; u < 1; u += 0.22f) { var q = P(V2.Lerp(s.A.P, s.B.P, u)); float rr = 0.5f * k * (0.6f + s.Wet); gr.FillEllipse(dew, q.X - rr, q.Y - rr, 2 * rr, 2 * rr); }
                    }
                    // wrapped prey and the spider herself
                    foreach (var f in Flies)
                        if (!f.Dead && f.Sp != null && f.Sp.W == w)
                            using (var pb = new SolidBrush(f.Wrapped ? Color.FromArgb(235, 235, 240) : Color.FromArgb(40, 40, 40))) { var q = P(f.P); float rr = 2.2f * k; gr.FillEllipse(pb, q.X - rr, q.Y - rr * 0.8f, 2 * rr, 1.6f * rr); }
                    if (Sp.Pos.X > x0 - 10 && Sp.Pos.X < x1 + 10 && Sp.Pos.Y > y0 - 10 && Sp.Pos.Y < y1 + 10)
                    {
                        // head down at the hub, the way orb weavers sit: four legs a side, front pairs reaching forward
                        var c = Color.FromArgb(Rgb[0], Rgb[1], Rgb[2]);
                        var q = P(Sp.Pos); float b = 3.2f * BodyScale * k;
                        using (var lp = new Pen(c, Math.Max(1.5f, k * 0.45f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                            for (int side = -1; side <= 1; side += 2)
                                for (int i = 0; i < 4; i++)
                                {
                                    double a = (-55 + 37 * i) * Math.PI / 180;
                                    float lx = (float)Math.Sin(a + 0.9) * side, ly = (float)Math.Cos(a + 0.9);
                                    float reach = (i == 0 || i == 3 ? 4.2f : 3.3f) * b;
                                    var hip = new PointF(q.X + side * b * 0.4f, q.Y - b * 0.2f);
                                    var knee = new PointF(hip.X + lx * reach * 0.5f + side * b * 0.6f, hip.Y + ly * reach * 0.5f - b * 0.5f);
                                    var foot = new PointF(hip.X + lx * reach, hip.Y + ly * reach);
                                    gr.DrawLines(lp, new[] { hip, knee, foot });
                                }
                        using (var bb = new SolidBrush(c))
                        {
                            gr.FillEllipse(bb, q.X - b * 0.75f, q.Y - b * 1.1f, b * 1.5f, b * 1.3f);
                            gr.FillEllipse(bb, q.X - b * 1.1f, q.Y + b * 0.05f, b * 2.2f, b * 2.6f);
                        }
                    }
                    using (var font = new Font("Segoe UI", Math.Max(9, 3.2f * k)))
                    using (var tb = new SolidBrush(Color.FromArgb(110, 236, 226, 214)))
                        gr.DrawString(Name + "  ·  " + DateTime.Now.ToString("d MMM yyyy HH:mm") + "  ·  " + (w.Advanced ? "orb" : "legacy") + " web, " + n + " strands", font, tb, 3 * k, H - 9 * k);
                    string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Clawde");
                    if (auto) dir = Path.Combine(dir, "Best webs");
                    Directory.CreateDirectory(dir);
                    string file = Path.Combine(dir, Safe(Name) + "_web_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png");
                    bmp.Save(file, ImageFormat.Png);
                    M.Log("photo saved: " + file);
                    if (auto) { Journal.Note("built its best web yet (" + n + " strands): photo in Pictures\\Clawde\\Best webs"); return; }
                    Journal.Note("had its web photographed");
                    NotifyAction("Saved a photo of the web to Pictures\\Clawde. Click to open it.", delegate { try { Process.Start(new ProcessStartInfo(file) { UseShellExecute = true }); } catch { } });
                }
            }
            catch (Exception e) { M.Log("photo failed: " + e.Message); if (!auto) Notify("Couldn't save the photo: " + e.Message); }
        }
#endif
    }
}
