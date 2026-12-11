using Windows.Media.Control;

namespace Cueflow.Media;

/// <summary>Diagnostics: <c>Cueflow.exe --smtc-list out.txt</c> writes the media sessions Windows shows (lock screen, quick settings).</summary>
internal static class SmtcList
{
    public static int Run(string path, string? pressNextOn = null)
    {
        var lines = new List<string>();
        try
        {
            var m = GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask().GetAwaiter().GetResult();
            var current = m.GetCurrentSession()?.SourceAppUserModelId;
            foreach (var s in m.GetSessions())
            {
                var p = s.TryGetMediaPropertiesAsync().AsTask().GetAwaiter().GetResult();
                var info = s.GetPlaybackInfo();
                if (pressNextOn is not null && s.SourceAppUserModelId.Contains(pressNextOn, StringComparison.OrdinalIgnoreCase))
                    lines.Add("next pressed: " + s.TrySkipNextAsync().AsTask().GetAwaiter().GetResult());
                lines.Add($"{(s.SourceAppUserModelId == current ? "* " : "  ")}{s.SourceAppUserModelId} | {info.PlaybackStatus} | {p.Artist} — {p.Title} | next={info.Controls.IsNextEnabled} prev={info.Controls.IsPreviousEnabled}");
            }
        }
        catch (Exception ex) { lines.Add(ex.ToString()); }
        File.WriteAllLines(path, lines);
        return 0;
    }
}
