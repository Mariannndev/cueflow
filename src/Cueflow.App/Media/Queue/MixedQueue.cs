using System.Text.Json;
using Cueflow.Core;
using Cueflow.Media.Catalog;
using Cueflow.Media.Local;
using Cueflow.Streaming;

namespace Cueflow.Media.Queue;

/// <summary>
/// A play queue. It mixes local files, Spotify, SoundCloud and YouTube Music: while <see cref="IsActive"/>, it
/// watches <see cref="MediaHub"/> and starts the next item in its own service when the current one ends.
/// It survives a restart down to the second. One kind never runs dry (<see cref="FindMore"/>), the owner's own
/// (<see cref="Loops"/>) holds only what was put there and starts over after the last track. See <see cref="Queues"/>.
/// </summary>
internal sealed partial class MixedQueue : IDisposable
{
    private const int KeepPlayed = 60, RefillBelow = 8;
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan EndThreshold = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan NearEndWindow = TimeSpan.FromSeconds(2.0);
    private static readonly TimeSpan StartupGrace = TimeSpan.FromSeconds(4.0);
    private static readonly TimeSpan AdvanceDebounce = TimeSpan.FromSeconds(3.0);

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly MediaHub? _media;
    private readonly Func<SourcedTrack, Task<bool>>? _starter;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private readonly System.Threading.Timer? _timer;
    private readonly List<SourcedTrack> _items = new();

    private int _currentIndex = -1;
    private int _startGen;
    private int _tickPending;
    private bool _starting;
    private bool _advancing;
    private bool _disposed;
    private int _addedAfterCurrent;
    private bool _refilling;
    private DateTimeOffset _refillFailedAt;
    private DateTimeOffset _positionSavedAt;

    // Auto-advance tracking for the currently playing item.
    private bool _confirmedPlaying;
    private string? _confirmedTrackKey;
    private string? _previousTrackKey;
    private DateTimeOffset _repeatSince;
    private int _listGen;
    private DateTimeOffset _startedAt;
    private TimeSpan _lastKnownDuration;
    private TimeSpan _maxPosition;
    private TimeSpan _ourPosition; // where the queue's own track was last seen
    private bool _reachedNearEnd;
    private DateTimeOffset _nearEndAt;
    private int _lastAdvanceFromIndex = -1;
    private DateTimeOffset _lastAdvanceAt;

    public static string DefaultFilePath { get; } =
        Core.AppFolders.In("queue.json");

    public MixedQueue(MediaHub? media, string? persistPath = null, Func<SourcedTrack, Task<bool>>? starter = null)
    {
        _media = media;
        _starter = starter;
        FilePath = persistPath ?? DefaultFilePath;

        Load();

        if (_media is not null)
        {
            _media.Changed += OnMediaChanged;
            _timer = new System.Threading.Timer(OnTimerTick, null, PollInterval, PollInterval);
        }
    }

    public string FilePath { get; }
    public IReadOnlyList<SourcedTrack> Items => _items;
    public int Count => _items.Count;
    public int CurrentIndex => _currentIndex;
    public SourcedTrack? Current => _currentIndex >= 0 && _currentIndex < _items.Count ? _items[_currentIndex] : null;

    /// <summary>True while Cueflow is actively driving playback from this mixed queue.</summary>
    public bool IsActive { get; private set; }

    public event EventHandler? Changed;
    public event Action<string>? Notice;
    public event Action<SourcedTrack>? Unavailable;
    private double _loadSeconds = 6;

    /// <summary>Finds tracks that fit after the given one; asked when the queue gets short.</summary>
    public Func<SourcedTrack, Task<IReadOnlyList<SourcedTrack>>>? FindMore { get; set; }

    /// <summary>After the last track comes the first one, and nothing is added on its own.</summary>
    public bool Loops { get; init; }

    public RepeatMode Repeat { get; set; }

    public bool StartsOver => Loops || Repeat == RepeatMode.All;

    /// <summary>About to play from this queue (the other one steps back).</summary>
    public event Action? Starting;

    /// <summary>The track that comes after the current one; null when nothing does.</summary>
    public SourcedTrack? Upcoming => After(_currentIndex) is >= 0 and var i && i != _currentIndex ? _items[i] : null;

    /// <summary>The next track that will really start: those already found gone are passed over.</summary>
    public SourcedTrack? NextToStart
    {
        get
        {
            foreach (var track in Coming(1)) return track;
            return null;
        }
    }

    /// <summary>Does one of the next few tracks play in this service: only the next one while memory is short.</summary>
    public bool ComesSoon(StreamingService service) => (_media?.Web?.Host.RoomToKeep == true ? Coming(LookAhead) : Coming(1)).Any(t => SourcedTrack.ServiceOf(t.Source) == service);

    private const int LookAhead = 6;

    private IEnumerable<SourcedTrack> Coming(int count)
    {
        for (int i = After(_currentIndex), n = 0; i >= 0 && i != _currentIndex && n < _items.Count && count > 0; i = After(i), n++)
        {
            if (IsGone(_items[i])) continue;
            count--;
            yield return _items[i];
        }
    }

    private bool IsGone(SourcedTrack item) =>
        item.Source != SourcedTrack.Local && _media?.Web is { } web && WebLibrary.PageUrl(item) is { } url && web.IsGone(url);

    private int After(int index) => index + 1 < _items.Count ? index + 1 : StartsOver && _items.Count > 0 ? Math.Min(_listStart, _items.Count - 1) : -1;

    /// <summary>Where the list now playing begins: before it stands what played earlier (repeat starts over from here).</summary>
    private int _listStart;

    /// <summary>Where the current track stands (saved every few seconds while it plays).</summary>
    public TimeSpan SavedPosition { get; private set; }

    /// <summary>After a start of Cueflow: show the track it was closed on, paused at the same second.</summary>
    public void RestoreCurrent()
    {
        if (IsActive || _media is null || Current is not { } track) return;
        _media.Upcoming.Show(track, SavedPosition, starting: false);
        _media.ShowUpcoming();
    }

    /// <summary>
    /// Loads, muted and paused, the page of the track Cueflow was closed on, so that the first press of play only has
    /// to press play (about 2 s) instead of opening the service's player first (5–10 s).
    /// </summary>
    public void PrepareCurrent()
    {
        if (IsActive || _media?.Web is not { } web || Current is not { } track || ReferenceEquals(track, _prepared)) return;
        if (SourcedTrack.ServiceOf(track.Source) is not { } service || WebLibrary.PageUrl(track) is not { } url) return;
        if (web.Host.Get(service) is not null) return; // its player is open already
        _prepared = track;
        _ = SafeAsync(() => web.LoadPlayerAsync(service, url));
    }

    /// <summary>Go on from where the queue stands.</summary>
    public Task ResumeAsync()
    {
        if (Current is null) return Task.CompletedTask;
        return PlayAsync(_currentIndex, _media?.IsUpcomingActive == true ? _media.Upcoming.Position : SavedPosition);
    }

    /// <summary>Paused while its service still opened the track: it does not start, and waits here until it is played.</summary>
    public void PauseStart()
    {
        if (!IsActive || !_starting || _media is null || Current is not { } track || !ReferenceEquals(_media.Upcoming.Shown, track)) return;
        Log.Info($"MixedQueue: paused while '{track.Original.Title}' was opening");
        WaitHere(track, SavedPosition);
    }

    /// <summary>Stops driving playback, with the current track standing by for "play".</summary>
    private void WaitHere(SourcedTrack track, TimeSpan at)
    {
        IsActive = false;
        _startGen++;
        _starting = false;
        _media!.Web?.CancelStart();
        ResetWatchState();
        _media.Upcoming.Show(track, at, starting: false);
        RaiseChanged();
    }

    // ---------- list operations ----------

    /// <summary>Replaces the queue with <paramref name="tracks"/> and begins playing at <paramref name="startIndex"/>.</summary>
    public Task ReplaceAndPlayAsync(IReadOnlyList<SourcedTrack> tracks, int startIndex)
    {
        if (tracks.Count == 0) return Task.CompletedTask;
        bool shuffle = IsShuffled;
        _history.Clear();
        ContentVersion++;
        _listGen++;
        _order = null;
        _items.Clear();
        _manual.Clear();
        _items.AddRange(tracks.Select(t => t with { }));
        _listStart = 0;
        _currentIndex = Math.Clamp(startIndex, 0, _items.Count - 1);
        if (shuffle) SetShuffled(true, wholeList: true);
        return PlayAsync(_currentIndex);
    }

