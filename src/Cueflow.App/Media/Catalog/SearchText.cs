using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Cueflow.Media.Catalog;

/// <summary>
/// Typed words against titles and names. What the owner already has is found with it at once, no service asked, and the
/// hits a service sends are put in order: the very track that was typed first.
/// </summary>
internal static partial class SearchText
{
    /// <summary>One track's names as they are compared: without case, accents, decoration and punctuation.</summary>
    private sealed record Plained(string Words, string Title, string ShortTitle, string[] Artists);

    // Kept as long as the track itself: a liked list of thousands is prepared once, not at every letter.
    private static readonly ConditionalWeakTable<object, Plained> Prepared = new();

    [GeneratedRegex(@"\s*[\(\[\{].*?[\)\]\}]|\s+(feat|ft)\.?\s.*$|\s+[-–—]\s+[^-–—]*\b(remaster(ed)?|version|edit|mono|stereo)\b.*$", RegexOptions.IgnoreCase)]
    private static partial Regex Additions();

    // Another recording than the song itself: it comes after the song, unless it was asked for.
    [GeneratedRegex(@"\b(cover|karaoke|instrumental|live|slowed|sped|speed|remix|nightcore|8d|tribute|tutorial|lesson|reaction|mashup|bootleg|guitar|piano|drums?|acoustic|кавер|караоке|ремікс|ремикс)\b", RegexOptions.IgnoreCase)]
    private static partial Regex OtherVersion();

