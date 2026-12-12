using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using Cueflow.Core;
using Cueflow.Media.Catalog;

namespace Cueflow.Stage;

/// <summary>A track's link pasted into the search: it becomes the one result, ready to play or add.
/// The name and cover come from the services' own public oEmbed answers (Spotify: its page's tags).</summary>
internal sealed partial class StageController
{
    private static readonly HttpClient LinkHttp = new() { Timeout = TimeSpan.FromSeconds(8) };

    private static readonly Regex SpotifyLink = new(@"^https://open\.spotify\.com/(?:intl-[a-z-]+/)?track/([A-Za-z0-9]{22})", RegexOptions.IgnoreCase);
    private static readonly Regex YouTubeLink = new(@"^https://(?:music\.|www\.|m\.)?youtube\.com/watch\?(?:.*&)?v=([\w-]{11})|^https://youtu\.be/([\w-]{11})", RegexOptions.IgnoreCase);
    private static readonly Regex SoundCloudLink = new(@"^https://(?:www\.|m\.)?soundcloud\.com/([\w-]+/[\w-]+)/?(?:[?#].*)?$", RegexOptions.IgnoreCase);

    /// <summary>The track behind a link, or null when the text is no track link (or the service does not answer).</summary>
    private static async Task<SourcedTrack?> LinkTrackAsync(string text)
    {
        var url = text.Trim();
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.Contains(' ')) return null;
        try
        {
            if (SpotifyLink.Match(url) is { Success: true } s)
            {
                var id = s.Groups[1].Value;
                var page = await LinkHttp.GetStringAsync("https://open.spotify.com/track/" + id);
                string? Meta(string name) => Regex.Match(page, $@"<meta[^>]+(?:property|name)=""{name}""[^>]+content=""([^""]*)""") is { Success: true } m
                    ? System.Net.WebUtility.HtmlDecode(m.Groups[1].Value) : null;
                var title = Meta("og:title");
                if (string.IsNullOrWhiteSpace(title)) return null;
                var artist = Meta("og:description")?.Split(" · ")[0] ?? "";
                return new SourcedTrack(SourcedTrack.Spotify, new CatalogTrack("spotify:track:" + id, title, artist, "", TimeSpan.Zero, Meta("og:image")));
            }
            if (YouTubeLink.Match(url) is { Success: true } y)
            {
                var id = y.Groups[1].Success ? y.Groups[1].Value : y.Groups[2].Value;
                var o = await OEmbedAsync("https://www.youtube.com/oembed?format=json&url=" + Uri.EscapeDataString("https://www.youtube.com/watch?v=" + id));
                if (o is not { } j || Str(j, "title") is not { } title) return null;
                var artist = Regex.Replace(Str(j, "author_name") ?? "", @"\s*-\s*Topic$", "");
                if (artist.Length > 0 && title.StartsWith(artist + " - ", StringComparison.OrdinalIgnoreCase)) title = title[(artist.Length + 3)..];
                return new SourcedTrack(SourcedTrack.YouTubeMusic, new CatalogTrack("https://music.youtube.com/watch?v=" + id, title, artist, "", TimeSpan.Zero,
                    $"https://i.ytimg.com/vi/{id}/hqdefault.jpg"));
            }
            if (SoundCloudLink.Match(url) is { Success: true } c && !c.Groups[1].Value.StartsWith("you/", StringComparison.OrdinalIgnoreCase))
            {
                var page = "https://soundcloud.com/" + c.Groups[1].Value;
                var o = await OEmbedAsync("https://soundcloud.com/oembed?format=json&url=" + Uri.EscapeDataString(page));
                if (o is not { } j || Str(j, "title") is not { } full) return null;
                var artist = Str(j, "author_name") ?? "";
                var title = artist.Length > 0 && full.EndsWith(" by " + artist, StringComparison.Ordinal) ? full[..^(" by " + artist).Length] : full;
                return new SourcedTrack(SourcedTrack.SoundCloud, new CatalogTrack(page, title, artist, "", TimeSpan.Zero, Str(j, "thumbnail_url")));
            }
        }
        catch (Exception ex) { Log.Info($"Link not read: {ex.GetType().Name}"); }
        return null;
    }

    private static async Task<JsonElement?> OEmbedAsync(string url)
    {
        using var r = await LinkHttp.GetAsync(url);
        if (!r.IsSuccessStatusCode) return null;
        return JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.Clone();
    }

    private static string? Str(JsonElement j, string name) =>
        j.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;
}
