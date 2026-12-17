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

    private const double VolumeTrackWidth = 84;

    private const string MinimizeGlyph = "\uE921";
    private const string CloseGlyph = "\uE8BB";

    private static readonly Color DefaultSurfaceColor = Color.FromArgb(0xEB, 16, 17, 24);
    private static readonly Color TextPrimaryColor = Color.FromRgb(0xF7, 0xF7, 0xFA);
    private static readonly Color TextSecondaryColor = Color.FromRgb(0xA6, 0xA8, 0xB6);
    private static readonly Color IconColor = Color.FromRgb(0xD8, 0xDA, 0xE4);
    private static readonly Color DarkIconColor = Color.FromRgb(0x11, 0x11, 0x16);
    private static readonly Color DefaultAccentColor = Color.FromRgb(0xCF, 0xD2, 0xDC);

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

    private readonly SolidColorBrush _accentBrush = new(DefaultAccentColor);
    private readonly DispatcherTimer _progressTimer;

    private readonly Grid _barRoot;
    private readonly Border _cardBackground;

    private readonly Image _mascotImage;
    private readonly Button _minimizeButton;
    private readonly Button _closeButton;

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
    private bool _volumeHovered;
    private double _volumeBeforeMute = 0.6;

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

        // Volume: a button (mute and back) and the slider beside it, right of the title and the artist.
        _volumeIcon = CreateVolumeIcon(15, muted: false);
        _muteIcon = CreateVolumeIcon(15, muted: true);
        _muteIcon.Visibility = Visibility.Collapsed;
        var volHost = new Grid();
        volHost.Children.Add(_volumeIcon);
        volHost.Children.Add(_muteIcon);
        _volumeButton = CreateCircleButton(HeaderButtonSize, content: volHost);
        _volumeButton.MouseWheel += OnVolumeMouseWheel;
        _volumeButton.Click += OnVolumeButtonClick;

        Grid volumeHost;
        (volumeHost, _volumeSlider, _volumeTrackArea, _volumeTrackFill, _volumeThumb) = BuildVolumeControl();
        var volumeRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        volumeRow.Children.Add(_volumeButton);
        volumeRow.Children.Add(volumeHost);

        // Stage button.
        _stageButton = CreateCircleButton(HeaderButtonSize, content: CreateStageIcon(13.5));
        _stageButton.Margin = new Thickness(0, 0, 3, 0);
        _stageButton.Click += (_, _) => StageRequested?.Invoke();

        var headerActions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        headerActions.Children.Add(_heartButton);
        headerActions.Children.Add(_stageButton);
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

        var infoRow = new Grid { Height = 38 };
        infoRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        infoRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        infoRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        AddCol(infoRow, metaStack, 0);
        AddCol(infoRow, volumeRow, 2);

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
        IsVisibleChanged += (_, _) => SyncProgressTimer();
        Loc.Changed += OnLanguageChanged;

        ApplyLocalization();
        SetBrand(Themes.Brand);
        SetTopmostMode(false);
        SetTrack("", "", null);
        SetNeighbours(null, null);
        SetState(false, TimeSpan.Zero, TimeSpan.Zero);
        SetVolume(0.6);
        SetLiked(false);
        SetLyric(null);
    }



    public event Action? PlayPause, Next, Previous, StageRequested, MenuRequested, Moved, HideRequested, ExitRequested;
    public event Action<TimeSpan>? Seek;
    public event Action<double>? VolumeChanged;
    public event Action<bool>? LikeChanged;

    public void SetBrand(Theme theme)
    {
        if (theme is null || theme == _brandTheme) return;
        _brandTheme = theme;

        _mascotImage.Source = Mascot.Image(theme);
        Color dark = Theme.Mix(theme.Surface, Color.FromRgb(10, 10, 14), 0.15);
        var cardBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xFA, dark.R, dark.G, dark.B)));
        _cardBackground.Background = cardBrush;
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

        _volumeSlider.Opacity = enabled ? 1 : 0.4;
        if (!enabled)
        {
            UpdateVolumeSliderVisual(0);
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
        SetAccessibleLabel(_minimizeButton, Loc.T("mini.minimize"));
        SetAccessibleLabel(_closeButton, Loc.T("tray.exit"));
        SetAccessibleLabel(_seekSlider, Loc.T("player.seek"), includeTooltip: false);
        if (string.IsNullOrWhiteSpace(_rawTitle))
            _titleText.Text = Loc.T("tray.nothingPlaying");
        UpdatePlayPauseLabels();
        UpdateHeartLabels();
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

    private (Grid host, Slider slider, Grid trackArea, Border fill, Border thumb) BuildVolumeControl()
    {
        var trackBg = new Border
        {
            Height = 3,
            CornerRadius = new CornerRadius(1.5),
            Background = TrackBgBrush,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        var fill = new Border
        {
            Height = 3,
            Width = 0,
            CornerRadius = new CornerRadius(1.5),
            Background = VolumeFillBrush,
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
            Opacity = 0,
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
            Width = VolumeTrackWidth,
            Height = 20,
            IsHitTestVisible = false,
        };
        trackArea.Children.Add(trackBg);
        trackArea.Children.Add(fill);
        trackArea.Children.Add(thumb);

        var slider = new Slider
        {
            Minimum = 0,
            Maximum = 1,
            SmallChange = 0.05,
            LargeChange = 0.15,
            Width = VolumeTrackWidth,
            Height = 20,
            Focusable = true,
            Cursor = Cursors.Hand,
            FocusVisualStyle = CreateFocusVisual(cornerRadius: 6, inset: 2),
            Template = CreateTransparentSliderTemplate(),
        };

        trackArea.SizeChanged += (_, _) => UpdateVolumeSliderVisual(_volume ?? 0);
        // The knob shows only while the pointer or the keyboard is on the slider, as on the progress line.
        void Knob() => thumb.Opacity = _volume.HasValue && (_volumeHovered || _volumeDragging || slider.IsKeyboardFocused) ? 1 : 0;
        slider.MouseEnter += (_, _) => { _volumeHovered = true; Knob(); };
        slider.MouseLeave += (_, _) => { _volumeHovered = false; Knob(); };
        slider.GotKeyboardFocus += (_, _) => Knob();
        slider.LostKeyboardFocus += (_, _) => Knob();
        slider.PreviewMouseLeftButtonDown += OnVolumeSliderMouseDown;
        slider.PreviewMouseMove += OnVolumeSliderMouseMove;
        slider.PreviewMouseLeftButtonUp += OnVolumeSliderMouseUp;
        slider.LostMouseCapture += (_, _) => { _volumeDragging = false; Knob(); };
        slider.PreviewKeyDown += OnVolumeSliderKeyDown;
        slider.MouseWheel += OnVolumeMouseWheel;

        var host = new Grid
        {
            Width = VolumeTrackWidth,
            Height = 20,
            Margin = new Thickness(2, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        host.Children.Add(trackArea);
        host.Children.Add(slider);
        return (host, slider, trackArea, fill, thumb);
    }

    // The button turns the sound off, and back on to where it was.
    private void OnVolumeButtonClick(object sender, RoutedEventArgs e)
    {
        if (!_volume.HasValue) return;
        if (_volume.Value > 0.004)
        {
            _volumeBeforeMute = _volume.Value;
            ApplyVolumeFromUser(0);
        }
        else
            ApplyVolumeFromUser(_volumeBeforeMute > 0.02 ? _volumeBeforeMute : 0.6);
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
        double w = _volumeTrackArea.ActualWidth;
        if (w <= 0) return 0;
        return Math.Clamp(e.GetPosition(_volumeTrackArea).X / w, 0, 1);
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
        double w = _volumeTrackArea.ActualWidth > 0 ? _volumeTrackArea.ActualWidth : VolumeTrackWidth;
        double fillW = w * value;
        _volumeTrackFill.Width = fillW;
        _volumeThumb.Margin = new Thickness(Math.Clamp(fillW - 5, 0, Math.Max(0, w - 10)), 0, 0, 0);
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
