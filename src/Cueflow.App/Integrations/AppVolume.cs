using System.Diagnostics;
using Cueflow.Core;
using NAudio.CoreAudioApi;

namespace Cueflow.Integrations;

/// <summary>
/// Per-app volume (ISimpleAudioVolume on the app's WASAPI sessions), across every active output,
/// so it works when apps are routed to virtual devices (SteelSeries Sonar, Voicemeeter) too.
/// </summary>
internal static class AppVolume
{
    /// <summary>Process names behind an SMTC / provider source id.</summary>
    public static string[] ProcessNamesFor(string? sourceId, string? browserName = null)
    {
        if (string.IsNullOrEmpty(sourceId)) return Array.Empty<string>();
        if (sourceId.StartsWith("browser:"))
            return browserName switch
            {
                "Edge" => new[] { "msedge" },
                "Brave" => new[] { "brave" },
                "Opera" => new[] { "opera" },
                "Vivaldi" => new[] { "vivaldi" },
                _ => new[] { "chrome" },
            };

        foreach (var app in AppLauncher.All)
            if (app.PackageFamily is { } f && sourceId.StartsWith(f.Split('_')[0], StringComparison.OrdinalIgnoreCase) ||
                sourceId.Contains(app.Name.Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
                return app.ProcessNames;

        // Win32 apps report their exe name ("foobar2000.exe"); packaged ones "Family_hash!App".
        var exe = sourceId.Split('!')[0];
        return new[] { Path.GetFileNameWithoutExtension(exe.Split('_')[0]) };
    }

    public static float? Get(string[] processNames)
    {
        foreach (var s in Sessions(processNames))
        {
            try { return s.SimpleAudioVolume.Volume; }
            catch { }
        }
        return null;
    }

    public static void Set(string[] processNames, float volume)
    {
        volume = Math.Clamp(volume, 0, 1);
        foreach (var s in Sessions(processNames))
        {
            try
            {
                Cueflow.Audio.VolumeGuard.Remember(s, processNames[0]);
                s.SimpleAudioVolume.Volume = volume;
            }
            catch (Exception ex) { Log.Warn($"Set app volume failed: {ex.Message}"); }
        }
    }

    private static IEnumerable<AudioSessionControl> Sessions(string[] processNames)
    {
        if (processNames.Length == 0) yield break;
        var pids = processNames
            .SelectMany(n => { try { return Process.GetProcessesByName(n); } catch { return Array.Empty<Process>(); } })
            .Select(p => (uint)p.Id)
            .ToHashSet();
        if (pids.Count == 0) yield break;

        using var en = new MMDeviceEnumerator();
        foreach (var dev in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            SessionCollection sessions;
            try
            {
                var mgr = dev.AudioSessionManager;
                mgr.RefreshSessions();
                sessions = mgr.Sessions;
            }
            catch { continue; }

            for (int i = 0; i < sessions.Count; i++)
            {
                AudioSessionControl s;
                try { s = sessions[i]; } catch { continue; }
                if (pids.Contains(s.GetProcessID)) yield return s;
            }
        }
    }
}