    /// <summary>
    /// Another list is chosen: what played until now (the current track included, at most 50) stays at the top of the
    /// queue, and only what comes next is replaced by <paramref name="tracks"/>, from <paramref name="startIndex"/> on.
    /// </summary>
    public Task PlayListAsync(IReadOnlyList<SourcedTrack> tracks, int startIndex)
    {
        if (tracks.Count == 0) return Task.CompletedTask;
        if (Current is null) return ReplaceAndPlayAsync(tracks, startIndex);
        bool shuffle = IsShuffled;
        _history.Clear();
        ContentVersion++;
        _listGen++;
        _order = null;
        int keepTo = _currentIndex + 1, keepFrom = Math.Max(0, keepTo - 50);
        var played = _items.GetRange(keepFrom, keepTo - keepFrom);
        var waiting = _items.Skip(keepTo).Take(ManualCount).ToList();
        _items.Clear();
        _manual.IntersectWith(waiting);
        _items.AddRange(played);
        _listStart = _items.Count;
        _items.AddRange(tracks.Select(t => t with { }));
        _currentIndex = _listStart + Math.Clamp(startIndex, 0, tracks.Count - 1);
        _items.InsertRange(_currentIndex + 1, waiting);
        if (shuffle) SetShuffled(true, wholeList: true);
        return PlayAsync(_currentIndex);
    }

    /// <summary>Starts playing the item at <paramref name="index"/> and activates the mixed queue.</summary>
    public Task PlayAsync(int index, TimeSpan at = default) => PlayAsync(index, at, chosen: true);

    /// <summary><paramref name="chosen"/>: the owner asked for this very track, so it is tried even when it was gone before.</summary>
    private Task PlayAsync(int index, TimeSpan at, bool chosen)
    {
        if (index < 0 || index >= _items.Count) return Task.CompletedTask;
        _currentIndex = index;
        Starting?.Invoke(); // may shuffle the list around this track
        index = _currentIndex;
        int gen = ++_startGen;
        _addedAfterCurrent = 0;
        _held = null; // started by hand: whatever the sleep timer held is over
        IsActive = true;
        _lastAdvanceFromIndex = -1;
        ResetWatchState();
        Save(cursorOnly: true);
        RaiseChanged();
        return StartFromIndexAsync(index, gen, at, chosen);
    }

    public void Play(int index) => _ = PlayAsync(index);

    /// <summary>Tracks the owner put in by hand; they stand right after the current one, before what the list or the
    /// automatic choice brings.</summary>
    private readonly HashSet<SourcedTrack> _manual = new(ReferenceEqualityComparer.Instance);

    /// <summary>How many tracks added by hand wait right after the current one.</summary>
    public int ManualCount
    {
        get
        {
            int n = 0;
            for (int i = _currentIndex + 1; i < _items.Count && _manual.Contains(_items[i]); i++) n++;
            return n;
        }
    }

    /// <summary>Is the item at <paramref name="index"/> one added by hand that is still to come.</summary>
    public bool IsManualAt(int index) => index > _currentIndex && index <= _currentIndex + ManualCount;

    /// <summary>"Add to queue": behind the tracks added by hand before it, ahead of what comes by itself.</summary>
    public void AddNext(SourcedTrack track)
    {
        int at = Math.Clamp(_currentIndex + 1 + ManualCount, 0, _items.Count);
        Remember();
        _items.Insert(at, track);
        _manual.Add(track);
        _addedAfterCurrent++;
        Save();
        RaiseChanged();
    }

    /// <summary>"Play next": right after the current track, ahead of everything else.</summary>
    public void PlayNext(SourcedTrack track)
    {
        int at = Math.Clamp(_currentIndex + 1, 0, _items.Count);
        Remember();
        _items.Insert(at, track);
        _manual.Add(track);
        _addedAfterCurrent++;
        Save();
        RaiseChanged();
    }

    /// <summary>Takes back a track added a moment ago (the "Undo" of the notice); false when it is gone already.</summary>
    public bool Withdraw(SourcedTrack track)
    {
        int i = _items.FindLastIndex(t => ReferenceEquals(t, track));
        if (i < 0 || i == _currentIndex) return false;
        if (_history.Last?.Value.Tracks.Length == _items.Count - 1 && !_history.Last.Value.Tracks.Any(t => ReferenceEquals(t, track))) return Undo();
        Remove(i);
        return true;
    }

    /// <summary>Puts <paramref name="track"/> at the place it was dropped on.</summary>
    public void Insert(SourcedTrack track, int at)
    {
        Remember();
        at = Math.Clamp(at, 0, _items.Count);
        if (at < _listStart) _listStart++;
        _items.Insert(at, track with { });
        if (at <= _currentIndex) _currentIndex++;
        else if (at <= _currentIndex + _addedAfterCurrent) _addedAfterCurrent++;
        Save();
        RaiseChanged();
    }

    /// <summary>Appends <paramref name="track"/> to the end of the queue.</summary>
    public void Add(SourcedTrack track)
    {
        Remember();
        _items.Add(track);
        Save();
        RaiseChanged();
    }

    public void AddRange(IReadOnlyList<SourcedTrack> tracks)
    {
        if (tracks.Count == 0) return;
        tracks = tracks.Select(t => t with { }).ToArray();
        Remember();
        if (_order is null) _items.AddRange(tracks);
        else
        {
            _order.AddRange(tracks);
            int from = _currentIndex + 1 + ManualCount;
            foreach (var t in tracks) _items.Insert(Random.Shared.Next(Math.Min(from, _items.Count), _items.Count + 1), t);
        }
        Save();
        RaiseChanged();
    }

    /// <summary>Removes the item at <paramref name="index"/>, keeping the current track pointer consistent.</summary>
    public void Remove(int index)
    {
        if (index < 0 || index >= _items.Count) return;
        Remember();
        bool wasCurrent = index == _currentIndex;
        _manual.Remove(_items[index]);
        _order?.RemoveAll(t => ReferenceEquals(t, _items[index]));
        _items.RemoveAt(index);
        if (index < _listStart) _listStart--;

        if (_items.Count == 0)
        {
            _currentIndex = -1;
            IsActive = false;
            _startGen++;
            ResetWatchState();
            Save();
            RaiseChanged();
            return;
        }

        if (wasCurrent)
        {
            int next = Math.Min(index, _items.Count - 1);
            if (IsActive)
            {
                ContentVersion++;
                _ = PlayAsync(next);
                return;
            }
            _currentIndex = next;
        }
        else if (index < _currentIndex)
        {
            _currentIndex--;
        }

        Save();
        RaiseChanged();
    }

    /// <summary>Moves an item from <paramref name="from"/> to <paramref name="to"/>, following the current index.</summary>
    public void Move(int from, int to)
    {
        if (from < 0 || from >= _items.Count || to < 0 || to >= _items.Count || from == to) return;
        Remember();
        var item = _items[from];
        _items.RemoveAt(from);
        _items.Insert(to, item);
        if (_currentIndex == from) _currentIndex = to;
        else if (from < _currentIndex && to >= _currentIndex) _currentIndex--;
        else if (from > _currentIndex && to <= _currentIndex) _currentIndex++;
        Save();
        RaiseChanged();
    }

    // ---------- shuffle ----------

    private List<SourcedTrack>? _order; // how the list stood before it was shuffled

    public bool IsShuffled => _order is not null;

    /// <summary>Mixes what comes after the current track (or the whole list around it), or puts everything back in order.</summary>
    public void SetShuffled(bool on, bool wholeList = false)
    {
        if (on == IsShuffled) return;
        _history.Clear();
        if (on)
        {
            _order = _items.ToList();
            int first = Math.Min(_listStart, _currentIndex); // what played before the list stays as it was
            if (wholeList && _currentIndex > first)
            {
                // A new list: everything is still to come, the current track goes first with the tracks added by hand
                // right behind it, as before; the rest follows in a new order.
                int count = 1 + ManualCount;
                var now = _items.GetRange(_currentIndex, count);
                _items.RemoveRange(_currentIndex, count);
                _items.InsertRange(first, now);
                _currentIndex = first;
            }
            else if (StartsOver && _currentIndex > first + 1)
                Mix(first, _currentIndex); // they come round again: mixed too, but the playing track keeps its place
            Mix(_currentIndex + 1 + ManualCount); // what was added by hand keeps its order, first
        }
        else
        {
            var now = Current;
            var place = new Dictionary<SourcedTrack, int>(ReferenceEqualityComparer.Instance);
            for (int i = 0; i < _order!.Count; i++) place.TryAdd(_order[i], i);
            // Tracks added meanwhile keep their place behind the track they follow.
            var keyed = new List<(int Place, int Nr, SourcedTrack Track)>();
            int last = -1;
            for (int i = 0; i < _items.Count; i++)
            {
                if (place.TryGetValue(_items[i], out var p)) last = p;
                keyed.Add((last, i, _items[i]));
            }
            _items.Clear();
            if (now is not null && _currentIndex >= 0 && _currentIndex < keyed.Count)
            {
                // What played stays where it is and the playing track keeps its place (the covers don't fly across
                // the list); what comes next goes on in the list's order from the playing track, then round to the rest.
                int at = _currentIndex, nowPlace = keyed[at].Place;
                _items.AddRange(keyed.Take(at + 1).Select(k => k.Track));
                _items.AddRange(keyed.Skip(at + 1).OrderBy(k => k.Place < nowPlace ? 1 : 0).ThenBy(k => k.Place).ThenBy(k => k.Nr).Select(k => k.Track));
            }
            else _items.AddRange(keyed.OrderBy(k => k.Place).ThenBy(k => k.Nr).Select(k => k.Track));
            _order = null;
            if (now is not null) _currentIndex = _items.FindIndex(t => ReferenceEquals(t, now));
        }
        _addedAfterCurrent = 0;
        Save();
        RaiseChanged();
    }

