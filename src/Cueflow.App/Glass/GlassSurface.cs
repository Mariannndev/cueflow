using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Cueflow.Audio;
using Cueflow.Imaging;
using Cueflow.Light;

namespace Cueflow.Liquid;

/// <summary>Where the glass gets what it bends.</summary>
internal enum GlassBackdrop
{
    /// <summary>Nothing the app can see (the window floats over other apps): the system acrylic shows and the glass draws only its own light.</summary>
    None,
    /// <summary>The desktop wallpaper, redrawn.</summary>
    Wallpaper,
    /// <summary>Cueflow's own video wallpaper, live.</summary>
    Video,
    /// <summary>A fixed picture (the settings gallery).</summary>
    Picture,
}

/// <summary>
/// A liquid-glass panel: the bottom layer of a window (or a preview tile), drawing the look through
/// <see cref="GlassEffect"/>. In a window it follows the window across the desktop so the bend always matches
/// what is under it.
/// </summary>
internal sealed class GlassSurface : FrameworkElement
{
    /// <summary>Feeds the neon rim and the prism shimmer.</summary>
    public static LoopbackAnalyzer? Audio { get; set; }

    /// <summary>The video wallpaper's surface on a monitor, if one is showing there.</summary>
    public static Func<MonitorInfo, Visual?>? VideoSurface { get; set; }
    public static event Action? VideoChanged;
    public static void RaiseVideoChanged() => VideoChanged?.Invoke();

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }

    // A shader sampler takes only image, visual or cache brushes: "nothing" is a transparent 1×1 picture.
    private static ImageBrush Empty => GlassSurfaceEmpty.Brush;

    private readonly Rectangle _rect = new() { Fill = Brushes.Transparent, IsHitTestVisible = false };
    private readonly GlassEffect _fx = new();
    private readonly DispatcherTimer _beat = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly DispatcherTimer _follow = new() { Interval = TimeSpan.FromMilliseconds(16) };

    private Window? _window;
    private GlassLook _look = GlassLooks.Get(null);
    private Palette _palette = Palette.Default;
    private bool _wantBackdrop;
    private GlassBackdrop _kind = GlassBackdrop.None;
    private MonitorInfo? _monitor;
    private BackdropImage? _image;
    private ImageBrush? _sharp, _soft;
    private VisualBrush? _video;
    private float _bass;
    private Rect _pictureRect;

    public GlassSurface()
    {
        IsHitTestVisible = false;
        AddVisualChild(_rect);
        AddLogicalChild(_rect);
        if (GlassEffect.Available) _rect.Effect = _fx;
        _beat.Tick += (_, _) => Beat();
        _follow.Tick += (_, _) => { _follow.Stop(); Track(); };
        SizeChanged += (_, _) => { Track(); Push(); };
        IsVisibleChanged += (_, _) => UpdateBeat();
        WallpaperBackdrop.Changed += () => { _image = null; Track(); };
        VideoChanged += () => Track();
    }

    /// <summary>The kind of backdrop now in use (for diagnostics and the settings note).</summary>
    public GlassBackdrop Kind => _kind;

    /// <summary>False when the GPU can't run the shader: callers keep the system acrylic then.</summary>
    public static bool Supported => GlassEffect.Available;

    public GlassLook Look
    {
        get => _look;
        set { _look = value; Track(); Push(); UpdateBeat(); }
    }

    public Palette Palette
    {
        get => _palette;
        set { _palette = value; Push(); }
    }

    /// <summary>The player's current colours, for preview tiles.</summary>
    public static Palette SharedPalette { get; set; } = Palette.Default;

    /// <summary>Follow a window: bend the desktop under it when <paramref name="backdrop"/> is true.</summary>
    public void Attach(Window window)
    {
        _window = window;
        window.LocationChanged += (_, _) => { if (!_follow.IsEnabled) _follow.Start(); };
        window.DpiChanged += (_, _) => Track();
        Track();
    }

    /// <summary>Bend the desktop (true: the window sits on the desktop layer) or only draw the glass's light (false).</summary>
    public bool UseBackdrop
    {
        get => _wantBackdrop;
        set { _wantBackdrop = value; Track(); }
    }

    /// <summary>Preview tiles: bend a region (monitor pixels) of a monitor's wallpaper; X &lt; 0 picks its busiest patch of that size.</summary>
    public void ShowPicture(MonitorInfo monitor, Rect region)
    {
        _monitor = monitor;
        _pictureRect = region;
        _kind = GlassBackdrop.Picture;
        _wantBackdrop = true;
        Track();
    }

    // ---------- the backdrop ----------

    private void Track()
    {
        if (!GlassEffect.Available) return;
        if (_kind == GlassBackdrop.Picture) { LoadWallpaper(_monitor!, _pictureRect); return; }

        if (_window is null || !_wantBackdrop || ActualWidth < 2) { SetNone(); return; }

        var hwnd = new WindowInteropHelper(_window).Handle;
        if (hwnd == IntPtr.Zero) { SetNone(); return; }
        var hmon = MonitorFromWindow(hwnd, 2 /* nearest */);
        var mon = Monitors.Enumerate().FirstOrDefault(m => m.Handle == hmon);
        if (mon is null) { SetNone(); return; }

        // The element's box in monitor pixels.
        var tl = PointToScreen(new Point(0, 0));
        var br = PointToScreen(new Point(ActualWidth, ActualHeight));
        var box = new Rect(tl.X - mon.Left, tl.Y - mon.Top, br.X - tl.X, br.Y - tl.Y);

        if (VideoSurface?.Invoke(mon) is { } surface)
        {
            _monitor = mon;
            if (_video?.Visual != surface)
                _video = new VisualBrush(surface) { ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
            // The video host is sized in its own DIPs; the monitor's DPI maps pixels onto them.
            double s = mon.Scale;
            _video.Viewbox = new Rect(box.X / s, box.Y / s, box.Width / s, box.Height / s);
            _rect.Fill = _video;
            _fx.Soft = Empty;
            _kind = GlassBackdrop.Video;
            Push();
            return;
        }
        if (Wallpaper.WorkerW.IsWallpaperEngineRunning()) { SetNone(); return; }
        LoadWallpaper(mon, box);
    }

    private void LoadWallpaper(MonitorInfo mon, Rect box)
    {
        if (_image is null || _monitor != mon || _image.Width != mon.Width)
        {
            _monitor = mon;
            _image = WallpaperBackdrop.For(mon, Track);
            _sharp = _soft = null;
            if (_image is null)
            {
                if (_kind != GlassBackdrop.Picture) SetNone();
                return;
            }
        }
        if (_kind == GlassBackdrop.Picture && box.X < 0)
            box = _pictureRect = _image.BusiestRegion(box.Width, box.Height);
        // Relative to the picture, so the sharp copy and the smaller blurred ones line up whatever their size.
        var rel = new Rect(box.X / _image.Width, box.Y / _image.Height, box.Width / _image.Width, box.Height / _image.Height);
        _sharp ??= new ImageBrush(_image.Sharp) { ViewboxUnits = BrushMappingMode.RelativeToBoundingBox, Stretch = Stretch.Fill };
        _sharp.Viewbox = rel;
        _rect.Fill = _sharp;

        double sigma = _look.BlurDip * mon.Scale;
        var blurred = _image.Blurred(sigma, Track);
        if (blurred is not null)
        {
            if (_soft?.ImageSource != blurred)
                _soft = new ImageBrush(blurred) { ViewboxUnits = BrushMappingMode.RelativeToBoundingBox, Stretch = Stretch.Fill };
            _soft.Viewbox = rel;
            _fx.Soft = _soft;
        }
        else if (_soft is null)
        {
            _fx.Soft = _sharp; // until the blur is ready
        }
        if (_kind != GlassBackdrop.Picture) _kind = GlassBackdrop.Wallpaper;
        Push();
    }

    private void SetNone()
    {
        _rect.Fill = Brushes.Transparent;
        _fx.Soft = Empty;
        _kind = GlassBackdrop.None;
        Push();
    }

    // ---------- the shader's constants ----------

    private GlassBackdrop _logged = (GlassBackdrop)(-1);

    private void Push()
    {
        if (Environment.GetEnvironmentVariable("CUEFLOW_GLASSLOG") == "1")
            Core.Log.Info($"Glass push: kind={_kind} img={(_image is null ? "-" : _image.Width.ToString())} fill={_rect.Fill?.GetType().Name} soft={_fx.Soft?.GetType().Name} box={_pictureRect} size={ActualWidth:F0}x{ActualHeight:F0}");
        if (_kind != _logged && _window is not null)
        {
            _logged = _kind;
            Core.Log.Info($"Glass: {_kind} (want {_wantBackdrop}, {ActualWidth:F0}×{ActualHeight:F0})");
        }
        if (!GlassEffect.Available) return;
        var L = _look;
        double w = Math.Max(ActualWidth, 1), h = Math.Max(ActualHeight, 1);
        double side = Math.Clamp(Math.Min(w, h), 96, 360);
        double u = side / GlassLook.Unit;
        bool overlay = _kind == GlassBackdrop.None;
        double source = overlay ? 3 : _kind == GlassBackdrop.Video ? (L.BlurDip > 0.5 ? 2 : 0) : (L.BlurDip > 0.5 ? 1 : 0);

        _fx.Set(GlassEffect.C0, w, h, L.Radius, 1.0);
        _fx.Set(GlassEffect.C1, L.Refract * u, Math.Max(L.Bevel * u, 1), L.Curve, L.AimCentre ? 1 : 0);
        _fx.Set(GlassEffect.C2, L.Disperse.R, L.Disperse.G, L.Disperse.B, source);
        _fx.Set(GlassEffect.C3, L.TintColor.R / 255.0, L.TintColor.G / 255.0, L.TintColor.B / 255.0, L.Tint);
        double la = L.LightAngle * Math.PI / 180;
        _fx.Set(GlassEffect.C4, Math.Cos(la), Math.Sin(la), L.LightGain, Math.Max(L.LightReach * u, 1));
        _fx.Set(GlassEffect.C5, L.LightCurve, L.LightLift, L.Saturation, L.Brightness);
        _fx.Set(GlassEffect.C6, L.RimWidth * u, L.RimAlpha, L.RimSideNarrow, L.RimSideDim);
        double fa = L.RimFaceAngle * Math.PI / 180;
        _fx.Set(GlassEffect.C7, L.RimSoft * u, L.RimFaceWide, Math.Cos(fa), Math.Sin(fa));
        _fx.Set(GlassEffect.C8, L.LipBottom, L.LipTop, u, L.Specular);
        _fx.Set(GlassEffect.C9, L.Grain, L.Neon, _bass, L.BlurDip);

        var p = _palette;
        var neonA = Bright(p.Primary);
        var neonB = Bright(p.Accent);
        _fx.Set(GlassEffect.C10, neonA.X, neonA.Y, neonA.Z, L.RimSharp.Lo);
        _fx.Set(GlassEffect.C11, neonB.X, neonB.Y, neonB.Z, L.RimSharp.Hi);

        // The scrim: the player's old tint (the cover's deep colour), mixed toward neutral by AlbumTint.
        var neutral = new System.Numerics.Vector3(0.07f, 0.065f, 0.095f);
        var a = System.Numerics.Vector3.Lerp(neutral, p.Deep * 0.9f + p.Primary * 0.1f, (float)L.AlbumTint);
        var b = System.Numerics.Vector3.Lerp(neutral * 0.7f, p.Deep * 0.55f + p.Accent * (float)(0.12 * L.AlbumTint), (float)L.AlbumTint);
        _fx.Set(GlassEffect.C12, a.X, a.Y, a.Z, L.Scrim);
        _fx.Set(GlassEffect.C13, b.X, b.Y, b.Z, L.Shimmer);
    }

    private static System.Numerics.Vector3 Bright(System.Numerics.Vector3 c)
    {
        float m = Math.Max(c.X, Math.Max(c.Y, c.Z));
        return m < 1e-3f ? new(1, 1, 1) : c / m;
    }

    // ---------- the beat ----------

    private void UpdateBeat()
    {
        bool want = IsVisible && Audio is not null && (_look.Neon > 0 || _look.Shimmer > 0) && GlassEffect.Available;
        if (want && !_beat.IsEnabled) _beat.Start();
        else if (!want && _beat.IsEnabled) { _beat.Stop(); _bass = 0; Push(); }
    }

    private void Beat()
    {
        var f = Audio!.GetFrame();
        float target = Math.Clamp(Math.Max(f.Bass * 0.8f, f.Pulse), 0, 1);
        float next = _bass + (target - _bass) * (target > _bass ? 0.6f : 0.15f);
        if (Math.Abs(next - _bass) < 0.004f && f.IsIdle)
        {
            _beat.Interval = TimeSpan.FromMilliseconds(250); // idle: check for music now and then
            return;
        }
        _beat.Interval = TimeSpan.FromMilliseconds(33);
        _bass = next;
        _fx.Set(GlassEffect.C9, _look.Grain, _look.Neon, _bass, _look.BlurDip);
    }

    // ---------- layout ----------

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _rect;

    protected override Size MeasureOverride(Size available)
    {
        _rect.Measure(available);
        return new Size(0, 0);
    }

    protected override Size ArrangeOverride(Size final)
    {
        _rect.Arrange(new Rect(final));
        return final;
    }
}
