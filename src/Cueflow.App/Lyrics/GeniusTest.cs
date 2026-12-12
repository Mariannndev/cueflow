using System.IO;
using Cueflow.Core;
using Cueflow.Streaming;
using WinForms = System.Windows.Forms;

namespace Cueflow.Lyrics;

/// <summary>
/// Genius through the hidden browser, in its own test profile and database:
/// Cueflow.exe --genius-test &lt;out.txt&gt; "Artist|Title" ["Artist|Title" …]
/// </summary>
internal static class GeniusTest
{
    public static int Run(string[] args)
    {
        var report = args[1];
        var lines = new List<string>();
        void W(string s) { lines.Add(s); File.WriteAllLines(report, lines); }
        WinForms.Application.SetHighDpiMode(WinForms.HighDpiMode.PerMonitorV2);
        SynchronizationContext.SetSynchronizationContext(new WinForms.WindowsFormsSynchronizationContext());
        var ctx = new WinForms.ApplicationContext();
        int code = 0;
        async Task Main()
        {
            var dir = AppFolders.In("webview-test");
            using var host = new WebPlayerHost(dir);
            var db = new AppDatabase(Path.Combine(Path.GetTempPath(), $"cueflow-genius-{Environment.ProcessId}.db"));
            var service = new LyricsService(db) { ReadPage = (url, script, _) => host.ReadPageAsync(url, script, TimeSpan.FromSeconds(15)) };
            foreach (var pair in args.Skip(2))
            {
                var p = pair.Split('|');
                try
                {
                    var doc = await service.GeniusBestAsync(new LyricsQuery(p[1], p[0], "", TimeSpan.Zero), CancellationToken.None);
                    W(doc is null ? $"{pair}: NONE" : $"{pair}: {doc.Lines.Count} lines from {doc.SourceId}\n  " + string.Join("\n  ", doc.Lines.Take(4).Select(l => l.Text)));
                    if (doc is null) code = 1;
                }
                catch (Exception ex) { W($"{pair}: EXCEPTION {ex.Message}"); code = 1; }
            }
        }
        Main().ContinueWith(_ => ctx.ExitThread(), TaskScheduler.FromCurrentSynchronizationContext());
        WinForms.Application.Run(ctx);
        return code;
    }
}
