using System.Runtime.InteropServices;
using System.Text;
using Cueflow.Core;
using Cueflow.Lyrics;
using Cueflow.Media;

namespace Cueflow.Wallpaper;

/// <summary>
/// Decides which saved video plays behind the desktop: the clip of the current song if there is one,
/// otherwise another video of the same artist (so unreleased songs get visuals too). The video starts
/// with the song, fades back to the user's wallpaper on pause / stop / exit, and pauses while a
/// maximized or full-screen window hides the desktop. With nothing playing nothing is shown, so the
/// user's wallpaper (or Wallpaper Engine) is never covered at startup.
/// </summary>
internal sealed class WallpaperController : IDisposable
{
    public static readonly string[] VideoExtensions = { ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mkv", ".webm" };

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder sb, int max);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out WorkerW.RECT r);

    private readonly ConfigStore _config;
    private readonly MediaHub _media;
    private readonly AppDatabase _db;
    private readonly VideoWallpaper _video = new();
    private readonly System.Windows.Forms.Timer _coverCheck = new() { Interval = 1500 };
    private readonly System.Windows.Forms.Timer _pauseDelay = new() { Interval = 1500 };
    private readonly Dictionary<string, long> _choice = new(); // track key → chosen video id (this session)
    private string? _trackKey;
    private bool _suspended;

    public WallpaperController(ConfigStore config, MediaHub media, AppDatabase db)
    {
        _config = config;
        _media = media;
        _db = db;
        _video.MonitorMode = config.Current.Wallpaper.Monitors;
        _media.Changed += (_, _) => Evaluate();
        _coverCheck.Tick += (_, _) => CheckCovered();
        _pauseDelay.Tick += (_, _) => { _pauseDelay.Stop(); Evaluate(force: true); };
    }

    /// <summary>Raised when the list of videos for the current artist or the active one changes.</summary>
    public event EventHandler? Changed;

    public bool Enabled
    {
        get => _config.Current.WallpaperEnabled;
        set
        {
            _config.Current.WallpaperEnabled = value;
            _config.Save();
            Evaluate(force: true);
        }
    }

    /// <summary>Screen locked / session switched: stop decoding.</summary>
    public bool Suspended
    {
        get => _suspended;
        set
        {
            _suspended = value;
            if (value) _video.Pause();
            else Evaluate(force: true);
        }
    }

    /// <summary>Artist used for matching: the source's, or the one typed by hand.</summary>
    public string Artist
    {
        get
        {
            var a = _media.Track?.Artist;
            return string.IsNullOrWhiteSpace(a) ? _config.Current.Wallpaper.ManualArtist ?? "" : a;
        }
    }

    public bool ArtistIsManual => string.IsNullOrWhiteSpace(_media.Track?.Artist);

    public void SetManualArtist(string? artist)
    {
        _config.Current.Wallpaper.ManualArtist = string.IsNullOrWhiteSpace(artist) ? null : artist.Trim();
        _config.Save();
        Evaluate(force: true);
    }

    /// <summary>Saved videos of the current artist (the dots above the player).</summary>
    public IReadOnlyList<VideoEntry> ArtistVideos
    {
        get
        {
            var artist = Artist;
            if (artist.Length == 0) return Array.Empty<VideoEntry>();
            var key = LyricsService.Normalize(FirstArtist(artist));
            return _db.GetVideos().Where(v => LyricsService.Normalize(FirstArtist(v.Artist)) == key && File.Exists(v.Path)).ToList();
        }
    }

    public VideoEntry? Active { get; private set; }

    public string DebugState => _video.DebugState;

    /// <summary>The video layer on a monitor while one shows there (the player's glass bends it).</summary>
    public System.Windows.Media.Visual? VideoSurfaceFor(Cueflow.Light.MonitorInfo m) => _video.SurfaceFor(m);

    public IReadOnlyList<VideoEntry> AllVideos => _db.GetVideos();

    public VideoEntry? AddVideo(string path, bool forThisSong)
    {
        var artist = Artist;
        if (artist.Length == 0 || !VideoExtensions.Contains(Path.GetExtension(path).ToLowerInvariant())) return null;
        var entry = _db.AddVideo(path, FirstArtist(artist), forThisSong ? _media.Track?.Title : null);
        if (_trackKey is not null) _choice[_trackKey] = entry.Id;
        Evaluate(force: true);
        return entry;
    }

    /// <summary>Save (or re-save) a video under an explicit artist / song.</summary>
    public void AddVideoFor(string path, string artist, string? title)
    {
        _db.AddVideo(path, artist, title);
        Evaluate(force: true);
    }

    public void RemoveVideo(long id)
    {
        _db.RemoveVideo(id);
        if (Active?.Id == id) Active = null;
        Evaluate(force: true);
    }

    public void Choose(VideoEntry v)
    {
        if (_trackKey is not null) _choice[_trackKey] = v.Id;
        Evaluate(force: true);
    }

    public void ApplyConfig()
    {
        if (_video.MonitorMode != _config.Current.Wallpaper.Monitors)
        {
            _video.MonitorMode = _config.Current.Wallpaper.Monitors;
            _video.Invalidate();
        }
        Evaluate(force: true);
    }

    public void DisplaysChanged() => _video.Invalidate();

    private static string FirstArtist(string a) => a.Split(new[] { ", ", " & ", " feat. ", " ft. ", " x " }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? a;

    private void Evaluate(bool force = false)
    {
        var t = _media.Track;
        var key = t is null ? null : LyricsService.MakeKey(Artist, t.Title);
        bool trackChanged = key != _trackKey;
        _trackKey = key;

        bool playing = _media.State == PlayState.Playing;
        if (!Enabled || t is null || _suspended)
        {
            HideVideo();
            return;
        }
        if (!playing)
        {
            // Short pauses (seeking, track switch) do not flash the wallpaper.
            if (_video.IsShown && !_pauseDelay.Enabled && !force) _pauseDelay.Start();
            else if (force) HideVideo();
            return;
        }
        _pauseDelay.Stop();

        if (!trackChanged && !force && _video.IsShown) { _video.Resume(); return; }

        var videos = ArtistVideos;
        VideoEntry? pick = null;
        if (key is not null && _choice.TryGetValue(key, out var chosen)) pick = videos.FirstOrDefault(v => v.Id == chosen);
        var title = LyricsService.Normalize(t.Title);
        pick ??= videos.FirstOrDefault(v => v.Title is not null && LyricsService.Normalize(v.Title) == title);
        pick ??= videos.FirstOrDefault(v => v.Title is not null && title.Length > 2 && LyricsService.Normalize(v.Title).Contains(title));
        pick ??= Active is { } a && videos.Any(v => v.Id == a.Id) ? a : null;  // same artist: keep the running clip
        pick ??= videos.FirstOrDefault(v => v.Title is null) ?? videos.FirstOrDefault();

        if (pick is null)
        {
            HideVideo();
        }
        else
        {
            Active = pick;
            _video.Show(pick.Path);
            _coverCheck.Enabled = _config.Current.Wallpaper.PauseWhenCovered;
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void HideVideo()
    {
        _pauseDelay.Stop();
        _coverCheck.Stop();
        if (_video.IsShown) _video.Hide();
        if (Active is not null) { Active = null; }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static readonly HashSet<string> DesktopClasses = new() { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd" };

    /// <summary>Pause decoding while something maximized / full screen hides the desktop.</summary>
    private void CheckCovered()
    {
        if (!_video.IsShown) { _coverCheck.Stop(); return; }
        var fg = GetForegroundWindow();
        bool covered = false;
        if (fg != IntPtr.Zero && !IsIconic(fg))
        {
            GetWindowThreadProcessId(fg, out var pid);
            var sb = new StringBuilder(64);
            GetClassName(fg, sb, sb.Capacity);
            if (pid != Environment.ProcessId && !DesktopClasses.Contains(sb.ToString()))
            {
                covered = IsZoomed(fg);
                if (!covered && GetWindowRect(fg, out var r))
                {
                    var primary = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
                    covered = r.Left <= primary.Left && r.Top <= primary.Top && r.Right >= primary.Right && r.Bottom >= primary.Bottom;
                }
            }
        }
        if (covered) _video.Pause();
        else _video.Resume();
    }

    public void Dispose()
    {
        _coverCheck.Dispose();
        _pauseDelay.Dispose();
        _video.Dispose();
    }
}
