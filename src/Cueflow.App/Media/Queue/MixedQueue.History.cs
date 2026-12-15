using System.Text.Json;
using Cueflow.Core;
using Cueflow.Media.Catalog;

namespace Cueflow.Media.Queue;

internal sealed partial class MixedQueue
{
    // Shallow snapshots keep album payloads shared. Never roll playback back on an ordinary edit.
    private sealed record Edit(SourcedTrack[] Tracks, SourcedTrack[]? Order, SourcedTrack[] Manual,
        int Cursor, int ListStart, TimeSpan Position);
    private readonly LinkedList<Edit> _history = new();
    private string ClearedPath => FilePath + ".cleared";

    private void Remember()
    {
        _history.AddLast(new Edit(_items.ToArray(), _order?.ToArray(), _manual.ToArray(),
            _currentIndex, _listStart, SavedPosition));
        if (_history.Count > 20) _history.RemoveFirst();
    }

    private static PersistedQueue? ReadQueue(string path)
    {
        using var stream = File.OpenRead(path);
        var data = JsonSerializer.Deserialize<PersistedQueue>(stream, Json);
        if (data?.Items is null || data.Items.Any(t => t is null || string.IsNullOrWhiteSpace(t.Id) || string.IsNullOrWhiteSpace(t.Source)))
            return null;
        return data;
    }

    private void Restore(PersistedQueue data)
    {
        var items = data.Items.Select(x => x.ToTrack()!).ToList();
        bool Valid(int i) => i >= 0 && i < items.Count;
        _items.Clear();
        _items.AddRange(items);
        _manual.Clear();
        if (data.Manual is { } manual) foreach (var i in manual.Where(Valid)) _manual.Add(items[i]);
        _order = data.Order is { } order && order.All(Valid) && order.Distinct().Count() == order.Count
            ? order.Select(i => items[i]).ToList() : null;
        _listStart = Math.Clamp(data.ListStart, 0, Math.Max(0, items.Count - 1));
        _currentIndex = Math.Clamp(data.CurrentIndex, -1, items.Count - 1);
        IsActive = false;
    }

    private void SaveCleared()
    {
        try
        {
            var snapshot = Snapshot();
            snapshot.Position = SavedPosition.TotalSeconds;
            File.WriteAllText(ClearedPath + ".tmp", JsonSerializer.Serialize(snapshot, Json));
            File.Move(ClearedPath + ".tmp", ClearedPath, true);
        }
        catch (Exception ex) { Log.Warn($"Queue archive: {ex.Message}"); }
    }

    public bool Undo()
    {
        if (_history.Last is { } last)
        {
            var previous = last.Value;
            var current = Current;
            var cursor = current is null ? -1 : Array.FindIndex(previous.Tracks, t => ReferenceEquals(t, current));
            if (IsActive && cursor < 0) return false;
            _history.RemoveLast();
            _items.Clear();
            _items.AddRange(previous.Tracks);
            _manual.Clear();
            _manual.UnionWith(previous.Manual);
            _order = previous.Order?.ToList();
            _listStart = previous.ListStart;
            _currentIndex = cursor >= 0 ? cursor : previous.Cursor;
            if (cursor < 0) SavedPosition = previous.Position;
        }
        else
        {
            if (_items.Count != 0 || !File.Exists(ClearedPath)) return false;
            try
            {
                if (ReadQueue(ClearedPath) is not { } data) return false;
                Restore(data);
                SavedPosition = TimeSpan.FromSeconds(Math.Clamp(data.Position, 0, 864000));
            }
            catch (Exception ex) { Log.Warn($"Undo clear: {ex.Message}"); return false; }
        }
        _listGen++;
        _addedAfterCurrent = ManualCount;
        _prepared = null;
        Save();
        SavePosition();
        RaiseChanged();
        return true;
    }
}
