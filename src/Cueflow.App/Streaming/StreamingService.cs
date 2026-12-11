namespace Cueflow.Streaming;

/// <summary>
/// A music service whose official web player Cueflow can host in a hidden WebView2.
/// <see cref="Id"/> matches the page script's site id.
/// </summary>
internal sealed record StreamingService(
    string Id,
    string Name,
    string Home,
    // Cookie domain fragments that belong to the service's sign-in (cleared on sign-out).
    string[] CookieDomains,
    // Cookie names (or "prefix*") whose presence means the owner is signed in.
    string[] AuthCookies,
    // Full tracks are protected (Widevine): they play only if WebView2 offers that key system.
    bool UsesDrm,
    // Some music plays without an account (previews or free listening).
    bool PlaysSignedOut,
    Func<string, string> SearchUrl)
{
    public string SourceId => "webplayer:" + Id;

    public bool IsAuthCookie(string name, string domain) =>
        CookieDomains.Any(d => domain.Contains(d, StringComparison.OrdinalIgnoreCase)) &&
        AuthCookies.Any(a => a.EndsWith('*') ? name.StartsWith(a[..^1], StringComparison.Ordinal) : name == a);

    public bool OwnsCookie(string domain) => CookieDomains.Any(d => domain.Contains(d, StringComparison.OrdinalIgnoreCase));

    public static readonly IReadOnlyList<StreamingService> All = new StreamingService[]
    {
        new("spotifyweb", "Spotify", "https://open.spotify.com/",
            new[] { "spotify.com" }, new[] { "sp_dc" }, UsesDrm: true, PlaysSignedOut: false,
            q => $"https://open.spotify.com/search/{Uri.EscapeDataString(q)}"),
        new("ytmusic", "YouTube Music", "https://music.youtube.com/",
            new[] { "youtube.com", "google.com" }, new[] { "SAPISID", "__Secure-3PSID" }, UsesDrm: false, PlaysSignedOut: true,
            q => $"https://music.youtube.com/search?q={Uri.EscapeDataString(q)}"),
        new("soundcloud", "SoundCloud", "https://soundcloud.com/discover",
            new[] { "soundcloud.com" }, new[] { "oauth_token" }, UsesDrm: false, PlaysSignedOut: true,
            q => $"https://soundcloud.com/search/sounds?q={Uri.EscapeDataString(q)}"),
        new("applemusic", "Apple Music", "https://music.apple.com/",
            new[] { "apple.com" }, new[] { "media-user-token" }, UsesDrm: true, PlaysSignedOut: true,
            q => $"https://music.apple.com/search?term={Uri.EscapeDataString(q)}"),
        new("amazon", "Amazon Music", "https://music.amazon.com/",
            new[] { "amazon." }, new[] { "at-main", "sess-at-main", "at-acb*", "sess-at-acb*" }, UsesDrm: true, PlaysSignedOut: false,
            q => $"https://music.amazon.com/search/{Uri.EscapeDataString(q)}"),
        new("deezer", "Deezer", "https://www.deezer.com/",
            new[] { "deezer.com" }, new[] { "arl" }, UsesDrm: false, PlaysSignedOut: false,
            q => $"https://www.deezer.com/search/{Uri.EscapeDataString(q)}"),
    };

    public static StreamingService? Find(string id) =>
        All.FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase) ||
                                s.Name.Replace(" ", "").Equals(id.Replace(" ", ""), StringComparison.OrdinalIgnoreCase) ||
                                (id.Equals("spotify", StringComparison.OrdinalIgnoreCase) && s.Id == "spotifyweb") ||
                                (id.Equals("youtube", StringComparison.OrdinalIgnoreCase) && s.Id == "ytmusic") ||
                                (id.Equals("apple", StringComparison.OrdinalIgnoreCase) && s.Id == "applemusic"));
}
