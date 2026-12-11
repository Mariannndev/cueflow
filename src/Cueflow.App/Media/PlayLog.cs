using System.Text.Json;
using System.Text.Json.Serialization;
using Cueflow.Core;
using Cueflow.Media.Catalog;
using Cueflow.Media.Queue;

namespace Cueflow.Media;

/// <summary>One play: a track that sounded for at least half a minute (or half of itself).</summary>
internal sealed record Play(
    [property: JsonPropertyName("t")] long Time,
    [property: JsonPropertyName("ti")] string Title,
    [property: JsonPropertyName("ar")] string Artist,
    [property: JsonPropertyName("src")] string? Source,
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("art")] string? Art,
    [property: JsonPropertyName("s")] double Seconds,
    [property: JsonPropertyName("d")] double Duration)
{
    /// <summary>The track again, when it is known where it came from.</summary>
    public SourcedTrack? Track => Source is null || Id is null ? null
        : new SourcedTrack(Source, new CatalogTrack(Id, Title, Artist, "", TimeSpan.FromSeconds(Duration), Art));

    /// <summary>The first of the artists (services join several differently).</summary>
    public string MainArtist => System.Text.RegularExpressions.Regex.Split(Artist, @",|&| feat\.? | ft\.? | x | і | и ")[0].Trim();
}

/// <summary>
/// What was listened to, from every service, kept in plays.jsonl (one line a play): for the history and the statistics.
/// Counts whatever plays in Cueflow, whether the stage is on or not.
/// </summary>
internal sealed class PlayLog : IDisposable
{
    private static readonly JsonSerializerOptions Json = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly string _path = Path.Combine(AppFolders.Data, "plays.jsonl");
    private readonly MediaHub _media;
    private readonly Queues _queues;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    private readonly List<Play> _plays = new();

    private string? _key;
    private TrackInfo? _track;
    private SourcedTrack? _sourced;
    private double _heard, _duration;

    public PlayLog(MediaHub media, Queues queues)
    {
        _media = media;
        _queues = queues;
        try
        {
            if (File.Exists(_path))
                foreach (var line in File.ReadLines(_path))
                    if (line.Length > 2 && JsonSerializer.Deserialize<Play>(line) is { } p) _plays.Add(p);
        }
        catch (Exception ex) { Log.Warn($"Plays: read failed: {ex.Message}"); }
        _timer.Tick += (_, _) => Core.Safe.Run("Plays tick", () => Tick());
        _timer.Start();
    }

    public IReadOnlyList<Play> All => _plays;

    public event Action? Added;

    private void Tick()
    {
        var t = _media.Track;
        var key = t is null || t.Title.Length == 0 ? null : t.Key;
        if (key != _key)
        {
            Commit();
            _key = key;
            _track = t;
            _heard = 0;
            _sourced = null;
        }
        if (t is null || _media.State != PlayState.Playing) return;
        _heard += 1;
        if (_media.Duration.TotalSeconds > 0) _duration = _media.Duration.TotalSeconds;
        // Where it came from, while the queue still says so.
        if (_sourced is null && _queues.Playing.IsActive && _queues.Playing.Current is { } c &&
            c.Original.Title.Equals(t.Title, StringComparison.OrdinalIgnoreCase)) _sourced = c;
    }

    private void Commit()
    {
        if (_track is not { } t) return;
        if (_heard < 30 && !(_duration > 0 && _heard >= _duration / 2)) return;
        var art = _sourced?.Original.Image is { } image && image.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? image : null;
        var play = new Play(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - (long)_heard, t.Title, t.Artist, _sourced?.Source, _sourced?.Original.Id, art, _heard, _duration);
        _plays.Add(play);
        try { File.AppendAllText(_path, JsonSerializer.Serialize(play, Json) + "\n"); }
        catch (Exception ex) { Log.Warn($"Plays: write failed: {ex.Message}"); }
        _track = null;
        Added?.Invoke();
    }

    /// <summary>Newest first, those that match <paramref name="query"/> (title or artist).</summary>
    public List<Play> Find(string? query, int max)
    {
        var q = (query ?? "").Trim();
        var found = new List<Play>();
        for (int i = _plays.Count - 1; i >= 0 && found.Count < max; i--)
        {
            var p = _plays[i];
            if (q.Length == 0 || p.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || p.Artist.Contains(q, StringComparison.OrdinalIgnoreCase)) found.Add(p);
        }
        return found;
    }

    public sealed record Top(string Name, string? Artist, int Plays, double Minutes, Play Last);

    /// <summary>Plays since <paramref name="since"/>: the time, the artists and the tracks heard most.</summary>
    public (int Plays, double Minutes, List<Top> Artists, List<Top> Tracks) Stats(DateTimeOffset since)
    {
        long from = since.ToUnixTimeSeconds();
        var span = _plays.Where(p => p.Time >= from).ToList();
        var artists = span.GroupBy(p => p.MainArtist, StringComparer.OrdinalIgnoreCase)
            .Select(g => new Top(g.Last().MainArtist, null, g.Count(), g.Sum(p => p.Seconds) / 60, g.Last()))
            .OrderByDescending(x => x.Plays).ThenByDescending(x => x.Minutes).Take(10).ToList();
        var tracks = span.GroupBy(p => (p.Title.ToLowerInvariant(), p.MainArtist.ToLowerInvariant()))
            .Select(g => new Top(g.Last().Title, g.Last().Artist, g.Count(), g.Sum(p => p.Seconds) / 60, g.Last()))
            .OrderByDescending(x => x.Plays).ThenByDescending(x => x.Minutes).Take(10).ToList();
        return (span.Count, span.Sum(p => p.Seconds) / 60, artists, tracks);
    }

    public void Dispose()
    {
        _timer.Stop();
        Commit();
    }
}