    private void Mix(int from) => Mix(from, _items.Count);

    /// <summary>Mixes the items from <paramref name="from"/> up to (not including) <paramref name="to"/>.</summary>
    private void Mix(int from, int to)
    {
        for (int i = to - 1; i > from; i--)
        {
            int j = Random.Shared.Next(from, i + 1);
            (_items[i], _items[j]) = (_items[j], _items[i]);
        }
    }

    /// <summary>Empties the queue and stops driving playback.</summary>
    public void Clear()
    {
        if (_items.Count == 0) return;
        Remember();
        SaveCleared();
        if (IsActive) Deactivate();
        _listGen++;
        _order = IsShuffled ? new List<SourcedTrack>() : null;
        _items.Clear();
        _manual.Clear();
        _listStart = 0;
        _currentIndex = -1;
        IsActive = false;
        _held = null;
        _startGen++;
        ResetWatchState();
        Save();
        RaiseChanged();
    }

    /// <summary>Advances to the next track in the queue (deactivates after the last one, unless the queue starts over).</summary>
    public Task NextAsync()
    {
        if (_items.Count == 0) return Task.CompletedTask;
        int next = After(_currentIndex);
        if (next < 0)
        {
            Deactivate();
            return Task.CompletedTask;
        }
        return PlayAsync(next, TimeSpan.Zero, chosen: false);
    }

    public void Next() => _ = NextAsync();

    /// <summary>Restarts the current track if past 3 s, otherwise moves to the previous item in the queue.</summary>
    public Task PreviousAsync()
    {
        if (_items.Count == 0) return Task.CompletedTask;
        if (IsActive && _media is not null && _media.Position > TimeSpan.FromSeconds(3))
            return _media.SeekAsync(TimeSpan.Zero);

        int prev = _currentIndex > 0 ? _currentIndex - 1 : StartsOver ? _items.Count - 1 : 0;
        while (prev > 0 && IsGone(_items[prev])) prev--;
        return PlayAsync(prev, TimeSpan.Zero, chosen: false);
    }

    public void Previous() => _ = PreviousAsync();

    /// <summary>Stops driving playback from this queue without erasing its items.</summary>
    public void Deactivate()
    {
        if (!IsActive) return;
        IsActive = false;
        _startGen++;
        _media?.Web?.CancelStart();
        _media?.Upcoming.Clear();
        ResetWatchState();
        RaiseChanged();
    }

    // ---------- never empty ----------

    private async Task RefillAsync()
    {
        if (_refilling || FindMore is null || StartsOver || _items.Count == 0 || _items.Count - _currentIndex - 1 >= RefillBelow) return;
        if (DateTimeOffset.UtcNow - _refillFailedAt < TimeSpan.FromMinutes(1)) return;
        _refilling = true;
        bool again = false;
        try
        {
            static string Song(SourcedTrack t) => (t.Original.Artist + "|" + t.Original.Title).ToLowerInvariant();
            var known = _items.Select(Song).ToHashSet();
            // The last track leads the way; if its service has no ideas, the one playing now does.
            foreach (var seed in new[] { _items[^1], Current }.OfType<SourcedTrack>().Distinct().ToList())
            {
                int list = _listGen;
                var fresh = (await FindMore(seed)).Where(t => known.Add(Song(t))).Take(20).ToList();
                if (_disposed || StartsOver || list != _listGen || _items.Count == 0) return;
                if (fresh.Count == 0) continue;
                _history.Clear();
                _items.AddRange(fresh);
                Log.Info($"MixedQueue: {fresh.Count} more after '{seed.Original.Title}'");
                int old = _currentIndex - KeepPlayed;
                if (old > 0)
                {
                    _items.RemoveRange(0, old);
                    _listStart = Math.Max(0, _listStart - old);
                    _manual.IntersectWith(_items);
                    _currentIndex -= old;
                }
                Save();
                RaiseChanged();
                again = _items.Count - _currentIndex - 1 < RefillBelow;
                return;
            }
            _refillFailedAt = DateTimeOffset.UtcNow;
        }
        catch (Exception ex)
        {
            _refillFailedAt = DateTimeOffset.UtcNow;
            Log.Warn($"MixedQueue: refill failed: {ex.Message}");
        }
        finally
        {
            _refilling = false;
            if (again) _ = RefillAsync(); // few of the suggestions were new: the last of them leads further
        }
    }

    // ---------- UI projection ----------

    /// <summary>Projects queue items into <see cref="CatalogTrack"/> rows tagged with each track's service name.</summary>
    public IReadOnlyList<CatalogTrack> ToCatalogTracks(bool serviceInArtist = false) =>
        _items.Select(s => ToDisplayTrack(s, serviceInArtist)).ToList();

    public static CatalogTrack ToDisplayTrack(SourcedTrack s, bool serviceInArtist = false)
    {
        var o = s.Original;
        var label = SourcedTrack.Label(s.Source);
        string artist = serviceInArtist
            ? (string.IsNullOrEmpty(o.Artist) ? label : $"{o.Artist} · {label}")
            : o.Artist;
        bool hasLabel = o.Album.EndsWith(label, StringComparison.OrdinalIgnoreCase);
        string album = serviceInArtist
            ? o.Album
            : (string.IsNullOrEmpty(o.Album) ? label : hasLabel ? o.Album : $"{o.Album} · {label}");
        return o with { Id = s.Source + "|" + o.Id, Artist = artist, Album = album, Payload = s };
    }

    /// <summary>Thin <see cref="IMusicCatalog"/> view so Stage's queue panel can jump to any clicked row.</summary>
    public IMusicCatalog AsCatalog() => new QueueCatalogAdapter(this);

    // ---------- service playback ----------

    private async Task StartFromIndexAsync(int index, int gen, TimeSpan at = default, bool chosen = false)
    {
        int failures = 0, skipped = 0;
        while (index >= 0 && index < _items.Count)
        {
            if (gen != _startGen || !IsActive || _disposed) return;

            if (index != _currentIndex)
            {
                _currentIndex = index;
                Save(cursorOnly: true);
                RaiseChanged();
            }

            var item = _items[index];
            ResetWatchState();
            _starting = true;
            _previousTrackKey = _media?.Track?.Key;
            SavedPosition = at;
            SavePosition();

            _asked.RemoveAll(x => DateTimeOffset.UtcNow - x.At > TimeSpan.FromSeconds(25));
            _asked.Add((item.Original.Title, DateTimeOffset.UtcNow));

            Log.Info($"MixedQueue: starting #{index} [{item.Source}] {item.Original.Artist} — {item.Original.Title}");
            var loadStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            bool ok, known = !chosen && IsGone(item);
            chosen = false; // the ones after it come by themselves
            try
            {
                ok = !known && (_starter is not null
                    ? await _starter(item)
                    : _media is null || await StartInServiceAsync(item, at));
            }
            catch (Exception ex)
            {
                Log.Warn($"MixedQueue: failed to start {item.Source} '{item.Original.Title}': {ex.Message}");
                ok = false;
            }
            finally
            {
                if (gen == _startGen) _starting = false;
            }

            if (gen != _startGen || !IsActive || _disposed) return;

            if (ok)
            {
                if (item.Source != SourcedTrack.Local)
                    _loadSeconds = _loadSeconds * .65 + .35 * Math.Clamp(System.Diagnostics.Stopwatch.GetElapsedTime(loadStarted).TotalSeconds, 1, 24);
                _startedAt = DateTimeOffset.UtcNow;
                _media?.Upcoming.Clear();
                Log.Info($"MixedQueue: playing #{index} [{item.Source}] {item.Original.Artist} — {item.Original.Title}");
                CheckPlayback();
                _ = RefillAsync();
                return;
            }

            if (item.Source != SourcedTrack.Local && _media?.Web?.NoConnection == true)
            {
                // Nothing is wrong with the track, and the next one would not open either.
                Notice?.Invoke(Loc.T("queue.offline", SourcedTrack.Label(item.Source)));
                WaitHere(item, at);
                return;
            }

            // A track its service no longer has, or a file that is not there, says nothing about the others.
            bool gone = known || item.Source == SourcedTrack.Local || _media?.Web?.TrackGone == true;
            Log.Warn($"MixedQueue: skipping #{index} [{item.Source}] '{item.Original.Title}' ({(known ? "gone, as before" : gone ? "gone" : "start failed")})");
            if (_media is not null && !known) Unavailable?.Invoke(item);
            if (((!gone && ++failures >= 2) || skipped >= 10) && _media is not null)
            {
                // Two in a row is the service or the network, not the track: stop here instead of running through the queue.
                Notice?.Invoke(Loc.T("queue.serviceFailed", SourcedTrack.Label(item.Source)));
                IsActive = false;
                _media.Upcoming.Show(item, TimeSpan.Zero, starting: false);
                RaiseChanged();
                return;
            }
            Notice?.Invoke(Loc.T("queue.skipped", item.Original.Title));
            if (++skipped >= _items.Count) break;
            index = After(_currentIndex); // a library refresh may have moved the starting track
            at = default;
        }

        if (gen == _startGen && !_disposed)
        {
            Log.Info("MixedQueue: no remaining playable items, deactivating");
            Deactivate();
        }
    }

