// A grown sheet is a lifetime's work, so it survives the spider being closed and opened again: saved with the spider
// every minute (and on quit), and put back where it was on start. Anchors are re-tied to whatever surface is at the
// same spot; one whose window has gone or moved comes loose, and the web settles (or sags, or tears) accordingly.

using System;
using System.Collections.Generic;
using System.IO;
using SpiderShared;

namespace DeskSpider
{
    partial class Game
    {
        string WebPath { get { return Path.Combine(BaseDir, "clawde_web_" + Name + ".json"); } }
        float webSaveT = 60; bool webLoaded;

        void UpdatePersist(float dt)
        {
            if (!webLoaded) { if (FrameNo > 3 && Br != null) { webLoaded = true; try { LoadWeb(); } catch (Exception ex) { M.Log("WEB restore failed: " + ex.Message); } } return; }
            webSaveT -= dt; if (webSaveT > 0) return; webSaveT = 60;
            SaveWeb();
        }

        public void SaveWeb()
        {
            try
            {
                var w = Br == null ? null : Br.MyWeb;
                if (w == null || !w.Grows || !w.Complete || w.Hub == null || w.Abandoned) { if (File.Exists(WebPath) && (w == null || w.Abandoned)) File.Delete(WebPath); return; }
                var idx = new Dictionary<Node, int>(); var nodes = new List<object>();
                foreach (var n in w.Nodes)
                {
                    if (!n.Active && !n.Pinned) continue;
                    idx[n] = nodes.Count;
                    nodes.Add(new object[] { Math.Round(n.P.X, 1), Math.Round(n.P.Y, 1), n.Pinned ? 1 : 0, n.Side });
                }
                var springs = new List<object>();
                foreach (var s in w.Springs)
                {
                    int a, b; if (!s.Active || !idx.TryGetValue(s.A, out a) || !idx.TryGetValue(s.B, out b)) continue;
                    springs.Add(new object[] { a, b, s.Kind, Math.Round(s.Rest, 2), Math.Round(Math.Min(86400, Time - s.Born)) });
                }
                Func<IEnumerable<Node>, List<int>> ids = list => { var l = new List<int>(); foreach (var n in list) { int i; if (idx.TryGetValue(n, out i)) l.Add(i); } return l; };
                var lines = new List<object>(); foreach (var kv in w.Lines) lines.Add(ids(kv.Value));
                int hub; if (!idx.TryGetValue(w.Hub, out hub)) return;
                var d = new Dictionary<string, object> {
                    { "hub", hub }, { "nodes", nodes }, { "springs", springs }, { "tube", ids(w.Tube) }, { "lines", lines },
                    { "verts", w.Verts == null ? new List<int>() : ids(w.Verts) },
                    { "target", Math.Round(w.Target) }, { "growr", Math.Round(w.GrowR) }, { "phase", w.Phase }, { "struct", w.Struct },
                    { "grown", w.GrownN }, { "kind", w.SiteKind ?? "" }, { "catches", w.Catches }, { "age", Math.Round(w.Age) }, { "wear", Math.Round(w.Wear, 3) } };
                int r2; if (w.Retreat2 != null && idx.TryGetValue(w.Retreat2, out r2)) d["r2"] = r2;
                File.WriteAllText(WebPath, J.Str(d));
            }
            catch (Exception ex) { M.Log("WEB save failed: " + ex.Message); }
        }

