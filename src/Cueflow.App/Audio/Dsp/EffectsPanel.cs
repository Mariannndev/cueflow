using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Cueflow.Core;
using Cueflow.Integrations;

namespace Cueflow.Audio.Dsp;

/// <summary>
/// The effects panel (beside the lyrics, and in the player's popover above the bar): on/off, presets, 10-band EQ, reverb, pitch, speed, echo, 8D and
/// "other apps" (routing through a virtual cable). Every control writes to <see cref="EffectsEngine"/>.
/// </summary>
internal sealed class EffectsPanel : Border
{
    private readonly EffectsEngine _fx;
    private readonly CableRouter _router;
    private readonly Button _power = new();
    private readonly WrapPanel _presets = new() { Margin = new Thickness(0, 10, 0, 4) };
    private readonly FxSlider[] _eq = new FxSlider[10];
    private readonly FxSlider _reverb, _pitch, _speed, _echo;
    private readonly TextBlock _reverbValue = new(), _pitchValue = new(), _speedValue = new(), _echoValue = new();
    private readonly Button _eightD = new();
    private readonly TextBlock _routeStatus = new() { TextWrapping = TextWrapping.Wrap, Opacity = 0.7, FontSize = 11.5, Margin = new Thickness(0, 4, 0, 6) };
    private readonly ComboBox _cable = new() { Margin = new Thickness(0, 2, 0, 6), MinWidth = 200, HorizontalAlignment = HorizontalAlignment.Left };
    private Color _accent = Color.FromRgb(0xB0, 0x8C, 0xFF);
    private bool _syncing;

    public static readonly (string Process, string Label)[] RoutableApps =
    {
        ("Spotify", "Spotify"), ("AppleMusic", "Apple Music"), ("chrome", "Chrome"), ("msedge", "Edge"),
        ("firefox", "Firefox"), ("brave", "Brave"), ("opera", "Opera"),
    };

