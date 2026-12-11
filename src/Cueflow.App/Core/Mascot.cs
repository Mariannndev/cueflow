using System.Windows;
using System.Windows.Media;
using Gdi = System.Drawing;
using Gdi2D = System.Drawing.Drawing2D;

namespace Cueflow.Core;

/// <summary>
/// The Cueflow mascot: a fan of cover cards with a pause sign on the front one, in a palette's three tones.
/// Drawn from shapes (same proportions as the mascot picture), so it takes any palette at any size.
/// </summary>
internal static class Mascot
{
    // In the mascot picture's own units (512 square, the figure spans 27..485 × 125..388).
    public const double Left = 20, Top = 118, Width = 472, Height = 277;

    private readonly record struct Card(double X, double Y, double W, double H, double R, int Tone);

    /// <param name="spread">0..1: the side cards move out a little (a beat, a breath).</param>
    private static IEnumerable<Card> Cards(double spread)
    {
        double o = 14 * spread, m = 7 * spread;
        yield return new Card(27 - o, 180, 90, 158, 20, 2);
        yield return new Card(395 + o, 180, 90, 158, 20, 2);
        yield return new Card(73 - m, 155, 100, 197, 22, 1);
        yield return new Card(339 + m, 155, 100, 197, 22, 1);
        yield return new Card(138, 125, 236, 263, 46, 0);
    }

    private static readonly (double X, double Y, double W, double H, double R)[] Bars = { (218, 202, 28, 108, 8), (266, 202, 28, 108, 8) };

    // ---------- WPF ----------

    /// <summary>The mascot as an image for WPF (window headers, settings).</summary>
    public static DrawingImage Image(Theme t, double spread = 0)
    {
        var tones = new[] { t.Main, t.Mid, t.Deep };
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(Left, Top, Width, Height))));
        foreach (var c in Cards(spread))
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(tones[c.Tone]), null, new RectangleGeometry(new Rect(c.X, c.Y, c.W, c.H), c.R, c.R)));
        foreach (var b in Bars)
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(t.Mid), null, new RectangleGeometry(new Rect(b.X, b.Y, b.W, b.H), b.R, b.R)));
        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }

    // ---------- GDI+ (the tray icon) ----------

    /// <summary>Draws the mascot centred in <paramref name="box"/>.</summary>
    public static void Draw(Gdi.Graphics g, Gdi.RectangleF box, Theme t, double spread = 0, int alpha = 255)
    {
        double k = Math.Min(box.Width / Width, box.Height / Height);
        double ox = box.X + (box.Width - Width * k) / 2 - Left * k, oy = box.Y + (box.Height - Height * k) / 2 - Top * k;
        var tones = new[] { t.Main, t.Mid, t.Deep };
        g.SmoothingMode = Gdi2D.SmoothingMode.AntiAlias;
        foreach (var c in Cards(spread))
            Fill(g, tones[c.Tone], alpha, ox + c.X * k, oy + c.Y * k, c.W * k, c.H * k, c.R * k);
        foreach (var b in Bars)
            Fill(g, t.Mid, alpha, ox + b.X * k, oy + b.Y * k, b.W * k, b.H * k, b.R * k);
    }

    private static void Fill(Gdi.Graphics g, Color c, int alpha, double x, double y, double w, double h, double r)
    {
        using var path = new Gdi2D.GraphicsPath();
        float d = (float)Math.Max(0.5, Math.Min(r * 2, Math.Min(w, h)));
        float fx = (float)x, fy = (float)y, fw = (float)w, fh = (float)h;
        path.AddArc(fx, fy, d, d, 180, 90);
        path.AddArc(fx + fw - d, fy, d, d, 270, 90);
        path.AddArc(fx + fw - d, fy + fh - d, d, d, 0, 90);
        path.AddArc(fx, fy + fh - d, d, d, 90, 90);
        path.CloseFigure();
        using var brush = new Gdi.SolidBrush(Gdi.Color.FromArgb(alpha, c.R, c.G, c.B));
        g.FillPath(brush, path);
    }
}
