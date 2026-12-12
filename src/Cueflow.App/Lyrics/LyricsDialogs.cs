using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Cueflow.Core;
using Cueflow.Player;

namespace Cueflow.Lyrics;

/// <summary>Shared look for the small lyrics dialogs.</summary>
internal abstract class LyricsDialog : Window
{
    protected LyricsDialog(string title, double width, double height)
    {
        Title = "Cueflow — " + title;
        Width = width;
        Height = height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.CanResizeWithGrip;
        ShowInTaskbar = false;
        StageStyle.SetupNativeChromeWindow(this);
        System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(this);
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }

    /// <summary>A panel of controls in a window of its own.</summary>
    public static Window Host(string title, UIElement content, double width, double height) => new PlainDialog(title, width, height)
    {
        Content = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
    };

    private sealed class PlainDialog : LyricsDialog
    {
        public PlainDialog(string title, double width, double height) : base(title, width, height) { }
    }

    protected static Button Btn(string text, Action onClick, double minWidth = 56)
    {
        var b = new Button { Content = text, MinWidth = minWidth, Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 6, 0) };
        b.Click += (_, _) => onClick();
        return b;
    }
}

/// <summary>"Lyrics Timing…": nudge the lyrics clock for this song or for every song, live.</summary>
internal sealed class LyricsTimingWindow : LyricsDialog
{
    private readonly LyricsController _lyrics;
    private readonly TextBlock _song = new() { FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 6) };
    private readonly TextBlock _global = new() { FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 6) };

    public LyricsTimingWindow(LyricsController lyrics) : base(Loc.T("lyrics.timing").TrimEnd('…'), 470, 330)
    {
        _lyrics = lyrics;
        var root = new StackPanel { Margin = new Thickness(18) };
        root.Children.Add(new TextBlock { Text = Loc.T("lyrics.timing.help"), TextWrapping = TextWrapping.Wrap, Opacity = 0.75 });

        root.Children.Add(new TextBlock { Text = Loc.T("lyrics.timing.song", lyrics.Query?.Title ?? ""), Margin = new Thickness(0, 14, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
        root.Children.Add(_song);
        root.Children.Add(Row(d => _lyrics.SongOffset += d, () => _lyrics.SongOffset = 0));

        root.Children.Add(new TextBlock { Text = Loc.T("lyrics.timing.global"), Margin = new Thickness(0, 16, 0, 0) });
        root.Children.Add(_global);
        root.Children.Add(Row(d => _lyrics.SetGlobalOffset(_lyrics.GlobalOffset + d), () => _lyrics.SetGlobalOffset(0)));

        Content = root;
        _lyrics.Changed += OnChanged;
        Closed += (_, _) => _lyrics.Changed -= OnChanged;
        OnChanged(null, EventArgs.Empty);
    }

    private StackPanel Row(Action<int> nudge, Action reset)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var d in new[] { -500, -100, -10, 10, 100, 500 })
            row.Children.Add(Btn((d > 0 ? "+" : "−") + Math.Abs(d), () => nudge(d), 52));
        row.Children.Add(Btn(Loc.T("lyrics.timing.reset"), reset, 64));
        return row;
    }

    private static string Fmt(int ms) => ms == 0 ? "0 ms" : $"{(ms > 0 ? "+" : "−")}{Math.Abs(ms)} ms";

    private void OnChanged(object? sender, EventArgs e)
    {
        _song.Text = Fmt(_lyrics.SongOffset) + "   " + (_lyrics.SongOffset > 0 ? Loc.T("lyrics.timing.later") : _lyrics.SongOffset < 0 ? Loc.T("lyrics.timing.earlier") : "");
        _global.Text = Fmt(_lyrics.GlobalOffset);
    }
}

