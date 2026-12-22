using System.Diagnostics;
using System.Text;
using Cueflow.Core;
using Cueflow.Media;
using Cueflow.Media.Catalog;
using Cueflow.Media.Queue;
using Microsoft.Web.WebView2.Core;
using WinForms = System.Windows.Forms;

namespace Cueflow.Streaming;

/// <summary>
/// Diagnostics: <c>Cueflow.exe --webplayer-test handover[:part] [outDir]</c>; the parts (turns, gone, left, queue, quick,
/// page, cold, names, offline, ads, early, idle, skips, back, warm, search, helper, flurry, phone) may run at the same time, each with its own outDir. Two services take turns, as in a queue
/// that mixes them, and only one may be heard at any moment. The real players and their page script run, but the sites are
/// stand-ins (silent, offline, no account) that do what Spotify's does: a track page opened in place starts to play by
/// itself, and instead of a track that is gone ("gone-…") something else plays. "alias-…" is a track the site calls by
/// another name, "remix-…" one it plays another version of, "slow-…" one whose page takes as long to change as the real
/// one does, with the track before sounding on meanwhile, "tardy-…" one whose page keeps the button of the track before
/// for a while, "stuck-…" one that only shows once the page is loaded anew, and "auto-…" one that starts when its page is loaded. An advert comes before "ad-…" (the site
/// marks it) and "spot-…" (it does not).
/// </summary>
internal static class WebHandoverTest
{
    private const string Site = """
<!doctype html><meta charset="utf-8"><title>stand-in</title>
<div data-testid="track-page"><h1 data-testid="entityTitle"></h1></div>
<div data-testid="action-bar-row"><button data-testid="play-button" aria-label="Play">Play</button></div>
<div id="content"><div class="fullHero"><span class="soundTitle__title"></span><button class="sc-button-play" aria-label="Play">Play</button></div></div>
<button id="play-pause-button" aria-label="Play">Play</button>
<div class="playControls"><button class="playControl" data-testid="control-button-playpause" aria-label="Play">Play</button></div>
<script>
const here = () => location.pathname.split('/').pop();
let shown = here();
const is = (kind) => shown.startsWith(kind);
const named = () => is('gone') ? 'stranger' : is('alias') ? 'another name' : is('remix') ? shown + ' (Speed Up)' : shown;
const silence = (seconds) => {
const bytes = new Uint8Array(44 + 8000 * seconds).fill(128), v = new DataView(bytes.buffer);
[[0, 'RIFF'], [8, 'WAVEfmt '], [36, 'data']].forEach(([at, s]) => [...s].forEach((c, i) => v.setUint8(at + i, c.charCodeAt(0))));
v.setUint32(4, bytes.length - 8, true); v.setUint32(16, 16, true); v.setUint16(20, 1, true); v.setUint16(22, 1, true);
v.setUint32(24, 8000, true); v.setUint32(28, 8000, true); v.setUint16(32, 1, true); v.setUint16(34, 8, true); v.setUint32(40, bytes.length - 44, true);
return URL.createObjectURL(new Blob([bytes], { type: 'audio/wav' }));
};
const ours = silence(60), other = silence(40), short = silence(10), audio = window.audio = new Audio();
let adverts = null; // the track whose advert has been
window.moves = []; window.sounded = [];
audio.addEventListener('playing', () => sounded.push(shown));
const show = () => { shown = here(); document.querySelectorAll('h1, .soundTitle__title').forEach(e => e.textContent = shown); };
const play = () => {
  if (!play.once) {
    play.once = true;
    navigator.mediaSession.setActionHandler('play', () => audio.play());
    navigator.mediaSession.setActionHandler('pause', () => audio.pause());
  }
  if (shown !== here()) return here().startsWith('tardy') ? audio.play() : undefined; // the button of the track before
  if (play.advert) { audio.currentTime = 0; return; } // a press does not skip it
  if ((is('ad-') || is('spot-')) && adverts !== shown) {
    adverts = shown;
    play.advert = true;
    audio.src = is('ad-') ? other : short;
    document.body.classList.toggle('ad-showing', is('ad-'));
    navigator.mediaSession.metadata = new MediaMetadata({ title: 'advert', artist: 'shop' });
    const over = () => { audio.onended = null; play.advert = false; document.body.classList.remove('ad-showing'); play(); };
    if (is('ad-')) setTimeout(over, 10000); else audio.onended = over;
    return audio.play();
  }
  const src = is('gone') || is('remix') ? other : ours;
  if (audio.src !== src) audio.src = src;
  navigator.mediaSession.metadata = new MediaMetadata({ title: named(), artist: location.hostname });
  return audio.play();
};
document.querySelectorAll('button').forEach(b => b.onclick = play);
document.querySelector('.playControl').onclick = () => { window.pressed = true; if (audio.paused) play(); else audio.pause(); };
addEventListener('popstate', () => {
  moves.push(here());
  if (here().startsWith('stuck')) return;
  const tardy = here().startsWith('tardy'), wait = tardy ? 2000 : here().startsWith('slow') ? 1500 : 0;
  setTimeout(show, wait);
  if (!tardy) setTimeout(() => { audio.currentTime = 0; play(); }, 800 + wait);
});
show();
if (/spotify/.test(location.hostname) && /^\/track\/auto-/.test(location.pathname)) setTimeout(play, 1200);
</script>
""";

