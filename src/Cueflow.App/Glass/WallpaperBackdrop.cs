using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cueflow.Core;
using Cueflow.Light;
using Cueflow.Wallpaper;
using Microsoft.Win32;
using PixelFormat = System.Drawing.Imaging.PixelFormat;

namespace Cueflow.Liquid;

/// <summary>
/// What the desktop shows on each monitor, redrawn the way Windows draws it (per-monitor wallpaper, fill/fit/
/// stretch/centre/tile/span, background colour), so glass on the desktop layer can bend the real wallpaper.
/// A browser never lets a page read the pixels behind it and neither does Windows; like the kit's WebGL route,
/// the glass bends what it can redraw. Built off the UI thread and cached until the wallpaper or displays change.
/// </summary>
internal static class WallpaperBackdrop
{
    public static event Action? Changed;

    private static readonly ConcurrentDictionary<string, BackdropImage> Cache = new();
    private static readonly ConcurrentDictionary<string, Task> Building = new();
    private static int _generation;
    private static bool _hooked;

    private static string Key(MonitorInfo m) => $"{m.Left},{m.Top},{m.Width},{m.Height}";

    /// <summary>The monitor's wallpaper, or null while it is being built (<paramref name="ready"/> runs on the UI thread then).</summary>
    public static BackdropImage? For(MonitorInfo m, Action ready)
    {
        Hook();
        var key = Key(m);
        if (Cache.TryGetValue(key, out var img)) return img;
        int gen = _generation;
        var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        Building.GetOrAdd(key, k0 => Task.Run(() =>
        {
            try
            {
                var built = Build(m);
                if (built is not null && gen == _generation) Cache[key] = built;
            }
            catch (Exception ex) { Log.Warn($"Glass backdrop: {ex.Message}"); }
            finally { Building.TryRemove(key, out _); }
        }));
        Building.TryGetValue(key, out var task);
        (task ?? Task.CompletedTask).ContinueWith(_ => dispatcher?.BeginInvoke(ready));
        return null;
    }

    private static System.Windows.Threading.Dispatcher? _ui;

    private static void Hook()
    {
        if (_hooked) return;
        _hooked = true;
        _ui = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        // Only a new wallpaper (or display layout) matters; "General" fires for many unrelated settings.
        SystemEvents.UserPreferenceChanged += (_, e) => { if (e.Category == UserPreferenceCategory.Desktop) Invalidate(); };
        SystemEvents.DisplaySettingsChanged += (_, _) => Invalidate();
    }

    public static void Invalidate()
    {
        Interlocked.Increment(ref _generation);
        Cache.Clear();
        _ui?.BeginInvoke(() => Changed?.Invoke());
    }

    // ---------- drawing the wallpaper ----------

    private static BackdropImage? Build(MonitorInfo m)
    {
        var (path, position, background) = Query(m);
        int w = m.Width, h = m.Height;
        // Cap the copy at 4K across: past that the glass can't show more detail than it bends.
        double scale = Math.Min(1, 3840.0 / Math.Max(w, 1));
        int bw = Math.Max(1, (int)(w * scale)), bh = Math.Max(1, (int)(h * scale));

        using var bmp = new Bitmap(bw, bh, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(System.Drawing.Color.FromArgb(255, (int)(background & 0xFF), (int)((background >> 8) & 0xFF), (int)((background >> 16) & 0xFF)));
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            if (path is not null && File.Exists(path))
            {
                using var img = LoadImage(path);
                if (img is not null)
                {
                    g.ScaleTransform((float)scale, (float)scale);
                    Draw(g, img, position, m);
                }
            }
        }
        var data = bmp.LockBits(new System.Drawing.Rectangle(0, 0, bw, bh), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            var pixels = new byte[data.Stride * bh];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            return new BackdropImage(pixels, bw, bh, data.Stride, w, h);
        }
        finally { bmp.UnlockBits(data); }
    }

    private static Image? LoadImage(string path)
    {
        try
        {
            // Load from a copy of the bytes, so the wallpaper file isn't locked.
            var bytes = File.ReadAllBytes(path);
            return Image.FromStream(new MemoryStream(bytes));
        }
        catch { return null; }
    }

