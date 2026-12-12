namespace Cueflow.Media;

internal enum PlayState { Stopped, Paused, Playing }

internal sealed record TrackInfo(
    string Title,
    string Artist,
    string Album,
    byte[]? CoverBytes,
    string SourceId,
    bool Explicit = false)
{
    /// <summary>Identity used to detect a track change (cover bytes excluded on purpose).</summary>
    public string Key => $"{SourceId}\u001f{Title}\u001f{Artist}\u001f{Album}";
}

internal sealed record MediaSourceInfo(string Id, string DisplayName, PlayState State, bool IsMusic);

/// <summary>
/// One media backend (SMTC today; Spotify Web API, the browser extension and local files in later stages).
/// Events are raised on the UI thread.
/// </summary>
internal interface IMediaProvider : IDisposable
{
    string Name { get; }

    TrackInfo? Track { get; }
    PlayState State { get; }
    TimeSpan Duration { get; }

    /// <summary>Current playback position, extrapolated between source updates.</summary>
    TimeSpan Position { get; }

    IReadOnlyList<MediaSourceInfo> Sources { get; }
    string? ActiveSourceId { get; }

    /// <summary>Pinned source id, or null for automatic choice.</summary>
    string? PinnedSourceId { get; set; }

    event EventHandler? Changed;

    /// <summary>Two sources play at once and auto-pause is off: the UI should ask which one is active.</summary>
    event EventHandler<(MediaSourceInfo A, MediaSourceInfo B)>? SourceConflict;

    Task InitializeAsync();
    Task PlayPauseAsync();
    Task PauseAsync();
    Task NextAsync();
    Task PreviousAsync();
    Task SeekAsync(TimeSpan position);
}
