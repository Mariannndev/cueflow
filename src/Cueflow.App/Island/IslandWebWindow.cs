using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Windows.Controls.Primitives;
using System.Windows.Forms;
using System.Windows.Media.Imaging;
using Cueflow.Audio;
using Cueflow.Core;
using Microsoft.Web.WebView2.Core;
using Color = System.Windows.Media.Color;
using ContextMenu = System.Windows.Controls.ContextMenu;
using MenuItem = System.Windows.Controls.MenuItem;
using Separator = System.Windows.Controls.Separator;

namespace Cueflow.Island;

/// <summary>
/// The island drawn by one of the looks picked in the gallery: a page (Stage\web\surface.html) in a window of its own
/// under the top edge of the screen. The window has no surface of its own, so the page's clear parts show the desktop;
/// it is cut to the island's outline (its shadow included), so clicks beside the island reach the window below; and
/// it never takes the focus. It takes the same calls as <see cref="IslandWindow"/>, so the controller can show either.
/// </summary>
internal sealed class IslandWebWindow : Form
{
    /// <summary>The page's box in its own pixels: the open island is at most 480 × 190 inside it.</summary>
    public const double W = 520, H = 210;

    private readonly Func<Task<CoreWebView2Environment?>> _environment;
    private readonly Dictionary<string, JsonObject> _last = new(); // the latest of each kind, for a page that (re)starts
    private readonly DateTime _born = DateTime.UtcNow;
    private CoreWebView2Controller? _web;
    private bool _listening, _closed, _failed;
    private TimeSpan _duration;
    private byte[]? _coverBytes;
    private string _coverUrl = "";
    private string _place = "center";
    private RectangleF _shape = new(0, 0, (float)W, (float)H);

    public IslandWebWindow(string look, Func<Task<CoreWebView2Environment?>> environment)
    {
        Look = look;
        _environment = environment;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        Text = "Cueflow";
        TopMost = true;
        Place("center");
    }

    /// <summary>The id of the look, as the gallery gives it (claude-island-2).</summary>
    public string Look { get; }

    /// <summary>How long the look took to appear after the window was made.</summary>
    public TimeSpan? ReadyAfter { get; private set; }

    public event Action? PlayPause, Next, Previous, Like, OpenStage, TurnOff, Ready;
    public event Action<TimeSpan>? Seek;
    public event Action<string>? PlaceChanged;

    /// <summary>The look cannot be shown (no WebView2, a missing file, an error in it): show the plain island instead.</summary>
    public event Action<string>? Failed;

