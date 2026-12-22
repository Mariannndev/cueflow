using Cueflow.Core;
using Cueflow.Streaming;

namespace Cueflow.Media.Catalog;

/// <summary>Where a track in a mixed list comes from, and the service's own track object.</summary>
internal sealed record SourcedTrack(string Source, CatalogTrack Original)
{
    public const string Local = "local", Spotify = "spotify", SoundCloud = "soundcloud", YouTubeMusic = "ytmusic";

    public static string Label(string source) => source switch
    {
        Spotify => "Spotify",
        SoundCloud => "SoundCloud",
        YouTubeMusic => "YouTube Music",
        _ => Loc.T("source.local"),
    };

    /// <summary>The web player that plays this source; null for local files.</summary>
    public static StreamingService? ServiceOf(string source) => source == Local ? null : StreamingService.Find(source);

    /// <summary>Which source an active media session belongs to ("other:…" for apps Cueflow has no library for).</summary>
    public static string? FromSession(string? activeSourceId)
    {
        if (string.IsNullOrEmpty(activeSourceId)) return null;
        if (activeSourceId == Media.Local.LocalFileProvider.SourceId) return Local;
        if (CatalogHub.IsSpotifySource(activeSourceId)) return Spotify;
        foreach (var s in new[] { SoundCloud, YouTubeMusic })
            if (activeSourceId.Equals("webplayer:" + s, StringComparison.OrdinalIgnoreCase)) return s;
        return "other:" + activeSourceId;
    }
}

/// <summary>One search over every service at once: your files and each service the owner is signed in to.</summary>
internal sealed class UnifiedSearch
{
    private readonly LocalCatalog _local;
    private readonly WebLibrary _library;

    public UnifiedSearch(LocalCatalog local, WebLibrary library)
    {
        _local = local;
        _library = library;
    }

    /// <summary>
    /// Each service answers in its own time; <paramref name="found"/> gets the list so far as it grows, and "true" with the
    /// last one. With <paramref name="now"/> the owner waits for it: it does not stand behind lists that are being read.
    /// </summary>
    public async Task SearchAsync(string query, Action<IReadOnlyList<SourcedTrack>, bool> found, bool now = false, CancellationToken cancel = default)
    {
        var parts = new Dictionary<string, IReadOnlyList<SourcedTrack>>();
        // The host already keeps who is signed in in memory: no cookie read per search.
        var sources = WebLibrary.Sources.Where(s => SourcedTrack.ServiceOf(s) is not { } svc || _library.Host.IsConnected(svc)).ToList();
        int left = 1 + sources.Count;

        void Tell(string source, IReadOnlyList<SourcedTrack> rows)
        {
            if (cancel.IsCancellationRequested) return;
            parts[source] = rows;
            found(Merge(parts), false);
        }

        async Task One(string source, Func<Task<IReadOnlyList<SourcedTrack>>> search)
        {
            IReadOnlyList<SourcedTrack> result = Array.Empty<SourcedTrack>();
            try { result = await search(); }
            catch (Exception ex) { Log.Warn($"Search in {source} failed: {ex.Message}"); }
            parts[source] = result;
            left--;
            if (!cancel.IsCancellationRequested && (result.Count > 0 || left == 0)) found(Merge(parts), left == 0);
        }

        var tasks = new List<Task>
        {
            One(SourcedTrack.Local, async () => (await _local.SearchAsync(query)).Take(10).Select(t => new SourcedTrack(SourcedTrack.Local, t)).ToList()),
        };
        tasks.AddRange(sources.Select(s => One(s, async () =>
            SourcedTrack.ServiceOf(s) is not null || await _library.IsSignedInAsync(s) == true
                ? await _library.SearchAsync(s, query, rows => Tell(s, rows), now, cancel)
                : Array.Empty<SourcedTrack>())));
        await Task.WhenAll(tasks);
    }

    /// <summary>Your files first, then the services in turn, so the best hits of each sit near the top.</summary>
    private static List<SourcedTrack> Merge(Dictionary<string, IReadOnlyList<SourcedTrack>> parts)
    {
        var result = parts.GetValueOrDefault(SourcedTrack.Local)?.ToList() ?? new List<SourcedTrack>();
        var services = WebLibrary.Sources.Select(s => parts.GetValueOrDefault(s) ?? Array.Empty<SourcedTrack>()).ToList();
        for (int i = 0; i < services.Max(s => s.Count); i++)
            result.AddRange(services.Where(s => i < s.Count).Select(s => s[i]));
        return result;
    }
}
