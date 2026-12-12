using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Cueflow.Core;
using Cueflow.Streaming;

namespace Cueflow.Player;

/// <summary>
/// Offline diagnostic renderer: opens SettingsWindow and AccountsWindow off-screen with a throw-away
/// in-memory config (no %APPDATA% writes, no media, no WebView2) and saves PNGs of every tab.
/// Usage: Cueflow.exe --settings-snap &lt;folder&gt; [lang]
/// </summary>
internal static class SettingsSnap
{
    public static int Run(string outDir, string? lang = null)
    {
        Directory.CreateDirectory(outDir);
        Loc.Initialize(lang);

        using var config = new ConfigStore(); // fresh in-memory defaults; Load() and Save() are never called
        using var updater = new Update.Updater(config);

        var win = new SettingsWindow(config, null!, null!, updater, () => { }, null!)
        {
            SuppressConfigSave = true,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -32000,
            Top = -32000,
            ShowInTaskbar = false,
            ShowActivated = false,
        };

        win.Show();
        Pump(win.Dispatcher, waitMs: 120);

        for (int i = 0; i < win.TabCount; i++)
        {
            win.SelectTab(i);
            // Tab 1 (Player) loads wallpaper previews asynchronously into GlassSurface tiles.
            Pump(win.Dispatcher, waitMs: i == 1 ? 450 : 80);

            var slug = win.TabKey(i).Split('.').Last();
            RenderToPng(win, Path.Combine(outDir, $"tab-{i}-{slug}.png"));

            if (win.PageScroller is { ScrollableHeight: > 24 } sv)
            {
                sv.ScrollToEnd();
                Pump(win.Dispatcher, waitMs: 60);
                RenderToPng(win, Path.Combine(outDir, $"tab-{i}-{slug}-bottom.png"));
                sv.ScrollToTop();
            }
        }

        // The search: its hits, then the page a hit opens.
        if (win.SearchField is { } search)
        {
            search.Text = Environment.GetEnvironmentVariable("CUEFLOW_SETTINGS_SEARCH") ?? "клав";
            Pump(win.Dispatcher, waitMs: 120);
            RenderToPng(win, Path.Combine(outDir, "search.png"));
            if (FindVisual<Button>(win.PageScroller!, b => b.Content is StackPanel) is { } hit)
            {
                hit.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Pump(win.Dispatcher, waitMs: 400);
                RenderToPng(win, Path.Combine(outDir, "search-opened.png"));
            }
        }

        // Verify custom ComboBox drop-down template directly from Tab 0 (General).
        win.SelectTab(0);
        Pump(win.Dispatcher, waitMs: 60);
        if (FindVisual<ComboBox>(win) is { } combo)
        {
            combo.IsDropDownOpen = true;
            Pump(win.Dispatcher, waitMs: 80);
            if (combo.Template.FindName("PART_Popup", combo) is Popup { Child: FrameworkElement popRoot } && popRoot.ActualWidth > 0)
                RenderElementToPng(popRoot, Path.Combine(outDir, "combobox-dropdown.png"));
            combo.IsDropDownOpen = false;
        }

        win.Close();
        Pump(Dispatcher.CurrentDispatcher, waitMs: 50);

        // Standalone AccountsWindow (with mixed service statuses to exercise all visual states).
        var accounts = new AccountsWindow(null!)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -32000,
            Top = -32000,
            ShowInTaskbar = false,
            ShowActivated = false,
        };
        accounts.Panel.SetPreviewStatuses(new Dictionary<string, ServiceStatus>
        {
            ["spotifyweb"] = ServiceStatus.SignedIn,
            ["ytmusic"] = ServiceStatus.NotSignedIn,
            ["soundcloud"] = ServiceStatus.NotSignedIn,
            ["applemusic"] = ServiceStatus.NeedsBrowser,
            ["amazon"] = ServiceStatus.NotSignedIn,
        });
        accounts.Show();
        Pump(accounts.Dispatcher, waitMs: 100);
        RenderToPng(accounts, Path.Combine(outDir, "accounts-window.png"));
        accounts.Close();
        Pump(Dispatcher.CurrentDispatcher, waitMs: 50);

        return 0;
    }

    private static void Pump(Dispatcher dispatcher, int waitMs = 0)
    {
        if (waitMs > 0)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(waitMs), DispatcherPriority.Background, (_, _) => frame.Continue = false, dispatcher);
            timer.Start();
            Dispatcher.PushFrame(frame);
            timer.Stop();
        }
        dispatcher.Invoke(() => { }, DispatcherPriority.Render);
        dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
    }

    private static void RenderToPng(Window w, string path)
    {
        if (w.Content is not FrameworkElement root) return;
        root.UpdateLayout();
        RenderElementToPng(root, path);
    }

    private static void RenderElementToPng(FrameworkElement el, string path)
    {
        el.UpdateLayout();
        if (el.ActualWidth < 1 || el.ActualHeight < 1) return;
        var dpi = VisualTreeHelper.GetDpi(el);
        int w = Math.Max(1, (int)Math.Round(el.ActualWidth * dpi.DpiScaleX));
        int h = Math.Max(1, (int)Math.Round(el.ActualHeight * dpi.DpiScaleY));
        var bmp = new RenderTargetBitmap(w, h, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bmp.Render(el);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var f = File.Create(path);
        enc.Save(f);
    }

    private static T? FindVisual<T>(DependencyObject root) where T : DependencyObject
    {
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is T hit) return hit;
            if (FindVisual<T>(c) is { } nested) return nested;
        }
        return null;
    }

    private static T? FindVisual<T>(DependencyObject root, Func<T, bool> match) where T : DependencyObject
    {
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is T hit && match(hit)) return hit;
            if (FindVisual(c, match) is { } nested) return nested;
        }
        return null;
    }
}
