using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Cueflow.Core;
using Cueflow.Imaging;
using Cueflow.Lyrics;
using Cueflow.Media;
using Cueflow.Media.Local;
using Cueflow.Wallpaper;

namespace Cueflow.Player;

/// <summary>The second of Cueflow's two modes: feeds the mini player bar and carries out what is pressed on it.</summary>
internal sealed class MiniController : IDisposable
{
    private const double Margin = 24;

    private readonly ConfigStore _config;
    private readonly MediaHub _media;
    private readonly Playback _playback;
    private readonly LyricsController _lyrics;
    private readonly WallpaperController _wallpaper;
    private readonly MiniPlayer _bar = new();
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private int _count;
    private string? _shownSong;
    private byte[]? _shownCover;
    private bool _wanted, _pending, _placed;
    private bool? _wantPlaying;
    private DateTime _wantAt;
    private bool _shownPlaying;

    public MiniController(ConfigStore config, MediaHub media, Playback playback, LyricsController lyrics, WallpaperController wallpaper)
    {
        _config = config;
        _media = media;
        _playback = playback;
        _lyrics = lyrics;
        _wallpaper = wallpaper;

        // Every press shows at once: the services take 1–3 s to report it.
        _bar.PlayPause += () =>
        {
            _wantPlaying = !_shownPlaying;
            _wantAt = DateTime.UtcNow;
            playback.PlayPause();
            Update();
        };
        _bar.Next += () => { playback.Next(); Update(); };
        _bar.Previous += () => { playback.Previous(); Update(); };
        _bar.Seek += t => { playback.Seek(t); Update(); };
        _bar.VolumeChanged += playback.SetVolume;
        _bar.LikeChanged += playback.SetLiked;
        _bar.StageRequested += () => StageRequested?.Invoke(null);
        _bar.SourceRequested += () => PlatformsMenu().IsOpen = true;
        _bar.MenuRequested += () => MainMenu().IsOpen = true;
        _bar.HideRequested += () => HideRequested?.Invoke();
        _bar.ExitRequested += () => ExitRequested?.Invoke();
        _bar.Moved += SavePlace;
        _bar.PinChanged += on => { _config.Current.Mini.OnTop = on; _config.Save(); _config.RaiseChanged(); };
        _media.Changed += OnMediaChanged;
        _tick.Tick += (_, _) => Core.Safe.Run("Mini tick", () => Tick());
        System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(_bar);
    }

    /// <summary>Go to the stage, optionally with a platform's library open.</summary>
    public event Action<string?>? StageRequested;
    public event Action? WindowRequested;
    public event Action<string>? SignInRequested;
    public event Action? SettingsRequested, AccountsRequested, EffectsRequested, ClearDeskRequested, HideRequested, ExitRequested;

    public Window Window => _bar;

    public void Show()
    {
        if (_wanted) return;
        _wanted = true;
        _bar.SetTopmostMode(_config.Current.Mini.OnTop);
        _bar.Show();
        if (!_placed) { _placed = true; _bar.UpdateLayout(); Place(); }
        _shownSong = null;
        Update();
        _tick.Start();
    }

    public void Hide()
    {
        _wanted = false;
        _tick.Stop();
        _bar.Hide();
    }

    public void ApplyConfig() => _bar.SetTopmostMode(_config.Current.Mini.OnTop);

    private Palette _cover = Palette.Default;

    public void SetPalette(Palette p)
    {
        _cover = p;
        _bar.SetAccent(Themes.Active is { } theme ? theme.Accent : p == Palette.Default ? StageStyle.NeutralAccentColor : StageStyle.Lift(p));
    }

    /// <summary>The palette was changed in the settings.</summary>
    public void ThemeChanged() { SetPalette(_cover); _bar.SetBrand(Themes.Brand); }

    // ---------- what plays ----------

