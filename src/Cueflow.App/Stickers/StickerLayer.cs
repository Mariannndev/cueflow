using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Cueflow.Core;

namespace Cueflow.Stickers;

/// <summary>
/// Stickers over the player. Each one is pinned to an anchor (the window, the cover, the time / clock row or the
/// playlist) and keeps its offset from it, so it follows when the layout changes and hides with its anchor.
/// Drag to move, wheel to scale, Ctrl+wheel to rotate, right-click for pin / delete.
/// The layer has no background, so clicks between stickers reach the player; menus and the search results
/// always draw above it (see <see cref="SetBelowContent"/>).
/// </summary>
internal sealed class StickerLayer : Canvas
{
    public static readonly string[] Anchors = { "window", "cover", "clock", "playlist" };

    private readonly ConfigStore _config;
    private readonly Func<string, FrameworkElement?> _anchor;
    private readonly List<(StickerItem Item, Image View)> _stickers = new();
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromMilliseconds(700) };
    private (StickerItem Item, Image View, Point Start, double X, double Y)? _drag;

    public StickerLayer(ConfigStore config, Func<string, FrameworkElement?> anchor)
    {
        _config = config;
        _anchor = anchor;
        ClipToBounds = true;
        _save.Tick += (_, _) => { _save.Stop(); _config.Save(); };
        LayoutUpdated += (_, _) => Place();
        foreach (var item in config.Current.Stickers.Items.ToList()) Create(item);
    }

    public int Count => _stickers.Count;

    /// <summary>Adds a sticker in the middle of its anchor.</summary>
    public void Add(string file, string anchor = "window")
    {
        var a = Anchor(anchor);
        double size = 110;
        var item = new StickerItem
        {
            File = file, Anchor = anchor, Size = size,
            X = (a?.ActualWidth ?? ActualWidth) / 2 - size / 2,
            Y = (a?.ActualHeight ?? ActualHeight) / 2 - size / 2,
        };
        _config.Current.Stickers.Items.Add(item);
        Create(item);
        SaveSoon();
    }

    /// <summary>Search results / banners open: stickers step behind the content so they never cover it.</summary>
    public void SetBelowContent(bool below) => Panel.SetZIndex(this, below ? -1 : 100);

    private FrameworkElement? Anchor(string id) => id == "window" ? null : _anchor(id);

    private void Create(StickerItem item)
    {
        BitmapImage bmp;
        try
        {
            if (!File.Exists(item.File)) { Log.Warn($"Sticker missing: {item.File}"); return; }
            bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(item.File);
            bmp.DecodePixelWidth = 360;
            bmp.EndInit();
            bmp.Freeze();
        }
        catch (Exception ex) { Log.Warn($"Sticker {item.File}: {ex.Message}"); return; }

        var view = new Image
        {
            Source = bmp,
            Width = item.Size,
            Stretch = Stretch.Uniform,
            Cursor = Cursors.SizeAll,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new RotateTransform(item.Angle),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Opacity = 0.45 },
        };
        RenderOptions.SetBitmapScalingMode(view, BitmapScalingMode.HighQuality);
        view.MouseLeftButtonDown += (_, e) =>
        {
            _drag = (item, view, e.GetPosition(this), item.X, item.Y);
            view.CaptureMouse();
            BringToFront(view);
            e.Handled = true;
        };
        view.MouseMove += (_, e) =>
        {
            if (_drag is not { } d || d.View != view) return;
            var p = e.GetPosition(this);
            item.X = d.X + p.X - d.Start.X;
            item.Y = d.Y + p.Y - d.Start.Y;
            Place();
        };
        view.MouseLeftButtonUp += (_, e) =>
        {
            if (_drag is null) return;
            _drag = null;
            view.ReleaseMouseCapture();
            SaveSoon();
            e.Handled = true;
        };
        view.MouseWheel += (_, e) =>
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                item.Angle = (item.Angle + Math.Sign(e.Delta) * 8) % 360;
                ((RotateTransform)view.RenderTransform).Angle = item.Angle;
            }
            else
            {
                double old = item.Size;
                item.Size = Math.Clamp(item.Size * (e.Delta > 0 ? 1.1 : 1 / 1.1), 32, 600);
                // Scale around the center.
                item.X -= (item.Size - old) / 2;
                item.Y -= (item.Size - old) * (view.ActualHeight / Math.Max(1, view.ActualWidth)) / 2;
                view.Width = item.Size;
            }
            Place();
            SaveSoon();
            e.Handled = true;
        };
        view.MouseRightButtonUp += (_, e) => { OpenMenu(item, view); e.Handled = true; };

        Children.Add(view);
        _stickers.Add((item, view));
        Place();
    }

    private void BringToFront(Image view)
    {
        Children.Remove(view);
        Children.Add(view);
    }

    private void OpenMenu(StickerItem item, Image view)
    {
        var menu = new ContextMenu { Placement = PlacementMode.MousePoint };
        var pin = new MenuItem { Header = Loc.T("sticker.pin") };
        foreach (var id in Anchors)
        {
            var mi = new MenuItem { Header = Loc.T("sticker.anchor." + id), IsCheckable = true, IsChecked = item.Anchor == id };
            mi.Click += (_, _) => Repin(item, view, id);
            pin.Items.Add(mi);
        }
        menu.Items.Add(pin);
        var reset = new MenuItem { Header = Loc.T("sticker.straighten") };
        reset.Click += (_, _) => { item.Angle = 0; ((RotateTransform)view.RenderTransform).Angle = 0; SaveSoon(); };
        menu.Items.Add(reset);
        var remove = new MenuItem { Header = Loc.T("sticker.remove") };
        remove.Click += (_, _) =>
        {
            Children.Remove(view);
            _stickers.RemoveAll(s => s.View == view);
            _config.Current.Stickers.Items.Remove(item);
            SaveSoon();
        };
        menu.Items.Add(remove);
        menu.IsOpen = true;
    }

    /// <summary>Keeps the sticker where it is on screen, measured from the new anchor.</summary>
    private void Repin(StickerItem item, Image view, string anchor)
    {
        var abs = new Point(Canvas.GetLeft(view), Canvas.GetTop(view));
        var origin = Origin(Anchor(anchor));
        item.Anchor = anchor;
        if (origin is { } o) { item.X = abs.X - o.X; item.Y = abs.Y - o.Y; }
        Place();
        SaveSoon();
    }

    private Point? Origin(FrameworkElement? anchor)
    {
        if (anchor is null) return new Point(0, 0);
        if (!anchor.IsVisible || anchor.ActualWidth < 1) return null;
        try { return anchor.TransformToVisual(this).Transform(new Point(0, 0)); }
        catch (InvalidOperationException) { return null; }   // not in this tree (yet)
    }

    private void Place()
    {
        foreach (var (item, view) in _stickers)
        {
            var o = Origin(Anchor(item.Anchor));
            var vis = o is null ? Visibility.Collapsed : Visibility.Visible;
            if (view.Visibility != vis) view.Visibility = vis;
            if (o is not { } p) continue;
            double x = p.X + item.X, y = p.Y + item.Y;
            if (Math.Abs(Canvas.GetLeft(view) - x) > 0.1 || double.IsNaN(Canvas.GetLeft(view))) Canvas.SetLeft(view, x);
            if (Math.Abs(Canvas.GetTop(view) - y) > 0.1 || double.IsNaN(Canvas.GetTop(view))) Canvas.SetTop(view, y);
        }
    }

    private void SaveSoon()
    {
        _save.Stop();
        _save.Start();
    }
}
