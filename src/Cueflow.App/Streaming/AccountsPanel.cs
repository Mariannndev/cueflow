using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Cueflow.Core;
using Cueflow.Player;

namespace Cueflow.Streaming;

/// <summary>
/// The music accounts list: each service with its status (signed in / not / needs browser / unsupported) and
/// Sign in / Sign out. Signing in opens the real site in <see cref="SignInWindow"/>; Cueflow never sees the password.
/// Hosted by both <see cref="AccountsWindow"/> and the Settings window.
/// </summary>
internal sealed class AccountsPanel : Border
{
    private readonly WebPlayerHost? _host;
    private readonly StackPanel _rows = new();
    private readonly Dictionary<string, bool?> _signedIn = new();
    private IReadOnlyDictionary<string, ServiceStatus>? _preview;
    private int _refreshing;

    public AccountsPanel(WebPlayerHost host)
    {
        _host = host;
        StageStyle.ApplyResources(this);
        Child = _rows;
        Loaded += (_, _) =>
        {
            if (_host is not null) _host.Changed += OnHostChanged;
            Loc.Changed += OnLoc;
            if (_host is not null) _ = RefreshAsync();
        };
        Unloaded += (_, _) =>
        {
            if (_host is not null) _host.Changed -= OnHostChanged;
            Loc.Changed -= OnLoc;
            _host?.ReleaseUtility();
        };
        Build();
    }

    internal void SetPreviewStatuses(IReadOnlyDictionary<string, ServiceStatus> preview)
    {
        _preview = preview;
        Build();
    }

    private void OnHostChanged() => Dispatcher.BeginInvoke(Build);
    private void OnLoc(object? sender, EventArgs e) => Dispatcher.BeginInvoke(Build);

    /// <summary>Re-read sign-in cookies for every service.</summary>
    public async Task RefreshAsync()
    {
        if (_host is null) return;
        if (Interlocked.Exchange(ref _refreshing, 1) == 1) return;
        try
        {
            foreach (var s in StreamingService.All)
                _signedIn[s.Id] = await _host.IsSignedInAsync(s);
        }
        finally { _refreshing = 0; }
        Build();
    }

    public ServiceStatus StatusOf(StreamingService s)
    {
        if (_preview is not null && _preview.TryGetValue(s.Id, out var forced)) return forced;
        if (WebPlayerHost.RuntimeVersion is null) return ServiceStatus.Unsupported;
        if (_host is null) return ServiceStatus.NotSignedIn;
        if (_host.DrmProblem(s) is not null) return ServiceStatus.NeedsBrowser;
        return _signedIn.GetValueOrDefault(s.Id) switch
        {
            true => ServiceStatus.SignedIn,
            false => ServiceStatus.NotSignedIn,
            null when _signedIn.ContainsKey(s.Id) => ServiceStatus.Unsupported,
            _ => ServiceStatus.Checking,
        };
    }

    private void Build()
    {
        _rows.Children.Clear();
        var list = new StackPanel();
        for (int i = 0; i < StreamingService.All.Count; i++)
        {
            if (i > 0) list.Children.Add(StageStyle.Divider());
            list.Children.Add(Row(StreamingService.All[i]));
        }
        _rows.Children.Add(StageStyle.Card(list));
        _rows.Children.Add(StageStyle.MutedNote(Loc.T("accounts.privacy")));
    }

    private UIElement Row(StreamingService s)
    {
        var status = StatusOf(s);
        var session = _host?.Get(s);
        var (brush, text) = status switch
        {
            ServiceStatus.SignedIn => (StageStyle.SuccessBrush, Loc.T("accounts.signedIn")),
            ServiceStatus.NotSignedIn => (StageStyle.IdleDotBrush, s.PlaysSignedOut ? Loc.T("accounts.notSignedInFree") : Loc.T("accounts.notSignedIn")),
            ServiceStatus.NeedsBrowser => (StageStyle.WarningBrush, Loc.T("accounts.needsBrowser")),
            ServiceStatus.Unsupported => (StageStyle.DangerBrush, Loc.T("accounts.unsupported")),
            _ => (StageStyle.IdleDotBrush, Loc.T("accounts.checking")),
        };
        if (session is { HasMedia: true })
            text += " · " + (session.Playing ? Loc.T("accounts.playing") : Loc.T("accounts.loaded"));
        else if (session is not null && status != ServiceStatus.NeedsBrowser)
            text += " · " + Loc.T("accounts.loaded");

        var grid = new Grid { MinHeight = 52, Margin = new Thickness(16, 12, 16, 12) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
        titleRow.Children.Add(new Ellipse
        {
            Width = 8,
            Height = 8,
            Fill = brush,
            Margin = new Thickness(0, 1, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
        });
        titleRow.Children.Add(new TextBlock
        {
            Text = s.Name,
            FontWeight = FontWeights.SemiBold,
            FontSize = 14,
            Foreground = StageStyle.TextBrush,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
        });
        labels.Children.Add(titleRow);
        labels.Children.Add(new TextBlock
        {
            Text = text,
            Foreground = StageStyle.MutedBrush,
            FontSize = 12,
            LineHeight = 17,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(18, 2, 0, 0),
        });
        if (status == ServiceStatus.NeedsBrowser)
        {
            labels.Children.Add(new TextBlock
            {
                Text = Loc.T("accounts.needsBrowser.help"),
                Foreground = StageStyle.MutedBrush,
                Opacity = 0.82,
                FontSize = 11.5,
                LineHeight = 16,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(18, 4, 0, 0),
            });
        }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        bool usable = status is not ServiceStatus.Unsupported and not ServiceStatus.Checking;
        if (usable)
        {
            var main = status == ServiceStatus.SignedIn
                ? StageStyle.QuietButton(Loc.T("accounts.open"), () => OpenSignIn(s))
                : StageStyle.PrimaryButton(Loc.T("accounts.signIn"), () => OpenSignIn(s));
            main.Padding = new Thickness(14, 6, 14, 6);
            main.MinHeight = 32;
            buttons.Children.Add(main);

            if (status == ServiceStatus.SignedIn || session is not null)
            {
                var signOut = StageStyle.QuietButton(Loc.T("accounts.signOut"), () => _ = SignOut(s));
                signOut.Margin = new Thickness(8, 0, 0, 0);
                signOut.Padding = new Thickness(14, 6, 14, 6);
                signOut.MinHeight = 32;
                buttons.Children.Add(signOut);
            }
        }

        Grid.SetColumn(buttons, 1);
        grid.Children.Add(labels);
        grid.Children.Add(buttons);
        return grid;
    }

    private async void OpenSignIn(StreamingService s)
    {
        if (_host is null) return;
        try
        {
            await SignInWindow.OpenAsync(_host, s, Window.GetWindow(this));
            _signedIn[s.Id] = await _host.IsSignedInAsync(s);
            Build();
        }
        catch (Exception ex) { Cueflow.Core.Log.Warn($"Sign-in {s.Name}: {ex.Message}"); }
    }

    private async Task SignOut(StreamingService s)
    {
        if (_host is null) return;
        await _host.SignOutAsync(s);
        _signedIn[s.Id] = await _host.IsSignedInAsync(s);
        Build();
    }
}
