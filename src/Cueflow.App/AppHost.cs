using System.Diagnostics;
using System.Globalization;
using System.Windows.Forms;
using Cueflow.Audio;
using Cueflow.Audio.Dsp;
using Cueflow.Browser;
using Cueflow.Desk;
using Cueflow.Core;
using Cueflow.Imaging;
using Cueflow.Lyrics;
using Cueflow.Integrations.Spotify;
using Cueflow.Media;
using Cueflow.Media.Catalog;
using Cueflow.Media.Local;
using Cueflow.Media.Queue;
using Cueflow.Player;
using Cueflow.Tray;
using Cueflow.Wallpaper;
using Microsoft.Win32;

namespace Cueflow;

/// <summary>Composition root: owns every module and the app lifetime (no main window).</summary>
internal sealed class AppHost : ApplicationContext
{
    private readonly ConfigStore _config = new();
    private readonly LoopbackAnalyzer _audio = new();
    private Island.IslandController? _island;
    private Together.TogetherController? _together;
    private readonly MediaHub _media;
    private readonly BridgeServer _bridge = new();
    private readonly SpotifyAuth _spotify;
    private readonly CatalogHub _catalogs;
    private readonly Queues _queues;
    private readonly AfterglowTray _tray;
    private readonly Playback _playback;
    private readonly MiniController _mini;
    private System.Windows.Window? _effectsWindow;
    private readonly AppDatabase _db = new();
    private readonly LyricsController _lyrics;
    private readonly WallpaperController _wallpaper;
    private readonly EffectsEngine _effects;
    private readonly DeskClearer _desk = new();
    private Stage.StageController? _stage;
    private readonly License.LicenseService _license;
    private readonly Update.Updater _updater;
    private SettingsWindow? _settings;
    private readonly Streaming.WebPlayerHost _webPlayers = new();
    private Streaming.AccountsWindow? _accounts;
    private string? _paletteKey;
    private EffectsSettings? _effectsSeen;

    private readonly System.Windows.Forms.Timer? _diagTimer;
    private readonly Stopwatch _diagClock = Stopwatch.StartNew();
    private StreamWriter? _diagOut;

    private readonly AppOptions _options;

    private RegisteredWaitHandle? _showWait;

