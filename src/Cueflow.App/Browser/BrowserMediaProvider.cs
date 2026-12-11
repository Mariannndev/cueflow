using System.Text.Json.Nodes;
using Cueflow.Core;
using Cueflow.Media;

namespace Cueflow.Browser;

/// <summary>A music tab reported by the Cueflow Connector extension.</summary>
internal sealed class BrowserTab
{
    public required BridgeConnection Connection { get; init; }
    public required int TabId { get; init; }
    public string Site = "";
    public string SiteName = "";
    public string Url = "";
    public string Title = "", Artist = "", Album = "", Artwork = "";
    public double Position, Duration;
    public DateTimeOffset Stamp = DateTimeOffset.Now;
    public bool Playing;
    public bool? Liked;
    public bool CanLike;
    public bool Closed;                       // tab closed: still resumable from the extension's memory
    public DateTimeOffset StartedAt;
    public List<(string Title, string Url)> Playlists = new();
    public List<(string Title, string Artist)> Queue = new();
    public byte[]? Cover;
    public string? CoverUrl;

    public string Id => $"browser:{Connection.Id}:{TabId}";
    public string DisplayName => $"{SiteName} · {Connection.Browser}";
}

/// <summary>
/// Media provider for browser music services (YouTube Music, SoundCloud, Amazon Music, Apple Music Web,
/// Spotify Web) through the extension. Every command goes to the tab in the background; nothing is focused.
/// </summary>
internal sealed class BrowserMediaProvider : IMediaProvider
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };

    private readonly BridgeServer _server;
    private readonly Dictionary<string, BrowserTab> _tabs = new();
    private readonly Dictionary<string, byte[]?> _artCache = new();
    private BrowserTab? _active;

    public BrowserMediaProvider(BridgeServer server)
    {
        _server = server;
        _server.Message += OnMessage;
        _server.Disconnected += OnDisconnected;
    }

    public string Name => "Browser";
    public BrowserTab? ActiveTab => _active;
    public IEnumerable<BrowserTab> Tabs => _tabs.Values;

    public TrackInfo? Track => _active is { Title.Length: > 0 } t
        ? new TrackInfo(t.Title, t.Artist, t.Album, t.Cover, t.Id)
        : null;

    public PlayState State => _active is null ? PlayState.Stopped : _active.Playing ? PlayState.Playing : PlayState.Paused;
    public TimeSpan Duration => TimeSpan.FromSeconds(_active?.Duration ?? 0);

    public TimeSpan Position
    {
        get
        {
            if (_active is null) return TimeSpan.Zero;
            double p = _active.Position + (_active.Playing ? (DateTimeOffset.Now - _active.Stamp).TotalSeconds : 0);
            if (_active.Duration > 0) p = Math.Min(p, _active.Duration);
            return TimeSpan.FromSeconds(p);
        }
    }

    public IReadOnlyList<MediaSourceInfo> Sources => _tabs.Values
        .Where(t => !t.Closed || t == _active)
        .Select(t => new MediaSourceInfo(t.Id, t.DisplayName, t.Playing ? PlayState.Playing : PlayState.Paused, true))
        .ToList();

    public string? ActiveSourceId => _active?.Id;

    private string? _pinned;
    public string? PinnedSourceId
    {
        get => _pinned;
        set { _pinned = value; Choose(); Changed?.Invoke(this, EventArgs.Empty); }
    }

    /// <summary>SMTC app-id fragments of browsers whose music the extension already reports (to avoid duplicates).</summary>
    public IReadOnlyCollection<string> CoveredSmtcIds => _tabs.Values
        .Where(t => !t.Closed)
        .Select(t => t.Connection.Browser switch
        {
            "Edge" => "msedge",
            "Brave" => "brave",
            "Opera" => "opera",
            "Vivaldi" => "vivaldi",
            "Chromium" => "chromium",
            _ => "chrome",
        })
        .ToHashSet();

    public event EventHandler? Changed;
#pragma warning disable CS0067 // the hub reports cross-provider conflicts
    public event EventHandler<(MediaSourceInfo A, MediaSourceInfo B)>? SourceConflict;
