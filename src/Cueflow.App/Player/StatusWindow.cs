using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Cueflow.Core;
using Cueflow.Streaming;
using Cueflow.Media.Catalog;

namespace Cueflow.Player;

internal sealed class StatusWindow : Window
{
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Process _process = Process.GetCurrentProcess();
    private readonly WebPlayerHost _web;
    private readonly Func<(int? Fps, string? Device, bool Silent)> _metrics;
    private readonly ConfigStore _config;
    private readonly TextBlock _stats = StageStyle.MutedNote("");
    private readonly TextBlock _audio = StageStyle.MutedNote("");
    private readonly TextBlock _services = StageStyle.MutedNote("");
    private readonly TextBlock _errors = StageStyle.MutedNote("");
    private readonly TextBlock _cache = StageStyle.MutedNote("");
    private readonly TextBlock _notice = StageStyle.MutedNote("");
    private long _at = Stopwatch.GetTimestamp();
    private TimeSpan _cpu;
    private bool _busy;
    private static string Covers => AppFolders.In("cache", "img");
    private static string WebProfile => AppFolders.In("webview");

    public StatusWindow(WebPlayerHost web, Func<(int? Fps, string? Device, bool Silent)> metrics, ConfigStore config)
    {
        _web = web;
        _config = config;
        _metrics = metrics;
        _cpu = _process.TotalProcessorTime;
        Title = "Cueflow · " + Loc.T("audit.status");
        Width = 610;
        Height = 515;
        MinHeight = 420;
        MinWidth = 465;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        StageStyle.SetupNativeChromeWindow(this);
        var root = new StackPanel { Margin = new Thickness(24, 14, 24, 24) };
        root.Children.Add(StageStyle.PageTitle(Loc.T("audit.status")));
        var card = new StackPanel();
        foreach (var t in new[] { _stats, _audio, _services, _errors }) card.Children.Add(t);
        _stats.FontSize = 16;
        _stats.LineHeight = 24;
        _stats.FontWeight = FontWeights.SemiBold;
        _stats.Margin = new Thickness(4, 6, 4, 4);
        _errors.MaxHeight = 52;
        _stats.Foreground = StageStyle.TextBrush;
        root.Children.Add(StageStyle.Card(card, new Thickness(14, 8, 14, 18)));
        root.Children.Add(StageStyle.SectionHeading(Loc.T("audit.storage")));
        var cache = new StackPanel();
        cache.Children.Add(_cache);
        cache.Children.Add(StageStyle.MutedNote(Loc.T("audit.cacheInfo")));
        var buttons = new WrapPanel { Margin = new Thickness(4, 10, 0, 0) };
        buttons.Children.Add(StageStyle.QuietButton(Loc.T("audit.covers"), () => Clean(false)));
        buttons.Children.Add(StageStyle.QuietButton(Loc.T("audit.browser"), () => Clean(true)));
        foreach (FrameworkElement button in buttons.Children) button.Margin = new Thickness(0, 4, 8, 0);
        cache.Children.Add(buttons);
        cache.Children.Add(_notice);
        root.Children.Add(StageStyle.Card(cache, new Thickness(14, 8, 14, 12)));
        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        _refresh.Tick += (_, _) => Safe.Run("Diagnostics", UpdateStats);
        Loaded += (_, _) => { UpdateStats(); _refresh.Start(); _ = MeasureAsync(); };
        Closed += (_, _) => { _refresh.Stop(); _process.Dispose(); };
    }

    private void UpdateStats()
    {
        _process.Refresh();
        var now = Stopwatch.GetTimestamp();
        var cpu = _process.TotalProcessorTime;
        double load = (cpu - _cpu).TotalSeconds * 100 / Math.Max(.01, Stopwatch.GetElapsedTime(_at, now).TotalSeconds) / Environment.ProcessorCount;
        _cpu = cpu;
        _at = now;
        var (fps, device, silent) = _metrics();
        _stats.Text = $"Cueflow   CPU {Math.Clamp(load, 0, 100):0.0}%    RAM {_process.WorkingSet64 / 1048576} MiB    FPS {fps?.ToString() ?? "—"}";
        _audio.Text = Loc.T("sound.device") + " · " + (device ?? "—") + (silent ? "\n" + Loc.T("audit.silent") : "");
        _audio.Foreground = silent ? StageStyle.WarningBrush : StageStyle.MutedBrush;
        _services.Text = string.Join("   ", StreamingService.All.Select(s => s.Name + "\u00a0" +
            (_web.DrmProblem(s) is not null ? "DRM" : _web.Get(s)?.Playing == true ? "▶" : _web.IsConnected(s) ? "✓" : "—")));
        _errors.Text = (_config.ReadBlocked ? Loc.T("audit.locked") + "\n" : "") + Loc.T("audit.errors") + "  " + Log.LastIssue;
    }

    private static long Size(string dir)
    {
        if (!Directory.Exists(dir)) return 0;
        long total = 0;
        foreach (var file in new DirectoryInfo(dir).EnumerateFiles("*", new EnumerationOptions
            { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }))
            try { total += file.Length; } catch (IOException) { }
        return total;
    }

    private async Task MeasureAsync()
    {
        try
        {
            var (covers, profile) = await Task.Run(() => (Size(Covers), Size(WebProfile)));
            _cache.Text = Loc.T("audit.sizes", covers / 1048576, profile / 1048576);
        }
        catch (Exception ex) { _cache.Text = ex.Message; }
    }

    private async void Clean(bool browser)
    {
        if (_busy || MessageBox.Show(this, Loc.T(browser ? "audit.browser" : "audit.covers") + "?",
            "Cueflow", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        _busy = true;
        _notice.Text = "…";
        try
        {
            if (browser) await _web.ClearDiskCacheAsync();
            else
            {
                ImageCache.ClearMemory();
                await Task.Run(() =>
                {
                    if (!Directory.Exists(Covers) || File.GetAttributes(Covers).HasFlag(FileAttributes.ReparsePoint)) return;
                    foreach (var file in new DirectoryInfo(Covers).EnumerateFiles())
                        if (file.Name.Length == 24 && file.Name.All(Uri.IsHexDigit) && !file.Attributes.HasFlag(FileAttributes.ReparsePoint)) file.Delete();
                });
            }
            _notice.Text = "✓";
        }
        catch (Exception ex) { _notice.Text = ex.Message; }
        finally { _busy = false; await MeasureAsync(); }
    }
}
