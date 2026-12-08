// Clawde - a diary: what the spider did each day (meals, webs, repairs, moults, eggs) and the milestones of its life
// (first web, first moult, adulthood, first egg sac...). Kept in clawde_journal_<name>.json beside the other saves,
// so "Start over" wipes it with everything else. The tray menu opens it as a small window.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
#if !MAC
using System.Drawing;
using System.Windows.Forms;
#endif
using SpiderShared;

namespace DeskSpider
{
    class Journal
    {
        readonly Game g;
        // day ("yyyy-MM-dd") -> counter -> n, day -> notes, and the life's milestones in order
        readonly SortedDictionary<string, Dictionary<string, int>> days = new SortedDictionary<string, Dictionary<string, int>>();
        readonly Dictionary<string, List<string>> notes = new Dictionary<string, List<string>>();
        readonly List<string[]> milestones = new List<string[]>();     // [key, when, text]
        string born;

        public Journal(Game g) { this.g = g; Load(); }

        string PathFor { get { return System.IO.Path.Combine(Game.BaseDir, "clawde_journal_" + g.Name + ".json"); } }
        static string Today { get { return DateTime.Now.ToString("yyyy-MM-dd"); } }
        static string Now { get { return DateTime.Now.ToString("d MMM HH:mm"); } }

        public void Count(string key, int n = 1)
        {
            Dictionary<string, int> d;
            if (!days.TryGetValue(Today, out d)) { d = new Dictionary<string, int>(); days[Today] = d; }
            int v; d.TryGetValue(key, out v); d[key] = v + n;
            Save();
        }

        public void Note(string text)
        {
            List<string> l;
            if (!notes.TryGetValue(Today, out l)) { l = new List<string>(); notes[Today] = l; }
            if (l.Count < 30) l.Add(DateTime.Now.ToString("HH:mm") + "  " + text);
            Save();
        }

        public bool Has(string key) { foreach (var m in milestones) if (m[0] == key) return true; return false; }

        // a once-in-a-lifetime moment: recorded, and said out loud
        public void Milestone(string key, string text)
        {
            if (Has(key)) return;
            milestones.Add(new string[] { key, Now, text });
            M.Log("MILESTONE: " + text); g.PlaySound("chime");
            g.Think(text.ToLowerInvariant() + "!", 4);
            Save();
        }

        public void Ate(string kind)
        {
            Count("ate_" + kind);
            Milestone("first_meal", "First meal (a " + kind + ")");
            if (kind == "moth") Milestone("first_moth", "First moth");
            int total = 0; foreach (var d in days.Values) foreach (var kv in d) if (kv.Key.StartsWith("ate_")) total += kv.Value;
            if (total == 50) Milestone("meals_50", "Fiftieth meal");
            if (total == 250) Milestone("meals_250", "Two hundred and fiftieth meal");
        }

        void Load()
        {
            try
            {
                if (!File.Exists(PathFor)) { born = Now; return; }
                var d = J.Parse(File.ReadAllText(PathFor));
                born = J.S(d, "born") ?? Now;
                var dd = J.Get(d, "days") as Dictionary<string, object>;
                if (dd != null)
                    foreach (var kv in dd)
                    {
                        var c = kv.Value as Dictionary<string, object>; if (c == null) continue;
                        var m = new Dictionary<string, int>(); foreach (var ckv in c) m[ckv.Key] = J.I(c, ckv.Key, 0);
                        days[kv.Key] = m;
                    }
                var nd = J.Get(d, "notes") as Dictionary<string, object>;
                if (nd != null)
                    foreach (var kv in nd)
                    {
                        var l = new List<string>(); foreach (var o in J.A(kv.Value) ?? new object[0]) l.Add(o.ToString());
                        notes[kv.Key] = l;
                    }
                foreach (var o in J.A(J.Get(d, "milestones")) ?? new object[0])
                {
                    var a = J.A(o); if (a == null || a.Length < 3) continue;
                    milestones.Add(new string[] { a[0].ToString(), a[1].ToString(), a[2].ToString() });
                }
            }
            catch (Exception e) { M.Log("journal: could not read: " + e.Message); }
        }

        void Save()
        {
            try
            {
                // keep the last 60 days
                while (days.Count > 60) { string first = null; foreach (var k in days.Keys) { first = k; break; } days.Remove(first); notes.Remove(first); }
                var dd = new Dictionary<string, object>(); foreach (var kv in days) { var c = new Dictionary<string, object>(); foreach (var ckv in kv.Value) c[ckv.Key] = ckv.Value; dd[kv.Key] = c; }
                var nd = new Dictionary<string, object>(); foreach (var kv in notes) nd[kv.Key] = kv.Value.ToArray();
                var ms = new List<object>(); foreach (var m in milestones) ms.Add(m);
                var d = new Dictionary<string, object> { { "born", born }, { "days", dd }, { "notes", nd }, { "milestones", ms } };
                File.WriteAllText(PathFor, J.Str(d));
            }
            catch { }
        }