#pragma warning restore CS0067

    /// <summary>Raw synced-lyrics payload captured from a service (Amazon Music), for the lyrics engine.</summary>
    public event Action<BrowserTab, JsonNode>? LyricsCaptured;

    public Task InitializeAsync() => Task.CompletedTask;

    // ---------- messages ----------

    private void OnMessage(BridgeConnection conn, JsonObject m)
    {
        var type = Str(m, "type");
        int tabId = m["tabId"] is JsonValue tv && tv.TryGetValue<int>(out var id) ? id : -1;
        var key = $"browser:{conn.Id}:{tabId}";

        switch (type)
        {
            case "state":
            {
                if (!_tabs.TryGetValue(key, out var t))
                    _tabs[key] = t = new BrowserTab { Connection = conn, TabId = tabId };
                bool wasPlaying = t.Playing;
                t.Closed = false;
                t.Site = Str(m, "site");
                t.SiteName = Str(m, "siteName");
                t.Url = Str(m, "url");
                t.Title = Str(m, "title");
                t.Artist = Str(m, "artist");
                t.Album = Str(m, "album");
                t.Artwork = Str(m, "artwork");
                t.Position = Num(m, "position");
                t.Duration = Num(m, "duration");
                t.Stamp = DateTimeOffset.Now;
                t.Playing = m["playing"] is JsonValue pv && pv.TryGetValue<bool>(out var playing) && playing;
                t.Liked = m["liked"] is JsonValue lv && lv.TryGetValue<bool>(out var liked) ? liked : null;
                t.CanLike = m["canLike"] is JsonValue cv && cv.TryGetValue<bool>(out var canLike) && canLike;
                if (t.Playing && !wasPlaying) t.StartedAt = DateTimeOffset.Now;
                if (t.Artwork != t.CoverUrl) _ = LoadCover(t);
                Choose();
                Changed?.Invoke(this, EventArgs.Empty);
                break;
            }
            case "lists" when _tabs.TryGetValue(key, out var t):
                t.Playlists = (m["playlists"] as JsonArray ?? new JsonArray())
                    .OfType<JsonObject>().Select(p => (Str(p, "title"), Str(p, "url"))).Where(p => p.Item2.Length > 0).ToList();
                t.Queue = (m["queue"] as JsonArray ?? new JsonArray())
                    .OfType<JsonObject>().Select(q => (Str(q, "title"), Str(q, "artist"))).ToList();
                Changed?.Invoke(this, EventArgs.Empty);
                break;
            case "lyrics" when _tabs.TryGetValue(key, out var t) && m["payload"] is JsonNode payload:
                LyricsCaptured?.Invoke(t, payload);
                break;
            case "closed" when _tabs.TryGetValue(key, out var t):
                if (t == _active)
                {
                    // Keep the closed tab as the active source: Play reopens the last track in the background.
                    t.Closed = true;
                    t.Playing = false;
                }
                else _tabs.Remove(key);
                Choose();
                Changed?.Invoke(this, EventArgs.Empty);
                break;
        }
    }

    private void OnDisconnected(BridgeConnection conn)
    {
        foreach (var k in _tabs.Where(kv => kv.Value.Connection == conn).Select(kv => kv.Key).ToList())
            _tabs.Remove(k);
        if (_active?.Connection == conn) _active = null;
        Choose();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Choose()
    {
        if (_pinned is not null && _tabs.TryGetValue(_pinned, out var pinned)) { _active = pinned; return; }
        var playing = _tabs.Values.Where(t => t.Playing).OrderByDescending(t => t.StartedAt).FirstOrDefault();
        if (playing is not null) { _active = playing; return; }
        if (_active is not null && _tabs.ContainsValue(_active)) return;
        _active = _tabs.Values.Where(t => !t.Closed).OrderByDescending(t => t.Stamp).FirstOrDefault();
    }

    private async Task LoadCover(BrowserTab t)
    {
        var url = t.Artwork;
        t.CoverUrl = url;
        if (string.IsNullOrEmpty(url) || !(url.StartsWith("https://") || url.StartsWith("http://")))
        {
            t.Cover = null;
            return;
        }
        if (!_artCache.TryGetValue(url, out var bytes))
        {
            try { bytes = await Http.GetByteArrayAsync(url); }
            catch (Exception ex) { Log.Warn($"Artwork download failed: {ex.Message}"); bytes = null; }
            if (_artCache.Count > 64) _artCache.Clear();
            _artCache[url] = bytes;
        }
        if (t.CoverUrl == url)
        {
            t.Cover = bytes;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    // ---------- commands ----------

    private Task Command(string cmd, object? value = null, BrowserTab? tab = null)
    {
        var t = tab ?? _active;
        if (t is null) return Task.CompletedTask;
        if (t.Closed && cmd is "play" or "toggle")
            t.Connection.Send(new { type = "command", cmd = "resume", site = t.Site });
        else
            t.Connection.Send(new { type = "command", tabId = t.TabId, site = t.Site, cmd, value });
        return Task.CompletedTask;
    }

    public Task PlayPauseAsync() => Command("toggle");
    public Task PauseAsync() => _active?.Playing == true ? Command("pause") : Task.CompletedTask;
    public Task NextAsync() => Command("next");
    public Task PreviousAsync() => Command("prev");
    public Task SeekAsync(TimeSpan position) => Command("seek", position.TotalSeconds);
    public Task SetLikedAsync(bool liked) => Command(liked ? "like" : "unlike");

    /// <summary>Open a playlist / track URL in that service's tab, in the background.</summary>
    public void OpenUrl(BrowserTab tab, string url) =>
        tab.Connection.Send(new { type = "command", tabId = tab.TabId, site = tab.Site, cmd = "open", url });

    /// <summary>Run the service's own search in its tab (in the background).</summary>
    public Task SearchInTab(BrowserTab tab, string query) => Command("search", query, tab);

    private static string Str(JsonObject o, string key) =>
        o[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";

    private static double Num(JsonObject o, string key) =>
        o[key] is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d) ? d : 0;

    public void Dispose()
    {
        _server.Message -= OnMessage;
        _server.Disconnected -= OnDisconnected;
    }
}
