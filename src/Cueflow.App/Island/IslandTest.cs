using System.Globalization;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Cueflow.Audio;
using Cueflow.Core;
using Cueflow.Player;
using Microsoft.Web.WebView2.Core;

namespace Cueflow.Island;

/// <summary>Offline pictures of the island: Cueflow.exe --island-snap &lt;folder&gt;.</summary>
internal static class IslandTest
{
    public static int Run(string outDir)
    {
        Directory.CreateDirectory(outDir);
        try
        {
            Loc.Initialize("uk");
            var cover = MiniPlayerTest.CreateFakeCover();
            var w = new IslandWindow();
            w.Place("center");
            w.Show();
            MiniPlayerTest.Pump(200);
            w.SetTrack("Сонце після півночі", "Марта Вогонь", cover, Color.FromRgb(0xE8, 0x4A, 0x7F), peek: false);
            w.SetState(true, TimeSpan.FromSeconds(72), TimeSpan.FromSeconds(241), false, "");
            w.SetBars(.8f, .5f, .35f, .6f);
            MiniPlayerTest.Pump(400);
            Save(w, Path.Combine(outDir, "1_small.png"));
            w.SetOpen(true);
            w.SetState(true, TimeSpan.FromSeconds(72), TimeSpan.FromSeconds(241), true, "Тут буде рядок, який зараз співають");
            MiniPlayerTest.Pump(600);
            w.SetState(true, TimeSpan.FromSeconds(72), TimeSpan.FromSeconds(241), true, "Тут буде рядок, який зараз співають");
            MiniPlayerTest.Pump(100);
            Save(w, Path.Combine(outDir, "2_open.png"));
            w.SetTrack("Everything In Its Right Place (Live at Madison Square Garden 2024 Remastered)", "Radiohead, Thom Yorke & The London Orchestra", null, Color.FromRgb(0x5D, 0xCA, 0xA5), peek: false);
            w.SetState(false, TimeSpan.FromSeconds(12), TimeSpan.FromSeconds(378), null, "");
            MiniPlayerTest.Pump(500);
            Save(w, Path.Combine(outDir, "3_open_long_nolyric.png"));
            w.SetOpen(false);
            MiniPlayerTest.Pump(500);
            Save(w, Path.Combine(outDir, "4_small_long.png"));
            w.Close();
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(outDir, "error.txt"), ex.ToString());
            return 1;
        }
    }

    /// <summary>
    /// What an island costs: Cueflow.exe --island-bench &lt;look|plain&gt; &lt;seconds a phase&gt; &lt;out.json&gt;.
    /// Shows the island with a made-up song and sound in four phases (hidden, shown and paused, playing, playing and open)
    /// and writes when each began; the processor time and memory are read from outside. The page gets its own throw-away
    /// browser profile, so nothing of the owner's is touched.
    /// </summary>
    public static int Bench(string[] args)
    {
        string look = args[1], outPath = args[3];
        double phase = double.Parse(args[2], CultureInfo.InvariantCulture);
        Loc.Initialize("uk");
        int code = 1;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) =>
        {
            try { code = await RunBench(look, phase, outPath); }
            catch (Exception ex) { File.WriteAllText(outPath + ".error.txt", ex.ToString()); }
            finally { app.Shutdown(); }
        };
        app.Run();
        return code;
    }

    private static async Task<int> RunBench(string look, double phase, string outPath)
    {
        var profile = Path.Combine(Path.GetTempPath(), "cueflow-island-bench");
        Task<CoreWebView2Environment?> browser = CoreWebView2Environment.CreateAsync(null, profile,
            new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = Streaming.WebPlayerHost.BrowserArgs })!;
        var cover = MiniPlayerTest.CreateFakeCover();
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(cover));
        using var coverStream = new MemoryStream();
        png.Save(coverStream);
        var coverBytes = coverStream.ToArray();
        var accent = Color.FromRgb(0xE8, 0x4A, 0x7F);
        const string title = "Сонце після півночі", artist = "Марта Вогонь", line = "Тут буде рядок, який зараз співають";

        var started = DateTime.UtcNow;
        IslandWebWindow? page = null;
        IslandWindow? plain = null;
        Action show, hide, close;
        if (look == "plain") { plain = new IslandWindow(); plain.Place("center"); show = plain.Show; hide = plain.Hide; close = plain.Close; }
        else { page = new IslandWebWindow(look, () => browser); page.Place("center"); show = page.Show; hide = page.Hide; close = page.Close; }
        double pos = 64;
        bool playing = false;
        void State()
        {
            if (page is not null) page.SetState(playing, TimeSpan.FromSeconds(pos), TimeSpan.FromSeconds(241), true, line, "А нижче, тихіше, наступний");
            else plain!.SetState(playing, TimeSpan.FromSeconds(pos), TimeSpan.FromSeconds(241), true, line);
        }
        page?.SetTrack(title, artist, coverBytes, accent, peek: false);
        plain?.SetTrack(title, artist, cover, accent, peek: false);
        State();
        show();
        if (page is not null)
        {
            var ready = new TaskCompletionSource();
            page.Ready += () => ready.TrySetResult();
            page.Failed += why => ready.TrySetException(new InvalidOperationException(why));
            await Task.WhenAny(ready.Task, Task.Delay(30000));
            if (!ready.Task.IsCompletedSuccessfully) throw new InvalidOperationException("the look did not start: " + ready.Task.Exception?.InnerException?.Message);
        }
        double readyMs = (DateTime.UtcNow - started).TotalMilliseconds;
        await Task.Delay(3000);

        // The made-up sound: a kick on every beat at 112 a minute, a snare, hats and a slow tune, as in the gallery.
        var bands = new float[LoopbackAnalyzer.BandCount];
        double song = 0;
        int lastBeat = -1;
        AudioFrame Sound(double dt)
        {
            song += dt;
            double b = song * 112 / 60, f = b % 1;
            int n = (int)Math.Floor(b);
            float pulse = n != lastBeat && n % 16 != 15 ? 1 : (float)Math.Exp(-f * 5);
            lastBeat = n;
            double low = Math.Exp(-f * 7), snare = n % 2 == 1 ? Math.Exp(-f * 9) : 0, hat = Math.Exp(-(b * 2 % 1) * 8), swell = .72 + .28 * Math.Sin(song * .31);
            for (int i = 0; i < bands.Length; i++)
            {
                double k = i < 5 ? low * (1 - i * .13) : 0;
                double m = i > 3 && i < 22 ? .45 * (.5 + .5 * Math.Sin(song * (1.3 + i * .11) + i * 1.7)) * (.6 + .4 * Math.Sin(song * 2.1 + i * .5)) + snare * .35 : 0;
                double top = i > 18 ? hat * .5 * (1 - (i - 18) / 22.0) : 0;
                bands[i] = (float)Math.Clamp((k + m + top + .07) * swell, 0, 1);
            }
            float Avg(int from, int to) { float s = 0; for (int k = from; k < to; k++) s += bands[k]; return s / (to - from); }
            return new AudioFrame(Avg(0, 32), Avg(0, 4), Avg(5, 18), Avg(19, 32), pulse, 1, false, (float[])bands.Clone());
        }
        var clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        clock.Tick += (_, _) => { if (playing) pos += .25; State(); };
        var sound = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(page is not null ? 33 : 40) };
        var last = DateTime.UtcNow;
        sound.Tick += (_, _) =>
        {
            var now = DateTime.UtcNow;
            var f = Sound((now - last).TotalSeconds);
            last = now;
            if (page is not null) { page.SetSound(f); return; }
            var b = f.Bands;
            float Avg(int from, int to) { float s = 0; for (int k = from; k < to; k++) s += b[k]; return s / (to - from); }
            plain!.SetBars(Math.Max(f.Bass, Avg(0, 4)), Avg(4, 10), Avg(10, 18), Math.Max(f.High, Avg(18, 32)));
        };
        clock.Start();

        var phases = new JsonArray();
        async Task Phase(string name, Action begin)
        {
            begin();
            var from = DateTime.UtcNow;
            await Task.Delay(TimeSpan.FromSeconds(phase));
            phases.Add(new JsonObject { ["name"] = name, ["start"] = from.ToString("O"), ["end"] = DateTime.UtcNow.ToString("O") });
        }
        await Phase("hidden", hide);
        await Phase("paused", () => { playing = false; State(); show(); });
        await Phase("playing", () => { playing = true; State(); last = DateTime.UtcNow; sound.Start(); });
        await Phase("open", () => { if (page is not null) page.SetOpen(true); else plain!.SetOpen(true); });
        clock.Stop();
        sound.Stop();
        close();
        File.WriteAllText(outPath, new JsonObject
        {
            ["look"] = look, ["pid"] = Environment.ProcessId, ["readyMs"] = Math.Round(readyMs), ["phases"] = phases,
        }.ToJsonString());
        return 0;
    }

    private static void Save(Window w, string path)
    {
        var root = (FrameworkElement)w.Content;
        double dpi = 96 * ScreenPlace.Scale();
        var rtb = new RenderTargetBitmap((int)(root.ActualWidth * dpi / 96), (int)(root.ActualHeight * dpi / 96), dpi, dpi, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x5A, 0x6E, 0x8C)), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            dc.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
        }
        rtb.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var f = File.Create(path);
        enc.Save(f);
    }
}