    private async Task<bool> StartInServiceAsync(SourcedTrack item, TimeSpan at)
    {
        if (_media is null) return true;

        // The hub follows whatever starts; a pinned source would keep it from doing so.
        if (_media.PinnedSourceId is not null) _media.PinnedSourceId = null;

        // Silence first, so nothing overlaps; a service that goes on with its own next track switches by itself.
        if (_media.Local.State == PlayState.Playing && item.Source != SourcedTrack.Local) _media.Local.Pause();
        // Another app may never answer a pause: the track does not wait for it longer than a moment.
        if (_media.Web is { State: PlayState.Playing } playing && playing.ActiveSession?.Service != SourcedTrack.ServiceOf(item.Source)) await Briefly("pause web player", playing.PauseAsync);
        if (_media.Smtc.State == PlayState.Playing) await Briefly($"pause {_media.Smtc.ActiveSourceId}", _media.Smtc.PauseAsync);

        if (item.Source == SourcedTrack.Local)
        {
            _media.Web?.CancelStart(); // a track that a service still opens must not start over this one
            if (!StartLocal(item.Original)) return false;
            if (at > TimeSpan.Zero) await SafeAsync(() => _media.Local.SeekAsync(at));
            return true;
        }

        if (_media.Web is not { } web || SourcedTrack.ServiceOf(item.Source) is not { } service || WebLibrary.PageUrl(item) is not { } url)
        {
            Notice?.Invoke(Loc.T("source.webUnavailable"));
            return false;
        }
        _media.Upcoming.Show(item, at, starting: true);
        // With the Spotify app open, Spotify may start the track there; that is fine too.
        return await web.PlayTrackAsync(service, url, item.Original.Title, at, item.Original.Duration, () =>
            _media.Smtc.State == PlayState.Playing && SourcedTrack.FromSession(_media.Smtc.ActiveSourceId) == item.Source &&
            WebPlayerProvider.SameTitle(_media.Smtc.Track?.Title, item.Original.Title));
    }

    private bool StartLocal(CatalogTrack track)
    {
        if (_media is null) return false;
        var lt = track.Payload as LocalTrack
            ?? _media.Local.Library.Tracks.FirstOrDefault(t => t.Path.Equals(track.Id, StringComparison.OrdinalIgnoreCase));
        if (lt is null)
        {
            if (!File.Exists(track.Id))
            {
                Log.Warn($"MixedQueue: local file missing: {track.Id}");
                return false;
            }
            lt = new LocalTrack(track.Id, track.Title, track.Artist, track.Artist, track.Album, 0, 0, track.Duration);
        }
        _media.Local.PlayList(new[] { lt }, 0);
        return _media.Local.State == PlayState.Playing;
    }

    // ---------- auto-advance watcher ----------

    private void OnMediaChanged(object? sender, EventArgs e) => CheckPlayback();

    private void OnTimerTick(object? state)
    {
        if (_disposed || !IsActive) return;
        if (Interlocked.Exchange(ref _tickPending, 1) == 1) return;
        Post(() =>
        {
            Interlocked.Exchange(ref _tickPending, 0);
            CheckPlayback();
        });
    }

    private void CheckPlayback()
    {
        if (_disposed || !IsActive || _starting || _advancing || _media is null) return;
        var expected = Current;
        if (expected is null) { Deactivate(); return; }

        var now = DateTimeOffset.UtcNow;
        var actualSource = SourcedTrack.FromSession(_media.ActiveSourceId);
        var state = _media.State;
        // Played on after the sleep timer's pause: the next end is a real end again. A local file stops by itself at
        // its end (it is never "playing" there), so the hold has to go now, not when the end comes.
        if (_held is not null && state == PlayState.Playing && now - _heldSince >= HoldSettle) _held = null;
        var track = _media.Track;
        var pos = _media.Position;
        var dur = _media.Duration > TimeSpan.Zero ? _media.Duration : expected.Original.Duration;
        var sinceStart = now - _startedAt;

        // 1. Startup settling: wait until the target service confirms it is playing our track.
        if (!_confirmedPlaying)
        {
            if (_repeatSince != default && now - _repeatSince > TimeSpan.FromSeconds(3))
            {
                Log.Info("MixedQueue: the seek back missed the end, starting the track again");
                _repeatSince = default;
                _ = AutoAdvanceAsync(_currentIndex);
                return;
            }
            if (actualSource == expected.Source && state == PlayState.Playing)
            {
                bool matches = MatchesTrack(track, expected);
                bool freshPos = dur <= TimeSpan.FromSeconds(10) || pos < dur - TimeSpan.FromSeconds(5);
                bool newTrackAfterGrace = _repeatSince == default && sinceStart >= TimeSpan.FromSeconds(2.5)
                    && track is not null && track.Key != _previousTrackKey && pos < TimeSpan.FromSeconds(15);

                if ((matches && freshPos) || newTrackAfterGrace)
                {
                    _confirmedPlaying = true;
                    _repeatSince = default;
                    _confirmedTrackKey = track?.Key;
                    _lastKnownDuration = dur;
                    _maxPosition = pos;
                    _reachedNearEnd = false;
                }
            }
            else if (sinceStart >= StartupGrace && state == PlayState.Playing
                && actualSource is not null && actualSource != expected.Source)
            {
                Log.Info($"MixedQueue: deactivated (external source '{_media.ActiveSourceId}' playing)");
                Deactivate();
            }
            return;
        }

        // 2. External takeover: user started a different source that we did not start.
        if (state == PlayState.Playing && actualSource is not null && actualSource != expected.Source)
        {
            Log.Info($"MixedQueue: deactivated (user started external source '{_media.ActiveSourceId}')");
            Deactivate();
            return;
        }

        // 3. Expected source (or stopped with no active source right after reaching end).
        if (actualSource == expected.Source)
        {
            bool isOurTrack = (track is not null && _confirmedTrackKey is not null && track.Key == _confirmedTrackKey)
                || MatchesTrack(track, expected);

            if (state == PlayState.Playing)
            {
                if (!isOurTrack && track is not null)
                {
                    if (_media.Web?.ActiveSession is { Visible: true })
                    {
                        Log.Info($"MixedQueue: deactivated ('{track.Title}' was chosen on the service's page)");
                        Deactivate();
                        return;
                    }
                    // Service moved on by itself (Spotify autoplay/next, SoundCloud next): take over.
                    // A title that flashes by for a moment is no reason to.
                    if (_strangerKey != track.Key)
                    {
                        _strangerKey = track.Key;
                        _strangerAt = now;
                        if (LateAnswer(track.Title, forget: false)) _media.Web?.SilenceCurrent();
                        return;
                    }
                    if (now - _strangerAt < TimeSpan.FromSeconds(0.8)) return;
                    if (LateAnswer(track.Title))
                    {
                        var back = _ourPosition > TimeSpan.FromSeconds(3) ? _ourPosition : TimeSpan.Zero;
                        Log.Info($"MixedQueue: '{track.Title}' was skipped and started late, back to #{_currentIndex} at {back.TotalSeconds:0} s");
                        _ = AutoAdvanceAsync(_currentIndex, back);
                        return;
                    }
                    TriggerAutoAdvance(_currentIndex, $"service moved on to '{track.Title}'");
                    return;
                }
                _strangerKey = null;
                PrepareNext(dur - pos, sinceStart);

                if (dur > TimeSpan.Zero) _lastKnownDuration = dur;
                if (pos > _maxPosition) _maxPosition = pos;
                _ourPosition = pos;
                if (now - _positionSavedAt > TimeSpan.FromSeconds(4)) { SavedPosition = pos; SavePosition(); }

                var knownDur = _lastKnownDuration > TimeSpan.Zero ? _lastKnownDuration : dur;
                if (knownDur > TimeSpan.FromSeconds(3))
                {
                    var left = knownDur - pos;
                    if (expected.Source != SourcedTrack.Local && pos > TimeSpan.FromSeconds(3) && left <= TimeSpan.FromSeconds(1.2))
                    {
                        // Just before the service would start something of its own choice.
                        if (left <= CutBefore) TriggerAutoAdvance(_currentIndex, "track ended");
                        else if (!_endTimed) { _endTimed = true; _ = EndAfter(left - CutBefore, _startGen); }
                        return;
                    }
                    if (knownDur - pos <= NearEndWindow)
                    {
                        _reachedNearEnd = true;
                        _nearEndAt = now;
                    }
                    else if (expected.Source == SourcedTrack.Local
                        && _media.Local.Repeat == RepeatMode.All
                        && _reachedNearEnd
                        && (now - _nearEndAt) < TimeSpan.FromSeconds(2.5)
                        && pos < TimeSpan.FromSeconds(1.5))
                    {
                        TriggerAutoAdvance(_currentIndex, "local track ended");
                        return;
                    }
                    else if (pos < knownDur - TimeSpan.FromSeconds(5))
                    {
                        _reachedNearEnd = false;
                    }
                }
            }
            else
            {
                // Paused or Stopped on our source: advance if at/near the end of a known duration.
                var knownDur = _lastKnownDuration > TimeSpan.Zero ? _lastKnownDuration : dur;
                bool nearEndNow = knownDur > TimeSpan.FromSeconds(3) && knownDur - pos <= EndThreshold;
                bool endedThenReset = _reachedNearEnd && (now - _nearEndAt) < TimeSpan.FromSeconds(4);
                if (nearEndNow || endedThenReset)
                    TriggerAutoAdvance(_currentIndex, "track ended");
            }
        }
        else if (actualSource is null && state != PlayState.Playing
            && _reachedNearEnd && (now - _nearEndAt) < TimeSpan.FromSeconds(4))
        {
            TriggerAutoAdvance(_currentIndex, "track stopped at end");
        }
    }

