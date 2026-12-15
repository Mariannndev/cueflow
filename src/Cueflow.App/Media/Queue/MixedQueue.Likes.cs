using Cueflow.Media.Catalog;

namespace Cueflow.Media.Queue;

internal sealed partial class MixedQueue
{
    // Merge library snapshots without restarting the player or reordering the existing songs on each page.
    public void SetLikedMix(IEnumerable<SourcedTrack> likes, bool reshuffle, bool resuming = false)
    {
        if (_disposed) return;
        static (string, string) Key(SourcedTrack song) => (song.Source, song.Original.Id);
        var current = reshuffle && !IsActive && !resuming ? null : Current;
        var songs = new Dictionary<(string, string), SourcedTrack>();
        var durations = new Dictionary<string, List<double>>(StringComparer.OrdinalIgnoreCase);
        void Include(SourcedTrack t)
        {
            var song = t.Original;
            if (songs.ContainsKey(Key(t))) return;
            if (!string.IsNullOrWhiteSpace(song.Artist) && !string.IsNullOrWhiteSpace(song.Title))
            {
                var name = song.Artist.Trim() + "\n" + song.Title.Trim();
                if (!durations.TryGetValue(name, out var times)) durations[name] = times = new();
                double seconds = song.Duration.TotalSeconds;
                if (times.Any(n => n <= 0 || seconds <= 0 || Math.Abs(n - seconds) <= 3)) return;
                times.Add(seconds);
            }
            songs.Add(Key(t), t);
        }
        if (current is not null && (IsActive || resuming)) Include(current);
        foreach (var song in likes) Include(song);

        var next = new List<SourcedTrack>(songs.Count);
        if (!reshuffle)
            foreach (var old in _items)
                if (songs.Remove(Key(old), out var song)) next.Add(old == song ? old : song);

        int at = current is null ? -1 : next.FindIndex(t => Key(t) == Key(current));
        if (reshuffle && current is not null && songs.Remove(Key(current)))
        {
            at = 0;
            next.Add(current);
        }

        // Fisher-Yates insertion: each newly loaded track gets a random slot after the current one.
        foreach (var song in songs.Values)
        {
            int pos = Random.Shared.Next(at + 1, next.Count + 1);
            next.Add(song);
            (next[pos], next[^1]) = (next[^1], next[pos]);
        }
        if (reshuffle && next.Count > at + 2 && next.Count == Count && next.SequenceEqual(_items))
            (next[at + 1], next[^1]) = (next[^1], next[at + 1]);
        if (next.SequenceEqual(_items)) return;

        _history.Clear();
        _manual.Clear();
        _listGen++;
        _addedAfterCurrent = _listStart = 0;
        _lastAdvanceFromIndex = -1;
        _currentIndex = at;
        if (at < 0) { _prepared = null; SavedPosition = TimeSpan.Zero; }
        if (IsShuffled) _order = next.ToList();
        _items.Clear();
        _items.AddRange(next);
        Save();
        RaiseChanged();
    }
}
