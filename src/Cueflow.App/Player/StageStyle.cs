using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using Cueflow.Core;
using Cueflow.Imaging;
using Cueflow.Liquid;

namespace Cueflow.Player;

/// <summary>
/// Shared calm dark-glass palette, custom window chrome, layout rows and WPF control templates
/// matching the Stage look. All resources live on each window/panel because Application.Current is null.
/// </summary>
internal static class StageStyle
{
    public static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily MonoFont = new("Cascadia Mono, Consolas, Courier New");

    // Stage palette tokens.
    public static readonly Color BgBaseColor = Color.FromRgb(0x0E, 0x0E, 0x13);
    public static readonly Color NeutralAccentColor = Color.FromRgb(0xCF, 0xD2, 0xDC);
    public static readonly Color TextColor = Color.FromRgb(0xF7, 0xF7, 0xFA);
    public static readonly Color MutedColor = Color.FromRgb(0xB9, 0xB9, 0xC4);
    public static readonly Color PanelColor = Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF);      // rgba(255,255,255,0.045)
    public static readonly Color PanelEdgeColor = Color.FromArgb(0x17, 0xFF, 0xFF, 0xFF);  // rgba(255,255,255,0.09)
    public static readonly Color DividerColor = Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF);    // rgba(255,255,255,0.07)
    public static readonly Color RailBgColor = Color.FromArgb(0x08, 0xFF, 0xFF, 0xFF);

    public static readonly SolidColorBrush TextBrush = Freeze(new SolidColorBrush(TextColor));
    public static readonly SolidColorBrush MutedBrush = Freeze(new SolidColorBrush(MutedColor));
    public static readonly SolidColorBrush PanelBrush = Freeze(new SolidColorBrush(PanelColor));
    public static readonly SolidColorBrush PanelEdgeBrush = Freeze(new SolidColorBrush(PanelEdgeColor));
    public static readonly SolidColorBrush DividerBrush = Freeze(new SolidColorBrush(DividerColor));
    public static readonly SolidColorBrush RailBgBrush = Freeze(new SolidColorBrush(RailBgColor));
    public static readonly SolidColorBrush SuccessBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x6E, 0xE7, 0xA8)));
    public static readonly SolidColorBrush WarningBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xC8, 0x6B)));
    public static readonly SolidColorBrush DangerBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0x86, 0x86)));
    public static readonly SolidColorBrush IdleDotBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x78, 0xFF, 0xFF, 0xFF)));

    public static readonly Brush WindowBackground = Freeze(new LinearGradientBrush
    {
        StartPoint = new Point(0, 0),
        EndPoint = new Point(1, 1),
        GradientStops =
        {
            new GradientStop(Color.FromRgb(0x14, 0x14, 0x1C), 0.0),
            new GradientStop(Color.FromRgb(0x0E, 0x0E, 0x13), 0.48),
            new GradientStop(Color.FromRgb(0x0A, 0x0A, 0x0F), 1.0),
        },
    });

    // Resource keys for accent-bound brushes and explicit control styles.
    public const string AccentKey = "StageAccent";
    public const string AccentSoftKey = "StageAccentSoft";
    public const string AccentEdgeKey = "StageAccentEdge";
    public const string PrimaryButtonKey = "StagePrimaryButton";
    public const string NavItemKey = "StageNavItem";
    public const string ChromeButtonKey = "StageChromeButton";
    public const string ChromeCloseButtonKey = "StageChromeCloseButton";

    private static ResourceDictionary? _shared;

    /// <summary>Reads the current album accent from GlassSurface.SharedPalette, falling back to neutral #CFD2DC.</summary>
    public static Color ResolveAccent()
    {
        if (Themes.Active is { } theme) return theme.Accent;
        var p = GlassSurface.SharedPalette;
        return p == Palette.Default ? NeutralAccentColor : Lift(p);
    }

    /// <summary>The cover's accent, light enough to read on dark glass.</summary>
    public static Color Lift(Palette p)
    {
        var c = p.Accent;
        float max = Math.Max(c.X, Math.Max(c.Y, c.Z));
        float min = Math.Min(c.X, Math.Min(c.Y, c.Z));
        if (max < 0.08f || max - min < 0.06f) return NeutralAccentColor;

        // Keep dark covers readable on #0E0E13 glass (matches stage.js lightness lift).
        if (max < 0.72f)
        {
            float scale = 0.78f / max;
            c = new System.Numerics.Vector3(Math.Min(1f, c.X * scale), Math.Min(1f, c.Y * scale), Math.Min(1f, c.Z * scale));
        }
        return p.ToWpf(c);
    }

    public static void ApplyResources(FrameworkElement target)
    {
        var dict = SharedDictionary();
        if (!target.Resources.MergedDictionaries.Contains(dict))
            target.Resources.MergedDictionaries.Add(dict);
        RefreshAccent(target);
    }

    public static void RefreshAccent(FrameworkElement target)
    {
        var a = ResolveAccent();
        target.Resources[AccentKey] = Freeze(new SolidColorBrush(a));
        // Matches stage.css .row.now: color-mix(in srgb, var(--accent) 20%, rgba(22, 22, 29, .55))
        target.Resources[AccentSoftKey] = Freeze(new SolidColorBrush(Blend(Color.FromRgb(0x16, 0x16, 0x1D), a, 0.20, 0xD8)));
        target.Resources[AccentEdgeKey] = Freeze(new SolidColorBrush(Color.FromArgb(0x57, a.R, a.G, a.B)));
    }

    public static Style StyleOf(FrameworkElement scope, string key) =>
        (Style)(scope.TryFindResource(key) ?? SharedDictionary()[key]);

    public static Button QuietButton(string text, Action? click = null)
    {
        var b = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Left };
        if (click is not null) b.Click += (_, _) => click();
        return b;
    }

    public static Button PrimaryButton(string text, Action? click = null)
    {
        var b = new Button
        {
            Content = text,
            Style = (Style)SharedDictionary()[PrimaryButtonKey],
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        if (click is not null) b.Click += (_, _) => click();
        return b;
    }

    public static ContextMenu Menu(FrameworkElement owner)
    {
        var menu = new ContextMenu { PlacementTarget = owner, FontFamily = Font, FontSize = 13 };
        ApplyResources(menu);
        return menu;
    }

    public static MenuItem MenuItem(string text, Action click, string? note = null)
    {
        var item = new MenuItem { Header = text, InputGestureText = note ?? "" };
        item.Click += (_, _) => click();
        return item;
    }

    /// <summary>Applies stage dark-glass background, custom frameless chrome and DWM rounded corners.</summary>
    public static void SetupWindow(Window window)
    {
        window.Background = WindowBackground;
        window.Foreground = TextBrush;
        window.FontFamily = Font;
        window.FontSize = 13;
        ApplyResources(window);

        WindowChrome.SetWindowChrome(window, new WindowChrome
        {
            CaptionHeight = 40,
            CornerRadius = new CornerRadius(12),
            GlassFrameThickness = new Thickness(-1),
            ResizeBorderThickness = new Thickness(6),
            UseAeroCaptionButtons = false,
        });

        window.SourceInitialized += (_, _) => ApplyDwm(window, captionMatchesBg: false);
        window.Activated += (_, _) => RefreshAccent(window);
    }

    /// <summary>Dark native title bar matching #0E0E13 (used when a Win32 child HWND like WebView2 fills the client area).</summary>
    public static void SetupNativeChromeWindow(Window window)
    {
        window.Background = WindowBackground;
        window.Foreground = TextBrush;
        window.FontFamily = Font;
        window.FontSize = 13;
        ApplyResources(window);

        window.SourceInitialized += (_, _) => ApplyDwm(window, captionMatchesBg: true);
        window.Activated += (_, _) => RefreshAccent(window);
    }

    /// <summary>Custom top-right minimize and close buttons for custom-chrome windows.</summary>
    public static UIElement ChromeButtons(Window window, bool allowMinimize = true)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 6, 8, 0),
        };

        if (allowMinimize)
        {
            var min = new Button
            {
                Style = (Style)SharedDictionary()[ChromeButtonKey],
                Content = VectorIcon("M 0,5 L 10,5", 10, 10),
                IsTabStop = false,
            };
            WindowChrome.SetIsHitTestVisibleInChrome(min, true);
            min.Click += (_, _) => window.WindowState = WindowState.Minimized;
            panel.Children.Add(min);
        }

        var close = new Button
        {
            Style = (Style)SharedDictionary()[ChromeCloseButtonKey],
            Content = VectorIcon("M 1,1 L 9,9 M 9,1 L 1,9", 10, 10),
            IsTabStop = false,
            Margin = new Thickness(2, 0, 0, 0),
        };
        WindowChrome.SetIsHitTestVisibleInChrome(close, true);
        close.Click += (_, _) => window.Close();
        panel.Children.Add(close);
        return panel;
    }

    public static System.Windows.Shapes.Path VectorIcon(string geometry, double width, double height, Brush? stroke = null, Brush? fill = null) => new()
    {
        Data = Geometry.Parse(geometry),
        Width = width,
        Height = height,
        Stretch = Stretch.Uniform,
        Stroke = fill is null ? (stroke ?? TextBrush) : null,
        StrokeThickness = fill is null ? 1.4 : 0,
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round,
        Fill = fill,
        SnapsToDevicePixels = false,
    };

    // ---------- shared layout building blocks (8 / 12 / 16 / 24 spacing) ----------

    public static TextBlock PageTitle(string text, string? subtitle = null) => new()
    {
        Text = text,
        FontSize = 22,
        FontWeight = FontWeights.SemiBold,
        Foreground = TextBrush,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 0, 0, subtitle is null ? 16 : 4),
    };

    public static TextBlock SectionHeading(string text, bool first = false) => new()
    {
        Text = text,
        FontSize = 13,
        FontWeight = FontWeights.SemiBold,
        Foreground = MutedBrush,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(4, first ? 0 : 24, 0, 8),
    };

    public static TextBlock MutedNote(string text, Thickness? margin = null) => new()
    {
        Text = text,
        FontSize = 12,
        LineHeight = 17,
        Foreground = MutedBrush,
        TextWrapping = TextWrapping.Wrap,
        Margin = margin ?? new Thickness(4, 8, 4, 0),
    };

    public static Border Card(UIElement child, Thickness? padding = null, Thickness? margin = null) => new()
    {
        Background = PanelBrush,
        BorderBrush = PanelEdgeBrush,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(16),
        Padding = padding ?? new Thickness(0),
        Margin = margin ?? new Thickness(0),
        Child = child,
    };

    /// <summary>Builds a dark-glass card containing rows separated by hairline dividers.</summary>
    public static Border RowsCard(params UIElement[] rows)
    {
        var stack = new StackPanel();
        for (int i = 0; i < rows.Length; i++)
        {
            if (i > 0) stack.Children.Add(Divider());
            stack.Children.Add(rows[i]);
        }
        return Card(stack);
    }

    public static Border Divider(Thickness? margin = null) => new()
    {
        Height = 1,
        Background = DividerBrush,
        Margin = margin ?? new Thickness(16, 0, 16, 0),
    };

    /// <summary>Standard 48+ px setting row: wrapping label + optional muted description on left, control on right.</summary>
    public static UIElement Row(string label, UIElement control, string? description = null, TextBlock? descriptionBlock = null)
    {
        var grid = new Grid { MinHeight = 48, Margin = new Thickness(16, 10, 16, 10) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        left.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 13.5,
            Foreground = TextBrush,
            TextWrapping = TextWrapping.Wrap,
        });
        if (descriptionBlock is not null)
        {
            descriptionBlock.FontSize = 12;
            descriptionBlock.Foreground = MutedBrush;
            descriptionBlock.TextWrapping = TextWrapping.Wrap;
            descriptionBlock.Margin = new Thickness(0, 3, 0, 0);
            left.Children.Add(descriptionBlock);
        }
        else if (!string.IsNullOrEmpty(description))
        {
            left.Children.Add(new TextBlock
            {
                Text = description,
                FontSize = 12,
                LineHeight = 17,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0),
            });
        }

        if (control is FrameworkElement fe)
        {
            fe.VerticalAlignment = VerticalAlignment.Center;
            fe.HorizontalAlignment = HorizontalAlignment.Right;
        }
        Grid.SetColumn(control, 1);
        grid.Children.Add(left);
        grid.Children.Add(control);
        return grid;
    }

    public static UIElement ToggleRow(string label, bool value, Action<bool> set, string? description = null)
    {
        var toggle = new CheckBox { IsChecked = value };
        toggle.Checked += (_, _) => set(true);
        toggle.Unchecked += (_, _) => set(false);
        return Row(label, toggle, description);
    }

    public static (UIElement Row, Slider Slider, TextBlock ValueText) SliderRow(
        string label, double min, double max, double value, Func<double, string> format, Action<double> set, string? description = null)
    {
        var grid = new Grid { MinHeight = 48, Margin = new Thickness(16, 10, 16, 10) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });

        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        left.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 13.5,
            Foreground = TextBrush,
            TextWrapping = TextWrapping.Wrap,
        });
        if (!string.IsNullOrEmpty(description))
        {
            left.Children.Add(new TextBlock
            {
                Text = description,
                FontSize = 12,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0),
            });
        }

        var valueText = new TextBlock
        {
            Text = format(value),
            FontSize = 12.5,
            Foreground = MutedBrush,
            TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0),
        };
        var slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            Value = value,
            VerticalAlignment = VerticalAlignment.Center,
            IsMoveToPointEnabled = true,
        };
        slider.ValueChanged += (_, e) => { valueText.Text = format(e.NewValue); set(e.NewValue); };

        Grid.SetColumn(slider, 1);
        Grid.SetColumn(valueText, 2);
        grid.Children.Add(left);
        grid.Children.Add(slider);
        grid.Children.Add(valueText);
        return (grid, slider, valueText);
    }

    // ---------- DWM dark frame & rounded corners ----------

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_BORDER_COLOR = 34;
    private const int DWMWA_CAPTION_COLOR = 35;
    private const int DWMWA_TEXT_COLOR = 36;
    private const int DWMWCP_ROUND = 2;

    private static void ApplyDwm(Window window, bool captionMatchesBg)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        if (HwndSource.FromHwnd(hwnd)?.CompositionTarget is { } ct)
            ct.BackgroundColor = BgBaseColor;

        int on = 1;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, 4);
        int round = DWMWCP_ROUND;
        DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, 4);
        int border = 0x002B2525; // subtle dark edge (#25252B in BGR COLORREF)
        DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref border, 4);
        if (captionMatchesBg)
        {
            int caption = 0x00130E0E; // #0E0E13 in BGR COLORREF
            DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref caption, 4);
            int text = 0x00FAF7F7;    // #F7F7FA in BGR COLORREF
            DwmSetWindowAttribute(hwnd, DWMWA_TEXT_COLOR, ref text, 4);
        }
    }

    private static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

    private static Color Blend(Color bg, Color fg, double t, byte alpha = 255) => Color.FromArgb(
        alpha,
        (byte)Math.Clamp(bg.R + (fg.R - bg.R) * t, 0, 255),
        (byte)Math.Clamp(bg.G + (fg.G - bg.G) * t, 0, 255),
        (byte)Math.Clamp(bg.B + (fg.B - bg.B) * t, 0, 255));

    // ---------- control templates ----------

    private static ResourceDictionary SharedDictionary() => _shared ??= (ResourceDictionary)XamlReader.Parse(TemplatesXaml);

    private const string TemplatesXaml = """
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">

  <SolidColorBrush x:Key="StageAccent" Color="#CFD2DC" />
  <SolidColorBrush x:Key="StageAccentSoft" Color="#D83B3B45" />
  <SolidColorBrush x:Key="StageAccentEdge" Color="#57CFD2DC" />

  <!-- Keyboard focus visuals -->
  <Style x:Key="StageFocusVisual">
    <Setter Property="Control.Template">
      <Setter.Value>
        <ControlTemplate>
          <Border Margin="-2" CornerRadius="11" BorderThickness="2" BorderBrush="{DynamicResource StageAccent}" SnapsToDevicePixels="True" />
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key="StagePillFocusVisual">
    <Setter Property="Control.Template">
      <Setter.Value>
        <ControlTemplate>
          <Border Margin="-3" CornerRadius="14" BorderThickness="2" BorderBrush="{DynamicResource StageAccent}" SnapsToDevicePixels="True" />
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Quiet button (default Button) -->
  <Style TargetType="Button">
    <Setter Property="Foreground" Value="#F7F7FA" />
    <Setter Property="Background" Value="#12FFFFFF" />
    <Setter Property="BorderBrush" Value="#1CFFFFFF" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="Padding" Value="14,7,14,7" />
    <Setter Property="MinHeight" Value="34" />
    <Setter Property="FontWeight" Value="Medium" />
    <Setter Property="Cursor" Value="Hand" />
    <Setter Property="FocusVisualStyle" Value="{StaticResource StageFocusVisual}" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Button">
          <Border x:Name="bd"
                  Background="{TemplateBinding Background}"
                  BorderBrush="{TemplateBinding BorderBrush}"
                  BorderThickness="{TemplateBinding BorderThickness}"
                  CornerRadius="10"
                  Padding="{TemplateBinding Padding}"
                  SnapsToDevicePixels="True">
            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" RecognizesAccessKey="True" />
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#1FFFFFFF" />
              <Setter TargetName="bd" Property="BorderBrush" Value="#2EFFFFFF" />
            </Trigger>
            <Trigger Property="IsPressed" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#0CFFFFFF" />
              <Setter TargetName="bd" Property="BorderBrush" Value="#18FFFFFF" />
              <Setter TargetName="bd" Property="Opacity" Value="0.88" />
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter TargetName="bd" Property="Background" Value="#08FFFFFF" />
              <Setter TargetName="bd" Property="BorderBrush" Value="#0EFFFFFF" />
              <Setter Property="Foreground" Value="#5CF7F7FA" />
              <Setter Property="Cursor" Value="Arrow" />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Menus -->
  <Style TargetType="ContextMenu">
    <Setter Property="Foreground" Value="#F7F7FA" />
    <Setter Property="HasDropShadow" Value="False" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ContextMenu">
          <Border Background="#F4141419" BorderBrush="#26FFFFFF" BorderThickness="1" CornerRadius="14" Padding="6" MinWidth="220">
            <StackPanel IsItemsHost="True" KeyboardNavigation.DirectionalNavigation="Cycle" />
          </Border>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType="MenuItem">
    <Setter Property="Foreground" Value="#F7F7FA" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="MenuItem">
          <Border x:Name="bd" Background="Transparent" CornerRadius="9" Padding="8,8,12,8">
            <Grid>
              <Grid.ColumnDefinitions>
                <ColumnDefinition Width="24" />
                <ColumnDefinition Width="*" />
                <ColumnDefinition Width="Auto" />
              </Grid.ColumnDefinitions>
              <ContentPresenter ContentSource="Icon" HorizontalAlignment="Left" VerticalAlignment="Center" Margin="3,0,0,0" />
              <Path x:Name="check" Data="M 0 4 L 3.5 7.5 L 10 0.5" Stroke="{DynamicResource StageAccent}" StrokeThickness="1.8" Width="11" Height="9"
                    HorizontalAlignment="Left" VerticalAlignment="Center" Margin="3,0,0,0" Visibility="Collapsed" />
              <ContentPresenter Grid.Column="1" ContentSource="Header" VerticalAlignment="Center" RecognizesAccessKey="False" />
              <TextBlock Grid.Column="2" Text="{TemplateBinding InputGestureText}" Foreground="#B9B9C4" FontSize="11.5" Margin="22,0,0,0" VerticalAlignment="Center" />
            </Grid>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsHighlighted" Value="True"><Setter TargetName="bd" Property="Background" Value="#18FFFFFF" /></Trigger>
            <Trigger Property="IsChecked" Value="True"><Setter TargetName="check" Property="Visibility" Value="Visible" /></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style x:Key="{x:Static MenuItem.SeparatorStyleKey}" TargetType="Separator">
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Separator"><Border Height="1" Background="#14FFFFFF" Margin="8,5,8,5" /></ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Primary button -->
  <Style x:Key="StagePrimaryButton" TargetType="Button">
    <Setter Property="Foreground" Value="#0E0E13" />
    <Setter Property="Background" Value="#EFEFF5" />
    <Setter Property="BorderBrush" Value="Transparent" />
    <Setter Property="BorderThickness" Value="0" />
    <Setter Property="Padding" Value="16,7,16,7" />
    <Setter Property="MinHeight" Value="34" />
    <Setter Property="FontWeight" Value="SemiBold" />
    <Setter Property="Cursor" Value="Hand" />
    <Setter Property="FocusVisualStyle" Value="{StaticResource StageFocusVisual}" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Button">
          <Border x:Name="bd"
                  Background="{TemplateBinding Background}"
                  CornerRadius="10"
                  Padding="{TemplateBinding Padding}"
                  SnapsToDevicePixels="True">
            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" RecognizesAccessKey="True" />
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#FFFFFF" />
            </Trigger>
            <Trigger Property="IsPressed" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#D4D4DF" />
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter TargetName="bd" Property="Background" Value="#24FFFFFF" />
              <Setter Property="Foreground" Value="#60F7F7FA" />
              <Setter Property="Cursor" Value="Arrow" />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Custom title bar chrome buttons -->
  <Style x:Key="StageChromeButton" TargetType="Button">
    <Setter Property="Width" Value="32" />
    <Setter Property="Height" Value="28" />
    <Setter Property="Background" Value="Transparent" />
    <Setter Property="Foreground" Value="#B9B9C4" />
    <Setter Property="Cursor" Value="Hand" />
    <Setter Property="FocusVisualStyle" Value="{StaticResource StageFocusVisual}" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Button">
          <Border x:Name="bd" Background="{TemplateBinding Background}" CornerRadius="8" SnapsToDevicePixels="True">
            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" />
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#18FFFFFF" />
              <Setter Property="Foreground" Value="#F7F7FA" />
            </Trigger>
            <Trigger Property="IsPressed" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#10FFFFFF" />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key="StageChromeCloseButton" TargetType="Button" BasedOn="{StaticResource StageChromeButton}">
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Button">
          <Border x:Name="bd" Background="{TemplateBinding Background}" CornerRadius="8" SnapsToDevicePixels="True">
            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" />
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#C83D4B" />
              <Setter Property="Foreground" Value="#FFFFFF" />
            </Trigger>
            <Trigger Property="IsPressed" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#A5323E" />
              <Setter Property="Foreground" Value="#FFFFFF" />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Side-rail navigation row (40 px high, radius 11, stage queue .row.now style) -->
  <Style x:Key="StageNavItem" TargetType="RadioButton">
    <Setter Property="Height" Value="40" />
    <Setter Property="Margin" Value="0,2,0,2" />
    <Setter Property="Padding" Value="12,0,12,0" />
    <Setter Property="Foreground" Value="#B9B9C4" />
    <Setter Property="FontSize" Value="13.5" />
    <Setter Property="FontWeight" Value="Normal" />
    <Setter Property="HorizontalContentAlignment" Value="Left" />
    <Setter Property="VerticalContentAlignment" Value="Center" />
    <Setter Property="Cursor" Value="Hand" />
    <Setter Property="FocusVisualStyle" Value="{StaticResource StageFocusVisual}" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="RadioButton">
          <Border x:Name="bd"
                  Background="Transparent"
                  BorderBrush="Transparent"
                  BorderThickness="1"
                  CornerRadius="11"
                  Padding="{TemplateBinding Padding}"
                  SnapsToDevicePixels="True">
            <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}"
                              VerticalAlignment="{TemplateBinding VerticalContentAlignment}" />
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#13FFFFFF" />
              <Setter Property="Foreground" Value="#F7F7FA" />
            </Trigger>
            <Trigger Property="IsPressed" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#0CFFFFFF" />
            </Trigger>
            <Trigger Property="IsChecked" Value="True">
              <Setter TargetName="bd" Property="Background" Value="{DynamicResource StageAccentSoft}" />
              <Setter TargetName="bd" Property="BorderBrush" Value="{DynamicResource StageAccentEdge}" />
              <Setter Property="Foreground" Value="#F7F7FA" />
              <Setter Property="FontWeight" Value="SemiBold" />
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter Property="Opacity" Value="0.4" />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Selectable glass chip (default RadioButton for skins & Edge Light styles) -->
  <Style TargetType="RadioButton">
    <Setter Property="Foreground" Value="#B9B9C4" />
    <Setter Property="FontSize" Value="13" />
    <Setter Property="MinHeight" Value="34" />
    <Setter Property="Padding" Value="13,6,13,6" />
    <Setter Property="Margin" Value="0,0,8,8" />
    <Setter Property="Cursor" Value="Hand" />
    <Setter Property="FocusVisualStyle" Value="{StaticResource StageFocusVisual}" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="RadioButton">
          <Border x:Name="bd"
                  Background="#0CFFFFFF"
                  BorderBrush="#17FFFFFF"
                  BorderThickness="1"
                  CornerRadius="10"
                  Padding="{TemplateBinding Padding}"
                  SnapsToDevicePixels="True">
            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" />
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#17FFFFFF" />
              <Setter TargetName="bd" Property="BorderBrush" Value="#29FFFFFF" />
              <Setter Property="Foreground" Value="#F7F7FA" />
            </Trigger>
            <Trigger Property="IsPressed" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#0EFFFFFF" />
            </Trigger>
            <Trigger Property="IsChecked" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#26FFFFFF" />
              <Setter TargetName="bd" Property="BorderBrush" Value="#54FFFFFF" />
              <Setter Property="Foreground" Value="#F7F7FA" />
              <Setter Property="FontWeight" Value="SemiBold" />
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter Property="Opacity" Value="0.4" />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Toggle switch (replaces CheckBox everywhere) -->
  <Style TargetType="CheckBox">
    <Setter Property="Foreground" Value="#F7F7FA" />
    <Setter Property="Cursor" Value="Hand" />
    <Setter Property="VerticalAlignment" Value="Center" />
    <Setter Property="FocusVisualStyle" Value="{StaticResource StagePillFocusVisual}" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="CheckBox">
          <StackPanel x:Name="root" Orientation="Horizontal" VerticalAlignment="Center">
            <Border x:Name="track"
                    Width="42" Height="24"
                    CornerRadius="12"
                    Background="#1FFFFFFF"
                    BorderBrush="#2EFFFFFF"
                    BorderThickness="1"
                    SnapsToDevicePixels="True">
              <Border x:Name="knob"
                      Width="16" Height="16"
                      CornerRadius="8"
                      Background="#D6D6E0"
                      HorizontalAlignment="Left"
                      VerticalAlignment="Center"
                      Margin="3,0,3,0" />
            </Border>
            <ContentPresenter x:Name="cp" Margin="10,0,0,0" VerticalAlignment="Center" Visibility="Collapsed" />
          </StackPanel>
          <ControlTemplate.Triggers>
            <Trigger Property="HasContent" Value="True">
              <Setter TargetName="cp" Property="Visibility" Value="Visible" />
            </Trigger>
            <MultiTrigger>
              <MultiTrigger.Conditions>
                <Condition Property="IsChecked" Value="False" />
                <Condition Property="IsMouseOver" Value="True" />
              </MultiTrigger.Conditions>
              <Setter TargetName="track" Property="Background" Value="#2EFFFFFF" />
              <Setter TargetName="track" Property="BorderBrush" Value="#45FFFFFF" />
              <Setter TargetName="knob" Property="Background" Value="#F7F7FA" />
            </MultiTrigger>
            <Trigger Property="IsChecked" Value="True">
              <Setter TargetName="track" Property="Background" Value="{DynamicResource StageAccent}" />
              <Setter TargetName="track" Property="BorderBrush" Value="{DynamicResource StageAccent}" />
              <Setter TargetName="knob" Property="HorizontalAlignment" Value="Right" />
              <Setter TargetName="knob" Property="Background" Value="#0E0E13" />
            </Trigger>
            <MultiTrigger>
              <MultiTrigger.Conditions>
                <Condition Property="IsChecked" Value="True" />
                <Condition Property="IsMouseOver" Value="True" />
              </MultiTrigger.Conditions>
              <Setter TargetName="track" Property="Opacity" Value="0.90" />
            </MultiTrigger>
            <Trigger Property="IsPressed" Value="True">
              <Setter TargetName="knob" Property="Width" Value="19" />
              <Setter TargetName="track" Property="Opacity" Value="0.80" />
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter TargetName="root" Property="Opacity" Value="0.38" />
              <Setter Property="Cursor" Value="Arrow" />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Slider (3 px line, accent fill, white thumb) -->
  <Style x:Key="StageSliderTrackLeft" TargetType="RepeatButton">
    <Setter Property="OverridesDefaultStyle" Value="True" />
    <Setter Property="IsTabStop" Value="False" />
    <Setter Property="Focusable" Value="False" />
    <Setter Property="Cursor" Value="Hand" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="RepeatButton">
          <Grid Background="Transparent" Height="18">
            <Border Height="3" Margin="6,0,-6,0" CornerRadius="1.5,0,0,1.5" Background="{DynamicResource StageAccent}" VerticalAlignment="Center" />
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key="StageSliderTrackRight" TargetType="RepeatButton">
    <Setter Property="OverridesDefaultStyle" Value="True" />
    <Setter Property="IsTabStop" Value="False" />
    <Setter Property="Focusable" Value="False" />
    <Setter Property="Cursor" Value="Hand" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="RepeatButton">
          <Grid Background="Transparent" Height="18" />
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key="StageSliderThumb" TargetType="Thumb">
    <Setter Property="OverridesDefaultStyle" Value="True" />
    <Setter Property="Width" Value="18" />
    <Setter Property="Height" Value="18" />
    <Setter Property="Cursor" Value="Hand" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Thumb">
          <Grid Background="Transparent">
            <Ellipse x:Name="halo" Width="18" Height="18" Fill="Transparent" />
            <Ellipse x:Name="dot" Width="12" Height="12" Fill="#FFFFFF" Stroke="#40000000" StrokeThickness="0.6">
              <Ellipse.Effect>
                <DropShadowEffect BlurRadius="5" ShadowDepth="1" Opacity="0.45" Color="#000000" />
              </Ellipse.Effect>
            </Ellipse>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="halo" Property="Fill" Value="#28FFFFFF" />
              <Setter TargetName="dot" Property="Width" Value="13" />
              <Setter TargetName="dot" Property="Height" Value="13" />
            </Trigger>
            <Trigger Property="IsDragging" Value="True">
              <Setter TargetName="halo" Property="Fill" Value="#3DFFFFFF" />
              <Setter TargetName="dot" Property="Width" Value="11" />
              <Setter TargetName="dot" Property="Height" Value="11" />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType="Slider">
    <Setter Property="Height" Value="20" />
    <Setter Property="IsMoveToPointEnabled" Value="True" />
    <Setter Property="FocusVisualStyle" Value="{StaticResource StageFocusVisual}" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Slider">
          <Grid x:Name="root" Height="18" VerticalAlignment="Center">
            <Border Height="3" CornerRadius="1.5" Background="#36FFFFFF" VerticalAlignment="Center" Margin="6,0,6,0" />
            <Track x:Name="PART_Track" VerticalAlignment="Center">
              <Track.DecreaseRepeatButton>
                <RepeatButton Command="Slider.DecreaseLarge" Style="{StaticResource StageSliderTrackLeft}" />
              </Track.DecreaseRepeatButton>
              <Track.IncreaseRepeatButton>
                <RepeatButton Command="Slider.IncreaseLarge" Style="{StaticResource StageSliderTrackRight}" />
              </Track.IncreaseRepeatButton>
              <Track.Thumb>
                <Thumb x:Name="Thumb" Style="{StaticResource StageSliderThumb}" />
              </Track.Thumb>
            </Track>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsEnabled" Value="False">
              <Setter TargetName="root" Property="Opacity" Value="0.38" />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- ScrollBar (thin, only a thumb) -->
  <Style x:Key="StageScrollThumb" TargetType="Thumb">
    <Setter Property="OverridesDefaultStyle" Value="True" />
    <Setter Property="IsTabStop" Value="False" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Thumb">
          <Border x:Name="bar" Width="4" CornerRadius="2" Background="#2EFFFFFF" HorizontalAlignment="Center" SnapsToDevicePixels="True" />
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="bar" Property="Width" Value="6" />
              <Setter TargetName="bar" Property="CornerRadius" Value="3" />
              <Setter TargetName="bar" Property="Background" Value="#58FFFFFF" />
            </Trigger>
            <Trigger Property="IsDragging" Value="True">
              <Setter TargetName="bar" Property="Width" Value="6" />
              <Setter TargetName="bar" Property="CornerRadius" Value="3" />
              <Setter TargetName="bar" Property="Background" Value="#7AFFFFFF" />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key="StageScrollThumbH" TargetType="Thumb">
    <Setter Property="OverridesDefaultStyle" Value="True" />
    <Setter Property="IsTabStop" Value="False" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Thumb">
          <Border x:Name="bar" Height="4" CornerRadius="2" Background="#2EFFFFFF" VerticalAlignment="Center" SnapsToDevicePixels="True" />
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="bar" Property="Height" Value="6" />
              <Setter TargetName="bar" Property="CornerRadius" Value="3" />
              <Setter TargetName="bar" Property="Background" Value="#58FFFFFF" />
            </Trigger>
            <Trigger Property="IsDragging" Value="True">
              <Setter TargetName="bar" Property="Height" Value="6" />
              <Setter TargetName="bar" Property="CornerRadius" Value="3" />
              <Setter TargetName="bar" Property="Background" Value="#7AFFFFFF" />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key="StageScrollPageBtn" TargetType="RepeatButton">
    <Setter Property="OverridesDefaultStyle" Value="True" />
    <Setter Property="IsTabStop" Value="False" />
    <Setter Property="Focusable" Value="False" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="RepeatButton">
          <Border Background="Transparent" />
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType="ScrollBar">
    <Setter Property="OverridesDefaultStyle" Value="True" />
    <Setter Property="Background" Value="Transparent" />
    <Setter Property="Width" Value="10" />
    <Setter Property="MinWidth" Value="10" />
    <Setter Property="Margin" Value="0,4,2,4" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ScrollBar">
          <Track x:Name="PART_Track" IsDirectionReversed="True" Focusable="False">
            <Track.DecreaseRepeatButton>
              <RepeatButton Command="ScrollBar.PageUpCommand" Style="{StaticResource StageScrollPageBtn}" />
            </Track.DecreaseRepeatButton>
            <Track.Thumb>
              <Thumb Style="{StaticResource StageScrollThumb}" />
            </Track.Thumb>
            <Track.IncreaseRepeatButton>
              <RepeatButton Command="ScrollBar.PageDownCommand" Style="{StaticResource StageScrollPageBtn}" />
            </Track.IncreaseRepeatButton>
          </Track>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
    <Style.Triggers>
      <Trigger Property="Orientation" Value="Horizontal">
        <Setter Property="Width" Value="Auto" />
        <Setter Property="MinWidth" Value="0" />
        <Setter Property="Height" Value="10" />
        <Setter Property="MinHeight" Value="10" />
        <Setter Property="Margin" Value="4,0,4,2" />
        <Setter Property="Template">
          <Setter.Value>
            <ControlTemplate TargetType="ScrollBar">
              <Track x:Name="PART_Track" IsDirectionReversed="False" Focusable="False">
                <Track.DecreaseRepeatButton>
                  <RepeatButton Command="ScrollBar.PageLeftCommand" Style="{StaticResource StageScrollPageBtn}" />
                </Track.DecreaseRepeatButton>
                <Track.Thumb>
                  <Thumb Style="{StaticResource StageScrollThumbH}" />
                </Track.Thumb>
                <Track.IncreaseRepeatButton>
                  <RepeatButton Command="ScrollBar.PageRightCommand" Style="{StaticResource StageScrollPageBtn}" />
                </Track.IncreaseRepeatButton>
              </Track>
            </ControlTemplate>
          </Setter.Value>
        </Setter>
      </Trigger>
    </Style.Triggers>
  </Style>

  <Style TargetType="ScrollViewer">
    <Setter Property="OverridesDefaultStyle" Value="True" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ScrollViewer">
          <Grid Background="{TemplateBinding Background}">
            <Grid.ColumnDefinitions>
              <ColumnDefinition Width="*" />
              <ColumnDefinition Width="Auto" />
            </Grid.ColumnDefinitions>
            <Grid.RowDefinitions>
              <RowDefinition Height="*" />
              <RowDefinition Height="Auto" />
            </Grid.RowDefinitions>
            <ScrollContentPresenter x:Name="PART_ScrollContentPresenter"
                                    Grid.Column="0" Grid.Row="0"
                                    Margin="{TemplateBinding Padding}"
                                    CanContentScroll="{TemplateBinding CanContentScroll}"
                                    Content="{TemplateBinding Content}"
                                    ContentTemplate="{TemplateBinding ContentTemplate}" />
            <ScrollBar x:Name="PART_VerticalScrollBar"
                       Grid.Column="1" Grid.Row="0"
                       Orientation="Vertical"
                       Value="{TemplateBinding VerticalOffset}"
                       Maximum="{TemplateBinding ScrollableHeight}"
                       ViewportSize="{TemplateBinding ViewportHeight}"
                       Visibility="{TemplateBinding ComputedVerticalScrollBarVisibility}" />
            <ScrollBar x:Name="PART_HorizontalScrollBar"
                       Grid.Column="0" Grid.Row="1"
                       Orientation="Horizontal"
                       Value="{TemplateBinding HorizontalOffset}"
                       Maximum="{TemplateBinding ScrollableWidth}"
                       ViewportSize="{TemplateBinding ViewportWidth}"
                       Visibility="{TemplateBinding ComputedHorizontalScrollBarVisibility}" />
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- ComboBox + dark glass dropdown + ComboBoxItem -->
  <Style TargetType="ComboBoxItem">
    <Setter Property="Foreground" Value="#F7F7FA" />
    <Setter Property="Background" Value="Transparent" />
    <Setter Property="Padding" Value="10,7,10,7" />
    <Setter Property="Margin" Value="0,1,0,1" />
    <Setter Property="Cursor" Value="Hand" />
    <Setter Property="FocusVisualStyle" Value="{x:Null}" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ComboBoxItem">
          <Border x:Name="bd"
                  Background="{TemplateBinding Background}"
                  BorderBrush="Transparent"
                  BorderThickness="1"
                  CornerRadius="8"
                  Padding="{TemplateBinding Padding}"
                  SnapsToDevicePixels="True">
            <ContentPresenter VerticalAlignment="Center" />
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsHighlighted" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#18FFFFFF" />
            </Trigger>
            <Trigger Property="IsSelected" Value="True">
              <Setter TargetName="bd" Property="Background" Value="{DynamicResource StageAccentSoft}" />
              <Setter TargetName="bd" Property="BorderBrush" Value="{DynamicResource StageAccentEdge}" />
              <Setter Property="FontWeight" Value="SemiBold" />
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter Property="Opacity" Value="0.4" />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key="StageComboToggle" TargetType="ToggleButton">
    <Setter Property="OverridesDefaultStyle" Value="True" />
    <Setter Property="IsTabStop" Value="False" />
    <Setter Property="Focusable" Value="False" />
    <Setter Property="ClickMode" Value="Press" />
    <Setter Property="Cursor" Value="Hand" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ToggleButton">
          <Border x:Name="bd"
                  Background="#10FFFFFF"
                  BorderBrush="#1CFFFFFF"
                  BorderThickness="1"
                  CornerRadius="10"
                  SnapsToDevicePixels="True">
            <Path x:Name="arrow"
                  Data="M 0,0 L 4.5,4.5 L 9,0"
                  Stroke="#B9B9C4"
                  StrokeThickness="1.5"
                  StrokeStartLineCap="Round"
                  StrokeEndLineCap="Round"
                  StrokeLineJoin="Round"
                  HorizontalAlignment="Right"
                  VerticalAlignment="Center"
                  Margin="0,1,12,0" />
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#1AFFFFFF" />
              <Setter TargetName="bd" Property="BorderBrush" Value="#2DFFFFFF" />
              <Setter TargetName="arrow" Property="Stroke" Value="#F7F7FA" />
            </Trigger>
            <Trigger Property="IsPressed" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#0CFFFFFF" />
            </Trigger>
            <Trigger Property="IsChecked" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#16FFFFFF" />
              <Setter TargetName="bd" Property="BorderBrush" Value="{DynamicResource StageAccent}" />
              <Setter TargetName="arrow" Property="Stroke" Value="#F7F7FA" />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType="ComboBox">
    <Setter Property="Foreground" Value="#F7F7FA" />
    <Setter Property="Background" Value="Transparent" />
    <Setter Property="MinHeight" Value="36" />
    <Setter Property="MaxDropDownHeight" Value="280" />
    <Setter Property="ScrollViewer.HorizontalScrollBarVisibility" Value="Disabled" />
    <Setter Property="ScrollViewer.VerticalScrollBarVisibility" Value="Auto" />
    <Setter Property="FocusVisualStyle" Value="{StaticResource StageFocusVisual}" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ComboBox">
          <Grid x:Name="root">
            <ToggleButton x:Name="ToggleButton"
                          Style="{StaticResource StageComboToggle}"
                          IsChecked="{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}" />
            <ContentPresenter x:Name="ContentSite"
                              IsHitTestVisible="False"
                              Content="{TemplateBinding SelectionBoxItem}"
                              ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}"
                              ContentTemplateSelector="{TemplateBinding ItemTemplateSelector}"
                              Margin="12,7,32,7"
                              VerticalAlignment="Center"
                              HorizontalAlignment="Left">
              <ContentPresenter.Resources>
                <Style TargetType="TextBlock">
                  <Setter Property="TextTrimming" Value="CharacterEllipsis" />
                </Style>
              </ContentPresenter.Resources>
            </ContentPresenter>
            <Popup x:Name="PART_Popup"
                   Placement="Bottom"
                   VerticalOffset="4"
                   IsOpen="{TemplateBinding IsDropDownOpen}"
                   AllowsTransparency="True"
                   Focusable="False"
                   PopupAnimation="Fade">
              <Grid MinWidth="{TemplateBinding ActualWidth}" MaxHeight="{TemplateBinding MaxDropDownHeight}" SnapsToDevicePixels="True">
                <Border Background="#181822"
                        BorderBrush="#24FFFFFF"
                        BorderThickness="1"
                        CornerRadius="12"
                        Padding="4"
                        Margin="0,0,6,8">
                  <Border.Effect>
                    <DropShadowEffect BlurRadius="18" ShadowDepth="6" Opacity="0.55" Color="#000000" />
                  </Border.Effect>
                  <ScrollViewer CanContentScroll="True" VerticalScrollBarVisibility="Auto" HorizontalScrollBarVisibility="Disabled">
                    <ItemsPresenter KeyboardNavigation.DirectionalNavigation="Contained" />
                  </ScrollViewer>
                </Border>
              </Grid>
            </Popup>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsEnabled" Value="False">
              <Setter TargetName="root" Property="Opacity" Value="0.4" />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- TextBox -->
  <Style TargetType="TextBox">
    <Setter Property="Foreground" Value="#F7F7FA" />
    <Setter Property="Background" Value="#0DFFFFFF" />
    <Setter Property="BorderBrush" Value="#1CFFFFFF" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CaretBrush" Value="#F7F7FA" />
    <Setter Property="SelectionBrush" Value="{DynamicResource StageAccent}" />
    <Setter Property="SelectionOpacity" Value="0.35" />
    <Setter Property="Padding" Value="11,7,11,7" />
    <Setter Property="MinHeight" Value="36" />
    <Setter Property="VerticalContentAlignment" Value="Center" />
    <Setter Property="FocusVisualStyle" Value="{x:Null}" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="TextBox">
          <Border x:Name="bd"
                  Background="{TemplateBinding Background}"
                  BorderBrush="{TemplateBinding BorderBrush}"
                  BorderThickness="{TemplateBinding BorderThickness}"
                  CornerRadius="10"
                  Padding="{TemplateBinding Padding}"
                  SnapsToDevicePixels="True">
            <ScrollViewer x:Name="PART_ContentHost"
                          VerticalAlignment="{TemplateBinding VerticalContentAlignment}"
                          HorizontalScrollBarVisibility="Hidden"
                          VerticalScrollBarVisibility="Auto" />
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsReadOnly" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#08FFFFFF" />
              <Setter TargetName="bd" Property="BorderBrush" Value="#14FFFFFF" />
              <Setter Property="Foreground" Value="#B9B9C4" />
            </Trigger>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#13FFFFFF" />
              <Setter TargetName="bd" Property="BorderBrush" Value="#2DFFFFFF" />
            </Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#14FFFFFF" />
              <Setter TargetName="bd" Property="BorderBrush" Value="{DynamicResource StageAccent}" />
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter TargetName="bd" Property="Opacity" Value="0.4" />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- PasswordBox -->
  <Style TargetType="PasswordBox">
    <Setter Property="Foreground" Value="#F7F7FA" />
    <Setter Property="Background" Value="#0DFFFFFF" />
    <Setter Property="BorderBrush" Value="#1CFFFFFF" />
    <Setter Property="BorderThickness" Value="1" />
    <Setter Property="CaretBrush" Value="#F7F7FA" />
    <Setter Property="SelectionBrush" Value="{DynamicResource StageAccent}" />
    <Setter Property="SelectionOpacity" Value="0.35" />
    <Setter Property="Padding" Value="11,7,11,7" />
    <Setter Property="MinHeight" Value="36" />
    <Setter Property="VerticalContentAlignment" Value="Center" />
    <Setter Property="FocusVisualStyle" Value="{x:Null}" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="PasswordBox">
          <Border x:Name="bd"
                  Background="{TemplateBinding Background}"
                  BorderBrush="{TemplateBinding BorderBrush}"
                  BorderThickness="{TemplateBinding BorderThickness}"
                  CornerRadius="10"
                  Padding="{TemplateBinding Padding}"
                  SnapsToDevicePixels="True">
            <ScrollViewer x:Name="PART_ContentHost"
                          VerticalAlignment="{TemplateBinding VerticalContentAlignment}"
                          HorizontalScrollBarVisibility="Hidden"
                          VerticalScrollBarVisibility="Hidden" />
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#13FFFFFF" />
              <Setter TargetName="bd" Property="BorderBrush" Value="#2DFFFFFF" />
            </Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True">
              <Setter TargetName="bd" Property="Background" Value="#14FFFFFF" />
              <Setter TargetName="bd" Property="BorderBrush" Value="{DynamicResource StageAccent}" />
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter TargetName="bd" Property="Opacity" Value="0.4" />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- ToolTip -->
  <Style TargetType="ToolTip">
    <Setter Property="OverridesDefaultStyle" Value="True" />
    <Setter Property="HasDropShadow" Value="False" />
    <Setter Property="Foreground" Value="#F7F7FA" />
    <Setter Property="FontSize" Value="12" />
    <Setter Property="MaxWidth" Value="320" />
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ToolTip">
          <Border Background="#1A1A24"
                  BorderBrush="#24FFFFFF"
                  BorderThickness="1"
                  CornerRadius="10"
                  Padding="10,7,10,7"
                  Margin="4,4,8,8"
                  SnapsToDevicePixels="True">
            <Border.Effect>
              <DropShadowEffect BlurRadius="14" ShadowDepth="4" Opacity="0.5" Color="#000000" />
            </Border.Effect>
            <ContentPresenter>
              <ContentPresenter.Resources>
                <Style TargetType="TextBlock">
                  <Setter Property="TextWrapping" Value="Wrap" />
                  <Setter Property="Foreground" Value="#F7F7FA" />
                </Style>
              </ContentPresenter.Resources>
            </ContentPresenter>
          </Border>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

</ResourceDictionary>
""";
}
