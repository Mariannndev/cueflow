using System.Text.Json.Nodes;
using Cueflow.Core;
using Cueflow.Media;

namespace Cueflow.Streaming;

/// <summary>
/// Media provider for the official web players Cueflow hosts itself (<see cref="WebPlayerHost"/>): the site's own
/// player makes the sound, this reads its now-playing state and presses its controls. Source ids: "webplayer:&lt;service&gt;".
/// </summary>
internal sealed class WebPlayerProvider : IMediaProvider
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };

    private readonly WebPlayerHost _host;
    private readonly Dictionary<string, byte[]?> _artCache = new();
    // When each service's page last said it had loaded: a page being loaded is pressed at that moment.
    private readonly Dictionary<string, DateTimeOffset> _pageAt = new();
    private WebPlayerSession? _active;
    private string? _pinned;

    public WebPlayerProvider(WebPlayerHost host)
    {
        _host = host;
        _host.Message += OnMessage;
        _host.Changed += OnHostChanged;
        Shaper = new SoundShaper(() => _active, () => Volume);
        _host.Keep = s => s == _active || (s.PreparedUrl is not null && (DateTimeOffset.Now - s.LastUsed).TotalSeconds < 30) || NeededSoon?.Invoke(s.Service) == true;
    }

    public WebPlayerHost Host => _host;

    /// <summary>The device the players' sound goes to, by its Windows name; null = the Windows default.</summary>
    public void SetOutput(string? device) => _host.Sink.Set(device, _host.Sessions);

    /// <summary>Same loudness for every track, fades between tracks.</summary>
    public SoundShaper Shaper { get; }

    /// <summary>The looping video Spotify shows with the playing track, when it has one.</summary>
    public string? Canvas => _active is { Canvas.Length: > 0 } a && a.Canvas.StartsWith("https://", StringComparison.Ordinal) ? a.Canvas : null;
    public string Name => "Web players";
    public WebPlayerSession? ActiveSession => _active;

    /// <summary>True while any hosted player is loaded (the hub then hides WebView2's own SMTC session).</summary>
    public bool HasSessions => _host.Sessions.Any();

    /// <summary>Cueflow's own Spotify player makes the sound (the Spotify app then only mirrors it).</summary>
    public bool SpotifySoundsHere => _host.Sessions.Any(s => s is { SoundsHere: true, Waiting: false, Service.Id: "spotifyweb" });

    public TrackInfo? Track => _active is { HasMedia: true } s
        ? new TrackInfo(s.Title, s.Artist, s.Album, s.Cover, s.Id, s.Explicit)
        : null;

    public PlayState State => _active is null ? PlayState.Stopped : _active.Playing ? PlayState.Playing : PlayState.Paused;
    public TimeSpan Duration => TimeSpan.FromSeconds(_active?.Duration ?? 0);

    public TimeSpan Position
    {
        get
        {
            if (_active is null) return TimeSpan.Zero;
            double p = _active.Position + (_active.Playing ? (DateTimeOffset.Now - _active.Stamp).TotalSeconds * _active.Rate : 0);
            if (_active.Duration > 0) p = Math.Min(p, _active.Duration);
            return TimeSpan.FromSeconds(p);
        }
    }

    private Audio.Dsp.EffectsEngine? _effects;

    /// <summary>Sound effects applied inside the web players.</summary>
    public Audio.Dsp.EffectsEngine? Effects
    {
        set
        {
            _effects = value;
            if (value is null) return;
            Shaper.Colored = () => value.Current.Enabled;
            value.Changed += (_, _) => { foreach (var s in _host.Sessions) SendEffects(s); };
        }
    }

    public double Rate => _active?.Rate ?? 1;
    public bool FxLimited => _active?.FxLimited ?? false;

    private void SendEffects(WebPlayerSession s)
    {
        if (_effects?.Current is not { } e) return;
        s.Send("fx", new
        {
            speed = e.Enabled ? e.Speed : 1f,
            eq = e.Enabled ? e.Eq : new float[10],
            reverb = e.Enabled ? e.Reverb : 0f,
            room = e.Room,
            eightD = e.Enabled && e.EightD,
            eightDRate = e.EightDRate,
            echo = e.Enabled ? e.Echo : 0f,
            echoMs = e.EchoMs,
            muffle = e.Enabled ? e.Muffle : 0f,
            thin = e.Enabled ? e.Thin : 0f,
            warmth = e.Enabled ? e.Warmth : 0f,
            width = e.Enabled ? e.Width : 1f,
            karaoke = e.Enabled && e.Karaoke,
            keepPitch = e.KeepPitch,
        });
    }

    /// <summary>Volume of the web players (0..1); new pages start with it.</summary>
    public double Volume { get; private set; } = 1;

    public IReadOnlyList<MediaSourceInfo> Sources => _host.Sessions
        .Where(s => !s.Waiting && (s.HasMedia || s == _active))
        .Select(s => new MediaSourceInfo(s.Id, s.Service.Name, s.Playing ? PlayState.Playing : PlayState.Paused, true))
        .ToList();

    public string? ActiveSourceId => _active?.Id;

    public string? PinnedSourceId
    {
        get => _pinned;
        set { _pinned = value; Choose(); Changed?.Invoke(this, EventArgs.Empty); }
    }

    public event EventHandler? Changed;
