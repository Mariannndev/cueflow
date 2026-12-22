using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cueflow.Core;
using Cueflow.Media.Catalog;

namespace Cueflow.Streaming;

/// <summary>
/// A list of tracks on a service: "liked", "playlist", "album" (by <paramref name="Artist"/>) or "artist" (then: all the artist's tracks).
/// </summary>
internal sealed record LibraryList(string Source, string Kind, string Url, string Title, string? Image, string Artist = "");

/// <summary>
/// The owner's library in Spotify, SoundCloud and YouTube Music: playlists, liked tracks, followed artists, search and
/// "more like this". It is read off the service's own pages, opened hidden with the owner's sign-in, the way a person
/// would scroll through them. The last lists are kept in %USERPROFILE%\Cueflow\library so they show at once next time.
/// </summary>
internal sealed partial class WebLibrary
{
    private const int MaxTracks = 20000;
    private static readonly string CacheDir = Core.AppFolders.In("library");

    private readonly WebPlayerHost _host;

    public WebLibrary(WebPlayerHost host) => _host = host;

    public WebPlayerHost Host => _host;

    public static readonly IReadOnlyList<string> Sources = new[] { SourcedTrack.Spotify, SourcedTrack.YouTubeMusic, SourcedTrack.SoundCloud };

    public Task<bool?> IsSignedInAsync(string source) =>
        SourcedTrack.ServiceOf(source) is { } s ? _host.IsSignedInAsync(s) : Task.FromResult<bool?>(null);

    /// <summary>Signed in as the host last noted it (kept in memory, no cookie read).</summary>
    public bool IsConnected(string source) => SourcedTrack.ServiceOf(source) is { } s && _host.IsConnected(s);

    // ---------- what is in the library ----------

    public static LibraryList Liked(string source) => new(source, "liked", source switch
    {
        SourcedTrack.Spotify => "https://open.spotify.com/collection/tracks",
        SourcedTrack.YouTubeMusic => "https://music.youtube.com/playlist?list=LM",
        _ => "https://soundcloud.com/you/likes",
    }, Loc.T("library.liked"), null);

    public IReadOnlyList<LibraryList>? CachedLists(string source) => LoadCache<List<LibraryList>>("lists|" + source);

    /// <summary>Playlists and followed artists.</summary>
    public async Task<IReadOnlyList<LibraryList>> GetListsAsync(string source)
    {
        var pages = source switch
        {
            SourcedTrack.Spotify => new[] { ("", "https://open.spotify.com/collection/tracks", SpotifySidebar) },
            SourcedTrack.YouTubeMusic => new[]
            {
                ("playlist", "https://music.youtube.com/library/playlists", YouTubePlaylists),
                ("artist", "https://music.youtube.com/library/subscriptions", YouTubeArtists),
            },
            _ => new[]
            {
                ("playlist", "https://soundcloud.com/you/sets", SoundCloudTiles),
                ("artist", "https://soundcloud.com/you/following", SoundCloudUsers),
            },
        };
        // The service's own mixes for the owner, from its home page.
        var home = source switch
        {
            SourcedTrack.Spotify => ("mix", "https://open.spotify.com/", SpotifyMixes),
            SourcedTrack.YouTubeMusic => ("mix", "https://music.youtube.com/", YouTubeMixes),
            _ => ("mix", "https://soundcloud.com/discover", SoundCloudMixes),
        };
        pages = pages.Append(home).ToArray();
        var read = await Task.WhenAll(pages.Select(p => ReadAsync(p.Item2, p.Item3, p.Item1 == "mix" ? 40 : 300, null)));
        var lists = new List<LibraryList>();
        for (int i = 0; i < pages.Length; i++)
            foreach (var r in read[i])
                lists.Add(new LibraryList(source, r.Kind.Length > 0 ? r.Kind : pages[i].Item1, r.Id, r.Title, r.Art));
        if (lists.Count > 0) SaveCache("lists|" + source, lists);
        return lists;
    }

