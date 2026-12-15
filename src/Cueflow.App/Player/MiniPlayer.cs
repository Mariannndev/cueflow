using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using System.Windows.Threading;
using Cueflow.Core;

namespace Cueflow.Player;

internal sealed class MiniPlayer : Window
{
    private const double CardWidth = 368;
    private const double CardHeight = 250;
    private const double CardRadius = 22;
    private const double PadLeft = 28;
    private const double PadRight = 28;
    private const double PadTop = 24;
    private const double PadBottom = 44;

    private const double HeaderButtonSize = 26;
    private const double SideCoverSize = 70;
    private const double SideCoverRadius = 10;
    private const double MainCoverSize = 88;
    private const double MainCoverRadius = 12;
    private const double MainCoverBorder = 2;

    private const double VolumePillWidth = 40;
    private const double VolumePillHeight = 124;
    private const double VolumePopupPadH = 24;
    private const double VolumePopupPadTop = 20;
    private const double VolumePopupPadBottom = 30;

    private const string PinGlyph = "\uE718";
    private const string MinimizeGlyph = "\uE921";
    private const string CloseGlyph = "\uE8BB";
    private const string UnpinGlyph = "\uE77A";

    private static readonly Color DefaultSurfaceColor = Color.FromArgb(0xEB, 16, 17, 24);
    private static readonly Color TextPrimaryColor = Color.FromRgb(0xF7, 0xF7, 0xFA);
    private static readonly Color TextSecondaryColor = Color.FromRgb(0xA6, 0xA8, 0xB6);
    private static readonly Color IconColor = Color.FromRgb(0xD8, 0xDA, 0xE4);
    private static readonly Color DarkIconColor = Color.FromRgb(0x11, 0x11, 0x16);
    private static readonly Color DefaultAccentColor = Color.FromRgb(0xCF, 0xD2, 0xDC);
    private static readonly Color DefaultSourceColor = Color.FromRgb(0x8A, 0x8A, 0x96);

