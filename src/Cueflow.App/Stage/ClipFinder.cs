using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Cueflow.Core;
using Cueflow.Streaming;

namespace Cueflow.Stage;

/// <summary>A YouTube video found for a song.</summary>
internal sealed record ClipCandidate(string VideoId, string Title, string Channel, TimeSpan Duration, int Score);

/// <summary>
/// Finds the music video of a song: runs YouTube's own search in the hidden search page, ranks the results
/// (official video by the artist, right length, not a lyric video / live / cover) and remembers what worked
/// in %USERPROFILE%\Cueflow\clips2.json, including "no video" so a song is not searched again and again.
/// </summary>
internal sealed class ClipFinder
{
    private static readonly string CachePath = Core.AppFolders.In("clips2.json");

    private readonly WebPlayerHost _host;
    private readonly Dictionary<string, string> _cache; // song key → video id ("" = none found)

    public ClipFinder(WebPlayerHost host)
    {
        _host = host;
        try { _cache = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(CachePath)) ?? new(); }
        catch { _cache = new(); }
    }

    public static string Key(string artist, string title) => Normalize(artist) + "|" + Normalize(title);

    /// <summary>Known answer for this song: a video id, "" for "no video", null when never searched.</summary>
    public string? Cached(string artist, string title) => _cache.GetValueOrDefault(Key(artist, title));

    public void Forget(string artist, string title) => _cache.Remove(Key(artist, title));

    public void Remember(string artist, string title, string videoId)
    {
        _cache[Key(artist, title)] = videoId;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CachePath)!);
            File.WriteAllText(CachePath, JsonSerializer.Serialize(_cache));
        }
        catch (Exception ex) { Log.Warn($"Clip cache: {ex.Message}"); }
    }

    // Reads https://www.youtube.com/results?search_query=… (null until results render).
    private const string ReadResults = """
        (() => {
          const rows = [...document.querySelectorAll('ytd-video-renderer')].slice(0, 12).map(r => {
            const a = r.querySelector('a#video-title');
            if (!a) return null;
            const href = a.getAttribute('href') || '';
            const m = /[?&]v=([\w-]{11})/.exec(href);
            if (!m) return null;
            const ch = r.querySelector('ytd-channel-name a, #channel-name a');
            const time = r.querySelector('ytd-thumbnail-overlay-time-status-renderer, badge-shape .yt-badge-shape__text, #time-status');
            return { id: m[1], title: (a.getAttribute('title') || a.innerText || '').trim(),
                     channel: ch ? (ch.innerText || '').trim() : '', time: time ? (time.innerText || '').trim() : '' };
          }).filter(Boolean);
          // Results come in one by one, the channel and length a moment after the title: wait until nothing changes.
          const now = JSON.stringify(rows), w = window.__cueflowRows ??= { was: '', same: 0 };
          w.same = now === w.was ? w.same + 1 : 0;
          w.was = now;
          return rows.length && w.same >= 4 ? rows : null;
        })()
        """;

    /// <summary>One YouTube search (or two: the video, then a live performance), shared by everyone who asks for that song.</summary>
    private sealed class Search
    {
        public Task<IReadOnlyList<ClipCandidate>> Task = null!;
        public readonly DateTime At = DateTime.UtcNow;
        /// <summary>A results page did not load in time: an empty list then is no answer, and is asked again.</summary>
        public bool Unanswered;
    }

    // Every search loads YouTube in a hidden page (seconds of work, ~150 MB): one answer serves the look-ahead, the
    // video and the choices. A timeout gets only a short cooldown, never a permanent "no video".
    private static readonly TimeSpan KeepNothing = TimeSpan.FromMinutes(30);
    private readonly Dictionary<string, Search> _searches = new();

    private static bool Reusable(Search s, TimeSpan keepNothing) =>
        !s.Task.IsCompleted || (!s.Task.IsFaulted && !s.Task.IsCanceled &&
                                (s.Task.Result.Count > 0 || DateTime.UtcNow - s.At < (s.Unanswered ? TimeSpan.FromSeconds(25) : keepNothing)));

    /// <summary>Best videos for the song, best first (empty when nothing fits). A search made ahead of time is used again.</summary>
    public Task<IReadOnlyList<ClipCandidate>> SearchAsync(string artist, string title, TimeSpan duration)
    {
        var key = Key(artist.Split(',', '&')[0], title);
        if (_searches.TryGetValue(key, out var known) && Reusable(known, KeepNothing)) return known.Task;
        if (_searches.Count > 200) _searches.Clear();
        var s = _searches[key] = new Search();
        s.Task = SearchNowAsync(artist, title, duration, s);
        return s.Task;
    }

    /// <summary>False when the last search for the song got no answer from YouTube (so "no video" is not certain).</summary>
    public bool Answered(string artist, string title) =>
        !_searches.TryGetValue(Key(artist.Split(',', '&')[0], title), out var s) || !s.Unanswered;

    private async Task<IReadOnlyList<ClipCandidate>> SearchNowAsync(string artist, string title, TimeSpan duration, Search s)
    {
        var found = await SearchOnceAsync(artist, title, duration, live: false, s);
        // No music video: the artist performing the song (a concert, a live session) is the next best thing.
        return found.Count > 0 || s.Unanswered ? found : await SearchOnceAsync(artist, title, duration, live: true, s);
    }

    private async Task<IReadOnlyList<ClipCandidate>> SearchOnceAsync(string artist, string title, TimeSpan duration, bool live, Search s)
    {
        var q = $"{artist} {CleanTitle(title)} " + (live ? "live" : "official video");
        var json = await _host.ReadPageAsync("https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(q), ReadResults, TimeSpan.FromSeconds(12));
        var list = new List<ClipCandidate>();
        if (json is null) { s.Unanswered = true; return list; }
        try
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var r in doc.RootElement.EnumerateArray())
            {
                var c = new ClipCandidate(
                    r.GetProperty("id").GetString()!,
                    r.GetProperty("title").GetString() ?? "",
                    r.GetProperty("channel").GetString() ?? "",
                    ParseTime(r.GetProperty("time").GetString()), 0);
                if (Judge(c, artist, title, duration, live) is int score)
                    list.Add(c with { Score = score });
            }
        }
        catch (Exception ex) { Log.Warn($"Clip search unreadable: {ex.Message}"); }
        if (list.Count == 0) Log.Info("Clip search saw: " + json[..Math.Min(json.Length, 500)]);
        var ranked = list.OrderByDescending(c => c.Score).ToList();
        Log.Info($"Clip search '{q}': {list.Count} fit" + (ranked.Count > 0 ? $", best '{ranked[0].Title}' ({ranked[0].Score})" : ""));
        return ranked;
    }

    private readonly Dictionary<string, Search> _artistSearches = new();

    /// <summary>The artist's other music videos (to offer one for a song that has none of its own), best first.</summary>
    public Task<IReadOnlyList<ClipCandidate>> ArtistVideosAsync(string artist)
    {
        var key = Normalize(artist.Split(',', '&')[0]);
        if (key.Length == 0) return Task.FromResult<IReadOnlyList<ClipCandidate>>(Array.Empty<ClipCandidate>());
        if (_artistSearches.TryGetValue(key, out var known) && Reusable(known, TimeSpan.MaxValue)) return known.Task; // an artist's videos change rarely
        if (_artistSearches.Count > 100) _artistSearches.Clear();
        var s = _artistSearches[key] = new Search();
        s.Task = ArtistVideosNowAsync(artist.Split(',', '&')[0].Trim(), s);
        return s.Task;
    }

    private async Task<IReadOnlyList<ClipCandidate>> ArtistVideosNowAsync(string artist, Search s)
    {
        var q = $"{artist} official music video";
        var json = await _host.ReadPageAsync("https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(q), ReadResults, TimeSpan.FromSeconds(12));
        var list = new List<ClipCandidate>();
        if (json is null) { s.Unanswered = true; return list; }
        try
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var r in doc.RootElement.EnumerateArray())
            {
                var c = new ClipCandidate(r.GetProperty("id").GetString()!, r.GetProperty("title").GetString() ?? "",
                    r.GetProperty("channel").GetString() ?? "", ParseTime(r.GetProperty("time").GetString()), 0);
                if (JudgeArtistVideo(c, artist) is int score) list.Add(c with { Score = score });
            }
        }
        catch (Exception ex) { Log.Warn($"Artist videos unreadable: {ex.Message}"); }
        Log.Info($"Artist videos '{q}': {list.Count} fit");
        return list.OrderByDescending(c => c.Score).ToList();
    }

    /// <summary>A music video by this artist (any song): their name in the title or their own channel, the length of a song,
    /// and none of the lyric / audio / cover kinds.</summary>
    internal static int? JudgeArtistVideo(ClipCandidate c, string artist)
    {
        if (c.Channel.TrimEnd().EndsWith(" - Topic", StringComparison.OrdinalIgnoreCase)) return null;
        if (c.Duration > TimeSpan.Zero && (c.Duration < TimeSpan.FromMinutes(1.5) || c.Duration > TimeSpan.FromMinutes(10))) return null;
        var titleWords = Words(Normalize(c.Title));
        var titleFold = Words(Fold(c.Title));
        if (titleWords.Length == 0) return null;
        foreach (var bad in Unwanted)
            if (IndexOfWords(titleWords, bad) >= 0 || IndexOfWords(titleFold, bad) >= 0) return null;
        var credited = SplitArtists(artist);
        bool inTitle = credited.Any(a => IndexOfWords(titleWords, Words(Normalize(a))) >= 0 || IndexOfWords(titleFold, Words(Fold(a))) >= 0);
        bool own = IsArtistChannel(c.Channel, credited);
        if (!inTitle && !own) return null;
        bool strong = StrongMarkers.Any(m => IndexOfWords(titleWords, m) >= 0 || IndexOfWords(titleFold, m) >= 0);
        bool basic = strong || BasicMarkers.Any(m => IndexOfWords(titleWords, m) >= 0 || IndexOfWords(titleFold, m) >= 0);
        if (!basic) return null;
        return (own ? 3 : 0) + (inTitle ? 2 : 0) + (strong ? 3 : 1);
    }

    private static readonly string[][] Unwanted =
    {
        new[] { "lyric" }, new[] { "lyrics" }, new[] { "текст" }, new[] { "audio" },
        new[] { "visualizer" }, new[] { "visualiser" }, new[] { "live" }, new[] { "reaction" },
        new[] { "cover" }, new[] { "8d" }, new[] { "slowed" }, new[] { "sped", "up" },
        new[] { "nightcore" }, new[] { "karaoke" }, new[] { "instrumental" }, new[] { "remix" },
        new[] { "tutorial" }, new[] { "shorts" },
    };

    private static readonly string[][] StrongMarkers =
    {
        new[] { "official", "music", "video" },
        new[] { "official", "video" },
        new[] { "music", "video" },
        new[] { "mood", "video" },
        new[] { "official", "clip" },
        new[] { "clip", "officiel" },
        new[] { "відеокліп" },
        new[] { "кліп" },
        new[] { "клип" },
    };

    private static readonly string[][] LiveMarkers =
    {
        new[] { "live" }, new[] { "performance" }, new[] { "session" }, new[] { "acoustic" }, new[] { "unplugged" },
        new[] { "tiny", "desk" }, new[] { "colors" }, new[] { "наживо" }, new[] { "живий" }, new[] { "живьем" }, new[] { "лайв" },
    };

    private static readonly string[][] BasicMarkers =
    {
        new[] { "video" },
        new[] { "clip" },
    };

    /// <summary>Scores a candidate video, or returns null when it is not surely this song by this artist.</summary>
    internal static int? Judge(ClipCandidate c, string artist, string title, TimeSpan duration, bool live = false)
    {
        if (c.Channel.TrimEnd().EndsWith(" - Topic", StringComparison.OrdinalIgnoreCase))
            return null;

        if (duration > TimeSpan.Zero && c.Duration > TimeSpan.Zero)
        {
            double ratio = c.Duration.TotalSeconds / duration.TotalSeconds;
            if (ratio < 0.6 || ratio > (live ? 2.6 : 2.0)) return null;
        }

        string cleanedTitle = CleanTitle(title);
        var titleWords = Words(Normalize(c.Title));
        var titleFold = Words(Fold(c.Title));
        var songWords = Words(Normalize(cleanedTitle));
        var songFold = Words(Fold(cleanedTitle));
        var rawSongWords = Words(Normalize(title));
        var rawSongFold = Words(Fold(title));

        if (songWords.Length == 0 || titleWords.Length == 0)
            return null;

        foreach (var bad in Unwanted)
        {
            if (live && bad is ["live"]) continue;
            bool inVideo = IndexOfWords(titleWords, bad) >= 0 || IndexOfWords(titleFold, bad) >= 0;
            bool inSong = IndexOfWords(rawSongWords, bad) >= 0 || IndexOfWords(rawSongFold, bad) >= 0;
            if (inVideo && !inSong) return null;
        }

        var credited = SplitArtists(artist);
        bool titleEqualsArtist = credited.Any(a =>
        {
            var aw = Words(Normalize(a));
            var af = Words(Fold(a));
            return (aw.Length > 0 && aw.SequenceEqual(songWords)) || (af.Length > 0 && af.SequenceEqual(songFold));
        });

        bool songMatches = titleEqualsArtist
            ? MatchesWhenTitleEqualsArtist(titleWords, songWords) || MatchesWhenTitleEqualsArtist(titleFold, songFold)
            : IndexOfWords(titleWords, songWords) >= 0 || IndexOfWords(titleFold, songFold) >= 0;

        if (!songMatches)
            return null;

        bool artistInTitle = credited.Any(a =>
        {
            var aw = Words(Normalize(a));
            var af = Words(Fold(a));
            return IndexOfWords(titleWords, aw) >= 0 || IndexOfWords(titleFold, af) >= 0;
        });

        bool isArtistChannel = IsArtistChannel(c.Channel, credited);
        if (!artistInTitle && !isArtistChannel)
            return null;

        if (live)
        {
            // A performance says so in its title; a whole concert or a festival set is not this song.
            bool performed = LiveMarkers.Any(m => IndexOfWords(titleWords, m) >= 0 || IndexOfWords(titleFold, m) >= 0);
            if (!performed || IndexOfWords(titleWords, new[] { "full" }) >= 0 || IndexOfWords(titleWords, new[] { "концерт" }) >= 0 && c.Duration > TimeSpan.FromMinutes(12)) return null;
            return 2 + (artistInTitle ? 2 : 0) + (isArtistChannel ? 3 : 0);
        }

        bool hasStrongMarker = StrongMarkers.Any(m => IndexOfWords(titleWords, m) >= 0 || IndexOfWords(titleFold, m) >= 0);
        bool hasMarker = hasStrongMarker || BasicMarkers.Any(m => IndexOfWords(titleWords, m) >= 0 || IndexOfWords(titleFold, m) >= 0);
        // The artist's own channel also carries still-cover uploads, titled with the song alone.
        if (!hasMarker && !(isArtistChannel && artistInTitle))
            return null;

        int score = 3;
        if (artistInTitle) score += 2;
        if (isArtistChannel) score += 3;
        if (hasStrongMarker) score += 3;
        else if (hasMarker) score += 2;
        if (duration > TimeSpan.Zero && c.Duration > TimeSpan.Zero)
        {
            double ratio = c.Duration.TotalSeconds / duration.TotalSeconds;
            if (ratio is > 0.85 and < 1.35) score += 1;
        }
        return score;
    }

    private static bool MatchesWhenTitleEqualsArtist(string[] titleWords, string[] songWords)
    {
        int idx = IndexOfWords(titleWords, songWords);
        if (idx < 0) return false;
        if (titleWords.Length == songWords.Length) return true;
        // Remove the artist occurrence once and require the song title to still appear in the remainder.
        var rest = new string[titleWords.Length - songWords.Length];
        Array.Copy(titleWords, 0, rest, 0, idx);
        Array.Copy(titleWords, idx + songWords.Length, rest, idx, titleWords.Length - idx - songWords.Length);
        return IndexOfWords(rest, songWords) >= 0;
    }

    private static bool IsArtistChannel(string channel, string[] credited)
    {
        string chNorm = Normalize(channel).Replace(" ", "");
        string chFold = Fold(channel).Replace(" ", "");
        string chStripped = StripChannelSuffixes(chNorm);
        string chFoldStripped = StripChannelSuffixes(chFold);
        if (chNorm.Length == 0) return false;

        foreach (var a in credited)
        {
            string aNorm = Normalize(a).Replace(" ", "");
            string aFold = Fold(a).Replace(" ", "");
            if (aNorm.Length == 0) continue;
            if (chNorm == aNorm || chStripped == aNorm || chFold == aFold || chFoldStripped == aFold)
                return true;
        }
        return false;
    }

    private static string StripChannelSuffixes(string s)
    {
        string[] suffixes = { "vevo", "official", "music", "tv" };
        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (var suf in suffixes)
            {
                if (s.Length > suf.Length && s.EndsWith(suf, StringComparison.Ordinal))
                {
                    s = s[..^suf.Length];
                    changed = true;
                }
            }
        }
        return s;
    }

    private static string[] Words(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static int IndexOfWords(string[] haystack, string[] needle)
    {
        if (needle.Length == 0 || needle.Length > haystack.Length) return -1;
        for (int i = 0; i <= haystack.Length - needle.Length; i++)
        {
            bool match = true;
            for (int j = 0; j < needle.Length; j++)
            {
                if (haystack[i + j] != needle[j]) { match = false; break; }
            }
            if (match) return i;
        }
        return -1;
    }

    private static string Fold(string s) =>
        Normalize(s.ToLowerInvariant().Replace('$', 's').Replace('0', 'o').Replace('1', 'l').Replace('3', 'e').Replace('7', 't'));

    private static TimeSpan ParseTime(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return TimeSpan.Zero;
        var parts = Regex.Matches(s, @"\d+").Select(m => int.Parse(m.Value)).ToArray();
        return parts.Length switch
        {
            2 => new TimeSpan(0, parts[0], parts[1]),
            3 => new TimeSpan(parts[0], parts[1], parts[2]),
            _ => TimeSpan.Zero,
        };
    }

    private static string[] SplitArtists(string artist) =>
        Regex.Split(artist, @",|&| і | feat\.?| ft\.?| x |;", RegexOptions.IgnoreCase)
            .Select(a => a.Trim())
            .Where(a => a.Length > 0)
            .ToArray();

    /// <summary>"Song (feat. X) - Remastered 2011" → "Song".</summary>
    private static string CleanTitle(string title)
    {
        var t = Regex.Replace(title, @"\s*[\(\[][^\)\]]*(feat|ft\.|with|remaster|version|edit|mix)[^\)\]]*[\)\]]", "", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"\s+-\s+.*(remaster|version|edit|mono|stereo|live).*$", "", RegexOptions.IgnoreCase);
        return t.Trim();
    }

    private static string Normalize(string s) =>
        Regex.Replace(s.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormKC), @"[^\p{L}\p{N} ]+", " ").Replace("  ", " ").Trim();
}