    private void OnMediaChanged(object? sender, EventArgs e)
    {
        if (!_wanted || _pending) return;
        _pending = true;
        _bar.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { _pending = false; if (_wanted) Update(); });
    }

    private void Tick()
    {
        Update(); // four times a second: a press or a new track shows at once
        if (++_count % 4 == 0) { HideUnderFullScreen(); ShowNeighbours(); } // the queue can change under the same song
        // No lyrics line under the mini player: the card alone (the stage still shows them).
    }

    private string? Line()
    {
        int i = _lyrics.Doc.IndexAt(_lyrics.Now);
        return i >= 0 && i < _lyrics.Doc.Lines.Count && _lyrics.Doc.Lines[i].Text is { Length: > 0 } text ? text : null;
    }

    private void Update()
    {
        var t = _media.Track;
        var song = t is null ? "" : t.Title + "\n" + t.Artist;
        if (song != _shownSong || !ReferenceEquals(t?.CoverBytes, _shownCover))
        {
            _shownSong = song;
            _shownCover = t?.CoverBytes;
            _bar.SetTrack(t?.Title ?? Loc.T("tray.nothingPlaying"), t?.Artist ?? "", Images.FromBytes(t?.CoverBytes, 120));
            ShowNeighbours();
        }
        // A track that is only being opened has no running clock yet.
        bool playing = _media.State == PlayState.Playing && !_media.IsUpcomingActive;
        if (_wantPlaying is { } want)
        {
            if (playing == want || DateTime.UtcNow - _wantAt > TimeSpan.FromSeconds(3)) _wantPlaying = null;
            else playing = want;
        }
        _shownPlaying = playing;
        _bar.SetState(playing, _media.Position, _media.Duration);
        _bar.SetVolume(_playback.Volume);
        _bar.SetLiked(_playback.Liked);
        _bar.SetSource(_playback.CurrentName, Brand(_playback.Current), _playback.Current);
    }

    private (string?, string?) _shownNeighbours;

    /// <summary>The side covers of the carousel: read off the UI thread (they may need a download), shown when both are in.</summary>
    private void ShowNeighbours()
    {
        var want = _playback.NeighbourImages();
        if (want == _shownNeighbours) return;
        _shownNeighbours = want;
        _ = Task.Run(() => (Cueflow.Media.Catalog.ImageCache.Load(want.Item1), Cueflow.Media.Catalog.ImageCache.Load(want.Item2))).ContinueWith(t =>
        {
            if (t.IsFaulted || _shownNeighbours != want) return;
            _bar.SetNeighbours(Images.FromBytes(t.Result.Item1, 120), Images.FromBytes(t.Result.Item2, 120));
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private static Color Brand(string? id) => id switch
    {
        "spotify" => Color.FromRgb(0x1D, 0xB9, 0x54),
        "soundcloud" => Color.FromRgb(0xFF, 0x55, 0x00),
        "ytmusic" => Color.FromRgb(0xFF, 0x00, 0x33),
        "applemusic" => Color.FromRgb(0xFA, 0x2D, 0x48),
        "amazon" => Color.FromRgb(0x25, 0xD1, 0xDA),
        "deezer" => Color.FromRgb(0xA2, 0x38, 0xFF),
        "local" => Color.FromRgb(0x8B, 0x7C, 0xF6),
        _ => Color.FromRgb(0x8A, 0x8A, 0x96),
    };

    // ---------- menus ----------

    public ContextMenu PlatformsMenu()
    {
        var menu = StageStyle.Menu(_bar);
        menu.PlacementTarget = _bar.SourceAnchor;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
        var all = _playback.Platforms();
        foreach (var p in all.Where(p => p.SignedIn || p.Id == _playback.Current))
        {
            var item = StageStyle.MenuItem(p.Name, () => { if (p.SignedIn) StageRequested?.Invoke(p.Id); else SignInRequested?.Invoke(p.Id); },
                p.Id == _playback.Current ? Loc.T("mini.playingNow") : p.SignedIn ? null : Loc.T("accounts.signIn"));
            item.Icon = new System.Windows.Shapes.Ellipse { Width = 10, Height = 10, Fill = new SolidColorBrush(Brand(p.Id)) };
            menu.Items.Add(item);
        }
        if (all.Any(p => !p.SignedIn && p.Id != _playback.Current))
            menu.Items.Add(StageStyle.MenuItem(Loc.T("platforms.signInOther"), () => AccountsRequested?.Invoke()));
        return menu;
    }

    public ContextMenu MainMenu()
    {
        var menu = StageStyle.Menu(_bar);
        void Add(string key, Action action) => menu.Items.Add(StageStyle.MenuItem(Loc.T(key), action));
        void Toggle(string key, bool on, Action<bool> set)
        {
            var item = StageStyle.MenuItem(Loc.T(key), () => { set(!on); _config.Save(); });
            item.IsChecked = on;
            menu.Items.Add(item);
        }

        Add("player.stage", () => StageRequested?.Invoke(null));
        Add("stage.window", () => WindowRequested?.Invoke());
        menu.Items.Add(new Separator());
        Toggle("mini.onTop", _config.Current.Mini.OnTop, v => { _config.Current.Mini.OnTop = v; _bar.SetTopmostMode(v); });
        if (_lyrics.Query is not null)
        {
            Add("lyrics.timing", () => new LyricsTimingWindow(_lyrics).Show());
            // The song may have ended while the menu was open: nothing to look for then.
            Add("lyrics.other", () => { if (_lyrics.Query is not null) new OtherLyricsWindow(_lyrics).Show(); });
        }
        menu.Items.Add(new Separator());
        Add("mini.addMusic", () => _ = AddFolder());
        Add("wallpaper.manager", () => new VideoManagerWindow(_wallpaper).Show());
        Add("fx.title", () => EffectsRequested?.Invoke());
        Add("desk.clear", () => ClearDeskRequested?.Invoke());
        menu.Items.Add(new Separator());
        Add("tray.settings", () => SettingsRequested?.Invoke());
        Add("mini.hide", () => HideRequested?.Invoke());
        return menu;
    }

    private async Task AddFolder()
    {
        using var dlg = new System.Windows.Forms.FolderBrowserDialog { ShowNewFolderButton = false };
        if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        var paths = _config.Current.Player.LibraryPaths;
        if (!paths.Contains(dlg.SelectedPath, StringComparer.OrdinalIgnoreCase)) paths.Add(dlg.SelectedPath);
        _config.Save();
        await _media.Local.Library.AddAsync(new[] { dlg.SelectedPath });
    }

    // ---------- place ----------

    /// <summary>Where the owner left it, or the bottom middle; always fully on a screen that exists.</summary>
    public void Place()
    {
        var m = _config.Current.Mini;
        double w = _bar.ActualWidth, h = _bar.ActualHeight;
        var area = SystemParameters.WorkArea;
        double left = m.Left ?? area.Left + (area.Width - w) / 2, top = m.Top ?? area.Bottom - h - Margin;
        bool visible = ScreenPlace.Seen(left, top, w, Math.Min(h, 32));
        _bar.Left = visible ? left : area.Left + (area.Width - w) / 2;
        _bar.Top = visible ? top : area.Bottom - h - Margin;
    }

    private void SavePlace()
    {
        _config.Current.Mini.Left = _bar.Left;
        _config.Current.Mini.Top = _bar.Top;
        _config.Save();
    }

    // ---------- games and films ----------

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int max);

    /// <summary>An always-on-top bar must not lie over a game or a full-screen film.</summary>
    private void HideUnderFullScreen()
    {
        bool full = false;
        var fg = GetForegroundWindow();
        var mine = new System.Windows.Interop.WindowInteropHelper(_bar).Handle;
        if (_config.Current.Mini.OnTop && fg != IntPtr.Zero && fg != mine && GetWindowRect(fg, out var r))
        {
            var name = new System.Text.StringBuilder(64);
            GetClassName(fg, name, name.Capacity);
            var screen = System.Windows.Forms.Screen.FromHandle(fg);
            full = name.ToString() is not ("WorkerW" or "Progman" or "Shell_TrayWnd" or "XamlExplorerHostIslandWindow" or "Windows.UI.Core.CoreWindow") &&
                   screen.Equals(System.Windows.Forms.Screen.FromHandle(mine)) &&
                   r.Left <= screen.Bounds.Left && r.Top <= screen.Bounds.Top && r.Right >= screen.Bounds.Right && r.Bottom >= screen.Bounds.Bottom;
        }
        if (full == _bar.IsVisible) { if (full) _bar.Hide(); else _bar.Show(); }
    }

    public void Dispose()
    {
        _media.Changed -= OnMediaChanged;
        _tick.Stop();
        _bar.ClosingForGood = true;
        _bar.Close();
    }
}
