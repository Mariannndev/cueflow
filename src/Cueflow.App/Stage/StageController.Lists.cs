using System.Text.Json.Nodes;
using Cueflow.Core;
using Cueflow.Media;
using Cueflow.Media.Catalog;
using Cueflow.Media.Local;
using Cueflow.Media.Queue;
using Cueflow.Streaming;

namespace Cueflow.Stage;

/// <summary>The stage's lists: dropping tracks into the queues, the owner's playlists, artists' cards and the services' own sites.</summary>
internal sealed partial class StageController
{
    private const string OwnPrefix = "own:";

    private readonly OwnPlaylists _own = new();

    // A deleted playlist can be brought back while its notice is up; its picture goes only after that.
    private (OwnPlaylist List, int At)? _deleted;

    private async Task ForgetDeletedLaterAsync(OwnPlaylist p)
    {
        await Task.Delay(TimeSpan.FromSeconds(12));
        _ = _ui.BeginInvoke(() =>
        {
            if (_deleted?.List != p) return;
            _deleted = null;
            OwnPlaylists.Forget(p);
        });
    }

    private void OnListCommand(string cmd, JsonObject m, Func<string, string?> text, Func<string, int> number)
    {
        bool flag = m["on"] is JsonValue v && v.TryGetValue<bool>(out var b) && b;
        var queue = _queues.Get(text("q"));
        if (queue == _queues.Mix && cmd is "insert" or "remove" or "clear") return;
        switch (cmd)
        {
            // ---------- history and statistics ----------
            case "history": SendHistory(text("text"), text("period")); break;
            case "histPlay":
                if (HistoryAt(number("index")) is { } heard) _ = PlayHeardAsync(heard, null);
                break;
            case "histAdd":
                if (HistoryAt(number("index")) is { } wanted) _ = PlayHeardAsync(wanted, text("q") ?? "auto");
                break;

            case "radio": _ = RadioAsync(Picked(text, number)); break;

            // ---------- queues ----------
            case "repeat":
                if (Enum.TryParse<RepeatMode>(text("mode"), true, out var mode)) _queues.Repeat = mode;
                PushState();
                break;
            case "shuffle": _queues.Shuffle = flag; PushState(); _ = RefreshQueueAsync(); break; // the new order shows at once
            case "insert":
                if (Picked(text, number) is { } dropped)
                {
                    int at = number("at");
                    bool listed = text("q") == "mine" || (_shownId == "auto" ? QueueDrives : true);
                    if (at >= 0 && listed) queue.Insert(dropped, at); else AddToQueue(dropped, text("q"));
                }
                break;
            case "remove" or "clear" when text("q") != "mine" && !QueueDrives:
                _sentQueue = null; _sentTabs.Clear(); // the page took it away already: show the list as it is
                _ = RefreshQueueAsync();
                break;
            case "remove": if (number("index") is >= 0 and var gone) queue.Remove(gone); break;
            case "clear":
                if (queue == _queues.Playing && _media.IsUpcomingActive) _media.Upcoming.Clear();
                queue.Clear();
                break;
            case "libShuffle":
                if (_listTracks.GetValueOrDefault(text("url") ?? "") is { Count: > 0 } all)
                {
                    _queues.Shuffle = true;
                    _playback.Run(() => PlayFromList(text("url")!, Key(all[Random.Shared.Next(all.Count)])));
                }
                break;
            case "libToMine":
                if (_listTracks.GetValueOrDefault(text("url") ?? "") is { Count: > 0 } some)
                {
                    _queues.Mine.AddRange(some);
                    Notice(Loc.T("queue.addedMany", some.Count));
                }
                break;

            // ---------- own playlists ----------
            case "plCreate":
            {
                var name = text("name")?.Trim();
                var p = _own.Create(string.IsNullOrEmpty(name) ? Loc.T("playlist.new") : name, flag ? _queues.Mine.Items : Array.Empty<SourcedTrack>());
                SetCover(p, m);
                SendPlaylists();
                break;
            }
            case "plExport" when _own.Find(text("id")) is { } exported: ExportPlaylist(exported); break;
            case "plImport": _ = ImportPlaylistAsync(); break;
            case "plEdit" when _own.Find(text("id")) is { } edited:
                if (text("name")?.Trim() is { Length: > 0 } renamed) edited.Name = renamed;
                _own.Save();
                SetCover(edited, m);
                SendPlaylists();
                break;
            case "plDelete" when _own.Find(text("id")) is { } deleted:
                _deleted = (deleted, _own.Delete(deleted));
                _listTracks.Remove(OwnPrefix + deleted.Id);
                SendPlaylists();
                Notice(Loc.T("playlist.deleted", deleted.Name), "plUndelete");
                _ = ForgetDeletedLaterAsync(deleted);
                break;
            case "plUndelete" when _deleted is { } back:
                _deleted = null;
                _own.Restore(back.List, back.At);
                SendPlaylists();
                break;
            case "plAdd" when _own.Find(text("id")) is { } target:
                if (Picked(text, number) is { } added)
                {
                    int at = number("at");
                    target.Items.Insert(at >= 0 && at <= target.Items.Count ? at : target.Items.Count, SavedTrack.From(added));
                    OwnChanged(target);
                    Notice(Loc.T("playlist.added", target.Name, added.Original.Title));
                }
                break;
            case "plRemove" when _own.Find(text("id")) is { } from:
                if (number("index") is >= 0 and var i && i < from.Items.Count) { from.Items.RemoveAt(i); OwnChanged(from); }
                break;
            case "plMove" when _own.Find(text("id")) is { } moved:
            {
                int a = number("from"), z = number("to");
                if (a >= 0 && z >= 0 && a < moved.Items.Count && z < moved.Items.Count && a != z)
                {
                    var item = moved.Items[a];
                    moved.Items.RemoveAt(a);
                    moved.Items.Insert(z, item);
                }
                OwnChanged(moved);
                break;
            }

            // ---------- artists ----------
            case "artist": _ = ShowArtistAsync(text("name") ?? "", text("source"), text("url"), text("url") is null || text("from") is not null ? Picked(text, number) : null); break;
            case "artistClose": _artistGen++; _artist = null; break;
            case "artistPlay":
                if (_artist is { Popular.Count: > 0 } shown)
                {
                    int start = Math.Max(0, shown.Popular.ToList().FindIndex(t => Key(t) == text("key")));
                    _playback.Run(() => _queues.Auto.PlayListAsync(shown.Popular, start));
                }
                break;
            case "artistAdd":
                if (_artist?.Popular.FirstOrDefault(t => Key(t) == text("key")) is { } hit) AddToQueue(hit, text("q"));
                break;
            case "follow": _ = FollowAsync(flag); break;
            case "artistMode": OnArtistMode(flag); break;

            // ---------- the services' own sites ----------
            case "site": _ = OpenSiteAsync(text("id") ?? ""); break;
            case "siteBack": try { _site?.Web.GoBack(); } catch { } break;
            case "siteAdd": _ = AddFromSiteAsync(); break;
            case "siteClose": CloseSite(); break;

            // ---------- how it looks ----------
            case "mode": SetMode(text("to")); break;
            case "look":
                _config.Current.Stage.Look = m["look"]?.DeepClone() as JsonObject;
                _config.Save();
                break;
            case "lyricsText": _lyrics.SetText(text("text") ?? ""); break;
        }
    }