    public IReadOnlyList<SourcedTrack>? CachedTracks(LibraryList list)
    {
        var key = "tracks|" + list.Url;
        List<Row>? rows;
        lock (TracksInMemory)
        {
            if (TracksInMemory.TryGetValue(key, out var hit))
            {
                if (hit.Tracks is not null || hit.Rows is null) return hit.Tracks;
                rows = hit.Rows;
            }
            else rows = null;
        }
        rows ??= LoadCache<List<Row>>(key);
        var tracks = rows?.Select(r => ToTrack(list.Source, r)).ToList();
        lock (TracksInMemory)
        {
            if (TracksInMemory.Count >= MaxTracksInMemory && !TracksInMemory.ContainsKey(key)) TracksInMemory.Clear();
            TracksInMemory[key] = (null, tracks);
        }
        return tracks;
    }

    /// <summary>Tracks of a list; <paramref name="partial"/> gets what is there so far while the page is still being scrolled.</summary>
    public async Task<IReadOnlyList<SourcedTrack>> GetTracksAsync(LibraryList list, Action<IReadOnlyList<SourcedTrack>>? partial = null, CancellationToken cancel = default)
    {
        var (url, script) = (list.Source, list.Kind) switch
        {
            (SourcedTrack.Spotify, "artist") => (list.Url.TrimEnd('/') + "/discography/all", SpotifyAllGrids),
            (SourcedTrack.Spotify, _) => (list.Url, SpotifyFirstGrid),
            (SourcedTrack.YouTubeMusic, _) => (list.Url, YouTubeRows),
            (_, "artist") => (list.Url.TrimEnd('/') + "/tracks", SoundCloudSounds),
            (_, "liked") => (list.Url, SoundCloudTiles),
            _ => (list.Url, SoundCloudSetTracks),
        };
        if (list is { Source: SourcedTrack.YouTubeMusic, Kind: "artist" })
        {
            // The artist page shows five songs and a link to the list of all of them.
            var all = await ReadAsync(url, YouTubeAllSongsLink, 1, null, cancel);
            if (all.Count > 0) url = all[0].Id;
        }
        // Liked tracks stand newest first: with a full list from last time, only what is above it has to be read.
        var key = "tracks|" + list.Url;
        var known = list.Kind == "liked" && CacheAge("full|" + list.Url) < TimeSpan.FromDays(7) ? LoadCache<List<Row>>(key) : null;
        if (known is { Count: > 60 })
        {
            var ids = known.Select(r => r.Id).ToHashSet();
            int total = 0;
            var top = await ReadAsync(url, script, MaxTracks, null, cancel, enough: (rows, all) => { total = all; return rows.Count >= 30 && rows.TakeLast(25).All(r => ids.Contains(r.Id)); });
            if (cancel.IsCancellationRequested || top.Count == 0) return Tracks(list, known);
            var seen = top.Select(r => r.Id).ToHashSet();
            var merged = top.Concat(known.Where(r => !seen.Contains(r.Id))).ToList();
            // Some rows of the site can't be read (tracks no longer available): the last full read tells how many.
            var full = LoadCache<List<int>>("full|" + list.Url);
            int unread = full is [var count, var all] && all > count ? all - count : 0;
            if (total == 0 || Math.Abs(total - unread - merged.Count) <= Math.Max(3, total / 200))
            {
                SaveCache(key, merged);
                return Tracks(list, merged);
            }
            Log.Info($"Library: {list.Url} has {total} tracks, known are {merged.Count}: reading all of it again");
        }
        void Partial(List<Row> rows) => partial?.Invoke(Tracks(list, rows));
        var began = DateTime.UtcNow;
        int expected = 0;
        var found = await ReadAsync(url, script, MaxTracks, partial is null ? null : Partial, cancel, enough: (_, all) => { expected = all; return false; });
        if (found.Count > 0 && !cancel.IsCancellationRequested)
        {
            SaveCache(key, found);
            if (list.Kind == "liked") SaveCache("full|" + list.Url, new List<int> { found.Count, expected });
            if (found.Count > 100) Log.Info($"Library: {found.Count} tracks{(expected > 0 ? " of " + expected : "")} from {list.Url} in {(DateTime.UtcNow - began).TotalSeconds:0} s");
        }
        return Tracks(list, found);
    }

    private static List<SourcedTrack> Tracks(LibraryList list, List<Row> rows) =>
        rows.Where(r => r.Kind is "" or "track").Select(r => ToTrack(list.Source, list.Kind switch
        {
            "artist" when r.Artist.Length == 0 => r with { Artist = list.Title },
            "album" => r with { Artist = r.Artist.Length == 0 ? list.Artist : r.Artist, Art = r.Art ?? list.Image },
            _ => r,
        })).ToList();

