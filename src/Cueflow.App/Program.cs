using System.Drawing;
using System.Windows.Forms;
using Cueflow.Core;

namespace Cueflow;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // Started by Chrome / Edge / Brave as the native messaging host: relay only, no UI, no mutex.
        if (Browser.NativeHostRelay.IsHostInvocation(args))
            return Browser.NativeHostRelay.Run(args);

        // Started by the updater from the new version's folder: swap the files, restart (no mutex: the old copy may still be closing).
        if (args.Length >= 4 && args[0] == "--apply-update" && int.TryParse(args[3], out var oldPid))
            return Update.Updater.Apply(args[1], args[2], oldPid, args.Length >= 5 ? args[4] : "Cueflow.exe");

        // Offline effects check: Cueflow.exe --fx-render in.wav out.wav nightcore [pitch]
        if (Environment.GetEnvironmentVariable("CUEFLOW_FCE") == "1")
            AppDomain.CurrentDomain.FirstChanceException += (_, e) => Core.Log.Info($"FCE {e.Exception.GetType().Name}: {e.Exception.Message} @ {new System.Diagnostics.StackTrace(1, false).ToString().Split('\n').Take(8).Aggregate((a, b) => a + " | " + b.Trim())}");

        // Diagnostics screenshot (DXGI): Cueflow.exe --grab out.png [delayMs]
        if (args.Length >= 2 && args[0] == "--grab")
            return Core.ScreenGrab.Run(args[1], args.Length > 2 && int.TryParse(args[2], out var gd) ? gd : 0);

        // Offline shader check: Cueflow.exe --glass-compile
        if (args.Length >= 1 && args[0] == "--glass-compile")
        {
            Core.Log.Info("glass compile: start");
            var ok = Liquid.GlassEffect.CompileOnly();
            Core.Log.Info($"glass compile: {ok}");
            return ok is null ? 0 : 1;
        }


        if (args.Length >= 4 && args[0] == "--fx-render")
            return Audio.Dsp.FxRender.Run(args[1], args[2], args[3], args.Length > 4 && float.TryParse(args[4], System.Globalization.CultureInfo.InvariantCulture, out var semis) ? semis : null);

        // Offline sticker check: Cueflow.exe --make-sticker photo.jpg
        if (args.Length >= 2 && args[0] == "--make-sticker")
        {
            var path = Stickers.StickerMaker.MakeAsync(args[1], new StickerSettings().ModelUrl, new Progress<string>(Console.WriteLine), CancellationToken.None).GetAwaiter().GetResult();
            Console.WriteLine(path);
            return 0;
        }

        // Hosted web players check (own profile, no mutex): Cueflow.exe --webplayer-test <service|all> [outDir] [seconds]
        if (args.Length >= 1 && args[0] == "--webplayer-test")
            return Streaming.WebPlayerTest.Run(args);

        // Read a page with the owner's sign-in: Cueflow.exe --web-read <url> <script.js> <out.json> [seconds] [shot.png]
        if (args.Length >= 4 && args[0] == "--web-read")
            return Streaming.WebReadTest.Run(args);

        // Offline music video matching check: Cueflow.exe --clip-selftest
        if (args.Length >= 1 && args[0] == "--clip-selftest")
            return Stage.ClipFinderTest.Run();

        // Offline mixed queue check (no services, no mutex): Cueflow.exe --queue-selftest
        // Draws the lock screen picture to a file, changing nothing: Cueflow.exe --lockart-render out.png [cover]
        if (args.Length >= 2 && args[0] == "--lockart-render")
        {
            var t = new System.Threading.Thread(() => Media.LockScreenArt.Render("Сонце після півночі", "Марта Вогонь",
                args.Length >= 3 ? File.ReadAllBytes(args[2]) : null, args[1]));
            t.SetApartmentState(System.Threading.ApartmentState.STA);
            t.Start(); t.Join();
            return 0;
        }
        if (args.Length >= 2 && args[0] == "--smtc-list")
            return Media.SmtcList.Run(args[1], args.Length >= 3 ? args[2] : null);
        if (args.Length >= 1 && args[0] == "--queue-selftest")
            return Media.Queue.MixedQueue.RunSelfTest();

        // Offline window pictures (throw-away config, no mutex): --mini-snap <folder>, --settings-snap <folder> [lang]
        if (args.Length >= 2 && args[0] == "--room-test")
            return Together.RoomTest.Run(args[1]);
        if (args.Length >= 3 && args[0] == "--genius-test")
            return Lyrics.GeniusTest.Run(args);
        if (args.Length >= 2 && args[0] == "--island-snap")
            return Island.IslandTest.Run(args[1]);
        if (args.Length >= 2 && args[0] == "--mini-snap")
            return Player.MiniPlayerTest.Run(args[1]);
        if (args.Length >= 2 && args[0] == "--settings-snap")
            return Player.SettingsSnap.Run(args[1], args.Length > 2 ? args[2] : null);

        // One instance per user session. A second launch (the shortcut clicked again) asks the first to show its window.
        using var mutex = new Mutex(initiallyOwned: true, @"Local\Cueflow.SingleInstance", out bool isFirst);
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Cueflow.Show");
        if (!isFirst)
        {
            show.Set();
            return 0;
        }
        ShowSignal = show;

        ApplicationConfiguration.Initialize();
        ShutdownGuard.Install();
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());

        var options = AppOptions.Parse(args);
        Log.Info($"Cueflow {typeof(Program).Assembly.GetName().Version} starting (diag={options.DiagSeconds?.ToString() ?? "off"})");

        using (var host = new AppHost(options))
        {
            Application.Run(host);
        }

        ShutdownGuard.RunCleanup("normal exit");
        return 0;
    }

    /// <summary>Set when Cueflow is launched again while it runs.</summary>
    internal static EventWaitHandle? ShowSignal { get; private set; }
}

internal sealed record AppOptions(int? DiagSeconds, bool Preview = false, string? PlayPath = null, bool PlayerOnTop = false, string? LyricsProbe = null, string? SnapDir = null, bool UpdateNow = false)
{
    public static AppOptions Parse(string[] args)
    {
        int? diag = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].Equals("--diag", StringComparison.OrdinalIgnoreCase))
            {
                diag = 10;
                if (i + 1 < args.Length && int.TryParse(args[i + 1], out int s))
                    diag = Math.Clamp(s, 1, 3600);
            }
        }
        bool preview = args.Any(a => a.Equals("--preview", StringComparison.OrdinalIgnoreCase));
        int pi = Array.FindIndex(args, a => a.Equals("--play", StringComparison.OrdinalIgnoreCase));
        string? play = pi >= 0 && pi + 1 < args.Length ? args[pi + 1] : null;
        bool top = args.Any(a => a.Equals("--top", StringComparison.OrdinalIgnoreCase));
        int li = Array.FindIndex(args, a => a.Equals("--lyrics-probe", StringComparison.OrdinalIgnoreCase));
        string? probe = li >= 0 && li + 1 < args.Length ? args[li + 1] : null;
        int si = Array.FindIndex(args, a => a.Equals("--snap", StringComparison.OrdinalIgnoreCase));
        string? snap = si >= 0 && si + 1 < args.Length ? args[si + 1] : null;
        bool updateNow = args.Any(a => a.Equals("--update-now", StringComparison.OrdinalIgnoreCase));
        return new AppOptions(diag, preview, play, top, probe, snap, updateNow);
    }
}