    // The track itself, not its place: the places move when tracks are added, removed or the list is trimmed.
    private SourcedTrack? _held;
    private DateTimeOffset _heldSince;
    private static readonly TimeSpan HoldSettle = TimeSpan.FromSeconds(3);

    /// <summary>The sleep timer paused this track: a pause at its end is not the end of the track, the queue stays on it.</summary>
    public void HoldAtEnd()
    {
        _held = Current;
        _heldSince = DateTimeOffset.UtcNow;
    }

    // What the services were asked for lately. Skipping quickly, one of them may start after the track that was meant.
    private readonly List<(string Title, DateTimeOffset At)> _asked = new();

    /// <summary>The service plays a track that was skipped a moment ago: a late answer, not its own next track.</summary>
    internal bool LateAnswer(string title, bool forget = true)
    {
        if (Current is not { } ours || WebPlayerProvider.SameTitle(title, ours.Original.Title)) return false;
        bool Asked((string Title, DateTimeOffset At) x) => DateTimeOffset.UtcNow - x.At < TimeSpan.FromSeconds(25) && WebPlayerProvider.SameTitle(x.Title, title);
        return forget ? _asked.RemoveAll(Asked) > 0 : _asked.Exists(Asked);
    }

    private void TriggerAutoAdvance(int fromIndex, string reason)
    {
        if (!IsActive || _starting || _advancing || fromIndex != _currentIndex) return;
        var now = DateTimeOffset.UtcNow;
        if (_held is not null && ReferenceEquals(_held, Current))
        {
            // Wait here until the owner plays it again (the page may still say "playing" for a moment after the pause).
            if (now - _heldSince < HoldSettle || _media?.State != PlayState.Playing) return;
            _held = null;
        }
        if (_lastAdvanceFromIndex == fromIndex && (now - _lastAdvanceAt) < AdvanceDebounce) return;

        _lastAdvanceFromIndex = fromIndex;
        _lastAdvanceAt = now;

        int next = Repeat == RepeatMode.One ? fromIndex : After(fromIndex);
        if (next == fromIndex && _media?.State == PlayState.Playing && reason == "track ended")
        {
            Log.Info("MixedQueue: the same track again");
            ResetWatchState();
            _repeatSince = now;
            _startedAt = now;
            _lastAdvanceFromIndex = -1;
            _ = SafeAsync(() => _media.SeekAsync(TimeSpan.Zero));
            return;
        }
        if (next < 0)
        {
            Log.Info($"MixedQueue: finished at #{fromIndex} ({reason})");
            Deactivate();
            return;
        }

        Log.Info($"MixedQueue: auto-advancing #{fromIndex} -> #{next} ({reason})");
        _ = AutoAdvanceAsync(next);
    }

    private static readonly TimeSpan CutBefore = TimeSpan.FromSeconds(0.6);
    private bool _endTimed;
    private string? _strangerKey;
    private DateTimeOffset _strangerAt;

    private async Task EndAfter(TimeSpan wait, int gen)
    {
        await Task.Delay(wait);
        Post(() =>
        {
            _endTimed = false;
            // The position the page reported last is already old by now: go on at the time that was set.
            // Unless the owner went back in the track meanwhile.
            if (gen == _startGen && !_disposed && _confirmedPlaying && _media?.State == PlayState.Playing
                && _media.Duration - _media.Position < CutBefore + TimeSpan.FromSeconds(1.5)) TriggerAutoAdvance(_currentIndex, "track ended");
        });
    }

    // ---------- the next track is made ready while this one plays ----------

    private SourcedTrack? _prepared;
    private SourcedTrack? _playerLoadedFor;

    // A Spotify track's page is opened this long before its turn: enough for the site, and the turn takes the sound anyway.
    private static readonly TimeSpan TakeSoundBefore = TimeSpan.FromSeconds(8);

    // The track during which the services further down the list were looked at.
    private SourcedTrack? _lookedAhead;

    private void PrepareNext(TimeSpan left, TimeSpan sinceStart)
    {
        // The player of a service that comes up in a few tracks is loaded early (one per track): "Next" does not wait for it.
        if (_media?.Web is { } early && sinceStart > TimeSpan.FromSeconds(6) && !ReferenceEquals(_lookedAhead, Current) && early.Host.RoomToOpen)
        {
            _lookedAhead = Current;
            foreach (var item in Coming(LookAhead).Skip(1))
                if (SourcedTrack.ServiceOf(item.Source) is { } later && early.Host.Get(later) is null && WebLibrary.PageUrl(item) is { } page)
                {
                    _ = SafeAsync(() => early.OpenEarlyAsync(later, page));
                    break;
                }
        }
        if (_media?.Web is not { } web || Repeat == RepeatMode.One || NextToStart is not { } next || ReferenceEquals(next, _prepared)) return;
        if (SourcedTrack.ServiceOf(next.Source) is not { } service || WebLibrary.PageUrl(next) is not { } url) return;
        // A player that is already loaded turns to the page at once; loading another one waits until the end is near.
        bool loaded = web.Host.Get(service) is not null;
        double lead = Math.Clamp(8 + _loadSeconds * 3, 12, 65);
        if (web.Host.GameMode) lead = Math.Min(lead, 12);
        if (sinceStart < TimeSpan.FromSeconds(3) || (((!loaded && !web.Host.RoomToOpen) || web.Host.GameMode) && left > TimeSpan.FromSeconds(lead))) return;
        if (WebPlayerProvider.TakesSound(service) && web.ActiveSession?.Service != service && (left <= TimeSpan.Zero || left > TakeSoundBefore))
        {
            // Its player may be loaded, but the track's page would stop what the account plays on another device.
            if (!loaded && !ReferenceEquals(_playerLoadedFor, next)) { _playerLoadedFor = next; _ = SafeAsync(() => web.LoadPlayerAsync(service, url)); }
            return;
        }
        _prepared = next;
        _ = SafeAsync(() => web.PrepareAsync(service, url));
    }

