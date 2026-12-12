using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cueflow.Core;
using Cueflow.Player;

namespace Cueflow.Island;

/// <summary>Offline pictures of the island: Cueflow.exe --island-snap &lt;folder&gt;.</summary>
internal static class IslandTest
{
    public static int Run(string outDir)
    {
        Directory.CreateDirectory(outDir);
        try
        {
            Loc.Initialize("uk");
            var cover = MiniPlayerTest.CreateFakeCover();
            var w = new IslandWindow();
            w.Place("center");
            w.Show();
            MiniPlayerTest.Pump(200);
            w.SetTrack("Сонце після півночі", "Марта Вогонь", cover, Color.FromRgb(0xE8, 0x4A, 0x7F), peek: false);
            w.SetState(true, TimeSpan.FromSeconds(72), TimeSpan.FromSeconds(241), false, "");
            w.SetBars(.8f, .5f, .35f, .6f);
            MiniPlayerTest.Pump(400);
            Save(w, Path.Combine(outDir, "1_small.png"));
            w.SetOpen(true);
            w.SetState(true, TimeSpan.FromSeconds(72), TimeSpan.FromSeconds(241), true, "Тут буде рядок, який зараз співають");
            MiniPlayerTest.Pump(600);
            w.SetState(true, TimeSpan.FromSeconds(72), TimeSpan.FromSeconds(241), true, "Тут буде рядок, який зараз співають");
            MiniPlayerTest.Pump(100);
            Save(w, Path.Combine(outDir, "2_open.png"));
            w.SetTrack("Everything In Its Right Place (Live at Madison Square Garden 2024 Remastered)", "Radiohead, Thom Yorke & The London Orchestra", null, Color.FromRgb(0x5D, 0xCA, 0xA5), peek: false);
            w.SetState(false, TimeSpan.FromSeconds(12), TimeSpan.FromSeconds(378), null, "");
            MiniPlayerTest.Pump(500);
            Save(w, Path.Combine(outDir, "3_open_long_nolyric.png"));
            w.SetOpen(false);
            MiniPlayerTest.Pump(500);
            Save(w, Path.Combine(outDir, "4_small_long.png"));
            w.Close();
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(outDir, "error.txt"), ex.ToString());
            return 1;
        }
    }

    private static void Save(Window w, string path)
    {
        var root = (FrameworkElement)w.Content;
        double dpi = 96 * ScreenPlace.Scale();
        var rtb = new RenderTargetBitmap((int)(root.ActualWidth * dpi / 96), (int)(root.ActualHeight * dpi / 96), dpi, dpi, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x5A, 0x6E, 0x8C)), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            dc.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
        }
        rtb.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var f = File.Create(path);
        enc.Save(f);
    }
}
