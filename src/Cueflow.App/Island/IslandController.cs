using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Threading;
using Cueflow.Audio;
using Cueflow.Core;
using Cueflow.Lyrics;
using Cueflow.Media;
using Cueflow.Stage;

namespace Cueflow.Island;

/// <summary>
/// Shows the island while the stage is on but out of sight (minimized, or under a maximized window) and something
/// is loaded; hides it over a full-screen game or film, and when the owner turned it off.
/// </summary>
internal sealed class IslandController : IDisposable
{
    private readonly ConfigStore _config;
    private readonly MediaHub _media;
    private readonly Playback _playback;
    private readonly LyricsController _lyrics;
    private readonly StageController _stage;
    private readonly Func<AudioFrame> _audio;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _bars = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(40) };
    private IslandWindow? _window;
    private string? _shownSong;
    private byte[]? _shownCover;
    private string _place = "";

    public IslandController(ConfigStore config, MediaHub media, Playback playback, LyricsController lyrics, StageController stage, Func<AudioFrame> audio)
    {
        _config = config;
        _media = media;
        _playback = playback;
        _lyrics = lyrics;
        _stage = stage;
        _audio = audio;
        _tick.Tick += (_, _) => Safe.Run("Island", Update);
        _bars.Tick += (_, _) => Safe.Run("Island bars", Bars);
        _tick.Start();
    }

    private bool Wanted =>
        _config.Current.Island.On && _stage.OutOfSight && _media.Track is not null && !FullScreenApp();

    private void Update()
    {
        if (!Wanted)
        {
            if (_window?.IsVisible == true) { _window.Hide(); _bars.Stop(); }
            return;
        }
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
        if (playing && !_bars.IsEnabled) _bars.Start();
        if (!playing && _bars.IsEnabled) { _bars.Stop(); w.SetBars(0, 0, 0, 0); }
    }

    private void Bars()
    {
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
    }
}
