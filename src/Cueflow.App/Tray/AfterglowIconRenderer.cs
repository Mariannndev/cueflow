using System.Drawing;
using System.Windows.Forms;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Cueflow.Imaging;

namespace Cueflow.Tray;

/// <summary>
/// Draws the "Afterglow" tray icon: the album cover in a circle, ringed by a glow that
/// pulses with the kick. Produces an HICON at the system small-icon size for the current DPI.
/// </summary>
internal sealed class AfterglowIconRenderer : IDisposable
{
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr hIcon);
    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int nIndex, uint dpi);
    private const int SM_CXSMICON = 49;

    private Bitmap? _canvas;
    private Icon? _icon;
    private IntPtr _hIcon;

    public int Size { get; private set; }

    public void UpdateSize()
    {
        int size;
        try { size = GetSystemMetricsForDpi(SM_CXSMICON, GetDpiForSystem()); }
        catch { size = SystemInformation.SmallIconSize.Width; }
        size = Math.Clamp(size, 16, 64);
        if (size == Size && _canvas is not null) return;
        Size = size;
        _canvas?.Dispose();
        _canvas = new Bitmap(size, size, PixelFormat.Format32bppArgb);
    }

    /// <param name="pulse">0..1 kick impulse.</param>
    /// <param name="level">0..1 loudness (keeps a soft glow between kicks).</param>
    /// <param name="playing">Paused/stopped draws a dimmed, static icon.</param>
    public Icon Render(CoverArt? cover, float pulse, float level, bool playing)
    {
        UpdateSize();
        var bmp = _canvas!;
        int s = Size;

        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            // The Cueflow mascot in the chosen palette; its side cards open a little on each kick while music plays.
            double spread = playing ? Math.Clamp(Math.Max(pulse, level * 0.5f), 0f, 1f) : 0;
            Core.Mascot.Draw(g, new RectangleF(0, 0, s, s), Core.Themes.Brand, spread, playing ? 255 : 190);
        }

        // Swap icons; destroy the previous native handle so animation never leaks GDI objects.
        var newHandle = bmp.GetHicon();
        var newIcon = Icon.FromHandle(newHandle);
        var oldIcon = _icon;
        var oldHandle = _hIcon;
        _icon = newIcon;
        _hIcon = newHandle;
        // The caller assigns newIcon to the NotifyIcon first; the old one is released on the next frame.
        _pendingDestroy.Enqueue((oldIcon, oldHandle));
        while (_pendingDestroy.Count > 1)
        {
            var (ic, h) = _pendingDestroy.Dequeue();
            ic?.Dispose();
            if (h != IntPtr.Zero) DestroyIcon(h);
        }
        return newIcon;
    }

    private readonly Queue<(Icon? Icon, IntPtr Handle)> _pendingDestroy = new();

    private static Color Lerp(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    public void Dispose()
    {
        while (_pendingDestroy.Count > 0)
        {
            var (ic, h) = _pendingDestroy.Dequeue();
            ic?.Dispose();
            if (h != IntPtr.Zero) DestroyIcon(h);
        }
        _icon?.Dispose();
        if (_hIcon != IntPtr.Zero) DestroyIcon(_hIcon);
        _canvas?.Dispose();
    }
}