    /// <summary>The service's own search; <paramref name="partial"/> gets the rows as soon as they are there, before their covers.</summary>
    public async Task<IReadOnlyList<SourcedTrack>> SearchAsync(string source, string query, Action<IReadOnlyList<SourcedTrack>>? partial = null, bool now = false, CancellationToken cancel = default)
    {
        var q = Uri.EscapeDataString(query);
        var (url, script) = source switch
        {
            SourcedTrack.Spotify => ($"https://open.spotify.com/search/{q}/tracks", SpotifyFirstGrid),
            SourcedTrack.YouTubeMusic => ($"https://music.youtube.com/search?q={q}", YouTubeRows),
            _ => ($"https://soundcloud.com/search/sounds?q={q}", SoundCloudSearchRows),
        };
        List<SourcedTrack> Tracks(List<Row> rows) => rows.Select(r => ToTrack(source, r)).ToList();
        return Tracks(await ReadAsync(url, script, 15, partial is null ? null : rows => partial(Tracks(rows)), cancel, scroll: false, now: now));
    }

    /// <summary>Tracks the service suggests after <paramref name="seed"/> (keeps the queue from running out).</summary>
    public async Task<IReadOnlyList<SourcedTrack>> RecommendAsync(SourcedTrack seed)
    {
        var url = PageUrl(seed);
        if (url is null) return Array.Empty<SourcedTrack>();
        var (page, script) = seed.Source switch
        {
            SourcedTrack.Spotify => (url, SpotifyRecommended),
            SourcedTrack.YouTubeMusic => ($"{url}&list=RDAMVM{url[(url.IndexOf("v=", StringComparison.Ordinal) + 2)..]}", YouTubeQueue),
            _ => (url.Split('?')[0].TrimEnd('/') + "/recommended", SoundCloudSounds),
        };
        return (await ReadAsync(page, script, 25, null, scroll: false)).Select(r => ToTrack(seed.Source, r)).ToList();
    }

    /// <summary>The track's page on the service's site; null for local files.</summary>
    public static string? PageUrl(SourcedTrack t) => t.Source switch
    {
        SourcedTrack.Spotify => "https://open.spotify.com/track/" + t.Original.Id.Split(':', '/')[^1].Split('?')[0],
        SourcedTrack.YouTubeMusic or SourcedTrack.SoundCloud => t.Original.Id,
        _ => null,
    };

    /// <summary>Tests: liked tracks, as if they had been read before.</summary>
    internal static void PutLiked(string source, params (string Id, string Title, string Artist, string Length)[] tracks) =>
        SaveCache("tracks|" + Liked(source).Url, tracks.Select(t => new Row(t.Id, t.Title, t.Artist, t.Length, null, "track")).ToList());

    private static SourcedTrack ToTrack(string source, Row r) => new(source, new CatalogTrack(
        source == SourcedTrack.Spotify ? "spotify:track:" + r.Id.Split('/')[^1] : r.Id,
        r.Title, r.Artist, "", ParseTime(r.Dur), r.Art, Explicit: r.Explicit));

    private static TimeSpan ParseTime(string s)
    {
        double total = 0;
        foreach (var part in s.Split(':'))
        {
            if (!int.TryParse(part, out var n)) return TimeSpan.Zero;
            total = total * 60 + n;
        }
        return TimeSpan.FromSeconds(total);
    }

    // ---------- reading a page ----------

    private sealed record Row(string Id, string Title, string Artist, string Dur, string? Art, string Kind, bool Explicit = false);
    private sealed record Answer(List<Row> Items, bool Done, int Total);

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private async Task<List<Row>> ReadAsync(string url, string collect, int max, Action<List<Row>>? partial, CancellationToken cancel = default, bool scroll = true, Func<List<Row>, int, bool>? enough = null, bool now = false)
    {
        var script = Frame.Replace("/*COLLECT*/", collect).Replace("/*MAX*/", max.ToString()).Replace("/*SCROLL*/", scroll ? "true" : "false");
        var last = new List<Row>();
        var at = new Dictionary<string, int>();
        var told = DateTime.MinValue;
        await _host.ReadListAsync(url, script, json =>
        {
            // Each answer holds only the rows that are new, or got their cover, since the one before.
            var answer = JsonSerializer.Deserialize<Answer>(json, Json);
            if (answer is null) return false;
            foreach (var r in answer.Items)
                if (at.TryGetValue(r.Id, out var i)) last[i] = r;
                else if (last.Count < max) { at[r.Id] = last.Count; last.Add(r); }
            bool done = answer.Done || enough?.Invoke(last, answer.Total) == true;
            if (!done && answer.Items.Count > 0 && partial is not null && DateTime.UtcNow - told > TimeSpan.FromSeconds(last.Count < 100 ? 0.4 : 2))
            {
                told = DateTime.UtcNow;
                partial(last.ToList());
            }
            return done;
        }, scroll && max > 50 ? TimeSpan.FromMinutes(12) : TimeSpan.FromSeconds(14), cancel, now);
        if (last.Count == 0 && !cancel.IsCancellationRequested) Log.Info($"Library: nothing read from {new Uri(url).GetLeftPart(UriPartial.Path)}");
        return last;
    }

