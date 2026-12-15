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

    public StageArt() => _ = Task.Run(TrimOldCovers);

    private static void TrimOldCovers()
    {
        try
        {
            if (!Directory.Exists(Dir)) return;
            var cutoff = DateTime.UtcNow.AddDays(-30);
            foreach (var f in new DirectoryInfo(Dir).EnumerateFiles())
            {
                if (f.LastWriteTimeUtc >= cutoff || f.Extension is not (".jpg" or ".png" or ".webp")) continue;
                var key = Path.GetFileNameWithoutExtension(f.Name);
                if (key.Length != 24 || !key.All(Uri.IsHexDigit)) continue;
                f.Refresh();
                if (f.Exists && f.LastWriteTimeUtc < cutoff) f.Delete();
            }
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

    // All callers run on the stage dispatcher. Share in-flight reads between the queue, library
    // and search, and create a bounded number of workers instead of one waiter per album.
    private const int Readers = 4;
    private readonly SemaphoreSlim _slots = new(Readers, Readers);
    private readonly Dictionary<string, Task<string?>> _pending = new();

    public async Task<bool> LoadAsync(IEnumerable<string?> references, Func<bool> wanted)
    {
        var missing = references.OfType<string>().Where(r => r.Length > 0 && !_byRef.ContainsKey(r)).Distinct().ToArray();
        if (missing.Length == 0 || !wanted()) return false;
        int next = 0;
        bool changed = false;
        async Task Worker()
        {
            while (next < missing.Length && wanted())
            {
                var key = missing[next++];
                if (!_byRef.TryGetValue(key, out var url))
                {
                    if (!_pending.TryGetValue(key, out var task))
                        _pending[key] = task = ReadAsync(key);
                    try { url = await task; }
                    finally { _pending.Remove(key); }
                    if (_byRef.Count >= 8192) _byRef.Remove(_byRef.Keys.First());
                    _byRef[key] = url;
                }
                changed |= url is not null;
            }
        }
        await Task.WhenAll(Enumerable.Range(0, Math.Min(missing.Length, Readers)).Select(_ => Worker()));
        return changed;
    }

    private async Task<string?> ReadAsync(string key)
    {
        await _slots.WaitAsync();
        try { return await Task.Run(() => ImageCache.Load(key) is { Length: > 0 } bytes ? Save(bytes) : null); }
        catch { return null; }
        finally { _slots.Release(); }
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
                // Several tracks may share an album. Publish the complete file at once.
                var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllBytes(temp, bytes);
                    try { File.Move(temp, path); }
                    catch (IOException) when (File.Exists(path)) { }
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            else if (File.GetLastWriteTimeUtc(path) < DateTime.UtcNow.AddDays(-1))
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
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
