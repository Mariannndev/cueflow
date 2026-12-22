using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cueflow.Core;
using Microsoft.Web.WebView2.Core;
using WinForms = System.Windows.Forms;

namespace Cueflow.Streaming;

/// <summary>Why a service cannot be used inside Cueflow, or how it stands.</summary>
internal enum ServiceStatus { Checking, NotSignedIn, SignedIn, NeedsBrowser, Unsupported }

/// <summary>
/// Hosts the official web players (one WebView2 each) in an off-screen tool window that never shows in the taskbar.
/// All of them share one persistent profile under %USERPROFILE%\Cueflow\webview, so the owner signs in once on the
/// real site and the cookies stay. A player is loaded only while it is needed. Must be used on the UI thread.
/// </summary>
internal sealed class WebPlayerHost : IDisposable
{
    /// <summary>Lets the hidden pages start playback when Cueflow asks (no click inside the page is possible).</summary>
    // Hidden players and the wallpaper video sit behind other windows: Chromium must not treat them as occluded
    // (it would defer or pause their media).
    internal const string BrowserArgs = "--autoplay-policy=no-user-gesture-required " +
        // HardwareMediaKeyHandling: the pages do not register with Windows' media controls. Each would show up there
        // (and in the taskbar's media icons) as one more player with its site's icon; Cueflow has its own entry.
        "--disable-features=CalculateNativeWinOcclusion,HardwareMediaKeyHandling --disable-backgrounding-occluded-windows --disable-renderer-backgrounding --disable-background-media-suspend";

    private readonly string _dataDir;
    private readonly string _statePath;
    private readonly Dictionary<string, WebPlayerSession> _sessions = new();
    private readonly Dictionary<string, Task<WebPlayerSession?>> _starting = new();
    private readonly Dictionary<string, string> _openAt = new();
    private readonly HiddenHostForm _form = new();
    private Task<CoreWebView2Environment?>? _env;
    private CoreWebView2Controller? _utility;
    private State _state;
    private bool _disposed;

    public WebPlayerHost(string? dataDir = null)
    {
        var root = Core.AppFolders.Data;
        _dataDir = dataDir ?? Path.Combine(root, "webview");
        _statePath = Path.Combine(Path.GetDirectoryName(_dataDir)!, Path.GetFileName(_dataDir) + ".services.json");
        _state = LoadState();
        _tidy.Tick += (_, _) => Core.Safe.Run("Web tidy", () => Tidy());
        _tidy.Start();
    }

    // ---------- keeping memory low ----------

    private readonly WinForms.Timer _tidy = new() { Interval = 15000 };

    /// <summary>Players the app still counts on (the one in use, the next track's): kept loaded, though asleep when silent.</summary>
    public Func<WebPlayerSession, bool>? Keep { get; set; }

    private static readonly TimeSpan SleepAfter = TimeSpan.FromSeconds(20), CloseAfter = TimeSpan.FromSeconds(90), KeepFor = TimeSpan.FromMinutes(20); // a silent page holds 300–400 MB

