using System.Text.Json.Nodes;
using Cueflow.Core;
using Cueflow.Lyrics;
using Cueflow.Media;
using Cueflow.Streaming;

namespace Cueflow.Stage;

/// <summary>
/// Artist mode: the whole stage is about one artist. Their popular songs become the queue, their photo is the
/// background and gives the colours, and a song without a video of its own plays one of the artist's other videos.
/// It ends when the owner leaves it, or when a song by someone else starts.
/// </summary>
internal sealed partial class StageController
{
    private ArtistCard? _artistMode;
    private int _artistClip, _artistClipTries;

    private void OnArtistMode(bool on)
    {
        if (on && _artist is { } a)
        {
            _artistMode = a;
            _artistClipTries = 0;
            Log.Info($"Artist mode: {a.Name} ({a.Popular.Count} songs)");
            if (a.Popular.Count > 0) _playback.Run(() => _queues.Auto.PlayListAsync(a.Popular, 0));
        }
        else
        {
            if (_artistMode is not null) Log.Info("Artist mode: off");
            _artistMode = null;
        }
        SendArtistMode();
    }

    private void SendArtistMode()
    {
        var a = _artistMode;
        _window?.Send(new JsonObject
        {
            ["type"] = "artistMode", ["on"] = a is not null, ["name"] = a?.Name, ["source"] = a?.Source, ["url"] = a?.Url,
            ["image"] = Web(a?.Image), ["banner"] = Web(a?.Banner),
        });
    }

    /// <summary>A new song: still this artist's (any of its artists), or the mode is over.</summary>
    private void ArtistModeTrack(TrackInfo? track)
    {
        _artistClipTries = 0;
        if (_artistMode is not { } a || track is null || string.IsNullOrWhiteSpace(track.Artist)) return;
        string name = LyricsService.Normalize(a.Name), artists = LyricsService.Normalize(track.Artist);
        if (name.Length > 0 && (artists.Contains(name) || LyricsService.SameWords(track.Artist, a.Name))) return;
        _artistMode = null;
        Log.Info($"Artist mode: off ({track.Artist} is someone else)");
        SendArtistMode();
        Notice(Loc.T("artistMode.ended", a.Name));
    }

    /// <summary>No video for this song: in artist mode one of the artist's own videos plays instead.</summary>
    private void NoClip()
    {
        if (_artistMode is { } a && VideosWanted && _artistClipTries < 6) { _ = ArtistClipAsync(a, _clipRequest); return; }
        HideClip();
    }

    private async Task ArtistClipAsync(ArtistCard a, int request)
    {
        IReadOnlyList<ClipCandidate> list;
        try { list = await _finder.ArtistVideosAsync(a.Name); }
        catch (Exception ex) { Log.Warn($"Artist videos {a.Name}: {ex.Message}"); list = Array.Empty<ClipCandidate>(); }
        if (request != _clipRequest) return;
        if (_artistMode != a || list.Count == 0) { HideClip(); return; }
        _artistClipTries++;
        PlayClip(list[_artistClip++ % list.Count].VideoId);
    }
}