    public EffectsPanel(EffectsEngine fx, CableRouter router)
    {
        _fx = fx;
        _router = router;
        Width = 340;
        Margin = new Thickness(0, 10, 10, 10);
        Padding = new Thickness(14, 12, 14, 12);
        CornerRadius = new CornerRadius(10);
        Background = new SolidColorBrush(Color.FromArgb(46, 0, 0, 0));

        var root = new StackPanel();

        var head = new DockPanel();
        _power.Click += (_, _) => _fx.Update(s =>
        {
            s.Enabled = !s.Enabled;
            if (s.Enabled && s.Preset == "off") s.Preset = "custom";
        }, custom: false);
        DockPanel.SetDock(_power, Dock.Right);
        head.Children.Add(_power);
        head.Children.Add(new TextBlock { Text = Loc.T("fx.title"), FontSize = 16, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        root.Children.Add(head);
        root.Children.Add(_presets);

        // 10-band EQ.
        var eq = new Grid { Height = 130, Margin = new Thickness(0, 6, 0, 0) };
        for (int b = 0; b < 10; b++)
        {
            eq.ColumnDefinitions.Add(new ColumnDefinition());
            int band = b;
            var col = new DockPanel();
            var label = new TextBlock { Text = BandLabel(EffectsProcessor.Bands[b]), FontSize = 10, Opacity = 0.65, HorizontalAlignment = HorizontalAlignment.Center };
            DockPanel.SetDock(label, Dock.Bottom);
            col.Children.Add(label);
            _eq[b] = new FxSlider(-12, 12, 0, vertical: true) { Margin = new Thickness(0, 0, 0, 4) };
            _eq[b].ValueChanged += v => Edit(s => s.Eq[band] = v);
            col.Children.Add(_eq[b]);
            Grid.SetColumn(col, b);
            eq.Children.Add(col);
        }
        root.Children.Add(eq);

        _reverb = Row(root, "fx.reverb", 0, 1, 0, _reverbValue, v => Edit(s => { s.Reverb = v; }));
        _pitch = Row(root, "fx.pitch", -12, 12, 0, _pitchValue, v => Edit(s => s.Pitch = MathF.Round(v * 2) / 2));
        _speed = Row(root, "fx.speed", 0.5f, 1.5f, 1, _speedValue, v => Edit(s => s.Speed = MathF.Round(v * 100) / 100));
        _echo = Row(root, "fx.echo", 0, 1, 0, _echoValue, v => Edit(s => s.Echo = v));

        _eightD.HorizontalAlignment = HorizontalAlignment.Left;
        _eightD.Margin = new Thickness(0, 8, 0, 0);
        _eightD.Click += (_, _) => Edit(s => s.EightD = !s.EightD);
        root.Children.Add(_eightD);

        // Other apps.
        root.Children.Add(new TextBlock { Text = Loc.T("fx.apps"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 0) });
        root.Children.Add(_routeStatus);
        root.Children.Add(_cable);
        _cable.SelectionChanged += (_, _) =>
        {
            if (_syncing || _cable.SelectedItem is not ComboBoxItem { Tag: var tag }) return;
            Edit(s => s.CableDeviceId = tag as string, custom: false);
        };
        var appWrap = new WrapPanel();
        root.Children.Add(appWrap);
        foreach (var (proc, label) in RoutableApps)
        {
            var cb = new CheckBox { Content = label, Tag = proc, Foreground = Brushes.White, Margin = new Thickness(0, 2, 12, 2) };
            cb.Click += (_, _) => Edit(s =>
            {
                s.RoutedApps.RemoveAll(a => a.Equals(proc, StringComparison.OrdinalIgnoreCase));
                if (cb.IsChecked == true) s.RoutedApps.Add(proc);
            }, custom: false);
            appWrap.Children.Add(cb);
        }

        Child = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, PanningMode = PanningMode.VerticalOnly };

        _fx.Changed += (_, _) => Dispatcher.BeginInvoke(new Action(Sync));
        _router.StatusChanged += (_, _) => Dispatcher.BeginInvoke(new Action(SyncRoute));
        Loc.Changed += (_, _) => Sync();
        IsVisibleChanged += (_, _) => { if (IsVisible) { FillCables(); Sync(); } };
        Sync();
    }

    /// <summary>
    /// Inside the player's glass popover (340 wide, anchored to the bar): no own background or outer margin,
    /// the popover's glass and rounded corners frame it.
    /// </summary>
    public void UsePopoverLook()
    {
        Margin = new Thickness(0);
        Padding = new Thickness(18, 14, 18, 14);
        Background = Brushes.Transparent;
        CornerRadius = new CornerRadius(0);
    }

    public void SetAccent(Color c)
    {
        _accent = c;
        foreach (var s in _eq) s.Accent = c;
        _reverb.Accent = _pitch.Accent = _speed.Accent = _echo.Accent = c;
        Sync();
    }

    private void Edit(Action<EffectsSettings> edit, bool custom = true)
    {
        if (_syncing) return;
        _fx.Update(s =>
        {
            edit(s);
            if (custom) s.Enabled = true;
        }, custom);
    }

    private FxSlider Row(Panel root, string key, float min, float max, float def, TextBlock value, Action<float> changed)
    {
        var head = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        value.Opacity = 0.7;
        value.FontSize = 11.5;
        DockPanel.SetDock(value, Dock.Right);
        head.Children.Add(value);
        head.Children.Add(new TextBlock { Text = Loc.T(key), Tag = key, FontSize = 12 });
        root.Children.Add(head);
        var slider = new FxSlider(min, max, def, vertical: false) { Height = 18 };
        slider.ValueChanged += changed;
        root.Children.Add(slider);
        return slider;
    }

    private static string BandLabel(float hz) => hz >= 1000 ? (hz / 1000).ToString("0.#", CultureInfo.InvariantCulture) + "k" : hz.ToString("0", CultureInfo.InvariantCulture);

    private void Sync()
    {
        _syncing = true;
        try
        {
            var s = _fx.Current;
            _power.Content = s.Enabled ? Loc.T("fx.on") : Loc.T("fx.off");
            _power.Foreground = new SolidColorBrush(s.Enabled ? _accent : Colors.White);

            _presets.Children.Clear();
            foreach (var p in EffectsEngine.Presets)
            {
                bool selected = s.Enabled ? s.Preset == p : p == "off";
                var b = new Button { Content = Loc.T("fx.preset." + p), Margin = new Thickness(0, 0, 6, 6) };
                if (selected) b.Foreground = new SolidColorBrush(_accent);
                if (selected) b.FontWeight = FontWeights.SemiBold;
                string id = p;
                b.Click += (_, _) => _fx.ApplyPreset(id);
                _presets.Children.Add(b);
            }
            if (s.Enabled && s.Preset == "custom")
                _presets.Children.Add(new TextBlock { Text = Loc.T("fx.preset.custom"), Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 6) });

            for (int b = 0; b < 10; b++)
            {
                _eq[b].Value = s.Eq[b];
                _eq[b].ToolTip = $"{BandLabel(EffectsProcessor.Bands[b])} Hz: {s.Eq[b]:+0.0;−0.0;0} dB";
            }
            _reverb.Value = s.Reverb;
            _reverbValue.Text = $"{s.Reverb * 100:0}%";
            _pitch.Value = s.Pitch;
            _pitchValue.Text = s.Pitch == 0 ? "0" : $"{s.Pitch:+0.#;−0.#} {Loc.T("fx.semitones")}";
            _speed.Value = s.Speed;
            _speedValue.Text = $"{s.Speed:0.00}×";
            _echo.Value = s.Echo;
            _echoValue.Text = $"{s.Echo * 100:0}%";
            _eightD.Content = (s.EightD ? "● " : "○ ") + Loc.T("fx.eightD");
            _eightD.Foreground = new SolidColorBrush(s.EightD ? _accent : Colors.White);

            foreach (var cb in FindChecks())
                cb.IsChecked = s.RoutedApps.Any(a => a.Equals((string)cb.Tag, StringComparison.OrdinalIgnoreCase));
            SyncRoute();
        }
        finally { _syncing = false; }
    }

