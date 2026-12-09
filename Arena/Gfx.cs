// Shared low-level pieces: vector math, Win32 interop and the per-pixel-alpha layered canvas.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace SpiderShared
{
    // ------------------------------------------------------------------ math
    public struct V2
    {
        public float X, Y;
        public V2(float x, float y) { X = x; Y = y; }
        public static V2 operator +(V2 a, V2 b) { return new V2(a.X + b.X, a.Y + b.Y); }
        public static V2 operator -(V2 a, V2 b) { return new V2(a.X - b.X, a.Y - b.Y); }
        public static V2 operator -(V2 a) { return new V2(-a.X, -a.Y); }
        public static V2 operator *(V2 a, float s) { return new V2(a.X * s, a.Y * s); }
        public static V2 operator *(float s, V2 a) { return new V2(a.X * s, a.Y * s); }
        public static V2 operator /(V2 a, float s) { return new V2(a.X / s, a.Y / s); }
        public float Len { get { return (float)Math.Sqrt(X * X + Y * Y); } }
        public float Len2 { get { return X * X + Y * Y; } }
        public V2 Norm() { float l = Len; return l > 1e-6f ? new V2(X / l, Y / l) : new V2(0, 0); }
        public V2 Right() { return new V2(-Y, X); }
        public float Angle { get { return (float)Math.Atan2(Y, X); } }
        public V2 Rot(float a) { float c = (float)Math.Cos(a), s = (float)Math.Sin(a); return new V2(X * c - Y * s, X * s + Y * c); }
        public static V2 FromAngle(float a) { return new V2((float)Math.Cos(a), (float)Math.Sin(a)); }
        public static float Dot(V2 a, V2 b) { return a.X * b.X + a.Y * b.Y; }
        public static float Cross(V2 a, V2 b) { return a.X * b.Y - a.Y * b.X; }
        public static V2 Lerp(V2 a, V2 b, float t) { return new V2(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t); }
        public static float Dist(V2 a, V2 b) { float dx = a.X - b.X, dy = a.Y - b.Y; return (float)Math.Sqrt(dx * dx + dy * dy); }
    }

    // ------------------------------------------------------------------ native
    public static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLEND { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public int biSize, biWidth, biHeight; public short biPlanes, biBitCount;
            public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
        }
        [StructLayout(LayoutKind.Sequential)]
        public struct ULWINFO
        {
            public int cbSize; public IntPtr hdcDst, pptDst, psize, hdcSrc, pptSrc; public int crKey;
            public IntPtr pblend; public int dwFlags; public IntPtr prcDirty;
        }
        [StructLayout(LayoutKind.Sequential)]
        public struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public POINT pt; }

        public delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
        public delegate bool MonitorEnumProc(IntPtr hMon, IntPtr hdc, ref RECT r, IntPtr d);

        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc p, IntPtr l);
        [DllImport("user32.dll")] public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc p, IntPtr d);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll")] public static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int sz);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int sz);
        [DllImport("dwmapi.dll")] public static extern int DwmFlush();
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int k);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr sec, uint off);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("user32.dll")] public static extern bool UpdateLayeredWindowIndirect(IntPtr h, ref ULWINFO info);
        [DllImport("user32.dll")] public static extern bool PeekMessage(out MSG m, IntPtr h, uint a, uint b, uint r);
        [DllImport("winmm.dll")] public static extern int timeBeginPeriod(int p);
    }

    // ------------------------------------------------------------------ pixel canvas (per-pixel alpha layered window)
    public unsafe class Canvas
    {
        public int W, H, OX, OY;
        public uint* Px;
        IntPtr bmp, dc, old;
        public int X0, Y0, X1, Y1;
        int pX0, pY0, pX1 = -1, pY1 = -1;
        bool first = true;
        public bool Halo;
        uint curCol, curHalo;

#if MAC
        public void Create(int ox, int oy, int w, int h)
        {
            Free();
            OX = ox; OY = oy; W = w; H = h;
            bits = Marshal.AllocHGlobal(w * h * 4);
            Px = (uint*)bits;
            for (long i = 0, n = (long)w * h; i < n; i++) Px[i] = 0;
            first = true; pX0 = 0; pY0 = 0; pX1 = -1; pY1 = -1;
            ResetBox();
        }
        IntPtr bits;
        public void Free() { if (bits != IntPtr.Zero) { Marshal.FreeHGlobal(bits); bits = IntPtr.Zero; Px = null; } }
        void ResetBox() { X0 = int.MaxValue; Y0 = int.MaxValue; X1 = -1; Y1 = -1; }
        public void BeginFrame()
        {
            if (pX1 >= pX0)
                for (int y = pY0; y <= pY1; y++) { uint* row = Px + y * W; for (int x = pX0; x <= pX1; x++) row[x] = 0; }
            ResetBox();
        }
        public void Present(IntPtr hwnd)
        {
            bool curEmpty = X1 < X0, prevEmpty = pX1 < pX0;
            if (!first && curEmpty && prevEmpty) return;
            MacPlat.Present(hwnd, Px, W, H);
            first = false;
            pX0 = X0; pY0 = Y0; pX1 = X1; pY1 = Y1;
        }
#else
        public void Create(int ox, int oy, int w, int h)
        {
            Free();
            OX = ox; OY = oy; W = w; H = h;
            var bi = new Native.BITMAPINFOHEADER();
            bi.biSize = 40; bi.biWidth = w; bi.biHeight = -h; bi.biPlanes = 1; bi.biBitCount = 32;
            IntPtr sdc = Native.GetDC(IntPtr.Zero);
            dc = Native.CreateCompatibleDC(sdc);
            Native.ReleaseDC(IntPtr.Zero, sdc);
            IntPtr bits;
            bmp = Native.CreateDIBSection(dc, ref bi, 0, out bits, IntPtr.Zero, 0);
            old = Native.SelectObject(dc, bmp);
            Px = (uint*)bits;
            first = true; pX0 = 0; pY0 = 0; pX1 = -1; pY1 = -1;
            ResetBox();
        }
        public void Free()
        {
            if (dc != IntPtr.Zero) { Native.SelectObject(dc, old); Native.DeleteObject(bmp); Native.DeleteDC(dc); dc = IntPtr.Zero; }
        }
        void ResetBox() { X0 = int.MaxValue; Y0 = int.MaxValue; X1 = -1; Y1 = -1; }

        public void BeginFrame()
        {
            if (pX1 >= pX0)
                for (int y = pY0; y <= pY1; y++) { uint* row = Px + y * W; for (int x = pX0; x <= pX1; x++) row[x] = 0; }
            ResetBox();
        }

        public void Present(IntPtr hwnd)
        {
            bool curEmpty = X1 < X0, prevEmpty = pX1 < pX0;
            if (!first && curEmpty && prevEmpty) return;
            int ux0 = int.MaxValue, uy0 = int.MaxValue, ux1 = -1, uy1 = -1;
            if (!curEmpty) { ux0 = X0; uy0 = Y0; ux1 = X1; uy1 = Y1; }
            if (!prevEmpty) { ux0 = Math.Min(ux0, pX0); uy0 = Math.Min(uy0, pY0); ux1 = Math.Max(ux1, pX1); uy1 = Math.Max(uy1, pY1); }
            Native.POINT ptDst; ptDst.X = OX; ptDst.Y = OY;
            Native.SIZE sz; sz.W = W; sz.H = H;
            Native.POINT ptSrc; ptSrc.X = 0; ptSrc.Y = 0;
            Native.BLEND bf; bf.Op = 0; bf.Flags = 0; bf.Alpha = 255; bf.Format = 1;
            Native.RECT dirty; dirty.L = Math.Max(0, ux0); dirty.T = Math.Max(0, uy0); dirty.R = Math.Min(W, ux1 + 1); dirty.B = Math.Min(H, uy1 + 1);
            var info = new Native.ULWINFO();
            info.cbSize = Marshal.SizeOf(typeof(Native.ULWINFO));
            info.pptDst = (IntPtr)(&ptDst); info.psize = (IntPtr)(&sz); info.hdcSrc = dc; info.pptSrc = (IntPtr)(&ptSrc);
            info.pblend = (IntPtr)(&bf); info.dwFlags = 2;
            info.prcDirty = (first || dirty.R <= dirty.L) ? IntPtr.Zero : (IntPtr)(&dirty);
            Native.UpdateLayeredWindowIndirect(hwnd, ref info);
            first = false;
            pX0 = X0; pY0 = Y0; pX1 = X1; pY1 = Y1;
        }
#endif

        void Mark(int x, int y) { if (x < X0) X0 = x; if (x > X1) X1 = x; if (y < Y0) Y0 = y; if (y > Y1) Y1 = y; }

        public void Put(int x, int y, uint c)
        {
            x -= OX; y -= OY;
            if ((uint)x >= (uint)W || (uint)y >= (uint)H) return;
            uint sa = c >> 24; if (sa == 0) return;
            uint* p = Px + y * W + x;
            if (sa == 255) *p = c;
            else
            {
                uint d = *p, ia = 255 - sa;
                *p = c + ((((d & 0x00FF00FFu) * ia) >> 8) & 0x00FF00FFu) + ((((d >> 8) & 0x00FF00FFu) * ia) & 0xFF00FF00u);
            }
            Mark(x, y);
        }
        void PutMax(int x, int y, uint c)
        {
            x -= OX; y -= OY;
            if ((uint)x >= (uint)W || (uint)y >= (uint)H) return;
            uint* p = Px + y * W + x;
            if ((*p >> 24) < (c >> 24)) { *p = c; Mark(x, y); }
        }
        void HitPx(int x, int y)
        {
            x -= OX; y -= OY;
            if ((uint)x >= (uint)W || (uint)y >= (uint)H) return;
            uint* p = Px + y * W + x;
            if (*p == 0) { *p = 0x01000000u; Mark(x, y); }
        }
        void Plot(int x, int y)
        {
            if (Halo)
            {
                if (curHalo != 0) { PutMax(x + 1, y, curHalo); PutMax(x - 1, y, curHalo); PutMax(x, y + 1, curHalo); PutMax(x, y - 1, curHalo); }
            }
            else Put(x, y, curCol);
        }
        public void Line(V2 a, V2 b, uint col, uint halo)
        {
            curCol = col; curHalo = halo;
            int x0 = (int)Math.Floor(a.X + 0.5f), y0 = (int)Math.Floor(a.Y + 0.5f);
            int x1 = (int)Math.Floor(b.X + 0.5f), y1 = (int)Math.Floor(b.Y + 0.5f);
            int dx = Math.Abs(x1 - x0), dy = -Math.Abs(y1 - y0);
            if (dx > 8000 || dy < -8000) return;
            int sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, err = dx + dy;
            while (true)
            {
                Plot(x0, y0);
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 >= dy) { err += dy; x0 += sx; }
                if (e2 <= dx) { err += dx; y0 += sy; }
            }
        }
        public void Dot(V2 a, uint col, uint halo)
        {
            curCol = col; curHalo = halo;
            Plot((int)Math.Floor(a.X + 0.5f), (int)Math.Floor(a.Y + 0.5f));
        }
        public void Ellipse(V2 c, V2 ax, V2 ay, float rx, float ry, int n, uint col, uint halo)
        {
            V2 prev = c + ax * rx;
            for (int i = 1; i <= n; i++)
            {
                float a = (float)(i * 2 * Math.PI / n);
                V2 p = c + ax * ((float)Math.Cos(a) * rx) + ay * ((float)Math.Sin(a) * ry);
                Line(prev, p, col, halo); prev = p;
            }
        }
        // a solid ellipse (only in the colour pass: the outline drawn over it carries the halo)
        public void FillEllipse(V2 c, V2 ax, V2 ay, float rx, float ry, uint col)
        {
            if (Halo || rx < 0.5f || ry < 0.5f) return;
            float R = Math.Max(rx, ry);
            int x0 = (int)Math.Floor(c.X - R), x1 = (int)Math.Ceiling(c.X + R), y0 = (int)Math.Floor(c.Y - R), y1 = (int)Math.Ceiling(c.Y + R);
            float irx = 1 / (rx * rx), iry = 1 / (ry * ry);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x - c.X, dy = y - c.Y;
                    float u = dx * ax.X + dy * ax.Y, v = dx * ay.X + dy * ay.Y;
                    if (u * u * irx + v * v * iry <= 1) Put(x, y, col);
                }
        }
        public void HitDisc(V2 c, int r)
        {
            int cx = (int)c.X, cy = (int)c.Y;
            for (int dy = -r; dy <= r; dy++) for (int dx = -r; dx <= r; dx++) if (dx * dx + dy * dy <= r * r) HitPx(cx + dx, cy + dy);
        }
        public static uint Col(int a, int r, int g, int b)
        {
            return ((uint)a << 24) | ((uint)(r * a / 255) << 16) | ((uint)(g * a / 255) << 8) | (uint)(b * a / 255);
        }
    }

}
