using System.Text.Json.Nodes;
using Cueflow.Media.Catalog;
using Cueflow.Streaming;

namespace Cueflow.Stage;

internal sealed partial class StageController
{
    private bool _mixOpened, _mixScheduled;
    private string[] _mixSources = Array.Empty<string>();
    private LibraryList[] _mixLists = Array.Empty<LibraryList>();
    private readonly Dictionary<string, DateTime> _mixReads = new();

    private void OpenMix(bool shuffle)
    {
        _mixOpened = true;
        _mixSources = WebLibrary.Sources.Where(_catalogs.Library.IsConnected).ToArray();
        _mixLists = _mixSources.Select(WebLibrary.Liked).ToArray();
        foreach (var list in _mixLists)
        {
            if (!_listTracks.ContainsKey(list.Url) && _catalogs.Library.CachedTracks(list) is { } cached)
                _listTracks[list.Url] = cached;
            if (_likedReads.TryGetValue(list.Url, out var task) && !task.IsCompleted) continue;
            if (_mixReads.TryGetValue(list.Url, out var last) && DateTime.UtcNow - last < TimeSpan.FromMinutes(3)) continue;
            _ = ReadLikedAsync(list);
        }
        RefreshMix(shuffle);
        OnQueuesChanged(); // also send a cached tab when no song changed
    }

    // Large libraries arrive a page at a time. Publish a batch at most once per second.
    private async void ScheduleMix()
    {
        if (_mixScheduled) return;
        _mixScheduled = true;
        await Task.Delay(1000);
        _mixScheduled = false;
        if (_pageReady) Core.Safe.Run("Liked mix", () => RefreshMix(false));
    }

    private void RefreshMix(bool shuffle)
    {
        bool loading = _mixLists.Any(l => _likedReads.TryGetValue(l.Url, out var task) && !task.IsCompleted);
        var tracks = _mixLists.SelectMany(l => _listTracks.GetValueOrDefault(l.Url) ?? Array.Empty<SourcedTrack>());
        _queues.Mix.SetLikedMix(tracks, shuffle, _queues.Playing == _queues.Mix && _media.IsUpcomingActive);
        _window?.Send(new JsonObject { ["type"] = "mixStatus", ["loading"] = loading, ["connected"] = _mixLists.Length });
    }
}