    private async Task AutoAdvanceAsync(int nextIndex, TimeSpan at = default)
    {
        _advancing = true;
        try
        {
            int gen = ++_startGen;
            if (_addedAfterCurrent > 0 && nextIndex != _currentIndex) _addedAfterCurrent--;
            _currentIndex = nextIndex;
            _held = null;
            ResetWatchState();
            Save(cursorOnly: true);
            RaiseChanged();
            await StartFromIndexAsync(nextIndex, gen, at);
        }
        finally
        {
            _advancing = false;
        }
        if (IsActive && !_starting) CheckPlayback();
    }

    private void ResetWatchState()
    {
        _repeatSince = default;
        _confirmedPlaying = false;
        _confirmedTrackKey = null;
        _endTimed = false;
        _strangerKey = null;
        _prepared = null;
        _lastKnownDuration = TimeSpan.Zero;
        _maxPosition = _ourPosition = TimeSpan.Zero;
        _reachedNearEnd = false;
        _nearEndAt = default;
    }

    private bool MatchesTrack(TrackInfo? actual, SourcedTrack expected)
    {
        if (actual is null) return false;

        return WebPlayerProvider.SameTitle(actual.Title, expected.Original.Title);
    }

    // ---------- persistence ----------

    private void Load()
    {
        foreach (var path in new[] { FilePath, FilePath + ".bak" })
        {
            if (!File.Exists(path)) continue;
            try
            {
                var data = ReadQueue(path);
                if (data is null) continue;
                Restore(data);
                if (path != FilePath) Log.Warn("MixedQueue: recovered backup");
                LoadPosition();
                return;
            }
            catch (Exception ex) { Log.Warn($"Queue recovery: {ex.Message}"); }
        }
    }

    // A stale or inaccessible checkpoint must never displace a valid, more recent queue.
    private void LoadPosition()
    {
        try
        {
            if (!File.Exists(PositionPath)) return;
            var position = File.ReadAllText(PositionPath).Split('|', 3);
            if (position.Length == 3 && int.TryParse(position[1], out int cursor)
                && cursor >= 0 && cursor < _items.Count && _items[cursor].Original.Id == position[2])
                _currentIndex = cursor;
            if ((position.Length == 1 || (position.Length == 3 && Current?.Original.Id == position[2]))
                && double.TryParse(position[0], System.Globalization.CultureInfo.InvariantCulture, out var seconds)
                && double.IsFinite(seconds) && seconds >= 0 && seconds < 864000)
                SavedPosition = TimeSpan.FromSeconds(seconds);
        }
        catch (Exception ex) { Log.Warn($"Queue position: {ex.Message}"); }
    }

    private int _saveGen;
    private readonly object _saveLock = new();

    private PersistedQueue Snapshot() => new()
    {
        CurrentIndex = _currentIndex,
        Order = SavedOrder(),
        ListStart = _listStart,
        Manual = _manual.Count == 0 ? null : Enumerable.Range(0, _items.Count).Where(i => _manual.Contains(_items[i])).ToList(),
        Items = _items.Select(SavedTrack.From).ToList(),
    };

    /// <summary>
    /// Writes the queue. The snapshot is taken here; turning it into JSON and onto the disk happens off the UI thread,
    /// and when several saves come quickly only the newest is written. Without a player (the self-test) it is written at once.
    /// </summary>
    private int _savedVersion = -1;
    public int ContentVersion { get; private set; }

    private void Save(bool cursorOnly = false)
    {
        if (!cursorOnly) ContentVersion++;
        if (cursorOnly && _media is not null && _savedVersion == ContentVersion) return;
        var payload = Snapshot();
        _savedVersion = ContentVersion;
        if (_media is null) { Write(payload); return; }
        int gen = Interlocked.Increment(ref _saveGen);
        _ = Task.Run(() => { lock (_saveLock) { if (gen == Volatile.Read(ref _saveGen)) Write(payload); } });
    }

