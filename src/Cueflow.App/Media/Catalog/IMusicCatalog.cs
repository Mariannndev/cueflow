namespace Cueflow.Media.Catalog;

/// <summary>
/// Image reference: an http(s) URL, or "file:&lt;path&gt;" for a local track's embedded / folder cover.
/// Resolved by <see cref="ImageCache"/>.
/// </summary>
internal sealed record CatalogTrack(
    string Id,
    string Title,
    string Artist,
    string Album,
    TimeSpan Duration,
    string? Image,
    object? Payload = null,
    bool Explicit = false);

internal sealed record CatalogAlbum(string Id, string Title, string Artist, string? Image, object? Payload = null);

internal sealed record CatalogPlaylist(string Id, string Title, string? Image, object? Payload = null);

/// <summary>What a queue view can do with the items.</summary>
internal sealed record CatalogQueue(IReadOnlyList<CatalogTrack> Tracks, int CurrentIndex, bool Editable);

/// <summary>
/// Library / service catalogue behind the player's lists: local files, Spotify (Web API), a browser
/// service (via the extension). Every method is optional in practice: unsupported ones return empty.
/// </summary>
internal interface IMusicCatalog
{
    string Id { get; }
    string DisplayName { get; }
    bool IsAvailable { get; }

    bool SupportsAlbums { get; }
    bool SupportsLike { get; }

    /// <summary>Opening a playlist plays it directly (browser services) instead of listing tracks.</summary>
    bool PlaylistsPlayDirectly { get; }

    Task<IReadOnlyList<CatalogPlaylist>> GetPlaylistsAsync();
    Task<IReadOnlyList<CatalogTrack>> GetPlaylistTracksAsync(CatalogPlaylist playlist);
    Task PlayPlaylistAsync(CatalogPlaylist playlist);

    Task<IReadOnlyList<CatalogTrack>> GetLikedAsync();
    Task<IReadOnlyList<CatalogTrack>> SearchAsync(string query);

    /// <summary>Albums of an artist; null artist = everything the catalogue has (local library).</summary>
    Task<IReadOnlyList<CatalogAlbum>> GetAlbumsAsync(string? artist);
    Task<IReadOnlyList<CatalogTrack>> GetAlbumTracksAsync(CatalogAlbum album);

    /// <summary>Play <paramref name="tracks"/> starting at <paramref name="index"/> (same list = same context).</summary>
    Task PlayAsync(IReadOnlyList<CatalogTrack> tracks, int index, object? context = null);
    Task PlayNextAsync(CatalogTrack track);
    Task AddToQueueAsync(CatalogTrack track);
    Task<CatalogQueue> GetQueueAsync();

    Task<bool?> IsCurrentLikedAsync();
    Task SetCurrentLikedAsync(bool liked);
    Task<bool> IsLikedAsync(CatalogTrack track);
    Task SetLikedAsync(CatalogTrack track, bool liked);
}

/// <summary>Defaults for catalogues that only do part of the job.</summary>
internal abstract class CatalogBase : IMusicCatalog
{
    protected static readonly IReadOnlyList<CatalogTrack> NoTracks = Array.Empty<CatalogTrack>();

    public abstract string Id { get; }
    public abstract string DisplayName { get; }
    public virtual bool IsAvailable => true;
    public virtual bool SupportsAlbums => false;
    public virtual bool SupportsLike => false;
    public virtual bool PlaylistsPlayDirectly => false;

    public virtual Task<IReadOnlyList<CatalogPlaylist>> GetPlaylistsAsync() => Task.FromResult<IReadOnlyList<CatalogPlaylist>>(Array.Empty<CatalogPlaylist>());
    public virtual Task<IReadOnlyList<CatalogTrack>> GetPlaylistTracksAsync(CatalogPlaylist playlist) => Task.FromResult(NoTracks);
    public virtual Task PlayPlaylistAsync(CatalogPlaylist playlist) => Task.CompletedTask;
    public virtual Task<IReadOnlyList<CatalogTrack>> GetLikedAsync() => Task.FromResult(NoTracks);
    public virtual Task<IReadOnlyList<CatalogTrack>> SearchAsync(string query) => Task.FromResult(NoTracks);
    public virtual Task<IReadOnlyList<CatalogAlbum>> GetAlbumsAsync(string? artist) => Task.FromResult<IReadOnlyList<CatalogAlbum>>(Array.Empty<CatalogAlbum>());
    public virtual Task<IReadOnlyList<CatalogTrack>> GetAlbumTracksAsync(CatalogAlbum album) => Task.FromResult(NoTracks);
    public virtual Task PlayAsync(IReadOnlyList<CatalogTrack> tracks, int index, object? context = null) => Task.CompletedTask;
    public virtual Task PlayNextAsync(CatalogTrack track) => Task.CompletedTask;
    public virtual Task AddToQueueAsync(CatalogTrack track) => Task.CompletedTask;
    public virtual Task<CatalogQueue> GetQueueAsync() => Task.FromResult(new CatalogQueue(NoTracks, -1, false));
    public virtual Task<bool?> IsCurrentLikedAsync() => Task.FromResult<bool?>(null);
    public virtual Task SetCurrentLikedAsync(bool liked) => Task.CompletedTask;
    public virtual Task<bool> IsLikedAsync(CatalogTrack track) => Task.FromResult(false);
    public virtual Task SetLikedAsync(CatalogTrack track, bool liked) => Task.CompletedTask;
}