    public AppHost(AppOptions options)
    {
        _options = options;
        _config.Load();
        _config.Watch();
        Loc.Initialize(_config.Current.Language);
        Themes.Set(_config.Current.Theme);
        _webPlayers.WarmUp();
        AppIcon.Apply(); // the windows and shortcuts in the palette's colours
        var c = _config.Current;

        // Module 7 critical rule: repair app volumes / routes a previous run could not restore, and guard this run.
        VolumeGuard.Initialize();
        _license = new License.LicenseService(_config);
        _updater = new Update.Updater(_config);
        _effects = new EffectsEngine(_config);
        _effectsSeen = c.Effects;

        // Audio analysis.
        _audio.PreferredDeviceId = c.OutputDeviceId;
        _audio.Sensitivity = c.BassSensitivity;
        _audio.Start();

        // Browser extension bridge: register the native messaging host (HKCU, every Chromium browser)
        // and listen for the relay that the browser starts.
        try { NativeHostRegistration.Ensure(c.ExtraExtensionIds); }
        catch (Exception ex) { Log.Warn($"Native messaging registration failed: {ex.Message}"); }
        _bridge.Start();
        _ = Task.Run(() => Log.Info("Music apps: " + string.Join(", ",
            Integrations.AppLauncher.All.Select(a => $"{a.Name}={Integrations.AppLauncher.Detect(a).Flavor}"))));

        // Media: local files, browser tabs and SMTC behind one hub.
        var library = new LocalLibrary();
        ImageCache.Library = library;
        var local = new LocalFileProvider(library)
        {
            StartAt15 = c.Player.StartAt15,
            Volume = c.Player.Volume,
            Effects = _effects,
        };
        var browser = new BrowserMediaProvider(_bridge);
        _webPlayers.Muted = Environment.GetEnvironmentVariable("CUEFLOW_MUTED") == "1"; // diagnostics
        var webPlayers = new Streaming.WebPlayerProvider(_webPlayers);
        _shaper = webPlayers.Shaper;
        _shaper.TakeEnergy = _audio.TakeEnergy;
        _media = new MediaHub(new SmtcMediaProvider(c.AutoPausePreviousSource), local, browser, webPlayers)
        {
            AutoPausePrevious = c.AutoPausePreviousSource,
        };
        ApplySound();
        _media.InitializeAsync().ContinueWith(
            t => Log.Error("SMTC init failed", t.Exception?.GetBaseException()),
            TaskContinuationOptions.OnlyOnFaulted);
        // Hosted official web players (music services signed in inside Cueflow): note who is signed in.
        _ = Task.Delay(1500).ContinueWith(_ => webPlayers.InitializeAsync(), TaskScheduler.FromCurrentSynchronizationContext());
        // Diagnostics: CUEFLOW_SEARCH_TEST="query[|source]" runs the all-services search, logs it, optionally plays the first hit of that source.
        if (Environment.GetEnvironmentVariable("CUEFLOW_SEARCH_TEST") is { Length: > 0 } searchTest)
            _ = Task.Delay(6000).ContinueWith(async _ =>
            {
                var parts = searchTest.Split('|');
                IReadOnlyList<SourcedTrack> found = Array.Empty<SourcedTrack>();
                await _catalogs!.Search.SearchAsync(parts[0], (list, _) => found = list);
                Log.Info($"Search test '{parts[0]}': {found.Count} results");
                foreach (var t in found.Take(12)) Log.Info($"  [{t.Source}] {t.Original.Artist} — {t.Original.Title}");
                if (parts.Length > 1 && found.FirstOrDefault(t => t.Source == parts[1]) is { } hit)
                {
                    await _queues!.Auto.ReplaceAndPlayAsync(new[] { hit }, 0);
                    await Task.Delay(3000);
                    Log.Info($"Search test play: {_media.State} '{_media.Track?.Title}' src={_media.ActiveSourceId}");
                }
            }, TaskScheduler.FromCurrentSynchronizationContext()).Unwrap();
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--accounts", StringComparison.OrdinalIgnoreCase)))
            _ = Task.Delay(500).ContinueWith(_ => ShowAccounts(), TaskScheduler.FromCurrentSynchronizationContext());
        _spotify = new SpotifyAuth(() => _config.Current.Spotify.ClientId);
        _catalogs = new CatalogHub(_media, new LocalCatalog(local, _config), new BrowserCatalog(browser), new SpotifyCatalog(_spotify));
        _queues = new Queues(_config, _media);
        _queues.Auto.FindMore = FindMoreAsync;
        _playback = new Playback(_config, _media, _queues, _webPlayers);
        // The services' "Liked" lists Cueflow has read: the heart is right even before a track's page tells.
        HashSet<string>? likedIndex = null;
        var likedIndexAt = DateTime.MinValue;
        _playback.InLikedLists = (title, artist) =>
        {
            if (likedIndex is null || DateTime.UtcNow - likedIndexAt > TimeSpan.FromMinutes(10))
            {
                likedIndexAt = DateTime.UtcNow;
                likedIndex = new HashSet<string>();
                foreach (var source in Streaming.WebLibrary.Sources)
                    foreach (var t in _catalogs.Library.CachedTracks(Streaming.WebLibrary.Liked(source)) ?? Array.Empty<SourcedTrack>())
                        likedIndex.Add(Playback.LikeKey(t.Original.Title, t.Original.Artist));
            }
            return likedIndex.Contains(Playback.LikeKey(title, artist));
        };
        var startupFolders = c.Player.LibraryPaths.ToList();

        // Lyrics and video wallpapers.
        var ui = TaskScheduler.FromCurrentSynchronizationContext();
        _lyrics = new LyricsController(_media, new LyricsService(_db)
        {
            // The services' pages can only be read on this thread.
            FromServices = (q, cancel) => Task.Factory.StartNew(() => LyricsFromServicesAsync(q), cancel, TaskCreationOptions.None, ui).Unwrap(),
            ReadPage = (url, script, cancel) => Task.Factory.StartNew(() => _webPlayers.ReadPageAsync(url, script, TimeSpan.FromSeconds(15)), cancel, TaskCreationOptions.None, ui).Unwrap(),
        });
        // Let the last song and the stage take priority over indexing the whole library.
        _ = Task.Delay(1200).ContinueWith(async _ =>
        {
            if (startupFolders.Count > 0 && !_config.ReadBlocked)
                try { await library.AddAsync(startupFolders); } catch (Exception ex) { Log.Warn($"Library: {ex.Message}"); }
        }, ui).Unwrap();
        _ = Task.Run(async () =>
        {
            await Task.Delay(4000);
            if (_config.Current.LyricsEnabled && !_config.Current.GameMode)
                Safe.Run("Lyrics index", _lyrics.Service.WarmIndex);
        });
        _wallpaper = new WallpaperController(_config, _media, _db);

        // Two modes: the mini player bar and the stage; one of them is on screen.
        _mini = new MiniController(_config, _media, _playback, _lyrics, _wallpaper);
        _mini.SettingsRequested += ShowSettings;
        _mini.AccountsRequested += ShowAccounts;
        _mini.ClearDeskRequested += () => _desk.Toggle();
        _mini.EffectsRequested += ShowEffects;
        _mini.HideRequested += () => SetMiniEnabled(false);
        // After the click is over: leaving closes the very window it came from.
        _mini.ExitRequested += () => _mini.Window.Dispatcher.BeginInvoke(ExitThread);
        _mini.SignInRequested += SignIn;
        _desk.Changed += (_, _) => _tray!.SetDeskCleared(_desk.Active);

        // Tray.
        _tray = new AfterglowTray(_config, _audio, _media);
        Themes.Changed += () => { _mini?.ThemeChanged(); _tray?.Redraw(); AppIcon.Apply(); };
        _tray.PlayerToggled += (_, on) => { _stage!.Set(false); SetMiniEnabled(on); };
        _tray.SettingsRequested += (_, _) => ShowSettings();
        _tray.WallpaperToggled += (_, on) => _wallpaper.Enabled = on;
        _tray.ClearDeskRequested += (_, _) => _desk.Toggle();

        // Stage: interactive wallpaper (music video or cover, carousel, queue, player).
        _stage = new Stage.StageController(_config, _media, _catalogs, _playback, _lyrics, _wallpaper, _webPlayers, _queues);
        // Closing the stage window quits Cueflow, like the mini player's X.
        _stage.ClosedByUser += () => _mini.Window.Dispatcher.BeginInvoke(ExitThread);
        _plays = new PlayLog(_media, _queues);
        _stage.Plays = _plays;
        _stage.Canvas = () => webPlayers.Canvas;
        _wordsTimer.Tick += (_, _) => _ = PrefetchWordsAsync();
        _wordsTimer.Start();
        _health.Tick += (_, _) => Safe.Run("Audio check", CheckSound);
        _health.Start();
        _hotkeys.Pressed += OnHotkey;
        _hotkeys.Apply(_config.Current.GlobalHotkeys, _config.Current.HotkeyMap);
        _lockScreen = new LockScreenPlayer(_media, _playback);
        _lockScreen.Enable(_config.Current.LockScreenPlayer);
        _ = LockScreenRestore.RunAsync(); // versions up to 0.6.4 put covers on the lock screen
        _stage.SignInRequested += SignIn;
        _stage.SettingsRequested += ShowSettings;
        _stage.AccountsRequested += ShowAccounts;
        webPlayers.Effects = _effects;
        _stage.UseEffects(_effects, webPlayers);
        _stage.UseAudio(_audio.GetFrame);
        _island = new Island.IslandController(_config, _media, _playback, _lyrics, _stage, _audio.GetFrame, _webPlayers.EnvironmentAsync);
        ShutdownGuard.Register("island", _island.Dispose);
        _together = new Together.TogetherController(_media, _playback, _queues, _catalogs);
        _stage.UseTogether(_together);
        ShutdownGuard.Register("together", _together.Dispose);
        _stage.Unavailable += () => System.Windows.MessageBox.Show(Loc.T("source.webUnavailable"), "Cueflow");
        _stage.Changed += () =>
        {
            if (!_stage.IsOn) _config.Current.PlayerEnabled = true; // leaving the stage leads to the mini player
            ShowMode();
        };
        _mini.StageRequested += source => { if (source is null) _stage.Set(true); else _stage.OpenLibrary(source); };
        _mini.WindowRequested += () => _stage.SetWindowed(true);
        _tray.StageRequested += (_, _) => _stage.Toggle();
        _tray.ModeRequested += (_, mode) => _stage.SetMode(mode);
        _tray.StageOn = () => _stage.IsOn;
        _tray.StageMode = () => _stage.Mode;
        _queues.Playing.RestoreCurrent();
        // Once Cueflow itself is up, the last track's page gets ready in the background.
        _ = Task.Delay(2500).ContinueWith(_ => Core.Safe.Run("Prepare last track", () => _queues.Playing.PrepareCurrent()), TaskScheduler.FromCurrentSynchronizationContext());
        // Cueflow always opens as a window: the whole screen is only ever chosen by hand, for this run.
        if (!c.Stage.Window) { c.Stage.Window = true; _config.Save(); }
        // Let the message loop open the stage as soon as the host has finished constructing.
        SynchronizationContext.Current!.Post(_ => Safe.Run("Open stage", () => _stage.Set(true)), null);
        // Launched again (the shortcut, the Start menu): the window comes back.
        if (Program.ShowSignal is { } signal)
        {
            var ctx = SynchronizationContext.Current!;
            _showWait = ThreadPool.RegisterWaitForSingleObject(signal,
                (_, _) => ctx.Post(_ => Core.Safe.Run("Show on launch", () => _stage.SetMode("window")), null), null, -1, executeOnlyOnce: false);
        }
        _tray.UpdateRequested += (_, _) => _ = InstallUpdateAsync();
        _updater.Changed += (_, _) => _tray.SetUpdate(_updater.Available?.Tag);
        _license.Start();
        _updater.Start();
        if (options.UpdateNow) _ = InstallUpdateAsync();   // support / tests: check and install right away

        _media.Changed += (_, _) => UpdatePalette();
        _config.Changed += (_, _) => ApplyConfig();

        // Pause all rendering while the screen is locked; follow power and display changes.
        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        ApplyPower();

        ShutdownGuard.Register("audio", _audio.Dispose);
        ShutdownGuard.Register("queues", _queues.Dispose);
        ShutdownGuard.Register("media", _media.Dispose);
        ShutdownGuard.Register("web players", _webPlayers.Dispose);
        ShutdownGuard.Register("bridge", _bridge.Dispose);
        ShutdownGuard.Register("wallpaper", _wallpaper.Dispose);
        ShutdownGuard.Register("tray", _tray.Dispose);
        ShutdownGuard.Register("clear desk", _desk.Restore);

        // First run: Cueflow.lnk on the desktop and in the Start menu (once; deleting them later is respected).
        if (options.DiagSeconds is null && !_config.ReadBlocked && !_config.Current.ShortcutCreated)
        {
            try
            {
                WindowsIntegration.CreateShortcuts();
                _config.Current.ShortcutCreated = true;
                _config.Save();
            }
            catch (Exception ex) { Log.Warn($"First-run shortcut: {ex.Message}"); }
        }
        if (options.DiagSeconds is null && !_config.ReadBlocked) WindowsIntegration.RepairShortcuts();
        WindowsIntegration.RefreshAutostart();

        // Diagnostics / scripting: play a file or folder straight away (not added to the saved library).
        if (options.PlayPath is { } playPath)
            _ = library.AddAsync(new[] { playPath }).ContinueWith(t =>
            {
                if (t.Result.Count > 0) local.PlayList(t.Result, 0);
            }, TaskScheduler.FromCurrentSynchronizationContext());

        if (options.DiagSeconds is int seconds)
        {
            var path = Path.Combine(Log.Directory, "diag.log");
            _diagOut = new StreamWriter(path, append: false) { AutoFlush = true };
            _diagOut.WriteLine($"# Cueflow diag {DateTime.Now:O}, {seconds}s");
            if (options.LyricsProbe is { } probe) _ = ProbeLyricsAsync(probe);
            _diagTimer = new System.Windows.Forms.Timer { Interval = 250 };
            _diagTimer.Tick += (_, _) => DiagTick(seconds);
            _diagTimer.Start();
        }
    }

