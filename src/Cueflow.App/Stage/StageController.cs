using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Threading;
using Cueflow.Core;
using Cueflow.Lyrics;
using Cueflow.Media;
using Cueflow.Media.Catalog;
using Cueflow.Media.Queue;
using Cueflow.Streaming;
using Cueflow.Wallpaper;

namespace Cueflow.Stage;

/// <summary>
/// Stage mode: Cueflow becomes an interactive wallpaper. One page over the desktop shows the song's music video or
/// cover, a cover carousel, the queue and the player (see <see cref="StageWindow"/>); this class feeds it what
/// plays and carries out what is pressed. The mini player is the other mode; only one of the two is on screen.
/// </summary>
internal sealed partial class StageController : IDisposable
{
    /// <summary>One row of the queue / cover of the carousel and how to start it (null: only its name is known).</summary>
    private sealed record Item(string Key, string Title, string Artist, double Duration, string? Image, string? Art, Func<Task>? Play, bool Manual = false, bool Explicit = false);

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();

    private readonly ConfigStore _config;
    private readonly MediaHub _media;
    private readonly CatalogHub _catalogs;
    private readonly Queues _queues;
    private readonly Playback _playback;
    private readonly LyricsController _lyrics;
    private readonly WallpaperController _wallpaper;
    private readonly WebPlayerHost _web;
    private readonly ClipFinder _finder;
    private readonly StageArt _art = new();
    private readonly StageHistory _history = new();
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };

    private StageWindow? _window;
    private bool _pageReady, _covered, _statePending;

    private string? _trackKey;
    private List<Item> _items = new();
    private Action<int, int>? _move;
    private int _queueGen, _queueCountdown;

    private string? _sentQueue;
    private string? _openWith;

    private IReadOnlyList<SourcedTrack> _results = Array.Empty<SourcedTrack>();
    private int _resultsGen = -1;

    private readonly Dictionary<string, LibraryList> _lists = new();
    private readonly Dictionary<string, IReadOnlyList<SourcedTrack>> _listTracks = new();
    private readonly Dictionary<string, DateTime> _listsReadAt = new();
    private readonly HashSet<string> _readingLists = new();
    private CancellationTokenSource? _reading;
    private string? _shownLibrary, _openList;
    private (string Url, string Last)? _playingList;

    private int _clipRequest, _syncCountdown;
    private string? _clipId;
    private string? _localVideo;
    private List<ClipCandidate> _candidates = new();
    private (string Artist, string Title)? _clipSong;

    public StageController(ConfigStore config, MediaHub media, CatalogHub catalogs, Playback playback,
        LyricsController lyrics, WallpaperController wallpaper, WebPlayerHost web, Queues queues)
    {
        _config = config;
        _media = media;
        _catalogs = catalogs;
        _queues = queues;
        _playback = playback;
        _lyrics = lyrics;
        _wallpaper = wallpaper;
        _web = web;
        _finder = new ClipFinder(web);
        _queues.Changed += OnQueuesChanged;
        _queues.Notice += Notice;
        _playback.Failed += Notice;
        _web.Changed += OnSignInChanged;
        _media.Changed += OnMediaChanged;
        _lyrics.Changed += OnLyricsChanged;
        _tick.Tick += (_, _) => Core.Safe.Run("Stage tick", () => Tick());
        _config.Changed += OnConfigChanged;
    }

    private Audio.Dsp.EffectsEngine? _effects;
    private WebPlayerProvider? _players;

    /// <summary>The sound effects and the web players they act on.</summary>
    public void UseEffects(Audio.Dsp.EffectsEngine effects, WebPlayerProvider players)
    {
        _effects = effects;
        _players = players;
        effects.Changed += (_, _) => PushEffects();
    }

    private void PushEffects()
    {
        if (_effects?.Current is not { } e) return;
        _window?.Send(new JsonObject
        {
            ["type"] = "fx",
            ["on"] = e.Enabled,
            ["preset"] = e.Preset,
            ["eq"] = new JsonArray(e.Eq.Select(g => (JsonNode)g).ToArray()),
            ["reverb"] = e.Reverb,
            ["speed"] = e.Speed,
            ["echo"] = e.Echo,
            ["eightD"] = e.EightD,
            ["eightDRate"] = e.EightDRate,
            ["room"] = e.Room,
            ["echoMs"] = e.EchoMs,
            ["muffle"] = e.Muffle,
            ["thin"] = e.Thin,
            ["warmth"] = e.Warmth,
            ["width"] = e.Width,
            ["karaoke"] = e.Karaoke,
            ["keepPitch"] = e.KeepPitch,
            ["limited"] = _players?.FxLimited ?? false,
        });
    }

    /// <summary>The panel asks for the settings, picks a preset or moves one control.</summary>
    private void OnEffectsCommand(JsonObject m)
    {
        if (_effects is null) return;
        if (m["preset"] is JsonValue p && p.TryGetValue<string>(out var preset) && Audio.Dsp.EffectsEngine.Presets.Contains(preset))
            _effects.ApplyPreset(preset);
        else if (m["set"] is JsonObject set)
        {
            static float? F(JsonNode? n) => n is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d) ? (float)d : null;
            _effects.Update(s =>
            {
                // From "off" the controls start flat: what was left from before must not come back unasked.
                if (!s.Enabled) Audio.Dsp.EffectsEngine.Fill(s, "off");
                if (set["eq"] is JsonArray eq)
                    for (int i = 0; i < s.Eq.Length && i < eq.Count; i++) s.Eq[i] = F(eq[i]) ?? s.Eq[i];
                if (F(set["reverb"]) is { } reverb) s.Reverb = reverb;
                if (F(set["speed"]) is { } speed) s.Speed = speed;
                if (F(set["echo"]) is { } echo) s.Echo = echo;
                if (set["eightD"] is JsonValue on && on.TryGetValue<bool>(out var eight)) s.EightD = eight;
                if (F(set["eightDRate"]) is { } turn) s.EightDRate = turn;
                if (F(set["room"]) is { } room) s.Room = room;
                if (F(set["echoMs"]) is { } ms) s.EchoMs = ms;
                if (F(set["muffle"]) is { } muffle) s.Muffle = muffle;
                if (F(set["thin"]) is { } thin) s.Thin = thin;
                if (F(set["warmth"]) is { } warmth) s.Warmth = warmth;
                if (F(set["width"]) is { } width) s.Width = width;
                if (set["karaoke"] is JsonValue kv && kv.TryGetValue<bool>(out var karaoke)) s.Karaoke = karaoke;
                if (set["keepPitch"] is JsonValue pk && pk.TryGetValue<bool>(out var keep)) s.KeepPitch = keep;
                s.Enabled = true;
                s.Preset = "custom";
            });
        }
        else PushEffects();
    }

    public bool IsOn { get; private set; }

    /// <summary>On, but nobody sees it: minimized, or under a maximized window.</summary>
    public bool OutOfSight => IsOn && _window is not null && (_window.IsMinimized || _covered);

    /// <summary>Brings the stage back in front, as it was before it was minimized.</summary>
    public void Bring()
    {
        if (!IsOn) { Set(true); return; }
        if (_window is null) return;
        var h = new System.Windows.Interop.WindowInteropHelper(_window).Handle;
        if (_window.IsMinimized) ShowWindow(h, 9); // SW_RESTORE: back to full screen or to its window, whichever it was
        _window.Activate();
        SetForegroundWindow(h);
    }

    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);

    public event Action? Changed;

    /// <summary>The owner wants to sign in to this service.</summary>
    public event Action<string>? SignInRequested;
    public event Action? SettingsRequested, AccountsRequested;

    /// <summary>The page can't run here (no WebView2).</summary>
    public event Action? Unavailable;

    public void Toggle() => Set(!IsOn);

    private string? _act;

    /// <summary>Lyrics alone on the whole screen (turns the stage on if needed).</summary>
    public void Karaoke() => Act("karaoke");

    /// <summary>Show or hide the lyrics line.</summary>
    public void ToggleLyrics() => Act("lyrics");

    private void Act(string act)
    {
        if (_pageReady) { _window?.Send(new JsonObject { ["type"] = "act", ["act"] = act }); _window?.Activate(); return; }
        _act = act;
        Set(true);
    }

    private void SendPrefs()
    {
        var t = Themes.Brand;
        _window?.Send(new JsonObject
        {
            ["type"] = "prefs",
            ["lite"] = _config.Current.Stage.Lite,
            // The palette: the mascot's tones, the accent and the panels' tint; "cover" keeps the accent from the cover.
            ["theme"] = new JsonObject
            {
                ["m1"] = Theme.Hex(t.Main), ["m2"] = Theme.Hex(t.Mid), ["m3"] = Theme.Hex(t.Deep),
                ["accent"] = Theme.Hex(t.Accent), ["surface"] = Theme.Hex(t.Surface), ["cover"] = Themes.Active is null,
            },
            // The island at the top of the screen (shown while the stage is out of sight).
            ["island"] = new JsonObject { ["on"] = _config.Current.Island.On, ["place"] = _config.Current.Island.Place },
        });
    }

    private void OnIsland(JsonObject m)
    {
        var island = _config.Current.Island;
        if (m["on"] is JsonValue on && on.TryGetValue<bool>(out var b)) island.On = b;
        if (m["place"] is JsonValue p && p.TryGetValue<string>(out var place) && place is "left" or "center" or "right") island.Place = place;
        _config.Save();
        _config.RaiseChanged();
    }

    private void OnConfigChanged(object? sender, EventArgs e) => _ui.BeginInvoke(() => { if (_pageReady) SendPrefs(); });

    public void Set(bool on)
    {
        if (on == IsOn) return;
        IsOn = on;
        _config.Current.Stage.Enabled = on;
        _config.Save();
        if (on) Enter(); else Leave();
        Changed?.Invoke();
    }

    /// <summary>Turn the stage on with a service's library open.</summary>
    public void OpenLibrary(string source)
    {
        _openWith = source;
        if (_pageReady) SendOpenWith(); else Set(true);
    }

    /// <summary>The whole screen or an ordinary window; turns the stage on if it is off.</summary>
    public void SetWindowed(bool windowed) => SetMode(windowed ? "window" : "full");

    /// <summary>"window" or "full" (the whole screen, over the taskbar).</summary>
    public string Mode => _config.Current.Stage.Window ? "window" : "full";

    public void SetMode(string? mode)
    {
        mode = mode == "window" ? mode : "full";
        if (IsOn && mode == Mode) { _window?.Activate(); return; }
        _config.Current.Stage.Window = mode == "window";
        _config.Save();
        if (!IsOn) { Set(true); return; }
        Leave();
        Enter();
        Changed?.Invoke();
    }

    public bool IsWindowed => _config.Current.Stage.Window;

    private void SendOpenWith()
    {
        if (_openWith is null) return;
        _window?.Send(new JsonObject { ["type"] = "library", ["source"] = _openWith });
        _openWith = null;
    }

    public void DisplaysChanged() => _window?.Fit();

    private void Enter()
    {
        Log.Info("Stage: on");
        ReadBackdrop();
        var window = _window = new StageWindow(_web, _config.Current.Stage);
        window.Closed += (_, _) =>
        {
            if (!ReferenceEquals(_window, window)) return;
            _window = null;
            Set(false); // closed with its own X
        };
        _window.Ready += OnPageReady;
        _window.Command += OnCommand;
        _window.Failed += () => _ui.BeginInvoke(() => { Set(false); Unavailable?.Invoke(); });
        System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(_window);
        _window.Show();
        AudioTimer();
        _thumbs = new TaskbarButtons(_window, _playback, _media);
        _trackKey = null;
        _tick.Start();
    }

    private void Leave()
    {
        Log.Info("Stage: off");
        _tick.Stop();
        _reading?.Cancel();
        _clipRequest++;
        _queueGen++;
        _clipId = _localVideo = null;
        _pageReady = _covered = false;
        _site = null;
        _siteGen++;
        var window = _window;
        _window = null;
        _thumbs = null;
        _audioWanted.Clear();
        AudioTimer();
        window?.Close();
        _config.Save(); // the window's place
    }

    // ---------- to the page ----------

    private void OnPageReady()
    {
        _pageReady = true;
        _canvas = null; // a new page has none yet
        _trackKey = null;
        _clipId = _localVideo = null;
        _queueCountdown = 0;
        _sentQueue = _sentTab = null;
        Tick();
        PushLyrics();
        PushState(always: true);
        SendPlaylists();
        SendArtistMode();
        SendTogether();
        SendOpenWith();
        SendPrefs();
        SendStickers();
        if (_act is { } act) { _act = null; _window?.Send(new JsonObject { ["type"] = "act", ["act"] = act }); }
        _ = ReadLikedAsync();
        if (Environment.GetEnvironmentVariable("CUEFLOW_STAGE_SCRIPT") is { Length: > 0 } script) _ = RunScript(script);
        if (Environment.GetEnvironmentVariable("CUEFLOW_CLIP_SNAP") is { Length: > 0 } snap) _ = SnapLater(snap);
    }

    private static bool _scriptRan;

    /// <summary>Diagnostics: CUEFLOW_STAGE_SCRIPT=file with lines "wait 5", "snap out.png", "eval js" (the stage), "web js" (the playing service).</summary>
    private async Task RunScript(string file)
    {
        if (_scriptRan) return;
        _scriptRan = true;
        foreach (var line in await File.ReadAllLinesAsync(file))
        {
            var (verb, rest) = line.IndexOf(' ') is > 0 and var i ? (line[..i], line[(i + 1)..].Trim()) : (line, "");
            if (verb == "wait") await Task.Delay(TimeSpan.FromSeconds(double.Parse(rest, System.Globalization.CultureInfo.InvariantCulture)));
            else if (_window is null) continue;
            else if (verb == "eval") Log.Info("Stage eval: " + await _window.EvalAsync(rest));
            else if (verb == "web" && _media.Web?.ActiveSession is { } player) Log.Info("Player eval: " + await player.Web.ExecuteScriptAsync(rest));
            else if (verb == "snap") await _window.SnapAsync(rest);
            else if (verb == "mem" && _media.Web is { } web) Log.Info("Memory: " + await web.Host.DescribeProcessesAsync());
        }
    }

    private async Task SnapLater(string path)
    {
        await Task.Delay(14000);
        if (_window is null) return;
        if (Environment.GetEnvironmentVariable("CUEFLOW_STAGE_EVAL") is { Length: > 0 } js)
        {
            Log.Info("Stage eval: " + await _window.EvalAsync(js));
            await Task.Delay(1500);
        }
        if (_window is not null) await _window.SnapAsync(path);
    }

    /// <summary>Spotify's Canvas for the playing track (set by the app): shown behind the stage when there is no clip.</summary>
    public Func<string?>? Canvas { get; set; }
    private string? _canvas;

    private void OnMediaChanged(object? sender, EventArgs e)
    {
        if (!_pageReady || _statePending) return;
        _statePending = true; // several changes in a row make one message
        _ui.BeginInvoke(DispatcherPriority.Background, () => { _statePending = false; if (_pageReady) Update(); });
    }

    private TaskbarButtons? _thumbs;

    private void Tick()
    {
        _thumbs?.Update();
        if (!_pageReady) return;
        CheckCovered();
        ClipsWhenSeen();
        Update();
        if (--_queueCountdown <= 0)
        {
            _queueCountdown = 10;
            if (!QueueDrives) _ = RefreshQueueAsync(); // a service's own queue can change unseen; ours tells
        }
        LookAhead();
        if (--_syncCountdown <= 0 && _clipId is not null)
        {
            _syncCountdown = 3;
            SendClip("sync");
        }
        var video = _wallpaper.Active?.Path;
        if (video != _localVideo) ShowLocalVideo(video);
        var canvas = _config.Current.Stage.MusicVideo ? Canvas?.Invoke() : null;
        if (canvas != _canvas)
        {
            _canvas = canvas;
            _window?.Send(new JsonObject { ["type"] = "canvas", ["url"] = canvas });
        }
    }

    private void Update()
    {
        var track = _media.Track;
        // By name: the same song keeps its clip when the queue hands over to the service's player.
        // The services join several artists differently, so only the first one counts.
        var song = track is null ? "" : (System.Text.RegularExpressions.Regex.Split(track.Artist, @",|&| і | и | and ")[0].Trim() + "\n" + track.Title).ToLowerInvariant();
        bool changed = song != _trackKey;
        _trackKey = song;
        PushState();
        if (!changed) return;
        _queueCountdown = 10;
        _ = RefreshQueueAsync();
        OnTrackChanged(track);
    }

    private void PushState(bool always = false)
    {
        var t = _media.Track;
        if (t is null && _items.Count == 0)
        {
            // The demo stays until there is something real; the platforms in it are real from the start.
            if (always) _window?.Send(new JsonObject { ["type"] = "demo", ["platforms"] = Platforms() });
            return;
        }
        var art = _art.FromBytes(t?.CoverBytes);
        if (t is not null && _media.State == PlayState.Playing && _media.Position.TotalSeconds > 5)
            _history.Add(new PlayedTrack(t.Title, t.Artist, art, Math.Round(_media.Duration.TotalSeconds)));
        var track = t is null ? null : new JsonObject { ["key"] = t.Key, ["title"] = t.Title, ["artist"] = t.Artist, ["art"] = art ?? Web(QueueDrives ? _queues.Playing.Current?.Original.Image : null) };
        if (track is not null && (t!.Explicit || (QueueDrives && _queues.Playing.Current?.Original.Explicit == true))) track["explicit"] = true;
        _window?.Send(new JsonObject
        {
            ["type"] = "state",
            ["track"] = track,
            ["playing"] = _media.State == PlayState.Playing,
            ["pos"] = _media.Position.TotalSeconds,
            ["dur"] = _media.Duration.TotalSeconds,
            ["volume"] = _playback.Volume,
            ["rate"] = _players?.Rate ?? 1,
            ["fx"] = _effects?.Current.Enabled ?? false,
            ["fxLimited"] = _players?.FxLimited ?? false,
            ["sleep"] = _sleep?.Left(DateTime.UtcNow),
            ["sleepChoice"] = _sleep?.Choice ?? 0,
            ["liked"] = _playback.Liked,
            ["service"] = Service(),
            ["platforms"] = Platforms(),
            ["repeat"] = _queues.Repeat.ToString().ToLowerInvariant(),
            ["shuffle"] = _queues.Shuffle,
        });
    }

    private string? Service() => _playback.Current is not { } id ? null : id.StartsWith("other:", StringComparison.Ordinal) ? "other" : id;

    private JsonArray Platforms() => new(_playback.Platforms()
        .Select(p => (JsonNode)new JsonObject { ["id"] = p.Id, ["name"] = p.Name, ["on"] = p.SignedIn, ["lib"] = p.HasLibrary }).ToArray());

    private void PushLyrics()
    {
        var doc = _lyrics.Doc;
        bool guessed = false;
        if (!doc.Synced && doc.Lines.Count > 0 && _media.Duration > TimeSpan.Zero)
        {
            doc = AutoSync.Estimate(doc, _media.Duration, null); // plain words: spread over the song
            guessed = true;
        }
        var lines = new JsonArray();
        if (doc.Synced)
            foreach (var l in doc.Lines)
                lines.Add(new JsonArray { l.Time.TotalMilliseconds, l.Text.Length > 0 ? l.Text : string.Join(" ", l.Adlibs) });
        _window?.Send(new JsonObject
        {
            ["type"] = "lyrics",
            ["lines"] = lines,
            ["guessed"] = guessed,
            ["text"] = _lyrics.Doc.Lines.Count == 0 ? "" : string.Join("\n", _lyrics.Doc.ToText().Split('\n').Select(l => l.TrimEnd())),
            ["shift"] = (_lyrics.SongOffset + _lyrics.GlobalOffset) / 1000.0,
        });
    }

    private void OnLyricsChanged(object? sender, EventArgs e) { if (_pageReady) PushLyrics(); }

    private void Notice(string text) => Notice(text, null);

    private void Notice(string text, string? undo) => _ui.BeginInvoke(() => _window?.Send(new JsonObject { ["type"] = "notice", ["text"] = text, ["undo"] = undo }));

    // ---------- queue ----------

    private void OnQueuesChanged() => _ui.BeginInvoke(() => { if (_pageReady) _ = RefreshQueueAsync(); });

    /// <summary>What is on screen comes from Cueflow's own queue (playing, opening or waiting after a restart).</summary>
    private bool QueueDrives => _queues.Playing.IsActive || _media.IsUpcomingActive;

    private async Task RefreshQueueAsync()
    {
        int gen = ++_queueGen;
        var items = new List<Item>();
        int current = -1;
        Action<int, int>? move = null;
        bool onlyHistory = false;
        var t = _media.Track;

        if (QueueDrives)
        {
            AddMixed(items, _queues.Playing);
            current = _queues.Playing.CurrentIndex;
            move = _queues.Playing.Move;
        }
        else if (_media.IsLocalActive && _media.Local.Queue.Count > 0)
        {
            var q = await _catalogs.Local.GetQueueAsync();
            for (int i = 0; i < q.Tracks.Count; i++)
            {
                int at = i;
                items.Add(From(q.Tracks[i], () => { _media.Local.PlayQueueIndex(at); return Task.CompletedTask; }));
            }
            current = q.CurrentIndex;
            move = _media.Local.MoveInQueue;
        }
        else if (t is not null)
        {
            // The service's own queue when it tells one; before it, what played earlier.
            CatalogQueue? q = null;
            var catalog = _catalogs.Current;
            if (catalog is not LocalCatalog)
            {
                try { q = await catalog.GetQueueAsync(); }
                catch (Exception ex) { Log.Warn($"Stage queue: {ex.Message}"); }
                if (gen != _queueGen) return;
            }
            items.AddRange(_history.Except(t.Artist, t.Title).TakeLast(4).Select(FromHistory));
            current = items.Count;
            if (q is { Tracks.Count: > 0, CurrentIndex: >= 0 })
            {
                var tracks = q.Tracks;
                current += q.CurrentIndex;
                for (int i = 0; i < tracks.Count; i++)
                {
                    int at = i;
                    items.Add(From(tracks[i], () => catalog.PlayAsync(tracks, at)));
                }
            }
            else
            {
                items.Add(new Item("now|" + t.Key, t.Title, t.Artist, _media.Duration.TotalSeconds, null, _art.FromBytes(t.CoverBytes), _media.PlayPauseAsync, Explicit: t.Explicit));
                AddMixed(items, _queues.Auto); // prepared in Cueflow, starts when one of them is pressed
                onlyHistory = _queues.Auto.Count == 0;
            }
        }
        else if (_queues.Auto.Count > 0) AddMixed(items, _queues.Auto);
        else
        {
            items.AddRange(_history.Except(null, null).Select(FromHistory));
            onlyHistory = true;
        }

        MakeUnique(items);
        if (gen != _queueGen || _window is null) return;
        _items = items;
        _move = move;
        _shownId = QueueDrives ? _queues.IdOf(_queues.Playing) : "auto";
        SendOtherTab();
        if (items.Count == 0)
        {
            _window.Send(new JsonObject { ["type"] = "demo", ["platforms"] = Platforms() });
            return;
        }
        SendQueue(items, current, move is not null, onlyHistory);
        if (t is null) PushState();
        if (await _art.LoadAsync(items.Select(i => i.Image).Where(i => Web(i) is null)) && gen == _queueGen)
            SendQueue(items, current, move is not null, onlyHistory);
    }

    private void SendQueue(List<Item> items, int current, bool editable, bool onlyHistory)
    {
        var list = new JsonArray();
        for (int i = 0; i < items.Count; i++)
        {
            var x = items[i];
            var art = x.Art ?? Art(x.Image) ?? (i == current ? _art.FromBytes(_media.Track?.CoverBytes) : null);
            list.Add(Card(x, art));
        }
        var message = new JsonObject
        {
            ["type"] = "queue", ["id"] = _shownId, ["items"] = list, ["current"] = current, ["editable"] = editable, ["kind"] = onlyHistory ? "history" : "queue",
        };
        var text = message.ToJsonString();
        if (text == _sentQueue) return;
        _sentQueue = text;
        _window?.Send(message);
    }

    /// <summary>Covers on the web are loaded by the page itself.</summary>
    private static string? Web(string? image) => image?.StartsWith("https://", StringComparison.OrdinalIgnoreCase) == true ? image : null;

    private string? Art(string? image) => Web(image) ?? _art.Known(image);

    private static JsonObject Card(Item x, string? art)
    {
        var o = new JsonObject
        {
            ["key"] = x.Key, ["title"] = x.Title, ["artist"] = x.Artist, ["art"] = art, ["dur"] = x.Duration, ["find"] = x.Play is null,
            ["manual"] = x.Manual ? true : null,
        };
        if (x.Explicit) o["explicit"] = true;
        return o;
    }

    /// <summary>The same song twice in a list still needs two different cards.</summary>
    private static void MakeUnique(List<Item> items)
    {
        var seen = new Dictionary<string, int>();
        for (int i = 0; i < items.Count; i++)
        {
            int n = seen[items[i].Key] = seen.GetValueOrDefault(items[i].Key) + 1;
            if (n > 1) items[i] = items[i] with { Key = $"{items[i].Key}#{n}" };
        }
    }

    private string _shownId = "auto";
    private string? _sentTab;

    /// <summary>The queue that isn't playing, for its tab.</summary>
    private void SendOtherTab()
    {
        var id = _shownId == "mine" ? "auto" : "mine";
        var queue = _queues.Get(id);
        var items = new List<Item>();
        AddMixed(items, queue);
        MakeUnique(items);
        var message = new JsonObject
        {
            ["type"] = "tab", ["id"] = id, ["current"] = queue.CurrentIndex, ["editable"] = true, ["kind"] = "queue",
            ["items"] = new JsonArray(items.Select(x => (JsonNode)Card(x, Art(x.Image))).ToArray()),
        };
        var text = message.ToJsonString();
        if (text == _sentTab) return;
        _sentTab = text;
        _window?.Send(message);
    }

    private static void AddMixed(List<Item> items, MixedQueue queue)
    {
        var tracks = queue.ToCatalogTracks();
        for (int i = 0; i < tracks.Count; i++)
        {
            int at = i;
            items.Add(From(tracks[i], () => queue.PlayAsync(at)) with { Manual = queue.IsManualAt(i) });
        }
    }

    private static Item From(CatalogTrack t, Func<Task> play) => new(t.Id, t.Title, t.Artist, t.Duration.TotalSeconds, t.Image, null, play, Explicit: t.Explicit);

    private static Item FromHistory(PlayedTrack t) => new($"old|{t.Artist}|{t.Title}", t.Title, t.Artist, t.Duration, null, t.Art, null);

    // ---------- from the page ----------

    private void OnCommand(JsonObject m)
    {
        int Int(string name) => m[name] is JsonValue v && v.TryGetValue<double>(out var d) ? (int)d : -1;
        double Num(string name) => m[name] is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d) ? d : 0;
        string? Text(string name) => m[name] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        _addWhere = Text("where"); // for the add commands below

        switch (Text("cmd"))
        {
            case "playpause":
                if (_media.Track is null && _queues.Playing.Count == 0 && _items.FirstOrDefault(i => i.Play is not null) is { } first) _playback.Run(first.Play!);
                else _playback.PlayPause();
                break;
            case "next": _playback.Next(); break;
            case "prev": _playback.Previous(); break;
            case "seek": _playback.Seek(TimeSpan.FromSeconds(Num("t"))); _syncCountdown = 1; break;
            case "island": OnIsland(m); break;
            case "together": OnTogether(m); break;
            case "volume": _playback.SetVolume(Num("v")); break;
            case "like": _playback.SetLiked(m["on"] is JsonValue on && on.TryGetValue<bool>(out var liked) && liked); break;
            case "signin": if (Text("id") is { } service) SignInRequested?.Invoke(service); break;
            case "settings": SettingsRequested?.Invoke(); break;
            case "accounts": AccountsRequested?.Invoke(); break;
            case "fx": OnEffectsCommand(m); break;
            case "sleep": OnSleepCommand(m); break;
            case "lib": _ = ShowLibraryAsync(Text("source") ?? ""); break;
            case "libOpen": _sentList = null; _ = OpenListAsync(Text("url") ?? ""); break;
            case "libClose": _openList = null; break;
            case "libPlay": _playback.Run(() => PlayFromList(Text("url") ?? "", Text("key") ?? "")); break;
            case "libAdd":
                if (_listTracks.GetValueOrDefault(Text("url") ?? "")?.FirstOrDefault(t => Key(t) == Text("key")) is { } wanted) AddToQueue(wanted, Text("q"));
                break;
            case "play":
            {
                int i = Int("index");
                if (Text("q") is { } tab && tab != _shownId)
                {
                    var queue = _queues.Get(tab);
                    if (i >= 0 && i < queue.Count) _playback.Run(() => queue.PlayAsync(i));
                    break;
                }
                var item = i >= 0 && i < _items.Count && _items[i].Key == Text("key") ? _items[i] : _items.FirstOrDefault(x => x.Key == Text("key"));
                if (item?.Play is { } play) _playback.Run(play);
                else Log.Info($"Stage: track {i} to play is not in the list ({(item is null ? "no such row" : "no way to play it")})");
                break;
            }
            case "move":
                _sentQueue = _sentTab = null; // the page has already moved the row: answer even if nothing changed here
                if (Text("q") is { } other && other != _shownId) _queues.Get(other).Move(Int("from"), Int("to"));
                else if (_move is { } move) move(Int("from"), Int("to"));
                else _ = RefreshQueueAsync();
                break;
            case "search": _ = SearchAsync(Text("q") ?? "", Int("gen")); break;
            case "playResult":
                if (_results.Concat(_wordHits.Select(w => w.Track)).FirstOrDefault(r => Key(r) == Text("key")) is { } hit) _playback.Run(() => PlayResult(hit));
                break;
            case "addResult":
                if (_results.Concat(_wordHits.Select(w => w.Track)).FirstOrDefault(r => Key(r) == Text("key")) is { } extra) AddToQueue(extra, Text("q"));
                break;
            case "clip": OnClipState(Text("state") ?? "", Text("id")); break;
            case "clipPick": OnClipPick(Text("id")); break;
            case "stickerAdd": _ = AddStickerAsync(m["cut"] is JsonValue sc && sc.TryGetValue<bool>(out var cut) && cut); break;
            case "stickerMove": OnStickerChange(m, remove: false); break;
            case "stickerRemove": OnStickerChange(m, remove: true); break;
            case "audio": OnAudioWanted(Text("who"), m["on"] is JsonValue aw && aw.TryGetValue<bool>(out var wants) && wants); break;
            case "backdrop": OnBackdrop(Text("mode")); break;
            case "exit": Set(false); break;
            case "minimize": _window?.Minimize(); break;
            case "undoAdd": UndoAdd(); break;
            default: OnListCommand(Text("cmd") ?? "", m, Text, Int); break;
        }
    }

    private static string Key(SourcedTrack t) => t.Source + "|" + t.Original.Id;

    private JsonObject Row(SourcedTrack t)
    {
        var o = new JsonObject
        {
            ["key"] = Key(t), ["title"] = t.Original.Title, ["artist"] = t.Original.Artist, ["art"] = Art(t.Original.Image),
            ["dur"] = t.Original.Duration.TotalSeconds, ["service"] = t.Source,
        };
        if (t.Original.Explicit) o["explicit"] = true;
        return o;
    }

    private JsonArray Rows(IEnumerable<SourcedTrack> tracks) => new(tracks.Select(t => (JsonNode)Row(t)).ToArray());

    private async Task SearchAsync(string query, int gen)
    {
        _resultsGen = gen;
        if (await LinkTrackAsync(query) is { } linked)
        {
            if (gen != _resultsGen) return;
            _wordHits = new();
            _results = new[] { linked };
            await SendResultsAsync(gen, done: true);
            return;
        }
        if (gen != _resultsGen) return;
        _wordHits = await Task.Run(() => FindByWords(query)); // reads every cached text: not on the window's thread
        if (gen != _resultsGen) return;
        await _catalogs.Search.SearchAsync(query, (found, done) =>
        {
            if (gen != _resultsGen || _window is null) return;
            _results = found.Take(45).ToList();
            _ = SendResultsAsync(gen, done);
        });
    }

    private async Task SendResultsAsync(int gen, bool done)
    {
        var results = _results;
        var words = _wordHits;
        void Send() => _window?.Send(new JsonObject
        {
            ["type"] = "results", ["gen"] = gen, ["done"] = done, ["items"] = Rows(results),
            ["words"] = new JsonArray(words.Select((w, i) => { var row = Row(w.Track); row["line"] = w.Line; return (JsonNode)row; }).ToArray()),
        });
        Send();
        if (await _art.LoadAsync(results.Select(r => r.Original.Image).Where(i => Web(i) is null)) && ReferenceEquals(results, _results)) Send();
    }

    private List<(SourcedTrack Track, string Line)> _wordHits = new();

    /// <summary>The owner's liked tracks whose words (as far as they are known) hold the query.</summary>
    private List<(SourcedTrack Track, string Line)> FindByWords(string query)
    {
        var hits = new List<(SourcedTrack, string)>();
        if (query.Trim().Length < 6) return hits;
        var byKey = new Dictionary<string, SourcedTrack>();
        foreach (var source in Streaming.WebLibrary.Sources)
            foreach (var t in _catalogs.Library.CachedTracks(Streaming.WebLibrary.Liked(source)) ?? Array.Empty<SourcedTrack>())
                byKey.TryAdd(Lyrics.LyricsService.MakeKey(t.Original.Artist, t.Original.Title), t);
        foreach (var (key, line) in _lyrics.Service.FindByWords(query, 200))
            if (byKey.TryGetValue(key, out var t)) { hits.Add((t, line)); if (hits.Count >= 12) break; }
        return hits;
    }

    /// <summary>Plays a found track without losing the queue: it goes right after the current one.</summary>
    private Task PlayResult(SourcedTrack track)
    {
        var queue = _queues.Auto;
        int at = queue.Count == 0 ? 0 : queue.CurrentIndex + 1;
        queue.PlayNext(track);
        return queue.PlayAsync(at);
    }

    /// <summary>How the page asked to add ("next": play next; otherwise behind what was added before).</summary>
    private string? _addWhere;
    private (MixedQueue Queue, SourcedTrack Track)? _lastAdded;

    private void AddToQueue(SourcedTrack track, string? id)
    {
        var queue = id == "mine" ? _queues.Mine : _queues.Playing;
        bool next = _addWhere == "next";
        if (id == "mine" && !ReferenceEquals(queue, _queues.Playing)) queue.Add(track);
        else if (next) queue.PlayNext(track);
        else queue.AddNext(track);
        _lastAdded = (queue, track);
        var text = Loc.T(next ? "queue.addedNext" : id == "mine" ? "queue.addedMine" : "queue.added", track.Original.Title);
        _ui.BeginInvoke(() => _window?.Send(new JsonObject { ["type"] = "notice", ["text"] = text, ["undo"] = true }));
    }

    /// <summary>The "Undo" of the last notice.</summary>
    private void UndoAdd()
    {
        if (_lastAdded is not { } last) return;
        _lastAdded = null;
        if (last.Queue.Withdraw(last.Track)) Notice(Loc.T("queue.undone", last.Track.Original.Title));
    }

    // ---------- library ----------

    private void OnSignInChanged() => _ui.BeginInvoke(() =>
    {
        if (!_pageReady) return;
        PushState(always: true);
        // Signed in or out while its library is on screen.
        if (_shownLibrary is { } s && _openList is null && SourcedTrack.ServiceOf(s) is { } service && _web.IsConnected(service) != _shownSignedIn) _ = ShowLibraryAsync(s);
    });

    private bool _shownSignedIn;

    /// <summary>Last known lists at once, then the fresh ones (read again only after a few minutes).</summary>
    private async Task ShowLibraryAsync(string source)
    {
        _shownLibrary = source;
        _openList = null;
        if (source == SourcedTrack.Local) { SendLists(source, true, false, LocalLists()); return; }
        if (!WebLibrary.Sources.Contains(source)) return;
        var cached = _catalogs.Library.CachedLists(source);
        bool signedIn = _shownSignedIn = SourcedTrack.ServiceOf(source) is { } s && _web.IsConnected(s);
        bool fresh = cached is not null && DateTime.UtcNow - _listsReadAt.GetValueOrDefault(source) < TimeSpan.FromMinutes(10);
        SendLists(source, signedIn, signedIn && !fresh, cached);
        if (!signedIn || fresh || !_readingLists.Add(source)) return;
        IReadOnlyList<LibraryList>? lists = null;
        try
        {
            signedIn = await _catalogs.Library.IsSignedInAsync(source) != false;
            if (signedIn) lists = await _catalogs.Library.GetListsAsync(source);
        }
        catch (Exception ex) { Log.Warn($"Library of {source}: {ex.Message}"); }
        finally { _readingLists.Remove(source); }
        if (lists is { Count: > 0 }) _listsReadAt[source] = DateTime.UtcNow;
        SendLists(source, signedIn, false, lists is { Count: > 0 } ? lists : cached);
    }

    private void SendLists(string source, bool signedIn, bool loading, IReadOnlyList<LibraryList>? lists)
    {
        var all = new List<LibraryList>();
        if (signedIn)
        {
            if (source != SourcedTrack.Local) all.Add(WebLibrary.Liked(source));
            all.AddRange(lists ?? Array.Empty<LibraryList>());
        }
        foreach (var l in all) _lists[l.Url] = l;
        _window?.Send(new JsonObject
        {
            ["type"] = "lib", ["source"] = source, ["signedIn"] = signedIn, ["loading"] = loading,
            ["lists"] = new JsonArray(all.Select(l => (JsonNode)new JsonObject { ["kind"] = l.Kind, ["url"] = l.Url, ["title"] = l.Title, ["art"] = Web(l.Image) }).ToArray()),
        });
    }

    private List<LibraryList> LocalLists()
    {
        const string source = SourcedTrack.Local;
        var lists = new List<LibraryList>
        {
            new(source, "liked", "local:liked", Loc.T("library.liked"), null),
            new(source, "playlist", "local:all", Loc.T("library.allFiles"), null),
        };
        lists.AddRange(_catalogs.Local.AllTracks.Select(t => t.Artist).Where(a => a.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(a => a).Select(a => new LibraryList(source, "artist", "local:artist:" + a, a, null)));
        return lists;
    }

    private async Task<IReadOnlyList<SourcedTrack>> LocalTracksAsync(string url)
    {
        var tracks = url == "local:liked" ? await _catalogs.Local.GetLikedAsync() : _catalogs.Local.AllTracks;
        if (url.StartsWith("local:artist:", StringComparison.Ordinal))
            tracks = tracks.Where(t => t.Artist.Equals(url["local:artist:".Length..], StringComparison.OrdinalIgnoreCase)).ToList();
        return tracks.Select(t => new SourcedTrack(SourcedTrack.Local, t)).ToList();
    }

    private async Task OpenListAsync(string url)
    {
        if (url.StartsWith(OwnPrefix, StringComparison.Ordinal)) { OpenOwn(url); return; }
        if (!_lists.TryGetValue(url, out var list)) return;
        _openList = url;
        _reading?.Cancel();
        if (list.Kind == "liked" && list.Source != SourcedTrack.Local) { _reading = null; await ReadLikedAsync(list); return; }
        if (list.Source == SourcedTrack.Local)
        {
            SendTracks(url, await LocalTracksAsync(url), false);
            if (await _art.LoadAsync(_listTracks[url].Take(200).Select(t => t.Original.Image))) { _sentList = null; SendTracks(url, _listTracks[url], false); }
            return;
        }
        var cancel = _reading = new CancellationTokenSource();
        var known = _listTracks.GetValueOrDefault(url) ?? _catalogs.Library.CachedTracks(list) ?? Array.Empty<SourcedTrack>();
        SendTracks(url, known, true);
        IReadOnlyList<SourcedTrack> found = Array.Empty<SourcedTrack>();
        try
        {
            found = await _catalogs.Library.GetTracksAsync(list, part =>
            {
                // While a longer list from last time is on screen, the first rows of the new one would only shorten it.
                if (!cancel.IsCancellationRequested && part.Count > (_listTracks.GetValueOrDefault(url)?.Count ?? 0)) SendTracks(url, part, true);
            }, cancel.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log.Warn($"Library list {url}: {ex.Message}"); }
        if (cancel.IsCancellationRequested) return;
        SendTracks(url, found.Count > 0 ? found : _listTracks.GetValueOrDefault(url) ?? known, false);
        if (_playingList is { } p && p.Url == url && found.Count > 0) ContinueList(p.Last, found);
    }

    private void SendTracks(string url, IReadOnlyList<SourcedTrack> tracks, bool loading)
    {
        // Long lists grow while they are read: only the new rows travel to the page.
        var old = _listTracks.GetValueOrDefault(url);
        bool grows = _sentList == url && old is { Count: > 0 } && tracks.Count >= old.Count && Key(tracks[0]) == Key(old[0]) && Key(tracks[old.Count - 1]) == Key(old[^1]);
        int from = grows ? old!.Count : 0;
        _listTracks[url] = tracks;
        if (_openList != url) return;
        _sentList = url;
        _window?.Send(new JsonObject { ["type"] = "libTracks", ["url"] = url, ["loading"] = loading, ["from"] = from, ["items"] = Rows(tracks.Skip(from)) });
    }

    private string? _sentList;

    /// <summary>The list becomes the queue, from the chosen track on.</summary>
    private Task PlayFromList(string url, string key)
    {
        var tracks = _listTracks.GetValueOrDefault(url);
        int at = tracks?.ToList().FindIndex(t => Key(t) == key) ?? -1;
        if (at < 0) return Task.CompletedTask;
        _playingList = (url, Key(tracks![^1]));
        return _queues.Auto.PlayListAsync(tracks, at);
    }

    /// <summary>The list was still being read when its track was pressed: the rest goes to the end of the queue.</summary>
    private void ContinueList(string last, IReadOnlyList<SourcedTrack> all)
    {
        _playingList = null;
        if (!_queues.Auto.Items.Any(t => Key(t) == last)) return;
        int from = all.ToList().FindIndex(t => Key(t) == last);
        if (from < 0) return;
        var known = _queues.Auto.Items.Select(Key).ToHashSet();
        _queues.Auto.AddRange(all.Skip(from + 1).Where(t => known.Add(Key(t))).ToList());
    }

    // ---------- hidden behind another app ----------

    /// <summary>Nobody sees the stage behind a maximized or full-screen window on its monitor: stop the video and drawing.</summary>
    private void CheckCovered()
    {
        if (Environment.GetEnvironmentVariable("CUEFLOW_STAGE_SCRIPT") is not null) return; // diagnostics take pictures of it
        var fg = GetForegroundWindow();
        bool covered = _window?.IsMinimized == true;
        if (!IsWindowed && fg != IntPtr.Zero && fg != GetShellWindow() && GetWindowThreadProcessId(fg, out var pid) != 0 && pid != Environment.ProcessId && GetWindowRect(fg, out var r))
        {
            var screen = System.Windows.Forms.Screen.PrimaryScreen!;
            var area = screen.WorkingArea;
            covered = System.Windows.Forms.Screen.FromHandle(fg).Primary && !IsShellWindow(fg) &&
                      (IsZoomed(fg) || (r.Left <= area.Left && r.Top <= area.Top && r.Right >= area.Right && r.Bottom >= area.Bottom));
        }
        if (covered == _covered) return;
        _covered = covered;
        SendClip("sync");
        _window?.SetPageVisible(!covered);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int max);

    private static bool IsShellWindow(IntPtr hwnd)
    {
        var sb = new System.Text.StringBuilder(64);
        GetClassName(hwnd, sb, sb.Capacity);
        return sb.ToString() is "WorkerW" or "Progman" or "Shell_TrayWnd" or "XamlExplorerHostIslandWindow" or "Windows.UI.Core.CoreWindow";
    }

    // ---------- music video ----------

    private void ShowLocalVideo(string? path)
    {
        _localVideo = path;
        if (path is not null) HideClip();
        else OnTrackChanged(_media.Track);
        _window?.Send(new JsonObject { ["type"] = "video", ["url"] = path is null ? null : _window.VideoUrl(path) });
    }

    private void OnTrackChanged(TrackInfo? track)
    {
        int request = ++_clipRequest;
        ArtistModeTrack(track);
        _candidates.Clear();
        _clipSong = null;
        _clipLater = null;
        _choicesRequest++;
        _choices = new();
        if (track is null || string.IsNullOrWhiteSpace(track.Title) || !VideosWanted)
        {
            HideClip(); // nothing to look for, switched off, the page's own background, or a saved video for this artist wins
            SendChoices();
            return;
        }
        _clipSong = (track.Artist, track.Title);
        var cached = _finder.Cached(track.Artist, track.Title);
        if (OutOfSight)
        {
            // Nobody sees the stage now: a known video is set up, but searching YouTube waits until it is back in sight.
            _clipLater = (track, request);
            SendChoices(); // the last song's choices go
            if (cached == "") NoClip();
            else if (cached is not null) PlayClip(cached);
            else HideClip();
            return;
        }
        LookForClip(track, request, cached);
    }

    private void LookForClip(TrackInfo track, int request, string? cached)
    {
        _ = LoadChoicesAsync(track, request);
        if (cached == "") NoClip();
        else if (cached is not null) PlayClip(cached);
        else _ = FindAsync(track, request);
    }

    /// <summary>The searches put off while the stage was minimized or covered, once it is seen again.</summary>
    private (TrackInfo Track, int Request)? _clipLater;

    private void ClipsWhenSeen()
    {
        if (_clipLater is not { } later || OutOfSight) return;
        _clipLater = null;
        if (later.Request != _clipRequest) return;
        var cached = _finder.Cached(later.Track.Artist, later.Track.Title);
        if (cached is not null) _ = LoadChoicesAsync(later.Track, later.Request); // its video (or none) is in place already
        else LookForClip(later.Track, later.Request, cached);
    }

    private async Task FindAsync(TrackInfo track, int request)
    {
        HideClip();
        var found = await _finder.SearchAsync(track.Artist, track.Title, _media.Duration);
        if (request != _clipRequest || _window is null) return;
        _candidates = found.ToList();
        PlayNextCandidate();
    }

    private void PlayNextCandidate()
    {
        if (_candidates.Count == 0)
        {
            // "No video" is kept for good only when YouTube answered: a page that did not load is asked again next time.
            if (_clipSong is { } song && _finder.Answered(song.Artist, song.Title)) _finder.Remember(song.Artist, song.Title, "");
            NoClip();
            return;
        }
        var next = _candidates[0];
        _candidates.RemoveAt(0);
        PlayClip(next.VideoId);
    }

    private void PlayClip(string videoId)
    {
        _clipId = videoId;
        _syncCountdown = 3;
        SendClip("load");
        SendChoices();
    }

    private void HideClip()
    {
        if (_clipId is null) return;
        _clipId = null;
        _window?.Send(new JsonObject { ["type"] = "clip", ["op"] = "hide" });
        SendChoices();
    }

    private void SendClip(string op)
    {
        if (_clipId is null) return;
        // CUEFLOW_CLIP_PLAY=1 (diagnostics): run the video even while the music is paused.
        bool play = !_covered && (_media.State == PlayState.Playing || Environment.GetEnvironmentVariable("CUEFLOW_CLIP_PLAY") == "1");
        _window?.Send(new JsonObject { ["type"] = "clip", ["op"] = op, ["id"] = _clipId, ["t"] = Math.Max(0, _media.Position.TotalSeconds), ["play"] = play });
    }

    private void OnClipState(string state, string? id)
    {
        if (id is null || id != _clipId || _clipSong is not { } song) return;
        if (state.StartsWith("error", StringComparison.Ordinal))
        {
            Log.Info($"Stage clip: {state} for {id}");
            // 101/150: the owner disabled embedding; 100: removed. Try the next match.
            if (_candidates.Count == 0 && _finder.Cached(song.Artist, song.Title) == id && _media.Track is { } t)
            {
                _finder.Forget(song.Artist, song.Title); // the remembered video went away: look again
                _ = FindAsync(t, _clipRequest);
                return;
            }
            PlayNextCandidate();
            return;
        }
        if (state != "playing" || _finder.Cached(song.Artist, song.Title) == id) return;
        Log.Info($"Stage clip: playing {id}");
        _finder.Remember(song.Artist, song.Title, id);
    }

    public void Dispose()
    {
        _queues.Changed -= OnQueuesChanged;
        _queues.Notice -= Notice;
        _playback.Failed -= Notice;
        _web.Changed -= OnSignInChanged;
        _reading?.Cancel();
        _media.Changed -= OnMediaChanged;
        _lyrics.Changed -= OnLyricsChanged;
        _config.Changed -= OnConfigChanged;
        _tick.Stop();
        _pageReady = false;
        var window = _window;
        _window = null; // its Closed handler would turn the stage off for the next start
        window?.Close();
        if (window is not null) _config.Save(); // the window's place
    }
}