    // Runs every quarter of a second: collects the rows that are on the page now, then scrolls on for more.
    // Long lists only keep the visible rows in the page, so rows are gathered over the whole way down.
    private const string Frame = """
        (() => {
          const L = window.__cueflowList ??= { map: new Map(), idle: 0, t0: Date.now(), total: 0 };
          const fresh = new Set();
          const MAX = /*MAX*/, SCROLL = /*SCROLL*/, before = L.map.size;
          const text = (e) => (e?.innerText || e?.textContent || '').replace(/\s+/g, ' ').trim();
          const abs = (h) => new URL(h, location.origin).href;
          const bg = (e) => { const m = /url\("?(.*?)"?\)/.exec(e?.style?.backgroundImage || ''); return m ? m[1].replace(/-t\d+x\d+\./, '-t500x500.') : null; };
          const add = (r) => { const known = L.map.get(r.id); if (known) { if ((!known.art && r.art) || (!known.explicit && r.explicit)) { known.art ||= r.art || null; known.explicit ||= !!r.explicit; fresh.add(known); } return; } if (r.id && r.title) { const x = { id: r.id, title: r.title, artist: r.artist || '', dur: r.dur || '', art: r.art || null, kind: r.kind || '', explicit: !!r.explicit }; L.map.set(r.id, x); fresh.add(x); } };
          let rows = [];
          try { /*COLLECT*/ } catch (e) { L.error = String(e); }
          let end = true;
          L.idle = L.map.size > before ? 0 : L.idle + 1;
          if (SCROLL && rows.length && L.map.size < MAX) {
            let box = rows[rows.length - 1].parentElement;
            while (box && !(box.scrollHeight > box.clientHeight + 40 && /auto|scroll/.test(getComputedStyle(box).overflowY))) box = box.parentElement;
            box = box || document.scrollingElement;
            end = box.scrollTop + box.clientHeight >= box.scrollHeight - 8;
            // Rows that are still loading must not be scrolled past: go on once something new came, or after a second.
            if (L.idle === 0 || L.idle % 4 === 0) box.scrollTop += box.clientHeight * 0.8;
          }
          // Covers load only once their row is on screen: walk down the rows until each has one (3 s at most).
          const bare = !SCROLL && rows.length > 0 && L.idle < 12 && [...L.map.values()].some(r => !r.art);
          if (bare) rows[Math.min(rows.length - 1, L.idle * 3)].scrollIntoView({ block: 'center' });
          const done = !bare && (L.map.size >= MAX || (L.map.size ? L.idle >= (SCROLL ? (end ? 10 : 60) : 3) : Date.now() - L.t0 > 10000));
          return { items: [...fresh], done, total: L.total };
        })()
        """;

    // "2 713 songs" in the head of a list.
    private const string SpotifyTotal = """
        L.total ||= +((/(\d[\d\s.,\u00a0\u202f]*)\s*(?:songs?|піс|трек)/i.exec(document.querySelector('main [data-testid=entity-header]')?.innerText || document.querySelector('main section')?.innerText?.slice(0, 400) || '') || [])[1] || '').replace(/\D/g, '') || 0;

        """;

