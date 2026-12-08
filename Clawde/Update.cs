#if !MAC
// Self-update on launch. A release build carries version.txt (stamped by CI) in its install folder. While the splash
// plays, the app asks GitHub for the latest release; if it is newer it downloads Clawde-win.zip, swaps the files in
// (a running exe can be renamed out of the way, then replaced), and restarts itself. All in-process: no console
// window. The files in the install folder are replaced, so the update sticks for every later launch. Dev builds, child spiders and profiles never update. Any failure just launches as is.
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace DeskSpider
{
    static class Updater
    {
        static string root, current, repo = "BinyaminAli/clawde";
        static volatile bool done, applied, abandoned;

        static int Num(string tag) { var m = Regex.Match(tag ?? "", @"(\d+)\s*$"); int n; return m.Success && int.TryParse(m.Groups[1].Value, out n) ? n : -1; }

        // returns true if a newer build was installed and the new one has been started: the caller should exit
        public static bool Run(string[] args)
        {
            try
            {
                string exeDir = Path.GetDirectoryName(Application.ExecutablePath);
                root = Path.GetFullPath(Path.Combine(exeDir, ".."));
                Cleanup();
                string vf = Path.Combine(root, "version.txt");
                string rf = Path.Combine(root, "repo.txt");
                // installed by install.ps1 before builds carried a version: treat it as the oldest, so it updates too.
                // No version and no repo.txt means a dev build: nothing to compare against.
                if (File.Exists(vf)) current = File.ReadAllText(vf).Trim();
                else if (File.Exists(rf)) current = "v0";
                else return false;
                if (File.Exists(rf)) { var l = File.ReadAllLines(rf); if (l.Length > 0 && Regex.IsMatch(l[0].Trim(), @"^[\w.-]+/[\w.-]+$")) repo = l[0].Trim(); }
            }
            catch { return false; }

            Splash.Hold = true; Splash.Status = "checking for updates";
            var th = new Thread(Work); th.IsBackground = true; th.Start();
            var clock = Stopwatch.StartNew();
            while (!done && clock.Elapsed.TotalSeconds < 120) { Application.DoEvents(); Thread.Sleep(15); }
            if (!done) { abandoned = true; M.Log("update: took too long, launching the current build"); }
            Splash.Hold = false;
            if (!applied) { Splash.Status = null; return false; }

            Splash.Status = "restarting";
            for (int i = 0; i < 20; i++) { Application.DoEvents(); Thread.Sleep(15); }
            try
            {
                var a = new System.Collections.Generic.List<string>();
                foreach (var s in args) a.Add(s.Contains(" ") ? "\"" + s + "\"" : s);
                a.Add("--updated");
                var psi = new ProcessStartInfo(Application.ExecutablePath, string.Join(" ", a.ToArray()));
                psi.UseShellExecute = false; psi.WorkingDirectory = Path.GetDirectoryName(Application.ExecutablePath);
                Process.Start(psi);
                return true;
            }
            catch (Exception e) { M.Log("update: could not restart: " + e.Message); return false; }
        }

        static void Work()
        {
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;    // TLS 1.2
                var req = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + repo + "/releases/latest");
                req.UserAgent = "Clawde-updater"; req.Timeout = 6000; req.ReadWriteTimeout = 6000;
                string json; using (var r = req.GetResponse()) using (var sr = new StreamReader(r.GetResponseStream())) json = sr.ReadToEnd();
                var m = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
                if (!m.Success) { M.Log("update: no release found"); return; }
                string tag = m.Groups[1].Value;
                if (Num(tag) <= Num(current)) { M.Log("update: " + current + " is the latest"); Splash.Status = "up to date"; Thread.Sleep(500); return; }

                M.Log("update: " + current + " -> " + tag);
                Splash.Status = "updating to " + tag;
                string tmp = Path.Combine(Path.GetTempPath(), "clawde-update-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tmp);
                string zip = Path.Combine(tmp, "Clawde-win.zip");
                using (var wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "Clawde-updater");
                    wc.DownloadFile("https://github.com/" + repo + "/releases/download/" + tag + "/Clawde-win.zip", zip);
                }
                string pkg = Path.Combine(tmp, "pkg");
                ZipFile.ExtractToDirectory(zip, pkg);
                if (!File.Exists(Path.Combine(pkg, @"Clawde\Clawde.exe"))) { M.Log("update: the download has no Clawde.exe"); return; }
                if (abandoned) return;
                Splash.Status = "installing " + tag;
                StopHub();
                foreach (var f in Directory.GetFiles(pkg, "*", SearchOption.AllDirectories))
                {
                    string rel = f.Substring(pkg.Length).TrimStart('\\');
                    string dst = Path.Combine(root, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    if (File.Exists(dst))
                    {
                        try { File.Delete(dst); }
                        catch { string old = dst + ".old"; try { if (File.Exists(old)) File.Delete(old); } catch { } File.Move(dst, old); }   // in use: move it aside
                    }
                    File.Copy(f, dst);
                }
                File.WriteAllText(Path.Combine(root, "version.txt"), tag);
                try { Directory.Delete(tmp, true); } catch { }
                applied = true;
                M.Log("update: installed " + tag);
            }
            catch (Exception e) { M.Log("update: skipped (" + e.Message + ")"); }
            finally { done = true; }
        }

        // the hub from the old build has to go so the new one can take its place
        static void StopHub()
        {
            string hub = Path.Combine(root, @"Arena\ArenaHub.exe");
            foreach (var p in Process.GetProcessesByName("ArenaHub"))
            {
                try { if (string.Equals(Path.GetFullPath(p.MainModule.FileName), Path.GetFullPath(hub), StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(2000); } } catch { }
            }
        }

        // leftovers from the last update
        static void Cleanup()
        {
            foreach (var d in new[] { Path.Combine(root, "Clawde"), Path.Combine(root, "Arena") })
                try { if (Directory.Exists(d)) foreach (var f in Directory.GetFiles(d, "*.old")) try { File.Delete(f); } catch { } } catch { }
        }
    }
}
#endif
