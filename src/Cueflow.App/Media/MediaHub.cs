using Cueflow.Browser;
using Cueflow.Core;
using Cueflow.Media.Local;
using Cueflow.Media.Queue;
using Cueflow.Streaming;

namespace Cueflow.Media;

/// <summary>
/// The single <see cref="IMediaProvider"/> the UI talks to. Combines Cueflow's local player, browser tabs
/// (extension) and every other app via SMTC, and decides which one is active:
/// pinned source &gt; whichever started playing last &gt; whichever is playing &gt; the previous one.
/// With auto-pause on, a source that starts pauses all others; with it off, the UI is asked to choose.
/// Browser sessions the extension already covers are hidden from SMTC to avoid duplicates.
/// </summary>
internal sealed class MediaHub : IMediaProvider
{
    private readonly SmtcMediaProvider _smtc;
    private readonly LocalFileProvider _local;
    private readonly BrowserMediaProvider _browser;
    private readonly WebPlayerProvider? _web;
    private readonly IMediaProvider[] _providers;
    private readonly Dictionary<IMediaProvider, PlayState> _lastState = new();
    private IMediaProvider _active;
    private string? _pinned;
    private string? _lastConflict;

    public MediaHub(SmtcMediaProvider smtc, LocalFileProvider local, BrowserMediaProvider browser, WebPlayerProvider? web = null)
    {
        _smtc = smtc;
        _local = local;
        _browser = browser;
        _web = web;
        // Only real music platforms: Cueflow's own player and web players, and music apps through SMTC.
        // Browsers (Chrome tabs, the extension) are never a source, so a YouTube video in a tab can't take over.
        _providers = web is null ? new IMediaProvider[] { local, smtc, Upcoming } : new IMediaProvider[] { local, web, smtc, Upcoming };
        _active = smtc;

        _smtc.IsExcluded = id => IsBrowser(id) || LockScreenPlayer.IsOwn(id) || // Cueflow's own entry on the lock screen
            (_web?.HasSessions == true && id.Contains("webview", StringComparison.OrdinalIgnoreCase)) || // Cueflow's own web players
            // The Spotify app shows what the account plays anywhere, so also what Cueflow itself plays: not another source.
            (_web?.SpotifySoundsHere == true && Catalog.CatalogHub.IsSpotifySource(id));
        foreach (var p in _providers)
        {
            var provider = p;
            p.Changed += (_, _) => OnChanged(provider);
        }
        // Re-filter SMTC only when the set of browsers the extension covers changes (tab states arrive every second).
        string covered = "";
        _browser.Changed += (_, _) =>
        {
            var now = string.Join(",", _browser.CoveredSmtcIds.OrderBy(x => x));
            if (now != covered) { covered = now; _smtc.Refresh(); }
        };
        if (_web is not null)
        {
            var had = (false, false);
            _web.Changed += (_, _) =>
            {
                var now = (_web.HasSessions, _web.SpotifySoundsHere);
                if (now != had) { had = now; _smtc.Refresh(); }
            };
        }
        _smtc.SourceConflict += (_, e) => SourceConflict?.Invoke(this, e);
    }

    private static readonly string[] Browsers = { "chrome", "msedge", "firefox", "opera", "brave", "vivaldi", "yandex", "thebrowsercompany" };

    /// <summary>SMTC session of a web browser (any tab: YouTube, Twitch, a site's player…), never a music source.</summary>
    public static bool IsBrowser(string smtcId) =>
        Browsers.Any(b => smtcId.Contains(b, StringComparison.OrdinalIgnoreCase));

    public SmtcMediaProvider Smtc => _smtc;
    public LocalFileProvider Local => _local;
    public BrowserMediaProvider Browser => _browser;
    public WebPlayerProvider? Web => _web;
    public bool AutoPausePrevious
    {
        get => _autoPause;
        set { _autoPause = value; if (_web is not null) _web.AutoPausePrevious = value; }
    }
    private bool _autoPause = true;

    /// <summary>The queue's track that isn't sounding yet (see <see cref="UpcomingProvider"/>).</summary>
    public UpcomingProvider Upcoming { get; } = new();

    public bool IsUpcomingActive => _active == Upcoming;

