using System.Security.Cryptography;
using System.Text;
using Cueflow.Media.Local;

namespace Cueflow.Media.Catalog;

/// <summary>
/// Resolves catalogue image references to bytes: local covers through the library, remote artwork
/// through a small memory cache backed by a disk cache in %USERPROFILE%\Cueflow\cache\img.
/// </summary>
internal static class ImageCache
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static readonly object Gate = new();
    private static readonly Core.CoverCache Memory = new(24 * 1024 * 1024, StringComparer.Ordinal);
    public static void ClearMemory() { lock (Gate) Memory.Clear(); }
    private static readonly string Dir = Core.AppFolders.In("cache", "img");

    public static LocalLibrary? Library { get; set; }

    public static string FileRef(string path) => "file:" + path;

    /// <summary>Blocking load; call from a worker thread.</summary>
    public static byte[]? Load(string? reference)
    {
        if (string.IsNullOrEmpty(reference)) return null;
        if (reference.StartsWith("file:", StringComparison.Ordinal))
            return Library?.GetCover(reference[5..]);

        lock (Gate)
            if (Memory.TryGetValue(reference, out var hit)) return hit;

        byte[]? bytes = null;
        var file = Path.Combine(Dir, Hash(reference));
        try
        {
            if (File.Exists(file)) bytes = File.ReadAllBytes(file);
            else if (reference.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                bytes = Http.GetByteArrayAsync(reference).GetAwaiter().GetResult();
                Directory.CreateDirectory(Dir);
                var tmp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllBytes(tmp, bytes);
                try { File.Move(tmp, file, overwrite: true); } catch { File.Delete(tmp); }
            }
        }
        catch
        {
            return null; // offline or a busy file: asked again next time, not remembered as "no cover"
        }

        lock (Gate)
        {
            Memory.Put(reference, bytes);
        }
        return bytes;
    }

    private static string Hash(string s) =>
        Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(s)))[..24].ToLowerInvariant();
}
