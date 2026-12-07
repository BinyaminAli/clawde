// Kin: naming and renaming the children, the family window, and relatives visiting each other's webs.
// Renaming a child closes every child (so each one's list of relatives is refreshed), renames its save, journal,
// memory and log, and starts them all again where they were.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
#if !MAC
using System.Drawing;
using System.Windows.Forms;
#endif
using SpiderShared;

namespace DeskSpider
{
    partial class Game
    {
        // the name a relative goes by in thoughts: "Jr" rather than "Clawde Jr", and "mum" for the mother
        public string ShortName(string other)
        {
            string mum = null;
            if (IsChild) { var k = ArgKin.Split('|'); if (k.Length > 0) mum = k[k.Length - 1]; if (mum == other) return "mum"; }
            if (other.StartsWith(Name + " ")) return other.Substring(Name.Length + 1);
            if (mum != null && other.StartsWith(mum + " ")) return other.Substring(mum.Length + 1);
            return other;
        }

        public string ValidName(string want, string old)
        {
            want = (want ?? "").Trim();
            if (want.Length == 0) return "The name can't be empty.";
            if (want.Length > 24) return "Keep it to 24 characters or fewer.";
            foreach (char c in want) if (!(char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '\'')) return "Letters, numbers, spaces, - and ' only.";
            if (want == Name) return "That's the mother's name.";
            foreach (var k in Kids) if (k != old && Safe(k) == Safe(want)) return "Another spiderling already has that name.";
            return null;
        }

        string renameOld, renameNew; float renameT = -1;

        public void Rename(string old, string want)
        {
            want = want.Trim();
            if (old == want || !Kids.Contains(old) || ValidName(want, old) != null || renameT >= 0) return;
            renameOld = old; renameNew = want; renameT = 0;
            M.Log("family: renaming " + old + " to " + want + "; asking the children to close");
            foreach (var k in Kids) if (Running(k)) try { File.WriteAllText(CmdPath(k), "exit"); } catch { }
        }

        void UpdateRename(float dt)
        {
            if (renameT < 0) return;
            renameT += dt;
            bool any = false; foreach (var k in Kids) if (Running(k)) any = true;
            if (any && renameT < 12) return;
            string o = renameOld, n = renameNew; renameT = -1;
            foreach (var k in Kids) try { File.Delete(CmdPath(k)); } catch { }
            var where = new Dictionary<string, V2>();
            foreach (var r in Rivals.Values) if (Kids.Contains(r.Name) && Time - r.SeenT < 30) where[r.Name] = r.LastPos;
            Move("clawde_self_" + o + ".json", "clawde_self_" + n + ".json");
            Move("clawde_journal_" + o + ".json", "clawde_journal_" + n + ".json");
            Move("clawde_memory_" + Safe(o) + ".json", "clawde_memory_" + Safe(n) + ".json");
            Move("clawde_" + Safe(o) + ".log", "clawde_" + Safe(n) + ".log");
            Kids[Kids.IndexOf(o)] = n;
            int[] c; if (KidRgb.TryGetValue(o, out c)) { KidRgb.Remove(o); KidRgb[n] = c; }
            V2 p; if (where.TryGetValue(o, out p)) { where.Remove(o); where[n] = p; }
            kin = null; SaveSelf();
            Journal.Note(o + " is now called " + n);
            M.Log("family: " + o + " is now " + n);
            foreach (var k in Kids) { V2 at; bool has = where.TryGetValue(k, out at); LaunchKid(k, has, at); }
            Think("hello, " + n + "!", 4);
        }

        static void Move(string a, string b)
        {
            try
            {
                string pa = Path.Combine(BaseDir, a), pb = Path.Combine(BaseDir, b);
                if (!File.Exists(pa)) return;
                if (File.Exists(pb)) File.Delete(pb);
                File.Move(pa, pb);
            }
            catch (Exception e) { M.Log("family: could not rename " + a + ": " + e.Message); }
        }

        // a relative close by: it notices, and says so
        float kinNoticeCd;
        public void KinNotice()
        {
            if (Time < kinNoticeCd || !Online) return;
            foreach (var r in Rivals.Values)
            {
                if (Time - r.SeenT > 1 || !Kin.Contains(r.Name)) continue;
                if (V2.Dist(r.LastPos, Sp.Pos) > 140) continue;
                kinNoticeCd = Time + M.R(60, 140);
                Think("oh hi, " + ShortName(r.Name) + "!", 3);
                return;
            }
        }

        // ---------------- reading a relative's saves for the family window
        public class Member { public string Name, Words, Status; public int Stage, Meals, Webs; public bool Child; }

