#if !MAC
// Launch splash: a small dark card where an orb web spins itself (frame, radials, then the spiral) with the spider
// dropping to the hub, beside the name. Fades in, plays for about three seconds while the game starts, fades out.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

namespace DeskSpider
{
    class Splash : Form
    {
        readonly Timer timer = new Timer();
        DateTime t0 = DateTime.MinValue;   // the clock starts at the first frame actually shown
        readonly Color accent;
        readonly float k;                 // DPI scale
        readonly string build;
        const float Total = 3.2f;
        public static volatile bool Hold;            // the updater keeps the card up while it works
        public static volatile string Status;        // and says what it is doing

        public Splash(int[] rgb)
        {
            accent = Color.FromArgb(rgb[0], rgb[1], rgb[2]);
            using (var g = CreateGraphics()) k = g.DpiX / 96f;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size((int)(510 * k), (int)(270 * k));
            BackColor = Color.FromArgb(20, 17, 15);
            DoubleBuffered = true; Opacity = 0;
            var wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.X + (wa.Width - ClientSize.Width) / 2, wa.Y + (wa.Height - ClientSize.Height) / 2);
            try { build = File.GetLastWriteTime(Application.ExecutablePath).ToString("d MMM yyyy"); } catch { build = ""; }
            var path = new GraphicsPath(); float r = 18 * k, w = ClientSize.Width, h = ClientSize.Height;
            path.AddArc(0, 0, r * 2, r * 2, 180, 90); path.AddArc(w - r * 2, 0, r * 2, r * 2, 270, 90);
            path.AddArc(w - r * 2, h - r * 2, r * 2, r * 2, 0, 90); path.AddArc(0, h - r * 2, r * 2, r * 2, 90, 90); path.CloseFigure();
            Region = new Region(path);
            timer.Interval = 16;
            timer.Tick += delegate
            {
                float t = T;
                if (Hold && t > Total - 0.5f) { t0 = DateTime.Now.AddSeconds(-(Total - 0.5f)); t = Total - 0.5f; }
                Opacity = t < 0.3f ? t / 0.3f : t > Total - 0.45f ? Math.Max(0, (Total - t) / 0.45f) : 1;
                if (t >= Total) { timer.Stop(); Close(); return; }
                SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0013);   // stay above the desktop overlay, without taking focus
                Invalidate();
            };
            timer.Start();
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        protected override bool ShowWithoutActivation { get { return true; } }

