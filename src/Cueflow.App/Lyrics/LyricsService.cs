using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Cueflow.Core;

namespace Cueflow.Lyrics;

/// <summary>What is playing, as far as lyrics are concerned.</summary>
internal sealed record LyricsQuery(string Title, string Artist, string Album, TimeSpan Duration, string? LocalPath = null, string? Site = null)
{
    public string Key => LyricsService.MakeKey(Artist, Title);
}

/// <summary>An alternative version offered by "Other lyrics".</summary>
internal sealed record LyricsCandidate(string Source, string Label, bool Synced, Func<CancellationToken, Task<LyricsDoc?>> Load, TimeSpan? Duration = null)
{
    /// <summary>Within LRCLIB's ±3 s of the playing song (the dialog marks these as matches).</summary>
    public bool DurationMatches(TimeSpan song) => Duration is { } d && song > TimeSpan.Zero && (d - song).Duration() <= LyricsService.DurationTolerance;
}

/// <summary>
/// Lyrics cascade: local cache (SQLite) → files next to local tracks / embedded tags → LRCLIB →
/// lyrics captured from the streaming service (Amazon Music) → the services' own lyrics (Spotify, YouTube Music). Synced lyrics win over plain
/// text from an earlier source. Network sources run with short timeouts; misses are cached for 2 days.
/// </summary>
internal sealed class LyricsService
{
    private static readonly HttpClient Http = CreateHttp();
    private static readonly TimeSpan MissRetry = TimeSpan.FromDays(2);
    private static readonly TimeSpan FailRetry = TimeSpan.FromMinutes(10);

    private readonly AppDatabase _db;
    private readonly object _capturedGate = new();
    private readonly List<(DateTime At, string Site, LyricsDoc Doc)> _captured = new();
    private readonly object _failedGate = new();
    private readonly Dictionary<string, DateTime> _failedAt = new();

    public LyricsService(AppDatabase db) => _db = db;

    // ---------- search by words ----------

    private static readonly Regex TimeTags = new(@"\[\d+:\d+(?:[.:]\d+)?\]|<\d+:\d+(?:[.:]\d+)?>", RegexOptions.Compiled);
    private static readonly Regex Spaces = new(@"[^\p{L}\p{N}]+", RegexOptions.Compiled);
    private static string Plain(string s) => Spaces.Replace(s.ToLowerInvariant().Replace('ё', 'е'), " ").Trim();

    private readonly Dictionary<(string, int, long), List<(string Key, string Line)>> _searchCache = new();
    private static string IndexText(string text) => Plain(TimeTags.Replace(text, ""));
    public void WarmIndex() => _db.SearchTexts("", 0, IndexText);

    /// <summary>Songs whose cached words hold <paramref name="words"/>, with the line where they stand.</summary>
    public List<(string Key, string Line)> FindByWords(string words, int max)
    {
        var want = Plain(words);
        var found = new List<(string, string)>();
        if (want.Length < 6) return found;
        var cacheKey = (want, max, _db.LyricsVersion);
        lock (_searchCache)
            if (_searchCache.TryGetValue(cacheKey, out var hit)) return new(hit);
        foreach (var (key, content) in _db.SearchTexts(want, max, IndexText))
        {
            var text = TimeTags.Replace(content, "");
            if (!Plain(text).Contains(want, StringComparison.Ordinal)) continue;
            var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var first = Plain(want.Split(' ')[0]);
            var line = lines.FirstOrDefault(l => Plain(l).Contains(want)) ?? lines.FirstOrDefault(l => Plain(l).Contains(first)) ?? "";
            found.Add((key, line));
            if (found.Count >= max) break;
        }
        lock (_searchCache)
        {
            if (_searchCache.Count >= 40) _searchCache.Clear();
            _searchCache[cacheKey] = new(found);
        }
        return found;
    }

    /// <summary>
    /// Fetches the words of a song that has none cached, from LRCLIB only, so that the search by words knows it.
    /// Returns false when there was nothing to do.
    /// </summary>
    public async Task<bool> PrefetchAsync(string artist, string title, TimeSpan duration, CancellationToken ct)
    {
        var q = new LyricsQuery(title, artist, "", duration);
        if (string.IsNullOrWhiteSpace(title) || _db.HasLyrics(q.Key)) return false;
        var doc = await LrclibGetAsync(q, ct) ?? await LrclibSearchBestAsync(q, ct);
        if (doc is { Instrumental: true }) _db.PutLyrics(q.Key, "instrumental", doc.SourceId, false, "", false);
        else if (doc is { Lines.Count: > 0 }) Save(q.Key, doc, chosen: false);
        else _db.PutLyrics(q.Key, Unasked, null, false, "", false); // LRCLIB has none: the services may still have them
        return true;
    }

    /// <summary>The words the music services show on their own pages (plain text).</summary>
    public Func<LyricsQuery, CancellationToken, Task<string?>>? FromServices { get; set; }