        static int Sum(string path, string prefix)
        {
            int n = 0;
            try
            {
                if (!File.Exists(path)) return 0;
                var dd = J.Get(J.Parse(File.ReadAllText(path)), "days") as Dictionary<string, object>;
                if (dd != null) foreach (var day in dd.Values) { var c = day as Dictionary<string, object>; if (c != null) foreach (var kv in c) if (kv.Key.StartsWith(prefix)) n += (int)J.Num(kv.Value, 0); }
            }
            catch { }
            return n;
        }

        public List<Member> Family()
        {
            var l = new List<Member>();
            var me = new Member { Name = Name, Stage = Stage, Words = SpeciesName(Species) + "; " + TraitWords(), Status = "here", Child = false };
            me.Meals = Sum(Path.Combine(BaseDir, "clawde_journal_" + Name + ".json"), "ate_"); me.Webs = Sum(Path.Combine(BaseDir, "clawde_journal_" + Name + ".json"), "webs");
            l.Add(me);
            foreach (var k in Kids)
            {
                var m = new Member { Name = k, Stage = 1, Words = "?", Child = true, Status = Running(k) ? "awake" : "asleep" };
                try
                {
                    var d = J.Parse(File.ReadAllText(Path.Combine(BaseDir, "clawde_self_" + k + ".json")));
                    m.Stage = J.I(d, "stage", 1);
                    var t = J.Get(d, "traits") as Dictionary<string, object>;
                    m.Words = SpeciesName(SpeciesOf(k)) + (Adopted.Contains(k) ? " (adopted)" : "");
                    if (t != null) m.Words += "; " + TraitWords((float)J.D(t, "bold", .5), (float)J.D(t, "restless", .5), (float)J.D(t, "tidy", .5), (float)J.D(t, "social", .5));
                }
                catch { }
                string jp = Path.Combine(BaseDir, "clawde_journal_" + k + ".json");
                m.Meals = Sum(jp, "ate_"); m.Webs = Sum(jp, "webs");
                l.Add(m);
            }
            return l;
        }

#if !MAC
        // ---------------- windows
        Action balloonAction; bool balloonHooked;
        public void NotifyAction(string msg, Action onClick)
        {
            if (tray == null) return;
            if (!balloonHooked) { balloonHooked = true; tray.BalloonTipClicked += delegate { var a = balloonAction; balloonAction = null; if (a != null) a(); }; tray.BalloonTipClosed += delegate { }; }
            M.Log("notify: " + msg);
            balloonAction = onClick;
            try { tray.ShowBalloonTip(10000, Name, msg, ToolTipIcon.None); } catch { }
        }

        static readonly Color bg = Color.FromArgb(32, 30, 28), fg = Color.FromArgb(236, 226, 214), accent = Color.FromArgb(217, 119, 87);

        public void AskName(string kid)
        {
            if (!Kids.Contains(kid)) return;
            var f = new Form { Text = "Name a spiderling", Width = 360, Height = 170, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
                               StartPosition = FormStartPosition.CenterScreen, ShowIcon = false, BackColor = bg, ForeColor = fg, TopMost = true };
            var lab = new Label { Text = "What should " + kid + " be called?", Left = 14, Top = 14, Width = 320, Font = new Font("Segoe UI", 9.5f) };
            var box = new TextBox { Left = 14, Top = 42, Width = 316, Text = kid, Font = new Font("Segoe UI", 10f) };
            var err = new Label { Left = 14, Top = 72, Width = 320, ForeColor = accent, Font = new Font("Segoe UI", 8.5f) };
            var ok = new Button { Text = "Name it", Left = 168, Top = 96, Width = 78, FlatStyle = FlatStyle.Flat, BackColor = accent, ForeColor = Color.White };
            var cancel = new Button { Text = "Cancel", Left = 252, Top = 96, Width = 78, FlatStyle = FlatStyle.Flat, DialogResult = DialogResult.Cancel };
            ok.Click += delegate
            {
                string e = box.Text.Trim() == kid ? null : ValidName(box.Text, kid);
                if (e != null) { err.Text = e; return; }
                f.Close();
                if (box.Text.Trim() != kid) Rename(kid, box.Text);
            };
            f.AcceptButton = ok; f.CancelButton = cancel;
            f.Controls.AddRange(new Control[] { lab, box, err, ok, cancel });
            f.Shown += delegate { box.SelectAll(); box.Focus(); };
            f.Show(); f.Activate();
        }