    private IEnumerable<CheckBox> FindChecks()
    {
        if (Child is ScrollViewer { Content: StackPanel root })
            foreach (var child in root.Children)
                if (child is WrapPanel w)
                    foreach (var c in w.Children.OfType<CheckBox>()) yield return c;
    }

    private void FillCables()
    {
        _syncing = true;
        try
        {
            var current = _fx.Current.CableDeviceId;
            _cable.Items.Clear();
            var auto = CableRouter.FindCables().FirstOrDefault();
            _cable.Items.Add(new ComboBoxItem { Content = Loc.T("fx.cableAuto", auto?.Name ?? Loc.T("fx.cableNone")), Tag = null });
            foreach (var d in CableRouter.RenderDevices())
                _cable.Items.Add(new ComboBoxItem { Content = d.Name, Tag = d.Id });
            _cable.SelectedItem = _cable.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string?)i.Tag == current) ?? _cable.Items[0];
        }
        finally { _syncing = false; }
    }

    private void SyncRoute()
    {
        var s = _fx.Current;
        _routeStatus.Text = _router.Status switch
        {
            "on" => Loc.T("fx.route.on"),
            "nocable" => Loc.T("fx.route.nocable"),
            "cableIsDefault" => Loc.T("fx.route.cableIsDefault"),
            "error" or "format" => Loc.T("fx.route.error"),
            _ => s.RoutedApps.Count == 0 ? Loc.T("fx.route.help") : Loc.T("fx.route.idle"),
        };
    }
}

/// <summary>A small glass slider (vertical for the EQ): drag, wheel, double-click resets.</summary>
internal sealed class FxSlider : FrameworkElement
{
    private readonly float _min, _max, _default;
    private readonly bool _vertical;
    private float _value;
    private bool _dragging;

    public FxSlider(float min, float max, float def, bool vertical)
    {
        _min = min; _max = max; _default = def; _value = def;
        _vertical = vertical;
        Cursor = Cursors.Hand;
        Focusable = false;
    }

    public Color Accent { get; set; } = Color.FromRgb(0xB0, 0x8C, 0xFF);

    public event Action<float>? ValueChanged;

    public float Value
    {
        get => _value;
        set
        {
            var v = Math.Clamp(value, _min, _max);
            if (Math.Abs(v - _value) < 1e-4f) return;
            _value = v;
            InvalidateVisual();
        }
    }

    private void Set(float v)
    {
        v = Math.Clamp(v, _min, _max);
        if (Math.Abs(v - _value) < 1e-4f) return;
        _value = v;
        InvalidateVisual();
        ValueChanged?.Invoke(v);
    }

    private double Fraction => (_value - _min) / (_max - _min);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h)); // hit-testable everywhere
        var track = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255));
        var fill = new SolidColorBrush(Accent);
        double f = Fraction, zero = (_min < 0 && _max > 0) ? (0 - _min) / (_max - _min) : (_default - _min) / (_max - _min);
        if (_vertical)
        {
            double x = w / 2, top = 6, bottom = h - 6, len = bottom - top;
            dc.DrawRoundedRectangle(track, null, new Rect(x - 2, top, 4, len), 2, 2);
            double yv = bottom - f * len, y0 = bottom - zero * len;
            dc.DrawRoundedRectangle(fill, null, new Rect(x - 2, Math.Min(yv, y0), 4, Math.Abs(yv - y0)), 2, 2);
            dc.DrawEllipse(Brushes.White, null, new Point(x, yv), 6, 6);
        }
        else
        {
            double y = h / 2, left = 6, right = w - 6, len = right - left;
            dc.DrawRoundedRectangle(track, null, new Rect(left, y - 2, len, 4), 2, 2);
            double xv = left + f * len, x0 = left + zero * len;
            dc.DrawRoundedRectangle(fill, null, new Rect(Math.Min(xv, x0), y - 2, Math.Abs(xv - x0), 4), 2, 2);
            dc.DrawEllipse(Brushes.White, null, new Point(xv, y), 7, 7);
        }
    }

    private float FromPoint(Point p)
    {
        double f = _vertical ? 1 - (p.Y - 6) / Math.Max(1, ActualHeight - 12) : (p.X - 6) / Math.Max(1, ActualWidth - 12);
        return _min + (float)Math.Clamp(f, 0, 1) * (_max - _min);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        e.Handled = true;   // never start a window drag
        if (e.ClickCount == 2) { Set(_default); return; }
        _dragging = true;
        CaptureMouse();
        Set(FromPoint(e.GetPosition(this)));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragging) Set(FromPoint(e.GetPosition(this)));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        _dragging = false;
        ReleaseMouseCapture();
        e.Handled = true;
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        Set(_value + Math.Sign(e.Delta) * (_max - _min) / 48f);
        e.Handled = true;
    }
}