    // Misses from before the services' own pages ("none") and Genius ("none2") were read: those songs are looked up again.
    private const string Miss = "none3";
    private static bool OldMiss(string source) => source is "none" or "none2";
    /// <summary>Only LRCLIB was asked (in the background): not a miss, the full cascade still runs when the song plays.</summary>
    private const string Unasked = "lrclib-none";

    private static HttpClient CreateHttp()
    {
        var h = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(10) };
        // LRCLIB asks clients to identify themselves; no personal data goes here.
        h.DefaultRequestHeaders.UserAgent.ParseAdd("Cueflow/0.5 (+https://lrclib.net)");
        return h;
    }

    // ---------- keys / timing ----------

    public static string MakeKey(string artist, string title) => Normalize(FirstArtist(artist)) + "|" + Normalize(title);

    private static readonly Regex Noise = new(
        @"\s*[\(\[](?:feat\.?|ft\.?|with|prod\.?|official|lyric|audio|video|visualizer|remaster|live|explicit|clean|radio edit|\d{4} remaster)[^\)\]]*[\)\]]" +
        @"|\s+-\s+(?:remaster(?:ed)?|\d{4} remaster|live|radio edit|single version|mono|stereo).*$" +
        @"|\s+(?:feat\.?|ft\.?)\s.*$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string Normalize(string s)
    {
        s = Noise.Replace(s ?? "", "");
        s = s.Normalize(NormalizationForm.FormKC).ToLowerInvariant();
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
            if (char.IsLetterOrDigit(c)) sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
        return sb.ToString().Trim();
    }

    private static string FirstArtist(string artist) =>
        Regex.Split(artist ?? "", @"\s*(?:,|&|;| x | feat\.? | ft\.? | and | і | и )\s*", RegexOptions.IgnoreCase)[0];

    public int GetSongOffset(string key) => _db.GetOffset(key);
    public void SetSongOffset(string key, int ms) => _db.SetOffset(key, ms);

    public int GlobalOffset
    {
        get => int.TryParse(_db.GetSetting("lyrics.globalOffsetMs"), out var v) ? v : 0;
        set => _db.SetSetting("lyrics.globalOffsetMs", value.ToString(CultureInfo.InvariantCulture));
    }

    // ---------- cascade ----------

    public async Task<LyricsDoc> GetAsync(LyricsQuery q, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(q.Title)) return LyricsDoc.Empty;
        var key = q.Key;

        var cached = _db.GetLyrics(key);
        LyricsDoc? stalePlain = null;
        if (cached is not null && !OldMiss(cached.Source) && cached.Source != Unasked && (cached.Source != Miss || DateTime.UtcNow - cached.Fetched < MissRetry))
        {
            if (cached.Source == Miss) return LyricsDoc.Empty;
            var doc = Lrc.Parse(cached.Content, cached.Source, cached.SourceId);
            if (cached.Source == "instrumental") doc = doc with { Instrumental = true };
            // A plain-text hit is retried for synced lyrics occasionally (LRCLIB grows every day).
            if (cached.Chosen || doc.Synced || DateTime.UtcNow - cached.Fetched < MissRetry) return doc;
            stalePlain = doc;
        }

        lock (_failedGate)
            if (_failedAt.TryGetValue(key, out var at) && DateTime.UtcNow - at < FailRetry)
                return stalePlain ?? LyricsDoc.Empty;

        LyricsDoc? plain = null;
        bool anyFailed = false;
        foreach (var source in Sources(q))
        {
            ct.ThrowIfCancellationRequested();
            if (plain is not null && source == _lastResort) break; // words are there already; Genius only fills a gap
            LyricsDoc? doc;
            try { doc = await source(ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) { anyFailed = true; Log.Warn($"Lyrics source failed: {ex.Message}"); continue; }
            if (doc is null) continue;
            if (doc.Instrumental)
            {
                ClearFailed(key);
                _db.PutLyrics(key, "instrumental", doc.SourceId, false, "", false);
                return doc;
            }
            if (doc.Lines.Count == 0) continue;
            if (doc.Synced)
            {
                Save(key, doc, chosen: false);
                return doc;
            }
            plain ??= doc;
            if (doc.Source == "service") break;
        }

        if (plain is not null)
        {
            Save(key, plain, chosen: false);
            return plain;
        }
        ct.ThrowIfCancellationRequested();
        if (anyFailed)
        {
            // Keep a short in-memory delay after a failure; never persist a 2-day miss when a source could not answer.
            lock (_failedGate) _failedAt[key] = DateTime.UtcNow;
            return stalePlain ?? LyricsDoc.Empty;
        }
        ClearFailed(key);
        _db.PutLyrics(key, Miss, null, false, "", false);
        return LyricsDoc.Empty;
    }

    /// <summary>The user picked a version in "Other lyrics": it sticks for this song.</summary>
    public void Choose(LyricsQuery q, LyricsDoc doc) => Save(q.Key, doc, chosen: true);

    /// <summary>Cache a version that arrived on its own (lyrics captured from the service).</summary>
    public void Remember(LyricsQuery q, LyricsDoc doc) => Save(q.Key, doc, chosen: false);

    /// <summary>Forget the cached version (next lookup goes to the network again).</summary>
    public void Forget(LyricsQuery q)
    {
        ClearFailed(q.Key);
        _db.DeleteLyrics(q.Key);
    }

    private void ClearFailed(string key)
    {
        lock (_failedGate) _failedAt.Remove(key);
    }

    private void Save(string key, LyricsDoc doc, bool chosen)
    {
        ClearFailed(key);
        _db.PutLyrics(key, doc.Source, doc.SourceId, doc.Synced, doc.ToText(), chosen);
    }

    private IEnumerable<Func<CancellationToken, Task<LyricsDoc?>>> Sources(LyricsQuery q)
    {
        if (q.LocalPath is { } path) yield return _ => Task.FromResult(FromLocalFile(path));
        yield return ct => LrclibGetAsync(q, ct);
        yield return ct => LrclibSearchBestAsync(q, ct);
        yield return _ => Task.FromResult(Captured(q));
        if (FromServices is { } services)
            yield return async ct => await services(q, ct) is { Length: > 0 } text ? Lrc.ParsePlain(text, "service") : null;
        // Genius turns programs away, so it is read through the hidden browser, last: its words are not timed.
        if (ReadPage is not null) yield return _lastResort = ct => GeniusBestAsync(q, ct);
    }

    // ---------- local ----------

    /// <summary>
    /// Local lyrics, best first: ID3 SYLT (synced, embedded) → an .lrc next to the file → USLT / the tag's lyrics
    /// field (plain, or LRC text that some taggers store there). Plain hits still let the cascade look for synced ones.
    /// </summary>
    internal static LyricsDoc? FromLocalFile(string audioPath)
    {
        LyricsDoc? plain = null;
        TagLib.File? file = null;
        try { file = TagLib.File.Create(audioPath); }
        catch (Exception ex) { Log.Info($"Lyrics tags unreadable ({Path.GetFileName(audioPath)}): {ex.Message}"); }
        try
        {
            if (file?.GetTag(TagLib.TagTypes.Id3v2) is TagLib.Id3v2.Tag id3)
            {
                var sylt = id3.GetFrames<TagLib.Id3v2.SynchronisedLyricsFrame>()
                    .Where(f => f.Text is { Length: > 0 } && f.Type is TagLib.Id3v2.SynchedTextType.Lyrics or TagLib.Id3v2.SynchedTextType.Other)
                    .OrderByDescending(f => f.Text.Length).FirstOrDefault();
                if (sylt is not null && FromSylt(sylt, file.Properties?.AudioSampleRate ?? 44100, audioPath) is { Lines.Count: > 0 } synced)
                    return synced;
                foreach (var uslt in id3.GetFrames<TagLib.Id3v2.UnsynchronisedLyricsFrame>())
                    if (!string.IsNullOrWhiteSpace(uslt.Text) && Lrc.Parse(uslt.Text, "tags (USLT)", audioPath) is { Lines.Count: > 0 } d)
                    {
                        if (d.Synced) return d;
                        plain ??= d;
                    }
            }
            var lrc = Path.ChangeExtension(audioPath, ".lrc");
            if (File.Exists(lrc))
            {
                var doc = Lrc.Parse(File.ReadAllText(lrc), "file", lrc);
                if (doc.Synced && doc.Lines.Count > 0) return doc;
                if (doc.Lines.Count > 0) plain ??= doc;
            }
            var text = file?.Tag.Lyrics;
            if (!string.IsNullOrWhiteSpace(text) && Lrc.Parse(text, "tags", audioPath) is { Lines.Count: > 0 } t)
            {
                if (t.Synced) return t;
                plain ??= t;
            }
        }
        catch (Exception ex) { Log.Info($"Local lyrics ({Path.GetFileName(audioPath)}): {ex.Message}"); }
        finally { file?.Dispose(); }
        return plain;
    }

    /// <summary>
    /// SYLT → lines. Entries are either whole lines or syllables/words where a leading line break starts a new line
    /// (that form keeps the word timings, so the styles can fill word by word).
    /// </summary>
    private static LyricsDoc? FromSylt(TagLib.Id3v2.SynchronisedLyricsFrame f, int sampleRate, string path)
    {
        TimeSpan At(long t) => f.Format == TagLib.Id3v2.TimestampFormat.AbsoluteMpegFrames
            ? TimeSpan.FromSeconds(t * 1152.0 / Math.Max(8000, sampleRate))
            : TimeSpan.FromMilliseconds(t);
        var entries = f.Text.Where(e => e.Text is not null).OrderBy(e => e.Time).ToList();
        if (entries.Count == 0) return null;
        bool wordMode = entries.Skip(1).Any(e => IsBreak(e.Text)) && entries.Any(e => !IsBreak(e.Text));
        var lines = new List<LyricLine>();
        if (!wordMode)
        {
            foreach (var e in entries)
            {
                var (main, adlibs) = Lrc.SplitAdlibs(e.Text.Trim());
                lines.Add(new LyricLine(At(e.Time), main, adlibs));
            }
        }
        else
        {
            var words = new List<LyricWord>();
            TimeSpan start = TimeSpan.Zero;
            void Flush()
            {
                if (words.Count == 0) return;
                var text = string.Concat(words.Select(w => w.Text)).Trim();
                var (main, adlibs) = Lrc.SplitAdlibs(text);
                lines.Add(new LyricLine(start, main, adlibs, adlibs.Count == 0 ? words.ToList() : null));
                words.Clear();
            }
            foreach (var e in entries)
            {
                var t = e.Text.Replace("\r", "");
                if (IsBreak(t) || words.Count == 0) { Flush(); start = At(e.Time); t = t.TrimStart('\n'); }
                if (t.Length > 0) words.Add(new LyricWord(At(e.Time), t));
            }
            Flush();
        }
        lines.Sort((a, b) => a.Time.CompareTo(b.Time));
        return lines.Count == 0 ? null : new LyricsDoc(lines, true, "tags (SYLT)", path);
    }

    private static bool IsBreak(string s) => s.StartsWith('\n') || s.StartsWith('\r');

    // ---------- service-embedded (Amazon Music, via the extension) ----------

    /// <summary>Called with the raw JSON the extension captured. Extracts timed lines, whatever the shape.</summary>
    public LyricsDoc? AddCaptured(string site, JsonNode payload)
    {
        var raw = new List<(string Key, double Time, string Text)>();
        Walk(payload, raw);
        if (raw.Count < 3) return null;
        // Pick the time unit once for the whole list so early millisecond lines are not treated as seconds.
        bool ms = raw.Any(r => r.Key.EndsWith("ms", StringComparison.OrdinalIgnoreCase) || r.Time > 3600);
        var lines = new List<LyricLine>(raw.Count);
        foreach (var (_, t, text) in raw)
        {
            var ts = ms ? TimeSpan.FromMilliseconds(t) : TimeSpan.FromSeconds(t);
            var (main, adlibs) = Lrc.SplitAdlibs(text.Trim());
            lines.Add(new LyricLine(ts, main, adlibs));
        }
        lines.Sort((a, b) => a.Time.CompareTo(b.Time));
        var doc = new LyricsDoc(lines, true, site == "amazon" ? "Amazon Music" : site);
        lock (_capturedGate)
        {
            _captured.Add((DateTime.UtcNow, site, doc));
            if (_captured.Count > 4) _captured.RemoveAt(0);
        }
        return doc;
    }

    private LyricsDoc? Captured(LyricsQuery q)
    {
        if (q.Site is null) return null;
        lock (_capturedGate)
        {
            // The site fetches lyrics right when a track starts; accept only a fresh capture from that site.
            var hit = _captured.LastOrDefault(c => c.Site == q.Site && DateTime.UtcNow - c.At < TimeSpan.FromSeconds(90));
            return hit.Doc;
        }
    }

    private static readonly string[] TimeKeys = { "startTime", "start", "startTimeMs", "time", "timestamp", "begin", "offset" };
    private static readonly string[] TextKeys = { "text", "line", "words", "lyric", "content" };

    private static void Walk(JsonNode? node, List<(string Key, double Time, string Text)> into)
    {
        switch (node)
        {
            case JsonArray arr:
                foreach (var item in arr) Walk(item, into);
                break;
            case JsonObject obj:
                string? timeKey = null;
                double? time = null;
                string? text = null;
                foreach (var k in TimeKeys)
                    if (obj[k] is JsonValue v && v.TryGetValue<double>(out var d)) { timeKey = k; time = d; break; }
                foreach (var k in TextKeys)
                    if (obj[k] is JsonValue v && v.TryGetValue<string>(out var s)) { text = s; break; }
                if (time is double t && text is not null)
                {
                    into.Add((timeKey!, t, text));
                    return;
                }
                foreach (var (_, child) in obj) Walk(child, into);
                break;
        }
    }

    // ---------- LRCLIB ----------

    private sealed record LrclibHit(long Id, string TrackName, string ArtistName, string? AlbumName, double? Duration, bool Instrumental, string? PlainLyrics, string? SyncedLyrics);

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private static LyricsDoc? ToDoc(LrclibHit h)
    {
        if (h.Instrumental) return new LyricsDoc(Array.Empty<LyricLine>(), false, "LRCLIB", h.Id.ToString(), h.TrackName, h.ArtistName, Instrumental: true);
        if (!string.IsNullOrWhiteSpace(h.SyncedLyrics)) return Lrc.ParseLrc(h.SyncedLyrics, "LRCLIB", h.Id.ToString()) with { Title = h.TrackName, Artist = h.ArtistName };
        if (!string.IsNullOrWhiteSpace(h.PlainLyrics)) return Lrc.ParsePlain(h.PlainLyrics, "LRCLIB", h.Id.ToString()) with { Title = h.TrackName, Artist = h.ArtistName };
        return null;
    }

    private static async Task<LyricsDoc?> LrclibGetAsync(LyricsQuery q, CancellationToken ct)
    {
        // It needs the duration to match, and refuses (400) a track without an artist: a sound on a web page, say.
        if (q.Duration <= TimeSpan.Zero || q.Duration.TotalSeconds > 3600 || FirstArtist(q.Artist).Length == 0) return null;
        // With the album first (exact signature), then without it: streaming services often name albums differently.
        foreach (var album in string.IsNullOrWhiteSpace(q.Album) ? new string?[] { null } : new string?[] { q.Album, null })
        {
            var url = "https://lrclib.net/api/get" +
                      $"?track_name={Uri.EscapeDataString(q.Title)}&artist_name={Uri.EscapeDataString(FirstArtist(q.Artist))}" +
                      (album is null ? "" : $"&album_name={Uri.EscapeDataString(album)}") +
                      $"&duration={(int)Math.Round(q.Duration.TotalSeconds)}";
            using var resp = await Http.GetAsync(url, ct);
            if (resp.StatusCode == HttpStatusCode.NotFound) continue;
            resp.EnsureSuccessStatusCode();
            var hit = await JsonSerializer.DeserializeAsync<LrclibHit>(await resp.Content.ReadAsStreamAsync(ct), Json, ct);
            if (hit is not null && ToDoc(hit) is { } doc) return doc;
        }
        return null;
    }

    /// <summary>LRCLIB "/api/get" matches within ±2 s; search results are accepted within this window.</summary>
    internal static readonly TimeSpan DurationTolerance = TimeSpan.FromSeconds(3);

    /// <summary>Same song by normalized title and (first) artist; tolerates "feat." and remaster suffixes.</summary>
    private static bool SameSong(LrclibHit h, string nt, string na)
    {
        var ht = Normalize(h.TrackName);
        var ha = Normalize(h.ArtistName);
        bool title = ht == nt || (nt.Length >= 4 && (ht.StartsWith(nt + " ") || nt.StartsWith(ht + " ")) && Math.Min(ht.Length, nt.Length) >= 4);
        bool artist = na.Length == 0 || ha.Contains(na) || (ha.Length >= 3 && na.Contains(ha));
        return title && artist;
    }

    private static async Task<List<LrclibHit>> LrclibSearchAsync(string? title, string? artist, string? free, CancellationToken ct)
    {
        var url = free is not null
            ? $"https://lrclib.net/api/search?q={Uri.EscapeDataString(free)}"
            : $"https://lrclib.net/api/search?track_name={Uri.EscapeDataString(title!)}&artist_name={Uri.EscapeDataString(artist!)}";
        using var resp = await Http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        return await JsonSerializer.DeserializeAsync<List<LrclibHit>>(await resp.Content.ReadAsStreamAsync(ct), Json, ct) ?? new();
    }

    private static async Task<LyricsDoc?> LrclibSearchBestAsync(LyricsQuery q, CancellationToken ct)
    {
        var nt = Normalize(q.Title);
        var na = Normalize(FirstArtist(q.Artist));
        LrclibHit? Pick(IEnumerable<LrclibHit> hits) => hits
            .Where(h => SameSong(h, nt, na) && !h.Instrumental)
            .Where(h => q.Duration <= TimeSpan.Zero || Math.Abs((h.Duration ?? 0) - q.Duration.TotalSeconds) <= DurationTolerance.TotalSeconds)
            .OrderByDescending(h => !string.IsNullOrWhiteSpace(h.SyncedLyrics))
            .ThenBy(h => q.Duration > TimeSpan.Zero ? Math.Abs((h.Duration ?? 0) - q.Duration.TotalSeconds) : 0)
            .FirstOrDefault();

        // Field search first; the free-text "q=" search catches titles stored with extra words or other spellings.
        var best = Pick(await LrclibSearchAsync(Noise.Replace(q.Title, ""), FirstArtist(q.Artist), null, ct));
        if (best is null || string.IsNullOrWhiteSpace(best.SyncedLyrics))
        {
            var free = Pick(await LrclibSearchAsync(null, null, $"{FirstArtist(q.Artist)} {Noise.Replace(q.Title, "")}".Trim(), ct));
            if (free is not null && (best is null || !string.IsNullOrWhiteSpace(free.SyncedLyrics))) best = free;
        }
        return best is null ? null : ToDoc(best);
    }

    // ---------- Genius ----------

    private sealed record GeniusHit(string Title, string Artist, string Url);

    private static bool _geniusRefused;
    private Func<CancellationToken, Task<LyricsDoc?>>? _lastResort;

    /// <summary>
    /// Reads a page in the app's hidden browser (url, script → the script's answer as JSON, null when nothing came).
    /// Genius turns programs away at the door; its pages, like the owner's own browser sees them, are fine.
    /// </summary>
    public Func<string, string, CancellationToken, Task<string?>>? ReadPage { get; set; }

    private const string ReadJsonBody = "(() => { const t = document.body && document.body.innerText.trim(); return t && t.startsWith('{') ? t : null; })()";
    private const string ReadLyricsHtml = "(() => { const c = [...document.querySelectorAll('[data-lyrics-container]')]; return c.length ? c.map((d) => d.outerHTML).join('\\n') : null; })()";

    /// <summary>The page's answer, unwrapped from the script's JSON string.</summary>
    private async Task<string?> ReadAsync(string url, string script, CancellationToken ct)
    {
        if (ReadPage is null) return null;
        var json = await ReadPage(url, script, ct);
        if (json is null) return null;
        try { return System.Text.Json.JsonSerializer.Deserialize<string>(json); } catch { return null; }
    }

    private async Task<List<GeniusHit>> GeniusSearchAsync(string query, CancellationToken ct)
    {
        var address = $"https://genius.com/api/search/song?per_page=8&q={Uri.EscapeDataString(query)}";
        string? body;
        if (ReadPage is not null) body = await ReadAsync(address, ReadJsonBody, ct);
        else
        {
            if (_geniusRefused) throw new HttpRequestException("Genius search refused");
            using var resp = await Http.GetAsync(address, ct);
            if (!resp.IsSuccessStatusCode)
            {
                if ((int)resp.StatusCode is 401 or 403) _geniusRefused = true; // not asked again until the next start
                throw new HttpRequestException($"Genius search: HTTP {(int)resp.StatusCode}");
            }
            body = await resp.Content.ReadAsStringAsync(ct);
        }
        if (body is null) throw new HttpRequestException("Genius search returned no response");
        var root = JsonNode.Parse(body);
        if (root?["response"]?["sections"] is not JsonArray sections)
            throw new HttpRequestException("Genius search returned unexpected response");
        var list = new List<GeniusHit>();
        foreach (var section in sections)
        foreach (var hit in section?["hits"] as JsonArray ?? new JsonArray())
        {
            var r = hit?["result"];
            var url = r?["url"]?.GetValue<string>();
            if (url is null || !url.EndsWith("-lyrics")) continue;
            list.Add(new GeniusHit(r?["title"]?.GetValue<string>() ?? "", r?["primary_artist"]?["name"]?.GetValue<string>() ?? "", url));
        }
        return list;
    }

    private async Task<LyricsDoc?> GeniusPageAsync(GeniusHit hit, CancellationToken ct, bool throwOnNoPage = false)
    {
        var html = ReadPage is not null ? await ReadAsync(hit.Url, ReadLyricsHtml, ct) : await Http.GetStringAsync(hit.Url, ct);
        if (html is null)
        {
            if (throwOnNoPage) throw new HttpRequestException($"Genius page did not load: {hit.Url}");
            return null;
        }
        // (read from the page's own lyrics blocks)
        var text = GeniusHtml.ExtractLyrics(html);
        return string.IsNullOrWhiteSpace(text) ? null : Lrc.ParsePlain(text, "Genius", hit.Url) with { Title = hit.Title, Artist = hit.Artist };
    }


    /// <summary>
    /// Genius as one more source: the hit whose artist and title are this song's (written in Cyrillic or in Latin
    /// letters, either way), and its words, not timed (the stage spreads them over the song).
    /// </summary>
    internal async Task<LyricsDoc?> GeniusBestAsync(LyricsQuery q, CancellationToken ct)
    {
        if (ReadPage is null) return null;
        var artist = FirstArtist(q.Artist);
        var title = Noise.Replace(q.Title, "");
        GeniusHit? hit = null;
        var seen = new List<GeniusHit>();
        // Genius finds Cyrillic poorly: the song as it is, then the artist in Latin letters, then the title alone.
        foreach (var query in new[] { $"{artist} {title}", $"{LatinSpelling(artist)} {title}", $"{LatinSpelling(artist)} {LatinSpelling(title)}", title }.Distinct())
        {
            var hits = (await GeniusSearchAsync(query, ct)).Where(h => !IsTranslation(h)).ToList();
            seen.AddRange(hits);
            hit = hits.FirstOrDefault(h => SameWords(h.Artist, artist) && SameWords(h.Title, title))
                  ?? hits.FirstOrDefault(h => SameWords(h.Title, title) && (SameWords(h.Artist, q.Artist) || Contains(h.Title + " " + h.Artist, artist)));
            if (hit is not null) break;
        }
        // A folk song or a well-known cover: another performer's page has the same words when the long title is the same.
        if (hit is null && Normalize(title).Split(' ').Length >= 3)
            hit = seen.FirstOrDefault(h => Latin(Normalize(Bare(h.Title))) == Latin(Normalize(title)));
        if (hit is null)
        {
            Log.Info($"Genius: no fit for '{artist} - {title}' among: " + string.Join("; ", seen.Select(h => $"{h.Artist} - {h.Title}").Distinct().Take(8)));
            return null;
        }
        var doc = await GeniusPageAsync(hit, ct, throwOnNoPage: true);
        Log.Info($"Genius: {(doc is null ? "no words on" : "words from")} {hit.Url}");
        return doc;
    }

    /// <summary>The same words, whether written in Cyrillic or in Latin letters, ignoring case and punctuation.</summary>
    internal static bool SameWords(string a, string b)
    {
        string x = Latin(Normalize(a)), y = Latin(Normalize(b));
        if (x.Length == 0 || y.Length == 0) return false;
        string cx = x.Replace(" ", ""), cy = y.Replace(" ", "");
        if (cx == cy || (Math.Min(cx.Length, cy.Length) >= 4 && (cx.Contains(cy) || cy.Contains(cx)))) return true;
        // Spellings differ a little (Stefania / Stefaniya, Ridna / Ridnа): nearly the same letters is enough.
        return Math.Min(cx.Length, cy.Length) >= 5 && Distance(cx, cy) <= Math.Max(1, Math.Max(cx.Length, cy.Length) / 6);
    }

    private static int Distance(string a, string b)
    {
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            int diag = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int up = row[j];
                row[j] = Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), diag + (a[i - 1] == b[j - 1] ? 0 : 1));
                diag = up;
            }
        }
        return row[b.Length];
    }

    /// <summary>Genius's own translation pages ("Genius English Translations", "… (English Translation)").</summary>
    private static bool IsTranslation(GeniusHit h) =>
        h.Artist.StartsWith("Genius ", StringComparison.OrdinalIgnoreCase) || h.Title.Contains("Translation", StringComparison.OrdinalIgnoreCase)
        || h.Title.Contains("Переклад", StringComparison.OrdinalIgnoreCase) || h.Title.Contains("Перевод", StringComparison.OrdinalIgnoreCase);

    /// <summary>The words in Latin letters, as a search for Genius (keeps spaces and Latin text as they are).</summary>
    private static string LatinSpelling(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
        {
            var low = char.ToLowerInvariant(c);
            sb.Append(Translit.TryGetValue(low, out var l) ? (char.IsUpper(c) && l.Length > 0 ? char.ToUpperInvariant(l[0]) + l[1..] : l) : c.ToString());
        }
        return sb.ToString();
    }

    /// <summary>A Genius title without the English one it adds in brackets: "Рідна (Dear)" → "Рідна".</summary>
    private static string Bare(string title) => Regex.Replace(title, @"\s*\([^()]*\)\s*$", "");

    private static bool Contains(string text, string part)
    {
        string t = Latin(Normalize(text)).Replace(" ", ""), p = Latin(Normalize(part)).Replace(" ", "");
        return p.Length >= 3 && t.Contains(p);
    }

    // Ukrainian and Russian letters as Genius and the services usually spell them in Latin.
    private static readonly Dictionary<char, string> Translit = new()
    {
        ['а'] = "a", ['б'] = "b", ['в'] = "v", ['г'] = "h", ['ґ'] = "g", ['д'] = "d", ['е'] = "e", ['є'] = "ye", ['ж'] = "zh", ['з'] = "z",
        ['и'] = "y", ['і'] = "i", ['ї'] = "yi", ['й'] = "y", ['к'] = "k", ['л'] = "l", ['м'] = "m", ['н'] = "n", ['о'] = "o", ['п'] = "p",
        ['р'] = "r", ['с'] = "s", ['т'] = "t", ['у'] = "u", ['ф'] = "f", ['х'] = "kh", ['ц'] = "ts", ['ч'] = "ch", ['ш'] = "sh", ['щ'] = "shch",
        ['ь'] = "", ['ю'] = "yu", ['я'] = "ya", ['ё'] = "e", ['ы'] = "y", ['э'] = "e", ['ъ'] = "", ['\''] = "", ['’'] = "",
    };

    private static string Latin(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s) sb.Append(Translit.TryGetValue(c, out var l) ? l : c.ToString());
        // "h" and "g" stand for the same letter in different spellings (Ukrainian г, Russian г): count them as one.
        return sb.ToString().Replace("kh", "h").Replace("g", "h");
    }

    // ---------- "Other lyrics" ----------

    /// <summary>Alternatives for the song (or for a manual search when <paramref name="manual"/> is given).</summary>
    public async Task<IReadOnlyList<LyricsCandidate>> AlternativesAsync(LyricsQuery q, string? manual, CancellationToken ct)
    {
        var result = new List<LyricsCandidate>();
        if (manual is null && q.LocalPath is { } path && FromLocalFile(path) is { } local)
            result.Add(new LyricsCandidate(local.Source, Path.GetFileName(local.SourceId ?? path), local.Synced, _ => Task.FromResult<LyricsDoc?>(local)));
        if (manual is null && Captured(q) is { } cap)
            result.Add(new LyricsCandidate(cap.Source, $"{q.Artist} — {q.Title}", true, _ => Task.FromResult<LyricsDoc?>(cap)));

        var lrclib = LrclibSearchAsync(manual is null ? q.Title : null, manual is null ? FirstArtist(q.Artist) : null, manual, ct);
        var genius = GeniusSearchAsync(manual ?? $"{FirstArtist(q.Artist)} {Noise.Replace(q.Title, "")}", ct);
        try
        {
            // Results that fit the playing song (duration ±3 s, synced) come first.
            var hits = (await lrclib)
                .OrderByDescending(h => q.Duration > TimeSpan.Zero && Math.Abs((h.Duration ?? 0) - q.Duration.TotalSeconds) <= DurationTolerance.TotalSeconds)
                .ThenByDescending(h => !string.IsNullOrWhiteSpace(h.SyncedLyrics));
            foreach (var h in hits.Take(16))
            {
                var doc = ToDoc(h);
                if (doc is null || doc.Instrumental) continue;
                var label = $"{h.ArtistName} — {h.TrackName}" + (h.AlbumName is { Length: > 0 } al ? $" · {al}" : "");
                result.Add(new LyricsCandidate("LRCLIB", label, doc.Synced, _ => Task.FromResult<LyricsDoc?>(doc), TimeSpan.FromSeconds(h.Duration ?? 0)));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { Log.Warn($"LRCLIB search failed: {ex.Message}"); }
        try
        {
            foreach (var h in (await genius).Take(6))
                result.Add(new LyricsCandidate("Genius", $"{h.Artist} — {h.Title}", false, c => GeniusPageAsync(h, c)));
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { Log.Warn($"Genius search failed: {ex.Message}"); }
        return result;
    }
}

/// <summary>Pulls the lyric text out of a Genius song page (the data-lyrics-container divs).</summary>
internal static class GeniusHtml
{
    private static readonly Regex Tag = new(@"<(/?)([a-zA-Z0-9]+)([^>]*)>", RegexOptions.Compiled);

    public static string ExtractLyrics(string html)
    {
        var sb = new StringBuilder();
        int pos = 0;
        while ((pos = html.IndexOf("data-lyrics-container=\"true\"", pos, StringComparison.Ordinal)) >= 0)
        {
            int start = html.IndexOf('>', pos) + 1;
            if (start <= 0) break;
            int depth = 1;
            var m = Tag.Match(html, start);
            int end = html.Length;
            while (m.Success)
            {
                var name = m.Groups[2].Value.ToLowerInvariant();
                bool selfClosing = m.Groups[3].Value.EndsWith("/") || name is "br" or "img" or "hr";
                if (name == "div" && !selfClosing) depth += m.Groups[1].Value == "/" ? -1 : 1;
                if (depth == 0) { end = m.Index; break; }
                m = m.NextMatch();
            }
            sb.Append(ToText(html[start..end])).Append('\n');
            pos = end;
        }
        return Regex.Replace(sb.ToString(), @"\n{3,}", "\n\n").Trim();
    }

    private static string ToText(string fragment)
    {
        fragment = Regex.Replace(fragment, @"<!--.*?-->", "", RegexOptions.Singleline);
        // Genius puts the song header / annotations in elements excluded from the lyrics (nested divs).
        fragment = RemoveElements(fragment, "data-exclude-from-selection=\"true\"");
        fragment = Regex.Replace(fragment, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
        fragment = Tag.Replace(fragment, "");
        return WebUtility.HtmlDecode(fragment);
    }

    /// <summary>Removes every element whose opening tag contains <paramref name="marker"/>, children included.</summary>
    private static string RemoveElements(string html, string marker)
    {
        int at;
        while ((at = html.IndexOf(marker, StringComparison.Ordinal)) >= 0)
        {
            int open = html.LastIndexOf('<', at);
            if (open < 0) break;
            var m = Tag.Match(html, open);
            if (!m.Success || m.Index != open) break;
            var name = m.Groups[2].Value;
            int depth = 0, end = html.Length;
            for (var t = m; t.Success; t = t.NextMatch())
            {
                if (!t.Groups[2].Value.Equals(name, StringComparison.OrdinalIgnoreCase) || t.Groups[3].Value.EndsWith("/")) continue;
                depth += t.Groups[1].Value == "/" ? -1 : 1;
                if (depth == 0) { end = t.Index + t.Length; break; }
            }
            html = html[..open] + html[end..];
        }
        return html;
    }
}
