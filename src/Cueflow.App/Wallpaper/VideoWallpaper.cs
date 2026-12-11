using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Cueflow.Core;
using Cueflow.Light;

namespace Cueflow.Wallpaper;

/// <summary>
/// Plays a muted, looping video edge to edge (aspect-correct crop) behind the desktop icons on each
/// chosen monitor. Hardware decoding through Media Foundation (MediaElement). Showing fades the video in
/// over the user's wallpaper; hiding fades back to it and then removes the layer entirely, so nothing
/// renders while no video is up.
/// </summary>
internal sealed class VideoWallpaper : IDisposable
{
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);

    private const int WS_CHILD = 0x40000000, WS_CLIPSIBLINGS = 0x04000000, WS_DISABLED = 0x08000000;
    private const uint SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
    private static readonly TimeSpan FadeIn = TimeSpan.FromMilliseconds(700), FadeOut = TimeSpan.FromMilliseconds(900);

    private sealed class Host
    {
        public required HwndSource Source;
        public required MediaElement Video;
        public required MonitorInfo Monitor;
    }

    private readonly List<Host> _hosts = new();
    private IntPtr _parent;
    private string? _path;
    private bool _shown, _paused;
    private int _generation;

    public string? CurrentPath => _shown ? _path : null;

    /// <summary>Diagnostics: "opacity@position" of the first monitor's video.</summary>
    public string DebugState => _hosts.Count == 0 ? "no-host" : $"{_hosts[0].Video.Opacity:F2}@{_hosts[0].Video.Position.TotalSeconds:F1}s";
    public bool IsShown => _shown;

    /// <summary>"primary" or "all".</summary>
    public string MonitorMode { get; set; } = "primary";

    /// <summary>Show <paramref name="path"/> (or switch to it). Starts right away; fades in over the wallpaper.</summary>
    public void Show(string path)
    {
        if (_shown && path == _path && HostsAlive())
        {
            Resume();
            return;
        }
        _generation++;
        if (!HostsAlive()) Rebuild();
        if (_hosts.Count == 0) return;

        _path = path;
        _shown = true;
        _paused = false;
        foreach (var h in _hosts)
        {
            h.Video.BeginAnimation(UIElement.OpacityProperty, null);
            h.Video.Opacity = 0;
            h.Video.Source = new Uri(path);
            h.Video.Play();
            ShowWindow(h.Source.Handle, 5 /* SW_SHOW */);
            SetWindowPos(h.Source.Handle, IntPtr.Zero /* HWND_TOP: above Wallpaper Engine's layer */, 0, 0, 0, 0, 0x1 | 0x2 | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }
        Log.Info($"Video wallpaper: {Path.GetFileName(path)} on {_hosts.Count} monitor(s), layer {WorkerW.Describe(_parent)}");
        Cueflow.Liquid.GlassSurface.RaiseVideoChanged();
    }

    /// <summary>The video layer on a monitor (wallpaper picture under the video), for glass that bends it; null if none.</summary>
    public System.Windows.Media.Visual? SurfaceFor(MonitorInfo m)
    {
        if (_hosts.Count == 0) return null;
        foreach (var h in _hosts)
            if (!h.Source.IsDisposed && h.Monitor.Left == m.Left && h.Monitor.Top == m.Top && h.Monitor.Width == m.Width)
                return h.Source.RootVisual;
        return null;
    }

    /// <summary>Fade back to the wallpaper, then tear the layer down (0 GPU / decoder use while hidden).</summary>
    public void Hide()
    {
        if (!_shown) return;
        _shown = false;
        int gen = ++_generation;
        foreach (var h in _hosts)
        {
            var anim = new DoubleAnimation(0, FadeOut) { EasingFunction = new QuadraticEase() };
            h.Video.BeginAnimation(UIElement.OpacityProperty, anim);
        }
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = FadeOut + TimeSpan.FromMilliseconds(80) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (gen == _generation && !_shown) DestroyHosts();
        };
        timer.Start();
    }

    public void Pause()
    {
        if (!_shown || _paused) return;
        _paused = true;
        foreach (var h in _hosts) h.Video.Pause();
    }

    public void Resume()
    {
        if (!_shown || !_paused) return;
        _paused = false;
        foreach (var h in _hosts) h.Video.Play();
    }

    /// <summary>Monitors or Explorer changed: rebuild on the next show.</summary>
    public void Invalidate()
    {
        var path = _shown ? _path : null;
        DestroyHosts();
        _shown = false;
        if (path is not null) Show(path);
    }

    private bool HostsAlive() =>
        _hosts.Count > 0 && WorkerW.IsWindow(_parent) && _hosts.All(h => !h.Source.IsDisposed && WorkerW.IsWindow(h.Source.Handle));

    private void Rebuild()
    {
        DestroyHosts();
        _parent = WorkerW.Find();
        if (_parent == IntPtr.Zero) { Log.Warn("Video wallpaper: no desktop layer"); return; }
        WorkerW.GetWindowRect(_parent, out var pr);

        var wallpaperPath = WorkerW.CurrentWallpaperPath();
        ImageSource? wallpaper = null;
        if (wallpaperPath is not null && !WorkerW.IsWallpaperEngineRunning())
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 1920;
                bmp.UriSource = new Uri(wallpaperPath);
                bmp.EndInit();
                bmp.Freeze();
                wallpaper = bmp;
            }
            catch { }
        }

        foreach (var m in Monitors.Enumerate().Where(m => MonitorMode == "all" || m.IsPrimary))
        {
            var p = new HwndSourceParameters("CueflowVideoWallpaper")
            {
                ParentWindow = _parent,
                WindowStyle = WS_CHILD | WS_CLIPSIBLINGS | WS_DISABLED, // clicks go to the desktop, not to us
                PositionX = m.Left - pr.Left,
                PositionY = m.Top - pr.Top,
                Width = m.Width,
                Height = m.Height,
            };
            var video = new MediaElement
            {
                LoadedBehavior = MediaState.Manual,
                UnloadedBehavior = MediaState.Close,
                IsMuted = true,
                Stretch = Stretch.UniformToFill, // wall to wall, cropped to keep the aspect ratio
                Opacity = 0,
                ScrubbingEnabled = false,
            };
            video.MediaOpened += (_, _) =>
            {
                Log.Info($"Video wallpaper opened: {video.NaturalVideoWidth}x{video.NaturalVideoHeight}, {video.NaturalDuration}");
                if (!_shown) return;
                video.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, FadeIn) { EasingFunction = new QuadraticEase() });
            };
            video.MediaEnded += (_, _) => { video.Position = TimeSpan.Zero; video.Play(); };
            video.MediaFailed += (_, e) => Log.Warn($"Video wallpaper failed: {e.ErrorException?.Message}");

            var root = new Grid { Background = Brushes.Black, ClipToBounds = true };
            if (wallpaper is not null) root.Children.Add(new Image { Source = wallpaper, Stretch = Stretch.UniformToFill });
            root.Children.Add(video);
            var source = new HwndSource(p) { RootVisual = root };
            source.CompositionTarget.BackgroundColor = Colors.Black;
            _hosts.Add(new Host { Source = source, Video = video, Monitor = m });
        }
    }

    private void DestroyHosts()
    {
        foreach (var h in _hosts)
        {
            try
            {
                h.Video.Stop();
                h.Video.Close();
                h.Source.RootVisual = null;
                h.Source.Dispose();
            }
            catch (Exception ex) { Log.Warn($"Video wallpaper cleanup: {ex.Message}"); }
        }
        bool had = _hosts.Count > 0;
        _hosts.Clear();
        if (had) Cueflow.Liquid.GlassSurface.RaiseVideoChanged();
    }

    /// <summary>On exit the video still cross-fades back to the wallpaper (about 0.6 s) before the layer goes.</summary>
    public void Dispose()
    {
        if (_shown && _hosts.Count > 0 && _hosts[0].Video.Dispatcher.CheckAccess())
        {
            try
            {
                var dispatcher = _hosts[0].Video.Dispatcher;
                double start = _hosts[0].Video.Opacity;
                for (int i = 1; i <= 12; i++)
                {
                    foreach (var h in _hosts)
                    {
                        h.Video.BeginAnimation(UIElement.OpacityProperty, null);
                        h.Video.Opacity = start * (1 - i / 12.0);
                    }
                    dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
                    Thread.Sleep(50);
                }
            }
            catch (Exception ex) { Log.Warn($"Video wallpaper fade on exit: {ex.Message}"); }
        }
        _shown = false;
        DestroyHosts();
    }
}
