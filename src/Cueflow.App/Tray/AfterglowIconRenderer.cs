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

    // The side cards open in this many steps: at tray size their whole move is under a pixel, so more would not show.
    // Each step is drawn once and kept: a frame of music costs a look-up, and the tray is told only when it changes.
    private const int Steps = 8;
    private readonly Dictionary<int, (Icon Icon, IntPtr Handle)> _frames = new();
    private readonly List<(Icon Icon, IntPtr Handle)> _retired = new();
    private Core.Theme? _framesTheme;
    private int _framesSize;

    /// <param name="pulse">0..1 kick impulse.</param>
    /// <param name="level">0..1 loudness (keeps a soft glow between kicks).</param>
    /// <param name="playing">Paused/stopped draws a dimmed, static icon.</param>
    public Icon Render(CoverArt? cover, float pulse, float level, bool playing)
    {
        UpdateSize();
        var theme = Core.Themes.Brand;
        if (_retired.Count > 0) Release(_retired); // the caller has shown a newer icon since they were retired
        if (theme != _framesTheme || Size != _framesSize)
        {
            _retired.AddRange(_frames.Values); // one of them may still be on screen until the caller shows the new one
            _frames.Clear();
            _framesTheme = theme;
            _framesSize = Size;
        }
        int step = playing ? (int)Math.Round(Math.Clamp(Math.Max(pulse, level * 0.5f), 0f, 1f) * (Steps - 1)) : -1;
        if (_frames.TryGetValue(step, out var known)) return known.Icon;

        var bmp = _canvas!;
        int s = Size;
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            // The Cueflow mascot in the chosen palette; its side cards open a little on each kick while music plays.
            double spread = playing ? step / (double)(Steps - 1) : 0;
            Core.Mascot.Draw(g, new RectangleF(0, 0, s, s), theme, spread, playing ? 255 : 190);
        }
        var handle = bmp.GetHicon();
        var icon = Icon.FromHandle(handle); // does not own the handle: it is destroyed with the set
        _frames[step] = (icon, handle);
        return icon;
    }

    private static void Release(List<(Icon Icon, IntPtr Handle)> icons)
    {
        foreach (var (icon, handle) in icons)
        {
            icon.Dispose();
            if (handle != IntPtr.Zero) DestroyIcon(handle);
        }
        icons.Clear();
    }

    private static Color Lerp(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    public void Dispose()
    {
        Release(_retired);
        _retired.AddRange(_frames.Values);
        _frames.Clear();
        Release(_retired);
        _canvas?.Dispose();
    }
}
