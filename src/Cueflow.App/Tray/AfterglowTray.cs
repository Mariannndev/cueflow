using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using Cueflow.Audio;
using Cueflow.Core;
using Cueflow.Imaging;
using Cueflow.Media;

namespace Cueflow.Tray;

/// <summary>
/// Notification-area icon and menu. The icon animates only while music plays and is audible;
/// at idle the timer stops completely (0 FPS) and restarts on <see cref="LoopbackAnalyzer.AudioResumed"/>.
/// </summary>
internal sealed class AfterglowTray : IDisposable
{
    private const int FpsNormal = 24;
    private const int FpsOptimized = 8;

    private readonly ConfigStore _config;
    private readonly LoopbackAnalyzer _audio;
    private readonly IMediaProvider _media;
    private readonly NotifyIcon _notify;
    private readonly ContextMenuStrip _menu = new();
    private readonly AfterglowIconRenderer _renderer = new();
    private readonly System.Windows.Forms.Timer _timer = new();

    private CoverArt? _cover;
    private string? _coverKey;
    private bool _suspended;          // screen locked / session not active
    private bool _optimized;

    public AfterglowTray(ConfigStore config, LoopbackAnalyzer audio, IMediaProvider media)
    {
        _config = config;
        _audio = audio;
        _media = media;

        _notify = new NotifyIcon
        {
            ContextMenuStrip = _menu,
            Text = "Cueflow",
        };
        _notify.MouseClick += (_, e) =>
        {
            // Left click shows / hides the glass player.
            if (e.Button == MouseButtons.Left) StageRequested?.Invoke(this, EventArgs.Empty);
        };
        _menu.Opening += (_, _) => BuildMenu();

        _timer.Tick += (_, _) => Core.Safe.Run("Tray tick", () => Tick());

        _media.Changed += (_, _) => OnMediaChanged();
        _media.SourceConflict += (_, pair) =>
            _notify.ShowBalloonTip(5000, Loc.T("tray.conflict.title"),
                Loc.T("tray.conflict.body", pair.A.DisplayName, pair.B.DisplayName), ToolTipIcon.Info);
        _audio.AudioResumed += (_, _) => UpdateTimer();
        Loc.Changed += (_, _) => UpdateText();

        RefreshPowerMode();
        DrawStatic();
        _notify.Visible = true;
    }

    public AudioFrame LastFrame { get; private set; } = AudioFrame.Silent;

    public event EventHandler<bool>? WallpaperToggled;
    public event EventHandler? ClearDeskRequested;
    public event EventHandler? StageRequested;

    /// <summary>The stage as wallpaper (false) or as an ordinary window (true).</summary>
    public event EventHandler<string>? ModeRequested;
    public Func<string>? StageMode { get; set; }

    /// <summary>Stage mode state, for the tray menu's check mark.</summary>
    public Func<bool>? StageOn { get; set; }
    public event EventHandler? UpdateRequested;

    private string? _updateTag;

    /// <summary>Called from any thread when an update is found (or gone).</summary>
    public void SetUpdate(string? tag) => _updateTag = tag;

    private bool _deskCleared;

    public void SetDeskCleared(bool cleared) => _deskCleared = cleared;

    /// <summary>The user showed/hid the player.</summary>
    public event EventHandler<bool>? PlayerToggled;

    public event EventHandler? SettingsRequested;

    public void SetSuspended(bool suspended)
    {
        _suspended = suspended;
        UpdateTimer();
    }

    /// <summary>The palette changed: the mascot is drawn again in it.</summary>
    public void Redraw() { if (!_timer.Enabled) DrawStatic(); }

    public void RefreshPowerMode()
    {
        _optimized = PowerSaver.ShouldOptimize(_config.Current);
        _timer.Interval = 1000 / (_optimized ? FpsOptimized : FpsNormal);
        UpdateTimer();
    }

    private bool ShouldAnimate =>
        !_suspended && !_config.Current.GameMode && _config.Current.TrayAnimation && _media.State == PlayState.Playing;

    private void UpdateTimer()
    {
        if (ShouldAnimate)
        {
            if (!_timer.Enabled) _timer.Start();
        }
        else if (_timer.Enabled)
        {
            _timer.Stop();
            DrawStatic();
        }
    }

    private void Tick()
    {
        var frame = _audio.GetFrame();
        LastFrame = frame;
        _notify.Icon = _renderer.Render(_cover, frame.Pulse, frame.Level, playing: true);

        if (frame.IsIdle || !ShouldAnimate)
        {
            _timer.Stop();   // 0 FPS until audio resumes or playback state changes
            DrawStatic();
        }
    }

    private void DrawStatic() =>
        _notify.Icon = _renderer.Render(_cover, 0, 0, playing: _media.State == PlayState.Playing);

    private void OnMediaChanged()
    {
        var track = _media.Track;
        var key = track?.Key;
        if (key != _coverKey)
        {
            _coverKey = key;
            _cover?.Dispose();
            _cover = CoverArt.FromBytes(track?.CoverBytes);
        }
        UpdateText();
        UpdateTimer();
        if (!_timer.Enabled) DrawStatic();
    }

    private void UpdateText()
    {
        var t = _media.Track;
        string text = t is null
            ? $"Cueflow — {Loc.T("tray.nothingPlaying")}"
            : string.IsNullOrEmpty(t.Artist) ? t.Title : $"{t.Title} — {t.Artist}";
        // NotifyIcon tooltip is limited to 127 characters.
        _notify.Text = text.Length > 127 ? text[..126] + "…" : text;
    }

