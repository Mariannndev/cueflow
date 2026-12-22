using System.Diagnostics;
using Cueflow.Core;
using WinForms = System.Windows.Forms;

namespace Cueflow.Streaming;

/// <summary>
/// Diagnostics: <c>Cueflow.exe --webplayer-test starts:&lt;service&gt; &lt;outDir&gt; &lt;tracks.tsv&gt;</c>. Plays the real site's tracks one
/// after another (signed out, muted, a new profile beside the report) and writes how long each took to sound, and what the page showed
/// meanwhile. A line of the list: address, title, length in seconds (0: not known), pause before the next one in seconds, and
/// "cold" (its page is closed before) or "early" (closed, and opened again four seconds before).
/// <c>search</c>: how long the services' own search takes, for one query, another one, and one typed with pauses;
/// <c>searchwarm</c>: the same with and without pages made ready while the owner types.
/// <c>moves</c>: how soon a page shows another track when it is opened anew, moved in place, or loaded again.
/// <c>pages</c>: how much memory the services' open pages take, in use and at rest.
/// </summary>
internal static class WebStartsTest
{
    // What the page shows of the track: its header, its button, and what its player names.
    private const string Look = """
        (() => {
          const text = (e) => (e?.innerText || e?.textContent || '').replace(/\s+/g, ' ').trim().slice(0, 40);
          let head = document.querySelector('#content .fullHero .soundTitle__title, [data-testid="entityTitle"], ytmusic-player-bar .title');
          let button = document.querySelector('#content .fullHero .sc-button-play, #content .fullHero .playButton, .l-listen-hero .sc-button-play, #play-pause-button');
          try {
            const frame = document.querySelector('iframe.webiIframe')?.contentDocument;
            head ||= frame?.querySelector('h1');
            button ||= frame?.querySelector('button.MuiButton-root');
          } catch { }
          const b = button && ((button.disabled || button.getAttribute('aria-disabled') === 'true' ? 'off' : 'on') + ' ' + (button.getAttribute('aria-label') || button.title || text(button)));
          return [location.pathname.slice(-40), 'header: ' + text(head), 'button: ' + (b || '-'), 'player: ' + (navigator.mediaSession.metadata?.title || '-').slice(0, 40)].join(' | ');
        })()
        """;

    // Why a page stays silent: what lies over it, its media, its player bar, its error texts.
    private const string Why = """
        (() => {
          const text = (e) => (e?.innerText || e?.textContent || '').replace(/\s+/g, ' ').trim().slice(0, 160);
          const all = (q) => [...document.querySelectorAll(q)].map(text).filter(Boolean).slice(0, 4);
          return JSON.stringify({ page: document.title, state: document.readyState + ' ' + document.visibilityState, signedIn: !!document.querySelector('.header__userNavButton, [data-testid="user-widget-link"]'),
            over: all('[role=dialog], .modal, #onetrust-banner-sdk, #onetrust-consent-sdk'), errors: all('[class*="rror"]'),
            media: [...document.querySelectorAll('audio, video')].map(m => m.src.slice(0, 60) + ' ready ' + m.readyState + ' ' + (m.error?.message || '')), bar: text(document.querySelector('.playControls')) });
        })()
        """;

    // A signed-out visitor is asked about cookies first: only the necessary ones.
    private const string Decline = """
        (async () => {
          for (let i = 0; i < 40; i++) {
            const no = document.querySelector('#onetrust-reject-all-handler, .ot-pc-refuse-all-handler, [aria-label*="Reject all"], [aria-label*="Відхилити все"]');
            if (no) { no.click(); return; }
            await new Promise(r => setTimeout(r, 100));
          }
        })()
        """;

