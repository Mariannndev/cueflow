using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shell;
using Cueflow.Core;
using Cueflow.Media;

namespace Cueflow.Stage;

/// <summary>
/// The buttons under the window's thumbnail on the taskbar (hover over Cueflow's icon): like, previous, play/pause,
/// next. Icons are Windows' own Segoe Fluent Icons.
/// </summary>
internal sealed class TaskbarButtons
{
    private const string Heart = "", HeartFull = "", Prev = "", Next = "", Play = "", Pause = "";
    private static readonly Dictionary<string, ImageSource> Icons = new();

    private readonly Playback _playback;
    private readonly MediaHub _media;
    private readonly ThumbButtonInfo _like, _prev, _play, _next;
    private string? _shown;

    public TaskbarButtons(Window window, Playback playback, MediaHub media)
    {
        _playback = playback;
        _media = media;
        _like = Button(Heart, () => { if (_playback.Liked is bool on) _playback.SetLiked(!on); });
        _prev = Button(Prev, _playback.Previous);
        _play = Button(Play, _playback.PlayPause);
        _next = Button(Next, _playback.Next);
        window.TaskbarItemInfo = new TaskbarItemInfo { ThumbButtonInfos = new ThumbButtonInfoCollection { _like, _prev, _play, _next } };
        Update();
    }

    private static ThumbButtonInfo Button(string glyph, Action click)
    {
        var b = new ThumbButtonInfo { ImageSource = Icon(glyph), DismissWhenClicked = false };
        b.Click += (_, _) => Core.Safe.Run("Taskbar button", () => { click(); });
        return b;
    }

    /// <summary>Called on the stage's tick: icons and words follow what plays.</summary>
    public void Update()
    {
        bool playing = _media.State == PlayState.Playing;
        bool? liked = _playback.Liked;
        var state = $"{playing}|{liked}|{Loc.Language}";
        if (state == _shown) return;
        _shown = state;
        _play.ImageSource = Icon(playing ? Pause : Play);
        _play.Description = Loc.T(playing ? "player.pause" : "player.play");
        _prev.Description = Loc.T("player.previous");
        _next.Description = Loc.T("player.next");
        _like.ImageSource = Icon(liked == true ? HeartFull : Heart);
        _like.Description = Loc.T(liked == true ? "player.unlike" : "player.like");
        _like.IsEnabled = liked is not null;
    }

    /// <summary>A glyph of the system icon font, drawn white at 16 px.</summary>
    private static ImageSource Icon(string glyph)
    {
        if (Icons.TryGetValue(glyph, out var cached)) return cached;
        var text = new FormattedText(glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            16, Brushes.White, 1.0);
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 16, 16))));
        group.Children.Add(new GeometryDrawing(Brushes.White, null, text.BuildGeometry(new Point(0, 0))));
        var image = new DrawingImage(group);
        image.Freeze();
        return Icons[glyph] = image;
    }
}
