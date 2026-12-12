using System.Text.Json;
using Cueflow.Core;
using Cueflow.Media.Catalog;

namespace Cueflow.Streaming;

/// <summary>An artist's page on a service, as a card.</summary>
internal sealed record ArtistCard(string Source, string Url, string Name, string? Image, string? Banner, string Listeners, bool? Followed,
    IReadOnlyList<SourcedTrack> Popular, IReadOnlyList<LibraryList> Albums);

/// <summary>Artists' pages, the words of a song, and what page the owner has open.</summary>
internal sealed partial class WebLibrary
{
    private sealed record ArtistPage(string Name, string? Image, string? Banner, string? Listeners, bool? Followed, List<Row>? Popular, List<AlbumRow>? Albums);
    private sealed record AlbumRow(string Id, string Title, string? Sub, string? Art);
    private sealed record ArtistLink(string Name, string Url);

    private readonly Dictionary<string, (DateTime At, ArtistCard Card)> _artists = new();
    private readonly Dictionary<string, (string Source, string Url)> _artistUrls = new();

    /// <summary>The page of <paramref name="name"/>: from the track they play on, or found by name on Spotify.</summary>
    public async Task<(string Source, string Url)?> FindArtistAsync(SourcedTrack? track, string name)
    {
        var source = track?.Source is { } s && Sources.Contains(s) ? s : SourcedTrack.Spotify;
        var key = source + "|" + (source == SourcedTrack.SoundCloud ? track?.Original.Id : name.ToLowerInvariant());
        if (_artistUrls.TryGetValue(key, out var known)) return known;
        string? url = null;
        if (track is not null && source == track.Source && PageUrl(track) is { } page)
        {
            if (source == SourcedTrack.SoundCloud)
            {
                var path = new Uri(page).AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
                if (path.Length > 0) url = "https://soundcloud.com/" + path[0];
            }
            else
            {
                var links = await ReadJsonAsync<List<ArtistLink>>(page, source == SourcedTrack.Spotify ? SpotifyTrackArtists : YouTubeTrackArtists, 12);
                url = (links?.FirstOrDefault(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? links?.FirstOrDefault())?.Url;
            }
        }
        if (url is null)
        {
            source = SourcedTrack.Spotify;
            var found = await ReadJsonAsync<List<ArtistLink>>($"https://open.spotify.com/search/{Uri.EscapeDataString(name)}/artists", SpotifyFoundArtists, 12);
            url = (found?.FirstOrDefault(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? found?.FirstOrDefault())?.Url;
        }
        if (url is null) return null;
        _artistUrls[key] = (source, url);
        return (source, url);
    }

    public ArtistCard? CachedArtist(string url) => _artists.TryGetValue(url, out var a) && DateTime.UtcNow - a.At < TimeSpan.FromMinutes(30) ? a.Card : null;

    public async Task<ArtistCard?> GetArtistAsync(string source, string url)
    {
        var (page, script) = source switch
        {
            SourcedTrack.Spotify => (url, SpotifyArtist),
            SourcedTrack.YouTubeMusic => (url, YouTubeArtist),
            _ => (url.TrimEnd('/') + "/popular-tracks", SoundCloudArtist),
        };
        var albums = source == SourcedTrack.SoundCloud ? ReadJsonAsync<List<AlbumRow>>(url.TrimEnd('/') + "/albums", SoundCloudAlbums, 10) : null;
        var p = await ReadJsonAsync<ArtistPage>(page, Helpers + script, 16);
        if (p is null || p.Name.Length == 0) return null;
        var sets = (albums is null ? p.Albums : await albums) ?? new();
        var card = new ArtistCard(source, url, p.Name, p.Image, p.Banner, p.Listeners ?? "", p.Followed,
            (p.Popular ?? new()).Select(r => ToTrack(source, r.Artist.Length == 0 ? r with { Artist = p.Name } : r)).ToList(),
            sets.Where(a => a.Title.Length > 0).DistinctBy(a => a.Id).Select(a => new LibraryList(source, "album", a.Id, a.Title, a.Art, p.Name)).Take(24).ToList());
        _artists[url] = (DateTime.UtcNow, card);
        return card;
    }

    /// <summary>Presses the page's own follow button; true when the page then shows the wanted state.</summary>
    public async Task<bool> SetFollowedAsync(string source, string url, bool on)
    {
        var script = (Helpers + FollowButton + PressFollow).Replace("/*ON*/", on ? "true" : "false");
        bool ok = await ReadJsonAsync<bool?>(url, script, 15) == true;
        if (ok && _artists.TryGetValue(url, out var a)) _artists[url] = (a.At, a.Card with { Followed = on });
        return ok;
    }

    /// <summary>The song's words as the service shows them next to it; null when it has none.</summary>
    public async Task<string?> ReadLyricsAsync(SourcedTrack track)
    {
        if (PageUrl(track) is not { } url || track.Source == SourcedTrack.SoundCloud) return null;
        var lines = await ReadJsonAsync<List<string>>(url, track.Source == SourcedTrack.Spotify ? SpotifyLyrics : YouTubeLyrics, 12);
        return lines is { Count: > 2 } ? string.Join('\n', lines.Select(l => l.Trim('♪', ' '))) : null;
    }

    /// <summary>The same song on YouTube Music, which knows the words of many songs others have none for.</summary>
    public async Task<SourcedTrack?> FindOnYouTubeAsync(string artist, string title, TimeSpan duration) =>
        (await SearchAsync(SourcedTrack.YouTubeMusic, $"{artist} {title}")).FirstOrDefault(t =>
            WebPlayerProvider.SameTitle(t.Original.Title, title) &&
            t.Original.Artist.Contains(artist.Split(',', '&')[0].Trim(), StringComparison.OrdinalIgnoreCase) &&
            (duration <= TimeSpan.Zero || t.Original.Duration <= TimeSpan.Zero || Math.Abs((t.Original.Duration - duration).TotalSeconds) < 12));

    /// <summary>What the page the owner has open is about: a track, or a list of tracks; null when neither.</summary>
    public static (SourcedTrack? Track, LibraryList? List)? Describe(string source, string url, string title, string artist, string? art, bool isExplicit = false)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return null;
        var parts = u.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        (SourcedTrack?, LibraryList?) Track(string id) => (new SourcedTrack(source, new CatalogTrack(id, title, artist, "", TimeSpan.Zero, art, Explicit: isExplicit)), null);
        (SourcedTrack?, LibraryList?) List(string kind, string address) => (null, new LibraryList(source, kind, address, title, art, artist));
        switch (source)
        {
            case SourcedTrack.Spotify:
            {
                int i = Array.FindIndex(parts, p => p is "track" or "album" or "playlist");
                if (i < 0 || i + 1 >= parts.Length) return null;
                return parts[i] == "track" ? Track("spotify:track:" + parts[i + 1]) : List(parts[i], $"https://open.spotify.com/{parts[i]}/{parts[i + 1]}");
            }
            case SourcedTrack.YouTubeMusic:
            {
                var query = System.Web.HttpUtility.ParseQueryString(u.Query);
                if (parts is ["watch"] && query["v"] is { Length: > 0 } v) return Track("https://music.youtube.com/watch?v=" + v);
                if (parts is ["playlist"] && query["list"] is { Length: > 0 } l) return List("playlist", "https://music.youtube.com/playlist?list=" + l);
                return parts is ["browse", var id] && id.StartsWith("MPRE", StringComparison.Ordinal) ? List("album", url) : null;
            }
            case SourcedTrack.SoundCloud:
            {
                string[] own = { "discover", "search", "you", "stream", "upload", "settings", "charts", "messages", "notifications", "people", "pages", "feed" };
                string[] tabs = { "tracks", "popular-tracks", "albums", "sets", "reposts", "likes", "followers", "following", "comments" };
                var clean = u.GetLeftPart(UriPartial.Path);
                if (parts.Length >= 3 && parts[1] == "sets") return List("playlist", clean);
                return parts.Length == 2 && !own.Contains(parts[0]) && !tabs.Contains(parts[1]) ? Track(clean) : null;
            }
        }
        return null;
    }

    /// <summary>Reads address, title, artist and picture of the page that is open (run in the visible player).</summary>
    public const string DescribePage = """
        (() => {
          const text = (e) => (e?.innerText || e?.textContent || '').replace(/\s+/g, ' ').trim();
          const main = document.querySelector('main'), url = location.href;
          if (location.hostname.includes('spotify')) return { url, title: text(main?.querySelector('[data-testid=entityTitle]')), artist: [...(main?.querySelectorAll('[data-testid=entity-header] [data-testid=creator-link]') || [])].map(text).join(', '), art: main?.querySelector('[data-testid=entity-header] img, img[src*="i.scdn.co"]')?.src || null };
          if (location.hostname.includes('youtube')) {
            const md = location.pathname === '/watch' ? navigator.mediaSession?.metadata : null, art = md?.artwork?.length ? md.artwork[md.artwork.length - 1].src : null;
            return { url, title: md?.title || text(document.querySelector('ytmusic-responsive-header-renderer h1, ytmusic-detail-header-renderer h2')), artist: md?.artist || text(document.querySelector('ytmusic-responsive-header-renderer .strapline-text a, ytmusic-detail-header-renderer .subtitle a')), art: art || document.querySelector('ytmusic-responsive-header-renderer img')?.src || null };
          }
          const name = document.title.split(/\s*\|\s*/)[0].replace(/^\W*(?:Stream|Play)\s+/i, ''), by = / by (.+)$/.exec(name);
          const inner = document.querySelector('iframe.webiIframe')?.contentDocument;
          return { url, title: text(document.querySelector('#content .fullHero .soundTitle__title')) || text(inner?.querySelector('h1')) || name.replace(/ by .+$/, ''), artist: text(document.querySelector('#content .fullHero .soundTitle__username')) || (by ? by[1] : ''), art: document.querySelector('meta[property="og:image"]')?.content || null };
        })()
        """;

    // ---------- scripts ----------

    private async Task<T?> ReadJsonAsync<T>(string url, string script, int seconds)
    {
        T? result = default;
        await _host.ReadListAsync(url, "(() => {" + script + "})()", json =>
        {
            try { result = JsonSerializer.Deserialize<T>(json, Json); }
            catch (Exception ex) { Log.Warn($"Page {url}: {ex.Message}"); }
            return true;
        }, TimeSpan.FromSeconds(seconds));
        return result;
    }

    private const string SpotifyTrackArtists = """
        const all = [...document.querySelectorAll('main [data-testid=entity-header] a[href*="/artist/"]')];
        return all.length ? all.map(a => ({ name: a.innerText.trim(), url: new URL(a.getAttribute('href'), location.origin).href })) : null;
        """;

    private const string YouTubeTrackArtists = """
        const all = [...document.querySelectorAll('ytmusic-player-bar .byline a[href*="channel/"]')];
        return all.length ? all.map(a => ({ name: a.innerText.trim(), url: new URL('/' + a.getAttribute('href').replace(/^\//, ''), location.origin).href })) : null;
        """;

    private const string SpotifyFoundArtists = """
        const all = [...document.querySelectorAll('main a[href^="/artist/"]')].filter(a => a.innerText.trim());
        return all.length ? all.slice(0, 12).map(a => ({ name: a.innerText.trim().split('\n')[0], url: new URL(a.getAttribute('href'), location.origin).href })) : null;
        """;

    private const string Helpers = """
        const L = window.__cueflowCard ??= { map: new Map(), was: '', same: 0, t0: Date.now() };
        const text = (e) => (e?.innerText || e?.textContent || '').replace(/\s+/g, ' ').trim();
        const abs = (h) => new URL(h, location.origin).href;
        const bg = (e) => { const m = /url\("?(.*?)"?\)/.exec(e?.style?.backgroundImage || ''); return m ? m[1].replace(/-t\d+x\d+\./, '-t500x500.') : null; };
        const add = (r) => { const known = L.map.get(r.id); if (known) { known.art ||= r.art || null; known.explicit ||= !!r.explicit; return; } if (r.id && r.title) L.map.set(r.id, { id: r.id, title: r.title, artist: r.artist || '', dur: r.dur || '', art: r.art || null, kind: '', explicit: !!r.explicit }); };
        // Parts of the page come one after another: answer once nothing has changed for a round.
        const calm = (card, whole) => { const now = JSON.stringify(card); L.same = now === L.was ? L.same + 1 : 0; L.was = now; return (whole && L.same >= 1) || Date.now() - L.t0 > 9000 ? card : null; };
        let rows = [];
        """;

    private const string SpotifyArtist = """
        const main = document.querySelector('main'), head = main?.querySelector('[data-testid=entity-header]');
        const name = text(main?.querySelector('[data-testid=adaptiveEntityTitle]')) || text(main?.querySelector('h1'));
        if (!head || !name) return null;
        rows = [...(main.querySelector('[role=grid]')?.querySelectorAll('[data-testid=tracklist-row]') || [])];
        """ + SpotifyTrackRows + """
        const follow = [...main.querySelectorAll('[data-testid=action-bar-row] button')].find(b => /^(follow|following|підпис|стеж)/i.test(text(b)));
        const listeners = [...head.querySelectorAll('span, div, p')].map(text).filter(t => /^[\d\s.,  ]+\s*(слухач|monthly)/i.test(t)).sort((a, b) => a.length - b.length)[0];
        const albums = [...main.querySelectorAll('[data-testid=component-shelf] a[href*="/album/"]')].map(a => {
          let c = a; for (let i = 0; i < 6 && c.parentElement && !c.querySelector('img'); i++) c = c.parentElement;
          return { id: abs(a.getAttribute('href')), title: text(a), sub: '', art: c.querySelector('img')?.src || null };
        }).filter(a => a.title);
        const wide = [...main.querySelectorAll('[style*="background-image"]')].map(e => /url\("?(.*?)"?\)/.exec(e.style.backgroundImage)?.[1]).find(x => x?.includes('i.scdn.co'));
        if (!albums.length && Date.now() - L.t0 > 1500) (main.querySelector('[data-testid=component-shelf]') || rows[rows.length - 1])?.scrollIntoView();
        // Artists with only singles have no "/album/" links: 2 s with tracks is enough.
        return calm({ name, image: [...main.querySelectorAll('img')].map(i => i.src).find(s => s.includes('ab676161')) || null, banner: wide || null, listeners: listeners || '',
          followed: follow ? /^(following|підписки|ви стежите|ви підпис)/i.test(text(follow)) : null, popular: [...L.map.values()].slice(0, 10), albums }, L.map.size > 0 && (albums.length > 0 || Date.now() - L.t0 > 2000));
        """;

    private const string YouTubeArtist = YouTubeHelpers + """
        const d = document.querySelector('ytmusic-immersive-header-renderer, ytmusic-visual-header-renderer')?.data;
        if (!d) return null;
        for (const r of document.querySelector('ytmusic-shelf-renderer')?.querySelectorAll('ytmusic-responsive-list-item-renderer') || []) {
          const x = r.data || {}, col = (i) => runs(x.flexColumns?.[i]?.musicResponsiveListItemFlexColumnRenderer?.text);
          const v = x.playlistItemData?.videoId || col(0)[0]?.navigationEndpoint?.watchEndpoint?.videoId;
          if (v) add({ id: 'https://music.youtube.com/watch?v=' + v, title: col(0).map(t => t.text).join(''), artist: col(1).filter(t => (t.navigationEndpoint?.browseEndpoint?.browseId || '').startsWith('UC')).map(t => t.text).join(', '), art: thumb(x.thumbnail), explicit: ytExp(x, r) });
        }
        const albums = [...document.querySelectorAll('ytmusic-two-row-item-renderer')].map(r => r.data || {}).filter(x => (x.navigationEndpoint?.browseEndpoint?.browseId || '').startsWith('MPRE'))
          .map(x => ({ id: 'https://music.youtube.com/browse/' + x.navigationEndpoint.browseEndpoint.browseId, title: runs(x.title).map(t => t.text).join(''), sub: '', art: thumb(x.thumbnailRenderer) }));
        const sub = d.subscriptionButton?.subscribeButtonRenderer, wide = thumb(d.thumbnail);
        return calm({ name: runs(d.title).map(t => t.text).join(''), image: thumb(d.foregroundThumbnail || d.thumbnail), banner: wide,
          listeners: runs(d.monthlyListenerCount).map(t => t.text).join('') || runs(sub?.longSubscriberCountText).map(t => t.text).join(''), followed: sub ? !!sub.subscribed : null, popular: [...L.map.values()].slice(0, 10), albums }, true);
        """;

    private const string SoundCloudArtist = """
        const name = text(document.querySelector('.profileHeaderInfo__userName'));
        if (!name) return null;
        rows = [...document.querySelectorAll('.soundList__item')].slice(0, 10);
        """ + SoundCloudSoundRows + """
        L.n = (L.n || 0) + 1;
        if (rows.length && L.n < 4) rows[Math.min(rows.length - 1, L.n * 3)].scrollIntoView({ block: 'center' }); // covers load when seen
        const stat = document.querySelector('a.infoStats__statLink[href$="/followers"]'), f = document.querySelector('button.sc-button-follow');
        return calm({ name, image: bg(document.querySelector('.profileHeaderInfo__avatar span.sc-artwork, .profileHeaderInfo span.sc-artwork')), banner: (/url\("?(.*?)"?\)/.exec(document.querySelector('.profileHeaderBackground__visual')?.style.backgroundImage || '') || [])[1] || null,
          listeners: stat?.getAttribute('title') || '', followed: f ? f.classList.contains('sc-button-selected') : null, popular: [...L.map.values()], albums: [] }, L.map.size > 0 && L.n >= 4);
        """;

    private const string SoundCloudAlbums = """
        const items = [...document.querySelectorAll('.soundList__item')];
        if (!items.length) return null;
        const n = window.__n = (window.__n || 0) + 1;
        items[Math.min(items.length - 1, n * 2)].scrollIntoView({ block: 'center' });
        if (n < 7) return null;
        const bg = (e) => { const m = /url\("?(.*?)"?\)/.exec(e?.style?.backgroundImage || ''); return m ? m[1].replace(/-t\d+x\d+\./, '-t500x500.') : null; };
        return items.map(r => { const a = r.querySelector('a.soundTitle__title'); return { id: a ? new URL(a.getAttribute('href'), location.origin).href.split('?')[0] : '', title: (a?.innerText || '').trim(), sub: '', art: bg(r.querySelector('span.sc-artwork')) }; }).filter(x => x.id.includes('/sets/'));
        """;

    private const string FollowButton = """
        const at = location.hostname, yt = document.querySelector('ytmusic-subscribe-button-renderer');
        const button = at.includes('spotify') ? [...document.querySelectorAll('main [data-testid=action-bar-row] button')].find(b => /^(follow|following|підпис|стеж)/i.test(text(b)))
          : at.includes('youtube') ? yt?.querySelector('button, tp-yt-paper-button') : document.querySelector('button.sc-button-follow');
        const is = () => at.includes('spotify') ? /^(following|підписки|ви стежите|ви підпис)/i.test(text(button))
          : at.includes('youtube') ? !!yt.data?.subscribed || yt.hasAttribute('is-subscribed') : button.classList.contains('sc-button-selected');
        """;

    private const string PressFollow = """
        if (!button || Date.now() - L.t0 < 1200) return null;
        if (is() === /*ON*/) return true;
        if (!L.pressed) { L.pressed = Date.now(); button.click(); return null; }
        // YouTube asks before it unsubscribes.
        document.querySelector('yt-confirm-dialog-renderer #confirm-button button, yt-confirm-dialog-renderer #confirm-button')?.click();
        return Date.now() - L.pressed > 5000 ? false : null;
        """;

    // ["-"] means: the page is there and has no words.
    private const string SpotifyLyrics = """
        const S = window.__cueflowText ??= { t0: 0 };
        if (!document.querySelector('main [data-testid=entityTitle]')) return null;
        S.t0 ||= Date.now();
        const box = document.querySelector('main [data-testid=lyrics-container]');
        if (!box) return Date.now() - S.t0 > 3500 ? ['-'] : null;
        if (!S.opened) { S.opened = Date.now(); box.querySelector('button')?.click(); return null; }
        if (Date.now() - S.opened < 500) return null;
        return [...box.querySelectorAll('p')].map(p => p.innerText.trim());
        """;

    private const string YouTubeLyrics = """
        const S = window.__cueflowText ??= { t0: 0 };
        const tab = document.querySelectorAll('ytmusic-player-page tp-yt-paper-tab')[1];
        if (!tab) return null;
        S.t0 ||= Date.now();
        if (tab.getAttribute('aria-disabled') === 'true') return Date.now() - S.t0 > 2500 ? ['-'] : null;
        if (!S.pressed) { if (Date.now() - S.t0 > 900) { S.pressed = 1; tab.click(); } return null; }
        const words = (document.querySelector('ytmusic-player-page ytmusic-description-shelf-renderer yt-formatted-string.description')?.innerText || '').trim();
        return words ? words.split('\n') : Date.now() - S.t0 > 6000 ? ['-'] : null;
        """;
}