    public static int Run(WinForms.ApplicationContext ctx, string report, string? only)
    {
        bool Part(string name) => only is null || only == name;
        int failed = 0;
        var lines = new List<string>();
        void Check(string name, bool ok, string seen = "")
        {
            if (!ok) failed++;
            lines.Add($"{(ok ? "PASS" : "FAIL")} {name}{(seen.Length > 0 ? " (" + seen + ")" : "")}");
            File.WriteAllLines(report, lines);
        }

        async Task Main()
        {
            bool offline = false;
            using var host = new WebPlayerHost(Path.Combine(Path.GetDirectoryName(report)!, "profile")) { Opening = s => Answer(s.Web, () => offline) };
            using var web = new WebPlayerProvider(host) { NeededSoon = _ => true };
            var spotify = StreamingService.Find("spotifyweb")!;
            var soundcloud = StreamingService.Find("soundcloud")!;
            foreach (var service in new[] { spotify, soundcloud })
                if (await host.EnsureAsync(service, "about:blank") is null) throw new InvalidOperationException("no WebView2");
            WebPlayerSession Page(StreamingService s) => host.Get(s)!;

            string Url(StreamingService s, string track) => new Uri(new Uri(s.Home), "/track/" + track).ToString();
            // Heard: its sound runs and the page is not muted.
            async Task<List<string>> Heard()
            {
                var on = new List<string>();
                foreach (var s in host.Sessions.ToList())
                    if (!s.Web.IsMuted && await s.Web.ExecuteScriptAsync("!!window.audio && !audio.paused") == "true") on.Add(s.Service.Name);
                return on;
            }
            // As the queue and the hub do it: what plays is paused, then the next track starts in its own service.
            async Task Turn(StreamingService to, string track)
            {
                await web.PauseAsync();
                bool started = await web.PlayTrackAsync(to, Url(to, track), track, TimeSpan.Zero);
                await Task.Delay(400);
                var on = await Heard();
                Check($"{track}: {to.Name} plays, alone and aloud", started && web.ActiveSourceId == to.SourceId && on.Count == 1 && on[0] == to.Name, "heard: " + string.Join(" + ", on));
            }
            async Task Ahead(StreamingService next, string track, StreamingService playing)
            {
                await web.PrepareAsync(next, Url(next, track));
                int most = 0;
                bool kept = true;
                for (int i = 0; i < 10; i++)
                {
                    await Task.Delay(250);
                    most = Math.Max(most, (await Heard()).Count);
                    kept &= web.ActiveSourceId == playing.SourceId;
                }
                Check($"{track}: opened ahead in {next.Name}, only {playing.Name} is heard", most == 1, $"at once: {most}");
                Check($"{track}: opened ahead in {next.Name}, {playing.Name} stays the one that plays", kept, "now: " + web.ActiveSourceId);
            }

            var told = new List<string>();
            web.Changed += (_, _) => { if (web.State == PlayState.Playing && web.Track?.Title is { } t && !told.Contains(t)) told.Add(t); };
            var minute = TimeSpan.FromSeconds(60);

            if (Part("turns"))
            {
                await Turn(spotify, "one");
                await Turn(soundcloud, "two");
                await Ahead(spotify, "three", soundcloud);
                await Turn(spotify, "three");
                await Ahead(soundcloud, "four", spotify);
                await Turn(soundcloud, "four");
            }

            // Twice: the second time the page still holds what it played instead.
            if (Part("gone")) foreach (var time in new[] { "gone", "gone again" })
            {
                await web.PauseAsync();
                told.Clear();
                var clock = Stopwatch.StartNew();
                double heard = 0, last = 0;
                var start = web.PlayTrackAsync(spotify, Url(spotify, "gone-five"), "gone-five", TimeSpan.Zero, minute);
                while (!start.IsCompleted)
                {
                    await Task.Delay(50);
                    bool sounds = (await Heard()).Count > 0;
                    double at = clock.Elapsed.TotalSeconds;
                    if (sounds) heard += at - last;
                    last = at;
                }
                await Task.Delay(400);
                var left = await Heard();
                Check($"{time}: another track is not taken for it", !await start && last < 12, $"after {last:0.0} s");
                Check($"{time}: what plays instead is not heard meanwhile", heard < .5, $"heard for {heard:0.0} s");
                Check($"{time}: what played instead is stopped", left.Count == 0, "heard: " + string.Join(" + ", left));
                Check($"{time}: what played instead is never shown", !told.Contains("stranger"), "shown: " + string.Join(", ", told));
            }
            // How long the stand-in for a gone track is heard while something else happens.
            async Task<double> StrangerHeard(double seconds)
            {
                var page = Page(spotify).Web;
                var clock = Stopwatch.StartNew();
                double heard = 0, last = 0;
                while (last < seconds)
                {
                    await Task.Delay(30);
                    bool sounds = await page.ExecuteScriptAsync("!!window.audio && !audio.paused && navigator.mediaSession.metadata?.title === 'stranger'") == "true" && !page.IsMuted;
                    double at = clock.Elapsed.TotalSeconds;
                    if (sounds) heard += at - last;
                    last = at;
                }
                return heard;
            }
            if (Part("left")) foreach (var then in new[] { "Next is pressed", "the queue is left" })
            {
                await web.PauseAsync();
                var start = web.PlayTrackAsync(spotify, Url(spotify, "gone-five"), "gone-five", TimeSpan.Zero, minute);
                await Task.Delay(3000);
                var next = then == "Next is pressed" ? web.PlayTrackAsync(spotify, Url(spotify, "slow-six"), "slow-six", TimeSpan.Zero) : null;
                if (next is null) web.CancelStart();
                double heard = await StrangerHeard(2.5);
                Check($"gone, then {then}: what played instead stays silent", heard < .15, $"heard for {heard:0.00} s");
                await start;
                if (next is null) continue;
                bool plays = await next;
                await Task.Delay(400);
                Check($"gone, then {then}: the next track is heard", plays && web.Track?.Title == "slow-six" && (await Heard()).Count == 1, $"now: {web.Track?.Title}");
            }
            if (Part("gone"))
            {
                await Turn(spotify, "six");
                bool alias = await web.PlayTrackAsync(spotify, Url(spotify, "alias-seven"), "alias-seven", TimeSpan.Zero, minute);
                Check("alias: the same length under another name is taken", alias && web.State == PlayState.Playing && (await Heard()).Count == 1);
            }

            // ---------- the queue, the hub and what stands in while a track opens, put together as in the program ----------

            // Nothing of the computer's own players: this hub never asks Windows for them.
            using var hub = new MediaHub(new SmtcMediaProvider(false), new Media.Local.LocalFileProvider(new Media.Local.LocalLibrary()), new Browser.BrowserMediaProvider(new Browser.BridgeServer()), web);
            var folder = Path.GetDirectoryName(report)!;
            MixedQueue? used = null;
            var notices = new List<string>();
            MixedQueue Queue(params (string Source, string Track)[] tracks)
            {
                used?.Dispose();
                var file = Path.Combine(folder, "handover-queue.json");
                foreach (var old in new[] { file, file + ".bak", file + ".position" }) File.Delete(old);
                used = new MixedQueue(hub, file);
                used.Notice += notices.Add;
                hub.Upcoming.Resume = used.ResumeAsync;
                hub.Upcoming.Pause = used.PauseStart;
                foreach (var (source, track) in tracks)
                    used.Add(new SourcedTrack(source, new CatalogTrack(source switch
                    {
                        SourcedTrack.Spotify => "spotify:track:" + track,
                        SourcedTrack.SoundCloud => Url(soundcloud, track),
                        _ => track,
                    }, Path.GetFileNameWithoutExtension(track), "stand-in", "", minute, null)));
                return used;
            }
            const string Sp = SourcedTrack.Spotify, Sc = SourcedTrack.SoundCloud;
            // For how long something is heard, for how long two at once, and what in the end.
            async Task<(double Any, double Two, string End)> Listen(double seconds)
            {
                var clock = Stopwatch.StartNew();
                double any = 0, two = 0, last = 0;
                var on = new List<string>();
                while (last < seconds)
                {
                    await Task.Delay(40);
                    on = await Heard();
                    if (hub.Local.State == PlayState.Playing) on.Add("local");
                    double at = clock.Elapsed.TotalSeconds;
                    if (on.Count > 0) any += at - last;
                    if (on.Count > 1) two += at - last;
                    last = at;
                }
                return (any, two, string.Join(" + ", on));
            }

            if (Part("queue"))
            {
                var queue = Queue((Sp, "late-a"), (Sp, "late-b"), (Sp, "late-c"));
                await queue.PlayAsync(0);
                await queue.NextAsync();
                async Task<string> PageGoesTo(string track)
                {
                    await Page(spotify).Web.ExecuteScriptAsync($"history.pushState({{}}, '', '/track/{track}'); dispatchEvent(new PopStateEvent('popstate'))");
                    var seen = new List<int>();
                    for (int i = 0; i < 45; i++)
                    {
                        await Task.Delay(100);
                        if (seen.Count == 0 || seen[^1] != queue.CurrentIndex) seen.Add(queue.CurrentIndex);
                    }
                    return string.Join(" > ", seen) + ", plays " + web.Track?.Title;
                }
                await Task.Delay(1000);
                var late = await PageGoesTo("late-a");
                Check("queue: a skipped track that starts late does not move it", late == "1, plays late-b", late);
                var own = await PageGoesTo("own-choice");
                Check("queue: the service's own next track does", own == "1 > 2, plays late-c", own);
            }

            if (Part("skips"))
            {
                var queue = Queue((Sp, "one"), (Sp, "gone-a"), (Sp, "gone-b"), (Sc, "two"));
                await queue.PlayAsync(0);
                var clock = Stopwatch.StartNew();
                await queue.NextAsync();
                Check("skips: two tracks that are gone in a row do not stop the queue", queue is { IsActive: true, CurrentIndex: 3 } && web.Track?.Title == "two", $"#{queue.CurrentIndex} after {clock.Elapsed.TotalSeconds:0.0} s, {notices[^1]}");
                await queue.PlayAsync(0);
                clock.Restart();
                await queue.NextAsync();
                Check("skips: they are not waited for again", queue.CurrentIndex == 3 && web.Track?.Title == "two" && clock.Elapsed.TotalSeconds < 3, $"#{queue.CurrentIndex} after {clock.Elapsed.TotalSeconds:0.0} s");
                var again = queue.PlayAsync(2);
                await Task.Delay(1500);
                Check("skips: a click on one of them does try it again", queue.CurrentIndex == 2 && hub.Track?.Title == "gone-b", $"#{queue.CurrentIndex} '{hub.Track?.Title}'");
                queue.Clear();
                await again;
            }

            if (Part("flurry"))
            {
                // Next, Next, Next: the tracks passed over are not opened, or the site starts one of them late, over the one that is meant.
                var queue = Queue((Sp, "one"), (Sp, "slow-two"), (Sp, "slow-three"), (Sp, "slow-four"), (Sp, "slow-five"));
                await queue.PlayAsync(0);
                await Page(spotify).Web.ExecuteScriptAsync("moves.length = 0");
                Task last = Task.CompletedTask;
                for (int i = 0; i < 4; i++) { last = queue.NextAsync(); await Task.Delay(210); }
                await last;
                await Task.Delay(2500);
                var moves = await Page(spotify).Web.ExecuteScriptAsync("moves.join(' ')");
                Check("flurry: Next four times, the tracks between are not opened", moves == "\"slow-two slow-five\"" && web.Track?.Title == "slow-five" && queue.CurrentIndex == 4, $"opened: {moves}, plays '{web.Track?.Title}'");

                // One of them starts late all the same: it is not heard, and the track goes on from where it was.
                queue = Queue((Sp, "late-a"), (Sp, "late-b"), (Sp, "late-c"));
                await queue.PlayAsync(0);
                await queue.NextAsync();
                await Task.Delay(6000);
                await Page(spotify).Web.ExecuteScriptAsync("history.pushState({}, '', '/track/late-a'); dispatchEvent(new PopStateEvent('popstate'))");
                var clock = Stopwatch.StartNew();
                double heard = 0, before = 0, back = 0;
                bool late = false;
                while (before < 5)
                {
                    await Task.Delay(30);
                    bool sounds = await Page(spotify).Web.ExecuteScriptAsync("!audio.paused && navigator.mediaSession.metadata?.title === 'late-a'") == "true" && !Page(spotify).Web.IsMuted;
                    late |= web.Track?.Title == "late-a";
                    // Where the page itself says it is (the stand-in, unlike the site, goes to the start once more later on).
                    if (late && await Page(spotify).Web.ExecuteScriptAsync("!audio.paused && navigator.mediaSession.metadata?.title === 'late-b' ? audio.currentTime : 0") is { } t
                        && double.TryParse(t, System.Globalization.CultureInfo.InvariantCulture, out var place)) back = Math.Max(back, place);
                    double at = clock.Elapsed.TotalSeconds;
                    if (sounds) heard += at - before;
                    before = at;
                }
                Check("flurry: a skipped track that starts late is hardly heard", heard < .5, $"heard for {heard:0.00} s");
                Check("flurry: and the track goes on from where it was", late && web.Track?.Title == "late-b" && back is > 5 and < 9 && (await Heard()).Count == 1, $"'{web.Track?.Title}' from {back:0.0} s");
            }

            if (Part("phone")) foreach (bool plenty in new[] { true, false })
            {
                // Spotify's site starts the track of a page that opens, and that takes the sound from the owner's phone:
                // its next track is opened only when its turn is about to come.
                host.Free = () => plenty ? 8 : 1;
                string memory = plenty ? "" : " (memory is short)";
                await web.PauseAsync();
                host.Close(spotify);
                var queue = Queue((Sc, "two"), (Sp, "auto-one"));
                await queue.PlayAsync(0);
                await Task.Delay(9000);
                async Task<string> Sounded() => host.Get(spotify) is null ? "" : (await Page(spotify).Web.ExecuteScriptAsync("window.sounded?.join(' ') ?? ''")).Trim('"');
                var early = await Sounded();
                Check($"phone: while another service plays, Spotify starts nothing{memory}", early == "" && queue.CurrentIndex == 0, $"started: '{early}', at {(host.Get(spotify) is null ? "no page" : Page(spotify).Web.Source)}");
                await hub.SeekAsync(TimeSpan.FromSeconds(30));
                await Task.Delay(4000);
                early = await Sounded();
                Check($"phone: nor later, with its player there{memory}", early == "" && queue.CurrentIndex == 0, $"started: '{early}'");
                await hub.SeekAsync(TimeSpan.FromSeconds(53));
                await Task.Delay(4000);
                Check($"phone: just before its turn the track is ready{memory}", host.Get(spotify)?.PreparedUrl == Url(spotify, "auto-one") && (await Heard()) is ["SoundCloud"], $"ready: {host.Get(spotify)?.PreparedUrl}");
                await Task.Delay(4500);
                Check($"phone: and then it plays{memory}", queue.CurrentIndex == 1 && web.Track?.Title == "auto-one" && (await Heard()) is ["Spotify"], $"#{queue.CurrentIndex} '{web.Track?.Title}'");
                if (!plenty) continue;

                // Cueflow is opened again: the track it was closed on is Spotify's.
                queue = Queue((Sp, "auto-six"));
                await queue.PlayAsync(0);
                queue.Deactivate();
                host.Close(spotify);
                queue.PrepareCurrent();
                await Task.Delay(4000);
                early = await Sounded();
                Check("phone: nor does the track Cueflow was closed on start by itself", host.Get(spotify) is not null && early == "" && new Uri(Page(spotify).Web.Source).AbsolutePath == "/", $"started: '{early}', at {host.Get(spotify)?.Web.Source}");
                var clock = Stopwatch.StartNew();
                await queue.PlayAsync(0);
                Check("phone: Play starts it soon", web.Track?.Title == "auto-six" && clock.Elapsed.TotalSeconds < 3, $"'{web.Track?.Title}' after {clock.Elapsed.TotalSeconds:0.0} s");
            }

            if (Part("warm")) foreach (bool plenty in new[] { true, false })
            {
                // A service that comes up only in two tracks: its player is loaded early while there is memory for it.
                string memory = plenty ? "memory to spare" : "memory is short";
                double free = plenty ? 8 : 1;
                host.Free = () => free;
                host.Close(soundcloud);
                var queue = Queue((Sp, "one"), (Sp, "six"), (Sc, "two"), (Sp, "seven"));
                web.NeededSoon = s => queue.IsActive && queue.ComesSoon(s);
                await queue.PlayAsync(0);
                var x = await Listen(8);
                Check($"warm: {memory}: the player of a later service is {(plenty ? "loaded early" : "not loaded yet")}, unheard", host.Get(soundcloud) is not null == plenty && x.Two == 0 && x.End == "Spotify", $"loaded: {host.Get(soundcloud) is not null}, in the end {x.End}");
                await queue.NextAsync();
                bool ready = host.Get(soundcloud)?.PreparedUrl == Url(soundcloud, "two");
                var clock = Stopwatch.StartNew();
                await queue.NextAsync();
                Check($"warm: {memory}: and {(plenty ? "its track is ready" : "its track starts all the same")}", ready == plenty && web.Track?.Title == "two", $"ready: {ready}, after {clock.Elapsed.TotalSeconds:0.0} s");
                // Nothing of Spotify comes after this one: its page stays only while there is memory.
                await queue.PlayAsync(3);
                queue.Clear();
                await web.PlayTrackAsync(soundcloud, Url(soundcloud, "four"), "four", TimeSpan.Zero, minute);
                host.TidyNow(TimeSpan.FromMinutes(5));
                Check($"warm: {memory}: the other service's page is {(plenty ? "kept" : "closed")}", host.Get(spotify) is not null == plenty && (await Heard()).Count == 1);
                if (!plenty) continue;
                host.TidyNow(TimeSpan.FromMinutes(25));
                Check("warm: but not for ever", host.Get(spotify) is null && host.Get(soundcloud) is not null);
            }

            // A player opened ahead, by the queue or because its list was opened, and then another track of it is chosen.
            if (Part("warm")) foreach (var service in new[] { spotify, soundcloud })
            {
                host.Free = () => 8;
                await web.PauseAsync();
                host.Close(service);
                await web.OpenEarlyAsync(service, Url(service, "eight"));
                await Task.Delay(2500);
                // The real site starts the track of a page that is loaded, and the account's sound goes to where it starts.
                if (service == spotify) Check("warm: Spotify's player stands at its start page, not at a track that would take the sound from the owner's phone", new Uri(Page(service).Web.Source).AbsolutePath == "/", Page(service).Web.Source);
                await Page(service).Web.ExecuteScriptAsync("window.mark = 1");
                bool started = await web.PlayTrackAsync(service, Url(service, "nine"), "nine", TimeSpan.Zero, minute);
                bool same = await Page(service).Web.ExecuteScriptAsync("window.mark === 1") == "true";
                Check($"warm: another track of {service.Name} starts in the player that is open, without loading it again", started && same && web.Track?.Title == "nine" && (await Heard()).Count == 1, $"started: {started}, the same page: {same}");
            }

            // Spotify plays an account on one device at a time. The owner took the phone, and the page's buttons steer the
            // phone then: a track of another service that starts here must not stop it.
            if (Part("warm"))
            {
                await web.PlayTrackAsync(spotify, Url(spotify, "ten"), "ten", TimeSpan.Zero, minute);
                await web.PauseAsync();
                await Page(spotify).Web.ExecuteScriptAsync("""
                    document.body.insertAdjacentHTML('beforeend', '<div data-testid="now-playing-bar"><button>Playing on DESK</button></div>');
                    navigator.mediaSession.setActionHandler('pause', () => { window.steered = 1; audio.pause(); });
                    """);
                await web.PlayTrackAsync(soundcloud, Url(soundcloud, "eleven"), "eleven", TimeSpan.Zero, minute);
                await Task.Delay(500);
                Check("warm: what the owner's phone plays goes on", await Page(spotify).Web.ExecuteScriptAsync("window.steered === 1") == "false" && web.Track?.Title == "eleven");
                // The same words while this page does play: it is stopped as any other.
                await web.PlayTrackAsync(spotify, Url(spotify, "twelve"), "twelve", TimeSpan.Zero, minute);
                await web.PlayTrackAsync(soundcloud, Url(soundcloud, "eleven"), "eleven", TimeSpan.Zero, minute);
                var now = await Heard();
                Check("warm: what this page plays is stopped all the same", web.Track?.Title == "eleven" && now.Count == 1, string.Join(", ", now));
            }

            if (Part("helper")) foreach (var kind in new[] { CoreWebView2ProcessKind.Utility, CoreWebView2ProcessKind.Gpu })
            {
                // One of the browser's helper processes ends (a driver starts again, memory is short): the pages live on, and so do their tracks.
                string first = kind == CoreWebView2ProcessKind.Gpu ? "three" : "one", second = kind == CoreWebView2ProcessKind.Gpu ? "four" : "two";
                await web.PlayTrackAsync(spotify, Url(spotify, first), first, TimeSpan.Zero, minute);
                var page = Page(spotify).Web;
                foreach (var info in page.Environment.GetProcessInfos().Where(p => p.Kind == kind).ToList())
                    try { using var p = Process.GetProcessById(info.ProcessId); p.Kill(); } catch { }
                await Task.Delay(2500);
                Check($"helper: the browser's {kind} process ends: the page that plays is still Cueflow's", host.Get(spotify) is not null);
                bool started = await web.PlayTrackAsync(soundcloud, Url(soundcloud, second), second, TimeSpan.Zero, minute);
                await Task.Delay(400);
                bool before = !page.IsMuted && await page.ExecuteScriptAsync("!!window.audio && !audio.paused") == "true";
                Check($"helper: and the next track plays alone", started && !before && (await Heard()).Count == 1, $"started: {started}, the page before still heard: {before}");
            }

            if (Part("search"))
            {
                // A page of rows that comes piece by piece: /<rows' name>/<ms until the first rows>/<ms from there to its end>.
                using var listener = new System.Net.HttpListener();
                int port = new Random().Next(20000, 60000);
                listener.Prefixes.Add($"http://localhost:{port}/");
                listener.Start();
                _ = Task.Run(async () =>
                {
                    while (listener.IsListening)
                    {
                        System.Net.HttpListenerContext c;
                        try { c = await listener.GetContextAsync(); } catch { return; }
                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                var p = c.Request.Url!.AbsolutePath.Split('/');
                                async Task Send(string html) { var b = Encoding.UTF8.GetBytes(html); await c.Response.OutputStream.WriteAsync(b); await c.Response.OutputStream.FlushAsync(); }
                                c.Response.ContentType = "text/html";
                                c.Response.SendChunked = true;
                                await Task.Delay(int.Parse(p[2]));
                                await Send($"<!doctype html><title>x</title><p class=row>{p[1]}</p>" + new string(' ', 4096));
                                await Task.Delay(int.Parse(p[3]));
                                await Send("<p>end</p>");
                                c.Response.Close();
                            }
                            catch { }
                        });
                    }
                });
                async Task<(string? Rows, double Took)> Read(string page, bool now, CancellationToken cancel = default)
                {
                    string? seen = null;
                    var clock = Stopwatch.StartNew();
                    await host.ReadListAsync($"http://localhost:{port}/{page}", "document.querySelector('.row')?.textContent ?? null", json => { seen = json.Trim('"'); return !seen.StartsWith("endless"); },
                        TimeSpan.FromSeconds(9), cancel, now);
                    return (seen, clock.Elapsed.TotalSeconds);
                }
                // No connection: told at once, not after the whole time a page is given.
                var clock = Stopwatch.StartNew();
                await host.ReadListAsync("http://nothing.invalid/", "null", _ => true, TimeSpan.FromSeconds(6), default, now: true);
                Check("search: a site that can't be reached is not waited for", clock.Elapsed.TotalSeconds < 4, $"{clock.Elapsed.TotalSeconds:0.0} s");
                // Two long lists are being read, as when the library is opened.
                var lists = new[] { Read("endless1/0/0", false), Read("endless2/0/0", false) };
                await Task.Delay(1500);
                var asked = await Read("asked/0/0", true);
                Check("search: does not stand behind lists that are being read", asked.Rows == "asked" && asked.Took < 3, $"'{asked.Rows}' after {asked.Took:0.0} s");
                await Task.WhenAll(lists);
                // A query typed on: the page of the one before is given up while it still loads, and used again at once.
                foreach (int wait in new[] { 100, 300, 500, 700 })
                {
                    using var typed = new CancellationTokenSource();
                    var old = Read("old/0/900", true, typed.Token);
                    await Task.Delay(wait);
                    typed.Cancel();
                    var given = await old;
                    var next = await Read("new/1200/0", true);
                    Check($"search: a query given up after {wait} ms stops at once, and its rows are not taken for the next one's", next.Rows == "new" && given.Took < wait / 1000.0 + 0.3, $"stopped after {given.Took:0.00} s, then '{next.Rows}' after {next.Took:0.0} s");
                }
                // One query right after another in the same page, as with the lists of the library: each gets its own rows.
                var mixed = new List<string>();
                for (int i = 0; i < 12; i++)
                {
                    var one = await Read($"rows{i}/{i % 3 * 150}/{i % 4 * 150}", true);
                    if (one.Rows != "rows" + i) mixed.Add($"asked for rows{i}, got '{one.Rows}' after {one.Took:0.00} s");
                }
                Check("search: a page used again gives its own rows, not those it held before", mixed.Count == 0, string.Join("; ", mixed));
                listener.Stop();
            }

            if (Part("back"))
            {
                var queue = Queue((Sp, "one"), (Sc, "two"));
                await queue.PlayAsync(0);
                await Task.Delay(3500); // the queue looks after a track's end from its third second on
                await hub.SeekAsync(TimeSpan.FromSeconds(57.5));
                var clock = Stopwatch.StartNew();
                while (hub.Position < TimeSpan.FromSeconds(59.05) && clock.Elapsed.TotalSeconds < 5) await Task.Delay(15);
                await hub.SeekAsync(TimeSpan.FromSeconds(20));
                await Task.Delay(2500);
                Check("back: moved back in the last second, the track plays on", queue.CurrentIndex == 0 && web.Track?.Title == "one", $"#{queue.CurrentIndex} '{web.Track?.Title}' at {hub.Position.TotalSeconds:0.0} s");
                await hub.SeekAsync(TimeSpan.FromSeconds(57.5));
                await Task.Delay(4500);
                Check("back: and at its real end the next one starts", queue.CurrentIndex == 1 && web.Track?.Title == "two" && (await Heard()).Count == 1, $"#{queue.CurrentIndex} '{web.Track?.Title}'");
            }

            if (Part("quick"))
            {
                // A track is skipped while its service still opens it: that start is left behind in its page.
                var queue = Queue((Sp, "one"), (Sc, "two"), (Sp, "slow-three"), (Sc, "four"));
                await queue.PlayAsync(0);
                await queue.NextAsync();
                _ = queue.NextAsync();
                await Task.Delay(300);
                _ = queue.NextAsync();
                var x = await Listen(5);
                Check("quick: Next twice, only the last track is heard", x.Two < .15 && x.End == "SoundCloud" && queue.CurrentIndex == 3, $"two at once for {x.Two:0.0} s, in the end {x.End}, #{queue.CurrentIndex}");

                var file = Path.Combine(folder, "local-five.wav");
                File.WriteAllBytes(file, SilentWave(60));
                queue = Queue((Sc, "two"), (Sp, "slow-six"), (SourcedTrack.Local, file));
                await queue.PlayAsync(0);
                _ = queue.NextAsync();
                await Task.Delay(300);
                _ = queue.NextAsync();
                x = await Listen(5);
                Check("quick: then a file of the computer, only it is heard", x.Two < .15 && x.End == "local" && hub.IsLocalActive, $"two at once for {x.Two:0.0} s, in the end {x.End}");
                hub.Local.Pause();

                queue = Queue((Sc, "two"), (Sp, "slow-seven"));
                await queue.PlayAsync(0);
                _ = queue.NextAsync();
                await Task.Delay(300);
                queue.Clear();
                await Task.Delay(200);
                x = await Listen(4);
                Check("quick: the queue is emptied meanwhile, nothing starts", x.Any < .15, $"heard for {x.Any:0.0} s, in the end {x.End}");
            }

            if (Part("page"))
            {
                // The owner looks at a service's page and starts something there while the queue plays in another one.
                var queue = Queue((Sc, "two"), (Sp, "one"));
                await queue.PlayAsync(0);
                await queue.NextAsync();
                using var window = new WinForms.Form { ShowInTaskbar = false };
                host.Show(Page(soundcloud), window.Handle, new System.Drawing.Rectangle(0, 0, 800, 600));
                await Page(soundcloud).Web.ExecuteScriptAsync("audio.pause(); history.pushState({}, '', '/track/own'); show(); document.querySelector('button').click()");
                await Task.Delay(1200);
                var x = await Listen(2);
                host.Hide(Page(soundcloud));
                Check("page: what is started on a service's page is heard alone", x.Two < .15 && x.End == "SoundCloud", $"two at once for {x.Two:0.0} s, in the end {x.End}");

                foreach (var by in new[] { "the button", "the sleep timer" })
                {
                    queue = Queue((Sc, "two"), (Sp, "slow-eight"));
                    await queue.PlayAsync(0);
                    _ = queue.NextAsync();
                    await Task.Delay(500);
                    await (by == "the button" ? hub.PlayPauseAsync() : hub.PauseAsync());
                    await Task.Delay(200);
                    x = await Listen(4);
                    Check($"pause: {by}, while a track opens: it does not start", x.Any < .15 && hub.State == PlayState.Paused && hub.Track?.Title == "slow-eight", $"heard for {x.Any:0.0} s, {hub.State} '{hub.Track?.Title}'");
                    if (by != "the button") continue;
                    await hub.PlayPauseAsync();
                    x = await Listen(1);
                    Check("pause: and Play starts it", x.End == "Spotify" && hub.State == PlayState.Playing && web.Track?.Title == "slow-eight" && queue.IsActive, $"{x.End}, {hub.State} '{hub.Track?.Title}'");
                }
            }

            if (Part("cold"))
            {
                // Two presses before the service's page is even there: the second one counts.
                await web.PauseAsync();
                host.Close(spotify);
                var clock = Stopwatch.StartNew();
                _ = web.PlayTrackAsync(spotify, Url(spotify, "cold-a"), "cold-a", TimeSpan.Zero, minute);
                await Task.Delay(50);
                bool plays = await web.PlayTrackAsync(spotify, Url(spotify, "cold-b"), "cold-b", TimeSpan.Zero, minute);
                Check("cold: two presses, the second track plays soon", plays && web.Track?.Title == "cold-b" && clock.Elapsed.TotalSeconds < 5, $"'{web.Track?.Title}' after {clock.Elapsed.TotalSeconds:0.0} s");

                // Next while the first page is still loading: that load is broken off, which is no lost connection.
                host.Close(spotify);
                _ = web.PlayTrackAsync(spotify, Url(spotify, "stuck-a"), "stuck-a", TimeSpan.Zero, minute);
                await Task.Delay(1000);
                clock.Restart();
                plays = await web.PlayTrackAsync(spotify, Url(spotify, "stuck-b"), "stuck-b", TimeSpan.Zero, minute);
                Check("cold: Next while the first page still loads", plays && !web.NoConnection && web.Track?.Title == "stuck-b" && clock.Elapsed.TotalSeconds < 6, $"'{web.Track?.Title}' after {clock.Elapsed.TotalSeconds:0.0} s, no connection: {web.NoConnection}");

                // A page that must be loaded anew and takes its time (4 s) is not loaded once more meanwhile.
                await web.PauseAsync();
                await Task.Delay(500);
                clock.Restart();
                plays = await web.PlayTrackAsync(spotify, Url(spotify, "stuck-c"), "stuck-c", TimeSpan.Zero, minute);
                Check("cold: a page that loads slowly is waited for", plays && clock.Elapsed.TotalSeconds < 9.8, $"'{web.Track?.Title}' after {clock.Elapsed.TotalSeconds:0.0} s");
            }

            if (Part("ads"))
            {
                var ytmusic = StreamingService.Find("ytmusic")!;
                foreach (var (service, track, what) in new[] { (ytmusic, "ad-one", "marked by the site"), (spotify, "spot-two", "not marked") })
                {
                    await web.PauseAsync();
                    var clock = Stopwatch.StartNew();
                    double heard = 0, last = 0;
                    var start = web.PlayTrackAsync(service, Url(service, track), track, TimeSpan.Zero, minute);
                    while (!start.IsCompleted)
                    {
                        await Task.Delay(50);
                        bool sounds = (await Heard()).Count > 0;
                        double now = clock.Elapsed.TotalSeconds;
                        if (sounds) heard += now - last;
                        last = now;
                    }
                    Check($"ads: a track after an advert ({what}) is waited for", await start && web.Track?.Title == track && last is > 9 and < 15, $"plays: {await start}, '{Page(service).Title}' after {last:0.0} s");
                    Check($"ads: the advert ({what}) is neither muted nor cut", heard > 8.5, $"heard for {heard:0.0} s");
                }
            }

            if (Part("early")) foreach (var (service, other) in new[] { (soundcloud, spotify), (spotify, soundcloud) })
            {
                await Turn(service, "two");
                await Turn(other, "one");
                await web.PauseAsync();
                var clock = Stopwatch.StartNew();
                bool before = false;
                var start = web.PlayTrackAsync(service, Url(service, "tardy-nine"), "tardy-nine", TimeSpan.Zero, minute);
                while (!start.IsCompleted)
                {
                    await Task.Delay(40);
                    before |= await Page(service).Web.ExecuteScriptAsync("!!window.audio && !audio.paused && navigator.mediaSession.metadata?.title === 'two'") == "true";
                }
                double took = clock.Elapsed.TotalSeconds;
                Check($"early: {service.Name}'s page still has the button of the track before, it is not pressed", !before);
                Check($"early: the new track starts as soon as {service.Name}'s page shows it", await start && web.Track?.Title == "tardy-nine" && took < 3.4, $"'{Page(service).Title}' after {took:0.0} s");
            }

            if (Part("idle")) foreach (var (service, other) in new[] { (soundcloud, spotify), (spotify, soundcloud) })
            {
                // Its page is open, but nothing was played there: its only button would start something.
                host.Close(service);
                await host.EnsureAsync(service, Url(service, "idle"));
                await Task.Delay(1500);
                await Turn(other, "one");
                await Task.Delay(1000);
                Check($"idle: {service.Name}'s page, where nothing plays, is not started by a stop", await Page(service).Web.ExecuteScriptAsync("window.pressed === true") == "false");
            }

            if (Part("names"))
            {
                bool taken = await web.PlayTrackAsync(spotify, Url(spotify, "remix-one"), "remix-one", TimeSpan.Zero, minute);
                Check("names: another version of the track is not taken for it", !taken && (await Heard()).Count == 0, $"taken: {taken}, plays '{Page(spotify).Title}'");
            }

            if (Part("offline"))
            {
                var queue = Queue((Sp, "one"), (Sp, "two"), (Sp, "three"));
                offline = true;
                await Page(spotify).Web.CallDevToolsProtocolMethodAsync("Network.enable", "{}");
                await Page(spotify).Web.CallDevToolsProtocolMethodAsync("Network.emulateNetworkConditions", """{"offline":true,"latency":0,"downloadThroughput":-1,"uploadThroughput":-1}""");
                var clock = Stopwatch.StartNew();
                var start = queue.PlayAsync(0);
                await Task.WhenAny(start, Task.Delay(TimeSpan.FromSeconds(28)));
                Check("offline: the queue stops soon and stays on its track", start.IsCompleted && clock.Elapsed.TotalSeconds < 6 && queue.CurrentIndex == 0 && !queue.IsActive, $"{(start.IsCompleted ? "stopped" : "still tries")} after {clock.Elapsed.TotalSeconds:0.0} s, #{queue.CurrentIndex}");
                Check("offline: the owner is told why", notices.Count == 1 && notices[0] == Loc.T("queue.offline", "Spotify"), string.Join(" | ", notices));
                Check("offline: the service is not noted as one that can't play here", host.DrmProblem(spotify) is null, host.DrmProblem(spotify) ?? "");
                offline = false;
                await Page(spotify).Web.CallDevToolsProtocolMethodAsync("Network.emulateNetworkConditions", """{"offline":false,"latency":0,"downloadThroughput":-1,"uploadThroughput":-1}""");
                await hub.PlayPauseAsync();
                await Task.Delay(400);
                Check("offline: with the internet back, Play plays the track", (await Heard()).Count == 1 && web.Track?.Title == "one" && queue.IsActive, $"{hub.State} '{hub.Track?.Title}'");
            }
            used?.Dispose();
        }

        Main().ContinueWith(t =>
        {
            if (t.Exception is not null) Check("the test ran to its end", false, t.Exception.InnerException?.ToString() ?? "");
            ctx.ExitThread();
        }, TaskScheduler.FromCurrentSynchronizationContext());
        WinForms.Application.Run(ctx);
        return failed == 0 ? 0 : 1;
    }

    /// <summary>Every address of the site is answered by the stand-in; with no internet nothing answers.</summary>
    private static void Answer(CoreWebView2 web, Func<bool> offline)
    {
        web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        web.WebResourceRequested += async (_, e) =>
        {
            if (offline() || !e.Request.Uri.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return;
            CoreWebView2WebResourceResponse Page() => web.Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(Site)), 200, "OK", "Content-Type: text/html; charset=utf-8");
            if (!e.Request.Uri.Contains("/track/stuck", StringComparison.Ordinal)) { e.Response = Page(); return; }
            var later = e.GetDeferral();
            await Task.Delay(4000);
            try { e.Response = Page(); later.Complete(); } catch { } // the page may have gone on
        };
    }

    private static byte[] SilentWave(int seconds)
    {
        var data = new MemoryStream();
        using var w = new BinaryWriter(data);
        w.Write("RIFF"u8); w.Write(36 + 16000 * seconds); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(8000); w.Write(16000); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(16000 * seconds);
        w.Write(new byte[16000 * seconds]);
        w.Flush();
        return data.ToArray();
    }
}