    /// <summary>
    /// Letters and digits only, in lower case: "⨢N̟O̟R̟T̟H̟⨢" is "north", "тёмный" is "темныи" like "темный". Punctuation parts words
    /// ("AC/DC": "ac dc") or, with <paramref name="join"/>, is left out ("E.C.H.O": "echo").
    /// </summary>
    public static string Plain(string? text, bool join = false)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var plain = new StringBuilder(text.Length);
        foreach (var rune in text.Normalize(NormalizationForm.FormKD).EnumerateRunes())
        {
            if (Rune.IsLetterOrDigit(rune)) plain.Append(Rune.ToLowerInvariant(rune).ToString());
            else if (Rune.GetUnicodeCategory(rune) is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.EnclosingMark
                or System.Globalization.UnicodeCategory.SpacingCombiningMark) continue;
            else if ((!join || Rune.IsWhiteSpace(rune)) && plain.Length > 0 && plain[^1] != ' ') plain.Append(' ');
        }
        return plain.ToString().TrimEnd();
    }

    private static string Bare(string? text) => Plain(text, join: true).Replace(" ", "");

    private static Plained Prepare(string title, string artist, string album)
    {
        var all = $"{title} {artist} {album}";
        var artists = artist.Split(',', ';', '&').Append(artist).Select(Bare).Where(a => a.Length > 0).Distinct().ToArray();
        return new Plained($" {Plain(all)} {Plain(all, join: true)}", Bare(title), OtherVersion().IsMatch(title) ? "" : Bare(Additions().Replace(title, "")), artists);
    }

    // Short words must begin a word of the track, longer ones may stand inside one.
    private static bool Holds(string words, string word) => words.Contains(" " + word, StringComparison.Ordinal) || (word.Length >= 4 && words.Contains(word, StringComparison.Ordinal));

    /// <summary>
    /// 3: the very track that was typed, or one by the artist that was; 2: the same but for additions such as "(feat. …)" or
    /// "- Remastered"; 1: it holds every word; 0: it does not.
    /// </summary>
    private static int Score(Plained names, string bare, string[] words)
    {
        if (bare.Length == 0) return 0;
        bool Is(string title) => title.Length > 0 && (bare == title || Array.Exists(names.Artists, a => bare == a + title || bare == title + a));
        if (Is(names.Title) || Array.IndexOf(names.Artists, bare) >= 0) return 3;
        if (Is(names.ShortTitle)) return 2;
        return Array.TrueForAll(words, w => Holds(names.Words, w)) ? 1 : 0;
    }

    public static int Score(string title, string artist, string album, string query) =>
        Score(Prepare(title, artist, album), Bare(query), Plain(query).Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The tracks that hold every typed word, the closest first and otherwise in their own order.</summary>
    public static List<T> Find<T>(IEnumerable<T> all, Func<T, (string Title, string Artist, string Album)> names, string query, int max) where T : class
    {
        var words = Plain(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var bare = Bare(query);
        if (bare.Length < 2) return new();
        return all.Select(t => (Track: t, Score: Score(Of(t, names), bare, words))).Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score).Take(max).Select(x => x.Track).ToList();
    }

    /// <summary>All of <paramref name="found"/>, the closest first; hits a service found in its own way keep their order behind them.</summary>
    public static IEnumerable<SourcedTrack> Rank(IEnumerable<SourcedTrack> found, string query)
    {
        var words = Plain(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var bare = Bare(query);
        return found.OrderByDescending(t => Score(Of(t, Names), bare, words));
    }

    private const int OwnFirst = 8;

    /// <summary>
    /// The list that is shown: a few of the owner's own tracks (liked ones and files), then what the services found. Each
    /// track stands there once.
    /// </summary>
    public static List<SourcedTrack> Order(IEnumerable<SourcedTrack> liked, IReadOnlyList<SourcedTrack> found, string query, int max) =>
        Rank(liked.Concat(found.Where(t => t.Source == SourcedTrack.Local)), query).Take(OwnFirst)
            .Concat(Rank(found.Where(t => t.Source != SourcedTrack.Local), query))
            .DistinctBy(t => t.Source + "|" + t.Original.Id).Take(max).ToList();

    public static (string Title, string Artist, string Album) Names(SourcedTrack t) => (t.Original.Title, t.Original.Artist, t.Original.Album);

    private static Plained Of<T>(T track, Func<T, (string Title, string Artist, string Album)> names) where T : class => Prepared.GetValue(track, _ =>
    {
        var (title, artist, album) = names(track);
        return Prepare(title ?? "", artist ?? "", album ?? "");
    });

    /// <summary><c>Cueflow.exe --search-selftest</c>.</summary>
    public static int SelfTest()
    {
        int failed = 0;
        void Check(string name, bool ok, string seen = "")
        {
            if (!ok) failed++;
            Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}{(ok || seen.Length == 0 ? "" : " (" + seen + ")")}");
        }
        SourcedTrack T(string artist, string title, string album = "") => new(SourcedTrack.Spotify, new CatalogTrack(artist + title, title, artist, album, TimeSpan.Zero, null));
        var mine = new[]
        {
            T("тёмный лес", "⨢N̟O̟R̟T̟H̟⨢"), T("тёмный лес", "𝐄.𝐂.𝐇.𝐎’"), T("AC/DC", "Thunderstruck"), T("Nirvana", "Lithium"), T("Nirvana", "Lithium - Remastered 2021"),
            T("D-Band", "Одно и то же"), T("Гурт", "Моє літо"), T("Océane", "Été"), T("5birds", "LONELY (feat. Some One)", "LONELY"), T("Queen", "Under Pressure"),
        };
        string Hits(string query) => string.Join(" | ", Find(mine, Names, query, 20).Select(t => t.Original.Title));
        void Finds(string query, params string[] titles) => Check($"'{query}' finds {(titles.Length == 0 ? "nothing" : string.Join(" | ", titles))}", Hits(query) == string.Join(" | ", titles), Hits(query));
        Finds("north", "⨢N̟O̟R̟T̟H̟⨢");
        Finds("темный лес north", "⨢N̟O̟R̟T̟H̟⨢");
        Finds("echo", "𝐄.𝐂.𝐇.𝐎’");
        Finds("ac dc", "Thunderstruck");
        Finds("acdc thunder", "Thunderstruck");
        Finds("lithium nirvana", "Lithium", "Lithium - Remastered 2021");
        Finds("NIRVANA  lithium", "Lithium", "Lithium - Remastered 2021");
        Finds("d-band", "Одно и то же");
        Finds("dband одно", "Одно и то же");
        Finds("МОЄ ЛІТО", "Моє літо");
        Finds("ete", "Été");
        Finds("lonely 5birds", "LONELY (feat. Some One)");
        Finds("een"); // three letters inside "Queen" begin no word of it
        Finds("nirvana bleach");
        Finds("a");
        Finds("  ");
        var sent = new[]
        {
            T("ScottishTeeVee", "Nirvana - Lithium - The best HD"), T("Somebody", "Smells"), T("GN'R Nerd", "Nirvana - Lithium (Guitar Cover)"), T("Nirvana", "Lithium (Live)"),
            T("Nirvana", "Lithium - Remastered 2021"), T("Nirvana", "Lithium"),
        };
        void Ranks(string what, string query, params string[] titles)
        {
            var seen = string.Join(" | ", Rank(sent, query).Take(titles.Length).Select(t => t.Original.Title));
            Check(what, seen == string.Join(" | ", titles), seen);
        }
        Ranks("the very track comes first, then the same one remastered, then what only holds the words, then the rest", "nirvana lithium",
            "Lithium", "Lithium - Remastered 2021", "Nirvana - Lithium - The best HD", "Nirvana - Lithium (Guitar Cover)", "Lithium (Live)", "Smells");
        Ranks("a live version that was asked for comes first", "lithium live", "Lithium (Live)");
        sent = new[] { T("Nirvana", "Come As You Are"), T("Sam Smith", "Nirvana"), T("Nirvana, Somebody", "Dumb") };
        Ranks("an artist's name keeps the order the service gave", "nirvana", "Come As You Are", "Nirvana", "Dumb");
        var liked = Enumerable.Range(0, 12).Select(i => T("Band", "One more " + i)).Append(T("Metallica", "One")).ToArray();
        var list = Order(liked, new[] { new SourcedTrack(SourcedTrack.Local, T("Me", "One of mine").Original), T("U2", "One"), T("Metallica", "One"), T("Drake", "One Dance") }, "one", 45);
        Check("own tracks come first, but only a few of them, and none twice",
            list[0].Original.Artist == "Metallica" && list.FindIndex(t => t.Original.Artist == "U2") == 8 && list.Count(t => t.Original.Artist == "Metallica") == 1 && list.Count == 10,
            string.Join(" | ", list.Select(t => t.Original.Title)));
        var many = Enumerable.Range(0, 5000).Select(i => T("artist " + i, "title " + i * 7)).ToArray();
        Find(many, Names, "warm up", 20);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Find(many, Names, "title 34965", 20);
        Check("5000 tracks are looked through in a moment", clock.ElapsedMilliseconds < 40, clock.ElapsedMilliseconds + " ms");
        Console.WriteLine(failed == 0 ? "ALL CHECKS PASSED" : $"{failed} FAILED");
        return failed == 0 ? 0 : 1;
    }
}