    private const string SpotifyTrackRows = """
        const expRe = /explicit|нецензур|ненорматив|віков|explizit|explicite|explícit|неприст|sansür|露骨|무삭제/i;
        const spExp = (r) => !!r.querySelector('[data-testid*="explicit" i]') || [...r.querySelectorAll('[aria-label], [title], [data-testid=tag]')].some(s => !s.closest('a, button') && (expRe.test((s.getAttribute('aria-label') || '') + ' ' + (s.title || '')) || (s.tagName === 'SPAN' && text(s) === 'E')));
        for (const r of rows) {
          const a = r.querySelector('a[href*="/track/"]');
          if (!a) continue;
          let img = r.querySelector('img'), up = r.parentElement;
          while (!img && up && up.tagName !== 'MAIN') { img = up.querySelector('img[src*="i.scdn.co"]'); up = up.parentElement; }
          add({ id: abs(a.getAttribute('href')), title: text(a),
                artist: [...r.querySelectorAll('a[href*="/artist/"]')].map(text).join(', '),
                dur: (r.innerText.match(/\b\d+:\d\d(?::\d\d)?\b/g) || []).pop(),
                art: img ? img.src.replace(/ab67616d0000(4851|1e02)/, 'ab67616d0000b273') : null,
                explicit: spExp(r) });
        }
        """;

    private const string SpotifyFirstGrid = SpotifyTotal + "rows = [...(document.querySelector('main [role=grid]')?.querySelectorAll('[data-testid=tracklist-row]') || [])];" + SpotifyTrackRows;
    private const string SpotifyAllGrids = "rows = [...document.querySelectorAll('main [data-testid=tracklist-row]')];" + SpotifyTrackRows;

    // A track page lists the suggestions first, then the artist's popular tracks.
    private const string SpotifyRecommended = "rows = [...document.querySelectorAll('main [role=grid]')].slice(0, 2).flatMap(g => [...g.querySelectorAll('[data-testid=tracklist-row]')]);" + SpotifyTrackRows;

    private const string SpotifySidebar = """
        rows = [...document.querySelectorAll('#Desktop_LeftSidebar_Id [aria-labelledby^="listrow-title-spotify:"]')];
        for (const r of rows) {
          const uri = r.getAttribute('aria-labelledby').split(' ')[0].replace('listrow-title-', '');
          const p = uri.split(':'), kind = p[1];
          if (!['playlist', 'album', 'artist'].includes(kind)) continue;
          add({ id: `https://open.spotify.com/${kind}/${p[2]}`, title: text(document.getElementById('listrow-title-' + uri)), art: r.querySelector('img')?.src, kind: kind === 'artist' ? 'artist' : 'playlist' });
        }
        """;

    private const string SoundCloudTiles = """
        rows = [...document.querySelectorAll('.badgeList__item')];
        for (const r of rows) {
          const a = r.querySelector('a.playableTile__artworkLink');
          if (!a) continue;
          const set = a.getAttribute('href').includes('/sets/');
          const name = [...r.querySelectorAll('a')].find(x => x !== a && x.getAttribute('href') === a.getAttribute('href'));
          add({ id: abs(a.getAttribute('href')).split('?')[0], title: text(name), artist: text(r.querySelector('.playableTile__usernameHeading')), art: bg(r.querySelector('span.sc-artwork')), kind: set ? 'playlist' : 'track' });
        }
        """;

    // Made by Spotify for this listener: the daily mixes, Discover Weekly, daylist, Blends, Release Radar.
    private const string SpotifyMixes = """
        // 37i9dQZF1E…, 37i9dQZEVX…, 37i9dQZF1F… are made for one listener; 37i9dQZF1DX… are the editors' lists for everyone.
        rows = [...document.querySelectorAll('main a[href^="/playlist/37i9dQZF1E"], main a[href^="/playlist/37i9dQZEVX"], main a[href^="/playlist/37i9dQZF1F"]')];
        for (const a of rows) {
          const card = a.closest('[data-encore-id=card], [role=group], div[draggable]') || a.parentElement;
          const title = text(a) || text(card?.querySelector('[data-encore-id=cardTitle], p, span'));
          add({ id: abs(a.getAttribute('href')).split('?')[0], title, art: card?.querySelector('img')?.src, kind: 'mix' });
        }
        """;