    /// <summary>Stand the queue's saved track in front, unless something already plays.</summary>
    public void ShowUpcoming()
    {
        if (_active.State == PlayState.Playing) return;
        _active = Upcoming;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public IMediaProvider ActiveProvider => _active;
    public bool IsLocalActive => _active == _local;

    /// <summary>What plays (or waits to) is protected sound: of the effects only the speed works on it.</summary>
    public bool FxLimited => _active == _web ? _web!.FxLimited
        : _active == Upcoming && StreamingService.All.Any(s => s.UsesDrm && s.SourceId == ActiveSourceId);

    public string Name => _active.Name;
    public TrackInfo? Track => _active.Track;
    public PlayState State => _active.State;
    public TimeSpan Duration => _active.Duration;
    public TimeSpan Position => _active.Position;

    public IReadOnlyList<MediaSourceInfo> Sources => _providers.SelectMany(p => p.Sources).ToList();
    public string? ActiveSourceId => _active.ActiveSourceId;

    public string? PinnedSourceId
    {
        get => _pinned;
        set
        {
            _pinned = value;
            var owner = value is null ? null : OwnerOf(value);
            foreach (var p in _providers)
                p.PinnedSourceId = p == owner ? value : null;
            if (owner is not null) _active = owner;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? Changed;
    public event EventHandler<(MediaSourceInfo A, MediaSourceInfo B)>? SourceConflict;

    public Task InitializeAsync() => _smtc.InitializeAsync();

    /// <summary>Two sources that are one Spotify account (Cueflow's web player, the Spotify app): never paused for each other.</summary>
    internal static bool SameAccount(string? a, string? b) =>
        Catalog.CatalogHub.IsSpotifySource(a) && Catalog.CatalogHub.IsSpotifySource(b);

    private IMediaProvider? OwnerOf(string sourceId) =>
        _providers.FirstOrDefault(p => p.Sources.Any(s => s.Id == sourceId)) ??
        (sourceId == LocalFileProvider.SourceId ? _local : sourceId.StartsWith("browser:") ? _browser :
         sourceId.StartsWith("webplayer:") ? _web : null);

    private void OnChanged(IMediaProvider changed)
    {
        var state = changed.State;
        var before = _lastState.GetValueOrDefault(changed);
        _lastState[changed] = state;
        bool started = state == PlayState.Playing && before != PlayState.Playing;

        if (_pinned is null)
        {
            if (started)
            {
                // Spotify plays an account in one place at a time: the Spotify app mirrors what Cueflow's web player plays,
                // and pausing it pauses the account, so Cueflow's own track too (it then started over and over).
                // The queue's track that was opening is no other source when the web player starts: this is that track.
                var others = _providers.Where(p => p != changed && p.State == PlayState.Playing && !(p == Upcoming && changed == _web)
                    && !SameAccount(p.ActiveSourceId, changed.ActiveSourceId)).ToList();
                if (others.Count > 0 && AutoPausePrevious)
                {
                    foreach (var o in others)
                    {
                        Log.Info($"Auto-pausing {o.Name} [{o.ActiveSourceId}] because {changed.Name} [{changed.ActiveSourceId}] started");
                        _ = Safe(o.PauseAsync);
                    }
                }
                else if (others.Count > 0)
                {
                    RaiseConflict(changed, others[0]);
                }
                _active = changed;
            }
            else if (_active.State != PlayState.Playing)
            {
                // Follow whatever plays; otherwise keep the last active source (paused) for the UI.
                var playing = _providers.FirstOrDefault(p => p.State == PlayState.Playing);
                if (playing is not null) _active = playing;
                else if (_active.Track is null)
                    _active = _providers.FirstOrDefault(p => p.Track is not null) ?? _active;
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void RaiseConflict(IMediaProvider a, IMediaProvider b)
    {
        var sa = a.Sources.FirstOrDefault(s => s.Id == a.ActiveSourceId);
        var sb = b.Sources.FirstOrDefault(s => s.Id == b.ActiveSourceId);
        if (sa is null || sb is null) return;
        var key = string.Join("|", new[] { sa.Id, sb.Id }.OrderBy(x => x));
        if (key == _lastConflict) return;
        _lastConflict = key;
        SourceConflict?.Invoke(this, (sa, sb));
    }

    public Task PlayPauseAsync() => _active.PlayPauseAsync();
    public Task PauseAsync() => _active.PauseAsync();
    public Task NextAsync() => _active.NextAsync();
    public Task PreviousAsync() => _active.PreviousAsync();
    public Task SeekAsync(TimeSpan position) => _active.SeekAsync(position);

    private static async Task Safe(Func<Task> f)
    {
        try { await f(); } catch (Exception ex) { Log.Warn(ex.Message); }
    }

    private bool _disposed;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var p in _providers) p.Dispose();
    }
}
