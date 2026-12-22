using System.Text.Json;
using System.Text.Json.Nodes;
using Cueflow.Core;
using Microsoft.Web.WebView2.Core;
using WinForms = System.Windows.Forms;

namespace Cueflow.Streaming;

/// <summary>
/// Diagnostics: <c>Cueflow.exe --webplayer-test &lt;service|all&gt; [outDir] [seconds]</c>. Runs without the single-instance
/// mutex (works next to a running Cueflow) and with its own profile (%USERPROFILE%\Cueflow\webview-test). Loads each
/// service's web player muted, tries to start a public track signed out, and writes what happened: key systems,
/// DRM refusals, media state, whether WebView2 reported audio, plus a screenshot of the page.
/// </summary>
internal static class WebPlayerTest
{
    private static readonly Dictionary<string, string> TestUrls = new()
    {
        ["spotifyweb"] = "https://open.spotify.com/track/4cOdK2wGLETKBW3PvgPWqT",
        ["ytmusic"] = "https://music.youtube.com/watch?v=dQw4w9WgXcQ",
        ["soundcloud"] = "https://soundcloud.com/forss/flickermood",
        ["applemusic"] = "https://music.apple.com/us/search?term=never%20gonna%20give%20you%20up",
        ["amazon"] = "https://music.amazon.com/",
    };

    private const string Kick = """
(() => {
  const sels = ['#play-pause-button', '.songs-list-row button[data-testid="play-button"]', '[data-testid="track-lockup"] button[data-testid="play-button"]', 'button.shaka-play-button', 'button.shaka-small-play-button', '.fullHero__title .sc-button-play', '.listenEngagement .sc-button-play', 'a.sc-button-play', 'button.sc-button-play',
    '[data-testid="play-button"]', 'button[data-testid="play-pause-button"]', 'music-button[icon-name="play"]', '.playButton'];
  for (const s of sels) { const el = document.querySelector(s); if (el) { el.click(); return s; } }
  const m = [...document.querySelectorAll('audio,video')][0];
  if (m) { m.play().catch(() => {}); return 'media.play'; }
  return 'nothing';
})()
""";

    private const string Inspect = """
(() => ({
  title: document.title,
  url: location.href,
  media: [...document.querySelectorAll('audio,video')].map(e => ({ playing: !e.paused, t: Math.round(e.currentTime * 10) / 10, src: !!(e.currentSrc || e.srcObject), err: e.error ? e.error.code : 0 })),
  protectedText: /protected content|DRM|Widevine|not supported in this browser|browser isn.t supported|unsupported browser/i.test(document.body ? document.body.innerText.slice(0, 20000) : ''),
}))()
""";

    public static int Run(string[] args)
    {
        var which = args.Length > 1 ? args[1] : "all";
        var outDir = args.Length > 2 ? args[2] : Path.Combine(Log.Directory, "webplayer-test");
        int seconds = args.Length > 3 && int.TryParse(args[3], out var sec) ? sec : 35;
        Directory.CreateDirectory(outDir);
        var report = Path.Combine(outDir, "webplayer-test.txt");
        var services = which == "all" ? StreamingService.All.ToList() : new[] { StreamingService.Find(which) }.OfType<StreamingService>().ToList();
        if (which.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            // Any page, e.g. a public Widevine test stream: proves protected playback in this WebView2.
            services = new() { new StreamingService("probe", "Probe", which, Array.Empty<string>(), Array.Empty<string>(), true, true, q => which) };
            TestUrls["probe"] = which;
        }
        if (services.Count == 0 && which != "ui" && which.Split(':')[0] is not ("handover" or "starts" or "pages" or "search" or "searchwarm" or "moves" or "stage")) { File.WriteAllText(report, $"unknown service '{which}'\n"); return 2; }

        WinForms.Application.SetHighDpiMode(WinForms.HighDpiMode.PerMonitorV2);
        SynchronizationContext.SetSynchronizationContext(new WinForms.WindowsFormsSynchronizationContext());
        var ctx = new WinForms.ApplicationContext();
        if (which == "ui") return RunUi(ctx, outDir);
        if (which == "stage") return Stage.StageTest.Run(ctx, report);
        if (which is "pages" or "search" or "searchwarm" or "moves") return WebStartsTest.Run(ctx, report, "", which);
        if (which.Split(':') is ["starts", var played] && args.Length > 3) return WebStartsTest.Run(ctx, report, played, args[3]);
        if (which.Split(':') is ["handover", ..] parts) return WebHandoverTest.Run(ctx, report, parts.ElementAtOrDefault(1));
        int code = 0;
        var lines = new List<string> { $"# Cueflow web player test {DateTime.Now:O} runtime={WebPlayerHost.RuntimeVersion ?? "MISSING"} seconds={seconds}" };
        void W(string s) { lines.Add(s); File.WriteAllLines(report, lines); }

        async Task Main()
        {
            var dir = Core.AppFolders.In("webview-test");
            using var host = new WebPlayerHost(dir) { Muted = Environment.GetEnvironmentVariable("CUEFLOW_WEBTEST_SOUND") != "1" };
            foreach (var svc in services)
            {
                try { await TestOne(host, svc, outDir, seconds, W); }
                catch (Exception ex) { W($"{svc.Id}: EXCEPTION {ex.Message}"); code = 1; }
            }
        }

        Main().ContinueWith(_ => ctx.ExitThread(), TaskScheduler.FromCurrentSynchronizationContext());
        WinForms.Application.Run(ctx);
        return code;
    }