    // YouTube Music's mixes for this listener (Supermix, My Mix, Discover, Replay, Recap): lists that start with RD or LR.
    private const string YouTubeMixes = """
        rows = [...document.querySelectorAll('ytmusic-two-row-item-renderer')];
        for (const r of rows) {
          const h = r.querySelector('a')?.getAttribute('href') || '', m = /list=((RD|LR)[\w-]+)/.exec(h);
          if (!m || /^RDAMVM|^RDAO/.test(m[1])) continue;
          const img = r.querySelector('img')?.src || '';
          add({ id: 'https://music.youtube.com/playlist?list=' + m[1], title: text(r.querySelector('.title')), art: img.startsWith('http') ? img : null, kind: 'mix' });
        }
        """;

    // SoundCloud's own sets for this listener on Discover: Mixed for you, Your moods, the artists' stations.
    private const string SoundCloudMixes = """
        rows = [...document.querySelectorAll('a[href*="/discover/sets/"]')];
        for (const a of rows) {
          const tile = a.closest('.playableTile, li, .systemPlaylistTile') || a.parentElement;
          const title = text(a) || text(tile?.querySelector('.playableTile__heading, .systemPlaylistTile__title, a[href*="/discover/sets/"]:not(:empty)')) || a.getAttribute('aria-label') || a.title;
          add({ id: abs(a.getAttribute('href')).split('?')[0], title, art: bg(tile?.querySelector('span.sc-artwork')), kind: 'mix' });
        }
        """;

    private const string SoundCloudUsers = """
        rows = [...document.querySelectorAll('.badgeList__item')];
        for (const r of rows) {
          const a = r.querySelector('a.userBadgeListItem__heading');
          if (a) add({ id: abs(a.getAttribute('href')), title: text(a), art: bg(r.querySelector('span.sc-artwork')) });
        }
        """;

    private const string SoundCloudSoundRows = """
        for (const r of rows) {
          const a = r.querySelector('a.soundTitle__title');
          if (a && !a.getAttribute('href').includes('/sets/')) add({ id: abs(a.getAttribute('href')).split('?')[0], title: text(a), artist: text(r.querySelector('.soundTitle__username')), art: bg(r.querySelector('span.sc-artwork')) });
        }
        """;

    private const string SoundCloudSounds = "rows = [...document.querySelectorAll('.soundList__item')];" + SoundCloudSoundRows;
    private const string SoundCloudSearchRows = "rows = [...document.querySelectorAll('li.searchList__item')];" + SoundCloudSoundRows;

    private const string SoundCloudSetTracks = """
        rows = [...document.querySelectorAll('.trackList__item, .systemPlaylistTrackList__item')];
        for (const r of rows) {
          const a = r.querySelector('a.trackItem__trackTitle');
          if (a) add({ id: abs(a.getAttribute('href')).split('?')[0], title: text(a), artist: text(r.querySelector('.trackItem__username')), art: bg(r.querySelector('span.sc-artwork')) });
        }
        """;

    private const string YouTubeHelpers = """
        const thumb = (t) => { const l = (t?.musicThumbnailRenderer || t?.croppedSquareThumbnailRenderer || t)?.thumbnail?.thumbnails || t?.thumbnails || []; return l.length ? l[l.length - 1].url.replace(/=w\d+-h\d+/, '=w544-h544') : null; };
        const runs = (t) => t?.runs || [];
        const ytExp = (d, r) => (d?.badges || []).some(b => /EXPLICIT/i.test(b?.musicInlineBadgeRenderer?.icon?.iconType || '')) || [...(r?.querySelectorAll('ytmusic-inline-badge-renderer') || [])].some(b => /EXPLICIT/i.test(b.data?.icon?.iconType || '') || /explicit|нецензур|ненорматив|віков|explizit|explicite|explícit/i.test((b.getAttribute('aria-label') || '') + ' ' + (b.title || '') + ' ' + (b.querySelector('[aria-label]')?.getAttribute('aria-label') || '')));
        """;

    private const string YouTubeRows = YouTubeHelpers + """
        rows = [...document.querySelectorAll('ytmusic-responsive-list-item-renderer')];
        for (const r of rows) {
          const d = r.data || {};
          const col = (i) => runs(d.flexColumns?.[i]?.musicResponsiveListItemFlexColumnRenderer?.text);
          const v = d.playlistItemData?.videoId || col(0)[0]?.navigationEndpoint?.watchEndpoint?.videoId;
          if (!v) continue;
          const artists = col(1).filter(x => (x.navigationEndpoint?.browseEndpoint?.browseId || '').startsWith('UC')).map(x => x.text);
          const times = [...runs(d.fixedColumns?.[0]?.musicResponsiveListItemFixedColumnRenderer?.text), ...col(1)].map(x => x.text.trim()).filter(x => /^\d+:\d\d(:\d\d)?$/.test(x));
          add({ id: 'https://music.youtube.com/watch?v=' + v, title: col(0).map(x => x.text).join(''), artist: artists.join(', ') || col(1)[0]?.text, dur: times[0], art: thumb(d.thumbnail), explicit: ytExp(d, r) });
        }
        """;

