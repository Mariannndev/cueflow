using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Threading;
using Cueflow.Audio;
using Cueflow.Core;
using Cueflow.Lyrics;
using Cueflow.Media;
using Cueflow.Stage;
using Microsoft.Web.WebView2.Core;

namespace Cueflow.Island;

/// <summary>
/// Shows the island while the stage is on but out of sight (minimized, or under a maximized window) and something
/// is loaded; hides it over a full-screen game or film, and when the owner turned it off.
/// The island is the plain one (<see cref="IslandWindow"/>) or a look picked in the gallery (<see cref="IslandWebWindow"/>);
/// a look that cannot be shown gives way to the plain one until Cueflow starts again.
/// </summary>
internal sealed class IslandController : IDisposable
{
    private readonly ConfigStore _config;
    private readonly MediaHub _media;
    private readonly Playback _playback;
    private readonly LyricsController _lyrics;
    private readonly StageController _stage;
    private readonly Func<AudioFrame> _audio;
    private readonly Func<Task<CoreWebView2Environment?>> _browser;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _bars = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(40) };
    private IslandWindow? _window;
    private IslandWebWindow? _page;
    private string? _broken, _pagePlace;
    private string? _shownSong;
    private byte[]? _shownCover;
    private string _place = "";

    public IslandController(ConfigStore config, MediaHub media, Playback playback, LyricsController lyrics, StageController stage, Func<AudioFrame> audio,
        Func<Task<CoreWebView2Environment?>> browser)
    {
        _config = config;
        _media = media;
        _playback = playback;
        _lyrics = lyrics;
        _stage = stage;
        _audio = audio;
        _browser = browser;
        _tick.Tick += (_, _) => Safe.Run("Island", Update);
        _bars.Tick += (_, _) => Safe.Run("Island bars", Bars);
        _tick.Start();
    }

    private bool Wanted =>
        _config.Current.Island.On && _stage.OutOfSight && _media.Track is not null && !FullScreenApp();

    /// <summary>The picked look, or null for the plain island.</summary>
    private string? Look => _config.Current.Island.Look is { Length: > 0 } look && look != _broken ? look : null;

    private void Update()
    {
        if (!Wanted)
        {
            if (_window?.IsVisible == true) _window.Hide();
            if (_page?.Visible == true) _page.Hide();
            _bars.Stop();
            return;
        }
        if (Look is { } look) { ShowPage(look); return; }
        if (_page is not null) { _page.Close(); _page = null; _shownSong = null; }
        var w = _window ??= Create();
        if (_place != _config.Current.Island.Place) { _place = _config.Current.Island.Place; w.Place(_place); }
        var t = _media.Track!;
        bool fresh = !w.IsVisible;
        if (fresh) w.Show();
        string song = t.Title + "\n" + t.Artist;
        if (song != _shownSong || !ReferenceEquals(t.CoverBytes, _shownCover))
        {
            bool newSong = _shownSong is not null && song != _shownSong;
            _shownSong = song;
            _shownCover = t.CoverBytes;
            var accent = Imaging.PaletteExtractor.FromBytes(t.CoverBytes).Accent;
            w.SetTrack(t.Title, t.Artist, Player.Images.FromBytes(t.CoverBytes, 120),
                Color.FromRgb((byte)(accent.X * 255), (byte)(accent.Y * 255), (byte)(accent.Z * 255)), peek: newSong && !fresh);
        }
        bool playing = _media.State == PlayState.Playing;
        int i = _lyrics.Doc.IndexAt(_lyrics.Now);
        string line = _lyrics.Doc.Synced && i >= 0 && i < _lyrics.Doc.Lines.Count ? _lyrics.Doc.Lines[i].Text : "";
        w.SetState(playing, _media.Position, _media.Duration, _playback.Liked, line);
        _bars.Interval = TimeSpan.FromMilliseconds(40);
        if (playing && !_bars.IsEnabled) _bars.Start();
        if (!playing && _bars.IsEnabled) { _bars.Stop(); w.SetBars(0, 0, 0, 0); }
    }

    private void ShowPage(string look)
    {
        if (_window?.IsVisible == true) { _window.Hide(); _bars.Stop(); }
        if (_page is not null && _page.Look != look) { _page.Close(); _page = null; }
        if (_page is null)
        {
            _page = CreatePage(look);
            _pagePlace = null;
            _shownSong = null;
        }
        var w = _page;
        var place = _config.Current.Island.Place;
        if (_pagePlace != place) { _pagePlace = place; w.Place(place); }
        var t = _media.Track!;
        bool fresh = !w.Visible;
        if (fresh) w.Show();
        string song = t.Title + "\n" + t.Artist;
        if (song != _shownSong || !ReferenceEquals(t.CoverBytes, _shownCover))
        {
            bool newSong = _shownSong is not null && song != _shownSong;
            _shownSong = song;
            _shownCover = t.CoverBytes;
            var accent = Imaging.PaletteExtractor.FromBytes(t.CoverBytes).Accent;
            w.SetTrack(t.Title, t.Artist, t.CoverBytes, Color.FromRgb((byte)(accent.X * 255), (byte)(accent.Y * 255), (byte)(accent.Z * 255)), peek: newSong && !fresh);
        }
        bool playing = _media.State == PlayState.Playing;
        var lines = _lyrics.Doc.Lines;
        int i = _lyrics.Doc.IndexAt(_lyrics.Now);
        string Line(int k) => _lyrics.Doc.Synced && k >= 0 && k < lines.Count ? lines[k].Text : "";
        w.SetState(playing, _media.Position, _media.Duration, _playback.Liked, Line(i), Line(i + 1));
        _bars.Interval = TimeSpan.FromMilliseconds(33); // the page gets the whole sound, as often as the stage does
        if (playing && !_bars.IsEnabled) _bars.Start();
        if (!playing && _bars.IsEnabled) _bars.Stop();
    }

    private void Bars()
    {
        if (_page is { Visible: true } page) { page.SetSound(_audio()); return; }
        if (_window is not { IsVisible: true } w) { _bars.Stop(); return; }
        var f = _audio();
        var b = f.Bands;
        float Avg(int from, int to) { float s = 0; for (int k = from; k < to && k < b.Length; k++) s += b[k]; return s / Math.Max(1, to - from); }
        w.SetBars(Math.Max(f.Bass, Avg(0, 4)), Avg(4, 10), Avg(10, 18), Math.Max(f.High, Avg(18, 32)));
    }

    private IslandWindow Create()
    {
        var w = new IslandWindow();
        w.PlayPause += _playback.PlayPause;
        w.Next += _playback.Next;
        w.Previous += _playback.Previous;
        w.Like += () => _playback.SetLiked(_playback.Liked != true);
        w.Seek += _playback.Seek;
        w.OpenStage += () => { w.Hide(); _stage.Bring(); };
        w.PlaceChanged += p => { _config.Current.Island.Place = p; _config.Save(); };
        w.TurnOff += () => { _config.Current.Island.On = false; _config.Save(); _config.RaiseChanged(); w.Hide(); };
        return w;
    }

    private IslandWebWindow CreatePage(string look)
    {
        var w = new IslandWebWindow(look, _browser);
        w.PlayPause += _playback.PlayPause;
        w.Next += _playback.Next;
        w.Previous += _playback.Previous;
        w.Like += () => _playback.SetLiked(_playback.Liked != true);
        w.Seek += _playback.Seek;
        w.OpenStage += () => { w.Hide(); _stage.Bring(); };
        w.PlaceChanged += p => { _config.Current.Island.Place = p; _config.Save(); };
        w.TurnOff += () => { _config.Current.Island.On = false; _config.Save(); _config.RaiseChanged(); w.Hide(); };
        w.Failed += _ =>
        {
            // Until the next start: the plain island stands in, with no window left behind.
            _broken = look;
            if (!ReferenceEquals(_page, w)) return;
            _page = null;
            _shownSong = null;
            w.Close();
            Safe.Run("Island", Update);
        };
        return w;
    }

    // ---------- games and films ----------

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int max);

    /// <summary>A window covering the whole main screen, taskbar too: a game or a film the island must not lie over.</summary>
    private static bool FullScreenApp()
    {
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || !GetWindowRect(fg, out var r)) return false;
        var name = new System.Text.StringBuilder(64);
        GetClassName(fg, name, name.Capacity);
        if (name.ToString() is "WorkerW" or "Progman" or "Shell_TrayWnd" or "XamlExplorerHostIslandWindow" or "Windows.UI.Core.CoreWindow") return false;
        var screen = System.Windows.Forms.Screen.FromHandle(fg);
        return screen.Primary && r.Left <= screen.Bounds.Left && r.Top <= screen.Bounds.Top && r.Right >= screen.Bounds.Right && r.Bottom >= screen.Bounds.Bottom;
    }

    public void Dispose()
    {
        _tick.Stop();
        _bars.Stop();
        _window?.Close();
        _page?.Close();
    }
}
