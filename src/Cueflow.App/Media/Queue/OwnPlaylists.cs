using System.Text.Json;
using Cueflow.Core;
using Cueflow.Media.Catalog;

namespace Cueflow.Media.Queue;

/// <summary>A playlist that exists only in Cueflow; its tracks may come from different services.</summary>
internal sealed class OwnPlaylist
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";

    /// <summary>A picture's address on the web, or the name of a file next to the playlists; null: the first track's cover.</summary>
    public string? Cover { get; set; }

    public List<SavedTrack> Items { get; set; } = new();

    public IReadOnlyList<SourcedTrack> Tracks => Items.Select(i => i.ToTrack()).OfType<SourcedTrack>().ToList();
}

/// <summary>The owner's playlists, kept in %USERPROFILE%\Cueflow\playlists.</summary>
internal sealed class OwnPlaylists
{
    public static readonly string Folder = AppFolders.In("playlists");
    private static readonly string FilePath = Path.Combine(Folder, "playlists.json");

    private readonly List<OwnPlaylist> _all = new();

    public OwnPlaylists()
    {
        if (!File.Exists(FilePath)) return;
        try { _all = JsonSerializer.Deserialize<List<OwnPlaylist>>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception ex)
        {
            Log.Warn($"Playlists unreadable: {ex.Message}");
            try { File.Copy(FilePath, FilePath + ".broken", overwrite: true); } catch { } // never overwrite the owner's lists with an empty one
        }
    }

    public IReadOnlyList<OwnPlaylist> All => _all;
    public OwnPlaylist? Find(string? id) => _all.FirstOrDefault(p => p.Id == id);

    public OwnPlaylist Create(string name, IEnumerable<SourcedTrack> tracks)
    {
        var p = new OwnPlaylist { Id = Guid.NewGuid().ToString("N")[..12], Name = name, Items = tracks.Select(SavedTrack.From).ToList() };
        _all.Add(p);
        Save();
        return p;
    }

    /// <summary>Takes the playlist out of the list and says where it stood; its picture stays until <see cref="Forget"/>.</summary>
    public int Delete(OwnPlaylist p)
    {
        int at = _all.IndexOf(p);
        _all.Remove(p);
        Save();
        return at;
    }

    public void Restore(OwnPlaylist p, int at)
    {
        if (_all.Contains(p)) return;
        _all.Insert(Math.Clamp(at, 0, _all.Count), p);
        Save();
    }

    public static void Forget(OwnPlaylist p) => DropPicture(p);

    /// <summary>The owner's own picture (JPEG or PNG bytes).</summary>
    public void SetPicture(OwnPlaylist p, byte[] image)
    {
        DropPicture(p);
        Directory.CreateDirectory(Folder);
        p.Cover = $"{p.Id}-{DateTime.UtcNow.Ticks:x}.jpg"; // a new name each time, so no old picture is shown from a cache
        File.WriteAllBytes(Path.Combine(Folder, p.Cover), image);
        Save();
    }

    public void SetCover(OwnPlaylist p, string? url)
    {
        if (url == p.Cover) return;
        DropPicture(p);
        p.Cover = url;
        Save();
    }

    private static void DropPicture(OwnPlaylist p)
    {
        if (p.Cover is not { Length: > 0 } c || c.Contains('/')) return;
        try { File.Delete(Path.Combine(Folder, Path.GetFileName(c))); } catch (Exception ex) { Log.Warn($"Playlist picture: {ex.Message}"); }
        p.Cover = null;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(_all));
            File.Move(FilePath + ".tmp", FilePath, overwrite: true);
        }
        catch (Exception ex) { Log.Warn($"Playlists not saved: {ex.Message}"); }
    }
}