        float T { get { if (t0 == DateTime.MinValue) t0 = DateTime.Now; return (float)(DateTime.Now - t0).TotalSeconds; } }
        static float Ease(float x) { x = Math.Max(0, Math.Min(1, x)); return x * x * (3 - 2 * x); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float t = T, w = ClientSize.Width, h = ClientSize.Height;
            using (var bg = new LinearGradientBrush(new RectangleF(0, 0, w, h), Color.FromArgb(30, 25, 22), Color.FromArgb(14, 12, 11), 60f)) g.FillRectangle(bg, 0, 0, w, h);

            // ---- the web
            PointF c = new PointF(140 * k, 140 * k); float R = 100 * k;
            int nR = 16;
            float frameP = Ease(t / 0.35f), radP = Ease((t - 0.25f) / 0.6f), spiralP = Ease((t - 0.75f) / 1.2f);
            using (var silk = new Pen(Color.FromArgb(150, 225, 232, 238), 1f * k))
            using (var faint = new Pen(Color.FromArgb(90, 225, 232, 238), 1f * k))
            {
                // anchor threads out to the card edges
                g.DrawLine(faint, c.X, c.Y - R * frameP, c.X, 0);
                for (int i = 0; i < nR; i++)
                {
                    double a = i * Math.PI * 2 / nR - Math.PI / 2;
                    float rr = R * (0.92f + 0.08f * (float)Math.Cos(i * 2.1));
                    float len = rr * Ease(radP * nR - i * 0.55f);
                    if (len > 0.5f) g.DrawLine(silk, c.X, c.Y, c.X + (float)Math.Cos(a) * len, c.Y + (float)Math.Sin(a) * len);
                }
                // capture spiral, laid from the outside in, as a real orb weaver does
                int turns = 11, steps = turns * nR; int shown = (int)(steps * spiralP);
                PointF? prev = null;
                for (int s = 0; s < shown; s++)
                {
                    float f = s / (float)steps; double a = s * Math.PI * 2 / nR - Math.PI / 2;
                    float rr = R * (0.9f - 0.68f * f);
                    var p = new PointF(c.X + (float)Math.Cos(a) * rr, c.Y + (float)Math.Sin(a) * rr);
                    if (prev != null) g.DrawLine(faint, prev.Value, p);
                    prev = p;
                }
            }

            // ---- the spider: drops down its dragline to the hub, then settles
            float drop = Ease((t - 0.1f) / 0.7f);
            PointF sp = new PointF(c.X, -20 * k + (c.Y + 20 * k) * drop);
            using (var line = new Pen(Color.FromArgb(120, 225, 232, 238), 1f * k)) g.DrawLine(line, c.X, 0, sp.X, sp.Y);
            DrawSpider(g, sp, 1.25f * k, t);

            // ---- the name
            float tx = 268 * k, ty = 82 * k, ta = Ease((t - 0.35f) / 0.5f);
            using (var f1 = new Font("Segoe UI Semibold", 30f, FontStyle.Regular, GraphicsUnit.Point))
            using (var f2 = new Font("Segoe UI", 10.5f, FontStyle.Regular, GraphicsUnit.Point))
            using (var f3 = new Font("Segoe UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point))
            using (var b1 = new SolidBrush(Color.FromArgb((int)(255 * ta), accent)))
            using (var b2 = new SolidBrush(Color.FromArgb((int)(200 * ta), 214, 206, 198)))
            using (var b3 = new SolidBrush(Color.FromArgb((int)(130 * ta), 190, 182, 174)))
            {
                g.DrawString("Clawde", f1, b1, tx - 4 * k, ty);
                g.DrawString("a spider that lives on your desktop", f2, b2, tx, ty + 56 * k);
                int dots = (int)(t * 3) % 4;
                g.DrawString(StatusText(t) + new string('.', dots), f3, b3, tx, ty + 96 * k);
                if (build != "") g.DrawString("build " + build, f3, b3, tx, h - 30 * k);
            }
            // thin progress thread along the bottom
            using (var pb = new Pen(Color.FromArgb(160, accent), 2f * k)) g.DrawLine(pb, 0, h - 2 * k, w * (Hold ? (float)(0.5 + 0.4 * Math.Sin((DateTime.Now - DateTime.Today).TotalSeconds * 2)) : Math.Min(1, t / (Total - 0.4f))), h - 2 * k);
        }

        static string StatusText(float t)
        {
            var s = Status; if (s != null) return s;
            return t < 0.8f ? "finding a corner" : t < 1.7f ? "spinning the web" : t < 2.5f ? "waiting for flies" : "off it goes";
        }

        void DrawSpider(Graphics g, PointF p, float s, float t)
        {
            using (var leg = new Pen(Color.FromArgb(235, accent), 1.6f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var body = new SolidBrush(accent))
            using (var dark = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
            {
                for (int side = -1; side <= 1; side += 2)
                    for (int i = 0; i < 4; i++)
                    {
                        float wig = (float)Math.Sin(t * 6 + i * 1.3 + side) * 0.06f;
                        double a = side > 0 ? (-0.9 + i * 0.55 + wig) : (Math.PI + 0.9 - i * 0.55 - wig);
                        float l1 = (i == 0 || i == 3 ? 11 : 9) * s, l2 = (i == 0 ? 13 : i == 3 ? 12 : 9) * s;
                        var hip = new PointF(p.X, p.Y + (i - 1.5f) * 1.6f * s);
                        var knee = new PointF(hip.X + (float)Math.Cos(a) * l1, hip.Y + (float)Math.Sin(a) * l1 - 5 * s);
                        double a2 = a + (side > 0 ? 0.9 : -0.9) * (i < 2 ? -1 : 1);
                        var tip = new PointF(knee.X + (float)Math.Cos(a2) * l2, knee.Y + (float)Math.Sin(a2) * l2 + 4 * s);
                        g.DrawLines(leg, new[] { hip, knee, tip });
                    }
                g.FillEllipse(body, p.X - 4.2f * s, p.Y - 8.5f * s, 8.4f * s, 8f * s);          // cephalothorax
                g.FillEllipse(body, p.X - 7f * s, p.Y - 1.5f * s, 14f * s, 15f * s);          // abdomen
                g.FillEllipse(dark, p.X - 2.5f * s, p.Y + 3f * s, 5f * s, 6f * s);            // folium marking
            }
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80; return cp; }   // WS_EX_TOOLWINDOW: no alt-tab entry
        }
    }
}

#endif