    private static void Draw(Graphics g, Image img, int position, MonitorInfo m)
    {
        float W = m.Width, H = m.Height, iw = img.Width, ih = img.Height;
        switch (position)
        {
            case 0: // centre
                g.DrawImage(img, (W - iw) / 2, (H - ih) / 2, iw, ih);
                break;
            case 1: // tile, from the monitor's corner
                for (float y = 0; y < H; y += ih)
                    for (float x = 0; x < W; x += iw)
                        g.DrawImage(img, x, y, iw, ih);
                break;
            case 2: // stretch
                g.DrawImage(img, 0, 0, W, H);
                break;
            case 3: // fit
            {
                float s = Math.Min(W / iw, H / ih);
                g.DrawImage(img, (W - iw * s) / 2, (H - ih * s) / 2, iw * s, ih * s);
                break;
            }
            case 5: // span: one picture filled across all monitors
            {
                var all = Monitors.Enumerate();
                float L = all.Min(x => x.Left), T = all.Min(x => x.Top);
                float VW = all.Max(x => x.Left + x.Width) - L, VH = all.Max(x => x.Top + x.Height) - T;
                float s = Math.Max(VW / iw, VH / ih);
                float ox = L + (VW - iw * s) / 2 - m.Left, oy = T + (VH - ih * s) / 2 - m.Top;
                g.DrawImage(img, ox, oy, iw * s, ih * s);
                break;
            }
            default: // fill
            {
                float s = Math.Max(W / iw, H / ih);
                g.DrawImage(img, (W - iw * s) / 2, (H - ih * s) / 2, iw * s, ih * s);
                break;
            }
        }
    }

    private static (string? Path, int Position, uint Background) Query(MonitorInfo m)
    {
        string? path = null;
        int position = 4;
        uint background = 0;
        try
        {
            var dw = (IDesktopWallpaper)new DesktopWallpaperClass();
            try
            {
                position = (int)dw.GetPosition();
                background = dw.GetBackgroundColor();
                uint n = dw.GetMonitorDevicePathCount();
                for (uint i = 0; i < n; i++)
                {
                    var id = dw.GetMonitorDevicePathAt(i);
                    var r = dw.GetMonitorRECT(id);
                    if (r.Left == m.Left && r.Top == m.Top && r.Right - r.Left == m.Width && r.Bottom - r.Top == m.Height)
                    {
                        var p = dw.GetWallpaper(id);
                        if (!string.IsNullOrEmpty(p)) path = p;
                        break;
                    }
                }
            }
            finally { Marshal.ReleaseComObject(dw); }
        }
        catch (Exception ex) { Log.Warn($"Glass backdrop: wallpaper query failed: {ex.Message}"); }
        path ??= WorkerW.CurrentWallpaperPath();
        return (path, position, background);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint index);
        uint GetMonitorDevicePathCount();
        RECT GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorId);
        void SetBackgroundColor(uint color);
        uint GetBackgroundColor();
        void SetPosition(int position);
        int GetPosition();
    }

    [ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")]
    private class DesktopWallpaperClass { }
}

/// <summary>
/// One monitor's wallpaper: the sharp copy, and blurred copies made on demand. Every copy reports the monitor's
/// full size in DIPs at 96 DPI (a blurred copy is stored smaller with a lower DPI), so one Viewbox in monitor
/// pixels fits them all.
/// </summary>
internal sealed class BackdropImage
{
    private readonly byte[] _pixels;
    private readonly int _w, _h, _stride;
    private readonly ConcurrentDictionary<int, BitmapSource> _blurs = new();
    private readonly ConcurrentDictionary<int, Task> _building = new();

    public BitmapSource Sharp { get; }
    /// <summary>Monitor size in physical pixels.</summary>
    public int Width { get; }
    public int Height { get; }

    public BackdropImage(byte[] pixels, int w, int h, int stride, int monitorW, int monitorH)
    {
        _pixels = pixels; _w = w; _h = h; _stride = stride;
        Width = monitorW; Height = monitorH;
        double dpi = 96.0 * w / monitorW;
        var bs = BitmapSource.Create(w, h, dpi, dpi, PixelFormats.Pbgra32, null, pixels, stride);
        bs.Freeze();
        Sharp = bs;
    }

    /// <summary>The patch (monitor pixels, <paramref name="w"/>×<paramref name="h"/>) with the most contrast, so a preview shows the glass bending something.</summary>
    public System.Windows.Rect BusiestRegion(double w, double h)
    {
        _busiest ??= new();
        var key = (Math.Round(w), Math.Round(h));
        if (_busiest.TryGetValue(key, out var r)) return r;
        double toCopy = (double)_w / Width;
        int rw = Math.Max(8, (int)(w * toCopy)), rh = Math.Max(8, (int)(h * toCopy));
        var best = new System.Windows.Rect((Width - w) / 2, (Height - h) / 2, w, h);
        double bestScore = -1;
        int stepX = Math.Max(1, (_w - rw) / 10), stepY = Math.Max(1, (_h - rh) / 8);
        for (int y0 = 0; y0 + rh <= _h; y0 += stepY)
            for (int x0 = 0; x0 + rw <= _w; x0 += stepX)
            {
                double sum = 0, sq = 0, edge = 0; int n = 0; double prev = 0;
                for (int y = y0; y < y0 + rh; y += 6)
                {
                    for (int x = x0; x < x0 + rw; x += 6)
                    {
                        int i = y * _stride + x * 4;
                        double l = 0.0722 * _pixels[i] + 0.7152 * _pixels[i + 1] + 0.2126 * _pixels[i + 2];
                        sum += l; sq += l * l; n++;
                        if (x > x0) edge += Math.Abs(l - prev);
                        prev = l;
                    }
                }
                double mean = sum / n, score = Math.Sqrt(Math.Max(0, sq / n - mean * mean)) + edge / n + mean * 0.15;
                if (score > bestScore) { bestScore = score; best = new System.Windows.Rect(x0 / toCopy, y0 / toCopy, w, h); }
            }
        _busiest[key] = best;
        return best;
    }

