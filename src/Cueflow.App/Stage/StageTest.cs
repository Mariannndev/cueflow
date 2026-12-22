using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cueflow.Core;
using Cueflow.Lyrics;
using Cueflow.Media;
using Cueflow.Media.Catalog;
using Cueflow.Media.Queue;
using Cueflow.Streaming;
using WinForms = System.Windows.Forms;

namespace Cueflow.Stage;

/// <summary>
/// The stage put together as in the program: <c>Cueflow.exe --webplayer-test stage &lt;outDir&gt;</c>. Its window stands off the
/// screen, muted and signed out, and all it keeps is beside the report (<see cref="AppFolders"/>). Words are typed into the
/// page's search, a result and a track of a list are clicked, and the real sites answer. About a minute.
/// </summary>
internal static class StageTest
{
    // What goes wrong in the page, typing as the owner does, and what the list of results shows.
    private const string Hands = """
        window.problems = [];
        addEventListener('error', (e) => problems.push(e.message));
        addEventListener('unhandledrejection', (e) => problems.push(String(e.reason)));
        window.typed = (q) => { const i = document.querySelector('#search input'); i.value = q; i.dispatchEvent(new Event('input', { bubbles: true })); };
        window.listed = () => ({
          gen: searchGen,
          searching: [...document.querySelectorAll('#results li.empty')].some((li) => li.textContent === W.searching),
          rows: [...document.querySelectorAll('#results li:not(.empty):not(.head)')].map((li) => [...resultRows.values()].find((r) => r.li === li)?.t).map((t) => (t ? [t.service, t.artist, t.title].join(' | ') : '?')),
        });
        window.press = (service, title) => {
          const r = [...resultRows.values()].find((r) => r.t.service === service && (!title || r.t.title === title));
          r?.li.querySelector('.pick').click();
          return r?.t.title || '';
        };
        window.pressListed = (title) => {
          const li = [...document.querySelectorAll('#liblist li')].find((li) => li.querySelector('.pick b')?.textContent === title);
          li?.querySelector('.pick').click();
          return !!li;
        };
        true
        """;

