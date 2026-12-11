using Cueflow.Integrations.Spotify;
using Cueflow.Media.Local;

namespace Cueflow.Media.Catalog;

/// <summary>
/// Picks the catalogue that matches what is playing: local files → the library; a browser tab → that
/// service through the extension; Spotify desktop (via SMTC) → the Spotify Web API when connected.
/// Anything else falls back to the local library, so the player always has something to browse.
/// </summary>
internal sealed class CatalogHub
{
    private readonly MediaHub _media;

    public CatalogHub(MediaHub media, LocalCatalog local, BrowserCatalog browser, SpotifyCatalog spotify)
    {
        _media = media;
        Local = local;
        Browser = browser;
        Spotify = spotify;
        Library = new Streaming.WebLibrary(media.Web!.Host);
        Search = new UnifiedSearch(local, Library);
    }

    /// <summary>The owner's playlists, liked tracks and artists in the streaming services.</summary>
    public Streaming.WebLibrary Library { get; }

    /// <summary>Search across every service at once.</summary>
    public UnifiedSearch Search { get; }

    public LocalCatalog Local { get; }
    public BrowserCatalog Browser { get; }
    public SpotifyCatalog Spotify { get; }

    public IMusicCatalog Current
    {
        get
        {
            var provider = _media.ActiveProvider;
            if (provider is LocalFileProvider) return Local;
            if (provider is Browser.BrowserMediaProvider && Browser.IsAvailable) return Browser;
            if (IsSpotifySource(_media.ActiveSourceId) && Spotify.IsAvailable) return Spotify;
            return Local;
        }
    }

    /// <summary>The active source is the Spotify desktop app but the Web API is not connected yet.</summary>
    public bool SpotifyNeedsConnect => IsSpotifySource(_media.ActiveSourceId) && !Spotify.IsAvailable;

    public static bool IsSpotifySource(string? sourceId) =>
        sourceId is not null && sourceId.Contains("spotify", StringComparison.OrdinalIgnoreCase) && !sourceId.StartsWith("browser:");
}