    /// <summary>Silent players go to sleep; ones nobody needs any more are closed (their renderer frees its memory).</summary>
    public bool GameMode { get; set; }
    public async Task ClearDiskCacheAsync()
    {
        var web = _sessions.Values.FirstOrDefault()?.Web;
        CoreWebView2Controller? temporary = null;
        try
        {
            if (web is null)
            {
                temporary = await CreateController();
                web = temporary?.CoreWebView2;
            }
            if (web is null) throw new InvalidOperationException("WebView2 unavailable");
            await web.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.DiskCache);
        }
        finally { temporary?.Close(); }
    }

    /// <summary>On battery or saving energy: no page is held longer than it is needed.</summary>
    public Func<bool>? Sparing { get; set; }

    /// <summary>Tests: how much memory is free, in GB.</summary>
    public Func<double>? Free { get; set; }

    // A track starts in a third of a second in a page that is ready, in two seconds in one that is open, and in five to
    // six where the player must be loaded first. A page takes 300 to 450 MB, so they are held only while there is plenty.
    private bool Spare(double gigabytes) => !GameMode && Sparing?.Invoke() != true && (Free?.Invoke() ?? Core.FreeMemory.Gigabytes) > gigabytes;

    /// <summary>There is memory for one more service's page, ahead of its first track.</summary>
    public bool RoomToOpen => Spare(3.5);

    /// <summary>There is memory to leave the pages of the services that do not play open.</summary>
    public bool RoomToKeep => Spare(2.5);

    /// <summary>Tests: do now what is done every 15 seconds, as if the pages had been idle for that much longer.</summary>
    public void TidyNow(TimeSpan older) => Tidy(older);

    private void Tidy(TimeSpan older = default)
    {
        if (_disposed) return;
        var now = DateTimeOffset.Now + older;
        bool keep = RoomToKeep;
        int idleSlots = GameMode ? 0 : keep ? 2 : 1;
        var closeAfter = keep ? KeepFor : CloseAfter;
        foreach (var s in _sessions.Values.OrderByDescending(x => x.LastUsed).ToList())
        {
            if (s.Visible || s.Playing) { if (s.Resting) s.Rouse(); continue; }
            var idle = now - s.LastUsed;
            if (Keep?.Invoke(s) != true && (idle > closeAfter || (--idleSlots < 0 && idle.TotalSeconds > (GameMode ? 8 : 30))))
            { Close(s.Service); continue; }
            if (idle > (GameMode ? TimeSpan.FromSeconds(6) : SleepAfter)) s.Rest();
        }
    }

    /// <summary>The installed WebView2 runtime version, or null when it is missing.</summary>
    public static string? RuntimeVersion
    {
        get
        {
            try { return CoreWebView2Environment.GetAvailableBrowserVersionString(); }
            catch { return null; }
        }
    }

    /// <summary>Tests: keep every page muted (playback still runs and is still detected).</summary>
    public bool Muted { get; set; }

    /// <summary>Tests: called with each new player before its page goes anywhere.</summary>
    public Action<WebPlayerSession>? Opening { get; set; }

    public IEnumerable<WebPlayerSession> Sessions => _sessions.Values;
    public WebPlayerSession? Get(StreamingService s) => _sessions.GetValueOrDefault(s.Id);

    /// <summary>A page message (state, lists, lyrics...) for the media provider.</summary>
    public event Action<WebPlayerSession, JsonObject>? Message;

    /// <summary>Sessions opened/closed, sign-in or DRM state changed.</summary>
    public event Action? Changed;

    public bool IsConnected(StreamingService s) => _state.Connected.Contains(s.Id);

    /// <summary>Last known DRM problem of a service (kept across runs so the list shows it before the page loads).</summary>
    public string? DrmProblem(StreamingService s) =>
        Get(s)?.DrmProblem ?? _state.Drm.GetValueOrDefault(s.Id);

    /// <summary>
    /// Call once after startup: take over sign-ins that exist in the profile but were never noted (Cueflow closed
    /// before the sign-in window did). No player is loaded here; each one loads when it has something to play.
    /// </summary>
    public async Task StartAsync()
    {
        foreach (var s in StreamingService.All.Where(s => !IsConnected(s)).ToList())
            if (await IsSignedInAsync(s) == true) SetConnected(s, true);
        ReleaseUtility();
    }

    public void SetConnected(StreamingService s, bool on)
    {
        if (on ? _state.Connected.Add(s.Id) : _state.Connected.Remove(s.Id)) SaveState();
        Changed?.Invoke();
    }

    // ---------- WebView2 ----------

    private Task<CoreWebView2Environment?> Environment2() => _env ??= CreateEnvironment();

    // Start the shared runtime while Cueflow restores its queue. No extra page or player.
    public void WarmUp() => _ = Environment2();

    /// <summary>The browser the players run in, for other pages of Cueflow (the island's) to share.</summary>
    public Task<CoreWebView2Environment?> EnvironmentAsync() => Environment2();

    /// <summary>Diagnostics: every process of the pages with its memory and the pages it holds.</summary>
    public async Task<string> DescribeProcessesAsync()
    {
        if (await Environment2() is not { } env) return "no browser";
        var lines = new List<string>();
        long total = 0;
        foreach (var info in await env.GetProcessExtendedInfosAsync())
        {
            long mb = 0;
            try { using var p = System.Diagnostics.Process.GetProcessById(info.ProcessInfo.ProcessId); mb = p.WorkingSet64 / (1024 * 1024); } catch { }
            total += mb;
            var frames = string.Join(", ", info.AssociatedFrameInfos.Select(f => { try { return new Uri(f.Source).Host + new Uri(f.Source).AbsolutePath; } catch { return f.Source; } }).Distinct().Take(4));
            lines.Add($"{info.ProcessInfo.Kind} {info.ProcessInfo.ProcessId}: {mb} MB {frames}");
        }
        using (var me = System.Diagnostics.Process.GetCurrentProcess()) lines.Insert(0, $"Cueflow itself {me.WorkingSet64 / (1024 * 1024)} MB (managed heap {GC.GetTotalMemory(false) / (1024 * 1024)} MB), pages {total} MB");
        return string.Join(Environment.NewLine + "  ", lines);
    }

    /// <summary>The browser behind every page has gone: the next page starts a new one.</summary>
    public void BrowserGone() => _env = null;

    private async Task<CoreWebView2Environment?> CreateEnvironment()
    {
        if (RuntimeVersion is null)
        {
            Log.Warn("Web players: the WebView2 runtime is not installed");
            return null;
        }
        try
        {
            Directory.CreateDirectory(_dataDir);
            var options = new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = BrowserArgs };
            var env = await CoreWebView2Environment.CreateAsync(null, _dataDir, options);
            Log.Info($"Web players: WebView2 {env.BrowserVersionString}, profile {_dataDir}");
            return env;
        }
        catch (Exception ex)
        {
            Log.Warn($"Web players: WebView2 environment failed: {ex.Message}");
            return null;
        }
    }

    private async Task<CoreWebView2Controller?> CreateController()
    {
        var env = await Environment2();
        if (env is null || _disposed) return null;
        var controller = await env.CreateCoreWebView2ControllerAsync(_form.Handle);
        controller.Bounds = new System.Drawing.Rectangle(0, 0, HiddenHostForm.W, HiddenHostForm.H);
        controller.IsVisible = true;
        var web = controller.CoreWebView2;
        web.Settings.AreDevToolsEnabled = false;
        web.Settings.IsStatusBarEnabled = false;
        Quiet(web);
        return controller;
    }

    /// <summary>
    /// Pages nobody looks at never open a dialog: "Leave site?" when Cueflow moves a page to the next track is answered
    /// "leave", and an alert or confirm a site may show is closed. Shown, they popped up over whatever the owner was doing.
    /// </summary>
    internal static void Quiet(CoreWebView2 web)
    {
        web.Settings.AreDefaultScriptDialogsEnabled = false;
        web.ScriptDialogOpening += (_, e) =>
        {
            if (e.Kind == CoreWebView2ScriptDialogKind.Beforeunload) e.Accept();
            else Log.Info($"Web page dialog closed unseen ({e.Kind}): {e.Message}");
        };
    }

    /// <summary>A WebView2 in <paramref name="parent"/> sharing the players' profile (used by the stage's music-video background).</summary>
    public async Task<CoreWebView2Controller?> CreateControllerInAsync(IntPtr parent)
    {
        var env = await Environment2();
        if (env is null || _disposed) return null;
        var controller = await env.CreateCoreWebView2ControllerAsync(parent);
        controller.CoreWebView2.Settings.AreDevToolsEnabled = false;
        controller.CoreWebView2.Settings.IsStatusBarEnabled = false;
        controller.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
        Quiet(controller.CoreWebView2);
        return controller;
    }

    /// <summary>
    /// No internet, or the site does not answer. "Connection aborted" is not among them: a page that is sent on while it
    /// still loads ends like that.
    /// </summary>
    private static bool Unanswered(CoreWebView2WebErrorStatus status) => status is CoreWebView2WebErrorStatus.HostNameNotResolved
        or CoreWebView2WebErrorStatus.Disconnected or CoreWebView2WebErrorStatus.CannotConnect or CoreWebView2WebErrorStatus.ServerUnreachable
        or CoreWebView2WebErrorStatus.Timeout or CoreWebView2WebErrorStatus.ConnectionReset;

    // Hidden, muted pages for reading a service's lists and search, so that never interrupts what plays.
    private const int MaxReaders = 2;
    private static readonly TimeSpan ReaderIdle = TimeSpan.FromSeconds(6); // a reading page holds ~150 MB
    private readonly Stack<CoreWebView2Controller> _idleReaders = new();
    private readonly SemaphoreSlim _readers = new(MaxReaders, MaxReaders);
    // What the owner waits for (the search, one page per service) does not stand behind a list that is read for a minute.
    private readonly SemaphoreSlim _askedReaders = new(3, 3);
    private int _readsRunning, _readsDone;

    /// <summary>
    /// Opens <paramref name="url"/> (a service's own page, signed in with the owner's cookies) in a hidden page and
    /// returns what <paramref name="readScript"/> reads from it, as JSON, once there is something; null when not in time.
    /// </summary>
    public async Task<string?> ReadPageAsync(string url, string readScript, TimeSpan timeout)
    {
        string? result = null;
        await ReadListAsync(url, readScript, json => { result = json; return true; }, timeout);
        if (result is null) Log.Warn($"Web page: nothing on {new Uri(url).Host} in {timeout.TotalSeconds:0}s");
        return result;
    }

    /// <summary>
    /// Like <see cref="ReadPageAsync"/>, but the script runs again and again until <paramref name="onResult"/> has enough.
    /// <paramref name="now"/>: the owner is waiting for it.
    /// </summary>
    public async Task ReadListAsync(string url, string readScript, Func<string, bool> onResult, TimeSpan timeout, CancellationToken cancel = default, bool now = false)
    {
        var places = now ? _askedReaders : _readers;
        try { await places.WaitAsync(cancel); }
        catch (OperationCanceledException) { return; }
        CoreWebView2Controller? reader = null;
        _readsRunning++;
        try
        {
            reader = _idleReaders.Count > 0 ? _idleReaders.Pop() : await CreateController();
            if (reader is null) return;
            var web = reader.CoreWebView2;
            web.IsMuted = true;
            var until = DateTime.UtcNow + timeout;
            var started = new TaskCompletionSource();
            bool reached = true;
            void OnContent(object? _, CoreWebView2DOMContentLoadedEventArgs e) => started.TrySetResult();
            void OnEnd(object? _, CoreWebView2NavigationCompletedEventArgs e)
            {
                if (!e.IsSuccess && Unanswered(e.WebErrorStatus)) reached = false; // told after the browser's own error page is there
            }
            web.DOMContentLoaded += OnContent;
            web.NavigationCompleted += OnEnd;
            try
            {
                web.Navigate(url);
                await Task.WhenAny(started.Task, Task.Delay(timeout, cancel));
                while (DateTime.UtcNow < until && reached && !cancel.IsCancellationRequested && !_disposed)
                {
                    var json = await web.ExecuteScriptAsync(readScript);
                    if (cancel.IsCancellationRequested) return;
                    if (!string.IsNullOrEmpty(json) && json != "null" && json != "[]" && onResult(json)) return;
                    await Task.WhenAny(Task.Delay(250, cancel));
                }
                if (!reached) Log.Warn($"Web page: {new Uri(url).Host} can't be reached");
            }
            finally
            {
                web.DOMContentLoaded -= OnContent;
                web.NavigationCompleted -= OnEnd;
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Web page read failed: {ex.Message}");
            try { reader?.Close(); } catch { }
            reader = null;
        }
        finally
        {
            if (reader is not null)
            {
                try { reader.CoreWebView2.Navigate("about:blank"); _idleReaders.Push(reader); }
                catch { }
            }
            places.Release();
            _readsRunning--;
            _ = CloseIdleReaders(++_readsDone, now);
        }
    }

    // The pages are closed once the last read has been over a while and no other has started or ended since,
    // whichever of two reads at once ends last. After a search they wait for the next query, if there is memory for that.
    private async Task CloseIdleReaders(int done, bool asked)
    {
        await Task.Delay(asked && RoomToOpen ? TimeSpan.FromSeconds(40) : ReaderIdle);
        if (done == _readsDone && _readsRunning == 0) CloseReaders();
    }

    /// <summary>
    /// The owner is about to search: empty pages for <paramref name="count"/> services are made ready while they type. The first
    /// rows come 0.6 to 1.1 s sooner; opening the sites ahead as well brought next to nothing.
    /// </summary>
    public async Task ReadyReadersAsync(int count)
    {
        while (RoomToOpen && _idleReaders.Count + _readsRunning < count)
        {
            if (await CreateController() is not { } page) return;
            _idleReaders.Push(page);
        }
        _ = CloseIdleReaders(++_readsDone, asked: true);
    }

    private void CloseReaders()
    {
        while (_idleReaders.Count > 0)
            try { _idleReaders.Pop().Close(); } catch { }
    }

    /// <summary>The service's player, created and pointed at its home page (or <paramref name="url"/>) if needed.</summary>
    /// <summary>Which device the players' sound goes to.</summary>
    public WebPlayerSink Sink { get; } = new();

    public Task<WebPlayerSession?> EnsureAsync(StreamingService s, string? url = null)
    {
        if (_sessions.TryGetValue(s.Id, out var existing))
        {
            if (url is not null) existing.Navigate(url);
            return Task.FromResult<WebPlayerSession?>(existing);
        }
        if (_starting.TryGetValue(s.Id, out var pending))
        {
            if (url is not null) _openAt[s.Id] = url; // asked for since: that is where it goes
            return pending;
        }
        var task = Open(s, url);
        _starting[s.Id] = task;
        return task;
    }

    private async Task<WebPlayerSession?> Open(StreamingService s, string? url)
    {
        try
        {
            var controller = await CreateController();
            if (controller is null) return null;
            var session = new WebPlayerSession(s, controller) { DrmProblem = _state.Drm.GetValueOrDefault(s.Id) };
            var web = controller.CoreWebView2;
            web.IsMuted = Muted;
            await web.AddScriptToExecuteOnDocumentCreatedAsync(WebPlayerScript.Source);
            web.WebMessageReceived += (_, e) => OnMessage(session, e.WebMessageAsJson);
            Sink.Watch(session);
            web.NewWindowRequested += (_, e) =>
            {
                // Sign-in popups (Apple ID, Google, Amazon) are needed while the owner sees the page; hidden pages get none.
                if (!session.Visible) { e.Handled = true; Log.Info($"Web player {s.Name}: popup blocked ({e.Uri})"); }
            };
            web.IsDocumentPlayingAudioChanged += (_, _) =>
            {
                if (web.IsDocumentPlayingAudio && !session.EverPlayedAudio)
                {
                    session.EverPlayedAudio = true;
                    Log.Info($"Web player {s.Name}: audio is playing");
                }
            };
            web.ProcessFailed += (_, e) => OnProcessFailed(session, e.ProcessFailedKind);
            web.NavigationCompleted += (_, e) =>
            {
                session.Unreachable = !e.IsSuccess && Unanswered(e.WebErrorStatus);
                if (session.Unreachable) Log.Warn($"Web player {s.Name}: page not loaded ({e.WebErrorStatus})");
            };
            _sessions[s.Id] = session;
            Opening?.Invoke(session);
            session.Navigate(_openAt.Remove(s.Id, out var later) ? later : url ?? s.Home);
            Log.Info($"Web player {s.Name}: opened");
            Changed?.Invoke();
            return session;
        }
        catch (Exception ex)
        {
            Log.Warn($"Web player {s.Name}: could not open: {ex.Message}");
            return null;
        }
        finally { _starting.Remove(s.Id); _openAt.Remove(s.Id); }
    }

    /// <summary>Unload a player (frees its renderer process).</summary>
    public void Close(StreamingService s)
    {
        if (!_sessions.Remove(s.Id, out var session)) return;
        try { session.Controller.Close(); } catch { }
        Log.Info($"Web player {s.Name}: closed");
        Changed?.Invoke();
    }

    private void OnProcessFailed(WebPlayerSession session, CoreWebView2ProcessFailedKind kind)
    {
        Log.Warn($"Web player {session.Service.Name}: process failed ({kind})");
        if (kind is CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
        {
            try { session.Web.Reload(); } catch { }
            return;
        }
        // A helper process (graphics, sound, network) is started again by the browser itself and the pages live on: given up
        // here, the one that plays would play on for nobody to stop, together with the next track.
        if (kind != CoreWebView2ProcessFailedKind.BrowserProcessExited) return;
        // The browser process died and every page with it; players open again when something is played.
        _sessions.Clear();
        _idleReaders.Clear();
        _utility = null;
        _env = null;
        Changed?.Invoke();
    }

    /// <summary>
    /// Any script on the service's page can post here, not only Cueflow's own: the values are read with care, and a
    /// message that still trips something is logged and dropped. An exception left to this event would close the app.
    /// </summary>
    private void OnMessage(WebPlayerSession session, string json)
    {
        JsonObject? m;
        try { m = JsonNode.Parse(json) as JsonObject; }
        catch { return; }
        if (m is null) return;

        try { Handle(session, m); }
        catch (Exception ex) { Log.Warn($"Web player {session.Service.Name}: message '{Text(m, "type")}' dropped: {ex.Message}"); }
    }

    private static string? Text(JsonObject m, string key) =>
        m[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private void Handle(WebPlayerSession session, JsonObject m)
    {
        switch (Text(m, "type"))
        {
            case "keysystems":
            {
                var result = (m["result"] as JsonObject ?? new JsonObject())
                    .ToDictionary(kv => kv.Key, kv => kv.Value is JsonValue v && v.TryGetValue<bool>(out var b) && b);
                if (result.Count == 0) break; // the browser's own error page: it could not even ask
                bool first = session.KeySystems.Count == 0;
                session.KeySystems = result;
                if (first) Log.Info($"Web player {session.Service.Name}: key systems " + string.Join(", ", result.Select(kv => $"{kv.Key}={kv.Value}")));
                bool widevine = result.GetValueOrDefault("com.widevine.alpha");
                if (session.Service.UsesDrm && !widevine) SetDrm(session, "widevine-missing");
                else if (widevine && session.DrmProblem == "widevine-missing") SetDrm(session, null);
                break;
            }
            case "drm":
            {
                // Sites probe many key systems (FairPlay, PlayReady...) and refusals are normal; only a failed
                // licence session, or encrypted media while no key system was granted, means "needs browser".
                var ev = Text(m, "event");
                var ks = Text(m, "keySystem") ?? "";
                if (ev == "granted" && ks.Length > 0) session.GrantedKeySystems.Add(ks);
                if (ev != "refused") Log.Info($"Web player {session.Service.Name}: DRM {ev} {ks} {m["step"]} {m["message"]}");
                // A licence of the track before, closed while the next one starts, is no failure; nor is anything on a page
                // that already played protected sound.
                var why = m["message"]?.ToString() ?? "";
                if (ev == "session-failed" && !session.EverPlayedAudio && !why.Contains("already closed", StringComparison.OrdinalIgnoreCase))
                    SetDrm(session, "licence: " + why);
                if (ev == "encrypted" && session.GrantedKeySystems.Count == 0) SetDrm(session, "no key system");
                break;
            }
            case "mediaError":
                Log.Warn($"Web player {session.Service.Name}: media error {m["code"]} {m["message"]}");
                break;
            case "state":
                // Real playback proves the service works here, whatever the probe said.
                if (m["playing"] is JsonValue pv && pv.TryGetValue<bool>(out var playing) && playing && session.EverPlayedAudio && session.DrmProblem is not null)
                    SetDrm(session, null);
                break;
        }
        Message?.Invoke(session, m);
    }

    private void SetDrm(WebPlayerSession session, string? problem)
    {
        if (session.DrmProblem == problem) return;
        session.DrmProblem = problem;
        if (problem is null) _state.Drm.Remove(session.Service.Id);
        else _state.Drm[session.Service.Id] = problem;
        SaveState();
        Log.Info($"Web player {session.Service.Name}: {(problem is null ? "protected playback works" : "needs browser (" + problem + ")")}");
        Changed?.Invoke();
    }

    // ---------- showing a player (sign-in) ----------

    /// <summary>Move the player into a visible window (child of <paramref name="parent"/>, <paramref name="bounds"/> in pixels).</summary>
    public void Show(WebPlayerSession session, IntPtr parent, System.Drawing.Rectangle bounds)
    {
        session.Rouse();
        session.Visible = true;
        session.Controller.ParentWindow = parent;
        session.Controller.Bounds = bounds;
        session.Controller.IsVisible = true;
        session.Web.IsMuted = Muted;
        session.Waiting = false;
        try { session.Controller.MoveFocus(CoreWebView2MoveFocusReason.Programmatic); } catch { }
        _ = NoteSignIn(session);
    }

    /// <summary>Remember the sign-in the moment it happens, not only when the window is closed properly.</summary>
    private async Task NoteSignIn(WebPlayerSession session)
    {
        while (session.Visible && !_disposed && !IsConnected(session.Service))
        {
            await Task.Delay(2000);
            if (await IsSignedInAsync(session.Service) == true) SetConnected(session.Service, true);
        }
    }

    public void Resize(WebPlayerSession session, System.Drawing.Rectangle bounds)
    {
        if (session.Visible) session.Controller.Bounds = bounds;
    }

    /// <summary>Back to the off-screen host.</summary>
    public void Hide(WebPlayerSession session)
    {
        if (!_sessions.ContainsValue(session)) return;
        session.Visible = false;
        try
        {
            session.Controller.ParentWindow = _form.Handle;
            session.Controller.Bounds = new System.Drawing.Rectangle(0, 0, HiddenHostForm.W, HiddenHostForm.H);
            session.Web.IsMuted = Muted;
        }
        catch (Exception ex) { Log.Warn($"Web player {session.Service.Name}: hide failed: {ex.Message}"); }
    }

    // ---------- accounts (cookies of Cueflow's own profile) ----------

    private async Task<CoreWebView2CookieManager?> Cookies()
    {
        var any = _sessions.Values.FirstOrDefault();
        if (any is not null) return any.Web.CookieManager;
        if (_utility is null)
        {
            _utility = await CreateController();
            _utility?.CoreWebView2.Navigate("about:blank");
        }
        return _utility?.CoreWebView2.CookieManager;
    }

    /// <summary>Signed in on the site in Cueflow's profile? Null when WebView2 is unavailable.</summary>
    public async Task<bool?> IsSignedInAsync(StreamingService s)
    {
        try
        {
            var cm = await Cookies();
            if (cm is null) return null;
            var all = await cm.GetCookiesAsync(null);
            return all.Any(c => s.IsAuthCookie(c.Name, c.Domain));
        }
        catch (Exception ex)
        {
            Log.Warn($"Web player {s.Name}: cookie check failed: {ex.Message}");
            return null;
        }
    }

    /// <summary>Diagnostics: which sign-in cookies exist and whether they outlive a restart (names only, never values).</summary>
    public async Task<string> DescribeSignInsAsync()
    {
        var cm = await Cookies();
        if (cm is null) return "no WebView2";
        var all = await cm.GetCookiesAsync(null);
        return string.Join(Environment.NewLine, StreamingService.All.Select(s =>
            $"{s.Id}: {all.Count(c => s.OwnsCookie(c.Domain))} cookies; sign-in: " +
            string.Join(", ", all.Where(c => s.IsAuthCookie(c.Name, c.Domain)).Select(c => $"{c.Name}@{c.Domain} {(c.IsSession ? "SESSION ONLY" : "until " + c.Expires.ToString("yyyy-MM-dd"))}"))));
    }

    /// <summary>Sign out: delete that site's cookies from Cueflow's profile and unload its player.</summary>
    public async Task SignOutAsync(StreamingService s)
    {
        Close(s);
        SetConnected(s, false);
        try
        {
            var cm = await Cookies();
            if (cm is null) return;
            var all = await cm.GetCookiesAsync(null);
            int n = 0;
            foreach (var c in all.Where(c => s.OwnsCookie(c.Domain))) { cm.DeleteCookie(c); n++; }
            Log.Info($"Web player {s.Name}: signed out ({n} cookies removed)");
        }
        catch (Exception ex) { Log.Warn($"Web player {s.Name}: sign-out failed: {ex.Message}"); }
        Changed?.Invoke();
    }

    /// <summary>Free the cookie helper page (after the accounts list closes).</summary>
    public void ReleaseUtility()
    {
        try { _utility?.Close(); } catch { }
        _utility = null;
    }

    // ---------- persisted state ----------

    private sealed class State
    {
        public HashSet<string> Connected { get; set; } = new();
        public Dictionary<string, string> Drm { get; set; } = new();
    }

    private State LoadState()
    {
        try
        {
            if (File.Exists(_statePath))
                return JsonSerializer.Deserialize<State>(File.ReadAllText(_statePath)) ?? new State();
        }
        catch (Exception ex) { Log.Warn($"Web players: state unreadable: {ex.Message}"); }
        return new State();
    }

    private void SaveState()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_statePath)!);
            File.WriteAllText(_statePath, JsonSerializer.Serialize(_state));
        }
        catch (Exception ex) { Log.Warn($"Web players: state not saved: {ex.Message}"); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _tidy.Dispose();
        foreach (var s in _sessions.Values)
            try { s.Controller.Close(); } catch { }
        _sessions.Clear();
        CloseReaders();
        ReleaseUtility();
        _form.Dispose();
    }

    /// <summary>The off-screen parent of the hidden players: a tool window (no taskbar button, never activated).</summary>
    private sealed class HiddenHostForm : WinForms.Form
    {
        public const int W = 1280, H = 800;
        private const int WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;

        public HiddenHostForm()
        {
            Text = "Cueflow web players";
            FormBorderStyle = WinForms.FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = WinForms.FormStartPosition.Manual;
            Bounds = new System.Drawing.Rectangle(-30000, -30000, W, H);
            // Shown (off-screen) so the pages behave like an open window; never activated.
            CreateHandle();
            ShowWindow(Handle, 4 /* SW_SHOWNOACTIVATE */);
        }

        protected override bool ShowWithoutActivation => true;

        protected override WinForms.CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
    }
}
