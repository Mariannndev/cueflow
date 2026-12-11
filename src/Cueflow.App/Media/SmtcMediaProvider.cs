using Cueflow.Core;
using Windows.Media;
using Windows.Media.Control;

namespace Cueflow.Media;

/// <summary>
/// Universal Windows media integration through System Media Transport Controls
/// (GlobalSystemMediaTransportControlsSessionManager). Covers Spotify, Apple Music for Windows,
/// Media Player, and browsers (YouTube Music, SoundCloud, ...) without any app-specific code.
///
/// Source choice: a pinned source wins; otherwise the playing music session is preferred over
/// videos, known music apps over browsers, and the current source stays put on ties.
/// With AutoPausePrevious, a newly started source pauses the one that was playing before.
/// </summary>
internal sealed class SmtcMediaProvider : IMediaProvider
{
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly Dictionary<string, SessionState> _states = new();
    private readonly List<GlobalSystemMediaTransportControlsSession> _subscribed = new();

    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _active;
    private TimeSpan _position, _duration;
    private DateTimeOffset _positionStamp;
    private string? _coverKey;
    private byte[]? _cover;
    private string? _lastConflict;
    private bool _disposed;
    private int _refreshQueued;

    public SmtcMediaProvider(bool autoPausePrevious) => AutoPausePrevious = autoPausePrevious;

    public string Name => "Windows Media (SMTC)";

    /// <summary>Sessions to ignore (e.g. browsers whose music tabs the extension already reports).</summary>
    public Func<string, bool>? IsExcluded { get; set; }

    /// <summary>Re-evaluate sessions (after <see cref="IsExcluded"/> inputs changed).</summary>
    public void Refresh() => QueueRefresh();
    public bool AutoPausePrevious { get; set; }

    public TrackInfo? Track { get; private set; }
    public PlayState State { get; private set; }
    public TimeSpan Duration => _duration;
    public IReadOnlyList<MediaSourceInfo> Sources { get; private set; } = Array.Empty<MediaSourceInfo>();
    public string? ActiveSourceId => _active?.SourceAppUserModelId;

    private string? _pinned;
    public string? PinnedSourceId
    {
        get => _pinned;
        set { _pinned = value; QueueRefresh(); }
    }

    public TimeSpan Position
    {
        get
        {
            if (State != PlayState.Playing) return _position;
            var p = _position + (DateTimeOffset.Now - _positionStamp);
            return _duration > TimeSpan.Zero && p > _duration ? _duration : p;
        }
    }

    public event EventHandler? Changed;
    public event EventHandler<(MediaSourceInfo A, MediaSourceInfo B)>? SourceConflict;

    public async Task InitializeAsync()
    {
        _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        _manager.SessionsChanged += (_, _) => QueueRefresh(resubscribe: true);
        _manager.CurrentSessionChanged += (_, _) => QueueRefresh();
        await RefreshAsync(resubscribe: true);
        Log.Info("SMTC ready");
    }

    // ---------- controls ----------

    public async Task PlayPauseAsync()
    {
        if (_active is not null) await _active.TryTogglePlayPauseAsync();
    }

    public async Task PauseAsync()
    {
        if (_active is not null) await _active.TryPauseAsync();
    }

    public async Task NextAsync()
    {
        if (_active is not null) await _active.TrySkipNextAsync();
    }

    public async Task PreviousAsync()
    {
        if (_active is not null) await _active.TrySkipPreviousAsync();
    }

    public async Task SeekAsync(TimeSpan position)
    {
        if (_active is not null) await _active.TryChangePlaybackPositionAsync(position.Ticks);
    }

    // ---------- session tracking ----------

    private void QueueRefresh(bool resubscribe = false)
    {
        if (_disposed) return;
        if (resubscribe) Interlocked.Exchange(ref _resubscribe, 1);
        // Coalesce bursts of SMTC events (they come in flurries on every track change).
        if (Interlocked.Exchange(ref _refreshQueued, 1) == 1) return;
        _ = Task.Delay(60).ContinueWith(async _ =>
        {
            Interlocked.Exchange(ref _refreshQueued, 0);
            bool resub = Interlocked.Exchange(ref _resubscribe, 0) == 1;
            try { await RefreshAsync(resub); }
            catch (Exception ex) { Log.Warn($"SMTC refresh failed: {ex.Message}"); }
        });
    }

    private int _resubscribe;