    private void BuildMenu()
    {
        _menu.Items.Clear();

        var t = _media.Track;
        var header = new ToolStripMenuItem(t is null ? Loc.T("tray.nothingPlaying") : $"{t.Title}{(string.IsNullOrEmpty(t.Artist) ? "" : " — " + t.Artist)}")
        {
            Enabled = false,
        };
        _menu.Items.Add(header);
        _menu.Items.Add(new ToolStripSeparator());

        _menu.Items.Add(Loc.T("tray.playPause"), null, (_, _) => _ = Safe(_media.PlayPauseAsync));
        _menu.Items.Add(Loc.T("tray.next"), null, (_, _) => _ = Safe(_media.NextAsync));
        _menu.Items.Add(Loc.T("tray.previous"), null, (_, _) => _ = Safe(_media.PreviousAsync));
        _menu.Items.Add(new ToolStripSeparator());

        // Source picker.
        var source = new ToolStripMenuItem(Loc.T("tray.source"));
        var auto = new ToolStripMenuItem(Loc.T("tray.source.auto")) { Checked = _media.PinnedSourceId is null };
        auto.Click += (_, _) => PinSource(null);
        source.DropDownItems.Add(auto);
        source.DropDownItems.Add(new ToolStripSeparator());
        if (_media.Sources.Count == 0)
            source.DropDownItems.Add(new ToolStripMenuItem(Loc.T("tray.source.none")) { Enabled = false });
        foreach (var s in _media.Sources)
        {
            string mark = s.State == PlayState.Playing ? " ▶" : "";
            var item = new ToolStripMenuItem(s.DisplayName + mark)
            {
                Checked = s.Id == _media.ActiveSourceId,
                ToolTipText = s.Id,
            };
            var id = s.Id;
            item.Click += (_, _) => PinSource(id);
            source.DropDownItems.Add(item);
        }
        _menu.Items.Add(source);
        _menu.Items.Add(new ToolStripSeparator());

        // Module toggles (modules ship in later stages; the switches already persist).
        _menu.Items.Add(Toggle("tray.wallpaper", () => _config.Current.WallpaperEnabled, v => WallpaperToggled?.Invoke(this, v), comingSoon: false));
        if (_updateTag is { } tag)
        {
            var upd = new ToolStripMenuItem(Loc.T("update.trayItem", tag)) { Font = new System.Drawing.Font(_menu.Font, System.Drawing.FontStyle.Bold) };
            upd.Click += (_, _) => UpdateRequested?.Invoke(this, EventArgs.Empty);
            _menu.Items.Add(upd);
        }
        bool stageOn = StageOn?.Invoke() == true;
        var mode = StageMode?.Invoke();
        foreach (var (id, key) in new[] { ("full", "stage.tray"), ("window", "stage.window") })
        {
            var item = new ToolStripMenuItem(Loc.T(key)) { Checked = stageOn && mode == id };
            item.Click += (_, _) => ModeRequested?.Invoke(this, id);
            _menu.Items.Add(item);
        }
        var mini = new ToolStripMenuItem(Loc.T("settings.mini")) { Checked = !stageOn && _config.Current.PlayerEnabled };
        mini.Click += (_, _) => PlayerToggled?.Invoke(this, stageOn || !_config.Current.PlayerEnabled);
        _menu.Items.Add(mini);
        var desk = new ToolStripMenuItem(Loc.T(_deskCleared ? "desk.restore" : "desk.clear")) { Checked = _deskCleared };
        desk.Click += (_, _) => ClearDeskRequested?.Invoke(this, EventArgs.Empty);
        _menu.Items.Add(desk);
        var opt = new ToolStripMenuItem(Loc.T("tray.optimized")) { Checked = _optimized, Enabled = false };
        _menu.Items.Add(opt);
        _menu.Items.Add(new ToolStripSeparator());

        var lang = new ToolStripMenuItem(Loc.T("tray.language"));
        foreach (var (code, name) in Loc.Available)
        {
            var item = new ToolStripMenuItem(name) { Checked = code == Loc.Language };
            item.Click += (_, _) =>
            {
                Loc.SetLanguage(code);
                _config.Current.Language = code;
                _config.Save();
            };
            lang.DropDownItems.Add(item);
        }
        _menu.Items.Add(lang);
        _menu.Items.Add(Loc.T("tray.settings"), null, (_, _) => SettingsRequested?.Invoke(this, EventArgs.Empty));
        _menu.Items.Add(Loc.T("tray.editConfig"), null, (_, _) => Open(ConfigStore.FilePath));
        _menu.Items.Add(Loc.T("tray.openLog"), null, (_, _) => Open(Log.FilePath));
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(Loc.T("tray.exit"), null, (_, _) => Application.Exit());
        TrayMenuStyle.Apply(_menu);
    }

    private ToolStripMenuItem Toggle(string key, Func<bool> get, Action<bool> set, bool comingSoon)
    {
        var item = new ToolStripMenuItem(comingSoon ? Loc.T("tray.comingSoon", Loc.T(key)) : Loc.T(key))
        {
            Checked = get(),
            CheckOnClick = true,
        };
        item.CheckedChanged += (_, _) =>
        {
            set(item.Checked);
            _config.Save();
        };
        return item;
    }

    private void PinSource(string? id)
    {
        _media.PinnedSourceId = id;
        _config.Current.PreferredSourceId = id;
        _config.Save();
    }

    private static void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Warn($"Could not open {path}: {ex.Message}"); }
    }

    private static async Task Safe(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex) { Log.Warn($"Media command failed: {ex.Message}"); }
    }

    private bool _disposed;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        _timer.Dispose();
        _notify.Visible = false;   // removes the icon immediately instead of leaving a ghost
        _notify.Dispose();
        _menu.Dispose();
        _renderer.Dispose();
        _cover?.Dispose();
    }
}
