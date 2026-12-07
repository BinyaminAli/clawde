// macOS platform layer: everything Clawde needs from the OS, done through the Objective-C runtime and CoreGraphics
// directly (no UI framework). Apple Silicon only (arm64: struct returns go through plain objc_msgSend).
//  - transparent, borderless, click-through overlay windows above everything, on every Space
//  - presenting a BGRA pixel buffer into a window (as a CGImage on the content view's layer)
//  - screens and the on-screen window list (CGWindowListCopyWindowInfo: bounds need no permission)
//  - mouse position and left button state
//  - a menu-bar item with the tray menu
// Coordinates handed to the game are points, origin at the top-left of the main display, y down (like Windows).
#if MAC
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace SpiderShared
{
    public struct CGPoint { public double X, Y; }
    public struct CGSize { public double W, H; }
    public struct CGRect { public double X, Y, W, H; public CGRect(double x, double y, double w, double h) { X = x; Y = y; W = w; H = h; } }

    public class MacWin { public long Id; public int Pid; public string Owner; public double L, T, R, B; }

    public static unsafe class MacPlat
    {
        const string ObjCLib = "/usr/lib/libobjc.A.dylib";
        const string CGLib = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
        const string CFLib = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
        const string AppKitLib = "/System/Library/Frameworks/AppKit.framework/AppKit";
        const string QCLib = "/System/Library/Frameworks/QuartzCore.framework/QuartzCore";

        [DllImport(ObjCLib)] static extern IntPtr objc_getClass(string name);
        [DllImport(ObjCLib)] static extern IntPtr sel_registerName(string name);
        [DllImport(ObjCLib)] static extern IntPtr objc_allocateClassPair(IntPtr super, string name, IntPtr extra);
        [DllImport(ObjCLib)] static extern void objc_registerClassPair(IntPtr cls);
        [DllImport(ObjCLib)] [return: MarshalAs(UnmanagedType.I1)] static extern bool class_addMethod(IntPtr cls, IntPtr sel, IntPtr imp, string types);

        [DllImport(ObjCLib, EntryPoint = "objc_msgSend")] static extern IntPtr Msg(IntPtr r, IntPtr s);
        [DllImport(ObjCLib, EntryPoint = "objc_msgSend")] static extern IntPtr Msg(IntPtr r, IntPtr s, IntPtr a);
        [DllImport(ObjCLib, EntryPoint = "objc_msgSend")] static extern IntPtr Msg(IntPtr r, IntPtr s, IntPtr a, IntPtr b);
        [DllImport(ObjCLib, EntryPoint = "objc_msgSend")] static extern IntPtr Msg(IntPtr r, IntPtr s, IntPtr a, IntPtr b, IntPtr c);
        [DllImport(ObjCLib, EntryPoint = "objc_msgSend")] static extern IntPtr MsgL(IntPtr r, IntPtr s, long a);
        [DllImport(ObjCLib, EntryPoint = "objc_msgSend")] static extern IntPtr MsgD(IntPtr r, IntPtr s, double a);
        [DllImport(ObjCLib, EntryPoint = "objc_msgSend")] static extern IntPtr MsgB(IntPtr r, IntPtr s, [MarshalAs(UnmanagedType.I1)] bool a);
        [DllImport(ObjCLib, EntryPoint = "objc_msgSend")] static extern IntPtr MsgS(IntPtr r, IntPtr s, string a);
        [DllImport(ObjCLib, EntryPoint = "objc_msgSend")] static extern IntPtr MsgRB(IntPtr r, IntPtr s, CGRect rect, [MarshalAs(UnmanagedType.I1)] bool display);
        [DllImport(ObjCLib, EntryPoint = "objc_msgSend")] static extern IntPtr MsgInitWin(IntPtr r, IntPtr s, CGRect rect, ulong style, ulong backing, [MarshalAs(UnmanagedType.I1)] bool defer);
        [DllImport(ObjCLib, EntryPoint = "objc_msgSend")] static extern IntPtr MsgNextEvent(IntPtr r, IntPtr s, ulong mask, IntPtr until, IntPtr mode, [MarshalAs(UnmanagedType.I1)] bool dequeue);
        [DllImport(ObjCLib, EntryPoint = "objc_msgSend")] static extern IntPtr MsgItem(IntPtr r, IntPtr s, IntPtr title, IntPtr action, IntPtr key);
        [DllImport(ObjCLib, EntryPoint = "objc_msgSend")] static extern long MsgRetL(IntPtr r, IntPtr s);
        [DllImport(ObjCLib, EntryPoint = "objc_msgSend")] static extern ulong MsgRetUL(IntPtr r, IntPtr s);
        [DllImport(ObjCLib, EntryPoint = "objc_msgSend")] static extern CGRect MsgRetRect(IntPtr r, IntPtr s);
        [DllImport(ObjCLib, EntryPoint = "objc_msgSend")] static extern CGPoint MsgRetPoint(IntPtr r, IntPtr s);
        [DllImport(ObjCLib, EntryPoint = "objc_msgSend")] static extern IntPtr MsgIdx(IntPtr r, IntPtr s, ulong i);

        [DllImport(CGLib)] static extern IntPtr CGWindowListCopyWindowInfo(uint option, uint relativeTo);
        [DllImport(CGLib)] [return: MarshalAs(UnmanagedType.I1)] static extern bool CGRectMakeWithDictionaryRepresentation(IntPtr dict, out CGRect rect);
        [DllImport(CGLib)] static extern IntPtr CGColorSpaceCreateDeviceRGB();
        [DllImport(CGLib)] static extern IntPtr CGBitmapContextCreate(IntPtr data, IntPtr w, IntPtr h, IntPtr bpc, IntPtr bpr, IntPtr cs, uint info);
        [DllImport(CGLib)] static extern IntPtr CGBitmapContextCreateImage(IntPtr ctx);
        [DllImport(CGLib)] static extern void CGContextRelease(IntPtr ctx);
        [DllImport(CGLib)] static extern void CGImageRelease(IntPtr img);
        [DllImport(CFLib)] static extern long CFArrayGetCount(IntPtr a);
        [DllImport(CFLib)] static extern IntPtr CFArrayGetValueAtIndex(IntPtr a, long i);
        [DllImport(CFLib)] static extern IntPtr CFDictionaryGetValue(IntPtr d, IntPtr key);
        [DllImport(CFLib)] [return: MarshalAs(UnmanagedType.I1)] static extern bool CFNumberGetValue(IntPtr n, long type, out long v);
        [DllImport(CFLib, EntryPoint = "CFNumberGetValue")] [return: MarshalAs(UnmanagedType.I1)] static extern bool CFNumberGetDouble(IntPtr n, long type, out double v);
        [DllImport(CFLib)] static extern IntPtr CFStringCreateWithCString(IntPtr alloc, string s, uint enc);
        [DllImport(CFLib)] [return: MarshalAs(UnmanagedType.I1)] static extern bool CFStringGetCString(IntPtr s, byte[] buf, long size, uint enc);
        [DllImport(CFLib)] static extern void CFRelease(IntPtr o);

        static IntPtr Cls(string n) { return objc_getClass(n); }
        static IntPtr Sel(string n) { return sel_registerName(n); }
        static IntPtr NSStr(string s) { return MsgS(Cls("NSString"), Sel("stringWithUTF8String:"), s); }

        static IntPtr app, defaultMode, distantPast, colorSpace;
        static IntPtr kLayer, kBounds, kNumber, kPid, kOwner, kAlpha;
        static int myPid;
        public static bool Ready;

        public static void Init()
        {
            if (Ready) return;
            app = Msg(Cls("NSApplication"), Sel("sharedApplication"));
            MsgL(app, Sel("setActivationPolicy:"), 1);                  // accessory: no Dock icon, no menu bar takeover
            Msg(app, Sel("finishLaunching"));
            defaultMode = NSStr("kCFRunLoopDefaultMode"); Msg(defaultMode, Sel("retain"));
            distantPast = Msg(Cls("NSDate"), Sel("distantPast")); Msg(distantPast, Sel("retain"));
            colorSpace = CGColorSpaceCreateDeviceRGB();
            kLayer = CFS("kCGWindowLayer"); kBounds = CFS("kCGWindowBounds"); kNumber = CFS("kCGWindowNumber");
            kPid = CFS("kCGWindowOwnerPID"); kOwner = CFS("kCGWindowOwnerName"); kAlpha = CFS("kCGWindowAlpha");
            myPid = System.Diagnostics.Process.GetCurrentProcess().Id;
            mainThread = Thread.CurrentThread.ManagedThreadId;
            Ready = true;
            RefreshScreens();
        }
        static IntPtr CFS(string s) { return CFStringCreateWithCString(IntPtr.Zero, s, 0x08000100); }

        // ---------------- event pump (call every frame on the main thread)
        public static void Pump()
        {
            for (int i = 0; i < 64; i++)
            {
                IntPtr ev = MsgNextEvent(app, Sel("nextEventMatchingMask:untilDate:inMode:dequeue:"), ulong.MaxValue, distantPast, defaultMode, true);
                if (ev == IntPtr.Zero) break;
                Msg(app, Sel("sendEvent:"), ev);
            }
        }

        // ---------------- screens (main thread refreshes; any thread reads the cache)
        static int mainThread;
        static double mainH = 1080;
        static List<double[]> screens = new List<double[]>();
        static readonly object scrLock = new object();

        public static void RefreshScreens()
        {
            var arr = Msg(Cls("NSScreen"), Sel("screens"));
            long n = MsgRetL(arr, Sel("count"));
            var l = new List<double[]>();
            double mh = mainH;
            for (long i = 0; i < n; i++)
            {
                var scr = MsgIdx(arr, Sel("objectAtIndex:"), (ulong)i);
                CGRect f = MsgRetRect(scr, Sel("frame"));
                if (i == 0) mh = f.H;
                l.Add(new double[] { f.X, f.Y, f.W, f.H });
            }
            var o = new List<double[]>();
            foreach (var f in l) o.Add(new double[] { f[0], mh - (f[1] + f[3]), f[0] + f[2], mh - f[1] });   // to top-left origin
            lock (scrLock) { mainH = mh; screens = o; }
        }

        /// <summary>Screens as [left, top, right, bottom] in top-left points.</summary>
        public static List<double[]> Screens() { lock (scrLock) return new List<double[]>(screens); }

        // ---------------- other apps' windows, front to back
        public static List<MacWin> Windows()
        {
            var res = new List<MacWin>();
            if (!Ready) return res;
            IntPtr arr = CGWindowListCopyWindowInfo(1 | 16, 0);          // on-screen only, no desktop elements
            if (arr == IntPtr.Zero) return res;
            try
            {
                long n = CFArrayGetCount(arr);
                var buf = new byte[256];
                for (long i = 0; i < n; i++)
                {
                    IntPtr d = CFArrayGetValueAtIndex(arr, i);
                    long layer = Num(d, kLayer), pid = Num(d, kPid);
                    if (layer != 0 || pid == myPid) continue;                // normal app windows only, never our own
                    IntPtr a = CFDictionaryGetValue(d, kAlpha);
                    double alpha = 1; if (a != IntPtr.Zero) CFNumberGetDouble(a, 13, out alpha);
                    if (alpha < 0.05) continue;
                    IntPtr b = CFDictionaryGetValue(d, kBounds); CGRect r;
                    if (b == IntPtr.Zero || !CGRectMakeWithDictionaryRepresentation(b, out r)) continue;
                    var w = new MacWin(); w.Id = Num(d, kNumber); w.Pid = (int)pid; w.L = r.X; w.T = r.Y; w.R = r.X + r.W; w.B = r.Y + r.H;
                    IntPtr on = CFDictionaryGetValue(d, kOwner);
                    w.Owner = "";
                    if (on != IntPtr.Zero && CFStringGetCString(on, buf, buf.Length, 0x08000100))
                    { int len = Array.IndexOf(buf, (byte)0); w.Owner = System.Text.Encoding.UTF8.GetString(buf, 0, len < 0 ? buf.Length : len); }
                    res.Add(w);
                }
            }
            finally { CFRelease(arr); }
            return res;
        }
        static long Num(IntPtr d, IntPtr key) { IntPtr v = CFDictionaryGetValue(d, key); long x = 0; if (v != IntPtr.Zero) CFNumberGetValue(v, 4, out x); return x; }

        // ---------------- mouse
        public static void Cursor(out double x, out double y)
        {
            CGPoint p = MsgRetPoint(Cls("NSEvent"), Sel("mouseLocation"));
            double mh; lock (scrLock) mh = mainH;
            x = p.X; y = mh - p.Y;
        }
        public static bool LeftDown() { return (MsgRetUL(Cls("NSEvent"), Sel("pressedMouseButtons")) & 1) != 0; }

        // ---------------- overlay windows
        class Ov { public IntPtr Win, View, Layer; public byte[] Pending; public int W, H; public bool Dirty; public bool Through = true; public double L, T, R, B; public bool MoveDirty; }
        static readonly Dictionary<long, Ov> ovs = new Dictionary<long, Ov>();
        static long nextOv = 1;
        static readonly object ovLock = new object();

        /// <summary>Creates an overlay (on the main thread) and returns its handle.</summary>
        public static IntPtr CreateOverlay()
        {
            var o = new Ov();
            CGRect r = new CGRect(0, 0, 100, 100);
            IntPtr w = Msg(Cls("NSWindow"), Sel("alloc"));
            w = MsgInitWin(w, Sel("initWithContentRect:styleMask:backing:defer:"), r, 0, 2, false);   // borderless, buffered
            MsgB(w, Sel("setOpaque:"), false);
            Msg(w, Sel("setBackgroundColor:"), Msg(Cls("NSColor"), Sel("clearColor")));
            MsgB(w, Sel("setHasShadow:"), false);
            MsgL(w, Sel("setLevel:"), 25);                                       // status-window level: above normal windows
            MsgL(w, Sel("setCollectionBehavior:"), 1 | 16 | 256);               // all Spaces, stationary, beside full-screen apps
            MsgB(w, Sel("setIgnoresMouseEvents:"), true);
            MsgB(w, Sel("setReleasedWhenClosed:"), false);
            IntPtr v = Msg(w, Sel("contentView"));
            MsgB(v, Sel("setWantsLayer:"), true);
            o.Win = w; o.View = v; o.Layer = Msg(v, Sel("layer"));
            Msg(o.Layer, Sel("setContentsGravity:"), NSStr("resize"));
            Msg(w, Sel("orderFrontRegardless"));
            long id;
            lock (ovLock) { id = nextOv++; ovs[id] = o; }
            return new IntPtr(id);
        }

        /// <summary>Moves/resizes an overlay to a top-left-origin rectangle (any thread; applied at the next Flush).</summary>
        public static void SetFrame(IntPtr h, double l, double t, double r, double b)
        {
            lock (ovLock) { Ov o; if (!ovs.TryGetValue(h.ToInt64(), out o)) return; o.L = l; o.T = t; o.R = r; o.B = b; o.MoveDirty = true; }
        }

        public static void SetClickThrough(IntPtr h, bool through)
        {
            lock (ovLock) { Ov o; if (!ovs.TryGetValue(h.ToInt64(), out o) || o.Through == through) return; o.Through = through; o.MoveDirty = true; }
        }

        /// <summary>Hands over a finished frame (premultiplied BGRA). Any thread; shown at the next Flush.</summary>
        public static void Present(IntPtr h, uint* px, int w, int hgt)
        {
            Ov o;
            lock (ovLock) { if (!ovs.TryGetValue(h.ToInt64(), out o)) return; }
            int n = w * hgt * 4;
            lock (o)
            {
                if (o.Pending == null || o.Pending.Length != n) o.Pending = new byte[n];
                Marshal.Copy((IntPtr)px, o.Pending, 0, n);
                o.W = w; o.H = hgt; o.Dirty = true;
            }
        }

        /// <summary>Applies pending frames and window moves. Main thread only.</summary>
        public static void Flush()
        {
            List<Ov> all;
            lock (ovLock) all = new List<Ov>(ovs.Values);
            double mh; lock (scrLock) mh = mainH;
            foreach (var o in all)
            {
                bool move; double l, t, r, b; bool through;
                lock (ovLock) { move = o.MoveDirty; o.MoveDirty = false; l = o.L; t = o.T; r = o.R; b = o.B; through = o.Through; }
                if (move)
                {
                    if (r > l && b > t) MsgRB(o.Win, Sel("setFrame:display:"), new CGRect(l, mh - b, r - l, b - t), false);
                    MsgB(o.Win, Sel("setIgnoresMouseEvents:"), through);
                    Msg(o.Win, Sel("orderFrontRegardless"));
                }
                IntPtr img = IntPtr.Zero;
                lock (o)
                {
                    if (!o.Dirty || o.Pending == null) continue;
                    o.Dirty = false;
                    fixed (byte* p = o.Pending)
                    {
                        // BGRA little-endian, premultiplied alpha first == what the Windows layered path uses
                        IntPtr ctx = CGBitmapContextCreate((IntPtr)p, (IntPtr)o.W, (IntPtr)o.H, (IntPtr)8, (IntPtr)(o.W * 4), colorSpace, 2 | (2 << 12));
                        if (ctx != IntPtr.Zero) { img = CGBitmapContextCreateImage(ctx); CGContextRelease(ctx); }
                    }
                }
                if (img == IntPtr.Zero) continue;
                IntPtr cat = Cls("CATransaction");
                Msg(cat, Sel("begin")); MsgB(cat, Sel("setDisableActions:"), true);
                Msg(o.Layer, Sel("setContents:"), img);
                Msg(cat, Sel("commit"));
                CGImageRelease(img);
            }
        }

        // ---------------- menu-bar menu
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void MenuImp(IntPtr self, IntPtr sel, IntPtr sender);
        static MenuImp menuImp;                // kept alive for the life of the process
        static IntPtr target, statusItem;
        static readonly List<Action> actions = new List<Action>();

        static void OnMenu(IntPtr self, IntPtr sel, IntPtr sender)
        {
            long tag = MsgRetL(sender, Sel("tag"));
            if (tag >= 0 && tag < actions.Count) { try { actions[(int)tag](); } catch (Exception e) { Console.Error.WriteLine(e); } }
        }

        static void EnsureTarget()
        {
            if (target != IntPtr.Zero) return;
            IntPtr cls = objc_allocateClassPair(Cls("NSObject"), "ClawdeMenuTarget", IntPtr.Zero);
            menuImp = OnMenu;
            class_addMethod(cls, Sel("clawdeMenu:"), Marshal.GetFunctionPointerForDelegate(menuImp), "v@:@");
            objc_registerClassPair(cls);
            target = Msg(Msg(cls, Sel("alloc")), Sel("init"));
        }

        public static IntPtr NewMenu() { EnsureTarget(); IntPtr m = Msg(Msg(Cls("NSMenu"), Sel("alloc")), Sel("init")); MsgB(m, Sel("setAutoenablesItems:"), false); return m; }

        public static IntPtr AddItem(IntPtr menu, string title, Action a)
        {
            EnsureTarget();
            IntPtr it = MsgItem(Msg(Cls("NSMenuItem"), Sel("alloc")), Sel("initWithTitle:action:keyEquivalent:"), NSStr(title), Sel("clawdeMenu:"), NSStr(""));
            Msg(it, Sel("setTarget:"), target);
            MsgL(it, Sel("setTag:"), actions.Count); actions.Add(a);
            MsgB(it, Sel("setEnabled:"), true);
            Msg(menu, Sel("addItem:"), it);
            return it;
        }

        public static IntPtr AddSubmenu(IntPtr menu, string title)
        {
            IntPtr it = MsgItem(Msg(Cls("NSMenuItem"), Sel("alloc")), Sel("initWithTitle:action:keyEquivalent:"), NSStr(title), IntPtr.Zero, NSStr(""));
            IntPtr sub = NewMenu();
            Msg(it, Sel("setSubmenu:"), sub);
            Msg(menu, Sel("addItem:"), it);
            return sub;
        }

        public static void AddSeparator(IntPtr menu) { Msg(menu, Sel("addItem:"), Msg(Cls("NSMenuItem"), Sel("separatorItem"))); }

        public static void SetChecked(IntPtr item, bool on) { MsgL(item, Sel("setState:"), on ? 1 : 0); }

        public static void InstallStatusMenu(string title, IntPtr menu)
        {
            IntPtr bar = Msg(Cls("NSStatusBar"), Sel("systemStatusBar"));
            statusItem = MsgD(bar, Sel("statusItemWithLength:"), -1);
            Msg(statusItem, Sel("retain"));
            IntPtr button = Msg(statusItem, Sel("button"));
            Msg(button, Sel("setTitle:"), NSStr(title));
            Msg(statusItem, Sel("setMenu:"), menu);
        }

        public static void Quit() { Environment.Exit(0); }
    }
}
#endif
