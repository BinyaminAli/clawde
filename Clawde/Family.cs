// Family: from each egg sac one spiderling stays behind instead of ballooning away. It runs as a spider of its own
// (a second Clawde process with its own name, save file and web), starting tiny at stage 1 and growing up by moulting.
// Kin (mother and hatched children) never fight, raid or steal from each other. Adopted spiders are housemates, not
// kin: they share the desktop and start and stop with her, but to them she's just another spider, and a spider-eater
// among them may well hunt the others. Children have no tray icon, are started again with their mother,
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
        HashSet<string> kin; readonly HashSet<string> laterKin = new HashSet<string>();
        float parentCheckT = 3;
        static readonly string[] kidNames = { "Jr", "Pip", "Nib", "Bit", "Dot" };

        HashSet<string> Kin
        {
            get
            {
                if (kin == null) { kin = new HashSet<string>(); foreach (var k in ArgKin.Split('|')) if (k.Length > 0 && k != Name) kin.Add(k); }
                foreach (var k in Kids) if (!Adopted.Contains(k)) kin.Add(k);
                foreach (var k in laterKin) if (k != Name) kin.Add(k);
                return kin;
            }
        }
        public bool IsKin(int id) { Rival r; return Rivals.TryGetValue(id, out r) && (Kin.Contains(r.Name) || (Peace && r.Impl == "claude-clawde")); }

        // "housemates get along": one switch for the whole household, kept in a file every spider here reads,
        // so no spider of ours hunts, raids or fights another while it's on
        static string PeacePath { get { return Path.Combine(Plat.DataDir, "household_peace.txt"); } }
        bool peace; float peaceT;
        public bool Peace
        {
            get
            {
                if (Time >= peaceT) { peaceT = Time + 3; bool was = peace; peace = File.Exists(PeacePath); if (peace != was && Time > 5) M.Log(peace ? "the household is at peace" : "the household is wild again"); }
                return peace;
            }
            set
            {
                try { if (value) File.WriteAllText(PeacePath, "on"); else if (File.Exists(PeacePath)) File.Delete(PeacePath); } catch { }
                peace = value; peaceT = Time + 3;
                if (value) foreach (var r in Rivals.Values) if (r.Impl == "claude-clawde") { r.InEnc = false; r.CalmUntil = Time + 30; }
            }
        }

        // each child's colour is fixed when it is born, so renaming it doesn't change how it looks
        public Dictionary<string, int[]> KidRgb = new Dictionary<string, int[]>();

        void FamilySave(Dictionary<string, object> d)
        {
            if (Kids.Count > 0) { var l = new List<object>(); foreach (var k in Kids) l.Add(k); d["kids"] = l; }
            if (KidRgb.Count > 0) { var c = new Dictionary<string, object>(); foreach (var kv in KidRgb) c[kv.Key] = kv.Value; d["kid_rgb"] = c; }
        }
        void FamilyLoad(Dictionary<string, object> d)
        {
            Kids.Clear(); KidRgb.Clear();
            foreach (var o in J.A(J.Get(d, "kids")) ?? new object[0]) { var s = o as string; if (!string.IsNullOrEmpty(s) && !Kids.Contains(s)) Kids.Add(s); }
            var c = J.Get(d, "kid_rgb") as Dictionary<string, object>;
            if (c != null) foreach (var kv in c) { var a = J.A(kv.Value); if (a != null && a.Length == 3) KidRgb[kv.Key] = new int[] { (int)J.Num(a[0], 0), (int)J.Num(a[1], 0), (int)J.Num(a[2], 0) }; }
        }

        int[] KidColor(string name)
        {
            int[] c;
            if (KidRgb.TryGetValue(name, out c)) return c;
            // a shade lighter or darker than its mother
            int h = 0; foreach (char ch in name) h = h * 31 + ch; int d = (int)((uint)h % 57) - 28;
            c = new int[] { Math.Max(0, Math.Min(255, Rgb[0] + d)), Math.Max(0, Math.Min(255, Rgb[1] + d / 2)), Math.Max(0, Math.Min(255, Rgb[2] + d / 3)) };
            KidRgb[name] = c; return c;
        }

        public static string Safe(string n) { var sb = new System.Text.StringBuilder(); foreach (char c in n) sb.Append(char.IsLetterOrDigit(c) ? c : '_'); return sb.ToString(); }
        static string CmdPath(string name) { return Path.Combine(BaseDir, "clawde_cmd_" + Safe(name) + ".txt"); }
        static bool Running(string name)
        {
            try { System.Threading.Mutex m; if (System.Threading.Mutex.TryOpenExisting("Clawde_" + Safe(name), out m)) { m.Close(); return true; } } catch { }
            return false;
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
                    // brothers and sisters who arrived after I was started: read them off mother's save
                    try
                    {
                        var ks = ArgKin.Split('|'); string mum = ks.Length > 0 ? ks[ks.Length - 1] : null;
                        if (mum != null)
                        {
                            var md = J.Parse(File.ReadAllText(Path.Combine(BaseDir, "clawde_self_" + mum + ".json")));
                            var adopted = new HashSet<string>(); foreach (var o in J.A(J.Get(md, "adopted")) ?? new object[0]) { var a = o as string; if (a != null) adopted.Add(a); }
                            foreach (var o in J.A(J.Get(md, "kids")) ?? new object[0]) { var k = o as string; if (k != null && k != Name && !adopted.Contains(k) && laterKin.Add(k)) { kin = null; M.Log("family: " + k + " is family too"); } }
                        }
                    }
                    catch { }
                    if (File.Exists(CmdPath(Name))) { try { File.Delete(CmdPath(Name)); } catch { } M.Log("mother asked me to close (renaming)"); SaveSelf(); Environment.Exit(0); }
                }
                return;
            }
            // the mother brings her grown-up children along when she starts
            if (!familyStarted && selfLoaded && Online) { familyStarted = true; foreach (var k in Kids) LaunchKid(k, false, new V2(0, 0)); }
            UpdateRename(dt);
        }

        string NewKidName()
        {
            foreach (var n in kidNames) { string s = Name + " " + n; if (!Kids.Contains(s)) return s; }
            return Name + " " + (Kids.Count + 1);
        }

        public bool WantsKid { get { return !IsChild && HatchedKids < MaxKids; } }

        public void AdoptKid(V2 at)
        {
            if (!WantsKid) return;
            string name = NewKidName();
            Kids.Add(name); kin = null; KidColor(name); SaveSelf();
            try
            {
                var first = new Dictionary<string, object> { { "stage", 1 }, { "growth", 0 }, { "trust", Math.Round(Trust * 0.5, 2) }, { "traits", ChildTraits() } };
                File.WriteAllText(Path.Combine(BaseDir, "clawde_self_" + name + ".json"), J.Str(first));
            }
            catch { }
#if !MAC
            string nm = name;
            NotifyAction("A spiderling stayed behind! Click here to give it a name.", delegate { AskName(nm); });
#endif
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
                var kc = KidColor(name); int r = kc[0], gg = kc[1], b = kc[2];
                // a hatched child knows its mother and siblings; an adopted spider is related to nobody here
                var kinList = new List<string>();
                if (!Adopted.Contains(name)) { foreach (var k in Kids) if (!Adopted.Contains(k)) kinList.Add(k); kinList.Add(Name); }
                string args = "--name \"" + name + "\" --color " + r + "," + gg + "," + b + " --child --nosplash --parent " + Process.GetCurrentProcess().Id
                            + " --kin \"" + string.Join("|", kinList.ToArray()) + "\"";
                if (Plat.Profile != null) args += " --profile \"" + Plat.Profile + "\"";
                args += " --species " + SpeciesOf(name);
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