    private void Write(PersistedQueue payload)
    {
        try
        {
            var dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(payload, Json));
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, FilePath + ".bak");
            else File.Move(tmp, FilePath);
        }
        catch (Exception ex)
        {
            Log.Warn($"MixedQueue: could not save {FilePath}: {ex.Message}");
        }
    }

    /// <summary>Places in the list, in the order it had before the shuffle.</summary>
    private List<int>? SavedOrder()
    {
        if (_order is null) return null;
        var place = new Dictionary<SourcedTrack, int>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < _order.Count; i++) place.TryAdd(_order[i], i);
        // Entries inserted after shuffling have no original position. Keep them with their predecessor.
        return Enumerable.Range(0, _items.Count).Where(i => place.ContainsKey(_items[i])).OrderBy(i => place[_items[i]]).ToList();
    }

    private string PositionPath => FilePath + ".position";

    private void SavePosition()
    {
        _positionSavedAt = DateTimeOffset.UtcNow;
        try
        {
            var text = SavedPosition.TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            File.WriteAllText(PositionPath + ".tmp", $"{text}|{_currentIndex}|{Current?.Original.Id}");
            File.Move(PositionPath + ".tmp", PositionPath, true);
        }
        catch (Exception ex) { Log.Warn($"MixedQueue: position not saved: {ex.Message}"); }
    }

    private void RaiseChanged() => Post(() => Changed?.Invoke(this, EventArgs.Empty));

    private void Post(Action a)
    {
        if (_ui is null || SynchronizationContext.Current == _ui) a();
        else _ui.Post(_ => a(), null);
    }

    private static async Task Briefly(string what, Func<Task> f)
    {
        try { await f().WaitAsync(TimeSpan.FromSeconds(1.5)); }
        catch (TimeoutException) { Log.Warn($"MixedQueue: {what} did not answer in 1.5 s, going on"); }
        catch (Exception ex) { Log.Warn($"MixedQueue: {what}: {ex.Message}"); }
    }

    private static async Task SafeAsync(Func<Task> f)
    {
        try { await f(); }
        catch (Exception ex) { Log.Warn($"MixedQueue: {ex.Message}"); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (IsActive && _confirmedPlaying && _media is not null) { SavedPosition = _media.Position; SavePosition(); }
        _startGen++;
        if (_media is not null) _media.Changed -= OnMediaChanged;
        _timer?.Dispose();
        if (_media is not null) { var last = Snapshot(); Interlocked.Increment(ref _saveGen); lock (_saveLock) Write(last); } // the latest, before the app goes
    }

    private sealed class PersistedQueue
    {
        public int CurrentIndex { get; set; } = -1;
        public List<int>? Order { get; set; }
        public List<int>? Manual { get; set; }
        public int ListStart { get; set; }
        public double Position { get; set; }
        public List<SavedTrack> Items { get; set; } = new();
    }

    private sealed class QueueCatalogAdapter : CatalogBase
    {
        private readonly MixedQueue _queue;
        public QueueCatalogAdapter(MixedQueue queue) => _queue = queue;

        public override string Id => "mixed";
        public override string DisplayName => Loc.T("queue.mixed");

        public override Task PlayAsync(IReadOnlyList<CatalogTrack> tracks, int index, object? context = null) =>
            _queue.PlayAsync(index);

        public override Task<CatalogQueue> GetQueueAsync() =>
            Task.FromResult(new CatalogQueue(_queue.ToCatalogTracks(), _queue.CurrentIndex, Editable: true));
    }

    // ---------- offline self-test ----------

    /// <summary>Offline check of list operations, skip-on-failure and JSON persistence (no services touched).</summary>
    public static int RunSelfTest()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"cueflow-queue-selftest-{Guid.NewGuid():N}.json");
        int failed = 0;

        void Check(string name, bool ok, string? detail = null)
        {
            Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}{(detail is null ? "" : " — " + detail)}");
            if (!ok) failed++;
        }

        // Cueflow's Spotify web player and the Spotify app show the same account: neither may pause the other.
        Check("same_account_web_vs_app", MediaHub.SameAccount("webplayer:spotifyweb", "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify"));
        Check("same_account_app_vs_web", MediaHub.SameAccount("Spotify.exe", "webplayer:spotifyweb"));
        Check("other_app_still_paused", !MediaHub.SameAccount("webplayer:spotifyweb", "AppleInc.AppleMusicWin_nzyj5cx40ttqa!App"));
        Check("other_service_still_paused", !MediaHub.SameAccount("webplayer:spotifyweb", "webplayer:ytmusic"));

        try
        {
            var a = new SourcedTrack(SourcedTrack.Spotify, new CatalogTrack("spotify:track:111", "Track A", "Artist A", "Album A", TimeSpan.FromSeconds(185), "https://img/a.jpg"));
            var b = new SourcedTrack(SourcedTrack.SoundCloud, new CatalogTrack("https://soundcloud.com/u/track-b", "Track B", "Artist B", "", TimeSpan.FromSeconds(210), "https://img/b.jpg"));
            var c = new SourcedTrack(SourcedTrack.Local, new CatalogTrack(@"C:\Music\track-c.mp3", "Track C", "Artist C", "Album C", TimeSpan.FromSeconds(240), "file:C:\\Music\\track-c.mp3"));
            var d = new SourcedTrack(SourcedTrack.SoundCloud, new CatalogTrack("https://soundcloud.com/u/remix-d", "Remix D", "Artist D", "", TimeSpan.FromSeconds(195), "https://img/d.jpg"));

            var started = new List<string>();
            bool failSoundCloud = false;
            int changedCount = 0;

            using var q = new MixedQueue(null, tmp, item =>
            {
                started.Add(item.Original.Id);
                return Task.FromResult(!(failSoundCloud && item.Source == SourcedTrack.SoundCloud));
            });
            q.Changed += (_, _) => changedCount++;

            // 1. Add
            q.Add(a);
            q.Add(b);
            q.Add(c);
            Check("add", q.Count == 3 && !q.IsActive && q.CurrentIndex == -1 && changedCount == 3
                && q.Items.Select(x => x.Original.Id).SequenceEqual(new[] { a.Original.Id, b.Original.Id, c.Original.Id }));

            // 2. Play
            q.PlayAsync(0).GetAwaiter().GetResult();
            Check("play", q.IsActive && q.CurrentIndex == 0 && q.Current == a && started.LastOrDefault() == a.Original.Id);

            // 3. PlayNext (inserts right after current)
            q.PlayNext(d);
            Check("play_next", q.Count == 4 && q.CurrentIndex == 0
                && q.Items.Select(x => x.Original.Id).SequenceEqual(new[] { a.Original.Id, d.Original.Id, b.Original.Id, c.Original.Id }));

            // 4. Move (tracks current index across moves before and of current)
            q.Move(3, 0); // [c, a, d, b], current a -> 1
            bool move1 = q.CurrentIndex == 1 && q.Current == a
                && q.Items.Select(x => x.Original.Id).SequenceEqual(new[] { c.Original.Id, a.Original.Id, d.Original.Id, b.Original.Id });
            q.Move(1, 2); // [c, d, a, b], current a -> 2
            bool move2 = q.CurrentIndex == 2 && q.Current == a
                && q.Items.Select(x => x.Original.Id).SequenceEqual(new[] { c.Original.Id, d.Original.Id, a.Original.Id, b.Original.Id });
            Check("move", move1 && move2);

            // 5. Next & Previous
            q.NextAsync().GetAwaiter().GetResult(); // 2 -> 3 (b)
            bool nextOk = q.IsActive && q.CurrentIndex == 3 && q.Current == b && started.LastOrDefault() == b.Original.Id;
            q.PreviousAsync().GetAwaiter().GetResult(); // 3 -> 2 (a)
            bool prevOk = q.IsActive && q.CurrentIndex == 2 && q.Current == a && started.LastOrDefault() == a.Original.Id;
            q.NextAsync().GetAwaiter().GetResult(); // 2 -> 3 (b)
            q.NextAsync().GetAwaiter().GetResult(); // past end -> deactivate
            bool endOk = !q.IsActive;
            Check("next_prev", nextOk && prevOk && endOk);

            // 6. Remove (before current + removing current while active)
            q.PlayAsync(1).GetAwaiter().GetResult(); // [c, d, a, b], current d @ 1
            q.Remove(0); // remove c -> [d, a, b], current d @ 0
            bool remBefore = q.Count == 3 && q.CurrentIndex == 0 && q.Current == d;
            q.Remove(0); // remove active current d -> plays a @ 0, [a, b]
            bool remCurrent = q.Count == 2 && q.IsActive && q.CurrentIndex == 0 && q.Current == a && started.LastOrDefault() == a.Original.Id;
            Check("remove", remBefore && remCurrent);

            // 7. Skip failed SoundCloud item to next playable item
            q.ReplaceAndPlayAsync(new[] { b, c }, 0).GetAwaiter().GetResult();
            failSoundCloud = true;
            q.PlayAsync(0).GetAwaiter().GetResult(); // b fails -> skips to c @ 1
            bool skipOk = q.IsActive && q.CurrentIndex == 1 && q.Current == c && started.LastOrDefault() == c.Original.Id;
            failSoundCloud = false;
            Check("skip_on_fail", skipOk);

            // 7b. Another list keeps what played, and repeat starts over at the new list
            q.ReplaceAndPlayAsync(new[] { a, b }, 1).GetAwaiter().GetResult(); // [a, b], current b
            q.PlayListAsync(new[] { c, d }, 0).GetAwaiter().GetResult();      // [a, b, c, d], current c
            bool keptOk = q.Count == 4 && q.CurrentIndex == 2 && q.Current == c && q.Items[0] == a && q.Items[1] == b;
            Check("list_keeps_played", keptOk);

            // 7c. Added by hand: "play next" goes first, "add to queue" behind it, both before the rest; undo takes it back
            q.ReplaceAndPlayAsync(new[] { a, b }, 0).GetAwaiter().GetResult(); // [a, b], current a
            q.AddNext(c);                                                       // [a, c, b]
            q.PlayNext(d);                                                      // [a, d, c, b]
            bool manualOk = q.Items.SequenceEqual(new[] { a, d, c, b }) && q.ManualCount == 2 && q.IsManualAt(1) && !q.IsManualAt(3);
            bool undoOk = q.Withdraw(d) && q.Items.SequenceEqual(new[] { a, c, b }) && q.ManualCount == 1;
            Check("manual_first", manualOk && undoOk);

            // 8. Persistence round-trip (all metadata preserved, not active on restore)
            q.ReplaceAndPlayAsync(new[] { a, b, c }, 1).GetAwaiter().GetResult();
            using (var restored = new MixedQueue(null, tmp))
            {
                bool metaOk = !restored.IsActive
                    && restored.Count == 3
                    && restored.CurrentIndex == 1
                    && restored.Items[0].Source == SourcedTrack.Spotify
                    && restored.Items[0].Original.Id == a.Original.Id
                    && restored.Items[0].Original.Title == a.Original.Title
                    && restored.Items[0].Original.Artist == a.Original.Artist
                    && restored.Items[0].Original.Album == a.Original.Album
                    && restored.Items[0].Original.Duration == a.Original.Duration
                    && restored.Items[0].Original.Image == a.Original.Image
                    && restored.Items[1].Source == SourcedTrack.SoundCloud
                    && restored.Items[1].Original.Id == b.Original.Id
                    && restored.Items[2].Source == SourcedTrack.Local
                    && restored.Items[2].Original.Id == c.Original.Id;
                Check("persistence_roundtrip", metaOk);
            }

            // 9. Added tracks come right after the current one, in the order they were added
            q.ReplaceAndPlayAsync(new[] { a, b }, 0).GetAwaiter().GetResult();
            q.AddNext(c);
            q.AddNext(d);
            Check("add_next", q.Items.SequenceEqual(new[] { a, c, d, b }) && q.CurrentIndex == 0);

            // 10. The queue refills itself when it gets short, without repeating songs
            q.FindMore = _ => Task.FromResult<IReadOnlyList<SourcedTrack>>(new[] { b, new SourcedTrack(SourcedTrack.YouTubeMusic, new CatalogTrack("https://music.youtube.com/watch?v=1", "New", "Artist", "", TimeSpan.Zero, null)) });
            q.PlayAsync(3).GetAwaiter().GetResult();
            Check("refill", q.Count == 5 && q.Items[^1].Original.Title == "New" && q.Current == b);

            // 11. Dropped at a place: before the current track, after it
            q.ReplaceAndPlayAsync(new[] { a, b }, 1).GetAwaiter().GetResult();
            q.Insert(c, 0);
            q.Insert(d, 3);
            Check("insert", q.Items.SequenceEqual(new[] { c, a, b, d }) && q.Current == b);

            // 12. Shuffle keeps the current track and comes back to the old order, also after a restart
            var many = Enumerable.Range(0, 40).Select(i => new SourcedTrack(SourcedTrack.Spotify, new CatalogTrack("spotify:track:m" + i, "M" + i, "X", "", TimeSpan.Zero, null))).ToList();
            q.FindMore = null;
            q.ReplaceAndPlayAsync(many, 5).GetAwaiter().GetResult();
            q.SetShuffled(true);
            bool mixed = q.Current == many[5] && !q.Items.SequenceEqual(many) && q.Items.ToHashSet().SetEquals(many);
            using (var again = new MixedQueue(null, tmp))
            {
                bool kept = again.IsShuffled && again.Items.SequenceEqual(q.Items);
                again.SetShuffled(false);
                Check("shuffle_restart", kept && again.Items.SequenceEqual(many) && again.CurrentIndex == 5);
            }
            q.SetShuffled(false);
            Check("shuffle", mixed && q.Items.SequenceEqual(many) && q.CurrentIndex == 5);

            // 12b. Shuffled, a list started from its middle: the tracks added by hand still come right after it
            q.ReplaceAndPlayAsync(new[] { a, b }, 0).GetAwaiter().GetResult();
            q.SetShuffled(true);
            q.AddNext(c);
            q.AddNext(d);
            q.PlayListAsync(many, 7).GetAwaiter().GetResult();
            int at = q.CurrentIndex;
            bool handFirst = q.Current == many[7] && q.Count == 1 + 2 + many.Count
                && q.Items[at + 1] == c && q.Items[at + 2] == d && q.ManualCount == 2;
            q.SetShuffled(false);
            Check("shuffle_list_keeps_added", handFirst);

            // 13. Repeat all and the owner's queue start over; previous goes round as well
            q.ReplaceAndPlayAsync(new[] { a, b }, 1).GetAwaiter().GetResult();
            q.Repeat = RepeatMode.All;
            q.NextAsync().GetAwaiter().GetResult();
            bool round = q.IsActive && q.Current == a;
            q.PreviousAsync().GetAwaiter().GetResult();
            q.Repeat = RepeatMode.Off;
            Check("repeat_all", round && q.Current == b);
            using (var mine = new MixedQueue(null, tmp + ".mine", _ => Task.FromResult(true)) { Loops = true })
            {
                mine.FindMore = _ => Task.FromResult<IReadOnlyList<SourcedTrack>>(new[] { c, d });
                mine.Add(a);
                mine.Add(b);
                mine.PlayAsync(1).GetAwaiter().GetResult();
                mine.NextAsync().GetAwaiter().GetResult();
                Check("mine_loops_unfilled", mine.Current == a && mine.Count == 2 && mine.IsActive);
            }

            var youtube = new SourcedTrack(SourcedTrack.YouTubeMusic, a.Original with { Id = "yt1", Title = "Track E" });
            var copy = new SourcedTrack(SourcedTrack.SoundCloud, a.Original with { Id = "copy", Duration = TimeSpan.FromSeconds(184) });
            var live = copy with { Original = copy.Original with { Id = "live", Duration = TimeSpan.FromSeconds(300) } };
            var likes = new[] { a, b, youtube, d, b, copy, live };
            using (var mix = new MixedQueue(null, tmp + ".mix", _ => Task.FromResult(true)) { Loops = true })
            {
                mix.SetLikedMix(likes, false);
                Check("mix_combines_without_starting", !mix.IsActive && mix.Current is null && mix.Count == 5
                    && mix.Items.Select(t => t.Source).Distinct().Count() == 3 && mix.Items.Contains(live));
                var before = mix.Items.ToArray();
                mix.SetLikedMix(likes, false);
                Check("mix_stable_refresh", mix.Items.SequenceEqual(before));
                mix.SetLikedMix(likes, true);
                Check("mix_shuffle", !mix.Items.SequenceEqual(before) && mix.Items.ToHashSet().SetEquals(before));
                mix.PlayAsync(3).GetAwaiter().GetResult();
                var now = mix.Current;
                mix.SetLikedMix(likes, true);
                Check("mix_keeps_playing", mix.IsActive && mix.Current == now && mix.CurrentIndex == 0);
                mix.PlayAsync(4).GetAwaiter().GetResult();
                mix.NextAsync().GetAwaiter().GetResult();
                Check("mix_loops", mix.Current == now && mix.Count == 5);
                using var restart = new MixedQueue(null, tmp + ".mix");
                Check("mix_resume", restart.Current?.Original.Id == now?.Original.Id && restart.Count == 5);
            }

            // Regression checks: restoring a list, its manual range, and undo with duplicate songs.
            q.ReplaceAndPlayAsync(new[] { a, b }, 0).GetAwaiter().GetResult();
            q.AddNext(c);
            using (var saved = new MixedQueue(null, tmp))
            {
                saved.AddNext(d);
                Check("manual_restart", saved.ManualCount == 2 && saved.Items.SequenceEqual(new[] { a, c, d, b }));
            }
            q.AddNext(d);
            q.AddNext(c);
            Check("undo_last_duplicate", q.Withdraw(c) && q.Items.SequenceEqual(new[] { a, c, d, b }));
            q.Move(2, 1);
            Check("undo_move", q.Undo() && q.Items.SequenceEqual(new[] { a, c, d, b }));
            q.Remove(1);
            Check("undo_remove", q.Undo() && q.Items.SequenceEqual(new[] { a, c, d, b }));
            q.ReplaceAndPlayAsync(new[] { a, b }, 1).GetAwaiter().GetResult();
            q.PlayListAsync(new[] { c, d }, 1).GetAwaiter().GetResult();
            using (var saved = new MixedQueue(null, tmp) { Repeat = RepeatMode.All })
                Check("repeat_boundary", saved.Upcoming == c);
            q.Clear();
            using (var saved = new MixedQueue(null, tmp))
                Check("undo_clear_restart", saved.Undo() && saved.Current == d && saved.Count == 4);
            q.ReplaceAndPlayAsync(new[] { a, b, c }, 0).GetAwaiter().GetResult();
            q.SetShuffled(true);
            q.PlayNext(d);
            using (var saved = new MixedQueue(null, tmp))
            {
                saved.SetShuffled(false);
                Check("unshuffle_insert_restart", saved.Items.SequenceEqual(new[] { a, d, b, c }));
            }

            int beforeVersion = q.ContentVersion;
            q.SetShuffled(false);
            q.ReplaceAndPlayAsync(new[] { a, b }, 0).GetAwaiter().GetResult();
            int firstList = q.ContentVersion;
            q.NextAsync().GetAwaiter().GetResult();
            bool sameVersion = firstList == q.ContentVersion;
            q.PlayListAsync(new[] { c, d }, 0).GetAwaiter().GetResult();
            Check("cursor_and_content_versions", firstList != beforeVersion && sameVersion && q.ContentVersion != firstList);
            File.WriteAllText(tmp + ".position", "27.5|3|" + d.Original.Id);
            using (var saved = new MixedQueue(null, tmp))
                Check("resume_after_interruption", saved.Current == d && saved.SavedPosition == TimeSpan.FromSeconds(27.5));
            File.WriteAllText(tmp + ".position", "14|2|wrong-song");
            using (var saved = new MixedQueue(null, tmp))
                Check("ignore_wrong_checkpoint", saved.Current == c && saved.SavedPosition == TimeSpan.Zero);
            File.Copy(tmp, tmp + ".bak", true);
            File.WriteAllText(tmp, "{ damaged");
            using (var saved = new MixedQueue(null, tmp))
                Check("recover_queue_backup", saved.Current == c && saved.Count == 4);
            // 13b. A track that was skipped and starts late is told from the service's own next one, and only once
            q.ReplaceAndPlayAsync(new[] { a, b, d }, 0).GetAwaiter().GetResult();
            q.NextAsync().GetAwaiter().GetResult();
            q.NextAsync().GetAwaiter().GetResult();
            Check("skipped_track_comes_late", q.Current == d && !q.LateAnswer("Remix D") && !q.LateAnswer("Something Else")
                && q.LateAnswer("Track A") && !q.LateAnswer("Track A") && q.LateAnswer("Track B"));

            // 14. Clear
            q.Clear();
            using var afterClear = new MixedQueue(null, tmp);
            Check("clear", q.Count == 0 && q.CurrentIndex == -1 && !q.IsActive && afterClear.Count == 0);
        }
        catch (Exception ex)
        {
            Check("unexpected_exception", false, ex.Message);
        }
        finally
        {
            foreach (var f in new[] { tmp, tmp + ".mine", tmp + ".mix" }.SelectMany(p => new[] { p, p + ".position", p + ".bak", p + ".cleared" })) try { File.Delete(f); } catch { }
        }

        Console.WriteLine(failed == 0 ? "ALL CHECKS PASSED" : $"{failed} CHECK(S) FAILED");
        return failed == 0 ? 0 : 1;
    }
}