    private void ShowMode()
    {
        if (!_stage!.IsOn && _config.Current.PlayerEnabled) _mini.Show();
        else _mini.Hide();
    }

    private void SetMiniEnabled(bool on)
    {
        _config.Current.PlayerEnabled = on;
        _config.Save();
        ShowMode();
    }

    /// <summary>What to play after the queue: the service's suggestions, or the owner's liked tracks in random order.</summary>
    private async Task<IReadOnlyList<SourcedTrack>> FindMoreAsync(SourcedTrack seed)
    {
        if (seed.Source == SourcedTrack.Local)
            return _catalogs.Local.AllTracks.Select(t => new SourcedTrack(SourcedTrack.Local, t)).OrderBy(_ => Random.Shared.Next()).Take(30).ToList();
        var found = await _catalogs.Library.RecommendAsync(seed);
        if (found.Count > 0) return found;
        var liked = Streaming.WebLibrary.Liked(seed.Source);
        var tracks = _catalogs.Library.CachedTracks(liked) ?? await _catalogs.Library.GetTracksAsync(liked);
        return tracks.OrderBy(_ => Random.Shared.Next()).Take(40).ToList();
    }

    /// <summary>Words from the page of the track itself, else from the same song on YouTube Music.</summary>
    private async Task<string?> LyricsFromServicesAsync(LyricsQuery q)
    {
        if (q.LocalPath is null)
        {
            var queue = _queues.Playing;
            var track = new[] { queue.Current, queue.Upcoming }.OfType<SourcedTrack>().FirstOrDefault(t => LyricsService.MakeKey(t.Original.Artist, t.Original.Title) == q.Key);
            if (track is not null && await _catalogs.Library.ReadLyricsAsync(track) is { } own) return own;
            if (track?.Source == SourcedTrack.YouTubeMusic) return null;
        }
        return await _catalogs.Library.FindOnYouTubeAsync(q.Artist, q.Title, q.Duration) is { } same ? await _catalogs.Library.ReadLyricsAsync(same) : null;
    }

