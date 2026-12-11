using WinForms = System.Windows.Forms;

namespace Cueflow.Streaming;

/// <summary>
/// Diagnostics: <c>Cueflow.exe --web-read url script.js out.json [seconds]</c> opens a service's page in Cueflow's own
/// profile (signed in as the owner), runs the script until it returns something and writes that to a file.
/// Used to check the page readers when a site changes. Nothing is pressed or sent.
/// </summary>
internal static class WebReadTest
{
    public static int Run(string[] args)
    {
        int seconds = args.Length > 4 && int.TryParse(args[4], out var s) ? s : 20;
        WinForms.Application.SetHighDpiMode(WinForms.HighDpiMode.PerMonitorV2);
        SynchronizationContext.SetSynchronizationContext(new WinForms.WindowsFormsSynchronizationContext());
        var ctx = new WinForms.ApplicationContext();
        async void Main()
        {
            try
            {
                using var host = new WebPlayerHost();
                if (args[1].StartsWith("lists:"))
                {
                    var lib = new WebLibrary(host);
                    var lists = await lib.GetListsAsync(args[1][6..]);
                    var mixes = lists.Where(l => l.Kind == "mix").ToList();
                    var first = mixes.Count > 0 ? await lib.GetTracksAsync(mixes[0]) : Array.Empty<Cueflow.Media.Catalog.SourcedTrack>();
                    File.WriteAllText(args[3], System.Text.Json.JsonSerializer.Serialize(new { mixes, first = first.Take(5).Select(x => x.Original.Artist + " - " + x.Original.Title), firstCount = first.Count }));
                    ctx.ExitThread();
                    return;
                }
                var json = args[1] == "cookies" ? await host.DescribeSignInsAsync() : await host.ReadPageAsync(args[1], File.ReadAllText(args[2]), TimeSpan.FromSeconds(seconds));
                File.WriteAllText(args[3], json ?? "null");
            }
            catch (Exception ex) { File.WriteAllText(args[3], ex.ToString()); }
            ctx.ExitThread();
        }
        SynchronizationContext.Current!.Post(_ => Main(), null);
        WinForms.Application.Run(ctx);
        return 0;
    }
}
