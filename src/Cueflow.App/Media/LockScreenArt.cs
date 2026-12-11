using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Cueflow.Core;
using WinLockScreen = Windows.System.UserProfile.LockScreen;

namespace Cueflow.Media;

/// <summary>
/// The lock screen's picture in Cueflow's style: the cover of what plays over a blurred copy of it, with title and
/// artist. Windows lets no app draw over the lock screen, but an app may set its picture; Windows' own media controls
/// stay on top of it. What was there before (a picture, or Windows Spotlight) comes back when this is turned off
/// or Cueflow quits.
/// </summary>
internal sealed class LockScreenArt : IDisposable
{
    private const string SpotlightKey = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
    private static string Dir => AppFolders.In("lockscreen");
    private static string BeforePath => Path.Combine(Dir, "before.txt");

    private readonly MediaHub _media;
    private readonly System.Windows.Forms.Timer _settle = new() { Interval = 1500 };
    private string? _shownKey, _pendingKey;
    private bool _on, _busy;
    private int _turn;
    // The track seen last (title and artist), since when, and the cover the one before it had: until another cover
    // comes, the one shown is still the old track's.
    private string? _trackKey;
    private DateTimeOffset _trackSince;
    private byte[]? _seenCover, _oldCover;

    public LockScreenArt(MediaHub media)
    {
        _media = media;
        // A new track settles (its cover arrives a moment after its title) before the picture is made.
        _media.Changed += (_, _) => OnMediaChanged();
        _settle.Tick += (_, _) => { _settle.Stop(); _ = ShowAsync(); };
    }

    private string? Key() => _media.Track is { } t ? $"{t.Title}\n{t.Artist}\n{(CoverReady(t) ? t.CoverBytes!.Length : 0)}" : null;

    private void OnMediaChanged()
    {
        NoteTrack();
        if (!_on) return;
        var key = Key();
        if (key == _shownKey || key == _pendingKey) return;
        _pendingKey = key;
        Schedule();
    }

    private void Schedule()
    {
        if (_media.Track is not { } t) { _settle.Stop(); return; }
        if (CoverReady(t)) { Settle(250); return; }
        var left = TimeSpan.FromSeconds(2.5) - (DateTimeOffset.Now - _trackSince);
        Settle(left > TimeSpan.Zero ? (int)left.TotalMilliseconds + 50 : 250);
    }

    private void Settle(int ms)
    {
        _settle.Stop();
        _settle.Interval = Math.Max(1, ms);
        _settle.Start();
    }

    private void NoteTrack()
    {
        var t = _media.Track;
        var key = t is null ? null : t.Title + "\n" + t.Artist;
        if (key != _trackKey) { _trackKey = key; _trackSince = DateTimeOffset.Now; _oldCover = _seenCover; }
        _seenCover = t?.CoverBytes;
    }

    /// <summary>The track's own cover is there (not nothing, not still the one of the track before).</summary>
    private bool CoverReady(TrackInfo t) => t.CoverBytes is { Length: > 0 } c && !ReferenceEquals(c, _oldCover);

    public void Enable(bool on)
    {
        if (on == _on) return;
        _on = on;
        if (on) { Remember(); _shownKey = _pendingKey = null; OnMediaChanged(); }
        else { _settle.Stop(); _pendingKey = null; _ = RestoreAsync(); }
    }

    // ---------- what was there before ----------