    private void SignIn(string id)
    {
        if (Streaming.StreamingService.Find(id) is { } s) _ = Streaming.SignInWindow.OpenAsync(_webPlayers, s, null);
    }

    private void ShowEffects()
    {
        if (_effectsWindow is { IsLoaded: true }) { _effectsWindow.Activate(); return; }
        var panel = new EffectsPanel(_effects, _media) { Margin = new System.Windows.Thickness(14), Background = System.Windows.Media.Brushes.Transparent };
        panel.SetAccent(StageStyle.ResolveAccent());
        _effectsWindow = LyricsDialog.Host(Loc.T("fx.title"), panel, 420, 640);
        _effectsWindow.Closed += (_, _) => _effectsWindow = null;
        _effectsWindow.Show();
    }

    private readonly SynchronizationContext? _uiContext = SynchronizationContext.Current;
    private bool _sessionSuspended;
    private readonly System.Windows.Forms.Timer _health = new() { Interval = 2000 };
    private int _silentSamples;
    private string? _warnedTrack;
    private StatusWindow? _status;
    private void CheckSound()
    {
        if (_config.Current.GameMode && _status is null) { _silentSamples = 0; return; }
        bool playing = !_sessionSuspended && !_media.IsUpcomingActive && _media.State == PlayState.Playing &&
                       _config.Current.Player.Volume > 0 && _media.Position.TotalSeconds > 2 && _media.Track is not null;
        _silentSamples = playing && _audio.GetFrame().IsIdle ? _silentSamples + 1 : 0;
        if (_silentSamples < 6 || _media.Track?.Key == _warnedTrack) return;
        _warnedTrack = _media.Track?.Key;
        Log.Warn("Player active but no signal on the monitored audio output");
        _stage?.AudioWarning();
    }