    // ---------- the window ----------

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.Style = unchecked((int)0x80000000); // WS_POPUP
            // WS_EX_NOREDIRECTIONBITMAP (no surface of its own) | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST
            cp.ExStyle |= 0x00200000 | 0x08000000 | 0x80 | 0x8;
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x21) { m.Result = 3; return; } // WM_MOUSEACTIVATE: MA_NOACTIVATE, a click never takes the focus
        base.WndProc(ref m);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { } // nothing of its own to paint

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Cut();
        _ = Start();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_web is not null) _web.Bounds = ClientRectangle;
        Cut();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (_web is not null) _web.IsVisible = Visible; // a hidden page does no work
        Send("visible", new JsonObject { ["on"] = Visible });
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        Place(_place);
    }

    private async Task Start()
    {
        try
        {
            var env = await _environment();
            if (_closed) return;
            if (env is null) { Fail("WebView2 is not available"); return; }
            await Task.Run(Stage.StageWindow.EnsurePage); // the page's files, as the stage writes them
            var web = await env.CreateCoreWebView2ControllerAsync(Handle);
            if (_closed) { web.Close(); return; }
            _web = web;
            web.DefaultBackgroundColor = System.Drawing.Color.Transparent;
            web.Bounds = ClientRectangle;
            web.IsVisible = Visible;
            var core = web.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.IsMuted = true;
            Streaming.WebPlayerHost.Quiet(core);
            core.SetVirtualHostNameToFolderMapping(Stage.StageWindow.PageHost, Stage.StageWindow.Folder, CoreWebView2HostResourceAccessKind.DenyCors);
            core.WebMessageReceived += OnMessage;
            core.NavigationStarting += (_, e) => { if (!e.Uri.StartsWith($"https://{Stage.StageWindow.PageHost}/", StringComparison.Ordinal)) e.Cancel = true; };
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.ProcessFailed += (_, e) =>
            {
                Log.Warn($"Island: page process failed ({e.ProcessFailedKind})");
                // The browser starts its helper processes (graphics, sound, network) again by itself: the page lives on.
                if (e.ProcessFailedKind is not (CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive
                    or CoreWebView2ProcessFailedKind.BrowserProcessExited)) return;
                _listening = false;
                if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited && !_closed) core.Reload();
                else Fail($"browser gone ({e.ProcessFailedKind})");
            };
            core.Navigate($"https://{Stage.StageWindow.PageHost}/surface.html?kind=island&look={Uri.EscapeDataString(Look)}");
        }
        catch (Exception ex)
        {
            Fail(ex.Message);
        }
    }

    private void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        JsonObject? m;
        try { m = JsonNode.Parse(e.WebMessageAsJson) as JsonObject; } catch { return; }
        if (m is null) return;
        Safe.Run("Island page", () =>
        {
            switch ((string?)m["cmd"])
            {
                case "hello": // the page is there (again): it gets what it missed
                    _listening = true;
                    foreach (var o in _last.Values) Post(o);
                    break;
                case "ready":
                    ReadyAfter ??= DateTime.UtcNow - _born;
                    Log.Info($"Island: look {Look} shown in {ReadyAfter.Value.TotalMilliseconds:0} ms");
                    Ready?.Invoke();
                    break;
                case "shape": // the outline of what the island draws, in the page's pixels
                    if (Num(m["x"]) is { } x && Num(m["y"]) is { } y && Num(m["w"]) is { } w && Num(m["h"]) is { } h)
                    {
                        _shape = new RectangleF((float)x, (float)y, (float)w, (float)h);
                        Cut();
                    }
                    break;
                case "play": PlayPause?.Invoke(); break;
                case "next": Next?.Invoke(); break;
                case "prev": Previous?.Invoke(); break;
                case "like": Like?.Invoke(); break;
                case "stage": OpenStage?.Invoke(); break;
                case "seek":
                    if (Num(m["f"]) is { } at && _duration > TimeSpan.Zero) Seek?.Invoke(_duration * Math.Clamp(at, 0, 1));
                    break;
                case "menu": ShowMenu(); break;
                case "error": Log.Warn($"Island page ({Look}): {(string?)m["text"]}"); break;
                case "failed": Fail((string?)m["text"] ?? "the look did not start"); break;
            }
        });
    }

    private static double? Num(JsonNode? n) => n is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d) ? d : null;

    /// <summary>The window keeps only the island's outline: everything beside it lets the clicks through.</summary>
    private void Cut()
    {
        if (!IsHandleCreated) return;
        double k = PixelScale;
        var r = Rectangle.FromLTRB((int)Math.Floor(_shape.Left * k), (int)Math.Floor(_shape.Top * k), (int)Math.Ceiling(_shape.Right * k), (int)Math.Ceiling(_shape.Bottom * k));
        r.Intersect(ClientRectangle);
        if (r.Width <= 0 || r.Height <= 0) r = new Rectangle(0, 0, 1, 1);
        SetWindowRgn(Handle, CreateRectRgn(r.Left, r.Top, r.Right, r.Bottom), true); // the window owns the region from now on
    }

    /// <summary>Screen pixels in one of the page's.</summary>
    private double PixelScale => (IsHandleCreated ? GetDpiForWindow(Handle) : DeviceDpi) / 96.0;

    // ---------- what it shows ----------

    public void SetTrack(string title, string artist, byte[]? cover, Color accent, bool peek)
    {
        if (!ReferenceEquals(cover, _coverBytes))
        {
            _coverBytes = cover;
            _coverUrl = DataUrl(cover);
        }
        Send("track", new JsonObject
        {
            ["key"] = title + "\n" + artist,
            ["title"] = title,
            ["artist"] = artist,
            ["art"] = _coverUrl,
            ["accent"] = $"#{accent.R:x2}{accent.G:x2}{accent.B:x2}",
        });
        // A new song: the island opens for a moment to say what it is.
        if (peek && Visible) Send("peek", new JsonObject());
    }

    public void SetState(bool playing, TimeSpan position, TimeSpan duration, bool? liked, string line, string nextLine)
    {
        _duration = duration;
        Send("state", new JsonObject
        {
            ["playing"] = playing,
            ["pos"] = Math.Round(position.TotalSeconds, 2),
            ["dur"] = Math.Round(duration.TotalSeconds, 2),
            ["liked"] = liked == true,
            ["line"] = line,
            ["nextLine"] = nextLine,
        });
    }

    /// <summary>The sound, about 30 times a second while the music plays.</summary>
    public void SetSound(AudioFrame f)
    {
        if (!Visible || !_listening) return;
        var bands = new JsonArray();
        foreach (var b in f.Bands) bands.Add(Math.Round(b, 3));
        Send("audio", new JsonObject { ["bands"] = bands, ["pulse"] = Math.Round(f.Pulse, 3), ["level"] = Math.Round(f.Level, 3) });
    }

    /// <summary>Opens or closes it from outside (the checks of the looks).</summary>
    internal void SetOpen(bool open) => Send("open", new JsonObject { ["on"] = open });

    /// <summary>Under the top edge of the main screen's work area: in the middle, or at the left or right.</summary>
    public void Place(string where)
    {
        _place = where;
        var screen = Screen.PrimaryScreen ?? Screen.AllScreens[0];
        var area = screen.WorkingArea;
        double k = MonitorScale(area);
        int w = (int)Math.Round(W * k), h = (int)Math.Round(H * k);
        int x = where switch
        {
            "left" => area.Left,
            "right" => area.Right - w,
            _ => area.Left + (area.Width - w) / 2,
        };
        Bounds = new Rectangle(x, area.Top, w, h);
        Send("place", new JsonObject { ["where"] = where });
    }

    // ---------- the page ----------

    private void Send(string type, JsonObject o)
    {
        o["type"] = type;
        if (type is not ("audio" or "peek")) _last[type] = o; // a page that starts late gets the latest of these
        if (_listening) Post(o);
    }

    private void Post(JsonObject o)
    {
        if (_closed || _web is null) return;
        try { _web.CoreWebView2.PostWebMessageAsJson(o.ToJsonString()); }
        catch (Exception ex) { Log.Warn($"Island: page message failed: {ex.Message}"); }
    }

    private void Fail(string why)
    {
        if (_failed) return;
        _failed = true;
        Log.Warn($"Island: look {Look} failed, the plain island takes its place: {why}");
        Failed?.Invoke(why);
    }

    /// <summary>The cover as a small JPEG in the page's own words: data:image/jpeg;base64,…</summary>
    private static string DataUrl(byte[]? bytes)
    {
        if (Player.Images.FromBytes(bytes, 240) is not BitmapSource image) return "";
        try
        {
            var jpeg = new JpegBitmapEncoder { QualityLevel = 88 };
            jpeg.Frames.Add(BitmapFrame.Create(image));
            using var stream = new MemoryStream();
            jpeg.Save(stream);
            return "data:image/jpeg;base64," + Convert.ToBase64String(stream.ToArray());
        }
        catch (Exception ex)
        {
            Log.Warn($"Island: cover not encoded: {ex.Message}");
            return "";
        }
    }

    private void ShowMenu()
    {
        var m = new ContextMenu { Placement = PlacementMode.MousePoint };
        var open = new MenuItem { Header = Loc.T("island.openStage") };
        open.Click += (_, _) => OpenStage?.Invoke();
        var place = new MenuItem { Header = Loc.T("island.place") };
        foreach (var p in new[] { "left", "center", "right" })
        {
            var item = new MenuItem { Header = Loc.T("island." + p) };
            item.Click += (_, _) => PlaceChanged?.Invoke(p);
            place.Items.Add(item);
        }
        var off = new MenuItem { Header = Loc.T("island.off") };
        off.Click += (_, _) => TurnOff?.Invoke();
        m.Items.Add(open);
        m.Items.Add(place);
        m.Items.Add(new Separator());
        m.Items.Add(off);
        m.IsOpen = true;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _closed = true;
        _listening = false;
        try { _web?.Close(); } catch { }
        _web = null;
        base.OnFormClosed(e);
    }

    private static double MonitorScale(Rectangle area)
    {
        try
        {
            var mon = MonitorFromPoint(new POINT { X = area.Left + area.Width / 2, Y = area.Top + area.Height / 2 }, 2);
            if (GetDpiForMonitor(mon, 0, out var dpi, out _) == 0 && dpi > 0) return dpi / 96.0;
        }
        catch { }
        return 1;
    }

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);
}
