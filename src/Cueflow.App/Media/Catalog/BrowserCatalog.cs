using Cueflow.Browser;

namespace Cueflow.Media.Catalog;

/// <summary>
/// A browser music service as seen through the extension: its sidebar playlists (opened and played in the
/// background tab), its like button, its queue (read-only) and its own search (run inside the tab).
/// </summary>
internal sealed class BrowserCatalog : CatalogBase
{
    private readonly BrowserMediaProvider _provider;

    public BrowserCatalog(BrowserMediaProvider provider) => _provider = provider;

    private BrowserTab? Tab => _provider.ActiveTab;

    public override string Id => "browser";
    public override string DisplayName => Tab?.SiteName ?? "Browser";
    public override bool IsAvailable => Tab is not null;
    public override bool SupportsLike => Tab?.CanLike == true;
    public override bool PlaylistsPlayDirectly => true;

    /// <summary>Searching a browser service runs the site's own search in its tab.</summary>
    public bool SearchOpensInTab => true;

    public override Task<IReadOnlyList<CatalogPlaylist>> GetPlaylistsAsync() =>
        Task.FromResult<IReadOnlyList<CatalogPlaylist>>(Tab?.Playlists
            .Select(p => new CatalogPlaylist(p.Url, p.Title, null, p.Url)).ToList()
            ?? new List<CatalogPlaylist>());

    public override Task PlayPlaylistAsync(CatalogPlaylist playlist)
    {
        if (Tab is { } t) _provider.OpenUrl(t, playlist.Id);
        return Task.CompletedTask;
    }

    public override Task<IReadOnlyList<CatalogTrack>> SearchAsync(string query)
    {
        if (Tab is { } t) _ = _provider.SearchInTab(t, query);
        return Task.FromResult(NoTracks);
    }

    public override Task<CatalogQueue> GetQueueAsync()
    {
        var q = Tab?.Queue ?? new();
        return Task.FromResult(new CatalogQueue(
            q.Select((x, i) => new CatalogTrack($"q{i}", x.Title, x.Artist, "", TimeSpan.Zero, null)).ToList(), -1, Editable: false));
    }

    public override Task<bool?> IsCurrentLikedAsync() => Task.FromResult(Tab?.Liked);
    public override Task SetCurrentLikedAsync(bool liked) => _provider.SetLikedAsync(liked);
}
