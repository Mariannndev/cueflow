using System.Security.Cryptography;
using System.Text.Json;
using Cueflow.Core;
using Cueflow.Media.Catalog;

namespace Cueflow.Stage;

/// <summary>Covers as files the stage page can load (%USERPROFILE%\Cueflow\stage\art).</summary>
internal sealed class StageArt
{
    private static readonly string Dir = Path.Combine(StageWindow.Folder, "art");
    private readonly Dictionary<string, string?> _byRef = new();
    private byte[]? _lastBytes;
    private string? _lastUrl;

    public StageArt()
    {
        try
        {
            if (!Directory.Exists(Dir)) return;
            foreach (var f in new DirectoryInfo(Dir).GetFiles().Where(f => f.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-30)))
                f.Delete();
        }
        catch (Exception ex) { Log.Warn($"Stage covers: {ex.Message}"); }
    }

    /// <summary>The playing track's cover.</summary>
    public string? FromBytes(byte[]? bytes)
    {
        if (bytes is not { Length: > 0 }) return null;
        if (!ReferenceEquals(bytes, _lastBytes)) { _lastUrl = Save(bytes); _lastBytes = bytes; }
        return _lastUrl;
    }

    /// <summary>Cover of a catalogue image reference if it was loaded before.</summary>
    public string? Known(string? reference) => reference is null ? null : _byRef.GetValueOrDefault(reference);

    /// <summary>Loads the references not seen yet; true when at least one new cover arrived.</summary>
    public async Task<bool> LoadAsync(IEnumerable<string?> references)
    {
        var missing = references.Where(r => !string.IsNullOrEmpty(r) && !_byRef.ContainsKey(r)).Select(r => r!).Distinct().ToList();
        if (missing.Count == 0) return false;
        using var gate = new SemaphoreSlim(6);
        var loaded = await Task.WhenAll(missing.Select(async r =>
        {
            await gate.WaitAsync();
            try { return (Ref: r, Url: await Task.Run(() => ImageCache.Load(r) is { Length: > 0 } b ? Save(b) : null)); }
            catch { return (Ref: r, Url: (string?)null); }
            finally { gate.Release(); }
        }));
        if (_byRef.Count > 1000) _byRef.Clear();
        foreach (var (r, url) in loaded) _byRef[r] = url;
        return loaded.Any(x => x.Url is not null);
    }

    private static string? Save(byte[] bytes)
    {
        try
        {
            var ext = bytes.Length > 12 && bytes[0] == 0x89 && bytes[1] == 0x50 ? "png"
                : bytes.Length > 12 && bytes[0] == 0x52 && bytes[8] == 0x57 ? "webp"
                : "jpg";
            var name = $"{Convert.ToHexString(SHA1.HashData(bytes))[..24].ToLowerInvariant()}.{ext}";
            var path = Path.Combine(Dir, name);
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllBytes(path, bytes);
            }
            else File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
            return "art/" + name;
        }
        catch (Exception ex)
        {
            Log.Warn($"Stage cover: {ex.Message}");
            return null;
        }
    }
}

/// <summary>A track that played earlier.</summary>
internal sealed record PlayedTrack(string Title, string Artist, string? Art, double Duration);

/// <summary>
/// The last tracks that played, from any service: they fill the carousel's left side when the service
/// doesn't tell what came before (%USERPROFILE%\Cueflow\stage-history.json).
/// </summary>
internal sealed class StageHistory
{
    private const int Max = 12;
    private static readonly string FilePath = Path.Combine(Path.GetDirectoryName(StageWindow.Folder)!, "stage-history.json");
    private readonly List<PlayedTrack> _items = new();

    public StageHistory()
    {
        try { if (File.Exists(FilePath)) _items = JsonSerializer.Deserialize<List<PlayedTrack>>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception ex) { Log.Warn($"Stage history: {ex.Message}"); }
    }

    /// <summary>Oldest first, without the given track.</summary>
    public IEnumerable<PlayedTrack> Except(string? artist, string? title) => _items.Where(t => t.Artist != artist || t.Title != title);

    public void Add(PlayedTrack t)
    {
        if (string.IsNullOrWhiteSpace(t.Title)) return;
        if (_items.Count > 0 && _items[^1] == t) return;
        _items.RemoveAll(x => x.Artist == t.Artist && x.Title == t.Title);
        _items.Add(t);
        if (_items.Count > Max) _items.RemoveRange(0, _items.Count - Max);
        try { File.WriteAllText(FilePath, JsonSerializer.Serialize(_items)); }
        catch (Exception ex) { Log.Warn($"Stage history: {ex.Message}"); }
    }
}
