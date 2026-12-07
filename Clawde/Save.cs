// Clawde - starting over: wiping the saved life (growth, trust, eggs, family, journal, rival memories) and a
// separate from-scratch spider for development, kept in its own profile folder so the main save is untouched.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
#if !MAC
using System.Windows.Forms;
#endif
using SpiderShared;

namespace DeskSpider
{
    partial class Game
    {
        static string SafeName(string n) { var sb = new StringBuilder(); foreach (char c in n) sb.Append(char.IsLetterOrDigit(c) ? c : '_'); return sb.ToString(); }

        // runs in the new process before anything loads: wait for the old family to close, then clear every save
        public static void WipeSaves(string name, string species)
        {
            string dir = Plat.DataDir;
            var kids = new List<string>();
            try
            {
                string self = Path.Combine(dir, "clawde_self_" + name + ".json");
                if (File.Exists(self))
                {
                    var d = J.Parse(File.ReadAllText(self));
                    object ko; if (d.TryGetValue("kids", out ko) && ko is System.Collections.IEnumerable) foreach (var k in (System.Collections.IEnumerable)ko) kids.Add(k.ToString());
                }
            }
            catch { }
            // the youngsters notice their mother is gone within a few seconds and save on the way out
            var sw = Stopwatch.StartNew();
            foreach (var k in kids)
                while (sw.Elapsed.TotalSeconds < 10)
                {
                    Mutex m; bool alive = false;
                    try { if (Mutex.TryOpenExisting("Clawde_" + SafeName(k), out m)) { alive = true; m.Close(); } } catch { }
                    if (!alive) break;
                    Thread.Sleep(250);
                }
            int n = 0;
            try
            {
                foreach (var f in Directory.GetFiles(dir, "clawde_*.json")) { try { File.Delete(f); n++; } catch { } }
                var first = new Dictionary<string, object> { { "stage", 1 }, { "growth", 0 }, { "trust", 0.15 }, { "species", NormSpecies(species) } };
                if (!ArgColor) { var c = SpeciesColor(NormSpecies(species)); if (NormSpecies(species) != "orb" || name != "Clawde") first["rgb"] = c; }
                File.WriteAllText(Path.Combine(dir, "clawde_self_" + name + ".json"), J.Str(first));
            }
            catch { }
            M.LogName = "clawde_" + SafeName(name) + ".log";
            M.Log("RESET: started over as a spiderling (" + n + " save files cleared" + (Plat.Profile != null ? ", profile " + Plat.Profile : "") + ")");
        }

#if !MAC
        static string Quote(string a) { return a.IndexOf(' ') >= 0 || a.IndexOf('"') >= 0 ? "\"" + a.Replace("\"", "\\\"") + "\"" : a; }

        void ResetSim(string species)
        {
            var r = MessageBox.Show(Name + " will start over as a tiny " + SpeciesName(species) + ".\n\nGrowth, trust, egg sacs, children, the journal and rival memories are all wiped. This can't be undone.\n\nStart over?",
                                    "Start over", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (r != DialogResult.Yes) return;
            var a = new List<string>();
            var cl = Environment.GetCommandLineArgs();
            for (int i = 1; i < cl.Length; i++)
            {
                if (cl[i] == "--species" || cl[i] == "--color") { i++; continue; }
                if (cl[i] != "--reset" && cl[i] != "--nosplash") a.Add(Quote(cl[i]));
            }
            a.Add("--species"); a.Add(species); a.Add("--reset"); a.Add("--nosplash");
            try
            {
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                var psi = new ProcessStartInfo(exe, string.Join(" ", a.ToArray())); psi.UseShellExecute = false; psi.WorkingDirectory = Path.GetDirectoryName(exe);
                Process.Start(psi);
            }
            catch (Exception e) { M.Log("reset failed: " + e.Message); Notify("Couldn't restart: " + e.Message); return; }
            M.Log("RESET: closing so a new spiderling can start");
            selfLoaded = false;                                // nothing more gets written over the wiped save
            try { tray.Visible = false; } catch { }
            Net.Stop();
            Environment.Exit(0);
        }

        // development: a second spider with its own save that always begins from an egg, beside the long-running one
        void LaunchFresh(string species)
        {
            try
            {
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                var psi = new ProcessStartInfo(exe, "--profile fresh --name Fresh --species " + species + " --reset --nosplash"); psi.UseShellExecute = false; psi.WorkingDirectory = Path.GetDirectoryName(exe);
                Process.Start(psi);
                M.Log("dev: launched a from-scratch spider (profiles\\fresh)");
            }
            catch (Exception e) { M.Log("dev: could not launch fresh spider: " + e.Message); }
        }
#endif
    }
}