    private async Task RefreshAsync(bool resubscribe)
    {
        if (_manager is null || _disposed) return;
        await _refreshLock.WaitAsync();
        try
        {
            var all = _manager.GetSessions().ToList();
            if (resubscribe) Resubscribe(all);
            var excluded = IsExcluded;
            var sessions = excluded is null ? all : all.Where(s => !excluded(s.SourceAppUserModelId)).ToList();

            // Snapshot every session: status + metadata (no thumbnails here, that is done for the active one only).
            var infos = new List<(GlobalSystemMediaTransportControlsSession S, SessionState St)>();
            foreach (var s in sessions)
            {
                var id = s.SourceAppUserModelId;
                bool isNew = !_states.TryGetValue(id, out SessionState? existing);
                var st = existing ?? new SessionState();
                if (isNew)
                    _states[id] = st;

                var prevState = st.State;
                st.State = MapStatus(s.GetPlaybackInfo()?.PlaybackStatus);
                try
                {
                    var props = await s.TryGetMediaPropertiesAsync();
                    st.IsMusic = props?.PlaybackType is null or MediaPlaybackType.Music;
                    st.Title = props?.Title ?? "";
                }
                catch { st.IsMusic = true; }

                // Sessions seen for the first time (e.g. at app start) never count as "just started",
                // so launching Cueflow does not pause anything.
                st.JustStarted = !isNew && st.State == PlayState.Playing && prevState != PlayState.Playing;
                infos.Add((s, st));
            }

            foreach (var gone in _states.Keys.Except(sessions.Select(s => s.SourceAppUserModelId)).ToList())
                _states.Remove(gone);

            var previous = _active;
            var chosen = Choose(infos);

            // Auto-pause: a source that just started takes over from the one that was playing.
            if (AutoPausePrevious && _pinned is null)
            {
                var starter = infos.FirstOrDefault(i => i.St.JustStarted && i.St.IsMusic).S
                              ?? infos.FirstOrDefault(i => i.St.JustStarted).S;
                if (starter is not null)
                {
                    foreach (var (s, st) in infos)
                    {
                        if (!ReferenceEquals(s, starter) && st.State == PlayState.Playing)
                        {
                            Log.Info($"Auto-pausing {s.SourceAppUserModelId} because {starter.SourceAppUserModelId} started");
                            try { await s.TryPauseAsync(); st.State = PlayState.Paused; } catch { }
                        }
                    }
                    chosen = starter;
                }
            }
            else if (!AutoPausePrevious)
            {
                var playing = infos.Where(i => i.St.State == PlayState.Playing && i.St.IsMusic).ToList();
                if (playing.Count >= 2)
                {
                    var key = string.Join("|", playing.Select(p => p.S.SourceAppUserModelId).OrderBy(x => x));
                    if (key != _lastConflict)
                    {
                        _lastConflict = key;
                        var a = ToInfo(playing[0]);
                        var b = ToInfo(playing[1]);
                        Raise(() => SourceConflict?.Invoke(this, (a, b)));
                    }
                }
                else _lastConflict = null;
            }

            if (!ReferenceEquals(previous, chosen))
            {
                if (previous is not null) previous.TimelinePropertiesChanged -= OnTimeline;
                if (chosen is not null) chosen.TimelinePropertiesChanged += OnTimeline;
            }
            _active = chosen;

            Sources = infos.Select(ToInfo).ToList();
            await UpdateActiveAsync();
            Raise(() => Changed?.Invoke(this, EventArgs.Empty));
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private GlobalSystemMediaTransportControlsSession? Choose(
        List<(GlobalSystemMediaTransportControlsSession S, SessionState St)> infos)
    {
        if (infos.Count == 0) return null;

        if (_pinned is not null)
        {
            var pinned = infos.FirstOrDefault(i => i.S.SourceAppUserModelId == _pinned).S;
            if (pinned is not null) return pinned;
        }

        return infos
            .OrderByDescending(i =>
            {
                int score = 0;
                if (i.St.State == PlayState.Playing) score += 100;
                else if (i.St.State == PlayState.Paused) score += 10;
                if (i.St.IsMusic) score += 20;
                if (SourceNames.IsMusicApp(i.S.SourceAppUserModelId)) score += 8;
                if (ReferenceEquals(i.S, _active)) score += 5; // stickiness
                return score;
            })
            .First().S;
    }

    private async Task UpdateActiveAsync()
    {
        var s = _active;
        if (s is null)
        {
            Track = null;
            State = PlayState.Stopped;
            _position = _duration = TimeSpan.Zero;
            _cover = null;
            _coverKey = null;
            return;
        }

        State = MapStatus(s.GetPlaybackInfo()?.PlaybackStatus);
        ReadTimeline(s);

        GlobalSystemMediaTransportControlsSessionMediaProperties? props = null;
        try { props = await s.TryGetMediaPropertiesAsync(); } catch { }

        var track = new TrackInfo(
            props?.Title ?? "",
            props?.Artist is { Length: > 0 } a ? a : props?.AlbumArtist ?? "",
            props?.AlbumTitle ?? "",
            null,
            s.SourceAppUserModelId);

        if (track.Key != _coverKey)
        {
            _coverKey = track.Key;
            _cover = props?.Thumbnail is { } thumb ? await ReadThumbnailAsync(thumb) : null;
        }

        Track = string.IsNullOrEmpty(track.Title) && string.IsNullOrEmpty(track.Artist)
            ? null
            : track with { CoverBytes = _cover };
    }

    private void ReadTimeline(GlobalSystemMediaTransportControlsSession s)
    {
        try
        {
            var t = s.GetTimelineProperties();
            _duration = t.EndTime - t.StartTime;
            _position = t.Position;
            // LastUpdatedTime is when the app reported Position; extrapolate from there.
            _positionStamp = t.LastUpdatedTime.Year > 2000 ? t.LastUpdatedTime : DateTimeOffset.Now;
        }
        catch
        {
            _position = _duration = TimeSpan.Zero;
            _positionStamp = DateTimeOffset.Now;
        }
    }

    private void OnTimeline(GlobalSystemMediaTransportControlsSession s, TimelinePropertiesChangedEventArgs e)
    {
        if (!ReferenceEquals(s, _active)) return;
        ReadTimeline(s);
        Raise(() => Changed?.Invoke(this, EventArgs.Empty));
    }

    private static async Task<byte[]?> ReadThumbnailAsync(Windows.Storage.Streams.IRandomAccessStreamReference thumb)
    {
        try
        {
            using var stream = await thumb.OpenReadAsync();
            if (stream.Size == 0 || stream.Size > 16 * 1024 * 1024) return null;
            using var reader = new Windows.Storage.Streams.DataReader(stream.GetInputStreamAt(0));
            uint size = (uint)stream.Size;
            await reader.LoadAsync(size);
            var bytes = new byte[size];
            reader.ReadBytes(bytes);
            return bytes;
        }
        catch (Exception ex)
        {
            Log.Warn($"Cover read failed: {ex.Message}");
            return null;
        }
    }

    private void Resubscribe(List<GlobalSystemMediaTransportControlsSession> sessions)
    {
        foreach (var s in _subscribed)
        {
            s.PlaybackInfoChanged -= OnSessionChanged;
            s.MediaPropertiesChanged -= OnSessionChanged;
        }
        _subscribed.Clear();
        foreach (var s in sessions)
        {
            s.PlaybackInfoChanged += OnSessionChanged;
            s.MediaPropertiesChanged += OnSessionChanged;
            _subscribed.Add(s);
        }
    }

    private void OnSessionChanged(GlobalSystemMediaTransportControlsSession s, object e) => QueueRefresh();

    private MediaSourceInfo ToInfo((GlobalSystemMediaTransportControlsSession S, SessionState St) i) =>
        new(i.S.SourceAppUserModelId, SourceNames.Display(i.S.SourceAppUserModelId), i.St.State, i.St.IsMusic);

    private static PlayState MapStatus(GlobalSystemMediaTransportControlsSessionPlaybackStatus? s) => s switch
    {
        GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing => PlayState.Playing,
        GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused => PlayState.Paused,
        _ => PlayState.Stopped,
    };

    private void Raise(Action a)
    {
        if (_ui is null) a();
        else _ui.Post(_ => { if (!_disposed) a(); }, null);
    }

    public void Dispose()
    {
        _disposed = true;
        if (_active is not null) _active.TimelinePropertiesChanged -= OnTimeline;
        Resubscribe(new());
    }

    private sealed class SessionState
    {
        public PlayState State;
        public bool IsMusic = true;
        public bool JustStarted;
        public string Title = "";
    }
}

/// <summary>Friendly names for SMTC app ids (Win32 exe names or packaged AUMIDs).</summary>
internal static class SourceNames
{
    private static readonly (string Needle, string Name, bool Music)[] Known =
    {
        ("spotify", "Spotify", true),
        ("applemusic", "Apple Music", true),
        ("appleinc.", "Apple Music", true),
        ("itunes", "iTunes", true),
        ("zunemusic", "Media Player", true),
        ("foobar", "foobar2000", true),
        ("aimp", "AIMP", true),
        ("musicbee", "MusicBee", true),
        ("tidal", "TIDAL", true),
        ("deezer", "Deezer", true),
        ("amazon music", "Amazon Music", true),
        ("amazonmusic", "Amazon Music", true),
        ("chrome", "Chrome", false),
        ("msedge", "Edge", false),
        ("brave", "Brave", false),
        ("firefox", "Firefox", false),
        ("opera", "Opera", false),
        ("vivaldi", "Vivaldi", false),
    };

    public static string Display(string id)
    {
        var lower = id.ToLowerInvariant();
        foreach (var k in Known)
            if (lower.Contains(k.Needle)) return k.Name;
        var name = id.Split('!')[0];
        name = Path.GetFileNameWithoutExtension(name.Split('_')[0]);
        return string.IsNullOrWhiteSpace(name) ? id : name;
    }

    public static bool IsMusicApp(string id)
    {
        var lower = id.ToLowerInvariant();
        return Known.Any(k => k.Music && lower.Contains(k.Needle));
    }
}
