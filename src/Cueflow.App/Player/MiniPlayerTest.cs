using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Cueflow.Core;

namespace Cueflow.Player;

/// <summary>
/// Diagnostics: <c>Cueflow.exe --mini-snap &lt;folder&gt;</c>. Shows <see cref="MiniPlayer"/> with fake data and saves
/// 2x PNGs of each state over both a light and a dark background.
/// </summary>
internal static class MiniPlayerTest
{
    private static readonly Color DarkBg = Color.FromRgb(0x14, 0x14, 0x1C);
    private static readonly Color LightBg = Color.FromRgb(0xEA, 0xEE, 0xF4);

    public static int Run(string outDir)
    {
        Directory.CreateDirectory(outDir);
        try
        {
            return RunCore(outDir);
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(outDir, "error.txt"), ex.ToString());
            return 1;
        }
    }

    private static int RunCore(string outDir)
    {
        Loc.Initialize("uk");

        var cover = CreateFakeCover();
        var player = new MiniPlayer
        {
            Left = 120,
            Top = 220,
            ShowActivated = false,
        };

        try
        {
            player.Show();
            Pump(150);

            // 1. Normal playing
            player.SetSource("Spotify", Color.FromRgb(0x1D, 0xB9, 0x54), "spotify");
            player.SetAccent(Color.FromRgb(0x7A, 0xA2, 0xF7));
            player.SetTrack("Midnight City", "M83", cover);
            player.SetNeighbours(cover, cover);
            player.SetState(true, TimeSpan.FromSeconds(88), TimeSpan.FromSeconds(243));
            player.SetVolume(0.72);
            player.SetLiked(false);
            player.SetLyric(null);
            Pump(550);
            CaptureBoth(player, outDir, "01_normal_playing");

            // 2. Paused
            player.SetState(false, TimeSpan.FromSeconds(151), TimeSpan.FromSeconds(243));
            Pump(100);
            CaptureBoth(player, outDir, "02_paused");

            // 3. Very long title and artist
            player.SetTrack(
                "Everything In Its Right Place (Live at Madison Square Garden 2024 Remastered Deluxe Edition)",
                "Radiohead, Thom Yorke & The London Contemporary Philharmonic Orchestra",
                cover);
            player.SetState(true, TimeSpan.FromSeconds(52), TimeSpan.FromSeconds(378));
            Pump(100);
            CaptureBoth(player, outDir, "03_long_text");

            // 4. No cover
            player.SetSource("YouTube Music", Color.FromRgb(0xFF, 0x20, 0x38), "ytmusic");
            player.SetAccent(Color.FromRgb(0xE8, 0x83, 0x5C));
            player.SetTrack("Ніч яка місячна", "Українська народна пісня", null);
            player.SetState(true, TimeSpan.FromSeconds(70), TimeSpan.FromSeconds(220));
            Pump(550);
            CaptureBoth(player, outDir, "04_no_cover");

            // 5. Bright accent + liked
            player.SetSource("Apple Music", Color.FromRgb(0xFA, 0x2D, 0x48), "applemusic");
            player.SetAccent(Color.FromRgb(0xFF, 0x4D, 0x9D));
            player.SetTrack("Blinding Lights", "The Weeknd", cover);
            player.SetState(true, TimeSpan.FromSeconds(132), TimeSpan.FromSeconds(200));
            player.SetLiked(true);
            Pump(550);
            CaptureBoth(player, outDir, "05_bright_accent");

            // 6. With lyric line
            player.SetLyric("I said, ooh, I'm blinded by the lights — no, I can't sleep until I feel your touch");
            Pump(300);
            CaptureBoth(player, outDir, "06_with_lyric");

            // 7. Volume popup open
            player.SetLyric(null);
            player.SetVolume(0.68);
            Pump(240);
            player.VolumePopup.IsOpen = true;
            Pump(150);
            CaptureBoth(player, outDir, "07_volume_open", includeVolumePopup: true);
            player.VolumePopup.IsOpen = false;
            Pump(80);

            // 8. Disabled volume + hidden heart
            player.SetVolume(null);
            player.SetLiked(null);
            player.SetSource("SoundCloud", Color.FromRgb(0xFF, 0x55, 0x00));
            player.SetAccent(Color.FromRgb(0x00, 0xE5, 0xA0));
            player.SetTrack("Strobe (Club Edit)", "deadmau5", cover);
            player.SetState(true, TimeSpan.FromSeconds(195), TimeSpan.FromSeconds(405));
            Pump(550);
            CaptureBoth(player, outDir, "08_no_like_disabled_vol");

            Console.WriteLine($"Saved mini player snapshots to {outDir}");
            return 0;
        }
        finally
        {
            player.Close();
            Pump(40);
        }
    }

    private static void CaptureBoth(MiniPlayer player, string outDir, string name, bool includeVolumePopup = false)
    {
        RenderOver(player, DarkBg, Path.Combine(outDir, name + "_dark.png"), includeVolumePopup);
        RenderOver(player, LightBg, Path.Combine(outDir, name + "_light.png"), includeVolumePopup);
    }

    private static void RenderOver(MiniPlayer player, Color background, string filePath, bool includeVolumePopup)
    {
        if (player.Content is not FrameworkElement root || root.ActualWidth < 1 || root.ActualHeight < 1)
            return;

        Rect bounds = new(0, 0, root.ActualWidth, root.ActualHeight);
        FrameworkElement? pop = null;
        Rect popRect = Rect.Empty;

        if (includeVolumePopup && player.VolumePopup.IsOpen && player.VolumePopupSurface is { ActualWidth: > 0, ActualHeight: > 0 } p)
        {
            var src = PresentationSource.FromVisual(root);
            if (src?.CompositionTarget is not null)
            {
                Point rootScreen = root.PointToScreen(new Point(0, 0));
                Point popScreen = p.PointToScreen(new Point(0, 0));
                Matrix toDip = src.CompositionTarget.TransformFromDevice;
                Vector delta = toDip.Transform(popScreen) - toDip.Transform(rootScreen);
                pop = p;
                popRect = new Rect(delta.X, delta.Y, p.ActualWidth, p.ActualHeight);
                bounds.Union(popRect);
            }
        }

        double ox = -bounds.Left;
        double oy = -bounds.Top;
        int pixelW = Math.Max(1, (int)Math.Ceiling(bounds.Width * 2));
        int pixelH = Math.Max(1, (int)Math.Ceiling(bounds.Height * 2));

        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(background), null, new Rect(0, 0, bounds.Width, bounds.Height));

            var rootBrush = new VisualBrush(root)
            {
                Viewbox = new Rect(0, 0, root.ActualWidth, root.ActualHeight),
                ViewboxUnits = BrushMappingMode.Absolute,
                Stretch = Stretch.None,
                AlignmentX = AlignmentX.Left,
                AlignmentY = AlignmentY.Top,
            };
            dc.DrawRectangle(rootBrush, null, new Rect(ox, oy, root.ActualWidth, root.ActualHeight));

            if (pop is not null)
            {
                var popBrush = new VisualBrush(pop)
                {
                    Viewbox = new Rect(0, 0, pop.ActualWidth, pop.ActualHeight),
                    ViewboxUnits = BrushMappingMode.Absolute,
                    Stretch = Stretch.None,
                    AlignmentX = AlignmentX.Left,
                    AlignmentY = AlignmentY.Top,
                };
                dc.DrawRectangle(popBrush, null, new Rect(popRect.X + ox, popRect.Y + oy, popRect.Width, popRect.Height));
            }
        }

        var bmp = new RenderTargetBitmap(pixelW, pixelH, 192, 192, PixelFormats.Pbgra32);
        bmp.Render(dv);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(filePath);
        encoder.Save(fs);
    }

    internal static BitmapSource CreateFakeCover()
    {
        const int size = 160;
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            var bg = new LinearGradientBrush(
                Color.FromRgb(0x1E, 0x16, 0x45),
                Color.FromRgb(0xE8, 0x4A, 0x7F),
                new Point(0, 0),
                new Point(1, 1));
            dc.DrawRectangle(bg, null, new Rect(0, 0, size, size));

            var glow = new RadialGradientBrush(
                Color.FromArgb(0xD0, 0xFF, 0xC8, 0x6B),
                Color.FromArgb(0x00, 0xFF, 0x7A, 0x59));
            dc.DrawEllipse(glow, null, new Point(size * 0.68, size * 0.34), 68, 68);

            var orb = new LinearGradientBrush(
                Color.FromRgb(0x63, 0xD2, 0xFF),
                Color.FromRgb(0x8D, 0x5C, 0xFF),
                new Point(0, 0),
                new Point(1, 1));
            dc.DrawEllipse(orb, null, new Point(size * 0.38, size * 0.64), 34, 34);
        }

        var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    internal static void Pump(int milliseconds)
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < milliseconds)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Background, (_, _) => frame.Continue = false, dispatcher);
            timer.Start();
            Dispatcher.PushFrame(frame);
            timer.Stop();
        }
        // Final render pass flush so effects and layout settle before RenderTargetBitmap.
        dispatcher.Invoke(() => { }, DispatcherPriority.Render);
    }
}
