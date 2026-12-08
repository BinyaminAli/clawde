#if !MAC
// Launch splash: a small dark card with the spider's own species doing its thing beside the name. An orb weaver's
// web spins itself (radials, then the spiral) and it drops to the hub; a house spider's sheet web spreads from its
// funnel and it dashes out and stops dead; a daddy long-legs hangs in a loose tangle and whirls; a jumping spider
// hops along a ledge on its safety line. Fades in, plays for about three seconds while the game starts, fades out.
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

        readonly string species;

        public Splash(int[] rgb, string species)
        {
            this.species = species ?? "orb";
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

            if (species == "cobweb") HouseScene(g, t);
            else if (species == "cellar") CellarScene(g, t);
            else if (species == "jumper") JumperScene(g, t);
            else OrbScene(g, t);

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

        void OrbScene(Graphics g, float t)
        {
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
        }

        string StatusText(float t)
        {
            var s = Status; if (s != null) return s;
            if (species == "jumper") return t < 0.9f ? "looking around" : t < 1.8f ? "lining up a jump" : t < 2.5f ? "hop, hop" : "off it goes";
            if (species == "cobweb") return t < 0.8f ? "finding a dark corner" : t < 1.7f ? "spreading the sheet" : t < 2.5f ? "waiting in the funnel" : "off it goes";
            if (species == "cellar") return t < 0.8f ? "finding a quiet corner" : t < 1.7f ? "stringing a tangle" : t < 2.5f ? "hanging about" : "off it goes";
            return t < 0.8f ? "finding a corner" : t < 1.7f ? "spinning the web" : t < 2.5f ? "waiting for flies" : "off it goes";
        }

        // ---------------- house spider: a dense sheet spreading from a funnel in the corner; it dashes out and stops dead
        void HouseScene(Graphics g, float t)
        {
            var rng = new Random(11);
            PointF mouth = new PointF(48 * k, 112 * k);
            float sheetP = Ease((t - 0.15f) / 1.5f);
            using (var silk = new Pen(Color.FromArgb(120, 225, 232, 238), 1f * k))
            using (var faint = new Pen(Color.FromArgb(70, 225, 232, 238), 1f * k))
            {
                // the funnel: a tube of silk narrowing into the corner
                for (int i = 0; i < 7; i++)
                {
                    float f = i / 6f;
                    g.DrawLine(faint, 8 * k, (60 + 14 * f) * k, mouth.X, mouth.Y - (22 - 44 * f) * k);
                }
                g.DrawEllipse(silk, mouth.X - 6 * k, mouth.Y - 22 * k, 12 * k, 44 * k);
                // the sheet: a flat mat of criss-crossing silk, seen from above, spreading outwards from the funnel
                int n = 90, shown = (int)(n * sheetP);
                for (int i = 0; i < n; i++)
                {
                    double a1 = rng.NextDouble() * Math.PI * 2, a2 = rng.NextDouble() * Math.PI * 2;
                    float r1 = (float)Math.Sqrt(rng.NextDouble()), r2 = (float)Math.Sqrt(rng.NextDouble());
                    if (i >= shown) continue;
                    var p1 = new PointF(150 * k + (float)Math.Cos(a1) * r1 * 105 * k, 150 * k + (float)Math.Sin(a1) * r1 * 60 * k);
                    var p2 = new PointF(150 * k + (float)Math.Cos(a2) * r2 * 105 * k, 150 * k + (float)Math.Sin(a2) * r2 * 60 * k);
                    g.DrawLine(i % 3 == 0 ? silk : faint, p1, p2);
                }
                // scaffold threads up to the card edges
                for (int i = 0; i < 5; i++) { float x = (70 + 40 * i) * k; g.DrawLine(faint, x, 0, x + 10 * k, (110 + 20 * (i % 2)) * k * Math.Min(1, sheetP * 2)); }
            }
            // waits in the funnel mouth, then a dash across the sheet and a dead stop, then a few steps back
            float dash = Ease((t - 1.55f) / 0.35f), back = Ease((t - 2.4f) / 0.6f);
            var from = new PointF(mouth.X + 12 * k, mouth.Y); var to = new PointF(170 * k, 150 * k);
            float u = dash - 0.25f * back;
            var p = new PointF(from.X + (to.X - from.X) * u, from.Y + (to.Y - from.Y) * u);
            float run = t > 1.55f && t < 1.9f ? 1 : 0;
            DrawHouse(g, p, 1.05f * k, t, run);
        }

        // ---------------- daddy long-legs: a loose tangle from the ceiling, hanging upside down in it; then it whirls
        void CellarScene(Graphics g, float t)
        {
            var rng = new Random(5);
            float tp = Ease((t - 0.1f) / 1.4f);
            using (var silk = new Pen(Color.FromArgb(110, 225, 232, 238), 1f * k))
            {
                int n = 26, shown = (int)(n * tp);
                for (int i = 0; i < n; i++)
                {
                    var p1 = new PointF((float)(20 + rng.NextDouble() * 220) * k, (float)(rng.NextDouble() < 0.4 ? 0 : rng.NextDouble() * 170) * k);
                    var p2 = new PointF((float)(20 + rng.NextDouble() * 220) * k, (float)(40 + rng.NextDouble() * 170) * k);
                    if (i < shown) g.DrawLine(silk, p1, p2);
                }
            }
            // drops in on a thread, then hangs; at the end it spins on the spot (the whirl it uses to blur itself)
            float drop = Ease((t - 0.3f) / 0.8f);
            var c = new PointF(140 * k, -30 * k + 160 * k * drop);
            float whirl = Ease((t - 2.0f) / 0.3f) * (1 - Ease((t - 2.7f) / 0.3f));
            var p = new PointF(c.X + (float)Math.Cos(t * 22) * 7 * k * whirl, c.Y + (float)Math.Sin(t * 22) * 7 * k * whirl);
            using (var line = new Pen(Color.FromArgb(110, 225, 232, 238), 1f * k)) g.DrawLine(line, c.X, 0, p.X, p.Y);
            DrawCellar(g, p, 1.1f * k, t);
        }

        // ---------------- jumping spider: no web; hops along a ledge in arcs, trailing its safety line
        void JumperScene(Graphics g, float t)
        {
            float ledge = 205 * k;
            using (var edge = new Pen(Color.FromArgb(90, 214, 206, 198), 2f * k)) g.DrawLine(edge, 10 * k, ledge, 255 * k, ledge);
            // three hops, each a crouch then an arc; the dragline is tacked down at each landing
            float[] xs = { 40, 95, 160, 220 };
            float x = xs[0] * k, y = ledge - 9 * k; int hop = -1; float lift = 0;
            for (int i = 0; i < 3; i++)
            {
                float t0 = 0.6f + i * 0.65f, u = (t - t0) / 0.32f;
                if (u >= 1) { x = xs[i + 1] * k; hop = i; continue; }
                if (u > 0) { x = (xs[i] + (xs[i + 1] - xs[i]) * u) * k; lift = (float)Math.Sin(Math.PI * u) * 38 * k; hop = i; }
                break;
            }
            y -= lift;
            using (var line = new Pen(Color.FromArgb(120, 225, 232, 238), 1f * k))
            {
                float ax = xs[0] * k;
                for (int i = 0; i <= hop && i < 3; i++) { float bx = Math.Min(xs[i + 1] * k, x); if (bx > ax) g.DrawLine(line, ax, ledge - 2 * k, bx, i == hop ? y : ledge - 2 * k); ax = xs[i + 1] * k; }
            }
            DrawJumper(g, new PointF(x, y), 1.25f * k, t, lift > 1);
        }

        // legs seen from above: four a side, each a hip-knee-foot polyline
        void Legs(Graphics g, PointF p, float s, float t, float l1, float l2, float spread, float width, bool hair, float wiggle, Color col)
        {
            using (var leg = new Pen(col, width * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var hp = new Pen(Color.FromArgb(160, col), 0.8f * s))
                for (int side = -1; side <= 1; side += 2)
                    for (int i = 0; i < 4; i++)
                    {
                        float wig = (float)Math.Sin(t * 6 * wiggle + i * 1.3 + side) * 0.06f * wiggle;
                        double a = side > 0 ? (-0.9 * spread + i * 0.55 * spread + wig) : (Math.PI + 0.9 * spread - i * 0.55 * spread - wig);
                        float L1 = (i == 0 || i == 3 ? 1.1f : 0.9f) * l1 * s, L2 = (i == 0 ? 1.1f : i == 3 ? 1f : 0.8f) * l2 * s;
                        var hip = new PointF(p.X, p.Y + (i - 1.5f) * 1.6f * s);
                        var knee = new PointF(hip.X + (float)Math.Cos(a) * L1, hip.Y + (float)Math.Sin(a) * L1 - 5 * s);
                        double a2 = a + (side > 0 ? 0.9 : -0.9) * (i < 2 ? -1 : 1);
                        var tip = new PointF(knee.X + (float)Math.Cos(a2) * L2, knee.Y + (float)Math.Sin(a2) * L2 + 4 * s);
                        g.DrawLines(leg, new[] { hip, knee, tip });
                        if (hair)
                            for (int h = 1; h < 5; h++)
                            {
                                float f = h / 5f; var q = new PointF(knee.X + (tip.X - knee.X) * f, knee.Y + (tip.Y - knee.Y) * f);
                                float dx = tip.Y - knee.Y, dy = -(tip.X - knee.X), dl = (float)Math.Sqrt(dx * dx + dy * dy) + 1e-3f;
                                g.DrawLine(hp, q.X, q.Y, q.X + dx / dl * 2.2f * s, q.Y + dy / dl * 2.2f * s);
                            }
                    }
        }

        void DrawHouse(Graphics g, PointF p, float s, float t, float run)
        {
            Legs(g, p, s, t, 15, 18, 1.15f, 1.9f, true, 1 + 3 * run, Color.FromArgb(235, accent));
            using (var body = new SolidBrush(accent))
            using (var dark = new SolidBrush(Color.FromArgb(90, 0, 0, 0)))
            {
                g.FillEllipse(body, p.X - 5f * s, p.Y - 9f * s, 10f * s, 9.5f * s);           // cephalothorax
                g.FillEllipse(dark, p.X - 3.2f * s, p.Y - 8f * s, 1.6f * s, 7f * s);          // two dark bands down the head
                g.FillEllipse(dark, p.X + 1.6f * s, p.Y - 8f * s, 1.6f * s, 7f * s);
                g.FillEllipse(body, p.X - 6f * s, p.Y - 0.5f * s, 12f * s, 15f * s);          // abdomen
                for (int i = 0; i < 3; i++)                                                    // chevrons
                {
                    float y = p.Y + (3 + i * 3.5f) * s;
                    g.FillPolygon(dark, new[] { new PointF(p.X - 3.5f * s, y), new PointF(p.X, y + 2f * s), new PointF(p.X + 3.5f * s, y), new PointF(p.X, y + 1f * s) });
                }
            }
        }

        void DrawCellar(Graphics g, PointF p, float s, float t)
        {
            Legs(g, p, s, t, 26, 32, 1.05f, 1.0f, false, 0.6f, Color.FromArgb(220, accent));
            using (var body = new SolidBrush(accent))
            using (var knee = new SolidBrush(Color.FromArgb(200, 240, 232, 220)))
            {
                g.FillEllipse(body, p.X - 2.6f * s, p.Y - 4.5f * s, 5.2f * s, 5f * s);        // tiny head
                g.FillEllipse(body, p.X - 2.4f * s, p.Y + 0.2f * s, 4.8f * s, 12f * s);       // long slim abdomen
            }
        }

        void DrawJumper(Graphics g, PointF p, float s, float t, bool air)
        {
            float tuck = air ? 0.75f : 1;
            Legs(g, p, s, t, 7 * tuck, 7 * tuck, 0.9f, 2.4f, false, 0.5f, Color.FromArgb(235, accent));
            using (var body = new SolidBrush(accent))
            using (var eye = new SolidBrush(Color.FromArgb(255, 18, 18, 22)))
            using (var glint = new SolidBrush(Color.FromArgb(230, 255, 255, 255)))
            using (var pale = new SolidBrush(Color.FromArgb(220, 235, 230, 220)))
            {
                g.FillEllipse(body, p.X - 6.5f * s, p.Y - 11f * s, 13f * s, 11f * s);         // big boxy head
                g.FillEllipse(body, p.X - 5.5f * s, p.Y - 1f * s, 11f * s, 11f * s);          // short abdomen
                g.FillEllipse(pale, p.X - 3f * s, p.Y + 3f * s, 2f * s, 4f * s); g.FillEllipse(pale, p.X + 1f * s, p.Y + 3f * s, 2f * s, 4f * s);   // pale chevrons
                g.FillEllipse(eye, p.X - 4.6f * s, p.Y - 12.5f * s, 4.2f * s, 4.2f * s);       // the two big front eyes
                g.FillEllipse(eye, p.X + 0.4f * s, p.Y - 12.5f * s, 4.2f * s, 4.2f * s);
                g.FillEllipse(glint, p.X - 3.4f * s, p.Y - 12f * s, 1.3f * s, 1.3f * s);
                g.FillEllipse(glint, p.X + 1.6f * s, p.Y - 12f * s, 1.3f * s, 1.3f * s);
                g.FillEllipse(pale, p.X - 3.5f * s, p.Y - 15f * s, 2f * s, 3f * s);            // waving palps
                g.FillEllipse(pale, p.X + 1.5f * s, p.Y - 15f * s + (float)Math.Sin(t * 8) * 0.6f * s, 2f * s, 3f * s);
            }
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
