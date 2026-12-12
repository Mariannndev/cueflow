using System.IO;
using System.Text.Json.Nodes;
using System.Windows.Media.Imaging;
using Cueflow.Core;
using Cueflow.Media.Catalog;
using Cueflow.Streaming;
using NAudio.MediaFoundation;
using NAudio.Wave;

namespace Cueflow.Stage;

/// <summary>A moment of a song to send someone: its link from that second, a picture card, and, for the
/// owner's own files only, the piece of sound itself. Sound from the services is never saved.</summary>
internal sealed partial class StageController
{
    private void OnMomentCommand(JsonObject m)
    {
        double N(string k) => m[k] is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d) ? d : 0;
        var action = m["action"]?.GetValue<string>();
        double from = Math.Max(0, N("from")), to = Math.Max(from + 1, N("to"));
        try
        {
            switch (action)
            {
                case "copy": CopyMoment(from, to); break;
                case "image": CopyCard(m["data"]?.GetValue<string>() ?? ""); break;
                case "audio": SaveMoment(TimeSpan.FromSeconds(from), TimeSpan.FromSeconds(to)); break;
            }
        }
        catch (Exception ex) { Log.Warn($"Clip {action}: {ex.Message}"); Notice(Loc.T("clip.failed")); }
    }

    private static string Stamp(double seconds) => TimeSpan.FromSeconds(seconds).ToString(seconds >= 3600 ? @"h\:mm\:ss" : @"m\:ss");

    /// <summary>The track's page, opening at the second where the service's links can say so.</summary>
    private static string? MomentUrl(SourcedTrack t, int second)
    {
        var url = WebLibrary.PageUrl(t);
        if (url is null || !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return null;
        if (second <= 0) return url;
        return t.Source switch
        {
            SourcedTrack.YouTubeMusic => url + (url.Contains('?') ? "&" : "?") + "t=" + second,
            SourcedTrack.SoundCloud => url.Split('#')[0] + "#t=" + Stamp(second),
            _ => url, // Spotify links have no start time: the text says it
        };
    }

    private void CopyMoment(double from, double to)
    {
        if (_media.Track is not { } track) return;
        var text = $"{track.Artist} — {track.Title} ({Stamp(from)}–{Stamp(to)})";
        if (QueueDrives && _queues.Playing.Current is { } current && MomentUrl(current, (int)from) is { } url) text += "\n" + url;
        System.Windows.Clipboard.SetText(text);
        Notice(Loc.T("clip.copied"));
    }

    private void CopyCard(string data)
    {
        const string prefix = "data:image/png;base64,";
        if (!data.StartsWith(prefix, StringComparison.Ordinal) || data.Length > 12_000_000) return;
        using var bytes = new MemoryStream(Convert.FromBase64String(data[prefix.Length..]));
        System.Windows.Clipboard.SetImage(BitmapFrame.Create(bytes, BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
        Notice(Loc.T("clip.pictureCopied"));
    }

    private void SaveMoment(TimeSpan from, TimeSpan to)
    {
        if (!_media.IsLocalActive || _media.Local.Current is not { } file) return;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = string.Concat($"{file.Artist} - {file.Title}".Split(Path.GetInvalidFileNameChars())),
            Filter = "MP3|*.mp3",
            DefaultExt = ".mp3",
        };
        if (dialog.ShowDialog(_window) != true) return;
        var path = dialog.FileName;
        _ = Task.Run(() =>
        {
            try
            {
                MediaFoundationApi.Startup();
                using var reader = new MediaFoundationReader(file.Path);
                var piece = new NAudio.Wave.SampleProviders.OffsetSampleProvider(reader.ToSampleProvider()) { SkipOver = from, Take = to - from };
                MediaFoundationEncoder.EncodeToMp3(piece.ToWaveProvider16(), path, 192_000);
                Notice(Loc.T("clip.saved"));
            }
            catch (Exception ex) { Log.Warn($"Clip audio: {ex.Message}"); Notice(Loc.T("clip.failed")); }
        });
    }
}
