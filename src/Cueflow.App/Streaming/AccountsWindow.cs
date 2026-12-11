using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Cueflow.Core;
using Cueflow.Player;

namespace Cueflow.Streaming;

/// <summary>Dark-glass window hosting <see cref="AccountsPanel"/>.</summary>
internal sealed class AccountsWindow : Window
{
    internal AccountsPanel Panel { get; }

    public AccountsWindow(WebPlayerHost host)
    {
        Title = "Cueflow — " + Loc.T("accounts.title");
        Core.AppIcon.Attach(this);
        Width = 560;
        MinWidth = 460;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.CanMinimize;
        StageStyle.SetupWindow(this);

        var shell = new Border { Background = StageStyle.WindowBackground };
        var outer = new Grid();
        outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
        outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var headerBar = new Grid();
        headerBar.Children.Add(new TextBlock
        {
            Text = "Cueflow",
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = StageStyle.MutedBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(24, 0, 0, 0),
        });
        headerBar.Children.Add(StageStyle.ChromeButtons(this, allowMinimize: true));
        outer.Children.Add(headerBar);

        var root = new StackPanel { Margin = new Thickness(24, 4, 24, 24) };
        root.Children.Add(StageStyle.PageTitle(Loc.T("accounts.title"), Loc.T("accounts.help")));
        root.Children.Add(new TextBlock
        {
            Text = Loc.T("accounts.help"),
            TextWrapping = TextWrapping.Wrap,
            Foreground = StageStyle.MutedBrush,
            FontSize = 13,
            LineHeight = 18,
            Margin = new Thickness(0, 0, 0, 16),
        });
        Panel = new AccountsPanel(host);
        root.Children.Add(Panel);
        Grid.SetRow(root, 1);
        outer.Children.Add(root);

        shell.Child = outer;
        Content = shell;
    }
}

/// <summary>
/// Shows one hosted web player full size so the owner signs in on the real site (popups allowed). Closing it puts
/// the page back into the hidden host; the same page keeps playing, nothing reloads.
/// </summary>
internal sealed class SignInWindow : Window
{
    private readonly WebPlayerHost _host;
    private readonly WebPlayerSession _session;
    private readonly Border _slot = new() { Background = new SolidColorBrush(StageStyle.BgBaseColor) };
    private IntPtr _hwnd;

    public SignInWindow(WebPlayerHost host, WebPlayerSession session)
    {
        _host = host;
        _session = session;
        Title = $"Cueflow — {session.Service.Name}";
        Width = 1100;
        Height = 780;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        StageStyle.SetupNativeChromeWindow(this);

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition());

        var barHost = new Border
        {
            Background = StageStyle.WindowBackground,
            BorderBrush = StageStyle.DividerBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(20, 12, 16, 12),
        };
        var bar = new DockPanel { LastChildFill = true };
        var done = StageStyle.PrimaryButton(Loc.T("accounts.done"), Close);
        done.Margin = new Thickness(16, 0, 0, 0);
        done.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(done, Dock.Right);
        bar.Children.Add(done);

        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        labels.Children.Add(new TextBlock
        {
            Text = session.Service.Name,
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = StageStyle.TextBrush,
            TextWrapping = TextWrapping.Wrap,
        });
        labels.Children.Add(new TextBlock
        {
            Text = Loc.T("accounts.signInHint"),
            Foreground = StageStyle.MutedBrush,
            FontSize = 12,
            LineHeight = 17,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 0),
        });
        bar.Children.Add(labels);
        barHost.Child = bar;

        Grid.SetRow(_slot, 1);
        grid.Children.Add(barHost);
        grid.Children.Add(_slot);
        Content = grid;

        SourceInitialized += (_, _) => _hwnd = new WindowInteropHelper(this).Handle;
        Loaded += (_, _) => _host.Show(_session, _hwnd, SlotBounds());
        _slot.SizeChanged += (_, _) => { if (_hwnd != IntPtr.Zero) _host.Resize(_session, SlotBounds()); };
        DpiChanged += (_, _) => _host.Resize(_session, SlotBounds());
        Closed += (_, _) => _host.Hide(_session);
    }

    /// <summary>Opens the service's page to sign in; done when the window is closed.</summary>
    public static async Task OpenAsync(WebPlayerHost host, StreamingService s, Window? owner)
    {
        if (await host.EnsureAsync(s) is not { } session)
        {
            MessageBox.Show(Loc.T("accounts.openFailed"), "Cueflow", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var closed = new TaskCompletionSource();
        var win = new SignInWindow(host, session) { Owner = owner };
        System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(win);
        win.Closed += (_, _) => closed.TrySetResult();
        win.Show();
        win.Activate();
        await closed.Task;
        var signedIn = await host.IsSignedInAsync(s);
        if (signedIn is bool on) host.SetConnected(s, on);
        if (signedIn == false && !session.HasMedia) host.Close(s);
    }

    /// <summary>The slot under the bar, in the window's client pixels.</summary>
    private System.Drawing.Rectangle SlotBounds()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var topLeft = _slot.TranslatePoint(new Point(0, 0), this);
        return new System.Drawing.Rectangle(
            (int)Math.Round(topLeft.X * dpi.DpiScaleX), (int)Math.Round(topLeft.Y * dpi.DpiScaleY),
            Math.Max(1, (int)Math.Round(_slot.ActualWidth * dpi.DpiScaleX)), Math.Max(1, (int)Math.Round(_slot.ActualHeight * dpi.DpiScaleY)));
    }
}
