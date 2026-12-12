using System.Collections.Concurrent;
using Cueflow.Core;
using Microsoft.Web.WebView2.Core;

namespace Cueflow.Streaming;

/// <summary>
/// Plays the web players through the device the owner picked. A page sees the real speakers only while its site
/// may use the microphone, so that permission is given for the few milliseconds the page needs to switch, then taken
/// back (Deny). The microphone itself stays unreachable: the player script blocks getUserMedia in every frame and
/// any request for it is refused.
/// </summary>
internal sealed class WebPlayerSink
{
    private readonly ConcurrentDictionary<WebPlayerSession, TaskCompletionSource<bool>> _waiting = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HashSet<string> _cleaned = new();
    private int _ask;

    /// <summary>The device's name as Windows shows it; null or "" = the Windows default.</summary>
    public string? Device { get; private set; }

    public void Set(string? device, IEnumerable<WebPlayerSession> sessions)
    {
        device = string.IsNullOrWhiteSpace(device) ? null : device;
        if (device == Device) return;
        Device = device;
        Log.Info(device is null ? "Web players: sound to the Windows default" : "Web players: sound to the chosen device");
        foreach (var s in sessions) _ = ApplyAsync(s);
    }

    /// <summary>A new page: refused is any microphone or camera request, and a stale grant left by a crash goes.</summary>
    public void Watch(WebPlayerSession s)
    {
        s.Web.PermissionRequested += (_, e) =>
        {
            if (e.PermissionKind is not (CoreWebView2PermissionKind.Microphone or CoreWebView2PermissionKind.Camera)) return;
            e.State = CoreWebView2PermissionState.Deny;
            e.SavesInProfile = false;
            e.Handled = true;
            Log.Info($"Web player {s.Service.Name}: a {e.PermissionKind} request was refused");
        };
    }

    /// <summary>The page loaded (or asked again for a new player element).</summary>
    public async Task PageAsync(WebPlayerSession s)
    {
        if (Origin(s) is { } origin && _cleaned.Add(origin))
            await Deny(s, origin);
        if (Device is not null) await ApplyAsync(s);
    }

    public void Done(WebPlayerSession s, bool ok)
    {
        if (_waiting.TryRemove(s, out var t)) t.TrySetResult(ok);
    }

    public async Task ApplyAsync(WebPlayerSession s)
    {
        var device = Device;
        if (device is null)
        {
            s.Send("sink", new { label = "", id = 0 }); // back to the default needs no permission
            return;
        }
        if (Origin(s) is not { } origin) return;
        await _gate.WaitAsync();
        try
        {
            var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiting[s] = done;
            await s.Web.Profile.SetPermissionStateAsync(CoreWebView2PermissionKind.Microphone, origin, CoreWebView2PermissionState.Allow);
            try
            {
                s.Send("sink", new { label = device, id = Interlocked.Increment(ref _ask) });
                var first = await Task.WhenAny(done.Task, Task.Delay(2000));
                bool ok = first == done.Task && done.Task.Result;
                if (!ok) Log.Info($"Web player {s.Service.Name}: the chosen device was not switched to ({(first == done.Task ? "not found" : "no answer")})");
            }
            finally
            {
                _waiting.TryRemove(s, out _);
                await Deny(s, origin);
            }
        }
        catch (Exception ex) { Log.Warn($"Web player {s.Service.Name}: output device: {ex.Message}"); }
        finally { _gate.Release(); }
    }

    private static async Task Deny(WebPlayerSession s, string origin)
    {
        try { await s.Web.Profile.SetPermissionStateAsync(CoreWebView2PermissionKind.Microphone, origin, CoreWebView2PermissionState.Deny); }
        catch (Exception ex) { Log.Warn($"Web player {s.Service.Name}: taking the permission back failed: {ex.Message}"); }
    }

    private static string? Origin(WebPlayerSession s)
    {
        try
        {
            return Uri.TryCreate(s.Web.Source, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps ? u.GetLeftPart(UriPartial.Authority) : null;
        }
        catch { return null; }
    }
}