    private const string YouTubeQueue = YouTubeHelpers + """
        rows = [...document.querySelectorAll('ytmusic-player-queue-item')];
        const names = new Set([...L.map.values()].map(x => x.title));
        for (const r of rows) {
          const d = r.data || {}, title = runs(d.title).map(x => x.text).join('');
          if (!d.videoId || names.has(title)) continue; // the song and its video version come in pairs
          names.add(title);
          add({ id: 'https://music.youtube.com/watch?v=' + d.videoId, title, artist: runs(d.shortBylineText).map(x => x.text).join(''), dur: runs(d.lengthText)[0]?.text, art: thumb(d.thumbnail), explicit: ytExp(d, r) });
        }
        """;

    private const string YouTubePlaylists = YouTubeHelpers + """
        rows = [...document.querySelectorAll('ytmusic-two-row-item-renderer')];
        for (const r of rows) {
          const d = r.data || {}, id = d.navigationEndpoint?.browseEndpoint?.browseId || '';
          if (id.startsWith('VL') && id !== 'VLLM') add({ id: 'https://music.youtube.com/playlist?list=' + id.slice(2), title: runs(d.title).map(x => x.text).join(''), art: thumb(d.thumbnailRenderer) });
        }
        """;

    private const string YouTubeArtists = YouTubeHelpers + """
        rows = [...document.querySelectorAll('ytmusic-responsive-list-item-renderer')];
        for (const r of rows) {
          const d = r.data || {}, id = d.navigationEndpoint?.browseEndpoint?.browseId || '';
          if (id.startsWith('UC')) add({ id: 'https://music.youtube.com/channel/' + id, title: runs(d.flexColumns?.[0]?.musicResponsiveListItemFlexColumnRenderer?.text).map(x => x.text).join(''), art: thumb(d.thumbnail) });
        }
        """;

    private const string YouTubeAllSongsLink = """
        const link = document.querySelector('ytmusic-shelf-renderer a[href*="playlist?list="]');
        if (link) add({ id: abs('/' + link.getAttribute('href').replace(/^\//, '')), title: 'all' });
        """;

    // ---------- kept between runs ----------

    private static string CachePath(string key) =>
        Path.Combine(CacheDir, Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key)))[..20].ToLowerInvariant() + ".json");

    private static TimeSpan CacheAge(string key) => File.Exists(CachePath(key)) ? DateTime.UtcNow - File.GetLastWriteTimeUtc(CachePath(key)) : TimeSpan.MaxValue;

    private static T? LoadCache<T>(string key) where T : class
    {
        try { return File.Exists(CachePath(key)) ? JsonSerializer.Deserialize<T>(File.ReadAllText(CachePath(key))) : null; }
        catch { return null; }
    }

    // Track lists are asked for again and again (every time a list or the liked tracks show): once read, they stay in
    // memory and are only read from disk the first time. SaveCache refreshes the entry when that key is written.
    private const int MaxTracksInMemory = 32;
    private static readonly Dictionary<string, (List<Row>? Rows, IReadOnlyList<SourcedTrack>? Tracks)> TracksInMemory = new();

    private static void SaveCache<T>(string key, T value)
    {
        try
        {
            Directory.CreateDirectory(CacheDir);
            var tmp = CachePath(key) + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(value));
            File.Move(tmp, CachePath(key), overwrite: true);
        }
        catch (Exception ex) { Log.Warn($"Library cache: {ex.Message}"); }
        // The copy in memory follows what was written (even when the file could not be).
        if (value is List<Row> rows && key.StartsWith("tracks|", StringComparison.Ordinal))
        {
            lock (TracksInMemory)
            {
                if (TracksInMemory.Count >= MaxTracksInMemory && !TracksInMemory.ContainsKey(key)) TracksInMemory.Clear();
                TracksInMemory[key] = (rows.ToList(), null);
            }
        }
    }
}
