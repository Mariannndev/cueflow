using Cueflow.Media.Catalog;

namespace Cueflow.Media.Queue;

/// <summary>
/// Stands in for a queue track that isn't sounding yet: the one Cueflow was closed on (paused at its second, with no
/// player loaded), and the one a service is just opening. So the windows show the right song at once.
/// </summary>
internal sealed class UpcomingProvider : IMediaProvider
{
    private SourcedTrack? _track;
    private byte[]? _cover;
    private int _gen;

    public string Name => "Queue";
    public TrackInfo? Track => _track is { } t
        ? new TrackInfo(t.Original.Title, t.Original.Artist, "", _cover, SourceId(t.Source), t.Original.Explicit)
        : null;
    public PlayState State { get; private set; } = PlayState.Stopped;
    public TimeSpan Duration => _track?.Original.Duration ?? TimeSpan.Zero;
    public TimeSpan Position { get; private set; }
    public IReadOnlyList<MediaSourceInfo> Sources => Array.Empty<MediaSourceInfo>();
    public string? ActiveSourceId => _track is null ? null : SourceId(_track.Source);
    public string? PinnedSourceId { get; set; }

    public event EventHandler? Changed;
#pragma warning disable CS0067
    public event EventHandler<(MediaSourceInfo A, MediaSourceInfo B)>? SourceConflict;
#pragma warning restore CS0067

    /// <summary>What the play button does while this track stands here paused.</summary>
    public Func<Task>? Resume { get; set; }

    /// <summary>What a pause does while the service still opens this track.</summary>
    public Action? Pause { get; set; }

    /// <summary>The queue's track that is shown here.</summary>
    public SourcedTrack? Shown => _track;

    public Func<Task>? Next { get; set; }
    public Func<Task>? Previous { get; set; }

    private static string SourceId(string source) =>
        SourcedTrack.ServiceOf(source)?.SourceId ?? Media.Local.LocalFileProvider.SourceId;

    /// <param name="starting">True while the service opens it, false when it just waits for "play".</param>
    public void Show(SourcedTrack track, TimeSpan position, bool starting)
    {
        bool same = _track == track;
        _track = track;
        Position = position;
        State = starting ? PlayState.Playing : PlayState.Paused;
        if (!same) { _cover = null; _ = LoadCover(track, ++_gen); }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Clear()
    {
        if (_track is null) return;
        _track = null;
        _cover = null;
        _gen++;
        State = PlayState.Stopped;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private async Task LoadCover(SourcedTrack track, int gen)
    {
        var bytes = track.Original.Image is { Length: > 0 } image ? await Task.Run(() => ImageCache.Load(image)) : null;
        if (gen != _gen || bytes is null) return;
        _cover = bytes;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public Task InitializeAsync() => Task.CompletedTask;
    public Task PlayPauseAsync() => State == PlayState.Paused && Resume is { } r ? r() : PauseAsync();
    public Task PauseAsync()
    {
        if (State == PlayState.Playing) Pause?.Invoke();
        return Task.CompletedTask;
    }
    public Task NextAsync() => Next?.Invoke() ?? Task.CompletedTask;
    public Task PreviousAsync() => Previous?.Invoke() ?? Task.CompletedTask;

    public Task SeekAsync(TimeSpan position)
    {
        if (State == PlayState.Paused) { Position = position; Changed?.Invoke(this, EventArgs.Empty); }
        return Task.CompletedTask;
    }

    public void Dispose() { }
}