/// <summary>"Other lyrics": versions from the cache sources, LRCLIB and Genius, plus a manual search.</summary>
internal sealed class OtherLyricsWindow : LyricsDialog
{
    private readonly LyricsController _lyrics;
    private readonly TextBox _query = new() { Padding = new Thickness(6, 4, 6, 4) };
    private readonly ListBox _list = new() { Background = Brushes.Transparent, Foreground = Brushes.White, BorderThickness = new Thickness(0) };
    private readonly TextBox _preview = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)), Foreground = Brushes.White, BorderThickness = new Thickness(0), Padding = new Thickness(8) };
    private readonly TextBlock _status = new() { Opacity = 0.7, Margin = new Thickness(0, 6, 0, 6) };
    private CancellationTokenSource? _cts;
    private LyricsDoc? _selected;
    private readonly Button _useSync;

    public OtherLyricsWindow(LyricsController lyrics) : base(Loc.T("lyrics.other"), 760, 520)
    {
        _lyrics = lyrics;
        var q = lyrics.Query ?? throw new InvalidOperationException("no song"); // the caller opens it only for a song
        _query.Text = $"{q.Artist} {q.Title}".Trim();

        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var search = Btn(Loc.T("player.search"), () => _ = SearchAsync(_query.Text.Trim()), 80);
        DockPanel.SetDock(search, Dock.Right);
        search.Margin = new Thickness(6, 0, 0, 0);
        top.Children.Add(search);
        top.Children.Add(_query);
        _query.KeyDown += (_, e) => { if (e.Key == Key.Enter) _ = SearchAsync(_query.Text.Trim()); };

        // Manual route: look the song up on Genius in the browser, copy the words, paste them here.
        var bottom = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var use = Btn(Loc.T("lyrics.use"), () => Use(false), 110);
        DockPanel.SetDock(use, Dock.Right);
        use.Margin = new Thickness(0);
        bottom.Children.Add(use);
        // Plain text picked: keep it and let auto-sync estimate the timings (approximate).
        _useSync = Btn(Loc.T("lyrics.useAndSync"), () => Use(true), 110);
        _useSync.Visibility = Visibility.Collapsed;
        DockPanel.SetDock(_useSync, Dock.Right);
        bottom.Children.Add(_useSync);
        var manual = new StackPanel { Orientation = Orientation.Horizontal };
        manual.Children.Add(Btn(Loc.T("lyrics.openGenius"), () => OpenGenius(_query.Text.Trim()), 120));
        manual.Children.Add(Btn(Loc.T("lyrics.paste"), PasteFromClipboard, 120));
        bottom.Children.Add(manual);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
        grid.Children.Add(_list);
        _preview.Margin = new Thickness(10, 0, 0, 0);
        Grid.SetColumn(_preview, 1);
        grid.Children.Add(_preview);

        var root = new DockPanel { Margin = new Thickness(14) };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(_status, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(top);
        root.Children.Add(_status);
        root.Children.Add(bottom);
        root.Children.Add(grid);
        Content = root;

        _list.SelectionChanged += async (_, _) => await PreviewAsync();
        _list.MouseDoubleClick += (_, _) => Use(false);
        Closed += (_, _) => _cts?.Cancel();
        _ = SearchAsync(null);
    }

    private async Task SearchAsync(string? manual)
    {
        var q = _lyrics.Query;
        if (q is null) return;
        _cts?.Cancel();
        var cts = _cts = new CancellationTokenSource();
        _status.Text = Loc.T("lyrics.searching");
        _list.Items.Clear();
        try
        {
            var original = $"{q.Artist} {q.Title}".Trim();
            var items = await Task.Run(() => _lyrics.Service.AlternativesAsync(q, manual is null || manual == original ? null : manual, cts.Token));
            if (cts.IsCancellationRequested) return;
            foreach (var c in items)
                _list.Items.Add(new ListBoxItem
                {
                    Content = Row(c, q.Duration),
                    Tag = c,
                    Foreground = Brushes.White,
                    Padding = new Thickness(6, 4, 6, 4),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                });
            _status.Text = items.Count == 0 ? Loc.T("lyrics.notFound") : Loc.T("lyrics.otherHelp");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { _status.Text = ex.Message; }
    }

    /// <summary>One result: kind and source, the label, and the duration (green when it fits the song ±3 s).</summary>
    private static FrameworkElement Row(LyricsCandidate c, TimeSpan song)
    {
        var row = new DockPanel();
        if (c.Duration is { } d)
        {
            bool match = c.DurationMatches(song);
            var dur = new TextBlock
            {
                Text = d.ToString(d.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss") + (match ? "  ✓" : song > TimeSpan.Zero ? $"  {(d - song).TotalSeconds:+0;−0}s" : ""),
                Margin = new Thickness(10, 0, 0, 0),
                Opacity = match ? 1 : 0.6,
                Foreground = match ? new SolidColorBrush(Color.FromRgb(140, 230, 160)) : Brushes.White,
                ToolTip = match ? Loc.T("lyrics.durationMatch") : null,
            };
            DockPanel.SetDock(dur, Dock.Right);
            row.Children.Add(dur);
        }
        row.Children.Add(new TextBlock { Text = $"{(c.Synced ? "⏱ " : "¶ ")}{c.Source} · {c.Label}", TextTrimming = TextTrimming.CharacterEllipsis });
        return row;
    }

    private async Task PreviewAsync()
    {
        _selected = null;
        if (_list.SelectedItem is not ListBoxItem { Tag: LyricsCandidate c }) return;
        _preview.Text = Loc.T("lyrics.searching");
        try
        {
            var doc = await c.Load(_cts?.Token ?? default);
            if (_list.SelectedItem is not ListBoxItem { Tag: LyricsCandidate same } || same != c) return;
            _selected = doc;
            _preview.Text = doc?.ToText() ?? Loc.T("lyrics.notFound");
            _useSync.Visibility = doc is { Synced: false, Lines.Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { _preview.Text = ex.Message; }
    }

    private static void OpenGenius(string query)
    {
        var url = "https://genius.com/search?q=" + Uri.EscapeDataString(query);
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Warn($"Open Genius: {ex.Message}"); }
    }

    /// <summary>Lyrics copied from anywhere (Genius, an .lrc file, the album booklet). LRC time tags make them synced.</summary>
    private void PasteFromClipboard()
    {
        string text;
        try { text = Clipboard.ContainsText() ? Clipboard.GetText() : ""; }
        catch { text = ""; }
        if (string.IsNullOrWhiteSpace(text)) { _status.Text = Loc.T("lyrics.pasteEmpty"); return; }
        var doc = Lrc.Parse(text, Loc.T("lyrics.pasted"));
        if (doc.Lines.Count == 0) { _status.Text = Loc.T("lyrics.pasteEmpty"); return; }
        _list.SelectedItem = null;
        _selected = doc;
        _preview.Text = doc.ToText();
        _useSync.Visibility = doc.Synced ? Visibility.Collapsed : Visibility.Visible;
        _status.Text = Loc.T("lyrics.pasteReady");
    }

    /// <summary>Keep the picked version for this song (saved per song); optionally time plain text right away.</summary>
    private void Use(bool autoSync)
    {
        if (_selected is null || _selected.Lines.Count == 0) return;
        _lyrics.Use(_selected);
        if (autoSync && !_selected.Synced) _ = _lyrics.AutoSyncAsync();
        Close();
    }
}
