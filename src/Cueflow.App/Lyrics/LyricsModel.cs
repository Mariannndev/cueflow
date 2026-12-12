using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Cueflow.Lyrics;

/// <summary>A sung word with its own start time (enhanced LRC "&lt;mm:ss.xx&gt;word").</summary>
internal sealed record LyricWord(TimeSpan Time, string Text);

/// <summary>
/// One line. <see cref="Text"/> is the main vocal; <see cref="Adlibs"/> holds the parenthesised
/// backing vocals ("(yeah)", "(uh)") that the styles show rising beside the main line.
/// </summary>
internal sealed record LyricLine(TimeSpan Time, string Text, IReadOnlyList<string> Adlibs, IReadOnlyList<LyricWord>? Words = null)
{
    public bool IsEmpty => Text.Length == 0 && Adlibs.Count == 0;
}

internal sealed record LyricsDoc(
    IReadOnlyList<LyricLine> Lines,
    bool Synced,
    string Source,
    string? SourceId = null,
    string? Title = null,
    string? Artist = null,
    bool Instrumental = false)
{
    public static readonly LyricsDoc Empty = new(Array.Empty<LyricLine>(), false, "none");

    /// <summary>Index of the line being sung at <paramref name="t"/>, -1 before the first line.</summary>
    public int IndexAt(TimeSpan t)
    {
        int lo = 0, hi = Lines.Count - 1, found = -1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            if (Lines[mid].Time <= t) { found = mid; lo = mid + 1; }
            else hi = mid - 1;
        }
        return found;
    }

    /// <summary>Serialized as LRC (synced) or plain text, for the cache.</summary>
    public string ToText()
    {
        var sb = new StringBuilder();
        foreach (var l in Lines)
        {
            var text = l.Adlibs.Count == 0 ? l.Text : $"{l.Text} {string.Join(' ', l.Adlibs.Select(a => $"({a})"))}".Trim();
            if (Synced) sb.Append('[').Append(Lrc.FormatTime(l.Time)).Append(']');
            sb.AppendLine(text);
        }
        return sb.ToString();
    }
}

/// <summary>LRC / plain-text parsing, adlib extraction.</summary>
internal static class Lrc
{
    private static readonly Regex TimeTag = new(@"\[(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?\]", RegexOptions.Compiled);
    private static readonly Regex WordTag = new(@"<(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?>", RegexOptions.Compiled);
    private static readonly Regex OffsetTag = new(@"\[offset:\s*([+-]?\d+)\]", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex MetaTag = new(@"^\[[a-z]+:.*\]$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Adlib = new(@"\(([^()]{1,60})\)", RegexOptions.Compiled);
    private static readonly Regex SectionHeader = new(@"^\[[^\]]*(verse|chorus|bridge|intro|outro|hook|pre-chorus|post-chorus|refrain|interlude|instrumental|lyrics|текст|приспів|куплет|бридж|інтро|аутро|програш|припев|переход|вступ)[^\]]*\]$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static bool LooksSynced(string text) => TimeTag.IsMatch(text);

    public static LyricsDoc Parse(string text, string source, string? sourceId = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return LyricsDoc.Empty with { Source = source };
        return LooksSynced(text) ? ParseLrc(text, source, sourceId) : ParsePlain(text, source, sourceId);
    }

    public static LyricsDoc ParseLrc(string text, string source, string? sourceId = null)
    {
        var offset = OffsetTag.Match(text) is { Success: true } om ? TimeSpan.FromMilliseconds(int.Parse(om.Groups[1].Value)) : TimeSpan.Zero;
        var lines = new List<LyricLine>();
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            var line = raw.Trim();
            var tags = new List<TimeSpan>();
            int pos = 0;
            Match m;
            while ((m = TimeTag.Match(line, pos)).Success && m.Index == pos)
            {
                tags.Add(ParseTime(m) - offset); // LRC offset: positive = lyrics come earlier
                pos = m.Index + m.Length;
            }
            if (tags.Count == 0) continue;
            var body = line[pos..].Trim();

            IReadOnlyList<LyricWord>? words = null;
            if (WordTag.IsMatch(body))
            {
                var list = new List<LyricWord>();
                var matches = WordTag.Matches(body);
                for (int i = 0; i < matches.Count; i++)
                {
                    int start = matches[i].Index + matches[i].Length;
                    int end = i + 1 < matches.Count ? matches[i + 1].Index : body.Length;
                    var w = body[start..end];
                    if (w.Trim().Length > 0) list.Add(new LyricWord(ParseTime(matches[i]) - offset, w));
                }
                body = WordTag.Replace(body, "").Trim();
                if (list.Count > 0) words = list;
            }

            var (main, adlibs) = SplitAdlibs(body);
            foreach (var t in tags) lines.Add(new LyricLine(t < TimeSpan.Zero ? TimeSpan.Zero : t, main, adlibs, words));
        }
        lines.Sort((a, b) => a.Time.CompareTo(b.Time));
        return new LyricsDoc(lines, lines.Count > 0, source, sourceId);
    }

    public static LyricsDoc ParsePlain(string text, string source, string? sourceId = null)
    {
        var lines = new List<LyricLine>();
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            var line = raw.Trim();
            if (MetaTag.IsMatch(line) || SectionHeader.IsMatch(line)) continue;
            var (main, adlibs) = SplitAdlibs(line);
            lines.Add(new LyricLine(TimeSpan.Zero, main, adlibs));
        }
        while (lines.Count > 0 && lines[0].IsEmpty) lines.RemoveAt(0);
        while (lines.Count > 0 && lines[^1].IsEmpty) lines.RemoveAt(lines.Count - 1);
        return new LyricsDoc(lines, false, source, sourceId);
    }

    /// <summary>"I'm gone (gone) tonight (yeah)" → ("I'm gone tonight", ["gone", "yeah"]). A line that is only an adlib stays as text.</summary>
    public static (string Main, IReadOnlyList<string> Adlibs) SplitAdlibs(string line)
    {
        var matches = Adlib.Matches(line);
        if (matches.Count == 0) return (line, Array.Empty<string>());
        var main = Regex.Replace(Adlib.Replace(line, ""), @"\s{2,}", " ").Trim();
        if (main.Length == 0) return (line, Array.Empty<string>());
        return (main, matches.Select(m => m.Groups[1].Value.Trim()).Where(s => s.Length > 0).ToList());
    }

    private static TimeSpan ParseTime(Match m)
    {
        int min = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        int sec = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        int ms = 0;
        if (m.Groups[3].Success)
        {
            var f = m.Groups[3].Value;
            ms = f.Length switch { 1 => int.Parse(f) * 100, 2 => int.Parse(f) * 10, _ => int.Parse(f[..3]) };
        }
        return new TimeSpan(0, 0, min, sec, ms);
    }

    public static string FormatTime(TimeSpan t) =>
        string.Create(CultureInfo.InvariantCulture, $"{(int)t.TotalMinutes:00}:{t.Seconds:00}.{t.Milliseconds / 10:00}");
}