    private Dictionary<(double, double), System.Windows.Rect>? _busiest;

    /// <summary>A copy blurred by <paramref name="sigmaPx"/> monitor pixels, or null while it is made.</summary>
    public BitmapSource? Blurred(double sigmaPx, Action ready)
    {
        if (sigmaPx < 0.6) return Sharp;
        int key = (int)Math.Round(sigmaPx * 2);
        if (_blurs.TryGetValue(key, out var b)) return b;
        var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        var task = _building.GetOrAdd(key, k => Task.Run(() =>
        {
            try { _blurs[k] = MakeBlur(k / 2.0); }
            finally { _building.TryRemove(k, out _); }
        }));
        task.ContinueWith(_ => dispatcher?.BeginInvoke(ready));
        return null;
    }

    private BitmapSource MakeBlur(double sigmaPx)
    {
        // Blur at a smaller size: the blur hides the lost detail, and it's 4–16× less work.
        double toCopy = (double)_w / Width;
        double sigma = sigmaPx * toCopy;
        int down = sigma >= 24 ? 4 : sigma >= 8 ? 2 : 1;
        int w = Math.Max(1, _w / down), h = Math.Max(1, _h / down);
        var buf = new float[w * h * 3];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float r = 0, g = 0, bl = 0;
                for (int dy = 0; dy < down; dy++)
                {
                    int row = (y * down + dy) * _stride;
                    for (int dx = 0; dx < down; dx++)
                    {
                        int i = row + (x * down + dx) * 4;
                        bl += _pixels[i]; g += _pixels[i + 1]; r += _pixels[i + 2];
                    }
                }
                int o = (y * w + x) * 3;
                float n = down * down;
                buf[o] = r / n; buf[o + 1] = g / n; buf[o + 2] = bl / n;
            }

        // Three box passes ≈ a Gaussian.
        double s = sigma / down;
        int box = Math.Max(1, (int)Math.Round(Math.Sqrt(12 * s * s / 3 + 1)));
        int rad = box / 2;
        var tmp = new float[buf.Length];
        for (int pass = 0; pass < 3; pass++)
        {
            BoxH(buf, tmp, w, h, rad);
            BoxV(tmp, buf, w, h, rad);
        }

        var outPx = new byte[w * h * 4];
        for (int i = 0, o = 0; i < buf.Length; i += 3, o += 4)
        {
            outPx[o] = (byte)Math.Clamp(buf[i + 2], 0, 255);
            outPx[o + 1] = (byte)Math.Clamp(buf[i + 1], 0, 255);
            outPx[o + 2] = (byte)Math.Clamp(buf[i], 0, 255);
            outPx[o + 3] = 255;
        }
        double dpi = 96.0 * w / Width;
        var bs = BitmapSource.Create(w, h, dpi, dpi, PixelFormats.Pbgra32, null, outPx, w * 4);
        bs.Freeze();
        return bs;
    }

    private static void BoxH(float[] src, float[] dst, int w, int h, int r)
    {
        float inv = 1f / (2 * r + 1);
        Parallel.For(0, h, y =>
        {
            int row = y * w;
            for (int c = 0; c < 3; c++)
            {
                float acc = 0;
                for (int x = -r; x <= r; x++) acc += src[(row + Math.Clamp(x, 0, w - 1)) * 3 + c];
                for (int x = 0; x < w; x++)
                {
                    dst[(row + x) * 3 + c] = acc * inv;
                    acc += src[(row + Math.Min(x + r + 1, w - 1)) * 3 + c] - src[(row + Math.Max(x - r, 0)) * 3 + c];
                }
            }
        });
    }

    private static void BoxV(float[] src, float[] dst, int w, int h, int r)
    {
        float inv = 1f / (2 * r + 1);
        Parallel.For(0, w, x =>
        {
            for (int c = 0; c < 3; c++)
            {
                float acc = 0;
                for (int y = -r; y <= r; y++) acc += src[(Math.Clamp(y, 0, h - 1) * w + x) * 3 + c];
                for (int y = 0; y < h; y++)
                {
                    dst[(y * w + x) * 3 + c] = acc * inv;
                    acc += src[(Math.Min(y + r + 1, h - 1) * w + x) * 3 + c] - src[(Math.Max(y - r, 0) * w + x) * 3 + c];
                }
            }
        });
    }
}
