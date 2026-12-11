using Cueflow.Core;
using Cueflow.Media.Local;

namespace Cueflow.Media.Catalog;

/// <summary>Local files: albums, tracks, liked (stored in config), search and an editable queue.</summary>
internal sealed class LocalCatalog : CatalogBase
{
    private readonly LocalFileProvider _player;
    private readonly ConfigStore _config;

    public LocalCatalog(LocalFileProvider player, ConfigStore config)
    {
        _player = player;
        _config = config;
    }

    public override string Id => LocalFileProvider.SourceId;
    public override string DisplayName => Loc.T("player.localFiles");
    public override bool SupportsAlbums => true;
    public override bool SupportsLike => true;

    private LocalLibrary Library => _player.Library;

    public static CatalogTrack ToCatalog(LocalTrack t) =>
        new(t.Path, t.Title, t.Artist, t.Album, t.Duration, ImageCache.FileRef(t.Path), t);

    public IReadOnlyList<CatalogTrack> AllTracks => Library.Tracks.Select(ToCatalog).ToList();

    public override Task<IReadOnlyList<CatalogAlbum>> GetAlbumsAsync(string? artist) =>
        Task.FromResult<IReadOnlyList<CatalogAlbum>>(Library.Albums
            .Where(a => artist is null || string.Equals(a.Artist, artist, StringComparison.CurrentCultureIgnoreCase))
            .Select(a => new CatalogAlbum(a.Key, a.Title, a.Artist, ImageCache.FileRef(a.CoverSourcePath), a))
            .ToList());

    public override Task<IReadOnlyList<CatalogTrack>> GetAlbumTracksAsync(CatalogAlbum album)
    {
        var a = album.Payload as LocalAlbum ?? Library.Albums.FirstOrDefault(x => x.Key == album.Id);
        return Task.FromResult<IReadOnlyList<CatalogTrack>>(a?.Tracks.Select(ToCatalog).ToList() ?? (IReadOnlyList<CatalogTrack>)NoTracks);
    }

    public override Task<IReadOnlyList<CatalogTrack>> SearchAsync(string q) =>
        Task.FromResult<IReadOnlyList<CatalogTrack>>(Library.Tracks.Where(t =>
                t.Title.Contains(q, StringComparison.CurrentCultureIgnoreCase) ||
                t.Artist.Contains(q, StringComparison.CurrentCultureIgnoreCase) ||
                t.Album.Contains(q, StringComparison.CurrentCultureIgnoreCase))
            .Take(500).Select(ToCatalog).ToList());

    public override Task<IReadOnlyList<CatalogTrack>> GetLikedAsync()
    {
        var set = new HashSet<string>(_config.Current.Player.Liked, StringComparer.OrdinalIgnoreCase);
        return Task.FromResult<IReadOnlyList<CatalogTrack>>(Library.Tracks.Where(t => set.Contains(t.Path)).Select(ToCatalog).ToList());
    }

    public override Task PlayAsync(IReadOnlyList<CatalogTrack> tracks, int index, object? context = null)
    {
        var list = tracks.Select(t => t.Payload).OfType<LocalTrack>().ToList();
        if (list.Count > 0) _player.PlayList(list, Math.Clamp(index, 0, list.Count - 1));
        return Task.CompletedTask;
    }

    public override Task PlayNextAsync(CatalogTrack track)
    {
        if (track.Payload is LocalTrack t) _player.PlayNext(t);
        return Task.CompletedTask;
    }

    public override Task AddToQueueAsync(CatalogTrack track)
    {
        if (track.Payload is LocalTrack t) _player.AddToQueue(t);
        return Task.CompletedTask;
    }

    public override Task<CatalogQueue> GetQueueAsync() =>
        Task.FromResult(new CatalogQueue(_player.Queue.Select(ToCatalog).ToList(), _player.QueueIndex, Editable: true));

    public override Task<bool?> IsCurrentLikedAsync() =>
        Task.FromResult<bool?>(_player.Current is { } t ? IsLiked(t.Path) : null);

    public override Task SetCurrentLikedAsync(bool liked)
    {
        if (_player.Current is { } t) SetLiked(t.Path, liked);
        return Task.CompletedTask;
    }

    public override Task<bool> IsLikedAsync(CatalogTrack track) => Task.FromResult(IsLiked(track.Id));

    public override Task SetLikedAsync(CatalogTrack track, bool liked)
    {
        SetLiked(track.Id, liked);
        return Task.CompletedTask;
    }

    private bool IsLiked(string path) => _config.Current.Player.Liked.Contains(path, StringComparer.OrdinalIgnoreCase);

    private void SetLiked(string path, bool liked)
    {
        var list = _config.Current.Player.Liked;
        list.RemoveAll(p => p.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (liked) list.Add(path);
        _config.Save();
    }
}
