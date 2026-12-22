using System.Text.Json.Nodes;
using System.Windows.Threading;
using Cueflow.Core;
using Cueflow.Lyrics;
using Cueflow.Media;
using Cueflow.Media.Catalog;
using Cueflow.Media.Queue;
using Cueflow.Streaming;

namespace Cueflow.Together;

/// <summary>
/// Listening together. The host opens a room and gives friends its link; the room only says what plays (the song,
/// where in it, playing or paused). Each guest plays that song from their own account: it is looked up by its
/// name in the guest's own services, never taken from the host as an address. A guest follows the host's
/// pauses and jumps; their own pause holds until the host pauses or plays again.
/// </summary>
internal sealed class TogetherController : IDisposable
{
    private readonly MediaHub _media;
    private readonly Playback _playback;
    private readonly Queues _queues;
    private readonly CatalogHub _catalogs;
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _timer;

    private RoomHost? _host;
    private RoomGuest? _guest;

    public TogetherController(MediaHub media, Playback playback, Queues queues, CatalogHub catalogs)
    {
        _media = media;
        _playback = playback;
        _queues = queues;
        _catalogs = catalogs;
        _timer = new DispatcherTimer(DispatcherPriority.Background, _ui) { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Tick();
    }

    /// <summary>Something to show changed (on the window's thread).</summary>
    public event Action? Changed;

    public string? Role => _host is not null ? "host" : _guest is not null ? "guest" : null;
    public string? Link { get; private set; }
    public IReadOnlyList<string> Addresses { get; private set; } = Array.Empty<string>();
    public string? Address { get; private set; }
    public int Guests => _host?.GuestCount ?? 0;
    /// <summary>For a guest: what is happening ("looking for…", "playing …", "not found …").</summary>
    public string? Status { get; private set; }
    public string? Error { get; private set; }

    private void Raise() => Changed?.Invoke();

    // ---------- host ----------

    public void Open()
    {
        Leave(quiet: true);
        Error = null;
        try { _host = RoomHost.Start(); }
        catch (Exception ex)
        {
            Log.Warn($"Room: could not open: {ex.Message}");
            Error = Loc.T("together.openFailed");
            Raise();
            return;
        }
        _host.GuestsChanged += () => _ui.BeginInvoke(Raise);
        Addresses = RoomWire.Addresses();
        UseAddress(Addresses.FirstOrDefault() ?? "127.0.0.1");
        _sentKey = null;
        _timer.Start();
        Log.Info($"Room: open on port {_host.Port}");
        Raise();
    }

    public void UseAddress(string address)
    {
        if (_host is null || (Addresses.Count > 0 && !Addresses.Contains(address))) return;
        Address = address;
        Link = new RoomLink(address, _host.Port, _host.Key).ToString();
        Error = null;
        Raise();
    }

    private string? _sentKey;
    private bool _sentPlaying;
    private double _sentPos;
    private DateTime _sentAt;

    private void HostTick()
    {
        if (_host is null || _media.Track is not { } t || string.IsNullOrWhiteSpace(t.Title)) return;
        var key = LyricsService.MakeKey(t.Artist, t.Title);
        bool playing = _media.State == PlayState.Playing;
        double pos = Math.Max(0, _media.Position.TotalSeconds);
        double expected = _sentPos + (_sentPlaying ? (DateTime.UtcNow - _sentAt).TotalSeconds : 0);
        bool changed = key != _sentKey || playing != _sentPlaying || Math.Abs(pos - expected) > 2.5;
        if (!changed && DateTime.UtcNow - _sentAt < TimeSpan.FromSeconds(5)) return;
        var source = SourcedTrack.FromSession(_media.ActiveSourceId);
        _host.Send(new JsonObject
        {
            ["type"] = "state", ["title"] = t.Title, ["artist"] = t.Artist, ["album"] = t.Album,
            ["dur"] = Math.Round(_media.Duration.TotalSeconds, 1), ["pos"] = Math.Round(pos, 2), ["playing"] = playing,
            // Only a hint for which of the guest's services to look in first.
            ["source"] = source is SourcedTrack.Spotify or SourcedTrack.SoundCloud or SourcedTrack.YouTubeMusic ? source : null,
        });
        _sentKey = key;
        _sentPlaying = playing;
        _sentPos = pos;
        _sentAt = DateTime.UtcNow;
    }

    // ---------- guest ----------

    private int _joinGen;

    public async void Join(string text)
    {
        if (RoomLink.Parse(text) is not { } link)
        {
            Error = Loc.T("together.badLink");
            Raise();
            return;
        }
        Leave(quiet: true);
        Error = null;
        int gen = ++_joinGen;
        Status = Loc.T("together.connecting");
        Raise();
        RoomGuest guest;
        try { guest = await RoomGuest.ConnectAsync(link, CancellationToken.None); }
        catch (Exception ex)
        {
            Log.Info($"Room: could not join: {ex.Message}");
            if (gen != _joinGen) return;
            Status = null;
            Error = Loc.T("together.joinFailed");
            Raise();
            return;
        }
        if (gen != _joinGen) { guest.Dispose(); return; }
        _guest = guest;
        _wantKey = null;
        _first = true;
        guest.State += m => _ui.BeginInvoke(() => { if (_guest == guest) OnHostState(m); });
        guest.Ended += why => _ui.BeginInvoke(() =>
        {
            if (_guest != guest) return;
            Leave(quiet: true);
            Error = Loc.T(why == "bye" ? "together.closed" : "together.lost");
            Raise();
        });
        _timer.Start();
        Log.Info($"Room: joined {link.Host}:{link.Port}");
        Status = Loc.T("together.joined");
        Raise();
    }

    private string? _wantKey, _foundKey;
    private bool _hostPlaying, _first, _finding;
    private double _hostPos;
    private DateTime _hostAt, _lastSeek;

    private double HostPosition => _hostPos + (_hostPlaying ? (DateTime.UtcNow - _hostAt).TotalSeconds : 0);

    private void OnHostState(JsonObject m)
    {
        var title = RoomWire.Text(m["title"])?.Trim();
        var artist = RoomWire.Text(m["artist"])?.Trim() ?? "";
        if (string.IsNullOrEmpty(title)) return;
        double dur = Math.Clamp(RoomWire.Number(m["dur"]), 0, 4 * 3600);
        bool playing = m["playing"] is JsonValue p && p.TryGetValue<bool>(out var b) && b;
        bool playChanged = _first || playing != _hostPlaying;
        _first = false;
        _hostPlaying = playing;
        _hostPos = Math.Clamp(RoomWire.Number(m["pos"]), 0, 4 * 3600);
        _hostAt = DateTime.UtcNow - (_guest?.Delay ?? TimeSpan.Zero);
        var key = LyricsService.MakeKey(artist, title);
        if (key != _wantKey)
        {
            _wantKey = key;
            _ = FollowAsync(title, artist, TimeSpan.FromSeconds(dur), RoomWire.Text(m["source"], 20), key);
            return;
        }
        if (!_finding) Sync(followPlay: playChanged);
    }

    private bool PlayingWanted()
    {
        if (_media.Track is not { } t) return false;
        var key = LyricsService.MakeKey(t.Artist, t.Title);
        return key == _wantKey || key == _foundKey;
    }

    private void Sync(bool followPlay)
    {
        if (_guest is null || !PlayingWanted()) return; // another song: the guest chose it, or it is still starting
        bool playing = _media.State == PlayState.Playing;
        if (followPlay && playing != _hostPlaying) { _playback.PlayPause(); playing = _hostPlaying; }
        if (!_hostPlaying || !playing || DateTime.UtcNow - _lastSeek < TimeSpan.FromSeconds(4)) return;
        var target = HostPosition;
        if (Math.Abs(_media.Position.TotalSeconds - target) <= 3) return;
        _lastSeek = DateTime.UtcNow;
        _playback.Seek(TimeSpan.FromSeconds(target + 0.4)); // a jump takes a moment of its own
    }

    private async Task FollowAsync(string title, string artist, TimeSpan duration, string? source, string key)
    {
        _finding = true;
        _foundKey = null;
        var name = string.IsNullOrEmpty(artist) ? title : $"{artist} — {title}";
        Status = Loc.T("together.finding", name);
        Raise();
        try
        {
            var found = await FindAsync(title, artist, duration, source);
            if (_wantKey != key || _guest is null) return;
            if (found is null)
            {
                Log.Info($"Room: '{name}' not found in this account's services");
                Status = Loc.T("together.notFound", name);
                Raise();
                return;
            }
            _foundKey = LyricsService.MakeKey(found.Original.Artist, found.Original.Title);
            _playback.Run(() => _queues.Auto.PlayListAsync(new[] { found }, 0));
            Status = Loc.T("together.playing", name);
            Raise();
            // Once it plays here: to the host's place, and paused if the host is.
            for (int i = 0; i < 40 && _wantKey == key && _guest is not null; i++)
            {
                await Task.Delay(400);
                if (PlayingWanted() && _media.State == PlayState.Playing) { _lastSeek = DateTime.MinValue; Sync(followPlay: true); break; }
            }
        }
        finally
        {
            if (_wantKey == key) _finding = false;
        }
    }

    /// <summary>The same song in the guest's own services: same title, same artist, about as long; the host's service first.</summary>
    private async Task<SourcedTrack?> FindAsync(string title, string artist, TimeSpan duration, string? source)
    {
        var done = new TaskCompletionSource<IReadOnlyList<SourcedTrack>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = artist.Split(',', '&', ';')[0].Trim();
        _ = _catalogs.Search.SearchAsync($"{first} {title}", (found, last) => { if (last) done.TrySetResult(found); }, now: true);
        var list = await Task.WhenAny(done.Task, Task.Delay(TimeSpan.FromSeconds(15))) == done.Task ? done.Task.Result : Array.Empty<SourcedTrack>();
        return list
            .Where(t => WebPlayerProvider.SameTitle(t.Original.Title, title)
                        && (first.Length == 0 || LyricsService.SameWords(t.Original.Artist, artist)
                            || LyricsService.Normalize(t.Original.Artist).Contains(LyricsService.Normalize(first))))
            .Where(t => duration <= TimeSpan.Zero || t.Original.Duration <= TimeSpan.Zero || Math.Abs((t.Original.Duration - duration).TotalSeconds) < 8)
            .OrderByDescending(t => t.Source == source)
            .ThenBy(t => duration <= TimeSpan.Zero || t.Original.Duration <= TimeSpan.Zero ? 99 : Math.Abs((t.Original.Duration - duration).TotalSeconds))
            .FirstOrDefault();
    }

    // ---------- both ----------

    private void Tick()
    {
        if (_host is not null) HostTick();
        else if (_guest is not null && !_finding) Sync(followPlay: false);
        else _timer.Stop();
    }

    /// <summary>Closes the room (host) or leaves it (guest).</summary>
    public void Leave(bool quiet = false)
    {
        _joinGen++;
        _host?.Dispose();
        _host = null;
        _guest?.Dispose();
        _guest = null;
        _timer.Stop();
        Link = Address = Status = null;
        Addresses = Array.Empty<string>();
        _wantKey = _foundKey = null;
        _finding = false;
        if (!quiet) { Error = null; Raise(); }
    }

    public void ClearError()
    {
        if (Error is null) return;
        Error = null;
        Raise();
    }

    public void Dispose() => Leave(quiet: true);
}