    private static readonly Brush TextPrimaryBrush = Freeze(new SolidColorBrush(TextPrimaryColor));
    private static readonly Brush TextSecondaryBrush = Freeze(new SolidColorBrush(TextSecondaryColor));
    private static readonly Brush IconBrush = Freeze(new SolidColorBrush(IconColor));
    private static readonly Brush DarkIconBrush = Freeze(new SolidColorBrush(DarkIconColor));
    private static readonly Brush VolumeFillBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xDC, 0xDC, 0xE4)));
    private static readonly Brush TrackBgBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x36, 255, 255, 255)));
    private static readonly Brush DividerBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x1C, 255, 255, 255)));
    private static readonly Brush LyricRimBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x28, 255, 255, 255)));
    private static readonly Brush CoverFallbackBg = Freeze(new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x2C)));
    private static readonly Brush SideCoverRimBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x24, 255, 255, 255)));
    private static readonly Brush SideCoverHoverRimBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x58, 255, 255, 255)));
    private static readonly Brush HoverOverlayBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x20, 255, 255, 255)));
    private static readonly Brush PressedOverlayBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)));
    private static readonly Brush AccentHoverOverlayBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x24, 255, 255, 255)));
    private static readonly Brush AccentPressedOverlayBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x22, 0, 0, 0)));
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    // Platform logo geometries (24x24 viewBox, copied from Stage/web/index.html).
    private static readonly Dictionary<string, (Geometry Geometry, bool Stroked)> PlatformLogos = new(StringComparer.Ordinal)
    {
        ["spotify"] = (Freeze(Geometry.Parse("M12 0C5.4 0 0 5.4 0 12s5.4 12 12 12 12-5.4 12-12S18.66 0 12 0zm5.521 17.34c-.24.359-.66.48-1.021.24-2.82-1.74-6.36-2.101-10.561-1.141-.418.122-.779-.179-.899-.539-.12-.421.18-.78.54-.9 4.56-1.021 8.52-.6 11.64 1.32.42.18.479.659.301 1.02zm1.44-3.3c-.301.42-.841.6-1.262.3-3.239-1.98-8.159-2.58-11.939-1.38-.479.12-1.02-.12-1.14-.6-.12-.48.12-1.021.6-1.141C9.6 9.9 15 10.561 18.72 12.84c.361.181.54.78.241 1.2zm.12-3.36C15.24 8.4 8.82 8.16 5.16 9.301c-.6.179-1.2-.181-1.38-.721-.18-.601.18-1.2.72-1.381 4.26-1.26 11.28-1.02 15.721 1.621.539.3.719 1.02.419 1.56-.299.421-1.02.599-1.559.3z")), false),
        ["ytmusic"] = (Freeze(Geometry.Parse("M12 0C5.376 0 0 5.376 0 12s5.376 12 12 12 12-5.376 12-12S18.624 0 12 0zm0 19.104c-3.924 0-7.104-3.18-7.104-7.104S8.076 4.896 12 4.896s7.104 3.18 7.104 7.104-3.18 7.104-7.104 7.104zm0-13.332c-3.432 0-6.228 2.796-6.228 6.228S8.568 18.228 12 18.228s6.228-2.796 6.228-6.228S15.432 5.772 12 5.772zM9.684 15.54V8.46L15.816 12l-6.132 3.54z")), false),
        ["soundcloud"] = (Freeze(Geometry.Parse("M23.999 14.165c-.052 1.796-1.612 3.169-3.4 3.169h-8.18a.68.68 0 0 1-.675-.683V7.862a.747.747 0 0 1 .452-.724s.75-.513 2.333-.513a5.364 5.364 0 0 1 2.763.755 5.433 5.433 0 0 1 2.57 3.54c.282-.08.574-.121.868-.12.884 0 1.73.358 2.347.992s.948 1.49.922 2.373ZM10.721 8.421c.247 2.98.427 5.697 0 8.672a.264.264 0 0 1-.53 0c-.395-2.946-.22-5.718 0-8.672a.264.264 0 0 1 .53 0ZM9.072 9.448c.285 2.659.37 4.986-.006 7.655a.277.277 0 0 1-.55 0c-.331-2.63-.256-5.02 0-7.655a.277.277 0 0 1 .556 0Zm-1.663-.257c.27 2.726.39 5.171 0 7.904a.266.266 0 0 1-.532 0c-.38-2.69-.257-5.21 0-7.904a.266.266 0 0 1 .532 0Zm-1.647.77a26.108 26.108 0 0 1-.008 7.147.272.272 0 0 1-.542 0 27.955 27.955 0 0 1 0-7.147.275.275 0 0 1 .55 0Zm-1.67 1.769c.421 1.865.228 3.5-.029 5.388a.257.257 0 0 1-.514 0c-.21-1.858-.398-3.549 0-5.389a.272.272 0 0 1 .543 0Zm-1.655-.273c.388 1.897.26 3.508-.01 5.412-.026.28-.514.283-.54 0-.244-1.878-.347-3.54-.01-5.412a.283.283 0 0 1 .56 0Zm-1.668.911c.4 1.268.257 2.292-.026 3.572a.257.257 0 0 1-.514 0c-.241-1.262-.354-2.312-.023-3.572a.283.283 0 0 1 .563 0Z")), false),
        ["applemusic"] = (Freeze(Geometry.Parse("M23.994 6.124a9.23 9.23 0 00-.24-2.19c-.317-1.31-1.062-2.31-2.18-3.043a5.022 5.022 0 00-1.877-.726 10.496 10.496 0 00-1.564-.15c-.04-.003-.083-.01-.124-.013H5.986c-.152.01-.303.017-.455.026-.747.043-1.49.123-2.193.4-1.336.53-2.3 1.452-2.865 2.78-.192.448-.292.925-.363 1.408-.056.392-.088.785-.1 1.18 0 .032-.007.062-.01.093v12.223c.01.14.017.283.027.424.05.815.154 1.624.497 2.373.65 1.42 1.738 2.353 3.234 2.801.42.127.856.187 1.293.228.555.053 1.11.06 1.667.06h11.03a12.5 12.5 0 001.57-.1c.822-.106 1.596-.35 2.295-.81a5.046 5.046 0 001.88-2.207c.186-.42.293-.87.37-1.324.113-.675.138-1.358.137-2.04-.002-3.8 0-7.595-.003-11.393zm-6.423 3.99v5.712c0 .417-.058.827-.244 1.206-.29.59-.76.962-1.388 1.14-.35.1-.706.157-1.07.173-.95.045-1.773-.6-1.943-1.536a1.88 1.88 0 011.038-2.022c.323-.16.67-.25 1.018-.324.378-.082.758-.153 1.134-.24.274-.063.457-.23.51-.516a.904.904 0 00.02-.193c0-1.815 0-3.63-.002-5.443a.725.725 0 00-.026-.185c-.04-.15-.15-.243-.304-.234-.16.01-.318.035-.475.066-.76.15-1.52.303-2.28.456l-2.325.47-1.374.278c-.016.003-.032.01-.048.013-.277.077-.377.203-.39.49-.002.042 0 .086 0 .13-.002 2.602 0 5.204-.003 7.805 0 .42-.047.836-.215 1.227-.278.64-.77 1.04-1.434 1.233-.35.1-.71.16-1.075.172-.96.036-1.755-.6-1.92-1.544-.14-.812.23-1.685 1.154-2.075.357-.15.73-.232 1.108-.31.287-.06.575-.116.86-.177.383-.083.583-.323.6-.714v-.15c0-2.96 0-5.922.002-8.882 0-.123.013-.25.042-.37.07-.285.273-.448.546-.518.255-.066.515-.112.774-.165.733-.15 1.466-.296 2.2-.444l2.27-.46c.67-.134 1.34-.27 2.01-.403.22-.043.442-.088.663-.106.31-.025.523.17.554.482.008.073.012.148.012.223.002 1.91.002 3.822 0 5.732z")), false),
        ["amazon"] = (Freeze(Geometry.Parse("M.045 18.02c.072-.116.187-.124.348-.022 3.636 2.11 7.594 3.166 11.87 3.166 2.852 0 5.668-.533 8.447-1.595l.315-.14c.138-.06.234-.1.293-.13.226-.088.39-.046.525.13.12.174.09.336-.12.48-.256.19-.6.41-1.006.654-1.244.743-2.64 1.316-4.185 1.726a17.617 17.617 0 01-10.951-.577 17.88 17.88 0 01-5.43-3.35c-.1-.074-.151-.15-.151-.22 0-.047.021-.09.051-.13zm6.565-6.218c0-1.005.247-1.863.743-2.577.495-.71 1.17-1.25 2.04-1.615.796-.335 1.756-.575 2.912-.72.39-.046 1.033-.103 1.92-.174v-.37c0-.93-.105-1.558-.3-1.875-.302-.43-.78-.65-1.44-.65h-.182c-.48.046-.896.196-1.246.46-.35.27-.575.63-.675 1.096-.06.3-.206.465-.435.51l-2.52-.315c-.248-.06-.372-.18-.372-.39 0-.046.007-.09.022-.15.247-1.29.855-2.25 1.82-2.88.976-.616 2.1-.975 3.39-1.05h.54c1.65 0 2.957.434 3.888 1.29.135.15.27.3.405.48.12.165.224.314.283.45.075.134.15.33.195.57.06.254.105.42.135.51.03.104.062.3.076.615.01.313.02.493.02.553v5.28c0 .376.06.72.165 1.036.105.313.21.54.315.674l.51.674c.09.136.136.256.136.36 0 .12-.06.226-.18.314-1.2 1.05-1.86 1.62-1.963 1.71-.165.135-.375.15-.63.045a6.062 6.062 0 01-.526-.496l-.31-.347a9.391 9.391 0 01-.317-.42l-.3-.435c-.81.886-1.603 1.44-2.4 1.665-.494.15-1.093.227-1.83.227-1.11 0-2.04-.343-2.76-1.034-.72-.69-1.08-1.665-1.08-2.94l-.05-.076zm3.753-.438c0 .566.14 1.02.425 1.364.285.34.675.512 1.155.512.045 0 .106-.007.195-.02.09-.016.134-.023.166-.023.614-.16 1.08-.553 1.424-1.178.165-.28.285-.58.36-.91.09-.32.12-.59.135-.8.015-.195.015-.54.015-1.005v-.54c-.84 0-1.484.06-1.92.18-1.275.36-1.92 1.17-1.92 2.43l-.035-.02zm9.162 7.027c.03-.06.075-.11.132-.17.362-.243.714-.41 1.05-.5a8.094 8.094 0 011.612-.24c.14-.012.28 0 .41.03.65.06 1.05.168 1.172.33.063.09.099.228.099.39v.15c0 .51-.149 1.11-.424 1.8-.278.69-.664 1.248-1.156 1.68-.073.06-.14.09-.197.09-.03 0-.06 0-.09-.012-.09-.044-.107-.12-.064-.24.54-1.26.806-2.143.806-2.64 0-.15-.03-.27-.087-.344-.145-.166-.55-.257-1.224-.257-.243 0-.533.016-.87.046-.363.045-.7.09-1 .135-.09 0-.148-.014-.18-.044-.03-.03-.036-.047-.02-.077 0-.017.006-.03.02-.063v-.06z")), false),
        ["deezer"] = (Freeze(Geometry.Parse("M.693 10.024c.381 0 .693-1.256.693-2.807 0-1.55-.312-2.807-.693-2.807C.312 4.41 0 5.666 0 7.217s.312 2.808.693 2.808ZM21.038 1.56c-.364 0-.684.805-.91 2.096C19.765 1.446 19.184 0 18.526 0c-.78 0-1.464 2.036-1.784 5-.312-2.158-.788-3.536-1.325-3.536-.745 0-1.386 2.704-1.62 6.472-.442-1.932-1.083-3.145-1.793-3.145s-1.35 1.213-1.793 3.145c-.242-3.76-.874-6.463-1.628-6.463-.537 0-1.013 1.378-1.325 3.535C6.938 2.036 6.262 0 5.474 0c-.658 0-1.247 1.447-1.602 3.665-.217-1.291-.546-2.105-.91-2.105-.675 0-1.221 2.807-1.221 6.272 0 3.466.546 6.273 1.221 6.273.277 0 .537-.476.736-1.273.32 2.928.996 4.938 1.776 4.938.606 0 1.143-1.204 1.507-3.11.251 3.622.875 6.195 1.602 6.195.46 0 .875-1.023 1.187-2.677C10.142 21.6 11 24 12.004 24c1.005 0 1.863-2.4 2.235-5.822.312 1.654.727 2.677 1.186 2.677.728 0 1.352-2.573 1.603-6.195.364 1.906.9 3.11 1.507 3.11.78 0 1.455-2.01 1.775-4.938.208.797.46 1.273.737 1.273.675 0 1.22-2.807 1.22-6.273-.008-3.457-.553-6.272-1.23-6.272ZM23.307 10.024c.381 0 .693-1.256.693-2.807 0-1.55-.312-2.807-.693-2.807-.381 0-.693 1.256-.693 2.807s.312 2.808.693 2.808Z")), false),
        ["local"] = (Freeze(Geometry.Parse("M5 8.5a1 1 0 0 1 1-1h3.5l1.5 2h7a1 1 0 0 1 1 1V16a1 1 0 0 1-1 1H6a1 1 0 0 1-1-1z")), true),
    };

    private readonly SolidColorBrush _accentBrush = new(DefaultAccentColor);
    private readonly DispatcherTimer _progressTimer;
    private readonly DispatcherTimer _volumeCloseTimer;

    private readonly Grid _barRoot;
    private readonly Border _cardBackground;

    private readonly Image _mascotImage;
    private readonly Button _pinButton;
    private readonly Button _minimizeButton;
    private readonly Button _closeButton;
    private readonly TextBlock _pinGlyph;

    private readonly Button _prevCoverButton;
    private readonly Image _prevCoverImage;
    private readonly UIElement _prevCoverPlaceholder;
    private readonly Border _coverFrame;
    private readonly Image _coverImage;
    private readonly UIElement _coverPlaceholder;
    private readonly Button _nextCoverButton;
    private readonly Image _nextCoverImage;
    private readonly UIElement _nextCoverPlaceholder;

    private readonly TextBlock _titleText;
    private readonly TextBlock _artistText;

    private readonly Button _sourceButton;
    private readonly Viewbox _sourceLogoViewbox;
    private readonly System.Windows.Shapes.Path _sourceLogoPath;
    private readonly Ellipse _sourceDot;
    private readonly TextBlock _sourceNameText;

    private readonly Button _prevButton;
    private readonly Button _playPauseButton;
    private readonly UIElement _playIcon;
    private readonly UIElement _pauseIcon;
    private readonly Button _nextButton;

    private readonly Button _heartButton;
    private readonly System.Windows.Shapes.Path _heartPath;

    private readonly Button _volumeButton;
    private readonly UIElement _volumeIcon;
    private readonly UIElement _muteIcon;
    private readonly Popup _volumePopup;
    private readonly Grid _volumePopupRoot;
    private readonly Border _volumeBackground;
    private readonly Slider _volumeSlider;
    private readonly Border _volumeTrackFill;
    private readonly Border _volumeThumb;
    private readonly Grid _volumeTrackArea;

    private readonly Button _stageButton;

    private readonly TextBlock _elapsedTimeText;
    private readonly TextBlock _totalTimeText;
    private readonly Grid _seekHost;
    private readonly Slider _seekSlider;
    private readonly Grid _seekTrackArea;
    private readonly Border _seekTrackFill;
    private readonly Border _seekThumb;

    private readonly Grid _lyricHost;
    private readonly Border _lyricBackground;
    private readonly TextBlock _lyricText;

    private Theme? _brandTheme;

    private bool _trackInitialized;
    private string _rawTitle = "";
    private string _artistValue = "";
    private ImageSource? _coverSource;

    private bool _neighboursInitialized;
    private ImageSource? _prevCoverSource;
    private ImageSource? _nextCoverSource;

    private bool _sourceInitialized;
    private string _sourceName = "";
    private Color _sourceColor;
    private string _sourcePlatformId = "";

    private bool _accentInitialized;
    private Color _accentColor = DefaultAccentColor;

    private bool _stateInitialized;
    private bool _playing;
    private TimeSpan _statePosition;
    private TimeSpan _stateDuration;
    private long _stateTimestamp;
    private int _shownElapsedSeconds = -1;
    private int _shownTotalSeconds = -1;

    private bool _likedInitialized;
    private bool? _liked;

    private bool _volumeInitialized;
    private double? _volume;
    private bool _updatingVolume;
    private bool _volumeDragging;
    private bool _volumePinned;

    private bool _seekDragging;
    private bool _seekHovered;
    private bool _thumbVisible;
    private double _seekPreviewFraction;
    private bool _updatingSeek;

    private bool _lyricInitialized;
    private string _lyricValue = "";

    private bool _topmostInitialized;
    private bool _topmostMode;

    public MiniPlayer()
    {
        Title = "Cueflow";
        Core.AppIcon.Attach(this);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = true;
        Background = Brushes.Transparent;
        Foreground = TextPrimaryBrush;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 13;
        Width = CardWidth + PadLeft + PadRight;
        Height = CardHeight + PadTop + PadBottom;
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);

        var dispatcher = Dispatcher.CurrentDispatcher;
        _progressTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) => UpdateProgressVisual(), dispatcher);
        _progressTimer.Stop();
        _volumeCloseTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(600), DispatcherPriority.Normal, (_, _) => CloseVolumeIfUnpinned(), dispatcher);
        _volumeCloseTimer.Stop();

        // ---------- 1. Header row (mascot + "Cueflow" | heart, volume, stage, pin) ----------
        _mascotImage = new Image
        {
            Height = 22,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        RenderOptions.SetBitmapScalingMode(_mascotImage, BitmapScalingMode.HighQuality);

        var brandLabel = new TextBlock
        {
            Text = "Cueflow",
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            Foreground = TextPrimaryBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(7, 0, 0, 0.5),
            IsHitTestVisible = false,
        };

        var brandStack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
        };
        brandStack.Children.Add(_mascotImage);
        brandStack.Children.Add(brandLabel);

        // Heart (like) button.
        _heartPath = new System.Windows.Shapes.Path
        {
            Data = Freeze(Geometry.Parse("M12,20.3 C12,20.3 4,15.1 4,9.4 C4,6.7 6.1,4.7 8.6,4.7 C10.1,4.7 11.4,5.5 12,6.7 C12.6,5.5 13.9,4.7 15.4,4.7 C17.9,4.7 20,6.7 20,9.4 C20,15.1 12,20.3 12,20.3 Z")),
            StrokeThickness = 1.9,
            StrokeLineJoin = PenLineJoin.Round,
            Fill = Brushes.Transparent,
        };
        _heartPath.SetBinding(Shape.StrokeProperty, BindButtonForeground());
        _heartButton = CreateCircleButton(HeaderButtonSize, content: WrapViewbox(_heartPath, 14));
        _heartButton.Margin = new Thickness(0, 0, 3, 0);
        _heartButton.Click += (_, _) =>
        {
            if (_liked is bool cur)
                LikeChanged?.Invoke(!cur);
        };

        // Volume button + glass popup with vertical slider.
        _volumeIcon = CreateVolumeIcon(15, muted: false);
        _muteIcon = CreateVolumeIcon(15, muted: true);
        _muteIcon.Visibility = Visibility.Collapsed;
        var volHost = new Grid();
        volHost.Children.Add(_volumeIcon);
        volHost.Children.Add(_muteIcon);
        _volumeButton = CreateCircleButton(HeaderButtonSize, content: volHost);
        _volumeButton.Margin = new Thickness(0, 0, 3, 0);
        _volumeButton.MouseEnter += (_, _) => OpenVolumeOnHover();
        _volumeButton.MouseLeave += (_, _) => ScheduleVolumeClose();
        _volumeButton.MouseWheel += OnVolumeMouseWheel;
        _volumeButton.Click += OnVolumeButtonClick;

        (_volumePopup, _volumePopupRoot, _volumeBackground, _volumeSlider, _volumeTrackArea, _volumeTrackFill, _volumeThumb) = BuildVolumePopup();

        // Stage button.
        _stageButton = CreateCircleButton(HeaderButtonSize, content: CreateStageIcon(13.5));
        _stageButton.Margin = new Thickness(0, 0, 3, 0);
        _stageButton.Click += (_, _) => StageRequested?.Invoke();

        // Pin (always on top) button using Segoe Fluent Icons.
        _pinGlyph = new TextBlock
        {
            FontFamily = IconFont,
            FontSize = 12.5,
            Text = PinGlyph,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        _pinGlyph.SetBinding(TextBlock.ForegroundProperty, BindButtonForeground());
        _pinButton = CreateCircleButton(HeaderButtonSize, content: _pinGlyph);
        _pinButton.Click += (_, _) =>
        {
            bool next = !_topmostMode;
            SetTopmostMode(next);
            PinChanged?.Invoke(next);
        };

        var headerActions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        headerActions.Children.Add(_heartButton);
        headerActions.Children.Add(_volumeButton);
        headerActions.Children.Add(_stageButton);
        headerActions.Children.Add(_pinButton);
        var minimizeGlyph = new TextBlock
        {
            FontFamily = IconFont,
            FontSize = 11,
            Text = MinimizeGlyph,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        minimizeGlyph.SetBinding(TextBlock.ForegroundProperty, BindButtonForeground());
        _minimizeButton = CreateCircleButton(HeaderButtonSize, content: minimizeGlyph);
        _minimizeButton.Click += (_, _) => WindowState = WindowState.Minimized; // back from its taskbar button
        _minimizeButton.Margin = new Thickness(0, 0, 3, 0);
        headerActions.Children.Add(_minimizeButton);
        var closeGlyph = new TextBlock
        {
            FontFamily = IconFont,
            FontSize = 11,
            Text = CloseGlyph,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        closeGlyph.SetBinding(TextBlock.ForegroundProperty, BindButtonForeground());
        _closeButton = CreateCircleButton(HeaderButtonSize, content: closeGlyph, hover: Color.FromRgb(0xE8, 0x3B, 0x4A));
        _closeButton.Click += (_, _) => ExitRequested?.Invoke();
        headerActions.Children.Add(_closeButton);

        var headerRow = new Grid { Height = HeaderButtonSize };
        headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        AddCol(headerRow, brandStack, 0);
        AddCol(headerRow, headerActions, 1);

        // ---------- 2. Cover carousel (previous, current, next) ----------
        (_prevCoverButton, _prevCoverImage, _prevCoverPlaceholder) = BuildSideCoverButton(HorizontalAlignment.Left);
        _prevCoverButton.Click += (_, _) => Previous?.Invoke();

        (_nextCoverButton, _nextCoverImage, _nextCoverPlaceholder) = BuildSideCoverButton(HorizontalAlignment.Right);
        _nextCoverButton.Click += (_, _) => Next?.Invoke();

        _coverImage = new Image
        {
            Stretch = Stretch.UniformToFill,
            Visibility = Visibility.Collapsed,
        };
        RenderOptions.SetBitmapScalingMode(_coverImage, BitmapScalingMode.HighQuality);
        _coverPlaceholder = CreateNoCoverArt(iconSize: 28);

        double innerSize = MainCoverSize - MainCoverBorder * 2;
        double innerRadius = MainCoverRadius - MainCoverBorder;
        var coverClip = new Grid
        {
            Width = innerSize,
            Height = innerSize,
            Clip = Freeze(new RectangleGeometry(new Rect(0, 0, innerSize, innerSize), innerRadius, innerRadius)),
        };
        coverClip.Children.Add(_coverPlaceholder);
        coverClip.Children.Add(_coverImage);

        var mainCoverShadow = new Border
        {
            Width = MainCoverSize,
            Height = MainCoverSize,
            CornerRadius = new CornerRadius(MainCoverRadius),
            Background = Freeze(new SolidColorBrush(Color.FromArgb(0xCC, 0, 0, 0))),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                Direction = 270,
                ShadowDepth = 4,
                BlurRadius = 18,
                Opacity = 0.55,
                RenderingBias = RenderingBias.Quality,
            },
        };
        Panel.SetZIndex(mainCoverShadow, 1);

        _coverFrame = new Border
        {
            Width = MainCoverSize,
            Height = MainCoverSize,
            CornerRadius = new CornerRadius(MainCoverRadius),
            BorderThickness = new Thickness(MainCoverBorder),
            BorderBrush = _accentBrush,
            Background = CoverFallbackBg,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = coverClip,
        };
        Panel.SetZIndex(_coverFrame, 2);

        var carouselRow = new Grid
        {
            Width = 208,
            Height = 90,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        carouselRow.Children.Add(_prevCoverButton);
        carouselRow.Children.Add(_nextCoverButton);
        carouselRow.Children.Add(mainCoverShadow);
        carouselRow.Children.Add(_coverFrame);

        // ---------- 3. Track metadata + Platform pill ----------
        _titleText = new TextBlock
        {
            FontSize = 16,
            FontWeight = FontWeights.Bold,
            Foreground = TextPrimaryBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            LineHeight = 20,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        };
        _artistText = new TextBlock
        {
            FontSize = 13,
            Foreground = TextSecondaryBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            LineHeight = 17,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            Margin = new Thickness(0, 1, 0, 0),
        };
        var metaStack = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
        };
        metaStack.Children.Add(_titleText);
        metaStack.Children.Add(_artistText);

        _sourceLogoPath = new System.Windows.Shapes.Path
        {
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
        };
        _sourceLogoViewbox = WrapViewbox(_sourceLogoPath, 13.5);
        _sourceLogoViewbox.Visibility = Visibility.Collapsed;

        _sourceDot = new Ellipse
        {
            Width = 8,
            Height = 8,
            Fill = Freeze(new SolidColorBrush(DefaultSourceColor)),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };

        var sourceIconSlot = new Grid
        {
            Width = 14,
            Height = 14,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
            IsHitTestVisible = false,
        };
        sourceIconSlot.Children.Add(_sourceDot);
        sourceIconSlot.Children.Add(_sourceLogoViewbox);

        _sourceNameText = new TextBlock
        {
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = TextPrimaryBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };

        var pillContent = new Grid { VerticalAlignment = VerticalAlignment.Center };
        pillContent.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        pillContent.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        AddCol(pillContent, sourceIconSlot, 0);
        AddCol(pillContent, _sourceNameText, 1);

        _sourceButton = CreatePlatformPillButton(pillContent);
        _sourceButton.Click += (_, _) => SourceRequested?.Invoke();

        var infoRow = new Grid { Height = 38 };
        infoRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        infoRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        infoRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        AddCol(infoRow, metaStack, 0);
        AddCol(infoRow, _sourceButton, 2);

        // ---------- 4. Thin divider + Controls row ----------
        var divider = new Border
        {
            Height = 1,
            Background = DividerBrush,
            IsHitTestVisible = false,
        };

        _prevButton = CreateCircleButton(26, content: CreateNextIcon(14, flipped: true));
        _prevButton.Click += (_, _) => Previous?.Invoke();

        _playIcon = CreatePlayIcon(16);
        _pauseIcon = CreatePauseIcon(16);
        _pauseIcon.Visibility = Visibility.Collapsed;
        var ppHost = new Grid();
        ppHost.Children.Add(_playIcon);
        ppHost.Children.Add(_pauseIcon);
        _playPauseButton = CreateAccentCircleButton(36, ppHost);
        _playPauseButton.Margin = new Thickness(4, 0, 4, 0);
        _playPauseButton.Click += (_, _) => PlayPause?.Invoke();

        _nextButton = CreateCircleButton(26, content: CreateNextIcon(14, flipped: false));
        _nextButton.Click += (_, _) => Next?.Invoke();

        var transport = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
        };
        transport.Children.Add(_prevButton);
        transport.Children.Add(_playPauseButton);
        transport.Children.Add(_nextButton);

        _elapsedTimeText = new TextBlock
        {
            Text = "0:00",
            FontSize = 11,
            Foreground = TextSecondaryBrush,
            VerticalAlignment = VerticalAlignment.Center,
            MinWidth = 28,
            TextAlignment = TextAlignment.Right,
            IsHitTestVisible = false,
        };
        Typography.SetNumeralAlignment(_elapsedTimeText, FontNumeralAlignment.Tabular);

        (_seekHost, _seekSlider, _seekTrackArea, _seekTrackFill, _seekThumb) = BuildSeekControl();

        _totalTimeText = new TextBlock
        {
            Text = "0:00",
            FontSize = 11,
            Foreground = TextSecondaryBrush,
            VerticalAlignment = VerticalAlignment.Center,
            MinWidth = 28,
            TextAlignment = TextAlignment.Left,
            IsHitTestVisible = false,
        };
        Typography.SetNumeralAlignment(_totalTimeText, FontNumeralAlignment.Tabular);

        var controlsRow = new Grid { Height = 36 };
        controlsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        controlsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        controlsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        controlsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
        controlsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        controlsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
        controlsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        AddCol(controlsRow, transport, 0);
        AddCol(controlsRow, _elapsedTimeText, 2);
        AddCol(controlsRow, _seekHost, 4);
        AddCol(controlsRow, _totalTimeText, 6);

        // ---------- Assemble card layout ----------
        var cardContent = new Grid
        {
            Margin = new Thickness(16, 12, 16, 13),
        };
        cardContent.RowDefinitions.Add(new RowDefinition { Height = new GridLength(HeaderButtonSize) });
        cardContent.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
        cardContent.RowDefinitions.Add(new RowDefinition { Height = new GridLength(90) });
        cardContent.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
        cardContent.RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) });
        cardContent.RowDefinitions.Add(new RowDefinition { Height = new GridLength(9) });
        cardContent.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1) });
        cardContent.RowDefinitions.Add(new RowDefinition { Height = new GridLength(9) });
        cardContent.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });

        AddRow(cardContent, headerRow, 0);
        AddRow(cardContent, carouselRow, 2);
        AddRow(cardContent, infoRow, 4);
        AddRow(cardContent, divider, 6);
        AddRow(cardContent, controlsRow, 8);

        _cardBackground = CreateGlassBackground(CardRadius, shadowDepth: 10, blurRadius: 26, shadowOpacity: 0.46);

        _barRoot = new Grid
        {
            Width = CardWidth,
            Height = CardHeight,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _barRoot.Children.Add(_cardBackground);
        _barRoot.Children.Add(CreateGlassSheenAndRim(CardRadius));
        // Hit-test layer strictly inside the rounded card so outside corners stay click-through.
        _barRoot.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(CardRadius),
            Background = Brushes.Transparent,
        });
        _barRoot.Children.Add(cardContent);

        _barRoot.MouseLeftButtonDown += OnBarMouseLeftButtonDown;
        _barRoot.MouseRightButtonUp += OnBarMouseRightButtonUp;

        // ---------- 5. Lyric line floating cleanly under the card ----------
        _lyricBackground = new Border
        {
            CornerRadius = new CornerRadius(11),
            Background = Freeze(new SolidColorBrush(Color.FromArgb(0xD8, 16, 17, 24))),
            BorderThickness = new Thickness(1),
            BorderBrush = LyricRimBrush,
            IsHitTestVisible = false,
            Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                Direction = 270,
                ShadowDepth = 3,
                BlurRadius = 12,
                Opacity = 0.36,
                RenderingBias = RenderingBias.Quality,
            },
        };
        _lyricText = new TextBlock
        {
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = TextPrimaryBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(12, 4, 12, 4.5),
            IsHitTestVisible = false,
        };
        _lyricHost = new Grid
        {
            MaxWidth = CardWidth - 16,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(PadLeft + 8, 8, PadRight + 8, 0),
            Opacity = 0,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
        };
        _lyricHost.Children.Add(_lyricBackground);
        _lyricHost.Children.Add(_lyricText);

        // Root grid: null background keeps margins and shadow area completely click-through.
        var root = new Grid { Background = null };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(PadTop) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(CardHeight) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(PadBottom) });

        Grid.SetRow(_barRoot, 1);
        root.Children.Add(_barRoot);
        Grid.SetRow(_lyricHost, 2);
        root.Children.Add(_lyricHost);

        Content = root;

        PreviewKeyDown += OnWindowPreviewKeyDown;
        Deactivated += (_, _) =>
        {
            _volumePinned = false;
            _volumePopup.IsOpen = false;
        };
        IsVisibleChanged += (_, _) => SyncProgressTimer();
        Loc.Changed += OnLanguageChanged;

        ApplyLocalization();
        SetBrand(Themes.Brand);
        SetTopmostMode(false);
        SetSource("", DefaultSourceColor, null);
        SetTrack("", "", null);
        SetNeighbours(null, null);
        SetState(false, TimeSpan.Zero, TimeSpan.Zero);
        SetVolume(0.6);
        SetLiked(false);
        SetLyric(null);
    }

    public FrameworkElement SourceAnchor => _sourceButton;

    internal Popup VolumePopup => _volumePopup;
    internal FrameworkElement VolumePopupSurface => _volumePopupRoot;

    public event Action? PlayPause, Next, Previous, StageRequested, SourceRequested, MenuRequested, Moved, HideRequested, ExitRequested;
    public event Action<TimeSpan>? Seek;
    public event Action<double>? VolumeChanged;
    public event Action<bool>? LikeChanged;
    public event Action<bool>? PinChanged;

    public void SetBrand(Theme theme)
    {
        if (theme is null || theme == _brandTheme) return;
        _brandTheme = theme;

        _mascotImage.Source = Mascot.Image(theme);
        Color dark = Theme.Mix(theme.Surface, Color.FromRgb(10, 10, 14), 0.15);
        var cardBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xFA, dark.R, dark.G, dark.B)));
        _cardBackground.Background = cardBrush;
        _volumeBackground.Background = cardBrush;
        _lyricBackground.Background = Freeze(new SolidColorBrush(Color.FromArgb(0xD8, dark.R, dark.G, dark.B)));
    }

    public void SetTrack(string title, string artist, ImageSource? cover)
    {
        string rawTitle = title ?? "";
        string rawArtist = artist ?? "";
        if (_trackInitialized && rawTitle == _rawTitle && rawArtist == _artistValue && ReferenceEquals(cover, _coverSource))
            return;

        _trackInitialized = true;
        _rawTitle = rawTitle;
        _artistValue = rawArtist;
        _coverSource = cover;

        _titleText.Text = string.IsNullOrWhiteSpace(rawTitle) ? Loc.T("tray.nothingPlaying") : rawTitle;
        _artistText.Text = rawArtist;

        _coverImage.Source = cover;
        bool hasCover = cover is not null;
        _coverImage.Visibility = hasCover ? Visibility.Visible : Visibility.Collapsed;
        _coverPlaceholder.Visibility = hasCover ? Visibility.Collapsed : Visibility.Visible;
    }

    public void SetNeighbours(ImageSource? previous, ImageSource? next)
    {
        if (_neighboursInitialized && ReferenceEquals(previous, _prevCoverSource) && ReferenceEquals(next, _nextCoverSource))
            return;

        _neighboursInitialized = true;
        _prevCoverSource = previous;
        _nextCoverSource = next;

        _prevCoverImage.Source = previous;
        bool hasPrev = previous is not null;
        _prevCoverImage.Visibility = hasPrev ? Visibility.Visible : Visibility.Collapsed;
        _prevCoverPlaceholder.Visibility = hasPrev ? Visibility.Collapsed : Visibility.Visible;

        _nextCoverImage.Source = next;
        bool hasNext = next is not null;
        _nextCoverImage.Visibility = hasNext ? Visibility.Visible : Visibility.Collapsed;
        _nextCoverPlaceholder.Visibility = hasNext ? Visibility.Collapsed : Visibility.Visible;
    }

    public void SetState(bool playing, TimeSpan position, TimeSpan duration)
    {
        TimeSpan dur = duration < TimeSpan.Zero ? TimeSpan.Zero : duration;
        TimeSpan pos = ClampDuration(position, dur);

        bool playingChanged = !_stateInitialized || playing != _playing;
        bool durationChanged = !_stateInitialized || dur != _stateDuration;

        if (!playingChanged && !durationChanged)
        {
            if (!playing && pos == _statePosition)
                return;
            if (playing && Math.Abs((CurrentPosition() - pos).TotalMilliseconds) < 200)
                return;
        }

        _stateInitialized = true;
        _playing = playing;
        _stateDuration = dur;
        _statePosition = pos;
        _stateTimestamp = Stopwatch.GetTimestamp();

        if (playingChanged)
        {
            _playIcon.Visibility = playing ? Visibility.Collapsed : Visibility.Visible;
            _pauseIcon.Visibility = playing ? Visibility.Visible : Visibility.Collapsed;
            UpdatePlayPauseLabels();
        }

        if (durationChanged)
        {
            bool canSeek = _stateDuration > TimeSpan.Zero;
            _seekSlider.IsEnabled = canSeek;
            _seekSlider.Focusable = canSeek;
            _seekSlider.Cursor = canSeek ? Cursors.Hand : Cursors.Arrow;
            UpdateTotalTimeText(_stateDuration);
            if (!canSeek && _thumbVisible)
                SetThumbVisible(false);
        }

        if (!_seekDragging)
            UpdateProgressVisual();

        SyncProgressTimer();
    }

    public void SetVolume(double? volume)
    {
        double? clamped = volume is double v ? Math.Clamp(v, 0, 1) : null;
        if (_volumeInitialized && VolumeEquals(_volume, clamped))
            return;

        _volumeInitialized = true;
        _volume = clamped;

        bool enabled = _volume.HasValue;
        _volumeButton.IsEnabled = enabled;
        _volumeSlider.IsEnabled = enabled;

        if (!enabled)
        {
            _volumePinned = false;
            _volumePopup.IsOpen = false;
            _volumeIcon.Visibility = Visibility.Visible;
            _muteIcon.Visibility = Visibility.Collapsed;
            return;
        }

        double val = _volume!.Value;
        bool muted = val <= 0.004;
        _volumeIcon.Visibility = muted ? Visibility.Collapsed : Visibility.Visible;
        _muteIcon.Visibility = muted ? Visibility.Visible : Visibility.Collapsed;

        _updatingVolume = true;
        try
        {
            _volumeSlider.Value = val;
            UpdateVolumeSliderVisual(val);
        }
        finally { _updatingVolume = false; }
    }

    public void SetLiked(bool? liked)
    {
        if (_likedInitialized && _liked == liked)
            return;

        _likedInitialized = true;
        _liked = liked;

        if (liked is null)
        {
            // Keep layout stable when nothing plays or liking is unavailable.
            _heartButton.Visibility = Visibility.Hidden;
            return;
        }

        _heartButton.Visibility = Visibility.Visible;
        bool isLiked = liked.Value;
        _heartPath.Fill = isLiked ? _accentBrush : Brushes.Transparent;
        if (isLiked)
            _heartPath.Stroke = _accentBrush;
        else
            _heartPath.SetBinding(Shape.StrokeProperty, BindButtonForeground());
        _heartPath.StrokeThickness = isLiked ? 1.6 : 1.9;
        UpdateHeartLabels();
    }

    public void SetSource(string name, Color color, string? platformId = null)
    {
        string normalizedName = name ?? "";
        string normalizedId = NormalizePlatformId(platformId);
        if (_sourceInitialized && normalizedName == _sourceName && color == _sourceColor && normalizedId == _sourcePlatformId)
            return;

        _sourceInitialized = true;
        _sourceName = normalizedName;
        _sourceColor = color;
        _sourcePlatformId = normalizedId;

        Color iconColor = Theme.Luma(color) < 0.20 ? Theme.Mix(color, Colors.White, 0.35) : color;
        Brush iconBrush = Freeze(new SolidColorBrush(iconColor));

        _sourceButton.Background = Freeze(new SolidColorBrush(Color.FromArgb(0x2E, color.R, color.G, color.B)));
        _sourceButton.BorderBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x5C, color.R, color.G, color.B)));

        if (PlatformLogos.TryGetValue(normalizedId, out var logo))
        {
            _sourceLogoPath.Data = logo.Geometry;
            if (logo.Stroked)
            {
                _sourceLogoPath.Fill = Brushes.Transparent;
                _sourceLogoPath.Stroke = iconBrush;
                _sourceLogoPath.StrokeThickness = 2.0;
            }
            else
            {
                _sourceLogoPath.Fill = iconBrush;
                _sourceLogoPath.Stroke = null;
                _sourceLogoPath.StrokeThickness = 0;
            }
            _sourceLogoViewbox.Visibility = Visibility.Visible;
            _sourceDot.Visibility = Visibility.Collapsed;
        }
        else
        {
            _sourceLogoViewbox.Visibility = Visibility.Collapsed;
            _sourceDot.Fill = iconBrush;
            _sourceDot.Visibility = Visibility.Visible;
        }

        _sourceNameText.Text = string.IsNullOrWhiteSpace(normalizedName) ? Loc.T("tray.source") : normalizedName;
        UpdateSourceLabels();
    }

    public void SetAccent(Color accent)
    {
        if (_accentInitialized && accent == _accentColor)
            return;

        _accentInitialized = true;
        _accentColor = accent;
        _playPauseButton.Foreground = Theme.Luma(accent) < 0.22 ? Brushes.White : DarkIconBrush;

        if (!SystemParameters.ClientAreaAnimation)
        {
            _accentBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
            _accentBrush.Color = accent;
            return;
        }

        var anim = new ColorAnimation
        {
            To = accent,
            Duration = TimeSpan.FromMilliseconds(450),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        _accentBrush.BeginAnimation(SolidColorBrush.ColorProperty, anim, HandoffBehavior.SnapshotAndReplace);
    }

    public void SetLyric(string? text)
    {
        string next = string.IsNullOrWhiteSpace(text) ? "" : text!.Trim();
        if (_lyricInitialized && next == _lyricValue)
            return;

        bool wasShowing = _lyricInitialized && _lyricValue.Length > 0;
        _lyricInitialized = true;
        _lyricValue = next;

        bool show = next.Length > 0;
        if (show)
        {
            _lyricText.Text = next;
            if (wasShowing && _lyricHost.Visibility == Visibility.Visible)
                return;

            _lyricHost.Visibility = Visibility.Visible;
            if (!SystemParameters.ClientAreaAnimation)
            {
                _lyricHost.BeginAnimation(OpacityProperty, null);
                _lyricHost.Opacity = 1;
                return;
            }
            var fadeIn = new DoubleAnimation(1, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            };
            _lyricHost.BeginAnimation(OpacityProperty, fadeIn, HandoffBehavior.SnapshotAndReplace);
        }
        else
        {
            if (!wasShowing)
            {
                _lyricHost.Opacity = 0;
                _lyricHost.Visibility = Visibility.Collapsed;
                return;
            }

            if (!SystemParameters.ClientAreaAnimation)
            {
                _lyricHost.BeginAnimation(OpacityProperty, null);
                _lyricHost.Opacity = 0;
                _lyricHost.Visibility = Visibility.Collapsed;
                return;
            }
            var fadeOut = new DoubleAnimation(0, TimeSpan.FromMilliseconds(160));
            fadeOut.Completed += (_, _) =>
            {
                if (_lyricValue.Length == 0 && _lyricHost.Opacity <= 0.01)
                    _lyricHost.Visibility = Visibility.Collapsed;
            };
            _lyricHost.BeginAnimation(OpacityProperty, fadeOut, HandoffBehavior.SnapshotAndReplace);
        }
    }

    public void SetTopmostMode(bool on)
    {
        if (_topmostInitialized && _topmostMode == on)
            return;

        _topmostInitialized = true;
        _topmostMode = on;
        Topmost = on;

        _pinGlyph.Text = on ? UnpinGlyph : PinGlyph;
        if (on)
            _pinGlyph.Foreground = _accentBrush;
        else
            _pinGlyph.SetBinding(TextBlock.ForegroundProperty, BindButtonForeground());
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Topmost = _topmostMode;
    }

    /// <summary>Set when the app closes: only then does the window really close.</summary>
    public bool ClosingForGood { get; set; }

    // Alt+F4 or "Close" from the taskbar hides the bar like its own menu does: a closed window could never be shown again.
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!ClosingForGood)
        {
            e.Cancel = true;
            HideRequested?.Invoke();
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _progressTimer.Stop();
        _volumeCloseTimer.Stop();
        _volumePopup.IsOpen = false;
        Loc.Changed -= OnLanguageChanged;
        base.OnClosed(e);
    }

    // ---------- localization ----------

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(ApplyLocalization);
            return;
        }
        ApplyLocalization();
    }

    private void ApplyLocalization()
    {
        SetAccessibleLabel(_prevButton, Loc.T("player.previous"));
        SetAccessibleLabel(_nextButton, Loc.T("player.next"));
        SetAccessibleLabel(_prevCoverButton, Loc.T("player.previous"));
        SetAccessibleLabel(_nextCoverButton, Loc.T("player.next"));
        SetAccessibleLabel(_volumeButton, Loc.T("player.volume"));
        SetAccessibleLabel(_volumeSlider, Loc.T("player.volume"), includeTooltip: false);
        SetAccessibleLabel(_stageButton, Loc.T("player.stage"));
        SetAccessibleLabel(_pinButton, Loc.T("mini.onTop"));
        SetAccessibleLabel(_minimizeButton, Loc.T("mini.minimize"));
        SetAccessibleLabel(_closeButton, Loc.T("tray.exit"));
        SetAccessibleLabel(_seekSlider, Loc.T("player.seek"), includeTooltip: false);
        if (string.IsNullOrWhiteSpace(_rawTitle))
            _titleText.Text = Loc.T("tray.nothingPlaying");
        if (string.IsNullOrWhiteSpace(_sourceName))
            _sourceNameText.Text = Loc.T("tray.source");
        UpdatePlayPauseLabels();
        UpdateHeartLabels();
        UpdateSourceLabels();
    }

    private void UpdatePlayPauseLabels()
    {
        SetAccessibleLabel(_playPauseButton, Loc.T(_playing ? "player.pause" : "player.play"));
    }

    private void UpdateHeartLabels()
    {
        if (_liked is bool isLiked)
            SetAccessibleLabel(_heartButton, Loc.T(isLiked ? "player.unlike" : "player.like"));
    }

    private void UpdateSourceLabels()
    {
        string label = string.IsNullOrWhiteSpace(_sourceName)
            ? Loc.T("tray.source")
            : Loc.T("player.source", _sourceName);
        SetAccessibleLabel(_sourceButton, label);
    }

    private static void SetAccessibleLabel(FrameworkElement element, string text, bool includeTooltip = true)
    {
        AutomationProperties.SetName(element, text);
        if (includeTooltip)
            element.ToolTip = text;
    }

    // ---------- seek & progress ----------

    private (Grid host, Slider slider, Grid trackArea, Border fill, Border thumb) BuildSeekControl()
    {
        var trackBg = new Border
        {
            Height = 3.5,
            CornerRadius = new CornerRadius(1.75),
            Background = TrackBgBrush,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        var fill = new Border
        {
            Height = 3.5,
            Width = 0,
            CornerRadius = new CornerRadius(1.75),
            Background = _accentBrush,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        var thumb = new Border
        {
            Width = 10,
            Height = 10,
            CornerRadius = new CornerRadius(5),
            Background = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0),
            Opacity = 0,
            IsHitTestVisible = false,
            Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 5,
                ShadowDepth = 1,
                Opacity = 0.5,
            },
        };

        var trackArea = new Grid
        {
            Height = 20,
            IsHitTestVisible = false,
        };
        trackArea.Children.Add(trackBg);
        trackArea.Children.Add(fill);
        trackArea.Children.Add(thumb);

        var slider = new Slider
        {
            Minimum = 0,
            Maximum = 1000,
            SmallChange = 25,
            LargeChange = 100,
            Height = 20,
            Focusable = true,
            Cursor = Cursors.Hand,
            FocusVisualStyle = CreateFocusVisual(cornerRadius: 6, inset: 2),
            Template = CreateTransparentSliderTemplate(),
        };

        var host = new Grid
        {
            Height = 20,
            VerticalAlignment = VerticalAlignment.Center,
        };
        host.Children.Add(trackArea);
        host.Children.Add(slider);

        trackArea.SizeChanged += (_, _) => UpdateProgressVisual();
        slider.MouseEnter += (_, _) =>
        {
            _seekHovered = true;
            SetThumbVisible(true);
            UpdateSeekTooltip();
        };
        slider.MouseLeave += (_, _) =>
        {
            _seekHovered = false;
            if (!_seekDragging && !slider.IsKeyboardFocused)
                SetThumbVisible(false);
            UpdateSeekTooltip();
        };
        slider.GotKeyboardFocus += (_, _) => SetThumbVisible(true);
        slider.LostKeyboardFocus += (_, _) =>
        {
            if (!_seekHovered && !_seekDragging)
                SetThumbVisible(false);
        };
        slider.PreviewMouseLeftButtonDown += OnSeekMouseDown;
        slider.PreviewMouseMove += OnSeekMouseMove;
        slider.PreviewMouseLeftButtonUp += OnSeekMouseUp;
        slider.LostMouseCapture += (_, _) =>
        {
            if (!_seekDragging) return;
            _seekDragging = false;
            if (!_seekHovered && !slider.IsKeyboardFocused)
                SetThumbVisible(false);
            UpdateProgressVisual();
        };
        slider.PreviewKeyDown += OnSeekKeyDown;

        return (host, slider, trackArea, fill, thumb);
    }

    private void OnSeekMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_stateDuration <= TimeSpan.Zero) return;
        _seekDragging = true;
        _seekSlider.CaptureMouse();
        _seekPreviewFraction = SeekFractionFromEvent(e);
        SetThumbVisible(true);
        RenderSeekFraction(_seekPreviewFraction);
        UpdateElapsedTimeText(TimeSpan.FromSeconds(_stateDuration.TotalSeconds * _seekPreviewFraction));
        UpdateSeekTooltip();
        e.Handled = true;
    }

    private void OnSeekMouseMove(object sender, MouseEventArgs e)
    {
        if (_stateDuration <= TimeSpan.Zero) return;
        _seekPreviewFraction = SeekFractionFromEvent(e);
        if (_seekDragging)
        {
            RenderSeekFraction(_seekPreviewFraction);
            UpdateElapsedTimeText(TimeSpan.FromSeconds(_stateDuration.TotalSeconds * _seekPreviewFraction));
        }
        UpdateSeekTooltip();
    }

    private void OnSeekMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_seekDragging) return;
        double frac = SeekFractionFromEvent(e);
        _seekDragging = false;
        _seekSlider.ReleaseMouseCapture();

        var target = TimeSpan.FromSeconds(_stateDuration.TotalSeconds * frac);
        _statePosition = target;
        _stateTimestamp = Stopwatch.GetTimestamp();
        RenderSeekFraction(frac);
        UpdateElapsedTimeText(target);
        if (!_seekHovered && !_seekSlider.IsKeyboardFocused)
            SetThumbVisible(false);
        UpdateSeekTooltip();
        Seek?.Invoke(target);
        e.Handled = true;
    }

    private void OnSeekKeyDown(object sender, KeyEventArgs e)
    {
        if (_stateDuration <= TimeSpan.Zero) return;
        TimeSpan step = TimeSpan.FromSeconds(Math.Max(5, _stateDuration.TotalSeconds * 0.02));
        TimeSpan current = CurrentPosition();
        TimeSpan? target = e.Key switch
        {
            Key.Left or Key.Down => current - step,
            Key.Right or Key.Up => current + step,
            Key.PageDown => current - TimeSpan.FromSeconds(15),
            Key.PageUp => current + TimeSpan.FromSeconds(15),
            Key.Home => TimeSpan.Zero,
            Key.End => _stateDuration,
            _ => null,
        };
        if (target is null) return;

        var clamped = ClampDuration(target.Value, _stateDuration);
        _statePosition = clamped;
        _stateTimestamp = Stopwatch.GetTimestamp();
        UpdateProgressVisual();
        Seek?.Invoke(clamped);
        e.Handled = true;
    }

    private double SeekFractionFromEvent(MouseEventArgs e)
    {
        double w = _seekTrackArea.ActualWidth;
        if (w <= 0) return 0;
        return Math.Clamp(e.GetPosition(_seekTrackArea).X / w, 0, 1);
    }

    private TimeSpan CurrentPosition()
    {
        if (_stateDuration <= TimeSpan.Zero) return TimeSpan.Zero;
        if (!_playing) return _statePosition;
        double elapsed = Stopwatch.GetElapsedTime(_stateTimestamp).TotalSeconds;
        return ClampDuration(_statePosition + TimeSpan.FromSeconds(elapsed), _stateDuration);
    }

    private void UpdateProgressVisual()
    {
        if (_seekDragging) return;
        TimeSpan pos = CurrentPosition();
        double frac = _stateDuration > TimeSpan.Zero
            ? Math.Clamp(pos.TotalSeconds / _stateDuration.TotalSeconds, 0, 1)
            : 0;
        RenderSeekFraction(frac);
        UpdateElapsedTimeText(pos);
        if (_seekHovered)
            UpdateSeekTooltip();
    }

    private void RenderSeekFraction(double frac)
    {
        frac = Math.Clamp(frac, 0, 1);
        double w = _seekTrackArea.ActualWidth;
        if (w <= 0) w = 140;

        _seekTrackFill.Width = w * frac;
        _seekThumb.Margin = new Thickness(Math.Clamp(w * frac - 5, 0, Math.Max(0, w - 10)), 0, 0, 0);

        if (!_updatingSeek)
        {
            _updatingSeek = true;
            _seekSlider.Value = frac * 1000.0;
            _updatingSeek = false;
        }
    }

    private void UpdateElapsedTimeText(TimeSpan t)
    {
        int sec = Math.Max(0, (int)Math.Floor(t.TotalSeconds));
        if (sec == _shownElapsedSeconds) return;
        _shownElapsedSeconds = sec;
        _elapsedTimeText.Text = FormatSeconds(sec);
    }

    private void UpdateTotalTimeText(TimeSpan t)
    {
        int sec = Math.Max(0, (int)Math.Floor(t.TotalSeconds));
        if (sec == _shownTotalSeconds) return;
        _shownTotalSeconds = sec;
        _totalTimeText.Text = FormatSeconds(sec);
    }

    private void UpdateSeekTooltip()
    {
        if (_stateDuration <= TimeSpan.Zero)
        {
            _seekSlider.ToolTip = null;
            return;
        }
        TimeSpan shown = _seekHovered || _seekDragging
            ? TimeSpan.FromSeconds(_stateDuration.TotalSeconds * _seekPreviewFraction)
            : CurrentPosition();
        _seekSlider.ToolTip = $"{FormatTime(shown)} / {FormatTime(_stateDuration)}";
    }

    private void SetThumbVisible(bool visible)
    {
        bool shouldShow = visible && _stateDuration > TimeSpan.Zero;
        if (shouldShow == _thumbVisible) return;
        _thumbVisible = shouldShow;

        double target = shouldShow ? 1 : 0;
        if (!SystemParameters.ClientAreaAnimation)
        {
            _seekThumb.BeginAnimation(OpacityProperty, null);
            _seekThumb.Opacity = target;
            return;
        }
        _seekThumb.BeginAnimation(OpacityProperty, new DoubleAnimation(target, TimeSpan.FromMilliseconds(120)), HandoffBehavior.SnapshotAndReplace);
    }

    private void SyncProgressTimer()
    {
        bool shouldRun = _playing && _stateDuration > TimeSpan.Zero && IsVisible;
        if (shouldRun && !_progressTimer.IsEnabled)
            _progressTimer.Start();
        else if (!shouldRun && _progressTimer.IsEnabled)
            _progressTimer.Stop();
    }

    // ---------- volume popup ----------

    private (Popup popup, Grid root, Border background, Slider slider, Grid trackArea, Border fill, Border thumb) BuildVolumePopup()
    {
        var trackBg = new Border
        {
            Width = 3,
            CornerRadius = new CornerRadius(1.5),
            Background = TrackBgBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            IsHitTestVisible = false,
        };
        var fill = new Border
        {
            Width = 3,
            Height = 0,
            CornerRadius = new CornerRadius(1.5),
            Background = VolumeFillBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            IsHitTestVisible = false,
        };
        var thumb = new Border
        {
            Width = 11,
            Height = 11,
            CornerRadius = new CornerRadius(5.5),
            Background = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, -5.5),
            IsHitTestVisible = false,
            Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 5,
                ShadowDepth = 1,
                Opacity = 0.48,
            },
        };

        var trackArea = new Grid
        {
            Width = 26,
            Height = 92,
            IsHitTestVisible = false,
        };
        trackArea.Children.Add(trackBg);
        trackArea.Children.Add(fill);
        trackArea.Children.Add(thumb);

        var slider = new Slider
        {
            Orientation = Orientation.Vertical,
            Minimum = 0,
            Maximum = 1,
            SmallChange = 0.05,
            LargeChange = 0.15,
            Width = 26,
            Height = 92,
            Focusable = true,
            Cursor = Cursors.Hand,
            FocusVisualStyle = CreateFocusVisual(cornerRadius: 12, inset: -2),
            Template = CreateTransparentSliderTemplate(),
        };

        trackArea.SizeChanged += (_, _) => UpdateVolumeSliderVisual(_volume ?? slider.Value);
        slider.PreviewMouseLeftButtonDown += OnVolumeSliderMouseDown;
        slider.PreviewMouseMove += OnVolumeSliderMouseMove;
        slider.PreviewMouseLeftButtonUp += OnVolumeSliderMouseUp;
        slider.LostMouseCapture += (_, _) => _volumeDragging = false;
        slider.PreviewKeyDown += OnVolumeSliderKeyDown;
        slider.MouseWheel += OnVolumeMouseWheel;

        var sliderHost = new Grid
        {
            Width = 26,
            Height = 92,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        sliderHost.Children.Add(trackArea);
        sliderHost.Children.Add(slider);

        var background = CreateGlassBackground(VolumePillWidth / 2, shadowDepth: 8, blurRadius: 20, shadowOpacity: 0.42);
        var pill = new Grid
        {
            Width = VolumePillWidth,
            Height = VolumePillHeight,
            Margin = new Thickness(VolumePopupPadH, VolumePopupPadTop, VolumePopupPadH, VolumePopupPadBottom),
        };
        pill.Children.Add(background);
        pill.Children.Add(CreateGlassSheenAndRim(VolumePillWidth / 2));
        pill.Children.Add(sliderHost);

        // Transparent, not null: the room around the pill takes the mouse too, so moving from the button to the pill never
        // crosses a dead gap that would close it.
        var popupRoot = new Grid { Background = Brushes.Transparent };
        popupRoot.Children.Add(pill);
        popupRoot.MouseEnter += (_, _) => _volumeCloseTimer.Stop();
        popupRoot.MouseLeave += (_, _) => ScheduleVolumeClose();

        var popup = new Popup
        {
            PlacementTarget = _volumeButton,
            // Right under the button (it sits in the header), over the covers: the pill starts 4 px below it.
            Placement = PlacementMode.Bottom,
            HorizontalOffset = (HeaderButtonSize - VolumePillWidth) / 2 - VolumePopupPadH,
            VerticalOffset = 4 - VolumePopupPadTop,
            AllowsTransparency = true,
            StaysOpen = false,
            PopupAnimation = PopupAnimation.None,
            Child = popupRoot,
        };
        popup.Closed += (_, _) =>
        {
            _volumePinned = false;
            _volumeCloseTimer.Stop();
        };

        return (popup, popupRoot, background, slider, trackArea, fill, thumb);
    }

    private void OpenVolumeOnHover()
    {
        if (!_volume.HasValue) return;
        _volumeCloseTimer.Stop();
        if (!_volumePopup.IsOpen)
        {
            _volumePinned = false;
            _volumePopup.IsOpen = true;
            UpdateVolumeSliderVisual(_volume.Value);
        }
    }

    private void OnVolumeButtonClick(object sender, RoutedEventArgs e)
    {
        if (!_volume.HasValue) return;
        _volumeCloseTimer.Stop();
        if (_volumePopup.IsOpen && _volumePinned)
        {
            _volumePinned = false;
            _volumePopup.IsOpen = false;
            return;
        }
        _volumePinned = true;
        _volumePopup.IsOpen = true;
        UpdateVolumeSliderVisual(_volume.Value);
        _volumeSlider.Focus();
    }

    private void ScheduleVolumeClose()
    {
        if (_volumePinned || _volumeDragging) return;
        _volumeCloseTimer.Stop();
        _volumeCloseTimer.Start();
    }

    private void CloseVolumeIfUnpinned()
    {
        _volumeCloseTimer.Stop();
        if (_volumePinned || _volumeDragging) return;
        if (!_volumeButton.IsMouseOver && !_volumePopupRoot.IsMouseOver)
            _volumePopup.IsOpen = false;
    }

    private void OnVolumeSliderMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!_volume.HasValue) return;
        _volumeDragging = true;
        _volumeSlider.CaptureMouse();
        ApplyVolumeFromUser(VolumeFractionFromEvent(e));
        e.Handled = true;
    }

    private void OnVolumeSliderMouseMove(object sender, MouseEventArgs e)
    {
        if (!_volumeDragging) return;
        ApplyVolumeFromUser(VolumeFractionFromEvent(e));
    }

    private void OnVolumeSliderMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_volumeDragging) return;
        _volumeDragging = false;
        _volumeSlider.ReleaseMouseCapture();
        ApplyVolumeFromUser(VolumeFractionFromEvent(e));
        e.Handled = true;
    }

    private void OnVolumeSliderKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            _volumePinned = false;
            _volumePopup.IsOpen = false;
            _volumeButton.Focus();
            e.Handled = true;
            return;
        }
        if (!_volume.HasValue) return;
        double cur = _volume.Value;
        double? next = e.Key switch
        {
            Key.Up or Key.Right => cur + 0.05,
            Key.Down or Key.Left => cur - 0.05,
            Key.PageUp => cur + 0.15,
            Key.PageDown => cur - 0.15,
            Key.Home => 0,
            Key.End => 1,
            _ => null,
        };
        if (next is null) return;
        ApplyVolumeFromUser(next.Value);
        e.Handled = true;
    }

    private void OnVolumeMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (!_volume.HasValue) return;
        double delta = e.Delta > 0 ? 0.05 : -0.05;
        ApplyVolumeFromUser(_volume.Value + delta);
        e.Handled = true;
    }

    private double VolumeFractionFromEvent(MouseEventArgs e)
    {
        double h = _volumeTrackArea.ActualHeight;
        if (h <= 0) return 0;
        return Math.Clamp(1.0 - e.GetPosition(_volumeTrackArea).Y / h, 0, 1);
    }

    private void ApplyVolumeFromUser(double value)
    {
        value = Math.Clamp(value, 0, 1);
        if (_updatingVolume) return;
        SetVolume(value);
        VolumeChanged?.Invoke(value);
    }

    private void UpdateVolumeSliderVisual(double value)
    {
        value = Math.Clamp(value, 0, 1);
        double h = _volumeTrackArea.ActualHeight > 0 ? _volumeTrackArea.ActualHeight : 92;
        double fillH = h * value;
        _volumeTrackFill.Height = fillH;
        double thumbBottom = Math.Clamp(fillH - 5.5, -1, Math.Max(0, h - 10));
        _volumeThumb.Margin = new Thickness(0, 0, 0, thumbBottom);
    }

    // ---------- window drag, double-click, right-click, keyboard ----------

    private void OnBarMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (IsInteractiveControl(e.OriginalSource as DependencyObject))
            return;

        if (e.ClickCount == 2)
        {
            e.Handled = true;
            StageRequested?.Invoke();
            return;
        }

        double startLeft = Left;
        double startTop = Top;
        try { DragMove(); } catch (InvalidOperationException) { }

        if (Math.Abs(Left - startLeft) > 0.5 || Math.Abs(Top - startTop) > 0.5)
            Moved?.Invoke();
    }

    private void OnBarMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        MenuRequested?.Invoke();
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && Keyboard.FocusedElement is not ButtonBase)
        {
            PlayPause?.Invoke();
            e.Handled = true;
        }
    }

    private bool IsInteractiveControl(DependencyObject? source)
    {
        var cur = source;
        while (cur is not null && cur != _barRoot)
        {
            if (cur is ButtonBase or Slider or Thumb)
                return true;
            cur = cur is Visual or Visual3D
                ? VisualTreeHelper.GetParent(cur)
                : LogicalTreeHelper.GetParent(cur);
        }
        return false;
    }

    // ---------- visual factories ----------

    private static Border CreateGlassBackground(double radius, double shadowDepth, double blurRadius, double shadowOpacity) =>
        new()
        {
            CornerRadius = new CornerRadius(radius),
            Background = Freeze(new SolidColorBrush(DefaultSurfaceColor)),
            IsHitTestVisible = false,
            Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                Direction = 270,
                ShadowDepth = shadowDepth,
                BlurRadius = blurRadius,
                Opacity = shadowOpacity,
                RenderingBias = RenderingBias.Quality,
            },
        };

    private static UIElement CreateGlassSheenAndRim(double radius)
    {
        var host = new Grid { IsHitTestVisible = false };

        var sheen = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb(0x12, 255, 255, 255), 0.0));
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 255, 255, 255), 0.34));
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 255, 255, 255), 0.90));
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb(0x08, 255, 255, 255), 1.0));
        sheen.Freeze();

        var rim = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        rim.GradientStops.Add(new GradientStop(Color.FromArgb(0x3E, 255, 255, 255), 0.0));
        rim.GradientStops.Add(new GradientStop(Color.FromArgb(0x20, 255, 255, 255), 0.22));
        rim.GradientStops.Add(new GradientStop(Color.FromArgb(0x1E, 255, 255, 255), 0.85));
        rim.GradientStops.Add(new GradientStop(Color.FromArgb(0x14, 255, 255, 255), 1.0));
        rim.Freeze();

        host.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(radius),
            Background = sheen,
        });
        host.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(radius),
            BorderThickness = new Thickness(1),
            BorderBrush = rim,
        });
        return host;
    }

    private static (Button button, Image image, UIElement placeholder) BuildSideCoverButton(HorizontalAlignment align)
    {
        var image = new Image
        {
            Stretch = Stretch.UniformToFill,
            Visibility = Visibility.Collapsed,
        };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);

        var placeholderBg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        placeholderBg.GradientStops.Add(new GradientStop(Color.FromArgb(0x88, 0x34, 0x36, 0x46), 0));
        placeholderBg.GradientStops.Add(new GradientStop(Color.FromArgb(0x88, 0x1E, 0x1F, 0x2A), 1));
        placeholderBg.Freeze();
        var placeholder = new Border
        {
            Background = placeholderBg,
            Opacity = 0.58,
        };

        var clip = new Grid
        {
            Width = SideCoverSize,
            Height = SideCoverSize,
            Clip = Freeze(new RectangleGeometry(new Rect(0, 0, SideCoverSize, SideCoverSize), SideCoverRadius, SideCoverRadius)),
        };
        clip.Children.Add(placeholder);
        clip.Children.Add(image);

        var tpl = new ControlTemplate(typeof(Button));
        var frame = new FrameworkElementFactory(typeof(Border), "frame");
        frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(SideCoverRadius));
        frame.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        frame.SetValue(UIElement.OpacityProperty, 0.62);
        frame.SetValue(UIElement.RenderTransformOriginProperty, new Point(0.5, 0.5));

        var inner = new FrameworkElementFactory(typeof(Grid));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        var rim = new FrameworkElementFactory(typeof(Border), "rim");
        rim.SetValue(Border.CornerRadiusProperty, new CornerRadius(SideCoverRadius));
        rim.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        rim.SetValue(Border.BorderBrushProperty, SideCoverRimBrush);
        rim.SetValue(IsHitTestVisibleProperty, false);

        inner.AppendChild(cp);
        inner.AppendChild(rim);
        frame.AppendChild(inner);
        tpl.VisualTree = frame;

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.92, "frame"));
        hover.Setters.Add(new Setter(Border.BorderBrushProperty, SideCoverHoverRimBrush, "rim"));
        tpl.Triggers.Add(hover);

        var pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(UIElement.OpacityProperty, 1.0, "frame"));
        if (SystemParameters.ClientAreaAnimation)
            pressed.Setters.Add(new Setter(UIElement.RenderTransformProperty, Freeze(new ScaleTransform(0.95, 0.95)), "frame"));
        tpl.Triggers.Add(pressed);

        var btn = new Button
        {
            Width = SideCoverSize,
            Height = SideCoverSize,
            HorizontalAlignment = align,
            VerticalAlignment = VerticalAlignment.Center,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            Focusable = true,
            FocusVisualStyle = CreateFocusVisual(cornerRadius: SideCoverRadius + 2, inset: -2),
            Template = tpl,
            Content = clip,
        };
        Panel.SetZIndex(btn, 0);
        return (btn, image, placeholder);
    }

    private static Button CreatePlatformPillButton(UIElement content)
    {
        var tpl = new ControlTemplate(typeof(Button));
        var bg = new FrameworkElementFactory(typeof(Border), "bg");
        bg.SetValue(Border.CornerRadiusProperty, new CornerRadius(14));
        bg.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        bg.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        bg.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        bg.SetValue(UIElement.RenderTransformOriginProperty, new Point(0.5, 0.5));

        var inner = new FrameworkElementFactory(typeof(Grid));
        var overlay = new FrameworkElementFactory(typeof(Border), "overlay");
        overlay.SetValue(Border.CornerRadiusProperty, new CornerRadius(13));
        overlay.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        overlay.SetValue(IsHitTestVisibleProperty, false);

        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(MarginProperty, new Thickness(9, 0, 10, 0));
        cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);

        inner.AppendChild(overlay);
        inner.AppendChild(cp);
        bg.AppendChild(inner);
        tpl.VisualTree = bg;

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, HoverOverlayBrush, "overlay"));
        tpl.Triggers.Add(hover);

        var pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(Border.BackgroundProperty, PressedOverlayBrush, "overlay"));
        if (SystemParameters.ClientAreaAnimation)
            pressed.Setters.Add(new Setter(UIElement.RenderTransformProperty, Freeze(new ScaleTransform(0.96, 0.96)), "bg"));
        tpl.Triggers.Add(pressed);

        return new Button
        {
            Height = 28,
            MaxWidth = 140,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = TextPrimaryBrush,
            Background = Freeze(new SolidColorBrush(Color.FromArgb(0x2E, DefaultSourceColor.R, DefaultSourceColor.G, DefaultSourceColor.B))),
            BorderBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x5C, DefaultSourceColor.R, DefaultSourceColor.G, DefaultSourceColor.B))),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            Focusable = true,
            FocusVisualStyle = CreateFocusVisual(cornerRadius: 16, inset: -2),
            Template = tpl,
            Content = content,
        };
    }

    private Button CreateAccentCircleButton(double size, UIElement content)
    {
        var tpl = new ControlTemplate(typeof(Button));
        var bg = new FrameworkElementFactory(typeof(Border), "bg");
        bg.SetValue(Border.CornerRadiusProperty, new CornerRadius(size / 2));
        bg.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        bg.SetValue(UIElement.RenderTransformOriginProperty, new Point(0.5, 0.5));

        var inner = new FrameworkElementFactory(typeof(Grid));
        var overlay = new FrameworkElementFactory(typeof(Border), "overlay");
        overlay.SetValue(Border.CornerRadiusProperty, new CornerRadius(size / 2));
        overlay.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        overlay.SetValue(IsHitTestVisibleProperty, false);

        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);

        inner.AppendChild(overlay);
        inner.AppendChild(cp);
        bg.AppendChild(inner);
        tpl.VisualTree = bg;

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, AccentHoverOverlayBrush, "overlay"));
        tpl.Triggers.Add(hover);

        var pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(Border.BackgroundProperty, AccentPressedOverlayBrush, "overlay"));
        if (SystemParameters.ClientAreaAnimation)
            pressed.Setters.Add(new Setter(UIElement.RenderTransformProperty, Freeze(new ScaleTransform(0.93, 0.93)), "bg"));
        tpl.Triggers.Add(pressed);

        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.42));
        tpl.Triggers.Add(disabled);

        return new Button
        {
            Width = size,
            Height = size,
            Foreground = DarkIconBrush,
            Background = _accentBrush,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            Focusable = true,
            FocusVisualStyle = CreateFocusVisual(cornerRadius: size / 2 + 2, inset: -2),
            Template = tpl,
            Content = content,
        };
    }

    private static Button CreateCircleButton(double size, UIElement content, Color? hover = null)
    {
        Brush hoverBg = Freeze(new SolidColorBrush(hover ?? Color.FromArgb(0x1C, 255, 255, 255)));
        Brush pressedBg = Freeze(new SolidColorBrush(Color.FromArgb(0x2C, 255, 255, 255)));

        var tpl = new ControlTemplate(typeof(Button));
        var bg = new FrameworkElementFactory(typeof(Border), "bg");
        bg.SetValue(Border.CornerRadiusProperty, new CornerRadius(size / 2));
        bg.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        bg.SetValue(UIElement.RenderTransformOriginProperty, new Point(0.5, 0.5));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        bg.AppendChild(cp);
        tpl.VisualTree = bg;

        var over = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        over.Setters.Add(new Setter(Border.BackgroundProperty, hoverBg, "bg"));
        over.Setters.Add(new Setter(ForegroundProperty, Brushes.White));
        tpl.Triggers.Add(over);

        var pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(Border.BackgroundProperty, pressedBg, "bg"));
        if (SystemParameters.ClientAreaAnimation)
            pressed.Setters.Add(new Setter(UIElement.RenderTransformProperty, Freeze(new ScaleTransform(0.93, 0.93)), "bg"));
        tpl.Triggers.Add(pressed);

        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.42));
        tpl.Triggers.Add(disabled);

        return new Button
        {
            Width = size,
            Height = size,
            Foreground = IconBrush,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            Focusable = true,
            FocusVisualStyle = CreateFocusVisual(cornerRadius: size / 2 + 2, inset: -2),
            Template = tpl,
            Content = content,
        };
    }

    private static ControlTemplate CreateTransparentSliderTemplate()
    {
        var tpl = new ControlTemplate(typeof(Slider));
        var bg = new FrameworkElementFactory(typeof(Border));
        bg.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        tpl.VisualTree = bg;
        return tpl;
    }

    private static Style CreateFocusVisual(double cornerRadius, double inset)
    {
        var style = new Style();
        var tpl = new ControlTemplate(typeof(Control));
        var rect = new FrameworkElementFactory(typeof(Border));
        rect.SetValue(Border.CornerRadiusProperty, new CornerRadius(cornerRadius));
        rect.SetValue(Border.BorderThicknessProperty, new Thickness(2));
        rect.SetValue(Border.BorderBrushProperty, Brushes.White);
        rect.SetValue(MarginProperty, new Thickness(inset));
        rect.SetValue(IsHitTestVisibleProperty, false);
        tpl.VisualTree = rect;
        style.Setters.Add(new Setter(Control.TemplateProperty, tpl));
        return style;
    }

    // ---------- vector icons (24x24 viewBox, matching Stage/web/index.html) ----------

    private static UIElement CreatePlayIcon(double size)
    {
        var p = new System.Windows.Shapes.Path
        {
            Data = Freeze(Geometry.Parse("M8,5.2 V18.8 C8,19.6 8.9,20.1 9.6,19.6 L19.6,12.8 C20.2,12.4 20.2,11.6 19.6,11.2 L9.6,4.4 C8.9,3.9 8,4.4 8,5.2 Z")),
        };
        p.SetBinding(Shape.FillProperty, BindButtonForeground());
        return WrapViewbox(p, size);
    }

    private static UIElement CreatePauseIcon(double size)
    {
        var g = new Canvas { Width = 24, Height = 24 };
        var r1 = new Rectangle { Width = 4, Height = 14, RadiusX = 1.3, RadiusY = 1.3 };
        r1.SetBinding(Shape.FillProperty, BindButtonForeground());
        Canvas.SetLeft(r1, 6.5);
        Canvas.SetTop(r1, 5);
        var r2 = new Rectangle { Width = 4, Height = 14, RadiusX = 1.3, RadiusY = 1.3 };
        r2.SetBinding(Shape.FillProperty, BindButtonForeground());
        Canvas.SetLeft(r2, 13.5);
        Canvas.SetTop(r2, 5);
        g.Children.Add(r1);
        g.Children.Add(r2);
        return WrapCanvasViewbox(g, size);
    }

    private static UIElement CreateNextIcon(double size, bool flipped)
    {
        var p = new System.Windows.Shapes.Path
        {
            Data = Freeze(Geometry.Parse("M5,6 V18 C5,18.8 5.9,19.3 6.6,18.8 L15,13 V18 A1.2,1.2 0 0 0 17.4,18 V6 A1.2,1.2 0 0 0 15,6 V11 L6.6,5.2 C5.9,4.7 5,5.2 5,6 Z")),
        };
        p.SetBinding(Shape.FillProperty, BindButtonForeground());
        var vb = WrapViewbox(p, size);
        if (flipped)
        {
            vb.RenderTransformOrigin = new Point(0.5, 0.5);
            vb.RenderTransform = Freeze(new ScaleTransform(-1, 1));
        }
        return vb;
    }

    private static UIElement CreateVolumeIcon(double size, bool muted)
    {
        var c = new Canvas { Width = 24, Height = 24 };
        var speaker = new System.Windows.Shapes.Path
        {
            Data = Freeze(Geometry.Parse("M4,9.5 V14.5 H7.5 L12,18.5 V5.5 L7.5,9.5 Z")),
        };
        speaker.SetBinding(Shape.FillProperty, BindButtonForeground());
        var waves = new System.Windows.Shapes.Path
        {
            Data = Freeze(Geometry.Parse(muted
                ? "M16,9.5 L21,14.5 M21,9.5 L16,14.5"
                : "M15.5,9 A4.2,4.2 0 0 1 15.5,15 M18,6.5 A8,8 0 0 1 18,17.5")),
            StrokeThickness = 2,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
        };
        waves.SetBinding(Shape.StrokeProperty, BindButtonForeground());
        c.Children.Add(speaker);
        c.Children.Add(waves);
        return WrapCanvasViewbox(c, size);
    }

    private static UIElement CreateStageIcon(double size)
    {
        var p = new System.Windows.Shapes.Path
        {
            Data = Freeze(Geometry.Parse(
                "M4,9 V5.5 A1.5,1.5 0 0 1 5.5,4 H9 " +
                "M15,4 H18.5 A1.5,1.5 0 0 1 20,5.5 V9 " +
                "M20,15 V18.5 A1.5,1.5 0 0 1 18.5,20 H15 " +
                "M9,20 H5.5 A1.5,1.5 0 0 1 4,18.5 V15")),
            StrokeThickness = 2,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
        };
        p.SetBinding(Shape.StrokeProperty, BindButtonForeground());
        return WrapViewbox(p, size);
    }

    private static Binding BindButtonForeground() => new(nameof(Control.Foreground))
    {
        RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1),
    };

    private static UIElement CreateNoCoverArt(double iconSize)
    {
        var bg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x32, 0x32, 0x42), 0));
        bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x1C, 0x1C, 0x26), 1));
        bg.Freeze();

        var note = new Canvas { Width = 24, Height = 24 };
        var noteBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x78, 255, 255, 255)));
        note.Children.Add(new System.Windows.Shapes.Path
        {
            Data = Freeze(Geometry.Parse("M9.5,17 V7.5 L18.5,5.5 V15")),
            Stroke = noteBrush,
            StrokeThickness = 1.9,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
        });
        var h1 = new Ellipse { Width = 5, Height = 4, Fill = noteBrush };
        Canvas.SetLeft(h1, 5.5);
        Canvas.SetTop(h1, 15.2);
        var h2 = new Ellipse { Width = 5, Height = 4, Fill = noteBrush };
        Canvas.SetLeft(h2, 14.5);
        Canvas.SetTop(h2, 13.2);
        note.Children.Add(h1);
        note.Children.Add(h2);

        return new Border
        {
            Background = bg,
            Child = WrapCanvasViewbox(note, iconSize),
        };
    }

    private static Viewbox WrapViewbox(UIElement shape, double size)
    {
        var c = new Canvas { Width = 24, Height = 24 };
        c.Children.Add(shape);
        return WrapCanvasViewbox(c, size);
    }

    private static Viewbox WrapCanvasViewbox(Canvas canvas, double size) =>
        new()
        {
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            Child = canvas,
            IsHitTestVisible = false,
        };

    // ---------- helpers ----------

    private static void AddCol(Grid grid, UIElement child, int column)
    {
        Grid.SetColumn(child, column);
        grid.Children.Add(child);
    }

    private static void AddRow(Grid grid, UIElement child, int row)
    {
        Grid.SetRow(child, row);
        grid.Children.Add(child);
    }

    private static string NormalizePlatformId(string? platformId)
    {
        if (string.IsNullOrWhiteSpace(platformId)) return "";
        string id = platformId.Trim().ToLowerInvariant();
        return id.StartsWith("p-", StringComparison.Ordinal) ? id[2..] : id;
    }

    private static bool VolumeEquals(double? a, double? b) =>
        a.HasValue == b.HasValue && (!a.HasValue || Math.Abs(a.Value - b!.Value) < 0.0005);

    private static TimeSpan ClampDuration(TimeSpan pos, TimeSpan dur)
    {
        if (pos < TimeSpan.Zero) return TimeSpan.Zero;
        if (dur > TimeSpan.Zero && pos > dur) return dur;
        return pos;
    }

    private static string FormatTime(TimeSpan t) => FormatSeconds(Math.Max(0, (int)Math.Floor(t.TotalSeconds)));

    private static string FormatSeconds(int total)
    {
        int h = total / 3600;
        int m = (total / 60) % 60;
        int s = total % 60;
        return h > 0 ? $"{h}:{m:00}:{s:00}" : $"{m}:{s:00}";
    }

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