    public static int Run(WinForms.ApplicationContext ctx, string report, string serviceId, string list)
    {
        var lines = new List<string>();
        void W(string s) { lines.Add(s); File.WriteAllLines(report, lines); }

        // The memory of every browser process of this profile, in MB.
        async Task Memory(string what, WebPlayerHost host, int wait)
        {
            await Task.Delay(wait);
            if (host.Sessions.FirstOrDefault() is not { } any) return;
            double sum = 0;
            int n = 0;
            foreach (var info in any.Web.Environment.GetProcessInfos())
                try { using var p = Process.GetProcessById(info.ProcessId); sum += p.PrivateMemorySize64 / 1048576.0; n++; } catch { }
            W($"{what}: {sum:0} MB in {n} processes");
        }

        async Task Pages()
        {
            using var host = new WebPlayerHost(Path.Combine(Path.GetDirectoryName(report)!, "profile")) { Muted = true, Keep = _ => true };
            foreach (var (id, url) in new[] { ("soundcloud", "https://soundcloud.com/forss/flickermood"), ("spotifyweb", "https://open.spotify.com/track/4PTG3Z6ehGkBFwjybzWkR8"), ("ytmusic", "https://music.youtube.com/watch?v=Td22tqM-9Qo") })
            {
                if (await host.EnsureAsync(StreamingService.Find(id)!, url) is not { } s) continue;
                await Memory($"{s.Service.Name} opened", host, 7000);
                s.Playing = false;
                s.Rest();
                await Memory($"{s.Service.Name} at rest", host, 4000);
            }
        }

        async Task Search()
        {
            using var host = new WebPlayerHost(Path.Combine(Path.GetDirectoryName(report)!, "profile")) { Muted = true };
            var library = new WebLibrary(host);
            CancellationTokenSource? before = null;
            async Task Ask(string query)
            {
                before?.Cancel(); // as the stage does when the owner types on
                var cancel = (before = new CancellationTokenSource()).Token;
                var clock = Stopwatch.StartNew();
                await Task.WhenAll(WebLibrary.Sources.Select(async s =>
                {
                    double first = 0;
                    var rows = await library.SearchAsync(s, query, _ => { if (first == 0) first = clock.Elapsed.TotalSeconds; }, now: true, cancel);
                    double done = clock.Elapsed.TotalSeconds;
                    W($"  '{query}' {s}: first rows after {(first > 0 ? first : done):0.0} s, {rows.Count} rows with covers after {done:0.0} s{(cancel.IsCancellationRequested ? " (given up)" : "")}{(rows.Count > 0 ? $" ({rows[0].Original.Artist} - {rows[0].Original.Title})" : "")}");
                }));
                W($"  '{query}' done after {clock.Elapsed.TotalSeconds:0.0} s");
            }
            if (list == "searchwarm")
            {
                await Ask("flickermood"); // fills the browser's cache, as it is on the owner's computer
                var queries = new Queue<string>(new[] { "paranoid android", "karma police", "no surprises", "creep radiohead" });
                foreach (bool ready in new[] { false, true, false, true })
                {
                    host.Free = () => 0; // the pages of the last query are closed after 6 s
                    await Task.Delay(6500);
                    host.Free = null;
                    W(ready ? "== pages made ready 1.5 s before" : "== the pages were closed");
                    if (ready) { _ = host.ReadyReadersAsync(3); await Task.Delay(1500); }
                    host.Free = () => 0;
                    await Ask(queries.Dequeue());
                }
                return;
            }
            W("== the first query");
            await Ask("flickermood");
            W("== another one right after");
            await Ask("lithium nirvana");
            W("== typed with pauses");
            _ = Ask("smells");
            await Task.Delay(600);
            _ = Ask("smells like");
            await Task.Delay(600);
            await Ask("smells like teen spirit");
        }

        // How soon a page shows another track: opened anew, moved in place though nothing has played in it, loaded again.
        async Task Moves()
        {
            using var host = new WebPlayerHost(Path.Combine(Path.GetDirectoryName(report)!, "profile")) { Muted = true, Keep = _ => true };
            var library = new WebLibrary(host);
            foreach (var source in WebLibrary.Sources)
            {
                var service = Media.Catalog.SourcedTrack.ServiceOf(source)!;
                var tracks = (await library.SearchAsync(source, "radiohead", null, now: true)).DistinctBy(t => t.Original.Title).Take(9).ToList();
                async Task Shown(string how, Media.Catalog.SourcedTrack t, Func<string, Task> go)
                {
                    var clock = Stopwatch.StartNew();
                    await go(WebLibrary.PageUrl(t)!);
                    string want = Media.Catalog.SearchText.Plain(t.Original.Title), seen = "";
                    while (clock.Elapsed < TimeSpan.FromSeconds(8))
                    {
                        seen = await host.Get(service)!.Web.ExecuteScriptAsync(Look);
                        var head = Media.Catalog.SearchText.Plain(service.Id == "ytmusic" ? seen.Split("player: ")[^1].Trim('"') : seen.Split("header: ")[^1].Split(" | ")[0]);
                        if (head.Length > 0 && want.StartsWith(head[..Math.Min(head.Length, 30)])) break;
                        await Task.Delay(50);
                    }
                    W($"  {service.Name}, {how}: {(clock.Elapsed.TotalSeconds < 8 ? $"shown after {clock.Elapsed.TotalSeconds:0.0} s" : "NOT shown")} ({t.Original.Title}; {seen})");
                }
                for (int i = 0; i + 2 < tracks.Count; i += 3)
                {
                    host.Close(service);
                    if (i > 0) await Shown("opened anew", tracks[i], url => host.EnsureAsync(service, url));
                    else { await host.EnsureAsync(service, service.Home); await Task.Delay(2500); }
                    await Task.Delay(1500);
                    await Shown(i > 0 ? "moved in place" : "moved in place from its home page", tracks[i + 1], url => { host.Get(service)!.Send("open", url); return Task.CompletedTask; });
                    await Task.Delay(1000);
                    await Shown("loaded again", tracks[i + 2], url => { host.Get(service)!.Navigate(url); return Task.CompletedTask; });
                }
                host.Close(service);
            }
        }

        async Task Main()
        {
            if (serviceId.Length == 0) { await (list == "pages" ? Pages() : list == "moves" ? Moves() : Search()); return; }
            var service = StreamingService.Find(serviceId) ?? throw new ArgumentException(serviceId);
            using var host = new WebPlayerHost(Path.Combine(Path.GetDirectoryName(report)!, "profile")) { Muted = true };
            using var web = new WebPlayerProvider(host) { NeededSoon = _ => true };
            var took = new List<double>();
            host.Opening = s =>
            {
                // Requests the site refuses, and what its scripts complain about.
                _ = s.Web.CallDevToolsProtocolMethodAsync("Network.enable", "{}");
                _ = s.Web.CallDevToolsProtocolMethodAsync("Log.enable", "{}");
                s.Web.GetDevToolsProtocolEventReceiver("Network.responseReceived").DevToolsProtocolEventReceived += (_, e) =>
                {
                    var r = System.Text.Json.Nodes.JsonNode.Parse(e.ParameterObjectAsJson)?["response"];
                    if (r?["status"]?.GetValue<int>() is >= 400 and var code) W($"  refused {code}: {r["url"]?.GetValue<string>().Split('?')[0]}");
                };
            };
            if (await host.EnsureAsync(service) is { } first)
            {
                await Task.Delay(2500);
                await first.Web.ExecuteScriptAsync(Decline);
                await Task.Delay(1500);
                W("before the first start: " + System.Text.RegularExpressions.Regex.Unescape(await first.Web.ExecuteScriptAsync(Why)));
                if (File.ReadAllLines(list)[0] == "cold") host.Close(service);
            }
            foreach (var line in File.ReadAllLines(list).Where(l => l.Contains('\t')))
            {
                var f = line.Split('\t');
                if (f.Length > 4)
                {
                    host.Close(service);
                    if (f[4] == "early") { await web.OpenEarlyAsync(service, service.Home); await Task.Delay(4000); }
                }
                var clock = Stopwatch.StartNew();
                W($"== {f[1]}{(f.Length > 4 ? $" ({f[4]})" : "")}");
                var start = web.PlayTrackAsync(service, f[0], f[1], TimeSpan.Zero, TimeSpan.FromSeconds(f.Length > 2 ? double.Parse(f[2]) : 0));
                var before = "";
                while (!start.IsCompleted)
                {
                    var seen = host.Get(service) is { } s ? await s.Web.ExecuteScriptAsync(Look) + $" | {(s.Playing ? "plays" : "still")} '{s.Title}' {s.Duration:0} s{(s.Advert ? " (advert)" : "")}" : "(no page)";
                    if (seen != before) W($"  {clock.Elapsed.TotalSeconds,5:0.00}  {before = seen}");
                    await Task.WhenAny(start, Task.Delay(100));
                }
                double sec = clock.Elapsed.TotalSeconds;
                if (await start) took.Add(sec);
                else if (host.Get(service) is { } silent) W("  why: " + System.Text.RegularExpressions.Regex.Unescape(await silent.Web.ExecuteScriptAsync(Why)));
                W($"  {sec,5:0.00}  {(await start ? "sounds" : "DID NOT START")}: '{web.Track?.Title}'");
                await Task.Delay(TimeSpan.FromSeconds(f.Length > 3 ? double.Parse(f[3]) : 1.5));
            }
            took.Sort();
            if (took.Count > 0) W($"started {took.Count}, median {took[took.Count / 2]:0.0} s, worst {took[^1]:0.0} s");
        }

        Main().ContinueWith(t =>
        {
            if (t.Exception is not null) W("FAILED " + t.Exception.InnerException);
            ctx.ExitThread();
        }, TaskScheduler.FromCurrentSynchronizationContext());
        WinForms.Application.Run(ctx);
        return 0;
    }
}