    /// <summary>"--webplayer-test ui outDir": renders the accounts window and a sign-in window (WPF parts) to PNG.</summary>
    private static int RunUi(WinForms.ApplicationContext ctx, string outDir)
    {
        Loc.Initialize(null);
        var dir = Core.AppFolders.In("webview-test");
        var host = new WebPlayerHost(dir) { Muted = true };
        var accounts = new AccountsWindow(host);
        accounts.Show();
        async Task Flow()
        {
            await Task.Delay(6000);
            AppHost.Snap(accounts, outDir, "accounts");
            var yt = StreamingService.Find("ytmusic")!;
            var session = await host.EnsureAsync(yt);
            if (session is not null)
            {
                var signIn = new SignInWindow(host, session);
                signIn.Show();
                await Task.Delay(8000);
                AppHost.Snap(signIn, outDir, "signin-chrome");
                using (var fs = File.Create(Path.Combine(outDir, "signin-page.png")))
                    await session.Web.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);
                signIn.Close();
                await Task.Delay(1000);
                File.WriteAllText(Path.Combine(outDir, "ui.txt"), $"after close: visible={session.Visible} parentIsHost={session.Controller.ParentWindow != IntPtr.Zero}");
            }
            accounts.Close();
            host.Dispose();
        }
        Flow().ContinueWith(t => { if (t.Exception is not null) File.WriteAllText(Path.Combine(outDir, "ui-error.txt"), t.Exception.ToString()); ctx.ExitThread(); },
            TaskScheduler.FromCurrentSynchronizationContext());
        WinForms.Application.Run(ctx);
        return 0;
    }

    private static async Task TestOne(WebPlayerHost host, StreamingService svc, string outDir, int seconds, Action<string> w)
    {
        var events = new List<string>();
        double maxPos = 0, firstPos = -1;
        bool sawPlaying = false;
        string title = "";
        host.Message += OnMsg;
        void OnMsg(WebPlayerSession s, JsonObject m)
        {
            if (s.Service != svc) return;
            var type = m["type"]?.GetValue<string>();
            if (type == "state")
            {
                double pos = m["position"]?.GetValue<double>() ?? 0;
                bool playing = m["playing"]?.GetValue<bool>() ?? false;
                if (playing) { sawPlaying = true; if (firstPos < 0) firstPos = pos; maxPos = Math.Max(maxPos, pos); }
                title = $"{m["title"]} / {m["artist"]}";
            }
            else events.Add(m.ToJsonString());
        }

        w($"## {svc.Name} ({svc.Id}) {TestUrls[svc.Id]}");
        var session = await host.EnsureAsync(svc, TestUrls[svc.Id]);
        if (session is null) { w("  could not create WebView2"); return; }

        var start = DateTime.Now;
        int kicks = 0;
        while ((DateTime.Now - start).TotalSeconds < seconds)
        {
            await Task.Delay(1000);
            double t = (DateTime.Now - start).TotalSeconds;
            if (!sawPlaying && t > 8 && kicks < 4 && (int)t % 6 == 0)
            {
                kicks++;
                var r = await session.Web.ExecuteScriptAsync(Kick);
                events.Add($"kick@{t:0}s -> {r}");
                if (kicks == 2) session.Send("play");
            }
            if (sawPlaying && maxPos - firstPos > 4 && session.EverPlayedAudio) break;
            if (svc.Id == "probe" && session.EverPlayedAudio && t > 15) break;
        }

        var inspect = await session.Web.ExecuteScriptAsync(Inspect);
        try
        {
            using var fs = File.Create(Path.Combine(outDir, svc.Id + ".png"));
            await session.Web.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);
        }
        catch (Exception ex) { events.Add("screenshot failed: " + ex.Message); }

        // Pages the script does not know (probe URLs) report no state: read the media elements directly.
        double domTime = 0;
        try
        {
            var media = JsonNode.Parse(inspect)?["media"] as JsonArray;
            domTime = media?.Max(x => x?["playing"]?.GetValue<bool>() == true ? x["t"]?.GetValue<double>() ?? 0 : 0) ?? 0;
        }
        catch { }
        if (!sawPlaying && domTime > 3) { sawPlaying = true; firstPos = 0; maxPos = domTime; }
        bool advanced = sawPlaying && maxPos - firstPos > 2;
        var verdict = advanced && session.EverPlayedAudio ? "PLAYED AUDIO"
            : session.DrmProblem is not null ? "NEEDS BROWSER (" + session.DrmProblem + ")"
            : sawPlaying ? "reported playing, no audio/progress" : "did not play";
        w($"  verdict: {verdict}");
        w($"  track: {title}  pos {Math.Max(firstPos, 0):0.0}->{maxPos:0.0}s  audio={session.EverPlayedAudio}");
        w($"  keysystems: {string.Join(", ", session.KeySystems.Select(kv => $"{kv.Key}={kv.Value}"))}");
        w($"  page: {inspect}");
        foreach (var e in events.Take(30)) w("  event: " + (e.Length > 300 ? e[..300] + "…" : e));
        host.Message -= OnMsg;
        host.Close(svc);
    }
}