    public static int Run(WinForms.ApplicationContext ctx, string report)
    {
        var lines = new List<string>();
        int failed = 0;
        void W(string s) { lines.Add(s); File.WriteAllLines(report, lines); }
        void Check(string what, bool ok, string more = "")
        {
            if (!ok) failed++;
            W($"{(ok ? "PASS" : "FAIL")} {what}{(more.Length > 0 ? $" ({more})" : "")}");
        }

        async Task Main()
        {
            // The page is drawn though nobody sees it, and the liked lists are not read by themselves.
            var script = Path.Combine(Path.GetDirectoryName(report)!, "stage-script.txt");
            File.WriteAllText(script, "");
            Environment.SetEnvironmentVariable("CUEFLOW_STAGE_SCRIPT", script);
            StageWindow.OffScreen = true;
            Loc.Initialize("uk");

            using var config = new ConfigStore();
            config.Current.Stage.Window = true;
            config.Current.WallpaperEnabled = false;
            using var db = new AppDatabase();
            using var host = new WebPlayerHost { Muted = true, Free = () => 8 };
            var web = new WebPlayerProvider(host);
            var local = new Media.Local.LocalFileProvider(new Media.Local.LocalLibrary());
            var browser = new Browser.BrowserMediaProvider(new Browser.BridgeServer());
            using var hub = new MediaHub(new SmtcMediaProvider(false), local, browser, web); // Windows' own players are not asked for
            var catalogs = new CatalogHub(hub, new LocalCatalog(local, config), new BrowserCatalog(browser),
                new Integrations.Spotify.SpotifyCatalog(new Integrations.Spotify.SpotifyAuth(() => null)));
            using var queues = new Queues(config, hub);
            var playback = new Playback(config, hub, queues, host);
            var lyrics = new LyricsController(hub, new LyricsService(db));
            var stage = new StageController(config, hub, catalogs, playback, lyrics, new Wallpaper.WallpaperController(config, hub, db), host, queues);

            StreamingService spotify = StreamingService.Find("spotifyweb")!, youtube = StreamingService.Find("ytmusic")!, soundcloud = StreamingService.Find("soundcloud")!;
            foreach (var s in new[] { spotify, youtube, soundcloud }) host.SetConnected(s, true);
            WebLibrary.PutLiked(SourcedTrack.Spotify, ("6LgJvl0Xdtc73RJ1mmpotq", "Paranoid Android", "Radiohead", "6:27"));

            async Task<JsonNode?> Ask(string js) => JsonNode.Parse(await stage.EvalAsync(js));
            async Task<double> Until(Func<Task<bool>> there, double seconds)
            {
                var clock = Stopwatch.StartNew();
                while (clock.Elapsed.TotalSeconds < seconds)
                {
                    if (await there()) return clock.Elapsed.TotalSeconds;
                    await Task.Delay(30);
                }
                return -1;
            }

            stage.Set(true);
            Check("the stage opens", await Until(async () => (await Ask("typeof Library === 'object' && typeof post === 'function' && S.platforms.length > 0"))?.GetValue<bool>() == true, 15) >= 0);
            await Ask(Hands);

            // ---------- search ----------

            // The last of the typed queries is timed; each pause is long enough for the one before to be sent.
            async Task<(double First, double Service, double Done, List<string> Rows, bool Early)> Search(params string[] typed)
            {
                int gen = (await Ask("searchGen"))!.GetValue<int>() + typed.Length;
                foreach (var q in typed)
                {
                    if (q != typed[0]) await Task.Delay(450);
                    await Ask($"typed({JsonSerializer.Serialize(q)})");
                }
                var clock = Stopwatch.StartNew();
                double first = -1, service = -1, done = -1;
                bool early = false;
                var rows = new List<string>();
                while (clock.Elapsed.TotalSeconds < 16 && done < 0)
                {
                    var l = (await Ask("listed()"))!;
                    if (l["gen"]!.GetValue<int>() == gen)
                    {
                        rows = l["rows"]!.AsArray().Select(x => x!.GetValue<string>()).ToList();
                        bool searching = l["searching"]!.GetValue<bool>();
                        if (rows.Count > 0 && first < 0) (first, early) = (clock.Elapsed.TotalSeconds, searching);
                        if (rows.Count > 2 && service < 0) service = clock.Elapsed.TotalSeconds;
                        if (!searching) done = clock.Elapsed.TotalSeconds;
                    }
                    await Task.Delay(30);
                }
                W($"  '{typed[^1]}': first row after {first:0.0} s, a service's rows after {service:0.0} s, all {rows.Count} after {done:0.0} s; top: {string.Join("; ", rows.Take(3))}");
                return (first, service, done, rows, early);
            }

            await Ask("openSearch()");
            var found = await Search("paranoid android");
            Check("search: the owner's own track is there before any service answers", found.First is >= 0 and < 1 && found.Early && found.Rows.FirstOrDefault() == "spotify | Radiohead | Paranoid Android", $"{found.First:0.0} s");
            Check("search: every service answers", found.Done >= 0 && SourcedTrack.Spotify is var a && new[] { a, SourcedTrack.YouTubeMusic, SourcedTrack.SoundCloud }.All(s => found.Rows.Any(r => r.StartsWith(s + " |"))),
                string.Join(", ", found.Rows.GroupBy(r => r.Split(" | ")[0]).Select(g => $"{g.Key} {g.Count()}")));
            // What YouTube Music found is the list of liked tracks that is opened later.
            var liked = (await Ask($"[...resultRows.values()].map((r) => r.t).filter((t) => t.service === '{SourcedTrack.YouTubeMusic}').slice(0, 2).map((t) => [t.key.split('|')[1], t.title, t.artist, `${{Math.floor(t.dur / 60)}}:${{Math.round(t.dur % 60)}}`])"))!
                .AsArray().Select(t => t!.AsArray().Select(x => x!.GetValue<string>()).ToArray()).Select(t => (t[0], t[1], t[2], t[3])).ToArray();
            WebLibrary.PutLiked(SourcedTrack.YouTubeMusic, liked);
            var typedOn = await Search("kar", "karma", "karma police");
            Check("search: typed on, only the last words count", typedOn.Done >= 0 && typedOn.Rows.Count > 0 && typedOn.Rows.Take(3).All(r => r.Contains("karma police", StringComparison.OrdinalIgnoreCase)));

            // ---------- a click plays that very track ----------

            async Task Plays(string what, string title, Stopwatch clock)
            {
                bool Sounds() => web.State == PlayState.Playing && web.Track?.Title == title;
                bool ok = title.Length > 0 && await Until(() => Task.FromResult(Sounds()), 50) >= 0; // an advert may come first
                double after = clock.Elapsed.TotalSeconds;
                await Task.Delay(1500);
                var shown = (await Ask("[currentItem()?.title || '', S.track?.title || '']"))!.AsArray().Select(x => x!.GetValue<string>()).ToList();
                Check(what, ok && shown.All(x => x == title) && host.Sessions.Count(s => s.Playing) == 1, $"'{title}' after {after:0.0} s; the carousel shows '{shown[0]}', the player '{shown[1]}'");
            }
            var clicked = Stopwatch.StartNew();
            await Plays("a result that is clicked plays", (await Ask($"press('{SourcedTrack.YouTubeMusic}')"))!.GetValue<string>(), clicked);

            // ---------- a list that is opened ----------

            host.Close(spotify);
            await Ask($"Library.show('{SourcedTrack.Spotify}')");
            double lists = await Until(async () => (await Ask("document.querySelectorAll('#liblist .pick').length > 0"))!.GetValue<bool>(), 5);
            await Ask($"Library.open({{ kind: 'liked', title: 'liked', url: '{WebLibrary.Liked(SourcedTrack.Spotify).Url}' }})");
            double opened = await Until(() => Task.FromResult(host.Get(spotify) is { Waiting: true }), 5);
            Check("a list that is opened: its service's player is loaded meanwhile, silent", lists >= 0 && opened >= 0 && web.State == PlayState.Playing && host.Get(youtube)!.Playing, $"after {opened:0.0} s");
            string At() => host.Get(spotify)?.Web.Source ?? "";
            await Until(() => Task.FromResult(At().StartsWith("http")), 10); // it is empty at first
            Check("and it stands at no track: Spotify's site would start it, and stop the music on the owner's phone", At().StartsWith("http") && !At().Contains("/track/"), At());

            await hub.PauseAsync();
            host.Close(youtube);
            await Ask($"Library.show('{SourcedTrack.YouTubeMusic}')");
            await Ask($"Library.open({{ kind: 'liked', title: 'liked', url: '{WebLibrary.Liked(SourcedTrack.YouTubeMusic).Url}' }})");
            await Task.Delay(5000); // looking for the track, while the player opens
            clicked.Restart();
            var second = liked.Length > 1 ? liked[1].Item2 : "";
            bool there = (await Ask($"pressListed({JsonSerializer.Serialize(second)})"))!.GetValue<bool>();
            await Plays("a track of the list that is clicked plays", there ? second : "", clicked);

            // ---------- nothing went wrong on the way ----------

            var problems = (await Ask("problems"))!.AsArray().Select(x => x!.GetValue<string>()).ToList();
            Check("no errors in the page", problems.Count == 0, string.Join("; ", problems));
            var bad = File.ReadAllLines(Log.FilePath).Where(l => l.Contains("[ERROR]") || l.Contains("[WARN]")).ToList();
            foreach (var l in bad.Take(12)) W("  log: " + l);
            Check("no errors in the log", !bad.Any(l => l.Contains("[ERROR]")), $"{bad.Count} lines to look at");
            await hub.PauseAsync();
            stage.Set(false);
        }

        Main().ContinueWith(t =>
        {
            if (t.Exception is not null) { failed++; W("FAIL " + t.Exception.InnerException); }
            W(failed == 0 ? "ALL CHECKS PASSED" : $"{failed} FAILED");
            ctx.ExitThread();
        }, TaskScheduler.FromCurrentSynchronizationContext());
        WinForms.Application.Run(ctx);
        return failed == 0 ? 0 : 1;
    }
}
