using System.Net;
using System.Text.Json;
using Cueflow.Core;
using Cueflow.Media.Catalog;

namespace Cueflow.Integrations.Spotify;

/// <summary>
/// Spotify through the Web API: playlists, liked songs, search, artist albums, queue and like.
/// Playback control needs Spotify Premium and a running Spotify client; when there is no active
/// device, the desktop app is started minimized in the background. Without Premium, the track /
/// playlist URI is handed to the desktop app instead (it starts playing it without coming forward).
/// </summary>
internal sealed class SpotifyCatalog : CatalogBase
{
    private readonly SpotifyAuth _auth;
    private readonly SpotifyApi _api;

    public SpotifyCatalog(SpotifyAuth auth)
    {
        _auth = auth;
        _api = new SpotifyApi(auth);
    }

    public SpotifyAuth Auth => _auth;

    public override string Id => "spotify";
    public override string DisplayName => "Spotify";
    public override bool IsAvailable => _auth.IsConnected;
    public override bool SupportsAlbums => true;
    public override bool SupportsLike => true;

    /// <summary>Raised when playback needs something only the user can fix (Premium, app missing).</summary>
    public event Action<string>? Notice;

    // ---------- lists ----------

    public override async Task<IReadOnlyList<CatalogPlaylist>> GetPlaylistsAsync()
    {
        var result = new List<CatalogPlaylist>();
        await foreach (var item in PagesAsync("me/playlists?limit=50", 400))
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            result.Add(new CatalogPlaylist(
                Str(item, "uri") ?? "", Str(item, "name") ?? "", Image(item), Str(item, "id")));
        }
        return result;
    }

    public override async Task<IReadOnlyList<CatalogTrack>> GetPlaylistTracksAsync(CatalogPlaylist playlist)
    {
        var result = new List<CatalogTrack>();
        if (playlist.Payload is not string id) return result;
        await foreach (var item in PagesAsync($"playlists/{id}/tracks?limit=100&additional_types=track", 2000))
            if (item.TryGetProperty("track", out var t) && ToTrack(t) is { } track) result.Add(track);
        return result;
    }

    public override async Task PlayPlaylistAsync(CatalogPlaylist playlist) =>
        await PlayContextAsync(playlist.Id, null);

    public override async Task<IReadOnlyList<CatalogTrack>> GetLikedAsync()
    {
        var result = new List<CatalogTrack>();
        await foreach (var item in PagesAsync("me/tracks?limit=50", 1000))
            if (item.TryGetProperty("track", out var t) && ToTrack(t) is { } track) result.Add(track);
        return result;
    }

    public override async Task<IReadOnlyList<CatalogTrack>> SearchAsync(string query)
    {
        using var doc = await _api.GetAsync($"search?type=track&limit=50&q={Uri.EscapeDataString(query)}");
        var result = new List<CatalogTrack>();
        if (doc is not null && doc.RootElement.TryGetProperty("tracks", out var tracks) && tracks.TryGetProperty("items", out var items))
            foreach (var t in items.EnumerateArray())
                if (ToTrack(t) is { } track) result.Add(track);
        return result;
    }

    /// <summary>Albums of the artist of the current track when <paramref name="artist"/> is null.</summary>
    public override async Task<IReadOnlyList<CatalogAlbum>> GetAlbumsAsync(string? artist)
    {
        string? artistId = null;
        if (artist is null)
        {
            using var now = await _api.GetAsync("me/player/currently-playing");
            if (now?.RootElement.TryGetProperty("item", out var item) == true &&
                item.TryGetProperty("artists", out var arts) && arts.GetArrayLength() > 0)
                artistId = Str(arts[0], "id");
        }
        else
        {
            using var found = await _api.GetAsync($"search?type=artist&limit=1&q={Uri.EscapeDataString(artist)}");
            if (found?.RootElement.TryGetProperty("artists", out var a) == true &&
                a.TryGetProperty("items", out var items) && items.GetArrayLength() > 0)
                artistId = Str(items[0], "id");
        }
        if (artistId is null) return Array.Empty<CatalogAlbum>();

        var result = new List<CatalogAlbum>();
        await foreach (var al in PagesAsync($"artists/{artistId}/albums?include_groups=album,single&limit=50", 200))
            result.Add(new CatalogAlbum(Str(al, "uri") ?? "", Str(al, "name") ?? "", Artists(al), Image(al), Str(al, "id")));
        return result;
    }

    public override async Task<IReadOnlyList<CatalogTrack>> GetAlbumTracksAsync(CatalogAlbum album)
    {
        var result = new List<CatalogTrack>();
        if (album.Payload is not string id) return result;
        await foreach (var t in PagesAsync($"albums/{id}/tracks?limit=50", 300))
            if (ToTrack(t, album) is { } track) result.Add(track);
        return result;
    }

    // ---------- playback ----------

    public override async Task PlayAsync(IReadOnlyList<CatalogTrack> tracks, int index, object? context = null)
    {
        if (tracks.Count == 0) return;
        index = Math.Clamp(index, 0, tracks.Count - 1);
        // A playlist / album context keeps Spotify's own "next" in that list; otherwise a window of URIs.
        if (context is CatalogPlaylist p) { await PlayContextAsync(p.Id, tracks[index].Id); return; }
        if (context is CatalogAlbum a) { await PlayContextAsync(a.Id, tracks[index].Id); return; }

        int start = Math.Max(0, index - 100);
        var uris = tracks.Skip(start).Take(300).Select(t => t.Id).ToArray();
        await PlayBodyAsync(new { uris, offset = new { position = index - start } }, tracks[index].Id);
    }

    public override async Task PlayNextAsync(CatalogTrack track) => await AddToQueueAsync(track);

    public override async Task AddToQueueAsync(CatalogTrack track)
    {
        await _api.PostAsync($"me/player/queue?uri={Uri.EscapeDataString(track.Id)}");
        ReportPlaybackError();
    }

    public override async Task<CatalogQueue> GetQueueAsync()
    {
        using var doc = await _api.GetAsync("me/player/queue");
        var list = new List<CatalogTrack>();
        if (doc is null) return new CatalogQueue(list, -1, false);
        var root = doc.RootElement;
        int current = -1;
        if (root.TryGetProperty("currently_playing", out var cur) && ToTrack(cur) is { } c) { list.Add(c); current = 0; }
        if (root.TryGetProperty("queue", out var q))
            foreach (var t in q.EnumerateArray())
                if (ToTrack(t) is { } track) list.Add(track);
        return new CatalogQueue(list, current, Editable: false);
    }

    /// <summary>Starts a single track by URI with no context so Spotify does not continue a playlist/album.</summary>
    public Task<bool> PlayTrackAsync(string trackUri) =>
        PlayBodyAsync(new { uris = new[] { trackUri } }, trackUri);

    /// <summary>Pauses Spotify playback via the Web API (used when taking over after an unwanted autoplay).</summary>
    public async Task PauseAsync()
    {
        if (!_auth.IsConnected) return;
        using var _ = await _api.PutAsync("me/player/pause");
    }

    private Task PlayContextAsync(string contextUri, string? trackUri) =>
        PlayBodyAsync(trackUri is null
            ? new { context_uri = contextUri }
            : new { context_uri = contextUri, offset = new { uri = trackUri } }, trackUri ?? contextUri);

    private async Task<bool> PlayBodyAsync(object body, string fallbackUri)
    {
        using var first = await _api.PutAsync("me/player/play", body);
        if (first is not null) return true;

        if (_api.LastError == HttpStatusCode.NotFound)
        {
            // No active device: start the desktop client in the background and target it.
            var device = await WakeDeviceAsync();
            if (device is not null)
            {
                using var second = await _api.PutAsync($"me/player/play?device_id={Uri.EscapeDataString(device)}", body);
                if (second is not null) return true;
            }
        }

        if (_api.LastError == HttpStatusCode.Forbidden || _api.LastError == HttpStatusCode.NotFound)
        {
            // Free account (or still no device): let the desktop app open the URI itself.
            if (AppLauncher.IsInstalled(AppLauncher.Spotify))
            {
                AppLauncher.OpenUri(fallbackUri, AppLauncher.Spotify);
                return true;
            }
            Notice?.Invoke(Loc.T("spotify.needApp"));
            AppLauncher.OpenStorePage(AppLauncher.Spotify);
            return false;
        }
        ReportPlaybackError();
        return false;
    }

    private async Task<string?> WakeDeviceAsync()
    {
        if (!AppLauncher.IsRunning(AppLauncher.Spotify) && !AppLauncher.Launch(AppLauncher.Spotify)) return null;
        for (int i = 0; i < 20; i++)
        {
            using var doc = await _api.GetAsync("me/player/devices");
            if (doc?.RootElement.TryGetProperty("devices", out var devices) == true)
            {
                var host = Environment.MachineName;
                string? any = null;
                foreach (var d in devices.EnumerateArray())
                {
                    var id = Str(d, "id");
                    if (id is null || d.TryGetProperty("is_restricted", out var r) && r.GetBoolean()) continue;
                    any ??= id;
                    if (string.Equals(Str(d, "name"), host, StringComparison.OrdinalIgnoreCase)) return id;
                }
                if (any is not null) return any;
            }
            await Task.Delay(500);
        }
        return null;
    }

    private void ReportPlaybackError()
    {
        if (_api.LastError == HttpStatusCode.Forbidden) Notice?.Invoke(Loc.T("spotify.needPremium"));
    }

    // ---------- likes ----------

    public override async Task<bool?> IsCurrentLikedAsync()
    {
        var id = await CurrentTrackIdAsync();
        return id is null ? null : await ContainsAsync(id);
    }

    public override async Task SetCurrentLikedAsync(bool liked)
    {
        if (await CurrentTrackIdAsync() is { } id) await SetLikedIdAsync(id, liked);
    }

    public override async Task<bool> IsLikedAsync(CatalogTrack track) =>
        IdOf(track.Id) is { } id && await ContainsAsync(id) == true;

    public override async Task SetLikedAsync(CatalogTrack track, bool liked)
    {
        if (IdOf(track.Id) is { } id) await SetLikedIdAsync(id, liked);
    }

    private async Task<string?> CurrentTrackIdAsync()
    {
        using var doc = await _api.GetAsync("me/player/currently-playing");
        return doc?.RootElement.TryGetProperty("item", out var item) == true && item.ValueKind == JsonValueKind.Object
            ? Str(item, "id") : null;
    }

    private async Task<bool?> ContainsAsync(string id)
    {
        using var doc = await _api.GetAsync($"me/tracks/contains?ids={id}");
        return doc?.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() > 0
            ? doc.RootElement[0].GetBoolean() : null;
    }

    private async Task SetLikedIdAsync(string id, bool liked)
    {
        using var _ = liked
            ? await _api.PutAsync($"me/tracks?ids={id}")
            : await _api.DeleteAsync($"me/tracks?ids={id}");
    }

    // ---------- helpers ----------

    private async IAsyncEnumerable<JsonElement> PagesAsync(string path, int max)
    {
        int count = 0;
        string? next = path;
        while (next is not null && count < max)
        {
            using var doc = await _api.GetAsync(next);
            if (doc is null) yield break;
            var root = doc.RootElement;
            if (!root.TryGetProperty("items", out var items)) yield break;
            foreach (var item in items.EnumerateArray())
            {
                count++;
                yield return item.Clone();
            }
            next = root.TryGetProperty("next", out var n) && n.ValueKind == JsonValueKind.String
                ? n.GetString()!.Replace("https://api.spotify.com/v1/", "")
                : null;
        }
    }

    private static CatalogTrack? ToTrack(JsonElement t, CatalogAlbum? album = null)
    {
        if (t.ValueKind != JsonValueKind.Object || Str(t, "uri") is not { } uri || uri.StartsWith("spotify:local:")) return null;
        string albumName = album?.Title ?? "";
        string? image = album?.Image;
        if (t.TryGetProperty("album", out var al))
        {
            albumName = Str(al, "name") ?? albumName;
            image = Image(al) ?? image;
        }
        var ms = t.TryGetProperty("duration_ms", out var d) ? d.GetInt64() : 0;
        bool isExplicit = t.TryGetProperty("explicit", out var ex) && ex.ValueKind == JsonValueKind.True;
        return new CatalogTrack(uri, Str(t, "name") ?? "", Artists(t), albumName, TimeSpan.FromMilliseconds(ms), image, Explicit: isExplicit);
    }

    private static string? IdOf(string uri) =>
        uri.StartsWith("spotify:track:") ? uri["spotify:track:".Length..] : null;

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string Artists(JsonElement e) =>
        e.TryGetProperty("artists", out var a) && a.ValueKind == JsonValueKind.Array
            ? string.Join(", ", a.EnumerateArray().Select(x => Str(x, "name")).Where(x => x is not null))
            : "";

    /// <summary>Smallest image ≥ 200 px (Spotify lists them largest first).</summary>
    private static string? Image(JsonElement e)
    {
        if (!e.TryGetProperty("images", out var imgs) || imgs.ValueKind != JsonValueKind.Array) return null;
        string? pick = null;
        foreach (var img in imgs.EnumerateArray())
        {
            var w = img.TryGetProperty("width", out var wv) && wv.ValueKind == JsonValueKind.Number ? wv.GetInt32() : 0;
            if (pick is null || w >= 200) pick = Str(img, "url");
        }
        return pick;
    }
}
