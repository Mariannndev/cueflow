using Cueflow.Core;

namespace Cueflow.Media.Local;

internal sealed record LocalTrack(
    string Path,
    string Title,
    string Artist,
    string AlbumArtist,
    string Album,
    uint Disc,
    uint Number,
    TimeSpan Duration)
{
    public string AlbumKey => $"{AlbumArtist}\u001f{Album}";
}

internal sealed record LocalAlbum(string Key, string Title, string Artist, IReadOnlyList<LocalTrack> Tracks)
{
    public string CoverSourcePath => Tracks[0].Path;
}

/// <summary>
/// Local music library: folders/files dropped into the player. Reads ID3 / Vorbis / MP4 tags
/// (TagLib#) and embedded covers, falling back to folder.jpg / cover.jpg next to the file.
/// </summary>
internal sealed class LocalLibrary
{
    public static readonly string[] Extensions = { ".mp3", ".flac", ".wav", ".ogg", ".m4a", ".aac", ".wma", ".opus" };

    private readonly object _gate = new();
    private readonly Dictionary<string, LocalTrack> _tracks = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, byte[]?> _coverCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Raised (on a worker thread) after tracks were added.</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<LocalTrack> Tracks
    {
        get { lock (_gate) return _tracks.Values.OrderBy(t => t.AlbumArtist).ThenBy(t => t.Album).ThenBy(t => t.Disc).ThenBy(t => t.Number).ThenBy(t => t.Title).ToList(); }
    }

    public IReadOnlyList<LocalAlbum> Albums => Tracks
        .GroupBy(t => t.AlbumKey)
        .Select(g => new LocalAlbum(g.Key, g.First().Album, g.First().AlbumArtist, g.ToList()))
        .OrderBy(a => a.Artist, StringComparer.CurrentCultureIgnoreCase)
        .ThenBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase)
        .ToList();

    public static bool IsSupported(string path) =>
        Extensions.Contains(System.IO.Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>Adds files and folders (recursively). Returns the added tracks in drop order.</summary>
    public Task<List<LocalTrack>> AddAsync(IEnumerable<string> paths) => Task.Run(() =>
    {
        var added = new List<LocalTrack>();
        foreach (var p in paths)
        {
            IEnumerable<string> files;
            try
            {
                files = Directory.Exists(p)
                    ? Directory.EnumerateFiles(p, "*.*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
                        .Where(IsSupported).OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                    : File.Exists(p) && IsSupported(p) ? new[] { p } : Array.Empty<string>();
            }
            catch (Exception ex)
            {
                Log.Warn($"Cannot read {p}: {ex.Message}");
                continue;
            }

            foreach (var f in files)
            {
                var t = Read(f);
                if (t is null) continue;
                lock (_gate) _tracks[f] = t;
                added.Add(t);
            }
        }
        if (added.Count > 0) Changed?.Invoke(this, EventArgs.Empty);
        return added;
    });

    private static LocalTrack? Read(string path)
    {
        try
        {
            using var file = TagLib.File.Create(path);
            var tag = file.Tag;
            string title = string.IsNullOrWhiteSpace(tag.Title) ? System.IO.Path.GetFileNameWithoutExtension(path) : tag.Title.Trim();
            string artist = tag.JoinedPerformers is { Length: > 0 } a ? a : tag.JoinedAlbumArtists ?? "";
            string albumArtist = tag.JoinedAlbumArtists is { Length: > 0 } aa ? aa : artist;
            string album = string.IsNullOrWhiteSpace(tag.Album)
                ? new DirectoryInfo(System.IO.Path.GetDirectoryName(path) ?? "").Name
                : tag.Album.Trim();
            return new LocalTrack(path, title, artist, albumArtist, album, tag.Disc, tag.Track, file.Properties?.Duration ?? TimeSpan.Zero);
        }
        catch
        {
            // Untagged or exotic file: still playable, name from the file.
            var dir = new DirectoryInfo(System.IO.Path.GetDirectoryName(path) ?? "").Name;
            return new LocalTrack(path, System.IO.Path.GetFileNameWithoutExtension(path), "", "", dir, 0, 0, TimeSpan.Zero);
        }
    }

    /// <summary>Embedded picture, else folder.jpg / cover.jpg / front.jpg. Cached per album folder.</summary>
    public byte[]? GetCover(string path)
    {
        lock (_gate)
            if (_coverCache.TryGetValue(path, out var cached)) return cached;

        byte[]? bytes = null;
        try
        {
            using var file = TagLib.File.Create(path);
            var pic = file.Tag.Pictures?.FirstOrDefault(p => p.Type == TagLib.PictureType.FrontCover)
                      ?? file.Tag.Pictures?.FirstOrDefault();
            bytes = pic?.Data?.Data;
        }
        catch { }

        if (bytes is null)
        {
            var dir = System.IO.Path.GetDirectoryName(path);
            if (dir is not null)
            {
                foreach (var name in new[] { "cover.jpg", "folder.jpg", "front.jpg", "cover.png", "folder.png", "AlbumArtSmall.jpg" })
                {
                    var f = System.IO.Path.Combine(dir, name);
                    if (File.Exists(f)) { try { bytes = File.ReadAllBytes(f); } catch { } break; }
                }
            }
        }

        lock (_gate)
        {
            if (_coverCache.Count > 400) _coverCache.Clear();
            _coverCache[path] = bytes;
        }
        return bytes;
    }
}
