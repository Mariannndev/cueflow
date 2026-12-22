using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Cueflow.Core;
using Cueflow.Player;
using Cueflow.Streaming;
using Microsoft.Web.WebView2.Core;

namespace Cueflow.Stage;

/// <summary>
/// The stage's window: one WebView2 page (Stage\web) over the whole primary monitor, on the desktop layer, so it
/// sits above the wallpaper and the icons but under every app window and the taskbar. Keeping the music video,
/// covers, queue and player in one page is what lets the glass blur the video behind it.
/// The same page can also live in an ordinary window that is moved, resized and minimized.
/// </summary>
internal sealed class StageWindow : Window
{
    private const string VirtualHost = "cueflow.stage", VideoHost = "cueflow.video";
    private const string PlaylistHost = "cueflow.playlists";
    public const string StickerHost = "cueflow.stickers";
    private const int GWL_STYLE = -16, GWL_EXSTYLE = -20, WS_EX_APPWINDOW = 0x40000, WS_MINIMIZEBOX = 0x20000;
    private const int WM_ACTIVATE = 0x6, WM_SYSCOMMAND = 0x112, SC_MINIMIZE = 0xF020;

    /// <summary>Height of the bar above a service's site, in the page's pixels (stage.css, #site).</summary>
    private const double SiteBar = 52;

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
    [DllImport("user32.dll", EntryPoint = "SetPropW", CharSet = CharSet.Unicode)] private static extern bool SetProp(IntPtr hwnd, string name, IntPtr value);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out RECT r);

    /// <summary>Page files plus the covers it shows.</summary>
    public static readonly string Folder = Core.AppFolders.In("stage");

    private readonly WebPlayerHost _host;
    private readonly DesktopLayer _layer;
    private CoreWebView2Controller? _web;
    private IntPtr _hwnd;
    private bool _ready, _closed, _starting, _pageVisible = true;
    private string? _videoFolder;

    private readonly StageSettings _settings;
    private readonly bool _windowed;
    private WebPlayerSession? _site;
    private bool _raised;

    private static bool _booted;
    private static readonly object PageGate = new();
    private readonly Theme _brand = Themes.Brand;
    private readonly bool _lite;

    public StageWindow(WebPlayerHost host, StageSettings settings, bool gameMode = false)
    {
        _host = host;
        _settings = settings;
        _lite = settings.Lite || gameMode;
        _windowed = settings.Window;
        _layer = new DesktopLayer(this);
        StateChanged += (_, _) => SetPageVisible(_wantVisible);
        Title = "Cueflow";
        AppIcon.Attach(this);
        ShowInTaskbar = true;
        if (_windowed)
        {
            StageStyle.SetupNativeChromeWindow(this);
            ResizeMode = ResizeMode.CanResize;
            MinWidth = 420;
            MinHeight = 480;
            PlaceWindow();
            Closing += (_, _) => KeepPlace();
        }
        else
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            // The whole screen is an app in front, over the taskbar.
            ShowActivated = true;
            ShowInTaskbar = true;
            Fit();
        }
        Background = new SolidColorBrush(_brand.LaunchSurface);
        SizeChanged += (_, _) => Layout();
        DpiChanged += (_, _) => Layout();
        Activated += (_, _) =>
        {
            try { _web?.MoveFocus(CoreWebView2MoveFocusReason.Programmatic); } catch { }
        };
    }

    /// <summary>The page is loaded (or reloaded) and waits for the current state.</summary>
    public event Action? Ready;

    /// <summary>A command from the page.</summary>
    public event Action<JsonObject>? Command;

    /// <summary>WebView2 could not start.</summary>
    public event Action? Failed;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        // The whole screen: its taskbar button minimizes and brings it back like any app's.
        if (!_windowed) SetWindowLongPtr(_hwnd, GWL_STYLE, new IntPtr(GetWindowLongPtr(_hwnd, GWL_STYLE).ToInt64() | WS_MINIMIZEBOX));
        _ = Start();
    }


    /// <summary>The taskbar button (or Alt+Tab) brings the wallpaper in front of the other windows until it loses focus.</summary>
    private IntPtr TaskbarHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_ACTIVATE)
        {
            if ((wParam.ToInt64() & 0xFFFF) == 0)
            {
                GetWindowThreadProcessId(lParam, out uint pid);
                if (lParam == IntPtr.Zero || pid != (uint)System.Environment.ProcessId) Raise(false);
            }
            else if (GetCursorPos(out var p) && GetAncestor(WindowFromPoint(p), 2) != _hwnd) Dispatcher.BeginInvoke(() => Raise(true));
        }
        else if (msg == WM_SYSCOMMAND && (wParam.ToInt64() & 0xFFF0) == SC_MINIMIZE)
        {
            handled = true;
            bool up = !_raised;
            Raise(up);
            if (!up) SetForegroundWindow(GetShellWindow());
        }
        return IntPtr.Zero;
    }

    private void Raise(bool on)
    {
        if (_raised == on || _closed) return;
        _raised = on;
        _layer.SetMode(on ? "normal" : "desktop");
        if (on) SetWindowPos(_hwnd, IntPtr.Zero, 0, 0, 0, 0, 0x1 | 0x2 | 0x10);
    }

    /// <summary>Tests: the window stands where nobody sees it, and takes no focus.</summary>
    internal static bool OffScreen { get; set; }

    private void PlaceWindow()
    {
        Width = Math.Max(MinWidth, _settings.Width);
        Height = Math.Max(MinHeight, _settings.Height);
        if (OffScreen)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            (Left, Top, ShowActivated, ShowInTaskbar) = (-20000, 0, false, false);
            return;
        }
        bool seen = _settings is { Left: { } l, Top: { } t } && Core.ScreenPlace.Seen(l, t, Width, Height);
        if (seen)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = _settings.Left!.Value;
            Top = _settings.Top!.Value;
        }
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (_settings.Maximized) WindowState = WindowState.Maximized;
    }

    private void KeepPlace()
    {
        var r = RestoreBounds;
        if (r.IsEmpty) return;
        (_settings.Left, _settings.Top, _settings.Width, _settings.Height, _settings.Maximized) = (r.Left, r.Top, r.Width, r.Height, WindowState == WindowState.Maximized);
    }

    /// <summary>To the taskbar.</summary>
    public void Minimize() => WindowState = WindowState.Minimized;

    public bool IsMinimized => WindowState == WindowState.Minimized;

    // ---------- a service's own site inside the stage ----------

    /// <summary>Puts the service's player page under the bar the stage page draws at the top.</summary>
    public void ShowSite(WebPlayerSession session)
    {
        _site = session;
        _host.Show(session, _hwnd, SiteBounds());
    }

    public void HideSite()
    {
        if (_site is not { } s) return;
        _site = null;
        _host.Hide(s);
        try { _web?.MoveFocus(CoreWebView2MoveFocusReason.Programmatic); } catch { }
    }

    private System.Drawing.Rectangle SiteBounds()
    {
        GetClientRect(_hwnd, out var r);
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int top = (int)Math.Round(SiteBar * Zoom * scale), bottom = (int)Math.Round(Taskbar * scale);
        return new System.Drawing.Rectangle(0, top, Math.Max(1, r.Right), Math.Max(1, r.Bottom - top - bottom));
    }

    /// <summary>Cover the primary monitor (call again after a display change).</summary>
    public void Fit()
    {
        if (_windowed) return;
        Left = 0;
        Top = 0;
        Width = SystemParameters.PrimaryScreenWidth;
        Height = SystemParameters.PrimaryScreenHeight;
    }

    private void Layout()
    {
        if (_web is null || !GetClientRect(_hwnd, out var r)) return;
        try
        {
            _web.Bounds = new System.Drawing.Rectangle(0, 0, r.Right, r.Bottom);
            _web.ZoomFactor = Zoom;
            if (_site is { } s) _host.Resize(s, SiteBounds());
            // Resize is handled by the page. Replaying init here reset its layout on every drag.
        }
        catch (Exception ex) { Log.Warn($"Stage: layout: {ex.Message}"); }
    }

    // The page is designed for 1440 × 900: bigger screens enlarge it, small ones shrink it a little.
    private double Zoom => Math.Clamp(Math.Min((ActualWidth > 0 ? ActualWidth : Width) / 1440, (ActualHeight > 0 ? ActualHeight : Height) / 900), 0.8, 1.8);

    // The whole screen covers the taskbar: nothing to keep clear of it.
    private const double Taskbar = 0;

    private void SendInit() => Send(new JsonObject
    {
        ["type"] = "init", ["lang"] = Loc.Language, ["safe"] = Math.Round(Taskbar / Zoom), ["window"] = _windowed, ["mode"] = _windowed ? "window" : "full", ["look"] = _settings.Look?.DeepClone(),
    });

    private async Task Start()
    {
        if (_starting || _closed) return;
        _starting = true;
        try
        {
            var resources = Task.Run(() => WritePage(_brand));
            var opening = _host.CreateControllerInAsync(_hwnd);
            try { await Task.WhenAll(resources, opening); }
            catch
            {
                if (opening.IsCompletedSuccessfully) opening.Result?.Close();
                throw;
            }
            var web = await opening;
            if (_closed) { web?.Close(); return; }
            if (web is null) { Log.Warn("Stage: WebView2 unavailable"); Failed?.Invoke(); return; }
            _web = web;
            var bg = _brand.LaunchSurface;
            web.DefaultBackgroundColor = System.Drawing.Color.FromArgb(bg.R, bg.G, bg.B);
            var core = web.CoreWebView2;
            core.Settings.IsZoomControlEnabled = false;
            core.IsMuted = true; // the stage only shows: sound comes from the music service
            core.SetVirtualHostNameToFolderMapping(VirtualHost, Folder, CoreWebView2HostResourceAccessKind.DenyCors);
            Directory.CreateDirectory(Media.Queue.OwnPlaylists.Folder);
            core.SetVirtualHostNameToFolderMapping(PlaylistHost, Media.Queue.OwnPlaylists.Folder, CoreWebView2HostResourceAccessKind.Allow);
            Directory.CreateDirectory(Stickers.StickerMaker.Folder);
            core.SetVirtualHostNameToFolderMapping(StickerHost, Stickers.StickerMaker.Folder, CoreWebView2HostResourceAccessKind.DenyCors);
            core.WebMessageReceived += OnMessage;
            core.NavigationStarting += (_, e) => { if (!e.Uri.StartsWith($"https://{VirtualHost}/", StringComparison.Ordinal)) e.Cancel = true; };
            core.NavigationCompleted += async (_, e) =>
            {
                if (e.IsSuccess) return;
                var status = e.WebErrorStatus;
                string text = "";
                try { text = await core.ExecuteScriptAsync("document.body ? document.body.innerText.slice(-200) : ''"); } catch { }
                Log.Warn($"Stage: page failed ({status}) {text}");
            };
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.ProcessFailed += OnProcessFailed;
            Layout();
            _pageVisible = _wantVisible && !IsMinimized;
            web.IsVisible = _pageVisible;
            // Once per process. The CSS sees the right motion mode before the first frame, too.
            var boot = _booted ? "" : "&boot=1";
            var lite = _lite ? "&lite=1" : "";
            core.Navigate($"https://{VirtualHost}/index.html?v={await resources}{boot}{lite}");
        }
        catch (Exception ex)
        {
            Log.Warn($"Stage: could not start: {ex.Message}");
            if (!_closed) Failed?.Invoke();
        }
        finally { _starting = false; }
    }

    // Prepare the embedded assets off the UI thread. Compare the actual contents so a
    // deleted or damaged script is repaired, even when the version number hasn't changed.
    /// <summary>The host name the page files are served under (also by the island's and the mini player's pages).</summary>
    internal const string PageHost = VirtualHost;

    /// <summary>Writes the page files if they are missing or out of date (the island's page needs them too).</summary>
    internal static void EnsurePage() => WritePage(Themes.Brand);

    private static long WritePage(Theme brand)
    {
        lock (PageGate)
        {
            Directory.CreateDirectory(Path.Combine(Folder, "art"));
            var asm = Assembly.GetExecutingAssembly();
            const string prefix = "Cueflow.Stage.web.";
            var stamp = asm.ManifestModule.ModuleVersionId.ToString("N");
            foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith(prefix, StringComparison.Ordinal)))
            {
                using var stream = asm.GetManifestResourceStream(name)!;
                var path = Path.Combine(Folder, name[prefix.Length..]); // looks/… keeps its folder
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (name.EndsWith(".webp", StringComparison.Ordinal)) // pictures go as they are
                {
                    using var copy = new MemoryStream();
                    stream.CopyTo(copy);
                    var bytes = copy.ToArray();
                    if (File.Exists(path) && new FileInfo(path).Length == bytes.Length && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes)) continue;
                    File.WriteAllBytes(path, bytes);
                    continue;
                }
                using var reader = new StreamReader(stream);
                var text = reader.ReadToEnd();
                if (name.EndsWith(".html", StringComparison.Ordinal))
                {
                    var colors = $"--m1:{Theme.Hex(brand.Main)};--m2:{Theme.Hex(brand.Mid)};--m3:{Theme.Hex(brand.Deep)};--launch:{Theme.Hex(brand.LaunchSurface)}";
                    text = text.Replace("/*cueflow-brand*/", colors)
                        .Replace(".css\"", $".css?{stamp}\"").Replace(".js\"", $".js?{stamp}\"");
                }
                if (File.Exists(path) && new FileInfo(path).Length <= 1024 * 1024 && File.ReadAllText(path) == text) continue;
                File.WriteAllText(path, text);
            }
            return File.GetLastWriteTimeUtc(Path.Combine(Folder, "index.html")).Ticks;
        }
    }

    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        Log.Warn($"Stage: process failed ({e.ProcessFailedKind})");
        if (_closed) return;
        if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
        {
            _ready = false;
            try { _web?.CoreWebView2.Reload(); } catch { }
        }
        else if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
        {
            _ready = false;
            _web = null;
            _videoFolder = null;
            _host.BrowserGone();
            // The shared host drops its dead environment on the same event; give it a moment.
            _ = Task.Delay(4000).ContinueWith(_ => Start(), TaskScheduler.FromCurrentSynchronizationContext());
        }
    }

    private void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!e.Source.StartsWith($"https://{VirtualHost}/", StringComparison.Ordinal)) return;
        JsonObject? m;
        try { m = JsonNode.Parse(e.WebMessageAsJson) as JsonObject; }
        catch { return; }
        if (m is null) return;
        // Out of WebView2's event: a command may close this very window.
        Dispatcher.BeginInvoke(() =>
        {
            if (_closed) return;
            if (m["cmd"]?.GetValue<string>() != "ready")
            {
                try { Command?.Invoke(m); }
                catch (Exception ex) { Log.Warn($"Stage: {m["cmd"]}: {ex.Message}"); }
                return;
            }
            Log.Info("Stage: page ready");
            _booted = true;
            _ready = true;
            SendInit();
            Ready?.Invoke();
        });
    }

    public void Send(JsonObject message)
    {
        if (!_ready || _web is null) return;
        try { SendJson(message.ToJsonString()); }
        catch (Exception ex) { Log.Warn($"Stage: serialize: {ex.Message}"); }
    }

    public void SendJson(string json)
    {
        if (!_ready || _web is null) return;
        try { _web.CoreWebView2.PostWebMessageAsJson(json); }
        catch (Exception ex) { Log.Warn($"Stage: send: {ex.Message}"); }
    }

    /// <summary>Stop drawing while a maximized or full-screen app hides the stage.</summary>
    public void SetPageVisible(bool on)
    {
        _wantVisible = on;
        on &= !IsMinimized; // a minimized window draws nothing either
        if (_pageVisible == on || _web is null) return;
        _pageVisible = on;
        ++_visibilityVersion;
        try
        {
            _web.IsVisible = on;
            _web.CoreWebView2.MemoryUsageTargetLevel = on ? CoreWebView2MemoryUsageTargetLevel.Normal : CoreWebView2MemoryUsageTargetLevel.Low;
            // Hidden for good: the page sleeps (no timers, no drawing) and gives memory back; it wakes as it was.
            if (on) _web.CoreWebView2.Resume();
            else _ = SuspendLaterAsync(_visibilityVersion);
        }
        catch { }
    }

    private bool _wantVisible = true;
    private int _visibilityVersion;

    private async Task SuspendLaterAsync(int version)
    {
        await Task.Delay(TimeSpan.FromSeconds(10)); // a window that only passes over the stage does not put it to sleep
        if (version != _visibilityVersion || _pageVisible || _web?.CoreWebView2 is not { } core) return;
        try
        {
            if (await core.TrySuspendAsync() && _pageVisible && !_closed) core.Resume();
        }
        catch { }
    }

    /// <summary>Address the page can play a local video file from.</summary>
    public string? VideoUrl(string path)
    {
        if (_web is null || Path.GetDirectoryName(path) is not { Length: > 0 } dir) return null;
        try
        {
            if (_videoFolder != dir)
            {
                _web.CoreWebView2.SetVirtualHostNameToFolderMapping(VideoHost, dir, CoreWebView2HostResourceAccessKind.DenyCors);
                _videoFolder = dir;
            }
            return $"https://{VideoHost}/{Uri.EscapeDataString(Path.GetFileName(path))}";
        }
        catch (Exception ex) { Log.Warn($"Stage: video folder: {ex.Message}"); return null; }
    }

    /// <summary>Address of an own playlist's uploaded picture.</summary>
    public static string PictureUrl(string file) => $"https://{PlaylistHost}/{Uri.EscapeDataString(file)}";

    /// <summary>Diagnostics: run a script in the page.</summary>
    public Task<string> EvalAsync(string script) => _web?.CoreWebView2.ExecuteScriptAsync(script) ?? Task.FromResult("null");

    /// <summary>Diagnostics: what the page shows right now, as PNG.</summary>
    public async Task SnapAsync(string path)
    {
        if (_web is null) return;
        using var f = File.Create(path);
        await _web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, f);
    }

    protected override void OnClosed(EventArgs e)
    {
        HideSite();
        _closed = true;
        _ready = false;
        try { _web?.Close(); } catch { }
        _web = null;
        base.OnClosed(e);
    }
}