    private void ShowDiagnostics()
    {
        if (_status is not null) { _status.Activate(); return; }
        _status = new StatusWindow(_webPlayers, () => (_stage?.DisplayFps, _audio.CurrentDeviceName, _silentSamples >= 6), _config)
        {
            Owner = _settings
        };
        _status.Closed += (_, _) => { _stage?.MeasureFrames(false); _status = null; };
        _status.Show();
        _stage?.MeasureFrames(true);
    }

    private void ShowSettings()
    {
        if (_settings is { IsLoaded: true })
        {
            _settings.Activate();
            return;
        }
        _settings = new SettingsWindow(_config, _spotify, _license, _updater, () => _ = InstallUpdateAsync(), _webPlayers);
        _settings.OpenDiagnostics = ShowDiagnostics;
        System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(_settings);
        _settings.Closed += (_, _) => _settings = null;
        _settings.Show();
        _settings.Activate();
    }

    /// <summary>Music accounts (hosted web players): sign in / out per service.</summary>
    public void ShowAccounts()
    {
        if (_accounts is { IsLoaded: true })
        {
            _accounts.Activate();
            return;
        }
        _accounts = new Streaming.AccountsWindow(_webPlayers);
        System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(_accounts);
        _accounts.Closed += (_, _) => _accounts = null;
        _accounts.Show();
        _accounts.Activate();
    }

    private async Task InstallUpdateAsync()
    {
        if (_updater.Available is null) await _updater.CheckAsync(manual: true);
        if (_updater.Available is null) return;
        if (await _updater.InstallAsync())
        {
            // The new exe waits for this process; leave through the normal path so every guard runs.
            ExitThread();
        }
    }

