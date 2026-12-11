using System.Text.Json;
using Cueflow.Core;
using NAudio.CoreAudioApi;

namespace Cueflow.Audio;

/// <summary>
/// Critical rule of Module 7: every app whose session volume / mute / output device Cueflow touches gets its
/// original state back on exit, logoff, shutdown or crash. Originals are written to disk before the first
/// change (volume-guard.json), so even a killed process is repaired at the next start, and an app that was
/// closed at that moment is repaired when it next plays.
/// </summary>
internal static class VolumeGuard
{
    private sealed record Entry(string SessionId, string Process, float Volume, bool Mute);

    private static readonly object Gate = new();
    private static readonly Dictionary<string, Entry> Volumes = new();
    private static readonly HashSet<string> Routed = new(StringComparer.OrdinalIgnoreCase);
    private static Timer? _retry;
    private static int _retryTicks;

    private static string FilePath => Path.Combine(ConfigStore.DirectoryPath, "volume-guard.json");

    private sealed class Saved
    {
        public List<Entry> Volumes { get; set; } = new();
        public List<string> Routed { get; set; } = new();
    }

    /// <summary>Call once at start (after ShutdownGuard.Install): repairs what a previous run left behind.</summary>
    public static void Initialize()
    {
        ShutdownGuard.Register("restore app volumes", RestoreAll);
        try
        {
            if (!File.Exists(FilePath)) return;
            var saved = JsonSerializer.Deserialize<Saved>(File.ReadAllText(FilePath));
            if (saved is null) return;
            lock (Gate)
            {
                foreach (var e in saved.Volumes) Volumes[e.SessionId] = e;
                foreach (var r in saved.Routed) Routed.Add(r);
            }
            Log.Warn($"Volume guard: previous run did not finish cleanly, restoring {saved.Volumes.Count} app volume(s), {saved.Routed.Count} route(s)");
            RestoreAll();
            EnsureRetry();
        }
        catch (Exception ex) { Log.Warn($"Volume guard recovery: {ex.Message}"); }
    }

    /// <summary>Apps that were closed when their state had to be restored: retry every 10 s for an hour, as they come back.</summary>
    public static void EnsureRetry()
    {
        lock (Gate)
        {
            if (_retry is not null || !PendingUnlocked) return;
            _retryTicks = 0;
            _retry = new Timer(_ =>
            {
                RestoreAll();
                lock (Gate)
                    if (!PendingUnlocked || ++_retryTicks > 360) { _retry?.Dispose(); _retry = null; }
            }, null, 10_000, 10_000);
        }
    }

    private static bool PendingUnlocked => Volumes.Count > 0 || Routed.Count > 0;

    private static bool Pending { get { lock (Gate) return Volumes.Count > 0 || Routed.Count > 0; } }

    /// <summary>Remember a session's original state before Cueflow changes it (first call wins).</summary>
    public static void Remember(AudioSessionControl s, string processName)
    {
        string id;
        try { id = s.GetSessionIdentifier; }
        catch { return; }
        lock (Gate)
        {
            if (Volumes.ContainsKey(id)) return;
            try { Volumes[id] = new Entry(id, processName, s.SimpleAudioVolume.Volume, s.SimpleAudioVolume.Mute); }
            catch { return; }
            Persist();
        }
    }

    /// <summary>An app's output was redirected (per-app default device); undone on exit.</summary>
    public static void RememberRoute(string processName)
    {
        lock (Gate)
            if (Routed.Add(processName)) Persist();
    }

    public static void ForgetRoute(string processName)
    {
        lock (Gate)
            if (Routed.Remove(processName)) Persist();
    }

    public static IReadOnlyCollection<string> RoutedApps { get { lock (Gate) return Routed.ToArray(); } }

    /// <summary>Restores every remembered session and route that can be reached now. Safe from any thread, any number of times.</summary>
    public static void RestoreAll()
    {
        List<Entry> volumes;
        List<string> routed;
        lock (Gate) { volumes = Volumes.Values.ToList(); routed = Routed.ToList(); }
        if (volumes.Count == 0 && routed.Count == 0) return;

        foreach (var app in routed)
            if (AudioRouting.ResetApp(app))
                lock (Gate) Routed.Remove(app);

        if (volumes.Count > 0)
        {
            var byId = volumes.ToDictionary(v => v.SessionId);
            try
            {
                using var en = new MMDeviceEnumerator();
                foreach (var dev in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                {
                    try
                    {
                        var mgr = dev.AudioSessionManager;
                        mgr.RefreshSessions();
                        var sessions = mgr.Sessions;
                        for (int i = 0; i < sessions.Count; i++)
                        {
                            var s = sessions[i];
                            if (!byId.TryGetValue(s.GetSessionIdentifier, out var e)) continue;
                            s.SimpleAudioVolume.Volume = e.Volume;
                            s.SimpleAudioVolume.Mute = e.Mute;
                            Log.Info($"Volume guard: {e.Process} back to {e.Volume:P0}{(e.Mute ? " (muted)" : "")}");
                            lock (Gate) Volumes.Remove(e.SessionId);
                        }
                    }
                    catch (Exception ex) { Log.Warn($"Volume guard on {dev.FriendlyName}: {ex.Message}"); }
                }
            }
            catch (Exception ex) { Log.Warn($"Volume guard: {ex.Message}"); }
        }
        lock (Gate) Persist();
    }

    private static void Persist()
    {
        try
        {
            if (Volumes.Count == 0 && Routed.Count == 0)
            {
                if (File.Exists(FilePath)) File.Delete(FilePath);
                return;
            }
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(new Saved { Volumes = Volumes.Values.ToList(), Routed = Routed.ToList() }));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch (Exception ex) { Log.Warn($"Volume guard save: {ex.Message}"); }
    }
}