        void LoadWeb()
        {
            if (!File.Exists(WebPath) || Br.MyWeb != null) return;
            var d = J.Parse(File.ReadAllText(WebPath));
            var w = new Web(); w.Tangle = true; w.Advanced = true; w.Variant = "sheet"; w.Grows = true;
            var na = J.A(J.Get(d, "nodes")) ?? new object[0];
            var nodes = new Node[na.Length]; int loose = 0;
            for (int i = 0; i < na.Length; i++)
            {
                var a = J.A(na[i]); var n = w.AddNode(new V2((float)J.Num(a[0], 0), (float)J.Num(a[1], 0)));
                if (J.Num(a[2], 0) > 0)
                {
                    // tie it back to whatever surface is right there now
                    int side = (int)J.Num(a[3], 0); Seg on = null;
                    foreach (var s in World.Segs) { if (Math.Abs(s.Off(n.P)) > 2.5f) continue; float al = s.Along(n.P); if (al < s.A - 2 || al > s.B + 2) continue; on = s; if (s.Side == side) break; }
                    if (on != null) { n.Pinned = true; n.Hwnd = on.Hwnd; n.Side = on.Side; } else loose++;
                }
                nodes[i] = n;
            }
            foreach (var so in J.A(J.Get(d, "springs")) ?? new object[0])
            {
                var a = J.A(so); int ai = (int)J.Num(a[0], -1), bi = (int)J.Num(a[1], -1);
                if (ai < 0 || bi < 0 || ai >= nodes.Length || bi >= nodes.Length) continue;
                var s = w.AddSpring(nodes[ai], nodes[bi], (int)J.Num(a[2], 1));
                w.Activate(s, 1); s.Rest = (float)J.Num(a[3], s.Rest); s.Born = Time - (float)J.Num(a.Length > 4 ? a[4] : 3600, 3600);
                w.SheetS.Add(s); w.Link(s.A, s.B);
            }
            foreach (var n in w.Nodes) if (!n.Pinned) { w.SheetSet.Add(n); n.Home = n.P; n.HasHome = true; }
            int hub = J.I(d, "hub", -1); if (hub < 0 || hub >= nodes.Length) return;
            w.Hub = nodes[hub]; w.SheetMouth = w.Hub;
            foreach (var o in J.A(J.Get(d, "tube")) ?? new object[0]) { int i = (int)J.Num(o, -1); if (i >= 0 && i < nodes.Length) w.Tube.Add(nodes[i]); }
            foreach (var lo in J.A(J.Get(d, "lines")) ?? new object[0])
            {
                var l = new List<Node>(); int id = ++w.LineN;
                foreach (var o in J.A(lo) ?? new object[0]) { int i = (int)J.Num(o, -1); if (i >= 0 && i < nodes.Length) { l.Add(nodes[i]); if (!nodes[i].Pinned) w.LineOf[nodes[i]] = id; } }
                if (l.Count > 1) w.Lines[id] = l;
            }
            w.Verts = new List<Node>(); foreach (var o in J.A(J.Get(d, "verts")) ?? new object[0]) { int i = (int)J.Num(o, -1); if (i >= 0 && i < nodes.Length) w.Verts.Add(nodes[i]); }
            w.SurfEdge = new bool[w.Verts.Count]; w.Frame = new List<Spring>[w.Verts.Count];
            for (int i = 0; i < w.Verts.Count; i++) { w.SurfEdge[i] = true; w.Frame[i] = new List<Spring>(); }
            w.Target = (float)J.D(d, "target", 200); w.GrowR = (float)J.D(d, "growr", 0); w.Phase = J.I(d, "phase", 0); w.Struct = J.I(d, "struct", 0);
            w.GrownN = J.I(d, "grown", 0); w.SiteKind = J.S(d, "kind"); w.Catches = J.I(d, "catches", 0); w.Age = (float)J.D(d, "age", 0); w.Wear = (float)J.D(d, "wear", 0);
            int ri = J.I(d, "r2", -1); if (ri >= 0 && ri < nodes.Length) w.Retreat2 = nodes[ri];
            w.Complete = true; w.BuiltT = Time; w.OnLay = ChargeSilk;
            if (w.Hub != null && w.GrowR > w.Extent() + 200) { w.GrowR = Math.Max(110, w.Extent() + 70); w.Phase = 0; }   // windows may have moved on
            AddWeb(w);
            Br.MyWeb = w;
            M.Log("WEB restored: its sheet of " + w.ActiveCount() + " threads" + (loose > 0 ? ", " + loose + " anchors came loose (their windows moved)" : ""));
        }
    }
}