        static Form famWin;
        public void ShowFamily()
        {
            if (famWin != null && !famWin.IsDisposed) { famWin.Close(); }
            var f = new Form { Text = Name + "'s family", Width = 700, Height = 300, StartPosition = FormStartPosition.CenterScreen, ShowIcon = false, BackColor = bg, ForeColor = fg };
            famWin = f;
            var lv = new ListView { View = View.Details, FullRowSelect = true, Dock = DockStyle.Fill, BackColor = bg, ForeColor = fg, BorderStyle = BorderStyle.None,
                                    Font = new Font("Segoe UI", 9.5f), HeaderStyle = ColumnHeaderStyle.Nonclickable, MultiSelect = false };
            lv.Columns.Add("Name", 140); lv.Columns.Add("", 80); lv.Columns.Add("Kind and personality", 260); lv.Columns.Add("Meals", 60); lv.Columns.Add("Webs", 55); lv.Columns.Add("", 60);
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6), BackColor = bg };
            var close = new Button { Text = "Close", Width = 80, FlatStyle = FlatStyle.Flat };
            var ren = new Button { Text = "Rename...", Width = 90, FlatStyle = FlatStyle.Flat, BackColor = accent, ForeColor = Color.White, Enabled = false };
            close.Click += delegate { f.Close(); };
            Action fill = delegate
            {
                lv.Items.Clear();
                foreach (var m in Family())
                {
                    var it = new ListViewItem(new string[] { m.Name, m.Child ? (m.Stage >= AdultStage ? "adult" : "stage " + m.Stage + "/5") : (m.Stage >= AdultStage ? "mother" : "stage " + m.Stage + "/5"),
                                                             m.Words, m.Meals.ToString(), m.Webs.ToString(), m.Status });
                    it.Tag = m; lv.Items.Add(it);
                }
                if (Kids.Count == 0) lv.Items.Add(new ListViewItem(new string[] { "", "", "no children yet: one spiderling stays from each egg sac", "", "", "" }));
            };
            lv.SelectedIndexChanged += delegate { ren.Enabled = lv.SelectedItems.Count == 1 && lv.SelectedItems[0].Tag is Member && ((Member)lv.SelectedItems[0].Tag).Child; };
            ren.Click += delegate { if (lv.SelectedItems.Count == 1) { var m = lv.SelectedItems[0].Tag as Member; if (m != null && m.Child) AskName(m.Name); } };
            lv.DoubleClick += delegate { ren.PerformClick(); };
            bar.Controls.Add(close); bar.Controls.Add(ren);
            f.Controls.Add(lv); f.Controls.Add(bar);
            var t = new Timer { Interval = 3000 }; t.Tick += delegate { if (!f.IsDisposed && renameT < 0) { int sel = lv.SelectedIndices.Count > 0 ? lv.SelectedIndices[0] : -1; fill(); if (sel >= 0 && sel < lv.Items.Count) lv.Items[sel].Selected = true; } }; t.Start();
            f.FormClosed += delegate { t.Stop(); t.Dispose(); };
            fill(); f.TopMost = true; f.Show(); f.Activate(); f.TopMost = false;
        }
#endif
    }

    partial class Brain
    {
        // walks over to a relative's web, stops at its edge, waves, and stays a little before heading home
        public ForeignWeb KinWeb(float range)
        {
            ForeignWeb best = null; float bd = range;
            foreach (var fw in g.Foreign.Values)
            {
                if (!g.IsKin(fw.Owner) || g.Time - fw.SeenT > 180) continue;
                float d = V2.Dist(fw.Center, sp.Pos);
                if (d < bd && d > 120) { bd = d; best = fw; }
            }
            return best;
        }

        IEnumerator VisitKin(ForeignWeb fw)
        {
            string who = g.RivalName(fw.Owner), shortWho = g.ShortName(who);
            State = "visit-kin";
            Seg best = null; float bd = float.MaxValue, along = 0;
            foreach (var s in g.World.Segs)
            {
                if (s.Len < 20) continue;
                float a = M.Clamp(s.Along(fw.Center), s.A + 5, s.B - 5);
                float d = V2.Dist(s.At(a), fw.Center);
                if (d < fw.Radius * 0.6f) continue;                     // the edge of their web, not inside it
                if (d < bd) { bd = d; best = s; along = a; }
            }
            if (best == null || bd > 500) yield break;
            g.Think("visiting " + shortWho, 3);
            M.Log("FAMILY: visiting " + who);
            yield return GoSurf(best, along, 80);
            if (!goOk || sp.Interrupted) yield break;
            State = "visit-kin";
            float t = 0, stay = M.R(6, 14);
            g.Track("visiting " + shortWho, () => State == "visit-kin" ? t / stay : -1);
            g.Journal.Count("visits");
            g.Journal.Milestone("first_visit", "Visited " + who);
            Rival r; g.Rivals.TryGetValue(fw.Owner, out r);
            while (t < stay)
            {
                if (sp.Interrupted) { sp.Wiggle = false; sp.HasFocus = false; yield break; }
                sp.HasFocus = true; sp.Focus = r != null && g.Time - r.SeenT < 2 ? r.LastPos : fw.Center;
                sp.Wiggle = t < 1.6f;                                  // a little wave of the front legs
                t += g.Dt; yield return null;
            }
            sp.Wiggle = false; sp.HasFocus = false;
            if (M.Chance(0.5f)) g.Think("bye " + shortWho, 2);
        }
    }
}
