using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Cueflow.Island;

/// <summary>
/// The island: a small pill at the top of the screen while the stage is out of sight. At rest it shows the cover,
/// the song and a few bars moving with the sound; under the pointer (and for a moment on a new song) it opens up
/// with the buttons, the time and the line being sung. It never takes the focus, and clicks beside it go through.
/// </summary>
internal sealed class IslandWindow : Window
{
    private const double SmallW = 240, SmallH = 36, BigW = 440, BigH = 132, Room = 8;

    private readonly Border _pill = new();
    private readonly Grid _small = new(), _big = new();
    private readonly Ellipse _smallCover = new() { Width = 26, Height = 26 };
    private readonly Border _bigCover = new() { Width = 60, Height = 60, CornerRadius = new CornerRadius(12) };
    private readonly TextBlock _smallText = Text(12.5, FontWeights.Normal), _title = Text(15, FontWeights.SemiBold), _artist = Text(12.5, FontWeights.Normal),
        _line = Text(13, FontWeights.Normal), _pos = Text(11, FontWeights.Normal), _dur = Text(11, FontWeights.Normal);
    private readonly Rectangle[] _bars = Enumerable.Range(0, 4).Select(_ => new Rectangle { Width = 3, Height = 4, RadiusX = 1.5, RadiusY = 1.5, VerticalAlignment = VerticalAlignment.Bottom }).ToArray();
    private readonly Border _track = new() { Height = 4, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)) };
    private readonly Border _fill = new() { Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _playGlyph = Glyph("", 20), _likeGlyph = Glyph("", 15);
    private readonly SolidColorBrush _accent = new(Color.FromRgb(0xB9, 0xB9, 0xC4));
    private readonly System.Windows.Threading.DispatcherTimer _close = new() { Interval = TimeSpan.FromMilliseconds(650) };
    private bool _open;
    private DateTime _peekUntil;
    private TimeSpan _duration;

    public event Action? PlayPause, Next, Previous, Like, OpenStage, TurnOff;
    public event Action<TimeSpan>? Seek;
    public event Action<string>? PlaceChanged;

    public IslandWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Width = BigW + Room * 2;
        Height = BigH + Room * 2;
        Title = "Cueflow";
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        Foreground = new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6));

        _pill.Width = SmallW;
        _pill.Height = SmallH;
        _pill.CornerRadius = new CornerRadius(SmallH / 2);
        _pill.HorizontalAlignment = HorizontalAlignment.Center;
        _pill.VerticalAlignment = VerticalAlignment.Top;
        _pill.Margin = new Thickness(0, Room, 0, 0);
        _pill.Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x17, 0x16, 0x1B));
        _pill.BorderThickness = new Thickness(1);
        _pill.BorderBrush = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
        _pill.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.45, Color = Colors.Black };
        _pill.Cursor = Cursors.Hand;

        BuildSmall();
        BuildBig();
        var both = new Grid { ClipToBounds = true };
        both.Children.Add(_small);
        both.Children.Add(_big);
        _pill.Child = both;
        Content = _pill;

        _pill.MouseEnter += (_, _) => { _close.Stop(); SetOpen(true); };
        _pill.MouseLeave += (_, _) => _close.Start();
        _close.Tick += (_, _) =>
        {
            if (DateTime.UtcNow < _peekUntil || _pill.IsMouseOver) return; // still showing a new song, or still pointed at
            _close.Stop();
            SetOpen(false);
        };
        _pill.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) OpenStage?.Invoke(); else SetOpen(true); };
        _pill.ContextMenu = Menu();
        SourceInitialized += (_, _) =>
        {
            // A tool window that never takes the focus: typing in the app below goes on undisturbed.
            var h = new WindowInteropHelper(this).Handle;
            SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x08000000 | 0x80); // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
        };
        ShowSmall(true, instant: true);
    }

    // ---------- the two faces ----------

    private void BuildSmall()
    {
        _small.Margin = new Thickness(5, 0, 12, 0);
        _small.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _small.ColumnDefinitions.Add(new ColumnDefinition());
        _small.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _smallCover.VerticalAlignment = VerticalAlignment.Center;
        _smallText.Margin = new Thickness(9, 0, 9, 0);
        _smallText.VerticalAlignment = VerticalAlignment.Center;
        var bars = new StackPanel { Orientation = Orientation.Horizontal, Height = 15, VerticalAlignment = VerticalAlignment.Center };
        foreach (var b in _bars) { b.Fill = _accent; b.Margin = new Thickness(1, 0, 1, 0); bars.Children.Add(b); }
        Grid.SetColumn(_smallText, 1);
        Grid.SetColumn(bars, 2);
        _small.Children.Add(_smallCover);
        _small.Children.Add(_smallText);
        _small.Children.Add(bars);
    }

    private void BuildBig()
    {
        _big.Margin = new Thickness(14, 12, 14, 10);
        _big.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _big.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _big.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition());
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var names = new StackPanel { Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        _artist.Foreground = new SolidColorBrush(Color.FromRgb(0xB9, 0xB9, 0xC4));
        names.Children.Add(_title);
        names.Children.Add(_artist);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        buttons.Children.Add(Button(Glyph("", 15), () => Previous?.Invoke(), 34));
        buttons.Children.Add(Button(_playGlyph, () => PlayPause?.Invoke(), 40));
        buttons.Children.Add(Button(Glyph("", 15), () => Next?.Invoke(), 34));
        buttons.Children.Add(Button(_likeGlyph, () => Like?.Invoke(), 34));
        Grid.SetColumn(names, 1);
        Grid.SetColumn(buttons, 2);
        top.Children.Add(_bigCover);
        top.Children.Add(names);
        top.Children.Add(buttons);

        var time = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        time.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
        time.ColumnDefinitions.Add(new ColumnDefinition());
        time.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
        _pos.Foreground = _dur.Foreground = new SolidColorBrush(Color.FromRgb(0xB9, 0xB9, 0xC4));
        _dur.TextAlignment = TextAlignment.Right;
        _fill.Background = _accent;
        var bar = new Grid { Background = Brushes.Transparent, Height = 14, VerticalAlignment = VerticalAlignment.Center };
        bar.Children.Add(_track);
        bar.Children.Add(_fill);
        bar.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            if (_duration > TimeSpan.Zero && bar.ActualWidth > 0) Seek?.Invoke(_duration * Math.Clamp(e.GetPosition(bar).X / bar.ActualWidth, 0, 1));
        };
        Grid.SetColumn(bar, 1);
        Grid.SetColumn(_dur, 2);
        time.Children.Add(_pos);
        time.Children.Add(bar);
        time.Children.Add(_dur);

        _line.Margin = new Thickness(0, 6, 0, 0);
        _line.TextAlignment = TextAlignment.Center;
        Grid.SetRow(time, 1);
        Grid.SetRow(_line, 2);
        _big.Children.Add(top);
        _big.Children.Add(time);
        _big.Children.Add(_line);
    }

    internal void SetOpen(bool open)
    {
        if (open == _open) return;
        _open = open;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var d = TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 240 : 0);
        double h = open ? (_line.Text.Length > 0 ? BigH : BigH - 22) : SmallH;
        _pill.BeginAnimation(WidthProperty, new DoubleAnimation(open ? BigW : SmallW, d) { EasingFunction = ease });
        _pill.BeginAnimation(HeightProperty, new DoubleAnimation(h, d) { EasingFunction = ease });
        _pill.CornerRadius = new CornerRadius(open ? 26 : SmallH / 2);
        ShowSmall(!open, instant: false);
    }

    private void ShowSmall(bool small, bool instant)
    {
        var d = TimeSpan.FromMilliseconds(instant ? 0 : 160);
        _small.BeginAnimation(OpacityProperty, new DoubleAnimation(small ? 1 : 0, d));
        _big.BeginAnimation(OpacityProperty, new DoubleAnimation(small ? 0 : 1, d));
        _small.IsHitTestVisible = small;
        _big.IsHitTestVisible = !small;
    }

    // ---------- what it shows ----------

    public bool IsOpen => _open;

    public void SetTrack(string title, string artist, ImageSource? cover, Color accent, bool peek)
    {
        _title.Text = title;
        _artist.Text = artist;
        _smallText.Text = artist.Length > 0 ? $"{title} · {artist}" : title;
        _smallCover.Fill = cover is null ? new SolidColorBrush(accent) : new ImageBrush(cover) { Stretch = Stretch.UniformToFill };
        _bigCover.Background = cover is null ? new SolidColorBrush(accent) : new ImageBrush(cover) { Stretch = Stretch.UniformToFill };
        _accent.Color = accent;
        _pill.BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, accent.R, accent.G, accent.B));
        if (!peek || !IsVisible) return;
        // A new song: the island opens for a moment to say what it is.
        _peekUntil = DateTime.UtcNow.AddSeconds(3.5);
        SetOpen(true);
        _close.Start();
    }

    public void SetState(bool playing, TimeSpan position, TimeSpan duration, bool? liked, string line)
    {
        _duration = duration;
        _playGlyph.Text = playing ? "" : "";
        _likeGlyph.Text = liked == true ? "" : "";
        _likeGlyph.Foreground = liked == true ? _accent : Foreground;
        _pos.Text = Clock(position);
        _dur.Text = Clock(duration);
        _fill.Width = duration > TimeSpan.Zero ? Math.Max(0, _track.ActualWidth * Math.Clamp(position / duration, 0, 1)) : 0;
        if (_line.Text != line)
        {
            _line.Text = line;
            if (_open) _pill.BeginAnimation(HeightProperty, new DoubleAnimation(line.Length > 0 ? BigH : BigH - 22, TimeSpan.FromMilliseconds(160)));
        }
    }

    /// <summary>The small bars: the low, low-mid, mid and high parts of the sound (0..1).</summary>
    public void SetBars(float a, float b, float c, float d)
    {
        Span<float> v = stackalloc float[] { a, b, c, d };
        for (int i = 0; i < 4; i++) _bars[i].Height = 3 + 12 * Math.Clamp(v[i], 0, 1);
    }

    /// <summary>Under the top edge of the main screen's work area: in the middle, or at the left or right.</summary>
    public void Place(string where)
    {
        var area = SystemParameters.WorkArea;
        Top = area.Top;
        // The window is as big as the open island; the pill grows from its side of it.
        Left = where switch
        {
            "left" => area.Left + 8,
            "right" => area.Right - Width - 8,
            _ => area.Left + (area.Width - Width) / 2,
        };
        _pill.HorizontalAlignment = where switch { "left" => HorizontalAlignment.Left, "right" => HorizontalAlignment.Right, _ => HorizontalAlignment.Center };
        _pill.Margin = new Thickness(Room, Room, Room, 0);
    }

    // ---------- small parts ----------

    private ContextMenu Menu()
    {
        var m = new ContextMenu();
        var open = new MenuItem { Header = Core.Loc.T("island.openStage") };
        open.Click += (_, _) => OpenStage?.Invoke();
        var place = new MenuItem { Header = Core.Loc.T("island.place") };
        foreach (var p in new[] { "left", "center", "right" })
        {
            var item = new MenuItem { Header = Core.Loc.T("island." + p) };
            item.Click += (_, _) => PlaceChanged?.Invoke(p);
            place.Items.Add(item);
        }
        var off = new MenuItem { Header = Core.Loc.T("island.off") };
        off.Click += (_, _) => TurnOff?.Invoke();
        m.Items.Add(open);
        m.Items.Add(place);
        m.Items.Add(new Separator());
        m.Items.Add(off);
        return m;
    }

    private static TextBlock Text(double size, FontWeight weight) => new()
    {
        FontSize = size, FontWeight = weight, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap,
    };

    // Segoe Fluent Icons (Windows 11), Segoe MDL2 Assets on Windows 10: the same code points.
    private static TextBlock Glyph(string code, double size) => new()
    {
        Text = code, FontSize = size, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };

    private static Border Button(TextBlock glyph, Action click, double size)
    {
        var b = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = Brushes.Transparent, Child = glyph, Cursor = Cursors.Hand };
        var hover = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
        b.MouseEnter += (_, _) => b.Background = hover;
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        b.MouseLeftButtonDown += (_, e) => { e.Handled = true; click(); };
        return b;
    }

    private static string Clock(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : $"{(int)t.TotalMinutes}:{t.Seconds:00}";

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int i, int v);
}
