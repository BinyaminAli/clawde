// A small always-on-top window for feeding: release flies in batches, or leave a steady stream running.
#if !MAC
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace DeskSpider
{
    class FlyPanel : Form
    {
        readonly Game g;
        readonly Label status;
        readonly CheckBox stream;
        readonly TrackBar rate;
        readonly Timer tick = new Timer();

        public FlyPanel(Game game)
        {
            g = game;
            Text = "Clawde - flies"; FormBorderStyle = FormBorderStyle.FixedToolWindow; TopMost = true; ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(300, 190);
            var wa = Screen.PrimaryScreen.WorkingArea; Location = new Point(wa.Right - Width - 24, wa.Bottom - Height - 24);
            BackColor = Color.FromArgb(32, 28, 26); ForeColor = Color.FromArgb(230, 222, 214);
            Font = new Font("Segoe UI", 9.5f);

            int x = 14;
            foreach (int n in new[] { 1, 10, 25, 50 })
            {
                int k = n;
                var b = new Button { Text = "+" + n, Left = x, Top = 14, Width = 62, Height = 34, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(60, 52, 48) };
                b.FlatAppearance.BorderColor = Color.FromArgb(217, 119, 87);
                b.Click += delegate { g.ReleaseFlies(k); };
                Controls.Add(b); x += 70;
            }
            stream = new CheckBox { Text = "Keep releasing", Left = 14, Top = 62, Width = 140, Checked = g.FlyStream > 0 };
            Controls.Add(stream);
            rate = new TrackBar { Left = 10, Top = 88, Width = 280, Minimum = 5, Maximum = 120, TickFrequency = 15, Value = 30 };
            Controls.Add(rate);
            status = new Label { Left = 14, Top = 140, Width = 280, Height = 40 };
            Controls.Add(status);
            stream.CheckedChanged += delegate { Apply(); };
            rate.ValueChanged += delegate { Apply(); };
            tick.Interval = 500; tick.Tick += delegate { Refresh2(); }; tick.Start();
            Apply();
            Refresh2();
            FormClosed += delegate { tick.Stop(); };
        }

        void Apply() { g.FlyStream = stream.Checked ? rate.Value : 0; Refresh2(); }

        void Refresh2()
        {
            status.Text = (stream.Checked ? rate.Value + " flies a minute" : "Stream off (" + rate.Value + "/min when on)") +
                          "\r\nTip: flies shy away from the pointer, so you can herd them into the web.";
        }
    }
}
#endif