    /// <summary>New cover → new palette for the player glass and the tray ring (morphs over 1.5 s).</summary>
    private void UpdatePalette()
    {
        var t = _media.Track;
        var key = t is null ? null : $"{t.Key}|{t.CoverBytes?.Length}"; // the cover often comes after the title
        if (key == _paletteKey) return;
        _paletteKey = key;
        var bytes = t?.CoverBytes;
        Task.Run(() => PaletteExtractor.FromBytes(bytes)).ContinueWith(task =>
        {
            if (key != _paletteKey) return;
            Cueflow.Liquid.GlassSurface.SharedPalette = task.Result;
            _mini.SetPalette(task.Result);
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private Streaming.SoundShaper? _shaper;
    private readonly Hotkeys _hotkeys = new();
    private LockScreenPlayer? _lockScreen;
    private PlayLog? _plays;

    // ---------- words of the liked songs, fetched slowly so that the search by words knows them ----------

    private readonly System.Windows.Forms.Timer _wordsTimer = new() { Interval = 6000 };
    private List<SourcedTrack> _wordsTodo = new();
    private DateTime _wordsListed;
    private bool _wordsBusy;

    private async Task PrefetchWordsAsync()
    {
        if (_wordsBusy || !_config.Current.LyricsEnabled || _config.Current.GameMode) return;
        _wordsBusy = true;
        try
        {
            if (_wordsTodo.Count == 0 && DateTime.UtcNow - _wordsListed > TimeSpan.FromMinutes(30))
            {
                _wordsListed = DateTime.UtcNow;
                _wordsTodo = Streaming.WebLibrary.Sources
                    .SelectMany(s => _catalogs.Library.CachedTracks(Streaming.WebLibrary.Liked(s)) ?? Array.Empty<SourcedTrack>())
                    .ToList();
            }
            // Songs already known cost nothing: go on to the first one that needs asking.
            int budget = 64;
            while (_wordsTodo.Count > 0 && budget-- > 0)
            {
                var t = _wordsTodo[^1];
                _wordsTodo.RemoveAt(_wordsTodo.Count - 1);
                using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                if (await Task.Run(() => _lyrics.Service.PrefetchAsync(t.Original.Artist, t.Original.Title, t.Original.Duration, cancel.Token))) break;
            }
        }
        catch (Exception ex) { Log.Info($"Words prefetch: {ex.Message}"); }
        finally { _wordsBusy = false; }
    }

    private void OnHotkey(Hotkeys.Do what)
    {
        switch (what)
        {
            case Hotkeys.Do.Like: _playback.SetLiked(_playback.Liked != true); break;
            case Hotkeys.Do.Next: _playback.Next(); break;
            case Hotkeys.Do.Previous: _playback.Previous(); break;
            case Hotkeys.Do.PlayPause: _playback.PlayPause(); break;
            case Hotkeys.Do.Stage: _stage?.Toggle(); break;
            case Hotkeys.Do.Karaoke: _stage?.Karaoke(); break;
            case Hotkeys.Do.VolumeUp: _playback.SetVolume((_playback.Volume ?? 0.6) + 0.05); break;
            case Hotkeys.Do.VolumeDown: _playback.SetVolume((_playback.Volume ?? 0.6) - 0.05); break;
            case Hotkeys.Do.Lyrics:
                if (_stage?.IsOn == true) _stage.ToggleLyrics();
                else { _config.Current.LyricsEnabled = !_config.Current.LyricsEnabled; _config.Save(); _config.RaiseChanged(); }
                break;
        }
    }


    private void ApplySound()
    {
        if (_shaper is null) return;
        var s = _config.Current.Sound;
        _media.Local.DeviceId = s.DeviceId;
        _media.Web?.SetOutput(s.DeviceId is null ? null : s.DeviceName);
        _shaper.Level = s.Level;
        _shaper.FadeSeconds = s.Fade ? Math.Clamp(s.FadeSeconds, 1, 12) : 0;
        _shaper.Refresh();
    }

    private void ApplyConfig()
    {
        var c = _config.Current;
        ApplySound();
        _hotkeys.Apply(_config.Current.GlobalHotkeys, _config.Current.HotkeyMap);
        _lockScreen?.Enable(_config.Current.LockScreenPlayer);
        Themes.Set(c.Theme);
        Loc.SetLanguage(c.Language ?? Loc.Language);
        _audio.Sensitivity = c.BassSensitivity;
        if (_audio.PreferredDeviceId != c.OutputDeviceId)
        {
            _audio.PreferredDeviceId = c.OutputDeviceId;
            _audio.Start();
        }
        _media.AutoPausePrevious = c.AutoPausePreviousSource;
        _media.Smtc.AutoPausePrevious = c.AutoPausePreviousSource;
        _wallpaper.ApplyConfig();
        _mini.ApplyConfig();
        if (!ReferenceEquals(_effectsSeen, c.Effects)) { _effectsSeen = c.Effects; _effects.Reload(); }
        ApplyPower();
    }

    private void ApplyPower()
    {
        _tray.RefreshPowerMode();
        _webPlayers.GameMode = _config.Current.GameMode;
        _webPlayers.Sparing = () => PowerSaver.ShouldOptimize(_config.Current);
        _wallpaper.Suspended = _sessionSuspended || _config.Current.GameMode;
        _stage?.RefreshPower();
    }

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        bool? suspend = e.Reason switch
        {
            SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect => true,
            SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect => false,
            _ => null,
        };
        if (suspend is bool s)
        {
            _tray.SetSuspended(s);
            _sessionSuspended = s;
            _wallpaper.Suspended = s || _config.Current.GameMode;
        }
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e) => _uiContext?.Post(_ => ApplyPower(), null);

    private void OnDisplayChanged(object? sender, EventArgs e)
    {
        Log.Info("Display settings changed");
        _wallpaper.DisplaysChanged();
        _stage?.DisplaysChanged();
    }

    /// <summary>Diagnostics: "--lyrics-probe Artist|Title|seconds" lists every version the sources offer.</summary>
    private async Task ProbeLyricsAsync(string spec)
    {
        if (spec.StartsWith("html:"))
        {
            // Offline check of the Genius page parser on a saved page.
            var doc = Lrc.ParsePlain(GeniusHtml.ExtractLyrics(File.ReadAllText(spec[5..])), "Genius");
            _diagOut?.WriteLine($"# probe html lines={doc.Lines.Count} adlibs={doc.Lines.Sum(l => l.Adlibs.Count)}");
            foreach (var l in doc.Lines.Take(12)) _diagOut?.WriteLine($"#   {l.Text} {string.Join(" ", l.Adlibs.Select(x => "(" + x + ")"))}");
            return;
        }
        var parts = spec.Split('|');
        var q = new LyricsQuery(parts.ElementAtOrDefault(1) ?? "", parts[0], "",
            TimeSpan.FromSeconds(double.TryParse(parts.ElementAtOrDefault(2), out var sec) ? sec : 0));
        try
        {
            var cascade = await _lyrics.Service.GetAsync(q, CancellationToken.None);
            _diagOut?.WriteLine($"# probe cascade: {cascade.Source} lines={cascade.Lines.Count} synced={cascade.Synced} first='{cascade.Lines.FirstOrDefault(l => !l.IsEmpty)?.Text}'");
            foreach (var c in await _lyrics.Service.AlternativesAsync(q, null, CancellationToken.None))
            {
                var doc = await c.Load(CancellationToken.None);
                var adlibs = doc?.Lines.Sum(l => l.Adlibs.Count) ?? 0;
                _diagOut?.WriteLine($"# probe {c.Source} '{c.Label}' synced={c.Synced} lines={doc?.Lines.Count} adlibs={adlibs} first='{doc?.Lines.FirstOrDefault(l => !l.IsEmpty)?.Text}'");
            }
        }
        catch (Exception ex) { _diagOut?.WriteLine($"# probe failed: {ex}"); }
    }

    private bool _snapped;

    /// <summary>Diagnostics: renders the WPF windows to PNG (screen capture cannot see layered glass windows).</summary>
    public static void Snap(System.Windows.Window w, string dir, string name)
    {
        if (!w.IsVisible || w.Content is not System.Windows.FrameworkElement root || root.ActualWidth < 1) return;
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(root);
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(root.ActualWidth * dpi.DpiScaleX), (int)(root.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, System.Windows.Media.PixelFormats.Pbgra32);
        var dv = new System.Windows.Media.DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(40, 36, 52)), null, new System.Windows.Rect(0, 0, root.ActualWidth, root.ActualHeight));
            dc.DrawRectangle(new System.Windows.Media.VisualBrush(root), null, new System.Windows.Rect(0, 0, root.ActualWidth, root.ActualHeight));
        }
        bmp.Render(dv);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        using var f = File.Create(Path.Combine(dir, name + ".png"));
        enc.Save(f);
    }

    private async Task SnapMenus(string dir)
    {
        foreach (var (name, menu) in new[] { ("menu-main", _mini.MainMenu()) })
        {
            menu.StaysOpen = true;
            if (!_mini.Window.IsVisible)
            {
                // The mini player may be hidden: open the menu at a fixed screen point instead.
                menu.PlacementTarget = null;
                menu.Placement = System.Windows.Controls.Primitives.PlacementMode.AbsolutePoint;
                menu.HorizontalOffset = 200;
                menu.VerticalOffset = 200;
            }
            menu.IsOpen = true;
            await Task.Delay(600);
            if (menu.ActualWidth < 1) { _diagOut?.WriteLine($"# snap {name}: the menu did not open"); menu.IsOpen = false; continue; }
            var w = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(menu.ActualWidth * 2), (int)(menu.ActualHeight * 2), 192, 192, System.Windows.Media.PixelFormats.Pbgra32);
            w.Render(menu);
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(w));
            using (var f = File.Create(Path.Combine(dir, name + ".png"))) enc.Save(f);
            menu.IsOpen = false;
        }
        ShowEffects();
        await Task.Delay(800);
        if (_effectsWindow is not null) { Snap(_effectsWindow, dir, "effects"); _effectsWindow.Close(); }
    }

    private void DiagTick(int seconds)
    {
        if (_snapped && _settings is { IsLoaded: true } st && _options.SnapDir is { } sd && !File.Exists(Path.Combine(sd, "settings.png")))
            try { Snap(st, sd, "settings"); } catch (Exception ex) { _diagOut?.WriteLine($"# snap settings failed: {ex.Message}"); }
        if (!_snapped && _options.SnapDir is { } snapDir && _diagClock.Elapsed.TotalSeconds > Math.Min(6, seconds - 1))
        {
            _snapped = true;
            try
            {
                Snap(_mini.Window, snapDir, "mini");
                _ = SnapMenus(snapDir);
                ShowSettings();
                if (Environment.GetEnvironmentVariable("CUEFLOW_SNAP_TOP") == "1" && _settings is not null) _settings.Topmost = true;
                else if (_settings?.Content is System.Windows.Controls.ScrollViewer sv) sv.ScrollToEnd();
            }
            catch (Exception ex) { _diagOut?.WriteLine($"# snap failed: {ex}"); }
        }
        var f = _tray.LastFrame;
        var t = _media.Track;
        _diagOut?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{_diagClock.Elapsed.TotalSeconds,6:F2}s dev='{_audio.CurrentDeviceName}' " +
            $"bass={f.Bass:F2} pulse={f.Pulse:F2} idle={f.IsIdle} | " +
            $"{_media.State} src={_media.ActiveSourceId ?? "-"} local={_media.IsLocalActive} pos={_media.Position:mm\\:ss}/{_media.Duration:mm\\:ss} " +
            $"'{t?.Title}' by '{t?.Artist}' cover={(t?.CoverBytes?.Length ?? 0)}B lib={_media.Local.Library.Tracks.Count} " +
            $"lyrics={_lyrics.Doc.Source}/{_lyrics.Doc.Lines.Count}{(_lyrics.Doc.Synced ? "s" : "")} line={_lyrics.Doc.IndexAt(_lyrics.Now)} video={(_wallpaper.Active is { } va ? Path.GetFileName(va.Path) + ":" + _wallpaper.DebugState : "-")} browserTabs={_media.Browser.Tabs.Count()} catalog={_catalogs.Current.Id} fx={(_effects.Current.Enabled ? _effects.Current.Preset : "off")} desk={_desk.Active} ws={Environment.WorkingSet / 1024 / 1024}MB"));

        if (_diagClock.Elapsed.TotalSeconds >= seconds)
        {
            _diagTimer?.Stop();
            ExitThread();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            _showWait?.Unregister(null);
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            _diagTimer?.Dispose();
            _diagOut?.Dispose();
            _settings?.Close();
            _effectsWindow?.Close();
            _mini.Dispose();
            _wallpaper.Dispose();
            _updater.Dispose();
            _desk.Restore();
            _stage?.Dispose();
            _lyrics.Dispose();
            _tray.Dispose();
            _accounts?.Close();
            _queues.Dispose();
            _media.Dispose();
            _webPlayers.Dispose();
            _bridge.Dispose();
            _audio.Dispose();
            _hotkeys.Dispose();
            _plays?.Dispose();
            _lockScreen?.Dispose();
            _health.Dispose();
            _wordsTimer.Dispose();
            _config.Dispose();
            _db.Dispose();
        }
        base.Dispose(disposing);
    }
}
