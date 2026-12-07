// Family: from each egg sac one spiderling stays behind instead of ballooning away. It runs as a spider of its own
// (a second Clawde process with its own name, save file and web), starting tiny at stage 1 and growing up by moulting.
// Kin never fight, raid or steal from each other. Children have no tray icon, are started again with their mother,
// and leave when she is closed.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using SpiderShared;

namespace DeskSpider
{
    partial class Game
    {
        public static bool ArgChild; public static int ArgParent = -1; public static V2 ArgAt; public static bool ArgHasAt; public static string ArgKin = "";
        public bool IsChild { get { return ArgChild; } }
        public List<string> Kids = new List<string>();
        public const int MaxKids = 3;
        HashSet<string> kin;
        float parentCheckT = 3;
        static readonly string[] kidNames = { "Jr", "Pip", "Nib", "Bit", "Dot" };

        HashSet<string> Kin
        {
            get
            {
                if (kin == null) { kin = new HashSet<string>(); foreach (var k in ArgKin.Split('|')) if (k.Length > 0 && k != Name) kin.Add(k); }
                foreach (var k in Kids) kin.Add(k);
                return kin;
            }
        }
        public bool IsKin(int id) { Rival r; return Rivals.TryGetValue(id, out r) && Kin.Contains(r.Name); }

        void FamilySave(Dictionary<string, object> d) { if (Kids.Count > 0) { var l = new List<object>(); foreach (var k in Kids) l.Add(k); d["kids"] = l; } }
        void FamilyLoad(Dictionary<string, object> d)
        {
            Kids.Clear();
            foreach (var o in J.A(J.Get(d, "kids")) ?? new object[0]) { var s = o as string; if (!string.IsNullOrEmpty(s) && !Kids.Contains(s)) Kids.Add(s); }
        }

        bool familyStarted;
        void UpdateFamily(float dt)
        {
            if (IsChild)
            {
                parentCheckT -= dt;
                if (parentCheckT <= 0)
                {
                    parentCheckT = 3;
                    bool alive = false;
                    try { alive = ArgParent > 0 && !Process.GetProcessById(ArgParent).HasExited; } catch { }
                    if (!alive) { M.Log("mother is gone; closing"); SaveSelf(); Environment.Exit(0); }
                }
                return;
            }
            // the mother brings her grown-up children along when she starts
            if (!familyStarted && selfLoaded && Online) { familyStarted = true; foreach (var k in Kids) LaunchKid(k, false, new V2(0, 0)); }
        }

        string NewKidName()
        {
            foreach (var n in kidNames) { string s = Name + " " + n; if (!Kids.Contains(s)) return s; }
            return Name + " " + (Kids.Count + 1);
        }

        public bool WantsKid { get { return !IsChild && Kids.Count < MaxKids; } }

        public void AdoptKid(V2 at)
        {
            if (!WantsKid) return;
            string name = NewKidName();
            Kids.Add(name); kin = null; SaveSelf();
            M.Log("BROOD: one spiderling stays behind: " + name);
            Journal.Note(name + " stayed behind with us"); Journal.Milestone("first_kid", name + " stayed to live nearby");
            LaunchKid(name, true, at);
        }

        void LaunchKid(string name, bool hasAt, V2 at)
        {
#if MAC
            M.Log("family: child spiders are Windows-only for now (" + name + " stays in the sac)");
#else
            try
            {
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                // a shade lighter or darker than its mother
                int h = 0; foreach (char ch in name) h = h * 31 + ch; int d = (int)((uint)h % 57) - 28;   // fixed per name
                int r = Math.Max(0, Math.Min(255, Rgb[0] + d)), gg = Math.Max(0, Math.Min(255, Rgb[1] + d / 2)), b = Math.Max(0, Math.Min(255, Rgb[2] + d / 3));
                var kinList = new List<string>(Kids); kinList.Add(Name);
                string args = "--name \"" + name + "\" --color " + r + "," + gg + "," + b + " --child --nosplash --parent " + Process.GetCurrentProcess().Id
                            + " --kin \"" + string.Join("|", kinList.ToArray()) + "\"";
                if (Plat.Profile != null) args += " --profile \"" + Plat.Profile + "\"";
                if (hasAt) args += " --at " + (int)at.X + "," + (int)at.Y;
                var psi = new ProcessStartInfo(exe, args); psi.UseShellExecute = false; psi.WorkingDirectory = Path.GetDirectoryName(exe);
                Process.Start(psi);
                M.Log("family: started " + name);
            }
            catch (Exception e) { M.Log("family: could not start " + name + ": " + e.Message); }
#endif
        }
    }
}