    /// <summary>Writes down, once, what the lock screen showed before Cueflow: Spotlight, or a copy of its picture.</summary>
    private static void Remember()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            if (File.Exists(BeforePath)) return; // still Cueflow's since the last time: the first "before" is the real one
            using var k = Registry.CurrentUser.OpenSubKey(SpotlightKey);
            if (k?.GetValue("RotatingLockScreenEnabled") is int spot && spot == 1) { File.WriteAllText(BeforePath, "spotlight"); return; }
            var uri = WinLockScreen.OriginalImageFile;
            if (uri is { IsFile: true } && File.Exists(uri.LocalPath))
            {
                var copy = Path.Combine(Dir, "before" + Path.GetExtension(uri.LocalPath));
                File.Copy(uri.LocalPath, copy, overwrite: true);
                File.WriteAllText(BeforePath, "picture\n" + copy);
            }
            else File.WriteAllText(BeforePath, "unknown");
        }
        catch (Exception ex) { Log.Warn($"Lock screen picture: can't note the one before: {ex.Message}"); }
    }

    /// <summary>Puts back what was there before Cueflow (also after a crash: called at start when this is off).</summary>
    public static async Task RestoreAsync()
    {
        try
        {
            if (!File.Exists(BeforePath)) return;
            var before = File.ReadAllLines(BeforePath);
            if (before.FirstOrDefault() == "spotlight")
            {
                using var k = Registry.CurrentUser.CreateSubKey(SpotlightKey);
                k.SetValue("RotatingLockScreenEnabled", 1, RegistryValueKind.DWord);
                k.SetValue("RotatingLockScreenOverlayEnabled", 1, RegistryValueKind.DWord);
            }
            else if (before.FirstOrDefault() == "picture" && before.Length > 1 && File.Exists(before[1]))
            {
                var file = await Windows.Storage.StorageFile.GetFileFromPathAsync(before[1]);
                await WinLockScreen.SetImageFileAsync(file);
            }
            File.Delete(BeforePath);
            Log.Info($"Lock screen picture: the one before is back ({before.FirstOrDefault()})");
        }
        catch (Exception ex) { Log.Warn($"Lock screen picture: can't put back the one before: {ex.Message}"); }
    }

    // ---------- Cueflow's picture ----------

    private async Task ShowAsync()
    {
        if (!_on || _busy || _media.Track is not { } t) return;
        var key = Key();
        if (key == _shownKey) return;
        // One picture per track: its cover is waited for, 2.5 s after the title at most.
        var wait = TimeSpan.FromSeconds(2.5) - (DateTimeOffset.Now - _trackSince);
        if (!CoverReady(t) && wait > TimeSpan.Zero) { Settle((int)wait.TotalMilliseconds + 50); return; }
        _busy = true;
        try
        {
            var path = Path.Combine(Dir, $"now-{++_turn % 2}.jpg"); // two names: Windows may keep the last file open
            await RenderAsync(t.Title, t.Artist, t.CoverBytes, path);
            if (!_on) return;
            var file = await Windows.Storage.StorageFile.GetFileFromPathAsync(path);
            await WinLockScreen.SetImageFileAsync(file);
            _shownKey = key;
            Log.Info($"Lock screen picture: {t.Artist} — {t.Title}");
        }
        catch (Exception ex)
        {
            Log.Warn($"Lock screen picture: {ex.Message}");
            _shownKey = key; // not again and again for the same track
        }
        finally
        {
            _busy = false;
            // Another track came while this one was drawn: its picture follows.
            if (_on && Key() != _shownKey) Schedule();
        }
    }

    /// <summary>
    /// Draws the picture on a thread of its own and completes when the file is written: the full-screen WPF picture
    /// takes a while, and the UI thread must not wait for it.
    /// </summary>
    internal static Task RenderAsync(string title, string artist, byte[]? cover, string path)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { Render(title, artist, cover, path); done.SetResult(); }
            catch (Exception ex) { done.SetException(ex); }
            // WPF made a dispatcher for this thread: shut it down so it goes with the thread.
            finally { try { System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown(); } catch { } }
        }) { IsBackground = true, Name = "Lock screen picture" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    /// <summary>Draws the picture at the main screen's size (on an STA thread). A ".png" path gets PNG, any other JPEG.</summary>
    internal static void Render(string title, string artist, byte[]? cover, string path)
    {
        int w = Math.Max(1280, System.Windows.Forms.Screen.PrimaryScreen?.Bounds.Width ?? 1920);
        int h = Math.Max(720, System.Windows.Forms.Screen.PrimaryScreen?.Bounds.Height ?? 1080);
        double u = h / 1080.0; // sizes follow the height
        var art = cover is { Length: > 0 } ? DecodeCover(cover, 900) : null;
        var backdrop = art is not null ? Backdrop(art) : null;

        var root = new System.Windows.Controls.Grid { Width = w, Height = h, Background = new SolidColorBrush(Color.FromRgb(10, 10, 14)) };
        if (backdrop is not null)
        {
            // The cover, much larger and blurred, fills the screen; a dark veil keeps the text readable.
            var back = new System.Windows.Controls.Image { Source = backdrop, Stretch = Stretch.UniformToFill, Margin = new Thickness(-140 * u) };
            RenderOptions.SetBitmapScalingMode(back, BitmapScalingMode.HighQuality); // smooth when stretched, not blocky
            root.Children.Add(back);
        }
        root.Children.Add(new System.Windows.Controls.Border
        {
            Background = new LinearGradientBrush(
                new GradientStopCollection { new(Color.FromArgb(150, 0, 0, 0), 0), new(Color.FromArgb(90, 0, 0, 0), 0.45), new(Color.FromArgb(200, 0, 0, 0), 1) },
                new Point(0, 0), new Point(0, 1)),
        });

        // Windows draws its clock and date at the top (to ~335 px of 1080) and its widgets and media controls from
        // ~840 px down: the cover and names fit between them, under the date.
        var stack = new System.Windows.Controls.StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 356 * u, 0, 0) };
        double side = 352 * u;
        var coverBox = new System.Windows.Controls.Border
        {
            Width = side, Height = side, CornerRadius = new CornerRadius(28 * u), HorizontalAlignment = HorizontalAlignment.Center,
            Background = art is not null ? new ImageBrush(art) { Stretch = Stretch.UniformToFill } : new SolidColorBrush(Color.FromRgb(40, 40, 50)),
            Effect = new DropShadowEffect { BlurRadius = 60 * u, ShadowDepth = 18 * u, Opacity = 0.55, Direction = 270 },
        };
        stack.Children.Add(coverBox);
        stack.Children.Add(Text(title, 36 * u, FontWeights.SemiBold, Colors.White, 20 * u, w * 0.5));
        stack.Children.Add(Text(artist, 22 * u, FontWeights.Normal, Color.FromArgb(200, 255, 255, 255), 2 * u, w * 0.5));
        root.Children.Add(stack);

        root.Measure(new Size(w, h));
        root.Arrange(new Rect(0, 0, w, h));
        root.UpdateLayout();
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(root);
        // JPEG: a photo-like picture is written several times faster and smaller than as PNG.
        bool png = Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase);
        BitmapEncoder encoder = png ? new PngBitmapEncoder() : new JpegBitmapEncoder { QualityLevel = 90 };
        encoder.Frames.Add(BitmapFrame.Create(png ? (BitmapSource)bmp : new FormatConvertedBitmap(bmp, PixelFormats.Bgr24, null, 0)));
        if (Path.GetDirectoryName(path) is { Length: > 0 } dir) Directory.CreateDirectory(dir);
        var tmp = path + ".tmp";
        using (var fs = File.Create(tmp)) encoder.Save(fs);
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>
    /// The background: the cover shrunk to 64 px and blurred there, then stretched over the screen. It looks like the
    /// 90 px blur of the full-size picture it replaces at a small part of the cost.
    /// </summary>
    private static BitmapSource Backdrop(BitmapSource art)
    {
        const int n = 64;
        var box = new System.Windows.Controls.Grid { Width = n, Height = n };
        var img = new System.Windows.Controls.Image
        {
            // A little larger than the square, so the blur's faded edges fall outside it.
            Source = art, Stretch = Stretch.UniformToFill, Margin = new Thickness(-6),
            Effect = new BlurEffect { Radius = 4, RenderingBias = RenderingBias.Quality },
        };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        box.Children.Add(img);
        box.Measure(new Size(n, n));
        box.Arrange(new Rect(0, 0, n, n));
        box.UpdateLayout();
        var bmp = new RenderTargetBitmap(n, n, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(box);
        bmp.Freeze();
        return bmp;
    }

    private static System.Windows.Controls.TextBlock Text(string s, double size, FontWeight weight, Color color, double top, double maxWidth) => new()
    {
        Text = s, FontSize = size, FontWeight = weight, Foreground = new SolidColorBrush(color), FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"),
        HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
        MaxWidth = maxWidth, Margin = new Thickness(0, top, 0, 0),
        Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 0, Opacity = 0.6 },
    };

    private static BitmapImage? DecodeCover(byte[] bytes, int width)
    {
        try
        {
            var b = new BitmapImage();
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.DecodePixelWidth = width;
            b.StreamSource = new MemoryStream(bytes);
            b.EndInit();
            b.Freeze();
            return b;
        }
        catch { return null; }
    }

    public void Dispose()
    {
        _settle.Dispose();
        if (_on) { _on = false; RestoreAsync().GetAwaiter().GetResult(); }
    }
}
