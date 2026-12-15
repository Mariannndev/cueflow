using System.Text.Json.Nodes;
using Cueflow.Core;
using Cueflow.Media;

namespace Cueflow.Stage;

/// <summary>
/// The dots above the player: the videos the owner can pick for the song. First the ones made for this song,
/// then the artist's other videos (a song without a video of its own can still have one of theirs).
/// A pick is remembered for the song. The page's "background" setting can turn videos off altogether.
/// </summary>
internal sealed partial class StageController
{
    private List<ClipCandidate> _choices = new();
    private int _choicesRequest;

    /// <summary>What plays behind the stage: "clip" (a music video when there is one) or the page's own background.</summary>
    private string _backdrop = "clip";

    private bool VideosWanted => !_config.Current.GameMode && _backdrop == "clip" && _config.Current.Stage.MusicVideo && _wallpaper.Active is null;

    private void ReadBackdrop()
    {
        if (_config.Current.Stage.Look?["backdrop"] is JsonValue v && v.TryGetValue<string>(out var mode) && mode.Length > 0) _backdrop = mode;
    }

    private void OnBackdrop(string? mode)
    {
        mode = string.IsNullOrWhiteSpace(mode) ? "clip" : mode;
        if (mode == _backdrop) return;
        _backdrop = mode;
        Log.Info($"Stage: background {mode}");
        OnTrackChanged(_media.Track); // looks for a video again, or puts it away
    }

    /// <summary>Gathers the choices a moment after the song changed (the music starts first).</summary>
    private async Task LoadChoicesAsync(TrackInfo track, int request)
    {
        int mine = ++_choicesRequest;
        _choices = new();
        SendChoices();
        if (!VideosWanted) return;
        await Task.Delay(2500);
        if (mine != _choicesRequest || request != _clipRequest || _window is null) return;
        // A song known to have no video of its own is not searched again: the artist's videos are the choices.
        var song = _finder.Cached(track.Artist, track.Title) == "" ? Array.Empty<ClipCandidate>() : await _finder.SearchAsync(track.Artist, track.Title, _media.Duration);
        if (mine != _choicesRequest || request != _clipRequest || _window is null || !VideosWanted) return;
        if (song.Count == 0 && !_finder.Answered(track.Artist, track.Title)) return;
        var other = await _finder.ArtistVideosAsync(track.Artist);
        if (mine != _choicesRequest || request != _clipRequest) return;
        var list = song.Take(4).Concat(other.Where(o => song.All(s => s.VideoId != o.VideoId)).Take(4)).ToList();
        if (_clipId is { } now && list.All(c => c.VideoId != now)) list.Insert(0, new ClipCandidate(now, "", "", TimeSpan.Zero, 99));
        _choices = list.Take(7).ToList();
        _songChoices = song.Select(s => s.VideoId).ToHashSet();
        SendChoices();
    }

    private HashSet<string> _songChoices = new();

    private void SendChoices()
    {
        if (_window is null) return;
        var list = _choices.Count < 2 && _clipId is not null && _choices.All(c => c.VideoId == _clipId) ? new List<ClipCandidate>() : _choices;
        _window.Send(new JsonObject
        {
            ["type"] = "clipChoices",
            ["at"] = _clipId,
            ["list"] = new JsonArray(list.Select(c => (JsonNode)new JsonObject
            {
                ["id"] = c.VideoId,
                ["title"] = c.Title,
                ["channel"] = c.Channel,
                ["song"] = _songChoices.Contains(c.VideoId) || c.Score == 99,
            }).ToArray()),
        });
    }

    private void OnClipPick(string? id)
    {
        if (id is null || _choices.All(c => c.VideoId != id) || _clipSong is not { } song) return;
        Log.Info($"Stage clip: picked {id}");
        _candidates.Clear();
        _finder.Remember(song.Artist, song.Title, id);
        PlayClip(id);
    }
}