        static readonly string[][] lines = {
            new[] { "ate_fly", "fly", "flies" }, new[] { "ate_moth", "moth", "moths" }, new[] { "ate_gnat", "gnat", "gnats" },
            new[] { "webs", "web built", "webs built" }, new[] { "repairs", "repair", "repairs" }, new[] { "wasps_cut", "wasp cut loose", "wasps cut loose" },
            new[] { "moults", "moult", "moults" }, new[] { "sacs", "egg sac laid", "egg sacs laid" }, new[] { "hatches", "sac hatched", "sacs hatched" },
            new[] { "matings", "mating", "matings" }, new[] { "greets", "hello to you", "hellos to you" }, new[] { "scares", "scare", "scares" },
            new[] { "stalks", "fly stalked off the desktop", "flies stalked off the desktop" }, new[] { "visits", "family visit", "family visits" },
            new[] { "ate_ant", "ant", "ants" }, new[] { "ate_spider", "spider eaten", "spiders eaten" }, new[] { "leaps", "mid-air catch", "mid-air catches" },
            new[] { "gap leaps", "leap between windows", "leaps between windows" }, new[] { "squabbles", "neighbour warned off", "neighbours warned off" },
            new[] { "warned_off", "time warned off", "times warned off" },
        };

        static string Summary(Dictionary<string, int> d)
        {
            var parts = new List<string>();
            foreach (var l in lines) { int n; if (d.TryGetValue(l[0], out n) && n > 0) parts.Add(n + " " + (n == 1 ? l[1] : l[2])); }
            return parts.Count == 0 ? "a quiet day" : string.Join(", ", parts.ToArray());
        }

        public string Text()
        {
            var sb = new StringBuilder();
            sb.AppendLine(g.Name.ToUpperInvariant() + "'S JOURNAL");
            sb.AppendLine("Diary kept since " + born + "  -  " + (g.Stage >= Game.AdultStage ? "adult" : "stage " + g.Stage + " of 5") + ", trust " + (int)(g.Trust * 100) + "%");
            sb.AppendLine();
            sb.AppendLine("TODAY");
            Dictionary<string, int> td; sb.AppendLine("  " + (days.TryGetValue(Today, out td) ? Summary(td) : "nothing yet"));
            List<string> tn; if (notes.TryGetValue(Today, out tn)) foreach (var n in tn) sb.AppendLine("  " + n);
            sb.AppendLine();
            sb.AppendLine("EARLIER");
            var keys = new List<string>(days.Keys); keys.Reverse(); int shown = 0;
            foreach (var k in keys)
            {
                if (k == Today) continue; if (shown++ >= 14) break;
                DateTime dt; string label = DateTime.TryParse(k, out dt) ? dt.ToString("ddd d MMM") : k;
                sb.AppendLine("  " + label.PadRight(11) + "  " + Summary(days[k]));
            }
            if (shown == 0) sb.AppendLine("  (nothing yet)");
            sb.AppendLine();
            var tot = new Dictionary<string, int>();
            foreach (var d in days.Values) foreach (var kv in d) { int v; tot.TryGetValue(kv.Key, out v); tot[kv.Key] = v + kv.Value; }
            sb.AppendLine("LIFE SO FAR (last 60 days)");
            sb.AppendLine("  " + Summary(tot));
            sb.AppendLine();
            sb.AppendLine("MILESTONES");
            if (milestones.Count == 0) sb.AppendLine("  (none yet)");
            foreach (var m in milestones) sb.AppendLine("  " + m[1].PadRight(13) + "  " + m[2]);
            return sb.ToString();
        }

#if !MAC
        static Form win;
        public void Show()
        {
            if (win != null && !win.IsDisposed) { win.Controls[0].Text = Text(); win.Activate(); return; }
            win = new Form { Text = g.Name + "'s journal", Width = 560, Height = 520, StartPosition = FormStartPosition.CenterScreen, ShowIcon = false, BackColor = Color.FromArgb(32, 30, 28) };
            var box = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None,
                                    Font = new Font("Consolas", 10f), BackColor = Color.FromArgb(32, 30, 28), ForeColor = Color.FromArgb(236, 226, 214), Text = Text() };
            win.Controls.Add(box);
            win.Padding = new Padding(10);
            var t = new Timer { Interval = 5000 }; t.Tick += delegate { if (!win.IsDisposed) { int sel = box.SelectionStart; box.Text = Text(); box.SelectionStart = sel; } }; t.Start();
            win.FormClosed += delegate { t.Stop(); t.Dispose(); };
            win.TopMost = true; win.Show(); win.Activate(); win.TopMost = false; box.SelectionLength = 0;
        }
#endif
    }

    partial class Game
    {
        Journal journal;
        internal Journal Journal { get { if (journal == null) journal = new Journal(this); return journal; } }
    }
}