    /// <summary>The track a row of the page stands for: from the library, the search, an artist's card or a queue.</summary>
    private SourcedTrack? Picked(Func<string, string?> text, Func<string, int> number)
    {
        var key = text("key");
        switch (text("from"))
        {
            case "lib": return _listTracks.GetValueOrDefault(text("url") ?? "")?.FirstOrDefault(t => Key(t) == key);
            case "search": return _results.Concat(_wordHits.Select(w => w.Track)).FirstOrDefault(t => Key(t) == key);
            case "artist": return _artist?.Popular.FirstOrDefault(t => Key(t) == key);
            case "queue":
                var id = text("fromQ");
                if (id == _shownId && !QueueDrives) return null; // the service's own list
                return number("index") is >= 0 and var i && i < _queues.Get(id).Count ? _queues.Get(id).Items[i] : null;
            case "now": return QueueDrives ? _queues.Playing.Current : null;
            case "history": return HistoryAt(number("index"))?.Track;
            default: return null;
        }
    }

    // ---------- own playlists to a file and back ----------

    private sealed record PlaylistFile(string Format, string Name, List<SavedTrack> Tracks);

    private void ExportPlaylist(OwnPlaylist p)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = string.Concat(p.Name.Split(Path.GetInvalidFileNameChars())),
            Filter = Loc.T("playlist.fileFilter"),
            DefaultExt = ".json",
        };
        if (dialog.ShowDialog(_window) != true) return;
        try
        {
            if (dialog.FilterIndex == 2) // a plain list that any other app or person can read
                File.WriteAllLines(dialog.FileName, p.Items.Select(t => $"{t.Artist} - {t.Title}"));
            else
                File.WriteAllText(dialog.FileName, System.Text.Json.JsonSerializer.Serialize(new PlaylistFile("cueflow-playlist-1", p.Name, p.Items),
                    new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            Notice(Loc.T("playlist.exported", p.Name));
        }
        catch (Exception ex) { Log.Warn($"Playlist export: {ex.Message}"); Notice(Loc.T("playlist.fileFailed")); }
    }

    private async Task ImportPlaylistAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = Loc.T("playlist.openFilter") };
        if (dialog.ShowDialog(_window) != true) return;
        string name = Path.GetFileNameWithoutExtension(dialog.FileName);
        var tracks = new List<SourcedTrack>();
        try
        {
            var text = await File.ReadAllTextAsync(dialog.FileName);
            if (text.TrimStart().StartsWith('{'))
            {
                var file = System.Text.Json.JsonSerializer.Deserialize<PlaylistFile>(text);
                if (file is not null)
                {
                    name = file.Name is { Length: > 0 } n ? n : name;
                    foreach (var t in file.Tracks ?? new())
                        if (t.ToTrack() is { } known) tracks.Add(known);
                        else if (await FindAsync(t.Artist, t.Title) is { } found) tracks.Add(found);
                }
            }
            else
            {
                // "Artist - Title" a line (an .m3u's #EXTINF lines work the same); each song is looked up by its name.
                var lines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0)
                    .Select(l => l.StartsWith("#EXTINF", StringComparison.OrdinalIgnoreCase) && l.IndexOf(',') is var c and > 0 ? l[(c + 1)..] : l)
                    .Where(l => !l.StartsWith('#') && !l.Contains("://") && !l.Contains(":\\")).Take(500).ToList();
                int done = 0;
                foreach (var line in lines)
                {
                    var parts = line.Split(new[] { " - ", " – ", " — " }, 2, StringSplitOptions.TrimEntries);
                    var (artist, title) = parts.Length == 2 ? (parts[0], parts[1]) : ("", line);
                    if (await FindAsync(artist, title) is { } found) tracks.Add(found);
                    if (++done % 10 == 0) Notice(Loc.T("playlist.importing", done, lines.Count));
                }
            }
        }
        catch (Exception ex) { Log.Warn($"Playlist import: {ex.Message}"); Notice(Loc.T("playlist.fileFailed")); return; }
        if (tracks.Count == 0) { Notice(Loc.T("playlist.fileEmpty")); return; }
        _own.Create(name, tracks);
        SendPlaylists();
        Notice(Loc.T("playlist.imported", name, tracks.Count));
    }

    // ---------- history and statistics ----------

    /// <summary>What was listened to (set by the app).</summary>
    public PlayLog? Plays { get; set; }

    private List<Play> _heard = new();

    private Play? HistoryAt(int i) => i >= 0 && i < _heard.Count ? _heard[i] : null;

    private void SendHistory(string? query, string? period)
    {
        if (Plays is null) return;
        _heard = Plays.Find(query, 400);
        var now = DateTimeOffset.Now;
        var since = period switch
        {
            "day" => new DateTimeOffset(now.Date, now.Offset),
            "week" => now.AddDays(-7),
            "year" => now.AddYears(-1),
            "all" => DateTimeOffset.UnixEpoch,
            _ => now.AddMonths(-1),
        };
        var (plays, minutes, artists, tracks) = Plays.Stats(since);
        JsonObject TopRow(PlayLog.Top x) => new() { ["name"] = x.Name, ["artist"] = x.Artist, ["plays"] = x.Plays, ["min"] = Math.Round(x.Minutes), ["art"] = x.Last.Art };
        _window?.Send(new JsonObject
        {
            ["type"] = "history",
            ["items"] = new JsonArray(_heard.Select((p, i) => (JsonNode)new JsonObject
            {
                ["key"] = "h|" + i, ["index"] = i, ["title"] = p.Title, ["artist"] = p.Artist, ["art"] = p.Art, ["dur"] = p.Duration,
                ["service"] = p.Source, ["when"] = p.Time * 1000.0,
            }).ToArray()),
            ["stats"] = new JsonObject
            {
                ["plays"] = plays, ["min"] = Math.Round(minutes),
                ["artists"] = new JsonArray(artists.Select(x => (JsonNode)TopRow(x)).ToArray()),
                ["tracks"] = new JsonArray(tracks.Select(x => (JsonNode)TopRow(x)).ToArray()),
            },
        });
    }

    /// <summary>A heard track again: as it was, or found anew by its name; <paramref name="queue"/> null plays it now.</summary>
    private async Task PlayHeardAsync(Play heard, string? queue)
    {
        var track = heard.Track ?? await FindAsync(heard.Artist, heard.Title);
        if (track is null) { Notice(Loc.T("history.notFound", heard.Title)); return; }
        if (queue is null) _playback.Run(() => PlayResult(track));
        else AddToQueue(track, queue);
    }

    /// <summary>
    /// Endless suggestions from one track: the service's own "more like this" becomes the Auto queue. When that track is
    /// already playing there, it goes on; only what comes after it is replaced.
    /// </summary>
    private async Task RadioAsync(SourcedTrack? seed)
    {
        if (seed is null && _media.Track is { } now) seed = await FindAsync(now.Artist, now.Title);
        if (seed is null) { Notice(Loc.T("radio.none")); return; }
        Notice(Loc.T("radio.making", seed.Original.Title));
        IReadOnlyList<SourcedTrack> found = Array.Empty<SourcedTrack>();
        try
        {
            found = seed.Source == SourcedTrack.Local
                ? _catalogs.Local.AllTracks.Where(t => t.Artist.Equals(seed.Original.Artist, StringComparison.OrdinalIgnoreCase)).Select(t => new SourcedTrack(SourcedTrack.Local, t)).OrderBy(_ => Random.Shared.Next()).ToList()
                : await _catalogs.Library.RecommendAsync(seed);
        }
        catch (Exception ex) { Log.Warn($"Radio: {ex.Message}"); }
        var seen = new HashSet<string> { Key(seed) };
        var more = found.Where(t => seen.Add(Key(t))).ToList();
        if (more.Count == 0) { Notice(Loc.T("radio.none")); return; }
        var auto = _queues.Auto;
        if (QueueDrives && ReferenceEquals(_queues.Playing, auto) && auto.Current is { } c && Key(c) == Key(seed))
        {
            for (int i = auto.Count - 1; i > auto.CurrentIndex; i--) auto.Remove(i);
            auto.AddRange(more);
        }
        else
        {
            var list = new List<SourcedTrack> { seed };
            list.AddRange(more);
            await _queues.Auto.PlayListAsync(list, 0);
        }
        Notice(Loc.T("radio.ready", seed.Original.Title));
    }

    /// <summary>The first search hit of the same title.</summary>
    private async Task<SourcedTrack?> FindAsync(string artist, string title)
    {
        var done = new TaskCompletionSource<SourcedTrack?>();
        await _catalogs.Search.SearchAsync($"{artist} {title}", (found, last) =>
        {
            var hit = found.FirstOrDefault(t => t.Original.Title.Equals(title, StringComparison.OrdinalIgnoreCase)) ?? (last ? found.FirstOrDefault() : null);
            if (hit is not null || last) done.TrySetResult(hit);
        }, now: true);
        return await Task.WhenAny(done.Task, Task.Delay(15000)) == done.Task ? done.Task.Result : null;
    }

    // ---------- own playlists ----------

    private void SetCover(OwnPlaylist p, JsonObject m)
    {
        if (!m.ContainsKey("cover")) return;
        var cover = m["cover"]?.GetValue<string>();
        const string data = "data:image/jpeg;base64,";
        if (cover is null) _own.SetCover(p, null);
        else if (cover.StartsWith(data, StringComparison.Ordinal))
        {
            try { _own.SetPicture(p, Convert.FromBase64String(cover[data.Length..])); }
            catch (Exception ex) { Log.Warn($"Playlist picture: {ex.Message}"); }
        }
        else if (Web(cover) is not null && !cover.StartsWith("https://cueflow.", StringComparison.Ordinal)) _own.SetCover(p, cover);
    }

    private static string? CoverOf(OwnPlaylist p) =>
        p.Cover is { Length: > 0 } c ? Web(c) ?? StageWindow.PictureUrl(c) : Web(p.Items.FirstOrDefault(i => Web(i.Image) is not null)?.Image);

    private void SendPlaylists() => _window?.Send(new JsonObject
    {
        ["type"] = "playlists",
        ["items"] = new JsonArray(_own.All.Select(p => (JsonNode)new JsonObject
        {
            ["id"] = p.Id, ["url"] = OwnPrefix + p.Id, ["kind"] = "own", ["title"] = p.Name, ["art"] = CoverOf(p), ["count"] = p.Items.Count, ["chosen"] = p.Cover is not null,
        }).ToArray()),
    });

    private void OpenOwn(string url)
    {
        if (_own.Find(url[OwnPrefix.Length..]) is not { } p) return;
        _openList = url;
        _reading?.Cancel();
        _sentList = null;
        SendTracks(url, p.Tracks, false);
    }

    private void OwnChanged(OwnPlaylist p)
    {
        _own.Save();
        SendPlaylists();
        if (_openList == OwnPrefix + p.Id) OpenOwn(_openList);
    }

    // ---------- all the liked tracks ----------

    private readonly Dictionary<string, Task> _likedReads = new();

    /// <summary>Goes on in the background even when another list is opened: thousands of tracks take a minute or two.</summary>
    private Task ReadLikedAsync(LibraryList list)
    {
        var known = _listTracks.GetValueOrDefault(list.Url) ?? _catalogs.Library.CachedTracks(list) ?? Array.Empty<SourcedTrack>();
        bool running = _likedReads.TryGetValue(list.Url, out var read) && !read.IsCompleted;
        _sentList = null;
        SendTracks(list.Url, known, true);
        if (running) return read!;
        _mixReads[list.Url] = DateTime.UtcNow;
        return _likedReads[list.Url] = Read();

        async Task Read()
        {
            IReadOnlyList<SourcedTrack> found = Array.Empty<SourcedTrack>();
            try
            {
                found = await _catalogs.Library.GetTracksAsync(list, part =>
                {
                    if (part.Count > (_listTracks.GetValueOrDefault(list.Url)?.Count ?? 0)) SendTracks(list.Url, part, true);
                });
            }
            catch (Exception ex) { Log.Warn($"Liked tracks of {list.Source}: {ex.Message}"); }
            SendTracks(list.Url, found.Count > 0 ? found : _listTracks.GetValueOrDefault(list.Url) ?? known, false);
            if (_playingList is { } p && p.Url == list.Url && found.Count > 0) ContinueList(p.Last, found);
        }
    }

    private bool _likedChecked;

    /// <summary>Once per run: have every service's liked tracks complete before they are asked for.</summary>
    private async Task ReadLikedAsync()
    {
        if (_likedChecked || Environment.GetEnvironmentVariable("CUEFLOW_STAGE_SCRIPT") is not null) return;
        _likedChecked = true;
        await Task.Delay(TimeSpan.FromSeconds(40));
        foreach (var source in WebLibrary.Sources.Where(s => SourcedTrack.ServiceOf(s) is { } service && _web.IsConnected(service)).ToList())
        {
            if (!IsOn) { _likedChecked = false; return; }
            var list = WebLibrary.Liked(source);
            if (!_likedReads.ContainsKey(list.Url)) await ReadLikedAsync(list);
        }
    }

    // ---------- made ready while a track plays ----------

    private SourcedTrack? _ahead;

    private void LookAhead()
    {
        if (!_queues.Playing.IsActive || _media.State != PlayState.Playing || _media.IsUpcomingActive || _media.Position < TimeSpan.FromSeconds(8)) return;
        if (_queues.Playing.Upcoming is not { } next || ReferenceEquals(next, _ahead)) return;
        _ahead = next;
        _ = _lyrics.PrefetchAsync(next.Original);
        if (VideosWanted && !OutOfSight && next.Original.Title.Length > 0 && _finder.Cached(next.Original.Artist, next.Original.Title) is null)
            _ = _finder.SearchAsync(next.Original.Artist, next.Original.Title, next.Original.Duration);
    }

    // ---------- artists ----------

    private ArtistCard? _artist;
    private int _artistGen;

    private async Task ShowArtistAsync(string name, string? source, string? url, SourcedTrack? track)
    {
        int gen = ++_artistGen;
        _artist = null;
        void Waiting() => _window?.Send(new JsonObject { ["type"] = "artist", ["name"] = name, ["loading"] = true, ["source"] = source ?? track?.Source });
        Waiting();
        try
        {
            if (url is null || source is null || source == SourcedTrack.Local)
            {
                var found = await _catalogs.Library.FindArtistAsync(track, name);
                if (gen != _artistGen) return;
                if (found is not { } f) { Failed(); return; }
                (source, url) = f;
                Waiting();
            }
            var card = _catalogs.Library.CachedArtist(url) ?? await _catalogs.Library.GetArtistAsync(source, url);
            if (gen != _artistGen) return;
            if (card is null) { Failed(); return; }
            _artist = card;
            foreach (var a in card.Albums) _lists[a.Url] = a;
            var all = new LibraryList(card.Source, "artist", card.Url, card.Name, card.Image);
            _lists[card.Url] = all;
            SendArtist();
        }
        catch (Exception ex)
        {
            Log.Warn($"Artist {name}: {ex.Message}");
            if (gen == _artistGen) Failed();
        }

        void Failed()
        {
            _window?.Send(new JsonObject { ["type"] = "artist", ["name"] = name, ["failed"] = true });
            Notice(Loc.T("artist.notFound", name));
        }
    }

    private void SendArtist()
    {
        if (_artist is not { } a) return;
        _window?.Send(new JsonObject
        {
            ["type"] = "artist", ["name"] = a.Name, ["source"] = a.Source, ["url"] = a.Url, ["image"] = Web(a.Image), ["banner"] = Web(a.Banner),
            ["listeners"] = a.Listeners, ["followed"] = a.Followed, ["popular"] = Rows(a.Popular),
            ["albums"] = new JsonArray(a.Albums.Select(l => (JsonNode)new JsonObject { ["kind"] = l.Kind, ["url"] = l.Url, ["title"] = l.Title, ["art"] = Web(l.Image) }).ToArray()),
        });
    }

    private async Task FollowAsync(bool on)
    {
        if (_artist is not { } a) return;
        bool ok = false;
        try { ok = await _catalogs.Library.SetFollowedAsync(a.Source, a.Url, on); }
        catch (Exception ex) { Log.Warn($"Follow {a.Name}: {ex.Message}"); }
        if (_artist?.Url != a.Url) return;
        if (ok) { _artist = _artist with { Followed = on }; _listsReadAt.Remove(a.Source); }
        else Notice(Loc.T("artist.followFailed"));
        SendArtist();
    }

    // ---------- a service's own site ----------

    private WebPlayerSession? _site;
    private int _siteGen;

    private async Task OpenSiteAsync(string source)
    {
        if (SourcedTrack.ServiceOf(source) is not { } service || _window is null) return;
        CloseSite();
        int gen = ++_siteGen;
        _window.Send(new JsonObject { ["type"] = "site", ["open"] = true, ["source"] = source, ["name"] = service.Name });
        bool playsThere = _web.Get(service) is { Playing: true };
        var session = await _web.EnsureAsync(service);
        if (gen != _siteGen) return; // closed meanwhile
        if (session is null || _window is null)
        {
            _window?.Send(new JsonObject { ["type"] = "site", ["open"] = false });
            Notice(Loc.T("queue.serviceFailed", service.Name));
            return;
        }
        // Start at the service's front page, where its suggestions are; its music goes on meanwhile.
        session.PreparedUrl = null;
        if (playsThere && service.Id != "ytmusic") session.Send("open", new Uri(service.Home).GetLeftPart(UriPartial.Path));
        else if (!playsThere && session.HasMedia) session.Navigate(service.Home);
        _site = session;
        _window.ShowSite(session);
    }

    private void CloseSite()
    {
        _siteGen++;
        var s = _site;
        _site = null;
        _window?.HideSite();
        _window?.Send(new JsonObject { ["type"] = "site", ["open"] = false });
        if (s is not null && !s.Playing && !ReferenceEquals(_media.Web?.ActiveSession, s)) _web.Close(s.Service);
    }

    /// <summary>The track on the open page goes to the owner's queue; from an album or playlist, all its tracks.</summary>
    private async Task AddFromSiteAsync()
    {
        if (_site is not { } s) return;
        var source = s.Service.Id == "spotifyweb" ? SourcedTrack.Spotify : s.Service.Id;
        void Told(string t) => _window?.Send(new JsonObject { ["type"] = "site", ["open"] = true, ["source"] = source, ["name"] = s.Service.Name, ["note"] = t });
        try
        {
            var page = JsonNode.Parse(await s.Web.ExecuteScriptAsync(WebLibrary.DescribePage));
            string Str(string n) => page?[n]?.GetValue<string>() ?? "";
            var what = WebLibrary.Describe(source, Str("url"), Str("title"), Str("artist"), Str("art") is { Length: > 0 } art ? art : null);
            if (what?.Track is { } track && track.Original.Title.Length > 0)
            {
                _queues.Mine.Add(track);
                Told(Loc.T("queue.addedMine", track.Original.Title));
            }
            else if (what?.List is { } list)
            {
                Told(Loc.T("site.reading"));
                var tracks = await _catalogs.Library.GetTracksAsync(list);
                _queues.Mine.AddRange(tracks);
                Told(tracks.Count > 0 ? Loc.T("queue.addedMany", tracks.Count) : Loc.T("site.nothing"));
            }
            // Nothing in particular is open: take what plays there.
            else if (s is { Playing: true, HasMedia: true } && WebLibrary.Describe(source, s.Url, s.Title, s.Artist, s.Artwork, s.Explicit)?.Track is { } playing)
            {
                _queues.Mine.Add(playing);
                Told(Loc.T("queue.addedMine", playing.Original.Title));
            }
            else Told(Loc.T("site.nothing"));
        }
        catch (Exception ex)
        {
            Log.Warn($"Site {s.Service.Name}: {ex.Message}");
            Told(Loc.T("site.nothing"));
        }
    }
}