#pragma warning disable CS0067 // the hub reports cross-provider conflicts
    public event EventHandler<(MediaSourceInfo A, MediaSourceInfo B)>? SourceConflict;
#pragma warning restore CS0067

    /// <summary>Raw synced-lyrics payload captured from a service (Amazon Music), for the lyrics engine.</summary>
    public event Action<WebPlayerSession, JsonNode>? LyricsCaptured;

    public Task InitializeAsync() => _host.StartAsync();

    // The start under way. Until the page plays this track, whatever it plays (the one before, one that was skipped, the
    // service's own pick) is not told: the windows would show it, and the hub would take it for the owner's choice.
    private (WebPlayerSession Session, string Title, TimeSpan Length)? _wanted;

    private void Tell()
    {
        if (_wanted is { } w && !(w.Session.Playing && Names(w.Session, w.Title, w.Length))) return;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>What the page plays is clearly longer or shorter than the track that is meant (zero: its length is not known).</summary>
    private static bool Differs(WebPlayerSession s, TimeSpan length) =>
        length > TimeSpan.Zero && s.Duration > 0 && Math.Abs(s.Duration - length.TotalSeconds) > 3;

    /// <summary>
    /// The page plays this track: the same name, or one that holds it, unless its length tells that it is another version
    /// ("Song (Speed Up)"). The page names a track a moment before it knows the length: until then it is not taken.
    /// </summary>
    private static bool Names(WebPlayerSession s, string title, TimeSpan length) =>
        SameTitle(s.Title, title) && (s.Title.Trim().Equals(title.Trim(), StringComparison.OrdinalIgnoreCase)
            || length <= TimeSpan.Zero || (s.Duration > 0 && !Differs(s, length)));

    private void OnHostChanged()
    {
        if (_active is not null && !_host.Sessions.Contains(_active)) _active = null;
        Choose();
        Tell();
    }

    private void OnMessage(WebPlayerSession s, JsonObject m)
    {
        switch (Str(m, "type"))
        {
            case "page":
                _pageAt[s.Service.Id] = DateTimeOffset.Now;
                s.Send("volume", Shaper.VolumeFor(s));
                if (_effects?.Current.Enabled == true) SendEffects(s);
                _ = _host.Sink.PageAsync(s);
                break;
            case "sink":
                _ = _host.Sink.ApplyAsync(s);
                break;
            case "sinkDone":
                _host.Sink.Done(s, m["ok"] is JsonValue okv && okv.TryGetValue<bool>(out var ok) && ok);
                break;
            case "fx":
                Log.Info($"Web player {s.Service.Name}: protected sound after effects took it, reloading the page");
                s.Web.Reload();
                break;
            case "takeover":
                Log.Info($"Web player {s.Service.Name}: bringing the sound here from the account's other device: {Str(m, "done")}");
                break;
            case "state":
            {
                bool wasPlaying = s.Playing;
                var lastTitle = s.Title;
                s.Url = Str(m, "url");
                s.Title = Str(m, "title");
                s.Artist = Str(m, "artist");
                s.Album = Str(m, "album");
                s.Artwork = Str(m, "artwork");
                s.Canvas = Str(m, "canvas");
                var lastPos = s.Position;
                s.Position = Num(m, "position");
                var sinceSeek = (DateTimeOffset.Now - s.SeekedAt).TotalSeconds;
                if (s.SeekTarget >= 0 && sinceSeek < 4)
                {
                    // The page may still report where it was before the seek: keep to where it was sent.
                    double expected = s.SeekTarget + (m["playing"] is JsonValue sp && sp.TryGetValue<bool>(out var sPlaying) && sPlaying ? sinceSeek : 0);
                    if (Math.Abs(s.Position - expected) > 1.5) s.Position = expected; else s.SeekTarget = -1;
                }
                else s.SeekTarget = -1;
                // A track that goes back to its start by itself is the "plays a second, then from zero" fault: say when.
                if (s.Title.Length > 0 && s.Title == lastTitle && lastPos > 1.5 && s.Position < 1 && DateTimeOffset.Now - s.SeekedAt > TimeSpan.FromSeconds(2))
                    Log.Info($"Web player {s.Service.Name}: '{s.Title}' went back from {lastPos:0.0} s to {s.Position:0.0} s (sound here: {s.Web.IsDocumentPlayingAudio}, page {s.Url})");
                s.Duration = Num(m, "duration");
                s.Rate = Num(m, "rate") is var r && r > 0 ? r : 1;
                if (m["fxLimited"] is JsonValue fv && fv.TryGetValue<bool>(out var limited)) s.FxLimited = limited;
                s.Volume = m["volume"] is JsonValue vv && vv.TryGetValue<double>(out var vol) ? vol : -1;
                s.Stamp = DateTimeOffset.Now;
                s.Playing = m["playing"] is JsonValue pv && pv.TryGetValue<bool>(out var playing) && playing;
                s.Liked = m["liked"] is JsonValue lv && lv.TryGetValue<bool>(out var liked) ? liked : null;
                s.Explicit = m["explicit"] is JsonValue ev && ev.TryGetValue<bool>(out var isExplicit) && isExplicit;
                s.Advert = m["advert"] is JsonValue av && av.TryGetValue<bool>(out var advert) && advert;
                if (s.Waiting)
                {
                    if (s.Playing)
                    {
                        Log.Info($"Web player {s.Service.Name}: started '{s.Title}' before its turn, pausing it");
                        s.Send("pause");
                    }
                    s.Playing = false;
                    break;
                }
                // It has stopped, or (with no start under way that would tell when) it plays something else by now.
                if (!s.Playing || (_wanted is null && s.Title != s.SilencedTitle)) Silence(s, false);
                if (s.Playing && s.Web.IsDocumentPlayingAudio) { s.SoundsHere = true; s.LastPlayed = DateTimeOffset.Now; }
                else if (DateTimeOffset.Now - s.LastPlayed > TimeSpan.FromSeconds(15)) s.SoundsHere = false;
                if (s.Playing && !wasPlaying)
                {
                    s.StartedAt = DateTimeOffset.Now;
                    // Started by hand on the service's own page: another service's player stops for it.
                    if (_wanted is null && AutoPausePrevious) PauseOthers(s);
                }
                if (s.Artwork != s.CoverUrl) _ = LoadCover(s);
                Choose();
                Tell();
                break;
            }
            case "unavailable":
                s.TrackUnavailable = true;
                break;
            case "lyrics" when m["payload"] is JsonNode payload:
                LyricsCaptured?.Invoke(s, payload);
                break;
        }
    }

    private void Choose()
    {
        var sessions = _host.Sessions.Where(s => !s.Waiting).ToList();
        if (_pinned is not null && sessions.FirstOrDefault(s => s.Id == _pinned) is { } pinned) { _active = pinned; return; }
        var playing = sessions.Where(s => s.Playing).OrderByDescending(s => s.StartedAt).FirstOrDefault();
        if (playing is not null) { _active = playing; return; }
        if (_active is not null && sessions.Contains(_active)) return;
        _active = sessions.Where(s => s.HasMedia).OrderByDescending(s => s.Stamp).FirstOrDefault();
    }

    private async Task LoadCover(WebPlayerSession s)
    {
        var url = s.Artwork;
        s.CoverUrl = url;
        if (string.IsNullOrEmpty(url) || !(url.StartsWith("https://") || url.StartsWith("http://")))
        {
            s.Cover = null;
            return;
        }
        if (!_artCache.TryGetValue(url, out var bytes))
        {
            try { bytes = await Http.GetByteArrayAsync(url); }
            catch (Exception ex) { Log.Warn($"Web player artwork failed: {ex.Message}"); bytes = null; }
            if (_artCache.Count > 64) _artCache.Clear();
            _artCache[url] = bytes;
        }
        if (s.CoverUrl == url)
        {
            s.Cover = bytes;
            Tell();
        }
    }

    // ---------- commands ----------

    private Task Command(string cmd, object? value = null)
    {
        if (_active is { Waiting: true } a && cmd is "toggle" or "next" or "prev") Wake(a);
        if (cmd == "toggle" && _active is { Playing: false }) { _active.SoundsHere = true; _active.LastPlayed = DateTimeOffset.Now; Changed?.Invoke(this, EventArgs.Empty); }
        _active?.Send(cmd, value);
        return Task.CompletedTask;
    }

    public Task PlayPauseAsync() => Command("toggle");
    public Task PauseAsync() => _active?.Playing == true ? Command("pause") : Task.CompletedTask;
    public Task NextAsync() => Command("next");
    public Task PreviousAsync() => Command("prev");
    public Task SeekAsync(TimeSpan position)
    {
        // The page takes a moment (Spotify 2–3 s) to report the new place: until then the place asked for is shown.
        if (_active is { } s)
        {
            s.SeekTarget = position.TotalSeconds;
            s.Position = position.TotalSeconds;
            s.Stamp = DateTimeOffset.Now;
        }
        return Command("seek", position.TotalSeconds);
    }
    public Task SetLikedAsync(bool liked) => Command(liked ? "like" : "unlike");

    public Task SetVolumeAsync(double volume)
    {
        Volume = Math.Clamp(volume, 0, 1);
        foreach (var s in _host.Sessions) s.Send("volume", Shaper.VolumeFor(s));
        Shaper.Refresh();
        return Task.CompletedTask;
    }

    /// <summary>Open a track / album / playlist URL of that service in its hidden player (it usually starts playing).</summary>
    public async Task OpenUrlAsync(StreamingService service, string url)
    {
        CancelStart();
        var s = await _host.EnsureAsync(service, url);
        if (s is null) return;
        Alone(s);
        Wake(s);
        _active = s;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>How a track's page names its track (empty: not told) and the button that starts it.</summary>
    private static (string Head, string Button) PlayControls(StreamingService s) => s.Id switch
    {
        "spotifyweb" => ("[data-testid=\"track-page\"] [data-testid=\"entityTitle\"]", "[data-testid=\"action-bar-row\"] [data-testid=\"play-button\"]"),
        "soundcloud" => ("", "iframe.webiIframe >> button.MuiButton-root|#content .fullHero .sc-button-play|#content .fullHero .playButton|.l-listen-hero .sc-button-play"),
        "deezer" => ("", "[data-testid=\"play\"]|button[aria-label=\"Play\"]|button[aria-label=\"Слухати\"]"),
        _ => ("", "#play-pause-button"),
    };

    private static void Press(WebPlayerSession s, string url, string title)
    {
        var (head, button) = PlayControls(s.Service);
        s.Send("start", new { url, title, head, button });
    }

    private static bool PlaysOnOpen(StreamingService s) => s.Id == "ytmusic";

    /// <summary>
    /// Opens the next track's page before its turn, so that it only needs a press of "play": another service gets its
    /// player loaded and kept silent. The playing service is left alone.
    /// </summary>
    public async Task PrepareAsync(StreamingService service, string url)
    {
        int gen = _playGen;
        var s = _host.Get(service);
        if (s is { Visible: true } || s?.PreparedUrl == url) return;
        // The playing service keeps its page: Spotify's site names the track of a page that opens as the one playing.
        if (s is not null && s == _active) return;
        if (s is not null && !PlaysOnOpen(service) && (s.Title.Length > 0 || Stands(s, url)))
        {
            // Spotify's site starts the track of a page that opens in place, over the service that plays now.
            Hush(s);
            s.Send("open", url);
        }
        else
        {
            s = await _host.EnsureAsync(service, url);
            if (s is null) return;
            if (s != _active) Hush(s);
            if (gen != _playGen) return;
        }
        s.PreparedUrl = url;
        Log.Info($"Web player {service.Name}: next track's page is open");
    }

    /// <summary>
    /// A page of the service's site that has been there for a moment, though nothing has played in it: the site shows
    /// another track in it at once (0.1 to 0.9 s, on all three), and its player need not be loaded again.
    /// </summary>
    private bool Stands(WebPlayerSession s, string url) =>
        _pageAt.TryGetValue(s.Service.Id, out var at) && at > s.NavigatedAt && DateTimeOffset.Now - at > TimeSpan.FromSeconds(1.5)
        && Uri.TryCreate(s.Web.Source, UriKind.Absolute, out var now) && now.Host == new Uri(url).Host;

    /// <summary>
    /// Opening a track's page takes the account's sound from wherever it is: Spotify's site starts the track by itself, and
    /// an account sounds in one place only. Until the track's turn its player stands at the start page, or the music on
    /// the owner's phone would stop.
    /// </summary>
    public static bool TakesSound(StreamingService service) => service.Id == "spotifyweb";

    /// <summary>Loads a service's player before its first track is asked for, without taking the sound from another device.</summary>
    public Task LoadPlayerAsync(StreamingService service, string url) =>
        _host.Get(service) is null ? PrepareAsync(service, TakesSound(service) ? service.Home : url) : Task.CompletedTask;

    /// <summary>The same, if there is memory to spare.</summary>
    public Task OpenEarlyAsync(StreamingService service, string url) => _host.RoomToOpen ? LoadPlayerAsync(service, url) : Task.CompletedTask;

    /// <summary>
    /// Plays one track in the service's own player: opens its page unless that is done already, presses play until the
    /// page reports that this track is playing, then goes to <paramref name="at"/>. <paramref name="length"/> (zero: not
    /// known) tells the track under another name from another track.
    /// </summary>
    public async Task<bool> PlayTrackAsync(StreamingService service, string url, string title, TimeSpan at, TimeSpan length = default, Func<bool>? startedElsewhere = null)
    {
        int gen = ++_playGen;
        NoConnection = TrackGone = false;
        bool hurried = _opening && DateTimeOffset.Now - _startedLast < SkipPause;
        _startedLast = DateTimeOffset.Now;
        _opening = true;
        try { return await StartTrackAsync(gen, service, url, title, at, length, startedElsewhere, hurried); }
        finally
        {
            if (gen == _playGen) _opening = false;
            if (gen == _playGen && _wanted is not null)
            {
                _wanted = null;
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    // Next pressed again before the last track sounded: more presses may follow, and a page opened for a track that is
    // passed over starts that track late, over the one that is meant. So the page waits until the presses stop.
    private static readonly TimeSpan SkipPause = TimeSpan.FromSeconds(.6), SkipSettle = TimeSpan.FromSeconds(.35);
    private DateTimeOffset _startedLast;
    private bool _opening;

    private async Task<bool> StartTrackAsync(int gen, StreamingService service, string url, string title, TimeSpan at, TimeSpan length, Func<bool>? startedElsewhere, bool hurried)
    {
        var s = _host.Get(service);
        Alone(s);
        if (hurried && s?.PreparedUrl != url)
        {
            if (s is not null) _wanted = (s, title, length);
            await Task.Delay(SkipSettle);
            if (gen != _playGen) { Log.Info($"Web player {service.Name}: '{title}' was passed over, not opened"); return false; }
            s = _host.Get(service);
        }
        bool prepared = s?.PreparedUrl == url;
        bool routed = !prepared && s is not null && (s.Title.Length > 0 || Stands(s, url));
        bool wasPlaying = s?.Playing == true;
        var before = s?.Title ?? "";
        bool silenced = s?.SilencedTitle is not null;
        // A page the owner is looking at goes back to where it was.
        var back = s is { Visible: true } ? s.Url : null;
        if (s is { Playing: true } && !prepared && !routed) s.Send("pause");
        if (s is not null) s.TrackUnavailable = false;
        Log.Info($"Web player {service.Name}: starting '{title}' ({(prepared ? "page ready" : routed ? "page open" : "loading the page")})");
        // Set while a page is being loaded: it gets its first press as soon as it says it has loaded.
        DateTimeOffset? loadingSince = null;
        if (prepared) Wake(s!);
        else if (routed) { Wake(s!); s!.Send("open", url); }
        else
        {
            loadingSince = DateTimeOffset.Now;
            s = await _host.EnsureAsync(service, url);
            if (s is null) return false;
            if (gen != _playGen)
            {
                // Left while its player was loading: the page must not play for nobody.
                if (_wanted?.Session != s) Hush(s);
                Log.Info($"Web player {service.Name}: start of '{title}' left before its page was there");
                return false;
            }
            Wake(s);
        }
        s!.PreparedUrl = null;
        s.SoundsHere = true;
        _active = s;
        _wanted = (s, title, length);
        DateTimeOffset? strangerSince = null;
        var adverts = TimeSpan.Zero; // how long adverts have played before the track
        var opened = DateTimeOffset.Now;
        var pressed = opened;
        var loading = opened; // when the page was last loaded as a whole
        var looked = opened;
        // With the service's app open the account may play there: the sound is brought to this page first.
        int takeovers = 0;
        if (OwnAppRunning(service)) { Log.Info($"Web player {service.Name}: its app is open, asking the page to take the sound"); s.Send("takeover"); takeovers++; }
        if (prepared || routed) Press(s, url, title);
        bool reloaded = false;
        // With the service's own app open, a press may start the track there a few seconds later: loading the page again
        // before that would make both play it. Without the app, a page that ignores the presses is loaded again sooner.
        var reloadAfter = TimeSpan.FromSeconds(OwnAppRunning(service) ? 11 : 7.5);
        string Path(string u) { try { return new Uri(u).AbsolutePath.TrimEnd('/'); } catch { return u; } }
        while (DateTimeOffset.Now - opened < TimeSpan.FromSeconds(24))
        {
            await Task.Delay(100);
            if (gen != _playGen) { Log.Info($"Web player {service.Name}: start of '{title}' left: another start or a stop came"); return false; } // another track was chosen meanwhile
            var now = DateTimeOffset.Now;
            // Another title counts only late: when a track ends the service starts its own next one, and that is not ours.
            // Of another length it never does: Spotify plays something of its own instead of a track it no longer has.
            bool named = Names(s, title, length);
            bool other = !named && s.Playing && s.Title.Length > 0 && Differs(s, length);
            // The track before may sound on for a moment, until the page has changed to this one. Not when it was silenced:
            // then it is what came in place of a track that is gone.
            bool leaving = wasPlaying && s.Title == before;
            bool stranger = other && !leaving;
            var passed = now - looked;
            looked = now;
            // An advert before the track is not another track: it plays to its end, aloud, and the start waits for it with
            // all its clocks stopped. Where the site does not mark it, its length tells: no longer than half a minute.
            if (s.Playing && !named && (s.Advert || (stranger && s.Duration <= 35)) && adverts < TimeSpan.FromMinutes(3))
            {
                if (adverts == TimeSpan.Zero) Log.Info($"Web player {service.Name}: an advert comes before '{title}' ({s.Duration:0} s)");
                adverts += passed;
                opened += passed;
                pressed += passed;
                loading += passed;
                strangerSince = null;
                Silence(s, false);
                continue;
            }
            strangerSince = stranger ? strangerSince ?? now : null;
            Silence(s, stranger || (silenced && leaving && !named) || (other && now - opened > TimeSpan.FromSeconds(5)));
            if (now - opened > TimeSpan.FromSeconds(8) && now - strangerSince > TimeSpan.FromSeconds(1.5))
            {
                Log.Info($"Web player {service.Name}: '{title}' is not available, the page plays '{s.Title}' instead ({s.Duration:0} s, not {length.TotalSeconds:0} s)");
                s.TrackUnavailable = true;
                NoteGone(url);
                await StopOther(s, gen);
                return false;
            }
            bool right = named ? !SameTitle(before, title) || s.Position < 6 || now - opened > TimeSpan.FromSeconds(2.5) : !stranger && s.Title != before && now - opened > TimeSpan.FromSeconds(8);
            // Some pages play before they name the track: on the track's own page that is ours.
            if (!right && s.Title.Length == 0 && now - opened > TimeSpan.FromSeconds(3) && Path(s.Url) == Path(url)) right = true;
            if (s.Playing && s.Stamp > (wasPlaying ? opened.AddMilliseconds(150) : opened) && right)
            {
                if (at > TimeSpan.Zero || s.Position > 4) s.Send("seek", at.TotalSeconds);
                if (back is not null && s.Visible) s.Send("open", back);
                _gone.Remove(url);
                PauseOthers(s);
                CloseOthers(s);
                Log.Info($"Web player {service.Name}: sounds after {(now - opened).TotalSeconds:0.0} s{(prepared ? " (was ready)" : "")}");
                return true;
            }
            if (s.TrackUnavailable) { Log.Info($"Web player {service.Name}: '{title}' is not available"); NoteGone(url); return false; }
            if (s.Unreachable)
            {
                Log.Warn($"Web player {service.Name}: no connection, '{title}' can't be opened");
                NoConnection = true;
                return false;
            }
            // The service's own app may have taken the track (Spotify sends it to the account's active device). Then this
            // page must not be loaded again: two players of one account take the track from each other, and each time
            // it starts from zero.
            if (now - opened > TimeSpan.FromSeconds(1.5) && !s.Playing && startedElsewhere?.Invoke() == true && takeovers < 2)
            {
                // Once more, now that the other device has the track: bring it here, then press again.
                s.Send("takeover");
                takeovers++;
                pressed = now - TimeSpan.FromSeconds(1.5);
                continue;
            }
            if (now - opened > TimeSpan.FromSeconds(6) && !s.Playing && startedElsewhere?.Invoke() == true)
            {
                Log.Info($"Web player {service.Name}: '{title}' plays in the service's own app");
                return true;
            }
            // Nothing here: perhaps the account's sound goes to the service's own app.
            if (now - opened > TimeSpan.FromSeconds(5) && s.SoundsHere && !s.Playing) { s.SoundsHere = false; Changed?.Invoke(this, EventArgs.Empty); }
            if ((routed || prepared) && now - opened > TimeSpan.FromSeconds(4.5)) { routed = prepared = false; s.Navigate(url); pressed = loading = now; loadingSince = now; continue; }
            // A freshly loaded page sometimes ignores every press (its player was not ready): load it once more. It gets
            // its time from when it was last loaded, or a slow page would be cut off just before it is there.
            if (!reloaded && !s.Playing && now - loading > reloadAfter) { reloaded = true; Log.Info($"Web player {service.Name}: no sound yet, loading the page again"); s.Navigate(url); pressed = loading = now; loadingSince = now; continue; }
            // The loaded page is pressed at once rather than on the next 2.5 s round (which stays as the fallback).
            if (loadingSince is { } since && _pageAt.GetValueOrDefault(s.Service.Id) > since)
            {
                loadingSince = null;
                pressed = now;
                Press(s, url, title);
            }
            else if (now - pressed > TimeSpan.FromSeconds(2.5))
            {
                pressed = now;
                Press(s, url, title);
            }
        }
        Log.Warn($"Web player {service.Name}: {url} did not start (page says '{s.Title}', playing={s.Playing})");
        if (s.Playing && !Names(s, title, length)) await StopOther(s, gen);
        // What the page itself shows then (its player bar: another device, an error, a sign-in), for the log.
        try
        {
            var shown = await s.Web.ExecuteScriptAsync("((document.querySelector('[data-testid=now-playing-bar]') || document.querySelector('footer') || document.body).innerText || '').replace(/[ \t\n]+/g, ' ').slice(0, 300)");
            Log.Info($"Web player {service.Name}: its player bar says {shown}");
        }
        catch { }
        return false;
    }

    /// <summary>Stops what the page plays instead of the track that did not start; its sound comes back once it has stopped.</summary>
    private async Task StopOther(WebPlayerSession s, int gen)
    {
        s.Send("pause");
        for (int i = 0; i < 10 && s.Playing && gen == _playGen; i++) await Task.Delay(100);
        if (gen == _playGen) s.Playing = false;
    }

    /// <summary>What the page plays now is not wanted: unheard until it stops or plays another track.</summary>
    public void SilenceCurrent()
    {
        if (_active is { } s) Silence(s, true);
    }

    private void Silence(WebPlayerSession s, bool on)
    {
        if (s.Waiting) return;
        bool was = s.SilencedTitle is not null;
        s.SilencedTitle = on ? s.Title : null;
        if (was != on) s.Web.IsMuted = on || _host.Muted;
    }

    // Looking through the processes is slow and a start asks twice: the answer is kept for 15 s.
    private static DateTimeOffset _ownAppAt = DateTimeOffset.MinValue;
    private static bool _ownApp;

    private static bool OwnAppRunning(StreamingService service)
    {
        if (service.Id != "spotifyweb") return false;
        var now = DateTimeOffset.Now;
        if (now - _ownAppAt < TimeSpan.FromSeconds(15)) return _ownApp;
        try { var p = System.Diagnostics.Process.GetProcessesByName("Spotify"); foreach (var x in p) x.Dispose(); _ownApp = p.Length > 0; }
        catch { _ownApp = false; }
        _ownAppAt = now;
        return _ownApp;
    }

    /// <summary>Silent and unseen until its turn comes (<see cref="Wake"/>); stopped each time it starts by itself.</summary>
    private static void Hush(WebPlayerSession s)
    {
        s.Waiting = true;
        s.SilencedTitle = null;
        s.Web.IsMuted = true;
        s.Send("pause"); // also ends a press of "play" that is still looking for its button
        s.Playing = false;
    }

    /// <summary>
    /// Only this player may be heard from now on. A start that was left behind goes on in its own page (it still presses
    /// play, or the site plays the page it opened), so the others stay hushed, not only paused.
    /// </summary>
    private void Alone(WebPlayerSession? keep)
    {
        foreach (var other in _host.Sessions.Where(x => x != keep && !x.Visible && !x.Waiting).ToList()) Hush(other);
    }

    private void PauseOthers(WebPlayerSession s)
    {
        foreach (var other in _host.Sessions.Where(x => x != s && x.Playing && !x.Waiting).ToList())
        {
            Log.Info($"Web player {other.Service.Name}: paused, {s.Service.Name} plays now");
            other.Send("pause");
        }
    }

    /// <summary>A player that starts pauses the one that played (off: both may play, as with other apps).</summary>
    public bool AutoPausePrevious { get; set; } = true;

    /// <summary>The last start failed because the service could not be reached, not because of its track.</summary>
    public bool NoConnection { get; private set; }

    /// <summary>The last start failed because its service no longer has the track.</summary>
    public bool TrackGone { get; private set; }

    // Addresses of the tracks found gone since Cueflow was started.
    private readonly HashSet<string> _gone = new();

    /// <summary>This track was asked for before, and its service does not have it any more.</summary>
    public bool IsGone(string url) => _gone.Contains(url);

    private void NoteGone(string url)
    {
        TrackGone = true;
        _gone.Add(url);
    }

    private void Wake(WebPlayerSession s)
    {
        if (!s.Waiting) return;
        s.Waiting = false;
        s.Web.IsMuted = _host.Muted;
    }

    private int _playGen;

    /// <summary>Stop waiting for a track that is being started.</summary>
    public void CancelStart()
    {
        _playGen++;
        // Its page may still start the track, or play what came in its place: neither is wanted any more.
        if (_wanted is { } w)
        {
            if (w.Session.Visible) w.Session.Send("pause"); else Hush(w.Session);
        }
        _wanted = null;
    }

    /// <summary>Services the queue needs again soon: their players stay loaded.</summary>
    public Func<StreamingService, bool>? NeededSoon { get; set; }

    private void CloseOthers(WebPlayerSession keep)
    {
        if (_host.RoomToKeep) return; // they rest, and go after a while without use
        foreach (var other in _host.Sessions.Where(x => x != keep && !x.Visible && NeededSoon?.Invoke(x.Service) != true).ToList()) _host.Close(other.Service);
    }

    public static bool SameTitle(string? a, string? b)
    {
        var ta = (a ?? "").Trim();
        var tb = (b ?? "").Trim();
        if (ta.Length == 0 || tb.Length == 0) return false;
        return ta.Equals(tb, StringComparison.OrdinalIgnoreCase) ||
            (ta.Length >= 3 && tb.Length >= 3 && (ta.Contains(tb, StringComparison.OrdinalIgnoreCase) || tb.Contains(ta, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Run the service's own search in its hidden player.</summary>
    public Task SearchAsync(StreamingService service, string query) => OpenUrlAsync(service, service.SearchUrl(query));

    private static string Str(JsonObject o, string key) =>
        o[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";

    private static double Num(JsonObject o, string key) =>
        o[key] is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d) ? d : 0;

    public void Dispose()
    {
        Shaper.Stop();
        _host.Message -= OnMessage;
        _host.Changed -= OnHostChanged;
    }
}
